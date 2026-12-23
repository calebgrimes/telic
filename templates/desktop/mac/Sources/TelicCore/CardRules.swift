import Foundation

public enum CardKind { case reply, question, done }

public enum CardRules {
    /// What decides a pop-up: only a question, or a finished change (a done card, or a reply on a note whose ledger row is DONE).
    /// A progress reply ("working") goes quietly to Requests > For you: no float, no Mac notification.
    /// Settings > Pop up replies off: nothing pops up, only the count changes.
    public static func floats(kind: CardKind, word: String, pops: Bool = true) -> Bool {
        guard pops else { return false }
        switch kind {
        case .question, .done: return true
        case .reply: return word == "DONE"
        }
    }
}

/// The card text size: the system size, or a few points more. Saved in settings.json as card_text.
public enum CardTextSize: String, CaseIterable {
    case system, larger, largest

    public static func from(_ s: String?) -> CardTextSize { s.flatMap(CardTextSize.init(rawValue:)) ?? .system }
    public var bump: Double { switch self { case .system: 0; case .larger: 3; case .largest: 6 } }
    public var label: String { switch self { case .system: "System"; case .larger: "Larger"; case .largest: "Largest" } }
    /// How much wider than the system size every length grows: the text, the card width, the picture.
    public func scale(base: Double) -> Double { (base + bump) / base }
}
