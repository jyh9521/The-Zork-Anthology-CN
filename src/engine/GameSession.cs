using System;
using System.Collections.Generic;
using System.Text;

namespace ZorkCN
{
    /// <summary>一局游戏：解释器、译文和指令转换。界面和自动测试都通过它运行游戏。</summary>
    public sealed class GameSession : IZHost
    {
        public readonly LocaleData Data;
        public readonly Localizer Text;
        readonly ZMachine machine;
        readonly ChineseCommand chinese;
        readonly StringBuilder output = new StringBuilder();
        readonly List<object> undo = new List<object>();

        public Func<byte[], bool> SaveRequested = delegate { return false; };
        public Func<byte[]> RestoreRequested = delegate { return null; };
        public Action<bool> TranscriptChanged = delegate { };

        public GameSession(byte[] story, LocaleData data, int seed)
        {
            Data = data;
            Text = new Localizer(data);
            chinese = new ChineseCommand(data);
            machine = new ZMachine(story, this, seed);
            string wp;
            if (data.Info.TryGetValue("word_print", out wp)) machine.WordPrintRoutine = Convert.ToInt32(wp, 16);
        }

        public ZState State { get { return machine.State; } }
        public ZMachine Machine { get { return machine; } }

        /// <summary>运行到下一次等待输入或结束，返回期间产生的文本。</summary>
        public string Run()
        {
            machine.Run();
            output.Append(Text.Flush());
            string r = output.ToString();
            output.Length = 0;
            return r;
        }

        /// <summary>提交玩家输入。返回非空时是解释器自己的答复，游戏没有前进。</summary>
        public string Submit(string line)
        {
            string s = line.Trim();
            string low = s.ToLowerInvariant();
            if (low == "undo" || s == "撤销" || s == "悔步" || s == "后退一步")
            {
                if (undo.Count == 0) return "没有可以撤销的步骤。";
                machine.Rollback(undo[undo.Count - 1]);
                undo.RemoveAt(undo.Count - 1);
                return "已撤销上一步。";
            }
            Text.Typed.Clear();
            if (ChineseCommand.IsChinese(s))
            {
                ChineseCommand.Result r = chinese.Translate(s);
                if (r.Error != null) return r.Error;
                if (r.English.Length > machine.MaxInput) return "这句话太长了，请分成几句说。";
                Text.Typed = r.Origin;
                s = r.English;
            }
            undo.Add(machine.Checkpoint());
            if (undo.Count > 50) undo.RemoveAt(0);
            LastEnglish = s;
            machine.Input(s);
            return null;
        }
        public string LastEnglish { get; private set; }

        public string Location
        {
            get
            {
                int room = machine.Global(0);
                string[] o;
                return !Text.English && Data.Objects.TryGetValue(room, out o) ? o[0] : room == 0 ? "" : machine.ObjectName(room);
            }
        }
        public int Score { get { return (short)machine.Global(1); } }
        public int Moves { get { return machine.Global(2); } }

        void IZHost.Print(TextKind kind, int site, int id, string text) { output.Append(Text.Add(kind, site, id, text)); }
        bool IZHost.Save(byte[] q) { return SaveRequested(q); }
        byte[] IZHost.Restore() { return RestoreRequested(); }
        void IZHost.Transcript(bool on) { TranscriptChanged(on); }
    }
}
