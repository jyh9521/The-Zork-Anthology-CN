using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ZorkCN
{
    public sealed class MainForm : Form
    {
        readonly InstalledGame game;
        readonly string folder;
        readonly RichTextBox page = new RichTextBox();
        readonly TextBox input = new TextBox();
        readonly Label place = new Label(), score = new Label(), prompt = new Label();
        readonly Panel inputRow = new Panel(), pageFrame = new Panel();
        readonly List<string> history = new List<string>();
        ToolStripMenuItem english, transcriptItem;
        int historyAt;
        float size = 13;
        GameSession session;
        StreamWriter transcript;
        bool dirty, over;

        public MainForm(InstalledGame game)
        {
            this.game = game;
            try { SetPreferredAppMode(2); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            folder = GameFiles.SaveFolder(game.Id);
            Text = game.Title;
            BackColor = Theme.Page;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Dpi(940), Dpi(680));
            MinimumSize = new Size(Dpi(520), Dpi(380));
            KeyPreview = true;
            foreach (string f in Directory.GetFiles(game.Root, "goggame-*.ico"))
                try { Icon = new Icon(f); break; } catch (ArgumentException) { }

            page.HandleCreated += delegate { Darken(page); };
            page.Dock = DockStyle.Fill;
            page.ReadOnly = true;
            page.BorderStyle = BorderStyle.None;
            page.BackColor = Theme.Page;
            page.ForeColor = Theme.Text;
            page.ScrollBars = RichTextBoxScrollBars.Vertical;
            page.DetectUrls = false;
            page.LanguageOption = 0;    // 不让控件自行替换中文字体
            page.HideSelection = true;
            page.TabStop = false;
            page.ImeMode = ImeMode.Disable;
            page.KeyPress += delegate(object o, KeyPressEventArgs e) { input.Focus(); if (e.KeyChar >= ' ') { input.AppendText(e.KeyChar.ToString()); e.Handled = true; } };
            pageFrame.Dock = DockStyle.Fill;
            pageFrame.Padding = new Padding(Dpi(28), Dpi(14), Dpi(6), Dpi(8));
            pageFrame.Controls.Add(page);

            prompt.Text = "＞";
            prompt.Dock = DockStyle.Left;
            prompt.ForeColor = Theme.Brass;
            prompt.TextAlign = ContentAlignment.MiddleCenter;
            input.BorderStyle = BorderStyle.None;
            input.BackColor = Theme.Bar;
            input.ForeColor = Theme.Text;
            input.ImeMode = ImeMode.On;
            input.MaxLength = 200;
            input.AccessibleName = "输入指令";
            input.KeyDown += InputKeyDown;
            inputRow.Dock = DockStyle.Bottom;
            inputRow.BackColor = Theme.Bar;
            inputRow.Controls.Add(input);
            inputRow.Controls.Add(prompt);
            inputRow.Resize += delegate { PlaceInput(); };
            inputRow.Click += delegate { input.Focus(); };

            var status = new Panel { Dock = DockStyle.Top, Height = Dpi(42), BackColor = Theme.Page, Padding = new Padding(Dpi(25), 0, Dpi(25), 0) };
            place.Dock = DockStyle.Fill;
            place.ForeColor = Theme.Brass;
            place.TextAlign = ContentAlignment.MiddleLeft;
            place.Font = new Font(Theme.Face, 11, FontStyle.Bold);
            place.AutoEllipsis = true;
            score.Dock = DockStyle.Right;
            score.Width = Dpi(260);
            score.ForeColor = Theme.Dim;
            score.TextAlign = ContentAlignment.MiddleRight;
            score.Font = new Font(Theme.Face, 10);
            status.Controls.Add(place);
            status.Controls.Add(score);
            var line = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Line };

            MenuStrip menu = BuildMenu();
            Controls.Add(pageFrame);
            Controls.Add(inputRow);
            Controls.Add(line);
            Controls.Add(status);
            Controls.Add(menu);
            MainMenuStrip = menu;
            LoadSettings();
            ApplyFont();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTitle(this);
        }

        /// <summary>标题栏用深色。旧版 Windows 不支持时保持默认外观。</summary>
        static void DarkTitle(Form f)
        {
            int on = 1;
            try { DwmSetWindowAttribute(f.Handle, 20, ref on, 4); }
            catch (DllNotFoundException) { }
        }

        static void Darken(Control c)
        {
            try
            {
                AllowDarkModeForWindow(c.Handle, true);
                SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        /// <summary>--play 用：除了普通指令，还支持 !F1、!F2 和 !+。</summary>
        public void Play(string line)
        {
            if (line == "!F1") ShowHelp();
            else if (line == "!F2") ToggleEnglish();
            else if (line == "!+") Zoom(1);
            else Command(line);
        }

        MenuStrip BuildMenu()
        {
            var m = new MenuStrip { Renderer = new ToolStripProfessionalRenderer(new Theme.MenuColors()) { RoundedEdges = false }, BackColor = Theme.Bar, ForeColor = Theme.Text, Font = new Font(Theme.Face, 9) };
            ToolStripMenuItem g = TopMenu(m, "游戏(&G)"), v = TopMenu(m, "显示(&V)"), h = TopMenu(m, "帮助(&H)");
            Item(g, "保存(&S)…", Keys.F5, "F5", delegate { Command("保存"); });
            Item(g, "读取(&L)…", Keys.F9, "F9", delegate { Command("读取"); });
            Item(g, "撤销一步(&U)", Keys.Control | Keys.Z, "Ctrl+Z", delegate { Command("撤销"); });
            g.DropDownItems.Add(new ToolStripSeparator());
            transcriptItem = Item(g, "记录抄本(&T)", Keys.None, null, delegate { Transcript(transcript == null); });
            Item(g, "打开存档文件夹(&F)", Keys.None, null, delegate { Directory.CreateDirectory(folder); System.Diagnostics.Process.Start("explorer.exe", "\"" + folder + "\""); });
            g.DropDownItems.Add(new ToolStripSeparator());
            Item(g, "新游戏(&N)", Keys.None, null, delegate { if (Discard("开始新游戏")) NewGame(); });
            Item(g, "退出(&X)", Keys.None, null, delegate { Close(); });
            Item(v, "放大文字(&I)", Keys.Control | Keys.Oemplus, "Ctrl+加号", delegate { Zoom(1); });
            Item(v, "缩小文字(&O)", Keys.Control | Keys.OemMinus, "Ctrl+减号", delegate { Zoom(-1); });
            v.DropDownItems.Add(new ToolStripSeparator());
            english = Item(v, "显示英文原文(&E)", Keys.F2, "F2", delegate { ToggleEnglish(); });
            Item(h, "玩法说明(&H)", Keys.F1, "F1", delegate { ShowHelp(); });
            string manual = game == null ? null : Path.Combine(game.Root, "manual-zh-CN.pdf");
            if (File.Exists(manual)) Item(h, "说明书(&M)", Keys.None, null, delegate { OpenManual(manual); });
            Item(h, "关于(&A)", Keys.None, null, delegate { About(); });
            return m;
        }

        static ToolStripMenuItem TopMenu(MenuStrip m, string text)
        {
            var i = new ToolStripMenuItem(text) { ForeColor = Theme.Text };
            m.Items.Add(i);
            return i;
        }

        static ToolStripMenuItem Item(ToolStripMenuItem parent, string text, Keys key, string keyText, EventHandler run)
        {
            var i = new ToolStripMenuItem(text, null, run) { ForeColor = Theme.Text };
            if (key != Keys.None) { i.ShortcutKeys = key; i.ShortcutKeyDisplayString = keyText; }
            parent.DropDownItems.Add(i);
            return i;
        }

        protected override void OnShown(EventArgs e)
        {
            NewGame();
            input.Focus();
            base.OnShown(e);
        }

        void NewGame()
        {
            session = new GameSession(game.Story, game.Data, Environment.TickCount);
            session.Text.English = english.Checked;
            session.SaveRequested = Save;
            session.RestoreRequested = Restore;
            session.TranscriptChanged = Transcript;
            page.Clear();
            over = false;
            dirty = false;
            Step(null);
            if (!english.Checked) Write("输入中文指令，例如“打开邮箱”“往北走”。按 F1 查看玩法说明\n\n", Theme.Dim, FontStyle.Regular);
        }

        /// <summary>执行一条指令，界面按钮和输入框共用。</summary>
        public void Command(string text)
        {
            if (over) { if (text.Length == 0) NewGame(); return; }
            if (text.Length > 0) Write("＞" + text + "\n", Theme.Typed, FontStyle.Regular);
            Step(text);
        }

        void Step(string text)
        {
            int start = page.TextLength;
            string reply = null;
            if (text != null)
            {
                reply = session.Submit(text);
                if (reply != null) Write(reply + "\n\n", Theme.Dim, FontStyle.Regular);
                else dirty = true;
            }
            if (reply == null) Show(session.Run());
            place.Text = session.Location;
            score.Text = session.Text.English ? "Score " + session.Score + "    Moves " + session.Moves : "得分 " + session.Score + "    步数 " + session.Moves;
            if (session.State == ZState.Finished)
            {
                over = true;
                dirty = false;
                Write("\n游戏结束。按 Enter 开始新游戏\n", Theme.Dim, FontStyle.Regular);
            }
            ScrollFrom(start);
        }

        /// <summary>输出游戏文本：房间名用强调色，去掉末尾的提示符。</summary>
        void Show(string text)
        {
            text = text.TrimEnd();
            if (text.EndsWith(">")) text = text.Substring(0, text.Length - 1).TrimEnd();
            string room = session.Location;
            bool first = true;
            foreach (string line in text.TrimStart('\n').Split('\n'))
            {
                bool title = room.Length > 0 && (line == room || line.StartsWith(room + "，在") || line.StartsWith(room + ", in"));
                Write((first ? "" : "\n") + line, title ? Theme.Brass : Theme.Text, title ? FontStyle.Bold : FontStyle.Regular);
                first = false;
            }
            Write("\n\n", Theme.Text, FontStyle.Regular);
        }

        void Write(string s, Color color, FontStyle style)
        {
            page.SelectionStart = page.TextLength;
            page.SelectionLength = 0;
            page.SelectionColor = color;
            page.SelectionFont = new Font(Theme.Face, size, style);
            var f = new ParaFormat { Size = Marshal.SizeOf(typeof(ParaFormat)), Mask = 0x100, LineSpacing = 21, Rule = 5 };
            SendMessage(page.Handle, 0x447, IntPtr.Zero, ref f);
            page.AppendText(s);
            if (transcript != null) transcript.Write(s.Replace("\n", "\r\n"));
        }

        /// <summary>滚到末尾；新内容超过一屏时停在新内容开头，避免漏看。</summary>
        void ScrollFrom(int start)
        {
            page.SelectionStart = page.TextLength;
            page.ScrollToCaret();
            SendMessage(page.Handle, 0x115, (IntPtr)7, IntPtr.Zero);
            int top = page.GetLineFromCharIndex(page.GetCharIndexFromPosition(new Point(2, 2)));
            int want = page.GetLineFromCharIndex(start);
            if (want < top) SendMessage(page.Handle, 0xB6, IntPtr.Zero, (IntPtr)(want - top));
            input.Focus();
        }

        void InputKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                string s = input.Text.Trim();
                input.Clear();
                if (s.Length == 0 && !over) return;
                if (s.Length > 0 && (history.Count == 0 || history[history.Count - 1] != s)) history.Add(s);
                historyAt = history.Count;
                if (s == "帮助" || s == "说明" || s == "玩法" || s.ToLowerInvariant() == "help") ShowHelp();
                else Command(s);
            }
            else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                e.SuppressKeyPress = true;
                historyAt = Math.Max(0, Math.Min(history.Count, historyAt + (e.KeyCode == Keys.Up ? -1 : 1)));
                input.Text = historyAt < history.Count ? history[historyAt] : "";
                input.SelectionStart = input.TextLength;
            }
            else if (e.KeyCode == Keys.PageUp || e.KeyCode == Keys.PageDown)
            {
                e.SuppressKeyPress = true;
                SendMessage(page.Handle, 0x115, (IntPtr)(e.KeyCode == Keys.PageUp ? 2 : 3), IntPtr.Zero);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == (Keys.Control | Keys.Add)) { Zoom(1); return true; }
            if (key == (Keys.Control | Keys.Subtract)) { Zoom(-1); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }

        void Zoom(int d)
        {
            float next = Math.Max(9, Math.Min(26, size + d));
            if (next == size) return;
            size = next;
            ApplyFont();
            // 逐段更新字号，保留颜色和粗细
            page.SuspendLayout();
            for (int i = 0; i < page.TextLength; )
            {
                int end = page.Text.IndexOf('\n', i);
                end = end < 0 ? page.TextLength : end + 1;
                page.Select(i, end - i);
                FontStyle style = page.SelectionFont == null ? FontStyle.Regular : page.SelectionFont.Style;
                page.SelectionFont = new Font(Theme.Face, size, style);
                i = end;
            }
            page.ResumeLayout();
            ScrollFrom(page.TextLength);
        }

        void ApplyFont()
        {
            input.Font = new Font(Theme.Face, size);
            prompt.Font = input.Font;
            page.Font = input.Font;
            inputRow.Height = input.PreferredHeight + Dpi(24);
            prompt.Width = input.PreferredHeight + Dpi(26);
            PlaceInput();
        }

        void PlaceInput()
        {
            input.SetBounds(prompt.Width, (inputRow.Height - input.PreferredHeight) / 2, Math.Max(50, inputRow.Width - prompt.Width - Dpi(20)), input.PreferredHeight);
        }

        void ToggleEnglish()
        {
            english.Checked = !english.Checked;
            session.Text.English = english.Checked;
            Command(english.Checked ? "look" : "看");
        }

        bool Save(byte[] data)
        {
            Directory.CreateDirectory(folder);
            using (var d = new SaveFileDialog { Title = "保存进度", InitialDirectory = folder, Filter = "佐克存档 (*.qzl)|*.qzl", DefaultExt = "qzl", FileName = SafeName(session.Location) + " " + DateTime.Now.ToString("MM-dd HHmm", CultureInfo.InvariantCulture) + ".qzl" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return false;
                try
                {
                    string temp = d.FileName + ".tmp";
                    File.WriteAllBytes(temp, data);
                    if (File.Exists(d.FileName)) File.Delete(d.FileName);
                    File.Move(temp, d.FileName);
                }
                catch (Exception e)
                {
                    if (!(e is IOException) && !(e is UnauthorizedAccessException)) throw;
                    MessageBox.Show(this, "没有保存成功。\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
            }
            BeginInvoke((Action)delegate { dirty = false; });
            return true;
        }

        byte[] Restore()
        {
            Directory.CreateDirectory(folder);
            using (var d = new OpenFileDialog { Title = "读取进度", InitialDirectory = folder, Filter = "佐克存档 (*.qzl)|*.qzl|所有文件|*.*" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return null;
                try { return File.ReadAllBytes(d.FileName); }
                catch (Exception e)
                {
                    if (!(e is IOException) && !(e is UnauthorizedAccessException)) throw;
                    MessageBox.Show(this, "无法读取存档。\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return null;
                }
            }
        }

        static string SafeName(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Length == 0 ? "存档" : s;
        }

        void Transcript(bool on)
        {
            if (on == (transcript != null)) return;
            if (on)
            {
                Directory.CreateDirectory(folder);
                transcript = new StreamWriter(Path.Combine(folder, "抄本 " + DateTime.Now.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture) + ".txt"), true, new UTF8Encoding(true)) { AutoFlush = true };
            }
            else { transcript.Dispose(); transcript = null; }
            transcriptItem.Checked = on;
        }

        void OpenManual(string path)
        {
            try { System.Diagnostics.Process.Start(path); }
            catch (Exception e) { MessageBox.Show(this, "打不开说明书：\n" + path + "\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        void ShowHelp()
        {
            using (var f = new Form { Text = "玩法说明", ClientSize = new Size(Dpi(680), Dpi(640)), StartPosition = FormStartPosition.CenterParent, BackColor = Theme.Page, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, ShowIcon = false, KeyPreview = true })
            {
                var t = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, LanguageOption = 0, BorderStyle = BorderStyle.None, BackColor = Theme.Page, ForeColor = Theme.Text, Font = new Font(Theme.Face, 11), Text = GameFiles.ReadResource("help.txt") };
                t.HandleCreated += delegate { Darken(t); };
                f.HandleCreated += delegate { DarkTitle(f); };
                var p = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Dpi(24), Dpi(18), Dpi(6), Dpi(12)) };
                p.Controls.Add(t);
                f.Controls.Add(p);
                f.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.F1) f.Close(); };
                f.Shown += delegate
                {
                    t.LanguageOption = 0;
                    t.SelectAll();
                    t.SelectionFont = new Font(Theme.Face, 11);
                    int at = 0;
                    foreach (string line in t.Text.Split('\n'))
                    {
                        if (line.Length > 0 && line.Length < 8 && line[0] != ' ')
                        {
                            t.Select(at, line.Length);
                            t.SelectionColor = Theme.Brass;
                            t.SelectionFont = new Font(Theme.Face, 11, FontStyle.Bold);
                        }
                        at += line.Length + 1;
                    }
                    t.Select(0, 0);
                };
                f.ShowDialog(this);
            }
            input.Focus();
        }

        int Dpi(int n) { using (Graphics g = CreateGraphics()) return (int)(n * g.DpiX / 96); }

        void About()
        {
            MessageBox.Show(this, game.Title + "\n简体中文版 " + Application.ProductVersion + "\n\n原作 © 1981–1983 Infocom\n本程序读取已安装的 GOG 版游戏文件，不修改它们。\n\nhttps://github.com/jyh9521/The-Zork-Anthology-CN", "关于", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        bool Discard(string what)
        {
            return !dirty || MessageBox.Show(this, "还有没保存的进度，确定要" + what + "吗？", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !Discard("退出")) e.Cancel = true;
            else { SaveSettings(); if (transcript != null) transcript.Dispose(); }
            base.OnFormClosing(e);
        }

        string SettingsPath { get { return Path.Combine(Path.GetDirectoryName(folder), "settings.txt"); } }

        void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return;
                string[] f = File.ReadAllText(SettingsPath).Split(' ');
                float s;
                int w, h;
                if (f.Length < 3 || !float.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out s) || !int.TryParse(f[1], out w) || !int.TryParse(f[2], out h)) return;
                size = Math.Max(9, Math.Min(26, s));
                Rectangle area = Screen.PrimaryScreen.WorkingArea;
                Size = new Size(Math.Min(w, area.Width), Math.Min(h, area.Height));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void SaveSettings()
        {
            if (WindowState != FormWindowState.Normal) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(folder));
                File.WriteAllText(SettingsPath, string.Format(CultureInfo.InvariantCulture, "{0} {1} {2}", size, Width, Height));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct ParaFormat
        {
            public int Size, Mask;
            public short Numbering, Reserved;
            public int StartIndent, RightIndent, Offset;
            public short Alignment, TabCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public int[] Tabs;
            public int SpaceBefore, SpaceAfter, LineSpacing;
            public short Style;
            public byte Rule, OutlineLevel;
            public short ShadingWeight, ShadingStyle, NumberingStart, NumberingStyle, NumberingTab, BorderSpace, BorderWidth, Borders;
        }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);
        [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
        [DllImport("uxtheme.dll", EntryPoint = "#133")] static extern bool AllowDarkModeForWindow(IntPtr h, bool on);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string ids);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, ref ParaFormat f);
    }
}
