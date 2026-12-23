using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LR2.AI.LLM
{
    /// <summary>One value of a JSON text.</summary>
    public sealed class LlmNode
    {
        public enum Kind { Null, Bool, Number, Text, List, Object }

        public Kind kind;
        public bool flag;
        public double number;
        public string text = "";
        public readonly List<LlmNode> items = new List<LlmNode>();
        public readonly List<KeyValuePair<string, LlmNode>> members = new List<KeyValuePair<string, LlmNode>>();

        public bool IsObject => kind == Kind.Object;
        public bool IsList => kind == Kind.List;

        /// <summary>The member with this name, whatever the case of its letters; null when there is none.</summary>
        public LlmNode Get(string name)
        {
            foreach (var m in members)
                if (string.Equals(m.Key.Trim(), name, StringComparison.OrdinalIgnoreCase)) return m.Value;
            return null;
        }

        /// <summary>The value as text ("" for a list or an object).</summary>
        public string AsText()
        {
            switch (kind)
            {
                case Kind.Text: return text;
                case Kind.Number: return number.ToString("0.###", CultureInfo.InvariantCulture);
                case Kind.Bool: return flag ? "true" : "false";
                default: return "";
            }
        }

        /// <summary>A number, also when it stands in a text like "12 s" or "40%".</summary>
        public bool AsNumber(out double v)
        {
            v = 0;
            if (kind == Kind.Number) { v = number; return true; }
            if (kind != Kind.Text) return false;
            int i = 0;
            while (i < text.Length && !char.IsDigit(text[i])) i++;
            if (i == text.Length) return false;
            int from = i > 0 && text[i - 1] == '-' ? i - 1 : i;
            while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '.')) i++;
            return double.TryParse(text.Substring(from, i - from).TrimEnd('.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }
    }

    /// <summary>
    /// Reads the JSON a language model writes, not only correct JSON: words around it, code fences, thinking blocks, comments, single
    /// or curly quotes, names without quotes, quotes inside a text, a comma too many, and an answer that was cut off in the middle.
    /// What can be read is kept.
    /// </summary>
    public static class LlmJson
    {
        private const int MaxDepth = 24;

        // ------------------------------------------------------------------ writing
        /// <summary>A text made ready to stand between quotes.</summary>
        public static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length + 16);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        public static string Number(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? "null" : v.ToString("0.###", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ reading
        /// <summary>Every object and list that stands in the text on its own, in their order.</summary>
        public static List<LlmNode> ReadAll(string text, out bool cutOff)
        {
            var found = new List<LlmNode>();
            cutOff = false;
            if (string.IsNullOrEmpty(text)) return found;
            text = WithoutThinking(text);
            var r = new Reader(text);
            while (found.Count < 64)
            {
                while (!r.End && r.Here != '{' && r.Here != '[') r.at++;
                if (r.End) break;
                var n = r.Value(0);
                if (n != null && (n.IsObject || n.IsList)) found.Add(n);
            }
            cutOff = r.cut;
            return found;
        }

        /// <summary>The first object of the text, or null.</summary>
        public static LlmNode ReadObject(string text)
        {
            foreach (var n in ReadAll(text, out _)) if (n.IsObject) return n;
            return null;
        }

        /// <summary>Some models put what they think into the answer. Only the part after it counts, as long as there is JSON in it.</summary>
        private static string WithoutThinking(string text)
        {
            int end = text.LastIndexOf("</think>", StringComparison.OrdinalIgnoreCase);
            if (end < 0) return text;
            string rest = text.Substring(end + 8);
            return rest.IndexOf('{') >= 0 ? rest : text;
        }

        private sealed class Reader
        {
            private readonly string _s;
            public int at;
            public bool cut;

            public Reader(string s) => _s = s;
            public bool End => at >= _s.Length;
            public char Here => _s[at];

            private void Skip()
            {
                while (!End)
                {
                    char c = Here;
                    if (char.IsWhiteSpace(c) || c == '\uFEFF' || c == '\u200B') { at++; continue; }
                    if (c == '/' && at + 1 < _s.Length && _s[at + 1] == '/')
                    {
                        while (!End && Here != '\n') at++;
                        continue;
                    }
                    if (c == '/' && at + 1 < _s.Length && _s[at + 1] == '*')
                    {
                        int close = _s.IndexOf("*/", at + 2, StringComparison.Ordinal);
                        at = close < 0 ? _s.Length : close + 2;
                        continue;
                    }
                    break;
                }
            }

            private static char Closing(char c)
            {
                switch (c)
                {
                    case '"': return '"';
                    case '\'': return '\'';
                    case '`': return '`';
                    case '\u201C': case '\u201D': case '\u201E': return '\u201D';
                    case '\u2018': case '\u2019': return '\u2019';
                    default: return '\0';
                }
            }

            public LlmNode Value(int depth)
            {
                Skip();
                if (End) { cut = true; return null; }
                if (depth > MaxDepth) { at = _s.Length; cut = true; return null; }
                char c = Here;
                if (c == '{') return Object(depth);
                if (c == '[') return List(depth);
                if (Closing(c) != '\0') return new LlmNode { kind = LlmNode.Kind.Text, text = Text() };
                return Bare();
            }

            private LlmNode Object(int depth)
            {
                var n = new LlmNode { kind = LlmNode.Kind.Object };
                at++;
                while (true)
                {
                    Skip();
                    if (End) { cut = true; return n; }
                    char c = Here;
                    if (c == '}') { at++; return n; }
                    if (c == ',' || c == ';') { at++; continue; }
                    if (c == ']') return n;                          // a bracket too many or a brace too few: the list goes on outside
                    if (c == '{')                                    // an object without a name
                    {
                        var inner = Object(depth + 1);
                        n.members.Add(new KeyValuePair<string, LlmNode>("", inner));
                        continue;
                    }
                    string key = Closing(c) != '\0' ? Text() : BareKey();
                    Skip();
                    if (End) { cut = true; return n; }
                    if (Here == ':' || Here == '=')
                    {
                        at++;
                        if (!End && Here == '>') at++;
                        Skip();
                        if (!End && (Here == ',' || Here == '}')) { n.members.Add(new KeyValuePair<string, LlmNode>(key, new LlmNode())); continue; }
                        var v = Value(depth + 1);
                        if (v == null) return n;
                        n.members.Add(new KeyValuePair<string, LlmNode>(key, v));
                    }
                    else if (key.Length == 0) at++;                  // nothing of JSON here: go on behind it
                }
            }

            private LlmNode List(int depth)
            {
                var n = new LlmNode { kind = LlmNode.Kind.List };
                at++;
                while (true)
                {
                    Skip();
                    if (End) { cut = true; return n; }
                    char c = Here;
                    if (c == ']') { at++; return n; }
                    if (c == ',' || c == ';') { at++; continue; }
                    if (c == '}') return n;
                    int before = at;
                    var v = Value(depth + 1);
                    if (v == null) return n;
                    n.items.Add(v);
                    if (at == before) at++;
                }
            }

            private string BareKey()
            {
                int from = at;
                while (!End)
                {
                    char c = Here;
                    if (c == ':' || c == '=' || c == ',' || c == '}' || c == ']' || c == '{' || c == '[' || c == '\n') break;
                    at++;
                }
                return _s.Substring(from, at - from).Trim();
            }

            private LlmNode Bare()
            {
                int from = at;
                while (!End)
                {
                    char c = Here;
                    if (c == ',' || c == '}' || c == ']' || c == '\n' || c == '{' || c == '[') break;
                    at++;
                }
                string w = _s.Substring(from, at - from).Trim();
                if (w.Length == 0 || w == "None") return new LlmNode();      // "none" in small letters is a word of the plan
                switch (w.ToLowerInvariant())
                {
                    case "true": return new LlmNode { kind = LlmNode.Kind.Bool, flag = true };
                    case "false": return new LlmNode { kind = LlmNode.Kind.Bool };
                    case "null": case "nan": case "undefined": return new LlmNode();
                }
                if (double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    return new LlmNode { kind = LlmNode.Kind.Number, number = d };
                return new LlmNode { kind = LlmNode.Kind.Text, text = w };
            }

            /// <summary>A quoted text. A quote ends it only when what follows belongs to JSON, so a quote inside the text does no harm.</summary>
            private string Text()
            {
                char open = Here, close = Closing(open);
                at++;
                var sb = new StringBuilder();
                while (!End)
                {
                    char c = Here;
                    if (c == '\\' && at + 1 < _s.Length)
                    {
                        char e = _s[at + 1];
                        at += 2;
                        switch (e)
                        {
                            case 'n': sb.Append('\n'); break;
                            case 't': sb.Append('\t'); break;
                            case 'r': sb.Append('\r'); break;
                            case 'b': case 'f': break;
                            case 'u':
                                if (at + 4 <= _s.Length && ushort.TryParse(_s.Substring(at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort u))
                                {
                                    sb.Append((char)u);
                                    at += 4;
                                }
                                break;
                            default: sb.Append(e); break;
                        }
                        continue;
                    }
                    if (c == close || (open == '\u201C' && c == '"'))
                    {
                        if (EndsText()) { at++; return sb.ToString(); }
                    }
                    sb.Append(c);
                    at++;
                }
                cut = true;
                return sb.ToString();
            }

            private bool EndsText()
            {
                int i = at + 1;
                while (i < _s.Length && char.IsWhiteSpace(_s[i])) i++;
                if (i >= _s.Length) return true;
                char c = _s[i];
                if (c == ':' || c == '}' || c == ']') return true;
                if (c == '/' || c == '`') return true;
                if (c != ',') return c == '"' && LooksLikeName(i);   // a comma was forgotten between two members
                // a comma: the end of the text, unless plain words go on behind it
                i++;
                while (i < _s.Length && char.IsWhiteSpace(_s[i])) i++;
                if (i >= _s.Length) return true;
                char d = _s[i];
                return Closing(d) != '\0' || d == '{' || d == '[' || d == '}' || d == ']' || d == '-' || char.IsDigit(d) || LooksLikeBareName(i) ||
                       Starts(i, "true") || Starts(i, "false") || Starts(i, "null") || Starts(i, "//") || Starts(i, "/*");
            }

            private bool Starts(int i, string word) => string.CompareOrdinal(_s, i, word, 0, word.Length) == 0;

            private bool LooksLikeName(int quoteAt)
            {
                int close = _s.IndexOf('"', quoteAt + 1);
                if (close < 0 || close - quoteAt > 40) return false;
                int i = close + 1;
                while (i < _s.Length && char.IsWhiteSpace(_s[i])) i++;
                return i < _s.Length && _s[i] == ':';
            }

            private bool LooksLikeBareName(int i)
            {
                int from = i;
                while (i < _s.Length && (char.IsLetterOrDigit(_s[i]) || _s[i] == '_')) i++;
                if (i == from || i - from > 30) return false;
                while (i < _s.Length && _s[i] == ' ') i++;
                return i < _s.Length && _s[i] == ':';
            }
        }
    }
}
