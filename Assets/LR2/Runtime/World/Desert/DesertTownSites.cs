using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>Workshop, ruins and rubble, courts and gates, market, water tower, cables.</summary>
    public static partial class TownBuild
    {
        public static void Workshop(TownKit k, System.Random rng)
        {
            var h = new House { x0 = -46.4f, x1 = -37.8f, z0 = -26.6f, z1 = -18.2f, skin = TM.PlasterPale, wear = 0.66f, top = 3.55f };
            h.open[Side.E].Add(Opening.Breach(3.9f, 4.6f, 0f, 2.75f));
            h.open[Side.W].AddRange(new[] { Opening.Door(2f, false), Opening.Win(5.4f) });
            h.open[Side.N].AddRange(new[] { Opening.Win(2.2f), Opening.Door(6.4f) });
            h.open[Side.S].AddRange(new[] { Opening.Win(2.6f, true), Opening.Win(6f) });
            Walls(k, rng, h);
            // a steel beam over the gate and a tin roof on timbers, one sheet fallen in
            k.Box(TM.Rust, new Vector3(-37.9f, 3.0f, -22.3f), new Vector3(0.16f, 0.22f, 5.2f));
            for (float z = -26.2f; z < -18.4f; z += 1.5f) k.Box(TM.Wood, new Vector3(-42.1f, 3.34f, z), new Vector3(8.9f, 0.14f, 0.11f));
            int s = 0;
            for (float x = -46.6f; x < -37.7f; x += 1.1f, s++)
            {
                bool fallen = s == 5;
                var q = fallen ? Quaternion.Euler(27f, 0f, 3f) : Quaternion.Euler(R(rng, -0.6f, 0.6f), R(rng, -1f, 1f), R(rng, -0.8f, 0.8f));
                Vector3 c = new Vector3(x + 0.55f, fallen ? 2.15f : 3.45f + (s & 1) * 0.02f, fallen ? -24f : -22.4f);
                float len = fallen ? 4.6f : 8.9f;
                k.Box(TM.Tin, c, q, new Vector3(1.12f, 0.012f, len));
                for (float r = -0.5f; r <= 0.5f; r += 0.165f) k.Box(TM.Tin, c + q * new Vector3(r, 0.022f, 0f), q * Quaternion.Euler(0f, 0f, 45f), new Vector3(0.04f, 0.04f, len - 0.02f));
                k.Col("TownTinRoof", c, new Vector3(1.12f, 0.08f, len), SurfaceType.Metal, q);
            }
            BurntVan(k, new Vector3(-43.2f, 0.2f, -23.6f), 4f);
            // bench, tools, tyres, drums
            k.Box(TM.Wood, V(-41f, -18.9f, 0.9f), new Vector3(2.4f, 0.09f, 0.65f));
            foreach (float x in new[] { -42.1f, -39.9f }) k.Box(TM.Iron, V(x, -18.9f, 0.43f), new Vector3(0.07f, 0.86f, 0.55f));
            k.Box(TM.Rust, V(-41f, -18.9f, 0.3f), new Vector3(2.2f, 0.03f, 0.55f));
            k.Col("TownBench", V(-41f, -18.9f, 0.47f), new Vector3(2.4f, 0.95f, 0.65f), SurfaceType.Wood);
            bool was = k.Small; k.Small = true;
            for (int i = 0; i < 9; i++)
            {
                Vector3 p = V(-42.05f + i * 0.26f, -18.75f, 0.97f);
                if (i % 3 == 0) k.Lathe(TM.Rust, p, Quaternion.identity, 8, 0.07f, 0f, 0.07f, 0.16f, 0.02f, 0.18f);
                else k.Box(i % 2 == 0 ? TM.Iron : TM.Rust, p, new Vector3(0.05f, 0.04f, R(rng, 0.2f, 0.36f)), R(rng, -60f, 60f));
                k.Box(TM.Iron, new Vector3(-42f + i * 0.25f, 1.75f, -18.66f), new Vector3(0.05f, R(rng, 0.22f, 0.5f), 0.02f));
            }
            k.Small = was;
            Tyres(k, rng, V(-38.8f, -19.1f), 4);
            Tyres(k, rng, V(-45.4f, -25.6f), 3);
            Tyre(k, V(-37.25f, -25.3f, 0.36f), Quaternion.Euler(0f, 0f, 78f));
            Drum(k, V(-45.6f, -19f), TM.Rust); Drum(k, V(-44.9f, -19.2f), TM.WoodBlue);
        }

        private static void Tyre(TownKit k, Vector3 at, Quaternion q) =>
            k.Lathe(TM.Black, at, q, 14, 0.2f, -0.09f, 0.3f, -0.12f, 0.36f, -0.08f, 0.37f, 0.08f, 0.3f, 0.12f, 0.2f, 0.09f);

        private static void Tyres(TownKit k, System.Random rng, Vector3 at, int n)
        {
            for (int i = 0; i < n; i++) Tyre(k, at + new Vector3(R(rng, -0.05f, 0.05f), 0.11f + i * 0.23f, R(rng, -0.05f, 0.05f)), Quaternion.Euler(R(rng, -4f, 4f), 0f, R(rng, -4f, 4f)));
            k.Col("TownTyres", at + Vector3.up * (n * 0.115f), new Vector3(0.68f, n * 0.23f, 0.68f), SurfaceType.Default);
        }

        private static void Drum(TownKit k, Vector3 at, TM m)
        {
            k.Lathe(m, at, Quaternion.identity, 14, 0.29f, 0f, 0.31f, 0.04f, 0.29f, 0.08f, 0.29f, 0.29f, 0.31f, 0.32f, 0.29f, 0.35f, 0.29f, 0.56f, 0.31f, 0.59f, 0.29f, 0.62f, 0.29f, 0.84f, 0.31f, 0.88f, 0.27f, 0.88f, 0.001f, 0.86f);
            k.Col("TownDrum", at + Vector3.up * 0.44f, new Vector3(0.54f, 0.88f, 0.54f), SurfaceType.Metal);
        }

        private static void MakeMound(TownKit k, List<Vector3> v, List<int> t)
        {
            var mesh = new Mesh { name = "town mound" };
            mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
            var go = new GameObject("TownRubble");
            go.transform.SetParent(k.Home, false);
            go.layer = LR2Layers.Default;
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Dirt;
            k.C.Cook.Add(go.AddComponent<MeshCollider>(), mesh);
        }

        /// <summary>A heap of broken wall: a low walkable mound with bricks and lumps of plaster on it.</summary>
        public static void Mound(TownKit k, System.Random rng, Vector3 at, float rx, float rz, float high, int bricks)
        {
            const int Sides = 14, Rings = 4;
            var v = new List<Vector3>();
            var t = new List<int>();
            v.Add(at + Vector3.up * high);
            for (int r = 1; r <= Rings; r++)
            {
                float f = r / (float)Rings;
                for (int s = 0; s < Sides; s++)
                {
                    float a = s * Mathf.PI * 2f / Sides + r * 0.2f, j = r == Rings ? R(rng, 0.85f, 1.15f) : R(rng, 0.9f, 1.1f);
                    float y = r == Rings ? -0.06f : high * (1f - f * f) * R(rng, 0.7f, 1.15f);
                    v.Add(at + new Vector3(Mathf.Cos(a) * rx * f * j, y, Mathf.Sin(a) * rz * f * j));
                }
            }
            for (int s = 0; s < Sides; s++) { t.Add(0); t.Add(1 + (s + 1) % Sides); t.Add(1 + s); }
            for (int r = 0; r < Rings - 1; r++)
                for (int s = 0; s < Sides; s++)
                {
                    int a = 1 + r * Sides + s, b = 1 + r * Sides + (s + 1) % Sides, c = a + Sides, d = b + Sides;
                    t.Add(a); t.Add(b); t.Add(c); t.Add(b); t.Add(d); t.Add(c);
                }
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                if (n.y < 0f) n = -n;
                k.Tri(i % 9 == 0 ? TM.Mortar : TM.Earth, a, b, c, n);
            }
            LR2Later.Do(() => MakeMound(k, v, t));
            bool was = k.Small;
            for (int i = 0; i < bricks; i++)
            {
                float a = R(rng, 0f, 6.3f), d = Mathf.Sqrt(R(rng, 0f, 1.25f));
                Vector3 p = at + new Vector3(Mathf.Cos(a) * d * rx, Mathf.Max(0f, high * (1f - d * d)) * 0.9f + 0.03f, Mathf.Sin(a) * d * rz);
                var q = Quaternion.Euler(R(rng, -35f, 35f), R(rng, 0f, 360f), R(rng, -35f, 35f));
                k.Small = false;
                if (i % 7 == 0) k.Box(TM.Plaster, p, q, new Vector3(R(rng, 0.3f, 0.65f), 0.07f, R(rng, 0.25f, 0.5f)), 0, 0.07f, rng);
                else k.Box(rng.Next(3) == 0 ? TM.BrickDark : TM.Brick, p, q, new Vector3(0.29f, 0.095f, 0.15f) * R(rng, 0.6f, 1.05f), 0, 0.012f, rng);
            }
            k.Small = was;
        }

        public static void Ruin(TownKit k, System.Random rng, float x0, float x1, float z0, float z1)
        {
            var h = new House { x0 = x0, x1 = x1, z0 = z0, z1 = z1 };
            foreach (Side s in new[] { Side.S, Side.N, Side.W, Side.E })
            {
                var e = Edge(h, s, Floor, Thick);
                float len = (e.b - e.a).magnitude, o = R(rng, 0f, 60f), lowAt = R(rng, 0.25f, 0.75f) * len;
                bool east = s == Side.E;
                var w = new WallSpec
                {
                    a = e.a, b = e.b, outward = e.n, height = 3.4f, wear = 0.8f, marks = 25, outer = TM.Plaster, inner = TM.PlasterIn,
                    top = u =>
                    {
                        float y = 0.6f + Mathf.PerlinNoise(u * 0.55f + o, o) * 4.2f - 0.7f + Mathf.PerlinNoise(u * 2.3f, o) * 0.5f;
                        float gap = Mathf.Abs(u - lowAt);
                        // a way through in every side
                        if (gap < 0.95f) return -1f;
                        return Mathf.Clamp(Mathf.Min(y, 0.5f + (gap - 0.95f) * 2.4f), 0.2f, 3.4f);
                    }
                };
                if (!east && len > 6f) w.open.Add(Opening.Win(len * (lowAt > len * 0.5f ? 0.22f : 0.78f), true));
                Wall(k, rng, w);
            }
            float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
            k.Quad(TM.Earth, V(x0 + 0.2f, z0 + 0.2f, 0.02f), V(x1 - 0.2f, z0 + 0.2f, 0.02f), V(x1 - 0.2f, z1 - 0.2f, 0.02f), V(x0 + 0.2f, z1 - 0.2f, 0.02f), Vector3.up);
            Mound(k, rng, V(x0 + 1.6f, z0 + 1.7f), 1.9f, 1.9f, 0.85f, 90);
            Mound(k, rng, V(x1 - 1.4f, z1 - 1.3f), 1.6f, 1.4f, 0.6f, 60);
            Mound(k, rng, V(x1 + 0.35f, cz + 2.2f), 0.9f, 1.3f, 0.35f, 40);
            // the roof came down on one side
            var q = Quaternion.Euler(0f, 0f, 29f);
            Vector3 c = V(x0 + 2.1f, cz + 0.9f, 1.15f);
            k.Box(TM.Earth, c, q, new Vector3(3.6f, 0.2f, 2.5f), 0, 0.09f, rng);
            k.Box(TM.Wood, c + q * new Vector3(0f, -0.12f, 0f), q, new Vector3(3.5f, 0.04f, 2.4f));
            k.Col("TownFallenRoof", c, new Vector3(3.6f, 0.22f, 2.5f), SurfaceType.Wood, q);
            for (float z = -1.3f; z <= 1.4f; z += 0.65f)
                k.Rod(TM.Wood, c + q * new Vector3(-2.2f, -0.2f, z), c + q * new Vector3(1.9f + R(rng, -0.3f, 0.6f), -0.2f, z + R(rng, -0.15f, 0.15f)), 0.075f, 8);
            for (int i = 0; i < 4; i++)
                k.Rod(TM.Wood, V(R(rng, x0, x1), R(rng, z0, z1), 0.1f), V(R(rng, x0 + 1f, x1 - 1f), R(rng, z0 + 1f, z1 - 1f), R(rng, 0.2f, 1.1f)), 0.065f, 7);
            Table(k, rng, V(cx + 1.2f, z0 + 1.3f), 25f, 1.1f, 0.65f, true);
            Stool(k, V(cx + 0.4f, cz - 0.6f), 30f, true);
        }

        public static void Courts(TownKit k, System.Random rng)
        {
            // the court between the two west houses, gate towards the market
            Yard(k, rng, new Vector3(-31.2f, 0f, -6f), new Vector3(-31.2f, 0f, -1.8f), 2.45f);
            Yard(k, rng, new Vector3(-31.2f, 0f, 1.8f), new Vector3(-31.2f, 0f, 6f), 2.45f);
            Arch(k, rng, V(-31.2f, 0f), Vector3.forward, 2.8f, 2.0f, 3.9f, 0.42f);
            Yard(k, rng, new Vector3(-45.4f, 0f, -4.6f), new Vector3(-45.4f, 0f, -0.9f), 2.3f, TM.PlasterRose, true);
            Yard(k, rng, new Vector3(-45.4f, 0f, 1f), new Vector3(-45.4f, 0f, 5.4f), 2.3f, TM.PlasterRose, true);
            Mound(k, rng, V(-45.6f, 2f), 0.9f, 1.3f, 0.45f, 45);
            // a well
            Vector3 w = V(-40f, -1.2f);
            for (int c = 0; c < 6; c++)
                for (int i = 0; i < 14; i++)
                {
                    float a = (i + (c & 1) * 0.5f) * Mathf.PI * 2f / 14f;
                    k.Box(i % 4 == 0 ? TM.BrickDark : TM.Brick, w + new Vector3(Mathf.Cos(a) * 0.62f, 0.07f + c * 0.13f, Mathf.Sin(a) * 0.62f), Quaternion.Euler(0f, -a * Mathf.Rad2Deg + 90f, 0f), new Vector3(0.27f, 0.12f, 0.2f), 0, 0.01f, rng);
                }
            k.Lathe(TM.Black, w, Quaternion.identity, 14, 0.53f, 0.45f, 0.001f, 0.45f);
            foreach (float s in new[] { -0.66f, 0.66f }) k.Rod(TM.Wood, w + new Vector3(s, 0f, 0f), w + new Vector3(s, 2f, 0f), 0.06f, 8);
            k.Rod(TM.Wood, w + new Vector3(-0.8f, 1.85f, 0f), w + new Vector3(0.8f, 1.85f, 0f), 0.05f, 8);
            k.Wire(TM.Iron, w + new Vector3(0.1f, 1.85f, 0f), w + new Vector3(0.1f, 1.05f, 0f), 0f, 0.01f, 1);
            k.Lathe(TM.Rust, w + new Vector3(0.1f, 0.82f, 0f), Quaternion.identity, 10, 0.11f, 0f, 0.15f, 0.24f, 0.13f, 0.24f);
            k.Col("TownWell", w + Vector3.up * 0.4f, new Vector3(1.4f, 0.8f, 1.4f), SurfaceType.Concrete);
            Laundry(k, rng, new Vector3(-42f, 3.15f, -5.9f), new Vector3(-37.6f, 3.15f, 5.9f));
            Laundry(k, rng, new Vector3(-38f, 3.1f, -5.9f), new Vector3(-31.4f, 3.0f, -2.4f));
            Table(k, rng, V(-34f, -3.4f), 84f, 1.2f, 0.7f);
            Stool(k, V(-34.9f, -3.6f), 10f);
            Sacks(k, rng, V(-32.2f, 4.9f), 5);
            Breakable(k, "TownCrateStack", V(-33.4f, 5.1f), 8f, new Vector3(0.9f, 0.9f, 0.8f), SurfaceType.Wood, 90f, o => Crate(o, V(-33.4f, 5.1f), 8f, new Vector3(0.9f, 0.9f, 0.8f)));
            Breakable(k, "TownJarBig", V(-32f, -4.9f), 0f, new Vector3(0.6f, 0.85f, 0.6f), SurfaceType.Concrete, 30f, o => Jar(o, V(-32f, -4.9f), 0.85f, TM.Pottery));
            Breakable(k, "TownJarBig2", V(-32f, -4.1f), 0f, new Vector3(0.48f, 0.68f, 0.48f), SurfaceType.Concrete, 25f, o => Jar(o, V(-32f, -4.1f), 0.68f, TM.Pottery));

            // what a household leaves in its court, and what stands about under the tower
            Cart(k, rng, V(-43.6f, -2.8f), 70f);
            Sacks(k, rng, V(-36.8f, 4.8f), 6);
            Mound(k, rng, V(-42.6f, 4.6f), 1.3f, 1.0f, 0.4f, 40);
            Crate(k, V(-31.9f, 2.6f), 3f, new Vector3(0.7f, 0.55f, 0.6f));
            k.Col("TownCrate", V(-31.9f, 2.6f, 0.28f), new Vector3(0.7f, 0.56f, 0.6f), SurfaceType.Wood);
            for (int i = 0; i < 5; i++) Jar(k, V(-37.4f + i * 0.42f + R(rng, -0.05f, 0.05f), -5.5f), R(rng, 0.35f, 0.6f), TM.Pottery);
            k.Box(TM.Wood, V(-43.4f, 5.3f, 0.22f), new Vector3(2.2f, 0.44f, 0.5f));
            k.Box(TM.Wet, V(-43.4f, 5.3f, 0.45f), new Vector3(2.05f, 0.012f, 0.36f));
            k.Col("TownTrough", V(-43.4f, 5.3f, 0.22f), new Vector3(2.2f, 0.45f, 0.5f), SurfaceType.Wood);
            Drum(k, V(-22.2f, 14.4f), TM.Rust); Drum(k, V(-21.5f, 14.1f), TM.WoodBlue); Drum(k, V(-21.9f, 20.6f), TM.Rust);
            Crate(k, V(-17.6f, 17.2f), 21f, new Vector3(1.1f, 1.0f, 0.9f));
            k.Col("TownCrate", V(-17.6f, 17.2f, 0.5f), new Vector3(1.1f, 1.0f, 0.9f), SurfaceType.Wood, Quaternion.Euler(0f, 21f, 0f));
            for (int i = 0; i < 4; i++) k.Rod(TM.Rust, V(-23.3f + i * 0.13f, 17.0f, 0.08f + (i % 2) * 0.1f), V(-23.1f + i * 0.11f, 20.6f, 0.08f + (i % 2) * 0.1f), 0.07f, 8);
            Mound(k, rng, V(-16.6f, 20.4f), 0.8f, 0.9f, 0.3f, 25);
            Tyres(k, rng, V(-22.9f, 21.4f), 2);

            // the open ground between the market and the tower: a water seller's place
            Cart(k, rng, V(-26.6f, 15.2f), 96f);
            Sandbags(k, rng, V(-24.3f, 17.4f), 84f, 1.7f);
            Drum(k, V(-27.9f, 13.6f), TM.WoodBlue); Drum(k, V(-27.3f, 13.3f), TM.Rust);
            Crate(k, V(-23.9f, 14.6f), -12f, new Vector3(1.0f, 0.95f, 0.9f));
            k.Col("TownCrate", V(-23.9f, 14.6f, 0.48f), new Vector3(1.0f, 0.96f, 0.9f), SurfaceType.Wood, Quaternion.Euler(0f, -12f, 0f));
            for (int i = 0; i < 6; i++) Jar(k, V(-27.9f + (i % 3) * 0.5f, 16.6f + (i / 3) * 0.55f), R(rng, 0.4f, 0.65f), TM.Pottery);
            k.Col("TownJars", V(-27.4f, 16.9f, 0.3f), new Vector3(1.5f, 0.6f, 1.0f), SurfaceType.Concrete);
            Sacks(k, rng, V(-23.6f, 19.4f), 6);
            Mound(k, rng, V(-25.4f, 22.6f), 1.0f, 1.3f, 0.45f, 35);

            // the south gate with its flag, and the walls that screen the starts
            Yard(k, rng, new Vector3(-33.6f, 0f, -27.7f), new Vector3(-27.9f, 0f, -27.7f), 2.6f);
            Arch(k, rng, V(-26f, -27.7f), Vector3.right, 3.0f, 2.1f, 4.15f, 0.45f);
            Yard(k, rng, new Vector3(-24.1f, 0f, -27.7f), new Vector3(-23.4f, 0f, -27.7f), 2.6f);
            Yard(k, rng, new Vector3(-19.6f, 0f, -26.6f), new Vector3(-12.4f, 0f, -26.6f), 2.2f, TM.PlasterRose, true);
            Yard(k, rng, new Vector3(-28f, 0f, 29f), new Vector3(-16f, 0f, 29f), 2.45f, TM.PlasterPale);
            Yard(k, rng, new Vector3(-37.6f, 0f, -16f), new Vector3(-37.6f, 0f, -18.2f), 1.4f, TM.Plaster, true);
            // archways over two alleys
            Arch(k, rng, V(-30.4f, 18f), Vector3.forward, 2.7f, 2.15f, 4.1f, 0.5f);
            Arch(k, rng, V(-18.2f, -18.5f), Vector3.forward, 1.5f, 2.1f, 3.3f, 0.42f);

            // fighting places
            Sandbags(k, rng, V(-29.3f, -19.4f), 8f);
            Sandbags(k, rng, V(-19.4f, -2.4f), 94f, 2.2f);
            Sandbags(k, rng, V(-14.2f, 0.6f), -4f, 2.2f);
            Sandbags(k, rng, V(-14.4f, 17.6f), 12f, 2.2f);
            Sandbags(k, rng, V(-44.4f, 11f), 4f, 2.2f);
            Sandbags(k, rng, V(-44.6f, -11.8f), -6f, 1.7f);
            Sandbags(k, rng, V(-33f, -22.4f), 80f, 2.2f);
            Sandbags(k, rng, V(-35.5f, 30.6f), 90f, 2.2f);
            Mound(k, rng, V(-28f, -15.6f), 1.2f, 1.6f, 0.5f, 55);
            Mound(k, rng, V(-13f, 19.8f), 0.9f, 1.3f, 0.4f, 35);
            Drum(k, V(-19.2f, -15.9f), TM.Rust);
            Drum(k, V(-30.2f, -17.4f), TM.Rust);
            Tyres(k, rng, V(-13.2f, -2.8f), 3);
        }

        public static void Crate(TownKit k, Vector3 at, float yaw, Vector3 size)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 c = at + Vector3.up * (size.y * 0.5f);
            k.Box(TM.Wood, c, q, size - Vector3.one * 0.05f);
            for (int a = 0; a < 3; a++)
                for (int i = 0; i < 4; i++)
                {
                    Vector3 off = Vector3.zero, len = Vector3.one * 0.07f;
                    int b = (a + 1) % 3, d = (a + 2) % 3;
                    off[b] = ((i & 1) == 0 ? -0.5f : 0.5f) * (size[b] - 0.06f);
                    off[d] = ((i & 2) == 0 ? -0.5f : 0.5f) * (size[d] - 0.06f);
                    len[a] = size[a];
                    k.Box(TM.Wood, c + q * off, q, len);
                }
            foreach (float s in new[] { -1f, 1f })
                k.Box(TM.Wood, c + q * new Vector3(0f, 0f, s * size.z * 0.49f), q * Quaternion.Euler(0f, 0f, 45f), new Vector3(size.x * 1.2f, 0.06f, 0.035f));
        }

        public static void Market(TownKit k, System.Random rng, List<Transform> cloths)
        {
            TM[] roof = { TM.ClothOchre, TM.ClothCream, TM.ClothIndigo, TM.ClothRed };
            // the torn roof over the street on rough poles and ropes
            for (int i = 0; i < 6; i++)
            {
                float z = -12.5f + i * 5f;
                foreach (float side in new[] { -4.1f, 4.1f })
                {
                    // (the last pole on the east stands further on: the drop from the water tower lands there)
                    Vector3 p = V(-24f + side, i == 5 && side > 0f ? z + 1.4f : z);
                    k.Rod(TM.Wood, p + Vector3.down * 0.45f, p + new Vector3(R(rng, -0.06f, 0.06f), 3.85f, R(rng, -0.06f, 0.06f)), 0.09f, 8, 0.065f);
                    k.Col("TownPole", p + Vector3.up * 1.6f, new Vector3(0.18f, 3.6f, 0.18f), SurfaceType.Wood);
                    if (i < 5) k.Wire(TM.Iron, p + Vector3.up * 3.75f, p + new Vector3(0f, 3.75f, 5f), 0.14f, 0.011f, 6);
                }
                k.Wire(TM.Iron, V(-28.1f, z, 3.78f), V(-19.9f, z, 3.78f), 0.12f, 0.011f);
                if (i == 3) continue;
                Cloth(k, rng, new Vector3(-24f + R(rng, -0.4f, 0.4f), Floor + 3.75f + (i % 2) * 0.12f, z + R(rng, -0.3f, 0.3f)), R(rng, -3f, 3f),
                    R(rng, 6.6f, 8f), R(rng, 3.1f, 4.1f), 0.42f, roof[(i + rng.Next(2)) % 4], 0.07f, 0f, cloths);
            }
            TM[] fruit = { TM.FruitOrange, TM.FruitRed, TM.FruitGreen };
            for (int i = 0; i < 5; i++)
            {
                float z = -11f + i * 5.5f, x = (i % 2 == 0) ? -27.2f : -20.8f, face = x < -24f ? 1f : -1f;
                Vector3 at = V(x, z);
                k.Col("TownStall", at + Vector3.up * 0.5f, new Vector3(1.4f, 1.0f, 2.8f), SurfaceType.Wood);
                for (float pz = -1.3f; pz <= 1.3f; pz += 0.335f) k.Box(TM.Wood, at + new Vector3(0f, 0.93f, pz), new Vector3(1.45f, 0.05f, 0.31f), R(rng, -1f, 1f));
                for (int p = 0; p < 4; p++)
                {
                    Vector3 c = at + new Vector3((p & 1) == 0 ? -0.64f : 0.64f, 0f, (p & 2) == 0 ? -1.32f : 1.32f);
                    float tall = (c.x - x) * face > 0f ? 2.2f : 2.55f;
                    k.Box(TM.Wood, c + Vector3.up * (tall * 0.5f - 0.05f), new Vector3(0.08f, tall, 0.08f));
                }
                foreach (float s in new[] { -1.32f, 1.32f }) k.Rod(TM.Wood, at + new Vector3(-face * 0.7f, 2.53f, s), at + new Vector3(face * 0.75f, 2.17f, s), 0.035f, 6);
                // skirt of planks and a hanging rug in front
                for (float pz = -1.3f; pz <= 1.3f; pz += 0.22f) k.Box(TM.Wood, at + new Vector3(face * 0.64f, 0.45f, pz), new Vector3(0.025f, 0.86f, 0.19f), R(rng, -2f, 2f));
                k.Box(roof[(i + 3) % 4], at + new Vector3(face * 0.67f, 0.62f, R(rng, -0.6f, 0.6f)), new Vector3(0.015f, 0.62f, 1.0f));
                k.Box(TM.Wood, at + new Vector3(-face * 0.64f, 0.3f, 0f), new Vector3(0.04f, 0.04f, 2.6f));
                Cloth(k, rng, at + new Vector3(0.02f, 2.4f, 0f), face > 0f ? 270f : 90f, 3.0f, 1.75f, 0.09f, roof[(i + 1) % 4], 0.04f, 13f);

                bool was = k.Small; k.Small = true;
                var tip = Quaternion.Euler(0f, 0f, -face * 14f) * Quaternion.Euler(0f, 90f, 0f);
                if (i == 0 || i == 1 || i == 3)
                {
                    for (int j = 0; j < 4; j++) FruitCrate(k, rng, at + new Vector3(face * 0.28f, 1.02f, -0.95f + j * 0.62f), tip, fruit[(i + j) % 3]);
                    for (int j = 0; j < 3; j++) Basket(k, rng, at + new Vector3(-face * 0.36f, 0.955f, -0.85f + j * 0.82f), R(rng, 0.2f, 0.27f), fruit[(i + j + 1) % 3]);
                }
                else if (i == 2)
                {
                    for (int j = 0; j < 14; j++) Jar(k, at + new Vector3(-0.45f + (j % 3) * 0.44f, 0.955f, -1.15f + (j / 3) * 0.53f + R(rng, -0.06f, 0.06f)), R(rng, 0.2f, 0.46f), TM.Pottery);
                    for (int j = 0; j < 4; j++) Jar(k, at + new Vector3(face * 1.02f, 0f, -0.9f + j * 0.5f), R(rng, 0.34f, 0.55f), TM.Pottery);
                }
                else
                {
                    // bales of cloth, rolled
                    k.Small = was;
                    TM[] bale = { TM.ClothRed, TM.ClothIndigo, TM.ClothOchre, TM.ClothCream };
                    for (int j = 0; j < 9; j++)
                    {
                        Vector3 p = at + new Vector3(0f, 1.04f + (j / 5) * 0.16f, -1.1f + (j % 5) * 0.52f + (j / 5) * 0.26f);
                        k.Rod(bale[rng.Next(4)], p + new Vector3(-0.55f, 0f, R(rng, -0.05f, 0.05f)), p + new Vector3(0.55f, 0f, R(rng, -0.05f, 0.05f)), 0.095f, 10);
                    }
                }
                // under the counter and beside the stall
                for (int j = 0; j < 3; j++) k.Blob(TM.Sack, at + new Vector3(-face * 0.2f, 0.25f, -0.8f + j * 0.75f), Quaternion.Euler(0f, R(rng, -30f, 30f), 0f), new Vector3(0.5f, 0.52f, 0.46f), rng, 9, 6, 0.08f, 0.7f);
                Basket(k, rng, at + new Vector3(face * 0.95f, 0f, 1.05f), 0.3f, fruit[i % 3]);
                Basket(k, rng, at + new Vector3(face * 0.9f, 0f, -1.2f), 0.24f, fruit[(i + 2) % 3]);
                k.Small = was;
            }
            Cart(k, rng, V(-29.5f, 3.4f), 12f);
            Cart(k, rng, V(-19.7f, -7f), 184f);
            Breakable(k, "TownCrate", V(-29.6f, -7.2f), 14f, new Vector3(0.95f, 0.85f, 0.85f), SurfaceType.Wood, 90f, o => Crate(o, V(-29.6f, -7.2f), 14f, new Vector3(0.95f, 0.85f, 0.85f)));
            Breakable(k, "TownCrate2", V(-29.7f, -8.2f), -6f, new Vector3(0.7f, 0.6f, 0.7f), SurfaceType.Wood, 60f, o => Crate(o, V(-29.7f, -8.2f), -6f, new Vector3(0.7f, 0.6f, 0.7f)));
            Breakable(k, "TownCrate3", V(-20.2f, 1.9f), 26f, new Vector3(0.9f, 0.9f, 0.9f), SurfaceType.Wood, 90f, o => Crate(o, V(-20.2f, 1.9f), 26f, new Vector3(0.9f, 0.9f, 0.9f)));
            Breakable(k, "TownJarDoor", V(-27f, 26.3f), 0f, new Vector3(0.55f, 0.8f, 0.55f), SurfaceType.Concrete, 30f, o => Jar(o, V(-27f, 26.3f), 0.8f, TM.Pottery));
            Sacks(k, rng, V(-29.9f, 11.6f), 6);
        }

        private static void Cart(TownKit k, System.Random rng, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float y, float z) => at + q * new Vector3(x, y, z);
            for (float x = -0.5f; x <= 0.5f; x += 0.2f) k.Box(TM.Wood, P(x, 0.74f, 0f), q, new Vector3(0.18f, 0.05f, 1.9f));
            foreach (float s in new[] { -0.57f, 0.57f })
            {
                k.Box(TM.WoodGreen, P(s, 0.92f, 0f), q, new Vector3(0.05f, 0.14f, 1.9f));
                k.Box(TM.Wood, P(s * 0.8f, 0.68f, 0.3f), q * Quaternion.Euler(9f, 0f, 0f), new Vector3(0.07f, 0.09f, 2.9f));
                Vector3 hub = P(s * 1.2f, 0.52f, -0.15f);
                Vector3 side = q * Vector3.right;
                for (int i = 0; i < 16; i++)
                {
                    float a0 = i * Mathf.PI / 8f, a1 = a0 + Mathf.PI / 8f;
                    Vector3 r0 = q * new Vector3(0f, Mathf.Sin(a0), Mathf.Cos(a0)), r1 = q * new Vector3(0f, Mathf.Sin(a1), Mathf.Cos(a1));
                    k.Rod(TM.Wood, hub + r0 * 0.49f, hub + r1 * 0.49f, 0.04f, 6);
                    if (i % 2 == 0) k.Rod(TM.Wood, hub, hub + r0 * 0.47f, 0.025f, 5);
                }
                k.Rod(TM.Iron, hub - side * 0.09f, hub + side * 0.09f, 0.075f, 8);
            }
            k.Rod(TM.Iron, P(-0.7f, 0.52f, -0.15f), P(0.7f, 0.52f, -0.15f), 0.03f, 6);
            bool was = k.Small; k.Small = true;
            Basket(k, rng, P(-0.2f, 0.77f, -0.5f), 0.27f, TM.FruitOrange);
            Basket(k, rng, P(0.25f, 0.77f, 0.05f), 0.24f, TM.FruitGreen);
            k.Blob(TM.Sack, P(0f, 0.99f, 0.6f), q, new Vector3(0.7f, 0.42f, 0.48f), rng, 10, 6, 0.08f, 0.7f);
            k.Small = was;
            k.Col("TownCart", P(0f, 0.55f, 0f), new Vector3(1.4f, 1.1f, 1.95f), SurfaceType.Wood, q);
        }

        public static void WaterTower(TownKit k, System.Random rng)
        {
            float x = -20f, z = 18f, deck = DesertPlan.WaterTowerDeckY, spread = 2.6f;
            float gy = DesertPlan.GroundY(x, z);
            Vector3 C(int i, float y) { float s = spread - 0.35f * Mathf.Clamp01((y - deck) / (11.4f - deck)); return new Vector3(x + ((i == 1 || i == 2) ? s : -s), y, z + (i >= 2 ? s : -s)); }
            for (int i = 0; i < 4; i++)
            {
                Vector3 foot = C(i, gy);
                k.Box(TM.Mortar, foot + Vector3.up * 0.18f, Quaternion.identity, new Vector3(0.9f, 0.75f, 0.9f), 1, 0.025f, rng);
                k.Col("TownTowerFoot", foot + Vector3.up * 0.18f, new Vector3(0.9f, 0.75f, 0.9f));
                // angle-iron legs with a base plate and bolts
                Vector3 a = C(i, gy + 0.55f), b = C(i, deck), c = C(i, 11.45f);
                k.Rod(TM.Rust, a, b, 0.14f, 8);
                k.Rod(TM.Rust, b, c, 0.13f, 8);
                k.Col("TownTowerLeg", new Vector3(a.x, (gy + 5f) * 0.5f, a.z), new Vector3(0.26f, 4.9f, 0.26f), SurfaceType.Metal);
                k.Box(TM.Iron, foot + Vector3.up * 0.58f, new Vector3(0.48f, 0.05f, 0.48f));
                for (int s = 0; s < 4; s++) k.Rod(TM.Iron, foot + new Vector3((s & 1) == 0 ? -0.17f : 0.17f, 0.6f, (s & 2) == 0 ? -0.17f : 0.17f), foot + new Vector3((s & 1) == 0 ? -0.17f : 0.17f, 0.68f, (s & 2) == 0 ? -0.17f : 0.17f), 0.03f, 6);
            }
            // cross bracing on all sides, open below the deck to the south where the drop is
            float[] levels = { 0.75f, 2.9f, 5.0f, 7.2f, 9.3f, 11.3f };
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                for (int l = 0; l + 1 < levels.Length; l++)
                {
                    bool low = levels[l] < 3f && (i == 0 || i == 2);
                    k.Rod(TM.Iron, C(i, levels[l + 1]), C(j, levels[l + 1]), 0.055f, 6);
                    if (low) continue;
                    k.Rod(TM.Rust, C(i, levels[l]), C(j, levels[l + 1]), 0.024f, 5);
                    k.Rod(TM.Rust, C(j, levels[l]), C(i, levels[l + 1]), 0.024f, 5);
                }
            }
            // the walkway: a steel frame with planks, a railing on two sides
            k.Col("TownTowerDeck", new Vector3(x, deck - 0.15f, z), new Vector3(6.4f, 0.3f, 6.4f), SurfaceType.Metal);
            for (float p = -3.08f; p <= 3.1f; p += 0.28f) k.Box(TM.Wood, new Vector3(x + p, deck - 0.035f, z), new Vector3(0.26f, 0.07f, 6.4f + R(rng, -0.08f, 0f)));
            foreach (float s in new[] { -3.1f, -1.5f, 0f, 1.5f, 3.1f }) k.Box(TM.Rust, new Vector3(x, deck - 0.2f, z + s), new Vector3(6.4f, 0.22f, 0.1f));
            foreach (float s in new[] { -3.15f, 3.15f }) k.Box(TM.Rust, new Vector3(x + s, deck - 0.18f, z), new Vector3(0.1f, 0.26f, 6.4f));
            foreach (float s in new[] { -3.05f, 3.05f })
            {
                for (float p = -2.95f; p <= 3f; p += 0.98f) k.Box(TM.Iron, new Vector3(x + s, deck + 0.55f, z + p), new Vector3(0.06f, 1.1f, 0.06f));
                k.Rod(TM.Rust, new Vector3(x + s, deck + 1.1f, z - 3f), new Vector3(x + s, deck + 1.1f, z + 3f), 0.035f, 6);
                k.Rod(TM.Rust, new Vector3(x + s, deck + 0.6f, z - 3f), new Vector3(x + s, deck + 0.6f, z + 3f), 0.025f, 6);
                k.Box(TM.Tin, new Vector3(x + s, deck + 0.34f, z + R(rng, -1.2f, 1.2f)), new Vector3(0.025f, 0.62f, 2.6f));
                k.Col("TownTowerRail", new Vector3(x + s, deck + 0.55f, z), new Vector3(0.12f, 1.1f, 6.0f), SurfaceType.Metal);
            }
            Stair(k, rng, new Vector3(x, gy, z + 10.3f), Vector3.back, 1.5f, deck, 0.05f);
            // the tank: belly, rings with lugs, hoops, roof and vent
            Vector3 foot0 = new Vector3(x, 11.45f, z);
            k.Lathe(TM.Tin, foot0, Quaternion.identity, 24, 0.3f, -0.5f, 3.0f, 0f, 3.08f, 0.1f, 3.08f, 4.0f, 3.2f, 4.05f, 1.6f, 4.85f, 0.25f, 5.25f);
            foreach (float y in new[] { 0.15f, 1.1f, 2.05f, 3.0f, 3.92f })
            {
                k.Lathe(TM.Rust, foot0, Quaternion.identity, 24, 3.085f, y - 0.06f, 3.14f, y - 0.04f, 3.14f, y + 0.04f, 3.085f, y + 0.06f);
                for (int i = 0; i < 6; i++) { float a = i * 1.047f + y; k.Box(TM.Iron, foot0 + new Vector3(Mathf.Cos(a) * 3.14f, y, Mathf.Sin(a) * 3.14f), new Vector3(0.14f, 0.16f, 0.14f)); }
            }
            k.Lathe(TM.Rust, foot0 + Vector3.up * 5.2f, Quaternion.identity, 8, 0.22f, 0f, 0.22f, 0.45f, 0.36f, 0.5f, 0.001f, 0.7f);
            // ladder on the east side from the walkway to the roof of the tank, cage hoops
            float lx = x + 3.32f;
            foreach (float s in new[] { -0.24f, 0.24f }) k.Rod(TM.Iron, new Vector3(lx - 0.1f, deck, z + s), new Vector3(lx - 0.1f, 15.6f, z + s), 0.028f, 6);
            for (float y = deck + 0.3f; y < 15.5f; y += 0.3f) k.Rod(TM.Rust, new Vector3(lx - 0.1f, y, z - 0.24f), new Vector3(lx - 0.1f, y, z + 0.24f), 0.016f, 5);
            for (float y = 8f; y < 15.6f; y += 1.3f)
                for (int i = 0; i < 8; i++)
                {
                    float a0 = -1.7f + i * 0.425f, a1 = a0 + 0.425f;
                    k.Rod(TM.Iron, new Vector3(lx - 0.1f + Mathf.Cos(a0) * 0.48f, y, z + Mathf.Sin(a0) * 0.48f), new Vector3(lx - 0.1f + Mathf.Cos(a1) * 0.48f, y, z + Mathf.Sin(a1) * 0.48f), 0.016f, 4);
                }
            // supply pipes down the middle, a valve, and the leak under it
            k.Rod(TM.Rust, new Vector3(x, 11f, z), new Vector3(x, 0.6f, z), 0.16f, 10);
            k.Rod(TM.Rust, new Vector3(x, 0.6f, z), new Vector3(x + 1.5f, 0.45f, z - 0.6f), 0.11f, 10);
            k.Rod(TM.Rust, new Vector3(x + 1.5f, 0.45f, z - 0.6f), new Vector3(x + 1.5f, 0f, z - 0.6f), 0.11f, 10);
            foreach (float y in new[] { 1.4f, 4.2f, 7.6f, 10.4f }) k.Lathe(TM.Iron, new Vector3(x, y, z), Quaternion.identity, 10, 0.17f, -0.06f, 0.23f, -0.04f, 0.23f, 0.04f, 0.17f, 0.06f);
            for (int i = 0; i < 10; i++)
            {
                float a0 = i * 0.628f, a1 = a0 + 0.628f;
                k.Rod(TM.ClothRed, new Vector3(x + Mathf.Cos(a0) * 0.22f, 1.05f + Mathf.Sin(a0) * 0.22f, z - 0.27f), new Vector3(x + Mathf.Cos(a1) * 0.22f, 1.05f + Mathf.Sin(a1) * 0.22f, z - 0.27f), 0.022f, 5);
            }
            k.Rod(TM.Iron, new Vector3(x, 1.05f, z - 0.14f), new Vector3(x, 1.05f, z - 0.3f), 0.04f, 6);
            k.Col("TownTowerPipe", new Vector3(x, 2.4f, z), new Vector3(0.34f, 4.4f, 0.34f), SurfaceType.Metal);
            Puddle(k, rng, new Vector3(x + 0.9f, gy + 0.012f, z - 0.5f), 1.7f);
            Puddle(k, rng, new Vector3(x - 0.7f, gy + 0.015f, z + 0.9f), 0.8f);
        }

        private static void Puddle(TownKit k, System.Random rng, Vector3 at, float r)
        {
            const int N = 18;
            var p = new Vector3[N];
            for (int i = 0; i < N; i++) { float a = i * Mathf.PI * 2f / N, d = r * R(rng, 0.45f, 1.15f); p[i] = at + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d * 0.75f); }
            for (int i = 0; i < N; i++) k.Tri(TM.Wet, at, p[i], p[(i + 1) % N], Vector3.up);
        }

        /// <summary>Cables from house to house and to a few leaning poles.</summary>
        public static void Lines(TownKit k, System.Random rng)
        {
            Vector3[] poles = { new Vector3(-29.4f, 0f, -16.8f), new Vector3(-19.4f, 0f, 14.2f), new Vector3(-29.6f, 0f, 15f), new Vector3(-21.6f, 0f, -17f) };
            foreach (var p in poles)
            {
                Vector3 foot = V(p.x, p.z), head = foot + new Vector3(R(rng, -0.2f, 0.2f), 5.6f, R(rng, -0.2f, 0.2f));
                k.Rod(TM.Wood, foot + Vector3.down * 0.3f, head, 0.11f, 8, 0.08f);
                k.Box(TM.Wood, head + Vector3.down * 0.2f, new Vector3(0.9f, 0.09f, 0.09f), R(rng, 0f, 180f));
                k.Col("TownCablePole", foot + Vector3.up * 2f, new Vector3(0.22f, 4f, 0.22f), SurfaceType.Wood);
            }
            void Cable(Vector3 a, Vector3 b) { k.Wire(TM.Black, a, b, R(rng, 0.2f, 0.55f), 0.012f, 10); }
            Vector3 P(int i) => V(poles[i].x, poles[i].z, 5.4f);
            Cable(P(0), new Vector3(-31.2f, 4.3f, -13f)); Cable(P(0), P(3)); Cable(P(3), new Vector3(-18.7f, 4.4f, -15f));
            Cable(P(3), new Vector3(-18.7f, 4.3f, -7f)); Cable(P(1), new Vector3(-18.7f, 4.4f, 12f)); Cable(P(2), new Vector3(-31.2f, 4.4f, 14f));
            Cable(P(2), new Vector3(-30f, 6.6f, 20.1f)); Cable(P(1), P(2)); Cable(P(0), new Vector3(-38f, 5.9f, -10f));
            Cable(new Vector3(-31.2f, 4.2f, 7f), new Vector3(-18.7f, 4.2f, 4f)); Cable(new Vector3(-13.6f, 4.1f, 12f), new Vector3(-13f, 3.9f, 22f));
            Cable(new Vector3(-31.4f, 4.3f, -6.5f), new Vector3(-31.4f, 4.3f, 6.5f));
        }
    }
}
