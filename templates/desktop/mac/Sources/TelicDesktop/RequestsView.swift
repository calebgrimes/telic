import SwiftUI
import TelicCore

/// What the Requests panel can do. The Controller does it; `RequestBook` holds the rules.
protocol RequestActions: AnyObject {
    func openTalk(_ id: String)
    func backToList()
    func closeRequests()
    func closeNotice()
    func sendNow(_ ids: [String]?)
    func editNote(_ r: Request)
    func clearRequests(_ ids: [String])
    func bringBack(_ ids: [String])
    func deleteRequests(_ ids: [String])
    func undoLast()
    func reply(_ id: String, _ text: String) -> String?
    func choose(_ id: String, _ q: Store.Question, _ choice: String) -> String?
    func box(_ id: String) -> TextBox
    func dictate()
    var canDictate: Bool { get }
    func zoom(_ img: NSImage?)
}

extension RequestTab {
    var look: (ico: Ico, word: String, tip: String) {
        switch self {
        case .all: (.notes, "All", "Every open request")
        case .needs: (.asks, "For you", "A question for you, or a new reply")
        case .waiting: (.waiting, "Waiting", "Not sent yet: what you can send")
        case .working: (.working, "Working", "An AI works on these")
        case .finished: (.done, "Finished", "Done, failed or dropped")
        case .cleared: (.archive, "Cleared", "Older conversations. Open one to read it or to go on.")
        }
    }
}

/// A check box that also shows by its shape: empty, a tick, or a bar for "some".
struct Check: View {
    var on: Bool?; var label: String; var tip: String; var act: () -> Void
    var body: some View {
        Button(action: act) {
            RoundedRectangle(cornerRadius: 4).fill(on == false ? Theme.field : Theme.accent)
                .overlay(RoundedRectangle(cornerRadius: 4).strokeBorder(on == false ? Theme.mute : .clear, lineWidth: 1.2))
                .overlay { if on == true { TIcon(.done, 11).foregroundStyle(Theme.accentInk) } else if on == nil { Capsule().fill(Theme.accentInk).frame(width: 8, height: 2) } }
                .frame(width: 16, height: 16).frame(width: 30, height: 32).contentShape(Rectangle())
        }
        .buttonStyle(.plain).help(tip).accessibilityLabel(label).accessibilityValue(on == nil ? "some" : on! ? "on" : "off").accessibilityAddTraits(.isToggle)
    }
}

/// A footer button: an icon and a word. `go`: the main one, in blue.
struct FootButton: View {
    var ico: Ico; var word: String; var tip: String; var go = false; var tint: Color? = nil; var act: () -> Void
    var body: some View {
        Button(action: act) {
            HStack(spacing: 6) { TIcon(ico, 13).foregroundStyle(tint ?? (go ? Theme.accentInk : Theme.ink)); Text(word).lineLimit(1) }.fixedSize()
                .font(.system(size: 13, weight: .semibold)).foregroundStyle(go ? Theme.accentInk : Theme.ink)
                .padding(.horizontal, 11).frame(height: 30)
                .background(RoundedRectangle(cornerRadius: 8).fill(go ? Theme.accent : Theme.ghost)).contentShape(RoundedRectangle(cornerRadius: 8))
        }.buttonStyle(.plain).help(tip).accessibilityLabel(word).accessibilityHint(tip)
    }
}

/// The one Requests panel (layout A): the list with its tabs, or one conversation in the same place.
struct RequestsView: View {
    static let size = CGSize(width: 392, height: 520)
    @ObservedObject var m: Model
    weak var c: RequestActions?
    var body: some View {
        VStack(spacing: 0) {
            if let r = m.current, let c { TalkView(m: m, r: r, box: c.box(r.id), c: c).id(r.id) } else { list }
        }
        .frame(width: Self.size.width, height: Self.size.height).frost(14)
        .accessibilityElement(children: .contain).accessibilityLabel("Requests")
    }

    @ViewBuilder var list: some View {
        let l = m.list
        HStack(spacing: 4) {
            Check(on: l.all, label: "Select all in this view", tip: "Select all in this view (⌘A)") { m.picked = l.all == true ? [] : Set(l.rows.map(\.id)) }.disabled(l.rows.isEmpty)
            Text("Requests").font(.system(size: 16, weight: .bold)).accessibilityAddTraits(.isHeader)
            Spacer()
            Button { c?.closeRequests() } label: { TIcon(.cancel, 13) }.buttonStyle(GhostStyle(size: 28)).help("Close (Esc). Nothing is lost.").accessibilityLabel("Close")
        }.padding(.leading, 6).padding(.trailing, 10).padding(.top, 10).padding(.bottom, 6)
        HStack(spacing: 3) { ForEach(RequestTab.allCases, id: \.self) { tab($0, l.counts[$0] ?? 0) }; Spacer(minLength: 0) }
            .padding(.horizontal, 10).padding(.bottom, 9)
        if let n = m.notice {
            HStack(alignment: .top, spacing: 6) {
                ErrorLine(text: n).frame(maxWidth: .infinity, alignment: .leading)
                Button { c?.closeNotice() } label: { TIcon(.cancel, 10) }.buttonStyle(GhostStyle(size: 20)).help("Close this message. The file stays where it is.").accessibilityLabel("Close this message")
            }.padding(.leading, 12).padding(.trailing, 14).padding(.bottom, 8)
        }
        if let e = m.panelError { ErrorLine(text: e).frame(maxWidth: .infinity, alignment: .leading).padding(.horizontal, 12).padding(.bottom, 8) }
        Theme.edge.frame(height: 1)
        if l.rows.isEmpty {
            VStack(spacing: 8) {
                TIcon(m.tab == .all ? .pick : .done, 26)
                Text(m.tab == .all ? "No requests yet. Press \(PointKey.parse(m.point)?.symbols ?? m.point), click a part, and say what to change." : "Nothing here").font(.system(size: 13, weight: .medium)).multilineTextAlignment(.center)
            }.foregroundStyle(Theme.mute).padding(.horizontal, 40).frame(maxWidth: .infinity, maxHeight: .infinity)
        } else {
            ScrollViewReader { sp in
                ScrollView {
                    LazyVStack(spacing: 0) { ForEach(l.rows) { row($0) } }
                }
                .coordinateSpace(.named("list"))
                .background(GeometryReader { g in Color.clear.onChange(of: g.size.height, initial: true) { m.sight.height = g.size.height } })
                .onChange(of: m.cursor, initial: true) { if let k = m.cursor { sp.scrollTo(k) } }
            }
        }
        Theme.edge.frame(height: 1)
        foot(l).padding(.horizontal, 10).frame(height: 50)
    }

    func tab(_ t: RequestTab, _ n: Int) -> some View {
        let on = t == m.tab
        return Button { m.tab = t; m.picked = []; m.cursor = nil } label: {
            HStack(spacing: 4) {
                TIcon(t.look.ico, 13)
                if on { Text(t.look.word).fixedSize() }
                Text("\(n)").monospacedDigit().fixedSize()
            }
            .font(.system(size: 12, weight: .semibold)).foregroundStyle(on ? Theme.accent : Theme.mute)
            .padding(.horizontal, 8).frame(height: 28)
            .background(RoundedRectangle(cornerRadius: 8).fill(on ? Theme.accent.opacity(0.14) : .clear)).contentShape(RoundedRectangle(cornerRadius: 8))
        }
        .buttonStyle(.plain).help("\(t.look.word): \(t.look.tip)").accessibilityLabel("\(t.look.word): \(n)").accessibilityAddTraits(on ? .isSelected : [])
    }

    func row(_ r: Request) -> some View {
        let on = m.picked.contains(r.id), new = r.unread > 0 || r.news || r.state == .asks, look = r.look
        let age = Clock.ago(r.note.created, now: Date(timeIntervalSince1970: Double(m.minute) * 60 + 59))
        return HStack(spacing: 2) {
            Check(on: on, label: "Select: \(r.note.text.prefix(80))", tip: "Select this request (Space)") { if on { m.picked.remove(r.id) } else { m.picked.insert(r.id) } }
            Button { c?.openTalk(r.id) } label: {
                HStack(spacing: 8) {
                    VStack(alignment: .leading, spacing: 4) {
                        Text(r.note.text.split(whereSeparator: \.isNewline).joined(separator: " ")).font(.system(size: 13.5, weight: new ? .bold : .medium)).lineLimit(1)
                        HStack(spacing: 7) {
                            Badge(ico: look.ico, word: look.word, color: look.color, tip: look.tip)
                            Text([r.part, age].filter { !$0.isEmpty }.joined(separator: " · ")).font(.system(size: 12)).foregroundStyle(Theme.mute).lineLimit(1)
                        }
                    }.frame(maxWidth: .infinity, alignment: .leading)
                    if r.unread > 0 {
                        Text("\(r.unread)").font(.system(size: 11, weight: .bold)).foregroundStyle(Theme.accentInk).padding(.horizontal, 5).frame(minWidth: 18, minHeight: 18)
                            .background(Capsule().fill(Theme.accent)).help("New repl\(r.unread == 1 ? "y" : "ies") from \(AgentLinks.named(r.ai).name)")
                    }
                    if r.news { Circle().fill(Theme.accent).frame(width: 9, height: 9).padding(.trailing, 4).help("New result: you did not see it yet") }
                    TIcon(.next, 13).foregroundStyle(Theme.mute)
                }.padding(.vertical, 9).contentShape(Rectangle())
            }
            .buttonStyle(.plain).help(r.note.text.count > 44 ? String(r.note.text.prefix(300)) : "Open this conversation (Return)")
            .accessibilityLabel("\(r.note.text.prefix(120)). \(look.word). \(r.part), \(age)\(r.unread > 0 ? ". \(r.unread) new" : r.news ? ". New result" : "")").accessibilityHint("Opens the conversation")
        }
        .padding(.leading, 6).padding(.trailing, 12)
        .background(on ? Theme.accent.opacity(0.12) : .clear)
        .overlay(alignment: .bottom) { Theme.edge.frame(height: 1).opacity(0.7) }
        .overlay { if m.cursor == r.id { RoundedRectangle(cornerRadius: 6).strokeBorder(Theme.accent, lineWidth: 2).padding(2).allowsHitTesting(false) } }
        .background(GeometryReader { g in
            Color.clear.onChange(of: g.frame(in: .named("list")), initial: true) { m.sight.rows[r.id] = g.frame(in: .named("list")) }.onDisappear { m.sight.rows[r.id] = nil }
        })
        .id(r.id)
    }

    @ViewBuilder func foot(_ l: RequestList) -> some View {
        HStack(spacing: 6) {
            if !l.picked.isEmpty {
                Text("\(l.picked.count) selected").font(.system(size: 13, weight: .semibold)).lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
                if !l.sendable.isEmpty { FootButton(ico: .send, word: "Send \(l.sendable.count)", tip: "Send the selected waiting requests now (⌘↩). The others keep waiting.", go: true) { c?.sendNow(l.sendable.map(\.id)) } }
                if !l.clearable.isEmpty { FootButton(ico: .archive, word: "Clear \(l.clearable.count)", tip: "Move the selected finished requests to Cleared (⌘K)") { c?.clearRequests(l.clearable.map(\.id)) } }
                if !l.restorable.isEmpty { FootButton(ico: .undo, word: "Bring back \(l.restorable.count)", tip: "Bring the selected requests back to the list (⌘B)") { c?.bringBack(l.restorable.map(\.id)) } }
                Button { c?.deleteRequests(l.picked.map(\.id)) } label: { TIcon(.delete, 14) }.buttonStyle(GhostStyle(size: 30, tint: Theme.agent))
                    .help("Delete the selected requests (⌫). You can undo.").accessibilityLabel("Delete \(l.picked.count)")
            } else if let u = m.undo {
                Text(u).font(.system(size: 13, weight: .medium)).frame(maxWidth: .infinity, alignment: .leading)
                FootButton(ico: .undo, word: "Undo", tip: "Bring them back (⌘Z)") { c?.undoLast() }
            } else {
                if !l.waiting.isEmpty {
                    FootButton(ico: .send, word: "Send \(l.waiting.count) now", tip: "Send all waiting requests now, without the wait (⌘↩)", go: true) { c?.sendNow(nil) }
                    if !m.held { Glyph(ico: .pause, color: Theme.mute, label: m.manual ? "They wait for you: Send after is set to Only when I press Send" : "They wait while this panel is open", size: 13) }
                }
                Spacer(minLength: 0)
                if !l.finished.isEmpty {
                    FootButton(ico: .archive, word: "Clear \(l.finished.count) finished", tip: "Move all finished requests to Cleared now (⌘K). Done ones that you have seen go there by themselves after two minutes.") { c?.clearRequests(l.finished.map(\.id)) }
                }
            }
        }
    }
}

/// One conversation: the person's words, the replies, what happened, and the reply field.
struct TalkView: View {
    @ObservedObject var m: Model
    var r: Request
    @ObservedObject var box: TextBox
    weak var c: RequestActions?
    @FocusState private var typing: Bool
    var hint: String {
        switch r.state {
        case .asks: m.question?.choices.isEmpty == false ? "Or type an answer" : "Type your answer"
        case .done, .answered: "Not right? Reply"
        case .failed, .dropped: "Reply to try again"
        default: "Reply"
        }
    }
    var body: some View {
        HStack(spacing: 8) {
            Button { c?.backToList() } label: { TIcon(.back, 15) }.buttonStyle(GhostStyle(size: 28)).help("Back to the list (Esc)").accessibilityLabel("Back to the list")
            thumb
            VStack(alignment: .leading, spacing: 4) {
                Text(r.part.isEmpty ? "Request" : r.part).font(.system(size: 14.5, weight: .bold)).lineLimit(1).help(r.part)
                Badge(ico: r.look.ico, word: r.look.word, color: r.look.color, tip: r.look.tip)
            }.frame(maxWidth: .infinity, alignment: .leading)
            if r.cleared {
                Button { c?.bringBack([r.id]) } label: { TIcon(.undo, 14) }.buttonStyle(GhostStyle(size: 28)).help("Bring it back to the list (⌘B)").accessibilityLabel("Bring it back to the list")
            } else if r.state.finished {
                Button { c?.clearRequests([r.id]) } label: { TIcon(.archive, 14) }.buttonStyle(GhostStyle(size: 28)).help("Clear: move it to Cleared (⌘K). You can open it again there.").accessibilityLabel("Clear")
            }
            Button { c?.deleteRequests([r.id]) } label: { TIcon(.delete, 14) }.buttonStyle(GhostStyle(size: 28, tint: Theme.agent))
                .help("Delete this request (⌘⌫). If an AI has it, it stops. You can undo.").accessibilityLabel("Delete this request")
        }.padding(10)
        Theme.edge.frame(height: 1)
        ScrollViewReader { sp in
            ScrollView {
                VStack(spacing: 10) {
                    ForEach(m.talk) { line($0) }
                    if let q = m.question, !q.choices.isEmpty { choices(q) }
                    Color.clear.frame(height: 1).id("end")
                }.padding(.horizontal, 12).padding(.top, 14).padding(.bottom, 6)
            }
            .onChange(of: m.talk, initial: true) { sp.scrollTo("end", anchor: .bottom) }
            .accessibilityLabel("Conversation")
        }.frame(maxHeight: .infinity)
        Theme.edge.frame(height: 1)
        VStack(alignment: .leading, spacing: 6) {
            if let e = box.error ?? m.panelError { ErrorLine(text: e) }
            if r.queued {
                HStack(spacing: 6) {
                    FootButton(ico: .send, word: "Send now", tip: "Send this request now, without the wait (⌘↩)", go: true) { c?.sendNow([r.id]) }
                    FootButton(ico: .edit, word: "Edit", tip: "Change the words before it goes (⌘E)") { c?.editNote(r) }
                    Spacer()
                }
            } else { field }
        }.padding(10)
    }

    var field: some View {
        HStack(spacing: 6) {
            TextField(hint, text: $box.text).textFieldStyle(.plain).font(.system(size: 13.5)).focused($typing)
                .onSubmit { go(); typing = true }.help("Return sends your reply").accessibilityLabel("Reply")
            if c?.canDictate == true {
                Button { c?.dictate() } label: { TIcon(.mic, 13) }.buttonStyle(GhostStyle(size: 26)).help("Dictate your reply with your dictation app").accessibilityLabel("Dictate")
            }
            Button { go(); typing = true } label: { TIcon(.send, 13) }.buttonStyle(GhostStyle(size: 26, tint: Theme.accent)).disabled(!box.typed)
                .help("Send your reply (Return)").accessibilityLabel("Send your reply")
        }
        .padding(.leading, 11).padding(.trailing, 5).padding(.vertical, 5)
        .background(RoundedRectangle(cornerRadius: 10).fill(Theme.field))
        .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(typing ? Theme.accent.opacity(0.7) : Theme.fieldEdge, lineWidth: 1))
        .onAppear { typing = true }
    }
    func go() { box.go { c?.reply(r.id, $0) } }

    @ViewBuilder var thumb: some View {
        if let u = m.thumb, let img = NSImage(contentsOf: u) {
            Image(nsImage: img).resizable().aspectRatio(contentMode: .fill).frame(width: 52, height: 36).clipShape(RoundedRectangle(cornerRadius: 6))
                .overlay(RoundedRectangle(cornerRadius: 6).stroke(Theme.edge)).help("The part you pointed at. Hover to see it larger.").accessibilityLabel("Picture of the part")
                .overlay(HoverSpot { [weak c] in c?.zoom($0 ? img : nil) })
        }
    }

    @ViewBuilder func line(_ l: TalkLine) -> some View {
        switch l.who {
        case .you:
            Text(l.text).font(.system(size: 13.5)).foregroundStyle(Theme.accentInk).textSelection(.enabled).padding(.horizontal, 12).padding(.vertical, 8)
                .background(UnevenRoundedRectangle(topLeadingRadius: 14, bottomLeadingRadius: 14, bottomTrailingRadius: 4, topTrailingRadius: 14).fill(Theme.accent))
                .padding(.leading, 60).frame(maxWidth: .infinity, alignment: .trailing).accessibilityLabel("You: \(l.text)")
        case .agent:
            HStack(alignment: .bottom, spacing: 8) {
                WorkerMark(id: l.by)
                Text(l.text).font(.system(size: 13.5)).textSelection(.enabled).padding(.horizontal, 12).padding(.vertical, 8)
                    .background(UnevenRoundedRectangle(topLeadingRadius: 14, bottomLeadingRadius: 4, bottomTrailingRadius: 14, topTrailingRadius: 14).fill(Theme.ghost))
            }.padding(.trailing, 36).frame(maxWidth: .infinity, alignment: .leading).accessibilityElement(children: .ignore).accessibilityLabel("\(AgentLinks.named(l.by).name): \(l.text)")
        case .sent, .end:
            HStack(spacing: 5) {
                if case .end(let s) = l.who { TIcon(s.look.ico, 12) } else { TIcon(.send, 12) }
                Text(l.text).font(.system(size: 11.5, weight: .medium))
            }.foregroundStyle(Theme.mute).accessibilityElement(children: .combine)
        }
    }

    func choices(_ q: Store.Question) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            if r.state != .asks { Text(q.text).font(.system(size: 13)).foregroundStyle(.secondary) }   // a late one: its words are higher up, above the result
            ForEach(q.choices, id: \.self) { o in
                Button { if let why = c?.choose(r.id, q, o) { box.error = why } } label: {
                    Text(o).font(.system(size: 13, weight: .semibold)).foregroundStyle(Theme.accent).multilineTextAlignment(.leading)
                        .padding(.horizontal, 13).padding(.vertical, 6).overlay(RoundedRectangle(cornerRadius: 13).strokeBorder(Theme.accent, lineWidth: 1.5)).contentShape(RoundedRectangle(cornerRadius: 13))
                }.buttonStyle(.plain).help("Answer: \(o)").accessibilityLabel("Answer \(o)")
            }
        }.padding(.leading, 27).frame(maxWidth: .infinity, alignment: .leading)
    }
}
