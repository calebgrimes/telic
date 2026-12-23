import AppKit
import ApplicationServices
import TelicCore

/// A Telic page (an app page, Site Review, or the feedback block) has a Point button of its own. The Point key is global, so
/// the page never sees it: this finds that button in the front window and presses it for the person.
enum PagePicker {
    enum Look { case ready(AXUIElement), closed(AXUIElement), typing, none, building }

    static func look(in pid: pid_t) -> Look {
        let app = AXUIElementCreateApplication(pid)
        AXUIElementSetMessagingTimeout(app, 0.3)   // an app that hangs must not hold the key
        AXHit.wake(app, pid)
        guard let w = AXHit.attr(app, kAXFocusedWindowAttribute) else { return .none }
        let win = w as! AXUIElement
        guard let web = webArea(in: win) else { return .none }
        if AXHit.children(of: web, limit: 1).isEmpty { return .building }   // Chromium builds the page's tree after the first question
        if let b = find(PageButtons.point, in: web, of: win) { return typing(app) ? .typing : .ready(b) }
        if let b = find(PageButtons.opener, in: web, of: win) { return typing(app) ? .typing : .closed(b) }
        return .none
    }

    static func press(_ b: AXUIElement) -> Bool { AXUIElementPerformAction(b, kAXPressAction as CFString) == .success }

    /// The first web page in a window, a few levels down. A native window has none.
    private static func webArea(in win: AXUIElement) -> AXUIElement? {
        var level = [win], seen = 0
        while !level.isEmpty, seen < 400 {
            var next: [AXUIElement] = []
            for e in level {
                seen += 1
                if AXHit.str(e, kAXRoleAttribute) == "AXWebArea" { return e }
                next += AXHit.children(of: e, limit: 50)
            }
            level = next
        }
        return nil
    }

    /// One question to the page, not a walk through it. The id must match too, so another button with the same words is not taken.
    private static func find(_ b: (label: String, ids: [String]), in web: AXUIElement, of win: AXUIElement) -> AXUIElement? {
        let ask: [String: Any] = ["AXSearchKey": "AXButtonSearchKey", "AXDirection": "AXDirectionNext", "AXResultsLimit": 50,
                                  "AXImmediateDescendantsOnly": false, "AXVisibleOnly": false, "AXSearchText": b.label]
        var out: CFTypeRef?
        guard AXUIElementCopyParameterizedAttributeValue(web, "AXUIElementsForSearchPredicate" as CFString, ask as CFDictionary, &out) == .success else { return nil }
        return (out as? [AXUIElement])?.first { b.ids.contains(AXHit.str($0, "AXDOMIdentifier") ?? "") && fills($0, win) }
    }

    /// The page must cover at least half of the window. A small Telic page beside a chat does not take the key from the rest.
    private static func fills(_ b: AXUIElement, _ win: AXUIElement) -> Bool {
        var cur = b
        for _ in 0..<40 {
            guard let p = AXHit.attr(cur, kAXParentAttribute) else { return false }
            cur = p as! AXUIElement
            if AXHit.str(cur, kAXRoleAttribute) == "AXWebArea" {
                guard let a = AXHit.frame(cur), let f = AXHit.frame(win) else { return false }
                return min(a.w, f.w) * min(a.h, f.h) >= f.w * f.h / 2
            }
        }
        return false
    }

    /// The page's own rule: the Point key does nothing while the person types in a field of the page.
    private static func typing(_ app: AXUIElement) -> Bool {
        guard let f = AXHit.attr(app, kAXFocusedUIElementAttribute) else { return false }
        let e = f as! AXUIElement
        return ["AXTextField", "AXTextArea", "AXComboBox"].contains(AXHit.str(e, kAXRoleAttribute) ?? "") && AXHit.attr(e, "AXDOMIdentifier") != nil
    }
}
