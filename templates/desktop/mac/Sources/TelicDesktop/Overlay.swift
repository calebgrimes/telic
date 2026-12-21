import AppKit
import TelicCore

/// A borderless, see-through panel over one display. It captures the click and the drag of point mode.
final class OverlayPanel: NSPanel {
    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { false }
}

protocol OverlayDelegate: AnyObject {
    var primaryHeight: Double { get }
    var outlines: [(rect: Rect, number: Int)] { get }
    var hint: String { get }
    func overlayClick(cg: CGPoint, additive: Bool)
    func overlayFrame(cg: Rect, additive: Bool)
    func overlayEscape()
}

final class OverlayView: NSView {
    weak var delegate: OverlayDelegate?
    let screenFrame: Rect          // this display, in AppKit space
    private var start: NSPoint?
    private var current: NSPoint?
    override var isFlipped: Bool { true }
    override var acceptsFirstResponder: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    init(screen: NSScreen) {
        let f = screen.frame
        screenFrame = Rect(x: f.minX, y: f.minY, w: f.width, h: f.height)
        super.init(frame: NSRect(origin: .zero, size: f.size))
    }
    required init?(coder: NSCoder) { fatalError() }

    override func resetCursorRects() { addCursorRect(bounds, cursor: .crosshair) }

    private func cg(_ p: NSPoint) -> CGPoint {
        let c = Flip.viewToCG(x: p.x, y: p.y, screenFrame: screenFrame, primaryHeight: delegate?.primaryHeight ?? Double(bounds.height))
        return CGPoint(x: c.x, y: c.y)
    }

    override func mouseDown(with e: NSEvent) { start = convert(e.locationInWindow, from: nil); current = start; needsDisplay = true }
    override func mouseDragged(with e: NSEvent) { current = convert(e.locationInWindow, from: nil); needsDisplay = true }
    override func mouseUp(with e: NSEvent) {
        defer { start = nil; current = nil; needsDisplay = true }
        guard let s = start else { return }
        let end = convert(e.locationInWindow, from: nil)
        if hypot(end.x - s.x, end.y - s.y) < 8 {   // a click that slips a few points is still a click
            delegate?.overlayClick(cg: cg(end), additive: e.modifierFlags.contains(.shift))
        } else {
            let a = cg(s), b = cg(end)
            delegate?.overlayFrame(cg: Rect(x: min(a.x, b.x), y: min(a.y, b.y), w: abs(a.x - b.x), h: abs(a.y - b.y)), additive: e.modifierFlags.contains(.shift))
        }
    }
    override func keyDown(with e: NSEvent) { if e.keyCode == 53 { delegate?.overlayEscape() } else { super.keyDown(with: e) } }
    override func cancelOperation(_ sender: Any?) { delegate?.overlayEscape() }

    override func draw(_ dirty: NSRect) {
        // A faint tint keeps the whole panel click-capturing, and a blue edge shows that point mode is on.
        NSColor(white: 0, alpha: 0.06).setFill(); bounds.fill()
        Palette.nsBlue.withAlphaComponent(0.85).setStroke()
        let edge = NSBezierPath(rect: bounds.insetBy(dx: 2, dy: 2)); edge.lineWidth = 4; edge.stroke()
        guard let d = delegate else { return }
        // The picked parts: a dashed blue outline and a numbered pin.
        for (rect, n) in d.outlines {
            let v = Flip.cgToView(rect, screenFrame: screenFrame, primaryHeight: d.primaryHeight)
            let r = NSRect(x: v.x, y: v.y, width: v.w, height: v.h)
            guard r.intersects(bounds) else { continue }
            NSColor.white.withAlphaComponent(0.25).setFill(); NSBezierPath(rect: r).fill()
            let p = NSBezierPath(rect: r); p.lineWidth = 2.5; p.setLineDash([7, 4], count: 2, phase: 0); Palette.nsBlue.setStroke(); p.stroke()
            pin(n, at: NSPoint(x: r.minX, y: r.minY))
        }
        if let s = start, let c = current {   // the frame being dragged
            let r = NSRect(x: min(s.x, c.x), y: min(s.y, c.y), width: abs(s.x - c.x), height: abs(s.y - c.y))
            Palette.nsBlue.withAlphaComponent(0.12).setFill(); NSBezierPath(rect: r).fill()
            let p = NSBezierPath(rect: r); p.lineWidth = 2; Palette.nsBlue.setStroke(); p.stroke()
        }
        drawHint(d.hint)
    }

    private func pin(_ n: Int, at p: NSPoint) {
        let c = NSRect(x: p.x - 11, y: p.y - 11, width: 22, height: 22)
        Palette.nsBlue.setFill(); NSBezierPath(ovalIn: c).fill()
        let a: [NSAttributedString.Key: Any] = [.font: NSFont.boldSystemFont(ofSize: 12), .foregroundColor: NSColor.white]
        let s = NSAttributedString(string: "\(n)", attributes: a); let sz = s.size()
        s.draw(at: NSPoint(x: c.midX - sz.width / 2, y: c.midY - sz.height / 2))
    }

    /// The hint: glyphs first. The words sit in the accessibility text of the panel.
    private func drawHint(_ text: String) {
        let a: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 14, weight: .semibold), .foregroundColor: NSColor.white]
        let s = NSAttributedString(string: text, attributes: a); let sz = s.size()
        let r = NSRect(x: bounds.midX - sz.width / 2 - 14, y: 16, width: sz.width + 28, height: sz.height + 14)
        NSColor(white: 0.1, alpha: 0.88).setFill(); NSBezierPath(roundedRect: r, xRadius: 10, yRadius: 10).fill()
        Palette.nsBlue.setStroke(); let b = NSBezierPath(roundedRect: r, xRadius: 10, yRadius: 10); b.lineWidth = 1.5; b.stroke()
        s.draw(at: NSPoint(x: r.minX + 14, y: r.minY + 7))
    }
}

extension NSPanel {
    /// A panel that floats above other apps, on every Space, and over full-screen apps.
    func floatAbove(level: NSWindow.Level) {
        self.level = level
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        hidesOnDeactivate = false
        isReleasedWhenClosed = false
    }
}

enum Levels {
    static let overlay = NSWindow.Level.screenSaver
    static let comment = NSWindow.Level(rawValue: NSWindow.Level.screenSaver.rawValue + 1)
    static let card = NSWindow.Level.statusBar
}
