import Foundation

// Pure checks for Croco's calm life: the scheduler that decides what he does when nothing else
// wants him. Decisions come once a second; the dice always roll the middle of a range.
var failures=0
func check(_ ok:@autoclosure ()->Bool,_ what:String,line:Int = #line) {
    if !ok() { failures+=1; FileHandle.standardError.write(Data("Calm check failed at line \(line): \(what)\n".utf8)) }
}
let middle:(ClosedRange<Double>)->Double = { $0.lowerBound+($0.upperBound-$0.lowerBound)/2 }

/// Runs the scheduler from `from` to `to`, a decision a second, keeping him asleep from a nap or
/// away-sleep until it says wake. Returns each second's beat.
func run(_ calm:inout CalmLife,from:Double=0,to:Double,working:Bool=false,near:(Double)->Bool={ _ in false },
         inputIdle:(Double)->Double={ _ in 0 },asleep start:Bool=false)->[(Double,CalmBeat)] {
    var beats:[(Double,CalmBeat)]=[], asleep=start
    for t in stride(from:from,through:to,by:1) {
        let beat=calm.next(now:t,working:working,near:near(t),inputIdle:inputIdle(t),asleep:asleep)
        if beat == .nap || beat == .sleep { asleep=true }
        if beat == .wake { asleep=false }
        beats.append((t,beat))
    }
    return beats
}
let starts:Set<CalmBeat>=[.fidget,.moment,.activity,.nap]

func wokeUpReschedulesNaps() {
    // Something else woke him (an alert, your cursor): the scheduler hears of it, so naps still
    // come later and nothing bursts out right after.
    var calm=CalmLife(now:0,roll:middle)
    let beats=run(&calm,to:600)
    guard let nap=beats.first(where: { $0.1 == .nap })?.0 else { check(false,"he naps");return }
    calm.wokeUp(now:nap+10)
    let after=run(&calm,from:nap+11,to:nap+11+800)
    check(after.contains { $0.1 == .nap },"he naps again later")
    check(after.prefix(14).allSatisfy { $0.1 == .baseline },"he breathes after waking")
}
func calmStartsQuiet() {
    var calm=CalmLife(now:0,roll:middle)
    check(run(&calm,to:14).allSatisfy { $0.1 == .baseline },"the first 14 s are calm")
}
func fidgetsSpaceOut() {
    var calm=CalmLife(now:0,roll:middle)
    let beats=run(&calm,to:600).filter { starts.contains($0.1) }
    let fidgets=zip(beats,beats.dropFirst()).filter { $0.0.1 == .fidget && $0.1.1 == .fidget }
    check(!fidgets.isEmpty,"fidgets happen")
    check(fidgets.allSatisfy { (15...40).contains($0.1.0-$0.0.0) },"fidgets 15-40 s apart")
}
func momentsAreRare() {
    var idle=CalmLife(now:0,roll:middle), busy=CalmLife(now:0,roll:middle)
    let free=run(&idle,to:900).filter { $0.1 == .moment || $0.1 == .activity }.count
    let working=run(&busy,to:900,working:true).filter { $0.1 == .moment || $0.1 == .activity }.count
    check((2...7).contains(free),"2-7 bigger moments in 15 minutes (\(free))")
    check(working<free,"fewer while you work (\(working) vs \(free))")
}
func workingSpacesMoments() {
    var calm=CalmLife(now:0,roll:middle)
    let moments=run(&calm,to:1800,working:true).filter { $0.1 == .moment }.map(\.0)
    check(moments.count>=2,"moments still come while you work")
    check(zip(moments,moments.dropFirst()).allSatisfy { $1-$0>=240 },"at least 4 minutes apart while you work")
}
func napsComeAndEnd() {
    var calm=CalmLife(now:0,roll:middle)
    let beats=run(&calm,to:1000)
    guard let nap=beats.first(where: { $0.1 == .nap })?.0 else { check(false,"he naps");return }
    check((360...720).contains(nap),"a nap 6-12 minutes into calm (\(nap))")
    guard let wake=beats.first(where: { $0.0>nap && $0.1 == .wake })?.0 else { check(false,"he wakes");return }
    check((60...180).contains(wake-nap),"sleeps 1-3 minutes (\(wake-nap))")
    check(beats.filter { $0.0>nap && $0.0<wake }.allSatisfy { $0.1 == .sleep },"asleep until then")
}
func nearWakesHim() {
    var calm=CalmLife(now:0,roll:middle)
    let beats=run(&calm,to:1000)
    guard let nap=beats.first(where: { $0.1 == .nap })?.0 else { check(false,"he naps");return }
    var later=calm
    check(later.next(now:nap+5,working:false,near:true,inputIdle:0,asleep:true) == .wake,"your cursor wakes him")
}
func awaySleepWaitsForYou() {
    var calm=CalmLife(now:0,roll:middle)
    check(calm.next(now:20,working:false,near:false,inputIdle:301,asleep:false) == .sleep,"asleep when you're away")
    let back=run(&calm,from:21,to:621,asleep:true)
    check(back.allSatisfy { $0.1 == .sleep },"coming back to the Mac doesn't wake him")
    check(calm.next(now:622,working:false,near:true,inputIdle:0,asleep:true) == .wake,"your cursor does")
}
func nearHoldsEverything() {
    var calm=CalmLife(now:0,roll:middle)
    _=run(&calm,to:26)
    check(calm.next(now:28,working:false,near:true,inputIdle:0,asleep:false) == .baseline,"nothing starts while you're near")
    let after=run(&calm,from:29,to:33)
    check(after.allSatisfy { $0.1 == .baseline },"nor for 5 s after you leave")
    check(run(&calm,from:34,to:40).contains { $0.1 == .fidget },"then he carries on")
}
func noBurstAfterAJump() {
    var calm=CalmLife(now:0,roll:middle)
    _=run(&calm,to:100)
    let after=run(&calm,from:4000,to:4060)
    check(after.filter { starts.contains($0.1) }.count<=1,"one thing after a long jump, not a burst")
}

func previewIsLiveSpedUp() {
    // The preview is his day at six times speed, so Walter can watch a whole cycle in 3 minutes.
    let live=CalmTiming.live, fast=CalmTiming.preview
    func sixth(_ r:ClosedRange<Double>)->ClosedRange<Double> { r.lowerBound/6...r.upperBound/6 }
    check(fast.fidget==sixth(live.fidget) && fast.moment==sixth(live.moment),"fidgets and moments a sixth")
    check(fast.momentWorking==sixth(live.momentWorking),"working moments a sixth")
    check(fast.napEvery==sixth(live.napEvery) && fast.napLength==sixth(live.napLength),"naps a sixth")
    check(fast.settle==live.settle/6,"settle a sixth")
    // Away is about you, not his day: watching the preview without touching the mouse mustn't
    // put him to sleep after 50 s.
    check(fast.away==live.away,"away stays 5 minutes")
    check(fast.activity==live.activity,"an activity session keeps its length")
}
func activitiesMixIn() {
    // Walter: reading "not more than 1 minute", and "we still want variety": one bigger moment in
    // three is an activity he sticks with, the others stay his varied routines.
    check(CalmTiming.live.activity==30...60,"a session lasts 30-60 s")
    var calm=CalmLife(now:0,roll:middle)
    let big=run(&calm,to:3600).map(\.1).filter { $0 == .moment || $0 == .activity }
    check(big.count>=9,"enough bigger moments in an hour (\(big.count))")
    check(big.enumerated().allSatisfy { ($0.offset%3==2) == ($0.element == .activity) },"every third is an activity (\(big))")
}
func activityEndBreathes() {
    // A session runs up to a minute, long enough for a fidget to fall due: when it ends he breathes
    // first rather than going straight into another routine.
    var calm=CalmLife(now:0,roll:middle),began:Double?
    for t in stride(from:0.0,through:3600,by:1) where began==nil {
        if calm.next(now:t,working:false,near:false,inputIdle:0,asleep:false) == .activity { began=t }
    }
    guard let began else { check(false,"an activity comes");return }
    // Calm life isn't asked while he reads (the activity plays its pieces), only when it ends.
    calm.finished(now:began+60)
    check(run(&calm,from:began+61,to:began+74).allSatisfy { $0.1 == .baseline },"he breathes after an activity")
}
func retimeRestartsTheSchedule() {
    // Switching timing re-rolls what's due from now, so a preview shows moments and a nap at once
    // rather than waiting out the live schedule.
    var calm=CalmLife(now:0,roll:middle)
    _=run(&calm,to:100)
    calm.retime(.preview,now:100)
    check(calm.timing == .preview,"the preview timing is in force")
    let fast=run(&calm,from:101,to:280)
    check(fast.contains { $0.1 == .moment },"a moment within the preview")
    check(fast.contains { $0.1 == .nap },"a nap within the preview")
    calm.retime(.live,now:281)
    check(run(&calm,from:282,to:296).allSatisfy { $0.1 == .baseline },"back to live, he breathes first")
}

let reading=ActivityFamily(name:"Read",start:"Calm_Read_Start",middles:["Calm_Read_Chuckle","Calm_Read_Nod","Calm_Read_Page"],
                           finish:"Calm_Read_Finish",seated:true)
let threeSeconds=Dictionary(uniqueKeysWithValues:(reading.middles+[reading.start,reading.finish]).map { ($0,3.0) })
func activityShape() {
    // He sticks with an activity: a start, middles strung together until the length is reached, a finish.
    var run=ActivityRun(family:reading,length:30,durations:threeSeconds,roll:middle)
    var segments:[String]=[]
    while let next=run.next(endEarly:false) { segments.append(next); if segments.count>40 { break } }
    check(segments.first==reading.start && segments.last==reading.finish,"start first, finish last (\(segments))")
    let middles=segments.dropFirst().dropLast()
    // The length bounds the whole session, opening and closing included: never past Walter's minute.
    check(segments.count*3<=30 && middles.count==8,"start, 8 middles and the finish fill 30 s (\(middles.count))")
    check(middles.allSatisfy(reading.middles.contains),"only middles between")
    check(!zip(middles,middles.dropFirst()).contains { $0 == $1 },"no middle twice running")
    check(run.next(endEarly:false)==nil,"over after the finish")
}
func upcomingIsWhatPlaysNext() {
    // The app decodes only the next piece while this one plays (a sheet is up to 0.24 s to decode;
    // preloading the whole family stalled the first piece 0.9 s): the run picks it ahead.
    var run=ActivityRun(family:reading,length:30,durations:threeSeconds,roll:middle)
    check(run.upcoming==reading.start,"the start comes first")
    var pieces=0,matched=true
    while let expected=run.upcoming {
        if run.next(endEarly:false) != expected { matched=false;break }
        pieces+=1
    }
    check(matched && pieces==10,"each piece is the one announced (\(pieces))")
    check(run.next(endEarly:false)==nil && run.upcoming==nil,"nothing after the finish")
}
func knowsAnActivityComesNext() {
    // So the app can decode that session's opening ahead, as it does a moment's routine.
    var calm=CalmLife(now:0,roll:middle)
    var right=0,wrong=0
    for t in stride(from:0.0,through:3600,by:1) {
        let expected=calm.activityIsNext
        let beat=calm.next(now:t,working:false,near:false,inputIdle:0,asleep:false)
        if beat == .moment || beat == .activity { if expected == (beat == .activity) { right+=1 } else { wrong+=1 } }
    }
    check(wrong==0 && right>=9,"told ahead which bigger moment is an activity (\(right) right, \(wrong) wrong)")
}
func activityEndsEarly() {
    // Something needs him (your cursor, an alert): the current segment ends, then the finish, then done.
    var run=ActivityRun(family:reading,length:30,durations:threeSeconds,roll:middle)
    _=run.next(endEarly:false);_=run.next(endEarly:false);_=run.next(endEarly:false)
    check(run.next(endEarly:true)==reading.finish,"the finish comes next")
    check(run.next(endEarly:true)==nil,"then nothing")
    var unstarted=ActivityRun(family:reading,length:30,durations:threeSeconds,roll:middle)
    check(unstarted.next(endEarly:true)==nil,"a run that never started doesn't start")
}
func familiesNeedThreeMiddles() {
    let clips=["Calm_Read_Start":true,"Calm_Read_Page":true,"Calm_Read_Chuckle":true,"Calm_Read_Nod":true,"Calm_Read_Finish":true,
               "Calm_Box_Start":false,"Calm_Box_Jab":false,"Calm_Box_Weave":false,"Calm_Box_Finish":false]
    let found=ActivityFamily.families(clips)
    check(found==[reading],"reading counts, boxing with two middles doesn't (\(found.map(\.name)))")
    var noFinish=clips;noFinish["Calm_Read_Finish"]=nil
    check(ActivityFamily.families(noFinish).isEmpty,"no finish, no family")
}

calmStartsQuiet()
activityShape()
activityEndsEarly()
upcomingIsWhatPlaysNext()
knowsAnActivityComesNext()
familiesNeedThreeMiddles()
previewIsLiveSpedUp()
activitiesMixIn()
activityEndBreathes()
retimeRestartsTheSchedule()
wokeUpReschedulesNaps()
fidgetsSpaceOut()
momentsAreRare()
workingSpacesMoments()
napsComeAndEnd()
nearWakesHim()
awaySleepWaitsForYou()
nearHoldsEverything()
noBurstAfterAJump()
if failures>0 { exit(1) }
print("Passed calm life: quiet start, fidgets, rare moments, naps, away-sleep, noticing, no bursts, preview, activities.")
