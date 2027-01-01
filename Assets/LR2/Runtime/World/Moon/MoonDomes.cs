using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>
    /// The pressure domes as buildings: foundation and plate floor, a bolted knee wall with regolith bags against it,
    /// door portals with their leaves drawn back, a lattice of tubes with two-skinned panes in rubber seals, a crown
    /// hatch. One pane of the atrium is shot out.
    /// </summary>
    public static class MoonDomes
    {
        private const int Bays = 20;
        private const float Knee = 1.25f, DoorHalf = 1.55f;
        private static readonly float[] Levels = { 0f, 17f, 33f, 48f, 62f, 74f };

        private struct Dome
        {
            public Vector3 c;
            public float r, apex;
            public float[] doors;       // degrees from +x towards +z
            public bool atrium;

            public Vector3 P(float a, float e, float inset = 0f)
            {
                float ra = a * Mathf.Deg2Rad, re = e * Mathf.Deg2Rad, rr = (r - inset) * Mathf.Cos(re);
                return c + new Vector3(Mathf.Cos(ra) * rr, Knee + Mathf.Sin(re) * (apex - Knee - inset), Mathf.Sin(ra) * rr);
            }

            /// <summary>No lattice and no glass where a door or the walkway to the hangar goes through.</summary>
            public bool Open(float a, float y)
            {
                if (atrium && y < 5.9f && Mathf.DeltaAngle(a, 14f) > -15f && Mathf.DeltaAngle(a, 14f) < 15f) return true;
                if (y > 3.0f) return false;
                float half = Mathf.Asin((DoorHalf + 0.1f) / r) * Mathf.Rad2Deg;
                foreach (float d in doors) if (Mathf.Abs(Mathf.DeltaAngle(a, d)) < half) return true;
                return false;
            }
        }

        public static void Build(MoonContext c, Transform home, MoonShape s, string name, Vector3 ctr, float radius, float apex,
            bool atrium, float[] doors, LR2AirVolume air)
        {
            var dHome = MoonContext.Child(home, name);
            dHome.position = ctr;
            var d = new Dome { c = ctr, r = radius, apex = apex, doors = doors, atrium = atrium };

            Base(c, dHome, s, d, name);
            foreach (float a in doors) Portal(c, dHome, s, d, a, name);
            Lattice(s, d);

            var breach = dHome.gameObject.AddComponent<MoonDomeBreach>();
            breach.domeName = name;
            breach.airVolume = air;
            breach.center = ctr;
            breach.radius = radius;
            breach.isAtrium = atrium;
            Glass(c, dHome, s, d, breach, name);
            Crown(s, d);
            KeepOff(c, d);
            MoonStructures.Domes.Add(breach);
        }

        // no way up onto the glass: a wall that is not seen, from the top of the knee wall into the sky (bullets and grenades pass)
        private static void KeepOff(MoonContext c, Dome d)
        {
            const int n = 60;
            float ring = d.r + 0.3f, wide = 2f * ring * Mathf.Tan(Mathf.PI / n) + 0.05f;
            for (int i = 0; i < n; i++)
            {
                float a = (i + 0.5f) * 360f / n, low = Knee;
                // above the doors, and above the walkway to the hangar, the way stays free
                if (d.Open(a - 3f, 1f) || d.Open(a + 3f, 1f)) low = 3.0f;
                if (d.Open(a - 3f, 5f) || d.Open(a + 3f, 5f)) low = 5.9f;
                float ra = a * Mathf.Deg2Rad;
                Vector3 at = d.c + new Vector3(Mathf.Cos(ra), 0f, Mathf.Sin(ra)) * ring;
                MoonStructures.RoofClip(c, at + Vector3.up * low, new Vector3(0.3f, MoonPlan.ClipHigh - low, wide), Quaternion.Euler(0f, -a, 0f));
            }
        }

        private static void Base(MoonContext c, Transform home, MoonShape s, Dome d, string name)
        {
            float r = d.r;
            s.Lathe(MoonMat.Pad, d.c, Quaternion.identity, new[] {
                new Vector2(r + 1.15f, -0.9f), new Vector2(r + 0.85f, -0.05f), new Vector2(r + 0.6f, 0.04f), new Vector2(r + 0.15f, 0.04f) }, 40);
            s.Lathe(MoonMat.Floor, d.c, Quaternion.identity, new[] { new Vector2(r + 0.15f, 0.045f), new Vector2(0.05f, 0.045f) }, 40);
            // floor markings: a ring walkway
            s.Lathe(MoonMat.SafetyAmber, d.c, Quaternion.identity, new[] { new Vector2(r - 1.5f, 0.052f), new Vector2(r - 1.62f, 0.052f) }, 40);
            c.Solid(home, name + "_Floor", d.c + Vector3.down * 0.25f, new Vector3(r * 1.95f, 0.5f, r * 1.95f), Quaternion.identity, SurfaceType.Metal, null, false);

            var bags = new MoonBags();
            float half = Mathf.Asin(DoorHalf / r) * Mathf.Rad2Deg;
            var doors = (float[])d.doors.Clone();
            System.Array.Sort(doors);
            for (int i = 0; i < doors.Length; i++)
            {
                float from = doors[i] + half, to = (i + 1 < doors.Length ? doors[i + 1] : doors[0] + 360f) - half;
                int n = Mathf.Max(1, Mathf.CeilToInt((to - from) * Mathf.Deg2Rad * r / 1.5f));
                for (int k = 0; k < n; k++)
                {
                    float a0 = Mathf.Lerp(from, to, k / (float)n) * Mathf.Deg2Rad, a1 = Mathf.Lerp(from, to, (k + 1f) / n) * Mathf.Deg2Rad;
                    Vector3 p0 = d.c + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * r, p1 = d.c + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * r;
                    Vector3 mid = (p0 + p1) * 0.5f, along = p1 - p0, outw = (mid - d.c).normalized;
                    var q = Quaternion.LookRotation(along.normalized);
                    float len = along.magnitude;
                    c.Solid(home, $"{name}_Knee_{i}_{k}", mid + Vector3.up * (Knee * 0.5f), new Vector3(0.42f, Knee, len + 0.06f), q, SurfaceType.Metal, null, false);
                    // no standing on the edge of the knee wall: the glass rises from it
                    MoonStructures.RoofClip(c, mid + Vector3.up * Knee, new Vector3(0.5f, 1.1f, len), q);
                    s.Bevel(MoonMat.HullWhite, mid + Vector3.up * 0.68f, new Vector3(0.36f, 1.06f, len - 0.05f), q, 0.07f);
                    s.Bevel(MoonMat.HullDark, mid + Vector3.up * 0.09f, new Vector3(0.52f, 0.18f, len + 0.02f), q, 0.04f);
                    s.Tube(MoonMat.HullGrey, p0 + Vector3.up * Knee, p1 + Vector3.up * Knee, 0.11f);
                    // a post between the plates and a bolt plate
                    s.Bevel(MoonMat.HullDark, p0 + Vector3.up * 0.66f, new Vector3(0.48f, 1.2f, 0.16f), q, 0.03f);
                    if (k % 3 == 1) s.Bevel(MoonMat.HullGrey, mid - outw * 0.2f + Vector3.up * 0.72f, new Vector3(0.06f, 0.42f, 0.55f), q, 0.02f);
                    // regolith bags against the outside
                    var rng = c.Rng(name + i + "_" + k);
                    for (int row = 0; row < 2; row++)
                        for (int b = 0; b < 2; b++)
                        {
                            Vector3 at = Vector3.Lerp(p0, p1, (b + 0.5f + row * 0.25f) / 2.3f) + outw * (0.52f - row * 0.1f) + Vector3.up * (0.17f + row * 0.3f);
                            bags.Add(at, new Vector3(len * 0.5f, 0.38f, 0.52f),
                                q * Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler((float)rng.NextDouble() * 8f - 4f, (float)rng.NextDouble() * 12f - 6f, (float)rng.NextDouble() * 6f - 3f));
                        }
                }
            }
            bags.Build(c, home, name);
        }

        private static void Portal(MoonContext c, Transform home, MoonShape s, Dome d, float a, string name)
        {
            float ra = a * Mathf.Deg2Rad;
            Vector3 outw = new Vector3(Mathf.Cos(ra), 0f, Mathf.Sin(ra)), side = Vector3.Cross(Vector3.up, outw);
            var q = Quaternion.LookRotation(outw);
            Vector3 foot = d.c + outw * (d.r * Mathf.Cos(Mathf.Asin(DoorHalf / d.r)));
            for (int sg = -1; sg <= 1; sg += 2)
            {
                Vector3 j = foot + side * (sg * (DoorHalf + 0.02f));
                c.Solid(home, name + "_Jamb", j + Vector3.up * 1.5f, new Vector3(0.36f, 3.0f, 0.8f), q, SurfaceType.Metal, null, false);
                s.Bevel(MoonMat.HullGrey, j + Vector3.up * 1.5f, new Vector3(0.36f, 3.0f, 0.8f), q, 0.07f);
                s.Bevel(MoonMat.HullDark, j + Vector3.up * 0.14f, new Vector3(0.48f, 0.28f, 0.94f), q, 0.05f);
                for (int k = 0; k < 3; k++) s.Bevel(MoonMat.HullDark, j + Vector3.up * (0.6f + k * 0.9f), new Vector3(0.42f, 0.12f, 0.86f), q, 0.02f);
                // the leaf, drawn back into the jamb
                Vector3 leaf = foot + side * (sg * (DoorHalf - 0.27f)) + Vector3.up * 1.42f;
                c.Solid(home, name + "_Leaf", leaf, new Vector3(0.24f, 2.8f, 0.14f), q, SurfaceType.Metal, null, false);
                s.Bevel(MoonMat.HullWhite, leaf, new Vector3(0.24f, 2.8f, 0.12f), q, 0.03f);
                s.Bevel(MoonMat.Rubber, leaf - side * (sg * 0.14f), new Vector3(0.05f, 2.8f, 0.14f), q, 0.02f);
                s.Bevel(MoonMat.HullDark, leaf + outw * 0.09f, new Vector3(0.06f, 0.5f, 0.05f), q, 0.02f);
            }
            s.Bevel(MoonMat.HullGrey, foot + Vector3.up * 3.14f, new Vector3(DoorHalf * 2f + 0.6f, 0.34f, 0.84f), q, 0.08f);
            s.Bevel(MoonMat.Rubber, foot + Vector3.up * 2.93f, new Vector3(DoorHalf * 2f - 0.1f, 0.1f, 0.3f), q, 0.03f);
            s.Bevel(MoonMat.Floor, foot + Vector3.up * 0.03f, new Vector3(DoorHalf * 2f, 0.06f, 0.9f), q, 0.02f);
            for (int face = -1; face <= 1; face += 2)
            {
                Vector3 at = foot + outw * (face * 0.43f) + Vector3.up * 3.14f, rt = side * (-face * (DoorHalf + 0.2f)), up = Vector3.up * 0.09f;
                s.Picture(MoonMat.Hazard, at - rt - up, at + rt - up, at + rt + up, at - rt + up, new Rect(0f, 0f, 12f, 0.6f));
                s.Bevel(MoonMat.LampCyan, foot + outw * (face * 0.44f) + Vector3.up * 2.9f, new Vector3(0.7f, 0.06f, 0.04f), q, 0.01f);
            }
            int sign = d.atrium ? (a < 90f || a > 270f ? 0 : 3) : name == "Dome_A_Hab" ? 4 : 5;
            MoonProps.Sign(s, foot + outw * 0.45f + Vector3.up * 3.5f, outw, 1.9f, sign);
        }

        private static void Lattice(MoonShape s, Dome d)
        {
            var pts = new List<Vector3>();
            for (int i = 0; i < Bays; i++)
            {
                float a = i * 360f / Bays;
                bool heavy = i % 2 == 0;
                for (int j = 0; j + 1 < Levels.Length; j++)
                {
                    float e0 = Levels[j], e1 = Levels[j + 1];
                    if (!d.Open(a, d.P(a, e0).y + 0.3f - d.c.y))
                    {
                        s.Tube(heavy ? MoonMat.HullWhite : MoonMat.HullGrey, d.P(a, e0), d.P(a, e1), heavy ? 0.12f : 0.065f, heavy ? 8 : 6);
                        s.Bevel(MoonMat.HullDark, d.P(a, e1), Vector3.one * (heavy ? 0.26f : 0.18f), Quaternion.Euler(0f, -a, e1), 0.05f);
                    }
                }
                for (int j = 0; j < Levels.Length; j++)
                {
                    float y = d.P(a, Levels[j]).y - d.c.y;
                    float next = a + 360f / Bays;
                    if (!d.Open(a, y) && !d.Open(next, y) && !d.Open(a + 180f / Bays, y))
                        s.Tube(MoonMat.HullGrey, d.P(a, Levels[j]), d.P(next, Levels[j]), j == 0 ? 0.11f : 0.06f, 6);
                }
            }
        }

        private static void Glass(MoonContext c, Transform home, MoonShape s, Dome d, MoonDomeBreach breach, string name)
        {
            var panels = new List<MoonDomePanel>(4);
                for (int quad = 0; quad < 4; quad++)
            {
                var panes = new List<MoonDomePanel.Pane>();
                for (int i = quad * Bays / 4; i < (quad + 1) * Bays / 4; i++)
                {
                    float a0 = i * 360f / Bays, a1 = a0 + 360f / Bays;
                    for (int j = 0; j + 1 < Levels.Length; j++)
                    {
                        float e0 = Levels[j], e1 = Levels[j + 1], low = d.P(a0, e0).y + 0.3f - d.c.y;
                        if (d.Open(a0 + 2f, low) || d.Open(a1 - 2f, low) || d.Open((a0 + a1) * 0.5f, low)) continue;
                        if (d.atrium && i == 15 && j == 1) { Patched(c, home, s, d, a0, a1, e0, e1); continue; }
                        float pa = 0.9f, pe = 0.9f;
                        var g = new MoonShape();
                        for (int skin = 0; skin < 2; skin++)
                        {
                            float inset = skin == 0 ? 0.02f : 0.09f;
                            Vector3 p0 = d.P(a0 + pa, e0 + pe, inset), p1 = d.P(a1 - pa, e0 + pe, inset);
                            Vector3 p2 = d.P(a1 - pa, e1 - pe, inset), p3 = d.P(a0 + pa, e1 - pe, inset);
                            if (skin == 0) g.Picture(MoonMat.GlassClean, p1, p0, p3, p2, new Rect(i * 0.37f, j * 0.53f, 1f, 1f));
                            else g.Picture(MoonMat.GlassClean, p0, p1, p2, p3, new Rect(i * 0.37f, j * 0.53f, 1f, 1f));
                        }
                        panes.Add(new MoonDomePanel.Pane { mid = d.P((a0 + a1) * 0.5f, (e0 + e1) * 0.5f, 0.05f), mesh = g.ToMesh(MoonMat.GlassClean, name + "_Pane") });
                        // the seal round the pane
                        s.Tube(MoonMat.Rubber, new[] { d.P(a0 + pa, e0 + pe, 0.05f), d.P(a1 - pa, e0 + pe, 0.05f), d.P(a1 - pa, e1 - pe, 0.05f),
                            d.P(a0 + pa, e1 - pe, 0.05f), d.P(a0 + pa, e0 + pe, 0.05f) }, 0.028f, 4, false);
                    }
                }
                var mesh = new Mesh { name = name + "_Glass" + quad };
                c.MergedMeshes.Add(mesh);
                var go = new GameObject(name + "_GlassPanel_" + quad);
                go.transform.SetParent(home, false);
                go.transform.position = Vector3.zero;       // the mesh is in map space
                go.layer = LR2Layers.Default;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = c.Mat(MoonMat.GlassClean);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                go.AddComponent<MeshCollider>();
                go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Glass;
                var panel = go.AddComponent<MoonDomePanel>();
                panel.breach = breach;
                panel.quad = quad;
                panel.panelRenderer = r;
                panel.at = d.P(quad * 90f + 45f, 30f);
                panel.panes = panes;
                panel.Join();
                panels.Add(panel);
            }
            breach.panels = panels.ToArray();
        }

        // a pane that was shot out earlier and closed with a bolted plate: the room still holds its air
        private static void Patched(MoonContext c, Transform home, MoonShape s, Dome d, float a0, float a1, float e0, float e1)
        {
            float am = (a0 + a1) * 0.5f, em = (e0 + e1) * 0.5f;
            Vector3 mid = d.P(am, em, 0.06f), along = d.P(a1, em) - d.P(a0, em), up = d.P(am, e1) - d.P(am, e0);
            var q = Quaternion.LookRotation(Vector3.Cross(along, up).normalized, up.normalized);
            var size = new Vector3(along.magnitude * 0.97f, up.magnitude * 0.97f, 0.05f);
            c.Solid(home, "Dome_Patch", mid, size, q, SurfaceType.Metal, null, false);
            s.Bevel(MoonMat.HullGrey, mid, size, q, 0.015f);
            foreach (float y in new[] { -0.28f, 0.22f }) s.Bevel(MoonMat.HullDark, mid + q * new Vector3(0f, size.y * y, 0f), new Vector3(size.x * 1.01f, 0.1f, 0.1f), q, 0.02f);
            for (int ix = -3; ix <= 3; ix++)
                for (int iy = -1; iy <= 1; iy += 2)
                    s.Bevel(MoonMat.HullDark, mid + q * new Vector3(size.x * ix * 0.15f, size.y * iy * 0.44f, 0f), new Vector3(0.05f, 0.05f, 0.09f), q, 0.012f);
        }

        private static void Crown(MoonShape s, Dome d)
        {
            float top = Levels[Levels.Length - 1];
            float r = d.r * Mathf.Cos(top * Mathf.Deg2Rad), y = Knee + Mathf.Sin(top * Mathf.Deg2Rad) * (d.apex - Knee);
            Vector3 c = d.c + Vector3.up * y;
            s.Lathe(MoonMat.HullWhite, c, Quaternion.identity, new[] {
                new Vector2(r - 0.15f, -0.18f), new Vector2(r + 0.16f, -0.05f), new Vector2(r + 0.1f, 0.14f), new Vector2(r * 0.7f, 0.3f),
                new Vector2(r * 0.35f, 0.4f), new Vector2(0.05f, 0.44f) }, 32);
            s.Lathe(MoonMat.HullDark, c, Quaternion.identity, new[] { new Vector2(0.05f, -0.2f), new Vector2(r - 0.15f, -0.18f) }, 32);
            s.Lathe(MoonMat.LampCool, c, Quaternion.identity, new[] { new Vector2(r * 0.45f, -0.215f), new Vector2(r * 0.62f, -0.205f) }, 24);
            s.Lathe(MoonMat.LampRed, c, Quaternion.identity, new[] { new Vector2(0.05f, -0.26f), new Vector2(0.22f, -0.21f) }, 10);
            s.Lathe(MoonMat.SafetyAmber, c + Vector3.up * 0.42f, Quaternion.identity, new[] { new Vector2(0.55f, 0f), new Vector2(0.55f, 0.12f), new Vector2(0.05f, 0.18f) }, 14);
            s.Tube(MoonMat.HullGrey, c + Vector3.up * 0.5f, c + Vector3.up * 2.1f, 0.04f, 5);
            s.Bevel(MoonMat.LampRed, c + Vector3.up * 2.15f, Vector3.one * 0.14f, Quaternion.identity, 0.05f);
        }
    }
}
