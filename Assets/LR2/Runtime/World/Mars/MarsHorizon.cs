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

        /// <summary>Towers of soft rock under hard caps.</summary>
        private static void Hoodoos(MarsContext c)
        {
            var rng = c.Rng("hoodoos");
            float R() => (float)rng.NextDouble();
            var s = new MarsShape[8];
            for (int i = 0; i < 8; i++) s[i] = new MarsShape();
            Vector2[] groups = { new(-62f, -14f), new(-70f, 6f), new(-58f, -34f), new(-12f, 66f), new(4f, 74f), new(64f, 24f), new(72f, 6f), new(24f, -62f), new(-52f, 46f), new(56f, -48f) };
            for (int g = 0; g < groups.Length; g++)
                for (int k = 0; k < 4; k++)
                {
                    float x = groups[g].x + R() * 16f - 8f, z = groups[g].y + R() * 16f - 8f;
                    float tall = 8f + R() * 15f, wide = 1.2f + R() * 1.8f, y = 0f;
                    var sh = s[g % 8];
                    MarsRocks.Add(sh, 2, k, new Vector3(x, 1f, z), new Vector3(wide * 2.8f, wide * 2f, wide * 2.8f), Quaternion.Euler(0f, R() * 360f, 0f), MarsMat.RockRust);
                    while (y < tall)
                    {
                        float step = 0.9f + R() * 2f, r = wide * (1.15f - y / tall * 0.55f) * (0.75f + R() * 0.5f);
                        var mat = R() < 0.25f ? MarsMat.RockPale : R() < 0.5f ? MarsMat.RockRust : MarsMat.RockTan;
                        MarsRocks.Add(sh, 1, rng.Next(9), new Vector3(x, 1.5f + y + step * 0.5f, z), new Vector3(r, step * 0.85f, r), Quaternion.Euler(0f, R() * 360f, 0f), mat);
                        y += step;
                    }
                    MarsRocks.Add(sh, 2, rng.Next(9), new Vector3(x, 1.8f + y, z), new Vector3(wide * 1.25f, wide * 0.6f, wide * 1.1f), Quaternion.Euler(R() * 8f, R() * 360f, R() * 8f), MarsMat.Basalt);
                }
            foreach (var sh in s) sh.FlushTo(c, 1);
        }

        private static void Ring(MarsShape s, Vector3 centre, float radius, int cols, float tall, float lean, float rough, float beds, System.Random rng)
        {
            var foot = new Vector3[cols];
            var away = new Vector3[cols];
            var h = new float[cols];
            float shift = (float)rng.NextDouble() * 40f;
            for (int i = 0; i < cols; i++)
            {
                float a = i / (float)cols * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float rr = radius * (1f + MarsRocks.Noise3(d * 2.3f + Vector3.one * shift) * 0.45f);
                foot[i] = centre + d * rr;
                away[i] = -d;
                h[i] = tall * (1f + MarsRocks.Noise3(d * 3.1f + Vector3.one * shift) * 0.25f);
            }
            MarsTerrain.Strata(s, foot, away, h, lean, rough, beds, 0f, true);
            // the flat top
            for (int i = 0; i < cols; i++)
            {
                int j = (i + 1) % cols;
                Vector3 a = foot[i] + away[i] * (h[i] * lean - beds) + Vector3.up * h[i];
                Vector3 b = foot[j] + away[j] * (h[j] * lean - beds) + Vector3.up * h[j];
                s.Tri(MarsMat.Regolith, a, b, centre + Vector3.up * (tall * 1.02f), Vector3.up);
            }
        }

        private static void Mesas(MarsContext c)
        {
            var rng = c.Rng("mesas");
            for (int i = 0; i < 11; i++)
            {
                float ang = i / 11f * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.3f;
                float dist = 115f + (float)rng.NextDouble() * 100f;
                var s = new MarsShape();
                Ring(s, new Vector3(Mathf.Cos(ang) * dist, -3f, Mathf.Sin(ang) * dist), 14f + (float)rng.NextDouble() * 24f, 36,
                    18f + (float)rng.NextDouble() * 26f, 0.34f, 2.2f, 1.6f, rng);
                s.FlushTo(c, 2);
            }
        }

        /// <summary>The far crater rim: a long ridge of beds with peaks, all round.</summary>
        private static void Rim(MarsContext c)
        {
            const int cols = 180;
            var rng = c.Rng("crater_rim");
            for (int part = 0; part < 4; part++)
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
                var s = new MarsShape();
                MarsTerrain.Strata(s, foot, away, h, 1.1f, 9f, 3.4f, 60f, false);
                s.FlushTo(c, 2);
            }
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
