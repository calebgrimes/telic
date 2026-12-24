import Foundation

/// The Point key: the same rule as the web pages (PK.norm) and scripts/embed_feedback.py.
/// Ctrl, Alt (Option) or Cmd (Meta) with a letter or digit, or F1 to F12. A plain letter, Shift with a letter alone, or a doubled modifier is refused.
public struct PointKey: Equatable {
    public var ctrl = false, alt = false, shift = false, cmd = false
    public var key: String          // "P", "7", "F5"
    public static let `default` = PointKey(alt: true, key: "C")

    public init(ctrl: Bool = false, alt: Bool = false, shift: Bool = false, cmd: Bool = false, key: String) {
        self.ctrl = ctrl; self.alt = alt; self.shift = shift; self.cmd = cmd; self.key = key
    }

    /// The written form, for example "Alt+P".
    public var text: String { [ctrl ? "Ctrl" : nil, alt ? "Alt" : nil, shift ? "Shift" : nil, cmd ? "Meta" : nil, key].compactMap { $0 }.joined(separator: "+") }

    /// Empty gives the default. Anything else that is not valid gives nil.
    public static func parse(_ raw: String?) -> PointKey? {
        let s = (raw ?? "").trimmingCharacters(in: .whitespaces)
        if s.isEmpty || s.hasPrefix("${") { return .default }
        var parts = s.split(separator: "+", omittingEmptySubsequences: false).map { $0.trimmingCharacters(in: .whitespaces) }
        let key = parts.removeLast().uppercased()
        var k = PointKey(key: key)
        var got = Set<String>()
        for m in parts {
            let n: String
            switch m.lowercased() {
            case "ctrl", "control": n = "Ctrl"
            case "alt", "option", "opt": n = "Alt"
            case "meta", "cmd", "command": n = "Meta"
            case "shift": n = "Shift"
            default: return nil
            }
            if !got.insert(n).inserted { return nil }
            switch n { case "Ctrl": k.ctrl = true; case "Alt": k.alt = true; case "Shift": k.shift = true; default: k.cmd = true }
        }
        let isF = key.range(of: #"^F([1-9]|1[0-2])$"#, options: .regularExpression) != nil
        let isChar = key.range(of: #"^[A-Z0-9]$"#, options: .regularExpression) != nil
        if isF || (isChar && (k.ctrl || k.alt || k.cmd)) { return k }   // Shift alone never makes a letter valid
        return nil
    }

    /// Carbon modifier mask: cmdKey 256, shiftKey 512, optionKey 2048, controlKey 4096.
    public var carbonModifiers: UInt32 { (cmd ? 256 : 0) | (shift ? 512 : 0) | (alt ? 2048 : 0) | (ctrl ? 4096 : 0) }

    /// The virtual key code (ANSI layout). The code names the physical key, so Option+C works though Option+C types ç (not c).
    public var keyCode: UInt32? { PointKey.codes[key] }

    /// The key a person pressed (a virtual key code and its modifiers), or nil if it is not a valid Point key.
    public static func pressed(keyCode: UInt16, ctrl: Bool, alt: Bool, shift: Bool, cmd: Bool) -> PointKey? {
        guard let name = codes.first(where: { $0.value == UInt32(keyCode) })?.key else { return nil }
        let t = [ctrl ? "Ctrl" : nil, alt ? "Alt" : nil, shift ? "Shift" : nil, cmd ? "Meta" : nil, name].compactMap { $0 }.joined(separator: "+")
        return parse(t)
    }

    /// The Mac way to write it: "⌃⌥K".
    public var symbols: String { (ctrl ? "⌃" : "") + (alt ? "⌥" : "") + (shift ? "⇧" : "") + (cmd ? "⌘" : "") + key }

    static let codes: [String: UInt32] = [
        "A": 0, "S": 1, "D": 2, "F": 3, "H": 4, "G": 5, "Z": 6, "X": 7, "C": 8, "V": 9, "B": 11, "Q": 12, "W": 13, "E": 14, "R": 15,
        "Y": 16, "T": 17, "1": 18, "2": 19, "3": 20, "4": 21, "6": 22, "5": 23, "9": 25, "7": 26, "8": 28, "0": 29, "O": 31, "U": 32,
        "I": 34, "P": 35, "L": 37, "J": 38, "K": 40, "N": 45, "M": 46,
        "F1": 122, "F2": 120, "F3": 99, "F4": 118, "F5": 96, "F6": 97, "F7": 98, "F8": 100, "F9": 101, "F10": 109, "F11": 103, "F12": 111,
    ]
}

/// The Point key the Telic pages share: "kit.pointKey" in ~/.telic/settings.json. The pages keep each value as JSON text,
/// so the key is a JSON string inside the string ("\"Ctrl+Alt+K\""). Empty (Default in a page's Settings) or a missing file gives nil.
public enum SharedSettings {
    /// The shared file. TELIC_SHARED_SETTINGS replaces the path (tests), as on Windows.
    public static var url: URL {
        if let e = ProcessInfo.processInfo.environment["TELIC_SHARED_SETTINGS"], !e.isEmpty { return URL(fileURLWithPath: (e as NSString).expandingTildeInPath) }
        return FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".telic/settings.json")
    }
    /// One value as a page stores it: plain text.
    static func value(_ key: String, _ url: URL) -> String? {
        guard let d = try? Data(contentsOf: url), let o = try? JSONSerialization.jsonObject(with: d) as? [String: Any] else { return nil }
        return o[key] as? String
    }
    /// Writes one value. Other Settings in the file are kept.
    static func set(_ key: String, _ value: String, _ url: URL) throws {
        var o: [String: Any] = [:]
        if let d = try? Data(contentsOf: url), let x = try? JSONSerialization.jsonObject(with: d) as? [String: Any] { o = x }
        o[key] = value
        try writeAtomic(try JSONSerialization.data(withJSONObject: o, options: [.prettyPrinted, .sortedKeys]), to: url)
    }

    /// Send after: "" is Normal (this app's own wait), "0" is only a press on Send, the others are seconds. An unknown value is Normal.
    public static let sendAfterChoices = ["", "5", "15", "30", "60", "0"]
    public static func sendAfter(_ url: URL = SharedSettings.url) -> String {
        let v = value("kit.sendAfter", url) ?? ""
        return sendAfterChoices.contains(v) ? v : ""
    }
    public static func setSendAfter(_ v: String, _ url: URL = SharedSettings.url) throws { try set("kit.sendAfter", v, url) }
    /// The wait in seconds; nil means that only a press on Send sends.
    public static func waitSeconds(_ choice: String, own: Int) -> Int? { choice.isEmpty ? own : choice == "0" ? nil : Int(choice) }

    /// Pop up replies: on, unless a Telic page or this app turned it off ("0").
    public static func popReplies(_ url: URL = SharedSettings.url) -> Bool { value("kit.popReplies", url) != "0" }
    public static func setPopReplies(_ on: Bool, _ url: URL = SharedSettings.url) throws { try set("kit.popReplies", on ? "1" : "0", url) }

    public static func pointKey(_ url: URL = SharedSettings.url) -> String? {
        guard let raw = value("kit.pointKey", url), let v = try? JSONSerialization.jsonObject(with: Data(raw.utf8), options: .fragmentsAllowed) as? String,
              !v.trimmingCharacters(in: .whitespaces).isEmpty else { return nil }
        return v
    }
    /// Writes the shared Point key the way a page does (JSON text inside the string). nil means Default: every page and
    /// the overlay go back to their own key. Other Settings in the file are kept.
    public static func setPointKey(_ text: String?, _ url: URL = SharedSettings.url) throws {
        let inner = try JSONSerialization.data(withJSONObject: text ?? "", options: .fragmentsAllowed)
        try set("kit.pointKey", String(decoding: inner, as: UTF8.self), url)
    }
    /// The overlay's key: the shared key first, so a page and the overlay always use one key. Then the overlay's own point_key, then the default.
    public static func choose(shared: String?, own: String?) -> String? { shared ?? own }
}

/// settings.json: what the person can set. A missing file or a missing key gives the default.
public struct Settings: Codable, Equatable {
    public var point_key: String?
    public var debounce_seconds: Int?
    public var picture: Bool?          // false: never take a picture of a part
    public var text_excerpt: Bool?     // false: never copy a short piece of the part's text into the note
    public var dictation_engine: String?   // "superwhisper" or "wisprflow": the app that hears the person; nil: no mic button
    public var dictation_key: String?      // the key that app listens for (same written form as point_key), pressed by the mic button
    public var card_text: String?      // "system" (default), "larger" or "largest": the text size on the cards
    public var kit_dir: String?        // the Telic kit folder (the one with mcp/server.py); default: found from the app's own place
    public var appearance: String?     // "light" or "dark"; nil: follow the Mac (System)
    public var app_default: String?    // AppAccess for apps with no rule; nil: "full"
    public var app_rules: [AppRule]?   // one rule per app, by bundle id
    public var agent: String?          // the AI that does the work; nil: Claude
    public var agent_folder: String?   // the one project that this AI gets a copy of (mcp/other_ai.py reads both)
    public init() {}
    /// What Telic may take from this app. The global picture and text switches still apply on top.
    public func access(_ bundle: String?) -> AppAccess {
        if let b = bundle, let r = app_rules?.first(where: { $0.bundle_id == b }) { return AppAccess(r.level) }
        return app_default.map(AppAccess.init) ?? .full
    }
    /// Set one app's level. nil removes its rule, so the app follows the default again.
    public mutating func setAccess(_ level: AppAccess?, bundle: String, name: String) {
        var rules = (app_rules ?? []).filter { $0.bundle_id != bundle }
        if let l = level { rules.append(AppRule(bundle_id: bundle, name: name, level: l.rawValue)) }
        rules.sort { $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending }
        app_rules = rules.isEmpty ? nil : rules
    }
    public func save(_ url: URL) throws {
        let e = JSONEncoder(); e.outputFormatting = [.prettyPrinted, .sortedKeys]
        try writeAtomic(try e.encode(self), to: url)
    }
    public var wait: Int { min(max(debounce_seconds ?? 20, 1), 600) }
    public static func load(_ url: URL) -> Settings {
        guard let d = try? Data(contentsOf: url), let s = try? JSONDecoder().decode(Settings.self, from: d) else { return Settings() }
        return s
    }
}

/// Per-app access, lowest to highest. Each level adds to the one before it.
public enum AppAccess: String, CaseIterable, Comparable {
    case off    // Telic cannot point at this app
    case name   // the part's name and the note only
    case text   // adds a short piece of the part's text
    case full   // adds a picture of the part
    /// A level from settings.json. An unknown word is read as off: a typo never gives more access.
    public init(_ word: String) { self = AppAccess(rawValue: word) ?? .off }
    public static func < (a: AppAccess, b: AppAccess) -> Bool { allCases.firstIndex(of: a)! < allCases.firstIndex(of: b)! }
    public var label: String { ["Off", "Name only", "Name and text", "Full"][Self.allCases.firstIndex(of: self)!] }
    public var symbol: String { ["⊘", "◔", "◑", "●"][Self.allCases.firstIndex(of: self)!] }
    public var tip: String {
        switch self {
        case .off: "Telic cannot point at this app"
        case .name: "The part's name and your note only: no text from the app, no picture"
        case .text: "The part's name, your note and a short piece of its text: no picture"
        case .full: "The part's name, your note, a short piece of its text and a picture"
        }
    }
}

public struct AppRule: Codable, Equatable {
    public var bundle_id: String
    public var name: String
    public var level: String           // an AppAccess raw value, kept as text so one bad word cannot break the whole file
    public init(bundle_id: String, name: String, level: String) { self.bundle_id = bundle_id; self.name = name; self.level = level }
}
