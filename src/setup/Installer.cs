using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace ZorkCN.Setup
{
    public sealed class SetupException : Exception { public SetupException(string m) : base(m) { } }

    public enum InstallState { Original, Installed, OtherVersion, Interrupted }

    /// <summary>安装包支持的一部游戏。</summary>
    public sealed class SupportedGame
    {
        public string Id, Title, GogId, Story, StoryHash, Launcher, LauncherHash;

        public static List<SupportedGame> All()
        {
            var r = new List<SupportedGame>();
            using (var s = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("games.txt"), Encoding.UTF8))
                for (string line; (line = s.ReadLine()) != null; )
                {
                    string[] f = line.Split('\t');
                    if (f.Length == 7) r.Add(new SupportedGame { Id = f[0], Title = f[1], GogId = f[2], Story = f[3], StoryHash = f[4], Launcher = f[5], LauncherHash = f[6] });
                }
            return r;
        }
    }

    /// <summary>
    /// 安装：备份原版 DOSBox.exe，换成中文版程序，并在游戏目录放一份 ZorkCN.exe。
    /// 卸载：还原备份并删除自己放进去的文件。story 文件从不修改。
    /// </summary>
    public sealed class Installer
    {
        public const string BackupFolder = "zh-CN-backup", AppName = "ZorkCN.exe", ManifestName = "install.txt";
        public readonly string Root;
        public readonly SupportedGame Game;
        readonly byte[] payload;
        readonly string payloadHash, version, launcher, app, backupDir, backup, manifest;

        Installer(string root, SupportedGame game)
        {
            Root = root;
            Game = game;
            launcher = Path.Combine(root, game.Launcher.Replace('/', '\\'));
            app = Path.Combine(root, AppName);
            backupDir = Path.Combine(root, BackupFolder);
            backup = Path.Combine(backupDir, Path.GetFileName(launcher));
            manifest = Path.Combine(backupDir, ManifestName);
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(AppName))
            using (var m = new MemoryStream()) { s.CopyTo(m); payload = m.ToArray(); }
            payloadHash = Hash(payload);
            version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        }

        /// <summary>按 story 文件识别目录里的游戏。</summary>
        public static Installer Open(string root)
        {
            root = Path.GetFullPath(root).TrimEnd('\\');
            string found = null;
            foreach (SupportedGame g in SupportedGame.All())
            {
                string p = Path.Combine(root, g.Story.Replace('/', '\\'));
                if (!File.Exists(p)) continue;
                found = p;
                if (Hash(File.ReadAllBytes(p)) == g.StoryHash) return new Installer(root, g);
            }
            throw new SetupException(found == null ? "这个文件夹里没有支持的游戏。" : "游戏文件与支持的 GOG 版本不一致：\n" + found + "\n请在 GOG GALAXY 中验证并修复游戏，然后重试。");
        }

        public InstallState State()
        {
            foreach (string p in new[] { Path.GetDirectoryName(launcher), backupDir })
                if (Directory.Exists(p) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new SetupException("文件夹是链接，无法安全安装：\n" + p);
            if (!File.Exists(launcher)) throw new SetupException("找不到文件：\n" + launcher + "\n请在 GOG GALAXY 中验证并修复游戏，然后重试。");
            Dictionary<string, string> m = ReadManifest();
            string now = Hash(File.ReadAllBytes(launcher));
            bool backupGood = File.Exists(backup) && Hash(File.ReadAllBytes(backup)) == Game.LauncherHash;
            if (File.Exists(app) && !Ours(m, Hash(File.ReadAllBytes(app))))
                throw new SetupException("游戏文件夹里已有一个来源不明的 " + AppName + "，没有做任何改动。\n请先移走它，然后重试。");
            if (now != Game.LauncherHash && !Ours(m, now))
                throw new SetupException("启动程序已被其他补丁修改，没有做任何改动：\n" + launcher);
            if (now != Game.LauncherHash && !backupGood)
                throw new SetupException("原版启动程序的备份丢失或损坏，没有做任何改动。\n请在 GOG GALAXY 中验证并修复游戏，然后重试。");
            if (m == null) return now == Game.LauncherHash ? InstallState.Original : InstallState.Interrupted;
            if (m["state"] != "installed") return InstallState.Interrupted;
            if (now == Game.LauncherHash) return InstallState.Interrupted;   // GOG GALAXY 修复过游戏
            return now == payloadHash && File.Exists(app) && Hash(File.ReadAllBytes(app)) == payloadHash ? InstallState.Installed : InstallState.OtherVersion;
        }

        bool Ours(Dictionary<string, string> m, string hash)
        {
            return hash == payloadHash || m != null && (hash == m["payload"] || hash == m["previous"]);
        }

        public string InstalledVersion { get { var m = ReadManifest(); return m == null ? null : m["version"]; } }

        /// <summary>返回 false 表示已经是这个版本，不需要改动。</summary>
        public bool Install()
        {
            if (State() == InstallState.Installed) return false;
            Unlocked();
            Directory.CreateDirectory(backupDir);
            Dictionary<string, string> old = ReadManifest();
            if (Hash(File.ReadAllBytes(launcher)) == Game.LauncherHash) Put(backup, File.ReadAllBytes(launcher), Game.LauncherHash);
            WriteManifest("installing", old == null ? "" : old["payload"]);
            Put(app, payload, payloadHash);
            Put(launcher, payload, payloadHash);
            WriteManifest("installed", "");
            return true;
        }

        public void Uninstall()
        {
            if (State() == InstallState.Original) throw new SetupException("还没有安装中文版。");
            Unlocked();
            Dictionary<string, string> m = ReadManifest();
            if (m != null && m["state"] == "installed") WriteManifest("removing", m["payload"]);
            if (Hash(File.ReadAllBytes(launcher)) != Game.LauncherHash) Put(launcher, File.ReadAllBytes(backup), Game.LauncherHash);
            if (File.Exists(app)) File.Delete(app);
            if (File.Exists(backup)) File.Delete(backup);
            if (File.Exists(manifest)) File.Delete(manifest);
            if (Directory.GetFileSystemEntries(backupDir).Length == 0) Directory.Delete(backupDir);
        }

        void Unlocked()
        {
            foreach (string p in new[] { launcher, app })
                if (File.Exists(p))
                    try { using (new FileStream(p, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
                    catch (IOException) { throw new SetupException("游戏正在运行，请先关闭游戏，然后重试。"); }
        }

        /// <summary>先写临时文件并校验，再替换目标。</summary>
        static void Put(string path, byte[] data, string hash)
        {
            string temp = path + ".zh-CN.tmp";
            File.WriteAllBytes(temp, data);
            if (Hash(File.ReadAllBytes(temp)) != hash) { File.Delete(temp); throw new SetupException("写入的文件校验失败：\n" + path); }
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
            if (Hash(File.ReadAllBytes(path)) != hash) throw new SetupException("安装后的文件校验失败：\n" + path);
        }

        void WriteManifest(string state, string previous)
        {
            string body = "game=" + Game.Id + "\nversion=" + version + "\nlocale=zh-CN\nstate=" + state + "\npayload=" + payloadHash + "\nprevious=" + previous +
                "\nadd=" + AppName + "\nreplace=" + Game.Launcher + "\noriginal=" + Game.LauncherHash + "\nbackup=" + BackupFolder + "/" + Path.GetFileName(launcher) + "\n";
            byte[] b = new UTF8Encoding(false).GetBytes(body);
            Put(manifest, b, Hash(b));
        }

        Dictionary<string, string> ReadManifest()
        {
            if (!File.Exists(manifest)) return null;
            var r = new Dictionary<string, string>();
            foreach (string line in File.ReadAllLines(manifest, Encoding.UTF8))
            {
                int i = line.IndexOf('=');
                if (i > 0) r[line.Substring(0, i)] = line.Substring(i + 1);
            }
            foreach (string k in new[] { "state", "payload", "previous", "version" })
                if (!r.ContainsKey(k)) throw new SetupException("安装记录已损坏，没有做任何改动：\n" + manifest);
            return r;
        }

        static string Hash(byte[] d)
        {
            using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(d)).Replace("-", "").ToLowerInvariant();
        }
    }
}
