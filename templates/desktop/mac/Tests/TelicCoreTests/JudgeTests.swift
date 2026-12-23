import Testing
import Foundation
@testable import TelicCore
// From the cold review of the Requests panel: each test states the wanted behavior of one fault that it found.
@Test func jA_replyOnDoneCardIsNotAnAnswer() throws {
    let d = Desk(), n = d.sent(); d.row(n, "DONE", "Bigger"); d.asks(n.id, "Delete the old file?")
    try d.book.reply(d.key(n), "Make the title blue too", now: d.now)   // Controller.cardReply for the .done card calls this
    #expect(d.store.thread(d.sf, note: n.id).last?.text == "Make the title blue too")
    #expect(d.store.questions(d.sf)[0].answer == nil)
    #expect(d.book.takeRings() == ["desktop"])
}
@Test func jB_secondDoneSameRow() throws {
    let d = Desk(), n = d.sent(); d.row(n, "DONE", "Bigger")
    try d.book.reply(d.key(n), "More", now: d.now); d.wait(60)
    d.row(n, "WORKING", "Bigger")      // the desktop server does this when it hands the reply over (mcp/adapters/desktop.py, reopen)
    d.wait(60); d.row(n, "DONE", "Bigger")
    #expect(d.at(n)?.state == .done); d.wait(86400); #expect(d.at(n)?.state == .done)
}
@Test func jC1_clearAnsweredThenResult() throws {
    let d = Desk(), n = d.sent(); d.row(n, "DONE", "Bigger")
    try d.book.reply(d.key(n), "More", now: d.now); d.wait(5); d.says(n, "On it.")
    #expect(d.at(n)?.state == .answered)      // with no WORKING row (an older server), "On it." reads as an answer
    try d.book.clear([d.key(n)], now: d.now); #expect(d.at(n)?.cleared == true); d.wait(60); d.says(n, "It broke, see this."); d.row(n, "DONE", "Bigger again")
    #expect(d.at(n)?.cleared == false)
    #expect(d.book.requests.filter(RequestTab.needs.holds).count == 1)
}
@Test func jC2_deleteAnsweredStops() throws {
    let d = Desk(), n = d.sent(); d.row(n, "DONE", "Bigger")
    try d.book.reply(d.key(n), "More", now: d.now); d.wait(5); d.says(n, "On it."); _ = d.book.takeRings()
    try d.book.delete([d.key(n)], now: d.now); d.wait(11)
    #expect(d.book.takeRings() == ["desktop"])
    #expect(d.store.thread(d.sf, note: n.id).last?.text == RequestBook.stopLine)
}
@Test func jD_doneWithNoReplyIsForYou() {
    let d = Desk(), n = d.sent(); d.row(n, "DONE", "Bigger")
    let b = RequestBook(store: d.store, now: d.now)
    #expect(b.requests.filter(RequestTab.needs.holds).count == 1, "unseen result")
    _ = n
}
@Test func jE_undoRingsAgain() throws {
    let d = Desk(), n = d.note(); try d.book.add(n, surface: d.sf); _ = d.book.send(now: d.now)
    try d.book.delete([d.key(n)], now: d.now); d.wait(4)
    #expect(d.collectable.isEmpty)         // the worker that was rung looks now, and finds nothing
    try d.book.undoLast(); d.wait(1)
    #expect(d.collectable == [n.id]); #expect(d.book.takeRings() == ["desktop"])
}
@Test func jF_noStopWhenDoneInUndo() throws {
    let d = Desk(), n = d.sent(); try d.book.delete([d.key(n)], now: d.now); d.wait(4)
    d.row(n, "DONE", "Bigger"); d.wait(7)
    #expect(d.book.takeRings().isEmpty)
}
@Test func jG_clearFinishedUndoKeepsUnread() throws {
    let d = Desk(), n = d.sent(); d.says(n, "I left one part open: tell me the name."); d.row(n, "DONE", "Bigger")
    #expect(d.at(n)?.unread == 1)
    try d.book.clear(RequestList(d.book.requests, tab: .all, picked: []).finished.map(\.id), now: d.now)
    try d.book.undoLast(); #expect(d.at(n)?.unread == 1)
}
@Test func jH_migrationUnread() throws {
    let d = Desk(); var notes: [Note] = []
    for i in 0..<31 { var n = d.note("n\(i)", at: Double(i)); n.status = "sent"; notes.append(n) }
    try d.store.saveSent(d.sf, notes); d.says(notes[0], "Unread words", look: false)
    let url = d.store.ledgerURL(d.sf)
    try writeAtomic(Data("## Rows\n| # | R | S | W |\n|---|---|---|---|\n| \(notes[0].id) | x | DONE | |\n".utf8), to: url)
    let b = RequestBook(store: d.store, now: d.now)
    let r = b.requests.first { $0.note.text == "n0" }!
    #expect(r.unread == 1); #expect(!r.cleared)
}
@Test func jI_timedOutQuestionThenDone() throws {
    let d = Desk(), n = d.sent(); d.asks(n.id); d.wait(300); d.row(n, "DONE (assumed: A)", "Bigger")
    #expect(d.at(n)?.state == .done, "state after DONE (assumed)")
    #expect(RequestList(d.book.requests, tab: .all, picked: []).finished.count == 1)
    try d.book.reply(d.key(n), "Not right, use B", now: d.now)
    #expect(d.store.thread(d.sf, note: n.id).count == 1, "reply is in the thread")
    #expect(d.book.takeRings() == ["desktop"], "worker rung")
    #expect(d.at(n)?.state == .working, "opened again")
}

@Test func aClearedAnsweredRequestComesBackForAMessageOrAChangedRow() throws {
    for message in [true, false] {
        let d = Desk(), n = d.sent(); d.row(n, "DONE", "Bigger")
        try d.book.reply(d.key(n), "More", now: d.now); d.wait(5); d.says(n, "It is at its limit.")
        #expect(RequestList(d.book.requests, tab: .all, picked: []).finished.isEmpty)       // Clear finished leaves it
        try d.book.clear([d.key(n)], now: d.now); d.wait(60); #expect(d.at(n)?.cleared == true)
        if message { d.says(n, "Wait.") } else { d.row(n, "WORKING") }
        #expect(d.at(n)?.cleared == false)
    }
}
@Test func onlyAStopNeverStartsAWorker() throws {
    let d = Desk(), n = d.sent(), m = d.sent(); _ = d.book.takeRings()
    try d.book.delete([d.key(n)], now: d.now); d.wait(11)
    #expect(d.book.stopRings == ["desktop"])
    try d.book.reply(d.key(m), "And this", now: d.now)
    #expect(d.book.stopRings.isEmpty && d.book.takeRings() == ["desktop"])
}
@Test func undoOfAClearGivesTheUnreadMarkBackAndClearFinishedTakesUnreadOnes() throws {
    let d = Desk(), n = d.sent(); d.says(n, "Look."); d.row(n, "FAILED")
    let l = RequestList(d.book.requests, tab: .all, picked: []); #expect(l.finished.count == 1)
    try d.book.clear(l.finished.map(\.id), now: d.now); #expect(d.at(n)?.cleared == true && d.at(n)?.unread == 0)
    try d.book.undoLast(); #expect(d.at(n)?.cleared == false && d.at(n)?.unread == 1)
}
@Test func aResultIsNewsUntilItsCardOrRowWasOnTheScreen() {
    let d = Desk(), card = d.sent(), row = d.sent(), fail = d.sent()
    d.row(card, "DONE"); d.row(row, "DONE"); d.row(fail, "FAILED")
    func n() -> Int { d.book.requests.filter(RequestTab.needs.holds).count }
    #expect(n() == 3); d.book.showed(d.key(card)); #expect(n() == 2); d.book.saw([d.key(row), d.key(fail)]); #expect(n() == 0)
    d.wait(121); d.tidy(); #expect(d.at(row)?.cleared == true && d.at(card)?.cleared == false)      // a card on the screen is not read yet
}
@Test func aReadErrorSetsNothingAsideAndIsTriedAgain() throws {
    let s = tempStore(); defer { try? FileManager.default.removeItem(at: s.root) }
    try s.saveQueue("desktop", [Note(text: "waits", parts: [samplePart()])]); try s.saveAppState(.init())
    let q = s.queueURL("desktop").path
    try FileManager.default.setAttributes([.posixPermissions: 0], ofItemAtPath: q)
    let b = RequestBook(store: s); #expect(b.requests.isEmpty && b.notice == nil && b.takeTrouble() != nil)
    #expect(throws: (any Error).self) { try b.add(Note(text: "new", parts: [samplePart()]), surface: "desktop") }
    try FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: q)
    b.refresh(now: Date()); #expect(b.requests.map(\.note.text) == ["waits"])
}
@Test func aDamagedFileKeepsItsNoticeUntilThePersonClosesIt() throws {
    let s = tempStore(); defer { try? FileManager.default.removeItem(at: s.root) }
    try writeAtomic(Data("{broken".utf8), to: s.queueURL("desktop")); try writeAtomic(Data("[".utf8), to: s.appStateURL)
    let b = RequestBook(store: s)
    #expect(b.notice?.contains("queue.damaged-") == true && b.notice?.contains("app-state.damaged-") == true)
    let c = RequestBook(store: s); #expect(c.notice == b.notice)
    c.closeNotice(); #expect(RequestBook(store: s).notice == nil)
}
