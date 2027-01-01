using System.Collections.Generic;
using LR2.FX;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>
    /// What man left round the field: the refinery on the eastern horizon with stacks, columns, tanks and flares, the line of pylons
    /// with its cables, derricks and a pipeline, the wrecked convoy on the road, fence posts and wire, and far columns of smoke.
    /// </summary>
    public static class DesertLandIndustry
    {
        private sealed class Kit
        {
            public LandMesh steel = new LandMesh(), tank = new LandMesh(), rust = new LandMesh(), con = new LandMesh(), flame = new LandMesh(),
                burnt = new LandMesh(), tyre = new LandMesh(), canvas = new LandMesh(), lines = new LandMesh(), near = new LandMesh(), nearSteel = new LandMesh();
            public System.Random rng;
            public float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        }

        private static Vector3 G(float x, float z, float up = 0f) => new Vector3(x, DesertPlan.GroundY(x, z) + up, z);

        /// <summary>Shapes all of it (plain arithmetic, fit for a worker); what comes back makes the objects.</summary>
        public static System.Action<DesertContext, Transform> Shape(DesertContext seed)
        {
            var k = new Kit { rng = seed.Rng("land industry") };
            Refinery(k);
            Pylons(k);
            Derrick(k, 95f, -60f, 24f); Derrick(k, 110f, 35f, 28f); Derrick(k, 85f, 95f, 21f); Derrick(k, 125f, -15f, 26f);
            Pipeline(k);
            Convoy(k);
            Fence(k);
            return (c, home) => Make(c, home, k);
        }

        private static void Make(DesertContext c, Transform home, Kit k)
        {
            k.tank.Make(c, home, "Far_Tanks", c.Mat(DesertMat.OilTank), false, false);
            k.steel.Make(c, home, "Far_Steel", c.Mat(DesertMat.SteelDark), false, false);
            k.rust.Make(c, home, "Far_Rust", c.Mat(DesertMat.SteelRust), false, false);
            k.con.Make(c, home, "Far_Concrete", DesertLandMats.Concrete(c), false, false);
            k.flame.Make(c, home, "Far_Flames", DesertLandMats.Flame(c), false, false);
            k.burnt.Make(c, home, "Convoy_Burnt", c.Mat(DesertMat.BurntMetal), true, false);
            k.tyre.Make(c, home, "Convoy_Tyres", c.Mat(DesertMat.Rubber), false, false);
            k.canvas.Make(c, home, "Convoy_Canvas", c.Mat(DesertMat.Sandbag), true, false);
            k.lines.Make(c, home, "Far_Cables", c.Mat(DesertMat.SteelDark), false, false);
            k.near.Make(c, home, "Fence_Wood", c.Mat(DesertMat.Timber), true, false);
            k.nearSteel.Make(c, home, "Fence_Wire", c.Mat(DesertMat.SteelRust), false, false);

            var go = DesertContext.Child(home, "Smoke").gameObject;
            go.AddComponent<DesertLandSmoke>();
        }

        private static void Ring(LandMesh m, Vector3 at, float r, float h, int sides) => m.Tube(new[] { at, at + Vector3.up * h }, r, sides);

        private static void Refinery(Kit k)
        {
            // fractionating columns with their platforms, ladders and risers
            float[,] columns = { { 188f, -30f, 2.2f, 34f }, { 196f, -16f, 1.5f, 26f }, { 183f, -4f, 1.8f, 41f }, { 205f, 24f, 2.6f, 30f }, { 194f, 38f, 1.3f, 23f }, { 232f, -52f, 2.0f, 37f }, { 176f, 56f, 1.4f, 28f } };
            for (int i = 0; i < columns.GetLength(0); i++)
            {
                float x = columns[i, 0], z = columns[i, 1], r = columns[i, 2], h = columns[i, 3];
                var at = G(x, z, -1f);
                var m = i % 3 == 1 ? k.rust : k.tank;
                Ring(m, at, r, h, 12);
                Ring(m, at + Vector3.up * h, r * 0.6f, 1.2f, 10);
                for (float y = 7f; y < h; y += 6.5f)
                {
                    Ring(k.steel, at + Vector3.up * y, r + 0.9f, 0.18f, 12);
                    for (int p = 0; p < 6; p++)
                    {
                        float a = p * 1.047f;
                        Vector3 post = at + new Vector3(Mathf.Cos(a) * (r + 0.85f), y, Mathf.Sin(a) * (r + 0.85f));
                        k.steel.Bar(post, post + Vector3.up * 1.1f, 0.06f, 3);
                    }
                }
                k.steel.Bar(at + new Vector3(-r - 0.25f, 0f, 0f), at + new Vector3(-r - 0.25f, h, 0f), 0.09f, 4);
                k.rust.Tube(new[] { at + new Vector3(0f, h + 1f, 0f), at + new Vector3(-0.2f, h + 1.6f, r + 0.4f), at + new Vector3(0f, h - 1f, r + 0.6f), at + new Vector3(0f, 2f, r + 0.6f) }, 0.32f, 6, false);
            }
            // chimney stacks with banded tops
            foreach (var (x, z, h) in new[] { (224f, 6f, 56f), (236f, 16f, 50f), (214f, -68f, 44f) })
            {
                var at = G(x, z, -1f);
                k.con.Tube(new[] { at, at + Vector3.up * h * 0.5f }, 2.3f, 14);
                k.con.Tube(new[] { at + Vector3.up * h * 0.5f, at + Vector3.up * h }, 1.7f, 14);
                Ring(k.steel, at + Vector3.up * (h - 4f), 2.0f, 2.2f, 14);
                Ring(k.steel, at + Vector3.up * h * 0.5f, 2.5f, 0.4f, 14);
            }
            // storage tanks, one burst open
            float[,] tanks = { { 208f, -96f, 11f, 11f }, { 236f, -92f, 9f, 9f }, { 214f, 68f, 12f, 12f }, { 246f, 56f, 9f, 8f }, { 258f, -20f, 13f, 10f }, { 168f, -62f, 6f, 7f }, { 252f, 30f, 7f, 13f } };
            for (int i = 0; i < tanks.GetLength(0); i++)
            {
                float x = tanks[i, 0], z = tanks[i, 1], r = tanks[i, 2], h = tanks[i, 3];
                var at = G(x, z, -0.8f);
                var m = i == 2 ? k.rust : k.tank;
                Ring(m, at, r, h, 20);
                Ring(k.steel, at + Vector3.up * h, r + 0.15f, 0.35f, 20);
                for (float y = h * 0.33f; y < h - 1f; y += h * 0.33f) Ring(k.rust, at + Vector3.up * y, r + 0.08f, 0.14f, 20);
                Ring(m, at + Vector3.up * (h + 0.35f), r * 0.55f, r * 0.05f, 18);
                Vector3 last = Vector3.zero;
                for (int s = 0; s <= 14; s++)
                {
                    float a = 2.3f + s * 0.12f;
                    Vector3 p = at + new Vector3(Mathf.Cos(a) * (r + 0.6f), h * s / 14f, Mathf.Sin(a) * (r + 0.6f));
                    if (s > 0) k.steel.Bar(last, p, 0.24f, 4);
                    k.steel.Bar(p, p + Vector3.up * 1.1f, 0.06f, 3);
                    last = p;
                }
            }
            // ball tanks on legs
            foreach (var (x, z) in new[] { (180f, 22f), (182f, 36f), (170f, -20f) })
            {
                var at = G(x, z, -0.5f);
                var centre = at + Vector3.up * 8.5f;
                var path = new List<Vector3>();
                const int Bands = 8;
                for (int b = 0; b < Bands; b++)
                {
                    float a0 = -Mathf.PI / 2f + Mathf.PI * b / Bands, a1 = -Mathf.PI / 2f + Mathf.PI * (b + 1) / Bands;
                    for (int s = 0; s < 16; s++)
                    {
                        float t0 = s * Mathf.PI / 8f, t1 = (s + 1) * Mathf.PI / 8f;
                        Vector3 P(float lat, float lon) => centre + new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon)) * 4.6f;
                        k.tank.Quad(P(a0, t0), P(a1, t0), P(a1, t1), P(a0, t1));
                    }
                }
                Ring(k.steel, centre - Vector3.up * 0.15f, 4.75f, 0.3f, 16);
                for (int l = 0; l < 6; l++)
                {
                    float a = l * Mathf.PI / 3f;
                    Vector3 o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 4.1f;
                    k.rust.Bar(at + o * 1.1f, centre + o, 0.3f, 5);
                    Vector3 o2 = new Vector3(Mathf.Cos(a + 1.047f), 0f, Mathf.Sin(a + 1.047f)) * 4.2f;
                    k.steel.Bar(at + o * 1.08f + Vector3.up, at + o2 + Vector3.up * 5f, 0.09f, 3);
                }
            }
            // pipe racks that join it all
            foreach (float x in new[] { 172f, 200f, 228f })
                for (float z = -74f; z < 62f; z += 10f)
                {
                    var a = G(x - 2.5f, z); var b = G(x + 2.5f, z);
                    k.rust.Bar(a, a + Vector3.up * 5f, 0.18f);
                    k.rust.Bar(b, b + Vector3.up * 5f, 0.18f);
                    k.rust.Bar(a + Vector3.up * 5f, b + Vector3.up * 5f, 0.16f);
                    for (int p = 0; p < 3; p++)
                    {
                        float off = -1.6f + p * 1.5f;
                        (p == 1 ? k.tank : k.rust).Bar(G(x + off, z, 5.35f), G(x + off, z + 10f, 5.35f), 0.34f - p * 0.06f, 5);
                    }
                }
            // two flares
            foreach (var (x, z, h) in new[] { (246f, -46f, 52f), (190f, 78f, 40f) })
            {
                var at = G(x, z, -1f);
                k.rust.Tube(new[] { at, at + Vector3.up * h }, 0.55f, 8);
                for (int g = 0; g < 3; g++)
                {
                    float a = g * 2.094f;
                    k.lines.Bar(at + new Vector3(Mathf.Cos(a) * 14f, 0f, Mathf.Sin(a) * 14f), at + Vector3.up * h * 0.72f, 0.07f, 3);
                }
                Ring(k.steel, at + Vector3.up * (h - 1.4f), 1.0f, 1.4f, 8);
                for (int f = 0; f < 4; f++)
                    k.flame.Boulder(at + new Vector3(f * 0.55f, h + 1.1f + f * 1.15f - f * f * 0.1f, f * 0.25f), new Vector3(1.0f - f * 0.17f, 1.7f - f * 0.22f, 0.9f - f * 0.15f), Quaternion.Euler(8f * f, 40f * f, -14f * f), 700 + f, 1);
            }
        }

        private static void Pylons(Kit k)
        {
            var tops = new List<Vector3[]>();
            for (int i = 0; i < 9; i++)
            {
                float x = -256f + i * 64f, z = 126f + i * 3.5f + LandNoise.Value(i * 1.7f, 0f, 161) * 8f;
                bool fallen = i == 6;
                var foot = G(x, z, -0.6f);
                float height = fallen ? 13f : 29f;
                float Half(float y) => Mathf.Lerp(3.4f, 0.65f, Mathf.Min(1f, y / 24f));
                Vector3 Corner(int n, float y) => foot + new Vector3((n == 0 || n == 3 ? 1f : -1f) * Half(y), y, (n < 2 ? 1f : -1f) * Half(y));
                float[] levels = { 0f, 7f, 13f, 18.5f, 22.5f, 26f, 29f };
                for (int l = 0; l + 1 < levels.Length && levels[l + 1] <= height + 0.1f; l++)
                    for (int n = 0; n < 4; n++)
                    {
                        k.steel.Bar(Corner(n, levels[l]), Corner(n, levels[l + 1]), 0.13f, 3);
                        k.steel.Bar(Corner(n, levels[l]), Corner((n + 1) % 4, levels[l + 1]), 0.07f, 3);
                        k.steel.Bar(Corner((n + 1) % 4, levels[l]), Corner(n, levels[l + 1]), 0.07f, 3);
                        k.steel.Bar(Corner(n, levels[l + 1]), Corner((n + 1) % 4, levels[l + 1]), 0.07f, 3);
                    }
                var ends = new Vector3[6];
                int e = 0;
                foreach (var (y, reach) in new[] { (22.5f, 6.5f), (26f, 5.5f), (29f, 4.2f) })
                    foreach (float s in new[] { -1f, 1f })
                    {
                        Vector3 tip = foot + new Vector3(0f, fallen ? 0.6f : y, s * reach);
                        if (!fallen)
                        {
                            k.steel.Bar(foot + new Vector3(0.7f, y, 0f), tip, 0.09f, 3);
                            k.steel.Bar(foot + new Vector3(-0.7f, y, 0f), tip, 0.09f, 3);
                            k.steel.Bar(foot + new Vector3(0f, y + 1.8f, 0f), tip, 0.07f, 3);
                            k.tank.Bar(tip, tip - Vector3.up * 1.2f, 0.13f, 5);
                            tip -= Vector3.up * 1.2f;
                        }
                        ends[e++] = tip;
                    }
                // the fallen one: its top lies beside it
                if (fallen)
                    for (int n = 0; n < 4; n++)
                    {
                        Vector3 o = new Vector3(0f, n < 2 ? 1.2f : 0.1f, n % 2 == 0 ? 1f : -1f);
                        k.steel.Bar(foot + new Vector3(2f, 1f, 0f) + o * 1.3f, foot + new Vector3(17f, 0.4f, 6f) + o * 0.6f, 0.13f, 3);
                        k.steel.Bar(foot + new Vector3(2f, 1f, 0f) + o * 1.3f, foot + new Vector3(10f, 1f, 3f) - o * 0.9f, 0.07f, 3);
                    }
                tops.Add(ends);
            }
            for (int i = 0; i + 1 < tops.Count; i++)
                for (int w = 0; w < 6; w++)
                {
                    Vector3 a = tops[i][w], b = tops[i + 1][w];
                    var path = new Vector3[9];
                    float sag = (i == 5 || i == 6) && w % 3 != 1 ? 9f : 3.2f;
                    for (int s = 0; s <= 8; s++)
                    {
                        float t = s / 8f;
                        Vector3 p = Vector3.Lerp(a, b, t);
                        p.y -= Mathf.Sin(t * Mathf.PI) * sag;
                        p.y = Mathf.Max(p.y, DesertPlan.GroundY(p.x, p.z) + 0.1f);
                        path[s] = p;
                    }
                    k.lines.Tube(path, 0.055f, 3, false);
                }
        }

        private static void Derrick(Kit k, float x, float z, float height)
        {
            var foot = G(x, z, -0.8f);
            float Half(float y) => Mathf.Lerp(3f, 0.8f, y / height);
            Vector3 Corner(int n, float y) => foot + new Vector3((n == 0 || n == 3 ? 1f : -1f) * Half(y), y, (n < 2 ? 1f : -1f) * Half(y));
            int levels = 6;
            for (int l = 0; l < levels; l++)
            {
                float y0 = height * l / levels, y1 = height * (l + 1) / levels;
                for (int n = 0; n < 4; n++)
                {
                    k.rust.Bar(Corner(n, y0), Corner(n, y1), 0.15f, 4);
                    k.rust.Bar(Corner(n, y0), Corner((n + 1) % 4, y1), 0.075f, 3);
                    k.rust.Bar(Corner((n + 1) % 4, y0), Corner(n, y1), 0.075f, 3);
                    k.rust.Bar(Corner(n, y1), Corner((n + 1) % 4, y1), 0.09f, 3);
                }
            }
            k.steel.Box(foot + Vector3.up * height * 0.66f, new Vector3(Half(height * 0.66f) * 2.6f, 0.2f, Half(height * 0.66f) * 2.6f), Quaternion.identity);
            k.steel.Box(foot + Vector3.up * (height + 0.4f), new Vector3(2.1f, 0.8f, 2.1f), Quaternion.identity);
            k.tank.Tube(new[] { foot + new Vector3(5.5f, 1.8f, -2f), foot + new Vector3(5.5f, 1.8f, 4f) }, 1.3f, 12);
            k.rust.Box(foot + new Vector3(-5f, 1.6f, 1f), new Vector3(3.4f, 2.4f, 5f), Quaternion.Euler(0f, 9f, 0f), 0.12f, (int)x);
        }

        /// <summary>A pipe on sleepers from the oil field to the refinery, broken in the middle.</summary>
        private static void Pipeline(Kit k)
        {
            for (float x = 51f; x < 170f; x += 6f)
            {
                float z = 27f + Mathf.Sin(x * 0.03f) * 5f, z1 = 27f + Mathf.Sin((x + 6f) * 0.03f) * 5f;
                k.con.Box(G(x, z, 0.25f), new Vector3(0.5f, 0.8f, 1.5f), Quaternion.identity, 0.08f, (int)x);
                if (x > 92f && x < 102f) continue;
                k.rust.Tube(new[] { G(x, z, 0.95f), G(x + 6f, z1, 0.95f) }, 0.36f, 10, false);
                k.steel.Tube(new[] { G(x, z, 0.95f) + Vector3.left * 0.1f, G(x, z, 0.95f) + Vector3.right * 0.1f }, 0.46f, 10);
            }
            k.rust.Tube(new[] { G(92f, 29f, 0.95f), G(96.5f, 30.5f, 0.2f), G(99f, 33f, 0.15f) }, 0.36f, 10);
        }

        private static void Truck(Kit k, float x, float z, float yaw, float roll, int kind)
        {
            var q = Quaternion.Euler(0f, yaw, roll);
            var at = G(x, z, Mathf.Abs(roll) > 60f ? 1.25f : -0.05f);
            Vector3 P(float a, float b, float d) => at + q * new Vector3(a, b - (Mathf.Abs(roll) > 60f ? 1.2f : 0f), d);
            int seed = (int)(x * 7f + z * 3f);
            foreach (float s in new[] { -0.55f, 0.55f }) k.burnt.Box(P(s, 0.85f, 0f), new Vector3(0.16f, 0.26f, 6.4f), q);
            // cab: lower body, pillars, roof; the windows are open holes
            k.burnt.Box(P(0f, 1.45f, 2.5f), new Vector3(2.35f, 1.0f, 1.7f), q, 0.14f, seed, 0.12f);
            k.burnt.Box(P(0f, 1.35f, 3.55f), new Vector3(2.0f, 0.75f, 0.55f), q, 0.2f, seed + 1, 0.1f);
            foreach (float s in new[] { -1.08f, 1.08f })
            {
                k.burnt.Box(P(s, 2.33f, 3.22f), new Vector3(0.12f, 0.82f, 0.12f), q);
                k.burnt.Box(P(s, 2.33f, 1.78f), new Vector3(0.14f, 0.82f, 0.24f), q);
                foreach (float d in new[] { 2.75f, -1.2f, -2.45f })
                {
                    Vector3 hub = P(s * 1.02f, 0.58f, d);
                    k.tyre.Tube(new[] { hub - q * Vector3.right * 0.2f, hub + q * Vector3.right * 0.2f }, 0.58f, 12);
                    k.rust.Tube(new[] { hub - q * Vector3.right * 0.23f, hub + q * Vector3.right * 0.23f }, 0.28f, 8);
                }
            }
            k.burnt.Box(P(0f, 2.8f, 2.5f), new Vector3(2.35f, 0.14f, 1.65f), q, 0.1f, seed + 2, 0.04f);
            if (kind == 1)
            {
                k.rust.Tube(new[] { P(0f, 2.1f, -3.3f), P(0f, 2.1f, 1.2f) }, 1.1f, 16);
                foreach (float d in new[] { -2.6f, -0.9f, 0.7f }) k.burnt.Tube(new[] { P(0f, 2.1f, d - 0.07f), P(0f, 2.1f, d + 0.07f) }, 1.15f, 16);
            }
            else
            {
                k.burnt.Box(P(0f, 1.15f, -1.1f), new Vector3(2.45f, 0.14f, 4.4f), q);
                foreach (float s in new[] { -1.18f, 1.18f }) k.rust.Box(P(s, 1.55f, -1.1f), new Vector3(0.09f, 0.7f, 4.4f), q, 0.06f, seed + 3);
                k.rust.Box(P(0f, 1.55f, -3.3f), new Vector3(2.4f, 0.7f, 0.09f), q * Quaternion.Euler(-35f, 0f, 0f), 0.06f, seed + 4);
                for (int h = 0; h < 4; h++)
                {
                    float d = 0.9f - h * 1.35f;
                    Vector3[] hoop = { P(-1.15f, 1.9f, d), P(-1.05f, 2.9f, d), P(0f, 3.3f, d), P(1.05f, 2.9f, d), P(1.15f, 1.9f, d) };
                    k.burnt.Tube(hoop, 0.05f, 4, false);
                    // canvas left between some of the bows
                    if (kind == 0 && h < 2)
                        for (int i = 0; i < 4; i++)
                        {
                            Vector3 n = q * Vector3.back * 1.35f;
                            if (LandNoise.Hash(seed + h, i, 162) < 0.25f) continue;
                            k.canvas.Quad(hoop[i], hoop[i] + n, hoop[i + 1] + n, hoop[i + 1]);
                            k.canvas.Quad(hoop[i + 1], hoop[i + 1] + n, hoop[i] + n, hoop[i]);
                        }
                }
            }
            for (int i = 0; i < 8; i++)
            {
                float a = x + k.R(-5f, 5f), b = z + k.R(-6f, 6f);
                if (Mathf.Abs(a) < 49f && Mathf.Abs(b) < 45f) continue;
                k.burnt.Box(G(a, b, 0.12f), new Vector3(k.R(0.3f, 0.9f), k.R(0.08f, 0.3f), k.R(0.2f, 0.7f)), Quaternion.Euler(k.R(-18f, 18f), k.R(0f, 360f), k.R(-18f, 18f)), 0.12f, seed + 10 + i);
            }
        }

        private static void Convoy(Kit k)
        {
            // the three nearest are the game's own wrecks (DesertOilWrecks): these plain ones are for the distance
            Truck(k, 30.5f, 74f, 18f, 82f, 2);
            Truck(k, 25.6f, 88f, -3f, 0f, 2);
            Truck(k, 27.2f, 99f, 9f, 0f, 0);
            Truck(k, 25f, 122f, 71f, 0f, 2);
            Truck(k, 29.5f, -68f, 141f, 0f, 0);
            Truck(k, 21f, -83f, 200f, -86f, 1);
            Truck(k, 26.8f, -104f, 184f, 0f, 0);
        }

        /// <summary>Leaning posts and slack wire round the field, a few metres past the clip, open where the road and the bed run through.</summary>
        private static void Fence(Kit k)
        {
            void Run(Vector2 a, Vector2 b)
            {
                float len = Vector2.Distance(a, b);
                int n = Mathf.CeilToInt(len / 3.2f);
                Vector3 lastTop = Vector3.zero; bool had = false;
                for (int i = 0; i <= n; i++)
                {
                    Vector2 p = Vector2.Lerp(a, b, i / (float)n);
                    bool gap = Mathf.Abs(p.x - 26f) < 6f || Mathf.Abs(p.x - DesertPlan.WadiX(p.y)) < 9f || LandNoise.Value(p.x * 0.09f, p.y * 0.09f, 163) > 0.68f;
                    if (gap) { had = false; continue; }
                    var foot = G(p.x, p.y, -0.3f);
                    bool broken = k.rng.NextDouble() < 0.33;
                    var top = foot + (broken ? new Vector3(k.R(-0.8f, 0.8f), k.R(0.35f, 0.9f), k.R(-0.8f, 0.8f)) : new Vector3(k.R(-0.22f, 0.22f), k.R(1.25f, 1.65f), k.R(-0.22f, 0.22f)));
                    k.near.Bar(foot, top, 0.06f, 5);
                    if (had && !broken && Mathf.Abs(top.y - lastTop.y) < 0.7f)
                        foreach (float drop in new[] { 0.06f, 0.5f })
                        {
                            Vector3 x0 = lastTop - Vector3.up * drop, x1 = top - Vector3.up * drop;
                            k.nearSteel.Tube(new[] { x0, Vector3.Lerp(x0, x1, 0.5f) - Vector3.up * k.R(0.05f, 0.3f), x1 }, 0.012f, 3, false);
                        }
                    lastTop = top; had = true;
                }
            }
            // inside the square where the ground mesh is exact, so no post stands on air; two gaps blown in each long side
            Run(new Vector2(-50f, 47.4f), new Vector2(-31f, 47f));
            Run(new Vector2(-23f, 47f), new Vector2(8f, 47.3f));
            Run(new Vector2(36f, 47.1f), new Vector2(51f, 47f));
            Run(new Vector2(-50f, -47.4f), new Vector2(-18f, -47f));
            Run(new Vector2(-9f, -47f), new Vector2(34f, -47.3f));
            Run(new Vector2(42f, -47.1f), new Vector2(51f, -47f));
            Run(new Vector2(51.2f, -47f), new Vector2(51.4f, -24f));
            Run(new Vector2(51.3f, -16f), new Vector2(51.2f, 18f));
            Run(new Vector2(51.3f, 27f), new Vector2(51.4f, 47f));
        }
    }

    /// <summary>The far columns of smoke: over the refinery and over what burns beyond the dunes.</summary>
    public sealed class DesertLandSmoke : MonoBehaviour
    {
        private void Start()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || !LR2SmokeColumns.Enabled) return;
            void Column(float x, float z, float height, float alpha, float fire, int seed) =>
                LR2SmokeColumns.Add(transform, new Vector3(x, DesertPlan.GroundY(x, z) + 1f, z), height, false, alpha, fire, seed);
            // (none over the refinery to the east: seen against the far cliff its foot showed as a dark block with a straight edge)
            Column(-205f, -165f, 80f, 0.8f, 0.4f, 4331);
            Column(30f, 215f, 70f, 0.75f, 0.3f, 4332);
        }
    }
}
