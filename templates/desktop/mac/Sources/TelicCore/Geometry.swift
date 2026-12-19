import Foundation

/// A rectangle. Used for both coordinate spaces; the name of each function says which one it takes and gives.
public struct Rect: Codable, Equatable {
    public var x, y, w, h: Double
    public init(x: Double, y: Double, w: Double, h: Double) { self.x = x; self.y = y; self.w = w; self.h = h }
    public var midX: Double { x + w / 2 }
    public var midY: Double { y + h / 2 }
    public func contains(_ px: Double, _ py: Double) -> Bool { px >= x && px < x + w && py >= y && py < y + h }
    public func intersection(_ o: Rect) -> Rect? {
        let x0 = max(x, o.x), y0 = max(y, o.y), x1 = min(x + w, o.x + o.w), y1 = min(y + h, o.y + o.h)
        return x1 > x0 && y1 > y0 ? Rect(x: x0, y: y0, w: x1 - x0, h: y1 - y0) : nil
    }
}

/// Two spaces meet here.
/// - AppKit (NSEvent, NSScreen, NSWindow): origin at the BOTTOM left of the primary display, y grows UP.
/// - CG and Accessibility (AXPosition, CGWindowList, ScreenCaptureKit display space): origin at the TOP left of the primary display, y grows DOWN.
/// Both use points and one global space for all displays. `primaryHeight` is the height of the primary display (the one with the menu bar).
public enum Flip {
    /// A rect from AppKit space to CG space, or back: the same formula both ways.
    public static func rect(_ r: Rect, primaryHeight: Double) -> Rect {
        Rect(x: r.x, y: primaryHeight - (r.y + r.h), w: r.w, h: r.h)
    }
    public static func pointY(_ y: Double, primaryHeight: Double) -> Double { primaryHeight - y }

    /// A point inside a window's top-left-origin view (an NSView with isFlipped = true) to CG space.
    /// `screenFrame` is the window's NSScreen frame in AppKit space (the window covers it).
    public static func viewToCG(x: Double, y: Double, screenFrame: Rect, primaryHeight: Double) -> (x: Double, y: Double) {
        let appKitY = screenFrame.y + screenFrame.h - y
        return (screenFrame.x + x, primaryHeight - appKitY)
    }

    /// A CG-space rect to the flipped view of the window that covers `screenFrame`.
    public static func cgToView(_ r: Rect, screenFrame: Rect, primaryHeight: Double) -> Rect {
        let appKitTop = primaryHeight - r.y
        return Rect(x: r.x - screenFrame.x, y: screenFrame.y + screenFrame.h - appKitTop, w: r.w, h: r.h)
    }

    /// The same for one point.
    public static func cgToView(x: Double, y: Double, screenFrame: Rect, primaryHeight: Double) -> (x: Double, y: Double) {
        let r = cgToView(Rect(x: x, y: y, w: 0, h: 0), screenFrame: screenFrame, primaryHeight: primaryHeight)
        return (r.x, r.y)
    }
}

/// One display, with its frame in CG space (top-left origin).
public struct Display: Codable, Equatable {
    public var index: Int
    public var frame: Rect
    public var scale: Double
    public init(index: Int, frame: Rect, scale: Double) { self.index = index; self.frame = frame; self.scale = scale }

    /// Displays from NSScreen-style frames (AppKit space). Index 0 stays the primary display.
    public static func fromAppKit(frames: [Rect], scales: [Double], primaryHeight: Double) -> [Display] {
        frames.enumerated().map { Display(index: $0.offset, frame: Flip.rect($0.element, primaryHeight: primaryHeight), scale: scales[$0.offset]) }
    }
}

public enum Place {
    /// The display that holds the middle of the box. If none does, the one with the most overlap, else the nearest one.
    public static func display(for cg: Rect, in displays: [Display]) -> Display? {
        if let d = displays.first(where: { $0.frame.contains(cg.midX, cg.midY) }) { return d }
        let overlap = displays.map { d in (d, cg.intersection(d.frame).map { $0.w * $0.h } ?? 0) }
        if let best = overlap.max(by: { $0.1 < $1.1 }), best.1 > 0 { return best.0 }
        func dist(_ d: Display) -> Double {
            let dx = max(d.frame.x - cg.midX, 0, cg.midX - (d.frame.x + d.frame.w))
            let dy = max(d.frame.y - cg.midY, 0, cg.midY - (d.frame.y + d.frame.h))
            return dx * dx + dy * dy
        }
        return displays.min(by: { dist($0) < dist($1) })
    }

    /// Rule R4: the box in the display's own space (origin at the display's top left), cut to the display, with the display size as the viewport.
    public static func localBox(_ cg: Rect, on d: Display) -> Box {
        let x0 = min(max(cg.x - d.frame.x, 0), d.frame.w), y0 = min(max(cg.y - d.frame.y, 0), d.frame.h)
        let x1 = min(max(cg.x + cg.w - d.frame.x, 0), d.frame.w), y1 = min(max(cg.y + cg.h - d.frame.y, 0), d.frame.h)
        return Box(x: x0, y: y0, w: x1 - x0, h: y1 - y0, unit: "surface-px", viewport: Viewport(w: d.frame.w, h: d.frame.h))
    }

    /// A stored box and its display (found by the display index; origin from the state) back to a CG rect.
    public static func cgRect(from box: Box, displayOrigin: (x: Double, y: Double)) -> Rect {
        Rect(x: box.x + displayOrigin.x, y: box.y + displayOrigin.y, w: box.w, h: box.h)
    }
}
