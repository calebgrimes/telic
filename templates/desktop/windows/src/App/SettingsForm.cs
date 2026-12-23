using System;
using System.Drawing;
using System.Windows.Forms;

namespace Telic
{
    /// <summary>
    /// Settings, in the same grouped rows as the Settings panel of the Mac build: a short name, the control, the details in the hover text.
    /// The form only draws; Controller keeps the rules and the files.
    /// </summary>
    class SettingsForm : Form
    {
        readonly Controller ctl;
        readonly double scale;
        readonly Button keyBtn, resetBtn, dictBtn;
        readonly ComboBox sizeBox, engineBox, lookBox, sendBox;
        static readonly string[] SizeKeys = { "system", "larger", "largest" }, EngineKeys = { "", "superwhisper", "wisprflow" }, LookKeys = { "", "light", "dark" };
        bool dictRec;
        readonly TelicToggle pictureBox, excerptBox, popBox;
        readonly IconText problem, keyStatus, uiaStatus;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        Control host; int hostX, hostY;     // rows are drawn inside a group panel; Add takes screen-of-the-form positions
        bool loading;
        int ticks;

        public SettingsForm(Controller c)
        {
            ctl = c; scale = Ui.ScaleAtRect(Screen.PrimaryScreen.WorkingArea);
            Text = "Telic settings"; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; MinimizeBox = false; Ui.Skin(this);
            ClientSize = new Size(S(460), S(592));
            host = this;

            var head = Ui.Say("settings", "Settings", 18 * scale, true, Theme.Ink, scale); head.Tint = Theme.Accent; head.IconPx = S(22);
            Add(head, 16, 12, 428, 28); Ui.Tip(head, "Telic settings. They save as you change them.");
            var sub = Ui.Lbl("Telic Desktop \u00B7 hover a row to see what it does", 12 * scale, false, Theme.Mute); Add(sub, 16, 40, 428, 18);

            Group(64, 242);
            string keyWhy = "Press this key over any app to point at a part. It is the same key in every Telic page. Click the button, then press the new key. Esc cancels.";
            keyBtn = Ui.Soft("", "", scale);
            keyBtn.Click += (s, e) => { if (ctl.Recording) StopRecording(); else StartRecording(); };
            Row("Point key", keyWhy, 64, keyBtn, 250, 130, 30);
            resetBtn = Ui.GhostBtn("reply", scale, Theme.Mute, 28, 14); resetBtn.BackColor = Theme.Well;
            resetBtn.Click += (s, e) => { Say(ctl.ResetKey()); Refresh(); };
            Add(resetBtn, 402, 71, 28, 28);
            Ui.Tip(resetBtn, "Back to the default key: Alt+C. It goes back to Alt+C in every Telic page too.");
            problem = Ui.Say("", "", 12 * scale, false, Theme.Agent, scale);
            Add(problem, 24, 106, 410, 20);
            Line(24, 128);

            sendBox = Combo("Normal", "5 s", "15 s", "30 s", "60 s", "Only when I press Send");
            Row("Send after", "Telic waits this long after your last request, then sends them all. The Telic pages use the same choice. Normal is this app's own wait (debounce_seconds in settings.json).", 130, sendBox, 246, 184, 30);
            Line(24, 174);

            popBox = Toggle();
            Row("Pop up replies", "On: a card opens when a reply comes. Off: only the count changes, and the reply waits in Requests. The Telic pages use the same choice.", 174, popBox, 330, 100, 30);
            Line(24, 218);
            pictureBox = Toggle(); excerptBox = Toggle();
            Row("Picture of the part", "A small picture of the part goes with the note. It stays on this computer.", 218, pictureBox, 330, 100, 30);
            Line(24, 262);
            Row("A little of its text", "A short piece of the part's own text goes with the note, so the worker can find it.", 262, excerptBox, 330, 100, 30);

            Group(318, 176);
            lookBox = Combo("System", "Light", "Dark");
            Row("Appearance", "Light or dark panels. System follows the Windows app mode (Settings, Personalization, Colors).", 318, lookBox, 330, 100, 30);
            Line(24, 362);
            sizeBox = Combo("System", "Larger", "Largest");
            Row("Card text size", "The text on the cards that come back. System is the Windows text size. Larger adds 3 points, Largest adds 6. The text, the card and the picture grow together.", 362, sizeBox, 330, 100, 30);
            Line(24, 406);
            engineBox = Combo("Off", "Superwhisper", "Wispr Flow");
            Row("Dictation", "A mic button on each card presses your dictation app's key for you. Pick the app, then record the key it listens for (set in that app). Off hides the mic button.", 406, engineBox, 306, 124, 30);
            Line(24, 450);
            dictBtn = Ui.Soft("", "", scale);
            dictBtn.Click += (s, e) => { if (dictRec) StopRecording(); else StartDictRecording(); };
            Row("Dictation key", "The key your dictation app listens for. Click the button, then press it (Ctrl or Alt with a letter or digit, or F1 to F12). Esc cancels.", 450, dictBtn, 306, 124, 30);

            host = this; hostX = 0; hostY = 0;
            var need = Ui.Lbl("What Telic needs on this computer", 13 * scale, true, Theme.Ink); Add(need, 16, 508, 428, 22);
            keyStatus = Ui.Say("done", "", 14 * scale, true, Theme.Accent, scale); uiaStatus = Ui.Say("done", "", 14 * scale, true, Theme.Accent, scale);
            Add(keyStatus, 16, 534, 428, 24); Add(uiaStatus, 16, 560, 428, 24);
            Ui.Tip(need, "Windows gives Telic no permission screens. These two lines show that Telic can use its key and read other apps.");
            Ui.Tip(keyStatus, "Windows gives the Point key to one app. If another app has it, Telic keeps the old key and says so here.");
            Ui.Tip(uiaStatus, "UI Automation is how Telic reads the part under the pointer. Windows asks for no permission. It cannot read an app that runs as administrator, unless Telic runs as administrator too.");

            Deactivate += (s, e) => StopRecording();
            FormClosing += (s, e) => StopRecording();
            tick.Interval = 1000; tick.Tick += (s, e) => { ticks++; Refresh(); };
            Load += (s, e) => { Refresh(); tick.Start(); };
            FormClosed += (s, e) => { tick.Stop(); tick.Dispose(); };
        }

        int S(double v) { return Ui.S(v, scale); }

        /// <summary>Add a control at a position given from the top left of the form; inside a group the position is made relative to the group.</summary>
        void Add(Control c, int x, int y, int w, int h) { c.SetBounds(S(x - hostX), S(y - hostY), S(w), S(h)); host.Controls.Add(c); }

        /// <summary>A soft group panel (the "well"); the rows that follow are drawn inside it.</summary>
        void Group(int y, int h)
        {
            var g = new Panel { BackColor = Theme.Well };
            g.SetBounds(S(12), S(y), S(436), S(h)); Controls.Add(g); Ui.RoundCtl(g, S(8));
            host = g; hostX = 12; hostY = y;
        }

        void Line(int x, int y) { Add(new Panel { BackColor = Theme.Edge }, x, y, 412, 1); }

        /// <summary>One row: a short name, the control. The same hover text is on both.</summary>
        void Row(string name, string why, int y, Control control, int x, int w, int h)
        {
            var label = Ui.Lbl(name, 14 * scale, false, Theme.Ink); label.TextAlign = ContentAlignment.MiddleLeft;
            Add(label, 24, y, 220, 44); Add(control, x, y + (44 - h) / 2, w, h);
            Ui.Tip(label, why); Ui.Tip(control, why);
        }

        ComboBox Combo(params string[] items)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Ui.F(14 * scale, false), FlatStyle = FlatStyle.Flat };
            Ui.Field(c);
            c.Items.AddRange(items);
            c.SelectedIndexChanged += (s, e) => Changed();
            return c;
        }

        TelicToggle Toggle()
        {
            var b = new TelicToggle { Font = Ui.F(14 * scale, true) };
            b.CheckedChanged += (s, e) => Changed();
            return b;
        }

        void Say(string error) { problem.Ico = error == null ? "" : "cancel"; problem.Text = error == null ? "" : Ui.NoMark(error); }

        void Changed()
        {
            if (loading) return;
            Say(ctl.SaveShared(SharedSettings.SendAfterChoices[Math.Max(0, sendBox.SelectedIndex)], popBox.Checked) ?? ctl.SaveSettings(pictureBox.Checked, excerptBox.Checked, SizeKeys[Math.Max(0, sizeBox.SelectedIndex)], EngineKeys[Math.Max(0, engineBox.SelectedIndex)], LookKeys[Math.Max(0, lookBox.SelectedIndex)]));
        }

        // ---- the Point key: press the new key ----
        void StartRecording()
        {
            Say(null); ctl.RecordStart(); Refresh();
        }

        void StartDictRecording()
        {
            Say(null); dictRec = true; ctl.RecordStart(); Refresh();     // the Point key is let go while the dictation key is pressed
        }

        void StopRecording()
        {
            if (!ctl.Recording) return;
            dictRec = false;
            ctl.RecordStop();
            if (!IsDisposed) Refresh();
        }

        static string KeyName(Keys code)
        {
            if ((code >= Keys.A && code <= Keys.Z) || (code >= Keys.D0 && code <= Keys.D9)) return ((char)code).ToString();
            if (code >= Keys.F1 && code <= Keys.F12) return "F" + (code - Keys.F1 + 1);
            return null;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!ctl.Recording) return base.ProcessCmdKey(ref msg, keyData);
            Keys code = keyData & Keys.KeyCode;
            if (code == Keys.Escape) { StopRecording(); return true; }
            if (code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu || code == Keys.LWin || code == Keys.RWin) return true;   // wait for the real key
            string name = KeyName(code);
            var k = name == null ? null : PointKey.FromPress((keyData & Keys.Control) != 0, (keyData & Keys.Alt) != 0, (keyData & Keys.Shift) != 0, name);
            if (k == null) { Say("Use Ctrl or Alt with a letter or digit, or F1 to F12."); return true; }
            string err = dictRec ? ctl.SaveDictationKey(k) : ctl.SaveKey(k);
            StopRecording();                 // registers the new key (or the old key if it was not saved)
            Say(err);
            return true;
        }

        // ---- show the real state ----
        public override void Refresh()
        {
            loading = true;
            try
            {
                bool rec = ctl.Recording && !dictRec;
                keyBtn.Text = rec ? "Press a key\u2026" : ctl.KeyText;
                keyBtn.ForeColor = rec ? Theme.Agent : Theme.Ink;
                string normal = "Normal (" + ctl.NormalWait + " s)"; if ((string)sendBox.Items[0] != normal) sendBox.Items[0] = normal;
                sendBox.SelectedIndex = Array.IndexOf(SharedSettings.SendAfterChoices, ctl.SendAfter); popBox.Checked = ctl.PopReplies;      // an open window follows the file, so it never writes an old choice back
                pictureBox.Checked = ctl.PictureOn; excerptBox.Checked = ctl.ExcerptOn;
                int si = Array.IndexOf(SizeKeys, ctl.CardText), ei = Array.IndexOf(EngineKeys, ctl.DictationEngine), li = Array.IndexOf(LookKeys, ctl.Appearance);
                sizeBox.SelectedIndex = Math.Max(0, si); engineBox.SelectedIndex = Math.Max(0, ei); lookBox.SelectedIndex = Math.Max(0, li);
                bool engineOn = ctl.DictationEngine.Length > 0;
                dictBtn.Enabled = engineOn;
                dictBtn.Text = dictRec ? "Press a key\u2026" : engineOn ? ctl.DictationKeyText : "Off";
                dictBtn.ForeColor = dictRec ? Theme.Agent : engineOn ? Theme.Ink : Theme.Mute;
                string t; bool ok = ctl.KeyStatus(out t);
                keyStatus.Ico = ok ? "done" : ctl.Recording ? "waiting" : "cancel"; keyStatus.Text = "Point key   " + t; keyStatus.ForeColor = ok ? Theme.Accent : Theme.Agent;
                if (ticks % 5 == 0 || uiaStatus.Text.Length == 0)       // the UI Automation probe is a call to another process: not every second
                {
                    bool uia = Hit.UiaReady();
                    uiaStatus.Ico = uia ? "done" : "cancel";
                    uiaStatus.Text = "Reading other apps   " + (uia ? "Ready (UI Automation)" : "UI Automation does not answer");
                    uiaStatus.ForeColor = uia ? Theme.Accent : Theme.Agent;
                }
            }
            finally { loading = false; }
            base.Refresh();
        }
    }
}
