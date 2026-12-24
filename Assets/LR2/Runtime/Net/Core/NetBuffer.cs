using System;
using System.Text;

namespace LR2.Net
{
    /// <summary>B320: byte writer for network messages. Grows as needed, little-endian, no allocation per call.</summary>
    public sealed class NetWriter
    {
        public byte[] Data;
        public int Length;

        public NetWriter(int capacity = 256) { Data = new byte[capacity]; }

        public void Reset() => Length = 0;

        private void Need(int n)
        {
            if (Length + n <= Data.Length) return;
            int size = Data.Length * 2;
            while (size < Length + n) size *= 2;
            Array.Resize(ref Data, size);
        }

        public void Byte(byte v) { Need(1); Data[Length++] = v; }
        public void SByte(sbyte v) => Byte((byte)v);
        public void Bool(bool v) => Byte(v ? (byte)1 : (byte)0);
        public void U16(ushort v) { Need(2); Data[Length++] = (byte)v; Data[Length++] = (byte)(v >> 8); }
        public void I16(short v) => U16((ushort)v);
        public void U32(uint v)
        {
            Need(4);
            Data[Length++] = (byte)v; Data[Length++] = (byte)(v >> 8); Data[Length++] = (byte)(v >> 16); Data[Length++] = (byte)(v >> 24);
        }
        public void I32(int v) => U32((uint)v);
        /// <summary>A number that is mostly small: 7 bits to a byte, so 1 byte up to 127 and 2 up to 16383.</summary>
        public void Var(uint v)
        {
            while (v >= 0x80) { Byte((byte)(v | 0x80)); v >>= 7; }
            Byte((byte)v);
        }
        public void F32(float v) => U32((uint)BitConverter.SingleToInt32Bits(v));
        public void F64(double v)
        {
            ulong b = (ulong)BitConverter.DoubleToInt64Bits(v);
            U32((uint)b); U32((uint)(b >> 32));
        }
        public void String(string s)
        {
            if (string.IsNullOrEmpty(s)) { U16(0); return; }
            int n = Encoding.UTF8.GetByteCount(s);
            if (n > ushort.MaxValue) { s = s.Substring(0, 8000); n = Encoding.UTF8.GetByteCount(s); }
            U16((ushort)n);
            Need(n);
            Encoding.UTF8.GetBytes(s, 0, s.Length, Data, Length);
            Length += n;
        }
        public void Bytes(byte[] src, int offset, int count)
        {
            Need(count);
            Buffer.BlockCopy(src, offset, Data, Length, count);
            Length += count;
        }

        /// <summary>Time in seconds as 0.1 ms steps (about 119 hours in 32 bits).</summary>
        public void Time(double seconds) => U32((uint)Math.Max(0.0, Math.Round(seconds * 10000.0)));
        /// <summary>An angle in degrees, any range, in 16 bits (0.0055 degree steps).</summary>
        public void Angle(float degrees)
        {
            float a = degrees % 360f;
            if (a < 0f) a += 360f;
            U16((ushort)((int)Math.Round(a * (65536f / 360f)) & 0xFFFF));
        }
        /// <summary>A value in -range..range in 16 bits.</summary>
        public void Ranged16(float v, float range)
        {
            float c = v < -range ? -range : (v > range ? range : v);
            I16((short)Math.Round(c / range * 32767f));
        }
        /// <summary>A value in -1..1 in 8 bits.</summary>
        public void Unit8(float v)
        {
            float c = v < -1f ? -1f : (v > 1f ? 1f : v);
            SByte((sbyte)Math.Round(c * 127f));
        }
        /// <summary>A value in 0..1 in 8 bits.</summary>
        public void Frac8(float v)
        {
            float c = v < 0f ? 0f : (v > 1f ? 1f : v);
            Byte((byte)Math.Round(c * 255f));
        }

        public byte[] ToArray()
        {
            var a = new byte[Length];
            Buffer.BlockCopy(Data, 0, a, 0, Length);
            return a;
        }
    }

    /// <summary>B320: byte reader. A read past the end returns zero and clears <see cref="Ok"/>; it never throws, so a
    /// damaged packet cannot stop the game.</summary>
    public struct NetReader
    {
        public byte[] Data;
        public int Pos;
        public int End;
        public bool Ok;

        public NetReader(byte[] data, int offset, int count)
        {
            Data = data; Pos = offset; End = offset + count; Ok = data != null;
        }

        public int Remaining => End - Pos;

        private bool Has(int n)
        {
            if (Ok && Pos + n <= End) return true;
            Ok = false;
            return false;
        }

        public byte Byte() => Has(1) ? Data[Pos++] : (byte)0;
        public sbyte SByte() => (sbyte)Byte();
        public bool Bool() => Byte() != 0;
        public ushort U16()
        {
            if (!Has(2)) return 0;
            ushort v = (ushort)(Data[Pos] | (Data[Pos + 1] << 8));
            Pos += 2;
            return v;
        }
        public short I16() => (short)U16();
        public uint U32()
        {
            if (!Has(4)) return 0;
            uint v = (uint)(Data[Pos] | (Data[Pos + 1] << 8) | (Data[Pos + 2] << 16) | (Data[Pos + 3] << 24));
            Pos += 4;
            return v;
        }
        public int I32() => (int)U32();
        public uint Var()
        {
            uint v = 0;
            for (int shift = 0; shift < 35; shift += 7)
            {
                byte b = Byte();
                v |= (uint)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) return v;
            }
            Ok = false; // no number is longer than 5 bytes
            return 0;
        }
        public float F32() => BitConverter.Int32BitsToSingle((int)U32());
        public double F64()
        {
            ulong lo = U32(), hi = U32();
            return BitConverter.Int64BitsToDouble((long)(lo | (hi << 32)));
        }
        public string String()
        {
            int n = U16();
            if (n == 0) return "";
            if (!Has(n)) return "";
            string s = Encoding.UTF8.GetString(Data, Pos, n);
            Pos += n;
            return s;
        }
        public double Time() => U32() / 10000.0;
        public float Angle() => U16() * (360f / 65536f);
        public float Ranged16(float range) => I16() / 32767f * range;
        public float Unit8() => SByte() / 127f;
        public float Frac8() => Byte() / 255f;
    }

    /// <summary>B320: a small seeded random source (xorshift), so the simulated network is the same on every run with
    /// the same seed and never touches <c>UnityEngine.Random</c>.</summary>
    public sealed class NetRng
    {
        private ulong _s;
        public NetRng(ulong seed) { _s = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; Next(); Next(); }

        public ulong Next()
        {
            _s ^= _s >> 12; _s ^= _s << 25; _s ^= _s >> 27;
            return _s * 2685821657736338717UL;
        }
        /// <summary>0 inclusive to 1 exclusive.</summary>
        public double Value() => (Next() >> 11) * (1.0 / 9007199254740992.0);
        public double Range(double a, double b) => a + (b - a) * Value();
        public bool Chance(double p) => p > 0.0 && Value() < p;
        /// <summary>Standard normal value (mean 0, deviation 1).</summary>
        public double Normal()
        {
            double u = 1.0 - Value(), v = Value();
            return Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v);
        }
        /// <summary>Pareto value of at least 1 with the given shape (a heavy tail for small shapes).</summary>
        public double Pareto(double shape) => Math.Pow(1.0 - Value(), -1.0 / shape);
    }
}
