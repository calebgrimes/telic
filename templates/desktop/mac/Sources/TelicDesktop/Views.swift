import SwiftUI
import TelicCore

/// Colors. Blue is for the person and for done, orange for the agent and the wait. Never red with green.
/// Every state also has an icon and a word; color is the third signal.
enum Palette {
    static let blue = Color(red: 0.0, green: 0.447, blue: 0.698)       // Okabe-Ito blue
    static let orange = Color(red: 0.902, green: 0.624, blue: 0.0)     // Okabe-Ito orange
    static let nsBlue = NSColor(srgbRed: 0.0, green: 0.447, blue: 0.698, alpha: 1)
    static let nsOrange = NSColor(srgbRed: 0.902, green: 0.624, blue: 0.0, alpha: 1)
}

/// The one Telic look, "Native frost" (look B on the Design canvas, 2026-12-21): a light frosted panel, or a dark one.
/// Every color has a light and a dark value; the Appearance setting (System, Light, Dark) picks which one shows.
enum Theme {
    static func dyn(_ light: NSColor, _ dark: NSColor) -> NSColor {
        NSColor(name: nil) { $0.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua ? dark : light }
    }
    static func rgb(_ r: CGFloat, _ g: CGFloat, _ b: CGFloat, _ a: CGFloat = 1) -> NSColor { NSColor(srgbRed: r / 255, green: g / 255, blue: b / 255, alpha: a) }
    static let nsSurface = dyn(rgb(248, 248, 250), rgb(38, 38, 42))
    static let surface = Color(nsColor: nsSurface)
    static let ink = Color(nsColor: dyn(rgb(29, 29, 31), rgb(242, 242, 242)))
    static let mute = Color(nsColor: dyn(rgb(92, 92, 99), rgb(168, 168, 174)))
    static let accent = Color(nsColor: dyn(rgb(0, 114, 178), rgb(86, 180, 233)))       // blue: the person, the main action, done
    static let accentInk = Color(nsColor: dyn(.white, rgb(8, 32, 45)))                  // text on the blue
    static let agent = Color(nsColor: dyn(rgb(154, 91, 0), rgb(230, 159, 0)))          // orange that reads as text on each surface
    static let field = Color(nsColor: dyn(.white, .init(white: 1, alpha: 0.07)))
    static let fieldEdge = Color(nsColor: dyn(.init(white: 0, alpha: 0.12), .init(white: 1, alpha: 0.14)))
    static let well = Color(nsColor: dyn(.init(white: 0, alpha: 0.04), .init(white: 1, alpha: 0.05)))
    static let ghost = Color(nsColor: dyn(.init(white: 0, alpha: 0.06), .init(white: 1, alpha: 0.09)))
    static let edge = Color(nsColor: dyn(.init(white: 0, alpha: 0.10), .init(white: 1, alpha: 0.12)))
    static let frame = Color(nsColor: dyn(rgb(226, 229, 235), rgb(22, 22, 24)))         // the review frame around a card
}

/// The frost: the Mac's own blur of what is behind the panel, under a light tint of the surface color.
struct FrostView: NSViewRepresentable {
    func makeNSView(context: Context) -> NSVisualEffectView {
        let v = NSVisualEffectView(); v.material = .popover; v.blendingMode = .behindWindow; v.state = .active; return v
    }
    func updateNSView(_ v: NSVisualEffectView, context: Context) {}
}

/// A Native frost panel: blur, the surface tint, a hairline edge.
struct Frost<S: Shape>: ViewModifier {
    var shape: S
    func body(content: Content) -> some View {
        content.foregroundStyle(Theme.ink)
            .background(ZStack { FrostView(); shape.fill(Theme.surface.opacity(0.88)) }.clipShape(shape))
            .overlay(shape.stroke(Theme.edge, lineWidth: 1))
    }
}
extension View {
    func frost(_ radius: CGFloat = 12) -> some View { modifier(Frost(shape: RoundedRectangle(cornerRadius: radius))) }
}

extension Image {
    /// The small picture of a part: it fills its box. clipShape cuts only what you see, so without contentShape a wide picture takes the clicks of the buttons beside it.
    func thumb(_ w: CGFloat, _ h: CGFloat) -> some View {
        resizable().aspectRatio(contentMode: .fill).frame(width: w, height: h).clipShape(RoundedRectangle(cornerRadius: 6)).contentShape(Rectangle())
    }
}

/// A round icon button with a soft disc behind it.
struct GhostStyle: ButtonStyle {
    var size: CGFloat = 26
    var tint = Theme.mute
    func makeBody(configuration: Configuration) -> some View { GhostLabel(c: configuration, size: size, tint: tint) }
    struct GhostLabel: View {
        let c: ButtonStyleConfiguration; let size: CGFloat; let tint: Color
        @Environment(\.isEnabled) var enabled
        var body: some View {
            c.label.foregroundStyle(tint)
                .frame(width: size, height: size).background(Circle().fill(Theme.ghost).opacity(c.isPressed ? 2 : 1))
                .contentShape(Circle()).opacity(enabled ? 1 : 0.35)
        }
    }
}

/// The main action: a blue button, white text on light, dark text on dark.
struct PrimaryStyle: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View { L(c: configuration) }
    struct L: View {
        let c: ButtonStyleConfiguration
        @Environment(\.isEnabled) var enabled
        var body: some View {
            c.label.font(.system(size: 13, weight: .semibold)).foregroundStyle(Theme.accentInk)
                .padding(.horizontal, 16).padding(.vertical, 7)
                .background(RoundedRectangle(cornerRadius: 8).fill(Theme.accent.opacity(c.isPressed ? 0.8 : 1)))
                .shadow(color: .black.opacity(0.15), radius: 1, y: 1)
                .contentShape(RoundedRectangle(cornerRadius: 8)).opacity(enabled ? 1 : 0.4)
        }
    }
}

/// A quiet text button: a soft capsule.
struct SoftStyle: ButtonStyle {
    var tint = Theme.ink
    func makeBody(configuration: Configuration) -> some View {
        configuration.label.font(.system(size: 12, weight: .semibold)).foregroundStyle(tint)
            .padding(.horizontal, 12).padding(.vertical, 5)
            .background(Capsule().fill(Theme.ghost).opacity(configuration.isPressed ? 2 : 1)).contentShape(Capsule())
    }
}

/// A state, as a soft capsule with its icon and word: waiting, working, asks, done, no picture.
struct Badge: View {
    var ico: Ico; var word: String; var color: Color; var tip: String; var size: CGFloat = 11
    var body: some View {
        HStack(spacing: 4) { TIcon(ico, size + 2); Text(word).font(.system(size: size, weight: .bold)) }
            .foregroundStyle(color).padding(.leading, 6).padding(.trailing, 8).padding(.vertical, 2)
            .background(Capsule().fill(color.opacity(0.16)))
            .help(tip).accessibilityElement(children: .ignore).accessibilityLabel(tip)
    }
}

/// A key name in a key cap, as in a menu: ⌥C, ⌘↩, esc.
struct KeyCap: View {
    var text: String
    var body: some View {
        Text(text).font(.system(size: 10.5, weight: .semibold, design: .rounded)).foregroundStyle(Theme.mute)
            .padding(.horizontal, 5).padding(.vertical, 1)
            .background(RoundedRectangle(cornerRadius: 4).fill(Theme.ghost))
            .overlay(RoundedRectangle(cornerRadius: 4).strokeBorder(Theme.edge))
    }
}

/// A panel's header, as in look B: a bold title, then a small line with a blue icon. Extra controls sit on the right.
struct PanelHead<Right: View>: View {
    var title: String; var line: String; var ico: Ico = .pick; var tip: String; var titleTip: String? = nil
    @ViewBuilder var right: () -> Right
    var body: some View {
        HStack(alignment: .top, spacing: 8) {
            VStack(alignment: .leading, spacing: 2) {
                Text(title).font(.system(size: 16, weight: .bold)).lineLimit(1).truncationMode(.tail).help(titleTip ?? title)
                HStack(spacing: 4) { TIcon(ico, 12).foregroundStyle(Theme.accent); Text(line).font(.system(size: 12)).foregroundStyle(Theme.mute).lineLimit(1) }
                    .help(tip).accessibilityElement(children: .combine)
            }
            Spacer(minLength: 4)
            right()
        }
    }
}

extension Request {
    /// The look of its state, with the name of the AI that has it.
    var look: (ico: Ico, word: String, color: Color, tip: String) {
        let l = state.look; if ai == "claude" { return l }
        let n = AgentLinks.named(ai).name
        return (l.ico, l.word.replacingOccurrences(of: "Claude", with: n), l.color, l.tip.replacingOccurrences(of: "Claude", with: n))
    }
}

/// Who wrote it: Telic's own mark for Claude, the AI's plain mark for another AI.
struct WorkerMark: View {
    var id: String; var scale: CGFloat = 1
    var body: some View {
        let a = AgentLinks.named(id)
        if id == "claude" { TelicMark(scale: scale).help("Claude") } else { AgentMark(a: a, size: 19 * scale).help(a.name) }
    }
}

/// How each state looks: an icon, a word, a color, and what it means. The words are the ones of the Telic pages.
extension RequestState {
    var look: (ico: Ico, word: String, color: Color, tip: String) {
        switch self {
        case .waiting: (.waiting, "Waiting", Theme.agent, "Not sent yet. It goes when the wait ends, or press Send.")
        case .held: (.failed, "Not sent", Theme.agent, "The send did not work. Press Send to try again.")
        case .working: (.working, "With Claude", Theme.accent, "Claude has it")
        case .asks: (.asks, "Asks you", Theme.agent, "Claude needs your answer")
        case .answered: (.reply, "Answered", Theme.accent, "Claude answered your last reply and did not change its result")
        case .done: (.done, "Done", Theme.accent, "The change is made")
        case .failed: (.failed, "Failed", Theme.agent, "It did not work. Reply to try again.")
        case .dropped: (.cancel, "Dropped", Theme.mute, "This change was stopped")
        }
    }
}

struct StatusLine: Equatable {
    var glyph: String; var word: String; var good: Bool
    var ico: Ico { glyph == "✔" ? .done : glyph == "✖" ? .cancel : glyph == "⏸" ? .pause : .working }
}

struct CardItem: Identifiable, Equatable {
    var id: String; var kind: CardKind; var surface: String; var note: String
    var text: String; var choices: [String] = []; var question: String = ""
    var part = ""; var app = ""; var you = ""; var shot: URL? = nil; var word = ""; var ai = "claude"   // what the card answers: the part, its app, the person's note, its picture
}

final class Model: ObservableObject {
    @Published var requests: [Request] = []
    @Published var tab = RequestTab.all
    @Published var picked = Set<String>()
    @Published var open: String? = nil            // the request whose conversation shows; nil: the list
    @Published var cursor: String? = nil          // the row that the arrow keys are on
    @Published var talk: [TalkLine] = []
    @Published var question: Store.Question? = nil
    @Published var thumb: URL? = nil
    @Published var undo: String? = nil
    @Published var panelError: String? = nil
    @Published var notice: String? = nil         // a file was damaged: it shows until the person closes it
    @Published var minute = 0                     // the ages on the rows are drawn again when it changes
    let sight = Sighting()
    var list: RequestList { RequestList(requests, tab: tab, picked: picked) }
    var current: Request? { requests.first { $0.id == open } }

    @Published var waiting = 0
    @Published var seconds: Int? = nil
    @Published var paused = false
    @Published var manual = false                 // Send after: only when I press Send
    @Published var held = false                   // the last send did not work
    @Published var canDictate = false
    @Published var draftShot: NSImage? = nil      // the picture of the first picked part
    @Published var status: StatusLine? = nil
    @Published var draftNames: [String] = []
    @Published var draftText = ""
    @Published var editing = false
    @Published var pictureNote: String? = nil     // "no picture" reason, or nil when a picture is possible
    @Published var error: String? = nil
    @Published var point: String = "Alt+C"
}

/// Where the rows of the list are now, so that a row counts as seen only when it is on the screen. Not published: it changes with each scroll.
final class Sighting {
    var rows: [String: CGRect] = [:], height: CGFloat = 0
    var visible: [String] { rows.filter { Sight.visible(top: $0.value.minY, bottom: $0.value.maxY, height: height) }.map(\.key) }
}

/// A state icon alone, with its words in the hover text.
struct Glyph: View {
    var ico: Ico; var color: Color; var label: String; var size: CGFloat = 14
    var body: some View { TIcon(ico, size).foregroundStyle(color).help(label).accessibilityElement().accessibilityLabel(label) }
}

struct CommentView: View {
    @ObservedObject var m: Model
    var send: () -> Void
    var cancel: () -> Void
    var remove: (Int) -> Void = { _ in }
    var mic: () -> Void = {}
    @FocusState private var focus: Bool
    var n: Int { m.draftNames.count }
    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(alignment: .top, spacing: 10) {
            if let img = m.draftShot {
                Image(nsImage: img).thumb(52, 36)
                    .overlay(RoundedRectangle(cornerRadius: 6).stroke(Theme.edge)).help("The part you pointed at").accessibilityLabel("Picture of the part")
            }
            PanelHead(title: m.draftNames.first ?? "", line: n > 1 ? "\(n) parts · one note for all" : m.editing ? "Edit your note" : "1 part · Shift-click to add more",
                      tip: "\(n) part\(n == 1 ? "" : "s") picked. Shift-click another part to add it; Shift-click a picked part to take it out.",
                      titleTip: m.draftNames.joined(separator: ", ")) {
                if let why = m.pictureNote { Badge(ico: .noPicture, word: "no picture", color: Theme.agent, tip: "No picture goes with this note. \(why)") }
            }
            }
            if n > 1 {
                // One chip per pick, numbered as on the screen; ✕ takes that one out.
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 5) {
                        ForEach(Array(m.draftNames.enumerated()), id: \.offset) { i, name in
                            HStack(spacing: 5) {
                                Text("\(i + 1)").font(.system(size: 10, weight: .bold)).foregroundStyle(Theme.accentInk)
                                    .frame(width: 16, height: 16).background(Circle().fill(Theme.accent))
                                    .help("Number \(i + 1): the same number sits on its outline on the screen")
                                Text(name).font(.system(size: 11.5)).lineLimit(1).frame(maxWidth: 110, alignment: .leading).help(name)
                                Button { remove(i) } label: { TIcon(.cancel, 9) }
                                    .buttonStyle(GhostStyle(size: 16)).help("Take \(name) out of this note").accessibilityLabel("Remove \(name)")
                            }
                            .padding(.leading, 4).padding(.trailing, 3).padding(.vertical, 3)
                            .background(Capsule().fill(Theme.accent.opacity(0.13)))
                        }
                    }
                }
            }
            ZStack(alignment: .topLeading) {
                if m.draftText.isEmpty {
                    Text("What should change?").font(.system(size: 14)).foregroundStyle(Theme.mute).padding(.horizontal, 9).padding(.vertical, 8)
                        .allowsHitTesting(false)
                }
                TextEditor(text: $m.draftText)
                    .font(.system(size: 14)).focused($focus).frame(height: 84)
                    .scrollContentBackground(.hidden).padding(4)
                    .accessibilityLabel("Your note")
            }
            .background(RoundedRectangle(cornerRadius: 8).fill(Theme.field))
            .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(focus ? Theme.accent.opacity(0.7) : Theme.fieldEdge, lineWidth: 1))
            .help("Write what should change. Return makes a new line; Command+Return adds it.")
            HStack(spacing: 8) {
                if m.canDictate {
                    Button(action: mic) { TIcon(.mic, 13) }.buttonStyle(GhostStyle(size: 28))
                        .help("Dictate with your dictation app").accessibilityLabel("Dictate")
                }
                if let e = m.error {
                    HStack(spacing: 4) { TIcon(.cancel, 11); Text(e).font(.system(size: 11.5, weight: .semibold)).lineLimit(2) }
                        .foregroundStyle(Theme.agent).help(e)
                }
                Spacer()
                Button(action: cancel) { TIcon(.cancel, 13) }.buttonStyle(GhostStyle(size: 28))
                    .help("Cancel this note (Esc). Nothing is sent.").accessibilityLabel("Cancel")
                Button(action: send) {
                    HStack(spacing: 6) { Text(m.editing ? "Save" : "Add"); Text("⌘↩").font(.system(size: 11, weight: .semibold)).opacity(0.75) }
                }
                .keyboardShortcut(.return, modifiers: .command).buttonStyle(PrimaryStyle())
                .help(m.editing ? "Save the note (Command+Return)" : "Add it to Requests (Command+Return). It goes to your AI when the wait ends.")
                .accessibilityLabel(m.editing ? "Save" : "Add")
            }
        }
        .padding(14).frame(width: 360)
        .frost()
        .onAppear { focus = true }
    }
}

struct ChipView: View {
    @ObservedObject var m: Model
    var open: () -> Void
    var waits: String { m.held ? "Not sent: press Send to try again" : m.paused ? "Paused: the wait stops while a Telic panel is open" : m.manual ? "They wait until you press Send" : "Waiting to send" }
    var body: some View {
        Button(action: open) {
            HStack(spacing: 6) {
                if m.waiting > 0 {
                    Glyph(ico: m.held ? .failed : m.paused ? .pause : .waiting, color: Theme.agent, label: waits, size: 13)
                    Text("\(m.waiting)").font(.system(size: 12, weight: .bold))
                    if let s = m.seconds, !m.paused { Text("\(s)s").font(.system(size: 12).monospacedDigit()).foregroundStyle(Theme.mute) }
                }
                if let st = m.status {
                    Glyph(ico: st.ico, color: st.good ? Theme.accent : Theme.agent, label: st.word, size: 13)
                    Text(st.word).font(.system(size: 11, weight: .semibold)).foregroundStyle(st.good ? Theme.accent : Theme.agent)
                }
            }
            .padding(.horizontal, 12).padding(.vertical, 6)
            .modifier(Frost(shape: Capsule()))
            .overlay(Capsule().strokeBorder((m.status?.good == true && m.waiting == 0 ? Theme.accent : Theme.agent).opacity(0.8), lineWidth: 1.5))
        }
        .buttonStyle(.plain)
        .help("\(m.waiting) note\(m.waiting == 1 ? "" : "s") waiting\(m.seconds.map { ", sent in \($0) s" } ?? ""). \(waits). Click to open Requests.")
        .accessibilityLabel("\(m.waiting) notes waiting\(m.seconds.map { ", \($0) seconds left" } ?? "")\(m.status.map { ". \($0.word)" } ?? "")")
    }
}

/// The words typed on one request and not sent, and why the last ones were not saved. Its card and its conversation share it, so a half-typed
/// reply never moves to another request. A plain object, because @State is a macro that the Command Line Tools cannot build.
final class TextBox: ObservableObject {
    @Published var text = ""; @Published var error: String? = nil
    var typed: Bool { !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }
    /// Send the words. The field is free at once; words that were not saved come back with the reason.
    func go(_ send: (String) -> String?) {
        guard typed else { return }
        let t = text; text = ""; error = nil
        if let why = send(t.trimmingCharacters(in: .whitespacesAndNewlines)) { text = t; error = why }
    }
}
/// The side a card's pointer is on.
final class Tail: ObservableObject { @Published var edge: Edge?; init(_ e: Edge? = nil) { edge = e } }

/// The Telic mark: the logo's two open triangles, ink over orange, on a light or a dark card.
struct TelicMark: View {
    var scale: CGFloat = 1
    static let up: [(Double, Double)] = [(490, 487.73), (260.5, 487.73), (422, 208), (583.5, 487.73), (562.14, 487.73), (422, 245), (292.54, 469.23), (490, 469.23)]
    static let down: [(Double, Double)] = [(534, 355.27), (763.5, 355.27), (602, 635), (440.5, 355.27), (461.86, 355.27), (602, 598), (731.46, 373.77), (534, 373.77)]
    var body: some View {
        Canvas { ctx, size in
            let k = min(size.width / 520, size.height / 445)
            func path(_ pts: [(Double, Double)]) -> Path {
                var p = Path()
                for (i, q) in pts.enumerated() { let c = CGPoint(x: (q.0 - 250) * k, y: (q.1 - 200) * k); if i == 0 { p.move(to: c) } else { p.addLine(to: c) } }
                p.closeSubpath(); return p
            }
            ctx.fill(path(Self.up), with: .foreground); ctx.fill(path(Self.down), with: .color(Palette.orange))
        }
        .frame(width: 19 * scale, height: 16 * scale).foregroundStyle(Theme.ink).accessibilityLabel("Claude")
    }
}

/// What comes back on a note, as a frosted speech bubble at the part: the part's picture and name, the state badge,
/// the person's own note, Claude's words, then a reply bar or the answer choices.
struct CardView: View {
    var item: CardItem
    @ObservedObject var box: TextBox
    @ObservedObject var tail = Tail()
    var reply: (String) -> String?    // the person's words: a reply, or the text answer. It gives back why they were not saved, or nil.
    var choose: (String) -> Void      // a choice button
    var dismiss: () -> Void
    var size = CardTextSize.system     // the person's text size choice: every font, the width and the picture grow with it
    var mic: (() -> Void)? = nil       // the dictation button; nil hides it (no engine or no key chosen in Settings)
    var zoom: (NSImage?) -> Void = { _ in }   // the pointer enters (image) or leaves (nil) the small picture: the controller shows or hides the large one
    var who: String { AgentLinks.named(item.ai).name }
    static let sky = Theme.accent
    let mute = Theme.mute
    var word: String { item.word }
    var p: CGFloat { NSFont.systemFontSize + size.bump }   // the main text: the system size, or more
    var s: CGFloat { p - 1 }                               // the small lines
    var k: CGFloat { size.scale(base: Double(NSFont.systemFontSize)) }
    var badge: (ico: Ico, word: String, color: Color) {
        switch item.kind { case .done: (.done, "done", Self.sky); case .question: (.asks, "asks", Theme.agent); case .reply: word == "DONE" ? (.done, "done", Self.sky) : (.working, "working", Self.sky) }
    }
    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 10) {
                thumb
                VStack(alignment: .leading, spacing: 1) {
                    Text(item.part.isEmpty ? "Your note" : item.part).font(.system(size: p + 2, weight: .bold)).lineLimit(1).help(item.part.isEmpty ? "Your note" : item.part)
                    if !item.app.isEmpty { Text(item.app).font(.system(size: s)).foregroundStyle(mute).lineLimit(1).help("The app the part is in") }
                }
                Spacer(minLength: 4)
                Badge(ico: badge.ico, word: badge.word, color: badge.color,
                      tip: badge.word == "done" ? "Done: \(who) finished this change" : item.kind == .question ? "\(who) asks you a question" : "Working: \(who) has this note", size: s)
                if item.kind != .done {
                    Button(action: dismiss) { TIcon(.cancel, s - 2) }.buttonStyle(GhostStyle(size: s + 11))
                        .help(item.kind == .question ? "Hide this card. The question waits in Requests." : "Close this card. The conversation stays in Requests.").accessibilityLabel("Hide")
                }
            }
            if !item.you.isEmpty, item.kind != .question {
                Text(item.you).font(.system(size: s)).foregroundStyle(mute).lineLimit(2)
                    .padding(.leading, 8).overlay(Rectangle().fill(Self.sky).frame(width: 3), alignment: .leading)
                    .help("Your note").accessibilityLabel("Your note: \(item.you)")
            }
            HStack(alignment: .top, spacing: 8) {
                WorkerMark(id: item.ai, scale: k).padding(.top, 2)
                ScrollView { Text(item.kind == .question ? item.question : item.text).font(.system(size: p)).textSelection(.enabled).frame(maxWidth: .infinity, alignment: .leading) }
                    .frame(maxHeight: 150 * k).fixedSize(horizontal: false, vertical: true)
            }
            if item.kind == .question, !item.choices.isEmpty {
                HStack(spacing: 6) {
                    ForEach(item.choices, id: \.self) { c in
                        Button { choose(c) } label: {
                            Text(c).font(.system(size: p, weight: .semibold)).foregroundStyle(Self.sky)
                                .padding(.horizontal, 11).padding(.vertical, 4).background(Capsule().fill(Self.sky.opacity(0.16))).contentShape(Capsule())
                        }.buttonStyle(.plain).help("Answer: \(c)").accessibilityLabel("Answer \(c)")
                    }
                }
            }
            bar
            if let e = box.error { ErrorLine(text: e, size: s) }
        }
        .padding(12).frame(width: 340 * k)
        .modifier(Frost(shape: Bubble(tail: tail.edge)))
        .padding(9)   // room for the pointer
    }

    @ViewBuilder var thumb: some View {
        if let u = item.shot, let img = NSImage(contentsOf: u) {
            Image(nsImage: img).thumb(56 * k, 38 * k)
                .overlay(RoundedRectangle(cornerRadius: 6).stroke(Theme.edge)).help("The spot you picked. Hover to see it larger.").accessibilityLabel("Picture of the part").accessibilityHint("Hover to see it larger")
                .overlay(HoverSpot { zoom($0 ? img : nil) })
        } else {
            RoundedRectangle(cornerRadius: 6).fill(Theme.well).frame(width: 56 * k, height: 38 * k)
                .overlay(RoundedRectangle(cornerRadius: 6).stroke(Theme.edge))
                .overlay(TIcon(.pick, 15 * k).foregroundStyle(mute)).help("No picture of this spot").accessibilityHidden(true)
        }
    }

    var bar: some View {
        HStack(spacing: 8) {
            TIcon(.reply, s + 1).foregroundStyle(Theme.ink)
            TextField(item.kind == .question ? (item.choices.isEmpty ? "Your answer" : "Or type an answer") : item.kind == .done ? "Not right? Reply" : "Reply",
                      text: $box.text).textFieldStyle(.plain).font(.system(size: p)).onSubmit(go).help("Write back to \(who). Return sends.")
            if let mic {
                Button(action: mic) { TIcon(.mic, p - 1) }.buttonStyle(GhostStyle(size: p + 11))
                    .help("Dictate your reply with your dictation app").accessibilityLabel("Dictate")
            }
            if box.typed {
                Button(action: go) { TIcon(.send, p - 1) }.buttonStyle(GhostStyle(size: p + 11, tint: Self.sky))
                    .help("Send your reply (Return)").accessibilityLabel("Send")
            } else if item.kind == .done {
                Button(action: dismiss) { HStack(spacing: 4) { TIcon(.done, p); Text("Got it").font(.system(size: p, weight: .bold)) }.foregroundStyle(Self.sky) }
                    .buttonStyle(.borderless).help("Got it: mark as seen and close the card").accessibilityLabel("Got it")
            }
        }
        .padding(.horizontal, 10).padding(.vertical, 7)
        .background(RoundedRectangle(cornerRadius: 8).fill(Theme.field))
        .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(Theme.fieldEdge))
    }
    func go() { box.go(reply) }
}

/// A failure, in words, with its icon.
struct ErrorLine: View {
    var text: String; var size: CGFloat = 12
    var body: some View {
        HStack(alignment: .top, spacing: 5) { TIcon(.failed, size + 1); Text(text).font(.system(size: size, weight: .semibold)).fixedSize(horizontal: false, vertical: true) }
            .foregroundStyle(Theme.agent).accessibilityElement(children: .combine)
    }
}

/// Tells when the pointer is over the view. It uses its own tracking area that works in any window state, so a card panel that never takes focus still reports it.
struct HoverSpot: NSViewRepresentable {
    var changed: (Bool) -> Void
    final class V: NSView {
        var changed: (Bool) -> Void = { _ in }
        override func hitTest(_ point: NSPoint) -> NSView? { nil }   // never takes a click: the card keeps its drag and buttons
        override func updateTrackingAreas() {
            trackingAreas.forEach(removeTrackingArea)
            addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect], owner: self, userInfo: nil))
        }
        override func mouseEntered(with event: NSEvent) { changed(true) }
        override func mouseExited(with event: NSEvent) { changed(false) }
        override func viewDidMoveToWindow() { if window == nil { changed(false) } }
    }
    func makeNSView(context: Context) -> V { let v = V(); v.changed = changed; return v }
    func updateNSView(_ v: V, context: Context) { v.changed = changed }
}

/// The picture of the spot, large: aspect fit, at most 480 points wide and never past half its own pixel width.
struct ZoomPicture: View {
    var image: NSImage
    var width: CGFloat {
        let px = image.representations.map { CGFloat($0.pixelsWide) }.max() ?? image.size.width
        return max(1, min(480, px / 2))
    }
    var body: some View {
        Image(nsImage: image).resizable().aspectRatio(contentMode: .fit).frame(width: width)
            .clipShape(RoundedRectangle(cornerRadius: 6)).padding(8).background(Theme.surface)
            .overlay(RoundedRectangle(cornerRadius: 10).stroke(Theme.edge)).clipShape(RoundedRectangle(cornerRadius: 10))
            .accessibilityLabel("Picture of the part, larger")
    }
}

/// A rounded card with a small pointer on one side, toward the part it answers.
struct Bubble: Shape {
    var tail: Edge?
    func path(in r: CGRect) -> Path {
        var p = Path(roundedRect: r, cornerRadius: 14)
        let t: CGFloat = 8, at: CGFloat = 26   // pointer size, and its distance from the top or the left
        switch tail {
        case .leading?: p.move(to: CGPoint(x: r.minX, y: r.minY + at - t)); p.addLine(to: CGPoint(x: r.minX - t, y: r.minY + at)); p.addLine(to: CGPoint(x: r.minX, y: r.minY + at + t))
        case .trailing?: p.move(to: CGPoint(x: r.maxX, y: r.minY + at - t)); p.addLine(to: CGPoint(x: r.maxX + t, y: r.minY + at)); p.addLine(to: CGPoint(x: r.maxX, y: r.minY + at + t))
        case .top?: p.move(to: CGPoint(x: r.minX + at - t, y: r.minY)); p.addLine(to: CGPoint(x: r.minX + at, y: r.minY - t)); p.addLine(to: CGPoint(x: r.minX + at + t, y: r.minY))
        case .bottom?: p.move(to: CGPoint(x: r.minX + at - t, y: r.maxY)); p.addLine(to: CGPoint(x: r.minX + at, y: r.maxY + t)); p.addLine(to: CGPoint(x: r.minX + at + t, y: r.maxY))
        default: break
        }
        return p
    }
}

/// What the Settings window shows. The Controller owns the saving.
final class SettingsModel: ObservableObject {
    @Published var key = "⌥P"
    @Published var recording = false
    @Published var problem: String? = nil
    @Published var sendAfter = ""     // kit.sendAfter: "", "5", "15", "30", "60" or "0"
    @Published var normal = 20         // the wait that Normal means
    @Published var pops = true         // kit.popReplies
    @Published var picture = true
    @Published var excerpt = true
    @Published var cardText = CardTextSize.system
    @Published var engine = ""         // "", "superwhisper" or "wisprflow"
    @Published var dictKey = "none"
    @Published var recordingDict = false
    @Published var look = ""           // "", "light" or "dark": the Appearance choice ("" follows the Mac)
    @Published var appDefault = AppAccess.full
    @Published var apps: [AppRule] = []
}

/// Settings, as in look B: a header, then grouped rows of a short name and its control. Details are in the hover text.
struct SettingsView: View {
    @ObservedObject var s: SettingsModel
    @ObservedObject var p: PermissionModel
    @ObservedObject var agents: AgentsModel
    var record: () -> Void
    var reset: () -> Void
    var changed: () -> Void
    var permissions: () -> Void
    var recordDict: () -> Void = {}
    var setApp: (String, String, AppAccess?) -> Void = { _, _, _ in }
    var running: () -> [(bundle: String, name: String)] = { [] }
    var body: some View { if agents.open { AgentsView(m: agents) } else { main } }
    var main: some View {
        VStack(alignment: .leading, spacing: 12) {
            PanelHead(title: "Settings", line: "Telic Desktop · hover a row to see what it does", ico: .settings, tip: "Telic settings. They save as you change them.") { EmptyView() }
            let c = agents.worker
            do {
                group { Button { agents.one = nil; agents.open = true } label: { AgentRow(a: c, m: agents, sub: c.by, title: "\(c.name) does the work") }.buttonStyle(.plain) }
                    .help("Who does the work: see each AI and check its link")
            }
            group {
                row("Point key", "Press this key over any app to point at a part. It is the same key in every Telic page.") {
                    Button(action: record) {
                        Text(s.recording ? "Press a key…" : s.key).font(.system(size: 13, weight: .semibold, design: .rounded)).frame(minWidth: 80)
                    }
                    .buttonStyle(SoftStyle(tint: s.recording ? Theme.agent : Theme.ink))
                    .help(s.recording ? "Press Control, Option or Command with a letter or digit, or F1 to F12. Esc cancels." : "Click, then press the new key")
                    .accessibilityLabel(s.recording ? "Press the new Point key" : "Point key \(s.key). Click to change it.")
                    Button(action: reset) { TIcon(.reply, 12) }.buttonStyle(GhostStyle(size: 24))
                        .help("Back to the default key: Option+C").accessibilityLabel("Default Point key, Option+C")
                }
                if let p = s.problem {
                    HStack(spacing: 4) { TIcon(.cancel, 11); Text(p).font(.system(size: 11)).fixedSize(horizontal: false, vertical: true) }
                        .foregroundStyle(Theme.agent).padding(.horizontal, 12).padding(.bottom, 6)
                }
                line
                row("Send after", "Telic waits this long after your last request, then sends them all. The Telic pages use the same choice.") {
                    Picker("", selection: $s.sendAfter) {
                        ForEach(SharedSettings.sendAfterChoices, id: \.self) { Text($0.isEmpty ? "Normal (\(s.normal) s)" : $0 == "0" ? "Only when I press Send" : "\($0) s").tag($0) }
                    }
                    .labelsHidden().pickerStyle(.menu).frame(width: 180).onChange(of: s.sendAfter) { changed() }.accessibilityLabel("Send after")
                }
                line
                row("Pop up replies", "On: a card opens when a reply comes. Off: only the count in the menu bar changes, and the reply waits in Requests.") {
                    Toggle("", isOn: $s.pops).labelsHidden().toggleStyle(.switch).tint(Theme.accent).onChange(of: s.pops) { changed() }
                        .accessibilityLabel("Pop up replies")
                }
                line
                row("Picture of the part", "A small picture of the part goes with the note, to the AI that does the work. It needs Screen Recording.") {
                    Toggle("", isOn: $s.picture).labelsHidden().toggleStyle(.switch).tint(Theme.accent).onChange(of: s.picture) { changed() }
                        .accessibilityLabel("Picture of the part")
                }
                line
                row("A little of its text", "A short piece of the part's own text goes with the note, so the worker can find it.") {
                    Toggle("", isOn: $s.excerpt).labelsHidden().toggleStyle(.switch).tint(Theme.accent).onChange(of: s.excerpt) { changed() }
                        .accessibilityLabel("A little of its text")
                }
            }
            group {
                row("Appearance", "Light or dark panels. System follows the Mac's own setting.") {
                    Picker("", selection: $s.look) { Text("System").tag(""); Text("Light").tag("light"); Text("Dark").tag("dark") }
                        .labelsHidden().pickerStyle(.segmented).frame(width: 170).onChange(of: s.look) { changed() }
                        .accessibilityLabel("Appearance, \(s.look.isEmpty ? "System" : s.look.capitalized)")
                }
                line
                row("Card text size", "The text on the cards that come back. System is the Mac's own text size. Larger and Largest grow the text and the card together.") {
                    Picker("", selection: $s.cardText) { ForEach(CardTextSize.allCases, id: \.self) { Text($0.label).tag($0) } }
                        .labelsHidden().pickerStyle(.menu).frame(width: 110).onChange(of: s.cardText) { changed() }
                        .accessibilityLabel("Card text size, \(s.cardText.label)")
                }
                line
                row("Dictation", "A mic button on each card presses your dictation app's key for you. Pick the app, then record the key it listens for (set in that app).") {
                    Picker("", selection: $s.engine) { Text("Off").tag(""); Text("Superwhisper").tag("superwhisper"); Text("Wispr Flow").tag("wisprflow") }
                        .labelsHidden().pickerStyle(.menu).frame(width: 130).onChange(of: s.engine) { changed() }
                        .accessibilityLabel("Dictation app, \(s.engine.isEmpty ? "off" : s.engine)")
                }
                if !s.engine.isEmpty {
                    line
                    row("Dictation key", "The key your dictation app listens for. Click, then press it. Esc cancels.") {
                        Button(action: recordDict) { Text(s.recordingDict ? "Press a key…" : s.dictKey).font(.system(size: 13, weight: .semibold, design: .rounded)).frame(minWidth: 80) }
                            .buttonStyle(SoftStyle(tint: s.recordingDict ? Theme.agent : Theme.ink))
                            .help("Click, then press the key your dictation app listens for")
                            .accessibilityLabel(s.recordingDict ? "Press the dictation key" : "Dictation key \(s.dictKey). Click to change it.")
                    }
                }
            }
            group {
                row("Other apps", "What Telic may take from an app with no rule below. Each level adds to the one before it.") {
                    levelPicker($s.appDefault).onChange(of: s.appDefault) { changed() }
                        .accessibilityLabel("Other apps, \(s.appDefault.label)")
                }
                ForEach(s.apps, id: \.bundle_id) { r in
                    line
                    row(r.name, "\(r.name) (\(r.bundle_id)): \(AppAccess(r.level).tip)") {
                        levelPicker(Binding(get: { AppAccess(r.level) }, set: { setApp(r.bundle_id, r.name, $0) }))
                            .accessibilityLabel("\(r.name), \(AppAccess(r.level).label)")
                        Button { setApp(r.bundle_id, r.name, nil) } label: { TIcon(.delete, 12) }.buttonStyle(GhostStyle(size: 24))
                            .help("Remove the rule: \(r.name) follows Other apps again").accessibilityLabel("Remove the rule for \(r.name)")
                    }
                }
                line
                HStack {
                    Menu {
                        let have = Set(s.apps.map(\.bundle_id))
                        ForEach(running().filter { !have.contains($0.bundle) }, id: \.bundle) { a in
                            Button(a.name) { setApp(a.bundle, a.name, .name) }
                        }
                    } label: { Label("Add app", systemImage: "plus") }
                    .menuStyle(.borderlessButton).fixedSize()
                    .help("Give one open app its own level. It starts at Name only; change it after.")
                    Spacer()
                }.padding(.horizontal, 12).padding(.vertical, 8)
            }
            HStack(spacing: 8) {
                Button("Permissions", action: permissions).buttonStyle(SoftStyle())
                    .help("Open the permission card: Accessibility and Screen Recording")
                Spacer()
                Badge(ico: p.ax ? .done : .noPicture, word: "Accessibility", color: p.ax ? Theme.accent : Theme.agent,
                      tip: p.ax ? "Accessibility is on: Telic can see what is under the pointer" : "Accessibility is off: Telic cannot point. Click Permissions.", size: 10)
                Badge(ico: p.scr ? .done : .noPicture, word: "Screen", color: p.scr ? Theme.accent : Theme.agent,
                      tip: p.scr ? "Screen Recording is on: notes can take a picture" : "Screen Recording is off: notes go with no picture", size: 10)
            }
        }.padding(16).frame(width: 420)
    }
    func levelPicker(_ b: Binding<AppAccess>) -> some View {
        Picker("", selection: b) { ForEach(AppAccess.allCases, id: \.self) { Text("\($0.symbol) \($0.label)").tag($0).help($0.tip) } }
            .labelsHidden().pickerStyle(.menu).frame(width: 150)
    }
    var line: some View { Rectangle().fill(Theme.edge).frame(height: 1).padding(.horizontal, 12) }
    func group<C: View>(@ViewBuilder _ c: () -> C) -> some View {
        VStack(alignment: .leading, spacing: 0) { c() }.background(RoundedRectangle(cornerRadius: 8).fill(Theme.well))
    }
    func row<C: View>(_ name: String, _ why: String, @ViewBuilder _ control: () -> C) -> some View {
        HStack(spacing: 10) {
            Text(name).font(.system(size: 13))
            Spacer()
            control()
        }.padding(.horizontal, 12).padding(.vertical, 8)
        .help(why).accessibilityElement(children: .contain).accessibilityHint(why)
    }
}

/// The two permissions, read again every second while Telic runs, so a window never shows an old state.
final class PermissionModel: ObservableObject {
    @Published var ax = false
    @Published var scr = false
    var all: Bool { ax && scr }
}

struct PermissionView: View {
    @ObservedObject var p: PermissionModel
    var open: (String) -> Void
    var restart: () -> Void
    var done: () -> Void
    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            PanelHead(title: p.all ? "Telic can point at other apps" : "Telic needs a permission", line: p.all ? "Both permissions are on" : "Accessibility is needed; Screen Recording is optional",
                      ico: p.all ? .done : .settings, tip: "This card updates by itself.") { EmptyView() }
            VStack(spacing: 0) {
                row(ok: p.ax, name: "Accessibility", pane: "System Settings > Privacy & Security > Accessibility",
                    why: "Needed: it tells Telic what is under the pointer.", url: "Privacy_Accessibility")
                Rectangle().fill(Theme.edge).frame(height: 1).padding(.horizontal, 12)
                row(ok: p.scr, name: "Screen Recording", pane: "System Settings > Privacy & Security > Screen & System Audio Recording",
                    why: "Optional: a picture of the part. Without it, notes go with no picture.", url: "Privacy_ScreenCapture")
            }.background(RoundedRectangle(cornerRadius: 8).fill(Theme.well))
            if !p.all {
                VStack(alignment: .leading, spacing: 4) {
                    Text("Switch on, but still off here?").font(.system(size: 12, weight: .semibold))
                    Text("The switch belongs to an older Telic build. macOS ties it to one build. In the pane, select Telic Desktop, click −, then click + and pick Telic Desktop in your Applications folder. Screen Recording also needs Restart.")
                        .font(.system(size: 11)).foregroundStyle(Theme.mute).fixedSize(horizontal: false, vertical: true)
                }
            }
            HStack {
                Text("Telic changes no setting. This card updates by itself.").font(.system(size: 11)).foregroundStyle(Theme.mute)
                Spacer()
                Button(action: restart) { HStack(spacing: 5) { TIcon(.working, 12); Text("Restart") } }.buttonStyle(SoftStyle())
                    .help("Quit Telic and open it again. Screen Recording needs a fresh start.")
                Button("Close", action: done).buttonStyle(SoftStyle()).help("Close this card")
            }
        }.padding(16).frame(width: 470).foregroundStyle(Theme.ink)
    }
    func row(ok: Bool, name: String, pane: String, why: String, url: String) -> some View {
        HStack(alignment: .top, spacing: 10) {
            Glyph(ico: ok ? .done : .noPicture, color: ok ? Theme.accent : Theme.agent, label: ok ? "\(name) is on" : "\(name) is off", size: 16)
            VStack(alignment: .leading, spacing: 2) {
                Text("\(name): \(ok ? "on" : "off")").font(.system(size: 13, weight: .semibold))
                Text(pane).font(.system(size: 11)).foregroundStyle(Theme.mute).textSelection(.enabled)
                Text(why).font(.system(size: 11)).foregroundStyle(Theme.mute)
            }
            Spacer()
            if !ok { Button("Open the pane") { open(url) }.buttonStyle(SoftStyle(tint: Theme.accent)).help("Open \(pane)") }
        }.padding(12)
    }
}
