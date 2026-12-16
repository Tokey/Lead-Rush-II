using System;
using UnityEngine;

namespace LR2.Audio
{
    /// <summary>
    /// B211: short synthesized music accents for the conductor. Built once at start with fixed seeds, so every
    /// run has the same clips. Stereo, 44.1 kHz, normalized to a 0.85 peak (the conductor sets the real level).
    /// The tonal ones (Streak, Clutch) are written on D and the conductor transposes them to the chord root of
    /// the bar they land on with AudioSource.pitch. Riser, Impact and Downlift are noise and sub, played unshifted
    /// so their length stays exactly 2.0 s, 1.4 s and 2.0 s (one bar is 2.0 s at 120 BPM).
    /// </summary>
    public static class LR2MusicStingers
    {
        public const int Riser = 0, Impact = 1, Downlift = 2, Streak = 3, Clutch = 4, Count = 5;

        private const int SR = 44100;
        private const double RootHz = 146.83; // D3, the key of the default stems

        public static AudioClip[] BuildAll()
        {
            return new[] { BuildRiser(), BuildImpact(), BuildDownlift(), BuildStreak(), BuildClutch() };
        }

        private static float White(System.Random rng) => (float)(rng.NextDouble() * 2.0 - 1.0);
        private static float Saw(double phase) => (float)(2.0 * (phase - Math.Floor(phase)) - 1.0);

        private static AudioClip Make(string name, float[] l, float[] r, float peak)
        {
            int n = l.Length;
            float max = 1e-5f;
            for (int i = 0; i < n; i++)
            {
                max = Mathf.Max(max, Mathf.Abs(l[i]), Mathf.Abs(r[i]));
            }
            float g = peak / max;
            var data = new float[n * 2];
            for (int i = 0; i < n; i++)
            {
                data[2 * i] = l[i] * g;
                data[2 * i + 1] = r[i] * g;
            }
            var clip = AudioClip.Create(name, n, 2, SR, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>2.0 s of filtered noise opening up and a saw gliding from 90 to 450 Hz; the energy is at the end, so it lands on the next bar line.</summary>
        private static AudioClip BuildRiser()
        {
            const float dur = 2.0f;
            int n = Mathf.RoundToInt(SR * dur);
            var l = new float[n];
            var r = new float[n];
            var rng = new System.Random(2111);
            float lpL = 0f, lpR = 0f, hpL = 0f, hpR = 0f;
            double ph = 0.0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float p = t / dur;
                float env = p * p * (0.15f + 0.85f * p);
                float a = Mathf.Lerp(0.03f, 0.60f, p * p);
                lpL += a * (White(rng) - lpL);
                lpR += a * (White(rng) - lpR);
                hpL += 0.02f * (lpL - hpL);
                hpR += 0.02f * (lpR - hpR);
                ph += 90.0 * Math.Pow(5.0, p) / SR;
                float tone = (float)Math.Tanh(Saw(ph) * 1.5) * 0.10f * p * p;
                float tail = Mathf.Clamp01((dur - t) / 0.012f);
                l[i] = ((lpL - hpL) * 3.2f * env + tone) * tail;
                r[i] = ((lpR - hpR) * 3.2f * env + tone * 0.9f) * tail;
            }
            return Make("LR2_MusicRiser", l, r, 0.85f);
        }

        /// <summary>1.4 s downbeat hit: sub sine falling from 78 to 38 Hz, a low tom and a short noise burst.</summary>
        private static AudioClip BuildImpact()
        {
            const float dur = 1.4f;
            int n = Mathf.RoundToInt(SR * dur);
            var l = new float[n];
            var r = new float[n];
            var rng = new System.Random(2112);
            float lpL = 0f, lpR = 0f;
            double sub = 0.0, tom = 0.0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float atk = Mathf.Clamp01(t / 0.002f);
                sub += Mathf.Lerp(78f, 38f, Mathf.Clamp01(t * 5f)) / (double)SR;
                tom += Mathf.Lerp(190f, 120f, Mathf.Clamp01(t * 14f)) / (double)SR;
                float body = (float)Math.Sin(2.0 * Math.PI * sub) * Mathf.Exp(-t * 2.6f)
                           + (float)Math.Sin(2.0 * Math.PI * tom) * Mathf.Exp(-t * 12f) * 0.45f;
                lpL += 0.30f * (White(rng) - lpL);
                lpR += 0.30f * (White(rng) - lpR);
                float burst = Mathf.Exp(-t * 9f) * 0.5f;
                float tail = Mathf.Clamp01((dur - t) / 0.05f);
                l[i] = (body + lpL * burst) * atk * tail;
                r[i] = (body + lpR * burst) * atk * tail;
            }
            return Make("LR2_MusicImpact", l, r, 0.85f);
        }

        /// <summary>2.0 s exhale: noise closing from open to dark and a tone gliding from 500 to 110 Hz. Starts on a bar line.</summary>
        private static AudioClip BuildDownlift()
        {
            const float dur = 2.0f;
            int n = Mathf.RoundToInt(SR * dur);
            var l = new float[n];
            var r = new float[n];
            var rng = new System.Random(2113);
            float lpL = 0f, lpR = 0f, hpL = 0f, hpR = 0f;
            double ph = 0.0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float p = t / dur;
                float env = Mathf.Pow(1f - p, 1.6f) * Mathf.Clamp01(t / 0.010f);
                float a = Mathf.Lerp(0.55f, 0.03f, p);
                lpL += a * (White(rng) - lpL);
                lpR += a * (White(rng) - lpR);
                hpL += 0.02f * (lpL - hpL);
                hpR += 0.02f * (lpR - hpR);
                ph += 500.0 * Math.Pow(110.0 / 500.0, p) / SR;
                float tone = (float)Math.Tanh(Saw(ph) * 1.3) * 0.08f * env;
                float tail = Mathf.Clamp01((dur - t) / 0.05f);
                l[i] = ((lpL - hpL) * 2.6f * env + tone) * tail;
                r[i] = ((lpR - hpR) * 2.6f * env + tone * 0.9f) * tail;
            }
            return Make("LR2_MusicDownlift", l, r, 0.80f);
        }

        private static float Pluck(float t, double hz)
        {
            if (t < 0f) return 0f;
            double ph = hz * t;
            float raw = Saw(ph) * 0.6f + (float)Math.Sin(2.0 * Math.PI * ph) * 0.4f;
            return (float)Math.Tanh(raw * 1.8f) * Mathf.Exp(-t * 6f) * Mathf.Clamp01(t / 0.002f);
        }

        /// <summary>1.3 s kill-streak accent: four plucks up a power chord (1, 3/2, 2, 3 times D3), then a chord hit with sub and a cymbal wash.</summary>
        private static AudioClip BuildStreak()
        {
            const float dur = 1.3f;
            int n = Mathf.RoundToInt(SR * dur);
            var l = new float[n];
            var r = new float[n];
            var rng = new System.Random(2114);
            float lp = 0f, hp = 0f;
            double[] ratios = { 1.0, 1.5, 2.0, 3.0 };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float run = 0f;
                for (int k = 0; k < ratios.Length; k++)
                    run += Pluck(t - k * 0.085f, RootHz * ratios[k]) * (0.55f + 0.15f * k);

                float dt = t - 0.36f;
                float hit = 0f;
                float wash = 0f;
                if (dt >= 0f)
                {
                    float chord = Saw(RootHz * 1.003 * dt) + Saw(RootHz * 1.5 * 0.997 * dt) * 0.8f + Saw(RootHz * 2.0 * dt) * 0.6f;
                    float sub = (float)Math.Sin(2.0 * Math.PI * (RootHz * 0.5) * dt) * Mathf.Exp(-dt * 5f);
                    hit = ((float)Math.Tanh(chord * 1.4f) * Mathf.Exp(-dt * 3.2f) * Mathf.Clamp01(dt / 0.004f) + sub * 0.8f) * 1.1f;
                    lp += 0.55f * (White(rng) - lp);
                    hp += 0.30f * (lp - hp);
                    wash = (lp - hp) * Mathf.Exp(-dt * 7f) * 1.5f;
                }
                float tail = Mathf.Clamp01((dur - t) / 0.08f);
                l[i] = (run + hit + wash) * tail;
                r[i] = (run * 0.92f + hit + wash * 0.8f) * tail;
            }
            return Make("LR2_MusicStreak", l, r, 0.85f);
        }

        /// <summary>2.2 s clutch accent: a 0.7 s noise swell, then a big hit (sub drop, saw power chord, crash) that rings out.</summary>
        private static AudioClip BuildClutch()
        {
            const float dur = 2.2f;
            const float hitAt = 0.7f;
            int n = Mathf.RoundToInt(SR * dur);
            var l = new float[n];
            var r = new float[n];
            var rng = new System.Random(2115);
            float lpL = 0f, lpR = 0f, crashHp = 0f, crashLp = 0f;
            double sub = 0.0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float swell = 0f, swellR = 0f;
                if (t < hitAt)
                {
                    float p = t / hitAt;
                    float a = Mathf.Lerp(0.05f, 0.50f, p);
                    lpL += a * (White(rng) - lpL);
                    lpR += a * (White(rng) - lpR);
                    swell = lpL * p * p * 1.6f;
                    swellR = lpR * p * p * 1.6f;
                }

                float dt = t - hitAt;
                float hit = 0f, crash = 0f;
                if (dt >= 0f)
                {
                    sub += Mathf.Lerp(70f, 33f, Mathf.Clamp01(dt * 3f)) / (double)SR;
                    float subV = (float)Math.Sin(2.0 * Math.PI * sub) * Mathf.Exp(-dt * 1.6f);
                    float chord = Saw(RootHz * 1.002 * dt) + Saw(RootHz * 1.5 * 0.998 * dt) * 0.8f
                                + Saw(RootHz * 2.0 * dt) * 0.7f + Saw(RootHz * 3.0 * dt) * 0.4f;
                    hit = (float)Math.Tanh(chord * 1.3f) * Mathf.Exp(-dt * 1.9f) * Mathf.Clamp01(dt / 0.003f) * 0.8f + subV * 1.1f;
                    crashLp += 0.60f * (White(rng) - crashLp);
                    crashHp += 0.25f * (crashLp - crashHp);
                    crash = (crashLp - crashHp) * Mathf.Exp(-dt * 3.5f) * 1.4f;
                }
                float tail = Mathf.Clamp01((dur - t) / 0.15f);
                l[i] = (swell + hit + crash) * tail;
                r[i] = (swellR + hit + crash * 0.85f) * tail;
            }
            return Make("LR2_MusicClutch", l, r, 0.85f);
        }
    }
}
