import Testing
import Foundation
@testable import TelicCore

/// A store with one surface, the worker's side of its files, and a clock that the test moves.
final class Desk {
    let store = tempStore(), sf = "desktop"
    var now = Date(timeIntervalSince1970: 1_800_000_000)
    lazy var book = RequestBook(store: store, now: now)
    var rows: [(id: String, status: String, sum: String)] = []
    deinit { try? FileManager.default.removeItem(at: store.root) }

    init() { try! store.saveAppState(Store.AppState()) }   // not the first run: answers are news
    func key(_ n: Note) -> String { sf + "/" + n.id }
    func note(_ text: String = "Make it bigger", at: Double = 0) -> Note { Note(text: text, parts: [samplePart()], created: Clock.iso(now.addingTimeInterval(at))) }
    /// A request that the worker collected.
    @discardableResult func sent(_ text: String = "Make it bigger") -> Note {
        let n = note(text); try! book.add(n, surface: sf); _ = book.send([key(n)], now: now); collect(n); row(n, "WORKING"); return n
    }
    func collect(_ n: Note) {
        let ids = ((try? JSONSerialization.jsonObject(with: Data(contentsOf: store.collectedURL(sf)))) as? [String: Any])?["ids"] as? [String] ?? []
        try! writeAtomic(JSONSerialization.data(withJSONObject: ["ids": ids + [n.id]]), to: store.collectedURL(sf))
    }
    func row(_ n: Note, _ status: String, _ sum: String = "") {
        if status.hasPrefix("DONE") { end(n) }
        rows.removeAll { $0.id == n.id }; rows.append((n.id, status, sum))
        let text = "## Rows\n| # | Request | Status | Where |\n|---|---|---|---|\n" + rows.map { "| \($0.id) | x | \($0.status) | \($0.sum) |" }.joined(separator: "\n")
        try! writeAtomic(Data(text.utf8), to: store.ledgerURL(sf)); stamp(); look()
    }
    /// changes.md changed at the time of this test clock.
    func stamp() { try! FileManager.default.setAttributes([.modificationDate: now], ofItemAtPath: store.ledgerURL(sf).path) }
    /// What the server's mark_done adds (mcp/adapters/desktop.py): the time and the count of the ends.
    func end(_ n: Note) {
        var e = store.ends(sf); e[n.id] = Store.End(at: Clock.iso(now), count: (e[n.id]?.count ?? 0) + 1)
        try! writeAtomic(JSONEncoder().encode(e), to: store.endsURL(sf))
    }
    func saw(_ ids: [String]) { book.saw(book.sight(ids)) }
    func says(_ n: Note, _ text: String, from: String = "agent", look l: Bool = true) {
        let url = store.threadURL(sf, note: n.id)
        var ms = ((try? JSONSerialization.jsonObject(with: Data(contentsOf: url))) as? [String: Any])?["messages"] as? [[String: Any]] ?? []
        ms.append(["id": "a\(ms.count)", "from": from, "text": text, "at": Clock.iso(now)])
        try! writeAtomic(JSONSerialization.data(withJSONObject: ["note": n.id, "messages": ms]), to: url); if l { look() }
    }
    func asks(_ point: String, _ text: String = "Which one?", choices: [String] = ["A", "B"]) {
        let o: [String: Any] = ["id": "q-1", "text": text, "point": point, "choices": choices, "created": Clock.iso(now)]
        try! writeAtomic(JSONSerialization.data(withJSONObject: o), to: store.askDir(sf).appendingPathComponent("q-1.json")); look()
    }
    func look() { book.refresh(now: now) }
    func wait(_ s: Double) { now += s; look() }
    func at(_ n: Note) -> Request? { book.request(key(n)) }
    func tidy(_ drafts: Set<String> = []) { book.tidy(now: now, drafts: drafts) }
    /// The ids that a worker would get from collect_notes now (mcp/adapters/website.py, _collect).
    var collectable: Set<String> {
        let ids = ((try? JSONSerialization.jsonObject(with: Data(contentsOf: store.collectedURL(sf)))) as? [String: Any])?["ids"] as? [String] ?? []
        return Set(store.sent(sf).filter { ["waiting", "sent"].contains($0.status) }.map(\.id)).subtracting(ids)
    }
}

// MARK: 1, 2: tabs, counts, replies

@Test func eachRequestIsInItsTab() {
    let d = Desk()
    let wait = d.note("waits"); try! d.book.add(wait, surface: d.sf)
    let work = d.sent("works"), ask = d.sent("asks"), done = d.sent("done"), fail = d.sent("fails"), away = d.sent("away")
    d.says(work, "I started."); d.row(ask, "NEEDS the person"); d.row(done, "DONE", "Bigger now"); d.row(fail, "FAILED"); d.row(away, "DONE")
    try! d.book.clear([d.key(away)], now: d.now)
    func ids(_ t: RequestTab) -> Set<String> { Set(RequestList(d.book.requests, tab: t, picked: []).rows.map(\.note.text)) }
    #expect(ids(.all) == ["waits", "works", "asks", "done", "fails"])
    #expect(ids(.needs) == ["works", "asks", "done", "fails"])            // a new reply, a question, and two results that were not on the screen
    #expect(ids(.waiting) == ["waits"])
    #expect(ids(.working) == ["works", "asks"])
    #expect(ids(.finished) == ["done", "fails"])
    #expect(ids(.cleared) == ["away"])
    let l = RequestList(d.book.requests, tab: .all, picked: Set(d.book.requests.map(\.id)))
    #expect(l.counts == [.all: 5, .needs: 4, .waiting: 1, .working: 2, .finished: 2, .cleared: 1])
    #expect(l.sendable.count == 1 && l.clearable.count == 2 && l.restorable.count == 1 && l.all == true)
    #expect(RequestList(d.book.requests, tab: .all, picked: [d.key(wait)]).all == nil)
}

@Test func unreadCountsOnlyTheRepliesAfterTheLastOneSeen() {
    let d = Desk(), n = d.sent()
    d.says(n, "one"); d.says(n, "two")
    #expect(d.at(n)?.unread == 2)
    d.book.markRead(d.key(n))
    #expect(d.at(n)?.unread == 0)
    d.says(n, "three")
    #expect(d.at(n)?.unread == 1)
    // The version before this one stored only the newest message that the person saw: the older ones are not news.
    let e = Desk(), m = e.sent(); e.says(m, "one"); e.says(m, "two")
    var a = Store.AppState(); a.seen = ["m:\(e.key(m))/a1"]; try! e.store.saveAppState(a)
    #expect(RequestBook(store: e.store, now: e.now).request(e.key(m))?.unread == 0)
}

@Test func aReplyOpensAFinishedOrClearedRequestAgain() throws {
    let d = Desk(), n = d.sent()
    d.says(n, "Bigger now."); d.row(n, "DONE", "Bigger now")
    d.book.markRead(d.key(n)); #expect(d.book.resultSeen(d.at(n)!))
    try d.book.clear([d.key(n)], now: d.now)
    #expect(d.at(n)?.cleared == true)
    _ = d.book.takeRings()
    try d.book.reply(d.key(n), "Not right yet", now: d.now)
    #expect(d.at(n)?.cleared == false && d.at(n)?.state == .working)
    #expect(d.book.takeRings() == ["desktop"])
    #expect(d.store.thread(d.sf, note: n.id).last?.text == "Not right yet")
    d.wait(5); #expect(d.at(n)?.state == .working)                      // the old DONE row is not a new result
    d.says(n, "It is as big as it can be."); #expect(d.at(n)?.state == .answered)
    d.row(n, "WORKING"); #expect(d.at(n)?.state == .working)            // the worker takes it up again
    d.row(n, "DONE", "Bigger now")                                      // the same words count again now
    #expect(d.at(n)?.state == .done && !d.book.resultSeen(d.at(n)!))    // and its card shows again
}

@Test func anOpenQuestionShowsInItsConversationAndTheReplyAnswersIt() throws {
    let d = Desk(), n = d.sent("Move it"), other = d.sent("Other")
    d.asks(n.id)
    #expect(d.at(n)?.state == .asks && d.at(other)?.state == .working)
    #expect(d.book.talk(d.at(n)!, now: d.now).map(\.text).contains("Which one?"))
    try d.book.reply(d.key(n), "B", answering: "q-1", now: d.now)
    #expect(d.store.questions(d.sf)[0].answer == "B" && d.store.thread(d.sf, note: n.id).isEmpty)
    #expect(d.at(n)?.state == .working && d.book.talk(d.at(n)!, now: d.now).suffix(2).map(\.text) == ["Which one?", "B"])
}

@Test func aQuestionWithNoPartStaysWithTheRequestOfItsTime() throws {
    let d = Desk(), n = d.sent("first"); d.wait(10)
    d.asks(""); #expect(d.at(n)?.state == .asks)
    d.wait(10); let later = d.sent("later")
    #expect(d.at(n)?.state == .asks && d.at(later)?.state == .working)
    // It also brings its request back from Cleared.
    let e = Desk(), m = e.sent(); e.row(m, "DONE"); try e.book.clear([e.key(m)], now: e.now); e.wait(5)
    e.asks(m.id); #expect(e.at(m)?.cleared == false && e.at(m)?.state == .asks)
}

@Test func theConversationIsInTimeOrder() {
    let d = Desk(), n = d.sent("Make it bigger")
    d.wait(60); d.says(n, "I start.")
    d.wait(60); d.row(n, "DONE", "One size larger")
    d.wait(60); d.says(n, "Look right?")
    let t = d.book.talk(d.at(n)!, now: d.now)
    #expect(t.map(\.who) == [.you, .sent, .agent, .end(.done), .agent, .agent])
    #expect(t.map(\.text)[2] == "I start." && t[3].text.hasPrefix("Done ") && t[4].text == "One size larger" && t[5].text == "Look right?")
}

// MARK: 3: send picked, delete, undo

@Test func sendPickedLeavesTheRestWhereNoWorkerLooks() {
    let d = Desk()
    let a = d.note("a"), b = d.note("b"), c = d.note("c")
    for n in [a, b, c] { try! d.book.add(n, surface: d.sf) }
    let r = d.book.send([d.key(b)], now: d.now)
    #expect(r.went == ["desktop": 1] && r.problem == nil)
    #expect(d.collectable == [b.id])
    #expect(d.at(a)?.state == .waiting && d.at(c)?.state == .waiting && d.at(b)?.state == .working)
    #expect(Set(d.store.queue(d.sf).map(\.id)) == [a.id, c.id])
}

@Test func aSendThatFailsIsHeldAndNothingIsLost() throws {
    let d = Desk(), n = d.note()
    try d.book.add(n, surface: d.sf)
    try Data("{broken".utf8).write(to: { try! FileManager.default.createDirectory(at: d.store.notesURL(d.sf).deletingLastPathComponent(), withIntermediateDirectories: true); return d.store.notesURL(d.sf) }())
    let r = d.book.send(now: d.now)
    #expect(r.went.isEmpty && r.problem?.contains("damaged") == true && d.book.held && d.at(n)?.state == .held)
    #expect(try String(contentsOf: d.store.notesURL(d.sf), encoding: .utf8) == "{broken")
    #expect(d.store.queue(d.sf).map(\.id) == [n.id])
    try d.book.add(d.note("next"), surface: d.sf)
    #expect(!d.book.held)
}

@Test func deleteStopsTheWorkerOnlyAfterUndoAndTheRequestNeverComesBack() throws {
    let d = Desk(), n = d.sent(), keep = d.sent("keep")
    try d.book.delete([d.key(n)], now: d.now)
    #expect(d.at(n) == nil && d.at(keep) != nil && d.book.undo?.text == "Deleted 1")
    d.wait(9); #expect(d.store.thread(d.sf, note: n.id).isEmpty && d.book.takeRings().isEmpty && d.book.undo != nil)
    d.wait(2)
    #expect(d.store.thread(d.sf, note: n.id).map(\.text) == [RequestBook.stopLine])
    #expect(d.book.takeRings() == ["desktop"] && d.book.undo == nil)
    #expect(d.store.sent(d.sf).first { $0.id == n.id }?.status == "dropped")    // still there for the worker's read_note and reply
    // Whatever the worker does now, it stays away: also after a restart.
    d.says(n, "Stopped."); d.row(n, "DROPPED"); d.asks(n.id)
    #expect(d.at(n) == nil && d.book.looseQuestions.isEmpty && d.at(keep)?.state == .working)
    let b = RequestBook(store: d.store, now: d.now)
    #expect(b.requests.map(\.id) == [d.key(keep)])
}

@Test func undoBringsBackEveryDeletedRequestAndNoStopGoes() throws {
    let d = Desk(), n = d.sent(), w = d.note("waits"), f = d.sent("done"); try d.book.add(w, surface: d.sf); d.row(f, "DONE")
    let before = d.book.requests
    try d.book.delete([d.key(n), d.key(w), d.key(f)], now: d.now)
    #expect(d.book.requests.isEmpty && d.store.queue(d.sf).isEmpty)
    d.wait(5); try d.book.undoLast()
    #expect(d.book.requests == before && d.store.queue(d.sf) == [w])
    d.wait(60); #expect(d.at(n)?.state == .working && d.store.thread(d.sf, note: n.id).isEmpty && d.book.takeRings().isEmpty)
}

@Test func aDeletedRequestThatNoWorkerHasIsGoneAtOnceForTheWorker() throws {
    let d = Desk(), n = d.note(); try d.book.add(n, surface: d.sf); _ = d.book.send(now: d.now)
    #expect(d.collectable == [n.id])
    try d.book.delete([d.key(n)], now: d.now)
    #expect(d.collectable.isEmpty)                                       // not even while Undo is open
    d.wait(11)
    #expect(d.store.sent(d.sf).isEmpty && d.store.thread(d.sf, note: n.id).isEmpty && d.book.takeRings().isEmpty)
}

@Test func aDeleteFromBeforeARestartIsFinished() throws {
    let d = Desk(), n = d.sent(), w = d.note("waits"); try d.book.add(w, surface: d.sf)
    try d.book.delete([d.key(n), d.key(w)], now: d.now)
    let b = RequestBook(store: d.store, now: d.now.addingTimeInterval(3))
    #expect(b.requests.isEmpty && d.store.thread(d.sf, note: n.id).isEmpty)
    b.refresh(now: d.now.addingTimeInterval(12))
    #expect(d.store.thread(d.sf, note: n.id).map(\.text) == [RequestBook.stopLine] && b.takeRings() == ["desktop"])
}

@Test func deletedPicturesStayUntilUndoIsOver() throws {
    let d = Desk(); var n = d.note(); n.parts[0].state?.picture = "shots/\(n.id)-0.png"
    let png = d.store.shotURL(d.sf, name: "\(n.id)-0.png"); try writeAtomic(Data([1]), to: png)
    try d.book.add(n, surface: d.sf); try d.book.delete([d.key(n)], now: d.now)
    #expect(FileManager.default.fileExists(atPath: png.path))
    d.wait(11); #expect(!FileManager.default.fileExists(atPath: png.path))
}

// MARK: 4, 5: clear, and the move to Cleared by itself

@Test func clearKeepsTheConversationAndTakesOnlyFinishedOnes() throws {
    let d = Desk(), a = d.sent("a"), b = d.sent("b"), c = d.sent("c")
    d.says(a, "Made."); d.row(a, "DONE"); d.row(b, "FAILED")
    try d.book.clear(RequestList(d.book.requests, tab: .all, picked: []).finished.map(\.id) + [d.key(c)], now: d.now)
    #expect(d.at(a)?.cleared == true && d.at(b)?.cleared == true && d.at(c)?.cleared == false)
    #expect(d.at(a)?.unread == 0 && d.book.talk(d.at(a)!, now: d.now).contains { $0.text == "Made." })
    try d.book.undoLast()
    #expect(d.at(a)?.cleared == false && d.at(a)?.state == .done && d.at(b)?.cleared == false)
}

@Test func aSeenDoneRequestClearsByItselfAfterTwoMinutes() {
    let d = Desk(), n = d.sent(), blind = d.sent("not seen")
    d.row(n, "DONE"); d.row(blind, "DONE")
    d.saw([d.key(n)])
    d.wait(119); d.tidy(); #expect(d.at(n)?.cleared == false)
    d.wait(2); d.tidy()
    #expect(d.at(n)?.cleared == true && d.at(blind)?.cleared == false)
}

@Test func aReplyReadAfterTheEndCountsAsSeenAndOneReadBeforeDoesNot() {
    let d = Desk(), after = d.sent(), before = d.sent()
    d.says(before, "I start."); d.book.markRead(d.key(before)); d.row(before, "DONE")
    d.row(after, "DONE"); d.says(after, "Made."); d.book.markRead(d.key(after))
    d.wait(121); d.tidy()
    #expect(d.at(after)?.cleared == true && d.at(before)?.cleared == false)
}

@Test func onlyDoneClearsByItself() throws {
    let d = Desk()
    let fail = d.sent(), drop = d.sent(), ask = d.sent(), answer = d.sent(), back = d.sent(), typed = d.sent(), unread = d.sent()
    d.row(fail, "FAILED"); d.row(drop, "DROPPED"); d.row(ask, "NEEDS it")
    for n in [answer, back, typed, unread] { d.row(n, "DONE") }
    try d.book.reply(d.key(answer), "Why?", now: d.now); d.says(answer, "Because.")
    try d.book.clear([d.key(back)], now: d.now); try d.book.bringBack([d.key(back)])
    let all = [fail, drop, ask, answer, back, typed, unread]
    d.saw(all.map(d.key)); all.forEach { d.book.markRead(d.key($0)) }
    d.says(unread, "One more thing.")
    d.wait(500); d.tidy([d.key(typed)])
    for n in all { #expect(d.at(n)?.cleared == false) }
}

@Test func aLateReplyKeepsARequestOrBringsItBack() {
    let d = Desk(), n = d.sent()
    d.row(n, "DONE"); d.saw([d.key(n)]); d.wait(121)
    d.says(n, "Wait, one more thing.", look: false)          // it came after the last look, right before the move
    d.tidy(); #expect(d.at(n)?.cleared == false && d.at(n)?.unread == 1)
    d.book.markRead(d.key(n)); d.wait(121); d.tidy(); #expect(d.at(n)?.cleared == true)
    d.wait(7200); #expect(d.at(n)?.cleared == true)
    d.says(n, "Now it is live."); #expect(d.at(n)?.cleared == false && d.at(n)?.unread == 1)
    // One that the person cleared stays there.
    let m = d.sent(); d.row(m, "DONE"); try! d.book.clear([d.key(m)], now: d.now); d.wait(5); d.says(m, "Late.")
    #expect(d.at(m)?.cleared == true && d.at(m)?.unread == 1)
}

@Test func aThreadThatCannotBeReadKeepsTheRequest() throws {
    let d = Desk(), n = d.sent()
    d.says(n, "Made."); d.row(n, "DONE"); d.book.markRead(d.key(n)); d.wait(121)
    try Data("{broken".utf8).write(to: d.store.threadURL(d.sf, note: n.id))
    d.tidy(); #expect(d.at(n)?.cleared == false && d.book.unreadable(d.at(n)!) != nil)
}

@Test func aRowIsSeenOnlyInsideTheListsWindow() {
    #expect(Sight.visible(top: 0, bottom: 56, height: 372) && Sight.visible(top: 350, bottom: 406, height: 372))
    #expect(!Sight.visible(top: 372, bottom: 428, height: 372) && !Sight.visible(top: 366, bottom: 422, height: 372))
    #expect(!Sight.visible(top: -60, bottom: -4, height: 372) && !Sight.visible(top: 10, bottom: 10, height: 372))
}

// MARK: 8, 9: a reply that is not saved, and old data

@Test func aReplyThatIsNotSavedGivesTheReasonAndChangesNothing() throws {
    let d = Desk(), n = d.sent(); d.row(n, "DONE")
    try Data("{broken".utf8).write(to: { let u = d.store.threadURL(d.sf, note: n.id); try! FileManager.default.createDirectory(at: u.deletingLastPathComponent(), withIntermediateDirectories: true); return u }())
    #expect(throws: (any Error).self) { try d.book.reply(d.key(n), "Not right", now: d.now) }
    #expect(d.at(n)?.state == .done && d.book.takeRings().isEmpty)
    #expect(throws: (any Error).self) { try d.book.reply(d.key(n), String(repeating: "x", count: 1001), now: d.now) }
}

@Test func theFilesOfTheVersionBeforeLoadWithNothingLost() throws {
    let s = tempStore(); defer { try? FileManager.default.removeItem(at: s.root) }
    let now = Date(timeIntervalSince1970: 1_800_000_000)
    let notes = (0..<40).map { i -> Note in var n = Note(text: "n\(i)", parts: [samplePart()], created: Clock.iso(now.addingTimeInterval(Double(i - 100)))); n.status = "sent"; return n }
    let wait = Note(text: "waits", parts: [samplePart()], created: Clock.iso(now))
    try s.saveSent("desktop", notes); try s.saveQueue("desktop", [wait])
    // 0 to 34 are done, except 3. The person closed the card of 20, and not the card of 21.
    let rows = notes.enumerated().filter { $0.offset < 35 && $0.offset != 3 }.map { "| \($0.element.id) | x | DONE | |" }.joined(separator: "\n")
    try writeAtomic(Data("## Rows\n| # | R | S | W |\n|---|---|---|---|\n\(rows)\n".utf8), to: s.ledgerURL("desktop"))
    try writeAtomic(Data(#"{"messages":[{"id":"a1","from":"agent","text":"old words","at":"2026-12-01T10:00:00Z"}]}"#.utf8), to: s.threadURL("desktop", note: notes[1].id))
    var a = Store.AppState(); a.seen = ["d:desktop/\(notes[20].id)", "m:desktop/\(notes[1].id)/a1"]; try s.saveAppState(a)
    let notesBefore = try Data(contentsOf: s.notesURL("desktop"))

    let b = RequestBook(store: s, now: now)
    #expect(b.requests.count == 41)
    let by = Dictionary(uniqueKeysWithValues: b.requests.map { ($0.note.text, $0) })
    #expect(by["n1"]!.cleared && by["n1"]!.unread == 0)                 // below the newest 30: that version showed it nowhere
    #expect(b.talk(by["n1"]!, now: now).map(\.text) == ["n1", "old words", "Done"])
    #expect(by["n3"]!.state == .working && !by["n3"]!.cleared)          // not finished: it stays in the list
    #expect(by["n20"]!.state == .done && by["n21"]!.state == .done && by["n39"]!.state == .working && by["waits"]!.state == .waiting)
    #expect(try Data(contentsOf: s.notesURL("desktop")) == notesBefore)
    // The first look is on disk: later notes do not move the line between shown and not shown.
    try s.saveSent("desktop", notes + (0..<10).map { Note(text: "new\($0)", parts: [samplePart()], status: "sent") })
    #expect(RequestBook(store: s, now: now).requests.filter(\.cleared).count == b.requests.filter(\.cleared).count)
    b.tidy(now: now, drafts: [])
    #expect(b.request(by["n20"]!.id)!.cleared && !b.request(by["n21"]!.id)!.cleared)   // only the one whose card was closed
}

@Test func aDamagedFileGoesAsideAndIsNotOverwritten() throws {
    let s = tempStore(); defer { try? FileManager.default.removeItem(at: s.root) }
    try writeAtomic(Data("{broken".utf8), to: s.queueURL("desktop"))
    let b = RequestBook(store: s, now: Date())
    #expect(b.takeTrouble()?.contains("queue.json was damaged") == true && b.takeTrouble() == nil)
    try b.add(Note(text: "new", parts: [samplePart()]), surface: "desktop")
    let kept = try FileManager.default.contentsOfDirectory(atPath: s.dir("desktop").path).filter { $0.hasPrefix("queue.damaged-") }
    let file = try #require(kept.first)
    #expect(try kept.count == 1 && String(contentsOf: s.dir("desktop").appendingPathComponent(file), encoding: .utf8) == "{broken")
}

@Test func marksLiveOutsideTheNotesFile() throws {
    // collect_notes rejects a note with a field that note.schema.json does not name.
    let d = Desk(), n = d.sent(); d.row(n, "DONE"); try d.book.clear([d.key(n)], now: d.now)
    let o = try JSONSerialization.jsonObject(with: Data(contentsOf: d.store.notesURL(d.sf))) as! [String: Any]
    #expect(Set((o["notes"] as! [[String: Any]])[0].keys).isSubset(of: ["id", "text", "parts", "created", "size", "status"]))
    #expect(RequestBook(store: d.store, now: d.now).request(d.key(n))?.cleared == true)      // and they survive a restart
}

@Test func onTheFirstRunOldAnswersAreNotNews() throws {
    let s = tempStore(); defer { try? FileManager.default.removeItem(at: s.root) }
    var n = Note(text: "old", parts: [samplePart()]); n.status = "sent"; try s.saveSent("desktop", [n])
    try writeAtomic(Data(#"{"messages":[{"id":"a1","from":"agent","text":"Made.","at":"2026-12-01T10:00:00Z"}]}"#.utf8), to: s.threadURL("desktop", note: n.id))
    let b = RequestBook(store: s, now: Date())
    #expect(b.requests[0].unread == 0 && s.appState().seen.contains("m:desktop/\(n.id)/a1"))
}
