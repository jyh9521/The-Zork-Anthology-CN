using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ZorkCN.Setup
{
    /// <summary>列表里的一部游戏。</summary>
    public sealed class GameRow
    {
        public SupportedGame Game;
        public string Folder, Problem, Note;
        public Installer Installer;
        public InstallState State;

        public bool Found { get { return Folder != null; } }
        public bool Ready { get { return Installer != null && Problem == null; } }
        public bool CanInstall { get { return Ready && State != InstallState.Installed; } }
        public bool CanRemove { get { return Ready && State != InstallState.Original; } }
        public string Verb { get { return !Ready ? "安装" : State == InstallState.OtherVersion ? "更新" : State == InstallState.Interrupted ? "修复" : "安装"; } }

        public string Status
        {
            get
            {
                if (!Found) return "没有找到";
                if (!Ready) return "不能安装";
                switch (State)
                {
                    case InstallState.Original: return "可以安装";
                    case InstallState.Installed: return "已安装 " + Installer.InstalledVersion;
                    case InstallState.OtherVersion: return "可以更新";
                    default: return "需要修复";
                }
            }
        }

        public string Detail
        {
            get
            {
                if (!Found) return "没有找到这部游戏。\n如果已经安装，请用“选择位置”找到它的文件夹。";
                if (!Ready) return Folder + "\n" + Problem;
                string s = State == InstallState.Original ? "可以安装，装好以后照常从 GOG GALAXY 或快捷方式启动。" :
                    State == InstallState.Installed ? "已安装中文版 " + Installer.InstalledVersion + "，照常启动游戏就会进入中文版。" :
                    State == InstallState.OtherVersion ? "已安装中文版 " + Installer.InstalledVersion + "，可以直接更新，存档不受影响。" :
                    "上次的安装没有完成，或者游戏被修复过。可以修复，也可以卸载。";
                return Folder + "\n" + s;
            }
        }

        public void Check()
        {
            Installer = null;
            Problem = null;
            if (Folder == null) return;
            try
            {
                Installer = Installer.Open(Folder);
                if (Installer.Game.Id != Game.Id) throw new SetupException("这个文件夹里是另一部游戏：《" + Installer.Game.Title + "》");
                State = Installer.State();
            }
            catch (Exception e)
            {
                if (!SetupForm.Expected(e)) throw;
                Problem = e.Message;
            }
        }
    }

    /// <summary>
    /// 仿 DOS 时代的安装界面。先用 16 点阵字画在 640×400 的画布上，再按整数倍放大，所以在高分屏上仍是清楚的像素画面。
    /// </summary>
    public sealed class SetupForm : Form
    {
        const int W = 640, H = 400, RowTop = 118, RowStep = 20;
        static readonly Color Night = Color.FromArgb(0, 0, 0), Blue = Color.FromArgb(0, 0, 170), Cyan = Color.FromArgb(85, 255, 255), Grey = Color.FromArgb(170, 170, 170),
            Dark = Color.FromArgb(85, 85, 85), White = Color.White, Yellow = Color.FromArgb(255, 255, 85), Green = Color.FromArgb(85, 255, 85), Brown = Color.FromArgb(170, 85, 0),
            Forest = Color.FromArgb(0, 170, 0), Red = Color.FromArgb(255, 85, 85);

        readonly Font font = new Font("NSimSun", 16, GraphicsUnit.Pixel), big = new Font("NSimSun", 32, FontStyle.Bold, GraphicsUnit.Pixel);
        readonly Bitmap canvas = new Bitmap(W, H);
        readonly int zoom;
        readonly string[] labels = { "安装全部", "安装", "卸载", "选择位置", "退出", "伯翎飞云" };
        const int Link = 5;   // 右下角的作者链接，排在按钮后面
        const string Home = "https://blog.blfy.cc/";
        internal readonly List<GameRow> Rows = new List<GameRow>();
        internal int Row, Button;
        internal string Notice;

        public SetupForm() : this(true) { }

        internal SetupForm(bool detect)
        {
            Text = "《佐克选集》简体中文汉化补丁";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            using (Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("setup.ico")) Icon = new Icon(s);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            KeyPreview = true;
            using (Graphics g = CreateGraphics()) zoom = Math.Max(1, (int)Math.Round(g.DpiX / 64));
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            while (zoom > 1 && (W * zoom > area.Width || H * zoom + 60 > area.Height)) zoom--;
            ClientSize = new Size(W * zoom, H * zoom);
            foreach (SupportedGame g in SupportedGame.All()) Rows.Add(new GameRow { Game = g, Folder = detect ? Detect(g) : null });
            Rescan();
            Row = Math.Max(0, Rows.FindIndex(delegate(GameRow r) { return r.CanInstall; }));
            Focus(0);
        }

        static string Detect(SupportedGame g)
        {
            using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
            using (RegistryKey k = b.OpenSubKey(@"SOFTWARE\GOG.com\Games\" + g.GogId))
            {
                string p = k == null ? null : k.GetValue("path") as string;
                return p != null && Directory.Exists(p) ? p : null;
            }
        }

        void Rescan()
        {
            foreach (GameRow r in Rows) r.Check();
            Invalidate();
        }

        bool Enabled_(int b)
        {
            return b == 0 ? Rows.Exists(delegate(GameRow r) { return r.CanInstall; }) : b == 1 ? Rows[Row].CanInstall : b == 2 ? Rows[Row].CanRemove : true;
        }

        /// <summary>从 b 开始找一个能用的按钮。</summary>
        void Focus(int b, int step = 1)
        {
            for (int i = 0; i < labels.Length && !Enabled_(b); i++) b = (b + step + labels.Length) % labels.Length;
            Button = b;
            Invalidate();
        }

        /// <summary>选中的文件夹可以是一部游戏，也可以是装着几部游戏的上级文件夹。</summary>
        internal void AddFolder(string folder)
        {
            var found = new List<string>();
            string problem = null;
            var folders = new List<string> { folder };
            try { folders.AddRange(Directory.GetDirectories(folder)); }
            catch (Exception e) { if (!Expected(e)) throw; }
            foreach (string f in folders)
                try
                {
                    Installer i = Installer.Open(f);
                    GameRow r = Rows.Find(delegate(GameRow x) { return x.Game.Id == i.Game.Id; });
                    r.Folder = f;
                    r.Note = null;
                    if (found.Count == 0) Row = Rows.IndexOf(r);
                    found.Add("《" + r.Game.Title + "》");
                    if (f == folder) break;
                }
                catch (Exception e)
                {
                    if (!Expected(e)) throw;
                    if (f == folder) problem = e.Message;
                }
            Notice = found.Count > 0 ? "找到了" + string.Join("", found.ToArray()) : folder + "\n" + problem;
            Rescan();
            Focus(Rows[Row].CanInstall && found.Count > 0 ? 1 : 3);
        }

        internal void Install(IEnumerable<GameRow> rows)
        {
            var done = new List<string>();
            var failed = new List<string>();
            foreach (GameRow r in rows)
                if (r.CanInstall && Try(r, delegate { r.Installer.Install(); })) done.Add("《" + r.Game.Title + "》");
                else if (r.Note != null) failed.Add("《" + r.Game.Title + "》");
            Notice = (done.Count > 0 ? "装好了" + string.Join("", done.ToArray()) + "\n请照常启动游戏。" : "") +
                (failed.Count > 0 ? (done.Count > 0 ? "\n" : "") + "没有装上" + string.Join("", failed.ToArray()) + "，选中它可以看到原因。" : "");
            if (failed.Count == 1 && done.Count == 0) { Row = Rows.FindIndex(delegate(GameRow r) { return r.Note != null; }); Notice = null; }
            Rescan();
            Focus(failed.Count > 0 ? 0 : 4);
        }

        internal void Remove(GameRow r)
        {
            Notice = Try(r, delegate { r.Installer.Uninstall(); }) ? "已卸载，《" + r.Game.Title + "》恢复原样。\n存档仍保留在“保存的游戏\\Zork CN”文件夹。" : null;
            Rescan();
            Focus(4);
        }

        bool Try(GameRow r, Action work)
        {
            r.Note = null;
            try { work(); return true; }
            catch (Exception e)
            {
                if (!Expected(e)) throw;
                r.Note = e.Message;
                return false;
            }
        }

        void Press(int b)
        {
            if (!Enabled_(b)) return;
            Button = b;
            if (b == 4) { Close(); return; }
            if (b == Link) { OpenHome(); return; }
            if (b == 3)
            {
                using (var f = new FolderBrowserDialog { Description = "选择游戏文件夹，也可以选择装着几部佐克的上级文件夹", SelectedPath = Rows[Row].Folder ?? "", ShowNewFolderButton = false })
                    if (f.ShowDialog(this) == DialogResult.OK) AddFolder(f.SelectedPath);
                return;
            }
            Cursor = Cursors.WaitCursor;
            Notice = "请稍等……";
            Refresh();
            try
            {
                if (b == 0) Install(Rows.ToArray());
                if (b == 1) Install(new[] { Rows[Row] });
                if (b == 2) Remove(Rows[Row]);
            }
            finally { Cursor = Cursors.Default; }
        }

        /// <summary>安装程序有管理员权限，交给资源管理器打开，浏览器就不会也带着管理员权限。</summary>
        void OpenHome()
        {
            try { using (System.Diagnostics.Process.Start("explorer.exe", Home)) { } }
            catch (System.ComponentModel.Win32Exception) { Notice = "打不开浏览器，请手动访问 " + Home; }
            Invalidate();
        }

        void Select(int row)
        {
            Row = (row + Rows.Count) % Rows.Count;
            Notice = null;
            Focus(Button);
        }

        // ---- 输入 ----

        protected override bool ProcessCmdKey(ref Message m, Keys key)
        {
            switch (key)
            {
                case Keys.Up: Select(Row - 1); return true;
                case Keys.Down: Select(Row + 1); return true;
                case Keys.Left: case Keys.Shift | Keys.Tab: Focus((Button + labels.Length - 1) % labels.Length, -1); return true;
                case Keys.Right: case Keys.Tab: Focus((Button + 1) % labels.Length); return true;
                case Keys.Enter: case Keys.Space: Press(Button); return true;
                case Keys.Escape: Close(); return true;
            }
            return base.ProcessCmdKey(ref m, key);
        }

        static Rectangle ButtonAt(int i) { return i == Link ? new Rectangle(W - 80, H - 20, 72, 20) : new Rectangle(20 + i * 122, 340, 112, 24); }

        int Hit(Point p, out bool button)
        {
            p = new Point(p.X / zoom, p.Y / zoom);
            button = true;
            for (int i = 0; i < labels.Length; i++) if (ButtonAt(i).Contains(p)) return i;
            button = false;
            int row = (p.Y - RowTop) / RowStep;
            return p.Y >= RowTop && row < Rows.Count && p.X > 12 && p.X < W - 12 ? row : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool button;
            int i = Hit(e.Location, out button);
            Cursor = i >= 0 && (!button || Enabled_(i)) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            bool button;
            int i = Hit(e.Location, out button);
            if (i < 0 || e.Button != MouseButtons.Left) return;
            if (button) Press(i); else Select(i);
        }

        // ---- 画面 ----

        protected override void OnPaint(PaintEventArgs e)
        {
            using (Graphics g = Graphics.FromImage(canvas)) Draw(g);
            e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            e.Graphics.DrawImage(canvas, new Rectangle(0, 0, W * zoom, H * zoom), new Rectangle(0, 0, W, H), GraphicsUnit.Pixel);
        }

        void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.None;
            g.Clear(Blue);
            Scene(g);
            Frame(g, new Rectangle(8, 100, W - 16, 126));
            Print(g, " 找到的游戏 ", 24, 92, Cyan, Blue);
            for (int i = 0; i < Rows.Count; i++)
            {
                GameRow r = Rows[i];
                int y = RowTop + i * RowStep;
                bool on = i == Row;
                Color back = on ? Grey : Blue;
                if (on) Fill(g, back, 14, y - 2, W - 28, RowStep);
                Print(g, r.Game.Title, 40, y, on ? Night : r.Found ? White : Grey, back);
                if (on) { Fill(g, Night, 22, y + 3, 3, 10); Fill(g, Night, 25, y + 5, 3, 6); Fill(g, Night, 28, y + 7, 3, 2); }
                Color c = !r.Found ? Grey : !r.Ready || r.Note != null ? Red : r.State == InstallState.Installed ? Green : Yellow;
                string s = r.Note != null ? "没有装上" : r.Status;
                Print(g, s, W - 40 - Wide(s), y, on ? Night : c, back);
            }
            Frame(g, new Rectangle(8, 236, W - 16, 96));
            GameRow now = Rows[Row];
            string text = Notice ?? (now.Note != null ? now.Folder + "\n" + now.Note : now.Detail);
            AccessibleName = now.Game.Title + "，" + now.Status + "。" + text;
            int line = 244;
            foreach (string s in Wrap(text, W - 48))
            {
                if (line > 316) break;
                Print(g, s, 24, line, White, Blue);
                line += 17;
            }
            for (int i = 0; i < Link; i++)
            {
                Rectangle b = ButtonAt(i);
                bool can = Enabled_(i), on = can && i == Button;
                string s = i == 1 ? now.Verb : labels[i];
                Fill(g, Night, b.X + 4, b.Y + 4, b.Width, b.Height);
                Fill(g, on ? Yellow : can ? Grey : Dark, b.X, b.Y, b.Width, b.Height);
                Print(g, s, b.X + (b.Width - Wide(s)) / 2, b.Y + 4, can ? Night : Grey, on ? Yellow : can ? Grey : Dark);
                if (on) { Fill(g, Night, b.X + 8, b.Y + 11, 8, 2); Fill(g, Night, b.Right - 16, b.Y + 11, 8, 2); }
            }
            Fill(g, Grey, 0, H - 20, W, 20);
            Print(g, "↑↓ 选择游戏   ←→ 选择按钮   Enter 确定   Esc 退出", 12, H - 18, Night, Grey);
            Rectangle k = ButtonAt(Link);
            Color ink = Button == Link ? Yellow : Blue, under = Button == Link ? Blue : Grey;
            Fill(g, under, k.X, k.Y, k.Width, k.Height);
            Print(g, labels[Link], k.X + 4, H - 19, ink, under);
            Fill(g, ink, k.X + 4, H - 3, 64, 1);
        }

        /// <summary>白房子、邮箱和夜空。</summary>
        void Scene(Graphics g)
        {
            Fill(g, Night, 0, 0, W, 86);
            for (int i = 0; i < 46; i++) if ((i * 137 + 31) % W < 250 || (i * 137 + 31) % W > 490) Fill(g, i % 4 == 0 ? White : Dark, (i * 137 + 31) % W, (i * 53 + 7) % 60, i % 9 == 0 ? 2 : 1, i % 9 == 0 ? 2 : 1);
            g.FillEllipse(Brushes.Khaki, 24, 6, 22, 22); g.FillEllipse(Brushes.Black, 32, 3, 20, 20);               // 月亮
            Fill(g, Forest, 0, 74, W, 12);
            foreach (int x in new[] { 6, 34, 198, 222, 590, 616 })
                for (int k = 0; k < 4; k++) Fill(g, k % 2 == 0 ? Forest : Color.FromArgb(0, 120, 0), x - k * 4 + 8, 36 + k * 9, k * 8 + 6, 9);
            foreach (int x in new[] { 6, 34, 198, 222, 590, 616 }) Fill(g, Brown, x + 9, 72, 4, 6);
            for (int k = 0; k < 9; k++) Fill(g, Grey, 82 - k * 2 + 10, 22 + k * 2, 68 + k * 4 - 10, 2);            // 屋顶
            Fill(g, Grey, 148, 14, 8, 12);                                                                         // 烟囱
            Fill(g, White, 80, 40, 84, 38);
            for (int y = 45; y < 78; y += 6) Fill(g, Grey, 80, y, 84, 1);
            foreach (int x in new[] { 88, 140 }) { Fill(g, Night, x, 50, 16, 14); Fill(g, Yellow, x + 1, 51, 14, 12); Fill(g, Night, x + 7, 50, 2, 14); Fill(g, Night, x, 56, 16, 2); }
            Fill(g, Brown, 113, 52, 18, 26); Fill(g, Yellow, 110, 56, 24, 3); Fill(g, Yellow, 110, 66, 24, 3);      // 钉了木板的前门
            Fill(g, Brown, 183, 66, 3, 14); Fill(g, Grey, 176, 60, 16, 8); Fill(g, Red, 190, 56, 2, 6);             // 邮箱
            Print(g, "《佐克选集》", 246, 14, White, Night, big);
            Print(g, "简体中文汉化补丁  " + ProductVersion.Substring(0, ProductVersion.LastIndexOf('.')), 264, 54, Cyan, Night);
        }

        static void Fill(Graphics g, Color c, int x, int y, int w, int h)
        {
            using (var b = new SolidBrush(c)) g.FillRectangle(b, x, y, w, h);
        }

        static void Frame(Graphics g, Rectangle r)
        {
            using (var p = new Pen(White))
            {
                g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
                g.DrawRectangle(p, r.X + 3, r.Y + 3, r.Width - 7, r.Height - 7);
            }
        }

        const TextFormatFlags Plain = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        void Print(Graphics g, string s, int x, int y, Color c, Color back, Font f = null)
        {
            TextRenderer.DrawText(g, s, f ?? font, new Point(x, y), c, back, Plain);
        }

        int Wide(string s) { return TextRenderer.MeasureText(s, font, new Size(9999, 99), Plain).Width; }

        IEnumerable<string> Wrap(string text, int width)
        {
            const string NoStart = "，。、；：？！”》）…";
            foreach (string p in text.Split('\n'))
            {
                string s = p;
                while (Wide(s) > width)
                {
                    int n = s.Length;
                    while (n > 1 && Wide(s.Substring(0, n)) > width) n--;
                    if (n > 1 && NoStart.IndexOf(s[n]) >= 0) n--;
                    yield return s.Substring(0, n);
                    s = s.Substring(n);
                }
                yield return s;
            }
        }

        internal static bool Expected(Exception e)
        {
            return e is SetupException || e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException;
        }
    }

    static class Program
    {
        /// <summary>不带参数时显示窗口。--install 目录、--uninstall 目录、--state 目录：不显示窗口，用退出代码表示结果。</summary>
        [STAThread]
        static int Main(string[] a)
        {
            if (a.Length == 2)
                try
                {
                    Installer i = Installer.Open(a[1]);
                    if (a[0] == "--install") return i.Install() ? 0 : 10;
                    if (a[0] == "--uninstall") { i.Uninstall(); return 0; }
                    if (a[0] == "--state") return 20 + (int)i.State();
                    return 2;
                }
                catch (Exception e)
                {
                    if (!SetupForm.Expected(e)) throw;
                    Console.Error.WriteLine(e.Message);
                    return 1;
                }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
            return 0;
        }
    }
}
