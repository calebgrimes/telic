using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Telic
{
    static class Program
    {
        const string Usage =
            "Telic Desktop (Windows)\n" +
            "  TelicDesktop.exe                       run the overlay (the Point key turns point mode on and off)\n" +
            "  TelicDesktop.exe --settings            run the overlay and open the Settings window at once\n" +
            "  TelicDesktop.exe --write-sample <dir>  write one note through the store code into <dir>, then exit\n" +
            "  TelicDesktop.exe --pick X,Y            print the part at a screen pixel as JSON (read only), then exit\n" +
            "  TelicDesktop.exe --shot-test <dir>     run the scripted look: cards, hover zoom, drag, Requests, Settings; pictures go to <dir>\n" +
            "  TelicDesktop.exe --panels-png <dir>    draw every panel in the light and the dark look, one PNG each, then exit\n" +
            "  TelicDesktop.exe --requests-check [--break]  press the keys of the real Requests panel on a made-up store, off the screen; --break must fail\n" +
            "  TelicDesktop.exe --version             print the version\n" +
            "Test variables: TELIC_DESKTOP_DIR (the store folder), TELIC_NO_WAKE=1 (no worker ring, no dialog), TELIC_KIT.";

        /// <summary>The Mac version that this build matches. It can be lower than the plugin version.</summary>
        public const string Version = "0.30.18";

        [STAThread]
        static int Main(string[] args)
        {
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch (Exception) { }
            if (args.Length > 0 && (args[0] == "--help" || args[0] == "-h")) { Console.WriteLine(Usage); return 0; }
            if (args.Length == 1 && args[0] == "--version") { Console.WriteLine("Telic Desktop (Windows) " + Version); return 0; }
            if (args.Length >= 2 && args[0] == "--write-sample") return WriteSample(args[1]);
            if (args.Length >= 2 && args[0] == "--pick") return Pick(args[1]);
            if (args.Length == 2 && args[0] == "--panels-png")
            {
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                return new Controller(new Store(Path.Combine(Path.GetTempPath(), "telic-panels-" + Guid.NewGuid().ToString("N").Substring(0, 8)))).PanelsPng(args[1]);
            }
            if (args.Length >= 1 && args[0] == "--requests-check")
            {
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                return RequestsCheck.Run(args.Length > 1 && args[1] == "--break");
            }
            bool openSettings = args.Length == 1 && args[0] == "--settings";
            string shotDir = args.Length == 2 && args[0] == "--shot-test" ? args[1] : null;
            if (args.Length > 0 && !openSettings && shotDir == null) { Console.Error.WriteLine("\u2716 unknown switch " + args[0] + "\n" + Usage); return 2; }

            bool created;
            using (var mutex = new Mutex(true, "Local\\TelicDesktopOverlay", out created))
            {
                if (!created)
                {
                    Console.Error.WriteLine("\u2716 Telic Desktop already runs.");
                    if (Environment.GetEnvironmentVariable("TELIC_NO_WAKE") != "1") MessageBox.Show("\u2716 Telic Desktop already runs. Look for its icon in the tray.", "Telic Desktop");
                    return 4;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var c = new Controller(new Store(Store.DefaultRoot()));
                c.OpenSettingsAtStart = openSettings; c.ShotTestDir = shotDir;
                int rc = c.Start();
                if (rc != 0) return rc;
                Application.Run();
                return 0;
            }
        }

        /// <summary>One real note, written by the same store code the app uses (queue.json, then .kit/notes.json).</summary>
        static int WriteSample(string dir)
        {
            try
            {
                var store = new Store(dir);
                // A 2-display layout: the primary at 150 percent, a second monitor to the right at 100 percent.
                var displays = new List<Display> { new Display(0, new Rect(0, 0, 2560, 1440), 1.5), new Display(1, new Rect(2560, -360, 1920, 1080), 1.0) };
                var f = new Facts();
                f.Exe = "notepad.exe"; f.App = "Notepad"; f.Window = "Untitled - Notepad"; f.Role = "Button"; f.Name = "Save";
                f.Steps = new List<Step> { new Step("Window", 0, "Untitled - Notepad"), new Step("Group", 2), new Step("Button", 1, "Save") };
                f.Px = new Rect(2600, -300, 120, 48); f.Text = "Save";
                var part = PartBuilder.Make(f, displays, new Routes());
                var note = Json.Dict("id", Limits.NewId(), "text", "Why does this button do nothing when the file is empty?",
                    "parts", new List<object> { part }, "created", Limits.Now(), "status", "waiting");
                var problems = Limits.Problems(note);
                if (problems.Count > 0) { Console.Error.WriteLine("\u2716 " + problems[0]); return 1; }
                string surface = (string)part["surface"];
                store.SaveQueue(surface, new List<Dictionary<string, object>> { note });
                var bad = new List<string>();
                int sent = store.Send(surface, bad);
                if (sent != 1) { Console.Error.WriteLine("\u2716 not sent: " + string.Join("; ", bad.ToArray())); return 1; }
                Console.WriteLine("\u2714 wrote " + store.NotesPath(surface));
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine("\u2716 " + ex.Message); return 1; }
        }

        static int Pick(string xy)
        {
            var p = xy.Split(',');
            int x, y;
            if (p.Length != 2 || !int.TryParse(p[0], out x) || !int.TryParse(p[1], out y)) { Console.Error.WriteLine("\u2716 use --pick X,Y (screen pixels)"); return 2; }
            var part = Controller.HeadlessPart(new Store(Store.DefaultRoot()), x, y);
            if (part == null) { Console.Error.WriteLine("\u2716 no part at " + xy); return 1; }
            Console.WriteLine(Json.Write(part));
            return 0;
        }
    }
}
