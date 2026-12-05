import AppKit

let folder=URL(fileURLWithPath:CommandLine.arguments[1])
let grid=[
    ["PawWash","Patrol","Squats","WallBall"],
    ["CheekScratch","FloorDetective","Flamingo","SkyToss"],
    ["SnoutWipe","TailChase","ArmCircles","Dribble"],
    ["ToeCheck","Tiptoe","LongStretch","NoseBalance"],
    ["DustOff","Backpedal","TippyToes","ShadowBox"],
    ["Hello","Yawn","Hiccups","ChinRest"],
    ["BellyPat","ScentCheck"]
]
let requested=Array(CommandLine.arguments.dropFirst(4))
let firstLook=requested==["--first-look"]
// Keep similar openings adjacent. All 26 use the same background and desktop camera.
let firstLookOrder=["Hello","Yawn","SnoutWipe","PawWash","CheekScratch","ToeCheck","ChinRest","BellyPat",
                    "Hiccups","DustOff","FloorDetective","ScentCheck","TippyToes","Tiptoe","Patrol","TailChase",
                    "Flamingo","LongStretch","Squats","ArmCircles","ShadowBox","Backpedal","WallBall","Dribble","SkyToss","NoseBalance"]
let solo = !requested.isEmpty
let groups=solo ? (firstLook ? firstLookOrder:requested).map { [$0] }:grid
let artists=try (0..<(solo ? 1:4)).map { _ in try Art(folder:folder) }
let width=firstLook ? 488:solo ? 640:960,height=firstLook ? 448:solo ? 480:768
let canvas=NSBitmapImageRep(bitmapDataPlanes:nil,pixelsWide:width,pixelsHigh:height,bitsPerSample:8,
                            samplesPerPixel:4,hasAlpha:true,isPlanar:false,colorSpaceName:.deviceRGB,
                            bitmapFormat:[],bytesPerRow:width*4,bitsPerPixel:32)!
let graphics=NSGraphicsContext(bitmapImageRep:canvas)!
let pipe=Pipe(),encoder=Process()
encoder.executableURL=URL(fileURLWithPath:CommandLine.arguments[3])
encoder.arguments=["-y","-loglevel","error","-f","rawvideo","-pixel_format","rgba","-video_size","\(width)x\(height)",
                   "-framerate","60","-i","pipe:0","-an","-c:v","libx264","-preset","fast","-crf","17",
                   "-pix_fmt","yuv420p","-movflags","+faststart",CommandLine.arguments[2]]
encoder.standardInput=pipe;try encoder.run()
let panel=CGRect(origin:.zero,size:designSize)
let paper=[0xebeeda,0xf4e7d8,0xe3eaf1,0xe9e3f0]
for group in groups {
    let names=group.map { "Life_"+$0 }
    let clips=names.map { artists[0].clips[$0]! }
    for (i,name) in names.enumerated() { artists[i].prepareRoutine(name) }
    let activeFrames=firstLook ? min(60,clips[0].frames):clips.map(\.frames).max()!
    for frame in 0..<(activeFrames+9) {
        autoreleasepool {
            NSGraphicsContext.saveGraphicsState();NSGraphicsContext.current=graphics
            let ctx=graphics.cgContext
            for i in names.indices {
                ctx.saveGState()
                let pair = !solo && group.count==2
                let x=solo ? 0:(i%2)*480,y=solo || pair ? 0:(1-i/2)*384
                ctx.translateBy(x:CGFloat(x),y:CGFloat(y))
                color(solo ? 0xf3ebdb:paper[i]).setFill();ctx.fill(CGRect(x:0,y:0,width:solo ? width:480,height:solo || pair ? height:384))
                if firstLook && frame>=activeFrames {ctx.restoreGState();continue}
                if pair { ctx.translateBy(x:0,y:192) }
                let info=clips[i],name=names[i],f=min(info.frames-1,frame)
                let origin=firstLook ? CGPoint.zero:solo ? CGPoint(x:28,y:32):CGPoint(x:40,y:45)
                let scale:CGFloat=firstLook ? 2:solo ? 584/244:400/244
                ctx.saveGState();ctx.translateBy(x:origin.x,y:origin.y);ctx.scaleBy(x:scale,y:scale)
                let shift=info.routine!.offset(frame:f,width:petPicture.width,mirrored:false)
                let picture=petPicture.offsetBy(dx:shift,dy:0)
                let footprint=groundShadow(CGRect(x:72,y:9,width:99,height:10),in:picture,clip:name,frame:f,routine:info.routine)
                color(0x667452,0.17).setFill();NSBezierPath(ovalIn:footprint.offsetBy(dx:shift/0.64,dy:0)).fill()
                let sprite=artists[i].frame(name,f)
                if let sprite { drawIdleActor(sprite,name:name,frame:f,in:picture,mirrored:false,info:info,props:artists[i].props) }
                if name=="Life_WallBall" && !firstLook {
                    // The desktop window is transparent. Mark its edge in the film so the rebound reads.
                    color(0x716f61,0.24).setFill();ctx.fill(CGRect(x:panel.maxX,y:28,width:0.9,height:110))
                }
                IdleBerry.sample(clip:name,info:info,frame:f,picture:picture,perch:panel,mirrored:false)?.drawHeldOrFlying(
                    using:artists[i].props,sprite:sprite,routine:info.routine,frame:f,in:picture,mirrored:false)
                drawAccents(name,f,in:picture,mirrored:false,info:info)
                ctx.restoreGState()
                if solo { ctx.restoreGState();continue }
                let title=info.routine!.title,font=roundedFont(23,.semibold)
                let labelWidth=(title as NSString).size(withAttributes:[.font:font]).width
                text(title,at:CGPoint(x:240-labelWidth/2,y:15),font:font,ink:color(0x294337))
                ctx.restoreGState()
            }
            NSGraphicsContext.restoreGraphicsState()
            pipe.fileHandleForWriting.write(Data(bytesNoCopy:canvas.bitmapData!,count:width*height*4,deallocator:.none))
        }
    }
}
try pipe.fileHandleForWriting.close();encoder.waitUntilExit();exit(encoder.terminationStatus)
