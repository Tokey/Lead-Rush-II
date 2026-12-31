using LR2.Combat;
using UnityEngine;

namespace LR2.World.Mars
{
    public static partial class MarsStructures
    {
        /// <summary>A wall of panels on a steel frame, solid as one box. Axis x or z is the long one.</summary>
        private static void PanelWall(MarsContext c, Transform home, MarsShape s, Vector3 at, Vector3 size, System.Random rng)
        {
            float R() => (float)rng.NextDouble();
            c.Solid(home, "Wall", at, size, SurfaceType.Metal, null);
            bool alongX = size.x > size.z;
            float len = alongX ? size.x : size.z, thick = alongX ? size.z : size.x;
            Vector3 u = alongX ? Vector3.right : Vector3.forward, n = alongX ? Vector3.forward : Vector3.right;
            Vector3 Sz(float a, float b, float d) => alongX ? new Vector3(a, b, d) : new Vector3(d, b, a);
            int parts = Mathf.Max(1, Mathf.RoundToInt(len / 1.35f));
            var cut = new float[parts + 1];
            for (int i = 1; i <= parts; i++) cut[i] = len * i / parts + (i < parts ? (R() - 0.5f) * 0.7f : 0f);
            float foot = at.y - size.y * 0.5f;
            for (int i = 0; i < parts; i++)
            {
                float w = cut[i + 1] - cut[i];
                Vector3 mid = at + u * (-len * 0.5f + (cut[i] + cut[i + 1]) * 0.5f);
                for (int f = -1; f <= 1; f += 2)
                {
                    Vector3 skin = mid + n * (f * thick * 0.5f);
                    // dirt and blown sand low down
                    s.Bevel(MarsMat.RegolithDark, new Vector3(skin.x, foot + 0.11f + R() * 0.07f, skin.z), Sz(w - 0.04f, 0.24f + R() * 0.2f, 0.012f), Quaternion.identity, 0.004f);
                    int what = rng.Next(6);
                    if (what == 0)      // a recessed hatch
                    {
                        s.Bevel(MarsMat.DarkSteel, new Vector3(skin.x, foot + 1.2f, skin.z), Sz(0.74f, 1.3f, 0.05f), Quaternion.identity, 0.02f);
                        s.Bevel(MarsMat.LanderHull, new Vector3(skin.x, foot + 1.2f, skin.z) + n * (f * 0.022f), Sz(0.62f, 1.18f, 0.02f), Quaternion.identity, 0.008f);
                        s.Bevel(MarsMat.DarkSteel, new Vector3(skin.x, foot + 1.2f, skin.z) + n * (f * 0.05f) + u * 0.2f, Sz(0.05f, 0.24f, 0.04f), Quaternion.identity, 0.01f);
                    }
                    else if (what == 1) // a louvred vent
                        for (int l = 0; l < 5; l++) s.Bevel(MarsMat.Char, new Vector3(skin.x, foot + 2.6f + l * 0.09f, skin.z), Sz(0.62f, 0.045f, 0.06f), Quaternion.identity, 0.012f);
                    else if (what == 2) // a conduit with a junction box
                    {
                        Vector3 c0 = new Vector3(skin.x, foot + 0.1f, skin.z) + n * (f * 0.05f);
                        s.Tube(MarsMat.DarkSteel, 0.03f, 6, c0, c0 + Vector3.up * (size.y - 0.4f), c0 + Vector3.up * (size.y - 0.25f) + u * 0.5f);
                        s.Bevel(MarsMat.PaintRust, c0 + Vector3.up * 1.5f, Sz(0.22f, 0.3f, 0.09f), Quaternion.identity, 0.02f);
                    }
                }
                s.Bevel(R() < 0.2f ? MarsMat.PaintRust : MarsMat.PaintWhite, mid, Sz(w - 0.03f, size.y, thick - 0.08f), Quaternion.identity, 0.05f);
                for (int f = -1; f <= 1; f += 2)
                {
                    s.Bevel(MarsMat.DarkSteel, mid + n * (f * thick * 0.5f) + u * (w * 0.5f - 0.02f), Sz(0.08f, size.y, 0.06f), Quaternion.identity, 0.015f);
                    if (R() < 0.6f)
                    {
                        float h = R() * (size.y * 0.7f) - size.y * 0.35f;
                        s.Bevel(MarsMat.PaintWhite, mid + n * (f * (thick * 0.5f - 0.03f)) + Vector3.up * h, Sz(w * 0.62f, 0.34f, 0.03f), Quaternion.identity, 0.01f);
                    }
                    for (int k = 0; k < 2; k++)
                        if (R() < 0.4f) MarsScatter.Pock(s, mid + n * (f * (thick * 0.5f - 0.035f)) + u * (R() * w * 0.7f - w * 0.35f) + Vector3.up * (R() * size.y * 0.8f - size.y * 0.4f), n * f, 0.018f + R() * 0.02f);
                }
            }
            for (int k = -1; k <= 1; k += 2)
                s.Bevel(MarsMat.DarkSteel, at + Vector3.up * (k * (size.y * 0.5f - 0.07f)), Sz(len + 0.02f, 0.16f, thick + 0.08f), Quaternion.identity, 0.04f);
        }

        private static void BuildAssayLab(MarsContext c, Transform home, MarsShape s)
        {
            float cx = 26f, fy = MarsPlan.AssayFloor;
            var lab = MarsContext.Child(home, "AssayCrusher");
            var rng = c.Rng("assay_lab");
            float R() => (float)rng.NextDouble();

            c.Solid(lab, "Lab_Foundation", new Vector3(cx, fy - 0.7f, 0f), new Vector3(15.6f, 1.4f, 22.8f), SurfaceType.Concrete, MarsMat.Concrete);
            for (float z = -11.4f; z <= 11.5f; z += 2.28f)
                for (int k = -1; k <= 1; k += 2)
                    s.Bevel(MarsMat.DarkSteel, new Vector3(cx + k * 7.8f, fy - 0.35f, z), new Vector3(0.14f, 0.7f, 0.22f), Quaternion.identity, 0.03f);

            foreach (float z in new[] { -3.2f, 3.2f }) PanelWall(c, lab, s, new Vector3(19.7f, fy + 2f, z), new Vector3(0.4f, 4f, 3.6f), rng);
            c.Solid(lab, "Lab_WallW_L", new Vector3(19.7f, fy + 3.3f, 0f), new Vector3(0.4f, 1.4f, 2.8f), SurfaceType.Metal, MarsMat.DarkSteel);
            PanelWall(c, lab, s, new Vector3(32.3f, fy + 2f, 0f), new Vector3(0.4f, 4f, 10f), rng);
            for (int end = -1; end <= 1; end += 2)
            {
                float z = end * 4.9f;
                PanelWall(c, lab, s, new Vector3(cx - 3.8f, fy + 2f, z), new Vector3(5f, 4f, 0.4f), rng);
                PanelWall(c, lab, s, new Vector3(cx + 3.8f, fy + 2f, z), new Vector3(5f, 4f, 0.4f), rng);
                c.Solid(lab, "Lab_EndLin", new Vector3(cx, fy + 3.3f, z), new Vector3(2.6f, 1.4f, 0.4f), SurfaceType.Metal, MarsMat.DarkSteel);
                s.Bevel(MarsMat.SafetyYellow, new Vector3(cx, fy + 2.68f, z + end * 0.26f), new Vector3(2.8f, 0.16f, 0.18f), Quaternion.identity, 0.04f);
                for (int k = -1; k <= 1; k += 2)
                    s.Bevel(MarsMat.DarkSteel, new Vector3(cx + k * 1.36f, fy + 1.3f, z), new Vector3(0.2f, 2.62f, 0.56f), Quaternion.identity, 0.05f);
                s.Bevel(MarsMat.LampRed, new Vector3(cx, fy + 2.95f, z + end * 0.24f), new Vector3(0.34f, 0.12f, 0.08f), Quaternion.identity, 0.03f);
                // long windows (dark glass in frames, both faces)
                for (int k = -1; k <= 1; k += 2)
                    for (int f = -1; f <= 1; f += 2)
                    {
                        var at = new Vector3(cx + k * 3.8f, fy + 2.1f, z + f * 0.22f);
                        s.Bevel(MarsMat.DarkSteel, at, new Vector3(2.3f, 1.05f, 0.05f), Quaternion.identity, 0.02f);
                        s.Bevel(MarsMat.SolarCell, at + Vector3.forward * f * 0.02f, new Vector3(2.1f, 0.86f, 0.02f), Quaternion.identity, 0.005f);
                        s.Bevel(MarsMat.DarkSteel, at + Vector3.forward * f * 0.04f, new Vector3(0.07f, 0.9f, 0.03f), Quaternion.identity, 0.008f);
                    }
            }

            float roof = MarsPlan.AssayCatwalk;
            c.Solid(lab, "Lab_Roof", new Vector3(cx, roof - 0.18f, 0f), new Vector3(13.4f, 0.36f, 10.6f), SurfaceType.Metal, MarsMat.DarkSteel);
            for (float x = 19.6f; x < 32.6f; x += 0.6f)
                s.Bevel(MarsMat.RustMetal, new Vector3(x, roof + 0.008f, 0f), new Vector3(0.46f, 0.02f, 10.4f), Quaternion.identity, 0.006f);
            for (int ix = 0; ix < 6; ix++)
                for (int iz = 0; iz < 4; iz++)
                    s.Bevel(MarsMat.PaintWhite, new Vector3(cx - 5.4f + ix * 2.16f, roof - 0.375f, -3.75f + iz * 2.5f), new Vector3(2.1f, 0.025f, 2.44f), Quaternion.identity, 0.008f);
            for (int ix = 0; ix <= 6; ix++)
                s.Bevel(MarsMat.DarkSteel, new Vector3(cx - 6.48f + ix * 2.16f, roof - 0.42f, 0f), new Vector3(0.09f, 0.12f, 10f), Quaternion.identity, 0.02f);
            // low parapet cover and clutter on the roof
            foreach (float z in new[] { -2.8f, 2.8f })
            {
                c.Solid(lab, "Lab_Parapet", new Vector3(19.55f, roof + 0.5f, z), new Vector3(0.24f, 1f, 3f), SurfaceType.Metal, null);
                s.Bevel(MarsMat.PaintRust, new Vector3(19.55f, roof + 0.5f, z), new Vector3(0.2f, 0.96f, 2.96f), Quaternion.identity, 0.05f);
                for (int i = 0; i < 5; i++) MarsScatter.Pock(s, new Vector3(19.445f, roof + 0.2f + R() * 0.6f, z + R() * 2.6f - 1.3f), Vector3.left, 0.022f);
            }
            foreach (var at in new[] { new Vector3(23f, roof, -3.4f), new Vector3(27.5f, roof, 3.2f) })
            {
                c.Solid(lab, "Lab_Vent", at + Vector3.up * 0.55f, new Vector3(1.8f, 1.1f, 1.3f), SurfaceType.Metal, null);
                s.Bevel(MarsMat.LanderHull, at + Vector3.up * 0.55f, new Vector3(1.76f, 1.06f, 1.26f), Quaternion.identity, 0.12f);
                for (int i = 0; i < 6; i++) s.Bevel(MarsMat.Char, at + new Vector3(-0.89f, 0.22f + i * 0.13f, 0f), new Vector3(0.04f, 0.07f, 1f), Quaternion.identity, 0.01f);
                s.Lathe(MarsMat.DarkSteel, at + Vector3.up * 1.08f, Quaternion.identity, 16, new(0.45f, 0f), new(0.45f, 0.18f), new(0.5f, 0.2f), new(0.35f, 0.24f), new(0f, 0.2f));
            }
            s.Tube(MarsMat.PaintWhite, 0.07f, 8, new Vector3(31.4f, roof, 0f), new Vector3(31.4f, roof + 2.4f, 0f));
            s.Lathe(MarsMat.PaintWhite, new Vector3(31.4f, roof + 2.4f, 0f), Quaternion.Euler(0f, 0f, 55f), 18, new(0.05f, 0f), new(0.45f, 0.08f), new(0.75f, 0.24f));

            // crusher houses with hoppers on top
            foreach (int side in new[] { -1, 1 })
            {
                float z = side * 8.4f, x = cx + 1.5f;
                c.Solid(lab, "Crusher_Hopper", new Vector3(x, fy + 2.4f, z), new Vector3(5.4f, 4.8f, 4.2f), SurfaceType.Metal, null);
                s.Bevel(MarsMat.RustMetal, new Vector3(x, fy + 2.4f, z), new Vector3(5.2f, 4.8f, 4f), Quaternion.identity, 0.15f);
                for (float dx = -2.6f; dx <= 2.61f; dx += 1.3f)
                    for (int k = -1; k <= 1; k += 2)
                        s.Bevel(MarsMat.PaintRust, new Vector3(x + dx, fy + 2.4f, z + k * 2.04f), new Vector3(0.18f, 4.8f, 0.14f), Quaternion.identity, 0.03f);
                for (float dz = -1.3f; dz <= 1.31f; dz += 1.3f)
                    for (int k = -1; k <= 1; k += 2)
                        s.Bevel(MarsMat.PaintRust, new Vector3(x + k * 2.64f, fy + 2.4f, z + dz), new Vector3(0.14f, 4.8f, 0.18f), Quaternion.identity, 0.03f);
                foreach (float y in new[] { 0.3f, 2.3f, 4.6f })
                    s.Bevel(MarsMat.DarkSteel, new Vector3(x, fy + y, z), new Vector3(5.44f, 0.2f, 4.24f), Quaternion.identity, 0.05f);
                // the hopper: rusted ore funnel with an angle-iron rim, ribs, corner legs and dust streaks
                s.Lathe(MarsMat.RustMetal, new Vector3(x, fy + 4.8f, z), Quaternion.Euler(0f, 45f, 0f), 4, new(1.3f, 0f), new(2.55f, 1.9f), new(2.4f, 1.9f), new(1.2f, 0.2f));
                c.Solid(lab, "Hopper_Funnel", new Vector3(x, fy + 5.75f, z), new Vector3(2.8f, 1.9f, 2.8f), SurfaceType.Metal, null);
                for (int k = 0; k < 4; k++)
                {
                    var q = Quaternion.Euler(0f, k * 90f, 0f);
                    Vector3 o = new Vector3(x, fy + 4.8f, z);
                    s.Strut(MarsMat.DarkSteel, o + q * new Vector3(-1.82f, 1.9f, 1.82f), o + q * new Vector3(1.82f, 1.9f, 1.82f), 0.14f, 0.12f);
                    s.Strut(MarsMat.DarkSteel, o + q * new Vector3(1.82f, 1.9f, 1.82f), o + q * new Vector3(0.94f, 0f, 0.94f), 0.14f);
                    s.Strut(MarsMat.DarkSteel, o + q * new Vector3(1.6f, 1.45f, 1.6f), o + q * new Vector3(1.6f, 0f, 1.6f), 0.12f);
                    for (int r = -1; r <= 1; r++)
                        s.Strut(r == 0 ? MarsMat.RegolithDark : MarsMat.PaintRust, o + q * new Vector3(r * 0.95f, 1.86f, 1.83f), o + q * new Vector3(r * 0.5f, 0.05f, 0.96f), r == 0 ? 0.3f : 0.09f, 0.04f);
                }
                s.FlangedPipe(MarsMat.PipeOrange, MarsMat.DarkSteel, new Vector3(cx - 1.2f, fy + 3.6f, z), new Vector3(cx - 5.2f, fy + 3.6f, z), 0.32f, 12);
                s.Tube(MarsMat.PipeOrange, 0.32f, 12, new Vector3(cx - 5.2f, fy + 3.6f, z), new Vector3(cx - 5.7f, fy + 3.3f, z), new Vector3(cx - 5.8f, fy - 0.1f, z));
                c.Solid(lab, "Pipe_Drop", new Vector3(cx - 5.8f, fy + 1.6f, z), new Vector3(0.66f, 3.4f, 0.66f), SurfaceType.Metal, null);
                MarsMachines.Wheel(s, new Vector3(cx - 6.3f, fy + 1.2f, z), Quaternion.Euler(0f, 0f, 90f), 0.3f, MarsMat.SafetyYellow);
            }

            BuildStair(c, lab, s, new Vector3(30.4f, fy, -11.4f), new Vector3(30.4f, roof, -5.2f), 1.8f);
            BuildStair(c, lab, s, new Vector3(30.4f, fy, 11.4f), new Vector3(30.4f, roof, 5.2f), 1.8f);

            // inside: the sample console, benches with instruments, racks of cores, lockers
            c.Solid(lab, "Lab_Console", new Vector3(cx, fy + 0.55f, 0f), new Vector3(1.2f, 1.1f, 3.8f), SurfaceType.Metal, null);
            s.Bevel(MarsMat.PaintWhite, new Vector3(cx, fy + 0.5f, 0f), new Vector3(1.14f, 1f, 3.74f), Quaternion.identity, 0.12f);
            s.Bevel(MarsMat.DarkSteel, new Vector3(cx, fy + 1.04f, 0f), new Vector3(1.24f, 0.1f, 3.84f), Quaternion.identity, 0.03f);
            for (float z = -1.3f; z <= 1.31f; z += 0.85f)
            {
                var tilt = Quaternion.Euler(0f, 0f, 14f);
                s.Bevel(MarsMat.Char, new Vector3(cx + 0.1f, fy + 1.36f, z), new Vector3(0.06f, 0.42f, 0.66f), tilt, 0.02f);
                int screen = Mathf.RoundToInt((z + 1.3f) / 0.85f);
                var face = new Vector3(cx + 0.062f, fy + 1.37f, z);
                if (screen != 2) s.Bevel(MarsMat.Screen, face, new Vector3(0.012f, 0.34f, 0.58f), tilt, 0.003f);
                Vector3 S(float up, float side, float off) => face + tilt * new Vector3(-off, up, side);
                if (screen != 2)
                {
                    // a readout: grid lines, a bar chart, a fault line
                    for (int l = 1; l < 4; l++) s.Bevel(MarsMat.Char, S(-0.17f + l * 0.085f, 0f, 0.008f), new Vector3(0.002f, 0.007f, 0.56f), tilt, 0.001f);
                    for (int b = 0; b < 9; b++)
                    {
                        float h = 0.03f + R() * 0.11f;
                        s.Bevel(MarsMat.Char, S(-0.155f + h * 0.5f, -0.25f + b * 0.038f, 0.01f), new Vector3(0.002f, h, 0.024f), tilt, 0.001f);
                    }
                    for (int l = 0; l < 5; l++) s.Bevel(l == 1 ? MarsMat.LampRed : MarsMat.Char, S(0.125f - l * 0.042f, 0.15f, 0.01f), new Vector3(0.002f, 0.014f, 0.09f + R() * 0.13f), tilt, 0.001f);
                }
                else s.Tube(MarsMat.LanderHull, 0.002f, 3, S(0.15f, -0.2f, 0.006f), S(0.01f, 0.02f, 0.006f), S(0.05f, 0.11f, 0.006f), S(-0.14f, 0.24f, 0.006f));
                s.Bevel(MarsMat.Char, new Vector3(cx - 0.35f, fy + 1.1f, z), new Vector3(0.24f, 0.03f, 0.55f), Quaternion.identity, 0.008f);
            }
            foreach (float z in new[] { -4.2f, 4.2f })
            {
                c.Solid(lab, "Lab_Bench", new Vector3(cx + 3.9f, fy + 0.45f, z), new Vector3(3.6f, 0.9f, 0.85f), SurfaceType.Metal, null);
                s.Bevel(MarsMat.DarkSteel, new Vector3(cx + 3.9f, fy + 0.9f, z), new Vector3(3.64f, 0.08f, 0.88f), Quaternion.identity, 0.02f);
                for (float x = 24.2f + 0.1f * 40f; x < 31.6f; x += 0.9f)
                {
                    s.Bevel(MarsMat.PaintWhite, new Vector3(x + 0.3f, fy + 0.45f, z), new Vector3(0.82f, 0.82f, 0.78f), Quaternion.identity, 0.04f);
                    s.Bevel(MarsMat.DarkSteel, new Vector3(x + 0.3f, fy + 0.66f, z - Mathf.Sign(z) * 0.4f), new Vector3(0.4f, 0.05f, 0.04f), Quaternion.identity, 0.01f);
                }
                for (int i = 0; i < 9; i++)
                {
                    var at = new Vector3(28.4f + R() * 3f, fy + 0.94f, z + R() * 0.5f - 0.25f);
                    if (i % 3 == 0) MarsRocks.Add(s, 1, i, at + Vector3.up * 0.08f, new Vector3(0.11f, 0.08f, 0.1f), Quaternion.Euler(0f, R() * 360f, 0f), MarsMat.RockRust, false);
                    else if (i % 3 == 1) s.Lathe(MarsMat.GlassDirty, at, Quaternion.identity, 10, new(0.06f, 0f), new(0.06f, 0.16f), new(0.025f, 0.2f), new(0.025f, 0.26f));
                    else
                    {
                        s.Bevel(MarsMat.LanderHull, at + Vector3.up * 0.14f, new Vector3(0.22f, 0.28f, 0.2f), Quaternion.Euler(0f, R() * 60f - 30f, 0f), 0.04f);
                        s.Tube(MarsMat.Char, 0.035f, 8, at + new Vector3(0f, 0.26f, 0f), at + new Vector3(0f, 0.4f, -0.06f));
                    }
                }
                // shelves of drill cores on the end wall
                float wz = z + Mathf.Sign(z) * 0.4f;
                for (float y = 1.7f; y < 3.2f; y += 0.5f)
                {
                    s.Bevel(MarsMat.DarkSteel, new Vector3(cx - 3.8f, fy + y, wz), new Vector3(4f, 0.04f, 0.42f), Quaternion.identity, 0.01f);
                    for (float x = cx - 5.6f; x < cx - 2f; x += 0.16f)
                        if (R() < 0.8f) s.Cylinder(R() < 0.5f ? MarsMat.RockTan : R() < 0.5f ? MarsMat.Basalt : MarsMat.RockRust,
                            new Vector3(x, fy + y + 0.09f, wz - 0.18f), new Vector3(x, fy + y + 0.09f, wz + 0.18f), 0.065f, 0.065f, 8, true);
                }
            }
            for (int i = 0; i < 6; i++)
            {
                float z = -2.5f + i * 0.62f + (i > 2 ? 1.3f : 0f);
                var at = new Vector3(31.75f, fy + 1f, z);
                c.Solid(lab, "Lab_Locker", at, new Vector3(0.6f, 2f, 0.58f), SurfaceType.Metal, null);
                s.Bevel(i == 2 ? MarsMat.PaintRust : MarsMat.LanderHull, at, new Vector3(0.58f, 1.98f, 0.56f), Quaternion.identity, 0.04f);
                for (int k = 0; k < 3; k++) s.Bevel(MarsMat.Char, at + new Vector3(-0.3f, 0.55f + k * 0.08f, 0f), new Vector3(0.012f, 0.03f, 0.34f), Quaternion.identity, 0.003f);
            }
            // fallen chair, papers and broken plate on the floor
            for (int i = 0; i < 40; i++)
            {
                var at = new Vector3(cx + R() * 11f - 5.5f, fy + 0.008f, R() * 8f - 4f);
                s.Bevel(i % 3 == 0 ? MarsMat.PaintWhite : MarsMat.DarkSteel, at, new Vector3(0.1f + R() * 0.18f, 0.008f, 0.07f + R() * 0.14f), Quaternion.Euler(0f, R() * 360f, 0f), 0.002f);
            }
            foreach (float z in new[] { -2.6f, 2.6f })
                s.Tube(MarsMat.PipeOrange, 0.06f, 8, new Vector3(19.95f, fy + 2.86f, z), new Vector3(32f, fy + 2.86f, z));
            s.Bevel(MarsMat.LampCool, new Vector3(cx - 2.6f, fy + 3f, 0f), new Vector3(2.2f, 0.06f, 0.2f), Quaternion.identity, 0.015f);
            s.Bevel(MarsMat.LampWarm, new Vector3(cx + 2.6f, fy + 3f, 0f), new Vector3(2.2f, 0.06f, 0.2f), Quaternion.identity, 0.015f);
        }
    }
}
