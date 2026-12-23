using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ZorkCN
{
    /// <summary>Quetzal 1.4 存档格式，与其他 Z-machine 解释器通用。</summary>
    public sealed class Quetzal
    {
        public sealed class Frame
        {
            public int ReturnPc, Store, Args;
            public ushort[] Locals, Stack;
        }
        public byte[] Memory;
        public int Pc;
        public List<Frame> Frames;

        static void U16(Stream s, int v) { s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
        static void U24(Stream s, int v) { s.WriteByte((byte)(v >> 16)); U16(s, v); }
        static void U32(Stream s, int v) { U16(s, v >> 16); U16(s, v); }
        static void Chunk(Stream s, string id, byte[] d)
        {
            s.Write(Encoding.ASCII.GetBytes(id), 0, 4);
            U32(s, d.Length);
            s.Write(d, 0, d.Length);
            if (d.Length % 2 != 0) s.WriteByte(0);
        }

        public static byte[] Write(byte[] story, byte[] mem, int pc, List<Frame> frames)
        {
            var head = new MemoryStream();
            head.Write(story, 2, 2);
            head.Write(story, 18, 6);
            head.Write(story, 28, 2);
            U24(head, pc);

            int size = story[14] << 8 | story[15];
            var cmem = new MemoryStream();
            for (int i = 0, run = 0; i < size; i++)
            {
                int x = mem[i] ^ story[i];
                if (x == 0) { run++; continue; }
                while (run > 0) { int n = Math.Min(run, 256); cmem.WriteByte(0); cmem.WriteByte((byte)(n - 1)); run -= n; }
                cmem.WriteByte((byte)x);
            }

            var stks = new MemoryStream();
            foreach (Frame f in frames)
            {
                U24(stks, f.ReturnPc);
                stks.WriteByte((byte)(f.Locals.Length | (f.Store < 0 ? 16 : 0)));
                stks.WriteByte((byte)(f.Store < 0 ? 0 : f.Store));
                stks.WriteByte((byte)((1 << f.Args) - 1));
                U16(stks, f.Stack.Length);
                foreach (ushort v in f.Locals) U16(stks, v);
                foreach (ushort v in f.Stack) U16(stks, v);
            }

            var body = new MemoryStream();
            body.Write(Encoding.ASCII.GetBytes("IFZS"), 0, 4);
            Chunk(body, "IFhd", head.ToArray());
            Chunk(body, "CMem", cmem.ToArray());
            Chunk(body, "Stks", stks.ToArray());
            var r = new MemoryStream();
            Chunk(r, "FORM", body.ToArray());
            return r.ToArray();
        }

        static int I(byte[] d, int a, int n) { int v = 0; while (n-- > 0) v = v << 8 | d[a++]; return v; }

        /// <summary>读存档。格式不对或不属于这份游戏文件时返回 null。</summary>
        public static Quetzal Read(byte[] d, byte[] story)
        {
            try
            {
                if (I(d, 0, 4) != 0x464F524D || I(d, 8, 4) != 0x49465A53) return null;
                int size = I(story, 14, 2);
                var q = new Quetzal();
                bool head = false;
                for (int p = 12; p + 8 <= d.Length; )
                {
                    string id = Encoding.ASCII.GetString(d, p, 4);
                    int len = I(d, p + 4, 4), a = p + 8, end = a + len;
                    if (len < 0 || end > d.Length) return null;
                    if (id == "IFhd")
                    {
                        if (I(d, a, 2) != I(story, 2, 2) || I(d, a + 8, 2) != I(story, 28, 2)) return null;
                        for (int i = 0; i < 6; i++) if (d[a + 2 + i] != story[18 + i]) return null;
                        q.Pc = I(d, a + 10, 3);
                        head = true;
                    }
                    else if (id == "UMem")
                    {
                        if (len != size) return null;
                        q.Memory = new byte[size];
                        Array.Copy(d, a, q.Memory, 0, size);
                    }
                    else if (id == "CMem")
                    {
                        q.Memory = new byte[size];
                        Array.Copy(story, q.Memory, size);
                        for (int i = 0; a < end; a++)
                        {
                            if (d[a] == 0) i += d[++a] + 1;
                            else q.Memory[i++] ^= d[a];
                        }
                    }
                    else if (id == "Stks")
                    {
                        q.Frames = new List<Frame>();
                        while (a < end)
                        {
                            var f = new Frame { ReturnPc = I(d, a, 3), Store = (d[a + 3] & 16) != 0 ? -1 : d[a + 4] };
                            for (int b = d[a + 5]; b != 0; b >>= 1) f.Args++;
                            f.Locals = new ushort[d[a + 3] & 15];
                            f.Stack = new ushort[I(d, a + 6, 2)];
                            a += 8;
                            for (int i = 0; i < f.Locals.Length; i++, a += 2) f.Locals[i] = (ushort)I(d, a, 2);
                            for (int i = 0; i < f.Stack.Length; i++, a += 2) f.Stack[i] = (ushort)I(d, a, 2);
                            q.Frames.Add(f);
                        }
                    }
                    p = end + (len & 1);
                }
                return head && q.Memory != null && q.Frames != null && q.Frames.Count > 0 ? q : null;
            }
            catch (IndexOutOfRangeException) { return null; }
            catch (ArgumentException) { return null; }
        }
    }
}
