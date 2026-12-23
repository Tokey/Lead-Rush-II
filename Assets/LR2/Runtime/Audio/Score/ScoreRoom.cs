using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace LR2.Score
{
    /// <summary>
    /// The space around the instruments: one room for all of them, and an echo in time with the beat. The recordings are dry and mostly mono, so the
    /// width and the depth of the music come from here. The room: a high pass, a gentle low pass, all pass filters that make the sound dense, and eight
    /// delay lines (24 to 59 ms) whose ends are mixed and fed back; two of the lines wander by a few samples, so that a long tail does not ring. The echo
    /// goes left and right by turns, a dotted eighth apart and darker every time; some of it goes into the room as well.
    /// Chunks of 64 frames; every delay is longer than that, so each step is done for four samples at once: about 1.5 ms per second of sound
    /// in the Mono of the player.
    /// </summary>
    internal sealed unsafe class ScoreRoom : IDisposable
    {
        private const int N = ScoreMixer.Chunk, V = N / 4, Lines = 8, Passes = 8, Mirror = 2 * N;
        private const float Tiny = 1e-18f;                                  // keeps the dying sound out of the slow range of floats

        // samples at 48 kHz, all of them prime
        private static readonly int[] s_line = { 1153, 1327, 1559, 1777, 2003, 2269, 2539, 2851 };
        private static readonly int[] s_pass = { 131, 193, 283, 419, 563, 307, 397, 523 };       // two for both sides, then three left, three right
        private static readonly float[] s_passGain = { 0.66f, 0.63f, 0.58f, 0.52f, 0.45f, 0.58f, 0.52f, 0.45f };

        private readonly int _rate, _lineLen, _passLen, _echoLen;
        private IntPtr _mem;
        private readonly float* _line, _pass, _echo;                         // rings; the first two chunks of each are repeated after its end
        private readonly float* _t, _sum, _pre, _inL, _inR, _el, _er;
        private readonly long _floats;
        private readonly float* _all;

        private readonly int[] _delay = new int[Lines], _passDelay = new int[Passes];
        private readonly float[] _gain = new float[Lines];
        private float _damp = 0.16f, _norm = 1f;
        private int _w;                                                     // frames written, a multiple of 64
        private double _phaseA, _phaseB;
        private readonly double _turnA, _turnB;
        private readonly float _walk;
        private readonly ScoreMixer.Biquad _low;
        private float _z1, _z2;
        private int _echoD = 18000, _echoOld = 18000, _echoFade;

        public ScoreRoom(int rate)
        {
            _rate = rate;
            double k = rate / 48000.0;
            _lineLen = Power((int)(2851 * 1.25 * k) + 3 * N);
            _passLen = Power((int)(563 * 1.25 * k) + 2 * N);
            _echoLen = Power((int)(0.65 * rate) + 2 * N);
            _floats = Lines * (long)(_lineLen + Mirror) + Passes * (long)(_passLen + Mirror) + 2L * (_echoLen + Mirror) + N * (Lines + 5) + N * 2;
            _mem = Marshal.AllocHGlobal((IntPtr)(_floats * sizeof(float) + 64));
            float* f = (float*)(((long)_mem + 63) & ~63L);
            _all = f;
            _line = f; f += Lines * (_lineLen + Mirror);
            _pass = f; f += Passes * (_passLen + Mirror);
            _echo = f; f += 2 * (_echoLen + Mirror);
            _t = f; f += N * Lines;
            _sum = f; f += N;
            _inL = f; f += N;
            _inR = f; f += N;
            _el = f; f += N;
            _er = f; f += N;
            _pre = f;                                                       // 4 of the chunk before, then this chunk
            _low = ScoreMixer.Biquad.HighPass(260.0, 0.7071, rate);
            _turnA = 2.0 * Math.PI * 0.43 / rate;
            _turnB = 2.0 * Math.PI * 0.61 / rate;
            _walk = (float)(9.0 * k);
            Shape(1.6f, 1f, 0.16f);
        }

        public void Dispose()
        {
            if (_mem != IntPtr.Zero) Marshal.FreeHGlobal(_mem);
            _mem = IntPtr.Zero;
            GC.SuppressFinalize(this);
        }

        ~ScoreRoom() { if (_mem != IntPtr.Zero) Marshal.FreeHGlobal(_mem); }

        private static int Power(int least) { int n = 256; while (n < least) n *= 2; return n; }

        /// <summary>Seconds until the tail is 60 dB down, size (0.7 to 1.25 of the usual length of the lines), and how much every round takes from the
        /// highs (0 to 0.25). The room is empty afterwards.</summary>
        public void Shape(float seconds, float size, float damp)
        {
            size = ScoreMath.Clamp(size, 0.7f, 1.25f);
            seconds = ScoreMath.Clamp(seconds, 0.2f, 8f);
            _damp = ScoreMath.Clamp(damp, 0f, 0.25f);
            double k = _rate / 48000.0 * size, lost = 0.0;
            for (int i = 0; i < Lines; i++)
            {
                _delay[i] = Math.Max(N + 32, (int)(s_line[i] * k));
                _gain[i] = (float)Math.Pow(10.0, -3.0 * _delay[i] / (seconds * _rate));
                lost += 1.0 - _gain[i] * _gain[i];
            }
            for (int i = 0; i < Passes; i++) _passDelay[i] = Math.Max(N, (int)(s_pass[i] * k));
            _norm = (float)Math.Sqrt(lost / Lines);                         // a long tail is not a loud one
            Clear();
        }

        public void Clear()
        {
            for (long i = 0; i < _floats; i++) _all[i] = 0f;
            _z1 = _z2 = 0f;
            _w = 0;
            _echoFade = 0;
        }

        /// <summary>Seconds between two repeats. The sound slides over to a new time within a tenth of a second.</summary>
        public void EchoTime(double seconds)
        {
            int d = Math.Min(_echoLen - 2 * N, Math.Max(2 * N, (int)(seconds * _rate)));
            if (d == _echoD || _echoFade > 0) return;
            _echoOld = _echoD;
            _echoD = d;
            _echoFade = Math.Max(1, _rate / 10 / N);
        }

        private static float* Tap(float* ring, int len, long at)
        {
            int r = (int)(at & (len - 1));
            return ring + (r == 0 ? len : r);
        }

        private static void Copy(float* from, float* to) { for (int i = 0; i < V; i++) ((Vector4*)to)[i] = ((Vector4*)from)[i]; }

        /// <summary>One line of the room: a little darker (three taps), a little quieter, and added to the sum of all.</summary>
        private static void Line(float* from, float* to, float* sum, float damp, float gain)
        {
            Vector4* a = (Vector4*)(from - 1), b = (Vector4*)from, c = (Vector4*)(from + 1), o = (Vector4*)to, s = (Vector4*)sum;
            Vector4 side = new Vector4(damp * gain), mid = new Vector4((1f - 2f * damp) * gain);
            for (int i = 0; i < V; i++) { Vector4 y = (a[i] + c[i]) * side + b[i] * mid; o[i] = y; s[i] += y; }
        }

        /// <summary>The same for a line that wanders: between two samples, <paramref name="f"/> of the way at the start.</summary>
        private static void LineBetween(float* from, float* to, float* sum, float damp, float gain, float f, float df)
        {
            Vector4* a = (Vector4*)(from - 1), b = (Vector4*)from, c = (Vector4*)(from + 1), e = (Vector4*)(from + 2), o = (Vector4*)to, s = (Vector4*)sum;
            Vector4 side = new Vector4(damp * gain), mid = new Vector4((1f - 2f * damp) * gain), way = new Vector4(f, f + df, f + 2f * df, f + 3f * df), on = new Vector4(4f * df);
            for (int i = 0; i < V; i++)
            {
                Vector4 p = (a[i] + c[i]) * side + b[i] * mid, q = (b[i] + e[i]) * side + c[i] * mid, y = p + (q - p) * way;
                o[i] = y; s[i] += y;
                way += on;
            }
        }

        private void Pass(int k, float* x)
        {
            float* ring = _pass + k * (_passLen + Mirror);
            int w = _w & (_passLen - 1);
            Vector4* a = (Vector4*)x, old = (Vector4*)Tap(ring, _passLen, _w - _passDelay[k]), to = (Vector4*)(ring + w);
            Vector4 g = new Vector4(s_passGain[k]);
            for (int i = 0; i < V; i++) { Vector4 o = old[i], v = a[i] - o * g; to[i] = v; a[i] = o + v * g; }
            if (w < Mirror) Copy(ring + w, ring + w + _passLen);
        }

        private static void Darker(float* from, float* to)
        {
            Vector4* a = (Vector4*)(from - 1), b = (Vector4*)from, c = (Vector4*)(from + 1), o = (Vector4*)to;
            Vector4 side = new Vector4(0.25f), mid = new Vector4(0.5f);
            for (int i = 0; i < V; i++) o[i] = (a[i] + c[i]) * side + b[i] * mid;
        }

        private void EchoTap(float* ring, float* to)
        {
            Darker(Tap(ring, _echoLen, _w - _echoD), to);
            if (_echoFade <= 0) return;
            float n = Math.Max(1, _rate / 10 / N), k0 = _echoFade / n, dk = -1f / (n * N);
            Darker(Tap(ring, _echoLen, _w - _echoOld), _sum);
            Vector4* x = (Vector4*)to, y = (Vector4*)_sum;
            Vector4 k = new Vector4(k0 + dk, k0 + 2f * dk, k0 + 3f * dk, k0 + 4f * dk), d4 = new Vector4(4f * dk);
            for (int i = 0; i < V; i++) { x[i] += (y[i] - x[i]) * k; k += d4; }
        }

        /// <summary>
        /// One chunk: <paramref name="send"/> and <paramref name="echoSend"/> are what the instruments give (they are spoilt here), the result is added
        /// to left and right. Gains go in a straight line from the first to the second value.
        /// </summary>
        public void Run(float* send, float* echoSend, float* left, float* right, float room0, float room1, float echo0, float echo1)
        {
            int w = _w;
            Vector4 tiny = new Vector4(Tiny);

            // the echo: in on the left, from there to the right, from there to the left again
            {
                float* rl = _echo, rr = _echo + _echoLen + Mirror;
                EchoTap(rl, _el);
                EchoTap(rr, _er);
                if (_echoFade > 0) _echoFade--;
                int at = w & (_echoLen - 1);
                Vector4* x = (Vector4*)echoSend, l = (Vector4*)_el, r = (Vector4*)_er, tl = (Vector4*)(rl + at), tr = (Vector4*)(rr + at), ol = (Vector4*)left, or = (Vector4*)right, s = (Vector4*)send;
                Vector4 back = new Vector4(0.52f), over = new Vector4(0.74f), into = new Vector4(0.3f);
                float dg = (echo1 - echo0) / N;
                Vector4 g = new Vector4(echo0 + dg, echo0 + 2f * dg, echo0 + 3f * dg, echo0 + 4f * dg), d4 = new Vector4(4f * dg);
                for (int i = 0; i < V; i++)
                {
                    Vector4 a = l[i], b = r[i];
                    tl[i] = x[i] + b * back + tiny;
                    tr[i] = a * over;
                    ol[i] += a * g; or[i] += b * g;
                    s[i] += (a + b) * into;
                    g += d4;
                }
                if (at < Mirror) { Copy(rl + at, rl + at + _echoLen); Copy(rr + at, rr + at + _echoLen); }
            }

            // what goes into the room: nothing low, little of the highest, then dense
            ScoreMixer.Filter(send, _low, ref _z1, ref _z2);
            {
                float* p = _pre + 4;
                Copy(send, p);
                Vector4* a = (Vector4*)(p - 4), b = (Vector4*)(p - 3), c = (Vector4*)(p - 2), d = (Vector4*)(p - 1), e = (Vector4*)p, o = (Vector4*)_inL;
                Vector4 k1 = new Vector4(1f / 16f), k4 = new Vector4(4f / 16f), k6 = new Vector4(6f / 16f);
                for (int i = 0; i < V; i++) o[i] = (a[i] + e[i]) * k1 + (b[i] + d[i]) * k4 + c[i] * k6 + tiny;
                *(Vector4*)_pre = *(Vector4*)(_pre + N);
            }
            Pass(0, _inL);
            Pass(1, _inL);
            Copy(_inL, _inR);
            for (int k = 0; k < 3; k++) { Pass(2 + k, _inL); Pass(5 + k, _inR); }

            // the ends of the lines
            Vector4* sum = (Vector4*)_sum;
            for (int i = 0; i < V; i++) sum[i] = Vector4.Zero;
            for (int k = 0; k < Lines; k++)
            {
                float* ring = _line + k * (_lineLen + Mirror);
                if (k == 2 || k == 5)
                {
                    double ph = k == 2 ? _phaseA : _phaseB, turn = (k == 2 ? _turnA : _turnB) * N;
                    double d0 = _delay[k] + _walk * Math.Sin(ph), d1 = _delay[k] + _walk * Math.Sin(ph + turn);
                    double p0 = w - d0 + _lineLen;                          // never below zero
                    long at = (long)p0;
                    LineBetween(Tap(ring, _lineLen, at), _t + k * N, _sum, _damp, _gain[k], (float)(p0 - at), (float)((d0 - d1) / N));
                    ph += turn;
                    if (ph > 2.0 * Math.PI) ph -= 2.0 * Math.PI;
                    if (k == 2) _phaseA = ph; else _phaseB = ph;
                }
                else Line(Tap(ring, _lineLen, w - _delay[k]), _t + k * N, _sum, _damp, _gain[k]);
            }

            // out: four lines for each side and some of the dense beginning
            {
                Vector4* t0 = (Vector4*)_t, t1 = t0 + V, t2 = t1 + V, t3 = t2 + V, t4 = t3 + V, t5 = t4 + V, t6 = t5 + V, t7 = t6 + V;
                Vector4* il = (Vector4*)_inL, ir = (Vector4*)_inR, ol = (Vector4*)left, or = (Vector4*)right;
                room0 *= _norm; room1 *= _norm;
                float dg = (room1 - room0) / N;
                Vector4 g = new Vector4(room0 + dg, room0 + 2f * dg, room0 + 3f * dg, room0 + 4f * dg), d4 = new Vector4(4f * dg), early = new Vector4(0.7f);
                for (int i = 0; i < V; i++)
                {
                    ol[i] += (t0[i] - t2[i] + t4[i] - t6[i] + il[i] * early) * g;
                    or[i] += (t1[i] - t3[i] + t5[i] - t7[i] + ir[i] * early) * g;
                    g += d4;
                }
            }

            // back into the lines, each end into another line than its own
            {
                int at = w & (_lineLen - 1);
                Vector4 mix = new Vector4(-0.25f);
                for (int k = 0; k < Lines; k++)
                {
                    float* ring = _line + ((k + 3) & 7) * (_lineLen + Mirror);
                    Vector4* t = (Vector4*)(_t + k * N), x = (Vector4*)((k & 1) == 0 ? _inL : _inR), o = (Vector4*)(ring + at);
                    Vector4 sign = new Vector4((k & 2) == 0 ? 0.5f : -0.5f);
                    for (int i = 0; i < V; i++) o[i] = t[i] + sum[i] * mix + x[i] * sign;
                    if (at < Mirror) Copy(ring + at, ring + at + _lineLen);
                }
            }
            _w = w + N;
            if (_w > 1 << 30) _w -= 1 << 29;                                 // far beyond the length of every ring, and a multiple of each
        }
    }
}
