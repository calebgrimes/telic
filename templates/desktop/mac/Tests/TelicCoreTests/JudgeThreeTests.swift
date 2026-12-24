import Testing
import Foundation
@testable import TelicCore

private extension Desk {
    /// The worker edits changes.md itself: no mark_done, so no entry in ends.json.
    func hand(_ n: Note, _ status: String, _ sum: String = "x", look l: Bool = true) {
        try! writeAtomic(Data("## Rows\n| # | R | S | W |\n|---|---|---|---|\n| \(n.id) | x | \(status) | \(sum) |\n".utf8), to: store.ledgerURL(sf)); stamp(); if l { look() }
    }
    func ask(_ n: Note) {
        try! writeAtomic(JSONSerialization.data(withJSONObject: ["id": "q-1", "text": "Which?", "point": n.id, "choices": ["A", "B"], "created": Clock.iso(now)]), to: store.askDir(sf).appendingPathComponent("q-1.json"))
    }
}

@Test func aResultSetByHandReplacesAnOldQuestion() throws {
    let d = Desk(), n = d.sent(); d.asks(n.id); d.wait(300)
    #expect(d.at(n)?.state == .asks)
    d.hand(n, "FAILED", "No access"); d.wait(5)
    #expect(d.at(n)?.state == .failed)
    _ = d.book.takeRings()
    try d.book.reply(d.key(n), "Try the other folder", answering: d.book.question(d.at(n)!)?.id, now: d.now)
    #expect(d.book.takeRings() == ["desktop"])
}

@Test func undoOfClearLeavesARequestThatAReplyOpened() throws {
    let d = Desk(), n = d.sent(), m = d.sent(); d.row(n, "DONE", "Bigger"); d.row(m, "DONE", "x")
    try d.book.clear([d.key(n), d.key(m)], now: d.now); d.wait(3)
    try d.book.reply(d.key(n), "Not right", now: d.now)
    try d.book.undoLast(); d.wait(1)
    #expect(d.at(n)?.state == .working)
    #expect(d.at(m)?.state == .done && d.at(m)?.cleared == false)
}

@Test func aQuestionAfterAResultShowsWhenTheAppStartsLater() throws {
    let d = Desk(), n = d.sent(); d.now += 60; d.hand(n, "FAILED", look: false)
    d.now += 60; d.ask(n); d.now += 600
    #expect(RequestBook(store: d.store, now: d.now).request(d.key(n))?.state == .asks)
}

@Test func anOldQuestionStaysClosedAfterAReply() throws {
    let d = Desk(), n = d.sent(); d.ask(n); d.wait(300); d.hand(n, "FAILED")
    #expect(d.at(n)?.state == .failed)
    d.wait(5); try d.book.reply(d.key(n), "Try the other folder", now: d.now)
    #expect(d.at(n)?.state == .working)
    _ = d.book.takeRings(); d.wait(5)
    try d.book.reply(d.key(n), "And be quick", answering: d.book.question(d.at(n)!)?.id, now: d.now)
    #expect(d.book.takeRings() == ["desktop"])
}

@Test func theFirstStartKnowsWhichQuestionIsOld() throws {
    let d = Desk(); var n = d.note(); n.status = "sent"; try d.store.saveSent(d.sf, [n]); d.ask(n)
    d.now += 300; d.end(n); d.hand(n, "DONE (assumed: A)", look: false); d.now += 60
    #expect(RequestBook(store: d.store, now: d.now).requests[0].state == .done)
}

@Test func undoOfClearKeepsAnAnsweredReplyRead() throws {
    let d = Desk(), n = d.sent(), m = d.sent(); d.says(n, "Made."); d.says(m, "Made."); d.row(n, "DONE", "x"); d.row(m, "DONE", "x")
    try d.book.clear([d.key(n), d.key(m)], now: d.now); d.wait(2)
    try d.book.reply(d.key(n), "Not right", now: d.now); try d.book.undoLast(); d.wait(1)
    #expect(d.at(n)?.unread == 0)
    #expect(d.at(m)?.unread == 1)
}

@Test(arguments: [false, true]) func theFirstStartOpensARequestWithAReplyThatNoWorkerRead(read: Bool) throws {
    let d = Desk(); var n = d.note(); n.status = "sent"; try d.store.saveSent(d.sf, [n]); d.hand(n, "DONE", look: false)
    d.says(n, "Made.", look: false); try d.store.addPersonMessage(d.sf, note: n.id, text: "Not right", now: d.now)
    let ms = d.store.thread(d.sf, note: n.id)
    var a = Store.AppState(); a.seen = ["d:\(d.key(n))", "m:\(d.key(n))/\(ms[0].id)"]; try d.store.saveAppState(a)
    if read { try writeAtomic(Data("\(n.id)/\(ms[1].id)\n".utf8), to: d.store.heardURL(d.sf)) }
    d.now += 600; let b = RequestBook(store: d.store, now: d.now)
    #expect(b.requests[0].state == (read ? .done : .working))
    #expect(b.takeRings() == (read ? [] : ["desktop"]))
    b.tidy(now: d.now, drafts: []); #expect(b.requests[0].cleared == read)
}

@Test func aQuestionThatAResultClosedCanStillBeAnswered() throws {
    let d = Desk(), n = d.sent(); d.wait(10); d.asks(n.id, "Send these notes to app1 from now on?")
    d.wait(120); d.row(n, "DONE", "Made")
    #expect(d.at(n)?.state == .done && d.book.looseQuestions.isEmpty)       // no card: many old ones would fill the screen
    let q = try #require(d.book.openQuestion(d.at(n)!)); _ = d.book.takeRings()
    // Typed words are a reply, not an answer to the old question.
    #expect(d.book.question(d.at(n)!) == nil)
    try d.book.choose(d.at(n)!, q, "A", now: d.now)
    #expect(d.book.openQuestion(d.at(n)!) == nil && d.at(n)?.state == .done)
    #expect(d.store.questions(d.sf)[0].answer == "A")
    #expect(d.book.takeRings() == ["desktop"])
}

@Test func aFailedSaveDoesNotRepeatTheStop() throws {
    let d = Desk(), n = d.sent(), dir = d.store.dir(d.sf).path, stops = { d.store.thread(d.sf, note: n.id).filter { $0.text == RequestBook.stopLine }.count }
    d.row(n, "WORKING"); try d.book.delete([d.key(n)], now: d.now)
    try FileManager.default.setAttributes([.posixPermissions: 0o555], ofItemAtPath: dir)      // the thread can be written, requests.json can not
    d.wait(30); d.wait(1); d.wait(1)
    #expect(stops() == 1 && d.book.trouble != nil)
    try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: dir)
    d.wait(1); #expect(stops() == 1)
}

@Test func anAnswerTypedOnACardWhileTheRequestEndsRingsTheWorker() throws {
    for ended in [false, true] {
        let d = Desk(), n = d.sent(); d.wait(10); d.asks(n.id); d.wait(10)
        if ended { d.row(n, "DONE", "Made") }
        _ = d.book.takeRings(); try d.book.answer(d.sf, question: "q-1", "The left one", now: d.now)
        #expect(d.store.questions(d.sf)[0].answer == "The left one" && d.book.takeRings() == (ended ? ["desktop"] : []))
    }
}
