import AppKit

// Everything on the perch uses the same canonical facing and 194-point sprite.
// The prop passes above/below Croco are shared by the desktop and the review film.
struct IdleStage {
    let name:String, sample:Int, routine:IdleRoutine
    var frame:Int { Int(routine.beat(at:sample).rounded()) }
    let context:CGContext
    private let side:CGFloat=194

    func socket(_ pair:Int,at index:Int?=nil)->CGPoint {
        let i=index.map(routine.sample(at:)) ?? sample
        guard let rows=routine.accent,rows.indices.contains(i),rows[i].count>=2*pair+2 else { return .zero }
        let relativeTravel=routine.offset(frame:i,width:side,mirrored:false)-routine.offset(frame:sample,width:side,mirrored:false)
        return CGPoint(x:side*rows[i][2*pair]+relativeTravel,y:side*rows[i][2*pair+1])
    }
    func time(_ lo:Int,_ hi:Int)->CGFloat { unit((routine.beat(at:sample)-CGFloat(lo))/CGFloat(hi-lo)) }
    func hold(_ a:Int,_ b:Int,_ c:Int,_ d:Int)->CGFloat { smooth(time(a,b))*(1-smooth(time(c,d))) }
    func behind(_ image:CGImage) {
        switch name {
        case "Life_ShadowBox":
            let alpha=hold(1,19,172,192)
            guard alpha>0 else { return }
            // The feet anchor the projection. Raising a paw changes the shadow on that same frame.
            context.saveGState()
            let floor:CGFloat=20
            let skew:CGFloat = 0.57
            context.concatenate(CGAffineTransform(a:0.91,b:0.014,c:skew,d:0.23,
                                                   tx:7-skew*floor,ty:floor*(1-0.23)-1))
            context.clip(to:CGRect(x:0,y:0,width:side,height:side),mask:image)
            color(0x41394e,0.42*alpha).setFill();context.fill(CGRect(x:0,y:0,width:side,height:side))
            context.restoreGState()
            punchTrails(far:true)
        case "Life_SignMarch":
            // A stomp's dust is on the desk behind him, peeking out round his feet, and so is the
            // burst from under the note he slams down (the row is DeskMotion's MarchRow, written by
            // tools/polish.py's MARCH_ROW: the soles, the dust's age and which foot, the note's
            // bottom corners, the slam's age). `socket` takes pairs, so a row index halves.
            guard let rows=routine.accent,rows.indices.contains(sample),rows[sample].count==MarchRow.count else { return }
            let row=rows[sample], head=side*hypot(row[MarchRow.crown]-row[MarchRow.centre],row[MarchRow.crown+1]-row[MarchRow.centre+1])
            if row[MarchRow.stompAge] >= 0, row[MarchRow.stompFoot] != 0 {
                stompDust(at:socket((row[MarchRow.stompFoot] > 0 ? MarchRow.soleR:MarchRow.soleL)/2),age:row[MarchRow.stompAge],head:head)
            }
            if row[MarchRow.slamAge] >= 0 {
                slamBurst(socket(MarchRow.noteLeft/2),socket(MarchRow.noteRight/2),age:row[MarchRow.slamAge],head:head)
            }
        default: break
        }
    }
    func front() {
        switch name {
        case "Life_PawWash": pawDrops()
        case "Life_Backpedal": bubblePop()
        case "Life_CheekScratch": scratchMarks()
        case "Life_Hiccups": hiccup()
        case "Life_BellyPat": bellyAnswer()
        default: break
        }
    }

    func stroke(_ path:NSBezierPath,_ rgb:Int,_ width:CGFloat,_ alpha:CGFloat=1) {
        color(rgb,alpha).setStroke();path.lineWidth=width;path.lineCapStyle = .round;path.lineJoinStyle = .round;path.stroke()
    }
    func oval(_ p:CGPoint,_ x:CGFloat,_ y:CGFloat,_ rgb:Int,_ opacity:CGFloat) {
        color(rgb,opacity).setFill()
        NSBezierPath(ovalIn:CGRect(x:p.x-x,y:p.y-y,width:2*x,height:2*y)).fill()
    }

    private func bellyAnswer() {
        for (impact,paw) in [(24,0),(35,1),(47,0),(58,1),(69,0),(78,1)] where (impact..<impact+10).contains(frame) {
            let u=time(impact,impact+10),pad=socket(paw,at:impact),arc=NSBezierPath()
            let angle:CGFloat=paw==0 ? 216:252
            arc.appendArc(withCenter:pad,radius:4+7*u,startAngle:angle,endAngle:angle+84)
            stroke(arc,0xb17a3e,1.35*(1-u),0.9*(1-u))
        }
        guard (125...148).contains(frame) else { return }
        let u=time(125,148),alpha=sin(.pi*u)
        // A single answering trill at the same patch the near paw just played.
        let pad=socket(0,at:69)
        for i in 0..<2 {
            let line=NSBezierPath(),x=pad.x-4-CGFloat(i)*3-4*u
            line.move(to:CGPoint(x:x,y:pad.y-2))
            line.quad(to:CGPoint(x:x-0.5,y:pad.y+5),via:CGPoint(x:x-2.6,y:pad.y+2))
            stroke(line,0x9a6b45,1.15,alpha*(i==0 ? 1:0.65))
        }
    }
    private func pawDrops() {
        if (191...209).contains(frame) {
            let u=time(191,209),start=socket(0,at:191)
            for i in 0..<2 {
                let v=CGFloat(i)
                oval(CGPoint(x:start.x-(13+9*v)*u,y:start.y+(14+8*v)*u-17*u*u),
                     (1.7-v*0.4)*(1-u),2.2*(1-u),0x8dd3d1,1-u)
            }
        }
    }

    private func bubblePop() {
        if (92...109).contains(frame) {
            let lip=socket(2,at:91),u=time(92,109),r:CGFloat=24
            let p=CGPoint(x:lip.x+r*0.89,y:lip.y+r*0.17)
            for i in 0..<7 {
                let a=CGFloat(i)*2 * .pi/7+0.16,dx=cos(a),dy=sin(a)
                let d=r+13*u,mark=NSBezierPath()
                mark.move(to:CGPoint(x:p.x+dx*d,y:p.y+dy*d-6*u*u))
                mark.line(to:CGPoint(x:p.x+dx*(d+5*(1-u)),y:p.y+dy*(d+5*(1-u))-6*u*u))
                stroke(mark,i.isMultiple(of:2) ? 0xe9a4bb:0xe98e88,2*(1-u),1-u)
            }
        }
    }


}

extension NSBezierPath {
    func quad(to end:CGPoint,via control:CGPoint) {
        let p=currentPoint
        curve(to:end,controlPoint1:CGPoint(x:(p.x+2*control.x)/3,y:(p.y+2*control.y)/3),
              controlPoint2:CGPoint(x:(end.x+2*control.x)/3,y:(end.y+2*control.y)/3))
    }
}

func drawIdleActor(_ sprite:CGImage,name:String,frame:Int,in rect:CGRect,mirrored:Bool,info:Clip,props:PropArt,
                   sign:SignOverlay?=nil) {
    guard let routine=info.routine,let ctx=NSGraphicsContext.current?.cgContext,
          (routine.accent?.first?.count ?? 0)>=6 || props.has(name) else {
        drawCroco(sprite,in:rect,mirrored:mirrored);return
    }
    ctx.saveGState();defer { ctx.restoreGState() }
    ctx.translateBy(x:mirrored ? rect.maxX:rect.minX,y:rect.minY)
    ctx.scaleBy(x:(mirrored ? -1:1)*rect.width/194,y:rect.height/194)
    let stage=IdleStage(name:name,sample:frame,routine:routine,context:ctx)
    stage.behind(sprite)
    drawCroco(sprite,in:CGRect(x:0,y:0,width:194,height:194),mirrored:false)
    if name=="Life_ShadowBox" { stage.punchTrails(far:false) }
    if let (image, placement) = props.frame(name,frame,bodyPixels:info.side) {
        ctx.interpolationQuality = .high
        ctx.draw(image,in:placement)
        if let sign,let rows=routine.board,rows.indices.contains(frame) {
            drawSignInk(sign,row:rows[frame],plate:image,placement:placement,mirrored:mirrored,in:ctx)
        }
    }
    stage.front()
}

/// Writes on the board in the actor's canonical 194-point space. The CTM already mirrors the
/// drawing when he faces the other way, so the corners are swapped to keep the text readable,
/// and the ink is cut by the board plate's alpha so paws in front of the board cover it.
func drawSignInk(_ sign:SignOverlay,row:[CGFloat],plate:CGImage,placement:CGRect,mirrored:Bool,in ctx:CGContext) {
    guard let quad=SignProjection.quad(row,scale:194),SignProjection.faceVisible(quad,reference:sign.reference) else { return }
    let face=SignProjection.readable(quad,mirrored:mirrored)
    ctx.saveGState(); defer { ctx.restoreGState() }
    ctx.beginTransparencyLayer(auxiliaryInfo:nil)
    MarkerBrush.draw(sign.plan,reveal:sign.reveal,through:SignProjection.homography(to:face),
                     faceWidth:SignProjection.inkWidth(quad),in:ctx)
    ctx.setBlendMode(.destinationIn)
    ctx.draw(plate,in:placement)
    ctx.endTransparencyLayer()
}

/// The board where set-down left it: the clip's last prop plate and its handwriting.
func drawRestingBoard(name:String,info:Clip,props:PropArt,in rect:CGRect,mirrored:Bool,sign:SignOverlay?) {
    let last=info.frames-1
    guard let ctx=NSGraphicsContext.current?.cgContext,let (image,placement)=props.frame(name,last,bodyPixels:info.side) else { return }
    ctx.saveGState();defer { ctx.restoreGState() }
    ctx.translateBy(x:mirrored ? rect.maxX:rect.minX,y:rect.minY)
    ctx.scaleBy(x:(mirrored ? -1:1)*rect.width/194,y:rect.height/194)
    ctx.interpolationQuality = .high
    ctx.draw(image,in:placement)
    if let sign,let rows=info.routine?.board,rows.indices.contains(last) {
        drawSignInk(sign,row:rows[last],plate:image,placement:placement,mirrored:mirrored,in:ctx)
    }
}
