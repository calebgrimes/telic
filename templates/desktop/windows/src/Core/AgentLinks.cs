using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Telic
{
    public enum LinkKind { None, New, Linked, Failed }
    /// <summary>The link of one AI: At is the time of a good check, Why the reason of a bad one.</summary>
    public class LinkState
    {
        public LinkKind Kind; public DateTime At; public string Why = "";
        public override string ToString() { return Kind + (Kind == LinkKind.Linked ? " " + Clock.Iso(At) : Kind == LinkKind.Failed ? " " + Why : ""); }
    }

    /// <summary>
    /// The AIs that can work for Telic on this computer. The same two files as the Telic pages (docs/link-an-agent.md):
    /// %USERPROFILE%\.telic\agents.json, which an AI writes to link itself, and agent-checks.json beside it, the results of Check link.
    /// Telic signs nobody in, and it reads no password, key or account. The Mac build has the same rules (AgentLinks.swift).
    /// </summary>
    public class AgentLink
    {
        public string Id, Name, By, Short; public bool Tested; public List<string> Start = new List<string>();
        /// <summary>Who gets what the person sends to this AI.</summary>
        public string Company { get { int i = By.LastIndexOf(" by ", StringComparison.Ordinal); string c = i < 0 ? "you" : By.Substring(i + 4); return c == "you" ? Name : c; } }
        /// <summary>A changed command needs a new check. The text must be the one that the pages write: JSON.stringify(start). The worker compares it.</summary>
        public string Command { get { return Id == "claude" ? "claude" : "[" + string.Join(",", Start.Select(Json.Quote).ToArray()) + "]"; } }
        /// <summary>cmd.exe can run a part of a note as a command, and Windows also uses it for a .cmd or .bat file. Windows drops a dot or a space at the end of the name. The same rule as start_of in mcp/other_ai.py.</summary>
        public bool IsScript { get { return Start.Count > 0 && (Regex.IsMatch(Start[0], @"(^|[\\/])cmd(\.exe)?[. ]*$", RegexOptions.IgnoreCase) || Start.Exists(x => Regex.IsMatch(x, @"\.(cmd|bat)[. ]*$", RegexOptions.IgnoreCase))); } }
    }

    public static class AgentLinks
    {
        public const string NotSafe = "This link starts cmd.exe, or a .cmd or .bat file, and that is not safe. Link its .exe file.";

        static string Home(string variable, params string[] path)
        {
            string e = Environment.GetEnvironmentVariable(variable);
            return !string.IsNullOrEmpty(e) ? e : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Path.Combine(path));
        }
        /// <summary>TELIC_AGENTS_DIR moves the folder, for the tests and the look check.</summary>
        public static string Folder { get { return Home("TELIC_AGENTS_DIR", ".telic"); } }
        static string Work { get { return Path.Combine(Home("TELIC_AI_WORK", "telic", "ai-work"), "desktop"); } }

        public static List<AgentLink> Known()
        {
            return new List<AgentLink>
            {
                new AgentLink { Id = "claude", Name = "Claude", By = "Claude Code by Anthropic", Short = "Cl", Tested = true },
                new AgentLink { Id = "codex", Name = "Codex", By = "Codex by OpenAI", Short = "Cx" },
                new AgentLink { Id = "gemini", Name = "Gemini", By = "Antigravity by Google", Short = "Ge", Tested = true },
            };
        }

        /// <summary>The AI with this id, also when its link is gone.</summary>
        public static AgentLink Named(string id)
        {
            return Known().Find(a => a.Id == id) ?? List(Folder).Find(a => a.Id == id) ?? new AgentLink { Id = id, Name = id, By = "", Short = id.Substring(0, Math.Min(2, id.Length)) };
        }

        static Dictionary<string, object> Object(string path)
        {
            try { return Json.Obj(Json.Parse(Store.Read(path) ?? "")) ?? new Dictionary<string, object>(); } catch (Exception) { return new Dictionary<string, object>(); }
        }

        /// <summary>Claude, Codex and Gemini always, then every other linked AI. A bad entry does not show. An AI needs the full path of its program.</summary>
        public static List<AgentLink> List(string dir)
        {
            var all = Known();
            foreach (var kv in Object(Path.Combine(dir, "agents.json")).OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                var o = Json.Obj(kv.Value); var l = o != null && o.ContainsKey("start") ? Json.Arr(o["start"]) : null;
                if (kv.Key == "claude" || !Regex.IsMatch(kv.Key, @"\A[a-z0-9][a-z0-9-]{0,30}\z") || l == null || l.Count < 2 || !l.All(x => x is string && (string)x != "")) continue;
                var start = l.Cast<string>().ToList();
                if (!Regex.IsMatch(start[0], @"\A([A-Za-z]:[\\/]|\\\\)") || !start.Exists(x => x.Contains("{brief}"))) continue;
                var has = all.Find(a => a.Id == kv.Key); if (has != null) { has.Start = start; continue; }
                string name = Limits.Trim(Json.Str(o, "name"), 30); if (name.Length == 0) name = kv.Key;
                all.Add(new AgentLink { Id = kv.Key, Name = name, By = "Linked by you", Short = name.Substring(0, Math.Min(2, name.Length)), Start = start });
            }
            return all;
        }

        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static LinkState State(AgentLink a, string dir)
        {
            if (a.Id != "claude" && a.Start.Count == 0) return new LinkState();
            if (a.IsScript) return new LinkState { Kind = LinkKind.Failed, Why = NotSafe };
            object c; Object(Path.Combine(dir, "agent-checks.json")).TryGetValue(a.Id, out c);
            if (Json.Str(c, "cmd") != a.Command) return new LinkState { Kind = LinkKind.New };
            string why = Json.Str(c, "why"); if (!string.IsNullOrEmpty(why)) return new LinkState { Kind = LinkKind.Failed, Why = why };
            object at; Json.Obj(c).TryGetValue("at", out at); double ms = 0;
            try { ms = Convert.ToDouble(at, System.Globalization.CultureInfo.InvariantCulture); return new LinkState { Kind = LinkKind.Linked, At = Epoch.AddMilliseconds(ms) }; }
            catch (Exception) { return new LinkState { Kind = LinkKind.Linked, At = Epoch }; }      // no time, or not a number: the check still counts
        }

        /// <summary>The results of the other AIs stay. A file that cannot be read now throws; a damaged one starts again.</summary>
        static void Save(AgentLink a, string why, string dir)
        {
            string f = Path.Combine(dir, "agent-checks.json"); var all = Json.Obj(Json.Parse(Store.Read(f) ?? "")) ?? new Dictionary<string, object>();
            var one = Json.Dict("at", (long)(DateTime.UtcNow - Epoch).TotalMilliseconds, "cmd", a.Command); if (why.Length > 0) one["why"] = Cut(why, false);
            all[a.Id] = one; Store.WriteAtomic(f, Json.Write(all));
        }

        static string Cut(string s, bool end) { return s.Length <= 200 ? s : end ? s.Substring(s.Length - 200) : s.Substring(0, 200); }

        /// <summary>Milliseconds for one git command: the window waits for it, and a dead network drive gives no answer.</summary>
        internal static int GitLimit = 10000;

        /// <summary>What git says, or null when it fails. A TimeoutException when it does not end in time.</summary>
        internal static string Git(string folder, params string[] a)
        {
            var psi = new ProcessStartInfo(DirectRun.OnPath("git.exe") ?? "git.exe", DirectRun.Line(new[] { "-C", folder }.Concat(a)))
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = new UTF8Encoding(false) };
            try
            {
                using (var p = Process.Start(psi))
                {
                    p.ErrorDataReceived += (s, e) => { }; p.BeginErrorReadLine();      // a full pipe would stop git
                    var said = p.StandardOutput.ReadToEndAsync();
                    if (!said.Wait(GitLimit) || !p.WaitForExit(GitLimit)) { EndTree(p.Id); throw new TimeoutException(); }
                    return p.ExitCode == 0 ? said.Result.Trim() : null;
                }
            }
            catch (TimeoutException) { throw; }
            catch (Exception) { return null; }
        }

        /// <summary>git.exe in PATH is a small starter, and the real git is its child: Process.Kill would leave the child.</summary>
        static void EndTree(int id)
        {
            try { using (Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/PID " + id + " /T /F") { UseShellExecute = false, CreateNoWindow = true })) { } } catch (Exception) { }
        }

        public static string FolderName(string folder) { string n = Path.GetFileName(folder.TrimEnd('\\', '/')); return n.Length == 0 ? folder : n; }

        /// <summary>Why another AI cannot get a copy of this folder, or null. The same rule as folder_ok in mcp/other_ai.py: the top of one git project with a commit, and no git filter of its own.</summary>
        public static string FolderProblem(string folder)
        {
            try { return Problem(folder); }
            catch (TimeoutException) { return FolderName(folder) + " did not answer in time. Look at its drive or the network, then choose the folder again."; }
        }

        static string Problem(string folder)
        {
            if (DirectRun.OnPath("git.exe") == null) return "Git is not on this computer, so another AI cannot get a safe copy of a project. Install Git, then choose the folder again.";
            string n = FolderName(folder);
            // At the top of the project the prefix is empty. git compares the folders itself, so a short name or a link in the path is no fault.
            if (Git(folder, "rev-parse", "--is-inside-work-tree", "--show-prefix") != "true") return n + " is not one project with a git history, so another AI cannot get a safe copy of it. Choose another folder.";
            // git runs a filter on the files of the copy, and it can be a file there that the AI changed. Git LFS is fine.
            foreach (var x in (Git(folder, "config", "--get-regexp", @"^filter\..*\.(clean|smudge|process)$") ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = x.IndexOf(' '); if (i < 0 || !x.Substring(i + 1).Trim().StartsWith("git-lfs ", StringComparison.Ordinal)) return "The git settings for " + n + " have a filter (" + x.Split(' ')[0] + "), so another AI cannot get a safe copy of it.";
            }
            return string.IsNullOrEmpty(Git(folder, "ls-tree", "--name-only", "HEAD")) ? n + " has no files in a git commit, so another AI cannot get a safe copy of it. Choose another folder." : null;
        }

        /// <summary>The proof: the same command that does the work gets a word that only this check knows. It runs in an empty folder of its own.</summary>
        public class Check
        {
            readonly object gate = new object(); bool stopped; DirectRun run;

            /// <summary>Nothing is saved after a stop.</summary>
            public void Stop() { lock (gate) { stopped = true; if (run != null) run.Kill(); } }

            public string Run(AgentLink a) { return Run(a, Folder, Work, 180); }

            /// <summary>It blocks: call it off the main thread. The answer is the reason that it failed, "" when the AI is linked, or null after a stop.</summary>
            public string Run(AgentLink a, string dir, string work, double limit)
            {
                if (a.IsScript) return NotSafe;
                string word = "telic-" + Guid.NewGuid().ToString("N").Substring(0, 8), kit = Path.Combine(work, ".kit"), f = Path.Combine(kit, "link-check.txt"), log = Path.Combine(kit, "link-check.log"), why = "";
                try
                {
                    Directory.CreateDirectory(kit); File.WriteAllText(f, "");
                    string brief = "No person can approve a step while you run. Use only your file tools, only on files in " + work + ". Do not run shell commands and do not open files outside that folder: that can end your turn.\n\nThis is a link test from Telic. Write the file " + f + " with only this text: " + word + "\nThe file is there and it is empty. Change no other file. Then stop.";
                    bool claude = a.Id == "claude"; string exe = claude ? ClaudeExe() : a.Start[0];
                    var args = claude
                        ? new[] { "-p", "--model", "haiku", "--tools", "", "--no-session-persistence", "--strict-mcp-config", "--setting-sources", "", "Reply with only this text: " + word }
                        : a.Start.Skip(1).Select(x => x.Replace("{brief}", brief)).ToArray();
                    if (exe == null) why = NoClaude();
                    else
                    {
                        lock (gate) { if (stopped) return null; run = new DirectRun(exe, args, work, log); }
                        bool late = !run.Wait((int)(limit * 1000));
                        if (late) { run.Kill(); run.Wait(5000); }
                        string said = Store.Read(log) ?? "", got = claude ? said : Store.Read(f) ?? "";
                        if (!got.Contains(word)) { string tail = Cut(said.Trim(), true); why = late ? "It did not answer in time." : tail.Length == 0 ? "It gave no answer." : tail; }
                    }
                }
                catch (Exception e) { why = e.Message; }
                finally { lock (gate) { if (run != null) run.Dispose(); run = null; } }
                lock (gate) if (stopped) return null;
                try { Save(a, why, dir); } catch (Exception e) { return "The check was not saved: " + e.Message; }
                return why;
            }

            /// <summary>Why there is no claude.exe. npm puts only a claude.cmd in PATH.</summary>
            internal static string NoClaude()
            {
                return DirectRun.OnPath("claude.cmd") != null ? "Claude Code is here as a .cmd file, and Telic needs its .exe file. Install the native version from Anthropic, then check again."
                    : "Claude Code is not on this computer. Get it from Anthropic, then check again.";
            }

            static string ClaudeExe()
            {
                string own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "claude.exe");
                return DirectRun.OnPath("claude.exe") ?? (File.Exists(own) ? own : null);
            }
        }

        /// <summary>The text of docs/link-an-agent.md. A test compares the two.</summary>
        public static readonly string Instructions = @"Link an AI agent to Telic on this computer. Link yourself, or the AI that the person names.

A person points at a part of a page with Telic and leaves a note. Telic then starts an AI agent with a command, and the agent makes the change. Set up the link, so that Telic can start this AI.

1. Find the command line tool of this AI, and its full path. If it is not installed, or if it is signed out, tell the person what to do and stop. Do not write a password, a key or a token in any file.
2. Find the command that does one task and then ends, with no person there to answer. Read the help text of the tool. Do not guess. The command must be able to change files in the folder where it starts. Do not use an option that skips all permission checks.
   This works for Gemini: [""<full path of agy>"", ""-p"", ""{brief}"", ""--mode"", ""accept-edits""]
   Not tested, for Codex: [""<full path of codex>"", ""exec"", ""--skip-git-repo-check"", ""--sandbox"", ""workspace-write"", ""{brief}""]
3. Open the file ~/.telic/agents.json, or make it. Keep the entries that are there. Add the entry of this AI:
   {""<id>"": {""name"": ""<name of the AI>"", ""start"": [""<full path of the tool>"", ""<option>"", ""{brief}""]}}
   The id has only small letters, digits and hyphens: codex for Codex, gemini for Gemini. Telic puts the task in the place of {brief}. Each option is its own item in the list.
   On Windows, use the .exe file of the tool, never a .cmd or .bat file. Write each backslash in the path two times, and save the file as UTF-8 with no BOM.
4. Test it. Make an empty folder, and run the command there with this task: Write the file test.txt with the word telic. Look at the file, then remove the folder.
5. Tell the person: ""The link is ready. In Telic, open Settings, click the AI at the top, click the name of the new AI, and click Check link.""".Replace("\r\n", "\n");
    }
}
