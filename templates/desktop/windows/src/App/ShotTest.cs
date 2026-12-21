using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Telic
{
    /// <summary>
    /// --shot-test &lt;dir&gt;: the scripted look, on the real windows and the real pointer, against the test store only.
    /// It waits for the cards, hovers a picture, drags a card, opens the review list and the Settings window, and writes a picture of each to the folder.
    /// It prints a PASS or FAIL line for each check and exits with 0 or 1.
    /// </summary>
    partial class Controller
    {
        int shotStep, shotFail;
        System.Windows.Forms.Timer shotTimer;

        void ShotCheck(string label, bool ok) { if (!ok) shotFail++; Log.Write((ok ? "\u2714 PASS " : "\u2716 FAIL ") + label); }

        static void ShotOf(Rectangle r, string path)
        {
            r.Inflate(12, 12);
            r = Rectangle.Intersect(r, SystemInformation.VirtualScreen);
            using (var bmp = new Bitmap(r.Width, r.Height))
            {
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.X, r.Y, 0, 0, r.Size);
                bmp.Save(path, ImageFormat.Png);
            }
        }

        /// <summary>A picture of one window drawn by itself, so no other window lies on it.</summary>
        static void FormShot(Form f, string path)
        {
            using (var bmp = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size)); bmp.Save(path, ImageFormat.Png); }
        }

        void ShotStart()
        {
            Directory.CreateDirectory(ShotTestDir);
            shotTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            shotTimer.Tick += (s, e) => { shotTimer.Stop(); try { ShotNext(); if (shotStep < 6) shotTimer.Start(); } catch (Exception ex) { ShotCheck("shot test step " + shotStep + ": " + ex.Message + " " + ex.StackTrace.Split('\n')[0].Trim(), false); ShotEnd(); } };
            shotTimer.Start();
        }

        void ShotEnd()
        {
            shotTimer.Stop();
            Log.Write((shotFail == 0 ? "\u2714 shot test passed" : "\u2716 shot test failed: " + shotFail));
            Environment.ExitCode = shotFail == 0 ? 0 : 1;
            Quit();
        }

        /// <summary>Let the real mouse events reach the windows: wait, and handle the messages.</summary>
        static void Pump(int ms)
        {
            var end = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < end) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
        }

        void ShotNext()
        {
            shotStep++;
            var floating = cards.Values.OrderBy(c => c.Item.Key).ToList();
            if (shotStep == 1)
            {
                ShotCheck("a card floats for the question and the done change", floating.Count >= 1);
                ShotCheck("the progress reply waits in the review list (not floated)", reviewItems.Any(c => c.Kind == "agent" && c.Word == "WORKING") && !cards.Values.Any(c => c.Item.Kind == "agent" && c.Item.Word == "WORKING"));
                var card = floating.FirstOrDefault(c => c.View.PictureSpot() != null);
                if (card == null) { ShotCheck("a card with a picture", false); ShotEnd(); return; }
                var spot = card.View.PictureSpot();
                var at = spot.PointToScreen(new Point(spot.Width / 2, spot.Height / 2));
                Cursor.Position = at;
                shotTimer.Interval = 800;
            }
            else if (shotStep == 2)
            {
                var card = cards.Values.First(c => c.View.PictureSpot() != null);
                ShotCheck("hover: the large picture is on screen", Zoom.Visible);
                var z = Zoom.Bounds; var cb = card.Bounds;
                var area = Screen.FromRectangle(cb).WorkingArea;
                bool left = z.Right <= cb.Left, right = z.Left >= cb.Right;
                ShotCheck("hover: the large picture is left of the card (right only at the screen edge)", left || (right && cb.Left - z.Width - 6 < area.Left));
                ShotCheck("hover: the large picture stays on the screen", area.Contains(z));
                ShotOf(Rectangle.Union(z, cb), Path.Combine(ShotTestDir, "card-hover-zoom.png"));
                Cursor.Position = new Point(area.Left + 5, area.Top + 5);
            }
            else if (shotStep == 3)
            {
                ShotCheck("hover: the large picture goes when the pointer leaves", !Zoom.Visible);
                var card = cards.Values.First();
                var title = card.View.Controls.OfType<Label>().First(l => l.Text.Length > 0);
                var from = title.PointToScreen(new Point(title.Width / 2, title.Height / 2));
                var before = card.Location;
                Cursor.Position = from;
                Pump(60);
                Native.mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);                       // left button down
                Pump(60);
                for (int i = 1; i <= 10; i++) { Cursor.Position = new Point(from.X - 12 * i, from.Y + 6 * i); Pump(50); }
                Native.mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);                       // left button up
                Pump(60);
                ShotCheck("drag: the card moved 120,60 with the mouse (got " + (card.Location.X - before.X) + "," + (card.Location.Y - before.Y) + ")", card.Location.X - before.X == -120 && card.Location.Y - before.Y == 60);
                PlaceCard(card);
                ShotCheck("drag: a moved card stays where it was put", card.Location.X - before.X == -120);
                ShowReview();
            }
            else if (shotStep == 4)
            {
                ShotCheck("review list: it is open with " + reviewItems.Count + " change(s)", review != null && review.Visible && reviewItems.Count >= 1);
                if (review != null && review.Visible) ShotOf(review.Bounds, Path.Combine(ShotTestDir, "review-list.png"));
                var all = Rectangle.Empty;
                foreach (var c in cards.Values) all = all.IsEmpty ? c.Bounds : Rectangle.Union(all, c.Bounds);
                if (!all.IsEmpty) ShotOf(all, Path.Combine(ShotTestDir, "cards.png"));
                if (review != null) review.Hide();
                BeginPoint();
            }
            else if (shotStep == 5)
            {
                // point mode on the real overlays: a click, Shift-click twice (add, then take out), a frame, the last one out, Esc
                PickAt(new Point(150, 150), false);
                ShotCheck("click: one part is picked and the comment box is open (" + (PickedParts.Count > 0 ? PickedParts[0].Name : "none") + ")", PickedParts.Count == 1 && comment != null);
                PickAt(new Point(700, 450), true);
                ShotCheck("Shift-click: a second part is added (" + PickedParts.Count + " picked)", PickedParts.Count == 2);
                if (comment != null) FormShot(comment, Path.Combine(ShotTestDir, "comment-chips.png"));
                PickAt(new Point(700, 450), true);
                ShotCheck("Shift-click on a picked part takes it out (" + PickedParts.Count + " left)", PickedParts.Count == 1);
                PickFrame(new Rectangle(60, 60, 600, 400), false);
                ShotCheck("frame: one part is picked: " + (PickedParts.Count > 0 ? PickedParts[0].Name + " | " + (PickedParts[0].Part.ContainsKey("text") ? (string)PickedParts[0].Part["text"] : "") : "none"), PickedParts.Count == 1);
                if (comment != null) FormShot(comment, Path.Combine(ShotTestDir, "comment-area.png"));
                RemovePick(0);
                ShotCheck("the last pick out closes the comment box", PickedParts.Count == 0 && comment == null);
                PickAt(new Point(150, 150), false);
                EscapeFrom(comment);
                ShotCheck("Esc closes the comment box and leaves point mode", comment == null && !pointing);
                ShowSettings();
            }
            else if (shotStep == 6)
            {
                ShotCheck("settings: the window is open", setForm != null && setForm.Visible);
                if (setForm != null) FormShot(setForm, Path.Combine(ShotTestDir, "settings.png"));
                ShotEnd();
            }
        }
    }
}
