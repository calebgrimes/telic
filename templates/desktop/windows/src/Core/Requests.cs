using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Telic
{
    using Note = Dictionary<string, object>;

    /// <summary>Where one request is. The same words and rules as the Mac build (Requests.swift) and the Telic pages.</summary>
    public enum RequestState { Waiting, Held, Working, Asks, Answered, Done, Failed, Dropped }

    public static class RequestStates
    {
        /// <summary>Answered is not an end: more work can follow.</summary>
        public static bool Ended(this RequestState s) { return s == RequestState.Done || s == RequestState.Failed || s == RequestState.Dropped; }
        /// <summary>What the Finished tab holds.</summary>
        public static bool Finished(this RequestState s) { return s == RequestState.Answered || s.Ended(); }

        /// <param name="row">the ledger row now</param>
        /// <param name="last">the newest message of the thread</param>
        /// <param name="asked">a question of the worker is open on this request, and no newer result replaced it</param>
        public static RequestState Of(Mark mark, LedgerRow row, ThreadMessage last, bool asked)
        {
            if (asked) return RequestState.Asks;
            if (mark.End != null) return mark.End.Value;
            bool agentLast = last != null && last.From == "agent";
            if (mark.Base != null && row != null && row.Raw == mark.Base && agentLast) return RequestState.Answered;   // a reply that needed only words: the row did not move
            if (row != null && row.Asks && (last == null || last.From != "person")) return RequestState.Asks;
            if (agentLast && last.Text.Trim().EndsWith("?")) return RequestState.Asks;
            return RequestState.Working;
        }
    }

    /// <summary>What the overlay remembers of one sent request (requests.json). All times are ISO 8601.</summary>
    public class Mark
    {
        public string SentAt;
        public RequestState? End;     // Done, Failed or Dropped, once the ledger row said so
        public string EndAt;          // when the overlay saw that; null for a result from before this file
        public string Past;           // when the newest result came; it stays after a reply, so a question from before it stays closed
        public int? Count;            // the count in ends.json at that end, or at a reply: a new count is a new result, also with the same row
        public string Base;           // the row at the time of a reply on a finished request: that same row is not a new result
        public bool Seen;             // the person saw the result
        public bool Shown;            // the card of the result was on the screen: it is no longer news, but not read
        public bool Keep;             // brought back by the person: it does not clear by itself
        public string Cleared;        // when it went to Cleared
        public bool Auto;             // it went there by itself, so a late reply brings it back

        public Mark Copy() { return (Mark)MemberwiseClone(); }

        public bool Same(Mark o)
        {
            return SentAt == o.SentAt && End == o.End && EndAt == o.EndAt && Past == o.Past && Count == o.Count && Base == o.Base
                && Seen == o.Seen && Shown == o.Shown && Keep == o.Keep && Cleared == o.Cleared && Auto == o.Auto;
        }

        public Note ToJson()
        {
            var d = new Note();
            Action<string, string> s = (k, v) => { if (v != null) d[k] = v; };
            Action<string, bool> b = (k, v) => { if (v) d[k] = true; };
            s("sentAt", SentAt); s("end", End == null ? null : End.Value.ToString().ToLowerInvariant()); s("endAt", EndAt); s("past", Past); s("base", Base); s("cleared", Cleared);
            b("seen", Seen); b("shown", Shown); b("keep", Keep); b("auto", Auto);
            if (Count != null) d["count"] = Count.Value;
            return d;
        }

        /// <summary>A value of the wrong kind throws: the file is then damaged.</summary>
        public static Mark FromJson(object o)
        {
            var d = (Note)o; var m = new Mark();
            m.SentAt = Get<string>(d, "sentAt"); m.EndAt = Get<string>(d, "endAt"); m.Past = Get<string>(d, "past"); m.Base = Get<string>(d, "base"); m.Cleared = Get<string>(d, "cleared");
            m.Seen = Get<bool>(d, "seen"); m.Shown = Get<bool>(d, "shown"); m.Keep = Get<bool>(d, "keep"); m.Auto = Get<bool>(d, "auto"); m.Count = Get<int?>(d, "count");
            string end = Get<string>(d, "end");
            if (end != null)
            {
                RequestState e;
                if (!Enum.TryParse(end, true, out e) || !e.Ended()) throw new FormatException("end");
                m.End = e;
            }
            return m;
        }

        internal static T Get<T>(Note d, string key) { object v; return d.TryGetValue(key, out v) && v != null ? (T)v : default(T); }
    }

    /// <summary>One request, as a row of the Requests panel shows it.</summary>
    public class Request
    {
        public readonly string Id;            // "<surface>/<note id>"
        public readonly string Surface;
        public readonly Note Note;
        public readonly RequestState State;
        public readonly bool Cleared;
        public readonly int Unread;           // new replies from the worker
        public readonly bool News;            // a result with no unread reply that was not on the screen yet
        public readonly string Ai;            // the AI that has it

        public Request(string surface, Note note, RequestState state, bool cleared, int unread, bool news, string ai = "claude")
        {
            Ai = ai; Surface = surface; Note = note; State = state; Cleared = cleared; Unread = unread; News = news; Id = surface + "/" + NoteId;
        }

        public string NoteId { get { return Json.Str(Note, "id"); } }
        public string Text { get { return Json.Str(Note, "text") ?? ""; } }
        public string Created { get { return Json.Str(Note, "created") ?? ""; } }
        public bool Queued { get { return State == RequestState.Waiting || State == RequestState.Held; } }
        public string Part { get { return string.Join(", ", RequestBook.PartsOf(Note).Select(p => Json.Str(p, "name") ?? "").ToArray()); } }
        public Note FirstPart { get { return RequestBook.PartsOf(Note).FirstOrDefault(); } }
        public bool Same(Request o)
        {
            return Id == o.Id && ReferenceEquals(Note, o.Note) && State == o.State && Cleared == o.Cleared && Unread == o.Unread && News == o.News && Ai == o.Ai;
        }
    }

    public enum RequestTab { All, Needs, Waiting, Working, Finished, Cleared }

    /// <summary>What the panel shows for one tab and one selection, and what each button acts on.</summary>
    public class RequestList
    {
        public static readonly RequestTab[] Tabs = (RequestTab[])Enum.GetValues(typeof(RequestTab));
        public readonly List<Request> Rows, Picked, Waiting, Finished;
        public readonly Dictionary<RequestTab, int> Counts;

        public static bool Holds(RequestTab t, Request r)
        {
            if (t == RequestTab.Cleared || r.Cleared) return t == RequestTab.Cleared && r.Cleared;
            switch (t)
            {
                case RequestTab.Needs: return r.State == RequestState.Asks || r.Unread > 0 || r.News;
                case RequestTab.Waiting: return r.Queued;
                case RequestTab.Working: return !r.Queued && !r.State.Finished();
                case RequestTab.Finished: return r.State.Finished();
                default: return true;
            }
        }

        public RequestList(IList<Request> all, RequestTab tab, ICollection<string> picked)
        {
            Rows = all.Where(r => Holds(tab, r)).ToList();
            Counts = Tabs.ToDictionary(t => t, t => all.Count(r => Holds(t, r)));
            Picked = all.Where(r => picked.Contains(r.Id)).ToList();
            Waiting = all.Where(r => r.Queued).ToList();
            Finished = all.Where(r => !r.Cleared && r.State.Ended()).ToList();   // an answer in words can come before more work, so only a pick clears it
        }

        public List<Request> Sendable { get { return Picked.FindAll(r => r.Queued); } }
        public List<Request> Clearable { get { return Picked.FindAll(r => !r.Cleared && r.State.Finished()); } }
        public List<Request> Restorable { get { return Picked.FindAll(r => r.Cleared); } }

        /// <summary>The select-all box: true, false, or null when only some rows of this tab are picked.</summary>
        public bool? All
        {
            get { int n = Rows.Count(r => Picked.Contains(r)); return n == 0 ? false : n == Rows.Count ? true : (bool?)null; }
        }
    }

    public static class Sight
    {
        /// <summary>A row counts as seen only when at least 8 points of it are inside the list's window (top 0, bottom `height`).</summary>
        public static bool Visible(double top, double bottom, double height) { return bottom > top && top < height - 8 && bottom > 8; }
    }

    /// <summary>One line of a conversation.</summary>
    public class TalkLine
    {
        public enum Kind { You, Agent, Sent, End }
        public Kind Who; public RequestState EndState; public string Text, By = "claude"; public DateTime At;      // By: the AI that wrote it
        public bool Same(TalkLine o) { return Who == o.Who && By == o.By && EndState == o.EndState && Text == o.Text; }
    }

    /// <summary>
    /// All requests of all surfaces, and every rule of the Requests panel: send picked, clear, bring back, delete with Undo, reply, and the move to Cleared.
    /// Only the overlay writes these files, so the lists live in memory; the worker's files (ledger, threads, questions) are read again on each Refresh.
    /// Files, for each surface: queue.json, .kit/notes.json, and requests.json (the marks and a delete that can still be undone).
    /// A deleted note that a worker has stays in notes.json with the status "dropped": collect_notes skips it, and the worker can still read it and answer.
    /// A note is never changed in place: With() makes a new one, so "the same object" means "not changed".
    /// </summary>
    public class RequestBook
    {
        public const double UndoWait = 10, ClearWait = 120;
        public const string StopLine = "The person deleted this request. Stop this change, take back what is not finished, and set its row in changes.md to DROPPED. Go on with the other notes.";

        class TrashItem { public string Id; public Note Note; public bool Tell; public string Row; }   // Note: from the queue, kept here until Undo is over; Row: the ledger row at the delete
        class Trash { public string Until; public List<TrashItem> Items = new List<TrashItem>(); }     // never changed after it is made
        class Shelf
        {
            public Dictionary<string, Mark> Marks = new Dictionary<string, Mark>();
            public Trash Trash;
            public List<Note> Queue = new List<Note>(), Sent = new List<Note>();
            public Dictionary<string, LedgerRow> Ledger = new Dictionary<string, LedgerRow>();
            public Dictionary<string, NoteEnd> Ends = new Dictionary<string, NoteEnd>();
            public Dictionary<string, string> Others = new Dictionary<string, string>();      // the notes that another AI than Claude has
            public Dictionary<string, List<ThreadMessage>> Threads = new Dictionary<string, List<ThreadMessage>>();
            public List<Question> Questions = new List<Question>();

            public Mark Mark(string id) { Mark m; return Marks.TryGetValue(id, out m) ? m : new Mark(); }
            public LedgerRow Row(string id) { LedgerRow r; return Ledger.TryGetValue(id, out r) ? r : null; }
            public string Ai(string id) { string a; return Others.TryGetValue(id, out a) ? a : "claude"; }
            public NoteEnd End(string id) { NoteEnd e; return Ends.TryGetValue(id, out e) ? e : null; }
            public List<ThreadMessage> Thread(string id) { List<ThreadMessage> t; return Threads.TryGetValue(id, out t) ? t : new List<ThreadMessage>(); }
            public IEnumerable<Note> Live { get { return Sent.Where(n => Json.Str(n, "status") != "dropped"); } }

            public Shelf Copy()
            {
                var s = (Shelf)MemberwiseClone();
                s.Marks = Marks.ToDictionary(kv => kv.Key, kv => kv.Value.Copy()); s.Queue = new List<Note>(Queue); s.Sent = new List<Note>(Sent);
                s.Threads = new Dictionary<string, List<ThreadMessage>>(Threads);
                return s;
            }
            public bool SameFile(Shelf o)
            {
                if (!ReferenceEquals(Trash, o.Trash) || Marks.Count != o.Marks.Count) return false;
                foreach (var kv in Marks) { Mark m; if (!o.Marks.TryGetValue(kv.Key, out m) || !kv.Value.Same(m)) return false; }
                return true;
            }
            public void Move(string id, DateTime now, bool auto) { var m = Mark(id); m.Cleared = Clock.Iso(now); m.Auto = auto; m.Keep = false; Marks[id] = m; }
        }

        public class UndoInfo
        {
            public string Text; public DateTime Until;
            internal Dictionary<string, Mark> Cleared;             // the marks from before; null: a delete
            internal List<string> Read = new List<string>();       // the keys that the clear marked as read
        }

        public readonly Store Store;
        public List<Request> Requests { get; private set; }
        public UndoInfo Undo { get; private set; }
        /// <summary>The last send failed: nothing goes until the person presses Send or adds a note.</summary>
        public bool Held { get; private set; }
        /// <summary>It stays, also after a restart, until CloseNotice.</summary>
        public string Notice { get; private set; }
        string trouble;                                            // a failure that no caller could show; TakeTrouble reads it once
        readonly SortedDictionary<string, Shelf> shelves = new SortedDictionary<string, Shelf>(StringComparer.Ordinal);
        List<string> seenList = new List<string>(); HashSet<string> seen = new HashSet<string>(); bool seenRead, firstRun;
        SortedDictionary<string, bool> rings = new SortedDictionary<string, bool>(StringComparer.Ordinal);   // surface: a worker may start for it (false: only a stop message, for a worker that runs)
        readonly Dictionary<string, KeyValuePair<string, object>> cache = new Dictionary<string, KeyValuePair<string, object>>();

        public RequestBook(Store store, DateTime now)
        {
            Store = store; Requests = new List<Request>();
            Refresh(now);
            if (firstRun && Requests.Count > 0) Save(SaveSeen);
        }

        // ---- reading ----
        public static List<Note> PartsOf(Note n)
        {
            var a = n.ContainsKey("parts") ? Json.Arr(n["parts"]) : null;
            return a == null ? new List<Note>() : a.Select(Json.Obj).Where(p => p != null).ToList();
        }
        static string IdOf(Note n) { return Json.Str(n, "id"); }
        static Note With(Note n, string key, object value) { var c = new Note(n); c[key] = value; return c; }

        public string TakeTrouble() { string t = trouble; trouble = null; return t; }
        /// <summary>The surfaces whose worker must hear of something (a reply, a stop), once each.</summary>
        public List<string> TakeRings() { var l = rings.Keys.ToList(); rings.Clear(); return l; }
        /// <summary>The surfaces of the next TakeRings that only have a stop message: no worker starts for it.</summary>
        public HashSet<string> StopRings { get { return new HashSet<string>(rings.Where(r => !r.Value).Select(r => r.Key)); } }
        public void CloseNotice() { Notice = null; Save(SaveSeen); }
        public Request Find(string id) { return Requests.Find(r => r.Id == id); }
        public List<ThreadMessage> Messages(Request r) { return shelves[r.Surface].Thread(r.NoteId); }
        public LedgerRow Row(Request r) { return shelves[r.Surface].Row(r.NoteId); }
        public bool ResultSeen(Request r) { return seen.Contains("d:" + r.Id); }
        public Question Question(Request r) { var s = shelves[r.Surface]; return s.Questions.Find(q => Asks(q, r.NoteId, s)); }

        /// <summary>The newest question of this request with no answer, also when a result came first: its choices stay in the conversation, below the result.</summary>
        public Question OpenQuestion(Request r)
        {
            var s = shelves[r.Surface];
            return Question(r) ?? s.Questions.Where(q => q.Answer == null && OwnerId(q, s) == r.NoteId).OrderByDescending(q => q.Created, StringComparer.Ordinal).FirstOrDefault();
        }

        /// <summary>The person picked a choice of a question. The worker can have gone on without it, so it hears of a late one. No process of another AI waits for an answer, so it always hears of it.</summary>
        public void Choose(Request r, Question q, string choice, DateTime now)
        {
            var open = Question(r); bool late = open == null || open.Id != q.Id || r.Ai != "claude";
            Store.Answer(r.Surface, q.Id, choice, now);
            if (late) rings[r.Surface] = true;
            Refresh(now);
        }

        /// <summary>Open questions with no request to show them on: they can only be a card. The key is the surface.</summary>
        public List<KeyValuePair<string, Question>> LooseQuestions
        {
            get
            {
                return shelves.SelectMany(kv => kv.Value.Questions.Where(q => q.Answer == null && OwnerId(q, kv.Value) == null && !Limits.IsUuid(q.Point))
                    .Select(q => new KeyValuePair<string, Question>(kv.Key, q))).ToList();
            }
        }

        /// <summary>Read the worker's files again. Returns the requests that ended since the last look.</summary>
        public List<Request> Refresh(DateTime now)
        {
            // A file that cannot be read now (no access, a disk fault) is tried again at the next look.
            foreach (var name in Store.Surfaces())
                if (!shelves.ContainsKey(name))
                    try { shelves[name] = Load(name, now); } catch (Exception e) { trouble = name + " cannot be read now: " + e.Message; }
            var ended = new HashSet<string>();
            foreach (var name in shelves.Keys.ToList())
            {
                Read(name);
                Save(() => Change(name, false, s =>
                {
                    foreach (var n in s.Live)
                    {
                        string id = IdOf(n); var was = s.Mark(id);
                        bool open = was.Cleared != null && was.End == null && was.Base != null;      // cleared while Answered
                        if (Observe(id, s, name, now)) ended.Add(name + "/" + id);
                        var m = s.Mark(id);
                        if (m.Cleared == null) continue;
                        // A late reply brings back a request that went by itself, or that had no end. For the second one, a row that moved does too.
                        // An open question brings back any.
                        bool late = (m.Auto || open) && Unread(name, id, s) > 0, moved = open && m.Base == null;
                        if (late || moved || s.Questions.Exists(q => Asks(q, id, s))) { m.Cleared = null; m.Auto = false; m.Seen = false; }
                    }
                }));
            }
            if (Undo != null && now >= Undo.Until) Undo = null;
            FinishDeletes(now);
            List();
            return Requests.FindAll(r => ended.Contains(r.Id));
        }

        void List()
        {
            var all = new List<Request>();
            foreach (var kv in shelves)
            {
                var s = kv.Value;
                foreach (var n in s.Queue) all.Add(new Request(kv.Key, n, Held ? RequestState.Held : RequestState.Waiting, false, 0, false));
                foreach (var n in s.Live)
                {
                    string id = IdOf(n); var m = s.Mark(id); int un = Unread(kv.Key, id, s);
                    var st = RequestStates.Of(m, s.Row(id), s.Thread(id).LastOrDefault(), s.Questions.Exists(q => Asks(q, id, s)));
                    all.Add(new Request(kv.Key, n, st, m.Cleared != null, un, (st == RequestState.Done || st == RequestState.Failed) && un == 0 && !m.Seen && !m.Shown && m.Cleared == null, s.Ai(id)));
                }
            }
            Requests = all.OrderByDescending(r => r.Created, StringComparer.Ordinal).ThenByDescending(r => r.Id, StringComparer.Ordinal).ToList();
        }

        /// <summary>This question is open on this request. A result that is newer than the question replaces it: the worker went on without the answer.</summary>
        static bool Asks(Question q, string id, Shelf s)
        {
            if (q.Answer != null || OwnerId(q, s) != id) return false;
            var e = s.End(id); DateTime? a = Clock.Date(s.Mark(id).Past), b = e == null ? null : Clock.Date(e.At);
            var end = a == null || b > a ? b : a;
            return end == null || end <= (Clock.Date(q.Created) ?? DateTime.MinValue);
        }

        /// <summary>Read a file. A damaged one goes aside under another name, so nothing writes over it, and the panel says so. A read error throws: it can pass.</summary>
        T Aside<T>(string path, T empty, DateTime now, Func<T> get)
        {
            try { return get(); }
            catch (DamagedFile e)
            {
                string to = Path.GetFileNameWithoutExtension(path) + ".damaged-" + (long)(now - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds + ".json";
                File.Move(path, Path.Combine(Path.GetDirectoryName(path), to));
                trouble = e.File + " was damaged. It is kept as " + to;
                Notice = Notice == null ? trouble : Notice + "\n" + trouble;
                return empty;
            }
        }

        void ReadSeen(DateTime now)
        {
            if (seenRead) return;
            bool none = !File.Exists(Store.AppStatePath); string kept = null;
            var a = Aside(Store.AppStatePath, new List<string>(), now, () => Store.ReadAppState(out kept));
            firstRun = none; seenRead = true; seenList = a; seen = new HashSet<string>(a);
            if (kept != null) Notice = Notice == null ? kept : kept + "\n" + Notice;
        }

        /// <summary>The first look at a surface.</summary>
        Shelf Load(string name, DateTime now)
        {
            ReadSeen(now);
            string was = Notice; int had = seenList.Count;
            try
            {
                var s = new Shelf();
                s.Queue = Aside(Store.QueuePath(name), new List<Note>(), now, () => Store.Notes(Store.QueuePath(name)));
                s.Sent = Aside(Store.NotesPath(name), new List<Note>(), now, () => Store.Notes(Store.NotesPath(name)));
                if (!Aside(Store.RequestsPath(name), false, now, () => ReadFile(name, s)))
                {
                    Older(name, s, now);
                    if (s.Sent.Count > 0) WriteFile(name, s);      // at once: at the next start, "the newest 30" would be other notes
                }
                // No memory file at all: old answers are history, not news. Questions stay, since they still wait for an answer.
                if (firstRun) foreach (var n in s.Sent) MarkSeen(name, IdOf(n), Store.Thread(name, IdOf(n)));
                // A stop in the middle of a delete or a send can leave a note in two places.
                var gone = new HashSet<string>(s.Trash == null ? new string[0] : s.Trash.Items.Select(i => i.Id)); var sent = new HashSet<string>(s.Sent.Select(IdOf));
                s.Queue.RemoveAll(n => gone.Contains(IdOf(n)) || sent.Contains(IdOf(n)));
                for (int i = 0; i < s.Sent.Count; i++) if (gone.Contains(IdOf(s.Sent[i]))) s.Sent[i] = With(s.Sent[i], "status", "dropped");
                return s;
            }
            finally { if (Notice != was || (Notice != null && !File.Exists(Store.AppStatePath)) || (!firstRun && seenList.Count != had)) Save(SaveSeen); }
        }

        /// <summary>
        /// The data of a version with no requests.json. A finished note older than the newest 30 goes to Cleared, as on the Mac,
        /// but one with a reply that the person did not see stays in the list. A result whose card the person closed counts as seen, as does a Failed one, which had no card.
        /// A reply that no worker read yet opens its request again, or it would go out of view.
        /// </summary>
        void Older(string name, Shelf s, DateTime now)
        {
            var ledger = Store.Ledger(name); var ends = Store.Ends(name);
            string text = null; try { text = Store.Read(Store.HeardPath(name)); } catch (Exception) { }
            var heard = new HashSet<string>((text ?? "").Split(new char[0], StringSplitOptions.RemoveEmptyEntries));
            for (int i = 0; i < s.Sent.Count; i++)
            {
                string id = IdOf(s.Sent[i]); var all = Store.Thread(name, id);
                // The Windows app before this one wrote "done:<note>" and "msg:<message>" for what the person saw.
                if (seen.Contains("done:" + id)) AddSeen("d:" + name + "/" + id);
                foreach (var x in all) if (seen.Contains("msg:" + x.Id)) AddSeen("m:" + name + "/" + id + "/" + x.Id);
                LedgerRow row; if (!ledger.TryGetValue(id, out row) || row.End == null) continue;
                NoteEnd e; ends.TryGetValue(id, out e);
                var m = new Mark { Count = e == null ? (int?)null : e.Count, Past = e == null ? HandTime(name, now) : e.At };
                s.Marks[id] = m;
                var p = all.LastOrDefault(); var last = all.LastOrDefault(x => x.From == "agent");
                if (p != null && p.From == "person" && !heard.Contains(id + "/" + p.Id)) { m.Base = row.Raw; rings[name] = true; continue; }
                bool unread = !firstRun && last != null && !seen.Contains("m:" + name + "/" + id + "/" + last.Id);
                m.End = row.End;
                m.Seen = firstRun || row.End != RequestState.Done || seen.Contains("d:" + name + "/" + id);
                if (i < s.Sent.Count - 30 && !unread) m.Cleared = Clock.Iso(now);
            }
        }

        /// <summary>The time of a result that the worker set by hand: changes.md has no times, so its last change counts. This app can start much later.</summary>
        string HandTime(string name, DateTime now)
        {
            var f = new FileInfo(Store.LedgerPath(name));
            return Clock.Iso(f.Exists && f.LastWriteTimeUtc < now ? f.LastWriteTimeUtc : now);
        }

        void Read(string name)
        {
            var s = shelves[name];
            s.Ledger = Cached(Store.LedgerPath(name), () => Store.ReadLedger(name)) ?? s.Ledger;
            s.Ends = Cached(Store.EndsPath(name), () => Store.ReadEnds(name)) ?? s.Ends;        // after the ledger: the server writes this one first
            s.Others = Cached(Store.OtherPath(name), () => Store.ReadOthers(name)) ?? s.Others;
            foreach (var n in s.Live)
            {
                string id = IdOf(n);
                var m = Cached(Store.ThreadPath(name, id), () => Store.ReadThread(name, id));
                if (m != null) s.Threads[id] = m;                                                // a damaged file keeps what was read before
            }
            s.Questions = Store.Questions(name);
        }

        // As they are on the disk now. A file that cannot be read gives what was read before: "no end" would end a request again.
        Dictionary<string, LedgerRow> LedgerNow(string name) { try { return Store.ReadLedger(name); } catch (Exception) { return shelves[name].Ledger; } }
        Dictionary<string, NoteEnd> EndsNow(string name) { try { return Store.ReadEnds(name); } catch (Exception) { return shelves[name].Ends; } }

        /// <summary>Reads a file only when its time or size changed: this runs once a second for every request. Null when it cannot be read.</summary>
        T Cached<T>(string path, Func<T> get) where T : class
        {
            var f = new FileInfo(path); string stamp = f.Exists ? f.LastWriteTimeUtc.Ticks + " " + f.Length : "0 0";
            KeyValuePair<string, object> c;
            if (cache.TryGetValue(path, out c) && c.Key == stamp) return (T)c.Value;
            try { var v = get(); cache[path] = new KeyValuePair<string, object>(stamp, v); return v; } catch (Exception) { return null; }
        }

        /// <summary>The request a question belongs to: its note id, else, of the requests at the time of the question, the newest one on that part, else the newest one.</summary>
        static string OwnerId(Question q, Shelf s)
        {
            if (s.Live.Any(n => IdOf(n) == q.Point)) return q.Point;
            if (Limits.IsUuid(q.Point)) return null;               // it was about a deleted request: it never moves to another one
            var made = Clock.Date(q.Created) ?? DateTime.MaxValue;
            var then = s.Live.Where(n => (Clock.Date(Json.Str(n, "created")) ?? DateTime.MinValue) <= made).ToList();      // a later request never takes the question
            var o = then.LastOrDefault(n => PartsOf(n).Exists(p => IdOf(p) == q.Point)) ?? then.LastOrDefault();
            return o == null ? null : IdOf(o);
        }

        /// <summary>A request is finished when ITS row says so and that row moved since a reply. True when it ended just now.</summary>
        bool Observe(string id, Shelf s, string name, DateTime now)
        {
            var row = s.Row(id); if (row == null) return false;
            var m = s.Mark(id);
            if (row.End == null)                                   // the worker works on it (again)
            {
                if (m.End != null || m.Base != null) { m.End = null; m.EndAt = null; m.Base = null; m.Seen = false; m.Shown = false; }
                return false;
            }
            var e = s.End(id); bool again = e != null && e.Count != (m.Count ?? 0);
            if (!again && (row.Raw == m.Base || m.End == row.End)) return false;
            m.End = row.End; m.EndAt = again ? e.At : Clock.Iso(now); m.Past = again ? e.At : HandTime(name, now); m.Count = e == null ? (int?)null : e.Count;
            m.Base = null; m.Seen = false; m.Shown = false;
            s.Marks[id] = m;
            return true;
        }

        /// <summary>The worker's messages after the last one the person saw. On a cleared request, only those that came after the move.</summary>
        int Unread(string name, string id, Shelf s)
        {
            var ms = s.Thread(id);
            int from = ms.FindLastIndex(x => x.From == "agent" && seen.Contains("m:" + name + "/" + id + "/" + x.Id)) + 1;
            var since = Clock.Date(s.Mark(id).Cleared);
            return ms.Skip(from).Count(x => x.From == "agent" && (since == null || (Clock.Date(x.At) ?? DateTime.MaxValue) >= since));
        }

        // ---- writing ----
        /// <summary>Change one surface and write what changed. `last`: requests.json goes after the notes, for an Undo; else it goes first, so a stop in between loses nothing.</summary>
        void Change(string name, bool last, Action<Shelf> f)
        {
            var was = shelves[name]; var s = was.Copy();
            f(s);
            bool file = !s.SameFile(was);
            if (!last && file) WriteFile(name, s);
            try
            {
                if (!s.Queue.SequenceEqual(was.Queue)) Store.SaveQueue(name, s.Queue);
                if (!s.Sent.SequenceEqual(was.Sent)) Store.SaveSent(name, s.Sent);
            }
            catch (Exception) { if (!last && file) try { WriteFile(name, was); } catch (Exception) { } throw; }
            if (last && file) WriteFile(name, s);
            shelves[name] = s;
        }

        void WriteFile(string name, Shelf s)
        {
            var marks = new Note(); foreach (var kv in s.Marks) marks[kv.Key] = kv.Value.ToJson();
            var d = Json.Dict("surface", name, "updated", Limits.Now(), "requests", marks);
            if (s.Trash != null)
                d["trash"] = Json.Dict("until", s.Trash.Until, "items", s.Trash.Items.Select(i =>
                {
                    var o = Json.Dict("id", i.Id, "tell", i.Tell);
                    if (i.Note != null) o["note"] = i.Note;
                    if (i.Row != null) o["row"] = i.Row;
                    return o;
                }).ToList());
            Store.WriteAtomic(Store.RequestsPath(name), Json.Write(d));
        }

        /// <summary>Fills the marks and the trash of a shelf. False when there is no file.</summary>
        bool ReadFile(string name, Shelf s)
        {
            string path = Store.RequestsPath(name); var d = Store.ReadJson(path);
            if (d == null) return false;
            var marks = new Dictionary<string, Mark>(); Trash trash = null;
            try
            {
                foreach (var kv in (Note)d["requests"]) marks[kv.Key] = Mark.FromJson(kv.Value);
                var t = Mark.Get<Note>(d, "trash");
                if (t != null)
                {
                    trash = new Trash { Until = (string)t["until"] };
                    foreach (Note i in (List<object>)t["items"]) trash.Items.Add(new TrashItem { Id = (string)i["id"], Note = Mark.Get<Note>(i, "note"), Tell = (bool)i["tell"], Row = Mark.Get<string>(i, "row") });
                }
            }
            catch (Exception) { throw new DamagedFile(path); }
            s.Marks = marks; s.Trash = trash;
            return true;
        }

        void Save(Action f) { try { f(); } catch (Exception e) { trouble = "Not saved: " + e.Message; } }
        void SaveSeen() { Store.SaveAppState(seenList, Notice); }
        bool AddSeen(params string[] keys) { bool any = false; foreach (var k in keys) if (seen.Add(k)) { seenList.Add(k); any = true; } return any; }
        void MarkSeen(string name, string id, List<ThreadMessage> ms)
        {
            AddSeen("d:" + name + "/" + id);
            var last = ms.LastOrDefault(x => x.From == "agent"); if (last != null) AddSeen("m:" + name + "/" + id + "/" + last.Id);
        }

        /// <summary>The note ids of these requests, for each surface.</summary>
        List<KeyValuePair<string, HashSet<string>>> Groups(ICollection<string> ids)
        {
            return Requests.Where(r => ids.Contains(r.Id)).GroupBy(r => r.Surface).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new KeyValuePair<string, HashSet<string>>(g.Key, new HashSet<string>(g.Select(r => r.NoteId)))).ToList();
        }

        public void Add(Note n, string surface)
        {
            if (!shelves.ContainsKey(surface)) shelves[surface] = Load(surface, DateTime.UtcNow);
            Change(surface, false, s => s.Queue.Add(n));
            Held = false; List();
        }

        public void Edit(string id, string text)
        {
            var r = Find(id);
            if (r == null || !r.Queued) throw new InvalidOperationException("That note is gone.");
            Change(r.Surface, false, s => { for (int i = 0; i < s.Queue.Count; i++) if (IdOf(s.Queue[i]) == r.NoteId) s.Queue[i] = With(s.Queue[i], "text", text); });
            Held = false; List();
        }

        /// <summary>
        /// Send the waiting requests, or only `ids`: the others stay in queue.json, which no worker reads. Returns how many went for each surface.
        /// A failure holds the rest: nothing is tried again by itself.
        /// </summary>
        public SortedDictionary<string, int> Send(ICollection<string> ids, DateTime now, out string problem)
        {
            Held = false; problem = null;
            var went = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var g in Groups(ids ?? Requests.Select(r => r.Id).ToList()))
            {
                string name = g.Key;
                if (!shelves[name].Queue.Exists(n => g.Value.Contains(IdOf(n)))) continue;
                try
                {
                    var problems = new List<string>(); var sent = Store.Send(name, g.Value, problems);
                    var q = Store.Notes(Store.QueuePath(name)); var all = Store.Notes(Store.NotesPath(name));
                    shelves[name].Queue = q; shelves[name].Sent = all;
                    problem = problem ?? problems.FirstOrDefault();
                    if (sent.Count > 0) went[name] = sent.Count;
                    Save(() => Change(name, false, s => { foreach (var id in sent) { var m = s.Mark(id); m.SentAt = Clock.Iso(now); s.Marks[id] = m; } }));
                }
                catch (Exception e) { problem = problem ?? e.Message; }
            }
            Held = problem != null; List();
            return went;
        }

        /// <summary>The person read this conversation: its replies, and its result if it has one.</summary>
        public void MarkRead(string id)
        {
            var r = Find(id); if (r == null || r.Queued) return;
            var m = shelves[r.Surface].Mark(r.NoteId); var last = Messages(r).LastOrDefault(x => x.From == "agent");
            Save(() =>
            {
                bool any = last != null && AddSeen("m:" + id + "/" + last.Id);
                if (m.End != null) any |= AddSeen("d:" + id);
                if (any) SaveSeen();
                if (m.End != null && !m.Seen) Change(r.Surface, false, s => s.Marks[r.NoteId].Seen = true);
            });
            List();
        }

        /// <summary>The card of this result is on the screen: it is no longer news. It does not count as read.</summary>
        public void Showed(string id)
        {
            var r = Find(id); if (r == null || !r.News) return;
            Save(() => Change(r.Surface, false, s => { var m = s.Mark(r.NoteId); m.Shown = true; s.Marks[r.NoteId] = m; }));
            List();
        }

        /// <summary>The results that these rows show now, for Saw: a row that ends, or ends again, after it was on the screen was not seen.</summary>
        public Dictionary<string, string> Sighted(ICollection<string> ids)
        {
            return Requests.Where(r => ids.Contains(r.Id) && (r.State == RequestState.Done || r.State == RequestState.Failed) && r.Unread == 0)
                .ToDictionary(r => r.Id, r => { var m = shelves[r.Surface].Mark(r.NoteId); return r.State + " " + m.EndAt + " " + (m.Count ?? 0); });
        }

        /// <summary>These rows were on the screen: a result with no unread reply counts as seen.</summary>
        public void Saw(Dictionary<string, string> sighted)
        {
            var same = Sighted(sighted.Keys).Where(kv => sighted[kv.Key] == kv.Value).Select(kv => kv.Key).ToList();
            foreach (var g in Groups(same)) Save(() => Change(g.Key, false, s => { foreach (var id in g.Value) if (s.Marks.ContainsKey(id)) s.Marks[id].Seen = true; }));
            List();
        }

        /// <summary>
        /// The person's reply. It goes to the thread, and the worker hears of it. `answering`: the question that was on show where the person
        /// typed or picked; then the words are its answer. It throws the reason when nothing was saved.
        /// A reply on a finished or cleared request opens it again.
        /// </summary>
        public void Reply(string id, string text, string answering, DateTime now)
        {
            var r = Find(id); if (r == null || r.Queued) throw new InvalidOperationException("That request is gone.");
            var q = Question(r);
            if (q != null && q.Id == answering) { Store.Answer(r.Surface, q.Id, text, now); if (r.Ai != "claude") rings[r.Surface] = true; }      // no process of that AI waits for the answer
            else
            {
                LedgerRow row; LedgerNow(r.Surface).TryGetValue(r.NoteId, out row); NoteEnd e; EndsNow(r.Surface).TryGetValue(r.NoteId, out e);
                Store.AddPersonMessage(r.Surface, r.NoteId, text, now);
                rings[r.Surface] = true;
                MarkRead(id);
                if (r.Cleared || r.State.Finished() || shelves[r.Surface].Mark(r.NoteId).End != null)
                {
                    Save(() => Change(r.Surface, false, s =>
                    {
                        var m = s.Mark(r.NoteId);
                        s.Marks[r.NoteId] = new Mark { SentAt = m.SentAt, Past = m.Past, Base = row == null ? null : row.Raw, Count = e == null ? (int?)null : e.Count };
                    }));
                    if (seen.Remove("d:" + id)) { seenList.RemoveAll(k => k == "d:" + id); Save(SaveSeen); }   // its next result shows a card again
                }
            }
            Refresh(now);
        }

        /// <summary>The answer to a question that has no request.</summary>
        public void Answer(string surface, string question, string text, DateTime now) { Store.Answer(surface, question, text, now); Refresh(now); }

        // ---- clear, bring back, delete, undo ----
        /// <summary>To Cleared, with the conversation. Only finished requests go.</summary>
        public void Clear(ICollection<string> ids, DateTime now)
        {
            var go = Requests.FindAll(r => ids.Contains(r.Id) && !r.Cleared && r.State.Finished());
            if (go.Count == 0) return;
            FinishDeletes(null);
            var marks = go.ToDictionary(r => r.Id, r => shelves[r.Surface].Mark(r.NoteId).Copy()); int before = seenList.Count;
            foreach (var g in Groups(marks.Keys)) Change(g.Key, false, s => { foreach (var id in g.Value) s.Move(id, now, false); });
            List(); foreach (var r in go) MarkRead(r.Id);
            Undo = new UndoInfo { Text = "Cleared " + go.Count, Until = now.AddSeconds(UndoWait), Cleared = marks, Read = seenList.Skip(before).ToList() };
        }

        /// <summary>Back to the list. It stays there until the person clears it.</summary>
        public void BringBack(ICollection<string> ids)
        {
            foreach (var g in Groups(ids))
                Change(g.Key, false, s => { foreach (var id in g.Value) { var m = s.Mark(id); if (m.Cleared != null) { m.Cleared = null; m.Auto = false; m.Keep = true; } } });
            List();
        }

        /// <summary>Out of every list at once, so that no worker can still collect it. The worker that has it hears of it when Undo is over.</summary>
        public void Delete(ICollection<string> ids, DateTime now)
        {
            var go = Requests.FindAll(r => ids.Contains(r.Id));
            if (go.Count == 0) return;
            FinishDeletes(null);
            var until = now.AddSeconds(UndoWait);
            try
            {
                foreach (var g in Groups(ids))
                    Change(g.Key, false, s =>
                    {
                        s.Trash = new Trash { Until = Clock.Iso(until.AddSeconds(0.999)), Items = go.Where(r => r.Surface == g.Key).Select(r => new TrashItem {
                            Id = r.NoteId, Note = r.Queued ? r.Note : null, Tell = !r.Queued && !r.Cleared && !r.State.Ended(), Row = RowText(s.Row(r.NoteId), s.End(r.NoteId)) }).ToList() };
                        s.Queue.RemoveAll(n => g.Value.Contains(IdOf(n)));
                        SetStatus(s, g.Value, "dropped");
                    });
                Undo = new UndoInfo { Text = "Deleted " + go.Count, Until = until };
            }
            finally { List(); }
        }

        static void SetStatus(Shelf s, ICollection<string> ids, string status)
        {
            for (int i = 0; i < s.Sent.Count; i++) if (ids.Contains(IdOf(s.Sent[i]))) s.Sent[i] = With(s.Sent[i], "status", status);
        }

        public void UndoLast()
        {
            var u = Undo; if (u == null) return;
            if (u.Cleared != null)                                 // as it was, unread marks too; it stays until the person clears it
            {
                var back = u.Cleared.Keys.Where(id => { var r = Find(id); return r != null && r.Cleared; }).ToList();      // a reply after the clear took one back already
                var read = u.Read.FindAll(k => back.Exists(id => k == "d:" + id || k.StartsWith("m:" + id + "/", StringComparison.Ordinal)));
                foreach (var g in Groups(back)) Change(g.Key, false, s => { foreach (var id in g.Value) { var m = u.Cleared[g.Key + "/" + id].Copy(); m.Keep = true; s.Marks[id] = m; } });
                seen.ExceptWith(read); seenList.RemoveAll(read.Contains); Save(SaveSeen);
            }
            else
                foreach (var name in shelves.Keys.ToList())
                {
                    var t = shelves[name].Trash; if (t == null) continue;
                    // The worker was rung for these when they went out, and it can have looked while they were away.
                    var has = Collected(name); bool again = t.Items.Exists(i => i.Note == null && (shelves[name].Ai(i.Id) != "claude" || (!(has != null && has.Contains(i.Id)) && shelves[name].Row(i.Id) == null)));
                    Change(name, true, s =>
                    {
                        s.Queue.AddRange(t.Items.Where(i => i.Note != null).Select(i => i.Note));
                        SetStatus(s, t.Items.Select(i => i.Id).ToList(), "sent");
                        s.Trash = null;
                    });
                    if (again) rings[name] = true;
                }
            Undo = null; List();
        }

        static string RowText(LedgerRow r, NoteEnd e) { return r == null ? null : r.Raw + "|" + (e == null ? 0 : e.Count); }

        /// <summary>The surfaces where another AI stopped in the middle: the computer went off, or its link broke.</summary>
        public List<string> Stalled { get { return shelves.Keys.Where(Store.Waits).ToList(); } }
        /// <summary>The surfaces with a sent note that no worker took yet: they ring again when the person changes the AI.</summary>
        public List<string> Unheard
        {
            get { return shelves.Where(kv => { var has = Collected(kv.Key); return has != null && kv.Value.Live.Any(n => !has.Contains(IdOf(n)) && (kv.Value.Row(IdOf(n)) == null || kv.Value.Row(IdOf(n)).End == null)); }).Select(kv => kv.Key).ToList(); }
        }

        /// <summary>The notes that a worker took, or null when the file cannot be read (then it can be any note).</summary>
        HashSet<string> Collected(string name)
        {
            try
            {
                var d = Store.ReadJson(Store.CollectedPath(name)); if (d == null) return new HashSet<string>();
                return new HashSet<string>(((List<object>)d["ids"]).Cast<string>());
            }
            catch (Exception) { return null; }
        }

        /// <summary>End each delete whose Undo is over (now null: all of them). Also a delete from before a restart.</summary>
        void FinishDeletes(DateTime? now)
        {
            foreach (var name in shelves.Keys.ToList())
            {
                var t = shelves[name].Trash; if (t == null || (now != null && now < (Clock.Date(t.Until) ?? DateTime.MinValue))) continue;
                if (Undo != null && Undo.Cleared == null) Undo = null;
                var has = Collected(name); var rows = LedgerNow(name); var ends = EndsNow(name);      // read now: the worker can have ended it since the delete
                var stay = new HashSet<string>();
                foreach (var i in t.Items)
                {
                    LedgerRow r; rows.TryGetValue(i.Id, out r); NoteEnd e; ends.TryGetValue(i.Id, out e);
                    if (!i.Tell || (has != null && !has.Contains(i.Id) && r == null)) continue;
                    if (r != null && r.End != null && RowText(r, e) != i.Row) continue;
                    stay.Add(i.Id);
                    var said = Store.Thread(name, i.Id).LastOrDefault();
                    if (said != null && said.Text == StopLine) continue;          // told before a write below failed: once is enough
                    try { Store.AddPersonMessage(name, i.Id, StopLine); if (!rings.ContainsKey(name)) rings[name] = false; }
                    catch (Exception x) { trouble = "Deleted here, but the AI did not hear it: " + x.Message; }
                }
                var gone = t.Items.FindAll(i => !stay.Contains(i.Id));
                var notes = gone.Select(i => i.Note ?? shelves[name].Sent.Find(n => IdOf(n) == i.Id)).Where(n => n != null).ToList();
                Save(() =>
                {
                    Change(name, true, s =>
                    {
                        s.Sent.RemoveAll(n => gone.Exists(i => i.Id == IdOf(n)));
                        foreach (var i in t.Items) { s.Marks.Remove(i.Id); s.Threads.Remove(i.Id); }
                        s.Trash = null;
                    });
                    foreach (var n in notes)
                    {
                        foreach (var p in PartsOf(n)) { string pic = Json.Str(p.ContainsKey("state") ? p["state"] : null, "picture"); if (pic != null) Remove(Path.Combine(Store.Dir(name), pic.Replace('/', Path.DirectorySeparatorChar))); }
                        Remove(Store.ThreadPath(name, IdOf(n)));
                    }
                });
            }
        }
        static void Remove(string path) { try { File.Delete(path); } catch (Exception) { } }

        /// <summary>
        /// A Done request goes to Cleared by itself 2 minutes after its end (or its last message), once the person saw the result.
        /// The caller runs it only while the Requests panel is closed. `drafts`: requests with a reply half typed.
        /// Failed, Dropped, Asks you, Answered, and one that was brought back always stay.
        /// </summary>
        public void Tidy(DateTime now, ICollection<string> drafts)
        {
            Func<Request, bool> ready = r =>
            {
                var m = shelves[r.Surface].Mark(r.NoteId);
                if (r.State != RequestState.Done || r.Cleared || !m.Seen || m.Keep || r.Unread != 0 || drafts.Contains(r.Id)) return false;
                var said = Messages(r).LastOrDefault();
                DateTime a = Clock.Date(m.EndAt) ?? DateTime.MinValue, b = (said == null ? null : Clock.Date(said.At)) ?? DateTime.MinValue;
                return (now - (a > b ? a : b)).TotalSeconds > ClearWait;
            };
            foreach (var old in Requests.Where(ready).ToList())
            {
                // Read the thread again right before the move: a new reply can be there. A file that cannot be read keeps the request.
                List<ThreadMessage> fresh; try { fresh = Store.ReadThread(old.Surface, old.NoteId); } catch (Exception) { continue; }
                shelves[old.Surface].Threads[old.NoteId] = fresh;
                List();
                var r = Find(old.Id); if (r == null || !ready(r)) continue;
                Save(() => { Change(r.Surface, false, s => s.Move(r.NoteId, now, true)); if (AddSeen("d:" + r.Id)) SaveSeen(); });
            }
            List();
        }

        // ---- the conversation ----
        /// <summary>The person's words, the replies, the questions and answers, and what happened, by time.</summary>
        public List<TalkLine> Talk(Request r, DateTime now)
        {
            var s = shelves[r.Surface]; var m = s.Mark(r.NoteId); var o = new List<TalkLine>();
            Action<DateTime?, TalkLine.Kind, string> add = (at, who, text) => o.Add(new TalkLine { At = at ?? DateTime.MinValue, Who = who, Text = text, By = r.Ai });
            add(null, TalkLine.Kind.You, r.Text);
            if (m.SentAt != null) add(Clock.Date(m.SentAt), TalkLine.Kind.Sent, "Sent " + Clock.Time(m.SentAt, now));
            foreach (var x in Messages(r)) { add(Clock.Date(x.At), x.From == "agent" ? TalkLine.Kind.Agent : TalkLine.Kind.You, x.Text); o[o.Count - 1].By = x.By; }
            foreach (var q in s.Questions.Where(q => OwnerId(q, s) == r.NoteId))
            {
                add(Clock.Date(q.Created), TalkLine.Kind.Agent, q.Text);
                if (q.Answer != null) add(Clock.Date(q.AnsweredAt), TalkLine.Kind.You, q.Answer);
            }
            if (m.End != null)
            {
                var at = Clock.Date(m.EndAt) ?? DateTime.MaxValue; var row = s.Row(r.NoteId);
                o.Add(new TalkLine { At = at, Who = TalkLine.Kind.End, EndState = m.End.Value, Text = (m.End.Value + " " + Clock.Time(m.EndAt, now)).Trim() });
                if (row != null && row.Summary.Length > 0 && !o.Exists(l => l.Text == row.Summary)) add(at, TalkLine.Kind.Agent, row.Summary);
            }
            return o.OrderBy(l => l.At).ToList();                  // OrderBy keeps the file's order of equal times
        }

        /// <summary>Why the messages of a request could not be read, or null.</summary>
        public string Unreadable(Request r)
        {
            try { Store.ReadThread(r.Surface, r.NoteId); return null; } catch (Exception) { return "The messages could not be read."; }
        }
    }
}
