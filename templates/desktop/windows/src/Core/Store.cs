using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Telic
{
    public class LedgerRow { public string Id, Status, Summary; }
    public class Question { public string Id, Text, Point; public List<string> Choices = new List<string>(); }
    public class ThreadMessage { public string Id, From, Text, At; }

    /// <summary>
    /// All the files of the desktop overlay. Everything sits under one folder (default %USERPROFILE%\.config\telic\desktop).
    /// The overlay writes queue.json, .kit/notes.json, the person's thread messages, answers and app-state.json.
    /// The MCP server writes collected.json, pickup.json, changes.md, the agent's thread messages, ask files and whats-new.json.
    /// </summary>
    public class Store
    {
        public readonly string Root;
        public Store(string root) { Root = root; }

        public static string DefaultRoot()
        {
            string e = Environment.GetEnvironmentVariable("TELIC_DESKTOP_DIR");
            if (!string.IsNullOrEmpty(e)) return e;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "telic", "desktop");
        }

        public string SettingsPath { get { return Path.Combine(Root, "settings.json"); } }
        public string RoutesPath { get { return Path.Combine(Root, "routes.json"); } }
        public string AppStatePath { get { return Path.Combine(Root, "app-state.json"); } }
        public string Dir(string surface) { return Path.Combine(Root, "surfaces", surface); }
        public string QueuePath(string surface) { return Path.Combine(Dir(surface), "queue.json"); }
        public string NotesPath(string surface) { return Path.Combine(Dir(surface), ".kit", "notes.json"); }
        public string LedgerPath(string surface) { return Path.Combine(Dir(surface), "changes.md"); }
        public string ThreadPath(string surface, string note) { return Path.Combine(Dir(surface), ".kit", "threads", note + ".json"); }
        public string AskDir(string surface) { return Path.Combine(Dir(surface), "ask"); }
        public string ShotPath(string surface, string name) { return Path.Combine(Dir(surface), "shots", name); }

        /// <summary>A temp file in the same folder, then a rename: a reader never sees half a file.</summary>
        public static void WriteAtomic(string path, string text) { WriteAtomicBytes(path, Limits.Bytes(text)); }

        public static void WriteAtomicBytes(string path, byte[] data)
        {
            string dir = Path.GetDirectoryName(path);
            Directory.CreateDirectory(dir);
            string tmp = Path.Combine(dir, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
            try
            {
                File.WriteAllBytes(tmp, data);
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
            }
            catch (Exception)
            {
                try { File.Delete(tmp); } catch (Exception) { }
                throw;
            }
        }

        /// <summary>A JSON object file for a change that keeps its other keys. A missing or empty file gives an empty object. A damaged file throws.</summary>
        public static Dictionary<string, object> ReadObject(string path)
        {
            if (!File.Exists(path)) return new Dictionary<string, object>();
            string t = File.ReadAllText(path, Encoding.UTF8);
            if (t.Trim().Length == 0) return new Dictionary<string, object>();
            var o = Json.Obj(Json.Parse(t));
            if (o == null) throw new InvalidDataException(path + " is not a JSON object. It was not changed.");
            return o;
        }

        static string ReadText(string path)
        {
            try { return File.ReadAllText(path, Encoding.UTF8); } catch (Exception) { return null; }
        }

        /// <summary>The surface folders that exist.</summary>
        public List<string> Surfaces()
        {
            var l = new List<string>();
            string d = Path.Combine(Root, "surfaces");
            if (Directory.Exists(d))
                foreach (var s in Directory.GetDirectories(d))
                {
                    string n = Path.GetFileName(s);
                    if (!n.StartsWith(".")) l.Add(n);
                }
            l.Sort(StringComparer.Ordinal);
            return l;
        }

        static List<Dictionary<string, object>> NotesOf(string text)
        {
            var o = new List<Dictionary<string, object>>();
            var env = Json.Obj(Json.Parse(text ?? ""));
            var arr = env != null && env.ContainsKey("notes") ? Json.Arr(env["notes"]) : null;
            if (arr != null) foreach (var n in arr) { var d = Json.Obj(n); if (d != null) o.Add(d); }
            return o;
        }

        static string Envelope(string surface, List<Dictionary<string, object>> notes)
        {
            return Json.Write(Json.Dict("surface", surface, "updated", Limits.Now(), "notes", notes));
        }

        /// <summary>The queue: notes that wait for the debounce. Private to the overlay (the server never reads it).</summary>
        public List<Dictionary<string, object>> Queue(string surface) { return NotesOf(ReadText(QueuePath(surface))); }
        public void SaveQueue(string surface, List<Dictionary<string, object>> notes) { WriteAtomic(QueuePath(surface), Envelope(surface, notes)); }

        /// <summary>The sent notes (what the server collects).</summary>
        public List<Dictionary<string, object>> Sent(string surface) { return NotesOf(ReadText(NotesPath(surface))); }

        /// <summary>
        /// Move the queue into notes.json as sent notes. Notes with a problem stay in the queue; the reasons come back.
        /// </summary>
        public int Send(string surface, List<string> problems)
        {
            var q = Queue(surface);
            var good = new List<Dictionary<string, object>>(); var bad = new List<Dictionary<string, object>>();
            foreach (var n in q)
            {
                var p = Limits.Problems(n);
                if (p.Count == 0) { n["status"] = "sent"; good.Add(n); } else { bad.Add(n); problems.AddRange(p); }
            }
            if (good.Count > 0)
            {
                var have = Sent(surface);
                var known = new HashSet<string>();
                foreach (var n in have) known.Add(Json.Str(n, "id"));
                var all = new List<Dictionary<string, object>>(have);
                foreach (var n in good) if (!known.Contains(Json.Str(n, "id"))) all.Add(n);   // the same id twice is the same note
                WriteAtomic(NotesPath(surface), Envelope(surface, all));
            }
            SaveQueue(surface, bad);
            return good.Count;
        }

        // The ledger (changes.md): the server owns it. Rows: | id | request | status | where |
        public Dictionary<string, LedgerRow> Ledger(string surface)
        {
            string t = ReadText(LedgerPath(surface));
            return t == null ? new Dictionary<string, LedgerRow>() : ParseLedger(t);
        }

        public static Dictionary<string, LedgerRow> ParseLedger(string text)
        {
            var rows = new Dictionary<string, LedgerRow>();
            bool on = false;
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (Regex.IsMatch(line, @"^##\s+Rows", RegexOptions.IgnoreCase)) { on = true; continue; }
                if (on && line.StartsWith("## ")) break;
                string tl = line.Trim();
                if (!on || !tl.StartsWith("|")) continue;
                var c = new List<string>();
                foreach (var x in tl.Split('|')) c.Add(x.Trim());
                if (c.Count > 0 && c[0] == "") c.RemoveAt(0);
                if (c.Count > 0 && c[c.Count - 1] == "") c.RemoveAt(c.Count - 1);
                if (c.Count < 3 || c[0] == "#") continue;
                bool alnum = false;
                foreach (char ch in c[0]) if (char.IsLetterOrDigit(ch)) { alnum = true; break; }
                if (!alnum) continue;
                rows[c[0]] = new LedgerRow { Id = c[0], Status = c[2], Summary = c.Count > 3 ? c[3] : "" };
            }
            return rows;
        }

        /// <summary>The word of a note's state: WAIT (in the queue), SENT, WORKING, DONE, or DROPPED.</summary>
        public static string StateWord(bool queued, LedgerRow row)
        {
            if (queued) return "WAIT";
            if (row == null) return "SENT";
            string s = row.Status.ToUpperInvariant();
            if (s.StartsWith("DONE")) return "DONE";
            if (s.StartsWith("DROPPED")) return "DROPPED";
            if (s.StartsWith("WORKING") || s.StartsWith("NEEDS") || s.StartsWith("BLOCKED")) return "WORKING";
            return "SENT";
        }

        // Threads: {"note": id, "messages": [{id, from, text, at}]}. The person writes the "person" messages.
        public List<ThreadMessage> Thread(string surface, string note)
        {
            var o = new List<ThreadMessage>();
            var d = Json.Obj(Json.Parse(ReadText(ThreadPath(surface, note)) ?? ""));
            var ms = d != null && d.ContainsKey("messages") ? Json.Arr(d["messages"]) : null;
            if (ms != null)
                foreach (var m in ms)
                {
                    string id = Json.Str(m, "id"), f = Json.Str(m, "from"), t = Json.Str(m, "text");
                    if (id != null && f != null && t != null) o.Add(new ThreadMessage { Id = id, From = f, Text = t, At = Json.Str(m, "at") ?? "" });
                }
            return o;
        }

        /// <summary>Add one person message. The file is read again right before the write, so the worker's message is kept.</summary>
        public void AddPersonMessage(string surface, string note, string text)
        {
            string t = Limits.Trim(text, Limits.ThreadChars);
            if (t.Length == 0) throw new InvalidOperationException("The reply has no words.");
            string path = ThreadPath(surface, note);
            var msgs = new List<object>();
            if (File.Exists(path))
            {
                var d = Json.Obj(Json.Parse(ReadText(path) ?? ""));
                var ms = d != null && d.ContainsKey("messages") ? Json.Arr(d["messages"]) : null;
                if (ms == null) throw new InvalidOperationException("The thread file is damaged. Nothing was written.");
                msgs.AddRange(ms);
            }
            msgs.Add(Json.Dict("id", "p" + Guid.NewGuid().ToString("N").Substring(0, 8), "from", "person", "text", t, "at", Limits.Now()));
            if (msgs.Count > 200) msgs = msgs.GetRange(msgs.Count - 200, 200);
            WriteAtomic(path, Json.Write(Json.Dict("note", note, "messages", msgs)));
        }

        // Questions: ask/<id>.json in the ask.py form. The server writes them; the overlay adds answer and answeredAt.
        public List<Question> OpenQuestions(string surface)
        {
            var o = new List<Question>();
            string dir = AskDir(surface);
            if (!Directory.Exists(dir)) return o;
            var files = new List<string>(Directory.GetFiles(dir, "*.json"));
            files.Sort(StringComparer.Ordinal);
            foreach (var f in files)
            {
                var d = Json.Obj(Json.Parse(ReadText(f) ?? ""));
                if (d == null || d.ContainsKey("answer")) continue;
                string id = Json.Str(d, "id"), text = Json.Str(d, "text");
                if (id == null || text == null) continue;
                var q = new Question { Id = id, Text = text, Point = Json.Str(d, "point") ?? Json.Str(d, "note") };
                var ch = d.ContainsKey("choices") ? Json.Arr(d["choices"]) : null;
                if (ch != null) foreach (var c in ch) if (c is string) q.Choices.Add((string)c);
                o.Add(q);
            }
            return o;
        }

        /// <summary>Write the answer into the question's own file. Other fields stay. The file is read again right before the write.</summary>
        public void Answer(string surface, string id, string text)
        {
            string path = Path.Combine(AskDir(surface), id + ".json");
            string t = text.Trim();
            if (t.Length > 500) t = t.Substring(0, 500);
            if (t.Length == 0) throw new InvalidOperationException("The answer has no words.");
            var d = Json.Obj(Json.Parse(ReadText(path) ?? ""));
            if (d == null) throw new InvalidOperationException("The question file is gone or damaged.");
            d["answer"] = t;
            d["answeredAt"] = Limits.Now();
            WriteAtomic(path, Json.Write(d));
        }

        // The overlay's own memory: which agent messages and DONE stamps the person has seen.
        public List<string> AppState()
        {
            var l = new List<string>();
            var d = Json.Obj(Json.Parse(ReadText(AppStatePath) ?? ""));
            var a = d != null && d.ContainsKey("seen") ? Json.Arr(d["seen"]) : null;
            if (a != null) foreach (var s in a) if (s is string) l.Add((string)s);
            return l;
        }

        public void SaveAppState(List<string> seen)
        {
            if (seen.Count > 2000) seen = seen.GetRange(seen.Count - 2000, 2000);
            WriteAtomic(AppStatePath, Json.Write(Json.Dict("seen", seen)));
        }
    }
}
