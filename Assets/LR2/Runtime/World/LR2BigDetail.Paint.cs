using System;
using System.Threading.Tasks;
using UnityEngine;

namespace LR2.World
{
    internal static partial class LR2BigDetail
    {
        // ------------------------------------------------------------------------------------------------ noise

        private static float Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 144665);
            h = (h ^ (h >> 13)) * 1274126177u;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }

        /// <summary>Value noise that repeats after <paramref name="px"/> by <paramref name="py"/> cells; u and v run 0..1 over it.</summary>
        internal static float Noise(float u, float v, int px, int py, int seed)
        {
            float x = u * px, y = v * py;
            int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y);
            float a = x - i, b = y - j;
            a = a * a * (3f - 2f * a); b = b * b * (3f - 2f * b);
            int i0 = ((i % px) + px) % px, i1 = (i0 + 1) % px, j0 = ((j % py) + py) % py, j1 = (j0 + 1) % py;
            float p = Hash(i0, j0, seed), q = Hash(i1, j0, seed), r = Hash(i0, j1, seed), s = Hash(i1, j1, seed);
            return p + (q - p) * a + (r - p) * b + (p - q - r + s) * a * b;
        }

        internal static float Fbm(float u, float v, int px, int py, int seed)
        {
            float sum = 0f, amp = 0.5f;
            for (int o = 0; o < 4; o++, amp *= 0.5f, px *= 2, py *= 2) sum += amp * Noise(u, v, px, py, seed + o * 17);
            return sum / 0.9375f;
        }

        private static float Step(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        // ------------------------------------------------------------------------------------------------ a surface being painted

        /// <summary>
        /// Colour, height, smoothness and metal of a surface, in metres. x runs right and y up, as the mesh lays it. It wraps round
        /// in x and, for a tile, in y.
        /// </summary>
        internal sealed class Sheet
        {
            public readonly int w, h;
            public readonly float wide, tall;     // metres
            public Color32[] colour;
            public float[] high, smooth, metal, ao;

            public Sheet(int w, int h, float wide, float tall)
            {
                this.w = w; this.h = h; this.wide = wide; this.tall = tall;
            }

            /// <summary>Its memory, taken where it is painted: a large sheet's in the main thread costs a frame.</summary>
            public void Take()
            {
                colour = new Color32[w * h];
                high = new float[w * h]; smooth = new float[w * h]; metal = new float[w * h]; ao = new float[w * h];
            }

            public float Px => wide / w;
            public float Py => tall / h;
            private int Index(int x, int y) => ((y % h + h) % h) * w + (x % w + w) % w;

            public void Blend(int i, Color c, float a)
            {
                if (a <= 0f) return;
                var was = colour[i];
                a = Mathf.Min(a, 1f);
                colour[i] = new Color32((byte)(was.r + (c.r * 255f - was.r) * a), (byte)(was.g + (c.g * 255f - was.g) * a), (byte)(was.b + (c.b * 255f - was.b) * a), 255);
            }

            /// <summary>Calls with every pixel of a box of metres: index, and the distance from its middle.</summary>
            public void Around(float u, float v, float rx, float ry, Action<int, float, float> at)
            {
                int cx = Mathf.RoundToInt(u / Px), cy = Mathf.RoundToInt(v / Py), nx = Mathf.CeilToInt(rx / Px), ny = Mathf.CeilToInt(ry / Py);
                for (int y = -ny; y <= ny; y++)
                    for (int x = -nx; x <= nx; x++) at(Index(cx + x, cy + y), x * Px, y * Py);
            }

            /// <summary>A run of rust or water down from (u, v): narrow, wandering a little, fading out.</summary>
            public void Run(float u, float v, float width, float length, Color c, float strength, int seed, float gloss = -1f)
            {
                int n = Mathf.CeilToInt(length / Py);
                for (int k = 0; k < n; k++)
                {
                    float t = k / (float)n, y = v - k * Py;
                    float x = u + (Noise(t * 3f, 0.3f, 64, 64, seed) - 0.5f) * width * 1.6f, wd = width * (1f - 0.45f * t);
                    float fade = strength * (1f - t) * (1f - t * 0.3f) * (0.65f + 0.7f * Noise(t * 9f, 0.7f, 64, 64, seed + 1));
                    int half = Mathf.CeilToInt(wd / Px);
                    int cx = Mathf.RoundToInt(x / Px), cy = Mathf.RoundToInt(y / Py);
                    for (int q = -half; q <= half; q++)
                    {
                        float d = Mathf.Abs(q * Px) / Mathf.Max(Px, wd);
                        float a = fade * Mathf.Clamp01(1f - d * d) * (0.55f + 0.9f * Noise((x + q * Px) * 7f, y * 1.5f, 512, 512, seed + 2));
                        int i = Index(cx + q, cy);
                        Blend(i, c, a);
                        if (gloss >= 0f) smooth[i] = Mathf.Lerp(smooth[i], gloss, a);
                        metal[i] *= 1f - a;
                    }
                }
            }

            /// <summary>A round bead: rivet or bolt head, <paramref name="up"/> metres high.</summary>
            public void Bead(float u, float v, float r, float up) =>
                Around(u, v, r, r, (i, x, y) =>
                {
                    float d = (x * x + y * y) / (r * r);
                    if (d < 1f) high[i] += up * Mathf.Sqrt(1f - d);
                });

            /// <summary>A round that went through: dark hole, bright torn lip, a ring where the paint flew off, water and rust below.</summary>
            public void BulletHole(float u, float v, float r, Photo rust, int seed)
            {
                Around(u, v, r * 5f, r * 5f, (i, x, y) =>
                {
                    float d = Mathf.Sqrt(x * x + y * y) / r;
                    float jag = 0.7f + 0.6f * Noise(Mathf.Atan2(y, x) * 0.6f + 2f, d * 0.2f, 24, 24, seed);
                    float ring = d / jag;
                    if (ring < 1f) { colour[i] = new Color32(9, 7, 6, 255); high[i] -= 0.012f; smooth[i] = 0.05f; ao[i] = 0.25f; metal[i] = 0f; }
                    else if (ring < 1.7f) { Blend(i, new Color(0.55f, 0.52f, 0.49f), 0.9f); smooth[i] = 0.55f; metal[i] = 0.85f; high[i] += 0.005f * (1.7f - ring); }
                    else if (ring < 3.6f)
                    {
                        float a = Step(3.6f, 1.9f, ring);
                        var p = rust.At(u + x + 0.7f, v + y);
                        Blend(i, new Color(p.r / 320f, p.g / 340f, p.b / 360f), a);
                        high[i] -= 0.0012f * a; metal[i] *= 1f - a; smooth[i] = Mathf.Lerp(smooth[i], 0.15f, a);
                    }
                });
                Run(u, v - r, r * 1.6f, 0.35f + 1.3f * Hash(seed, 3, 5), new Color(0.23f, 0.11f, 0.05f), 0.85f, seed);
                Run(u + r * 0.5f, v - r, r * 0.7f, 0.5f + 0.9f * Hash(seed, 4, 5), new Color(0.07f, 0.06f, 0.05f), 0.7f, seed + 9, 0.7f);
            }

            public Color32[] Normals()
            {
                var n = new Color32[w * h];
                float dx = 0.5f / Px, dy = 0.5f / Py;
                Parallel.For(0, h, Some, y =>
                {
                    for (int x = 0; x < w; x++)
                    {
                        float a = (high[Index(x + 1, y)] - high[Index(x - 1, y)]) * dx, b = (high[Index(x, y + 1)] - high[Index(x, y - 1)]) * dy;
                        a = Mathf.Clamp(a, -2.5f, 2.5f); b = Mathf.Clamp(b, -2.5f, 2.5f);
                        float l = 1f / Mathf.Sqrt(a * a + b * b + 1f);
                        n[y * w + x] = new Color32((byte)(127.5f - a * l * 127.5f), (byte)(127.5f - b * l * 127.5f), (byte)(127.5f + l * 127.5f), 255);
                    }
                });
                return n;
            }

            public Color32[] Mask()
            {
                var m = new Color32[w * h];
                for (int i = 0; i < m.Length; i++)
                    m[i] = new Color32((byte)(Mathf.Clamp01(metal[i]) * 255f), (byte)(Mathf.Clamp01(ao[i]) * 255f), 255, (byte)(Mathf.Clamp01(smooth[i]) * 255f));
                return m;
            }
        }

        // ------------------------------------------------------------------------------------------------ paint over steel

        /// <summary>The coat every steel thing here starts from: faded paint, chipped to primer and rust, pitted where the rust is.
        /// <paramref name="rusted"/> 0..1 is how much is gone; <paramref name="more"/> adds to it at a place (metres).</summary>
        internal static void Coat(Sheet s, Photo rust, Color paint, float rusted, int seed, Func<float, float, float> more = null)
        {
            int px = Mathf.Max(2, Mathf.RoundToInt(s.wide)), py = Mathf.Max(2, Mathf.RoundToInt(s.tall));
            Parallel.For(0, s.h, Some, y =>
            {
                float v = (y + 0.5f) * s.Py, fv = v / s.tall;
                for (int x = 0; x < s.w; x++)
                {
                    float u = (x + 0.5f) * s.Px, fu = u / s.wide;
                    int i = y * s.w + x;
                    var p = rust.Over(u + seed * 0.37f, v + seed * 0.11f, s.Px);
                    float lum = (p.r * 0.3f + p.g * 0.59f + p.b * 0.11f) / 255f;
                    // chalked and patchy: the sun took more of the colour here than there
                    float fade = Fbm(fu, fv, px, py, seed + 1), grime = Fbm(fu, fv, px * 3, py * 3, seed + 2);
                    float grey = paint.r * 0.3f + paint.g * 0.59f + paint.b * 0.11f;
                    var c = Color.Lerp(paint, new Color(grey * 1.25f, grey * 1.23f, grey * 1.2f), Step(0.42f, 0.75f, fade) * 0.6f);
                    float k = 0.8f + 0.34f * grime + (lum - 0.25f) * 0.5f;
                    c = new Color(c.r * k, c.g * k, c.b * k);
                    float sm = 0.34f - 0.18f * grime;
                    // where it has gone: in blotches with hard, broken edges
                    float amount = rusted + (more != null ? more(u, v) : 0f);
                    float blot = Fbm(fu, fv, px * 2, py * 2, seed + 3) * 0.68f + Fbm(fu, fv, px * 14, py * 14, seed + 4) * 0.22f + Noise(fu, fv, px * 48, py * 48, seed + 6) * 0.1f + (lum - 0.25f) * 0.25f;
                    float edge = 0.78f - amount * 0.62f;
                    float soft = Mathf.Max(0.01f, s.Px * 1.5f);      // no sharper than the sheet can hold
                    float gone = Step(edge - soft * 0.5f, edge + soft, blot);
                    float primer = Step(edge - 0.035f, edge - 0.02f, blot) * (1f - gone);
                    float halo = Step(edge - 0.11f, edge, blot) * (1f - gone);
                    var rc = new Color(p.r / 255f * 1.12f, p.g / 255f * 0.98f, p.b / 255f * 0.88f);
                    float deep = Fbm(fu, fv, px * 6, py * 6, seed + 5);
                    rc = Color.Lerp(rc, new Color(0.62f, 0.27f, 0.09f), Step(0.55f, 0.8f, deep) * 0.45f);
                    rc = Color.Lerp(rc, new Color(0.14f, 0.08f, 0.055f), Step(0.45f, 0.2f, deep) * 0.6f);
                    c = Color.Lerp(c, new Color(0.45f, 0.2f, 0.09f), halo * 0.55f);
                    c = Color.Lerp(c, new Color(0.56f, 0.53f, 0.46f), primer * 0.8f);
                    c = Color.Lerp(c, rc, gone);
                    s.colour[i] = (Color32)c;
                    s.high[i] = (1f - gone) * 0.0022f + gone * (lum - 0.25f) * 0.006f + (grime - 0.5f) * 0.0006f;
                    s.smooth[i] = Mathf.Lerp(sm, 0.16f + 0.12f * lum, gone);
                    s.metal[i] = gone * 0.25f * (1f - deep);
                    s.ao[i] = 1f;
                }
            });
        }

        /// <summary>Black where fire stood against it: the foot of the flame at <paramref name="u0"/>, <paramref name="v0"/>, tongues
        /// upwards, the paint gone to pale ash and orange at its edges.</summary>
        internal static void Scorch(Sheet s, float u0, float v0, float wide, float tall, int seed)
        {
            Parallel.For(0, s.h, Some, y =>
            {
                float v = (y + 0.5f) * s.Py;
                for (int x = 0; x < s.w; x++)
                {
                    float u = (x + 0.5f) * s.Px, du = Mathf.Abs(u - u0);
                    if (du > s.wide * 0.5f) du = s.wide - du;
                    float up = (v - v0) / tall;
                    float tongue = Noise(u * 1.7f / 16f, v * 0.25f / 16f, 16, 16, seed) * 0.9f + Noise(u * 6f / 32f, v * 1.2f / 32f, 32, 32, seed + 1) * 0.35f;
                    float reach = wide * (1.05f - 0.65f * Mathf.Clamp01(up)) * (0.45f + tongue);
                    float a = Step(1f, 0.45f, du / Mathf.Max(0.01f, reach)) * Step(1.25f, 0.55f, up + (0.5f - tongue) * 0.7f) * Step(-0.4f, 0f, up);
                    if (a <= 0f) continue;
                    int i = y * s.w + x;
                    float ash = Noise(u * 14f / 128f, v * 14f / 128f, 128, 128, seed + 2);
                    s.Blend(i, new Color(0.45f, 0.2f, 0.07f), Mathf.Min(1f, a * 2.2f) * (1f - a) * 0.9f);
                    s.Blend(i, new Color(0.035f, 0.03f, 0.028f), a * 0.95f);
                    s.Blend(i, new Color(0.3f, 0.28f, 0.26f), Step(0.66f, 0.85f, ash) * Step(0.55f, 0.95f, a) * 0.55f);
                    s.smooth[i] = Mathf.Lerp(s.smooth[i], 0.12f, a);
                    s.metal[i] *= 1f - a;
                    s.high[i] += a * (ash - 0.5f) * 0.0025f;
                }
            });
        }

        // the digits as strokes in a box 1 wide and 1.5 high (x, y pairs from the foot; a space lifts the brush)
        private static readonly float[][][] s_digits = Strokes(
            "0.3,0 0.7,0 1,0.3 1,1.2 0.7,1.5 0.3,1.5 0,1.2 0,0.3 0.3,0", "0.15,1.15 0.55,1.5 0.55,0",
            "0,1.2 0.3,1.5 0.7,1.5 1,1.2 1,0.95 0,0 1,0", "0,1.5 1,1.5 0.45,0.9 0.75,0.85 1,0.6 1,0.3 0.7,0 0.3,0 0,0.25",
            "0.75,0 0.75,1.5 0,0.45 1,0.45", "0.95,1.5 0.1,1.5 0,0.85 0.6,0.95 1,0.65 1,0.3 0.7,0 0.25,0 0,0.2",
            "0.85,1.5 0.35,1.15 0,0.55 0,0.3 0.3,0 0.7,0 1,0.3 1,0.55 0.7,0.82 0.3,0.82 0,0.55", "0,1.5 1,1.5 0.35,0",
            "0.3,0.78 0.05,1 0.05,1.28 0.3,1.5 0.7,1.5 0.95,1.28 0.95,1 0.7,0.78 0.3,0.78 0,0.52 0,0.25 0.3,0 0.7,0 1,0.25 1,0.52 0.7,0.78",
            "0.15,0 0.65,0.35 1,0.95 1,1.2 0.7,1.5 0.3,1.5 0,1.2 0,0.95 0.3,0.68 0.7,0.68 1,0.95");

        private static float[][][] Strokes(params string[] lines)
        {
            var all = new float[lines.Length][][];
            for (int i = 0; i < lines.Length; i++)
            {
                var runs = lines[i].Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                var points = new float[runs.Length][];
                for (int k = 0; k < runs.Length; k++)
                {
                    var xy = runs[k].Split(',');
                    points[k] = new[] { float.Parse(xy[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(xy[1], System.Globalization.CultureInfo.InvariantCulture) };
                }
                all[i] = points;
            }
            return all;
        }

        private static float ToStrokes(float[][] line, float x, float y)
        {
            float best = 9f;
            for (int k = 1; k < line.Length; k++)
            {
                float ax = line[k - 1][0], ay = line[k - 1][1], dx = line[k][0] - ax, dy = line[k][1] - ay;
                float t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / Mathf.Max(1e-6f, dx * dx + dy * dy));
                float ex = x - ax - dx * t, ey = y - ay - dy * t;
                best = Mathf.Min(best, ex * ex + ey * ey);
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>A number sprayed through a stencil: bridges left open, a little crooked, worn and run.</summary>
        internal static void Stencil(Sheet s, string text, float u, float v, float high, float turn, Color c, int seed)
        {
            float cell = high / 1.72f, step = cell * 1.5f;      // one unit of a digit, and from digit to digit
            float cos = Mathf.Cos(turn), sin = Mathf.Sin(turn), total = step * text.Length;
            s.Around(u, v, total * 0.6f, high * 0.8f, (i, x, y) =>
            {
                float a = x * cos + y * sin + total * 0.5f, b = -x * sin + y * cos + high * 0.5f;
                if (a < 0f || b < -0.05f || b > high + 0.05f) return;
                int ch = (int)(a / step);
                if (ch >= text.Length || text[ch] < '0' || text[ch] > '9') return;
                float gx = (a - ch * step) / cell - 0.25f, gy = b / cell - 0.11f;
                float ragged = Noise(x * 23f / 32f + 0.7f, y * 23f / 32f, 32, 32, seed + 3);
                float edge = 0.11f + (ragged - 0.5f) * 0.07f - ToStrokes(s_digits[text[ch] - '0'], gx, gy);
                if (edge < -0.02f) return;
                if (Mathf.Abs(gy - 0.42f) < 0.035f || Mathf.Abs(gy - 1.1f) < 0.035f) return;      // the bridges of the stencil
                float wear = Noise(x * 9f / 32f + 0.4f, y * 9f / 32f, 32, 32, seed);
                s.Blend(i, c, Step(0.24f, 0.62f, wear) * Step(-0.02f, 0.025f, edge) * 0.85f);
                s.high[i] += 0.0006f;
            });
            var r = new System.Random(seed);
            for (int k = 0; k < 7; k++) s.Run(u + (float)(r.NextDouble() - 0.5) * total * 0.85f, v - high * 0.45f, 0.008f, 0.1f + (float)r.NextDouble() * 0.35f, c, 0.75f, seed + k);
        }

        /// <summary>A tile of painted steel, 2 m, that repeats both ways: chipped, streaked downwards.</summary>
        internal static void SteelTile(Sheet s, Photo rust, Color paint, float rusted, int seed)
        {
            Coat(s, rust, paint, rusted, seed);
            var r = new System.Random(seed * 7 + 1);
            for (int k = 0; k < 90; k++)
                s.Run((float)r.NextDouble() * s.wide, (float)r.NextDouble() * s.tall, 0.006f + (float)r.NextDouble() * 0.02f, 0.12f + (float)r.NextDouble() * 0.6f,
                    r.Next(4) == 0 ? new Color(0.09f, 0.07f, 0.06f) : new Color(0.42f, 0.18f, 0.06f), 0.45f + (float)r.NextDouble() * 0.45f, seed + k);
        }
    }
}
