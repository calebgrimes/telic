import Testing
import Foundation
@testable import TelicCore

@Test func pathFormatAndParseRoundTrip() {
    let steps = [AXStep(role: "AXWindow", index: 0, title: "Untitled"), AXStep(role: "AXGroup", index: 2),
                 AXStep(role: "AXButton", index: 1, title: "Save")]
    let text = AXPath.format(steps)
    #expect(text == "AXWindow[0]\"Untitled\"/AXGroup[2]/AXButton[1]\"Save\"")
    #expect(AXPath.parse(text) == steps)
}

@Test func pathTitleWithQuoteOrSlashStillParses() {
    let steps = [AXStep(role: "AXWindow", index: 0, title: "a \"b\" / c")]
    let parsed = AXPath.parse(AXPath.format(steps))
    #expect(parsed?.count == 1 && parsed?[0].role == "AXWindow")
}

@Test func pathParseRefusesJunk() {
    #expect(AXPath.parse("") == nil)
    #expect(AXPath.parse("AXButton") == nil)
    #expect(AXPath.parse("AXButton[x]") == nil)
    #expect(AXPath.parse("[0]") == nil)
}

@Test func selectorRoundTrip() {
    let steps = [AXStep(role: "AXWindow", index: 0, title: "Doc"), AXStep(role: "AXButton", index: 0, title: "Bold")]
    let sel = AXPath.selector(bundle: "com.apple.TextEdit", steps: steps)
    let back = AXPath.parseSelector(sel)
    #expect(back?.bundle == "com.apple.TextEdit" && back?.steps == steps)
    #expect(AXPath.parseSelector("css:body") == nil)
}

@Test func partIDStaysWhenALabelChangesAndChangesWhenTheChainChanges() {
    let a = [AXStep(role: "AXWindow", index: 0, title: "Doc one"), AXStep(role: "AXButton", index: 1, title: "Save")]
    let b = [AXStep(role: "AXWindow", index: 0, title: "Doc two"), AXStep(role: "AXButton", index: 1, title: "Saving…")]
    let c = [AXStep(role: "AXWindow", index: 0, title: "Doc one"), AXStep(role: "AXButton", index: 2, title: "Save")]
    #expect(AXPath.partID(bundle: "com.x.App", steps: a) == AXPath.partID(bundle: "com.x.App", steps: b))
    #expect(AXPath.partID(bundle: "com.x.App", steps: a) != AXPath.partID(bundle: "com.x.App", steps: c))
    #expect(AXPath.partID(bundle: "com.x.App", steps: a) != AXPath.partID(bundle: "com.y.App", steps: a))
    #expect(AXPath.partID(bundle: String(repeating: "a", count: 400), steps: a).count <= 200)
}

@Test func pickFindsTheChildAgain() {
    let kids: [(role: String, title: String?)] = [("AXButton", "Open"), ("AXGroup", nil), ("AXButton", "Save"), ("AXButton", "Print")]
    // Same place, same title.
    #expect(AXPath.pick(kids, for: AXStep(role: "AXButton", index: 1, title: "Save")) == 2)
    // The order changed: the title finds it.
    #expect(AXPath.pick(kids, for: AXStep(role: "AXButton", index: 0, title: "Print")) == 3)
    // The label changed: the place finds it.
    #expect(AXPath.pick(kids, for: AXStep(role: "AXButton", index: 1, title: "Saved")) == 2)
    // No such role, or no such place.
    #expect(AXPath.pick(kids, for: AXStep(role: "AXImage", index: 0)) == nil)
    #expect(AXPath.pick(kids, for: AXStep(role: "AXButton", index: 7)) == nil)
}

@Test func routesPickTheFirstMatchThenTheDefault() {
    let r = Routes(routes: [
        Route(surface: "docs-site", bundle_id: "com.apple.Safari", port: 3000),
        Route(surface: "editor", bundle_id: "com.apple.TextEdit"),
        Route(surface: "spreadsheets", title: "\\.xlsx"),
    ], default: "inbox")
    #expect(r.surface(bundle: "com.apple.Safari", app: "Safari", title: "x", url: "http://localhost:3000/a") == "docs-site")
    #expect(r.surface(bundle: "com.apple.Safari", app: "Safari", title: "x", url: "http://localhost:3001/a") == "inbox")
    #expect(r.surface(bundle: "com.apple.TextEdit", app: "TextEdit", title: "Untitled", url: nil) == "editor")
    #expect(r.surface(bundle: "com.microsoft.Excel", app: "Excel", title: "Budget.xlsx", url: nil) == "spreadsheets")
    #expect(Routes().surface(bundle: "a", app: "A", title: "t", url: nil) == "desktop")
}

@Test func portComesFromAddressOrTitle() {
    #expect(Routes.port(in: [nil, "Demo at localhost:5173 - Chrome"]) == 5173)
    #expect(Routes.port(in: ["http://127.0.0.1:8080/x"]) == 8080)
    #expect(Routes.port(in: ["https://example.org/"]) == nil)
    #expect(Routes.port(in: ["localhost:99999"]) == nil)
}

@Test func pointKeyAcceptsAndRefusesLikeThePages() {
    // The same samples as scripts/embed_feedback.py --selftest.
    let ok = ["alt+p", " Option + p ", "cmd+shift+k", "Shift+Ctrl+9", "f5", "", "${user_config.point_key}"].map { PointKey.parse($0)?.text }
    #expect(ok == ["Alt+P", "Alt+P", "Shift+Meta+K", "Ctrl+Shift+9", "F5", "Alt+C", "Alt+C"])
    let bad = ["p", "Shift+P", "Alt+Space", "Alt+Alt+P", "Hyper+P", "Alt+", "F13", "Alt+P\"><script>"].map { PointKey.parse($0) }
    #expect(bad.allSatisfy { $0 == nil })
}

@Test func sharedPointKeyComesFromThePagesFile() throws {
    let dir = FileManager.default.temporaryDirectory.appendingPathComponent("telic-shared-\(UUID().uuidString)")
    try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
    defer { try? FileManager.default.removeItem(at: dir) }
    let f = dir.appendingPathComponent("settings.json")
    #expect(SharedSettings.pointKey(f) == nil)                                         // no file
    try #"{"kit.pointKey": "\"Ctrl+Alt+K\"", "kit.labels": "true"}"#.write(to: f, atomically: true, encoding: .utf8)
    #expect(SharedSettings.pointKey(f) == "Ctrl+Alt+K")                               // the value a page writes
    #expect(PointKey.parse(SharedSettings.choose(shared: SharedSettings.pointKey(f), own: "Alt+O"))?.text == "Ctrl+Alt+K")   // the shared key wins
    try #"{"kit.pointKey": "\"\""}"#.write(to: f, atomically: true, encoding: .utf8)
    #expect(SharedSettings.pointKey(f) == nil)                                         // Default in a page: the overlay's own key
    #expect(SharedSettings.choose(shared: nil, own: "Alt+O") == "Alt+O")
    try "not json".write(to: f, atomically: true, encoding: .utf8)
    #expect(SharedSettings.pointKey(f) == nil)
}

@Test func settingsWindowSavesTheKeyTheWayAPageDoes() throws {
    let dir = FileManager.default.temporaryDirectory.appendingPathComponent("telic-set-\(UUID().uuidString)")
    defer { try? FileManager.default.removeItem(at: dir) }
    let f = dir.appendingPathComponent("settings.json")
    // A key press: Control+Option and the K key (code 40). A plain letter is refused.
    let k = PointKey.pressed(keyCode: 40, ctrl: true, alt: true, shift: false, cmd: false)
    #expect(k?.text == "Ctrl+Alt+K" && k?.symbols == "⌃⌥K")
    #expect(PointKey.pressed(keyCode: 40, ctrl: false, alt: false, shift: false, cmd: false) == nil)
    #expect(PointKey.pressed(keyCode: 49, ctrl: true, alt: false, shift: false, cmd: false) == nil)   // the space bar
    // Saved as a page saves it, the other Settings kept, and read back.
    try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
    try #"{"kit.labels": "true"}"#.write(to: f, atomically: true, encoding: .utf8)
    try SharedSettings.setPointKey(k!.text, f)
    let o = try JSONSerialization.jsonObject(with: Data(contentsOf: f)) as! [String: String]
    #expect(o["kit.pointKey"] == "\"Ctrl+Alt+K\"" && o["kit.labels"] == "true")
    #expect(SharedSettings.pointKey(f) == "Ctrl+Alt+K")
    try SharedSettings.setPointKey(nil, f)                      // Default
    #expect(SharedSettings.pointKey(f) == nil)
    // The overlay's own settings round trip.
    var st = Settings(); st.debounce_seconds = 45; st.picture = false
    let g = dir.appendingPathComponent("own.json"); try st.save(g)
    #expect(Settings.load(g) == st)
}

@Test func pointKeyMapsToCarbon() {
    let k = PointKey.default
    #expect(k.carbonModifiers == 2048 && k.keyCode == 8)        // Option + the C key
    let m = PointKey.parse("Ctrl+Cmd+K")!
    #expect(m.carbonModifiers == 4096 + 256 && m.keyCode == 40)
    #expect(PointKey.parse("F5")!.keyCode == 96)
}

@Test func waitCountsRestartsAndPauses() {
    var w = Wait(seconds: 20)
    let t0 = Date(timeIntervalSince1970: 1000)
    #expect(w.tick(now: t0, count: 0, busy: false) == .idle)
    #expect(w.tick(now: t0, count: 1, busy: false) == .counting(seconds: 20))
    #expect(w.tick(now: t0.addingTimeInterval(5), count: 1, busy: false) == .counting(seconds: 15))
    // A new note starts the full wait again.
    w.restart(now: t0.addingTimeInterval(6))
    #expect(w.tick(now: t0.addingTimeInterval(7), count: 2, busy: false) == .counting(seconds: 19))
    // The comment box opens: nothing counts. When it closes, the full wait starts again.
    #expect(w.tick(now: t0.addingTimeInterval(8), count: 2, busy: true) == .paused)
    #expect(w.tick(now: t0.addingTimeInterval(30), count: 2, busy: false) == .counting(seconds: 20))
    #expect(w.tick(now: t0.addingTimeInterval(50), count: 2, busy: false) == .fire)
    #expect(w.tick(now: t0.addingTimeInterval(51), count: 0, busy: false) == .idle)
}

@Test func sendAfterAndPopRepliesUseThePagesOwnForm() throws {
    let f = FileManager.default.temporaryDirectory.appendingPathComponent("telic-set-\(UUID().uuidString).json")
    defer { try? FileManager.default.removeItem(at: f) }
    #expect(SharedSettings.sendAfter(f) == "" && SharedSettings.popReplies(f))       // no file: Normal, and replies pop up
    try #"{"kit.agent": "claude", "kit.sendAfter": "30", "kit.popReplies": "0"}"#.write(to: f, atomically: true, encoding: .utf8)
    #expect(SharedSettings.sendAfter(f) == "30" && !SharedSettings.popReplies(f))
    try SharedSettings.setSendAfter("0", f); try SharedSettings.setPopReplies(true, f)
    let o = try JSONSerialization.jsonObject(with: Data(contentsOf: f)) as! [String: String]
    #expect(o == ["kit.agent": "claude", "kit.sendAfter": "0", "kit.popReplies": "1"])   // plain text, as embed's SH.set writes it; the rest is kept
    #expect(SharedSettings.waitSeconds("", own: 45) == 45)                            // Normal: this app's own wait
    #expect(SharedSettings.waitSeconds("5", own: 45) == 5)
    #expect(SharedSettings.waitSeconds("0", own: 45) == nil)
    try #"{"kit.sendAfter": "7"}"#.write(to: f, atomically: true, encoding: .utf8)
    #expect(SharedSettings.sendAfter(f) == "")
}

@Test func aNewSendAfterCountsAtOnceAndOnlySendNeverFires() {
    var w = Wait(seconds: 60)
    let t0 = Date(timeIntervalSince1970: 1000)
    #expect(w.tick(now: t0, count: 1, busy: false) == .counting(seconds: 60))
    w.change(to: 5, now: t0.addingTimeInterval(10))
    #expect(w.tick(now: t0.addingTimeInterval(10), count: 1, busy: false) == .counting(seconds: 5))
    w.change(to: nil, now: t0.addingTimeInterval(11))
    #expect(w.tick(now: t0.addingTimeInterval(9999), count: 1, busy: false) == .manual)
    w.change(to: 5, now: t0.addingTimeInterval(10_000))
    #expect(w.tick(now: t0.addingTimeInterval(10_000), count: 1, busy: false) == .counting(seconds: 5))
}

@Test func theWaitNeverEndsWhileThePanelIsOpen() {
    var w = Wait(seconds: 5)
    let t0 = Date(timeIntervalSince1970: 1000)
    _ = w.tick(now: t0, count: 1, busy: false)
    for s in 1...600 { #expect(w.tick(now: t0.addingTimeInterval(Double(s)), count: 1, busy: true) == .paused) }
    #expect(w.tick(now: t0.addingTimeInterval(601), count: 1, busy: false) == .counting(seconds: 5))
}
