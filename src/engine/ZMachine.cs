using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ZorkCN
{
    /// <summary>可见文本的来源，用来在译文表里定位。</summary>
    public enum TextKind { Inline, Packed, Object, Word, Char, Number, NewLine, TypedWord }

    /// <summary>解释器与外界的接口：显示、存读档。</summary>
    public interface IZHost
    {
        /// <param name="site">打印指令自身的地址。</param>
        /// <param name="id">字符串地址、物件编号、词典地址、字符或数值。</param>
        void Print(TextKind kind, int site, int id, string text);
        bool Save(byte[] quetzal);
        byte[] Restore();
        void Transcript(bool on);
    }

    public enum ZState { Running, WaitingInput, Finished }

    /// <summary>Z-machine 第 3 版解释器。Run 运行到需要输入时返回，由 Input 继续。</summary>
    public sealed class ZMachine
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

        public ZMachine(byte[] story, IZHost host, int seed)
        {
            if (story.Length < 64 || story[0] != 3) throw new InvalidDataException("只支持第 3 版 Z-machine 文件");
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
            m[1] &= 0x8F;           // 有状态栏，不支持分屏
            pc = W(6);
            State = ZState.Running;
        }

        int W(int a) { return m[a] << 8 | m[a + 1]; }
        void SetW(int a, int v) { m[a] = (byte)(v >> 8); m[a + 1] = (byte)v; }
        static int S(int v) { return (short)v; }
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
        int Obj(int n) { return W(10) + 62 + 9 * (n - 1); }
        int Props(int n) { return W(Obj(n) + 7); }
        int FirstProp(int n) { int p = Props(n); return p + 1 + 2 * m[p]; }
        int FindProp(int n, int prop)
        {
            int p = FirstProp(n);
            while ((m[p] & 31) > prop) p += 2 + (m[p] >> 5);
            return (m[p] & 31) == prop && m[p] != 0 ? p : 0;
        }
        void Remove(int n)
        {
            int o = Obj(n), parent = m[o + 4];
            if (parent == 0) return;
            int slot = Obj(parent) + 6;
            while (m[slot] != n && m[slot] != 0) slot = Obj(m[slot]) + 5;
            m[slot] = m[o + 5];
            m[o + 4] = 0;
            m[o + 5] = 0;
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
        void Print(TextKind k, int id, string t) { host.Print(k, insAddr, id, t); }

        // ---- 词典与输入 ----
        int Lookup(string w)
        {
            var z = new List<int>();
            foreach (char c in w)
            {
                int i = Alphabet.IndexOf(c);
                if (c >= 'a' && c <= 'z') z.Add(i + 6);
                else if (i >= 53) { z.Add(5); z.Add(i - 52 + 6); }
                else { z.Add(5); z.Add(6); z.Add(c >> 5 & 31); z.Add(c & 31); }
            }
            while (z.Count < 6) z.Add(5);
            int k1 = z[0] << 10 | z[1] << 5 | z[2], k2 = z[3] << 10 | z[4] << 5 | z[5] | 0x8000;
            int d = W(8);
            d += 1 + m[d];
            int size = m[d], n = W(d + 1);
            for (int i = 0, a = d + 3; i < n; i++, a += size) if (W(a) == k1 && W(a + 2) == k2) return a;
            return 0;
        }
        public bool Knows(string word) { return Lookup(word.ToLowerInvariant()) != 0; }
        public int MaxInput { get { return m[textBuffer] - 1; } }

        /// <summary>提交一行英文指令，继续运行。</summary>
        public void Input(string line)
        {
            if (State != ZState.WaitingInput) throw new InvalidOperationException();
            line = line.ToLowerInvariant();
            if (line.Length > MaxInput) line = line.Substring(0, MaxInput);
            for (int i = 0; i < line.Length; i++) m[textBuffer + 1 + i] = (byte)(line[i] < 127 ? line[i] : '?');
            m[textBuffer + 1 + line.Length] = 0;
            int d = W(8), max = m[parseBuffer], count = 0, p = 0;
            string sep = "";
            for (int i = 0; i < m[d]; i++) sep += (char)m[d + 1 + i];
            while (p < line.Length && count < max)
            {
                if (line[p] == ' ') { p++; continue; }
                int s = p++;
                if (sep.IndexOf(line[s]) < 0) while (p < line.Length && line[p] != ' ' && sep.IndexOf(line[p]) < 0) p++;
                int e = parseBuffer + 2 + 4 * count++;
                SetW(e, Lookup(line.Substring(s, p - s)));
                m[e + 2] = (byte)(p - s);
                m[e + 3] = (byte)(s + 1);
            }
            m[parseBuffer + 1] = (byte)count;
            State = ZState.Running;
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
            int a = packed * 2;
            if (packed == 0) { if (store >= 0) SetVar(store, 0); return; }
            if (a == WordPrintRoutine && args.Count >= 3)
            {
                Print(TextKind.TypedWord, args[2], Typed(args[1], args[2]));
                if (store >= 0) SetVar(store, 1);
                return;
            }
            int n = m[a++];
            var f = new Frame { ReturnPc = pc, Store = store, Locals = new ushort[n], Args = args.Count - 1, Base = stack.Count };
            for (int i = 0; i < n; i++, a += 2) f.Locals[i] = (ushort)(i + 1 < args.Count ? args[i + 1] : W(a));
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
            insAddr = pc;
            int op = m[pc++];
            a.Clear();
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
                int types = m[pc++];
                for (int sh = 6; sh >= 0 && (types >> sh & 3) != 3; sh -= 2) a.Add(Operand(types >> sh & 3));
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
                case 6: Branch(a[0] != 0 && m[Obj(a[0]) + 4] == a[1]); break;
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
                    m[Obj(a[0]) + 4] = (byte)a[1];
                    m[Obj(a[0]) + 5] = m[Obj(a[1]) + 6];
                    m[Obj(a[1]) + 6] = (byte)a[0];
                    break;
                case 15: Store(W(a[0] + 2 * a[1] & 0xFFFF)); break;
                case 16: Store(m[a[0] + a[1] & 0xFFFF]); break;
                case 17:
                    {
                        int p = a[0] == 0 ? 0 : FindProp(a[0], a[1]);
                        if (p == 0) Store(W(W(10) + 2 * (a[1] - 1)));
                        else Store(m[p] >> 5 == 0 ? m[p + 1] : W(p + 1));
                        break;
                    }
                case 18: { int p = a[0] == 0 ? 0 : FindProp(a[0], a[1]); Store(p == 0 ? 0 : p + 1); break; }
                case 19:
                    {
                        int p = FirstProp(a[0]);
                        if (a[1] != 0) { p = FindProp(a[0], a[1]); p += 2 + (m[p] >> 5); }
                        Store(m[p] & 31);
                        break;
                    }
                case 20: Store(a[0] + a[1]); break;
                case 21: Store(a[0] - a[1]); break;
                case 22: Store(S(a[0]) * S(a[1])); break;
                case 23: Store(S(a[0]) / S(a[1])); break;
                case 24: Store(S(a[0]) % S(a[1])); break;
                default: throw Bad();
            }
        }

        void One(int op)
        {
            int end;
            switch (op)
            {
                case 0: Branch(a[0] == 0); break;
                case 1: { int v = a[0] == 0 ? 0 : m[Obj(a[0]) + 5]; Store(v); Branch(v != 0); break; }
                case 2: { int v = a[0] == 0 ? 0 : m[Obj(a[0]) + 6]; Store(v); Branch(v != 0); break; }
                case 3: Store(a[0] == 0 ? 0 : m[Obj(a[0]) + 4]); break;
                case 4: Store(a[0] == 0 ? 0 : (m[a[0] - 1] >> 5) + 1); break;
                case 5: Poke(a[0], Peek(a[0]) + 1); break;
                case 6: Poke(a[0], Peek(a[0]) - 1); break;
                case 7: Print(TextKind.Word, a[0], Decode(a[0], out end, 0)); break;
                case 9: if (a[0] != 0) Remove(a[0]); break;
                case 10: Print(TextKind.Object, a[0], ObjectName(a[0])); break;
                case 11: Return(a[0]); break;
                case 12: pc += S(a[0]) - 2; break;
                case 13: Print(TextKind.Packed, a[0] * 2, Decode(a[0] * 2, out end, 0)); break;
                case 14: Store(Peek(a[0])); break;
                case 15: Store(~a[0]); break;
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
                case 9: Pop(); break;
                case 10: State = ZState.Finished; break;
                case 11: Print(TextKind.NewLine, 0, "\n"); break;
                case 12: break;
                case 13:
                    {
                        int sum = 0;
                        for (int i = 64; i < W(26) * 2; i++) sum += original[i];
                        Branch((sum & 0xFFFF) == W(28));
                        break;
                    }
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
                        if (m[p] >> 5 == 0) m[p + 1] = (byte)a[2]; else SetW(p + 1, a[2]);
                        break;
                    }
                case 4:
                    textBuffer = lastText = a[0];
                    parseBuffer = a[1];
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
                case 9: { int v = Pop(); Poke(a[0], v); break; }
                case 10: case 11: case 20: case 21: break;
                case 19:
                    if (S(a[0]) == 2) host.Transcript(true);
                    else if (S(a[0]) == -2) host.Transcript(false);
                    break;
                default: throw Bad();
            }
            // 游戏也会直接改头部的抄本位，这里统一检查
            if (op == 1 && (a[0] + 2 * a[1]) == 16) host.Transcript((W(16) & 1) != 0);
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
            SetW(16, W(16) & ~1 | flags);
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
        public object Checkpoint() { return new object[] { Quetzal.Write(original, m, pc, Snapshot()), textBuffer, parseBuffer }; }
        public void Rollback(object c)
        {
            var o = (object[])c;
            Load((byte[])o[0]);
            textBuffer = lastText = (int)o[1];
            parseBuffer = (int)o[2];
            State = ZState.WaitingInput;
        }
        /// <summary>动态内存副本，测试用来比较两次运行的状态。</summary>
        public byte[] DynamicMemory() { var r = new byte[StaticBase]; Array.Copy(m, r, r.Length); return r; }
    }
}
