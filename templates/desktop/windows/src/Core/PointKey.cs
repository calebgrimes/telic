using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Telic
{
    /// <summary>
    /// The Point key: the same rule as the web pages and scripts/embed_feedback.py.
    /// Ctrl, Alt or Meta (the Windows key) with a letter or digit, or F1 to F12. Shift may be added.
    /// A plain letter, Shift with a letter alone, or a doubled modifier is refused.
    /// </summary>
    public class PointKey
    {
        public bool Ctrl, Alt, Shift, Meta;
        public string Key;   // "P", "7", "F5"

        public static PointKey Default() { return new PointKey { Alt = true, Key = "C" }; }

        public string Text
        {
            get
            {
                var l = new List<string>();
                if (Ctrl) l.Add("Ctrl");
                if (Alt) l.Add("Alt");
                if (Shift) l.Add("Shift");
                if (Meta) l.Add("Meta");
                l.Add(Key);
                return string.Join("+", l.ToArray());
            }
        }

        /// <summary>Empty gives the default. Anything else that is not valid gives null.</summary>
        public static PointKey Parse(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0 || s.StartsWith("${")) return Default();
            var parts = new List<string>();
            foreach (var p in s.Split('+')) parts.Add(p.Trim());
            string key = parts[parts.Count - 1].ToUpperInvariant();
            parts.RemoveAt(parts.Count - 1);
            var k = new PointKey { Key = key };
            var got = new HashSet<string>();
            foreach (var m in parts)
            {
                string n;
                switch (m.ToLowerInvariant())
                {
                    case "ctrl": case "control": n = "Ctrl"; break;
                    case "alt": case "option": case "opt": n = "Alt"; break;
                    case "meta": case "cmd": case "command": case "win": case "windows": n = "Meta"; break;
                    case "shift": n = "Shift"; break;
                    default: return null;
                }
                if (!got.Add(n)) return null;
                if (n == "Ctrl") k.Ctrl = true; else if (n == "Alt") k.Alt = true; else if (n == "Shift") k.Shift = true; else k.Meta = true;
            }
            bool isF = Regex.IsMatch(key, "^F([1-9]|1[0-2])$");
            bool isChar = Regex.IsMatch(key, "^[A-Z0-9]$");
            if (isF || (isChar && (k.Ctrl || k.Alt || k.Meta))) return k;
            return null;
        }

        /// <summary>The key a person pressed in the Settings window ("K", "7", "F5") with the modifiers held. Null when the rule refuses it.</summary>
        public static PointKey FromPress(bool ctrl, bool alt, bool shift, string key)
        {
            return Parse((ctrl ? "Ctrl+" : "") + (alt ? "Alt+" : "") + (shift ? "Shift+" : "") + key);
        }

        /// <summary>RegisterHotKey modifier mask: MOD_ALT 1, MOD_CONTROL 2, MOD_SHIFT 4, MOD_WIN 8.</summary>
        public uint Modifiers { get { return (uint)((Alt ? 1 : 0) | (Ctrl ? 2 : 0) | (Shift ? 4 : 0) | (Meta ? 8 : 0)); } }

        /// <summary>The virtual key code: A-Z 0x41.., 0-9 0x30.., F1 0x70...</summary>
        public uint VirtualKey
        {
            get
            {
                if (Key.Length == 1) return (uint)Key[0];   // the VK code of A-Z and 0-9 is the ASCII code
                return (uint)(0x70 + int.Parse(Key.Substring(1)) - 1);
            }
        }
    }

    /// <summary>
    /// The Point key the Telic pages share: "kit.pointKey" in %USERPROFILE%\.telic\settings.json. The pages keep each value as
    /// JSON text, so the key is a JSON string inside a string ("\"Ctrl+Alt+K\""). A missing file, bad JSON or an empty value gives null.
    /// </summary>
    public static class SharedSettings
    {
        /// <summary>The shared file. TELIC_SHARED_SETTINGS replaces the path (tests).</summary>
        public static string Path()
        {
            string e = Environment.GetEnvironmentVariable("TELIC_SHARED_SETTINGS");
            if (!string.IsNullOrEmpty(e)) return e;
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".telic", "settings.json");
        }

        public static string PointKey(string path)
        {
            try
            {
                var o = Json.Obj(Json.Parse(System.IO.File.ReadAllText(path)));
                string raw = o == null ? null : Json.Str(o, "kit.pointKey");
                if (raw == null) return null;
                string v = Json.Parse(raw) as string;
                return v == null || v.Trim().Length == 0 ? null : v;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Write the shared key as JSON text. Null or empty means the default. Every other key of the file stays. A damaged file throws and is not changed.</summary>
        public static void SetPointKey(string path, string text)
        {
            var d = Store.ReadObject(path);
            d["kit.pointKey"] = Json.Write(text ?? "");
            Store.WriteAtomic(path, Json.Write(d));
        }

        /// <summary>The shared key first, so a page and the overlay use one key. Then the overlay's own point_key.</summary>
        public static string Choose(string shared, string own) { return shared ?? own; }
    }
}
