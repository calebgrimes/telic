import Foundation
import Testing
@testable import TelicCore

@Test func onlyOneCopyHoldsTheLock() throws {
    let f = FileManager.default.temporaryDirectory.appendingPathComponent("telic-lock-\(UUID().uuidString)")
    defer { try? FileManager.default.removeItem(at: f) }
    guard case .held(let fd) = OneCopy.claim(f) else { Issue.record("the first copy did not get the lock"); return }
    #expect(OneCopy.claim(f) == .taken)
    #expect(fcntl(fd, F_GETFD) & FD_CLOEXEC != 0)   // a worker must not inherit it
    close(fd)                                       // the first copy ends
    guard case .held(let next) = OneCopy.claim(f) else { Issue.record("the lock stayed after the first copy ended"); return }
    close(next)
}
