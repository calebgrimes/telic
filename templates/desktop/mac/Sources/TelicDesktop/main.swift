import AppKit
import TelicCore

// Telic desktop for the Mac: a menu bar app (no Dock icon) that lets you point at anything on the screen.
//   TelicDesktop            run, and wait for the Point key
//   TelicDesktop --point    start with point mode on
//   TelicDesktop --pick X,Y  click once at a point (CG space, top-left origin) and print the part as JSON; for tests
//   ... --pick X,Y,W,H       the same for a drag over that frame
//   ... --send "words"       with --pick: write the note and send it at once (the wake is skipped with TELIC_NO_WAKE=1)
//   TelicDesktop --settings  start with the Settings window open
//   TelicDesktop --settings-png FILE [--dark]  draw the Settings window to a PNG and quit; for checks, no permission needed
//   ... --cards-png FILE --text system|larger|largest   the same at a card text size
//   TelicDesktop --access-check [--break]  check the per-app levels on the real pick code; exit 0 = PASS
//   TelicDesktop --paste-check [--break]  send ⌘V to a text field in a Telic panel; exit 0 = PASTE-OK (--break: a plain panel, must fail)
//   TelicDesktop --requests-check [--break]  press the keys of the Requests panel on a made-up store, off the screen; exit 0 = PASS
//   TelicDesktop --hero-png DIR            draw the README scene (steps 1 to 5) in light and dark
//   TelicDesktop --hover-test FILE.png  show a card, move the pointer onto its picture, print HOVER-OK or HOVER-FAIL
//   TelicDesktop --page-key PID  do what the Point key does for that app, but only print the choice: PAGE (its own button was pressed) or SCREEN, with the time
//   TelicDesktop --review   start with Requests open at For you (answers and questions)
//   TelicDesktop --demo     start with a made-up part and the comment box open (shows the look; needs no permission)
// Test variables: TELIC_DESKTOP_DIR (the folder for all files), TELIC_NO_WAKE=1 (never ring a worker), TELIC_KIT (the kit folder).

// One copy: only the copy that holds the lock (TelicCore/OneCopy.swift) shows the menu bar icon. A second start passes its
// request (--settings, --review, --point) to the running copy and quits. Checks, drawings and test copies show no icon.
let testFlags: Set = ["--pick", "--hover-test", "--cards-png", "--panels-png", "--hero-png", "--settings-png", "--access-check", "--paste-check", "--requests-check", "--page-key"]
let isTestCopy = !testFlags.isDisjoint(with: CommandLine.arguments) || !(ProcessInfo.processInfo.environment["TELIC_DESKTOP_DIR"] ?? "").isEmpty
let isDrawing = !testFlags.subtracting(["--pick"]).isDisjoint(with: CommandLine.arguments) && (ProcessInfo.processInfo.environment["TELIC_DESKTOP_DIR"] ?? "").isEmpty
let openRequest = Notification.Name("app.telic.desktop.open")

final class AppDelegate: NSObject, NSApplicationDelegate {
    // A check or a drawing never reads or writes the person's own files.
    let ctl = Controller(root: isDrawing ? FileManager.default.temporaryDirectory.appendingPathComponent("telic-check-\(ProcessInfo.processInfo.processIdentifier)") : Store.defaultRoot())
    var item: NSStatusItem?

    func applicationDidFinishLaunching(_ n: Notification) {
        ctl.start()
        if !isTestCopy { showIcon() }
        let args = CommandLine.arguments
        if let i = args.firstIndex(of: "--pick"), i + 1 < args.count {
            let xy = args[i + 1].split(separator: ",").compactMap { Double($0) }
            if xy.count == 2 { ctl.debugPick(CGPoint(x: xy[0], y: xy[1])) }
            if xy.count == 4 { ctl.debugPick(frame: Rect(x: xy[0], y: xy[1], w: xy[2], h: xy[3])) }   // X,Y,W,H: a drag
            if let j = args.firstIndex(of: "--send"), j + 1 < args.count {
                DispatchQueue.main.asyncAfter(deadline: .now() + 2) { [ctl = self.ctl] in ctl.debugSend(args[j + 1]); DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { NSApp.terminate(nil) } }
            } else { NSApp.terminate(nil) }   // a test click closes at once: it must not leave point mode open on the screen
        } else if let i = args.firstIndex(of: "--hover-test"), i + 1 < args.count {
            ctl.hoverTest(shot: URL(fileURLWithPath: args[i + 1]), atEdge: args.contains("--edge"))
        } else if let i = args.firstIndex(of: "--cards-png"), i + 1 < args.count {
            let size = args.firstIndex(of: "--text").flatMap { $0 + 1 < args.count ? CardTextSize(rawValue: args[$0 + 1]) : nil } ?? .system
            ctl.renderCards(to: args[i + 1], size: size); NSApp.terminate(nil)
        } else if let i = args.firstIndex(of: "--panels-png"), i + 1 < args.count {
            ctl.renderPanels(to: args[i + 1]); NSApp.terminate(nil)
        } else if args.contains("--access-check") {
            exit(Int32(min(ctl.accessCheck(breakIt: args.contains("--break")), 100)))
        } else if let i = args.firstIndex(of: "--page-key"), i + 1 < args.count, let pid = pid_t(args[i + 1]) {
            guard AXHit.trusted() else { print("NO ACCESS: Accessibility is off for this copy"); exit(2) }
            let t = Date()
            ctl.seekPage(pid, until: t.addingTimeInterval(0.6), opened: false) { took in
                print(took ? "PAGE" : "SCREEN", "\(Int(Date().timeIntervalSince(t) * 1000)) ms"); exit(0)
            }
        } else if args.contains("--paste-check") {
            exit(pasteCheck(breakIt: args.contains("--break")) ? 0 : 1)
        } else if args.contains("--requests-check") {
            requestsCheck(breakIt: args.contains("--break")) { exit(Int32(min($0, 100))) }
        } else if let i = args.firstIndex(of: "--hero-png"), i + 1 < args.count {
            ctl.renderHero(to: args[i + 1]); NSApp.terminate(nil)
        } else if let i = args.firstIndex(of: "--settings-png"), i + 1 < args.count {
            ctl.renderSettings(to: args[i + 1], dark: args.contains("--dark")); NSApp.terminate(nil)
        } else if args.contains("--settings") { ctl.showSettings()
        } else if args.contains("--review") { ctl.showRequests(.needs)
        } else if args.contains("--demo") { ctl.demo() } else if args.contains("--point") { ctl.enterPoint() }
    }

    func showIcon() {
        // Variable length: room for the review count. A fixed autosave name keeps the icon's place across updates,
        // so a menu bar tidy-up app (Hidden Bar, Ice, Bartender) does not treat each new build as a new icon to hide.
        let bar = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        bar.autosaveName = "telic-desktop"
        bar.isVisible = true
        if let b = bar.button {
            b.image = telicMark()
            b.toolTip = "Telic: point at anything on the screen"
        }
        bar.menu = menu()
        item = bar
        // Answers and questions wait here: the menu bar shows how many, and the menu opens Requests at For you.
        ctl.onInbox = { [weak bar] n in bar?.button?.title = n > 0 ? " \(n)" : ""; bar?.button?.imagePosition = .imageLeft
            bar?.button?.toolTip = n > 0 ? "Telic: \(n) request\(n == 1 ? "" : "s") for you" : "Telic: point at anything on the screen" }
        ctl.onInbox?(ctl.needs)   // the count from the first look, before the bar existed
        DistributedNotificationCenter.default().addObserver(self, selector: #selector(openFor(_:)), name: openRequest, object: nil, suspensionBehavior: .deliverImmediately)
    }

    /// A second start asked for this and quit.
    @objc func openFor(_ n: Notification) {
        switch n.object as? String {
        case "--settings": ctl.showSettings()
        case "--review": ctl.showRequests(.needs)
        case "--point": ctl.enterPoint()
        default: break
        }
    }

    /// Open the app again (Finder, Spotlight, Launchpad) while it runs: show Settings. A way in if the menu bar icon is hidden.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        ctl.showSettings(); return true
    }

    func menu() -> NSMenu {
        let m = NSMenu()
        m.delegate = self
        return m
    }

    @objc func point() { ctl.togglePoint() }
    @objc func requests() { ctl.toggleRequests() }
    @objc func reviewChanges() { ctl.showRequests(.needs) }
    @objc func permissions() { ctl.showPermissions() }
    @objc func reload() { ctl.loadConfig(); ctl.refresh() }
    @objc func settings() { ctl.showSettings() }
    @objc func setFrontAccess(_ sender: NSMenuItem) {
        guard let v = sender.representedObject as? [String], v.count == 3 else { return }
        ctl.setAccess(v[2].isEmpty ? nil : AppAccess(v[2]), bundle: v[0], name: v[1])
    }
    @objc func quit() { NSApp.terminate(nil) }
}

extension AppDelegate: NSMenuDelegate {
    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        func add(_ title: String, _ action: Selector?, _ key: String = "", tip: String) {
            let i = NSMenuItem(title: title, action: action, keyEquivalent: key); i.target = self; i.toolTip = tip; i.isEnabled = action != nil; menu.addItem(i)
        }
        if let p = ctl.keyProblem { add("✖ " + p, nil, tip: "The Point key cannot be used. Pick another one in Settings.") }
        if !AXHit.trusted() { add("◐ Accessibility is off: open the permission card", #selector(permissions), tip: "Telic needs Accessibility to see what is under the pointer") }
        if ctl.needs > 0 { add("✳ For you (\(ctl.needs))", #selector(reviewChanges), tip: "Claude asks you, or has a new reply"); menu.addItem(.separator()) }
        add("◎ Point on the screen (\(ctl.model.point))", #selector(point), tip: "Point at any part of any app, then write what should change. Esc ends.")
        add("Requests (\(ctl.model.requests.filter(RequestTab.all.holds).count))", #selector(requests), tip: "Every request and its conversation: what waits, what Claude has, and what is done")
        // The app in front when the menu opens (a menu bar menu does not bring Telic forward).
        if let front = NSWorkspace.shared.frontmostApplication, let b = front.bundleIdentifier, b != Bundle.main.bundleIdentifier {
            let name = front.localizedName ?? b, now = ctl.settings.access(b), own = ctl.settings.app_rules?.contains { $0.bundle_id == b } == true
            let sub = NSMenu()
            for l in AppAccess.allCases {
                let i = NSMenuItem(title: "\(l.symbol) \(l.label)", action: #selector(setFrontAccess(_:)), keyEquivalent: "")
                i.target = self; i.representedObject = [b, name, l.rawValue]; i.state = own && now == l ? .on : .off; i.toolTip = l.tip; sub.addItem(i)
            }
            sub.addItem(.separator())
            let d = NSMenuItem(title: "Use Other apps (\(ctl.settings.access(nil).label))", action: #selector(setFrontAccess(_:)), keyEquivalent: "")
            d.target = self; d.representedObject = [b, name, ""]; d.state = own ? .off : .on; d.toolTip = "No rule: \(name) follows the Other apps level in Settings"; sub.addItem(d)
            let item = NSMenuItem(title: "\(now.symbol) \(name): \(now.label)", action: nil, keyEquivalent: ""); item.submenu = sub
            item.toolTip = "What Telic may take from \(name). Each level adds to the one before it."; menu.addItem(item)
        }
        menu.addItem(.separator())
        add("Settings…", #selector(settings), ",", tip: "The Point key, the wait, light or dark, card text size, dictation")
        add("Permissions", #selector(permissions), tip: "Accessibility and Screen Recording: what is on, and how to switch them on")
        menu.addItem(.separator())
        add("Quit", #selector(quit), "q", tip: "Quit Telic. Notes that wait are kept.")
    }
}

if !isTestCopy, OneCopy.claim(wait: 3) == .taken {
    if let ask = ["--settings", "--review", "--point"].first(where: CommandLine.arguments.contains) {
        DistributedNotificationCenter.default().postNotificationName(openRequest, object: ask, userInfo: nil, deliverImmediately: true)
    }
    print("Telic is already running. This second copy quits.")
    exit(0)
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)      // no Dock icon, as LSUIElement does in an app bundle
let delegate = AppDelegate()
app.delegate = delegate
app.run()

/// The Telic logo's two interlocked triangles (docs/images/telic-icon.svg), drawn as a menu bar template image.
func telicMark() -> NSImage {
    let up: [(CGFloat, CGFloat)] = [(490, 487.73), (260.5, 487.73), (422, 208), (583.5, 487.73), (562.14, 487.73)]
    let down: [(CGFloat, CGFloat)] = [(534, 355.27), (763.5, 355.27), (602, 635), (440.5, 355.27), (461.86, 355.27)]
    let img = NSImage(size: NSSize(width: 18, height: 18), flipped: true) { _ in
        let s: CGFloat = 16 / 503, dx = 1 - 260.5 * s, dy = (18 - 427 * s) / 2 - 208 * s
        for pts in [up, down] {
            let p = NSBezierPath(); p.lineWidth = 1.5; p.lineJoinStyle = .round; p.lineCapStyle = .round
            for (i, (x, y)) in pts.enumerated() {
                let q = NSPoint(x: x * s + dx, y: y * s + dy)
                if i == 0 { p.move(to: q) } else { p.line(to: q) }
            }
            NSColor.black.setStroke(); p.stroke()
        }
        return true
    }
    img.isTemplate = true   // macOS colors it for light and dark menu bars
    img.accessibilityDescription = "Telic: point at anything on the screen"
    return img
}

/// ⌘V into a text field of a Telic panel, as Superwhisper sends it. Puts the clipboard back after.
func pasteCheck(breakIt: Bool) -> Bool {
    let pb = NSPasteboard.general   // keep every item and type (an image too), so the check never loses a copy
    let saved = (pb.pasteboardItems ?? []).map { item in
        let c = NSPasteboardItem(); for t in item.types { if let d = item.data(forType: t) { c.setData(d, forType: t) } }; return c
    }
    defer { pb.clearContents(); if !saved.isEmpty { pb.writeObjects(saved) } }
    pb.clearContents(); pb.setString("telic-paste-check", forType: .string)
    let rect = NSRect(x: -10_000, y: -10_000, width: 300, height: 60)
    let p = breakIt ? NSPanel(contentRect: rect, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
                    : CommentPanel(contentRect: rect, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
    let field = NSTextField(frame: NSRect(x: 0, y: 0, width: 300, height: 24))
    p.contentView?.addSubview(field); p.orderFrontRegardless(); p.makeKey(); p.makeFirstResponder(field)
    guard let v = NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: .command, timestamp: 0, windowNumber: p.windowNumber,
                                   context: nil, characters: "v", charactersIgnoringModifiers: "v", isARepeat: false, keyCode: 9) else { return false }
    _ = p.performKeyEquivalent(with: v)
    let ok = field.stringValue == "telic-paste-check"
    print(ok ? "PASTE-OK" : "PASTE-FAIL: field holds \"\(field.stringValue)\"")
    p.orderOut(nil)
    return ok
}
