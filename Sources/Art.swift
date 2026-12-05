import AppKit
import ImageIO
import CoreImage
import Compression


struct IdleRoutine:Decodable {
    let title,family:String
    let seated:Bool
    let sockets:[[CGFloat]]?
    let travel:[CGFloat]?
    var accent:[[CGFloat]]? = nil
    var berryRim:[[[CGFloat]]]? = nil
    // Sign clips: per rendered frame, the board's front corners TL,TR,BR,BL (0..1, y up),
    // and the frame ranges where his handwriting is revealed: [start, end, part].
    var board:[[CGFloat]]? = nil
    var ink:[[Int]]? = nil

    // Source beat of each rendered sample. Older sheets have one sample per beat.
    var beats:[CGFloat]? = nil
    func beat(at frame:Int)->CGFloat {
        guard let beats, !beats.isEmpty else { return CGFloat(frame) }
        return beats[min(max(0,frame),beats.count-1)]
    }
    func sample(at beat:Int)->Int {
        guard let beats,!beats.isEmpty else { return beat }
        var lo=0, hi=beats.count-1
        let target=CGFloat(beat)
        while lo<hi {
            let mid=(lo+hi)/2
            if beats[mid]<target { lo=mid+1 } else { hi=mid }
        }
        return lo>0 && abs(beats[lo-1]-target)<abs(beats[lo]-target) ? lo-1 : lo
    }
    func offset(frame:Int,width:CGFloat,mirrored:Bool)->CGFloat {
        guard let travel,travel.indices.contains(frame) else { return 0 }
        return width*travel[frame]*(mirrored ? -1:1)
    }
}

struct Clip: Decodable {
    let frames: Int
    let fps: Int
    let side: Int
    let columns: Int
    let mouth: [[CGFloat]]?
    let bite: Int?
    let routine:IdleRoutine?
}

// Decode the small on-disk WebP once per occupation, away from the display link.
// Copying a single tile keeps pixel layout and alpha identical for drawing and skin picking.
private final class IdleSheet {
    let pixels:Data
    let stride:Int
    init?(url:URL,clip:Clip,space:CGColorSpace) {
        guard let source=CGImageSourceCreateWithURL(url as CFURL,nil),
              let sheet=CGImageSourceCreateImageAtIndex(source,0,nil),
              sheet.width==clip.columns*clip.side,sheet.height>=((clip.frames+clip.columns-1)/clip.columns)*clip.side else { return nil }
        let row=sheet.width*4
        var data=Data(count:row*sheet.height)
        let ok=data.withUnsafeMutableBytes { dst -> Bool in
            guard let ctx=CGContext(data:dst.baseAddress,width:sheet.width,height:sheet.height,bitsPerComponent:8,
                  bytesPerRow:row,space:space,bitmapInfo:CGImageAlphaInfo.premultipliedLast.rawValue | CGBitmapInfo.byteOrder32Big.rawValue) else { return false }
            ctx.setBlendMode(.copy);ctx.draw(sheet,in:CGRect(x:0,y:0,width:sheet.width,height:sheet.height));return true
        }
        guard ok else { return nil }
        pixels=data;stride=row
    }
    func tile(_ clip:Clip,_ index:Int)->Data {
        let side=clip.side,row=4*side,start=(index/clip.columns)*side*stride+(index%clip.columns)*row
        var out=Data(count:row*side)
        pixels.withUnsafeBytes { src in out.withUnsafeMutableBytes { dst in
            for y in 0..<side {
                dst.baseAddress!.advanced(by:y*row).copyMemory(from:src.baseAddress!.advanced(by:start+y*stride),byteCount:row)
            }
        }}
        return out
    }
}

final class Art {
    let clips: [String: Clip]
    let folder: URL
    let props: PropArt
    private var nameInMemory = ""
    private var packed = Data()
    private let space = CGColorSpace(name: CGColorSpace.sRGB)!
    private let sheets=NSCache<NSURL,IdleSheet>()
    private let loader=DispatchQueue(label:"studio.tamagocode.idle-art",qos:.userInitiated)
    private var playingSheet:(url:URL,sheet:IdleSheet)?
    /// Croco's handwriting for the sign. Missing font files are logged and leave the board blank.
    lazy var signFont:SignFont? = {
        let svg=folder.deletingLastPathComponent().appendingPathComponent("fonts/relief-singleline/ReliefSingleLineSVG-Regular.svg")
        do { return try SignFont(svg:svg,extras:folder.appendingPathComponent("sign/glyphs.svg")) }
        catch { NSLog("Tamagocode: sign handwriting unavailable: %@","\(error)"); return nil }
    }()
    /// The dust poof the note at his feet vanishes in. A missing or broken bake is logged, and the
    /// note then just shrinks away.
    lazy var poof:Flipbook? = {
        do { return try Flipbook(folder:folder.appendingPathComponent("fx"),sheet:"Poof",layout:"poof.json") }
        catch { NSLog("Tamagocode: dust poof unavailable: %@","\(error)"); return nil }
    }()
    /// His head in the menu bar: an 18 pt template image, so it follows the light and dark menu bar.
    /// A missing file is logged, and the menu bar then shows his name instead.
    lazy var menuBarIcon:NSImage? = Art.menuBarIcon(in:folder)
    static func menuBarIcon(in folder:URL)->NSImage? {
        guard let image=NSImage(contentsOf:folder.appendingPathComponent("MenuBarIcon.png")) else {
            NSLog("Tamagocode: menu bar icon unavailable");return nil
        }
        image.size=NSSize(width:18,height:18);image.isTemplate=true
        return image
    }
    init(folder: URL) throws {
        props = try PropArt(folder: folder.appendingPathComponent("props"))
        self.folder = folder
        sheets.countLimit=2
        clips = try JSONDecoder().decode([String: Clip].self, from: Data(contentsOf: folder.appendingPathComponent("clips.json")))
    }
    private func sheetURL(_ name:String)->URL {
        folder.appendingPathComponent(name+".webp")
    }
    private func loadSheet(_ url:URL,_ clip:Clip)->IdleSheet? {
        if let cached=sheets.object(forKey:url as NSURL) { return cached }
        guard let decoded=IdleSheet(url:url,clip:clip,space:space) else { return nil }
        sheets.setObject(decoded,forKey:url as NSURL,cost:decoded.pixels.count);return decoded
    }
    func prepareRoutine(_ name:String) {
        guard let clip=clips[name],clip.routine != nil else { return }
        props.prepare(name)
        let url=sheetURL(name)
        if sheets.object(forKey:url as NSURL)==nil {
            loader.async { [weak self] in _=self?.loadSheet(url,clip) }
        }
    }
    func frame(_ name: String, _ index: Int) -> CGImage? {
        guard let clip = clips[name] else { return nil }
        let i=max(0,min(index,clip.frames-1))
        if clip.routine != nil {
            let url=sheetURL(name)
            // NSCache may evict a prefetched sheet under memory pressure.
            // Keep the sheet that is on screen through the end of its take.
            if playingSheet?.url != url {
                guard let sheet=sheets.object(forKey:url as NSURL) ?? loader.sync(execute:{ loadSheet(url,clip) }) else { return nil }
                playingSheet=(url,sheet)
            }
            guard let sheet=playingSheet?.sheet else { return nil }
            return image(sheet.tile(clip,i),side:clip.side)
        }
        playingSheet=nil
        let key = name
        if key != nameInMemory {
            guard let data = try? Data(contentsOf: folder.appendingPathComponent(name + ".frames"), options: .alwaysMapped) else { return nil }
            packed = data
            nameInMemory = key
        }
        let bytes = clip.side * clip.side * 4
        var rgba = Data(count: bytes)
        let decoded = packed.withUnsafeBytes { (source: UnsafeRawBufferPointer) -> Int in
            guard (i+2)*4 <= source.count else { return 0 }
            let start = Int(UInt32(littleEndian: source.loadUnaligned(fromByteOffset: i*4, as: UInt32.self)))
            let end = Int(UInt32(littleEndian: source.loadUnaligned(fromByteOffset: (i+1)*4, as: UInt32.self)))
            guard end > start, start >= (clip.frames+1)*4, end <= source.count else { return 0 }
            return rgba.withUnsafeMutableBytes { dest in
                compression_decode_buffer(dest.bindMemory(to: UInt8.self).baseAddress!, bytes,
                    source.bindMemory(to: UInt8.self).baseAddress! + start, end-start, nil, COMPRESSION_LZFSE)
            }
        }
        return decoded==bytes ? image(rgba,side:clip.side):nil
    }
    private func image(_ rgba:Data,side:Int)->CGImage? {
        guard let provider=CGDataProvider(data:rgba as CFData) else { return nil }
        return CGImage(width:side,height:side,bitsPerComponent:8,bitsPerPixel:32,bytesPerRow:side*4,
                       space: space, bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.premultipliedLast.rawValue | CGBitmapInfo.byteOrder32Big.rawValue),
                       provider: provider, decode: nil, shouldInterpolate: true, intent: .defaultIntent)
    }

}

func color(_ rgb: Int, _ alpha: CGFloat = 1) -> NSColor {
    NSColor(srgbRed: CGFloat((rgb >> 16) & 255) / 255, green: CGFloat((rgb >> 8) & 255) / 255,
            blue: CGFloat(rgb & 255) / 255, alpha: alpha)
}

func text(_ string: String, at point: NSPoint, font: NSFont, ink: NSColor, tracking: CGFloat = 0) {
    (string as NSString).draw(at: point, withAttributes: [.font: font, .foregroundColor: ink, .kern: tracking])
}

func roundedFont(_ size: CGFloat, _ weight: NSFont.Weight) -> NSFont {
    let base = NSFont.systemFont(ofSize: size, weight: weight)
    guard let face = base.fontDescriptor.withDesign(.rounded) else { return base }
    return NSFont(descriptor: face, size: size) ?? base
}

func drawCroco(_ image: CGImage, in rect: CGRect, mirrored: Bool = true) {
    guard let context = NSGraphicsContext.current?.cgContext else { return }
    context.saveGState()
    if mirrored {
        context.translateBy(x: rect.midX * 2, y: 0)
        context.scaleBy(x: -1, y: 1)
    }
    context.interpolationQuality = .high
    context.draw(image, in: rect)
    context.restoreGState()
}

/// Drop 01 of Walter's Creature Animation Workshop. A build can point elsewhere with
/// TAMAGOCODE_WORKSHOP_URL (the bundle's WorkshopURL).
let defaultWorkshopURL = "https://www.patreon.com/afterthewind/posts/drop-01-animate-176301824"

func workshopURL() -> URL? {
    let value = Bundle.main.object(forInfoDictionaryKey: "WorkshopURL") as? String ?? defaultWorkshopURL
    guard let url = URL(string: value), url.scheme == "https", url.host != nil else { return nil }
    return url
}
