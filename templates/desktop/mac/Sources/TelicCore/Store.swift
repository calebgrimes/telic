import Foundation

/// A temp file, then a rename: a reader never sees half a file.
public func writeAtomic(_ data: Data, to url: URL) throws {
    try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
    let tmp = url.deletingLastPathComponent().appendingPathComponent(".\(url.lastPathComponent).\(UUID().uuidString.prefix(8)).tmp")
    try data.write(to: tmp)
    if rename(tmp.path, url.path) != 0 {
        let code = errno
        try? FileManager.default.removeItem(at: tmp)
        throw NSError(domain: NSPOSIXErrorDomain, code: Int(code), userInfo: [NSLocalizedDescriptionKey: String(cString: strerror(code))])
    }
}

public struct LedgerRow: Equatable {
    public var id: String; public var status: String; public var summary: String
    /// The row's own words. After a reply the row still says DONE: only a row that changed is a new result.
    public var raw: String { status + "|" + summary }
    /// How the row ended, or nil while it is open.
    public var end: RequestState? {
        let s = status.uppercased()
        return s.hasPrefix("DONE") ? .done : s.hasPrefix("FAIL") ? .failed : s.hasPrefix("DROPPED") ? .dropped : nil
    }
    public var asks: Bool { let s = status.uppercased(); return s.hasPrefix("NEEDS") || s.hasPrefix("BLOCKED") }
}

/// All the files of the desktop overlay. Everything sits under one folder (default ~/.config/telic/desktop/).
/// Writers: the overlay writes settings-free state, queue.json, .kit/notes.json, the person's thread messages, and answers.
/// The MCP server writes collected.json, pickup.json, changes.md, the agent's thread messages, ask files, and whats-new.json.
public struct Store {
    public let root: URL
    public init(root: URL) { self.root = root }

    public static func defaultRoot() -> URL {
        if let e = ProcessInfo.processInfo.environment["TELIC_DESKTOP_DIR"], !e.isEmpty { return URL(fileURLWithPath: (e as NSString).expandingTildeInPath) }
        return FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".config/telic/desktop")
    }

    public var settingsURL: URL { root.appendingPathComponent("settings.json") }
    public var routesURL: URL { root.appendingPathComponent("routes.json") }
    public var appStateURL: URL { root.appendingPathComponent("app-state.json") }
    public func dir(_ surface: String) -> URL { root.appendingPathComponent("surfaces").appendingPathComponent(surface) }
    public func queueURL(_ surface: String) -> URL { dir(surface).appendingPathComponent("queue.json") }
    public func notesURL(_ surface: String) -> URL { dir(surface).appendingPathComponent(".kit/notes.json") }
    public func collectedURL(_ surface: String) -> URL { dir(surface).appendingPathComponent(".kit/collected.json") }
    /// The overlay's own memory of each request (Requests.swift). Private to the overlay, as queue.json is.
    public func requestsURL(_ surface: String) -> URL { dir(surface).appendingPathComponent("requests.json") }
    public func ledgerURL(_ surface: String) -> URL { dir(surface).appendingPathComponent("changes.md") }
    public func threadURL(_ surface: String, note: String) -> URL { dir(surface).appendingPathComponent(".kit/threads/\(note).json") }
    public func askDir(_ surface: String) -> URL { dir(surface).appendingPathComponent("ask") }
    public func shotURL(_ surface: String, name: String) -> URL { dir(surface).appendingPathComponent("shots/\(name)") }

    /// The surface folders that exist.
    public func surfaces() -> [String] {
        let d = root.appendingPathComponent("surfaces")
        return ((try? FileManager.default.contentsOfDirectory(atPath: d.path)) ?? []).filter { !$0.hasPrefix(".") }.sorted()
    }

    struct Envelope: Codable { var surface: String; var updated: String; var notes: [Note] }

    /// The bytes of a file, or nil when there is no file. Any other failure throws: "cannot be read now" is never "empty".
    static func data(_ url: URL) throws -> Data? {
        do { return try Data(contentsOf: url) } catch CocoaError.fileReadNoSuchFile { return nil }
    }
    /// The words in the file are not the form that it must have. Another error (no access, a disk fault) can pass.
    struct Damaged: LocalizedError { var file: String; var errorDescription: String? { "\(file) is damaged. Nothing was written." } }
    static func decode<T: Decodable>(_ type: T.Type, _ url: URL) throws -> T? {
        guard let d = try data(url) else { return nil }
        do { return try JSONDecoder().decode(type, from: d) } catch { throw Damaged(file: url.lastPathComponent) }
    }

    /// The notes in a file. No file is no notes; a damaged file throws, so that no one writes over it.
    func notes(at url: URL) throws -> [Note] { try Store.decode(Envelope.self, url)?.notes ?? [] }

    // The queue: notes that wait for the debounce. Private to the overlay (the server never reads it).
    public func queue(_ surface: String) -> [Note] { (try? notes(at: queueURL(surface))) ?? [] }
    public func saveQueue(_ surface: String, _ notes: [Note]) throws { try save(surface, notes, to: queueURL(surface)) }

    /// The sent notes (what the server collects). A note with the status "dropped" is one that the person deleted.
    public func sent(_ surface: String) -> [Note] { (try? notes(at: notesURL(surface))) ?? [] }
    public func saveSent(_ surface: String, _ notes: [Note]) throws { try save(surface, notes, to: notesURL(surface)) }

    private func save(_ surface: String, _ notes: [Note], to url: URL) throws {
        try writeAtomic(try Limits.encoder().encode(Envelope(surface: surface, updated: Clock.iso(Date()), notes: notes)), to: url)
    }

    /// Move the queue into notes.json as sent notes. `only`: just these ids; the rest keep waiting in the queue, where no worker looks.
    /// Notes with a problem stay in the queue; the reasons come back. Returns the ids that went, and the problems.
    @discardableResult
    public func send(_ surface: String, only: Set<String>? = nil) throws -> (sent: [String], problems: [String]) {
        let q = try notes(at: queueURL(surface)), have = try notes(at: notesURL(surface))
        var good: [Note] = [], stay: [Note] = [], problems: [String] = []
        for var n in q {
            if let only, !only.contains(n.id) { stay.append(n); continue }
            let p = Limits.problems(n)
            if p.isEmpty { n.status = "sent"; good.append(n) } else { stay.append(n); problems += p }
        }
        if !good.isEmpty {
            let known = Set(have.map { $0.id })
            try saveSent(surface, have + good.filter { !known.contains($0.id) })   // the same id twice is the same note
            try saveQueue(surface, stay)
        }
        return (good.map { $0.id }, problems)
    }

    // The ledger (changes.md): the server owns it. Rows: | id | request | status | where |
    public func ledger(_ surface: String) -> [String: LedgerRow] {
        guard let text = try? String(contentsOf: ledgerURL(surface), encoding: .utf8) else { return [:] }
        return Store.parseLedger(text)
    }

    public static func parseLedger(_ text: String) -> [String: LedgerRow] {
        var rows: [String: LedgerRow] = [:], on = false
        for line in text.split(separator: "\n", omittingEmptySubsequences: false).map(String.init) {
            if line.range(of: #"^##\s+Rows"#, options: [.regularExpression, .caseInsensitive]) != nil { on = true; continue }
            if on, line.hasPrefix("## ") { break }
            guard on, line.trimmingCharacters(in: .whitespaces).hasPrefix("|") else { continue }
            var c = line.trimmingCharacters(in: .whitespaces).split(separator: "|", omittingEmptySubsequences: false).map { $0.trimmingCharacters(in: .whitespaces) }
            if c.first == "" { c.removeFirst() }
            if c.last == "" { c.removeLast() }
            guard c.count >= 3, c[0] != "#", c[0].contains(where: { $0.isLetter || $0.isNumber }) else { continue }
            rows[c[0]] = LedgerRow(id: c[0], status: c[2], summary: c.count > 3 ? c[3] : "")
        }
        return rows
    }

    /// .kit/ends.json: {note id: {at, count}}. The server's mark_done writes it: the time of the last end, and how many there were.
    /// A note that is not in it ended with an older kit, or not at all.
    public struct End: Codable, Equatable { public var at: String; public var count: Int }
    /// The messages of the person that a worker has read (mcp/replies: "<note id>/<message id>").
    public func heardURL(_ surface: String) -> URL { dir(surface).appendingPathComponent(".kit/threads/.seen") }
    /// The notes that another AI than Claude has (mcp/other_ai.py): note id to AI id.
    public func otherURL(_ surface: String) -> URL { dir(surface).appendingPathComponent(".kit/other.json") }
    private func jobs(_ surface: String) -> [String: [String: Any]] {
        (try? Store.data(otherURL(surface))).flatMap { $0 }.flatMap { try? JSONSerialization.jsonObject(with: $0) } as? [String: [String: Any]] ?? [:]
    }
    /// Something in there is not done.
    public func waits(_ surface: String) -> Bool { jobs(surface).values.contains { ($0["todo"] as? String ?? "") != "" } }
    public func others(_ surface: String) -> [String: String] {
        jobs(surface).compactMapValues { $0["claude"] as? Bool == true ? nil : $0["agent"] as? String }
    }
    public func endsURL(_ surface: String) -> URL { dir(surface).appendingPathComponent(".kit/ends.json") }
    public func ends(_ surface: String) -> [String: End] { (try? Store.decode([String: End].self, endsURL(surface))) ?? [:] }

    // Threads: {"note": id, "messages": [{id, from, text, at}]}. The person writes the "person" messages.
    public struct Message: Equatable { public var id, from, text, at: String; public var by: String? = nil }   // by: the AI that wrote it, when it is not Claude

    public func thread(_ surface: String, note: String) -> [Message] { (try? readThread(surface, note: note)) ?? [] }

    /// No file is no messages. A damaged file throws, so that it is never taken for "no reply".
    public func readThread(_ surface: String, note: String) throws -> [Message] {
        let url = threadURL(surface, note: note)
        guard let d = try Store.data(url) else { return [] }
        guard let o = try JSONSerialization.jsonObject(with: d) as? [String: Any], let ms = o["messages"] as? [[String: Any]] else {
            throw NSError(domain: "telic", code: 2, userInfo: [NSLocalizedDescriptionKey: "The messages could not be read."])
        }
        return ms.compactMap { m in
            guard let id = m["id"] as? String, let f = m["from"] as? String, let t = m["text"] as? String else { return nil }
            return Message(id: id, from: f, text: t, at: (m["at"] as? String) ?? "", by: m["by"] as? String)
        }
    }

    /// Add one person message. The file is read again right before the write, so the worker's message is kept.
    public func addPersonMessage(_ surface: String, note: String, text: String, now: Date = Date()) throws {
        let t = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard t.count <= Limits.threadChars else { throw NSError(domain: "telic", code: 5, userInfo: [NSLocalizedDescriptionKey: "\(Limits.threadChars) characters at most."]) }
        guard !t.isEmpty else { throw NSError(domain: "telic", code: 1, userInfo: [NSLocalizedDescriptionKey: "The reply has no words."]) }
        let url = threadURL(surface, note: note)
        var msgs: [[String: Any]] = []
        if let d = try? Data(contentsOf: url) {
            guard let o = try? JSONSerialization.jsonObject(with: d) as? [String: Any], let ms = o["messages"] as? [[String: Any]] else {
                throw NSError(domain: "telic", code: 2, userInfo: [NSLocalizedDescriptionKey: "The thread file is damaged. Nothing was written."])
            }
            msgs = ms
        }
        msgs.append(["id": "p" + UUID().uuidString.prefix(8).lowercased(), "from": "person", "text": t, "at": Clock.iso(now)])
        let out: [String: Any] = ["note": note, "messages": Array(msgs.suffix(200))]
        try writeAtomic(try JSONSerialization.data(withJSONObject: out, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]), to: url)
    }

    // Questions: ask/<id>.json in the ask.py form. The server writes them; the overlay adds answer and answeredAt.
    public struct Question: Equatable {
        public var id, text: String; public var point: String?; public var choices: [String]
        public var created = "", answer: String? = nil, answeredAt = ""
    }

    public func openQuestions(_ surface: String) -> [Question] { questions(surface).filter { $0.answer == nil } }
    public func questions(_ surface: String) -> [Question] {
        let dir = askDir(surface)
        let files = ((try? FileManager.default.contentsOfDirectory(atPath: dir.path)) ?? []).filter { $0.hasSuffix(".json") }.sorted()
        return files.compactMap { f in
            guard let d = try? Data(contentsOf: dir.appendingPathComponent(f)), let o = try? JSONSerialization.jsonObject(with: d) as? [String: Any],
                  let id = o["id"] as? String, let t = o["text"] as? String else { return nil }
            return Question(id: id, text: t, point: o["point"] as? String, choices: (o["choices"] as? [String]) ?? [], created: (o["created"] as? String) ?? "",
                            answer: o["answer"].map { "\($0)" }, answeredAt: (o["answeredAt"] as? String) ?? "")
        }
    }

    /// Write the answer into the question's own file. Other fields stay. The file is read again right before the write.
    public func answer(_ surface: String, question id: String, text: String, now: Date = Date()) throws {
        let url = askDir(surface).appendingPathComponent("\(id).json")
        let t = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard t.count <= 500 else { throw NSError(domain: "telic", code: 5, userInfo: [NSLocalizedDescriptionKey: "An answer has 500 characters at most."]) }
        guard !t.isEmpty else { throw NSError(domain: "telic", code: 1, userInfo: [NSLocalizedDescriptionKey: "The answer has no words."]) }
        guard let d = try? Data(contentsOf: url), var o = try? JSONSerialization.jsonObject(with: d) as? [String: Any] else {
            throw NSError(domain: "telic", code: 3, userInfo: [NSLocalizedDescriptionKey: "The question file is gone or damaged."])
        }
        o["answer"] = t
        o["answeredAt"] = Clock.iso(now)
        try writeAtomic(try JSONSerialization.data(withJSONObject: o, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]), to: url)
    }

    // The overlay's own memory: which agent messages and DONE stamps the person has seen.
    public struct AppState: Codable, Equatable {
        public var seen: [String] = []
        public var notice: String?       // what the panel says until the person closes it (a damaged file that was set aside)
        public init() {}
    }
    public func appState() -> AppState {
        guard let d = try? Data(contentsOf: appStateURL), let s = try? JSONDecoder().decode(AppState.self, from: d) else { return AppState() }
        return s
    }
    public func saveAppState(_ s: AppState) throws {
        var s = s; s.seen = Array(s.seen.suffix(2000))
        try writeAtomic(try Limits.encoder().encode(s), to: appStateURL)
    }
}
