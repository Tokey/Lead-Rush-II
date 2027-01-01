using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// The still things of a map that is built at load, cut into squares with three distance steps, so that a wall at the far end does
    /// not cost what it costs at arm's length. The builders hand over finished triangles by material; everything else (which triangles
    /// make one piece, which square it lies in, the two coarser shapes) is worked out on other threads while the map goes on building,
    /// and <see cref="Finish"/> only makes the meshes. Near the eye every triangle is drawn as the builder made it.
    /// A coarser shape: the points of each piece are drawn together on a grid laid along the piece itself, so blocks lose their
    /// chamfers, sacks and tubes half their rings; thin blades are thinned out and made wider; tiny pieces go. A piece that would
    /// lose its body that way stays as it is.
    /// </summary>
    public sealed class LR2MapCells
    {
        /// <summary>Solid: pieces are simplified. Blades: straw, twigs, leaves with a picture: only every n-th is kept, wider.</summary>
        public enum Kind { Solid, Blades, Leaves }

        // metres from the eye to the middle of a square at which the steps change; grid and smallest piece of each step
        private readonly float _square, _to1, _to2;
        private const float Grid1 = 0.09f, Grid2 = 0.21f, Drop1 = 0.06f, Drop2 = 0.17f;
        private const float NearTo = 34f;  // small things are drawn up to here
        private const int Few = 600;      // a square with fewer triangles of a material gives them to its neighbour

        [StructLayout(LayoutKind.Sequential)]
        private struct Vert { public Vector3 p, n; public Vector4 t; public Vector2 uv; }

        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal),
            new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
        };

        private sealed class Part { public Vert[] v; public int[] t; public Bounds b; }
        private sealed class Square { public int x, z; public Part[] steps; }
        private sealed class Input
        {
            public string name; public Transform home; public Material mat; public bool shadow, rays, nearOnly; public int layer; public Kind kind;
            public Task<List<Square>> work;
        }

        private readonly List<Input> _in = new List<Input>();
        private readonly bool _steps;
        public long Triangles { get; private set; }
        public long Middle { get; private set; }
        public long Far { get; private set; }
        public int Renderers { get; private set; }

        /// <summary>One material's triangles. Tangents may be missing: then they are made from the picture's run.</summary>
        public sealed class Shape { public Vector3[] v, n; public Vector2[] uv; public Vector4[] tan; public int[] t; }

        public LR2MapCells(float square = 24f, float to1 = 34f, float to2 = 62f)
        {
            _square = Mathf.Max(4f, LR2.Core.LR2RunFlags.Number("-lr2MapSquare", square)); _to1 = to1; _to2 = to2;
            _steps = !LR2.Core.LR2RunFlags.HasFlag("-lr2NoMapSteps");
        }

        /// <summary>Takes over one material's triangles (the arrays must not be changed afterwards); the squares go under <paramref name="home"/>.</summary>
        public void Add(Transform home, string name, Material mat, Shape shape, Kind kind = Kind.Solid, bool shadow = true, bool rays = true, bool nearOnly = false, int layer = 0) =>
            Add(home, name, mat, () => shape, kind, shadow, rays, nearOnly, layer);

        /// <summary>The same, with the triangles written on the other thread too.</summary>
        public void Add(Transform home, string name, Material mat, Func<Shape> write, Kind kind = Kind.Solid, bool shadow = true, bool rays = true, bool nearOnly = false, int layer = 0)
        {
            float sq = _square;
            bool steps = _steps;
            _in.Add(new Input
            {
                name = name, home = home, mat = mat, shadow = shadow, rays = rays, nearOnly = nearOnly, layer = layer, kind = kind,
                work = Task.Run(() => { var s = write(); return s.t.Length == 0 ? new List<Square>() : Cut(s.v, s.n, s.uv, s.tan, s.t, kind, sq, steps, nearOnly); }),
            });
        }

        /// <summary>A builder that failed: nothing may go on working for a map that is not there.</summary>
        public void Abort()
        {
            foreach (var i in _in) try { i.work.Wait(); } catch (AggregateException) { }
            _in.Clear();
        }

        /// <summary>Makes the squares; every square of a home is one group with one distance.</summary>
        public void Finish(List<Mesh> made)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var homes = new List<Transform>();
            var at = new SortedDictionary<(int home, int x, int z, bool near), List<(Input i, Square s)>>();
            foreach (var i in _in)
            {
                int home = homes.IndexOf(i.home);
                if (home < 0) { home = homes.Count; homes.Add(i.home); }
                foreach (var s in i.work.Result)
                {
                    var key = (home, s.x, s.z, i.nearOnly);
                    if (!at.TryGetValue(key, out var l)) at[key] = l = new List<(Input, Square)>();
                    l.Add((i, s));
                }
            }
            long waited = clock.ElapsedMilliseconds;
            float bias = Mathf.Max(0.2f, QualitySettings.lodBias);
            foreach (var kv in at)
            {
                var root = new GameObject($"Square_{kv.Key.x}_{kv.Key.z}{(kv.Key.near ? "_near" : "")}");
                root.transform.SetParent(homes[kv.Key.home], false);
                var lists = new[] { new List<Renderer>(), new List<Renderer>(), new List<Renderer>() };
                foreach (var (i, s) in kv.Value)
                    for (int k = 0; k < 3; k++)
                    {
                        var p = s.steps[k];
                        if (p == null || p.t.Length == 0) continue;
                        var mesh = new Mesh { name = i.name + "_" + kv.Key.x + "_" + kv.Key.z + "_" + k };
                        const MeshUpdateFlags Quick = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
                        mesh.SetVertexBufferParams(p.v.Length, Layout);
                        mesh.SetVertexBufferData(p.v, 0, 0, p.v.Length, 0, Quick);
                        mesh.SetIndexBufferParams(p.t.Length, IndexFormat.UInt32);
                        mesh.SetIndexBufferData(p.t, 0, 0, p.t.Length, Quick);
                        mesh.subMeshCount = 1;
                        mesh.SetSubMesh(0, new SubMeshDescriptor(0, p.t.Length) { bounds = p.b, vertexCount = p.v.Length }, Quick);
                        mesh.bounds = p.b;
                        mesh.UploadMeshData(true);
                        made.Add(mesh);
                        var go = new GameObject(mesh.name) { layer = i.layer };
                        go.transform.SetParent(root.transform, false);
                        go.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var r = go.AddComponent<MeshRenderer>();
                        r.sharedMaterial = i.mat;
                        r.shadowCastingMode = i.shadow && (k < 2 || i.kind == Kind.Solid) ? ShadowCastingMode.On : ShadowCastingMode.Off;
                        if (!i.rays) r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                        lists[k].Add(r);
                        Renderers++;
                        if (k == 0) Triangles += p.t.Length / 3; else if (k == 1) Middle += p.t.Length / 3; else Far += p.t.Length / 3;
                    }
                if (!_steps) continue;
                var group = root.AddComponent<LODGroup>();
                // first as steps without numbers: the group measures itself, then the distances become shares of the picture's height
                group.SetLODs(Of(lists, 0.9f, 0.5f, 0f));
                group.RecalculateBounds();
                if (kv.Key.near)
                {
                    group.SetLODs(new[] { new LOD(Mathf.Clamp(group.size * 0.5f / (NearTo * 0.7f) * bias, 0.02f, 0.99f), lists[0].ToArray()) });
                    continue;
                }
                float h1 = group.size * 0.5f / (_to1 * 0.7f) * bias, h2 = group.size * 0.5f / (_to2 * 0.7f) * bias;
                group.SetLODs(Of(lists, Mathf.Clamp(h1, 0.02f, 0.99f), Mathf.Clamp(Mathf.Min(h2, h1 * 0.9f), 0.01f, 0.95f), 0f));
            }
            _in.Clear();
            Debug.Log($"[LR2] MAP SQUARES: {at.Count} squares of {_square} m, {Renderers} renderers, ktris near {Triangles / 1000} middle {Middle / 1000} far {Far / 1000}; waited {waited} ms, meshes {clock.ElapsedMilliseconds - waited} ms");
        }

        private static LOD[] Of(List<Renderer>[] l, float a, float b, float c)
        {
            return new[] { new LOD(a, l[0].ToArray()), new LOD(b, l[1].ToArray()), new LOD(c, l[2].ToArray()) };
        }

        // ------------------------------------------------------------------------------------------ on other threads

        private static List<Square> Cut(Vector3[] v, Vector3[] n, Vector2[] uv, Vector4[] tan, int[] t, Kind kind, float sq, bool steps, bool nearOnly)
        {
            int tris = t.Length / 3;
            // which triangles hang together: points at one place are one
            var at = new int[v.Length];
            var up = new int[v.Length];
            int size = 1024;
            while (size < v.Length * 2) size <<= 1;
            var slot = new int[size];
            for (int i = 0; i < v.Length; i++)
            {
                up[i] = i;
                Vector3 p = v[i];
                uint h = Hash(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
                int k = (int)(h & (uint)(size - 1));
                while (slot[k] != 0 && (v[slot[k] - 1] - p).sqrMagnitude > 1e-6f) k = (k + 1) & (size - 1);
                if (slot[k] == 0) slot[k] = i + 1;
                at[i] = slot[k] - 1;
            }
            int Top(int i) { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; }
            for (int i = 0; i < t.Length; i += 3)
            {
                int a = Top(at[t[i]]), b = Top(at[t[i + 1]]), c = Top(at[t[i + 2]]);
                if (b != a) up[b] = a;
                c = Top(c);
                if (c != a) up[c] = a;
            }
            // pieces in the order of their first triangle, so every PC gets the same
            var piece = new int[v.Length];
            var first = new List<int>();          // triangle lists as chains: head by piece, next by triangle
            var last = new List<int>();
            var next = new int[tris];
            for (int i = 0; i < tris; i++)
            {
                int r = Top(at[t[i * 3]]);
                next[i] = -1;
                if (piece[r] == 0) { first.Add(i); last.Add(i); piece[r] = first.Count; }
                else { int q = piece[r] - 1; next[last[q]] = i; last[q] = i; }
            }
            if (tan == null) tan = Tangents(v, n, uv, t);

            // squares
            var squares = new SortedDictionary<(int, int), List<int>>();
            var count = new Dictionary<(int, int), int>();
            for (int q = 0; q < first.Count; q++)
            {
                Vector3 lo = Vector3.one * 1e9f, hi = -lo;
                int k = 0;
                for (int i = first[q]; i >= 0; i = next[i], k++)
                    for (int j = 0; j < 3; j++) { Vector3 p = v[t[i * 3 + j]]; lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
                Vector3 m = (lo + hi) * 0.5f;
                var key = (Mathf.FloorToInt(m.x / sq), Mathf.FloorToInt(m.z / sq));
                if (!squares.TryGetValue(key, out var l)) { squares[key] = l = new List<int>(); count[key] = 0; }
                l.Add(q); count[key] += k;
            }
            // a handful of triangles is not worth a draw of its own
            var keys = new List<(int, int)>(squares.Keys);
            foreach (var key in keys)
            {
                if (count[key] >= Few || squares.Count < 2) continue;
                (int, int) best = key;
                int near = int.MaxValue;
                foreach (var o in squares.Keys)
                {
                    if (o == key) continue;
                    int d = (o.Item1 - key.Item1) * (o.Item1 - key.Item1) + (o.Item2 - key.Item2) * (o.Item2 - key.Item2);
                    if (count[o] < Few) d += 2;
                    if (d < near) { near = d; best = o; }
                }
                if (near > 8) continue;
                squares[best].AddRange(squares[key]); count[best] += count[key];
                squares.Remove(key); count.Remove(key);
            }

            var all = new List<Square>();
            var grid = new Gather(v.Length);
            foreach (var kv in squares)
            {
                var s = new Square { x = kv.Key.Item1, z = kv.Key.Item2, steps = new Part[3] };
                grid.Begin();
                foreach (int q in kv.Value)
                    for (int i = first[q]; i >= 0; i = next[i]) grid.Copy(v, n, uv, tan, t, i);
                s.steps[0] = grid.End();
                if (steps && !nearOnly)
                    for (int k = 1; k < 3; k++)
                    {
                        grid.Begin();
                        foreach (int q in kv.Value)
                        {
                            if (kind == Kind.Solid) grid.Coarse(v, n, uv, tan, t, first[q], next, k == 1 ? Grid1 : Grid2, k == 1 ? Drop1 : Drop2);
                            else grid.Thin(v, n, uv, tan, t, first[q], next, q, kind == Kind.Blades ? (k == 1 ? 2 : 4) : k == 1 ? 1 : 2, kind == Kind.Blades ? (k == 1 ? 1.7f : 2.8f) : k == 1 ? 1f : 1.6f);
                        }
                        s.steps[k] = grid.End();
                    }
                all.Add(s);
            }
            return all;
        }

        private static uint Hash(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)z * 83492791u;
                h ^= h >> 15; h *= 2654435761u; h ^= h >> 13;
                return h;
            }
        }

        private static Vector4[] Tangents(Vector3[] v, Vector3[] n, Vector2[] uv, int[] t)
        {
            var s = new Vector3[v.Length]; var w = new Vector3[v.Length];
            for (int i = 0; i < t.Length; i += 3)
            {
                int a = t[i], b = t[i + 1], c = t[i + 2];
                Vector3 e = v[b] - v[a], f = v[c] - v[a];
                Vector2 p = uv[b] - uv[a], q = uv[c] - uv[a];
                float d = p.x * q.y - p.y * q.x;
                if (Mathf.Abs(d) < 1e-12f) continue;
                d = 1f / d;
                Vector3 x = (e * q.y - f * p.y) * d, y = (f * p.x - e * q.x) * d;
                x = x.normalized; y = y.normalized;
                s[a] += x; s[b] += x; s[c] += x; w[a] += y; w[b] += y; w[c] += y;
            }
            var o = new Vector4[v.Length];
            for (int i = 0; i < o.Length; i++)
            {
                Vector3 x = s[i] - n[i] * Vector3.Dot(n[i], s[i]);
                float l = x.magnitude;
                if (l < 1e-5f) x = Mathf.Abs(n[i].y) < 0.9f ? Vector3.Cross(Vector3.up, n[i]).normalized : Vector3.right;
                else x /= l;
                o[i] = new Vector4(x.x, x.y, x.z, Vector3.Dot(Vector3.Cross(n[i], x), w[i]) < 0f ? -1f : 1f);
            }
            return o;
        }

        /// <summary>Collects the points and triangles of one mesh.</summary>
        private sealed class Gather
        {
            private readonly List<Vert> _v = new List<Vert>(4096);
            private readonly List<int> _t = new List<int>(8192);
            private readonly int[] _to, _round;
            private int _now;
            private Vector3 _lo, _hi;
            private readonly Dictionary<(int, int), int> _corner = new Dictionary<(int, int), int>();
            private readonly Dictionary<int, (Vector3 sum, int n, int id)> _knot = new Dictionary<int, (Vector3, int, int)>();
            private readonly HashSet<(int, int, int)> _had = new HashSet<(int, int, int)>();

            public Gather(int points) { _to = new int[points]; _round = new int[points]; }

            public void Begin() { _v.Clear(); _t.Clear(); _now++; _lo = Vector3.one * 1e9f; _hi = -_lo; }

            public Part End()
            {
                if (_t.Count == 0) return null;
                var b = new Bounds(); b.SetMinMax(_lo, _hi);
                return new Part { v = _v.ToArray(), t = _t.ToArray(), b = b };
            }

            private int Put(Vector3 p, Vector3 n, Vector2 uv, Vector4 tan)
            {
                _lo = Vector3.Min(_lo, p); _hi = Vector3.Max(_hi, p);
                _v.Add(new Vert { p = p, n = n, t = tan, uv = uv });
                return _v.Count - 1;
            }

            public void Copy(Vector3[] v, Vector3[] n, Vector2[] uv, Vector4[] tan, int[] t, int tri)
            {
                for (int k = 0; k < 3; k++)
                {
                    int i = t[tri * 3 + k];
                    if (_round[i] != _now) { _round[i] = _now; _to[i] = Put(v[i], n[i], uv[i], tan[i]); }
                    _t.Add(_to[i]);
                }
            }

            /// <summary>Every <paramref name="keep"/>-th blade, wider by <paramref name="wide"/> across its length.</summary>
            public void Thin(Vector3[] v, Vector3[] n, Vector2[] uv, Vector4[] tan, int[] t, int first, int[] next, int piece, int keep, float wide)
            {
                if (keep > 1 && Hash(piece, 7, 3) % (uint)keep != 0) return;
                int from = _v.Count;
                for (int i = first; i >= 0; i = next[i]) Copy(v, n, uv, tan, t, i);
                if (wide <= 1f || _v.Count == from) return;
                Vector3 a = _v[from].p, b = a, mid = Vector3.zero;
                for (int i = from; i < _v.Count; i++) { if ((_v[i].p - a).sqrMagnitude > (b - a).sqrMagnitude) b = _v[i].p; mid += _v[i].p; }
                mid /= _v.Count - from;
                Vector3 along = (b - a).normalized;
                for (int i = from; i < _v.Count; i++)
                {
                    var q = _v[i];
                    Vector3 d = q.p - mid, on = along * Vector3.Dot(d, along);
                    q.p = mid + on + (d - on) * wide;
                    _v[i] = q;
                    _lo = Vector3.Min(_lo, q.p); _hi = Vector3.Max(_hi, q.p);
                }
            }

            public void Coarse(Vector3[] v, Vector3[] n, Vector2[] uv, Vector4[] tan, int[] t, int first, int[] next, float grid, float drop)
            {
                // the piece's own axes: its largest face and the longer straight side of it
                float most = -1f, whole = 0f;
                Vector3 ax = Vector3.right, ay = Vector3.up, az = Vector3.forward;
                int tris = 0;
                for (int i = first; i >= 0; i = next[i])
                {
                    Vector3 a = v[t[i * 3]], b = v[t[i * 3 + 1]], c = v[t[i * 3 + 2]], f = Vector3.Cross(b - a, c - a);
                    float area = f.magnitude;
                    whole += area; tris++;
                    if (area <= most || area < 1e-10f) continue;
                    most = area;
                    az = f / area;
                    Vector3 e0 = b - a, e1 = c - b, e2 = a - c;
                    float l0 = e0.sqrMagnitude, l1 = e1.sqrMagnitude, l2 = e2.sqrMagnitude;
                    Vector3 leg = l0 >= l1 && l0 >= l2 ? (l1 > l2 ? e1 : e2) : l1 >= l2 ? (l0 > l2 ? e0 : e2) : (l0 > l1 ? e0 : e1);
                    ax = leg.normalized;
                    ay = Vector3.Cross(az, ax);
                }
                if (most <= 0f) return;
                Vector3 lo = Vector3.one * 1e9f, hi = -lo;
                for (int i = first; i >= 0; i = next[i])
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 p = v[t[i * 3 + k]], q = new Vector3(Vector3.Dot(p, ax), Vector3.Dot(p, ay), Vector3.Dot(p, az));
                        lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q);
                    }
                Vector3 s = hi - lo;
                if (Mathf.Max(s.x, Mathf.Max(s.y, s.z)) < drop) return;
                if (tris > 4)
                {
                    int nx = Steps(s.x, grid), ny = Steps(s.y, grid), nz = Steps(s.z, grid);
                    float kx = nx / Mathf.Max(1e-5f, s.x), ky = ny / Mathf.Max(1e-5f, s.y), kz = nz / Mathf.Max(1e-5f, s.z);
                    _knot.Clear(); _corner.Clear(); _had.Clear();
                    int Knot(Vector3 p)
                    {
                        int x = Mathf.RoundToInt((Vector3.Dot(p, ax) - lo.x) * kx), y = Mathf.RoundToInt((Vector3.Dot(p, ay) - lo.y) * ky), z = Mathf.RoundToInt((Vector3.Dot(p, az) - lo.z) * kz);
                        return x + 1024 * (y + 1024 * z);
                    }
                    for (int i = first; i >= 0; i = next[i])
                        for (int k = 0; k < 3; k++)
                        {
                            Vector3 p = v[t[i * 3 + k]];
                            int id = Knot(p);
                            _knot.TryGetValue(id, out var had);
                            _knot[id] = (had.sum + p, had.n + 1, 0);
                        }
                    Vector3 Mid(int id) { var e = _knot[id]; return e.sum / e.n; }
                    int v0 = _v.Count, t0 = _t.Count;
                    Vector3 lo0 = _lo, hi0 = _hi;
                    float left = 0f;
                    for (int i = first; i >= 0; i = next[i])
                    {
                        int ia = t[i * 3], ib = t[i * 3 + 1], ic = t[i * 3 + 2];
                        int a = Knot(v[ia]), b = Knot(v[ib]), c = Knot(v[ic]);
                        if (a == b || b == c || c == a) continue;
                        // the same face once: turned so that its smallest corner comes first
                        var key = a < b && a < c ? (a, b, c) : b < c ? (b, c, a) : (c, a, b);
                        if (!_had.Add(key)) continue;
                        Vector3 pa = Mid(a), pb = Mid(b), pc = Mid(c), f = Vector3.Cross(pb - pa, pc - pa);
                        float area = f.magnitude;
                        if (area < 1e-8f || Vector3.Dot(f, Vector3.Cross(v[ib] - v[ia], v[ic] - v[ia])) < 0f) continue;
                        left += area;
                        _t.Add(Corner(a, pa, ia)); _t.Add(Corner(b, pb, ib)); _t.Add(Corner(c, pc, ic));
                    }
                    int Corner(int knot, Vector3 p, int i)
                    {
                        Vector3 m = n[i];
                        int way = Mathf.RoundToInt(m.x * 1.6f) + 2 + 5 * (Mathf.RoundToInt(m.y * 1.6f) + 2) + 25 * (Mathf.RoundToInt(m.z * 1.6f) + 2);
                        if (_corner.TryGetValue((knot, way), out int id)) return id;
                        return _corner[(knot, way)] = Put(p, m, uv[i], tan[i]);
                    }
                    if (left > whole * 0.45f && (_t.Count - t0) / 3 < tris) return;
                    // nothing of the body left (a thin wire, a cut cloth), or nothing won: as it was
                    _v.RemoveRange(v0, _v.Count - v0); _t.RemoveRange(t0, _t.Count - t0);
                    _lo = lo0; _hi = hi0;
                }
                for (int i = first; i >= 0; i = next[i]) Copy(v, n, uv, tan, t, i);
            }

            private static int Steps(float size, float grid) => Mathf.Clamp(Mathf.RoundToInt(size / grid), 1, 1000);
        }
    }
}
