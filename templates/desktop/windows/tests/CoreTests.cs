using System;
using System.Collections.Generic;
using System.IO;

namespace Telic
{
    /// <summary>
    /// The ported cases of the Mac tests (GeometryTests, PathRouteKeyTests, StoreTests) for the Windows core.
    /// Usage: TelicTests.exe [repo root]. Exit code 0 when every case passes, 1 when one fails.
    /// </summary>
    public static class CoreTests
    {
        static int pass, fail;
        static string repoRoot = "";

        static void Check(string label, bool ok)
        {
            if (ok) pass++; else fail++;
            Console.WriteLine((ok ? "\u2714 PASS " : "\u2716 FAIL ") + label);
        }

        static void Same<T>(string label, T got, T want)
        {
            bool ok = object.Equals(got, want);
            Check(label + (ok ? "" : " (got " + got + ", want " + want + ")"), ok);
        }

        static bool SameList<T>(IList<T> a, IList<T> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (!object.Equals(a[i], b[i])) return false;
            return true;
        }

        public static int Main(string[] args)
        {
            try { Console.OutputEncoding = new System.Text.UTF8Encoding(false); } catch (Exception) { }
            if (args.Length > 0) repoRoot = args[0];
            Paths(); Parts(); Routing(); Keys(); Waiting(); Geometry(); StoreCases(); Overlay(); Look();
            Console.WriteLine((fail == 0 ? "\u2714 " : "\u2716 ") + pass + " passed, " + fail + " failed");
            return fail == 0 ? 0 : 1;
        }

        // ---- selector and id ----
        static void Paths()
        {
            var steps = new List<Step> { new Step("Window", 0, "Untitled"), new Step("Group", 2), new Step("Button", 1, "Save") };
            string text = UiaPath.Format(steps);
            Same("path format", text, "Window[0]\"Untitled\"/Group[2]/Button[1]\"Save\"");
            Check("path parse round trip", SameList(UiaPath.Parse(text), steps));
            var odd = UiaPath.Parse(UiaPath.Format(new List<Step> { new Step("Window", 0, "a \"b\" / c") }));
            Check("a title with a quote or slash still parses", odd != null && odd.Count == 1 && odd[0].Role == "Window");
            Check("path parse refuses junk", UiaPath.Parse("") == null && UiaPath.Parse("Button") == null && UiaPath.Parse("Button[x]") == null && UiaPath.Parse("[0]") == null);
            var s2 = new List<Step> { new Step("Window", 0, "Doc"), new Step("Button", 0, "Bold") };
            string exe; List<Step> back;
            bool ok = UiaPath.ParseSelector(UiaPath.Selector("notepad.exe", s2), out exe, out back);
            Check("selector round trip", ok && exe == "notepad.exe" && SameList(back, s2));
            Same("selector prefix", UiaPath.Selector("notepad.exe", s2), "uia:notepad.exe|Window[0]\"Doc\"/Button[0]\"Bold\"");
            Check("a css selector is not a uia selector", !UiaPath.ParseSelector("css:body", out exe, out back));
            var a = new List<Step> { new Step("Window", 0, "Doc one"), new Step("Button", 1, "Save") };
            var b = new List<Step> { new Step("Window", 0, "Doc two"), new Step("Button", 1, "Saving\u2026") };
            var c = new List<Step> { new Step("Window", 0, "Doc one"), new Step("Button", 2, "Save") };
            Check("id stays when a label changes", UiaPath.PartId("x.exe", a) == UiaPath.PartId("x.exe", b));
            Check("id changes when the chain changes", UiaPath.PartId("x.exe", a) != UiaPath.PartId("x.exe", c));
            Check("id changes when the exe changes", UiaPath.PartId("x.exe", a) != UiaPath.PartId("y.exe", a));
            Check("id is at most 200 characters", UiaPath.PartId(new string('a', 400), a).Length <= 200);
            Check("id has the form ax:<exe>:<12 hex>", System.Text.RegularExpressions.Regex.IsMatch(UiaPath.PartId("x.exe", a), "^ax:x\\.exe:[0-9a-f]{12}$"));
            // The hash is SHA-1 of "exe|Window[0]/Button[1]": a fixed value proves the recipe, not only the shape.
            Same("id is the SHA-1 of exe and chain", UiaPath.PartId("x.exe", a), "ax:x.exe:" + Sha1Hex("x.exe|Window[0]/Button[1]").Substring(0, 12));
            var kids = new List<string[]> { new[] { "Button", "Open" }, new[] { "Group", null }, new[] { "Button", "Save" }, new[] { "Button", "Print" } };
            Same("pick: same place, same title", UiaPath.Pick(kids, new Step("Button", 1, "Save")), 2);
            Same("pick: the order changed, the title finds it", UiaPath.Pick(kids, new Step("Button", 0, "Print")), 3);
            Same("pick: the label changed, the place finds it", UiaPath.Pick(kids, new Step("Button", 1, "Saved")), 2);
            Same("pick: no such role", UiaPath.Pick(kids, new Step("Image", 0)), -1);
            Same("pick: no such place", UiaPath.Pick(kids, new Step("Button", 7)), -1);
        }

        static string Sha1Hex(string s)
        {
            using (var sha = System.Security.Cryptography.SHA1.Create())
            {
                var sb = new System.Text.StringBuilder();
                foreach (var x in sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(s))) sb.Append(x.ToString("x2"));
                return sb.ToString();
            }
        }

        // ---- the part a note carries ----
        static void Parts()
        {
            var displays = new List<Display> { new Display(0, new Rect(0, 0, 2560, 1440), 1.5), new Display(1, new Rect(2560, -360, 1920, 1080), 1.0) };
            var f = new Facts();
            f.Exe = "notepad.exe"; f.App = "Notepad"; f.Window = "Untitled - Notepad"; f.Role = "Button"; f.Name = "Save"; f.Text = "Save";
            f.Steps = new List<Step> { new Step("Window", 0, "Untitled - Notepad"), new Step("Group", 2), new Step("Button", 1, "Save") };
            f.Px = new Rect(2600, -300, 120, 48);
            var r = new Routes(); r.List.Add(new Route("notes") { BundleId = "notepad.exe" });
            var p = PartBuilder.Make(f, displays, r);
            var box = Json.Obj(p["box"]); var vp = Json.Obj(box["viewport"]);
            Check("part: on display 1, local box x 40 y 60, viewport 1920 x 1080",
                Convert.ToDouble(box["x"]) == 40 && Convert.ToDouble(box["y"]) == 60 && Convert.ToDouble(vp["w"]) == 1920 && Convert.ToDouble(vp["h"]) == 1080);
            Check("part: selector starts with uia: and holds the path", ((string)p["selector"]) == "uia:notepad.exe|Window[0]\"Untitled - Notepad\"/Group[2]/Button[1]\"Save\"");
            Check("part: id has the form ax:<exe>:<12 hex>", System.Text.RegularExpressions.Regex.IsMatch((string)p["id"], "^ax:notepad\\.exe:[0-9a-f]{12}$"));
            Same("part: the route gives the surface", (string)p["surface"], "notes");
            Same("part: a plain name", (string)p["name"], "Save button");
            Same("part: kind", (string)p["kind"], "button");
            Same("part: location", (string)p["location"], "Notepad: Untitled - Notepad");
            var st = Json.Obj(p["state"]);
            Check("part: state has the exe, the window, the role and the display", (string)st["bundle_id"] == "notepad.exe" && (string)st["role"] == "Button" && Json.Obj(st["display"]).ContainsKey("origin"));
            Check("part: no picture key before a picture is taken", !st.ContainsKey("picture"));
            Same("part: text excerpt", (string)p["text"], "Save");
            var st2 = new Settings(); st2.TextExcerpt = false;
            Check("part: text_excerpt false gives no text", !PartBuilder.Make(f, displays, r, st2).ContainsKey("text"));
            f.Secure = true; f.Name = "Secret"; f.Description = "hint";
            var sp = PartBuilder.Make(f, displays, r);
            Check("part: a password field gives no text, no name words, no description", !sp.ContainsKey("text") && (string)sp["name"] == "Password field" && !Json.Obj(sp["state"]).ContainsKey("description"));
            if (repoRoot.Length > 0)
            {
                var sc = Json.Obj(Json.Parse(File.ReadAllText(Path.Combine(repoRoot, "protocol", "part.schema.json"))));
                var props = Json.Obj(sc["properties"]);
                bool ok = true; foreach (var k in p.Keys) if (!props.ContainsKey(k)) ok = false;
                var kinds = Json.Arr(Json.Obj(props["kind"])["enum"]);
                Check("part: every key and the kind are known to part.schema.json", ok && kinds.Contains(p["kind"]));
                bool allKinds = true;
                foreach (var role in new[] { "Button", "CheckBox", "Hyperlink", "Edit", "Document", "Text", "Image", "List", "ListItem", "Window", "Group", "Pane", "Custom", "Menu", "Slider", "Calendar" })
                    if (!kinds.Contains(PartBuilder.KindOf(role))) allKinds = false;
                Check("part: every kind the builder gives is in the schema enum", allKinds);
            }
            var long1 = new Facts(); long1.Exe = new string('e', 300) + ".exe"; long1.Steps = f.Steps; long1.Px = f.Px; long1.Role = "Pane"; long1.Name = new string('n', 300); long1.Window = new string('w', 300);
            var lp = PartBuilder.Make(long1, displays, r);
            Check("part: long names are cut (id 200, name 80, location 120)", ((string)lp["id"]).Length <= 200 && ((string)lp["name"]).Length <= 80 && ((string)lp["location"]).Length <= 120);
        }

        // ---- routes ----
        static void Routing()
        {
            var r = new Routes { Default = "inbox" };
            r.List.Add(new Route("docs-site") { BundleId = "chrome.exe", Port = 3000 });
            r.List.Add(new Route("editor") { BundleId = "notepad.exe" });
            r.List.Add(new Route("spreadsheets") { Title = "\\.xlsx" });
            Same("route: bundle and port", r.Surface("chrome.exe", "Chrome", "x", "http://localhost:3000/a"), "docs-site");
            Same("route: other port gives the default", r.Surface("chrome.exe", "Chrome", "x", "http://localhost:3001/a"), "inbox");
            Same("route: bundle only", r.Surface("notepad.exe", "Notepad", "Untitled", null), "editor");
            Same("route: title regex", r.Surface("excel.exe", "Excel", "Budget.xlsx", null), "spreadsheets");
            Same("no routes gives desktop", new Routes().Surface("a", "A", "t", null), "desktop");
            Same("port from the title", Routes.PortIn(null, "Demo at localhost:5173 - Chrome"), (int?)5173);
            Same("port from 127.0.0.1", Routes.PortIn("http://127.0.0.1:8080/x"), (int?)8080);
            Same("no port in a public address", Routes.PortIn("https://example.org/"), (int?)null);
            Same("port out of range", Routes.PortIn("localhost:99999"), (int?)null);
            var j = Routes.FromJson("{\"routes\":[{\"surface\":\"my-app\",\"bundle_id\":\"myapp.exe\"},{\"surface\":\"my-site\",\"app\":\"Edge\",\"title\":\"^My site\"},{\"surface\":\"my-site\",\"port\":3000}],\"default\":\"desktop\"}");
            Same("routes.json: first match wins", j.Surface("myapp.exe", "X", "t", null), "my-app");
            Same("routes.json: app and title", j.Surface("msedge.exe", "Edge", "My site - home", null), "my-site");
            Same("routes.json: port route", j.Surface("firefox.exe", "Firefox", "x", "http://localhost:3000"), "my-site");
            Same("routes.json: no match gives the default", j.Surface("other.exe", "Other", "x", null), "desktop");
            Same("a damaged routes.json gives desktop", Routes.FromJson("{not json").Surface("a", "A", "t", null), "desktop");
            Same("a missing routes file text gives desktop", Routes.FromJson(null).Surface("a", "A", "t", null), "desktop");
        }

        // ---- point key ----
        static void Keys()
        {
            // The same samples as scripts/embed_feedback.py --selftest and the Mac test.
            string[] good = { "alt+p", " Option + p ", "cmd+shift+k", "Shift+Ctrl+9", "f5", "", "${user_config.point_key}" };
            string[] want = { "Alt+P", "Alt+P", "Shift+Meta+K", "Ctrl+Shift+9", "F5", "Alt+C", "Alt+C" };
            for (int i = 0; i < good.Length; i++)
            {
                var k = PointKey.Parse(good[i]);
                Same("point key '" + good[i] + "'", k == null ? null : k.Text, want[i]);
            }
            string[] bad = { "p", "Shift+P", "Alt+Space", "Alt+Alt+P", "Hyper+P", "Alt+", "F13", "Alt+P\"><script>" };
            bool allNull = true;
            foreach (var b in bad) if (PointKey.Parse(b) != null) { allNull = false; Console.WriteLine("  accepted: " + b); }
            Check("point key refuses the bad samples", allNull);
            var d = PointKey.Default();
            Check("default Alt+C: MOD_ALT and the C key", d.Text == "Alt+C" && d.Modifiers == 1 && d.VirtualKey == 0x43);
            var m = PointKey.Parse("Ctrl+Win+K");
            Check("Ctrl+Win+K: MOD_CONTROL|MOD_WIN and the K key", m.Modifiers == 2 + 8 && m.VirtualKey == 0x4B);
            Check("F5 is VK 0x74, Shift adds MOD_SHIFT", PointKey.Parse("F5").VirtualKey == 0x74 && PointKey.Parse("Alt+Shift+7").Modifiers == 1 + 4 && PointKey.Parse("Alt+Shift+7").VirtualKey == 0x37);
            // The shared key of the Telic pages (the Mac test sharedPointKeyComesFromThePagesFile).
            string dir = Path.Combine(Path.GetTempPath(), "telic-shared-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string f = Path.Combine(dir, "settings.json");
                Check("shared key: no file gives none", SharedSettings.PointKey(f) == null);
                File.WriteAllText(f, "{\"kit.pointKey\": \"\\\"Ctrl+Alt+K\\\"\", \"kit.labels\": \"true\"}");
                Same("shared key: the value a page writes", SharedSettings.PointKey(f), "Ctrl+Alt+K");
                Same("shared key wins over the own key", PointKey.Parse(SharedSettings.Choose(SharedSettings.PointKey(f), "Alt+O")).Text, "Ctrl+Alt+K");
                File.WriteAllText(f, "{\"kit.pointKey\": \"\\\"\\\"\"}");
                Check("shared key: an empty value gives none", SharedSettings.PointKey(f) == null);
                Same("shared key: none gives the own key", SharedSettings.Choose(null, "Alt+O"), "Alt+O");
                File.WriteAllText(f, "not json");
                Check("shared key: bad JSON gives none", SharedSettings.PointKey(f) == null);
                File.WriteAllText(f, "{\"kit.pointKey\": \"Ctrl+Alt+K\"}");
                Check("shared key: a value that is not JSON text gives none", SharedSettings.PointKey(f) == null);
                File.WriteAllText(f, "{\"kit.pointKey\": \"\\\"Alt+Space\\\"\"}");
                string badKey = SharedSettings.Choose(SharedSettings.PointKey(f), "Alt+O");
                Check("shared key: an invalid key is refused, the default Alt+C is used (as the Mac does)", PointKey.Parse(badKey) == null && PointKey.Default().Text == "Alt+C");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
            SettingsWindowCases();
            Same("settings: debounce is clamped",Settings.FromJson("{\"debounce_seconds\": 9000}").Wait, 600);
            Same("settings: default wait is 20", Settings.FromJson("").Wait, 20);
            var st = Settings.FromJson("{\"picture\": false, \"text_excerpt\": false, \"debounce_seconds\": 1, \"point_key\": \"Ctrl+F2\"}");
            Check("settings: picture and text_excerpt false", !st.Picture && !st.TextExcerpt && st.Wait == 1 && st.PointKey == "Ctrl+F2");
        }

        // ---- the Settings window: what it writes (a temp folder only, never the real settings files) ----
        static void SettingsWindowCases()
        {
            string dir = Path.Combine(Path.GetTempPath(), "telic-setwin-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string shared = Path.Combine(dir, "shared.json");
                File.WriteAllText(shared, "{\"kit.labels\": \"true\", \"kit.look\": \"\\\"dark\\\"\"}");
                SharedSettings.SetPointKey(shared, "Ctrl+Alt+K");
                var o = Json.Obj(Json.Parse(File.ReadAllText(shared)));
                Check("window: a new key goes to kit.pointKey as JSON text", Json.Str(o, "kit.pointKey") == "\"Ctrl+Alt+K\"");
                Check("window: the other shared keys stay as they were", Json.Str(o, "kit.labels") == "true" && Json.Str(o, "kit.look") == "\"dark\"");
                Same("window: the page rule reads the key back", SharedSettings.PointKey(shared), "Ctrl+Alt+K");
                SharedSettings.SetPointKey(shared, null);
                o = Json.Obj(Json.Parse(File.ReadAllText(shared)));
                Check("window: reset writes the empty JSON text", Json.Str(o, "kit.pointKey") == "\"\"" && Json.Str(o, "kit.labels") == "true");
                Check("window: reset reads back as no shared key", SharedSettings.PointKey(shared) == null);
                string bad = Path.Combine(dir, "bad.json");
                File.WriteAllText(bad, "{not json");
                bool threw = false;
                try { SharedSettings.SetPointKey(bad, "Alt+K"); } catch (Exception) { threw = true; }
                Check("window: a damaged shared file is refused and left as it was", threw && File.ReadAllText(bad) == "{not json");

                string own = Path.Combine(dir, "settings.json");
                File.WriteAllText(own, "{\"kit_dir\": \"C:\\\\kit\", \"point_key\": \"Ctrl+F2\", \"debounce_seconds\": 20}");
                var s = Settings.FromJson(File.ReadAllText(own));
                s.DebounceSeconds = Settings.ClampWait(45); s.Picture = false; s.TextExcerpt = false; s.PointKey = null;
                s.Save(own);
                var back = Settings.FromJson(File.ReadAllText(own));
                Check("window: wait, picture and text are saved", back.Wait == 45 && !back.Picture && !back.TextExcerpt);
                Check("window: kit_dir stays, the old point_key is cleared on reset", back.KitDir == "C:\\kit" && back.PointKey == null);
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
            Same("window: a wait under 5 is 5", Settings.ClampWait(1), 5);
            Same("window: a wait over 600 is 600", Settings.ClampWait(9000), 600);
            Same("window: 5 and 600 stay", Settings.ClampWait(5) + Settings.ClampWait(600), 605);
            Same("window: pressed Ctrl+Alt+K", PointKey.FromPress(true, true, false, "K").Text, "Ctrl+Alt+K");
            Check("window: a plain letter or Shift alone is refused", PointKey.FromPress(false, false, false, "P") == null && PointKey.FromPress(false, false, true, "P") == null);
            Same("window: F5 alone is allowed", PointKey.FromPress(false, false, false, "F5").Text, "F5");
        }

        // ---- the wait ----
        static void Waiting()
        {
            var w = new Wait(20);
            var t0 = new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);
            Same("wait: no notes is idle", w.Tick(t0, 0, false).ToString(), "Idle");
            Same("wait: first note counts 20", w.Tick(t0, 1, false).ToString(), "Counting(20)");
            Same("wait: 5 seconds later 15", w.Tick(t0.AddSeconds(5), 1, false).ToString(), "Counting(15)");
            w.Restart(t0.AddSeconds(6));
            Same("wait: a new note starts the full wait again", w.Tick(t0.AddSeconds(7), 2, false).ToString(), "Counting(19)");
            Same("wait: the comment box opens, nothing counts", w.Tick(t0.AddSeconds(8), 2, true).ToString(), "Paused");
            Same("wait: it closes, the full wait starts again", w.Tick(t0.AddSeconds(30), 2, false).ToString(), "Counting(20)");
            Same("wait: it fires at the end", w.Tick(t0.AddSeconds(50), 2, false).ToString(), "Fire");
            Same("wait: then idle with no notes", w.Tick(t0.AddSeconds(51), 0, false).ToString(), "Idle");
        }

        // ---- geometry: 1 primary at 150 percent, 1 to the right and higher at 100 percent, 1 to the left at 125 percent ----
        static void Geometry()
        {
            var ds = new List<Display>
            {
                new Display(0, new Rect(0, 0, 2560, 1440), 1.5),          // 1706.67 x 960 points
                new Display(1, new Rect(2560, -360, 1920, 1080), 1.0),    // right of the primary, its top is 360 px above
                new Display(2, new Rect(-1600, 200, 1600, 1000), 1.25),   // left of the primary, 1280 x 800 points
            };
            Same("middle of the box picks the display (on the right one)", Place.DisplayFor(new Rect(2500, 100, 400, 100), ds).Index, 1);
            Same("middle of the box picks the display (sticks out to the left)", Place.DisplayFor(new Rect(-100, 300, 300, 100), ds).Index, 0);
            Same("a box on the left display", Place.DisplayFor(new Rect(-1500, 300, 100, 100), ds).Index, 2);
            Same("a box far off every display gets the nearest", Place.DisplayFor(new Rect(9000, 500, 10, 10), ds).Index, 1);

            // 600 x 150 px at pixel (2400, 1300): its middle (2700, 1375) is on the right display? y 1375 is below 720: no.
            // The middle is nowhere, so the overlap decides: it sticks out of the primary (x to 2560, y to 1440).
            var box = Place.LocalBox(new Rect(2400, 1300, 600, 150), ds[0]);
            Check("2-display case: a box that sticks out of the primary is cut to the primary", box.X >= 0 && box.Y >= 0 && box.X + box.W <= box.ViewW && box.Y + box.H <= box.ViewH);
            Same("viewport of the 150 percent display is in points", box.ViewW, 1706.67);
            Same("viewport height", box.ViewH, 960.0);
            Same("box x in points", box.X, 1600.0);       // 2400 / 1.5
            Same("box w is cut at the viewport", box.W, 106.67);   // 1706.67 - 1600

            var r = new Rect(2600, -300, 100, 50);       // on the right display, which has a negative y origin
            var d = Place.DisplayFor(r, ds);
            var b2 = Place.LocalBox(r, d);
            Check("display 1 has its own origin: x 40, y 60", d.Index == 1 && b2.X == 40 && b2.Y == 60 && b2.W == 100 && b2.H == 50);
            Check("display 1 viewport is 1920 x 1080", b2.ViewW == 1920 && b2.ViewH == 1080);

            var l = new Rect(-1500, 500, 125, 250);       // on the left display at 125 percent
            var dl = Place.DisplayFor(l, ds);
            var b3 = Place.LocalBox(l, dl);
            Check("125 percent display: 100 x 200 points at x 80, y 240", dl.Index == 2 && b3.X == 80 && b3.Y == 240 && b3.W == 100 && b3.H == 200 && b3.ViewW == 1280 && b3.ViewH == 800);

            // Every box over a grid of rects lies inside its viewport (rule R4).
            bool inside = true;
            for (int x = -2000; x < 4600; x += 137)
                for (int y = -500; y < 1500; y += 91)
                {
                    var rr = new Rect(x, y, 333, 177);
                    var dd = Place.DisplayFor(rr, ds);
                    var bb = Place.LocalBox(rr, dd);
                    if (!(bb.X >= 0 && bb.Y >= 0 && bb.W >= 0 && bb.H >= 0 && bb.X + bb.W <= bb.ViewW && bb.Y + bb.H <= bb.ViewH)) { inside = false; Console.WriteLine("  outside: " + rr + " on " + dd.Index); }
                }
            Check("every box over a grid lies inside its viewport (R4)", inside);

            // The stored box comes back to pixels: origin in points = pixel origin / scale.
            var px = Place.PixelRect(b3.X, b3.Y, b3.W, b3.H, dl.OriginX, dl.OriginY, dl.Scale);
            Check("a stored box comes back to the same pixel rect", Math.Abs(px.X - l.X) < 0.01 && Math.Abs(px.Y - l.Y) < 0.01 && Math.Abs(px.W - l.W) < 0.01 && Math.Abs(px.H - l.H) < 0.01);
        }

        // ---- store ----
        static string TempRoot() { return Path.Combine(Path.GetTempPath(), "telic-desktop-test-" + Guid.NewGuid().ToString("N")); }

        public static Dictionary<string, object> SampleNote(string text, string surface)
        {
            var part = Json.Dict(
                "id", "ax:notepad.exe:0123456789ab", "name", "Text area", "kind", "field", "surface", surface, "location", "Notepad: Untitled",
                "box", Json.Dict("x", 10, "y", 20, "w", 30, "h", 40, "unit", "surface-px", "viewport", Json.Dict("w", 1707, "h", 960)),
                "selector", "uia:notepad.exe|Window[0]\"Untitled\"/Document[0]",
                "state", Json.Dict("app", "Notepad", "bundle_id", "notepad.exe", "window", "Untitled", "role", "Document",
                    "display", Json.Dict("index", 0, "origin", Json.Dict("x", 0, "y", 0), "scale", 1.5)));
            return Json.Dict("id", Limits.NewId(), "text", text, "parts", new List<object> { part }, "created", Limits.Now(), "status", "waiting");
        }

        static void StoreCases()
        {
            // The shared example notes: every one is within the limits, and the keys we write are keys the schemas know.
            string ex = Path.Combine(repoRoot, "protocol", "examples", "desktop", "notes.json");
            if (File.Exists(ex))
            {
                var notes = Json.Arr(Json.Parse(File.ReadAllText(ex)));
                bool all = notes != null && notes.Count == 3;
                if (all) foreach (var n in notes) if (Limits.Problems(Json.Obj(n)).Count != 0) all = false;
                Check("the shared example notes parse and are within the limits", all);
                var sc = Json.Obj(Json.Parse(File.ReadAllText(Path.Combine(repoRoot, "protocol", "note.schema.json"))));
                var allowed = Json.Obj(sc["properties"]).Keys;
                var sample = SampleNote("x", "desktop");
                bool keysOk = true;
                foreach (var k in sample.Keys) if (!new List<string>(allowed).Contains(k)) keysOk = false;
                Check("an encoded note has only fields the note schema names", keysOk);
            }
            else Check("the shared example notes file exists (pass the repo root as the first argument)", false);

            var n1 = SampleNote("ok", "desktop");
            Check("limits: a good note has no problems", Limits.Problems(n1).Count == 0);
            var big = SampleNote("ok", "desktop"); big["text"] = new string('x', 4001);
            Check("limits: text over 4000 characters", Limits.Problems(big).Count > 0);
            var badId = SampleNote("ok", "desktop"); badId["id"] = "7";
            Check("limits: an id that is not a UUID", Limits.Problems(badId).Count > 0);
            var none = SampleNote("ok", "desktop"); none["parts"] = new List<object>();
            Check("limits: no parts", Limits.Problems(none).Count > 0);
            var many = SampleNote("ok", "desktop"); var one = ((List<object>)many["parts"])[0];
            var lots = new List<object>(); for (int i = 0; i < 31; i++) lots.Add(one); many["parts"] = lots;
            Check("limits: 31 parts", Limits.Problems(many).Count > 0);
            var heavy = SampleNote("ok", "desktop"); ((Dictionary<string, object>)((List<object>)heavy["parts"])[0])["text"] = new string('y', 70000);
            bool bytesMsg = false; foreach (var p in Limits.Problems(heavy)) if (p.Contains("bytes")) bytesMsg = true;
            Check("limits: a note over 65,536 bytes", bytesMsg);

            // send: the queue moves to notes.json, a bad note stays queued, a second send adds no copy, no temp file stays.
            string root = TempRoot();
            try
            {
                var s = new Store(root);
                var good = SampleNote("Make this bigger", "desktop");
                var bad = SampleNote("x", "desktop"); ((Dictionary<string, object>)((List<object>)bad["parts"])[0])["text"] = new string('y', 70000);
                s.SaveQueue("desktop", new List<Dictionary<string, object>> { good, bad });
                var problems = new List<string>();
                int sent = s.Send("desktop", problems);
                Check("send: 1 sent, 1 problem", sent == 1 && problems.Count == 1);
                var sn = s.Sent("desktop");
                Check("send: notes.json holds the good note with status sent", sn.Count == 1 && Json.Str(sn[0], "id") == Json.Str(good, "id") && Json.Str(sn[0], "status") == "sent");
                var q = s.Queue("desktop");
                Check("send: the bad note stays in the queue", q.Count == 1 && Json.Str(q[0], "id") == Json.Str(bad, "id"));
                s.SaveQueue("desktop", new List<Dictionary<string, object>> { good });
                s.Send("desktop", new List<string>());
                Check("send: the same note again adds no second copy", s.Sent("desktop").Count == 1);
                var left = Directory.GetFiles(Path.GetDirectoryName(s.NotesPath("desktop")), "*.tmp");
                Check("send: no temp file is left behind", left.Length == 0);
                var env = Json.Obj(Json.Parse(File.ReadAllText(s.NotesPath("desktop"))));
                Check("notes.json is the envelope {surface, updated, notes}", Json.Str(env, "surface") == "desktop" && env.ContainsKey("updated") && Json.Arr(env["notes"]) != null);

                // ledger
                string md = "# Desktop change ledger\n\n## Rows\n| # | Request | Status | Where |\n|---|---|---|---|\n| aaaa | Bold: \"why\" | WORKING | |\n| bbbb | Font: \"same height\" | DONE 4be91c0 (assumed: x) | Done in the sheet |\n| cccc | Zoom | DROPPED | |\n\n## Notes\n| dddd | no | DONE | |\n";
                var rows = Store.ParseLedger(md);
                Check("ledger: 3 rows, the one under Notes is not read", rows.Count == 3 && !rows.ContainsKey("dddd"));
                Same("ledger: WORKING", Store.StateWord(false, rows["aaaa"]), "WORKING");
                Same("ledger: DONE", Store.StateWord(false, rows["bbbb"]), "DONE");
                Same("ledger: the summary", rows["bbbb"].Summary, "Done in the sheet");
                Same("ledger: DROPPED", Store.StateWord(false, rows["cccc"]), "DROPPED");
                Same("ledger: no row is SENT", Store.StateWord(false, null), "SENT");
                Same("ledger: queued is WAIT", Store.StateWord(true, null), "WAIT");

                // thread: the person's message keeps the agent's, a damaged file is refused and left as it was
                string tp = s.ThreadPath("desktop", "n1");
                Directory.CreateDirectory(Path.GetDirectoryName(tp));
                File.WriteAllText(tp, "{\"note\":\"n1\",\"messages\":[{\"id\":\"a1\",\"from\":\"agent\",\"text\":\"It makes text bold.\",\"at\":\"2026-12-19T10:00:00Z\"}]}");
                s.AddPersonMessage("desktop", "n1", "  And when it is bold already?  ");
                var m = s.Thread("desktop", "n1");
                Check("thread: agent then person, the words trimmed", m.Count == 2 && m[0].From == "agent" && m[1].From == "person" && m[1].Text == "And when it is bold already?");
                File.WriteAllText(tp, "{not json");
                bool threw = false; try { s.AddPersonMessage("desktop", "n1", "again"); } catch (InvalidOperationException) { threw = true; }
                Check("thread: a damaged file is refused", threw && File.ReadAllText(tp) == "{not json");
                bool threw2 = false; try { s.AddPersonMessage("desktop", "n2", "   "); } catch (InvalidOperationException) { threw2 = true; }
                Check("thread: an empty reply is refused", threw2);

                // question: the answer goes into the question's own file and the other fields stay
                string ad = s.AskDir("desktop"); Directory.CreateDirectory(ad);
                File.WriteAllText(Path.Combine(ad, "q-1.json"), "{\"id\":\"q-1\",\"text\":\"Toolbar button or menu item?\",\"point\":\"n1\",\"choices\":[\"Toolbar button\",\"Menu item\"],\"created\":\"2026-12-19T10:00:00Z\"}");
                var open = s.OpenQuestions("desktop");
                Check("question: one open, 2 choices, the point", open.Count == 1 && open[0].Choices.Count == 2 && open[0].Point == "n1");
                s.Answer("desktop", "q-1", "Menu item");
                var qo = Json.Obj(Json.Parse(File.ReadAllText(Path.Combine(ad, "q-1.json"))));
                Check("question: answer and answeredAt written, point kept", Json.Str(qo, "answer") == "Menu item" && qo.ContainsKey("answeredAt") && Json.Str(qo, "point") == "n1");
                Check("question: none open after the answer", s.OpenQuestions("desktop").Count == 0);
                bool threw3 = false; try { s.Answer("desktop", "q-none", "x"); } catch (InvalidOperationException) { threw3 = true; }
                Check("question: a missing file is refused", threw3);

                // app state
                s.SaveAppState(new List<string> { "a", "b" });
                Check("app-state.json keeps the seen list", SameList(s.AppState(), new List<string> { "a", "b" }));
                Check("a surface folder is listed", SameList(s.Surfaces(), new List<string> { "desktop" }));
            }
            finally { try { Directory.Delete(root, true); } catch (Exception) { } }
        }

        // ---- the overlay parity with the Mac build (0.30.8 to 0.30.17 and Unreleased) ----
        static void Overlay()
        {
            // a click that slips: under 8 points, or a frame under 24 points on both sides
            Check("slip: 7.9 points is a click", PointRules.IsClick(7.9, 100, 100));
            Check("slip: 8 points is a drag", !PointRules.IsClick(8, 100, 100));
            Check("slip: a 23 x 23 frame is a click", PointRules.IsClick(30, 23, 23));
            Check("slip: a 24 x 23 frame is a frame", !PointRules.IsClick(30, 24, 23));
            Check("slip: a thin 200 x 10 frame is a frame", !PointRules.IsClick(200, 200, 10));

            // no app names a part: the top-level window alone, or a nameless backdrop over half the display
            Check("no part: the window itself (depth 1) is no part", PointRules.NoPartHere(1, true, 100, 1000000));
            Check("no part: a nameless backdrop of 60 percent is no part", PointRules.NoPartHere(3, false, 600000, 1000000));
            Check("no part: a named part of 60 percent is a part", !PointRules.NoPartHere(3, true, 600000, 1000000));
            Check("no part: a small nameless part is a part", !PointRules.NoPartHere(3, false, 5000, 1000000));
            // a spot with no named part: 260 x 170 points around the point, inside the display
            var disp = new Rect(0, 0, 1920, 1080);
            var sp = PointRules.SpotBox(960, 540, disp, 1.0);
            Check("spot: 260 x 170 around the point", sp.W == 260 && sp.H == 170 && sp.MidX == 960 && sp.MidY == 540);
            var edge = PointRules.SpotBox(5, 1075, disp, 1.0);
            Check("spot: inside the display at a corner", edge.X == 0 && edge.Y == 1080 - 170 && edge.W == 260);
            var sp15 = PointRules.SpotBox(960, 540, disp, 1.5);
            Check("spot: 390 x 255 pixels at 150 percent", sp15.W == 390 && sp15.H == 255);
            var tiny = PointRules.SpotBox(10, 10, new Rect(0, 0, 200, 100), 1.0);
            Check("spot: never bigger than the display", tiny.W == 200 && tiny.H == 100);

            // the picture of a small part is at least 220 x 140 points
            var pic = PointRules.PictureBox(new Rect(100, 100, 40, 20), 1.0);
            Check("picture: a small part gets 220 x 140 around its middle", pic.W == 220 && pic.H == 140 && pic.MidX == 120 && pic.MidY == 110);
            var big = PointRules.PictureBox(new Rect(0, 0, 500, 300), 1.0);
            Check("picture: a big part keeps its own box", big.W == 500 && big.H == 300);
            Same("picture: 330 pixels wide at 150 percent", PointRules.PictureBox(new Rect(0, 0, 10, 10), 1.5).W, 330.0);

            // an area: one whole part with its "Holds" words; a frame around one thing is that thing
            Check("area: one part inside is that part", PointRules.FrameIsOnePart(1, 0));
            Check("area: 3 parts with one name is that name", PointRules.FrameIsOnePart(3, 1));
            Check("area: 4 parts with one name is an area", !PointRules.FrameIsOnePart(4, 1));
            Check("area: 2 parts with 2 names is an area", !PointRules.FrameIsOnePart(2, 2));
            Same("area: Holds lists the names", PointRules.Holds(new List<string> { "Save", "Cancel" }), "Holds: Save; Cancel");
            Same("area: no names, no Holds", PointRules.Holds(new List<string>()), "");
            Check("area: Holds is cut to 200 characters", PointRules.Holds(new List<string> { new string('x', 400) }).Length == Limits.ExcerptChars);
            var areaPart = PartBuilder.Make(new Facts { Exe = "app.exe", App = "Widgets", Role = "Area", Px = new Rect(10, 10, 300, 200), Text = "Holds: Save; Cancel",
                Steps = new List<Step> { new Step("Area", 1, "300x200") } }, new List<Display> { new Display(0, new Rect(0, 0, 1920, 1080), 1.0) }, new Routes());
            Same("area: the name", (string)areaPart["name"], "Area in Widgets");
            Same("area: the kind", (string)areaPart["kind"], "region");
            Same("area: the text holds the names", (string)areaPart["text"], "Holds: Save; Cancel");
            var spotPart = PartBuilder.Make(new Facts { Exe = "game.exe", App = "A Game", Role = "Spot", Px = new Rect(0, 0, 260, 170), Steps = new List<Step> { new Step("Spot", 5, null) } },
                new List<Display> { new Display(0, new Rect(0, 0, 1920, 1080), 1.0) }, new Routes(), new Settings { TextExcerpt = false });
            Same("spot: the name", (string)spotPart["name"], "Spot in A Game");
            Check("spot: the text says it is picture only, even with the text excerpt off", ((string)spotPart["text"]).StartsWith("Picture only"));

            // take one pick out
            var ids = new List<string> { "a", "b", "c" };
            Same("chip: Shift on a picked part gives its index", PointRules.ShiftTarget(ids, "b", true), 1);
            Same("chip: no Shift, no removal", PointRules.ShiftTarget(ids, "b", false), -1);
            Same("chip: Shift on a new part removes nothing", PointRules.ShiftTarget(ids, "z", true), -1);
            ids.RemoveAt(PointRules.ShiftTarget(ids, "a", true));
            Same("chip: after the removal 2 picks are left", ids.Count, 2);

            // the card text size: System, Larger (+3 points), Largest (+6 points)
            Same("text size: System is 1.0", CardTextSize.Scale("system", 9), 1.0);
            Same("text size: Larger adds 3 points to 9", CardTextSize.Scale("larger", 9), 12.0 / 9);
            Same("text size: Largest adds 6 points to 9", CardTextSize.Scale("largest", 9), 15.0 / 9);
            Same("text size: a word we do not know is System", CardTextSize.Normalize("huge"), "system");
            Same("text size: the label", CardTextSize.Label("larger"), "Larger");

            // which cards float
            Check("cards: a question floats", CardRules.Floats("question", ""));
            Check("cards: a done change floats", CardRules.Floats("done", "DONE"));
            Check("cards: a progress reply does not float", !CardRules.Floats("agent", "WORKING"));
            Check("cards: a reply on a finished note floats", CardRules.Floats("agent", "DONE"));
            Check("cards: a notice floats", CardRules.Floats("notice", ""));

            // where the panels go: clamp, drag, the comment box, the hover panel
            var area = new Rect(0, 0, 1920, 1040);
            var c1 = PanelLayout.Clamp(new Rect(1900, -20, 340, 200), area);
            Check("clamp: a card past the right and top edge comes back inside", c1.X == 1920 - 340 && c1.Y == 0);
            Check("drag: 4 pixels is not a drag", !PanelLayout.IsDrag(3, 2, 4));
            Check("drag: 5 pixels is a drag", PanelLayout.IsDrag(5, 0, 4));
            var cb = PanelLayout.Beside(new Rect(100, 100, 50, 30), 380, 220, area, 12);
            Check("comment box: to the right of the part, top aligned", cb.X == 162 && cb.Y == 100);
            var cb2 = PanelLayout.Beside(new Rect(1800, 100, 100, 30), 380, 220, area, 12);
            Check("comment box: to the left when the right has no room", cb2.X == 1800 - 380 - 12 && cb2.Y == 100);
            var cb3 = PanelLayout.Beside(new Rect(10, 100, 1900, 30), 380, 220, area, 12);
            Check("comment box: below when neither side has room", cb3.Y == 142);
            var zoom = PanelLayout.ZoomBeside(new Rect(800, 300, 340, 200), 480, 300, area, 6);
            Check("hover panel: left of the card, top aligned", zoom.X == 800 - 6 - 480 && zoom.Y == 300);
            var zEdge = PanelLayout.ZoomBeside(new Rect(100, 300, 340, 200), 480, 300, area, 6);
            Check("hover panel: right of the card at the left screen edge", zEdge.X == 100 + 340 + 6);
            Check("hover panel: not wider than the room beside the card", PanelLayout.ZoomWidth(new Rect(292, 20, 453, 300), 496, new Rect(0, 0, 1024, 728), 6) == 286);
            Check("hover panel: the wish when there is room", PanelLayout.ZoomWidth(new Rect(800, 20, 340, 300), 496, area, 6) == 496);
            var zLow = PanelLayout.ZoomBeside(new Rect(800, 900, 340, 200), 480, 300, area, 6);
            Check("hover panel: kept inside the screen at the bottom", zLow.Y + zLow.H <= 1040);

            // settings.json: the dictation app, its key, the card text size; keys we do not know stay
            string dir = Path.Combine(Path.GetTempPath(), "telic-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                string f = Path.Combine(dir, "settings.json");
                File.WriteAllText(f, "{\"kit_dir\":\"C:/kit\",\"dictation_engine\":\"superwhisper\",\"dictation_key\":\"Ctrl+Alt+D\",\"card_text\":\"larger\"}");
                var st = Settings.FromJson(File.ReadAllText(f));
                Check("settings: dictation and card text are read", st.DictationEngine == "superwhisper" && st.DictationKey == "Ctrl+Alt+D" && st.CardText == "larger" && st.MicReady);
                st.DictationEngine = "wisprflow"; st.CardText = "largest"; st.Save(f);
                var back = Settings.FromJson(File.ReadAllText(f));
                Check("settings: a save keeps the new values and kit_dir", back.DictationEngine == "wisprflow" && back.CardText == "largest" && back.KitDir == "C:/kit");
                st.DictationEngine = null; st.CardText = "system"; st.Save(f);
                var gone = Json.Obj(Json.Parse(File.ReadAllText(f)));
                Check("settings: Off and System leave no key in the file", !gone.ContainsKey("dictation_engine") && !gone.ContainsKey("card_text"));
                Check("settings: no mic button without an app", !Settings.FromJson("{\"dictation_key\":\"Ctrl+Alt+D\"}").MicReady);
                Check("settings: no mic button without a valid key", !Settings.FromJson("{\"dictation_engine\":\"superwhisper\",\"dictation_key\":\"nonsense\"}").MicReady);
                Check("settings: an unknown dictation app is ignored", Settings.FromJson("{\"dictation_engine\":\"other\"}").DictationEngine == null);
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        // ---- the look of Mac 0.30.18: icons from icons.json, the Appearance setting ----
        static bool Throws(string d) { try { SvgPath.Parse(d); return false; } catch (FormatException) { return true; } }

        static void Look()
        {
            var p = SvgPath.Parse("M3 4 L5 6Q1 2 3 4 Z");
            Check("icon path: M, L, Q and Z are read", p.Count == 4 && p[0].Op == PathOp.Move && p[1].Op == PathOp.Line && p[2].Op == PathOp.Quad && p[3].Op == PathOp.Close);
            Check("icon path: the Q control point and end point", p[2].X1 == 1 && p[2].Y1 == 2 && p[2].X2 == 3 && p[2].Y2 == 4);
            var rep = SvgPath.Parse("M1 1 2 2 3 3");
            Check("icon path: numbers after M make lines", rep.Count == 3 && rep[0].Op == PathOp.Move && rep[1].Op == PathOp.Line && rep[2].X1 == 3);
            var neg = SvgPath.Parse("M-1.5 2L3 -4Z");
            Check("icon path: a minus sign and a Z with no space", neg.Count == 3 && neg[0].X1 == -1.5 && neg[1].Y1 == -4 && neg[2].Op == PathOp.Close);
            Check("icon path: a relative command is refused", Throws("M1 1 l2 2"));
            Check("icon path: an arc is refused", Throws("M1 1 A2 2 0 0 1 3 3"));
            Check("icon path: a missing number is refused", Throws("M1 1 L2"));
            Check("icon path: numbers on Z are refused", Throws("M1 1 Z 5"));
            Check("icon path: a path must start with M", Throws("L1 1"));

            var dot = IconSet.ParsePart(".dot(12, 14.5, 1.35)"); var ring = IconSet.ParsePart(".ring(12, 12, 9, 2.05)");
            var stroke = IconSet.ParsePart(".stroke(\"M12 7 L12 12 L15.5 14\", 2.05)"); var fill = IconSet.ParsePart(".fill(\"M3 3 L7 6 L3 8Z\")");
            Check("icon part: dot, ring, stroke and fill", dot.Kind == IconKind.Dot && dot.Y == 14.5 && ring.Kind == IconKind.Ring && ring.W == 2.05 && stroke.Kind == IconKind.Stroke && stroke.Path.Count == 3 && fill.Kind == IconKind.Fill);
            bool bad = false; try { IconSet.ParsePart(".blur(3)"); } catch (FormatException) { bad = true; }
            Check("icon part: an unknown part is refused", bad);

            string file = Path.Combine(repoRoot, "templates", "desktop", "icons.json");
            if (!File.Exists(file)) { Check("icons.json is found under the repo root (" + file + ")", false); }
            else
            {
                IconSet set = null; string why = "";
                try { set = IconSet.Parse(File.ReadAllText(file)); } catch (Exception ex) { why = ex.Message; }
                Check("icons.json: every part of every icon parses " + why, set != null);
                if (set != null)
                {
                    string[] want = { "waiting", "working", "asks", "done", "noPicture", "pick", "send", "cancel", "delete", "edit", "reply", "mic", "settings", "notes", "back", "next", "pause" };
                    bool all = true; foreach (var w in want) all &= set.Icons.ContainsKey(w);
                    Check("icons.json: the 17 icons of the Mac set are there (" + set.Icons.Count + " found)", all && set.Icons.Count >= want.Length);
                    int paths = 0; bool inside = true;
                    foreach (var kv in set.Icons)
                        foreach (var part in kv.Value)
                        {
                            if (part.Path != null) { paths++; foreach (var c in part.Path) inside &= c.X1 >= 0 && c.X1 <= set.Grid && c.Y1 >= 0 && c.Y1 <= set.Grid && c.X2 >= 0 && c.X2 <= set.Grid && c.Y2 >= 0 && c.Y2 <= set.Grid; }
                            else inside &= part.X - part.R >= 0 && part.X + part.R <= set.Grid && part.Y - part.R >= 0 && part.Y + part.R <= set.Grid;
                        }
                    Check("icons.json: " + paths + " paths parse and every point is on the 24 grid", paths >= 20 && inside && set.Grid == 24);
                }
            }

            Check("appearance: only light and dark are kept", AppearanceRule.Normalize("light") == "light" && AppearanceRule.Normalize("dark") == "dark" && AppearanceRule.Normalize("blue") == "" && AppearanceRule.Normalize(null) == "");
            Check("appearance: Dark and Light win over the Windows mode", AppearanceRule.IsDark("dark", 1) && !AppearanceRule.IsDark("light", 0));
            Check("appearance: System follows AppsUseLightTheme (0 is dark)", AppearanceRule.IsDark("", 0) && !AppearanceRule.IsDark("", 1) && !AppearanceRule.IsDark(null, null) && !AppearanceRule.IsDark("", "x"));

            string dir = Path.Combine(Path.GetTempPath(), "telic-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                string f = Path.Combine(dir, "settings.json");
                File.WriteAllText(f, "{\"kit_dir\":\"C:/kit\",\"appearance\":\"dark\"}");
                var st = Settings.FromJson(File.ReadAllText(f));
                Check("settings: appearance is read", st.Appearance == "dark");
                st.Appearance = "light"; st.Save(f);
                var back = Settings.FromJson(File.ReadAllText(f));
                Check("settings: a save keeps appearance and kit_dir", back.Appearance == "light" && back.KitDir == "C:/kit");
                st.Appearance = ""; st.Save(f);
                Check("settings: System leaves no appearance key", !Json.Obj(Json.Parse(File.ReadAllText(f))).ContainsKey("appearance"));
                Check("settings: an unknown appearance is ignored", Settings.FromJson("{\"appearance\":\"sepia\"}").Appearance == "");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }
    }
}
