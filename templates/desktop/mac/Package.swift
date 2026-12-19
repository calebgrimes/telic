// swift-tools-version:5.9
import PackageDescription
import Foundation

// shortcut: with only the Command Line Tools (no Xcode), swift test needs two flags to find Swift Testing.
// The test for "no Xcode" is a plain file check; upgrade it if a Mac has both Xcode and a stale Command Line Tools path.
let clt = "/Library/Developer/CommandLineTools"
let onlyCLT = FileManager.default.fileExists(atPath: clt + "/usr/lib/swift/host/plugins/testing")
    && !FileManager.default.fileExists(atPath: "/Applications/Xcode.app")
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
