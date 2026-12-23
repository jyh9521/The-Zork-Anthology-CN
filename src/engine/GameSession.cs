using System;
using System.Collections.Generic;
using System.Text;

namespace ZorkCN
{
    /// <summary>一局游戏：解释器、译文和指令转换。界面和自动测试都通过它运行游戏。</summary>
    public sealed class GameSession : IZHost
    {
        public readonly LocaleData Data;
        public readonly Localizer Text;
        readonly ZMachine machine;
        readonly ChineseCommand chinese;
        readonly StringBuilder output = new StringBuilder();
        readonly List<object> undo = new List<object>();

        public Func<byte[], bool> SaveRequested = delegate { return false; };
        public Func<byte[]> RestoreRequested = delegate { return null; };
        public Action<bool> TranscriptChanged = delegate { };

        public GameSession(byte[] story, LocaleData data, int seed)
        {
            Data = data;
            Text = new Localizer(data);
            chinese = new ChineseCommand(data);
            if (story[0] > 3) Screen = new Screen();
            machine = new ZMachine(story, this, seed);
            string wp;
            if (data.Info.TryGetValue("word_print", out wp)) machine.WordPrintRoutine = Convert.ToInt32(wp, 16);
            if (story[0] == 5)
            {
                beyond = new BeyondZork(this);
                machine.Hooks.UnionWith(BeyondZork.Hooks);
            }
        }

        /// <summary>上部窗口；第 3 版作品没有，为 null。</summary>
        public readonly Screen Screen;
        readonly BeyondZork beyond;
        /// <summary>正在写进内存的文本，最里层在最后。</summary>
        readonly List<Localizer> captures = new List<Localizer>();
        Localizer upper;
        bool toScreen = true;
        public Action<int> SoundRequested = delegate { };
        /// <summary>下部窗口文本里的样式标记：StyleBase + 样式值（1 反白、2 粗体、4 斜体）。</summary>
        public const char StyleBase = '\ue000';

        public ZState State { get { return machine.State; } }
        public ZMachine Machine { get { return machine; } }

        /// <summary>运行到下一次等待输入或结束，返回期间产生的文本。</summary>
        public string Run()
        {
            machine.Run();
            output.Append(Text.Flush());
            string r = output.ToString();
            output.Length = 0;
            return r;
        }

        /// <summary>提交玩家输入。返回非空时是解释器自己的答复，游戏没有前进。</summary>
        public string Submit(string line)
        {
            string s = line.Trim();
            string low = s.ToLowerInvariant();
            if (low == "undo" || s == "撤销" || s == "悔步" || s == "后退一步")
            {
                if (undo.Count == 0) return "没有可以撤销的步骤。";
                var last = (object[])undo[undo.Count - 1];
                machine.Rollback(last[0]);
                if (Screen != null) Screen.Rollback(last[1]);
                if (beyond != null) beyond.RoomTitle = (string)last[2];
                undo.RemoveAt(undo.Count - 1);
                return "已撤销上一步。";
            }
            Text.Typed.Clear();
            if (ChineseCommand.IsChinese(s))
            {
                if (At("name_site")) return "名字只能用英文字母。";
                string tail = At("macro_site") && (s.EndsWith("|") || s.EndsWith("!")) ? s.Substring(s.Length - 1) : "";
                ChineseCommand.Result r = chinese.Translate(s.Substring(0, s.Length - tail.Length));
                if (r.Error != null) return r.Error;
                if (r.English.Length > machine.MaxInput) return "这句话太长了，请分成几句说。";
                Text.Typed = r.Origin;
                s = r.English + tail;
            }
            undo.Add(new[] { machine.Checkpoint(), Screen == null ? null : Screen.Checkpoint(), beyond == null ? null : beyond.RoomTitle });
            if (undo.Count > 50) undo.RemoveAt(0);
            LastEnglish = s;
            machine.Input(s);
            return null;
        }
        bool At(string name) { string site; return Data.Info.TryGetValue(name, out site) && Convert.ToInt32(site, 16) == machine.WaitSite; }
        /// <summary>正在编辑功能键的内容。</summary>
        public bool EditingMacro { get { return State == ZState.WaitingInput && At("macro_site"); } }
        /// <summary>等待单个按键时提交按键，编号按 ZSCII。</summary>
        public void Key(int zscii) { machine.Key(zscii); }
        public void Mouse(int col, int row) { machine.Mouse(col, row); }
        /// <summary>用功能键、方向键或鼠标结束输入。</summary>
        public void Terminate(int zscii) { Text.Typed.Clear(); LastEnglish = ""; machine.Input("", zscii); }
        public string LastEnglish { get; private set; }

        /// <summary>玩家所在房间的编号。</summary>
        public int Room { get { string v; return machine.Global(Data.Info.TryGetValue("room_global", out v) ? Convert.ToInt32(v, 16) : 0); } }
        public string Location
        {
            get
            {
                if (beyond != null && !Text.English && beyond.RoomTitle.Length > 0) return beyond.RoomTitle;
                int room = Room;
                string[] o;
                return !Text.English && Data.Objects.TryGetValue(room, out o) ? o[0] : room == 0 ? "" : machine.ObjectName(room);
            }
        }
        public int Score { get { return (short)machine.Global(1); } }
        public int Moves { get { return machine.Global(2); } }

        void IZHost.Print(TextKind kind, int site, int id, string text)
        {
            if (Screen != null && Screen.Font == 3 && Screen.Window != 1) text = Screen.Arrows(text);
            if (captures.Count > 0) { captures[captures.Count - 1].Add(kind, site, id, text); return; }
            if (Screen != null && Screen.Font == 3) text = Screen.Runes(text);
            if (Screen != null && Screen.Window == 1)
            {
                if (upper == null) upper = new Localizer(Data, Text) { Hold = true };
                if (Screen.Font == 3) { Screen.Write(text); return; }
                upper.Add(kind, site, id, text);
                string t = upper.Take();
                if (Data.Centered.Contains(site)) t = new string(' ', Math.Max(0, (Screen.Width(text) - Screen.Width(t)) / 2)) + t;
                Screen.Write(t);
                return;
            }
            if (toScreen) output.Append(Text.Add(kind, site, id, text));
        }
        /// <summary>由例程钩子补打的文本。style 非 0 时加上样式。</summary>
        internal void Emit(TextKind kind, int site, int id, string text, int style)
        {
            bool plain = style == 0 || captures.Count > 0 || Screen.Window == 1;
            if (!plain) Text.Raw(((char)(StyleBase + style)).ToString());
            ((IZHost)this).Print(kind, site, id, text);
            if (!plain) Text.Raw(StyleBase.ToString());
        }
        void IZHost.Screen(ScreenOp op, int a, int b)
        {
            if (op == ScreenOp.Sound) { SoundRequested(a); return; }
            if (Screen == null) return;
            if (op == ScreenOp.Stream1) { toScreen = a != 0; return; }
            Screen.Apply(op, a, b);
            if (op == ScreenOp.Style && Screen.Window == 0 && captures.Count == 0 && toScreen)
            {
                string mark = ((char)(StyleBase + (Screen.Style & 7))).ToString();
                if (Text.English) output.Append(mark); else Text.Raw(mark);
            }
        }
        void IZHost.StreamOpen(int table) { captures.Add(new Localizer(Data, Text) { Hold = true }); }
        void IZHost.StreamClose(int table)
        {
            string t = captures[captures.Count - 1].Flush();
            captures.RemoveAt(captures.Count - 1);
            if (beyond != null) beyond.Captured(table, t);
        }
        void IZHost.PrintTable(int site, int address, int width, int height, int skip)
        {
            if (!Text.English && beyond != null && beyond.PrintTable(site)) return;
            int row = Screen.Row, col = Screen.Col;
            for (int i = 0; i < height; i++, address += width + skip)
            {
                byte[] b = machine.Memory(address, width);
                var c = new char[width];
                for (int k = 0; k < width; k++) c[k] = (char)b[k];
                string s = new string(c), t;
                if (Screen.Window != 1) { ((IZHost)this).Print(TextKind.Ram, site, address, s); if (i + 1 < height) output.Append('\n'); continue; }
                string key = s.Trim().ToLowerInvariant(), tail = "";
                if (key.EndsWith("|") || key.EndsWith("!")) { tail = key.Substring(key.Length - 1); key = key.Substring(0, key.Length - 1); }  // 功能键内容末尾的“|”表示直接执行
                if (Screen.Font == 1 && !Text.English && Data.Tables.TryGetValue(key, out t))
                {
                    t += tail;
                    s = s[0] == ' ' || s[width - 1] != ' ' ? new string(' ', Math.Max(0, width - Screen.Width(t))) + t : t + new string(' ', Math.Max(0, width - Screen.Width(t)));
                }
                Screen.WriteAt(row + i, col, s);
            }
        }
        bool IZHost.Called(int routine, int[] args) { return !Text.English && beyond != null && beyond.Called(routine, args); }
        bool IZHost.Save(byte[] q) { return SaveRequested(q); }
        byte[] IZHost.Restore() { return RestoreRequested(); }
        void IZHost.Transcript(bool on) { TranscriptChanged(on); }
    }
}
