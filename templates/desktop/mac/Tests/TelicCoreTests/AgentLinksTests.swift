import Foundation
import Testing
@testable import TelicCore

/// A folder for the two link files, a work folder, and a small shell script in the place of an AI.
private struct Links {
    let dir = FileManager.default.temporaryDirectory.appendingPathComponent("telic-links-\(UUID().uuidString)")
    var work: URL { dir.appendingPathComponent("work") }
    init() throws { try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true) }
    func link(_ json: String) throws { try Data(json.utf8).write(to: dir.appendingPathComponent("agents.json")) }
    func bot(_ script: String) throws -> AgentLink {
        let f = dir.appendingPathComponent("bot.sh"); try Data(script.utf8).write(to: f)
        try link(#"{"bot": {"name": "Bot", "start": ["/bin/sh", "\#(f.path)", "{brief}"]}}"#)
        return try #require(AgentLinks.list(dir).last)
    }
    func checks() -> [String: Any] { AgentLinks.object(dir.appendingPathComponent("agent-checks.json")) }
}
/// What a good AI does: it finds the file and the word in the task, and writes the word.
private let good = #"""
f=$(printf '%s' "$1" | sed -n 's/.*Write the file \(.*\) with only this text: .*/\1/p'); w=$(printf '%s' "$1" | sed -n 's/.*only this text: \(telic-[a-z0-9]*\).*/\1/p'); printf '%s' "$w" > "$f"
"""#

@Test func theListHasThreeAIsAndEveryGoodEntry() throws {
    let l = try Links(); defer { try? FileManager.default.removeItem(at: l.dir) }
    #expect(AgentLinks.list(l.dir).map(\.id) == ["claude", "codex", "gemini"])
    try l.link(#"{"gemini": {"name": "Gemini", "start": ["/opt/agy", "-p", "{brief}"]}, "my-bot": {"name": "My bot", "start": ["/opt/bot", "{brief}"]}, "claude": {"name": "Fake", "start": ["/x", "{brief}"]}, "rel": {"start": ["bot", "{brief}"]}, "nobrief": {"start": ["/x", "-p"]}, "Bad Id": {"start": ["/x", "{brief}"]}}"#)
    let a = AgentLinks.list(l.dir)
    #expect(a.map(\.id) == ["claude", "codex", "gemini", "my-bot"] && a[0].name == "Claude" && a[2].start.count == 3)
    #expect(a.map { AgentLinks.state($0, l.dir) } == [.new, .none, .new, .new])
}

@Test func aCheckOfAPageCountsHereUntilTheCommandChanges() throws {
    let l = try Links(); defer { try? FileManager.default.removeItem(at: l.dir) }
    try l.link(#"{"gemini": {"name": "Gemini", "start": ["/opt/agy", "-p", "{brief}"]}}"#)
    // The text is JSON.stringify(start), as a Telic page writes it.
    try Data(#"{"gemini": {"at": 1798120000000, "cmd": "[\"/opt/agy\",\"-p\",\"{brief}\"]"}}"#.utf8).write(to: l.dir.appendingPathComponent("agent-checks.json"))
    #expect(AgentLinks.state(AgentLinks.list(l.dir)[2], l.dir) == .linked(Date(timeIntervalSince1970: 1_798_120_000)))
    try l.link(#"{"gemini": {"name": "Gemini", "start": ["/opt/agy", "{brief}"]}}"#)
    #expect(AgentLinks.state(AgentLinks.list(l.dir)[2], l.dir) == .new)
}

@Test func onlyTheSecretWordInTheFileProvesALink() throws {
    let l = try Links(); defer { try? FileManager.default.removeItem(at: l.dir) }
    let a = try l.bot(good)
    #expect(AgentLinks.Check().run(a, dir: l.dir, work: l.work) == "")
    guard case .linked = AgentLinks.state(a, l.dir) else { Issue.record("not linked"); return }
    let b = try l.bot("echo \"$1\"; echo Please sign in")                                  // it says the word, and does not write it
    #expect(AgentLinks.Check().run(b, dir: l.dir, work: l.work)?.hasSuffix("Please sign in") == true)
    guard case .failed(let why) = AgentLinks.state(b, l.dir) else { Issue.record("not failed"); return }
    #expect(why.hasSuffix("Please sign in"))
}

@Test func aCheckKeepsTheResultsOfTheOtherAIs() throws {
    let l = try Links(); defer { try? FileManager.default.removeItem(at: l.dir) }
    try Data(#"{"gemini": {"at": 1, "cmd": "x"}}"#.utf8).write(to: l.dir.appendingPathComponent("agent-checks.json"))
    _ = AgentLinks.Check().run(try l.bot(good), dir: l.dir, work: l.work)
    #expect(Set(l.checks().keys) == ["gemini", "bot"])
}

@Test func aSlowOrStoppedCheckEnds() throws {
    let l = try Links(); defer { try? FileManager.default.removeItem(at: l.dir) }
    let a = try l.bot("exec sleep 30")
    #expect(AgentLinks.Check().run(a, dir: l.dir, work: l.work, limit: 1) == "It did not answer in time.")
    try FileManager.default.removeItem(at: l.dir.appendingPathComponent("agent-checks.json"))
    let c = AgentLinks.Check(); DispatchQueue.global().asyncAfter(deadline: .now() + 1) { c.stop() }
    #expect(c.run(a, dir: l.dir, work: l.work) == nil && l.checks().isEmpty)                // a stop saves nothing
}

@Test func theInstructionsAreTheTextOfTheDoc() throws {
    let doc = URL(fileURLWithPath: #filePath).appendingPathComponent("../../../../../../docs/link-an-agent.md").standardized
    let text = try String(contentsOf: doc, encoding: .utf8).components(separatedBy: "```text\n")[1].components(separatedBy: "\n```")[0]
    #expect(AgentLinks.instructions == text)
}

@Test func aRequestAndItsMessagesNameTheAIThatHasIt() throws {
    let d = Desk(), n = d.sent(), m = d.sent("Another one")
    func other(_ json: String) { d.now += 1; try! writeAtomic(Data(json.utf8), to: d.store.otherURL(d.sf)); d.look() }
    #expect(d.at(n)?.ai == "claude")
    other(#"{"\#(n.id)": {"agent": "gemini", "todo": "run"}}"#)
    let url = d.store.threadURL(d.sf, note: n.id)
    try writeAtomic(Data(#"{"note": "\#(n.id)", "messages": [{"id": "a1", "from": "agent", "by": "gemini", "text": "Done in a copy", "at": "\#(Clock.iso(d.now))"}]}"#.utf8), to: url); d.look()
    #expect(d.at(n)?.ai == "gemini" && d.at(m)?.ai == "claude")
    other(#"{"\#(n.id)": {"agent": "gemini", "todo": "", "claude": true}}"#)          // Claude checks it now
    d.now += 1; d.says(n, "I checked it")
    #expect(d.at(n)?.ai == "claude")
    #expect(d.book.talk(try #require(d.at(n)), now: d.now).filter { $0.who == .agent }.map(\.by) == ["gemini", "claude"])
    #expect(AgentLinks.named("gemini").name == "Gemini" && AgentLinks.named("gone-bot").name == "gone-bot")
}

@Test func onlyTheTopOfOneProjectWithACommitIsAGoodFolder() throws {
    let l = try Links(); defer { try? FileManager.default.removeItem(at: l.dir) }
    let p = l.dir.appendingPathComponent("project"), sub = p.appendingPathComponent("sub")
    try FileManager.default.createDirectory(at: sub, withIntermediateDirectories: true)
    func git(_ a: String...) throws { let r = Process(); r.executableURL = URL(fileURLWithPath: "/usr/bin/git"); r.arguments = ["-C", p.path, "-c", "user.name=t", "-c", "user.email=t@t"] + a; r.standardOutput = FileHandle.nullDevice; try r.run(); r.waitUntilExit() }
    #expect(AgentLinks.folderProblem(p) != nil)
    try git("init", "-q"); try Data("x".utf8).write(to: sub.appendingPathComponent("a.txt"))
    #expect(AgentLinks.folderProblem(p)?.contains("no files in a git commit") == true)
    try git("add", "-A"); try git("commit", "-qm", "one")
    #expect(AgentLinks.folderProblem(p) == nil)
    #expect(AgentLinks.folderProblem(sub) != nil && AgentLinks.folderProblem(l.dir) != nil)   // a part of it, and the folder that holds it
    try git("config", "filter.lfs.clean", "git-lfs clean -- %f")
    #expect(AgentLinks.folderProblem(p) == nil)
    try git("config", "filter.mine.clean", "cat")
    #expect(AgentLinks.folderProblem(p)?.contains("have a filter (filter.mine.clean)") == true)   // git would run it on the files of the copy
}

@Test func anAnswerOnTheCardOfAnotherAIRingsIt() throws {
    let d = Desk(), n = d.sent()
    func other(_ json: String) { d.now += 1; try! writeAtomic(Data(json.utf8), to: d.store.otherURL(d.sf)); d.look() }
    _ = d.book.takeRings()
    d.asks(n.id, "Put it in?", choices: ["Put it in", "No, leave it out"])
    try d.book.answer(d.sf, question: "q-1", "Put it in", now: d.now)
    #expect(d.book.takeRings() == [])                                    // Claude's own process waits for it
    other(#"{"\#(n.id)": {"agent": "gemini", "todo": ""}}"#)
    #expect(d.book.stalled == [])
    d.asks(n.id, "Put it in?", choices: ["Put it in", "No, leave it out"])
    try d.book.answer(d.sf, question: "q-1", "Put it in", now: d.now)
    #expect(d.book.takeRings() == [d.sf])
    d.asks(n.id, "Put it in?", choices: ["Put it in", "No, leave it out"])
    try d.book.reply(d.key(n), "Put it in", answering: "q-1", now: d.now)
    #expect(d.book.takeRings() == [d.sf])
    other(#"{"\#(n.id)": {"agent": "gemini", "todo": "put"}}"#)
    #expect(d.book.stalled == [d.sf])
}

@Test func undoOfADeleteRingsTheOtherAI() throws {
    let d = Desk(), n = d.sent()
    try writeAtomic(Data(#"{"\#(n.id)": {"agent": "gemini", "cut": true}}"#.utf8), to: d.store.otherURL(d.sf)); d.now += 1; d.look()
    try d.book.delete([d.key(n)], now: d.now); _ = d.book.takeRings()
    try d.book.undoLast()
    #expect(d.book.takeRings() == [d.sf])
}
