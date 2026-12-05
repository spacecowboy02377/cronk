import AppKit

private final class FruitView: NSView {
    var props: PropArt?
    var radius: CGFloat=8, spin: CGFloat=0
    override func draw(_ dirtyRect: NSRect) {
        NSColor.clear.setFill(); dirtyRect.fill(using:.copy)
        props?.drawBerry(center:CGPoint(x:bounds.midX,y:bounds.midY),radius:radius,spin:spin)
    }
}

final class BerryDesk {
    private let props: PropArt
    init(props: PropArt) {
        self.props = props
        fruit.props = props
    }
    private let fruit=FruitView(frame:NSRect(x:0,y:0,width:64,height:64))
    private lazy var window: NSPanel = {
        let win=NSPanel(contentRect:fruit.bounds,styleMask:[.borderless,.nonactivatingPanel],backing:.buffered,defer:false)
        win.isOpaque=false;win.backgroundColor = .clear;win.hasShadow=false;win.ignoresMouseEvents=true
        win.hidesOnDeactivate=false;win.level=NSWindow.Level(rawValue:NSWindow.Level.floating.rawValue+1)
        win.collectionBehavior=[.canJoinAllSpaces,.fullScreenAuxiliary,.ignoresCycle];win.contentView=fruit
        return win
    }()
    func show(_ pos: CGPoint, radius: CGFloat, spin: CGFloat) {
        fruit.radius=radius;fruit.spin=spin;fruit.needsDisplay=true
        window.setFrameOrigin(CGPoint(x:pos.x-32,y:pos.y-32))
        if !window.isVisible { window.orderFrontRegardless() }
    }
    func hide() { if window.isVisible { window.orderOut(nil) } }
    var isShowing: Bool { window.isVisible }
    /// Where the berry is drawn on screen now, if it shows.
    var centre: CGPoint? { isShowing ? CGPoint(x:window.frame.midX,y:window.frame.midY) : nil }
}
