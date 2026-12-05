import AppKit
import QuartzCore

// Checks for the sign during an alert that the older checks (main.swift) don't cover: handwriting,
// preloading, per-project turns, a real request over the preview, and carrying him mid-alert.
// Time is simulated through PetView.at / advance(to:), so nothing here waits for a real minute.

/// These checks run on their own Art, so the sheets they load and evict never change the shared
/// art's caches that the plate checks (propPinChecks) read.
let alertArt=try! Art(folder:resources)
func spare()->PetView { atTheMac(PetView(art:alertArt)) }

var alertFailures=[String]()
/// Records the failure and goes on, so one run lists every broken expectation.
func expect(_ ok:@autoclosure ()->Bool,_ what:String) {
    if !ok() { alertFailures.append(what);FileHandle.standardError.write(Data("Alert check failed: \(what)\n".utf8)) }
}
func milliseconds(_ body:()->Void)->Double {
    let start=CACurrentMediaTime();body();return (CACurrentMediaTime()-start)*1000
}
func turn(_ kind:String,_ project:String)->Update {
    Update(total:0,waiting:[],events:[Activity(kind:kind,source:"Claude",project:project,action:nil,amount:nil)],busy:kind=="work")
}

func handwritingChecks() {
    // Review: the seed carried the beat, so the same note's letters shifted at every beat. One seed per
    // message: the note he writes, holds up, sets down and jabs at keeps the same handwriting.
    let pet=spare(),t0=CACurrentMediaTime()
    pet.at(t0) { pet.update(status([waiting("seed")])) }
    var seeds=[String:UInt64]()
    var t=t0
    while t<t0+32 {
        pet.advance(to:t)
        if pet.clip.hasPrefix("Life_Sign"),seeds[pet.clip]==nil { seeds[pet.clip]=pet.signMessage.seed }
        t+=0.1
    }
    for beat in ["Life_SignWrite","Life_SignHold","Life_SignSetDown","Life_SignPoint"] { expect(seeds[beat] != nil,"\(beat) played") }
    expect(Set(seeds.values).count==1,"one handwriting seed through write, hold, set-down and point: \(seeds)")
}

func preloadChecks() {
    // Review: the first beat hitched twice (its body sheet at frame 0, its note plate at first sight).
    // A fresh request preloads Write, a finished long turn preloads Done, while he is still standing up.
    func settled(_ name:String,_ cold:Art)->(body:Double,plate:Double) {
        let info=cold.clips[name]!
        let body=milliseconds { _=cold.frame(name,0) }
        var plate=Double.infinity
        for f in 0..<info.frames {
            let start=CACurrentMediaTime()
            let found=cold.props.frame(name,f,bodyPixels:info.side) != nil
            if found { plate=(CACurrentMediaTime()-start)*1000;break }
        }
        return (body,plate)
    }
    let writeArt=try! Art(folder:resources)
    let waiter=atTheMac(PetView(art:writeArt))
    waiter.update(status([waiting("preload")]))
    RunLoop.current.run(until:Date().addingTimeInterval(1.5))
    let write=settled("Life_SignWrite",writeArt)
    print(String(format:"First Write frame %.2f ms, first note plate %.2f ms after a fresh request.",write.body,write.plate))
    expect(write.body<5,"Write's body sheet is ready when the request has stood him up (\(write.body) ms)")
    expect(write.plate<5,"Write's first note plate is ready too (\(write.plate) ms)")

    let doneArt=try! Art(folder:resources)
    let worker=atTheMac(PetView(art:doneArt)),t0=CACurrentMediaTime()
    worker.at(t0) { worker.update(turn("work","preload")) }
    worker.at(t0+25) { worker.update(turn("done","preload")) }
    RunLoop.current.run(until:Date().addingTimeInterval(1.5))
    let done=settled("Life_SignDone",doneArt)
    print(String(format:"First Done frame %.2f ms, first note plate %.2f ms after a long turn ends.",done.body,done.plate))
    expect(done.body<5,"Done's body sheet is ready after a long turn (\(done.body) ms)")
    expect(done.plate<5,"Done's first note plate is ready too (\(done.plate) ms)")
}

func turnLengthChecks() {
    // Review: one global start meant a short turn in project B earned "done!" because A had worked 10 minutes.
    let pet=spare(),t0=CACurrentMediaTime()
    pet.at(t0) { pet.update(turn("work","alpha")) }
    pet.at(t0+23) { pet.update(turn("work","beta")) }
    pet.at(t0+25) { pet.update(turn("done","beta")) }                 // beta's turn took 2 s
    expect(walk(pet,from:t0+25,to:t0+45) { $0.clip=="Life_SignDone" }==nil,"a short turn in beta earns no done, whatever alpha did")
    pet.at(t0+46) { pet.update(turn("done","alpha")) }                // alpha's took 46 s
    expect(walk(pet,from:t0+46,to:t0+60) { $0.clip=="Life_SignDone" } != nil,"alpha's long turn earns its done")
    // The same project name under another source is another turn.
    let other=spare(),s0=CACurrentMediaTime()
    other.at(s0) { other.update(Update(total:0,waiting:[],events:[Activity(kind:"work",source:"Codex",project:"alpha",action:nil,amount:nil)],busy:true)) }
    other.at(s0+30) { other.update(turn("done","alpha")) }
    expect(walk(other,from:s0+30,to:s0+45) { $0.clip=="Life_SignDone" }==nil,"Claude's alpha never started: no done from Codex's turn")
}

func previewChecks() {
    // Review: a real request during the 26 s preview was shadowed by the practice alert and inherited
    // the preview's run ("need ur OK!"). A real request ends the preview and restarts the run.
    let pet=spare(),t0=CACurrentMediaTime()
    pet.at(t0) { pet.previewSign() }
    guard let shown=walk(pet,from:t0,to:t0+14,until:{ $0.clip=="Life_SignHold" }) else { expect(false,"the preview shows its note");return }
    expect(SignMessages.approval.contains(pet.signMessage.main),"the preview says an approval phrase (\(pet.signMessage.main))")
    pet.at(shown) { pet.update(status([waiting("real question")])) }
    let wrote=walk(pet,from:shown,to:shown+14,until:{ $0.clip=="Life_SignWrite" })
    expect(wrote != nil,"the real request restarts the run with a new note")
    expect(SignMessages.question.contains(pet.signMessage.main),"the note carries the question's words, not the preview's (\(pet.signMessage.main))")
    // The preview can name its project (the launch video signs "my-app"); by default it keeps its own.
    let named=spare(),n0=CACurrentMediaTime()
    named.at(n0) { named.previewSign(project:"my-app") }
    expect(walk(named,from:n0,to:n0+14,until:{ $0.clip=="Life_SignHold" }) != nil && named.signMessage.sub=="my-app",
           "the preview's note names the project it was given (\(named.signMessage.sub ?? "none"))")
}

// MARK: carrying him mid-alert

func carryRig()->(pet:PetView,panel:NSPanel) {
    let pet=spare()
    let panel=NSPanel(contentRect:NSRect(x:300,y:300,width:244,height:224),styleMask:[.borderless],backing:.buffered,defer:false)
    panel.contentView=pet
    pet.setClock(active:false)           // the checks drive the clock
    return (pet,panel)
}
/// A point on screen over an opaque pixel of his current frame, near its middle.
func bodyPoint(_ pet:PetView,_ panel:NSPanel)->CGPoint? {
    guard let image=alertArt.frame(pet.clip,pet.frameNumber),let bytes=image.dataProvider?.data,let base=CFDataGetBytePtr(bytes) else { return nil }
    var best:(d:CGFloat,x:Int,y:Int)?
    for y in 0..<image.height {
        for x in 0..<image.width where base[image.bytesPerRow*y+4*x+3]>230 {
            let d=hypot(CGFloat(x)-CGFloat(image.width)/2,CGFloat(y)-CGFloat(image.height)*0.6)
            if best==nil || d<best!.d { best=(d,x,y) }
        }
    }
    guard let best else { return nil }
    let u=(CGFloat(best.x)+0.5)/CGFloat(image.width),v=(CGFloat(best.y)+0.5)/CGFloat(image.height)
    let local=CGPoint(x:petPicture.minX+(pet.mirrored ? 1-u:u)*petPicture.width,y:petPicture.maxY-v*petPicture.height)
    return panel.convertPoint(toScreen:pet.convert(local,to:nil))
}
/// Picks him up at `time`, lets him dangle (answering the alert meanwhile if asked), and sets him down; returns when he has landed.
func carried(_ pet:PetView,_ panel:NSPanel,at time:Double,answering:Bool)->Double {
    guard let pin=bodyPoint(pet,panel) else { expect(false,"a point on his body to pick him up by");return time }
    let moved=CGPoint(x:pin.x+30,y:pin.y+20)
    pet.at(time) { pet.beginDrag(at:pin);pet.drag(to:moved) }
    expect(pet.isCarrying,"he is picked up")
    var now=time
    while now<time+1 { now+=0.1;pet.advance(to:now) }
    if answering { pet.at(now) { pet.update(status([])) } }
    pet.at(now) { pet.release(at:moved) }
    let landing=now
    while now<landing+1.6 { now+=0.1;pet.advance(to:now) }
    expect(!pet.isCarrying,"he has landed")
    return now
}

func carryChecks() {
    func start(_ pet:PetView,_ t0:Double) { pet.at(t0) { pet.update(status([waiting("carry")])) } }
    func notePlays(_ pet:PetView,from:Double,for span:Double,_ clips:Set<String>)->Bool {
        walk(pet,from:from,to:from+span) { clips.contains($0.clip) } != nil
    }

    // A scenario that cannot reach its stage reports it and leaves the others to run.
    func scenario(_ body:()->Void) { body() }
    // Leaning at his feet: picked up and put down, the note is back as it was, with no set-down replay.
    scenario {
        let (pet,panel)=carryRig(),t0=CACurrentMediaTime()
        start(pet,t0)
        guard let ready=walk(pet,from:t0,to:t0+24,until:{ $0.noteAtFeet?.beat == .rest && $0.clip=="Standing_Idle" }) else { expect(false,"the note leans at his feet");return }
        let landed=carried(pet,panel,at:ready,answering:false)
        expect(pet.noteAtFeet?.beat == .rest,"leaning note: back at his feet as it was")
        if let place=pet.noteAtFeet?.rect { expect(abs(place.minX-petPicture.minX)<0.5 && abs(place.minY-petPicture.minY)<0.5,"the note is where he landed") }
        expect(!notePlays(pet,from:landed,for:5,["Life_SignSetDown"]),"no set-down replay after the carry")
        expect(pet.noteAtFeet?.beat == .rest,"still leaning")
        panel.orderOut(nil)
    }
    // Flat after the march: stays flat.
    scenario {
        let (pet,panel)=carryRig(),t0=CACurrentMediaTime()
        start(pet,t0)
        guard let ready=walk(pet,from:t0,to:t0+100,until:{ $0.noteAtFeet?.beat == .march && $0.clip=="Standing_Idle" }) else { expect(false,"the note lies flat after the march");return }
        let landed=carried(pet,panel,at:ready,answering:false)
        expect(pet.noteAtFeet?.beat == .march,"flat note: back at his feet, still flat")
        expect(!notePlays(pet,from:landed,for:5,["Life_SignSetDown"]),"the flat note is not set down leaning")
        expect(pet.noteAtFeet?.beat == .march,"and it stays flat")
        panel.orderOut(nil)
    }
    // In his paws (showing it): on landing he sets it down, as before.
    scenario {
        let (pet,panel)=carryRig(),t0=CACurrentMediaTime()
        start(pet,t0)
        guard let ready=walk(pet,from:t0,to:t0+12,until:{ $0.clip=="Life_SignHold" }) else { expect(false,"he holds up the note");return }
        let landed=carried(pet,panel,at:ready,answering:false)
        expect(pet.noteAtFeet==nil,"the note he was holding is not at his feet yet")
        expect(notePlays(pet,from:landed,for:8,["Life_SignSetDown"]),"holding it, he sets it down on landing")
        panel.orderOut(nil)
    }
    // Answered while he dangles: nothing to tidy, so no put-away and no leftover note.
    func answered(_ name:String,stage:@escaping (PetView)->Bool) {
        scenario {
            let (pet,panel)=carryRig(),t0=CACurrentMediaTime()
            start(pet,t0)
            guard let ready=walk(pet,from:t0,to:t0+24,until:stage) else { expect(false,"\(name): the stage is reached");return }
            let landed=carried(pet,panel,at:ready,answering:true)
            expect(!pet.clip.hasPrefix("Life_SignPutAway"),"answered while carried (\(name)): no put-away on landing")
            expect(!notePlays(pet,from:landed,for:8,["Life_SignPutAway","Life_SignPutAwayGround"]),"answered while carried (\(name)): no put-away afterwards")
            expect(pet.noteAtFeet==nil,"answered while carried (\(name)): no note is left at his feet")
            panel.orderOut(nil)
        }
    }
    answered("at his feet") { $0.noteAtFeet?.beat == .rest && $0.clip=="Standing_Idle" }
    answered("holding it") { $0.clip=="Life_SignHold" }
}

func alertEdgeChecks() {
    handwritingChecks()
    preloadChecks()
    turnLengthChecks()
    previewChecks()
    carryChecks()
    check(alertFailures.isEmpty)
    print("Passed one handwriting per note, preloaded first beats, per-project done, a real request over the preview, and carrying him mid-alert.")
}
