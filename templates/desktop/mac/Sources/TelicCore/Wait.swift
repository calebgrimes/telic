import Foundation

/// The wait before the batch goes (surface-contract.md, The wait). Pure: the app calls `tick` once a second.
/// - Each new note starts the full wait again (`restart`).
/// - While point mode, the comment box, the Requests panel, or a note in edit is open (`busy`), nothing counts.
///   When the person leaves that view, the full wait starts again.
/// - `seconds` nil: the notes go only when the person presses Send.
public struct Wait {
    public enum State: Equatable { case idle, paused, manual, counting(seconds: Int), fire }
    public private(set) var seconds: Int?
    private var deadline: Date?
    public init(seconds: Int? = 20) { self.seconds = seconds }

    public mutating func restart(now: Date) { deadline = seconds.map { now.addingTimeInterval(Double($0)) } }

    /// A new Send after choice counts at once: the full new wait starts.
    public mutating func change(to s: Int?, now: Date) { if s != seconds { seconds = s; restart(now: now) } }

    public mutating func tick(now: Date, count: Int, busy: Bool) -> State {
        if count == 0 { deadline = nil; return .idle }
        if busy { deadline = nil; return .paused }
        if seconds == nil { return .manual }
        if deadline == nil { restart(now: now) }
        let left = deadline!.timeIntervalSince(now)
        if left <= 0 { deadline = nil; return .fire }
        return .counting(seconds: Int(left.rounded(.up)))
    }
}
