using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Web.Script.Serialization;

namespace ClaudeIsland
{
    /// <summary>Small JSON helpers over JavaScriptSerializer (ships with .NET Framework, no dependencies).</summary>
    internal static class Json
    {
        static readonly JavaScriptSerializer Ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 100 };

        public static Dictionary<string, object> ParseObject(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            try { return Ser.DeserializeObject(text) as Dictionary<string, object>; }
            catch { return null; }
        }

        public static string Write(object o) { return Ser.Serialize(o); }

        public static string Str(IDictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return null;
            return v as string ?? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
        }

        public static bool Bool(IDictionary<string, object> d, string key, bool fallback)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return fallback;
            if (v is bool) return (bool)v;
            return fallback;
        }

        public static int Int(IDictionary<string, object> d, string key, int fallback)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture); } catch { return fallback; }
        }

        public static Dictionary<string, object> Obj(IDictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v)) return null;
            return v as Dictionary<string, object>;
        }

        public static List<object> Arr(IDictionary<string, object> d, string key)
        {
            object v;
            List<object> list = new List<object>();
            if (d == null || !d.TryGetValue(key, out v) || v == null) return list;
            IEnumerable e = v as IEnumerable;
            if (e == null || v is string) return list;
            foreach (object o in e) list.Add(o);
            return list;
        }

        /// <summary>Indented JSON, used when editing the user's Claude settings so the file stays readable.</summary>
        public static string Pretty(object value)
        {
            StringBuilder sb = new StringBuilder();
            WritePretty(sb, value, 0);
            sb.Append('\n');
            return sb.ToString();
        }

        static void WritePretty(StringBuilder sb, object v, int depth)
        {
            IDictionary<string, object> dict = v as IDictionary<string, object>;
            if (dict != null)
            {
                if (dict.Count == 0) { sb.Append("{}"); return; }
                sb.Append("{\n");
                int i = 0;
                foreach (KeyValuePair<string, object> kv in dict)
                {
                    sb.Append(' ', (depth + 1) * 2).Append(Ser.Serialize(kv.Key)).Append(": ");
                    WritePretty(sb, kv.Value, depth + 1);
                    if (++i < dict.Count) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', depth * 2).Append('}');
                return;
            }
            IEnumerable list = v as IEnumerable;
            if (list != null && !(v is string))
            {
                List<object> items = new List<object>();
                foreach (object o in list) items.Add(o);
                if (items.Count == 0) { sb.Append("[]"); return; }
                sb.Append("[\n");
                for (int i = 0; i < items.Count; i++)
                {
                    sb.Append(' ', (depth + 1) * 2);
                    WritePretty(sb, items[i], depth + 1);
                    if (i < items.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', depth * 2).Append(']');
                return;
            }
            sb.Append(Ser.Serialize(v));
        }
    }
}
