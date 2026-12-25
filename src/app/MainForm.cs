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
        /// <summary>带图形的作品里，小游戏、提示等画面的文字写在这里，不混进正文。</summary>
        readonly RichTextBox scene;
        /// <summary>当前写入的文本框：page 或 scene。</summary>
        RichTextBox target;
        readonly TextBox input = new TextBox();
        readonly Label place = new Label(), score = new Label(), prompt = new Label();
        readonly Panel inputRow = new Panel(), pageFrame = new Panel();
        /// <summary>带上部窗口的作品用它显示地图和菜单，此时不显示普通的状态栏。</summary>
        readonly ScreenView view;
        /// <summary>带图形的作品的画面，正文区域嵌在画面里。</summary>
        readonly CanvasView canvas;
        readonly Timer blink = new Timer();
        readonly Label keyHint = new Label();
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
            if (game.Story[0] == 6)
            {
                canvas = new CanvasView { Dock = DockStyle.Fill, Clicked = CanvasClicked };
                scene = new RichTextBox { Visible = false };
                blink.Tick += delegate { if (session != null && !over) { session.Tick(); canvas.Invalidate(); } };
            }
            if (game.Story[0] == 5) view = new ScreenView { Dock = DockStyle.Top, Height = 0, Clicked = ViewClicked, Scrolled = delegate(int d) { ScrollPanel(d > 0 ? 0x81 : 0x82); } };
            Text = game.Title;
            BackColor = Theme.Page;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = canvas != null ? new Size(Dpi(1000), Dpi(826)) : new Size(Dpi(view == null ? 940 : 1000), Dpi(view == null ? 680 : 760));
            MinimumSize = new Size(Dpi(520), Dpi(380));
            KeyPreview = true;
            foreach (string f in Directory.GetFiles(game.Root, "goggame-*.ico"))
                try { Icon = new Icon(f); break; } catch (ArgumentException) { }

            SetUp(page);
            if (scene != null) SetUp(scene);
            target = page;
            if (canvas == null) pageFrame.Dock = DockStyle.Fill;
            pageFrame.Padding = canvas == null ? new Padding(Dpi(28), Dpi(14), Dpi(6), Dpi(8)) : new Padding(Dpi(10), Dpi(6), Dpi(2), Dpi(2));
            pageFrame.Controls.Add(page);
            if (scene != null) pageFrame.Controls.Add(scene);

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
            keyHint.Text = "按键盘上的键操作";
            keyHint.Dock = DockStyle.Fill;
            keyHint.ForeColor = Theme.Dim;
            keyHint.TextAlign = ContentAlignment.MiddleLeft;
            keyHint.Visible = false;
            inputRow.Controls.Add(keyHint);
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
            if (canvas != null) { canvas.Controls.Add(pageFrame); Controls.Add(canvas); }
            else Controls.Add(pageFrame);
            Controls.Add(inputRow);
            Controls.Add(line);
            if (view != null) Controls.Add(view); else if (canvas == null) Controls.Add(status);
            Controls.Add(menu);
            MainMenuStrip = menu;
            LoadSettings();
            ApplyFont();
        }

        void SetUp(RichTextBox t)
        {
            t.HandleCreated += delegate { Darken(t, canvas != null); };
            t.Dock = DockStyle.Fill;
            t.ReadOnly = true;
            t.BorderStyle = BorderStyle.None;
            t.BackColor = Theme.Page;
            t.ForeColor = Theme.Text;
            t.ScrollBars = RichTextBoxScrollBars.Vertical;
            t.DetectUrls = false;
            t.LanguageOption = 0;    // 不让控件自行替换中文字体
            t.HideSelection = true;
            t.TabStop = false;
            t.ImeMode = ImeMode.Disable;
            t.KeyPress += delegate(object o, KeyPressEventArgs e) { if (KeyMode) return; input.Focus(); if (e.KeyChar >= ' ') { input.AppendText(e.KeyChar.ToString()); e.Handled = true; } };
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

        static void Darken(Control c, bool light)
        {
            try
            {
                AllowDarkModeForWindow(c.Handle, !light);
                SetWindowTheme(c.Handle, light ? "Explorer" : "DarkMode_Explorer", null);
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        /// <summary>--play 用：除了普通指令，还支持 !F1、!F2、!+ 和“@key 编号”。</summary>
        public void Play(string line)
        {
            if (line == "!F1") ShowHelp();
            else if (line == "!F2") ToggleEnglish();
            else if (line == "!+") Zoom(1);
            else if (line.StartsWith("@key ")) foreach (string k in line.Substring(5).Split(' ')) SendKey(int.Parse(k));
            else Command(line);
        }

        MenuStrip BuildMenu()
        {
            var m = new MenuStrip { Renderer = new ToolStripProfessionalRenderer(new Theme.MenuColors()) { RoundedEdges = false }, BackColor = Theme.Bar, ForeColor = Theme.Text, Font = new Font(Theme.Face, 9) };
            ToolStripMenuItem g = TopMenu(m, "游戏(&G)"), v = TopMenu(m, "显示(&V)"), h = TopMenu(m, "帮助(&H)");
            bool keys = game.Story[0] > 3;  // 这些作品自己使用功能键
            Item(g, "保存(&S)…", keys ? Keys.Control | Keys.S : Keys.F5, keys ? "Ctrl+S" : "F5", delegate { Command("保存"); });
            Item(g, "读取(&L)…", keys ? Keys.Control | Keys.L : Keys.F9, keys ? "Ctrl+L" : "F9", delegate { Command("读取"); });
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
            english = Item(v, "显示英文原文(&E)", keys ? Keys.Control | Keys.E : Keys.F2, keys ? "Ctrl+E" : "F2", delegate { ToggleEnglish(); });
            Item(h, "玩法说明(&H)", keys ? Keys.Control | Keys.H : Keys.F1, keys ? "Ctrl+H" : "F1", delegate { ShowHelp(); });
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

        /// <summary>测试用的随机种子，0 表示每局不同。</summary>
        public static int Seed;
        void NewGame()
        {
            session = new GameSession(game.Story, game.Data, Seed == 0 ? Environment.TickCount : Seed, game.Pictures);
            session.Text.English = english.Checked;
            session.SaveRequested = Save;
            session.RestoreRequested = Restore;
            session.TranscriptChanged = Transcript;
            page.Clear();
            target = page;
            if (scene != null) { scene.Clear(); scene.Visible = false; page.Visible = true; canvas.Attach(session); }
            if (view != null) view.Attach(session.Screen);
            over = false;
            dirty = false;
            Step(null);
            if (!english.Checked && canvas == null) Write(game.Story[0] == 3 ? "输入中文指令，例如" + (game.Id == "zork1" ? "“打开邮箱”“往北走”" : "“拿起提灯”“打开提灯”") + "。按 F1 查看玩法说明\n\n" : "输入中文指令。按 Ctrl+H 查看玩法说明\n\n", Theme.Dim, FontStyle.Regular);
        }

        /// <summary>执行一条指令，界面按钮和输入框共用。</summary>
        public void Command(string text)
        {
            if (over) { if (text.Length == 0) NewGame(); return; }
            if (KeyMode) return;
            if (text.Length > 0) Write("＞" + text + "\n", Theme.Typed, FontStyle.Regular);
            Step(text);
        }

        bool KeyMode { get { return session != null && session.State == ZState.WaitingKey; } }

        /// <summary>等待单个按键时直接交给游戏；等待输入指令时，功能键用来结束输入。</summary>
        void SendKey(int zscii)
        {
            if (over || session == null) return;
            int start = target.TextLength;
            if (KeyMode) session.Key(zscii);
            else if (session.State == ZState.WaitingInput) session.Terminate(zscii);
            else return;
            dirty = true;
            Refresh(null, start);
        }

        void ViewClicked(int col, int row, bool twice)
        {
            if (over || session == null) return;
            session.Mouse(col, row);
            SendKey(twice ? 0xfd : 0xfe);
            input.Focus();
        }

        void CanvasClicked(int x, int y, bool twice)
        {
            if (over || session == null) return;
            session.Mouse(x, y);
            SendKey(twice ? 0xfd : 0xfe);
            input.Focus();
        }

        void ScrollPanel(int zscii) { if (view != null && !KeyMode) SendKey(zscii); }

        /// <summary>键盘按键对应的 ZSCII 编号，不处理的返回 0。</summary>
        int GameKey(Keys key)
        {
            if (game.Story[0] < 5 || over) return 0;
            if (key >= Keys.F1 && key <= Keys.F10) return 0x85 + (key - Keys.F1);
            if (key >= Keys.NumPad0 && key <= Keys.NumPad9 && (KeyMode || input.TextLength == 0)) return 0x91 + (key - Keys.NumPad0);
            if (key == (Keys.Control | Keys.Up)) return 0x81;
            if (key == (Keys.Control | Keys.Down)) return 0x82;
            if (session != null && session.EditingMacro && key == Keys.Up) return 0x81;
            if (session != null && session.EditingMacro && key == Keys.Down) return 0x82;
            if (!KeyMode) return 0;
            switch (key)
            {
                case Keys.Up: return 0x81;
                case Keys.Down: return 0x82;
                case Keys.Left: return 0x83;
                case Keys.Right: return 0x84;
                case Keys.Enter: return 13;
                case Keys.Escape: return 27;
                case Keys.Back: case Keys.Delete: return 8;
                case Keys.Space: return 32;
                case Keys.Add: case Keys.Oemplus: case Keys.Shift | Keys.Oemplus: return '+';
                case Keys.Subtract: case Keys.OemMinus: return '-';
            }
            if (key >= Keys.A && key <= Keys.Z) return 'a' + (key - Keys.A);
            if (key >= Keys.D0 && key <= Keys.D9) return '0' + (key - Keys.D0);
            return 0;
        }

        /// <summary>按游戏当前的要求切换输入框和按键提示，并重画上部窗口。</summary>
        void Arrange()
        {
            if (session == null || game.Story[0] < 5) return;
            bool key = KeyMode;
            input.Visible = !key;
            keyHint.Visible = key;
            if (key) ActiveControl = null;
            if (canvas != null)
            {
                if (page.BackColor != canvas.Paper)
                {
                    pageFrame.BackColor = page.BackColor = scene.BackColor = canvas.Paper;
                    page.SelectAll();
                    page.SelectionColor = canvas.TextInk;
                    page.Select(page.TextLength, 0);
                }
                Rectangle r = canvas.TextArea;
                pageFrame.Visible = r.Width > 60 && r.Height > 30;
                if (pageFrame.Visible) pageFrame.Bounds = r;
                blink.Enabled = false;
                if (session.Machine.Interval > 0) { blink.Interval = session.Machine.Interval * 100; blink.Enabled = true; }
                string preset = session.Machine.Preset;
                if (!key && preset.Length > 0 && input.TextLength == 0) { input.Text = preset; input.SelectionStart = preset.Length; }
                canvas.Invalidate();
                return;
            }
            view.Height = view.Fit(view.Width, (ClientSize.Height - inputRow.Height) * 2 / 3);
            view.Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }

        void Step(string text)
        {
            int start = target.TextLength;
            string reply = null;
            if (text != null)
            {
                reply = session.Submit(text);
                if (reply != null) Write(reply + "\n\n", Theme.Dim, FontStyle.Regular);
                else dirty = true;
            }
            Refresh(reply, start);
        }

        void Refresh(string reply, int start)
        {
            string output = reply == null ? session.Run() : null;
            if (canvas != null) Arrange();
            if (output != null) Show(output);
            Arrange();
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
            if (game.Story[0] > 3) { ShowStyled(text); return; }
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

        /// <summary>带样式标记的文本：粗体和反白用强调色加粗，斜体（原版显示为下划线）只换颜色。</summary>
        void ShowStyled(string text)
        {
            int end = text.Length;
            while (end > 0 && (char.IsWhiteSpace(text[end - 1]) || text[end - 1] == '>' || Mark(text[end - 1]))) end--;
            // 末尾的画面切换标记要保留
            string tail = "";
            foreach (char c in text.Substring(end)) if (c >= GameSession.ClearMark && c <= GameSession.StoryMark) tail += c;
            text = text.Substring(0, end) + tail;
            int style = 0, at = 0;
            bool any = false;
            for (int i = 0; i <= text.Length; i++)
            {
                if (i < text.Length && !Mark(text[i])) continue;
                string part = text.Substring(at, i - at);
                if (!any) part = part.TrimStart('\n');
                if (part.Length > 0)
                {
                    any = true;
                    Write(part, (style & 3) != 0 ? Theme.Brass : (style & 4) != 0 ? Theme.Accent : Theme.Text, (style & 3) != 0 ? FontStyle.Bold : FontStyle.Regular);
                }
                if (i < text.Length)
                {
                    char c = text[i];
                    if (c < GameSession.ClearMark) style = c - GameSession.StyleBase;
                    else if (c >= GameSession.PictureBase) { Picture(c - GameSession.PictureBase); any = true; }
                    else
                    {
                        if (c == GameSession.ClearMark) { if (target == scene) scene.Clear(); }
                        else
                        {
                            if (any) Write("\n\n", Theme.Text, FontStyle.Regular);
                            target = c == GameSession.SceneMark ? scene : page;
                            page.Visible = target == page;
                            scene.Visible = target == scene;
                        }
                        any = false;
                    }
                }
                at = i + 1;
            }
            if (any) Write("\n\n", Theme.Text, FontStyle.Regular);
        }

        /// <summary>在正文里插入一张图片。章首的大字和后面的字连在一起，房间图标单独占一行。</summary>
        void Picture(int id)
        {
            float line = new Font(Theme.Face, size).GetHeight(96) * Dpi(100) / 100f;
            bool icon = id >= 205 && id <= 329;
            using (Bitmap b = canvas.Inline(id, Math.Max(1, line * (icon ? 1.5f : 2.2f) / (icon ? 25 : 42))))
            {
                byte[] dib;
                using (var m = new MemoryStream()) { b.Save(m, System.Drawing.Imaging.ImageFormat.Bmp); dib = m.ToArray(); }
                var rtf = new StringBuilder("{\\rtf1{\\pict\\dibitmap0");
                float dpi = Dpi(9600) / 100f;
                rtf.AppendFormat("\\picw{0}\\pich{1}\\picwgoal{2}\\pichgoal{3} ", b.Width, b.Height, (int)(b.Width * 1440 / dpi), (int)(b.Height * 1440 / dpi));
                for (int i = 14; i < dib.Length; i++) rtf.Append(dib[i].ToString("x2"));
                rtf.Append("}}");
                target.Select(target.TextLength, 0);
                target.ReadOnly = false;
                target.SelectedRtf = rtf.ToString();
                target.ReadOnly = true;
            }
            if (icon) Write("\n", Theme.Text, FontStyle.Regular);
            if (transcript != null) transcript.Write(canvas.Letter(id));
        }
        static bool Mark(char c) { return c >= GameSession.StyleBase && c <= GameSession.StoryMark || c >= GameSession.PictureBase && c < GameSession.PictureBase + 512; }

        void Write(string s, Color color, FontStyle style)
        {
            target.SelectionStart = target.TextLength;
            target.SelectionLength = 0;
            target.SelectionColor = canvas == null ? color : color == Theme.Text ? canvas.TextInk : Theme.OnPaper(color, canvas.Paper);
            target.SelectionFont = new Font(Theme.Face, FontSize(target), style);
            var f = new ParaFormat { Size = Marshal.SizeOf(typeof(ParaFormat)), Mask = 0x100, LineSpacing = 21, Rule = 5 };
            SendMessage(target.Handle, 0x447, IntPtr.Zero, ref f);
            target.AppendText(s);
            if (transcript != null) transcript.Write(s.Replace("\n", "\r\n"));
        }

        /// <summary>滚到末尾；新内容超过一屏时停在新内容开头，避免漏看。</summary>
        void ScrollFrom(int start)
        {
            target.SelectionStart = target.TextLength;
            target.ScrollToCaret();
            SendMessage(target.Handle, 0x115, (IntPtr)7, IntPtr.Zero);
            int top = target.GetLineFromCharIndex(target.GetCharIndexFromPosition(new Point(2, 2)));
            int want = target.GetLineFromCharIndex(start);
            if (want < top) SendMessage(target.Handle, 0xB6, IntPtr.Zero, (IntPtr)(want - top));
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
                SendMessage(target.Handle, 0x115, (IntPtr)(e.KeyCode == Keys.PageUp ? 2 : 3), IntPtr.Zero);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            int z = GameKey(key);
            if (z != 0) { SendKey(z); return true; }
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
            foreach (RichTextBox t in scene == null ? new[] { page } : new[] { page, scene }) Restyle(t);
            ScrollFrom(target.TextLength);
        }

        /// <summary>逐段更新字号，保留颜色和粗细。</summary>
        void Restyle(RichTextBox t)
        {
            t.SuspendLayout();
            for (int i = 0; i < t.TextLength; )
            {
                int end = t.Text.IndexOf('\n', i);
                end = end < 0 ? t.TextLength : end + 1;
                t.Select(i, end - i);
                FontStyle style = t.SelectionFont == null ? FontStyle.Regular : t.SelectionFont.Style;
                t.SelectionFont = new Font(Theme.Face, FontSize(t), style);
                i = end;
            }
            t.ResumeLayout();
        }

        /// <summary>小游戏的说明区很矮，字号略小。</summary>
        float FontSize(RichTextBox t) { return t == page ? size : Math.Max(9, size * 0.85f); }

        void ApplyFont()
        {
            input.Font = new Font(Theme.Face, size);
            prompt.Font = input.Font;
            page.Font = input.Font;
            if (scene != null) scene.Font = new Font(Theme.Face, FontSize(scene));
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
            if (canvas != null) { session.Redraw(); canvas.Attach(session); }
            if (!KeyMode) Command(english.Checked ? "look" : "看");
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
                var t = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, LanguageOption = 0, BorderStyle = BorderStyle.None, BackColor = Theme.Page, ForeColor = Theme.Text, Font = new Font(Theme.Face, 11), Text = GameFiles.Help(game.Id) };
                t.HandleCreated += delegate { Darken(t, false); };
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
            MessageBox.Show(this, game.Title + "\n简体中文版 " + Application.ProductVersion + "\n\n原作 © Infocom\n本程序读取已安装的 GOG 版游戏文件，不修改它们。\n\nhttps://github.com/jyh9521/The-Zork-Anthology-CN", "关于", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
                Rectangle area = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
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
