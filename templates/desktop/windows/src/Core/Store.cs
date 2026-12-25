using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Telic
{
    public class LedgerRow
    {
        public string Id, Status, Summary;
        /// <summary>The row's own words. After a reply the row still says DONE: only a row that changed is a new result.</summary>
        public string Raw { get { return Status + "|" + Summary; } }
        /// <summary>How the row ended, or null while it is open.</summary>
        public RequestState? End
        {
            get
            {
                string s = Status.ToUpperInvariant();
                return s.StartsWith("DONE") ? RequestState.Done : s.StartsWith("FAIL") ? RequestState.Failed : s.StartsWith("DROPPED") ? RequestState.Dropped : (RequestState?)null;
            }
        }
        public bool Asks { get { string s = Status.ToUpperInvariant(); return s.StartsWith("NEEDS") || s.StartsWith("BLOCKED"); } }
    }
    public class Question { public string Id, Text, Point, Created = "", Answer, AnsweredAt = ""; public List<string> Choices = new List<string>(); }
    public class ThreadMessage { public string Id, From, Text, At, By = "claude"; }      // By: the AI that wrote it
    /// <summary>One entry of .kit/ends.json, which the server's mark_done writes: the time of the last end of a note, and how many there were.</summary>
    public class NoteEnd { public string At; public int Count; }
    /// <summary>The words in a file are not the form that it must have. Another error (no access, a disk fault) can pass.</summary>
    public class DamagedFile : Exception
    {
        public readonly string File;
        public DamagedFile(string path) : base(Path.GetFileName(path) + " is damaged. Nothing was written.") { File = Path.GetFileName(path); }
    }

    /// <summary>
    /// All the files of the desktop overlay. Everything sits under one folder (default %USERPROFILE%\.config\telic\desktop).
    /// The overlay writes queue.json, requests.json, .kit/notes.json, the person's thread messages, answers and app-state.json.
    /// The MCP server writes collected.json, pickup.json, ends.json, changes.md, the agent's thread messages, ask files and whats-new.json.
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
        public string CollectedPath(string surface) { return Path.Combine(Dir(surface), ".kit", "collected.json"); }
        /// <summary>The overlay's own memory of each request (Requests.cs). Private to the overlay, as queue.json is.</summary>
        public string RequestsPath(string surface) { return Path.Combine(Dir(surface), "requests.json"); }
        public string EndsPath(string surface) { return Path.Combine(Dir(surface), ".kit", "ends.json"); }
        /// <summary>The messages of the person that a worker has read: "&lt;note id&gt;/&lt;message id&gt;".</summary>
        public string HeardPath(string surface) { return Path.Combine(Dir(surface), ".kit", "threads", ".seen"); }
        /// <summary>The notes that another AI than Claude has (mcp/other_ai.py).</summary>
        public string OtherPath(string surface) { return Path.Combine(Dir(surface), ".kit", "other.json"); }
        /// <summary>Note id to AI id. A note that Claude checks now is a note of Claude.</summary>
        public Dictionary<string, string> ReadOthers(string surface)
        {
            var o = new Dictionary<string, string>();
            foreach (var kv in ReadJson(OtherPath(surface)) ?? new Dictionary<string, object>())
            {
                string ai = Json.Str(kv.Value, "agent"); object now; if (ai == null) continue;
                if (!Json.Obj(kv.Value).TryGetValue("claude", out now) || !(now is bool) || !(bool)now) o[kv.Key] = ai;
            }
            return o;
        }
        /// <summary>Another AI has something in there that is not done.</summary>
        public bool Waits(string surface)
        {
            var d = Json.Obj(Json.Parse(ReadText(OtherPath(surface)) ?? "")); if (d == null) return false;
            foreach (var j in d.Values) if (!string.IsNullOrEmpty(Json.Str(j, "todo"))) return true;
            return false;
        }
        public string LedgerPath(string surface) { return Path.Combine(Dir(surface), "changes.md"); }
        public string ThreadPath(string surface, string note) { return Path.Combine(Dir(surface), ".kit", "threads", note + ".json"); }
        public string AskDir(string surface) { return Path.Combine(Dir(surface), "ask"); }
        public string ShotPath(string surface, string name) { return Path.Combine(Dir(surface), "shots", name); }

        /// <summary>A temp file in the same folder, then a rename: a reader never sees half a file.</summary>
        public static void WriteAtomic(string path, string text) { WriteAtomicBytes(path, Limits.Bytes(text)); }

        public static void WriteAtomicBytes(string path, byte[] data) { Again(() => WriteOnce(path, data)); }

        /// <summary>Try again, 5 times, 40 ms apart: the server can have the file open for a moment.</summary>
        static void Again(Action f)
        {
            for (int left = 5; ; left--)
                try { f(); return; }
                catch (Exception e)
                {
                    if (left == 0 || !(e is IOException || e is UnauthorizedAccessException)) throw;
                    System.Threading.Thread.Sleep(40);
                }
        }

        static void WriteOnce(string path, byte[] data)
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
            try { return Read(path); } catch (Exception) { return null; }
        }

        /// <summary>The text of a file, or null when there is no file. Any other failure throws: "cannot be read now" is never "empty".
        /// The file is open for a replace too, so a look never stops the write of the server.</summary>
        public static string Read(string path)
        {
            try
            {
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(f, Encoding.UTF8)) return r.ReadToEnd();
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        /// <summary>The JSON object of a file, or null when there is no file. A damaged file throws DamagedFile.</summary>
        public static Dictionary<string, object> ReadJson(string path)
        {
            string t = Read(path);
            if (t == null) return null;
            var o = Json.Obj(Json.Parse(t));
            if (o == null) throw new DamagedFile(path);
            return o;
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

        /// <summary>The notes in a file. No file is no notes; a damaged file throws, so that no one writes over it.</summary>
        public static List<Dictionary<string, object>> Notes(string path)
        {
            var o = new List<Dictionary<string, object>>();
            var env = ReadJson(path);
            if (env == null) return o;
            var arr = env.ContainsKey("notes") ? Json.Arr(env["notes"]) : null;
            if (arr == null) throw new DamagedFile(path);
            foreach (var n in arr) { if (Json.Str(n, "id") == null) throw new DamagedFile(path); o.Add(Json.Obj(n)); }
            return o;
        }

        static List<Dictionary<string, object>> NotesOrNone(string path)
        {
            try { return Notes(path); } catch (Exception) { return new List<Dictionary<string, object>>(); }
        }

        static string Envelope(string surface, List<Dictionary<string, object>> notes)
        {
            return Json.Write(Json.Dict("surface", surface, "updated", Limits.Now(), "notes", notes));
        }

        /// <summary>The queue: notes that wait for the debounce. Private to the overlay (the server never reads it).</summary>
        public List<Dictionary<string, object>> Queue(string surface) { return NotesOrNone(QueuePath(surface)); }
        public void SaveQueue(string surface, List<Dictionary<string, object>> notes) { WriteAtomic(QueuePath(surface), Envelope(surface, notes)); }

        /// <summary>The sent notes (what the server collects). A note with the status "dropped" is one that the person deleted.</summary>
        public List<Dictionary<string, object>> Sent(string surface) { return NotesOrNone(NotesPath(surface)); }
        public void SaveSent(string surface, List<Dictionary<string, object>> notes) { WriteAtomic(NotesPath(surface), Envelope(surface, notes)); }

        /// <summary>Send the whole queue. Returns how many went.</summary>
        public int Send(string surface, List<string> problems) { return Send(surface, null, problems).Count; }

        /// <summary>
        /// Move the queue into notes.json as sent notes. `only`: just these ids; the rest keep waiting in the queue, where no worker looks.
        /// Notes with a problem stay in the queue; the reasons come back. Returns the ids that went.
        /// </summary>
        public List<string> Send(string surface, ICollection<string> only, List<string> problems)
        {
            var q = Notes(QueuePath(surface)); var have = Notes(NotesPath(surface));
            var good = new List<string>(); var stay = new List<Dictionary<string, object>>();
            var known = new HashSet<string>(); foreach (var n in have) known.Add(Json.Str(n, "id"));
            foreach (var n in q)
            {
                string id = Json.Str(n, "id");
                if (only != null && !only.Contains(id)) { stay.Add(n); continue; }
                var p = Limits.Problems(n);
                if (p.Count > 0) { stay.Add(n); problems.AddRange(p); continue; }
                n["status"] = "sent"; good.Add(id);
                if (known.Add(id)) have.Add(n);              // the same id twice is the same note
            }
            if (good.Count > 0) { SaveSent(surface, have); SaveQueue(surface, stay); }
            return good;
        }

        // The ledger (changes.md): the server owns it. Rows: | id | request | status | where |
        public Dictionary<string, LedgerRow> Ledger(string surface)
        {
            try { return ReadLedger(surface); } catch (Exception) { return new Dictionary<string, LedgerRow>(); }
        }
        public Dictionary<string, LedgerRow> ReadLedger(string surface) { return ParseLedger(Read(LedgerPath(surface)) ?? ""); }

        /// <summary>A note that is not in it ended with an older kit, or not at all.</summary>
        public Dictionary<string, NoteEnd> Ends(string surface)
        {
            try { return ReadEnds(surface); } catch (Exception) { return new Dictionary<string, NoteEnd>(); }
        }
        public Dictionary<string, NoteEnd> ReadEnds(string surface)
        {
            var o = new Dictionary<string, NoteEnd>();
            foreach (var kv in ReadJson(EndsPath(surface)) ?? new Dictionary<string, object>())
            {
                string at = Json.Str(kv.Value, "at"); object c = null;
                if (at == null || !Json.Obj(kv.Value).TryGetValue("count", out c) || !(c is int)) throw new DamagedFile(EndsPath(surface));
                o[kv.Key] = new NoteEnd { At = at, Count = (int)c };
            }
            return o;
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
            try { return ReadThread(surface, note); } catch (Exception) { return new List<ThreadMessage>(); }
        }

        /// <summary>No file is no messages. A damaged file throws, so that it is never taken for "no reply".</summary>
        public List<ThreadMessage> ReadThread(string surface, string note)
        {
            var o = new List<ThreadMessage>();
            foreach (var m in RawThread(ThreadPath(surface, note)))
            {
                string id = Json.Str(m, "id"), f = Json.Str(m, "from"), t = Json.Str(m, "text");
                if (id != null && f != null && t != null) o.Add(new ThreadMessage { Id = id, From = f, Text = t, At = Json.Str(m, "at") ?? "", By = Json.Str(m, "by") ?? "claude" });
            }
            return o;
        }

        static List<object> RawThread(string path)
        {
            var d = ReadJson(path);
            if (d == null) return new List<object>();
            var ms = d.ContainsKey("messages") ? Json.Arr(d["messages"]) : null;
            if (ms == null) throw new DamagedFile(path);
            return ms;
        }

        /// <summary>Add one person message. The file is read again right before each try of the write, so the worker's message is kept.</summary>
        public void AddPersonMessage(string surface, string note, string text) { AddPersonMessage(surface, note, text, DateTime.UtcNow); }
        public void AddPersonMessage(string surface, string note, string text, DateTime now)
        {
            string t = text.Trim();
            if (t.Length > Limits.ThreadChars) throw new InvalidOperationException("1,000 characters at most.");
            if (t.Length == 0) throw new InvalidOperationException("The reply has no words.");
            string path = ThreadPath(surface, note);
            var mine = Json.Dict("id", "p" + Guid.NewGuid().ToString("N").Substring(0, 8), "from", "person", "text", t, "at", Clock.Iso(now));
            Again(() =>
            {
                List<object> msgs;
                try { msgs = RawThread(path); } catch (DamagedFile) { throw new InvalidOperationException("The thread file is damaged. Nothing was written."); }
                msgs.Add(mine);
                if (msgs.Count > 200) msgs = msgs.GetRange(msgs.Count - 200, 200);
                WriteOnce(path, Limits.Bytes(Json.Write(Json.Dict("note", note, "messages", msgs))));
            });
        }

        // Questions: ask/<id>.json in the ask.py form. The server writes them; the overlay adds answer and answeredAt.
        public List<Question> OpenQuestions(string surface) { return Questions(surface).FindAll(q => q.Answer == null); }

        /// <summary>Every question, also the answered ones.</summary>
        public List<Question> Questions(string surface)
        {
            var o = new List<Question>();
            string dir = AskDir(surface);
            if (!Directory.Exists(dir)) return o;
            var files = new List<string>(Directory.GetFiles(dir, "*.json"));
            files.Sort(StringComparer.Ordinal);
            foreach (var f in files)
            {
                var d = Json.Obj(Json.Parse(ReadText(f) ?? ""));
                if (d == null) continue;
                string id = Json.Str(d, "id"), text = Json.Str(d, "text");
                if (id == null || text == null) continue;
                var q = new Question { Id = id, Text = text, Point = Json.Str(d, "point") ?? Json.Str(d, "note"), Created = Json.Str(d, "created") ?? "", AnsweredAt = Json.Str(d, "answeredAt") ?? "" };
                if (d.ContainsKey("answer")) q.Answer = Convert.ToString(d["answer"], System.Globalization.CultureInfo.InvariantCulture);
                var ch = d.ContainsKey("choices") ? Json.Arr(d["choices"]) : null;
                if (ch != null) foreach (var c in ch) if (c is string) q.Choices.Add((string)c);
                o.Add(q);
            }
            return o;
        }

        /// <summary>Write the answer into the question's own file. Other fields stay. The file is read again right before the write.</summary>
        public void Answer(string surface, string id, string text) { Answer(surface, id, text, DateTime.UtcNow); }
        public void Answer(string surface, string id, string text, DateTime now)
        {
            string path = Path.Combine(AskDir(surface), id + ".json");
            string t = text.Trim();
            if (t.Length > 500) throw new InvalidOperationException("An answer has 500 characters at most.");
            if (t.Length == 0) throw new InvalidOperationException("The answer has no words.");
            var d = Json.Obj(Json.Parse(ReadText(path) ?? ""));
            if (d == null) throw new InvalidOperationException("The question file is gone or damaged.");
            d["answer"] = t;
            d["answeredAt"] = Clock.Iso(now);
            WriteAtomic(path, Json.Write(d));
        }

        // The overlay's own memory: which agent messages and DONE stamps the person has seen.
        public List<string> AppState()
        {
            string notice;
            try { return ReadAppState(out notice); } catch (Exception) { return new List<string>(); }
        }

        /// <param name="notice">what the panel says until the person closes it (a damaged file that was set aside), or null</param>
        public List<string> ReadAppState(out string notice)
        {
            notice = null;
            var l = new List<string>();
            var d = ReadJson(AppStatePath);
            if (d == null) return l;
            var a = d.ContainsKey("seen") ? Json.Arr(d["seen"]) : null;
            if (a == null) throw new DamagedFile(AppStatePath);
            foreach (var s in a) if (s is string) l.Add((string)s);
            notice = Json.Str(d, "notice");
            return l;
        }

        public void SaveAppState(List<string> seen) { SaveAppState(seen, null); }
        public void SaveAppState(List<string> seen, string notice)
        {
            if (seen.Count > 2000) seen = seen.GetRange(seen.Count - 2000, 2000);
            var d = Json.Dict("seen", seen);
            if (notice != null) d["notice"] = notice;
            WriteAtomic(AppStatePath, Json.Write(d));
        }
    }
}
