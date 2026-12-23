using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace ZorkCN
{
    /// <summary>
    /// 画第 6 版作品的画面。原版图片按窗口大小放大；图片里的英文按语言数据里的说明盖掉，再写上中文，所以中文笔画按实际分辨率绘制。
    /// </summary>
    sealed class CanvasView : Control
    {
        GameSession session;
        Bitmap buffer;
        int shown = -1;
        float sx = 3, sy = 3.6f;
        int left, top;
        int[] palette = new int[0];
        readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
        /// <summary>点击的位置，单位是原版画面的像素，从 1 起；第三个参数表示是否双击。</summary>
        public Action<int, int, bool> Clicked = delegate { };

        public CanvasView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Page;
        }
        public void Attach(GameSession s) { session = s; shown = -1; cache.Clear(); }

        protected override void OnResize(EventArgs e) { base.OnResize(e); shown = -1; }

        /// <summary>原版画面是 320×200，在 4:3 的屏幕上显示。</summary>
        void Fit()
        {
            float s = Math.Max(1, Math.Min(Width / 320f, Height / 240f));
            sx = s;
            sy = s * 1.2f;
            left = (int)(Width - 320 * sx) / 2;
            top = (int)(Height - 200 * sy) / 2;
        }
        Rectangle Area(int x, int y, int w, int h)
        {
            int l = (int)Math.Round((x - 1) * sx), t = (int)Math.Round((y - 1) * sy);
            return new Rectangle(l, t, (int)Math.Round((x - 1 + w) * sx) - l, (int)Math.Round((y - 1 + h) * sy) - t);
        }

        /// <summary>0 号窗口在控件里的位置，正文控件放在这里；不需要显示正文时为空。</summary>
        public Rectangle TextArea
        {
            get
            {
                if (session == null || !session.Canvas.TextShown) return Rectangle.Empty;
                Fit();
                int[] p = session.Canvas.Windows[0].P;
                Rectangle r = Area(p[1], p[0], p[3], p[2]);
                r.Offset(left, top);
                return r;
            }
        }

        public static Color Ink(int c)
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
                case 10: return Color.FromArgb(0xb8, 0xb8, 0xb4);
                case 11: return Color.FromArgb(0x8a, 0x8a, 0x88);
                case 12: return Color.FromArgb(0x58, 0x58, 0x58);
                default: return Theme.Text;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            if (session == null) return;
            Fit();
            Render();
            e.Graphics.DrawImageUnscaled(buffer, left, top);
        }

        void Render()
        {
            int w = (int)Math.Round(320 * sx), h = (int)Math.Round(200 * sy);
            if (buffer != null && shown == session.Canvas.Revision && buffer.Width == w && buffer.Height == h) return;
            if (buffer == null || buffer.Width != w || buffer.Height != h)
            {
                if (buffer != null) buffer.Dispose();
                buffer = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                foreach (Bitmap b in cache.Values) b.Dispose();
                cache.Clear();
            }
            using (Graphics g = Graphics.FromImage(buffer))
            {
                g.Clear(BackColor);
                foreach (Mark m in session.Canvas.Marks)
                {
                    Rectangle r = Area(m.X, m.Y, m.W, m.H);
                    if (m.Picture > 0) g.DrawImageUnscaled(Scaled(m.Picture, r.Width, r.Height), r.Location);
                    else if (m.Text == null) using (var b = new SolidBrush(m.Back < 0 ? Under(r) : Ink(m.Back))) g.FillRectangle(b, r);
                    else DrawText(g, m, r);
                }
            }
            shown = session.Canvas.Revision;
        }

        Color Under(Rectangle r) { return buffer.GetPixel(Math.Max(0, Math.Min(buffer.Width - 1, r.X + 1)), Math.Max(0, Math.Min(buffer.Height - 1, r.Y + 1))); }

        void DrawText(Graphics g, Mark m, Rectangle r)
        {
            Color under = m.Back < 0 ? Under(r) : Ink(m.Back), ink = Ink(m.Fore);
            if ((m.Style & 1) != 0) { Color c = under; under = ink; ink = c; }
            if (m.Back >= 0 || m.Cover || (m.Style & 1) != 0) using (var b = new SolidBrush(under)) g.FillRectangle(b, r);
            Write(g, m.Text, r.X, r.Y, r.Height, ink, (m.Style & 2) != 0);
        }

        /// <summary>按等宽格子写一行字，汉字占 8 个单位，西文占 5 个。</summary>
        void Write(Graphics g, string s, float x, float y, float height, Color ink, bool bold)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float size = Math.Min(Canvas.WideWidth * sx * 0.97f, height * 0.86f);
            using (var han = new Font(Theme.Face, size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var latin = new Font("Consolas", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(ink))
            using (var center = Centered())
                foreach (char c in s)
                {
                    bool wide = Screen.Wide(c);
                    float w = (wide ? Canvas.WideWidth : Canvas.CharWidth) * sx;
                    if (c != ' ') g.DrawString(c.ToString(), wide || c > 0x2000 ? han : latin, brush, new RectangleF(x - w + (c == '“' || c == '‘' ? w * 0.25f : c == '”' || c == '’' ? -w * 0.25f : 0), y, w * 3, height), center);
                    x += w;
                }
        }
        static StringFormat Centered()
        {
            return new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip };
        }

        /// <summary>放进正文的图片。房间图标只有一种颜色，用正文的强调色。</summary>
        public Bitmap Inline(int id, float scale)
        {
            Fit();
            foreach (Mark m in session.Canvas.Marks) if (m.Picture > 0) UsePalette(session.Canvas.Pictures.Find(m.Picture));
            Pictures.Picture p = session.Canvas.Pictures.Find(id);
            int w = Math.Max(1, (int)(p.Width * scale)), h = Math.Max(1, (int)(p.Height * scale * 1.2f));
            var r = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(r))
            {
                g.Clear(Paper);
                g.DrawImageUnscaled(Build(p, w, h), 0, 0);
            }
            return r;
        }
        /// <summary>抄本里代替图片的文字，例如章首的大字。</summary>
        public string Letter(int id)
        {
            List<string[]> ops;
            if (!session.Text.English && session.Data.PictureText.TryGetValue(id, out ops) && id < 5 | id == 440)
                foreach (string[] o in ops) if (o[0] == "text") return o[o.Length - 1];
            return "";
        }

        /// <summary>正文的底色和字色，玩家可以在游戏里改。</summary>
        public Color Paper { get { return session == null ? Theme.Page : Ink(session.Canvas.Windows[0].Back); } }
        public Color TextInk { get { return session == null ? Theme.Text : Ink(session.Canvas.Windows[0].Fore); } }

        void UsePalette(Pictures.Picture p)
        {
            int[] own = p == null ? null : session.Canvas.Pictures.Palette(p);
            if (own != null && own.Length > 0) palette = own;
        }

        Bitmap Scaled(int id, int w, int h)
        {
            Pictures.Picture p = session.Canvas.Pictures.Find(id);
            UsePalette(p);
            string key = id + "/" + w + "/" + h + "/" + (p.Colours == 0 && palette.Length > 0 ? string.Join(",", palette) : "") + session.Text.English;
            Bitmap b;
            if (!cache.TryGetValue(key, out b)) cache[key] = b = Build(p, w, h);
            return b;
        }

        Bitmap Build(Pictures.Picture p, int w, int h)
        {
            UsePalette(p);
            byte[] px = session.Canvas.Pictures.Pixels(p);
            var colours = new int[256];
            for (int i = 1; i < 256; i++) colours[i] = i - 2 >= 0 && i - 2 < palette.Length ? palette[i - 2] | unchecked((int)0xff000000) : unchecked((int)0xff000000);
            if (p.Id >= 205 && p.Id <= 329 && !OnMap) colours[6] = Theme.OnPaper(Theme.Brass, Paper).ToArgb();
            // 先按整数倍放大，再缩到需要的大小，像素边缘清楚而且大小均匀
            const int k = 4;
            using (var big = new Bitmap(p.Width * k, p.Height * k, PixelFormat.Format32bppArgb))
            {
                BitmapData d = big.LockBits(new Rectangle(0, 0, big.Width, big.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                var row = new int[big.Width];
                for (int y = 0; y < p.Height; y++)
                {
                    for (int x = 0; x < p.Width; x++) for (int i = 0; i < k; i++) row[x * k + i] = px[y * p.Width + x] == 0 ? 0 : colours[px[y * p.Width + x]];
                    for (int i = 0; i < k; i++) System.Runtime.InteropServices.Marshal.Copy(row, 0, new IntPtr(d.Scan0.ToInt64() + (long)d.Stride * (y * k + i)), row.Length);
                }
                big.UnlockBits(d);
                var r = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(r))
                using (var wrap = new ImageAttributes())
                {
                    wrap.SetWrapMode(WrapMode.TileFlipXY);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(big, new Rectangle(0, 0, w, h), 0, 0, big.Width, big.Height, GraphicsUnit.Pixel, wrap);
                    Harden(r, px, p, colours);
                    List<string[]> ops;
                    if (!session.Text.English && session.Data.PictureText.TryGetValue(p.Id, out ops)) Translate(g, r, ops, w / (float)p.Width, h / (float)p.Height, colours);
                }
                return r;
            }
        }
        /// <summary>缩放会让边缘半透明，叠放的图片之间露出残影。按原图决定每个点透明还是不透明。</summary>
        static void Harden(Bitmap b, byte[] px, Pictures.Picture p, int[] colours)
        {
            BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            var row = new int[b.Width];
            for (int y = 0; y < b.Height; y++)
            {
                var at = new IntPtr(d.Scan0.ToInt64() + (long)d.Stride * y);
                System.Runtime.InteropServices.Marshal.Copy(at, row, 0, row.Length);
                int py = Math.Min(p.Height - 1, (2 * y + 1) * p.Height / (2 * b.Height)), from = py * p.Width;
                int up = py > 0 ? -p.Width : 0, down = py + 1 < p.Height ? p.Width : 0;
                for (int x = 0; x < row.Length; x++)
                {
                    int at0 = Math.Min(p.Width - 1, (2 * x + 1) * p.Width / (2 * b.Width)), i = from + at0, c = px[i];
                    if (c == 0) row[x] = 0;
                    else if ((row[x] >> 24 & 255) < 255 || Same(c, px[i + up]) && Same(c, px[i + down]) && Same(c, px[at0 > 0 ? i - 1 : i]) && Same(c, px[at0 + 1 < p.Width ? i + 1 : i])) row[x] = colours[c];
                }
                System.Runtime.InteropServices.Marshal.Copy(row, 0, at, row.Length);
            }
            b.UnlockBits(d);
        }
        static bool Same(int c, int near) { return near == c || near == 0; }
        /// <summary>地图上的图标用原来的颜色。</summary>
        bool OnMap { get { foreach (Mark m in session.Canvas.Marks) if (m.Picture == 163) return true; return false; } }

        static float N(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }
        static Color Pick(string s, int[] colours) { return s[0] == '#' ? ColorTranslator.FromHtml(s) : Color.FromArgb(colours[int.Parse(s)]); }

        /// <summary>
        /// 把图片里的英文换成中文。坐标是图片自身的像素。
        /// fill x y 宽 高 颜色；clear x y 宽 高（变成透明）；copy x y 宽 高 目标x 目标y（取自原图）；
        /// carve x y 宽 高 材质x 材质y 材质宽 材质高 字体 文字（字形撑满方框，用图片里的一块当材质）；
        /// text x y 宽 高 字号 颜色 描边颜色或- 字体 文字（在方框内居中，“/”换行）。
        /// </summary>
        static void Translate(Graphics g, Bitmap bmp, List<string[]> ops, float kx, float ky, int[] colours)
        {
            Bitmap original = ops.Exists(delegate(string[] o) { return o[0] == "copy" || o[0] == "carve"; }) ? (Bitmap)bmp.Clone() : bmp;
            foreach (string[] o in ops)
            {
                float x = N(o[1]) * kx, y = N(o[2]) * ky, w = N(o[3]) * kx, h = N(o[4]) * ky;
                g.SmoothingMode = SmoothingMode.None;
                if (o[0] == "fill") using (var b = new SolidBrush(Pick(o[5], colours))) g.FillRectangle(b, x, y, w, h);
                else if (o[0] == "clear")
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    using (var b = new SolidBrush(Color.Transparent)) g.FillRectangle(b, x, y, w, h);
                    g.CompositingMode = CompositingMode.SourceOver;
                }
                else if (o[0] == "copy")
                {
                    var from = Rectangle.Round(new RectangleF(x, y, w, h));
                    from.Intersect(new Rectangle(0, 0, bmp.Width, bmp.Height));
                    using (Bitmap part = original.Clone(from, PixelFormat.Format32bppPArgb)) g.DrawImage(part, new RectangleF(N(o[5]) * kx, N(o[6]) * ky, w, h));
                }
                else if (o[0] == "carve")
                    Carve(g, original, new RectangleF(x, y, w, h), Rectangle.Round(new RectangleF(N(o[5]) * kx, N(o[6]) * ky, N(o[7]) * kx, N(o[8]) * ky)), o[9], o[10], kx);
                else
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var path = new GraphicsPath())
                    using (var family = Family(o[8]))
                    using (var f = Centered())
                    {
                        path.AddString(o[9].Replace('/', '\n'), family, family.IsStyleAvailable(FontStyle.Bold) ? (int)FontStyle.Bold : 0, N(o[5]) * ky, new RectangleF(x - 200, y, w + 400, h), f);
                        if (o[7] != "-") using (var pen = new Pen(Pick(o[7], colours), Math.Max(1.5f, ky * 1.4f)) { LineJoin = LineJoin.Round }) g.DrawPath(pen, path);
                        using (var b = new SolidBrush(Pick(o[6], colours))) g.FillPath(b, path);
                    }
                }
            }
            if (original != bmp) original.Dispose();
        }
        /// <summary>标题的石刻大字：左上边缘受光，右下是阴影。</summary>
        static void Carve(Graphics g, Bitmap bmp, RectangleF box, Rectangle material, string font, string text, float k)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = new GraphicsPath())
            using (var family = Family(font))
            using (Bitmap part = bmp.Clone(material, PixelFormat.Format32bppPArgb))
            using (var stone = new TextureBrush(part, WrapMode.Tile))
            using (var light = new SolidBrush(Color.FromArgb(0xaa, 0xaa, 0xaa)))
            using (var shade = new Pen(Color.Black, k * 3) { LineJoin = LineJoin.Round })
            {
                path.AddString(text, family, family.IsStyleAvailable(FontStyle.Bold) ? (int)FontStyle.Bold : 0, 100, PointF.Empty, StringFormat.GenericTypographic);
                RectangleF b = path.GetBounds();
                using (var m = new Matrix(b, new[] { box.Location, new PointF(box.Right, box.Top), new PointF(box.Left, box.Bottom) })) path.Transform(m);
                stone.TranslateTransform(box.X, box.Y);
                g.DrawPath(shade, path);
                g.TranslateTransform(-k * 0.7f, -k * 0.7f);
                g.FillPath(light, path);
                g.ResetTransform();
                g.FillPath(stone, path);
            }
        }
        /// <summary>楷体按系统装有的字体依次选择，都没有时用界面字体。</summary>
        static FontFamily Family(string name)
        {
            foreach (string f in name == "楷" ? new[] { "KaiTi", "STKaiti", "SimSun" } : new[] { name })
                try { if (f != "黑") return new FontFamily(f); }
                catch (ArgumentException) { }
            return new FontFamily(Theme.Face);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int x = (int)Math.Floor((e.X - left) / sx) + 1, y = (int)Math.Floor((e.Y - top) / sy) + 1;
            if (e.Button == MouseButtons.Left && x >= 1 && x <= 320 && y >= 1 && y <= 200) Clicked(x, y, e.Clicks > 1);
        }
    }
}
