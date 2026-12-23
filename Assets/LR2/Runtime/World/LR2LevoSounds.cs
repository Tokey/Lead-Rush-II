using LR2.Audio;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-22: the sounds of a steel structure that gives way (<see cref="LR2BigFall"/>): a girder that groans under a load it no longer
    /// carries, a rope that parts, the crash, a tank full of water that bursts, and the gust before a storm. Own synthesis from fixed
    /// seeds while the map loads, with the tools of <see cref="LR2StackSounds"/>, and off with them.
    /// </summary>
    internal static class LR2LevoSounds
    {
        private const int Rate = LR2StackSounds.Rate;
        private static AudioClip s_groan, s_snap, s_crash, s_splash, s_gust;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_groan = s_snap = s_crash = s_splash = s_gust = null;

        public static void WarmGust() { if (LR2BreakSounds.Enabled && s_gust == null) s_gust = MakeGust(); }

        public static void Warm(bool water)
        {
            if (!LR2BreakSounds.Enabled) return;
            if (s_groan == null) s_groan = MakeGroan();
            if (s_snap == null) s_snap = MakeSnap();
            if (s_crash == null) s_crash = MakeCrash();
            if (water && s_splash == null) s_splash = MakeSplash();
        }

        public static void Groan(Vector3 at, float pitch) => LR2StackSounds.Play(s_groan, at, 1f, pitch, 14f, 180f);
        public static void Snap(Vector3 at, float pitch) => LR2StackSounds.Play(s_snap, at, 0.9f, pitch, 14f, 220f);
        public static void Crash(Vector3 at, float volume, float pitch) => LR2StackSounds.Play(s_crash, at, volume, pitch, 16f, 260f);
        public static void Splash(Vector3 at) => LR2StackSounds.Play(s_splash, at, 0.9f, 1f, 12f, 160f);
        public static void Gust(Vector3 at, float volume) => LR2StackSounds.Play(s_gust, at, volume, 1f, 30f, 200f);

        /// <summary>Steel that yields: a low tone that is bent upwards in jerks, with the partials of a beam (1, 2.76, 5.40), and ticks of rivets.</summary>
        private static AudioClip MakeGroan()
        {
            const float length = 3.0f;
            var d = new float[Mathf.RoundToInt(length * Rate)];
            var rng = new System.Random(83);
            float Rnd(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            float p1 = 0f, p2 = 0f, p3 = 0f, f = 62f, want = 62f, rub = 0f;
            int next = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, k = t / length;
                if (i >= next) { want = Mathf.Lerp(58f, 118f, k) * Rnd(0.8f, 1.25f); next = i + (int)(Rate * Rnd(0.10f, 0.38f)); }
                f += (want - f) * 0.0009f;
                p1 += f / Rate; p2 += f * 2.76f / Rate; p3 += f * 5.40f / Rate;
                rub += 0.05f * ((float)rng.NextDouble() * 2f - 1f - rub);
                float swell = Mathf.SmoothStep(0f, 1f, k / 0.25f) * (0.5f + 0.5f * k) * Mathf.Clamp01((1f - k) / 0.12f);
                // it is drawn over an edge: the tone comes in bites
                float bite = 0.55f + 0.45f * Mathf.Sin(2f * Mathf.PI * (p1 * 0.19f)) + 3f * rub;
                d[i] += swell * bite * (0.55f * Mathf.Sin(2f * Mathf.PI * p1) + 0.32f * Mathf.Sin(2f * Mathf.PI * p2) + 0.14f * Mathf.Sin(2f * Mathf.PI * p3)) * 0.6f;
            }
            for (int c = 0; c < 26; c++)
            {
                float t0 = length * Mathf.Sqrt(Rnd(0.02f, 0.92f)), a = Rnd(0.10f, 0.42f);
                float body = Rnd(420f, 1500f);
                LR2StackSounds.Ring(d, t0, a, body, 0.035f);
                LR2StackSounds.Ring(d, t0, a * 0.6f, body * 2.76f, 0.02f);
                LR2StackSounds.Band(d, t0, 0.001f, a, 3200f, 1.2f, 0.004f, rng);
            }
            return LR2StackSounds.Finish(d, "LR2 steel groan");
        }

        /// <summary>A wire rope that parts: a shot, then the ends that whip.</summary>
        private static AudioClip MakeSnap()
        {
            var d = new float[Mathf.RoundToInt(1.6f * Rate)];
            var rng = new System.Random(89);
            LR2StackSounds.Band(d, 0f, 0.003f, 1.3f, 2300f, 0.7f, 0.010f, rng);
            LR2StackSounds.Band(d, 0f, 0.010f, 0.9f, 480f, 0.8f, 0.035f, rng);
            LR2StackSounds.Ring(d, 0f, 0.8f, 92f, 0.07f);
            float p = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                p += Mathf.Lerp(410f, 150f, Mathf.Clamp01(t / 0.9f)) / Rate;
                d[i] += 0.34f * Mathf.Exp(-t / 0.33f) * (Mathf.Sin(2f * Mathf.PI * p) + 0.5f * Mathf.Sin(2f * Mathf.PI * p * 2.01f)) * (0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 17f * t));
            }
            LR2StackSounds.Band(d, 0.22f, 0.05f, 0.35f, 1500f, 1.1f, 0.08f, rng);       // through the air
            LR2StackSounds.Band(d, 0.55f, 0.04f, 0.22f, 1100f, 1.1f, 0.09f, rng);
            return LR2StackSounds.Finish(d, "LR2 rope snap");
        }

        /// <summary>Tons of lattice: a heavy blow, plates and bars that ring at their own pitches, and what rattles down last.</summary>
        private static AudioClip MakeCrash()
        {
            var d = new float[Mathf.RoundToInt(4.8f * Rate)];
            var rng = new System.Random(97);
            float Rnd(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            LR2StackSounds.Ring(d, 0f, 1.0f, 41f, 0.34f);
            LR2StackSounds.Ring(d, 0.012f, 0.6f, 67f, 0.22f);
            LR2StackSounds.Band(d, 0f, 0.06f, 0.95f, 700f, 0.7f, 0.05f, rng);
            LR2StackSounds.Band(d, 0f, 0.3f, 0.6f, 130f, 0.8f, 0.4f, rng);
            for (int g = 0; g < 74; g++)
            {
                float t0 = 3.4f * Mathf.Pow(Rnd(0f, 1f), 2.6f), a = Rnd(0.10f, 0.36f) * (0.2f + 0.8f * Mathf.Exp(-t0 / 0.7f)), f = Mathf.Exp(Rnd(Mathf.Log(150f), Mathf.Log(1300f))), tau = Rnd(0.04f, 0.22f) * Mathf.Sqrt(300f / f);
                LR2StackSounds.Ring(d, t0, a, f, tau);
                LR2StackSounds.Ring(d, t0, a * 0.55f, f * 2.76f, tau * 0.6f);
                if (f * 5.4f < 9000f) LR2StackSounds.Ring(d, t0, a * 0.3f, f * 5.40f, tau * 0.35f);
                LR2StackSounds.Band(d, t0, 0.002f, a * 0.8f, Rnd(1200f, 4200f), 1.3f, 0.006f, rng);
            }
            // a sheet that is dragged
            LR2StackSounds.Band(d, 0.3f, 0.5f, 0.16f, 1700f, 3.5f, 0.25f, rng);
            return LR2StackSounds.Finish(d, "LR2 steel crash");
        }

        private static AudioClip MakeSplash()
        {
            var d = new float[Mathf.RoundToInt(3.6f * Rate)];
            var rng = new System.Random(101);
            float Rnd(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            LR2StackSounds.Band(d, 0f, 0.35f, 0.9f, 520f, 0.5f, 0.45f, rng);
            LR2StackSounds.Band(d, 0.06f, 0.8f, 0.5f, 2100f, 0.5f, 0.7f, rng);
            for (int g = 0; g < 130; g++) LR2StackSounds.Ring(d, 0.2f + 3f * Mathf.Pow(Rnd(0f, 1f), 1.6f), Rnd(0.02f, 0.09f), Rnd(500f, 2300f), Rnd(0.006f, 0.02f));
            return LR2StackSounds.Finish(d, "LR2 tank bursts");
        }

        private static AudioClip MakeGust()
        {
            const float length = 6f;
            var d = new float[Mathf.RoundToInt(length * Rate)];
            var rng = new System.Random(103);
            float low = 0f, lower = 0f, last = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float g = Mathf.Sin(Mathf.PI * t / length), strong = g * g * (0.75f + 0.25f * Mathf.Sin(t * 5.1f + Mathf.Sin(t * 1.7f) * 2f));
                float cut = 0.02f + 0.07f * strong;
                low += cut * (w - low);
                lower += 0.006f * (low - lower);
                float v = low - lower;
                last += 0.3f * (v - last);
                d[i] = last * strong * 5f;
            }
            return LR2StackSounds.Finish(d, "LR2 gust");
        }
    }
}
