import Foundation

/// The small part of SVG path data that the Telic icons use: absolute M, L, Q and Z. The Windows overlay reads the same data.
public enum SVGPath {
    public enum Cmd: Equatable { case move(Double, Double), line(Double, Double), quad(Double, Double, Double, Double), close }

    /// Reads "M3 4 L5 6Q1 2 3 4 Z". A command letter may repeat its numbers (M x y x y means a move, then a line), as in SVG.
    /// shortcut: no relative (lower-case) commands, arcs or curves other than Q; add them when an icon needs one.
    public static func parse(_ d: String) -> [Cmd] {
        var out: [Cmd] = [], nums: [Double] = [], cmd: Character? = nil
        func flush() {
            guard let c = cmd else { return }
            switch c {
            case "M", "L":
                var i = 0
                while i + 1 < nums.count { out.append(c == "M" && i == 0 ? .move(nums[i], nums[i + 1]) : .line(nums[i], nums[i + 1])); i += 2 }
            case "Q":
                var i = 0
                while i + 3 < nums.count { out.append(.quad(nums[i], nums[i + 1], nums[i + 2], nums[i + 3])); i += 4 }
            case "Z": out.append(.close)
            default: break
            }
            nums = []
        }
        var num = ""
        func endNum() { if let v = Double(num) { nums.append(v) }; num = "" }
        for ch in d {
            if "MLQZ".contains(ch) { endNum(); flush(); cmd = ch }
            else if ch == "-" { endNum(); num = "-" }
            else if ch.isNumber || ch == "." { num.append(ch) }
            else { endNum() }   // space or comma
        }
        endNum(); flush()
        return out
    }
}
