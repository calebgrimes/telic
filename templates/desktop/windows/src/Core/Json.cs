using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Web.Script.Serialization;

namespace Telic
{
    /// <summary>Small JSON helper. Objects are Dictionary&lt;string, object&gt;, arrays are List&lt;object&gt;.</summary>
    public static class Json
    {
        /// <summary>Parse text. Returns null when the text is not JSON.</summary>
        public static object Parse(string text)
        {
            try
            {
                var s = new JavaScriptSerializer();
                s.MaxJsonLength = int.MaxValue;
                return Normalize(s.DeserializeObject(text));
            }
            catch (Exception) { return null; }
        }

        static object Normalize(object o)
        {
            var d = o as IDictionary<string, object>;
            if (d != null)
            {
                var r = new Dictionary<string, object>();
                foreach (var kv in d) r[kv.Key] = Normalize(kv.Value);
                return r;
            }
            var a = o as IEnumerable;
            if (a != null && !(o is string))
            {
                var l = new List<object>();
                foreach (var x in a) l.Add(Normalize(x));
                return l;
            }
            return o;
        }

        public static string Write(object o)
        {
            var sb = new StringBuilder();
            Emit(sb, o, 0);
            return sb.ToString();
        }

        static void Emit(StringBuilder sb, object o, int depth)
        {
            if (o == null) { sb.Append("null"); return; }
            if (o is bool) { sb.Append((bool)o ? "true" : "false"); return; }
            string str = o as string;
            if (str != null) { Quote(sb, str); return; }
            if (o is double || o is float || o is decimal)
            {
                double d = Convert.ToDouble(o, CultureInfo.InvariantCulture);
                if (d == Math.Floor(d) && Math.Abs(d) < 1e15) sb.Append(((long)d).ToString(CultureInfo.InvariantCulture));
                else sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            if (o is int || o is long || o is short || o is byte) { sb.Append(Convert.ToInt64(o, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)); return; }
            var dict = o as IDictionary<string, object>;
            if (dict != null)
            {
                if (dict.Count == 0) { sb.Append("{}"); return; }
                var keys = new List<string>(dict.Keys);
                keys.Sort(StringComparer.Ordinal);
                sb.Append("{\n");
                for (int i = 0; i < keys.Count; i++)
                {
                    sb.Append(' ', (depth + 1) * 1);
                    Quote(sb, keys[i]); sb.Append(": ");
                    Emit(sb, dict[keys[i]], depth + 1);
                    sb.Append(i < keys.Count - 1 ? ",\n" : "\n");
                }
                sb.Append(' ', depth * 1); sb.Append('}');
                return;
            }
            var list = o as IEnumerable;
            if (list != null)
            {
                var items = new List<object>();
                foreach (var x in list) items.Add(x);
                if (items.Count == 0) { sb.Append("[]"); return; }
                sb.Append("[\n");
                for (int i = 0; i < items.Count; i++)
                {
                    sb.Append(' ', (depth + 1) * 1);
                    Emit(sb, items[i], depth + 1);
                    sb.Append(i < items.Count - 1 ? ",\n" : "\n");
                }
                sb.Append(' ', depth * 1); sb.Append(']');
                return;
            }
            Quote(sb, Convert.ToString(o, CultureInfo.InvariantCulture));
        }

        /// <summary>One text, as JSON.stringify writes it.</summary>
        public static string Quote(string s) { var sb = new StringBuilder(); Quote(sb, s); return sb.ToString(); }

        static void Quote(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        // Typed readers for parsed objects.
        public static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }
        public static List<object> Arr(object o) { return o as List<object>; }
        public static string Str(object o, string key)
        {
            var d = Obj(o); object v;
            return d != null && d.TryGetValue(key, out v) ? v as string : null;
        }
        public static Dictionary<string, object> Dict(params object[] kv)
        {
            var d = new Dictionary<string, object>();
            for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1];
            return d;
        }
    }
}
