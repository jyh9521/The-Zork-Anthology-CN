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

        /// <param name="pictures">第 6 版作品的图片文件，其他作品为 null。</param>
        public GameSession(byte[] story, LocaleData data, int seed, byte[] pictures = null)
        {
            Data = data;
            Text = new Localizer(data);
            chinese = new ChineseCommand(data);
            if (story[0] == 5) Screen = new Screen();
            if (story[0] == 6) Canvas = new Canvas(new Pictures(pictures));
            machine = new ZMachine(story, this, seed) { Canvas = Canvas };
            string wp;
            if (data.Info.TryGetValue("word_print", out wp)) machine.WordPrintRoutine = Convert.ToInt32(wp, 16);
            if (story[0] == 5)
            {
                beyond = new BeyondZork(this);
                machine.Hooks.UnionWith(BeyondZork.Hooks);
            }
            if (story[0] == 6)
            {
                zero = new ZorkZero(this);
                machine.Hooks.UnionWith(ZorkZero.Hooks);
            }
        }

        /// <summary>上部窗口；第 3 版作品没有，为 null。</summary>
        public readonly Screen Screen;
        readonly BeyondZork beyond;
        /// <summary>第 6 版作品的画面；其他作品为 null。</summary>
        public readonly Canvas Canvas;
        readonly ZorkZero zero;
        readonly Dictionary<int, string> captured = new Dictionary<int, string>();
        /// <summary>正文里的标记：清除小游戏等画面的文字；以下的文字属于小游戏等画面；以下的文字回到正文。</summary>
        public const char ClearMark = '\ue010', SceneMark = '\ue011', StoryMark = '\ue012';
        /// <summary>正文里的图片：PictureBase + 图片编号。</summary>
        public const char PictureBase = '\uf000';
        bool inScene;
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
                if (Canvas != null) { Canvas.Rollback(last[1]); inScene = false; }
                if (beyond != null) beyond.RoomTitle = (string)last[2];
                undo.RemoveAt(undo.Count - 1);
                return "已撤销上一步。";
            }
            Text.Typed.Clear();
            if (ChineseCommand.IsChinese(s))
            {
                if (At("name_site")) return "名字只能用英文字母。";
                string tail = At("macro_site") && (s.EndsWith("|") || s.EndsWith("!")) ? s.Substring(s.Length - 1) : "";
                chinese.Room = Room;
                ChineseCommand.Result r = chinese.Translate(s.Substring(0, s.Length - tail.Length));
                if (r.Error != null) return r.Error;
                if (r.English.Length > machine.MaxInput) return "这句话太长了，请分成几句说。";
                Text.Typed = r.Origin;
                s = r.English + tail;
            }
            undo.Add(new[] { machine.Checkpoint(), Screen != null ? Screen.Checkpoint() : Canvas != null ? Canvas.Checkpoint() : null, beyond == null ? null : beyond.RoomTitle });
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
        /// <summary>等待按键期间的定时动作，例如地图上闪烁的标记。</summary>
        public void Tick() { machine.Tick(); }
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
        public int Score { get { return (short)machine.Global(Canvas != null ? ZorkZero.ScoreGlobal : 1); } }
        public int Moves { get { return machine.Global(Canvas != null ? ZorkZero.MovesGlobal : 2); } }

        void IZHost.Print(TextKind kind, int site, int id, string text)
        {
            if (Screen != null && Screen.Font == 3 && Screen.Window != 1) text = Screen.Arrows(text);
            if (captures.Count > 0) { captures[captures.Count - 1].Add(kind, site, id, text); return; }
            if (Canvas != null)
            {
                if (!toScreen) return;
                if (Canvas.Flow) { SceneCheck(); output.Append(Text.Add(kind, site, id, text)); Canvas.TextShown = true; return; }
                if (upper == null) upper = new Localizer(Data, Text) { Hold = true };
                upper.English = Text.English;
                upper.Add(kind, site, id, text);
                string shown = upper.Take();
                if (site == ZorkZero.RegionSite) Canvas.Cur.P[5] += Canvas.Measure(text) - Canvas.Measure(shown);
                Canvas.Write(shown);
                return;
            }
            if (Screen != null && Screen.Font == 3) text = Screen.Runes(text);
            if (Screen != null && Screen.Window == 1)
            {
                if (upper == null) upper = new Localizer(Data, Text) { Hold = true };
                if (Screen.Font == 3) { Screen.Write(text); return; }
                upper.English = Text.English;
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
            bool plain = style == 0 || Canvas != null || captures.Count > 0 || Screen.Window == 1;
            if (!plain) Text.Raw(((char)(StyleBase + style)).ToString());
            ((IZHost)this).Print(kind, site, id, text);
            if (!plain) Text.Raw(StyleBase.ToString());
        }
        void IZHost.Screen(ScreenOp op, int a, int b)
        {
            if (op == ScreenOp.Sound) { SoundRequested(a); return; }
            if (op == ScreenOp.Stream1) { toScreen = a != 0; return; }
            if (Canvas != null) { Draw(op, a, b); return; }
            if (Screen == null) return;
            Screen.Apply(op, a, b);
            if (op == ScreenOp.Style && Screen.Window == 0 && captures.Count == 0 && toScreen)
            {
                string mark = ((char)(StyleBase + (Screen.Style & 7))).ToString();
                if (Text.English) output.Append(mark); else Text.Raw(mark);
            }
        }
        /// <summary>按顺序加入正文，不经过翻译。</summary>
        void Raw(char c) { if (Text.English) output.Append(c); else Text.Raw(c.ToString()); }
        /// <summary>正文转到另一个画面，或从那里回来时，加一个标记。</summary>
        void SceneCheck()
        {
            if (zero.Scene == inScene) return;
            inScene = !inScene;
            Raw(inScene ? SceneMark : StoryMark);
        }
        void Draw(ScreenOp op, int a, int b)
        {
            Canvas.Window w = Canvas.Cur;
            switch (op)
            {
                case ScreenOp.Reset: Canvas.Reset(); break;
                case ScreenOp.Window: Canvas.Current = a & 7; break;
                case ScreenOp.Split:
                    Canvas.Windows[1].P[2] = a;
                    Canvas.Windows[0].P[0] = a + 1;
                    Canvas.Windows[0].P[2] = Canvas.Height - a;
                    break;
                case ScreenOp.Erase:
                    Canvas.Erase(a);
                    if (a <= 0) { SceneCheck(); Raw(ClearMark); }
                    break;
                case ScreenOp.EraseLine: Canvas.EraseLine(); break;
                case ScreenOp.Cursor: if (a > 0) { w.P[4] = a; if (b > 0) w.P[5] = b; } break;
                case ScreenOp.Font: w.P[12] = a; break;
                case ScreenOp.Style:
                    w.P[10] = a == 0 ? 0 : w.P[10] | a;
                    if (Canvas.Flow && captures.Count == 0 && toScreen) { SceneCheck(); Raw((char)(StyleBase + (w.P[10] & 7))); }
                    break;
                case ScreenOp.Colour:
                    if (a != 0) w.Fore = a == 1 ? 9 : a;
                    if (b != 0) w.Back = b == 1 ? 2 : b;
                    break;
            }
        }
        void IZHost.DrawPicture(int id, int y, int x)
        {
            if (!Canvas.Flow) { Canvas.Draw(id, y, x); return; }
            SceneCheck();
            Raw((char)(PictureBase + id));
        }
        /// <summary>切换语言或改变显示设置以后，让游戏重画整个画面。</summary>
        public void Redraw() { if (Canvas != null && State == ZState.WaitingInput) machine.RunRoutine(ZorkZero.RedrawPacked); }
        void IZHost.StreamOpen(int table) { captures.Add(new Localizer(Data, Text) { Hold = true }); }
        int IZHost.StreamClose(int table)
        {
            string t = captures[captures.Count - 1].Flush();
            captures.RemoveAt(captures.Count - 1);
            if (beyond != null) beyond.Captured(table, t);
            if (Canvas == null) return 0;
            captured[table + 2] = t;
            return Canvas.Measure(t);
        }
        void IZHost.PrintTable(int site, int address, int width, int height, int skip)
        {
            if (!Text.English && beyond != null && beyond.PrintTable(site)) return;
            if (Canvas != null) { PrintTable6(site, address, width, height, skip); return; }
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
        void PrintTable6(int site, int address, int width, int height, int skip)
        {
            string t;
            if (captured.TryGetValue(address, out t)) { if (Canvas.Flow) { if (Text.English) output.Append(t); else Text.Raw(t); } else Canvas.Write(t); return; }
            for (int i = 0; i < height; i++, address += width + skip)
            {
                byte[] b = machine.Memory(address, width);
                var c = new char[width];
                for (int k = 0; k < width; k++) c[k] = b[k] < 32 ? ' ' : (char)b[k];
                if (i > 0) ((IZHost)this).Print(TextKind.NewLine, site, 0, "\n");
                if (width > 0) ((IZHost)this).Print(TextKind.Ram, site, address, new string(c));
            }
        }
        bool IZHost.Called(int routine, int[] args) { if (zero != null) return zero.Called(routine, args); return !Text.English && beyond != null && beyond.Called(routine, args); }
        bool IZHost.Save(byte[] q) { return SaveRequested(q); }
        byte[] IZHost.Restore() { return RestoreRequested(); }
        void IZHost.Transcript(bool on) { TranscriptChanged(on); }
    }
}
