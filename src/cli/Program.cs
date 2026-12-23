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
            "你没有那个东西|这里看不到|你不能往那边走|你带的东西太重|你上不去|你提到的东西不在这里|撞到了墙|四周一片漆黑|听不懂|看不懂|不认识|太多东西");

        static int Main(string[] a)
        {
            byte[] story = File.ReadAllBytes(a[0]);
            LocaleData data = LocaleData.Parse(File.ReadAllText(a[1], Encoding.UTF8));
            int seed = a.Length > 4 ? int.Parse(a[4]) : 1;
            byte[] saved = null;
            var g = new GameSession(story, data, seed);
            g.Text.English = a.Length > 5 && a[5] == "en";
            g.SaveRequested = delegate(byte[] q) { saved = q; return true; };
            g.RestoreRequested = delegate { return saved; };
            using (var w = new StreamWriter(a[3], false, new UTF8Encoding(false)))
            {
                w.NewLine = "\n";
                w.Write(g.Run());
                var lines = new List<string>(File.ReadAllLines(a[2], Encoding.UTF8));
                foreach (string raw in lines)
                {
                    if (g.State == ZState.Finished) break;
                    bool rooms = Environment.GetEnvironmentVariable("ZORK_ROOMS") != null;  // 显示输入指令时所在房间的编号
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
                        string reply = g.Submit(line);
                        w.WriteLine(line + (reply == null && g.LastEnglish != line ? "   [" + g.LastEnglish + "]" : "") + (rooms ? "   #" + g.Machine.Global(0) : ""));
                        string o = reply != null ? reply + "\n\n>" : g.Run();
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
                    if (stop != null && !hit) { w.WriteLine("\n!! 没有等到：" + stop); w.WriteLine("== {0} {1}/{2}", g.Location, g.Score, g.Moves); return 2; }
                }
                w.WriteLine();
                w.WriteLine("== {0} {1}/{2}", g.Location, g.Score, g.Moves);
                foreach (string s in g.Text.Missing) w.WriteLine("!! 缺少译文 " + s);
            }
            if (a.Length > 6) File.WriteAllBytes(a[6], g.Machine.DynamicMemory());
            return 0;
        }
    }
}
