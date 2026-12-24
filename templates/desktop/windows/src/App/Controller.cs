using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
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
    partial class Controller
    {
        readonly Store store;
        Settings settings = new Settings();
        Routes routes;
        PointKey key;
        Wait wait = new Wait(20);
        readonly HotkeyWindow hot = new HotkeyWindow();
        readonly Control sync = new Control();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        NotifyIcon tray;
        ChipForm chip;
        CommentForm comment;
        readonly List<OverlayForm> overlays = new List<OverlayForm>();
        public OverlayForm HintOverlay;
        public readonly List<Picked> PickedParts = new List<Picked>();
        List<Display> displays = new List<Display>();
        bool pointing;
        string status; bool statusError; DateTime statusUntil = DateTime.MinValue;
        bool firstRead = true;
        int tickCount;
        readonly HashSet<string> adminShown = new HashSet<string>();   // the administrator card shows once for each app
        string keyProblem;
        readonly Dictionary<string, CardForm> cards = new Dictionary<string, CardForm>();
        readonly HashSet<string> parked = new HashSet<string>();      // cards the person pushed away with Esc, and questions that were hidden: they wait in Requests
        readonly HashSet<string> evaluated = new HashSet<string>();   // cards whose place on the screen was looked up once
        readonly HashSet<string> notified = new HashSet<string>();
        ToolStripMenuItem requestsMenu;
        DateTime routesStamp = DateTime.MinValue;

        /// <summary>The AI that does the work, and the links. A picture can put made-up data in its place.</summary>
        public AgentsModel Agents;

        public Controller(Store s)
        {
            store = s; Book = new RequestBook(s, DateTime.UtcNow);
            Agents = new AgentsModel { Save = SetAgent, LinkGood = () => RingOther(false), Post = a => sync.BeginInvoke(a) };
        }

        public bool NoWake { get { return Environment.GetEnvironmentVariable("TELIC_NO_WAKE") == "1"; } }

        /// <summary>Starts the app. Returns 0 when it runs, 3 when the Point key could not be registered.</summary>
        public int Start()
        {
            Log.Path = Path.Combine(store.Root, "telic-desktop.log");
            settings = Settings.FromJson(ReadOrNull(store.SettingsPath));
            Theme.Setting = AppearanceRule.Normalize(settings.Appearance); shownDark = Theme.Dark;
            routes = Routes.FromJson(ReadOrNull(store.RoutesPath));
            ReadShared(); wait = new Wait(WaitFor());
            sync.CreateControl(); var h = sync.Handle;
            hot.Pressed += TogglePoint;
            Ui.OnEscape = EscapeFrom;
            routesStamp = File.GetLastWriteTimeUtc(store.RoutesPath);
            int err = ApplyKey(true);
            if (err != 0)
            {
                Log.Write("hotkey FAILED " + keyWanted.Text + " (Windows error " + err + "): another app may use this key. Set point_key in settings.json.");
                if (!NoWake) MessageBox.Show("\u2716 The Point key " + keyWanted.Text + " is in use by another app (Windows error " + err + ").\nSet \"point_key\" in settings.json or in a Telic page, then start Telic again.", "Telic Desktop");
                return 3;
            }
            Log.Write("store " + store.Root);
            chip = new ChipForm(); chip.Clicked += ToggleRequests;
            if (keyProblem != null) Say(keyProblem, true, 20);
            tray = new NotifyIcon();
            tray.Icon = IconArt.TrayIcon(); tray.Text = TrayText(); tray.Visible = true;
            BuildMenu();
            timer.Interval = 1000; timer.Tick += (s, e) => Tick(); timer.Start();
            RingOther(false);
            if (OpenSettingsAtStart) ShowSettings();
            if (ShotTestDir != null) ShotStart();
            return 0;
        }

        /// <summary>The tray menu: an icon and a hover text on every item, in the Theme colors.</summary>
        void BuildMenu()
        {
            double sc = Ui.ScaleAtRect(Screen.PrimaryScreen.WorkingArea); int px = Ui.S(16, sc);
            var menu = new ContextMenuStrip { ShowItemToolTips = true, Renderer = new ToolStripProfessionalRenderer(new TelicMenuColors()), BackColor = Theme.Surface, ForeColor = Theme.Ink };
            Func<string, string, string, Action, ToolStripMenuItem> add = (ico, text, tip, act) =>
            {
                var it = new ToolStripMenuItem(text, new Bitmap(IconArt.Bitmap(ico, px, Theme.Ink)), (s, e) => act()) { ToolTipText = tip, ForeColor = Theme.Ink, BackColor = Theme.Surface };
                menu.Items.Add(it); return it;
            };
            add("pick", "Point (" + (key == null ? "no key" : key.Text) + ")", "Turn point mode on or off. Click a part on the screen, or drag an area.", TogglePoint);
            requestsMenu = add("notes", RequestsText(), "Every request: what waits, what an AI has, what needs you, and what is done", ShowRequests);
            add("settings", "Settings\u2026", "Open Settings: the Point key, the wait, the look, dictation", ShowSettings);
            add("cancel", "Quit", "Quit Telic Desktop", Quit);
            var old = tray.ContextMenuStrip; tray.ContextMenuStrip = menu;
            if (old != null) old.Dispose();
        }

        string RequestsText() { return needs == 0 ? "Requests" : "Requests (" + needs + " for you)"; }

        bool shownDark;
        /// <summary>The look changed (the Appearance setting, or the Windows app mode under System): the panels are built again in the new look.</summary>
        void Rethink()
        {
            shownDark = Theme.Dark;
            RedrawCards();
            if (chip != null) { chip.Close(); chip.Dispose(); }
            chip = new ChipForm(); chip.Clicked += ToggleRequests;
            if (panel != null) panel.Retheme();
            if (tray != null) BuildMenu();
            if (setForm != null && !setForm.IsDisposed) { setForm.Close(); ShowSettings(); }
        }

        public bool OpenSettingsAtStart;
        public string ShotTestDir;      // --shot-test: run the scripted look at the cards and the Settings window (see ShotTest.cs)

        /// <summary>The tray tip is 63 characters at most: the key, and the count of the requests that need the person.</summary>
        string TrayText()
        {
            string t = "Telic Desktop (" + (key == null ? "no key" : key.Text) + ")";
            if (needs > 0) t += " \u00B7 " + needs + " for you";
            return t;
        }

        // ---- the Settings window (the form only draws; these methods keep the rules) ----
        SettingsForm setForm;
        bool recording;

        public bool Recording { get { return recording; } }
        public int NormalWait { get { return settings.Wait; } }
        // The shared settings of the Telic pages, read once a second.
        public string SendAfter = "";
        public bool PopReplies = true;
        void ReadShared() { string f = SharedSettings.Path(); SendAfter = SharedSettings.SendAfter(f); PopReplies = SharedSettings.PopReplies(f); }
        int? WaitFor() { return SharedSettings.WaitSeconds(SendAfter, settings.Wait); }
        public bool PictureOn { get { return settings.Picture; } }
        public bool ExcerptOn { get { return settings.TextExcerpt; } }
        public string Appearance { get { return AppearanceRule.Normalize(settings.Appearance); } }
        public string CardText { get { return CardTextSize.Normalize(settings.CardText); } }
        public string DictationEngine { get { return settings.DictationEngine ?? ""; } }
        public string DictationKeyText { get { var k = settings.DictationKey == null ? null : PointKey.Parse(settings.DictationKey); return k == null ? "none" : k.Text; } }
        public string KeyText { get { return (keyWanted ?? PointKey.Default()).Text; } }

        /// <summary>The AI that does the work, and its project. The server reads both (mcp/other_ai.py). Notes that no worker took yet ring again.</summary>
        string SetAgent(string id, string folder)
        {
            string a = settings.Agent, f = settings.AgentFolder; settings.Agent = id == "claude" ? null : id; settings.AgentFolder = folder;
            try { settings.Save(store.SettingsPath); }
            catch (Exception ex) { settings.Agent = a; settings.AgentFolder = f; return "Not saved: " + ex.Message; }
            RingOther(true);
            return null;
        }

        /// <summary>Ring for notes that no worker took, and for work of another AI that stopped in the middle.</summary>
        /// <param name="changed">the person picked an AI just now</param>
        void RingOther(bool changed)
        {
            foreach (var s in Book.Stalled.Union(changed || settings.Agent != null ? Book.Unheard : new List<string>())) Wake(s, 1, false, null);
        }

        public void ShowSettings()
        {
            Agents.Start(settings.Agent, settings.AgentFolder, settings.Picture);
            if (setForm == null || setForm.IsDisposed)
            {
                setForm = new SettingsForm(this); if (Quiet) { setForm.StartPosition = FormStartPosition.Manual; setForm.Location = new Point(-10000, -10000); }
                setForm.FormClosed += (s, e) => setForm = null;
            }
            setForm.Show(); if (!Quiet) setForm.Activate();
        }

        /// <summary>While the person presses the new key, the old key must be free: let go of it. RecordStop takes a key again.</summary>
        public void RecordStart() { if (recording) return; recording = true; hot.Unregister(); }

        public void RecordStop()
        {
            if (!recording) return;
            recording = false; key = null; keyKnown = false;     // the old registration is gone: register the new or the old key now
            ApplyKey(false);
        }

        /// <summary>The Point key is "ready" when the wanted key is the registered key. The text is the words; the Settings window draws the icon.</summary>
        public bool KeyStatus(out string text)
        {
            if (recording) { text = "Waiting for a key"; return false; }
            if (key == null) { text = "No Point key is active"; return false; }
            if (keyWanted != null && keyWanted.Text != key.Text) { text = "Key taken: " + keyWanted.Text + " (" + key.Text + " stays)"; return false; }
            if (keyProblem != null) { text = "Key not valid, " + key.Text + " is used"; return false; }
            text = "Ready: " + key.Text; return true;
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

        /// <summary>Save the two shared settings, when the person changed them. Returns null, or the reason they were not saved.</summary>
        public string SaveShared(string sendAfter, bool pops)
        {
            string f = SharedSettings.Path();
            try
            {
                if (sendAfter != SendAfter) SharedSettings.SetSendAfter(f, sendAfter);
                if (pops != PopReplies) SharedSettings.SetPopReplies(f, pops);
                return null;
            }
            catch (Exception ex) { return "Not saved: " + ex.Message; }
            finally { ReadShared(); if (wait != null) wait.Change(WaitFor(), DateTime.UtcNow); }
        }

        public string SaveSettings(bool picture, bool excerpt, string cardText, string engine, string appearance)
        {
            settings.Picture = picture; settings.TextExcerpt = excerpt; Agents.Picture = picture;
            bool redraw = CardTextSize.Normalize(cardText) != CardText || (engine.Length == 0 ? null : engine) != settings.DictationEngine;
            settings.Appearance = AppearanceRule.Normalize(appearance); Theme.Setting = settings.Appearance;   // the next tick builds the panels again in the new look
            settings.CardText = CardTextSize.Normalize(cardText); settings.DictationEngine = engine.Length == 0 ? null : engine;
            try { settings.Save(store.SettingsPath); }
            catch (Exception ex) { return "Not saved: " + ex.Message; }
            if (redraw) RedrawCards();
            return null;
        }

        /// <summary>The key the dictation app listens for. The mic button presses it.</summary>
        public string SaveDictationKey(PointKey k)
        {
            settings.DictationKey = k.Text;
            try { settings.Save(store.SettingsPath); }
            catch (Exception ex) { return "Not saved: " + ex.Message; }
            RedrawCards();
            return null;
        }

        /// <summary>Open cards are drawn again at the new text size, or with the mic button.</summary>
        void RedrawCards()
        {
            foreach (var c in new List<CardForm>(cards.Values)) { c.Close(); c.Dispose(); }
            cards.Clear(); evaluated.Clear();
            if (panel != null) { panel.SyncField(); panel.Redraw(); }     // the mic button of the reply field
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
            if (tray != null) tray.Text = TrayText();
            if (problem != null && !first) Say(problem, true, 20);
            return 0;
        }

        static string ReadOrNull(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path) : null; } catch (Exception) { return null; }
        }

        public void Quit()
        {
            timer.Stop(); EndPoint("quit"); Agents.StopCheck();     // nobody would end an AI that hangs
            if (setForm != null) setForm.Close();     // before the key is let go: closing ends a key recording
            hot.Unregister();
            foreach (var c in new List<CardForm>(cards.Values)) c.Close();
            if (panel != null) panel.Dispose();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            Application.Exit();
        }

        // ---- point mode ----
        public void TogglePoint() { if (pointing) EndPoint("key"); else BeginPoint(); }

        void BeginPoint()
        {
            if (editing != null) { comment.Activate(); return; }     // the words in the box are not saved yet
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
            if (!pointing && overlays.Count == 0 && comment == null) return;
            pointing = false; editing = null;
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

        bool Busy() { return pointing || (comment != null && comment.Visible) || PanelOpen; }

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

        /// <summary>A click picks the part under the pointer. Where no app names a part, it picks a picture-only "Spot in the app".</summary>
        public void PickAt(Point px, bool shift)
        {
            string admin;
            var f = FactsAt(px.X, px.Y, out admin);
            if (f != null && admin == null)    // no app names a part here: pick the spot by its picture instead
            {
                var d = Place.DisplayFor(f.Px, displays);
                if (PointRules.NoPartHere(f.Steps.Count, !string.IsNullOrWhiteSpace(f.Name), f.Px.W * f.Px.H, d == null ? 0 : d.Frame.W * d.Frame.H)) f = null;
            }
            if (f == null) f = SpotAt(px.X, px.Y);
            if (admin != null && adminShown.Add(admin)) ShowNotice(admin, "Telic cannot read this window: " + admin + " runs as administrator and Telic does not. The part is the whole window. To read its parts, start Telic as administrator too.");
            AddPicked(new List<Facts> { f }, shift);
        }

        /// <summary>The app that owns the window at a pixel. Its own windows count as "Screen".</summary>
        void OwnerAt(int x, int y, out string exe, out string app, out string window)
        {
            exe = "screen"; app = "Screen"; window = "";
            ClickThrough(true);
            try
            {
                IntPtr h = Native.WindowFromPoint(new Native.POINT(x, y));
                IntPtr root = h == IntPtr.Zero ? IntPtr.Zero : Native.GetAncestor(h, 2);
                if (root == IntPtr.Zero) return;
                uint pid; Native.GetWindowThreadProcessId(root, out pid);
                if (pid == (uint)Process.GetCurrentProcess().Id) return;
                string e = Hit.ExeOf((int)pid);
                if (e.Length == 0) return;
                exe = e; app = Hit.AppNameOf((int)pid);
                var sb = new System.Text.StringBuilder(256); Native.GetWindowText(root, sb, 256); window = Limits.Trim(sb.ToString(), 120);
            }
            finally { ClickThrough(false); }
        }

        Facts SpotAt(int x, int y)
        {
            var d = Place.DisplayFor(new Rect(x, y, 1, 1), displays);
            var f = new Facts { Role = "Spot" };
            OwnerAt(x, y, out f.Exe, out f.App, out f.Window);
            f.Px = PointRules.SpotBox(x, y, d == null ? new Rect(x - 400, y - 300, 800, 600) : d.Frame, d == null ? 1 : d.Scale);
            f.Steps = new List<Step> { new Step("Spot", (int)(Math.Abs(x) % 20000 * 100000L + Math.Abs(y) % 100000), null) };
            return f;
        }

        /// <summary>
        /// A drag picks one whole area, with its picture. The text of the part names the parts inside it ("Holds: ...").
        /// A frame around exactly one thing picks that thing, as a click does.
        /// </summary>
        public void PickFrame(Rectangle r, bool shift)
        {
            double scale = Native.ScaleAt(r.X + r.Width / 2, r.Y + r.Height / 2);
            int cols = Math.Max(2, Math.Min(8, (int)(r.Width / (20 * scale)))), rows = Math.Max(2, Math.Min(8, (int)(r.Height / (20 * scale))));   // 64 hit tests at most
            var inside = new List<Facts>(); var ids = new HashSet<string>(); var names = new List<string>(); var owners = new Dictionary<string, int>();
            string admin;
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    var f = FactsAt(r.Left + (int)(r.Width * (i + 0.5) / cols), r.Top + (int)(r.Height * (j + 0.5) / rows), out admin);
                    if (f == null) continue;
                    var fr = new Rectangle((int)f.Px.X, (int)f.Px.Y, (int)f.Px.W, (int)f.Px.H);
                    var inter = Rectangle.Intersect(fr, r);
                    if (inter.IsEmpty || inter.Width * (long)inter.Height < 0.5 * fr.Width * (long)fr.Height) continue;    // a part that mostly lies outside is not in the area
                    if (!ids.Add(UiaPath.PartId(f.Exe, f.Steps))) continue;
                    inside.Add(f);
                    int n; owners.TryGetValue(f.Exe, out n); owners[f.Exe] = n + 1;
                    string label = !string.IsNullOrWhiteSpace(f.Name) ? f.Name.Trim() : f.Text;
                    if (!f.Secure && !string.IsNullOrWhiteSpace(label) && !names.Contains(label)) names.Add(label);
                }
            if (PointRules.FrameIsOnePart(inside.Count, names.Count))
            {
                var big = inside[0];
                foreach (var f in inside) if (f.Px.W * f.Px.H > big.Px.W * big.Px.H) big = f;
                AddPicked(new List<Facts> { big }, shift); return;
            }
            var area = new Facts { Role = "Area", Px = new Rect(r.X, r.Y, r.Width, r.Height), Text = settings.TextExcerpt ? PointRules.Holds(names) : "" };
            string owner = null; int most = 0;
            foreach (var kv in owners) if (kv.Value > most) { owner = kv.Key; most = kv.Value; }
            if (owner != null) { area.Exe = owner; foreach (var f in inside) if (f.Exe == owner) { area.App = f.App; break; } }
            else OwnerAt(r.Left + r.Width / 2, r.Top + r.Height / 2, out area.Exe, out area.App, out area.Window);
            area.Steps = new List<Step> { new Step("Area", (int)(Math.Abs(r.X) % 20000 * 100000L + Math.Abs(r.Y) % 100000), r.Width + "x" + r.Height) };
            AddPicked(new List<Facts> { area }, shift);
        }

        void AddPicked(List<Facts> facts, bool shift)
        {
            // Shift on a part that is picked already takes it out again.
            if (facts.Count == 1)
            {
                int at = PointRules.ShiftTarget(PickedParts.Select(q => (string)q.Part["id"]).ToList(), UiaPath.PartId(facts[0].Exe, facts[0].Steps), shift);
                if (at >= 0) { RemovePick(at); return; }
            }
            if (!shift) ClearPicked();
            foreach (var f in facts)
            {
                if (PickedParts.Count >= Limits.MaxParts) { Say("\u2716 " + Limits.MaxParts + " parts is the most. Send these first.", true, 5); break; }
                try
                {
                    var p = new Picked();
                    p.Part = PartBuilder.Make(f, displays, routes, settings);
                    if (PickedParts.Any(q => (string)q.Part["id"] == (string)p.Part["id"])) continue;
                    p.Px = f.Px;
                    // A small part gets room around it in the picture, so the worker sees where it sits.
                    p.Picture = settings.Picture ? Capture(PointRules.PictureBox(f.Px, Native.ScaleAt((int)f.Px.MidX, (int)f.Px.MidY))) : null;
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
                NewComment(new Rectangle((int)PickedParts[0].Px.X, (int)PickedParts[0].Px.Y, 10, 10));
                comment.Show();
            }
            ShowPicks();
            comment.ClearError();
            Native.SetWindowPos(comment.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, 0x0001 | 0x0002);
            comment.Activate(); comment.FocusWords();
        }

        void NewComment(Rectangle at)
        {
            comment = new CommentForm(Ui.ScaleAtRect(at));
            comment.SendRequested += words => { if (editing != null) SaveEdit(words); else SendNote(words); };
            comment.Cancelled += () => EndPoint("cancel");
            comment.PickRemoved += RemovePick;
        }

        /// <summary>The head, the chips and the place of the comment box follow the picks.</summary>
        void ShowPicks()
        {
            comment.SetPicks(PickedParts.Select(q => q.Name).ToList());
            var last = PickedParts[PickedParts.Count - 1];
            comment.PlaceNear(new Rectangle((int)last.Px.X, (int)last.Px.Y, (int)last.Px.W, (int)last.Px.H));
            comment.SetHead((PickedParts.Count == 1 ? "1 part: " + PickedParts[0].Name : PickedParts.Count + " parts"));
        }

        /// <summary>Take one pick out (its chip, or Shift-click on it). The last one out closes the comment box.</summary>
        public void RemovePick(int i)
        {
            if (i < 0 || i >= PickedParts.Count) return;
            if (PickedParts[i].Picture != null) PickedParts[i].Picture.Dispose();
            PickedParts.RemoveAt(i);
            Redraw();
            if (PickedParts.Count == 0) { if (comment != null) { comment.Close(); comment.Dispose(); comment = null; } return; }
            if (comment != null) ShowPicks();
        }

        void Redraw() { foreach (var o in overlays) o.Render(); }

        /// <summary>A picture of the part by BitBlt, at most 1,600 pixels wide. Null when the capture fails: the note then says "no picture".</summary>
        public static Bitmap Capture(Rect px)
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
            try { Book.Add(note, surface); }
            catch (Exception ex) { comment.ShowError("could not save the note: " + ex.Message); return; }
            string saved = parts.Count == 1 ? "1 part" : parts.Count + " parts";
            EndPoint("sent");
            Say(missing > 0 ? "WAIT  note saved (no picture)" : "WAIT  note saved, " + saved, false, 4);
            Log.Write("note queued " + note["id"] + " surface " + surface + " parts " + parts.Count);
        }

        void Say(string text, bool error, int seconds) { status = text; statusError = error; statusUntil = DateTime.UtcNow.AddSeconds(seconds); }

        // ---- the wait, the send, the wake ----
        void Tick()
        {
            tickCount++;
            try
            {
                if (Theme.Dark != shownDark) Rethink();
                ApplyKey(false); ReadShared();
                wait.Change(WaitFor(), DateTime.UtcNow);       // a Telic page changed Settings > Send after
                var rs = File.GetLastWriteTimeUtc(store.RoutesPath);
                if (rs != routesStamp) ReadRoutes(rs);   // a new route line works within a second
                var w = wait.Tick(DateTime.UtcNow, Book.Held ? 0 : Book.Requests.Count(r => r.Queued), Busy());      // after a failed send nothing goes by itself
                if (w.Kind == Wait.Kind.Fire) Send(null);
                if (PanelOpen) Look(); else Book.Tidy(DateTime.UtcNow, drafts.Where(d => d.Value.Typed).Select(d => d.Key).ToList());
                RefreshAll();
                UpdateChip(w);
            }
            catch (Exception ex) { Log.Write("tick error: " + ex.Message); Say("\u2716 " + ex.Message, true, 8); }
        }

        /// <summary>Read routes.json again. A half-saved file keeps the old routes and says so; the next second tries again.</summary>
        void ReadRoutes(DateTime stamp)
        {
            string text = ReadOrNull(store.RoutesPath);
            if (text != null && Json.Parse(text) == null)
            {
                if (!routesBad) Log.Write("routes.json is not valid JSON: the old routes stay");
                routesBad = true; Say("\u2716 routes.json is not valid. The old routes stay.", true, 10);
                return;
            }
            routesBad = false; routesStamp = stamp; routes = Routes.FromJson(text); Log.Write("routes.json read again");
        }
        bool routesBad;

        /// <summary>Send the waiting requests, or only these; the others keep waiting. Returns what went wrong, or null.</summary>
        string Send(ICollection<string> ids)
        {
            string problem;
            foreach (var kv in Book.Send(ids, DateTime.UtcNow, out problem)) { Log.Write("sent " + kv.Value + " to " + kv.Key); Wake(kv.Key, kv.Value, false, null); }
            if (problem != null) { Say("\u2716 not sent: " + problem, true, 10); Log.Write("send failed: " + problem); }
            return problem;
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
        /// <param name="stop">only a stop message waits, so a worker that does not run stays off</param>
        /// <param name="failed">called with the reason when the worker did not hear it, or null</param>
        void Wake(string surface, int count, bool stop, Action<string> failed)
        {
            if (Quiet) QuietRings++;
            if (NoWake || Quiet) { Log.Write("wake off (TELIC_NO_WAKE=1)"); return; }
            string kit = FindKit();
            if (kit == null) { Say("\u2716 not rung: the kit folder was not found (set kit_dir in settings.json)", true, 15); if (failed != null) failed("no kit folder"); return; }
            string script = Path.Combine(kit, "mcp", "server.py");
            var t = new Thread(() =>
            {
                string reason = null;
                try
                {
                    var psi = new ProcessStartInfo("python", "\"" + script + "\" --wake " + surface + " --count " + count + (stop ? " --if-running" : ""));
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
                if (reason != null) sync.BeginInvoke((Action)(() => { Say("\u2716 not rung: " + reason + ". The notes wait in .kit/notes.json.", true, 20); Log.Write("wake failed: " + reason); if (failed != null) failed(reason); }));
                else Log.Write("wake ok " + surface + " " + count);
            });
            t.IsBackground = true; t.Start();
        }

        // ---- the chip ----
        void UpdateChip(Wait.State w)
        {
            if (DateTime.UtcNow < statusUntil && status != null) { chip.Set(statusError ? "cancel" : "waiting", status, statusError, "Click to open Requests"); return; }
            int queued = Book.Requests.Count(r => r.Queued), working = Book.Requests.Count(r => RequestList.Holds(RequestTab.Working, r));
            if (queued > 0)
            {
                string t, ico = "waiting";
                string count = queued + (queued == 1 ? " note" : " notes");
                if (Book.Held) { ico = "failed"; t = "NOT SENT  " + count + " kept"; }
                else if (w.Kind == Wait.Kind.Counting) t = "WAIT  " + count + "  \u00B7  " + w.Seconds + " s";
                else t = "WAIT  " + count + (w.Kind == Wait.Kind.Manual ? "  \u00B7  press Send" : "  \u00B7  paused");
                chip.Set(ico, t, true, "The wait before the notes go. Click to open Requests: edit, delete or send them now.");
            }
            else if (needs > 0) chip.Set("asks", "FOR YOU  " + needs, false, "A question for you, or a new reply or result. Click to open Requests.");
            else if (working > 0) chip.Set("working", "WORKING  " + working, false, "An AI works on these. Click to open Requests.");
            else if (chip.Visible) chip.Hide();
        }

        // ---- the answer: cards ----
        /// <summary>The card of a request: its picture, name, app, your words, and where to find the part again.</summary>
        CardItem MakeItem(string key, string kind, Request r, string text)
        {
            var part = r.FirstPart; var st = part != null && part.ContainsKey("state") ? Json.Obj(part["state"]) : null;
            var c = new CardItem { Key = key, Kind = kind, Surface = r.Surface, NoteId = r.NoteId, Text = text, Word = r.State == RequestState.Done ? "DONE" : "", You = r.Text, Shot = ShotOf(r), Ai = r.Ai };
            if (part != null) { c.Part = Json.Str(part, "name") ?? ""; c.Selector = Json.Str(part, "selector"); c.StoredPx = StoredPx(part); }
            if (st != null) { c.App = Json.Str(st, "app") ?? ""; c.Exe = Json.Str(st, "bundle_id"); string role = Json.Str(st, "role"); c.PicOnly = role == "Spot" || role == "Area"; }
            return c;
        }

        /// <summary>Every card that is due now: a new reply, a finished change, an open question. Not for the conversation that is open in the panel.</summary>
        List<CardItem> DueItems()
        {
            var all = new List<CardItem>();
            foreach (var r in Book.Requests.Where(r => !r.Queued && !r.Cleared && !(PanelOpen && panel.OpenId == r.Id)))
            {
                var said = Book.Messages(r).LastOrDefault(m => m.From == "agent");
                if (r.State == RequestState.Done && !Book.ResultSeen(r))                 // the done card says it: no second card for the same words
                {
                    var row = Book.Row(r); string sum = row == null ? "" : row.Summary;
                    all.Add(MakeItem("d:" + r.Id, "done", r, sum.Length > 0 ? sum : said != null ? said.Text : "The change is made."));
                }
                else if (r.Unread > 0) { var c = MakeItem("m:" + r.Id + "/" + said.Id, "agent", r, said.Text); c.Ai = said.By; all.Add(c); }
                var q = Book.Question(r);
                if (q != null) { var c = MakeItem("q:" + r.Surface + "/" + q.Id, "question", r, q.Text); c.QuestionId = q.Id; c.Choices = q.Choices; all.Add(c); }
            }
            foreach (var kv in Book.LooseQuestions)
                all.Add(new CardItem { Key = "q:" + kv.Key + "/" + kv.Value.Id, Kind = "question", Surface = kv.Key, QuestionId = kv.Value.Id, Text = kv.Value.Text, Choices = kv.Value.Choices });
            return all;
        }

        /// <summary>A card shows at its part only when the part can be found on the screen now (an area or a spot: when its app runs). Else it waits in Requests, For you.</summary>
        bool OnScreen(CardItem c)
        {
            if (Quiet) return true;                      // the check: its parts are made up
            if (c.Selector == null) return c.Loose;      // a question with no request has no other place
            if (Hit.Resolve(c.Selector) != null) return true;
            if (!c.PicOnly || string.IsNullOrEmpty(c.Exe)) return false;
            try { return Process.GetProcessesByName(Path.GetFileNameWithoutExtension(c.Exe)).Length > 0; } catch (Exception) { return false; }
        }

        void PollCards()
        {
            bool first = firstRead;
            // Only a question and a finished change float; a progress reply waits in Requests, For you. Pop up replies off: nothing floats, but a question with no request has no other place.
            var due = DueItems().Where(c => !parked.Contains(c.Key) && (c.Loose || CardRules.Floats(c.Kind, c.Word, PopReplies))).ToList();
            // A card with a half-typed reply keeps its place until the person sends it or leaves it: a newer one would take the keyboard away.
            foreach (var c in cards.Values.Where(c => c.Typing && !due.Exists(d => d.Key == c.Item.Key) && Book.Find(c.Item.Surface + "/" + c.Item.NoteId) != null).ToList())
            {
                due.RemoveAll(d => d.Surface == c.Item.Surface && d.NoteId == c.Item.NoteId); due.Add(c.Item);
            }
            foreach (var c in due)
            {
                if (cards.ContainsKey(c.Key)) continue;
                bool floats = evaluated.Contains(c.Key) && tickCount % 5 != 0 ? false : OnScreen(c);
                evaluated.Add(c.Key);
                if (floats) NewCard(c, first);
                else if (!first && tray != null && notified.Add(c.Key)) Notify(c);
            }
            var live = new HashSet<string>(due.Select(c => c.Key));
            foreach (var k in new List<string>(cards.Keys))
                if (!live.Contains(k)) CloseCard(k);          // answered, read or gone
            foreach (var c in cards.Values) c.View.Follow();
            if (tickCount % 5 == 0) foreach (var c in cards.Values) PlaceCard(c);
        }

        void CloseCard(string key) { CardForm c; if (cards.TryGetValue(key, out c)) { cards.Remove(key); c.Close(); c.Dispose(); } }

        public PointKey MicKey() { return settings.MicReady ? PointKey.Parse(settings.DictationKey) : null; }

        double CardK() { return CardTextSize.Scale(settings.CardText, SystemFonts.MessageBoxFont.SizeInPoints); }

        void Notify(CardItem c)
        {
            tray.ShowBalloonTip(5000, "Telic " + (c.Kind == "question" ? "? " + AgentLinks.Named(c.Ai).Name + " asks" : "\u2714 DONE"), Limits.Trim(c.Text, 120), ToolTipIcon.Info);
        }

        void NewCard(CardItem item, bool quiet)
        {
            var c = MakeForm(item);
            c.Dismissed += x => Dismiss(x.Item);
            cards[item.Key] = c;
            PlaceCard(c);
            c.Show();
            if (item.Kind == "done") Book.Showed(item.Surface + "/" + item.NoteId);
            if (!quiet && tray != null && notified.Add(item.Key)) Notify(item);
        }

        CardForm MakeForm(CardItem item)
        {
            // The conversation of the request has the same draft. A question with no request has its own; that key has no slash, so it is never taken for a request that is gone.
            var draft = item.Kind == "notice" ? null : DraftOf(item.Loose ? item.Key.Replace('/', ' ') : item.Surface + "/" + item.NoteId);
            var c = new CardForm(item, draft, Quiet ? 1 : Ui.ScaleAtRect(Screen.PrimaryScreen.WorkingArea), CardK(), MicKey(), words => CardReply(item, words));
            c.StoredPx = item.StoredPx;
            return c;
        }

        /// <summary>The administrator card: it shows once for each app, and a click closes it.</summary>
        void ShowNotice(string app, string text)
        {
            var c = MakeForm(new CardItem { Key = "notice:" + app, Kind = "notice", Part = app, Text = text });
            c.Dismissed += x => { x.Close(); x.Dispose(); };
            PlaceCard(c); c.Show();
        }

        void Dismiss(CardItem i)
        {
            if (i.Kind == "question") parked.Add(i.Key); else Book.MarkRead(i.Surface + "/" + i.NoteId);
            CloseCard(i.Key); RefreshAll();
        }

        /// <summary>The words of a card: the answer to its question, or a reply. Returns why they were not saved, or null; then the words stay on the card.</summary>
        string CardReply(CardItem i, string words)
        {
            string id = i.Surface + "/" + i.NoteId;
            try
            {
                var r = i.Kind == "question" ? Book.Find(id) : null;
                if (r != null) Book.Choose(r, new Question { Id = i.QuestionId }, words, DateTime.UtcNow);      // it also rings when the request ended while the person typed
                else if (i.Kind == "question") Book.Answer(i.Surface, i.QuestionId, words, DateTime.UtcNow);
                else Book.Reply(id, words, null, DateTime.UtcNow);
            }
            catch (Exception ex) { return "Not saved: " + ex.Message; }
            RingWorkers(id); CloseCard(i.Key); RefreshAll();
            return null;
        }

        /// <summary>Esc: it leaves point mode and closes the panel that has the keyboard. A card waits in Requests: nothing is lost. The Requests panel has its own keys.</summary>
        void EscapeFrom(Form f)
        {
            if (pointing || f is CommentForm) EndPoint("Esc");
            var c = f as CardForm;
            if (c != null)
            {
                if (c.Item.Kind == "notice") { c.Close(); c.Dispose(); return; }
                parked.Add(c.Item.Key); CloseCard(c.Item.Key);
            }
        }

        /// <summary>Find the part again by its selector. If that fails, draw from the stored box on the stored display.</summary>
        void PlaceCard(CardForm c)
        {
            if (Quiet) { c.Location = new Point(-10000, -10000); return; }
            if (Drag.Moved(c)) return;     // the person put it there: it stays
            Rect? r = c.Item.Selector == null ? null : Hit.Resolve(c.Item.Selector);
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
