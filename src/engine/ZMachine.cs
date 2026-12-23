using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ZorkCN
{
    /// <summary>可见文本的来源，用来在译文表里定位。</summary>
    public enum TextKind { Inline, Packed, Object, Word, Char, Number, NewLine, TypedWord, Ram }

    /// <summary>第 5、6 版的屏幕指令。</summary>
    public enum ScreenOp { Reset, Window, Split, Erase, EraseLine, Cursor, Style, Font, Colour, Buffer, Stream1, Sound }

    /// <summary>解释器与外界的接口：显示、存读档。</summary>
    public interface IZHost
    {
        /// <param name="site">打印指令自身的地址。</param>
        /// <param name="id">字符串地址、物件编号、词典地址、字符或数值。</param>
        void Print(TextKind kind, int site, int id, string text);
        bool Save(byte[] quetzal);
        byte[] Restore();
        void Transcript(bool on);
        void Screen(ScreenOp op, int a, int b);
        /// <summary>游戏开始或停止把文本写进内存。停止时可以按内存地址记下对应的中文。</summary>
        void StreamOpen(int table);
        /// <summary>返回这段文本显示出来的宽度。</summary>
        int StreamClose(int table);
        void PrintTable(int site, int address, int width, int height, int skip);
        /// <summary>第 6 版作品在当前窗口画一张图片。</summary>
        void DrawPicture(int id, int y, int x);
        /// <summary>Hooks 里的例程即将运行。返回 true 时，它运行期间的输出不显示，但照常写内存。</summary>
        bool Called(int routine, int[] args);
    }

    public enum ZState { Running, WaitingInput, WaitingKey, Finished }

    /// <summary>Z-machine 第 3、5、6 版解释器。Run 运行到需要输入时返回，由 Input 或 Key 继续。</summary>
    public sealed partial class ZMachine
    {
        sealed class Frame
        {
            public int ReturnPc, Store, Args;   // Store = -1 表示丢弃返回值
            public ushort[] Locals;
            public int Base;
        }

        readonly byte[] original;
        byte[] m;
        readonly IZHost host;
        Random random;
        readonly List<ushort> stack = new List<ushort>();
        readonly List<Frame> frames = new List<Frame>();
        int pc, textBuffer, parseBuffer, insAddr;

        public ZState State { get; private set; }
        public int Release { get { return W(2); } }
        /// <summary>打印玩家所输入单词的例程地址，0 表示没有。</summary>
        public int WordPrintRoutine;
        /// <summary>运行前要通知 IZHost.Called 的例程地址。</summary>
        public readonly HashSet<int> Hooks = new HashSet<int>();
        public int Version { get { return ver; } }
        readonly int ver;
        int muteDepth;                                     // 大于 0 时，调用层数不小于它的输出都不显示
        readonly List<int[]> streams = new List<int[]>();  // 输出流 3：{表地址, 已写字数}
        byte[] gameUndo;
        public int WaitSite { get; private set; }

        public ZMachine(byte[] story, IZHost host, int seed)
        {
            if (story.Length < 64 || story[0] != 3 && story[0] != 5 && story[0] != 6) throw new InvalidDataException("只支持第 3、5、6 版 Z-machine 文件");
            ver = story[0];
            original = (byte[])story.Clone();
            this.host = host;
            random = seed == 0 ? new Random() : new Random(seed);
            Reset();
        }

        void Reset()
        {
            m = (byte[])original.Clone();
            stack.Clear();
            frames.Clear();
            frames.Add(new Frame { Locals = new ushort[0], Store = -1 });
            streams.Clear();
            muteDepth = newLineRoutine = timeTenths = 0;
            InitHeader();
            pc = W(6);
            State = ZState.Running;
            if (ver == 6) { pc = 0; Call(W(6), new List<int> { W(6) }, -1); }
            if (ver > 3) host.Screen(ScreenOp.Reset, 0, 0);
        }

        /// <summary>告诉游戏这个解释器有哪些功能。读档后要重新设置。</summary>
        void InitHeader()
        {
            if (ver == 3) { m[1] &= 0x8F; return; }    // 有状态栏，不支持分屏
            m[1] = (byte)(ver == 5 ? 0x1D : 0x3F);     // 颜色、粗体、斜体、等宽
            m[0x1E] = 6; m[0x1F] = (byte)'A';
            m[0x20] = 25; m[0x21] = 80;
            if (ver == 5)
            {
                SetW(0x22, 80); SetW(0x24, 25);
                m[0x26] = 1; m[0x27] = 1;
                m[0x2C] = 2; m[0x2D] = 9;
            }
            else InitHeader6();
            m[0x32] = 1;
        }

        int W(int a) { return m[a] << 8 | m[a + 1]; }
        void SetW(int a, int v) { m[a] = (byte)(v >> 8); m[a + 1] = (byte)v; }
        static int S(int v) { return (short)v; }
        int Packed(int p, bool text) { return ver == 3 ? p * 2 : ver == 5 ? p * 4 : p * 4 + 8 * W(text ? 42 : 40); }
        bool Muted { get { return muteDepth > 0 && frames.Count >= muteDepth; } }
        int StaticBase { get { return W(14); } }

        // ---- 变量 ----
        ushort Pop()
        {
            // 《佐克II》等作品的个别例程会在空栈上取返回值，当年的解释器不检查，这里按 0 处理
            if (stack.Count <= Top.Base) return 0;
            ushort v = stack[stack.Count - 1];
            stack.RemoveAt(stack.Count - 1);
            return v;
        }
        Frame Top { get { return frames[frames.Count - 1]; } }
        int GetVar(int n)
        {
            if (n == 0) return Pop();
            if (n < 16) return Top.Locals[n - 1];
            return W(W(12) + 2 * (n - 16));
        }
        void SetVar(int n, int v)
        {
            if (n == 0) stack.Add((ushort)v);
            else if (n < 16) Top.Locals[n - 1] = (ushort)v;
            else SetW(W(12) + 2 * (n - 16), v);
        }
        // 间接引用栈变量时原地读写，不弹出也不压入
        int Peek(int n) { return n == 0 ? stack[stack.Count - 1] : GetVar(n); }
        void Poke(int n, int v) { if (n == 0) stack[stack.Count - 1] = (ushort)v; else SetVar(n, v); }

        public int Global(int n) { return W(W(12) + 2 * n); }

        // ---- 对象表 ----
        /// <summary>原版《超越佐克》有几处把别的数值当成物件编号，地址按 16 位回绕，和其他解释器一致。</summary>
        int Obj(int n) { return (ver == 3 ? W(10) + 62 + 9 * (n - 1) : W(10) + 126 + 14 * (n - 1)) & 0xffff; }
        /// <summary>物件的父（0）、兄弟（1）、子（2）编号。</summary>
        int Link(int n, int which) { int o = Obj(n); return ver == 3 ? m[o + 4 + which] : W(o + 6 + 2 * which); }
        void SetLink(int n, int which, int v) { int o = Obj(n); if (ver == 3) m[o + 4 + which] = (byte)v; else SetW(o + 6 + 2 * which, v); }
        int Props(int n) { return W(Obj(n) + (ver == 3 ? 7 : 12)); }
        int FirstProp(int n) { int p = Props(n); return p + 1 + 2 * m[p]; }
        int PropNumber(int p) { return m[p] & (ver == 3 ? 31 : 63); }
        int PropData(int p) { return ver > 3 && (m[p] & 128) != 0 ? p + 2 : p + 1; }
        int PropSize(int p)
        {
            if (ver == 3) return (m[p] >> 5) + 1;
            if ((m[p] & 128) == 0) return (m[p] & 64) != 0 ? 2 : 1;
            int n = m[p + 1] & 63;
            return n == 0 ? 64 : n;
        }
        int FindProp(int n, int prop)
        {
            int p = FirstProp(n);
            while (PropNumber(p) > prop) p = PropData(p) + PropSize(p);
            return PropNumber(p) == prop && m[p] != 0 ? p : 0;
        }
        void Remove(int n)
        {
            int parent = Link(n, 0);
            if (parent == 0) return;
            if (Link(parent, 2) == n) SetLink(parent, 2, Link(n, 1));
            else
            {
                int k = Link(parent, 2);
                while (k != 0 && Link(k, 1) != n) k = Link(k, 1);
                if (k != 0) SetLink(k, 1, Link(n, 1));
            }
            SetLink(n, 0, 0);
            SetLink(n, 1, 0);
        }
        public string ObjectName(int n)
        {
            int p = Props(n);
            int end;
            return m[p] == 0 ? "" : Decode(p + 1, out end, 0);
        }

        // ---- 文本 ----
        const string Alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ \n0123456789.,!?_#'\"/\\-:()";
        string Decode(int a, out int end, int depth)
        {
            var z = new List<int>();
            int v;
            do { v = W(a); a += 2; z.Add(v >> 10 & 31); z.Add(v >> 5 & 31); z.Add(v & 31); } while ((v & 0x8000) == 0);
            end = a;
            var b = new StringBuilder();
            int shift = 0;
            for (int i = 0; i < z.Count; i++)
            {
                int c = z[i];
                if (c == 0) b.Append(' ');
                else if (c <= 3)
                {
                    int e;
                    if (++i < z.Count && depth == 0) b.Append(Decode(W(W(24) + 2 * (32 * (c - 1) + z[i])) * 2, out e, 1));
                }
                else if (c <= 5) { shift = c - 3; continue; }
                else if (shift == 2 && c == 6)
                {
                    if (i + 2 < z.Count) b.Append((char)(z[i + 1] << 5 | z[i + 2]));
                    i += 2;
                }
                else b.Append(Alphabet[shift * 26 + c - 6]);
                shift = 0;
            }
            return b.ToString();
        }
        public string TextAt(int address) { int end; return Decode(address, out end, 0); }
        void Print(TextKind k, int id, string t)
        {
            if (streams.Count > 0)
            {
                int[] st = streams[streams.Count - 1];
                foreach (char c in t) m[st[0] + 2 + st[1]++ & 0xFFFF] = (byte)(c == '\n' ? 13 : c);
            }
            if (!Muted) host.Print(k, insAddr, id, t);
            if (ver == 6 && k == TextKind.NewLine) PrintedNewLine();
        }
        void OutputStream(int n, int table)
        {
            if (n == 3) { streams.Add(new[] { table, 0 }); if (!Muted) host.StreamOpen(table); }
            else if (n == -3)
            {
                if (streams.Count == 0) return;
                int[] st = streams[streams.Count - 1];
                streams.RemoveAt(streams.Count - 1);
                SetW(st[0], st[1]);
                if (!Muted) { int width = host.StreamClose(st[0]); if (ver == 6) SetW(0x30, width); }
            }
            else if (n == 2) { SetW(16, W(16) | 1); host.Transcript(true); }
            else if (n == -2) { SetW(16, W(16) & ~1); host.Transcript(false); }
            else if (ver > 3 && (n == 1 || n == -1)) host.Screen(ScreenOp.Stream1, n > 0 ? 1 : 0, 0);
        }

        // ---- 词典与输入 ----
        int[] Encode(string w)
        {
            var z = new List<int>();
            foreach (char c in w)
            {
                int i = Alphabet.IndexOf(c);
                if (c == ' ') z.Add(0);
                else if (c >= 'a' && c <= 'z') z.Add(i + 6);
                else if (i >= 53) { z.Add(5); z.Add(i - 52 + 6); }
                else { z.Add(5); z.Add(6); z.Add(c >> 5 & 31); z.Add(c & 31); }
            }
            int words = ver == 3 ? 2 : 3;
            while (z.Count < 3 * words) z.Add(5);
            var k = new int[words];
            for (int i = 0; i < words; i++) k[i] = z[3 * i] << 10 | z[3 * i + 1] << 5 | z[3 * i + 2];
            k[words - 1] |= 0x8000;
            return k;
        }
        int Lookup(string w, int d)
        {
            int[] k = Encode(w);
            d += 1 + m[d];
            int size = m[d], n = Math.Abs(S(W(d + 1)));
            for (int i = 0, a = d + 3; i < n; i++, a += size)
                if (W(a) == k[0] && W(a + 2) == k[1] && (ver == 3 || W(a + 4) == k[2])) return a;
            return 0;
        }
        public bool Knows(string word) { return Lookup(word.ToLowerInvariant(), W(8)) != 0; }
        public int MaxInput { get { return ver == 6 ? 60 : ver == 3 ? m[textBuffer] - 1 : m[textBuffer]; } }
        /// <summary>输入缓冲区里第一个字符的偏移。</summary>
        public int InputBase { get { return ver == 3 ? 1 : 2; } }

        /// <summary>提交一行英文指令，继续运行。terminator 是结束输入的键。</summary>
        public void Input(string line, int terminator = 13)
        {
            if (State != ZState.WaitingInput) throw new InvalidOperationException();
            line = line.ToLowerInvariant();
            if (line.Length > MaxInput) line = line.Substring(0, MaxInput);
            for (int i = 0; i < line.Length; i++) m[textBuffer + InputBase + i] = (byte)(line[i] < 127 ? line[i] : '?');
            if (ver == 3) m[textBuffer + 1 + line.Length] = 0; else m[textBuffer + 1] = (byte)line.Length;
            if (parseBuffer != 0) Tokenise(textBuffer, parseBuffer, W(8), false);
            State = ZState.Running;
            if (ver > 3) Store(terminator);
        }

        /// <summary>等待单个按键时提交按键。</summary>
        public void Key(int zscii)
        {
            if (State != ZState.WaitingKey) throw new InvalidOperationException();
            State = ZState.Running;
            Store(zscii);
        }
        /// <summary>鼠标点击的位置，从 1 起，单位是字符。</summary>
        public void Mouse(int x, int y)
        {
            int ext = ver > 3 ? W(54) : 0;
            if (ext != 0 && W(ext) >= 2) { SetW(ext + 2, x); SetW(ext + 4, y); }
        }

        void Tokenise(int text, int parse, int dict, bool keep)
        {
            var b = new StringBuilder();
            if (ver == 3) for (int i = text + 1; m[i] != 0; i++) b.Append((char)m[i]);
            else for (int i = 0; i < m[text + 1]; i++) b.Append((char)m[text + 2 + i]);
            string line = b.ToString();
            int d = W(8), max = m[parse], count = 0, p = 0;
            string sep = "";
            for (int i = 0; i < m[d]; i++) sep += (char)m[d + 1 + i];
            while (p < line.Length && count < max)
            {
                if (line[p] == ' ') { p++; continue; }
                int s = p++;
                if (sep.IndexOf(line[s]) < 0) while (p < line.Length && line[p] != ' ' && sep.IndexOf(line[p]) < 0) p++;
                int e = parse + 2 + 4 * count++;
                int w = Lookup(line.Substring(s, p - s), dict);
                if (w == 0 && keep) continue;
                SetW(e, w);
                m[e + 2] = (byte)(p - s);
                m[e + 3] = (byte)(s + InputBase);
            }
            m[parse + 1] = (byte)count;
        }

        /// <summary>玩家输入缓冲区里从 offset 起的 length 个字符。</summary>
        string Typed(int length, int offset)
        {
            var b = new StringBuilder();
            for (int i = 0; i < length; i++) b.Append((char)m[lastText + offset + i]);
            return b.ToString();
        }
        int lastText;

        // ---- 调用与跳转 ----
        void Call(int packed, List<int> args, int store)
        {
            int a = Packed(packed, false);
            if (packed == 0) { if (store >= 0) SetVar(store, 0); return; }
            if (a == WordPrintRoutine && args.Count >= 3)
            {
                Print(TextKind.TypedWord, args[2], Typed(args[1], args[2]));
                if (store >= 0) SetVar(store, 1);
                return;
            }
            if (Hooks.Count > 0 && !Muted && Hooks.Contains(a) && host.Called(a, args.GetRange(1, args.Count - 1).ToArray())) muteDepth = frames.Count + 1;
            int n = m[a++];
            var f = new Frame { ReturnPc = pc, Store = store, Locals = new ushort[n], Args = args.Count - 1, Base = stack.Count };
            for (int i = 0; i < n; i++)
            {
                f.Locals[i] = (ushort)(i + 1 < args.Count ? args[i + 1] : ver == 3 ? W(a) : 0);
                if (ver == 3) a += 2;
            }
            frames.Add(f);
            if (frames.Count > 2000) throw new InvalidOperationException("调用过深");
            pc = a;
        }
        void Return(int v)
        {
            Frame f = Top;
            frames.RemoveAt(frames.Count - 1);
            stack.RemoveRange(f.Base, stack.Count - f.Base);
            pc = f.ReturnPc;
            if (muteDepth > frames.Count) muteDepth = 0;
            if (f.Store >= 0) SetVar(f.Store, v);
        }
        void Branch(bool cond)
        {
            int b = m[pc++], off = b & 63;
            if ((b & 64) == 0) { off = off << 8 | m[pc++]; if ((off & 0x2000) != 0) off -= 0x4000; }
            if (cond != ((b & 128) != 0)) return;
            if (off == 0 || off == 1) Return(off); else pc += off - 2;
        }

        // ---- 主循环 ----
        public ZState Run()
        {
            while (State == ZState.Running) Step();
            return State;
        }

        readonly List<int> a = new List<int>(8);
        int Operand(int type)
        {
            if (type == 0) { pc += 2; return W(pc - 2); }
            int b = m[pc++];
            return type == 1 ? b : GetVar(b);
        }

        void Step()
        {
            if (newLineRoutine != 0)
            {
                int call = newLineRoutine;
                newLineRoutine = 0;
                Call(call, new List<int> { call }, -1);
            }
            insAddr = pc;
            int op = m[pc++];
            a.Clear();
            if (op == 0xBE && ver > 3)
            {
                op = m[pc++];
                int t = m[pc++];
                for (int sh = 6; sh >= 0 && (t >> sh & 3) != 3; sh -= 2) a.Add(Operand(t >> sh & 3));
                Ext(op);
                return;
            }
            if (op < 0x80)
            {
                a.Add(Operand((op & 64) != 0 ? 2 : 1));
                a.Add(Operand((op & 32) != 0 ? 2 : 1));
                Two(op & 31);
            }
            else if (op < 0xB0) { a.Add(Operand(op >> 4 & 3)); One(op & 15); }
            else if (op < 0xC0) Zero(op & 15);
            else
            {
                bool two = ver > 3 && (op == 0xEC || op == 0xFA);
                int types = two ? W(pc) : m[pc] << 8 | 0xFF;
                pc += two ? 2 : 1;
                for (int sh = 14; sh >= 0 && (types >> sh & 3) != 3; sh -= 2) a.Add(Operand(types >> sh & 3));
                if (op < 0xE0) Two(op & 31); else Var(op & 31);
            }
        }

        void Two(int op)
        {
            switch (op)
            {
                case 1: { bool r = false; for (int i = 1; i < a.Count; i++) r |= a[0] == a[i]; Branch(r); break; }
                case 2: Branch(S(a[0]) < S(a[1])); break;
                case 3: Branch(S(a[0]) > S(a[1])); break;
                case 4: { int v = S(Peek(a[0])) - 1; Poke(a[0], v); Branch(S(v) < S(a[1])); break; }
                case 5: { int v = S(Peek(a[0])) + 1; Poke(a[0], v); Branch(S(v) > S(a[1])); break; }
                case 6: Branch(a[0] != 0 && Link(a[0], 0) == a[1]); break;
                case 7: Branch((a[0] & a[1]) == a[1]); break;
                case 8: Store(a[0] | a[1]); break;
                case 9: Store(a[0] & a[1]); break;
                case 10: Branch(a[0] != 0 && (m[Obj(a[0]) + a[1] / 8] & 0x80 >> a[1] % 8) != 0); break;
                case 11: if (a[0] != 0) m[Obj(a[0]) + a[1] / 8] |= (byte)(0x80 >> a[1] % 8); break;
                case 12: if (a[0] != 0) m[Obj(a[0]) + a[1] / 8] &= (byte)~(0x80 >> a[1] % 8); break;
                case 13: Poke(a[0], a[1]); break;
                case 14:
                    if (a[0] == 0) break;
                    Remove(a[0]);
                    if (a[1] == 0) break;
                    SetLink(a[0], 0, a[1]);
                    SetLink(a[0], 1, Link(a[1], 2));
                    SetLink(a[1], 2, a[0]);
                    break;
                case 15: Store(W(a[0] + 2 * a[1] & 0xFFFF)); break;
                case 16: Store(m[a[0] + a[1] & 0xFFFF]); break;
                case 17:
                    {
                        int p = a[0] == 0 ? 0 : FindProp(a[0], a[1]);
                        if (p == 0) Store(W(W(10) + 2 * (a[1] - 1)));
                        else Store(PropSize(p) == 1 ? m[PropData(p)] : W(PropData(p)));
                        break;
                    }
                case 18: { int p = a[0] == 0 ? 0 : FindProp(a[0], a[1]); Store(p == 0 ? 0 : PropData(p)); break; }
                case 19:
                    {
                        int p = FirstProp(a[0]);
                        if (a[1] != 0) { p = FindProp(a[0], a[1]); p = PropData(p) + PropSize(p); }
                        Store(PropNumber(p));
                        break;
                    }
                case 20: Store(a[0] + a[1]); break;
                case 21: Store(a[0] - a[1]); break;
                case 22: Store(S(a[0]) * S(a[1])); break;
                case 23: Store(S(a[0]) / S(a[1])); break;
                case 24: Store(S(a[0]) % S(a[1])); break;
                case 25: { int store = m[pc++]; Call(a[0], new List<int>(a), store); break; }
                case 26: Call(a[0], new List<int>(a), -1); break;
                case 27: Scr(ScreenOp.Colour, S(a[0]), S(a[1])); break;
                case 28:
                    while (frames.Count > a[1]) { stack.RemoveRange(Top.Base, stack.Count - Top.Base); frames.RemoveAt(frames.Count - 1); }
                    Return(a[0]);
                    break;
                default: throw Bad();
            }
        }

        void One(int op)
        {
            int end;
            switch (op)
            {
                case 0: Branch(a[0] == 0); break;
                case 1: { int v = a[0] == 0 ? 0 : Link(a[0], 1); Store(v); Branch(v != 0); break; }
                case 2: { int v = a[0] == 0 ? 0 : Link(a[0], 2); Store(v); Branch(v != 0); break; }
                case 3: Store(a[0] == 0 ? 0 : Link(a[0], 0)); break;
                case 4: Store(a[0] == 0 ? 0 : ver == 3 ? (m[a[0] - 1] >> 5) + 1 : (m[a[0] - 1] & 128) == 0 ? ((m[a[0] - 1] & 64) != 0 ? 2 : 1) : (m[a[0] - 1] & 63) == 0 ? 64 : m[a[0] - 1] & 63); break;
                case 5: Poke(a[0], Peek(a[0]) + 1); break;
                case 6: Poke(a[0], Peek(a[0]) - 1); break;
                case 7: Print(TextKind.Word, a[0], Decode(a[0], out end, 0)); break;
                case 8: { int store = m[pc++]; Call(a[0], new List<int>(a), store); break; }
                case 9: if (a[0] != 0) Remove(a[0]); break;
                case 10: Print(TextKind.Object, a[0], ObjectName(a[0])); break;
                case 11: Return(a[0]); break;
                case 12: pc += S(a[0]) - 2; break;
                case 13: { int s = Packed(a[0], true); Print(TextKind.Packed, s, Decode(s, out end, 0)); }; break;
                case 14: Store(Peek(a[0])); break;
                case 15: if (ver == 3) Store(~a[0]); else Call(a[0], new List<int>(a), -1); break;
                default: throw Bad();
            }
        }

        void Zero(int op)
        {
            switch (op)
            {
                case 0: Return(1); break;
                case 1: Return(0); break;
                case 2: { string t = Decode(pc, out pc, 0); Print(TextKind.Inline, insAddr, t); break; }
                case 3: { string t = Decode(pc, out pc, 0); Print(TextKind.Inline, insAddr, t); Print(TextKind.NewLine, 0, "\n"); Return(1); break; }
                case 4: break;
                case 5: Branch(host.Save(Quetzal.Write(original, m, pc, Snapshot()))); break;
                case 6:
                    {
                        byte[] q = host.Restore();
                        bool ok = q != null && Load(q);
                        Branch(ok);
                        break;
                    }
                case 7: Reset(); break;
                case 8: Return(Pop()); break;
                case 9: if (ver == 3) Pop(); else Store(frames.Count); break;
                case 10: State = ZState.Finished; break;
                case 11: Print(TextKind.NewLine, 0, "\n"); break;
                case 12: break;
                case 13:
                    {
                        int sum = 0;
                        for (int i = 64; i < W(26) * (ver == 3 ? 2 : ver == 5 ? 4 : 8); i++) sum += original[i];
                        Branch((sum & 0xFFFF) == W(28));
                        break;
                    }
                case 15: Branch(true); break;
                default: throw Bad();
            }
        }

        void Var(int op)
        {
            switch (op)
            {
                case 0: { int store = m[pc++]; Call(a[0], new List<int>(a), store); break; }
                case 1: SetW(a[0] + 2 * a[1] & 0xFFFF, a[2]); break;
                case 2: m[a[0] + a[1] & 0xFFFF] = (byte)a[2]; break;
                case 3:
                    {
                        int p = FindProp(a[0], a[1]);
                        if (p == 0) throw new InvalidOperationException("属性不存在");
                        if (PropSize(p) == 1) m[PropData(p)] = (byte)a[2]; else SetW(PropData(p), a[2]);
                        break;
                    }
                case 4:
                    textBuffer = lastText = a[0];
                    parseBuffer = a.Count > 1 ? a[1] : 0;
                    WaitSite = insAddr;
                    State = ZState.WaitingInput;
                    break;
                case 5: Print(TextKind.Char, a[0], a[0] == 13 ? "\n" : ((char)a[0]).ToString()); break;
                case 6: Print(TextKind.Number, S(a[0]), S(a[0]).ToString()); break;
                case 7:
                    {
                        int n = S(a[0]);
                        if (n <= 0) { random = n == 0 ? new Random() : new Random(-n); Store(0); }
                        else Store(random.Next(n) + 1);
                        break;
                    }
                case 8: stack.Add((ushort)a[0]); break;
                case 9:
                    if (ver == 6) { Store(a.Count == 0 ? Pop() : PopUser(a[0])); break; }
                    { int v = Pop(); Poke(a[0], v); break; }
                case 10: Scr(ScreenOp.Split, a[0], 0); break;
                case 11: Scr(ScreenOp.Window, a[0], 0); break;
                case 12: { int store = m[pc++]; Call(a[0], new List<int>(a), store); break; }
                case 13: Scr(ScreenOp.Erase, S(a[0]), 0); break;
                case 14: Scr(ScreenOp.EraseLine, a[0], 0); break;
                case 15: Scr(ScreenOp.Cursor, S(a[0]), a.Count > 1 ? S(a[1]) : 0); break;
                case 16: GetCursor(a[0]); break;
                case 17: Scr(ScreenOp.Style, a[0], 0); break;
                case 18: Scr(ScreenOp.Buffer, a[0], 0); break;
                case 20: break;
                case 21: if (a.Count > 0) Scr(ScreenOp.Sound, a[0], 0); break;
                case 22: WaitSite = insAddr; State = ZState.WaitingKey; timeTenths = a.Count > 2 ? a[1] : 0; timeRoutine = a.Count > 2 ? a[2] : 0; break;
                case 23:
                    {
                        int form = a.Count > 3 ? a[3] : 0x82, p = a[1], hit = 0;
                        for (int i = 0; i < a[2] && hit == 0; i++, p += form & 127)
                            if (((form & 128) != 0 ? W(p) : m[p]) == a[0]) hit = p;
                        Store(hit);
                        Branch(hit != 0);
                        break;
                    }
                case 24: Store(~a[0]); break;
                case 25: case 26: Call(a[0], new List<int>(a), -1); break;
                case 27: Tokenise(a[0], a[1], a.Count > 2 && a[2] != 0 ? a[2] : W(8), a.Count > 3 && a[3] != 0); break;
                case 28:
                    {
                        var b = new StringBuilder();
                        for (int i = 0; i < a[1]; i++) b.Append((char)m[a[0] + a[2] + i]);
                        int[] k = Encode(b.ToString());
                        for (int i = 0; i < k.Length; i++) SetW(a[3] + 2 * i, k[i]);
                        break;
                    }
                case 29:
                    {
                        int n = S(a[2]), size = Math.Abs(n);
                        if (a[1] == 0) for (int i = 0; i < size; i++) m[a[0] + i] = 0;
                        else if (n < 0 || a[0] > a[1]) for (int i = 0; i < size; i++) m[a[1] + i] = m[a[0] + i];
                        else for (int i = size - 1; i >= 0; i--) m[a[1] + i] = m[a[0] + i];
                        break;
                    }
                case 30: PrintTable(a[0], a[1], a.Count > 2 ? a[2] : 1, a.Count > 3 ? a[3] : 0); break;
                case 31: Branch(a[0] <= Top.Args); break;
                case 19:
                    OutputStream(S(a[0]), a.Count > 1 ? a[1] : 0);
                    break;
                default: throw Bad();
            }
            // 游戏也会直接改头部的抄本位，这里统一检查
            if (op == 1 && (a[0] + 2 * a[1]) == 16) host.Transcript((W(16) & 1) != 0);
        }

        int font = 1;
        void Ext(int op)
        {
            switch (op)
            {
                case 0: { bool ok = a.Count == 0 && host.Save(Quetzal.Write(original, m, pc, Snapshot())); Store(ok ? 1 : 0); break; }
                case 1:
                    {
                        byte[] q = a.Count == 0 ? host.Restore() : null;
                        Store(q != null && Load(q) ? 2 : 0);
                        break;
                    }
                case 2: { int n = S(a[1]); Store(n >= 0 ? a[0] << n : a[0] >> -n); break; }
                case 3: { int n = S(a[1]); Store(n >= 0 ? S(a[0]) << n : S(a[0]) >> -n); break; }
                case 4:
                    {
                        int old = font;
                        bool ok = a[0] == 1 || a[0] == 3 || a[0] == 4;
                        if (ok && a[0] != 0) { font = a[0]; Scr(ScreenOp.Font, font, 0); }
                        Store(a[0] == 0 || ok ? old : 0);
                        break;
                    }
                case 9: gameUndo = Quetzal.Write(original, m, pc, Snapshot()); Store(1); break;
                case 10: Store(gameUndo != null && Load(gameUndo) ? 2 : 0); break;
                default: if (ver == 6) Ext6(op); else throw Bad(); break;
            }
        }
        void Scr(ScreenOp op, int x, int y) { if (!Muted && (ver > 3 || op == ScreenOp.Sound)) host.Screen(op, x, y); }
        void PrintTable(int table, int width, int height, int skip)
        {
            if (!Muted) host.PrintTable(insAddr, table, width, height, skip);
        }
        /// <summary>读一段内存，界面用来取地图和各项数值。</summary>
        public byte[] Memory(int address, int length) { var r = new byte[length]; Array.Copy(m, address, r, 0, length); return r; }
        public int Word(int address) { return W(address); }
        /// <summary>游戏预先放进输入缓冲区的文字，例如功能键的内容。</summary>
        public string Preset
        {
            get
            {
                if (ver != 6 || State != ZState.WaitingInput) return "";
                var b = new StringBuilder();
                for (int i = 0; i < m[textBuffer + 1]; i++) b.Append((char)m[textBuffer + 2 + i]);
                return b.ToString();
            }
        }

        void Store(int v) { SetVar(m[pc++], v); }
        Exception Bad() { return new InvalidOperationException(string.Format("不支持的指令，地址 {0:x5}", insAddr)); }

        // ---- 存档与撤销 ----
        List<Quetzal.Frame> Snapshot()
        {
            var r = new List<Quetzal.Frame>();
            for (int i = 0; i < frames.Count; i++)
            {
                Frame f = frames[i];
                int end = i + 1 < frames.Count ? frames[i + 1].Base : stack.Count;
                r.Add(new Quetzal.Frame { ReturnPc = f.ReturnPc, Store = f.Store, Args = f.Args, Locals = (ushort[])f.Locals.Clone(), Stack = stack.GetRange(f.Base, end - f.Base).ToArray() });
            }
            return r;
        }

        public bool Load(byte[] data)
        {
            Quetzal q = Quetzal.Read(data, original);
            if (q == null) return false;
            int flags = W(16) & 1;
            Array.Copy(q.Memory, m, q.Memory.Length);
            InitHeader();
            SetW(16, W(16) & ~1 | flags);
            streams.Clear();
            muteDepth = newLineRoutine = timeTenths = 0;
            stack.Clear();
            frames.Clear();
            foreach (Quetzal.Frame f in q.Frames)
            {
                frames.Add(new Frame { ReturnPc = f.ReturnPc, Store = f.Store, Args = f.Args, Locals = f.Locals, Base = stack.Count });
                stack.AddRange(f.Stack);
            }
            pc = q.Pc;
            return true;
        }

        /// <summary>等待输入时的完整状态，用于撤销。</summary>
        public object Checkpoint() { return new object[] { Quetzal.Write(original, m, pc, Snapshot()), textBuffer, parseBuffer, State == ZState.WaitingKey, WaitSite }; }
        public void Rollback(object c)
        {
            var o = (object[])c;
            Load((byte[])o[0]);
            textBuffer = lastText = (int)o[1];
            parseBuffer = (int)o[2];
            State = (bool)o[3] ? ZState.WaitingKey : ZState.WaitingInput;
            WaitSite = (int)o[4];
        }
        /// <summary>动态内存副本，测试用来比较两次运行的状态。</summary>
        public byte[] DynamicMemory() { var r = new byte[StaticBase]; Array.Copy(m, r, r.Length); return r; }
    }
}
