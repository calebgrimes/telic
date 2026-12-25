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
        /// <summary>Windows draws the word of a button that is off in a gray that cannot be read on a dark panel.</summary>
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); if (Enabled || Text.Length == 0) return;
            using (var b = new SolidBrush(BackColor)) e.Graphics.FillRectangle(b, ClientRectangle);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Theme.Mute, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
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
                form = new ToolForm(); pb = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Surface };
                form.BackColor = Theme.Surface; form.Controls.Add(pb);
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
        public string Key, Kind, Surface, NoteId = "", QuestionId, Word = "", Part = "", App = "", You = "", Text = "", Shot, Selector, Exe, Ai = "claude";      // Ai: who says it
        public IList<string> Choices = new List<string>();
        public Rect? StoredPx;
        public bool PicOnly;     // a Spot or an Area has no path to find again: its app is enough
        /// <summary>A question with no request: it can only be a card.</summary>
        public bool Loose { get { return Kind == "question" && NoteId.Length == 0; } }
        public bool IsDone { get { return Kind == "done" || (Kind == "agent" && Word == "DONE"); } }
    }

    /// <summary>A button that draws itself: a soft or clear capsule with an icon, a word, or both. With no action it is a state badge.</summary>
    class Pill : TelicButton
    {
        public string Ico = ""; public int IconPx; public Color Back = Color.Empty; public double Radius = 99; int pad;
        const TextFormatFlags Words = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        int IconW { get { return Ico.Length == 0 ? 0 : IconPx + (Text.Length == 0 ? 0 : IconPx / 3); } }

        public Pill() { UseMnemonic = false; }
        /// <summary>As wide as its words and its icon, with this room on each side; long words take more lines.</summary>
        public void Fit(int padX, int padY, int most)
        {
            pad = padX; var t = TextRenderer.MeasureText(Text, Font, new Size(most - 2 * padX - IconW, int.MaxValue), Words);
            Size = new Size(Math.Min(most, t.Width + IconW + 2 * padX), t.Height + 2 * padY);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1); float d = (float)Math.Min(2 * Radius, Math.Min(r.Width, r.Height));
            using (var p = new GraphicsPath())
            {
                p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
                if (!Back.IsEmpty) using (var b = new SolidBrush(Back)) g.FillPath(b, p);
                if (Focused && ShowFocusCues) using (var pen = new Pen(Theme.Ink, 1.5f)) g.DrawPath(pen, p);
            }
            var t = Text.Length == 0 ? Size.Empty : TextRenderer.MeasureText(g, Text, Font, new Size(Math.Max(1, Width - 2 * pad - IconW), int.MaxValue), Words);
            int x = (Width - t.Width - IconW) / 2;
            if (Ico.Length > 0) IconArt.Draw(g, Ico, new RectangleF(x, (Height - IconPx) / 2f, IconPx, IconPx), ForeColor);
            if (Text.Length > 0) TextRenderer.DrawText(g, Text, Font, new Rectangle(x + IconW, (Height - t.Height) / 2, t.Width, t.Height), ForeColor, Words);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    /// <summary>The inside of a card: the picture, the name, the state badge, your note, the words of the AI, then the choices and a reply bar.</summary>
    class CardView : Panel
    {
        public readonly CardItem Item;
        /// <summary>The words typed here and not sent. The conversation of the same request shows the same words.</summary>
        public readonly Draft Draft;
        public event Action<CardItem> Dismissed;
        readonly Func<string, string> send;       // saves the words; gives back why they were not saved, or null
        readonly List<Image> images = new List<Image>();
        readonly double s;
        readonly ReplyBox tb; readonly Pill sendB, gotB;
        readonly IconText errorIco; readonly Label errorText; readonly int errorY;
        readonly Rectangle bar = Rectangle.Empty; readonly int markY;

        int S(double v) { return (int)Math.Round(v * s); }

        public static Image LoadImage(string path)
        {
            try
            {
                if (path == null || !File.Exists(path)) return null;
                using (var ms = new MemoryStream(File.ReadAllBytes(path))) using (var tmp = Image.FromStream(ms)) return new Bitmap(tmp);
            }
            catch (Exception) { return null; }
        }

        /// <summary>The picture fills the box: what is too wide or too high is cut off.</summary>
        static Bitmap Filled(Image img, int w, int h)
        {
            var o = new Bitmap(w, h); double k = Math.Max(w / (double)img.Width, h / (double)img.Height); int iw = (int)Math.Ceiling(img.Width * k), ih = (int)Math.Ceiling(img.Height * k);
            using (var g = Graphics.FromImage(o)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(img, (w - iw) / 2, (h - ih) / 2, iw, ih); }
            return o;
        }

        Pill Button(string ico, string text, Color ink, Color back, string tip, string name)
        {
            var b = new Pill { Ico = ico, IconPx = S(14), Text = text, Font = Ui.F(14 * s, true), ForeColor = ink, Back = back, BackColor = Theme.Surface, AccessibleName = name };
            Ui.Tip(b, tip); Controls.Add(b);
            return b;
        }

        /// <param name="draft">the typed words, or null for a card with no reply bar</param>
        /// <param name="dpi">the screen scale (1.0 at 100 percent)</param>
        /// <param name="k">the card text size scale (1.0 at System)</param>
        /// <param name="mic">the dictation key, or null: no mic button</param>
        public CardView(CardItem item, Draft draft, double dpi, double k, PointKey mic, Func<string, string> send)
        {
            Item = item; Draft = draft; this.send = send; s = dpi * k; BackColor = Theme.Surface; ForeColor = Theme.Ink; DoubleBuffered = true;
            int w = S(340), m = S(12), iw = w - 2 * m;
            var main = Ui.F(14 * s, false); var small = Ui.F(12 * s, false);
            int y = m; bool asks = item.Kind == "question", notice = item.Kind == "notice";

            // the picture, the name and app, the state badge, the hide button
            int tw = S(56), th = S(38);
            Image img = LoadImage(item.Shot); if (img != null) images.Add(img);
            Control thumb;
            if (img != null)
            {
                var small1 = Filled(img, tw, th); images.Add(small1);
                var pb = new PictureBox { Image = small1, BackColor = Theme.Well, Cursor = Cursors.Hand, AccessibleName = "Picture of the part" };
                pb.MouseEnter += (a, b) => Zoom.Show(img, FindForm());
                pb.MouseLeave += (a, b) => Zoom.Hide();
                Ui.Tip(pb, "The spot you picked. Hover to see it larger.");
                thumb = pb;
            }
            else
            {
                var none = new Panel { BackColor = Theme.Well };
                var mark = new IconText { Ico = "pick", Dock = DockStyle.Fill, Center = true, ForeColor = Theme.Mute, IconPx = S(18) }; none.Controls.Add(mark);
                Ui.Tip(none, "No picture of this spot"); Ui.Tip(mark, "No picture of this spot");
                thumb = none;
            }
            Ui.RoundCtl(thumb, S(6));
            thumb.SetBounds(m, y, tw, th); Controls.Add(thumb);

            int right = w - m;
            if (!item.IsDone)
            {
                string tip = item.Loose ? "Hide this card. It comes back when Telic starts again." : asks ? "Hide this card. The question waits in Requests." : notice ? "Close this message" : "Close this card. The conversation stays in Requests.";
                var hide = Button("cancel", "", Theme.Mute, Theme.Ghost, tip, "Hide"); hide.IconPx = S(11); hide.Size = new Size(S(23), S(23));
                right -= hide.Width; hide.Location = new Point(right, y + (th - hide.Height) / 2); right -= S(10);
                hide.Click += (a, e) => { if (Dismissed != null) Dismissed(item); };
            }
            string badge, ico, why, who = AgentLinks.Named(item.Ai).Name; Color ink;
            if (item.IsDone) { badge = "done"; ico = "done"; ink = Theme.Accent; why = "Done: " + who + " finished this change"; }
            else if (asks) { badge = "asks"; ico = "asks"; ink = Theme.Agent; why = who + " asks you a question"; }
            else if (notice) { badge = "notice"; ico = "noPicture"; ink = Theme.Agent; why = "Notice: something Telic wants you to know"; }
            else { badge = "working"; ico = "working"; ink = Theme.Accent; why = "Working: " + who + " has this note"; }
            var state = Button(ico, badge, ink, Theme.Over(ink, 0.16, Theme.Surface), why, badge); state.Font = Ui.F(12 * s, true); state.TabStop = false; state.AccessibleRole = AccessibleRole.StaticText;
            state.Fit(S(8), S(2), iw); right -= state.Width; state.Location = new Point(right, y + (th - state.Height) / 2);

            int tx = m + tw + S(10); string name = item.Part.Length == 0 ? "Your note" : item.Part;
            var title = Ui.Lbl(name, 15 * s, true, Theme.Ink); title.AutoEllipsis = true; title.SetBounds(tx, item.App.Length > 0 ? y : y + S(9), right - S(6) - tx, S(21)); Controls.Add(title); Ui.Tip(title, name);
            if (item.App.Length > 0) { var app = Ui.Lbl(item.App, 12 * s, false, Theme.Mute); app.AutoEllipsis = true; app.SetBounds(tx, y + S(21), right - S(6) - tx, S(18)); Controls.Add(app); Ui.Tip(app, "The app the part is in"); }
            y += th + S(10);

            // your own note, under a blue bar; a question says enough by itself
            if (item.You.Length > 0 && !asks)
            {
                string you = Limits.Trim(item.You, 160);
                int h = Math.Min(S(36), TextHeight(you, small, iw - S(10)));
                var line = new Panel { BackColor = Theme.Accent, Left = m, Top = y, Width = S(3), Height = h }; Controls.Add(line);
                var yl = Ui.Lbl(you, 12 * s, false, Theme.Mute); yl.SetBounds(m + S(8), y, iw - S(8), h); Controls.Add(yl);
                Ui.Tip(yl, "Your note"); Ui.Tip(line, "Your note");
                y += h + S(10);
            }

            // the words of the AI, beside its mark; a long text scrolls
            int mx = notice ? m : m + S(27), mw = w - m - mx, full = TextHeight(item.Text, main, mw), mh = Math.Min(S(150), full);
            markY = notice ? -1 : y + S(3);
            Control words;
            if (full > mh)
            {
                words = new TextBox { Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, ScrollBars = ScrollBars.Vertical, TabStop = false, Font = main, Text = item.Text.Replace("\r\n", "\n").Replace("\n", "\r\n") };
                Ui.Field(words); words.BackColor = Theme.Surface;
            }
            else words = Ui.Lbl(item.Text, 14 * s, false, Theme.Ink);
            words.SetBounds(mx, y, mw, mh); Controls.Add(words); y += mh + S(10); if (!notice) Ui.Tip(words, who);

            if (asks && item.Choices.Count > 0)
            {
                int cx = m, rowH = 0;
                foreach (var c in item.Choices)
                {
                    string choice = c; var b = Button("", c, Theme.Accent, Theme.Over(Theme.Accent, 0.16, Theme.Surface), "Answer: " + c, "Answer " + c); b.Radius = S(14);
                    b.Fit(S(11), S(4), iw);
                    if (cx > m && cx + b.Width > w - m) { cx = m; y += rowH + S(6); rowH = 0; }
                    b.Location = new Point(cx, y); cx += b.Width + S(6); rowH = Math.Max(rowH, b.Height);
                    b.Click += (a, e) => { string bad = send(choice); if (bad != null) { Draft.Error = bad; Follow(); } };
                }
                y += rowH + S(10);
            }
            if (draft != null)
            {
                // the reply bar: the words, the mic (only when an app and a key are set), then Send, or Got it while nothing is typed
                bar = new Rectangle(m, y, iw, S(38)); int mid = y + bar.Height / 2;
                sendB = Button("send", "", Theme.Accent, Theme.Ghost, "Send your reply (Enter)", "Send"); sendB.Size = new Size(S(25), S(25)); int end = w - m - S(8), room = sendB.Width;
                if (item.IsDone)
                {
                    gotB = Button("done", "Got it", Theme.Accent, Color.Empty, "Got it: mark as seen and close the card", "Got it"); gotB.Fit(S(4), S(3), iw); room = Math.Max(room, gotB.Width);
                    gotB.Location = new Point(end - gotB.Width, mid - gotB.Height / 2); gotB.Click += (a, e) => { if (Dismissed != null) Dismissed(item); };
                }
                sendB.Location = new Point(end - sendB.Width, mid - sendB.Height / 2); sendB.Click += (a, e) => Go(); end -= room + S(6);
                if (mic != null)
                {
                    var mb = Button("mic", "", Theme.Mute, Theme.Ghost, "Dictate your reply with your dictation app. Telic presses " + mic.Text + " for it.", "Dictate"); mb.Size = new Size(S(25), S(25));
                    mb.Location = new Point(end - mb.Width, mid - mb.Height / 2); end -= mb.Width + S(6); mb.BackColor = Theme.Field; mb.Click += (a, e) => Dictate(mic);
                }
                sendB.BackColor = Theme.Field; if (gotB != null) gotB.BackColor = Theme.Field;
                tb = new ReplyBox { Font = main, BorderStyle = BorderStyle.None, BackColor = Theme.Field, ForeColor = Theme.Ink, AccessibleName = "Reply", Hint = asks ? (item.Choices.Count == 0 ? "Your answer" : "Or type an answer") : item.IsDone ? "Not right? Reply" : "Reply" };
                tb.SetBounds(m + S(31), mid - tb.PreferredHeight / 2, end - m - S(31), tb.PreferredHeight); Controls.Add(tb); Ui.Tip(tb, "Write back to " + who + ". Enter sends.");
                tb.TextChanged += (a, e) => { draft.Text = tb.Text; Buttons(); };
                tb.KeyDown += (a, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Go(); } };
                y += bar.Height + m;
                errorY = y - S(4);
                errorIco = new IconText { Ico = "failed", IconPx = S(13), ForeColor = Theme.Agent, Visible = false }; errorIco.SetBounds(m, errorY + S(1), S(14), S(16)); Controls.Add(errorIco);
                errorText = Ui.Lbl("", 12 * s, true, Theme.Agent); errorText.Visible = false; Controls.Add(errorText);
            }
            Size = new Size(w, y);
            if (draft != null) { Follow(); Buttons(); }
            Drag.Attach(this);
        }

        public static int TextHeight(string text, Font f, int width)
        {
            return TextRenderer.MeasureText(text, f, new Size(width, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Height + 4;
        }

        void Buttons() { sendB.Visible = Draft.Typed || gotB == null; sendB.Enabled = Draft.Typed; sendB.ForeColor = Draft.Typed ? Theme.Accent : Theme.Over(Theme.Accent, 0.35, Theme.Ghost); if (gotB != null) gotB.Visible = !Draft.Typed; }

        /// <summary>Show the words and the failure that the request has now: the conversation in the panel can have changed them.</summary>
        public void Follow()
        {
            if (Draft == null) return;
            if (tb.Text != Draft.Text) { tb.Text = Draft.Text; tb.Select(tb.TextLength, 0); }
            string why = Draft.Error ?? ""; if (why == errorText.Text) return;
            errorText.Text = why; errorText.Visible = errorIco.Visible = why.Length > 0;
            int x = S(12 + 18), h = why.Length == 0 ? 0 : TextHeight(why, errorText.Font, Width - x - S(12)); errorText.SetBounds(x, errorY, Width - x - S(12), h);
            Height = why.Length == 0 ? errorY + S(4) : errorY + h + S(10);
        }

        void Go() { Draft.Go(send); if (!IsDisposed) Follow(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            if (markY >= 0) RequestsForm.WorkerMark(g, Item.Ai, S(12), markY, s);
            if (bar.IsEmpty) return;
            float d = S(16); var r = new RectangleF(bar.X + 0.5f, bar.Y + 0.5f, bar.Width - 1, bar.Height - 1);
            using (var p = new GraphicsPath()) using (var b = new SolidBrush(Theme.Field)) using (var pen = new Pen(Theme.FieldEdge))
            {
                p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure();
                g.FillPath(b, p); g.DrawPath(pen, p);
            }
            IconArt.Draw(g, "reply", new RectangleF(bar.X + S(10), bar.Y + (bar.Height - S(14)) / 2f, S(14), S(14)), Theme.Ink);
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
            if (disposing) { foreach (var i in images) i.Dispose(); }
            base.Dispose(disposing);
        }

        /// <summary>The picture, for a test that moves the real pointer onto it.</summary>
        public Control PictureSpot() { foreach (Control c in Controls) if (c is PictureBox) return c; return null; }
        /// <summary>For the check: the reply field, or a button by its name.</summary>
        public Control Part(string name) { foreach (Control c in Controls) if (c.AccessibleName == name) return c; return null; }
    }

    /// <summary>A card next to a part: one CardView in a rounded window.</summary>
    class CardForm : ToolForm
    {
        public readonly CardView View;
        public CardItem Item { get { return View.Item; } }
        public Rect? StoredPx;
        public event Action<CardForm> Dismissed;

        public CardForm(CardItem item, Draft draft, double dpi, double k, PointKey mic, Func<string, string> send)
        {
            Text = "Telic card"; View = new CardView(item, draft, dpi, k, mic, send);
            BackColor = Theme.Edge; View.Location = new Point(1, 1); Controls.Add(View);   // the hairline is the form color around the card
            Action fit = () => { ClientSize = new Size(View.Width + 2, View.Height + 2); Ui.Round(this, Ui.S(12, dpi)); };
            fit(); View.SizeChanged += (a, e) => fit();
            if (draft != null) ActiveControl = View.Part("Reply");      // not a button: an Enter must not close the card
            View.Dismissed += i => { if (Dismissed != null) Dismissed(this); };
            Drag.Attach(this);
        }

        /// <summary>The person types here: the card has the keyboard, and words that are not sent.</summary>
        public bool Typing { get { return View.Draft != null && View.Draft.Typed && ContainsFocus; } }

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
}
