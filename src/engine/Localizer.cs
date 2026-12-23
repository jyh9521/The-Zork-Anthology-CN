using System.Collections.Generic;
using System.Text;

namespace ZorkCN
{
    /// <summary>
    /// 把解释器的打印事件换成中文。译文里的 {a} 表示在下一个物件名前加“一”和量词，
    /// {>x} 表示在下一个物件名后加 x，{} 不输出任何内容，用来写只剩空格的译文。
    /// </summary>
    public sealed class Localizer
    {
        readonly LocaleData data;
        readonly StringBuilder line = new StringBuilder();
        string after = "";
        bool classifier;
        int classifierAt;
        public bool English;
        /// <summary>上一条中文指令里，英文单词在输入缓冲区的位置 → 玩家写的中文。</summary>
        public Dictionary<int, KeyValuePair<string, string>> Typed = new Dictionary<int, KeyValuePair<string, string>>();
        /// <summary>没有译文的文本，自动测试用来发现缺漏。</summary>
        public readonly HashSet<string> Missing = new HashSet<string>();
        readonly int wordLength;

        public Localizer(LocaleData data)
        {
            this.data = data;
            string n;
            wordLength = data.Info.TryGetValue("word_length", out n) ? int.Parse(n) : 6;
        }
        /// <summary>给写进内存的文本或上部窗口另开一个，共用玩家输入和缺漏记录。</summary>
        public Localizer(LocaleData data, Localizer parent) : this(data)
        {
            Missing = parent.Missing;
            Typed = parent.Typed;
            English = parent.English;
        }

        /// <summary>返回可以显示的文本；中文按行缓冲，未满一行时返回空串。</summary>
        public string Add(TextKind kind, int site, int id, string text)
        {
            if (English) { if (Hold) { line.Append(text); return ""; } return text; }
            switch (kind)
            {
                case TextKind.NewLine: line.Append('\n'); break;
                case TextKind.Char:
                    {
                        string c;
                        if (data.Strings.TryGetValue(site, out c) && c.IndexOf('{') >= 0) { Template(site, text, false); break; }
                        line.Append(c != null ? (c == "=" ? text : c) : data.Tables.TryGetValue("char " + text, out c) ? c : text);
                        break;
                    }
                case TextKind.Ram:
                    {
                        string c;
                        Noun(data.Tables.TryGetValue(text.Trim().ToLowerInvariant(), out c) ? c : text);
                        break;
                    }
                case TextKind.Number: line.Append(text); break;
                case TextKind.Inline:
                case TextKind.Packed: Template(id, text, kind == TextKind.Packed); break;
                case TextKind.Object: Object(id, text); break;
                case TextKind.Word:
                    string own;
                    if (data.Strings.TryGetValue(site, out own) && own.IndexOf('=') > 0)
                        foreach (string pair in own.Split('|')) { if (pair.StartsWith(text.Trim() + "=")) own = pair.Substring(pair.IndexOf('=') + 1); }
                    if (own != null) { if (own.EndsWith("的")) line.Append(own); else if (own.IndexOf('{') < 0) Noun(own); else Template(site, text, false); }
                    else Noun(Word(text, data.PrepSites.Contains(site)));
                    break;
                case TextKind.TypedWord:
                    KeyValuePair<string, string> t;
                    Noun(Typed.TryGetValue(id, out t) && t.Key == text ? t.Value : Word(text, false));
                    break;
            }
            if (Hold) return "";
            int end = line.ToString().LastIndexOf('\n');
            if (end < 0) return "";
            string done = line.ToString(0, end + 1);
            line.Remove(0, end + 1);
            return Rewrite(done);
        }

        /// <summary>为真时 Add 不返回内容，全部留到 Flush 或 Take。</summary>
        public bool Hold;
        /// <summary>加入样式标记等不需要翻译的字符。</summary>
        public void Raw(string s) { line.Append(s); }
        /// <summary>取出现有内容，但保留“下一个物件名前加量词”等状态。</summary>
        public string Take() { string r = line.ToString(); line.Length = 0; return r; }

        /// <summary>取出尚未换行的内容，通常是输入提示符。</summary>
        public string Flush()
        {
            string r = English ? line.ToString() : Rewrite(line.ToString());
            line.Length = 0;
            after = "";
            classifier = false;
            return r;
        }

        /// <summary>phrase 为真时，整段当作名词短语：前一段用 {&gt;x} 留下的字接在它后面。</summary>
        void Template(int id, string text, bool phrase)
        {
            string s;
            if (!data.Strings.TryGetValue(id, out s)) { Missing.Add(id.ToString("x5") + " " + text); s = text; }
            int p;
            if (after.Length > 0 && s.Length > 1 && char.IsLetter(s[0]) && s.IndexOf('{') < 0 && !s.EndsWith("的"))
            {
                int end = 0;
                while (end < s.Length && char.IsLetter(s[end])) end++;
                if (phrase || end < s.Length || s.Length < 7)
                {
                    Noun(s.Substring(0, end));
                    line.Append(s, end, s.Length - end);
                    return;
                }
            }
            while ((p = s.IndexOf('{')) >= 0)
            {
                int q = s.IndexOf('}', p);
                string tag = s.Substring(p + 1, q - p - 1);
                if (tag == "a") { classifier = true; classifierAt = line.Length + p; } else if (tag.Length > 0) after = tag.Substring(1);
                s = s.Remove(p, q - p + 1);
            }
            line.Append(s);
        }

        void Object(int id, string text)
        {
            string[] o;
            if (!data.Objects.TryGetValue(id, out o)) { Missing.Add("object " + id + " " + text); o = new[] { text, "" }; }
            if (classifier && o[1].Length > 0)
            {
                // 量词放在“生锈的”这类形容词前面。
                int last = line.Length - 1;
                while (last > 0 && line[last] == ' ') last--;
                bool adjective = classifierAt <= last && line[last] == '的';
                line.Insert(adjective ? classifierAt : line.Length, "一" + o[1]);
            }
            Noun(o[0]);
        }

        void Noun(string s)
        {
            line.Append(s).Append(after);
            after = "";
            classifier = false;
        }

        string Word(string text, bool prep)
        {
            string key = text.Trim().ToLowerInvariant(), r;
            // 共用词表按 6 个字母书写，第 5 版的词典保留 9 个字母，先查长的
            foreach (int n in new[] { wordLength, 6 })
            {
                if (key.Length > n) key = key.Substring(0, n);
                if (prep && data.Preps.TryGetValue(key, out r)) return r;
                if (data.Words.TryGetValue(key, out r) || data.Preps.TryGetValue(key, out r)) return r;
            }
            foreach (var t in Typed.Values) if (t.Value.Length > 0 && string.Equals(t.Key, text.Trim(), System.StringComparison.OrdinalIgnoreCase)) return t.Value;
            return text;
        }

        string Rewrite(string s)
        {
            if (data.Rewrites.Count == 0 || s.Length == 0) return s;
            string[] lines = s.Split('\n');
            for (int i = 0; i < lines.Length; i++)
                foreach (var r in data.Rewrites) lines[i] = r.Key.Replace(lines[i], r.Value);
            return string.Join("\n", lines);
        }
    }
}
