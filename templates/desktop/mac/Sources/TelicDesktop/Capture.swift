import AppKit
import ScreenCaptureKit
import TelicCore

/// A cropped picture of a part, with ScreenCaptureKit. Needs the Screen Recording permission.
/// This app's own windows (the overlay, the comment box) are left out of the picture.
enum Shot {
    static func allowed() -> Bool { CGPreflightScreenCaptureAccess() }   // never CGRequest...: the app asks nothing by itself

    /// PNG bytes of `cg` (CG space, points) on the display `displayID`, or nil with a plain reason.
    static func crop(_ cg: Rect, displayID: CGDirectDisplayID, displayFrame: Rect, scale: Double) async -> (png: Data?, why: String) {
        guard allowed() else { return (nil, "Screen Recording is off.") }
        do {
            let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
            guard let d = content.displays.first(where: { $0.displayID == displayID }) else { return (nil, "The display was not found.") }
            let own = content.windows.filter { $0.owningApplication?.processID == getpid() }
            let filter = SCContentFilter(display: d, excludingWindows: own)
            let cfg = SCStreamConfiguration()
            let local = CGRect(x: cg.x - displayFrame.x, y: cg.y - displayFrame.y, width: cg.w, height: cg.h)
                .intersection(CGRect(x: 0, y: 0, width: displayFrame.w, height: displayFrame.h))
            guard !local.isNull, local.width >= 1, local.height >= 1 else { return (nil, "The part is off the display.") }
            let f = min(scale, 1600 / max(local.width, local.height))     // 1600 pixels on the long side at most
            cfg.sourceRect = local
            cfg.width = max(1, Int(local.width * f)); cfg.height = max(1, Int(local.height * f))
            cfg.showsCursor = false
            let img = try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: cfg)
            let rep = NSBitmapImageRep(cgImage: img)
            return (rep.representation(using: .png, properties: [:]), "")
        } catch {
            return (nil, "The picture failed: \(error.localizedDescription)")
        }
    }
}
