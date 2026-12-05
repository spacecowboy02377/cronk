import AppKit
import Foundation

// A portrait performance cut using the desktop renderer, catch sockets and drag springs.
let resources=URL(fileURLWithPath:CommandLine.arguments[1])
let art=try Art(folder:resources)
let out=CommandLine.arguments[2]
let pickups=CommandLine.arguments.dropFirst(4).first=="--pickups"
let W=1080,H=pickups ? 446:1350
let encoder=Process(), pipe=Pipe()
encoder.executableURL=URL(fileURLWithPath:CommandLine.arguments[3])
encoder.arguments=["-y","-loglevel","error","-f","rawvideo","-pixel_format","rgba","-video_size","\(W)x\(H)","-framerate","60","-i","pipe:0","-an","-c:v","libx264","-preset","fast","-crf","17","-pix_fmt","yuv420p","-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709","-movflags","+faststart",out]
encoder.standardInput=pipe
try encoder.run()
let bitmap=NSBitmapImageRep(bitmapDataPlanes:nil,pixelsWide:W,pixelsHigh:H,bitsPerSample:8,samplesPerPixel:4,
                             hasAlpha:true,isPlanar:false,colorSpaceName:.deviceRGB,bitmapFormat:[],bytesPerRow:W*4,bitsPerPixel:32)!
let graphics=NSGraphicsContext(bitmapImageRep:bitmap)!
let ink=color(0x223b34), muted=color(0x486152)
let base=CGRect(x:86,y:148,width:548,height:548)
let exitPath=Crossing(from:base.origin,home:base.origin,edge:-base.width,scale:1.8,entering:false,sign:-1)
let arrival=Crossing(from:CGPoint(x:-base.width,y:base.minY),home:base.origin,edge:-base.width,scale:1.8,entering:true,sign:-1)
let surface=CarrySurface(art:art,clip:"Desk_Idle",index:26,image:art.frame("Desk_Idle",26)!,pin:CGPoint(x:0.61,y:0.47))!
let grab=surface.grip(in:base,mirrored:true)
var drag=BellyDrag(surface:surface,at:grab,time:0)
var portraitDrop:DeskDrop?
func title(_ a:String,_ b:String) {
    text(a,at:CGPoint(x:49,y:689),font:roundedFont(73,.heavy),ink:ink,tracking:-3.7)
    text(b,at:CGPoint(x:53,y:651),font:roundedFont(26,.medium),ink:muted,tracking:-0.5)
}
func stroke(_ a:CGPoint,_ b:CGPoint,_ width:CGFloat,_ tint:NSColor) {
    let shape=NSBezierPath();shape.move(to:a);shape.line(to:b);shape.lineWidth=width;shape.lineCapStyle = .round
    tint.setStroke();shape.stroke()
}
func bulletin(_ rect:CGRect) {
    let body=CGRect(x:rect.midX-109,y:rect.minY+rect.height*0.74,width:218,height:76)
    let card=NSBezierPath(roundedRect:body,xRadius:21,yRadius:21)
    let tail=NSBezierPath();tail.move(to:CGPoint(x:body.midX-21,y:body.minY+1));tail.line(to:CGPoint(x:body.midX-9,y:body.minY-14));tail.line(to:CGPoint(x:body.midX+2,y:body.minY+1));tail.close()
    color(0xfff9e9).setFill();ink.setStroke();tail.lineWidth=2;tail.fill();tail.stroke();card.lineWidth=2;card.fill();card.stroke()
    color(0xfff9e9).setFill();NSBezierPath(rect:CGRect(x:body.midX-19,y:body.minY-1,width:19,height:4)).fill()
    text("Codex · Tamagocode",at:CGPoint(x:body.minX+18,y:body.minY+44),font:roundedFont(17,.semibold),ink:muted)
    text("Needs your OK.",at:CGPoint(x:body.minX+17,y:body.minY+8),font:roundedFont(27,.bold),ink:ink)
}
func shadow(_ rect:CGRect, _ opacity:CGFloat=1, clip:String="", frame:Int=0) {
    color(0x647856,0.19*opacity).setFill()
    let standing=CGRect(x:rect.midX-rect.width*0.234,y:rect.minY+rect.height*0.061,width:rect.width*0.468,height:rect.height*0.044)
    NSBezierPath(ovalIn:groundShadow(standing,in:rect,clip:clip,frame:frame,routine:art.clips[clip]?.routine)).fill()
}
func actor(_ name:String,_ i:Int,_ rect:CGRect,_ left:Bool=true,_ showMarks:Bool=true) {
    if let image=art.frame(name,i),let info=art.clips[name] { drawIdleActor(image,name:name,frame:i,in:rect,mirrored:left,info:info,props:art.props) }
    if showMarks { drawAccents(name,i,in:rect,mirrored:left,info:art.clips[name]!) }
}
func practice(_ f:Int,hit:Bool) {
    let name=hit ? "Berry_Hop":"Berry_Scoop",side=hit
    let info=art.clips[name]!,bite=info.bite!,origin=CGPoint(x:hit ? 26:682,y:hit ? 562:225)
    func jaw(_ i:Int)->CGPoint {lip(info,frame:i,rect:base,mirrored:side)}
    let target=jaw(bite),aim=hit ? target:CGPoint(x:target.x-140,y:target.y-83)
    let shot=BerryShot(origin:origin,aim:aim,target:target,clip:name,mirrored:side,scale:base.width/194,biteTime:Double(bite)/60)
    let contact=shot.firstContact(from:0,to:Double(f)/60,jaw:jaw)
    actor(name,f,base,side,contact != nil)
    if let contact {
        let u=unit((Double(f)/60-contact)/0.085),p=shot.point(at:contact),q=jaw(f)
        art.props.drawBerry(center:CGPoint(x:p.x+(q.x-p.x)*u,y:p.y+(q.y-p.y)*u),radius:22*(1-smooth(u)),spin:0)
    } else {
        let age=Double(f)/60,fade=1-smooth((age-shot.biteTime-0.2)/0.28)
        art.props.drawBerry(center:shot.point(at:age),radius:22*fade,spin:age*7)
    }
}
func drawReturn(_ drop:DeskDrop,elapsed:Double,rest:CGRect,left:Bool) {
    if elapsed<drop.duration {
        let body=CGRect(origin:drop.position(at:elapsed),size:rest.size)
        shadow(rest,0.25+0.75*smooth(elapsed/drop.duration))
        drop.draw(in:body,mirrored:left,at:elapsed)
    } else {
        let f=DeskDrop.contactFrame+Int((elapsed-drop.duration)*60),end=art.clips[DeskDrop.clip]!.frames
        shadow(rest)
        actor(f<end ? DeskDrop.clip:"Desk_Idle",f<end ? f:f-end,rest,left,false)
    }
}
func pickupStudy() {
    let labels=["Cheek","Belly","Paw"]
    let pins=[CGPoint(x:0.41,y:0.46),CGPoint(x:0.52,y:0.70),CGPoint(x:0.745,y:0.55)]
    let rect=CGRect(x:44,y:47,width:266,height:266)
    var drags=pins.map { pin -> BellyDrag in
        let surface=CarrySurface(art:art,clip:"Desk_Idle",index:0,image:art.frame("Desk_Idle",0)!,pin:pin)!
        return BellyDrag(surface:surface,at:surface.grip(in:rect,mirrored:false),time:0)
    }
    var drops=[DeskDrop?](repeating:nil,count:pins.count)
    for f in 0..<314 {
        autoreleasepool {
            NSGraphicsContext.saveGraphicsState();NSGraphicsContext.current=graphics
            let ctx=graphics.cgContext
            color(0xf2eee3).setFill();ctx.fill(CGRect(x:0,y:0,width:W,height:H))
            let age=Double(f-17)/60
            for i in pins.indices {
                ctx.saveGState();ctx.translateBy(x:CGFloat(i)*360,y:0)
                if i>0 { stroke(CGPoint(x:0,y:34),CGPoint(x:0,y:412),1,color(0xd1cdbd)) }
                let label=labels[i] as NSString, font=roundedFont(22,.semibold)
                text(labels[i],at:CGPoint(x:180-label.size(withAttributes:[.font:font]).width/2,y:18),font:font,ink:ink)
                let grip=drags[i].surface.grip(in:rect,mirrored:false)
                let release=2.84,t=min(age,release),lift=smooth(t/0.34)
                let sweep=34*smooth((t-0.56)/0.28)-70*smooth((t-1.02)/0.32)+55*smooth((t-1.64)/0.29)
                let dx=(sweep-(i==2 ? 56:2))*lift
                let dy=(i==2 ? 110.0:92.0)*lift+29*smooth((t-1.13)/0.30)-19*smooth((t-1.86)/0.37)
                let point=CGPoint(x:grip.x+dx,y:grip.y+dy)
                let body=rect.offsetBy(dx:dx,dy:dy)
                if age<0 {
                    shadow(rect);actor("Desk_Idle",0,rect,false,false)
                } else if age<release {
                    drags[i].step(to:point,time:age,scale:rect.width/194,mirrored:false)
                    shadow(rect,1-0.75*lift);drags[i].draw(in:body,mirrored:false)
                    let size:CGFloat=31
                    pinchCursor.image.draw(in:CGRect(x:point.x-6*size/32,y:point.y-23*size/32,width:size,height:size),
                                           from:.zero,operation:.sourceOver,fraction:1)
                } else {
                    if drops[i]==nil { drops[i]=DeskDrop(carry:drags[i],from:body.origin,home:rect.origin,scale:rect.width/194) }
                    drawReturn(drops[i]!,elapsed:age-release,rest:rect,left:false)
                }
                ctx.restoreGState()
            }
            NSGraphicsContext.restoreGraphicsState()
            pipe.fileHandleForWriting.write(Data(bytesNoCopy:bitmap.bitmapData!,count:W*H*4,deallocator:.none))
        }
    }
}
if pickups { pickupStudy() }
let tapStart=192, waveStart=tapStart+art.clips["Nudge_Tap"]!.frames
let fussStart=waveStart+art.clips["Nudge_Wave"]!.frames
let replyStart=fussStart+art.clips["Nudge_Fuss"]!.frames
let newChatStart=replyStart+art.clips["Reply_Hop"]!.frames
let berryStart=newChatStart+art.clips["New_Chat"]!.frames
let pickupStart=berryStart+299, sleepStart=pickupStart+204
let count=pickups ? 0:sleepStart+216
for i in 0..<count {
    autoreleasepool {
        let t=Double(i)/60
        NSGraphicsContext.saveGraphicsState();NSGraphicsContext.current=graphics
        let ctx=graphics.cgContext
        ctx.saveGState();ctx.scaleBy(x:1.5,y:1.5)
        let bg = i<berryStart ? 0xe5e9f5 : i<pickupStart ? 0xedf2d9 : i<sleepStart ? 0xf6e4d4 : 0xe2edf0
        color(bg).setFill();NSBezierPath(rect:CGRect(x:0,y:0,width:720,height:900)).fill()
        art.props.drawBerry(center:CGPoint(x:66,y:842),radius:15,spin:-0.18)
        text("Tamagocode",at:CGPoint(x:92,y:825),font:roundedFont(28,.heavy),ink:ink,tracking:-0.9)
        stroke(CGPoint(x:52,y:801),CGPoint(x:668,y:801),1.2,color(0x708376,0.45))
        if i<68 {
            title("Swipe him away.","He’ll come back when your code needs you.")
            let (p,name,f)=exitPath.sample(t)
            let rect=CGRect(origin:p,size:base.size);shadow(rect);actor(name,f,rect)
        } else if i<tapStart {
            title("You rang?!","Codex has a question.")
            let age=Double(i-68)/60,(p,name,f)=arrival.sample(age)
            let rect=CGRect(origin:p,size:base.size);shadow(rect);actor(name,f,rect,false)
            if age>arrival.runTime+0.15 { bulletin(rect) }
        } else if i<replyStart {
            let first=i<waveStart,second=i<fussStart
            title(first ? "Psst." : second ? "Still there?" : "Hellooo?!",
                  first ? "A little tap when he needs your input." : second ? "25 seconds. The paw comes up." : "75 seconds. Both paws are involved.")
            shadow(base);actor(first ? "Nudge_Tap" : second ? "Nudge_Wave" : "Nudge_Fuss",
                               i-(first ? tapStart : second ? waveStart : fussStart),base,false)
        } else if i<berryStart {
            let reply=i<newChatStart
            title(reply ? "You answered!" : "New chat!","He’s happy to see you.")
            shadow(base);actor(reply ? "Reply_Hop":"New_Chat",i-(reply ? replyStart:newChatStart),base,false)
        } else if i<pickupStart {
            let f=i-berryStart
            title(f<102 ? "Croco, catch!" : f<194 ? "Wide!" : "His berry!",
                  f<102 ? "Drag from anywhere. Release at his mouth." : f<194 ? "That one is going past his nose." : "He’s taking it personally.")
            shadow(base)
            if f<102 { practice(f,hit:true) } else if f<194 { practice(f-102,hit:false) }
            else { actor("Berry_Tantrum",f-194,base,false) }
        } else if i<sleepStart {
            let age=Double(i-pickupStart)/60,release=1.80,t=min(age,release),lift=smooth(t/0.34)
            title(age<release ? "Got your cheek.":"Oof.","He follows your hand, then finds his feet.")
            let dx=lift*(73*smooth((t-0.24)/0.36)-122*smooth((t-0.82)/0.38)+64*smooth((t-1.26)/0.34))
            let dy=lift*(99+18*sin(t*4.6))
            let p=CGPoint(x:grab.x+dx,y:grab.y+dy),rect=base.offsetBy(dx:dx,dy:dy)
            if age<release {
                drag.step(to:p,time:age,scale:base.width/194,mirrored:true)
                shadow(base,1-0.73*lift);drag.draw(in:rect,mirrored:true)
                pinchCursor.image.draw(in:CGRect(x:p.x-9,y:p.y-35,width:48,height:48),from:.zero,operation:.sourceOver,fraction:1)
            } else {
                if portraitDrop==nil { portraitDrop=DeskDrop(carry:drag,from:rect.origin,home:base.origin,scale:base.width/194) }
                drawReturn(portraitDrop!,elapsed:age-release,rest:base,left:true)
            }
        } else {
            title("Clocked out.","Five quiet minutes. Belly up.")
            let f=i-sleepStart, name=f<90 ? "Sleep_Down":"Sleep_Back", frame=f<90 ? f:f-90
            shadow(base,clip:name,frame:frame)
            actor(name,frame,base)
        }
        stroke(CGPoint(x:52,y:112),CGPoint(x:668,y:112),1.2,color(0x708376,0.45))
        text("Creature Animation Workshop",at:CGPoint(x:52,y:66),font:roundedFont(25,.bold),ink:ink,tracking:-0.6)
        text("Walter Homs on Patreon",at:CGPoint(x:53,y:39),font:roundedFont(18,.medium),ink:muted)
        ctx.restoreGState();NSGraphicsContext.restoreGraphicsState()
        pipe.fileHandleForWriting.write(Data(bytesNoCopy:bitmap.bitmapData!,count:W*H*4,deallocator:.none))
    }
}
try pipe.fileHandleForWriting.close()
encoder.waitUntilExit()
exit(encoder.terminationStatus)
