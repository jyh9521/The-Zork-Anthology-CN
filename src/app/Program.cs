using System;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ZorkCN
{
    static class Program
    {
        /// <summary>
        /// --game 目录：指定游戏目录。--play 文件：启动后依次输入文件里的指令，用于检查界面。
        /// 其他参数忽略，因为 GOG 的快捷方式会带上 DOSBox 的参数。
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string root = null, play = null, problem;
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "--game") root = args[++i];
                else if (args[i] == "--play") play = args[++i];
            }
            InstalledGame g = GameFiles.Find(root, out problem);
            if (g == null)
            {
                MessageBox.Show(problem ?? "没有找到支持的游戏。\n请先在 GOG GALAXY 中安装 Zork Anthology 里的任意一部作品，再运行本程序。", "《佐克选集》简体中文汉化补丁", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            var f = new MainForm(g);
            if (play != null)
                f.Shown += delegate { foreach (string s in File.ReadAllLines(play, Encoding.UTF8)) if (s.Length > 0 && s[0] != '#') f.Play(s.TrimStart('~')); };
            Application.Run(f);
        }
    }
}
