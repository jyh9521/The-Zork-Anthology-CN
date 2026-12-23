using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ZorkCN
{
    /// <summary>tools/build.py 生成的单文件语言数据，每行以制表符分隔，第一列是记录类型。</summary>
    public sealed class LocaleData
    {
        public readonly Dictionary<string, string> Info = new Dictionary<string, string>();
        public readonly Dictionary<int, string> Strings = new Dictionary<int, string>();
        public readonly Dictionary<int, string[]> Objects = new Dictionary<int, string[]>();
        public readonly Dictionary<string, string> Words = new Dictionary<string, string>();
        public readonly Dictionary<string, string> Preps = new Dictionary<string, string>();
        public readonly Dictionary<string, string> Nouns = new Dictionary<string, string>();
        public readonly List<KeyValuePair<string, string>> Commands = new List<KeyValuePair<string, string>>();
        public readonly List<KeyValuePair<Regex, string>> Rewrites = new List<KeyValuePair<Regex, string>>();
        /// <summary>游戏存在内存里的文字（卷轴名、属性名等），英文小写 → 中文。</summary>
        public readonly Dictionary<string, string> Tables = new Dictionary<string, string>();
        /// <summary>图片里的文字怎样换成中文：图片编号 → 若干步操作，格式见 pictures.tsv。</summary>
        public readonly Dictionary<int, List<string[]>> PictureText = new Dictionary<int, List<string[]>>();
        public readonly HashSet<int> PrepSites = new HashSet<int>();

        /// <summary>按英文宽度居中的打印位置。</summary>
        public readonly HashSet<int> Centered = new HashSet<int>();

        public static LocaleData Parse(string text)
        {
            var d = new LocaleData();
            foreach (string line in text.Split('\n'))
            {
                if (line.Length == 0) continue;
                string[] f = line.Split('\t');
                switch (f[0])
                {
                    case "H": d.Info[f[1]] = f[2]; break;
                    case "S": d.Strings[Convert.ToInt32(f[1], 16)] = Unescape(line.Substring(f[0].Length + f[1].Length + 2)); break;
                    case "O": d.Objects[int.Parse(f[1])] = new[] { f[2], f[3] }; break;
                    case "V": case "N": d.Words[f[1]] = f[2]; break;
                    case "P": d.Preps[f[1]] = f[2]; break;
                    case "M": d.Tables[f[1]] = f[2]; break;
                    case "T": foreach (string z in f[2].Split('|')) d.Nouns[z] = f[1]; break;
                    case "I":
                        {
                            int id = int.Parse(f[1]);
                            if (!d.PictureText.ContainsKey(id)) d.PictureText[id] = new List<string[]>();
                            var op = new string[f.Length - 2];
                            Array.Copy(f, 2, op, 0, op.Length);
                            d.PictureText[id].Add(op);
                            break;
                        }
                    case "C": d.Commands.Add(new KeyValuePair<string, string>(f[1], f[2])); break;
                    case "R": d.Rewrites.Add(new KeyValuePair<Regex, string>(new Regex(f[1], RegexOptions.CultureInvariant), f[2])); break;
                    default: throw new InvalidDataException("未知的记录类型 " + f[0]);
                }
            }
            string sites;
            if (d.Info.TryGetValue("prep_sites", out sites))
                foreach (string s in sites.Split(' ')) d.PrepSites.Add(Convert.ToInt32(s, 16));
            if (d.Info.TryGetValue("centered", out sites))
                foreach (string s in sites.Split(' ')) d.Centered.Add(Convert.ToInt32(s, 16));
            return d;
        }

        /// <summary>界面自己用的文字。</summary>
        public string Label(string key) { string s; return Tables.TryGetValue(key, out s) ? s : key; }

        static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var b = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '\\') { b.Append(s[i]); continue; }
                char c = s[++i];
                b.Append(c == 'n' ? '\n' : c == 't' ? '\t' : c);
            }
            return b.ToString();
        }
    }
}
