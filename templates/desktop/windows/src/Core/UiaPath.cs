using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Telic
{
    /// <summary>One step of the path from a window down to a part. Role is the UIA control type without its prefix ("Button").</summary>
    public class Step
    {
        public string Role;
        public int Index;     // position among the siblings that have the same role
        public string Title;
        public Step(string role, int index, string title) { Role = role; Index = index; Title = title; }
        public Step(string role, int index) : this(role, index, null) { }
        public override bool Equals(object o)
        {
            var s = o as Step;
            return s != null && s.Role == Role && s.Index == Index && s.Title == Title;
        }
        public override int GetHashCode() { return Role.GetHashCode() ^ Index; }
    }

    public static class UiaPath
    {
        /// <summary>Window[0]"Untitled"/Group[2]/Button[1]"Save". A double quote or slash in a title becomes a plain one.</summary>
        public static string Format(IList<Step> steps)
        {
            var parts = new List<string>();
            foreach (var s in steps)
            {
                string t = s.Role + "[" + s.Index + "]";
                if (!string.IsNullOrEmpty(s.Title)) t += "\"" + Clean(s.Title) + "\"";
                parts.Add(t);
            }
            return string.Join("/", parts.ToArray());
        }

        public static string Clean(string title)
        {
            return Limits.Trim(title.Replace("\"", "'").Replace("/", "\u2215"), 40);
        }

        public static List<Step> Parse(string s)
        {
            var outp = new List<Step>();
            foreach (var t in s.Split('/'))
            {
                int open = t.IndexOf('['), close = t.IndexOf(']');
                if (open < 0 || close < 0 || open > close) return null;
                int idx;
                if (!int.TryParse(t.Substring(open + 1, close - open - 1), out idx)) return null;
                string role = t.Substring(0, open);
                if (role.Length == 0) return null;
                string title = null;
                string rest = t.Substring(close + 1);
                if (rest.Length > 0)
                {
                    if (rest.Length < 2 || !rest.StartsWith("\"") || !rest.EndsWith("\"")) return null;
                    title = rest.Substring(1, rest.Length - 2);
                }
                outp.Add(new Step(role, idx, title));
            }
            return outp.Count == 0 ? null : outp;
        }

        /// <summary>The roles and indexes only (no titles): what stays the same when a label changes.</summary>
        public static string Chain(IList<Step> steps)
        {
            var parts = new List<string>();
            foreach (var s in steps) parts.Add(s.Role + "[" + s.Index + "]");
            return string.Join("/", parts.ToArray());
        }

        /// <summary>ax:&lt;exe&gt;:&lt;12 hex&gt;. Stable for the same part on the next visit. 200 characters at most.</summary>
        public static string PartId(string exe, IList<Step> steps)
        {
            byte[] h;
            using (var sha = SHA1.Create()) h = sha.ComputeHash(Encoding.UTF8.GetBytes(exe + "|" + Chain(steps)));
            var sb = new StringBuilder();
            foreach (var b in h) sb.Append(b.ToString("x2"));
            string e = exe.Length > 120 ? exe.Substring(0, 120) : exe;
            return "ax:" + e + ":" + sb.ToString().Substring(0, 12);
        }

        public static string Selector(string exe, IList<Step> steps) { return "uia:" + exe + "|" + Format(steps); }

        /// <summary>Split uia:&lt;exe&gt;|&lt;path&gt; again. Returns false when the text is not in that form.</summary>
        public static bool ParseSelector(string s, out string exe, out List<Step> steps)
        {
            exe = null; steps = null;
            if (s == null || !s.StartsWith("uia:")) return false;
            int bar = s.IndexOf('|');
            if (bar < 0) return false;
            steps = Parse(s.Substring(bar + 1));
            if (steps == null) return false;
            exe = s.Substring(4, bar - 4);
            return true;
        }

        /// <summary>
        /// Find the child a step names, among a parent's children (their roles and titles, in order).
        /// 1. The index-th child with the role, if its title is the same (or the step has no title).
        /// 2. Else the first child with the role and the same title.
        /// 3. Else the index-th child with the role: the label changed, the place did not.
        /// Returns the position among all children, or -1.
        /// </summary>
        public static int Pick(IList<string[]> children, Step step)
        {
            var ofRole = new List<int>();
            for (int i = 0; i < children.Count; i++) if (children[i][0] == step.Role) ofRole.Add(i);
            string want = step.Title == null ? null : Clean(step.Title);
            Func<string, bool> titleOk = t => want == null || (t != null && Clean(t) == want);
            if (step.Index < ofRole.Count && titleOk(children[ofRole[step.Index]][1])) return ofRole[step.Index];
            if (want != null)
                foreach (int i in ofRole) if (titleOk(children[i][1])) return i;
            return step.Index < ofRole.Count ? ofRole[step.Index] : -1;
        }
    }
}
