using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2WarLights
    {
        /// <summary>A slow and a fast wobble, 0..1, its own for every seed.</summary>
        private static float Noise(float t, int seed) => Mathf.PerlinNoise(t, seed * 0.737f + 0.31f);

        /// <summary>A lamp that will not burn right: mostly on, short drops and stutters.</summary>
        private static float Faulty(float t, int seed)
        {
            if (Noise(t * 0.55f, seed) < 0.68f) return 1f;
            return Noise(t * 17f, seed + 3) > 0.52f ? 1f : 0.08f;
        }

        private sealed class Fixture : Thing
        {
            public Vector3 at, look;
            public Color colour;
            public Lamp lamp;
            public float size = 0.12f, beam, reach = 8f;
            public int seed;
            public bool fault;

            public override void Draw(Runner r, float t, float dt)
            {
                float level = fault ? Faulty(t, seed) : 0.96f + 0.08f * Noise(t * 6f, seed);
                if (lamp != null) lamp.level = level;
                r.Glass(at, look, colour, size, level);
                if (beam > 0f) r.Shaft(at, look, reach, size, reach * 0.22f, colour, beam * level);
            }
        }

        private sealed partial class Runner
        {
            /// <summary>The glass of a lamp: hot when it looks at the eye, a small bright edge when seen from the side; a soft glow in
            /// the wet air round it.</summary>
            public void Glass(Vector3 at, Vector3 look, Color colour, float size, float level)
            {
                if (level <= 0.01f) return;
                Vector3 eye = _view - at;
                float d = eye.magnitude;
                float face = Mathf.Clamp01(Vector3.Dot(look, eye / Mathf.Max(0.01f, d)));
                Spot(at + eye / Mathf.Max(0.01f, d) * size * 0.8f, size * (0.45f + 0.55f * face), colour * (level * _hot * (6f + 34f * face * face)), Core);
                Spot(at + look * 0.2f, size * (4f + 6f * face), colour * (level * _night * (0.4f + 0.85f * face)), Glow);
            }

            private static readonly bool s_oneCard = LR2.Core.LR2RunFlags.HasFlag("-lr2NoSoftBeam");

            /// <summary>The light in the air before a lamp, where rain and dust hang.</summary>
            public void Shaft(Vector3 from, Vector3 way, float length, float wideA, float wideB, Color colour, float strength)
            {
                if (_night <= 0.05f) return;
                Vector3 eye = (_view - from).normalized;
                float along = Mathf.Abs(Vector3.Dot(eye, way));      // seen end on a flat card is a blade: fade it
                Color lit = colour * (strength * _night * (1f - along * along));
                if (s_oneCard) Streak(from, from + way * length, wideA, wideB, lit, Beam);
                // the whole width of a beam is lit, where the one card showed two thin lines of it: far weaker, and seen mainly where rain hangs in it
                else Fan(from, from + way * length, wideA, wideB, lit * Mathf.Lerp(0.14f, 0.28f, WeatherSystem.Instance != null ? WeatherSystem.Instance.EffectiveRain : 0f), Beam);
            }
        }

        private sealed class BulbString : Thing
        {
            public Vector3[] bulbs;
            public int dead, bad;

            public override void Draw(Runner r, float t, float dt)
            {
                float sway = 0.93f + 0.14f * Noise(t * 2.3f, bad);
                for (int i = 0; i < bulbs.Length; i++)
                {
                    if (i == dead) continue;
                    float level = i == bad ? Faulty(t, i) : sway;
                    r.Bulb(bulbs[i], Tungsten, level);
                }
            }
        }

        private sealed partial class Runner
        {
            public void Bulb(Vector3 at, Color colour, float level)
            {
                Vector3 eye = (_view - at).normalized;
                Spot(at + eye * 0.06f, 0.038f, colour * (26f * level * _hot), Core);
                Spot(at + eye * 0.16f, 0.36f, colour * (1.1f * level * _night), Glow);
            }

            public void Point(Vector3 at, float size, Color colour) => Spot(at, size, colour * _hot, Core);
            public void Haze(Vector3 at, float size, Color colour) => Spot(at, size, colour * _night, Glow);
            public void Line(Vector3 a, Vector3 b, float wide, Color colour, int cell) => Streak(a, b, wide, wide, colour * _hot, cell);
            public void Ground(Vector3 at, Vector3 x, Vector3 y, Color colour, int cell) => Flat(at, x, y, colour, cell);
        }

        private sealed class Turning : Thing
        {
            public Vector3 at;
            public Color colour;
            public Lamp lamp;
            public float phase, speed;

            public override void Draw(Runner r, float t, float dt)
            {
                float a = t * speed + phase;
                var way = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                lamp.dir = (way + Vector3.down * 0.34f).normalized;
                r.Glass(at, way, colour, 0.065f, 0.7f);
                r.Glass(at, -way, colour, 0.065f, 0.25f);
                r.Shaft(at, lamp.dir, 4.5f, 0.08f, 0.9f, colour, 0.5f);
                r.Shaft(at, -way, 2.5f, 0.06f, 0.5f, colour, 0.2f);
            }
        }

        private sealed class Winker : Thing
        {
            public Vector3 at;
            public Color colour;
            public float period, offset;

            public override void Draw(Runner r, float t, float dt)
            {
                if (Mathf.Repeat(t + offset, period) > 0.35f) return;
                r.Point(at, 0.14f, colour * 30f);
                r.Haze(at, 1.3f, colour * 1.4f);
            }
        }

        private sealed class Blaze : Thing
        {
            public Vector3 at;
            public float height, width;
            public Lamp lamp;
            public int seed;

            public override void Draw(Runner r, float t, float dt)
            {
                float k = 0.65f + 0.45f * Noise(t * 3.1f, seed) + 0.3f * Noise(t * 9f, seed + 1) - 0.15f;
                lamp.level = k;
                // the air and the smoke round a fire take its colour
                r.Haze(at + Vector3.up * (height * 0.6f), height * 1.15f, Fire * (0.26f * k));
                r.Haze(at + Vector3.up * (height * 0.35f), height * 0.45f, Fire * (0.55f * k));
            }
        }

        private sealed class Flare : Thing
        {
            public Vector3 at;
            public Color colour;
            public Lamp lamp;
            public float offset;
            private const float Period = 38f, Burns = 17f;

            public override void Draw(Runner r, float t, float dt)
            {
                float u = Mathf.Repeat(t + offset + 14f, Period);
                float on = u < Burns ? Mathf.Clamp01(u / 0.3f) * Mathf.Clamp01((Burns - u) / 2.5f) : 0f;
                float k = on * (0.7f + 0.6f * Noise(t * 14f, (int)offset + 4));
                lamp.level = k;
                if (k <= 0.01f) return;
                Color hot = Color.Lerp(colour, Color.white, 0.4f);
                r.Point(at + Vector3.up * 0.03f, 0.055f * (0.8f + 0.5f * k), hot * (44f * k));
                r.Haze(at + Vector3.up * 0.12f, 0.6f, colour * (2.4f * k));
                // sparks that spit out and fall
                for (int i = 0; i < 6; i++)
                {
                    float p = Mathf.Repeat(t * 3.1f + i * 0.173f, 1f);
                    int n = Mathf.FloorToInt(t * 3.1f + i * 0.173f) * 7 + i;
                    float a = Noise(n * 0.71f, i) * 19f, up = 0.6f + Noise(n * 0.33f, i + 2);
                    var v = new Vector3(Mathf.Cos(a) * 0.55f, up, Mathf.Sin(a) * 0.55f) * 0.55f;
                    Vector3 q = at + v * p + Vector3.down * (0.55f * p * p);
                    Vector3 q0 = at + v * Mathf.Max(0f, p - 0.07f) + Vector3.down * (0.55f * (p - 0.07f) * (p - 0.07f));
                    r.Line(q0, q, 0.006f, colour * (22f * k * (1f - p)), Core);
                }
            }
        }

        private sealed class Molten : Thing
        {
            public Vector3 at, along, across;
            public Lamp lamp;
            public int seed;

            public override void Draw(Runner r, float t, float dt)
            {
                float k = 0.85f + 0.3f * Noise(t * 0.7f, seed);
                lamp.level = k;
                var deep = new Color(1f, 0.20f, 0.02f);
                var hot = new Color(1f, 0.52f, 0.10f);
                for (int i = -1; i <= 1; i++)
                {
                    float w = i == 0 ? 1f : 0.65f;
                    Vector3 c = at + along * (i * 0.75f) - across * (Noise(i * 3.1f, seed) * 0.12f);
                    r.Ground(c, along * (0.75f * w), across * (0.28f * w), deep * (1.7f * k), Crack);
                    r.Ground(c + Vector3.up * 0.004f, along * (0.4f * w), across * (0.16f * w), hot * (3.6f * k * Noise(t * 1.7f, seed + i)), Crack);
                }
                r.Haze(at + Vector3.up * 0.2f, 0.7f, deep * (0.5f * k));
            }
        }

        private sealed class Neon : Thing
        {
            public Vector3 at, right;
            public string text;
            public Color colour;
            public Lamp lamp;
            public int dead, bad;

            // strokes of each letter in a box 1 wide and 2 high: x0 y0 x1 y1
            private static readonly float[] H = { 0, 0, 0, 2, 1, 0, 1, 2, 0, 1, 1, 1 },
                O = { 0, .25f, 0, 1.75f, 1, .25f, 1, 1.75f, .25f, 2, .75f, 2, .25f, 0, .75f, 0, 0, 1.75f, .25f, 2, .75f, 2, 1, 1.75f, 0, .25f, .25f, 0, .75f, 0, 1, .25f },
                Tee = { 0, 2, 1, 2, .5f, 0, .5f, 2 }, E = { 0, 0, 0, 2, 0, 2, 1, 2, 0, 1, .7f, 1, 0, 0, 1, 0 }, L = { 0, 0, 0, 2, 0, 0, 1, 0 }, Other = { 0, 0, 1, 2 };
            private static float[] Strokes(char c) => c == 'H' ? H : c == 'O' ? O : c == 'T' ? Tee : c == 'E' ? E : c == 'L' ? L : Other;

            public override void Draw(Runner r, float t, float dt)
            {
                float step = 0.5f, size = 0.3f;
                float first = -(text.Length - 1) * step * 0.5f, lit = 0f;
                for (int i = 0; i < text.Length; i++)
                {
                    float level = i == dead ? 0f : i == bad ? Faulty(t * 1.3f, 71) : 0.97f + 0.06f * Noise(t * 8f, i);
                    lit += level;
                    Vector3 foot = at + right * (first + i * step - size * 0.5f) + Vector3.down * (size * 0.9f);
                    var s = Strokes(text[i]);
                    for (int k = 0; k < s.Length; k += 4)
                    {
                        Vector3 a = foot + right * (s[k] * size) + Vector3.up * (s[k + 1] * size * 0.9f);
                        Vector3 b = foot + right * (s[k + 2] * size) + Vector3.up * (s[k + 3] * size * 0.9f);
                        Vector3 d = (b - a).normalized * 0.02f;
                        // a dead tube still shows as a dull line
                        r.Line(a - d, b + d, 0.022f, level > 0.02f ? colour * (18f * level) : colour * 0.05f, Core);
                    }
                    if (level > 0.02f) r.Haze(foot + right * (size * 0.5f) + Vector3.up * (size * 0.9f), 0.55f, colour * (0.45f * level));
                }
                lamp.level = lit / text.Length;
            }
        }

        private sealed class Runway : Thing
        {
            public Vector3[] at;

            public override void Draw(Runner r, float t, float dt)
            {
                int running = Mathf.FloorToInt(t * 7f) % (at.Length + 6);
                for (int i = 0; i < at.Length; i++)
                {
                    float k = i == running ? 2.6f : 1f;
                    Color c = i % 7 == 3 ? Red : Amber;
                    r.Point(at[i], 0.035f, c * (12f * k));
                    r.Haze(at[i] + Vector3.up * 0.05f, 0.24f, c * (0.8f * k));
                }
            }
        }

        private sealed class Sweep : Thing
        {
            public Vector3 at;
            public float phase, strong = 1f;

            public override void Draw(Runner r, float t, float dt)
            {
                float yaw = Mathf.Sin(t * 0.17f + phase) * 70f + Mathf.Atan2(-at.x, -at.z) * Mathf.Rad2Deg;
                float pitch = 38f + 20f * Mathf.Sin(t * 0.11f + phase * 2.3f);
                Vector3 way = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
                r.Glass(at, way, Mercury, 0.6f, 1f);
                r.Shaft(at, way, 130f, 0.7f, 9f, Mercury, 0.5f * strong);
                r.Shaft(at, way, 70f, 0.4f, 2.4f, Mercury, 0.55f * strong);
            }
        }

        private struct Room
        {
            public Vector3 at, side;
            public bool fire, cold;
            public int seed;
        }

        private sealed class Windows : Thing
        {
            public Room[] rooms;

            public override void Draw(Runner r, float t, float dt)
            {
                for (int i = 0; i < rooms.Length; i++)
                {
                    var w = rooms[i];
                    float k = w.fire ? 0.5f + Noise(t * 4f, w.seed) : w.cold ? 0.6f * Faulty(t * 0.6f, w.seed) : 0.9f;
                    Color c = w.fire ? Fire * 2.4f : w.cold ? Mercury * 0.55f : Tungsten * 1.1f;
                    r.Ground(w.at, w.side * 0.8f, Vector3.up * 0.9f, c * (k * Mathf.Lerp(0.25f, 1f, WeatherSystem.Night)), Glow);
                    r.Ground(w.at, w.side * 0.45f, Vector3.up * 0.55f, c * (0.8f * k * Mathf.Lerp(0.25f, 1f, WeatherSystem.Night)), Core);
                }
            }
        }
    }
}
