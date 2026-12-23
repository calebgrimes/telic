import Testing
import Foundation
@testable import TelicCore

@Test func onlyAQuestionOrAFinishedChangeFloats() {
    #expect(CardRules.floats(kind: .question, word: "WORKING"))
    #expect(CardRules.floats(kind: .done, word: "DONE"))
    #expect(CardRules.floats(kind: .reply, word: "DONE"))
    #expect(!CardRules.floats(kind: .reply, word: "WORKING"))
    #expect(!CardRules.floats(kind: .reply, word: "SENT"))
    // Settings > Pop up replies off: nothing pops up.
    for k in [CardKind.question, .done, .reply] { #expect(!CardRules.floats(kind: k, word: "DONE", pops: false)) }
}

@Test func cardTextSizeDefaultsToSystemAndGrows() throws {
    #expect(CardTextSize.from(nil) == .system)
    #expect(CardTextSize.from("nonsense") == .system)
    #expect(CardTextSize.from("largest") == .largest)
    #expect(CardTextSize.system.scale(base: 13) == 1)
    #expect(CardTextSize.largest.scale(base: 13) > CardTextSize.larger.scale(base: 13))
    var s = Settings(); s.card_text = "larger"
    let url = FileManager.default.temporaryDirectory.appendingPathComponent("telic-card-\(UUID().uuidString).json")
    try s.save(url)
    #expect(Settings.load(url).card_text == "larger")
}
