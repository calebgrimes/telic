import Testing
import Foundation
@testable import TelicCore

private extension Desk {
    /// The worker edits changes.md itself: no mark_done, so no entry in ends.json.
    func hand(_ n: Note, _ status: String, _ sum: String) {
        try! writeAtomic(Data("## Rows\n| # | R | S | W |\n|---|---|---|---|\n| \(n.id) | x | \(status) | \(sum) |\n".utf8), to: store.ledgerURL(sf)); look()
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
