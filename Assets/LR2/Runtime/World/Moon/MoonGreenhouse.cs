using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>The floor of the greenhouses: gravel paths, low soil beds with seedlings, drip hoses, seed trays, spilled
    /// soil. All of it lies under ankle height and has no collider, so the fight on it is as before.</summary>
    public static class MoonGreenhouse
    {
        private static System.Random s_r;
        private static float R(float a, float b) => a + (b - a) * (float)s_r.NextDouble();

        public static void Build(MoonContext c, Transform home, MoonShape s)
        {
            s_r = c.Rng("greenhouse");
            Hab(c, home, s, MoonPlan.DomeACenter);
            Atrium(c, home, s, MoonPlan.AtriumCenter);
        }

        private static void Hab(MoonContext c, Transform home, MoonShape s, Vector3 o)
        {
            var seedlings = new MoonShape();
            // a ring path and one to every door
            Ring(s, o, 5.15f, 6.45f, 0.058f);
            foreach (float a in new[] { 0f, 100f, 180f, 295.4f })
            {
                float ra = a * Mathf.Deg2Rad;
                Path(s, o, o + new Vector3(Mathf.Cos(ra), 0f, Mathf.Sin(ra)) * 7.4f, 1.5f, 0.062f + a * 0.000005f);
            }
            Path(s, o + new Vector3(-1.4f, 0f, -2.9f), o + new Vector3(-1.4f, 0f, 2.0f), 1.1f, 0.064f);
            Path(s, o + new Vector3(1.4f, 0f, -2.9f), o + new Vector3(1.4f, 0f, 2.0f), 1.1f, 0.066f);
            Bed(s, seedlings, o + new Vector3(0f, 0f, -1.2f), 0f, 1.5f, 2.6f, 0);
            Bed(s, seedlings, o + new Vector3(-2.7f, 0f, -3.5f), 40f, 1.3f, 2.4f, 2);
            Bed(s, seedlings, o + new Vector3(3.9f, 0f, -2.7f), -42f, 1.2f, 2.2f, 0);
            Bed(s, seedlings, o + new Vector3(2.0f, 0f, 4.4f), 66f, 1.1f, 1.8f, 2);
            Bed(s, seedlings, o + new Vector3(-3.6f, 0f, 2.9f), -52f, 1.0f, 1.9f, 0);
            // the water: a main from the tank along the ring, a thin line down to every bed and trough
            var tank = o + new Vector3(3.9f, 0f, 3.2f);
            Hose(s, 0.035f, tank, o + new Vector3(2.4f, 0f, 2.2f), o + new Vector3(0.4f, 0f, 2.0f), o + new Vector3(-2.2f, 0f, 2.3f), o + new Vector3(-3.8f, 0f, 0.6f), o + new Vector3(-3.7f, 0f, -2.6f));
            Hose(s, 0.02f, o + new Vector3(0.4f, 0f, 2.0f), o + new Vector3(0.1f, 0f, 0.6f), o + new Vector3(-0.3f, 0f, -0.1f), o + new Vector3(-0.4f, 0f, -2.3f));
            Hose(s, 0.02f, tank, o + new Vector3(3.9f, 0f, 1.6f), o + new Vector3(4.2f, 0f, -0.9f), o + new Vector3(3.6f, 0f, -2.2f), o + new Vector3(4.5f, 0f, -3.5f));
            Hose(s, 0.02f, o + new Vector3(-2.2f, 0f, 2.3f), o + new Vector3(-1.9f, 0f, 0.4f), o + new Vector3(-2.2f, 0f, -1.9f), o + new Vector3(-2.9f, 0f, -3.0f));
            Coil(s, o + new Vector3(3.0f, 0f, 3.9f), 0.38f);
            Trays(s, seedlings, o + new Vector3(-4.2f, 0f, -2.0f), 25f, 4);
            Trays(s, seedlings, o + new Vector3(1.0f, 0f, 3.9f), -70f, 2);
            Trays(s, seedlings, o + new Vector3(4.9f, 0f, 1.2f), 95f, 3);
            Spill(s, o + new Vector3(-0.9f, 0f, -3.3f), 0.8f);
            Spill(s, o + new Vector3(2.5f, 0f, 0.4f), 0.5f);
            Spill(s, o + new Vector3(-4.4f, 0f, 0.9f), 0.65f);
            Pebbles(c, s, o, 5.15f, 6.45f, 520);
            MoonInteriors.Greenery(c, home, seedlings, o);
        }

        // the atrium keeps its steel floor: gravel in trays round the planting troughs, and the lines that water them
        private static void Atrium(MoonContext c, Transform home, MoonShape s, Vector3 o)
        {
            var seedlings = new MoonShape();
            var troughs = new[] { (new Vector3(-7.4f, 0f, 3.6f), 115f), (new Vector3(7.6f, 0f, -3.4f), 115f), (new Vector3(-3.4f, 0f, 7.4f), 25f), (new Vector3(3.4f, 0f, -7.4f), 25f) };
            foreach (var (at, yaw) in troughs)
            {
                var q = Quaternion.Euler(0f, yaw, 0f);
                s.Bevel(MoonMat.Gravel, o + at + Vector3.up * 0.052f, new Vector3(1.9f, 0.02f, 3.1f), q, 0.008f);
                for (int sg = -1; sg <= 1; sg += 2) s.Bevel(MoonMat.HullDark, o + at + q * new Vector3(sg * 0.97f, 0.065f, 0f), new Vector3(0.07f, 0.05f, 3.16f), q, 0.012f);
                Vector3 toward = at.normalized;
                Hose(s, 0.022f, o + toward * 2.0f, o + toward * 3.6f + q * new Vector3(R(-0.5f, 0.5f), 0f, 0f), o + at - toward * 1.5f + q * new Vector3(0f, 0f, R(-0.5f, 0.5f)), o + at + q * new Vector3(0.62f, 0f, R(-0.9f, 0.9f)));
                Spill(s, o + at + q * new Vector3(0.8f, 0f, R(-1.3f, 1.3f)), 0.45f);
            }
            Trays(s, seedlings, o + new Vector3(-6.4f, 0f, 4.9f), 40f, 3);
            Trays(s, seedlings, o + new Vector3(4.6f, 0f, -6.3f), -20f, 2);
            MoonInteriors.Greenery(c, home, seedlings, o);
        }

        private static void Ring(MoonShape s, Vector3 o, float r0, float r1, float y)
        {
            s.Lathe(MoonMat.Gravel, o, Quaternion.identity, new[] { new Vector2(r1, y), new Vector2(r0, y) }, 40);
            for (int i = 0; i < 40; i++)
            {
                float a = (i + 0.5f) / 40f * Mathf.PI * 2f, b = -a * Mathf.Rad2Deg;
                foreach (float r in new[] { r0, r1 })
                    s.Bevel(MoonMat.HullGrey, o + new Vector3(Mathf.Cos(a) * r, y + 0.012f, Mathf.Sin(a) * r), new Vector3(0.07f, 0.035f, r * Mathf.PI * 2f / 40f - 0.03f), Quaternion.Euler(0f, b, 0f), 0.01f);
            }
        }

        private static void Path(MoonShape s, Vector3 a, Vector3 b, float wide, float y)
        {
            Vector3 d = b - a;
            s.Bevel(MoonMat.Gravel, (a + b) * 0.5f + Vector3.up * (y - 0.01f), new Vector3(wide, 0.02f, d.magnitude), Quaternion.LookRotation(d.normalized), 0.006f);
        }

        private static void Bed(MoonShape s, MoonShape green, Vector3 at, float yaw, float wide, float len, int kind)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 L(float x, float y, float z) => at + q * new Vector3(x, y, z);
            s.Bevel(MoonMat.Soil, L(0f, 0.07f, 0f), new Vector3(wide, 0.07f, len), q, 0.03f);
            for (int sg = -1; sg <= 1; sg += 2)
            {
                s.Bevel(MoonMat.HullWhite, L(sg * (wide * 0.5f + 0.03f), 0.09f, 0f), new Vector3(0.06f, 0.1f, len + 0.1f), q, 0.015f);
                s.Bevel(MoonMat.HullWhite, L(0f, 0.09f, sg * (len * 0.5f + 0.02f)), new Vector3(wide + 0.06f, 0.1f, 0.06f), q, 0.015f);
            }
            for (float x = -wide * 0.5f + 0.2f; x < wide * 0.5f - 0.1f; x += 0.36f)
            {
                // a ridge of earth, its hose, the young plants (a few are gone)
                s.Bevel(MoonMat.Soil, L(x, 0.115f, 0f), new Vector3(0.18f, 0.05f, len - 0.12f), q, 0.022f);
                s.Tube(MoonMat.Rubber, new[] { L(x + 0.08f, 0.145f, -len * 0.5f), L(x + 0.1f + R(-0.03f, 0.03f), 0.14f, 0f), L(x + 0.08f, 0.145f, len * 0.5f) }, 0.009f, 4, false);
                for (float z = -len * 0.5f + 0.16f; z < len * 0.5f - 0.1f; z += 0.24f)
                    if (R(0f, 1f) > 0.14f) Seedling(green, L(x + R(-0.03f, 0.03f), 0.135f, z + R(-0.04f, 0.04f)), kind);
            }
        }

        private static float R0(Vector3 at, int i) => Mathf.Repeat(Mathf.Sin(at.x * 127.1f + at.z * 311.7f + i * 74.7f) * 437.58f, 1f);

        private static void Seedling(MoonShape g, Vector3 at, int kind)
        {
            int leaves = kind == 2 ? 3 : 5;
            for (int i = 0; i < leaves; i++)
            {
                float a = i * 2.4f + R(-0.4f, 0.4f);
                var dir = new Vector3(Mathf.Cos(a), kind == 2 ? 2.6f : R(0.4f, 1.1f), Mathf.Sin(a)).normalized;
                g.Leaf(kind == 2 ? MoonShape.LeafKind.Blade : i > 2 && R0(at, i) > 0.86f ? MoonShape.LeafKind.Wilted : MoonShape.LeafKind.Seedling, at, dir, R(0.07f, 0.16f), kind == 2 ? 0.007f : R(0.03f, 0.05f) * 0.72f, R(0.1f, 0.35f), 0.25f);
            }
        }

        private static void Hose(MoonShape s, float thick, params Vector3[] way)
        {
            var pts = new System.Collections.Generic.List<Vector3>();
            for (int i = 0; i + 1 < way.Length; i++)
            {
                Vector3 side = Vector3.Cross(Vector3.up, (way[i + 1] - way[i]).normalized);
                for (int k = 0; k < 5; k++)
                    pts.Add(Vector3.Lerp(way[i], way[i + 1], k / 5f) + side * (k == 0 ? 0f : R(-0.09f, 0.09f)) + Vector3.up * (0.075f + thick));
            }
            pts.Add(way[way.Length - 1] + Vector3.up * (0.075f + thick));
            s.Tube(MoonMat.Rubber, pts.ToArray(), thick, 6, true);
            for (int i = 4; i < pts.Count; i += 10) s.Bevel(MoonMat.SafetyAmber, pts[i], new Vector3(thick * 3.2f, thick * 2.6f, thick * 3.2f), Quaternion.identity, thick * 0.6f);
        }

        private static void Coil(MoonShape s, Vector3 at, float r)
        {
            var pts = new Vector3[73];
            for (int i = 0; i < pts.Length; i++)
            {
                float a = i / 24f * Mathf.PI * 2f, rr = r * (1f - i * 0.002f) + Mathf.Sin(i * 1.7f) * 0.012f;
                pts[i] = at + new Vector3(Mathf.Cos(a) * rr, 0.075f + i * 0.0011f, Mathf.Sin(a) * rr);
            }
            s.Tube(MoonMat.Rubber, pts, 0.022f, 5, true);
        }

        private static void Trays(MoonShape s, MoonShape green, Vector3 at, float yaw, int n)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            for (int t = 0; t < n; t++)
            {
                var qt = q * Quaternion.Euler(0f, R(-14f, 14f), 0f);
                Vector3 o = at + q * new Vector3((t % 2) * 0.62f, 0f, (t / 2) * 0.46f);
                s.Bevel(MoonMat.HullDark, o + Vector3.up * 0.085f, new Vector3(0.54f, 0.06f, 0.36f), qt, 0.012f);
                s.Bevel(MoonMat.Soil, o + Vector3.up * 0.117f, new Vector3(0.48f, 0.012f, 0.3f), qt, 0.004f);
                for (int i = 0; i < 4; i++)
                    for (int k = 0; k < 2; k++)
                        if (R(0f, 1f) > 0.25f) Seedling(green, o + qt * new Vector3(-0.17f + i * 0.115f, 0.115f, -0.07f + k * 0.14f), t % 2 == 0 ? 2 : 0);
            }
        }

        private static void Spill(MoonShape s, Vector3 at, float r)
        {
            for (int i = 0; i < 26; i++)
            {
                float a = R(0f, 6.28f), d = r * R(0f, 1f) * R(0.3f, 1f), w = R(0.04f, 0.2f) * (1f - d / (r * 1.4f));
                s.Bevel(MoonMat.Soil, at + new Vector3(Mathf.Cos(a) * d, 0.058f + R(0f, 0.008f), Mathf.Sin(a) * d), new Vector3(w, 0.014f + w * 0.12f, w * R(0.5f, 1.4f)),
                    Quaternion.Euler(0f, R(0f, 360f), 0f), w * 0.2f);
            }
        }

        private static void Pebbles(MoonContext c, MoonShape s, Vector3 o, float r0, float r1, int n)
        {
            var rng = c.Rng("greenhouse_stones");
            var bit = new[] { MoonRockMesh.Make(rng, 0, 0.5f), MoonRockMesh.Make(rng, 0, 0.5f), MoonRockMesh.Make(rng, 0, 0.5f) };
            for (int i = 0; i < n; i++)
            {
                float a = R(0f, 6.28f), d = R(r0 - 0.1f, r1 + 0.1f), w = R(0.012f, 0.038f);
                s.Stamp(MoonMat.Grit, bit[i % 3], o + new Vector3(Mathf.Cos(a) * d, 0.062f, Mathf.Sin(a) * d), Quaternion.Euler(R(0f, 360f), R(0f, 360f), 0f), new Vector3(w, w * 0.6f, w));
            }
        }
    }
}
