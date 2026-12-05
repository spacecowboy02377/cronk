import AppKit

/// How a baked effect flipbook (art/fx) is laid out: equal cells in rows of `columns`, drawn at
/// `px_per_pt` pixels per plate point, each cell `box` plate points big with the effect's origin
/// (where it happens, on the desk) at `anchor`, measured from the cell's bottom left.
struct FlipbookLayout: Decodable {
    let frames: Int
    let fps: Int
    let columns: Int
    let px_per_pt: Int
    let box: [CGFloat]
    let anchor: [CGFloat]
}

enum FlipbookError: Error, CustomStringConvertible {
    case unreadableSheet(URL)
    case badLayout(String)

    var description: String {
        switch self {
        case .unreadableSheet(let url): return "cannot decode \(url.path)"
        case .badLayout(let why): return "bad flipbook layout: \(why)"
        }
    }
}

/// A one-shot effect baked in Godot (tools/bake/bake_fx.gd), played by age rather than by clock.
final class Flipbook {
    let layout: FlipbookLayout
    private let cells: [CGImage]

    init(folder: URL, sheet: String, layout file: String) throws {
        let layout = try JSONDecoder().decode(FlipbookLayout.self, from: Data(contentsOf: folder.appendingPathComponent(file)))
        guard layout.frames > 0, layout.columns > 0, layout.px_per_pt > 0, layout.fps > 0 else {
            throw FlipbookError.badLayout("frames, columns, fps and px_per_pt must be positive")
        }
        guard layout.box.count == 2, layout.anchor.count == 2, layout.box.allSatisfy({ $0 > 0 }) else {
            throw FlipbookError.badLayout("box and anchor must be two numbers, the box positive")
        }
        let url = folder.appendingPathComponent(sheet + ".webp")
        guard let source = CGImageSourceCreateWithURL(url as CFURL, nil),
              let image = CGImageSourceCreateImageAtIndex(source, 0, [kCGImageSourceShouldCacheImmediately: true] as CFDictionary)
        else { throw FlipbookError.unreadableSheet(url) }
        let width = Int(layout.box[0]) * layout.px_per_pt, height = Int(layout.box[1]) * layout.px_per_pt
        let rows = (layout.frames + layout.columns - 1) / layout.columns
        guard image.width >= width * layout.columns, image.height >= height * rows else {
            throw FlipbookError.badLayout("sheet \(image.width)x\(image.height) is smaller than \(layout.columns)x\(rows) cells of \(width)x\(height)")
        }
        cells = (0..<layout.frames).compactMap { f in
            image.cropping(to: CGRect(x: (f % layout.columns) * width, y: (f / layout.columns) * height, width: width, height: height))
        }
        guard cells.count == layout.frames else { throw FlipbookError.badLayout("could not cut every frame") }
        self.layout = layout
    }

    /// Draws the frame `age` (0..1) of the way through, its origin at `point`, `scale` window points
    /// per plate point, flipped left to right when mirrored. Ages outside 0..<1 draw nothing.
    func draw(age: CGFloat, at point: CGPoint, scale: CGFloat, mirrored: Bool) {
        guard age >= 0, age < 1, let ctx = NSGraphicsContext.current?.cgContext else { return }
        let cell = cells[min(cells.count - 1, Int(age * CGFloat(cells.count)))]
        let size = CGSize(width: layout.box[0] * scale, height: layout.box[1] * scale)
        ctx.saveGState(); defer { ctx.restoreGState() }
        ctx.translateBy(x: point.x, y: point.y)
        if mirrored { ctx.scaleBy(x: -1, y: 1) }
        ctx.interpolationQuality = .high
        ctx.draw(cell, in: CGRect(x: -layout.anchor[0] * scale, y: -layout.anchor[1] * scale, width: size.width, height: size.height))
    }
}
