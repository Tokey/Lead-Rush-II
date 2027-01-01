using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Desert
{
    /// <summary>A small mesh being made, and after that a pattern that is stamped many times.</summary>
    public sealed class LifeShape
    {
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> t = new List<int>();
        public int Triangles => t.Count / 3;

        public int V(Vector3 p, Vector3 normal, Vector2 at) { v.Add(p); n.Add(normal.normalized); uv.Add(at); return v.Count - 1; }

        /// <summary>A flat triangle that is seen from <paramref name="outward"/>.</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, float scale = 1f)
        {
            Vector3 f = Vector3.Cross(b - a, c - a);
            if (f.sqrMagnitude < 1e-12f) return;
            if (Vector3.Dot(f, outward) < 0f) { var s = b; b = c; c = s; f = -f; }
            f.Normalize();
            float ax = Mathf.Abs(f.x), ay = Mathf.Abs(f.y), az = Mathf.Abs(f.z);
            Vector2 U(Vector3 p) => (ay >= ax && ay >= az ? new Vector2(p.x, p.z) : ax >= az ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y)) * scale;
            int i = V(a, f, U(a)), j = V(b, f, U(b)), k = V(c, f, U(c));
            t.Add(i); t.Add(j); t.Add(k);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, float scale = 1f) { Tri(a, b, c, outward, scale); Tri(a, c, d, outward, scale); }

        /// <summary>How far a leaf's light is turned upwards: less gives a crown its light and dark sides.</summary>
        public float upward = 0.75f;

        /// <summary>A thin leaf or blade seen from both sides; the normals lean upward so neither side goes black.</summary>
        public void Leaf(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            Vector3 f = Vector3.Cross(b - a, c - a);
            if (f.sqrMagnitude < 1e-12f) return;
            f.Normalize(); if (f.y < 0f) { var s = b; b = c; c = s; var su = ub; ub = uc; uc = su; f = -f; }
            // one face: the leaf materials are drawn from both sides, and a normal that leans up serves both
            Vector3 one = (f * (1.2f - upward) + Vector3.up * upward).normalized;
            int i = V(a, one, ua), j = V(b, one, ub), k = V(c, one, uc);
            t.Add(i); t.Add(j); t.Add(k);
        }

        /// <summary>A blade of grass or reed: rises from <paramref name="root"/> along <paramref name="dir"/> and droops by <paramref name="droop"/>.</summary>
        public void Blade(Vector3 root, Vector3 dir, float len, float wide, float droop, int parts)
        {
            Vector3 side = Vector3.Cross(dir, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            side.Normalize();
            Vector3 last = root; float w = wide;
            for (int s = 1; s <= parts; s++)
            {
                float f = s / (float)parts;
                Vector3 next = root + dir * (len * f) + Vector3.down * (droop * f * f);
                float nw = wide * (1f - f * 0.85f);
                float u0 = (s - 1f) / parts, u1 = f;
                if (s == parts) Leaf(last - side * w, last + side * w, next, new Vector2(0f, u0), new Vector2(1f, u0), new Vector2(0.5f, u1));
                else
                {
                    Leaf(last - side * w, last + side * w, next + side * nw, new Vector2(0f, u0), new Vector2(1f, u0), new Vector2(1f, u1));
                    Leaf(last - side * w, next + side * nw, next - side * nw, new Vector2(0f, u0), new Vector2(1f, u1), new Vector2(0f, u1));
                }
                last = next; w = nw;
            }
        }

        /// <summary>A round bar through the points, smooth; ends closed when asked.</summary>
        public void Tube(IList<Vector3> path, IList<float> radius, int sides, bool caps = false, float vScale = 1f)
        {
            int rings = path.Count, first = v.Count;
            Vector3 side = Vector3.right;
            float along = 0f;
            for (int r = 0; r < rings; r++)
            {
                Vector3 d = (path[Mathf.Min(r + 1, rings - 1)] - path[Mathf.Max(r - 1, 0)]).normalized;
                // the frame is carried from ring to ring, so the bar does not twist
                Vector3 a = side - d * Vector3.Dot(side, d);
                if (a.sqrMagnitude < 1e-4f) a = Vector3.forward - d * d.z;
                a.Normalize();
                Vector3 b = Vector3.Cross(a, d);
                side = a;
                if (r > 0) along += Vector3.Distance(path[r], path[r - 1]);
                for (int s = 0; s <= sides; s++)
                {
                    float ang = s / (float)sides * Mathf.PI * 2f;
                    Vector3 o = a * Mathf.Cos(ang) + b * Mathf.Sin(ang);
                    V(path[r] + o * radius[r], o, new Vector2(s / (float)sides, along * vScale));
                }
            }
            int st = sides + 1;
            for (int r = 0; r + 1 < rings; r++)
                for (int s = 0; s < sides; s++)
                {
                    int i0 = first + r * st + s, i1 = i0 + 1, i2 = i0 + st, i3 = i2 + 1;
                    Face(i0, i2, i1); Face(i1, i2, i3);
                }
            if (!caps) return;
            for (int end = 0; end < 2; end++)
            {
                int r = end == 0 ? 0 : rings - 1;
                Vector3 d = end == 0 ? path[0] - path[1] : path[rings - 1] - path[rings - 2];
                for (int s = 1; s + 1 < sides; s++) Tri(v[first + r * st], v[first + r * st + s], v[first + r * st + s + 1], d);
            }
        }

        private void Face(int a, int b, int c)
        {
            Vector3 f = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (Vector3.Dot(f, n[a] + n[b] + n[c]) < 0f) { t.Add(a); t.Add(c); t.Add(b); }
            else { t.Add(a); t.Add(b); t.Add(c); }
        }

        /// <summary>A box with chamfered edges and corners pushed a little out of true.</summary>
        public void Block(Vector3 centre, Vector3 size, Quaternion turn, float bevel, float jitter, System.Random rng)
        {
            Vector3 h = size * 0.5f;
            float b = Mathf.Min(bevel, 0.4f * Mathf.Min(size.x, Mathf.Min(size.y, size.z)));
            var off = new Vector3[8];
            for (int i = 0; i < 8; i++)
                off[i] = rng == null ? Vector3.zero : new Vector3(Signed(rng), Signed(rng), Signed(rng)) * jitter;
            Vector3 P(float x, float y, float z)
            {
                int i = (x > 0 ? 1 : 0) | (y > 0 ? 2 : 0) | (z > 0 ? 4 : 0);
                return centre + turn * (new Vector3(x, y, z) + off[i]);
            }
            float ix = h.x - b, iy = h.y - b, iz = h.z - b;
            for (int s = -1; s <= 1; s += 2)
            {
                Quad(P(s * h.x, -iy, -iz), P(s * h.x, iy, -iz), P(s * h.x, iy, iz), P(s * h.x, -iy, iz), turn * Vector3.right * s);
                Quad(P(-ix, s * h.y, -iz), P(ix, s * h.y, -iz), P(ix, s * h.y, iz), P(-ix, s * h.y, iz), turn * Vector3.up * s);
                Quad(P(-ix, -iy, s * h.z), P(ix, -iy, s * h.z), P(ix, iy, s * h.z), P(-ix, iy, s * h.z), turn * Vector3.forward * s);
            }
            if (b <= 0f) return;
            for (int s = -1; s <= 1; s += 2)
                for (int q = -1; q <= 1; q += 2)
                {
                    Quad(P(-ix, s * h.y, q * iz), P(ix, s * h.y, q * iz), P(ix, s * iy, q * h.z), P(-ix, s * iy, q * h.z), turn * new Vector3(0, s, q));
                    Quad(P(s * h.x, -iy, q * iz), P(s * h.x, iy, q * iz), P(s * ix, iy, q * h.z), P(s * ix, -iy, q * h.z), turn * new Vector3(s, 0, q));
                    Quad(P(s * h.x, q * iy, -iz), P(s * h.x, q * iy, iz), P(s * ix, q * h.y, iz), P(s * ix, q * h.y, -iz), turn * new Vector3(s, q, 0));
                    for (int u = -1; u <= 1; u += 2) Tri(P(s * h.x, q * iy, u * iz), P(s * ix, q * h.y, u * iz), P(s * ix, q * iy, u * h.z), turn * new Vector3(s, q, u));
                }
        }

        public static float Signed(System.Random r) => (float)r.NextDouble() * 2f - 1f;

        private static List<Vector3> s_ico; private static readonly List<int[]>[] s_faces = new List<int[]>[4];

        private static void Ico()
        {
            if (s_ico != null) return;
            float p = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var v = new List<Vector3> { new Vector3(-1, p, 0), new Vector3(1, p, 0), new Vector3(-1, -p, 0), new Vector3(1, -p, 0), new Vector3(0, -1, p), new Vector3(0, 1, p),
                new Vector3(0, -1, -p), new Vector3(0, 1, -p), new Vector3(p, 0, -1), new Vector3(p, 0, 1), new Vector3(-p, 0, -1), new Vector3(-p, 0, 1) };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var f = new List<int[]>();
            int[] all = { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8, 3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            for (int i = 0; i < all.Length; i += 3) f.Add(new[] { all[i], all[i + 1], all[i + 2] });
            s_faces[0] = f;
            var mid = new Dictionary<long, int>();
            for (int level = 1; level < 4; level++)
            {
                var next = new List<int[]>();
                int Mid(int a, int b)
                {
                    long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (!mid.TryGetValue(k, out int m)) { m = v.Count; v.Add((v[a] + v[b]).normalized); mid[k] = m; }
                    return m;
                }
                foreach (var q in s_faces[level - 1])
                {
                    int a = Mid(q[0], q[1]), b = Mid(q[1], q[2]), c = Mid(q[2], q[0]);
                    next.Add(new[] { q[0], a, c }); next.Add(new[] { q[1], b, a }); next.Add(new[] { q[2], c, b }); next.Add(new[] { a, b, c });
                }
                s_faces[level] = next;
            }
            s_ico = v;
        }

        /// <summary>A stone: a ball cut by random flat planes, with beds in it and a rough skin; faceted.</summary>
        public void Stone(Vector3 centre, Vector3 radius, int level, float rough, System.Random rng, Quaternion turn)
        {
            Ico();
            var cut = new Vector4[level >= 2 ? 14 : 7];
            for (int i = 0; i < cut.Length; i++)
            {
                var d = new Vector3(Signed(rng), Signed(rng) * 0.7f, Signed(rng)).normalized;
                cut[i] = new Vector4(d.x, d.y, d.z, 0.58f + (float)rng.NextDouble() * 0.3f);
            }
            float a = (float)rng.NextDouble() * 9f, b = (float)rng.NextDouble() * 9f;
            var at = new Vector3[s_ico.Count];
            var done = new bool[s_ico.Count];
            Vector3 P(int i)
            {
                if (done[i]) return at[i];
                Vector3 d = s_ico[i], p = d;
                for (int k = 0; k < cut.Length; k++)
                {
                    var c = cut[k];
                    float over = p.x * c.x + p.y * c.y + p.z * c.z - c.w;
                    if (over > 0f) p -= new Vector3(c.x, c.y, c.z) * over;
                }
                float n = Mathf.PerlinNoise(d.x * 2.3f + a, d.z * 2.3f + d.y * 1.7f + b) - 0.5f;
                float fine = Mathf.PerlinNoise(d.x * 6f + b, d.y * 6f + d.z * 4f + a) - 0.5f;
                float bed = Mathf.Sin(d.y * 11f + a) > 0.55f ? 1f - rough * 0.35f : 1f;
                p *= (1f + (n * 0.95f + fine * (level >= 3 ? 0.34f : 0.18f)) * rough) * bed;
                if (level >= 3) p *= 1f - 0.05f * Mathf.Max(0f, Mathf.Sin(d.y * 23f + fine * 5f + b) - 0.55f) * 2.2f;
                p = Vector3.Scale(p, radius);
                done[i] = true;
                return at[i] = centre + turn * p;
            }
            int first = v.Count;
            foreach (var f in s_faces[level])
            {
                Vector3 x = P(f[0]), y = P(f[1]), z = P(f[2]);
                Tri(x, y, z, (x + y + z) / 3f - centre);
            }
            if (level >= 2) Soften(first, 0.80f);
        }

        /// <summary>Rounds off where faces meet at a small angle; sharp breaks stay sharp.</summary>
        private void Soften(int first, float least)
        {
            var at = new Dictionary<Vector3, List<int>>();
            for (int i = first; i < v.Count; i++)
            {
                if (!at.TryGetValue(v[i], out var l)) at[v[i]] = l = new List<int>(6);
                l.Add(i);
            }
            var soft = new Vector3[v.Count - first];
            foreach (var l in at.Values)
                foreach (int i in l)
                {
                    Vector3 sum = Vector3.zero;
                    foreach (int k in l) if (Vector3.Dot(n[i], n[k]) > least) sum += n[k];
                    soft[i - first] = sum.normalized;
                }
            for (int i = first; i < v.Count; i++) n[i] = soft[i - first];
        }
    }

    /// <summary>
    /// Collects stamped shapes by layer, square and material and makes one mesh for each square (a sub-mesh for each material).
    /// Layer 0: litter, seen only near. Layer 1: plants and larger things of the field. Layer 2: outside the field, no shadows.
    /// </summary>
    public sealed class LifeBins
    {
        private const float NearSquare = 24f, MidSquare = 32f;
        private readonly SortedDictionary<(int layer, int x, int z), SortedDictionary<int, Todo>> _cells = new SortedDictionary<(int, int, int), SortedDictionary<int, Todo>>();
        public readonly long[] Triangles = new long[3];
        public int Renderers;
        public readonly SortedDictionary<(int, LifeMat), long> ByMat = new SortedDictionary<(int, LifeMat), long>();

        public void Add(int layer, LifeMat mat, LifeShape s, Vector3 at, Quaternion turn, Vector3 scale) =>
            Stamp(layer, mat, s, at, Matrix4x4.TRS(at, turn, scale), turn, scale);

        private struct Copy { public LifeShape s; public Matrix4x4 m; public Quaternion turn; public Vector3 scale; }
        private sealed class Todo { public readonly List<Copy> copies = new List<Copy>(); public int verts, indices; }

        // the shapes are not changed after they are added: copying them is left to Finish, which does it on all processors
        private void Stamp(int layer, LifeMat mat, LifeShape s, Vector3 at, Matrix4x4 m, Quaternion turn, Vector3 scale)
        {
            if (s.t.Count == 0) return;
            (int, int, int) key = layer == 2 ? (2, at.x > 0f ? 1 : 0, at.z > 0f ? 1 : 0)
                : (layer, Mathf.FloorToInt(at.x / (layer == 0 ? NearSquare : MidSquare)), Mathf.FloorToInt(at.z / (layer == 0 ? NearSquare : MidSquare)));
            // straw, twigs and small goods cast no shadow: one would not see it, and the sun's maps are spared (a key of its own)
            if (layer == 1 && (mat == LifeMat.Straw || mat == LifeMat.Twig || mat == LifeMat.Pebble || mat == LifeMat.Sand || mat == LifeMat.Pale
                || mat == LifeMat.Cloth || mat == LifeMat.Metal || mat == LifeMat.Brass || mat == LifeMat.Glass)) key.Item1 = 3;
            if (!_cells.TryGetValue(key, out var mats)) _cells[key] = mats = new SortedDictionary<int, Todo>();
            if (!mats.TryGetValue((int)mat, out var todo)) mats[(int)mat] = todo = new Todo();
            todo.copies.Add(new Copy { s = s, m = m, turn = turn, scale = scale });
            todo.verts += s.v.Count; todo.indices += s.t.Count;
            Triangles[layer] += s.t.Count / 3;
            ByMat.TryGetValue((layer, mat), out long had); ByMat[(layer, mat)] = had + s.t.Count / 3;
        }

        private sealed class Cell
        {
            public Vector3[] v, n; public Vector2[] uv; public Vector4[] tan;
            public int[][] tri; public int[] mats;
        }

        // one surface of a layer over the whole map, for the squares
        private static LR2MapCells.Shape Whole(List<Todo> parts, int mat)
        {
            var cells = new Cell[parts.Count];
            int verts = 0, indices = 0;
            for (int i = 0; i < cells.Length; i++)
            {
                cells[i] = Write(new SortedDictionary<int, Todo> { [mat] = parts[i] });
                verts += cells[i].v.Length; indices += cells[i].tri[0].Length;
            }
            var s = new LR2MapCells.Shape { v = new Vector3[verts], n = new Vector3[verts], uv = new Vector2[verts], tan = new Vector4[verts], t = new int[indices] };
            int at = 0, w = 0;
            foreach (var c in cells)
            {
                c.v.CopyTo(s.v, at); c.n.CopyTo(s.n, at); c.uv.CopyTo(s.uv, at); c.tan.CopyTo(s.tan, at);
                foreach (int i in c.tri[0]) s.t[w++] = at + i;
                at += c.v.Length;
            }
            return s;
        }

        private static LR2MapCells.Kind KindOf(LifeMat m) => m == LifeMat.Straw || m == LifeMat.Twig ? LR2MapCells.Kind.Blades
            : m == LifeMat.Frond || m == LifeMat.Leaf ? LR2MapCells.Kind.Leaves : LR2MapCells.Kind.Solid;

        private static bool s_badSaid;

        private static Cell Write(SortedDictionary<int, Todo> mats)
        {
            int verts = 0;
            foreach (var t in mats.Values) verts += t.verts;
            var cell = new Cell { v = new Vector3[verts], n = new Vector3[verts], uv = new Vector2[verts], tan = new Vector4[verts], tri = new int[mats.Count][], mats = new int[mats.Count] };
            int at = 0, sub = 0;
            foreach (var part in mats)
            {
                var index = cell.tri[sub] = new int[part.Value.indices];
                cell.mats[sub++] = part.Key;
                int w = 0;
                foreach (var copy in part.Value.copies)
                {
                    var s = copy.s;
                    var m = copy.m;
                    var turn = copy.turn;
                    var scale = copy.scale;
                    var inv = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
                    // written out: this runs a million times and the calls cost more than the sums
                    float nx = turn.x, ny = turn.y, nz = turn.z, nw = turn.w;
                    float r00 = 1f - 2f * (ny * ny + nz * nz), r01 = 2f * (nx * ny - nz * nw), r02 = 2f * (nx * nz + ny * nw);
                    float r10 = 2f * (nx * ny + nz * nw), r11 = 1f - 2f * (nx * nx + nz * nz), r12 = 2f * (ny * nz - nx * nw);
                    float r20 = 2f * (nx * nz - ny * nw), r21 = 2f * (ny * nz + nx * nw), r22 = 1f - 2f * (nx * nx + ny * ny);
                    float m00 = m.m00, m01 = m.m01, m02 = m.m02, m03 = m.m03, m10 = m.m10, m11 = m.m11, m12 = m.m12, m13 = m.m13, m20 = m.m20, m21 = m.m21, m22 = m.m22, m23 = m.m23;
                    bool even = scale.x == scale.y && scale.y == scale.z;
                    int first = at, count = s.v.Count;
                    for (int i = 0; i < count; i++, at++)
                    {
                        Vector3 p = s.v[i], q = s.n[i];
                        cell.v[at] = new Vector3(m00 * p.x + m01 * p.y + m02 * p.z + m03, m10 * p.x + m11 * p.y + m12 * p.z + m13, m20 * p.x + m21 * p.y + m22 * p.z + m23);
                        if (!even) { q.x *= inv.x; q.y *= inv.y; q.z *= inv.z; float l = 1f / Mathf.Max(1e-6f, Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z)); q.x *= l; q.y *= l; q.z *= l; }
                        var n = new Vector3(r00 * q.x + r01 * q.y + r02 * q.z, r10 * q.x + r11 * q.y + r12 * q.z, r20 * q.x + r21 * q.y + r22 * q.z);
                        // a point that is no number would spoil the whole square's bounds: it goes to where the thing stands
                        Vector3 w3 = cell.v[at];
                        if (float.IsNaN(w3.x + w3.y + w3.z))
                        {
                            var home = new Vector3(m03, m13, m23);
                            cell.v[at] = float.IsNaN(home.x + home.y + home.z) ? Vector3.zero : home;
                            if (!s_badSaid) { s_badSaid = true; Debug.LogWarning($"[LR2] desert life: a bad point in {(LifeMat)part.Key}, shape {float.IsNaN(p.x + p.y + p.z)}"); }
                        }
                        if (float.IsNaN(n.x + n.y + n.z)) n = Vector3.up;
                        cell.n[at] = n;
                        cell.uv[at] = s.uv[i];
                        float side = Mathf.Sqrt(n.x * n.x + n.z * n.z);
                        cell.tan[at] = side > 0.001f ? new Vector4(n.z / side, 0f, -n.x / side, -1f) : new Vector4(1f, 0f, 0f, -1f);
                    }
                    for (int i = 0; i < s.t.Count; i++) index[w++] = first + s.t[i];
                }
            }
            return cell;
        }

        /// <summary>A shape whose points are places in the world already; <paramref name="anchor"/> says in which square it goes.</summary>
        public void World(int layer, LifeMat mat, LifeShape s, Vector3 anchor) => Stamp(layer, mat, s, anchor, Matrix4x4.identity, Quaternion.identity, Vector3.one);

        public void Add(int layer, LifeMat mat, LifeShape s, Vector3 at, float yaw = 0f, float scale = 1f) =>
            Add(layer, mat, s, at, Quaternion.Euler(0f, yaw, 0f), Vector3.one * scale);

        public void Finish(DesertContext c, Transform home, DesertLifeRun run)
        {
            // what stands on the field: by surface into the map's squares with distance steps
            var field = new SortedDictionary<(int layer, int mat), List<Todo>>();
            var todo = new List<KeyValuePair<(int layer, int x, int z), SortedDictionary<int, Todo>>>();
            foreach (var kv in _cells)
            {
                if (kv.Key.layer != 1 && kv.Key.layer != 3) { todo.Add(kv); continue; }
                foreach (var m in kv.Value)
                {
                    if (!field.TryGetValue((kv.Key.layer, m.Key), out var l)) field[(kv.Key.layer, m.Key)] = l = new List<Todo>();
                    l.Add(m.Value);
                }
            }
            foreach (var kv in field)
            {
                int mat = kv.Key.mat;
                var parts = kv.Value;
                c.Cells.Add(home, "Life_" + (LifeMat)mat, DesertLifeMaterials.Get((LifeMat)mat), () => Whole(parts, mat), KindOf((LifeMat)mat), kv.Key.layer == 1, false);
            }
            var cells = new Cell[todo.Count];
            System.Threading.Tasks.Parallel.For(0, todo.Count, i => cells[i] = Write(todo[i].Value));
            for (int at = 0; at < todo.Count; at++)
            {
                var kv = todo[at];
                var cell = cells[at];
                var go = new GameObject($"Life_{kv.Key.layer}_{kv.Key.x}_{kv.Key.z}");
                go.transform.SetParent(home, false);
                var mesh = new Mesh { name = go.name, indexFormat = IndexFormat.UInt32 };
                var mats = new Material[cell.mats.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = DesertLifeMaterials.Get((LifeMat)cell.mats[i]);
                mesh.SetVertices(cell.v); mesh.SetNormals(cell.n); mesh.SetUVs(0, cell.uv); mesh.SetTangents(cell.tan);
                mesh.subMeshCount = mats.Length;
                for (int i = 0; i < mats.Length; i++) mesh.SetTriangles(cell.tri[i], i, false);
                mesh.RecalculateBounds();
                if (!c.Editor) mesh.UploadMeshData(true);
                c.MergedMeshes.Add(mesh);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                if (kv.Key.layer == 0 && run != null) run.Near(r);
                Renderers++;
            }
            _cells.Clear();
        }
    }
}
