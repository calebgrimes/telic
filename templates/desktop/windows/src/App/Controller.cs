using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Telic
{
    /// <summary>The window that owns the Point key: a message-only window, never shown.</summary>
    class HotkeyWindow : NativeWindow
    {
        public event Action Pressed;
        int id;   // 0 = none; the ids 1 and 2 take turns, so a new key is tried while the old one still works
        /// <summary>Register a key. If it fails, the old key stays registered.</summary>
        public bool Register(PointKey k, out int error)
        {
            if (Handle == IntPtr.Zero) { var cp = new CreateParams(); cp.Parent = Native.HWND_MESSAGE; CreateHandle(cp); }
            int next = id == 1 ? 2 : 1;
            bool ok = Native.RegisterHotKey(Handle, next, k.Modifiers | 0x4000, k.VirtualKey);   // MOD_NOREPEAT
            error = ok ? 0 : System.Runtime.InteropServices.Marshal.GetLastWin32Error();
            if (ok) { if (id != 0) Native.UnregisterHotKey(Handle, id); id = next; }
            return ok;
        }
        public void Unregister() { if (Handle != IntPtr.Zero) { if (id != 0) Native.UnregisterHotKey(Handle, id); id = 0; DestroyHandle(); } }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && Pressed != null) Pressed();
            base.WndProc(ref m);
        }
    }

    /// <summary>The app: point mode, the comment box, the wait, the send, the wake and the cards.</summary>
    class Controller
    {
        readonly Store store;
        Settings settings;
        Routes routes;
        PointKey key;
        Wait wait;
        readonly HotkeyWindow hot = new HotkeyWindow();
        readonly Control sync = new Control();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        NotifyIcon tray;
        ChipForm chip;
        ListForm list;
        CommentForm comment;
        readonly List<OverlayForm> overlays = new List<OverlayForm>();
        public OverlayForm HintOverlay;
        public readonly List<Picked> PickedParts = new List<Picked>();
        List<Display> displays = new List<Display>();
        bool pointing;
        bool autoBlocked;
        string status; bool statusError; DateTime statusUntil = DateTime.MinValue;
        List<string> seen;
        bool firstRead = true;
        int tickCount;
        readonly HashSet<string> adminShown = new HashSet<string>();   // the administrator card shows once for each app
        string keyProblem;
        readonly Dictionary<string, CardForm> cards = new Dictionary<string, CardForm>();

        public Controller(Store s) { store = s; }

        public bool NoWake { get { return Environment.GetEnvironmentVariable("TELIC_NO_WAKE") == "1"; } }

        /// <summary>Starts the app. Returns 0 when it runs, 3 when the Point key could not be registered.</summary>
        public int Start()
        {
            Log.Path = Path.Combine(store.Root, "telic-desktop.log");
            settings = Settings.FromJson(ReadOrNull(store.SettingsPath));
            routes = Routes.FromJson(ReadOrNull(store.RoutesPath));
            wait = new Wait(settings.Wait);
            seen = store.AppState();
            sync.CreateControl(); var h = sync.Handle;
            hot.Pressed += TogglePoint;
            int err = ApplyKey(true);
            if (err != 0)
            {
                Log.Write("hotkey FAILED " + keyWanted.Text + " (Windows error " + err + "): another app may use this key. Set point_key in settings.json.");
                if (!NoWake) MessageBox.Show("\u2716 The Point key " + keyWanted.Text + " is in use by another app (Windows error " + err + ").\nSet \"point_key\" in settings.json or in a Telic page, then start Telic again.", "Telic Desktop");
                return 3;
            }
            Log.Write("store " + store.Root);
            chip = new ChipForm(); chip.Clicked += ShowList;
            if (keyProblem != null) Say(keyProblem, true, 20);
            tray = new NotifyIcon();
            tray.Icon = SystemIcons.Application; tray.Text = "Telic Desktop (" + key.Text + ")"; tray.Visible = true;
            var menu = new ContextMenuStrip();
            menu.Items.Add("Point (" + key.Text + ")", null, (s, e) => TogglePoint());
            menu.Items.Add("Notes", null, (s, e) => ShowList());
            menu.Items.Add("Settings\u2026", null, (s, e) => ShowSettings());
            menu.Items.Add("Quit", null, (s, e) => Quit());
            tray.ContextMenuStrip = menu;
            timer.Interval = 1000; timer.Tick += (s, e) => Tick(); timer.Start();
            if (OpenSettingsAtStart) ShowSettings();
            return 0;
        }

        public bool OpenSettingsAtStart;

        // ---- the Settings window (the form only draws; these methods keep the rules) ----
        SettingsForm setForm;
        bool recording;

        public bool Recording { get { return recording; } }
        public int WaitSeconds { get { return settings.Wait; } }
        public bool PictureOn { get { return settings.Picture; } }
        public bool ExcerptOn { get { return settings.TextExcerpt; } }
        public string KeyText { get { return (keyWanted ?? PointKey.Default()).Text; } }

        public void ShowSettings()
        {
            if (setForm == null || setForm.IsDisposed)
            {
                setForm = new SettingsForm(this);
                setForm.FormClosed += (s, e) => setForm = null;
            }
            setForm.Show(); setForm.Activate();
        }

        /// <summary>While the person presses the new key, the old key must be free: let go of it. RecordStop takes a key again.</summary>
        public void RecordStart() { if (recording) return; recording = true; hot.Unregister(); }

        public void RecordStop()
        {
            if (!recording) return;
            recording = false; key = null; keyKnown = false;     // the old registration is gone: register the new or the old key now
            ApplyKey(false);
        }

        /// <summary>The Point key is "ready" when the wanted key is the registered key. The text has a glyph and a word.</summary>
        public bool KeyStatus(out string text)
        {
            if (recording) { text = "\u25D0 Waiting for a key"; return false; }
            if (key == null) { text = "\u2716 No Point key is active"; return false; }
            if (keyWanted != null && keyWanted.Text != key.Text) { text = "\u2716 Key taken: " + keyWanted.Text + " (" + key.Text + " stays)"; return false; }
            if (keyProblem != null) { text = "\u2716 Key not valid, " + key.Text + " is used"; return false; }
            text = "\u2714 Ready: " + key.Text; return true;
        }

        /// <summary>Save a pressed key to the shared file, so every Telic page takes it too. Returns null, or the reason it was not saved.</summary>
        public string SaveKey(PointKey k)
        {
            try { SharedSettings.SetPointKey(SharedSettings.Path(), k.Text); return null; }
            catch (Exception ex) { return "Not saved: " + ex.Message; }
        }

        /// <summary>Default Alt+C everywhere: the shared key and the own point_key are cleared.</summary>
        public string ResetKey()
        {
            RecordStop();
            try
            {
                settings.PointKey = null;
                SharedSettings.SetPointKey(SharedSettings.Path(), null);
                settings.Save(store.SettingsPath);
            }
            catch (Exception ex) { return "Not saved: " + ex.Message; }
            finally { keyKnown = false; ApplyKey(false); }
            return null;
        }

        public string SaveSettings(int waitSeconds, bool picture, bool excerpt)
        {
            settings.DebounceSeconds = Settings.ClampWait(waitSeconds); settings.Picture = picture; settings.TextExcerpt = excerpt;
            try { settings.Save(store.SettingsPath); }
            catch (Exception ex) { return "Not saved: " + ex.Message; }
            finally { wait = new Wait(settings.Wait); }
            return null;
        }

        PointKey keyWanted;
        string keyRaw; bool keyKnown;

        /// <summary>
        /// The Point key: the shared key of the Telic pages first, then point_key of settings.json, then Alt+C.
        /// An invalid shared or own key is refused with a message and the default Alt+C is used (as the Mac build does).
        /// Called at the start and once a second. Returns 0, or the Windows error when the first registration fails.
        /// If a later key is taken, the old key stays and the chip shows the reason.
        /// </summary>
        int ApplyKey(bool first)
        {
            if (recording) return 0;                     // the Settings window listens for a new key: the old key is free until it stops
            string raw = SharedSettings.Choose(SharedSettings.PointKey(SharedSettings.Path()), settings.PointKey);
            if (keyKnown && raw == keyRaw) return 0;     // no change: keep the key that is registered
            keyKnown = true; keyRaw = raw;
            var want = PointKey.Parse(raw);
            var k = want ?? PointKey.Default();
            keyWanted = k;
            string problem = want == null ? "\u2716 The Point key '" + Limits.Trim(raw ?? "", 30) + "' is not valid. Use Ctrl, Alt or Win with a letter or digit, or F1 to F12. Alt+C is used." : null;
            if (key != null && key.Text == k.Text) { keyProblem = problem; if (problem != null) Say(problem, true, 20); return 0; }
            int err;
            if (!hot.Register(k, out err))
            {
                if (first) return err;
                string why = "\u2716 The Point key " + k.Text + " is taken by another app (Windows error " + err + ")." + (key == null ? " No Point key is active." : " " + key.Text + " stays.");
                if (key == null) keyKnown = false;       // nothing is registered: try again at the next tick
                Say(why, true, 20); Log.Write(why);
                return 0;
            }
            key = k; keyProblem = problem;
            Log.Write("hotkey registered " + key.Text + (problem != null ? " (" + problem.Substring(2) + ")" : ""));
            if (tray != null) tray.Text = "Telic Desktop (" + key.Text + ")";
            if (problem != null && !first) Say(problem, true, 20);
            return 0;
        }

        static string ReadOrNull(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path) : null; } catch (Exception) { return null; }
        }

        public void Quit()
        {
            timer.Stop(); EndPoint("quit");
            if (setForm != null) setForm.Close();     // before the key is let go: closing ends a key recording
            hot.Unregister();
            foreach (var c in new List<CardForm>(cards.Values)) c.Close();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            Application.Exit();
        }

        // ---- point mode ----
        public void TogglePoint() { if (pointing) EndPoint("key"); else BeginPoint(); }

        void BeginPoint()
        {
            displays = Native.Displays();
            pointing = true;
            foreach (var d in displays)
            {
                var o = new OverlayForm(this, new Rectangle((int)d.Frame.X, (int)d.Frame.Y, (int)d.Frame.W, (int)d.Frame.H));
                overlays.Add(o);
                if (d.Index == 0) HintOverlay = o;
            }
            foreach (var o in overlays) o.Show();
            Log.Write("point mode on");
        }

        public void EndPoint(string why)
        {
            if (!pointing && overlays.Count == 0) return;
            pointing = false;
            foreach (var o in overlays) { o.Close(); o.Dispose(); }
            overlays.Clear(); HintOverlay = null;
            if (comment != null) { comment.Close(); comment.Dispose(); comment = null; }
            ClearPicked();
            wait.Restart(DateTime.UtcNow);
            Log.Write("point mode off (" + why + ")");
        }

        void ClearPicked()
        {
            foreach (var p in PickedParts) if (p.Picture != null) p.Picture.Dispose();
            PickedParts.Clear();
        }

        bool Busy() { return pointing || (comment != null && comment.Visible) || (list != null && list.Visible); }

        void ClickThrough(bool on) { foreach (var o in overlays) o.SetClickThrough(on); }

        /// <summary>The facts for a part at a pixel. Its own windows are skipped: the overlays pass the click through while we look.</summary>
        Facts FactsAt(int x, int y, out string admin)
        {
            admin = null;
            ClickThrough(true);
            try
            {
                var f = Hit.AdminFacts(x, y, out admin);
                if (f != null) return f;
                var e = Hit.ElementAt(x, y);
                if (e == null || Hit.IsOwn(e)) return null;
                return Hit.FactsOf(e, settings);
            }
            finally { ClickThrough(false); }
        }

        public void PickAt(Point px, bool shift)
        {
            string admin;
            var f = FactsAt(px.X, px.Y, out admin);
            if (f == null) { Say("\u25D0 nothing to pick here", false, 3); Redraw(); return; }
            if (admin != null && adminShown.Add(admin)) ShowCard("notice", admin, "Telic cannot read this window: " + admin + " runs as administrator and Telic does not. The part is the whole window. To read its parts, start Telic as administrator too.", null, null);
            AddPicked(new List<Facts> { f }, shift);
        }

        public void PickFrame(Rectangle r, bool shift)
        {
            var found = new List<Facts>(); var ids = new HashSet<string>();
            int step = Math.Max(24, (int)Math.Ceiling(Math.Max(r.Width, r.Height) / 10.0));
            string admin;
            for (int y = r.Top + step / 2; y < r.Bottom && found.Count < Limits.MaxParts; y += step)
                for (int x = r.Left + step / 2; x < r.Right && found.Count < Limits.MaxParts; x += step)
                {
                    var f = FactsAt(x, y, out admin);
                    if (f == null) continue;
                    var fr = new Rectangle((int)f.Px.X, (int)f.Px.Y, (int)f.Px.W, (int)f.Px.H);
                    var inter = Rectangle.Intersect(fr, r);
                    bool small = fr.Width * (long)fr.Height <= 1.5 * r.Width * (long)r.Height;
                    if (inter.IsEmpty || !small) continue;
                    if (ids.Add(UiaPath.PartId(f.Exe, f.Steps))) found.Add(f);
                }
            if (found.Count == 0)
            {
                string a2; var one = FactsAt(r.Left + r.Width / 2, r.Top + r.Height / 2, out a2);
                if (one != null) found.Add(one);
            }
            if (found.Count == 0) { Say("\u25D0 nothing to pick here", false, 3); Redraw(); return; }
            AddPicked(found, shift);
        }

        void AddPicked(List<Facts> facts, bool shift)
        {
            if (!shift) ClearPicked();
            foreach (var f in facts)
            {
                if (PickedParts.Count >= Limits.MaxParts) { Say("\u2716 " + Limits.MaxParts + " parts is the most. Send these first.", true, 5); break; }
                try
                {
                    var p = new Picked();
                    p.Part = PartBuilder.Make(f, displays, routes, settings);
                    p.Px = f.Px;
                    p.Picture = settings.Picture ? Capture(f.Px) : null;
                    PickedParts.Add(p);
                }
                catch (Exception ex) { Say("\u2716 could not read the part: " + ex.Message, true, 6); }
            }
            string surface = PickedParts.Count > 0 ? (string)PickedParts[0].Part["surface"] : "desktop";
            foreach (var p in PickedParts) p.Part["surface"] = surface;   // all parts of one note go to the surface of the first part
            Redraw();
            if (PickedParts.Count == 0) return;
            if (comment == null)
            {
                comment = new CommentForm(Ui.ScaleAtRect(new Rectangle((int)PickedParts[0].Px.X, (int)PickedParts[0].Px.Y, 10, 10)));
                comment.SendRequested += SendNote;
                comment.Cancelled += () => EndPoint("cancel");
                comment.Show();
            }
            var last = PickedParts[PickedParts.Count - 1];
            comment.PlaceNear(new Rectangle((int)last.Px.X, (int)last.Px.Y, (int)last.Px.W, (int)last.Px.H));
            comment.SetHead("\u25D0 POINT   " + (PickedParts.Count == 1 ? "1 part: " + PickedParts[0].Name : PickedParts.Count + " parts"));
            comment.ClearError();
            Native.SetWindowPos(comment.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, 0x0001 | 0x0002);
            comment.Activate(); comment.FocusWords();
        }

        void Redraw() { foreach (var o in overlays) o.Render(); }

        /// <summary>A picture of the part by BitBlt, at most 1,600 pixels wide. Null when the capture fails: the note then says "no picture".</summary>
        static Bitmap Capture(Rect px)
        {
            try
            {
                var vs = SystemInformation.VirtualScreen;
                var r = Rectangle.Intersect(new Rectangle((int)px.X, (int)px.Y, (int)px.W, (int)px.H), vs);
                if (r.Width < 2 || r.Height < 2) return null;
                var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.X, r.Y, 0, 0, r.Size, CopyPixelOperation.SourceCopy);
                if (bmp.Width <= 1600) return bmp;
                var small = new Bitmap(1600, Math.Max(1, (int)Math.Round(bmp.Height * 1600.0 / bmp.Width)));
                using (var g = Graphics.FromImage(small)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(bmp, 0, 0, small.Width, small.Height); }
                bmp.Dispose();
                return small;
            }
            catch (Exception) { return null; }
        }

        // ---- the note ----
        void SendNote(string text)
        {
            if (PickedParts.Count == 0) return;
            var note = Json.Dict("id", Limits.NewId(), "text", text.Trim(), "created", Limits.Now(), "status", "waiting");
            var parts = new List<object>();
            int missing = 0, n = 0;
            string surface = (string)PickedParts[0].Part["surface"];
            foreach (var p in PickedParts)
            {
                var part = p.Part;
                if (settings.Picture)
                {
                    string name = (string)note["id"] + "-" + n + ".png";
                    try
                    {
                        if (p.Picture == null) throw new InvalidOperationException("no picture");
                        string path = store.ShotPath(surface, name);
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        p.Picture.Save(path, ImageFormat.Png);
                        ((Dictionary<string, object>)part["state"])["picture"] = "shots/" + name;
                    }
                    catch (Exception) { missing++; ((Dictionary<string, object>)part["state"]).Remove("picture"); }
                }
                parts.Add(part); n++;
            }
            note["parts"] = parts;
            var problems = Limits.Problems(note);
            if (problems.Count > 0) { comment.ShowError(problems[0]); return; }    // the words stay in the box
            try
            {
                var q = store.Queue(surface); q.Add(note);
                store.SaveQueue(surface, q);
            }
            catch (Exception ex) { comment.ShowError("could not save the note: " + ex.Message); return; }
            autoBlocked = false;
            string saved = parts.Count == 1 ? "1 part" : parts.Count + " parts";
            EndPoint("sent");
            Say(missing > 0 ? "\u25D0 WAIT  note saved (\u25D0 no picture)" : "\u25D0 WAIT  note saved, " + saved, false, 4);
            Log.Write("note queued " + note["id"] + " surface " + surface + " parts " + parts.Count);
        }

        void Say(string text, bool error, int seconds) { status = text; statusError = error; statusUntil = DateTime.UtcNow.AddSeconds(seconds); }

        // ---- the wait, the send, the wake ----
        void Tick()
        {
            tickCount++;
            try
            {
                ApplyKey(false);
                int queued = 0;
                var surfaces = store.Surfaces();
                foreach (var s in surfaces) queued += store.Queue(s).Count;
                var w = wait.Tick(DateTime.UtcNow, queued, Busy() || autoBlocked);
                if (w.Kind == Wait.Kind.Fire) SendAll();
                PollCards(surfaces);
                UpdateChip(surfaces, queued, w);
                if (list != null && list.Visible && tickCount % 2 == 0) FillList();
            }
            catch (Exception ex) { Log.Write("tick error: " + ex.Message); Say("\u2716 " + ex.Message, true, 8); }
        }

        void SendAll()
        {
            foreach (var s in store.Surfaces())
            {
                if (store.Queue(s).Count == 0) continue;
                try
                {
                    var problems = new List<string>();
                    int sent = store.Send(s, problems);
                    if (problems.Count > 0) { Say("\u2716 not sent: " + problems[0], true, 10); autoBlocked = true; }
                    if (sent > 0) { Log.Write("sent " + sent + " to " + s); Wake(s, sent); }
                }
                catch (Exception ex)
                {
                    autoBlocked = true;     // a failed send keeps the notes and does not try again by itself
                    Say("\u2716 send failed: " + ex.Message, true, 15);
                    Log.Write("send failed: " + ex.Message);
                }
            }
        }

        string FindKit()
        {
            Func<string, bool> has = d => !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "mcp", "server.py"));
            if (has(settings.KitDir)) return settings.KitDir;
            string env = Environment.GetEnvironmentVariable("TELIC_KIT");
            if (has(env)) return env;
            for (var d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory); d != null; d = d.Parent) if (has(d.FullName)) return d.FullName;
            return null;
        }

        /// <summary>python &lt;kit&gt;/mcp/server.py --wake &lt;surface&gt; --count &lt;n&gt;. A count only, never note text.</summary>
        void Wake(string surface, int count)
        {
            if (NoWake) { Log.Write("wake off (TELIC_NO_WAKE=1)"); return; }
            string kit = FindKit();
            if (kit == null) { Say("\u2716 not rung: the kit folder was not found (set kit_dir in settings.json)", true, 15); return; }
            string script = Path.Combine(kit, "mcp", "server.py");
            var t = new Thread(() =>
            {
                string reason = null;
                try
                {
                    var psi = new ProcessStartInfo("python", "\"" + script + "\" --wake " + surface + " --count " + count);
                    psi.EnvironmentVariables["PYTHONUTF8"] = "1";   // piped output must not use the legacy code page
                    psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardError = true; psi.RedirectStandardOutput = true;
                    using (var p = Process.Start(psi))
                    {
                        string err = p.StandardError.ReadToEnd(); p.StandardOutput.ReadToEnd();
                        if (!p.WaitForExit(30000)) { try { p.Kill(); } catch (Exception) { } reason = "the command took too long"; }
                        else if (p.ExitCode != 0) reason = Limits.Trim(err, 120).Length > 0 ? Limits.Trim(err, 120) : "exit code " + p.ExitCode;
                    }
                }
                catch (Exception ex) { reason = ex.Message; }
                if (reason != null) sync.BeginInvoke((Action)(() => { Say("\u2716 not rung: " + reason + ". The notes wait in .kit/notes.json.", true, 20); Log.Write("wake failed: " + reason); }));
                else Log.Write("wake ok " + surface + " " + count);
            });
            t.IsBackground = true; t.Start();
        }

        // ---- the chip and the list ----
        void UpdateChip(List<string> surfaces, int queued, Wait.State w)
        {
            if (DateTime.UtcNow < statusUntil && status != null) { chip.Set(status, statusError, "Click for the notes list"); return; }
            if (queued > 0)
            {
                string t;
                string count = queued + (queued == 1 ? " note" : " notes");
                if (autoBlocked) t = "\u2716 not sent: " + count + " kept";
                else if (w.Kind == Wait.Kind.Counting) t = "\u25D0 WAIT  " + count + "  \u00B7  " + w.Seconds + " s";
                else t = "\u25D0 WAIT  " + count + "  \u00B7  paused";
                chip.Set(t, true, "The wait before the notes go. Click to edit, delete or send now.");
                return;
            }
            int sentN = 0, working = 0, done = 0;
            foreach (var s in surfaces)
            {
                var rows = store.Ledger(s);
                foreach (var n in store.Sent(s))
                {
                    string id = Json.Str(n, "id"); LedgerRow row; rows.TryGetValue(id, out row);
                    string st = Store.StateWord(false, row);
                    if (st == "DONE") { if (!seen.Contains("done:" + id)) done++; }
                    else if (st == "WORKING") working++;
                    else if (st == "SENT") sentN++;
                }
            }
            if (done > 0) chip.Set("\u2714 DONE  " + done, false, "Finished notes");
            else if (working > 0) chip.Set("\u25D0 WORKING  " + working, true, "The worker is on these notes");
            else if (sentN > 0) chip.Set("\u25D0 SENT  " + sentN, true, "Sent, waiting for the worker");
            else if (chip.Visible) chip.Hide();
        }

        void ShowList()
        {
            if (list == null || list.IsDisposed)
            {
                list = new ListForm(Ui.ScaleAtRect(Screen.PrimaryScreen.WorkingArea));
                list.EditedWords += (r, words) =>
                {
                    try
                    {
                        var q = store.Queue(r.Surface);
                        foreach (var n in q) if (Json.Str(n, "id") == r.NoteId) n["text"] = words.Trim();
                        foreach (var n in q) { var p = Limits.Problems(n); if (p.Count > 0 && Json.Str(n, "id") == r.NoteId) { Say("\u2716 " + p[0], true, 8); return; } }
                        store.SaveQueue(r.Surface, q); FillList();
                    }
                    catch (Exception ex) { Say("\u2716 could not save: " + ex.Message, true, 8); }
                };
                list.DeletedOne += r =>
                {
                    try { var q = store.Queue(r.Surface); q.RemoveAll(n => Json.Str(n, "id") == r.NoteId); store.SaveQueue(r.Surface, q); FillList(); }
                    catch (Exception ex) { Say("\u2716 could not delete: " + ex.Message, true, 8); }
                };
                list.DeletedAll += () =>
                {
                    try { foreach (var s in store.Surfaces()) if (store.Queue(s).Count > 0) store.SaveQueue(s, new List<Dictionary<string, object>>()); FillList(); }
                    catch (Exception ex) { Say("\u2716 could not delete: " + ex.Message, true, 8); }
                };
                list.SendNow += () => { autoBlocked = false; SendAll(); FillList(); };
            }
            FillList();
            list.Show(); list.Activate();
        }

        void FillList()
        {
            var rows = new List<ListForm.Row>();
            foreach (var s in store.Surfaces())
                foreach (var n in store.Queue(s))
                {
                    string words = Json.Str(n, "text") ?? "";
                    rows.Add(new ListForm.Row { Surface = s, NoteId = Json.Str(n, "id"), Words = words, Label = "\u25D0 WAIT  [" + s + "]  " + Limits.Trim(words, 70) });
                }
            list.SetRows(rows);
        }

        // ---- the answer: cards ----
        Dictionary<string, Dictionary<string, object>> NoteParts(string surface, out Dictionary<string, Dictionary<string, object>> byPartId)
        {
            var byNote = new Dictionary<string, Dictionary<string, object>>();
            byPartId = new Dictionary<string, Dictionary<string, object>>();
            foreach (var n in store.Sent(surface))
            {
                var parts = n.ContainsKey("parts") ? Json.Arr(n["parts"]) : null;
                if (parts == null || parts.Count == 0) continue;
                byNote[Json.Str(n, "id")] = Json.Obj(parts[0]);
                foreach (var p in parts) { var d = Json.Obj(p); if (d != null) byPartId[Json.Str(d, "id")] = d; }
            }
            return byNote;
        }

        void PollCards(List<string> surfaces)
        {
            bool first = firstRead; firstRead = false;
            var live = new HashSet<string>();
            foreach (var s in surfaces)
            {
                Dictionary<string, Dictionary<string, object>> byPart;
                var byNote = NoteParts(s, out byPart);
                var rows = store.Ledger(s);
                foreach (var kv in byNote)
                {
                    string noteId = kv.Key;
                    foreach (var m in store.Thread(s, noteId))
                    {
                        if (m.From != "agent") continue;
                        string k = "msg:" + m.Id; live.Add(k);
                        if (!seen.Contains(k) && !cards.ContainsKey(k)) NewCard(k, "agent", s, noteId, kv.Value, m.Text, null, first);
                    }
                    LedgerRow row;
                    if (rows.TryGetValue(noteId, out row) && Store.StateWord(false, row) == "DONE")
                    {
                        string k = "done:" + noteId; live.Add(k);
                        if (!seen.Contains(k) && !cards.ContainsKey(k)) NewCard(k, "done", s, noteId, kv.Value, row.Summary.Length > 0 ? row.Summary : "The change is made.", null, first);
                    }
                }
                foreach (var q in store.OpenQuestions(s))
                {
                    string k = "q:" + s + ":" + q.Id; live.Add(k);
                    if (cards.ContainsKey(k)) continue;
                    Dictionary<string, object> part = null;
                    if (q.Point != null && !byNote.TryGetValue(q.Point, out part)) byPart.TryGetValue(q.Point, out part);
                    NewCard(k, "question", s, q.Id, part, q.Text, q.Choices, first);
                }
            }
            foreach (var k in new List<string>(cards.Keys))
                if (!live.Contains(k)) { var c = cards[k]; cards.Remove(k); c.Close(); c.Dispose(); }   // answered or gone
            if (tickCount % 5 == 0) foreach (var c in cards.Values) PlaceCard(c);
        }

        void NewCard(string key, string kind, string surface, string id, Dictionary<string, object> part, string text, IList<string> choices, bool quiet)
        {
            string name = part == null ? "" : (Json.Str(part, "name") ?? "");
            var c = ShowCard(kind, name, text, choices, part);
            c.Key = key; c.Surface = surface; c.NoteId = id;
            cards[key] = c;
            if (!quiet && tray != null)    // the first read after the app starts posts no notice
                tray.ShowBalloonTip(5000, "Telic " + (kind == "question" ? "? question" : kind == "done" ? "\u2714 DONE" : "\u2733 Claude"), Limits.Trim(text, 120), ToolTipIcon.Info);
            c.Dismissed += x => { MarkSeen(x.Key); cards.Remove(x.Key); x.Close(); x.Dispose(); };
            c.Replied += (x, words) =>
            {
                try { store.AddPersonMessage(x.Surface, x.NoteId, words); MarkSeen(x.Key); cards.Remove(x.Key); x.Close(); x.Dispose(); Wake(x.Surface, 1); }
                catch (Exception ex) { Say("\u2716 reply not saved: " + ex.Message, true, 10); }
            };
            c.Answered += (x, words) =>
            {
                try { store.Answer(x.Surface, x.NoteId, words); cards.Remove(x.Key); x.Close(); x.Dispose(); }
                catch (Exception ex) { Say("\u2716 answer not saved: " + ex.Message, true, 10); }
            };
        }

        CardForm ShowCard(string kind, string partName, string text, IList<string> choices, Dictionary<string, object> part)
        {
            var c = new CardForm(kind, partName.Length > 0 ? partName : "Telic", text, choices, Ui.ScaleAtRect(Screen.PrimaryScreen.WorkingArea));
            if (part != null) { c.PartSelector = Json.Str(part, "selector"); c.StoredPx = StoredPx(part); }
            PlaceCard(c);
            if (kind == "notice") c.Dismissed += x => { x.Close(); x.Dispose(); };
            c.Show();
            return c;
        }

        /// <summary>Find the part again by its selector. If that fails, draw from the stored box on the stored display.</summary>
        void PlaceCard(CardForm c)
        {
            Rect? r = c.PartSelector == null ? null : Hit.Resolve(c.PartSelector);
            if (r == null) r = c.StoredPx;
            Rectangle px = r == null ? new Rectangle(Screen.PrimaryScreen.WorkingArea.Right - 20, Screen.PrimaryScreen.WorkingArea.Top + 40, 10, 10)
                : new Rectangle((int)r.Value.X, (int)r.Value.Y, (int)r.Value.W, (int)r.Value.H);
            c.PlaceNear(px, new List<CardForm>(cards.Values));
        }

        static Rect? StoredPx(Dictionary<string, object> part)
        {
            try
            {
                var box = Json.Obj(part["box"]); var st = Json.Obj(part["state"]); var disp = Json.Obj(st["display"]); var org = Json.Obj(disp["origin"]);
                Func<object, double> D = o => Convert.ToDouble(o, System.Globalization.CultureInfo.InvariantCulture);
                return Place.PixelRect(D(box["x"]), D(box["y"]), D(box["w"]), D(box["h"]), D(org["x"]), D(org["y"]), D(disp["scale"]));
            }
            catch (Exception) { return null; }
        }

        void MarkSeen(string key)
        {
            if (!seen.Contains(key)) seen.Add(key);
            try { store.SaveAppState(seen); } catch (Exception ex) { Say("\u2716 could not save app-state.json: " + ex.Message, true, 8); }
        }

        // ---- headless helper for --pick ----
        public static Dictionary<string, object> HeadlessPart(Store store, int x, int y)
        {
            var settings = Settings.FromJson(ReadOrNull(store.SettingsPath));
            var routes = Routes.FromJson(ReadOrNull(store.RoutesPath));
            var e = Hit.ElementAt(x, y);
            if (e == null) return null;
            var f = Hit.FactsOf(e, settings);
            return f == null ? null : PartBuilder.Make(f, Native.Displays(), routes, settings);
        }
    }
}
