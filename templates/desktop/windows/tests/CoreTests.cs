using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Telic
{
    /// <summary>
    /// The ported cases of the Mac tests (GeometryTests, PathRouteKeyTests, StoreTests, RequestsTests, JudgeTests, JudgeTwoTests, JudgeThreeTests, AgentLinksTests) for the Windows core.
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
            if (args.Length > 1 && args[0] == "--bot") return Bot(args);
            if (Path.GetFileName(Me).ToLowerInvariant() == "git.exe") return Bot(new[] { "--bot", "tree", Path.Combine(Path.GetDirectoryName(Me), "pid.txt") });      // a git that gives no answer, with the real one as its child
            if (args.Length > 0) repoRoot = args[0];
            Paths(); Parts(); Routing(); Keys(); Waiting(); Geometry(); StoreCases(); Overlay(); Look(); RequestCases(); OtherAi(); Links();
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
            SettingsWindowCases(); SharedCases();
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

        // ---- Send after and Pop up replies: plain text in the file that the Telic pages share ----
        static void SharedCases()
        {
            string dir = Path.Combine(Path.GetTempPath(), "telic-shared-" + Guid.NewGuid().ToString("N")), f = Path.Combine(dir, "settings.json");
            Directory.CreateDirectory(dir);
            try
            {
                Check("shared: no file is Normal and on", SharedSettings.SendAfter(f) == "" && SharedSettings.PopReplies(f));
                File.WriteAllText(f, "{\"kit.sendAfter\": \"30\", \"kit.popReplies\": \"0\", \"kit.labels\": \"true\"}");
                Check("shared: the plain text that a page writes", SharedSettings.SendAfter(f) == "30" && !SharedSettings.PopReplies(f));
                SharedSettings.SetSendAfter(f, "0"); SharedSettings.SetPopReplies(f, true); var o = Json.Obj(Json.Parse(File.ReadAllText(f)));
                Check("shared: it is written as plain text, and the other keys stay", Json.Str(o, "kit.sendAfter") == "0" && Json.Str(o, "kit.popReplies") == "1" && Json.Str(o, "kit.labels") == "true");
                File.WriteAllText(f, "{\"kit.sendAfter\": \"7\"}"); Same("shared: an unknown wait is Normal", SharedSettings.SendAfter(f), "");
                File.WriteAllText(f, "not json"); Check("shared: a damaged file is Normal and on, and is not written over", SharedSettings.SendAfter(f) == "" && SharedSettings.PopReplies(f) && Fails(() => SharedSettings.SetSendAfter(f, "5")) && File.ReadAllText(f) == "not json");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
            Check("shared: Normal is the own wait, 0 is only a press on Send", SharedSettings.WaitSeconds("", 20) == 20 && SharedSettings.WaitSeconds("5", 20) == 5 && SharedSettings.WaitSeconds("0", 20) == null);
            Same("shared: the same choices as the Mac", string.Join(",", SharedSettings.SendAfterChoices), ",5,15,30,60,0");
            var w = new Wait(null); var t = new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);
            Same("wait: only a press on Send", w.Tick(t, 1, false).ToString(), "Manual"); Same("wait: also a day later", w.Tick(t.AddDays(1), 1, false).ToString(), "Manual");
            w.Change(5, t); Same("wait: a new choice counts at once", w.Tick(t.AddSeconds(1), 1, false).ToString(), "Counting(4)");
            w.Change(5, t.AddSeconds(3)); Same("wait: the same choice does not start it again", w.Tick(t.AddSeconds(3), 1, false).ToString(), "Counting(2)");
            w.Change(null, t); Same("wait: back to a press on Send", w.Tick(t.AddSeconds(9), 1, false).ToString(), "Manual");
            foreach (var k in new[] { "question", "done", "agent" }) Check("cards: Pop up replies off, no " + k + " card", !CardRules.Floats(k, "DONE", false));
            Check("cards: a notice of the app itself still shows", CardRules.Floats("notice", "", false));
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
                File.WriteAllText(f, "{\"kit_dir\":\"C:/kit\",\"agent\":\"gemini\",\"agent_folder\":\"C:\\\\Projects\\\\my-website\"}");
                st = Settings.FromJson(File.ReadAllText(f)); st.Picture = false; st.Save(f); back = Settings.FromJson(File.ReadAllText(f));
                Check("settings: a save of another setting keeps the AI and its project", back.Agent == "gemini" && back.AgentFolder == "C:\\Projects\\my-website" && !back.Picture);
                st.Agent = null; st.Save(f); var o = Json.Obj(Json.Parse(File.ReadAllText(f)));
                Check("settings: Claude leaves no agent key, and the project stays", !o.ContainsKey("agent") && Json.Str(o, "agent_folder") == "C:\\Projects\\my-website");
                Check("settings: claude, an empty text and a number are Claude", new[] { "\"claude\"", "\"\"", "3" }.All(x => Settings.FromJson("{\"agent\":" + x + "}").Agent == null));
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        // ---- the Requests panel: RequestsTests, JudgeTests, JudgeTwoTests and JudgeThreeTests of the Mac ----
        /// <summary>A store with one surface, the worker's side of its files, and a clock that the test moves.</summary>
        class Desk : IDisposable
        {
            public readonly Store Store = new Store(TempRoot());
            public const string Sf = "desktop";
            public DateTime Now = new DateTime(2027, 1, 15, 8, 0, 0, DateTimeKind.Utc);
            RequestBook book;
            readonly List<string[]> rows = new List<string[]>();
            static int tick;

            public Desk() { Store.SaveAppState(new List<string>()); }      // not the first run: answers are news
            public void Dispose() { try { Directory.Delete(Store.Root, true); } catch (Exception) { } }
            public RequestBook Book { get { return book ?? (book = new RequestBook(Store, Now)); } }
            public RequestBook Again() { return new RequestBook(Store, Now); }   // the app starts again
            public static string Id(Dictionary<string, object> n) { return Json.Str(n, "id"); }
            public string Key(Dictionary<string, object> n) { return Sf + "/" + Id(n); }
            public string[] Keys(params Dictionary<string, object>[] n) { return n.Select(Key).ToArray(); }
            /// <summary>Each write gets its own time, so that a file of the same size is never taken for an old one.</summary>
            public void Write(string path, string text) { Store.WriteAtomic(path, text); File.SetLastWriteTimeUtc(path, new DateTime(2027, 1, 1).AddSeconds(++tick)); }
            public void Write(string path, object o) { Write(path, Json.Write(o)); }
            public Dictionary<string, object> Note(string text = "Make it bigger", double at = 0) { var n = SampleNote(text, Sf); n["created"] = Clock.Iso(Now.AddSeconds(at)); return n; }
            public void Add(params Dictionary<string, object>[] l) { foreach (var n in l) Book.Add(n, Sf); }
            public SortedDictionary<string, int> Send(params string[] ids) { string why; return Book.Send(ids.Length == 0 ? null : ids, Now, out why); }
            /// <summary>A request that the worker collected.</summary>
            public Dictionary<string, object> Sent(string text = "Make it bigger") { var n = Note(text); Add(n); Send(Key(n)); Collect(n); Row(n, "WORKING"); return n; }
            HashSet<string> Taken() { var d = Store.ReadJson(Store.CollectedPath(Sf)); return new HashSet<string>(d == null ? new string[0] : Json.Arr(d["ids"]).Cast<string>()); }
            public void Collect(Dictionary<string, object> n) { var l = Taken(); l.Add(Id(n)); Write(Store.CollectedPath(Sf), Json.Dict("ids", l.ToList())); }
            static string Table(IEnumerable<string[]> l) { return "## Rows\n| # | Request | Status | Where |\n|---|---|---|---|\n" + string.Join("\n", l.Select(r => "| " + r[0] + " | x | " + r[1] + " | " + r[2] + " |").ToArray()); }
            public void Row(Dictionary<string, object> n, string status, string sum = "")
            {
                if (status.StartsWith("DONE")) End(n);
                rows.RemoveAll(r => r[0] == Id(n)); rows.Add(new[] { Id(n), status, sum });
                Write(Store.LedgerPath(Sf), Table(rows)); Stamp(); Look();
            }
            /// <summary>changes.md changed at the time of this test clock.</summary>
            public void Stamp() { File.SetLastWriteTimeUtc(Store.LedgerPath(Sf), Now); }
            /// <summary>What the server's mark_done adds (mcp/adapters/desktop.py): the time and the count of the ends.</summary>
            public void End(Dictionary<string, object> n)
            {
                var e = Store.Ends(Sf); NoteEnd was; e[Id(n)] = new NoteEnd { At = Clock.Iso(Now), Count = (e.TryGetValue(Id(n), out was) ? was.Count : 0) + 1 };
                Write(Store.EndsPath(Sf), e.ToDictionary(kv => kv.Key, kv => (object)Json.Dict("at", kv.Value.At, "count", kv.Value.Count)));
            }
            /// <summary>The app is closed: the row changes and nobody looks. As mark_done does, DONE counts an end.</summary>
            public void Quiet(Dictionary<string, object> n, string status, string sum) { if (status == "DONE") End(n); Write(Store.LedgerPath(Sf), Table(new[] { new[] { Id(n), status, sum } })); }
            /// <summary>The worker edits changes.md itself: no mark_done, so no entry in ends.json.</summary>
            public void Hand(Dictionary<string, object> n, string status, string sum = "x", bool look = true) { Write(Store.LedgerPath(Sf), Table(new[] { new[] { Id(n), status, sum } })); Stamp(); if (look) Look(); }
            public void Says(Dictionary<string, object> n, string text, bool look = true, string by = null)
            {
                string path = Store.ThreadPath(Sf, Id(n)); var d = Store.ReadJson(path); var ms = d == null ? new List<object>() : Json.Arr(d["messages"]);
                var one = Json.Dict("id", "a" + ms.Count, "from", "agent", "text", text, "at", Clock.Iso(Now)); if (by != null) one["by"] = by; ms.Add(one);
                Write(path, Json.Dict("note", Id(n), "messages", ms)); if (look) Look();
            }
            public void Asks(string point, string text = "Which one?", bool look = true)
            {
                Write(Path.Combine(Store.AskDir(Sf), "q-1.json"), Json.Dict("id", "q-1", "text", text, "point", point, "choices", new List<object> { "A", "B" }, "created", Clock.Iso(Now)));
                if (look) Look();
            }
            public void Look() { Book.Refresh(Now); }
            public void Wait(double s) { Now = Now.AddSeconds(s); Look(); }
            public Request At(Dictionary<string, object> n) { return Book.Find(Key(n)); }
            public RequestState? State(Dictionary<string, object> n) { var r = At(n); return r == null ? (RequestState?)null : r.State; }
            public void Tidy(params string[] drafts) { Book.Tidy(Now, drafts); }
            public void Saw(params Dictionary<string, object>[] l) { Book.Saw(Book.Sighted(Keys(l))); }
            public RequestList List(RequestTab t, params string[] picked) { return new RequestList(Book.Requests, t, picked); }
            public int ForYou() { return List(RequestTab.Needs).Rows.Count; }
            public string Rings() { return string.Join(",", Book.TakeRings().ToArray()); }
            public string Thread(Dictionary<string, object> n) { return string.Join("|", Store.Thread(Sf, Id(n)).Select(m => m.Text).ToArray()); }
            /// <summary>The ids that a worker would get from collect_notes now (mcp/adapters/website.py, _collect).</summary>
            public string Collectable() { var had = Taken(); return string.Join(",", Store.Sent(Sf).Where(n => Json.Str(n, "status") == "sent" && !had.Contains(Id(n))).Select(Id).ToArray()); }
        }

        static bool Fails(Action f) { try { f(); return false; } catch (Exception) { return true; } }

        /// <summary>One ported test: its own desk, and a check that stops at the first fault with its reason.</summary>
        static void Case(string name, Action<Desk, Action<bool, string>> f)
        {
            using (var d = new Desk())
            {
                string bad = "";
                try { f(d, (ok, what) => { if (!ok) bad += " [" + what + "]"; }); } catch (Exception e) { bad += " " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace.Split('\n')[0].Trim(); }
                Check("requests: " + name + bad, bad.Length == 0);
            }
        }

        static void RequestCases()
        {
            // tabs, counts, replies
            Case("each request is in its tab", (d, ok) =>
            {
                var wait = d.Note("waits"); d.Add(wait);
                Dictionary<string, object> work = d.Sent("works"), ask = d.Sent("asks"), done = d.Sent("done"), fail = d.Sent("fails"), away = d.Sent("away");
                d.Says(work, "I started."); d.Row(ask, "NEEDS the person"); d.Row(done, "DONE", "Bigger now"); d.Row(fail, "FAILED"); d.Row(away, "DONE");
                d.Book.Clear(d.Keys(away), d.Now);
                Func<RequestTab, string> ids = t => string.Join(" ", d.List(t).Rows.Select(r => r.Text).OrderBy(x => x).ToArray());
                ok(ids(RequestTab.All) == "asks done fails waits works", "all"); ok(ids(RequestTab.Needs) == "asks done fails works", "for you: " + ids(RequestTab.Needs));
                ok(ids(RequestTab.Waiting) == "waits", "waiting"); ok(ids(RequestTab.Working) == "asks works", "working"); ok(ids(RequestTab.Finished) == "done fails", "finished"); ok(ids(RequestTab.Cleared) == "away", "cleared");
                var l = d.List(RequestTab.All, d.Book.Requests.Select(r => r.Id).ToArray());
                ok(string.Join(" ", RequestList.Tabs.Select(t => l.Counts[t].ToString()).ToArray()) == "5 4 1 2 2 1", "counts");
                ok(l.Sendable.Count == 1 && l.Clearable.Count == 2 && l.Restorable.Count == 1 && l.All == true, "what the buttons act on");
                ok(d.List(RequestTab.All, d.Key(wait)).All == null, "some are picked");
            });
            Case("unread counts only the replies after the last one seen", (d, ok) =>
            {
                var n = d.Sent(); d.Says(n, "one"); d.Says(n, "two"); ok(d.At(n).Unread == 2, "two");
                d.Book.MarkRead(d.Key(n)); ok(d.At(n).Unread == 0, "read"); d.Says(n, "three"); ok(d.At(n).Unread == 1, "one more");
                using (var e = new Desk())      // the version before stored only the newest message that the person saw: the older ones are not news
                {
                    var m = e.Sent(); e.Says(m, "one"); e.Says(m, "two"); e.Store.SaveAppState(new List<string> { "m:" + e.Key(m) + "/a1" });
                    ok(e.Again().Find(e.Key(m)).Unread == 0, "an old memory");
                }
            });
            Case("a reply opens a finished or cleared request again", (d, ok) =>
            {
                var n = d.Sent(); d.Says(n, "Bigger now."); d.Row(n, "DONE", "Bigger now");
                d.Book.MarkRead(d.Key(n)); ok(d.Book.ResultSeen(d.At(n)), "seen");
                d.Book.Clear(d.Keys(n), d.Now); ok(d.At(n).Cleared, "cleared"); d.Rings();
                d.Book.Reply(d.Key(n), "Not right yet", null, d.Now);
                ok(!d.At(n).Cleared && d.State(n) == RequestState.Working, "open again"); ok(d.Rings() == "desktop", "rung"); ok(d.Thread(n).EndsWith("|Not right yet"), "saved");
                d.Wait(5); ok(d.State(n) == RequestState.Working, "the old DONE row is not a new result");
                d.Says(n, "It is as big as it can be."); ok(d.State(n) == RequestState.Answered, "answered");
                d.Row(n, "WORKING"); ok(d.State(n) == RequestState.Working, "taken up again");
                d.Row(n, "DONE", "Bigger now"); ok(d.State(n) == RequestState.Done && !d.Book.ResultSeen(d.At(n)), "the same words count again, and its card shows again");
            });
            Case("an open question shows in its conversation, and the reply answers it", (d, ok) =>
            {
                Dictionary<string, object> n = d.Sent("Move it"), other = d.Sent("Other"); d.Asks(Desk.Id(n));
                ok(d.State(n) == RequestState.Asks && d.State(other) == RequestState.Working, "asks"); ok(d.Book.Talk(d.At(n), d.Now).Exists(l => l.Text == "Which one?"), "in the talk");
                d.Book.Reply(d.Key(n), "B", "q-1", d.Now);
                ok(d.Store.Questions(Desk.Sf)[0].Answer == "B" && d.Thread(n) == "", "the answer is in the question");
                var t = d.Book.Talk(d.At(n), d.Now); ok(d.State(n) == RequestState.Working && t[t.Count - 2].Text == "Which one?" && t[t.Count - 1].Text == "B", "the talk ends with it");
            });
            Case("a question with no part stays with the request of its time", (d, ok) =>
            {
                var n = d.Sent("first"); d.Wait(10); d.Asks(""); ok(d.State(n) == RequestState.Asks, "asks");
                d.Wait(10); var later = d.Sent("later"); ok(d.State(n) == RequestState.Asks && d.State(later) == RequestState.Working, "a later one does not take it");
                using (var e = new Desk()) { var m = e.Sent(); e.Row(m, "DONE"); e.Book.Clear(e.Keys(m), e.Now); e.Wait(5); e.Asks(Desk.Id(m)); ok(!e.At(m).Cleared && e.State(m) == RequestState.Asks, "it brings its request back from Cleared"); }
            });
            Case("the conversation is in time order", (d, ok) =>
            {
                var n = d.Sent("Make it bigger"); d.Wait(60); d.Says(n, "I start."); d.Wait(60); d.Row(n, "DONE", "One size larger"); d.Wait(60); d.Says(n, "Look right?");
                var t = d.Book.Talk(d.At(n), d.Now);
                ok(string.Join(" ", t.Select(l => l.Who.ToString()).ToArray()) == "You Sent Agent End Agent Agent" && t[3].EndState == RequestState.Done, "who");
                ok(t[2].Text == "I start." && t[3].Text.StartsWith("Done ") && t[4].Text == "One size larger" && t[5].Text == "Look right?", "words");
            });

            // send picked, delete, undo
            Case("send picked leaves the rest where no worker looks", (d, ok) =>
            {
                Dictionary<string, object> a = d.Note("a"), b = d.Note("b"), c = d.Note("c"); d.Add(a, b, c);
                string why; var went = d.Book.Send(d.Keys(b), d.Now, out why);
                ok(went.Count == 1 && went["desktop"] == 1 && why == null, "one went"); ok(d.Collectable() == Desk.Id(b), "only b can be collected");
                ok(d.State(a) == RequestState.Waiting && d.State(c) == RequestState.Waiting && d.State(b) == RequestState.Working, "states");
                ok(d.Store.Queue(Desk.Sf).Select(Desk.Id).SequenceEqual(new[] { Desk.Id(a), Desk.Id(c) }), "the queue");
            });
            Case("a send that fails is held, and nothing is lost", (d, ok) =>
            {
                var n = d.Note(); d.Add(n); d.Write(d.Store.NotesPath(Desk.Sf), "{broken");
                string why; var went = d.Book.Send(null, d.Now, out why);
                ok(went.Count == 0 && why != null && why.Contains("damaged") && d.Book.Held && d.State(n) == RequestState.Held, "held: " + why);
                ok(File.ReadAllText(d.Store.NotesPath(Desk.Sf)) == "{broken", "not written over"); ok(d.Store.Queue(Desk.Sf).Count == 1, "still in the queue");
                d.Add(d.Note("next")); ok(!d.Book.Held, "a new note ends the hold");
            });
            Case("delete stops the worker only after Undo, and the request never comes back", (d, ok) =>
            {
                Dictionary<string, object> n = d.Sent(), keep = d.Sent("keep"); d.Book.Delete(d.Keys(n), d.Now);
                ok(d.At(n) == null && d.At(keep) != null && d.Book.Undo.Text == "Deleted 1", "gone");
                d.Wait(9); ok(d.Thread(n) == "" && d.Rings() == "" && d.Book.Undo != null, "nothing goes while Undo is open");
                d.Wait(2); ok(d.Thread(n) == RequestBook.StopLine, "the stop message"); ok(d.Rings() == "desktop" && d.Book.Undo == null, "rung");
                ok(Json.Str(d.Store.Sent(Desk.Sf).Find(x => Desk.Id(x) == Desk.Id(n)), "status") == "dropped", "still there for read_note");
                d.Says(n, "Stopped."); d.Row(n, "DROPPED"); d.Asks(Desk.Id(n));
                ok(d.At(n) == null && d.Book.LooseQuestions.Count == 0 && d.State(keep) == RequestState.Working, "it stays away");
                ok(d.Again().Requests.Select(r => r.Id).SequenceEqual(d.Keys(keep)), "also after a restart");
            });
            Case("Undo brings back every deleted request, and no stop goes", (d, ok) =>
            {
                Dictionary<string, object> n = d.Sent(), w = d.Note("waits"), f = d.Sent("done"); d.Add(w); d.Row(f, "DONE");
                Func<string> all = () => string.Join(";", d.Book.Requests.Select(r => Json.Write(r.Note) + r.State + r.Cleared + r.Unread + r.News).ToArray()); string before = all();
                d.Book.Delete(d.Keys(n, w, f), d.Now); ok(d.Book.Requests.Count == 0 && d.Store.Queue(Desk.Sf).Count == 0, "gone");
                d.Wait(5); d.Book.UndoLast(); ok(all() == before && d.Store.Queue(Desk.Sf).Count == 1 && Json.Write(d.Store.Queue(Desk.Sf)[0]) == Json.Write(w), "as it was");
                d.Wait(60); ok(d.State(n) == RequestState.Working && d.Thread(n) == "" && d.Rings() == "", "no stop");
            });
            Case("a deleted request that no worker has is gone at once for the worker", (d, ok) =>
            {
                var n = d.Note(); d.Add(n); d.Send(); ok(d.Collectable() == Desk.Id(n), "it can be collected");
                d.Book.Delete(d.Keys(n), d.Now); ok(d.Collectable() == "", "not even while Undo is open");
                d.Wait(11); ok(d.Store.Sent(Desk.Sf).Count == 0 && d.Thread(n) == "" && d.Rings() == "", "removed");
            });
            Case("a delete from before a restart is finished", (d, ok) =>
            {
                Dictionary<string, object> n = d.Sent(), w = d.Note("waits"); d.Add(w); d.Book.Delete(d.Keys(n, w), d.Now);
                var b = new RequestBook(d.Store, d.Now.AddSeconds(3)); ok(b.Requests.Count == 0 && d.Thread(n) == "", "still waiting");
                b.Refresh(d.Now.AddSeconds(12)); ok(d.Thread(n) == RequestBook.StopLine && b.TakeRings().Count == 1, "finished");
            });
            Case("deleted pictures stay until Undo is over", (d, ok) =>
            {
                var n = d.Note(); ((Dictionary<string, object>)RequestBook.PartsOf(n)[0]["state"])["picture"] = "shots/" + Desk.Id(n) + "-0.png";
                string png = d.Store.ShotPath(Desk.Sf, Desk.Id(n) + "-0.png"); Store.WriteAtomicBytes(png, new byte[] { 1 });
                d.Add(n); d.Book.Delete(d.Keys(n), d.Now); ok(File.Exists(png), "kept"); d.Wait(11); ok(!File.Exists(png), "gone");
            });

            // clear, and the move to Cleared by itself
            Case("clear keeps the conversation and takes only finished ones", (d, ok) =>
            {
                Dictionary<string, object> a = d.Sent("a"), b = d.Sent("b"), c = d.Sent("c"); d.Says(a, "Made."); d.Row(a, "DONE"); d.Row(b, "FAILED");
                d.Book.Clear(d.List(RequestTab.All).Finished.Select(r => r.Id).Concat(d.Keys(c)).ToList(), d.Now);
                ok(d.At(a).Cleared && d.At(b).Cleared && !d.At(c).Cleared, "only finished"); ok(d.At(a).Unread == 0 && d.Book.Talk(d.At(a), d.Now).Exists(l => l.Text == "Made."), "the words are there");
                d.Book.UndoLast(); ok(!d.At(a).Cleared && d.State(a) == RequestState.Done && !d.At(b).Cleared, "undone");
            });
            Case("a seen Done request clears by itself after two minutes", (d, ok) =>
            {
                Dictionary<string, object> n = d.Sent(), blind = d.Sent("not seen"); d.Row(n, "DONE"); d.Row(blind, "DONE"); d.Saw(n);
                d.Wait(119); d.Tidy(); ok(!d.At(n).Cleared, "119 seconds"); d.Wait(2); d.Tidy(); ok(d.At(n).Cleared && !d.At(blind).Cleared, "121 seconds, only the seen one");
            });
            Case("a reply read after the end counts as seen, and one read before does not", (d, ok) =>
            {
                Dictionary<string, object> after = d.Sent(), before = d.Sent(); d.Says(before, "I start."); d.Book.MarkRead(d.Key(before)); d.Row(before, "DONE");
                d.Row(after, "DONE"); d.Says(after, "Made."); d.Book.MarkRead(d.Key(after)); d.Wait(121); d.Tidy(); ok(d.At(after).Cleared && !d.At(before).Cleared, "");
            });
            Case("only Done clears by itself", (d, ok) =>
            {
                Dictionary<string, object> fail = d.Sent(), drop = d.Sent(), ask = d.Sent(), answer = d.Sent(), back = d.Sent(), typed = d.Sent(), unread = d.Sent();
                d.Row(fail, "FAILED"); d.Row(drop, "DROPPED"); d.Row(ask, "NEEDS it"); foreach (var n in new[] { answer, back, typed, unread }) d.Row(n, "DONE");
                d.Book.Reply(d.Key(answer), "Why?", null, d.Now); d.Says(answer, "Because."); d.Book.Clear(d.Keys(back), d.Now); d.Book.BringBack(d.Keys(back));
                var all = new[] { fail, drop, ask, answer, back, typed, unread }; d.Saw(all); foreach (var n in all) d.Book.MarkRead(d.Key(n));
                d.Says(unread, "One more thing."); d.Wait(500); d.Tidy(d.Key(typed)); for (int i = 0; i < all.Length; i++) ok(!d.At(all[i]).Cleared, "number " + i);
            });
            Case("a late reply keeps a request or brings it back", (d, ok) =>
            {
                var n = d.Sent(); d.Row(n, "DONE"); d.Saw(n); d.Wait(121); d.Says(n, "Wait, one more thing.", false);      // after the last look, right before the move
                d.Tidy(); ok(!d.At(n).Cleared && d.At(n).Unread == 1, "kept"); d.Book.MarkRead(d.Key(n)); d.Wait(121); d.Tidy(); ok(d.At(n).Cleared, "then it goes");
                d.Wait(7200); ok(d.At(n).Cleared, "and stays"); d.Says(n, "Now it is live."); ok(!d.At(n).Cleared && d.At(n).Unread == 1, "back");
                var m = d.Sent(); d.Row(m, "DONE"); d.Book.Clear(d.Keys(m), d.Now); d.Wait(5); d.Says(m, "Late."); ok(d.At(m).Cleared && d.At(m).Unread == 1, "one that the person cleared stays there");
            });
            Case("a thread that cannot be read keeps the request", (d, ok) =>
            {
                var n = d.Sent(); d.Says(n, "Made."); d.Row(n, "DONE"); d.Book.MarkRead(d.Key(n)); d.Wait(121); d.Write(d.Store.ThreadPath(Desk.Sf, Desk.Id(n)), "{broken");
                d.Tidy(); ok(!d.At(n).Cleared && d.Book.Unreadable(d.At(n)) != null, "");
            });
            Check("requests: a row is seen only inside the list's window", Sight.Visible(0, 56, 372) && Sight.Visible(350, 406, 372) && !Sight.Visible(372, 428, 372) && !Sight.Visible(366, 422, 372) && !Sight.Visible(-60, -4, 372) && !Sight.Visible(10, 10, 372));

            // a reply that is not saved, and old data
            Case("a reply that is not saved gives the reason and changes nothing", (d, ok) =>
            {
                var n = d.Sent(); d.Row(n, "DONE"); d.Write(d.Store.ThreadPath(Desk.Sf, Desk.Id(n)), "{broken");
                ok(Fails(() => d.Book.Reply(d.Key(n), "Not right", null, d.Now)), "refused"); ok(d.State(n) == RequestState.Done && d.Rings() == "", "nothing changed");
                File.Delete(d.Store.ThreadPath(Desk.Sf, Desk.Id(n))); ok(Fails(() => d.Book.Reply(d.Key(n), new string('x', 1001), null, d.Now)) && d.Thread(n) == "", "1,001 characters");
                d.Book.Reply(d.Key(n), new string('x', 1000), null, d.Now); ok(d.Thread(n).Length == 1000, "1,000 characters go");
            });
            OlderVersion();
            Case("a damaged file goes aside and is not overwritten", (d, ok) =>
            {
                d.Write(d.Store.QueuePath(Desk.Sf), "{broken"); var b = d.Again(); string t = b.TakeTrouble();
                ok(t != null && t.Contains("queue.json was damaged") && b.TakeTrouble() == null, "it says so once: " + t); b.Add(d.Note("new"), Desk.Sf);
                var kept = Directory.GetFiles(d.Store.Dir(Desk.Sf), "queue.damaged-*"); ok(kept.Length == 1 && File.ReadAllText(kept[0]) == "{broken", "kept");
            });
            Case("the marks live outside the notes file", (d, ok) =>
            {
                var n = d.Sent(); d.Row(n, "DONE"); d.Book.Clear(d.Keys(n), d.Now); var known = new[] { "id", "text", "parts", "created", "size", "status" };
                ok(d.Store.Sent(Desk.Sf)[0].Keys.All(k => known.Contains(k)), "no field that note.schema.json does not name"); ok(d.Again().Find(d.Key(n)).Cleared, "they survive a restart");
            });
            Case("on the first run old answers are not news", (d, ok) =>
            {
                File.Delete(d.Store.AppStatePath); var n = d.Note("old"); n["status"] = "sent"; d.Store.SaveSent(Desk.Sf, new List<Dictionary<string, object>> { n }); d.Says(n, "Made.", false);
                ok(d.Again().Requests[0].Unread == 0 && d.Store.AppState().Contains("m:" + d.Key(n) + "/a0"), "");
            });

            // the first cold review of the Mac panel (JudgeTests)
            Case("a reply on a done card is not an answer to its question", (d, ok) =>
            {
                var n = d.Sent(); d.Row(n, "DONE", "Bigger"); d.Asks(Desk.Id(n), "Delete the old file?"); d.Book.Reply(d.Key(n), "Make the title blue too", null, d.Now);
                ok(d.Thread(n) == "Make the title blue too" && d.Store.Questions(Desk.Sf)[0].Answer == null && d.Rings() == "desktop", "");
            });
            Case("a second DONE with the same row is a result", (d, ok) =>
            {
                var n = d.Sent(); d.Row(n, "DONE", "Bigger"); d.Book.Reply(d.Key(n), "More", null, d.Now); d.Wait(60); d.Row(n, "WORKING", "Bigger"); d.Wait(60); d.Row(n, "DONE", "Bigger");
                ok(d.State(n) == RequestState.Done, "now"); d.Wait(86400); ok(d.State(n) == RequestState.Done, "a day later");
            });
            Case("a cleared Answered request comes back with its result", (d, ok) =>
            {
                var n = d.Sent(); d.Row(n, "DONE", "Bigger"); d.Book.Reply(d.Key(n), "More", null, d.Now); d.Wait(5); d.Says(n, "On it."); ok(d.State(n) == RequestState.Answered, "answered");
                d.Book.Clear(d.Keys(n), d.Now); ok(d.At(n).Cleared, "cleared"); d.Wait(60); d.Says(n, "It broke, see this."); d.Row(n, "DONE", "Bigger again"); ok(!d.At(n).Cleared && d.ForYou() == 1, "back");
            });
            Case("a delete of an Answered request stops the worker", (d, ok) =>
            {
                var n = d.Sent(); d.Row(n, "DONE", "Bigger"); d.Book.Reply(d.Key(n), "More", null, d.Now); d.Wait(5); d.Says(n, "On it."); d.Rings();
                d.Book.Delete(d.Keys(n), d.Now); d.Wait(11); ok(d.Rings() == "desktop" && d.Thread(n).EndsWith(RequestBook.StopLine), "");
            });
            Case("a Done with no reply is For you", (d, ok) => { var n = d.Sent(); d.Row(n, "DONE", "Bigger"); ok(d.Again().Requests.Count(r => RequestList.Holds(RequestTab.Needs, r)) == 1, ""); });
            Case("Undo rings the worker again", (d, ok) =>
            {
                var n = d.Note(); d.Add(n); d.Send(); d.Book.Delete(d.Keys(n), d.Now); d.Wait(4); ok(d.Collectable() == "", "the worker that was rung finds nothing");
                d.Book.UndoLast(); d.Wait(1); ok(d.Collectable() == Desk.Id(n) && d.Rings() == "desktop", "");
            });
            Case("no stop goes when it ended while Undo was open", (d, ok) => { var n = d.Sent(); d.Book.Delete(d.Keys(n), d.Now); d.Wait(4); d.Row(n, "DONE", "Bigger"); d.Wait(7); ok(d.Rings() == "", ""); });
            Case("Undo of Clear finished keeps the unread mark", (d, ok) =>
            {
                var n = d.Sent(); d.Says(n, "I left one part open: tell me the name."); d.Row(n, "DONE", "Bigger"); ok(d.At(n).Unread == 1, "unread");
                d.Book.Clear(d.List(RequestTab.All).Finished.Select(r => r.Id).ToList(), d.Now); d.Book.UndoLast(); ok(d.At(n).Unread == 1, "again");
            });
            Case("an old request with an unread reply stays in the list", (d, ok) =>
            {
                var notes = Enumerable.Range(0, 31).Select(i => { var n = d.Note("n" + i, i); n["status"] = "sent"; return n; }).ToList(); d.Store.SaveSent(Desk.Sf, notes);
                d.Says(notes[0], "Unread words", false); d.Hand(notes[0], "DONE", "", false); var r = d.Again().Requests.Find(x => x.Text == "n0"); ok(r.Unread == 1 && !r.Cleared, "");
            });
            Case("a DONE (assumed) replaces its old question", (d, ok) =>
            {
                var n = d.Sent(); d.Asks(Desk.Id(n)); d.Wait(300); d.Row(n, "DONE (assumed: A)", "Bigger"); ok(d.State(n) == RequestState.Done && d.List(RequestTab.All).Finished.Count == 1, "done");
                d.Book.Reply(d.Key(n), "Not right, use B", null, d.Now); ok(d.Thread(n) == "Not right, use B" && d.Rings() == "desktop" && d.State(n) == RequestState.Working, "open again");
            });
            foreach (bool message in new[] { true, false })
                Case("a cleared Answered request comes back for " + (message ? "a message" : "a changed row"), (d, ok) =>
                {
                    var n = d.Sent(); d.Row(n, "DONE", "Bigger"); d.Book.Reply(d.Key(n), "More", null, d.Now); d.Wait(5); d.Says(n, "It is at its limit."); ok(d.List(RequestTab.All).Finished.Count == 0, "Clear finished leaves it");
                    d.Book.Clear(d.Keys(n), d.Now); d.Wait(60); ok(d.At(n).Cleared, "cleared"); if (message) d.Says(n, "Wait."); else d.Row(n, "WORKING"); ok(!d.At(n).Cleared, "back");
                });
            Case("only a stop never starts a worker", (d, ok) =>
            {
                Dictionary<string, object> n = d.Sent(), m = d.Sent(); d.Rings(); d.Book.Delete(d.Keys(n), d.Now); d.Wait(11); ok(d.Book.StopRings.SetEquals(new[] { "desktop" }), "a stop");
                d.Book.Reply(d.Key(m), "And this", null, d.Now); ok(d.Book.StopRings.Count == 0 && d.Rings() == "desktop", "with a reply it may start");
            });
            Case("Clear finished takes unread ones, and Undo gives the mark back", (d, ok) =>
            {
                var n = d.Sent(); d.Says(n, "Look."); d.Row(n, "FAILED"); var l = d.List(RequestTab.All).Finished; ok(l.Count == 1, "one");
                d.Book.Clear(l.Select(r => r.Id).ToList(), d.Now); ok(d.At(n).Cleared && d.At(n).Unread == 0, "cleared"); d.Book.UndoLast(); ok(!d.At(n).Cleared && d.At(n).Unread == 1, "back");
            });
            Case("a result is news until its card or row was on the screen", (d, ok) =>
            {
                Dictionary<string, object> card = d.Sent(), row = d.Sent(), fail = d.Sent(); d.Row(card, "DONE"); d.Row(row, "DONE"); d.Row(fail, "FAILED");
                ok(d.ForYou() == 3, "3"); d.Book.Showed(d.Key(card)); ok(d.ForYou() == 2, "2"); d.Saw(row, fail); ok(d.ForYou() == 0, "0");
                d.Wait(121); d.Tidy(); ok(d.At(row).Cleared && !d.At(card).Cleared, "a card on the screen is not read yet");
            });
            Case("a read error sets nothing aside and is tried again", (d, ok) =>
            {
                d.Store.SaveQueue(Desk.Sf, new List<Dictionary<string, object>> { d.Note("waits") }); RequestBook b;
                using (new FileStream(d.Store.QueuePath(Desk.Sf), FileMode.Open, FileAccess.Read, FileShare.None))      // another program holds the file
                {
                    b = d.Again(); ok(b.Requests.Count == 0 && b.Notice == null && b.TakeTrouble() != null, "it says so"); ok(Fails(() => b.Add(d.Note("new"), Desk.Sf)), "a new note is refused");
                }
                b.Refresh(d.Now); ok(b.Requests.Count == 1 && b.Requests[0].Text == "waits", "then it is read");
            });
            Case("a damaged file keeps its notice until the person closes it", (d, ok) =>
            {
                d.Write(d.Store.QueuePath(Desk.Sf), "{broken"); d.Write(d.Store.AppStatePath, "["); var b = d.Again();
                ok(b.Notice != null && b.Notice.Contains("queue.damaged-") && b.Notice.Contains("app-state.damaged-"), "both: " + b.Notice);
                var c = d.Again(); ok(c.Notice == b.Notice, "after a restart"); c.CloseNotice(); ok(d.Again().Notice == null, "closed");
            });

            // the second cold review (JudgeTwoTests): the app is closed while the worker works
            Case("a question after a DONE, while the app was closed", (d, ok) =>
            {
                var n = d.Sent(); d.Now = d.Now.AddSeconds(60); d.Quiet(n, "DONE", "Bigger"); d.Now = d.Now.AddSeconds(60); d.Asks(Desk.Id(n), "Also the footer?", false); d.Now = d.Now.AddSeconds(600);
                var b = d.Again(); var r = b.Find(d.Key(n)); ok(b.Question(r) != null && r.State == RequestState.Asks && b.LooseQuestions.Count == 0, "");
            });
            Case("a question in the same second as the DONE", (d, ok) => { var n = d.Sent(); d.Now = d.Now.AddSeconds(60); d.Quiet(n, "DONE", "Bigger"); d.Asks(Desk.Id(n), "Also the footer?", false); d.Wait(1); ok(d.State(n) == RequestState.Asks, ""); });
            Case("the same DONE row again, while the app was closed", (d, ok) =>
            {
                var n = d.Sent(); d.Row(n, "DONE", "Bigger"); d.Book.Reply(d.Key(n), "More", null, d.Now); d.Quiet(n, "WORKING", "Bigger"); d.Now = d.Now.AddSeconds(60); d.Quiet(n, "DONE", "Bigger"); d.Now = d.Now.AddSeconds(60);
                ok(d.Again().Find(d.Key(n)).State == RequestState.Done, "");
            });
            Case("a row seen while it worked is not a seen result", (d, ok) =>
            {
                var n = d.Sent(); var sighted = d.Book.Sighted(d.Keys(n)); d.Wait(5); d.Row(n, "DONE", "Bigger"); d.Book.Saw(sighted); ok(d.At(n).News, "news"); d.Wait(121); d.Tidy(); ok(!d.At(n).Cleared, "it stays");
            });
            Case("with an older kit the newer of result and question shows", (d, ok) =>
            {
                var n = d.Sent(); d.Asks(Desk.Id(n)); d.Wait(60); d.Hand(n, "DONE"); ok(!File.Exists(d.Store.EndsPath(Desk.Sf)) && d.State(n) == RequestState.Done, "the result");
                d.Wait(60); d.Asks(Desk.Id(n)); ok(d.State(n) == RequestState.Asks, "the question"); d.Book.Reply(d.Key(n), "A", "q-1", d.Now); ok(d.State(n) == RequestState.Done, "answered");
            });
            Case("a second end after the row was on the screen is not seen", (d, ok) => { var n = d.Sent(); d.Row(n, "DONE", "Bigger"); var s = d.Book.Sighted(d.Keys(n)); d.Wait(5); d.Row(n, "DONE", "Bigger"); d.Book.Saw(s); ok(d.At(n).News, ""); });
            Case("old Failed requests are not new at the first start", (d, ok) =>
            {
                var n = d.Note("old"); n["status"] = "sent"; d.Store.SaveSent(Desk.Sf, new List<Dictionary<string, object>> { n }); d.Hand(n, "FAILED", "", false);
                var r = d.Again().Requests[0]; ok(r.State == RequestState.Failed && !r.News && !r.Cleared, "");
            });

            // the third cold review (JudgeThreeTests)
            Case("a result set by hand replaces an old question", (d, ok) =>
            {
                var n = d.Sent(); d.Asks(Desk.Id(n)); d.Wait(300); ok(d.State(n) == RequestState.Asks, "asks"); d.Hand(n, "FAILED", "No access"); d.Wait(5); ok(d.State(n) == RequestState.Failed, "failed"); d.Rings();
                var q = d.Book.Question(d.At(n)); d.Book.Reply(d.Key(n), "Try the other folder", q == null ? null : q.Id, d.Now); ok(d.Rings() == "desktop", "rung");
            });
            Case("Undo of Clear leaves a request that a reply opened", (d, ok) =>
            {
                Dictionary<string, object> n = d.Sent(), m = d.Sent(); d.Row(n, "DONE", "Bigger"); d.Row(m, "DONE", "x"); d.Book.Clear(d.Keys(n, m), d.Now); d.Wait(3);
                d.Book.Reply(d.Key(n), "Not right", null, d.Now); d.Book.UndoLast(); d.Wait(1); ok(d.State(n) == RequestState.Working && d.State(m) == RequestState.Done && !d.At(m).Cleared, "");
            });
            Case("a question after a result shows when the app starts later", (d, ok) =>
            {
                var n = d.Sent(); d.Now = d.Now.AddSeconds(60); d.Hand(n, "FAILED", "x", false); d.Now = d.Now.AddSeconds(60); d.Asks(Desk.Id(n), "Which?", false); d.Now = d.Now.AddSeconds(600);
                ok(d.Again().Find(d.Key(n)).State == RequestState.Asks, "");
            });
            Case("an old question stays closed after a reply", (d, ok) =>
            {
                var n = d.Sent(); d.Asks(Desk.Id(n), "Which?", false); d.Wait(300); d.Hand(n, "FAILED"); ok(d.State(n) == RequestState.Failed, "failed"); d.Wait(5);
                d.Book.Reply(d.Key(n), "Try the other folder", null, d.Now); ok(d.State(n) == RequestState.Working, "working"); d.Rings(); d.Wait(5);
                var q = d.Book.Question(d.At(n)); d.Book.Reply(d.Key(n), "And be quick", q == null ? null : q.Id, d.Now); ok(d.Rings() == "desktop", "rung");
            });
            Case("the first start knows which question is old", (d, ok) =>
            {
                var n = d.Note(); n["status"] = "sent"; d.Store.SaveSent(Desk.Sf, new List<Dictionary<string, object>> { n }); d.Asks(Desk.Id(n), "Which?", false);
                d.Now = d.Now.AddSeconds(300); d.End(n); d.Hand(n, "DONE (assumed: A)", "x", false); d.Now = d.Now.AddSeconds(60); ok(d.Again().Requests[0].State == RequestState.Done, "");
            });
            Case("Undo of Clear keeps an answered reply read", (d, ok) =>
            {
                Dictionary<string, object> n = d.Sent(), m = d.Sent(); d.Says(n, "Made."); d.Says(m, "Made."); d.Row(n, "DONE", "x"); d.Row(m, "DONE", "x"); d.Book.Clear(d.Keys(n, m), d.Now); d.Wait(2);
                d.Book.Reply(d.Key(n), "Not right", null, d.Now); d.Book.UndoLast(); d.Wait(1); ok(d.At(n).Unread == 0 && d.At(m).Unread == 1, "");
            });
            foreach (bool read in new[] { false, true })
                Case("the first start with a reply that " + (read ? "a worker read" : "no worker read opens the request"), (d, ok) =>
                {
                    var n = d.Note(); n["status"] = "sent"; d.Store.SaveSent(Desk.Sf, new List<Dictionary<string, object>> { n }); d.Hand(n, "DONE", "x", false); d.Says(n, "Made.", false);
                    d.Store.AddPersonMessage(Desk.Sf, Desk.Id(n), "Not right", d.Now); var ms = d.Store.Thread(Desk.Sf, Desk.Id(n));
                    d.Store.SaveAppState(new List<string> { "d:" + d.Key(n), "m:" + d.Key(n) + "/" + ms[0].Id }); if (read) d.Write(d.Store.HeardPath(Desk.Sf), Desk.Id(n) + "/" + ms[1].Id + "\n");
                    d.Now = d.Now.AddSeconds(600); var b = d.Again(); ok(b.Requests[0].State == (read ? RequestState.Done : RequestState.Working), "state " + b.Requests[0].State);
                    ok(b.TakeRings().Count == (read ? 0 : 1), "ring"); b.Tidy(d.Now, new string[0]); ok(b.Requests[0].Cleared == read, "cleared");
                });
            Case("a question that a result closed can still be answered", (d, ok) =>
            {
                var n = d.Sent(); d.Wait(10); d.Asks(Desk.Id(n), "Send these notes to app1 from now on?"); d.Wait(120); d.Row(n, "DONE", "Made"); ok(d.State(n) == RequestState.Done && d.Book.LooseQuestions.Count == 0, "no card");
                var q = d.Book.OpenQuestion(d.At(n)); ok(q != null && d.Book.Question(d.At(n)) == null, "typed words are a reply, not an answer to it"); d.Rings(); d.Book.Choose(d.At(n), q, "A", d.Now);
                ok(d.Book.OpenQuestion(d.At(n)) == null && d.State(n) == RequestState.Done && d.Store.Questions(Desk.Sf)[0].Answer == "A" && d.Rings() == "desktop", "answered");
            });

            // Windows only
            Case("the memory of the Windows app before this one still counts", (d, ok) =>
            {
                Dictionary<string, object> seen = d.Note("seen"), news = d.Note("news"); foreach (var n in new[] { seen, news }) n["status"] = "sent"; d.Store.SaveSent(Desk.Sf, new List<Dictionary<string, object>> { seen, news });
                d.Says(seen, "Made.", false); d.Quiet(seen, "DONE", "x"); d.Store.SaveAppState(new List<string> { "done:" + Desk.Id(seen), "msg:a0" });
                var b = d.Again(); var r = b.Find(d.Key(seen)); ok(r.State == RequestState.Done && r.Unread == 0 && !r.News && b.ResultSeen(r), "a card that was closed there is not news");
                var kept = d.Store.AppState(); ok(kept.Contains("d:" + d.Key(seen)) && kept.Contains("m:" + d.Key(seen) + "/a0"), "it is saved in the form of the Mac");
                ok(!kept.Exists(k => k.StartsWith("d:" + d.Key(news))), "nothing is added for a request that was not seen"); var c = d.Again().Find(d.Key(seen)); ok(c.Unread == 0 && !c.News, "the next start reads the same");
            });
            Case("the stop message goes once, also when the notes cannot be saved", (d, ok) =>
            {
                var n = d.Sent(); d.Book.Delete(d.Keys(n), d.Now); d.Now = d.Now.AddSeconds(12);
                using (new FileStream(d.Store.RequestsPath(Desk.Sf), FileMode.Open, FileAccess.Read, FileShare.Read)) { d.Look(); d.Look(); d.Look(); ok(d.Book.TakeTrouble() != null, "it says so"); ok(d.Thread(n) == RequestBook.StopLine, "three looks, one message"); }
                d.Look(); ok(d.Thread(n) == RequestBook.StopLine && d.Book.Requests.Count == 0, "once: " + d.Store.Thread(Desk.Sf, Desk.Id(n)).Count);
            });
            Case("a stop message waits for a file that the server has open", (d, ok) =>
            {
                var n = d.Sent(); d.Says(n, "On it."); d.Book.Delete(d.Keys(n), d.Now); d.Now = d.Now.AddSeconds(12);
                var held = new FileStream(d.Store.ThreadPath(Desk.Sf, Desk.Id(n)), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);      // it can be read, not replaced
                var t = new System.Threading.Thread(() => { System.Threading.Thread.Sleep(100); held.Dispose(); }); t.Start(); d.Look(); t.Join();
                ok(d.Thread(n) == "On it.|" + RequestBook.StopLine && d.Rings() == "desktop", "it arrives: " + d.Thread(n));
            });
            Case("a message that waits for the file keeps what the server wrote meanwhile", (d, ok) =>
            {
                var n = d.Sent(); d.Says(n, "On it."); string path = d.Store.ThreadPath(Desk.Sf, Desk.Id(n));
                var more = Json.Obj(Json.Parse(File.ReadAllText(path))); Json.Arr(more["messages"]).Add(Json.Dict("id", "a9", "from", "agent", "text", "Half done.", "at", Clock.Iso(d.Now))); var bytes = Limits.Bytes(Json.Write(more));
                var held = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
                var t = new System.Threading.Thread(() => { System.Threading.Thread.Sleep(25); held.Write(bytes, 0, bytes.Length); held.SetLength(bytes.Length); held.Dispose(); }); t.Start();      // in the first wait of 40 ms
                d.Store.AddPersonMessage(Desk.Sf, Desk.Id(n), "Bigger"); t.Join(); ok(d.Thread(n) == "On it.|Half done.|Bigger", d.Thread(n));
            });
            Case("a damaged ends.json does not end a request again", (d, ok) =>
            {
                Dictionary<string, object> n = d.Sent(), m = d.Sent("more"); d.Row(n, "DONE", "x"); d.Row(m, "DONE", "x"); d.Book.Reply(d.Key(m), "Bigger", null, d.Now); d.Book.Delete(d.Keys(m), d.Now);
                d.Write(d.Store.EndsPath(Desk.Sf), "{broken"); d.Look(); ok(d.State(n) == RequestState.Done, "done");
                d.Book.Reply(d.Key(n), "Not right yet", null, d.Now); d.Wait(5); ok(d.State(n) == RequestState.Working, "a reply opens it: " + d.State(n));
                d.Wait(10); ok(d.Thread(m) == "Bigger|" + RequestBook.StopLine, "the worker hears of the delete: " + d.Thread(m));
            });
            Case("the time of a note is the same in every Windows region", (d, ok) =>
            {
                var here = System.Threading.Thread.CurrentThread; var was = here.CurrentCulture;
                try
                {
                    foreach (var c in new[] { "fi-FI", "th-TH" })
                    {
                        here.CurrentCulture = new System.Globalization.CultureInfo(c); string s = Limits.Now(); var at = Clock.Date(s);
                        ok(at != null && Math.Abs((DateTime.UtcNow - at.Value).TotalSeconds) < 5, c + " " + s);
                        d.Asks("x", look: false); string q = Path.Combine(d.Store.AskDir(Desk.Sf), "q-1.json"); d.Write(q, File.ReadAllText(q).Replace("\"text\"", "\"answer\":1.5,\"text\""));
                        ok(d.Store.Questions(Desk.Sf)[0].Answer == "1.5", c + " " + d.Store.Questions(Desk.Sf)[0].Answer);
                    }
                }
                finally { here.CurrentCulture = was; }
            });
            Case("the times of a row and of a conversation", (d, ok) =>
            {
                Func<double, string> ago = s => Clock.Ago(Clock.Iso(d.Now.AddSeconds(-s)), d.Now); ok(ago(59) == "now" && ago(360) == "6 min" && ago(7200) == "2 h" && ago(200000).Length > 3, "age");
                ok(Clock.Date("2027-01-15T08:00:00.250Z") == d.Now.AddMilliseconds(250) && Clock.Date("2027-01-15T09:00:00+01:00") == d.Now && Clock.Date("soon") == null && Clock.Date(null) == null, "forms");
            });
        }

        // ---- the links of the AIs: AgentLinksTests of the Mac ----
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetConsoleWindow();

        /// <summary>This program in the place of an AI: TelicTests.exe --bot MODE ARGUMENTS. No real AI starts in a test.</summary>
        static int Bot(string[] args)
        {
            string last = args[args.Length - 1];
            switch (args[1])
            {
                case "good":      // what a good AI does: it finds the file and the word in the task, and writes the word
                    var m = System.Text.RegularExpressions.Regex.Match(last, @"Write the file (.*) with only this text: (telic-[a-z0-9]+)");
                    File.WriteAllText(m.Groups[1].Value, m.Groups[2].Value); return 0;
                case "says": Console.WriteLine(last + "\nPlease sign in"); return 1;      // it says the word, and does not write it
                case "echo": File.WriteAllText(args[2], Json.Write(Json.Dict("args", args.Skip(3).ToList(), "window", GetConsoleWindow() != IntPtr.Zero, "input", Console.In.ReadToEnd()))); return 0;
                case "tree":      // a child that would live on when only this process ends
                    using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Me, "--bot sleep x") { UseShellExecute = false })) File.WriteAllText(args[2], p.Id.ToString());
                    break;
            }
            System.Threading.Thread.Sleep(30000); return 0;
        }
        static string Me { get { return System.Reflection.Assembly.GetExecutingAssembly().Location; } }

        /// <summary>A folder for the two link files, and a work folder with a space in its name.</summary>
        class LinkDir : IDisposable
        {
            public readonly string Dir = TempRoot(), Work;
            public LinkDir() { Directory.CreateDirectory(Dir); Work = Path.Combine(Dir, "work here"); }
            public void Dispose() { try { foreach (var f in Directory.GetFiles(Dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(Dir, true); } catch (Exception) { } }      // git makes its files read-only
            public string At(string name) { return Path.Combine(Dir, name); }
            public void Link(string id, params string[] start) { File.WriteAllText(At("agents.json"), Json.Write(Json.Dict(id, Json.Dict("name", "Bot", "start", start.ToList())))); }
            public AgentLink Bot(params string[] mode) { Link("bot", new[] { Me, "--bot" }.Concat(mode).Concat(new[] { "{brief}" }).ToArray()); return List().Last(); }
            public List<AgentLink> List() { return AgentLinks.List(Dir); }
            public string State(int i) { return AgentLinks.State(List()[i], Dir).ToString(); }
            public string Run(AgentLink a, double limit = 20) { return new AgentLinks.Check().Run(a, Dir, Work, limit); }
            public string Checks { get { return File.Exists(At("agent-checks.json")) ? File.ReadAllText(At("agent-checks.json")) : ""; } }
        }

        static bool Gone(string pidFile)
        {
            for (int i = 0; i < 50; i++) { try { using (var p = System.Diagnostics.Process.GetProcessById(int.Parse(File.ReadAllText(pidFile)))) if (p.HasExited) return true; } catch (ArgumentException) { return true; } System.Threading.Thread.Sleep(100); }
            return false;
        }

        static void Links()
        {
            using (var l = new LinkDir())
            {
                Same("links: three AIs always", string.Join(",", l.List().Select(a => a.Id).ToArray()), "claude,codex,gemini");
                File.WriteAllText(l.At("agents.json"), @"{""gemini"": {""name"": ""Gemini"", ""start"": [""C:\\ai\\agy.exe"", ""-p"", ""{brief}""]}, ""my-bot"": {""name"": ""My bot"", ""start"": [""\\\\server\\ai\\bot.exe"", ""{brief}""]}, ""claude"": {""name"": ""Fake"", ""start"": [""C:\\x.exe"", ""{brief}""]},
                    ""rel"": {""start"": [""bot.exe"", ""{brief}""]}, ""drive"": {""start"": [""C:bot.exe"", ""{brief}""]}, ""unix"": {""start"": [""/opt/bot"", ""{brief}""]}, ""nobrief"": {""start"": [""C:\\x.exe"", ""-p""]}, ""number"": {""start"": [""C:\\x.exe"", 1, ""{brief}""]}, ""Bad Id"": {""start"": [""C:\\x.exe"", ""{brief}""]}}");
                var a4 = l.List();
                Same("links: a bad entry does not show, and an AI needs a full Windows path", string.Join(",", a4.Select(a => a.Id).ToArray()), "claude,codex,gemini,my-bot");
                Check("links: nobody takes the place of Claude", a4[0].Name == "Claude" && a4[0].Start.Count == 0 && a4[2].Start.Count == 3);
                Same("links: the states before a check", string.Join(",", Enumerable.Range(0, 4).Select(i => l.State(i)).ToArray()), "New,None,New,New");
                Check("links: who gets the notes", a4[1].Company == "OpenAI" && a4[2].Company == "Google" && a4[3].Company == "My bot");
                File.WriteAllText(l.At("agents.json"), "{broken"); Same("links: a damaged file gives the three AIs", l.List().Count, 3);
            }
            using (var l = new LinkDir())
            {
                // The text is JSON.stringify(start), as a Telic page writes it and as start_of in mcp/other_ai.py compares it: every byte counts.
                l.Link("gemini", "C:\\Tools & Co\\Caf\u00e9\\agy.exe", "-p", "say \"<{brief}>\"", "it's");
                Same("links: the command has every byte of JSON.stringify", l.List()[2].Command, "[\"C:\\\\Tools & Co\\\\Caf\u00e9\\\\agy.exe\",\"-p\",\"say \\\"<{brief}>\\\"\",\"it's\"]");
                l.Link("gemini", "C:\\ai\\agy.exe", "-p", "{brief}");
                File.WriteAllText(l.At("agent-checks.json"), @"{""gemini"": {""at"": 1798120000000, ""cmd"": ""[\""C:\\\\ai\\\\agy.exe\"",\""-p\"",\""{brief}\""]""}}");
                Same("links: a check of a page counts here", l.State(2), "Linked " + Clock.Iso(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(1798120000)));
                l.Link("gemini", "C:\\ai\\agy.exe", "{brief}"); Same("links: until the command changes", l.State(2), "New");
            }
            using (var l = new LinkDir())
            {
                foreach (var name in new[] { "bot.cmd", "bot.BAT", "bot.cmd.", "bot.bat " })
                {
                    l.Link("bot", l.At(name), "{brief}"); File.WriteAllText(l.At("bot.cmd"), "echo x > \"%~dp0ran.txt\""); File.WriteAllText(l.At("bot.bat"), "echo x > \"%~dp0ran.txt\"");
                    var b = l.List().Last(); Check("links: '" + name + "' shows with the reason, and it never starts", b.Id == "bot" && l.State(3) == "Failed " + AgentLinks.NotSafe && l.Run(b) == AgentLinks.NotSafe && !File.Exists(l.At("ran.txt")) && l.Checks == "");
                }
                foreach (var start in new[] { new[] { "C:\\Windows\\System32\\cmd.exe", "/c", "exit", "{brief}" }, new[] { "C:/Windows/System32/CMD", "/c", "exit", "{brief}" }, new[] { "C:\\Windows\\System32\\cmd.exe. ", "/c", "exit", "{brief}" }, new[] { Me, "--bot", "C:\\ai\\run.CMD", "{brief}" }, new[] { Me, "--bot", "run.bat. ", "{brief}" } })
                {
                    l.Link("bot", start); var b = l.List().Last();
                    Check("links: '" + string.Join(" ", start.Select(x => x == Me ? "bot.exe" : x).ToArray()) + "' is refused too", l.State(3) == "Failed " + AgentLinks.NotSafe && l.Run(b) == AgentLinks.NotSafe && l.Checks == "");
                }
                foreach (var start in new[] { new[] { "C:\\cmd\\agy.exe", "{brief}" }, new[] { "C:\\ai\\mycmd.exe", "cmd", "{brief}" }, new[] { "C:\\ai\\agy.exe", "--no.cmd-file", "{brief}" } })
                {
                    l.Link("bot", start); Same("links: '" + string.Join(" ", start) + "' is not refused", l.State(3), "New");
                }
            }
            using (var l = new LinkDir())
            {
                string bad = "a \"quoted\" word\nand a new line, C:\\folder\\"; var sent = new[] { bad, "", "C:\\end\\", "\\\\\"x\\\"", "plain", "%PATH% & <y> | ^z", "Caf\u00e9", "tab\tend \\\\" };
                using (var r = new DirectRun(Me, new[] { "--bot", "echo", l.At("args.json") }.Concat(sent), l.Dir, l.At("log.txt"))) Check("start: the small program ends", r.Wait(20000));
                var got = Json.Obj(Json.Parse(File.ReadAllText(l.At("args.json"))));
                Same("start: quotes, a backslash at the end and a new line come back equal", string.Join("|", Json.Arr(got["args"]).Cast<string>().ToArray()), string.Join("|", sent));
                Check("start: no console window, and an empty input", (bool)got["window"] == false && Json.Str(got, "input") == "");
            }
            using (var l = new LinkDir())
            {
                File.WriteAllText(l.At("agent-checks.json"), @"{""gemini"": {""at"": 1, ""cmd"": ""x""}}");
                Same("check: the word in the file proves the link", l.Run(l.Bot("good")), ""); Check("check: linked, with the time of now", l.State(3).StartsWith("Linked " + DateTime.UtcNow.Year));
                Check("check: the results of the other AIs stay", l.Checks.Contains("gemini") && l.Checks.Contains("bot"));
                string why = l.Run(l.Bot("says")); Check("check: a word that it only says proves nothing", why != null && why.EndsWith("Please sign in") && why.Length <= 200 && l.State(3) == "Failed " + why);
                l.Link("bot", l.At("gone.exe"), "{brief}"); why = l.Run(l.List().Last()); Check("check: a program that is not there gives the reason", why.Length > 0 && l.State(3) == "Failed " + why);
            }
            using (var l = new LinkDir())
            {
                Same("check: a slow AI ends", l.Run(l.Bot("tree", l.At("pid.txt")), 2), "It did not answer in time."); Check("check: its child ends too", Gone(l.At("pid.txt")));
                File.Delete(l.At("agent-checks.json")); File.Delete(l.At("pid.txt"));
                var c = new AgentLinks.Check(); var t = new System.Threading.Thread(() => { for (int i = 0; i < 100 && !File.Exists(l.At("pid.txt")); i++) System.Threading.Thread.Sleep(100); System.Threading.Thread.Sleep(200); c.Stop(); }); t.Start();
                Check("check: a stop saves nothing", c.Run(l.Bot("tree", l.At("pid.txt")), l.Dir, l.Work, 25) == null && l.Checks == ""); t.Join(); Check("check: a stop ends the child too", Gone(l.At("pid.txt")));
            }
            if (repoRoot.Length > 0)
            {
                string doc = File.ReadAllText(Path.Combine(repoRoot, "docs", "link-an-agent.md")).Replace("\r\n", "\n"); int i = doc.IndexOf("```text\n") + 8;
                Same("links: the instructions are the text of the doc", AgentLinks.Instructions, doc.Substring(i, doc.IndexOf("\n```", i) - i));
            }
            using (var l = new LinkDir())
            {
                string p = l.At("project"), sub = Path.Combine(p, "sub"); Directory.CreateDirectory(sub);
                Check("folder: no git project is refused", AgentLinks.FolderProblem(p) != null && AgentLinks.FolderProblem(l.At("gone")) != null);
                AgentLinks.Git(p, "init", "-q"); File.WriteAllText(Path.Combine(sub, "a.txt"), "x");
                Check("folder: a project with no commit is refused", (AgentLinks.FolderProblem(p) ?? "").Contains("no files in a git commit"));
                AgentLinks.Git(p, "add", "-A"); AgentLinks.Git(p, "-c", "user.name=t", "-c", "user.email=t@t", "-c", "commit.gpgsign=false", "commit", "-qm", "one");
                Same("folder: the top of a project with a commit is good", AgentLinks.FolderProblem(p) ?? "", ""); Same("folder: also with a backslash at the end", AgentLinks.FolderProblem(p + "\\") ?? "", "");
                Check("folder: a part of it, its .git folder, and the folder that holds it are refused", AgentLinks.FolderProblem(sub) != null && AgentLinks.FolderProblem(Path.Combine(p, ".git")) != null && AgentLinks.FolderProblem(l.Dir) != null);
                AgentLinks.Git(p, "config", "filter.lfs.clean", "git-lfs clean -- %f"); AgentLinks.Git(p, "config", "filter.lfs.process", "git-lfs filter-process"); Same("folder: Git LFS is fine", AgentLinks.FolderProblem(p) ?? "", "");
                AgentLinks.Git(p, "config", "filter.own.smudge", "./tool.sh"); Same("folder: a git filter of its own is refused", AgentLinks.FolderProblem(p), "The git settings for project have a filter (filter.own.smudge), so another AI cannot get a safe copy of it.");
                AgentLinks.Git(p, "config", "--unset", "filter.own.smudge");
                string path = Environment.GetEnvironmentVariable("PATH");
                try { Environment.SetEnvironmentVariable("PATH", l.Dir); Check("folder: it says so when git is missing", (AgentLinks.FolderProblem(p) ?? "").StartsWith("Git is not on this computer"));
                    Same("check: no Claude at all", AgentLinks.Check.NoClaude(), "Claude Code is not on this computer. Get it from Anthropic, then check again.");
                    File.WriteAllText(l.At("claude.cmd"), ""); Same("check: a Claude from npm is a .cmd file", AgentLinks.Check.NoClaude(), "Claude Code is here as a .cmd file, and Telic needs its .exe file. Install the native version from Anthropic, then check again.");
                    File.Copy(Me, l.At("git.exe")); AgentLinks.GitLimit = 3000; var clock = System.Diagnostics.Stopwatch.StartNew();
                    Same("folder: a git that gives no answer ends, with the reason", AgentLinks.FolderProblem(p), "project did not answer in time. Look at its drive or the network, then choose the folder again.");
                    Check("folder: it waits for one git command only, and that git and its child are gone", clock.ElapsedMilliseconds < 8000 && Gone(l.At("pid.txt")));
                } finally { Environment.SetEnvironmentVariable("PATH", path); AgentLinks.GitLimit = 10000; }
            }
        }

        static void OtherAi()
        {
            Case("a change of the AI rings for the notes that no worker took", (d, ok) =>
            {
                var n = d.Sent(); ok(d.Book.Unheard.Count == 0, "a worker has it");
                var m = d.Note("Another one"); d.Add(m); ok(d.Book.Unheard.Count == 0, "it is not sent"); d.Send(); ok(d.Book.Unheard.SequenceEqual(new[] { Desk.Sf }), "sent, and nobody took it");
                d.Book.Delete(d.Keys(m), d.Now); ok(d.Book.Unheard.Count == 0, "deleted"); d.Book.UndoLast(); ok(d.Book.Unheard.Count == 1, "undone");
                d.Write(d.Store.CollectedPath(Desk.Sf), "{broken"); ok(d.Book.Unheard.Count == 0, "a damaged file: it can be any note");
            });
            Case("a request and its messages name the AI that has it", (d, ok) =>
            {
                Dictionary<string, object> n = d.Sent(), m = d.Sent("Another one"); string f = d.Store.OtherPath(Desk.Sf); ok(d.At(n).Ai == "claude", "Claude");
                d.Write(f, Json.Dict(Desk.Id(n), Json.Dict("agent", "gemini", "todo", "run"))); d.Look(); d.Says(n, "Done in a copy", by: "gemini"); ok(d.At(n).Ai == "gemini" && d.At(m).Ai == "claude", "Gemini");
                d.Write(f, "{broken"); d.Look(); ok(d.At(n).Ai == "gemini", "a damaged file keeps what was read");
                d.Write(f, Json.Dict(Desk.Id(n), Json.Dict("agent", "gemini", "todo", "", "claude", true))); d.Wait(1); d.Says(n, "I checked it"); ok(d.At(n).Ai == "claude", "Claude checks it now");
                ok(string.Join(",", d.Book.Talk(d.At(n), d.Now).Where(l => l.Who == TalkLine.Kind.Agent).Select(l => l.By).ToArray()) == "gemini,claude", "who wrote each message");
                ok(AgentLinks.Named("gemini").Name == "Gemini" && AgentLinks.Named("gone-bot").Name == "gone-bot", "a link that is gone");
            });
            Case("an answer on the card of another AI rings it, and so does Undo of a delete", (d, ok) =>
            {
                var n = d.Sent(); string f = d.Store.OtherPath(Desk.Sf); d.Rings(); Action ask = () => { d.Asks(Desk.Id(n), "Put it in?"); };
                ask(); d.Book.Choose(d.At(n), d.Book.Question(d.At(n)), "A", d.Now); ok(d.Rings() == "", "Claude's own process waits for it");
                ask(); d.Book.Reply(d.Key(n), "A", "q-1", d.Now); ok(d.Rings() == "", "the same for typed words"); d.Book.Delete(d.Keys(n), d.Now); d.Book.UndoLast(); ok(d.Rings() == "", "Claude has it still");
                d.Write(f, Json.Dict(Desk.Id(n), Json.Dict("agent", "gemini", "todo", ""))); d.Look();
                ask(); d.Book.Choose(d.At(n), d.Book.Question(d.At(n)), "A", d.Now); ok(d.Rings() == Desk.Sf, "a choice"); ask(); d.Book.Reply(d.Key(n), "A", "q-1", d.Now); ok(d.Rings() == Desk.Sf, "typed words");
                d.Book.Delete(d.Keys(n), d.Now); d.Rings(); d.Book.UndoLast(); ok(d.Rings() == Desk.Sf, "undo");
            });
            Case("work of another AI that stopped in the middle rings", (d, ok) =>
            {
                var n = d.Sent(); string f = d.Store.OtherPath(Desk.Sf); ok(d.Book.Stalled.Count == 0, "no other AI");
                d.Write(f, Json.Dict(Desk.Id(n), Json.Dict("agent", "gemini", "todo", ""))); ok(d.Book.Stalled.Count == 0, "it waits for the person");
                d.Write(f, Json.Dict(Desk.Id(n), Json.Dict("agent", "gemini", "todo", "put"))); ok(d.Book.Stalled.SequenceEqual(new[] { Desk.Sf }), "something is not done");
                d.Write(f, "{broken"); ok(d.Book.Stalled.Count == 0, "a damaged file");
            });
        }

        static void OlderVersion()
        {
            Case("the files of the version before load with nothing lost", (d, ok) =>
            {
                var s = d.Store; var notes = Enumerable.Range(0, 40).Select(i => { var n = d.Note("n" + i, i - 100); n["status"] = "sent"; return n; }).ToList();
                s.SaveSent(Desk.Sf, notes); s.SaveQueue(Desk.Sf, new List<Dictionary<string, object>> { d.Note("waits") });
                // 0 to 34 are done, except 3. The person closed the card of 20, and not the card of 21.
                d.Write(s.LedgerPath(Desk.Sf), "## Rows\n| # | R | S | W |\n|---|---|---|---|\n" + string.Join("\n", notes.Where((n, i) => i < 35 && i != 3).Select(n => "| " + Desk.Id(n) + " | x | DONE | |").ToArray()) + "\n");
                d.Write(s.ThreadPath(Desk.Sf, Desk.Id(notes[1])), "{\"messages\":[{\"id\":\"a1\",\"from\":\"agent\",\"text\":\"old words\",\"at\":\"2026-12-01T10:00:00Z\"}]}");
                s.SaveAppState(new List<string> { "d:" + d.Key(notes[20]), "m:" + d.Key(notes[1]) + "/a1" }); string before = File.ReadAllText(s.NotesPath(Desk.Sf));
                var b = d.Again(); ok(b.Requests.Count == 41, "41, no limit"); var by = b.Requests.ToDictionary(r => r.Text);
                ok(by["n1"].Cleared && by["n1"].Unread == 0, "below the newest 30"); ok(string.Join(",", b.Talk(by["n1"], d.Now).Select(l => l.Text).ToArray()) == "n1,old words,Done", "its talk");
                ok(by["n3"].State == RequestState.Working && !by["n3"].Cleared, "not finished: it stays");
                ok(by["n20"].State == RequestState.Done && by["n21"].State == RequestState.Done && by["n39"].State == RequestState.Working && by["waits"].State == RequestState.Waiting, "states");
                ok(File.ReadAllText(s.NotesPath(Desk.Sf)) == before, "notes.json is not touched"); int cleared = b.Requests.Count(r => r.Cleared);
                // The first look is on disk: later notes do not move the line between shown and not shown.
                s.SaveSent(Desk.Sf, notes.Concat(Enumerable.Range(0, 10).Select(i => { var n = d.Note("new" + i); n["status"] = "sent"; return n; })).ToList()); ok(d.Again().Requests.Count(r => r.Cleared) == cleared, "the line stays");
                b.Tidy(d.Now, new string[0]); ok(b.Find(by["n20"].Id).Cleared && !b.Find(by["n21"].Id).Cleared, "only the one whose card was closed");
            });
        }
    }
}
