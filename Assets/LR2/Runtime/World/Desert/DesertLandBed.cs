using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>
    /// The riverbed as a lane: cover every 6 to 10 m (bedded slabs, broken boulders, drain pipes, a washed in car and truck, the fallen
    /// footbridge), rock ledges in the cut banks, stones at their feet and gravel.
    /// </summary>
    public static partial class DesertLandBed
    {
        private sealed class Kit
        {
            public DesertContext c;
            public Transform home;
            public System.Random rng;
            public LandMesh rock = new LandMesh(), dark = new LandMesh(), stones = new LandMesh(), con = new LandMesh(), steel = new LandMesh(),
                rust = new LandMesh(), burnt = new LandMesh(), rubber = new LandMesh(), wood = new LandMesh();
            public float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            public Quaternion Turn(float tilt) => Quaternion.Euler(R(-tilt, tilt), R(0f, 360f), R(-tilt, tilt));
        }

        private static Vector3 At(float z, float off, float up = 0f)
        {
            float x = DesertPlan.WadiX(z) + off;
            return new Vector3(x, DesertPlan.GroundY(x, z) + up, z);
        }

        public static void Build(DesertContext c, Transform home)
        {
            var k = new Kit { c = c, home = home, rng = c.Rng("land bed") };
            Group(k, -41f, 2.4f, 1.0f);
            Car(k, At(-31.5f, 1.7f), 24f, 9f);
            Pipes(k, At(-20.5f, 2.1f), 12f);
            Slabs(k, -12.5f, 2.7f, 24f);
            Group(k, -6.6f, -1.9f, 0.8f);
            Fallen(k, At(9f, 1.5f));
            Footbridge(k, 16f);
            Group(k, 22.6f, -2.1f, 1.0f);
            Slabs(k, 29.8f, 2.3f, -32f);
            Scree(k, At(35.5f, -1.7f), 3.4f, 30, 0.06f, 0.26f);     // the truck here is the game's own (DesertOilWrecks)
            Group(k, 42f, 1.4f, 0.85f);
            Banks(k);
            Cuts(k);
            Outside(k);
            Pebbles(k);

            LR2Later.Do(() => k.rock.Make(c, home, "Bed_Rock", DesertLandMats.Rock(c), true));
            LR2Later.Do(() => k.dark.Make(c, home, "Bed_RockDark", DesertLandMats.Rock(c, true), true));
            LR2Later.Do(() => k.stones.Make(c, home, "Bed_Stones", DesertLandMats.Rock(c, true), false, false));
            LR2Later.Do(() => k.con.Make(c, home, "Bed_Concrete", DesertLandMats.Concrete(c), true));
            LR2Later.Do(() => k.steel.Make(c, home, "Bed_Steel", c.Mat(DesertMat.SteelDark), true));
            LR2Later.Do(() => k.rust.Make(c, home, "Bed_Rust", c.Mat(DesertMat.SteelRust), true));
            LR2Later.Do(() => k.burnt.Make(c, home, "Bed_Burnt", c.Mat(DesertMat.BurntMetal), true));
            LR2Later.Do(() => k.rubber.Make(c, home, "Bed_Rubber", c.Mat(DesertMat.Rubber), true, false));
            LR2Later.Do(() => k.wood.Make(c, home, "Bed_Wood", c.Mat(DesertMat.Timber), true));
        }

        private static void Boulder(Kit k, Vector3 at, Vector3 r, bool dark = false)
        {
            var m = dark ? k.dark : k.rock;
            var turn = k.Turn(18f);
            int seed = k.rng.Next(1, 9000);
            // the collider from the coarse stone (a hull has room for no more), what is seen from the fine one with the same cuts
            var hull = new LandMesh();
            hull.Boulder(at, r, turn, seed, 1);
            float hang = DesertPlan.Hang(hull.V, at, r.y * 0.9f);
            if (hang > 0f) { at.y -= hang; hull = new LandMesh(); hull.Boulder(at, r, turn, seed, 1); }
            hull.Solid(k.c, k.home, (0, 0), SurfaceType.Concrete);
            m.Boulder(at, r, turn, seed, r.x > 0.6f ? 4 : 2);
            // small stones and sand at its foot
            for (int i = 0; i < 7; i++)
            {
                float a = k.R(0f, 6.28f), s = k.R(0.08f, 0.2f);
                float x = at.x + Mathf.Cos(a) * r.x * k.R(0.8f, 1.15f), z = at.z + Mathf.Sin(a) * r.z * k.R(0.8f, 1.15f);
                k.stones.Boulder(new Vector3(x, DesertPlan.GroundY(x, z), z), new Vector3(s * 1.8f, s * 0.6f, s * 1.4f), k.Turn(12f), k.rng.Next(1, 9000), 1);
            }
        }

        /// <summary>The cut faces themselves: thin beds standing a hand out of the slope, clods below them and dead roots from the lip.
        /// Flat on the bank, only seen.</summary>
        private static void Cuts(Kit k)
        {
            foreach (float side in new[] { -1f, 1f })
                for (float z = -47f; z < 48f; z += 1.45f)
                {
                    float zz = z + k.R(-0.4f, 0.4f);
                    if (DesertPlan.RampAt(zz) > 0.12f || (zz > -6.5f && zz < 8.5f)) continue;
                    DesertPlan.Bank(DesertPlan.WadiX(zz) + side, zz, out float foot, out float span, out _);
                    float along = Mathf.Atan(2.5f * 0.055f * Mathf.Cos(zz * 0.055f)) * Mathf.Rad2Deg;
                    for (int i = 0; i < 3; i++)
                    {
                        if (k.rng.NextDouble() < 0.3) continue;
                        float t = i == 0 ? 0.18f : i == 1 ? 0.66f : 0.86f, x = DesertPlan.WadiX(zz) + side * (foot + span * t);
                        float y = DesertPlan.GroundY(x, zz);
                        k.dark.Slab(new Vector3(x + side * 0.22f, y - 0.24f, zz), new Vector3(k.R(0.9f, 1.3f), k.R(0.34f, 0.62f), k.R(1.3f, 2.5f)),
                            Quaternion.Euler(k.R(-5f, 5f), along + k.R(-12f, 12f), side * k.R(-14f, 2f)), k.rng.Next(1, 9000), 3);
                    }
                    Scree(k, new Vector3(DesertPlan.WadiX(zz) + side * (foot - 0.1f), 0f, zz), 0.8f, 4, 0.08f, 0.24f);
                    if (k.rng.NextDouble() < 0.35)
                    {
                        float x = DesertPlan.WadiX(zz) + side * (foot + span * 0.98f);
                        var lip = new Vector3(x, DesertPlan.GroundY(x, zz), zz);
                        var down = new Vector3(DesertPlan.WadiX(zz) + side * (foot + span * 0.45f), DesertPlan.WadiY + 0.5f, zz + k.R(-0.6f, 0.6f));
                        k.wood.Tube(new[] { lip, Vector3.Lerp(lip, down, 0.35f) + new Vector3(-side * 0.25f, 0.2f, k.R(-0.2f, 0.2f)), down }, k.R(0.012f, 0.03f), 4, false);
                    }
                }
        }

        private static void Slab(Kit k, Vector3 foot, Vector3 size, Quaternion q, int layers)
        {
            var mark = k.rock.Mark;
            k.rock.Slab(foot, size, q, k.rng.Next(1, 9000), layers);
            k.rock.Solid(k.c, k.home, mark, SurfaceType.Concrete);
        }

        private static void Scree(Kit k, Vector3 round, float reach, int many, float lo, float hi)
        {
            for (int i = 0; i < many; i++)
            {
                float a = k.R(0f, 6.28f), d = k.R(0.3f, 1f) * reach, s = k.R(lo, hi);
                float x = round.x + Mathf.Cos(a) * d, z = round.z + Mathf.Sin(a) * d;
                k.stones.Boulder(new Vector3(x, DesertPlan.GroundY(x, z) + s * 0.2f, z), new Vector3(s, s * k.R(0.5f, 0.8f), s * k.R(0.8f, 1.3f)), k.Turn(20f), k.rng.Next(1, 9000), 0);
            }
        }

        /// <summary>A leaning block with boulders against it.</summary>
        private static void Group(Kit k, float z, float off, float big)
        {
            var at = At(z, off);
            Slab(k, at + Vector3.down * 0.25f, new Vector3(2.3f, 1.75f, 1.5f) * big, Quaternion.Euler(k.R(-7f, 7f), k.R(0f, 180f), k.R(-12f, 12f)), 4);
            float side = off > 0f ? 1f : -1f;
            Boulder(k, At(z + 1.5f * big, off + side * 0.5f, 0.35f * big), new Vector3(1f, 0.85f, 0.9f) * big, true);
            Boulder(k, At(z - 1.45f * big, off - side * 0.15f, 0.22f * big), new Vector3(0.75f, 0.6f, 0.85f) * big);
            Scree(k, at, 2.6f * big, 22, 0.07f, 0.26f);
        }

        /// <summary>Two great plates that slid off the bank and rest against each other.</summary>
        private static void Slabs(Kit k, float z, float off, float yaw)
        {
            var at = At(z, off);
            Slab(k, at + new Vector3(0.1f, -0.2f, -0.9f), new Vector3(2.0f, 1.5f, 1.9f), Quaternion.Euler(-4f, yaw, 9f), 4);
            Slab(k, at + new Vector3(0.2f, 0.35f, 0.75f), new Vector3(2.6f, 0.6f, 1.9f), Quaternion.Euler(-31f, yaw + 12f, -6f), 2);
            Boulder(k, At(z + 1.7f, off - 0.1f, 0.2f), new Vector3(0.7f, 0.55f, 0.6f), true);
            Scree(k, at, 2.4f, 18, 0.06f, 0.22f);
        }

        /// <summary>Rusted steel culvert pipes with flange rings, dented and torn at the ends, washed about.</summary>
        private static void Pipes(Kit k, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            void Pipe(Vector3 mid, Quaternion turn, float len, float arc)
            {
                const int Sides = 16;
                var mark = k.rust.Mark;
                int n = Mathf.RoundToInt(Sides * arc);
                for (int i = 0; i < n; i++)
                {
                    float a = i * Mathf.PI * 2f / Sides, b = (i + 1) * Mathf.PI * 2f / Sides;
                    // dents and spalled, uneven ends: the same point gets the same offset, so the faces stay joined
                    Vector3 P(float ang, float r, float end)
                    {
                        float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang), dent = (LandNoise.Value(cs * 3f + mid.x, sn * 3f + end * 2f, 151) - 0.5f) * 0.07f;
                        float chip = Mathf.Abs(end) < 0.8f ? 0f : Mathf.Max(0f, LandNoise.Value(cs * 4f + mid.z, sn * 4f + Mathf.Sign(end), 152) - 0.45f) * 0.55f;
                        return mid + turn * new Vector3(cs * (r + dent), sn * (r + dent), (end - Mathf.Sign(end) * chip) * len * 0.5f);
                    }
                    const float Out = 0.66f, In = 0.53f, Lip = 0.74f;
                    k.rust.Quad(P(a, Out, -0.86f), P(b, Out, -0.86f), P(b, Out, 0.86f), P(a, Out, 0.86f));
                    k.rust.Quad(P(a, In, 1f), P(b, In, 1f), P(b, In, -1f), P(a, In, -1f));
                    k.rust.Quad(P(a, Lip, 0.86f), P(b, Lip, 0.86f), P(b, Lip, 1f), P(a, Lip, 1f));
                    k.rust.Quad(P(a, Out, 0.86f), P(b, Out, 0.86f), P(b, Lip, 0.86f), P(a, Lip, 0.86f));
                    k.rust.Quad(P(a, Lip, 1f), P(b, Lip, 1f), P(b, In, 1f), P(a, In, 1f));
                    k.rust.Quad(P(a, In, -1f), P(b, In, -1f), P(b, Out, -0.86f), P(a, Out, -0.86f));
                }
                k.rust.Solid(k.c, k.home, mark, SurfaceType.Concrete, false);
            }
            Pipe(at + new Vector3(0f, 0.55f, 0f), q, 2.4f, 1f);
            Pipe(at + q * new Vector3(1.55f, 0.52f, 0.5f), q * Quaternion.Euler(0f, 7f, 8f), 2.4f, 1f);
            Pipe(at + q * new Vector3(0.75f, 1.72f, 0.1f), q * Quaternion.Euler(3f, -9f, 30f), 2.2f, 1f);
            Pipe(At(at.z + 2.4f, at.x - DesertPlan.WadiX(at.z + 2.4f) - 0.3f, 0.25f), Quaternion.Euler(9f, yaw + 64f, 140f), 1.7f, 0.6f);
            Scree(k, at, 2.6f, 16, 0.06f, 0.2f);
        }

        /// <summary>The broken piece of a culvert wall and what fell with it.</summary>
        private static void Fallen(Kit k, Vector3 at)
        {
            void Lump(Vector3 p, Vector3 size, Quaternion q, float rough)
            {
                var mark = k.con.Mark;
                k.con.Box(p, size, q, rough, k.rng.Next(1, 9000), 0.09f);
                k.con.Solid(k.c, k.home, mark, SurfaceType.Concrete);
                for (int b = 0; b < 4; b++)
                {
                    Vector3 from = p + q * new Vector3(size.x * 0.42f, k.R(-0.3f, 0.3f) * size.y, k.R(-0.4f, 0.4f) * size.z);
                    k.rust.Tube(new[] { from, from + q * new Vector3(0.3f, k.R(-0.05f, 0.2f), k.R(-0.1f, 0.1f)), from + q * new Vector3(0.5f, k.R(0f, 0.5f), k.R(-0.3f, 0.3f)) }, 0.012f, 4, false);
                }
            }
            Lump(at + new Vector3(0f, 0.5f, 0f), new Vector3(2.5f, 1.35f, 0.5f), Quaternion.Euler(9f, 17f, -7f), 0.35f);
            Lump(at + new Vector3(-0.5f, 0.2f, 1.2f), new Vector3(1.6f, 0.45f, 1.2f), Quaternion.Euler(-19f, -30f, 11f), 0.4f);
            Lump(at + new Vector3(0.9f, 0.14f, -1.0f), new Vector3(0.9f, 0.4f, 0.8f), Quaternion.Euler(14f, 52f, -16f), 0.3f);
            Scree(k, at, 2.6f, 30, 0.05f, 0.2f);
        }

        private static bool NearSpawn(float x, float z)
        {
            foreach (var list in new[] { DesertPlan.BackA, DesertPlan.BackB, DesertPlan.Ffa, DesertPlan.TeamA, DesertPlan.TeamB })
                foreach (var p in list)
                    if (Mathf.Abs(p.x - x) < 3.4f && Mathf.Abs(p.z - z) < 4.2f) return true;
            return false;
        }

        /// <summary>Stone ledges standing out of the cut banks, an overhang under the lip and fallen stone at the foot.</summary>
        private static void Banks(Kit k)
        {
            foreach (float side in new[] { -1f, 1f })
                for (float z = -45f; z < 46f; z += 2.7f)
                {
                    float zz = z + k.R(-0.5f, 0.5f);
                    if (DesertPlan.RampAt(zz) > 0.12f || (zz > -6.5f && zz < 8.5f) || Mathf.Abs(zz - 16f) < 2.6f) continue;
                    float cx = DesertPlan.WadiX(zz);
                    if (NearSpawn(cx + side * 5f, zz)) continue;
                    DesertPlan.Bank(cx + side, zz, out float foot, out float span, out _);
                    float along = Mathf.Atan(2.5f * 0.055f * Mathf.Cos(zz * 0.055f)) * Mathf.Rad2Deg;
                    var q = Quaternion.Euler(k.R(-10f, 10f), along + k.R(-19f, 19f), side * k.R(-13f, 9f));
                    // the ledge in the middle of the face
                    float x = cx + side * (foot + span * 0.42f);
                    // two uneven blocks with a cleft between them, not one course like a plank
                    float len = k.R(0.9f, 1.9f), up = DesertPlan.WadiY + k.R(0.2f, 0.75f);
                    Slab(k, new Vector3(x + side * 0.2f, up, zz - 0.55f), new Vector3(k.R(1.1f, 1.6f), k.R(0.45f, 1.15f), len), q, 2 + k.rng.Next(3));
                    Slab(k, new Vector3(x + side * k.R(0.25f, 0.6f), up + k.R(-0.35f, 0.2f), zz - 0.4f + len * 0.5f + k.R(0.2f, 0.5f)), new Vector3(k.R(0.9f, 1.4f), k.R(0.35f, 0.8f), k.R(0.8f, 1.4f)),
                        q * Quaternion.Euler(k.R(-9f, 9f), k.R(-25f, 25f), k.R(-9f, 9f)), 2);
                    // the hard cap under the lip
                    if (k.rng.NextDouble() < 0.72)
                    {
                        x = cx + side * (foot + span * 0.86f);
                        float top = DesertPlan.GroundY(cx + side * (foot + span * 1.05f), zz);
                        Slab(k, new Vector3(x + side * 0.2f, top - 0.55f, zz + k.R(-0.4f, 0.4f)), new Vector3(k.R(1f, 1.35f), k.R(0.44f, 0.62f), k.R(1.6f, 2.8f)), q, 3);
                    }
                    // and what broke off it
                    if (k.rng.NextDouble() < 0.6)
                    {
                        x = cx + side * (foot + 0.15f);
                        float s = k.R(0.22f, 0.5f);
                        Boulder(k, new Vector3(x, DesertPlan.GroundY(x, zz + 1.2f) + s * 0.3f, zz + 1.2f), new Vector3(s, s * 0.7f, s * 1.2f), true);
                    }
                    Scree(k, new Vector3(cx + side * foot, 0f, zz), 1.3f, 5, 0.05f, 0.17f);
                }
        }

        /// <summary>Beyond the field the bed runs on between boulders.</summary>
        private static void Outside(Kit k)
        {
            foreach (float way in new[] { -1f, 1f })
                for (float z = 47f; z < 190f; z += 2.4f + (z - 47f) * 0.035f)
                {
                    float zz = way * z, off = k.R(-6.5f, 6.5f), s = k.R(0.3f, 1.5f);
                    var at = At(zz, off, s * 0.25f);
                    if (at.x > 21f && at.x < 31f) continue;
                    k.dark.Boulder(at, new Vector3(s, s * k.R(0.55f, 0.85f), s * k.R(0.8f, 1.4f)), k.Turn(20f), k.rng.Next(1, 9000), z < 80f ? 1 : 0);
                }
        }

        /// <summary>Loose stones: drifts of them in the bed and against the banks, none large enough to trip over.</summary>
        private static void Pebbles(Kit k)
        {
            for (int heap = 0; heap < 90; heap++)
            {
                float z = k.R(-47f, 47f), off = k.R(-4.4f, 4.4f);
                if (heap % 3 != 0) off = Mathf.Sign(off) * k.R(2.6f, 4.6f);
                var round = At(z, off);
                Scree(k, round, k.R(0.4f, 1.3f), 7, 0.025f, 0.085f);
            }
        }
    }
}
