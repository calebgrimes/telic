import AppKit
import SwiftUI
import UserNotifications
import TelicCore

/// A Telic panel the person can drag from anywhere but a text field. SwiftUI content swallows the mouse, so
/// isMovableByWindowBackground never fires: the panel moves itself once the mouse travels past a few points.
class DragPanel: NSPanel {
    private var downMouse: NSPoint?, downOrigin = NSPoint.zero, moving = false
    override func sendEvent(_ e: NSEvent) {
        switch e.type {
        case .leftMouseDown:
            moving = false; downMouse = nil
            if let c = contentView, !(c.hitTest(c.convert(e.locationInWindow, from: nil)) is NSTextView) {
                downMouse = NSEvent.mouseLocation; downOrigin = frame.origin
            }
        case .leftMouseDragged:
            if let d = downMouse {
                let m = NSEvent.mouseLocation
                if !moving, hypot(m.x - d.x, m.y - d.y) > 4 {
                    moving = true
                    // End whatever the press started (a button) away from it, so the drag does not click it.
                    if let up = NSEvent.mouseEvent(with: .leftMouseUp, location: NSPoint(x: -10_000, y: -10_000), modifierFlags: [],
                                                   timestamp: e.timestamp, windowNumber: windowNumber, context: nil,
                                                   eventNumber: e.eventNumber, clickCount: 1, pressure: 0) { super.sendEvent(up) }
                }
                if moving { setFrameOrigin(NSPoint(x: downOrigin.x + m.x - d.x, y: downOrigin.y + m.y - d.y)); return }
            }
        case .leftMouseUp:
            downMouse = nil
            if moving { moving = false; return }
        default: break
        }
        super.sendEvent(e)
    }
    /// A menu bar app has no Edit menu, so ⌘V, ⌘C, ⌘X, ⌘A and ⌘Z reach no one; Superwhisper's paste is a ⌘V too.
    /// (Written by Gemini, 2026-12-21.)
    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        let flags = event.modifierFlags.intersection([.command, .shift, .option, .control])
        let key = event.charactersIgnoringModifiers?.lowercased() ?? ""
        let action: Selector? = switch (flags, key) {
        case (.command, "x"): #selector(NSText.cut(_:))
        case (.command, "c"): #selector(NSText.copy(_:))
        case (.command, "v"): #selector(NSText.paste(_:))
        case (.command, "a"): #selector(NSText.selectAll(_:))
        case (.command, "z"): Selector(("undo:"))
        case ([.command, .shift], "z"): Selector(("redo:"))
        default: nil
        }
        if event.type == .keyDown, let action, NSApp.sendAction(action, to: nil, from: self) { return true }
        return super.performKeyEquivalent(with: event)
    }
}
final class CommentPanel: DragPanel {
    var onCancel: (() -> Void)?
    override var canBecomeKey: Bool { true }
    override func cancelOperation(_ sender: Any?) { onCancel?() }
}
final class ListPanel: DragPanel {
    var onCancel: (() -> Void)?
    override var canBecomeKey: Bool { true }
    override func cancelOperation(_ sender: Any?) { onCancel?() }
}
final class CardPanel: DragPanel {
    override var canBecomeKey: Bool { true }
}

/// The whole sensor: point mode, the notes, the wait, the wake, and the cards for what comes back.
final class Controller: NSObject, OverlayDelegate {
    let store = Store(root: Store.defaultRoot())
    let model = Model()
    var settings = Settings()
    var routes = Routes()
    let hotkey = Hotkey()
    var keyProblem: String?

    // point mode
    private var overlays: [OverlayPanel] = []
    private(set) var pointMode = false
    private var seeking = false
    private var draft: [Part] = []
    private var draftRects: [Rect] = []
    private var pictures: [String: Data] = [:]        // part id -> PNG bytes, until the note is sent
    private var editing: (surface: String, id: String)?
    private var flash: String?
    var blocked: String?      // the app a pick was refused for (its level is off), for the message

    // panels
    private var commentPanel: CommentPanel?
    private var chipPanel: NSPanel?
    private var listPanel: ListPanel?
    private var permPanel: NSWindow?
    private var setPanel: NSWindow?
    private let setModel = SettingsModel()
    let perm = PermissionModel()
    private var permAuto = false   // the card opened by itself at start: it closes by itself once both are on
    private var keyMon: Any?
    private var cards: [String: (panel: CardPanel, item: CardItem, box: TextBox)] = [:]
    /// Cards whose app or window is not open: they wait in the menu bar count until the person reviews them.
    let review = ReviewModel()
    var onInbox: ((Int) -> Void)?
    private var reviewPanel: CardPanel?

    // notes
    private var queues: [String: [Note]] = [:]
    private var wait = Wait()
    private var statusUntil = Date.distantPast
    private var firstRefresh = true
    private var notified = Set<String>()
    private var posted = Set<String>()                 // cards whose Mac notification this run posted: removed again once the card is seen
    private var authAsked = false
    private var routesStamp: Date?
    private var placed: [String: NSPoint] = [:]       // where the app last put each card: a different origin means the person dragged it
    private var dragged = Set<String>()                // cards the person moved: they stay there while the card is open
    private var reviewPlaced: NSPoint?
    private var reviewDragged = false
    private var cardSize: CardTextSize { CardTextSize.from(settings.card_text) }
    private var timer: Timer?

    var primaryHeight: Double { Double(NSScreen.screens.first?.frame.height ?? 0) }
    var hint: String { flash ?? "◎ click    ⬚ drag    ⇧ more    ⎋ leave" }
    var outlines: [(rect: Rect, number: Int)] { draftRects.enumerated().map { ($0.element, $0.offset + 1) } }

    // MARK: start

    func start() {
        loadConfig()
        for s in store.surfaces() { queues[s] = store.queue(s) }
        wait = Wait(seconds: settings.wait)
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in self?.tick() }
        RunLoop.main.add(timer!, forMode: .common)
        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in
            if self?.pointMode == true { self?.exitPoint() }
        }
        if !AXHit.trusted() { showPermissions(); permAuto = true }
        refresh()
    }

    func loadConfig() {
        settings = Settings.load(store.settingsURL)
        routes = Routes.load(store.routesURL)
        routesStamp = Self.modified(store.routesURL)
        applyKey(); applyLook()
    }

    /// The Appearance setting: light or dark panels, or nil to follow the Mac. Every panel takes it from the app.
    func applyLook() {
        NSApp.appearance = settings.appearance == "dark" ? NSAppearance(named: .darkAqua) : settings.appearance == "light" ? NSAppearance(named: .aqua) : nil
    }

    private static func modified(_ u: URL) -> Date? { (try? FileManager.default.attributesOfItem(atPath: u.path))?[.modificationDate] as? Date }

    /// The shared Point key (Settings > Point key in any Telic page) wins over point_key here, so there is one key.
    private var keyRaw: String?? = .none
    func applyKey() {
        let raw = SharedSettings.choose(shared: SharedSettings.pointKey(), own: settings.point_key ?? ProcessInfo.processInfo.environment["TELIC_POINT_KEY"])
        if keyMon != nil || keyRaw == .some(raw) { return }   // recording a new key, or no change: keep what is registered
        keyRaw = .some(raw)
        let want = PointKey.parse(raw)
        let key = want ?? .default
        keyProblem = want == nil ? "The Point key \"\(raw ?? "")\" is not valid. Use Ctrl, Alt or Cmd with a letter or digit, or F1 to F12. Using Alt+C." : nil
        let status = hotkey.register(key) { [weak self] in self?.pointKey() }
        if status != noErr { keyProblem = "The Point key \(key.text) is taken by another app or refused (code \(status)). Pick another in a Telic page's Settings." }
        model.point = key.text
        setModel.key = key.symbols
    }

    // MARK: settings window

    func showSettings() {
        setModel.key = (PointKey.parse(model.point) ?? .default).symbols
        setModel.wait = settings.wait; setModel.picture = settings.picture != false; setModel.excerpt = settings.text_excerpt != false
        setModel.cardText = cardSize; setModel.look = settings.appearance ?? ""
        setModel.appDefault = settings.access(nil); setModel.apps = settings.app_rules ?? []
        setModel.engine = settings.dictation_engine ?? ""
        setModel.dictKey = settings.dictation_key.flatMap { PointKey.parse($0)?.symbols } ?? "none"
        setModel.problem = keyProblem
        if setPanel == nil {
            let w = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 380, height: 300), styleMask: [.titled, .closable], backing: .buffered, defer: false)
            w.title = "Telic"
            w.isReleasedWhenClosed = false
            perm.ax = AXHit.trusted(); perm.scr = Shot.allowed()
            let host = NSHostingView(rootView: SettingsView(s: setModel, p: perm, record: { [weak self] in self?.recordKey() }, reset: { [weak self] in self?.resetKey() },
                                                            changed: { [weak self] in self?.settingsChanged() }, permissions: { [weak self] in self?.showPermissions() },
                                                            recordDict: { [weak self] in self?.recordDictKey() },
                                                            setApp: { [weak self] b, n, l in self?.setAccess(l, bundle: b, name: n) },
                                                            running: { Controller.runningApps() }))
            w.contentView = host
            w.setContentSize(host.fittingSize)
            w.center(); w.level = .floating
            NotificationCenter.default.addObserver(forName: NSWindow.willCloseNotification, object: w, queue: .main) { [weak self] _ in self?.stopRecording() }
            setPanel = w
        }
        NSApp.activate(ignoringOtherApps: true)
        setPanel?.makeKeyAndOrderFront(nil)
    }

    /// For checks: the Settings window drawn to a PNG, with no window on screen.
    @MainActor func renderSettings(to path: String, dark: Bool) {
        NSApp.appearance = NSAppearance(named: dark ? .darkAqua : .aqua)
        showSettings()
        guard let w = setPanel, let v = w.contentView else { return }
        w.appearance = NSAppearance(named: dark ? .darkAqua : .aqua)
        w.setFrameOrigin(NSPoint(x: -10000, y: -10000))   // drawn, but off every screen
        v.layoutSubtreeIfNeeded(); v.display()
        if let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds) {
            v.cacheDisplay(in: v.bounds, to: rep)
            let img = NSImage(size: v.bounds.size)   // the window's own background under the view, as on screen
            img.lockFocus()
            w.appearance?.performAsCurrentDrawingAppearance { NSColor.windowBackgroundColor.setFill(); NSRect(origin: .zero, size: v.bounds.size).fill() }
            rep.draw(in: NSRect(origin: .zero, size: v.bounds.size))
            img.unlockFocus()
            if let t = img.tiffRepresentation, let b = NSBitmapImageRep(data: t) { try? b.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: path)) }
        }
    }

    /// `--panels-png DIR`: draw every panel (comment box with one and three picks, chip, notes list, the three cards, review, settings, permissions)
    /// in light and in dark, as DIR/<name>-light.png and DIR/<name>-dark.png, for the look check. No permission needed.
    @MainActor func renderPanels(to dir: String) {
        for look in ["light", "dark"] {
            let ap = NSAppearance(named: look == "dark" ? .darkAqua : .aqua)
            func snap<V: View>(_ name: String, window: Bool = false, _ view: V) {
                let back = window ? AnyView(Color(nsColor: .windowBackgroundColor)) : AnyView(Color(red: 0.55, green: 0.62, blue: 0.70))
                let v = NSHostingView(rootView: view.padding(window ? 0 : 16).background(back))
                let w = NSWindow(contentRect: NSRect(x: -10000, y: -10000, width: 500, height: 600), styleMask: [.borderless], backing: .buffered, defer: false)
                w.appearance = ap; w.contentView = v; w.setContentSize(v.fittingSize); w.orderFrontRegardless()
                v.layoutSubtreeIfNeeded(); v.display()
                if let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds) { v.cacheDisplay(in: v.bounds, to: rep); try? rep.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(dir)/\(name)-\(look).png")) }
                w.orderOut(nil)
            }
            let one = Model(); one.draftNames = ["Usage widget"]; one.draftText = "Put the percent signs on the left of the bars"
            snap("comment-one", CommentView(m: one, send: {}, cancel: {}))
            let three = Model(); three.draftNames = ["Report", "Budget.xlsx", "Notes.txt"]; three.pictureNote = "Screen Recording is off"; three.error = "Write a note first."
            snap("comment-three", CommentView(m: three, send: {}, cancel: {}))
            let chip = Model(); chip.waiting = 2; chip.seconds = 14; chip.status = StatusLine(glyph: "◐", word: "SENT", good: true)
            snap("chip", ChipView(m: chip, open: {}))
            let list = Model(); list.waiting = 1
            list.rows = [Row(id: "1", surface: "desktop", word: "WAITING", title: "Usage widget · Übersicht", text: "Put the percent signs on the left of the bars", queued: true),
                         Row(id: "2", surface: "desktop", word: "WORKING", title: "Card picture · Telic", text: "If you hover over the image it should show it bigger", queued: false),
                         Row(id: "3", surface: "desktop", word: "DONE", title: "Desktop file · Finder", text: "Telic should pick desktop files", queued: false)]
            snap("list", ListView(m: list, edit: { _ in }, delete: { _ in }, deleteAll: {}, sendNow: {}, close: {}))
            let sample = [
                CardItem(id: "1", kind: .reply, surface: "s", note: "n", text: "I'll make the widgets follow the screen size, so they stop overlapping on the laptop screen alone.", part: "Usage widget", app: "Übersicht", you: "the usage widgets are overlapping when my macbook is unplugged"),
                CardItem(id: "2", kind: .question, surface: "s", note: "n", text: "", choices: ["Below", "Left side"], question: "Move the Duet widget below the usage widget, or to the left side?", part: "Duet widget", app: "Übersicht"),
                CardItem(id: "3", kind: .done, surface: "s", note: "n", text: "The widgets now stack in one column when only the laptop screen is on.", part: "Usage widget", app: "Übersicht", you: "the usage widgets are overlapping"),
            ]
            let tails: [Edge?] = [.leading, .top, nil]
            snap("cards", VStack(spacing: 4) { ForEach(0..<3, id: \.self) { i in CardView(item: sample[i], box: { let b = TextBox(); b.tail = tails[i]; return b }(), reply: { _ in }, choose: { _ in }, dismiss: {}, mic: {}) } })
            let rm = ReviewModel(); rm.items = sample; rm.index = 1
            snap("review", ReviewView(m: rm, box: TextBox(), reply: { _, _ in }, dismiss: { _ in }, close: {}, moved: {}))
            let pm = PermissionModel(); pm.ax = true; pm.scr = false
            let sm = SettingsModel(); sm.key = "⌥C"; sm.engine = "superwhisper"; sm.dictKey = "⌥Space"; sm.look = look
            sm.apps = [AppRule(bundle_id: "com.apple.mail", name: "Mail", level: "off"), AppRule(bundle_id: "com.apple.Notes", name: "Notes", level: "name")]
            snap("settings", window: true, SettingsView(s: sm, p: pm, record: {}, reset: {}, changed: {}, permissions: {}))
            snap("permissions", window: true, PermissionView(p: pm, open: { _ in }, restart: {}, done: {}))
        }
    }

    /// `--hero-png DIR`: the README scene, steps 1 to 5, as DIR/hero-<step>-light.png and -dark.png. Sample data only.
    @MainActor func renderHero(to dir: String) {
        for look in ["light", "dark"] {
            for step in 1...5 {
                let part = URL(fileURLWithPath: "\(dir)/hero-part-\(look).png")
                let v = NSHostingView(rootView: HeroScene(step: step, shot: FileManager.default.fileExists(atPath: part.path) ? part : nil))
                let w = NSWindow(contentRect: NSRect(origin: CGPoint(x: -10000, y: -10000), size: HeroScene.size), styleMask: [.borderless], backing: .buffered, defer: false)
                w.appearance = NSAppearance(named: look == "dark" ? .darkAqua : .aqua); w.contentView = v; w.orderFrontRegardless()
                v.layoutSubtreeIfNeeded(); v.display()
                if let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds) { v.cacheDisplay(in: v.bounds, to: rep); try? rep.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(dir)/hero-\(step)-\(look).png"))
                    // Step 1 gives the cards their picture: the Book button with some room around it.
                    if step == 1, let cg = rep.cgImage, case let kx = CGFloat(rep.pixelsWide) / HeroScene.size.width, case let ky = CGFloat(rep.pixelsHigh) / HeroScene.size.height,
                       let crop = cg.cropping(to: CGRect(x: 214 * kx, y: 490 * ky, width: 180 * kx, height: 96 * ky)) {
                        try? NSBitmapImageRep(cgImage: crop).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(dir)/hero-part-\(look).png"))
                    } }
                w.orderOut(nil)
            }
        }
    }

    /// `--cards-png PATH`: draw a reply, a question and a done card, with sample words, into one PNG. For the look check.
    @MainActor func renderCards(to path: String, size: CardTextSize = .system) {
        var sample = [
            CardItem(id: "1", kind: .reply, surface: "s", note: "n", text: "I'll make the widgets follow the screen size, so they stop overlapping on the laptop screen alone.", part: "Usage widget", app: "Übersicht", you: "the usage widgets are overlapping when my macbook is unplugged"),
            CardItem(id: "2", kind: .question, surface: "s", note: "n", text: "", choices: ["Below", "Left side"], question: "Move the Duet widget below the usage widget, or to the left side?", part: "Duet widget", app: "Übersicht"),
            CardItem(id: "3", kind: .done, surface: "s", note: "n", text: "The widgets now stack in one column when only the laptop screen is on.", part: "Usage widget", app: "Übersicht", you: "the usage widgets are overlapping"),
        ]
        let tails: [Edge?] = [.leading, .top, nil]
        let shot = URL(fileURLWithPath: path).deletingLastPathComponent().appendingPathComponent("shot.png")   // a sample picture, if one sits next to the output
        if FileManager.default.fileExists(atPath: shot.path) { sample[0].shot = shot; sample[2].shot = shot }
        let v = NSHostingView(rootView: VStack(spacing: 4) { ForEach(0..<3, id: \.self) { i in CardView(item: sample[i], box: { let b = TextBox(); b.tail = tails[i]; return b }(), reply: { _ in }, choose: { _ in }, dismiss: {}, size: size) } }
            .padding(16).background(Color(red: 0.55, green: 0.62, blue: 0.70)))
        let w = NSWindow(contentRect: NSRect(x: -10000, y: -10000, width: 400, height: 600), styleMask: [.borderless], backing: .buffered, defer: false)
        w.appearance = NSAppearance(named: .darkAqua); w.contentView = v; w.setContentSize(v.fittingSize); w.orderFrontRegardless()
        v.layoutSubtreeIfNeeded(); v.display()
        if let rep = v.bitmapImageRepForCachingDisplay(in: v.bounds) { v.cacheDisplay(in: v.bounds, to: rep); try? rep.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: path)) }
        // The review list too, next to it: <path without .png>-review.png
        let rm = ReviewModel(); rm.items = sample; rm.index = 2
        let rv = NSHostingView(rootView: ReviewView(m: rm, box: TextBox(), reply: { _, _ in }, dismiss: { _ in }, close: {}, moved: {}, size: size).padding(16).background(Color(red: 0.55, green: 0.62, blue: 0.70)))
        w.contentView = rv; w.setContentSize(rv.fittingSize); rv.layoutSubtreeIfNeeded(); rv.display()
        let out = path.hasSuffix(".png") ? String(path.dropLast(4)) + "-review.png" : path + "-review.png"
        if let rep = rv.bitmapImageRepForCachingDisplay(in: rv.bounds) { rv.cacheDisplay(in: rv.bounds, to: rep); try? rep.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: out)) }
    }

    /// Test for the hover zoom: show one card with a picture, move the real pointer onto the picture, and say if the large panel is on screen.
    /// Prints HOVER-OK or HOVER-FAIL, then quits. `--hover-test FILE.png` (FILE is the sample picture).
    @MainActor func hoverTest(shot: URL, inReview: Bool = false, atEdge: Bool = false) {
        let box = TextBox()
        let item = CardItem(id: "hover", kind: .done, surface: "s", note: "n", text: "Test card.", part: "Test", app: "Test", shot: shot)
        let p = CardPanel(contentRect: NSRect(x: 0, y: 0, width: 320, height: 120), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = true; p.floatAbove(level: Levels.card)
        let zoom: (NSImage?) -> Void = { [weak self, weak p] img in self?.zoomPicture(img, beside: p) }
        let host: NSHostingView<AnyView>
        if inReview {   // the review list: the panel the person sees for changes whose app is closed
            let rm = ReviewModel(); rm.items = [item]
            host = NSHostingView(rootView: AnyView(ReviewView(m: rm, box: box, reply: { _, _ in }, dismiss: { _ in }, close: {}, moved: {}, size: cardSize, zoom: zoom)))
        } else {
            host = NSHostingView(rootView: AnyView(CardView(item: item, box: box, reply: { _ in }, choose: { _ in }, dismiss: {}, size: cardSize, zoom: zoom)))
        }
        p.contentView = host; p.setContentSize(host.fittingSize)
        p.setFrameOrigin(NSPoint(x: atEdge ? 0 : 900, y: 300)); p.orderFrontRegardless()
        func spot(_ v: NSView) -> NSView? { v.className.contains("HoverSpot") ? v : v.subviews.lazy.compactMap(spot).first }
        DispatchQueue.main.asyncAfter(deadline: .now() + 1) { [weak self] in
            guard let self, let hs = spot(host) else { print("HOVER-FAIL no picture spot in the card"); NSApp.terminate(nil); return }
            let r = hs.convert(hs.bounds, to: nil), scr = p.convertToScreen(r)
            let h = NSScreen.screens[0].frame.height
            let at = CGPoint(x: scr.midX, y: h - scr.midY)   // CG space: top-left origin
            for dx in [-30.0, -10.0, 0.0] {   // approach from outside, as a hand does
                CGEvent(mouseEventSource: nil, mouseType: .mouseMoved, mouseCursorPosition: CGPoint(x: at.x + dx, y: at.y), mouseButton: .left)?.post(tap: .cghidEventTap)
                Thread.sleep(forTimeInterval: 0.05)
            }
            DispatchQueue.main.asyncAfter(deadline: .now() + 1) { [weak self] in
                let on = self?.zoomPanel?.isVisible ?? false
                let zf = self?.zoomPanel?.frame ?? .zero, cf = p.frame   // it must sit wholly on screen, left of the card unless the edge is in the way
                let ok = on && zf.width > 100 && NSScreen.screens.contains { $0.visibleFrame.contains(zf) } && (zf.maxX <= cf.minX || zf.minX >= cf.maxX)
                print(ok ? "HOVER-OK left=\(zf.maxX <= cf.minX) zoom=\(zf) card=\(cf)" : "HOVER-FAIL panel visible=\(on) zoom=\(zf) pointer=\(NSEvent.mouseLocation) wanted=\(at)")
                NSApp.terminate(nil)
            }
        }
    }

    /// Click the key button, then press the new key. The global key is off while Telic listens, so the old key can be pressed too.
    func recordKey() {
        if keyMon != nil { stopRecording(); return }
        setModel.recording = true; setModel.problem = nil
        hotkey.unregister()
        keyMon = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] e in
            guard let self else { return e }
            if e.keyCode == 53 { self.stopRecording(); return nil }   // Esc
            let f = e.modifierFlags
            if let k = PointKey.pressed(keyCode: e.keyCode, ctrl: f.contains(.control), alt: f.contains(.option), shift: f.contains(.shift), cmd: f.contains(.command)) {
                do { try SharedSettings.setPointKey(k.text) } catch { self.setModel.problem = "Not saved: \(error.localizedDescription)" }
                self.stopRecording()
            } else {
                self.setModel.problem = "Use Control, Option or Command with a letter or digit, or F1 to F12."
            }
            return nil
        }
    }

    func stopRecording() {
        if let m = keyMon { NSEvent.removeMonitor(m); keyMon = nil }
        setModel.recording = false
        keyRaw = .none; applyKey()        // register the key again: the new one, or the old one after Esc
        if let p = keyProblem { setModel.problem = p }
    }

    /// Click the Dictation key button, then press the key the dictation app listens for. Any key with a modifier, or F1 to F12.
    private var dictMon: Any?
    func recordDictKey() {
        if let m = dictMon { NSEvent.removeMonitor(m); dictMon = nil; setModel.recordingDict = false; return }
        setModel.recordingDict = true; setModel.problem = nil
        dictMon = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] e in
            guard let self else { return e }
            let f = e.modifierFlags
            if e.keyCode != 53, let k = PointKey.pressed(keyCode: e.keyCode, ctrl: f.contains(.control), alt: f.contains(.option), shift: f.contains(.shift), cmd: f.contains(.command)) {
                self.settings.dictation_key = k.text; self.setModel.dictKey = k.symbols
                do { try self.settings.save(self.store.settingsURL); self.refreshCardsForMic() } catch { self.setModel.problem = "Not saved: \(error.localizedDescription)" }
            } else if e.keyCode != 53 { self.setModel.problem = "Use Control, Option or Command with a letter or digit, or F1 to F12." ; return nil }
            if let m = self.dictMon { NSEvent.removeMonitor(m); self.dictMon = nil }
            self.setModel.recordingDict = false
            return nil
        }
    }
    private func refreshCardsForMic() {
        for (_, c) in cards { c.panel.orderOut(nil) }
        cards = [:]; dragged = []; placed = [:]; refresh()
    }

    /// The mic button: the card takes the keyboard, then Telic presses the dictation app's key. The app types into the focused reply box.
    private func mic(from card: NSPanel?) {
        guard let raw = settings.dictation_key, let k = PointKey.parse(raw), let code = k.keyCode else { return }
        card?.makeKey()
        var flags: CGEventFlags = []
        if k.ctrl { flags.insert(.maskControl) }; if k.alt { flags.insert(.maskAlternate) }; if k.shift { flags.insert(.maskShift) }; if k.cmd { flags.insert(.maskCommand) }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) {
            for down in [true, false] {
                let e = CGEvent(keyboardEventSource: nil, virtualKey: CGKeyCode(code), keyDown: down)
                e?.flags = flags; e?.post(tap: .cghidEventTap)
            }
        }
    }

    /// Default: Option+C everywhere (the shared key and this app's own point_key are cleared).
    func resetKey() {
        if keyMon != nil { stopRecording() }
        settings.point_key = nil
        do { try SharedSettings.setPointKey(nil); try settings.save(store.settingsURL); setModel.problem = nil } catch { setModel.problem = "Not saved: \(error.localizedDescription)" }
        keyRaw = .none; applyKey()
    }

    /// Quit and open again: macOS gives Screen Recording only to a fresh start.
    static func restart() {
        let p = Process(); p.executableURL = URL(fileURLWithPath: "/bin/sh")
        p.arguments = ["-c", "sleep 1; /usr/bin/open \"$0\"", Bundle.main.bundlePath]
        try? p.run(); NSApp.terminate(nil)
    }

    func settingsChanged() {
        settings.debounce_seconds = setModel.wait; settings.picture = setModel.picture; settings.text_excerpt = setModel.excerpt
        let engineChanged = (settings.dictation_engine ?? "") != setModel.engine
        settings.dictation_engine = setModel.engine.isEmpty ? nil : setModel.engine
        let sizeChanged = cardSize != setModel.cardText || engineChanged
        settings.card_text = setModel.cardText == .system ? nil : setModel.cardText.rawValue
        settings.app_default = setModel.appDefault == .full ? nil : setModel.appDefault.rawValue
        if (settings.appearance ?? "") != setModel.look { settings.appearance = setModel.look.isEmpty ? nil : setModel.look; applyLook() }
        do { try settings.save(store.settingsURL) } catch { setModel.problem = "Not saved: \(error.localizedDescription)" }
        wait = Wait(seconds: settings.wait)
        if sizeChanged {   // open cards are drawn again at the new size
            for (_, c) in cards { c.panel.orderOut(nil) }
            cards = [:]; dragged = []; placed = [:]
            reviewPanel?.orderOut(nil); reviewPanel = nil; reviewPlaced = nil; reviewDragged = false
            refresh()
        }
    }

    // MARK: point mode

    func togglePoint() { pointMode ? exitPoint() : enterPoint() }

    /// The Point key. If the app in front shows a Telic page, the key works that page's own Point button. Else it is the whole screen.
    /// The menu's "Point on the screen" is always the whole screen.
    func pointKey() {
        if pointMode { exitPoint(); return }
        guard !seeking else { return }   // the first press still looks
        guard AXHit.trusted(), let front = PagePicker.front() else { enterPoint(); return }
        seeking = true
        seekPage(front.processIdentifier, until: Date().addingTimeInterval(0.6), opened: false) { [weak self] took in
            self?.seeking = false
            if !took { self?.enterPoint() } else if !front.isActive { front.activate() }   // its Esc and its keys must work
        }
    }

    /// Looks again for up to 0.6 s only while a page builds its tree or its closed block opens. Other apps get one look.
    func seekPage(_ pid: pid_t, until end: Date, opened: Bool, done: @escaping (Bool) -> Void) {
        var opened = opened, again = opened
        switch PagePicker.look(in: pid) {
        case .ready(let b): done(PagePicker.press(b)); return
        case .typing: done(true); return
        case .closed(let b):
            if !opened { opened = PagePicker.press(b) }
            again = opened
        case .building: again = true
        case .none: break
        }
        guard again, Date() < end else { done(false); return }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.05) { [weak self] in self?.seekPage(pid, until: end, opened: opened, done: done) }
    }

    func enterPoint(demo: Bool = false) {
        guard !pointMode else { return }
        if !demo && !AXHit.trusted() { showPermissions(); return }
        pointMode = true; flash = nil
        let sound = NSScreen.screens
        overlays = sound.map { s in
            let p = OverlayPanel(contentRect: s.frame, styleMask: [.borderless], backing: .buffered, defer: false)
            p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = false
            p.floatAbove(level: Levels.overlay)
            let v = OverlayView(screen: s); v.delegate = self
            p.contentView = v
            p.setAccessibilityLabel("Telic point mode. Click a part. Drag a frame to pick one whole area. Shift adds more. Escape leaves.")
            p.setFrame(s.frame, display: true)
            p.orderFrontRegardless()
            return p
        }
        NSApp.activate(ignoringOtherApps: true)
        let here = NSEvent.mouseLocation
        let key = overlays.first { $0.frame.contains(here) } ?? overlays.first
        key?.makeKeyAndOrderFront(nil)
        model.pictureNote = Shot.allowed() ? nil : "Screen Recording is off, so a note goes with no picture."
    }

    func exitPoint() {
        pointMode = false
        overlays.forEach { $0.orderOut(nil) }; overlays = []
        closeComment(); draft = []; draftRects = []; pictures = [:]; editing = nil
        wait.restart(now: Date())     // the full wait starts again when the person leaves this view
    }

    func overlayEscape() {
        if commentPanel?.isVisible == true { cancelComment() } else { exitPoint() }
    }

    func overlayClick(cg: CGPoint, additive: Bool) {
        blocked = nil
        // No app names a part here (a canvas, a game, a widget with no labels): pick the spot by its picture instead.
        let named = AXHit.element(at: cg).flatMap { AXHit.describe($0, allowValue: settings.text_excerpt != false) }.flatMap(makePart)
        let disp = currentDisplays().first { $0.frame.contains(Double(cg.x), Double(cg.y)) }
        guard let part = named ?? disp.flatMap({ makePart(AXHit.spot(at: cg, in: $0.frame)) }) else {
            say(blocked.map { "⊘ Telic is off for \($0). Change it in Settings > Apps." } ?? "✖ Nothing there to pick. Try the part next to it."); return
        }
        add([part], additive: additive)
    }

    /// A drag picks the whole area as one part (a widget, a panel, a group of buttons), with its picture.
    /// The part's text names the parts inside it, so the worker can read what the area holds.
    func overlayFrame(cg frame: Rect, additive: Bool) {
        blocked = nil
        if frame.w < 24, frame.h < 24 { overlayClick(cg: CGPoint(x: frame.x + frame.w / 2, y: frame.y + frame.h / 2), additive: additive); return }
        let cols = max(2, min(14, Int(frame.w / 20))), rows = max(2, min(14, Int(frame.h / 20)))
        var els: [AXUIElement] = []
        for r in 0..<rows { for c in 0..<cols {
            let p = CGPoint(x: frame.x + frame.w * (Double(c) + 0.5) / Double(cols), y: frame.y + frame.h * (Double(r) + 0.5) / Double(rows))
            if let e = AXHit.element(at: p), !els.contains(where: { CFEqual($0, e) }) { els.append(e) }
        } }
        var names: [String] = [], inside: [(AXUIElement, AXHit.Draft)] = [], owners: [pid_t: Int] = [:]
        for e in els.prefix(80) {
            guard let f = AXHit.frame(e), let inter = frame.intersection(f), inter.w * inter.h >= 0.5 * f.w * f.h,
                  var d = AXHit.describe(e, allowValue: settings.text_excerpt != false) else { continue }
            let level = settings.access(d.bundle)
            if level == .off { blocked = d.app; continue }   // an app that is off adds nothing, not even a name
            if level < .text { d.value = nil }
            inside.append((e, d))
            owners[AXHit.pid(e), default: 0] += 1
            let label = [d.value, d.title, d.desc].compactMap { $0 }.first { !$0.isEmpty }
            if let l = label, !names.contains(l) { names.append(l) }
        }
        // A frame around exactly one part (a desktop file with its name, one button) picks that part, as a click on it would.
        if inside.count == 1 || (names.count == 1 && inside.count <= 3),
           let big = inside.max(by: { $0.1.frame.w * $0.1.frame.h < $1.1.frame.w * $1.1.frame.h }), let one = makePart(big.1) {
            add([one], additive: additive); return
        }
        let holds = names.isEmpty ? "" : "Holds: " + names.joined(separator: "; ")
        let owner = owners.max { $0.value < $1.value }?.key
        guard let part = makePart(AXHit.area(frame, holds: Limits.trim(holds, Limits.excerptChars), owner: owner)) else {
            say(blocked.map { "⊘ Telic is off for \($0). Change it in Settings > Apps." } ?? "✖ Nothing picked: drag inside one display."); return
        }
        add([part], additive: additive)
    }

    private func say(_ s: String) {
        flash = s; overlays.forEach { $0.contentView?.needsDisplay = true }
        DispatchQueue.main.asyncAfter(deadline: .now() + 3) { [weak self] in self?.flash = nil; self?.overlays.forEach { $0.contentView?.needsDisplay = true } }
    }

    func makePart(_ d: AXHit.Draft) -> Part? {
        var d = d
        let level = settings.access(d.bundle)
        if level == .off { blocked = d.app; return nil }
        if level < .text, d.role != "AXArea" { d.value = nil }
        let displays = currentDisplays()
        guard let disp = Place.display(for: d.frame, in: displays) else { return nil }
        let surface = routes.surface(bundle: d.bundle, app: d.app, title: d.window, url: d.url)
        let (name, kind) = AXHit.plainName(d)
        let box = Place.localBox(d.frame, on: disp)
        let excerpt = d.role == "AXScreenSpot" ? (level == .full ? "Picture only: no app names a part at this spot. If the picture is not clear, ask the person what it shows."
                                                                 : "No app names a part at this spot, and \(d.app) allows no picture. Ask the person what it shows.")
            : d.role == "AXArea" ? (d.value ?? "A whole area, picture only: no app names a part inside it.")
            : level < .text ? nil
            : [d.value, d.title, d.desc].compactMap { $0 }.map { Limits.trim($0, Limits.excerptChars) }.first { !$0.isEmpty }
        return Part(id: AXPath.partID(bundle: d.bundle, steps: d.steps), name: name, kind: kind, surface: surface,
                    location: Limits.trim(d.window.isEmpty ? d.app : "\(d.app): \(d.window)", 120), box: box,
                    selector: AXPath.selector(bundle: d.bundle, steps: d.steps),
                    state: PartState(app: d.app, bundle_id: d.bundle, window: Limits.trim(d.window, 120), role: d.role, subrole: d.subrole,
                                     description: d.desc.map { Limits.trim($0, 120) }.flatMap { $0.isEmpty ? nil : $0 }, display: DisplayRef(index: disp.index, origin: Origin(x: disp.frame.x, y: disp.frame.y), scale: disp.scale),
                                     url: d.url.map { Limits.trim($0, 300) }),
                    text: excerpt)
    }

    /// A picture goes with a part only if the picture switch is on and its app is at Full.
    func wantsPicture(_ p: Part) -> Bool { settings.picture != false && settings.access(p.state?.bundle_id) == .full }

    /// `--access-check`: runs the real pick code (makePart, wantsPicture) on a sample part at each level. In memory only: settings.json is not touched.
    /// `--break` expects the wrong result for Name only, to prove the check can fail. Returns the number of failures.
    func accessCheck(breakIt: Bool) -> Int {
        let saved = settings
        defer { settings = saved }
        let disp = currentDisplays().first!.frame
        let d = AXHit.Draft(steps: [AXStep(role: "AXButton", index: 0, title: "Book")], bundle: "test.trip", app: "Trip Planner", window: "Lisbon",
                            role: "AXButton", subrole: nil, title: "Book", desc: nil, value: "SECRET-TEXT", url: nil,
                            frame: Rect(x: disp.x + 40, y: disp.y + 40, w: 80, h: 30))
        var fails = 0
        func check(_ what: String, _ ok: Bool) { print(ok ? "PASS" : "FAIL", what); if !ok { fails += 1 } }
        for level in AppAccess.allCases {
            settings = Settings(); settings.setAccess(level, bundle: "test.trip", name: "Trip Planner"); blocked = nil
            let p = makePart(d)
            switch level {
            case .off: check("off: no part, refused for Trip Planner", p == nil && blocked == "Trip Planner")
            case .name: check("name: part named, no text, no picture", p != nil && (breakIt ? p?.text == "SECRET-TEXT" : p?.text == nil) && p.map(wantsPicture) == false)
            case .text: check("text: text kept, no picture", p?.text == "SECRET-TEXT" && p.map(wantsPicture) == false)
            case .full: check("full: text and picture", p?.text == "SECRET-TEXT" && p.map(wantsPicture) == true)
            }
        }
        settings = Settings(); settings.app_default = "off"
        check("default off: an app with no rule is refused", makePart(d) == nil)
        settings = Settings(); settings.setAccess(.full, bundle: "test.trip", name: "Trip Planner"); settings.picture = false
        check("picture switch off beats Full", makePart(d).map(wantsPicture) == false)
        var spot = d; spot.role = "AXScreenSpot"; spot.value = nil
        settings = Settings(); settings.setAccess(.name, bundle: "test.trip", name: "Trip Planner")
        check("spot at Name only says no picture", makePart(spot)?.text?.contains("allows no picture") == true)
        print(fails == 0 ? "ACCESS CHECK PASS" : "ACCESS CHECK FAIL (\(fails))")
        return fails
    }

    /// Set one app's level (nil: the app follows the default again), save, and show it in Settings.
    func setAccess(_ level: AppAccess?, bundle: String, name: String) {
        settings.setAccess(level, bundle: bundle, name: name)
        do { try settings.save(store.settingsURL) } catch { setModel.problem = "Not saved: \(error.localizedDescription)" }
        setModel.apps = settings.app_rules ?? []
    }

    /// Apps a person can add a rule for: the running apps with a window, not Telic itself.
    static func runningApps() -> [(bundle: String, name: String)] {
        let me = Bundle.main.bundleIdentifier
        let apps = NSWorkspace.shared.runningApplications.filter { $0.activationPolicy == .regular }
            .compactMap { a in a.bundleIdentifier.flatMap { $0 == me ? nil : ($0, a.localizedName ?? $0) } }
        return Dictionary(apps, uniquingKeysWith: { a, _ in a }).map { (bundle: $0.key, name: $0.value) }
            .sorted { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
    }

    func currentDisplays() -> [Display] {
        Display.fromAppKit(frames: NSScreen.screens.map { Rect(x: $0.frame.minX, y: $0.frame.minY, w: $0.frame.width, h: $0.frame.height) },
                           scales: NSScreen.screens.map { Double($0.backingScaleFactor) }, primaryHeight: primaryHeight)
    }

    private func displayID(_ index: Int) -> CGDirectDisplayID? {
        guard NSScreen.screens.indices.contains(index) else { return nil }
        return (NSScreen.screens[index].deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value
    }

    private func cgRect(of p: Part) -> Rect {
        let o = p.state?.display.origin ?? Origin(x: 0, y: 0)
        return Place.cgRect(from: p.box, displayOrigin: (o.x, o.y))
    }

    func add(_ parts: [Part], additive: Bool) {
        if !additive { draft = []; draftRects = []; pictures = [:] }
        // Shift on a part that is picked already takes it out again.
        if additive, parts.count == 1, let i = draft.firstIndex(where: { $0.id == parts[0].id }) { removePick(i); return }
        for p in parts where !draft.contains(where: { $0.id == p.id }) && draft.count < Limits.maxParts {
            draft.append(p); draftRects.append(cgRect(of: p))
            if wantsPicture(p), let st = p.state, let id = displayID(st.display.index) {
                let b = cgRect(of: p), disp = currentDisplays()[st.display.index]
                // A small part gets some room around it in the picture, so the worker sees where it sits.
                let pw = max(b.w, 220), ph = max(b.h, 140), r = Rect(x: b.x + b.w / 2 - pw / 2, y: b.y + b.h / 2 - ph / 2, w: pw, h: ph)
                Task { [weak self] in
                    let (png, why) = await Shot.crop(r, displayID: id, displayFrame: disp.frame, scale: disp.scale)
                    await MainActor.run {
                        if let png = png { self?.pictures[p.id] = png } else { self?.model.pictureNote = why }
                        self?.model.objectWillChange.send()
                    }
                }
            }
        }
        overlays.forEach { $0.contentView?.needsDisplay = true }
        editing = nil
        model.editing = false; model.draftText = additive ? model.draftText : ""; model.error = nil
        showComment()
    }

    // MARK: the comment box

    func showComment() {
        model.draftNames = draft.map { $0.name }
        if commentPanel == nil {
            let p = CommentPanel(contentRect: NSRect(x: 0, y: 0, width: 340, height: 190), styleMask: [.borderless], backing: .buffered, defer: false)
            p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = true; p.floatAbove(level: Levels.comment)
            p.onCancel = { [weak self] in self?.cancelComment() }
            let host = NSHostingView(rootView: CommentView(m: model, send: { [weak self] in self?.sendDraft() }, cancel: { [weak self] in self?.cancelComment() },
                                                       remove: { [weak self] i in self?.removePick(i) }))
            p.contentView = host
            commentPanel = p
        }
        guard let p = commentPanel, let host = p.contentView else { return }
        p.setContentSize(host.fittingSize)
        if let first = draftRects.first {
            let all = draftRects.dropFirst().reduce(first) { a, b in
                let x = min(a.x, b.x), y = min(a.y, b.y); return Rect(x: x, y: y, w: max(a.x + a.w, b.x + b.w) - x, h: max(a.y + a.h, b.y + b.h) - y) }
            p.setFrameOrigin(place(size: p.frame.size, near: all))
        }
        p.makeKeyAndOrderFront(nil)
    }

    /// Below the part if there is room, else above it; always inside the display's visible area.
    func place(size: NSSize, near cg: Rect) -> NSPoint {
        let ak = Flip.rect(cg, primaryHeight: primaryHeight)
        let screen = NSScreen.screens.first { $0.frame.contains(NSPoint(x: ak.midX, y: ak.midY)) } ?? NSScreen.main ?? NSScreen.screens[0]
        let v = screen.visibleFrame
        // Beside the parts first (right, then left), so the box does not cover the next part a person shift-clicks.
        var x = ak.x + ak.w + 12, y = ak.y + ak.h - size.height
        if x + size.width > v.maxX - 8 { x = ak.x - size.width - 12 }
        if x >= v.minX + 8 { return NSPoint(x: x, y: min(max(y, v.minY + 8), v.maxY - size.height - 8)) }
        x = ak.x; y = ak.y - size.height - 10                     // no room beside: below
        if y < v.minY {
            y = ak.y + ak.h + 10                                  // not below: above
            if y + size.height > v.maxY { x = ak.x + 12; y = ak.y + ak.h - size.height - 12 }   // not above either: inside the part, at its top left
        }
        x = min(max(x, v.minX + 8), v.maxX - size.width - 8)
        y = min(max(y, v.minY + 8), v.maxY - size.height - 8)
        return NSPoint(x: x, y: y)
    }

    /// Take one pick out of the note (its ✕ in the comment box, or Shift-click on it again). The last one out closes the box.
    func removePick(_ i: Int) {
        guard draft.indices.contains(i) else { return }
        pictures[draft[i].id] = nil
        draft.remove(at: i); draftRects.remove(at: i)
        overlays.forEach { $0.contentView?.needsDisplay = true }
        if draft.isEmpty { cancelComment() } else { showComment() }
    }

    func closeComment() { commentPanel?.orderOut(nil) }

    func cancelComment() {
        closeComment(); draft = []; draftRects = []; pictures = [:]; editing = nil
        overlays.forEach { $0.contentView?.needsDisplay = true }
        if !pointMode { wait.restart(now: Date()) }
    }

    func sendDraft() {
        let text = model.draftText.trimmingCharacters(in: .whitespacesAndNewlines)
        if let e = editing {                      // edit a waiting note: only its words change
            var q = queues[e.surface] ?? []
            guard let i = q.firstIndex(where: { $0.id == e.id }) else { model.error = "That note is gone."; return }
            if text.isEmpty { model.error = "Write a few words first."; return }
            if text.count > Limits.textChars { model.error = "\(Limits.textChars) characters at most. Your words are kept."; return }
            q[i].text = text
            saveQueue(e.surface, q)
            editing = nil; model.editing = false; closeComment(); wait.restart(now: Date()); refresh(); return
        }
        guard !draft.isEmpty else { model.error = "Pick a part first."; return }
        if text.isEmpty { model.error = "Write a few words first."; return }
        if text.count > Limits.textChars { model.error = "\(Limits.textChars) characters at most. Your words are kept."; return }
        let surface = draft[0].surface
        var note = Note(text: text, parts: draft.map { var p = $0; p.surface = surface; return p })
        // Pictures go next to the notes, named by the note id. A failed write drops the picture, not the note.
        for (i, p) in draft.enumerated() {
            guard let png = pictures[p.id] else { continue }
            let name = "\(note.id)-\(i).png"
            do { try writeAtomic(png, to: store.shotURL(surface, name: name)); note.parts[i].state?.picture = "shots/\(name)" } catch { model.pictureNote = "A picture was not saved: \(error.localizedDescription)" }
        }
        let problems = Limits.problems(note)
        if let first = problems.first { model.error = first; return }
        var q = queues[surface] ?? []; q.append(note)
        do { try store.saveQueue(surface, q) } catch { model.error = "The note was not saved: \(error.localizedDescription). Your words are kept."; return }
        queues[surface] = q
        model.draftText = ""; model.error = nil
        exitPoint()                              // Send ends point mode; exitPoint also starts the wait again
        refresh()
    }

    // MARK: the wait, the send, the wake

    private var busy: Bool { pointMode || commentPanel?.isVisible == true || listPanel?.isVisible == true || editing != nil }

    func tick() {
        let count = queues.values.reduce(0) { $0 + $1.count }
        switch wait.tick(now: Date(), count: count, busy: busy) {
        case .idle: model.waiting = 0; model.seconds = nil; model.paused = false
        case .paused: model.waiting = count; model.seconds = nil; model.paused = true
        case .counting(let s): model.waiting = count; model.seconds = s; model.paused = false
        case .fire: sendAll()
        }
        if model.status != nil, Date() > statusUntil, count == 0 { model.status = nil }
        let m = Self.modified(store.routesURL)
        if m != routesStamp { routes = Routes.load(store.routesURL); routesStamp = m }   // a new route line works within a second
        applyKey()   // a new key in any Telic page's Settings takes effect here within a second
        let ax = AXHit.trusted(), scr = Shot.allowed()
        if perm.ax != ax { perm.ax = ax }; if perm.scr != scr { perm.scr = scr }
        if permAuto && ax && scr { permAuto = false; permPanel?.close() }
        refresh()
        updateChip()
    }

    func sendAll() {
        var notes = 0
        for (surface, q) in queues where !q.isEmpty {
            do {
                let r = try store.send(surface)
                queues[surface] = store.queue(surface)
                notes += r.sent
                if r.sent > 0 { wake(surface: surface, count: r.sent) }
                if let p = r.problems.first { setStatus("✖", "\(p)", good: false, seconds: 10) }
            } catch { setStatus("✖", "Not sent: \(error.localizedDescription). The notes are kept.", good: false, seconds: 10) }
        }
        if notes > 0 { setStatus("◐", "sent", good: true, seconds: 8) }
        refresh()
    }

    func setStatus(_ g: String, _ w: String, good: Bool, seconds: Double) {
        model.status = StatusLine(glyph: g, word: w, good: good); statusUntil = Date().addingTimeInterval(seconds)
    }

    func saveQueue(_ surface: String, _ q: [Note]) {
        do { try store.saveQueue(surface, q); queues[surface] = q } catch { setStatus("✖", "Not saved: \(error.localizedDescription)", good: false, seconds: 10) }
    }

    /// The server path: settings, the TELIC_KIT variable, or the app's own place inside the kit (the repo layout).
    func serverPath() -> String? {
        var dirs: [String] = []
        if let k = settings.kit_dir { dirs.append((k as NSString).expandingTildeInPath) }
        if let k = ProcessInfo.processInfo.environment["TELIC_KIT"] { dirs.append(k) }
        var u = URL(fileURLWithPath: CommandLine.arguments[0]).resolvingSymlinksInPath()
        for _ in 0..<10 { u = u.deletingLastPathComponent(); dirs.append(u.path) }
        // The installed Telic plugin: an app copied to ~/Applications sits outside the kit, so look there too (newest first).
        let cache = NSHomeDirectory() + "/.claude/plugins/cache/telic/telic"
        let vers = ((try? FileManager.default.contentsOfDirectory(atPath: cache)) ?? []).sorted { $0.compare($1, options: .numeric) == .orderedDescending }
        dirs += vers.map { cache + "/" + $0 }
        return dirs.map { $0 + "/mcp/server.py" }.first { FileManager.default.fileExists(atPath: $0) }
    }

    /// Ring the surface's worker: the same wake path as the MCP tool (mcp/server.py --wake). A count only, never note text.
    func wake(surface: String, count: Int) {
        if ProcessInfo.processInfo.environment["TELIC_NO_WAKE"] != nil { setStatus("✖", "not rung (wake is off)", good: false, seconds: 8); return }
        guard let server = serverPath() else {
            setStatus("✖", "not rung: no kit folder. Set kit_dir in settings.json", good: false, seconds: 12); return
        }
        DispatchQueue.global().async { [weak self] in
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/env")
            p.arguments = ["python3", server, "--wake", surface, "--count", String(count)]
            var env = ProcessInfo.processInfo.environment
            env["PATH"] = ["/opt/homebrew/bin", "/usr/local/bin", NSHomeDirectory() + "/.local/bin", "/usr/bin", "/bin", env["PATH"] ?? ""].joined(separator: ":")
            p.environment = env
            let out = Pipe(); p.standardOutput = out; p.standardError = Pipe()
            var result = "not rung"
            do {
                try p.run()
                DispatchQueue.global().asyncAfter(deadline: .now() + 90) { if p.isRunning { p.terminate() } }
                p.waitUntilExit()
                let text = String(data: out.fileHandleForReading.readDataToEndOfFile(), encoding: .utf8) ?? ""
                if p.terminationStatus == 0 { result = "" } else if let r = text.range(of: #""error": ?"([^"]*)""#, options: .regularExpression) { result = "not rung: " + String(text[r].dropFirst(9).dropLast()) } else { result = "not rung (exit \(p.terminationStatus))" }
            } catch { result = "not rung: \(error.localizedDescription)" }
            DispatchQueue.main.async { self?.setStatus(result.isEmpty ? "✔" : "✖", result.isEmpty ? "rung" : String(result.prefix(90)), good: result.isEmpty, seconds: result.isEmpty ? 8 : 20) }
        }
    }

    // MARK: the chip and the notes list

    func updateChip() {
        let show = model.waiting > 0 || model.status != nil
        if chipPanel == nil {
            let p = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 160, height: 32), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
            p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = true; p.floatAbove(level: Levels.card)
            p.contentView = NSHostingView(rootView: ChipView(m: model, open: { [weak self] in self?.toggleList() }))
            chipPanel = p
        }
        guard let p = chipPanel, let host = p.contentView else { return }
        if show {
            p.setContentSize(host.fittingSize)
            let v = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
            p.setFrameOrigin(NSPoint(x: v.midX - p.frame.width / 2, y: v.minY + 16))
            p.orderFrontRegardless()
        } else { p.orderOut(nil) }
    }

    func toggleList() {
        if listPanel?.isVisible == true { listPanel?.orderOut(nil); wait.restart(now: Date()); return }
        if listPanel == nil {
            let p = ListPanel(contentRect: NSRect(x: 0, y: 0, width: 380, height: 200), styleMask: [.borderless], backing: .buffered, defer: false)
            p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = true; p.floatAbove(level: Levels.comment)
            p.onCancel = { [weak self] in self?.toggleList() }
            p.contentView = NSHostingView(rootView: ListView(m: model, edit: { [weak self] r in self?.editNote(r) }, delete: { [weak self] r in self?.deleteNote(r) },
                                                             deleteAll: { [weak self] in self?.deleteAll() }, sendNow: { [weak self] in self?.sendAll() },
                                                             close: { [weak self] in self?.toggleList() }))
            listPanel = p
        }
        guard let p = listPanel, let host = p.contentView else { return }
        refresh()
        p.setContentSize(host.fittingSize)
        let v = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
        p.setFrameOrigin(NSPoint(x: v.midX - p.frame.width / 2, y: v.minY + 60))
        NSApp.activate(ignoringOtherApps: true)
        p.makeKeyAndOrderFront(nil)
    }

    func editNote(_ r: Row) {
        guard let n = queues[r.surface]?.first(where: { $0.id == r.id }) else { return }
        editing = (r.surface, r.id); model.editing = true; model.draftText = n.text; model.error = nil
        model.draftNames = n.parts.map { $0.name }
        listPanel?.orderOut(nil)
        showComment()
        if let first = n.parts.first { commentPanel?.setFrameOrigin(place(size: commentPanel!.frame.size, near: cgRect(of: first))) }
    }

    func deleteNote(_ r: Row) {
        guard var q = queues[r.surface] else { return }
        if let n = q.first(where: { $0.id == r.id }) { removePictures(r.surface, n) }
        q.removeAll { $0.id == r.id }
        saveQueue(r.surface, q); refresh()
    }

    func deleteAll() {
        for (s, q) in queues { q.forEach { removePictures(s, $0) }; saveQueue(s, []) }
        refresh()
    }

    private func removePictures(_ surface: String, _ n: Note) {
        for p in n.parts { if let pic = p.state?.picture { try? FileManager.default.removeItem(at: store.dir(surface).appendingPathComponent(pic)) } }
    }

    // MARK: what comes back: the list rows and the cards

    func refresh() {
        var rows: [Row] = []
        var cardItems: [CardItem] = []
        var state = store.appState()
        let seen = Set(state.seen)
        for surface in Set(store.surfaces()).union(queues.keys).sorted() {
            let ledger = store.ledger(surface)
            for n in queues[surface] ?? [] {
                rows.append(Row(id: n.id, surface: surface, word: "WAIT", title: n.parts.first?.name ?? "", text: n.text, queued: true))
            }
            let sent = store.sent(surface)
            func about(_ id: String) -> (part: String, app: String, you: String, shot: URL?) {
                guard let n = sent.first(where: { $0.id == id }) else { return ("", "", "", nil) }
                let p = n.parts.first
                return (p?.name ?? "", p?.state?.app ?? "", n.text, p?.state?.picture.map { store.dir(surface).appendingPathComponent($0) })
            }
            func card(_ c: CardItem) -> CardItem { var c = c; (c.part, c.app, c.you, c.shot) = about(c.note); return c }
            for n in sent.suffix(30) {
                let row = ledger[n.id]
                let word = Store.stateWord(queued: false, row: row)
                rows.append(Row(id: n.id, surface: surface, word: word, title: n.parts.first?.name ?? "", text: n.text, queued: false))
                // an agent message the person has not seen
                let msgs = store.thread(surface, note: n.id)
                // On a DONE note the done card says it: no second card for the same words.
                let doneCard = word == "DONE" && !seen.contains("d:\(surface)/\(n.id)")
                if let last = msgs.last(where: { $0.from == "agent" }), !doneCard, !seen.contains("m:\(surface)/\(n.id)/\(last.id)") {
                    cardItems.append(card(CardItem(id: "m:\(surface)/\(n.id)/\(last.id)", kind: .reply, surface: surface, note: n.id, text: last.text, word: word)))
                }
                if word == "DONE", !seen.contains("d:\(surface)/\(n.id)") {
                    let said = msgs.last(where: { $0.from == "agent" })?.text
                    cardItems.append(card(CardItem(id: "d:\(surface)/\(n.id)", kind: .done, surface: surface, note: n.id, text: row?.summary.isEmpty == false ? row!.summary : (said ?? "The change is made."))))
                }
            }
            for q in store.openQuestions(surface) {
                let note = sent.first { $0.id == q.point } ?? sent.last { $0.parts.contains { $0.id == q.point } } ?? sent.last
                cardItems.append(card(CardItem(id: "q:\(surface)/\(q.id)", kind: .question, surface: surface, note: note?.id ?? "", text: q.text, choices: q.choices, question: q.text)))
            }
        }
        rows.sort { ($0.queued ? 0 : 1, $0.id) < ($1.queued ? 0 : 1, $1.id) }
        if rows != model.rows { model.rows = rows }
        // The first run with no memory file: old answers are history, not news. Questions stay, since they still wait for an answer.
        if firstRefresh, !FileManager.default.fileExists(atPath: store.appStateURL.path) {
            state.seen = cardItems.filter { $0.kind != .question }.flatMap(seenKeys)
            do { try store.saveAppState(state) } catch { setStatus("✖", "Not saved: \(error.localizedDescription)", good: false, seconds: 10) }
            cardItems.removeAll { $0.kind != .question }
        }
        syncCards(cardItems, state: &state)
    }

    /// Every memory key one card settles: its own, and for a done change also the done stamp and the last message, so none comes back as a second card.
    private func seenKeys(_ item: CardItem) -> [String] {
        var keys = [item.id]
        guard item.kind != .question, item.kind == .done || item.word == "DONE" else { return keys }
        keys.append("d:\(item.surface)/\(item.note)")
        if let m = store.thread(item.surface, note: item.note).last(where: { $0.from == "agent" }) { keys.append("m:\(item.surface)/\(item.note)/\(m.id)") }
        return keys
    }

    /// A card shows at its part only when the part can be found on the screen now; else it waits in the review list.
    private func onScreen(_ item: CardItem) -> Bool {
        guard let part = store.sent(item.surface).first(where: { $0.id == item.note })?.parts.first else { return false }
        if AXHit.resolve(selector: part.selector) != nil { return true }
        let picOnly = ["AXScreenSpot", "AXArea"].contains(part.state?.role ?? "")   // a spot or an area has no path to find again: its app is enough
        return picOnly && !(part.state.map { NSRunningApplication.runningApplications(withBundleIdentifier: $0.bundle_id).isEmpty } ?? true)
    }

    private func syncCards(_ all: [CardItem], state: inout Store.AppState) {
        clearNotices(keeping: Set(all.map { $0.id }))
        // A progress reply, and any card whose part is not on screen, waits in the review list. Only a floating kind pops up or notifies.
        let waiting = all.filter { !CardRules.floats(kind: $0.kind, word: $0.word) || !onScreen($0) }
        let away = Set(waiting.map { $0.id })
        let items = all.filter { !away.contains($0.id) }
        for item in waiting where !firstRefresh && !notified.contains(item.id) {
            notified.insert(item.id)
            guard CardRules.floats(kind: item.kind, word: item.word) else { continue }
            notify(item.id, item.kind == .question ? "? Claude asks: \(item.part)" : "✔ DONE: \(item.part)", item.kind == .question ? item.question : item.text)
        }
        if review.items != waiting {
            review.items = waiting; review.index = min(review.index, max(0, waiting.count - 1))
            onInbox?(waiting.count)
            if waiting.isEmpty { reviewPanel?.orderOut(nil); reviewPlaced = nil; reviewDragged = false } else { fitReview() }
        }
        let ids = Set(items.map { $0.id })
        for (id, c) in cards where !ids.contains(id) { zoomPanel?.orderOut(nil); c.panel.orderOut(nil); cards[id] = nil; placed[id] = nil; dragged.remove(id) }
        for (i, item) in items.enumerated() {
            if let c = cards[item.id] {
                if let o = placed[item.id], abs(o.x - c.panel.frame.origin.x) > 1 || abs(o.y - c.panel.frame.origin.y) > 1 { dragged.insert(item.id) }
                if dragged.contains(item.id) { if c.box.tail != nil { c.box.tail = nil }; continue }   // the person put it there: it stays
                c.panel.setFrameOrigin(cardOrigin(item, size: c.panel.frame.size, slot: i, box: c.box))
                placed[item.id] = c.panel.frame.origin
                continue
            }
            let box = TextBox()
            let p = CardPanel(contentRect: NSRect(x: 0, y: 0, width: 320, height: 120), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
            p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = true; p.floatAbove(level: Levels.card)
            var view = CardView(item: item, box: box,
                                reply: { [weak self] t in self?.cardReply(item, t) }, choose: { [weak self] c in self?.cardReply(item, c) },
                                dismiss: { [weak self] in self?.cardDismiss(item) }, size: cardSize,
                                zoom: { [weak self, weak p] img in self?.zoomPicture(img, beside: p) })
            if settings.dictation_engine != nil, settings.dictation_key != nil { view.mic = { [weak self, weak p] in self?.mic(from: p) } }
            let host = NSHostingView(rootView: view)
            p.contentView = host
            p.setContentSize(host.fittingSize)
            p.setFrameOrigin(cardOrigin(item, size: p.frame.size, slot: i, box: box))
            placed[item.id] = p.frame.origin
            p.orderFrontRegardless()
            cards[item.id] = (p, item, box)
            if !firstRefresh, !notified.contains(item.id) {
                notified.insert(item.id)
                notify(item.id, item.kind == .done ? "✔ DONE" : item.kind == .question ? "? Claude asks" : "✔ DONE", item.kind == .question ? item.question : item.text)
            }
        }
        firstRefresh = false
    }

    private(set) var zoomPanel: NSPanel?
    /// The large picture of a card's spot: its own panel beside the card, so the card keeps its size. nil hides it.
    private func zoomPicture(_ img: NSImage?, beside card: NSPanel?) {
        guard let img, let card else { zoomPanel?.orderOut(nil); return }
        let host = NSHostingView(rootView: ZoomPicture(image: img))
        let z = zoomPanel ?? { let p = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
            p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = true; p.ignoresMouseEvents = true
            p.floatAbove(level: NSWindow.Level(rawValue: Levels.card.rawValue + 1)); zoomPanel = p; return p }()
        z.contentView = host; z.setContentSize(host.fittingSize)
        let cf = card.frame, sz = z.frame.size
        let mid = NSPoint(x: cf.midX, y: cf.midY)
        let vis = (NSScreen.screens.first { $0.frame.contains(mid) } ?? card.screen ?? NSScreen.main)?.visibleFrame ?? cf
        var x = cf.minX - 6 - sz.width; if x < vis.minX { x = cf.maxX + 6 }   // left of the card, like a tool flyout; right only at the screen edge
        x = max(vis.minX, min(x, vis.maxX - sz.width))
        let y = max(vis.minY, min(cf.maxY - sz.height, vis.maxY - sz.height))
        z.setFrameOrigin(NSPoint(x: x, y: y)); z.orderFrontRegardless()
    }

    /// A card that is seen, answered, or gone takes its Mac notification with it. At start, the notices of cards that are no longer open go too.
    private func clearNotices(keeping open: Set<String>) {
        for id in posted where !open.contains(id) { posted.remove(id); removeNotice([id]) }
        guard firstRefresh, Bundle.main.bundleIdentifier != nil else { return }
        UNUserNotificationCenter.current().getDeliveredNotifications { list in
            let stale = list.map { $0.request.identifier }.filter { !open.contains($0) }
            if !stale.isEmpty { UNUserNotificationCenter.current().removeDeliveredNotifications(withIdentifiers: stale) }
        }
    }
    private func removeNotice(_ ids: [String]) {
        guard Bundle.main.bundleIdentifier != nil else { return }   // a bare binary has no notices of its own
        UNUserNotificationCenter.current().removeDeliveredNotifications(withIdentifiers: ids)
    }

    /// The card sits at its part: found again by its AX path, else by its stored box.
    private func cardOrigin(_ item: CardItem, size: NSSize, slot: Int, box: TextBox) -> NSPoint {
        let part = store.sent(item.surface).first { $0.id == item.note }?.parts.first
        var cg: Rect?
        if let p = part { cg = AXHit.resolve(selector: p.selector) ?? cgRect(of: p) }
        guard let r = cg else {
            let v = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
            return NSPoint(x: v.maxX - size.width - 16, y: v.maxY - size.height - 16 - CGFloat(slot) * (size.height + 8))
        }
        var o = place(size: size, near: r)
        o.y -= CGFloat(slot % 4) * 14; o.x += CGFloat(slot % 4) * 14
        // The pointer faces the part: on the side of the card that is next to it.
        let a = Flip.rect(r, primaryHeight: primaryHeight)
        let tail: Edge? = o.x >= a.x + a.w - 1 ? .leading : o.x + size.width <= a.x + 1 ? .trailing : o.y + size.height <= a.y + 1 ? .top : o.y >= a.y + a.h - 1 ? .bottom : nil
        if box.tail != tail { box.tail = tail }
        return o
    }

    func cardReply(_ item: CardItem, _ text: String) {
        do {
            switch item.kind {
            case .question:
                try store.answer(item.surface, question: String(item.id.split(separator: "/").last ?? ""), text: text)
            default:
                try store.addPersonMessage(item.surface, note: item.note, text: text)
                markSeen(seenKeys(item))
                wake(surface: item.surface, count: 1)
            }
            cards[item.id]?.panel.orderOut(nil); cards[item.id] = nil
        } catch { setStatus("✖", "Not saved: \(error.localizedDescription)", good: false, seconds: 10) }
        refresh()
    }

    /// The review list: one card at a time, near the menu bar, with ‹ › to step through. Reply, answer, or ✔ Got it on each.
    func showReview() {
        guard !review.items.isEmpty else { return }
        if reviewPanel == nil {
            let p = CardPanel(contentRect: NSRect(x: 0, y: 0, width: 380, height: 200), styleMask: [.borderless], backing: .buffered, defer: false)
            p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = true; p.floatAbove(level: Levels.card)
            p.contentView = NSHostingView(rootView: ReviewView(m: review, box: reviewBox,
                reply: { [weak self] i, t in self?.cardReply(i, t) }, dismiss: { [weak self] i in self?.cardDismiss(i) },
                close: { [weak self] in self?.reviewPanel?.orderOut(nil) }, moved: { [weak self] in self?.fitReview() }, size: cardSize,
                zoom: { [weak self, weak p] img in self?.zoomPicture(img, beside: p) }))
            reviewPanel = p
        }
        fitReview()
        NSApp.activate(ignoringOtherApps: true)
        reviewPanel?.makeKeyAndOrderFront(nil)
    }
    private let reviewBox = TextBox()

    /// Size the review panel to its card. It starts at the top right of the main display; once the person drags it, it keeps its top left corner.
    private func fitReview() {
        guard let p = reviewPanel, let host = p.contentView else { return }
        host.layoutSubtreeIfNeeded()
        let old = p.frame
        if let rp = reviewPlaced, abs(rp.x - old.minX) > 1 || abs(rp.y - old.minY) > 1 { reviewDragged = true }
        p.setContentSize(host.fittingSize)
        if reviewDragged {
            p.setFrameOrigin(NSPoint(x: old.minX, y: old.maxY - p.frame.height))
        } else {
            let v = (NSScreen.main ?? NSScreen.screens[0]).visibleFrame
            p.setFrameOrigin(NSPoint(x: v.maxX - p.frame.width - 12, y: v.maxY - p.frame.height - 6))
        }
        reviewPlaced = p.frame.origin
    }

    func cardDismiss(_ item: CardItem) {
        if item.kind != .question { markSeen(seenKeys(item)) }
        cards[item.id]?.panel.orderOut(nil); cards[item.id] = nil
        refresh()
    }

    private func markSeen(_ keys: [String]) {
        var s = store.appState(); for key in keys where !s.seen.contains(key) { s.seen.append(key) }
        do { try store.saveAppState(s) } catch { setStatus("✖", "Not saved: \(error.localizedDescription)", good: false, seconds: 10) }
    }

    // MARK: notifications and permissions

    /// The card id is the notice id, so the notice can be removed when the card is seen.
    func notify(_ id: String, _ title: String, _ body: String) {
        if Bundle.main.bundleIdentifier != nil {
            let c = UNUserNotificationCenter.current()
            let m = UNMutableNotificationContent(); m.title = title; m.body = String(body.prefix(200))
            let post = { c.add(UNNotificationRequest(identifier: id, content: m, trigger: nil)) { e in
                if let e { FileHandle.standardError.write(Data("Telic: notice not posted: \(e.localizedDescription)\n".utf8)) } } }
            posted.insert(id)
            if authAsked { post() } else {
                authAsked = true   // ask once; a no from the person means no notices, and the cards still show
                c.requestAuthorization(options: [.alert]) { ok, _ in if ok { post() } }
            }
        } else {                                  // a bare binary has no bundle: use the system's own notice command
            let esc = { (s: String) in s.replacingOccurrences(of: "\\", with: "\\\\").replacingOccurrences(of: "\"", with: "\\\"") }
            let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
            p.arguments = ["-e", "display notification \"\(esc(String(body.prefix(160))))\" with title \"\(esc(title))\""]
            try? p.run()
        }
    }

    func showPermissions() {
        permPanel?.close(); permAuto = false
        perm.ax = AXHit.trusted(); perm.scr = Shot.allowed()
        let w = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 460, height: 300), styleMask: [.titled, .closable], backing: .buffered, defer: false)
        w.title = "Telic desktop"
        w.isReleasedWhenClosed = false
        let view = PermissionView(p: perm, open: { pane in
            if let u = URL(string: "x-apple.systempreferences:com.apple.preference.security?\(pane)") { NSWorkspace.shared.open(u) }
        }, restart: { Controller.restart() }, done: { [weak w] in w?.close() })
        let host = NSHostingView(rootView: view)
        w.contentView = host
        w.setContentSize(host.fittingSize)
        w.center(); w.level = .floating
        NSApp.activate(ignoringOtherApps: true)
        w.makeKeyAndOrderFront(nil)
        permPanel = w
    }

    // MARK: demo and test hooks: a fake part in the middle of the main display, to look at the box and the outline

    /// `--pick X,Y`: do one click at a CG point, as if the person clicked there, and print the part as JSON. For tests.
    func debugPick(_ cg: CGPoint) {
        enterPoint()
        overlayClick(cg: cg, additive: false)
        printDraft()
    }

    func debugPick(frame: Rect) {
        enterPoint()
        overlayFrame(cg: frame, additive: false)
        printDraft()
    }

    private func printDraft() {
        if let c = commentPanel { let f = Flip.rect(Rect(x: c.frame.minX, y: c.frame.minY, w: c.frame.width, h: c.frame.height), primaryHeight: primaryHeight); print("BOX \(Int(f.x)),\(Int(f.y)) \(Int(f.w))x\(Int(f.h))") }
        if let p = draft.first, let d = try? Limits.encoder().encode(p), let s = String(data: d, encoding: .utf8) { print(s); fflush(stdout) } else { print("NO PART"); fflush(stdout) }
    }

    /// `--send "words"` after `--pick`: write the note, send it at once, and print the notes file. For tests.
    func debugSend(_ text: String) {
        model.draftText = text
        sendDraft()
        sendAll()
        print("SENT problems=\(model.error ?? "none") sent=\(store.surfaces().map { "\($0):\(store.sent($0).count)" })"); fflush(stdout)
    }

    func demo() {
        enterPoint(demo: true)
        let d = currentDisplays()[0]
        let r = Rect(x: d.frame.x + d.frame.w / 2 - 170, y: d.frame.y + d.frame.h / 2 - 60, w: 340, h: 120)
        let part = Part(id: "ax:demo:000000000000", name: "Demo part", kind: "other", surface: Routes.fallbackSurface, location: "Telic demo",
                        box: Place.localBox(r, on: d), selector: "ax:demo|AXWindow[0]/AXGroup[0]",
                        state: PartState(app: "Telic demo", bundle_id: "demo", window: "", role: "AXGroup", display: DisplayRef(index: 0, origin: Origin(x: d.frame.x, y: d.frame.y), scale: d.scale)))
        add([part], additive: false)
        model.draftText = "Why is this part here?"
    }
}
