using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>
    /// The road culvert over the riverbed: cast piers in lifts, portal head beams and wing walls, ribs under the deck, broken parapets,
    /// bare reinforcement, fallen lumps and rubble at both mouths.
    /// </summary>
    public static class DesertLandCulvert
    {
        public static void Build(DesertContext c, Transform home)
        {
            var con = new LandMesh(); var steel = new LandMesh(); var road = new LandMesh(); var dirt = new LandMesh(); var stone = new LandMesh();
            float cy = DesertPlan.CulvertTopY, bed = DesertPlan.WadiY;
            var rng = c.Rng("land culvert");
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            // two piers, cast in three lifts with joints between
            foreach (float px in new[] { -6.4f, 3.6f })
            {
                float y = -2.5f;
                for (int lift = 0; lift < 3; lift++)
                {
                    float h = lift == 2 ? -0.1f - y : 0.78f;
                    con.Box(new Vector3(px, y + h * 0.5f, 1f), new Vector3(3.2f - lift * 0.04f, h - 0.025f, 6.8f - lift * 0.05f), Quaternion.identity, 0.04f, 210 + lift + (int)px, 0.05f);
                    y += h;
                }
                DesertLand.Box(home, new Vector3(px, -1.2f, 1f), new Vector3(3.2f, 2.3f, 6.8f), Quaternion.identity, SurfaceType.Concrete);
            }
            // deck slab, its ribs and the road on it
            con.Box(new Vector3(-1.4f, cy - 0.27f, 1f), new Vector3(13.2f, 0.46f, 6.8f), Quaternion.identity, 0.05f, 220, 0.06f);
            DesertLand.Box(home, new Vector3(-1.4f, cy - 0.25f, 1f), new Vector3(13.2f, 0.5f, 6.8f), Quaternion.identity, SurfaceType.Concrete);
            road.Quad(new Vector3(-8f, cy + 0.004f, -1.85f), new Vector3(-8f, cy + 0.004f, 3.85f), new Vector3(5.2f, cy + 0.004f, 3.85f), new Vector3(5.2f, cy + 0.004f, -1.85f),
                new Vector2(0.1f, -0.55f), new Vector2(0.9f, -0.55f), new Vector2(0.9f, 0.37f), new Vector2(0.1f, 0.37f));
            foreach (float z in new[] { -0.6f, 1f, 2.6f })
                con.Box(new Vector3(-1.4f, -0.155f, z), new Vector3(6.85f, 0.11f, 0.3f), Quaternion.identity, 0.02f, 230, 0.02f);

            // portals: a head beam over each mouth, chamfer blocks in the corners, wing walls that hold the banks
            foreach (float face in new[] { -1f, 1f })
            {
                float z = face < 0f ? -2.4f : 4.4f;
                con.Box(new Vector3(-1.4f, 0.14f, z + face * 0.11f), new Vector3(7.7f, 0.52f, 0.3f), Quaternion.identity, 0.05f, 240 + (int)face, 0.07f);
                con.Box(new Vector3(-1.4f, -0.1f, z + face * 0.2f), new Vector3(7.3f, 0.12f, 0.16f), Quaternion.identity, 0.03f, 242, 0.03f);
                foreach (float side in new[] { -1f, 1f })
                {
                    float edge = side < 0f ? -4.8f : 2f;
                    con.Box(new Vector3(edge - side * 0.02f, -1.18f, z + face * 0.09f), new Vector3(0.42f, 2.2f, 0.26f), Quaternion.identity, 0.03f, 244, 0.05f);
                    // wing wall in three steps down into the bed
                    Vector3 from = new Vector3(edge + side * 0.05f, bed, z + face * 0.15f), to = new Vector3(edge + side * 1.7f, bed, z + face * 2.7f);
                    Vector3 run = to - from;
                    var q = Quaternion.LookRotation(run.normalized);
                    float len = run.magnitude / 3f;
                    for (int i = 0; i < 3; i++)
                    {
                        float h = 2.3f - i * 0.56f;
                        Vector3 mid = from + run * ((i + 0.5f) / 3f) + Vector3.up * (h * 0.5f - 0.2f);
                        con.Box(mid, new Vector3(0.42f, h, len + 0.04f), q, 0.07f, 250 + i + (int)(face * 7 + side * 3), 0.05f);
                        DesertLand.Box(home, mid, new Vector3(0.42f, h, len), q, SurfaceType.Concrete);
                        // bare bars stand out of the broken top
                        if (i > 0)
                            for (int b = 0; b < 3; b++)
                            {
                                Vector3 p = mid + Vector3.up * (h * 0.5f - 0.05f) + q * new Vector3(R(-0.13f, 0.13f), 0f, R(-0.3f, 0.3f));
                                steel.Tube(new[] { p, p + new Vector3(R(-0.06f, 0.06f), R(0.18f, 0.35f), R(-0.06f, 0.06f)), p + new Vector3(R(-0.25f, 0.25f), R(0.3f, 0.55f), R(-0.25f, 0.25f)) }, 0.011f, 4, false);
                            }
                    }
                }
                // drain stubs through the head beam
                foreach (float x in new[] { -3.3f, 0.6f })
                {
                    steel.Tube(new[] { new Vector3(x, 0.14f, z), new Vector3(x, 0.12f, z + face * 0.42f) }, 0.09f, 10, false);
                    dirt.Quad(new Vector3(x - 0.14f * -face, 0.04f, z + face * 0.265f), new Vector3(x - 0.07f * -face, -0.34f, z + face * 0.265f),
                        new Vector3(x + 0.07f * -face, -0.34f, z + face * 0.265f), new Vector3(x + 0.14f * -face, 0.04f, z + face * 0.265f));
                }
                // fallen lumps of the parapet and rubble at the mouth
                for (int i = 0; i < 26; i++)
                {
                    bool big = i < 3;
                    float x = i % 2 == 0 ? R(-5.4f, -3.6f) : R(0.8f, 2.6f), zz = z + face * R(0.5f, big ? 2.0f : 3.6f);
                    float s = big ? R(0.3f, 0.55f) : R(0.05f, 0.19f);
                    Vector3 p = new Vector3(x, DesertPlan.GroundY(x, zz) + s * 0.3f, zz);
                    var mark = con.Mark;
                    var q = Quaternion.Euler(R(-25f, 25f), R(0f, 360f), R(-25f, 25f));
                    if (big) con.Box(p, new Vector3(s * 2.1f, s * 1.1f, s * 1.5f), q, s * 0.7f, 260 + i + (int)face, s * 0.2f);
                    else stone.Boulder(p, new Vector3(s, s * 0.7f, s * 1.1f), q, 270 + i * 3 + (int)face, 1);
                    if (big)
                    {
                        con.Solid(c, home, mark, SurfaceType.Concrete);
                        for (int b = 0; b < 2; b++)
                            steel.Tube(new[] { p, p + q * new Vector3(s * 1.3f, R(-0.1f, 0.3f), R(-0.3f, 0.3f)), p + q * new Vector3(s * 1.9f, R(0.1f, 0.6f), R(-0.4f, 0.4f)) }, 0.012f, 4, false);
                    }
                }
            }
            Parapet(c, home, con, steel, -2.1f, 310, rng);
            Parapet(c, home, con, steel, 4.1f, 340, rng);
            // water stains run down the pier faces and the head beams, a silt line shows how high the flood stood
            foreach (float face in new[] { -1f, 1f })
            {
                float z = face < 0f ? -2.412f : 4.412f;
                foreach (float px in new[] { -6.4f, 3.6f })
                    for (int i = 0; i < 7; i++)
                    {
                        float x = px + R(-1.45f, 1.45f), top = R(-0.5f, -0.1f), w = R(0.04f, 0.2f), low = top - R(0.5f, 1.7f), zz = z + face * 0.004f;
                        var a = new Vector3(x - w * 0.5f, top, zz); var b = new Vector3(x + w * 0.5f, top, zz); var e = new Vector3(x + R(-0.05f, 0.05f), low, zz);
                        if (face < 0f) dirt.Tri(a, b, e); else dirt.Tri(b, a, e);
                    }
                foreach (float px in new[] { -6.4f, 3.6f })
                    dirt.Box(new Vector3(px, bed + 0.55f, z), new Vector3(3.16f, 0.07f, 0.012f), Quaternion.Euler(0f, 0f, R(-1f, 1f)), 0.05f, (int)(px * 9f + face));
            }

            // the ways up onto the deck
            foreach (float side in new[] { -1f, 1f })
            {
                var at = new Vector3(side < 0f ? -9.6f : 6.8f, 0.22f, 1f);
                var q = Quaternion.Euler(0f, 0f, side < 0f ? 4f : -4f);
                con.Box(at, new Vector3(4f, 0.36f, 6f), q, 0.12f, 360 + (int)side, 0.1f);
                DesertLand.Box(home, at, new Vector3(4f, 0.36f, 6f), q, SurfaceType.Concrete);
                road.Quad(at + q * new Vector3(-1.9f, 0.186f, -2.7f), at + q * new Vector3(-1.9f, 0.186f, 2.7f), at + q * new Vector3(1.9f, 0.186f, 2.7f), at + q * new Vector3(1.9f, 0.186f, -2.7f),
                    new Vector2(0.1f, 0f), new Vector2(0.9f, 0f), new Vector2(0.9f, 0.27f), new Vector2(0.1f, 0.27f));
            }

            LR2Later.Do(() => con.Make(c, home, "Culvert_Concrete", DesertLandMats.Concrete(c), true));
            LR2Later.Do(() => steel.Make(c, home, "Culvert_Steel", c.Mat(DesertMat.SteelRust), true, false));
            LR2Later.Do(() => road.Make(c, home, "Culvert_Road", DesertLandMats.Road(c), false));
            LR2Later.Do(() => dirt.Make(c, home, "Culvert_Stains", c.Mat(DesertMat.AdobeDark), false, false));
            LR2Later.Do(() => stone.Make(c, home, "Culvert_Rubble", DesertLandMats.Rock(c, true), false, false));
        }

        /// <summary>A waist high barrier in pieces: sloped foot, one piece knocked aside, one broken short.</summary>
        private static void Parapet(DesertContext c, Transform home, LandMesh con, LandMesh steel, float z, int seed, System.Random rng)
        {
            float y = DesertPlan.CulvertTopY;
            float x = -7.2f;
            float[] lens = { 2.3f, 1.5f, 2.0f, 1.35f, 2.45f, 1.55f };
            for (int i = 0; i < 6; i++)
            {
                float len = lens[z < 0f ? i : 5 - i], h = 0.95f + (float)rng.NextDouble() * 0.2f, turn = (float)(rng.NextDouble() - 0.5) * 7f;
                if (i == 2 && z < 0f || i == 4 && z > 0f) h = 0.5f;
                var q = Quaternion.Euler(0f, turn, (float)(rng.NextDouble() - 0.5) * 3f);
                var at = new Vector3(x + len * 0.5f, y, z);
                if (i == 4 && z < 0f)
                {
                    // one is gone: it lies in the bed under its place, its bars stick out of the deck
                    var lie = new Vector3(at.x, DesertPlan.WadiY + 0.25f, z - 1.6f);
                    var tip = Quaternion.Euler(68f, 23f, 8f);
                    var mark = con.Mark;
                    con.Box(lie, new Vector3(len - 0.1f, 0.9f, 0.3f), tip, 0.2f, seed + 90, 0.07f);
                    con.Solid(c, home, mark, SurfaceType.Concrete);
                    for (int b = 0; b < 4; b++)
                    {
                        Vector3 p = at + new Vector3(-0.5f + b * 0.33f, 0f, 0f);
                        steel.Tube(new[] { p, p + new Vector3(0.03f, 0.16f, -0.04f), p + new Vector3(0.08f, 0.12f, -0.3f) }, 0.012f, 4, false);
                    }
                    x += len + 0.04f;
                    continue;
                }
                con.Box(at + Vector3.up * 0.14f, new Vector3(len - 0.05f, 0.28f, 0.56f), q, 0.03f, seed + i, 0.08f);
                con.Box(at + Vector3.up * (0.27f + (h - 0.27f) * 0.5f), new Vector3(len - 0.07f, h - 0.27f, 0.3f), q, h < 1f ? 0.26f : 0.04f, seed + i + 20, 0.05f);
                DesertLand.Box(home, at + Vector3.up * (h * 0.5f), new Vector3(len - 0.05f, h, 0.42f), q, SurfaceType.Concrete);
                if (h < 1f)
                    for (int b = 0; b < 4; b++)
                    {
                        Vector3 p = at + new Vector3(-0.6f + b * 0.4f, h - 0.08f, 0f);
                        steel.Tube(new[] { p, p + new Vector3(0.02f, 0.25f, 0.02f), p + new Vector3((float)rng.NextDouble() * 0.4f - 0.2f, 0.32f, (float)rng.NextDouble() * 0.5f - 0.25f) }, 0.012f, 4, false);
                    }
                x += len + 0.04f;
            }
        }
    }
}
