using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace LR2.Score
{
    // How the inner loops are written (measured on 12-22 in the Mono of the player, nanoseconds per frame): cubic interpolation 13 with floats,
    // 4.7 with integers (every int to float conversion waits for the one before it); adding a voice to its bus 1.9, with Vector4 0.5; soft
    // clipping 2.2, with Vector4 0.5; low pass 10 as state variable filter, 5.6 as biquad.

    /// <summary>
    /// The mixer of the live score. Plays the notes of the composer from the recordings of a kit: pitch (cubic interpolation), gain, pan, envelope,
    /// low pass and choke groups for each voice; five buses, a shared room and an echo (<see cref="ScoreRoom"/>); the kick pushes the rest down; slow
    /// bus compression, soft saturation, and a limiter that looks 2 ms ahead and measures between the samples. Works in chunks of 64 frames, asks nobody for memory after it is built,
    /// and is called from one worker thread. All times are seconds on its own clock, <see cref="Time"/>.
    /// </summary>
    public sealed unsafe class ScoreMixer : IDisposable
    {
        public const int Chunk = 64;
        private const int Slots = 88, PlanMax = 4096, Buses = 5, LimBlock = 16, LimAhead = 6;
        private const long One = 1L << 32;

        /// <summary>This many voices at most; the quietest one gives way (5 ms fade).</summary>
        public int voiceLimit = 48;
        /// <summary>Gain of the whole mix before the bus compression, times the one of the kit (which makes a whole match about -16 LUFS). For tools.</summary>
        public float masterGain = 1f;
        /// <summary>A shallow hole at 2.8 kHz for steps and gunfire, always there.</summary>
        public float presenceDb = -2f;
        public float ceilingDb = -1.4f;
        /// <summary>How much of the room is heard, 1 = as set for the map. Reached within a quarter of a second.</summary>
        public float roomLevel = 1f;

        private struct Voice
        {
            public short* data;
            public byte* level;
            public ushort* rest;
            public long pos, step, stepEnd;
            public double slideMul;
            public int state;                    // 0 free, 1 plays
            public int delay, age, attackN, relAt, relN, killAt, killN, slideN;
            public int end, loopLen, channels;
            public float env, gl, gr, gain, room, echo;
            public Biquad low;
            public float z1l, z2l, z1r, z2r;
            public int filter, bus, choke, group, instrument;
            public float midi;
            public long born;
        }

        internal struct Biquad
        {
            public float b0, b1, b2, a1, a2;

            public static Biquad LowPass(double hz, double q, double rate)
            {
                double w = 2.0 * Math.PI * Math.Min(hz, 0.45 * rate) / rate, c = Math.Cos(w), al = Math.Sin(w) / (2.0 * q), n = 1.0 / (1.0 + al);
                return new Biquad { b0 = (float)((1.0 - c) * 0.5 * n), b1 = (float)((1.0 - c) * n), b2 = (float)((1.0 - c) * 0.5 * n), a1 = (float)(-2.0 * c * n), a2 = (float)((1.0 - al) * n) };
            }

            public static Biquad HighPass(double hz, double q, double rate)
            {
                double w = 2.0 * Math.PI * hz / rate, c = Math.Cos(w), al = Math.Sin(w) / (2.0 * q), n = 1.0 / (1.0 + al);
                return new Biquad { b0 = (float)((1.0 + c) * 0.5 * n), b1 = (float)(-(1.0 + c) * n), b2 = (float)((1.0 + c) * 0.5 * n), a1 = (float)(-2.0 * c * n), a2 = (float)((1.0 - al) * n) };
            }

            public static Biquad Bell(double hz, double q, double db, double rate)
            {
                double w = 2.0 * Math.PI * hz / rate, c = Math.Cos(w), al = Math.Sin(w) / (2.0 * q), a = Math.Pow(10.0, db / 40.0), n = 1.0 / (1.0 + al / a);
                return new Biquad { b0 = (float)((1.0 + al * a) * n), b1 = (float)(-2.0 * c * n), b2 = (float)((1.0 - al * a) * n), a1 = (float)(-2.0 * c * n), a2 = (float)((1.0 - al / a) * n) };
            }
        }

        private readonly int _rate;
        private IntPtr _mem;
        private readonly Voice* _v;
        private readonly float* _busL, _busR, _send, _echo, _tL, _tR, _oL, _oR, _dl, _dr, _out;     // all of them at addresses that divide by 16
        private ScoreKit _kit;
        private float _kitGain = 1f;
        private long _frame;                     // of the next chunk
        private int _outAt = Chunk;              // frames of _out handed over already
        private uint _rnd = 0x9E3779B9u;

        private readonly NoteEvent[] _plan = new NoteEvent[PlanMax];
        private readonly long[] _planAt = new long[PlanMax];
        private int _planN;
        private long _planNext = long.MaxValue;
        private readonly int[] _due = new int[64];

        private struct Letting { public int mask; public long at; }
        private readonly Letting[] _letting = new Letting[16];
        private int _lettingN;

        // the mix of the composer: gains of the buses, cut off, side chain, width
        private const int MixN = 8;
        private readonly float[] _mixNow = new float[MixN], _mixFrom = new float[MixN], _mixTo = new float[MixN], _mixReact = new float[MixN], _mixPend = new float[MixN];
        private long _mixT0, _mixT1 = 1, _pendAt = long.MaxValue, _pendEnd, _reactUntil = -1;

        // side chain
        private float _push, _pushTo, _pushStep;
        private int _pushAge = int.MaxValue / 2, _pushHold, _pushFall = 9600;
        /// <summary>Seconds per beat: the side chain opens again within a part of the beat.</summary>
        public double beatSeconds = 0.5;

        // filters of the sum
        private float _lpA1, _lpA2, _lpA3, _lpL1, _lpL2, _lpR1, _lpR2, _lpAt = -1f, _lpWet;
        private readonly Biquad _midCut, _sideCut;                          // middle above 24 Hz, sides above 150 Hz only
        private Biquad _bell;
        private float _bellFor = 99f, _m1, _m2, _s1, _s2, _mb1, _mb2, _sb1, _sb2;
        private float _glueHp, _glueHpX, _glueEnv, _glueGain = 1f;
        private readonly float _glueDown, _glueUp, _mixSoft, _limUp;
        private float _bus0 = 1f, _bus1 = 1f, _bus2 = 1f, _bus3 = 1f, _bus4 = 1f, _width = 1f;
        private readonly ScoreRoom _room;
        private float _roomShare = 1f, _roomNow = 1f, _roomGain, _echoGain;
        private readonly float _roomSoft;

        // limiter
        private readonly float[] _need = new float[LimAhead + 1];
        private int _needAt, _delayAt;
        private float _limGain = 1f, _lastPeak;
        private readonly float* _fir;                                        // 3 phases of 12
        private readonly float* _histL, _histR;                              // last 12 frames before the block

        private float _fade = 1f, _fadeTo = 1f, _fadeStep;

        public int ActiveVoices { get; private set; }
        public int Planned => _planN;
        public int Stolen { get; private set; }
        public int Late { get; private set; }
        public float PeakOut { get; private set; }
        public float LimiterDb { get; private set; }
        public float GlueDb { get; private set; }
        public int Rate => _rate;
        public double Time => _frame / (double)_rate;
        public ScoreKit Kit => _kit;
        /// <summary>Tools only: bits of the buses that are heard (1 drums, 2 bass, 4 harmony, 8 lead, 16 fx).</summary>
        public int busMask = 31;
        /// <summary>Tools only: called for every voice that starts (instrument, note, velocity, start in seconds, file).</summary>
        public Action<ScoreInstrument, NoteEvent, ScoreZone> onVoice;

        public ScoreMixer(int rate)
        {
            _rate = rate;
            int voices = sizeof(Voice) * Slots;
            int floats = Chunk * (Buses * 2 + 6) + Chunk * 2 + (LimAhead + 1) * LimBlock * 2 + 36 + 64;
            int bytes = voices + floats * sizeof(float) + 256;
            _mem = Marshal.AllocHGlobal(bytes);
            byte* p = (byte*)_mem;
            for (int i = 0; i < bytes; i++) p[i] = 0;
            p = (byte*)(((long)p + 63) & ~63L);
            _v = (Voice*)p; p += voices;
            p = (byte*)(((long)p + 63) & ~63L);
            float* f = (float*)p;
            _busL = f; f += Chunk * Buses;
            _busR = f; f += Chunk * Buses;
            _send = f; f += Chunk;
            _echo = f; f += Chunk;
            _tL = f; f += Chunk;
            _tR = f; f += Chunk;
            _oL = f; f += Chunk;
            _oR = f; f += Chunk;
            _out = f; f += Chunk * 2;
            _dl = f; f += (LimAhead + 1) * LimBlock;
            _dr = f; f += (LimAhead + 1) * LimBlock;
            _histL = f; f += 28;
            _histR = f; f += 28;
            _fir = f;
            BuildFir();
            _glueDown = 1f - (float)Math.Exp(-Chunk / (0.030 * rate));
            _glueUp = 1f - (float)Math.Exp(-Chunk / (0.220 * rate));
            _mixSoft = 1f - (float)Math.Exp(-Chunk / (0.012 * rate));
            _roomSoft = 1f - (float)Math.Exp(-Chunk / (0.25 * rate));
            _room = new ScoreRoom(rate);
            _limUp = 1f - (float)Math.Exp(-LimBlock / (0.09 * rate));
            _midCut = Biquad.HighPass(24.0, 0.7071, rate);
            _sideCut = Biquad.HighPass(150.0, 0.7071, rate);
            for (int i = 0; i < _need.Length; i++) _need[i] = 1f;
            SetAll(ScoreMix.Unity, _mixNow);
            SetAll(ScoreMix.Unity, _mixFrom);
            SetAll(ScoreMix.Unity, _mixTo);
        }

        public void Dispose()
        {
            _room.Dispose();
            if (_mem != IntPtr.Zero) Marshal.FreeHGlobal(_mem);
            _mem = IntPtr.Zero;
            GC.SuppressFinalize(this);
        }

        ~ScoreMixer() { if (_mem != IntPtr.Zero) Marshal.FreeHGlobal(_mem); }

        // ------------------------------------------------------------------------------------------------ what the engine calls

        /// <summary>Another kit: every voice stops, so fade out before.</summary>
        public void SetKit(ScoreKit kit)
        {
            for (int i = 0; i < Slots; i++) _v[i].state = 0;
            _planN = 0; _planNext = long.MaxValue; _lettingN = 0;
            _kit = kit;
            _kitGain = kit != null ? (float)Math.Pow(10.0, ScoreMath.Clamp(kit.master, -12f, 12f) / 20.0) : 1f;
            _room.Clear();
        }

        /// <summary>The room of a piece: seconds until its tail is 60 dB down, size (1 = usual), darkness (0 to 0.25) and level (1 = usual).</summary>
        public void SetRoom(float seconds, float size, float dark, float level)
        {
            _room.Shape(seconds, size, dark);
            _roomShare = level;
            _roomNow = roomLevel * level;
        }

        public void SetSeed(ulong seed) { _rnd = (uint)(seed ^ (seed >> 32)) | 1u; }

        public void Plan(List<NoteEvent> notes)
        {
            for (int i = 0; i < notes.Count; i++)
            {
                if (_planN >= PlanMax) { Late++; continue; }
                var n = notes[i];
                long at = (long)Math.Round(n.start * _rate);
                if (at < _frame - _rate / 20) { Late++; continue; }          // more than 50 ms too late
                _plan[_planN] = n;
                _planAt[_planN++] = at;
                if (at < _planNext) _planNext = at;
            }
        }

        /// <summary>Takes back planned notes of these layers that start at <paramref name="from"/> or later.</summary>
        public void DropPlanned(int mask, double from)
        {
            if (mask == 0) return;
            long at = (long)Math.Round(from * _rate) - 1;
            _planNext = long.MaxValue;
            for (int i = 0; i < _planN; i++)
            {
                if ((_plan[i].group & mask) != 0 && _planAt[i] >= at)
                {
                    _planN--;
                    _plan[i] = _plan[_planN];
                    _planAt[i] = _planAt[_planN];
                    i--;
                    continue;
                }
                if (_planAt[i] < _planNext) _planNext = _planAt[i];
            }
        }

        /// <summary>Voices of these layers that sound at that moment are let go there, 80 ms.</summary>
        public void LetGo(int mask, double at)
        {
            if (mask == 0) return;
            if (_lettingN == _letting.Length) _lettingN--;
            _letting[_lettingN++] = new Letting { mask = mask, at = (long)Math.Round(at * _rate) };
        }

        /// <summary>The mix of a bar. A small change glides over the bar, a large one (more than a quarter) comes at once at the bar line.</summary>
        public void BarMix(in ScoreMix mix, double at, double seconds)
        {
            SetAll(mix, _mixPend);
            _pendAt = (long)Math.Round(at * _rate);
            _pendEnd = _pendAt + Math.Max(Chunk, (long)(seconds * _rate * 0.95));
        }

        /// <summary>A mix that comes at once and lasts until <paramref name="until"/>.</summary>
        public void ReactMix(in ScoreMix mix, double until)
        {
            SetAll(mix, _mixReact);
            _reactUntil = (long)Math.Round(until * _rate);
        }

        /// <summary>Fades the whole piece, 0 to 1, in a straight line of sound power.</summary>
        public void Fade(float to, float seconds)
        {
            _fadeTo = ScoreMath.Clamp01(to);
            _fadeStep = seconds <= 0.001f ? 1f : Chunk / (seconds * _rate);
        }

        public float FadeNow => _fade;

        /// <summary>Writes stereo frames (left, right, left, ...); any number of them.</summary>
        public void Render(float* dst, int frames)
        {
            while (frames > 0)
            {
                if (_outAt >= Chunk) { RenderChunk(); _outAt = 0; }
                int n = Math.Min(frames, Chunk - _outAt);
                float* s = _out + _outAt * 2;
                for (int i = 0; i < n * 2; i++) dst[i] = s[i];
                dst += n * 2;
                frames -= n;
                _outAt += n;
            }
        }

        // ------------------------------------------------------------------------------------------------ voices

        private float Random01()
        {
            uint x = _rnd;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            _rnd = x;
            return (x >> 8) * (1f / 16777216f);
        }

        /// <summary>The recording for this note and velocity: the nearest root, then any round robin but the last one.</summary>
        private ScoreZone Pick(ScoreInstrument ins, float midi, float vel)
        {
            var zones = ins.zones;
            if (zones.Length == 1) return zones[0];
            float bestNote = float.MaxValue, bestVel = float.MaxValue;
            for (int i = 0; i < zones.Length; i++)
            {
                var z = zones[i];
                float d = midi < z.lo - 0.5f ? z.lo - midi : midi > z.hi + 0.5f ? midi - z.hi : 0f;
                float e = vel < z.velLo ? z.velLo - vel : vel > z.velHi ? vel - z.velHi : 0f;
                if (d < bestNote || (d == bestNote && e < bestVel)) { bestNote = d; bestVel = e; }
            }
            ScoreZone pick = null;
            int n = 0;
            for (int i = 0; i < zones.Length; i++)
            {
                var z = zones[i];
                float d = midi < z.lo - 0.5f ? z.lo - midi : midi > z.hi + 0.5f ? midi - z.hi : 0f;
                float e = vel < z.velLo ? z.velLo - vel : vel > z.velHi ? vel - z.velHi : 0f;
                if (d != bestNote || e != bestVel) continue;
                if (z == ins.lastZone) { if (pick == null) pick = z; continue; }
                n++;
                if (n == 1 || Random01() * n < 1f) pick = z;
            }
            ins.lastZone = pick;
            return pick;
        }

        private float LoudnessOf(Voice* v)
        {
            float level = v->level[(int)(v->pos >> 32) / ScoreSample.LevelFrames] * (1f / 255f);
            float env = v->age < v->attackN ? Math.Max(v->env, 0.6f) : v->env;
            return level * env * v->gain * (v->bus == (int)ScoreBus.Bass || v->bus == (int)ScoreBus.Drums ? 1.6f : 1f);
        }

        private void Kill(Voice* v, int frames)
        {
            if (v->killAt != int.MaxValue)
            {
                if (v->killAt + v->killN <= v->age + frames) return;     // it is gone sooner anyway
                // a fade that is already running goes on from where it is, only faster
                int left = v->killAt + v->killN - v->age;
                if (v->age >= v->killAt)
                {
                    double x = (v->age - v->killAt) / (double)v->killN;
                    v->killN = Math.Max(1, (int)(frames / Math.Max(0.05, 1.0 - x)));
                    v->killAt = v->age - (int)(x * v->killN);
                    return;
                }
                if (left <= frames) return;
            }
            v->killAt = v->age;
            v->killN = Math.Max(Chunk, frames);
        }

        private Voice* Slot()
        {
            int alive = 0;
            Voice* free = null, quiet = null, dying = null;
            float least = float.MaxValue, leastDying = float.MaxValue;
            for (int i = 0; i < Slots; i++)
            {
                Voice* v = _v + i;
                if (v->state == 0) { if (free == null) free = v; continue; }
                float loud = LoudnessOf(v);
                if (v->killAt != int.MaxValue) { if (loud < leastDying) { leastDying = loud; dying = v; } continue; }
                alive++;
                if (v->age > _rate / 16 && loud < least) { least = loud; quiet = v; }
            }
            if (alive >= voiceLimit && quiet != null) { Kill(quiet, _rate / 200); Stolen++; }
            if (free != null) return free;
            return dying != null ? dying : quiet != null ? quiet : _v;
        }

        private void Start(in NoteEvent e, int delay)
        {
            if (_kit == null || e.instrument < 0 || e.instrument >= _kit.instruments.Length) return;
            var ins = _kit.instruments[e.instrument];
            float vel = ScoreMath.Clamp01(e.velocity);
            if (vel <= 0.003f) return;
            var z = Pick(ins, e.midi, vel);
            if (z == null || z.sample == null) return;
            var s = z.sample;

            // a cymbal that is closed, a string that is struck again: the older one gives way
            int same = 0;
            Voice* oldest = null;
            for (int i = 0; i < Slots; i++)
            {
                Voice* o = _v + i;
                if (o->state == 0) continue;
                if (ins.choke != 0 && o->choke == ins.choke) { Kill(o, _rate / 125); continue; }
                if (o->instrument != e.instrument || o->midi != e.midi || o->killAt != int.MaxValue || o->relAt <= o->age) continue;
                if (ins.mode != ScoreMode.OneShot) continue;
                same++;
                if (oldest == null || o->born < oldest->born) oldest = o;
            }
            if (same >= 3) Kill(oldest, _rate / 10);

            Voice* v = Slot();
            v->state = 1;
            v->data = s.data;
            v->level = s.level;
            v->rest = s.rest;
            double ratio = s.rate / (double)_rate * Math.Pow(2.0, (e.midi - z.root) / 12.0);
            v->step = Math.Abs(ratio - 1.0) < 1e-6 ? One : (long)(ratio * One);
            v->pos = 0;
            v->channels = s.channels;
            v->end = z.loopEnd > 0 ? z.loopEnd : s.frames;
            v->loopLen = z.loopEnd > 0 ? z.loopEnd - z.loopStart : 0;
            v->delay = delay;
            v->age = 0;
            v->attackN = e.attack > 0.0005f ? Math.Max(1, (int)(e.attack * _rate)) : 0;
            bool held = ins.mode != ScoreMode.OneShot;
            int length = held ? Math.Max(Chunk, (int)(Math.Max(0.02f, e.length) * _rate)) : int.MaxValue / 2;
            v->relAt = length;
            v->relN = Math.Max(Chunk, (int)((e.release > 0f ? e.release : ins.release) * _rate));
            v->killAt = int.MaxValue;
            v->killN = Chunk;
            v->slideN = 0;
            if (e.slideTo > 0f && Math.Abs(e.slideTo - e.midi) > 0.01f && e.length > 0.01f)
            {
                double to = s.rate / (double)_rate * Math.Pow(2.0, (e.slideTo - z.root) / 12.0);
                v->slideN = Math.Max(Chunk, (int)(e.length * _rate));
                v->slideMul = Math.Pow(to / ratio, Chunk / (double)v->slideN);
                v->stepEnd = (long)(to * One);
            }
            float gain = (float)Math.Pow(vel, ins.velPower) * ins.gain * z.gain;
            float pan = ScoreMath.Clamp(e.pan, -1f, 1f);
            if (s.channels == 1)
            {
                double a = (pan + 1.0) * Math.PI / 4.0;
                v->gl = gain * (float)Math.Cos(a);
                v->gr = gain * (float)Math.Sin(a);
            }
            else
            {
                v->gl = pan > 0f ? gain * (float)Math.Cos(pan * Math.PI / 2.0) : gain;
                v->gr = pan < 0f ? gain * (float)Math.Cos(pan * Math.PI / 2.0) : gain;
            }
            v->gain = gain;
            float centre = s.channels == 1 ? 0.7071f : 0.5f;           // as loud as the sound is on one side
            v->room = gain * ins.room * centre;
            v->echo = gain * ins.echo * centre;
            v->env = v->attackN > 0 ? 0f : 1f;
            v->filter = 0;
            v->z1l = v->z2l = v->z1r = v->z2r = 0f;
            if (e.cutoff > 0f && e.cutoff < 0.985f)
            {
                v->low = Biquad.LowPass(CutoffHz(e.cutoff), 0.8, _rate);
                v->filter = 1;
            }
            v->bus = (int)ins.bus;
            v->choke = ins.choke;
            v->group = e.group;
            v->instrument = e.instrument;
            v->midi = e.midi;
            v->born = _frame + delay;
            if (ins.push > 0f) Push(ins.push * ScoreMath.Clamp01(0.4f + 0.75f * vel));
            onVoice?.Invoke(ins, e, z);
        }

        private float CutoffHz(float c) => Math.Min(0.45f * _rate, 20f * (float)Math.Pow(1000.0, c));

        private void Svf(float hz, float k, out float a1, out float a2, out float a3)
        {
            float g = (float)Math.Tan(Math.PI * Math.Min(hz, 0.45f * _rate) / _rate);
            a1 = 1f / (1f + g * (g + k));
            a2 = g * a1;
            a3 = g * a2;
        }

        private static float EnvAt(Voice* v, int age)
        {
            float g = 1f;
            if (age < v->attackN) g = (float)Math.Sin(Math.PI * 0.5 * age / v->attackN);
            if (age > v->relAt)
            {
                if (age >= v->relAt + v->relN) return 0f;
                g *= (float)Math.Cos(Math.PI * 0.5 * (age - v->relAt) / v->relN);
            }
            if (age > v->killAt)
            {
                if (age >= v->killAt + v->killN) return 0f;
                g *= (float)Math.Cos(Math.PI * 0.5 * (age - v->killAt) / v->killN);
            }
            return g;
        }

        private void RenderVoice(Voice* v)
        {
            int off = v->delay, m = Chunk - off;
            v->delay = 0;
            int age1 = v->age + m;
            float g0 = v->env, g1 = 1f;
            if (age1 < v->attackN || age1 > v->relAt || age1 > v->killAt) g1 = EnvAt(v, age1);

            if (v->slideN > 0)
            {
                if (v->age + Chunk >= v->slideN) { v->step = v->stepEnd; v->slideN = 0; }
                else if (v->age > 0) v->step = (long)(v->step * v->slideMul);
            }

            float* tl = _tL, tr = _tR;
            bool stereo = v->channels == 2, over = false;
            bool plain = v->step == One && (v->pos & 0xFFFFFFFF) == 0;
            for (int i = 0; i < off; i++) { tl[i] = 0f; tr[i] = 0f; }
            int made = off;
            while (made < Chunk)
            {
                int cnt = Chunk - made;
                long left = ((long)v->end << 32) - v->pos;
                if (left <= 0)
                {
                    if (v->loopLen > 0) { v->pos -= (long)v->loopLen << 32; continue; }
                    over = true;
                    for (int i = made; i < Chunk; i++) { tl[i] = 0f; tr[i] = 0f; }
                    break;
                }
                if (left < v->step * cnt) { long k = (left + v->step - 1) / v->step; if (k < cnt) cnt = (int)k; }
                int at = (int)(v->pos >> 32);
                if (plain)
                {
                    short* s = v->data + (long)at * v->channels;
                    if (stereo) for (int i = 0; i < cnt; i++) { tl[made + i] = s[i * 2]; tr[made + i] = s[i * 2 + 1]; }
                    else for (int i = 0; i < cnt; i++) tl[made + i] = s[i];
                }
                else if (stereo) Bend2(v->data, v->pos, v->step, tl + made, tr + made, cnt);
                else Bend(v->data, v->pos, v->step, tl + made, cnt);
                v->pos += v->step * cnt;
                made += cnt;
            }

            if (v->filter != 0)
            {
                Filter(tl, v->low, ref v->z1l, ref v->z2l);
                if (stereo) Filter(tr, v->low, ref v->z1r, ref v->z2r);
            }

            // samples come as whole numbers, bent ones 4096 times as large
            float unit = plain ? 1f / 32768f : 1f / 32768f / 4096f, gl = v->gl * unit, gr = v->gr * unit;
            Vector4* l = (Vector4*)(_busL + v->bus * Chunk), r = (Vector4*)(_busR + v->bus * Chunk), a = (Vector4*)tl, b = stereo ? (Vector4*)tr : (Vector4*)tl;
            float dg = 0f, g = 1f;
            if (g0 == 1f && g1 == 1f)
            {
                Vector4 vl = new Vector4(gl), vr = new Vector4(gr);
                for (int i = 0; i < Chunk / 4; i++) { l[i] += a[i] * vl; r[i] += b[i] * vr; }
            }
            else
            {
                dg = (g1 - g0) / m; g = g0 - off * dg;                  // the line meets g0 where the sound starts
                Vector4 e = new Vector4(g + dg, g + 2f * dg, g + 3f * dg, g + 4f * dg), de = new Vector4(4f * dg), vl = new Vector4(gl), vr = new Vector4(gr);
                for (int i = 0; i < Chunk / 4; i++) { l[i] += a[i] * e * vl; r[i] += b[i] * e * vr; e += de; }
            }
            float bus = _mixNow[v->bus] * unit;
            if (v->room * bus > 0f) Send(_send, tl, tr, stereo, v->room * bus, g, dg);
            if (v->echo * bus > 0f) Send(_echo, tl, tr, stereo, v->echo * bus, g, dg);
            v->env = g1;
            v->age = age1;
            // nothing audible is left of the recording (below -72 dB): out within 30 ms instead of a long run through silence
            if (v->loopLen == 0 && v->killAt == int.MaxValue && !over && v->rest[(int)(v->pos >> 32) / ScoreSample.LevelFrames] * Math.Max(v->gl, v->gr) < 32768f * 0.00025f)
                Kill(v, _rate * 3 / 100);
            if (over || age1 >= v->relAt + v->relN || (v->killAt != int.MaxValue && age1 >= v->killAt + v->killN) || age1 > int.MaxValue / 4) v->state = 0;
        }

        /// <summary>What a voice gives to the room or the echo: one channel, with the envelope of the voice.</summary>
        private static void Send(float* to, float* left, float* right, bool stereo, float k, float g, float dg)
        {
            Vector4* o = (Vector4*)to, a = (Vector4*)left, b = (Vector4*)right;
            Vector4 e = new Vector4(g + dg, g + 2f * dg, g + 3f * dg, g + 4f * dg) * k, de = new Vector4(4f * dg * k);
            if (stereo) for (int i = 0; i < Chunk / 4; i++) { o[i] += (a[i] + b[i]) * e; e += de; }
            else for (int i = 0; i < Chunk / 4; i++) { o[i] += a[i] * e; e += de; }
        }

        /// <summary>Another pitch: a curve through four samples, in whole numbers with 14 bits of place; the result is 4096 times as large.</summary>
        private static void Bend(short* d, long pos, long step, float* t, int n)
        {
            for (int i = 0; i < n; i++)
            {
                short* s = d + (int)(pos >> 32);
                int f = (int)((uint)pos >> 18);
                int y0 = s[-1], y1 = s[0], y2 = s[1], y3 = s[2];
                long a = ((long)(y3 - y0 + 3 * (y1 - y2)) * f >> 14) + (2 * y0 - 5 * y1 + 4 * y2 - y3);
                a = (a * f >> 14) + (y2 - y0);
                t[i] = (y1 << 12) + (int)(a * f >> 3);
                pos += step;
            }
        }

        private static void Bend2(short* d, long pos, long step, float* tl, float* tr, int n)
        {
            for (int i = 0; i < n; i++)
            {
                short* s = d + (long)(int)(pos >> 32) * 2;
                int f = (int)((uint)pos >> 18);
                int y0 = s[-2], y1 = s[0], y2 = s[2], y3 = s[4];
                long a = ((long)(y3 - y0 + 3 * (y1 - y2)) * f >> 14) + (2 * y0 - 5 * y1 + 4 * y2 - y3);
                a = (a * f >> 14) + (y2 - y0);
                tl[i] = (y1 << 12) + (int)(a * f >> 3);
                y0 = s[-1]; y1 = s[1]; y2 = s[3]; y3 = s[5];
                a = ((long)(y3 - y0 + 3 * (y1 - y2)) * f >> 14) + (2 * y0 - 5 * y1 + 4 * y2 - y3);
                a = (a * f >> 14) + (y2 - y0);
                tr[i] = (y1 << 12) + (int)(a * f >> 3);
                pos += step;
            }
        }

        internal static void Filter(float* t, in Biquad q, ref float z1, ref float z2)
        {
            float b0 = q.b0, b1 = q.b1, b2 = q.b2, a1 = q.a1, a2 = q.a2, s1 = z1, s2 = z2;
            for (int i = 0; i < Chunk; i++)
            {
                float x = t[i] + 1e-12f, y = b0 * x + s1;           // the tiny constant keeps the memory of the filter out of the slow range of floats
                s1 = b1 * x - a1 * y + s2;
                s2 = b2 * x - a2 * y;
                t[i] = y;
            }
            z1 = s1; z2 = s2;
        }

        // ------------------------------------------------------------------------------------------------ one chunk

        private void StartDue(long to)
        {
            // in the order of their start, so that a closed hat ends the open one before it and not the other way round
            while (_planNext < to)
            {
                int n = 0;
                long next = long.MaxValue;
                for (int i = 0; i < _planN; i++)
                {
                    if (_planAt[i] < to) { if (n < _due.Length) _due[n++] = i; }
                    else if (_planAt[i] < next) next = _planAt[i];
                }
                for (int k = 0; k < n; k++)
                {
                    int best = k;
                    for (int j = k + 1; j < n; j++) if (_planAt[_due[j]] < _planAt[_due[best]]) best = j;
                    int d = _due[best]; _due[best] = _due[k]; _due[k] = d;
                    Start(_plan[d], (int)Math.Max(0, Math.Min(Chunk - 1, _planAt[d] - _frame)));
                    _planAt[d] = long.MinValue;
                }
                int w = 0;
                for (int i = 0; i < _planN; i++)
                {
                    if (_planAt[i] == long.MinValue) continue;
                    if (w != i) { _plan[w] = _plan[i]; _planAt[w] = _planAt[i]; }
                    w++;
                }
                _planN = w;
                _planNext = next;
                if (n == _due.Length) { _planNext = long.MaxValue; for (int i = 0; i < _planN; i++) if (_planAt[i] < _planNext) _planNext = _planAt[i]; }
            }
        }

        private void LetGoDue()
        {
            for (int k = 0; k < _lettingN; k++)
            {
                if (_letting[k].at >= _frame + Chunk) continue;
                int mask = _letting[k].mask;
                for (int i = 0; i < Slots; i++)
                {
                    Voice* v = _v + i;
                    if (v->state != 0 && (v->group & mask) != 0) Kill(v, _rate * 8 / 100);
                }
                _letting[k] = _letting[--_lettingN];
                k--;
            }
        }

        private void RenderChunk()
        {
            LetGoDue();                          // before the new notes start: they belong to what comes after
            StartDue(_frame + Chunk);
            Vector4* clear = (Vector4*)_busL;                    // left and right of all buses and the two sends lie one after the other
            for (int i = 0; i < Chunk * (Buses * 2 + 2) / 4; i++) clear[i] = Vector4.Zero;
            int alive = 0;
            for (int i = 0; i < Slots; i++)
                if (_v[i].state != 0) { RenderVoice(_v + i); alive++; }
            ActiveVoices = alive;
            TickMix();
            Sum();
            Limit();
            _frame += Chunk;
        }

        private static void SetAll(in ScoreMix m, float[] to)
        {
            to[0] = m.drums; to[1] = m.bass; to[2] = m.harmony; to[3] = m.lead; to[4] = m.fx;
            to[5] = m.cutoff; to[6] = m.sideChain; to[7] = m.width;
        }

        private void TickMix()
        {
            if (_pendAt <= _frame + Chunk)
            {
                for (int i = 0; i < MixN; i++)
                {
                    float here = MixOfBar(i, _frame);
                    _mixFrom[i] = Math.Abs(_mixPend[i] - here) > 0.25f ? _mixPend[i] : here;
                }
                Array.Copy(_mixPend, _mixTo, MixN);
                _mixT0 = _pendAt; _mixT1 = _pendEnd;
                _pendAt = long.MaxValue;
            }
            bool react = _frame < _reactUntil;
            float soft = _mixSoft;
            for (int i = 0; i < MixN; i++)
            {
                float to = react ? _mixReact[i] : MixOfBar(i, _frame);
                if (i < Buses && (busMask >> i & 1) == 0) to = 0f;
                _mixNow[i] += (to - _mixNow[i]) * soft;
            }

            // side chain: down within 3 ms, held for 20 ms, open again within less than half a beat
            _pushAge += Chunk;
            float goal = _pushAge < _pushHold ? _pushTo : 0f;
            if (goal > _push) _push = Math.Min(goal, _push + _pushStep);
            else if (_pushAge >= _pushHold)
            {
                float x = (_pushAge - _pushHold) / (float)_pushFall;
                _push = x >= 1f ? 0f : Math.Min(_push, _pushTo * (0.5f + 0.5f * (float)Math.Cos(Math.PI * x)));
            }

            _roomNow += (roomLevel * _roomShare - _roomNow) * _roomSoft;
            _room.EchoTime(beatSeconds * 0.75);

            if (_fade != _fadeTo) _fade = ScoreMath.MoveTowards(_fade, _fadeTo, _fadeStep);
        }

        private float MixOfBar(int i, long frame)
        {
            if (frame >= _mixT1) return _mixTo[i];
            if (frame <= _mixT0) return _mixFrom[i];
            return _mixFrom[i] + (_mixTo[i] - _mixFrom[i]) * ((frame - _mixT0) / (float)(_mixT1 - _mixT0));
        }

        private void Push(float amount)
        {
            _pushTo = Math.Max(amount, _pushAge < _pushHold ? _pushTo : 0f);
            _pushAge = 0;
            _pushHold = _rate / 50;
            _pushFall = (int)(ScoreMath.Clamp((float)beatSeconds * 0.42f, 0.12f, 0.26f) * _rate);
            _pushStep = _pushTo * Chunk / (0.003f * _rate);
        }

        /// <summary>Bends towards +-1 like the inverse of a tangent does: straight below about 0.3.</summary>
        private static void Clip(float* t, float g0, float g1, float drive, float after)
        {
            float dg = (g1 - g0) / Chunk;
            Vector4 g = new Vector4(g0 + dg, g0 + 2f * dg, g0 + 3f * dg, g0 + 4f * dg) * drive, d4 = new Vector4(4f * dg * drive);
            Vector4 c27 = new Vector4(27f), c9 = new Vector4(9f), hi = new Vector4(3f), lo = new Vector4(-3f), k = new Vector4(after);
            Vector4* v = (Vector4*)t;
            for (int i = 0; i < Chunk / 4; i++)
            {
                Vector4 x = Vector4.Min(hi, Vector4.Max(lo, v[i] * g)), a = x * x;
                v[i] = x * (c27 + a) / (c27 + a * c9) * k;
                g += d4;
            }
        }

        private static void Add(float* to, float* from, float g0, float g1)
        {
            float dg = (g1 - g0) / Chunk;
            Vector4 g = new Vector4(g0 + dg, g0 + 2f * dg, g0 + 3f * dg, g0 + 4f * dg), d4 = new Vector4(4f * dg);
            Vector4* a = (Vector4*)to, b = (Vector4*)from;
            for (int i = 0; i < Chunk / 4; i++) { a[i] += b[i] * g; g += d4; }
        }

        private void Sum()
        {
            const float inv = 1f / Chunk;
            float sc = _mixNow[6] * _push * 0.92f;

            // drums and bass: only a soft ceiling. The others are added to the bass; all but the drums share one low pass
            float* ol = _busL, or = _busR, ml = _busL + Chunk, mr = _busR + Chunk;
            float to = _mixNow[0];
            Clip(ol, _bus0, to, 1.15f, 0.92f); Clip(or, _bus0, to, 1.15f, 0.92f); _bus0 = to;
            to = _mixNow[1] * (1f - sc);
            Clip(ml, _bus1, to, 1.25f, 0.85f); Clip(mr, _bus1, to, 1.25f, 0.85f); _bus1 = to;
            to = _mixNow[2] * (1f - 0.85f * sc);
            Add(ml, _busL + 2 * Chunk, _bus2, to); Add(mr, _busR + 2 * Chunk, _bus2, to); _bus2 = to;
            to = _mixNow[3] * (1f - 0.45f * sc);
            Add(ml, _busL + 3 * Chunk, _bus3, to); Add(mr, _busR + 3 * Chunk, _bus3, to); _bus3 = to;
            to = _mixNow[4] * (1f - 0.55f * sc);
            Add(ml, _busL + 4 * Chunk, _bus4, to); Add(mr, _busR + 4 * Chunk, _bus4, to); _bus4 = to;
            float room = _roomNow * (1f - 0.6f * sc), echo = (0.4f + 0.6f * _roomNow) * (1f - 0.4f * sc);
            _room.Run(_send, _echo, ml, mr, _roomGain, room, _echoGain, echo); _roomGain = room; _echoGain = echo;

            float c = _mixNow[5];
            float wet = ScoreMath.Clamp01((0.995f - c) / 0.05f);
            if (wet > 0f || _lpWet > 0f)
            {
                if (c != _lpAt) { Svf(CutoffHz(Math.Min(c, 0.99f)), 1.3f, out _lpA1, out _lpA2, out _lpA3); _lpAt = c; }
                float w = _lpWet, dw = (wet - _lpWet) * inv;
                float a1 = _lpA1, a2 = _lpA2, a3 = _lpA3, l1 = _lpL1, l2 = _lpL2, r1 = _lpR1, r2 = _lpR2;
                for (int i = 0; i < Chunk; i++)
                {
                    w += dw;
                    float x = ml[i], v3 = x + 1e-18f - l2, v1 = a1 * l1 + a2 * v3, v2 = l2 + a2 * l1 + a3 * v3;
                    float y = mr[i], u3 = y + 1e-18f - r2, u1 = a1 * r1 + a2 * u3, u2 = r2 + a2 * r1 + a3 * u3;
                    l1 = 2f * v1 - l1; l2 = 2f * v2 - l2;
                    r1 = 2f * u1 - r1; r2 = 2f * u2 - r2;
                    ml[i] = x + (v2 - x) * w;
                    mr[i] = y + (u2 - y) * w;
                }
                _lpL1 = l1; _lpL2 = l2; _lpR1 = r1; _lpR2 = r2;
                _lpWet = wet;
            }

            // the sum as middle and sides: nothing below 24 Hz, the lows in the middle, the width of the composer, and the shallow hole for steps and
            // shots
            if (presenceDb != _bellFor) { _bell = Biquad.Bell(2800.0, 0.75, presenceDb, _rate); _bellFor = presenceDb; }
            {
                float w = _width, w1 = _mixNow[7], dw = (w1 - w) * inv;
                Biquad p = _midCut, q = _sideCut, e = _bell;
                float m1 = _m1, m2 = _m2, s1 = _s1, s2 = _s2, mb1 = _mb1, mb2 = _mb2, sb1 = _sb1, sb2 = _sb2;
                float* gl = _oL, gr = _oR;
                for (int i = 0; i < Chunk; i++)
                {
                    float x = ol[i] + ml[i], y = or[i] + mr[i];
                    float m = (x + y) * 0.5f + 1e-18f, s = (x - y) * 0.5f + 1e-18f;
                    float a = p.b0 * m + m1, b = q.b0 * s + s1;
                    m1 = p.b1 * m - p.a1 * a + m2; m2 = p.b2 * m - p.a2 * a;
                    s1 = q.b1 * s - q.a1 * b + s2; s2 = q.b2 * s - q.a2 * b;
                    w += dw;
                    float mm = e.b0 * a + mb1, ss = e.b0 * b + sb1;
                    mb1 = e.b1 * a - e.a1 * mm + mb2; mb2 = e.b2 * a - e.a2 * mm;
                    sb1 = e.b1 * b - e.a1 * ss + sb2; sb2 = e.b2 * b - e.a2 * ss;
                    ss *= w;
                    gl[i] = mm + ss; gr[i] = mm - ss;
                }
                _m1 = m1; _m2 = m2; _s1 = s1; _s2 = s2; _mb1 = mb1; _mb2 = mb2; _sb1 = sb1; _sb2 = sb2;
                _width = w1;
            }

            // slow compression of the whole bus: 30 ms down, 220 ms up, two to one, hears little of the lowest octave
            {
                float hp = _glueHp, hx = _glueHpX, sum = 0f, mg = masterGain * _kitGain;
                float* gl = _oL, gr = _oR;
                for (int i = 0; i < Chunk; i += 2)
                {
                    float x = (gl[i] + gr[i]) * mg;
                    hp = x - hx + 0.975f * hp; hx = x;
                    sum += hp * hp;
                }
                _glueHp = hp + 1e-18f; _glueHpX = hx;
                float power = sum * (2f * 0.25f / Chunk);
                float co = power > _glueEnv ? _glueDown : _glueUp;
                _glueEnv += (power - _glueEnv) * co;
                float db = 10f * (float)Math.Log10(_glueEnv + 1e-12f), over = db + 17f, cut;
                const float knee = 6f;
                if (over <= -knee * 0.5f) cut = 0f;
                else if (over < knee * 0.5f) { float t = over + knee * 0.5f; cut = 0.5f * t * t / (2f * knee); }
                else cut = 0.5f * over;
                cut = Math.Min(cut, 6f);
                GlueDb = -cut;
                float g1 = mg * (float)Math.Pow(10.0, -cut / 20.0) * (float)Math.Sin(Math.PI * 0.5 * _fade);
                Clip(gl, _glueGain, g1, 0.8f, 1.25f); Clip(gr, _glueGain, g1, 0.8f, 1.25f);
                _glueGain = g1;
            }
        }

        // ------------------------------------------------------------------------------------------------ limiter

        private void BuildFir()
        {
            // the points a quarter, a half and three quarters of the way between two samples, 12 taps each
            for (int p = 0; p < 3; p++)
            {
                double at = (p + 1) / 4.0, sum = 0.0;
                for (int t = 0; t < 12; t++)
                {
                    double x = t - 5 - at;
                    double w = 0.5 + 0.5 * Math.Cos(Math.PI * x / 6.5);
                    double s = Math.Abs(x) < 1e-9 ? 1.0 : Math.Sin(Math.PI * x) / (Math.PI * x);
                    _fir[p * 12 + t] = (float)(s * w);
                    sum += s * w;
                }
                for (int t = 0; t < 12; t++) _fir[p * 12 + t] /= (float)sum;
            }
        }

        /// <summary>Largest value between the samples of a run that starts 11 samples after <paramref name="s"/>.</summary>
        private float BetweenPeak(float* s, int n)
        {
            float peak = 0f;
            for (int p = 0; p < 3; p++)
            {
                float* h = _fir + p * 12;
                for (int i = 0; i < n; i++)
                {
                    float* x = s + i;
                    float y = x[0] * h[0] + x[1] * h[1] + x[2] * h[2] + x[3] * h[3] + x[4] * h[4] + x[5] * h[5]
                            + x[6] * h[6] + x[7] * h[7] + x[8] * h[8] + x[9] * h[9] + x[10] * h[10] + x[11] * h[11];
                    if (y < 0f) y = -y;
                    if (y > peak) peak = y;
                }
            }
            return peak;
        }

        private void Limit()
        {
            float ceiling = (float)Math.Pow(10.0, ceilingDb / 20.0);
            const int ring = LimAhead + 1;
            float up = _limUp;
            float peakOut = 0f, least = 1f;
            for (int b = 0; b < Chunk / LimBlock; b++)
            {
                Vector4* il = (Vector4*)(_oL + b * LimBlock), ir = (Vector4*)(_oR + b * LimBlock);
                Vector4 top = Vector4.Zero;
                for (int i = 0; i < LimBlock / 4; i++) top = Vector4.Max(top, Vector4.Max(Vector4.Abs(il[i]), Vector4.Abs(ir[i])));
                float peak = Math.Max(Math.Max(top.X, top.Y), Math.Max(top.Z, top.W));

                // the last 12 frames, then the new block: the points between the samples come 6 samples late, so they count for two blocks
                Vector4* hl = (Vector4*)_histL, hr = (Vector4*)_histR;
                for (int i = 0; i < 3; i++) { hl[i] = hl[i + LimBlock / 4]; hr[i] = hr[i + LimBlock / 4]; }
                for (int i = 0; i < LimBlock / 4; i++) { hl[3 + i] = il[i]; hr[3 + i] = ir[i]; }
                float between = 0f;
                if (peak > ceiling * 0.6f || _lastPeak > ceiling * 0.6f) between = Math.Max(BetweenPeak(_histL + 1, LimBlock), BetweenPeak(_histR + 1, LimBlock));
                _lastPeak = peak;
                float need = Math.Max(peak, between);
                need = need > ceiling ? ceiling / need : 1f;
                int oldest = _needAt, last = oldest == 0 ? ring - 1 : oldest - 1;
                if (between > ceiling) _need[last] = Math.Min(_need[last], ceiling / between);

                // the oldest block goes out, the new one takes its place
                float g0 = _limGain, g1 = g0 + (1f - g0) * up, own = _need[oldest];
                _need[oldest] = need;
                if (own < g1) g1 = own;
                for (int j = 1; j <= ring; j++)                          // the last one is the block that has just come in
                {
                    int at = oldest + j; if (at >= ring) at -= ring;
                    float t = _need[at];
                    if (t >= g0 && t >= g1) continue;
                    float reach = j == 1 ? t : g0 + (t - g0) / j;
                    if (reach < g1) g1 = reach;
                }
                float dg = (g1 - g0) * (1f / LimBlock);
                Vector4 g = new Vector4(g0 + dg, g0 + 2f * dg, g0 + 3f * dg, g0 + 4f * dg), d4 = new Vector4(4f * dg);
                Vector4* dl = (Vector4*)(_dl + oldest * LimBlock), dr = (Vector4*)(_dr + oldest * LimBlock), t4 = (Vector4*)_tL;
                top = Vector4.Zero;
                for (int i = 0; i < LimBlock / 4; i++)
                {
                    Vector4 x = dl[i] * g, y = dr[i] * g;
                    dl[i] = il[i]; dr[i] = ir[i];
                    t4[i] = x; t4[i + LimBlock / 4] = y;
                    top = Vector4.Max(top, Vector4.Max(Vector4.Abs(x), Vector4.Abs(y)));
                    g += d4;
                }
                float* o = _out + b * LimBlock * 2, t0 = _tL, t1 = _tL + LimBlock;
                for (int i = 0; i < LimBlock; i++) { o[i * 2] = t0[i]; o[i * 2 + 1] = t1[i]; }
                peakOut = Math.Max(peakOut, Math.Max(Math.Max(top.X, top.Y), Math.Max(top.Z, top.W)));
                if (g1 < least) least = g1;
                _limGain = g1;
                if (++_needAt >= ring) _needAt = 0;
            }
            PeakOut = peakOut;
            LimiterDb = 20f * (float)Math.Log10(least);
        }
    }

    /// <summary>
    /// What the game does to the finished mix, on the audio thread: volume, giving way to shots and steps, the muffled sound of a death, a killcam and the
    /// pause menu. The values are set from the main thread at any time and reached smoothly.
    /// </summary>
    public sealed unsafe class ScorePost
    {
        /// <summary>Volume, 0 to 1 (the setting of the player times everything that lowers the music).</summary>
        public volatile float gain = 0f;
        /// <summary>0 = open, 1 = as through a wall (about 350 Hz).</summary>
        public volatile float muffle = 0f;
        /// <summary>0 = nothing, 1 = 12 dB less around 2.7 kHz (6 dB at 1.4 and 5.3 kHz), where steps and gunfire live.</summary>
        public volatile float clear = 0f;

        private readonly int _rate;
        private float _gain, _muffle, _clear, _wet;
        private float _a1 = 1f, _a2, _a3, _l1, _l2, _r1, _r2, _for = -1f;
        private readonly float _p1, _p2, _p3, _pm;
        private float _pl1, _pl2, _pr1, _pr2;
        public float GainNow => _gain;

        public ScorePost(int rate)
        {
            _rate = rate;
            float a = (float)Math.Pow(10.0, -12.0 / 40.0), g = (float)Math.Tan(Math.PI * 2700.0 / rate), k = 1f / (0.6f * a);
            _p1 = 1f / (1f + g * (g + k)); _p2 = g * _p1; _p3 = g * _p2;
            _pm = k * (a * a - 1f);
        }

        /// <summary>Works on stereo frames in place.</summary>
        public void Process(float* io, int frames)
        {
            while (frames > 0)
            {
                int n = Math.Min(frames, 64);
                float dt = n / (float)_rate;
                float g0 = _gain, to = gain;
                // down within about 30 ms, up within about a quarter of a second
                _gain += (to - _gain) * (1f - (float)Math.Exp(-dt / (to < _gain ? 0.012f : 0.11f)));
                if (Math.Abs(to - _gain) < 1e-5f) _gain = to;
                float c0 = _clear;
                _clear += (clear - _clear) * (1f - (float)Math.Exp(-dt / (clear > _clear ? 0.02f : 0.25f)));
                if (_clear < 1e-4f && clear <= 0f) _clear = 0f;
                _muffle += (muffle - _muffle) * (1f - (float)Math.Exp(-dt / 0.12f));
                if (_muffle < 1e-3f && muffle <= 0f) _muffle = 0f;
                float w0 = _wet;
                _wet = ScoreMath.Clamp01(_muffle * 8f);
                float dg = (_gain - g0) / n, dc = (_clear - c0) / n, dw = (_wet - w0) / n;

                if (_clear > 0f || c0 > 0f)
                {
                    float p1 = _p1, p2 = _p2, p3 = _p3, l1 = _pl1, l2 = _pl2, r1 = _pr1, r2 = _pr2, c = c0;
                    for (int i = 0; i < n; i++)
                    {
                        c += dc;
                        float x = io[i * 2], v3 = x + 1e-18f - l2, v1 = p1 * l1 + p2 * v3, v2 = l2 + p2 * l1 + p3 * v3;
                        l1 = 2f * v1 - l1; l2 = 2f * v2 - l2;
                        io[i * 2] = x + _pm * v1 * c;
                        x = io[i * 2 + 1]; v3 = x + 1e-18f - r2; v1 = p1 * r1 + p2 * v3; v2 = r2 + p2 * r1 + p3 * v3;
                        r1 = 2f * v1 - r1; r2 = 2f * v2 - r2;
                        io[i * 2 + 1] = x + _pm * v1 * c;
                    }
                    _pl1 = l1; _pl2 = l2; _pr1 = r1; _pr2 = r2;
                }
                if (_wet > 0f || w0 > 0f)
                {
                    if (Math.Abs(_muffle - _for) > 0.002f)
                    {
                        float hz = 16000f * (float)Math.Pow(350.0 / 16000.0, _muffle);
                        float g = (float)Math.Tan(Math.PI * Math.Min(hz, 0.45f * _rate) / _rate);
                        _a1 = 1f / (1f + g * (g + 1.35f)); _a2 = g * _a1; _a3 = g * _a2;
                        _for = _muffle;
                    }
                    float a1 = _a1, a2 = _a2, a3 = _a3, l1 = _l1, l2 = _l2, r1 = _r1, r2 = _r2, w = w0;
                    for (int i = 0; i < n; i++)
                    {
                        w += dw;
                        float x = io[i * 2], v3 = x + 1e-18f - l2, v1 = a1 * l1 + a2 * v3, v2 = l2 + a2 * l1 + a3 * v3;
                        l1 = 2f * v1 - l1; l2 = 2f * v2 - l2;
                        io[i * 2] = x + (v2 - x) * w;
                        x = io[i * 2 + 1]; v3 = x + 1e-18f - r2; v1 = a1 * r1 + a2 * v3; v2 = r2 + a2 * r1 + a3 * v3;
                        r1 = 2f * v1 - r1; r2 = 2f * v2 - r2;
                        io[i * 2 + 1] = x + (v2 - x) * w;
                    }
                    _l1 = l1; _l2 = l2; _r1 = r1; _r2 = r2;
                }
                float gg = g0;
                for (int i = 0; i < n; i++) { gg += dg; io[i * 2] *= gg; io[i * 2 + 1] *= gg; }
                io += n * 2;
                frames -= n;
            }
        }
    }
}
