import AppKit
import ApplicationServices
import TelicCore

/// Accessibility (AX) side: find the part under a point, describe it, and find it again from its path.
/// All coordinates here are CG space (top-left origin, y down), the same space AX uses.
enum AXHit {
    static let systemWide = AXUIElementCreateSystemWide()

    static func trusted() -> Bool { AXIsProcessTrusted() }   // never the "prompt" form: the app asks nothing by itself

    static func attr(_ el: AXUIElement, _ name: String) -> CFTypeRef? {
        var v: CFTypeRef?
        return AXUIElementCopyAttributeValue(el, name as CFString, &v) == .success ? v : nil
    }
    static func str(_ el: AXUIElement, _ name: String) -> String? {
        if let s = attr(el, name) as? String { return s }
        if let u = attr(el, name) as? URL { return u.absoluteString }
        return nil
    }
    static func pid(_ el: AXUIElement) -> pid_t { var p: pid_t = 0; AXUIElementGetPid(el, &p); return p }

    static func frame(_ el: AXUIElement) -> Rect? {
        guard let p = attr(el, kAXPositionAttribute), let s = attr(el, kAXSizeAttribute) else { return nil }
        var pt = CGPoint.zero, sz = CGSize.zero
        guard AXValueGetValue(p as! AXValue, .cgPoint, &pt), AXValueGetValue(s as! AXValue, .cgSize, &sz), sz.width > 0, sz.height > 0 else { return nil }
        return Rect(x: pt.x, y: pt.y, w: sz.width, h: sz.height)
    }

    /// The element under a point, never one of this app's own windows. The overlay covers the screen, so a plain system-wide
    /// hit test would land on the overlay. Instead: walk the on-screen windows from front to back, skip ours, and hit-test
    /// inside the first other app that has an element there.
    static func element(at p: CGPoint) -> AXUIElement? {
        let me = getpid()
        var tried = Set<pid_t>()
        let bigArea = Double(NSScreen.screens.map { $0.frame.width * $0.frame.height }.max() ?? 0) * 0.5
        let info = (CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]]) ?? []
        for w in info {
            guard let owner = w[kCGWindowOwnerPID as String] as? pid_t, owner != me, !tried.contains(owner),
                  (w[kCGWindowAlpha as String] as? Double ?? 1) > 0.01,
                  let b = w[kCGWindowBounds as String] as? [String: Double],
                  let x = b["X"], let y = b["Y"], let ww = b["Width"], let hh = b["Height"],
                  Rect(x: x, y: y, w: ww, h: hh).contains(Double(p.x), Double(p.y)) else { continue }
            // The system keeps screen-sized see-through windows (banners, the Dock's hot corners) above the apps: not parts.
            // Below the apps (a negative layer) is the desktop: Finder's icons, then the wallpaper. Those are parts too.
            let layer = w[kCGWindowLayer as String] as? Int ?? 0
            if layer > 0, ww * hh >= bigArea { continue }
            // A desktop widget layer (Übersicht and the like) can cover the whole screen with see-through boxes.
            // A file or folder icon on the desktop under the point wins over such a box.
            if layer < 0, let icon = desktopIcon(at: p) { return icon }
            tried.insert(owner)
            let app = AXUIElementCreateApplication(owner)
            wake(app, owner)
            var el: AXUIElement?
            var hit: AXUIElement? = AXUIElementCopyElementAtPosition(app, Float(p.x), Float(p.y), &el) == .success ? el : nil
            // Web views (desktop widgets, Electron apps) can answer with a part that is not under the pointer, or with one
            // screen-sized backdrop. Then search the window's own tree for the smallest part that holds the point.
            let isFinder = NSRunningApplication(processIdentifier: owner)?.bundleIdentifier == "com.apple.finder"
            if !isFinder, hit.flatMap(frame).map({ !$0.contains(Double(p.x), Double(p.y)) || $0.w * $0.h >= bigArea }) ?? true {
                hit = deepest(in: app, at: p, under: bigArea) ?? (layer < 0 ? nil : hit)
            }
            if let e = hit { return e }   // else a widget layer had nothing here: the click goes on to Finder's desktop below
            if tried.count >= 8 { break }
        }
        var el: AXUIElement?
        guard AXUIElementCopyElementAtPosition(systemWide, Float(p.x), Float(p.y), &el) == .success, let e = el else { return nil }
        return pid(e) == me ? nil : e
    }

    /// A Finder desktop item (its icon or its name) at the point, else nil.
    static func desktopIcon(at p: CGPoint) -> AXUIElement? {
        guard let finder = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.finder").first else { return nil }
        var el: AXUIElement?
        guard AXUIElementCopyElementAtPosition(AXUIElementCreateApplication(finder.processIdentifier), Float(p.x), Float(p.y), &el) == .success,
              let e = el, let f = frame(e), f.contains(Double(p.x), Double(p.y)), f.w * f.h < 300 * 300 else { return nil }
        let role = attr(e, kAXRoleAttribute) as? String ?? ""
        return ["AXImage", "AXTextField", "AXStaticText"].contains(role) ? e : nil
    }

    /// Ask an app to build its full accessibility tree. Chromium, Electron, and some web views build it only when asked.
    private static var woken = Set<pid_t>()
    static func wake(_ app: AXUIElement, _ pid: pid_t) {
        guard !woken.contains(pid) else { return }
        woken.insert(pid)
        AXUIElementSetAttributeValue(app, "AXManualAccessibility" as CFString, kCFBooleanTrue)
    }

    /// The smallest part in the app's windows whose box holds the point and is smaller than `under`. Walks at most 4000 parts.
    static func deepest(in app: AXUIElement, at p: CGPoint, under: Double) -> AXUIElement? {
        var best: (AXUIElement, Double)?, seen = 0
        func walk(_ e: AXUIElement, _ depth: Int) {
            seen += 1
            guard seen < 4000, depth < 30 else { return }
            let f = frame(e)
            if let f = f, !f.contains(Double(p.x), Double(p.y)) { return }   // a box that misses the point holds nothing under it
            if let f = f, f.w * f.h < under, f.w * f.h < (best?.1 ?? .infinity) { best = (e, f.w * f.h) }
            for k in children(of: e) { walk(k, depth + 1) }
        }
        for w in (attr(app, kAXWindowsAttribute) as? [AXUIElement]) ?? [] { walk(w, 0) }
        return best?.0
    }

    /// The front window under a point that is not ours: its app and title. For a picture-only spot.
    static func window(at p: CGPoint) -> (pid: pid_t, title: String)? {
        let me = getpid()
        let info = (CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]]) ?? []
        for w in info {
            guard let owner = w[kCGWindowOwnerPID as String] as? pid_t, owner != me, (w[kCGWindowLayer as String] as? Int ?? 0) <= 0,
                  let b = w[kCGWindowBounds as String] as? [String: Double], let x = b["X"], let y = b["Y"], let ww = b["Width"], let hh = b["Height"],
                  Rect(x: x, y: y, w: ww, h: hh).contains(Double(p.x), Double(p.y)) else { continue }
            return (owner, w[kCGWindowName as String] as? String ?? "")
        }
        return nil
    }

    /// A picture-only part: a box around the point, for a spot where no app names a part.
    static func spot(at p: CGPoint, in display: Rect) -> Draft {
        let w = min(260.0, display.w), h = min(170.0, display.h)
        let x = min(max(Double(p.x) - w / 2, display.x), display.x + display.w - w)
        let y = min(max(Double(p.y) - h / 2, display.y), display.y + display.h - h)
        let win = window(at: p)
        let running = win.flatMap { NSRunningApplication(processIdentifier: $0.pid) }
        let bundle = running?.bundleIdentifier ?? "screen"
        return Draft(steps: [AXStep(role: "AXScreenSpot", index: Int(p.x) * 100_000 + Int(p.y), title: nil)], bundle: bundle,
                     app: running?.localizedName ?? "Screen", window: win?.title ?? "", role: "AXScreenSpot", subrole: nil,
                     title: nil, desc: nil, value: nil, url: nil, frame: Rect(x: x, y: y, w: w, h: h))
    }

    /// A whole area: the frame a person dragged, as one part. `holds` names the parts inside it.
    /// `owner`: the app that owns most parts inside the area; else the front window at its middle names it.
    static func area(_ f: Rect, holds: String, owner: pid_t? = nil) -> Draft {
        let win = window(at: CGPoint(x: f.x + f.w / 2, y: f.y + f.h / 2))
        let running = (owner ?? win?.pid).flatMap { NSRunningApplication(processIdentifier: $0) }
        return Draft(steps: [AXStep(role: "AXArea", index: Int(f.x) * 100_000 + Int(f.y), title: "\(Int(f.w))x\(Int(f.h))")],
                     bundle: running?.bundleIdentifier ?? "screen", app: running?.localizedName ?? "Screen", window: owner == nil || owner == win?.pid ? win?.title ?? "" : "",
                     role: "AXArea", subrole: nil, title: nil, desc: nil, value: holds.isEmpty ? nil : holds, url: nil, frame: f)
    }

    // MARK: describing a part

    struct Draft {
        var steps: [AXStep]; var bundle: String; var app: String; var window: String
        var role: String; var subrole: String?; var title: String?; var desc: String?; var value: String?; var url: String?
        var frame: Rect
    }

    static func describe(_ el: AXUIElement, allowValue: Bool) -> Draft? {
        guard let frame = frame(el) else { return nil }
        let p = pid(el)
        let running = NSRunningApplication(processIdentifier: p)
        let bundle = running?.bundleIdentifier ?? "pid.\(p)"
        let appName = running?.localizedName ?? bundle
        var chain: [AXUIElement] = [el]
        var cur = el, url: String?
        for _ in 0..<40 {
            guard let parent = attr(cur, kAXParentAttribute) else { break }
            let pe = parent as! AXUIElement
            let role = str(pe, kAXRoleAttribute) ?? ""
            if role == kAXApplicationRole { break }
            if url == nil, role == "AXWebArea" { url = str(pe, "AXURL") }
            chain.append(pe); cur = pe
            if role == kAXWindowRole { break }
        }
        chain.reverse()
        var steps: [AXStep] = []
        for (i, e) in chain.enumerated() {
            let role = str(e, kAXRoleAttribute) ?? "AXUnknown"
            let siblings: [AXUIElement] = i == 0 ? [] : children(of: chain[i - 1])
            let index = siblings.isEmpty ? 0 : (siblings.filter { (str($0, kAXRoleAttribute) ?? "") == role }.firstIndex { CFEqual($0, e) } ?? 0)
            steps.append(AXStep(role: role, index: index, title: str(e, kAXTitleAttribute) ?? str(e, kAXDescriptionAttribute)))
        }
        let win = chain.first.flatMap { str($0, kAXRoleAttribute) == kAXWindowRole ? $0 : nil }
        let role = str(el, kAXRoleAttribute) ?? "AXUnknown"
        let sub = str(el, kAXSubroleAttribute)
        let secure = sub == "AXSecureTextField" || role == "AXSecureTextField"
        return Draft(steps: steps, bundle: bundle, app: appName, window: win.flatMap { str($0, kAXTitleAttribute) } ?? "",
                     role: role, subrole: sub, title: str(el, kAXTitleAttribute), desc: str(el, kAXDescriptionAttribute),
                     value: (allowValue && !secure) ? str(el, kAXValueAttribute) : nil,
                     url: url ?? win.flatMap { str($0, kAXDocumentAttribute) }, frame: frame)
    }

    static func children(of el: AXUIElement, limit: Int = 500) -> [AXUIElement] {
        var out: CFArray?
        guard AXUIElementCopyAttributeValues(el, kAXChildrenAttribute as CFString, 0, limit, &out) == .success, let a = out as? [AXUIElement] else { return [] }
        return a
    }

    static let words: [String: (kind: String, word: String)] = [
        "AXButton": ("button", "button"), "AXPopUpButton": ("button", "menu button"), "AXMenuButton": ("button", "menu button"),
        "AXLink": ("link", "link"), "AXImage": ("image", "image"), "AXStaticText": ("text", "text"), "AXHeading": ("heading", "heading"),
        "AXTextField": ("field", "text field"), "AXTextArea": ("field", "text area"), "AXComboBox": ("field", "combo box"),
        "AXCheckBox": ("button", "checkbox"), "AXRadioButton": ("button", "radio button"), "AXSlider": ("field", "slider"),
        "AXList": ("list", "list"), "AXTable": ("list", "table"), "AXOutline": ("list", "outline"), "AXMenuItem": ("button", "menu item"),
        "AXMenuBarItem": ("button", "menu"), "AXTabGroup": ("region", "tabs"), "AXToolbar": ("region", "toolbar"), "AXWindow": ("region", "window"),
        "AXGroup": ("region", "group"), "AXScrollArea": ("region", "scroll area"), "AXWebArea": ("region", "web page"), "AXSplitGroup": ("region", "split view"),
    ]

    /// A plain name in human words: the label if there is one, then the kind in words.
    static func plainName(_ d: Draft) -> (name: String, kind: String) {
        if d.role == "AXScreenSpot" { return (Limits.trim("Spot in \(d.app)", Limits.nameChars), "other") }
        if d.role == "AXArea" { return (Limits.trim("Area in \(d.app)", Limits.nameChars), "region") }
        let w = words[d.role]
        let label = [d.title, d.desc, d.value].compactMap { $0 }.map { Limits.trim($0, 40) }.first { !$0.isEmpty } ?? ""
        let word = w?.word ?? "part"
        let name = label.isEmpty ? "\(d.app) \(word)" : (label.lowercased().contains(word) ? label : "\(label) \(word)")
        return (Limits.trim(name, Limits.nameChars), w?.kind ?? "other")
    }

    // MARK: finding a part again

    /// The current box of a part, from its selector. Nil if the app, the window, or the path is gone.
    static func resolve(selector: String) -> Rect? {
        guard let (bundle, steps) = AXPath.parseSelector(selector),
              let app = NSRunningApplication.runningApplications(withBundleIdentifier: bundle).first else { return nil }
        var cur = AXUIElementCreateApplication(app.processIdentifier)
        for (i, step) in steps.enumerated() {
            var kids: [AXUIElement] = []
            if i == 0, step.role == kAXWindowRole {
                kids = (attr(cur, kAXWindowsAttribute) as? [AXUIElement]) ?? []
            } else { kids = children(of: cur) }
            let list = kids.map { (role: str($0, kAXRoleAttribute) ?? "", title: str($0, kAXTitleAttribute) ?? str($0, kAXDescriptionAttribute)) }
            guard let k = AXPath.pick(list, for: step) else { return nil }
            cur = kids[k]
        }
        return frame(cur)
    }
}
