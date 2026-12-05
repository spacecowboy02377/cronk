import Foundation

/// Everything Croco writes on his board, in his voice: lowercase, short, a doodled heart.
/// Each phrase is at most 12 characters so it reads at Classic size.
enum SignMessages {
    static let approval=["need ur OK!","ur OK pls!","OK? pls!"]
    static let question=["a question!","u there?","quick q!"]
    static let done=["done! ♥","all done! ♥","ta-da! ♥"]
    static let march="HELLOOO"
    static let berries="MORE BERRY!"
    static func count(_ n:Int)->String { "\(n) need u!" }

    /// Every fixed phrase, for the readability check.
    static var authored:[String] { approval+question+done+[march,berries,count(9),count(12)] }

    /// The main line for a new alert run. It stays the same while the run lasts.
    static func main(for alert:AlertSummary, pick:inout VariantPicker)->String {
        if alert.count>1 { return count(alert.count) }
        let pool=alert.kind == .approval ? approval : question
        return pool[pick.next(alert.kind == .approval ? "approval" : "question",count:pool.count)]
    }

    static func finished(pick:inout VariantPicker)->String {
        done[pick.next("done",count:done.count)]
    }

    /// The protest sign keeps the note's own words until the clip's text-swap frame (the note's
    /// back is to you then), and reads HELLOOO from there on.
    static func marching(frame:Int, swap:Int, before:String)->String { frame<swap ? before : march }

    /// The run's main line once a beat has played: after the march the note keeps reading HELLOOO.
    static func run(after beat:SignBeat, main:String)->String { beat == .march ? march : main }

    /// The small line: the project, rotating every 3 s when several are waiting.
    static func project(for alert:AlertSummary, now:Double)->String? {
        guard !alert.projects.isEmpty else { return nil }
        return alert.projects[Int(max(0,now)/3)%alert.projects.count]
    }

    /// The source of the project `project(for:now:)` shows: the small line's fallback.
    static func source(for alert:AlertSummary, now:Double)->String? {
        guard !alert.projects.isEmpty else { return nil }
        let i=Int(max(0,now)/3)%alert.projects.count
        return alert.sources.indices.contains(i) ? alert.sources[i] : nil
    }
}

/// Picks a variant without repeating the previous pick for the same key.
struct VariantPicker {
    private var random:SplitMix64
    private var last:[String:Int]=[:]
    init(seed:UInt64) { random=SplitMix64(seed:seed) }
    mutating func next(_ key:String, count:Int)->Int {
        guard count>1 else { return 0 }
        var choice=Int(random.next()%UInt64(count))
        if choice==last[key] { choice=(choice+1+Int(random.next()%UInt64(count-1)))%count }
        last[key]=choice
        return choice
    }
}
