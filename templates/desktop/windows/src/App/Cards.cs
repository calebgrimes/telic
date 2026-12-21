using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace Telic
{
    /// <summary>
    /// Drag any Telic panel by any spot but a text field (Mac 0.30.17). A press that moves more than 4 points moves the panel.
    /// A drag that starts on a button does not press it. A panel that was moved stays where it was put.
    /// </summary>
    static class Drag
    {
        static readonly HashSet<Form> moved = new HashSet<Form>();
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> hooked = new System.Runtime.CompilerServices.ConditionalWeakTable<Control, object>();
        static Point downAt, formAt; static Form target; static bool active, dragging;

        public static bool Dragging { get { return dragging; } }
        public static bool Moved(Form f) { return moved.Contains(f); }

        /// <summary>Hook a control and everything on it. Text fields keep their own mouse.</summary>
        public static void Attach(Control c)
        {
            if (c is TextBoxBase || c is ListBox) return;
            object seen;
            if (!(c is TelicButton) && !hooked.TryGetValue(c, out seen)) { hooked.Add(c, null); c.MouseDown += (s, e) => Down((Control)s, e); c.MouseMove += (s, e) => Move((Control)s, e); c.MouseUp += (s, e) => Up(); }
            foreach (Control k in c.Controls) Attach(k);
        }

        public static void Down(Control c, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            target = c.FindForm(); if (target == null) return;
            downAt = Cursor.Position; formAt = target.Location; active = true; dragging = false;
        }

        public static void Move(Control c, MouseEventArgs e)
        {
            if (!active || target == null || Control.MouseButtons != MouseButtons.Left) return;
            var now = Cursor.Position;
            int dx = now.X - downAt.X, dy = now.Y - downAt.Y;
            if (!dragging && PanelLayout.IsDrag(dx, dy, 4 * Ui.ScaleAtRect(target.Bounds))) { dragging = true; moved.Add(target); }
            if (dragging) target.Location = new Point(formAt.X + dx, formAt.Y + dy);
        }

        public static void Up() { active = false; dragging = false; }     // the click of a drag came before this: the next press is a press again
    }

    /// <summary>A button that lets the panel be dragged from it, and does not press when the mouse was dragged.</summary>
    class TelicButton : Button
    {
        protected override void OnMouseDown(MouseEventArgs e) { Drag.Down(this, e); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { Drag.Move(this, e); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Drag.Up(); base.OnMouseUp(e); }
        protected override void OnClick(EventArgs e) { if (Drag.Dragging) return; base.OnClick(e); }
    }

    /// <summary>The picture of a card's spot, large: its own panel beside the card, so the card keeps its size.</summary>
    static class Zoom
    {
        static ToolForm form; static PictureBox pb;

        public static bool Visible { get { return form != null && form.Visible; } }
        public static Rectangle Bounds { get { return form == null ? Rectangle.Empty : form.Bounds; } }

        public static void Show(Image img, Form card)
        {
            if (img == null || card == null) { Hide(); return; }
            double scale = Ui.ScaleAtRect(card.Bounds);
            if (form == null || form.IsDisposed)
            {
                form = new ToolForm(); pb = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Ui.CardBack };
                form.BackColor = Ui.CardBack; form.Controls.Add(pb);
            }
            var area = Screen.FromRectangle(card.Bounds).WorkingArea;
            int pad = Ui.S(8, scale);
            var cardR = new Rect(card.Left, card.Top, card.Width, card.Height); var areaR = new Rect(area.X, area.Y, area.Width, area.Height);
            int gap = Ui.S(6, scale);
            int w = (int)Math.Max(1, Math.Min(480 * scale, img.Width));
            w = (int)PanelLayout.ZoomWidth(cardR, w + 2 * pad, areaR, gap) - 2 * pad;     // beside the card, never over it
            w = Math.Max(1, w);
            int h = Math.Max(1, (int)((long)img.Height * w / img.Width));
            if (h > area.Height - 2 * pad) { h = area.Height - 2 * pad; w = Math.Max(1, (int)((long)img.Width * h / img.Height)); }
            form.Padding = new Padding(pad);
            var r = PanelLayout.ZoomBeside(cardR, w + 2 * pad, h + 2 * pad, areaR, gap);
            pb.Image = img;
            form.Bounds = new Rectangle((int)r.X, (int)r.Y, (int)r.W, (int)r.H);
            Ui.Round(form, Ui.S(10, scale));
            form.Show(); form.Raise();
        }

        public static void Hide() { if (form != null && !form.IsDisposed && form.Visible) form.Hide(); }
    }

    /// <summary>What one card says. A card is an agent message, a question, a done change, or a notice.</summary>
    class CardItem
    {
        public string Key, Kind, Surface, NoteId, Word = "", Part = "", App = "", You = "", Text = "", Shot, Selector, Exe;
        public IList<string> Choices = new List<string>();
        public Rect? StoredPx;
        public bool PicOnly;     // a Spot or an Area has no path to find again: its app is enough
        public List<string> SeenKeys = new List<string>();   // every memory key this card settles
        public bool Floats { get { return CardRules.Floats(Kind, Word); } }
        public bool IsDone { get { return Kind == "done" || (Kind == "agent" && Word == "DONE"); } }
    }

    /// <summary>The inside of a card: a dark speech bubble with the picture, the name, the state badge, your note, Claude's words and a reply bar.</summary>
    class CardView : Panel
    {
        public readonly CardItem Item;
        public event Action<CardItem, string> Replied, Answered;
        public event Action<CardItem> Dismissed;
        readonly List<Image> images = new List<Image>();
        readonly TextBox tb;

        public static Image LoadImage(string path)
        {
            try
            {
                if (path == null || !File.Exists(path)) return null;
                using (var ms = new MemoryStream(File.ReadAllBytes(path))) using (var tmp = Image.FromStream(ms)) return new Bitmap(tmp);
            }
            catch (Exception) { return null; }
        }

        /// <param name="dpi">the screen scale (1.0 at 100 percent)</param>
        /// <param name="k">the card text size scale (1.0 at System)</param>
        /// <param name="mic">the dictation key, or null: no mic button</param>
        public CardView(CardItem item, double dpi, double k, PointKey mic)
        {
            Item = item; BackColor = Ui.CardBack;
            double s = dpi * k;
            Func<double, int> S = v => (int)Math.Round(v * s);
            int w = S(340), m = S(12), iw = w - 2 * m;
            var main = Ui.F(14 * s, false); var small = Ui.F(12 * s, false); var bold = Ui.F(14 * s, true); var smallBold = Ui.F(12 * s, true);
            int y = m;

            // the picture, the name and app, the state badge
            int tw = S(56), th = S(38);
            Image img = LoadImage(item.Shot); if (img != null) images.Add(img);
            Control thumb;
            if (img != null)
            {
                var pb = new PictureBox { Image = img, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Ui.CardField, Cursor = Cursors.Hand };
                pb.MouseEnter += (a, b) => Zoom.Show(img, FindForm());
                pb.MouseLeave += (a, b) => Zoom.Hide();
                thumb = pb;
            }
            else thumb = new Label { Text = "\u25CE", Font = Ui.F(16 * s, false), ForeColor = Ui.CardMute, BackColor = Ui.CardField, TextAlign = ContentAlignment.MiddleCenter };
            thumb.SetBounds(m, y, tw, th); Controls.Add(thumb);
            string badge; Color badgeColor;
            if (item.IsDone) { badge = "\u2714 done"; badgeColor = Ui.Sky; }
            else if (item.Kind == "question") { badge = "? asks"; badgeColor = Ui.Orange; }
            else if (item.Kind == "notice") { badge = "\u2716 notice"; badgeColor = Ui.Orange; }
            else { badge = "\u25D0 working"; badgeColor = Ui.Orange; }
            int bw = S(84), tx = m + tw + S(10);
            var bl = Ui.Lbl(badge, 12 * s, true, badgeColor); bl.TextAlign = ContentAlignment.TopRight; bl.SetBounds(w - m - bw, y, bw, S(20)); Controls.Add(bl);
            var title = Ui.Lbl(item.Part.Length == 0 ? "Your note" : item.Part, 14 * s, true, Ui.CardInk); title.AutoEllipsis = true; title.SetBounds(tx, y, w - m - bw - tx, S(20)); Controls.Add(title);
            if (item.App.Length > 0) { var app = Ui.Lbl(item.App, 12 * s, false, Ui.CardMute); app.AutoEllipsis = true; app.SetBounds(tx, y + S(20), w - m - tx, S(18)); Controls.Add(app); }
            y += th + S(10);

            // your own note, under a blue bar
            if (item.You.Length > 0)
            {
                string you = Limits.Trim(item.You, 160);
                int h = Math.Min(S(36), TextHeight(you, small, iw - S(10)));
                Controls.Add(new Panel { BackColor = Ui.Sky, Left = m, Top = y, Width = S(3), Height = h });
                var yl = Ui.Lbl(you, 12 * s, false, Ui.CardMute); yl.SetBounds(m + S(10), y, iw - S(10), h); Controls.Add(yl);
                y += h + S(8);
            }

            // Claude's words
            string said = (item.Kind == "notice" ? "" : "\u2733 ") + item.Text;
            int mh = Math.Min(S(180), TextHeight(said, main, iw));
            var ml = Ui.Lbl(said, 14 * s, false, Ui.CardInk); ml.SetBounds(m, y, iw, mh); Controls.Add(ml); y += mh + m;

            if (item.Kind == "question")
                foreach (var c in item.Choices)
                {
                    string choice = c;
                    var b = Ui.Btn(c, Ui.CardField, Ui.CardInk, s); b.FlatAppearance.BorderColor = Ui.Orange; b.Font = bold;
                    b.SetBounds(m, y, iw, S(30)); y += S(34); Controls.Add(b);
                    b.Click += (a, e) => { if (Answered != null) Answered(item, choice); };
                }
            if (item.Kind != "notice")
            {
                // the reply bar: the words, the mic (only when an app and a key are set), Send
                int sendW = S(62), micW = mic == null ? 0 : S(34), gap = S(6);
                tb = new TextBox { Font = main, BorderStyle = BorderStyle.FixedSingle, BackColor = Ui.CardField, ForeColor = Ui.CardInk };
                tb.SetBounds(m, y, iw - sendW - micW - gap * (mic == null ? 1 : 2), S(28)); Controls.Add(tb);
                tb.HandleCreated += (a, e) => Native.SetHint(tb, item.Kind == "question" ? (item.Choices.Count == 0 ? "Your answer" : "Or type an answer") : item.IsDone ? "Not right? Reply" : "Reply");
                if (mic != null)
                {
                    var mb = Ui.Btn("\uE720", Ui.CardField, Ui.CardInk, s); mb.Font = new Font("Segoe MDL2 Assets", (float)(15 * s), FontStyle.Regular, GraphicsUnit.Pixel);
                    mb.FlatAppearance.BorderColor = Ui.CardMute; mb.SetBounds(m + tb.Width + gap, y, micW, S(28)); Controls.Add(mb);
                    tips.SetToolTip(mb, "Dictate your reply. Telic presses " + mic.Text + " for your dictation app.");
                    mb.Click += (a, e) => Dictate(mic);
                }
                var send = Ui.Btn("Send", Ui.Sky, Color.Black, s); send.FlatAppearance.BorderColor = Ui.Sky; send.Font = smallBold;
                send.SetBounds(w - m - sendW, y, sendW, S(28)); Controls.Add(send);
                send.Click += (a, e) => Go(); tb.KeyDown += (a, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Go(); } };
                y += S(28) + S(8);
            }
            if (item.Kind != "question")
            {
                var close = Ui.Btn(item.IsDone ? "\u2714 Got it" : "Close", Ui.CardBack, Ui.Sky, s); close.FlatAppearance.BorderColor = Ui.Sky;
                close.SetBounds(m, y, S(110), S(30)); Controls.Add(close); y += S(30) + S(2);
                close.Click += (a, e) => { if (Dismissed != null) Dismissed(item); };
            }
            Size = new Size(w, y + m);
            Drag.Attach(this);
        }

        readonly ToolTip tips = new ToolTip();

        static int TextHeight(string text, Font f, int width)
        {
            return TextRenderer.MeasureText(text, f, new Size(width, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height + 4;
        }

        void Go()
        {
            string t = tb.Text.Trim(); if (t.Length == 0) return;
            if (Item.Kind == "question") { if (Answered != null) Answered(Item, t); }
            else if (Replied != null) Replied(Item, t);
        }

        /// <summary>The mic button: the card takes the keyboard, then Telic presses the dictation app's key. The app types into the reply box.</summary>
        void Dictate(PointKey key)
        {
            var f = FindForm(); if (f != null) f.Activate();
            tb.Focus();
            var t = new System.Windows.Forms.Timer { Interval = 150 };
            t.Tick += (a, e) => { t.Stop(); t.Dispose(); Native.PressKey(key); };
            t.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { foreach (var i in images) i.Dispose(); tips.Dispose(); }
            base.Dispose(disposing);
        }

        /// <summary>The picture, for a test that moves the real pointer onto it.</summary>
        public Control PictureSpot() { foreach (Control c in Controls) if (c is PictureBox) return c; return null; }
    }

    /// <summary>A card next to a part: one CardView in a rounded dark window.</summary>
    class CardForm : ToolForm
    {
        public readonly CardView View;
        public CardItem Item { get { return View.Item; } }
        public Rect? StoredPx;
        public event Action<CardForm> Dismissed;
        public event Action<CardForm, string> Replied, Answered;

        public CardForm(CardItem item, double dpi, double k, PointKey mic)
        {
            View = new CardView(item, dpi, k, mic);
            BackColor = Ui.CardBack; Controls.Add(View); ClientSize = View.Size;
            View.Dismissed += i => { if (Dismissed != null) Dismissed(this); };
            View.Replied += (i, t) => { if (Replied != null) Replied(this, t); };
            View.Answered += (i, t) => { if (Answered != null) Answered(this, t); };
            Ui.Round(this, Ui.S(12, dpi));
            Drag.Attach(this);
        }

        protected override void OnFormClosed(FormClosedEventArgs e) { Zoom.Hide(); base.OnFormClosed(e); }

        public void PlaceNear(Rectangle partPx, IList<CardForm> others)
        {
            var area = Ui.WorkAreaAt(new Point(partPx.X + partPx.Width / 2, partPx.Y + partPx.Height / 2));
            var b = PanelLayout.Beside(new Rect(partPx.X, partPx.Y, partPx.Width, partPx.Height), Width, Height, new Rect(area.X, area.Y, area.Width, area.Height), 12);
            var r = new Rectangle((int)b.X, (int)b.Y, Width, Height);
            bool moved = true; int guard = 0;
            while (moved && guard++ < 20)     // cards for one note do not cover each other
            {
                moved = false;
                foreach (var o in others)
                    if (!ReferenceEquals(o, this) && o.Visible && o.Bounds.IntersectsWith(r)) { r.Y = o.Bounds.Bottom + 6; r = Ui.Clamp(r, area); moved = true; }
            }
            Bounds = r;
        }
    }

    /// <summary>The review list: one card at a time, near the top right of the screen, with the arrows to step through.</summary>
    class ReviewForm : ToolForm
    {
        public event Action<CardItem, string> Replied, Answered;
        public event Action<CardItem> Dismissed;
        public event Action ListClosed;
        List<CardItem> items = new List<CardItem>();
        int index;
        CardView view;
        readonly Label count; readonly Button prev, next, close;
        readonly double dpi, k; PointKey mic;
        readonly int barH;

        public ReviewForm(double dpi, double k)
        {
            this.dpi = dpi; this.k = k; barH = Ui.S(34, dpi);
            BackColor = Ui.CardBack;
            prev = Ui.Btn("\u2039", Ui.CardBack, Ui.Sky, dpi); next = Ui.Btn("\u203A", Ui.CardBack, Ui.Sky, dpi); close = Ui.Btn("\u2716", Ui.CardBack, Ui.CardMute, dpi);
            count = Ui.Lbl("", 13 * dpi, true, Ui.CardInk); count.TextAlign = ContentAlignment.MiddleLeft;
            Controls.AddRange(new Control[] { prev, next, close, count });
            prev.Click += (a, e) => Step(-1); next.Click += (a, e) => Step(1); close.Click += (a, e) => { if (ListClosed != null) ListClosed(); };
            new ToolTip().SetToolTip(close, "Close the list. The changes stay here.");
            Drag.Attach(this);
        }

        protected override bool ShowWithoutActivation { get { return false; } }
        public int Count { get { return items.Count; } }
        public CardView Current { get { return view; } }

        public void SetItems(List<CardItem> list, PointKey micKey)
        {
            string was = index < items.Count ? items[index].Key : null;
            items = list; mic = micKey; index = Math.Min(index, Math.Max(0, list.Count - 1));
            int at = was == null ? -1 : list.FindIndex(i => i.Key == was);
            if (at >= 0) index = at;
            Rebuild();
        }

        void Step(int d) { if (items.Count == 0) return; index = (index + items.Count + d) % items.Count; Rebuild(); }

        void Rebuild()
        {
            Zoom.Hide();
            if (view != null) { Controls.Remove(view); view.Dispose(); view = null; }
            if (items.Count == 0) { Hide(); return; }
            var item = items[index];
            view = new CardView(item, dpi, k, mic) { Top = barH };
            view.Replied += (i, t) => { if (Replied != null) Replied(i, t); };
            view.Answered += (i, t) => { if (Answered != null) Answered(i, t); };
            view.Dismissed += i => { if (Dismissed != null) Dismissed(i); };
            Controls.Add(view);
            int w = view.Width, m = Ui.S(8, dpi), bw = Ui.S(34, dpi);
            count.Text = "\u2733 Review  " + (index + 1) + " / " + items.Count;
            count.SetBounds(m, 0, w - 3 * bw - 2 * m, barH);
            prev.SetBounds(w - 3 * bw - m, 2, bw, barH - 4); next.SetBounds(w - 2 * bw - m, 2, bw, barH - 4); close.SetBounds(w - bw - m, 2, bw, barH - 4);
            var old = Bounds;
            ClientSize = new Size(w, barH + view.Height);
            Ui.Round(this, Ui.S(12, dpi));
            var area = Screen.PrimaryScreen.WorkingArea;
            if (!Visible || !Drag.Moved(this)) Location = new Point(area.Right - Width - Ui.S(12, dpi), area.Top + Ui.S(8, dpi));   // once dragged, it keeps its top left corner
            else Location = old.Location;
        }

        protected override void OnFormClosed(FormClosedEventArgs e) { Zoom.Hide(); base.OnFormClosed(e); }
    }
}
