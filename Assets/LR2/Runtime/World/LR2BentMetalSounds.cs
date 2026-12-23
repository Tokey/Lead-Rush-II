using System;
using System.Threading.Tasks;
using LR2.Audio;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// A steel tube that breaks, and one that falls on concrete. Made here, not recorded: a free tube of 50 mm rings in its bending modes, whose
    /// frequencies stand as 1 : 2.76 : 5.40 : 8.93 : 13.3 and go with 1 over the square of the length (about 310 Hz for one metre), each a
    /// little split because the tube is not quite even, over a short knock of noise. The floor damps the low ones first. The numbers are
    /// reckoned on another thread while the map loads.
    /// </summary>
    internal static class LR2BentMetalSounds
    {
        private const int Rate = 44100;
        private static readonly float[] Lengths = { 0.35f, 0.75f, 1.5f };
        private static Task<float[][]> s_task;
        private static AudioClip[] s_clang;
        private static AudioClip s_snap;
        private static int s_count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_task = null; s_clang = null; s_snap = null; s_count = 0; }

        public static void Prepare() => s_task ??= Task.Run(() => new[] { Tube(Lengths[0], 51), Tube(Lengths[1], 52), Tube(Lengths[2], 53), Crack(54) });

        private static bool Ready()
        {
            if (s_clang != null) return true;
            Prepare();
            if (!s_task.IsCompleted || s_task.IsFaulted) return false;
            var d = s_task.Result;
            s_clang = new AudioClip[Lengths.Length];
            for (int i = 0; i < s_clang.Length; i++) s_clang[i] = Clip(d[i], "LR2 tube falls " + i);
            s_snap = Clip(d[Lengths.Length], "LR2 tube breaks");
            return true;
        }

        private static AudioClip Clip(float[] d, string name)
        {
            var clip = AudioClip.Create(name, d.Length, 1, Rate, false);
            clip.SetData(d, 0);
            return clip;
        }

        /// <param name="strength">0 to 1.</param>
        public static void Clang(Vector3 at, float length, float strength)
        {
            if (!Ready()) return;
            int k = length < 0.52f ? 0 : length < 1.1f ? 1 : 2;
            float pitch = Mathf.Clamp(Lengths[k] / Mathf.Max(0.12f, length), 0.8f, 1.35f) * (0.96f + 0.08f * (s_count++ * 7919 % 101) / 100f);
            LR2Audio.PlayClip(s_clang[k], at, Mathf.Lerp(0.18f, 0.85f, strength * strength), pitch, 2f, 45f, 1f, AudioCategory.Sfx, 100);
        }

        public static void Snap(Vector3 at, float size)
        {
            if (!Ready()) return;
            LR2Audio.PlayClip(s_snap, at, 0.7f, Mathf.Clamp(0.05f / Mathf.Max(0.02f, size), 0.85f, 1.3f) * (0.96f + 0.08f * (s_count++ * 7919 % 101) / 100f), 2f, 50f, 1f, AudioCategory.Sfx, 95);
        }

        private static float[] Tube(float length, int seed)
        {
            var rng = new System.Random(seed);
            double R(double a, double b) => a + (b - a) * rng.NextDouble();
            var d = new float[(int)(Rate * 1.15f)];
            double[] mode = { 1.0, 2.757, 5.404, 8.933, 13.34, 18.64 };
            double first = 310.0 / (length * length);
            // two strikes: one end lands, then the other
            foreach (var (t0, amp) in new[] { (0.0, 1.0), (R(0.07, 0.11), 0.55) })
            {
                for (int m = 0; m < mode.Length; m++)
                {
                    // short waves feel the wall of the tube give way, so the high modes lie lower than in a thin bar
                    double f = first * mode[m] / (1.0 + first * mode[m] / 9000.0);
                    if (f > 11000.0) continue;
                    double tau = 0.34 * Math.Pow(1.0 + f / 900.0, -0.75) + 0.03, a = amp * R(0.5, 1.0) / (1.0 + 0.35 * m);
                    foreach (double split in new[] { 1.0, 1.0 + R(0.004, 0.011) }) Ring(d, t0, a * 0.5, f * split, tau, R(0, 6.28));
                }
                // the wall of the tube itself: a short tinny cluster
                for (int k = 0; k < 7; k++) Ring(d, t0, amp * R(0.05, 0.16), R(1900, 7200), R(0.02, 0.07), R(0, 6.28));
                Noise(d, t0, amp * 0.55, 0.004, 1, rng);
                Noise(d, t0, amp * 0.8, 0.018, 24, rng);      // the floor's thud
            }
            return Finish(d, 0.8f);
        }

        private static float[] Crack(int seed)
        {
            var rng = new System.Random(seed);
            double R(double a, double b) => a + (b - a) * rng.NextDouble();
            var d = new float[(int)(Rate * 0.7f)];
            Noise(d, 0, 1.0, 0.003, 1, rng);
            Noise(d, 0.004, 0.7, 0.012, 5, rng);
            for (int k = 0; k < 12; k++) Ring(d, R(0, 0.006), R(0.08, 0.28), R(650, 5200), R(0.03, 0.14), R(0, 6.28));
            for (int k = 0; k < 4; k++) Ring(d, 0, R(0.15, 0.3), R(240, 620), R(0.08, 0.2), 0);
            return Finish(d, 0.85f);
        }

        private static void Ring(float[] d, double t0, double amp, double f, double tau, double phase)
        {
            int s0 = (int)(t0 * Rate), n = Math.Min(d.Length - s0, (int)(tau * 7 * Rate));
            double w = 2 * Math.PI * f / Rate, k = Math.Exp(-1.0 / (tau * Rate));
            for (int i = 0; i < n; i++)
            {
                double soft = i < 20 ? i / 20.0 : 1.0;
                d[s0 + i] += (float)(amp * soft * Math.Sin(w * i + phase));
                amp *= k;
            }
        }

        /// <param name="smooth">Samples averaged: 1 is bright, 24 a thud.</param>
        private static void Noise(float[] d, double t0, double amp, double tau, int smooth, System.Random rng)
        {
            int s0 = (int)(t0 * Rate), n = Math.Min(d.Length - s0, (int)(tau * 7 * Rate));
            double y = 0, a = 1.0 / smooth, gain = amp * Math.Sqrt(smooth);
            for (int i = 0; i < n; i++)
            {
                y += a * (rng.NextDouble() * 2 - 1 - y);
                d[s0 + i] += (float)(gain * y * Math.Exp(-i / (tau * Rate)));
            }
        }

        private static float[] Finish(float[] d, float peak)
        {
            float most = 1e-4f;
            foreach (float x in d) most = Math.Max(most, Math.Abs(x));
            int fade = Rate / 20;
            for (int i = 0; i < d.Length; i++) d[i] *= peak / most * Math.Min(1f, (d.Length - 1 - i) / (float)fade);
            return d;
        }
    }
}
