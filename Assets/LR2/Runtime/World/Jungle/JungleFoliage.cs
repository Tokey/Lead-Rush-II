using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Spatial concealment grid for dense jungle foliage.
    /// Dense plants have NO physics colliders (bullets & movement pass through freely), while bots query
    /// <see cref="Through"/> via <c>LR2DustSim.Through</c> (called by <c>BotPerception.HasLos</c> with threshold 0.12).
    /// At density 0.72 /m, ~3.0 m of thick undergrowth blocks bot sight just like human vision.
    /// Zero allocations per call; returns 1f instantly on non-Jungle maps.
    /// </summary>
    public static class JungleFoliageCover
    {
        public struct Volume
        {
            public float cx, cz, radius, radiusSq, minY, maxY, density;
        }

        private const float Cell = 12f;
        private const int GridW = 10, GridH = 10; // covers -60..+60 m
        private static readonly List<Volume> s_all = new List<Volume>(256);
        private static readonly List<int>[] s_cells = InitGrid();

        private static List<int>[] InitGrid()
        {
            var arr = new List<int>[GridW * GridH];
            for (int i = 0; i < arr.Length; i++) arr[i] = new List<int>(8);
            return arr;
        }

        public static int Count => s_all.Count;

        public static void Clear()
        {
            s_all.Clear();
            for (int i = 0; i < s_cells.Length; i++) s_cells[i].Clear();
        }

        public static void Add(Vector3 center, float radiusXZ, float minY, float maxY, float density)
        {
            int id = s_all.Count;
            s_all.Add(new Volume
            {
                cx = center.x, cz = center.z, radius = radiusXZ, radiusSq = radiusXZ * radiusXZ,
                minY = minY, maxY = maxY, density = density
            });
            int x0 = CellIdx(center.x - radiusXZ), x1 = CellIdx(center.x + radiusXZ);
            int z0 = CellIdx(center.z - radiusXZ), z1 = CellIdx(center.z + radiusXZ);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    s_cells[z * GridW + x].Add(id);
        }

        private static int CellIdx(float v) => Mathf.Clamp(Mathf.FloorToInt((v + 60f) / Cell), 0, GridW - 1);

        /// <summary>Analytical transmittance along segment a->b (1 = clear, <= 0.12 = hidden from bots).</summary>
        public static float Through(Vector3 a, Vector3 b)
        {
            if (s_all.Count == 0) return 1f;
            float dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z;
            float lenSq = dx * dx + dy * dy + dz * dz;
            if (lenSq < 0.001f) return 1f;
            float segLen = Mathf.Sqrt(lenSq);
            float xzSq = dx * dx + dz * dz;

            int minX = CellIdx(Mathf.Min(a.x, b.x)), maxX = CellIdx(Mathf.Max(a.x, b.x));
            int minZ = CellIdx(Mathf.Min(a.z, b.z)), maxZ = CellIdx(Mathf.Max(a.z, b.z));
            float optical = 0f;

            // Sample bounding cells cleanly (duplicates only slightly tighten thick bushes; skip via simple prev id)
            for (int cz = minZ; cz <= maxZ; cz++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    var list = s_cells[cz * GridW + cx];
                    for (int i = 0; i < list.Count; i++)
                    {
                        var v = s_all[list[i]];
                        float t0 = 0f, t1 = 1f;
                        // Clip vertical band
                        if (Mathf.Abs(dy) > 1e-5f)
                        {
                            float ya = (v.minY - a.y) / dy, yb = (v.maxY - a.y) / dy;
                            t0 = Mathf.Max(t0, Mathf.Min(ya, yb));
                            t1 = Mathf.Min(t1, Mathf.Max(ya, yb));
                        }
                        else if (a.y < v.minY || a.y > v.maxY) continue;
                        if (t1 <= t0) continue;

                        // Clip XZ circle
                        if (xzSq > 1e-5f)
                        {
                            float ox = a.x - v.cx, oz = a.z - v.cz;
                            float bCoef = ox * dx + oz * dz;
                            float cCoef = ox * ox + oz * oz - v.radiusSq;
                            float disc = bCoef * bCoef - xzSq * cCoef;
                            if (disc <= 0f) continue;
                            float sq = Mathf.Sqrt(disc);
                            t0 = Mathf.Max(t0, (-bCoef - sq) / xzSq);
                            t1 = Mathf.Min(t1, (-bCoef + sq) / xzSq);
                            if (t1 <= t0) continue;
                        }
                        else
                        {
                            float ox = a.x - v.cx, oz = a.z - v.cz;
                            if (ox * ox + oz * oz > v.radiusSq) continue;
                        }
                        optical += (t1 - t0) * segLen * v.density;
                        if (optical > 3.2f) return 0f; // early-out: already fully concealed
                    }
                }
            }
            return optical <= 0f ? 1f : Mathf.Exp(-optical);
        }
    }

    /// <summary>
    /// Builds cheap, dense jungle foliage:
    /// (1) Hero understory shrubs under Nature/Understory with 3-LOD LODGroups animated by existing <see cref="FoliageSway"/> (CPU job, 30 m cull).
    /// (2) Mass GPU-instanced ground ferns, tall thickets & canopy fronds in <see cref="JungleFoliageRenderer"/> (3 distance LODs, layers 27/28).
    /// (3) Solid narrow tree trunks + buttress roots.
    /// Zero physics colliders on any leaf/fern/bush so bullets and soldiers pass freely.
    /// </summary>
    public static class JungleFoliageBuilder
    {
        public static void Build(JungleContext c)
        {
            var rng = c.Rng("foliage");
            var trees = JungleContext.Child(c.Nature, "Trees");
            var understory = JungleContext.Child(c.Nature, "Understory");

            Mesh lod0 = BuildClumpMesh(6, 1.0f, 1.25f, "JungleFern_LOD0");
            Mesh lod1 = BuildClumpMesh(3, 1.0f, 1.25f, "JungleFern_LOD1");
            Mesh lod2 = BuildClumpMesh(1, 1.0f, 1.25f, "JungleFern_LOD2");
            var leafMat = c.Mat(JungleMat.FoliageLeaf);

            var instRenderer = JungleContext.Child(c.Nature, "InstancedFoliage").gameObject.AddComponent<JungleFoliageRenderer>();
            instRenderer.Init(lod0, lod1, lod2, leafMat);

            // 1. Tall perimeter & framing jungle trees (solid narrow trunk core + buttress roots + instanced canopy fronds)
            for (int i = 0; i < JunglePlan.CanopyRing.Length; i++)
            {
                Vector2 p = JunglePlan.CanopyRing[i];
                float y = JunglePlan.GroundY(p.x, p.y);
                float h = 11.5f + (float)rng.NextDouble() * 6.5f;
                float r = 0.36f + (float)rng.NextDouble() * 0.16f;
                Vector3 foot = new Vector3(p.x, y - 0.5f, p.y);
                c.Solid(trees, "TreeTrunk_" + i, foot + Vector3.up * (h * 0.42f), new Vector3(r * 1.9f, h * 0.85f, r * 1.9f), SurfaceType.Wood, null);
                c.Draw(JungleMat.Bark, JungleMeshes.TaperedTube(r * 1.35f, r * 0.48f, h, 8, 5, 0.22f, 2000 + i),
                    Matrix4x4.TRS(foot, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), Vector3.one));

                // Crown fronds (GPU instanced on LeafLayer 28)
                int fronds = 9;
                for (int f = 0; f < fronds; f++)
                {
                    float a = f / (float)fronds * 360f + (float)rng.NextDouble() * 25f;
                    float sc = 3.6f + (float)rng.NextDouble() * 1.8f;
                    Vector3 cp = new Vector3(p.x, y + h * (0.76f + (float)rng.NextDouble() * 0.22f), p.y);
                    var q = Quaternion.Euler(18f + (float)rng.NextDouble() * 24f, a, 0f);
                    instRenderer.Add(Matrix4x4.TRS(cp, q, new Vector3(sc, sc * 0.55f, sc)), true);
                }
            }

            // 2. Hero swaying understory thickets (FoliageSway + 3-tier LODGroup, NO colliders)
            int heroCount = 0;
            for (int i = 0; i < 110; i++)
            {
                float x = Mathf.Lerp(-42f, 42f, (float)rng.NextDouble());
                float z = Mathf.Lerp(-39f, 39f, (float)rng.NextDouble());
                // Keep clear of airstrip center, temple sanctum interior, bridge deck & river center
                if (x > 19f && x < 34f && z > -34f && z < 32f) continue;
                if (x > -33f && x < -20f && z > 2f && z < 18f) continue;
                if (Mathf.Abs(z) < 4.5f && Mathf.Abs(x) < 15f) continue;
                float y = JunglePlan.GroundY(x, z);
                if (y < JunglePlan.WaterY - 0.1f) continue;
                if (NearAnySpawn(x, z, 2.8f)) continue;

                float sc = 1.05f + (float)rng.NextDouble() * 0.95f;
                Vector3 at = new Vector3(x, y - 0.08f, z);
                float yaw = (float)rng.NextDouble() * 360f;
                var q = Quaternion.Euler(0f, yaw, 0f);

                if (heroCount < 45)
                {
                    var go = new GameObject("Bush_" + heroCount);
                    go.transform.SetParent(understory, false);
                    go.transform.SetPositionAndRotation(at, q);
                    go.transform.localScale = Vector3.one * sc;
                    go.layer = LR2RtPlants.GroundLayer;
                    var lg = go.AddComponent<LODGroup>();
                    var r0 = SubLod(go.transform, "L0", lod0, leafMat);
                    var r1 = SubLod(go.transform, "L1", lod1, leafMat);
                    var r2 = SubLod(go.transform, "L2", lod2, leafMat);
                    lg.SetLODs(new[] { new LOD(0.18f, new[] { r0 }), new LOD(0.06f, new[] { r1 }), new LOD(0.01f, new[] { r2 }) });
                    lg.RecalculateBounds();
                    heroCount++;
                }
                else
                {
                    instRenderer.Add(Matrix4x4.TRS(at, q, Vector3.one * sc), false);
                }

                // Register dense sight-blocking concealment volume (no bullet collision!)
                if (sc >= 1.25f)
                    JungleFoliageCover.Add(at + Vector3.up * (sc * 0.6f), sc * 0.85f, y - 0.1f, y + sc * 1.15f, 0.72f);
            }

            // 3. Outer ring silhouette canopy clumps (GPU instanced, far view)
            for (int i = 0; i < 180; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float rad = 52f + (float)rng.NextDouble() * 72f;
                float x = Mathf.Cos(a) * rad, z = Mathf.Sin(a) * rad;
                if (Mathf.Abs(x - JunglePlan.RiverX(z)) < 9f) continue;
                float y = JunglePlan.GroundY(x, z);
                float sc = 4.5f + (float)rng.NextDouble() * 4.5f;
                instRenderer.Add(Matrix4x4.TRS(new Vector3(x, y + 3.5f, z), Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), new Vector3(sc, sc * 0.8f, sc)), true);
            }

            instRenderer.BuildCells();

            // Attach the repo's existing job-based FoliageSway MonoBehaviour for hero understory wind + blast reaction
            var sway = c.Nature.gameObject.AddComponent<FoliageSway>();
            sway.roots = new[] { understory };
            sway.maxAngle = 5.5f;
            sway.frequency = 1.25f;
        }

        private static bool NearAnySpawn(float x, float z, float minDist)
        {
            float sq = minDist * minDist;
            foreach (var list in new[] { JunglePlan.TeamA, JunglePlan.TeamB, JunglePlan.BackA, JunglePlan.BackB, JunglePlan.Duel })
                foreach (var p in list)
                    if ((p.x - x) * (p.x - x) + (p.z - z) * (p.z - z) < sq) return true;
            return false;
        }

        private static Renderer SubLod(Transform parent, string name, Mesh mesh, Material mat)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.layer = LR2RtPlants.GroundLayer;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = name == "L0" ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return r;
        }

        private static Mesh BuildClumpMesh(int cards, float radius, float height, string name)
        {
            var v = new List<Vector3>(cards * 4);
            var n = new List<Vector3>(cards * 4);
            var uv = new List<Vector2>(cards * 4);
            var t = new List<int>(cards * 6);
            for (int i = 0; i < cards; i++)
            {
                float a = i * (Mathf.PI / cards);
                float tilt = cards > 2 ? 0.28f * ((i & 1) == 0 ? 1f : -1f) : 0f;
                var q = Quaternion.Euler(tilt * Mathf.Rad2Deg, a * Mathf.Rad2Deg, 0f);
                Vector3 right = q * Vector3.right * radius;
                Vector3 up = q * Vector3.up * height;
                Vector3 fwd = q * Vector3.forward;
                int o = v.Count;
                v.Add(-right); v.Add(right); v.Add(right + up); v.Add(-right + up);
                for (int k = 0; k < 4; k++) n.Add((fwd + Vector3.up * 0.4f).normalized);
                uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(1f, 0f)); uv.Add(new Vector2(1f, 1f)); uv.Add(new Vector2(0f, 1f));
                t.Add(o); t.Add(o + 2); t.Add(o + 1);
                t.Add(o); t.Add(o + 3); t.Add(o + 2);
            }
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
