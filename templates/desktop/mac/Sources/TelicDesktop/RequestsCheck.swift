import AppKit
import SwiftUI
import TelicCore

/// A Controller on a made-up store, with one request in every state. For the drawings and the check.
/// `picture`: "The total" gets a very wide picture.
@MainActor func demoDesk(_ root: URL, picture: Bool = false) -> Controller {
    let st = Store(root: root), sf = "desktop", now = Date()
    func at(_ min: Double) -> String { Clock.iso(now.addingTimeInterval(-min * 60)) }
    func note(_ text: String, _ part: String, _ min: Double, _ app: String = "Trip Planner") -> Note {
        let box = Box(x: 200, y: 200, w: 120, h: 40, viewport: Viewport(w: 1440, h: 900))
        return Note(text: text, parts: [Part(id: "ax:demo:\(part)", name: part, kind: "control", surface: sf, location: app, box: box, selector: "ax:demo|AXWindow[0]/AXButton[0]",
                                            state: PartState(app: app, bundle_id: "demo", window: app, role: "AXButton", display: DisplayRef(index: 0, origin: Origin(x: 0, y: 0), scale: 2)))], created: at(min), status: "sent")
    }
    func json(_ o: [String: Any], _ to: URL) { try? writeAtomic((try? JSONSerialization.data(withJSONObject: o)) ?? Data(), to: to) }
    func thread(_ n: Note, _ ms: [(String, String, Double)]) {
        json(["note": n.id, "messages": ms.enumerated().map { ["id": "m\($0.offset)", "from": $0.element.0, "text": $0.element.1, "at": at($0.element.2)] }], st.threadURL(sf, note: n.id))
    }
    let asks = note("Put the legend where I can see it", "Map legend", 2), working = note("Dark mode for the sidebar", "Sidebar", 6)
    var done = note("The total is hard to read", "Total", 20)
    if picture, let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: 960, pixelsHigh: 140, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0),
       let png = rep.representation(using: .png, properties: [:]) {
        try? writeAtomic(png, to: st.dir(sf).appendingPathComponent("shots/wide.png")); done.parts[0].state?.picture = "shots/wide.png"
    }
    let failed = note("Use my recording for the intro", "Play button", 60), dropped = note("Add a second map", "Map", 90), answered = note("Why is this column empty?", "Column C", 130, "Budget")
    let seen = note("The button color is too pale", "Book button", 200), old1 = note("Columns need more space", "Table", 3000, "Budget"), old2 = note("Move the search field to the top", "Search field", 4400)
    let wait1 = note("Make the search field wider, and keep the filter next to it", "Search field", 1), wait2 = note("Bigger dates", "Calendar", 3)
    try? st.saveSent(sf, [old2, old1, seen, answered, dropped, failed, done, working, asks])
    try? st.saveQueue(sf, [wait2, wait1])
    let rows = [(old2, "DONE", "It is above the list now"), (old1, "DONE", ""), (seen, "DONE", "The blue is darker"), (answered, "DONE", "The column filled"), (dropped, "DROPPED", ""), (failed, "FAILED", ""), (done, "DONE", ""), (working, "WORKING", ""), (asks, "WORKING", "")]
    try? writeAtomic(Data(("## Rows\n| # | Request | Status | Where |\n|---|---|---|---|\n" + rows.map { "| \($0.0.id) | x | \($0.1) | \($0.2) |" }.joined(separator: "\n")).utf8), to: st.ledgerURL(sf))
    json(["ids": rows.map(\.0.id)], st.collectedURL(sf))
    thread(working, [("agent", "I will add it to the sidebar and the toolbar.", 5)])
    thread(done, [("agent", "I will make the number larger and the line shorter.", 18), ("agent", "The total is one size larger, and each line is shorter. Look right?", 11)])
    thread(failed, [("agent", "I could not find a recording in the project folder. Where is it?", 57)])
    thread(answered, [("person", "And in May?", 100), ("agent", "May has no costs yet, so the cell stays empty.", 98)])
    thread(old1, [("agent", "Each one has about a third more room.", 2990)])
    json(["id": "q-1", "text": "I can put it next to the map, or on top of it at the left. Which one?", "point": asks.id, "choices": ["Next to the map", "On top, at the left"], "created": at(1)], st.askDir(sf).appendingPathComponent("q-1.json"))
    func mark(_ end: RequestState?, _ sent: Double, _ endMin: Double?, _ f: (inout Mark) -> Void = { _ in }) -> Mark {
        var m = Mark(); m.sentAt = at(sent); m.end = end; m.endAt = endMin.map(at); f(&m); return m
    }
    let marks = [old2.id: mark(.done, 4399, 4390) { $0.cleared = at(4300) }, old1.id: mark(.done, 2999, 2989) { $0.cleared = at(2900) }, seen.id: mark(.done, 199, 180) { $0.keep = true; $0.seen = true },
                 answered.id: mark(nil, 129, nil) { $0.base = "DONE|The column filled" }, dropped.id: mark(.dropped, 89, 80), failed.id: mark(.failed, 59, 55), done.id: mark(.done, 19, 12), working.id: mark(nil, 5.5, nil), asks.id: mark(nil, 1.8, nil)]
    json(["surface": sf, "updated": at(0), "requests": (try? JSONSerialization.jsonObject(with: Limits.encoder().encode(marks))) ?? [:]], st.requestsURL(sf))
    var a = Store.AppState(); a.seen = ["m:\(sf)/\(failed.id)/m0", "m:\(sf)/\(answered.id)/m1", "m:\(sf)/\(working.id)/m0", "m:\(sf)/\(done.id)/m0", "m:\(sf)/\(old1.id)/m0", "d:\(sf)/\(seen.id)", "d:\(sf)/\(done.id)"]
    try? st.saveAppState(a)
    return Controller(root: root)
}

/// `--requests-check`: the keys of the Requests panel, the typed words and the row that counts as seen, in the real panel, off the screen.
/// `--break` sends no key, so the checks must fail. Gives back the number of failures.
@MainActor func requestsCheck(breakIt: Bool, _ end: @escaping @MainActor (Int) -> Void) {
    let root = FileManager.default.temporaryDirectory.appendingPathComponent("telic-requests-\(UUID().uuidString)")
    let c = demoDesk(root, picture: true), m = c.model
    c.showRequests(); let p = c.requestsPanel!
    p.setFrameOrigin(NSPoint(x: -10_000, y: -10_000))
    var fails = 0, steps: [() -> Void] = []
    func check(_ what: String, _ ok: Bool) { print(ok ? "PASS" : "FAIL", what); if !ok { fails += 1 } }
    func key(_ code: UInt16, _ ch: String, _ mods: NSEvent.ModifierFlags = []) {
        guard !breakIt, let e = NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: mods, timestamp: 0, windowNumber: p.windowNumber, context: nil,
                                                 characters: ch, charactersIgnoringModifiers: ch, isARepeat: false, keyCode: code) else { return }
        if mods.contains(.command) { _ = p.performKeyEquivalent(with: e) } else { p.sendEvent(e) }
    }
    func type(_ s: String) { if !breakIt { (p.firstResponder as? NSTextView)?.insertText(s, replacementRange: NSRange(location: NSNotFound, length: 0)) } }
    func click(_ x: CGFloat, _ y: CGFloat) {     // from the top left corner of the panel
        guard !breakIt else { return }
        for t in [NSEvent.EventType.leftMouseDown, .leftMouseUp] {
            NSEvent.mouseEvent(with: t, location: NSPoint(x: x, y: p.frame.height - y), modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: p.windowNumber, context: nil,
                               eventNumber: 0, clickCount: 1, pressure: t == .leftMouseDown ? 1 : 0).map(p.sendEvent)
        }
    }
    let first = m.list.rows[0].id, second = m.list.rows[1].id, n = m.list.rows.count
    func row(_ s: String) -> String { c.book.requests.first { $0.note.text.hasPrefix(s) }?.id ?? "" }
    let total = row("The total")
    steps = [
        { key(125, ""); key(125, ""); key(126, ""); check("arrow keys move in the list", m.cursor == first) },
        { key(49, " "); key(125, ""); key(49, " "); check("Space picks two rows", m.picked == [first, second]) },
        { key(51, "\u{7f}"); check("Delete takes them out, with Undo", m.list.rows.count == n - 2 && m.undo == "Deleted 2") },
        { check("the keyboard is still in the panel after Delete", p.isKeyWindow && m.undo != nil); key(6, "z", .command); check("Command-Z brings them back", m.list.rows.count == n && m.undo == nil) },
        { key(0, "a", .command); check("Command-A picks all", !m.list.rows.isEmpty && m.list.all == true); key(0, "a", .command) },
        { while m.cursor != total, !breakIt { key(125, "") }; key(36, "\r"); check("Return opens the conversation", m.open == total) },
        { check("the reply field has the keyboard", p.firstResponder is NSTextView); type("half typed"); check("the words are in the field", c.box(total).text == "half typed") },
        { key(53, "\u{1b}"); check("Escape goes back to the list, from the reply field", m.open == nil && p.isVisible && !breakIt); c.openTalk(total) },
        { check("the request has a wide picture", m.thumb != nil); click(24, 30) },
        { check("a click on the back arrow goes back to the list, beside a wide picture", m.open == nil && p.isVisible); c.openTalk(first) },
        { key(51, "\u{7f}", .command); check("Command-Delete deletes an open request", c.book.request(first) == nil); c.undoLast(); c.openTalk(total); key(51, "\u{7f}", .command); check("but not while words are typed", c.book.request(total) != nil && !breakIt) },
        { c.deleteRequests([total]); c.refresh(); c.undoLast(); check("Undo gives back the typed words", c.box(total).text == "half typed"); c.openTalk(first) },
        { check("another request does not get the words", c.box(first).text.isEmpty); c.openTalk(total) },
        { check("the words are still with their request", c.box(total).text == "half typed" && (p.firstResponder as? NSTextView)?.string == "half typed") },
        { key(36, "\r"); check("Return sends the reply and opens the request again", c.book.request(total)?.state == .working && c.store.thread("desktop", note: String(total.split(separator: "/")[1])).last?.text == "half typed") },
        { check("the field is empty and keeps the keyboard", c.box(total).text.isEmpty && p.firstResponder is NSTextView && !breakIt); key(53, "\u{1b}") },
        { check("the rows on the screen are measured", m.sight.visible.count >= 4 && m.sight.visible.count < n || breakIt); key(124, ""); key(124, ""); check("the right arrow goes to Waiting", m.tab == .waiting) },
        // A click in another app during the run takes the keyboard too: take it back first, so the next check tests only Send.
        { p.makeKey(); key(36, "\r", .command); check("Command-Return sends the waiting requests", c.store.queue("desktop").isEmpty) },
        { check("the keyboard is still in the panel after Send", p.isKeyWindow && c.store.queue("desktop").isEmpty); key(53, "\u{1b}"); check("Escape closes the list", !p.isVisible) },
    ]
    func next(_ i: Int) {
        guard i < steps.count else { try? FileManager.default.removeItem(at: root); print(fails == 0 ? "REQUESTS CHECK PASS" : "REQUESTS CHECK FAIL (\(fails))"); end(fails); return }
        steps[i](); c.refresh()
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) { next(i + 1) }   // SwiftUI moves the keyboard in its next pass
    }
    DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { next(0) }
}
