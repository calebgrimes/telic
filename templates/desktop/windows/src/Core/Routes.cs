using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Telic
{
    /// <summary>A route: every key it names must match. A key it leaves out matches anything.</summary>
    public class Route
    {
        public string Surface, BundleId, App, Title;   // BundleId is the exe name on Windows
        public int? Port;
        public Route(string surface) { Surface = surface; }
    }

    public class Routes
    {
        public List<Route> List = new List<Route>();
        public string Default;
        public const string Fallback = "desktop";

        /// <summary>The surface id for a part: the first route that matches, else the default route, else "desktop".</summary>
        public string Surface(string exe, string app, string title, string url)
        {
            int? port = PortIn(url, title);
            foreach (var r in List)
            {
                if (r.BundleId != null && !string.Equals(r.BundleId, exe, StringComparison.OrdinalIgnoreCase)) continue;
                if (r.App != null && r.App != app) continue;
                if (r.Title != null)
                {
                    bool hit;
                    try { hit = Regex.IsMatch(title ?? "", r.Title); } catch (ArgumentException) { hit = false; }
                    if (!hit) continue;
                }
                if (r.Port != null && r.Port != port) continue;
                return r.Surface;
            }
            return Default ?? Fallback;
        }

        static readonly Regex PortRe = new Regex(@"(?:localhost|127\.0\.0\.1|\[::1\]):(\d{1,5})");

        /// <summary>The first localhost:PORT (or 127.0.0.1, or [::1]) in the texts.</summary>
        public static int? PortIn(params string[] texts)
        {
            foreach (var t in texts)
            {
                if (t == null) continue;
                var m = PortRe.Match(t);
                if (m.Success)
                {
                    int p = int.Parse(m.Groups[1].Value);
                    if (p > 0 && p < 65536) return p;
                }
            }
            return null;
        }

        /// <summary>A missing or damaged file gives no routes and the fallback surface.</summary>
        public static Routes FromJson(string text)
        {
            var r = new Routes();
            var d = Json.Obj(Json.Parse(text ?? ""));
            if (d == null) return r;
            var arr = d.ContainsKey("routes") ? Json.Arr(d["routes"]) : null;
            if (arr != null)
                foreach (var o in arr)
                {
                    string s = Json.Str(o, "surface");
                    if (string.IsNullOrEmpty(s)) continue;
                    var route = new Route(s) { BundleId = Json.Str(o, "bundle_id"), App = Json.Str(o, "app"), Title = Json.Str(o, "title") };
                    object p;
                    if (Json.Obj(o).TryGetValue("port", out p) && (p is int || p is long || p is double || p is decimal)) route.Port = Convert.ToInt32(p);
                    r.List.Add(route);
                }
            r.Default = Json.Str(d, "default");
            return r;
        }
    }
}
