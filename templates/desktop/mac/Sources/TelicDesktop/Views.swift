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

enum CardKind { case reply, question, done }
struct CardItem: Identifiable, Equatable {
    var id: String; var kind: CardKind; var surface: String; var note: String
    var text: String; var choices: [String] = []; var question: String = ""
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

/// The words typed in one card. A plain object, because @State is a macro that the Command Line Tools cannot build.
final class TextBox: ObservableObject { @Published var text = "" }

struct CardView: View {
    var item: CardItem
    @ObservedObject var box: TextBox
    var reply: (String) -> Void       // the person's words: a reply, or the text answer
    var choose: (String) -> Void      // a choice button
    var dismiss: () -> Void
    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 6) {
                if item.kind == .done {
                    Text("✔ DONE").font(.system(size: 13, weight: .heavy)).foregroundStyle(Palette.blue)
                        .padding(.horizontal, 6).padding(.vertical, 2)
                        .overlay(RoundedRectangle(cornerRadius: 4).stroke(Palette.blue, lineWidth: 2)).rotationEffect(.degrees(-4))
                        .accessibilityLabel("Done")
                } else {
                    Glyph(text: "✳", color: Palette.orange, label: "Claude")
                    if item.kind == .question { Glyph(text: "?", color: Palette.orange, label: "A question") }
                }
                Spacer()
                Button(action: dismiss) { Image(systemName: item.kind == .done ? "checkmark" : "xmark") }
                    .buttonStyle(.borderless).help(item.kind == .done ? "Got it" : "Close").accessibilityLabel(item.kind == .done ? "Got it" : "Close")
            }
            ScrollView { Text(item.kind == .question ? item.question : item.text).font(.system(size: 13)).textSelection(.enabled).frame(maxWidth: .infinity, alignment: .leading) }
                .frame(maxHeight: 130)
            if item.kind == .question, !item.choices.isEmpty {
                HStack { ForEach(item.choices, id: \.self) { c in Button(c) { choose(c) }.buttonStyle(.bordered).tint(Palette.blue) } }
            }
            if item.kind != .done, item.choices.isEmpty {
                HStack {
                    TextField(item.kind == .question ? "Your answer" : "Reply", text: $box.text).textFieldStyle(.roundedBorder).onSubmit(go)
                    Button(action: go) { Image(systemName: "arrow.up.circle.fill") }.buttonStyle(.borderless).foregroundStyle(Palette.blue)
                        .help("Send").accessibilityLabel("Send").disabled(box.text.trimmingCharacters(in: .whitespaces).isEmpty)
                }
            }
        }
        .padding(12).frame(width: 320)
        .background(RoundedRectangle(cornerRadius: 12).fill(.regularMaterial))
        .overlay(RoundedRectangle(cornerRadius: 12).stroke(item.kind == .done ? Palette.blue : Palette.orange, style: StrokeStyle(lineWidth: 1.5, dash: item.kind == .question ? [6, 3] : [])))
    }
    func go() { let t = box.text.trimmingCharacters(in: .whitespaces); if !t.isEmpty { reply(t); box.text = "" } }
}

/// What the Settings window shows. The Controller owns the saving.
final class SettingsModel: ObservableObject {
    @Published var key = "⌥P"
    @Published var recording = false
    @Published var problem: String? = nil
    @Published var wait = 20
    @Published var picture = true
    @Published var excerpt = true
}

/// Settings, in the same plain rows as the Settings panel in a Telic page: a symbol, a short name, the control. Details are in the hover text.
struct SettingsView: View {
    @ObservedObject var s: SettingsModel
    @ObservedObject var p: PermissionModel
    var record: () -> Void
    var reset: () -> Void
    var changed: () -> Void
    var permissions: () -> Void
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
