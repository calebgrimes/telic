// swift-tools-version:5.9
import PackageDescription
import Foundation

// With only the Command Line Tools in use (no Xcode, or xcode-select points at them), swift test needs two flags to find Swift Testing.
let clt = "/Library/Developer/CommandLineTools"
let tools = ProcessInfo.processInfo.environment["DEVELOPER_DIR"]
    ?? (try? FileManager.default.destinationOfSymbolicLink(atPath: "/var/db/xcode_select_link"))
    ?? (FileManager.default.fileExists(atPath: "/Applications/Xcode.app") ? "" : clt)
let onlyCLT = tools.hasPrefix(clt) && FileManager.default.fileExists(atPath: clt + "/usr/lib/swift/host/plugins/testing")
let testSwift: [SwiftSetting] = onlyCLT ? [.unsafeFlags(["-plugin-path", clt + "/usr/lib/swift/host/plugins/testing"])] : []
let testLink: [LinkerSetting] = onlyCLT ? [.unsafeFlags(["-Xlinker", "-rpath", "-Xlinker", clt + "/Library/Developer/Frameworks"])] : []

let package = Package(
    name: "TelicDesktop",
    platforms: [.macOS(.v14)],
    targets: [
        .target(name: "TelicCore"),
        .executableTarget(name: "TelicDesktop", dependencies: ["TelicCore"]),
        .testTarget(name: "TelicCoreTests", dependencies: ["TelicCore"], swiftSettings: testSwift, linkerSettings: testLink),
    ]
)
