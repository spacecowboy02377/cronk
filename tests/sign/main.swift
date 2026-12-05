import AppKit

// Pure checks for Croco's sign: handwriting, layout and projection onto the board.
// Usage: .build/check-sign <fonts dir> <art dir>
func check(_ ok:@autoclosure ()->Bool,_ what:String,line:Int = #line) {
    if !ok() { FileHandle.standardError.write(Data("Sign check failed at line \(line): \(what)\n".utf8));exit(1) }
}
let fonts=URL(fileURLWithPath:CommandLine.arguments[1])
let artFolder=URL(fileURLWithPath:CommandLine.arguments[2])
let font=try SignFont(svg:fonts.appendingPathComponent("relief-singleline/ReliefSingleLineSVG-Regular.svg"),
                      extras:artFolder.appendingPathComponent("sign/glyphs.svg"))
// A board facing you at Classic size: sign_acting BOARD_W x BOARD_H in 194-pt plate points.
let faceWidth:CGFloat=0.80*194/1.42, faceHeight:CGFloat=0.40*194/1.42
let aspect=faceWidth/faceHeight
func points(_ plan:SignInkPlan,part:Int? = nil)->[CGPoint] {
    plan.strokes.filter { part==nil || $0.part==part! }.flatMap(\.points)
}
func length(_ line:[CGPoint])->CGFloat {
    zip(line,line.dropFirst()).reduce(0) { $0+hypot($1.1.x-$1.0.x,$1.1.y-$1.0.y) }
}

func testParsesCubicAndRelative() {
    let lines=SVGPath.polylines("M0 0 c 10 0 10 10 0 10 z",tolerance:0.5)
    check(lines.count==1,"one subpath")
    check(lines[0].first==lines[0].last,"z closes the subpath")
    check(lines[0].count>4,"the curve is flattened")
    let open=SVGPath.polylines("M10 0h5v5l-5 5M30 30s10 0 10 10",tolerance:0.5)
    check(open.count==2 && open[0].last==CGPoint(x:10,y:10),"relative h, v and l")
}
func testFontHasNeededGlyphs() {
    for c in "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789!?.,'·…♥" {
        check(font.glyph(c) != nil,"glyph \(c)")
    }
    check(font.glyph(SignLayout.berry) != nil,"berry glyph")
}
func testLongProjectNameFitsFace() {
    let plan=SignLayout.layout(SignMessage(main:"need ur OK!",sub:"a-very-long-project-name-2026",seed:7),font:font,aspect:aspect)
    check(points(plan).allSatisfy { (0.06...0.94).contains($0.x) && (0.04...0.96).contains($0.y) },"inside the face")
    check(SignLayout.fitted("a-very-long-project-name-2026",limit:18).hasSuffix("…") == false &&
          SignLayout.fitted("a-very-long-project-name-2026",limit:18).contains("…"),"middle-truncated")
    check(SignLayout.fitted("api",limit:18)=="api","short names untouched")
}
func testManyWaitingFits() {
    let plan=SignLayout.layout(SignMessage(main:"12 need u!",sub:"api",seed:3),font:font,aspect:aspect)
    check(points(plan,part:0).allSatisfy { (0.06...0.94).contains($0.x) },"count line fits")
}
func testWobbleIsDeterministic() {
    let m=SignMessage(main:"done! ♥",sub:nil,seed:42)
    let a=points(SignLayout.layout(m,font:font,aspect:aspect)),b=points(SignLayout.layout(m,font:font,aspect:aspect))
    let c=points(SignLayout.layout(SignMessage(main:"done! ♥",sub:nil,seed:43),font:font,aspect:aspect))
    check(a==b,"same seed, same handwriting")
    check(a != c,"another message gets its own wobble")
}
let front=Quad(tl:CGPoint(x:40,y:120),tr:CGPoint(x:150,y:126),br:CGPoint(x:150,y:62),bl:CGPoint(x:40,y:58))
let frontArea=SignProjection.area(front)
func testMirroredQuadReadsLeftToRight() {
    let map=SignProjection.homography(to:SignProjection.readable(front,mirrored:true))
    let left=map(CGPoint(x:0,y:0.5)),right=map(CGPoint(x:1,y:0.5))
    // The canonical space is flipped x -> 194-x when he faces the other way.
    check(194-left.x < 194-right.x,"reads left to right after the mirror")
    let plain=SignProjection.homography(to:front)
    check(plain(CGPoint(x:0,y:0))==front.tl && plain(CGPoint(x:1,y:1)).x==front.br.x,"corners map exactly")
}
func testBackFaceHidden() {
    let back=Quad(tl:front.tr,tr:front.tl,br:front.bl,bl:front.br)
    check(SignProjection.faceVisible(front,reference:frontArea),"front is visible")
    check(!SignProjection.faceVisible(back,reference:frontArea),"back shows no text")
}
func testEdgeOnHidden() {
    let thin=Quad(tl:CGPoint(x:90,y:120),tr:CGPoint(x:92.5,y:121),br:CGPoint(x:92.5,y:61),bl:CGPoint(x:90,y:58))
    check(!SignProjection.faceVisible(thin,reference:frontArea),"edge-on board shows no text")
}
func testFlatBoardThinsTheInk() {
    // A board tipped flat on the desk shows its words squashed: the marker thins with it, or the
    // strokes pile into a dark band. Facing you, or turned sideways, the ink keeps its width.
    let front=Quad(tl:CGPoint(x:0,y:60),tr:CGPoint(x:120,y:60),br:CGPoint(x:120,y:0),bl:CGPoint(x:0,y:0))
    let flat=Quad(tl:CGPoint(x:0,y:12),tr:CGPoint(x:120,y:12),br:CGPoint(x:120,y:0),bl:CGPoint(x:0,y:0))
    let turned=Quad(tl:CGPoint(x:0,y:60),tr:CGPoint(x:60,y:62),br:CGPoint(x:60,y:2),bl:CGPoint(x:0,y:0))
    check(abs(SignProjection.inkWidth(front)-120)<0.5,"facing you, the ink keeps its width")
    check(abs(SignProjection.inkWidth(turned)-hypot(60,2))<0.5,"turned sideways, as before: the top edge")
    let w=SignProjection.inkWidth(flat)
    check(w>40 && w<65,"tipped flat, the marker thins with the squash")
}
func testRevealOrder() {
    let plan=SignLayout.layout(SignMessage(main:"need ur OK!",sub:nil,seed:1),font:font,aspect:aspect)
    let total=plan.strokes.filter { $0.part==0 }.map { length($0.points) }.reduce(0,+)
    let half=MarkerBrush.revealed(plan,reveal:[0:0.5]).filter { $0.part==0 }.map { length($0.points) }.reduce(0,+)
    check(abs(half-total/2)<total*0.01,"half the reveal draws half the ink")
    check(MarkerBrush.revealed(plan,reveal:[0:0]).allSatisfy { $0.part != 0 },"nothing before the pen starts")
}
func testReadabilityBar() {
    let plan=SignLayout.layout(SignMessage(main:"need ur OK!",sub:"tamagocode",seed:5),font:font,aspect:aspect)
    check(plan.capHeight(part:0)*faceHeight>=9,"main line cap height >= 9 pt at Classic size")
    check(plan.capHeight(part:1)*faceHeight>=6,"sub line cap height >= 6 pt at Classic size")
}

func drawable(_ text:String)->Bool { text.allSatisfy { $0.isWhitespace || font.glyph($0) != nil } }
func testUndrawableProjectNamesFallBack() {
    // Review: a Cyrillic, Japanese or emoji project name laid out as blank gaps (his font has no such
    // letters). The small line then says the session's source, or is dropped when there is none.
    let names=["проект","データ","🐊 api","api-проект"]
    for name in names {
        let withSource=SignMessage(main:"need ur OK!",sub:name,seed:7,subFallback:"Claude")
        let line=SignLayout.subLine(withSource,font:font,aspect:aspect)
        check(line == "Claude","\(name): falls back to the source name")
        let plan=SignLayout.layout(withSource,font:font,aspect:aspect)
        check(plan.capHeight(part:1)>0 && points(plan,part:1).count>0,"\(name): the source is written")
        let bare=SignMessage(main:"need ur OK!",sub:name,seed:7)
        check(SignLayout.subLine(bare,font:font,aspect:aspect) == nil,"\(name): no source, no small line")
        let none=SignLayout.layout(bare,font:font,aspect:aspect)
        check(none.capHeight(part:1)==0 && points(none,part:1).isEmpty,"\(name): nothing is drawn for the small line")
        check(points(none,part:0).count>0,"\(name): the main line stays")
    }
    check(SignLayout.subLine(SignMessage(main:"need ur OK!",sub:"tamagocode",seed:1,subFallback:"Codex"),font:font,aspect:aspect) == "tamagocode",
          "a name he can write is kept")
    check(SignLayout.subLine(SignMessage(main:"need ur OK!",sub:"my api",seed:1),font:font,aspect:aspect) == "my api","spaces are fine")
    check(drawable(SignLayout.subLine(SignMessage(main:"x",sub:"データ",seed:1,subFallback:"Codex"),font:font,aspect:aspect) ?? ""),
          "every glyph of the line exists")
}
func testWideNamesKeepAReadableSize() {
    // Review: an 18-character wide name shrank the small line to ~3.8 pt. It keeps at least half the
    // main line's size and is middle-truncated instead, still inside the face.
    for name in ["WWWWWWWWWWWWWWWWWWWW","MMMMMMMMMMMMMMMMMMMMMMMM","mmmmwwwwmmmmwwwwmmmmwwww"] {
        let plan=SignLayout.layout(SignMessage(main:"need ur OK!",sub:name,seed:4),font:font,aspect:aspect)
        let ratio=plan.capHeight(part:1)/plan.capHeight(part:0)
        check(ratio>=SignLayout.subFloor-0.001,"\(name): the small line keeps \(SignLayout.subFloor) of the main line (is \(ratio))")
        check(plan.capHeight(part:1)*faceHeight>=4.5,"\(name): at least 4.5 pt at Classic size")
        check(points(plan).allSatisfy { (0.06...0.94).contains($0.x) && (0.04...0.96).contains($0.y) },"\(name): inside the face")
        check(SignLayout.subLine(SignMessage(main:"need ur OK!",sub:name,seed:4),font:font,aspect:aspect)!.contains("…"),"\(name): truncated, not shrunk")
    }
    let long=SignLayout.layout(SignMessage(main:"12 need u!",sub:"a-very-long-project-name-2026",seed:3),font:font,aspect:aspect)
    check(long.capHeight(part:1)/long.capHeight(part:0)>=SignLayout.subFloor-0.001,"a long ordinary name keeps the floor too")
}

testParsesCubicAndRelative()
testFontHasNeededGlyphs()
testUndrawableProjectNamesFallBack()
testWideNamesKeepAReadableSize()
testLongProjectNameFitsFace()
testManyWaitingFits()
testWobbleIsDeterministic()
testMirroredQuadReadsLeftToRight()
testBackFaceHidden()
testEdgeOnHidden()
testFlatBoardThinsTheInk()
testRevealOrder()
testReadabilityBar()
print("Passed handwriting, layout, projection, reveal and readability checks.")

// MARK: the sign ladder
func alert(_ firstSeen:Double,count:Int=1)->AlertSummary {
    AlertSummary(kind:.approval,count:count,projects:["tamagocode"],firstSeen:firstSeen)
}
func ladderOpensWithWriteThenShow() {
    var l=SignLadder()
    check(l.next(now:0,alert:alert(0),quiet:false,carried:false) == .write,"opens by writing")
    check(l.next(now:5,alert:alert(0),quiet:false,carried:false) == .show,"then shows")
}
func ladderRestsAfterShow() {
    var l=SignLadder()
    _=l.next(now:0,alert:alert(0),quiet:false,carried:false); _=l.next(now:5,alert:alert(0),quiet:false,carried:false)
    check(l.next(now:7.5,alert:alert(0),quiet:false,carried:false) == .show,"keeps showing before 4 s")
    check(l.next(now:9,alert:alert(0),quiet:false,carried:false) == .rest,"sets it down after 4 s")
    check(l.boardAtFeet,"the board waits at his feet")
    check(l.next(now:12,alert:alert(0),quiet:false,carried:false) == nil,"then waits quietly")
}
func walkLadder(_ l:inout SignLadder,to end:Double,quiet:Bool=false)->[(Double,SignBeat)] {
    var beats:[(Double,SignBeat)]=[]
    var t=0.0
    while t<=end {
        if let b=l.next(now:t,alert:alert(0),quiet:quiet,carried:false) { beats.append((t,b)) }
        t+=1
    }
    return beats
}
func ladderPointsAt25() {
    var l=SignLadder()
    let beats=walkLadder(&l,to:130)
    let points=beats.filter { $0.1 == .point }.map(\.0), marches=beats.filter { $0.1 == .march }.map(\.0)
    check(points.first.map { (25...26).contains($0) } ?? false,"first point at 25 s")
    check(points.allSatisfy { $0<75 },"no pointing once he marches")
    check(marches.first.map { (75...76).contains($0) } ?? false,"marches at 75 s")
    check(marches.count==1,"marches once: the note then lies flat until you answer")
}
func pointLeavesTheBoardAtHisFeet() {
    // He jabs the note where it rests, so nothing sets it down again afterwards.
    var l=SignLadder()
    let beats=walkLadder(&l,to:60)
    guard let point=beats.first(where: { $0.1 == .point })?.0 else { check(false,"he points"); return }
    check(!beats.contains { $0.0>point && $0.1 == .rest },"no set-down after pointing")
    check(l.boardAtFeet,"the board stays at his feet while he points")
}
func marchLeavesTheBoardAtHisFeet() {
    // He finishes the march by throwing the note down flat at his feet: nothing sets it down after,
    // and it lies there, flat, until you answer, so he marches once per alert.
    var l=SignLadder()
    var beats:[(Double,SignBeat)]=[]
    for t in stride(from:0.0,through:400.0,by:1.0) {
        if let b=l.next(now:t,alert:alert(0),quiet:false,carried:false) { beats.append((t,b)) }
        if t==70 { check(l.restingBoard == .rest,"the note leans where SetDown left it before the march") }
    }
    guard let march=beats.first(where: { $0.1 == .march })?.0 else { check(false,"he marches"); return }
    check(!beats.contains { $0.0>march && $0.1 == .rest },"no set-down after the march")
    check(beats.filter { $0.1 == .march }.count==1,"one march per alert")
    check(l.boardAtFeet && l.restingBoard == .march,"the note lies flat where the march threw it")
}
func patStopsEscalation() {
    var l=SignLadder()
    _=walkLadder(&l,to:30)
    l.patted(now:30)
    let later=walkLadder(&l,to:200).filter { $0.0>30 }
    check(!later.contains { $0.1 == .point || $0.1 == .march },"calm after a pat")
    check(l.boardAtFeet,"board stays at his feet")
}
func quietCapsAtRest() {
    var l=SignLadder()
    let beats=walkLadder(&l,to:120,quiet:true)
    check(beats.contains { $0.1 == .rest } && !beats.contains { $0.1 == .march || $0.1 == .point },"quiet stops at the board on the floor")
}
func beatsPreloadWhatCanFollow() {
    // Each sign beat loads its body and note sheets as it starts; the march's take ~0.6 s, a
    // visible freeze. So each beat names the beats that can follow it, and the app preloads them.
    check(SignBeat.write.upcoming == [.show],"write -> show")
    check(SignBeat.show.upcoming == [.rest,.putAway],"show -> set down, or put away if answered")
    check(SignBeat.rest.upcoming == [.point,.putAwayGround],"set down -> point, or poof")
    check(SignBeat.point.upcoming == [.march,.putAwayGround],"point -> march, or poof")
    check(SignBeat.march.upcoming == [.putAwayGround],"march -> poof")
    check(SignBeat.done.upcoming == [.putAway],"done -> put away")
    check(SignBeat.putAway.upcoming.isEmpty && SignBeat.putAwayGround.upcoming.isEmpty,"the last beats")
    for beat in [SignBeat.write,.show,.rest,.point,.march,.done] { check(beat.upcoming.count<=2,"two sheets cached at most") }
}
func newRequestRestartsTheRun() {
    // Review: a second request mid-run went unannounced; a pat's calm and the one march outlived the
    // request they belonged to. A new request restarts the run: he writes and shows a new note.
    var l=SignLadder()
    _=walkLadder(&l,to:30);l.patted(now:30)
    l.newRequest()
    check(l.next(now:31,alert:alert(0,count:2),quiet:false,carried:false) == .write,"patted: a new request writes a new note")
    var m=SignLadder()
    _=walkLadder(&m,to:90)
    m.newRequest()
    check(m.next(now:91,alert:alert(0,count:2),quiet:false,carried:false) == .write,"marched: a new request writes a new note")
    var beats:[SignBeat]=[]
    for t in stride(from:92.0,through:200,by:1) {
        if let b=m.next(now:t,alert:alert(91,count:2),quiet:false,carried:false) { beats.append(b) }
    }
    check(beats.contains(.point) && beats.contains(.march),"the new run escalates again")
}
func hidingEndsTheRun() {
    // Review: dismissed mid-alert, he came back beside the old note. Hiding ends the run.
    var l=SignLadder()
    _=walkLadder(&l,to:30);check(l.boardAtFeet,"board at his feet")
    l.endRun()
    check(!l.boardAtFeet && !l.wantsStage(alert:nil),"no note left, nothing to tidy")
    check(l.next(now:40,alert:alert(35),quiet:false,carried:false) == .write,"back with a request: a fresh run")
}
func ladderClearsIntoPutAway() {
    // Answered while the note waits at his feet (here, flat after the march): it poofs away there.
    var l=SignLadder()
    _=walkLadder(&l,to:76)
    check(l.next(now:90,alert:nil,quiet:false,carried:false) == .putAwayGround,"answered: poof the note at his feet")
    check(l.next(now:92,alert:nil,quiet:false,carried:false) == nil,"then back to normal")
    check(!l.boardAtFeet,"no board left behind")
}
func ladderPutsAwayTheNoteInHand() {
    // Answered while he still holds it up (writing or showing): he tucks it behind his back.
    var l=SignLadder()
    _=walkLadder(&l,to:2)
    check(!l.boardAtFeet,"he holds it up")
    check(l.next(now:3,alert:nil,quiet:false,carried:false) == .putAway,"answered: tuck it away")
}
func ladderPausesWhileCarried() {
    // Carried while he holds the note (showing it): nothing while he dangles, and on landing he sets it down.
    var l=SignLadder()
    _=walkLadder(&l,to:3)
    check(!l.boardAtFeet,"he is holding it")
    check(l.next(now:4,alert:alert(0),quiet:false,carried:true) == nil,"no sign while he dangles")
    check(l.next(now:6,alert:alert(0),quiet:false,carried:true) == nil,"still none")
    check(l.next(now:12,alert:alert(0),quiet:false,carried:false) == .rest,"lands and sets the board down")
    check(l.boardAtFeet && l.restingBoard == .rest,"the note is at his feet")
}
func ladderCarryKeepsTheNoteAtHisFeet() {
    // Review: after a pick-up, the note at his feet was set down again (SetDown replayed, the flat march
    // note turned into the leaning one). It reappears exactly as it was, with no SetDown replay.
    var l=SignLadder()
    _=walkLadder(&l,to:8)
    check(l.boardAtFeet && l.restingBoard == .rest,"leaning at his feet")
    check(l.next(now:9,alert:alert(0),quiet:false,carried:true) == nil,"no sign while he dangles")
    check(l.next(now:12,alert:alert(0),quiet:false,carried:false) == nil,"landing replays no set-down")
    check(l.boardAtFeet && l.restingBoard == .rest,"the note is back, leaning as it was")
    var later:[SignBeat]=[]
    for t in stride(from:13.0,through:130,by:1) { if let b=l.next(now:t,alert:alert(0),quiet:false,carried:false) { later.append(b) } }
    check(!later.contains(.rest) && !later.contains(.write),"no set-down or new note after")
    check(later.contains(.point) && later.contains(.march),"escalation goes on")
    // The note that lay flat after the march stays flat.
    var m=SignLadder()
    _=walkLadder(&m,to:90)
    check(m.restingBoard == .march && m.boardAtFeet,"flat at his feet")
    _=m.next(now:91,alert:alert(0),quiet:false,carried:true)
    check(m.next(now:95,alert:alert(0),quiet:false,carried:false) == nil,"landing replays no set-down")
    check(m.boardAtFeet && m.restingBoard == .march,"still lying flat")
    check(m.next(now:100,alert:alert(0),quiet:false,carried:false) == nil,"and he does not march again")
}
func ladderAnsweredWhileCarriedPutsNothingAway() {
    // Review: answered while carried, PutAway played on landing with a board popping into his paws
    // though he had no board while carried. There is no note to tidy: no put-away, nothing left over.
    for upTo in [3.0,8.0,90.0] {
        var l=SignLadder()
        _=walkLadder(&l,to:upTo)
        _=l.next(now:upTo+1,alert:alert(0),quiet:false,carried:true)
        check(l.next(now:upTo+4,alert:nil,quiet:false,carried:false) == nil,"answered while carried (at \(upTo)): no put-away on landing")
        check(!l.boardAtFeet && !l.wantsStage(alert:nil),"no note left, nothing to tidy")
        check(l.next(now:upTo+6,alert:nil,quiet:false,carried:false) == nil,"and nothing after")
        check(l.next(now:upTo+60,alert:alert(upTo+50),quiet:false,carried:false) == .write,"a later request starts a fresh run")
    }
    // Answered with no carry in between: put-away as before (paws, or poof at his feet).
    var held=SignLadder();_=walkLadder(&held,to:2)
    check(held.next(now:3,alert:nil,quiet:false,carried:false) == .putAway,"not carried: tucks it away")
}
func oldAlertStartsWithWrite() {
    var l=SignLadder()
    check(l.next(now:1000,alert:alert(920),quiet:false,carried:false) == .write,"an old alert still starts with writing")
    check(l.next(now:1005,alert:alert(920),quiet:false,carried:false) == .show,"and showing")
    check(l.next(now:1010,alert:alert(920),quiet:false,carried:false) == .rest,"not a march")
}
func doneNeedsLongTurn() {
    var l=SignLadder()
    l.finished(now:100,turnLength:10)
    check(l.next(now:101,alert:nil,quiet:false,carried:false) == nil,"short turns get no sign")
    l.finished(now:200,turnLength:25)
    check(l.next(now:201,alert:nil,quiet:false,carried:false) == .done,"a long turn gets done")
    check(l.next(now:205,alert:nil,quiet:false,carried:false) == .putAway,"then he puts it away")
    l.finished(now:250,turnLength:60)
    check(l.next(now:251,alert:nil,quiet:false,carried:false) == nil,"not again within 90 s")
}
func pickerNeverRepeats() {
    var p=VariantPicker(seed:9)
    var last = -1
    for _ in 0..<50 { let i=p.next("approval",count:3); check(i != last && (0..<3).contains(i),"no immediate repeat"); last=i }
}
func authoredPhrasesReadable() {
    for phrase in SignMessages.authored {
        let plan=SignLayout.layout(SignMessage(main:phrase,sub:"tamagocode",seed:2),font:font,aspect:aspect)
        check(phrase.count<=12,"\(phrase) is at most 12 characters")
        check(plan.capHeight(part:0)*faceHeight>=9,"\(phrase) reads at Classic size")
    }
}
func marchSwapsToHellooOutOfSight() {
    // He marches with the note's own words until it faces away, then it reads HELLOOO, and it
    // keeps reading HELLOOO afterwards: the words never change in plain view.
    check(SignMessages.marching(frame:0,swap:200,before:"need ur OK!")=="need ur OK!","his own words until the swap")
    check(SignMessages.marching(frame:200,swap:200,before:"need ur OK!")=="HELLOOO","HELLOOO from the swap")
    check(SignMessages.run(after:.march,main:"need ur OK!")=="HELLOOO","the note keeps HELLOOO after the march")
    check(SignMessages.run(after:.point,main:"need ur OK!")=="need ur OK!","other beats keep the run's words")
}
beatsPreloadWhatCanFollow()
ladderOpensWithWriteThenShow()
ladderRestsAfterShow()
ladderPointsAt25()
pointLeavesTheBoardAtHisFeet()
marchLeavesTheBoardAtHisFeet()
patStopsEscalation()
newRequestRestartsTheRun()
hidingEndsTheRun()
quietCapsAtRest()
ladderClearsIntoPutAway()
ladderPutsAwayTheNoteInHand()
ladderPausesWhileCarried()
ladderCarryKeepsTheNoteAtHisFeet()
ladderAnsweredWhileCarriedPutsNothingAway()
oldAlertStartsWithWrite()
doneNeedsLongTurn()
pickerNeverRepeats()
authoredPhrasesReadable()
marchSwapsToHellooOutOfSight()
print("Passed the sign ladder, message variants and phrase readability.")
