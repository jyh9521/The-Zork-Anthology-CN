using System;
using System.Collections.Generic;

namespace ZorkCN
{
    /// <summary>第 6 版特有的指令：窗口、图片、用户栈和换行中断。</summary>
    public sealed partial class ZMachine
    {
        /// <summary>第 6 版作品的画面，由 GameSession 提供。</summary>
        public Canvas Canvas;
        int newLineRoutine;                    // 当前指令执行完以后要调用的换行例程
        int timeRoutine, timeTenths;

        void InitHeader6()
        {
            m[1] = 0x2F;                                        // 颜色、图片、粗体、斜体、声音
            SetW(16, W(16) & 1 | 0x08 | 0x10 | 0x20 | 0x40);    // 图片、撤销、鼠标、颜色
            m[0x20] = Canvas.Height / Canvas.CharHeight;
            m[0x21] = Canvas.Width / Canvas.CharWidth;
            SetW(0x22, Canvas.Width);
            SetW(0x24, Canvas.Height);
            m[0x26] = Canvas.CharHeight;
            m[0x27] = Canvas.CharWidth;
            m[0x2C] = 2;
            m[0x2D] = 9;
        }

        /// <summary>用户栈的第一个字是剩余空位数。</summary>
        int PopUser(int stackTable)
        {
            int free = W(stackTable) + 1;
            SetW(stackTable, free);
            return W(stackTable + 2 * free);
        }
        void GetCursor(int table)
        {
            int[] p = Canvas.Cur.P;
            bool flow = Canvas.Flow;       // 正文由界面排版，没有固定的行列
            SetW(table, flow ? 1 : p[4]);
            SetW(table + 2, flow ? 1 : p[5]);
        }

        void PrintedNewLine()
        {
            if (Canvas.Current != 0) return;
            int[] p = Canvas.Windows[0].P;
            if (p[9] > 0 && --p[9] == 0) newLineRoutine = p[8];
        }

        /// <summary>等待单个按键时，游戏要求每隔多少个十分之一秒调用一次例程；0 表示不需要。</summary>
        public int Interval { get { return State == ZState.WaitingKey ? timeTenths : 0; } }
        public void Tick() { if (Interval > 0) RunRoutine(timeRoutine); }
        /// <summary>在等待输入期间运行一个例程，例如闪烁标记或重画屏幕，返回后仍然等待输入。</summary>
        public void RunRoutine(int packed)
        {
            ZState s = State;
            int depth = frames.Count, at = pc;
            State = ZState.Running;
            Call(packed, new List<int> { packed }, -1);
            while (frames.Count > depth && State == ZState.Running) Step();
            State = s;
            pc = at;
        }

        int Arg(int i, int missing) { return a.Count > i ? S(a[i]) : missing; }

        void Ext6(int op)
        {
            switch (op)
            {
                case 5: if (!Muted) host.DrawPicture(a[0], Arg(1, 0), Arg(2, 0)); break;
                case 6:
                    {
                        Pictures.Picture p = a[0] == 0 ? null : Canvas.Pictures.Find(a[0]);
                        if (a[0] == 0) { SetW(a[1], Canvas.Pictures.Count); SetW(a[1] + 2, Canvas.Pictures.Release); }
                        else if (p != null) { SetW(a[1], p.Height); SetW(a[1] + 2, p.Width); }
                        Branch(a[0] == 0 || p != null);
                        break;
                    }
                case 7: break;
                case 8: { int[] p = Canvas.At(Arg(2, -3)).P; p[6] = a[0]; p[7] = a[1]; if (p[5] <= a[0]) p[5] = a[0] + 1; break; }
                case 16: { int[] p = Canvas.At(S(a[0])).P; p[0] = S(a[1]); p[1] = S(a[2]); Canvas.Revision++; break; }
                case 17: { int[] p = Canvas.At(S(a[0])).P; p[2] = S(a[1]); p[3] = S(a[2]); Canvas.Revision++; break; }
                case 18:
                    {
                        int[] p = Canvas.At(S(a[0])).P;
                        int how = Arg(2, 0);
                        p[14] = how == 0 ? a[1] : how == 1 ? p[14] | a[1] : how == 2 ? p[14] & ~a[1] : p[14] ^ a[1];
                        break;
                    }
                case 19:
                    {
                        Canvas.Window w = Canvas.At(S(a[0]));
                        Store(a[1] == 11 ? w.Back << 8 | w.Fore & 255 : a[1] < 16 ? w.P[a[1]] : 0);
                        break;
                    }
                case 20: break;
                case 21:
                    if (a.Count > 1) SetW(a[1], W(a[1]) + a[0]);
                    else for (int i = 0; i < a[0]; i++) Pop();
                    break;
                case 23: break;
                case 24:
                    {
                        int free = W(a[1]);
                        if (free > 0) { SetW(a[1] + 2 * free, a[0]); SetW(a[1], free - 1); }
                        Branch(free > 0);
                        break;
                    }
                case 25: { int[] p = Canvas.At(S(a[0])).P; if (a[1] < 16) p[a[1]] = S(a[2]); break; }
                case 28: break;
                default: throw Bad();
            }
        }
    }
}
