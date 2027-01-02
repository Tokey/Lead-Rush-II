using System.Collections.Generic;
using UnityEngine;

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
            public int seen;
        }

        private const float Cell = 12f;
        private const int GridW = 10, GridH = 10; // covers -60..+60 m
        private static readonly List<Volume> s_all = new List<Volume>(1024);
        private static readonly List<int>[] s_cells = InitGrid();

        private static List<int>[] InitGrid()
        {
            var arr = new List<int>[GridW * GridH];
            for (int i = 0; i < arr.Length; i++) arr[i] = new List<int>(8);
            return arr;
        }

        private static int s_query;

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
            s_query++;

            // Sample bounding cells cleanly (each volume once)
            for (int cz = minZ; cz <= maxZ; cz++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    var list = s_cells[cz * GridW + cx];
                    for (int i = 0; i < list.Count; i++)
                    {
                        int id = list[i];
                        var v = s_all[id];
                        if (v.seen == s_query) continue;
                        v.seen = s_query; s_all[id] = v;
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
}
