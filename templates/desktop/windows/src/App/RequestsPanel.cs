using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Telic
{
    /// <summary>How each state and each tab looks: an icon, a word, a color, and what it means. The words are the ones of the Mac and of the Telic pages.</summary>
    class StateLook
    {
        public string Ico, Word, Tip; public Color Color;
        StateLook(string ico, string word, Color color, string tip) { Ico = ico; Word = word; Color = color; Tip = tip; }

        public static StateLook Of(RequestState s)
        {
            switch (s)
            {
                case RequestState.Waiting: return new StateLook("waiting", "Waiting", Theme.Agent, "Not sent yet. It goes when the wait ends, or press Send.");
                case RequestState.Held: return new StateLook("failed", "Not sent", Theme.Agent, "The send did not work. Press Send to try again.");
                case RequestState.Asks: return new StateLook("asks", "Asks you", Theme.Agent, "Claude needs your answer");
                case RequestState.Answered: return new StateLook("reply", "Answered", Theme.Accent, "Claude answered your last reply and did not change its result");
                case RequestState.Done: return new StateLook("done", "Done", Theme.Accent, "The change is made");
                case RequestState.Failed: return new StateLook("failed", "Failed", Theme.Agent, "It did not work. Reply to try again.");
                case RequestState.Dropped: return new StateLook("cancel", "Dropped", Theme.Mute, "This change was stopped");
                default: return new StateLook("working", "With Claude", Theme.Accent, "Claude has it");
            }
        }

        /// <summary>The look of its state, with the name of the AI that has it.</summary>
        public static StateLook Of(Request r)
        {
            var l = Of(r.State); if (r.Ai == "claude") return l;
            string n = AgentLinks.Named(r.Ai).Name; l.Word = l.Word.Replace("Claude", n); l.Tip = l.Tip.Replace("Claude", n);
            return l;
        }

        public static StateLook Of(RequestTab t)
        {
            switch (t)
            {
                case RequestTab.Needs: return new StateLook("asks", "For you", Theme.Accent, "A question for you, or a new reply");
                case RequestTab.Waiting: return new StateLook("waiting", "Waiting", Theme.Accent, "Not sent yet: what you can send");
                case RequestTab.Working: return new StateLook("working", "Working", Theme.Accent, "An AI works on these");
                case RequestTab.Finished: return new StateLook("done", "Finished", Theme.Accent, "Done, failed or dropped");
                case RequestTab.Cleared: return new StateLook("archive", "Cleared", Theme.Accent, "Older conversations. Open one to read it or to go on.");
                default: return new StateLook("notes", "All", Theme.Accent, "Every open request");
            }
        }
    }

    /// <summary>
    /// The words typed on one request and not sent, and why the last ones were not saved. Its card and its conversation share it,
    /// so a half-typed reply never moves to another request.
    /// </summary>
    class Draft
    {
        public string Text = "", Error;
        public bool Typed { get { return Text.Trim().Length > 0; } }
        /// <summary>Send the words. The field is free at once; words that were not saved come back with the reason.</summary>
        public void Go(Func<string, string> send)
        {
            if (!Typed) return;
            string t = Text; Text = ""; Error = null;
            string why = send(t.Trim());
            if (why != null) { Text = t; Error = why; }
        }
    }

    /// <summary>A one-line reply field. A pasted text keeps all its lines, as one line, and Ctrl+Backspace deletes a word.</summary>
    class ReplyBox : TextBox
    {
        string hint = ""; bool empty = true;
        /// <summary>The words in the empty field. Windows draws its own hint in a gray that is too dark to read on a dark field.</summary>
        public string Hint { get { return hint; } set { if (hint != value) { hint = value; Invalidate(); } } }
        protected override void OnTextChanged(EventArgs e) { if (empty != (TextLength == 0)) { empty = !empty; Invalidate(); } base.OnTextChanged(e); }
        void DrawHint(Graphics g) { TextRenderer.DrawText(g, hint, Font, ClientRectangle, Theme.Mute, BackColor, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0302)      // WM_PASTE: Windows itself keeps only the first line
            {
                string s = null; try { s = Clipboard.GetText(); } catch (Exception) { }
                if (!string.IsNullOrEmpty(s)) SelectedText = string.Join(" ", s.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
                return;
            }
            base.WndProc(ref m);
            if ((m.Msg != 0x000F && m.Msg != 0x0318) || TextLength > 0 || hint.Length == 0) return;      // the message first: TextLength is a message too
            if (m.Msg == 0x000F) using (var g = CreateGraphics()) DrawHint(g);       // WM_PAINT
            else using (var g = Graphics.FromHdc(m.WParam)) DrawHint(g);              // WM_PRINTCLIENT: a picture of the field
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (base.ProcessCmdKey(ref m, k)) return true;       // the panel looks at the key first
            if (k != (Keys.Control | Keys.Back)) return false;
            if (SelectionLength == 0)
            {
                int end = SelectionStart, at = end;
                while (at > 0 && Text[at - 1] == ' ') at--;
                while (at > 0 && Text[at - 1] != ' ') at--;
                Select(at, end - at);
            }
            SelectedText = "";
            return true;
        }
    }

    /// <summary>
    /// The one Requests panel (layout A of the Mac): the list with its tabs, or one conversation in the same place. It has one size.
    /// It draws itself, and keeps a list of the places that a person can press, each with its hover text and its name for a screen reader.
    /// The Controller does the work; RequestBook holds the rules.
    /// </summary>
    class RequestsForm : ToolForm
    {
        const double W = 392, RowH = 56, FootH = 50;
        readonly double H;                   // 520 points, or less on a low screen

        class Spot { public string Key, Label, Tip; public Rectangle R; public Action Act; public Action<bool> Hover; public AccessibleRole Role = AccessibleRole.PushButton; public AccessibleStates State; }

        readonly Controller ctl; readonly double scale;
        readonly Font title, name, normal, plain, strong, small, tiny, badge, tab, word;
        readonly ReplyBox field;
        List<Spot> head = new List<Spot>(), body = new List<Spot>(), foot = new List<Spot>();
        string focus, over, down;            // the keys of the spots that Tab is on, that the pointer is on, and that the press began on
        bool dirty = true, typed;           // typed: the field had words since the conversation opened, or since the last send
        int listScroll, talkScroll, top, bottom, content;      // top and bottom: the window of the list or of the talk, in pixels
        Image thumb; string thumbPath;

        public RequestTab Tab = RequestTab.All;
        public HashSet<string> Picked = new HashSet<string>();
        public string RowCursor;             // the row that the arrow keys are on
        public string PanelError;
        public string OpenId { get; private set; }
        List<Request> requests = new List<Request>(); List<TalkLine> talk = new List<TalkLine>(); Question question; string undo, notice; bool held; int minute;

        public RequestsForm(Controller c, double scale, int room)
        {
            ctl = c; this.scale = scale; H = Math.Min(520, Math.Floor(room / scale));
            Text = "Telic requests"; AccessibleName = "Requests"; DoubleBuffered = true; ClientSize = new Size(S(W), S(H));
            title = Ui.F(16 * scale, true); name = Ui.F(14.5 * scale, true); normal = Ui.F(13.5 * scale, false); strong = Ui.F(13.5 * scale, true); plain = new Font("Segoe UI Semibold", (float)(13.5 * scale), FontStyle.Regular, GraphicsUnit.Pixel); small = Ui.F(12 * scale, false);
            tiny = Ui.F(11.5 * scale, false); badge = Ui.F(11 * scale, true); tab = Ui.F(12 * scale, true); word = Ui.F(13 * scale, true);
            field = new ReplyBox { BorderStyle = BorderStyle.None, Font = normal, Visible = false, AccessibleName = "Reply" };
            field.TextChanged += (s, e) => { typed |= field.TextLength > 0; var d = CurrentDraft; if (d != null && d.Text != field.Text) { d.Text = field.Text; Redraw(); } };
            field.GotFocus += (s, e) => { focus = null; Redraw(); }; field.LostFocus += (s, e) => Redraw();
            Ui.Tip(field, "Enter sends your reply");
            Controls.Add(field);
            Retheme();
            Ui.Round(this, S(14)); Drag.Attach(this);
        }

        public void Retheme() { BackColor = Theme.Surface; field.BackColor = Theme.Field; field.ForeColor = Theme.Ink; Redraw(); }

        protected override bool ShowWithoutActivation { get { return ctl.Quiet; } }

        // ---- what it shows ----
        public Request Current { get { return OpenId == null ? null : requests.Find(r => r.Id == OpenId); } }
        Draft CurrentDraft { get { return OpenId == null ? null : ctl.DraftOf(OpenId); } }
        public RequestList List { get { return new RequestList(requests, Tab, Picked); } }
        public bool FieldHasKeyboard { get { return field.Focused; } }
        public string FocusKey { get { return focus; } }
        public string FieldText { get { return field.Text; } }

        public void Redraw() { dirty = true; Invalidate(); }

        /// <summary>Take what the book says now. Nothing is drawn again when nothing changed, so an open panel is quiet.</summary>
        public void Follow(DateTime now)
        {
            var b = ctl.Book; bool changed = false;
            if (OpenId != null && b.Find(OpenId) == null) Open(null);
            if (Visible && OpenId != null)
            {
                b.MarkRead(OpenId);                                 // the replies on show count as read
                var r = b.Find(OpenId); var t = b.Talk(r, now); var q = b.OpenQuestion(r);
                if (t.Count != talk.Count || !t.Zip(talk, (x, y) => x.Same(y)).All(x => x)) { talk = t; talkScroll = int.MaxValue; changed = true; }
                if ((q == null) != (question == null) || (q != null && q.Id != question.Id)) { question = q; talkScroll = int.MaxValue; changed = true; }
                string why = b.Unreadable(r); if (why != null && why != PanelError) { PanelError = why; changed = true; }
                string shot = ctl.ShotOf(r);
                if (shot != thumbPath) { thumbPath = shot; if (thumb != null) thumb.Dispose(); thumb = CardView.LoadImage(shot); changed = true; }
            }
            if (b.Requests.Count != requests.Count || !b.Requests.Zip(requests, (x, y) => x.Same(y)).All(x => x)) changed = true;
            requests = b.Requests;
            changed |= Picked.RemoveWhere(id => b.Find(id) == null) > 0;
            string u = b.Undo == null ? null : b.Undo.Text; int m = (int)(now.Ticks / TimeSpan.TicksPerMinute);
            if (u != undo || b.Notice != notice || b.Held != held || m != minute) { undo = u; notice = b.Notice; held = b.Held; minute = m; changed = true; }
            SyncField();
            if (changed) Redraw();
        }

        /// <summary>Show one conversation, or the list (null). The words that were typed stay with their own request.</summary>
        public void Open(string id)
        {
            Zoom.Hide();
            OpenId = id; talk = new List<TalkLine>(); question = null; talkScroll = int.MaxValue; focus = null; down = null; if (id != null) field.Text = ctl.DraftOf(id).Text; typed = id != null && field.TextLength > 0;
            if (id != null && RowCursor != null) RowCursor = id;    // only a person who uses the keys sees the frame around a row
            requests = ctl.Book.Requests;
            SyncField(); FocusBest(); Redraw();
        }

        public void FocusBest() { if (field.Visible) field.Focus(); else { ActiveControl = null; Focus(); } }

        /// <summary>The field shows the words of the request on show, and only then.</summary>
        public void SyncField()
        {
            var r = Current; bool show = r != null && !r.Queued;
            if (show)
            {
                string t = CurrentDraft.Text; if (field.Text != t) { field.Text = t; field.Select(t.Length, 0); }
                int right = 351 - (ctl.MicKey() == null ? 0 : 32) - 6;
                field.SetBounds(S(21), S(H - 10 - 18) - field.Height / 2, S(right - 21), field.Height);
                field.Hint = Hint(r);
            }
            if (field.Visible == show) return;
            field.Visible = show; if (!show) FocusBest();
        }

        string Hint(Request r)
        {
            switch (r.State)
            {
                case RequestState.Asks: return question != null && question.Choices.Count > 0 ? "Or type an answer" : "Type your answer";
                case RequestState.Done: case RequestState.Answered: return "Not right? Reply";
                case RequestState.Failed: case RequestState.Dropped: return "Reply to try again";
                default: return "Reply";
            }
        }

        /// <summary>The rows of the list that are inside its window now. A row that is scrolled out was not seen.</summary>
        public List<string> VisibleRows()
        {
            Ensure();
            return List.Rows.Where((r, i) => Sight.Visible(i * RowH - listScroll / scale, (i + 1) * RowH - listScroll / scale, (bottom - top) / scale)).Select(r => r.Id).ToList();
        }

        /// <summary>The person can see the panel: nothing lies on its middle, and the screen is not locked.</summary>
        public bool OnTop()
        {
            var mid = new Native.POINT(Left + Width / 2, Top + Height / 2);
            return Native.GetForegroundWindow() != IntPtr.Zero && Native.GetAncestor(Native.WindowFromPoint(mid), 2) == Handle;
        }

        public void SetTab(RequestTab t) { Tab = t; Picked.Clear(); RowCursor = null; listScroll = 0; Redraw(); }

        // ---- the keys ----
        /// <summary>The keys of the panel: the ones of the Mac, with Ctrl in place of Command. Tab goes to each button, so none needs the pointer.</summary>
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            string was = Here;
            if (PanelKey(k)) { Redraw(); if (Here != was) Say(); return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        /// <summary>The key of the spot that the keyboard is on: a button after Tab, a row after the arrow keys.</summary>
        string Here { get { return field.Focused ? null : focus ?? (RowCursor == null || OpenId != null ? null : "row:" + RowCursor); } }
        /// <summary>Tell a screen reader where the keyboard is now.</summary>
        void Say() { if (Here == null || !IsHandleCreated) return; Ensure(); int i = All.ToList().FindIndex(s => s.Key == Here); if (i >= 0) AccessibilityNotifyClients(AccessibleEvents.Focus, i); }

        bool PanelKey(Keys k)
        {
            var code = k & Keys.KeyCode; var mods = k & Keys.Modifiers; bool ctrl = mods == Keys.Control, plain = mods == Keys.None;
            if (plain && code == Keys.Escape) { ctl.PanelEscape(); return true; }
            if (code == Keys.Tab && (plain || mods == Keys.Shift)) { RowCursor = null; NextSpot(plain ? 1 : -1); return true; }
            if (plain && focus != null && (code == Keys.Enter || code == Keys.Space)) { var s = All.FirstOrDefault(x => x.Key == focus); if (s != null && s.Act != null) { s.Act(); return true; } }
            if (plain && (code == Keys.PageDown || code == Keys.PageUp)) { ScrollBy((bottom - top) * (code == Keys.PageDown ? 1 : -1)); return true; }
            var r = Current; var l = List;
            if (r != null)                                          // one conversation
            {
                if (plain && code == Keys.Enter && field.Focused) { Go(); return true; }
                if (!ctrl) return false;
                if (code == Keys.K && !r.Cleared && r.State.Finished()) ctl.ClearRequests(new[] { r.Id });
                else if (code == Keys.B && r.Cleared) ctl.BringBack(new[] { r.Id });
                else if (code == Keys.Enter && r.Queued) ctl.SendNow(new[] { r.Id });
                else if (code == Keys.E && r.Queued) ctl.EditNote(r);
                else if (code == Keys.Back && !typed) ctl.DeleteRequests(new[] { r.Id });      // after words in the field, the key deletes words only: one press too many must not delete the request
                else return false;
                return true;
            }
            if (ctrl)
            {
                if (code == Keys.A) PickAll(l);
                else if (code == Keys.Z && undo != null) ctl.UndoLast();
                else if (code == Keys.Enter) { var go = l.Picked.Count == 0 ? l.Waiting : l.Sendable; if (go.Count > 0) ctl.SendNow(l.Picked.Count == 0 ? null : Ids(go)); }
                else if (code == Keys.K) ctl.ClearRequests(Ids(l.Picked.Count == 0 ? l.Finished : l.Clearable));
                else if (code == Keys.B) ctl.BringBack(Ids(l.Restorable));
                else return false;
                return true;
            }
            if (!plain) return false;
            int at = l.Rows.FindIndex(x => x.Id == RowCursor), n = l.Rows.Count;
            switch (code)
            {
                case Keys.Down: MoveTo(l, at + 1); return true;
                case Keys.Up: MoveTo(l, (at < 0 ? n : at) - 1); return true;
                case Keys.Left: case Keys.Right:
                    int i = (int)Tab + (code == Keys.Right ? 1 : -1);
                    if (i >= 0 && i < RequestList.Tabs.Length) SetTab((RequestTab)i);
                    return true;
                case Keys.Space: if (at < 0) return false; Toggle(RowCursor); return true;
                case Keys.Enter: if (at < 0) return false; ctl.OpenTalk(RowCursor); return true;
                case Keys.Back: case Keys.Delete: if (l.Picked.Count == 0) return false; ctl.DeleteRequests(Ids(l.Picked)); return true;
            }
            return false;
        }

        static string[] Ids(List<Request> l) { return l.Select(r => r.Id).ToArray(); }
        void PickAll(RequestList l) { Picked = l.All == true ? new HashSet<string>() : new HashSet<string>(Ids(l.Rows)); Redraw(); }
        void Toggle(string id) { if (!Picked.Remove(id)) Picked.Add(id); Redraw(); }

        void MoveTo(RequestList l, int i)
        {
            if (l.Rows.Count == 0) { RowCursor = null; return; }
            i = Math.Max(0, Math.Min(i, l.Rows.Count - 1)); RowCursor = l.Rows[i].Id; focus = null; ShowRow(i);
        }
        void ShowRow(int i) { Ensure(); listScroll = Math.Max(Math.Min(listScroll, i * S(RowH)), (i + 1) * S(RowH) - (bottom - top)); }

        /// <summary>Tab and Shift+Tab: the next button, or the reply field.</summary>
        void NextSpot(int step)
        {
            Ensure();
            var keys = All.Where(s => s.Act != null).Select(s => s.Key).ToList(); if (field.Visible) keys.Add("field");
            if (keys.Count == 0) return;
            int at = keys.IndexOf(field.Focused ? "field" : focus ?? ""); at = at < 0 ? (step > 0 ? 0 : keys.Count - 1) : (at + step + keys.Count) % keys.Count;
            if (keys[at] == "field") { focus = null; field.Focus(); field.SelectAll(); return; }
            ActiveControl = null; Focus(); focus = keys[at];
            if (focus.StartsWith("row:") || focus.StartsWith("pick:")) ShowRow(List.Rows.FindIndex(r => focus.EndsWith(":" + r.Id)));
            if (focus.StartsWith("choice:")) talkScroll = int.MaxValue;
        }

        void Go()
        {
            string id = OpenId; ctl.DraftOf(id).Go(t => ctl.ReplyTo(id, t));
            SyncField(); typed = field.TextLength > 0; FocusBest(); Redraw();
        }

        // ---- the pointer ----
        IEnumerable<Spot> All { get { return head.Concat(body).Concat(foot); } }
        /// <summary>The list and the talk lie under the head and the foot: only what is inside their window can be pressed.</summary>
        Spot At(Point p) { return (p.Y >= top && p.Y < bottom ? body : head.Concat(foot)).FirstOrDefault(s => s.R.Contains(p)); }

        protected override void OnMouseDown(MouseEventArgs e) { var s = At(e.Location); down = s == null || e.Button != MouseButtons.Left ? null : s.Key; focus = null; base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool drag = Drag.Dragging; base.OnMouseUp(e);
            var s = At(e.Location); string k = down; down = null;
            if (!drag && s != null && s.Key == k && s.Act != null) { s.Act(); Redraw(); }
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Over(At(e.Location)); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Over(null); }
        void Over(Spot s)
        {
            string k = s == null ? null : s.Key; if (k == over) return;
            var was = All.FirstOrDefault(x => x.Key == over); over = k;
            Ui.Tip(this, null); if (s != null) Ui.Tip(this, s.Tip);
            if (was != null && was.Hover != null) was.Hover(false);
            if (s != null && s.Hover != null) s.Hover(true);
        }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); ScrollBy(-e.Delta * S(RowH) / 120); }
        void ScrollBy(int px) { Ensure(); if (OpenId == null) listScroll += px; else talkScroll += px; Redraw(); }

        /// <summary>For the check: where a spot is, or an empty box.</summary>
        public Rectangle SpotBox(string key) { Ensure(); var s = All.FirstOrDefault(x => x.Key == key); return s == null ? Rectangle.Empty : s.R; }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; ctl.CloseRequests(); }      // Alt+F4 hides it, as Esc does
            base.OnFormClosing(e);
        }

        // ---- the drawing ----
        int S(double v) { return Ui.S(v, scale); }
        Rectangle Box(double x, double y, double w, double h) { return new Rectangle(S(x), S(y), S(w), S(h)); }

        const TextFormatFlags One = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        const TextFormatFlags Many = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        static int Wide(Graphics g, string s, Font f) { return TextRenderer.MeasureText(g, s, f, new Size(int.MaxValue, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width; }
        static Size Tall(Graphics g, string s, Font f, int width) { return TextRenderer.MeasureText(g, s, f, new Size(width, int.MaxValue), Many); }

        public static GraphicsPath Rounded(RectangleF r, float tl, float tr, float br, float bl)
        {
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, 2 * tl, 2 * tl, 180, 90); p.AddArc(r.Right - 2 * tr, r.Y, 2 * tr, 2 * tr, 270, 90);
            p.AddArc(r.Right - 2 * br, r.Bottom - 2 * br, 2 * br, 2 * br, 0, 90); p.AddArc(r.X, r.Bottom - 2 * bl, 2 * bl, 2 * bl, 90, 90); p.CloseFigure();
            return p;
        }
        void Fill(Graphics g, Rectangle r, double radius, Color c) { float q = (float)(radius * scale); using (var p = Rounded(r, q, q, q, q)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }
        void Line(Graphics g, Rectangle r, double radius, Color c, double w)
        {
            float q = (float)(radius * scale), pw = (float)(w * scale); var f = new RectangleF(r.X + pw / 2, r.Y + pw / 2, r.Width - pw, r.Height - pw);
            using (var p = Rounded(f, q, q, q, q)) using (var pen = new Pen(c, pw)) g.DrawPath(pen, p);
        }
        void Glyph(Graphics g, string ico, double px, Color c, double midX, double midY) { float k = (float)(px * scale); IconArt.Draw(g, ico, new RectangleF((float)(midX - k / 2), (float)(midY - k / 2), k, k), c); }
        static Color Soft(Color c, double a) { return Theme.Over(c, a, Theme.Surface); }
        void Rule(Graphics g, int y) { using (var b = new SolidBrush(Theme.Edge)) g.FillRectangle(b, 0, y, Width, 1); }

        static Spot Add(List<Spot> to, string key, Rectangle r, string label, string tip, Action act) { var s = new Spot { Key = key, R = r, Label = label, Tip = tip, Act = act }; to.Add(s); return s; }
        void FocusRing(Graphics g, List<Spot> l) { var s = focus == null ? null : l.Find(x => x.Key == focus); if (s != null) Line(g, s.R, 8, Theme.Ink, 1.5); }

        /// <summary>A round icon button on a soft disc.</summary>
        void Ghost(Graphics g, List<Spot> to, string key, string ico, double px, Rectangle r, Color tint, string label, string tip, Action act)
        {
            Fill(g, r, r.Width / 2.0 / scale, Theme.Ghost);
            Glyph(g, ico, px, act == null ? Theme.Over(tint, 0.35, Theme.Ghost) : tint, r.X + r.Width / 2.0, r.Y + r.Height / 2.0);
            Add(to, key, r, label, tip, act).State = act == null ? AccessibleStates.Unavailable : AccessibleStates.None;
        }

        /// <summary>A footer button: an icon and a word. `go`: the main one, in blue. With `right` its right side is at x. Returns its width with the gap.</summary>
        int FootButton(Graphics g, string key, string ico, string text, string tip, bool go, int x, bool right, Action act)
        {
            int w = S(11 + 13 + 6 + 11) + Wide(g, text, word); if (right) x -= w;
            var r = new Rectangle(x, S(H - FootH + 10), w, S(30)); var ink = go ? Theme.AccentInk : Theme.Ink;
            Fill(g, r, 8, go ? Theme.Accent : Theme.Ghost);
            Glyph(g, ico, 13, ink, r.X + S(11 + 6.5), r.Y + r.Height / 2.0);
            TextRenderer.DrawText(g, text, word, new Rectangle(r.X + S(30), r.Y, w, r.Height), ink, One);
            Add(foot, key, r, text, tip, act);
            return w + S(6);
        }

        void Check(Graphics g, List<Spot> to, string key, bool? on, int x, int y, string label, string tip, Action act)
        {
            var r = new Rectangle(x, y, S(30), S(32)); var b = new Rectangle(x + S(7), y + S(8), S(16), S(16));
            Fill(g, b, 4, on == false ? Theme.Field : Theme.Accent); if (on == false) Line(g, b, 4, Theme.Mute, 1.2);
            if (on == true) Glyph(g, "done", 11, Theme.AccentInk, b.X + b.Width / 2.0, b.Y + b.Height / 2.0);
            if (on == null) Fill(g, new Rectangle(b.X + S(4), b.Y + S(7), S(8), S(2)), 1, Theme.AccentInk);
            var s = Add(to, key, r, label, tip, act); s.Role = AccessibleRole.CheckButton; s.State = on == true ? AccessibleStates.Checked : on == null ? AccessibleStates.Mixed : AccessibleStates.None;
        }

        int Badge(Graphics g, List<Spot> to, StateLook k, int x, int y)
        {
            int w = S(6 + 13 + 4 + 8) + Wide(g, k.Word, badge); var r = new Rectangle(x, y, w, S(18));
            Fill(g, r, 9, Soft(k.Color, 0.16)); Glyph(g, k.Ico, 13, k.Color, r.X + S(6 + 6.5), r.Y + r.Height / 2.0);
            TextRenderer.DrawText(g, k.Word, badge, new Rectangle(r.X + S(23), r.Y, w, r.Height), k.Color, One);
            if (to != null) Add(to, "state", r, k.Word, k.Tip, null).Role = AccessibleRole.StaticText;
            return w;
        }

        /// <summary>A failure, in words, with its icon. Returns its height; y -1 only measures.</summary>
        int ErrorLine(Graphics g, string text, int x, int y, int width)
        {
            int h = Tall(g, text, tab, width - S(18)).Height;
            if (y >= 0) { Glyph(g, "failed", 13, Theme.Agent, x + S(6.5), y + S(8)); TextRenderer.DrawText(g, text, tab, new Rectangle(x + S(18), y, width - S(18), h), Theme.Agent, Many); }
            return h;
        }

        /// <summary>Know where everything is, also when nothing was painted yet.</summary>
        void Ensure() { if (dirty) using (var b = new Bitmap(1, 1)) using (var g = Graphics.FromImage(b)) Draw(g); }
        protected override void OnPaint(PaintEventArgs e) { Draw(e.Graphics); }

        void Draw(Graphics g)
        {
            dirty = false; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Theme.Surface);
            head = new List<Spot>(); body = new List<Spot>(); foot = new List<Spot>();
            var r = Current;
            if (r == null) DrawList(g); else DrawTalk(g, r);
            Line(g, new Rectangle(0, 0, Width, Height), 14, Theme.Edge, 1);
        }

        /// <summary>The part that scrolls is drawn first; then the head and the foot lie on it.</summary>
        void Cover(Graphics g)
        {
            using (var b = new SolidBrush(Theme.Surface)) { g.FillRectangle(b, 0, 0, Width, top); g.FillRectangle(b, 0, bottom, Width, Height - bottom); }
            Rule(g, top - 1); Rule(g, bottom);
            int room = bottom - top; if (content <= room) return;
            int at = OpenId == null ? listScroll : talkScroll, h = Math.Max(S(24), (int)((long)room * room / content));
            Fill(g, new Rectangle(Width - S(6), top + S(2) + (int)((long)at * (room - S(4) - h) / (content - room)), S(3), h), 1.5, Soft(Theme.Mute, 0.5));      // there is more above or below
        }
        int Clamp(int scroll) { return Math.Max(0, Math.Min(scroll, content - (bottom - top))); }

        void DrawList(Graphics g)
        {
            var l = List; int y = S(85), noticeY = y, errorY = 0, noticeW = Width - S(12 + 14 + 26);
            if (notice != null) y += Math.Max(S(20), ErrorLine(g, notice, 0, -1, noticeW)) + S(8);
            if (PanelError != null) { errorY = y; y += ErrorLine(g, PanelError, 0, -1, Width - S(24)) + S(8); }
            top = y + 1; bottom = S(H - FootH - 1); content = l.Rows.Count * S(RowH); listScroll = Clamp(listScroll);
            for (int i = 0; i < l.Rows.Count; i++) DrawRow(g, l.Rows[i], top + i * S(RowH) - listScroll);
            FocusRing(g, body);
            if (l.Rows.Count == 0)
            {
                string t = Tab == RequestTab.All ? "No requests yet. Press " + ctl.KeyText + ", click a part, and say what to change." : "Nothing here";
                int tw = Width - S(80), th = Tall(g, t, word, tw).Height, all = S(26 + 8) + th, at = (top + bottom - all) / 2;
                Glyph(g, Tab == RequestTab.All ? "pick" : "done", 26, Theme.Mute, Width / 2.0, at + S(13));
                TextRenderer.DrawText(g, t, word, new Rectangle(S(40), at + S(34), tw, th), Theme.Mute, Many | TextFormatFlags.HorizontalCenter);
            }
            Cover(g);
            Check(g, head, "all", l.All, S(6), S(10), "Select all in this view", "Select all in this view (Ctrl+A)", () => PickAll(List));
            TextRenderer.DrawText(g, "Requests", title, Box(40, 10, 250, 32), Theme.Ink, One);
            Ghost(g, head, "close", "cancel", 13, Box(W - 38, 12, 28, 28), Theme.Mute, "Close", "Close (Esc). Nothing is lost.", ctl.CloseRequests);
            int x = S(10);
            foreach (var t in RequestList.Tabs) x += DrawTab(g, t, l.Counts[t], x) + S(3);
            if (notice != null)
            {
                ErrorLine(g, notice, S(12), noticeY, noticeW);
                Ghost(g, head, "notice", "cancel", 10, new Rectangle(Width - S(34), noticeY - S(1), S(20), S(20)), Theme.Mute, "Close this message", "Close this message. The file stays where it is.", ctl.CloseNotice);
            }
            if (PanelError != null) ErrorLine(g, PanelError, S(12), errorY, Width - S(24));
            FocusRing(g, head);
            DrawFoot(g, l); FocusRing(g, foot);
        }

        int DrawTab(Graphics g, RequestTab t, int n, int x)
        {
            var k = StateLook.Of(t); bool on = t == Tab; var ink = on ? Theme.Accent : Theme.Mute; int nw = Wide(g, n.ToString(), tab), ww = on ? Wide(g, k.Word, tab) + S(4) : 0;
            var r = new Rectangle(x, S(48), S(8 + 13 + 4 + 8) + ww + nw, S(28));
            if (on) Fill(g, r, 8, Soft(Theme.Accent, 0.14));
            Glyph(g, k.Ico, 13, ink, x + S(8 + 6.5), r.Y + r.Height / 2.0);
            if (on) TextRenderer.DrawText(g, k.Word, tab, new Rectangle(x + S(25), r.Y, ww, r.Height), ink, One);
            TextRenderer.DrawText(g, n.ToString(), tab, new Rectangle(x + S(25) + ww, r.Y, nw + S(4), r.Height), ink, One);
            var s = Add(head, "tab:" + t, r, k.Word + ": " + n, k.Word + ": " + k.Tip, () => SetTab(t)); s.Role = AccessibleRole.PageTab; if (on) s.State = AccessibleStates.Selected;
            return r.Width;
        }

        /// <summary>One row. Its spots are there also when it is scrolled out, so that Tab and a screen reader reach it.</summary>
        void DrawRow(Graphics g, Request r, int y)
        {
            bool on = Picked.Contains(r.Id), fresh = r.Unread > 0 || r.News || r.State == RequestState.Asks; var k = StateLook.Of(r); string id = r.Id;
            string age = Clock.Ago(r.Created, new DateTime(minute * TimeSpan.TicksPerMinute, DateTimeKind.Utc).AddSeconds(59)), text = string.Join(" ", r.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
            string about = string.Join(" \u00B7 ", new[] { r.Part, age }.Where(s => s.Length > 0).ToArray()), newer = r.Unread > 0 ? "New repl" + (r.Unread == 1 ? "y" : "ies") + " from " + AgentLinks.Named(r.Ai).Name : r.News ? "New result: you did not see it yet" : null;
            if (y < bottom && y + S(RowH) > top)
            {
                if (on) using (var b = new SolidBrush(Soft(Theme.Accent, 0.12))) g.FillRectangle(b, 0, y, Width, S(RowH));
                using (var b = new SolidBrush(Soft(Theme.Edge, 0.7))) g.FillRectangle(b, 0, y + S(RowH) - 1, Width, 1);
                int right = Width - S(12 + 13);
                Glyph(g, "next", 13, Theme.Mute, right + S(6.5), y + S(RowH / 2)); right -= S(8);
                if (r.News) { right -= S(13); using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, right, y + S(RowH / 2 - 4.5), S(9), S(9)); right -= S(8); }
                if (r.Unread > 0)
                {
                    int w = Math.Max(S(18), Wide(g, r.Unread.ToString(), badge) + S(10)); right -= w; var c = new Rectangle(right, y + S(RowH / 2 - 9), w, S(18));
                    Fill(g, c, 9, Theme.Accent); TextRenderer.DrawText(g, r.Unread.ToString(), badge, c, Theme.AccentInk, One | TextFormatFlags.HorizontalCenter); right -= S(8);
                }
                TextRenderer.DrawText(g, text, fresh ? strong : plain, new Rectangle(S(38), y + S(8), right - S(38), S(20)), Theme.Ink, One);
                int bx = S(38) + Badge(g, null, k, S(38), y + S(30)) + S(7);
                TextRenderer.DrawText(g, about, small, new Rectangle(bx, y + S(30), right - bx, S(18)), Theme.Mute, One);
                if (RowCursor == id) Line(g, new Rectangle(S(2), y + S(2), Width - S(4), S(RowH - 4)), 6, Theme.Accent, 2);
            }
            string tip = (newer == null ? "" : newer + ". ") + (r.Text.Length > 44 ? Cut(r.Text, 300) : "Open this conversation (Enter)") + "\n" + k.Word + ": " + k.Tip;
            Check(g, body, "pick:" + id, on, S(6), y + S(12), "Select: " + Cut(r.Text, 80), "Select this request (Space)", () => Toggle(id));
            Add(body, "row:" + id, new Rectangle(S(38), y, Width - S(42), S(RowH) - 1), Cut(r.Text, 120) + ". " + k.Word + ". " + r.Part + ", " + age + (newer == null ? "" : ". " + newer), tip, () => ctl.OpenTalk(id)).Role = AccessibleRole.ListItem;
        }
        static string Cut(string s, int n) { return s.Length <= n ? s : s.Substring(0, n - 1) + "\u2026"; }

        /// <summary>The buttons for the picked rows and the ones for all rows have other keys: a second Enter on "Send 1" must not send the rest.</summary>
        void DrawFoot(Graphics g, RequestList l)
        {
            int x = Width - S(10), mid = S(H - FootH + 10);
            if (l.Picked.Count > 0)
            {
                x -= S(30); Ghost(g, foot, "delete", "delete", 14, new Rectangle(x, mid, S(30), S(30)), Theme.Agent, "Delete " + l.Picked.Count, "Delete the selected requests (Backspace). You can undo.", () => ctl.DeleteRequests(Ids(l.Picked))); x -= S(6);
                if (l.Restorable.Count > 0) x -= FootButton(g, "back", "undo", "Bring back " + l.Restorable.Count, "Bring the selected requests back to the list (Ctrl+B)", false, x, true, () => ctl.BringBack(Ids(l.Restorable)));
                if (l.Clearable.Count > 0) x -= FootButton(g, "clear", "archive", "Clear " + l.Clearable.Count, "Move the selected finished requests to Cleared (Ctrl+K)", false, x, true, () => ctl.ClearRequests(Ids(l.Clearable)));
                if (l.Sendable.Count > 0) x -= FootButton(g, "send", "send", "Send " + l.Sendable.Count, "Send the selected waiting requests now (Ctrl+Enter). The others keep waiting.", true, x, true, () => ctl.SendNow(Ids(l.Sendable)));
                TextRenderer.DrawText(g, l.Picked.Count + " selected", word, new Rectangle(S(10), mid, x - S(10), S(30)), Theme.Ink, One);
                foot.Reverse();                                     // in the order that they lie, for Tab
            }
            else if (undo != null)
            {
                x -= FootButton(g, "undo", "undo", "Undo", "Bring them back (Ctrl+Z)", false, x, true, ctl.UndoLast);
                TextRenderer.DrawText(g, undo, word, new Rectangle(S(10), mid, x - S(10), S(30)), Theme.Ink, One);
            }
            else
            {
                if (l.Waiting.Count > 0)
                {
                    int px = S(10) + FootButton(g, "sendall", "send", "Send " + l.Waiting.Count + " now", "Send all waiting requests now, without the wait (Ctrl+Enter)", true, S(10), false, () => ctl.SendNow(null));
                    if (!held)
                    {
                        string why = ctl.SendAfter == "0" ? "They wait for you: Send after is set to Only when I press Send" : "They wait while this panel is open"; var p = new Rectangle(px, mid + S(8), S(13), S(13));
                        Glyph(g, "pause", 13, Theme.Mute, p.X + p.Width / 2.0, p.Y + p.Height / 2.0); Add(foot, "pause", p, why, why, null).Role = AccessibleRole.StaticText;
                    }
                }
                if (l.Finished.Count > 0) FootButton(g, "clearall", "archive", "Clear " + l.Finished.Count + " finished", "Move all finished requests to Cleared now (Ctrl+K). Done ones that you have seen go there by themselves after two minutes.", false, x, true, () => ctl.ClearRequests(Ids(l.Finished)));
            }
        }

        // ---- one conversation ----
        void DrawTalk(Graphics g, Request r)
        {
            var d = CurrentDraft; string id = r.Id, error = d.Error ?? PanelError; int errorH = error == null ? 0 : ErrorLine(g, error, 0, -1, Width - S(20)) + S(6);
            top = S(60) + 1; bottom = S(r.Queued ? H - FootH - 1 : H - 57) - errorH;
            content = DrawLines(g, r, 0, false); talkScroll = Clamp(talkScroll); DrawLines(g, r, top - talkScroll, true); FocusRing(g, body);
            Cover(g);

            Ghost(g, head, "list", "back", 15, Box(10, 16, 28, 28), Theme.Mute, "Back to the list", "Back to the list (Esc)", ctl.BackToList);
            int x = S(46), right = Width - S(38);
            if (thumb != null) { DrawThumb(g, new Rectangle(x, S(12), S(52), S(36))); x += S(60); }
            var tools = new List<Spot>();
            Ghost(g, tools, "delete", "delete", 14, new Rectangle(right, S(16), S(28), S(28)), Theme.Agent, "Delete this request", "Delete this request (Ctrl+Backspace). If an AI has it, it stops. You can undo.", () => ctl.DeleteRequests(new[] { id }));
            if (r.Cleared || r.State.Finished()) right -= S(36);
            var tool = new Rectangle(right, S(16), S(28), S(28));
            if (r.Cleared) Ghost(g, tools, "back", "undo", 14, tool, Theme.Mute, "Bring it back to the list", "Bring it back to the list (Ctrl+B)", () => ctl.BringBack(new[] { id }));
            else if (r.State.Finished()) Ghost(g, tools, "clear", "archive", 14, tool, Theme.Mute, "Clear", "Clear: move it to Cleared (Ctrl+K). You can open it again there.", () => ctl.ClearRequests(new[] { id }));
            string part = r.Part.Length == 0 ? "Request" : r.Part; var tr = new Rectangle(x, S(9), right - S(8) - x, S(20));
            TextRenderer.DrawText(g, part, name, tr, Theme.Ink, One); Add(head, "part", tr, part, part, null).Role = AccessibleRole.StaticText;
            Badge(g, head, StateLook.Of(r), x, S(32));
            tools.Reverse(); head.AddRange(tools); FocusRing(g, head);

            if (error != null) ErrorLine(g, error, S(10), bottom + S(9), Width - S(20));
            if (r.Queued)
            {
                int fx = S(10) + FootButton(g, "send", "send", "Send now", "Send this request now, without the wait (Ctrl+Enter)", true, S(10), false, () => ctl.SendNow(new[] { id }));
                FootButton(g, "edit", "edit", "Edit", "Change the words before it goes (Ctrl+E)", false, fx, false, () => ctl.EditNote(Current));
            }
            else
            {
                var f = Box(10, H - 46, W - 20, 36); Fill(g, f, 10, Theme.Field); Line(g, f, 10, field.Focused ? Theme.Over(Theme.Accent, 0.7, Theme.Field) : Theme.FieldEdge, 1);
                var mic = ctl.MicKey(); if (mic != null) Ghost(g, foot, "mic", "mic", 13, Box(319, H - 41, 26, 26), Theme.Mute, "Dictate", "Dictate your reply with your dictation app. Telic presses " + mic.Text + " for it.", () => { field.Focus(); ctl.Dictate(this); });
                Ghost(g, foot, "reply", "send", 13, Box(351, H - 41, 26, 26), Theme.Accent, "Send your reply", "Send your reply (Enter)", d.Typed ? (Action)Go : null);
            }
            FocusRing(g, foot);
        }

        void DrawThumb(Graphics g, Rectangle t)
        {
            using (var p = Rounded(t, S(6), S(6), S(6), S(6))) using (var b = new TextureBrush(thumb, WrapMode.Clamp)) using (var pen = new Pen(Theme.Edge))
            {
                float k = Math.Max(t.Width / (float)thumb.Width, t.Height / (float)thumb.Height);      // the picture fills the box
                b.TranslateTransform(t.X - (thumb.Width * k - t.Width) / 2, t.Y - (thumb.Height * k - t.Height) / 2); b.ScaleTransform(k, k);
                g.FillPath(b, p); g.DrawPath(pen, p);
            }
            var big = thumb; var s = Add(head, "thumb", t, "Picture of the part", "The part you pointed at. Hover to see it larger.", null);
            s.Role = AccessibleRole.Graphic; s.Hover = on => { if (on) Zoom.Show(big, this); else Zoom.Hide(); };
        }

        static readonly PointF[] Up = Mark(490, 487.73, 260.5, 487.73, 422, 208, 583.5, 487.73, 562.14, 487.73, 422, 245, 292.54, 469.23, 490, 469.23);
        static readonly PointF[] Down = Mark(534, 355.27, 763.5, 355.27, 602, 635, 440.5, 355.27, 461.86, 355.27, 602, 598, 731.46, 373.77, 534, 373.77);
        static PointF[] Mark(params double[] v) { var o = new PointF[v.Length / 2]; for (int i = 0; i < o.Length; i++) o[i] = new PointF((float)v[2 * i] - 250, (float)v[2 * i + 1] - 200); return o; }

        /// <summary>The Telic mark: the logo's two open triangles, ink over orange. 19 x 16 points.</summary>
        public static void TelicMark(Graphics g, float x, float y, double scale)
        {
            float k = (float)(scale * Math.Min(19 / 520.0, 16 / 445.0));
            Func<PointF[], PointF[]> at = p => Array.ConvertAll(p, q => new PointF(x + q.X * k, y + q.Y * k));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Ink)) g.FillPolygon(b, at(Up));
            using (var b = new SolidBrush(Ui.Orange)) g.FillPolygon(b, at(Down));
        }

        /// <summary>Who wrote it: Telic's own mark for Claude, the plain mark of the AI for another one.</summary>
        public static void WorkerMark(Graphics g, string ai, float x, float y, double scale)
        {
            if (ai == "claude") TelicMark(g, x, y, scale); else AgentRow.Mark(g, AgentLinks.Named(ai), new RectangleF(x, y - (float)(1.5 * scale), (float)(19 * scale), (float)(19 * scale)));
        }

        /// <summary>The person's words, the replies, what happened, and the choices of an open question. Returns the height of it all.</summary>
        int DrawLines(Graphics g, Request r, int y0, bool draw)
        {
            int y = y0 + S(14), i = 0;
            foreach (var l in talk)
            {
                i++;
                if (l.Who == TalkLine.Kind.Sent || l.Who == TalkLine.Kind.End)
                {
                    int w = S(17) + Wide(g, l.Text, tiny), x = (Width - w) / 2;
                    if (draw)
                    {
                        Glyph(g, l.Who == TalkLine.Kind.End ? StateLook.Of(l.EndState).Ico : "send", 12, Theme.Mute, x + S(6), y + S(8)); TextRenderer.DrawText(g, l.Text, tiny, new Rectangle(x + S(17), y, w, S(16)), Theme.Mute, One);
                        Add(body, "line" + i, new Rectangle(x, y, w, S(16)), l.Text, l.Text, null).Role = AccessibleRole.StaticText;
                    }
                    y += S(16 + 10); continue;
                }
                bool you = l.Who == TalkLine.Kind.You; int most = you ? Width - S(12 + 12 + 60) : Width - S(39 + 12 + 36); var t = Tall(g, l.Text, normal, most - S(24));
                var b = new Rectangle(0, y, Math.Min(most, t.Width + S(24)), t.Height + S(16)); b.X = you ? Width - S(12) - b.Width : S(39);
                if (draw)
                {
                    using (var p = Rounded(b, S(14), S(14), you ? S(4) : S(14), you ? S(14) : S(4))) using (var f = new SolidBrush(you ? Theme.Accent : Theme.Ghost)) g.FillPath(f, p);
                    if (!you) WorkerMark(g, l.By, S(12), b.Bottom - S(16), scale);
                    TextRenderer.DrawText(g, l.Text, normal, new Rectangle(b.X + S(12), b.Y + S(8), b.Width - S(24), t.Height), you ? Theme.AccentInk : Theme.Ink, Many);
                    string who = you ? "You" : AgentLinks.Named(l.By).Name; Add(body, "line" + i, b, who + ": " + l.Text, who, null).Role = AccessibleRole.StaticText;
                }
                y += b.Height + S(10);
            }
            if (question != null && question.Choices.Count > 0)
            {
                int most = Width - S(39 + 12);
                if (r.State != RequestState.Asks)                   // a late one: its words are higher up, above the result
                {
                    int h = Tall(g, question.Text, small, most).Height; if (draw) TextRenderer.DrawText(g, question.Text, small, new Rectangle(S(39), y, most, h), Theme.Mute, Many);
                    y += h + S(6);
                }
                foreach (var choice in question.Choices)
                {
                    string o = choice; var q = question; var t = Tall(g, o, word, most - S(26)); var b = new Rectangle(S(39), y, Math.Min(most, t.Width + S(26)), t.Height + S(12));
                    if (draw)
                    {
                        Line(g, b, 13, Theme.Accent, 1.5); TextRenderer.DrawText(g, o, word, new Rectangle(b.X + S(13), b.Y + S(6), b.Width - S(26), t.Height), Theme.Accent, Many);
                        Add(body, "choice:" + o, b, "Answer " + o, "Answer: " + o, () => { var e = ctl.Choose(OpenId, q, o); if (e != null) CurrentDraft.Error = e; });
                    }
                    y += b.Height + S(6);
                }
                y += S(4);
            }
            return y - y0 + S(7);
        }

        // ---- a screen reader ----
        protected override AccessibleObject CreateAccessibilityInstance() { return new Reader(this); }
        class Reader : ControlAccessibleObject
        {
            readonly RequestsForm f; public Reader(RequestsForm o) : base(o) { f = o; }
            List<Spot> Spots { get { f.Ensure(); return f.All.ToList(); } }
            public override int GetChildCount() { return Spots.Count + (f.field.Visible ? 1 : 0); }
            public override AccessibleObject GetChild(int i) { var l = Spots; return i < l.Count ? new SpotReader(f, this, l[i]) : f.field.Visible ? f.field.AccessibilityObject : null; }
            public override AccessibleObject HitTest(int x, int y) { f.Ensure(); var s = f.At(f.PointToClient(new Point(x, y))); return s == null ? base.HitTest(x, y) : new SpotReader(f, this, s); }
        }
        class SpotReader : AccessibleObject
        {
            readonly RequestsForm f; readonly AccessibleObject parent; readonly Spot s;
            public SpotReader(RequestsForm f, AccessibleObject parent, Spot s) { this.f = f; this.parent = parent; this.s = s; }
            public override AccessibleObject Parent { get { return parent; } }
            public override string Name { get { return s.Label; } set { } }
            public override string Description { get { return s.Tip; } }
            public override AccessibleRole Role { get { return s.Role; } }
            public override Rectangle Bounds { get { return f.RectangleToScreen(s.R); } }
            public override AccessibleStates State { get { return s.State | (s.Act == null ? 0 : AccessibleStates.Focusable) | (s.Key == f.Here ? AccessibleStates.Focused : 0); } }
            public override string DefaultAction { get { return s.Act == null ? null : "Press"; } }
            public override void DoDefaultAction() { if (s.Act != null) { s.Act(); f.Redraw(); } }
        }
    }

    /// <summary>The Requests panel and the Controller: what each key and each button does.</summary>
    partial class Controller
    {
        /// <summary>Every request, and the rules of the Requests panel.</summary>
        public readonly RequestBook Book;
        /// <summary>A made-up store (the pictures and the check): no card, no worker, and no window takes the keyboard from another app.</summary>
        public bool Quiet;
        public double QuietScale = 1;
        public int QuietRings;               // how many times a worker was asked for; none is rung
        RequestsForm panel;
        readonly Dictionary<string, Draft> drafts = new Dictionary<string, Draft>();     // what the person types, by request
        string editing;                                                                  // the waiting request whose words are in the comment box
        RequestTab sightTab; readonly Dictionary<string, string> sighted = new Dictionary<string, string>();
        int needs;

        public RequestsForm Panel { get { return panel; } }
        public Draft DraftOf(string id) { Draft d; if (!drafts.TryGetValue(id, out d)) drafts[id] = d = new Draft(); return d; }
        bool PanelOpen { get { return panel != null && panel.Visible; } }
        public string ShotOf(Request r)
        {
            string pic = r.FirstPart == null || !r.FirstPart.ContainsKey("state") ? null : Json.Str(r.FirstPart["state"], "picture");
            return string.IsNullOrEmpty(pic) ? null : System.IO.Path.Combine(store.Dir(r.Surface), pic.Replace('/', System.IO.Path.DirectorySeparatorChar));
        }

        void ToggleRequests() { if (PanelOpen) CloseRequests(); else ShowRequests(); }

        /// <summary>The one Requests panel, in the top right corner. It opens where the person dragged it before.</summary>
        public void ShowRequests()
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            if (panel == null)
            {
                double sc = Quiet ? QuietScale : Ui.ScaleAtRect(area);
                panel = new RequestsForm(this, sc, area.Height - 2 * Ui.S(8, sc)); panel.Location = Quiet ? new Point(-10000, -10000) : new Point(area.Right - panel.Width - Ui.S(12, sc), area.Top + Ui.S(8, sc));
            }
            if (!Quiet && !Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(panel.Bounds)))      // its display is gone
                panel.Location = new Point(area.Left + (area.Width - panel.Width) / 2, area.Top + (area.Height - panel.Height) / 2);
            panel.Show(); if (!Quiet) panel.Activate();
            RefreshAll(); panel.FocusBest();
        }

        public void PanelEscape() { if (panel.OpenId != null) BackToList(); else CloseRequests(); }
        public void BackToList() { panel.PanelError = null; panel.Open(null); }
        public void CloseNotice() { Book.CloseNotice(); RefreshAll(); }

        public void CloseRequests()
        {
            Look(); Saw();
            panel.PanelError = null; panel.Picked.Clear(); panel.RowCursor = null; panel.Open(null); panel.Hide();
            wait.Restart(DateTime.UtcNow); RefreshAll();
        }

        public void OpenTalk(string id)
        {
            if (Book.Find(id) == null) return;
            panel.PanelError = null; panel.Open(id); RefreshAll(); panel.FocusBest();
        }

        /// <summary>The rows on the screen count as seen once the person leaves the tab or the panel, so a row does not go out of For you under the eyes.</summary>
        void Look()
        {
            if (!PanelOpen || panel.OpenId != null) return;
            if (sightTab != panel.Tab) { Saw(); sightTab = panel.Tab; return; }          // the new tab is measured at the next look
            if (Quiet || panel.OnTop()) foreach (var kv in Book.Sighted(panel.VisibleRows())) sighted[kv.Key] = kv.Value;
        }
        void Saw() { if (sighted.Count > 0) { Book.Saw(sighted); sighted.Clear(); } }

        /// <summary>Change the words of a waiting request, in the comment box.</summary>
        public void EditNote(Request r)
        {
            if (comment != null) { comment.ShowError("Finish this one first: send it or cancel it."); if (!Quiet) comment.Activate(); return; }      // its words are not saved yet
            CloseRequests(); EndPoint("edit");
            var px = StoredPx(r.FirstPart) ?? new Rect(200, 200, 10, 10); var at = new Rectangle((int)px.X, (int)px.Y, (int)px.W, (int)px.H);
            NewComment(at); editing = r.Id; comment.EditWords(r.Part, r.Text); comment.PlaceNear(at);
            if (!Quiet) { comment.Show(); comment.Activate(); comment.FocusWords(); }
        }

        void SaveEdit(string words)
        {
            string t = words.Trim();
            if (t.Length == 0) { comment.ShowError("Write a few words first."); return; }
            if (t.Length > Limits.TextChars) { comment.ShowError("4,000 characters at most. Your words are kept."); return; }
            try { Book.Edit(editing, t); } catch (Exception ex) { comment.ShowError("Not saved: " + ex.Message); return; }      // the words stay in the box
            EndPoint("edited"); RefreshAll();
        }

        public void SendNow(ICollection<string> ids) { string why = Send(ids); Act(true, () => { if (why != null) throw new InvalidOperationException("Not sent: " + why); }); }
        public void BringBack(ICollection<string> ids) { Act(true, () => Book.BringBack(ids)); }
        public void ClearRequests(ICollection<string> ids) { Act(false, () => Book.Clear(ids, DateTime.UtcNow)); }
        public void DeleteRequests(ICollection<string> ids) { Act(false, () => Book.Delete(ids, DateTime.UtcNow)); }
        public void UndoLast() { Act(false, () => { Book.UndoLast(); wait.Restart(DateTime.UtcNow); }); }

        /// <summary>Do it, and show what went wrong in the panel. The keyboard stays in the panel. `stay`: an open conversation stays open.</summary>
        void Act(bool stay, Action f)
        {
            try { f(); panel.PanelError = null; panel.Picked.Clear(); if (!stay && panel.OpenId != null) panel.Open(null); }
            catch (Exception ex) { panel.PanelError = ex.Message; }
            RefreshAll(); panel.FocusBest();
            panel.Redraw();
        }

        /// <summary>The person's reply in the panel. Returns why it was not saved, or null.</summary>
        public string ReplyTo(string id, string words)
        {
            var r = Book.Find(id); if (r == null) return "That request is gone.";
            bool again = r.Cleared || r.State.Finished(); var q = Book.Question(r);
            try { Book.Reply(id, words, q == null ? null : q.Id, DateTime.UtcNow); } catch (Exception ex) { return "Not saved: " + ex.Message; }
            if (again) panel.SetTab(RequestTab.All);                                       // it is open again: Back shows it in the list
            RingWorkers(id); RefreshAll();
            return null;
        }

        public string Choose(string id, Question q, string choice)
        {
            var r = Book.Find(id); if (r == null) return "That request is gone.";
            try { Book.Choose(r, q, choice, DateTime.UtcNow); } catch (Exception ex) { return "Not saved: " + ex.Message; }
            RingWorkers(id); RefreshAll();
            return null;
        }

        /// <summary>Ring each worker that must hear of something. If it did not hear a reply, the request says so.</summary>
        void RingWorkers(string id)
        {
            var stops = Book.StopRings;
            foreach (var s in Book.TakeRings())
            {
                string surface = s;
                Wake(surface, 1, stops.Contains(surface), why =>
                {
                    if (id == null || !id.StartsWith(surface + "/", StringComparison.Ordinal)) return;
                    var d = DraftOf(id); if (d.Error == null) { d.Error = "Saved, but the AI did not hear it yet: " + why; if (panel != null) panel.Redraw(); }
                });
            }
        }

        /// <summary>The mic button: the reply field has the keyboard, then Telic presses the key of the dictation app.</summary>
        public void Dictate(Form f)
        {
            f.Activate(); var key = MicKey(); var t = new System.Windows.Forms.Timer { Interval = 150 };
            t.Tick += (a, e) => { t.Stop(); t.Dispose(); Native.PressKey(key); }; t.Start();
        }

        /// <summary>Read everything again: the panel, the count, the cards.</summary>
        public void RefreshAll()
        {
            var now = DateTime.UtcNow; var ended = Book.Refresh(now);
            var bad = ended.LastOrDefault(r => r.State == RequestState.Failed || r.State == RequestState.Dropped);      // a finished change has its card
            if (bad != null && !firstRead) Say("\u2716 " + StateLook.Of(bad.State).Word + ": open Requests to see it", true, 10);
            RingWorkers(null);
            string t = Book.TakeTrouble(); if (t != null) { Say("\u2716 " + t, true, 15); Log.Write(t); }
            if (Book.Undo == null) foreach (var k in drafts.Keys.Where(k => k.Contains("/") && Book.Find(k) == null).ToList()) drafts.Remove(k);      // an Undo also gives back the words that were typed
            if (panel != null) panel.Follow(now);
            int n = Book.Requests.Count(r => RequestList.Holds(RequestTab.Needs, r));
            if (n != needs) { needs = n; if (tray != null) tray.Text = TrayText(); if (requestsMenu != null) requestsMenu.Text = RequestsText(); }
            if (!Quiet) PollCards();
            firstRead = false;
        }
    }
}
