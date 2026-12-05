import AppKit

struct Waiting: Decodable {
    let source, session, project, reason: String
    var request: String? = nil
    var at: Double? = nil
    var identity: [String] { [source, session, reason, request ?? "unidentified"] }
}
struct Activity: Decodable {
    let kind, source, project: String
    let action: String?
    let amount: Int?
}
struct Update: Decodable {
    let total: Int
    let waiting: [Waiting]
    let events: [Activity]
    var busy: Bool? = nil
}

// A single visit can produce one curious look. A parked cursor lets him go back to sleep.
private struct DeskAttention {
    private var entered:Double?
    private var left:Double?
    private var noticed=false
    private var lastOnFur = -Double.infinity
    var wantsPat=false

    /// Your cursor is resting on him now (or was, in the last 2 s): calm life starts nothing.
    func resting(at time:Double)->Bool { time-lastOnFur<2 }

    mutating func visit(onFur:Bool,nearby:Bool,time:Double)->Bool {
        if !nearby {
            if left==nil { left=time }
            if time-(left ?? time)>0.9 { noticed=false }
        } else { left=nil }
        guard onFur else { entered=nil;return false }
        lastOnFur=time
        if entered==nil { entered=time }
        guard !noticed,time-(entered ?? time)>=0.36 else { return false }
        noticed=true;return true
    }
    mutating func touch() { noticed=true;entered=nil;wantsPat=true }
}

final class PetView: NSView {
    let art: Art
    var total = 0
    var waiting: [Waiting] = []
    private(set) var clip = "Desk_Idle"
    private var started = ProcessInfo.processInfo.systemUptime
    private var busy = false
    private var lastActivity = CACurrentMediaTime()
    private var observedAt = [[String]: Double]()
    private var ladder = SignLadder()
    private var picker = VariantPicker(seed: UInt64.random(in: 1...UInt64.max))
    private var runMessage: String?
    private var doneProject: String?, doneSource: String?
    /// When each project's current turn began, keyed by source and project: a long turn in one
    /// project must not make another's short turn earn "done!".
    private var workStarted = [String: Double]()
    private var previewAlert: AlertSummary?
    private var previewEnds = 0.0
    private var calmPreviewEnds: Double?
    /// "Quiet for an hour": the sign stops at the board on the floor until this time.
    private(set) var quietUntil = 0.0
    private var restPlacement: (rect: CGRect, mirrored: Bool)?
    private var celebration: Activity?
    private var repertoire:IdleRepertoire
    private var pendingRoutine:String?
    /// His calm life: what he does when nothing else (an alert, a berry, a carry) wants him.
    private(set) var calm: CalmLife
    /// Seconds since the Mac's last keyboard or mouse input (asleep when you're away); checks replace it.
    var inputIdle: () -> Double = {
        CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: CGEventType(rawValue: ~0)!)
    }
    /// Picked ahead so their sheets decode before they play.
    private var nextFidget: String?, nextMoment: String?
    private var wantsPeer = false, sleepPending = false
    /// The activities he can stick with (reading…), and the one under way: its segments play one
    /// after another until it winds down through its finish.
    private let activities: [ActivityFamily]
    private var activity: ActivityRun?
    private var lastFamily: String?
    /// Picked once calm life says the next bigger moment is an activity, so its opening decodes ahead.
    private var nextFamily: ActivityFamily?
    private var attention=DeskAttention()
    /// A berry you gave him: the cursor it comes from, kept from the menu click until the chomp is
    /// over. Hop and scoop take turns; `catches` counts the chomps.
    private var treatFrom: CGPoint?
    private var nextCatch = "Berry_Hop"
    private var chomped = false
    private(set) var catches = 0
    var feeding: Bool { treatFrom != nil }
    /// Whether "Give Cronk a berry" does anything now. Never while his sign has something to do (a
    /// beat under way, a "done!" still due, a note to put away): the berry would cut in, and the
    /// board would pop back into his paws for its put-away after the chomp.
    var canGiveBerry: Bool {
        waiting.isEmpty && !feeding && !away && !travelling && pickupFrame==nil && dropping==nil
            && !clip.hasPrefix("Life_Sign") && !ladder.wantsStage(alert:alertSummary)
    }
    /// The frame he was in when something cut him short, fading out over the new one for `cutFade` s.
    private var cutFrom: (image: NSBitmapImageRep, at: Double)?
    static let cutFade = 0.18
    var crossfading: Bool { cutFrom.map { clock-$0.at < PetView.cutFade } ?? false }
    private var shot: BerryShot?
    private var shotStart = 0.0
    private var workUntil = 0.0
    private var pickupFrame: CGRect?
    private var mouseStart = NSPoint.zero
    private var dragPoint = NSPoint.zero
    private var stopClock: (() -> Void)?
    private var scrollDistance: CGFloat = 0
    private var lastScroll = 0.0
    private var dragBegan = 0.0
    private var squishedAt = -Double.infinity
    /// A press counts as a click (a pat) until it moves this far or is held this long; then he is picked up.
    static let clickSlop:CGFloat=6, clickHold=0.35
    private var hanging: BellyDrag?
    private var selected: CarrySurface?
    private var dropping: DeskDrop?
    private var dropTime = 0.0
    private var dropAge = 0.0
    private var padded = false
    var isCarrying: Bool { hanging != nil }
    /// The pat squish now: (width, height) scale about his feet, (1, 1) at rest.
    var squishScale: CGSize { squish(age:CGFloat(clock-squishedAt)) }
    var pinOnScreen: CGPoint? { hanging.map { global($0.surface.grip(in:picture,mirrored:mirrored)) } }
    private var scale: CGFloat { frame.width/bounds.width }
    private var tickTime: Double?
    var travelling = false
    var away = false
    var mirrored = true
    var onTick: ((Double) -> Void)?
    var onDismiss: ((CGFloat) -> Void)?
    var onNewAlert: (() -> Void)?
    var berryDesk: BerryDesk?
    private(set) var frameNumber = 0
    private var artFrame: CGImage?
    private var alpha = [UInt8](repeating: 0, count: 32 * 32 * 4)
    var onMenu: ((NSEvent) -> Void)?
    var onMoved: (() -> Void)?
    private var clock: Double { tickTime ?? CACurrentMediaTime() }
    private var picture:CGRect {
        let dx=art.clips[clip]?.routine?.offset(frame:frameNumber,width:petPicture.width,mirrored:mirrored) ?? 0
        let remaining=dropping.map { 1-smooth(dropAge/$0.duration) } ?? 1
        return petPicture.offsetBy(dx:dx*remaining,dy:0)
    }

    init(art: Art, routinesDefaults:UserDefaults?=nil) {
        self.art = art
        repertoire=IdleRepertoire(clips:art.clips,defaults:routinesDefaults)
        calm=CalmLife(now:CACurrentMediaTime())
        activities=ActivityFamily.families(art.clips.compactMapValues { $0.routine?.family=="Activity" ? $0.routine?.seated : nil })
        super.init(frame: NSRect(x: 0, y: 0, width: 244, height: 224))
        refreshFrame()
    }
    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        setClock(active:window != nil)
    }
    func setClock(active: Bool) {
        stopClock?(); stopClock=nil
        guard active, let screen=window?.screen ?? NSScreen.main else { return }
        if #available(macOS 14.0, *) {
            let link=screen.displayLink(target:self,selector:#selector(displayFrame(_:)))
            link.preferredFrameRateRange=CAFrameRateRange(minimum:60,maximum:60,preferred:60)
            link.add(to:.main,forMode:.common)
            stopClock={ link.invalidate() }
        } else {
            let timer=Timer(timeInterval:1.0/60,repeats:true) { [weak self] _ in self?.tick() }
            RunLoop.main.add(timer,forMode:.common)
            stopClock={ timer.invalidate() }
        }
    }
    required init?(coder: NSCoder) { fatalError() }
    override var acceptsFirstResponder: Bool { false }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    func act(_ name: String, frame: Int, facingLeft: Bool) {
        if name==clip && frameNumber==frame && mirrored==facingLeft { return }
        clip=name; frameNumber=frame; mirrored=facingLeft; refreshFrame()
    }
    func rest() {
        travelling=false; away=false; lastActivity=clock;play("Standing_Idle")
        if !waiting.isEmpty { chooseNext() }
    }
    func quietForTrip() {
        ladder.endRun();runMessage=nil;restPlacement=nil   // the note goes with him
        cancelCarry()
        pendingRoutine=nil
        attention=DeskAttention()
        endTreat();celebration=nil;activity=nil
    }
    private func play(_ name: String) {
        clip = name
        started = clock
        frameNumber = 0
        refreshFrame()
    }
    func refreshFrame() {
        artFrame = art.frame(clip, frameNumber)
        if let image = artFrame {
            alpha.withUnsafeMutableBytes { bytes in
                guard let ctx = CGContext(data: bytes.baseAddress, width: 32, height: 32, bitsPerComponent: 8,
                                          bytesPerRow: 128, space: CGColorSpaceCreateDeviceRGB(),
                                          bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue | CGBitmapInfo.byteOrder32Big.rawValue) else { return }
                ctx.clear(CGRect(x: 0, y: 0, width: 32, height: 32))
                ctx.draw(image, in: CGRect(x: 0, y: 0, width: 32, height: 32))
            }
        }
        needsDisplay = true
    }
    /// What is waiting on you, for the sign. "Preview the sign" stands in a practice alert.
    private var alertSummary: AlertSummary? {
        if let previewAlert { return previewAlert }
        guard !waiting.isEmpty else { return nil }
        var projects: [String] = [], sources: [String] = []
        for w in waiting where !projects.contains(w.project.isEmpty ? w.source : w.project) {
            projects.append(w.project.isEmpty ? w.source : w.project); sources.append(w.source)
        }
        return AlertSummary(kind: waiting.contains { $0.reason == "approval" } ? .approval : .question,
                            count: waiting.count, projects: projects, firstSeen: observedAt.values.min() ?? clock, sources: sources)
    }
    var isQuiet: Bool { clock < quietUntil }
    func toggleQuiet() { quietUntil = isQuiet ? 0 : clock + 3600 }
    /// Runs the ladder against a practice alert at preview speed, then clears it. `project` names the
    /// note's project line (the launch video signs "my-app").
    func previewSign(project: String = "tamagocode") {
        guard !away, !travelling, pickupFrame == nil, dropping == nil, !feeding, waiting.isEmpty else { return }
        previewAlert = AlertSummary(kind: .approval, count: 1, projects: [project], firstSeen: clock)
        previewEnds = clock + 26
        ladder.timing = .preview
        lastActivity = clock; wakeIfNeeded()
        if canInterruptForCompany || clip.hasPrefix("Life_") { chooseNext() }
    }
    /// "Preview calm life": his day at six times speed for 3 minutes, then live again.
    func previewCalm() {
        calmPreviewEnds = clock + 180
        calm.retime(.preview, now: clock)
    }
    private func startSign(_ beat: SignBeat, alert: AlertSummary?) {
        if beat == .putAway || beat == .putAwayGround {
            // He tidies away the note you saw: the same words, in the same hand.
            play(signClip(beat))
            return
        }
        if beat == .write, let alert { runMessage = SignMessages.main(for: alert, pick: &picker) }
        let main: String
        let sub, fallback: String?
        switch beat {
        case .done:
            main = SignMessages.finished(pick: &picker); sub = doneProject; fallback = doneSource
        default:
            main = runMessage ?? SignMessages.approval[0]
            sub = alert.flatMap { SignMessages.project(for: $0, now: clock) } ?? signMessage.sub
            fallback = alert.flatMap { SignMessages.source(for: $0, now: clock) } ?? signMessage.subFallback
        }
        // One seed per message, so its handwriting doesn't re-wobble between beats while it is shown.
        signMessage = SignMessage(main: main, sub: sub, seed: UInt64(abs(main.hashValue % 1_000_000)), subFallback: fallback)
        if beat != .done, runMessage != nil { runMessage = SignMessages.run(after: beat, main: main) }
        play(signClip(beat))
        for next in beat.upcoming { art.prepareRoutine(signClip(next)) }   // decoded before they play
    }
    /// A beat whose clip is not baked yet falls back to one that is, so the ladder keeps moving.
    private func signClip(_ beat: SignBeat) -> String {
        if art.clips[beat.clip] != nil { return beat.clip }
        let held = SignBeat.show.clip
        switch beat {
        case .rest, .putAway, .putAwayGround: return "Standing_Idle"
        default: return art.clips[held] != nil ? held : "Standing_Idle"
        }
    }
    func pat() {
        squishedAt=clock; needsDisplay=true   // every pat lands visibly, alert or not
        lastActivity=clock; wakeIfNeeded()
        if alertSummary != nil { ladder.patted(now:clock); attention.touch(); return }
        guard !travelling,!away,!feeding else { return }
        attention.touch()
        if canInterruptForCompany { chooseNext() }
    }
    private var canInterruptForCompany:Bool {
        ["Desk_Idle","Desk_Peer","Seated_Belly_Pat","Standing_Idle"].contains(clip)
    }
    /// Your cursor resting on him gets noticed, even while a session works (you came to him): seated
    /// he peers at once; standing he sits first; asleep he wakes; mid-routine he peers when it ends.
    func noticePointer(onFur:Bool,nearby:Bool,at time:Double) {
        let look=attention.visit(onFur:onFur,nearby:nearby,time:time)
        guard look,waiting.isEmpty,!feeding,celebration==nil,
              !travelling,!away,pickupFrame==nil,dropping==nil else { return }
        lastActivity=time
        switch clip {
        case "Desk_Idle": play("Desk_Peer")
        case "Sleep_Back","Sleep_Down": wantsPeer=true;wakeUp()
        case "Standing_Idle": wantsPeer=true;play("Sit_Down")
        default: wantsPeer=true
        }
    }
    private func global(_ point: CGPoint) -> CGPoint {
        window?.convertPoint(toScreen:convert(point,to:nil)) ?? point
    }
    /// The berry's arc from `cursor` into his lips on the bite frame of `name` (Berry_Hop or
    /// Berry_Scoop). He faces the side it comes from, unless `facingLeft` keeps the side of a catch
    /// already under way.
    func treatShot(from cursor: CGPoint, catching name: String, facingLeft: Bool? = nil) -> BerryShot? {
        guard let info=art.clips[name],let bite=info.bite else { return nil }
        let left=facingLeft ?? (cursor.x < global(CGPoint(x:picture.midX,y:picture.midY)).x)
        let target=global(lip(info,frame:bite,rect:picture,mirrored:left))
        return BerryShot(origin:BerryShot.start(cursor:cursor,target:target,scale:scale,facingLeft:left),target:target,
                         clip:name,mirrored:left,scale:scale,biteTime:Double(bite)/Double(info.fps))
    }
    /// "Give Cronk a berry": whatever he is doing (a routine, his book, a celebration, a nudge) is cut
    /// short with a soft cut, and he gets up if he must; waking, sitting down or standing up play out.
    /// The berry flies once he stands, and he always catches it.
    func giveBerry(from cursor: CGPoint) {
        guard canGiveBerry else { return }
        treatFrom=cursor;lastActivity=clock
        activity=nil;pendingRoutine=nil;wantsPeer=false;sleepPending=false
        wakeIfNeeded()
        if ["Sleep_Down","Sleep_Up","Sit_Down","Stand_Up"].contains(clip) { return }
        softCut();play(seated ? "Stand_Up":"Standing_Idle")
        if clip=="Standing_Idle" { launchTreat(alreadyCut:true) }
    }
    /// The catch starts. Turning round for a berry from behind him is a soft cut, unless he was cut
    /// from something else this very moment (that cut covers the turn).
    private func launchTreat(alreadyCut: Bool = false) {
        guard let from=treatFrom,let attempt=treatShot(from:from,catching:nextCatch) else { endTreat();return }
        nextCatch = nextCatch=="Berry_Hop" ? "Berry_Scoop" : "Berry_Hop"
        if attempt.mirrored != mirrored && !alreadyCut { softCut() }
        shot=attempt;shotStart=clock;chomped=false;mirrored=attempt.mirrored;lastActivity=clock
        play(attempt.clip)
        treatFlight()
    }
    /// He was resized, or moved by a display change, mid-treat. A berry in flight re-aims at his mouth
    /// (the same catch, side and timing); one not thrown yet is solved when he stands.
    func retargetTreat() {
        guard let old=shot,let from=treatFrom,
              let aim=treatShot(from:from,catching:old.clip,facingLeft:old.mirrored) else { return }
        shot=aim;treatFlight()
    }
    /// The treat is over (chomped, or he left the screen): no berry is left behind.
    func endTreat() {
        treatFrom=nil;shot=nil;berryDesk?.hide();needsDisplay=true
    }
    /// Cut to something new without a pop: the frame he was in fades out over `cutFade` s.
    private func softCut() {
        guard let rep=bitmapImageRepForCachingDisplay(in:bounds) else { return }
        cacheDisplay(in:bounds,to:rep);cutFrom=(rep,clock)
    }
    /// The berry pops in, arcs into his lips on the bite frame, then shrinks into his moving mouth.
    private func treatFlight() {
        guard let shot, let info=art.clips[shot.clip] else { return }
        let age=max(0,clock-shotStart), size=8.5*shot.scale
        if age<shot.biteTime {
            berryDesk?.show(shot.point(at:age),radius:size*smooth(age/0.1),spin:age*7)
            return
        }
        if !chomped { chomped=true;catches+=1 }
        let u=unit((age-shot.biteTime)/0.1)
        if u>=1 { berryDesk?.hide();return }
        let jaw=global(lip(info,frame:Int(age*60),rect:picture,mirrored:shot.mirrored))
        berryDesk?.show(CGPoint(x:shot.target.x+(jaw.x-shot.target.x)*u,y:shot.target.y+(jaw.y-shot.target.y)*u),
                        radius:size*(1-smooth(u)),spin:0)
    }
    func update(_ value: Update) {
        let before = Set(waiting.map(\.identity))
        let after = Set(value.waiting.map(\.identity))
        waiting = value.waiting
        total = value.total
        let fresh = after.subtracting(before)
        busy = value.busy ?? busy
        if !value.events.isEmpty || !fresh.isEmpty || busy || before != after { lastActivity=clock }
        observedAt=observedAt.filter { after.contains($0.key) }
        for w in waiting where observedAt[w.identity] == nil {
            observedAt[w.identity]=clock-max(0,w.at.map { Date().timeIntervalSince1970-$0 } ?? 0)
        }
        if !fresh.isEmpty {
            attention.wantsPat=false
            onNewAlert?()   // a berry he's catching finishes first
            ladder.newRequest();runMessage=nil   // a new note for everything now waiting
            // A real request ends a practice one, so the run restarts with its words, not the preview's.
            if previewAlert != nil { previewAlert=nil; ladder.timing = .live }
            art.prepareRoutine("Life_SignWrite")   // the first beat decodes while he stands up, not at frame 0
        }
        if away || travelling { return }
        if waiting.isEmpty && !before.isEmpty { runMessage=nil }
        let party=["new_project","new_chat","reply"].compactMap { kind in value.events.last { $0.kind==kind } }.first
        if let party, waiting.isEmpty {
            let priority=["reply":0,"new_chat":1,"new_project":2]
            if (priority[party.kind] ?? 0) >= (priority[celebration?.kind ?? ""] ?? 0) { celebration=party }
        }
        // Each project's turn is timed on its own: its "done" is judged by its own start.
        for event in value.events where event.kind=="work" || event.kind=="done" {
            let turn=event.source+"\n"+event.project
            workUntil=event.kind=="done" ? 0 : clock+18
            if event.kind=="work" { workStarted[turn]=workStarted[turn] ?? clock }
            else {
                if let began=workStarted[turn] {
                    ladder.finished(now:clock,turnLength:clock-began)
                    if waiting.isEmpty && ladder.wantsStage(alert:nil) { art.prepareRoutine("Life_SignDone") }   // decoded before it plays
                }
                doneProject=event.project.isEmpty ? event.source : event.project
                doneSource=event.source
                workStarted[turn]=nil
            }
        }
        // Only something that needs him wakes him: a request, a celebration, a done turn.
        if !waiting.isEmpty || party != nil || ladder.wantsStage(alert:nil) { wakeIfNeeded() }
        // Answered while he waits beside his board: tidy it away now. A sign beat in his
        // paws finishes first, so the board never vanishes mid-gesture.
        let answered = !before.isEmpty && waiting.isEmpty && clip=="Standing_Idle"
        let doneWaiting = ladder.wantsStage(alert:nil) && canInterruptForCompany
        let interrupt=(canInterruptForCompany || clip=="Pat_Lean") && (!fresh.isEmpty || party != nil)
        if pickupFrame==nil && dropping==nil && !feeding && (answered || interrupt || doneWaiting) { chooseNext() }
    }
    private func wakeIfNeeded() {
        if clip=="Sleep_Back" && pickupFrame==nil && dropping==nil { wakeUp() }
    }
    private func wakeUp() { calm.wokeUp(now:clock);play("Sleep_Up") }
    private var seated: Bool {
        repertoire.routines[clip]?.seated ?? art.clips[clip]?.routine?.seated ?? ["Desk_Idle","Desk_Peer","Pat_Lean","Sit_Down","Sleep_Up","Berry_Tantrum",DeskDrop.clip].contains(clip)
    }
    private func loop(_ name:String) {
        if clip==name,let info=art.clips[name] {
            let duration=Double(info.frames)/Double(info.fps)
            let elapsed=max(0,clock-started)
            started += floor(elapsed/duration)*duration
            frameNumber=min(info.frames-1,Int((clock-started)*Double(info.fps)));refreshFrame()
        } else { play(name) }
    }
    private func chooseNext() {
        let working=busy || clock<workUntil, near=attention.resting(at:clock)
        if clip=="Sleep_Down" || clip=="Sleep_Back" {
            // Asleep he stays asleep until something needs him or calm life wakes him (your cursor, or
            // his nap is over).
            let needed=ladder.wantsStage(alert:alertSummary) || feeding || celebration != nil
                || attention.wantsPat || wantsPeer
            if needed { wakeUp();return }
            if calm.next(now:clock,working:working,near:near,inputIdle:inputIdle(),asleep:true) == .wake { play("Sleep_Up") }
            else { loop("Sleep_Back") }
            return
        }
        if var run=activity {
            // He finishes what he's doing: anything that needs him ends it early, through its finish.
            let wanted=near || ladder.wantsStage(alert:alertSummary) || attention.wantsPat || wantsPeer
                || feeding || celebration != nil
            if run.fresh && !wanted && run.family.seated != seated { play(run.family.seated ? "Sit_Down":"Stand_Up");return }
            if let segment=run.next(endEarly:wanted) {
                activity=run;play(segment)
                if let next=run.upcoming { art.prepareRoutine(next) }   // decodes while this piece plays
                return
            }
            activity=nil;calm.finished(now:clock)   // he breathes before anything else
        }
        // A berry you gave him comes first: he gets up and catches it, and only after the chomp
        // does anything else (a request, a "done!", calm life) get its turn.
        if feeding {
            if shot != nil { endTreat() }
            else if seated { play("Stand_Up");return }
            else { launchTreat();return }
        }
        let alert=alertSummary
        if ladder.wantsStage(alert:alert) {
            if seated { play("Stand_Up");return }
            if clip=="Life_SignSetDown" || clip=="Life_SignMarch" { restPlacement=(picture,mirrored) }
            if let beat=ladder.next(now:clock,alert:alert,quiet:isQuiet,carried:false) { startSign(beat,alert:alert);return }
            if alert != nil { loop("Standing_Idle");return }
        }
        if let event=celebration {
            if seated { play("Stand_Up");return }
            celebration=nil
            play(event.kind=="reply" ? "Reply_Hop" : "New_Chat")
            return
        }
        if attention.wantsPat {
            if !seated { play("Sit_Down");return }
            attention.wantsPat=false;play("Pat_Lean");return
        }
        if wantsPeer {
            if !seated { play("Sit_Down");return }
            wantsPeer=false;play("Desk_Peer");return
        }
        if sleepPending {
            if !seated { play("Sit_Down");return }
            sleepPending=false;play("Sleep_Down");return
        }
        calmLife(working:working,near:near)
    }
    /// What he does when nothing else wants him: mostly his calm baseline, a fidget now and then, a
    /// bigger moment every few minutes, a nap. The next fidget and moment are picked ahead, so their
    /// sheets decode before they play.
    private func calmLife(working:Bool,near:Bool) {
        if nextFidget==nil { nextFidget=repertoire.next(busy:working,seated:seated,families:CalmGroup.fidget) }
        if nextMoment==nil { nextMoment=repertoire.next(busy:working,seated:seated,families:CalmGroup.moment) }
        // When the next bigger moment is an activity, its opening takes the moment's place in the two
        // decoded sheets Art keeps (preloading a whole family pushed these out and stalled the start).
        if calm.activityIsNext && nextFamily==nil {
            nextFamily=activities.filter { $0.name != lastFamily }.randomElement() ?? activities.first
        }
        let bigger=calm.activityIsNext ? nextFamily?.start ?? nextMoment : nextMoment
        for name in [nextFidget,bigger].compactMap({ $0 }) { art.prepareRoutine(name) }
        if pendingRoutine==nil {
            switch calm.next(now:clock,working:working,near:near,inputIdle:inputIdle(),asleep:false) {
            case .fidget: pendingRoutine=nextFidget;nextFidget=nil
            case .activity:
                // An activity he sticks with, never the same one twice running (a plain moment until one is baked).
                if let family=nextFamily ?? activities.filter({ $0.name != lastFamily }).randomElement() ?? activities.first {
                    nextFamily=nil;lastFamily=family.name;startActivity(family);return
                }
                pendingRoutine=nextMoment;nextMoment=nil
            case .moment: pendingRoutine=nextMoment;nextMoment=nil
            case .nap,.sleep:
                if seated { play("Sleep_Down") } else { sleepPending=true;play("Sit_Down") }
                return
            case .baseline,.wake: break
            }
        }
        if !near,let name=pendingRoutine,let routine=repertoire.routines[name],art.clips[name] != nil {
            if routine.seated != seated { play(routine.seated ? "Sit_Down":"Stand_Up");return }
            pendingRoutine=nil;repertoire.started(name)
            // A pick made while this one waited (a seat change first) may be this very routine.
            if nextFidget==name { nextFidget=nil }
            if nextMoment==name { nextMoment=nil }
            play(name);return
        }
        loop(seated ? "Desk_Idle":"Standing_Idle")
    }
    private func startActivity(_ family:ActivityFamily,length:Double?=nil,begin:Bool=true) {
        let parts=[family.start]+family.middles+[family.finish]
        let durations=Dictionary(uniqueKeysWithValues:parts.compactMap { name in
            art.clips[name].map { (name,Double($0.frames)/Double($0.fps)) } })
        let run=ActivityRun(family:family,length:length ?? Double.random(in:calm.timing.activity),durations:durations)
        if let first=run.upcoming { art.prepareRoutine(first) }   // a no-op when calm life decoded it ahead
        activity=run
        if begin { chooseNext() }
    }
    /// "Preview reading": a session of that activity now, as calm life starts one (a routine under
    /// way finishes first). `length` pins the session for the checks.
    func previewActivity(_ name:String,length:Double?=nil) {
        guard let family=activities.first(where:{ $0.name==name }),waiting.isEmpty,!feeding,!away,!travelling,
              pickupFrame==nil,dropping==nil,activity==nil else { return }
        lastActivity=clock;wakeIfNeeded();pendingRoutine=nil
        startActivity(family,length:length,begin:canInterruptForCompany)
    }
    @available(macOS 14.0, *)
    @objc private func displayFrame(_ link: CADisplayLink) {
        advance(to:link.targetTimestamp)
    }
    func advance(to timestamp:Double) {
        tickTime=timestamp;tick();tickTime=nil
    }
    /// Runs `body` as if it happened at `timestamp`, on the clock `advance(to:)` drives: for replaying
    /// updates and carries against simulated time (the checks).
    func at(_ timestamp:Double,_ body:()->Void) {
        tickTime=timestamp;body();tickTime=nil
    }
    /// The note waiting at his feet (leaning, or flat after the march) and where it is drawn, if any.
    var noteAtFeet:(beat:SignBeat,rect:CGRect)? {
        guard ladder.boardAtFeet,let place=restPlacement else { return nil }
        return (ladder.restingBoard,place.rect)
    }
    @objc private func tick() {
        onTick?(clock)
        if let ends = calmPreviewEnds, clock >= ends { calmPreviewEnds = nil; calm.retime(.live, now: clock) }
        if away || travelling { return }
        if clock-squishedAt<0.5 { needsDisplay=true }
        if hanging != nil {
            swing();return
        }
        if pickupFrame != nil {
            if clock-dragBegan>=PetView.clickHold { lift() }
            return
        }
        if let drop=dropping {
            let elapsed=max(0,clock-dropTime)
            if elapsed<drop.duration {
                dropAge=elapsed
                let point=drop.position(at:elapsed),offset=convert(CGPoint.zero,to:nil)
                window?.setFrameOrigin(CGPoint(x:point.x-offset.x,y:point.y-offset.y))
                needsDisplay=true;return
            }
            dropping=nil;padWindow(false);window?.setFrameOrigin(drop.home)
            clip=DeskDrop.clip
            started=dropTime+drop.duration-Double(DeskDrop.contactFrame)/60
            frameNumber=DeskDrop.contactFrame;refreshFrame()
            if ladder.boardAtFeet { restPlacement=(picture,mirrored) }   // the note is back at his feet, where he landed
            onMoved?()
        }
        if shot != nil { treatFlight() }
        if cutFrom != nil { needsDisplay=true }
        if previewAlert != nil && clock > previewEnds { previewAlert=nil; ladder.timing = .live }
        if let info = art.clips[clip] {
            let index = max(0,Int((clock - started) * Double(info.fps)+0.000001))
            if index >= info.frames { chooseNext() }
            else if index != frameNumber { frameNumber = index; refreshFrame() }
        }
        if pickupFrame == nil, let window = window {
            let p = convert(window.mouseLocationOutsideOfEventStream,from:nil)
            var hit = false
            if picture.contains(p) {
                let x = min(31, max(0, Int((mirrored ? 1 - (p.x-picture.minX)/picture.width : (p.x-picture.minX)/picture.width) * 32)))
                let y = min(31, max(0, Int((1 - (p.y-picture.minY)/picture.height) * 32)))
                hit = alpha[(y*32 + x)*4 + 3] > 36
            }
            if window.ignoresMouseEvents == hit { window.ignoresMouseEvents = !hit }
            noticePointer(onFur:hit,nearby:picture.insetBy(dx:-12,dy:-12).contains(p),at:clock)
        }
    }
    /// What Croco has written on his board. The sign ladder sets it per alert.
    var signMessage=SignMessage(main:"need ur OK!",sub:"tamagocode",seed:1)
    private var signCache:(key:String,plan:SignInkPlan,reference:CGFloat)?
    private func signOverlay(for info:Clip,name:String,frame:Int)->SignOverlay? {
        guard let rows=info.routine?.board,let font=art.signFont else { return nil }
        var message=signMessage
        var ink=info.routine?.ink
        // The protest sign swaps to HELLOOO at the clip's swap beat, while its back is to you.
        if name=="Life_SignMarch",let swap=ink?.first(where:{ $0.count==3 && $0[2]==0 }) {
            message=SignMessage(main:SignMessages.marching(frame:frame,swap:(swap[0]+swap[1])/2,before:message.main),
                                sub:message.sub,seed:message.seed,subFallback:message.subFallback)
            ink=ink?.filter { $0.count==3 && $0[2] != 0 }
        }
        if let alert=alertSummary,alert.count>1,let sub=SignMessages.project(for:alert,now:clock) {
            message=SignMessage(main:message.main,sub:sub,seed:message.seed,
                                subFallback:SignMessages.source(for:alert,now:clock))
        }
        let key="\(name)|\(message.main)|\(message.sub ?? "")|\(message.subFallback ?? "")|\(message.seed)"
        if signCache?.key != key {
            signCache=(key,SignLayout.layout(message,font:font,aspect:SignLayout.boardAspect),
                       SignProjection.reference(rows,scale:194))
        }
        guard let cache=signCache else { return nil }
        return SignOverlay(plan:cache.plan,reveal:SignOverlay.reveal(ink:ink,frame:frame),reference:cache.reference)
    }
    override func draw(_ dirtyRect: NSRect) {
        NSColor.clear.setFill()
        dirtyRect.fill(using: .copy)
        let footprint = groundShadow(NSRect(x:72,y:9,width:99,height:10),
                                     in:picture,clip:clip,frame:frameNumber,routine:art.clips[clip]?.routine).offsetBy(dx:(picture.minX-petPicture.minX)/0.64,dy:0)
        let shadow = NSBezierPath(ovalIn:footprint)
        if let carry=hanging {
            carry.draw(in:picture,mirrored:mirrored)
            return
        }
        if let drop=dropping {
            let elapsed=dropAge,here=global(.zero)
            let base=footprint.offsetBy(dx:(drop.home.x-here.x)/scale,dy:(drop.home.y-here.y)/scale)
            color(0x1c2720,0.16*smooth(elapsed/drop.duration)).setFill();NSBezierPath(ovalIn:base).fill()
            drop.draw(in:picture,mirrored:mirrored,at:elapsed)
            return
        }
        color(0x1c2720, 0.16).setFill(); shadow.fill()
        if let img=artFrame,let info=art.clips[clip],let ctx=NSGraphicsContext.current?.cgContext {
            // A pat squishes him about his feet; the note at his feet, drawn after, stays put.
            let s=squishScale
            ctx.saveGState()
            ctx.translateBy(x:footprint.midX,y:footprint.midY);ctx.scaleBy(x:s.width,y:s.height)
            ctx.translateBy(x:-footprint.midX,y:-footprint.midY)
            drawIdleActor(img,name:clip,frame:frameNumber,in:picture,mirrored:mirrored,info:info,props:art.props,
                          sign:signOverlay(for:info,name:clip,frame:frameNumber))
            ctx.restoreGState()
        }
        // While a request waits, the board stays at his feet with its message: leaning where he set
        // it down, or lying flat where the march threw it. Answered, it stays until he poofs it
        // (PutAwayGround's row: gone, the puff's age).
        let rest=ladder.restingBoard.clip
        let poof=clip=="Life_SignPutAwayGround" ? art.clips[clip]?.routine?.accent.flatMap { $0.indices.contains(frameNumber) ? $0[frameNumber] : nil } : nil
        let noteWaits=(ladder.boardAtFeet && !clip.hasPrefix("Life_Sign")) || (poof.map { $0.count==2 && $0[0]<0.5 } ?? false)
        if let place=restPlacement,let info=art.clips[rest],info.frames>0 {
            let drawNote={ drawRestingBoard(name:rest,info:info,props:self.art.props,in:place.rect,mirrored:place.mirrored,
                                            sign:self.signOverlay(for:info,name:rest,frame:info.frames-1)) }
            if let row=poof,row.count==2,row[1]>=0,let board=info.routine?.board?.last {
                poofNote(board:board,in:place.rect,mirrored:place.mirrored,age:row[1],poof:art.poof,drawNote:drawNote)
            } else if noteWaits {
                drawNote()
            }
        }
        if let info=art.clips[clip],info.routine?.sockets != nil {
            IdleBerry.sample(clip:clip,info:info,frame:frameNumber,picture:picture,
                            perch:CGRect(origin:.zero,size:designSize),mirrored:mirrored)?.drawHeldOrFlying(
                                using:art.props,sprite:artFrame,routine:info.routine,frame:frameNumber,in:picture,mirrored:mirrored)
        }
        if let info=art.clips[clip] { drawAccents(clip,frameNumber,in:picture,mirrored:mirrored,info:info) }
        if let cut=cutFrom {
            let u=(clock-cut.at)/PetView.cutFade
            if u>=1 { cutFrom=nil }
            else { cut.image.draw(in:bounds,from:.zero,operation:.sourceOver,fraction:CGFloat(1-smooth(u)),respectFlipped:true,hints:nil) }
        }
    }
    private func padWindow(_ expand: Bool) {
        guard padded != expand,let window else { return }
        let factor=scale
        var logical=NSRect(origin:.zero,size:designSize)
        if expand, let surface=selected {
            let pin=surface.grip(in:picture,mirrored:mirrored),r=surface.radius*picture.width
            logical=logical.union(CGRect(x:pin.x-r,y:pin.y-r,width:2*r,height:2*r)).integral
        }
        let current=window.frame
        let rect=CGRect(x:current.minX+(logical.minX-bounds.minX)*factor,
                        y:current.minY+(logical.minY-bounds.minY)*factor,
                        width:(logical.width*factor).rounded(),height:(logical.height*factor).rounded())
        window.setFrame(rect,display:false);setFrameSize(rect.size);bounds=logical;padded=expand
    }
    private func resumeFrame() { started=clock-Double(frameNumber)/Double(art.clips[clip]?.fps ?? 60) }
    func cancelCarry() {
        let home=dropping?.home
        if hanging != nil { NSCursor.pop() }
        if pickupFrame != nil || dropping != nil { resumeFrame() }
        hanging=nil;dropping=nil;selected=nil;pickupFrame=nil;padWindow(false)
        if let home { window?.setFrameOrigin(home) }
    }
    override func mouseDown(with event:NSEvent) { if let window { beginDrag(at:window.convertPoint(toScreen:event.locationInWindow)) } }
    func beginDrag(at point:CGPoint) {
        guard !travelling,!away,!feeding,dropping==nil,let window,let image=artFrame else { return }
        cancelCarry()
        let p=convert(window.convertPoint(fromScreen:point),from:nil)
        let x=(p.x-picture.minX)/picture.width,y=(picture.maxY-p.y)/picture.height
        guard x>=0,x<1,y>=0,y<1 else {return}
        let pin=CGPoint(x:mirrored ? 1-x : x,y:y)
        guard let bytes=image.dataProvider?.data,let base=CFDataGetBytePtr(bytes),
              base[min(image.height-1,Int(y*Double(image.height)))*image.bytesPerRow + min(image.width-1,Int(pin.x*Double(image.width)))*4+3]>30,
              let surface=CarrySurface(art:art,clip:clip,index:frameNumber,image:image,pin:pin) else { return }
        selected=surface;pickupFrame=window.frame;dragBegan=clock
        mouseStart=point;dragPoint=point;lastActivity=clock
    }
    override func mouseDragged(with event:NSEvent) { if let window { drag(to:window.convertPoint(toScreen:event.locationInWindow)) } }
    func drag(to point:CGPoint) {
        dragPoint=point
        if hypot(point.x-mouseStart.x,point.y-mouseStart.y)>PetView.clickSlop { lift() }
    }
    private func lift() {
        guard pickupFrame != nil,hanging==nil,let surface=selected else {return}
        pinchCursor.push();padWindow(true);activity=nil   // a carry drops what he was doing
        hanging=BellyDrag(surface:surface,at:mouseStart,time:clock-1/60);swing()
        _=ladder.next(now:clock,alert:alertSummary,quiet:isQuiet,carried:true)
    }
    private func swing() {
        guard let window,var carry=hanging else {return}
        let grab=convert(carry.surface.grip(in:picture,mirrored:mirrored),to:nil)
        let origin=CGPoint(x:dragPoint.x-grab.x,y:dragPoint.y-grab.y)
        if hypot(window.frame.minX-origin.x,window.frame.minY-origin.y)>0.4 { window.setFrameOrigin(origin) }
        carry.step(to:dragPoint,time:clock,scale:scale,mirrored:mirrored);hanging=carry;needsDisplay=true
    }
    override func mouseUp(with event:NSEvent) {
        if let window { release(at:window.convertPoint(toScreen:event.locationInWindow)) }
    }
    func release(at point:CGPoint) {
        guard let pickup=pickupFrame else { return }
        // A quick release can arrive before AppKit delivers a drag event.
        if hanging==nil { drag(to:point) }
        if hanging != nil { dragPoint=point;swing();NSCursor.pop() }
        let drop=hanging
        pickupFrame=nil;hanging=nil;selected=nil;lastActivity=clock;resumeFrame()
        guard let drop else { pat();return }
        if drop.phase == .cradled && waiting.isEmpty { attention.touch() }

        // Land the visible pet. A roaming idle can be a few steps away from
        // the center of the unpadded window where the pickup began.
        let roam=(picture.minX-petPicture.minX)*pickup.width/designSize.width
        let landing=pickup.offsetBy(dx:point.x-mouseStart.x+roam,dy:point.y-mouseStart.y)
        let home=visibleDeskOrigin(landing,onScreenAt:point)
        dropping=DeskDrop(carry:drop,from:global(.zero),home:home,scale:scale)
        dropTime=clock;dropAge=0;window?.ignoresMouseEvents=true;needsDisplay=true
    }
    override func swipe(with event: NSEvent) {
        guard !travelling, !padded, abs(event.deltaX)>abs(event.deltaY), event.deltaX != 0 else { return }
        onDismiss?(event.deltaX<0 ? -1 : 1)
    }
    override func scrollWheel(with event: NSEvent) {
        guard !travelling, !padded, event.hasPreciseScrollingDeltas, event.momentumPhase.isEmpty else { return }
        if event.phase.contains(.began) || clock-lastScroll>0.25 { scrollDistance=0 }
        lastScroll=clock
        if abs(event.scrollingDeltaX)>abs(event.scrollingDeltaY) { scrollDistance+=event.scrollingDeltaX }
        if abs(scrollDistance)>38 {
            let direction: CGFloat = scrollDistance<0 ? -1 : 1
            scrollDistance=0; onDismiss?(direction)
        }
    }
    override func rightMouseDown(with event: NSEvent) { if !padded { onMenu?(event) } }
}
