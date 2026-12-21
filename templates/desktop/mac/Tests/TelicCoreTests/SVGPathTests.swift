import Testing
import Foundation
@testable import TelicCore

@Test func svgPathReadsTheIconCommands() {
    #expect(SVGPath.parse("M3 4 L5 6 Q1 2 3 4 Z") == [.move(3, 4), .line(5, 6), .quad(1, 2, 3, 4), .close])
}

@Test func svgPathReadsJoinedLettersCommasAndMinus() {
    #expect(SVGPath.parse("M13.60 14.40 L22.00,14.40 L-1.5-2Z") == [.move(13.6, 14.4), .line(22, 14.4), .line(-1.5, -2), .close])
}

@Test func svgPathRepeatsNumbersAfterOneLetter() {
    // M with two points: a move, then a line, as in SVG
    #expect(SVGPath.parse("M1 1 2 2 L3 3 4 4") == [.move(1, 1), .line(2, 2), .line(3, 3), .line(4, 4)])
}

@Test func everyIconPathParsesToSomething() throws {
    // The shared icon data: each stroke or fill path gives at least a move and a line.
    let url = URL(fileURLWithPath: #filePath).deletingLastPathComponent().appendingPathComponent("../../../icons.json").standardized
    let o = try JSONSerialization.jsonObject(with: Data(contentsOf: url)) as! [String: Any]
    let icons = o["icons"] as! [String: [String]]
    #expect(icons.count >= 17)
    for (name, parts) in icons {
        for p in parts where p.hasPrefix(".stroke(\"") || p.hasPrefix(".fill(\"") {
            let d = p.split(separator: "\"")[1]
            #expect(SVGPath.parse(String(d)).count >= 2, "icon \(name)")
        }
    }
}
