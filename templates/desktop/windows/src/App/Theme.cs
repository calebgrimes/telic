using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace Telic
{
    /// <summary>
    /// The one Telic look, "Native frost" (look B, Mac 0.30.18): a soft panel with a hairline edge, in a light or a dark value of every color.
    /// The Appearance setting (System, Light, Dark) picks which value shows. Blue is the person and good; orange is the agent and the wait.
    /// shortcut: a flat tinted surface, not a live blur of what is behind the panel; add the Windows 11 backdrop when it can be checked on a screen.
    /// </summary>
    static class Theme
    {
        /// <summary>"" (System), "light" or "dark": the Appearance setting.</summary>
        public static string Setting = "";
        /// <summary>A render or a test can force one look. Null follows Setting.</summary>
        public static bool? Force;

        public static bool Dark
        {
            get
            {
                if (Force.HasValue) return Force.Value;
                object v = null;
                if (AppearanceRule.Normalize(Setting).Length == 0)
                {
                    try { v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1); }
                    catch (Exception) { }
                }
                return AppearanceRule.IsDark(Setting, v);
            }
        }

        static Color Rgb(int r, int g, int b) { return Color.FromArgb(r, g, b); }
        static Color Pick(Color light, Color dark) { return Dark ? dark : light; }
        /// <summary>A color with some alpha laid over the surface: a WinForms control cannot hold alpha, so the blend is done here.</summary>
        public static Color Over(Color top, double alpha, Color under)
        {
            Func<int, int, int> m = (t, u) => (int)Math.Round(t * alpha + u * (1 - alpha));
            return Color.FromArgb(m(top.R, under.R), m(top.G, under.G), m(top.B, under.B));
        }

        public static Color Surface { get { return Pick(Rgb(248, 248, 250), Rgb(38, 38, 42)); } }
        public static Color Ink { get { return Pick(Rgb(29, 29, 31), Rgb(242, 242, 242)); } }
        public static Color Mute { get { return Pick(Rgb(92, 92, 99), Rgb(168, 168, 174)); } }
        /// <summary>Blue: the person, the main action, done.</summary>
        public static Color Accent { get { return Pick(Rgb(0, 114, 178), Rgb(86, 180, 233)); } }
        public static Color AccentInk { get { return Pick(Color.White, Rgb(8, 32, 45)); } }
        /// <summary>Orange that reads as text on each surface: the agent, the wait, a problem.</summary>
        public static Color Agent { get { return Pick(Rgb(154, 91, 0), Rgb(230, 159, 0)); } }
        public static Color Field { get { return Dark ? Over(Color.White, 0.07, Surface) : Color.White; } }
        public static Color FieldEdge { get { return Dark ? Over(Color.White, 0.14, Surface) : Over(Color.Black, 0.12, Surface); } }
        public static Color Well { get { return Dark ? Over(Color.White, 0.05, Surface) : Over(Color.Black, 0.04, Surface); } }
        public static Color Ghost { get { return Dark ? Over(Color.White, 0.09, Surface) : Over(Color.Black, 0.06, Surface); } }
        /// <summary>The hairline around a panel.</summary>
        public static Color Edge { get { return Dark ? Over(Color.White, 0.12, Surface) : Over(Color.Black, 0.10, Surface); } }
    }

    /// <summary>Telic's own icons, drawn from templates/desktop/icons.json (embedded at build time) with round caps and joins on the 24 grid.</summary>
    static class IconArt
    {
        static IconSet set;
        static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();

        public static IconSet Set
        {
            get
            {
                if (set == null)
                    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icons.json"))
                    using (var r = new StreamReader(s, Encoding.UTF8)) set = IconSet.Parse(r.ReadToEnd());
                return set;
            }
        }

        static GraphicsPath Build(List<PathCmd> cmds)
        {
            var gp = new GraphicsPath(); PointF cur = PointF.Empty;
            foreach (var c in cmds)
            {
                if (c.Op == PathOp.Move) { gp.StartFigure(); cur = new PointF((float)c.X1, (float)c.Y1); }
                else if (c.Op == PathOp.Line) { var p = new PointF((float)c.X1, (float)c.Y1); gp.AddLine(cur, p); cur = p; }
                else if (c.Op == PathOp.Quad)
                {
                    var q = new PointF((float)c.X1, (float)c.Y1); var e = new PointF((float)c.X2, (float)c.Y2);
                    // A quadratic curve is a cubic curve with its controls two thirds of the way to the control point.
                    gp.AddBezier(cur, new PointF(cur.X + 2f / 3f * (q.X - cur.X), cur.Y + 2f / 3f * (q.Y - cur.Y)), new PointF(e.X + 2f / 3f * (q.X - e.X), e.Y + 2f / 3f * (q.Y - e.Y)), e);
                    cur = e;
                }
                else gp.CloseFigure();
            }
            return gp;
        }

        /// <summary>Draw one icon into a square box. The stroke width scales with the box (the 24 grid).</summary>
        public static void Draw(Graphics g, string name, RectangleF box, Color color)
        {
            List<IconPart> parts;
            if (!Set.Icons.TryGetValue(name, out parts)) throw new ArgumentException("no icon " + name);
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(box.X, box.Y); float k = box.Width / (float)Set.Grid; g.ScaleTransform(k, k);
            using (var brush = new SolidBrush(color))
                foreach (var p in parts)
                {
                    if (p.Kind == IconKind.Dot) { g.FillEllipse(brush, (float)(p.X - p.R), (float)(p.Y - p.R), (float)(2 * p.R), (float)(2 * p.R)); continue; }
                    if (p.Kind == IconKind.Fill) { using (var gp = Build(p.Path)) g.FillPath(brush, gp); continue; }
                    using (var pen = new Pen(color, (float)p.W) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    {
                        if (p.Kind == IconKind.Ring) g.DrawEllipse(pen, (float)(p.X - p.R), (float)(p.Y - p.R), (float)(2 * p.R), (float)(2 * p.R));
                        else using (var gp = Build(p.Path)) g.DrawPath(pen, gp);
                    }
                }
            g.Restore(state);
        }

        /// <summary>The icon as a bitmap, kept for the next call (a few small pictures in all).</summary>
        public static Bitmap Bitmap(string name, int px, Color color)
        {
            string key = name + "|" + px + "|" + color.ToArgb();
            Bitmap b;
            if (cache.TryGetValue(key, out b)) return b;
            b = new Bitmap(px, px, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b)) Draw(g, name, new RectangleF(0, 0, px, px), color);
            cache[key] = b;
            return b;
        }

        /// <summary>The tray icon: Telic's Point icon in the blue that reads on a light or a dark taskbar.</summary>
        public static Icon TrayIcon()
        {
            try { return Icon.FromHandle(Bitmap("pick", 32, Color.FromArgb(86, 180, 233)).GetHicon()); }
            catch (Exception) { return SystemIcons.Application; }
        }
    }

    /// <summary>An icon and a word side by side (a state badge, a head, a status line). The icon is the first signal, the word the second.</summary>
    class IconText : Control
    {
        public string Ico = ""; public Color Tint = Color.Empty; public int IconPx = 14; public bool Center;
        public IconText()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent; TabStop = false;
        }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            bool icon = Ico.Length > 0; int gap = icon ? Math.Max(4, IconPx / 3) : 0, iw = icon ? IconPx : 0;
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            int tw = Text.Length == 0 ? 0 : TextRenderer.MeasureText(g, Text, Font, new Size(int.MaxValue, Height), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
            int room = Math.Max(0, Width - iw - gap), shown = Math.Min(tw, room), total = iw + (shown > 0 ? gap : 0) + shown;
            int x = Center ? (Width - total) / 2 : 0;
            if (icon) IconArt.Draw(g, Ico, new RectangleF(x, (Height - IconPx) / 2f, IconPx, IconPx), Tint.IsEmpty ? ForeColor : Tint);
            if (shown > 0) TextRenderer.DrawText(g, Text, Font, new Rectangle(x + iw + gap, 0, shown, Height), ForeColor, flags);
        }
    }

    /// <summary>An on/off switch: a pill with a knob, and the word On or Off beside it (shape first, word second, color third).</summary>
    class TelicToggle : Control
    {
        bool on;
        public event EventHandler CheckedChanged;
        public TelicToggle()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; TabStop = true;
        }
        public bool Checked
        {
            get { return on; }
            set { if (on == value) return; on = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); }
        }
        protected override void OnClick(EventArgs e) { base.OnClick(e); Checked = !Checked; }
        protected override bool IsInputKey(Keys k) { return k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) { Checked = !Checked; e.Handled = true; } base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            int h = Math.Min(Height - 4, Math.Max(16, Height * 3 / 4)), w = h * 9 / 5, y = (Height - h) / 2;
            using (var gp = new GraphicsPath())
            {
                gp.AddArc(0, y, h, h, 90, 180); gp.AddArc(w - h, y, h, h, 270, 180); gp.CloseFigure();
                using (var b = new SolidBrush(on ? Theme.Accent : Theme.FieldEdge)) g.FillPath(b, gp);
            }
            int k = h - 6;
            using (var b = new SolidBrush(on ? Theme.AccentInk : Theme.Surface)) g.FillEllipse(b, on ? w - h + 3 : 3, y + 3, k, k);
            if (Focused) using (var p = new Pen(Theme.Mute) { DashStyle = DashStyle.Dot }) g.DrawRectangle(p, 0, y - 2, w - 1, h + 3);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            TextRenderer.DrawText(g, on ? "On" : "Off", Font, new Rectangle(w + 8, 0, Math.Max(0, Width - w - 8), Height), on ? Theme.Accent : Theme.Mute, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    /// <summary>A drop-down list in the Theme colors. It is a real ComboBox: only the drawing is its own. The picked item has a check mark, the item under the pointer or the arrow keys has a frame.</summary>
    class TelicCombo : ComboBox
    {
        readonly double scale; int picked = -1;
        public TelicCombo(double scale)
        {
            this.scale = scale; DropDownStyle = ComboBoxStyle.DropDownList; DrawMode = DrawMode.OwnerDrawFixed; Font = Ui.F(14 * scale, false); ItemHeight = Ui.S(24, scale);
            BackColor = Theme.Surface; ForeColor = Theme.Ink;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        void Words(Graphics g, string s, Rectangle r) { TextRenderer.DrawText(g, s, Font, r, Theme.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Parent == null ? Theme.Surface : Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            float q = Ui.S(6, scale), w = Focused ? Ui.S(2, scale) : 1; int a = Ui.S(4, scale), x = Width - Ui.S(14, scale), y = Height / 2;
            using (var p = RequestsForm.Rounded(new RectangleF(w / 2, w / 2, Width - w, Height - w), q, q, q, q)) using (var b = new SolidBrush(Theme.Surface)) using (var edge = new Pen(Focused ? Theme.Ink : Theme.Edge, w)) { g.FillPath(b, p); g.DrawPath(edge, p); }
            using (var pen = new Pen(Theme.Ink, (float)(1.6 * scale)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawLines(pen, new[] { new Point(x - a, y - a / 2), new Point(x, y + a / 2), new Point(x + a, y - a / 2) });
            Words(g, Text, new Rectangle(Ui.S(9, scale), 0, x - a - Ui.S(13, scale), Height));
        }

        protected override void OnDrawItem(DrawItemEventArgs e) { if (e.Index >= 0) DrawOne(e.Graphics, e.Bounds, e.Index, (e.State & DrawItemState.Selected) != 0); }
        public void DrawOne(Graphics g, Rectangle r, int i, bool hot)
        {
            using (var b = new SolidBrush(hot ? Theme.Ghost : Theme.Surface)) g.FillRectangle(b, r);
            if (hot) using (var p = new Pen(Theme.Accent)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            int k = Ui.S(13, scale); if (i == picked) IconArt.Draw(g, "done", new RectangleF(r.X + Ui.S(5, scale), r.Y + (r.Height - k) / 2f, k, k), Theme.Accent);
            Words(g, GetItemText(Items[i]), new Rectangle(r.X + Ui.S(23, scale), r.Y, r.Width - Ui.S(25, scale), r.Height));
        }

        protected override void OnSelectedIndexChanged(EventArgs e) { picked = SelectedIndex; if (DroppedDown) Native.RedrawList(Handle); Invalidate(); base.OnSelectedIndexChanged(e); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    /// <summary>The menu colors of the tray menu: the Theme surface, the hairline, a soft hover.</summary>
    class TelicMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
        public override Color MenuBorder { get { return Theme.Edge; } }
        public override Color MenuItemBorder { get { return Theme.Ghost; } }
        public override Color MenuItemSelected { get { return Theme.Ghost; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Ghost; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Ghost; } }
        public override Color SeparatorDark { get { return Theme.Edge; } }
        public override Color SeparatorLight { get { return Theme.Edge; } }
    }
}
