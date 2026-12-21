using System;
using System.Collections.Generic;
using System.Globalization;

namespace Telic
{
    public enum PathOp { Move, Line, Quad, Close }

    /// <summary>One path command. Move and Line use X1,Y1. Quad uses X1,Y1 as the control point and X2,Y2 as the end.</summary>
    public struct PathCmd
    {
        public PathOp Op; public double X1, Y1, X2, Y2;
        public PathCmd(PathOp op, double x1, double y1, double x2, double y2) { Op = op; X1 = x1; Y1 = y1; X2 = x2; Y2 = y2; }
    }

    /// <summary>
    /// The small part of SVG path data that the Telic icons use: absolute M, L, Q and Z (the Mac build reads the same data).
    /// shortcut: no relative (lower-case) commands, arcs or curves other than Q; add them when an icon needs one.
    /// </summary>
    public static class SvgPath
    {
        /// <summary>Read "M3 4 L5 6Q1 2 3 4 Z". A command letter may repeat its numbers (M x y x y is a move, then a line), as in SVG. Bad text throws FormatException.</summary>
        public static List<PathCmd> Parse(string d)
        {
            var o = new List<PathCmd>(); var nums = new List<double>();
            char cmd = ' '; bool first = true;
            var num = new System.Text.StringBuilder();
            Action endNum = () =>
            {
                if (num.Length == 0) return;
                double v;
                if (!double.TryParse(num.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) throw new FormatException("bad number " + num);
                nums.Add(v); num.Length = 0;
            };
            Action flush = () =>
            {
                if (cmd == ' ') { if (nums.Count > 0) throw new FormatException("numbers before a command"); return; }
                int per = cmd == 'Q' ? 4 : cmd == 'Z' ? 0 : 2;
                if (per == 0) { if (nums.Count > 0) throw new FormatException("Z takes no numbers"); o.Add(new PathCmd(PathOp.Close, 0, 0, 0, 0)); }
                else
                {
                    if (nums.Count == 0 || nums.Count % per != 0) throw new FormatException(cmd + " needs groups of " + per + " numbers, got " + nums.Count);
                    for (int i = 0; i < nums.Count; i += per)
                    {
                        if (cmd == 'Q') o.Add(new PathCmd(PathOp.Quad, nums[i], nums[i + 1], nums[i + 2], nums[i + 3]));
                        else o.Add(new PathCmd(cmd == 'M' && i == 0 ? PathOp.Move : PathOp.Line, nums[i], nums[i + 1], 0, 0));
                    }
                }
                nums.Clear();
            };
            foreach (char ch in d)
            {
                if (ch == 'M' || ch == 'L' || ch == 'Q' || ch == 'Z')
                {
                    endNum(); flush();
                    if (first && ch != 'M') throw new FormatException("a path starts with M");
                    cmd = ch; first = false;
                }
                else if (ch == '-') { endNum(); num.Append(ch); }
                else if ((ch >= '0' && ch <= '9') || ch == '.') num.Append(ch);
                else if (ch == ' ' || ch == ',') endNum();
                else throw new FormatException("unknown character '" + ch + "'");
            }
            endNum(); flush();
            return o;
        }
    }

    public enum IconKind { Stroke, Fill, Dot, Ring }

    /// <summary>One part of an icon, on the 24 grid. Stroke and Fill use Path; Dot and Ring use X, Y, R; Stroke, Ring use W.</summary>
    public class IconPart
    {
        public IconKind Kind; public List<PathCmd> Path; public double W, X, Y, R;
    }

    /// <summary>templates/desktop/icons.json: the one icon set of the Mac and Windows overlays. Each part is written like ".stroke(\"M1 1 L2 2\", 2.05)".</summary>
    public class IconSet
    {
        public double Grid = 24;
        public readonly Dictionary<string, List<IconPart>> Icons = new Dictionary<string, List<IconPart>>();

        public static IconSet Parse(string json)
        {
            var root = Json.Obj(Json.Parse(json ?? ""));
            if (root == null || !root.ContainsKey("icons")) throw new FormatException("icons.json is not an icon file");
            var set = new IconSet();
            if (root.ContainsKey("grid")) set.Grid = Convert.ToDouble(root["grid"], CultureInfo.InvariantCulture);
            foreach (var kv in Json.Obj(root["icons"]))
            {
                var parts = new List<IconPart>();
                foreach (var p in Json.Arr(kv.Value)) parts.Add(ParsePart(p as string));
                if (parts.Count == 0) throw new FormatException("icon " + kv.Key + " has no part");
                set.Icons[kv.Key] = parts;
            }
            return set;
        }

        /// <summary>One part: .stroke("d", w)  .fill("d")  .dot(x, y, r)  .ring(x, y, r, w).</summary>
        public static IconPart ParsePart(string s)
        {
            if (s == null) throw new FormatException("a part is not text");
            int open = s.IndexOf('('), close = s.LastIndexOf(')');
            if (s.Length < 5 || s[0] != '.' || open < 2 || close < open) throw new FormatException("bad part " + s);
            string name = s.Substring(1, open - 1), args = s.Substring(open + 1, close - open - 1).Trim(), d = null;
            if (args.StartsWith("\""))
            {
                int q = args.IndexOf('"', 1);
                if (q < 0) throw new FormatException("bad part " + s);
                d = args.Substring(1, q - 1); args = args.Substring(q + 1).Trim();
                if (args.StartsWith(",")) args = args.Substring(1);
            }
            var n = new List<double>();
            foreach (var t in args.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) n.Add(double.Parse(t.Trim(), CultureInfo.InvariantCulture));
            var part = new IconPart();
            if (name == "stroke" && d != null && n.Count == 1) { part.Kind = IconKind.Stroke; part.W = n[0]; }
            else if (name == "fill" && d != null && n.Count == 0) part.Kind = IconKind.Fill;
            else if (name == "dot" && d == null && n.Count == 3) { part.Kind = IconKind.Dot; part.X = n[0]; part.Y = n[1]; part.R = n[2]; }
            else if (name == "ring" && d == null && n.Count == 4) { part.Kind = IconKind.Ring; part.X = n[0]; part.Y = n[1]; part.R = n[2]; part.W = n[3]; }
            else throw new FormatException("bad part " + s);
            if (d != null) part.Path = SvgPath.Parse(d);
            return part;
        }
    }

    /// <summary>The Appearance setting: "" (System), "light" or "dark". Saved in settings.json as appearance; System leaves no key.</summary>
    public static class AppearanceRule
    {
        public static string Normalize(string s) { return s == "light" || s == "dark" ? s : ""; }
        /// <summary>Dark or not. System follows the Windows app mode (AppsUseLightTheme: 0 is dark, 1 is light, a missing value is light).</summary>
        public static bool IsDark(string setting, object appsUseLightTheme)
        {
            string a = Normalize(setting);
            if (a == "dark") return true;
            if (a == "light") return false;
            return appsUseLightTheme is int && (int)appsUseLightTheme == 0;
        }
    }
}
