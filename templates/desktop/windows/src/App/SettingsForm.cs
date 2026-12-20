using System;
using System.Drawing;
using System.Windows.Forms;

namespace Telic
{
    /// <summary>
    /// Settings, in the same plain rows as the Settings panel of a Telic page: a symbol, a short name, the control.
    /// The details are in the tooltip of each row. The form only draws; Controller keeps the rules and the files.
    /// </summary>
    class SettingsForm : Form
    {
        readonly Controller ctl;
        readonly double scale;
        readonly ToolTip tips = new ToolTip { AutoPopDelay = 20000, InitialDelay = 300 };
        readonly Button keyBtn, resetBtn;
        readonly NumericUpDown waitBox;
        readonly CheckBox pictureBox, excerptBox;
        readonly Label problem, keyStatus, uiaStatus;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        bool loading;
        int ticks;

        public SettingsForm(Controller c)
        {
            ctl = c; scale = Ui.ScaleAtRect(Screen.PrimaryScreen.WorkingArea);
            Text = "Telic settings"; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; MinimizeBox = false; BackColor = Ui.Paper;
            ClientSize = new Size(S(460), S(346));

            Add(Glyph("\uE713", 18), 16, 14, 28, 28);
            Add(Ui.Lbl("Settings", 17 * scale, true, Ui.Ink), 46, 14, 300, 28);

            string keyWhy = "Press this key over any app to point at a part. It is the same key in every Telic page. Click the button, then press the new key. Esc cancels.";
            keyBtn = Ui.Btn("", Ui.Paper, Ui.Blue, scale); resetBtn = Ui.Btn("Reset", Ui.Paper, Ui.Blue, scale);
            keyBtn.Click += (s, e) => { if (ctl.Recording) StopRecording(); else StartRecording(); };
            resetBtn.Click += (s, e) => { Say(ctl.ResetKey()); Refresh(); };
            Row("\uE765", "Point key", keyWhy, 60, keyBtn, 246, 130, 34);
            Add(resetBtn, 384, 60, 60, 34);
            tips.SetToolTip(resetBtn, "Default: Alt+C. It goes back to Alt+C in every Telic page too.");
            problem = Ui.Lbl("", 12 * scale, false, Ui.OrangeDark);
            Add(problem, 52, 98, 392, 20);

            waitBox = new NumericUpDown { Minimum = 5, Maximum = 600, Increment = 5, Font = Ui.F(14 * scale, false) };
            waitBox.ValueChanged += (s, e) => Changed();
            Row("\uE916", "Wait before sending", "After your last note, Telic waits this long, then sends all notes at once. A new note starts the wait again. 5 to 600 seconds.", 124, waitBox, 330, 90, 30);
            Add(Ui.Lbl("s", 14 * scale, false, Ui.Ink), 424, 128, 20, 24);

            pictureBox = Toggle(); excerptBox = Toggle();
            Row("\uE722", "Picture of the part", "A small picture of the part goes with the note. It stays on this computer.", 170, pictureBox, 330, 114, 30);
            Row("\uE8E9", "A little of its text", "A short piece of the part's own text goes with the note, so the worker can find it.", 216, excerptBox, 330, 114, 30);

            Add(new Panel { BackColor = Color.FromArgb(200, 204, 210) }, 16, 262, 428, 1);
            Add(Ui.Lbl("What Telic needs on this computer", 13 * scale, true, Ui.Ink), 16, 272, 428, 22);
            keyStatus = Ui.Lbl("", 14 * scale, true, Ui.Blue); uiaStatus = Ui.Lbl("", 14 * scale, true, Ui.Blue);
            Add(keyStatus, 16, 298, 428, 22); Add(uiaStatus, 16, 322, 428, 22);
            tips.SetToolTip(keyStatus, "Windows gives the Point key to one app. If another app has it, Telic keeps the old key and says so here.");
            tips.SetToolTip(uiaStatus, "UI Automation is how Telic reads the part under the pointer. Windows asks for no permission. It cannot read an app that runs as administrator, unless Telic runs as administrator too.");

            Deactivate += (s, e) => StopRecording();
            FormClosing += (s, e) => StopRecording();
            tick.Interval = 1000; tick.Tick += (s, e) => { ticks++; Refresh(); };
            Load += (s, e) => { Refresh(); tick.Start(); };
            FormClosed += (s, e) => { tick.Stop(); tick.Dispose(); };
        }

        int S(double v) { return Ui.S(v, scale); }

        void Add(Control c, int x, int y, int w, int h) { c.SetBounds(S(x), S(y), S(w), S(h)); Controls.Add(c); }

        Label Glyph(string glyph, double px)
        {
            var l = Ui.Lbl(glyph, px * scale, false, Ui.Blue);
            l.Font = new Font("Segoe MDL2 Assets", (float)(px * scale), FontStyle.Regular, GraphicsUnit.Pixel);
            return l;
        }

        /// <summary>One row: an icon, a short name, the control. The same tooltip is on all three.</summary>
        void Row(string glyph, string name, string why, int y, Control control, int x, int w, int h)
        {
            var icon = Glyph(glyph, 18); icon.TextAlign = ContentAlignment.MiddleCenter;
            var label = Ui.Lbl(name, 14 * scale, false, Ui.Ink); label.TextAlign = ContentAlignment.MiddleLeft;
            Add(icon, 16, y, 28, 34); Add(label, 52, y, 190, 34); Add(control, x, y + (34 - h) / 2, w, h);
            tips.SetToolTip(icon, why); tips.SetToolTip(label, why); tips.SetToolTip(control, why);
        }

        CheckBox Toggle()
        {
            var b = new CheckBox { Font = Ui.F(14 * scale, true), ForeColor = Ui.Ink, BackColor = Color.Transparent, FlatStyle = FlatStyle.System };
            b.CheckedChanged += (s, e) => { b.Text = b.Checked ? "\u2714 On" : "\u25CB Off"; Changed(); };
            return b;
        }

        void Say(string error) { problem.Text = error == null ? "" : "\u2716 " + error; }

        void Changed()
        {
            if (loading) return;
            Say(ctl.SaveSettings((int)waitBox.Value, pictureBox.Checked, excerptBox.Checked));
        }

        // ---- the Point key: press the new key ----
        void StartRecording()
        {
            Say(null); ctl.RecordStart(); Refresh();
        }

        void StopRecording()
        {
            if (!ctl.Recording) return;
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
            string err = ctl.SaveKey(k);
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
                bool rec = ctl.Recording;
                keyBtn.Text = rec ? "Press a key\u2026" : ctl.KeyText;
                keyBtn.BackColor = rec ? Ui.Orange : Ui.Paper; keyBtn.ForeColor = Ui.Ink; keyBtn.FlatAppearance.BorderColor = rec ? Ui.Orange : Ui.Blue;
                if (!waitBox.Focused) waitBox.Value = Math.Min(Math.Max(ctl.WaitSeconds, 5), 600);
                pictureBox.Checked = ctl.PictureOn; excerptBox.Checked = ctl.ExcerptOn;
                pictureBox.Text = pictureBox.Checked ? "\u2714 On" : "\u25CB Off"; excerptBox.Text = excerptBox.Checked ? "\u2714 On" : "\u25CB Off";
                string t; bool ok = ctl.KeyStatus(out t);
                keyStatus.Text = "Point key   " + t; keyStatus.ForeColor = ok ? Ui.Blue : Ui.OrangeDark;
                if (ticks % 5 == 0 || uiaStatus.Text.Length == 0)       // the UI Automation probe is a call to another process: not every second
                {
                    bool uia = Hit.UiaReady();
                    uiaStatus.Text = "Reading other apps   " + (uia ? "\u2714 Ready (UI Automation)" : "\u2716 UI Automation does not answer");
                    uiaStatus.ForeColor = uia ? Ui.Blue : Ui.OrangeDark;
                }
            }
            finally { loading = false; }
            base.Refresh();
        }
    }
}
