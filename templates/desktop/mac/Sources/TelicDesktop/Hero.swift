import SwiftUI
import AppKit
import TelicCore

/// The README's show-off scene: Telic over a sample app, in five steps of one loop.
/// Built from the app's own panels (CommentView, ChipView, CardView) over a drawn sample window. Sample data only.
/// 1 the app, 2 point and write, 3 the note waits, 4 the worker answers at the part, 5 the change is done.
struct HeroScene: View {
    var step: Int
    var shot: URL? = nil      // the picture of the part on the cards
    static let size = CGSize(width: 1200, height: 720)
    // The sample app's button, in scene points: the part the person picks.
    var button: CGRect { step >= 5 ? CGRect(x: 244, y: 508, width: 300, height: 48) : CGRect(x: 244, y: 520, width: 120, height: 36) }

    var body: some View {
        ZStack(alignment: .topLeading) {
            LinearGradient(colors: [Color(red: 0.45, green: 0.56, blue: 0.68), Color(red: 0.70, green: 0.62, blue: 0.55)], startPoint: .topLeading, endPoint: .bottomTrailing)
            SampleApp(done: step >= 5).frame(width: 560, height: 470).position(x: 220 + 280, y: 110 + 235)
            if step >= 2 && step <= 4 {
                Rectangle().fill(Palette.blue.opacity(0.10)).frame(width: button.width + 12, height: button.height + 12).position(x: button.midX, y: button.midY)
                Rectangle().stroke(Palette.blue, style: StrokeStyle(lineWidth: 2.5, dash: [7, 4]))
                    .frame(width: button.width + 12, height: button.height + 12).position(x: button.midX, y: button.midY)
                Text("1").font(.system(size: 12, weight: .bold)).foregroundStyle(.white).frame(width: 22, height: 22)
                    .background(Circle().fill(Palette.blue)).position(x: button.minX - 6, y: button.minY - 6)
            }
            if step == 1 { Cursor().position(x: button.maxX + 34, y: button.maxY + 36) }
            if step == 2 {
                CommentView(m: { let m = Model(); m.draftNames = ["Book button"]; m.draftText = "Make this button wider and say Book trip"; return m }(), send: {}, cancel: {})
                    .position(x: 400 + 180, y: 520)
                Cursor().position(x: button.midX + 10, y: button.midY + 12)
            }
            if step == 3 {
                ChipView(m: { let m = Model(); m.waiting = 1; m.seconds = 14; return m }(), open: {}).fixedSize().position(x: 1080, y: 40)
            }
            if step == 4 {
                card(.reply, "I'll make the Book button wider and change its words to \"Book trip\".", word: "WORKING", tail: .leading).position(x: 392 + 190, y: 538)
            }
            if step == 5 {
                card(.done, "Done. The button is wider and says \"Book trip\".", word: "DONE", tail: .leading).position(x: 570 + 190, y: 532)
            }
            StepLine(step: step).position(x: 600, y: 680)
        }
        .frame(width: Self.size.width, height: Self.size.height)
    }

    func card(_ kind: CardKind, _ text: String, word: String, tail: Edge) -> some View {
        let item = CardItem(id: "\(step)", kind: kind, surface: "s", note: "n", text: text, part: "Book button", app: "Trip Planner", you: "Make this button wider and say Book trip", shot: shot)
        let b = TextBox(); b.tail = tail
        return CardView(item: item, box: b, reply: { _ in }, choose: { _ in }, dismiss: {}, mic: {}).frame(width: 380)
    }
}

/// The five steps as one line at the bottom, the current one in bold.
private struct StepLine: View {
    var step: Int
    let words = ["Any app", "Point and write", "The note waits", "Claude answers at the part", "Done"]
    var body: some View {
        HStack(spacing: 14) {
            ForEach(0..<5, id: \.self) { i in
                HStack(spacing: 6) {
                    Text("\(i + 1)").font(.system(size: 11, weight: .bold)).foregroundStyle(i + 1 == step ? Theme.accentInk : Theme.mute)
                        .frame(width: 18, height: 18).background(Circle().fill(i + 1 == step ? Theme.accent : Theme.ghost))
                    Text(words[i]).font(.system(size: 13, weight: i + 1 == step ? .bold : .regular)).foregroundStyle(i + 1 == step ? Theme.ink : Theme.mute)
                }
            }
        }
        .padding(.horizontal, 16).padding(.vertical, 9).modifier(Frost(shape: Capsule()))
    }
}

/// A plain arrow pointer.
private struct Cursor: View {
    var body: some View {
        Canvas { ctx, _ in
            var p = Path(); p.move(to: CGPoint(x: 0, y: 0)); p.addLine(to: CGPoint(x: 0, y: 22)); p.addLine(to: CGPoint(x: 6, y: 16))
            p.addLine(to: CGPoint(x: 10, y: 25)); p.addLine(to: CGPoint(x: 13, y: 24)); p.addLine(to: CGPoint(x: 9, y: 15)); p.addLine(to: CGPoint(x: 17, y: 15)); p.closeSubpath()
            ctx.fill(p, with: .color(.black)); ctx.stroke(p, with: .color(.white), lineWidth: 1.5)
        }.frame(width: 20, height: 28).offset(x: 10, y: 14)
    }
}

/// The sample app under Telic: a small trip planner with one Book button.
private struct SampleApp: View {
    var done: Bool
    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 8) {
                ForEach(0..<3, id: \.self) { _ in Circle().fill(Color.gray.opacity(0.45)).frame(width: 12, height: 12) }
                Spacer()
                Text("Trip Planner").font(.system(size: 13, weight: .semibold)).foregroundStyle(Theme.mute)
                Spacer(); Color.clear.frame(width: 52, height: 1)
            }.padding(.horizontal, 14).frame(height: 38).background(Theme.well)
            VStack(alignment: .leading, spacing: 14) {
                Text("Lisbon, 4 nights").font(.system(size: 26, weight: .bold))
                Text("12 – 16 May · 2 travellers").font(.system(size: 14)).foregroundStyle(Theme.mute)
                VStack(spacing: 0) {
                    row("Flight", "Direct, 7:40 AM", "$412")
                    row("Hotel", "Alfama, 4 nights", "$596")
                    row("Tram tour", "Day 2, morning", "$38")
                    row("Food walk", "Day 3, evening", "$70")
                }.background(RoundedRectangle(cornerRadius: 8).fill(Theme.well))
                HStack { Text("Total").font(.system(size: 15, weight: .semibold)); Spacer(); Text("$1,116").font(.system(size: 15, weight: .semibold)) }
                Spacer(minLength: 0)
                Text(done ? "Book trip" : "Book").font(.system(size: done ? 17 : 14, weight: .semibold)).foregroundStyle(.white)
                    .frame(width: done ? 300 : 120, height: done ? 48 : 36)
                    .background(RoundedRectangle(cornerRadius: 8).fill(done ? Palette.blue : Color.gray))
            }.padding(24)
        }
        .foregroundStyle(Theme.ink)
        .background(Theme.surface)
        .clipShape(RoundedRectangle(cornerRadius: 12))
        .overlay(RoundedRectangle(cornerRadius: 12).stroke(Theme.edge))
        .shadow(color: .black.opacity(0.25), radius: 20, y: 8)
    }
    func row(_ a: String, _ b: String, _ c: String) -> some View {
        HStack { VStack(alignment: .leading, spacing: 2) { Text(a).font(.system(size: 14, weight: .semibold)); Text(b).font(.system(size: 12)).foregroundStyle(Theme.mute) }; Spacer(); Text(c).font(.system(size: 14)) }
            .padding(.horizontal, 14).padding(.vertical, 10)
    }
}
