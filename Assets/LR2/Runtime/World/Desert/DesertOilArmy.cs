using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>The soldiers' works: a checkpoint across the road, earth-filled walls, sandbag nests, a camp under a net, ammunition,
    /// wire, and the radio mast with its shack and the boom the storm brings down.</summary>
    internal static partial class OilArmy
    {
        public static void Build(OilSite s)
        {
            Wrecks(s);
            Helicopter(s);
            Carrier(s);
            Checkpoint(s);
            // nests: the arc's open side is behind; degrees run from east towards north
            Nest(s, "nestA", OilSite.On(20.4f, -2.6f), 1.7f, 200f, 330f);
            Nest(s, "nestB", OilSite.On(31.9f, -9.6f), 1.8f, 100f, 250f);
            Nest(s, "nestC", OilSite.On(19.6f, 29.4f), 1.7f, -140f, -20f);
            Nest(s, "nestD", OilSite.On(31.0f, -17.5f), 1.6f, -60f, 80f);
            Camp(s, OilSite.On(13.6f, -27.6f));
            NetShade(s, OilSite.On(41.4f, 4.6f), 5.0f, 4.2f, 2);
            Ammo(s, OilSite.On(21.0f, -3.4f), 10f, 4);
            Ammo(s, OilSite.On(30.9f, -8.8f), -60f, 3);
            Ammo(s, OilSite.On(19.0f, 28.4f), 80f, 3);
            Ammo(s, OilSite.On(12.0f, -29.2f), 0f, 6);
            Ammo(s, OilSite.On(42.6f, 4.0f), 35f, 5);
            Wire(s, new Vector3(30.7f, 0f, -12.6f), new Vector3(30.7f, 0f, -6.4f), 1);
            Wire(s, new Vector3(30.6f, 0f, 1.2f), new Vector3(30.6f, 0f, 8.6f), 2);
            Wire(s, new Vector3(9.4f, 0f, -36f), new Vector3(9.4f, 0f, -30f), 3);
            Wire(s, new Vector3(35.8f, 0f, -15.4f), new Vector3(43.4f, 0f, -12.0f), 4);
            DesertOilField.MastBoom = Mast(s);
        }

        // ------------------------------------------------------------------------------------------------ walls and bags

        /// <summary>A wall of wire baskets filled with earth, one basket about 1.1 m.</summary>
        private static void Basket(OilSite s, Vector3 from, Vector3 to, float high, int seed)
        {
            Vector3 a = OilSite.On(from.x, from.z), b = OilSite.On(to.x, to.z);
            Vector3 d = (b - a).normalized;
            float len = (b - a).magnitude;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 1.1f));
            float each = len / n;
            var q = Quaternion.LookRotation(d);
            s.Block("Basket", (a + b) * 0.5f + Vector3.up * (high * 0.5f - 0.04f), V(1.0f, high + 0.08f, len), q, SurfaceType.Concrete);
            s.Draw("basket" + seed, (p, r) =>
            {
                for (int i = 0; i < n; i++)
                {
                    p.At(a + d * (each * (i + 0.5f)), q * Quaternion.Euler(0f, OilSite.R(r, -1.5f, 1.5f), 0f));
                    float h = high * OilSite.R(r, 0.95f, 1.03f), w = 0.5f, l = each * 0.5f - 0.012f;
                    // the cloth lining bulges between the wires
                    var rings = new List<Vector3[]>();
                    for (int k = 0; k <= 4; k++)
                    {
                        float y = -0.06f + (h + 0.06f) * k / 4f, bul = k == 0 || k == 4 ? 0f : OilSite.R(r, 0.015f, 0.055f);
                        rings.Add(new[]
                        {
                            V(-w, y, -l), V(-w - bul, y, 0f), V(-w, y, l), V(-w * 0.5f, y, l + bul * 0.3f), V(0f, y, l + bul * 0.5f), V(w * 0.5f, y, l + bul * 0.3f),
                            V(w, y, l), V(w + bul, y, 0f), V(w, y, -l), V(w * 0.5f, y, -l - bul * 0.3f), V(0f, y, -l - bul * 0.5f), V(-w * 0.5f, y, -l - bul * 0.3f)
                        });
                    }
                    p.Use(Oil.Sack);
                    p.Loft(rings, false, false);
                    p.Lathe(V(0f, h - 0.1f, 0f), Vector3.up, 12, new Vector2(0.47f, 0f), new Vector2(0.34f, 0.15f), new Vector2(0.14f, 0.2f), new Vector2(0f, 0.17f));
                    p.Use(Oil.Dark, true);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float x = side * (w + 0.045f);
                        for (int k = 0; k <= 4; k++) p.Rod(V(x, 0.02f, -l + k * l * 0.5f), V(x, h + 0.03f, -l + k * l * 0.5f), 0.007f, 4, false);
                        for (int k = 1; k <= 4; k++) p.Rod(V(x, h * k / 4f, -l), V(x, h * k / 4f, l), 0.007f, 4, false);
                        foreach (float z in new[] { -l, l })
                        {
                            var coil = new Vector3[25];
                            for (int k = 0; k <= 24; k++) coil[k] = V(x + Mathf.Cos(k * 1.571f) * 0.022f, h * k / 24f, z + Mathf.Sin(k * 1.571f) * 0.022f);
                            p.Tube(0.006f, 0f, 3, coil);
                        }
                        p.Rod(V(x, h + 0.02f, -l), V(x, h + 0.02f, l), 0.009f, 4, false);
                    }
                }
            });
            s.Drift(a - d * 0.1f + Vector3.Cross(Vector3.up, d) * 0.55f, b + d * 0.1f + Vector3.Cross(Vector3.up, d) * 0.55f, Vector3.Cross(Vector3.up, d), 0.55f, 0.15f, 300 + seed);
        }

        private static void Nest(OilSite s, string name, Vector3 c, float radius, float from, float to)
        {
            const int Courses = 6;
            const float Long = 0.52f, High = 0.19f;
            float arc = (to - from) * Mathf.Deg2Rad * radius;
            int n = Mathf.Max(3, Mathf.RoundToInt(arc / Long));
            int parts = Mathf.Max(2, Mathf.RoundToInt(arc / 1.0f));
            for (int i = 0; i < parts; i++)
            {
                float a = Mathf.Lerp(from, to, (i + 0.5f) / parts) * Mathf.Deg2Rad;
                var dir = V(Mathf.Cos(a), 0f, Mathf.Sin(a));
                s.Block(name, c + dir * radius + Vector3.up * (Courses * High * 0.5f - 0.04f), V(arc / parts + 0.05f, Courses * High, 0.42f),
                    Quaternion.LookRotation(dir), SurfaceType.Dirt);
            }
            s.Draw(name, (p, r) =>
            {
                p.At(c);
                p.Use(Oil.Sack);
                for (int row = 0; row < Courses; row++)
                {
                    int count = n - row % 2;
                    for (int i = 0; i < count; i++)
                    {
                        float f = (i + 0.5f + (row % 2) * 0.5f) / n;
                        float deg = Mathf.Lerp(from, to, f), a = deg * Mathf.Deg2Rad;
                        float rr = radius + OilSite.R(r, -0.025f, 0.025f) + (row == 0 ? 0.03f : 0f);
                        var at = V(Mathf.Cos(a) * rr, High * (row + 0.5f) - 0.04f, Mathf.Sin(a) * rr);
                        var q = Quaternion.Euler(OilSite.R(r, -3f, 3f), 90f - deg + OilSite.R(r, -5f, 5f), OilSite.R(r, -3f, 3f));
                        p.Bag(at, q, arc / n * 1.04f, High * 1.06f, row == 0 ? 0.46f : 0.38f, OilSite.R(r, 0f, 0.025f));
                    }
                }
                // a couple fallen
                for (int i = 0; i < 3; i++)
                {
                    float a = OilSite.R(r, from, to) * Mathf.Deg2Rad, rr = radius + OilSite.R(r, 0.4f, 0.75f);
                    p.Bag(V(Mathf.Cos(a) * rr, 0.06f, Mathf.Sin(a) * rr), Quaternion.Euler(0f, r.Next(360), 0f), 0.5f, 0.17f, 0.32f, 0.02f);
                }
            });
        }

        // ------------------------------------------------------------------------------------------------ the checkpoint

        // two basket walls in a chicane break the long road; the east shoulder stays a long, open and risky look
        private static void Checkpoint(OilSite s)
        {
            Basket(s, new Vector3(22.3f, 0f, -1.4f), new Vector3(25.7f, 0f, -1.4f), 1.75f, 1);
            Basket(s, new Vector3(24.8f, 0f, 2.3f), new Vector3(28.1f, 0f, 2.3f), 1.75f, 2);
            Basket(s, new Vector3(31.2f, 0f, -2.6f), new Vector3(31.2f, 0f, 0.7f), 1.35f, 3);
            Jersey(s, OilSite.On(22.9f, 4.6f), 72f, 1);
            Jersey(s, OilSite.On(28.6f, -5.2f), 104f, 2);
            Jersey(s, OilSite.On(27.9f, 13.6f), 8f, 3);
            Jersey(s, OilSite.On(23.4f, -16.6f), -6f, 4);
            Jersey(s, OilSite.On(27.6f, -37.4f), 3f, 5);
            // the boom: post, counterweight, a striped arm stuck half open
            Vector3 post = OilSite.On(21.95f, 0.45f);
            s.Block("BoomPost", post + Vector3.up * 0.6f, V(0.35f, 1.2f, 0.35f));
            s.Block("Booth", OilSite.On(19.7f, 3.5f, 0.5f), V(1.3f, 1.05f, 1.3f), SurfaceType.Wood);
            s.Draw("boom", (p, r) =>
            {
                p.At(post);
                p.Use(Oil.Olive);
                p.Box(0f, 0.55f, 0f, 0.3f, 1.2f, 0.3f, 0.05f);
                p.Use(Oil.Concrete);
                var up = Quaternion.Euler(0f, 0f, 31f);
                p.Box(up * V(-0.75f, 0f, 0f) + V(0f, 1.1f, 0f), V(0.5f, 0.42f, 0.3f), up, 0.05f);
                for (int i = 0; i < 9; i++)
                {
                    p.Use(i % 2 == 0 ? Oil.Red : Oil.Cream);
                    p.Box(up * V(-0.45f + i * 0.55f, 0f, 0f) + V(0f, 1.1f, 0f), V(0.552f, 0.11f - i * 0.004f, 0.09f - i * 0.003f), up, 0.008f);
                }
                p.At(OilSite.On(19.7f, 3.5f));
                p.Use(Oil.Wood);
                for (int i = 0; i < 5; i++)
                {
                    p.Box(0f, 0.11f + i * 0.2f, -0.62f, 1.3f, 0.19f, 0.05f, 0.006f);
                    p.Box(-0.62f, 0.11f + i * 0.2f, 0f, 0.05f, 0.19f, 1.2f, 0.006f);
                    p.Box(0.62f, 0.11f + i * 0.2f, 0f, 0.05f, 0.19f, 1.2f, 0.006f);
                }
                p.Box(0f, 1.03f, 0f, 1.42f, 0.06f, 1.42f, 0.008f);
                p.Use(Oil.Dark, true);
                p.Box(-0.2f, 1.17f, 0.1f, 0.34f, 0.22f, 0.2f, 0.03f);
                p.Rod(V(-0.1f, 1.28f, 0.1f), V(-0.05f, 2.0f, 0.12f), 0.006f, 4);
                // a sign with its post, unreadable now
                p.At(OilSite.On(21.6f, 4f));
                p.Use(Oil.Rust);
                p.Rod(V(0f, -0.1f, 1.4f), V(0.04f, 1.9f, 1.4f), 0.04f, 6);
                p.Use(Oil.Red);
                var hex = new Vector2[8];
                for (int i = 0; i < 8; i++) hex[i] = new Vector2(Mathf.Cos((i + 0.5f) * 0.785f) * 0.42f, Mathf.Sin((i + 0.5f) * 0.785f) * 0.42f);
                p.Slab(V(0.04f, 1.9f, 1.36f), Quaternion.Euler(0f, 6f, 5f), 0.025f, hex);
                p.Use(Oil.Cream, true);
                p.Box(V(0.04f, 1.9f, 1.343f), V(0.52f, 0.12f, 0.006f), Quaternion.Euler(0f, 6f, 5f), 0f);
            });
        }

        private static void Jersey(OilSite s, Vector3 at, float yaw, int seed)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);   // long along x
            s.Block("Jersey", at + q * V(0f, 0.4f, 0f), V(2.0f, 0.86f, 0.4f), q, SurfaceType.Concrete);
            s.Block("Jersey", at + q * V(0f, 0.13f, 0f), V(2.0f, 0.3f, 0.66f), q, SurfaceType.Concrete);
            s.Draw("jersey" + seed, (p, r) =>
            {
                p.At(at, q);
                p.Use(Oil.Concrete);
                // the cross section, pushed along the length, with one end knocked off
                float[] y = { -0.05f, 0.08f, 0.32f, 0.82f, 0.85f }, w = { 0.33f, 0.33f, 0.18f, 0.115f, 0.08f };
                float[] xs = { -1.0f, -0.97f, -0.4f, 0.35f, 0.7f, 0.97f, 1.0f };
                var rings = new List<Vector3[]>();
                for (int i = 0; i < xs.Length; i++)
                {
                    var ring = new Vector3[10];
                    float cut = i >= 4 ? OilSite.R(r, 0.05f, 0.24f) * (i - 3) / 2f : (i == 2 ? OilSite.R(r, 0f, 0.04f) : 0f);
                    float shrink = i == 0 || i == xs.Length - 1 ? 0.9f : 1f;
                    for (int k = 0; k < 5; k++)
                    {
                        ring[k] = V(xs[i], Mathf.Min(y[k] * shrink, 0.85f - cut), w[k] * shrink);
                        ring[9 - k] = V(xs[i], Mathf.Min(y[k] * shrink, 0.85f - cut * 0.7f), -w[k] * shrink);
                    }
                    rings.Add(ring);
                }
                p.Loft(rings);
                p.Use(Oil.Rust, true);
                foreach (float x in new[] { -0.6f, 0.2f }) p.Tube(0.014f, 0.04f, 5, V(x, 0.83f, 0f), V(x, 0.93f, 0f), V(x + 0.16f, 0.93f, 0f), V(x + 0.16f, 0.83f, 0f));
                p.Use(Oil.Concrete, true);
                for (int k = 0; k < 8; k++)
                    p.Box(V(OilSite.R(r, 0.6f, 1.5f), 0.02f, OilSite.R(r, -0.6f, 0.6f)), V(OilSite.R(r, 0.05f, 0.18f), 0.08f, OilSite.R(r, 0.05f, 0.16f)), Quaternion.Euler(r.Next(40) - 20, r.Next(360), r.Next(40) - 20), 0.015f);
            });
        }

        private static void Wire(OilSite s, Vector3 from, Vector3 to, int seed)
        {
            Vector3 a = OilSite.On(from.x, from.z), b = OilSite.On(to.x, to.z);
            Vector3 d = (b - a).normalized;
            float len = (b - a).magnitude;
            var q = Quaternion.LookRotation(d);
            s.Block("Wire", (a + b) * 0.5f + Vector3.up * 0.34f, V(0.5f, 0.6f, len), q);
            s.Draw("wire" + seed, (p, r) =>
            {
                p.At(a, q);
                p.Use(Oil.Steel, true);
                int turns = Mathf.RoundToInt(len * 2.6f), per = 10;
                var path = new Vector3[turns * per + 1];
                float rad = 0.4f;
                for (int i = 0; i < path.Length; i++)
                {
                    if (i % per == 0) rad = OilSite.R(r, 0.33f, 0.46f);
                    float ang = i * Mathf.PI * 2f / per, z = len * i / (path.Length - 1) + Mathf.Sin(ang) * 0.08f;
                    path[i] = V(Mathf.Cos(ang) * rad, 0.36f + Mathf.Sin(ang) * rad, z);
                }
                p.Tube(0.008f, 0f, 3, path);
                for (int i = 2; i < path.Length - 1; i += 4)
                {
                    var at = path[i];
                    p.Rod(at - V(0.03f, 0.03f, 0f), at + V(0.03f, 0.03f, 0f), 0.004f, 3, false);
                    p.Rod(at - V(-0.03f, 0.03f, 0f), at + V(-0.03f, 0.03f, 0f), 0.004f, 3, false);
                }
                p.Use(Oil.Rust);
                for (float z = 0.1f; z < len; z += 2.4f) p.Rod(V(0f, -0.1f, z), V(0.03f, 0.85f, z), 0.022f, 5);
            });
        }

        // ------------------------------------------------------------------------------------------------ camp

        private static void Ammo(OilSite s, Vector3 at, float yaw, int count)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            int low = Mathf.Min(count, 3);
            s.Block("Ammo", at + q * V(0f, 0.2f, (low - 1) * 0.19f), V(0.9f, 0.42f, low * 0.38f), q, SurfaceType.Wood);
            if (count > 3) s.Block("Ammo", at + q * V(0f, 0.59f, (count - 4) * 0.19f + 0.1f), V(0.9f, 0.36f, (count - 3) * 0.38f), q, SurfaceType.Wood);
            s.Draw("ammo" + (int)(at.x * 7f) + "_" + (int)(at.z * 7f), (p, r) =>
            {
                p.At(at, q);
                for (int i = 0; i < count; i++)
                {
                    bool top = i >= 3;
                    var c = V(OilSite.R(r, -0.04f, 0.04f), top ? 0.6f : 0.19f, top ? (i - 3) * 0.38f + 0.1f : i * 0.38f);
                    var turn = Quaternion.Euler(0f, OilSite.R(r, -7f, 7f), 0f);
                    p.Use(Oil.Olive);
                    p.Box(c, V(0.86f, 0.36f, 0.34f), turn, 0.02f);
                    p.Box(c + V(0f, 0.16f, 0f), V(0.89f, 0.06f, 0.37f), turn, 0.012f);
                    p.Use(Oil.Dark, true);
                    foreach (float x in new[] { -0.3f, 0.3f }) p.Box(c + turn * V(x, 0.09f, -0.19f), V(0.05f, 0.11f, 0.02f), turn, 0.004f);
                    foreach (float x in new[] { -0.445f, 0.445f }) p.Tube(0.012f, 0.03f, 5, c + turn * V(x, 0.05f, -0.08f), c + turn * V(x * 1.07f, -0.02f, 0f), c + turn * V(x, 0.05f, 0.08f));
                    p.Use(Oil.Cream, true);
                    p.Box(c + turn * V(0.05f, 0f, -0.172f), V(0.3f, 0.07f, 0.004f), turn, 0f);
                }
                // jerry cans and loose rounds beside
                for (int i = 0; i < 2; i++)
                {
                    var c = V(0.68f, 0.23f, i * 0.2f);
                    p.Use(i == 0 ? Oil.Olive : Oil.Rust);
                    p.Box(c, V(0.34f, 0.46f, 0.16f), Quaternion.Euler(0f, OilSite.R(r, -8f, 8f), 0f), 0.05f);
                    p.Use(Oil.Dark, true);
                    p.Tube(0.014f, 0.02f, 5, c + V(-0.1f, 0.23f, 0f), c + V(-0.08f, 0.28f, 0f), c + V(0.05f, 0.28f, 0f), c + V(0.07f, 0.23f, 0f));
                    p.Disc(c + V(0.12f, 0.22f, 0f), Vector3.up, 0.03f, 0.05f, 8);
                }
            });
        }

        private static void Camp(OilSite s, Vector3 at)
        {
            NetShade(s, at, 6.0f, 4.8f, 1);
            // a ridge tent at the back of it, open to the east
            Vector3 t = at + V(-1.6f, 0f, 0.2f);
            s.Block("TentBack", t + V(-1.2f, 0.7f, 0f), V(0.12f, 1.4f, 2.0f), SurfaceType.Wood);
            foreach (int side in new[] { -1, 1 })
                s.Block("TentSide", t + V(0f, 0.72f, side * 0.72f), V(2.5f, 0.08f, 1.55f), Quaternion.Euler(side * 66f, 0f, 0f), SurfaceType.Wood);
            s.Block("CampTable", at + V(1.3f, 0.42f, -1.1f), V(1.3f, 0.84f, 0.75f), SurfaceType.Wood);
            s.Block("Cot", at + V(1.0f, 0.25f, 1.55f), V(1.95f, 0.5f, 0.75f), SurfaceType.Wood);
            s.Draw("camp", (p, r) =>
            {
                p.At(t);
                p.Use(Oil.Canvas);
                foreach (int side in new[] { -1, 1 })
                    for (int i = 0; i < 5; i++)
                    {
                        float x0 = -1.25f + i * 0.5f, x1 = x0 + 0.5f;
                        float sag0 = i % 2 == 0 ? 0f : 0.05f, sag1 = i % 2 == 0 ? 0.05f : 0f;
                        var n = V(0f, 0.55f, side * 0.83f);
                        var top0 = V(x0, 1.55f - sag0, 0f); var top1 = V(x1, 1.55f - sag1, 0f);
                        var mid0 = V(x0, 0.82f - sag0 * 2f, side * 0.66f); var mid1 = V(x1, 0.82f - sag1 * 2f, side * 0.66f);
                        var low0 = V(x0, 0.03f, side * 1.38f); var low1 = V(x1, 0.03f, side * 1.38f);
                        p.Quad(top0, top1, mid1, mid0, n); p.Quad(top0, top1, mid1, mid0, -n);
                        p.Quad(mid0, mid1, low1, low0, n); p.Quad(mid0, mid1, low1, low0, -n);
                    }
                for (int l = 0; l < p.S.Levels; l++)
                    if (p.S.Level(l))
                    {
                        var a = V(-1.24f, 1.53f, 0f); var b = V(-1.24f, 0.02f, -1.36f); var c = V(-1.24f, 0.02f, 1.36f);
                        p.S.Tri(a, b, c, Vector3.left); p.S.Tri(a, b, c, Vector3.right);
                    }
                p.Use(Oil.Wood);
                p.Rod(V(-1.25f, -0.1f, 0f), V(-1.25f, 1.62f, 0f), 0.035f, 7);
                p.Rod(V(1.25f, -0.1f, 0f), V(1.25f, 1.62f, 0f), 0.035f, 7);
                p.Rod(V(-1.3f, 1.57f, 0f), V(1.3f, 1.57f, 0f), 0.03f, 7);
                p.Use(Oil.Dark, true);
                foreach (float x in new[] { -1.25f, 1.25f })
                    foreach (float z in new[] { -1.9f, 1.9f }) p.Rod(V(x, 1.55f, 0f), V(x * 1.15f, 0f, z), 0.006f, 3, false);

                p.At(at);
                // table with a radio, map and lantern; a cot with a rolled bag; a brew stove and crates to sit on
                p.Use(Oil.Wood);
                p.Box(1.3f, 0.8f, -1.1f, 1.3f, 0.055f, 0.75f, 0.008f);
                for (int i = 0; i < 4; i++) p.Box(1.3f + (i % 2 == 0 ? -0.58f : 0.58f), 0.39f, -1.1f + (i < 2 ? -0.3f : 0.3f), 0.055f, 0.78f, 0.055f);
                p.Use(Oil.Olive, true);
                p.Box(0.9f, 0.98f, -1.15f, 0.36f, 0.3f, 0.2f, 0.03f);
                p.Rod(V(1.02f, 1.12f, -1.15f), V(1.1f, 2.0f, -1.2f), 0.007f, 4);
                p.Use(Oil.Cream, true);
                p.Box(V(1.5f, 0.832f, -1.08f), V(0.6f, 0.006f, 0.42f), Quaternion.Euler(0f, 12f, 0f), 0f);
                p.Use(Oil.Dark, true);
                p.Lathe(V(1.82f, 0.83f, -0.92f), Vector3.up, 12, new Vector2(0.09f, 0f), new Vector2(0.09f, 0.04f), new Vector2(0.03f, 0.06f), new Vector2(0.03f, 0.2f), new Vector2(0.08f, 0.22f), new Vector2(0f, 0.27f));
                p.Use(Oil.Lamp, true);
                p.Disc(V(1.82f, 0.9f, -0.92f), Vector3.up, 0.045f, 0.1f, 10);
                p.Use(Oil.Steel);
                foreach (float z in new[] { 1.2f, 1.9f }) p.Rod(V(0.03f, 0.34f, z), V(1.97f, 0.34f, z), 0.022f, 6);
                for (int i = 0; i < 3; i++)
                {
                    float x = 0.15f + i * 0.85f;
                    p.Rod(V(x, 0.34f, 1.2f), V(x, 0f, 1.9f), 0.018f, 6);
                    p.Rod(V(x, 0.34f, 1.9f), V(x, 0f, 1.2f), 0.018f, 6);
                }
                p.Use(Oil.Canvas);
                p.Box(1.0f, 0.36f, 1.55f, 1.9f, 0.035f, 0.68f, 0.012f);
                p.Box(0.3f, 0.45f, 1.55f, 0.4f, 0.14f, 0.55f, 0.065f);
                p.Tube(0.14f, 0f, 10, V(1.7f, 0.52f, 1.3f), V(1.7f, 0.52f, 1.82f));
                p.Use(Oil.Olive);
                p.Box(V(2.4f, 0.2f, -0.2f), V(0.45f, 0.42f, 0.4f), Quaternion.Euler(0f, 24f, 0f), 0.03f);
                p.Box(V(0.3f, 0.2f, -0.5f), V(0.45f, 0.42f, 0.4f), Quaternion.Euler(0f, -12f, 0f), 0.03f);
                p.Use(Oil.Dark);
                p.Disc(V(2.3f, 0f, 0.5f), Vector3.up, 0.13f, 0.09f, 12);
                p.Lathe(V(2.3f, 0.09f, 0.5f), Vector3.up, 12, new Vector2(0.11f, 0f), new Vector2(0.12f, 0.16f), new Vector2(0.1f, 0.18f), new Vector2(0f, 0.2f));
            });
        }

        /// <summary>A camouflage net on poles, pegged down at its edges at the back.</summary>
        private static void NetShade(OilSite s, Vector3 at, float wide, float deep, int seed)
        {
            float hx = wide * 0.5f, hz = deep * 0.5f;
            foreach (int i in new[] { -1, 1 })
                foreach (int k in new[] { -1, 1 })
                    s.Block("NetPole", at + V(i * hx * 0.86f, 1.15f, k * hz * 0.86f), V(0.09f, 2.3f, 0.09f));
            s.Draw("net" + seed, (p, r) =>
            {
                p.At(at);
                p.Use(Oil.Wood);
                foreach (int i in new[] { -1, 1 })
                    foreach (int k in new[] { -1, 1 }) p.Rod(V(i * hx * 0.86f, -0.1f, k * hz * 0.86f), V(i * hx * 0.86f, 2.4f, k * hz * 0.86f), 0.042f, 7);
                const int NX = 12, NZ = 10;
                var g = new Vector3[NX + 1, NZ + 1];
                for (int i = 0; i <= NX; i++)
                    for (int k = 0; k <= NZ; k++)
                    {
                        float x = (i / (float)NX - 0.5f) * 2f * hx, z = (k / (float)NZ - 0.5f) * 2f * hz;
                        float ex = Mathf.Abs(x) / hx, ez = Mathf.Abs(z) / hz;
                        float y = 2.42f - 0.22f * Mathf.Sin(ex / 0.86f * Mathf.PI * 0.5f * 2f) * 0.4f - 0.18f * (1f - ex * ex) * (1f - ez * ez);
                        if (ex > 0.86f) y -= (ex - 0.86f) * 3.2f;
                        if (ez > 0.86f) y -= (ez - 0.86f) * 3.2f;
                        g[i, k] = V(x * 1.06f, y + OilSite.R(r, -0.05f, 0.05f), z * 1.06f);
                    }
                p.Use(Oil.Dark, true);
                for (int i = 0; i <= NX; i++) for (int k = 0; k < NZ; k++) p.Rod(g[i, k], g[i, k + 1], 0.006f, 3, false);
                for (int k = 0; k <= NZ; k++) for (int i = 0; i < NX; i++) p.Rod(g[i, k], g[i + 1, k], 0.006f, 3, false);
                // scraps of cloth knotted into it
                for (int i = 0; i < NX; i++)
                    for (int k = 0; k < NZ; k++)
                        for (int n = 0; n < 14; n++)
                        {
                            if (r.Next(9) == 0) continue;
                            var c = Vector3.Lerp(Vector3.Lerp(g[i, k], g[i + 1, k], OilSite.R(r, 0f, 1f)), Vector3.Lerp(g[i, k + 1], g[i + 1, k + 1], OilSite.R(r, 0f, 1f)), OilSite.R(r, 0f, 1f));
                            float ang = OilSite.R(r, 0f, 6.28f), size = OilSite.R(r, 0.05f, 0.12f);
                            var u = V(Mathf.Cos(ang), OilSite.R(r, -0.3f, 0.3f), Mathf.Sin(ang)) * size;
                            var v = V(-Mathf.Sin(ang), OilSite.R(r, -0.5f, 0.2f), Mathf.Cos(ang)) * size * 0.7f;
                            int hue = r.Next(8);
                            p.Use(hue < 5 ? Oil.Sack : hue < 7 ? Oil.Olive : Oil.Canvas, true);
                            var nn = Vector3.Cross(v, u).normalized;
                            for (int l = 0; l < p.S.Levels; l++)
                                if (p.S.Level(l))
                                {
                                    p.S.Tri(c - u, c + v, c + u, nn); p.S.Tri(c - u, c + v, c + u, -nn);
                                    p.S.Tri(c - u, c - v * 0.6f, c + u * 0.7f, nn); p.S.Tri(c - u, c - v * 0.6f, c + u * 0.7f, -nn);
                                }
                        }
            });
        }

        // ------------------------------------------------------------------------------------------------ the mast

        private static Transform Mast(OilSite s)
        {
            const float X = 18f, Z = -18f, H = 28f, W = 0.72f;
            float gy = OilSite.G(X, Z);
            s.Block("MastPad", V(X, gy - 0.1f, Z), V(3.2f, 0.8f, 3.2f), SurfaceType.Concrete);
            for (int i = 0; i < 4; i++)
                s.Block("MastLeg", V(X + ((i & 1) == 0 ? -W : W), gy + 3.5f, Z + ((i & 2) == 0 ? -W : W)), V(0.17f, 7f, 0.17f));
            var anchors = new Vector3[3];
            for (int i = 0; i < 3; i++)
            {
                float a = i * 120f * Mathf.Deg2Rad;
                float d = i == 0 ? 4f : 9.5f;   // the east guy stops short of the road: its anchor stood in the middle of it
                anchors[i] = OilSite.On(X + Mathf.Cos(a) * d, Z + Mathf.Sin(a) * d);
                s.Block("GuyAnchor", anchors[i] + Vector3.up * 0.2f, V(1.0f, 0.7f, 1.0f), SurfaceType.Concrete);
            }
            // the shack beside it
            Vector3 hut = OilSite.On(X - 3.6f, Z - 2.6f);
            s.Block("Shack", hut + Vector3.up * 1.4f, V(3.4f, 2.8f, 4.2f));
            s.Draw("mast", (p, r) =>
            {
                p.At(V(X, gy, Z));
                p.Use(Oil.Concrete);
                p.Box(0f, -0.1f, 0f, 3.2f, 0.8f, 3.2f, 0.08f);
                for (int i = 0; i < 4; i++)
                {
                    float x = (i & 1) == 0 ? -W : W, z = (i & 2) == 0 ? -W : W;
                    p.Use(Oil.Rust);
                    p.Rod(V(x, 0.2f, z), V(x, H, z), 0.075f, 6);
                }
                var c = new[] { V(-W, 0f, -W), V(W, 0f, -W), V(W, 0f, W), V(-W, 0f, W) };
                int bay = 0;
                for (float y = 0.4f; y < H - 1f; y += 1.75f, bay++)
                {
                    p.Use(bay / 3 % 2 == 0 ? Oil.Red : Oil.Cream);
                    float top = Mathf.Min(H, y + 1.75f);
                    for (int k = 0; k < 4; k++)
                    {
                        p.Rod(c[k] + Vector3.up * top, c[(k + 1) % 4] + Vector3.up * top, 0.03f, 4, false);
                        p.Rod(c[k] + Vector3.up * (bay % 2 == 0 ? y : top), c[(k + 1) % 4] + Vector3.up * (bay % 2 == 0 ? top : y), 0.022f, 4, false);
                    }
                }
                // dishes and whips near the top
                p.Use(Oil.Steel);
                p.Lathe(V(0f, 24f, W + 0.25f), Vector3.forward, 20, new Vector2(0f, 0f), new Vector2(0.35f, 0.05f), new Vector2(0.62f, 0.2f), new Vector2(0.58f, 0.2f), new Vector2(0.3f, 0.09f), new Vector2(0f, 0.06f));
                p.Lathe(V(W + 0.25f, 21.5f, 0f), Vector3.right, 16, new Vector2(0f, 0f), new Vector2(0.28f, 0.04f), new Vector2(0.45f, 0.14f), new Vector2(0.42f, 0.15f), new Vector2(0f, 0.05f));
                foreach (float x in new[] { -W, W }) p.Rod(V(x, H, 0f), V(x * 1.3f, H + 2.2f, 0f), 0.02f, 4);
                p.Use(Oil.Dark);
                p.At(Vector3.zero);
                for (int i = 0; i < 3; i++)
                {
                    p.Rod(V(X, gy + 21f, Z), anchors[i] + V(0f, 0.55f, 0f), 0.018f, 4);
                    p.Rod(V(X, gy + 12f, Z), anchors[i] + V(0f, 0.55f, 0f), 0.014f, 4);
                }
                p.Use(Oil.Concrete);
                for (int i = 0; i < 3; i++)
                {
                    p.Box(anchors[i] + V(0f, 0.2f, 0f), V(1.0f, 0.7f, 1.0f), Quaternion.Euler(0f, i * 17f, 0f), 0.08f);
                    p.Use(Oil.Rust, true);
                    p.Tube(0.03f, 0.06f, 6, anchors[i] + V(-0.12f, 0.5f, 0f), anchors[i] + V(0f, 0.68f, 0f), anchors[i] + V(0.12f, 0.5f, 0f));
                    p.Use(Oil.Concrete);
                }
                // the shack: ribbed sheet on a frame, a door, a vent, a cable to the mast
                p.At(hut);
                p.Use(Oil.Tin);
                foreach (float side in new[] { -1f, 1f })
                {
                    p.Sheet(V(side * 1.67f, 1.36f, 0f), 4.2f, 2.8f, Quaternion.Euler(0f, side * 90f, 0f), 0.19f, 0.035f, null, false);
                    p.Sheet(V(0f, 1.36f, side * 2.07f), 3.4f, 2.8f, Quaternion.Euler(0f, side < 0 ? 180f : 0f, 0f), 0.19f, 0.035f, null, false);
                }
                p.Use(Oil.Rust);
                p.Box(V(0f, 2.82f, 0f), V(3.7f, 0.08f, 4.5f), Quaternion.Euler(0f, 0f, 3f), 0.015f);
                foreach (float x in new[] { -1.68f, 1.68f })
                    foreach (float z in new[] { -2.08f, 2.08f }) p.Box(x, 1.36f, z, 0.12f, 2.82f, 0.12f);
                p.Use(Oil.Olive);
                p.Box(1.73f, 1.05f, 0.7f, 0.05f, 2.1f, 1.0f, 0.01f);
                p.Use(Oil.Dark, true);
                p.Box(1.78f, 1.05f, 0.35f, 0.06f, 0.04f, 0.14f, 0.008f);
                for (int i = 0; i < 6; i++) p.Box(V(1.74f, 1.9f + i * 0.09f, -1.1f), V(0.04f, 0.035f, 0.8f), Quaternion.Euler(0f, 0f, 25f), 0.004f);
                p.Use(Oil.Rubber, true);
                p.Tube(0.03f, 0.3f, 6, V(1.7f, 2.6f, 1.6f), V(2.4f, 2.0f, 2.0f), V(3.3f, 1.6f, 2.5f), V(3.55f, 6f, 2.6f));
            });
            s.Drift(hut + V(-1.76f, 0f, -2.1f), hut + V(-1.76f, 0f, 2.1f), Vector3.left, 0.9f, 0.25f, 631);

            // the upper boom the sandstorm drops: the game moves this box; its look is a lattice
            var boom = s.C.Solid(s.Home, "Event_MastBoom", DesertPlan.MastBoomStart, V(0.85f, 0.85f, 6.2f), Quaternion.Euler(14f, -35f, 0f), SurfaceType.Metal, null);
            var pen = new OilPen();
            pen.Use(Oil.Rust);
            var corner = new[] { V(-0.36f, -0.36f, 0f), V(0.36f, -0.36f, 0f), V(0.36f, 0.36f, 0f), V(-0.36f, 0.36f, 0f) };
            for (int k = 0; k < 4; k++)
            {
                pen.Rod(corner[k] + V(0f, 0f, -3.1f), corner[k] + V(0f, 0f, 3.1f), 0.05f, 6);
                for (int i = 0; i < 7; i++)
                {
                    float z = -3.05f + i * 1.0f;
                    pen.Rod(corner[k] + V(0f, 0f, z), corner[(k + 1) % 4] + V(0f, 0f, z), 0.025f, 4, false);
                    if (i < 6) pen.Rod(corner[k] + V(0f, 0f, z), corner[(k + 1) % 4] + V(0f, 0f, z + 1f), 0.018f, 4, false);
                }
            }
            // the box is scaled: the look hangs on a child that undoes it
            var look = DesertContext.Child(boom.transform, "Look");
            look.localScale = new Vector3(1f / 0.85f, 1f / 0.85f, 1f / 6.2f);
            OilEmit.Thing(look, "BoomLattice", pen, OilMats.Moving(s.C, Oil.Rust));
            return boom.transform;
        }
    }

    /// <summary>Red fuel drums that go off like on the other maps.</summary>
    internal static class OilDrums
    {
        private static readonly Vector2[] Spots =
        {
            new Vector2(18.9f, -5.9f), new Vector2(31.4f, -13.4f), new Vector2(32.1f, -12.9f),             new Vector2(40.6f, -33.6f), new Vector2(41.4f, -34.0f), new Vector2(12.6f, 23.6f), new Vector2(42.2f, 13.6f), new Vector2(27.4f, 3.4f)
        };

        public static void Build(OilSite s)
        {
            var pen = new OilPen();
            pen.Use(Oil.Red);
            pen.Lathe(Vector3.zero, Vector3.up, 24, new Vector2(0f, 0.02f), new Vector2(0.27f, 0.02f), new Vector2(0.295f, 0f), new Vector2(0.305f, 0.03f), new Vector2(0.29f, 0.05f),
                new Vector2(0.29f, 0.29f), new Vector2(0.305f, 0.31f), new Vector2(0.29f, 0.33f), new Vector2(0.29f, 0.57f), new Vector2(0.305f, 0.59f), new Vector2(0.29f, 0.61f),
                new Vector2(0.29f, 0.85f), new Vector2(0.305f, 0.87f), new Vector2(0.295f, 0.9f), new Vector2(0.27f, 0.88f), new Vector2(0f, 0.87f));
            pen.Disc(new Vector3(0.15f, 0.87f, 0f), Vector3.up, 0.045f, 0.03f, 10);
            pen.Disc(new Vector3(-0.17f, 0.87f, 0.05f), Vector3.up, 0.025f, 0.025f, 8);
            var mesh = OilEmit.One(pen, "desert drum");
            var mat = OilMats.Get(s.C, Oil.Red);
            var home = DesertContext.Child(s.C.Props, "OilDrums");
            Physics.SyncTransforms();
            int n = 0;
            for (int i = 0; i < Spots.Length; i++)
            {
                Vector3 at = OilSite.On(Spots[i].x, Spots[i].y);
                if (Physics.CheckCapsule(at + Vector3.up * 0.55f, at + Vector3.up * 0.75f, 0.28f, Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                {
                    Debug.Log($"[LR2] DESERT drum {i} left out, something stands at {Spots[i]}");
                    continue;
                }
                var go = new GameObject("FuelDrum_oil_" + i);
                go.SetActive(false);
                go.transform.SetParent(home, false);
                go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, i * 67f, 0f));
                go.layer = Core.LR2Layers.Default;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                var col = go.AddComponent<CapsuleCollider>();
                col.center = new Vector3(0f, 0.45f, 0f);
                col.radius = 0.3f;
                col.height = 0.9f;
                go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Metal;
                var prop = go.AddComponent<DestructibleProp>();
                prop.explosive = true;
                prop.surface = SurfaceType.Metal;
                prop.maxHealth = 65f;
                prop.blastRadius = 5.5f;
                prop.blastDamage = 85f;
                go.SetActive(true);
                n++;
            }
            OilEmit.Renderers += n;
            OilEmit.Triangles += n * (int)mesh.GetIndexCount(0) / 3;
        }
    }
}
