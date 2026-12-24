import SwiftUI
import TelicCore

/// Settings > who does the work: each AI, its link, and Check link. The same screen as in the Telic pages.
/// Another AI than Claude gets a copy of one project that the person picks (mcp/other_ai.py), and the page of that AI says what leaves the Mac.
final class AgentsModel: ObservableObject {
    @Published var open = false
    @Published var one: String? = nil
    @Published var list = AgentLinks.list()
    @Published var states: [String: LinkState] = [:]
    @Published var checking: String? = nil
    @Published var copied: String? = nil      // an id, or "*" for any AI
    @Published var trouble: String? = nil
    @Published var use = "claude"             // the AI that does the work
    @Published var folder: String? = nil      // the project that another AI gets a copy of
    @Published private var drafts: [String: String] = [:]   // a project that waits for the Use button
    @Published var picture = true                        // the picture switch of Settings
    var checked: () -> Void = {}              // the link of the AI that does the work is good again
    var save: (String, String?) -> String? = { _, _ in nil }   // it gives back why it was not saved
    private var check: AgentLinks.Check?
    private var madeUp = false

    /// Made-up data for the pictures of `--panels-png`.
    static func sample(one: String? = nil, claude: Bool = true, use: String = "claude", folder: String? = nil) -> AgentsModel {
        let m = AgentsModel(); m.madeUp = true; m.one = one; m.use = use; m.folder = folder
        m.list = AgentLinks.list(URL(fileURLWithPath: "/nowhere")) + [AgentLink(id: "my-bot", name: "My bot", by: "Linked by you", short: "My", tested: false, start: ["/x", "{brief}"])]
        let at = Date(timeIntervalSince1970: 1_798_120_000)
        m.states = ["claude": claude ? .linked(at) : .new, "codex": .none, "gemini": .linked(at), "my-bot": .failed("Please sign in first.")]
        return m
    }
    func look() {
        if madeUp { return }
        list = AgentLinks.list(); states = Dictionary(uniqueKeysWithValues: list.map { ($0.id, AgentLinks.state($0)) })
        if let k = copied, k != "*", state(k) != .none { copied = nil }
        if let k = one, !list.contains(where: { $0.id == k }) { one = nil }
    }
    func state(_ id: String) -> LinkState { states[id] ?? .new }
    func start(_ a: AgentLink) {
        guard check == nil else { return }
        let c = AgentLinks.Check(); check = c; checking = a.id; copied = nil; trouble = nil
        DispatchQueue.global().async { [weak self] in
            let why = c.run(a)
            DispatchQueue.main.async {
                guard let s = self, s.check === c else { return }
                s.check = nil; s.checking = nil; s.look()
                if why == "", a.id == s.use { s.checked() }
                if let why, why.hasPrefix("The check was not saved") { s.trouble = why }
            }
        }
    }
    var isLinked: (String) -> Bool { { [states] in if case .linked = states[$0] { true } else { false } } }
    /// Claude needs no check first: it is the start choice, and the way back.
    func canUse(_ a: AgentLink) -> Bool { a.id == "claude" || isLinked(a.id) }
    var worker: AgentLink { list.first { $0.id == use } ?? AgentLinks.named(use) }
    private func set(_ id: String, _ f: String?) { trouble = save(id, f); if trouble == nil { use = id; folder = f; drafts = [:] } }
    func project(_ id: String) -> String? { drafts[id] ?? folder }
    func choose(_ a: AgentLink) {
        if a.id == "claude" { return set(a.id, folder) }
        guard isLinked(a.id), let f = project(a.id) else { return }
        if let why = AgentLinks.folderProblem(URL(fileURLWithPath: f)) { trouble = why; return }
        set(a.id, f)
    }
    func pickFolder(_ a: AgentLink) {
        let p = NSOpenPanel(); p.canChooseDirectories = true; p.canChooseFiles = false; p.allowsMultipleSelection = false; p.prompt = "Choose"
        p.message = "Choose the project. \(a.name) gets a copy of its last commit, and \(a.company) can read it."
        if let f = project(a.id) { p.directoryURL = URL(fileURLWithPath: f) }
        p.level = .modalPanel
        guard p.runModal() == .OK, let u = p.url else { return }
        if let why = AgentLinks.folderProblem(u) { trouble = why } else if a.id == use { set(use, u.path) } else { trouble = nil; drafts[a.id] = u.path }
    }
    func stop() { check?.stop(); check = nil; checking = nil; look() }
    func copy(_ id: String) {
        NSPasteboard.general.clearContents(); copied = NSPasteboard.general.setString(AgentLinks.instructions, forType: .string) ? id : nil
        trouble = copied == nil ? "Could not copy. The same text is in docs/link-an-agent.md of Telic." : nil
    }
}

/// A plain mark: a shape and two letters. Not a maker's logo.
struct AgentMark: View {
    var a: AgentLink; var size: CGFloat = 30
    struct Outline: Shape {
        var id: String
        func path(in r: CGRect) -> Path {
            func poly(_ p: [(CGFloat, CGFloat)]) -> Path {
                var out = Path(); out.addLines(p.map { CGPoint(x: r.minX + $0.0 / 24 * r.width, y: r.minY + $0.1 / 24 * r.height) }); out.closeSubpath(); return out
            }
            switch id {
            case "claude": return Path(ellipseIn: r.insetBy(dx: r.width / 24, dy: r.height / 24))
            case "codex": return Path(roundedRect: r.insetBy(dx: r.width / 16, dy: r.height / 16), cornerRadius: r.width / 7)
            case "gemini": return poly([(12, 0.2), (23.8, 12), (12, 23.8), (0.2, 12)])
            default: return poly([(7, 1.5), (17, 1.5), (22.5, 12), (17, 22.5), (7, 22.5), (1.5, 12)])
            }
        }
    }
    var body: some View {
        Outline(id: a.id).fill(Theme.ink).frame(width: size, height: size)
            .overlay(Text(a.short).font(.system(size: size * 0.36, weight: .bold)).foregroundStyle(Theme.surface)).accessibilityHidden(true)
    }
}

struct AgentsView: View {
    @ObservedObject var m: AgentsModel
    private let tick = Timer.publish(every: 3, on: .main, in: .common).autoconnect()   // a new link shows by itself
    var body: some View {
        let a = m.list.first { $0.id == m.one }
        VStack(alignment: .leading, spacing: 12) {
            PanelHead(title: a?.name ?? "Who does the work", line: a?.by ?? "The links of this Mac", ico: .link, tip: "A link is for the whole Mac. Each Telic page has its own choice.") {
                Button { m.copied = nil; m.trouble = nil; if m.one == nil { m.open = false } else { m.one = nil } } label: { TIcon(.back, 14) }.buttonStyle(GhostStyle(size: 28))
                    .help(a == nil ? "Back to Settings" : "Back to the list").accessibilityLabel(a == nil ? "Back to Settings" : "Back to the list").keyboardShortcut(.cancelAction)
            }
            if let a { detail(a) } else { all }
            if let t = m.trouble { box(.failed, t, Theme.agent) }
        }
        .padding(16).frame(width: 420).onAppear { m.look() }.onReceive(tick) { _ in m.look() }
    }

    var all: some View {
        VStack(alignment: .leading, spacing: 12) {
            VStack(spacing: 0) {
                ForEach(m.list) { a in
                    if a.id != m.list.first?.id { Rectangle().fill(Theme.edge).frame(height: 1).padding(.horizontal, 12) }
                    Button { m.copied = nil; m.one = a.id } label: { AgentRow(a: a, m: m, sub: sub(a), works: a.id == m.use) }
                        .buttonStyle(.plain).help("Open \(a.name): its link, and a check")
                }
            }.background(RoundedRectangle(cornerRadius: 8).fill(Theme.well))
            if m.use != "claude" { checks }
            HStack {
                Spacer()
                Button { m.copy("*") } label: { HStack(spacing: 5) { TIcon(.copy, 12); Text(m.copied == "*" ? "Copied" : "Link another AI") } }.buttonStyle(SoftStyle())
                    .help("Copies the link instructions. Paste them to any AI agent on this Mac.")
            }
            if m.copied == "*" { box(.copy, "Copied. Paste it to your AI agent. It shows here when it is linked.") }
        }
    }

    @ViewBuilder func detail(_ a: AgentLink) -> some View {
        let st = m.state(a.id), busy = m.checking == a.id
        VStack(spacing: 10) {
            AgentMark(a: a, size: 56)
            AgentBadges(a: a, m: m, works: a.id == m.use)
            Text(words(a, st, busy)).font(.system(size: 12)).foregroundStyle(Theme.mute).multilineTextAlignment(.center).fixedSize(horizontal: false, vertical: true).textSelection(.enabled)
            HStack(spacing: 8) {
                if busy {
                    Button { m.stop() } label: { HStack(spacing: 5) { TIcon(.cancel, 12); Text("Cancel") } }.buttonStyle(SoftStyle()).help("Stop this check")
                } else if st != .none {
                    let again = if case .linked = st { true } else { false }
                    Button { m.start(a) } label: { HStack(spacing: 5) { TIcon(again ? .working : .link, 12); Text(again ? "Check again" : "Check link") } }
                        .buttonStyle(SoftStyle(tint: again ? Theme.ink : Theme.accent)).disabled(m.checking != nil)
                        .help("Starts \(a.name) with a small test. It uses a little of your plan.")
                }
                if a.id != "claude" && !busy {
                    Button { m.copy(a.id) } label: { HStack(spacing: 5) { TIcon(.copy, 12); Text("Copy instructions") } }
                        .buttonStyle(SoftStyle(tint: st == .none ? Theme.accent : Theme.ink)).help("Copies the link instructions. Paste them to \(a.name).")
                }
            }
        }.padding(16).frame(maxWidth: .infinity).background(RoundedRectangle(cornerRadius: 8).fill(Theme.well))
        if m.copied == a.id { box(.copy, "Copied. Paste it to \(a.name). This changes when the link is there.") }
        if a.id != "claude", m.isLinked(a.id) || a.id == m.use { goes(a) }
        if a.id != m.use, m.canUse(a) {
            let ready = a.id == "claude" || m.project(a.id) != nil
            Button { m.choose(a) } label: { Text("Use \(a.name)").frame(maxWidth: .infinity) }.buttonStyle(SoftStyle(tint: ready ? Theme.accent : Theme.mute)).disabled(!ready)
                .help(ready ? "\(a.name) gets each new note from this app, and the notes that wait now" : "Choose a project first")
        } else if a.id == m.use, a.id != "claude", !m.isLinked(a.id) { box(.failed, "New notes wait until the link of \(a.name) works.", Theme.agent) }
    }

    /// Design A: three rows that say what leaves the Mac.
    @ViewBuilder func goes(_ a: AgentLink) -> some View {
        let f = m.project(a.id)
        Text("What goes to \(a.company)").font(.system(size: 13, weight: .semibold)).accessibilityAddTraits(.isHeader)
        VStack(spacing: 0) {
            row(.note, "Your notes and replies", "Also the app, window, page address and text of the part", "Each new note from this app, and the notes that wait now. Settings > Apps says how much Telic takes from each app.") { EmptyView() }
            line
            row(.picture, "The picture of the part", m.picture ? "A small picture, not the whole screen" : "Off in Settings: no picture goes", "You can turn pictures off in Settings") { EmptyView() }
            line
            row(.folder, f.map { "A copy of " + URL(fileURLWithPath: $0).lastPathComponent } ?? "A copy of one project",
                f.map { ($0 as NSString).abbreviatingWithTildeInPath } ?? "Your own files stay as they are", "\(a.name) can read every file of the last commit. It works in a copy.") {
                Button { m.pickFolder(a) } label: { Text(f == nil ? "Choose" : "Change") }.buttonStyle(SoftStyle(tint: f == nil ? Theme.accent : Theme.ink))
                    .help("Choose the project folder").accessibilityLabel(f == nil ? "Choose the project" : "Change the project")
            }
        }.background(RoundedRectangle(cornerRadius: 8).fill(Theme.well))
        checks
    }
    var line: some View { Rectangle().fill(Theme.edge).frame(height: 1).padding(.horizontal, 12) }
    var checks: some View { box(.done, "Claude checks each change before it goes in. With no Claude on this Mac, Telic asks you.") }
    func row<R: View>(_ i: Ico, _ t: String, _ sub: String, _ tip: String, @ViewBuilder _ right: () -> R) -> some View {
        HStack(spacing: 11) {
            TIcon(i, 17).foregroundStyle(Theme.accent)
            VStack(alignment: .leading, spacing: 1) {
                Text(t).font(.system(size: 13, weight: .semibold)).lineLimit(1).truncationMode(.middle)
                Text(sub).font(.system(size: 11)).foregroundStyle(Theme.mute).lineLimit(1).truncationMode(.middle)
            }.accessibilityElement(children: .combine)
            Spacer(minLength: 4); right()
        }.padding(.horizontal, 12).frame(minHeight: 50).contentShape(Rectangle()).help(tip)
    }
    func words(_ a: AgentLink, _ st: LinkState, _ busy: Bool) -> String {
        if busy { return "This can take up to 3 minutes." }
        switch st {
        case .none: return "Give the instructions to \(a.name). It sets up the link by itself."
        case .new: return "Telic starts it with a small test, to prove that the link works."
        case .failed(let why): return "It said: \(why)"
        case .linked: return sub(a) + "."
        }
    }
    func sub(_ a: AgentLink) -> String {
        if case .linked(let at) = m.state(a.id) { return "Checked " + at.formatted(.dateTime.month(.abbreviated).day().hour().minute()) }
        return a.by
    }
    func box(_ i: Ico, _ t: String, _ c: Color = Theme.mute) -> some View {
        HStack(alignment: .top, spacing: 8) { TIcon(i, 13); Text(t).font(.system(size: 12)).fixedSize(horizontal: false, vertical: true) }
            .foregroundStyle(c).accessibilityElement(children: .combine)
    }
}

/// One AI in the list, and the row at the top of Settings.
struct AgentRow: View {
    var a: AgentLink; @ObservedObject var m: AgentsModel; var sub: String; var works = false; var title: String? = nil
    var body: some View {
        HStack(spacing: 10) {
            AgentMark(a: a)
            VStack(alignment: .leading, spacing: 3) {
                Text(title ?? a.name).font(.system(size: 13, weight: .semibold))
                if title == nil { AgentBadges(a: a, m: m, works: works) }
                Text(sub).font(.system(size: 11)).foregroundStyle(Theme.mute)
            }
            Spacer(minLength: 4)
            if title != nil { AgentBadges(a: a, m: m) }
            TIcon(.next, 13).foregroundStyle(Theme.mute)
        }.padding(.horizontal, 12).padding(.vertical, 9).contentShape(Rectangle()).accessibilityElement(children: .combine)
    }
}

struct AgentBadges: View {
    var a: AgentLink; @ObservedObject var m: AgentsModel; var works = false
    var body: some View {
        HStack(spacing: 4) {
            if m.checking == a.id { Badge(ico: .working, word: "Checking", color: Theme.agent, tip: "Telic starts the AI with a small test", size: 10) } else {
                switch m.state(a.id) {
                case .none: Badge(ico: .link, word: "Not linked", color: Theme.mute, tip: "Give the link instructions to this AI", size: 10)
                case .new: Badge(ico: .link, word: "Not checked", color: Theme.mute, tip: "Click Check link to prove that the link works", size: 10)
                case .linked: Badge(ico: .done, word: "Linked", color: Theme.accent, tip: "Telic started this AI and it answered", size: 10)
                case .failed: Badge(ico: .failed, word: "Link failed", color: Theme.agent, tip: "The last check did not work", size: 10)
                }
            }
            if !a.tested { Badge(ico: .flask, word: "Not tested", color: Theme.mute, tip: "The makers of Telic did not test this AI. Check link shows if it can start on your Mac.", size: 10) }
            if works { Badge(ico: .send, word: "Does the work", color: Theme.accent, tip: "\(a.name) gets each new note from this app", size: 10) }
        }
    }
}
