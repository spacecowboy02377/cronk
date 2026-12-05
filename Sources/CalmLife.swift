import Foundation

/// The rhythm of Croco's calm life, in seconds. Each range is drawn from afresh every time,
/// so no two stretches of his day run alike. Tuned by feel with Walter; this is the one place.
struct CalmTiming: Equatable {
    var fidget: ClosedRange<Double> = 15...40           // a small quiet routine
    var moment: ClosedRange<Double> = 120...300         // a bigger routine, or an activity
    var momentWorking: ClosedRange<Double> = 240...480  // the same while a coding session is busy
    var napEvery: ClosedRange<Double> = 360...720       // calm time between naps
    var napLength: ClosedRange<Double> = 60...180       // a nap, unless your cursor wakes him
    var away: Double = 300                              // no keyboard or mouse input: he sleeps
    var settle: Double = 5                              // quiet after your cursor leaves him
    var activity: ClosedRange<Double> = 30...60         // a session of an activity (Walter: not over a minute)
    var activityEvery = 3                               // one bigger moment in three is an activity
    static let live = CalmTiming()
    /// "Preview calm life": his whole day at six times speed.
    static let preview = CalmTiming.live.sped(by: 6)

    /// His rhythm sped up; `away` stays, since it's about you, not his day (watching the preview
    /// without touching the mouse mustn't put him to sleep).

    func sped(by factor: Double) -> CalmTiming {
        func f(_ r: ClosedRange<Double>) -> ClosedRange<Double> { r.lowerBound/factor...r.upperBound/factor }
        return CalmTiming(fidget: f(fidget), moment: f(moment), momentWorking: f(momentWorking),
                          napEvery: f(napEvery), napLength: f(napLength), away: away, settle: settle/factor,
                          activity: activity, activityEvery: activityEvery)   // a session plays its clips at normal speed
    }
}

/// What he does next, when nothing else (an alert, a berry, a carry) wants him.
enum CalmBeat: Equatable { case baseline, fidget, moment, activity, nap, sleep, wake }

/// Croco as calm company: mostly just there, a fidget now and then, a bigger moment every few
/// minutes, naps he takes on his own, asleep when you're away. Your cursor resting on him comes
/// first: nothing starts while it's there, and it wakes him. Pure, with an injected clock and dice.
struct CalmLife {
    var timing: CalmTiming
    private let roll: (ClosedRange<Double>) -> Double
    private var nextFidget: Double, nextMoment: Double, nextNap: Double
    private var napEnd: Double?                  // set while he naps; nil awake or in away-sleep
    private var lastNear = -Double.infinity
    private var momentsSinceActivity = 0
    /// The next bigger moment will be an activity: the app decodes its opening ahead.
    var activityIsNext: Bool { momentsSinceActivity + 1 >= timing.activityEvery }

    init(now: Double, timing: CalmTiming = .live,
         roll: @escaping (ClosedRange<Double>) -> Double = { Double.random(in: $0) }) {
        self.timing = timing; self.roll = roll
        nextFidget = now + roll(timing.fidget)
        nextMoment = now + roll(timing.moment)
        nextNap = now + roll(timing.napEvery)
    }

    /// Called at each decision point (a clip ending, a loop turning over).
    mutating func next(now: Double, working: Bool, near: Bool, inputIdle: Double, asleep: Bool) -> CalmBeat {
        if near { lastNear = now }
        if asleep {
            let napOver = napEnd.map { now >= $0 } ?? false
            if near || (napOver && inputIdle < timing.away) { wokeUp(now: now); return .wake }
            return .sleep
        }
        if inputIdle >= timing.away { napEnd = nil; return .sleep }      // away: sleeps until you come near
        if now - lastNear <= timing.settle { return .baseline }        // a full settle after you leave
        if now >= nextNap {
            napEnd = now + roll(timing.napLength); nextNap = .infinity   // set again when he wakes
            return .nap
        }
        if now >= nextMoment {
            nextMoment = now + roll(working ? timing.momentWorking : timing.moment)
            breathe(now)
            momentsSinceActivity += 1
            if momentsSinceActivity >= timing.activityEvery { momentsSinceActivity = 0; return .activity }
            return .moment
        }
        if now >= nextFidget {
            nextFidget = now + roll(timing.fidget)
            return .fidget
        }
        return .baseline
    }

    /// New timing, and a fresh schedule from now in it: a preview shows his day at once instead of
    /// waiting out the old one (a nap under way ends on the new clock too).
    mutating func retime(_ timing: CalmTiming, now: Double) {
        self.timing = timing
        nextFidget = now + roll(timing.fidget)
        nextMoment = now + roll(timing.moment)
        nextNap = now + roll(timing.napEvery)
        if napEnd != nil { napEnd = now + roll(timing.napLength) }
    }

    /// He woke, whatever woke him (his own nap ending, your cursor, an alert): the next nap is a
    /// fresh calm spell away, and he breathes before anything else.
    mutating func wokeUp(now: Double) {
        napEnd = nil
        nextNap = now + roll(timing.napEvery)
        breathe(now)
    }

    /// An activity he stuck with has ended (it ran up to a minute, or something needed him).
    mutating func finished(now: Double) { breathe(now) }

    /// After a bigger beat (a moment, waking up) he breathes before anything else: no fidget right
    /// behind it, and whatever fell due meanwhile (a long nap, the Mac asleep) waits a fidget's
    /// interval rather than bursting out back to back.
    private mutating func breathe(_ now: Double) {
        let floor = now + roll(timing.fidget)
        nextFidget = max(nextFidget, floor)
        if nextMoment <= now { nextMoment = floor }
    }
}

/// An activity he sticks with, like reading: a start, middles he strings together, a finish. Every
/// boundary shares one pose, so any middle can follow the start or another middle.
struct ActivityFamily: Equatable {
    let name: String, start: String, middles: [String], finish: String, seated: Bool

    /// The families among clips of family "Activity" (name → seated), named `Calm_<Name>_Start`,
    /// `Calm_<Name>_<Middle>` and `Calm_<Name>_Finish`. A family needs at least three middles to count.
    static func families(_ activityClips: [String: Bool]) -> [ActivityFamily] {
        var parts = [String: [String]]()
        for clip in activityClips.keys {
            let pieces = clip.split(separator: "_", maxSplits: 2).map(String.init)
            guard pieces.count == 3, pieces[0] == "Calm" else { continue }
            parts[pieces[1], default: []].append(pieces[2])
        }
        return parts.keys.sorted().compactMap { name in
            let start = "Calm_\(name)_Start", finish = "Calm_\(name)_Finish"
            let middles = parts[name]!.filter { $0 != "Start" && $0 != "Finish" }.sorted().map { "Calm_\(name)_\($0)" }
            guard let seated = activityClips[start], activityClips[finish] != nil, middles.count >= 3 else { return nil }
            return ActivityFamily(name: name, start: start, middles: middles, finish: finish, seated: seated)
        }
    }
}

/// One run of an activity: the start, then middles (never the same twice running) while the
/// session, finish included, still fits in `length` seconds, then the finish. Asked at each segment's end; `endEarly` (something
/// needs him) skips straight to the finish.
struct ActivityRun {
    let family: ActivityFamily
    private let length: Double
    private let durations: [String: Double]
    private let roll: (ClosedRange<Double>) -> Double
    private var filled = 0.0
    private var last: String?
    private var ahead: String?       // picked as the piece before it began, so it can decode meanwhile
    private var finished = false

    init(family: ActivityFamily, length: Double, durations: [String: Double],
         roll: @escaping (ClosedRange<Double>) -> Double = { Double.random(in: $0) }) {
        self.family = family; self.length = length; self.durations = durations; self.roll = roll
    }

    /// Nothing has played yet (a seat change may still come first).
    var fresh: Bool { last == nil }
    /// The piece `next(endEarly: false)` plays next: the app decodes only this one ahead.
    var upcoming: String? { finished ? nil : last == nil ? family.start : ahead }

    mutating func next(endEarly: Bool) -> String? {
        if finished { return nil }
        if endEarly && last == nil { finished = true; return nil }   // never started: nothing to wind down
        let piece = endEarly ? family.finish : upcoming ?? family.finish
        last = piece
        if piece == family.finish { finished = true; ahead = nil; return piece }
        filled += durations[piece] ?? 0
        ahead = pick(after: piece)
        return piece
    }

    /// A middle that isn't the one just played, while it and the finish still fit; else the finish.
    private func pick(after piece: String) -> String {
        let choices = family.middles.filter { $0 != piece }
        let pick = choices[min(choices.count - 1, Int(roll(0...Double(choices.count))))]
        let room = length - filled - (durations[family.finish] ?? 0)
        return (durations[pick] ?? 0) > room ? family.finish : pick
    }
}
