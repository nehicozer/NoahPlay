// ============================================================
//  NOAH PLAY - JSON minimo (config, cache e manifestos Epic)
// ============================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NoahPlay
{
    public static class Json
    {
        public static object Parse(string s)
        {
            int i = 0;
            return ParseValue(s, ref i);
        }

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        static string ParseString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++; // pula aspas inicial
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c == '\\' && i < s.Length)
                {
                    char e = s[i++];
                    if (e == 'n') sb.Append('\n');
                    else if (e == 'r') sb.Append('\r');
                    else if (e == 't') sb.Append('\t');
                    else if (e == 'b') sb.Append('\b');
                    else if (e == 'f') sb.Append('\f');
                    else if (e == 'u' && i + 4 <= s.Length)
                    {
                        int code;
                        if (int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code)) sb.Append((char)code);
                        i += 4;
                    }
                    else sb.Append(e);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static object ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{')
            {
                i++;
                var d = new Dictionary<string, object>();
                while (true)
                {
                    SkipWs(s, ref i);
                    if (i >= s.Length) break;
                    if (s[i] == '}') { i++; break; }
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] != '"') { i++; continue; }
                    string k = ParseString(s, ref i);
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ':') i++;
                    d[k] = ParseValue(s, ref i);
                }
                return d;
            }
            if (c == '[')
            {
                i++;
                var l = new List<object>();
                while (true)
                {
                    SkipWs(s, ref i);
                    if (i >= s.Length) break;
                    if (s[i] == ']') { i++; break; }
                    if (s[i] == ',') { i++; continue; }
                    l.Add(ParseValue(s, ref i));
                }
                return l;
            }
            if (c == '"') return ParseString(s, ref i);
            if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            int st = i;
            while (i < s.Length && "-+.eE0123456789".IndexOf(s[i]) >= 0) i++;
            double dv = 0;
            double.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out dv);
            if (i == st) i++; // seguranca contra loop infinito
            return dv;
        }

        public static string Escape(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c == '\\') sb.Append("\\\\");
                else if (c == '"') sb.Append("\\\"");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < ' ') sb.Append("\\u" + ((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        public static string Stringify(object o)
        {
            if (o == null) return "null";
            if (o is string) return "\"" + Escape((string)o) + "\"";
            if (o is bool) return ((bool)o) ? "true" : "false";
            if (o is int) return ((int)o).ToString(CultureInfo.InvariantCulture);
            if (o is long) return ((long)o).ToString(CultureInfo.InvariantCulture);
            if (o is double) return ((double)o).ToString("R", CultureInfo.InvariantCulture);
            var d = o as Dictionary<string, object>;
            if (d != null)
            {
                var sb = new StringBuilder();
                sb.Append("{");
                bool first = true;
                foreach (var kv in d)
                {
                    if (!first) sb.Append(",");
                    first = false;
                    sb.Append("\"" + Escape(kv.Key) + "\":");
                    sb.Append(Stringify(kv.Value));
                }
                sb.Append("}");
                return sb.ToString();
            }
            var l = o as List<object>;
            if (l != null)
            {
                var sb = new StringBuilder();
                sb.Append("[");
                for (int i = 0; i < l.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    sb.Append(Stringify(l[i]));
                }
                sb.Append("]");
                return sb.ToString();
            }
            return "null";
        }

        public static Dictionary<string, object> Obj(string s)
        {
            try { return Parse(s) as Dictionary<string, object>; } catch { return null; }
        }

        public static string S(Dictionary<string, object> d, string k, string def)
        {
            if (d == null) return def;
            object v;
            if (!d.TryGetValue(k, out v) || v == null) return def;
            string s = v as string;
            if (s != null) return s;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static int I(Dictionary<string, object> d, string k, int def)
        {
            if (d == null) return def;
            object v;
            if (!d.TryGetValue(k, out v) || v == null) return def;
            try { return (int)Math.Round(Convert.ToDouble(v, CultureInfo.InvariantCulture)); } catch { return def; }
        }

        public static long L(Dictionary<string, object> d, string k, long def)
        {
            if (d == null) return def;
            object v;
            if (!d.TryGetValue(k, out v) || v == null) return def;
            try { return (long)Math.Round(Convert.ToDouble(v, CultureInfo.InvariantCulture)); } catch { return def; }
        }

        public static List<object> GetList(Dictionary<string, object> d, string k)
        {
            if (d == null) return null;
            object v;
            if (!d.TryGetValue(k, out v)) return null;
            return v as List<object>;
        }

        public static Dictionary<string, object> GetDict(Dictionary<string, object> d, string k)
        {
            if (d == null) return null;
            object v;
            if (!d.TryGetValue(k, out v)) return null;
            return v as Dictionary<string, object>;
        }
    }
}
