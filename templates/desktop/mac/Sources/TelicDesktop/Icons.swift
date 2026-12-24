import SwiftUI
import TelicCore

/// Telic's own icons: family 4 "House line + Telic" from the Design canvas (2026-12-21). Known shapes in one round stroke;
/// the logo's triangle only where the meaning is Telic's own (Point, the notes bullets, the settings nut). Drawn on a 24-point grid.
/// The same path data is in templates/desktop/icons.json, for the Windows overlay.
enum Ico: String, CaseIterable {
    case waiting, working, asks, done, noPicture, pick, send, cancel, delete, edit, reply, mic, settings, notes, back, next, pause, archive, failed, undo, link, copy, flask, note, picture, folder
    enum Part { case stroke(String, CGFloat), fill(String), dot(CGFloat, CGFloat, CGFloat), ring(CGFloat, CGFloat, CGFloat, CGFloat) }
    var parts: [Part] {
        switch self {
        case .waiting: [.ring(12, 12, 9, 2.05), .stroke("M12 7 L12 12 L15.5 14", 2.05)]
        case .working: [.stroke("M18.51 6.54 L19.51 8.02 L20.18 9.68 L20.48 11.44 L20.41 13.23 L19.97 14.97 L19.17 16.57 L18.05 17.97 L16.67 19.10 L15.08 19.92 L13.35 20.39 L11.57 20.49 L9.80 20.21 L8.13 19.57 L6.63 18.59 L5.37 17.32 L4.40 15.81 L3.77 14.14 L3.51 12.37 L3.62 10.58 L4.10 8.86 L4.93 7.28 L6.08 5.90 L7.49 4.80 L9.09 4.01", 2.05), .stroke("M17.2 2.9 L18.6 6.4 L15 7.4", 2.05)]
        case .asks: [.stroke("M5 3.5 L19 3.5 Q21 3.5 21 5.5 L21 15 Q21 17 19 17 L12 17 L8 20.8 L8 17 L5 17 Q3 17 3 15 L3 5.5 Q3 3.5 5 3.5 Z", 2.05), .stroke("M9.3 8.4 Q9.5 5.9 12 5.9 Q14.7 5.9 14.7 8.3 Q14.7 10 12.6 10.8 Q12 11.1 12 12.2", 2.3), .dot(12, 14.5, 1.35)]
        case .done: [.stroke("M4.5 12.5 L9.8 17.5 L19.5 6.5", 2.3)]
        case .noPicture: [.stroke("M5 5 L19 5 Q21 5 21 7 L21 17 Q21 19 19 19 L5 19 Q3 19 3 17 L3 7 Q3 5 5 5 Z M3.5 3.5 L20.5 20.5", 2.05)]
        case .pick: [.stroke("M3.5 2.5 L16 11.4 L10.6 12.2 L7.4 17.8 Z", 2.05), .stroke("M13.60 14.40 L22.00 14.40 L17.80 21.60Z", 2.05)]
        case .send: [.stroke("M3 11 L21 3 L14 21 L11 13 Z M11 13 L21 3", 2.05)]
        case .cancel: [.stroke("M6 6 L18 18 M18 6 L6 18", 2.05)]
        case .delete: [.stroke("M3.5 6 L20.5 6 M9 6 L9 4 Q9 3 10 3 L14 3 Q15 3 15 4 L15 6 M5.5 6 L6.5 19 Q6.6 21 8.5 21 L15.5 21 Q17.4 21 17.5 19 L18.5 6 M10 10.5 L10 16.5 M14 10.5 L14 16.5", 1.8)]
        case .edit: [.stroke("M4 20 L4.8 15.8 L15.8 4.8 Q17 3.6 18.2 4.8 L19.2 5.8 Q20.4 7 19.2 8.2 L8.2 19.2 Z M13.8 6.8 L17.2 10.2", 1.8)]
        case .reply: [.stroke("M10 6 L4 12 L10 18 M4 12 L14 12 Q20 12 20 18 L20 19", 1.8)]
        case .mic: [.stroke("M9 7 Q9 3.2 12 3.2 Q15 3.2 15 7 L15 11 Q15 14.8 12 14.8 Q9 14.8 9 11 Z", 1.8), .stroke("M5.8 11 Q5.8 17.6 12 17.6 Q18.2 17.6 18.2 11 M12 17.6 L12 21 M9 21 L15 21", 1.8)]
        case .settings: [.stroke("M12.00 2.50 L20.23 7.25 L20.23 16.75 L12.00 21.50 L3.77 16.75 L3.77 7.25Z", 2.05), .ring(12, 12, 3, 2.05)]
        case .notes: [.fill("M3.00 3.90 L7.30 6.00 L3.00 8.10Z M3.00 9.90 L7.30 12.00 L3.00 14.10Z M3.00 15.90 L7.30 18.00 L3.00 20.10Z"), .stroke("M10 6 L21 6 M10 12 L21 12 M10 18 L17 18", 2.05)]
        case .back: [.stroke("M15 5 L8 12 L15 19", 2.05)]
        case .next: [.stroke("M9 5 L16 12 L9 19", 2.05)]
        case .pause: [.stroke("M9 5 L9 19 M15 5 L15 19", 2.05)]
        case .archive: [.stroke("M3.5 4 L20.5 4 L20.5 8.5 L3.5 8.5 Z", 2.05), .stroke("M5 8.5 L5 18 Q5 20 7 20 L17 20 Q19 20 19 18 L19 8.5 M9.5 12.5 L14.5 12.5", 2.05)]
        case .failed: [.stroke("M12 3 L21.5 20 L2.5 20 Z M12 9.5 L12 14 M12 17 L12 17.2", 2.05)]
        case .link: [.stroke("M10 14 Q12.6 17.2 16 14.4 L19.5 10.9 Q21.8 8 19.6 5.4 Q16.8 2.8 13.8 5.2 L12.5 6.5 M14 10 Q11.4 6.8 8 9.6 L4.5 13.1 Q2.2 16 4.4 18.6 Q7.2 21.2 10.2 18.8 L11.5 17.5", 1.8)]
        case .copy: [.stroke("M9 8.5 L18.5 8.5 Q20 8.5 20 10 L20 19.5 Q20 21 18.5 21 L9 21 Q7.5 21 7.5 19.5 L7.5 10 Q7.5 8.5 9 8.5 Z M4.5 15.5 L4 15.5 L4 4.5 Q4 3 5.5 3 L15.5 3 L15.5 5", 1.8)]
        case .note: [.stroke("M5 3.5 L19 3.5 Q21 3.5 21 5.5 L21 15 Q21 17 19 17 L12 17 L8 20.8 L8 17 L5 17 Q3 17 3 15 L3 5.5 Q3 3.5 5 3.5 Z M7.5 8.5 L16.5 8.5 M7.5 12 L13.5 12", 2.05)]
        case .picture: [.stroke("M5 5 L19 5 Q21 5 21 7 L21 17 Q21 19 19 19 L5 19 Q3 19 3 17 L3 7 Q3 5 5 5 Z M3.5 16.5 L8.5 11.5 L12.5 15.5 L15.5 12.5 L20.5 17.5 M15.5 8.5 L15.5 8.7", 2.05)]
        case .folder: [.stroke("M3 7 Q3 5 5 5 L9 5 L11.5 7.5 L19 7.5 Q21 7.5 21 9.5 L21 17 Q21 19 19 19 L5 19 Q3 19 3 17 Z", 2.05)]
        case .flask: [.stroke("M9 3 L15 3 M10 3 L10 9 L4.8 18.5 Q3.8 21 6.5 21 L17.5 21 Q20.2 21 19.2 18.5 L14 9 L14 3 M7.4 15 L16.6 15", 1.8)]
        case .undo: [.stroke("M8 5 L4 9 L8 13 M4 9 L14 9 Q19.5 9 19.5 14.5 Q19.5 20 14 20 L11 20", 2.05)]
        }
    }
}

/// One icon at any size, in the current foreground color.
struct TIcon: View {
    var ico: Ico; var size: CGFloat = 14
    init(_ ico: Ico, _ size: CGFloat = 14) { self.ico = ico; self.size = size }
    var body: some View {
        Canvas { ctx, sz in
            let k = sz.width / 24
            func path(_ d: String) -> Path {
                var p = Path()
                for c in SVGPath.parse(d) {
                    switch c {
                    case .move(let x, let y): p.move(to: CGPoint(x: x * k, y: y * k))
                    case .line(let x, let y): p.addLine(to: CGPoint(x: x * k, y: y * k))
                    case .quad(let cx, let cy, let x, let y): p.addQuadCurve(to: CGPoint(x: x * k, y: y * k), control: CGPoint(x: cx * k, y: cy * k))
                    case .close: p.closeSubpath()
                    }
                }
                return p
            }
            for part in ico.parts {
                switch part {
                case .stroke(let d, let w): ctx.stroke(path(d), with: .foreground, style: StrokeStyle(lineWidth: w * k, lineCap: .round, lineJoin: .round))
                case .fill(let d): ctx.fill(path(d), with: .foreground)
                case .dot(let x, let y, let r): ctx.fill(Path(ellipseIn: CGRect(x: (x - r) * k, y: (y - r) * k, width: 2 * r * k, height: 2 * r * k)), with: .foreground)
                case .ring(let x, let y, let r, let w): ctx.stroke(Path(ellipseIn: CGRect(x: (x - r) * k, y: (y - r) * k, width: 2 * r * k, height: 2 * r * k)), with: .foreground, lineWidth: w * k)
                }
            }
        }
        .frame(width: size, height: size).accessibilityHidden(true)
    }
}
