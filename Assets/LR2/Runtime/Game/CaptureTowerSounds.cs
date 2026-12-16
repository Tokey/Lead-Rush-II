using System;
using System.Threading.Tasks;
using UnityEngine;

namespace LR2.Game
{
    /// <summary>
    /// B252: the sounds of <see cref="CaptureTower"/>, computed once when a match with a zone starts. No recording is used, so they
    /// may be part of the public project. The samples are worked out on another thread; <see cref="Poll"/> turns them into clips
    /// when they are ready (about a tenth of a second), and until then the tower is silent.
    /// </summary>
    public sealed class CaptureTowerSounds
    {
        /// <summary>Length of the two-tone alarm: the lights of the tower change sides with it, 1.25 times a second.</summary>
        public const float AlarmSeconds = 0.8f;
        private const int Rate = 44100;

        public AudioClip Hum { get; private set; }
        public AudioClip Alarm { get; private set; }
        public AudioClip BeepOwn { get; private set; }
        public AudioClip BeepEnemy { get; private set; }
        public AudioClip Won { get; private set; }
        public AudioClip Lost { get; private set; }
        public AudioClip Rise { get; private set; }
        public AudioClip Sink { get; private set; }
        public AudioClip Warn { get; private set; }

        private static CaptureTowerSounds s_instance;
        private Task<float[][]> _work;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_instance = null;

        public static CaptureTowerSounds Get()
        {
            if (s_instance == null || (s_instance._work == null && s_instance.Hum == null))
                s_instance = new CaptureTowerSounds { _work = Task.Run(Compute) };
            return s_instance;
        }

        /// <summary>Makes the clips once the samples are there. Cheap to call every frame.</summary>
        public void Poll()
        {
            if (_work == null || !_work.IsCompleted) return;
            var done = _work;
            _work = null;
            if (done.IsFaulted)
            {
                Debug.LogWarning("[LR2] capture tower sounds failed: " + done.Exception?.GetBaseException().Message);
                Hum = Clip("TowerHum", new float[Rate]);   // silent, so this is not tried again every frame
                return;
            }
            var s = done.Result;
            Hum = Clip("TowerHum", s[0]);
            Alarm = Clip("TowerAlarm", s[1]);
            BeepOwn = Clip("TowerBeepOwn", s[2]);
            BeepEnemy = Clip("TowerBeepEnemy", s[3]);
            Won = Clip("TowerWon", s[4]);
            Lost = Clip("TowerLost", s[5]);
            Rise = Clip("TowerRise", s[6]);
            Sink = Clip("TowerSink", s[7]);
            Warn = Clip("TowerWarn", s[8]);
        }

        private static AudioClip Clip(string name, float[] data)
        {
            var c = AudioClip.Create(name, data.Length, 1, Rate, false);
            c.SetData(data, 0);
            return c;
        }

        // ------------------------------------------------------------------ synthesis

        private static float[][] Compute()
        {
            return new[] { MakeHum(), MakeAlarm(), MakeBeep(true), MakeBeep(false), MakeWon(), MakeLost(), MakeServo(true), MakeServo(false), MakeWarn() };
        }

        private static double Sin(double cycles) => Math.Sin(cycles * 2.0 * Math.PI);

        /// <summary>Mains-like drone with slow beating. All partials make whole cycles in four seconds, so the loop has no seam.</summary>
        private static float[] MakeHum()
        {
            int n = Rate * 4;
            var o = new float[n];
            double[] f = { 55.0, 55.25, 110.0, 110.5, 165.0, 220.25, 330.0, 440.5, 660.25 };
            double[] a = { 0.34, 0.26, 0.20, 0.13, 0.10, 0.07, 0.045, 0.03, 0.02 };
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate, v = 0;
                for (int k = 0; k < f.Length; k++) v += a[k] * Sin(f[k] * t + k * 0.31);
                v *= 0.82 + 0.18 * Sin(0.5 * t);
                v += 0.035 * Sin(1320.0 * t) * (0.5 + 0.5 * Sin(0.75 * t)) * (0.5 + 0.5 * Sin(2.0 * t));   // a faint electric shimmer
                o[i] = (float)Math.Tanh(v * 1.1);
            }
            return Level(o, 0.7f, false);
        }

        /// <summary>Two tones, 0.4 s each.</summary>
        private static float[] MakeAlarm()
        {
            int n = (int)(Rate * AlarmSeconds), half = n / 2;
            var o = new float[n];
            for (int i = 0; i < n; i++)
            {
                bool second = i >= half;
                int j = second ? i - half : i;
                double t = j / (double)Rate, f = second ? 465.0 : 620.0;
                double env = Math.Min(1.0, j / (0.006 * Rate)) * Math.Min(1.0, (half - j) / (0.05 * Rate)) * (0.72 + 0.28 * Math.Exp(-t * 9));
                double v = Sin(f * t) + 0.45 * Sin(2 * f * t) + 0.30 * Sin(3 * f * t) + 0.12 * Sin(5 * f * t) + 0.35 * Sin(f * 0.5 * t);
                o[i] = (float)(Math.Tanh(v * 0.9) * env);
            }
            return Level(LowPass(o, 3200), 0.8f, false);
        }

        private static float[] MakeBeep(bool own)
        {
            double len = own ? 0.17 : 0.22, f = own ? 988.0 : 392.0;
            int n = (int)(Rate * len);
            var o = new float[n];
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate, env = Math.Min(1.0, t / 0.002) * Math.Exp(-t * (own ? 26 : 17)) * Math.Min(1.0, (len - t) / 0.02);
                double v = own
                    ? Sin(f * t + 0.22 * Math.Exp(-t * 40) * Sin(f * 2.01 * t)) + 0.40 * Sin(f * 1.5 * t) * Math.Exp(-t * 20) + 0.16 * Sin(f * 3.0 * t) * Math.Exp(-t * 60)
                    : Sin((f - 60 * t) * t) + 0.42 * Sin(3 * f * t) * Math.Exp(-t * 30) + 0.5 * Sin(f * 0.5 * t) + 0.18 * Sin(5 * f * t) * Math.Exp(-t * 50);
                o[i] = (float)(v * env);
            }
            return Level(o, 0.8f, true);
        }

        /// <summary>A low hit and a chord that opens upward (D, A, D, F sharp, A).</summary>
        private static float[] MakeWon()
        {
            int n = (int)(Rate * 2.0);
            var o = new float[n];
            double[] f = { 293.66, 440.0, 587.33, 739.99, 880.0 }, at = { 0.0, 0.07, 0.14, 0.21, 0.28 };
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate, v = 0;
                for (int k = 0; k < f.Length; k++)
                {
                    double u = t - at[k];
                    if (u <= 0) continue;
                    double env = Math.Min(1.0, u / 0.004) * Math.Exp(-u * 2.6);
                    v += env * (Sin(f[k] * u) + 0.35 * Sin(2 * f[k] * u + 0.1) * Math.Exp(-u * 5) + 0.35 * Sin(f[k] * 1.004 * u)) * 0.5;
                }
                v += Boom(t, 70, 38, 5.5) * 1.3;
                o[i] = (float)(v * Math.Min(1.0, (2.0 - t) / 0.15));
            }
            return Level(Echo(o, 0.11, 0.28f), 0.85f, true);
        }

        /// <summary>The same machine, going the wrong way: two falling notes a tritone apart over a low drone.</summary>
        private static float[] MakeLost()
        {
            int n = (int)(Rate * 1.8);
            var o = new float[n];
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate, v = 0;
                for (int k = 0; k < 2; k++)
                {
                    double u = t - k * 0.26, f = k == 0 ? 329.63 : 233.08;
                    if (u <= 0) continue;
                    double env = Math.Min(1.0, u / 0.006) * Math.Exp(-u * (k == 0 ? 6 : 2.8));
                    double c = f * u - 8 * u * u;
                    v += env * Math.Tanh(1.6 * (Sin(c) + 0.4 * Sin(2 * c) + 0.25 * Sin(3 * c))) * 0.8;
                }
                v += Boom(t, 58, 30, 3.2) * 1.4;
                o[i] = (float)(v * Math.Min(1.0, (1.8 - t) / 0.2));
            }
            return Level(Echo(LowPass(o, 2600), 0.13, 0.25f), 0.85f, true);
        }

        /// <summary>A motor drives the column up (or down): whine, gear ticks, rumble, and a lock that falls shut at the end.</summary>
        private static float[] MakeServo(bool up)
        {
            double run = up ? 1.42 : 1.05, len = run + (up ? 0.65 : 0.45);
            int n = (int)(Rate * len);
            var o = new float[n];
            var rng = new System.Random(up ? 521 : 522);
            double phase = 0, gear = 0, low = 0, mid = 0, band = 0;
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate, p = Math.Min(1.0, t / run);
                double speed = Math.Min(1.0, t / 0.18) * Math.Min(1.0, Math.Max(0.0, (run - t) / 0.14));
                double f = (up ? 92 + 118 * Math.Pow(p, 0.8) : 205 - 120 * p) * (0.55 + 0.45 * speed);
                phase += f / Rate;
                double before = gear;
                gear += (up ? 21 + 12 * p : 30 - 14 * p) * speed / Rate;
                double noise = rng.NextDouble() * 2 - 1;
                low += (noise - low) * 0.02;
                mid += (noise - mid) * 0.16;
                if (Math.Floor(gear) > Math.Floor(before)) band = 1;
                band *= 0.9965;
                double v = speed * (0.34 * Math.Tanh(1.8 * (Sin(phase) + 0.5 * Sin(phase * 2.02) + 0.35 * Sin(phase * 5.01))) + 0.10 * Sin(phase * 11.3));
                v += speed * (2.6 * low + 0.20 * mid);                                     // ground and air
                v += band * (0.42 * mid + 0.22 * Sin(1650 * t)) * (0.4 + 0.6 * speed);     // teeth
                v += Boom(t, 48, 34, 6) * 0.7;                                             // it breaks out of the ground
                double u = t - run;
                if (u > 0)                                                                 // the lock
                {
                    double ring = Sin(412 * u) * 0.5 + Sin(987 * u) * 0.35 + Sin(1733 * u) * 0.22 + Sin(2891 * u) * 0.12;
                    v += (up ? 1.0 : 0.55) * (Boom(u, 120, 52, 16) * 1.5 + ring * Math.Exp(-u * 17) * 0.9 + noise * Math.Exp(-u * 160) * 0.8);
                }
                o[i] = (float)(Math.Tanh(v * 1.15) * Math.Min(1.0, (len - t) / 0.08));
            }
            return Level(o, 0.85f, true);
        }

        private static float[] MakeWarn()
        {
            const double len = 0.26;
            int n = (int)(Rate * len);
            var o = new float[n];
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate, v = 0;
                for (int k = 0; k < 2; k++)
                {
                    double u = t - k * 0.085, f = k == 0 ? 660 : 523;
                    if (u > 0) v += Math.Min(1.0, u / 0.003) * Math.Exp(-u * 32) * (Sin(f * u) + 0.3 * Sin(3 * f * u) * Math.Exp(-u * 60));
                }
                o[i] = (float)(v * Math.Min(1.0, (len - t) / 0.03));
            }
            return Level(o, 0.8f, true);
        }

        /// <summary>A low hit whose pitch falls from <paramref name="from"/> to <paramref name="to"/> Hz.</summary>
        private static double Boom(double t, double from, double to, double decay)
        {
            if (t < 0) return 0;
            double k = 14, cycles = to * t + (from - to) * (1 - Math.Exp(-k * t)) / k;
            return Sin(cycles) * Math.Exp(-t * decay) * Math.Min(1.0, t / 0.003);
        }

        private static float[] LowPass(float[] x, double hz)
        {
            double a = 1 - Math.Exp(-2 * Math.PI * hz / Rate), y1 = 0, y2 = 0;
            // run twice so that a loop starts from where it ends
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < x.Length; i++)
                {
                    if (pass == 0) { y1 += (x[i] - y1) * a; y2 += (y1 - y2) * a; continue; }
                    y1 += (x[i] - y1) * a;
                    y2 += (y1 - y2) * a;
                    x[i] = (float)y2;
                }
            return x;
        }

        private static float[] Echo(float[] x, double seconds, float gain)
        {
            int d = (int)(seconds * Rate);
            for (int i = d; i < x.Length; i++) x[i] += x[i - d] * gain;
            for (int i = 0, n = (int)(0.05 * Rate); i < n; i++) x[x.Length - 1 - i] *= i / (float)n;
            return x;
        }

        private static float[] Level(float[] x, float peak, bool fade)
        {
            float max = 1e-5f;
            foreach (float v in x) max = Math.Max(max, Math.Abs(v));
            float k = peak / max;
            for (int i = 0; i < x.Length; i++) x[i] *= k;
            if (fade) for (int i = 0, n = Math.Min(220, x.Length); i < n; i++) x[x.Length - 1 - i] *= i / 220f;
            return x;
        }
    }
}
