using LR2.Audio;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-22: the sounds of a tall brick shaft that gives way (<see cref="LR2OldStack"/>): masonry that grinds and cracks under a load it no
    /// longer carries, and the crash. Made from fixed seeds while the map loads, like those of <see cref="LR2BreakSounds"/>, and off with them.
    /// </summary>
    internal static class LR2StackSounds
    {
        internal const int Rate = 32000;
        private static AudioClip s_groan, s_creak, s_crash;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_groan = s_creak = s_crash = null;

        public static void Warm()
        {
            if (!LR2BreakSounds.Enabled || s_crash != null) return;
            s_groan = MakeGroan("LR2 stack groan", 2.7f, 61, 9f, 34f);
            s_creak = MakeGroan("LR2 stack creak", 1.3f, 67, 16f, 8f);
            s_crash = MakeCrash();
        }

        /// <summary>It settles on what is left under it: heard close by.</summary>
        public static void Creak(Vector3 at) => Play(s_creak, at, 0.55f, 1f, 5f, 60f);
        /// <summary>It is about to come down.</summary>
        public static void Groan(Vector3 at) => Play(s_groan, at, 1f, 1f, 12f, 160f);
        public static void Crash(Vector3 at, float volume, float pitch) => Play(s_crash, at, volume, pitch, 16f, 260f);

        internal static void Play(AudioClip clip, Vector3 at, float volume, float pitch, float min, float max)
        {
            if (clip != null && LR2BreakSounds.Enabled) LR2Audio.PlayClip(clip, at, volume, pitch, min, max, 1f, AudioCategory.Sfx, 40, 0f, null, true);
        }

        /// <summary>Stone on stone sticks and slips: short knocks, closer and closer, over a low hum that swells, with cracks in between.</summary>
        private static AudioClip MakeGroan(string name, float length, int seed, float slow, float fast)
        {
            var d = new float[Mathf.RoundToInt(length * Rate)];
            var rng = new System.Random(seed);
            float Rnd(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            for (float t = 0.02f; t < length - 0.15f;)
            {
                float k = t / length, a = Mathf.Lerp(0.10f, 0.34f, k) * Rnd(0.5f, 1f);
                float body = Mathf.Lerp(150f, 205f, k) * Rnd(0.97f, 1.03f);
                Ring(d, t, a, body, 0.030f);
                Ring(d, t, a * 0.6f, body * 2.37f, 0.016f);
                Band(d, t, 0.002f, a * 0.5f, Rnd(700f, 1500f), 2f, 0.004f, rng);
                t += 1f / Mathf.Lerp(slow, fast, k) * Rnd(0.7f, 1.35f);
            }
            float w0 = 2f * Mathf.PI / Rate, phase = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float k = i / (float)d.Length;
                phase += w0 * (44f + 9f * k + 3f * Mathf.Sin(k * 17f));
                d[i] += 0.30f * k * k * (Mathf.Sin(phase) + 0.4f * Mathf.Sin(2.02f * phase));
            }
            int cracks = Mathf.RoundToInt(length * 5f);
            for (int c = 0; c < cracks; c++)
            {
                float t0 = length * Mathf.Sqrt(Rnd(0.01f, 0.9f)), a = Rnd(0.3f, 0.8f) * (0.4f + 0.6f * t0 / length);
                Band(d, t0, 0.004f, a, Rnd(900f, 2600f), 0.9f, 0.007f, rng);
                Ring(d, t0, a * 0.5f, Rnd(90f, 160f), 0.05f);
                for (int g = 0; g < 7; g++) Band(d, t0 + Rnd(0.02f, 0.4f), 0.002f, a * Rnd(0.06f, 0.25f), Rnd(900f, 3600f), 3f, 0.004f, rng);     // grit that runs down
            }
            return Finish(d, name);
        }

        private static AudioClip MakeCrash()
        {
            var d = new float[Mathf.RoundToInt(5.2f * Rate)];
            var rng = new System.Random(71);
            float Rnd(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            Band(d, 0f, 0.05f, 0.8f, 900f, 0.8f, 0.03f, rng);
            Ring(d, 0f, 1.0f, 36f, 0.45f);
            Ring(d, 0.01f, 0.7f, 58f, 0.28f);
            Ring(d, 0.02f, 0.4f, 97f, 0.15f);
            Band(d, 0f, 0.5f, 0.9f, 95f, 0.8f, 0.55f, rng);
            Band(d, 0.02f, 0.25f, 0.45f, 420f, 0.7f, 0.35f, rng);
            // the bricks: hundreds of them at first, single ones at the end
            for (int g = 0; g < 420; g++)
            {
                float t0 = 0.02f + 4.4f * Mathf.Pow(Rnd(0f, 1f), 2.4f), a = Rnd(0.08f, 0.34f) * (0.15f + 0.85f * Mathf.Exp(-t0 / 0.8f));
                Band(d, t0, Rnd(0.002f, 0.010f), a, Mathf.Exp(Rnd(Mathf.Log(260f), Mathf.Log(3200f))), Rnd(1.5f, 5f), 0.006f, rng);
                if (g % 5 == 0) Ring(d, t0, a, Rnd(130f, 420f), Rnd(0.015f, 0.04f));
            }
            return Finish(d, "LR2 stack crash");
        }

        internal static void Ring(float[] d, float t0, float amp, float f, float tau)
        {
            int s0 = Mathf.RoundToInt(t0 * Rate);
            if (s0 >= d.Length) return;
            int len = Mathf.Min(d.Length - s0, Mathf.RoundToInt(tau * 7f * Rate));
            float w = 2f * Mathf.PI * f / Rate, k = Mathf.Exp(-1f / (tau * Rate)), env = amp;
            for (int i = 0; i < len; i++) { d[s0 + i] += env * Mathf.Sin(w * i); env *= k; }
        }

        /// <summary>Noise through a resonator at <paramref name="centre"/>; held for dur, then it dies away with tau.</summary>
        internal static void Band(float[] d, float t0, float dur, float amp, float centre, float q, float tau, System.Random rng)
        {
            int s0 = Mathf.RoundToInt(t0 * Rate);
            if (s0 >= d.Length) return;
            int len = Mathf.Min(d.Length - s0, Mathf.RoundToInt((dur + tau * 5f) * Rate)), body = Mathf.RoundToInt(dur * Rate);
            float r = Mathf.Exp(-Mathf.PI * centre / Mathf.Max(0.3f, q) / Rate), c = 2f * r * Mathf.Cos(2f * Mathf.PI * centre / Rate);
            float gain = (1f - r) * 2f, y1 = 0f, y2 = 0f, fall = Mathf.Exp(-1f / (tau * Rate)), env = 1f;
            for (int i = 0; i < len; i++)
            {
                float y = gain * (float)(rng.NextDouble() * 2.0 - 1.0) + c * y1 - r * r * y2;
                y2 = y1; y1 = y;
                if (i >= body) env *= fall;
                d[s0 + i] += y * amp * env * 3f * (i < 30 ? i / 30f : 1f);
            }
        }

        internal static AudioClip Finish(float[] d, string name)
        {
            float peak = 1e-4f;
            foreach (float v in d) peak = Mathf.Max(peak, Mathf.Abs(v));
            int n = d.Length, fade = Mathf.RoundToInt(0.08f * Rate);
            // a crash is pressed together by the ear and the air: the peak of the first moment down, the tail up
            for (int i = 0; i < n; i++)
            {
                float v = d[i] / peak * 1.9f;
                v = v / (1f + Mathf.Abs(v)) * 1.35f;
                d[i] = i > n - fade ? v * (n - i) / fade : v;
            }
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(d, 0);
            return clip;
        }
    }
}
