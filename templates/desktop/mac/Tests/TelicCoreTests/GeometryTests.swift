import Testing
import Foundation
@testable import TelicCore

// Layout used below. AppKit space: origin at the bottom left of the primary display, y up.
//   primary   1512 x 982 at (0, 0)
//   above     1920 x 1080 at AppKit (0, 982): it sits over the primary, so its CG y is negative
//   left      1280 x 800 at AppKit (-1280, 0)
let H = 982.0
let primaryFrame = Rect(x: 0, y: 0, w: 1512, h: 982)
let aboveFrame = Rect(x: 0, y: 982, w: 1920, h: 1080)
let leftFrame = Rect(x: -1280, y: 0, w: 1280, h: 800)

@Test func flipRectMovesBottomLeftToTopLeft() {
    // 200 x 100 box whose bottom edge is 800 points above the bottom of the primary: its top is 900 up, so 82 down from the top.
    let cg = Flip.rect(Rect(x: 100, y: 800, w: 200, h: 100), primaryHeight: H)
    #expect(cg == Rect(x: 100, y: 82, w: 200, h: 100))
}

@Test func flipIsItsOwnInverse() {
    let r = Rect(x: -300, y: 1500, w: 40, h: 25)
    #expect(Flip.rect(Flip.rect(r, primaryHeight: H), primaryHeight: H) == r)
}

@Test func displayAboveThePrimaryHasNegativeCGY() {
    let ds = Display.fromAppKit(frames: [primaryFrame, aboveFrame, leftFrame], scales: [2, 1, 2], primaryHeight: H)
    #expect(ds[0].frame == Rect(x: 0, y: 0, w: 1512, h: 982))
    #expect(ds[1].frame == Rect(x: 0, y: -1080, w: 1920, h: 1080))
    #expect(ds[2].frame == Rect(x: -1280, y: 182, w: 1280, h: 800))   // 982 - (0 + 800)
}

@Test func viewPointOnASecondDisplayGoesToCG() {
    // The top left corner of the view on the display above is the top left of that display: CG (0, -1080).
    let p = Flip.viewToCG(x: 0, y: 0, screenFrame: aboveFrame, primaryHeight: H)
    #expect(p.x == 0 && p.y == -1080)
    // 10 down and 20 right of the top left of the primary display.
    let q = Flip.viewToCG(x: 20, y: 10, screenFrame: primaryFrame, primaryHeight: H)
    #expect(q.x == 20 && q.y == 10)
    // The left display: its top left is AppKit (-1280, 800), so CG (-1280, 182).
    let r = Flip.viewToCG(x: 0, y: 0, screenFrame: leftFrame, primaryHeight: H)
    #expect(r.x == -1280 && r.y == 182)
}

@Test func cgToViewAndViewToCGAreInverse() {
    for f in [primaryFrame, aboveFrame, leftFrame] {
        let cg = Flip.viewToCG(x: 123, y: 77, screenFrame: f, primaryHeight: H)
        let back = Flip.cgToView(x: cg.x, y: cg.y, screenFrame: f, primaryHeight: H)
        #expect(back.x == 123 && back.y == 77)
    }
    let r = Flip.cgToView(Rect(x: 20, y: 10, w: 50, h: 30), screenFrame: primaryFrame, primaryHeight: H)
    #expect(r == Rect(x: 20, y: 10, w: 50, h: 30))
}

@Test func displayForBoxUsesTheMiddle() {
    let ds = Display.fromAppKit(frames: [primaryFrame, aboveFrame, leftFrame], scales: [2, 1, 2], primaryHeight: H)
    // A box that sticks out of the primary display to the left, but whose middle is on the left display.
    let box = Rect(x: -100, y: 300, w: 160, h: 50)
    #expect(Place.display(for: box, in: ds)?.index == 2)
    // A box above the top edge of the primary: the display above.
    #expect(Place.display(for: Rect(x: 50, y: -200, w: 50, h: 50), in: ds)?.index == 1)
    // A box far off every display: the nearest one.
    #expect(Place.display(for: Rect(x: 1600, y: 500, w: 10, h: 10), in: ds)?.index == 0)
}

@Test func localBoxLiesInsideItsViewport() {
    let ds = Display.fromAppKit(frames: [primaryFrame, aboveFrame], scales: [2, 1], primaryHeight: H)
    let b = Place.localBox(Rect(x: 1500, y: 970, w: 100, h: 100), on: ds[0])   // sticks out at the right and bottom
    #expect(b.x == 1500 && b.y == 970 && b.w == 12 && b.h == 12)
    #expect(b.x + b.w <= b.viewport.w && b.y + b.h <= b.viewport.h)
    // On the display above, the origin is that display's own top left.
    let c = Place.localBox(Rect(x: 10, y: -1070, w: 40, h: 20), on: ds[1])
    #expect(c.x == 10 && c.y == 10 && c.viewport == Viewport(w: 1920, h: 1080))
}

@Test func storedBoxComesBackToCG() {
    let r = Place.cgRect(from: Box(x: 10, y: 10, w: 40, h: 20, viewport: Viewport(w: 1920, h: 1080)), displayOrigin: (x: 0, y: -1080))
    #expect(r == Rect(x: 10, y: -1070, w: 40, h: 20))
}
