using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// Fewer triangles for a mesh that exists (12-23, "Do proper LOD"). Numbers only: no Unity object, so it runs in the offline check
    /// too. Edges are folded onto one of their two ends (quadric error, Garland and Heckbert 1997), so every level uses the vertices of
    /// the first one and only the index lists are new. That is how Mesh LOD wants it, and skin weights, colours and coordinates stay true.
    /// Before a fold, the points of the first mesh that lie on the triangles around it are measured against the new triangles, and the new
    /// triangles against the first mesh. So no level goes past its limit anywhere, and the report states a measured distance.
    /// </summary>
    internal static class LR2MeshReduce
    {
        internal sealed class Source
        {
            public Vector3[] P, N;          // metres, scale of the object already in it
            public Vector2[] Uv;            // null: the material is mapped in world space and does not read them
            public int[] Part;              // null, or what may never grow together (the bone of a gun part)
            public Func<int, int, float> Apart;   // null, or how differently two vertices are carried by the bones, 0 to 1
            public int[][] Tris;            // one list for each material
            public float Straight = 0.92f;  // a normal that is further off its triangle than this (cosine) gets a copy with a better one
        }

        internal sealed class Level
        {
            public int[][] Tris;            // indices over P.Length mean Extra[index - P.Length]
            public int Count;
            public float Allowed, Error;    // metres
            public float Cover = 1f;        // share of the old surface that is left: thin bars and small pieces fold flat long before the distance tells
            public float Turn;              // degrees between the old and the new normal, 95 % of the surface is under it
        }

        internal sealed class Result
        {
            public readonly List<Level> Levels = new List<Level>();
            public readonly List<(int from, Vector3 normal, Vector2 uv)> Extra = new List<(int, Vector3, Vector2)>();   // copies with a normal or coordinates of their own
        }

        /// <param name="allowed">metres for each level, rising. A level of 0 is the mesh as it is.</param>
        /// <param name="floor">levels end when so few triangles are left</param>
        internal static Result Run(Source s, float[] allowed, int floor = 8)
        {
            var result = new Result();
            Work state = null;
            Tree old = null;
            for (int l = 0; l < allowed.Length; l++)
            {
                float a = allowed[l];
                if (a <= 0f) { result.Levels.Add(new Level { Tris = Copy(s.Tris), Count = Count(s.Tris) }); continue; }
                old ??= new Tree(s.P, s.N, Join(s.Tris));
                state ??= new Work(s, old);
                state.Prune(a);
                state.Fold(a * 0.8f, floor);          // the points between those it looks at stay under the limit too
                Measure(s, state, old, a, out float error, out float turn);
                var level = new Level { Allowed = a, Error = error, Turn = turn, Tris = state.Write(result.Extra, s.Tris.Length) };
                level.Count = Count(level.Tris);
                level.Cover = Area(s.P, result.Extra, level.Tris) / Mathf.Max(1e-9f, Area(s.P, result.Extra, s.Tris));
                if (l > 0 && level.Count == result.Levels[l - 1].Count) level.Tris = Copy(result.Levels[l - 1].Tris);
                result.Levels.Add(level);
            }
            return result;
        }

        /// <summary>How many levels are worth to keep: a level that has lost over a fifth of the surface would look thin, one that saves under a tenth is no gain.</summary>
        internal static int Useful(Result r)
        {
            int n = 1;
            while (n < r.Levels.Count && r.Levels[n].Cover >= 0.8f && r.Levels[n].Count > 0) n++;
            while (n > 1 && r.Levels[n - 1].Count > 0.9f * r.Levels[n - 2].Count) n--;
            return n;
        }

        private static float Area(Vector3[] p, List<(int from, Vector3 normal, Vector2 uv)> extra, int[][] tris)
        {
            double a = 0;
            Vector3 At(int i) => p[i < p.Length ? i : extra[i - p.Length].from];
            foreach (var t in tris)
                for (int i = 0; i + 2 < t.Length; i += 3) a += Vector3.Cross(At(t[i + 1]) - At(t[i]), At(t[i + 2]) - At(t[i])).magnitude;
            return (float)a;
        }

        /// <summary>The largest distance between two meshes, both ways: for levels that somebody else drew (packs).</summary>
        internal static float Distance(Vector3[] pa, int[] ta, Vector3[] pb, int[] tb)
        {
            if (ta.Length == 0 || tb.Length == 0) return 0f;
            return Mathf.Max(OneWay(pa, ta, new Tree(pb, null, tb)), OneWay(pb, tb, new Tree(pa, null, ta)));
        }

        private static float OneWay(Vector3[] p, int[] t, Tree tree)
        {
            float far = 0f;
            int step = Mathf.Max(1, t.Length / 3 / 4000);
            for (int i = 0; i + 2 < t.Length; i += 3 * step)
            {
                Vector3 a = p[t[i]], b = p[t[i + 1]], c = p[t[i + 2]];
                far = Mathf.Max(far, tree.Near(a, far, out _), tree.Near((a + b + c) / 3f, far, out _));
            }
            return far;
        }

        private static int[][] Copy(int[][] t) { var r = new int[t.Length][]; for (int i = 0; i < t.Length; i++) r[i] = (int[])t[i].Clone(); return r; }
        private static int Count(int[][] t) { int n = 0; foreach (var x in t) n += x.Length; return n / 3; }
        private static int[] Join(int[][] t) { var r = new List<int>(); foreach (var x in t) r.AddRange(x); return r.ToArray(); }

        private static void Measure(Source s, Work w, Tree old, float allowed, out float error, out float turn)
        {
            error = 0f; turn = 0f;
            var tris = new List<int>();
            for (int t = 0; t < w.Sub.Length; t++) if (w.Sub[t] >= 0) { tris.Add(w.C[3 * t]); tris.Add(w.C[3 * t + 1]); tris.Add(w.C[3 * t + 2]); }
            if (tris.Count == 0) return;
            var now = new Tree(s.P, s.N, tris.ToArray());
            // the old surface seen from the new one: each corner that went, and the middle of each old triangle
            for (int i = 0; i < s.P.Length; i++)
                if (w.Used[i] && !w.Gone[w.Pos[i]]) error = Mathf.Max(error, now.Near(s.P[i], error, out _));
            var turns = new List<(float dot, float area)>();
            float all = 0f;
            foreach (var list in s.Tris)
                for (int i = 0; i + 2 < list.Length; i += 3)
                {
                    int a = list[i], b = list[i + 1], c = list[i + 2];
                    float area = Vector3.Cross(s.P[b] - s.P[a], s.P[c] - s.P[a]).magnitude;
                    if (area < 1e-9f || w.Gone[w.Pos[a]]) continue;
                    error = Mathf.Max(error, now.Near((s.P[a] + s.P[b] + s.P[c]) / 3f, 0f, out Vector3 n));
                    if (s.N == null) continue;
                    turns.Add((Mathf.Clamp01(Vector3.Dot(n.normalized, (s.N[a] + s.N[b] + s.N[c]).normalized)), area)); all += area;
                }
            // the new surface seen from the old one: points on each new triangle, closer than the smallest thing that counts
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 a = s.P[tris[i]], b = s.P[tris[i + 1]], c = s.P[tris[i + 2]];
                float longest = Mathf.Max((a - b).magnitude, (b - c).magnitude, (c - a).magnitude);
                int k = Mathf.Clamp((int)(longest / Mathf.Max(0.05f, allowed * 6f)) + 1, 2, 10);
                for (int u = 0; u <= k; u++)
                    for (int v = 0; u + v <= k; v++)
                        error = Mathf.Max(error, old.Near(a + (b - a) * (u / (float)k) + (c - a) * (v / (float)k), error, out _));
            }
            turns.Sort((x, y) => x.dot.CompareTo(y.dot));
            float sum = 0f;
            foreach (var x in turns) { sum += x.area; if (sum > all * 0.05f) { turn = Mathf.Acos(x.dot) * Mathf.Rad2Deg; break; } }
        }

        // ------------------------------------------------------------------------------------------------ the folding

        private sealed class Work
        {
            private readonly Source _s;
            public readonly int[] Pos;                       // vertex -> place
            public readonly bool[] Used;                     // vertex is in a triangle
            private readonly Vector3[] _at;                  // place -> point
            private readonly int[] _wedge;                   // vertex -> vertices that are the same but for the normal
            private readonly List<int>[] _same;              // wedge -> its vertices
            private readonly int[] _shell; private readonly float[] _shellSize;   // place -> loose piece, and how large that is
            public readonly int[] C;                         // three vertices for each triangle
            public readonly int[] Sub;                       // material of the triangle, -1: gone
            public readonly bool[] Gone;                     // place belongs to a loose piece that was left out
            private readonly double[] _q;                    // eleven numbers for each place
            private List<int>[] _round;                      // place -> triangles
            private int[] _stamp;
            private int _alive;
            private readonly Tree _old;
            private Vector3[] _points;                       // of the first mesh: its places and the middle of its triangles
            private readonly Vector2[] _uv; private readonly bool[] _own;   // corner -> coordinates that no vertex has
            private readonly bool[] _bent;                   // triangle was moved by a fold; the others keep their normals
            private List<int>[] _on;                         // triangle -> the points that lie on it now

            public Work(Source s, Tree old)
            {
                _s = s; _old = old;
                int n = s.P.Length;
                Pos = new int[n]; Used = new bool[n]; _wedge = new int[n];
                foreach (var list in s.Tris) foreach (int i in list) Used[i] = true;
                var places = new Dictionary<(int, int, int), int>();
                var at = new List<Vector3>();
                var wedges = new Dictionary<(int, int, int, int), int>();
                var same = new List<List<int>>();
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = s.P[i];
                    var key = (Mathf.RoundToInt(p.x * 20000f), Mathf.RoundToInt(p.y * 20000f), Mathf.RoundToInt(p.z * 20000f));   // 0.05 mm
                    int part = s.Part != null ? s.Part[i] : 0;
                    if (part != 0) key.Item1 ^= part * 73856093;                                  // two bones never share a place
                    if (!places.TryGetValue(key, out int at1)) { places[key] = at1 = at.Count; at.Add(p); }
                    Pos[i] = at1;
                    var uv = s.Uv != null ? s.Uv[i] : default;
                    var wk = (at1, Mathf.RoundToInt(uv.x * 4096f), Mathf.RoundToInt(uv.y * 4096f), 0);
                    if (!wedges.TryGetValue(wk, out int w)) { wedges[wk] = w = same.Count; same.Add(new List<int>()); }
                    _wedge[i] = w;
                    if (Used[i]) same[w].Add(i);
                }
                _at = at.ToArray(); _same = same.ToArray();
                int all = 0;
                foreach (var list in s.Tris) all += list.Length / 3;
                C = new int[all * 3]; Sub = new int[all];
                int t = 0;
                var seen = new HashSet<(int, int, int, int)>();
                for (int m = 0; m < s.Tris.Length; m++)
                    for (int i = 0; i + 2 < s.Tris[m].Length; i += 3, t++)
                    {
                        int a = s.Tris[m][i], b = s.Tris[m][i + 1], c = s.Tris[m][i + 2], x = Pos[a], y = Pos[b], z = Pos[c];
                        C[3 * t] = a; C[3 * t + 1] = b; C[3 * t + 2] = c; Sub[t] = m;
                        if (x == y || y == z || z == x) { Sub[t] = -1; continue; }
                        while (x > y || x > z) (x, y, z) = (y, z, x);                              // the same turn, smallest first
                        if (!seen.Add((x, y, z, m))) Sub[t] = -1;
                    }
                _shell = new int[_at.Length];
                for (int i = 0; i < _shell.Length; i++) _shell[i] = i;
                int Root(int i) { while (_shell[i] != i) i = _shell[i] = _shell[_shell[i]]; return i; }
                for (t = 0; t < all; t++) if (Sub[t] >= 0) { _shell[Root(Pos[C[3 * t]])] = Root(Pos[C[3 * t + 1]]); _shell[Root(Pos[C[3 * t + 1]])] = Root(Pos[C[3 * t + 2]]); }
                var lo = new Vector3[_at.Length]; var hi = new Vector3[_at.Length];
                for (int i = 0; i < _at.Length; i++) { lo[i] = Vector3.one * 1e9f; hi[i] = Vector3.one * -1e9f; }
                for (int i = 0; i < _at.Length; i++) { int r = _shell[i] = Root(i); lo[r] = Vector3.Min(lo[r], _at[i]); hi[r] = Vector3.Max(hi[r], _at[i]); }
                _shellSize = new float[_at.Length];
                for (int i = 0; i < _at.Length; i++) _shellSize[i] = (hi[_shell[i]] - lo[_shell[i]]).magnitude;
                Gone = new bool[_at.Length];
                _q = new double[_at.Length * 11];
                Round();
                Quadrics();
                _bent = new bool[all]; _own = new bool[all * 3]; _uv = new Vector2[all * 3];
                _points = new Vector3[_at.Length + all];
                _on = new List<int>[all];
                var placed = new bool[_at.Length];
                for (int i = 0; i < _at.Length; i++) _points[i] = _at[i];
                for (t = 0; t < all; t++)
                {
                    if (Sub[t] < 0) continue;
                    var on = _on[t] = new List<int>(4) { _at.Length + t };
                    Vector3 sum = Vector3.zero;
                    for (int k = 0; k < 3; k++) { int p = Pos[C[3 * t + k]]; sum += _at[p]; if (!placed[p]) { placed[p] = true; on.Add(p); } }
                    _points[_at.Length + t] = sum / 3f;
                }
            }

            private void Round()
            {
                _round = new List<int>[_at.Length]; _stamp = new int[_at.Length]; _alive = 0;
                for (int i = 0; i < _round.Length; i++) _round[i] = new List<int>(8);
                for (int t = 0; t < Sub.Length; t++)
                    if (Sub[t] >= 0) { _alive++; for (int k = 0; k < 3; k++) _round[Pos[C[3 * t + k]]].Add(t); }
            }

            private void Quadrics()
            {
                for (int t = 0; t < Sub.Length; t++)
                {
                    if (Sub[t] < 0) continue;
                    int a = Pos[C[3 * t]], b = Pos[C[3 * t + 1]], c = Pos[C[3 * t + 2]];
                    Vector3 cross = Vector3.Cross(_at[b] - _at[a], _at[c] - _at[a]);
                    float area = cross.magnitude * 0.5f;
                    if (area < 1e-10f) continue;
                    Vector3 n = cross / (2f * area);
                    Plane(a, n, _at[a], area); Plane(b, n, _at[a], area); Plane(c, n, _at[a], area);
                    for (int k = 0; k < 3; k++)
                    {
                        int u = Pos[C[3 * t + k]], v = Pos[C[3 * t + (k + 1) % 3]];
                        int with = Sharing(u, v, Sub[t]), any = Sharing(u, v, -1);
                        if (with == 2 && any == 2) continue;                 // inside one material
                        // an open edge or the line between two materials: a plane that stands on it holds the line
                        Vector3 e = _at[v] - _at[u];
                        Vector3 side = Vector3.Cross(e, n);
                        if (side.sqrMagnitude < 1e-14f) continue;
                        float weight = e.sqrMagnitude * (any == 1 ? 4f : 1f);
                        Plane(u, side.normalized, _at[u], weight, false); Plane(v, side.normalized, _at[u], weight, false);
                    }
                }
            }

            private void Plane(int place, Vector3 n, Vector3 on, double w, bool counts = true)
            {
                double a = n.x, b = n.y, c = n.z, d = -(a * on.x + b * on.y + c * on.z);
                int i = place * 11;
                _q[i] += w * a * a; _q[i + 1] += w * a * b; _q[i + 2] += w * a * c; _q[i + 3] += w * a * d;
                _q[i + 4] += w * b * b; _q[i + 5] += w * b * c; _q[i + 6] += w * b * d;
                _q[i + 7] += w * c * c; _q[i + 8] += w * c * d; _q[i + 9] += w * d * d;
                if (counts) _q[i + 10] += w;
            }

            private double At(int place, Vector3 p)
            {
                int i = place * 11; double x = p.x, y = p.y, z = p.z;
                return x * (x * _q[i] + 2 * (y * _q[i + 1] + z * _q[i + 2] + _q[i + 3])) + y * (y * _q[i + 4] + 2 * (z * _q[i + 5] + _q[i + 6])) + z * (z * _q[i + 7] + 2 * _q[i + 8]) + _q[i + 9];
            }

            /// <summary>Triangles on the edge between two places, of one material or (-1) of all.</summary>
            private int Sharing(int u, int v, int sub)
            {
                int n = 0;
                foreach (int t in _round[u]) if (Sub[t] >= 0 && (sub < 0 || Sub[t] == sub) && Has(t, v)) n++;
                return n;
            }

            private bool Has(int t, int place) => Pos[C[3 * t]] == place || Pos[C[3 * t + 1]] == place || Pos[C[3 * t + 2]] == place;

            /// <summary>Loose pieces that are smaller than the error of the level: nobody can see them there.</summary>
            public void Prune(float allowed)
            {
                for (int t = 0; t < Sub.Length; t++)
                {
                    if (Sub[t] < 0) continue;
                    int p = Pos[C[3 * t]];
                    if (_shellSize[p] < allowed * 1.3f) { Sub[t] = -1; _alive--; }
                }
                for (int i = 0; i < Gone.Length; i++) if (_shellSize[i] < allowed * 1.3f) Gone[i] = true;
            }

            private const float TurnCost = 0.02f;            // 10 degrees over 30 cm weigh like one millimetre

            public void Fold(float limit, int floor)
            {
                var heap = new Heap();
                var around = new List<int>();
                for (int u = 0; u < _at.Length; u++) { Neighbours(u, around); foreach (int v in around) if (Cost(u, v, out float c) && c <= limit) heap.Push(c, u, v, _stamp[u], _stamp[v]); }
                while (heap.Count > 0 && _alive > floor)
                {
                    heap.Pop(out float cost, out int u, out int v, out int su, out int sv);
                    if (cost > limit) break;
                    if (su != _stamp[u] || sv != _stamp[v] || _round[u].Count == 0) continue;
                    if (!Allowed(u, v, limit) || !Near(u, v, limit)) continue;
                    Move(u, v);
                    _stamp[u]++; _stamp[v]++;
                    Neighbours(v, around);
                    foreach (int x in around)
                    {
                        if (Cost(v, x, out float c) && c <= limit) heap.Push(c, v, x, _stamp[v], _stamp[x]);
                        if (Cost(x, v, out c) && c <= limit) heap.Push(c, x, v, _stamp[x], _stamp[v]);
                    }
                }
            }

            private void Neighbours(int u, List<int> into)
            {
                into.Clear();
                foreach (int t in _round[u])
                    if (Sub[t] >= 0)
                        for (int k = 0; k < 3; k++) { int p = Pos[C[3 * t + k]]; if (p != u && !into.Contains(p)) into.Add(p); }
            }

            private bool Cost(int u, int v, out float cost)
            {
                cost = 0f;
                double w = _q[u * 11 + 10] + _q[v * 11 + 10];
                if (w <= 0) return false;
                double e = (At(u, _at[v]) + At(v, _at[v])) / w;
                float length = (_at[u] - _at[v]).magnitude, turn = 0f, apart = 0f;
                foreach (int t in _round[u])
                {
                    if (Sub[t] < 0 || Has(t, v)) continue;
                    int k = Pos[C[3 * t]] == u ? 0 : Pos[C[3 * t + 1]] == u ? 1 : 2;
                    int was = C[3 * t + k];
                    float near = -1f;
                    int best = -1;
                    foreach (int x in Vertices(v)) { float d = _s.N != null ? Vector3.Dot(_s.N[x], _s.N[was]) : 1f; if (d > near) { near = d; best = x; } }
                    turn = Mathf.Max(turn, 1.5708f * (1f - Mathf.Clamp(near, 0f, 1f)));
                    if (_s.Apart != null && best >= 0) apart = Mathf.Max(apart, _s.Apart(was, best));
                }
                cost = (float)Math.Sqrt(Math.Max(0.0, e)) + length * turn * TurnCost + length * apart * 0.35f;
                return true;
            }

            private readonly List<int> _vertices = new List<int>();
            private List<int> Vertices(int place)
            {
                _vertices.Clear();
                foreach (int t in _round[place])
                    if (Sub[t] >= 0)
                        for (int k = 0; k < 3; k++) { int c = C[3 * t + k]; if (Pos[c] == place && !_vertices.Contains(c)) _vertices.Add(c); }
                return _vertices;
            }

            private readonly List<(int from, int to, int corner)> _maps = new List<(int, int, int)>();
            private int Wedge(int corner) => _own[corner] ? -2 - corner : _wedge[C[corner]];
            private readonly List<int> _nu = new List<int>(), _nv = new List<int>();

            private bool Allowed(int u, int v, float limit)
            {
                // which copy of v goes with which copy of u: the triangles that vanish on the edge tell it for each side of a seam
                _maps.Clear();
                int shared = 0;
                foreach (int t in _round[u])
                {
                    if (Sub[t] < 0 || !Has(t, v)) continue;
                    shared++;
                    int wu = -1, wv = -1, cv = -1;
                    for (int k = 0; k < 3; k++) { int c = C[3 * t + k]; if (Pos[c] == u) wu = Wedge(3 * t + k); else if (Pos[c] == v) { cv = 3 * t + k; wv = Wedge(cv); } }
                    bool known = false;
                    foreach (var m in _maps) if (m.from == wu) { if (m.to != wv && _s.Uv != null) return false; known = true; }
                    if (!known) _maps.Add((wu, wv, cv));
                }
                if (shared == 0) return false;
                // an open edge or a line between materials may only move along itself
                bool open = false, line = false;
                Neighbours(u, _nu);
                foreach (int x in _nu)
                {
                    int any = Sharing(u, x, -1);
                    if (any != 2) open = true;
                    else foreach (int t in _round[u]) if (Sub[t] >= 0 && Has(t, x)) { if (Sharing(u, x, Sub[t]) != 2) line = true; break; }
                }
                if (open && shared == 2) return false;
                if (shared > 2) return false;
                if (line)
                {
                    int first = -1; bool mixed = false;
                    foreach (int t in _round[u]) if (Sub[t] >= 0 && Has(t, v)) { if (first < 0) first = Sub[t]; else if (Sub[t] != first) mixed = true; }
                    if (!mixed && !open) return false;
                }
                // no hole and no double skin: places next to both ends are only those of the vanishing triangles
                Neighbours(v, _nv);
                int common = 0;
                foreach (int x in _nu) if (_nv.Contains(x)) common++;
                if (common != shared) return false;
                foreach (int t in _round[u])
                {
                    if (Sub[t] < 0 || Has(t, v)) continue;
                    int k = Pos[C[3 * t]] == u ? 0 : Pos[C[3 * t + 1]] == u ? 1 : 2;
                    Vector3 a = _at[u], b = _at[Pos[C[3 * t + (k + 1) % 3]]], c = _at[Pos[C[3 * t + (k + 2) % 3]]], to = _at[v];
                    Vector3 n0 = Vector3.Cross(b - a, c - a), n1 = Vector3.Cross(b - to, c - to);
                    float l0 = n0.magnitude, l1 = n1.magnitude;
                    float longest = Mathf.Max((b - c).sqrMagnitude, (b - to).sqrMagnitude, (c - to).sqrMagnitude);
                    if (l1 < longest * 0.004f && l1 < l0 * 0.5f) return false;                    // a needle
                    if (l0 > 1e-10f && Vector3.Dot(n0, n1) < 0.35f * l0 * l1) return false;       // turned over
                    if (_s.Uv == null) continue;
                    int w = Wedge(3 * t + k); bool found = false;
                    foreach (var m in _maps) if (m.from == w) { found = true; break; }
                    // the other side of a seam: its picture may be drawn on past its edge by a few pixels of the screen, not more
                    if (!found && (to - a).sqrMagnitude > 16f * limit * limit) return false;
                }
                return true;
            }

            private readonly List<int> _new = new List<int>(), _moved = new List<int>(), _where = new List<int>();

            /// <summary>Measures the fold: the old points around <paramref name="u"/> against the new triangles, and those against the old mesh.</summary>
            private bool Near(int u, int v, float limit)
            {
                _new.Clear(); _moved.Clear(); _where.Clear();
                foreach (int t in _round[u]) if (Sub[t] >= 0 && !Has(t, v)) _new.Add(t);
                int changed = _new.Count;
                foreach (int t in _round[v]) if (Sub[t] >= 0 && !Has(t, u)) _new.Add(t);
                if (_new.Count == 0) return false;
                Vector3 to = _at[v];
                Vector3 Corner(int t, int k) { int p = Pos[C[3 * t + k]]; return p == u ? to : _at[p]; }
                float most = limit * limit, enough = limit * 0.95f;
                for (int i = 0; i < changed; i++)
                {
                    int t = _new[i];
                    Vector3 a = Corner(t, 0), b = Corner(t, 1), c = Corner(t, 2);
                    if (_old.Near((a + b + c) / 3f, enough, out _) > limit || _old.Near((a + b) * 0.5f, enough, out _) > limit
                        || _old.Near((b + c) * 0.5f, enough, out _) > limit || _old.Near((c + a) * 0.5f, enough, out _) > limit) return false;
                }
                foreach (int o in _round[u])
                {
                    if (Sub[o] < 0) continue;
                    foreach (int x in _on[o])
                    {
                        float best = float.MaxValue; int at = -1;
                        for (int i = 0; i < _new.Count && best > most * 0.01f; i++)
                        {
                            int t = _new[i];
                            float d = Tree.Point(_points[x], Corner(t, 0), Corner(t, 1), Corner(t, 2), out _, out _);
                            if (d < best) { best = d; at = t; }
                        }
                        if (best > most) return false;
                        _moved.Add(x); _where.Add(at);
                    }
                }
                return true;
            }

            private bool _made;
            private readonly Dictionary<(int, int, int, int, int, int), int> _copies = new Dictionary<(int, int, int, int, int, int), int>();   // shared by all levels
            private Vector2 Uv(int corner) => _own[corner] ? _uv[corner] : _s.Uv[C[corner]];

            private void Move(int u, int v)
            {
                foreach (int t in _round[u]) if (Sub[t] >= 0) _on[t].Clear();
                for (int i = 0; i < _moved.Count; i++) _on[_where[i]].Add(_moved[i]);
                var at = Vertices(v).ToArray();
                foreach (int t in _round[u])
                {
                    if (Sub[t] < 0) continue;
                    if (Has(t, v)) { Sub[t] = -1; _alive--; continue; }
                    int k = Pos[C[3 * t]] == u ? 0 : Pos[C[3 * t + 1]] == u ? 1 : 2;
                    int was = C[3 * t + k], to = -1, corner = -1, w = Wedge(3 * t + k), kb = 3 * t + (k + 1) % 3, kc = 3 * t + (k + 2) % 3;
                    foreach (var m in _maps) if (m.from == w) { to = m.to; corner = m.corner; }
                    Vector3 b = _at[Pos[C[kb]]], c = _at[Pos[C[kc]]];
                    if (_s.Uv != null && (corner < 0 || _own[corner]))
                    {
                        Vector2 ua = Uv(3 * t + k), ub = Uv(kb), uc = Uv(kc);
                        if (corner >= 0) ua = _uv[corner];
                        else
                        {
                            Vector3 a = _at[u], n = Vector3.Cross(b - a, c - a), d = _at[v] - a;
                            float nn = n.sqrMagnitude;
                            if (nn > 1e-18f) ua += (ub - ua) * (Vector3.Dot(Vector3.Cross(d, c - a), n) / nn) + (uc - ua) * (Vector3.Dot(Vector3.Cross(b - a, d), n) / nn);
                        }
                        _uv[3 * t + k] = ua; to = -1; _made = true;
                    }
                    else _made = false;
                    _own[3 * t + k] = _made;
                    Vector3 face = Vector3.Cross(b - _at[v], c - _at[v]).normalized;
                    float best = -9f; int pick = -1;
                    foreach (int x in at)
                    {
                        float d = _s.N == null ? 0f : Vector3.Dot(_s.N[x], face) + 0.6f * Vector3.Dot(_s.N[x], _s.N[was]);
                        if (_s.Uv != null && !_made && _wedge[x] != to) d -= 4f;
                        if (d > best) { best = d; pick = x; }
                    }
                    C[3 * t + k] = pick; _bent[t] = true;
                    _round[v].Add(t);
                }
                _round[u].Clear();
                _round[v].RemoveAll(t => Sub[t] < 0);
                for (int i = 0; i < 11; i++) _q[v * 11 + i] += _q[u * 11 + i];
            }

            /// <summary>The index lists. A corner of a moved triangle whose normal looks away from it gets a vertex of its own.</summary>
            public int[][] Write(List<(int from, Vector3 normal, Vector2 uv)> extra, int subs)
            {
                var lists = new List<int>[subs];
                for (int i = 0; i < subs; i++) lists[i] = new List<int>();
                for (int t = 0; t < Sub.Length; t++)
                {
                    if (Sub[t] < 0) continue;
                    Vector3 a = _at[Pos[C[3 * t]]], b = _at[Pos[C[3 * t + 1]]], c = _at[Pos[C[3 * t + 2]]];
                    Vector3 face = Vector3.Cross(b - a, c - a).normalized;
                    for (int k = 0; k < 3; k++)
                    {
                        int i = C[3 * t + k];
                        bool own = _own[3 * t + k];
                        Vector3 n = _s.N != null ? _s.N[i] : Vector3.zero;
                        if (_s.N != null && _bent[t] && face != Vector3.zero && Vector3.Dot(n, face) < _s.Straight)
                        {
                            // the mean of the triangles here that look about the same way
                            Vector3 sum = Vector3.zero;
                            foreach (int o in _round[Pos[i]])
                            {
                                if (Sub[o] < 0) continue;
                                Vector3 oa = _at[Pos[C[3 * o]]], on = Vector3.Cross(_at[Pos[C[3 * o + 1]]] - oa, _at[Pos[C[3 * o + 2]]] - oa);
                                if (Vector3.Dot(on.normalized, face) > 0.72f) sum += on;
                            }
                            Vector3 mean = sum.sqrMagnitude > 1e-16f ? sum.normalized : face;
                            if (Vector3.Dot(mean, face) > Vector3.Dot(n, face) + 0.03f) { n = mean; own = true; }
                        }
                        if (own)
                        {
                            Vector2 uv = _s.Uv != null ? Uv(3 * t + k) : default;
                            var key = (i, Mathf.RoundToInt(n.x * 12f), Mathf.RoundToInt(n.y * 12f), Mathf.RoundToInt(n.z * 12f), Mathf.RoundToInt(uv.x * 1024f), Mathf.RoundToInt(uv.y * 1024f));
                            if (!_copies.TryGetValue(key, out int e)) { _copies[key] = e = _s.P.Length + extra.Count; extra.Add((i, n, uv)); }
                            i = e;
                        }
                        lists[Sub[t]].Add(i);
                    }
                }
                var r = new int[subs][];
                for (int i = 0; i < subs; i++) r[i] = lists[i].ToArray();
                return r;
            }
        }

        private sealed class Heap
        {
            private (float c, int u, int v, int su, int sv)[] _a = new (float, int, int, int, int)[256];
            public int Count;
            // equal costs go by number, so that two runs give the same mesh
            private static bool Less(in (float c, int u, int v, int su, int sv) a, in (float c, int u, int v, int su, int sv) b)
                => a.c != b.c ? a.c < b.c : a.u != b.u ? a.u < b.u : a.v < b.v;
            public void Push(float c, int u, int v, int su, int sv)
            {
                if (Count == _a.Length) Array.Resize(ref _a, Count * 2);
                int i = Count++;
                var x = (c, u, v, su, sv);
                while (i > 0 && Less(x, _a[(i - 1) / 2])) { _a[i] = _a[(i - 1) / 2]; i = (i - 1) / 2; }
                _a[i] = x;
            }
            public void Pop(out float c, out int u, out int v, out int su, out int sv)
            {
                (c, u, v, su, sv) = _a[0];
                var x = _a[--Count];
                int i = 0;
                while (true)
                {
                    int k = 2 * i + 1;
                    if (k >= Count) break;
                    if (k + 1 < Count && Less(_a[k + 1], _a[k])) k++;
                    if (!Less(_a[k], x)) break;
                    _a[i] = _a[k]; i = k;
                }
                _a[i] = x;
            }
        }

        // ------------------------------------------------------------------------------------------------ nearest point

        /// <summary>Boxes in boxes over triangles, for the nearest point on a mesh.</summary>
        internal sealed class Tree
        {
            private readonly Vector3[] _p, _n;
            private readonly int[] _t, _order;
            private readonly List<(Vector3 lo, Vector3 hi, int from, int count, int right)> _nodes = new List<(Vector3, Vector3, int, int, int)>();
            private readonly int[] _stack = new int[128];

            public Tree(Vector3[] p, Vector3[] n, int[] tris)
            {
                _p = p; _n = n; _t = tris;
                int count = tris.Length / 3;
                _order = new int[count];
                var mid = new Vector3[count];
                for (int i = 0; i < count; i++) { _order[i] = i; mid[i] = (p[tris[3 * i]] + p[tris[3 * i + 1]] + p[tris[3 * i + 2]]) / 3f; }
                if (count > 0) Build(0, count, mid);
            }

            private int Build(int from, int count, Vector3[] mid)
            {
                Vector3 lo = Vector3.one * 1e9f, hi = Vector3.one * -1e9f, ml = lo, mh = hi;
                for (int i = from; i < from + count; i++)
                {
                    int t = _order[i];
                    for (int k = 0; k < 3; k++) { lo = Vector3.Min(lo, _p[_t[3 * t + k]]); hi = Vector3.Max(hi, _p[_t[3 * t + k]]); }
                    ml = Vector3.Min(ml, mid[t]); mh = Vector3.Max(mh, mid[t]);
                }
                int me = _nodes.Count;
                _nodes.Add((lo, hi, from, count, -1));
                if (count <= 4) return me;
                Vector3 d = mh - ml;
                int axis = d.x > d.y && d.x > d.z ? 0 : d.y > d.z ? 1 : 2;
                Array.Sort(_order, from, count, Comparer<int>.Create((a, b) => { int c = mid[a][axis].CompareTo(mid[b][axis]); return c != 0 ? c : a.CompareTo(b); }));
                int half = count / 2;
                Build(from, half, mid);
                int right = Build(from + half, count - half, mid);
                _nodes[me] = (lo, hi, from, 0, right);
                return me;
            }

            private static float Outside(in Vector3 p, in Vector3 lo, in Vector3 hi)
            {
                float x = p.x < lo.x ? lo.x - p.x : p.x > hi.x ? p.x - hi.x : 0f, y = p.y < lo.y ? lo.y - p.y : p.y > hi.y ? p.y - hi.y : 0f, z = p.z < lo.z ? lo.z - p.z : p.z > hi.z ? p.z - hi.z : 0f;
                return x * x + y * y + z * z;
            }

            /// <summary>Distance to the mesh. Under <paramref name="enough"/> the search ends early: such a point changes no maximum.</summary>
            public float Near(Vector3 p, float enough, out Vector3 normal)
            {
                normal = Vector3.zero;
                if (_nodes.Count == 0) return 0f;
                float best = float.MaxValue, stop = enough * enough;
                int n = 0;
                _stack[n++] = 0;
                while (n > 0)
                {
                    int me = _stack[--n];
                    var node = _nodes[me];
                    if (Outside(p, node.lo, node.hi) >= best) continue;
                    if (node.count > 0)
                    {
                        for (int i = node.from; i < node.from + node.count; i++)
                        {
                            int t = _order[i], a = _t[3 * t], b = _t[3 * t + 1], c = _t[3 * t + 2];
                            float d = Point(p, _p[a], _p[b], _p[c], out float v, out float w);
                            if (d >= best) continue;
                            best = d;
                            if (_n != null) normal = _n[a] * (1f - v - w) + _n[b] * v + _n[c] * w;
                            if (best <= stop) return Mathf.Sqrt(best);
                        }
                        continue;
                    }
                    int left = me + 1, right = node.right;
                    var l = _nodes[left]; var r = _nodes[right];
                    if (Outside(p, l.lo, l.hi) < Outside(p, r.lo, r.hi)) { _stack[n++] = right; _stack[n++] = left; }
                    else { _stack[n++] = left; _stack[n++] = right; }
                }
                return Mathf.Sqrt(best);
            }

            /// <summary>Squared distance to a triangle (Ericson, Real-Time Collision Detection, 5.1.5). In doubles: a crane beam is 40 m
            /// long and 10 cm wide, and floats were 15 mm wrong there.</summary>
            internal static float Point(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out float v, out float w)
            {
                double abx = b.x - a.x, aby = b.y - a.y, abz = b.z - a.z, acx = c.x - a.x, acy = c.y - a.y, acz = c.z - a.z;
                double apx = p.x - a.x, apy = p.y - a.y, apz = p.z - a.z;
                double Far(double s, double t) { double x = apx - abx * s - acx * t, y = apy - aby * s - acy * t, z = apz - abz * s - acz * t; return x * x + y * y + z * z; }
                double aa = abx * abx + aby * aby + abz * abz, cc = acx * acx + acy * acy + acz * acz, ac = abx * acx + aby * acy + abz * acz;
                double d1 = abx * apx + aby * apy + abz * apz, d2 = acx * apx + acy * apy + acz * apz;
                v = w = 0f;
                if (d1 <= 0 && d2 <= 0) return (float)Far(0, 0);
                double d3 = d1 - aa, d4 = d2 - ac, d5 = d1 - ac, d6 = d2 - cc, t1;
                if (d3 >= 0 && d4 <= d3) { v = 1f; return (float)Far(1, 0); }
                double vc = d1 * d4 - d3 * d2;
                if (vc <= 0 && d1 >= 0 && d3 <= 0 && d1 - d3 > 0) { t1 = d1 / (d1 - d3); v = (float)t1; return (float)Far(t1, 0); }
                if (d6 >= 0 && d5 <= d6) { w = 1f; return (float)Far(0, 1); }
                double vb = d5 * d2 - d1 * d6;
                if (vb <= 0 && d2 >= 0 && d6 <= 0 && d2 - d6 > 0) { t1 = d2 / (d2 - d6); w = (float)t1; return (float)Far(0, t1); }
                double va = d3 * d6 - d5 * d4, e = d4 - d3, g = d5 - d6;
                if (va <= 0 && e >= 0 && g >= 0 && e + g > 0) { t1 = e / (e + g); w = (float)t1; v = 1f - w; return (float)Far(1 - t1, t1); }
                double sum = va + vb + vc;
                if (sum <= 0) return (float)Math.Min(Far(0, 0), Math.Min(Far(1, 0), Far(0, 1)));
                v = (float)(vb / sum); w = (float)(vc / sum);
                return (float)Far(vb / sum, vc / sum);
            }
        }
    }
}
