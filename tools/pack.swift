// Build independently decodable frames so a cold clip never
// requires decompressing a 40 MB sheet on the desktop animation thread.
import Foundation
import CoreGraphics
import ImageIO
import Compression

struct Spec: Decodable {
    struct Routine:Decodable {}
    let side,columns,frames:Int
    let routine:Routine?
}
func pack(sheet: URL, output: URL, spec: Spec) throws {
    guard let src = CGImageSourceCreateWithURL(sheet as CFURL, nil),
          let image = CGImageSourceCreateImageAtIndex(src, 0, [kCGImageSourceShouldCacheImmediately: true] as CFDictionary) else {
        throw CocoaError(.fileReadCorruptFile)
    }
    let side = spec.side, bytes = side * side * 4
    let rgba = UnsafeMutablePointer<UInt8>.allocate(capacity: bytes)
    let encoded = UnsafeMutablePointer<UInt8>.allocate(capacity: bytes + 4096)
    defer { rgba.deallocate(); encoded.deallocate() }
    let format = CGImageAlphaInfo.premultipliedLast.rawValue | CGBitmapInfo.byteOrder32Big.rawValue
    let ctx = CGContext(data: rgba, width: side, height: side, bitsPerComponent: 8, bytesPerRow: side*4,
                        space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: format)!
    ctx.setBlendMode(.copy)
    var payload = Data(), offsets: [UInt32] = []
    let header = (spec.frames+1)*4
    for i in 0..<spec.frames {
        try autoreleasepool {
            let rect = CGRect(x: i%spec.columns*side, y: i/spec.columns*side, width: side, height: side)
            guard let frame = image.cropping(to: rect) else { throw CocoaError(.fileReadCorruptFile) }
            ctx.draw(frame, in: CGRect(x: 0,y: 0,width: side,height: side))
            let n = compression_encode_buffer(encoded, bytes+4096, rgba, bytes, nil, COMPRESSION_LZFSE)
            guard n > 0 else { throw CocoaError(.fileWriteUnknown) }
            offsets.append(UInt32(header+payload.count).littleEndian)
            payload.append(encoded, count: n)
        }
    }
    offsets.append(UInt32(header+payload.count).littleEndian)
    var result = offsets.withUnsafeBytes { Data($0) }
    result.append(payload)
    try result.write(to: output, options: .atomic)
}
let root = URL(fileURLWithPath: CommandLine.arguments[1]), dest = URL(fileURLWithPath: CommandLine.arguments[2])
let manifest = root.appendingPathComponent("clips.json")
let specs = try JSONDecoder().decode([String:Spec].self, from: Data(contentsOf: manifest))
for coat in [""] {
    let dir = dest.appendingPathComponent(coat)
    try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
    for (name, spec) in specs {
        let url = root.appendingPathComponent(coat).appendingPathComponent(name+".webp")
        if spec.routine != nil {
            let copy=dir.appendingPathComponent(name+".webp")
            let sourceDate=try url.resourceValues(forKeys:[.contentModificationDateKey]).contentModificationDate
            let copyDate=try? copy.resourceValues(forKeys:[.contentModificationDateKey]).contentModificationDate
            if copyDate==nil || copyDate! < (sourceDate ?? .distantFuture) {
                try Data(contentsOf:url,options:.mappedIfSafe).write(to:copy,options:.atomic)
            }
            continue
        }
        let output = dir.appendingPathComponent(name+".frames")
        let modified = try url.resourceValues(forKeys:[.contentModificationDateKey]).contentModificationDate ?? .distantFuture
        let existing = try? output.resourceValues(forKeys:[.contentModificationDateKey]).contentModificationDate
        if let date = existing, date > modified { continue }
        try pack(sheet: url, output: output, spec: spec)
    }
}
