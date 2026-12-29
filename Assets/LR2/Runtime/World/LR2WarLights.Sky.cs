using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2WarLights
    {
        /// <summary>The war beyond the wall, in the dark weather: parachute flares that sink over the skyline, shelling far off that
        /// lights the low cloud, long tracers across the sky. No sound, far off, for the eye only. <c>-lr2NoWarSky</c> turns it off.</summary>
        private sealed partial class Runner
        {
            private void BuildSky()
            {
                if (LR2RunFlags.HasFlag("-lr2NoWarSky")) return;
                _things.Add(new Skyline());
                _things.Add(new ParaFlare { seed = 3, offset = 6f });
                _things.Add(new ParaFlare { seed = 11, offset = 27f });
                _things.Add(new Shelling { seed = 5 });
                _things.Add(new Shelling { seed = 17, offset = 3.1f });
                _things.Add(new Tracers { seed = 23 });
                _things.Add(new Tracers { seed = 41, offset = 4.4f });
            }
        }

        private static float Hash(int a, int b)
        {
            uint h = (uint)(a * 374761393 + b * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
        }

        /// <summary>The glow of a town burning beyond the skyline, and low cloud with a shape to it above: what stands in front of them
        /// is drawn against them.</summary>
        private sealed class Skyline : Thing
        {
            public override void Draw(Runner r, float t, float dt)
            {
                float dark = WeatherSystem.Night;
                if (dark < 0.2f) return;
                var fire = new Color(1f, 0.38f, 0.10f);
                for (int i = 0; i < 9; i++)
                {
                    float az = (i + 0.5f * Hash(i, 1)) * 0.698f, far = 185f, breath = 0.8f + 0.4f * Noise(t * 0.4f, i);
                    var out_ = new Vector3(Mathf.Sin(az), 0f, Mathf.Cos(az));
                    var side = new Vector3(out_.z, 0f, -out_.x);
                    float strong = Hash(i, 2);
                    r.Ground(out_ * far + Vector3.up * 8f, side * (45f + 25f * Hash(i, 3)), Vector3.up * (16f + 14f * strong), fire * (dark * breath * (0.10f + 0.34f * strong * strong)), Glow);
                }
                for (int i = 0; i < 22; i++)
                {
                    float az = i * 2.39996f + t * 0.0016f, high = 0.16f + 0.55f * Hash(i, 4), far = 195f;
                    var way = new Vector3(Mathf.Sin(az) * Mathf.Cos(high), Mathf.Sin(high), Mathf.Cos(az) * Mathf.Cos(high));
                    var side = new Vector3(Mathf.Cos(az), 0f, -Mathf.Sin(az));
                    var up = Vector3.Cross(way, side);
                    float wide = 40f + 45f * Hash(i, 5);
                    // most are grey, those low in the sky take the fire's colour from below
                    Color c = high < 0.3f && i % 2 == 0 ? new Color(0.30f, 0.17f, 0.09f) : new Color(0.17f, 0.165f, 0.155f);
                    r.Ground(way * far, side * wide, up * (wide * (0.32f + 0.2f * Hash(i, 6))), c * (dark * (0.35f + 0.8f * Hash(i, 7))), Cloud);
                }
            }
        }

        private sealed class ParaFlare : Thing
        {
            public int seed;
            public float offset;
            private const float Period = 41f, Burns = 24f;

            public override void Draw(Runner r, float t, float dt)
            {
                float dark = WeatherSystem.Night;
                if (dark < 0.4f) return;
                int round = Mathf.FloorToInt((t + offset) / Period);
                float u = t + offset - round * Period;
                if (u > Burns) return;
                float az = Hash(seed, round) * 6.2832f, far = 75f + 45f * Hash(seed, round + 100);
                Vector3 At(float s) => new Vector3(Mathf.Sin(az) * far + 2.5f * Mathf.Sin(s * 0.8f) + s * 0.7f, 46f - s * 1.15f, Mathf.Cos(az) * far + 1.5f * Mathf.Sin(s * 1.3f));
                float k = Mathf.Clamp01(u / 0.5f) * Mathf.Clamp01((Burns - u) / 4f) * (0.8f + 0.35f * Noise(t * 11f, seed));
                Color warm = new Color(1f, 0.83f, 0.56f);
                Vector3 p = At(u);
                r.Point(p, 0.3f, warm * (22f * k));
                r.Haze(p, 5f, warm * (1.3f * k));
                r.Haze(p, 30f, warm * (0.14f * k));
                // drops of burning stuff fall from it
                for (int i = 0; i < 5; i++)
                {
                    float d = Mathf.Repeat(t * 0.9f + i * 0.2f, 1f);
                    Vector3 q = p + new Vector3(Mathf.Sin(i * 2.4f), 0f, Mathf.Cos(i * 2.4f)) * (0.8f * d) + Vector3.down * (5f * d * d);
                    r.Line(q + Vector3.up * (1.4f * d), q, 0.07f, warm * (14f * k * (1f - d)), Core);
                }
                // its smoke, lit from below, up the way it came
                for (int i = 1; i <= 7 && u - i * 0.7f > 0f; i++)
                {
                    Vector3 a = At(u - (i - 1) * 0.7f) + Vector3.up * ((i - 1) * 0.9f), b = At(u - i * 0.7f) + Vector3.up * (i * 0.9f), over = (b - a) * 0.8f;      // long enough to run into each other
                    r.Line(a - over, b + over, 0.5f + i * 0.3f, warm * (0.55f * k / (1f + i * 0.45f)), Glow);
                }
            }
        }

        private sealed class Shelling : Thing
        {
            public int seed;
            public float offset;
            private const float Slot = 6.5f;

            public override void Draw(Runner r, float t, float dt)
            {
                float dark = WeatherSystem.Night;
                if (dark < 0.4f) return;
                int round = Mathf.FloorToInt((t + offset) / Slot);
                float u = t + offset - round * Slot;
                // the guns stand in one quarter of the sky and walk about in it
                float az = (seed * 47f + 70f * (Hash(seed, round) - 0.5f)) * Mathf.Deg2Rad;
                int hits = 1 + (int)(Hash(seed, round + 7) * 3f);
                float k = 0f;
                for (int i = 0; i < hits; i++)
                {
                    float at = 0.4f + i * (0.18f + 0.3f * Hash(seed + i, round));
                    if (u >= at) k = Mathf.Max(k, Mathf.Exp(-(u - at) / 0.16f) * (0.5f + 0.5f * Hash(seed, round * 5 + i)));
                }
                if (k < 0.01f) return;
                const float Far = 190f;
                var low = new Vector3(Mathf.Sin(az) * Far, 6f, Mathf.Cos(az) * Far);
                Vector3 side = new Vector3(Mathf.Cos(az), 0f, -Mathf.Sin(az));
                var orange = new Color(1f, 0.46f, 0.16f);
                r.Ground(low + Vector3.up * 4f, side * 55f, Vector3.up * 22f, orange * (1.5f * k), Glow);
                r.Ground(low + Vector3.up * 1f, side * 11f, Vector3.up * 6f, new Color(1f, 0.74f, 0.42f) * (5f * k), Glow);
                // the belly of the low cloud over it
                r.Ground(low * 0.85f + Vector3.up * 38f + side * ((Hash(seed, round + 3) - 0.5f) * 30f), side * 48f, Vector3.up * 16f, orange * (0.45f * k), Glow);
            }
        }

        private sealed class Tracers : Thing
        {
            public int seed;
            public float offset;
            private const float Slot = 8f, Fly = 1.7f;

            public override void Draw(Runner r, float t, float dt)
            {
                if (WeatherSystem.Night < 0.4f) return;
                int round = Mathf.FloorToInt((t + offset) / Slot);
                if (Hash(seed, round) < 0.3f) return;
                float u = t + offset - round * Slot;
                float az = Hash(seed, round + 1) * 6.2832f, far = 120f + 60f * Hash(seed, round + 2);
                var from = new Vector3(Mathf.Sin(az) * far, 2f, Mathf.Cos(az) * far);
                var side = new Vector3(Mathf.Cos(az), 0f, -Mathf.Sin(az)) * (Hash(seed, round + 3) < 0.5f ? 1f : -1f);
                Vector3 v = side * (30f + 30f * Hash(seed, round + 4)) + Vector3.up * (42f + 30f * Hash(seed, round + 5));
                Color c = Hash(seed, round + 6) < 0.5f ? new Color(1f, 0.30f, 0.08f) : new Color(1f, 0.62f, 0.16f);
                int shots = 5 + (int)(Hash(seed, round + 7) * 6f);
                Vector3 At(float s, int i) => from + (v + side * (Hash(seed + i, round) * 3f - 1.5f)) * s + Vector3.down * (8f * s * s);
                for (int i = 0; i < shots; i++)
                {
                    float s = u - i * 0.11f;
                    if (s <= 0f || s > Fly) continue;
                    float k = Mathf.Clamp01((Fly - s) * 3f);
                    r.Line(At(Mathf.Max(0f, s - 0.14f), i), At(s, i), 0.11f, c * (16f * k), Core);
                    r.Line(At(Mathf.Max(0f, s - 0.2f), i), At(s, i), 0.4f, c * (0.9f * k), Core);
                }
            }
        }
    }
}
