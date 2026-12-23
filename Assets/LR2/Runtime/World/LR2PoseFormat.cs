using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B212: the LR2P pose log (Pose_&lt;idTag&gt;.lr2p next to Ticks_&lt;idTag&gt;.csv). Every transform under each soldier
    /// (driver robot, visible body, guns, eye camera) is stored each sample as raw float32 bits: world pose of the soldier
    /// root, the eye camera's world pose and field of view, then local position and rotation of every other transform and
    /// one active bit per transform. That is what was drawn, so a replay that writes it back last in the frame shows the
    /// match exactly, whatever the replayed soldier's own animation stack does.
    ///
    /// Lossless and compact: in a chunk of <see cref="FramesPerChunk"/> samples each word is replaced by its difference from the
    /// previous sample, as a wrapping 32-bit integer difference of the float bits, zigzag-coded (version 2; version 1 used XOR),
    /// so a transform that did not move becomes zeros and a smooth one small numbers. The chunk is then byte-plane shuffled (the
    /// sign/exponent bytes of a value line up across samples) and deflated. All three steps are exactly invertible, so the
    /// decoded floats are bit-identical. Measured on a 60 s, 4-soldier match: 7.3x (v1, 60-sample chunks) and about 8.5x (v2,
    /// 240-sample chunks) smaller than the raw floats.
    ///
    /// File: u32 magic "LR2P", u16 version, u32 header JSON length + UTF-8 JSON, then records:
    ///  1 table: i32 actorId, i32 segment, i32 n, n x (u16 path length + UTF-8 path, i32 parent index)
    ///  2 chunk: i32 actorId, i32 segment, i32 frames, i32 words, f32 t0, f32 t1, i32 rawLen, i32 compLen, u32 crc32, payload
    ///  255 end. A new table (segment) starts whenever a soldier's hierarchy changes (a gun dropped, an item added).
    /// </summary>
    public static class LR2PoseFormat
    {
        public const uint Magic = 0x5032524C;            // "LR2P"
        public const ushort Version = 2;
        public const byte RecTable = 1, RecChunk = 2, RecEnd = 255;
        public const int FramesPerChunk = 240;
        /// <summary>t, root pos (3), root rot (4), camera pos (3), camera rot (4), fov, flags.</summary>
        public const int HeadWords = 17;
        public const int FlagAlive = 1, FlagCamera = 2, FlagFirstPerson = 4;

        public static int WordsPerFrame(int transformCount) =>
            HeadWords + Mathf.Max(0, transformCount - 1) * 7 + ((transformCount + 31) >> 5);

        public static int ActiveWordOffset(int transformCount) => HeadWords + Mathf.Max(0, transformCount - 1) * 7;

        public static uint F2U(float f) => (uint)BitConverter.SingleToInt32Bits(f);
        public static float U2F(uint u) => BitConverter.Int32BitsToSingle((int)u);

        private static uint Zig(uint cur, uint prev) { int d = unchecked((int)(cur - prev)); return unchecked((uint)((d << 1) ^ (d >> 31))); }
        private static uint Unzig(uint z, uint prev) { int d = unchecked((int)(z >> 1) ^ -(int)(z & 1)); return unchecked(prev + (uint)d); }

        /// <summary>Delta-code (version 2), byte-shuffle and deflate <paramref name="frames"/> samples of <paramref name="words"/>
        /// words. The input array is modified (it holds the coded deltas afterwards).</summary>
        public static byte[] Encode(uint[] buf, int frames, int words, out int rawLen, out uint crc)
        {
            for (int k = frames - 1; k >= 1; k--)
            {
                int o = k * words, p = o - words;
                for (int j = 0; j < words; j++) buf[o + j] = Zig(buf[o + j], buf[p + j]);
            }
            rawLen = frames * words * 4;
            var raw = new byte[rawLen];
            for (int j = 0; j < words; j++)
            {
                int plane0 = (j * 4) * frames;
                for (int k = 0; k < frames; k++)
                {
                    uint v = buf[k * words + j];
                    raw[plane0 + k] = (byte)v;
                    raw[plane0 + frames + k] = (byte)(v >> 8);
                    raw[plane0 + 2 * frames + k] = (byte)(v >> 16);
                    raw[plane0 + 3 * frames + k] = (byte)(v >> 24);
                }
            }
            crc = Crc32(raw, rawLen);
            using var ms = new MemoryStream(rawLen / 4 + 64);
            using (var ds = new DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, true))
                ds.Write(raw, 0, rawLen);
            return ms.ToArray();
        }

        /// <summary>Inverse of <see cref="Encode"/>: frames x words samples, bit-identical to what was recorded. Version 1 logs
        /// (XOR deltas) decode too. Any thread may call it. <paramref name="into"/>: an old array that is big enough is used again.</summary>
        public static uint[] Decode(byte[] comp, int compOffset, int compLen, int frames, int words, int rawLen, uint crc, int version = Version, uint[] into = null)
        {
            var raw = System.Buffers.ArrayPool<byte>.Shared.Rent(rawLen);
            try { return Decode(raw, comp, compOffset, compLen, frames, words, rawLen, crc, version, into); }
            finally { System.Buffers.ArrayPool<byte>.Shared.Return(raw); }
        }

        private static uint[] Decode(byte[] raw, byte[] comp, int compOffset, int compLen, int frames, int words, int rawLen, uint crc, int version, uint[] into)
        {
            using (var ms = new MemoryStream(comp, compOffset, compLen, false))
            using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
            {
                int got = 0;
                while (got < rawLen)
                {
                    int r = ds.Read(raw, got, rawLen - got);
                    if (r <= 0) break;
                    got += r;
                }
                if (got != rawLen) throw new InvalidDataException($"LR2P chunk short: {got} of {rawLen} bytes");
            }
            if (Crc32(raw, rawLen) != crc) throw new InvalidDataException("LR2P chunk CRC mismatch");
            var buf = into != null && into.Length >= frames * words ? into : new uint[frames * words];
            for (int j = 0; j < words; j++)
            {
                int plane0 = (j * 4) * frames;
                for (int k = 0; k < frames; k++)
                    buf[k * words + j] = raw[plane0 + k] | ((uint)raw[plane0 + frames + k] << 8)
                                       | ((uint)raw[plane0 + 2 * frames + k] << 16) | ((uint)raw[plane0 + 3 * frames + k] << 24);
            }
            for (int k = 1; k < frames; k++)
            {
                int o = k * words, p = o - words;
                if (version <= 1) for (int j = 0; j < words; j++) buf[o + j] ^= buf[p + j];
                else for (int j = 0; j < words; j++) buf[o + j] = Unzig(buf[o + j], buf[p + j]);
            }
            return buf;
        }

        private static readonly uint[] _crcTable = MakeCrcTable();
        private static uint[] MakeCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[i] = c;
            }
            return table;
        }
        public static uint Crc32(byte[] data, int len)
        {
            var table = _crcTable;
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < len; i++) crc = table[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        /// <summary>Path of <paramref name="t"/> under <paramref name="root"/>: names joined by '/', with "#k" after a name
        /// when it is the k-th (k &gt; 0) sibling of that name, so duplicate names still resolve to the right transform.</summary>
        public static string PathOf(Transform root, Transform t)
        {
            if (t == root) return string.Empty;
            var sb = new StringBuilder(64);
            Build(t);
            return sb.ToString();
            void Build(Transform x)
            {
                if (x.parent != null && x.parent != root) { Build(x.parent); sb.Append('/'); }
                sb.Append(x.name);
                var p = x.parent;
                if (p == null) return;
                int k = 0;
                for (int i = 0; i < p.childCount; i++)
                {
                    var c = p.GetChild(i);
                    if (c == x) break;
                    if (c.name == x.name) k++;
                }
                if (k > 0) sb.Append('#').Append(k);
            }
        }

        /// <summary>Inverse of <see cref="PathOf"/> on another instance of the same soldier (null if it has no such transform).</summary>
        public static Transform Resolve(Transform root, string path)
        {
            if (string.IsNullOrEmpty(path)) return root;
            var cur = root;
            foreach (var seg in path.Split('/'))
            {
                string name = seg;
                int want = 0, hash = seg.LastIndexOf('#');
                if (hash > 0 && int.TryParse(seg.Substring(hash + 1), out int kk)) { name = seg.Substring(0, hash); want = kk; }
                Transform next = null;
                int seen = 0;
                for (int i = 0; i < cur.childCount; i++)
                {
                    var c = cur.GetChild(i);
                    if (c.name != name) continue;
                    if (seen == want) { next = c; break; }
                    seen++;
                }
                if (next == null) return null;
                cur = next;
            }
            return cur;
        }
    }
}
