using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>
    /// Stand-ins of lane A0 so that everybody sees the space from the first minute: the storeys above the play area, the ring along the four
    /// street ends and round the blocks, and the avenue and the street running on. Grey boxes with setbacks, visual only. Lane B removes this file.
    /// </summary>
    internal static class CityGrey
    {
        public static void Build(CityContext c)
        {
            var rnd = c.Rng("grey");
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            CityMat[] skins = { CityMat.Brick, CityMat.Limestone, CityMat.BrickDark, CityMat.Brownstone, CityMat.WindowFar, CityMat.Concrete };

            void Tower(float x0, float z0, float x1, float z1, float from, float top, CityMat m)
            {
                // 1916 to 1960: straight up to the terrace at about 32 m, then steps
                float y = from, w = x1 - x0, d = z1 - z0, cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
                float next = Mathf.Min(top, Mathf.Max(from + 8f, 32f));
                for (int k = 0; k < 9 && y < top; k++)
                {
                    Vector3 at = new Vector3(cx, (y + next) * 0.5f, cz), size = new Vector3(w, next - y, d);
                    c.Draw(m, CityMeshes.Box(size, at), Matrix4x4.Translate(at));
                    y = next;
                    next = top - y < 14f ? top : y + Mathf.Max(8f, (top - y) * 0.4f);
                    w = Mathf.Max(9f, w * 0.84f);
                    d = Mathf.Max(9f, d * 0.84f);
                }
            }

            void Block(string name, float from, float top, CityMat m)
            {
                var f = CityPlan.Block(name);
                Tower(f.x0, f.z0, f.x1, f.z1, from, top, m);
            }
            Block("C1", CityPlan.Roof3, 42f, CityMat.Brick);
            Block("C2", CityPlan.Roof3, 37f, CityMat.Limestone);
            Block("B1", CityPlan.Floor3, 27f, CityMat.BrickDark);
            Block("B2", CityPlan.Floor3, 31f, CityMat.Brownstone);
            var t = CityPlan.Block("T");
            foreach (var (y0, y1, less) in new[] { (CityPlan.Floor3, 60f, 0f), (60f, 105f, 1.2f) })      // its top above 105 m is lane D's: it falls
            {
                Vector3 at = new Vector3((t.x0 + t.x1) * 0.5f, (y0 + y1) * 0.5f, (t.z0 + t.z1) * 0.5f), size = new Vector3(t.Size.x - 2f * less, y1 - y0, t.Size.y - 2f * less);
                c.Draw(CityMat.WindowFar, CityMeshes.Box(size, at), Matrix4x4.Translate(at));
            }

            // lots with their fronts on the house lines, along the avenue (both ways) and the street, then the blocks behind
            float X = CityPlan.HalfX + 0.6f, Z = CityPlan.HalfZ + 0.6f, A = CityPlan.AvenueFront, S = CityPlan.StreetFront;
            int n = 0;
            CityMat Skin() => skins[n++ % skins.Length];
            for (int ns = -1; ns <= 1; ns += 2)
                for (int ew = -1; ew <= 1; ew += 2)
                {
                    for (float z = Z; z < 190f;)
                    {
                        float w = R(16f, 30f), deep = R(22f, 30f);
                        Tower(ew > 0 ? A : -A - deep, ns > 0 ? z : -z - w, ew > 0 ? A + deep : -A, ns > 0 ? z + w : -z, 0f, R(38f, 135f), Skin());
                        z += w + (n % 4 == 3 ? 18f : 0.2f);
                    }
                    for (float x = X; x < 190f;)
                    {
                        float w = R(14f, 26f), deep = R(20f, 26f);
                        Tower(ew > 0 ? x : -x - w, ns > 0 ? S : -S - deep, ew > 0 ? x + w : -x, ns > 0 ? S + deep : -S, 0f, R(24f, 95f), Skin());
                        x += w + (n % 5 == 4 ? 20f : 0.2f);
                    }
                }
            foreach (var (x0, z0, x1, z1) in new[] { (45f, 36f, 70f, 60f), (45f, -60f, 70f, -36f), (-70f, 36f, -45f, 60f), (-70f, -60f, -45f, -36f) })
                Tower(x0, z0, x1, z1, 0f, R(45f, 110f), Skin());

            // the avenue and the street run on, and the ground between the houses
            void Flat(float x0, float z0, float x1, float z1, float y, CityMat m)
            {
                Vector3 at = new Vector3((x0 + x1) * 0.5f, y - 0.5f, (z0 + z1) * 0.5f), size = new Vector3(x1 - x0, 1f, z1 - z0);
                c.Draw(m, CityMeshes.Box(size, at), Matrix4x4.Translate(at));
            }
            Flat(-9f, 66f, 9f, 420f, 0f, CityMat.Asphalt); Flat(-9f, -420f, 9f, -66f, 0f, CityMat.Asphalt);
            Flat(62f, -5f, 420f, 5f, 0f, CityMat.Asphalt); Flat(-420f, -5f, -62f, 5f, 0f, CityMat.Asphalt);
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                {
                    float xa = sx > 0 ? 9f : -420f, xb = sx > 0 ? 420f : -9f;
                    Flat(xa, sz > 0 ? 66f : -420f, xb, sz > 0 ? 420f : -66f, 0.15f, CityMat.Sidewalk);
                    Flat(sx > 0 ? 62f : -420f, sz > 0 ? 5f : -66f, sx > 0 ? 420f : -62f, sz > 0 ? 66f : -5f, 0.15f, CityMat.Sidewalk);
                }

            // the far city, 190 to 480 m
            for (int i = 0; i < 260; i++)
            {
                float a = R(0f, Mathf.PI * 2f), r = R(200f, 480f), x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r, w = R(18f, 42f), d = R(18f, 42f);
                float gapX = Mathf.Abs(x) - w * 0.5f, gapZ = Mathf.Abs(z) - d * 0.5f, h = R(20f, 60f) + Mathf.Pow((float)rnd.NextDouble(), 3f) * 200f;
                if (gapX < 16f || gapZ < 10f) continue;
                Vector3 at = new Vector3(x, h * 0.5f, z);
                c.Draw(CityMat.WindowFar, CityMeshes.Box(new Vector3(w, h, d), at), Matrix4x4.Translate(at), true);
            }
        }
    }
}
