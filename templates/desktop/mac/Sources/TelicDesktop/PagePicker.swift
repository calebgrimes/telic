import AppKit
import ApplicationServices
import TelicCore

/// A Telic page (an app page, Site Review, or the feedback block) has a Point button of its own. The Point key is global, so
/// the page never sees it: this finds that button in the front window and presses it for the person.
enum PagePicker {
    enum Look { case ready(AXUIElement), closed(AXUIElement), typing, none, building }

    static func look(in pid: pid_t) -> Look {
        // On the system-wide element the timeout counts for every question of this process: an app that hangs must not hold the key.
        AXUIElementSetMessagingTimeout(AXHit.systemWide, 0.2)
        defer { AXUIElementSetMessagingTimeout(AXHit.systemWide, 0) }
        let end = Date().addingTimeInterval(0.3)
        let app = AXUIElementCreateApplication(pid)
        AXHit.wake(app, pid)
        guard let w = AXHit.attr(app, kAXFocusedWindowAttribute) else { return .none }
        let win = w as! AXUIElement
        let pages = webAreas(in: win, until: end)
        for page in pages where Date() < end {
            for b in [PageButtons.point, PageButtons.opener] {
                guard let (button, own) = find(b, in: page, of: win) else { continue }
                if typing(app, in: own) { return .typing }
                return b.ids == PageButtons.point.ids ? .ready(button) : .closed(button)
            }
        }
        // Chromium builds a page's tree only after the first question.
        return !pages.isEmpty && pages.allSatisfy { AXHit.children(of: $0, limit: 1).isEmpty } ? .building : .none
    }

    /// True if the press went out. An app that answers late may still have done it, so "no answer yet" counts as done.
    static func press(_ b: AXUIElement) -> Bool { [.success, .cannotComplete].contains(AXUIElementPerformAction(b, kAXPressAction as CFString)) }

    /// The app in front. After the person leaves point mode this app can still be the active one: then the app of the top window behind it.
    static func front() -> NSRunningApplication? {
        let me = getpid()
        if let a = NSWorkspace.shared.frontmostApplication, a.processIdentifier != me { return a }
        let info = (CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]]) ?? []
        let top = info.first { ($0[kCGWindowLayer as String] as? Int) == 0 && ($0[kCGWindowOwnerPID as String] as? pid_t) != me }
        return (top?[kCGWindowOwnerPID as String] as? pid_t).flatMap { NSRunningApplication(processIdentifier: $0) }
    }

    /// The outer web pages of a window. A native window has none, so the walk stops early: 400 parts, or the end time.
    private static func webAreas(in win: AXUIElement, until end: Date) -> [AXUIElement] {
        var line = [win], i = 0, out: [AXUIElement] = []
        while i < line.count, i < 400, Date() < end {
            let e = line[i]; i += 1
            if AXHit.str(e, kAXRoleAttribute) == "AXWebArea" { out.append(e) } else if line.count < 400 { line += AXHit.children(of: e, limit: 50) }
        }
        return out
    }

    /// One question to the page, not a walk through it. The id must match too, so another button with the same words is not taken.
    /// Gives the button and the page it is in (a frame inside `web`, or `web`). That page must cover at least half of the window:
    /// a small Telic page beside a chat does not take the key from the rest.
    private static func find(_ b: (label: String, ids: [String]), in web: AXUIElement, of win: AXUIElement) -> (AXUIElement, AXUIElement)? {
        for e in search(web, "AXButtonSearchKey", b.label) where b.ids.contains(AXHit.str(e, "AXDOMIdentifier") ?? "") {
            guard let own = pages(over: e).first, let a = AXHit.frame(own), let f = AXHit.frame(win) else { continue }
            if min(a.w, f.w) * min(a.h, f.h) >= f.w * f.h / 2 { return (e, own) }
        }
        return nil
    }

    private static func search(_ web: AXUIElement, _ kind: String, _ text: String? = nil) -> [AXUIElement] {
        var ask: [String: Any] = ["AXSearchKey": kind, "AXDirection": "AXDirectionNext", "AXResultsLimit": 50,
                                  "AXImmediateDescendantsOnly": false, "AXVisibleOnly": false]
        ask["AXSearchText"] = text
        var out: CFTypeRef?
        guard AXUIElementCopyParameterizedAttributeValue(web, "AXUIElementsForSearchPredicate" as CFString, ask as CFDictionary, &out) == .success else { return [] }
        return (out as? [AXUIElement]) ?? []
    }

    /// The web pages that hold a part, from the inside out.
    private static func pages(over e: AXUIElement) -> [AXUIElement] {
        var cur = e, out: [AXUIElement] = []
        for _ in 0..<60 {
            guard let p = AXHit.attr(cur, kAXParentAttribute) else { break }
            cur = p as! AXUIElement
            if AXHit.str(cur, kAXRoleAttribute) == "AXWebArea" { out.append(cur) }
        }
        return out
    }

    /// The page's own rule (PK.typing): the Point key does nothing while the focus is in a field of that page or of a frame in it.
    private static func typing(_ app: AXUIElement, in page: AXUIElement) -> Bool {
        guard let f = AXHit.attr(app, kAXFocusedUIElementAttribute) else {   // no answer while the app is not the active one: ask the fields
            return search(page, "AXTextFieldSearchKey").contains { AXHit.attr($0, kAXFocusedAttribute) as? Bool == true }
        }
        let e = f as! AXUIElement
        return ["AXTextField", "AXTextArea", "AXComboBox", "AXIncrementor", "AXPopUpButton", "AXSlider", "AXCheckBox"].contains(AXHit.str(e, kAXRoleAttribute) ?? "")
            && pages(over: e).contains { CFEqual($0, page) }
    }
}
