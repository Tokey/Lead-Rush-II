using LR2.Combat;
using UnityEngine;

namespace LR2.World.Mars
{
    public static partial class MarsStructures
    {
        /// <summary>The rotary rig over the bore: a grated deck on braced legs, the derrick, winch drum, control cabin, pipe.</summary>
        private static void BuildDrillRig(MarsContext c, Transform home, MarsShape s)
        {
            Vector3 ctr = MarsPlan.DrillCenter;
            float baseY = ctr.y, deckY = MarsPlan.DrillDeckY;
            var rig = MarsContext.Child(home, "DrillRig");
            Vector3 D(float x, float y, float z) => new Vector3(ctr.x + x, deckY + y, ctr.z + z);

            s.Lathe(MarsMat.Concrete, ctr, Quaternion.identity, 16, new(6.6f, -0.12f), new(5.9f, 0.14f), new(4.9f, 0.35f), new(1.3f, 0.35f), new(1.3f, -0.5f));

            // the pad stops feet where it is seen
            {
                var pv = new Vector3[32];
                var pt = new System.Collections.Generic.List<int>();
                for (int i = 0; i < 16; i++)
                {
                    float a = i / 16f * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    pv[i] = ctr + d * 6.6f + Vector3.down * 0.12f;
                    pv[i + 16] = ctr + d * 4.9f + Vector3.up * 0.33f;
                    int j = (i + 1) % 16;
                    pt.AddRange(new[] { i, i + 16, j, j, i + 16, j + 16 });
                    if (i > 0 && i < 15) pt.AddRange(new[] { 16, 16 + j, 16 + i, 0, i, j });
                }
                var pm = new Mesh { name = "MarsPadHit", vertices = pv, triangles = pt.ToArray() };
                c.MergedMeshes.Add(pm);
                var pad = new GameObject("Drill_Pad");
                pad.transform.SetParent(rig, false);
                var col = pad.AddComponent<MeshCollider>();
                col.sharedMesh = pm;
                col.convex = true;
                pad.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Concrete;
            }

            c.Solid(rig, "Drill_Deck", D(0f, -0.18f, 0f), new Vector3(11.2f, 0.36f, 9.4f), SurfaceType.Metal, null);
            s.Bevel(MarsMat.Char, D(0f, -0.2f, 0f), new Vector3(10.9f, 0.22f, 9.1f), Quaternion.identity, 0.03f);
            for (float x = -5.45f; x <= 5.5f; x += 0.27f)
                s.Bevel(MarsMat.RustMetal, D(x, -0.035f, 0f), new Vector3(0.18f, 0.07f, 9.3f), Quaternion.identity, 0.016f);
            for (int k = -1; k <= 1; k += 2)
            {
                s.Bevel(MarsMat.DarkSteel, D(0f, -0.2f, k * 4.68f), new Vector3(11.3f, 0.36f, 0.1f), Quaternion.identity, 0.025f);
                s.Bevel(MarsMat.DarkSteel, D(k * 5.58f, -0.2f, 0f), new Vector3(0.1f, 0.36f, 9.4f), Quaternion.identity, 0.025f);
                for (float x = -5.2f; x < 5.3f; x += 0.9f)
                    s.Bevel(MarsMat.SafetyYellow, D(x, -0.2f, k * 4.74f), new Vector3(0.45f, 0.3f, 0.03f), Quaternion.identity, 0.008f);
            }

            foreach (var off in new[] { new Vector2(-5.1f, -4.2f), new Vector2(5.1f, -4.2f), new Vector2(-5.1f, 4.2f), new Vector2(5.1f, 4.2f) })
            {
                Vector3 foot = new Vector3(ctr.x + off.x, baseY - 1.2f, ctr.z + off.y), top = D(off.x, 0f, off.y);
                c.Solid(rig, "Drill_Leg", (foot + top) * 0.5f, new Vector3(0.55f, top.y - foot.y, 0.55f), SurfaceType.Metal, null);
                Vector3 mid = (foot + top) * 0.5f;
                float len = top.y - foot.y;
                for (int k = -1; k <= 1; k += 2)
                    s.Bevel(MarsMat.PaintRust, mid + Vector3.forward * k * 0.2f, new Vector3(0.5f, len, 0.08f), Quaternion.identity, 0.02f);
                s.Bevel(MarsMat.RustMetal, mid, new Vector3(0.09f, len, 0.36f), Quaternion.identity, 0.02f);
                s.Bevel(MarsMat.DarkSteel, new Vector3(foot.x, baseY + 0.45f, foot.z), new Vector3(0.95f, 0.22f, 0.95f), Quaternion.identity, 0.04f);
                MarsScatter.Drift(s, new Vector3(foot.x, MarsPlan.GroundY(foot.x, foot.z), foot.z), 1.1f, 1.1f, 0.2f, 0f);
            }
            for (int k = -1; k <= 1; k += 2)
            {
                float yLow = baseY + 0.7f, yHigh = deckY - 0.45f;
                s.Tube(MarsMat.DarkSteel, 0.06f, 8, new Vector3(ctr.x + k * 5.1f, yLow, ctr.z - 4.1f), new Vector3(ctr.x + k * 5.1f, yHigh, ctr.z + 4.1f));
                s.Tube(MarsMat.DarkSteel, 0.06f, 8, new Vector3(ctr.x + k * 5.1f, yHigh, ctr.z - 4.1f), new Vector3(ctr.x + k * 5.1f, yLow, ctr.z + 4.1f));
                // railings along the east and west edges
                for (float z = -2.6f; z <= 2.61f; z += 1.3f)
                    s.Tube(MarsMat.DarkSteel, 0.035f, 6, D(k * 5.4f, 0f, z), D(k * 5.4f, 1.1f, z));
                s.Tube(MarsMat.SafetyYellow, 0.04f, 8, D(k * 5.4f, 1.1f, -2.6f), D(k * 5.4f, 1.1f, 2.6f));
                c.Solid(rig, "Drill_Parapet", D(k * 5.4f, 0.55f, 0f), new Vector3(0.14f, 1.1f, 5.2f), SurfaceType.Metal, null);
                s.Bevel(MarsMat.PaintRust, D(k * 5.4f, 0.5f, 0f), new Vector3(0.1f, 0.9f, 5.1f), Quaternion.identity, 0.02f);
                for (int i = 0; i < 9; i++)
                    MarsScatter.Pock(s, D(k * 5.46f, 0.2f + Mathf.Repeat(i * 0.37f, 0.6f), -2.3f + i * 0.55f), Vector3.right * k, 0.024f);
            }

            // derrick
            const int tiers = 6;
            const float step = 2f;
            for (int tier = 0; tier < tiers; tier++)
            {
                float y0 = tier * step, y1 = y0 + step;
                float w0 = Mathf.Lerp(2.3f, 0.8f, tier / (float)tiers), w1 = Mathf.Lerp(2.3f, 0.8f, (tier + 1f) / tiers);
                Vector2[] sq = { new(-1, -1), new(1, -1), new(1, 1), new(-1, 1) };
                for (int k = 0; k < 4; k++)
                {
                    Vector2 a = sq[k], b = sq[(k + 1) % 4];
                    Vector3 p0 = D(a.x * w0, y0, a.y * w0), p1 = D(a.x * w1, y1, a.y * w1), q0 = D(b.x * w0, y0, b.y * w0), q1 = D(b.x * w1, y1, b.y * w1);
                    s.Tube(MarsMat.PaintRust, 0.1f, 8, p0, p1);
                    s.Tube(MarsMat.DarkSteel, 0.05f, 6, p1, q1);
                    if (tier == 0) c.Solid(rig, "Derrick_Leg", (p0 + D(a.x * 0.8f, tiers * step, a.y * 0.8f)) * 0.5f, new Vector3(0.22f, 0.22f, Vector3.Distance(p0, D(a.x * 0.8f, tiers * step, a.y * 0.8f))),
                        Quaternion.LookRotation(D(a.x * 0.8f, tiers * step, a.y * 0.8f) - p0), SurfaceType.Metal, null);
                    else      // no braces across the deck at head height
                    {
                        s.Tube(MarsMat.DarkSteel, 0.035f, 5, p0, q1);
                        s.Tube(MarsMat.DarkSteel, 0.035f, 5, q0, p1);
                    }
                    s.Bevel(MarsMat.RustMetal, p1, new Vector3(0.3f, 0.3f, 0.3f), Quaternion.identity, 0.05f);
                }
                if (tier == 3)
                    s.Bevel(MarsMat.RustMetal, D(0f, y0 + 0.02f, w0 + 0.45f), new Vector3(w0 * 2f, 0.07f, 0.9f), Quaternion.identity, 0.015f);
            }
            float crown = tiers * step;
            s.Bevel(MarsMat.DarkSteel, D(0f, crown + 0.12f, 0f), new Vector3(2f, 0.24f, 2f), Quaternion.identity, 0.05f);
            for (int k = -1; k <= 1; k += 2)
                s.Lathe(MarsMat.SafetyYellow, D(k * 0.3f, crown + 0.6f, 0f), Quaternion.Euler(0f, 0f, 90f), 18, new(0.1f, -0.08f), new(0.45f, -0.08f), new(0.38f, 0f), new(0.45f, 0.08f), new(0.1f, 0.08f));
            s.Bevel(MarsMat.LampRed, D(0f, crown + 1.3f, 0f), new Vector3(0.24f, 0.3f, 0.24f), Quaternion.identity, 0.09f);
            s.Tube(MarsMat.Rubber, 0.022f, 5, D(0.3f, crown + 1.05f, 0f), D(0.1f, 5.6f, 0f));
            s.Tube(MarsMat.Rubber, 0.022f, 5, D(-0.3f, crown + 1.05f, 0f), D(-2.6f, 1.2f, 0f));
            s.Bevel(MarsMat.SafetyYellow, D(0f, 5.3f, 0f), new Vector3(0.7f, 0.9f, 0.6f), Quaternion.identity, 0.15f);
            s.Tube(MarsMat.Rubber, 0.09f, 8, D(0f, 5.7f, 0.2f), D(0.9f, 5.2f, 0.8f), D(1.8f, 2.9f, 1.1f), D(2.4f, 2.3f, 0.8f));

            var headGo = new GameObject("DrillHead");
            headGo.transform.SetParent(rig, false);
            headGo.transform.position = D(0f, 0f, 0f);
            var ds = new MarsShape();
            ds.Cylinder(MarsMat.DarkSteel, new Vector3(0f, -4.6f, 0f), new Vector3(0f, 5f, 0f), 0.24f, 0.24f, 14, true);
            for (int f = 0; f < 90; f++)
            {
                // the auger flight
                float a = f * 24f * Mathf.Deg2Rad, b = (f + 1) * 24f * Mathf.Deg2Rad, y = -4.4f + f * 0.045f;
                Vector3 i0 = new Vector3(Mathf.Cos(a) * 0.22f, y, Mathf.Sin(a) * 0.22f), o0 = new Vector3(Mathf.Cos(a) * 0.7f, y - 0.08f, Mathf.Sin(a) * 0.7f);
                Vector3 i1 = new Vector3(Mathf.Cos(b) * 0.22f, y + 0.045f, Mathf.Sin(b) * 0.22f), o1 = new Vector3(Mathf.Cos(b) * 0.7f, y - 0.035f, Mathf.Sin(b) * 0.7f);
                ds.Face(MarsMat.DarkSteel, i0, o0, o1, i1, Vector3.up);
                ds.Face(MarsMat.DarkSteel, i0, o0, o1, i1, Vector3.down);
            }
            var dm = ds.ToMesh(MarsMat.DarkSteel, "DrillBitMesh");
            c.MergedMeshes.Add(dm);
            headGo.AddComponent<MeshFilter>().sharedMesh = dm;
            headGo.AddComponent<MeshRenderer>().sharedMaterial = c.Mat(MarsMat.DarkSteel);
            DrillHead = headGo.transform;

            // rotary table housing round the shaft
            c.Solid(rig, "Drill_Table", D(0f, 0.75f, 0f), new Vector3(1.7f, 1.5f, 1.7f), SurfaceType.Metal, null);
            s.Lathe(MarsMat.DarkSteel, D(0f, 0f, 0f), Quaternion.identity, 20, new(0.98f, 0f), new(0.98f, 0.3f), new(0.82f, 0.36f), new(0.82f, 1.2f), new(0.95f, 1.26f), new(0.95f, 1.45f), new(0.34f, 1.5f), new(0.3f, 1.7f));
            for (int i = 0; i < 10; i++)
            {
                var q = Quaternion.Euler(0f, i * 36f, 0f);
                s.Bevel(MarsMat.SafetyYellow, D(0f, 0.78f, 0f) + q * new Vector3(0f, 0f, 0.84f), new Vector3(0.14f, 0.82f, 0.1f), q, 0.03f);
            }

            // winch drum and motors on the west half
            c.Solid(rig, "Drill_Winch", D(-2.65f, 0.8f, 0f), new Vector3(2.3f, 1.6f, 2f), SurfaceType.Metal, null);
            s.Bevel(MarsMat.PaintRust, D(-2.65f, 0.22f, 0f), new Vector3(2.3f, 0.44f, 2f), Quaternion.identity, 0.07f);
            var lay = Quaternion.Euler(90f, 0f, 0f);
            s.Lathe(MarsMat.DarkSteel, D(-2.65f, 0.98f, 0f), lay, 24, new(0.1f, -0.98f), new(0.66f, -0.96f), new(0.66f, -0.84f), new(0.4f, -0.82f), new(0.4f, 0.82f), new(0.66f, 0.84f), new(0.66f, 0.96f), new(0.1f, 0.98f));
            for (float z = -0.75f; z <= 0.76f; z += 0.09f)
                s.Lathe(MarsMat.RustMetal, D(-2.65f, 0.98f, z), lay, 24, new(0.4f, -0.042f), new(0.47f, 0f), new(0.4f, 0.042f));
            for (int k = -1; k <= 1; k += 2)
            {
                s.Bevel(MarsMat.SafetyYellow, D(-2.65f, 0.9f, k * 0.93f), new Vector3(2.2f, 1.2f, 0.12f), Quaternion.identity, 0.05f);
                s.Lathe(MarsMat.DarkSteel, D(-3.4f, 0.72f, k * 0.62f), Quaternion.Euler(0f, 0f, 90f), 14, new(0f, -0.35f), new(0.26f, -0.35f), new(0.26f, 0.3f), new(0.14f, 0.36f), new(0f, 0.36f));
            }

            // the driller's cabin on the east half
            c.Solid(rig, "Drill_Cabin", D(2.55f, 1.15f, 0f), new Vector3(2.7f, 2.3f, 2f), SurfaceType.Metal, null);
            s.Bevel(MarsMat.PaintWhite, D(2.55f, 0.55f, 0f), new Vector3(2.66f, 1.1f, 1.96f), Quaternion.identity, 0.1f);
            s.Bevel(MarsMat.PaintWhite, D(2.55f, 2.15f, 0f), new Vector3(2.76f, 0.3f, 2.06f), Quaternion.identity, 0.1f);
            for (int x = -1; x <= 1; x++)
                for (int k = -1; k <= 1; k += 2)
                    s.Bevel(MarsMat.DarkSteel, D(2.55f + x * 1.28f, 1.55f, k * 0.92f), new Vector3(0.12f, 0.96f, 0.12f), Quaternion.identity, 0.03f);
            for (int k = -1; k <= 1; k += 2)
            {
                s.Bevel(MarsMat.GlassDirty, D(2.55f, 1.55f, k * 0.93f), new Vector3(2.5f, 0.9f, 0.02f), Quaternion.identity, 0.005f);
                s.Bevel(MarsMat.GlassDirty, D(2.55f + k * 1.29f, 1.55f, 0f), new Vector3(0.02f, 0.9f, 1.75f), Quaternion.identity, 0.005f);
                s.Bevel(MarsMat.SafetyYellow, D(2.55f, 0.98f, k * 0.99f), new Vector3(2.66f, 0.12f, 0.04f), Quaternion.identity, 0.01f);
            }
            s.Bevel(MarsMat.DarkSteel, D(2.55f, 1.2f, 0f), new Vector3(1.6f, 0.5f, 0.6f), Quaternion.identity, 0.08f);
            s.Bevel(MarsMat.Screen, D(2.1f, 1.52f, 0.2f), new Vector3(0.4f, 0.26f, 0.03f), Quaternion.Euler(-20f, 0f, 0f), 0.008f);
            s.Bevel(MarsMat.Screen, D(2.9f, 1.52f, 0.2f), new Vector3(0.4f, 0.26f, 0.03f), Quaternion.Euler(-20f, 0f, 0f), 0.008f);
            s.Lathe(MarsMat.DarkSteel, D(3.3f, 2.3f, 0.5f), Quaternion.identity, 12, new(0.22f, 0f), new(0.22f, 0.3f), new(0.3f, 0.34f), new(0f, 0.42f));

            // drill pipe laid on a rack along the north edge
            for (int i = 0; i < 11; i++)
            {
                float z = 2.6f + (i % 4) * 0.2f, y = 0.16f + (i / 4) * 0.18f;
                s.Cylinder(MarsMat.RustMetal, D(-4.6f, y, z + (i / 4) * 0.1f), D(-1.5f, y, z + (i / 4) * 0.1f), 0.085f, 0.085f, 10, true);
                s.Cylinder(MarsMat.DarkSteel, D(-1.7f, y, z + (i / 4) * 0.1f), D(-1.5f, y, z + (i / 4) * 0.1f), 0.11f, 0.11f, 10, true);
            }
            c.Solid(rig, "Drill_Rack", D(-3.05f, 0.35f, 2.9f), new Vector3(3.2f, 0.7f, 0.9f), SurfaceType.Metal, null);

            BuildStair(c, rig, s, new Vector3(ctr.x - 1.2f, MarsPlan.GroundY(ctr.x - 1.2f, ctr.z - 10.6f), ctr.z - 10.6f), D(-1.2f, 0f, -4.7f), 1.9f);
            BuildStair(c, rig, s, new Vector3(ctr.x + 1.2f, MarsPlan.GroundY(ctr.x + 1.2f, ctr.z + 10.6f), ctr.z + 10.6f), D(1.2f, 0f, 4.7f), 1.9f);
        }

        /// <summary>The benches the pit was dug in: broken ledges of bedrock round it, with gaps for the ways down.</summary>
        private static void BuildPit(MarsContext c, Transform home, MarsShape s)
        {
            var pit = MarsContext.Child(home, "PitBenches");
            var rng = c.Rng("pit_benches");
            float R() => (float)rng.NextDouble();
            Vector3 ctr = MarsPlan.DrillCenter;
            foreach (var arc in new[] { new Vector2(12f, 48f), new Vector2(132f, 172f), new Vector2(196f, 232f), new Vector2(304f, 338f) })
                for (float a = arc.x; a < arc.y; a += 9f)
                {
                    float t = a * Mathf.Deg2Rad, r = 11.4f + MarsRocks.Noise3(new Vector3(a * 0.05f, 0f, 1f)) * 1.2f;
                    float x = ctr.x + Mathf.Cos(t) * r, z = ctr.z + Mathf.Sin(t) * r;
                    if (!MarsScatter.Free(x, z, 0.8f) || Mathf.Abs(z + 15f) < 1.8f) continue;
                    var q = Quaternion.Euler(0f, -a + 90f, 0f);
                    float tall = 0.75f + R() * 0.45f, gy = MarsPlan.GroundY(x, z);
                    c.Solid(pit, "Bench", new Vector3(x, gy + tall * 0.5f - 0.15f, z), new Vector3(1.9f, tall + 0.1f, 0.9f), q, SurfaceType.Concrete, null);
                    float y = gy - 0.2f;
                    for (int bed = 0; y < gy + tall - 0.05f; bed++)
                    {
                        float h = Mathf.Min(0.2f + R() * 0.3f, gy + tall - y);
                        float x0 = -0.98f;
                        while (x0 < 0.95f)
                        {
                            float w = Mathf.Min(0.5f + R() * 0.9f, 0.98f - x0);
                            s.Bevel(bed % 3 == 1 ? MarsMat.RockRust : bed % 3 == 2 ? MarsMat.RockPale : MarsMat.RockTan,
                                new Vector3(x, y + h * 0.5f, z) + q * new Vector3(x0 + w * 0.5f, 0f, R() * 0.16f - 0.08f),
                                new Vector3(w - 0.015f, h - 0.012f, 0.86f + R() * 0.18f), q * Quaternion.Euler(R() * 4f - 2f, R() * 8f - 4f, R() * 4f - 2f), 0.05f);
                            x0 += w;
                        }
                        y += h;
                    }
                    for (int i = 0; i < 6; i++)
                    {
                        float sr = 0.07f + R() * 0.18f;
                        MarsRocks.Add(s, 1, i, new Vector3(x, gy + sr * 0.3f, z) + q * new Vector3(R() * 2f - 1f, 0f, (R() < 0.5f ? -1f : 1f) * (0.55f + R() * 0.5f)),
                            new Vector3(sr, sr * 0.7f, sr), Quaternion.Euler(R() * 30f, R() * 360f, 0f), MarsMat.RockTan);
                    }
                    MarsScatter.Drift(s, new Vector3(x, gy, z), 1.3f, 1f, 0.2f, q.eulerAngles.y);
                }
            // the cables and hoses from the rig to the camps
            var runs = new[]
            {
                new[] { new Vector2(-4f, -2f), new Vector2(-9f, -1f), new Vector2(-14f, -3f), new Vector2(-18.6f, -9f) },
                new[] { new Vector2(4f, -3f), new Vector2(9f, -5f), new Vector2(14f, -3f), new Vector2(19f, -4f) },
                new[] { new Vector2(2f, 0f), new Vector2(5f, 9f), new Vector2(4f, 18f), new Vector2(8f, 23f) },
            };
            foreach (var run in runs)
                for (int lane = 0; lane < 3; lane++)
                {
                    var pts = new Vector3[(run.Length - 1) * 8 + 1];
                    for (int i = 0; i < pts.Length; i++)
                    {
                        int k = Mathf.Min(i / 8, run.Length - 2);
                        Vector2 p = Vector2.Lerp(run[k], run[k + 1], (i - k * 8) / 8f);
                        p.x += Mathf.Sin(i * 0.9f + lane) * 0.12f + lane * 0.11f;
                        p.y += Mathf.Cos(i * 0.7f + lane * 2f) * 0.12f + lane * 0.09f;
                        pts[i] = new Vector3(p.x, MarsPlan.GroundY(p.x, p.y) + 0.035f + lane * 0.004f, p.y);
                    }
                    s.Tube(lane == 1 ? MarsMat.PipeOrange : MarsMat.Rubber, lane == 1 ? 0.05f : 0.032f, 6, pts);
                }
        }
    }
}
