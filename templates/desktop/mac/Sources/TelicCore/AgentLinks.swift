import Foundation

/// The AIs that can work for Telic on this computer. The same two files as the Telic pages (docs/link-an-agent.md):
/// ~/.telic/agents.json, which an AI writes to link itself, and ~/.telic/agent-checks.json, the results of Check link.
/// Telic signs nobody in, and it reads no password, key or account.
public struct AgentLink: Equatable, Identifiable {
    public var id: String, name: String, by: String, short: String, tested: Bool, start: [String]
    public init(id: String, name: String, by: String, short: String, tested: Bool, start: [String]) { self.id = id; self.name = name; self.by = by; self.short = short; self.tested = tested; self.start = start }
    /// Who gets what the person sends to this AI.
    public var company: String { by.range(of: " by ", options: .backwards).map { String(by[$0.upperBound...]) }.flatMap { $0 == "you" ? nil : $0 } ?? name }
    /// A changed command needs a new check. The text must be the one that the pages write: JSON.stringify(start).
    public var command: String {
        if id == "claude" { return "claude" }
        let d = try? JSONSerialization.data(withJSONObject: start, options: [.withoutEscapingSlashes])
        return d.map { String(decoding: $0, as: UTF8.self) } ?? ""
    }
}

public enum LinkState: Equatable { case none, new, linked(Date), failed(String) }

public enum AgentLinks {
    /// TELIC_AGENTS_DIR moves the folder, for the tests and the look check.
    public static var folder: URL {
        if let d = ProcessInfo.processInfo.environment["TELIC_AGENTS_DIR"] { return URL(fileURLWithPath: d) }
        return FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".telic")
    }
    static let known = [
        AgentLink(id: "claude", name: "Claude", by: "Claude Code by Anthropic", short: "Cl", tested: true, start: []),
        AgentLink(id: "codex", name: "Codex", by: "Codex by OpenAI", short: "Cx", tested: false, start: []),
        AgentLink(id: "gemini", name: "Gemini", by: "Antigravity by Google", short: "Ge", tested: true, start: []),
    ]
    /// The AI with this id, also when its link is gone.
    public static func named(_ id: String) -> AgentLink {
        known.first { $0.id == id } ?? list().first { $0.id == id } ?? AgentLink(id: id, name: id, by: "", short: String(id.prefix(2)), tested: false, start: [])
    }
    /// Why another AI cannot get a copy of this folder, or nil. The same rule as folder_ok in mcp/other_ai.py: the top of one git project with a commit.
    public static func folderProblem(_ folder: URL) -> String? {
        func git(_ a: [String]) -> String? {
            let p = Process(), out = Pipe(); p.executableURL = URL(fileURLWithPath: "/usr/bin/git"); p.arguments = ["-C", folder.path] + a; p.standardOutput = out; p.standardError = FileHandle.nullDevice
            guard (try? p.run()) != nil else { return nil }
            let d = out.fileHandleForReading.readDataToEndOfFile(); p.waitUntilExit()
            return p.terminationStatus == 0 ? String(decoding: d, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines) : nil
        }
        let n = folder.lastPathComponent
        guard let top = git(["rev-parse", "--show-toplevel"]), URL(fileURLWithPath: top).resolvingSymlinksInPath().path == folder.resolvingSymlinksInPath().path else {
            return "\(n) is not one project with a git history, so another AI cannot get a safe copy of it. Choose another folder."
        }
        let filters = (git(["config", "--get-regexp", #"^filter\..*\.(clean|smudge|process)$"#]) ?? "").split(separator: "\n").map { $0.split(separator: " ", maxSplits: 1) }
        if let own = filters.first(where: { !($0.count > 1 && $0[1].drop(while: { $0 == " " }).hasPrefix("git-lfs ")) }) {
            return "The git settings for \(n) have a filter (\(own[0])), so another AI cannot get a safe copy of it."
        }
        return (git(["ls-tree", "--name-only", "HEAD"]) ?? "").isEmpty ? "\(n) has no files in a git commit, so another AI cannot get a safe copy of it. Choose another folder." : nil
    }
    static func object(_ f: URL) -> [String: Any] {
        ((try? Data(contentsOf: f)).flatMap { try? JSONSerialization.jsonObject(with: $0) }) as? [String: Any] ?? [:]
    }

    /// Claude, Codex and Gemini always, then every other linked AI. A bad entry does not show.
    public static func list(_ dir: URL = folder) -> [AgentLink] {
        var out = known
        for (id, v) in object(dir.appendingPathComponent("agents.json")).sorted(by: { $0.key < $1.key }) {
            guard id != "claude", id.range(of: "^[a-z0-9][a-z0-9-]{0,30}$", options: .regularExpression) != nil, let o = v as? [String: Any],
                  let start = o["start"] as? [String], start.count > 1, !start.contains(""), start[0].hasPrefix("/"), start.contains(where: { $0.contains("{brief}") }) else { continue }
            if let i = out.firstIndex(where: { $0.id == id }) { out[i].start = start; continue }
            let name = String((o["name"] as? String ?? id).prefix(30))
            out.append(AgentLink(id: id, name: name, by: "Linked by you", short: String(name.prefix(2)), tested: false, start: start))
        }
        return out
    }

    public static func state(_ a: AgentLink, _ dir: URL = folder) -> LinkState {
        if a.id != "claude" && a.start.isEmpty { return .none }
        guard let c = object(dir.appendingPathComponent("agent-checks.json"))[a.id] as? [String: Any], c["cmd"] as? String == a.command else { return .new }
        if let why = c["why"] as? String, !why.isEmpty { return .failed(why) }
        return .linked(Date(timeIntervalSince1970: ((c["at"] as? Double) ?? 0) / 1000))
    }

    static func save(_ a: AgentLink, why: String, _ dir: URL) throws {
        let f = dir.appendingPathComponent("agent-checks.json"); var o = object(f)
        o[a.id] = ["at": Int(Date().timeIntervalSince1970 * 1000), "cmd": a.command].merging(why.isEmpty ? [:] : ["why": String(why.prefix(200))]) { x, _ in x } as [String: Any]
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        try writeAtomic(try JSONSerialization.data(withJSONObject: o, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]), to: f)
    }

    /// The proof: the same command that does the work gets a word that only this check knows. It runs in an empty folder of its own.
    public final class Check {
        private let p = Process(), lock = NSLock()
        private var stopped = false
        public init() {}
        /// Nothing is saved after a stop.
        public func stop() { lock.lock(); stopped = true; if p.isRunning { p.terminate() }; lock.unlock() }

        /// It blocks: call it off the main thread. The answer is the reason that it failed, "" when the AI is linked, or nil after a stop.
        public func run(_ a: AgentLink, dir: URL = folder, work: URL = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("telic/ai-work/desktop"), limit: Double = 180) -> String? {
            let word = "telic-" + UUID().uuidString.lowercased().prefix(8), kit = work.appendingPathComponent(".kit"), f = kit.appendingPathComponent("link-check.txt"), log = kit.appendingPathComponent("link-check.log")
            var why = ""
            do {
                try FileManager.default.createDirectory(at: kit, withIntermediateDirectories: true)
                try Data().write(to: f); try Data().write(to: log)
                let brief = "No person can approve a step while you run. Use only your file tools, only on files in \(work.path). Do not run shell commands and do not open files outside that folder: that can end your turn.\n\nThis is a link test from Telic. Write the file \(f.path) with only this text: \(word)\nThe file is there and it is empty. Change no other file. Then stop."
                let args = a.id == "claude"
                    ? ["claude", "-p", "--model", "haiku", "--tools", "", "--no-session-persistence", "--strict-mcp-config", "--setting-sources", "", "Reply with only this text: \(word)"]
                    : a.start.map { $0.replacingOccurrences(of: "{brief}", with: brief) }
                p.executableURL = URL(fileURLWithPath: "/bin/zsh"); p.arguments = ["-lc", #"exec "$0" "$@" </dev/null"#] + args; p.currentDirectoryURL = work
                var env = ProcessInfo.processInfo.environment
                env["PATH"] = [NSHomeDirectory() + "/.local/bin", "/opt/homebrew/bin", "/usr/local/bin", "/usr/bin", "/bin", env["PATH"] ?? ""].joined(separator: ":"); p.environment = env
                let out = try FileHandle(forWritingTo: log); defer { try? out.close() }   // a file, not a pipe: a child of the AI can hold a pipe open
                p.standardOutput = out; p.standardError = out
                let ended = DispatchSemaphore(value: 0); p.terminationHandler = { _ in ended.signal() }
                lock.lock(); if stopped { lock.unlock(); return nil }
                do { try p.run() } catch { lock.unlock(); throw error }
                lock.unlock()
                let late = ended.wait(timeout: .now() + limit) == .timedOut; if late { p.terminate() }
                let said = (try? String(contentsOf: log, encoding: .utf8)) ?? "", got = a.id == "claude" ? said : (try? String(contentsOf: f, encoding: .utf8)) ?? ""
                if !got.contains(word) {
                    let tail = String(said.trimmingCharacters(in: .whitespacesAndNewlines).suffix(200))
                    why = late ? "It did not answer in time." : a.id == "claude" && p.terminationStatus == 127 ? "Claude Code is not on this computer. Get it from Anthropic, then check again." : tail.isEmpty ? "It gave no answer." : tail
                }
            } catch { why = error.localizedDescription }
            lock.lock(); let cut = stopped; lock.unlock(); if cut { return nil }
            do { try AgentLinks.save(a, why: why, dir) } catch { return "The check was not saved: \(error.localizedDescription)" }
            return why
        }
    }

    /// The text of docs/link-an-agent.md. A test compares the two.
    public static let instructions = """
Link an AI agent to Telic on this computer. Link yourself, or the AI that the person names.

A person points at a part of a page with Telic and leaves a note. Telic then starts an AI agent with a command, and the agent makes the change. Set up the link, so that Telic can start this AI.

1. Find the command line tool of this AI, and its full path. If it is not installed, or if it is signed out, tell the person what to do and stop. Do not write a password, a key or a token in any file.
2. Find the command that does one task and then ends, with no person there to answer. Read the help text of the tool. Do not guess. The command must be able to change files in the folder where it starts. Do not use an option that skips all permission checks.
   This works for Gemini: ["<full path of agy>", "-p", "{brief}", "--mode", "accept-edits"]
   Not tested, for Codex: ["<full path of codex>", "exec", "--skip-git-repo-check", "--sandbox", "workspace-write", "{brief}"]
3. Open the file ~/.telic/agents.json, or make it. Keep the entries that are there. Add the entry of this AI:
   {"<id>": {"name": "<name of the AI>", "start": ["<full path of the tool>", "<option>", "{brief}"]}}
   The id has only small letters, digits and hyphens: codex for Codex, gemini for Gemini. Telic puts the task in the place of {brief}. Each option is its own item in the list.
   On Windows, use the .exe file of the tool, never a .cmd or .bat file. Write each backslash in the path two times, and save the file as UTF-8 with no BOM.
4. Test it. Make an empty folder, and run the command there with this task: Write the file test.txt with the word telic. Look at the file, then remove the folder.
5. Tell the person: "The link is ready. In Telic, open Settings, click the AI at the top, click the name of the new AI, and click Check link."
"""
}
