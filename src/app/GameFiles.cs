using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace ZorkCN
{
    /// <summary>找到的一部游戏：语言数据和经过校验的原版 story 文件。</summary>
    public sealed class InstalledGame
    {
        public LocaleData Data;
        public string Root;
        public byte[] Story;
        public string Id { get { return Data.Info["id"]; } }
        public string Title { get { return Data.Info["title"]; } }
    }

    public static class GameFiles
    {
        /// <summary>先看程序所在目录，再看上一级（程序位于 DOSBOX 目录时），最后查 GOG 安装记录。</summary>
        public static InstalledGame Find(string explicitRoot, out string problem)
        {
            problem = null;
            var all = Packs();
            string exe = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            var roots = new List<string>();
            if (explicitRoot != null) roots.Add(explicitRoot);
            else
            {
                roots.Add(exe);
                if (Path.GetDirectoryName(exe) != null) roots.Add(Path.GetDirectoryName(exe));
            }
            foreach (string r in roots)
                foreach (LocaleData d in all)
                {
                    InstalledGame g = Open(d, r, ref problem);
                    if (g != null) return g;
                }
            if (explicitRoot == null)
                foreach (LocaleData d in all)
                {
                    string r = GogPath(d.Info["gog_id"]);
                    InstalledGame g = r == null ? null : Open(d, r, ref problem);
                    if (g != null) return g;
                }
            return null;
        }

        static List<LocaleData> Packs()
        {
            var r = new List<LocaleData>();
            Assembly a = Assembly.GetExecutingAssembly();
            string[] names = a.GetManifestResourceNames();
            Array.Sort(names, StringComparer.Ordinal);
            foreach (string n in names)
                if (n.StartsWith("data.")) r.Add(LocaleData.Parse(ReadResource(n)));
            return r;
        }

        public static string ReadResource(string name)
        {
            using (var s = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name), Encoding.UTF8))
                return s.ReadToEnd();
        }

        /// <summary>有自己的玩法说明时用自己的，否则用共用的。</summary>
        public static string Help(string id)
        {
            return ReadResource(Array.IndexOf(Assembly.GetExecutingAssembly().GetManifestResourceNames(), "help." + id) >= 0 ? "help." + id : "help.txt");
        }

        static InstalledGame Open(LocaleData d, string root, ref string problem)
        {
            string p = Path.Combine(root, d.Info["story"].Replace('/', '\\'));
            if (!File.Exists(p)) return null;
            byte[] story;
            try { story = File.ReadAllBytes(p); }
            catch (Exception e)
            {
                if (!(e is IOException) && !(e is UnauthorizedAccessException)) throw;
                problem = "无法读取 " + p + "\n" + e.Message;
                return null;
            }
            using (var h = SHA256.Create())
                if (BitConverter.ToString(h.ComputeHash(story)).Replace("-", "").ToLowerInvariant() != d.Info["story_sha256"])
                {
                    problem = p + "\n与支持的版本不一致，请在 GOG GALAXY 中验证并修复游戏。";
                    return null;
                }
            return new InstalledGame { Data = d, Root = root, Story = story };
        }

        static string GogPath(string id)
        {
            using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
            using (RegistryKey k = b.OpenSubKey(@"SOFTWARE\GOG.com\Games\" + id))
                return k == null ? null : k.GetValue("path") as string;
        }

        /// <summary>“保存的游戏\Zork CN\游戏编号”。</summary>
        public static string SaveFolder(string id)
        {
            IntPtr p;
            string b;
            var saved = new Guid("4C5C32FF-BB9D-43b0-B5B4-2D72E54EAAA4");
            if (SHGetKnownFolderPath(ref saved, 0, IntPtr.Zero, out p) == 0)
            {
                b = Marshal.PtrToStringUni(p);
                Marshal.FreeCoTaskMem(p);
            }
            else b = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return Path.Combine(b, "Zork CN", id);
        }

        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    }
}
