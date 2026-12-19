import Foundation

/// A route: every key it names must match. A key it leaves out matches anything.
public struct Route: Codable, Equatable {
    public var surface: String
    public var bundle_id: String?   // exact
    public var app: String?         // exact app name
    public var title: String?       // a regular expression on the window title
    public var port: Int?           // a localhost port in the window's address or title
    public init(surface: String, bundle_id: String? = nil, app: String? = nil, title: String? = nil, port: Int? = nil) {
        self.surface = surface; self.bundle_id = bundle_id; self.app = app; self.title = title; self.port = port
    }
}

public struct Routes: Codable, Equatable {
    public var routes: [Route]
    public var `default`: String?
    public init(routes: [Route] = [], default d: String? = nil) { self.routes = routes; self.default = d }

    public static let fallbackSurface = "desktop"

    /// The surface id for a part: the first route that matches, else the default route, else "desktop".
    public func surface(bundle: String, app: String, title: String, url: String?) -> String {
        let port = Routes.port(in: [url, title])
        for r in routes {
            if let b = r.bundle_id, b != bundle { continue }
            if let a = r.app, a != app { continue }
            if let t = r.title, title.range(of: t, options: .regularExpression) == nil { continue }
            if let p = r.port, p != port { continue }
            return r.surface
        }
        return `default` ?? Routes.fallbackSurface
    }

    /// The first `localhost:PORT` (or 127.0.0.1, or [::1]) in the texts.
    public static func port(in texts: [String?]) -> Int? {
        for t in texts.compactMap({ $0 }) {
            if let m = t.range(of: #"(?:localhost|127\.0\.0\.1|\[::1\]):(\d{1,5})"#, options: .regularExpression) {
                let digits = t[m].split(separator: ":").last.flatMap { Int($0) }
                if let d = digits, d > 0, d < 65536 { return d }
            }
        }
        return nil
    }

    public static func load(_ url: URL) -> Routes {
        guard let data = try? Data(contentsOf: url), let r = try? JSONDecoder().decode(Routes.self, from: data) else { return Routes() }
        return r
    }
}
