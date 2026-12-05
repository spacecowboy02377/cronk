import CoreGraphics

/// The board's front face as four corners: top-left, top-right, bottom-right, bottom-left.
struct Quad:Equatable {
    let tl,tr,br,bl:CGPoint
}

/// Projects handwriting from face-unit space onto the board's corners as seen on screen.
enum SignProjection {
    /// Maps face units (0,0)=top-left ... (1,1)=bottom-right onto the quad, with perspective.
    static func homography(to q:Quad)->(CGPoint)->CGPoint {
        let dx1=q.tr.x-q.br.x, dx2=q.bl.x-q.br.x, dx3=q.tl.x-q.tr.x+q.br.x-q.bl.x
        let dy1=q.tr.y-q.br.y, dy2=q.bl.y-q.br.y, dy3=q.tl.y-q.tr.y+q.br.y-q.bl.y
        let det=dx1*dy2-dx2*dy1
        let g=abs(det)<1e-9 ? 0 : (dx3*dy2-dx2*dy3)/det
        let h=abs(det)<1e-9 ? 0 : (dx1*dy3-dx3*dy1)/det
        let a=q.tr.x-q.tl.x+g*q.tr.x, b=q.bl.x-q.tl.x+h*q.bl.x, c=q.tl.x
        let d=q.tr.y-q.tl.y+g*q.tr.y, e=q.bl.y-q.tl.y+h*q.bl.y, f=q.tl.y
        return { p in
            let w=g*p.x+h*p.y+1
            return CGPoint(x:(a*p.x+b*p.y+c)/w,y:(d*p.x+e*p.y+f)/w)
        }
    }

    /// Signed area in a y-up space: the front face (TL, TR, BR, BL) winds clockwise, so it is negative.
    static func area(_ q:Quad)->CGFloat {
        let p=[q.tl,q.tr,q.br,q.bl]
        return zip(p,p.dropFirst()+[p[0]]).reduce(0) { $0+($1.0.x*$1.1.y-$1.1.x*$1.0.y) }/2
    }

    /// True when the written side faces the viewer and is open enough to read
    /// (more than 8% of the board's area when it faces you).
    static func faceVisible(_ q:Quad, reference:CGFloat)->Bool {
        let a=area(q), full=abs(reference)
        return a<0 && -a>0.08*full
    }

    /// The board's width for the marker's strokes: its top edge, thinned with the board when it is
    /// tipped toward or away from you (a board lying flat shows its words squashed, and full-width
    /// strokes would pile into a dark band), never wider than the top edge.
    static func inkWidth(_ q:Quad)->CGFloat {
        min(hypot(q.tr.x-q.tl.x,q.tr.y-q.tl.y),(abs(area(q))*SignLayout.boardAspect).squareRoot())
    }

    /// In a mirrored drawing space the text must still read left to right: swap the sides.
    static func readable(_ q:Quad, mirrored:Bool)->Quad {
        mirrored ? Quad(tl:q.tr,tr:q.tl,br:q.bl,bl:q.br) : q
    }

    /// The largest front-facing area in a clip, used as the reference for `faceVisible`.
    static func reference(_ rows:[[CGFloat]], scale:CGFloat)->CGFloat {
        rows.compactMap { quad($0,scale:scale) }.map { abs(area($0)) }.max() ?? 0
    }

    /// A board row (8 floats, 0...1, y up) in a drawing space of the given size.
    static func quad(_ row:[CGFloat], scale:CGFloat)->Quad? {
        guard row.count>=8 else { return nil }
        let p={ (i:Int) in CGPoint(x:row[2*i]*scale,y:row[2*i+1]*scale) }
        return Quad(tl:p(0),tr:p(1),br:p(2),bl:p(3))
    }
}
