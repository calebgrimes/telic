import Foundation

/// One running Telic for each person: the copy that holds this file lock owns the menu bar icon.
/// The system drops the lock when the process ends, also after a crash, so a stale file never blocks a start.
public enum OneCopy {
    /// Always the default folder: TELIC_DESKTOP_DIR moves the notes of a test copy, not the lock.
    public static var file: URL {
        FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".config/telic/desktop/.running.lock")
    }

    public enum Claim: Equatable { case held(Int32), taken, noLock }

    /// Waits up to `wait` seconds, so an update can start the new build while the old one closes.
    public static func claim(_ url: URL = file, wait: Double = 0) -> Claim {
        try? FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        // O_CLOEXEC: a worker that Telic starts must not keep the lock after Telic quits.
        let fd = open(url.path, O_CREAT | O_RDWR | O_CLOEXEC, 0o600)
        guard fd >= 0 else { return .noLock }
        let end = Date().addingTimeInterval(wait)
        while flock(fd, LOCK_EX | LOCK_NB) != 0 {
            guard errno == EWOULDBLOCK || errno == EINTR else { close(fd); return .noLock }
            if Date() >= end { close(fd); return .taken }
            usleep(100_000)
        }
        return .held(fd)
    }
}
