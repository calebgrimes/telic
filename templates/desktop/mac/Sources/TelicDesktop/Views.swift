import SwiftUI
import TelicCore

/// Colors. Blue is for the person, orange for the agent and the wait. Never red with green.
/// Every state also has a glyph and a word; color is the third signal.
enum Palette {
    static let blue = Color(red: 0.0, green: 0.447, blue: 0.698)       // Okabe-Ito blue
    static let orange = Color(red: 0.902, green: 0.624, blue: 0.0)     // Okabe-Ito orange
    static let nsBlue = NSColor(srgbRed: 0.0, green: 0.447, blue: 0.698, alpha: 1)
    static let nsOrange = NSColor(srgbRed: 0.902, green: 0.624, blue: 0.0, alpha: 1)
}

struct Row: Identifiable, Equatable {
    var id: String; var surface: String; var word: String; var title: String; var text: String; var queued: Bool
    var glyph: String { word == "DONE" ? "✔" : word == "DROPPED" ? "✖" : "◐" }
    var color: Color { word == "DONE" ? Palette.blue : Palette.orange }
}

struct StatusLine: Equatable { var glyph: String; var word: String; var good: Bool }

struct CardItem: Identifiable, Equatable {
    var id: String; var kind: CardKind; var surface: String; var note: String
    var text: String; var choices: [String] = []; var question: String = ""
    var part = ""; var app = ""; var you = ""; var shot: URL? = nil; var word = ""   // what the card answers: the part, its app, the person's note, its picture
}

final class Model: ObservableObject {
    @Published var rows: [Row] = []
    @Published var waiting = 0
    @Published var seconds: Int? = nil
    @Published var paused = false
    @Published var status: StatusLine? = nil
    @Published var draftNames: [String] = []
    @Published var draftText = ""
    @Published var editing = false
    @Published var pictureNote: String? = nil     // "no picture" reason, or nil when a picture is possible
    @Published var error: String? = nil
    @Published var point: String = "Alt+C"
}

struct Glyph: View {
    var text: String; var color: Color; var label: String
    var body: some View { Text(text).font(.system(size: 13, weight: .bold)).foregroundStyle(color).help(label).accessibilityLabel(label) }
}

struct CommentView: View {
    @ObservedObject var m: Model
    var send: () -> Void
    var cancel: () -> Void
    var remove: (Int) -> Void = { _ in }
    @FocusState private var focus: Bool
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 6) {
                Glyph(text: "◎", color: Palette.blue, label: "\(m.draftNames.count) part\(m.draftNames.count == 1 ? "" : "s") picked")
                Text(m.draftNames.count > 1 ? "\(m.draftNames.count)  " + (m.draftNames.first ?? "") : (m.draftNames.first ?? ""))
                    .font(.system(size: 12, weight: .semibold)).lineLimit(1).truncationMode(.tail)
                    .foregroundStyle(Palette.blue)
                Spacer()
                if let why = m.pictureNote {
                    Text("◐ no picture").font(.system(size: 11)).foregroundStyle(Palette.orange).help(why).accessibilityLabel("No picture. \(why)")
                }
            }
            if m.draftNames.count > 1 {
                // One chip per pick, numbered as on the screen; ✕ takes that one out.
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 4) {
                        ForEach(Array(m.draftNames.enumerated()), id: \.offset) { i, name in
                            HStack(spacing: 3) {
                                Text("\(i + 1)").font(.system(size: 10, weight: .bold)).foregroundStyle(Palette.blue)
                                Text(name).font(.system(size: 11)).lineLimit(1).frame(maxWidth: 110, alignment: .leading)
                                Button { remove(i) } label: { Image(systemName: "xmark").font(.system(size: 8, weight: .bold)) }
                                    .buttonStyle(.borderless).help("Take \(name) out of this note").accessibilityLabel("Remove \(name)")
                            }
                            .padding(.horizontal, 6).padding(.vertical, 3)
                            .background(Capsule().fill(Palette.blue.opacity(0.12)))
                        }
                    }
                }
            }
            TextEditor(text: $m.draftText)
                .font(.system(size: 14)).focused($focus).frame(height: 84)
                .scrollContentBackground(.hidden).padding(4)
                .background(RoundedRectangle(cornerRadius: 6).fill(Color.primary.opacity(0.06)))
                .overlay(RoundedRectangle(cornerRadius: 6).stroke(Palette.blue.opacity(0.6), lineWidth: 1))
                .accessibilityLabel("Your note")
            HStack {
                if let e = m.error { Text("✖ \(e)").font(.system(size: 11)).foregroundStyle(Palette.orange).lineLimit(2) }
                Spacer()
                Button(action: cancel) { Image(systemName: "xmark") }.help("Cancel (Esc)").accessibilityLabel("Cancel")
                Button(action: send) {
                    HStack(spacing: 4) { Image(systemName: "paperplane.fill"); Text("⌘↩").font(.system(size: 11)) }
                }
                .keyboardShortcut(.return, modifiers: .command).buttonStyle(.borderedProminent).tint(Palette.blue)
                .help(m.editing ? "Save the note (Command+Return)" : "Send the note (Command+Return). The wait starts when Point ends.")
                .accessibilityLabel(m.editing ? "Save" : "Send")
            }
        }
        .padding(12).frame(width: 340)
        .background(RoundedRectangle(cornerRadius: 12).fill(.regularMaterial))
        .overlay(RoundedRectangle(cornerRadius: 12).stroke(Palette.blue, lineWidth: 1.5))
        .onAppear { focus = true }
    }
}

struct ChipView: View {
    @ObservedObject var m: Model
    var open: () -> Void
    var body: some View {
        Button(action: open) {
            HStack(spacing: 6) {
                if m.waiting > 0 {
                    Glyph(text: m.paused ? "⏸" : "◐", color: Palette.orange, label: m.paused ? "Paused" : "Waiting")
                    Text("\(m.waiting)").font(.system(size: 12, weight: .bold))
                    if let s = m.seconds, !m.paused { Text("\(s)s").font(.system(size: 12).monospacedDigit()) }
                }
                if let st = m.status {
                    Glyph(text: st.glyph, color: st.good ? Palette.blue : Palette.orange, label: st.word)
                    Text(st.word).font(.system(size: 11))
                }
            }
            .padding(.horizontal, 10).padding(.vertical, 5)
            .background(Capsule().fill(.regularMaterial))
            .overlay(Capsule().stroke(m.status?.good == true && m.waiting == 0 ? Palette.blue : Palette.orange, lineWidth: 1.5))
        }
        .buttonStyle(.plain)
        .help("\(m.waiting) note\(m.waiting == 1 ? "" : "s") waiting. Click to open the notes list.")
        .accessibilityLabel("\(m.waiting) notes waiting\(m.seconds.map { ", \($0) seconds left" } ?? "")\(m.status.map { ". \($0.word)" } ?? "")")
    }
}

struct ListView: View {
    @ObservedObject var m: Model
    var edit: (Row) -> Void
    var delete: (Row) -> Void
    var deleteAll: () -> Void
    var sendNow: () -> Void
    var close: () -> Void
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Glyph(text: "◎", color: Palette.blue, label: "Notes")
                Text("\(m.rows.count)").font(.system(size: 12, weight: .bold))
                Spacer()
                Button(action: sendNow) { Image(systemName: "paperplane.fill") }.help("Send now").accessibilityLabel("Send now").disabled(m.waiting == 0)
                Button(action: deleteAll) { Image(systemName: "trash") }.help("Delete all waiting notes").accessibilityLabel("Delete all").disabled(m.waiting == 0)
                Button(action: close) { Image(systemName: "xmark") }.help("Close (Esc)").accessibilityLabel("Close")
            }
            if m.rows.isEmpty { Text("No notes yet.").font(.system(size: 12)).foregroundStyle(.secondary) }
            ScrollView {
                VStack(alignment: .leading, spacing: 6) {
                    ForEach(m.rows) { r in
                        HStack(alignment: .top, spacing: 6) {
                            Glyph(text: r.glyph, color: r.color, label: r.word)
                            Text(r.word).font(.system(size: 10, weight: .bold)).foregroundStyle(r.color).frame(width: 58, alignment: .leading)
                            VStack(alignment: .leading, spacing: 1) {
                                Text(r.title).font(.system(size: 11, weight: .semibold)).lineLimit(1)
                                Text(r.text).font(.system(size: 12)).lineLimit(2)
                            }
                            Spacer(minLength: 4)
                            if r.queued {
                                Button { edit(r) } label: { Image(systemName: "pencil") }.buttonStyle(.borderless).help("Edit").accessibilityLabel("Edit")
                                Button { delete(r) } label: { Image(systemName: "trash") }.buttonStyle(.borderless).help("Delete").accessibilityLabel("Delete")
                            }
                        }
                    }
                }
            }.frame(maxHeight: 260)
        }
        .padding(12).frame(width: 380)
        .background(RoundedRectangle(cornerRadius: 12).fill(.regularMaterial))
        .overlay(RoundedRectangle(cornerRadius: 12).stroke(Color.primary.opacity(0.25), lineWidth: 1))
    }
}

/// The words typed in one card, and the side its pointer is on. A plain object, because @State is a macro that the Command Line Tools cannot build.
final class TextBox: ObservableObject { @Published var text = ""; @Published var tail: Edge? = nil }

/// The Telic mark: the logo's two open triangles, white over orange, for a dark card.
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
            ctx.fill(path(Self.up), with: .color(.white)); ctx.fill(path(Self.down), with: .color(Palette.orange))
        }
        .frame(width: 19 * scale, height: 16 * scale).accessibilityLabel("Claude")
    }
}

/// What comes back on a note, as a dark speech bubble at the part: the part's picture and name, the state badge,
/// the person's own note, Claude's words, then a reply bar or the answer choices.
struct CardView: View {
    var item: CardItem
    @ObservedObject var box: TextBox
    var reply: (String) -> Void       // the person's words: a reply, or the text answer
    var choose: (String) -> Void      // a choice button
    var dismiss: () -> Void
    var size = CardTextSize.system     // the person's text size choice: every font, the width and the picture grow with it
    var mic: (() -> Void)? = nil       // the dictation button; nil hides it (no engine or no key chosen in Settings)
    var zoom: (NSImage?) -> Void = { _ in }   // the pointer enters (image) or leaves (nil) the small picture: the controller shows or hides the large one
    static let sky = Color(red: 0.337, green: 0.706, blue: 0.914)   // Okabe-Ito sky blue: the blue that reads on a dark card
    let mute = Color(white: 0.64)
    var word: String { item.word }
    var p: CGFloat { NSFont.systemFontSize + size.bump }   // the main text: the system size, or more
    var s: CGFloat { p - 1 }                               // the small lines
    var k: CGFloat { size.scale(base: Double(NSFont.systemFontSize)) }
    var badge: (glyph: String, word: String, color: Color) {
        switch item.kind { case .done: ("✔", "done", Self.sky); case .question: ("?", "asks", Palette.orange); case .reply: word == "DONE" ? ("✔", "done", Self.sky) : ("◐", "working", Palette.orange) }
    }
    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 10) {
                thumb
                VStack(alignment: .leading, spacing: 1) {
                    Text(item.part.isEmpty ? "Your note" : item.part).font(.system(size: p, weight: .semibold)).lineLimit(1)
                    if !item.app.isEmpty { Text(item.app).font(.system(size: s)).foregroundStyle(mute).lineLimit(1) }
                }
                Spacer(minLength: 4)
                Text("\(badge.glyph) \(badge.word)").font(.system(size: s, weight: .bold)).foregroundStyle(badge.color)
                    .padding(.horizontal, 8).padding(.vertical, 2).background(Capsule().fill(badge.color.opacity(0.18)))
                    .accessibilityLabel(badge.word == "done" ? "Done" : item.kind == .question ? "Claude asks" : "Claude is working")
                if item.kind != .done {
                    Button(action: dismiss) { Image(systemName: "xmark").font(.system(size: s, weight: .semibold)).foregroundStyle(mute) }
                        .buttonStyle(.borderless).help("Hide").accessibilityLabel("Hide")
                }
            }
            if !item.you.isEmpty, item.kind != .question {
                Text(item.you).font(.system(size: s)).foregroundStyle(mute).lineLimit(2)
                    .padding(.leading, 8).overlay(Rectangle().fill(Self.sky).frame(width: 3), alignment: .leading)
                    .help("Your note").accessibilityLabel("Your note: \(item.you)")
            }
            HStack(alignment: .top, spacing: 8) {
                TelicMark(scale: k).padding(.top, 2)
                ScrollView { Text(item.kind == .question ? item.question : item.text).font(.system(size: p)).textSelection(.enabled).frame(maxWidth: .infinity, alignment: .leading) }
                    .frame(maxHeight: 150 * k).fixedSize(horizontal: false, vertical: true)
            }
            if item.kind == .question, !item.choices.isEmpty {
                HStack(spacing: 6) {
                    ForEach(item.choices, id: \.self) { c in
                        Button { choose(c) } label: {
                            Text(c).font(.system(size: p, weight: .semibold)).foregroundStyle(Self.sky)
                                .padding(.horizontal, 11).padding(.vertical, 4).background(Capsule().fill(Self.sky.opacity(0.18))).contentShape(Capsule())
                        }.buttonStyle(.plain)
                    }
                }
            }
            bar
        }
        .padding(12).frame(width: 340 * k)
        .foregroundStyle(Color(white: 0.95))
        .background(Bubble(tail: box.tail).fill(Color(white: 0.115).opacity(0.97)))
        .overlay(Bubble(tail: box.tail).stroke(Color.white.opacity(0.10), lineWidth: 1))
        .padding(9)   // room for the pointer
        .environment(\.colorScheme, .dark)
    }

    @ViewBuilder var thumb: some View {
        if let u = item.shot, let img = NSImage(contentsOf: u) {
            Image(nsImage: img).resizable().aspectRatio(contentMode: .fill).frame(width: 56 * k, height: 38 * k).clipShape(RoundedRectangle(cornerRadius: 6))
                .overlay(RoundedRectangle(cornerRadius: 6).stroke(Color.white.opacity(0.15))).help("The spot you picked").accessibilityLabel("Picture of the part").accessibilityHint("Hover to see it larger")
                .overlay(HoverSpot { zoom($0 ? img : nil) })
        } else {
            RoundedRectangle(cornerRadius: 6).fill(Color.white.opacity(0.08)).frame(width: 56 * k, height: 38 * k)
                .overlay(Text("◎").font(.system(size: 16 * k)).foregroundStyle(mute)).accessibilityHidden(true)
        }
    }

    var bar: some View {
        HStack(spacing: 8) {
            Image(systemName: "arrowshape.turn.up.left").font(.system(size: s)).foregroundStyle(mute)
            TextField(item.kind == .question ? (item.choices.isEmpty ? "Your answer" : "Or type an answer") : item.kind == .done ? "Not right? Reply" : "Reply",
                      text: $box.text).textFieldStyle(.plain).font(.system(size: p)).onSubmit(go)
            if let mic {
                Button(action: mic) { Image(systemName: "mic").font(.system(size: p + 1)).foregroundStyle(mute) }
                    .buttonStyle(.borderless).help("Dictate your reply").accessibilityLabel("Dictate")
            }
            if !box.text.trimmingCharacters(in: .whitespaces).isEmpty {
                Button(action: go) { Image(systemName: "arrow.up.circle.fill").font(.system(size: p + 4)).foregroundStyle(Self.sky) }
                    .buttonStyle(.borderless).help("Send").accessibilityLabel("Send")
            } else if item.kind == .done {
                Button(action: dismiss) { Text("✔ Got it").font(.system(size: p, weight: .bold)).foregroundStyle(Self.sky) }
                    .buttonStyle(.borderless).help("Got it").accessibilityLabel("Got it")
            }
        }
        .padding(.horizontal, 10).padding(.vertical, 7)
        .background(RoundedRectangle(cornerRadius: 9).fill(Color.white.opacity(0.07)))
    }
    func go() { let t = box.text.trimmingCharacters(in: .whitespaces); if !t.isEmpty { reply(t); box.text = "" } }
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
            .clipShape(RoundedRectangle(cornerRadius: 6)).padding(8).background(Color(white: 0.115))
            .overlay(RoundedRectangle(cornerRadius: 10).stroke(Color.white.opacity(0.15))).clipShape(RoundedRectangle(cornerRadius: 10))
            .accessibilityLabel("Picture of the part, larger")
    }
}

/// The cards that wait for review, and the one on show.
final class ReviewModel: ObservableObject {
    @Published var items: [CardItem] = []
    @Published var index = 0
}

/// The review list: ‹ 1 / 3 › over one card. A card leaves the list when the person replies, answers, hides it, or presses ✔ Got it.
struct ReviewView: View {
    @ObservedObject var m: ReviewModel
    @ObservedObject var box: TextBox
    var reply: (CardItem, String) -> Void
    var dismiss: (CardItem) -> Void
    var close: () -> Void
    var moved: () -> Void
    var size = CardTextSize.system
    var zoom: (NSImage?) -> Void = { _ in }   // the same large picture as on a card
    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                step("chevron.left", "Back", -1)
                Text(m.items.isEmpty ? "" : "\(min(m.index, m.items.count - 1) + 1) / \(m.items.count)").font(.system(size: NSFont.systemFontSize - 1 + size.bump, weight: .semibold).monospacedDigit())
                    .foregroundStyle(Color(white: 0.75)).accessibilityLabel("Change \(m.index + 1) of \(m.items.count)")
                step("chevron.right", "Next", 1)
                Spacer()
                Button(action: close) { Image(systemName: "xmark").font(.system(size: NSFont.systemFontSize - 2 + size.bump, weight: .semibold)).foregroundStyle(Color(white: 0.64)) }
                    .buttonStyle(.borderless).help("Close the review; the count stays in the menu bar").accessibilityLabel("Close")
            }
            .padding(.horizontal, 20).padding(.top, 10)
            if m.items.indices.contains(m.index) {
                let item = m.items[m.index]
                CardView(item: item, box: box, reply: { reply(item, $0) }, choose: { reply(item, $0) }, dismiss: { dismiss(item) }, size: size, zoom: zoom).id(item.id)
            }
        }
        .background(RoundedRectangle(cornerRadius: 18).fill(Color(white: 0.07).opacity(0.94)))
        .environment(\.colorScheme, .dark)
    }
    func step(_ icon: String, _ word: String, _ d: Int) -> some View {
        Button { m.index = (m.index + d + m.items.count) % max(1, m.items.count); box.text = ""; moved() } label: {
            Image(systemName: icon).font(.system(size: NSFont.systemFontSize - 1 + size.bump, weight: .bold)).foregroundStyle(Color(white: 0.8))
        }.buttonStyle(.borderless).disabled(m.items.count < 2).help(word).accessibilityLabel(word)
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
    @Published var wait = 20
    @Published var picture = true
    @Published var excerpt = true
    @Published var cardText = CardTextSize.system
    @Published var engine = ""         // "", "superwhisper" or "wisprflow"
    @Published var dictKey = "none"
    @Published var recordingDict = false
}

/// Settings, in the same plain rows as the Settings panel in a Telic page: a symbol, a short name, the control. Details are in the hover text.
struct SettingsView: View {
    @ObservedObject var s: SettingsModel
    @ObservedObject var p: PermissionModel
    var record: () -> Void
    var reset: () -> Void
    var changed: () -> Void
    var permissions: () -> Void
    var recordDict: () -> Void = {}
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 8) {
                Image(systemName: "gearshape").foregroundStyle(Palette.blue).accessibilityHidden(true)
                Text("Settings").font(.system(size: 15, weight: .semibold))
            }
            row("keyboard", "Point key", "Press this key over any app to point at a part. It is the same key in every Telic page.") {
                Button(action: record) {
                    Text(s.recording ? "Press a key…" : s.key).font(.system(size: 13, weight: .semibold, design: .rounded)).frame(minWidth: 96)
                }
                .buttonStyle(.bordered).tint(s.recording ? Palette.orange : Palette.blue)
                .help(s.recording ? "Press Control, Option or Command with a letter or digit, or F1 to F12. Esc cancels." : "Click, then press the new key")
                .accessibilityLabel(s.recording ? "Press the new Point key" : "Point key \(s.key). Click to change it.")
                Button(action: reset) { Image(systemName: "arrow.uturn.backward") }
                    .help("Default: Option+C").accessibilityLabel("Default Point key, Option+C")
            }
            if let p = s.problem { Text("✖ \(p)").font(.system(size: 11)).foregroundStyle(Palette.orange).fixedSize(horizontal: false, vertical: true) }
            row("timer", "Wait before sending", "After your last note, Telic waits this long, then sends all notes at once. A new note starts the wait again.") {
                Stepper(value: $s.wait, in: 5...600, step: 5) { Text("\(s.wait) s").monospacedDigit() }
                    .onChange(of: s.wait) { changed() }.accessibilityLabel("Wait before sending, \(s.wait) seconds")
            }
            row("camera", "Picture of the part", "A small picture of the part goes with the note. It stays on this Mac. It needs Screen Recording.") {
                Toggle("", isOn: $s.picture).labelsHidden().toggleStyle(.switch).tint(Palette.blue).onChange(of: s.picture) { changed() }
            }
            row("text.quote", "A little of its text", "A short piece of the part's own text goes with the note, so the worker can find it.") {
                Toggle("", isOn: $s.excerpt).labelsHidden().toggleStyle(.switch).tint(Palette.blue).onChange(of: s.excerpt) { changed() }
            }
            row("textformat.size", "Card text size", "The text on the cards that come back. System is the Mac's own text size. Larger and Largest grow the text and the card together.") {
                Picker("", selection: $s.cardText) { ForEach(CardTextSize.allCases, id: \.self) { Text($0.label).tag($0) } }
                    .labelsHidden().pickerStyle(.menu).frame(width: 110).onChange(of: s.cardText) { changed() }
                    .accessibilityLabel("Card text size, \(s.cardText.label)")
            }
            row("mic", "Dictation", "A mic button on each card presses your dictation app's key for you. Pick the app, then record the key it listens for (set in that app).") {
                Picker("", selection: $s.engine) { Text("Off").tag(""); Text("Superwhisper").tag("superwhisper"); Text("Wispr Flow").tag("wisprflow") }
                    .labelsHidden().pickerStyle(.menu).frame(width: 130).onChange(of: s.engine) { changed() }
                    .accessibilityLabel("Dictation app, \(s.engine.isEmpty ? "off" : s.engine)")
            }
            if !s.engine.isEmpty {
                row("keyboard", "Dictation key", "The key your dictation app listens for. Click, then press it. Esc cancels.") {
                    Button(action: recordDict) { Text(s.recordingDict ? "Press a key…" : s.dictKey).font(.system(size: 13, weight: .semibold, design: .rounded)).frame(minWidth: 96) }
                        .buttonStyle(.bordered).tint(s.recordingDict ? Palette.orange : Palette.blue)
                        .accessibilityLabel(s.recordingDict ? "Press the dictation key" : "Dictation key \(s.dictKey). Click to change it.")
                }
            }
            Divider()
            HStack(spacing: 10) {
                Button(action: permissions) { Label("Permissions", systemImage: "lock.shield") }
                Spacer()
                Glyph(text: p.ax ? "✔" : "◐", color: p.ax ? Palette.blue : Palette.orange, label: p.ax ? "Accessibility is on" : "Accessibility is off")
                Image(systemName: "accessibility").foregroundStyle(p.ax ? Palette.blue : Palette.orange).accessibilityHidden(true)
                Glyph(text: p.scr ? "✔" : "◐", color: p.scr ? Palette.blue : Palette.orange, label: p.scr ? "Screen Recording is on" : "Screen Recording is off")
                Image(systemName: "rectangle.dashed.badge.record").foregroundStyle(p.scr ? Palette.blue : Palette.orange).accessibilityHidden(true)
            }.help("Accessibility: \(p.ax ? "on" : "off"). Screen Recording: \(p.scr ? "on" : "off"). Click Permissions to fix one.")
        }.padding(18).frame(width: 380)
    }
    func row<C: View>(_ icon: String, _ name: String, _ why: String, @ViewBuilder _ control: () -> C) -> some View {
        HStack(spacing: 10) {
            Image(systemName: icon).frame(width: 20).foregroundStyle(Palette.blue).accessibilityHidden(true)
            Text(name).font(.system(size: 13))
            Spacer()
            control()
        }.help(why).accessibilityElement(children: .contain).accessibilityHint(why)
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
            HStack { Glyph(text: p.all ? "✔" : "◎", color: Palette.blue, label: p.all ? "Telic can point at other apps" : "Telic desktop"); Text(p.all ? "Telic can point at other apps" : "Telic needs one permission to point at other apps").font(.system(size: 14, weight: .semibold)) }
            row(ok: p.ax, name: "Accessibility", pane: "System Settings > Privacy & Security > Accessibility",
                why: "Needed: it tells Telic what is under the pointer.", url: "Privacy_Accessibility")
            row(ok: p.scr, name: "Screen Recording", pane: "System Settings > Privacy & Security > Screen & System Audio Recording",
                why: "Optional: a picture of the part. Without it, notes go with no picture (◐ no picture).", url: "Privacy_ScreenCapture")
            if !p.all {
                VStack(alignment: .leading, spacing: 4) {
                    Text("Switch on, but still off here?").font(.system(size: 12, weight: .semibold))
                    Text("The switch belongs to an older Telic build. macOS ties it to one build. In the pane, select Telic Desktop, click −, then click + and pick Telic Desktop in your Applications folder. Screen Recording also needs Restart.")
                        .font(.system(size: 11)).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                }
            }
            HStack {
                Text("Telic changes no setting. This card updates by itself.").font(.system(size: 11)).foregroundStyle(.secondary)
                Spacer()
                Button(action: restart) { Label("Restart", systemImage: "arrow.clockwise") }.help("Quit Telic and open it again")
                Button("Close", action: done)
            }
        }.padding(16).frame(width: 460)
    }
    func row(ok: Bool, name: String, pane: String, why: String, url: String) -> some View {
        HStack(alignment: .top, spacing: 8) {
            Glyph(text: ok ? "✔" : "◐", color: ok ? Palette.blue : Palette.orange, label: ok ? "\(name) is on" : "\(name) is off")
            VStack(alignment: .leading, spacing: 2) {
                Text("\(name): \(ok ? "on" : "off")").font(.system(size: 13, weight: .semibold))
                Text(pane).font(.system(size: 11)).textSelection(.enabled)
                Text(why).font(.system(size: 11)).foregroundStyle(.secondary)
            }
            Spacer()
            if !ok { Button("Open the pane") { open(url) } }
        }
    }
}
