import Foundation
import CryptoKit

/// One step of the path from a window down to a part.
public struct AXStep: Equatable {
    public var role: String
    public var index: Int        // position among the siblings that have the same role
    public var title: String?
    public init(role: String, index: Int, title: String? = nil) { self.role = role; self.index = index; self.title = title }
}

public enum AXPath {
    /// `AXWindow[0]"Untitled"/AXScrollArea[0]/AXButton[2]"Save"`. A double quote or slash in a title becomes a plain one.
    public static func format(_ steps: [AXStep]) -> String {
        steps.map { s in
            var t = "\(s.role)[\(s.index)]"
            if let title = s.title, !title.isEmpty { t += "\"" + clean(title) + "\"" }
            return t
        }.joined(separator: "/")
    }

    static func clean(_ title: String) -> String {
        Limits.trim(title.replacingOccurrences(of: "\"", with: "'").replacingOccurrences(of: "/", with: "∕"), 40)
    }

    public static func parse(_ s: String) -> [AXStep]? {
        var out: [AXStep] = []
        for piece in s.split(separator: "/", omittingEmptySubsequences: false) {
            let t = String(piece)
            guard let open = t.firstIndex(of: "["), let close = t.firstIndex(of: "]"), open < close,
                  let idx = Int(t[t.index(after: open)..<close]) else { return nil }
            let role = String(t[..<open])
            if role.isEmpty { return nil }
            var title: String?
            let rest = t[t.index(after: close)...]
            if !rest.isEmpty {
                guard rest.hasPrefix("\""), rest.hasSuffix("\""), rest.count >= 2 else { return nil }
                title = String(rest.dropFirst().dropLast())
            }
            out.append(AXStep(role: role, index: idx, title: title))
        }
        return out.isEmpty ? nil : out
    }

    /// The roles and indexes only (no titles): what stays the same when a label changes.
    public static func chain(_ steps: [AXStep]) -> String { steps.map { "\($0.role)[\($0.index)]" }.joined(separator: "/") }

    /// `ax:<bundle id>:<12 hex>`: stable for the same part on the next visit, 200 characters at most.
    public static func partID(bundle: String, steps: [AXStep]) -> String {
        let digest = Insecure.SHA1.hash(data: Data("\(bundle)|\(chain(steps))".utf8))
        return "ax:\(String(bundle.prefix(120))):" + digest.map { String(format: "%02x", $0) }.joined().prefix(12)
    }

    public static func selector(bundle: String, steps: [AXStep]) -> String { "ax:\(bundle)|\(format(steps))" }

    /// Split `ax:<bundle>|<path>` again. Nil when the text is not in that form.
    public static func parseSelector(_ s: String) -> (bundle: String, steps: [AXStep])? {
        guard s.hasPrefix("ax:"), let bar = s.firstIndex(of: "|") else { return nil }
        let bundle = String(s[s.index(s.startIndex, offsetBy: 3)..<bar])
        guard let steps = parse(String(s[s.index(after: bar)...])) else { return nil }
        return (bundle, steps)
    }

    /// Find the child a step names, among a parent's children (their roles and titles, in order).
    /// 1. The index-th child with the role, if its title is the same (or the step has no title).
    /// 2. Else the first child with the role and the same title.
    /// 3. Else the index-th child with the role: the label changed, the place did not.
    public static func pick(_ children: [(role: String, title: String?)], for step: AXStep) -> Int? {
        let ofRole = children.enumerated().filter { $0.element.role == step.role }
        let want = step.title.map { clean($0) }
        func titleOK(_ t: String?) -> Bool { want == nil || (t.map { clean($0) } == want) }
        if step.index < ofRole.count, titleOK(ofRole[step.index].element.title) { return ofRole[step.index].offset }
        if want != nil, let hit = ofRole.first(where: { titleOK($0.element.title) }) { return hit.offset }
        return step.index < ofRole.count ? ofRole[step.index].offset : nil
    }
}
