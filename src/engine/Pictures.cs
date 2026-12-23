using System;
using System.Collections.Generic;
using System.IO;

namespace ZorkCN
{
    /// <summary>读取第 6 版作品的 MCGA 图片文件（.MG1）。每个像素一个字节，按 GIF 的 LZW 方式压缩。</summary>
    public sealed class Pictures
    {
        public sealed class Picture
        {
            public int Id, Width, Height, Data, Colours;
            /// <summary>0 还没有查过，1 没有透明像素，2 有。</summary>
            internal int Holes;
        }

        readonly byte[] d;
        readonly Dictionary<int, Picture> all = new Dictionary<int, Picture>();
        public int Count { get { return all.Count; } }
        public int Release { get { return d[14] | d[15] << 8; } }

        public Pictures(byte[] file)
        {
            d = file;
            int n = U16(4), size = d[8];
            if (size != 14 || 16 + n * size > d.Length) throw new InvalidDataException("不支持的图片文件");
            for (int i = 0, a = 16; i < n; i++, a += size)
            {
                var p = new Picture { Id = U16(a), Width = U16(a + 2), Height = U16(a + 4), Data = U24(a + 8), Colours = U24(a + 11) };
                all[p.Id] = p;
            }
        }
        int U16(int a) { return d[a] | d[a + 1] << 8; }
        int U24(int a) { return d[a] << 16 | d[a + 1] << 8 | d[a + 2]; }

        /// <summary>没有这个编号时返回 null。Data 为 0 的条目只用来记录位置或大小。</summary>
        public Picture Find(int id) { Picture p; return all.TryGetValue(id, out p) ? p : null; }

        /// <summary>颜色表，从 2 号颜色开始，每个颜色是 0xRRGGBB。没有自带颜色表的图片返回 null，沿用屏幕上现有的。</summary>
        public int[] Palette(Picture p)
        {
            if (p.Colours == 0) return null;
            var r = new int[d[p.Colours]];
            for (int i = 0, a = p.Colours + 1; i < r.Length; i++, a += 3) r[i] = U24(a);
            return r;
        }

        /// <summary>图片里没有透明像素，会完全盖住下面的内容。</summary>
        public bool Solid(Picture p)
        {
            if (p.Holes == 0) p.Holes = Array.IndexOf(Pixels(p), (byte)0) < 0 ? 1 : 2;
            return p.Holes == 1;
        }

        /// <summary>每个像素的颜色编号，0 表示透明。</summary>
        public byte[] Pixels(Picture p)
        {
            var r = new byte[p.Width * p.Height];
            var prefix = new int[4096];
            var last = new byte[4096];
            var stack = new byte[4097];
            for (int i = 0; i < 256; i++) { prefix[i] = -1; last[i] = (byte)i; }
            int bit = p.Data * 8, size = 9, next = 258, previous = -1, n = 0;
            while (n < r.Length)
            {
                int a = bit >> 3, code = (d[a] | (a + 1 < d.Length ? d[a + 1] << 8 : 0) | (a + 2 < d.Length ? d[a + 2] << 16 : 0)) >> (bit & 7) & (1 << size) - 1;
                bit += size;
                if (code == 256) { size = 9; next = 258; previous = -1; continue; }
                if (code == 257) break;
                int c = code, k = 0;
                if (previous >= 0 && code >= next) { c = previous; k = 1; }  // 编码还没进表：前一段加上它自己的第一个像素
                while (c >= 0) { stack[k++] = last[c]; c = prefix[c]; }
                byte first = stack[k - 1];
                if (previous >= 0 && code >= next) stack[0] = first;
                while (k > 0 && n < r.Length) r[n++] = stack[--k];
                if (previous >= 0 && next < 4096)
                {
                    prefix[next] = previous;
                    last[next++] = first;
                    if (next == 1 << size && size < 12) size++;
                }
                previous = code;
            }
            return r;
        }
    }
}
