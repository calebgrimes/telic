import Foundation

public struct Viewport: Codable, Equatable { public var w, h: Double
    public init(w: Double, h: Double) { self.w = w; self.h = h } }

/// The box of a part, in the space of the display it was measured on (protocol rule R4).
public struct Box: Codable, Equatable {
    public var x, y, w, h: Double
    public var unit: String
    public var viewport: Viewport
    public init(x: Double, y: Double, w: Double, h: Double, unit: String = "surface-px", viewport: Viewport) {
        self.x = x; self.y = y; self.w = w; self.h = h; self.unit = unit; self.viewport = viewport
    }
}

public struct Origin: Codable, Equatable { public var x, y: Double
    public init(x: Double, y: Double) { self.x = x; self.y = y } }
public struct DisplayRef: Codable, Equatable {
    public var index: Int; public var origin: Origin; public var scale: Double
    public init(index: Int, origin: Origin, scale: Double) { self.index = index; self.origin = origin; self.scale = scale }
}

/// `part.state` (free in the schema). Everything a worker or the overlay may need to find the part again.
public struct PartState: Codable, Equatable {
    public var app: String
    public var bundle_id: String
    public var window: String
    public var role: String
    public var subrole: String?
    public var description: String?
    public var display: DisplayRef
    public var picture: String?   // relative to the surface's store folder, e.g. "shots/<note id>-0.png"; absent when there is none
    public var url: String?       // the page address of a browser window, when the window gives it
    public init(app: String, bundle_id: String, window: String, role: String, subrole: String? = nil, description: String? = nil,
                display: DisplayRef, picture: String? = nil, url: String? = nil) {
        self.app = app; self.bundle_id = bundle_id; self.window = window; self.role = role; self.subrole = subrole
        self.description = description; self.display = display; self.picture = picture; self.url = url
    }
}

public struct Part: Codable, Equatable {
    public var id: String
    public var name: String
    public var kind: String
    public var surface: String
    public var location: String
    public var box: Box
    public var selector: String
    public var state: PartState?
    public var text: String?
    public init(id: String, name: String, kind: String, surface: String, location: String, box: Box, selector: String, state: PartState?, text: String? = nil) {
        self.id = id; self.name = name; self.kind = kind; self.surface = surface; self.location = location
        self.box = box; self.selector = selector; self.state = state; self.text = text
    }
}

public struct Note: Codable, Equatable {
    public var id: String
    public var text: String
    public var parts: [Part]
    public var created: String
    public var size: String?
    public var status: String
    public init(id: String = UUID().uuidString.lowercased(), text: String, parts: [Part], created: String = Clock.iso(Date()), size: String? = nil, status: String = "waiting") {
        self.id = id; self.text = text; self.parts = parts; self.created = created; self.size = size; self.status = status
    }
}

public enum Clock {
    public static func iso(_ d: Date) -> String {
        let f = ISO8601DateFormatter(); f.formatOptions = [.withInternetDateTime]; return f.string(from: d)
    }
    /// Reads the form above, and the one with parts of a second that a page writes.
    public static func date(_ s: String?) -> Date? {
        guard let s else { return nil }
        let f = ISO8601DateFormatter(); f.formatOptions = [.withInternetDateTime]
        if let d = f.date(from: s) { return d }
        f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]; return f.date(from: s)
    }
    /// The age on a row: "now", "6 min", "2 h", then the day.
    public static func ago(_ s: String?, now: Date) -> String {
        guard let d = date(s) else { return "" }
        let n = now.timeIntervalSince(d)
        return n < 60 ? "now" : n < 3600 ? "\(Int(n / 60)) min" : n < 86_400 ? "\(Int(n / 3600)) h" : d.formatted(.dateTime.month(.abbreviated).day())
    }
    /// The time in a conversation: "4:49 PM", with the day when it is not from the last 20 hours.
    public static func time(_ s: String?, now: Date) -> String {
        guard let d = date(s) else { return "" }
        let t = d.formatted(date: .omitted, time: .shortened)
        return now.timeIntervalSince(d) < 72_000 ? t : t + ", " + d.formatted(.dateTime.month(.abbreviated).day())
    }
}

/// The hard limits of the protocol (note.schema.json and rule R8).
public enum Limits {
    public static let noteBytes = 65_536
    public static let textChars = 4_000
    public static let maxParts = 30
    public static let nameChars = 80
    public static let excerptChars = 200
    public static let threadChars = 1_000

    public static func encoder() -> JSONEncoder {
        let e = JSONEncoder(); e.outputFormatting = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]; return e
    }

    /// Plain-language reasons a note cannot be saved. Empty means it can.
    public static func problems(_ n: Note) -> [String] {
        var out: [String] = []
        let ok = UUID(uuidString: n.id) != nil
        if !ok { out.append("The note id is not a UUID.") }
        if n.text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { out.append("The note has no words.") }
        if n.text.count > textChars { out.append("The note is longer than \(textChars) characters.") }
        if n.parts.isEmpty { out.append("The note points at no part.") }
        if n.parts.count > maxParts { out.append("The note has more than \(maxParts) parts. Pick fewer.") }
        if let data = try? encoder().encode(n), data.count > noteBytes { out.append("The note is \(data.count) bytes. The limit is \(noteBytes).") }
        return out
    }

    public static func trim(_ s: String, _ n: Int) -> String {
        let one = s.split(whereSeparator: { $0.isNewline || $0 == "\t" }).joined(separator: " ").trimmingCharacters(in: .whitespaces)
        return one.count <= n ? one : String(one.prefix(n - 1)) + "…"
    }
}
