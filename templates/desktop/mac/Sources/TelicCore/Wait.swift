import Foundation

/// The wait before the batch goes (surface-contract.md, The wait). Pure: the app calls `tick` once a second.
/// - Each new note starts the full wait again (`restart`).
/// - While point mode, the comment box, the notes list, or a note in edit is open (`busy`), nothing counts.
///   When the person leaves that view, the full wait starts again.
public struct Wait {
    public enum State: Equatable { case idle, paused, counting(seconds: Int), fire }
    public let seconds: Int
    private var deadline: Date?
    public init(seconds: Int = 20) { self.seconds = seconds }

    public mutating func restart(now: Date) { deadline = now.addingTimeInterval(Double(seconds)) }

    public mutating func tick(now: Date, count: Int, busy: Bool) -> State {
        if count == 0 { deadline = nil; return .idle }
        if busy { deadline = nil; return .paused }
        if deadline == nil { restart(now: now) }
        let left = deadline!.timeIntervalSince(now)
        if left <= 0 { deadline = nil; return .fire }
        return .counting(seconds: Int(left.rounded(.up)))
    }
}
