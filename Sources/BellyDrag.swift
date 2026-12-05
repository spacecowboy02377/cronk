import AppKit
import Compression

private let maskSide = Int(CrocoMask)
private let maskBytes = maskSide * maskSide * 4

private struct GripAtlas {
    let frames: Int
    let data: Data

    init?(_ url: URL, frames: Int) {
        guard let data=try? Data(contentsOf:url,options:.alwaysMapped), data.count >= (frames+1)*4 else { return nil }
        self.frames=frames
        self.data=data
    }
    func frame(_ index: Int,bytes:Int=maskBytes) -> Data? {
        guard (0..<frames).contains(index) else { return nil }
        var pixels=Data(count:bytes)
        let n=data.withUnsafeBytes { src -> Int in
            let a=Int(src.loadUnaligned(fromByteOffset:index*4,as:UInt32.self))
            let b=Int(src.loadUnaligned(fromByteOffset:(index+1)*4,as:UInt32.self))
            guard a >= (frames+1)*4, b>a, b<=src.count else { return 0 }
            return pixels.withUnsafeMutableBytes { dst in
                compression_decode_buffer(dst.bindMemory(to:UInt8.self).baseAddress!,bytes,
                    src.bindMemory(to:UInt8.self).baseAddress!+a,b-a,nil,COMPRESSION_ZLIB)
            }
        }
        return n==bytes ? pixels : nil
    }
}

private struct HeldTrack {
    let name: String
    let count: Int
    let vertices: Data
    let vertexCount: Int
    let materials: GripAtlas
    let picks:GripAtlas?
    let head:GripAtlas?

    init?(_ name:String, art:Art, folder:URL) {
        guard let count=art.clips[name]?.frames, count>0,
              let materials=GripAtlas(folder.appendingPathComponent(name+".grip"),frames:count),
              let vertices=try? Data(contentsOf:folder.appendingPathComponent(name+".vertices"),options:.alwaysMapped),
              vertices.count>=4 else { return nil }
        let vc=vertices.withUnsafeBytes { Int($0.loadUnaligned(as:UInt32.self)) }
        guard vc>0,vc<=65535,vertices.count==4+count*vc*4 else { return nil }
        self.name=name;self.count=count;self.materials=materials;self.vertices=vertices;vertexCount=vc
        picks=GripAtlas(folder.appendingPathComponent(name+".pick"),frames:count)
        head=GripAtlas(folder.appendingPathComponent(name+".follow"),frames:count)
    }
    func offset(_ frame:Int)->Int { 4+frame*vertexCount*4 }
}

private struct GripContact {
    let face:Int
    let vertices: [Int]
    let barycentric: [CGFloat]
    let remainder: CGPoint

    init?(pin:CGPoint, picks:Data, triangles:Data, vertexCount:Int) {
        let x=min(maskSide-1,max(0,Int(pin.x*CGFloat(maskSide))))
        let y=min(maskSide-1,max(0,Int(pin.y*CGFloat(maskSide))))
        let at=4*(y*maskSide+x)
        let face=Int(picks[at])+256*Int(picks[at+1]);self.face=face
        guard 6*(face+1)<=triangles.count else { return nil }
        vertices=triangles.withUnsafeBytes { buf in
            (0..<3).map { Int(buf.loadUnaligned(fromByteOffset:6*face+2*$0,as:UInt16.self)) }
        }
        guard vertices.allSatisfy({$0<vertexCount}) else { return nil }
        let u=CGFloat(picks[at+2])/255,v=CGFloat(picks[at+3])/255
        barycentric=[1-u-v,u,v]
        remainder=CGPoint(x:pin.x-(CGFloat(x)+0.5)/CGFloat(maskSide),y:pin.y-(CGFloat(y)+0.5)/CGFloat(maskSide))
    }
    func location(in track:HeldTrack,frame:Int)->CGPoint {
        track.vertices.withUnsafeBytes { buf in
            var p=remainder
            for (index,weight) in zip(vertices,barycentric) {
                let k=track.offset(frame)+index*4
                p.x+=weight*CGFloat(buf.loadUnaligned(fromByteOffset:k,as:Int16.self))/16384
                p.y+=weight*CGFloat(buf.loadUnaligned(fromByteOffset:k+2,as:Int16.self))/16384
            }
            return p
        }
    }
}

private struct CarryRig {
    let art:Art
    let picks:Data
    let triangles:Data
    let contact:GripContact
    let entry:HeldTrack
    let loop:HeldTrack
    let loopFrom:Int

    // Bound the rotating window around this particular grip, including the outstretched foot.
    func swingRadius()->CGFloat {
        var far:CGFloat=0
        let tracks=entry.name==loop.name ? [entry]:[entry,loop]
        for track in tracks {
            track.vertices.withUnsafeBytes { bytes in
                for frame in stride(from:0,to:track.count,by:8) {
                    let grip=contact.location(in:track,frame:frame)
                    let base=track.offset(frame)
                    for vertex in stride(from:0,to:track.vertexCount,by:12) {
                        let k=base+vertex*4
                        let dx=CGFloat(bytes.loadUnaligned(fromByteOffset:k,as:Int16.self))/16384-grip.x
                        let dy=CGFloat(bytes.loadUnaligned(fromByteOffset:k+2,as:Int16.self))/16384-grip.y
                        far=max(far,dx*dx+dy*dy)
                    }
                }
            }
        }
        return sqrt(far)
    }

    init?(art:Art,folder:URL,clip:String,index:Int,pin:CGPoint) {
        guard let count=art.clips[clip]?.frames,
              let picks=GripAtlas(folder.appendingPathComponent(clip+".pick"),frames:count)?.frame(index),
              let entry=HeldTrack("Held_Yield",art:art,folder:folder),
              let triangles=try? Data(contentsOf:folder.appendingPathComponent("triangles.bin"),options:.alwaysMapped),
              let contact=GripContact(pin:pin,picks:picks,triangles:triangles,vertexCount:entry.vertexCount) else { return nil }
        self.art=art;self.picks=picks;self.triangles=triangles;self.contact=contact
        let supports=try? Data(contentsOf:folder.appendingPathComponent("supports.bin"),options:.alwaysMapped)
        let part=supports.flatMap { contact.face<$0.count ? $0[contact.face]:nil } ?? 0
        let variants:[UInt8:String]=[1:"Held_Paw_L",2:"Held_Paw_R",3:"Held_Tail"]
        if let name=variants[part],let supported=HeldTrack(name,art:art,folder:folder),
           supported.count>entry.count,supported.vertexCount==entry.vertexCount {
            self.entry=supported;loop=supported;loopFrom=entry.count
        } else {
            guard let breathing=HeldTrack("Held_Breathe",art:art,folder:folder),
                  breathing.vertexCount==entry.vertexCount else { return nil }
            self.entry=entry;loop=breathing;loopFrom=0
        }
    }
}

struct CarrySurface {
    let image: CGImage
    let weights: Data
    let pin: CGPoint             // Source texture coordinates, measured from the upper left.
    let mass: CGPoint
    let radius: CGFloat
    fileprivate let rig:CarryRig?

    init?(art: Art, clip: String, index: Int, image: CGImage, pin: CGPoint) {
        let folder=art.folder.appendingPathComponent("grip")
        guard pin.x>=0,pin.y>=0,pin.x<1,pin.y<1,let count=art.clips[clip]?.frames,
              let material=GripAtlas(folder.appendingPathComponent(clip+".grip"),frames:count)?.frame(index),
              let pixels=image.dataProvider?.data,let ptr=CFDataGetBytePtr(pixels) else { return nil }
        var mx=0.0,my=0.0,total=0.0,far=0.0
        for y in stride(from:0,to:image.height,by:4) {
            for x in stride(from:0,to:image.width,by:4) {
                let w=CGFloat(ptr[y*image.bytesPerRow+4*x+3])/255
                mx+=CGFloat(x)*w;my+=CGFloat(y)*w;total+=w
                if w>0 {
                    let dx=CGFloat(x)/CGFloat(image.width)-pin.x,dy=CGFloat(y)/CGFloat(image.height)-pin.y
                    far=max(far,dx*dx+dy*dy)
                }
            }
        }
        guard total>0 else { return nil }
        self.image=image;weights=material;self.pin=pin
        mass=CGPoint(x:mx/total/CGFloat(image.width),y:my/total/CGFloat(image.height))
        rig=CarryRig(art:art,folder:folder,clip:clip,index:index,pin:pin)
        // Allow for the sampled mesh boundary, full weight drop and inertial overshoot.
        radius=max(sqrt(far),rig?.swingRadius() ?? 0)+0.30
    }
    func grip(in rect: CGRect, mirrored: Bool) -> CGPoint {
        CGPoint(x:rect.minX+(mirrored ? 1-pin.x : pin.x)*rect.width,y:rect.maxY-pin.y*rect.height)
    }
}

enum LiftPhase { case startled, yielding, cradled }
private struct HeldDrawing {
    let track:HeldTrack
    let frame:Int
    let image:CGImage
    let weights:Data
    let pin:CGPoint
    let head:Data?
    init?(rig:CarryRig,track:HeldTrack,frame:Int) {
        guard let image=rig.art.frame(track.name,frame),let weights=track.materials.frame(frame) else { return nil }
        self.track=track;self.frame=frame;self.image=image;self.weights=weights
        pin=rig.contact.location(in:track,frame:frame)
        head=track.head?.frame(frame,bytes:maskSide*maskSide*3)
    }
}

struct BellyDrag {
    let surface: CarrySurface
    private var lastPoint: CGPoint
    private var lastTime: Double
    private let began:Double
    private(set) var velocity=CGPoint.zero, look=CGPoint.zero
    private var cruising=CGPoint.zero, lag=CGPoint.zero, lagVelocity=CGPoint.zero
    private var tail=CGPoint.zero,tailSpeed=CGPoint.zero
    private var omega:CGFloat=0, loadSpeed:CGFloat=0
    private(set) var load:CGFloat=0
    private(set) var angle:CGFloat=0
    private var held:HeldDrawing?
    var age:Double { max(0,lastTime-began) }
    var phase:LiftPhase { age<0.32 ? .startled : age<1.18 ? .yielding : .cradled }
    var materialPin:CGPoint? { held?.pin }
    var heldClip:String? { held?.track.name }

    init(surface: CarrySurface, at point: CGPoint, time: Double) {
        self.surface=surface;lastPoint=point;lastTime=time;began=time
    }
    mutating func step(to point: CGPoint,time: Double,scale: CGFloat,mirrored: Bool) {
        guard time>lastTime else { return }
        let elapsed=time-lastTime,dt=min(0.08,elapsed),follow=1-exp(-24*dt)
        let vx=(point.x-lastPoint.x)/elapsed/scale,vy=(point.y-lastPoint.y)/elapsed/scale
        velocity.x+=(max(-1800,min(1800,vx))-velocity.x)*follow
        velocity.y+=(max(-1800,min(1800,vy))-velocity.y)*follow
        let slow=1-exp(-4.6*dt)
        cruising.x+=(velocity.x-cruising.x)*slow;cruising.y+=(velocity.y-cruising.y)*slow
        let drive=CGPoint(x:velocity.x-cruising.x,y:velocity.y-cruising.y)
        let glance=1-exp(-10*dt)
        look.x+=(0.57*tanh((velocity.x+0.42*drive.x)/300)-look.x)*glance
        look.y+=(0.48*tanh((velocity.y+0.42*drive.y)/265)-look.y)*glance
        lastPoint=point;lastTime=time
        let rx=(surface.mass.x-surface.pin.x)*(mirrored ? -1 : 1),ry=surface.pin.y-surface.mass.y
        let rest=max(-2.48,min(2.48,atan2(-rx,-ry)))*smooth((hypot(rx,ry)-0.025)/0.27)
        let target=rest*smooth(age/0.40)+0.94*tanh(-drive.x/275-velocity.x/860+(drive.y/260+velocity.y/840)*rx)
        let droop=(0.055+0.039*smooth((age-0.11)/0.56))*smooth(age/0.15)
        let inertia=CGPoint(x:-0.100*tanh((drive.x+velocity.x*0.55)/360),
                            y:-0.091*tanh((drive.y+velocity.y*0.55)/340))
        let steps=max(1,Int(ceil(dt*120))),h=dt/Double(steps)
        for _ in 0..<steps {
            omega+=((target-angle)*105-omega*11.5)*h;angle+=omega*h
            loadSpeed+=((droop-load)*145-loadSpeed*18)*h;load+=loadSpeed*h
            lagVelocity.x+=((inertia.x-lag.x)*116-15*lagVelocity.x)*h
            lagVelocity.y+=((inertia.y-lag.y)*116-15*lagVelocity.y)*h
            lag.x+=lagVelocity.x*h;lag.y+=lagVelocity.y*h
            tailSpeed.x+=((inertia.x-tail.x)*62-tailSpeed.x*8)*h
            tailSpeed.y+=((inertia.y-tail.y)*62-tailSpeed.y*8)*h
            tail.x+=tailSpeed.x*h;tail.y+=tailSpeed.y*h
        }
        guard let rig=surface.rig else { return }
        // Register the skin before he opens his mouth or sweeps a limb out of the source pose.
        let sample=max(0,Int((age-0.13)*60)),track=sample<rig.entry.count ? rig.entry:rig.loop
        let index=sample<rig.entry.count ? sample:rig.loopFrom+(sample-rig.entry.count)%(rig.loop.count-rig.loopFrom)
        if held?.track.name==track.name && held?.frame==index { return }
        if let next=HeldDrawing(rig:rig,track:track,frame:index) { held=next }
    }

    fileprivate var releasePixels:Data? { held.flatMap { $0.track.picks?.frame($0.frame) } }

    func draw(in rect:CGRect,mirrored:Bool) { render(in:rect,mirrored:mirrored,fall:nil) }

    fileprivate func render(in rect:CGRect,mirrored:Bool,fall:FallDrawing?) {
        guard let ctx=NSGraphicsContext.current?.cgContext else { return }
        let pivot=surface.grip(in:rect,mirrored:mirrored),side:CGFloat=mirrored ? -1:1
        let progress=fall?.progress ?? 0
        let righting=smooth(progress),strength=1-smooth(progress/0.87)
        let rotation=(angle+max(-0.42,min(0.42,omega*(fall?.time ?? 0))))*(1-righting)
        ctx.saveGState();defer {ctx.restoreGState()}
        if let dest=fall?.pose {
            ctx.translateBy(x:(dest.pin.x-surface.pin.x)*side*rect.width*righting,
                            y:(surface.pin.y-dest.pin.y)*rect.height*righting)
        }
        ctx.translateBy(x:pivot.x,y:pivot.y);ctx.rotate(by:rotation);ctx.translateBy(x:-pivot.x,y:-pivot.y)
        func toTexture(_ world:CGPoint)->CrocoOffset {
            CrocoOffset(x:Float((cos(rotation)*world.x+sin(rotation)*world.y)*side),
                        y:Float(sin(rotation)*world.x-cos(rotation)*world.y))
        }
        let pickup=held==nil ? 0 : smooth(age/0.15)
        let picked=smooth((pickup-0.35)/0.65)
        let change=smooth(progress/0.23)
        let landingMix=fall?.pose==nil ? 0 : smooth((progress-0.025)/0.18)
        func layer(_ image:CGImage,_ weights:Data,_ pin:CGPoint,head:Data?,picks:Data?,
                   target:HeldDrawing?,match:CGFloat,opacity:CGFloat) {
            guard opacity>0.001,let bytes=image.dataProvider?.data,let src=CFDataGetBytePtr(bytes) else { return }
            let width=image.width+2*Int(CrocoPad),pad=CGFloat(CrocoPad)/CGFloat(image.width)
            let pose=CrocoDeform(pin:CrocoOffset(x:Float(pin.x),y:Float(pin.y)),
                weight:toTexture(CGPoint(x:0,y:-load)),lag:toTexture(lag),tailLag:toTexture(tail),look:toTexture(look),
                breath:Float(0.016*(1-cos(age*2.1))),amount:Float(strength),match:Float(match))
            var rgba=Data(count:width*width*4)
            rgba.withUnsafeMutableBytes { dst in weights.withUnsafeBytes { mat in
                func paint(_ headMap:UnsafePointer<UInt8>?) {
                    func warp(_ pickMap:UnsafePointer<UInt8>?,_ tris:UnsafePointer<UInt16>?,_ vertices:UnsafePointer<Int16>?,_ mapped:CGPoint) {
                        croco_warp(src,dst.bindMemory(to:UInt8.self).baseAddress!,Int32(image.width),mat.bindMemory(to:UInt8.self).baseAddress!,
                                   pose,headMap,pickMap,tris,vertices,CrocoOffset(x:Float(mapped.x),y:Float(mapped.y)))
                    }
                    if match>0,let picks,let target,let rig=surface.rig {
                        picks.withUnsafeBytes { p in rig.triangles.withUnsafeBytes { tr in target.track.vertices.withUnsafeBytes { v in
                            warp(p.bindMemory(to:UInt8.self).baseAddress,tr.bindMemory(to:UInt16.self).baseAddress,
                                 v.baseAddress!.advanced(by:target.track.offset(target.frame)).assumingMemoryBound(to:Int16.self),target.pin)
                        }}}
                    } else { warp(nil,nil,nil,.zero) }
                }
                if let head { head.withUnsafeBytes { paint($0.bindMemory(to:UInt8.self).baseAddress) } } else { paint(nil) }
            }}
            guard let provider=CGDataProvider(data:rgba as CFData),let space=image.colorSpace,
                  let warped=CGImage(width:width,height:width,bitsPerComponent:8,bitsPerPixel:32,bytesPerRow:width*4,
                        space:space,bitmapInfo:image.bitmapInfo,provider:provider,decode:nil,shouldInterpolate:true,intent:.defaultIntent) else { return }
            let aligned=rect.offsetBy(dx:(surface.pin.x-pin.x)*rect.width*side,dy:(pin.y-surface.pin.y)*rect.height)
            ctx.setAlpha(opacity)
            drawCroco(warped,in:aligned.insetBy(dx:-pad*rect.width,dy:-pad*rect.height),mirrored:mirrored)
        }
        // Both textures move toward the same projected skin before changing coverage.
        let blending=(picked>0 && picked<1) || (landingMix>0 && landingMix<1)
        if blending { ctx.beginTransparencyLayer(auxiliaryInfo:nil);ctx.setBlendMode(.plusLighter) }
        let target=fall?.pose
        layer(surface.image,surface.weights,surface.pin,head:nil,picks:surface.rig?.picks,target:target ?? held,
              match:target==nil ? pickup:change,opacity:(1-picked)*(1-landingMix))
        if let held {
            layer(held.image,held.weights,held.pin,head:held.head,picks:fall?.releasedPicks,target:target,
                  match:change,opacity:picked*(1-landingMix))
        }
        if let target,landingMix>0 {
            layer(target.image,target.weights,target.pin,head:target.head,picks:fall?.landingPicks,target:held,
                  match:1-change,opacity:landingMix)
        }
        if blending { ctx.endTransparencyLayer() }
    }
}

private struct FallDrawing {
    let pose:HeldDrawing?
    let releasedPicks,landingPicks:Data?
    let progress,time:Double
}

struct DeskDrop {
    static let clip="Desk_Recover"
    static let contactFrame=16
    let from,home:CGPoint
    let duration:Double
    let carry:BellyDrag
    private let releaseSpeed:CGPoint
    private let rise:CGFloat
    private let track:HeldTrack?
    private let releaseTrack:HeldTrack?
    private let picks:Data?

    init(carry:BellyDrag,from:CGPoint,home:CGPoint,scale:CGFloat) {
        self.carry=carry;self.from=from;self.home=home
        let dx=(home.x-from.x)/scale,dy=(home.y-from.y)/scale
        duration=min(0.98,max(0.34,sqrt((abs(dy)+35)/900)+min(0.24,abs(dx)/1500)))
        releaseSpeed=CGPoint(x:scale*max(-550,min(550,carry.velocity.x)),
                             y:scale*max(-350,min(550,carry.velocity.y)))
        rise=scale*(dy>0 ? min(55,12+0.16*dy) : min(22,7+abs(dx)*0.04))
        if let rig=carry.surface.rig {
            let folder=rig.art.folder.appendingPathComponent("grip")
            let support=["Held_Paw_L":"Release_Left","Held_Paw_R":"Release_Right","Held_Tail":"Release_Tail"]
            let take=carry.age<0.58 ? "Release_Quick":support[rig.entry.name] ?? "Release_Body"
            releaseTrack=HeldTrack(take,art:rig.art,folder:folder)
            track=HeldTrack(Self.clip,art:rig.art,folder:folder)
        } else { track=nil;releaseTrack=nil }
        picks=carry.releasePixels
    }
    func position(at time:Double)->CGPoint {
        let u=unit(time/duration),remaining=1-u
        let x=from.x+(home.x-from.x)*smooth(u)+releaseSpeed.x*duration*u*remaining*remaining
        // From below the perch, arc up and come down onto it. From above, accelerate into contact.
        let vertical=home.y>from.y ? smooth(u):u*u
        let y=from.y+(home.y-from.y)*vertical+rise*4*u*remaining+releaseSpeed.y*duration*u*remaining*remaining
        return CGPoint(x:x,y:y)
    }
    func draw(in rect:CGRect,mirrored:Bool,at time:Double) {
        if time<=0 { carry.draw(in:rect,mirrored:mirrored);return }
        let p=unit(time/duration),reachStart=0.69
        let drawing:HeldTrack?,frame:Int
        if let releaseTrack,p<reachStart {
            drawing=releaseTrack;frame=Int((p/reachStart)*Double(releaseTrack.count))
        } else {
            drawing=track
            frame=releaseTrack==nil ? Int(p*Double(Self.contactFrame)) : 10+Int(unit((p-reachStart)/(1-reachStart))*Double(Self.contactFrame-10))
        }
        let pose=carry.surface.rig.flatMap { rig in drawing.flatMap { HeldDrawing(rig:rig,track:$0,frame:frame) } }
        let sample=FallDrawing(pose:pose,releasedPicks:picks,landingPicks:p<0.23 ? drawing?.picks?.frame(frame):nil,progress:p,time:max(0,time))
        carry.render(in:rect,mirrored:mirrored,fall:sample)
    }
}

let pinchCursor: NSCursor = {
    let size=CGSize(width:32,height:32)
    let image=NSImage(size:size,flipped:false) { _ in
        let hand=NSBezierPath()
        hand.move(to:CGPoint(x:6,y:24))
        hand.curve(to:CGPoint(x:14,y:29),controlPoint1:CGPoint(x:3,y:28),controlPoint2:CGPoint(x:10,y:31))
        hand.line(to:CGPoint(x:24,y:24))
        hand.curve(to:CGPoint(x:28,y:15),controlPoint1:CGPoint(x:27,y:23),controlPoint2:CGPoint(x:29,y:20))
        hand.line(to:CGPoint(x:25,y:8));hand.line(to:CGPoint(x:18,y:5))
        hand.line(to:CGPoint(x:8,y:13))
        hand.curve(to:CGPoint(x:6,y:22),controlPoint1:CGPoint(x:4,y:17),controlPoint2:CGPoint(x:3,y:22))
        hand.curve(to:CGPoint(x:15,y:16),controlPoint1:CGPoint(x:9,y:24),controlPoint2:CGPoint(x:10,y:16))
        hand.line(to:CGPoint(x:18,y:20));hand.line(to:CGPoint(x:12,y:24))
        hand.close();NSColor.white.setFill();hand.fill();color(0x26372e).setStroke()
        hand.lineWidth=1.6;hand.lineJoinStyle = .round;hand.stroke()
        return true
    }
    return NSCursor(image:image,hotSpot:CGPoint(x:6,y:9))
}()
