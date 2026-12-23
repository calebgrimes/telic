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
        readonly HashSet<string> parked = new HashSet<string>();      // cards the person pushed away with Esc: they wait in the review list
        readonly HashSet<string> evaluated = new HashSet<string>();   // cards whose place on the screen was looked up once
        readonly HashSet<string> notified = new HashSet<string>();
        List<CardItem> reviewItems = new List<CardItem>();
        ReviewForm review;
        ToolStripMenuItem reviewMenu;
        DateTime routesStamp = DateTime.MinValue;

        public Controller(Store s) { store = s; }

        public bool NoWake { get { return Environment.GetEnvironmentVariable("TELIC_NO_WAKE") == "1"; } }

        /// <summary>Starts the app. Returns 0 when it runs, 3 when the Point key could not be registered.</summary>
        public int Start()
        {
            Log.Path = Path.Combine(store.Root, "telic-desktop.log");
            settings = Settings.FromJson(ReadOrNull(store.SettingsPath));
            Theme.Setting = AppearanceRule.Normalize(settings.Appearance); shownDark = Theme.Dark;
            routes = Routes.FromJson(ReadOrNull(store.RoutesPath));
            ReadShared(); wait = new Wait(WaitFor());
            seen = store.AppState();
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
            chip = new ChipForm(); chip.Clicked += ShowList;
            if (keyProblem != null) Say(keyProblem, true, 20);
            tray = new NotifyIcon();
            tray.Icon = IconArt.TrayIcon(); tray.Text = TrayText(); tray.Visible = true;
            BuildMenu();
            timer.Interval = 1000; timer.Tick += (s, e) => Tick(); timer.Start();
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
            reviewMenu = add("done", ReviewText(reviewItems.Count), "Open the changes that wait for your review", ShowReview);
            reviewMenu.Visible = reviewItems.Count > 0;
            add("notes", "Notes", "The notes that wait to go: edit, delete or send them now", ShowList);
            add("settings", "Settings\u2026", "Open Settings: the Point key, the wait, the look, dictation", ShowSettings);
            add("cancel", "Quit", "Quit Telic Desktop", Quit);
            var old = tray.ContextMenuStrip; tray.ContextMenuStrip = menu;
            if (old != null) old.Dispose();
        }

        static string ReviewText(int n) { return n == 0 ? "Review changes" : "Review " + n + (n == 1 ? " change" : " changes"); }

        bool shownDark;
        /// <summary>The look changed (the Appearance setting, or the Windows app mode under System): the panels are built again in the new look.</summary>
        void Rethink()
        {
            shownDark = Theme.Dark;
            RedrawCards();
            if (chip != null) { chip.Close(); chip.Dispose(); }
            chip = new ChipForm(); chip.Clicked += ShowList;
            if (list != null) { bool was = list.Visible; list.Close(); list.Dispose(); list = null; if (was) ShowList(); }
            if (tray != null) BuildMenu();
            if (setForm != null && !setForm.IsDisposed) { setForm.Close(); ShowSettings(); }
        }

        public bool OpenSettingsAtStart;
        public string ShotTestDir;      // --shot-test: run the scripted look at the cards and the Settings window (see ShotTest.cs)

        /// <summary>The tray tip is 63 characters at most: the key, and the count of changes that wait in the review list.</summary>
        string TrayText()
        {
            string t = "Telic Desktop (" + (key == null ? "no key" : key.Text) + ")";
            if (reviewItems.Count > 0) t += " \u00B7 " + reviewItems.Count + " to review";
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
            settings.Picture = picture; settings.TextExcerpt = excerpt;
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
            if (review != null) { review.Close(); review.Dispose(); review = null; }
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
            timer.Stop(); EndPoint("quit");
            if (setForm != null) setForm.Close();     // before the key is let go: closing ends a key recording
            hot.Unregister();
            foreach (var c in new List<CardForm>(cards.Values)) c.Close();
            if (review != null) review.Close();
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
                comment = new CommentForm(Ui.ScaleAtRect(new Rectangle((int)PickedParts[0].Px.X, (int)PickedParts[0].Px.Y, 10, 10)));
                comment.SendRequested += SendNote;
                comment.Cancelled += () => EndPoint("cancel");
                comment.PickRemoved += RemovePick;
                comment.Show();
            }
            ShowPicks();
            comment.ClearError();
            Native.SetWindowPos(comment.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, 0x0001 | 0x0002);
            comment.Activate(); comment.FocusWords();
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
            try
            {
                var q = store.Queue(surface); q.Add(note);
                store.SaveQueue(surface, q);
            }
            catch (Exception ex) { comment.ShowError("could not save the note: " + ex.Message); return; }
            autoBlocked = false;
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
            if (DateTime.UtcNow < statusUntil && status != null) { chip.Set(statusError ? "cancel" : "waiting", status, statusError, "Click for the notes list"); return; }
            if (queued > 0)
            {
                string t, ico = "waiting";
                string count = queued + (queued == 1 ? " note" : " notes");
                if (autoBlocked) { ico = "cancel"; t = "NOT SENT  " + count + " kept"; }
                else if (w.Kind == Wait.Kind.Counting) t = "WAIT  " + count + "  \u00B7  " + w.Seconds + " s";
                else t = "WAIT  " + count + (w.Kind == Wait.Kind.Manual ? "  \u00B7  press Send" : "  \u00B7  paused");
                chip.Set(ico, t, true, "The wait before the notes go. Click to edit, delete or send now.");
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
            if (done > 0) chip.Set("done", "DONE  " + done, false, "Finished notes");
            else if (working > 0) chip.Set("working", "WORKING  " + working, true, "The worker is on these notes");
            else if (sentN > 0) chip.Set("send", "SENT  " + sentN, true, "Sent, waiting for the worker");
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
                    rows.Add(new ListForm.Row { Surface = s, NoteId = Json.Str(n, "id"), Words = words, Label = "WAIT  [" + s + "]  " + Limits.Trim(words, 70) });
                }
            list.SetRows(rows);
        }

        // ---- the answer: cards ----
        /// <summary>The first part of each sent note, by note id and by part id.</summary>
        Dictionary<string, Dictionary<string, object>> NoteParts(string surface, out Dictionary<string, Dictionary<string, object>> byPartId, out Dictionary<string, Dictionary<string, object>> notes)
        {
            var byNote = new Dictionary<string, Dictionary<string, object>>();
            byPartId = new Dictionary<string, Dictionary<string, object>>();
            notes = new Dictionary<string, Dictionary<string, object>>();
            foreach (var n in store.Sent(surface))
            {
                var parts = n.ContainsKey("parts") ? Json.Arr(n["parts"]) : null;
                if (parts == null || parts.Count == 0) continue;
                byNote[Json.Str(n, "id")] = Json.Obj(parts[0]);
                notes[Json.Str(n, "id")] = n;
                foreach (var p in parts) { var d = Json.Obj(p); if (d != null) byPartId[Json.Str(d, "id")] = d; }
            }
            return byNote;
        }

        /// <summary>The card for a note part: its picture, name, app, your words, and where to find the part again.</summary>
        CardItem MakeItem(string key, string kind, string surface, string id, Dictionary<string, object> part, Dictionary<string, object> note, string text, IList<string> choices, string word)
        {
            var c = new CardItem { Key = key, Kind = kind, Surface = surface, NoteId = id, Text = text, Word = word, Choices = choices ?? new List<string>() };
            c.SeenKeys.Add(key);
            if (note != null) c.You = Json.Str(note, "text") ?? "";
            if (part != null)
            {
                c.Part = Json.Str(part, "name") ?? ""; c.Selector = Json.Str(part, "selector"); c.StoredPx = StoredPx(part);
                var st = part.ContainsKey("state") ? Json.Obj(part["state"]) : null;
                if (st != null)
                {
                    c.App = Json.Str(st, "app") ?? ""; c.Exe = Json.Str(st, "bundle_id");
                    string role = Json.Str(st, "role"); c.PicOnly = role == "Spot" || role == "Area";
                    string pic = Json.Str(st, "picture");
                    if (!string.IsNullOrEmpty(pic)) c.Shot = Path.Combine(store.Dir(surface), pic.Replace('/', Path.DirectorySeparatorChar));
                }
            }
            return c;
        }

        /// <summary>Every card that is due now: an agent message the person has not seen, a done change, an open question.</summary>
        List<CardItem> DueItems(List<string> surfaces)
        {
            var all = new List<CardItem>();
            foreach (var s in surfaces)
            {
                Dictionary<string, Dictionary<string, object>> byPart, notes;
                var byNote = NoteParts(s, out byPart, out notes);
                var rows = store.Ledger(s);
                foreach (var kv in byNote)
                {
                    string noteId = kv.Key;
                    LedgerRow row; rows.TryGetValue(noteId, out row);
                    string word = Store.StateWord(false, row);
                    var agent = store.Thread(s, noteId).Where(m => m.From == "agent").ToList();
                    var last = agent.Count > 0 ? agent[agent.Count - 1] : null;
                    string doneKey = "done:" + noteId;
                    bool doneCard = word == "DONE" && !seen.Contains(doneKey);
                    // A finished change shows one card, not two (its done card and its last message).
                    if (last != null && !doneCard && !seen.Contains("msg:" + last.Id))
                        all.Add(MakeItem("msg:" + last.Id, "agent", s, noteId, kv.Value, notes[noteId], last.Text, null, word));
                    if (doneCard)
                    {
                        var c = MakeItem(doneKey, "done", s, noteId, kv.Value, notes[noteId], row.Summary.Length > 0 ? row.Summary : (last != null ? last.Text : "The change is made."), null, word);
                        if (last != null) c.SeenKeys.Add("msg:" + last.Id);
                        all.Add(c);
                    }
                }
                foreach (var q in store.OpenQuestions(s))
                {
                    Dictionary<string, object> part = null;
                    if (q.Point != null && !byNote.TryGetValue(q.Point, out part)) byPart.TryGetValue(q.Point, out part);
                    string noteId = null;
                    if (q.Point != null && notes.ContainsKey(q.Point)) noteId = q.Point;
                    all.Add(MakeItem("q:" + s + ":" + q.Id, "question", s, q.Id, part, noteId == null ? null : notes[noteId], q.Text, q.Choices, ""));
                }
            }
            return all;
        }

        /// <summary>A card shows at its part only when the part can be found on the screen now (an area or a spot: when its app runs). Else it waits in the review list.</summary>
        static bool OnScreen(CardItem c)
        {
            if (c.Selector == null) return false;
            if (Hit.Resolve(c.Selector) != null) return true;
            if (!c.PicOnly || string.IsNullOrEmpty(c.Exe)) return false;
            try { return Process.GetProcessesByName(Path.GetFileNameWithoutExtension(c.Exe)).Length > 0; } catch (Exception) { return false; }
        }

        void PollCards(List<string> surfaces)
        {
            bool first = firstRead; firstRead = false;
            var all = DueItems(surfaces);
            Func<CardItem, bool> pops = c => CardRules.Floats(c.Kind, c.Word, PopReplies);
            if (first && !File.Exists(store.AppStatePath))    // no memory file yet: old answers are history, not news. Questions stay.
            {
                foreach (var c in all) if (c.Kind != "question") foreach (var k in c.SeenKeys) if (!seen.Contains(k)) seen.Add(k);
                try { store.SaveAppState(seen); } catch (Exception ex) { Say("\u2716 could not save app-state.json: " + ex.Message, true, 8); }
                all.RemoveAll(c => c.Kind != "question");
            }
            var live = new HashSet<string>(all.Where(pops).Select(c => c.Key));
            var waiting = new List<CardItem>();
            foreach (var c in all)
            {
                if (cards.ContainsKey(c.Key) && pops(c)) continue;
                // only a question and a finished change float; a progress reply goes quietly to the review list
                bool floats = pops(c) && !parked.Contains(c.Key) && (evaluated.Contains(c.Key) && tickCount % 5 != 0 ? false : OnScreen(c));
                evaluated.Add(c.Key);
                if (floats) NewCard(c, first);
                else
                {
                    waiting.Add(c);
                    if (pops(c) && !first && tray != null && notified.Add(c.Key)) Notify(c);
                }
            }
            foreach (var k in new List<string>(cards.Keys))
                if (!live.Contains(k)) { var c = cards[k]; cards.Remove(k); c.Close(); c.Dispose(); }   // answered or gone
            if (tickCount % 5 == 0) foreach (var c in cards.Values) PlaceCard(c);
            if (!reviewItems.Select(c => c.Key).SequenceEqual(waiting.Select(c => c.Key)))
            {
                reviewItems = waiting;
                if (review != null) review.SetItems(reviewItems, MicKey());
                if (tray != null) tray.Text = TrayText();
                if (reviewMenu != null) { reviewMenu.Visible = waiting.Count > 0; reviewMenu.Text = ReviewText(waiting.Count); }
            }
        }

        PointKey MicKey() { return settings.MicReady ? PointKey.Parse(settings.DictationKey) : null; }

        double CardK() { return CardTextSize.Scale(settings.CardText, SystemFonts.MessageBoxFont.SizeInPoints); }

        void Notify(CardItem c)
        {
            tray.ShowBalloonTip(5000, "Telic " + (c.Kind == "question" ? "? question" : "\u2714 DONE"), Limits.Trim(c.Text, 120), ToolTipIcon.Info);
        }

        void NewCard(CardItem item, bool quiet)
        {
            var c = MakeForm(item);
            c.Dismissed += x => Dismiss(x.Item);
            c.Replied += (x, words) => Reply(x.Item, words);
            c.Answered += (x, words) => Answer(x.Item, words);
            cards[item.Key] = c;
            PlaceCard(c);
            c.Show();
            if (!quiet && tray != null && notified.Add(item.Key)) Notify(item);
        }

        CardForm MakeForm(CardItem item)
        {
            var c = new CardForm(item, Ui.ScaleAtRect(Screen.PrimaryScreen.WorkingArea), CardK(), MicKey());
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
            foreach (var k in i.SeenKeys) MarkSeen(k);
            Settled(i);
        }

        void Reply(CardItem i, string words)
        {
            try { store.AddPersonMessage(i.Surface, i.NoteId, words); foreach (var k in i.SeenKeys) MarkSeen(k); Settled(i); Wake(i.Surface, 1); }
            catch (Exception ex) { Say("\u2716 reply not saved: " + ex.Message, true, 10); }
        }

        void Answer(CardItem i, string words)
        {
            try { store.Answer(i.Surface, i.NoteId, words); Settled(i); }
            catch (Exception ex) { Say("\u2716 answer not saved: " + ex.Message, true, 10); }
        }

        /// <summary>A card was seen or answered: its window goes, and the lists are read again at once.</summary>
        void Settled(CardItem i)
        {
            CardForm c;
            if (cards.TryGetValue(i.Key, out c)) { cards.Remove(i.Key); c.Close(); c.Dispose(); }
            try { PollCards(store.Surfaces()); } catch (Exception ex) { Say("\u2716 " + ex.Message, true, 8); }
        }

        void ShowReview()
        {
            if (reviewItems.Count == 0) return;
            if (review == null || review.IsDisposed)
            {
                review = new ReviewForm(Ui.ScaleAtRect(Screen.PrimaryScreen.WorkingArea), CardK());
                review.Dismissed += Dismiss; review.Replied += Reply; review.Answered += Answer;
                review.ListClosed += () => review.Hide();
            }
            review.SetItems(reviewItems, MicKey());
            review.Show(); review.Activate();
        }

        /// <summary>Esc: it leaves point mode and closes the panel that has the keyboard. A card goes to the review list: nothing is lost.</summary>
        void EscapeFrom(Form f)
        {
            if (pointing || comment != null) EndPoint("Esc");
            var c = f as CardForm;
            if (c != null)
            {
                if (c.Item.Kind == "notice") { c.Close(); c.Dispose(); return; }
                parked.Add(c.Item.Key); cards.Remove(c.Item.Key); c.Close(); c.Dispose();
                try { PollCards(store.Surfaces()); } catch (Exception ex) { Say("\u2716 " + ex.Message, true, 8); }
            }
            else if (f is ReviewForm || f is ListForm) f.Hide();
        }

        /// <summary>Find the part again by its selector. If that fails, draw from the stored box on the stored display.</summary>
        void PlaceCard(CardForm c)
        {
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
