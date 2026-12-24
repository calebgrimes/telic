import Foundation

/// Where one request is. The same words and rules as the embed page (templates/embed/feedback-embed.html, kindOf).
public enum RequestState: String, Codable {
    case waiting, held, working, asks, answered, done, failed, dropped
    public var finished: Bool { self == .answered || ended }                      // what the Finished tab holds
    public var ended: Bool { [.done, .failed, .dropped].contains(self) }          // Answered is not an end: more work can follow

    /// - row: the ledger row now. - last: the newest message of the thread. - asked: a question of the worker is open on this request, and no newer result replaced it.
    public static func of(queued: Bool, held: Bool = false, mark: Mark = Mark(), row: LedgerRow?, last: Store.Message? = nil, asked: Bool = false) -> RequestState {
        if queued { return held ? .held : .waiting }
        if asked { return .asks }
        if let end = mark.end { return end }
        let agentLast = last?.from == "agent"
        if let base = mark.base, row?.raw == base, agentLast { return .answered }   // a reply that needed only words: the row did not move
        if row?.asks == true, last?.from != "person" { return .asks }
        if agentLast, last!.text.trimmingCharacters(in: .whitespacesAndNewlines).hasSuffix("?") { return .asks }
        return .working
    }
}

/// What the overlay remembers of one sent request. All times are ISO 8601.
public struct Mark: Codable, Equatable {
    public var sentAt: String?
    public var end: RequestState?      // done, failed or dropped, once the ledger row said so
    public var endAt: String?          // when the overlay saw that; nil for a result from before this file
    public var past: String?           // when the newest result came; it stays after a reply, so a question from before it stays closed
    public var count: Int?             // the count in ends.json at that end, or at a reply: a new count is a new result, also with the same row
    public var base: String?           // the row at the time of a reply on a finished request: that same row is not a new result
    public var seen: Bool?             // the person saw the result
    public var shown: Bool?            // the card of the result was on the screen: it is no longer news, but not read
    public var keep: Bool?             // brought back by the person: it does not clear by itself
    public var cleared: String?        // when it went to Cleared
    public var auto: Bool?             // it went there by itself, so a late reply brings it back
    public init() {}
}

/// One request, as a row of the Requests panel shows it.
public struct Request: Identifiable, Equatable {
    public var id: String              // "<surface>/<note id>"
    public var surface: String
    public var note: Note
    public var state: RequestState
    public var cleared = false
    public var unread = 0              // new replies from the worker
    public var ai = "claude"           // the AI that has it
    public var news = false            // a result with no unread reply that was not on the screen yet
    public init(surface: String, note: Note, state: RequestState, cleared: Bool = false, unread: Int = 0, news: Bool = false, ai: String = "claude") {
        self.ai = ai
        id = surface + "/" + note.id; self.news = news; self.surface = surface; self.note = note; self.state = state; self.cleared = cleared; self.unread = unread
    }
    public var queued: Bool { state == .waiting || state == .held }
    public var part: String { note.parts.map(\.name).joined(separator: ", ") }
}

public enum RequestTab: String, CaseIterable {
    case all, needs, waiting, working, finished, cleared
    public func holds(_ r: Request) -> Bool {
        if self == .cleared || r.cleared { return self == .cleared && r.cleared }
        switch self {
        case .needs: return r.state == .asks || r.unread > 0 || r.news
        case .waiting: return r.queued
        case .working: return !r.queued && !r.state.finished
        case .finished: return r.state.finished
        default: return true
        }
    }
}

/// What the panel shows for one tab and one selection, and what each button acts on.
public struct RequestList: Equatable {
    public var rows: [Request], counts: [RequestTab: Int], picked: [Request], waiting: [Request], finished: [Request]
    public init(_ all: [Request], tab: RequestTab, picked ids: Set<String>) {
        rows = all.filter(tab.holds)
        counts = Dictionary(uniqueKeysWithValues: RequestTab.allCases.map { t in (t, all.filter(t.holds).count) })
        picked = all.filter { ids.contains($0.id) }
        waiting = all.filter(\.queued)
        finished = all.filter { !$0.cleared && $0.state.ended }   // an answer in words can come before more work, so only a pick clears it
    }
    public var sendable: [Request] { picked.filter(\.queued) }
    public var clearable: [Request] { picked.filter { !$0.cleared && $0.state.finished } }
    public var restorable: [Request] { picked.filter(\.cleared) }
    /// The select-all box: true, false, or nil when only some rows of this tab are picked.
    public var all: Bool? { let n = Set(picked.map(\.id)).intersection(rows.map(\.id)).count; return n == 0 ? false : n == rows.count ? true : nil }
}

public enum Sight {
    /// A row counts as seen only when at least 8 points of it are inside the list's window (top 0, bottom `height`).
    public static func visible(top: Double, bottom: Double, height: Double) -> Bool { bottom > top && top < height - 8 && bottom > 8 }
}

/// One line of a conversation.
public struct TalkLine: Equatable, Identifiable {
    public enum Who: Equatable { case you, agent, sent, end(RequestState) }
    public var id: Int, who: Who, text: String, by = "claude"   // by: the AI that wrote it
}

/// All requests of all surfaces, and every rule of the Requests panel: send picked, clear, bring back, delete with Undo, reply, and the move to Cleared.
/// Only the overlay writes these files, so the lists live in memory; the worker's files (ledger, threads, questions) are read again on each `refresh`.
/// Files, for each surface: queue.json, .kit/notes.json, and requests.json (the marks and a delete that can still be undone).
/// A deleted note that a worker has stays in notes.json with the status "dropped": collect_notes skips it, and the worker can still read it and answer.
public final class RequestBook {
    public static let undoWait = 10.0, clearWait = 120.0
    public static let stopLine = "The person deleted this request. Stop this change, take back what is not finished, and set its row in changes.md to DROPPED. Go on with the other notes."

    struct Trash: Codable, Equatable {
        struct Item: Codable, Equatable { var id: String; var note: Note?; var tell: Bool; var row: String? }   // note: from the queue, kept here until Undo is over; row: the ledger row at the delete
        var until: String
        var items: [Item]
    }
    struct File: Codable, Equatable { var surface: String; var updated = ""; var requests: [String: Mark] = [:]; var trash: Trash? }
    struct Shelf { var file: File; var queue: [Note] = [], sent: [Note] = []; var others: [String: String] = [:]; var ledger: [String: LedgerRow] = [:], ends: [String: Store.End] = [:], threads: [String: [Store.Message]] = [:], questions: [Store.Question] = [] }
    public struct Undo: Equatable { public var text: String; public var until: Date; var cleared: [String: Mark]?; var read: [String] = [] }   // cleared: the marks from before (nil: a delete); read: the keys that the clear marked as read

    public let store: Store
    public private(set) var requests: [Request] = []
    public private(set) var undo: Undo?
    public private(set) var held = false          // the last send failed: nothing goes until the person presses Send or adds a note
    public private(set) var trouble: String?      // a failure that no caller could show; `takeTrouble` reads it once
    private var shelves: [String: Shelf] = [:]
    public private(set) var notice: String?       // stays, also after a restart, until `closeNotice`
    private var seenList: [String] = [], seen = Set<String>(), seenRead = false
    private var rings: [String: Bool] = [:]       // surface: a worker may start for it (false: only a stop message, for a worker that runs)
    private var cache: [String: (stamp: String, value: Any)] = [:]
    private var firstRun = false

    public init(store: Store, now: Date = Date()) {
        self.store = store
        refresh(now: now)
        if firstRun, !requests.isEmpty { save { try saveSeen() } }
    }

    // MARK: reading

    public func takeTrouble() -> String? { defer { trouble = nil }; return trouble }
    /// The surfaces whose worker must hear of something (a reply, a stop), once each.
    public func takeRings() -> [String] { defer { rings = [:] }; return rings.keys.sorted() }
    /// The surfaces of the next `takeRings` that only have a stop message: no worker starts for it.
    public var stopRings: Set<String> { Set(rings.filter { !$0.value }.keys) }
    public func closeNotice() { notice = nil; save { try saveSeen() } }
    public func request(_ id: String) -> Request? { requests.first { $0.id == id } }
    public func messages(_ r: Request) -> [Store.Message] { shelves[r.surface]?.threads[r.note.id] ?? [] }
    public func row(_ r: Request) -> LedgerRow? { shelves[r.surface]?.ledger[r.note.id] }
    public func resultSeen(_ r: Request) -> Bool { seen.contains("d:" + r.id) }
    public func question(_ r: Request) -> Store.Question? { shelves[r.surface].flatMap { s in s.questions.first { asks($0, r.note.id, s) } } }
    /// The newest question of this request with no answer, also when a result came first: its choices stay in the conversation, below the result.
    public func openQuestion(_ r: Request) -> Store.Question? {
        question(r) ?? shelves[r.surface].flatMap { s in s.questions.filter { $0.answer == nil && owner($0, s)?.id == r.note.id }.max { $0.created < $1.created } }
    }
    /// The person picked a choice of a question. The worker can have gone on without it, so it hears of a late one.
    public func choose(_ r: Request, _ q: Store.Question, _ choice: String, now: Date) throws {
        try answer(r.surface, question: q.id, choice, now: now)
    }
    /// Open questions with no request to show them on: they can only be a card.
    public var looseQuestions: [(surface: String, question: Store.Question)] {
        shelves.sorted { $0.key < $1.key }.flatMap { k, s in s.questions.filter { q in q.answer == nil && owner(q, s) == nil && !isNoteID(q.point) }.map { (k, $0) } }
    }

    /// Read the worker's files again. Returns the requests that ended since the last look.
    @discardableResult
    public func refresh(now: Date) -> [Request] {
        // A file that cannot be read now (no access, a disk fault) is tried again at the next look.
        for name in store.surfaces() where shelves[name] == nil { do { shelves[name] = try load(name, now: now) } catch { trouble = "\(name) cannot be read now: \(error.localizedDescription)" } }
        var ended: [String] = []
        for name in shelves.keys.sorted() {
            read(name)
            save {
                try change(name) { s in
                    for n in s.sent where n.status != "dropped" {
                        let open = s.file.requests[n.id].map { $0.cleared != nil && $0.end == nil && $0.base != nil } == true   // cleared while Answered
                        if observe(n.id, &s, now: now) { ended.append(name + "/" + n.id) }
                        guard let m = s.file.requests[n.id], m.cleared != nil else { continue }
                        // A late reply brings back a request that went by itself, or that had no end. For the second one, a row that moved does too.
                        // An open question brings back any.
                        let late = (m.auto == true || open) && unread(name, n.id, s) > 0, moved = open && m.base == nil
                        if late || moved || s.questions.contains(where: { asks($0, n.id, s) }) {
                            s.file.requests[n.id]!.cleared = nil; s.file.requests[n.id]!.auto = nil; s.file.requests[n.id]!.seen = nil
                        }
                    }
                }
            }
        }
        if let u = undo, now >= u.until { undo = nil }
        finishDeletes(now: now)
        list()
        return requests.filter { ended.contains($0.id) }
    }

    private func list() {
        requests = shelves.flatMap { name, s in
            s.queue.map { Request(surface: name, note: $0, state: .of(queued: true, held: held, row: nil)) }
            + s.sent.filter { $0.status != "dropped" }.map { n in
                let m = s.file.requests[n.id] ?? Mark()
                let st = state(n, s), un = unread(name, n.id, s)
                return Request(surface: name, note: n, state: st, cleared: m.cleared != nil, unread: un,
                               news: (st == .done || st == .failed) && un == 0 && m.seen != true && m.shown != true && m.cleared == nil, ai: s.others[n.id] ?? "claude")
            }
        }.sorted { ($0.note.created, $0.id) > ($1.note.created, $1.id) }
    }

    private func state(_ n: Note, _ s: Shelf) -> RequestState {
        .of(queued: false, mark: s.file.requests[n.id] ?? Mark(), row: s.ledger[n.id], last: s.threads[n.id]?.last,
            asked: s.questions.contains { asks($0, n.id, s) })
    }

    /// This question is open on this request. A result that is newer than the question replaces it: the worker went on without the answer.
    private func asks(_ q: Store.Question, _ id: String, _ s: Shelf) -> Bool {
        guard q.answer == nil, owner(q, s)?.id == id else { return false }
        guard let end = [s.file.requests[id]?.past, s.ends[id]?.at].compactMap({ Clock.date($0) }).max() else { return true }
        return end <= (Clock.date(q.created) ?? .distantPast)
    }

    /// Read a file. A damaged one goes aside under another name, so nothing writes over it, and the panel says so. A read error throws: it can pass.
    private func aside<T>(_ url: URL, _ empty: T, now: Date, _ get: () throws -> T) throws -> T {
        do { return try get() } catch let e as Store.Damaged {
            let to = url.deletingLastPathComponent().appendingPathComponent(url.deletingPathExtension().lastPathComponent + ".damaged-\(Int(now.timeIntervalSince1970)).json")
            try FileManager.default.moveItem(at: url, to: to)
            trouble = "\(e.file) was damaged. It is kept as \(to.lastPathComponent)"
            notice = [notice, trouble].compactMap { $0 }.joined(separator: "\n")
            return empty
        }
    }

    private func readSeen(now: Date) throws {
        guard !seenRead else { return }
        let none = !FileManager.default.fileExists(atPath: store.appStateURL.path)
        let a = try aside(store.appStateURL, Store.AppState(), now: now) { try Store.decode(Store.AppState.self, store.appStateURL) ?? Store.AppState() }
        firstRun = none; seenRead = true
        seenList = a.seen; seen = Set(seenList); notice = [a.notice, notice].compactMap { $0 }.joined(separator: "\n"); if notice == "" { notice = nil }
    }

    /// The first look at a surface.
    private func load(_ name: String, now: Date) throws -> Shelf {
        try readSeen(now: now)
        let was = notice
        defer { if notice != was || notice != nil && !FileManager.default.fileExists(atPath: store.appStateURL.path) { save { try saveSeen() } } }
        var s = Shelf(file: File(surface: name))
        s.queue = try aside(store.queueURL(name), [], now: now) { try store.notes(at: store.queueURL(name)) }
        s.sent = try aside(store.notesURL(name), [], now: now) { try store.notes(at: store.notesURL(name)) }
        if let f = try aside(store.requestsURL(name), nil, now: now, { try Store.decode(File.self, store.requestsURL(name)) }) { s.file = f } else {
            old(name, &s, now: now)
            // Written at once: at the next start, "the newest 30" would be other notes.
            if !s.sent.isEmpty { try write(s.file, name) }
        }
        // No memory file at all: old answers are history, not news. Questions stay, since they still wait for an answer.
        if firstRun { for n in s.sent { note(seen: name, n.id, last: store.thread(name, note: n.id)) } }
        // A stop in the middle of a delete or a send can leave a note in two places.
        let gone = Set(s.file.trash?.items.map(\.id) ?? []), sent = Set(s.sent.map(\.id))
        s.queue.removeAll { gone.contains($0.id) || sent.contains($0.id) }
        for i in s.sent.indices where gone.contains(s.sent[i].id) { s.sent[i].status = "dropped" }
        return s
    }

    /// The data of a version with no requests.json. That version showed only the newest 30 sent notes: a finished one below them goes to Cleared,
    /// but one with a reply that the person did not see stays in the list. A result whose card the person closed counts as seen, as does a Failed one, which had no card.
    /// A reply that no worker read yet opens its request again, or it would go out of view.
    private func old(_ name: String, _ s: inout Shelf, now: Date) {
        let ledger = store.ledger(name), ends = store.ends(name)
        let heard = Set(((try? String(contentsOf: store.heardURL(name), encoding: .utf8)) ?? "").split(whereSeparator: \.isWhitespace).map(String.init))
        for (i, n) in s.sent.enumerated() {
            guard let end = ledger[n.id]?.end else { continue }
            let all = store.thread(name, note: n.id), last = all.last { $0.from == "agent" }
            if let p = all.last, p.from == "person", !heard.contains("\(n.id)/\(p.id)") {
                var m = Mark(); m.base = ledger[n.id]?.raw; m.count = ends[n.id]?.count; m.past = ends[n.id]?.at ?? handTime(name, now)
                s.file.requests[n.id] = m; rings[name] = true
                continue
            }
            let unread = !firstRun && last.map { !seen.contains("m:\(name)/\(n.id)/\($0.id)") } == true
            var m = Mark(); m.end = end; m.count = ends[n.id]?.count; m.past = ends[n.id]?.at ?? handTime(name, now)
            m.seen = firstRun || end != .done || seen.contains("d:\(name)/\(n.id)") ? true : nil
            if i < s.sent.count - 30, !unread { m.cleared = Clock.iso(now) }
            s.file.requests[n.id] = m
        }
    }

    /// The time of a result that the worker set by hand: changes.md has no times, so its last change counts. This app can start much later.
    private func handTime(_ name: String, _ now: Date) -> String {
        let t = (try? FileManager.default.attributesOfItem(atPath: store.ledgerURL(name).path))?[.modificationDate] as? Date
        return Clock.iso(min(t ?? now, now))
    }

    private func read(_ name: String) {
        guard var s = shelves[name] else { return }
        s.ledger = cached(store.ledgerURL(name)) { store.ledger(name) } ?? s.ledger
        s.ends = cached(store.endsURL(name)) { store.ends(name) } ?? s.ends        // after the ledger: the server writes this one first
        for n in s.sent where n.status != "dropped" {
            // A damaged file keeps what was read before.
            if let m = cached(store.threadURL(name, note: n.id), { try store.readThread(name, note: n.id) }) { s.threads[n.id] = m }
        }
        s.questions = store.questions(name)
        s.others = cached(store.otherURL(name)) { store.others(name) } ?? s.others
        shelves[name] = s
    }

    /// Reads a file only when its time or size changed: this runs once a second for every request.
    private func cached<T>(_ url: URL, _ get: () throws -> T) -> T? {
        let a = try? FileManager.default.attributesOfItem(atPath: url.path)
        let stamp = "\((a?[.modificationDate] as? Date)?.timeIntervalSince1970 ?? 0) \(a?[.size] ?? 0)"
        if let c = cache[url.path], c.stamp == stamp { return c.value as? T }
        guard let v = try? get() else { return nil }
        cache[url.path] = (stamp, v)
        return v
    }

    /// The request a question belongs to: its note id, else, of the requests at the time of the question, the newest one on that part, else the newest one.
    private func owner(_ q: Store.Question, _ s: Shelf) -> Note? {
        let live = s.sent.filter { $0.status != "dropped" }
        if let n = live.first(where: { $0.id == q.point }) { return n }
        if isNoteID(q.point) { return nil }                    // it was about a deleted request: it never moves to another one
        let made = Clock.date(q.created) ?? .distantFuture
        let then = live.filter { (Clock.date($0.created) ?? .distantPast) <= made }      // a later request never takes the question
        return then.last { n in n.parts.contains { $0.id == q.point } } ?? then.last
    }
    private func isNoteID(_ p: String?) -> Bool { p.map { UUID(uuidString: $0) != nil } ?? false }

    /// A request is finished when ITS row says so and that row moved since a reply. True when it ended just now.
    private func observe(_ id: String, _ s: inout Shelf, now: Date) -> Bool {
        guard let row = s.ledger[id] else { return false }
        var m = s.file.requests[id] ?? Mark()
        defer { if m != (s.file.requests[id] ?? Mark()) { s.file.requests[id] = m } }
        guard let end = row.end else {                         // the worker works on it (again)
            if m.end != nil || m.base != nil { m.end = nil; m.endAt = nil; m.base = nil; m.seen = nil; m.shown = nil }
            return false
        }
        let e = s.ends[id], again = e != nil && e!.count != m.count ?? 0
        if !again, row.raw == m.base || m.end == end { return false }
        m.end = end; m.endAt = again ? e!.at : Clock.iso(now); m.past = again ? e!.at : handTime(s.file.surface, now); m.count = e?.count; m.base = nil; m.seen = nil; m.shown = nil
        return true
    }

    /// The worker's messages after the last one the person saw. On a cleared request, only those that came after the move.
    private func unread(_ name: String, _ id: String, _ s: Shelf) -> Int {
        let ms = s.threads[id] ?? []
        let from = ms.lastIndex { $0.from == "agent" && seen.contains("m:\(name)/\(id)/\($0.id)") }.map { $0 + 1 } ?? 0
        let since = Clock.date(s.file.requests[id]?.cleared)
        return ms[from...].filter { $0.from == "agent" && (since == nil || (Clock.date($0.at) ?? .distantFuture) >= since!) }.count
    }

    // MARK: writing

    /// Change one surface and write what changed. `last`: requests.json goes after the notes, for an Undo; else it goes first, so a stop in between loses nothing.
    private func change(_ name: String, last: Bool = false, _ f: (inout Shelf) throws -> Void) throws {
        let was = shelves[name] ?? Shelf(file: File(surface: name))
        var s = was
        try f(&s)
        if !last, s.file != was.file { try write(s.file, name) }
        do {
            if s.queue != was.queue { try store.saveQueue(name, s.queue) }
            if s.sent != was.sent { try store.saveSent(name, s.sent) }
        } catch { if !last, s.file != was.file { try? write(was.file, name) }; throw error }
        if last, s.file != was.file { try write(s.file, name) }
        shelves[name] = s
    }
    private func write(_ f: File, _ name: String) throws {
        var f = f; f.updated = Clock.iso(Date())
        try writeAtomic(try Limits.encoder().encode(f), to: store.requestsURL(name))
    }
    private func save(_ f: () throws -> Void) { do { try f() } catch { trouble = "Not saved: \(error.localizedDescription)" } }
    private func saveSeen() throws { var a = Store.AppState(); a.seen = seenList; a.notice = notice; try store.saveAppState(a) }
    private func add(seen keys: [String]) -> Bool { let new = keys.filter { seen.insert($0).inserted }; seenList += new; return !new.isEmpty }
    @discardableResult private func note(seen name: String, _ id: String, last ms: [Store.Message]) -> Bool {
        add(seen: ["d:\(name)/\(id)"] + (ms.last { $0.from == "agent" }.map { ["m:\(name)/\(id)/\($0.id)"] } ?? []))
    }
    private func groups(_ ids: [String]) -> [(String, Set<String>)] {
        Dictionary(grouping: requests.filter { ids.contains($0.id) }, by: \.surface).map { ($0.key, Set($0.value.map(\.note.id))) }.sorted { $0.0 < $1.0 }
    }

    public func add(_ n: Note, surface: String) throws {
        if shelves[surface] == nil { shelves[surface] = try load(surface, now: Date()) }
        try change(surface) { $0.queue.append(n) }
        held = false; list()
    }
    public func edit(_ id: String, text: String) throws {
        guard let r = request(id), r.queued else { throw NSError(domain: "telic", code: 6, userInfo: [NSLocalizedDescriptionKey: "That note is gone."]) }
        try change(r.surface) { s in for i in s.queue.indices where s.queue[i].id == r.note.id { s.queue[i].text = text } }
        held = false; list()
    }

    /// Send the waiting requests, or only `ids`: the others stay in queue.json, which no worker reads. Returns how many went for each surface.
    /// A failure holds the rest: nothing is tried again by itself.
    public func send(_ ids: [String]? = nil, now: Date) -> (went: [String: Int], problem: String?) {
        held = false
        var went: [String: Int] = [:], problem: String?
        for (name, notes) in groups(ids ?? requests.map(\.id)) {
            guard let s = shelves[name], s.queue.contains(where: { notes.contains($0.id) }) else { continue }
            do {
                let r = try store.send(name, only: notes)
                shelves[name]!.queue = try store.notes(at: store.queueURL(name)); shelves[name]!.sent = try store.notes(at: store.notesURL(name))
                problem = problem ?? r.problems.first
                if !r.sent.isEmpty { went[name] = r.sent.count }
                save { try change(name) { for id in r.sent { $0.file.requests[id, default: Mark()].sentAt = Clock.iso(now) } } }
            } catch { problem = problem ?? error.localizedDescription }
        }
        held = problem != nil; list()
        return (went, problem)
    }

    /// The person read this conversation: its replies, and its result if it has one.
    public func markRead(_ id: String) {
        guard let r = request(id), let s = shelves[r.surface], !r.queued else { return }
        let ended = s.file.requests[r.note.id]?.end != nil
        let last = messages(r).last { $0.from == "agent" }.map { ["m:\(id)/\($0.id)"] } ?? []
        save {
            if add(seen: last + (ended ? ["d:" + id] : [])) { try saveSeen() }
            if ended, s.file.requests[r.note.id]?.seen != true { try change(r.surface) { $0.file.requests[r.note.id]!.seen = true } }
        }
        list()
    }

    /// The card of this result is on the screen: it is no longer news. It does not count as read.
    public func showed(_ id: String) {
        guard let r = request(id), r.news else { return }
        save { try change(r.surface) { $0.file.requests[r.note.id]?.shown = true } }
        list()
    }

    /// The results that these rows show now, for `saw`: a row that ends, or ends again, after it was on the screen was not seen.
    public func sight(_ ids: [String]) -> [String: String] {
        Dictionary(uniqueKeysWithValues: requests.filter { ids.contains($0.id) && ($0.state == .done || $0.state == .failed) && $0.unread == 0 }.map {
            let m = shelves[$0.surface]?.file.requests[$0.note.id]
            return ($0.id, "\($0.state) \(m?.endAt ?? "") \(m?.count ?? 0)")
        })
    }

    /// These rows were on the screen: a result with no unread reply counts as seen.
    public func saw(_ sighted: [String: String]) {
        let same = sight(Array(sighted.keys)).filter { sighted[$0.key] == $0.value }
        for (name, notes) in groups(Array(same.keys)) {
            save { try change(name) { s in
                for id in notes { s.file.requests[id]?.seen = true }
            } }
        }
        list()
    }

    /// The person's reply. It goes to the thread, and the worker hears of it. `answering`: the question that was on show where the person
    /// typed or picked; then the words are its answer. It throws the reason when nothing was saved.
    /// A reply on a finished or cleared request opens it again.
    public func reply(_ id: String, _ text: String, answering: String? = nil, now: Date) throws {
        guard let r = request(id), !r.queued else { throw NSError(domain: "telic", code: 6, userInfo: [NSLocalizedDescriptionKey: "That request is gone."]) }
        if let q = question(r), q.id == answering {
            try store.answer(r.surface, question: q.id, text: text, now: now)
            if r.ai != "claude" { rings[r.surface] = true }        // no process of that AI waits for the answer
        } else {
            let raw = store.ledger(r.surface)[r.note.id]?.raw, ends = store.ends(r.surface)[r.note.id]
            try store.addPersonMessage(r.surface, note: r.note.id, text: text, now: now)
            rings[r.surface] = true
            markRead(id)
            if r.cleared || r.state.finished || shelves[r.surface]?.file.requests[r.note.id]?.end != nil {
                save { try change(r.surface) { s in
                    var m = Mark(); m.sentAt = s.file.requests[r.note.id]?.sentAt; m.past = s.file.requests[r.note.id]?.past; m.base = raw; m.count = ends?.count
                    s.file.requests[r.note.id] = m
                } }
                if seen.remove("d:" + id) != nil { seenList.removeAll { $0 == "d:" + id }; save { try saveSeen() } }   // its next result shows a card again
            }
        }
        refresh(now: now)
    }
    /// The answer to a question that has no request.
    public func answer(_ surface: String, question: String, _ text: String, now: Date) throws {
        // Another AI than Claude does not run while its card waits. Or a result came first (also while the person typed on the card): the worker does not wait for this answer, so it is rung.
        let late = shelves[surface].map { s in s.questions.contains { q in q.id == question && owner(q, s).map { !asks(q, $0.id, s) || s.others[$0.id] != nil } == true } } == true
        try store.answer(surface, question: question, text: text, now: now)
        if late { rings[surface] = true }
        refresh(now: now)
    }

    // MARK: clear, bring back, delete, undo

    /// To Cleared, with the conversation. Only finished requests go.
    public func clear(_ ids: [String], now: Date) throws {
        let go = requests.filter { ids.contains($0.id) && !$0.cleared && $0.state.finished }
        guard !go.isEmpty else { return }
        finishDeletes(now: nil)
        let marks = Dictionary(uniqueKeysWithValues: go.map { ($0.id, shelves[$0.surface]?.file.requests[$0.note.id] ?? Mark()) }), before = seenList.count
        for (name, notes) in groups(go.map(\.id)) { try change(name) { s in for id in notes { s.move(id, now, auto: false) } } }
        list(); go.forEach { markRead($0.id) }
        undo = Undo(text: "Cleared \(go.count)", until: now.addingTimeInterval(Self.undoWait), cleared: marks, read: Array(seenList.dropFirst(before)))
    }

    /// Back to the list. It stays there until the person clears it.
    public func bringBack(_ ids: [String]) throws {
        for (name, notes) in groups(ids) {
            try change(name) { s in for id in notes where s.file.requests[id]?.cleared != nil { s.file.requests[id]!.cleared = nil; s.file.requests[id]!.auto = nil; s.file.requests[id]!.keep = true } }
        }
        list()
    }

    /// Out of every list at once, so that no worker can still collect it. The worker that has it hears of it when Undo is over.
    public func delete(_ ids: [String], now: Date) throws {
        let go = requests.filter { ids.contains($0.id) }
        guard !go.isEmpty else { return }
        finishDeletes(now: nil)
        let until = now.addingTimeInterval(Self.undoWait)
        defer { list() }
        for (name, notes) in groups(ids) {
            try change(name) { s in
                s.file.trash = Trash(until: Clock.iso(until.addingTimeInterval(0.999)), items: go.filter { $0.surface == name }.map {
                    .init(id: $0.note.id, note: $0.queued ? $0.note : nil, tell: !$0.queued && !$0.cleared && !$0.state.ended, row: Self.row(s.ledger[$0.note.id], s.ends[$0.note.id])) })
                s.queue.removeAll { notes.contains($0.id) }
                for i in s.sent.indices where notes.contains(s.sent[i].id) { s.sent[i].status = "dropped" }
            }
        }
        undo = Undo(text: "Deleted \(go.count)", until: until, cleared: nil)
    }

    public func undoLast() throws {
        guard let u = undo else { return }
        if let marks = u.cleared {                              // as it was, unread marks too; it stays until the person clears it
            let back = marks.keys.filter { request($0)?.cleared == true }, read = u.read.filter { k in back.contains { k == "d:" + $0 || k.hasPrefix("m:" + $0 + "/") } }
            for (name, notes) in groups(back) { try change(name) { s in for id in notes { s.file.requests[id] = marks[name + "/" + id]; s.file.requests[id]!.keep = true } } }   // a reply after the clear took one back already
            seen.subtract(read); seenList.removeAll { read.contains($0) }; save { try saveSeen() }
        } else {
            for name in shelves.keys.sorted() {
                // The worker was rung for these when they went out, and it can have looked while they were away.
                let has = collected(name), again = shelves[name]!.file.trash?.items.contains { $0.note == nil && (shelves[name]!.others[$0.id] != nil || has?.contains($0.id) != true && shelves[name]!.ledger[$0.id] == nil) } == true
                try change(name, last: true) { s in
                    guard let t = s.file.trash else { return }
                    let ids = Set(t.items.map(\.id))
                    s.queue += t.items.compactMap(\.note)
                    for i in s.sent.indices where ids.contains(s.sent[i].id) { s.sent[i].status = "sent" }
                    s.file.trash = nil
                }
                if again { rings[name] = true }
            }
        }
        undo = nil; list()
    }

    private static func row(_ r: LedgerRow?, _ e: Store.End?) -> String? { r.map { "\($0.raw)|\(e?.count ?? 0)" } }

    /// The surfaces where another AI stopped in the middle: the computer went off, or its link broke.
    public var stalled: [String] { shelves.keys.filter { store.waits($0) }.sorted() }
    /// The surfaces with a sent note that no worker took yet: they ring again when the person changes the AI.
    public var unheard: [String] {
        shelves.filter { name, s in
            guard let has = collected(name) else { return false }
            return s.sent.contains { $0.status != "dropped" && !has.contains($0.id) && s.ledger[$0.id]?.end == nil }
        }.keys.sorted()
    }
    /// The notes that a worker took, or nil when the file cannot be read (then it can be any note).
    private func collected(_ name: String) -> Set<String>? {
        guard let d = try? Store.data(store.collectedURL(name)) else { return FileManager.default.fileExists(atPath: store.collectedURL(name).path) ? nil : [] }
        return ((try? JSONSerialization.jsonObject(with: d)) as? [String: Any])?["ids"].flatMap { $0 as? [String] }.map(Set.init)
    }

    /// End each delete whose Undo is over (now nil: all of them). Also a delete from before a restart.
    private func finishDeletes(now: Date?) {
        for name in shelves.keys.sorted() {
            guard let t = shelves[name]?.file.trash, now == nil || now! >= (Clock.date(t.until) ?? .distantPast) else { continue }
            if undo?.cleared == nil { undo = nil }
            let has = collected(name), rows = store.ledger(name), ends = store.ends(name)      // read now: the worker can have ended it since the delete
            var stay = Set<String>()
            for i in t.items where i.tell && (has?.contains(i.id) != false || rows[i.id] != nil) {
                if let r = rows[i.id], r.end != nil, Self.row(r, ends[i.id]) != i.row { continue }
                stay.insert(i.id)
                if store.thread(name, note: i.id).last?.text == Self.stopLine { continue }     // a save below failed after it was sent: say it once
                do { try store.addPersonMessage(name, note: i.id, text: Self.stopLine); rings[name] = rings[name] ?? false }
                catch { trouble = "Deleted here, but Claude did not hear it: \(error.localizedDescription)" }
            }
            let out = t.items.filter { !stay.contains($0.id) }
            let notes = out.compactMap { i in i.note ?? shelves[name]!.sent.first { $0.id == i.id } }
            save {
                try change(name, last: true) { s in
                    s.sent.removeAll { n in out.contains { $0.id == n.id } }
                    for i in t.items { s.file.requests[i.id] = nil; s.threads[i.id] = nil }
                    s.file.trash = nil
                }
                for n in notes {
                    for p in n.parts { if let pic = p.state?.picture { try? FileManager.default.removeItem(at: store.dir(name).appendingPathComponent(pic)) } }
                    try? FileManager.default.removeItem(at: store.threadURL(name, note: n.id))
                }
            }
        }
    }

    /// A Done request goes to Cleared by itself 2 minutes after its end (or its last message), once the person saw the result.
    /// The caller runs it only while the Requests panel is closed. `drafts`: requests with a reply half typed.
    /// Failed, Dropped, Asks you, Answered, and one that was brought back always stay.
    public func tidy(now: Date, drafts: Set<String>) {
        func ready(_ r: Request) -> Bool {
            guard let m = shelves[r.surface]?.file.requests[r.note.id], r.state == .done, !r.cleared, m.seen == true, m.keep != true, r.unread == 0, !drafts.contains(r.id) else { return false }
            let last = max(Clock.date(m.endAt) ?? .distantPast, Clock.date(messages(r).last?.at) ?? .distantPast)
            return now.timeIntervalSince(last) > Self.clearWait
        }
        for r in requests where ready(r) {
            // Read the thread again right before the move: a new reply can be there. A file that cannot be read keeps the request.
            guard let fresh = try? store.readThread(r.surface, note: r.note.id) else { continue }
            shelves[r.surface]!.threads[r.note.id] = fresh
            list()
            guard let r = request(r.id), ready(r) else { continue }
            save {
                try change(r.surface) { $0.move(r.note.id, now, auto: true) }
                if add(seen: ["d:" + r.id]) { try saveSeen() }
            }
        }
        list()
    }

    // MARK: the conversation

    /// The person's words, the replies, the questions and answers, and what happened, by time.
    public func talk(_ r: Request, now: Date) -> [TalkLine] {
        let m = shelves[r.surface]?.file.requests[r.note.id] ?? Mark(), s = shelves[r.surface]
        var out: [(at: Date, who: TalkLine.Who, text: String, by: String)] = [(.distantPast, .you, r.note.text, "")]
        if let at = m.sentAt { out.append((Clock.date(at) ?? .distantPast, .sent, "Sent " + Clock.time(at, now: now), "")) }
        for x in messages(r) { out.append((Clock.date(x.at) ?? .distantPast, x.from == "agent" ? .agent : .you, x.text, x.by ?? "claude")) }
        for q in s?.questions ?? [] where owner(q, s!)?.id == r.note.id {
            out.append((Clock.date(q.created) ?? .distantPast, .agent, q.text, r.ai))
            if let a = q.answer { out.append((Clock.date(q.answeredAt) ?? .distantPast, .you, a, "")) }
        }
        if let end = m.end {
            let at = Clock.date(m.endAt) ?? .distantFuture
            out.append((at, .end(end), [end.rawValue.capitalized, Clock.time(m.endAt, now: now)].filter { !$0.isEmpty }.joined(separator: " "), ""))
            if let sum = row(r)?.summary, !sum.isEmpty, !out.contains(where: { $0.text == sum }) { out.append((at, .agent, sum, r.ai)) }
        }
        // An even sort keeps the file's order.
        return out.enumerated().sorted { ($0.element.at, $0.offset) < ($1.element.at, $1.offset) }.enumerated().map { TalkLine(id: $0.offset, who: $0.element.element.who, text: $0.element.element.text, by: $0.element.element.by) }
    }
    /// Why the messages of a request could not be read, or nil.
    public func unreadable(_ r: Request) -> String? {
        do { _ = try store.readThread(r.surface, note: r.note.id); return nil } catch { return "The messages could not be read." }
    }
}

extension RequestBook.Shelf {
    mutating func move(_ id: String, _ now: Date, auto: Bool) {
        var m = file.requests[id] ?? Mark()
        m.cleared = Clock.iso(now); m.auto = auto ? true : nil; m.keep = nil
        file.requests[id] = m
    }
}
