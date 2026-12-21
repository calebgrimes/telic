import Foundation
import Testing
@testable import TelicCore

@Suite struct AppAccessTests {
    @Test func defaultIsFull() {
        #expect(Settings().access("com.apple.Notes") == .full)
        #expect(Settings().access(nil) == .full)
    }
    @Test func ruleBeatsDefault() {
        var s = Settings(); s.app_default = "name"
        s.setAccess(.off, bundle: "com.apple.mail", name: "Mail")
        #expect(s.access("com.apple.mail") == .off)
        #expect(s.access("com.apple.Notes") == .name)
    }
    @Test func removeRuleFallsBack() {
        var s = Settings()
        s.setAccess(.text, bundle: "a.b", name: "B"); #expect(s.access("a.b") == .text)
        s.setAccess(nil, bundle: "a.b", name: "B"); #expect(s.access("a.b") == .full); #expect(s.app_rules == nil)
    }
    @Test func oneRulePerApp() {
        var s = Settings()
        s.setAccess(.text, bundle: "a.b", name: "B"); s.setAccess(.name, bundle: "a.b", name: "B")
        #expect(s.app_rules?.count == 1); #expect(s.access("a.b") == .name)
    }
    @Test func unknownWordIsOff() {
        var s = Settings(); s.app_rules = [AppRule(bundle_id: "x", name: "X", level: "ful")]
        #expect(s.access("x") == .off)
    }
    @Test func levelsOrder() { #expect(AppAccess.off < .name && .name < .text && .text < .full) }
    @Test func roundTrip() throws {
        var s = Settings(); s.app_default = "text"; s.setAccess(.off, bundle: "com.apple.mail", name: "Mail")
        let url = FileManager.default.temporaryDirectory.appendingPathComponent("telic-access-\(UUID().uuidString).json")
        try s.save(url); defer { try? FileManager.default.removeItem(at: url) }
        let t = Settings.load(url)
        #expect(t == s); #expect(t.access("com.apple.mail") == .off); #expect(t.access("other") == .text)
    }
    @Test func oldFileStillLoads() throws {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent("telic-old-\(UUID().uuidString).json")
        try Data(#"{"debounce_seconds": 30, "picture": false}"#.utf8).write(to: url); defer { try? FileManager.default.removeItem(at: url) }
        let t = Settings.load(url)
        #expect(t.wait == 30); #expect(t.access("any") == .full)
    }
}
