import AppKit
import QuartzCore

func check(_ ok:@autoclosure ()->Bool,line:Int = #line) {
    if !ok() { FileHandle.standardError.write(Data("Native check failed at line \(line)\n".utf8));exit(1) }
}
let resources=URL(fileURLWithPath:CommandLine.arguments[1])
let art=try Art(folder:resources)
let suite="studio.tamagocode.motion-qa."+UUID().uuidString
let defaults=UserDefaults(suiteName:suite)!
let app=NSApplication.shared
app.setActivationPolicy(.accessory)
let desk=Desk()
func waiting(_ name:String,age:Double=0)->Waiting {
    Waiting(source:"Codex",session:"verify",project:"Desk test",reason:"question",request:name,at:Date().timeIntervalSince1970-age)
}
func status(_ waits:[Waiting]=[],_ kind:String?=nil,busy:Bool=false)->Update {
    Update(total:0,waiting:waits,events:kind.map { [Activity(kind:$0,source:"Codex",project:"Desk test",action:nil,amount:nil)] } ?? [],busy:busy)
}
func after(_ dt:Double,_ fn:@escaping ()->Void) { DispatchQueue.main.asyncAfter(deadline:.now()+dt,execute:fn) }
func press(_ panel:NSWindow,_ t:NSEvent.EventType,_ point:CGPoint) {
    let e=NSEvent.mouseEvent(with:t,location:panel.convertPoint(fromScreen:point),modifierFlags:[],timestamp:0,windowNumber:panel.windowNumber,context:nil,eventNumber:1,clickCount:1,pressure:1)!
    panel.sendEvent(e)
}
func picker()->NSWindow? { app.windows.first { $0.isVisible && $0.level == .popUpMenu } }
/// Someone is at the Mac (no input idle) unless a check says otherwise: the real idle time never leaks in.
final class IdleBox { var seconds=0.0 }
func atTheMac(_ pet:PetView,_ idle:IdleBox=IdleBox())->PetView { pet.inputIdle={ idle.seconds };return pet }
func fresh()->PetView { atTheMac(PetView(art:art)) }
// Read the actual shipped plate in desktop coordinates (including off-body overscan).
func propPixels(_ name:String,_ frame:Int,matching accepts:(Int,Int,Int)->Bool = { _,_,_ in true })->[CGPoint] {
    guard let (image,rect)=art.props.frame(name,frame,bodyPixels:art.clips[name]!.side) else { return [] }
    let stride=image.width*4
    var buffer=[UInt8](repeating:0,count:stride*image.height)
    return buffer.withUnsafeMutableBytes { raw in
        let ctx=CGContext(data:raw.baseAddress,width:image.width,height:image.height,bitsPerComponent:8,
                          bytesPerRow:stride,space:CGColorSpace(name:CGColorSpace.sRGB)!,
                          bitmapInfo:CGImageAlphaInfo.premultipliedLast.rawValue | CGBitmapInfo.byteOrder32Big.rawValue)!
        ctx.draw(image,in:CGRect(x:0,y:0,width:image.width,height:image.height))
        let px=raw.bindMemory(to:UInt8.self)
        var points=[CGPoint]()
        for y in 0..<image.height {
            for x in 0..<image.width {
                let j=y*stride+x*4
                if px[j+3]>120 && accepts(Int(px[j]),Int(px[j+1]),Int(px[j+2])) {
                    points.append(CGPoint(x:rect.minX+(CGFloat(x)+0.5)*rect.width/CGFloat(image.width),
                                          y:rect.maxY-(CGFloat(y)+0.5)*rect.height/CGFloat(image.height)))
                }
            }
        }
        return points
    }
}
func sample(_ name:String,_ beat:Int)->Int { art.clips[name]!.routine!.sample(at:beat) }
/// Step a pet through time until `done` holds; returns the time it did, or nil.
func walk(_ pet:PetView,from begin:Double,to end:Double,step:Double=0.2,until done:(PetView)->Bool)->Double? {
    var t=begin
    while t<=end { pet.advance(to:t); if done(pet) { return t }; t+=step }
    return nil
}

func repertoireGroups() {
    // Calm life picks fidgets from the quiet families and bigger moments from the lively ones;
    // while you work, a moment is the calmest kind (Explore) 3 times in 4. Baseline variants and
    // activity segments are calm life's own clips, never shuffled in as routines.
    var deck=IdleRepertoire(clips:art.clips,defaults:nil)
    func picks(_ families:Set<String>,busy:Bool=false)->[String] {
        (0..<40).compactMap { _ in deck.next(busy:busy,seated:false,families:families).map { deck.started($0);return $0 } }
    }
    let family={ (name:String) in deck.routines[name]!.family }
    check(picks(CalmGroup.fidget).allSatisfy { ["Quiet","Grooming"].contains(family($0)) })
    check(picks(CalmGroup.moment).allSatisfy { ["Exercise","Explore","Berry play"].contains(family($0)) })
    check(picks(CalmGroup.moment,busy:true).filter { family($0)=="Explore" }.count>=24)
    let raw=try! JSONSerialization.jsonObject(with:Data(contentsOf:resources.appendingPathComponent("clips.json"))) as! [String:Any]
    var clips=art.clips
    for kind in ["Baseline","Activity"] {
        var hello=raw["Life_Hello"] as! [String:Any], routine=hello["routine"] as! [String:Any]
        routine["family"]=kind;hello["routine"]=routine
        clips["Calm_\(kind)_Test"]=try! JSONDecoder().decode(Clip.self,from:JSONSerialization.data(withJSONObject:hello))
    }
    let calmDeck=IdleRepertoire(clips:clips,defaults:nil)
    check(calmDeck.routines["Calm_Baseline_Test"]==nil && calmDeck.routines["Calm_Activity_Test"]==nil)
    // Reading sessions replace the old 7 s "Fall asleep reading" fidget, once reading is baked.
    check(deck.routines["Life_ChinRest"]==nil)
    let unread=art.clips.filter { !$0.key.hasPrefix("Calm_Read_") }
    check(IdleRepertoire(clips:unread,defaults:nil).routines["Life_ChinRest"] != nil)
}
func routineChecks() {
    // The sign clips carry routine data for the board, but they are alert acting, not idles; activity
    // pieces (reading) are calm life's own, strung together by ActivityRun.
    let catalog=art.clips.filter { $0.value.routine != nil && !["Sign","Activity"].contains($0.value.routine!.family) }
    check(catalog.count==26)
    for (name,sign) in art.clips where sign.routine?.family=="Sign" {
        if name=="Life_SignPutAwayGround" {
            // It carries no note: the app poofs the one waiting at his feet, from a row per frame.
            check(sign.routine!.board==nil && sign.routine!.accent?.count==sign.frames)
        } else {
            check(sign.routine!.board?.count==sign.frames)
        }
    }
    for clip in catalog.values {
        let beats=clip.routine!.beats!
        check(clip.fps==60 && (240...390).contains(clip.frames) && beats.count==clip.frames)
        check(zip(beats,beats.dropFirst()).allSatisfy { $0<$1 && $1-$0<=1.001 })
    }
    var deck=IdleRepertoire(clips:art.clips,defaults:defaults)
    // Every baked routine is dealt, except one an activity has replaced (reading retires ChinRest).
    check(Set(deck.routines.keys)==Set(catalog.keys).subtracting(CalmGroup.replacedBy.keys))
    // A user mid-shuffle still owes the same two performances after an upgrade; a retired one is dropped.
    let oldNames=Set(catalog.keys).subtracting(["Life_BellyPat","Life_ScentCheck"]).union(["Seated_Belly_Pat","Scent_Check"])
    defaults.set(["catalog":Array(oldNames),"remaining":["Scent_Check","Life_Hello","Life_ChinRest"],"recent":["Seated_Belly_Pat"]],forKey:"idleRepertoire")
    var upgraded=IdleRepertoire(clips:art.clips,defaults:defaults)
    let first=upgraded.next(busy:false,seated:false)!;upgraded.started(first)
    let second=upgraded.next(busy:false,seated:true)!
    check(Set([first,second])==Set(["Life_ScentCheck","Life_Hello"]))
    defaults.removeObject(forKey:"idleRepertoire")
    let count=deck.routines.count
    var history=[String]()
    for round in 0..<3 {
        var unique=Set<String>()
        for draw in 0..<count {
            if draw==7 { deck=IdleRepertoire(clips:art.clips,defaults:defaults) }
            let name=deck.next(busy:round==1,seated:draw.isMultiple(of:2))!
            check(unique.insert(name).inserted && !history.suffix(6).contains(name))
            history.append(name);deck.started(name)
        }
    }
    defaults.removeObject(forKey:"idleRepertoire")
    // Each lick must emerge from the painted mouth interior. A socket on
    // the lower cheek still follows the head, but produces a detached tongue.
    for beat in [24,60,104] {
        let name="Life_PawWash",frame=sample(name,beat),image=art.frame(name,frame)!
        let marks=catalog[name]!.routine!.accent![frame]
        check(194*hypot(marks[4]-marks[0],marks[5]-marks[1])<20)
        let x=Int((marks[4]*CGFloat(image.width)).rounded())
        let y=Int(((1-marks[5])*CGFloat(image.height)).rounded())
        let data=image.dataProvider!.data!,pixels=CFDataGetBytePtr(data)!
        let p=y*image.bytesPerRow+x*4
        check(pixels[p+3]>230 && Int(pixels[p])>2*Int(pixels[p+1]) && pixels[p+1]<110)
    }
    // Both painted book edges stay within a few desktop points of their respective palms.
    for beat in [19,32,72,93,142,177] {
        let name="Life_ChinRest",f=sample(name,beat),marks=catalog[name]!.routine!.accent![f]
        let book=propPixels(name,f)
        for hand in [0,2] {
            check(book.contains { hypot($0.x-194*marks[hand],$0.y-194*marks[hand+1])<3 })
        }
    }
    let daisy="Life_ScentCheck",flower=catalog[daisy]!.routine!
    for beat in [23,26,54,60] {
        let f=sample(daisy,beat)
        let disk=propPixels(daisy,f) { r,g,b in 10*r>17*b && 10*g>13*b && r>135 }
        check(disk.count>25)
        let bloom=CGPoint(x:disk.map(\.x).reduce(0,+)/CGFloat(disk.count),y:disk.map(\.y).reduce(0,+)/CGFloat(disk.count))
        let marks=flower.accent![f],grip=CGPoint(x:marks[0]*194,y:marks[1]*194),nose=CGPoint(x:marks[6]*194,y:marks[7]*194)
        check(abs(hypot(bloom.x-grip.x,bloom.y-grip.y)-44)<1.5)
        check((3...10).contains(hypot(nose.x-bloom.x,nose.y-bloom.y)))
    }
    let tail=catalog["Life_TailChase"]!.routine!.accent!
    for f in 14...29 {check(tail[sample("Life_TailChase",f)][2]>0.5)}
    for (a,b) in [(17,35),(58,70),(91,102),(134,146)] {
        var foot=[CGFloat]()
        for beat in a...b {
            let f=sample("Life_DustOff",beat),pixels=propPixels("Life_DustOff",f)
            let floor=pixels.map(\.y).min()!
            let plantedBase=catalog["Life_DustOff"]!.routine!.accent![f][9]*194
            check(abs(floor-plantedBase)<2 && (14...24).contains(floor))
            let straw=pixels.filter { $0.y<31 }.map(\.x).sorted()
            foot.append(straw[straw.count/2])
        }
        check(foot.first!-foot.last!>18)
    }
    // The shaft emerges on either side of the curled fingers. Sweep the
    // wrap along its real projected axis to find the foreground knuckle.
    let broom="Life_DustOff",grips=catalog[broom]!.routine!.accent!
    for beat in stride(from:17,through:166,by:4) {
        let f=sample(broom,beat),marks=grips[f],pixels=propPixels(broom,f)
        let grip=CGPoint(x:marks[6]*194,y:marks[7]*194)
        let dx=(marks[6]-marks[8])*194/91,dy=(marks[7]-marks[9])*194/91
        func hasWood(_ offset:CGFloat,within radius:CGFloat)->Bool {
            pixels.contains { hypot($0.x-grip.x-offset*dx,$0.y-grip.y-offset*dy)<radius }
        }
        var hidden=0,longest=0
        for offset in -6...6 {
            hidden=hasWood(CGFloat(offset),within:0.9) ? 0:hidden+1
            longest=max(hidden,longest)
        }
        check(longest>=3)
        check(hasWood(-12,within:1) && hasWood(12,within:1))
    }
    for f in [95,105,117,131,145,165] {
        check(propPixels("Life_FloorDetective",sample("Life_FloorDetective",f)).count>12)
    }
    let boxing="Life_ShadowBox",sockets=catalog[boxing]!.routine!.accent!
    for beat in stride(from:13,through:169,by:4) {
        let f=sample(boxing,beat),near=sockets[f]
        let leather=propPixels(boxing,f) { r,g,b in r>2*g && r>2*b }
        check(leather.contains { hypot($0.x-194*near[0],$0.y-194*near[1])<2 })
    }
    for (windup,hit,recover,hand) in [(22,28,43,0),(40,48,64,2),(87,95,114,0)] {
        let start=sockets[sample(boxing,windup)],impact=sockets[sample(boxing,hit)]
        let end=sockets[sample(boxing,recover)]
        let reach=(impact[hand]-start[hand])*194
        check(reach>40 && abs(impact[hand+1]-start[hand+1])*194<reach*0.42)
        check((impact[hand]-end[hand])*194>32)
        // The glove has to be visible on the striking hand at full reach.
        let leather=propPixels(boxing,sample(boxing,hit)) { r,g,b in r>2*g && r>2*b }
        check(leather.contains { hypot($0.x-194*impact[hand],$0.y-194*impact[hand+1])<4 })
    }
    let sneak="Life_Tiptoe",walk=catalog[sneak]!
    for beat in stride(from:40,to:136,by:2) {
        let f=sample(sneak,beat)
        let origin=CGPoint(x:204.5-walk.routine!.offset(frame:f,width:194,mirrored:false),y:19)
        let mouse=propPixels(sneak,f)
        check(mouse.contains { abs($0.x-origin.x)<4 && abs($0.y-origin.y-6)<3 })
        let image=art.frame(sneak,f)!,data=image.dataProvider!.data!,pixels=CFDataGetBytePtr(data)!
        for dx in [-14,-10,-6,0] {
            for dy in [4,7,9] {
                let x=Int(((origin.x+CGFloat(dx))/194*CGFloat(image.width)).rounded())
                let y=Int(((1-(origin.y+CGFloat(dy))/194)*CGFloat(image.height)).rounded())
                if (0..<image.width).contains(x) { check(pixels[y*image.bytesPerRow+x*4+3]<45) }
            }
        }
    }
    // The rope passes below both feet at these three crossings.
    let rope="Life_ArmCircles"
    for beat in [47,84,124] {
        let frame=sample(rope,beat)
        let bottom=propPixels(rope,frame).map(\.y).min()!
        check((14...16).contains(bottom))
        let image=art.frame(rope,frame)!,data=image.dataProvider!.data!,pixels=CFDataGetBytePtr(data)!
        let belowRope=Int((1-16.0/194)*Double(image.height))
        for y in belowRope..<image.height {
            check(!(0..<image.width).contains { pixels[y*image.bytesPerRow+$0*4+3]>65 })
        }
    }
    let pet=fresh(),now=CACurrentMediaTime()
    pet.update(status([],nil,busy:true))
    // Calm life spaces routines out (a moment every 4-8 minutes while you work), so dealing the
    // whole deck takes a couple of simulated hours.
    let dealable=Set(IdleRepertoire(clips:art.clips,defaults:nil).routines.keys)
    var seen=Set<String>(),dealt=now,starts:[String]=[],previous=""
    for step in 1...5000 {
        dealt=now+Double(step)*2.6;pet.advance(to:dealt)
        if catalog[pet.clip] != nil && pet.clip != previous { starts.append(pet.clip) }
        previous=pet.clip
        if catalog[pet.clip] != nil { seen.insert(pet.clip) }
        if seen.count==dealable.count { break }
    }
    check(seen==dealable)
    // The same routine never plays twice in a row (a pick made while another waited to start).
    check(!zip(starts,starts.dropFirst()).contains { $0 == $1 })
    pet.act("Life_WallBall",frame:44,facingLeft:true)
    pet.update(status([waiting("stop-playing")]))
    pet.advance(to:dealt+142);check(pet.clip.hasPrefix("Life_Sign"))
    // Away from the Mac (no input for 5 minutes), he lies down once the routine ends.
    let away=IdleBox();away.seconds=305
    let sleepy=atTheMac(PetView(art:art),away);sleepy.act("Life_PawWash",frame:77,facingLeft:true)
    sleepy.advance(to:CACurrentMediaTime()+305);check(sleepy.clip=="Sleep_Down")
    // The paint-over uses the curled pads only while the fruit is within reach.
    for (name,held,away) in [("Life_WallBall",18,51),("Life_SkyToss",25,70),
                             ("Life_Dribble",56,74),("Life_NoseBalance",13,82)] {
        let routine=catalog[name]!.routine!,count=catalog[name]!.frames
        guard let rims=routine.berryRim else { check(false);return }
        check(rims.count==count && rims[sample(name,away)].isEmpty)
        let fingers=rims[sample(name,held)]
        check(fingers.count==3)
        check(fingers.allSatisfy { $0.count>=6 && $0.count.isMultiple(of:2) && $0.allSatisfy { (0...1).contains($0) } })
    }
    let spec=catalog["Life_WallBall"]!
    for size:CGFloat in [0.7,1,1.5] {
        let picture=CGRect(x:25*size,y:-4*size,width:194*size,height:194*size)
        let perch=CGRect(x:0,y:0,width:244*size,height:224*size)
        for mirror in [true,false] {
            func berry(_ f:Int)->IdleBerry { IdleBerry.sample(clip:"Life_WallBall",info:spec,frame:sample("Life_WallBall",f),picture:picture,perch:perch,mirrored:mirror)! }
            for (start,end) in [(32,69),(96,133)] {
                let samples=(start...end).map(berry),wall=samples.max { $0.impact<$1.impact }!
                check(wall.impact>0.999)
                let reach=mirror ? wall.center.x:perch.maxX-wall.center.x
                check(abs(reach-wall.radius*wall.squashX)<1.1)
                for f in [start,end] {
                    let uv=spec.routine!.sockets![sample("Life_WallBall",f)]
                    let hand=CGPoint(x:picture.minX+(mirror ? 1-uv[0]:uv[0])*picture.width,
                                     y:picture.minY+uv[1]*picture.height)
                    check(hypot(berry(f).center.x-hand.x,berry(f).center.y-hand.y)<berry(f).radius)
                }
            }
        }
    }
    // A painted nostril rolls down the face as the head banks. The berry's
    // underside must stay on the actual rendered silhouette through the wobble.
    let balanced=catalog["Life_NoseBalance"]!
    for frame in sample("Life_NoseBalance",49)...sample("Life_NoseBalance",106) {
        let image=art.frame("Life_NoseBalance",frame)!,data=image.dataProvider!.data!
        let rgba=CFDataGetBytePtr(data)!,width=CGFloat(image.width)
        let rect=CGRect(x:0,y:0,width:width,height:width)
        for mirror in [false,true] {
            let berry=IdleBerry.sample(clip:"Life_NoseBalance",info:balanced,frame:frame,picture:rect,
                                       perch:rect,mirrored:mirror)!
            let x=Int(((mirror ? width-berry.center.x:berry.center.x)*(width-1)/width).rounded())
            let top=(0..<image.height).first { rgba[$0*image.bytesPerRow+4*x+3]>76 }!
            let gap=berry.center.y-berry.radius-(width-CGFloat(top))
            check(abs(gap)<2)
        }
    }
    // A mid-stride selection uses the same pixel and skin maps as the existing packed takes.
    let walker=catalog["Life_Patrol"]!,f=sample("Life_Patrol",71)
    let image=art.frame("Life_Patrol",f)!
    check(image.width==walker.side && image.bytesPerRow==walker.side*4)
    let skin=CarrySurface(art:art,clip:"Life_Patrol",index:f,image:image,pin:CGPoint(x:0.57,y:0.60))
    check(skin != nil)
    // Croco ships a single coat: no alternate coat folders in the cooked art.
    check(!FileManager.default.fileExists(atPath: resources.appendingPathComponent("Lagoon").path))
    check(!FileManager.default.fileExists(atPath: resources.appendingPathComponent("Plum").path))
    print("Passed 26 autonomous routines, three shuffle rounds across restarts, alert/sleep priority, two wall rebounds, snout support, and roaming pickups.")
}
/// Life_SignMarch's anger marks follow him: the bake carries his nose, crown, head centre and soles
/// per frame; the steam puffs out past his nostrils just after a stomp and is gone between huffs,
/// the vein sits on his head through the march, and each stomp kicks up dust at the stomping foot.
func marchMarkChecks() {
    let info=art.clips["Life_SignMarch"]!, rows=info.routine!.accent!
    check(rows.count==info.frames && rows.allSatisfy { $0.count==19 })
    let side=194
    func ink(_ beat:Int,near uv:(CGFloat,CGFloat),within radius:CGFloat,_ accepts:(Int,Int,Int)->Bool)->Int {
        let bitmap=NSBitmapImageRep(bitmapDataPlanes:nil,pixelsWide:side,pixelsHigh:side,bitsPerSample:8,samplesPerPixel:4,
                                    hasAlpha:true,isPlanar:false,colorSpaceName:.deviceRGB,bytesPerRow:0,bitsPerPixel:0)!
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current=NSGraphicsContext(bitmapImageRep:bitmap)
        drawAccents("Life_SignMarch",sample("Life_SignMarch",beat),in:CGRect(x:0,y:0,width:side,height:side),
                    mirrored:false,info:info)
        NSGraphicsContext.restoreGraphicsState()
        var count=0
        for y in 0..<side {
            for x in 0..<side where hypot(CGFloat(x)+0.5-uv.0*CGFloat(side),CGFloat(side-y)-0.5-uv.1*CGFloat(side))<radius {
                let c=bitmap.colorAt(x:x,y:y)!
                if c.alphaComponent>0.25 && accepts(Int(c.redComponent*255),Int(c.greenComponent*255),Int(c.blueComponent*255)) { count+=1 }
            }
        }
        return count
    }
    let white:(Int,Int,Int)->Bool={ $0>200 && $1>200 && $2>200 }, red:(Int,Int,Int)->Bool={ $0>180 && $1<140 && $2<140 }
    let stomp=72, nose={ (b:Int) in (rows[sample("Life_SignMarch",b)][0],rows[sample("Life_SignMarch",b)][1]) }
    check(ink(stomp+4,near:nose(stomp+4),within:30,white)>20)       // a huff just after the stomp
    check(ink(stomp+17,near:nose(stomp+17),within:30,white)==0)     // gone before the next
    let crown={ (b:Int) in (rows[sample("Life_SignMarch",b)][2],rows[sample("Life_SignMarch",b)][3]) }
    check(ink(200,near:crown(200),within:24,red)>10)
    check(ink(0,near:crown(0),within:24,red)==0)
    // The stomp's dust is drawn behind him: render his stage with a blank sprite, and only the dust
    // (and the sign, up on its picket) is there.
    let blank=CGContext(data:nil,width:1,height:1,bitsPerComponent:8,bytesPerRow:4,space:CGColorSpace(name:CGColorSpace.sRGB)!,
                        bitmapInfo:CGImageAlphaInfo.premultipliedLast.rawValue)!.makeImage()!
    func dust(_ beat:Int)->Int {
        let row=rows[sample("Life_SignMarch",beat)]
        let bitmap=NSBitmapImageRep(bitmapDataPlanes:nil,pixelsWide:side,pixelsHigh:side,bitsPerSample:8,samplesPerPixel:4,
                                    hasAlpha:true,isPlanar:false,colorSpaceName:.deviceRGB,bytesPerRow:0,bitsPerPixel:0)!
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current=NSGraphicsContext(bitmapImageRep:bitmap)
        drawIdleActor(blank,name:"Life_SignMarch",frame:sample("Life_SignMarch",beat),in:CGRect(x:0,y:0,width:side,height:side),
                      mirrored:false,info:info,props:art.props)
        NSGraphicsContext.restoreGraphicsState()
        var count=0
        for y in 0..<side {
            for x in 0..<side where hypot(CGFloat(x)+0.5-row[8]*CGFloat(side),CGFloat(side-y)-0.5-row[9]*CGFloat(side))<40 {
                if bitmap.colorAt(x:x,y:y)!.alphaComponent>0.25 { count+=1 }
            }
        }
        return count
    }
    check(dust(stomp+3)>20)     // kicked up round his near foot, which stomps first
    check(dust(stomp+12)==0)    // settled before the next stomp
    // The thrown note's slam bursts dust out from under its bottom corners (pairs 7 and 8 of the row).
    guard let slam=(0..<info.frames).first(where: { rows[sample("Life_SignMarch",$0)][18]==0 }) else { check(false);return }
    let corners={ (b:Int) in (rows[sample("Life_SignMarch",b)][14],rows[sample("Life_SignMarch",b)][15],
                              rows[sample("Life_SignMarch",b)][16],rows[sample("Life_SignMarch",b)][17]) }
    func burst(_ beat:Int)->Int {
        let bitmap=NSBitmapImageRep(bitmapDataPlanes:nil,pixelsWide:side,pixelsHigh:side,bitsPerSample:8,samplesPerPixel:4,
                                    hasAlpha:true,isPlanar:false,colorSpaceName:.deviceRGB,bytesPerRow:0,bitsPerPixel:0)!
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current=NSGraphicsContext(bitmapImageRep:bitmap)
        drawIdleActor(blank,name:"Life_SignMarch",frame:sample("Life_SignMarch",beat),in:CGRect(x:0,y:0,width:side,height:side),
                      mirrored:false,info:info,props:art.props)
        NSGraphicsContext.restoreGraphicsState()
        let (lx,ly,rx,ry)=corners(beat), s=CGFloat(side)
        let lo=min(lx,rx)*s-3, hi=max(lx,rx)*s+3, floor=0.5*(ly+ry)*s
        var count=0
        for y in 0..<side {
            // Along the desk either side of the note's bottom edge, clear of the note (it is drawn too).
            for x in 0..<side where (CGFloat(x)+0.5<lo || CGFloat(x)+0.5>hi) && abs(CGFloat(side-y)-0.5-floor)<12 {
                if bitmap.colorAt(x:x,y:y)!.alphaComponent>0.25 { count+=1 }
            }
        }
        return count
    }
    check(burst(slam+4)>20)     // dust bursting out either side of it
    check(burst(slam+20)==0)    // settled
}
/// The note poofed away at his feet (PutAwayGround) shrinks into its middle, a golden twinkle
/// flashes where it went, and nothing is left at the end.
func poofChecks() {
    // The note at his feet vanishes into the baked dust poof (art/fx/Poof.webp): it shrinks away
    // under the frame-1 flash, a cream dust cloud billows where it lay, and erodes to nothing.
    let side=194, row:[CGFloat]=[0.1,0.4,0.6,0.4,0.6,0.1,0.1,0.1]     // a note 97 pt wide, its middle at (68, 48)
    check(art.poof != nil)
    func draw(_ t:CGFloat,mirrored:Bool=false,poof:Flipbook?=art.poof)->(note:Int,dust:Int,dustX:CGFloat) {
        let bitmap=NSBitmapImageRep(bitmapDataPlanes:nil,pixelsWide:side,pixelsHigh:side,bitsPerSample:8,samplesPerPixel:4,
                                    hasAlpha:true,isPlanar:false,colorSpaceName:.deviceRGB,bytesPerRow:0,bitsPerPixel:0)!
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current=NSGraphicsContext(bitmapImageRep:bitmap)
        poofNote(board:row,in:CGRect(x:0,y:0,width:side,height:side),mirrored:mirrored,age:t,poof:poof) {
            NSColor(srgbRed:0,green:0,blue:1,alpha:1).setFill();NSRect(x:19.4,y:19.4,width:97,height:58.2).fill()
        }
        NSGraphicsContext.restoreGraphicsState()
        var note=0,dust=0,sumX:CGFloat=0
        for y in 0..<side { for x in 0..<side {
            let c=bitmap.colorAt(x:x,y:y)!
            if c.alphaComponent>0.3 && c.blueComponent>0.6 && c.redComponent<0.4 { note+=1 }
            if c.alphaComponent>0.9 && c.redComponent>0.7 && c.greenComponent>0.6 && c.blueComponent>0.4 && c.redComponent>c.blueComponent+0.05 {
                dust+=1;sumX+=CGFloat(x)
            }
        } }
        return (note,dust,dust>0 ? sumX/CGFloat(dust) : -1)
    }
    check(draw(0).note>3500)                                 // the note as it waits, the flash just over its middle
    let mid=draw(0.5)
    check(mid.note==0 && mid.dust>1500 && abs(mid.dustX-68)<12)   // gone into a dust cloud where it lay
    let flipped=draw(0.5,mirrored:true)
    check(flipped.note==0 && abs(flipped.dustX-(194-68))<12)      // mirrored, at the mirrored note
    let end=draw(0.999);check(end.note==0 && end.dust<60)         // eroded to nothing
    let bare=draw(0.5,poof:nil);check(bare.note==0 && bare.dust==0)  // no flipbook: the note still goes
}
func propPlateChecks() {
    // Note plates are crops of one big decoded sheet per clip. A non-premultiplied sheet made Core
    // Graphics convert the whole sheet on every plate draw: 163 ms a frame in the march, 55 in Write.
    // PropArt premultiplies each sheet once as it loads, so a plate draws in a fraction of a frame.
    let name="Life_SignMarch", side=art.clips[name]!.side
    guard let (plate,placement)=art.props.frame(name,0,bodyPixels:side) else { check(false);return }
    check([.premultipliedLast,.premultipliedFirst].contains(plate.alphaInfo))
    let rep=NSBitmapImageRep(bitmapDataPlanes:nil,pixelsWide:488,pixelsHigh:448,bitsPerSample:8,samplesPerPixel:4,
                             hasAlpha:true,isPlanar:false,colorSpaceName:.calibratedRGB,bytesPerRow:0,bitsPerPixel:0)!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current=NSGraphicsContext(bitmapImageRep:rep)
    let ctx=NSGraphicsContext.current!.cgContext
    ctx.scaleBy(x:2,y:2);ctx.interpolationQuality = .high
    let start=CACurrentMediaTime()
    for f in stride(from:0,to:art.clips[name]!.frames,by:16) {
        if let (image,rect)=art.props.frame(name,f,bodyPixels:side) { ctx.draw(image,in:rect) }
    }
    let each=(CACurrentMediaTime()-start)*1000/Double((art.clips[name]!.frames+15)/16)
    NSGraphicsContext.restoreGraphicsState()
    _=placement
    print(String(format:"March note plates draw in %.2f ms each.",each))
    check(each<4)
}
/// The top of the drawn pet (points from the window's bottom) in a column through his middle,
/// below where speech bubbles hang.
func topOfPet(_ pet:PetView)->CGFloat {
    let rep=pet.bitmapImageRepForCachingDisplay(in:pet.bounds)!
    pet.cacheDisplay(in:pet.bounds,to:rep)
    let perPixel=pet.bounds.height/CGFloat(rep.pixelsHigh)
    for row in 0..<rep.pixelsHigh {
        let y=pet.bounds.height-(CGFloat(row)+0.5)*perPixel
        if y>150 { continue }
        for x in stride(from:Int(100/perPixel),to:Int(145/perPixel),by:1) where rep.colorAt(x:x,y:row)!.alphaComponent>0.5 { return y }
    }
    return 0
}
func squishChecks() {
    // A pat squishes him at once, so you see it land: squashed at the press, a small stretch back,
    // still again within half a second. The squish pivots on his feet.
    check(squish(age:-1)==CGSize(width:1,height:1) && squish(age:0.5)==CGSize(width:1,height:1))
    let hit=squish(age:0);check(hit.height<0.9 && hit.width>1.04)
    check(stride(from:0.05,to:0.4,by:0.01).contains { squish(age:CGFloat($0)).height>1.01 })   // the rebound
    let friend=fresh()
    check(friend.squishScale==CGSize(width:1,height:1))
    friend.update(status([waiting("squish-check")]))                  // during an alert a pat only calms him
    friend.advance(to:CACurrentMediaTime()+0.1)
    let before=topOfPet(friend)
    friend.pat();check(friend.squishScale.height<0.9)
    check(topOfPet(friend)<before-8)                                    // the drawn pet is visibly shorter
    RunLoop.current.run(until:Date().addingTimeInterval(0.6))           // the squish reads the real clock
    check(friend.squishScale==CGSize(width:1,height:1))
}
func signRunChecks() {
    // Review: put-away fell back to "need ur OK!" whatever the note said. It keeps its words.
    let q=fresh();q.update(status([waiting("Q")]))
    let t0=CACurrentMediaTime()
    check(walk(q,from:t0,to:t0+8) { $0.clip=="Life_SignHold" } != nil)
    let shown=q.signMessage.main
    check(SignMessages.question.contains(shown))
    q.update(status([],"reply"))
    check(walk(q,from:t0+8,to:t0+22) { $0.clip=="Life_SignPutAway" } != nil)
    check(q.signMessage.main==shown)
    // Review: a second request mid-run went unannounced. It restarts the run with a new note.
    let two=fresh();let a=waiting("A");two.update(status([a]))
    let r=CACurrentMediaTime()
    _=walk(two,from:r,to:r+20) { _ in false }
    two.pat()
    // (update acts on the real clock, the walk on a simulated one 20 s ahead: look at both.)
    two.update(status([a,waiting("B")]))
    let rewrote=two.clip=="Life_SignWrite" || walk(two,from:r+20,to:r+32) { $0.clip=="Life_SignWrite" } != nil
    check(rewrote && two.signMessage.main==SignMessages.count(2))
    // Review: hidden mid-alert, he came back beside the old note. Hiding ends the run.
    let gone=fresh();gone.update(status([waiting("Old")]))
    let g=CACurrentMediaTime()
    _=walk(gone,from:g,to:g+20) { _ in false }
    gone.quietForTrip();gone.travelling=true
    gone.update(status([]))                            // answered while he is away
    gone.update(status([waiting("New")]))
    gone.travelling=false;gone.rest()
    check(gone.clip=="Life_SignWrite" || walk(gone,from:g+20,to:g+34) { $0.clip=="Life_SignWrite" } != nil)
    check(SignMessages.question.contains(gone.signMessage.main))     // the new request's words
    // ...and answered while he is away with nothing new, he comes back to no note at all: no
    // poof of a note you never saw (it went with him).
    let back=fresh();back.update(status([waiting("Away")]))
    let h=CACurrentMediaTime()
    _=walk(back,from:h,to:h+20) { _ in false }
    back.quietForTrip();back.travelling=true
    back.update(status([]))
    back.travelling=false;back.rest()
    check(!back.clip.hasPrefix("Life_Sign") && walk(back,from:h+20,to:h+32) { $0.clip.hasPrefix("Life_Sign") }==nil)
    print("Passed sign runs: put-away keeps its words, a new request restarts the run, hiding ends it.")
}
func propPinChecks() {
    // Review: PropArt caches two sheets and the app preloads two next beats, which could evict the
    // sheet of the clip playing; its next plate then decoded mid-clip, the hitch the preload removed.
    let playing="Life_SignHold",side=art.clips[playing]!.side
    _=art.props.frame(playing,0,bodyPixels:side)
    for next in ["Life_SignSetDown","Life_SignPutAway","Life_SignWrite"] { art.props.prepare(next) }
    RunLoop.current.run(until:Date().addingTimeInterval(3))      // the loader decodes them
    let start=CACurrentMediaTime()
    _=art.props.frame(playing,10,bodyPixels:side)
    let spent=(CACurrentMediaTime()-start)*1000
    print(String(format:"The playing note sheet answers in %.2f ms after three preloads.",spent))
    check(spent<5)
}
/// Plays a reading session from `start` until he is back at his seated idle (or `limit` runs out):
/// each clip as it begins, with the time it began.
func readSession(_ pet:PetView,from start:Double,limit:Double=70,during:(Double)->Void={ _ in })->[(String,Double)] {
    var played=[(pet.clip,start)],t=start
    while t<start+limit {
        t+=1/30;during(t);pet.advance(to:t)
        if pet.clip != played.last!.0 { played.append((pet.clip,t)) }
        if pet.clip=="Desk_Idle" || pet.clip=="Desk_Peer" || pet.clip=="Stand_Up" { break }
    }
    return played
}
func readingChecks() {
    // Reading (calm-clips.md): opened, pieces strung together, closed, inside Walter's minute.
    let names=Set(art.clips.keys.filter { $0.hasPrefix("Calm_Read_") })
    check(names.count==7)
    let seconds={ (name:String)->Double in Double(art.clips[name]!.frames)/Double(art.clips[name]!.fps) }
    let pet=fresh(),now=CACurrentMediaTime()
    pet.act("Desk_Idle",frame:0,facingLeft:true)
    pet.at(now) { pet.previewActivity("Read",length:40) }
    let played=readSession(pet,from:now)
    let clips=played.map(\.0),middles=clips.dropFirst().prefix { $0 != "Calm_Read_Finish" }
    check(clips.first=="Calm_Read_Start" && clips.contains("Calm_Read_Finish") && clips.last=="Desk_Idle")
    check(middles.count>=5 && middles.allSatisfy { names.contains($0) && $0 != "Calm_Read_Start" })
    // Back at his idle when the pieces add up: nothing repeated unseen, nothing cut short; within 40 s.
    let session=played.last!.1-now,pieces=clips.dropLast().map(seconds).reduce(0,+),tick=Double(clips.count)/30+0.1
    check(abs(session-pieces)<tick && session<=40+tick)
    // Your cursor rests on him mid-read: the piece ends, he closes the book, then peers at you.
    let near=fresh(),n0=CACurrentMediaTime()
    near.act("Desk_Idle",frame:0,facingLeft:true)
    near.at(n0) { near.previewActivity("Read",length:60) }
    let noticed=readSession(near,from:n0) { t in if t>n0+5 { near.noticePointer(onFur:true,nearby:true,at:t) } }
    guard let finish=noticed.first(where:{ $0.0=="Calm_Read_Finish" }) else { check(false);return }
    check(finish.1<n0+5+6.2 && noticed.last!.0=="Desk_Peer")
    // An alert mid-read: he closes the book, stands and writes his sign.
    let alert=fresh(),a0=CACurrentMediaTime()
    alert.act("Desk_Idle",frame:0,facingLeft:true)
    alert.at(a0) { alert.previewActivity("Read",length:60) }
    var raised=false
    let called=readSession(alert,from:a0) { t in if t>a0+8 && !raised { raised=true;alert.update(status([waiting("read-alert")])) } }
    guard let closed=called.first(where:{ $0.0=="Calm_Read_Finish" }) else { check(false);return }
    check(closed.1<a0+8+6.2 && called.last!.0=="Stand_Up")
    alert.advance(to:called.last!.1+1.2);check(alert.clip=="Life_SignWrite")
    print("Passed reading: opened, strung together and closed inside the minute; your cursor and an alert close the book first.")
}
func calmPreviewReverts() {
    // "Preview calm life" runs his day at six times speed for 3 minutes, then goes back to live.
    let pet=fresh(),now=CACurrentMediaTime()
    pet.at(now) { pet.previewCalm() }
    check(pet.calm.timing == .preview)
    pet.advance(to:now+90);check(pet.calm.timing == .preview)
    pet.advance(to:now+181);check(pet.calm.timing == .live)
    print("Passed the calm-life preview: six times speed for 3 minutes, then live again.")
}
func calmLifeChecks() {
    let routines=IdleRepertoire(clips:art.clips).routines
    let fidgets=Set(routines.filter { CalmGroup.fidget.contains($0.value.family) }.keys)
    // Calm company: in 13 minutes (naps come 6-12 minutes apart) a fidget or a bigger moment a few
    // times a minute at most, not the old 40-60, and a nap he takes on his own.
    let quiet=fresh(),q0=CACurrentMediaTime()
    var starts=0,napped=false,last=quiet.clip
    for step in stride(from:0.0,through:780,by:0.25) {
        quiet.advance(to:q0+step)
        if quiet.clip != last { last=quiet.clip;if routines[last] != nil { starts+=1 };if last=="Sleep_Down" { napped=true } }
    }
    check((13...39).contains(starts) && napped)
    // Your cursor resting on him mid-fidget: he finishes it (sitting first if it was a standing one), then peers.
    let fidgety=fresh(),f0=CACurrentMediaTime()
    if let began=walk(fidgety,from:f0,to:f0+90,until:{ fidgets.contains($0.clip) }) {
        fidgety.noticePointer(onFur:true,nearby:true,at:began);fidgety.noticePointer(onFur:true,nearby:true,at:began+0.4)
        check(walk(fidgety,from:began+0.4,to:began+9) { $0.clip=="Desk_Peer" } != nil)
    } else { check(false) }
    // He notices you while a session works too: that is you coming to him, not him watching you.
    let worker=fresh();worker.update(status([],nil,busy:true))
    let w0=CACurrentMediaTime()
    worker.noticePointer(onFur:true,nearby:true,at:w0);worker.noticePointer(onFur:true,nearby:true,at:w0+0.4)
    check(worker.clip=="Desk_Peer" || walk(worker,from:w0+0.4,to:w0+9) { $0.clip=="Desk_Peer" } != nil)
    // Standing, he sits down first, then peers.
    let stander=fresh();stander.act("Standing_Idle",frame:0,facingLeft:false)
    let s0=CACurrentMediaTime()
    stander.noticePointer(onFur:true,nearby:true,at:s0);stander.noticePointer(onFur:true,nearby:true,at:s0+0.4)
    check(stander.clip=="Sit_Down" && walk(stander,from:s0+0.4,to:s0+4) { $0.clip=="Desk_Peer" } != nil)
    // Napping, your cursor wakes him, and then he peers at you.
    let napper=fresh();napper.act("Sleep_Back",frame:0,facingLeft:false)
    let n0=CACurrentMediaTime()
    napper.noticePointer(onFur:true,nearby:true,at:n0);napper.noticePointer(onFur:true,nearby:true,at:n0+0.4)
    check(napper.clip=="Sleep_Up" && walk(napper,from:n0+0.4,to:n0+4) { $0.clip=="Desk_Peer" } != nil)
    // A busy session doesn't wake him; it isn't something that needs him.
    let dozer=fresh();dozer.act("Sleep_Back",frame:0,facingLeft:false)
    dozer.update(status([],nil,busy:true));check(dozer.clip=="Sleep_Back")
    // Away from the Mac, he sleeps; coming back doesn't wake him, your cursor does.
    let idle=IdleBox(),away=atTheMac(PetView(art:art),idle),a0=CACurrentMediaTime()
    idle.seconds=301
    check(walk(away,from:a0,to:a0+12) { $0.clip=="Sleep_Back" } != nil)
    idle.seconds=0
    check(walk(away,from:a0+12,to:a0+312) { !["Sleep_Back","Sleep_Down"].contains($0.clip) }==nil)
    away.noticePointer(onFur:true,nearby:true,at:a0+312);away.noticePointer(onFur:true,nearby:true,at:a0+312.4)
    check(away.clip=="Sleep_Up")
    // An alert wakes him and the sign starts.
    let sleeper=fresh();sleeper.act("Sleep_Back",frame:0,facingLeft:false)
    sleeper.update(status([waiting("Q")]));check(sleeper.clip=="Sleep_Up")
    let z0=CACurrentMediaTime()
    check(walk(sleeper,from:z0,to:z0+6) { $0.clip=="Life_SignWrite" } != nil)
    // A berry holds calm life only for the catch: no routine starts before the chomp, and calm life
    // takes over right after it.
    let feeder=fresh();feeder.act("Standing_Idle",frame:0,facingLeft:true)
    feeder.giveBerry(from:CGPoint(x:300,y:300))
    let p0=CACurrentMediaTime()
    check(walk(feeder,from:p0,to:p0+1.6) { routines[$0.clip] != nil }==nil && feeder.feeding)
    feeder.advance(to:p0+2.2);check(!feeder.feeding && feeder.catches==1)
    print("Passed calm life in the app: quiet days, naps, noticing you, away-sleep, alerts and treats first.")
}
func moodChecks() {
    let friend=fresh()
    let start=CACurrentMediaTime()
    friend.noticePointer(onFur:true,nearby:true,at:start)
    friend.noticePointer(onFur:true,nearby:true,at:start+0.15);check(friend.clip=="Desk_Idle")
    friend.noticePointer(onFur:true,nearby:true,at:start+0.4);check(friend.clip=="Desk_Peer")
    friend.advance(to:start+1.9);check(friend.clip=="Desk_Peer")
    friend.advance(to:start+2.9);check(friend.clip=="Desk_Idle")
    friend.noticePointer(onFur:true,nearby:true,at:start+3);check(friend.clip=="Desk_Idle")
    friend.noticePointer(onFur:false,nearby:false,at:start+4)
    friend.noticePointer(onFur:false,nearby:false,at:start+5)
    friend.noticePointer(onFur:true,nearby:true,at:start+5.1)
    friend.noticePointer(onFur:true,nearby:true,at:start+5.6);check(friend.clip=="Desk_Peer")
    friend.pat();check(friend.clip=="Pat_Lean")
    friend.update(status([waiting("interrupt-pat")]));check(friend.clip=="Stand_Up")
    friend.advance(to:CACurrentMediaTime()+2);check(friend.clip=="Life_SignWrite")
    // However old the request already is, he first writes it down; answering lets him finish
    // the beat, put the board away, and then celebrate the reply.
    for age in [0.0,28,80] {
        let pet=fresh();pet.update(status([waiting("Q",age:age)]))
        let begin=CACurrentMediaTime()
        check(pet.clip=="Stand_Up");pet.advance(to:begin+3);check(pet.clip=="Life_SignWrite")
        pet.update(status([],"reply"));check(pet.clip=="Life_SignWrite")
        check(walk(pet,from:begin+3,to:begin+15) { $0.clip=="Life_SignPutAway" } != nil)
        check(walk(pet,from:begin+15,to:begin+22) { $0.clip=="Reply_Hop" } != nil)
    }
    // Away from the Mac for 5 minutes, he falls asleep; a reply wakes him to celebrate.
    let idle=IdleBox(),pet=atTheMac(PetView(art:art),idle),quiet=CACurrentMediaTime()
    pet.advance(to:quiet+300);idle.seconds=305
    let dozed=walk(pet,from:quiet+300,to:quiet+310) { $0.clip=="Sleep_Down" }
    check(dozed != nil && walk(pet,from:dozed!,to:dozed!+4) { $0.clip=="Sleep_Back" } != nil)
    pet.update(status([],"reply"));check(pet.clip=="Sleep_Up")
    let wake=CACurrentMediaTime()
    pet.advance(to:wake+2);check(pet.clip=="Stand_Up")
    pet.advance(to:wake+4);check(pet.clip=="Reply_Hop")
    let work=fresh();work.update(status([],nil,busy:true));work.advance(to:CACurrentMediaTime()+310)
    check(!work.clip.hasPrefix("Sleep"))
    let party=fresh();party.update(status([],"new_project"));party.advance(to:CACurrentMediaTime()+2)
    check(party.clip=="New_Chat")
    let hold=fresh();let a=waiting("A");hold.update(status([a]))
    let requested=CACurrentMediaTime()
    check(walk(hold,from:requested,to:requested+24) { $0.clip=="Life_SignPoint" || $0.clip=="Life_SignMarch" }==nil)
    _=walk(hold,from:requested+24,to:requested+28) { _ in false };check(hold.clip=="Life_SignPoint")
    _=walk(hold,from:requested+28,to:requested+78) { _ in false };check(hold.clip=="Life_SignMarch")
    // Answering mid-march: he finishes the march, poofs away the note lying at his feet, then carries on.
    let flat=hold.signMessage.main
    hold.update(status([]));check(hold.clip=="Life_SignMarch")
    check(walk(hold,from:requested+78,to:requested+90) { $0.clip=="Life_SignPutAwayGround" } != nil)
    check(hold.signMessage.main==flat)                  // the note keeps its words as it poofs
    check(walk(hold,from:requested+90,to:requested+96) { !$0.clip.hasPrefix("Life_Sign") } != nil)
    print("Passed idle, sleep, wake, busy turns, reply and new-project celebrations, and three stages of the same request.")
}
func carryPixels(_ carry:BellyDrag,mirrored:Bool)->Data {
    let side=520,rect=CGRect(x:116,y:116,width:288,height:288)
    let bitmap=NSBitmapImageRep(bitmapDataPlanes:nil,pixelsWide:side,pixelsHigh:side,bitsPerSample:8,samplesPerPixel:4,
        hasAlpha:true,isPlanar:false,colorSpaceName:.deviceRGB,bitmapFormat:[],bytesPerRow:side*4,bitsPerPixel:32)!
    NSGraphicsContext.saveGraphicsState();NSGraphicsContext.current=NSGraphicsContext(bitmapImageRep:bitmap)
    NSGraphicsContext.current!.cgContext.clear(CGRect(x:0,y:0,width:side,height:side))
    carry.draw(in:rect,mirrored:mirrored);NSGraphicsContext.restoreGraphicsState()
    let pin=carry.surface.grip(in:rect,mirrored:mirrored)
    let data=Data(bytes:bitmap.bitmapData!,count:side*side*4)
    check(data[4*((side-1-Int(pin.y))*side+Int(pin.x))+3]>70)
    return data
}
func gestures() {
    let spec=art.clips["Desk_Idle"]!,im=art.frame("Desk_Idle",0)!
    let pins=[CGPoint(x:0.51,y:0.57),CGPoint(x:0.59,y:0.40),CGPoint(x:0.41,y:0.80)]
    let panel=desk.panel!,screen=panel.screen!.visibleFrame
    panel.setFrameOrigin(CGPoint(x:screen.midX-panel.frame.width/2,y:screen.midY-panel.frame.height/2))
    for mirror in [false,true] {
        let pet=desk.pet!,panel=desk.panel!,name="Life_Patrol",f=sample("Life_Patrol",75)
        let pickup=panel.frame
        pet.act(name,frame:f,facingLeft:mirror)
        let offset=art.clips[name]!.routine!.offset(frame:f,width:petPicture.width,mirrored:mirror)
        check(abs(offset)>22)
        let image=art.frame(name,f)!,bytes=image.dataProvider!.data!,buffer=CFDataGetBytePtr(bytes)!
        var tip=CGPoint.zero
        for y in 0..<image.height {
            for x in stride(from:image.width-1,through:1,by:-1) where buffer[image.bytesPerRow*y+4*x+3]>230 {
                if CGFloat(x)>tip.x { tip=CGPoint(x:x,y:y) };break
            }
        }
        let u=(tip.x-1.5)/CGFloat(image.width),v=(tip.y+0.5)/CGFloat(image.height)
        let local=CGPoint(x:petPicture.minX+offset+(mirror ? 1-u:u)*petPicture.width,y:petPicture.maxY-v*petPicture.height)
        let point=panel.convertPoint(toScreen:pet.convert(local,to:nil)),moved=CGPoint(x:point.x-6,y:point.y+9)
        pet.beginDrag(at:point);pet.drag(to:moved);check(pet.isCarrying)
        check(hypot(pet.pinOnScreen!.x-moved.x,pet.pinOnScreen!.y-moved.y)<1.6)
        pet.release(at:moved);pet.advance(to:CACurrentMediaTime()+1)
        let expected=pickup.offsetBy(dx:moved.x-point.x+offset*pickup.width/designSize.width,dy:moved.y-point.y)
        check(hypot(panel.frame.minX-expected.minX,panel.frame.minY-expected.minY)<1.5)
    }
    desk.pet!.act("Desk_Idle",frame:0,facingLeft:true)
    var angles=[CGFloat]()
    for pin in pins {
        let surface=CarrySurface(art:art,clip:"Desk_Idle",index:0,image:im,pin:pin)!
        var c=BellyDrag(surface:surface,at:.zero,time:0)
        for n in 1...240 { c.step(to:.zero,time:Double(n)/60,scale:1,mirrored:false) }
        let angle=c.angle
        c.step(to:.zero,time:4.02,scale:1,mirrored:false)
        check(abs(c.angle-angle)<0.001);angles.append(angle)
    }
    check(angles.max()!-angles.min()!>0.35 && spec.fps==60)
    for (clip,pin) in [("Desk_Idle",CGPoint(x:0.41,y:0.46)),("Desk_Idle",CGPoint(x:0.52,y:0.70)),
                       ("Desk_Idle",CGPoint(x:0.745,y:0.55)),("Desk_Idle",CGPoint(x:0.40,y:0.625)),
                       ("Desk_Idle",CGPoint(x:0.36,y:0.86)),
                       ("Sleep_Back",CGPoint(x:0.1354,y:0.8021))] {
        let surface=CarrySurface(art:art,clip:clip,index:0,image:art.frame(clip,0)!,pin:pin)!
        for mirror in [false,true] {
            var c=BellyDrag(surface:surface,at:.zero,time:0)
            for n in 1...94 {
                c.step(to:.zero,time:Double(n)/60,scale:1,mirrored:mirror)
                if n==6 { check(c.phase == .startled && c.materialPin != nil);_=carryPixels(c,mirrored:mirror) }
                if n==32 { check(c.phase == .yielding && c.load>0.04);_=carryPixels(c,mirrored:mirror) }
            }
            check(c.phase == .cradled && c.load>0.085)
            if clip=="Sleep_Back" { check(c.heldClip=="Held_Tail") }
            if pin.x==0.745 { check(c.heldClip=="Held_Paw_L") }
            if pin.x==0.40 { check(c.heldClip=="Held_Paw_R") }
            let blink=carryPixels(c,mirrored:mirror)
            for n in 95...141 { c.step(to:.zero,time:Double(n)/60,scale:1,mirrored:mirror) }
            check(blink != carryPixels(c,mirrored:mirror))
        }
    }
    print("Verified visible skin under the pinch through startle, surrender and breathing at six sites in both facings.")
    // The same belly and the same authored frames look and swing in opposite directions.
    let belly=CarrySurface(art:art,clip:"Desk_Idle",index:0,image:im,pin:CGPoint(x:0.52,y:0.70))!
    for mirror in [false,true] {
        var moving=BellyDrag(surface:belly,at:.zero,time:0)
        for f in 1...100 { moving.step(to:.zero,time:Double(f)/60,scale:1,mirrored:mirror) }
        let rest=moving.angle
        for f in 101...123 { moving.step(to:CGPoint(x:7*(f-100),y:5*(f-100)),time:Double(f)/60,scale:1,mirrored:mirror) }
        check(moving.look.x>0.35 && moving.look.y>0.25 && moving.angle<rest-0.15)
        _=carryPixels(moving,mirrored:mirror)
        for f in 124...147 { moving.step(to:CGPoint(x:161-7*(f-123),y:115-5*(f-123)),time:Double(f)/60,scale:1,mirrored:mirror) }
        check(moving.look.x < -0.35 && moving.look.y < -0.25 && moving.angle>rest+0.15)
        _=carryPixels(moving,mirrored:mirror)
        let start=CGPoint(x:120,y:180),end=CGPoint(x:30,y:20)
        let drop=DeskDrop(carry:moving,from:start,home:end,scale:1)
        check(drop.position(at:0)==start && drop.position(at:drop.duration)==end)
        let near=drop.position(at:drop.duration-1.0/60)
        check(near.y>end.y && near.x>end.x)
    }
    for value in [70,150,100] {
        let e=NSMenuItem();e.tag=value;desk.resize(e)
        let pet=desk.pet!,panel=desk.panel!
        let place=CGPoint(x:petPicture.midX+10,y:petPicture.midY-17)
        let pin=panel.convertPoint(toScreen:pet.convert(place,to:nil))
        let dragTo=CGPoint(x:pin.x-14,y:pin.y+12)
        let pose=pet.clip,home=panel.frame.origin
        pet.beginDrag(at:pin);pet.drag(to:dragTo)
        check(pet.isCarrying && pet.clip==pose)
        let p=pet.pinOnScreen!;check(hypot(p.x-dragTo.x,p.y-dragTo.y)<1.6)
        pet.release(at:dragTo);pet.advance(to:CACurrentMediaTime()+0.5)
        check(!pet.isCarrying && abs(pet.bounds.width-244)<0.001)
        check(pet.clip==DeskDrop.clip && pet.frameNumber>=DeskDrop.contactFrame)
        check(hypot(panel.frame.minX-home.x+14,panel.frame.minY-home.y-12)<1.5)
        check(desk.home==panel.frame.origin && NSPointFromString(defaults.string(forKey:"position")!)==desk.home)
        check(abs(panel.frame.width-(244*CGFloat(value)/100).rounded())<0.1)
    }
    let pet=desk.pet!,t=CACurrentMediaTime()
    let spot=panel.convertPoint(toScreen:pet.convert(CGPoint(x:122,y:76),to:nil))
    pet.beginDrag(at:spot);pet.advance(to:t+0.12);check(!pet.isCarrying)
    pet.advance(to:t+0.3);check(!pet.isCarrying)                       // a slow click is still a click
    pet.advance(to:t+0.45);check(pet.isCarrying)                       // held still, he is picked up
    pet.release(at:spot);pet.advance(to:t+1.0)
    // A trackpad click wobbles a few points: it is a pat (he squishes), not a pick-up.
    pet.act("Desk_Idle",frame:0,facingLeft:true)
    pet.beginDrag(at:spot);pet.drag(to:CGPoint(x:spot.x+4,y:spot.y+3));check(!pet.isCarrying)
    pet.release(at:CGPoint(x:spot.x+4,y:spot.y+3));check(!pet.isCarrying && pet.squishScale.height<0.9)
    pet.advance(to:CACurrentMediaTime()+1.0)
    pet.act("Desk_Idle",frame:0,facingLeft:true)
    let home=panel.frame.origin,move=CGPoint(x:spot.x+100,y:spot.y+6)
    // A fast horizontal drag is still a placement. Mouse-up supplies the
    // last position even if the last drag event was delivered several points earlier.
    press(panel,.leftMouseDown,spot)
    press(panel,.leftMouseDragged,CGPoint(x:move.x-11,y:move.y-4))
    check(pet.isCarrying)
    press(panel,.leftMouseUp,move)
    pet.advance(to:CACurrentMediaTime()+1.1)
    check(!desk.snoozing && hypot(panel.frame.minX-home.x-100,panel.frame.minY-home.y-6)<1.5)
    check(NSPointFromString(defaults.string(forKey:"position")!)==panel.frame.origin)
    let reopened=Desk();reopened.placeCompanion()
    check(reopened.panel.frame.origin==panel.frame.origin)
    reopened.pet.setClock(active:false);reopened.panel.orderOut(nil)
    // Drop at the top corner and verify that the perch stays reachable.
    pet.act("Desk_Idle",frame:0,facingLeft:true)
    let grip=panel.convertPoint(toScreen:pet.convert(CGPoint(x:122,y:76),to:nil))
    let corner=CGPoint(x:screen.maxX-1,y:screen.maxY-1)
    pet.beginDrag(at:grip);pet.release(at:corner)
    pet.advance(to:CACurrentMediaTime()+2)
    check(abs(panel.frame.maxX-screen.maxX)<1 && abs(panel.frame.maxY-screen.maxY)<1)
    pet.act("Desk_Idle",frame:0,facingLeft:true)
    print("Passed ordinary drag placement, mid-stride pickups, quick horizontal releases, edge clamping and perch restoration.")
}
func quietMeals() {
    let pet=fresh(),start=CACurrentMediaTime()
    pet.berryDesk=desk.berries
    let meal=Activity(kind:"meal",source:"Codex",project:"Desk test",action:nil,amount:10)
    func checkQuiet() {
        check(!["Berry_Scoop","Berry_Hop","Berry_Tantrum"].contains(pet.clip) && !pet.feeding && pet.catches==0 && picker()==nil)
        check(!app.windows.contains { $0.isVisible && $0.level.rawValue==NSWindow.Level.floating.rawValue+1 })
    }
    pet.update(Update(total:25,waiting:[],events:[],busy:true))
    for i in 1...8 {
        pet.update(Update(total:25+i*10,waiting:[],events:[meal],busy:true))
        pet.advance(to:start+Double(i)*3);checkQuiet()
        check(pet.total==25+i*10)
    }
    pet.act("Standing_Idle",frame:0,facingLeft:true)
    pet.update(Update(total:1010,waiting:[],events:[meal],busy:true))
    pet.advance(to:start+50);checkQuiet()
    check(pet.total==1010 && pet.clip != "Water_Shake")        // tokens count quietly: no level-up show
    print("Passed quiet token crediting with no level-up and no berry.")
}
func quietChrome() {
    // Cronk keeps the essentials: the sign is the only thing he writes (he has no speech bubble at
    // all), and the menu holds no gadgets.
    // One way away, "Let Cronk go home", and no Quit: that lives in the menu bar icon's menu. With
    // ⌥ Option held, "Quit Cronk" sits under it too, a way out if macOS hides his menu bar icon.
    check(desk.contextMenu(previews:false).items.map(\.title)==["Give Cronk a berry","Quiet for an hour","",
          "Size","Connect project approval alerts…","Connect Hermes alerts…","Learn to animate any creature","","Let Cronk go home"])
    check(desk.contextMenu(previews:false).items.last?.action==#selector(Desk.goHome))
    let option=desk.contextMenu(previews:true).items
    check(option.suffix(2).map(\.title)==["Let Cronk go home","Quit Cronk"] && option.last?.action==#selector(Desk.quitApp))
    // The workshop is one quiet line: it opens Walter's Drop 01 on Patreon, with no dialog in between.
    var opened:URL?
    desk.openLink={ opened=$0 }
    desk.workshop()
    check(opened?.absoluteString=="https://www.patreon.com/afterthewind/posts/drop-01-animate-176301824")
    let held=desk.contextMenu(previews:true).items.map(\.title)    // ⌥ Option shows the previews
    check(["Preview the alert comeback","Preview the sign","Preview calm life","Preview reading"].allSatisfy(held.contains))
    desk.readerOffline=true
    let offline=desk.contextMenu(previews:false).items
    check(offline.first?.title=="Session reader is offline" && offline.first?.isEnabled==false)
    desk.readerOffline=false
    print("Passed the essentials: no bubble, no power level, a short menu.")
}
/// Ends the trip under way (the exit or the comeback) as if its time had run out.
func finishTrip() { desk.travel(desk.tripStart+desk.crossing!.length+0.01) }
func homeChecks() {
    // "Let Cronk go home" is the one way away: he leaves by the nearest edge and takes any berry with
    // him. "Call Cronk back" while he is still walking off brings him back once he is out of sight,
    // and reopening the app while he is home calls him back too.
    let pet=desk.pet!,panel=desk.panel!,screen=panel.screen!.visibleFrame
    panel.setFrameOrigin(CGPoint(x:screen.minX+40,y:screen.minY+5))
    let spot=panel.frame.origin,h0=CACurrentMediaTime()
    check(walk(pet,from:h0,to:h0+20) { $0.canGiveBerry } != nil)
    pet.act("Standing_Idle",frame:0,facingLeft:true)
    desk.feed();check(pet.feeding)
    pet.advance(to:CACurrentMediaTime()+0.3);check(desk.berries.isShowing)
    desk.goHome()
    check(desk.snoozing && desk.edgeSign == -1 && desk.crossing?.entering==false && !pet.feeding && !desk.berries.isShowing)
    desk.goHome();check(desk.crossing?.entering==false)      // pressed again on his way out: nothing new
    desk.callBack();check(desk.crossing?.entering==false)    // he doesn't turn mid-exit...
    finishTrip();check(desk.crossing?.entering==true && !desk.snoozing && panel.isVisible)   // ...he comes straight back
    finishTrip();check(desk.crossing==nil && panel.frame.origin==spot)
    desk.goHome();finishTrip();check(!panel.isVisible && desk.snoozing && desk.crossing==nil)
    check(desk.applicationShouldHandleReopen(app,hasVisibleWindows:false) && desk.crossing?.entering==true)
    finishTrip();check(desk.crossing==nil && !desk.snoozing && panel.frame.origin==spot)
    // Reopened while he is out, nothing changes; reopened while he walks off, he comes back once he
    // is out of sight, as "Call Cronk back" does.
    check(desk.applicationShouldHandleReopen(app,hasVisibleWindows:true) && desk.crossing==nil && !desk.snoozing)
    desk.goHome();_=desk.applicationShouldHandleReopen(app,hasVisibleWindows:false)
    check(desk.crossing?.entering==false && desk.previewReturn)
    finishTrip();check(desk.crossing?.entering==true);finishTrip()
    // A display change while he walks off after "Call Cronk back" still brings him back; one that
    // cuts his comeback short leaves no call behind, so the next time he goes home he stays.
    let screens=Notification(name:NSApplication.didChangeScreenParametersNotification)
    desk.goHome();desk.callBack();desk.applicationDidChangeScreenParameters(screens)
    check(desk.crossing?.entering==true)
    finishTrip();check(desk.crossing==nil && !desk.snoozing && !desk.previewReturn)
    desk.goHome();desk.callBack();finishTrip();check(desk.crossing?.entering==true)
    desk.applicationDidChangeScreenParameters(screens);check(desk.crossing==nil && !desk.previewReturn)
    desk.goHome();finishTrip();check(desk.snoozing && desk.crossing==nil)
    // The comeback preview is greyed while he is home, and starts nothing.
    let comeback=desk.contextMenu(previews:true).items.first { $0.action==#selector(Desk.rehearse) }!
    check(!desk.validateMenuItem(comeback))
    desk.rehearse();check(!desk.previewReturn && desk.crossing==nil)
    desk.callBack();finishTrip();check(!desk.snoozing && desk.crossing==nil)
    // Sent home while he still falls from a drop (the menu bar works a moment after you let go), he
    // remembers where he lands, not a spot in mid-fall.
    let grip=panel.convertPoint(toScreen:pet.convert(CGPoint(x:petPicture.midX+10,y:petPicture.midY-17),to:nil))
    let start=panel.frame.origin,toss=CGPoint(x:grip.x+40,y:grip.y+60)
    pet.act("Standing_Idle",frame:0,facingLeft:true)
    pet.beginDrag(at:grip);pet.drag(to:toss);pet.release(at:toss)
    pet.advance(to:CACurrentMediaTime()+1);let landed=panel.frame.origin   // where that drop lands
    panel.setFrameOrigin(start);pet.act("Standing_Idle",frame:0,facingLeft:true)
    pet.beginDrag(at:grip);pet.drag(to:toss);pet.release(at:toss)
    pet.advance(to:CACurrentMediaTime()+0.1)                               // still falling
    desk.goHome();check(desk.home==landed)
    finishTrip();desk.callBack();finishTrip();check(panel.frame.origin==landed)
    panel.setFrameOrigin(spot);desk.home=spot
    print("Passed going home: nearest edge, called back mid-exit, reopen recalls him.")
}
func menuBarChecks() {
    // The Cronk icon in the menu bar: a template image (his name if the image is missing), and his
    // usual menu between "Let Cronk go home" or "Call Cronk back" and "Quit Cronk".
    desk.placeStatusItem(icon:nil)
    check(desk.statusItem?.button?.title=="Cronk")
    let first=desk.statusItem!
    desk.placeStatusItem(icon:art.menuBarIcon)
    // Clicking the icon rebuilds its menu from the same lines.
    desk.menuNeedsUpdate(desk.statusItem!.menu!)
    check(desk.statusItem!.menu!.items.map(\.title)==desk.statusMenu(previews:false).items.map(\.title))
    // Without the image file, Art has no icon (and the item shows his name, above).
    let bare=URL(fileURLWithPath:NSTemporaryDirectory()).appendingPathComponent("no-icon-"+UUID().uuidString)
    try? FileManager.default.createDirectory(at:bare,withIntermediateDirectories:true)
    check(Art.menuBarIcon(in:bare)==nil && Art.menuBarIcon(in:art.folder) != nil)
    let image=desk.statusItem?.button?.image
    check(art.menuBarIcon != nil && image?.isTemplate==true && image?.size==NSSize(width:18,height:18))
    check(desk.statusItem !== first && first.button?.window?.isVisible != true)   // placed again, the old icon is gone
    check(desk.statusMenu(previews:false).items.map(\.title)==["Let Cronk go home","","Give Cronk a berry","Quiet for an hour","",
          "Size","Connect project approval alerts…","Connect Hermes alerts…","Learn to animate any creature","","Quit Cronk"])
    check(desk.statusMenu(previews:false).items.last?.action==#selector(Desk.quitApp))
    let held=desk.statusMenu(previews:true).items.map(\.title)
    check(["Preview the alert comeback","Preview the sign","Preview calm life","Preview reading"].allSatisfy(held.contains))
    // Home, the first line calls him back; walking back in, going home is greyed until he is at his spot.
    desk.goHome();finishTrip()
    let back=desk.statusMenu(previews:false).items[0]
    check(back.title=="Call Cronk back" && back.action==#selector(Desk.callBack))
    desk.callBack();check(desk.crossing?.entering==true)
    let walkingIn=desk.statusMenu(previews:false).items[0]
    check(walkingIn.title=="Let Cronk go home" && !desk.validateMenuItem(walkingIn))
    finishTrip();check(desk.validateMenuItem(desk.statusMenu(previews:false).items[0]))
    // A request while he is home brings him back, and the first line offers going home again.
    desk.goHome();finishTrip()
    desk.pet.update(status([waiting("menu-bar")]))
    check(desk.crossing?.entering==true)
    finishTrip();check(desk.statusMenu(previews:false).items[0].title=="Let Cronk go home")
    desk.pet.update(status())
    let m0=CACurrentMediaTime()
    check(walk(desk.pet,from:m0,to:m0+20) { $0.canGiveBerry } != nil)
    // VoiceOver names the icon: it is the only way back and the only Quit.
    check(desk.statusItem?.button?.accessibilityLabel()=="Cronk")
    // Resized from the menu bar while he is home, he still comes back fully on screen, even from his
    // default perch flush against the right edge.
    let panel=desk.panel!,screen=panel.screen!.visibleFrame
    panel.setFrameOrigin(CGPoint(x:screen.maxX-panel.frame.width,y:screen.minY+5))
    desk.goHome();finishTrip()
    let chonky=NSMenuItem();chonky.tag=150;desk.resize(chonky)
    desk.callBack();finishTrip()
    check(screen.contains(panel.frame))
    let classic=NSMenuItem();classic.tag=100;desk.resize(classic)
    print("Passed the menu bar icon: template image, text fallback, his menu, call back and go home, quit.")
}
/// Steps the desk pet tick by tick from `time` (where he was last advanced) until the frame he shows
/// is his catch's bite frame; true when the berry on screen then sits within 1.5 pt of the lips drawn
/// on that frame. Measured on what is shown, not on the arc's own target.
func landsInLips(_ pet:PetView,from time:Double)->Bool {
    guard let info=art.clips[pet.clip],let bite=info.bite else { return false }
    var k=1
    while pet.frameNumber<bite && k<400 { pet.advance(to:time+Double(k)/60);k+=1 }
    guard pet.frameNumber==bite,let berry=desk.berries.centre else { return false }
    let lips=desk.panel.convertPoint(toScreen:pet.convert(lip(info,frame:pet.frameNumber,rect:petPicture,mirrored:pet.mirrored),to:nil))
    return hypot(berry.x-lips.x,berry.y-lips.y)<=1.5
}
func treatChecks() {
    let pet=desk.pet!
    let screen=desk.panel.screen!.visibleFrame
    desk.panel.setFrameOrigin(CGPoint(x:screen.midX-desk.panel.frame.width/2,y:screen.midY-desk.panel.frame.height/2))
    pet.act("Standing_Idle",frame:0,facingLeft:true)
    // The arc is solved: from either side, at every size, the berry meets his lips on the bite frame.
    // A cursor on his face or his belly still gives a full toss, and the berry always comes from in
    // front of him, never from under his feet: its start sits in a forward cone from his lips.
    for size in [70,150,100] {
        let entry=NSMenuItem();entry.tag=size;desk.resize(entry)
        for left in [false,true] {
            for name in ["Berry_Hop","Berry_Scoop"] {
                let info=art.clips[name]!
                let mouth=desk.panel.convertPoint(toScreen:pet.convert(lip(info,frame:info.bite!,rect:petPicture,mirrored:left),to:nil))
                let belly=desk.panel.convertPoint(toScreen:pet.convert(CGPoint(x:left ? 112:132,y:60),to:nil))
                for cursor in [CGPoint(x:left ? screen.minX+15:screen.maxX-15,y:screen.midY),
                               CGPoint(x:mouth.x+(left ? 3:-3),y:mouth.y),belly] {   // far away; on his cheek; on his belly
                    let shot=pet.treatShot(from:cursor,catching:name)!
                    check(shot.clip==name && shot.mirrored==left)
                    let end=shot.point(at:shot.biteTime)
                    check(hypot(end.x-mouth.x,end.y-mouth.y)<=1)
                    check(hypot(shot.origin.x-shot.target.x,shot.origin.y-shot.target.y)>=BerryShot.minimumToss*shot.scale-0.01)
                    check(left ? shot.origin.x<shot.target.x : shot.origin.x>shot.target.x)
                    let rise=atan2(shot.origin.y-shot.target.y,abs(shot.origin.x-shot.target.x))*180 / .pi
                    check(rise>=BerryShot.lowestAngle-0.01 && rise<=BerryShot.highestAngle+0.01)
                }
            }
        }
    }
    // No berry while his sign still has something to do: a "done!" still due (he finishes his
    // routine first), a note to put away. A berry would cut in, and the board would pop back after.
    let due=fresh();due.berryDesk=desk.berries
    due.act("Life_DustOff",frame:40,facingLeft:true)
    let u0=CACurrentMediaTime()
    due.at(u0) { due.update(turn("work","berry-due")) }
    due.at(u0+30) { due.update(turn("done","berry-due")) }
    check(due.clip=="Life_DustOff" && !due.canGiveBerry)
    // The rest starts from a settled sign: whatever earlier checks left due plays out first.
    let s0=CACurrentMediaTime()
    check(walk(pet,from:s0,to:s0+20) { $0.canGiveBerry } != nil)
    pet.act("Standing_Idle",frame:0,facingLeft:true)
    // One menu click, one catch. Nothing covers the screen or takes clicks, and focus stays with
    // the app you were in; the line is greyed until the chomp is over, and a second berry meanwhile
    // is ignored.
    // His panel and the menu bar icon's own window may take clicks; nothing else that shows may.
    func noTakeover() { check(picker()==nil && app.windows.allSatisfy { !$0.isVisible || $0 === desk.panel || $0 === desk.statusItem?.button?.window || $0.ignoresMouseEvents }) }
    let line=desk.contextMenu(previews:false).items.first { $0.title=="Give Cronk a berry" }!
    check(desk.validateMenuItem(line))
    let front=NSWorkspace.shared.frontmostApplication,wasActive=app.isActive,key=app.keyWindow
    desk.feed();noTakeover()
    let t0=CACurrentMediaTime()
    RunLoop.current.run(until:Date().addingTimeInterval(0.1))   // an activation would have landed by now
    check(NSWorkspace.shared.frontmostApplication==front && app.isActive==wasActive && app.keyWindow==key)
    let first=pet.clip   // hop or scoop, whichever is next: earlier checks may have given berries
    check(first.hasPrefix("Berry_") && pet.feeding && !desk.validateMenuItem(line))
    pet.giveBerry(from:CGPoint(x:screen.minX+20,y:screen.midY));check(pet.clip==first)
    pet.advance(to:t0+0.4);check(desk.berries.isShowing && pet.catches==0);noTakeover()
    // Clicking or grabbing him mid-catch does nothing; the berry still lands.
    let belly=desk.panel.convertPoint(toScreen:pet.convert(CGPoint(x:122,y:76),to:nil))
    pet.beginDrag(at:belly);pet.drag(to:CGPoint(x:belly.x+30,y:belly.y+20))
    check(!pet.isCarrying && pet.feeding)
    // On the tick that shows his bite frame, the berry on screen sits in the lips drawn on it.
    check(landsInLips(pet,from:t0+0.4))
    pet.advance(to:t0+0.97);check(pet.catches==1 && !desk.berries.isShowing)
    pet.advance(to:t0+2);check(!pet.feeding && pet.clip != first && desk.validateMenuItem(line))
    // The next berry gets the other catch: hop and scoop take turns. From the left, he faces left.
    pet.act("Standing_Idle",frame:0,facingLeft:false)
    pet.giveBerry(from:CGPoint(x:screen.minX+20,y:screen.midY));check(pet.clip==(first=="Berry_Hop" ? "Berry_Scoop":"Berry_Hop") && pet.mirrored)
    let t1=CACurrentMediaTime()
    pet.advance(to:t1+0.97);check(pet.catches==2)
    pet.advance(to:t1+2);check(!pet.feeding)
    // Mid-routine, seated or asleep, he gets ready first; the berry flies once he stands.
    for (clip,first) in [("Life_DustOff","Berry_Hop"),("Life_PawWash","Stand_Up"),("Sleep_Back","Sleep_Up")] {
        let busy=fresh();busy.berryDesk=desk.berries
        busy.act(clip,frame:clip=="Sleep_Back" ? 0:40,facingLeft:true);busy.giveBerry(from:CGPoint(x:300,y:300))
        check(busy.clip==first && busy.feeding)
        let b0=CACurrentMediaTime()
        check(walk(busy,from:b0,to:b0+10) { $0.catches==1 } != nil);busy.endTreat()
    }
    let reader=fresh();reader.berryDesk=desk.berries
    reader.act("Desk_Idle",frame:0,facingLeft:true);reader.at(CACurrentMediaTime()) { reader.previewActivity("Read",length:40) }
    reader.advance(to:CACurrentMediaTime()+3);reader.giveBerry(from:CGPoint(x:300,y:300))
    check(reader.clip=="Stand_Up" && reader.feeding);reader.endTreat()
    // A request that comes in while he gets up or mid-catch waits for the chomp; then the sign.
    for start in ["Standing_Idle","Life_PawWash"] {
        let eater=fresh();eater.berryDesk=desk.berries
        eater.act(start,frame:start=="Standing_Idle" ? 0:40,facingLeft:true)
        eater.giveBerry(from:CGPoint(x:300,y:300));eater.update(status([waiting("mid-\(start)")]))
        check(eater.feeding)
        let e0=CACurrentMediaTime()
        check(walk(eater,from:e0,to:e0+10) { $0.catches==1 } != nil)
        check(walk(eater,from:e0+10,to:e0+20) { $0.clip.hasPrefix("Life_Sign") } != nil)
    }
    // A celebration, a nudge or a shake is cut short softly, not with a pop.
    for clip in ["New_Chat","Nudge_Tap","Water_Shake"] {
        let party=fresh();party.berryDesk=desk.berries
        party.act(clip,frame:40,facingLeft:false)
        party.giveBerry(from:CGPoint(x:300,y:300))   // from his right: he already faces it
        check(party.clip.hasPrefix("Berry_") && !party.mirrored && party.crossfading);party.endTreat()
    }
    // A berry from behind him turns him round with a soft cut as his catch starts, not a snap.
    let turner=fresh();turner.berryDesk=desk.berries
    turner.act("Desk_Idle",frame:0,facingLeft:true)
    let w0=CACurrentMediaTime()
    turner.at(w0) { turner.giveBerry(from:CGPoint(x:300,y:300)) }   // from his right
    let turned=walk(turner,from:w0,to:w0+3,step:1.0/60) { $0.clip.hasPrefix("Berry_") }
    check(turned != nil && !turner.mirrored)
    turner.at(turned ?? w0) { check(turner.crossfading) };turner.endTreat()
    // Hiding him mid-catch ends the treat: no berry is left on screen.
    pet.act("Standing_Idle",frame:0,facingLeft:true);pet.giveBerry(from:CGPoint(x:screen.minX+20,y:screen.midY))
    pet.advance(to:CACurrentMediaTime()+0.3);check(desk.berries.isShowing)
    pet.quietForTrip();check(!pet.feeding && !desk.berries.isShowing)
    // Resized, or moved by a display change, mid-flight: the berry re-aims and still lands in his lips.
    for change in ["resize","screens"] {
        pet.act("Standing_Idle",frame:0,facingLeft:true)
        let r0=CACurrentMediaTime()
        pet.at(r0) { pet.giveBerry(from:CGPoint(x:screen.minX+20,y:screen.midY)) }
        pet.advance(to:r0+0.3)
        if change=="resize" { let bigger=NSMenuItem();bigger.tag=150;desk.resize(bigger) }
        else { desk.applicationDidChangeScreenParameters(Notification(name:NSApplication.didChangeScreenParametersNotification)) }
        check(pet.feeding && desk.berries.isShowing)
        check(landsInLips(pet,from:r0+0.3))
        pet.advance(to:r0+2);check(!pet.feeding)
    }
    // Resized while he gets up, even to the size he has, the berry waits and flies at his new size.
    let back=NSMenuItem();back.tag=100;desk.resize(back)
    pet.act("Desk_Idle",frame:0,facingLeft:true)
    let g0=CACurrentMediaTime()
    pet.at(g0) { pet.giveBerry(from:CGPoint(x:screen.minX+20,y:screen.midY)) }
    check(pet.clip=="Stand_Up")
    desk.resize(back);check(pet.feeding)
    let bigger=NSMenuItem();bigger.tag=150;desk.resize(bigger);check(pet.feeding)
    let up=walk(pet,from:g0,to:g0+3,step:1.0/60) { $0.clip.hasPrefix("Berry_") }
    check(up != nil && landsInLips(pet,from:up ?? g0))
    pet.advance(to:(up ?? g0)+2);check(!pet.feeding)
    desk.resize(back)
    // While a request waits, there are no berries. Answered, the line comes back once he has put
    // his note away.
    pet.update(status([waiting("no-berry")]));check(!desk.validateMenuItem(line))
    pet.giveBerry(from:CGPoint(x:300,y:300));check(!pet.feeding)
    pet.update(status())
    let a0=CACurrentMediaTime()
    check(walk(pet,from:a0,to:a0+20) { _ in desk.validateMenuItem(line) } != nil && !pet.clip.hasPrefix("Life_Sign"))
    // A berry can't cut a sign beat: while he shows "done! ♥" there is no berry, so the board never
    // pops back into his paws for a put-away after the chomp.
    let proud=fresh();proud.berryDesk=desk.berries
    let d0=CACurrentMediaTime()
    proud.at(d0) { proud.update(turn("work","berry-done")) }
    proud.at(d0+30) { proud.update(turn("done","berry-done")) }
    check(walk(proud,from:d0+30,to:d0+45) { $0.clip=="Life_SignDone" } != nil)
    check(!proud.canGiveBerry)
    proud.giveBerry(from:CGPoint(x:300,y:300))
    check(!proud.feeding && proud.clip=="Life_SignDone")
    print("Passed the berry treat: solved arcs at every size and side, in the lips shown on the bite frame, one click one catch with focus kept, hop and scoop in turn, soft cuts and turns, getting up first, re-aimed after a resize or display change, alerts after the chomp, nothing covering the screen.")
}
DispatchQueue.main.async {
    routineChecks();repertoireGroups();marchMarkChecks();poofChecks();propPlateChecks();squishChecks();signRunChecks();calmLifeChecks();calmPreviewReverts();readingChecks();alertEdgeChecks();propPinChecks();moodChecks();desk.placeCompanion();quietMeals();quietChrome();homeChecks();menuBarChecks();gestures()
    // Measure the real display link during a moving, loaded carry.
    let pet=desk.pet!,panel=desk.panel!,previous=pet.onTick
    let origin=panel.convertPoint(toScreen:pet.convert(CGPoint(x:122,y:76),to:nil))
    var ticks=[Double]()
    pet.beginDrag(at:origin);pet.drag(to:CGPoint(x:origin.x+5,y:origin.y+5))
    pet.onTick={ t in
        previous?(t)
        if pet.isCarrying {
            ticks.append(CACurrentMediaTime())
            pet.drag(to:CGPoint(x:origin.x+20*sin(5*t),y:origin.y+8*sin(7*t)))
        }
    }
    after(2.1) {
        check(ticks.count>30)
        let delta=zip(ticks.dropFirst(),ticks).map(-).sorted()
        print(String(format:"Held carry %.1f display callbacks/s; p95 %.2f ms.",Double(ticks.count-1)/(ticks.last!-ticks.first!),1000*delta[Int(Double(delta.count)*0.95)]))
        pet.release(at:origin)
        after(0.4) {
            let perch=panel.frame.origin
            let a=waiting("A"),b=waiting("B");pet.update(status([a]))
            let scroll=CGEvent(scrollWheelEvent2Source:nil,units:.pixel,wheelCount:2,wheel1:0,wheel2:68,wheel3:0)!
            scroll.setIntegerValueField(.scrollWheelEventIsContinuous,value:1)
            pet.scrollWheel(with:NSEvent(cgEvent:scroll)!)
            check(desk.snoozing)
            after(2.1) {
                check(!panel.isVisible);pet.update(status([a],"reply"));check(desk.snoozing)
                pet.update(status([a,b]));check(desk.crossing?.entering==true && panel.isVisible)
                after(3.1) {
                    check(!desk.snoozing && desk.crossing==nil && panel.frame.origin==perch);pet.update(status())
                    treatChecks()
                    print("Passed physical pinch, all menu sizes, swipe, duplicate suppression and alert return.")
                    desk.berries.hide();panel.orderOut(nil);defaults.removePersistentDomain(forName:suite);exit(0)
                }
            }
        }
    }
}
app.run()
