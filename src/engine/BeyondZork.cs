using System;
using System.Collections.Generic;

namespace ZorkCN
{
    /// <summary>
    /// 《超越佐克》的上部窗口。游戏先把英文写进内存，折行、居中以后再整块打印；这里在同一时刻记下中文，
    /// 打印时改画中文。游戏自己的内存照常写英文，因此中英文运行后的状态一致。
    /// 地址对应 release 57 / serial 871221。
    /// </summary>
    sealed class BeyondZork
    {
        const int Emphasis = 0xfcb0, CountedText = 0x101a0, TypedWord = 0x12458, KeyEcho = 0x139c8, TitleStart = 0xe7ec, TitleBar = 0xe82c,
            Panel = 0xf250, StatsPanel = 0xfe74, TradeMark = 0xfd83;
        const int PanelTable = 0x6055, StatusSite = 0xf05c;
        public static readonly int[] Hooks = { Emphasis, CountedText, TypedWord, KeyEcho, TitleStart, TitleBar, Panel, StatsPanel };

        readonly GameSession g;
        readonly List<string> captures = new List<string>();
        string panel = "";
        /// <summary>标题栏里的地点名。有些房间的名字是游戏临时拼出来的，物件表里没有。</summary>
        public string RoomTitle = "";
        public BeyondZork(GameSession session) { g = session; }
        ZMachine M { get { return g.Machine; } }

        public void Captured(int table, string text)
        {
            if (table == PanelTable) panel = text; else captures.Add(text);
        }

        public bool Called(int routine, int[] a)
        {
            switch (routine)
            {
                case Emphasis:
                    if (a[0] == TradeMark && g.Screen.Window == 1) g.Screen.Col += 9;  // 标题画面最后一行，中文比英文短 18 格
                    g.Emit(TextKind.Packed, 0, a[0] * 4, M.TextAt(a[0] * 4), 4);
                    return true;
                case CountedText:
                    g.Emit(TextKind.Ram, 0, a[0], Ascii(a[0] + 1, M.Memory(a[0], 1)[0]), 0);
                    return true;
                case TypedWord:
                    g.Emit(TextKind.TypedWord, 0, a[1] - 1, Ascii(M.Global(0x91) + a[1], a[0]), 0);
                    return true;
                case KeyEcho:
                    {
                        string s = Ascii(a[0] + 2, a[1]);
                        int end = s.IndexOfAny(new[] { '\r', '\n', '|', '!' });
                        g.Emit(TextKind.Ram, 0, a[0], end < 0 ? s : s.Substring(0, end), 0);
                        if (end >= 0) g.Emit(TextKind.NewLine, 0, 0, "\n", 0);
                        return true;
                    }
                case TitleStart: captures.Clear(); return false;
                case TitleBar: Title(a.Length > 0 ? a[0] : 1, a.Length > 1 ? a[1] : M.Global(0x35)); return true;
                case StatsPanel: panel = ""; return false;
                case Panel: DrawPanel(); return true;
            }
            return false;
        }

        string Ascii(int address, int length)
        {
            var c = new char[length];
            byte[] b = M.Memory(address, length);
            for (int i = 0; i < length; i++) c[i] = (char)b[i];
            return new string(c);
        }

        /// <summary>一段文字居中；两段时一左一右。</summary>
        void Title(int row, int width)
        {
            Screen s = g.Screen;
            Enter();
            s.Style = 1;
            s.Field(row, 1, width, "");
            if (captures.Count > 0) RoomTitle = captures[captures.Count > 1 ? captures.Count - 2 : 0].Trim();
            if (captures.Count > 1)
            {
                s.WriteAt(row, 1, captures[captures.Count - 2]);
                string right = captures[captures.Count - 1];
                s.WriteAt(row, width + 1 - Screen.Width(right), right);
            }
            else if (captures.Count == 1) s.WriteAt(row, Math.Max(1, (width - Screen.Width(captures[0])) / 2 + 1), captures[0]);
            Leave();
        }
        int savedFore, savedBack;
        void Enter()
        {
            Screen s = g.Screen;
            savedFore = s.Fore; savedBack = s.Back;
            s.Font = 1; s.Style = 0;
            s.Fore = Colour(0xb7); s.Back = Colour(0x73);
        }
        void Leave()
        {
            Screen s = g.Screen;
            s.Window = 0; s.Style = 0;
            s.Fore = savedFore; s.Back = savedBack;
        }
        int Colour(int global) { int c = M.Global(global); return c < 2 || c > 9 ? global == 0x73 ? 2 : 9 : c; }

        /// <summary>房间描述或物品清单。中文行数通常比英文少，滚动位置按中文行数收紧。</summary>
        void DrawPanel()
        {
            Screen s = g.Screen;
            int height = (M.Global(0xcb) & 4) != 0 ? M.Global(0x20) : M.Global(0x8c), top = 12 - M.Global(0x20), width = M.Global(0x71);
            Enter();
            s.Fore = Colour(0x03);
            List<string> lines = Screen.Wrap(panel.TrimEnd('\n'), width - 2);
            int max = lines.Count <= height ? 0 : lines.Count - height + 1;
            int from = Math.Min((short)M.Global(0x67), max);
            for (int i = 0; i < height; i++) s.Field(top + i, 2, width, from + i < lines.Count ? " " + lines[from + i] : "");
            s.Fore = Colour(0xb7);
            if (from > 0) s.Field(top, 2, width, " " + g.Data.Label("panel_up"));
            if (from < max) s.Field(top + height - 1, 2, width, " " + g.Data.Label("panel_down"));
            Leave();
        }

        /// <summary>返回 true 表示已经画好。</summary>
        public bool PrintTable(int site)
        {
            if (site != StatusSite) return false;
            Title(g.Screen.Row, Screen.Columns);
            return true;
        }
    }
}
