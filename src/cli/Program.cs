using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ZorkCN
{
    /// <summary>
    /// 不带界面的测试程序：按脚本逐行输入，把全部输出写到文件。
    /// zork-cli story data script out [seed] [en] [memory-out]
    /// 脚本里以 # 开头的行是注释；“@repeat 指令|停止文本|上限”重复执行直到输出包含停止文本，多条指令用 ; 隔开时轮流执行。
    /// 以 ~ 开头的行允许失败；其他行失败时立即停止。
    /// </summary>
    static class Program
    {
        static readonly System.Text.RegularExpressions.Regex Fail = new System.Text.RegularExpressions.Regex(
            "你没有那个东西|这里看不到|你不能往那边走|你带的东西太重|哪儿也去不了|多得不能再多|你上不去|你提到的东西不在这里|撞到了墙|四周一片漆黑|听不懂|看不懂|不认识|太多东西");

        static int screen = -1;
        /// <summary>运行到下一次输入。设置了 ZORK_SCREEN 时，上部窗口有变化就一起输出。</summary>
        static string Show(GameSession g)
        {
            string o = System.Text.RegularExpressions.Regex.Replace(g.Run(), "[\ue000-\ue012]", "");
            o = System.Text.RegularExpressions.Regex.Replace(o, "[\uf000-\uf1ff]", delegate(System.Text.RegularExpressions.Match m) { return "[图 " + (m.Value[0] - GameSession.PictureBase) + "]"; });
            if (g.Screen != null && Environment.GetEnvironmentVariable("ZORK_SCREEN") != null && g.Screen.Revision != screen)
            {
                screen = g.Screen.Revision;
                o += "\n" + g.Screen.Dump();
            }
            if (g.Canvas != null && Environment.GetEnvironmentVariable("ZORK_SCREEN") != null && g.Canvas.Revision != screen)
            {
                screen = g.Canvas.Revision;
                o += "\n" + g.Canvas.Dump();
            }
            return o;
        }

        static int Main(string[] a)
        {
            byte[] story = File.ReadAllBytes(a[0]);
            LocaleData data = LocaleData.Parse(File.ReadAllText(a[1], Encoding.UTF8));
            int seed = a.Length > 4 ? int.Parse(a[4]) : 1;
            byte[] saved = null;
            string pic;
            byte[] pictures = data.Info.TryGetValue("pictures", out pic) ? File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(a[0])), pic)) : null;
            var g = new GameSession(story, data, seed, pictures);
            g.Text.English = a.Length > 5 && a[5] == "en";
            g.SaveRequested = delegate(byte[] q) { saved = q; return true; };
            g.RestoreRequested = delegate { return saved; };
            try { return Play(a, g); }
            finally { if (a.Length > 6) File.WriteAllBytes(a[6], g.Machine.DynamicMemory()); }
        }

        static void Log(string path, string line) { if (path != null) File.AppendAllText(path, line + "\n"); }

        static int Play(string[] a, GameSession g)
        {
            using (var w = new StreamWriter(a[3], false, new UTF8Encoding(false)))
            {
                w.NewLine = "\n";
                string log = Environment.GetEnvironmentVariable("ZORK_LOG");  // 记下实际提交给游戏的指令和按键，供英文运行重放
                w.Write(Show(g));
                var lines = new List<string>(File.ReadAllLines(a[2], Encoding.UTF8));
                foreach (string raw in lines)
                {
                    if (g.State == ZState.Finished) break;
                    bool rooms = Environment.GetEnvironmentVariable("ZORK_ROOMS") != null;  // 显示输入指令时所在房间的编号和得分
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    string stop = null;
                    bool optional = line[0] == '~';
                    if (optional) line = line.Substring(1);
                    int max = 1;
                    if (line.StartsWith("@repeat "))
                    {
                        string[] p = line.Substring(8).Split('|');
                        line = p[0]; stop = p[1]; max = int.Parse(p[2]);
                    }
                    bool hit = false;
                    string failed = null;
                    string[] turns = stop == null ? new[] { line } : line.Split(';');
                    for (int i = 0; i < max && !hit && g.State != ZState.Finished; i++)
                    {
                        line = turns[i % turns.Length];
                        // “@key 13 129”提交按键；等待输入指令时，用功能键结束输入
                        if (line.StartsWith("@key "))
                        {
                            w.WriteLine(line);
                            foreach (string k in line.Substring(5).Split(' ')) { if (g.State == ZState.WaitingKey) g.Key(int.Parse(k)); else g.Terminate(int.Parse(k)); Log(log, "@key " + k); w.Write(Show(g)); }
                            continue;
                        }
                        // “@type 1R 2L”逐个提交字母和数字键，空格不算
                        if (line.StartsWith("@type "))
                        {
                            w.WriteLine(line);
                            foreach (char k in line.Substring(6).Replace(" ", "")) { if (g.State != ZState.WaitingKey) break; g.Key(k); Log(log, "@key " + (int)k); w.Write(Show(g)); }
                            continue;
                        }
                        // 允许失败的行：游戏在等按键时先回答“否”或继续
                        for (int k = 0; optional && k < 40 && g.State == ZState.WaitingKey; k++) { g.Key(k % 2 == 0 ? 'n' : 32); Log(log, "@key " + (k % 2 == 0 ? 110 : 32)); w.Write(Show(g)); }
                        if (g.State == ZState.WaitingKey) { w.WriteLine("\n!! 游戏在等按键，不能输入：" + line); return 2; }
                        string reply = g.Submit(line);
                        if (reply == null) Log(log, "~" + g.LastEnglish);
                        w.WriteLine(line + (reply == null && g.LastEnglish != line ? "   [" + g.LastEnglish + "]" : "") + (rooms ? "   #" + g.Room + " " + g.Score + "分" : ""));
                        string o = reply != null ? reply + "\n\n>" : Show(g);
                        w.Write(o);
                        if (!optional && o.Contains("  ****  ")) { w.WriteLine("!! 死亡"); w.WriteLine("== {0} {1}/{2}", g.Location, g.Score, g.Moves); return 3; }
                        var m = Fail.Match(o);
                        failed = m.Success ? m.Value : null;
                        hit = stop != null && System.Text.RegularExpressions.Regex.IsMatch(o, stop);
                    }
                    if (stop == null && !optional && failed != null)
                    {
                        w.WriteLine("\n!! 指令没有成功：" + line + "（" + failed + "）");
                        w.WriteLine("== {0} {1}/{2}", g.Location, g.Score, g.Moves);
                        return 2;
                    }
                    if (stop != null && !hit && !optional) { w.WriteLine("\n!! 没有等到：" + stop); w.WriteLine("== {0} {1}/{2}", g.Location, g.Score, g.Moves); return 2; }
                }
                w.WriteLine();
                w.WriteLine("== {0} {1}/{2}", g.Location, g.Score, g.Moves);
                foreach (string s in g.Text.Missing) w.WriteLine("!! 缺少译文 " + s);
            }
            return 0;
        }
    }
}
