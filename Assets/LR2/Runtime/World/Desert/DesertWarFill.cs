using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>
    /// What the war left in the sand: east of the field a pipeline on trestles, torn tank stumps, a bermed pit and broken sheds; north and
    /// south a farm compound, a pylon on its side and debris; and cover along the two open strips inside the field.
    /// </summary>
    public static class DesertWarFill
    {
        private sealed class Kit
        {
            public DesertContext c;
            public Transform home;
            public System.Random rng;
            public LandMesh brick = new LandMesh(), plaster = new LandMesh(), steel = new LandMesh(), rust = new LandMesh(), burnt = new LandMesh(),
                tin = new LandMesh(), wood = new LandMesh(), dark = new LandMesh(), sand = new LandMesh(), bags = new LandMesh(), con = new LandMesh(), rock = new LandMesh();
            public float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        }

        private static Vector3 G(float x, float z, float up = 0f) => new Vector3(x, DesertPlan.GroundY(x, z) + up, z);

        public static void Build(DesertContext c, Transform home)
        {
            var k = new Kit { c = c, home = home, rng = c.Rng("war fill") };
            East(k);
            NorthSouth(k);
            Strips(k);
            Road(k);
            LR2Later.Do(() => k.brick.Make(c, home, "War_Brick", DesertLandMats.Adobe(c, false), true, false));
            LR2Later.Do(() => k.plaster.Make(c, home, "War_Plaster", DesertLandMats.Adobe(c, true), true, false));
            LR2Later.Do(() => k.steel.Make(c, home, "War_Steel", c.Mat(DesertMat.SteelDark), true, false));
            LR2Later.Do(() => k.rust.Make(c, home, "War_Rust", c.Mat(DesertMat.SteelRust), true, false));
            LR2Later.Do(() => k.burnt.Make(c, home, "War_Burnt", c.Mat(DesertMat.BurntMetal), false, false));
            LR2Later.Do(() => k.tin.Make(c, home, "War_Tin", c.Mat(DesertMat.Corrugated), true, false));
            LR2Later.Do(() => k.wood.Make(c, home, "War_Wood", c.Mat(DesertMat.Timber), true, false));
            LR2Later.Do(() => k.dark.Make(c, home, "War_Black", DesertLandMats.Black(c), false, false));
            LR2Later.Do(() => k.sand.Make(c, home, "War_Sand", c.Mat(DesertMat.SandPacked), false, false));
            LR2Later.Do(() => k.bags.Make(c, home, "War_Bags", c.Mat(DesertMat.Sandbag), true, false));
            LR2Later.Do(() => k.con.Make(c, home, "War_Concrete", DesertLandMats.Concrete(c), true, false));
            LR2Later.Do(() => k.rock.Make(c, home, "War_Rock", DesertLandMats.Rock(c), true, false));
        }

        // ------------------------------------------------------------------------------------------------ pieces

        /// <summary>A wall with a broken top: the height changes from point to point, so the break slopes and is not a stair of blocks.</summary>
        private static void Jagged(Kit k, Vector3 a, Vector3 b, float thick, float high, float low, bool solid)
        {
            Vector3 d = b - a; float len = d.magnitude; d /= len;
            Vector3 n = Vector3.Cross(d, Vector3.up).normalized * (thick * 0.5f);
            int parts = Mathf.Max(2, Mathf.CeilToInt(len / 0.3f));
            var h = new float[parts + 1];
            float o = k.R(0f, 50f);
            for (int i = 0; i <= parts; i++)
            {
                float u = len * i / parts;
                h[i] = Mathf.Lerp(low, high, Mathf.Clamp01((Mathf.PerlinNoise(u * 0.45f + o, o) - 0.25f) * 2f)) + (LandNoise.Hash(i, (int)(o * 9f), 201) - 0.5f) * 0.26f;
            }
            for (int i = 0; i < parts; i++)
            {
                Vector3 p = a + d * (len * i / parts), q = a + d * (len * (i + 1) / parts);
                p.y = DesertPlan.GroundY(p.x, p.z) - 0.2f; q.y = DesertPlan.GroundY(q.x, q.z) - 0.2f;
                Vector3 pt = p + Vector3.up * (h[i] + 0.2f), qt = q + Vector3.up * (h[i + 1] + 0.2f);
                var m = (i / 4) % 3 == 0 ? k.brick : k.plaster;
                m.Quad(p + n, pt + n, qt + n, q + n);
                m.Quad(q - n, qt - n, pt - n, p - n);
                k.brick.Quad(pt + n, pt - n, qt - n, qt + n);
                if (i == 0) k.brick.Quad(p - n, pt - n, pt + n, p + n);
                if (i == parts - 1) k.brick.Quad(q + n, qt + n, qt - n, q - n);
                // single bricks left standing in the break
                if (i % 2 == 0)
                    k.brick.Box(pt + Vector3.up * 0.03f + d * 0.12f, new Vector3(thick * 0.55f, 0.08f, 0.25f), Quaternion.LookRotation(d) * Quaternion.Euler(k.R(-12f, 12f), k.R(-30f, 30f), 0f), 0.04f, i + (int)o);
            }
            if (solid)
                for (float u = 0f; u < len - 0.05f; u += 0.9f)
                {
                    float wide = Mathf.Min(0.9f, len - u);
                    int i0 = Mathf.Clamp((int)(u / len * parts), 0, parts), i1 = Mathf.Clamp((int)((u + wide) / len * parts), 0, parts);
                    float top = 0f; for (int i = i0; i <= i1; i++) top += h[i]; top /= i1 - i0 + 1;
                    Vector3 mid = a + d * (u + wide * 0.5f); mid.y = DesertPlan.GroundY(mid.x, mid.z) + top * 0.5f - 0.1f;
                    DesertLand.Box(k.home, mid, new Vector3(thick, top + 0.2f, wide), Quaternion.LookRotation(d), SurfaceType.Concrete);
                }
            Rubble(k, a + d * (len * 0.5f), len * 0.55f, 1.0f, (int)(len * 5f));
        }

        private static void Rubble(Kit k, Vector3 round, float rx, float rz, int many)
        {
            for (int i = 0; i < many; i++)
            {
                float x = round.x + k.R(-rx, rx), z = round.z + k.R(-rz, rz), s = k.R(0.05f, 0.3f) * k.R(0.5f, 1f);
                var m = i % 4 == 0 ? k.plaster : k.brick;
                m.Box(G(x, z, s * 0.25f), new Vector3(s * 1.9f, s * 0.8f, s * 1.2f), Quaternion.Euler(k.R(-30f, 30f), k.R(0f, 360f), k.R(-30f, 30f)), s * 0.5f, k.rng.Next(1, 9000));
            }
        }

        /// <summary>A low long heap of blown sand.</summary>
        private static void Heap(Kit k, float x, float z, float rx, float rz, float high, float yaw)
        {
            const int Sides = 14;
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(int i, float f, float h)
            {
                float a = i * Mathf.PI * 2f / Sides, j = 0.85f + 0.3f * LandNoise.Hash(i % Sides, (int)(x * 3f + z), 202);
                Vector3 p = new Vector3(x, 0f, z) + q * new Vector3(Mathf.Cos(a) * rx * f * j, 0f, Mathf.Sin(a) * rz * f * j);
                p.y = DesertPlan.GroundY(p.x, p.z) + h;
                return p;
            }
            for (int i = 0; i < Sides; i++)
            {
                k.sand.Tri(G(x, z, high), P(i + 1, 0.5f, high * 0.65f), P(i, 0.5f, high * 0.65f));
                k.sand.Quad(P(i, 0.5f, high * 0.65f), P(i + 1, 0.5f, high * 0.65f), P(i + 1, 1f, -0.05f), P(i, 1f, -0.05f));
            }
        }

        /// <summary>A line of filled bags, three high, with one box round it.</summary>
        private static void Bags(Kit k, float x, float z, float yaw, float len)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            for (int row = 0; row < 4; row++)
                for (float u = -len * 0.5f + 0.3f + (row & 1) * 0.28f; u < len * 0.5f - 0.2f; u += 0.56f)
                {
                    if (row == 3 && k.rng.NextDouble() < 0.45) continue;
                    Vector3 p = new Vector3(x, 0f, z) + q * new Vector3(u, 0f, k.R(-0.04f, 0.04f));
                    p.y = DesertPlan.GroundY(p.x, p.z) + 0.11f + row * 0.21f;
                    k.bags.Box(p, new Vector3(0.6f, 0.23f, 0.4f), q * Quaternion.Euler(0f, k.R(-8f, 8f), k.R(-4f, 4f)), 0.07f, k.rng.Next(1, 9000), 0.09f);
                }
            DesertLand.Box(k.home, G(x, z, 0.38f), new Vector3(len, 0.82f, 0.42f), q, SurfaceType.Dirt);
        }

        private static void Rocks(Kit k, float x, float z, float big)
        {
            var mark = k.rock.Mark;
            k.rock.Slab(G(x, z, -0.25f), new Vector3(2.1f, 1.5f, 1.4f) * big, Quaternion.Euler(k.R(-8f, 8f), k.R(0f, 180f), k.R(-12f, 12f)), k.rng.Next(1, 9000), 3);
            k.rock.Solid(k.c, k.home, mark, SurfaceType.Concrete);
            for (int i = 0; i < 9; i++)
            {
                float s = k.R(0.12f, 0.45f) * big, a = k.R(0f, 6.28f);
                k.rock.Boulder(G(x + Mathf.Cos(a) * 1.5f * big, z + Mathf.Sin(a) * 1.3f * big, s * 0.2f), new Vector3(s, s * 0.7f, s * 1.2f), Quaternion.Euler(k.R(-25f, 25f), k.R(0f, 360f), k.R(-25f, 25f)), k.rng.Next(1, 9000), 1);
            }
            Heap(k, x + 0.9f, z, 1.6f * big, 0.9f * big, 0.22f, k.R(0f, 180f));
        }

        private static void Shed(Kit k, float x, float z, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float a, float up, float b) { Vector3 p = new Vector3(x, 0f, z) + q * new Vector3(a, 0f, b); p.y = DesertPlan.GroundY(x, z) + up; return p; }
            for (int i = -1; i <= 1; i++)
                foreach (float s in new[] { -2.6f, 2.6f })
                    k.rust.Bar(P(i * 3.4f, -0.3f, s), P(i * 3.4f + k.R(-0.2f, 0.2f), i == 1 && s > 0f ? 1.3f : 3f, s), 0.08f, 4);
            foreach (float s in new[] { -2.6f, 2.6f }) k.rust.Bar(P(-3.4f, 3f, s), P(3.4f, s > 0f ? 1.5f : 3f, s), 0.07f, 4);
            for (int i = 0; i < 9; i++)
            {
                float a = -3.4f + i * 0.85f;
                if (k.rng.NextDouble() < 0.25) continue;
                k.tin.Box(P(a, 3.1f - Mathf.Max(0f, a) * 0.22f, k.R(-0.3f, 0.3f)), new Vector3(0.82f, 0.04f, 5.6f), q * Quaternion.Euler(k.R(-5f, 5f), k.R(-4f, 4f), Mathf.Atan2(-0.22f, 1f) * (a > 0f ? Mathf.Rad2Deg : 0f) + k.R(-6f, 6f)));
            }
            for (float a = -3.4f; a < 3.4f; a += 0.86f)
                if (k.rng.NextDouble() < 0.65) { float h = k.R(0.8f, 2.6f); k.tin.Box(P(a + 0.43f, h * 0.5f - 0.1f, -2.65f), new Vector3(0.83f, h, 0.05f), q * Quaternion.Euler(k.R(-7f, 7f), 0f, k.R(-3f, 3f)), 0.05f, k.rng.Next(1, 9000)); }
            for (int i = 0; i < 6; i++) k.tin.Box(P(k.R(-4.5f, 4.5f), 0.06f, k.R(-4f, 4f)), new Vector3(k.R(0.6f, 1.4f), 0.04f, k.R(0.8f, 1.8f)), Quaternion.Euler(k.R(-9f, 9f), k.R(0f, 360f), k.R(-9f, 9f)), 0.2f, k.rng.Next(1, 9000));
            Heap(k, x, z - 2.6f, 4f, 1.4f, 0.35f, yaw);
        }

        /// <summary>What is left of a storage tank: the torn lower courses, plates peeled outwards, soot inside.</summary>
        private static void Stump(Kit k, float x, float z, float r)
        {
            const int Sides = 26;
            float g = DesertPlan.GroundY(x, z);
            Vector3 P(int i, float y, float grow = 0f) { float a = i * Mathf.PI * 2f / Sides; return new Vector3(x + Mathf.Cos(a) * (r + grow), g + y, z + Mathf.Sin(a) * (r + grow)); }
            float H(int i) => 0.6f + 4.2f * Mathf.Pow(LandNoise.Value((i % Sides) * 0.45f, r, 203), 2.2f);
            for (int i = 0; i < Sides; i++)
            {
                if (LandNoise.Hash(i, (int)x, 204) < 0.12f) continue;
                float a = H(i), b = H(i + 1), flare = a > 2.6f ? 0.9f : 0f;
                var m = i % 5 == 0 ? k.burnt : k.rust;
                m.Quad(P(i, -0.6f), P(i, a, flare), P(i + 1, b, flare), P(i + 1, -0.6f));
                k.burnt.Quad(P(i + 1, -0.6f, -0.05f), P(i + 1, b, flare - 0.05f), P(i, a, flare - 0.05f), P(i, -0.6f, -0.05f));
                k.steel.Bar(P(i, 1.2f, 0.06f), P(i + 1, 1.2f, 0.06f), 0.07f, 3);
            }
            for (int i = 0; i < 12; i++)
                k.rust.Box(G(x + k.R(-r - 3f, r + 3f), z + k.R(-r - 3f, r + 3f), 0.15f), new Vector3(k.R(0.6f, 2.4f), 0.05f, k.R(0.6f, 1.8f)), Quaternion.Euler(k.R(-22f, 22f), k.R(0f, 360f), k.R(-22f, 22f)), 0.3f, k.rng.Next(1, 9000));
            for (int i = 0; i < 6; i++) k.steel.Bar(G(x + k.R(-r, r), z + k.R(-r, r), 0.1f), G(x + k.R(-r, r), z + k.R(-r, r), k.R(0.4f, 3f)), 0.1f, 4);
        }

        private static void Pit(Kit k, float x, float z, float r)
        {
            const int Sides = 28;
            Vector3 P(int i, float f, float up) { float a = i * Mathf.PI * 2f / Sides, j = 0.93f + 0.14f * LandNoise.Hash(i % Sides, 3, 205); return G(x + Mathf.Cos(a) * r * f * j, z + Mathf.Sin(a) * r * f * j, up); }
            for (int i = 0; i < Sides; i++)
            {
                k.sand.Quad(P(i, 1.4f, -0.05f), P(i, 1.05f, 1.5f), P(i + 1, 1.05f, 1.5f), P(i + 1, 1.4f, -0.05f));
                k.sand.Quad(P(i, 1.05f, 1.5f), P(i, 0.8f, 0.05f), P(i + 1, 0.8f, 0.05f), P(i + 1, 1.05f, 1.5f));
                k.dark.Tri(G(x, z, 0.07f), P(i + 1, 0.8f, 0.07f), P(i, 0.8f, 0.07f));
                if (i % 2 == 0) k.wood.Bar(P(i, 1.1f, 0.8f), P(i, 1.12f, 2.1f), 0.07f, 4);
            }
        }

        // ------------------------------------------------------------------------------------------------ east

        private static void East(Kit k)
        {
            // a second line on trestles, broken where a shell hit
            Vector3 last = Vector3.zero; bool had = false;
            for (float z = -62f; z <= 62f; z += 6f)
            {
                float x = 65f + Mathf.Sin(z * 0.05f) * 1.5f;
                Vector3 top = G(x, z, 2.5f);
                bool gone = z > 6f && z < 20f;
                if (!gone)
                {
                    foreach (float s in new[] { -0.8f, 0.8f }) k.rust.Bar(G(x + s * 1.3f, z, -0.3f), top + new Vector3(s, -0.45f, 0f), 0.13f, 4);
                    k.rust.Box(top + Vector3.down * 0.45f, new Vector3(2.2f, 0.18f, 0.24f), Quaternion.identity);
                    k.steel.Bar(G(x - 1f, z, 0.3f), top + new Vector3(0.8f, -0.55f, 0f), 0.05f, 3);
                }
                if (had && !gone)
                {
                    k.tin.Tube(new[] { last, top }, 0.45f, 10, false);
                    k.rust.Tube(new[] { Vector3.Lerp(last, top, 0.48f), Vector3.Lerp(last, top, 0.52f) }, 0.55f, 10);
                    k.rust.Tube(new[] { last + new Vector3(0.75f, -0.2f, 0f), top + new Vector3(0.75f, -0.2f, 0f) }, 0.16f, 6, false);
                }
                last = top; had = !gone;
            }
            k.tin.Tube(new[] { G(65.4f, 6f, 2.5f), G(66.8f, 10f, 0.9f), G(70f, 12.5f, 0.3f) }, 0.45f, 10);
            k.burnt.Tube(new[] { G(64f, 20f, 2.5f), G(62f, 16.5f, 1.2f), G(60.5f, 13f, 0.25f) }, 0.45f, 10);
            Shed(k, 59f, -34f, 74f); Shed(k, 73f, 44f, 108f); Shed(k, 97f, -47f, 40f); Shed(k, 108f, 31f, 95f); Shed(k, 58f, 47f, 15f);
            Stump(k, 82f, -27f, 7f); Stump(k, 106f, 8f, 9f); Stump(k, 84f, 52f, 5f);
            Pit(k, 90f, 4f, 8f); Pit(k, 116f, -30f, 10f);
            // the burnt tanker's barrel beside its tractor, rolled off the frame
            var q = Quaternion.Euler(0f, 24f, 0f);
            Vector3 mid = G(62.5f, -19.5f, 1.15f);
            k.burnt.Tube(new[] { mid - q * Vector3.forward * 2.8f, mid + q * Vector3.forward * 2.8f }, 1.2f, 16);
            foreach (float d in new[] { -2.3f, -0.8f, 0.8f, 2.3f }) k.rust.Tube(new[] { mid + q * Vector3.forward * (d - 0.08f), mid + q * Vector3.forward * (d + 0.08f) }, 1.26f, 16);
            DesertLand.Box(k.home, mid, new Vector3(2.3f, 2.3f, 5.6f), q, SurfaceType.Metal);
            Heap(k, 64f, -19.5f, 2f, 4f, 0.4f, 24f);
            // drifts between the bands and timber that carried wires
            for (int i = 0; i < 46; i++) Heap(k, k.R(55f, 128f), k.R(-58f, 58f), k.R(2f, 6f), k.R(0.8f, 1.8f), k.R(0.2f, 0.6f), k.R(-25f, 25f) + 70f);
            for (float z = -56f; z < 60f; z += 13f)
            {
                float lean = k.R(-14f, 14f);
                Vector3 foot = G(55.5f + k.R(-0.6f, 0.6f), z, -0.4f), top = foot + Quaternion.Euler(k.R(-10f, 10f), 0f, lean) * Vector3.up * (z > -5f && z < 9f ? 2f : 6.5f);
                k.wood.Bar(foot, top, 0.13f, 6, true);
                k.wood.Box(top + Vector3.down * 0.3f, new Vector3(1.6f, 0.09f, 0.09f), Quaternion.Euler(0f, 90f, lean));
            }
            for (int i = 0; i < 240; i++)
            {
                float x = k.R(54f, 115f), z = k.R(-56f, 56f), s = k.R(0.12f, 0.8f);
                var m = i % 3 == 0 ? k.rust : i % 3 == 1 ? k.burnt : k.rock;
                if (m == k.rock) m.Boulder(G(x, z, s * 0.15f), new Vector3(s, s * 0.55f, s * 1.1f), Quaternion.Euler(k.R(-20f, 20f), k.R(0f, 360f), k.R(-20f, 20f)), k.rng.Next(1, 9000), 0);
                else m.Box(G(x, z, s * 0.1f), new Vector3(s * 1.6f, s * 0.22f, s), Quaternion.Euler(k.R(-20f, 20f), k.R(0f, 360f), k.R(-20f, 20f)), s * 0.3f, k.rng.Next(1, 9000));
            }
        }

        // ------------------------------------------------------------------------------------------------ north and south

        private static void NorthSouth(Kit k)
        {
            // a farm compound shelled flat
            Jagged(k, G(-33f, 57f), G(-22f, 56f), 0.45f, 2.8f, 0.6f, true);
            Jagged(k, G(-19.5f, 56.3f), G(-16f, 56.5f), 0.45f, 2.2f, 0.3f, true);
            Jagged(k, G(-33f, 57f), G(-34f, 68f), 0.45f, 3.2f, 0.4f, true);
            Jagged(k, G(-16f, 56.5f), G(-16.5f, 66f), 0.45f, 1.6f, 0.2f, true);
            Jagged(k, G(-34f, 68f), G(-24f, 69f), 0.45f, 3.4f, 0.8f, true);
            Jagged(k, G(-28f, 57f), G(-27.5f, 62.5f), 0.35f, 2.4f, 0.5f, true);
            for (int i = 0; i < 7; i++) k.wood.Bar(G(k.R(-32f, -26f), k.R(58f, 67f), 0.2f), G(k.R(-30f, -20f), k.R(58f, 67f), k.R(0.3f, 1.9f)), 0.09f, 5, true);
            Rubble(k, G(-24f, 62f), 6f, 4f, 110);
            Jagged(k, G(30f, -58f), G(39f, -59f), 0.45f, 2.6f, 0.4f, true);
            Jagged(k, G(39f, -59f), G(39.5f, -66f), 0.45f, 2f, 0.2f, true);
            Jagged(k, G(-44f, -54f), G(-37f, -57f), 0.45f, 2.3f, 0.3f, true);
            Pylon(k, 10f, 68f, 108f);
            Shed(k, -48f, 62f, 20f); Shed(k, 44f, 57f, 160f); Shed(k, -14f, -62f, 8f);
            foreach (float way in new[] { -1f, 1f })
            {
                for (int i = 0; i < 30; i++) Heap(k, k.R(-46f, 48f), way * k.R(52f, 82f), k.R(2f, 6f), k.R(0.6f, 1.6f), k.R(0.15f, 0.5f), k.R(-25f, 25f));
                for (int i = 0; i < 200; i++)
                {
                    float x = k.R(-48f, 48f), z = way * k.R(50f, 78f), s = k.R(0.07f, 0.5f);
                    if (Mathf.Abs(x - DesertPlan.WadiX(z)) < 8f) continue;
                    if (i % 3 == 0) k.burnt.Box(G(x, z, s * 0.1f), new Vector3(s * 1.7f, s * 0.2f, s), Quaternion.Euler(k.R(-20f, 20f), k.R(0f, 360f), k.R(-20f, 20f)), s * 0.3f, k.rng.Next(1, 9000));
                    else k.rock.Boulder(G(x, z, s * 0.1f), new Vector3(s, s * 0.45f, s * 1.1f), Quaternion.Euler(k.R(-15f, 15f), k.R(0f, 360f), k.R(-15f, 15f)), k.rng.Next(1, 9000), 0);
                }
            }
        }

        /// <summary>A pylon knocked over: the legs still stand a little way, the mast lies along the ground with its cables.</summary>
        private static void Pylon(Kit k, float x, float z, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float along, float side, float up) { Vector3 p = new Vector3(x, 0f, z) + q * new Vector3(side, 0f, along); p.y = DesertPlan.GroundY(p.x, p.z) + up; return p; }
            float Half(float a) => Mathf.Lerp(2.2f, 0.5f, a / 20f);
            Vector3 C(int n, float a) => P(a - 9f, (n == 0 || n == 3 ? 1f : -1f) * Half(a), n < 2 ? Half(a) * 1.6f * (1f - a / 40f) : 0.12f);
            for (int n = 0; n < 4; n++)
            {
                for (float a = 0f; a < 19f; a += 3f)
                {
                    float b = Mathf.Min(20f, a + 3f);
                    k.steel.Bar(C(n, a), C(n, b), 0.11f, 3);
                    k.steel.Bar(C(n, a), C((n + 1) % 4, b), 0.06f, 3);
                    k.steel.Bar(C(n, b), C((n + 1) % 4, b), 0.06f, 3);
                }
                k.steel.Bar(P(-11f, (n % 2 * 2 - 1) * 2.4f, -0.4f), P(-10.3f, (n / 2 * 2 - 1) * 2.2f, k.R(0.6f, 2.2f)), 0.13f, 4);
            }
            foreach (float a in new[] { 6f, 9f })
                k.steel.Bar(P(a, -4.5f, 0.2f), P(a, 4.5f, 1.1f), 0.1f, 4);
            for (int w = 0; w < 4; w++)
                k.steel.Tube(new[] { P(6f + w, (w - 1.5f) * 2.6f, 0.9f), P(12f, (w - 1.5f) * 4f, 0.04f), P(20f, (w - 1.5f) * 5f + 1.5f, 0.04f), P(27f, (w - 1.5f) * 4f, 0.05f) }, 0.035f, 3, false);
            DesertLand.Box(k.home, P(0f, 0f, 0.7f), new Vector3(3f, 1.4f, 14f), q, SurfaceType.Metal);
        }

        // ------------------------------------------------------------------------------------------------ inside the field

        private static void Strips(Kit k)
        {
            // north, between the west edge and the riverbed
            Jagged(k, G(-41f, 39.6f), G(-37.4f, 39.2f), 0.45f, 2.3f, 0.9f, true);
            Bags(k, -30.5f, 40f, 8f, 3.2f);
            Rocks(k, -20f, 40.5f, 1f);
            Jagged(k, G(-13.5f, 38.4f), G(-13.2f, 41.8f), 0.45f, 2.2f, 1f, true);
            // south
            Jagged(k, G(-41f, -40.2f), G(-37f, -40.8f), 0.45f, 2.4f, 0.9f, true);
            Bags(k, -28f, -40.2f, -10f, 3.2f);
            Jagged(k, G(-19.5f, -38.2f), G(-18.8f, -41.6f), 0.45f, 2.3f, 1f, true);
            Rocks(k, -11.5f, -39.8f, 0.95f);
            Bags(k, 7f, -40.5f, 82f, 2.8f);
            foreach (var (x, z) in new[] { (-34f, 40f), (-25f, 39f), (-10f, 40f), (-33f, -40f), (-23f, -39f), (-14f, -41f) })
            {
                Rubble(k, G(x, z), 2.4f, 1.2f, 16);
                Heap(k, x + 1f, z + (z > 0f ? 1.8f : -1.8f), 3f, 0.9f, 0.2f, k.R(-15f, 15f));
            }
            // the long line from the south back spawn to the north one over the oil side ran free: a wall of the old pump yard on it
            Jagged(k, G(7.6f, -23.2f), G(11.2f, -24.6f), 0.45f, 2.9f, 2.3f, true);
            // cover on the road before the tank farm
            var q = Quaternion.Euler(0f, 18f, 0f);
            foreach (var (x, z, turn) in new[] { (25.6f, 21.6f, 8f), (27.4f, 21.9f, -12f), (29.0f, 22.6f, 34f) })
            {
                var at = G(x, z, 0f); var r = Quaternion.Euler(0f, turn, 0f);
                k.con.Box(at + Vector3.up * 0.13f, new Vector3(1.6f, 0.3f, 0.62f), r, 0.05f, (int)(x * 9f), 0.09f);
                k.con.Box(at + Vector3.up * 0.62f, new Vector3(1.56f, 0.7f, 0.28f), r, 0.09f, (int)(x * 11f), 0.07f);
                DesertLand.Box(k.home, at + Vector3.up * 0.48f, new Vector3(1.6f, 1f, 0.45f), r, SurfaceType.Concrete);
            }
            Rubble(k, G(27f, 22.4f), 2.6f, 1f, 18);
        }

        private static void Road(Kit k)
        {
            for (int i = 0; i < 90; i++)
            {
                float z = k.R(-95f, 110f), x = i % 2 == 0 ? k.R(22.2f, 23.6f) : k.R(28.6f, 30f);
                // broken lumps of the edge and sand blown across
                k.burnt.Box(G(x, z, 0.04f), new Vector3(k.R(0.2f, 0.8f), 0.07f, k.R(0.2f, 0.7f)), Quaternion.Euler(k.R(-9f, 9f), k.R(0f, 360f), k.R(-9f, 9f)), 0.2f, k.rng.Next(1, 9000));
                if (i % 3 == 0) Heap(k, x, z, k.R(1.2f, 3.2f), k.R(0.4f, 1f), 0.1f, k.R(-30f, 30f));
            }
        }
    }
}
