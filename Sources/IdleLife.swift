import AppKit

/// The routine families calm life draws from: small quiet fidgets, and the livelier bigger moments.
enum CalmGroup {
    static let fidget:Set<String>=["Quiet","Grooming"]
    static let moment:Set<String>=["Exercise","Explore","Berry play"]
    /// An activity retires the routine it replaces once its clips are baked: reading sessions take
    /// over from the 7 s "Fall asleep reading" fidget.
    static let replacedBy:[String:String]=["Life_ChinRest":"Calm_Read_Start"]
}

// The remaining takes survive restarts. Only a take that actually starts leaves the deck.
struct IdleRepertoire {
    let routines:[String:IdleRoutine]
    private let defaults:UserDefaults?
    private var remaining:Set<String>
    private var recent:[String]
    private let memoryKey="idleRepertoire"

    init(clips:[String:Clip],defaults:UserDefaults?=nil) {
        // Sign clips are alert acting driven by the sign ladder; baseline variants and activity
        // segments are calm life's own clips. None of them are idle picks.
        var routines=clips.compactMapValues(\.routine).filter { !["Sign","Baseline","Activity"].contains($0.value.family) }
            .filter { name,_ in CalmGroup.replacedBy[name].map { clips[$0]==nil } ?? true }
        if routines["Life_BellyPat"] == nil && clips["Seated_Belly_Pat"] != nil {
            routines["Seated_Belly_Pat"]=IdleRoutine(title:"Pat his belly",family:"Quiet",seated:true,sockets:nil,travel:nil)
        }
        if routines["Life_ScentCheck"] == nil && clips["Scent_Check"] != nil {
            routines["Scent_Check"]=IdleRoutine(title:"Sniff the air",family:"Explore",seated:false,sockets:nil,travel:nil)
        }
        self.routines=routines;self.defaults=defaults
        let memory=defaults?.dictionary(forKey:memoryKey)
        let replacements=["Seated_Belly_Pat":"Life_BellyPat","Scent_Check":"Life_ScentCheck"]
        func remembered(_ key:String)->[String] {
            (memory?[key] as? [String] ?? []).map { old in
                if let new=replacements[old],routines[new] != nil { return new }
                return old
            }
        }
        let previous=Set(remembered("catalog"))
        let newNames=Set(routines.keys).subtracting(previous)
        remaining=Set(remembered("remaining")).intersection(routines.keys).union(newNames)
        recent=remembered("recent").filter { routines[$0] != nil }
    }
    // Different activities can still look alike from across the desk.
    // Use their main pose to space them out within the existing shuffle.
    private func silhouette(_ name:String)->String {
        switch name {
        case "Life_PawWash","Life_SnoutWipe","Life_CheekScratch","Life_Yawn": return "paws by face"
        case "Life_ChinRest","Life_ToeCheck","Life_BellyPat","Seated_Belly_Pat": return "looking down"
        case "Life_Patrol","Life_Tiptoe","Life_TailChase": return "walking"
        case "Life_TippyToes","Life_Flamingo","Life_NoseBalance": return "balancing"
        case "Life_FloorDetective","Life_Backpedal","Life_DustOff": return "on the floor"
        case "Life_ArmCircles","Life_Hiccups": return "airborne"
        case "Life_SkyToss","Life_WallBall","Life_Dribble": return "throwing"
        default: return routines[name]?.seated==true ? "sitting":"standing"
        }
    }

    func next(busy:Bool,seated:Bool)->String? {
        next(busy:busy,seated:seated,families:Set(routines.values.map(\.family)))
    }

    /// The next take from these families: the shuffle deck, varied in family and pose. While you
    /// work he keeps to the calm ones 3 times in 4 (Grooming and Quiet, or among bigger moments
    /// Explore, the calmest of them).
    func next(busy:Bool,seated:Bool,families:Set<String>)->String? {
        let group=Set(routines.filter { families.contains($0.value.family) }.keys)
        let dealt=remaining.intersection(group)
        let available=dealt.isEmpty ? group:dealt
        guard !available.isEmpty else { return nil }
        let fresh=available.subtracting(recent)
        var choices=fresh.isEmpty ? available:fresh
        // He spends more time on quiet occupations during a turn, even after a calm one: this comes
        // before family variety, which then varies within the calm picks. Every take still gets a turn.
        if busy && Int.random(in:0..<4) != 0 {
            let calm=choices.filter { ["Grooming","Quiet"].contains(routines[$0]?.family ?? "") }
            let explore=choices.filter { routines[$0]?.family == "Explore" }
            if !calm.isEmpty { choices=calm } else if !explore.isEmpty { choices=explore }
        }
        if let last=recent.last {
            let family=routines[last]?.family
            let varied=choices.filter { routines[$0]?.family != family }
            if !varied.isEmpty { choices=varied }
        }
        let lastPoses=Set(recent.suffix(2).map(silhouette))
        let contrasting=choices.filter { !lastPoses.contains(silhouette($0)) }
        if !contrasting.isEmpty { choices=contrasting }
        if Bool.random() {
            let nearby=choices.filter { routines[$0]?.seated==seated }
            if !nearby.isEmpty { choices=nearby }
        }
        return choices.randomElement()
    }
    mutating func started(_ name:String) {
        guard routines[name] != nil else { return }
        if remaining.isEmpty { remaining=Set(routines.keys) }
        remaining.remove(name)
        recent=Array((recent+[name]).suffix(6))
        defaults?.set(["catalog":Array(routines.keys),"remaining":Array(remaining),"recent":recent],forKey:memoryKey)
    }
}

struct IdleBerry {
    let center:CGPoint
    let radius,spin:CGFloat
    var squashX:CGFloat=1
    var squashY:CGFloat=1
    var impact:CGFloat=0

    static func sample(clip:String,info:Clip,frame sample:Int,picture:CGRect,perch:CGRect,mirrored:Bool)->IdleBerry? {
        guard let routine=info.routine,let sockets=routine.sockets,sockets.count==info.frames,sockets.indices.contains(sample) else { return nil }
        let beat=routine.beat(at:sample)
        let last=routine.beat(at:info.frames-1)+1
        let scale=picture.width/194,r=6.2*scale,sign:CGFloat=mirrored ? -1:1
        func socket(_ cue:Int?=nil,nose:Bool=false)->CGPoint {
            let uv=sockets[cue.map(routine.sample(at:)) ?? sample],k=nose ? 2:0
            return CGPoint(x:picture.minX+(mirrored ? 1-uv[k]:uv[k])*picture.width+(nose ? 0:sign*1.3*scale),
                           y:picture.minY+uv[k+1]*picture.height+(nose ? r*1.03:r*0.64))
        }
        func arc(_ a:CGPoint,_ b:CGPoint,_ u:CGFloat,_ arch:CGFloat)->CGPoint {
            CGPoint(x:a.x+(b.x-a.x)*u,y:a.y+(b.y-a.y)*u+4*arch*u*(1-u))
        }
        let show=smooth((beat-4)/8)*(1-smooth((beat-last+13)/9))
        guard show>0 else { return nil }
        var berry=IdleBerry(center:socket(),radius:r*show,spin:0)
        switch clip {
        case "Life_WallBall":
            for (release,catchFrame) in [(32,69),(96,133)] where CGFloat(release)<=beat && beat<=CGFloat(catchFrame) {
                let start=socket(release),end=socket(catchFrame)
                let wall=mirrored ? perch.minX+r+1:perch.maxX-r-1
                let out=abs(wall-start.x),back=abs(wall-end.x),frames=CGFloat(catchFrame-release)
                let turn=max(1,min(frames-1,(frames*out/max(1,out+back)).rounded()))/frames
                let u=(beat-CGFloat(release))/CGFloat(catchFrame-release)
                let p=arc(start,end,u,23*scale)
                let x=u<turn ? start.x+(wall-start.x)*u/max(0.001,turn) : wall+(end.x-wall)*(u-turn)/max(0.001,1-turn)
                let hit=max(0,1-abs(u-turn)*CGFloat(catchFrame-release)/3)
                berry=IdleBerry(center:CGPoint(x:x+sign*0.28*r*hit,y:p.y),radius:r,spin:sign*7*(u<turn ? u:2*turn-u)*(1-hit),
                                squashX:1-0.28*hit,squashY:1+0.13*hit,impact:hit)
            }
        case "Life_SkyToss":
            let start=40,end=101
            if CGFloat(start)<=beat && beat<=CGFloat(end) {
                let a=socket(start),b=socket(end),u=(beat-CGFloat(start))/CGFloat(end-start)
                let height=min(88*scale,perch.maxY-max(a.y,b.y)-2*r)
                berry=IdleBerry(center:arc(a,b,u,height),radius:r,spin:sign*9*u)
            }
        case "Life_Dribble":
            for start in [22,58,94] where CGFloat(start)<=beat && beat<=CGFloat(start+29) {
                let a=socket(start),b=socket(start+29),u=(beat-CGFloat(start))/29
                let floor=picture.minY+picture.height*0.085+r
                let hit=1-abs(2*u-1),fall=u<=0.5
                let y=fall ? a.y+(floor-a.y)*pow(2*u,2):b.y+(floor-b.y)*pow(2-2*u,2)
                let tap=max(0,(hit-0.79)/0.21)
                berry=IdleBerry(center:CGPoint(x:a.x+(b.x-a.x)*u+sign*14*scale*hit,y:y),
                                radius:r,spin:sign*4*u,squashX:1+0.19*tap,squashY:1-0.25*tap)
            }
        case "Life_NoseBalance":
            if (17..<49).contains(beat) {
                let u=(beat-17)/32
                berry=IdleBerry(center:arc(socket(17),socket(49,nose:true),u,24*scale),radius:r,spin:u*4)
            } else if (49...106).contains(beat) {
                berry=IdleBerry(center:socket(nose:true),radius:r,spin:0.14*sin(beat*0.13))
            } else if beat>106 && beat<=125 {
                let u=(beat-106)/19
                berry=IdleBerry(center:arc(socket(106,nose:true),socket(125),u,29*scale),radius:r,spin:u*3)
            }
        default: return nil
        }
        return berry
    }

    func drawHeldOrFlying(using props:PropArt, sprite:CGImage?, routine:IdleRoutine?, frame:Int,
                          in picture:CGRect, mirrored:Bool) {
        draw(using:props)
        guard let sprite, let rims=routine?.berryRim, rims.indices.contains(frame),
              !rims[frame].isEmpty, let ctx=NSGraphicsContext.current?.cgContext else { return }
        ctx.saveGState();defer { ctx.restoreGState() }
        let halfWidth=radius*1.31*squashX,halfHeight=radius*1.31*squashY
        ctx.clip(to:CGRect(x:center.x-halfWidth,y:center.y-halfHeight,width:2*halfWidth,height:2*halfHeight))
        let pads=CGMutablePath()
        for polygon in rims[frame] where polygon.count>=6 && polygon.count.isMultiple(of:2) {
            for i in stride(from:0,to:polygon.count,by:2) {
                let x=mirrored ? 1-polygon[i]:polygon[i]
                let p=CGPoint(x:picture.minX+x*picture.width,y:picture.minY+polygon[i+1]*picture.height)
                if i==0 { pads.move(to:p) } else { pads.addLine(to:p) }
            }
            pads.closeSubpath()
        }
        ctx.addPath(pads);ctx.clip()
        drawCroco(sprite,in:picture,mirrored:mirrored)
    }

    func draw(using props: PropArt) {
        guard let ctx=NSGraphicsContext.current?.cgContext else { return }
        ctx.saveGState();defer {ctx.restoreGState()}
        ctx.translateBy(x:center.x,y:center.y);ctx.scaleBy(x:squashX,y:squashY)
        props.drawBerry(center:.zero,radius:radius,spin:spin)
        if impact>0.16 {
            let lines=NSBezierPath()
            for side:CGFloat in [-1,1] {
                lines.move(to:CGPoint(x:0,y:side*1.48*radius))
                lines.line(to:CGPoint(x:0,y:side*(1.5+0.72*impact)*radius))
            }
            color(0xa78853,impact).setStroke();lines.lineWidth=radius*0.21;lines.lineCapStyle = .round;lines.stroke()
        }
    }
}
