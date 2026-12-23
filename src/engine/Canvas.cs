using System;
using System.Collections.Generic;
using System.Text;

namespace ZorkCN
{
    /// <summary>画面上的一个元素。坐标从 1 起，单位是原版画面的像素（320×200）。</summary>
    public sealed class Mark
    {
        public int X, Y, W, H;
        /// <summary>图片编号，0 表示不是图片。</summary>
        public int Picture;
        /// <summary>文字，null 表示只填底色。</summary>
        public string Text;
        /// <summary>颜色编号按 Z-machine 标准；Back 为 -1 表示直接写在原有画面上。</summary>
        public int Fore, Back, Style;
        /// <summary>Back 为 -1，但下面还压着没有完全盖住的旧文字，要先用画面上的颜色盖掉。</summary>
        public bool Cover;
    }

    /// <summary>第 6 版作品的画面：8 个窗口，加上图片和文字的绘制记录。0 号窗口的正文不在这里，由界面用滚动文本显示。</summary>
    public sealed class Canvas
    {
        public const int Width = 320, Height = 200, CharWidth = 5, CharHeight = 8, WideWidth = 8;

        public sealed class Window
        {
            /// <summary>编号按标准：0 纵坐标、1 横坐标、2 高、3 宽、4 光标行、5 光标列、6 左边距、7 右边距、8 换行时调用的例程、9 剩余行数、10 样式、12 字体、13 字号、14 属性、15 行数。</summary>
            public int[] P = new int[16];
            public int Fore = 9, Back = 2;
        }
        public readonly Window[] Windows = new Window[8];
        public int Current;
        readonly List<Mark> marks = new List<Mark>();
        public int Revision;
        /// <summary>0 号窗口正在按正文方式使用，界面应当显示正文区域。</summary>
        public bool TextShown = true;
        Pictures pictures;

        public Canvas(Pictures p) { pictures = p; Reset(); }
        public Pictures Pictures { get { return pictures; } }
        public IList<Mark> Marks { get { return marks; } }
        public Window Cur { get { return Windows[Current]; } }
        /// <summary>0 号窗口的正文交给界面排版；玩法提示的目录关掉了自动换行，按坐标画在这里。</summary>
        public bool Flow { get { return Current == 0 && (Windows[0].P[14] & 1) != 0; } }

        public void Reset()
        {
            for (int i = 0; i < 8; i++)
            {
                Windows[i] = new Window();
                int[] p = Windows[i].P;
                p[0] = p[1] = p[4] = p[5] = 1;
                p[12] = 1;
                p[13] = CharHeight << 8 | CharWidth;
                p[14] = i == 0 ? 15 : 8;
            }
            Windows[0].P[2] = Windows[7].P[2] = Height;
            Windows[0].P[3] = Windows[1].P[3] = Windows[7].P[3] = Width;
            Current = 0;
            TextShown = true;
            Clear();
        }
        void Clear() { marks.Clear(); Revision++; }

        public object Checkpoint()
        {
            var w = new Window[8];
            for (int i = 0; i < 8; i++) w[i] = new Window { P = (int[])Windows[i].P.Clone(), Fore = Windows[i].Fore, Back = Windows[i].Back };
            return new object[] { w, marks.ToArray(), Current, TextShown };
        }
        public void Rollback(object saved)
        {
            var o = (object[])saved;
            for (int i = 0; i < 8; i++)
            {
                Window w = ((Window[])o[0])[i];
                Windows[i] = new Window { P = (int[])w.P.Clone(), Fore = w.Fore, Back = w.Back };
            }
            marks.Clear();
            marks.AddRange((Mark[])o[1]);
            Current = (int)o[2];
            TextShown = (bool)o[3];
            Revision++;
        }

        static int CharUnits(char c) { return Screen.Wide(c) ? WideWidth : c < ' ' ? 0 : CharWidth; }
        public static int Measure(string s) { int n = 0; foreach (char c in s) n += CharUnits(c); return n; }

        /// <summary>加一个元素，去掉被它完全盖住的旧元素。</summary>
        void Add(Mark m, bool opaque)
        {
            if (opaque)
                marks.RemoveAll(delegate(Mark o) { return o.X >= m.X && o.Y >= m.Y && o.X + o.W <= m.X + m.W && o.Y + o.H <= m.Y + m.H; });
            if (m.Back < 0)
            {
                foreach (Mark o in marks) m.Cover |= o.Text != null && o.X < m.X + m.W && m.X < o.X + o.W && o.Y < m.Y + m.H && m.Y < o.Y + o.H;
                if (m.Text == null && !m.Cover) { Revision++; return; }
            }
            marks.Add(m);
            Revision++;
        }
        void Fill(int x, int y, int w, int h, int back)
        {
            if (w > 0 && h > 0) Add(new Mark { X = x, Y = y, W = w, H = h, Back = back }, true);
        }

        public void Draw(int id, int y, int x)
        {
            Pictures.Picture p = pictures.Find(id);
            if (p == null || p.Data == 0) return;
            Window w = Cur;
            if (y == 0) y = w.P[4];
            if (x == 0) x = w.P[5];
            bool full = p.Width >= Width && p.Height >= Height;
            Add(new Mark { X = w.P[1] + x - 1, Y = w.P[0] + y - 1, W = p.Width, H = p.Height, Picture = id }, pictures.Solid(p));
            if (full) TextShown = false;
        }

        /// <summary>在当前窗口的光标处写字。窗口打开了自动换行时折行。</summary>
        public void Write(string text)
        {
            Window w = Cur;
            int right = w.P[3] - w.P[7];
            foreach (string part in Lines(text))
            {
                if (part == "\n") { NewLine(w); continue; }
                string s = part;
                while (s.Length > 0)
                {
                    string now = s;
                    if ((w.P[14] & 1) != 0 && w.P[5] - 1 + Measure(s) > right) now = Fit(s, right - w.P[5] + 1, w.P[5] <= 1 + w.P[6]);
                    if (now.Length > 0) Put(w, now);
                    s = s.Substring(now.Length);
                    if (s.Length > 0) { NewLine(w); s = s.TrimStart(' '); }
                }
            }
        }
        static IEnumerable<string> Lines(string s)
        {
            int at = 0;
            for (int i = 0; i <= s.Length; i++)
            {
                if (i < s.Length && s[i] != '\n') continue;
                if (i > at) yield return s.Substring(at, i - at);
                if (i < s.Length) yield return "\n";
                at = i + 1;
            }
        }
        void Put(Window w, string s)
        {
            int width = Measure(s);
            Mark last = marks.Count > 0 ? marks[marks.Count - 1] : null;
            int x = w.P[1] + w.P[5] - 1, y = w.P[0] + w.P[4] - 1, style = w.P[10];
            if (last != null && last.Text != null && last.Y == y && last.X + last.W == x && last.Fore == w.Fore && last.Back == w.Back && last.Style == style)
            {
                marks.RemoveAt(marks.Count - 1);
                Add(new Mark { X = last.X, Y = y, W = last.W + width, H = CharHeight, Text = last.Text + s, Fore = w.Fore, Back = w.Back, Style = style }, true);
            }
            else Add(new Mark { X = x, Y = y, W = width, H = CharHeight, Text = s, Fore = w.Fore, Back = w.Back, Style = style }, true);
            w.P[5] += width;
            int[] t = Windows[0].P;     // 写到了正文区里，例如功能键设置，此时不能让正文盖住
            if (Current != 0 && x < t[1] + t[3] && t[1] < x + width && y < t[0] + t[2] && t[0] < y + CharHeight) TextShown = false;
        }
        static void NewLine(Window w) { w.P[4] += CharHeight; w.P[5] = 1 + w.P[6]; }

        const string NoStart = "，。！？；：、）》〉」』”’…—,.!?;:)";
        const string NoEnd = "（《〈「『“‘(";
        /// <summary>取出一行放得下的开头。start 为真表示光标在行首，至少要取一个字。</summary>
        static string Fit(string s, int width, bool start)
        {
            int n = 0, used = 0;
            while (n < s.Length && used + CharUnits(s[n]) <= width) used += CharUnits(s[n++]);
            int cut = n;
            while (cut > 0 && cut < s.Length && (NoStart.IndexOf(s[cut]) >= 0 || NoEnd.IndexOf(s[cut - 1]) >= 0 || s[cut] < 128 && s[cut - 1] < 128 && s[cut] != ' ' && s[cut - 1] != ' ')) cut--;
            if (cut == 0 && start) cut = Math.Max(1, n);
            return s.Substring(0, cut);
        }

        public void Erase(int n)
        {
            if (n < 0)
            {
                int back = Windows[0].Back;
                Clear();
                if (back != 2 && back > 0) Fill(1, 1, Width, Height, back);
                foreach (Window w in Windows) { w.P[4] = 1; w.P[5] = 1 + w.P[6]; }
                if (n == -1) { Current = 0; TextShown = true; }
                return;
            }
            Window e = Windows[n];
            if (n == 0) TextShown = (e.P[14] & 1) != 0;
            Fill(e.P[1], e.P[0], e.P[3], e.P[2], n == 7 ? Windows[0].Back : e.Back);   // 7 号窗口是整个画面，和正文用同一种底色
            e.P[4] = 1;
            e.P[5] = 1 + e.P[6];
        }
        public void EraseLine()
        {
            Window w = Cur;
            Fill(w.P[1] + w.P[5] - 1, w.P[0] + w.P[4] - 1, w.P[3] - w.P[5] + 1, CharHeight, w.Back);
        }
        /// <summary>窗口编号 -3 表示当前窗口。</summary>
        public Window At(int n) { return n < 0 || n > 7 ? Cur : Windows[n]; }

        /// <summary>测试用：按位置列出画面上的图片和文字。</summary>
        public string Dump()
        {
            var b = new StringBuilder();
            var copy = new List<Mark>(marks);
            foreach (Mark m in copy)
                if (m.Picture > 0) b.AppendFormat("|{0},{1} 图片 {2}\n", m.X, m.Y, m.Picture);
                else if (m.Text != null && m.Text.Trim().Length > 0) b.AppendFormat("|{0},{1} {2}  ({3}/{4}/{5})\n", m.X, m.Y, m.Text, m.Fore, m.Back, m.Style);
            int[] p = Windows[0].P;
            b.AppendFormat("|正文区 {0},{1} {2}×{3} {4}\n", p[1], p[0], p[3], p[2], TextShown ? "显示" : "隐藏");
            return b.ToString();
        }
    }
}
