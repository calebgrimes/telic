using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Telic
{
    /// <summary>The hard limits of the protocol (note.schema.json and rule R8).</summary>
    public static class Limits
    {
        public const int NoteBytes = 65536;
        public const int TextChars = 4000;
        public const int MaxParts = 30;
        public const int NameChars = 80;
        public const int ExcerptChars = 200;
        public const int ThreadChars = 1000;
        static readonly Regex UuidRe = new Regex("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$");

        public static bool IsUuid(string s) { return s != null && UuidRe.IsMatch(s.ToLowerInvariant()); }

        /// <summary>One line, trimmed, cut to n characters with an ellipsis.</summary>
        public static string Trim(string s, int n)
        {
            if (s == null) return "";
            string one = string.Join(" ", s.Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
            return one.Length <= n ? one : one.Substring(0, n - 1) + "\u2026";
        }

        public static string Now() { return Clock.Iso(DateTime.UtcNow); }

        public static string NewId() { return Guid.NewGuid().ToString("D").ToLowerInvariant(); }

        public static byte[] Bytes(string json) { return new UTF8Encoding(false).GetBytes(json); }

        /// <summary>Plain-language reasons a note cannot be saved. Empty means it can.</summary>
        public static List<string> Problems(Dictionary<string, object> n)
        {
            var o = new List<string>();
            if (!IsUuid(Json.Str(n, "id"))) o.Add("The note id is not a UUID.");
            string text = Json.Str(n, "text") ?? "";
            if (text.Trim().Length == 0) o.Add("The note has no words.");
            if (text.Length > TextChars) o.Add("The note is longer than " + TextChars + " characters.");
            var parts = Json.Arr(n.ContainsKey("parts") ? n["parts"] : null);
            int pc = parts == null ? 0 : parts.Count;
            if (pc == 0) o.Add("The note points at no part.");
            if (pc > MaxParts) o.Add("The note has more than " + MaxParts + " parts. Pick fewer.");
            int size = Bytes(Json.Write(n)).Length;
            if (size > NoteBytes) o.Add("The note is " + size + " bytes. The limit is " + NoteBytes + ".");
            return o;
        }
    }

    public static class Clock
    {
        public static string Iso(DateTime d) { return d.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture); }

        /// <summary>Reads the form above, and the one with parts of a second that a page writes. Null when it is neither.</summary>
        public static DateTime? Date(string s)
        {
            DateTime d;
            return s != null && DateTime.TryParseExact(s, new[] { "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK" }, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d) ? d : (DateTime?)null;
        }

        /// <summary>The age on a row: "now", "6 min", "2 h", then the day.</summary>
        public static string Ago(string s, DateTime now)
        {
            var d = Date(s);
            if (d == null) return "";
            double n = (now - d.Value).TotalSeconds;
            return n < 60 ? "now" : n < 3600 ? (int)(n / 60) + " min" : n < 86400 ? (int)(n / 3600) + " h" : d.Value.ToLocalTime().ToString("MMM d");
        }

        /// <summary>The time in a conversation: "4:49 PM", with the day when it is not from the last 20 hours.</summary>
        public static string Time(string s, DateTime now)
        {
            var d = Date(s);
            if (d == null) return "";
            string t = d.Value.ToLocalTime().ToString("t");
            return (now - d.Value).TotalSeconds < 72000 ? t : t + ", " + d.Value.ToLocalTime().ToString("MMM d");
        }
    }

    /// <summary>settings.json: what the person can set. A missing file or a missing key gives the default.</summary>
    public class Settings
    {
        public string PointKey;
        public int? DebounceSeconds;
        public bool Picture = true;
        public bool TextExcerpt = true;
        public string KitDir;
        public string DictationEngine;   // "superwhisper" or "wisprflow": the app that hears the person. null: no mic button
        public string DictationKey;      // the key that app listens for (same written form as point_key), pressed by the mic button
        public string CardText;          // "system" (default), "larger" or "largest"
        public string Appearance;        // "" (System, default), "light" or "dark"
        public string Agent;             // the AI that does the work (an id of AgentLinks). null: Claude
        public string AgentFolder;       // the project that another AI gets a copy of
        /// <summary>The mic button shows only when an app and a valid key are both set.</summary>
        public bool MicReady { get { return DictationEngine != null && DictationKey != null && Telic.PointKey.Parse(DictationKey) != null; } }
        public int Wait { get { return Math.Min(Math.Max(DebounceSeconds ?? 20, 1), 600); } }

        /// <summary>The range of the Settings window. The file itself may hold 1 to 600.</summary>
        public static int ClampWait(int v) { return Math.Min(Math.Max(v, 5), 600); }

        /// <summary>Write the file whole and keep the keys this class does not know (kit_dir stays). A damaged file throws and is not changed.</summary>
        public void Save(string path)
        {
            var d = Store.ReadObject(path);
            if (PointKey != null) d["point_key"] = PointKey; else d.Remove("point_key");
            if (DebounceSeconds != null) d["debounce_seconds"] = DebounceSeconds.Value;
            d["picture"] = Picture; d["text_excerpt"] = TextExcerpt;
            if (DictationEngine != null) d["dictation_engine"] = DictationEngine; else d.Remove("dictation_engine");
            if (DictationKey != null) d["dictation_key"] = DictationKey; else d.Remove("dictation_key");
            if (CardTextSize.Normalize(CardText) != "system") d["card_text"] = CardTextSize.Normalize(CardText); else d.Remove("card_text");
            if (AppearanceRule.Normalize(Appearance).Length > 0) d["appearance"] = Appearance; else d.Remove("appearance");
            if (Agent != null) d["agent"] = Agent; else d.Remove("agent");
            if (AgentFolder != null) d["agent_folder"] = AgentFolder; else d.Remove("agent_folder");
            Store.WriteAtomic(path, Json.Write(d));
        }

        public static Settings FromJson(string text)
        {
            var s = new Settings();
            var d = Json.Obj(Json.Parse(text ?? ""));
            if (d == null) return s;
            object v;
            if (d.TryGetValue("point_key", out v)) s.PointKey = v as string;
            if (d.TryGetValue("debounce_seconds", out v) && (v is int || v is long || v is double || v is decimal)) s.DebounceSeconds = Convert.ToInt32(v);
            if (d.TryGetValue("picture", out v) && v is bool) s.Picture = (bool)v;
            if (d.TryGetValue("text_excerpt", out v) && v is bool) s.TextExcerpt = (bool)v;
            if (d.TryGetValue("kit_dir", out v)) s.KitDir = v as string;
            if (d.TryGetValue("dictation_engine", out v) && (v as string == "superwhisper" || v as string == "wisprflow")) s.DictationEngine = (string)v;
            if (d.TryGetValue("dictation_key", out v)) s.DictationKey = v as string;
            if (d.TryGetValue("card_text", out v)) s.CardText = CardTextSize.Normalize(v as string);
            if (d.TryGetValue("appearance", out v)) s.Appearance = AppearanceRule.Normalize(v as string);
            if (d.TryGetValue("agent", out v) && !string.IsNullOrEmpty(v as string) && (string)v != "claude") s.Agent = (string)v;
            if (d.TryGetValue("agent_folder", out v)) s.AgentFolder = v as string;
            return s;
        }
    }

    /// <summary>The wait before the batch goes. Pure: the app calls Tick once a second.</summary>
    public class Wait
    {
        public enum Kind { Idle, Paused, Manual, Counting, Fire }
        public class State
        {
            public Kind Kind; public int Seconds;
            public override string ToString() { return Kind == Kind.Counting ? "Counting(" + Seconds + ")" : Kind.ToString(); }
        }
        /// <summary>Null: the notes go only when the person presses Send.</summary>
        public int? Seconds { get; private set; }
        DateTime? deadline;
        public Wait(int? seconds) { Seconds = seconds; }

        public void Restart(DateTime now) { deadline = Seconds == null ? (DateTime?)null : now.AddSeconds(Seconds.Value); }

        /// <summary>A new Send after choice counts at once: the full new wait starts.</summary>
        public void Change(int? s, DateTime now) { if (s != Seconds) { Seconds = s; Restart(now); } }

        public State Tick(DateTime now, int count, bool busy)
        {
            if (count == 0) { deadline = null; return new State { Kind = Kind.Idle }; }
            if (busy) { deadline = null; return new State { Kind = Kind.Paused }; }
            if (Seconds == null) return new State { Kind = Kind.Manual };
            if (deadline == null) Restart(now);
            double left = (deadline.Value - now).TotalSeconds;
            if (left <= 0) { deadline = null; return new State { Kind = Kind.Fire }; }
            return new State { Kind = Kind.Counting, Seconds = (int)Math.Ceiling(left) };
        }
    }
}
