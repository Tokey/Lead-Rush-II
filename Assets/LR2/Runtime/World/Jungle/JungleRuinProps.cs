using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>What every part of the made things uses: colliders, damage, moss, rubble, sandbags, crates and the small litter of people.</summary>
    internal sealed partial class Ruin
    {
        public readonly JungleContext C;
        public readonly RuinKit K = new RuinKit();
        public Transform Home;
        public System.Random Rng;
        private int _solids;

        public Ruin(JungleContext c) { C = c; Rng = c.Rng("ruin"); }

        public float F(float a, float b) => a + (b - a) * (float)Rng.NextDouble();
        public bool Chance(float p) => Rng.NextDouble() < p;
        public static float Ground(float x, float z) => JunglePlan.GroundY(x, z);
        public static Vector3 On(float x, float z, float up = 0f) => new Vector3(x, JunglePlan.GroundY(x, z) + up, z);
        public static Quaternion Yaw(float deg) => Quaternion.Euler(0f, deg, 0f);

        /// <summary>A collider without a look; what is seen is drawn by the kit.</summary>
        public BoxCollider Solid(string name, Vector3 centre, Vector3 size, Quaternion q, SurfaceType s) =>
            C.Solid(Home, name + "_" + _solids++, centre, size, q, s, null);

        public BoxCollider Solid(string name, Vector3 centre, Vector3 size, SurfaceType s) => Solid(name, centre, size, Quaternion.identity, s);

        /// <summary>A chipped stone or wood block, in the kit's space.</summary>
        public void Block(Vector3 centre, Vector3 size, Quaternion q, float bevel = 0.025f, float chip = 0.18f) => K.Block(centre, q, size, bevel, Rng, chip);

        // ------------------------------------------------------------------------------------------------ wear

        private static void Frame(Vector3 n, out Vector3 u, out Vector3 v)
        {
            u = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
            v = Vector3.Cross(u, n);
        }

        /// <summary>A bullet hole: a dark pit with a ragged pale spall round it, on a face with outward n.</summary>
        public void Pock(Vector3 at, Vector3 n, float r, RM spall = RM.Stone)
        {
            Frame(n, out var u, out var v);
            const int S = 7;
            var outer = new Vector3[S]; var inner = new Vector3[S];
            for (int i = 0; i < S; i++)
            {
                float a = i * Mathf.PI * 2f / S + F(-0.25f, 0.25f);
                Vector3 d = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                outer[i] = at + d * (r * F(1.2f, 2.6f)) + n * 0.02f;
                inner[i] = at + d * (r * F(0.6f, 1f)) + n * 0.027f;
            }
            K.Use(spall, true);
            for (int i = 0; i < S; i++) K.Quad(outer[i], outer[(i + 1) % S], inner[(i + 1) % S], inner[i], n);
            K.Use(RM.Black, true);
            for (int i = 0; i < S; i++) K.Tri(inner[i], inner[(i + 1) % S], at + n * 0.028f, n);
        }

        /// <summary>A burst of bullet holes over a patch of a face.</summary>
        public void Burst(Vector3 at, Vector3 n, float spread, int count, RM spall = RM.Stone)
        {
            Frame(n, out var u, out var v);
            for (int i = 0; i < count; i++) Pock(at + u * F(-spread, spread) + v * F(-spread * 0.5f, spread * 0.5f), n, F(0.012f, 0.032f), spall);
        }

        /// <summary>A ragged pad of moss lying on a face.</summary>
        public void Moss(Vector3 at, Vector3 n, float rx, float ry)
        {
            Frame(n, out var u, out var v);
            const int S = 8;
            var rim = new Vector3[S]; var mid = new Vector3[S];
            for (int i = 0; i < S; i++)
            {
                float a = i * Mathf.PI * 2f / S;
                Vector3 d = u * (Mathf.Cos(a) * rx) + v * (Mathf.Sin(a) * ry);
                float k = F(0.55f, 1.25f);
                rim[i] = at + d * k + n * 0.008f;
                mid[i] = at + d * (k * 0.55f) + n * F(0.025f, 0.055f);
            }
            K.Use(RM.Moss, true);
            Vector3 top = at + n * F(0.03f, 0.06f);
            for (int i = 0; i < S; i++)
            {
                int j = (i + 1) % S;
                K.Quad(rim[i], rim[j], mid[j], mid[i], n);
                K.Tri(mid[i], mid[j], top, n);
            }
        }

        /// <summary>Broken stones lying in a heap (no colliders: all under knee height).</summary>
        public void Rubble(Vector3 at, float radius, int count, float big = 0.34f, RM m = RM.Stone)
        {
            K.Use(m, true);
            for (int i = 0; i < count; i++)
            {
                float a = F(0f, 6.28f), d = radius * Mathf.Sqrt((float)Rng.NextDouble());
                float s = F(0.08f, big) * (1f - 0.4f * d / radius);
                float x = at.x + Mathf.Cos(a) * d, z = at.z + Mathf.Sin(a) * d;
                float y = Mathf.Abs(at.y - Ground(at.x, at.z)) < 0.5f ? Ground(x, z) : at.y;
                Block(new Vector3(x, y + s * 0.18f, z), new Vector3(s * F(0.8f, 1.6f), s * F(0.5f, 0.9f), s * F(0.8f, 1.3f)),
                    Quaternion.Euler(F(-25f, 25f), F(0f, 360f), F(-25f, 25f)), s * 0.14f, 0.5f);
            }
        }

        // ------------------------------------------------------------------------------------------------ soldiers' things

        /// <summary>One filled sack: a squashed rounded pillow, lying along q's x.</summary>
        public void Sack(Vector3 at, Quaternion q, float len, float high, float wide)
        {
            float sag = F(-0.012f, 0.012f), twist = F(-0.04f, 0.04f);
            K.Sheet((u, w) =>
            {
                float a = u * Mathf.PI * 2f, b = (w - 0.5f) * Mathf.PI;
                float cb = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(b)), 0.3f), sb = Mathf.Sign(Mathf.Sin(b)) * Mathf.Pow(Mathf.Abs(Mathf.Sin(b)), 0.4f);
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                float x = sb * len * 0.5f;
                float y = Mathf.Sign(sa) * Mathf.Pow(Mathf.Abs(sa), 0.55f) * high * 0.5f * cb;
                float z = Mathf.Sign(ca) * Mathf.Pow(Mathf.Abs(ca), 0.5f) * wide * 0.5f * cb * (1f - 0.12f * sb * sb);
                return at + q * new Vector3(x, y + sag * Mathf.Sin(x * 9f) + twist * x * z, z);
            }, 7, 5, 0f, null, true);
        }

        /// <summary>A wall of laid sacks, straight or bent round (bend: metres the ends come back), with one box collider per third.</summary>
        public void Sandbags(Vector3 centre, float yaw, float length, int rows, float bend = 0f)
        {
            var q = Yaw(yaw);
            K.World();
            int parts = bend == 0f ? 1 : 3;
            float Z(float x) => -bend * Mathf.Pow(x / (length * 0.5f), 2f);
            float high = rows * 0.2f + 0.04f;
            for (int p = 0; p < parts; p++)
            {
                float x0 = -length * 0.5f + length * p / parts, x1 = x0 + length / parts;
                Vector3 a = centre + q * new Vector3(x0, 0f, Z(x0)), b = centre + q * new Vector3(x1, 0f, Z(x1));
                Vector3 d = b - a;
                Solid("Sandbags", (a + b) * 0.5f + Vector3.up * (high * 0.5f - 0.06f), new Vector3(d.magnitude, high + 0.12f, 0.46f),
                    Quaternion.LookRotation(Vector3.Cross(d.normalized, Vector3.up), Vector3.up), SurfaceType.Fabric);
            }
            K.Use(RM.Canvas);
            for (int r = 0; r < rows; r++)
            {
                float x = -length * 0.5f + (r % 2 == 0 ? 0f : 0.14f);
                while (x < length * 0.5f - 0.25f)
                {
                    float len = Mathf.Min(F(0.52f, 0.66f), length * 0.5f - x);
                    float mx = x + len * 0.5f;
                    float turn = -Mathf.Atan2(Z(mx + 0.1f) - Z(mx - 0.1f), 0.2f) * Mathf.Rad2Deg;
                    Sack(centre + q * new Vector3(mx, 0.09f + r * 0.19f + F(-0.012f, 0.012f), Z(mx) + F(-0.035f, 0.035f)),
                        q * Quaternion.Euler(F(-4f, 4f), turn + F(-11f, 11f), F(-5f, 5f)), len + 0.03f, F(0.215f, 0.25f), F(0.35f, 0.45f));
                    x += len;
                }
            }
        }

        /// <summary>A plank crate with corner battens, nails and rope handles; collider fits.</summary>
        public void Crate(Vector3 foot, float yaw, Vector3 s, bool solid = true, bool olive = false)
        {
            var q = Yaw(yaw);
            K.World();
            Vector3 mid = foot + Vector3.up * (s.y * 0.5f - 0.03f);
            if (solid) Solid("Crate", mid, s, q, SurfaceType.Wood);
            K.Use(olive ? RM.Olive : RM.Wood);
            Vector3 P(float x, float y, float z) => mid + q * new Vector3(x, y, z);
            Vector3 h = s * 0.5f;
            int boards = Mathf.Max(3, Mathf.RoundToInt(s.y / 0.17f));
            float bh = s.y / boards;
            for (int i = 0; i < boards; i++)
            {
                float y = -h.y + bh * (i + 0.5f);
                Block(P(0f, y, h.z - 0.025f), new Vector3(s.x - 0.02f, bh - 0.012f, 0.03f), q, 0.005f, 0.05f);
                Block(P(0f, y, -h.z + 0.025f), new Vector3(s.x - 0.02f, bh - 0.012f, 0.03f), q, 0.005f, 0.05f);
                Block(P(h.x - 0.025f, y, 0f), new Vector3(0.03f, bh - 0.012f, s.z - 0.05f), q, 0.005f, 0.05f);
                Block(P(-h.x + 0.025f, y, 0f), new Vector3(0.03f, bh - 0.012f, s.z - 0.05f), q, 0.005f, 0.05f);
            }
            for (int i = 0; i < 5; i++)
                Block(P((i - 2) * (s.x / 5f), h.y - 0.02f, 0f), new Vector3(s.x / 5f - 0.012f, 0.035f, s.z - 0.02f), q * Yaw(F(-0.6f, 0.6f)), 0.006f, 0.08f);
            K.Use(RM.WoodDark);
            foreach (float x in new[] { -h.x + 0.05f, h.x - 0.05f })
                foreach (float z in new[] { -h.z, h.z })
                {
                    Block(P(x, 0f, z), new Vector3(0.09f, s.y, 0.035f), q, 0.008f, 0.1f);
                    K.Use(RM.Iron, true);
                    K.Rivet(P(x, h.y - 0.07f, z + Mathf.Sign(z) * 0.018f), q * new Vector3(0f, 0f, Mathf.Sign(z)), 0.012f);
                    K.Rivet(P(x, -h.y + 0.07f, z + Mathf.Sign(z) * 0.018f), q * new Vector3(0f, 0f, Mathf.Sign(z)), 0.012f);
                    K.Use(RM.WoodDark);
                }
            K.Use(RM.Canvas, true);
            foreach (float x in new[] { -h.x - 0.01f, h.x + 0.01f })
                K.Tube(new[] { P(x, 0.08f, -0.14f), P(x + Mathf.Sign(x) * 0.05f, -0.02f, -0.07f), P(x + Mathf.Sign(x) * 0.05f, -0.02f, 0.07f), P(x, 0.08f, 0.14f) }, 0.012f, 0.012f, 4, false);
        }

        /// <summary>A steel fuel drum with rolled hoops, lids and bung, standing at the kit's origin.</summary>
        public void DrumShape(Vector3 foot, Vector3 axis, float r, float h, RM body)
        {
            K.Use(body);
            axis.Normalize();
            var path = new List<Vector3> { foot, foot + axis * h };
            K.Tube(path, r, r, 16, false);
            K.Tube(new[] { foot + axis * 0.03f, foot + axis * 0.04f }, r * 0.97f, r * 0.97f, 16, true);
            K.Tube(new[] { foot + axis * (h - 0.04f), foot + axis * (h - 0.03f) }, r * 0.97f, r * 0.97f, 16, true);
            foreach (float u in new[] { 0.012f, 0.32f, 0.68f, 0.988f })
                K.Tube(new[] { foot + axis * (h * u - 0.016f), foot + axis * (h * u), foot + axis * (h * u + 0.016f) }, r + 0.016f, r + 0.016f, 16, false);
            Frame(axis, out var side, out _);
            K.Use(RM.Iron, true);
            K.Rod(foot + axis * (h - 0.035f) + side * (r * 0.6f), foot + axis * (h - 0.005f) + side * (r * 0.6f), 0.035f, 8);
        }

        public void Jerrycan(Vector3 foot, float yaw, bool down = false)
        {
            var q = Yaw(yaw) * (down ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.identity);
            if (down) foot += Vector3.up * 0.09f - q * new Vector3(0f, 0.2f, 0f);
            K.World();
            K.Use(RM.Olive, true);
            Vector3 P(float x, float y, float z) => foot + q * new Vector3(x, y, z);
            Block(P(0f, 0.2f, 0f), new Vector3(0.17f, 0.4f, 0.34f), q, 0.03f, 0f);
            foreach (float x in new[] { -0.087f, 0.087f })
            {
                K.Beam(P(x, 0.08f, -0.12f), P(x, 0.34f, 0.12f), 0.01f, 0.02f);
                K.Beam(P(x, 0.34f, -0.12f), P(x, 0.08f, 0.12f), 0.01f, 0.02f);
            }
            foreach (float z in new[] { -0.06f, 0f, 0.06f }) K.Rod(P(z * 0.5f, 0.39f, z - 0.03f), P(z * 0.5f, 0.45f, z - 0.03f), 0.008f, 4, false);
            K.Rod(P(0f, 0.45f, -0.11f), P(0f, 0.45f, 0.05f), 0.014f, 5);
            K.Rod(P(0f, 0.39f, 0.11f), P(0f, 0.45f, 0.14f), 0.028f, 7);
        }

        public void AmmoTin(Vector3 foot, float yaw, bool open = false)
        {
            var q = Yaw(yaw);
            K.World();
            K.Use(Chance(0.35f) ? RM.Rust : RM.Olive, true);
            Vector3 P(float x, float y, float z) => foot + q * new Vector3(x, y, z);
            Block(P(0f, 0.09f, 0f), new Vector3(0.28f, 0.18f, 0.15f), q, 0.012f, 0f);
            var lid = open ? q * Quaternion.Euler(-115f, 0f, 0f) : q;
            Vector3 hinge = P(0f, 0.185f, -0.075f);
            Block(hinge + lid * new Vector3(0f, 0.012f, 0.075f), new Vector3(0.29f, 0.028f, 0.158f), lid, 0.006f, 0f);
            K.Use(RM.Iron, true);
            K.Rod(P(-0.07f, 0.21f, 0f), P(0.07f, 0.21f, 0f), 0.007f, 4);
            K.Box(P(0.145f, 0.13f, 0f), new Vector3(0.012f, 0.08f, 0.04f), q);
            if (!open) return;
            K.Use(RM.Rust, true);
            for (int i = 0; i < 9; i++) K.Rod(P(-0.1f + i * 0.025f, 0.17f, -0.05f), P(-0.1f + i * 0.025f, 0.2f, 0.04f), 0.008f, 4);
        }

        /// <summary>Spent brass, tins, paper and bits of plank strewn where people sat.</summary>
        public void Litter(Vector3 at, float radius, int count)
        {
            K.World();
            for (int i = 0; i < count; i++)
            {
                float a = F(0f, 6.28f), d = radius * Mathf.Sqrt((float)Rng.NextDouble());
                float x = at.x + Mathf.Cos(a) * d, z = at.z + Mathf.Sin(a) * d;
                var p = new Vector3(x, Mathf.Abs(at.y - Ground(at.x, at.z)) < 0.4f ? Ground(x, z) : at.y, z);
                var q = Yaw(F(0f, 360f));
                switch (Rng.Next(5))
                {
                    case 0:
                        K.Use(RM.Alloy, true);
                        Vector3 dir = q * Vector3.forward * 0.055f;
                        K.Rod(p + Vector3.up * 0.033f - dir, p + Vector3.up * 0.033f + dir, 0.033f, 8);
                        break;
                    case 1:
                        K.Use(RM.Paper, true);
                        float wx = F(0.08f, 0.15f), wz = F(0.11f, 0.2f), lift = F(0.005f, 0.05f);
                        K.Sheet((u, v) => p + q * new Vector3((u - 0.5f) * wx, 0.012f + lift * u * u + 0.008f * Mathf.Sin(v * 7f), (v - 0.5f) * wz), 3, 3, 0.002f);
                        break;
                    case 2:
                        K.Use(RM.Rust, true);
                        for (int k = 0; k < 4; k++)
                        {
                            Vector3 o = p + new Vector3(F(-0.15f, 0.15f), 0.008f, F(-0.15f, 0.15f)), l = Yaw(F(0f, 360f)) * Vector3.forward * 0.025f;
                            K.Rod(o - l, o + l, 0.007f, 4);
                        }
                        break;
                    case 3:
                        K.Use(RM.WoodDark, true);
                        Block(p + Vector3.up * 0.02f, new Vector3(F(0.05f, 0.12f), 0.035f, F(0.3f, 0.9f)), q, 0.008f, 0.4f);
                        break;
                    default:
                        if (Chance(0.06f)) { AmmoTin(p, F(0f, 360f), Chance(0.4f)); break; }
                        K.Use(RM.Canvas, true);
                        var coil = new Vector3[18];
                        for (int k = 0; k < coil.Length; k++)
                        {
                            float t = k * 0.75f, rr = 0.09f + k * 0.006f;
                            coil[k] = p + new Vector3(Mathf.Cos(t) * rr, 0.015f + (k % 3) * 0.008f, Mathf.Sin(t) * rr);
                        }
                        K.Tube(coil, 0.011f, 0.011f, 4, false);
                        break;
                }
            }
        }

        /// <summary>A storm lantern: iron cap and cage round a glowing glass.</summary>
        public void Lantern(Vector3 foot)
        {
            K.World();
            K.Use(RM.Iron, true);
            K.Rod(foot, foot + Vector3.up * 0.06f, 0.07f, 8);
            K.Tube(new[] { foot + Vector3.up * 0.2f, foot + Vector3.up * 0.27f }, 0.075f, 0.02f, 8, true);
            for (int i = 0; i < 4; i++)
            {
                Vector3 o = Yaw(i * 90f) * Vector3.forward * 0.058f;
                K.Rod(foot + o + Vector3.up * 0.06f, foot + o + Vector3.up * 0.21f, 0.005f, 4, false);
            }
            K.Cable(foot + new Vector3(-0.06f, 0.25f, 0f), foot + new Vector3(0.06f, 0.25f, 0f), -0.09f, 0.004f, 6);
            K.Use(RM.Lamp, true);
            K.Rod(foot + Vector3.up * 0.06f, foot + Vector3.up * 0.19f, 0.038f, 8);
        }
    }
}
