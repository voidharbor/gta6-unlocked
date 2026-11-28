using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Gta6Ps5Launcher
{
    // A small JSON reader and writer that keeps key order and number text as they were,
    // so editing a few keys in another program's settings file leaves the rest untouched.
    internal sealed class JsonObject
    {
        public readonly List<KeyValuePair<string, object>> Items = new List<KeyValuePair<string, object>>();

        public object this[string key]
        {
            get { return TryGet(key, out object v) ? v : null; }
            set
            {
                for (int i = 0; i < Items.Count; i++)
                    if (Items[i].Key == key) { Items[i] = new KeyValuePair<string, object>(key, value); return; }
                Items.Add(new KeyValuePair<string, object>(key, value));
            }
        }

        public bool TryGet(string key, out object value)
        {
            foreach (var kv in Items)
                if (kv.Key == key) { value = kv.Value; return true; }
            value = null;
            return false;
        }
    }

    internal sealed class JsonNumber
    {
        public readonly string Raw;
        public JsonNumber(string raw) { Raw = raw; }
        public static JsonNumber Of(long v) => new JsonNumber(v.ToString(CultureInfo.InvariantCulture));
        public bool TryLong(out long v) => long.TryParse(Raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
    }

    internal sealed class JsonStyle
    {
        public string Indent = "  ";
        public string NewLine = "\n";
        public bool EnsureAscii;      // escape every non-ASCII character as \uXXXX (what Python writes)
        public bool TrailingNewLine;

        public static JsonStyle Python(string newLine, bool trailing) => new JsonStyle { Indent = "  ", NewLine = newLine, EnsureAscii = true, TrailingNewLine = trailing };
        public static JsonStyle Qt() => new JsonStyle { Indent = "    ", NewLine = "\n", EnsureAscii = false, TrailingNewLine = true };
    }

    internal static class MiniJson
    {
        public static object Parse(string text)
        {
            int i = 0;
            if (text.Length > 0 && text[0] == '﻿') i = 1;
            object v = ReadValue(text, ref i);
            SkipWs(text, ref i);
            if (i != text.Length) throw new FormatException("Extra text after JSON at " + i);
            return v;
        }

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        }

        static object ReadValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) throw new FormatException("Unexpected end of JSON");
            char c = s[i];
            if (c == '{') return ReadObject(s, ref i);
            if (c == '[') return ReadArray(s, ref i);
            if (c == '"') return ReadString(s, ref i);
            if (c == 't' && Match(s, i, "true")) { i += 4; return true; }
            if (c == 'f' && Match(s, i, "false")) { i += 5; return false; }
            if (c == 'n' && Match(s, i, "null")) { i += 4; return null; }
            if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber(s, ref i);
            throw new FormatException("Unexpected character '" + c + "' at " + i);
        }

        static bool Match(string s, int i, string word) => string.CompareOrdinal(s, i, word, 0, word.Length) == 0;

        static JsonObject ReadObject(string s, ref int i)
        {
            var o = new JsonObject();
            i++;
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return o; }
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != '"') throw new FormatException("Expected a key at " + i);
                string key = ReadString(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new FormatException("Expected ':' at " + i);
                i++;
                o.Items.Add(new KeyValuePair<string, object>(key, ReadValue(s, ref i)));
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; return o; }
                throw new FormatException("Expected ',' or '}' at " + i);
            }
        }

        static List<object> ReadArray(string s, ref int i)
        {
            var a = new List<object>();
            i++;
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return a; }
            while (true)
            {
                a.Add(ReadValue(s, ref i));
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; return a; }
                throw new FormatException("Expected ',' or ']' at " + i);
            }
        }

        static string ReadString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++;
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("Bad \\u escape");
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: throw new FormatException("Bad escape at " + i);
                }
            }
            throw new FormatException("Unterminated string");
        }

        static JsonNumber ReadNumber(string s, ref int i)
        {
            int start = i;
            if (s[i] == '-') i++;
            while (i < s.Length && "0123456789.eE+-".IndexOf(s[i]) >= 0) i++;
            string raw = s.Substring(start, i - start);
            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) throw new FormatException("Bad number " + raw);
            return new JsonNumber(raw);
        }

        public static string Write(object value, JsonStyle style)
        {
            var sb = new StringBuilder();
            WriteValue(sb, value, style, 0);
            if (style.TrailingNewLine) sb.Append(style.NewLine);
            return sb.ToString();
        }

        static void WriteValue(StringBuilder sb, object v, JsonStyle st, int depth)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case string str: WriteString(sb, str, st.EnsureAscii); break;
                case JsonNumber n: sb.Append(n.Raw); break;
                case int n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); break;
                case long n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); break;
                case double d: sb.Append(d.ToString("R", CultureInfo.InvariantCulture)); break;
                case JsonObject o:
                    if (o.Items.Count == 0) { sb.Append("{}"); break; }
                    sb.Append('{').Append(st.NewLine);
                    for (int k = 0; k < o.Items.Count; k++)
                    {
                        Pad(sb, st, depth + 1);
                        WriteString(sb, o.Items[k].Key, st.EnsureAscii);
                        sb.Append(": ");
                        WriteValue(sb, o.Items[k].Value, st, depth + 1);
                        if (k < o.Items.Count - 1) sb.Append(',');
                        sb.Append(st.NewLine);
                    }
                    Pad(sb, st, depth);
                    sb.Append('}');
                    break;
                case List<object> a:
                    if (a.Count == 0) { sb.Append("[]"); break; }
                    sb.Append('[').Append(st.NewLine);
                    for (int k = 0; k < a.Count; k++)
                    {
                        Pad(sb, st, depth + 1);
                        WriteValue(sb, a[k], st, depth + 1);
                        if (k < a.Count - 1) sb.Append(',');
                        sb.Append(st.NewLine);
                    }
                    Pad(sb, st, depth);
                    sb.Append(']');
                    break;
                default: throw new ArgumentException("Cannot write " + v.GetType().Name + " as JSON");
            }
        }

        static void Pad(StringBuilder sb, JsonStyle st, int depth)
        {
            for (int k = 0; k < depth; k++) sb.Append(st.Indent);
        }

        static void WriteString(StringBuilder sb, string s, bool ensureAscii)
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
                        if (c < 0x20 || (ensureAscii && c > 0x7E))
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        public static bool AsBool(object v, bool fallback) => v is bool b ? b : fallback;
        public static string AsString(object v, string fallback) => v is string s ? s : fallback;
        public static long AsLong(object v, long fallback) => v is JsonNumber n && n.TryLong(out long l) ? l : fallback;
    }
}
