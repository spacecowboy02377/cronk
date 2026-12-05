import Foundation
import CoreGraphics

/// What Croco writes on his board: a main line in his voice and an optional small line.
struct SignMessage:Equatable {
    let main:String
    let sub:String?
    let seed:UInt64
    /// What the small line says when `sub` has a letter his handwriting can't draw (a Cyrillic or
    /// Japanese project name): the session's source, "Claude" or "Codex". Without one, the line is dropped.
    let subFallback:String?
    init(main:String,sub:String?,seed:UInt64,subFallback:String?=nil) {
        self.main=main;self.sub=sub;self.seed=seed;self.subFallback=subFallback
    }
}

/// One pen stroke in face-unit space: x 0...1 across the board, y 0...1 down from its top edge.
/// `width` is in the same x units. `part` 0 is the main line, 1 the small line, 2 the flourish.
struct SignStroke {
    let points:[CGPoint]
    let width:CGFloat
    let part:Int
}

struct SignInkPlan {
    let strokes:[SignStroke]
    /// Cap height per part, as a fraction of the face height.
    let caps:[Int:CGFloat]
    func capHeight(part:Int)->CGFloat { caps[part] ?? 0 }
}

/// Lays out Croco's handwriting so it fits the board face, with a little wobble per letter.
enum SignLayout {
    /// Private-use character for the doodled berry; write "{berry}" in a message.
    static let berry:Character="\u{E000}"
    static let maxWidth:CGFloat=0.84
    static let maxMainCap:CGFloat=0.40      // main line cap height, fraction of face height
    static let subScale:CGFloat=0.56
    /// The small line is never set smaller than this fraction of the main line: a wide name is
    /// middle-truncated instead (an 18-character "WWW..." once shrank to ~3.8 pt).
    static let subFloor:CGFloat=0.5
    static let subLimit=18
    static let penWidth:CGFloat=0.085       // stroke width per em
    /// The cardboard's physical width over height (sign_acting BOARD_W / BOARD_H).
    static let boardAspect:CGFloat=0.80/0.40

    static func layout(_ m:SignMessage, font:SignFont, aspect:CGFloat)->SignInkPlan {
        var random=SplitMix64(seed:m.seed)
        let main=prepare(m.main)
        let cap=font.capHeight
        // Em size in face-x units: fit the width, and keep the main line short enough to sit with the sub line.
        var mainEm=min(maxWidth/max(advance(main,font),0.01),maxMainCap/(cap*aspect))
        let sub=subLine(m,font:font,mainEm:mainEm)
        var subEm=sub.map { min(mainEm*subScale,maxWidth/max(advance($0,font),0.01)) } ?? 0
        let gap:CGFloat=0.10
        let block={ cap*mainEm*aspect+(sub == nil ? 0 : gap+cap*subEm*aspect) }
        if block()>0.86 {
            let shrink=0.86/block();mainEm*=shrink;subEm*=shrink
        }
        let top=(1-block())/2
        let mainBase=top+cap*mainEm*aspect
        var strokes=line(main,font:font,em:mainEm,aspect:aspect,baseline:mainBase,part:0,random:&random)
        if let sub {
            strokes+=line(sub,font:font,em:subEm,aspect:aspect,baseline:mainBase+gap+cap*subEm*aspect,part:1,random:&random)
        }
        strokes.append(flourish(under:strokes.filter { $0.part==0 },em:mainEm,aspect:aspect,baseline:mainBase,random:&random))
        var caps=[0:cap*mainEm*aspect]
        if sub != nil { caps[1]=cap*subEm*aspect }
        return SignInkPlan(strokes:strokes,caps:caps)
    }

    /// The small line as it will be drawn, or nil when there is none: the project name, middle-truncated
    /// so it fits at no less than `subFloor` of the main line; if it has a letter his handwriting
    /// lacks, the message's fallback (his source's name) instead; if that fails too, nothing.
    static func subLine(_ m:SignMessage,font:SignFont,aspect:CGFloat)->String? {
        let main=prepare(m.main)
        let mainEm=min(maxWidth/max(advance(main,font),0.01),maxMainCap/(font.capHeight*aspect))
        return subLine(m,font:font,mainEm:mainEm).map { String($0) }
    }

    private static func subLine(_ m:SignMessage,font:SignFont,mainEm:CGFloat)->[Character]? {
        let room=maxWidth/(mainEm*subFloor)      // the widest the line may run, in ems of itself
        for text in [m.sub,m.subFallback] {
            guard let text,!text.isEmpty else { continue }
            var limit=min(text.count,subLimit)
            var line=prepare(fitted(text,limit:limit))
            while advance(line,font)>room && limit>4 { limit-=1;line=prepare(fitted(text,limit:limit)) }
            if line.allSatisfy({ $0.isWhitespace || font.glyph($0) != nil }) { return line }
        }
        return nil
    }

    /// Middle-truncate a project name so its start and end stay recognisable.
    static func fitted(_ text:String, limit:Int)->String {
        guard text.count>limit, limit>3 else { return text }
        let keep=limit-1, head=(keep+1)/2, tail=keep-head
        return String(text.prefix(head))+"…"+String(text.suffix(tail))
    }

    private static func prepare(_ text:String)->[Character] {
        Array(text.replacingOccurrences(of:"{berry}",with:String(berry)))
    }

    private static func advance(_ text:[Character],_ font:SignFont)->CGFloat {
        text.reduce(0) { $0+(font.glyph($1)?.advance ?? 0.28) }
    }

    private static func line(_ text:[Character], font:SignFont, em:CGFloat, aspect:CGFloat, baseline:CGFloat,
                             part:Int, random:inout SplitMix64)->[SignStroke] {
        var pen=(1-advance(text,font)*em)/2
        var strokes:[SignStroke]=[]
        for c in text {
            guard let glyph=font.glyph(c) else { pen+=0.28*em; continue }
            // His letters wander a little: baseline, size and slant change per letter.
            let lift=CGFloat(random.signed())*0.03
            let size=1+CGFloat(random.signed())*0.04
            let turn=CGFloat(random.signed())*3*CGFloat.pi/180
            let centre=CGPoint(x:glyph.advance/2,y:font.xHeight/2)
            for stroke in glyph.strokes {
                let mapped=stroke.map { p->CGPoint in
                    let dx=(p.x-centre.x)*size,dy=(p.y-centre.y)*size
                    let rx=dx*cos(turn)-dy*sin(turn)+centre.x
                    let ry=dx*sin(turn)+dy*cos(turn)+centre.y+lift
                    return CGPoint(x:pen+rx*em,y:baseline-ry*em*aspect)
                }
                strokes.append(SignStroke(points:mapped,width:penWidth*em,part:part))
            }
            pen+=glyph.advance*em
        }
        return strokes
    }

    /// A quick underline swish under the main line, written last.
    private static func flourish(under main:[SignStroke], em:CGFloat, aspect:CGFloat, baseline:CGFloat,
                                 random:inout SplitMix64)->SignStroke {
        let xs=main.flatMap(\.points).map(\.x)
        let left=(xs.min() ?? 0.2), right=(xs.max() ?? 0.8)
        let y=baseline+0.16*em*aspect
        let bend=CGFloat(random.signed())*0.04*em*aspect
        let points=(0...12).map { i->CGPoint in
            let t=CGFloat(i)/12
            return CGPoint(x:left-0.01+(right-left+0.03)*t,y:y+bend*sin(t*CGFloat.pi)-0.02*em*aspect*t)
        }
        return SignStroke(points:points,width:penWidth*em*0.9,part:2)
    }
}

/// Small deterministic generator, so a message keeps its handwriting while it is shown.
struct SplitMix64 {
    private var state:UInt64
    init(seed:UInt64) { state=seed }
    mutating func next()->UInt64 {
        state&+=0x9E3779B97F4A7C15
        var z=state
        z=(z^(z>>30))&*0xBF58476D1CE4E5B9
        z=(z^(z>>27))&*0x94D049BB133111EB
        return z^(z>>31)
    }
    /// Uniform in -1...1.
    mutating func signed()->Double { Double(next()>>11)/Double(1<<53)*2-1 }
}
