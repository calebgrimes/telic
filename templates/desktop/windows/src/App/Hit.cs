using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Automation;

namespace Telic
{
    /// <summary>A part that was picked: the part as written in the note, where it is on the screen, and its picture.</summary>
    class Picked
    {
        public Dictionary<string, object> Part;
        public Rect Px;
        public System.Drawing.Bitmap Picture;
        public string Name { get { return (string)Part["name"]; } }
    }

    /// <summary>UI Automation: find the element under a point, walk its path, and find a part again from its selector.</summary>
    static class Hit
    {
        const int SiblingCap = 500;

        static string RoleOf(AutomationElement e)
        {
            string n = e.Current.ControlType.ProgrammaticName;
            return n.StartsWith("ControlType.") ? n.Substring(12) : n;
        }

        public static string ExeOf(int pid)
        {
            string p = Native.ExePath((uint)pid);
            return p == null ? "" : Path.GetFileName(p).ToLowerInvariant();
        }

        public static string AppNameOf(int pid)
        {
            string p = Native.ExePath((uint)pid);
            if (p == null) return "";
            try
            {
                string d = FileVersionInfo.GetVersionInfo(p).FileDescription;
                if (!string.IsNullOrEmpty(d)) return d.Trim();
            }
            catch (Exception) { }
            return Path.GetFileNameWithoutExtension(p);
        }

        static bool Same(AutomationElement a, AutomationElement b)
        {
            try { return Automation.Compare(a, b); } catch (Exception) { return false; }
        }

        /// <summary>The element under a screen pixel. Its own windows are skipped by the caller (see Controller.PartAt).</summary>
        public static AutomationElement ElementAt(int x, int y)
        {
            try { return AutomationElement.FromPoint(new System.Windows.Point(x, y)); }
            catch (Exception) { return null; }
        }

        /// <summary>True when UI Automation answers: the desktop root element can be read. Windows asks for no permission for this.</summary>
        public static bool UiaReady()
        {
            try { return AutomationElement.RootElement.Current.ControlType != null; }
            catch (Exception) { return false; }
        }

        public static bool IsOwn(AutomationElement e)
        {
            try { return e.Current.ProcessId == Process.GetCurrentProcess().Id; } catch (Exception) { return true; }
        }

        /// <summary>The chain from the top-level window down to the element.</summary>
        static List<AutomationElement> Chain(AutomationElement e)
        {
            var l = new List<AutomationElement>();
            var walker = TreeWalker.ControlViewWalker;
            var root = AutomationElement.RootElement;
            int guard = 0;
            for (var c = e; c != null && !Same(c, root) && guard < 60; guard++)
            {
                l.Insert(0, c);
                try { c = walker.GetParent(c); } catch (Exception) { break; }
            }
            return l;
        }

        static int IndexAmong(AutomationElement parent, AutomationElement e, bool samePid)
        {
            string role = RoleOf(e);
            int pid = e.Current.ProcessId, n = 0, seen = 0;
            var walker = TreeWalker.ControlViewWalker;
            try
            {
                for (var c = walker.GetFirstChild(parent); c != null && seen < SiblingCap; c = walker.GetNextSibling(c), seen++)
                {
                    if (Same(c, e)) return n;
                    if (RoleOf(c) == role && (!samePid || c.Current.ProcessId == pid)) n++;
                }
            }
            catch (Exception) { }
            return 0;
        }

        /// <summary>The facts for a part from the element: its path, its names, its box. Null when the element has no usable box.</summary>
        public static Facts FactsOf(AutomationElement e, Settings st)
        {
            var chain = Chain(e);
            if (chain.Count == 0) return null;
            var top = chain[0];
            int pid = e.Current.ProcessId;
            var f = new Facts();
            f.Exe = ExeOf(pid);
            f.App = AppNameOf(pid);
            f.Window = Limits.Trim(top.Current.Name ?? "", 120);
            var steps = new List<Step>();
            var parent = AutomationElement.RootElement;
            foreach (var c in chain)
            {
                string title = c.Current.Name;
                steps.Add(new Step(RoleOf(c), IndexAmong(parent, c, ReferenceEquals(c, top)), string.IsNullOrEmpty(title) ? null : title));
                parent = c;
            }
            f.Steps = steps;
            f.Role = RoleOf(e);
            f.Name = e.Current.Name ?? "";
            f.Secure = e.Current.IsPassword;
            f.Description = e.Current.HelpText;
            if (!f.Secure)
            {
                string text = f.Name;
                try
                {
                    object pat;
                    if (e.TryGetCurrentPattern(ValuePattern.Pattern, out pat) && string.IsNullOrEmpty(text)) text = ((ValuePattern)pat).Current.Value;
                }
                catch (Exception) { }
                f.Text = text;
            }
            var r = e.Current.BoundingRectangle;
            if (r.IsEmpty || double.IsInfinity(r.Width) || r.Width <= 0 || r.Height <= 0) r = top.Current.BoundingRectangle;
            if (r.IsEmpty || double.IsInfinity(r.Width)) return null;
            f.Px = new Rect(r.X, r.Y, r.Width, r.Height);
            return f;
        }

        /// <summary>A window of an app that runs as administrator: UI Automation cannot read it. The part is the plain window region.</summary>
        public static Facts AdminFacts(int x, int y, out string appName)
        {
            appName = null;
            IntPtr h = Native.WindowFromPoint(new Native.POINT(x, y));
            if (h == IntPtr.Zero) return null;
            IntPtr root = Native.GetAncestor(h, 2);   // GA_ROOT
            if (root == IntPtr.Zero) root = h;
            uint pid; Native.GetWindowThreadProcessId(root, out pid);
            if (pid == (uint)Process.GetCurrentProcess().Id || !Native.IsElevated(pid) || Native.IsElevated((uint)Process.GetCurrentProcess().Id)) return null;
            Native.RECT r; Native.GetWindowRect(root, out r);
            var sb = new System.Text.StringBuilder(256); Native.GetWindowText(root, sb, 256);
            var f = new Facts();
            f.Exe = ExeOf((int)pid); f.App = AppNameOf((int)pid);
            f.Window = Limits.Trim(sb.ToString(), 120);
            f.Role = "Window"; f.Name = f.Window;
            f.Steps = new List<Step> { new Step("Window", 0, f.Window.Length == 0 ? null : f.Window) };
            f.Px = new Rect(r.left, r.top, r.right - r.left, r.bottom - r.top);
            appName = f.App.Length > 0 ? f.App : f.Exe;
            return f;
        }

        static List<string[]> Kids(List<AutomationElement> els)
        {
            var l = new List<string[]>();
            foreach (var c in els) l.Add(new[] { RoleOf(c), c.Current.Name });
            return l;
        }

        static List<AutomationElement> ChildrenOf(AutomationElement parent, string exe)
        {
            var l = new List<AutomationElement>();
            var walker = TreeWalker.ControlViewWalker;
            int seen = 0;
            try
            {
                for (var c = walker.GetFirstChild(parent); c != null && seen < SiblingCap; c = walker.GetNextSibling(c), seen++)
                    if (exe == null || ExeOf(c.Current.ProcessId) == exe) l.Add(c);
            }
            catch (Exception) { }
            return l;
        }

        /// <summary>Find a part again: walk down from the windows of the app, each step by index and title, then title, then index.</summary>
        public static Rect? Resolve(string selector)
        {
            string exe; List<Step> steps;
            if (!UiaPath.ParseSelector(selector, out exe, out steps)) return null;
            try
            {
                var cur = AutomationElement.RootElement;
                bool first = true;
                foreach (var s in steps)
                {
                    var kids = ChildrenOf(cur, first ? exe : null);
                    int i = UiaPath.Pick(Kids(kids), s);
                    if (i < 0) return null;
                    cur = kids[i]; first = false;
                }
                var r = cur.Current.BoundingRectangle;
                if (r.IsEmpty || double.IsInfinity(r.Width)) return null;
                return new Rect(r.X, r.Y, r.Width, r.Height);
            }
            catch (Exception) { return null; }
        }
    }
}
