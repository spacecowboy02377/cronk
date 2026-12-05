import AppKit

let designSize = NSSize(width: 244, height: 224)
let petPicture = NSRect(x: 25, y: -4, width: 194, height: 194)

func unit(_ n: CGFloat) -> CGFloat { min(1,max(0,n)) }
func smooth(_ t: CGFloat) -> CGFloat { let u = unit(t); return u*u*(3-2*u) }

/// How a pat squishes him, `t` seconds after it: (width, height) scale about his feet. Squashed at
/// once (14 % shorter, a little wider) so the pat visibly lands, a small stretch back, still again
/// by half a second. (1, 1) before the pat and after.
func squish(age t: CGFloat) -> CGSize {
    guard t >= 0, t < 0.5 else { return CGSize(width: 1, height: 1) }
    let s = 0.14 * exp(-t / 0.13) * cos(2 * .pi * t / 0.32) * (1 - smooth((t - 0.4) / 0.1))
    return CGSize(width: 1 + 0.55 * s, height: 1 - s)
}
func lip(_ clip: Clip, frame: Int, rect: CGRect, mirrored: Bool) -> CGPoint {
    let keys = clip.mouth!
    let p = keys[min(keys.count-1,max(frame,0))]
    return CGPoint(x: rect.minX + (mirrored ? 1-p[0] : p[0])*rect.width, y: rect.minY+p[1]*rect.height)
}
/// A berry you give him: its arc is solved so it reaches his lips on the bite frame of his catch.
struct BerryShot {
    let origin, target: CGPoint
    let clip: String
    let mirrored: Bool
    let scale, biteTime: CGFloat
    /// The shortest toss, in points at 100 %: a cursor closer than this to his lips is pushed out.
    static let minimumToss: CGFloat = 120
    /// The lob: how far the arc rises above the straight line (mid-flight, lob · scale · T² / 4).
    static let lob: CGFloat = 260
    /// The forward cone a berry starts in, in degrees from his lips (0 is straight in front, up is
    /// positive): from a little below his lips, never from under his feet, to well above his head.
    static let lowestAngle: CGFloat = -20, highestAngle: CGFloat = 60
    /// Where a berry from `cursor` starts: in front of his face, inside the forward cone, and never
    /// closer to his lips than the minimum toss. A cursor already there is where it starts; a cursor
    /// on his cheek or his belly still gives a full toss that reads as a toss.
    static func start(cursor:CGPoint,target:CGPoint,scale:CGFloat,facingLeft:Bool)->CGPoint {
        let ahead=abs(cursor.x-target.x), dy=cursor.y-target.y, d=hypot(ahead,dy)
        let angle=d<1 ? 0 : min(highestAngle * .pi/180,max(lowestAngle * .pi/180,atan2(dy,ahead)))
        let reach=max(d,minimumToss*scale)
        return CGPoint(x:target.x+(facingLeft ? -1:1)*reach*cos(angle),y:target.y+reach*sin(angle))
    }
    /// Exactly `target` at `biteTime`.
    func point(at time: Double) -> CGPoint {
        let t=time/biteTime
        return CGPoint(x:origin.x+(target.x-origin.x)*t,
                       y:origin.y+(target.y-origin.y)*t+BerryShot.lob*scale*time*(biteTime-time))
    }
}

struct Crossing {
    let from, home: CGPoint
    let edge: CGFloat
    let scale: CGFloat
    let entering: Bool
    let sign: CGFloat
    var runTime: Double {
        let distance = abs(edge-home.x)
        return min(1.65,max(0.60,distance/(920*scale)))
    }
    var length: Double { entering ? runTime+74.0/60 : max(0.85,0.24+runTime*0.72) }
    func sample(_ seconds: Double) -> (CGPoint, String, Int) {
        let t = max(0,seconds), run = runTime
        if !entering {
            let u = unit((t-0.17)/(length-0.17))
            let slide = u*u*(1.45-0.45*u)
            return (CGPoint(x: from.x+(edge-from.x)*slide,y: from.y+sin(.pi*u)*4*scale),
                    "Swipe_Away",min(50,Int(t*60)))
        }
        let overshoot = -sign*min(57*scale, abs(edge-home.x)*0.25)
        if t < run {
            let u = t/run
            // Constant stride through the home mark, then brake in the next take.
            return (CGPoint(x: edge+(home.x-edge)*u,y: home.y),
                    "Alert_Dash",Int(t*60)%40)
        }
        let brake = t-run
        let shift: CGFloat
        if brake < 0.30 {
            let u = unit(brake/0.30); shift = overshoot*(1-pow(1-u,2))
        } else {
            let u = unit((brake-0.30)/0.48); shift = overshoot*(1-smooth(u))
        }
        return (CGPoint(x: home.x+shift,y: home.y),"Alert_Skid",min(73,Int(brake*60)))
    }
}

func star(_ center: CGPoint, _ r: CGFloat, _ ink: NSColor) {
    guard r > 0 else { return }
    let shape = NSBezierPath()
    for i in 0..<8 {
        let a = CGFloat(i) * .pi/4, length = i.isMultiple(of: 2) ? r : r*0.26
        let p = CGPoint(x: center.x+cos(a)*length,y: center.y+sin(a)*length)
        if i == 0 { shape.move(to:p) } else { shape.line(to:p) }
    }
    shape.close(); ink.setFill(); shape.fill()
}

/// The anime anger vein: four curved strokes round `p`, `r` across.
func angerVein(_ p: CGPoint, _ r: CGFloat, _ alpha: CGFloat) {
    guard r > 0 else { return }
    for i in 0..<4 {
        let a=CGFloat(i)*CGFloat.pi/2
        func turn(_ x:CGFloat,_ y:CGFloat)->CGPoint {
            CGPoint(x:p.x+r*(x*cos(a)-y*sin(a)),y:p.y+r*(x*sin(a)+y*cos(a)))
        }
        let vein=NSBezierPath();vein.move(to:turn(0.95,0.22))
        vein.curve(to:turn(0.22,0.95),controlPoint1:turn(0.50,0.22),controlPoint2:turn(0.22,0.46))
        color(0xe76165,alpha).setStroke();vein.lineWidth=r*0.26;vein.lineCapStyle = .round;vein.stroke()
    }
}

/// A three-lobed puff of cloud around `p`: each lobe is (dx, dy, size) in units of `radius`, drawn as
/// one outline with a pale fill over it. The march's steam and its dust share it.
private typealias Lobes=[(dx:CGFloat,dy:CGFloat,size:CGFloat)]
private let steamLobes:Lobes=[(-0.6,0,0.8),(0,0.35,1),(0.6,0,0.8)]
private let dustLobes:Lobes=[(-0.55,0,0.75),(0,0.3,1),(0.55,0,0.75)]
private func puff(at p:CGPoint,radius r:CGFloat,rim:Int,rimWidth:CGFloat,fill:Int,lobes:Lobes) {
    let cloud=NSBezierPath()
    for lobe in lobes {
        let c=CGPoint(x:p.x+lobe.dx*r,y:p.y+lobe.dy*r),rr=r*lobe.size
        cloud.appendOval(in:CGRect(x:c.x-rr,y:c.y-rr,width:2*rr,height:2*rr))
    }
    color(rim).setStroke();cloud.lineWidth=max(1.2,r*rimWidth);cloud.stroke()
    color(fill).setFill();cloud.fill()
}

/// The indices of the Life_SignMarch accent row (19 values per frame). tools/polish.py writes it in
/// this order (MARCH_ROW there): keep the two in step. Pairs are (x, y) in the plate's uv.
enum MarchRow {
    static let nose=0, crown=2, centre=4        // pairs: his nose, the top of his head, its middle
    static let vein=6, huff=7                   // how strong the vein is, how far through a huff of steam (-1: none)
    static let soleR=8, soleL=10                // pairs: his soles
    static let stompAge=12, stompFoot=13        // how far through the stomp's dust (-1: none), which foot (1 R, -1 L)
    static let noteLeft=14, noteRight=16        // pairs: the note's bottom corners
    static let slamAge=18                       // how far through the slam's dust (-1: none)
    static let count=19
}

/// Life_SignMarch's anger, following him as he marches: the vein throbbing on the upper back of his
/// head (his forehead when he faces you) and a huff of steam from his nostrils on each stomp (the
/// stomp's dust is drawn behind him, IdleStage.behind). The bake's row per frame: nose, crown and head centre (uv), how
/// strong the vein is, how far through a huff he is (-1: none), his soles (R, L; uv), how far
/// through a stomp's dust he is (-1: none), which foot stomped (1 R, -1 L), the note's bottom
/// corners (uv) and how far through its slam's dust he is (-1: none). Sizes follow his head, so
/// the marks scale with the pet.
func marchMarks(_ row: [CGFloat], frame: Int, width w: CGFloat, at: (CGFloat, CGFloat) -> CGPoint) {
    let nose=at(row[MarchRow.nose],row[MarchRow.nose+1]), crown=at(row[MarchRow.crown],row[MarchRow.crown+1]),
        centre=at(row[MarchRow.centre],row[MarchRow.centre+1])
    let head=max(hypot(crown.x-centre.x,crown.y-centre.y),0.0001)
    let length=max(hypot(nose.x-centre.x,nose.y-centre.y),0.0001)
    let snout=CGPoint(x:(nose.x-centre.x)/length,y:(nose.y-centre.y)/length)
    let strength=row[MarchRow.vein]
    if strength > 0 {
        // Below his crown, where the sign never is: back from his snout only sideways.
        let pulse=1+0.13*sin(CGFloat(frame)*0.27)
        angerVein(CGPoint(x:centre.x+0.55*(crown.x-centre.x)-0.4*head*snout.x,y:centre.y+0.55*(crown.y-centre.y)),
                  0.32*head*strength*pulse,strength)
    }
    let t=row[MarchRow.huff]
    guard t >= 0, let ctx=NSGraphicsContext.current?.cgContext else { return }
    // Two puffs blown out of his nostrils: in profile one straight along his snout and one forward
    // and up; facing you they blow out sideways past his cheeks, below his eyes. They swell, rise
    // and fade.
    ctx.saveGState();ctx.setAlpha(0.95*(1-t)*smooth(t*5));ctx.beginTransparencyLayer(auxiliaryInfo:nil)
    defer { ctx.endTransparencyLayer();ctx.restoreGState() }
    let profile=smooth((abs(snout.x)-0.3)/0.5)
    for (side, size) in [(CGFloat(-1),CGFloat(0.85)),(1,1)] {
        let dx=profile*snout.x+(1-profile)*side, dy=profile*(0.25+0.25*side)-(1-profile)*0.15
        let n=max(hypot(dx,dy),0.0001)
        let reach=(0.15+0.35*(1-profile)+0.9*sqrt(t))*head
        let p=CGPoint(x:nose.x+dx/n*reach,y:nose.y+dy/n*reach+(0.1+0.25*profile)*t*head)
        let r=(0.10+0.22*t)*head*size
        // The rim first, the fill over it: only the outline shows, so it reads on a pale desk.
        puff(at:p,radius:r,rim:0x8d9ea3,rimWidth:0.28,fill:0xfbfaf6,lobes:steamLobes)
    }
}

/// A stomp's kick of dust at `foot` (his sole), drawn behind him: two little clouds rolling out
/// either side along the desk and three short impact lines flicking out, gone by the next stomp.
func stompDust(at foot: CGPoint, age t: CGFloat, head: CGFloat) {
    guard let ctx=NSGraphicsContext.current?.cgContext else { return }
    ctx.saveGState();ctx.setAlpha((1-t)*smooth(t*6));ctx.beginTransparencyLayer(auxiliaryInfo:nil)
    defer { ctx.endTransparencyLayer();ctx.restoreGState() }
    for side in [CGFloat(-1),1] {
        let p=CGPoint(x:foot.x+side*(0.45+0.7*t)*head,y:foot.y+(0.05+0.15*t)*head)
        let r=(0.11+0.15*t)*head
        puff(at:p,radius:r,rim:0xa38a63,rimWidth:0.26,fill:0xeee4cb,lobes:dustLobes)
    }
    guard t < 0.5 else { return }
    let reach:CGFloat=(0.5+0.8*t)*head, length:CGFloat=0.3*head*(1-2*t), base:CGFloat=foot.y+0.25*head
    let angles:[CGFloat]=[0.35,CGFloat.pi/2,CGFloat.pi-0.35]
    for angle in angles {
        let dx:CGFloat=cos(angle), dy:CGFloat=0.6*sin(angle)
        let line=NSBezierPath()
        line.move(to:CGPoint(x:foot.x+dx*reach,y:base+dy*reach))
        line.line(to:CGPoint(x:foot.x+dx*(reach+length),y:base+dy*(reach+length)))
        color(0x8f7653).setStroke();line.lineWidth=max(1.2,0.07*head);line.lineCapStyle = .round;line.stroke()
    }
}

/// The note slammed down on the desk, drawn behind it: dust bursting out from under both bottom
/// corners along the desk, bigger than a stomp's, and impact lines flicking out from each corner.
func slamBurst(_ a: CGPoint, _ b: CGPoint, age t: CGFloat, head: CGFloat) {
    guard let ctx=NSGraphicsContext.current?.cgContext else { return }
    ctx.saveGState();ctx.setAlpha((1-t)*smooth(t*8));ctx.beginTransparencyLayer(auxiliaryInfo:nil)
    defer { ctx.endTransparencyLayer();ctx.restoreGState() }
    for (corner, other) in [(a,b),(b,a)] {
        let out:CGFloat=corner.x < other.x ? -1:1
        for k in 0..<3 {
            let reach:CGFloat=(0.05+0.35*CGFloat(k)+(0.5+0.25*CGFloat(k))*t)*head
            let p=CGPoint(x:corner.x+out*reach,y:corner.y+(0.04+0.22*t)*head*(1-0.25*CGFloat(k)))
            let r:CGFloat=(0.16+0.18*t)*head*(1-0.22*CGFloat(k))
            puff(at:p,radius:r,rim:0xa38a63,rimWidth:0.26,fill:0xeee4cb,lobes:dustLobes)
        }
        guard t < 0.5 else { continue }
        let length:CGFloat=0.45*head*(1-2*t)
        let angles:[CGFloat]=[0.25,0.75]
        for angle in angles {
            let dx:CGFloat=out*cos(angle), dy:CGFloat=sin(angle), start:CGFloat=(0.3+0.9*t)*head
            let line=NSBezierPath()
            line.move(to:CGPoint(x:corner.x+dx*start,y:corner.y+0.1*head+dy*start))
            line.line(to:CGPoint(x:corner.x+dx*(start+length),y:corner.y+0.1*head+dy*(start+length)))
            color(0x8f7653).setStroke();line.lineWidth=max(1.4,0.08*head);line.lineCapStyle = .round;line.stroke()
        }
    }
}

/// The note at his feet vanishing (PutAwayGround), `age` 0...1 from his flick: it shrinks into its
/// middle in the first frames, under the poof's flash, and the baked dust poof (art/fx) billows up
/// where it lay and erodes away. Without the flipbook the note still shrinks away.
/// `board` is its row (corners, 0...1, y up) in `rect`; `drawNote` draws it as it waits.
func poofNote(board row: [CGFloat], in rect: CGRect, mirrored: Bool, age t: CGFloat, poof: Flipbook?, drawNote: () -> Void) {
    guard row.count>=8, let ctx=NSGraphicsContext.current?.cgContext else { return }
    let xs=stride(from:0,to:8,by:2).map { row[$0] }, ys=stride(from:1,to:8,by:2).map { row[$0] }
    let cx=(xs.min()!+xs.max()!)/2, cy=(ys.min()!+ys.max()!)/2
    let centre=CGPoint(x:rect.minX+(mirrored ? 1-cx : cx)*rect.width,y:rect.minY+cy*rect.height)
    let shrink=1-smooth(t/0.1)
    if shrink > 0 {
        ctx.saveGState()
        ctx.translateBy(x:centre.x,y:centre.y);ctx.scaleBy(x:shrink,y:shrink);ctx.translateBy(x:-centre.x,y:-centre.y)
        drawNote()
        ctx.restoreGState()
    }
    poof?.draw(age:t,at:centre,scale:rect.width/194,mirrored:mirrored)
}

func groundShadow(_ standing:CGRect, in picture:CGRect, clip:String, frame sample:Int,routine:IdleRoutine?=nil)->CGRect {
    let frame=routine?.beat(at:sample) ?? CGFloat(sample)
    let weight: CGFloat
    switch clip {
    case "Sleep_Down": weight=smooth((CGFloat(frame)-24)/48)
    case "Sleep_Back": weight=1
    case "Sleep_Up": weight=1-smooth((CGFloat(frame)-10)/36)
    case "Life_Backpedal": weight=smooth((CGFloat(frame)-94)/27)*(1-smooth((CGFloat(frame)-178)/24))
    case "Life_FloorDetective": weight=0.76*smooth((CGFloat(frame)-88)/13)*(1-smooth((CGFloat(frame)-145)/25))
    case "Life_Hiccups":
        let hop=smooth((CGFloat(frame)-139)/10)*(1-smooth((CGFloat(frame)-149)/13))
        return standing.insetBy(dx:standing.width*0.12*hop,dy:standing.height*0.11*hop)
    default: return standing
    }
    let restingWidth=picture.width*0.82
    let restingHeight=picture.height*0.035
    return standing.insetBy(dx:(standing.width-restingWidth)*weight/2,
                            dy:(standing.height-restingHeight)*weight/2)
}

// All accents use the same frame index as the rig, including in the exported film.
func drawAccents(_ clip: String, _ sample: Int, in rect: CGRect, mirrored: Bool, info: Clip) {
    let frame=Int((info.routine?.beat(at:sample) ?? CGFloat(sample)).rounded())
    let w=rect.width
    func at(_ x: CGFloat, _ y: CGFloat) -> CGPoint {
        CGPoint(x:rect.minX+(mirrored ? 1-x : x)*w,y:rect.minY+y*rect.height)
    }
    if let marks=info.routine?.accent, marks.indices.contains(sample), (marks[sample].count==2 || ((clip=="Life_Squats" || clip=="Life_ToeCheck") && marks[sample].count==8)) {
        let uv=marks[sample],side:CGFloat=mirrored ? 1:-1
        var p=at(uv[uv.count-2],uv[uv.count-1])
        if clip=="Life_ToeCheck", (97...124).contains(frame) {
            let t=CGFloat(frame-97)/27, shine=sin(.pi*t)
            p.x+=side*0.026*w;p.y+=0.018*w
            star(p,w*0.032*shine,color(0xffdb70,shine))
            star(p,w*0.019*shine,color(0xfff9d7,shine))
        }
        if clip=="Life_Squats", (112...152).contains(frame) {
            let t=CGFloat(frame-112)/40
            p.x+=side*(0.033+0.022*t)*w;p.y+=(0.036-0.094*t*t)*w
            let r=0.017*w*smooth(t*6)*(1-smooth((t-0.72)/0.28))
            let drop=NSBezierPath()
            drop.move(to:CGPoint(x:p.x-side*r*0.30,y:p.y+r*1.9))
            drop.curve(to:CGPoint(x:p.x,y:p.y-r),controlPoint1:CGPoint(x:p.x+side*r*0.35,y:p.y+r*0.88),
                       controlPoint2:CGPoint(x:p.x+side*r*1.75,y:p.y-r*0.86))
            drop.curve(to:CGPoint(x:p.x-side*r*0.30,y:p.y+r*1.9),controlPoint1:CGPoint(x:p.x-side*r*1.3,y:p.y-r),
                       controlPoint2:CGPoint(x:p.x-side*r*0.93,y:p.y+r))
            drop.close();color(0x9cd6e0).setFill();drop.fill()
        }
    }
    if let bite=info.bite, frame>=bite, frame<bite+21 {
        let t=CGFloat(frame-bite)/21, pop=sin(.pi*t), mouth=lip(info,frame:bite,rect:rect,mirrored:mirrored)
        for (i, angle) in [0.30, 1.03, 2.22].enumerated() {
            let d=(0.035+t*0.10)*w
            star(CGPoint(x:mouth.x+cos(angle)*d*(mirrored ? -1 : 1),y:mouth.y+sin(angle)*d),
                 (i==1 ? 0.037 : 0.021)*w*pop,color(i==1 ? 0xffcd50 : 0xfff0b9,1-t))
        }
    }
    // Draw marks in character space, with their own anticipation, hold and fade.
    if clip=="Sleep_Back" {
        for i in 0..<2 {
            let u=(CGFloat(frame)/180+CGFloat(i)*0.5).truncatingRemainder(dividingBy:1)
            let p=at(0.82+0.065*u,0.48+0.14*u)
            text("z",at:p,font:roundedFont(w*(0.045+u*0.034),.bold),ink:color(0x83a6a3,sin(.pi*u)*0.90))
        }
    }
    if ["Nudge_Tap","Nudge_Wave","Nudge_Fuss","Berry_Tantrum"].contains(clip) {
        let f=CGFloat(frame), end=CGFloat(info.frames)
        let alpha=smooth((f-5)/9)*(1-smooth((f-end+17)/14))
        if clip=="Nudge_Tap" {
            let p=at(0.70,0.70+alpha*0.04)
            text("?",at:p,font:roundedFont(w*0.115,.heavy),ink:color(0x976a3b,alpha))
        } else if clip=="Nudge_Wave" {
            for i in 0..<3 {
                let t=CGFloat(i)/2, line=NSBezierPath()
                line.move(to:at(0.28-0.035*t,0.68+0.07*t))
                line.line(to:at(0.27-0.035*t-0.04*alpha,0.68+0.12*t))
                color(0xf6b957,alpha).setStroke();line.lineWidth=w*0.016;line.lineCapStyle = .round;line.stroke()
            }
        } else {
            let pulse=1+0.13*sin(f*0.27)
            angerVein(at(0.31,0.72+0.014*sin(f*0.19)),w*0.036*alpha*pulse,alpha)
        }
    }
    if clip=="Life_SignMarch", let marks=info.routine?.accent, marks.indices.contains(sample), marks[sample].count==MarchRow.count {
        marchMarks(marks[sample],frame:frame,width:w,at:at)
    }
    if clip=="Reply_Hop" || clip=="New_Chat" {
        let peak = clip=="New_Chat" && frame>=42 ? 44 : 15
        let u=unit(CGFloat(frame-peak)/34), alpha=sin(.pi*u)
        for i in 0..<3 where alpha>0 {
            let k=CGFloat(i),p=at(0.22+k*0.27+(k-1)*0.05*u,0.68+0.13*sin(k*2)+0.18*u)
            star(p,w*(i==1 ? 0.030 : 0.023)*alpha,color(i==1 ? 0xf2a2a4 : 0xf5bd51,alpha))
        }
    }
    if clip=="Alert_Dash" || clip=="Swipe_Away" {
        let u=CGFloat(frame%20)/20
        for i in 0..<3 {
            let age=(u+CGFloat(i)/3).truncatingRemainder(dividingBy:1)
            let p=at(0.22-age*0.15,0.09+0.07*age)
            let r=(0.012+age*0.025)*w
            color(0xe5d5a2,(1-age)*0.70).setFill()
            NSBezierPath(ovalIn:CGRect(x:p.x-r,y:p.y-r/2,width:2*r,height:r)).fill()
        }
        if clip=="Alert_Dash" {
            let p=at(0.30-0.05*u,0.72+0.08*u)
            let r=w*0.017*(1-0.28*u)
            let drop=NSBezierPath(); drop.move(to:CGPoint(x:p.x,y:p.y+r*2))
            drop.curve(to:CGPoint(x:p.x,y:p.y-r),controlPoint1:CGPoint(x:p.x+r,y:p.y+r*0.3),controlPoint2:CGPoint(x:p.x+1.5*r,y:p.y-r))
            drop.curve(to:CGPoint(x:p.x,y:p.y+r*2),controlPoint1:CGPoint(x:p.x-r*1.6,y:p.y-r),controlPoint2:CGPoint(x:p.x-r,y:p.y))
            drop.close(); color(0x99def0,1-0.5*u).setFill(); drop.fill()
        }
    }
    if clip=="Alert_Skid", frame>5, frame<31 {
        let t=CGFloat(frame-5)/26
        for i in 0..<3 {
            let p=at(0.71+0.054*CGFloat(i)+t*0.045,0.76+0.054*CGFloat(2-i)+0.06*t)
            let path=NSBezierPath(); path.move(to:p);path.line(to:CGPoint(x:p.x+(mirrored ? -1 : 1)*w*0.037,y:p.y+w*0.054))
            color(0xffb94d,sin(.pi*t)).setStroke(); path.lineWidth=w*0.016;path.lineCapStyle = .round;path.stroke()
        }
    }
}
