using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>One corner as the graphics card gets it, 32 bytes: place and texture coordinates as floats, normal as 16 bit
    /// and tangent as 8 bit fractions.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct DetailVertex
    {
        public Vector3 p;
        public short nx, ny, nz, nw;
        public short tx, ty, tz, tw;     // 16 bits: the ray traced light of Unity reads 8 signed bits as nothing, and the picture went black
        public float u, v;
        public const int Bytes = 36;
    }

    /// <summary>
    /// One mesh ready to be sent to the graphics card: all levels in one buffer of corners, the triangles of each material one level after
    /// the other. It knows where the triangles of each piece lie, so that a piece can be taken out when what holds it is gone.
    /// Numbers only: made on a worker thread.
    /// </summary>
    public sealed class DetailMesh
    {
        public struct Sub
        {
            public DetailMat Mat;
            /// <summary>By name; for a mesh with several hosts that of the first one.</summary>
            public string Material;
            /// <summary>In the whole index buffer.</summary>
            public int Start, Count;
            /// <summary>Per level, counted from Start.</summary>
            public (int start, int count)[] Levels;
        }

        public sealed class Part
        {
            public DetailHost Host;
            public string Family;
            public (DetailHost wall, Rect area)[] Fixes;
            /// <summary>Middle and size in the space of the mesh.</summary>
            public Vector3 Centre, Size;
            /// <summary>Material, level, start and count in the whole index buffer.</summary>
            public (int sub, int level, int start, int count)[] Runs;
            public int Triangles;
        }

        public string Name;
        /// <summary>Null: a cell of merged pieces that stands at <see cref="Origin"/>. Else the things that show it, each as a child.</summary>
        public List<DetailHost> Shown;
        public string Family;
        public Vector3 Origin;
        public bool Shadow, Indoor;
        public DetailLod Lod;
        /// <summary>-1: all levels in this mesh. Else it holds this level only (the LODGroup way).</summary>
        public int Only = -1;
        /// <summary>May be let go after they are sent; <see cref="Corners"/> and <see cref="Entries"/> stay.</summary>
        public DetailVertex[] V;
        public int[] Index;
        public int Corners, Entries;
        public Sub[] Subs;
        public Part[] Parts;
        public Vector3 Min, Max;

        public float FirstStep => Lod.Levels > 1 ? Lod.From[1] + Mathf.Max(0f, (Max - Min).magnitude * 0.5f - Lod.Radius) : 1000f;
        public int Levels => Subs.Length > 0 ? Subs[0].Levels.Length : 0;
        public bool Short => Corners <= 65535;
        public float Bytes => Corners * (float)DetailVertex.Bytes + Entries * (Short ? 2f : 4f);
        public int Triangles(int level) { int n = 0; foreach (var s in Subs) n += s.Levels[Math.Min(level, s.Levels.Length - 1)].count / 3; return n; }

        /// <summary>
        /// The numbers with which Unity chooses the level: floor(slope * log2(x) + bias) with x = size of one pixel at the middle of the
        /// bounds over the diameter of the bounds. The first step is at From[1], every next one at twice the distance. A mesh that reaches
        /// further from its middle than its levels are made for changes later by as much.
        /// </summary>
        public (float slope, float bias) Curve()
        {
            float radius = Mathf.Max(0.02f, (Max - Min).magnitude * 0.5f), first = FirstStep;
            return (1f, 1f - MathF.Log(first / (DetailLod.PixelsPerRadian * 2f * radius), 2f));
        }
    }

    /// <summary>Puts the drawings of a map together into meshes: neighbours in cells, shared things once, breakable things by themselves.</summary>
    public static class DetailPack
    {
        /// <summary>What goes into one mesh.</summary>
        public sealed class Group
        {
            public string Name, Family;
            public bool Shadow, Indoor;
            public DetailLod Lod;
            public List<DetailHost> Shown;
            public Vector3 Origin;
            public readonly List<(DetailSink.Piece piece, DetailHost host)> Pieces = new List<(DetailSink.Piece, DetailHost)>();
        }

        /// <summary>Height of a cell; its edge is <see cref="DetailLod.CellSize"/>.</summary>
        public const float Storey = 6f;

        /// <summary>The meshes that these drawings need, in a fixed order. Fill each with <see cref="Make"/>, on any thread.</summary>
        public static List<Group> Groups(List<DetailRegistry.Drawing> plan)
        {
            var all = new List<Group>();
            var cells = new Dictionary<(int, int, int, bool, bool), Group>();
            var named = new Dictionary<(int, bool), Group>();
            foreach (var d in plan)
            {
                // a breakable thing goes in one frame and jolts when it is hit: what is drawn on it is its child
                bool own = d.Key != 0 || d.Host.Destructible;
                Group lit = null, dark = null;
                foreach (var p in d.Pieces)
                {
                    if (own)
                    {
                        ref var g = ref (p.Shadow ? ref dark : ref lit);
                        if (g == null)
                        {
                            g = new Group { Name = d.Family.Id, Family = d.Family.Id, Shadow = p.Shadow, Indoor = p.Indoor, Lod = d.Lod, Shown = d.Shown };
                            all.Add(g);
                        }
                        g.Pieces.Add((p, d.Host));
                        continue;
                    }
                    if (p.Group != 0)
                    {
                        if (!named.TryGetValue((p.Group, p.Shadow), out var g))
                        {
                            named[(p.Group, p.Shadow)] = g = new Group { Name = d.Family.Id + " " + p.Group, Shadow = p.Shadow, Indoor = p.Indoor, Lod = DetailLod.Whole, Origin = d.Host.World((p.Min + p.Max) * 0.5f) };
                            all.Add(g);
                        }
                        g.Pieces.Add((p, d.Host));
                        continue;
                    }
                    Vector3 c = d.Host.World((p.Min + p.Max) * 0.5f);
                    int x = Mathf.FloorToInt(c.x / DetailLod.CellSize), y = Mathf.FloorToInt(c.y / Storey), z = Mathf.FloorToInt(c.z / DetailLod.CellSize);
                    var key = (x, y, z, p.Indoor, p.Shadow);
                    if (!cells.TryGetValue(key, out var cell))
                    {
                        cells[key] = cell = new Group
                        {
                            Name = "cell " + x + " " + y + " " + z, Shadow = p.Shadow, Indoor = p.Indoor, Lod = DetailLod.Cell,
                            Origin = new Vector3((x + 0.5f) * DetailLod.CellSize, y * Storey, (z + 0.5f) * DetailLod.CellSize)
                        };
                        all.Add(cell);
                    }
                    cell.Pieces.Add((p, d.Host));
                }
            }
            Join(cells, all);
            return all;
        }

        /// <summary>Under this many triangles at level 0 a cell is not worth draws of its own.</summary>
        private const int Few = 600;
        /// <summary>No cell grows over this by that, and none becomes longer than this.</summary>
        private const int Enough = 4000;
        private const float Longest = 12.5f;

        private sealed class Cell { public (int x, int y, int z, bool indoor, bool shadow) key; public Group group; public int triangles; public HashSet<string> names; public Vector3 min, max; }

        /// <summary>A cell with little in it goes to a neighbour, best to one that has the same materials: a draw costs more than its triangles.</summary>
        private static void Join(Dictionary<(int, int, int, bool, bool), Group> cells, List<Group> all)
        {
            var at = new Dictionary<(int, int, int, bool, bool), Cell>();
            var order = new List<Cell>();
            foreach (var kv in cells)
            {
                var c = new Cell { key = kv.Key, group = kv.Value, names = new HashSet<string>(), min = new Vector3(1e9f, 1e9f, 1e9f), max = new Vector3(-1e9f, -1e9f, -1e9f) };
                foreach (var (p, h) in kv.Value.Pieces)
                {
                    c.triangles += p.Triangles(0);
                    foreach (var q in p.Parts) c.names.Add(MaterialOf(q.Mat, h));
                    // the corners of the piece in the world
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 w = h.World(new Vector3((i & 1) == 0 ? p.Min.x : p.Max.x, (i & 2) == 0 ? p.Min.y : p.Max.y, (i & 4) == 0 ? p.Min.z : p.Max.z));
                        c.min = Vector3.Min(c.min, w); c.max = Vector3.Max(c.max, w);
                    }
                }
                at[kv.Key] = c;
                order.Add(c);
            }
            // the smallest first; the same order on every PC
            order.Sort((a, b) => a.triangles != b.triangles ? a.triangles.CompareTo(b.triangles) : a.key.CompareTo(b.key));
            var gone = new HashSet<Group>();
            foreach (var c in order)
            {
                if (c.triangles >= Few) continue;
                Cell best = null;
                float most = 0f;
                for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y++)
                        for (int z = -1; z <= 1; z++)
                        {
                            if (x == 0 && y == 0 && z == 0 || !at.TryGetValue((c.key.x + x, c.key.y + y, c.key.z + z, c.key.indoor, c.key.shadow), out var o)) continue;
                            float size = (Vector3.Max(o.max, c.max) - Vector3.Min(o.min, c.min)).magnitude;
                            if (size > Longest || o.triangles + c.triangles > Enough) continue;
                            int same = 0;
                            foreach (string n in c.names) if (o.names.Contains(n)) same++;
                            float good = 1f + same - size * 0.02f;
                            if (good > most) { most = good; best = o; }
                        }
                if (best == null) continue;
                best.group.Pieces.AddRange(c.group.Pieces);
                best.triangles += c.triangles;
                best.names.UnionWith(c.names);
                best.min = Vector3.Min(best.min, c.min); best.max = Vector3.Max(best.max, c.max);
                at.Remove(c.key);
                gone.Add(c.group);
            }
            all.RemoveAll(gone.Contains);
        }

        /// <summary>The name of the material of a part on this host.</summary>
        public static string MaterialOf(DetailMat m, DetailHost h)
        {
            string shared = DetailMaterials.NameOf(m);
            if (shared != null) return shared;
            int i = m == DetailMat.Host ? 0 : m == DetailMat.Host2 ? 1 : 2;
            return h.Materials.Length == 0 ? DetailMaterials.NameOf(DetailMat.DarkMetal) : h.Materials[Math.Min(i, h.Materials.Length - 1)];
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static DetailMesh Make(Group g)
        {
            int levels = g.Lod.Levels, corners = 0;
            var subs = new List<(DetailMat mat, string name)>();
            // in a cell what has the same material is one draw; a shared mesh keeps them apart, its hosts may differ in colour
            int SubOf(DetailMat m, DetailHost h)
            {
                string name = MaterialOf(m, h);
                for (int i = 0; i < subs.Count; i++) if (g.Shown == null || g.Shown.Count == 1 ? subs[i].name == name : subs[i].mat == m) return i;
                subs.Add((m, name));
                return subs.Count - 1;
            }
            foreach (var (p, h) in g.Pieces) foreach (var q in p.Parts) { corners += q.P.Count; SubOf(q.Mat, h); }
            var count = new int[subs.Count, levels];
            foreach (var (p, h) in g.Pieces)
                foreach (var q in p.Parts)
                    for (int l = 0; l < levels; l++) count[SubOf(q.Mat, h), l] += q.Index[l].Count;

            var o = new DetailMesh
            {
                Name = g.Name, Family = g.Family, Shown = g.Shown, Origin = g.Origin, Shadow = g.Shadow, Indoor = g.Indoor, Lod = g.Lod, V = new DetailVertex[corners],
                Subs = new DetailMesh.Sub[subs.Count], Parts = new DetailMesh.Part[g.Pieces.Count], Min = new Vector3(1e9f, 1e9f, 1e9f), Max = new Vector3(-1e9f, -1e9f, -1e9f)
            };
            var at = new int[subs.Count, levels];
            int total = 0;
            for (int s = 0; s < subs.Count; s++)
            {
                var sub = new DetailMesh.Sub { Mat = subs[s].mat, Material = subs[s].name, Start = total, Levels = new (int, int)[levels] };
                for (int l = 0; l < levels; l++)
                {
                    at[s, l] = total;
                    sub.Levels[l] = (total - sub.Start, count[s, l]);
                    total += count[s, l];
                }
                sub.Count = total - sub.Start;
                o.Subs[s] = sub;
            }
            o.Index = new int[total];
            o.Corners = corners; o.Entries = total;

            int v = 0, n = 0;
            var runs = new List<(int, int, int, int)>();
            foreach (var (p, h) in g.Pieces)
            {
                runs.Clear();
                Vector3 lo = new Vector3(1e9f, 1e9f, 1e9f), hi = -lo;
                bool world = g.Shown == null;
                Matrix4x4 m = h.ToWorld;
                foreach (var q in p.Parts)
                {
                    int s = SubOf(q.Mat, h), b = v;
                    // the pictures repeat every whole number, so small numbers do, and they stay exact
                    float u0 = 1e9f, v0 = 1e9f;
                    foreach (var uv in q.Uv) { u0 = Mathf.Min(u0, uv.x); v0 = Mathf.Min(v0, uv.y); }
                    u0 = Mathf.Floor(u0); v0 = Mathf.Floor(v0);
                    for (int i = 0; i < q.P.Count; i++)
                    {
                        Vector3 x = q.P[i], w = q.N[i], t = q.Tan[i];
                        if (world) { x = m.MultiplyPoint3x4(x) - g.Origin; w = m.MultiplyVector(w); t = m.MultiplyVector(t); }
                        o.V[v++] = new DetailVertex
                        {
                            p = x, nx = Part16(w.x), ny = Part16(w.y), nz = Part16(w.z), tx = Part16(t.x), ty = Part16(t.y), tz = Part16(t.z), tw = q.Tan[i].w < 0f ? (short)-32767 : (short)32767,
                            u = q.Uv[i].x - u0, v = q.Uv[i].y - v0
                        };
                        lo = Vector3.Min(lo, x); hi = Vector3.Max(hi, x);
                    }
                    for (int l = 0; l < levels; l++)
                    {
                        var from = q.Index[l];
                        if (from.Count == 0) continue;
                        int start = at[s, l];
                        for (int i = 0; i < from.Count; i++) o.Index[start + i] = from[i] + b;
                        at[s, l] = start + from.Count;
                        runs.Add((s, l, start, from.Count));
                    }
                }
                o.Min = Vector3.Min(o.Min, lo); o.Max = Vector3.Max(o.Max, hi);
                o.Parts[n++] = new DetailMesh.Part { Host = h, Family = p.Family, Fixes = p.Fixes.ToArray(), Centre = (lo + hi) * 0.5f, Size = hi - lo, Runs = runs.ToArray(), Triangles = p.Triangles(0) };
            }
            return o;
        }

        /// <summary>One level of a mesh as a mesh of its own, for a LODGroup.</summary>
        public static DetailMesh OneLevel(DetailMesh m, int level)
        {
            var to = new int[m.V.Length];
            for (int i = 0; i < to.Length; i++) to[i] = -1;
            var v = new List<DetailVertex>();
            var index = new List<int>();
            var o = new DetailMesh
            {
                Name = m.Name + " L" + level, Family = m.Family, Shown = m.Shown, Origin = m.Origin, Shadow = m.Shadow, Indoor = m.Indoor, Lod = m.Lod, Only = level, Min = m.Min, Max = m.Max,
                Subs = new DetailMesh.Sub[m.Subs.Length], Parts = new DetailMesh.Part[m.Parts.Length]
            };
            var moved = new int[m.Subs.Length];
            for (int s = 0; s < m.Subs.Length; s++)
            {
                var (start, count) = m.Subs[s].Levels[level];
                moved[s] = index.Count - (m.Subs[s].Start + start);
                o.Subs[s] = new DetailMesh.Sub { Mat = m.Subs[s].Mat, Material = m.Subs[s].Material, Start = index.Count, Count = count, Levels = new[] { (0, count) } };
                for (int i = 0; i < count; i++)
                {
                    int k = m.Index[m.Subs[s].Start + start + i];
                    if (to[k] < 0) { to[k] = v.Count; v.Add(m.V[k]); }
                    index.Add(to[k]);
                }
            }
            for (int i = 0; i < m.Parts.Length; i++)
            {
                var p = m.Parts[i];
                var runs = new List<(int, int, int, int)>();
                foreach (var r in p.Runs) if (r.level == level) runs.Add((r.sub, 0, r.start + moved[r.sub], r.count));
                o.Parts[i] = new DetailMesh.Part { Host = p.Host, Family = p.Family, Fixes = p.Fixes, Centre = p.Centre, Size = p.Size, Runs = runs.ToArray(), Triangles = p.Triangles };
            }
            o.V = v.ToArray(); o.Index = index.ToArray();
            o.Corners = o.V.Length; o.Entries = o.Index.Length;
            return o;
        }

        private static short Part16(float f) => (short)Mathf.RoundToInt(Mathf.Clamp(f, -1f, 1f) * 32767f);
    }
}
