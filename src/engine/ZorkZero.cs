using System;
using System.Collections.Generic;

namespace ZorkCN
{
    /// <summary>
    /// 《佐克零》按英文宽度排版的几处，改成按中文排版。地址对应 release 393 / serial 890714。
    /// </summary>
    sealed class ZorkZero
    {
        const int Spacing = 0x1cc70, TwoColumns = 0x13e94, ThreeColumns = 0x13eec, Moves = 0x2283c, Hints = 0x35a3c, HintsEnd = 0x362cc, Keys = 0x12cc0,
            Redraw = 0x13614, TypedWord = 0xfb9c, TypedName = 0x34f34, DictionaryWord = 0xfbc0;
        public const int ScoreGlobal = 0x61, MovesGlobal = 0xe3;
        const int ScreenGlobal = 0x1e, NormalScreen = 0x183;
        /// <summary>右上角的区域名，原版按英文长度右对齐。</summary>
        public const int RegionSite = 0x1bc9c;
        public static readonly int[] Hooks = { Spacing, TwoColumns, ThreeColumns, Moves, Hints, HintsEnd, Keys, Redraw, TypedWord, TypedName, DictionaryWord };
        public const int RedrawPacked = (Redraw - 0x1d26 * 8) / 4;

        readonly GameSession g;
        bool menu;
        public ZorkZero(GameSession session) { g = session; }
        ZMachine M { get { return g.Machine; } }

        /// <summary>正在显示小游戏、提示目录等占用整个画面的内容，此时的文字不放进正文。</summary>
        public bool Scene { get { return menu || M.Global(ScreenGlobal) != NormalScreen; } }

        public bool Called(int routine, int[] a)
        {
            switch (routine)
            {
                case Spacing: return true;     // 图片旁边空出的行，正文排版不需要
                case TwoColumns: case ThreeColumns:
                    for (int i = 0; i < a.Length; i++)
                    {
                        int address = a[i] * 4 + 0x6c5c * 8;
                        if (i > 0) g.Emit(TextKind.Char, 0, ' ', "　　", 0);
                        g.Emit(TextKind.Packed, 0, address, M.TextAt(address), 0);
                    }
                    g.Emit(TextKind.NewLine, 0, 0, "\n", 0);
                    return true;
                case TypedWord: return Typed(a);
                case DictionaryWord: return Covered(M.TextAt(a[0]));
                case TypedName: return Typed(new[] { a[0] });
                case Moves: return MoveList();
                case Hints: case Keys: menu = true; return false;
                case HintsEnd: case Redraw: menu = false; return false;
            }
            return false;
        }

        /// <summary>这个词是中文名词换成的英文短语里靠前的词，中文已经挂在最后一个词上，不再打印。</summary>
        bool Covered(string word)
        {
            if (g.Text.English) return false;
            foreach (var t in g.Text.Typed.Values)
                if (t.Value.Length == 0 && t.Key.StartsWith(word, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>打印玩家输入过的词。a[0] 是词条地址：第 2 字节是长度，第 3 字节是在输入缓冲区里的位置。</summary>
        bool Typed(int[] a)
        {
            if (g.Text.English) return false;
            byte[] entry = M.Memory(a[0], 4), text;
            int length = a.Length > 1 ? a[1] : entry[2], at = a.Length > 2 ? a[2] : entry[3];
            text = M.Memory(0x6cb4 + at, length);
            var c = new char[length];
            for (int i = 0; i < length; i++) c[i] = (char)text[i];
            g.Emit(TextKind.TypedWord, 0, at - 1, new string(c), 0);
            return true;
        }

        /// <summary>跳棋已经走过的步数，每行四步。</summary>
        bool MoveList()
        {
            int n = M.Global(0x74);
            if (n == 0) return false;
            byte[] b = M.Memory(0x7187, n);
            for (int i = 0; i + 1 < n; i += 2)
            {
                string end = i + 3 >= n || i % 8 == 6 ? "\n" : "　";
                g.Emit(TextKind.Char, 0, 0, string.Format("{0}) {1} → {2}{3}", i / 2 + 1, (char)(64 + b[i]), (char)(64 + b[i + 1]), end), 0);
            }
            return true;
        }
    }
}
