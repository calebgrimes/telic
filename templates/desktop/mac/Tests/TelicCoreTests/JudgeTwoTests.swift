// From the second cold review. The app is closed while the worker works.
import Testing
import Foundation
@testable import TelicCore
extension Desk {   // the app is closed: files change and nobody looks
    func quiet(_ n: Note, _ status: String, _ sum: String) {
        if status == "DONE" { end(n) }                               // as mark_done does
        try! writeAtomic(Data("## Rows\n| # | R | S | W |\n|---|---|---|---|\n| \(n.id) | x | \(status) | \(sum) |\n".utf8), to: store.ledgerURL(sf)) }
    func quietAsk(_ p: String) {
        try! writeAtomic(JSONSerialization.data(withJSONObject: ["id": "q-1", "text": "Also the footer?", "point": p, "choices": ["Yes", "No"], "created": Clock.iso(now)]), to: store.askDir(sf).appendingPathComponent("q-1.json")) }
}
@Test func kA_questionAfterDoneWhileClosed() {
    let d = Desk(), n = d.sent(); _ = d.book.requests
    d.now += 60; d.quiet(n, "DONE", "Bigger"); d.now += 60; d.quietAsk(n.id); d.now += 600
    let b = RequestBook(store: d.store, now: d.now), r = b.request(d.key(n))!
    #expect(b.question(r) != nil); #expect(r.state == .asks); #expect(b.looseQuestions.isEmpty, "it is on its request, so not a loose card too")
}
@Test func kB_questionInTheSameSecond() {
    let d = Desk(), n = d.sent(); _ = d.book.requests
    d.now += 60; d.quiet(n, "DONE", "Bigger"); d.quietAsk(n.id); d.now += 1; d.look()
    #expect(d.at(n)?.state == .asks)
}
@Test func kC_sameRowDoneWhileClosed() throws {
    let d = Desk(), n = d.sent(); d.row(n, "DONE", "Bigger"); try d.book.reply(d.key(n), "More", now: d.now)
    d.quiet(n, "WORKING", "Bigger"); d.now += 60; d.quiet(n, "DONE", "Bigger"); d.now += 60
    let b = RequestBook(store: d.store, now: d.now)
    #expect(b.request(d.key(n))?.state == .done)
}
@Test func kD_rowSeenWhileWorkingThenDone() {
    let d = Desk(), n = d.sent(); let sighted = d.book.sight([d.key(n)])      // Controller.look: on the screen as With Claude
    d.wait(5); d.row(n, "DONE", "Bigger")                        // a conversation is open now, the list is not on the screen
    d.book.saw(sighted)                                          // Controller.closeRequests -> saw()
    #expect(d.at(n)?.news == true); d.wait(121); d.tidy(); #expect(d.at(n)?.cleared == false)
}

@Test func withAnOlderKitTheNewerOfResultAndQuestionShows() throws {
    let d = Desk(), n = d.sent(); d.asks(n.id); d.wait(60)
    let file = try Data(contentsOf: d.store.ledgerURL(d.sf)); try writeAtomic(Data(String(decoding: file, as: UTF8.self).replacingOccurrences(of: "WORKING", with: "DONE").utf8), to: d.store.ledgerURL(d.sf))
    d.stamp(); d.look(); #expect(!FileManager.default.fileExists(atPath: d.store.endsURL(d.sf).path) && d.at(n)?.state == .done)
    d.wait(60); d.asks(n.id); #expect(d.at(n)?.state == .asks)
    try d.book.reply(d.key(n), "A", answering: "q-1", now: d.now); #expect(d.at(n)?.state == .done)
}
@Test func aSecondEndAfterTheRowWasOnTheScreenIsNotSeen() {
    let d = Desk(), n = d.sent(); d.row(n, "DONE", "Bigger"); let sighted = d.book.sight([d.key(n)])
    d.wait(5); d.row(n, "DONE", "Bigger"); d.book.saw(sighted)
    #expect(d.at(n)?.news == true)
}
@Test func oldFailedRequestsAreNotNewAtTheFirstStart() throws {
    let s = tempStore(); defer { try? FileManager.default.removeItem(at: s.root) }
    var n = Note(text: "old", parts: [samplePart()]); n.status = "sent"; try s.saveSent("desktop", [n]); try s.saveAppState(.init())
    try writeAtomic(Data("## Rows\n| # | R | S | W |\n|---|---|---|---|\n| \(n.id) | x | FAILED | |\n".utf8), to: s.ledgerURL("desktop"))
    let r = RequestBook(store: s).requests[0]; #expect(r.state == .failed && !r.news && !r.cleared)
}
