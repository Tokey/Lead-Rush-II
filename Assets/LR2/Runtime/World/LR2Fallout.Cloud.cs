using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// The shape of the dust of a blow, by time alone (numbers only, drawn and measured outside the game). Three things at once: a cloud that
    /// goes up 6 to 10 m over the blow within two and a half seconds, a wall of dust some 4 to 6 m high that rolls out 15 to 25 m over the
    /// ground and slows down, and thinner dust behind it. From the third second on all of it sinks and thins out; what then hangs in the air is the haze.
    /// </summary>
    internal static class LR2FalloutCloud
    {
        public const int Rays = 24;

        internal struct Puff
        {
            public Vector3 from, dir;
            public float reach, born, size, alpha, high, hold, thins, life, shade;
            public float falls;                  // water: metres a second squared
            public uint look;
            public Color own;                    // alpha 0: the dust of the place
        }

        // the pictures of the sheet (4 x 4, from the top left) that are full: the thin ones cost the same and show half as much
        private static readonly int[] s_full = { 0, 1, 5, 7, 8, 10, 12, 13 };
        public static int Picture(uint look) => s_full[(look * 2654435761u >> 9) % (uint)s_full.Length];

        private static float R(int seed, int n, float a, float b) => Mathf.Lerp(a, b, LR2ShellMesh.Rnd(seed, n, 5171));

        /// <summary>How far the dust can go in a direction: <paramref name="free"/> has a distance for each of <see cref="Rays"/>.</summary>
        private static float Free(float[] free, float angle)
        {
            int ray = Mathf.RoundToInt(Mathf.Repeat(angle, Mathf.PI * 2f) / (Mathf.PI * 2f) * Rays) % Rays;
            return Mathf.Min(free[ray], Mathf.Min(free[(ray + 1) % Rays], free[(ray + Rays - 1) % Rays]) + 1.5f);
        }

        /// <param name="low">Free way at the height of a knee, <paramref name="over"/>: over a man's head (what stands lower is rolled over).</param>
        public static void Make(List<Puff> to, int most, Vector3 at, Vector3 along, Vector3 push, float power, float much, int seed, float born, float[] low, float[] over)
        {
            float far = Mathf.Lerp(10f, 25f, power), big = Mathf.Lerp(0.72f, 1f, power);
            // the wall of dust: every third puff rides on the others
            int n = Mathf.RoundToInt(Mathf.Lerp(15f, 33f, power));
            for (int i = 0; i < n && to.Count < most; i++)
            {
                float a = (i + R(seed, i, -0.4f, 0.4f)) * Mathf.PI * 2f / n;
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                bool upper = i % 3 == 2;
                float free = Free(upper ? over : low, a), hop = Free(over, a);
                float want = far * R(seed, i + 100, 0.6f, 1f) * (upper ? 0.8f : 1f) * (1f + 0.25f * Vector3.Dot(dir, push)), size = big * R(seed, i + 300, 6.2f, 8.8f);
                // over a crate or a barrier it rolls, a wall stops it: there it goes up along it
                bool rolls = !upper && free < want && hop > free + 2f;
                float reach = Mathf.Min(want, Mathf.Max(0.4f, (rolls ? hop : free) - size * 0.2f)), stopped = Mathf.Clamp01(1f - reach / Mathf.Max(1f, want));
                to.Add(new Puff
                {
                    from = at + along * R(seed, i + 200, -0.9f, 0.9f), dir = dir, reach = reach, born = born + (upper ? 0.12f : 0f), size = size,
                    high = (upper ? R(seed, i + 220, 2.6f, 4.8f) : R(seed, i + 220, -0.1f, 0.35f)) * big + 2.2f * stopped + (rolls ? 0.6f : 0f), alpha = 0.95f * much,
                    hold = R(seed, i + 240, 3.1f, 4.2f), thins = 1f, life = 9f, shade = R(seed, i + 400, 0.86f, 1.06f), look = (uint)(seed * 31 + i * 7919 + 1)
                });
            }
            // the cloud over the blow
            int up = Mathf.RoundToInt(Mathf.Lerp(7f, 18f, power));
            for (int i = 0; i < up && to.Count < most; i++)
            {
                float k = (i + 0.5f) / up;
                to.Add(new Puff
                {
                    from = at + along * R(seed, i + 500, -1.1f, 1.1f) + Vector3.up * 0.3f, dir = new Vector3(R(seed, i + 540, -1f, 1f), 0f, R(seed, i + 560, -1f, 1f)),
                    reach = Mathf.Lerp(3.6f, 1.6f, k) * big, born = born + 0.1f * k, size = big * R(seed, i + 580, 5f, 7.6f), high = Mathf.Lerp(0.3f, 8.2f, k) * big, alpha = 0.95f * much,
                    hold = Mathf.Lerp(3f, 4.2f, k), thins = 1.3f, life = 10f, shade = R(seed, i + 620, 0.9f, 1.06f), look = (uint)(seed * 37 + i * 6007 + 3)
                });
            }
            // and what is left in the air between the two
            int fill = Mathf.RoundToInt(Mathf.Lerp(3f, 9f, power));
            for (int i = 0; i < fill && to.Count < most; i++)
            {
                float a = i * 2.39996f + seed;
                to.Add(new Puff
                {
                    from = at, dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)), reach = Mathf.Min(far * R(seed, i + 700, 0.25f, 0.6f), Mathf.Max(0.4f, Free(over, a) - 1.5f)), born = born + 0.3f,
                    size = big * R(seed, i + 720, 6.4f, 8.4f), high = R(seed, i + 740, 0.1f, 1.8f), alpha = 0.6f * much, hold = 3f, thins = 1.4f, life = 9f, shade = 1f,
                    look = (uint)(seed * 41 + i * 5003 + 7)
                });
            }
        }

        /// <summary>Where a puff is <paramref name="t"/> seconds after its birth, how large (the picture; what one sees of it is a good half)
        /// and how thick. False: nothing to draw.</summary>
        public static bool At(in Puff p, float t, float wind, out Vector3 at, out float size, out float alpha)
        {
            at = p.from;
            size = 0f;
            alpha = 0f;
            if (t <= 0f || t >= p.life) return false;
            alpha = p.alpha * Mathf.Clamp01(t / 0.14f) * (t < p.hold ? 1f : Mathf.Exp(-(t - p.hold) / p.thins)) * Mathf.Clamp01((p.life - t) / 3f);
            // what is hardly there costs as much as what hides a house: it goes a little sooner
            alpha = (alpha - 0.05f) * 1.05f;
            if (alpha < 0.004f) return false;
            size = p.size * (0.34f + 0.66f * (1f - Mathf.Exp(-t / 0.75f))) * (1f + 0.022f * t);
            // it falls back slowly once nothing drives it any more
            float rise = p.high * (1f - Mathf.Exp(-t / 0.7f)) * (1f - 0.45f * Mathf.SmoothStep(0f, 1f, (t - 2.8f) / 7f));
            // the far ones go on rolling for some three seconds
            at += p.dir * (p.reach * (1f - Mathf.Exp(-t / (0.95f + 0.02f * p.reach)))) + Vector3.up * (size * 0.09f + rise - 0.5f * p.falls * t * t);
            if (t > 2f) at.x += wind * 0.4f * (t - 2f);
            return true;
        }
    }
}
