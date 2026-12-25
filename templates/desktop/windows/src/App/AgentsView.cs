using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace Telic
{
    /// <summary>
    /// Settings, who does the work: each AI, its link, and Check link. The rules of the screen, as AgentsModel in the Mac build.
    /// Another AI than Claude gets a copy of one project that the person picks (mcp/other_ai.py), and the page of that AI says what leaves the computer.
    /// </summary>
    class AgentsModel
    {
        public bool Open; public string One;             // the list is open; the page of one AI
        public List<AgentLink> List = AgentLinks.Known();
        public Dictionary<string, LinkState> States = new Dictionary<string, LinkState>();
        public string Checking, Copied, Trouble;         // Copied: an id, or "*" for any AI
        public string Use = "claude", Folder;            // the AI that does the work, and the project that another AI gets a copy of
        public bool Picture = true;                      // the picture switch of Settings
        public event Action Changed;
        public Action LinkGood = () => { };              // the link of the AI that does the work is good again
        public Func<string, string, string> Save = (id, folder) => null;      // it gives back why it was not saved
        public Action<Action> Post = a => a();           // run this on the thread of the windows
        readonly Dictionary<string, string> drafts = new Dictionary<string, string>();      // a project that waits for the Use button
        AgentLinks.Check check; bool madeUp;

        /// <summary>Made-up data for the pictures of --panels-png: the same as on the Mac.</summary>
        public static AgentsModel Sample(string one, bool claude, string use, string folder)
        {
            var at = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(1798120000); Func<LinkState> good = () => new LinkState { Kind = LinkKind.Linked, At = at };
            var m = new AgentsModel { madeUp = true, One = one, Use = use, Folder = folder };
            m.List.Add(new AgentLink { Id = "my-bot", Name = "My bot", By = "Linked by you", Short = "My", Start = new List<string> { "C:\\x.exe", "{brief}" } });
            m.States["claude"] = claude ? good() : new LinkState { Kind = LinkKind.New }; m.States["codex"] = new LinkState(); m.States["gemini"] = good();
            m.States["my-bot"] = new LinkState { Kind = LinkKind.Failed, Why = "Please sign in first." };
            return m;
        }

        public void Tell() { if (Changed != null) Changed(); }

        /// <summary>The Settings window opens: it starts at its own rows.</summary>
        public void Start(string use, string folder, bool picture) { Open = false; Trouble = null; Use = use ?? "claude"; Folder = folder; Picture = picture; Read(); Tell(); }

        /// <summary>Read the two files again. The screen is drawn again only when something is new.</summary>
        public void Look() { if (Read()) Tell(); }

        string known;
        bool Read()
        {
            if (madeUp) return false;
            string dir = AgentLinks.Folder; List = AgentLinks.List(dir); States = List.ToDictionary(a => a.Id, a => AgentLinks.State(a, dir));
            if (Copied != null && Copied != "*" && State(Copied).Kind != LinkKind.None) Copied = null;
            if (One != null && !List.Exists(a => a.Id == One)) One = null;
            string now = string.Join("\n", List.Select(a => a.Id + " " + a.Name + " " + a.Command + " " + States[a.Id]).ToArray()); bool any = now != known; known = now;
            return any;
        }

        public LinkState State(string id) { LinkState s; return States.TryGetValue(id, out s) ? s : new LinkState { Kind = LinkKind.New }; }
        public bool IsLinked(string id) { return State(id).Kind == LinkKind.Linked; }
        /// <summary>Claude needs no check first: it is the start choice, and the way back.</summary>
        public bool CanUse(AgentLink a) { return a.Id == "claude" || IsLinked(a.Id); }
        public bool Ready(AgentLink a) { return a.Id == "claude" || (IsLinked(a.Id) && Project(a.Id) != null); }
        public AgentLink Worker { get { return List.Find(a => a.Id == Use) ?? AgentLinks.Named(Use); } }
        public string Project(string id) { string f; return drafts.TryGetValue(id, out f) ? f : Folder; }

        public void Go(bool open, string one) { Open = open; One = one; Copied = null; Trouble = null; Tell(); }
        public void Back() { Go(One != null, null); }

        public void StartCheck(AgentLink a)
        {
            if (check != null) return;
            var c = check = new AgentLinks.Check(); Checking = a.Id; Copied = null; Trouble = null; Tell();
            new Thread(() =>
            {
                string why = c.Run(a); if (why == null) return;      // stopped: the screen shows it already, and the app can be gone
                Post(() =>
                {
                    if (check != c) return;
                    check = null; Checking = null; Read();
                    if (why == "" && a.Id == Use) LinkGood();
                    if (why.StartsWith("The check was not saved")) Trouble = why;
                    Tell();
                });
            }) { IsBackground = true }.Start();
        }
        public void StopCheck() { if (check != null) check.Stop(); check = null; Checking = null; Read(); Tell(); }

        void Set(string id, string folder) { Trouble = Save(id, folder); if (Trouble == null) { Use = id; Folder = folder; drafts.Clear(); } Tell(); }

        public void Choose(AgentLink a)
        {
            if (a.Id == "claude") { Set(a.Id, Folder); return; }
            if (!Ready(a)) return;
            string f = Project(a.Id), why = AgentLinks.FolderProblem(f);
            if (why != null) { Trouble = why; Tell(); } else Set(a.Id, f);
        }

        /// <summary>The person picked this project for this AI. The AI that does the work gets it at once; for another one it waits for the Use button.</summary>
        public void Pick(AgentLink a, string folder)
        {
            string why = AgentLinks.FolderProblem(folder);
            if (why == null && a.Id == Use) { Set(Use, folder); return; }
            Trouble = why; if (why == null) drafts[a.Id] = folder; Tell();
        }

        public void Copy(string id)
        {
            try { Clipboard.SetText(AgentLinks.Instructions.Replace("\n", "\r\n")); Copied = id; Trouble = null; }
            catch (System.Runtime.InteropServices.ExternalException) { Copied = null; Trouble = "Could not copy. The same text is in docs/link-an-agent.md of Telic."; }
            Tell();
        }
    }

    /// <summary>One AI in the list, and the row at the top of Settings: its mark, its name, its state badges, and an arrow.</summary>
    class AgentRow : TelicButton
    {
        readonly AgentLink a; readonly string title, sub; readonly double s; readonly bool top; int right;
        static int S(double v, double s) { return (int)Math.Round(v * s); }

        /// <param name="top">the row of Settings: the badges are at the right, beside the words</param>
        public AgentRow(AgentLink a, string title, string sub, AgentsModel m, bool top, int width, double scale, string tip)
        {
            this.a = a; this.title = title; this.sub = sub; this.top = top; s = scale;
            BackColor = Theme.Well; Cursor = Cursors.Hand; Ui.Tip(this, tip);
            var all = Badges(a, m, !top, s); right = width - S(35, s);
            int bh = all[0].Height, x = top ? right - all.Sum(b => b.Width + S(4, s)) : S(52, s);
            Size = new Size(width, top ? S(54, s) : S(60, s) + bh);
            foreach (var b in all) { b.Location = new Point(x, top ? (Height - bh) / 2 : S(31, s)); x += b.Width + S(4, s); b.Cursor = Cursors.Hand; b.Click += (o, e) => PerformClick(); Controls.Add(b); }
            if (top) right -= all.Sum(b => b.Width + S(4, s)) + S(4, s);
            AccessibleName = title + ". " + string.Join(". ", all.Select(b => b.Text).ToArray()) + ". " + sub;
        }

        /// <summary>The state of the link first, then what else is true of this AI. Each has an icon and a word: color is the third signal.</summary>
        public static List<Pill> Badges(AgentLink a, AgentsModel m, bool works, double s)
        {
            var l = new List<Pill>(); var k = m.State(a.Id).Kind;
            Action<string, string, Color, string> add = (ico, word, ink, tip) =>
            {
                var b = new Pill { Ico = ico, IconPx = S(12, s), Text = word, Font = Ui.F(11 * s, true), ForeColor = ink, Back = Theme.Over(ink, 0.16, Theme.Well), BackColor = Theme.Well, TabStop = false, AccessibleRole = AccessibleRole.StaticText };
                b.Fit(S(7, s), S(2, s), S(400, s)); Ui.Tip(b, tip); l.Add(b);
            };
            if (m.Checking == a.Id) add("working", "Checking", Theme.Agent, "Telic starts the AI with a small test");
            else if (k == LinkKind.None) add("link", "Not linked", Theme.Mute, "Give the link instructions to this AI");
            else if (k == LinkKind.New) add("link", "Not checked", Theme.Mute, "Click Check link to prove that the link works");
            else if (k == LinkKind.Linked) add("done", "Linked", Theme.Accent, "Telic started this AI and it answered");
            else add("failed", "Link failed", Theme.Agent, a.IsScript ? AgentLinks.NotSafe : "The last check did not work");
            if (!a.Tested) add("flask", "Not tested", Theme.Mute, "The makers of Telic did not test this AI. Check link shows if it can start on this computer.");
            if (works && a.Id == m.Use) add("send", "Does the work", Theme.Accent, a.Name + " gets each new note from this app");
            return l;
        }

        /// <summary>A plain mark: a shape and two letters. Not a maker's logo.</summary>
        public static void Mark(Graphics g, AgentLink a, RectangleF r)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; float w = r.Width;
            using (var p = new GraphicsPath()) using (var b = new SolidBrush(Theme.Ink)) using (var f = Ui.F(w * 0.36, true))
            {
                Action<float[]> poly = c => p.AddPolygon(Enumerable.Range(0, c.Length / 2).Select(i => new PointF(r.X + c[2 * i] / 24 * w, r.Y + c[2 * i + 1] / 24 * w)).ToArray());
                if (a.Id == "claude") p.AddEllipse(r.X + w / 24, r.Y + w / 24, w * 22 / 24, w * 22 / 24);
                else if (a.Id == "codex") { using (var q = RequestsForm.Rounded(new RectangleF(r.X + w / 16, r.Y + w / 16, w * 7 / 8, w * 7 / 8), w / 7, w / 7, w / 7, w / 7)) p.AddPath(q, false); }
                else if (a.Id == "gemini") poly(new[] { 12, 0.2f, 23.8f, 12, 12, 23.8f, 0.2f, 12 });
                else poly(new[] { 7, 1.5f, 17, 1.5f, 22.5f, 12, 17, 22.5f, 7, 22.5f, 1.5f, 12 });
                g.FillPath(b, p);
                TextRenderer.DrawText(g, a.Short, f, Rectangle.Round(r), Theme.Surface, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); Mark(g, a, new RectangleF(S(12, s), (Height - S(30, s)) / 2f, S(30, s), S(30, s)));
            const TextFormatFlags one = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter; int x = S(52, s);
            using (var f = Ui.F(14 * s, true)) TextRenderer.DrawText(g, title, f, new Rectangle(x, S(8, s), right - x, S(20, s)), Theme.Ink, one);
            using (var f = Ui.F(12 * s, false)) TextRenderer.DrawText(g, sub, f, new Rectangle(x, Height - S(26, s), right - x, S(17, s)), Theme.Mute, one);
            IconArt.Draw(g, "next", new RectangleF(Width - S(27, s), (Height - S(14, s)) / 2f, S(14, s), S(14, s)), Theme.Mute);
            if (Focused && ShowFocusCues) using (var p = RequestsForm.Rounded(new RectangleF(2, 2, Width - 5, Height - 5), S(7, s), S(7, s), S(7, s), S(7, s))) using (var pen = new Pen(Theme.Ink, 1.5f)) g.DrawPath(pen, p);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    /// <summary>The list of the AIs, and the page of one. It draws what AgentsModel says, from top to bottom; the Settings window takes its height.</summary>
    class AgentsView : Panel
    {
        readonly AgentsModel m; readonly double s; int y;
        const string Checks = "Claude checks each change before it goes in. With no Claude on this computer, Telic asks you.";

        public AgentsView(AgentsModel m, double scale) { this.m = m; s = scale; Width = S(460); Build(); }
        int S(double v) { return (int)Math.Round(v * s); }

        /// <summary>Draw it again. The keyboard stays on the same button when that button is still there; else it goes to the first one.</summary>
        public void Build()
        {
            var form = FindForm(); string had = ContainsFocus && form != null && form.ActiveControl != null ? form.ActiveControl.AccessibleName : null; bool focus = ContainsFocus;
            SuspendLayout();
            foreach (var c in Controls.Cast<Control>().ToList()) { Controls.Remove(c); c.Dispose(); }
            var a = m.One == null ? null : m.List.Find(x => x.Id == m.One);
            var title = Ui.Lbl(a == null ? "Who does the work" : a.Name, 18 * s, true, Theme.Ink); title.AutoEllipsis = true; Put(this, title, S(13), S(12), S(393), S(26));
            var line = Ui.Say("link", a == null ? "The links of this computer" : a.By, 12 * s, false, Theme.Mute, s); line.Tint = Theme.Accent; Put(this, line, S(16), S(40), S(390), S(18));
            Ui.Tip(title, title.Text); Ui.Tip(line, "A link is for the whole computer. Each Telic page has its own choice.");
            var back = Ui.GhostBtn("back", s, Theme.Mute, 28, 14); back.BackColor = Theme.Ghost; back.AccessibleName = a == null ? "Back to Settings" : "Back to the list"; Ui.Tip(back, back.AccessibleName + " (Esc)");
            back.Click += (o, e) => m.Back(); Put(this, back, S(416), S(14), S(28), S(28));
            y = S(68);
            if (a == null) All(); else One(a);
            if (m.Trouble != null) Box("failed", m.Trouble, Theme.Agent);
            Height = y + S(4);
            ResumeLayout();
            if (focus) (Buttons(this).FirstOrDefault(b => b.AccessibleName == had) ?? back).Focus();
        }

        static IEnumerable<Button> Buttons(Control c) { return c.Controls.Cast<Control>().SelectMany(k => k is Button && k.Enabled && k.TabStop ? new[] { (Button)k } : Buttons(k)); }
        /// <summary>For the check: the button whose name starts so, or null when it is not there or is off.</summary>
        public static Button Part(Control on, string name) { return Buttons(on).FirstOrDefault(b => (b.AccessibleName ?? "").StartsWith(name)); }

        static void Put(Control on, Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); on.Controls.Add(c); }

        Panel Well(int h) { var p = new Panel { BackColor = Theme.Well }; Put(this, p, S(12), y, S(436), h); Ui.RoundCtl(p, S(8)); return p; }
        void Line(Control on, int at) { Put(on, new Panel { BackColor = Theme.Edge }, S(12), at, on.Width - S(24), 1); }

        Pill Soft(string ico, string text, Color ink, string tip, Color under, Action go)
        {
            var b = new Pill { Ico = ico, IconPx = S(14), Text = text, Font = Ui.F(13 * s, true), ForeColor = ink, Back = Theme.Over(Theme.Ink, 0.09, under), BackColor = under, AccessibleName = text };
            b.Fit(S(13), S(5), S(420)); Ui.Tip(b, tip); b.Click += (o, e) => go();
            return b;
        }

        /// <summary>A button that is off. Windows shows no hover text on it, so the panel behind it has the text.</summary>
        static Control Off(Pill b, string tip) { var p = new Panel { BackColor = b.BackColor, Size = b.Size }; b.Enabled = false; b.Dock = DockStyle.Fill; p.Controls.Add(b); Ui.Tip(p, tip); return p; }

        void Box(string ico, string text, Color ink)
        {
            var i = new IconText { Ico = ico, IconPx = S(14), ForeColor = ink }; Put(this, i, S(16), y + 1, S(15), S(16));
            var l = Ui.Lbl(text, 12 * s, false, ink); int w = S(460 - 37 - 16), h = CardView.TextHeight(text, l.Font, w); Put(this, l, S(37), y, w, h); y += h + S(10);
        }

        static string Sub(AgentLink a, AgentsModel m)
        {
            var st = m.State(a.Id); if (st.Kind != LinkKind.Linked) return a.By;
            var at = st.At.ToLocalTime(); return "Checked " + at.ToString("MMM d") + ", " + at.ToString("t");
        }

        void All()
        {
            var well = Well(0); int at = 0;
            foreach (var x in m.List)
            {
                var a = x; if (at > 0) { Line(well, at); at++; }
                var r = new AgentRow(a, a.Name, Sub(a, m), m, false, well.Width, s, "Open " + a.Name + ": its link, and a check"); r.Location = new Point(0, at); r.Click += (o, e) => m.Go(true, a.Id);
                well.Controls.Add(r); at += r.Height;
            }
            well.Height = at; y += at + S(12);
            if (m.Use != "claude") Box("done", Checks, Theme.Mute);
            var b = Soft("copy", m.Copied == "*" ? "Copied" : "Link another AI", Theme.Ink, "Copies the link instructions. Paste them to any AI agent on this computer.", Theme.Surface, () => m.Copy("*"));
            Put(this, b, S(448) - b.Width, y, b.Width, b.Height); y += b.Height + S(12);
            if (m.Copied == "*") Box("copy", "Copied. Paste it to your AI agent. It shows here when it is linked.", Theme.Mute);
        }

        void One(AgentLink a)
        {
            var st = m.State(a.Id); bool busy = m.Checking == a.Id, none = st.Kind == LinkKind.None, linked = st.Kind == LinkKind.Linked;
            var well = Well(0); int w = well.Width, at = S(16) + S(56) + S(10);
            well.Paint += (o, e) => AgentRow.Mark(e.Graphics, a, new RectangleF((w - S(56)) / 2f, S(16), S(56), S(56)));
            Action<List<Control>, int> middle = (l, gap) => { int x = (w - l.Sum(b => b.Width) - gap * (l.Count - 1)) / 2; foreach (var b in l) { b.Location = new Point(x, at); well.Controls.Add(b); x += b.Width + gap; } at += l[0].Height + S(10); };
            middle(AgentRow.Badges(a, m, true, s).Cast<Control>().ToList(), S(4));
            string words = busy ? "This can take up to 3 minutes." : none ? "Give the instructions to " + a.Name + ". It sets up the link by itself." : st.Kind == LinkKind.New ? "Telic starts it with a small test, to prove that the link works."
                : linked ? Sub(a, m) + "." : a.IsScript ? st.Why : "It said: " + st.Why;
            var t = Ui.Lbl(words, 12 * s, false, Theme.Mute); t.TextAlign = ContentAlignment.TopCenter; int th = CardView.TextHeight(words, t.Font, w - S(32)); Put(well, t, S(16), at, w - S(32), th); at += th + S(6);

            var row = new List<Control>();
            if (busy) row.Add(Soft("cancel", "Cancel", Theme.Ink, "Stop this check", Theme.Well, m.StopCheck));
            else if (!none && !a.IsScript)
            {
                bool wait = m.Checking != null; var b = Soft(linked ? "working" : "link", linked ? "Check again" : "Check link", wait ? Theme.Mute : linked ? Theme.Ink : Theme.Accent, "Starts " + a.Name + " with a small test. It uses a little of your plan.", Theme.Well, () => m.StartCheck(a));
                row.Add(wait ? Off(b, "Another check runs now. Wait for its end.") : b);
            }
            if (a.Id != "claude" && !busy) row.Add(Soft("copy", "Copy instructions", none || a.IsScript ? Theme.Accent : Theme.Ink, "Copies the link instructions. Paste them to " + a.Name + ".", Theme.Well, () => m.Copy(a.Id)));
            middle(row, S(8));
            well.Height = at + S(6); y += well.Height + S(12);

            if (m.Copied == a.Id) Box("copy", "Copied. Paste it to " + a.Name + ". This changes when the link is there.", Theme.Mute);
            if (a.Id != "claude" && (m.IsLinked(a.Id) || a.Id == m.Use)) Goes(a);
            if (a.Id != m.Use && m.CanUse(a))
            {
                bool ready = m.Ready(a); var b = Soft("", "Use " + a.Name, ready ? Theme.Accent : Theme.Mute, a.Name + " gets each new note from this app, and the notes that wait now", Theme.Surface, () => m.Choose(a)); int h = b.Height + S(4);
                Put(this, ready ? b : Off(b, "Choose a project first"), S(12), y, S(436), h);
                y += h + S(12);
            }
            else if (a.Id == m.Use && a.Id != "claude" && !m.IsLinked(a.Id)) Box("failed", "New notes wait until the link of " + a.Name + " works.", Theme.Agent);
        }

        /// <summary>Design A: three rows that say what leaves the computer.</summary>
        void Goes(AgentLink a)
        {
            string f = m.Project(a.Id); var head = Ui.Lbl("What goes to " + a.Company, 14 * s, true, Theme.Ink); head.AutoEllipsis = true; Put(this, head, S(13), y, S(431), S(20)); y += S(26); Ui.Tip(head, "What leaves this computer when " + a.Name + " does the work");
            int h = S(50); var well = Well(3 * h + 2);
            Row(well, 0, "note", "Your notes and replies", "Also the app, window, page address and text of the part", "Each new note from this app, and the notes that wait now.", well.Width); Line(well, h);
            Row(well, h + 1, "picture", "The picture of the part", m.Picture ? "A small picture, not the whole screen" : "Off in Settings: no picture goes", "You can turn pictures off in Settings", well.Width); Line(well, 2 * h + 1);
            var b = Soft("", f == null ? "Choose" : "Change", f == null ? Theme.Accent : Theme.Ink, "Choose the project folder", Theme.Well, () => PickFolder(a)); b.AccessibleName = f == null ? "Choose the project" : "Change the project";
            int x = well.Width - S(12) - b.Width; b.Location = new Point(x, 2 * h + 2 + (h - b.Height) / 2); well.Controls.Add(b);
            Row(well, 2 * h + 2, "folder", f == null ? "A copy of one project" : "A copy of " + AgentLinks.FolderName(f), f ?? "Your own files stay as they are", a.Name + " can read every file of the last commit. It works in a copy.", x);
            y += well.Height + S(12); Box("done", Checks, Theme.Mute);
        }

        void Row(Panel on, int at, string ico, string title, string sub, string tip, int width)
        {
            var r = new Panel { BackColor = Theme.Well, AccessibleName = title + ". " + sub, AccessibleRole = AccessibleRole.StaticText };
            r.Paint += (o, e) =>
            {
                const TextFormatFlags one = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter; int x = S(42), w = r.Width - x - S(8);
                IconArt.Draw(e.Graphics, ico, new RectangleF(S(13), (r.Height - S(18)) / 2f, S(18), S(18)), Theme.Accent);
                using (var f = Ui.F(14 * s, true)) TextRenderer.DrawText(e.Graphics, title, f, new Rectangle(x, S(6), w, S(20)), Theme.Ink, one | TextFormatFlags.EndEllipsis);
                using (var f = Ui.F(12 * s, false)) TextRenderer.DrawText(e.Graphics, sub, f, new Rectangle(x, S(26), w, S(17)), Theme.Mute, one | (sub.Contains("\\") ? TextFormatFlags.PathEllipsis : TextFormatFlags.EndEllipsis));
            };
            Put(on, r, 0, at, width, S(50)); Ui.Tip(r, tip);
        }

        void PickFolder(AgentLink a)
        {
            using (var d = new FolderBrowserDialog { ShowNewFolderButton = false, Description = "Choose the project. " + a.Name + " gets a copy of its last commit, and " + a.Company + " can read it.", SelectedPath = m.Project(a.Id) ?? "" })
                if (d.ShowDialog(FindForm()) == DialogResult.OK) m.Pick(a, d.SelectedPath);
        }
    }
}
