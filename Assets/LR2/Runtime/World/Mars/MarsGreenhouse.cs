using LR2.Combat;
using UnityEngine;

namespace LR2.World.Mars
{
    public static partial class MarsStructures
    {
        /// <summary>A vaulted glass grow house: steel arches and purlins, framed panes (several shot out), beds full of plants.</summary>
        private static void BuildGreenhouse(MarsContext c, Transform home, MarsShape s)
        {
            float cx = -26f, fy = MarsPlan.GreenhouseFloor;
            float w = 14f, l = 24f, radius = w * 0.5f, kneeY = fy + 1.4f, rise = 3.6f;
            var gh = MarsContext.Child(home, "Greenhouse");
            var rng = c.Rng("greenhouse");
            float R() => (float)rng.NextDouble();

            c.Solid(gh, "GH_Foundation", new Vector3(cx, fy - 0.6f, 0f), new Vector3(w + 0.6f, 1.2f, l + 0.6f), SurfaceType.Concrete, MarsMat.Concrete);
            // floor grating strips
            for (float z = -11.4f; z < 11.5f; z += 0.42f)
                s.Bevel(MarsMat.DarkSteel, new Vector3(cx, fy + 0.008f, z), new Vector3(2.2f, 0.022f, 0.3f), Quaternion.identity, 0.006f);

            Vector3 Arc(float t, float r, float z) => new Vector3(cx + Mathf.Cos(t) * r, kneeY + Mathf.Sin(t) * (rise * r / radius), z);

            for (int end = -1; end <= 1; end += 2)
            {
                float z = end * (l * 0.5f - 0.2f);
                for (int k = -1; k <= 1; k += 2)
                {
                    c.Solid(gh, "GH_End", new Vector3(cx + k * 4.1f, fy + 1.9f, z), new Vector3(5.8f, 3.8f, 0.4f), SurfaceType.Metal, null);
                    for (float x = 1.2f; x < 6.9f; x += 1.14f)
                    {
                        var at = new Vector3(cx + k * (x + 0.57f), fy + 1.9f, z);
                        s.Bevel(R() < 0.25f ? MarsMat.PaintRust : MarsMat.PaintWhite, at, new Vector3(1.1f, 3.78f, 0.34f), Quaternion.identity, 0.05f);
                        s.Bevel(MarsMat.DarkSteel, at + new Vector3(k * 0.57f, 0f, 0f), new Vector3(0.09f, 3.86f, 0.46f), Quaternion.identity, 0.02f);
                        for (int f = -1; f <= 1; f += 2)
                            if (R() < 0.5f) MarsScatter.Pock(s, at + new Vector3(R() * 0.8f - 0.4f, R() * 2.6f - 1.4f, f * 0.175f), Vector3.forward * f, 0.02f + R() * 0.02f);
                    }
                }
                c.Solid(gh, "GH_EndLintel", new Vector3(cx, fy + 3.2f, z), new Vector3(2.4f, 1.2f, 0.4f), SurfaceType.Metal, MarsMat.DarkSteel);
                s.Bevel(MarsMat.SafetyYellow, new Vector3(cx, fy + 2.68f, z + end * 0.26f), new Vector3(2.9f, 0.18f, 0.2f), Quaternion.identity, 0.04f);
                for (int k = -1; k <= 1; k += 2)
                    s.Bevel(MarsMat.DarkSteel, new Vector3(cx + k * 1.32f, fy + 1.3f, z + end * 0.2f), new Vector3(0.24f, 2.62f, 0.3f), Quaternion.identity, 0.05f);
                s.Bevel(MarsMat.LampRed, new Vector3(cx, fy + 2.92f, z + end * 0.24f), new Vector3(0.3f, 0.12f, 0.08f), Quaternion.identity, 0.03f);
                // glazed fan above the end wall
                for (int a = 0; a < 16; a++)
                {
                    float t0 = a / 16f * Mathf.PI, t1 = (a + 1) / 16f * Mathf.PI;
                    Vector3 p0 = Arc(t0, radius - 0.1f, z), p1 = Arc(t1, radius - 0.1f, z);
                    Vector3 q0 = new Vector3(p0.x, fy + 3.78f, z), q1 = new Vector3(p1.x, fy + 3.78f, z);
                    if (p0.y > q0.y || p1.y > q1.y) s.Face(MarsMat.GlassGrow, q0, q1, p1.y > q1.y ? p1 : q1, p0.y > q0.y ? p0 : q0, Vector3.forward * end);
                    if (a % 2 == 0 && p0.y > q0.y) s.Tube(MarsMat.DarkSteel, 0.035f, 5, q0, p0);
                }
            }

            for (int side = -1; side <= 1; side += 2)
            {
                float x = cx + side * (w * 0.5f - 0.2f);
                foreach (float zc in new[] { -6.5f, 6.5f })
                {
                    c.Solid(gh, "GH_Side", new Vector3(x, fy + 0.6f, zc), new Vector3(0.4f, 1.2f, 10.6f), SurfaceType.Concrete, MarsMat.Concrete);
                    c.Solid(gh, "GH_GlassCol", new Vector3(x, fy + 2.35f, zc), new Vector3(0.1f, 2.3f, 10.6f), SurfaceType.Glass, null);
                    for (float z = zc - 5.3f; z <= zc + 5.31f; z += 1.325f)
                    {
                        s.Bevel(MarsMat.DarkSteel, new Vector3(x, fy + 2.35f, z), new Vector3(0.18f, 2.34f, 0.09f), Quaternion.identity, 0.02f);
                        s.Bevel(MarsMat.PaintWhite, new Vector3(x + side * 0.24f, fy + 0.62f, z), new Vector3(0.14f, 1.24f, 0.18f), Quaternion.identity, 0.03f);
                    }
                    foreach (float y in new[] { 1.24f, 2.4f, 3.48f })
                        s.Bevel(MarsMat.DarkSteel, new Vector3(x, fy + y, zc), new Vector3(0.2f, 0.09f, 10.64f), Quaternion.identity, 0.02f);
                    for (float z = zc - 5.3f; z < zc + 5.2f; z += 1.325f)
                        s.Bevel(MarsMat.GlassGrow, new Vector3(x, fy + 2.35f, z + 0.66f), new Vector3(0.015f, 2.22f, 1.23f), Quaternion.identity, 0.003f);
                    MarsScatter.Drift(s, new Vector3(x + side * 0.6f, MarsPlan.GroundY(x + side * 0.6f, zc), zc), 1f, 5.6f, 0.34f, 0f);
                }
                // the side doorway: jambs, a header with a glazed light over it up to the arch
                for (int k = -1; k <= 1; k += 2)
                {
                    c.Solid(gh, "GH_Jamb", new Vector3(x, fy + 1.4f, k * 1.3f), new Vector3(0.24f, 2.8f, 0.14f), SurfaceType.Metal, null);
                    s.Bevel(MarsMat.DarkSteel, new Vector3(x, fy + 1.4f, k * 1.3f), new Vector3(0.24f, 2.8f, 0.14f), Quaternion.identity, 0.03f);
                }
                c.Solid(gh, "GH_Header", new Vector3(x, fy + 2.72f, 0f), new Vector3(0.26f, 0.26f, 2.74f), SurfaceType.Metal, null);
                s.Bevel(MarsMat.PaintWhite, new Vector3(x, fy + 2.72f, 0f), new Vector3(0.26f, 0.26f, 2.74f), Quaternion.identity, 0.05f);
                s.Bevel(MarsMat.GlassGrow, new Vector3(x, fy + 3.16f, 0f), new Vector3(0.015f, 0.62f, 2.5f), Quaternion.identity, 0.003f);
                s.Bevel(MarsMat.DarkSteel, new Vector3(x, fy + 3.48f, 0f), new Vector3(0.2f, 0.09f, 2.74f), Quaternion.identity, 0.02f);
                s.Bevel(MarsMat.SafetyYellow, new Vector3(x + side * 0.14f, fy + 2.72f, 0f), new Vector3(0.03f, 0.14f, 2.6f), Quaternion.identity, 0.008f);
            }

            // arches, purlins and panes
            for (int i = 0; i <= 8; i++)
            {
                float z = -l * 0.5f + i * (l / 8f);
                var outer = new Vector3[17];
                var inner = new Vector3[17];
                for (int a = 0; a <= 16; a++)
                {
                    float t = a / 16f * Mathf.PI;
                    if (i == 4) t = Mathf.Clamp(t, 0.39f, Mathf.PI - 0.39f);     // the middle arch starts above the side doors
                    outer[a] = Arc(t, radius, z);
                    inner[a] = Arc(t, radius - 0.42f, z);
                }
                s.Tube(MarsMat.PaintWhite, 0.09f, 8, outer);
                s.Tube(MarsMat.DarkSteel, 0.05f, 6, inner);
                for (int a = 0; a < 16; a++) s.Tube(MarsMat.DarkSteel, 0.025f, 4, outer[a], inner[a + 1]);
                if (i != 4) for (int k = -1; k <= 1; k += 2)
                    s.Tube(MarsMat.PaintWhite, 0.11f, 8, new Vector3(cx + k * radius, fy - 0.1f, z), new Vector3(cx + k * radius, kneeY + 0.05f, z));
            }
            for (int a = 0; a <= 8; a++)
                if (a == 0 || a == 8)
                    for (int e = -1; e <= 1; e += 2) s.Tube(MarsMat.DarkSteel, 0.045f, 6, Arc(a / 8f * Mathf.PI, radius, e * l * 0.5f), Arc(a / 8f * Mathf.PI, radius, e * 1.3f));
                else s.Tube(MarsMat.DarkSteel, 0.045f, 6, Arc(a / 8f * Mathf.PI, radius, -l * 0.5f), Arc(a / 8f * Mathf.PI, radius, l * 0.5f));
            for (int a = 0; a < 8; a++)
                for (int b = 0; b < 8; b++)
                {
                    float t0 = a / 8f * Mathf.PI, t1 = (a + 1) / 8f * Mathf.PI;
                    float z0 = -l * 0.5f + b * (l / 8f) + 0.06f, z1 = z0 + l / 8f - 0.12f;
                    Vector3 p0 = Arc(t0 + 0.012f, radius - 0.03f, z0), p1 = Arc(t1 - 0.012f, radius - 0.03f, z0);
                    Vector3 p2 = Arc(t1 - 0.012f, radius - 0.03f, z1), p3 = Arc(t0 + 0.012f, radius - 0.03f, z1);
                    Vector3 outward = (p0 + p1 + p2 + p3) * 0.25f - new Vector3(cx, kneeY, (z0 + z1) * 0.5f);
                    float what = R();
                    if ((a == 0 || a == 7) && (b == 3 || b == 4)) continue;      // open over the side doors
                    if (what < 0.17f)
                    {
                        // shot out: teeth of glass left in the frame
                        Vector3 mid = (p0 + p1 + p2 + p3) * 0.25f;
                        var rim = new[] { p0, p1, p2, p3 };
                        for (int e = 0; e < 4; e++)
                            for (int k = 0; k < 4; k++)
                            {
                                Vector3 u = Vector3.Lerp(rim[e], rim[(e + 1) % 4], k / 4f), v = Vector3.Lerp(rim[e], rim[(e + 1) % 4], (k + 0.7f) / 4f);
                                s.Tri(MarsMat.GlassGrow, u, v, Vector3.Lerp((u + v) * 0.5f, mid, 0.1f + R() * 0.35f), outward);
                            }
                    }
                    else if (what < 0.22f) s.Face(MarsMat.TarpWhite, p0, p1, p2, p3, outward);
                    else s.Face(MarsMat.GlassGrow, p0, p1, p2, p3, outward);
                }

            // raised beds (waist high cover) with soil, stems and leaves
            foreach (float x in new[] { cx - 3.6f, cx + 3.6f })
                foreach (float z in new[] { -6.0f, 6.0f })
                {
                    c.Solid(gh, "GH_Planter", new Vector3(x, fy + 0.52f, z), new Vector3(1.5f, 1.04f, 4.8f), SurfaceType.Concrete, null);
                    s.Bevel(MarsMat.PaintWhite, new Vector3(x, fy + 0.5f, z), new Vector3(1.44f, 0.98f, 4.74f), Quaternion.identity, 0.1f);
                    s.Bevel(MarsMat.DarkSteel, new Vector3(x, fy + 1.0f, z), new Vector3(1.56f, 0.09f, 4.86f), Quaternion.identity, 0.03f);
                    s.Bevel(MarsMat.Char, new Vector3(x, fy + 1.04f, z), new Vector3(1.34f, 0.05f, 4.62f), Quaternion.identity, 0.01f);
                    for (float dz = -2.2f; dz <= 2.21f; dz += 0.34f)
                        for (float dx = -0.42f; dx <= 0.43f; dx += 0.42f)
                            Plant(s, new Vector3(x + dx + R() * 0.12f - 0.06f, fy + 1.06f, z + dz + R() * 0.12f - 0.06f), 0.18f + R() * 0.42f, rng);
                    s.Tube(MarsMat.PipeOrange, 0.028f, 6, new Vector3(x - 0.55f, fy + 1.12f, z - 2.3f), new Vector3(x - 0.55f, fy + 1.12f, z + 2.3f), new Vector3(x - 0.55f, fy + 2.3f, z + 2.45f));
                }

            foreach (float z in new[] { -7.5f, -2.5f, 2.5f, 7.5f })
            {
                s.Tube(MarsMat.DarkSteel, 0.05f, 6, new Vector3(cx - 2.6f, fy + 3.7f, z), new Vector3(cx + 2.6f, fy + 3.7f, z));
                s.Bevel(MarsMat.DarkSteel, new Vector3(cx, fy + 3.63f, z), new Vector3(4.3f, 0.09f, 0.34f), Quaternion.identity, 0.03f);
                s.Bevel(MarsMat.LampGrow, new Vector3(cx, fy + 3.575f, z), new Vector3(4.1f, 0.02f, 0.2f), Quaternion.identity, 0.005f);
                for (int k = -1; k <= 1; k += 2) s.Tube(MarsMat.DarkSteel, 0.012f, 4, new Vector3(cx + k * 1.8f, fy + 3.7f, z), new Vector3(cx + k * 1.8f, fy + 4.75f, z));
            }
            // water tanks, a bench with trays, fallen things
            for (int k = -1; k <= 1; k += 2)
            {
                var at = new Vector3(cx + k * 5.4f, fy, k * 1.0f + 10.1f * k);
                c.Solid(gh, "GH_Water", at + Vector3.up * 0.8f, new Vector3(1.2f, 1.6f, 1.2f), SurfaceType.Metal, null);
                s.Lathe(MarsMat.PaintWhite, at, Quaternion.identity, 20, new(0.55f, 0f), new(0.62f, 0.08f), new(0.62f, 1.4f), new(0.5f, 1.56f), new(0.12f, 1.62f), new(0.12f, 1.72f), new(0f, 1.72f));
                s.Lathe(MarsMat.DarkSteel, at, Quaternion.identity, 20, new(0.62f, 0.46f), new(0.645f, 0.48f), new(0.645f, 0.54f), new(0.62f, 0.56f));
            }
            for (int i = 0; i < 26; i++)
            {
                var at = new Vector3(cx + R() * 11f - 5.5f, fy + 0.02f, R() * 20f - 10f);
                if (R() < 0.5f) s.Bevel(MarsMat.PaintRust, at + Vector3.up * 0.04f, new Vector3(0.5f, 0.09f, 0.3f), Quaternion.Euler(R() * 14f, R() * 360f, 0f), 0.02f);
                else s.Tri(MarsMat.GlassGrow, at, at + new Vector3(R() * 0.3f, 0.02f, R() * 0.1f), at + new Vector3(R() * 0.1f, 0.012f, R() * 0.3f), Vector3.up);
            }
        }

        private static void Plant(MarsShape s, Vector3 foot, float tall, System.Random rng)
        {
            float R() => (float)rng.NextDouble();
            Vector3 top = foot + new Vector3(R() * 0.08f - 0.04f, tall, R() * 0.08f - 0.04f);
            s.Tube(MarsMat.HydroPlant, 0.008f, 3, foot, top);
            int leaves = 5 + rng.Next(6);
            for (int i = 0; i < leaves; i++)
            {
                Vector3 at = Vector3.Lerp(foot, top, 0.2f + 0.8f * i / leaves);
                var q = Quaternion.Euler(0f, i * 137f + R() * 40f, 0f);
                float len = 0.08f + R() * 0.12f, wide = len * 0.36f;
                Vector3 tip = at + q * new Vector3(0f, len * (R() * 0.8f - 0.25f), len);
                Vector3 l = at + q * new Vector3(-wide, len * 0.3f, len * 0.5f), r = at + q * new Vector3(wide, len * 0.3f, len * 0.5f);
                for (int f = -1; f <= 1; f += 2)
                {
                    s.Tri(MarsMat.HydroPlant, at, l, tip, Vector3.up * f);
                    s.Tri(MarsMat.HydroPlant, at, tip, r, Vector3.up * f);
                }
            }
        }
    }
}
