import AppKit
import ImageIO

/// Each tile contains only the portion of a lit 3D prop visible from the sprite camera.
/// Placement is in pixels relative to the body plate, including its overscan.
final class PropArt {
    private let folder: URL
    private let entries: [String: [[Int]]]
    private let sheets = NSCache<NSString, CGImage>()
    private let loader = DispatchQueue(label: "studio.tamagocode.prop-art", qos: .userInitiated)
    private let berry: [CGImage]
    /// The sheets drawn most recently (the clip playing, the note waiting at his feet), held past the
    /// cache's limit: preloading the next beats must not evict a sheet mid-clip. Main thread only.
    private var pinned: [(name: String, sheet: CGImage)] = []

    init(folder: URL) throws {
        self.folder = folder
        entries = try JSONDecoder().decode([String: [[Int]]].self,
                                            from: Data(contentsOf: folder.appendingPathComponent("index.json")))
        let berryURL = folder.appendingPathComponent("berry.png")
        guard let sheet = Self.decode(berryURL), sheet.width == 768, sheet.height == 768 else {
            throw CocoaError(.fileReadCorruptFile)
        }
        let frames = (0..<64).compactMap { i in
            sheet.cropping(to: CGRect(x: (i % 8) * 96, y: (i / 8) * 96, width: 96, height: 96))
        }
        guard frames.count == 64 else { throw CocoaError(.fileReadCorruptFile) }
        berry = frames
        sheets.countLimit = 2
    }

    private static func decode(_ url: URL) -> CGImage? {
        guard let source = CGImageSourceCreateWithURL(url as CFURL, nil),
              let sheet = CGImageSourceCreateImageAtIndex(source, 0, [kCGImageSourceShouldCacheImmediately: true] as CFDictionary)
        else { return nil }
        return premultiplied(sheet)
    }

    /// Plates are crops that share their sheet's pixels. A WebP decodes with straight alpha, and
    /// Core Graphics then converted the whole sheet on every plate draw (163 ms a frame for the
    /// march's 1024 x 10922 sheet), so the sheet is premultiplied once here, on the loader queue.
    private static func premultiplied(_ sheet: CGImage) -> CGImage {
        if sheet.alphaInfo == .premultipliedLast || sheet.alphaInfo == .premultipliedFirst { return sheet }
        guard let space = CGColorSpace(name: CGColorSpace.sRGB),
              let context = CGContext(data: nil, width: sheet.width, height: sheet.height, bitsPerComponent: 8, bytesPerRow: 0,
                                      space: space,
                                      bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue | CGBitmapInfo.byteOrder32Big.rawValue)
        else {
            NSLog("Tamagocode: could not premultiply a prop sheet; plates will draw slowly")
            return sheet
        }
        context.draw(sheet, in: CGRect(x: 0, y: 0, width: sheet.width, height: sheet.height))
        return context.makeImage() ?? sheet
    }

    private func load(_ name: String) -> CGImage? {
        if let sheet = sheets.object(forKey: name as NSString) { return sheet }
        guard let sheet = Self.decode(folder.appendingPathComponent(name + ".webp")) else { return nil }
        sheets.setObject(sheet, forKey: name as NSString)
        return sheet
    }

    func has(_ name: String) -> Bool { entries[name] != nil }

    private func drawing(_ name: String) -> CGImage? {
        if let hit = pinned.first(where: { $0.name == name }) { return hit.sheet }
        guard let sheet = sheets.object(forKey: name as NSString) ?? loader.sync(execute: { load(name) }) else { return nil }
        pinned = [(name, sheet)] + pinned.filter { $0.name != name }.prefix(1)
        return sheet
    }

    func prepare(_ name: String) {
        guard has(name), sheets.object(forKey: name as NSString) == nil else { return }
        loader.async { [weak self] in _ = self?.load(name) }
    }

    func frame(_ name: String, _ index: Int, bodyPixels: Int) -> (CGImage, CGRect)? {
        guard let frames = entries[name], frames.indices.contains(index) else { return nil }
        let tile = frames[index]
        guard tile.count == 6, tile[2] > 0, tile[3] > 0,
              let atlas = drawing(name),
              let image = atlas.cropping(to: CGRect(x: tile[0], y: tile[1], width: tile[2], height: tile[3])) else { return nil }
        let scale = 194 / CGFloat(bodyPixels)
        let rect = CGRect(x: CGFloat(tile[4]) * scale, y: CGFloat(bodyPixels - tile[5] - tile[3]) * scale,
                          width: CGFloat(tile[2]) * scale, height: CGFloat(tile[3]) * scale)
        return (image, rect)
    }

    func drawBerry(center: CGPoint, radius: CGFloat, spin: CGFloat) {
        guard radius > 0, let ctx = NSGraphicsContext.current?.cgContext else { return }
        let turn = spin.truncatingRemainder(dividingBy: 2 * .pi) / (2 * .pi)
        let index = (Int((turn * 64).rounded()) + 64) % 64
        let half = radius * 1.31
        ctx.draw(berry[index], in: CGRect(x: center.x - half, y: center.y - half, width: 2 * half, height: 2 * half))
    }
}
