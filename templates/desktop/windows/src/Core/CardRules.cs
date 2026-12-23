using System;
using System.Collections.Generic;

namespace Telic
{
    /// <summary>Which answers pop up as a card (Mac 0.30.13): a question, a finished change, a notice. A progress reply goes quietly to the review list.</summary>
    public static class CardRules
    {
        /// <param name="kind">agent, question, done or notice</param>
        /// <param name="word">the state word of the note: DONE, WORKING, SENT</param>
        public static bool Floats(string kind, string word) { return Floats(kind, word, true); }
        /// <param name="pops">Settings, Pop up replies: off, nothing pops up, only the count changes (a notice of the app itself still shows)</param>
        public static bool Floats(string kind, string word, bool pops) { return (pops || kind == "notice") && Pops(kind, word); }
        static bool Pops(string kind, string word) { return kind != "agent" || word == "DONE"; }
    }

    /// <summary>The text size of the cards: the system size, or 3 or 6 points more. Saved in settings.json as card_text.</summary>
    public static class CardTextSize
    {
        public static string Normalize(string s) { return s == "larger" || s == "largest" ? s : "system"; }
        public static double Bump(string s) { s = Normalize(s); return s == "larger" ? 3 : s == "largest" ? 6 : 0; }
        public static string Label(string s) { s = Normalize(s); return s == "larger" ? "Larger" : s == "largest" ? "Largest" : "System"; }
        /// <summary>How much wider than the system size every length grows (text, card width, picture).</summary>
        public static double Scale(string s, double basePoints) { return (basePoints + Bump(s)) / basePoints; }
    }

    /// <summary>The rules of point mode that do not touch the screen (Mac 0.30.8, 0.30.10, 0.30.15, 0.30.16).</summary>
    public static class PointRules
    {
        public const double SlipPoints = 8, TinyFramePoints = 24, SpotW = 260, SpotH = 170, PictureMinW = 220, PictureMinH = 140;

        /// <summary>A mouse move under 8 points, or a frame under 24 points on both sides, picks the part under the pointer.</summary>
        public static bool IsClick(double movePoints, double frameWPoints, double frameHPoints)
        {
            return movePoints < SlipPoints || (frameWPoints < TinyFramePoints && frameHPoints < TinyFramePoints);
        }

        /// <summary>The picture-only "Spot": 260 x 170 points around the pixel, kept inside the display.</summary>
        public static Rect SpotBox(double x, double y, Rect display, double scale)
        {
            double w = Math.Min(SpotW * scale, display.W), h = Math.Min(SpotH * scale, display.H);
            double px = Math.Min(Math.Max(x - w / 2, display.X), display.X + display.W - w);
            double py = Math.Min(Math.Max(y - h / 2, display.Y), display.Y + display.H - h);
            return new Rect(px, py, w, h);
        }

        /// <summary>The box of the picture: at least 220 x 140 points around a small part. The part's own box does not change.</summary>
        public static Rect PictureBox(Rect part, double scale)
        {
            double w = Math.Max(part.W, PictureMinW * scale), h = Math.Max(part.H, PictureMinH * scale);
            return new Rect(part.MidX - w / 2, part.MidY - h / 2, w, h);
        }

        /// <summary>A frame around exactly one thing picks that thing, as a click does.</summary>
        public static bool FrameIsOnePart(int partsInside, int namesInside) { return partsInside == 1 || (namesInside == 1 && partsInside <= 3); }

        /// <summary>The text of an area: "Holds: a; b", cut to the excerpt limit. Empty when no part has a name.</summary>
        public static string Holds(IList<string> names)
        {
            return names.Count == 0 ? "" : Limits.Trim("Holds: " + string.Join("; ", new List<string>(names).ToArray()), Limits.ExcerptChars);
        }

        /// <summary>
        /// No app names a part here: UI Automation gave only the top-level window itself (nothing deeper), or a nameless backdrop
        /// that fills half the display or more (a canvas, a game, a see-through layer). The click picks a picture-only "Spot".
        /// </summary>
        public static bool NoPartHere(int pathDepth, bool named, double partArea, double displayArea)
        {
            return pathDepth <= 1 || (!named && displayArea > 0 && partArea >= 0.5 * displayArea);
        }

        /// <summary>Shift on a part that is picked already takes it out. Returns its index, else -1.</summary>
        public static int ShiftTarget(IList<string> pickedIds, string id, bool shift)
        {
            if (!shift) return -1;
            for (int i = 0; i < pickedIds.Count; i++) if (pickedIds[i] == id) return i;
            return -1;
        }
    }

    /// <summary>Where a panel goes. All values are physical pixels.</summary>
    public static class PanelLayout
    {
        public static Rect Clamp(Rect r, Rect area)
        {
            double x = Math.Max(area.X, Math.Min(r.X, area.X + area.W - r.W));
            double y = Math.Max(area.Y, Math.Min(r.Y, area.Y + area.H - r.H));
            return new Rect(x, y, r.W, r.H);
        }

        /// <summary>The comment box beside the picked part (right, else left, top aligned). Below, then above, only when neither side has room.</summary>
        public static Rect Beside(Rect part, double w, double h, Rect area, double gap)
        {
            var r = new Rect(part.X + part.W + gap, part.Y, w, h);
            if (r.X + w > area.X + area.W) r.X = part.X - w - gap;
            if (r.X < area.X)
            {
                r.X = part.X; r.Y = part.Y + part.H + gap;
                if (r.Y + h > area.Y + area.H) r.Y = part.Y - h - gap;
            }
            return Clamp(r, area);
        }

        /// <summary>The large picture: left of the card, top aligned; right of the card only at the left screen edge.</summary>
        public static Rect ZoomBeside(Rect card, double w, double h, Rect area, double gap)
        {
            double x = card.X - gap - w;
            if (x < area.X) x = card.X + card.W + gap;
            return Clamp(new Rect(x, card.Y, w, h), area);
        }

        /// <summary>The widest the large picture can be: the room left or right of the card, whichever is more. It never covers the card.</summary>
        public static double ZoomWidth(Rect card, double wantW, Rect area, double gap)
        {
            double left = card.X - gap - area.X, right = area.X + area.W - (card.X + card.W) - gap;
            return Math.Max(1, Math.Min(wantW, Math.Max(left, right)));
        }

        /// <summary>A press that moves more than the threshold is a drag of the panel, not a click.</summary>
        public static bool IsDrag(double dx, double dy, double thresholdPx) { return Math.Sqrt(dx * dx + dy * dy) > thresholdPx; }
    }
}
