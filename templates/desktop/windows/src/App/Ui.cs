using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Telic
{
    /// <summary>Looks (protocol/desktop.md section 9). Blue is the person, orange is the agent and the wait. Every state has a glyph and a word.</summary>
    static class Ui
    {
        // The Okabe-Ito palette: blue and orange, never red with green. Color is the third signal after the glyph and the word.
        public static readonly Color Blue = Color.FromArgb(0, 114, 178);
        public static readonly Color Orange = Color.FromArgb(230, 159, 0);
        public static readonly Color OrangeDark = Color.FromArgb(150, 90, 0);
        public static readonly Color Ink = Color.FromArgb(24, 28, 34);
        public static readonly Color Paper = Color.FromArgb(250, 250, 248);
        public static readonly Color PaperOrange = Color.FromArgb(255, 243, 214);
        public static readonly Color PaperBlue = Color.FromArgb(224, 240, 250);

        public static Font F(double px, bool bold)
        {
            return new Font("Segoe UI", (float)px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }

        public static int S(double v, double scale) { return (int)Math.Round(v * scale); }

        public static double ScaleAtRect(Rectangle r) { return Native.ScaleAt(r.X + r.Width / 2, r.Y + r.Height / 2); }

        public static Rectangle WorkAreaAt(Point p) { return Screen.FromPoint(p).WorkingArea; }

        public static Rectangle Clamp(Rectangle r, Rectangle area)
        {
            int x = Math.Max(area.Left, Math.Min(r.X, area.Right - r.Width));
            int y = Math.Max(area.Top, Math.Min(r.Y, area.Bottom - r.Height));
            return new Rectangle(x, y, r.Width, r.Height);
        }

        public static Button Btn(string text, Color back, Color fore, double scale)
        {
            var b = new Button();
            b.Text = text; b.BackColor = back; b.ForeColor = fore; b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Blue; b.Font = F(13 * scale, true); b.UseVisualStyleBackColor = false; b.TabStop = true;
            return b;
        }

        public static Label Lbl(string text, double px, bool bold, Color fore)
        {
            var l = new Label();
            l.Text = text; l.Font = F(px, bold); l.ForeColor = fore; l.AutoSize = false; l.BackColor = Color.Transparent;
            return l;
        }
    }

    /// <summary>A borderless, top-most tool window that does not steal focus when shown (the base of the chip and the cards).</summary>
    class ToolForm : Form
    {
        public ToolForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; KeyPreview = true;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= Native.WS_EX_TOOLWINDOW; return cp; }   // out of the Alt+Tab list
        }
        public void Raise() { Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }   // NOSIZE | NOMOVE | NOACTIVATE
    }

    /// <summary>Point mode: one layered, top-most window per monitor. It captures clicks and draws the blue edge, the outlines and the pins.</summary>
    class OverlayForm : Form
    {
        readonly Controller ctl;
        readonly Rectangle bounds;
        readonly double scale;
        Point? dragStart; Rectangle dragRect;

        public OverlayForm(Controller c, Rectangle monitorPx)
        {
            ctl = c; bounds = monitorPx; scale = Ui.ScaleAtRect(monitorPx);
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; KeyPreview = true; Cursor = Cursors.Cross; Bounds = monitorPx;
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST; return cp; }
        }

        public Rectangle MonitorPx { get { return bounds; } }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Render(); Activate(); }

        public void SetClickThrough(bool on)
        {
            if (!IsHandleCreated) return;
            int ex = Native.GetExStyle(Handle);
            Native.SetExStyle(Handle, on ? ex | Native.WS_EX_TRANSPARENT : ex & ~Native.WS_EX_TRANSPARENT);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { e.Handled = true; ctl.EndPoint("Esc"); return; }
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { dragStart = Cursor.Position; dragRect = Rectangle.Empty; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragStart == null) return;
            var a = dragStart.Value; var b = Cursor.Position;
            dragRect = Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
            Render();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragStart == null) return;
            var a = dragStart.Value; var b = Cursor.Position; dragStart = null;
            var r = Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
            dragRect = Rectangle.Empty;
            bool shift = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;
            double move = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)) / scale;   // points
            if (move >= 5) ctl.PickFrame(r, shift); else ctl.PickAt(b, shift);
        }

        public void Render()
        {
            if (!IsHandleCreated || bounds.Width <= 0) return;
            using (var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.FromArgb(10, 0, 114, 178));   // a faint blue: it catches the click, and shows that point mode is on
                using (var edge = new Pen(Ui.Blue, (float)(4 * scale))) g.DrawRectangle(edge, 2, 2, bounds.Width - 5, bounds.Height - 5);
                if (ReferenceEquals(this, ctl.HintOverlay)) DrawHint(g);
                int n = 0;
                foreach (var p in ctl.PickedParts)
                {
                    n++;
                    var r = new Rectangle((int)p.Px.X - bounds.X, (int)p.Px.Y - bounds.Y, (int)p.Px.W, (int)p.Px.H);
                    if (!r.IntersectsWith(new Rectangle(0, 0, bounds.Width, bounds.Height))) continue;
                    DrawOutline(g, r, n);
                }
                if (!dragRect.IsEmpty)
                {
                    var r = new Rectangle(dragRect.X - bounds.X, dragRect.Y - bounds.Y, dragRect.Width, dragRect.Height);
                    using (var br = new SolidBrush(Color.FromArgb(40, 0, 114, 178))) g.FillRectangle(br, r);
                    using (var pen = new Pen(Ui.Blue, (float)(2 * scale))) { pen.DashStyle = DashStyle.Dash; g.DrawRectangle(pen, r); }
                }
                Native.Present(Handle, bmp, bounds.X, bounds.Y);
            }
        }

        void DrawOutline(Graphics g, Rectangle r, int number)
        {
            using (var fill = new SolidBrush(Color.FromArgb(30, 0, 114, 178))) g.FillRectangle(fill, r);
            using (var pen = new Pen(Ui.Blue, (float)(2.5 * scale))) { pen.DashStyle = DashStyle.Dash; g.DrawRectangle(pen, r); }
            int d = Ui.S(22, scale);
            var pin = new Rectangle(Math.Max(0, r.X - d / 2), Math.Max(0, r.Y - d / 2), d, d);
            using (var b = new SolidBrush(Ui.Blue)) g.FillEllipse(b, pin);
            using (var pen = new Pen(Color.White, (float)(1.5 * scale))) g.DrawEllipse(pen, pin);
            using (var f = Ui.F(12 * scale, true))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(number.ToString(), f, Brushes.White, pin, sf);
        }

        void DrawHint(Graphics g)
        {
            string text = "\u25D0 POINT    Click: one part   Drag: a frame   Shift: add   Esc: leave";
            using (var f = Ui.F(14 * scale, true))
            {
                var size = g.MeasureString(text, f);
                var r = new Rectangle((int)((bounds.Width - size.Width) / 2) - Ui.S(14, scale), Ui.S(18, scale), (int)size.Width + Ui.S(28, scale), (int)size.Height + Ui.S(14, scale));
                using (var b = new SolidBrush(Ui.Blue)) g.FillRectangle(b, r);
                g.DrawString(text, f, Brushes.White, r.X + Ui.S(14, scale), r.Y + Ui.S(7, scale));
            }
        }
    }

    /// <summary>The comment box: the words, Send, Cancel. Ctrl+Enter sends.</summary>
    class CommentForm : Form
    {
        public event Action<string> SendRequested;
        public event Action Cancelled;
        readonly TextBox tb; readonly Label head, err;

        public CommentForm(double scale)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; KeyPreview = true; BackColor = Ui.Blue;
            int w = Ui.S(380, scale), pad = Ui.S(3, scale);
            Size = new Size(w, Ui.S(220, scale));
            var body = new Panel { BackColor = Ui.Paper, Location = new Point(pad, pad), Size = new Size(w - 2 * pad, Height - 2 * pad) };
            Controls.Add(body);
            int m = Ui.S(10, scale), iw = body.Width - 2 * m;
            head = Ui.Lbl("\u25D0 POINT", 13 * scale, true, Ui.Blue); head.SetBounds(m, m, iw, Ui.S(36, scale));
            tb = new TextBox { Multiline = true, Font = Ui.F(14 * scale, false), BorderStyle = BorderStyle.FixedSingle, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true };
            tb.SetBounds(m, m + Ui.S(40, scale), iw, Ui.S(80, scale));
            err = Ui.Lbl("", 12 * scale, true, Ui.OrangeDark); err.SetBounds(m, m + Ui.S(124, scale), iw, Ui.S(34, scale));
            var send = Ui.Btn("\u2714 Send  (Ctrl+Enter)", Ui.Blue, Color.White, scale); send.SetBounds(m, body.Height - Ui.S(44, scale), Ui.S(210, scale), Ui.S(34, scale));
            var cancel = Ui.Btn("Cancel", Ui.Paper, Ui.Blue, scale); cancel.SetBounds(m + Ui.S(220, scale), body.Height - Ui.S(44, scale), Ui.S(110, scale), Ui.S(34, scale));
            body.Controls.AddRange(new Control[] { head, tb, err, send, cancel });
            send.Click += (s, e) => DoSend();
            cancel.Click += (s, e) => { if (Cancelled != null) Cancelled(); };
            tb.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && e.Control) { e.SuppressKeyPress = true; DoSend(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; if (Cancelled != null) Cancelled(); }
            };
        }

        void DoSend() { if (SendRequested != null) SendRequested(tb.Text); }
        public string Words { get { return tb.Text; } }
        public void SetHead(string text) { head.Text = text; }
        public void ShowError(string reason) { err.Text = "\u2716 " + reason; }
        public void ClearError() { err.Text = ""; }
        public void FocusWords() { tb.Focus(); }

        public void PlaceNear(Rectangle partPx)
        {
            var area = Ui.WorkAreaAt(new Point(partPx.X + partPx.Width / 2, partPx.Y + partPx.Height / 2));
            var r = new Rectangle(partPx.Right + 12, partPx.Y, Width, Height);
            if (r.Right > area.Right) r.X = partPx.X - Width - 12;
            if (r.X < area.Left) { r.X = partPx.X; r.Y = partPx.Bottom + 12; }
            Bounds = Ui.Clamp(r, area);
        }
    }

    /// <summary>The chip: glyph, word, count, seconds. Orange while the notes wait. Click it for the list.</summary>
    class ChipForm : ToolForm
    {
        public event Action Clicked;
        readonly Label l;
        readonly ToolTip tips = new ToolTip();
        double scale;
        public ChipForm()
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            scale = Ui.ScaleAtRect(area);
            l = Ui.Lbl("", 14 * scale, true, Ui.Ink); l.TextAlign = ContentAlignment.MiddleCenter; l.Dock = DockStyle.Fill; l.Cursor = Cursors.Hand;
            Controls.Add(l);
            l.Click += (s, e) => { if (Clicked != null) Clicked(); };
            Size = new Size(Ui.S(300, scale), Ui.S(36, scale));
            Location = new Point(area.Right - Width - Ui.S(16, scale), area.Bottom - Height - Ui.S(16, scale));
        }
        public void Set(string text, bool orange, string tip)
        {
            l.Text = text; BackColor = orange ? Ui.Orange : Ui.PaperBlue; l.ForeColor = Ui.Ink;
            tips.SetToolTip(l, tip);
            using (var g = CreateGraphics())
            {
                var w = (int)g.MeasureString(text, l.Font).Width + Ui.S(32, scale);
                Width = Math.Max(Ui.S(200, scale), w);
            }
            var area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Right - Width - Ui.S(16, scale), area.Bottom - Height - Ui.S(16, scale));
            if (!Visible) Show(); else Raise();
        }
    }

    /// <summary>A card next to a part: an agent message, a question, or a DONE row.</summary>
    class CardForm : ToolForm
    {
        public string Key;                 // the id kept in app-state.json
        public string Surface, NoteId;
        public string PartSelector; public Rect? StoredPx;
        public event Action<CardForm> Dismissed;
        public event Action<CardForm, string> Replied;     // a reply to an agent message
        public event Action<CardForm, string> Answered;    // an answer to a question
        readonly double scale;

        /// <param name="kind">agent, question or done</param>
        public CardForm(string kind, string partName, string text, IList<string> choices, double scale)
        {
            this.scale = scale;
            bool blue = kind == "done";
            BackColor = blue ? Ui.Blue : Ui.Orange;
            int w = Ui.S(340, scale), pad = Ui.S(3, scale), m = Ui.S(10, scale);
            var body = new Panel { BackColor = blue ? Ui.PaperBlue : Ui.PaperOrange, Location = new Point(pad, pad) };
            Controls.Add(body);
            string glyph = kind == "agent" ? "\u2733 CLAUDE" : kind == "question" ? "? QUESTION" : kind == "notice" ? "\u2716 NOTICE" : "\u2714 DONE";
            var head = Ui.Lbl(glyph + "   " + partName, 13 * scale, true, blue ? Ui.Blue : Ui.OrangeDark);
            int iw = w - 2 * pad - 2 * m, y = m;
            head.SetBounds(m, y, iw, Ui.S(24, scale)); body.Controls.Add(head); y += Ui.S(28, scale);
            var msg = Ui.Lbl(text, 14 * scale, false, Ui.Ink);
            int lines = Math.Min(8, Math.Max(2, text.Length / 36 + 1 + text.Split('\n').Length - 1));
            msg.SetBounds(m, y, iw, Ui.S(19, scale) * lines); body.Controls.Add(msg); y += msg.Height + m;
            if (kind == "question")
            {
                int bx = m;
                foreach (var c in choices)
                {
                    var b = Ui.Btn(c, Ui.PaperOrange, Ui.Ink, scale); b.FlatAppearance.BorderColor = Ui.Orange;
                    string choice = c;
                    b.SetBounds(m, y, iw, Ui.S(32, scale)); y += Ui.S(36, scale); body.Controls.Add(b);
                    b.Click += (s, e) => { if (Answered != null) Answered(this, choice); };
                }
                var tb = new TextBox { Font = Ui.F(14 * scale, false) }; tb.SetBounds(m, y, iw - Ui.S(80, scale), Ui.S(28, scale));
                var ok = Ui.Btn("Answer", Ui.Orange, Ui.Ink, scale); ok.FlatAppearance.BorderColor = Ui.Orange; ok.SetBounds(m + iw - Ui.S(74, scale), y, Ui.S(74, scale), Ui.S(28, scale));
                body.Controls.Add(tb); body.Controls.Add(ok); y += Ui.S(36, scale);
                ok.Click += (s, e) => { if (tb.Text.Trim().Length > 0 && Answered != null) Answered(this, tb.Text); };
                tb.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (tb.Text.Trim().Length > 0 && Answered != null) Answered(this, tb.Text); } };
            }
            else if (kind == "agent")
            {
                var tb = new TextBox { Font = Ui.F(14 * scale, false) }; tb.SetBounds(m, y, iw - Ui.S(80, scale), Ui.S(28, scale));
                var ok = Ui.Btn("Reply", Ui.Blue, Color.White, scale); ok.SetBounds(m + iw - Ui.S(74, scale), y, Ui.S(74, scale), Ui.S(28, scale));
                body.Controls.Add(tb); body.Controls.Add(ok); y += Ui.S(36, scale);
                ok.Click += (s, e) => { if (tb.Text.Trim().Length > 0 && Replied != null) Replied(this, tb.Text); };
                tb.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (tb.Text.Trim().Length > 0 && Replied != null) Replied(this, tb.Text); } };
            }
            if (kind != "question")
            {
                var close = Ui.Btn(kind == "done" ? "\u2714 Got it" : "Close", Ui.Paper, Ui.Blue, scale);
                close.SetBounds(m, y, Ui.S(110, scale), Ui.S(30, scale)); body.Controls.Add(close); y += Ui.S(36, scale);
                close.Click += (s, e) => { if (Dismissed != null) Dismissed(this); };
            }
            body.Size = new Size(w - 2 * pad, y + m);
            Size = new Size(w, body.Height + 2 * pad);
        }

        public void PlaceNear(Rectangle partPx, IList<CardForm> others)
        {
            var area = Ui.WorkAreaAt(new Point(partPx.X + partPx.Width / 2, partPx.Y + partPx.Height / 2));
            var r = new Rectangle(partPx.Right + 12, partPx.Y, Width, Height);
            if (r.Right > area.Right) r.X = partPx.X - Width - 12;
            if (r.X < area.Left) { r.X = partPx.X; r.Y = partPx.Bottom + 12; }
            r = Ui.Clamp(r, area);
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

    /// <summary>The notes list: edit the words, delete one, delete all, send now.</summary>
    class ListForm : Form
    {
        public class Row { public string Surface, NoteId, Label, Words; }
        public event Action<Row, string> EditedWords;
        public event Action<Row> DeletedOne;
        public event Action DeletedAll;
        public event Action SendNow;
        readonly ListBox box; readonly TextBox tb; List<Row> rows = new List<Row>();

        public ListForm(double scale)
        {
            Text = "Telic notes"; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedToolWindow; BackColor = Ui.Paper;
            ClientSize = new Size(Ui.S(520, scale), Ui.S(340, scale));
            int m = Ui.S(10, scale), iw = ClientSize.Width - 2 * m;
            box = new ListBox { Font = Ui.F(13 * scale, false), IntegralHeight = false }; box.SetBounds(m, m, iw, Ui.S(170, scale));
            tb = new TextBox { Multiline = true, Font = Ui.F(14 * scale, false), ScrollBars = ScrollBars.Vertical }; tb.SetBounds(m, m + Ui.S(178, scale), iw, Ui.S(70, scale));
            int y = m + Ui.S(256, scale), bw = (iw - 3 * m) / 4, bh = Ui.S(34, scale);
            var save = Ui.Btn("Save words", Ui.Blue, Color.White, scale); save.SetBounds(m, y, bw, bh);
            var del = Ui.Btn("Delete", Ui.Paper, Ui.Blue, scale); del.SetBounds(m + (bw + m), y, bw, bh);
            var all = Ui.Btn("Delete all", Ui.Paper, Ui.Blue, scale); all.SetBounds(m + 2 * (bw + m), y, bw, bh);
            var now = Ui.Btn("\u25D0 Send now", Ui.Orange, Ui.Ink, scale); now.FlatAppearance.BorderColor = Ui.Orange; now.SetBounds(m + 3 * (bw + m), y, bw, bh);
            Controls.AddRange(new Control[] { box, tb, save, del, all, now });
            box.SelectedIndexChanged += (s, e) => { var r = Current(); tb.Text = r == null ? "" : r.Words; };
            save.Click += (s, e) => { var r = Current(); if (r != null && EditedWords != null) EditedWords(r, tb.Text); };
            del.Click += (s, e) => { var r = Current(); if (r != null && DeletedOne != null) DeletedOne(r); };
            all.Click += (s, e) => { if (DeletedAll != null) DeletedAll(); };
            now.Click += (s, e) => { if (SendNow != null) SendNow(); };
        }

        Row Current() { return box.SelectedIndex >= 0 && box.SelectedIndex < rows.Count ? rows[box.SelectedIndex] : null; }

        public void SetRows(List<Row> r)
        {
            int sel = box.SelectedIndex; rows = r;
            box.Items.Clear();
            foreach (var x in r) box.Items.Add(x.Label);
            if (sel >= 0 && sel < r.Count) box.SelectedIndex = sel;
        }
    }
}
