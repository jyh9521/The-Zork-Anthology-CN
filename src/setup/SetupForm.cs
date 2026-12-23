using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ZorkCN.Setup
{
    public sealed class SetupForm : Form
    {
        readonly TextBox path = new TextBox();
        readonly Label status = new Label();
        readonly Button install = new Button(), remove = new Button();

        public SetupForm()
        {
            Text = "佐克选集简体中文版";
            Font = new Font("Microsoft YaHei UI", 10);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            float s;
            using (Graphics g = CreateGraphics()) s = g.DpiX / 96;
            Func<int, int> d = delegate(int n) { return (int)(n * s); };
            ClientSize = new Size(d(620), d(290));

            var title = new Label { Text = "佐克选集简体中文版", Font = new Font(Font.FontFamily, 16, FontStyle.Bold), Bounds = new Rectangle(d(28), d(20), d(560), d(40)) };
            var where = new Label { Text = "游戏文件夹", Bounds = new Rectangle(d(28), d(74), d(560), d(24)) };
            path.SetBounds(d(30), d(100), d(460), d(28));
            path.TextChanged += delegate { Check(); };
            var browse = new Button { Text = "浏览…", Bounds = new Rectangle(d(500), d(98), d(90), d(32)) };
            browse.Click += delegate
            {
                using (var f = new FolderBrowserDialog { Description = "选择 GOG 版游戏的安装文件夹", SelectedPath = path.Text })
                    if (f.ShowDialog(this) == DialogResult.OK) path.Text = f.SelectedPath;
            };
            status.SetBounds(d(28), d(142), d(564), d(80));
            install.SetBounds(d(370), d(236), d(105), d(34));
            remove.SetBounds(d(485), d(236), d(105), d(34));
            remove.Text = "卸载";
            install.Click += delegate { Run(false); };
            remove.Click += delegate { Run(true); };
            Controls.AddRange(new Control[] { title, where, path, browse, status, install, remove });
            AcceptButton = install;
            path.Text = Detect() ?? "";
            Check();
        }

        static string Detect()
        {
            using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
                foreach (SupportedGame g in SupportedGame.All())
                    using (RegistryKey k = b.OpenSubKey(@"SOFTWARE\GOG.com\Games\" + g.GogId))
                    {
                        string p = k == null ? null : k.GetValue("path") as string;
                        if (p != null && Directory.Exists(p)) return p;
                    }
            return null;
        }

        void Check()
        {
            install.Text = "安装";
            install.Enabled = remove.Enabled = false;
            if (path.Text.Trim().Length == 0) { status.Text = "没有找到已安装的游戏，请选择游戏文件夹"; return; }
            try
            {
                Installer i = Installer.Open(path.Text.Trim());
                InstallState s = i.State();
                remove.Enabled = s != InstallState.Original;
                install.Enabled = s != InstallState.Installed;
                if (s == InstallState.OtherVersion) install.Text = "更新";
                if (s == InstallState.Interrupted) install.Text = "修复";
                status.Text = "《" + i.Game.Title + "》\n" + (
                    s == InstallState.Original ? "可以安装。安装后照常从 GOG GALAXY 或桌面快捷方式启动，就会进入中文版。" :
                    s == InstallState.Installed ? "已安装中文版 " + i.InstalledVersion :
                    s == InstallState.OtherVersion ? "已安装另一个版本 " + i.InstalledVersion + "，可以更新或卸载。" :
                    "上次的安装没有完成，或者游戏被修复过。可以修复安装，也可以卸载。");
            }
            catch (Exception e)
            {
                if (!Expected(e)) throw;
                status.Text = e.Message;
            }
        }

        void Run(bool uninstall)
        {
            string done;
            try
            {
                Installer i = Installer.Open(path.Text.Trim());
                if (uninstall)
                {
                    i.Uninstall();
                    done = "已卸载，游戏恢复原样。存档仍保留在“保存的游戏\\Zork CN”文件夹中。";
                }
                else { i.Install(); done = "安装完成。请照常启动《" + i.Game.Title + "》。"; }
            }
            catch (Exception e)
            {
                if (!Expected(e)) throw;
                MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                Check();
                return;
            }
            Check();
            MessageBox.Show(this, done, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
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
