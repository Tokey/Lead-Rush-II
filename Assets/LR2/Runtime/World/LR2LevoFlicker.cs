using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-23: a thunderstorm goes on flickering after its bolt. Four to six softer flashes inside the cloud, spread over the fall that the bolt
    /// set off: one as the thing starts to tip, one just before it hits the ground, one or two while the dust rolls out. On the dark
    /// maps they are what shows the fall. When, how strong and from where is drawn from the seed of the fall and read from the time since the
    /// bolt alone, so a replay and a jump in it show the same ones. Numbers only, checked outside the game; <see cref="LR2StormFx"/>
    /// draws them and lets the thunder follow.
    /// </summary>
    internal static class LR2LevoFlicker
    {
        public struct Flash
        {
            public float at, length, strength;   // seconds after the bolt; 0.06 to 0.18 s; share of the bolt's light, 0.25 to 0.45
            public float again;                  // the second pulse so much later, 0: none
            public float turn, metres;           // degrees off the storm's direction; how far off (its thunder)
        }

        private const float Rise = 0.22f, Second = 0.72f;
        private static readonly List<Flash> s_all = new List<Flash>(6);
        private static LR2BigThing s_of;
        private static float s_heard;

        /// <summary>Picture runs: this one is held at its peak, -1 none.</summary>
        public static int Show = -1;
        public static IReadOnlyList<Flash> All => s_all;
        /// <summary>Where the storm stands (far off, behind the thing) and the place that it shows.</summary>
        public static Vector3 Storm { get; private set; }
        public static Vector3 Lands { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { End(); Show = -1; }

        private static float R(int seed, int n, float a, float b) => Mathf.Lerp(a, b, LR2ShellMesh.Rnd(seed, n, 773));

        /// <param name="tips">When it starts to tip. <paramref name="hits"/>: when its large parts land, in order.</param>
        public static void Plan(List<Flash> to, int seed, float tips, List<float> hits)
        {
            to.Clear();
            float first = hits.Count > 0 ? hits[0] : tips + 3f, last = hits.Count > 0 ? hits[hits.Count - 1] : first;
            void Add(int n, float at, float low, float high, float shortest, bool twice) => to.Add(new Flash
            {
                at = at, strength = R(seed, n, low, high), length = R(seed, n + 1, shortest, 0.18f), again = twice ? R(seed, n + 2, 0.15f, 0.26f) : 0f,
                turn = R(seed, n + 3, -26f, 26f), metres = R(seed, n + 4, 1000f, 2300f)
            });
            Add(0, tips + R(seed, 5, 0.30f, 0.55f), 0.38f, 0.44f, 0.14f, true);
            if (first - tips > 2.2f) Add(10, Mathf.Lerp(tips, first, R(seed, 15, 0.52f, 0.64f)), 0.28f, 0.36f, 0.08f, false);
            // its peak falls into the last tenth of a second before the blow, the second pulse into the first dust
            Add(20, first - R(seed, 25, 0.08f, 0.13f), 0.41f, 0.45f, 0.16f, true);
            if (last - first > 1.2f) Add(30, last - R(seed, 35, 0.08f, 0.13f), 0.34f, 0.42f, 0.12f, false);
            Add(40, last + R(seed, 45, 1.3f, 2.0f), 0.32f, 0.40f, 0.12f, LR2ShellMesh.Rnd(seed, 46, 773) < 0.5f);
            Add(50, last + R(seed, 55, 3.7f, 5.4f), 0.25f, 0.33f, 0.06f, false);
        }

        public static float Peak(in Flash f) => f.at + f.length * Rise;

        private static float Pulse(float t, float length)
        {
            float u = t / length;
            if (u <= 0f || u >= 1f) return 0f;
            if (u < Rise) return Mathf.SmoothStep(0f, 1f, u / Rise);
            float down = 1f - (u - Rise) / (1f - Rise);
            return down * Mathf.Sqrt(down);
        }

        /// <summary>Its light so many seconds after the bolt.</summary>
        public static float Of(in Flash f, float t)
        {
            float k = Pulse(t - f.at, f.length);
            if (f.again > 0f) k = Mathf.Max(k, Second * Pulse(t - f.at - f.again, f.length * 0.8f));
            return k * f.strength;
        }

        // ------------------------------------------------------------------------------------------------ the one that runs

        public static void Begin(LR2BigThing of, int seed, float tips, List<float> hits, Vector3 lands)
        {
            Plan(s_all, seed, tips, hits);
            s_of = of;
            s_heard = -1f;
            Vector3 out_ = of.Foot;
            out_.y = 0f;
            Storm = out_.normalized * 700f;
            Lands = lands;
        }

        public static void End()
        {
            s_all.Clear();
            s_of = null;
        }

        /// <summary>The light of now and whose it is.</summary>
        public static float Now(out int which)
        {
            which = -1;
            if (s_all.Count == 0) return 0f;
            if (s_of == null) { End(); return 0f; }
            if (Show >= 0 && Show < s_all.Count) { which = Show; return s_all[Show].strength; }
            float t = s_of.Seconds, most = 0f;
            for (int i = 0; i < s_all.Count; i++)
            {
                float k = Of(s_all[i], t);
                if (k > most) { most = k; which = i; }
            }
            return most;
        }

        /// <summary>A flash that has begun since the last call (its thunder is on the way), -1 none. After a jump the ones before it are left out.</summary>
        public static int Thunders()
        {
            if (s_all.Count == 0 || s_of == null) return -1;
            float t = s_of.Seconds, was = s_heard;
            s_heard = t;
            if (was < 0f || t - was > 0.6f) return -1;
            for (int i = 0; i < s_all.Count; i++) if (s_all[i].at > was && s_all[i].at <= t) return i;
            return -1;
        }
    }
}
