using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ZorkCN
{
    /// <summary>画上部窗口：80 列字符网格，包括地图、边框和进度条用的 3 号字体图形。</summary>
    sealed class ScreenView : Control
    {
        Screen screen;
        float cw = 10, ch = 20;
        /// <summary>点击的格子，从 1 起；第三个参数表示是否双击。</summary>
        public Action<int, int, bool> Clicked = delegate { };
        public Action<int> Scrolled = delegate { };

        public ScreenView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Page;
        }

        public void Attach(Screen s) { screen = s; }

        /// <summary>按宽度和允许的最大高度决定格子大小，返回需要的高度。</summary>
        public int Fit(int width, int maxHeight)
        {
            if (screen == null || screen.Rows == 0) return 0;
            cw = Math.Max(4, Math.Min((width - 16) / (float)Screen.Columns, (maxHeight - 12) / (2f * screen.Rows)));
            ch = cw * 2;
            Invalidate();
            return (int)Math.Ceiling(ch * screen.Rows) + 12;
        }

        int Left0 { get { return (int)(Width - cw * Screen.Columns) / 2; } }

        static Color Ink(int c)
        {
            switch (c)
            {
                case 2: return Theme.Page;
                case 3: return Color.FromArgb(0xd8, 0x6a, 0x5c);
                case 4: return Color.FromArgb(0x79, 0xb8, 0x6a);
                case 5: return Color.FromArgb(0xe6, 0xc9, 0x5c);
                case 6: return Color.FromArgb(0x2c, 0x4a, 0x7c);
                case 7: return Color.FromArgb(0xb0, 0x7a, 0xc0);
                case 8: return Color.FromArgb(0x5f, 0xb4, 0xb8);
                default: return Theme.Text;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (screen == null) return;
            g.TranslateTransform(Left0, 6);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var han = new Font(Theme.Face, cw * 1.72f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var latin = new Font("Consolas", cw * 1.72f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var center = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip })
                for (int r = 0; r < screen.Rows; r++)
                {
                    // 先铺底色，避免相邻格子盖住字的边缘
                    for (int c = 0; c < Screen.Columns; c++)
                    {
                        Cell x = screen.Cells[r, c];
                        Color back = Ink((x.Style & 1) != 0 ? x.Fore : x.Back);
                        if (back != BackColor) using (var b = new SolidBrush(back)) g.FillRectangle(b, Edge(c * cw), Edge(r * ch), Edge((c + 1) * cw) - Edge(c * cw), Edge((r + 1) * ch) - Edge(r * ch));
                    }
                    for (int c = 0; c < Screen.Columns; c++)
                    {
                        Cell x = screen.Cells[r, c];
                        if (x.Ch == 0 || x.Ch == ' ') continue;
                        Color ink = Ink((x.Style & 1) != 0 ? x.Back : x.Fore);
                        if (x.Font == 3 && x.Ch < 128) { Glyph(g, x.Ch, c * cw, r * ch, ink); continue; }
                        bool wide = Screen.Wide(x.Ch);
                        using (var b = new SolidBrush(ink))
                            g.DrawString(x.Ch.ToString(), wide || x.Ch > 0x2000 ? han : latin, b, new RectangleF(c * cw - (wide ? 0 : cw), r * ch, wide ? cw * 2 : cw * 3, ch), center);
                    }
                }
        }

        static int Edge(float v) { return (int)Math.Round(v); }

        /// <summary>图形字符。线条画在格子正中，相邻格子自然相接。</summary>
        void Glyph(Graphics g, char c, float x, float y, Color ink)
        {
            float l = Edge(x), t = Edge(y), r = Edge(x + cw), b = Edge(y + ch), mx = (l + r) / 2, my = (t + b) / 2, w = Math.Max(1.4f, cw / 7);
            using (var brush = new SolidBrush(ink))
            using (var pen = new Pen(ink, w))
            {
                Action<int> lines = delegate(int d)  // 1 北 2 南 4 西 8 东，16 左下 32 左上 64 右上 128 右下
                {
                    if ((d & 1) != 0) g.FillRectangle(brush, mx - w / 2, t, w, my - t + w / 2);
                    if ((d & 2) != 0) g.FillRectangle(brush, mx - w / 2, my - w / 2, w, b - my + w / 2);
                    if ((d & 4) != 0) g.FillRectangle(brush, l, my - w / 2, mx - l + w / 2, w);
                    if ((d & 8) != 0) g.FillRectangle(brush, mx - w / 2, my - w / 2, r - mx + w / 2, w);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    if ((d & 16) != 0) g.DrawLine(pen, mx, my, l, b);
                    if ((d & 32) != 0) g.DrawLine(pen, mx, my, l, t);
                    if ((d & 64) != 0) g.DrawLine(pen, mx, my, r, t);
                    if ((d & 128) != 0) g.DrawLine(pen, mx, my, r, b);
                    g.SmoothingMode = SmoothingMode.None;
                };
                Action<float, float, float, float> box = delegate(float x0, float y0, float x1, float y1) { g.FillRectangle(brush, x0, y0, x1 - x0, y1 - y0); };
                switch ((int)c)
                {
                    case 0x21: Arrow(g, pen, brush, r, my, l, my); break;
                    case 0x22: Arrow(g, pen, brush, l, my, r, my); break;
                    case 0x23: lines(16 | 64); break;
                    case 0x24: lines(32 | 128); break;
                    case 0x26: case 0x27: lines(12); break;
                    case 0x28: case 0x29: lines(3); break;
                    case 0x2a: lines(13); break;
                    case 0x2b: lines(14); break;
                    case 0x2c: lines(11); break;
                    case 0x2d: lines(7); break;
                    case 0x2e: lines(9); break;
                    case 0x2f: lines(10); break;
                    case 0x30: lines(6); break;
                    case 0x31: lines(5); break;
                    case 0x32: lines(9 | 16); break;
                    case 0x33: lines(10 | 32); break;
                    case 0x34: lines(6 | 64); break;
                    case 0x35: lines(5 | 128); break;
                    case 0x36: box(l, t, r, b); break;
                    case 0x37: box(l, t, r, my); break;
                    case 0x38: box(l, my, r, b); break;
                    case 0x39: box(l, t, mx, b); break;
                    case 0x3a: box(mx, t, r, b); break;
                    case 0x3b: box(l, t, r, my); lines(2); break;
                    case 0x3c: box(l, my, r, b); lines(1); break;
                    case 0x3d: box(l, t, mx, b); lines(8); break;
                    case 0x3e: box(mx, t, r, b); lines(4); break;
                    case 0x3f: box(mx, t, r, my); break;
                    case 0x40: box(mx, my, r, b); break;
                    case 0x41: box(l, my, mx, b); break;
                    case 0x42: box(l, t, mx, my); break;
                    case 0x43: box(mx, t, r, my); lines(16); break;
                    case 0x44: box(mx, my, r, b); lines(32); break;
                    case 0x45: box(l, my, mx, b); lines(64); break;
                    case 0x46: box(l, t, mx, my); lines(128); break;
                    case 0x47: box(mx - w, my - w, mx + w, my + w); break;
                    case 0x48: box(l, t, r, t + w); break;
                    case 0x49: box(l, b - w, r, b); break;
                    case 0x4a: box(l, t, l + w, b); break;
                    case 0x4b: box(r - w, t, r, b); break;
                    case 0x4c: box(l, t, r, t + w); break;
                    case 0x4d: box(l, b - w, r, b); break;
                    case 0x58: Bar(brush, g, r - w, t, r, b); break;
                    case 0x59: Bar(brush, g, l, t, l + w, b); break;
                    case 0x5a: lines(240); break;
                    case 0x5b: lines(15); break;
                    case 0x5c: Arrow(g, pen, brush, mx, b, mx, t); break;
                    case 0x5d: Arrow(g, pen, brush, mx, t, mx, b); break;
                    case 0x5e: Arrow(g, pen, brush, mx, my, mx, t); Arrow(g, pen, brush, mx, my, mx, b); break;
                    case 0x5f: g.DrawRectangle(pen, l + w, my - cw / 2 + w, r - l - 2 * w, cw - 2 * w); break;
                    case 0x60: Mark(g, brush, l, t); break;
                    case 0x7b: case 0x7c: case 0x7d: case 0x7e:
                        box(l, t, r, b);
                        using (var back = new SolidBrush(BackColor)) using (var line = new Pen(BackColor, w))
                        {
                            if (c != 0x7e && c != 0x7c) Arrow(g, line, back, mx, my, mx, t + w);
                            if (c != 0x7e && c != 0x7b) Arrow(g, line, back, mx, my, mx, b - w);
                            if (c == 0x7e) Mark(g, back, l, t);
                        }
                        break;
                    default:
                        if (c >= 0x4f && c <= 0x57)
                        {
                            float a = t + ch * 0.22f, z = b - ch * 0.22f;
                            box(l, a, r, a + w); box(l, z - w, r, z);
                            box(l, a, l + (r - l) * (c - 0x4f) / 8, z);
                        }
                        break;
                }
            }
        }

        void Bar(Brush brush, Graphics g, float x0, float t, float x1, float b) { g.FillRectangle(brush, x0, t + ch * 0.22f, x1 - x0, b - t - ch * 0.44f); }

        void Mark(Graphics g, Brush brush, float l, float t)
        {
            using (var f = new Font("Consolas", cw * 1.72f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var s = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip })
                g.DrawString("?", f, brush, new RectangleF(l - cw, t, cw * 3, ch), s);
        }

        void Arrow(Graphics g, Pen pen, Brush brush, float x0, float y0, float x1, float y1)
        {
            float d = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)), ux = (x1 - x0) / d, uy = (y1 - y0) / d, h = cw * 0.45f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawLine(pen, x0, y0, x1 - ux * h, y1 - uy * h);
            g.FillPolygon(brush, new[] { new PointF(x1, y1), new PointF(x1 - ux * h - uy * h, y1 - uy * h + ux * h), new PointF(x1 - ux * h + uy * h, y1 - uy * h - ux * h) });
            g.SmoothingMode = SmoothingMode.None;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int col = (int)Math.Floor((e.X - Left0) / cw) + 1, row = (int)Math.Floor((e.Y - 6) / ch) + 1;
            if (e.Button == MouseButtons.Left && screen != null && col >= 1 && col <= Screen.Columns && row >= 1 && row <= screen.Rows) Clicked(col, row, e.Clicks > 1);
        }
        protected override void OnMouseWheel(MouseEventArgs e) { Scrolled(e.Delta); }
    }
}
