import Testing
import Foundation
@testable import TelicCore

func tempStore() -> Store {
    let d = FileManager.default.temporaryDirectory.appendingPathComponent("telic-desktop-test-\(UUID().uuidString)")
    return Store(root: d)
}

func samplePart(_ surface: String = "desktop") -> Part {
    Part(id: "ax:com.apple.TextEdit:0123456789ab", name: "Bold button", kind: "button", surface: surface, location: "TextEdit: Untitled",
         box: Box(x: 10, y: 20, w: 30, h: 40, viewport: Viewport(w: 1512, h: 982)), selector: "ax:com.apple.TextEdit|AXWindow[0]/AXButton[0]",
         state: PartState(app: "TextEdit", bundle_id: "com.apple.TextEdit", window: "Untitled", role: "AXButton",
                          display: DisplayRef(index: 0, origin: Origin(x: 0, y: 0), scale: 2)))
}

/// The repo root: this file is templates/desktop/mac/Tests/TelicCoreTests/StoreTests.swift.
let repoRoot = (0..<6).reduce(URL(fileURLWithPath: #filePath)) { u, _ in u.deletingLastPathComponent() }

@Test func theSharedExampleNotesDecodeIntoTheSwiftModel() throws {
    // The same file that python3 protocol/conformance.py protocol/examples/desktop checks. If a field name drifts, this fails.
    let data = try Data(contentsOf: repoRoot.appendingPathComponent("protocol/examples/desktop/notes.json"))
    let notes = try JSONDecoder().decode([Note].self, from: data)
    #expect(notes.count == 3)
    #expect(notes[2].parts.count == 2 && notes[2].parts[0].state?.bundle_id == "com.apple.TextEdit")
    #expect(notes.allSatisfy { Limits.problems($0).isEmpty })
}

@Test func anEncodedNoteHasOnlyFieldsTheSchemaNames() throws {
    let n = Note(text: "Why is this empty?", parts: [samplePart()])
    let o = try JSONSerialization.jsonObject(with: Limits.encoder().encode(n)) as! [String: Any]
    let schema = try JSONSerialization.jsonObject(with: Data(contentsOf: repoRoot.appendingPathComponent("protocol/note.schema.json"))) as! [String: Any]
    let allowed = Set((schema["properties"] as! [String: Any]).keys)
    #expect(Set(o.keys).isSubset(of: allowed))
    let part = (o["parts"] as! [[String: Any]])[0]
    let pschema = try JSONSerialization.jsonObject(with: Data(contentsOf: repoRoot.appendingPathComponent("protocol/part.schema.json"))) as! [String: Any]
    #expect(Set(part.keys).isSubset(of: Set((pschema["properties"] as! [String: Any]).keys)))
    #expect(part["text"] == nil)     // an absent optional is absent, not null
}

@Test func limitsRefuseBadNotes() {
    var n = Note(text: "ok", parts: [samplePart()])
    #expect(Limits.problems(n).isEmpty)
    n.text = String(repeating: "x", count: 4001)
    #expect(!Limits.problems(n).isEmpty)
    n.text = "ok"; n.id = "7"
    #expect(!Limits.problems(n).isEmpty)
    n.id = UUID().uuidString.lowercased(); n.parts = []
    #expect(!Limits.problems(n).isEmpty)
    n.parts = Array(repeating: samplePart(), count: 31)
    #expect(!Limits.problems(n).isEmpty)
    n.parts = [samplePart()]
    n.parts[0].text = String(repeating: "y", count: 70_000)
    #expect(Limits.problems(n).contains { $0.contains("bytes") })
}

@Test func sendMovesTheQueueToNotesJSONAndKeepsBadNotesQueued() throws {
    let s = tempStore(); defer { try? FileManager.default.removeItem(at: s.root) }
    let good = Note(text: "Make this bigger", parts: [samplePart()])
    var bad = Note(text: "x", parts: [samplePart()]); bad.parts[0].text = String(repeating: "y", count: 70_000)
    try s.saveQueue("desktop", [good, bad])
    let r = try s.send("desktop")
    #expect(r.sent == [good.id] && r.problems.count == 1)
    #expect(s.sent("desktop").map { $0.id } == [good.id] && s.sent("desktop")[0].status == "sent")
    #expect(s.queue("desktop").map { $0.id } == [bad.id])
    // Sending the same note again adds no second copy.
    try s.saveQueue("desktop", [good])
    _ = try s.send("desktop")
    #expect(s.sent("desktop").count == 1)
    // A leftover temp file is never left behind.
    let kit = s.notesURL("desktop").deletingLastPathComponent()
    #expect(((try? FileManager.default.contentsOfDirectory(atPath: kit.path)) ?? []).allSatisfy { !$0.hasSuffix(".tmp") })
}

@Test func ledgerRowsGiveTheState() {
    let text = """
    # Desktop change ledger

    ## Rows
    | # | Request | Status | Where |
    |---|---|---|---|
    | aaaa | Bold: "why" | WORKING | |
    | bbbb | Font: "same height" | DONE 4be91c0 (assumed: x) | Done in the sheet |
    | cccc | Zoom | DROPPED | |

    ## Notes
    | dddd | no | DONE | |
    """
    let rows = Store.parseLedger(text)
    #expect(rows.count == 3 && rows["dddd"] == nil)
    #expect(RequestState.of(queued: false, row: rows["aaaa"]) == .working)
    #expect(rows["bbbb"]?.end == .done && rows["bbbb"]?.summary == "Done in the sheet")
    #expect(rows["cccc"]?.end == .dropped)
    #expect(LedgerRow(id: "e", status: "FAILED", summary: "").end == .failed)
    #expect(RequestState.of(queued: false, row: LedgerRow(id: "f", status: "NEEDS the person", summary: "")) == .asks)
    #expect(RequestState.of(queued: false, row: nil) == .working)
    #expect(RequestState.of(queued: true, row: nil) == .waiting)
}

@Test func personMessageKeepsTheAgentMessageAndRefusesADamagedFile() throws {
    let s = tempStore(); defer { try? FileManager.default.removeItem(at: s.root) }
    let url = s.threadURL("desktop", note: "n1")
    try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
    try Data(#"{"note":"n1","messages":[{"id":"a1","from":"agent","text":"It makes text bold.","at":"2026-12-19T10:00:00Z"}]}"#.utf8).write(to: url)
    try s.addPersonMessage("desktop", note: "n1", text: "  And when it is bold already?  ")
    let m = s.thread("desktop", note: "n1")
    #expect(m.map { $0.from } == ["agent", "person"] && m[1].text == "And when it is bold already?")
    try Data("{not json".utf8).write(to: url)
    #expect(throws: (any Error).self) { try s.addPersonMessage("desktop", note: "n1", text: "again") }
    #expect(try String(contentsOf: url, encoding: .utf8) == "{not json")
    #expect(throws: (any Error).self) { try s.addPersonMessage("desktop", note: "n2", text: "   ") }
    // Too long: refused with a reason, never cut.
    #expect(throws: (any Error).self) { try s.addPersonMessage("desktop", note: "n2", text: String(repeating: "x", count: 1001)) }
}

@Test func answerIsWrittenIntoTheQuestionFileAndKeepsItsOtherFields() throws {
    let s = tempStore(); defer { try? FileManager.default.removeItem(at: s.root) }
    let dir = s.askDir("desktop")
    try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
    try Data(#"{"id":"q-1","text":"Toolbar button or menu item?","point":"n1","choices":["Toolbar button","Menu item"],"created":"2026-12-19T10:00:00Z"}"#.utf8)
        .write(to: dir.appendingPathComponent("q-1.json"))
    let open = s.openQuestions("desktop")
    #expect(open.count == 1 && open[0].choices == ["Toolbar button", "Menu item"] && open[0].point == "n1")
    try s.answer("desktop", question: "q-1", text: "Menu item")
    let o = try JSONSerialization.jsonObject(with: Data(contentsOf: dir.appendingPathComponent("q-1.json"))) as! [String: Any]
    #expect(o["answer"] as? String == "Menu item" && o["answeredAt"] != nil && o["point"] as? String == "n1")
    #expect(s.openQuestions("desktop").isEmpty)
    #expect(throws: (any Error).self) { try s.answer("desktop", question: "q-none", text: "x") }
}
