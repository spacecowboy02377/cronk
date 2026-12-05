import Foundation

/// One beat of Croco's sign acting. Each beat plays one baked clip.
enum SignBeat:Int,Equatable {
    case write, show, rest, point, march, done, putAway, putAwayGround
    var clip:String { "Life_Sign"+["Write","Hold","SetDown","Point","March","Done","PutAway","PutAwayGround"][rawValue] }
    /// The beats that can follow this one, which the app preloads as it starts: each beat's sheets
    /// take up to ~0.6 s to decode (the march's), a visible freeze if they load as it plays. Two
    /// at most, the sheets the caches hold besides the one playing.
    var upcoming:[SignBeat] {
        switch self {
        case .write: return [.show]
        case .show: return [.rest,.putAway]
        case .rest,.point: return [self == .rest ? .point : .march,.putAwayGround]
        case .march: return [.putAwayGround]
        case .done: return [.putAway]
        case .putAway,.putAwayGround: return []
        }
    }
}

/// What is waiting on you, boiled down to what the sign needs.
struct AlertSummary:Equatable {
    enum Kind:Equatable { case approval, question }
    let kind:Kind
    let count:Int
    let projects:[String]
    let firstSeen:Double
    /// The source ("Claude", "Codex") of each project, in the same order: the small line's fallback
    /// when a project's name has letters his handwriting doesn't have.
    var sources:[String]=[]
}

/// Seconds that shape the ladder. `preview` compresses it for "Preview the sign".
struct SignTiming {
    var restAfter=4.0, pointAt=25.0, marchAt=75.0, pointCooldown=20.0
    var doneMinTurn=20.0, doneCooldown=90.0
    static let live=SignTiming()
    static let preview=SignTiming(restAfter:2, pointAt:9, marchAt:16, pointCooldown:60,
                                  doneMinTurn:0, doneCooldown:0)
}

/// Croco can't talk, so he writes. The ladder decides the next sign beat whenever a clip ends:
/// write to himself → show you → set it at his feet → jab at it there (25 s) → protest march (75 s),
/// which ends with him throwing it down flat at his feet, where it lies until you answer: he
/// marches once per alert.
/// A pat means "I've seen it": he calms down and the board waits at his feet until you answer.
struct SignLadder {
    var timing=SignTiming.live
    private(set) var boardAtFeet=false
    /// The beat whose last frame is the note at his feet: leaning where SetDown left it, or lying
    /// flat where the march threw it.
    private(set) var restingBoard=SignBeat.rest
    private enum Phase { case idle, writing, showing, resting, afterDone }
    private var phase=Phase.idle
    private var runStart:Double?
    private var showSince = -Double.infinity, lastPoint = -Double.infinity, marched=false
    private var lastDone = -Double.infinity
    private var calm=false, pendingDone=false, interrupted=false, restart=false
    /// The note was at his feet when he was picked up: it reappears there as it was when he lands.
    private var carriedAtFeet=false

    /// True while the sign has something to do, so the pet should stand and listen to the ladder.
    func wantsStage(alert:AlertSummary?)->Bool {
        alert != nil || runStart != nil || pendingDone || phase == .afterDone
    }

    mutating func next(now:Double, alert:AlertSummary?, quiet:Bool, carried:Bool)->SignBeat? {
        if carried {
            // The note stays where it was (the app draws nothing of it while he dangles); on landing
            // it is back at his feet as it was, or, if it was in his paws, he sets it down again.
            if runStart != nil && !interrupted { interrupted=true; carriedAtFeet=boardAtFeet }
            return nil
        }
        guard let alert else { return settle() }
        if restart { restart=false; runStart=nil }
        guard let start=runStart else {
            runStart=now; phase = .writing; boardAtFeet=false; calm=false; interrupted=false
            lastPoint = -.infinity; marched=false; restingBoard = .rest; pendingDone=false
            return .write
        }
        if interrupted {
            interrupted=false
            if carriedAtFeet { return nil }
            return rest()
        }
        // Escalation counts from when this run began, so an alert that was already old
        // at launch still starts with writing instead of jumping to the march.
        let age=now-max(alert.firstSeen,start)
        switch phase {
        case .idle, .afterDone, .writing:
            phase = .showing; showSince=now
            return .show
        case .showing:
            return calm || now-showSince>=timing.restAfter ? rest() : .show
        case .resting:
            if calm || quiet { return nil }
            if age>=timing.marchAt && !marched {
                // He marches with it and throws it down flat at his feet: nothing to set down after,
                // and it lies there until you answer.
                marched=true; restingBoard = .march
                return .march
            }
            if age>=timing.pointAt && age<timing.marchAt && now-lastPoint>=timing.pointCooldown {
                // He jabs the note where it rests: it stays at his feet, nothing to set down after.
                lastPoint=now
                return .point
            }
            return nil
        }
    }

    /// A new request arrived mid-run: the run restarts at its next beat, so he writes and shows a
    /// note for everything now waiting, and a pat's calm or the one march don't silence it.
    mutating func newRequest() {
        if runStart != nil { restart=true }
    }

    /// He was sent away: the run ends and the note goes with him. A request still waiting when he
    /// comes back starts a fresh run.
    mutating func endRun() {
        runStart=nil; phase = .idle; boardAtFeet=false; restingBoard = .rest
        calm=false; interrupted=false; carriedAtFeet=false; restart=false; pendingDone=false
    }

    /// A pat during an alert: no more escalation for this run.
    mutating func patted(now:Double) {
        if runStart != nil { calm=true }
    }

    /// A turn finished with nothing waiting: a long enough one earns a proud "done!".
    mutating func finished(now:Double, turnLength:Double) {
        guard runStart == nil, turnLength>=timing.doneMinTurn, now-lastDone>=timing.doneCooldown else { return }
        pendingDone=true; lastDone=now
    }

    private mutating func rest()->SignBeat {
        phase = .resting; boardAtFeet=true; restingBoard = .rest
        return .rest
    }

    /// Nothing is waiting: tidy up the board, or show a finished turn.
    private mutating func settle()->SignBeat? {
        if runStart != nil {
            // In his paws he tucks it behind his back; waiting at his feet, it poofs away there.
            // Answered while he was carried, there is no note to tidy: it went when he was lifted.
            let atFeet=boardAtFeet, carried=interrupted
            runStart=nil; calm=false; interrupted=false; carriedAtFeet=false; boardAtFeet=false
            phase = .idle
            if !carried { return atFeet ? .putAwayGround : .putAway }
        }
        if pendingDone {
            pendingDone=false; phase = .afterDone
            return .done
        }
        if phase == .afterDone {
            phase = .idle
            return .putAway
        }
        return nil
    }
}
