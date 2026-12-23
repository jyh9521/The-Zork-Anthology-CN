using System.Collections.Generic;
using System.Text;

namespace ZorkCN
{
    /// <summary>
    /// 把解释器的打印事件换成中文。译文里的 {a} 表示在下一个物件名前加“一”和量词，
    /// {>x} 表示在下一个物件名后加 x。
    /// </summary>
    public sealed class Localizer
    {
        readonly LocaleData data;
        readonly StringBuilder line = new StringBuilder();
        string after = "";
        bool classifier;
        public bool English;
        /// <summary>上一条中文指令里，英文单词在输入缓冲区的位置 → 玩家写的中文。</summary>
        public Dictionary<int, KeyValuePair<string, string>> Typed = new Dictionary<int, KeyValuePair<string, string>>();
        /// <summary>没有译文的文本，自动测试用来发现缺漏。</summary>
        public readonly HashSet<string> Missing = new HashSet<string>();

        public Localizer(LocaleData data) { this.data = data; }

        /// <summary>返回可以显示的文本；中文按行缓冲，未满一行时返回空串。</summary>
        public string Add(TextKind kind, int site, int id, string text)
        {
            if (English) return text;
            switch (kind)
            {
                case TextKind.NewLine: line.Append('\n'); break;
                case TextKind.Char: line.Append(text); break;
                case TextKind.Number: line.Append(text); break;
                case TextKind.Inline:
                case TextKind.Packed: Template(id, text); break;
                case TextKind.Object: Object(id, text); break;
                case TextKind.Word: Noun(Word(text, data.PrepSites.Contains(site))); break;
                case TextKind.TypedWord:
                    KeyValuePair<string, string> t;
                    Noun(Typed.TryGetValue(id, out t) && t.Key == text ? t.Value : Word(text, false));
                    break;
            }
            int end = line.ToString().LastIndexOf('\n');
            if (end < 0) return "";
            string done = line.ToString(0, end + 1);
            line.Remove(0, end + 1);
            return Rewrite(done);
        }

        /// <summary>取出尚未换行的内容，通常是输入提示符。</summary>
        public string Flush()
        {
            string r = Rewrite(line.ToString());
            line.Length = 0;
            after = "";
            classifier = false;
            return r;
        }

        void Template(int id, string text)
        {
            string s;
            if (!data.Strings.TryGetValue(id, out s)) { Missing.Add(id.ToString("x5") + " " + text); s = text; }
            int p;
            while ((p = s.IndexOf('{')) >= 0)
            {
                int q = s.IndexOf('}', p);
                string tag = s.Substring(p + 1, q - p - 1);
                if (tag == "a") classifier = true; else after = tag.Substring(1);
                s = s.Remove(p, q - p + 1);
            }
            line.Append(s);
        }

        void Object(int id, string text)
        {
            string[] o;
            if (!data.Objects.TryGetValue(id, out o)) { Missing.Add("object " + id + " " + text); o = new[] { text, "" }; }
            if (classifier && o[1].Length > 0) line.Append('一').Append(o[1]);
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
            if (key.Length > 6) key = key.Substring(0, 6);
            if (prep && data.Preps.TryGetValue(key, out r)) return r;
            if (data.Words.TryGetValue(key, out r)) return r;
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
