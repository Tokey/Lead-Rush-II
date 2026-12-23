using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace LR2.World
{
    /// <summary>12-23: the rubble of <see cref="LR2BlastSiteMesh"/> as it goes to the graphics card: per cell one list of corners (28 bytes each: ray tracing cannot read directions of 8 signed bits, equal
    /// ones once), per material and level one range of the index list. Runs on the worker thread.</summary>
    public sealed class LR2BlastSitePack
    {
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        public struct Corner { public Vector3 P; public ulong N, T; }

        public sealed class Cell
        {
            public Corner[] V;
            public int[] I;
            public LR2SiteMat[] Mats;
            public int[] Start, Count;          // mats x levels
            public Vector3 Min, Max;
            public Vector3[] ShadowP;
            public int[] ShadowI, ShadowStart, ShadowCount;     // levels from the second on
            public int Triangles(int level) { int n = 0; for (int m = 0; m < Mats.Length; m++) n += Count[m * LR2BlastSiteMesh.Levels + level] / 3; return n; }
        }

        public readonly List<Cell> Cells = new List<Cell>();
        public Vector3[] GlowP;
        public Vector2[] GlowHeat;
        public int[] GlowI;

        private readonly struct Key : IEquatable<Key>
        {
            private readonly int _x, _y, _z;
            private readonly ulong _n;
            public Key(Vector3 p, ulong n) { _x = Mathf.RoundToInt(p.x * 4096f); _y = Mathf.RoundToInt(p.y * 4096f); _z = Mathf.RoundToInt(p.z * 4096f); _n = n; }
            public bool Equals(Key o) => _x == o._x && _y == o._y && _z == o._z && _n == o._n;
            public override bool Equals(object o) => o is Key k && Equals(k);
            public override int GetHashCode() => unchecked(((_x * 73856093) ^ (_y * 19349663) ^ (_z * 83492791)) + _n.GetHashCode() * 486187739);
        }

        private static ulong Small(Vector3 n, float w)
        {
            ulong B(float v) => (ushort)(short)Mathf.RoundToInt(Mathf.Clamp(v, -1f, 1f) * 32767f);
            return B(n.x) | (B(n.y) << 16) | (B(n.z) << 32) | (B(w) << 48);
        }

        /// <summary>What throws the shadow: places only, all materials in one, from the second level on. One draw a cell and shadow map instead of
        /// ten, and less than half of the triangles; the step of 3 mm to the drawn corners is smaller than any point of a shadow map.</summary>
        private static void Shadow(Cell cell, int levels)
        {
            var at = new List<Vector3>();
            var known = new Dictionary<Vector3, int>();
            var index = new List<int>();
            cell.ShadowStart = new int[levels - 1];
            cell.ShadowCount = new int[levels - 1];
            for (int l = 1; l < levels; l++)
            {
                cell.ShadowStart[l - 1] = index.Count;
                for (int s = 0; s < cell.Mats.Length; s++)
                {
                    // dirt and ash lie flat on the ground
                    if (cell.Mats[s] == LR2SiteMat.Dirt || cell.Mats[s] == LR2SiteMat.Ash) continue;
                    int from = cell.Start[s * levels + l], to = from + cell.Count[s * levels + l];
                    for (int i = from; i < to; i++)
                    {
                        Vector3 p = cell.V[cell.I[i]].P;
                        if (!known.TryGetValue(p, out int o)) { o = at.Count; known.Add(p, o); at.Add(p); }
                        index.Add(o);
                    }
                }
                cell.ShadowCount[l - 1] = index.Count - cell.ShadowStart[l - 1];
            }
            cell.ShadowP = at.ToArray();
            cell.ShadowI = index.ToArray();
        }

        public static LR2BlastSitePack Make(LR2BlastSiteMesh mesh)
        {
            var pack = new LR2BlastSitePack();
            int levels = LR2BlastSiteMesh.Levels, mats = (int)LR2SiteMat.Count;
            for (int c = 0; c < LR2BlastSiteMesh.Cells; c++)
            {
                var v = new List<Corner>();
                var index = new List<int>();
                var used = new List<LR2SiteMat>();
                var start = new List<int>();
                var count = new List<int>();
                Vector3 lo = Vector3.one * 1e9f, hi = -lo;
                for (int m = 0; m < mats; m++)
                {
                    var p = mesh.Parts[c, m];
                    if (p == null || p.P.Count == 0) continue;
                    used.Add((LR2SiteMat)m);
                    var known = new Dictionary<Key, int>(p.P.Count);
                    var at = new int[p.P.Count];
                    for (int i = 0; i < at.Length; i++) at[i] = -1;
                    for (int l = 0; l < levels; l++)
                    {
                        start.Add(index.Count);
                        foreach (int i in p.I[l])
                        {
                            int o = at[i];
                            if (o < 0)
                            {
                                Vector3 q = p.P[i], n = p.N[i];
                                ulong sn = Small(n, 0f);
                                var key = new Key(q, sn);
                                if (!known.TryGetValue(key, out o))
                                {
                                    o = v.Count;
                                    known.Add(key, o);
                                    Vector3 t = Mathf.Abs(n.y) < 0.9f ? Vector3.Cross(Vector3.up, n).normalized : Vector3.Cross(n, Vector3.forward).normalized;
                                    v.Add(new Corner { P = q, N = sn, T = Small(t, 1f) });
                                    lo = Vector3.Min(lo, q);
                                    hi = Vector3.Max(hi, q);
                                }
                                at[i] = o;
                            }
                            index.Add(o);
                        }
                        count.Add(index.Count - start[start.Count - 1]);
                    }
                }
                if (v.Count == 0) continue;
                var cell = new Cell { V = v.ToArray(), I = index.ToArray(), Mats = used.ToArray(), Start = start.ToArray(), Count = count.ToArray(), Min = lo, Max = hi };
                Shadow(cell, levels);
                pack.Cells.Add(cell);
            }
            int g = mesh.GlowAt.Count;
            pack.GlowP = new Vector3[g];
            pack.GlowHeat = new Vector2[g];
            for (int i = 0; i < g; i++) { Vector4 w = mesh.GlowAt[i]; pack.GlowP[i] = new Vector3(w.x, w.y, w.z); pack.GlowHeat[i] = new Vector2(w.w, 0f); }
            pack.GlowI = mesh.GlowI.ToArray();
            return pack;
        }
    }
}
