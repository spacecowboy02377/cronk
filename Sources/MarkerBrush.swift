import CoreGraphics

/// Draws Croco's handwriting as felt-tip marker: wobbling width, round ends,
/// a little ink pooling where the pen lands, revealed in stroke order.
enum MarkerBrush {
    static let ink=CGColor(srgbRed:0.122,green:0.145,blue:0.2,alpha:0.94)

    /// The strokes (or partial strokes) visible at `reveal[part]` in 0...1; parts absent from
    /// `reveal` are fully written.
    static func revealed(_ plan:SignInkPlan, reveal:[Int:Double])->[SignStroke] {
        var budget:[Int:CGFloat]=[:]
        for part in Set(plan.strokes.map(\.part)) {
            let total=plan.strokes.filter { $0.part==part }.reduce(CGFloat(0)) { $0+length($1.points) }
            budget[part]=total*CGFloat(min(1,max(0,reveal[part] ?? 1)))
        }
        var result:[SignStroke]=[]
        for stroke in plan.strokes {
            let left=budget[stroke.part] ?? 0
            guard left>0 else { continue }
            let full=length(stroke.points)
            if full<=left {
                result.append(stroke)
                budget[stroke.part]=left-full
            } else {
                result.append(SignStroke(points:prefix(stroke.points,length:left),width:stroke.width,part:stroke.part))
                budget[stroke.part]=0
            }
        }
        return result
    }

    /// `map` takes face units to drawing space; `faceWidth` converts stroke widths to points.
    static func draw(_ plan:SignInkPlan, reveal:[Int:Double], through map:(CGPoint)->CGPoint,
                     faceWidth:CGFloat, in ctx:CGContext) {
        ctx.saveGState(); defer { ctx.restoreGState() }
        ctx.setStrokeColor(ink); ctx.setFillColor(ink)
        ctx.setLineCap(.round); ctx.setLineJoin(.round)
        for (n,stroke) in revealed(plan,reveal:reveal).enumerated() {
            let points=stroke.points.map(map)
            guard let first=points.first else { continue }
            let width=max(0.6,stroke.width*faceWidth)
            // A felt tip lays a little more ink where it lands.
            let pool=width*1.25/2
            ctx.fillEllipse(in:CGRect(x:first.x-pool,y:first.y-pool,width:2*pool,height:2*pool))
            for (i,(a,b)) in zip(points,points.dropFirst()).enumerated() {
                ctx.setLineWidth(width*(1+0.12*sin(CGFloat(i)*0.9+CGFloat(n)*1.7)))
                ctx.move(to:a); ctx.addLine(to:b); ctx.strokePath()
            }
        }
    }

    static func length(_ points:[CGPoint])->CGFloat {
        zip(points,points.dropFirst()).reduce(0) { $0+hypot($1.1.x-$1.0.x,$1.1.y-$1.0.y) }
    }

    private static func prefix(_ points:[CGPoint], length budget:CGFloat)->[CGPoint] {
        var out=[points[0]], left=budget
        for (a,b) in zip(points,points.dropFirst()) {
            let d=hypot(b.x-a.x,b.y-a.y)
            if d>=left {
                let t=d>0 ? left/d : 0
                out.append(CGPoint(x:a.x+(b.x-a.x)*t,y:a.y+(b.y-a.y)*t))
                return out
            }
            out.append(b); left-=d
        }
        return out
    }
}

/// What the board shows on the current frame: the laid-out handwriting, how much of each
/// part is written, and the clip's front-facing board area (for edge-on and back-face hiding).
struct SignOverlay {
    let plan:SignInkPlan
    let reveal:[Int:Double]
    let reference:CGFloat

    /// Progress of each part with an ink window at this frame; parts without one are fully written.
    static func reveal(ink:[[Int]]?, frame:Int)->[Int:Double] {
        var result:[Int:Double]=[:]
        for window in ink ?? [] where window.count==3 {
            let (start,end,part)=(window[0],window[1],window[2])
            result[part]=end>start ? min(1,max(0,Double(frame-start)/Double(end-start))) : (frame>=end ? 1 : 0)
        }
        return result
    }
}
