using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace LR2.Score
{
    // The instrument kits of the live score: kit.json plus short recordings. In the game a kit comes from packs in
    // StreamingAssets/LR2/Score/<name>.lrk (one file per kit folder: the json as it is, then every recording as 16 bit samples packed
    // without loss). A worker thread reads them straight from the disk, only the recordings the kit names, so that nothing of it
    // touches the frame. No UnityEngine here: the console renderer reads the same packs with the same code.

    public static class ScoreMath
    {
        public static float Clamp01(float x) => x < 0f ? 0f : x > 1f ? 1f : x;
        public static float Clamp(float x, float lo, float hi) => x < lo ? lo : x > hi ? hi : x;
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float InverseLerp(float a, float b, float x) => a == b ? 0f : Clamp01((x - a) / (b - a));
        public static float MoveTowards(float x, float target, float step) => Math.Abs(target - x) <= step ? target : x + Math.Sign(target - x) * step;
        /// <summary>0 up to <paramref name="from"/>, 1 from <paramref name="to"/> on, eased between them.</summary>
        public static float Ease(float from, float to, float x)
        {
            float t = Clamp01((x - from) / (to - from));
            return t * t * (3f - 2f * t);
        }
        public static float Exp(float x) => (float)Math.Exp(x);
        public static float Pow(float x, float p) => (float)Math.Pow(x, p);
        public static float FromDb(float db) => (float)Math.Pow(10.0, db / 20.0);
    }

    public enum ScoreBus { Drums, Bass, Harmony, Lead, Fx }
    public enum ScoreMode { OneShot, Hold, Loop }

    /// <summary>One recording: 16 bit samples in native memory (the garbage collector never sees them), with a few guard frames on both sides so that the
    /// cubic interpolation may read past the ends.</summary>
    public sealed unsafe class ScoreSample
    {
        public const int Guard = 4;
        /// <summary>One entry of <see cref="level"/> covers this many frames.</summary>
        public const int LevelFrames = 1024;

        public string key;
        public short* data;              // frame 0; interleaved when stereo
        public int frames, channels, rate;
        public byte* level;              // peak of every LevelFrames frames, 255 = full scale
        public ushort* rest;             // the highest peak from here to the end: a voice that has nothing audible left can stop
        internal int refs;
        private IntPtr _block;
        public long Bytes { get; private set; }

        public ScoreSample(string key, int frames, int channels, int rate)
        {
            this.key = key;
            this.frames = frames;
            this.channels = channels;
            this.rate = rate;
            long sound = (long)(frames + 2 * Guard) * channels * sizeof(short);
            Bytes = sound + (frames / LevelFrames + 1) * 3L;
            _block = Marshal.AllocHGlobal(new IntPtr(Bytes));
            data = (short*)_block + Guard * channels;
            rest = (ushort*)((byte*)_block + sound);
            level = (byte*)(rest + frames / LevelFrames + 1);
            for (int i = -Guard * channels; i < 0; i++) data[i] = 0;
            for (int i = 0; i < Guard * channels; i++) data[(long)frames * channels + i] = 0;
        }

        /// <summary>After the samples are in: the peak table, and the loop so that reading past its end runs on at its start.</summary>
        internal void Finish()
        {
            int most = 0;
            for (int b = frames / LevelFrames; b >= 0; b--)
            {
                int peak = 0;
                long from = (long)b * LevelFrames * channels, to = Math.Min((long)(b + 1) * LevelFrames, frames) * channels;
                for (long i = from; i < to; i++) { int a = data[i]; if (a < 0) a = -a; if (a > peak) peak = a; }
                level[b] = (byte)Math.Min(255, (peak + 127) >> 7);
                if (peak > most) most = peak;
                rest[b] = (ushort)most;
            }
        }

        internal void Free()
        {
            if (_block == IntPtr.Zero) return;
            Marshal.FreeHGlobal(_block);
            _block = IntPtr.Zero;
            data = null;
            level = null;
            rest = null;
            Bytes = 0;
        }

        ~ScoreSample() { Free(); }
    }

    /// <summary>A recording and the notes and velocities it is used for.</summary>
    public sealed class ScoreZone
    {
        public ScoreSample sample;
        public string file;
        public float root, lo, hi, velLo, velHi, gain = 1f;
        public int rr, loopStart, loopEnd;      // loopEnd 0 = no loop
    }

    public sealed class ScoreInstrument
    {
        public string name;
        public ScoreBus bus;
        public ScoreMode mode;
        public int choke;
        public float gain = 1f, release = 0.08f, low, high, seconds, velPower = 1.3f;
        /// <summary>How hard a note of this instrument pushes the side chain, 0 = not at all.</summary>
        public float push;
        /// <summary>How much of it goes into the shared room and into the echo, 0 to 1.</summary>
        public float room, echo;
        public ScoreZone[] zones;
        internal ScoreZone lastZone;
    }

    public sealed class ScoreKit : IScoreKit
    {
        public string Name { get; internal set; }
        public ScoreInstrument[] instruments = Array.Empty<ScoreInstrument>();
        /// <summary>Gain of the whole mix in dB, measured when the pack was made, so that all maps are equally loud.</summary>
        public float master;
        internal readonly Dictionary<string, short> index = new Dictionary<string, short>(StringComparer.OrdinalIgnoreCase);
        internal readonly List<ScoreSample> held = new List<ScoreSample>();
        public string Missing { get; internal set; } = "";      // recordings that could not be read, for the log

        public short Find(string name) => name != null && index.TryGetValue(name, out short i) ? i : (short)-1;

        public void Range(short instrument, out float lowMidi, out float highMidi)
        {
            lowMidi = 60f; highMidi = 60f;
            if (instrument < 0 || instrument >= instruments.Length) return;
            lowMidi = instruments[instrument].low;
            highMidi = instruments[instrument].high;
        }

        public float Seconds(short instrument) => instrument < 0 || instrument >= instruments.Length ? 0f : instruments[instrument].seconds;

        public long Bytes { get { long b = 0; for (int i = 0; i < held.Count; i++) b += held[i].Bytes; return b; } }

        /// <summary>Gives the recordings back; one that another kit still uses stays in memory. No voice may play from this kit any more.</summary>
        public void Release()
        {
            for (int i = 0; i < held.Count; i++) ScoreKitFile.GiveBack(held[i]);
            held.Clear();
            instruments = Array.Empty<ScoreInstrument>();
            index.Clear();
        }
    }

    /// <summary>One .lrk file: "LRK1", length and text of kit.json, the list of recordings, then the packed samples.</summary>
    internal sealed class ScorePack : IDisposable
    {
        internal struct Entry { public int rate, channels, frames, bytes; public long offset; }
        internal string json;
        internal readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private FileStream _file;
        private byte[] _buffer = Array.Empty<byte>();

        internal static ScorePack Open(string path)
        {
            if (!File.Exists(path)) return null;
            var p = new ScorePack { _file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16) };
            var r = new BinaryReader(p._file, Encoding.UTF8);
            if (r.ReadInt32() != 0x314B524C) throw new InvalidDataException(path + " is not a score pack");
            p.json = Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                string name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16()));
                var e = new Entry { rate = r.ReadInt32(), channels = r.ReadByte(), frames = r.ReadInt32(), bytes = r.ReadInt32(), offset = r.ReadInt64() };
                p.entries[name] = e;
            }
            return p;
        }

        internal unsafe ScoreSample Read(string key, string name)
        {
            if (!entries.TryGetValue(name, out var e)) return null;
            if (_buffer.Length < e.bytes + 16) _buffer = new byte[Math.Max(e.bytes + 16, 1 << 20)];
            _file.Position = e.offset;
            int at = 0;
            while (at < e.bytes)
            {
                int got = _file.Read(_buffer, at, e.bytes - at);
                if (got <= 0) throw new EndOfStreamException(name);
                at += got;
            }
            for (int i = 0; i < 16; i++) _buffer[e.bytes + i] = 0;
            var s = new ScoreSample(key, e.frames, e.channels, e.rate);
            fixed (byte* b = _buffer) ScoreCodec.Decode(b, s.data, e.frames, e.channels);
            return s;
        }

        public void Dispose() { _file?.Dispose(); _file = null; }
    }

    /// <summary>Packs 16 bit samples without loss: blocks of 512 frames, the best of four fixed predictors, Golomb-Rice codes. About half the size of plain
    /// samples, and quick enough to unpack a whole kit in well under a second of one worker.</summary>
    public static unsafe class ScoreCodec
    {
        public const int Block = 512;
        internal const int Escape = 24;

        /// <summary>The three frames before <paramref name="dst"/> must be zero (the guard frames of a ScoreSample are).</summary>
        public static void Decode(byte* src, short* dst, int frames, int channels)
        {
            ulong acc = 0; int bits = 0;
            for (int at = 0; at < frames; at += Block)
            {
                int n = Math.Min(Block, frames - at);
                bool side = false;
                if (bits <= 32) { acc |= (ulong)Next(src) << (32 - bits); src += 4; bits += 32; }
                if (channels == 2) { side = (acc >> 63) != 0; acc <<= 1; bits--; }
                for (int c = 0; c < channels; c++)
                {
                    if (bits <= 32) { acc |= (ulong)Next(src) << (32 - bits); src += 4; bits += 32; }
                    int head = (int)(acc >> 58); acc <<= 6; bits -= 6;
                    int order = head >> 4, k = head & 15;
                    bool diff = side && c == 1;             // the right channel is coded as its difference to the left
                    short* o = dst + (long)at * channels + c;
                    int h1 = o[-channels], h2 = o[-2 * channels], h3 = o[-3 * channels];
                    if (diff) { h1 -= o[-channels - 1]; h2 -= o[-2 * channels - 1]; h3 -= o[-3 * channels - 1]; }
                    for (int i = 0; i < n; i++, o += channels)
                    {
                        if (bits <= 32) { acc |= (ulong)Next(src) << (32 - bits); src += 4; bits += 32; }
                        int q = 0;
                        while ((long)acc >= 0 && q < Escape) { acc <<= 1; q++; }
                        uint u;
                        if (q >= Escape)
                        {
                            bits -= q;
                            if (bits <= 32) { acc |= (ulong)Next(src) << (32 - bits); src += 4; bits += 32; }
                            u = (uint)(acc >> 44); acc <<= 20; bits -= 20;
                        }
                        else
                        {
                            acc <<= 1; bits -= q + 1;
                            u = (uint)q;
                            if (k > 0)
                            {
                                if (bits <= 32) { acc |= (ulong)Next(src) << (32 - bits); src += 4; bits += 32; }
                                u = (u << k) | (uint)(acc >> (64 - k)); acc <<= k; bits -= k;
                            }
                        }
                        int x = (int)(u >> 1) ^ -(int)(u & 1);
                        if (order == 1) x += h1;
                        else if (order == 2) x += 2 * h1 - h2;
                        else if (order == 3) x += 3 * (h1 - h2) + h3;
                        h3 = h2; h2 = h1; h1 = x;
                        *o = (short)(diff ? x + o[-1] : x);
                    }
                }
            }
        }

        private static uint Next(byte* p) => ((uint)p[0] << 24) | ((uint)p[1] << 16) | ((uint)p[2] << 8) | p[3];
    }

    /// <summary>Reads kits. Recordings that several kits share are in memory once.</summary>
    public static class ScoreKitFile
    {
        /// <summary>Reads one loose recording (WAV, FLAC, Ogg) for tools; the game never needs it.</summary>
        public delegate ScoreSample LooseReader(string path, string key);

        private static readonly Dictionary<string, ScoreSample> Cache = new Dictionary<string, ScoreSample>(StringComparer.OrdinalIgnoreCase);

        /// <summary>From the packs in <paramref name="root"/>. Null when there is no such pack. Call it from a worker thread.</summary>
        public static ScoreKit Load(string root, string kit, Func<bool> cancel = null)
        {
            var packs = new Dictionary<string, ScorePack>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var main = ScorePack.Open(Path.Combine(root, kit + ".lrk"));
                if (main == null) return null;
                packs[kit] = main;
                return Build(kit, main.json, key =>
                {
                    int slash = key.IndexOf('/');
                    string folder = key.Substring(0, slash);
                    if (!packs.TryGetValue(folder, out var p)) packs[folder] = p = ScorePack.Open(Path.Combine(root, folder + ".lrk"));
                    return p?.Read(key, key.Substring(slash + 1));
                }, cancel);
            }
            finally { foreach (var p in packs.Values) p?.Dispose(); }
        }

        /// <summary>From a folder with kit.json and loose files (the tools of the sound designer).</summary>
        public static ScoreKit LoadLoose(string root, string kit, LooseReader read)
        {
            string json = Path.Combine(root, kit, "kit.json");
            if (!File.Exists(json)) return null;
            return Build(kit, File.ReadAllText(json), key => read(Path.Combine(root, key), root + "|" + key), null, root + "|");
        }

        internal static void GiveBack(ScoreSample s)
        {
            lock (Cache)
            {
                if (--s.refs > 0) return;
                Cache.Remove(s.key);
            }
            s.Free();
        }

        /// <summary>Path of a recording under the folder of all kits: a name without a slash lies in the folder of its kit.</summary>
        public static string KeyOf(string kit, string file) => file.IndexOf('/') < 0 ? kit + "/" + file : file;

        /// <summary>How far away an instrument stands, unless its kit says something else: the low ones are close, pads and leads are far.</summary>
        private static void Space(string name, ScoreBus bus, out float room, out float echo)
        {
            echo = 0f;
            switch (name)
            {
                case "kick": case "kick2": case "heartbeat": case "sub": room = 0f; return;
                case "hatC": case "hatO": case "ride": case "shaker": room = 0.12f; return;
                case "snare": case "snare2": case "clap": case "perc1": case "perc2": room = 0.28f; return;
                case "ostA": case "ostB": room = 0.25f; return;
                case "arp": room = 0.45f; echo = 0.35f; return;
                case "leadA": case "leadB": room = 0.55f; echo = 0.35f; return;
                case "stab": room = 0.5f; echo = 0.2f; return;
            }
            room = bus == ScoreBus.Bass ? 0f : bus == ScoreBus.Drums ? 0.4f : bus == ScoreBus.Fx ? 0.3f : 0.55f;
        }

        public static ScoreKit Build(string kitName, string json, Func<string, ScoreSample> load, Func<bool> cancel, string cachePrefix = "")
        {
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null || !(MiniJson.Get(root, "instruments") is Dictionary<string, object> list)) throw new InvalidDataException("no instruments in kit " + kitName);
            var kit = new ScoreKit { Name = kitName, master = (float)MiniJson.Number(root, "master", 0) };
            var all = new List<ScoreInstrument>(list.Count);
            var missing = new StringBuilder();
            foreach (var kv in list)
            {
                if (!(kv.Value is Dictionary<string, object> o)) continue;
                var ins = new ScoreInstrument { name = kv.Key };
                switch (MiniJson.Text(o, "bus", "fx"))
                {
                    case "drums": ins.bus = ScoreBus.Drums; break;
                    case "bass": ins.bus = ScoreBus.Bass; break;
                    case "harmony": ins.bus = ScoreBus.Harmony; break;
                    case "lead": ins.bus = ScoreBus.Lead; break;
                    default: ins.bus = ScoreBus.Fx; break;
                }
                string mode = MiniJson.Text(o, "mode", "oneshot");
                ins.mode = mode == "hold" ? ScoreMode.Hold : mode == "loop" ? ScoreMode.Loop : ScoreMode.OneShot;
                ins.choke = (int)MiniJson.Number(o, "choke", 0);
                ins.gain = (float)MiniJson.Number(o, "gain", 1);
                ins.release = (float)MiniJson.Number(o, "release", 0.08);
                if (ins.release <= 0.001f) ins.release = 0.08f;
                ins.velPower = ins.bus == ScoreBus.Drums ? 1.6f : 1.3f;
                string plain = kv.Key.Substring(kv.Key.LastIndexOf('.') + 1);
                ins.push = plain == "kick" || plain == "kick2" ? 1f : plain == "bigdrum" ? 0.55f : 0f;
                Space(plain, ins.bus, out float room, out float echo);
                ins.room = ScoreMath.Clamp01((float)MiniJson.Number(o, "room", room));
                ins.echo = ScoreMath.Clamp01((float)MiniJson.Number(o, "echo", echo));
                var zones = new List<ScoreZone>();
                if (MiniJson.Get(o, "samples") is List<object> samples)
                {
                    for (int i = 0; i < samples.Count; i++)
                    {
                        if (cancel != null && cancel()) { kit.Release(); return null; }
                        if (!(samples[i] is Dictionary<string, object> d)) continue;
                        var z = new ScoreZone
                        {
                            file = MiniJson.Text(d, "file", ""),
                            root = (float)MiniJson.Number(d, "root", 60),
                            rr = (int)MiniJson.Number(d, "rr", 0),
                            gain = (float)MiniJson.Number(d, "gain", 1),
                            loopStart = (int)MiniJson.Number(d, "loopStart", 0),
                            loopEnd = (int)MiniJson.Number(d, "loopEnd", 0),
                            velHi = 1f,
                        };
                        z.lo = (float)MiniJson.Number(d, "lo", z.root);
                        z.hi = (float)MiniJson.Number(d, "hi", z.root);
                        if (MiniJson.Get(d, "vel") is List<object> v && v.Count == 2)
                        {
                            z.velLo = Convert.ToSingle(v[0], CultureInfo.InvariantCulture);
                            z.velHi = Convert.ToSingle(v[1], CultureInfo.InvariantCulture);
                        }
                        string key = KeyOf(kitName, z.file);
                        ScoreSample s;
                        lock (Cache) { if (Cache.TryGetValue(cachePrefix + key, out s)) s.refs++; }
                        if (s == null)
                        {
                            try { s = load(key); }
                            catch (Exception e) { missing.Append(key).Append(" (").Append(e.Message).Append(") "); s = null; }
                            if (s == null) { missing.Append(key).Append(' '); continue; }
                            s.Finish();
                            s.key = cachePrefix + key;
                            s.refs = 1;
                            lock (Cache) Cache[s.key] = s;
                        }
                        kit.held.Add(s);
                        z.sample = s;
                        if (ins.mode != ScoreMode.Loop) z.loopEnd = 0;
                        if (z.loopEnd > s.frames) z.loopEnd = s.frames;
                        if (ins.mode == ScoreMode.Loop && z.loopEnd <= z.loopStart) { z.loopStart = 0; z.loopEnd = s.frames; }
                        if (z.loopEnd > 0) CloseLoop(s, z.loopStart, z.loopEnd);
                        zones.Add(z);
                    }
                }
                if (zones.Count == 0) continue;
                ins.zones = zones.ToArray();
                ins.low = float.MaxValue; ins.high = float.MinValue;
                foreach (var z in zones)
                {
                    ins.low = Math.Min(ins.low, z.lo);
                    ins.high = Math.Max(ins.high, z.hi);
                    ins.seconds = Math.Max(ins.seconds, z.sample.frames / (float)z.sample.rate);
                }
                ins.low = (float)MiniJson.Number(o, "low", ins.low);
                ins.high = (float)MiniJson.Number(o, "high", ins.high);
                kit.index[ins.name] = (short)all.Count;
                all.Add(ins);
            }
            kit.instruments = all.ToArray();
            kit.Missing = missing.ToString();
            return kit;
        }

        /// <summary>The frames right after the end of a loop become those after its start: the interpolation reads up to three frames past the end.</summary>
        private static unsafe void CloseLoop(ScoreSample s, int start, int end)
        {
            if (end < s.frames) return;            // the recording runs on after the loop, and the loop is baked to match it
            for (int i = 0; i < ScoreSample.Guard * s.channels; i++) s.data[(long)end * s.channels + i] = s.data[(long)start * s.channels + i];
        }
    }

    /// <summary>Just enough JSON for kit.json: objects, lists, texts, numbers, true, false, null.</summary>
    internal static class MiniJson
    {
        internal static object Parse(string s) { int i = 0; return Value(s, ref i); }
        internal static object Get(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? v : null;
        internal static string Text(Dictionary<string, object> o, string key, string fallback) => Get(o, key) as string ?? fallback;
        internal static double Number(Dictionary<string, object> o, string key, double fallback) => Get(o, key) is double d ? d : fallback;

        private static void Skip(string s, ref int i)
        {
            while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == ',' || s[i] == ':' || s[i] == '\uFEFF')) i++;
        }

        private static object Value(string s, ref int i)
        {
            Skip(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{')
            {
                var o = new Dictionary<string, object>();
                i++;
                while (true)
                {
                    Skip(s, ref i);
                    if (i >= s.Length) return o;
                    if (s[i] == '}') { i++; return o; }
                    if (s[i] != '"') throw new FormatException("kit.json: a name was expected at " + i);
                    string key = String(s, ref i);
                    o[key] = Value(s, ref i);
                }
            }
            if (c == '[')
            {
                var l = new List<object>();
                i++;
                while (true)
                {
                    Skip(s, ref i);
                    if (i >= s.Length) return l;
                    if (s[i] == ']') { i++; return l; }
                    l.Add(Value(s, ref i));
                }
            }
            if (c == '"') return String(s, ref i);
            int from = i;
            while (i < s.Length && ",]} \t\r\n".IndexOf(s[i]) < 0) i++;
            string word = s.Substring(from, i - from);
            if (word == "true") return true;
            if (word == "false") return false;
            if (word == "null") return null;
            if (word.Length == 0) throw new FormatException("kit.json: a value was expected at " + from);
            return double.Parse(word, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        private static string String(string s, ref int i)
        {
            var b = new StringBuilder();
            for (i++; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"') { i++; return b.ToString(); }
                if (c != '\\') { b.Append(c); continue; }
                c = s[++i];
                switch (c)
                {
                    case 'n': b.Append('\n'); break;
                    case 't': b.Append('\t'); break;
                    case 'r': b.Append('\r'); break;
                    case 'u': b.Append((char)int.Parse(s.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); i += 4; break;
                    default: b.Append(c); break;
                }
            }
            return b.ToString();
        }
    }
}
