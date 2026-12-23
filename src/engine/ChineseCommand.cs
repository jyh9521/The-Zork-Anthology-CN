using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace ZorkCN
{
    /// <summary>把玩家的中文指令换成游戏能读懂的英文，并记录每个英文单词对应的中文。</summary>
    public sealed class ChineseCommand
    {
        public sealed class Result
        {
            /// <summary>英文指令；Error 非空时无效。</summary>
            public string English = "";
            public string Error;
            /// <summary>英文单词在输入缓冲区的偏移 → (英文单词, 中文)。</summary>
            public Dictionary<int, KeyValuePair<string, string>> Origin = new Dictionary<int, KeyValuePair<string, string>>();
        }

        sealed class Pattern
        {
            public Regex Lazy, Greedy; public string English, First, Source;
            public readonly Dictionary<int, Regex> Fixed = new Dictionary<int, Regex>();
        }
        struct Token { public string Word, Chinese; }

        const string Determiner = "^(?:这里的|那里的|地上的|我的|你的|他的|它的|身上的|手里的|手中的)?(?:[这那]?[一两]?(?:个|把|张|只|盏|根|扇|本|支|瓶|块|颗|条|件|份|些|座|棵|具|枚|对|堆|台|艘|面|幅)|[这那])?";
        static readonly Regex Cjk = new Regex(@"[\u3400-\u9fff]");
        static readonly Regex Ascii = new Regex(@"^[a-z0-9$][a-z0-9' \-]*$");
        readonly LocaleData data;
        readonly List<Pattern> patterns = new List<Pattern>();
        string unknown;
        /// <summary>玩家所在房间的编号。名词表里写成“石板@146”的说法只在这个房间有效，优先于没有编号的说法。</summary>
        public int Room;

        public ChineseCommand(LocaleData data)
        {
            this.data = data;
            foreach (var c in data.Commands)
            {
                string q = c.Key.Replace("{CMD}", "(?<C>.+?)");
                patterns.Add(new Pattern
                {
                    Lazy = new Regex("^(?:" + q.Replace("{A}", "(?<A>.+?)").Replace("{B}", "(?<B>.+?)") + ")$", RegexOptions.CultureInvariant),
                    Greedy = new Regex("^(?:" + q.Replace("{A}", "(?<A>.+)").Replace("{B}", "(?<B>.+)") + ")$", RegexOptions.CultureInvariant),
                    English = c.Value,
                    Source = q,
                    First = q.Contains("{A}") && q.Contains("{B}") ? q.IndexOf("{A}") < q.IndexOf("{B}") ? "A" : "B" : null
                });
            }
        }

        public static bool IsChinese(string s) { return Cjk.IsMatch(s); }

        /// <summary>全角字符转半角，去掉汉字之间的空格和句末语气词。</summary>
        static string Normalize(string s)
        {
            var b = new StringBuilder();
            foreach (char c in s.Trim())
            {
                if (c == '\u3000') b.Append(' ');
                else if (c >= '\uff01' && c <= '\uff5e' && c != '，' && c != '；' && c != '：') b.Append((char)(c - 0xfee0));
                else b.Append(c);
            }
            s = b.ToString().ToLowerInvariant();
            s = Regex.Replace(s, @"(?<=[\u3000-\u9fff，；：]) +| +(?=[\u3000-\u9fff，；：])", "");
            return s;
        }

        const string Step = @"(?:[，,、.。;；\s]|再|然后|接着)*(?:向|往|朝)?(?<D>东北|东南|西北|西南|东|南|西|北)(?:边|方|面)?(?:方向)?(?:走|移动|跳)?(?:(?<N>[0-9一两二三四五六七八])(?:步|格|次))?";
        static readonly Regex StepList = new Regex("^(?<A>[^，,、.。;；：]+)[，,：](?:" + Step + ")+[.。]?$", RegexOptions.CultureInvariant);
        static readonly Regex OneStep = new Regex("\\G" + Step, RegexOptions.CultureInvariant);

        /// <summary>让别人连续走几步：“骑士，向北两格，再向西一格”改成“骑士，北.北.西”。</summary>
        static string Steps(string s)
        {
            Match m = StepList.Match(s);
            if (!m.Success || (m.Groups["D"].Captures.Count < 2 && m.Groups["N"].Captures.Count == 0)) return s;
            if (Regex.IsMatch(m.Groups["A"].Value, "^(?:向|往|朝)?(?:走)?[东南西北]")) return s;
            var b = new StringBuilder();
            for (Match x = OneStep.Match(s, m.Groups["A"].Length + 1); x.Success; x = x.NextMatch())
            {
                int n = x.Groups["N"].Success ? Number(x.Groups["N"].Value) : 1;
                for (int i = 0; i < n && i < 9; i++) b.Append(b.Length > 0 ? "." : "").Append(x.Groups["D"].Value);
            }
            return m.Groups["A"].Value + "，" + b;
        }

        public Result Translate(string input)
        {
            var r = new Result();
            var tokens = new List<Token>();
            foreach (string part in Regex.Split(Steps(Normalize(input)), @"[。.；;!?]+|(?:[，,]\s*)?(?:然后|接着|随后|之后再)[，,]?"))
            {
                string s = part.Trim(' ', '，', ',');
                if (s.Length == 0) continue;
                unknown = null;
                if (tokens.Count > 0) tokens.Add(new Token { Word = "." });
                List<Token> t = Sequence(s, true) ?? Command(s, 0) ?? Sequence(s, false);
                if (t == null)
                {
                    r.Error = unknown != null ? "我不认识“" + unknown + "”这个词。" : "我看不懂“" + s + "”这句话。";
                    return r;
                }
                if (t.Count > 0 && t[0].Word == "!use")
                {
                    r.Error = "要怎么用？请说得具体些，例如“用剑攻击巨魔”。";
                    return r;
                }
                tokens.AddRange(t);
            }
            var b = new StringBuilder();
            foreach (Token t in tokens)
            {
                if (b.Length > 0 && t.Word != "." && t.Word != ",") b.Append(' ');
                if (t.Chinese != null) r.Origin[b.Length + 1] = new KeyValuePair<string, string>(t.Word, t.Chinese);
                b.Append(t.Word);
            }
            r.English = b.ToString();
            if (r.English.Length == 0) r.Error = "你说什么？";
            return r;
        }

        /// <summary>逗号隔开的多条指令，例如“拿剑，开灯”。verbs 为真时每一段都要有动作，“拿剑，提灯”这样的并列不算。</summary>
        List<Token> Sequence(string s, bool verbs)
        {
            string[] parts = s.Split('，', ',');
            if (parts.Length < 2) return null;
            var r = new List<Token>();
            string first = unknown;
            foreach (string p in parts)
            {
                if (p.Trim().Length == 0) continue;
                unknown = null;
                if (verbs && IsChinese(p) && Noun(p) != null) return null;
                List<Token> t = Command(p.Trim(), 0);
                if (verbs && t != null && t.Count > 0 && t[0].Word == "!use") return null;
                if (t == null) { unknown = unknown ?? first; return null; }
                if (r.Count > 0) r.Add(new Token { Word = "." });
                r.AddRange(t);
            }
            return r;
        }

        List<Token> Command(string s, int depth)
        {
            if (!IsChinese(s)) return Ascii.IsMatch(s) ? Words(s, null) : null;
            s = Regex.Replace(s, "(?<=.)(?:吧|啊|呀|啦|一下)$", "");
            s = Regex.Replace(s, "^(?:请|我要|我想|我想要|帮我|试着|尝试|再(?!来|做)|就|先)(?=.)", "");
            foreach (Pattern p in patterns)
            {
                for (int i = 0; i < 2; i++)
                {
                    Match m = (i == 0 ? p.Lazy : p.Greedy).Match(s);
                    if (!m.Success) break;
                    List<Token> t = Fill(p.English, m, depth);
                    if (t != null) return t;
                    if (i == 1 && p.First != null && (t = Splits(p, s, depth)) != null) return t;
                }
            }
            return null;
        }

        /// <summary>两个名词的分界有歧义时，逐一尝试第一个名词的长度，例如“用气泵给塑料充气”。</summary>
        List<Token> Splits(Pattern p, string s, int depth)
        {
            for (int n = 2; n < s.Length; n++)
            {
                Regex x;
                if (!p.Fixed.TryGetValue(n, out x))
                {
                    string other = p.First == "A" ? "B" : "A";
                    x = p.Fixed[n] = new Regex("^(?:" + p.Source.Replace("{" + p.First + "}", "(?<" + p.First + ">.{" + n + "})")
                        .Replace("{" + other + "}", "(?<" + other + ">.+?)") + ")$", RegexOptions.CultureInvariant);
                }
                Match m = x.Match(s);
                List<Token> t = m.Success ? Fill(p.English, m, depth) : null;
                if (t != null) return t;
            }
            return null;
        }

        List<Token> Fill(string english, Match m, int depth)
        {
            var r = new List<Token>();
            foreach (string w in Regex.Split(english, @"(,)| "))
            {
                if (string.IsNullOrEmpty(w)) continue;
                if (w == "{CMD}")
                {
                    List<Token> c = depth > 0 ? null : Command(m.Groups["C"].Value, depth + 1);
                    if (c == null) return null;
                    r.AddRange(c);
                }
                else if (w == "{N}")
                {
                    int n = Number(m.Groups["N"].Value);
                    if (n < 0) return null;
                    r.Add(new Token { Word = n.ToString(), Chinese = n.ToString() });
                }
                else if (w == "{W}" || w == "\"{W}\"")
                    r.Add(new Token { Word = w.Replace("{W}", m.Groups["W"].Value.Trim()) });
                else if (w[0] == '{')
                {
                    List<Token> n = Noun(m.Groups[w.Substring(1, 1)].Value);
                    if (n == null) return null;
                    r.AddRange(n);
                }
                else r.Add(new Token { Word = w });
            }
            return r;
        }

        /// <summary>阿拉伯数字或中文数字（一千以内），认不出时返回 -1。</summary>
        static int Number(string s)
        {
            int n;
            if (int.TryParse(s, out n)) return n;
            int sum = 0, digit = -1;
            bool units = false;
            foreach (char c in s)
            {
                int d = "零一二三四五六七八九".IndexOf(c);
                if (c == '两') d = 2;
                if (c == '〇') d = 0;
                if (d >= 0) { digit = units || digit < 0 ? d : digit * 10 + d; continue; }
                int u = c == '十' ? 10 : c == '百' ? 100 : 0;
                if (u == 0) return -1;
                sum += (digit < 0 ? 1 : digit) * u;
                digit = 0;
                units = true;
            }
            return digit < 0 ? -1 : sum + digit;
        }

        static List<Token> Words(string english, string chinese)
        {
            var r = new List<Token>();
            string[] w = english.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            // 中文整体挂在中心词上：“X of Y”挂在 of 前面的词，其余挂在最后一个词；别的单词显示为空
            int head = Array.IndexOf(w, "of") > 0 ? Array.IndexOf(w, "of") - 1 : w.Length - 1;
            for (int i = 0; i < w.Length; i++)
                r.Add(new Token { Word = w[i], Chinese = chinese == null ? null : i == head ? chinese : "" });
            return r;
        }

        /// <summary>名词短语：并列、“除了……”和单个名词。</summary>
        List<Token> Noun(string s)
        {
            s = s.Trim(' ', '“', '”', '"');
            if (s.Length == 0) return null;
            Match except = Regex.Match(s, "^(?:除了|除)(.+?)(?:以外|之外|外)?(?:的)?(?:所有东西|全部东西|所有|全部|一切|东西)$");
            if (!except.Success)
                except = Regex.Match(s, "^(?:所有东西|全部东西|所有|全部|一切)(?:东西)?(?:，|,)?(?:除了|除)(.+?)(?:以外|之外)?$");
            if (except.Success)
            {
                List<Token> x = Noun(except.Groups[1].Value);
                if (x == null) return null;
                var all = Words("all except", "");
                all.AddRange(x);
                return all;
            }
            List<Token> one = Single(s);
            if (one != null) return one;
            string[] parts = Regex.Split(s, "、|，|,|和|以及|还有|与|跟|及");
            if (parts.Length > 1)
            {
                var r = new List<Token>();
                foreach (string p in parts)
                {
                    if (p.Length == 0) continue;
                    List<Token> t = Single(p.Trim());
                    if (t == null) { unknown = unknown ?? p; return null; }
                    if (r.Count > 0) r.Add(new Token { Word = "and" });
                    r.AddRange(t);
                }
                return r.Count > 0 ? r : null;
            }
            // 较短的未知片段通常才是真正的名词
            if (unknown == null || s.Length < unknown.Length) unknown = s;
            return null;
        }

        List<Token> Single(string s)
        {
            string e;
            if (data.Nouns.TryGetValue(s + "@" + Room, out e) || data.Nouns.TryGetValue(s, out e)) return Words(e, s);
            if (Ascii.IsMatch(s)) return Words(s, null);
            string t = Regex.Replace(s, Determiner, "");
            if (t.Length > 0 && t != s && (data.Nouns.TryGetValue(t + "@" + Room, out e) || data.Nouns.TryGetValue(t, out e))) return Words(e, t);
            t = t.Replace("的", "");
            if (t.Length > 0 && data.Nouns.TryGetValue(t, out e)) return Words(e, s);
            return null;
        }
    }
}
