import Testing
import Foundation
@testable import TelicCore

/// The Point key works a Telic page through its button. A new id or label in a page would send the key back to the whole screen.
@Test(arguments: [("index.html", "pointBtn", "point"), ("site-review/review.html", "pointBtn", "point"),
                  ("embed/feedback-embed.html", "aflPoint", "point"), ("embed/feedback-embed.html", "aflFab", "opener")])
func pagesKeepTheButtonsThatThePointKeyFinds(page: String, id: String, which: String) throws {
    let templates = URL(fileURLWithPath: #filePath).appendingPathComponent("../../../../..").standardized
    let html = try String(contentsOf: templates.appendingPathComponent(page), encoding: .utf8)
    let b = which == "point" ? PageButtons.point : PageButtons.opener
    #expect(b.ids.contains(id))
    let tag = html.components(separatedBy: "<button").first { $0.contains("id=\"\(id)\"") }?.components(separatedBy: ">").first ?? ""
    #expect(tag.contains("aria-label=\"\(b.label)"))
}
