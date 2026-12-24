using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Telic
{
    partial class Controller
    {
        /// <summary>A Controller on a made-up store, with one request in every state. For the pictures and the check.</summary>
        public static Controller DemoDesk(string root, string picture)
        {
            const string sf = "desktop"; var st = new Store(root); var now = DateTime.UtcNow;
            Func<double, string> at = min => Clock.Iso(now.AddMinutes(-min));
            Func<string, string, double, string, Dictionary<string, object>> note = (text, part, min, app) => Json.Dict("id", Limits.NewId(), "text", text, "created", at(min), "status", "sent", "parts", new List<object> { Json.Dict(
                "id", "ax:demo.exe:" + part, "name", part, "kind", "control", "surface", sf, "location", app, "selector", "uia:demo.exe|Window[0]/Button[0]",
                "box", Json.Dict("x", 200, "y", 200, "w", 120, "h", 40, "unit", "surface-px", "viewport", Json.Dict("w", 1440, "h", 900)),
                "state", Json.Dict("app", app, "bundle_id", "demo.exe", "window", app, "role", "Button", "display", Json.Dict("index", 0, "origin", Json.Dict("x", 0, "y", 0), "scale", 1))) });
            Func<Dictionary<string, object>, string> id = n => (string)n["id"];
            Action<string, object> json = (path, o) => Store.WriteAtomic(path, Json.Write(o));
            Action<Dictionary<string, object>, object[][]> thread = (n, ms) => json(st.ThreadPath(sf, id(n)), Json.Dict("note", id(n), "messages", ms.Select((m, i) => (object)Json.Dict("id", "m" + i, "from", m[0], "text", m[1], "at", at(Convert.ToDouble(m[2])))).ToList()));
            const string trip = "Trip Planner", budget = "Budget";
            var asks = note("Put the legend where I can see it", "Map legend", 2, trip); var working = note("Dark mode for the sidebar", "Sidebar", 6, trip); var done = note("The total is hard to read", "Total", 20, trip);
            var failed = note("Use my recording for the intro", "Play button", 60, trip); var dropped = note("Add a second map", "Map", 90, trip); var answered = note("Why is this column empty?", "Column C", 130, budget);
            var seen = note("The button color is too pale", "Book button", 200, trip); var old1 = note("Columns need more space", "Table", 3000, budget); var old2 = note("Move the search field to the top", "Search field", 4400, trip);
            var wait1 = note("Make the search field wider, and keep the filter next to it", "Search field", 1, trip); var wait2 = note("Bigger dates", "Calendar", 3, trip);
            if (picture != null)
            {
                string shot = st.ShotPath(sf, "failed.png"); Directory.CreateDirectory(Path.GetDirectoryName(shot)); File.Copy(picture, shot);
                ((Dictionary<string, object>)RequestBook.PartsOf(failed)[0]["state"])["picture"] = "shots/failed.png";
            }
            st.SaveSent(sf, new List<Dictionary<string, object>> { old2, old1, seen, answered, dropped, failed, done, working, asks });
            st.SaveQueue(sf, new List<Dictionary<string, object>> { wait2, wait1 });
            var rows = new[] { Tuple.Create(old2, "DONE", "It is above the list now"), Tuple.Create(old1, "DONE", ""), Tuple.Create(seen, "DONE", "The blue is darker"), Tuple.Create(answered, "DONE", "The column filled"), Tuple.Create(dropped, "DROPPED", ""),
                Tuple.Create(failed, "FAILED", ""), Tuple.Create(done, "DONE", ""), Tuple.Create(working, "WORKING", ""), Tuple.Create(asks, "WORKING", "") };
            Store.WriteAtomic(st.LedgerPath(sf), "## Rows\n| # | Request | Status | Where |\n|---|---|---|---|\n" + string.Join("\n", rows.Select(r => "| " + id(r.Item1) + " | x | " + r.Item2 + " | " + r.Item3 + " |").ToArray()));
            json(st.CollectedPath(sf), Json.Dict("ids", rows.Select(r => (object)id(r.Item1)).ToList()));
            thread(working, new[] { new object[] { "agent", "I will add it to the sidebar and the toolbar.", 5 } });
            thread(done, new[] { new object[] { "agent", "I will make the number larger and the line shorter.", 18 }, new object[] { "agent", "The total is one size larger, and each line is shorter. Look right?", 11 } });
            thread(failed, new[] { new object[] { "agent", "I could not find a recording in the project folder. Where is it?", 57 } });
            thread(answered, new[] { new object[] { "person", "And in May?", 100 }, new object[] { "agent", "May has no costs yet, so the cell stays empty.", 98 } });
            thread(old1, new[] { new object[] { "agent", "Each one has about a third more room.", 2990 } });
            json(Path.Combine(st.AskDir(sf), "q-1.json"), Json.Dict("id", "q-1", "text", "I can put it next to the map, or on top of it at the left. Which one?", "point", id(asks), "choices", new List<object> { "Next to the map", "On top, at the left" }, "created", at(1)));
            Func<RequestState?, double, double?, Mark> mark = (end, sent, ended) => new Mark { SentAt = at(sent), End = end, EndAt = ended == null ? null : at(ended.Value) };
            var marks = new Dictionary<string, Mark> { { id(old2), mark(RequestState.Done, 4399, 4390) }, { id(old1), mark(RequestState.Done, 2999, 2989) }, { id(seen), mark(RequestState.Done, 199, 180) }, { id(answered), mark(null, 129, null) },
                { id(dropped), mark(RequestState.Dropped, 89, 80) }, { id(failed), mark(RequestState.Failed, 59, 55) }, { id(done), mark(RequestState.Done, 19, 12) }, { id(working), mark(null, 5.5, null) }, { id(asks), mark(null, 1.8, null) } };
            marks[id(old2)].Cleared = at(4300); marks[id(old1)].Cleared = at(2900); marks[id(seen)].Keep = true; marks[id(seen)].Seen = true; marks[id(answered)].Base = "DONE|The column filled";
            json(st.RequestsPath(sf), Json.Dict("surface", sf, "updated", at(0), "requests", marks.ToDictionary(kv => kv.Key, kv => (object)kv.Value.ToJson())));
            st.SaveAppState(new List<string> { "m:" + sf + "/" + id(failed) + "/m0", "m:" + sf + "/" + id(answered) + "/m1", "m:" + sf + "/" + id(working) + "/m0", "m:" + sf + "/" + id(done) + "/m0", "m:" + sf + "/" + id(old1) + "/m0", "d:" + sf + "/" + id(seen), "d:" + sf + "/" + id(done) });
            var c = new Controller(st) { Quiet = true }; var h = c.sync.Handle;      // Check link gives its answer to this thread
            return c;
        }

        public string DemoId(string text) { var r = Book.Requests.Find(x => x.Text.StartsWith(text)); return r == null ? "" : r.Id; }
        public Store DemoStore { get { return store; } }
        public CommentForm DemoComment { get { return comment; } }
        public SettingsForm DemoSettings { get { return setForm; } }
        public void DemoLook() { Look(); }
        /// <summary>Another AI has these requests, as mcp/other_ai.py writes it.</summary>
        public void DemoOther(string ai, params string[] ids) { Store.WriteAtomic(store.OtherPath("desktop"), Json.Write(ids.ToDictionary(x => x.Split('/')[1], x => (object)Json.Dict("agent", ai, "todo", "")))); RefreshAll(); }
        public void DemoRingOther() { RingOther(false); }
        /// <summary>The cards as the app shows them, off the screen, in the order of their kinds.</summary>
        public List<CardForm> DemoCards() { PollCards(); return cards.Values.OrderBy(c => c.Item.Kind).ToList(); }
        /// <summary>Close every window of this store: one that is still open when the program ends can fail in the last moment.</summary>
        public void DemoClose() { foreach (var k in cards.Keys.ToList()) CloseCard(k); if (comment != null) comment.Dispose(); if (panel != null) panel.Dispose(); if (setForm != null) setForm.Close(); }
        public void DemoKeys() { Ui.OnEscape = EscapeFrom; }
        public void DemoNewBox() { NewComment(new Rectangle(0, 0, 10, 10)); }

        /// <summary>The Requests panel and its conversations, with the names of the Mac pictures. Returns how many.</summary>
        int RequestsPng(string dir, string mode, string picture)
        {
            int n = 0; string root = Path.Combine(Path.GetTempPath(), "telic-panels-" + Guid.NewGuid().ToString("N"));
            var d = DemoDesk(root, picture);
            try
            {
                d.ShowRequests(); var p = d.panel;
                Action<string> shot = name => { d.RefreshAll(); PanelShot(p, Path.Combine(dir, name + "-" + mode + ".png")); n++; };
                shot("requests");
                p.SetTab(RequestTab.Needs); shot("requests-for-you"); p.SetTab(RequestTab.All);
                p.Picked = new HashSet<string> { d.DemoId("Make the search"), d.DemoId("The total"), d.DemoId("Use my") }; p.RowCursor = d.DemoId("The total"); p.Redraw(); shot("requests-picked");
                p.RowCursor = null; d.DeleteRequests(new[] { d.DemoId("Dark mode") }); shot("requests-undo"); d.UndoLast();
                p.SetTab(RequestTab.Cleared); shot("requests-cleared"); p.SetTab(RequestTab.All);
                foreach (var t in new[] { new[] { "talk-done", "The total" }, new[] { "talk-asks", "Put the legend" }, new[] { "talk-failed", "Use my" }, new[] { "talk-waiting", "Make the search" }, new[] { "talk-cleared", "Columns" } })
                {
                    string id = d.DemoId(t[1]); d.OpenTalk(id);
                    if (t[0] == "talk-failed") { d.DraftOf(id).Text = "It is in the Media folder"; d.DraftOf(id).Error = "Not saved: The thread file is damaged. Nothing was written."; p.SyncField(); p.Redraw(); }
                    shot(t[0]); d.BackToList();
                }
                // A long conversation in the same panel: the head and the reply field stay where they are.
                string busy = d.DemoId("Dark mode");
                for (int i = 0; i < 6; i++) d.store.AddPersonMessage("desktop", busy.Split('/')[1], i % 2 == 0 ? "And the toolbar & the menu, please. They have the same grey on every page, and I would like them to follow the sidebar." : "Also https://example.org/a/very/long/address/that/has/no/space/in/it/at/all/and/goes/on/for/a/while");
                d.OpenTalk(busy); shot("talk-long"); d.BackToList();
                d.DemoOther("gemini", busy, d.DemoId("Put the legend")); shot("requests-gemini"); d.OpenTalk(d.DemoId("Put the legend")); shot("talk-gemini"); d.BackToList();
                d.store.SaveAppState(d.store.AppState(), "queue.json was damaged. It is kept as queue.damaged-1800000000.json");
            }
            finally { d.panel.Dispose(); }
            var e = new Controller(d.store) { Quiet = true };
            e.ShowRequests(); PanelShot(e.panel, Path.Combine(dir, "requests-notice-" + mode + ".png")); n++; e.panel.Dispose();
            Directory.Delete(root, true);
            var none = new Controller(new Store(root)) { Quiet = true };
            none.ShowRequests(); PanelShot(none.panel, Path.Combine(dir, "requests-empty-" + mode + ".png")); n++; none.panel.Dispose();
            return n;
        }

        /// <summary>The panel with its round corners on a plain color, as the Mac pictures have it.</summary>
        static void PanelShot(Form f, string path)
        {
            Pump(60);
            using (var bmp = new Bitmap(f.Width, f.Height)) using (var o = new Bitmap(f.Width + 32, f.Height + 32))
            {
                f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
                using (var g = Graphics.FromImage(o)) using (var b = new TextureBrush(bmp)) using (var p = new GraphicsPath())
                {
                    g.Clear(Color.FromArgb(140, 158, 179)); g.SmoothingMode = SmoothingMode.AntiAlias; b.TranslateTransform(16, 16);
                    int w = f.Width, h = f.Height, d = 28; p.AddArc(16, 16, d, d, 180, 90); p.AddArc(16 + w - d, 16, d, d, 270, 90); p.AddArc(16 + w - d, 16 + h - d, d, d, 0, 90); p.AddArc(16, 16 + h - d, d, d, 90, 90); p.CloseFigure();
                    g.FillPath(b, p);
                }
                o.Save(path, ImageFormat.Png);
            }
        }
    }

    /// <summary>
    /// --requests-check: the keys of the Requests panel, the typed words and the row that counts as seen, in the real panel, off the screen.
    /// The keys go to this program's own window through the real message path: no other app gets one, and no other app loses the keyboard.
    /// --break sends no key and no click, so the checks must fail. Exit code 0 is PASS.
    /// </summary>
    static class RequestsCheck
    {
        /// <summary>Settings, who does the work: the rules of the screen, with made-up links in a temporary folder. No AI starts: where.exe of Windows takes the place of one.</summary>
        static void Agents(string root, Action<string, double> desk, Func<Controller> now, Action<Keys> key, Action<string, bool> check, bool breakIt)
        {
            string links = Path.Combine(root, "links"), project = Path.Combine(root, "my-website"); Directory.CreateDirectory(links); Directory.CreateDirectory(project);
            Environment.SetEnvironmentVariable("TELIC_AGENTS_DIR", links); Environment.SetEnvironmentVariable("TELIC_AI_WORK", Path.Combine(root, "ai-work"));
            desk("agents", 1); var c = now(); string why; c.Book.Send(null, DateTime.UtcNow, out why); c.Panel.Hide(); c.ShowSettings(); var set = c.DemoSettings; var m = c.Agents; Application.DoEvents();
            Func<string, bool> on = name => AgentsView.Part(set, name) != null;
            Action<string> press = name => { var b = AgentsView.Part(set, name); if (b != null) { b.Focus(); key(Keys.Enter); Application.DoEvents(); } };
            Func<string, string> saved = k => Json.Str(Json.Parse(Store.Read(c.DemoStore.SettingsPath) ?? ""), k);
            Action look = () => { m.Look(); Application.DoEvents(); };

            press("Claude does the work"); check("the row at the top of Settings opens the list of the AIs", m.Open && on("Gemini. Not linked"));
            press("Gemini"); check("a row opens the page of its AI, with no Use and no check before the link", m.One == "gemini" && on("Copy instructions") && !on("Check link") && !on("Use Gemini"));
            Store.WriteAtomic(Path.Combine(links, "agents.json"), Json.Write(Json.Dict("gemini", Json.Dict("name", "Gemini", "start", new List<object> { Path.Combine(Environment.SystemDirectory, "where.exe"), "{brief}" })))); look();
            check("a new link shows by itself, and Use waits for a check", !breakIt && on("Check link") && !on("Use Gemini"));
            press("Check link"); bool busy = m.Checking == "gemini"; for (int i = 0; i < 200 && m.Checking != null; i++) { System.Threading.Thread.Sleep(50); Application.DoEvents(); }
            check("Check link starts the program, and a wrong answer is a failed link", busy && m.Checking == null && m.State("gemini").Kind == LinkKind.Failed && !on("Use Gemini"));
            var gemini = m.List.Find(a => a.Id == "gemini"); Store.WriteAtomic(Path.Combine(links, "agent-checks.json"), Json.Write(Json.Dict("gemini", Json.Dict("at", 1798120000000, "cmd", gemini.Command)))); look();
            check("Use is off until a project is chosen", !breakIt && on("Check again") && on("Choose the project") && !on("Use Gemini"));
            m.Pick(gemini, project); Application.DoEvents(); check("a folder with no git history is refused with the reason", !breakIt && (m.Trouble ?? "").Contains("git history") && !on("Use Gemini"));
            File.WriteAllText(Path.Combine(project, "a.txt"), "x"); AgentLinks.Git(project, "init", "-q"); AgentLinks.Git(project, "add", "-A"); AgentLinks.Git(project, "-c", "user.name=t", "-c", "user.email=t@t", "-c", "commit.gpgsign=false", "commit", "-qm", "one");
            m.Pick(gemini, project); Application.DoEvents(); check("a chosen project waits for the Use button", !breakIt && m.Trouble == null && on("Use Gemini") && saved("agent") == null && m.Use == "claude");
            int rings = c.QuietRings; press("Use Gemini"); check("Use saves the AI and its project, and rings for the notes that wait", saved("agent") == "gemini" && saved("agent_folder") == project && c.QuietRings == rings + 1);
            c.SaveSettings(false, true, "system", "", ""); check("a change of another setting keeps both", saved("agent") == "gemini" && saved("agent_folder") == project);
            key(Keys.Escape); Application.DoEvents(); bool list = m.Open && m.One == null; key(Keys.Escape); Application.DoEvents(); check("Escape goes back to the list, then to Settings, and the row has the new name", list && !m.Open && on("Gemini does the work"));
            Store.WriteAtomic(Path.Combine(links, "agents.json"), "{}"); look(); press("Gemini does the work"); press("Claude"); rings = c.QuietRings; press("Use Claude");
            check("Claude needs no check and is always the way back", saved("agent") == null && saved("agent_folder") == project && c.QuietRings == rings + 1 && m.Use == "claude" && !breakIt);
            foreach (var f in Directory.GetFiles(project, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);      // git makes its files read-only
        }

        public static int Run(bool breakIt)
        {
            string root = Path.Combine(Path.GetTempPath(), "telic-requests-" + Guid.NewGuid().ToString("N")); int fails = 0;
            Theme.Force = false; Controller c = null;
            try
            {
                c = Controller.DemoDesk(root, null); c.ShowRequests(); var p = c.Panel;
                Action<string, bool> check = (what, ok) => { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) fails++; };
                Action<Keys> key = k =>
                {
                    if (breakIt) return;
                    var was = new byte[256]; Native.GetKeyboardState(was); var now = (byte[])was.Clone();
                    now[0x10] = (byte)((k & Keys.Shift) != 0 ? 0x80 : 0); now[0x11] = (byte)((k & Keys.Control) != 0 ? 0x80 : 0); now[0x12] = 0; Native.SetKeyboardState(now);      // of this thread only
                    Native.PostMessage(Native.GetFocus(), 0x0100, new IntPtr((int)(k & Keys.KeyCode)), IntPtr.Zero); Application.DoEvents();
                    Native.SetKeyboardState(was); c.RefreshAll(); p.SpotBox("");      // as a paint does: the next key meets the buttons that are on show now
                };
                Action<string> type = s => { if (breakIt) return; foreach (char ch in s) Native.PostMessage(Native.GetFocus(), 0x0102, new IntPtr(ch), IntPtr.Zero); Application.DoEvents(); };
                Action<string> click = spot =>
                {
                    if (breakIt) return;
                    var r = p.SpotBox(spot); var at = new IntPtr((r.Y + r.Height / 2) << 16 | (r.X + r.Width / 2));
                    Native.PostMessage(p.Handle, 0x0201, new IntPtr(1), at); Native.PostMessage(p.Handle, 0x0202, IntPtr.Zero, at); Application.DoEvents(); c.RefreshAll();
                };
                Func<string, string> thread = x => string.Join("|", c.DemoStore.Thread("desktop", x.Split('/')[1]).Select(m => m.Text).ToArray());
                Application.DoEvents();
                string first = p.List.Rows[0].Id, second = p.List.Rows[1].Id, total = c.DemoId("The total"), legend = c.DemoId("Put the legend"), dark = c.DemoId("Dark mode"); int n = p.List.Rows.Count;

                key(Keys.Down); key(Keys.Down); key(Keys.Up); check("the arrow keys move in the list", p.RowCursor == first);
                key(Keys.Space); key(Keys.Down); key(Keys.Space); check("Space picks two rows", p.Picked.SetEquals(new[] { first, second }));
                key(Keys.Back); check("Backspace deletes them, with Undo", p.List.Rows.Count == n - 2 && c.Book.Undo != null && c.Book.Undo.Text == "Deleted 2");
                check("the keyboard is still in the panel after Delete", p.ContainsFocus && c.Book.Undo != null);
                key(Keys.Control | Keys.Z); check("Ctrl+Z brings them back", p.List.Rows.Count == n && c.Book.Undo == null && !breakIt);
                key(Keys.Control | Keys.A); check("Ctrl+A picks all", p.List.All == true); key(Keys.Control | Keys.A); check("Ctrl+A again picks none", p.List.All == false && !breakIt);
                click("pick:" + second); check("a click on a check box picks one", p.Picked.SetEquals(new[] { second }) && p.OpenId == null); click("pick:" + second);
                check("the rows on the screen are measured", p.VisibleRows().Count >= 4 && p.VisibleRows().Count < n);

                for (int i = 0; i < n && p.RowCursor != total; i++) key(Keys.Down);
                key(Keys.Enter); check("Enter opens the conversation", p.OpenId == total); check("the reply field has the keyboard", p.FieldHasKeyboard);
                var send = p.SpotBox("reply"); var back = p.SpotBox("list"); var size = p.Size;
                type("half typed"); check("the words are in the field", c.DraftOf(total).Text == "half typed" && p.FieldText == "half typed");
                key(Keys.Control | Keys.Back); check("Ctrl+Backspace deletes a word there, not the request", p.FieldText == "half " && c.Book.Find(total) != null); type("typed");
                key(Keys.Escape); check("Escape goes back to the list, from the reply field", p.OpenId == null && p.Visible && !breakIt);
                c.OpenTalk(dark); check("another request does not get the words", p.FieldText == "" && c.DraftOf(dark).Text == "" && !breakIt);
                key(Keys.Control | Keys.Back); check("Ctrl+Backspace deletes an open request", c.Book.Find(dark) == null && p.OpenId == null); if (c.Book.Undo != null) c.UndoLast();
                c.DeleteRequests(new[] { total }); c.UndoLast(); c.OpenTalk(total); check("Undo gives back the typed words", p.FieldText == "half typed");
                key(Keys.Enter); check("Enter sends the reply and opens the request again", c.Book.Find(total).State == RequestState.Working && thread(total).EndsWith("|half typed"));
                check("the field is empty and keeps the keyboard", p.FieldText == "" && p.FieldHasKeyboard && !breakIt);
                type(new string('x', 1001)); key(Keys.Enter); check("a reply over 1,000 characters comes back with the reason", p.FieldText.Length == 1001 && (c.DraftOf(total).Error ?? "").Contains("1,000") && !thread(total).Contains("xx"));
                check("the panel and its buttons do not move with the length of the text", p.Size == size && p.SpotBox("reply") == send && p.SpotBox("list") == back && !breakIt);
                key(Keys.Escape);

                c.OpenTalk(legend);
                for (int i = 0; i < 9 && c.DemoStore.Questions("desktop")[0].Answer == null && !breakIt; i++) { if (p.FocusKey == "choice:On top, at the left") key(Keys.Enter); else key(Keys.Tab); }
                check("Tab reaches a choice, and Enter answers with it", c.DemoStore.Questions("desktop")[0].Answer == "On top, at the left" && thread(legend) == ""); key(Keys.Escape);

                click("tab:Finished"); check("a click on a tab opens it", p.Tab == RequestTab.Finished); key(Keys.Control | Keys.K); check("Ctrl+K clears the finished ones", c.Book.Requests.Count(r => !r.Cleared && r.State.Ended()) == 0);
                key(Keys.Right); check("the right arrow goes to Cleared", p.Tab == RequestTab.Cleared); key(Keys.Down); string row = p.RowCursor; key(Keys.Space); key(Keys.Control | Keys.B); check("Ctrl+B brings one back", row != null && !c.Book.Find(row).Cleared);
                for (int i = 0; i < 3; i++) key(Keys.Left); check("the left arrow goes to Waiting", p.Tab == RequestTab.Waiting);

                string wide = c.DemoId("Make the search"); c.OpenTalk(wide); key(Keys.Control | Keys.E); check("Ctrl+E puts the words of a waiting request in the comment box", c.DemoComment != null && c.DemoComment.Words.StartsWith("Make the search") && !p.Visible);
                if (c.DemoComment != null) { c.DemoComment.EditWords("Search field", "Make it narrow"); c.DemoComment.DoSend(); }
                check("Save changes the words, and it keeps waiting", c.Book.Find(wide).Text == "Make it narrow" && c.Book.Find(wide).Queued && c.DemoComment == null); c.ShowRequests();
                key(Keys.Control | Keys.Enter); check("Ctrl+Enter sends the waiting requests", c.DemoStore.Queue("desktop").Count == 0);
                check("the keyboard is still in the panel after Send", p.ContainsFocus && c.DemoStore.Queue("desktop").Count == 0); key(Keys.Escape); check("Escape closes the list", !p.Visible);

                // a second store: the words of the person change or go only when the person means it
                Action<string, double> desk = (name, scale) => { c.DemoClose(); c = Controller.DemoDesk(Path.Combine(root, name), null); c.QuietScale = scale; c.ShowRequests(); p = c.Panel; Application.DoEvents(); };
                Action<string> tabTo = spot => { for (int i = 0; i < 60 && p.FocusKey != spot && !breakIt; i++) key(Keys.Tab); };
                desk("two", 1); string w1 = c.DemoId("Make the search"), w2 = c.DemoId("Bigger dates"), fail = c.DemoId("Use my"); dark = c.DemoId("Dark mode");
                key(Keys.Down); check("a screen reader hears the row of the arrow keys", ((p.AccessibilityObject.GetFocused() ?? p.AccessibilityObject).Name ?? "").StartsWith("Make the search")); key(Keys.Tab);
                var heard = p.AccessibilityObject.GetFocused(); check("a screen reader hears the button that Tab is on", heard != null && p.FocusKey != null && heard.Bounds == p.RectangleToScreen(p.SpotBox(p.FocusKey)));
                c.DemoNewBox(); var box = c.DemoComment; box.EditWords("New part", "New words"); c.OpenTalk(w1); key(Keys.Control | Keys.E);
                check("Ctrl+E leaves an open comment box alone", !breakIt && c.DemoComment == box && box.Words == "New words"); c.EndPoint("check"); if (!p.Visible) c.ShowRequests(); c.BackToList();
                click("pick:" + w1); tabTo("send"); key(Keys.Enter); key(Keys.Enter); check("a second Enter on Send 1 does not send the others", c.DemoStore.Queue("desktop").Count == 1 && c.Book.Find(w2).Queued);
                click("pick:" + fail); tabTo("clear"); key(Keys.Enter); key(Keys.Enter); check("a second Enter on Clear 1 does not clear the others", c.Book.Find(fail).Cleared && c.Book.Requests.Count(r => !r.Cleared && r.State.Finished()) == 4);
                c.OpenTalk(dark); type("word"); key(Keys.Control | Keys.Back); key(Keys.Control | Keys.Back); check("Ctrl+Backspace after the last word does not delete the request", !breakIt && p.FieldText == "" && c.Book.Find(dark) != null && p.OpenId == dark);
                type("word"); key(Keys.Escape); c.OpenTalk(dark); key(Keys.Control | Keys.Back); check("the same after the words came back from the draft", !breakIt && p.FieldText == "" && c.Book.Find(dark) != null && p.OpenId == dark);
                if (c.Book.Undo != null) c.UndoLast(); c.OpenTalk(w2); key(Keys.Control | Keys.Enter); check("after Send now the reply field has the keyboard", !c.Book.Find(w2).Queued && p.OpenId == w2 && p.FieldHasKeyboard);

                desk("three", 1); fail = c.DemoId("Use my"); c.DemoLook(); c.DemoLook(); check("a new result stays new while its row is on the screen", c.Book.Find(fail).News && !breakIt);
                key(Keys.Escape); check("it counts as seen when the panel closes", !c.Book.Find(fail).News);
                foreach (double scale in new[] { 1.25, 1.5 })
                {
                    desk("scale" + scale.ToString(System.Globalization.CultureInfo.InvariantCulture), scale); total = c.DemoId("The total"); c.OpenTalk(total); send = p.SpotBox("reply"); back = p.SpotBox("list"); size = p.Size; type(new string('x', 1001)); key(Keys.Enter);
                    check("at " + scale * 100 + " percent they do not move too", (c.DraftOf(total).Error ?? "").Contains("1,000") && p.Size == size && p.SpotBox("reply") == send && p.SpotBox("list") == back && size.Width == (int)(392 * scale));
                }
                // the cards: the same draft as the conversation, and no word is lost
                desk("cards", 1); total = c.DemoId("The total"); legend = c.DemoId("Put the legend"); dark = c.DemoId("Dark mode"); p.Hide();
                Store.WriteAtomic(c.DemoStore.ThreadPath("desktop", dark.Split('/')[1]), Json.Write(Json.Dict("messages", new List<object> { Json.Dict("id", "new", "from", "agent", "text", "Half of it is dark now.", "at", Clock.Iso(DateTime.UtcNow)) }))); c.RefreshAll();
                Func<string, CardForm> card = id => c.DemoCards().Find(x => x.Item.Surface + "/" + x.Item.NoteId == id);
                check("only a question and a result float, not a progress reply", c.Book.Find(dark).Unread == 1 && card(dark) == null && card(legend) != null && card(total) != null && c.DemoCards().Count == 2);
                card(total).View.Part("Reply").Focus(); type("half typed"); check("the words on a card are the words of its request", c.DraftOf(total).Text == "half typed");
                c.Book.MarkRead(total); check("a card with a half-typed reply stays open", card(total) != null && !breakIt);
                c.DemoKeys(); key(Keys.Escape); check("Escape closes the card, and the words stay with the request", card(total) == null && c.DraftOf(total).Text == "half typed");
                c.PopReplies = false; check("Pop up replies off stops the cards", c.DemoCards().Count == 0); c.PopReplies = true;
                c.ShowRequests(); c.OpenTalk(total); check("the conversation has the words of the card", p.FieldText == "half typed"); c.BackToList(); p.Hide();
                card(legend).View.Part("Reply").Focus(); type(new string('x', 501)); key(Keys.Enter);
                check("an answer that is not saved stays on the card, with the reason", card(legend) != null && card(legend).View.Part("Reply").Text.Length == 501 && (c.DraftOf(legend).Error ?? "").Contains("500"));
                card(legend).View.Part("Answer Next to the map").Focus(); key(Keys.Enter); check("a choice answers the question and closes the card", c.DemoStore.Questions("desktop")[0].Answer == "Next to the map" && card(legend) == null);
                desk("hide", 1); legend = c.DemoId("Put the legend"); p.Hide(); card(legend).View.Part("Hide").Focus(); key(Keys.Enter); check("the hide button leaves the question in Requests", card(legend) == null && c.Book.Find(legend).State == RequestState.Asks);
                desk("late", 1); legend = c.DemoId("Put the legend"); p.Hide(); card(legend).View.Part("Reply").Focus(); type("On top");
                string row1 = "| " + legend.Split('/')[1] + " | x | ", table = c.DemoStore.LedgerPath("desktop"); Store.WriteAtomic(table, Store.Read(table).Replace(row1 + "WORKING", row1 + "DONE")); c.RefreshAll(); card(legend); int rings = c.QuietRings; bool done = c.Book.Find(legend).State == RequestState.Done;
                key(Keys.Enter); check("an answer on a card after the request ended is saved, and the worker is rung", done && c.DemoStore.Questions("desktop")[0].Answer == "On top" && c.QuietRings == rings + 1);
                desk("other", 1); legend = c.DemoId("Put the legend"); dark = c.DemoId("Dark mode"); c.DemoOther("gemini", legend, dark); p.Hide();
                check("a request of another AI has its name", !breakIt && StateLook.Of(c.Book.Find(dark)).Word == "With Gemini" && StateLook.Of(c.Book.Find(legend)).Tip == "Gemini needs your answer" && card(legend).Item.Ai == "gemini");
                rings = c.QuietRings; card(legend).View.Part("Answer Next to the map").Focus(); key(Keys.Enter); check("an answer on the card of another AI rings the worker", c.DemoStore.Questions("desktop")[0].Answer == "Next to the map" && c.QuietRings == rings + 1);
                rings = c.QuietRings; c.DemoRingOther(); bool still = c.QuietRings == rings; Store.WriteAtomic(c.DemoStore.OtherPath("desktop"), Json.Write(Json.Dict(dark.Split('/')[1], Json.Dict("agent", "gemini", "todo", "run")))); c.DemoRingOther();
                check("the ring at the start goes to a surface where another AI stopped in the middle", !breakIt && still && c.QuietRings == rings + 1);
                Agents(root, desk, () => c, key, check, breakIt);
                using (var f = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-10000, -10000), ShowInTaskbar = false }) using (var combo = new TelicCombo(1))
                {
                    combo.Items.AddRange(new object[] { "System", "Light", "Dark" }); combo.SelectedIndex = 0; f.Controls.Add(new Label { Text = "Appearance" }); f.Controls.Add(combo); f.Show(); combo.Focus(); key(Keys.Down);
                    check("a drop-down list in Settings has its name, and the arrow keys change it", combo.AccessibilityObject.Name == "Appearance" && combo.SelectedIndex == 1 && combo.AccessibilityObject.Value == "Light");
                }
                using (var low = new RequestsForm(c, 1.5, 728)) check("the panel is not higher than a small screen", low.Height <= 728 && !breakIt);
            }
            catch (Exception e) { Console.WriteLine("FAIL " + e.Message + "\n" + e.StackTrace); fails++; }
            finally { if (c != null) c.DemoClose(); Theme.Force = null; Ui.OnEscape = null; try { Directory.Delete(root, true); } catch (Exception) { } }
            Console.WriteLine(fails == 0 ? "REQUESTS CHECK PASS" : "REQUESTS CHECK FAIL (" + fails + ")");
            return fails == 0 ? 0 : 1;
        }
    }
}
