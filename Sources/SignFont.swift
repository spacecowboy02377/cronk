import Foundation
import CoreGraphics

/// One letter of Croco's handwriting: pen strokes in em units (y up, baseline 0).
struct SignGlyph {
    let strokes:[[CGPoint]]
    let advance:CGFloat
}

enum SignFontError:Error { case unreadable(URL), empty(URL) }

/// A single-line (pen-plotter) SVG font. Each glyph is the path the pen takes,
/// so the sign can draw letters stroke by stroke instead of filling outlines.
final class SignFont {
    private(set) var capHeight:CGFloat = 0.68
    private(set) var xHeight:CGFloat = 0.545
    private var glyphs:[Character:SignGlyph] = [:]

    /// `extras` adds Croco's own glyphs (the heart, the berry) on top of the base font.
    init(svg:URL, extras:URL) throws {
        try load(svg, metrics:true)
        try load(extras, metrics:false)
    }

    func glyph(_ c:Character)->SignGlyph? { glyphs[c] }

    private func load(_ url:URL, metrics:Bool) throws {
        guard let parser=XMLParser(contentsOf:url) else { throw SignFontError.unreadable(url) }
        let reader=Reader()
        parser.delegate=reader
        guard parser.parse() else { throw SignFontError.unreadable(url) }
        guard !reader.glyphs.isEmpty else { throw SignFontError.empty(url) }
        let em=reader.unitsPerEm
        if metrics {
            capHeight=reader.capHeight/em
            xHeight=reader.xHeight/em
        }
        for (c,glyph) in reader.glyphs {
            let strokes=SVGPath.polylines(glyph.path,tolerance:4).map { $0.map { CGPoint(x:$0.x/em,y:$0.y/em) } }
            glyphs[c]=SignGlyph(strokes:strokes,advance:(glyph.advance ?? reader.defaultAdvance)/em)
        }
    }

    private final class Reader:NSObject,XMLParserDelegate {
        var unitsPerEm:CGFloat=1000, capHeight:CGFloat=680, xHeight:CGFloat=545, defaultAdvance:CGFloat=500
        var glyphs:[Character:(path:String,advance:CGFloat?)] = [:]
        func parser(_ parser:XMLParser,didStartElement name:String,namespaceURI:String?,qualifiedName:String?,
                    attributes a:[String:String]) {
            func number(_ key:String)->CGFloat? { a[key].flatMap { Double($0) }.map { CGFloat($0) } }
            switch name {
            case "font": defaultAdvance=number("horiz-adv-x") ?? defaultAdvance
            case "font-face":
                unitsPerEm=number("units-per-em") ?? unitsPerEm
                capHeight=number("cap-height") ?? capHeight
                xHeight=number("x-height") ?? xHeight
            case "glyph":
                guard let text=a["unicode"],text.count==1,let c=text.first else { return }
                glyphs[c]=(a["d"] ?? "",number("horiz-adv-x"))
            default: break
            }
        }
    }
}

/// Flattens SVG path data into polylines, one per subpath.
enum SVGPath {
    static func polylines(_ d:String, tolerance:CGFloat)->[[CGPoint]] {
        var scanner=Tokens(d)
        var lines:[[CGPoint]] = [], line:[CGPoint] = []
        var pen=CGPoint.zero, start=CGPoint.zero, lastControl:CGPoint?=nil, lastQuad:CGPoint?=nil
        var command:Character="M"
        func flush() { if line.count>1 { lines.append(line) }; line=[] }
        while let next=scanner.command(current:command) {
            command=next
            let relative=command.isLowercase
            func point()->CGPoint? {
                guard let x=scanner.number(),let y=scanner.number() else { return nil }
                return relative ? CGPoint(x:pen.x+x,y:pen.y+y) : CGPoint(x:x,y:y)
            }
            switch command.uppercased() {
            case "M":
                guard let p=point() else { return lines }
                flush(); pen=p; start=p; line=[p]
                command=relative ? "l" : "L"   // further pairs are implicit line-tos
                lastControl=nil; lastQuad=nil
            case "L":
                guard let p=point() else { return lines }
                pen=p; line.append(p); lastControl=nil; lastQuad=nil
            case "H":
                guard let x=scanner.number() else { return lines }
                pen=CGPoint(x:relative ? pen.x+x : x,y:pen.y); line.append(pen); lastControl=nil; lastQuad=nil
            case "V":
                guard let y=scanner.number() else { return lines }
                pen=CGPoint(x:pen.x,y:relative ? pen.y+y : y); line.append(pen); lastControl=nil; lastQuad=nil
            case "C","S":
                let c1:CGPoint
                if command.uppercased()=="C" { guard let p=point() else { return lines }; c1=p }
                else { c1=lastControl.map { CGPoint(x:2*pen.x-$0.x,y:2*pen.y-$0.y) } ?? pen }
                guard let c2=point(),let end=point() else { return lines }
                line.append(contentsOf:cubic(pen,c1,c2,end,tolerance))
                pen=end; lastControl=c2; lastQuad=nil
            case "Q","T":
                let c:CGPoint
                if command.uppercased()=="Q" { guard let p=point() else { return lines }; c=p }
                else { c=lastQuad.map { CGPoint(x:2*pen.x-$0.x,y:2*pen.y-$0.y) } ?? pen }
                guard let end=point() else { return lines }
                let c1=CGPoint(x:pen.x+2/3*(c.x-pen.x),y:pen.y+2/3*(c.y-pen.y))
                let c2=CGPoint(x:end.x+2/3*(c.x-end.x),y:end.y+2/3*(c.y-end.y))
                line.append(contentsOf:cubic(pen,c1,c2,end,tolerance))
                pen=end; lastQuad=c; lastControl=nil
            case "Z":
                if line.count>0 { line.append(start) }
                pen=start; flush(); line=[pen]; lastControl=nil; lastQuad=nil
            default:
                return lines
            }
        }
        flush()
        return lines
    }

    private static func cubic(_ p0:CGPoint,_ p1:CGPoint,_ p2:CGPoint,_ p3:CGPoint,_ tolerance:CGFloat)->[CGPoint] {
        let hull=hypot(p1.x-p0.x,p1.y-p0.y)+hypot(p2.x-p1.x,p2.y-p1.y)+hypot(p3.x-p2.x,p3.y-p2.y)
        let steps=max(2,min(48,Int((hull/max(tolerance,0.01)).squareRoot().rounded(.up))))
        return (1...steps).map { i in
            let t=CGFloat(i)/CGFloat(steps),u=1-t
            let a=u*u*u,b=3*u*u*t,c=3*u*t*t,e=t*t*t
            return CGPoint(x:a*p0.x+b*p1.x+c*p2.x+e*p3.x,y:a*p0.y+b*p1.y+c*p2.y+e*p3.y)
        }
    }

    private struct Tokens {
        let chars:[Character]
        var i=0
        init(_ text:String) { chars=Array(text) }
        mutating func skip() { while i<chars.count,chars[i]==" " || chars[i]=="," || chars[i].isNewline || chars[i]=="\t" { i+=1 } }
        /// The next explicit command letter, or the current one repeated when numbers follow.
        mutating func command(current:Character)->Character? {
            skip()
            guard i<chars.count else { return nil }
            if chars[i].isLetter && chars[i] != "e" && chars[i] != "E" { defer { i+=1 }; return chars[i] }
            return current
        }
        mutating func number()->CGFloat? {
            skip()
            let begin=i
            if i<chars.count,chars[i]=="-" || chars[i]=="+" { i+=1 }
            var dot=false,digits=false
            while i<chars.count {
                let c=chars[i]
                if c.isNumber { digits=true; i+=1 }
                else if c=="." && !dot { dot=true; i+=1 }
                else if (c=="e" || c=="E") && digits {
                    i+=1
                    if i<chars.count,chars[i]=="-" || chars[i]=="+" { i+=1 }
                } else { break }
            }
            guard digits,let value=Double(String(chars[begin..<i])) else { i=begin; return nil }
            return CGFloat(value)
        }
    }
}
