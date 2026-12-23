using System;
using System.Collections.Generic;
using System.Text;

namespace ZorkCN
{
    /// <summary>屏幕上的一格。汉字占两格，第二格的 Ch 为 0。</summary>
    public struct Cell
    {
        public char Ch;
        public byte Style, Font, Fore, Back;
    }

    /// <summary>第 5、6 版作品的上部窗口：80 列的字符网格。下部窗口是普通的滚动文本，不在这里。</summary>
    public sealed class Screen
    {
        public const int Columns = 80, Lines = 25;
        public readonly Cell[,] Cells = new Cell[Lines, Columns];
        public int Rows, Window, Row = 1, Col = 1, Style, Font = 1, Fore = 9, Back = 2;
        /// <summary>下部窗口的文字和背景颜色，编号按 Z-machine 标准：2 黑、3 红、4 绿、5 黄、6 蓝、7 紫、8 青、9 白。</summary>
        public int TextFore = 9, TextBack = 2;
        /// <summary>内容每次变化时加一，界面据此决定是否重画。</summary>
        public int Revision;

        public static bool Wide(char c) { return c >= '\u1100' && (c <= '\u115f' || c >= '\u2e80' && c <= '\ua4cf' || c >= '\uac00' && c <= '\ud7a3' || c >= '\uf900' && c <= '\ufaff' || c >= '\ufe30' && c <= '\ufe6f' || c >= '\uff00' && c <= '\uff60' || c >= '\uffe0' && c <= '\uffe6') || c == '“' || c == '”' || c == '‘' || c == '’' || c == '…' || c == '—'; }
        public static int Width(string s) { int n = 0; foreach (char c in s) n += Wide(c) ? 2 : 1; return n; }

        public void Clear(int from, int to)
        {
            for (int r = from; r < to; r++)
                for (int c = 0; c < Columns; c++) Cells[r, c] = new Cell { Ch = ' ', Font = 1, Fore = (byte)Fore, Back = (byte)Back };
            Revision++;
        }
        public void Reset()
        {
            Rows = Window = Style = 0;
            Row = Col = Font = 1;
            Clear(0, Lines);
        }
        /// <summary>画面副本，撤销时放回去。</summary>
        public object Checkpoint() { return new object[] { Cells.Clone(), new[] { Rows, Window, Row, Col, Style, Font, Fore, Back, TextFore, TextBack } }; }
        public void Rollback(object saved)
        {
            var o = (object[])saved;
            Array.Copy((Cell[,])o[0], Cells, Cells.Length);
            var n = (int[])o[1];
            Rows = n[0]; Window = n[1]; Row = n[2]; Col = n[3]; Style = n[4]; Font = n[5]; Fore = n[6]; Back = n[7]; TextFore = n[8]; TextBack = n[9];
            Revision++;
        }
        public void Apply(ScreenOp op, int a, int b)
        {
            switch (op)
            {
                case ScreenOp.Reset: Reset(); break;
                case ScreenOp.Window: Window = a; if (a == 1) Row = Col = 1; break;
                case ScreenOp.Split: Rows = Math.Min(a, Lines); Revision++; break;
                case ScreenOp.Erase: if (a < 0) { Clear(0, Lines); if (a == -1) { Rows = 0; Window = 0; } } else if (a == 1) Clear(0, Rows); break;
                case ScreenOp.EraseLine: for (int c = Col - 1; c < Columns; c++) Set(Row - 1, c, ' '); break;
                case ScreenOp.Cursor: Row = a; Col = b; break;
                case ScreenOp.Style: Style = a == 0 ? 0 : Style | a; break;
                case ScreenOp.Font: Font = a; break;
                case ScreenOp.Colour:
                    if (a > 0) Fore = a == 1 ? 9 : a;
                    if (b > 0) Back = b == 1 ? 2 : b;
                    if (Window == 0) { TextFore = Fore; TextBack = Back; }
                    break;
            }
        }
        void Set(int r, int c, char ch)
        {
            if (r < 0 || r >= Lines || c < 0 || c >= Columns) return;
            Cells[r, c] = new Cell { Ch = ch, Style = (byte)Style, Font = (byte)Font, Fore = (byte)Fore, Back = (byte)Back };
            Revision++;
        }
        /// <summary>从光标处写一段文字，不换行。</summary>
        public void Write(string s)
        {
            foreach (char ch in s)
            {
                if (ch == '\n') { Row++; Col = 1; continue; }
                if (ch < ' ') continue;
                Set(Row - 1, Col++ - 1, ch);
                if (Font != 3 && Wide(ch)) Set(Row - 1, Col++ - 1, '\0');
            }
        }
        public void WriteAt(int row, int col, string s) { Row = row; Col = col; Write(s); }
        /// <summary>写一段文字，并用空格补足 width 格。</summary>
        public void Field(int row, int col, int width, string s)
        {
            int w = 0, n = 0;
            while (n < s.Length && w + (Wide(s[n]) ? 2 : 1) <= width) w += Wide(s[n++]) ? 2 : 1;
            WriteAt(row, col, s.Substring(0, n) + new string(' ', width - w));
        }

        const string NoStart = "，。！？；：、）》〉」』”’…—,.!?;:)";
        const string NoEnd = "（《〈「『“‘(";
        /// <summary>按格数折行，标点不放在行首。</summary>
        public static List<string> Wrap(string text, int width)
        {
            var r = new List<string>();
            foreach (string para in text.Split('\n'))
            {
                string s = para;
                while (Width(s) > width)
                {
                    int n = 0, w = 0;
                    while (w + (Wide(s[n]) ? 2 : 1) <= width) w += Wide(s[n++]) ? 2 : 1;
                    int cut = n;
                    while (cut > 1 && (NoStart.IndexOf(s[cut]) >= 0 || NoEnd.IndexOf(s[cut - 1]) >= 0 || s[cut] < 128 && s[cut - 1] < 128 && s[cut] != ' ' && s[cut - 1] != ' ')) cut--;
                    if (cut <= 1) cut = n;
                    r.Add(s.Substring(0, cut).TrimEnd());
                    s = s.Substring(cut).TrimStart(' ');
                }
                r.Add(s);
            }
            return r;
        }

        /// <summary>3 号字体的符文换成 Unicode 符文，其他图形留给界面绘制。</summary>
        public static string Runes(string s)
        {
            const string map = "ᚪᛒᛇᛞᛖᚠᚷᚻᛁᛄᛦᛚᛗᚾᚩᖾᚳᚱᛋᛏᚢᛠᚹᛉᚥᛟ";
            var b = new StringBuilder();
            foreach (char c in s) b.Append(c >= 'a' && c <= 'z' ? map[c - 'a'] : c);
            return b.ToString();
        }

        /// <summary>下部窗口没有 3 号字体，箭头换成普通字符。</summary>
        public static string Arrows(string s)
        {
            return s.Replace('!', '←').Replace('"', '→').Replace('\\', '↑').Replace(']', '↓').Replace('^', '↕');
        }

        /// <summary>测试用：把上部窗口转成文本。</summary>
        public string Dump()
        {
            var b = new StringBuilder();
            for (int r = 0; r < Rows; r++)
            {
                var line = new StringBuilder();
                for (int c = 0; c < Columns; c++) if (Cells[r, c].Ch != 0) line.Append(Cells[r, c].Ch);
                b.Append('|').Append(line.ToString().TrimEnd()).Append('\n');
            }
            return b.ToString();
        }
    }
}
