using System.Threading.Tasks;
using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>Beyond the walls: hoodoos close behind them, mesas, and the rim of the great crater on the horizon.</summary>
    public static class MarsHorizon
    {
        public static void Build(MarsContext c)
        {
            Hoodoos(c);
            Mesas(c);
            Rim(c);
            Outpost(c);
        }

        /// <summary>Worn columns behind the walls, in uneven clusters: a few keep a hard cap, others are broken stumps or thin spires.</summary>
        private static void Hoodoos(MarsContext c)
        {
            var rng = c.Rng("hoodoos");
            float R() => (float)rng.NextDouble();
            var s = new MarsShape();
            (Vector2 at, int n)[] groups = { (new(-66f, -10f), 3), (new(-8f, 70f), 5), (new(64f, -40f), 2), (new(58f, 48f), 1) };
            for (int g = 0; g < groups.Length; g++)
            {
                for (int k = 0; k < groups[g].n; k++)
                {
                    float turn = R() * 6.283f, off = k == 0 ? 0f : 4f + R() * 11f;
                    var foot = new Vector3(groups[g].at.x + Mathf.Cos(turn) * off, 0f, groups[g].at.y + Mathf.Sin(turn) * off);
                    int sort = k == 0 ? 0 : rng.Next(3);   // 0 capped, 1 broken stump, 2 spire
                    float tall = sort == 1 ? 6f + R() * 7f : 12f + R() * 14f;
                    float wide = sort == 2 ? 1.9f + R() : 2.2f + R() * 2.6f, shift = R() * 50f;
                    Vector2 lean = new Vector2(R() - 0.5f, R() - 0.5f) * 4f;
                    const int rows = 16, sides = 16;
                    float cap = sort == 0 ? 1.15f + R() * 0.55f : sort == 1 ? 1f : 0.85f;
                    var ring = new Vector3[rows + 1, sides];
                    for (int r = 0; r <= rows; r++)
                    {
                        float t = r / (float)rows;
                        float waist = 1f + MarsRocks.Noise3(new Vector3(shift, t * (3f + wide), g)) * 0.6f;
                        float rad = wide * Mathf.Lerp(1.8f, sort == 1 ? 0.85f : 0.45f, Mathf.Pow(t, 0.6f)) * waist * (r >= rows - 2 ? cap : 1f);
                        for (int i = 0; i < sides; i++)
                        {
                            float a = i / (float)sides * Mathf.PI * 2f;
                            var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                            float rr = rad * (1f + MarsRocks.Noise3(d * 1.8f + new Vector3(shift, t * 3f, 0f)) * 0.55f);
                            float broken = sort == 1 ? MarsRocks.Noise3(d * 2.2f + Vector3.one * shift) * tall * 0.2f * t * t * t : 0f;
                            ring[r, i] = foot + d * rr + new Vector3(lean.x * t * t, -1f + tall * t + broken + MarsRocks.Noise3(d * 3f + Vector3.one * (shift + r)) * 0.3f, lean.y * t * t);
                        }
                    }
                    for (int r = 0; r < rows; r++)
                        for (int i = 0; i < sides; i++)
                        {
                            int j = (i + 1) % sides;
                            var mat = sort == 0 && r >= rows - 2 ? MarsMat.Basalt : (r + k) % 7 < 2 ? MarsMat.RockPale : (r + g) % 5 < 2 ? MarsMat.RockRust : MarsMat.RockTan;
                            Vector3 outward = (ring[r, i] + ring[r, j]) * 0.5f - (foot + Vector3.up * ring[r, i].y);
                            s.Face(mat, ring[r, i], ring[r, j], ring[r + 1, j], ring[r + 1, i], outward);
                        }
                    var top = Vector3.zero;
                    for (int i = 0; i < sides; i++) top += ring[rows, i];
                    top = top / sides + Vector3.up * (R() * 0.9f - 0.3f);
                    var lid = sort == 0 ? MarsMat.Basalt : MarsMat.RockTan;
                    for (int i = 0; i < sides; i++) s.Tri(lid, ring[rows, i], ring[rows, (i + 1) % sides], top, Vector3.up);
                    for (int i = 4 + rng.Next(12); i > 0; i--)
                    {
                        float a = R() * 6.283f, d = wide * (1.5f + R() * 2f), r = 0.35f + R() * R() * 2.4f;
                        MarsRocks.Add(s, 1, rng.Next(9), foot + new Vector3(Mathf.Cos(a) * d, r * 0.2f, Mathf.Sin(a) * d), new Vector3(r, r * 0.6f, r),
                            Quaternion.Euler(R() * 30f, R() * 360f, R() * 30f), i % 3 == 0 ? MarsMat.RockRust : MarsMat.RockTan);
                    }
                }
            }
            s.Smooth(32f);
            s.FlushTo(c, 1);
        }

        private static void Ring(MarsShape s, Vector3 centre, float radius, int cols, float tall, float lean, float rough, float beds, System.Random rng)
        {
            var foot = new Vector3[cols];
            var away = new Vector3[cols];
            var h = new float[cols];
            float shift = (float)rng.NextDouble() * 40f;
            float long_ = 1f + (float)rng.NextDouble() * 0.9f, spin = (float)rng.NextDouble() * 6.283f;
            var axis = new Vector3(Mathf.Cos(spin), 0f, Mathf.Sin(spin));
            for (int i = 0; i < cols; i++)
            {
                float a = i / (float)cols * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float rr = radius * (1f + MarsRocks.Noise3(d * 2.3f + Vector3.one * shift) * 0.7f + MarsRocks.Noise3(d * 6f + Vector3.one * shift) * 0.25f);
                var p = d * rr;
                p += axis * (Vector3.Dot(p, axis) * (long_ - 1f));
                foot[i] = centre + p;
                away[i] = -d;
                float step = Mathf.Round(MarsRocks.Noise3(d * 1.7f + Vector3.one * (shift + 9f)) * 4f) / 4f;
                h[i] = tall * Mathf.Max(0.35f, 1f + step * (radius > 13f ? 0.75f : 0.22f) + MarsRocks.Noise3(d * 8f + Vector3.one * shift) * 0.1f);
            }
            MarsTerrain.Strata(s, foot, away, h, lean, rough, beds, 0f, true);
            // the broken top: its middle stands at the mean of the edge, and the skirt of fallen stone below
            float mean = 0f;
            for (int i = 0; i < cols; i++) mean += h[i];
            mean /= cols;
            for (int i = 0; i < cols; i++)
            {
                int j = (i + 1) % cols;
                Vector3 a = foot[i] + away[i] * (h[i] * lean - beds) + Vector3.up * h[i];
                Vector3 b = foot[j] + away[j] * (h[j] * lean - beds) + Vector3.up * h[j];
                s.Tri(MarsMat.Regolith, a, b, centre + Vector3.up * mean, Vector3.up);
                Vector3 Out(int k) => foot[k] - away[k] * (tall * (0.45f + 0.3f * MarsRocks.Noise3(foot[k] * 0.07f))) + Vector3.down * 2f;
                Vector3 Up(int k) => foot[k] + away[k] * 1.5f + Vector3.up * (tall * (0.3f + 0.18f * MarsRocks.Noise3(foot[k] * 0.11f)));
                s.Face((i / 3) % 3 == 0 ? MarsMat.RockRust : MarsMat.Regolith, Out(i), Out(j), Up(j), Up(i), Vector3.up - away[i]);
            }
        }

        private static void Mesas(MarsContext c)
        {
            var rng = c.Rng("mesas");
            var made = new MarsShape[11];
            for (int i = 0; i < 11; i++)
            {
                float ang = i / 11f * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.3f;
                float dist = 115f + (float)rng.NextDouble() * 100f;
                var s = made[i] = new MarsShape();
                Ring(s, new Vector3(Mathf.Cos(ang) * dist, -3f, Mathf.Sin(ang) * dist), 14f + (float)rng.NextDouble() * 24f, 36,
                    14f + (float)rng.NextDouble() * 30f, 0.34f, 2.2f, 1.6f, rng);
                // most carry a smaller stack on one shoulder
                if (i % 3 != 0)
                {
                    var side = new Vector3(Mathf.Cos(ang + 1.6f), 0f, Mathf.Sin(ang + 1.6f)) * (9f + (float)rng.NextDouble() * 18f);
                    Ring(s, new Vector3(Mathf.Cos(ang) * dist, -3f, Mathf.Sin(ang) * dist) + side, 5f + (float)rng.NextDouble() * 8f, 24,
                        26f + (float)rng.NextDouble() * 30f, 0.22f, 1.8f, 2f, rng);
                }
            }
            Parallel.ForEach(made, s => s.Smooth(44f));
            foreach (var s in made) s.FlushTo(c, 2);
        }

        /// <summary>The far crater rim: a long ridge of beds with peaks, all round.</summary>
        private static void Rim(MarsContext c)
        {
            const int cols = 180;
            var shapes = new MarsShape[4];
            Parallel.For(0, 4, part =>
            {
                const int n = cols / 4 + 1;
                var foot = new Vector3[n];
                var away = new Vector3[n];
                var h = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float a = (part * (cols / 4) + i) / (float)cols * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    foot[i] = d * (390f + MarsRocks.Noise3(d * 3.4f) * 70f) + Vector3.down * 6f;
                    away[i] = d;
                    h[i] = Mathf.Max(20f, 62f + MarsRocks.Noise3(d * 4.6f) * 55f + MarsRocks.Noise3(d * 13f) * 22f);
                }
                var s = shapes[part] = new MarsShape();
                MarsTerrain.Strata(s, foot, away, h, 1.1f, 9f, 3.4f, 60f, false);
                s.Smooth(46f);
            });
            foreach (var s in shapes) s.FlushTo(c, 2);
        }

        /// <summary>Signs of the outpost far off: an ore belt on a ridge, a radio mast, tank domes.</summary>
        private static void Outpost(MarsContext c)
        {
            var s = new MarsShape();
            Vector3 t0 = new Vector3(70f, 8f, 120f), t1 = new Vector3(150f, 34f, 160f);
            s.Bevel(MarsMat.RustMetal, (t0 + t1) * 0.5f, new Vector3(2.8f, 1.8f, Vector3.Distance(t0, t1)), Quaternion.LookRotation(t1 - t0), 0.4f);
            for (int i = 0; i < 9; i++)
            {
                Vector3 p = Vector3.Lerp(t0, t1, i / 8f);
                s.Strut(MarsMat.DarkSteel, new Vector3(p.x - 3f, -2f, p.z), p, 0.7f);
                s.Strut(MarsMat.DarkSteel, new Vector3(p.x + 3f, -2f, p.z), p, 0.7f);
                s.Strut(MarsMat.DarkSteel, new Vector3(p.x - 2f, p.y * 0.5f, p.z), new Vector3(p.x + 2f, p.y * 0.5f, p.z), 0.35f);
            }
            Vector3 mast = new Vector3(-150f, 4f, -60f);
            for (int i = 0; i < 12; i++)
            {
                float y0 = i * 5f, y1 = y0 + 5f, w0 = Mathf.Lerp(3f, 0.6f, i / 12f), w1 = Mathf.Lerp(3f, 0.6f, (i + 1) / 12f);
                for (int k = 0; k < 4; k++)
                {
                    float a = k * Mathf.PI * 0.5f, b = a + Mathf.PI * 0.5f;
                    var da = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var db = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b));
                    s.Strut(MarsMat.DarkSteel, mast + da * w0 + Vector3.up * y0, mast + da * w1 + Vector3.up * y1, 0.32f);
                    s.Strut(MarsMat.DarkSteel, mast + da * w0 + Vector3.up * y0, mast + db * w1 + Vector3.up * y1, 0.18f);
                }
            }
            s.Bevel(MarsMat.LampRed, mast + Vector3.up * 61f, Vector3.one * 1.3f, Quaternion.identity, 0.4f);
            foreach (var at in new[] { new Vector3(96f, 0f, -92f), new Vector3(116f, 0f, -80f), new Vector3(104f, 0f, -112f) })
                s.Lathe(MarsMat.PaintWhite, at, Quaternion.identity, 20, new(9f, -2f), new(9f, 5f), new(7.6f, 9f), new(4.6f, 11.6f), new(0.1f, 12.6f));
            s.FlushTo(c, 2);
        }
    }
}
