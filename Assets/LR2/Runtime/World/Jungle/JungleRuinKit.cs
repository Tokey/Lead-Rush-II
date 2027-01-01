using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.Jungle
{
    /// <summary>Mesh builder of the man made things: chipped blocks, tubes, carved outlines and cloth, merged by material and by third of the map.</summary>
    internal sealed class RuinKit
    {
        private sealed class Buf
        {
            public readonly List<Vector3> v = new List<Vector3>(2048), n = new List<Vector3>(2048);
            public readonly List<Vector2> uv = new List<Vector2>(2048);
            public readonly List<int> t = new List<int>(4096);
        }

        private readonly Dictionary<int, Buf> _bufs = new Dictionary<int, Buf>();
        private Buf _b;
        private RM _mat;
        private bool _small;
        private int _area;
        private Matrix4x4 _m = Matrix4x4.identity;
        public int Triangles { get; private set; }
        public int Renderers { get; private set; }

        /// <summary>Space of the points that come in (no scale).</summary>
        public Matrix4x4 At { get => _m; set => _m = value; }
        public void Space(Vector3 p, Quaternion q) => _m = Matrix4x4.TRS(p, q, Vector3.one);
        public void World() => _m = Matrix4x4.identity;

        /// <summary>Material of what follows; small: no shadow, not in the ray traced scene.</summary>
        public void Use(RM m, bool small = false) { _mat = m; _small = small; _b = null; }

        private void Seat(Vector3 world)
        {
            int area = world.x < -13f ? 0 : world.x < 13f ? 1 : 2;
            if (_b != null && area == _area) return;
            _area = area;
            int key = (int)_mat * 8 + area * 2 + (_small ? 1 : 0);
            if (!_bufs.TryGetValue(key, out _b)) _bufs[key] = _b = new Buf();
        }

        private static Vector2 Uv(Vector3 p, Vector3 n)
        {
            float x = Mathf.Abs(n.x), y = Mathf.Abs(n.y), z = Mathf.Abs(n.z);
            if (y >= x && y >= z) return new Vector2(p.x, p.z);
            return x >= z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
        }

        private int Vert(Vector3 p, Vector3 n)
        {
            _b.v.Add(p); _b.n.Add(n); _b.uv.Add(Uv(p, n));
            return _b.v.Count - 1;
        }

        private void Face(int a, int b, int c)
        {
            Vector3 g = Vector3.Cross(_b.v[b] - _b.v[a], _b.v[c] - _b.v[a]);
            if (g.sqrMagnitude < 1e-12f) return;
            bool keep = Vector3.Dot(g, _b.n[a] + _b.n[b] + _b.n[c]) >= 0f;
            _b.t.Add(a); _b.t.Add(keep ? b : c); _b.t.Add(keep ? c : b);
            Triangles++;
        }

        /// <summary>Flat triangle; its front is the side toward <paramref name="outward"/> (local space).</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            a = _m.MultiplyPoint3x4(a); b = _m.MultiplyPoint3x4(b); c = _m.MultiplyPoint3x4(c);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) return;
            n.Normalize();
            if (Vector3.Dot(n, _m.MultiplyVector(outward)) < 0f) n = -n;
            Seat(a);
            Face(Vert(a, n), Vert(b, n), Vert(c, n));
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward) { Tri(a, b, c, outward); Tri(a, c, d, outward); }

        /// <summary>A box with chamfered edges; every corner is cut and shifted its own way, some are knocked off.</summary>
        public void Block(Vector3 centre, Quaternion q, Vector3 size, float bevel, System.Random rng, float chip = 0.18f, float jitter = 0.012f)
        {
            Vector3 h = size * 0.5f;
            if (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) < 0.44f)
            {
                // small stuff: a knocked about box is enough
                var p = new Vector3[8];
                for (int i = 0; i < 8; i++)
                    p[i] = centre + q * (new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z) * (1f - 0.25f * chip * (float)rng.NextDouble()));
                for (int s = 0; s < 2; s++)
                {
                    float sign = s == 0 ? -1f : 1f;
                    Quad(p[s], p[s | 2], p[s | 6], p[s | 4], q * new Vector3(sign, 0f, 0f));
                    Quad(p[s * 2], p[s * 2 | 1], p[s * 2 | 5], p[s * 2 | 4], q * new Vector3(0f, sign, 0f));
                    Quad(p[s * 4], p[s * 4 | 1], p[s * 4 | 3], p[s * 4 | 2], q * new Vector3(0f, 0f, sign));
                }
                return;
            }
            float most = Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.9f;
            var vx = new Vector3[8]; var vy = new Vector3[8]; var vz = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                float sx = (i & 1) == 0 ? -1f : 1f, sy = (i & 2) == 0 ? -1f : 1f, sz = (i & 4) == 0 ? -1f : 1f;
                float k = Mathf.Min(most, bevel * (0.6f + (float)rng.NextDouble()));
                if (rng.NextDouble() < chip * 0.6f) k = Mathf.Min(most, bevel * (2f + 2.2f * (float)rng.NextDouble()));
                Vector3 off = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * (2f * jitter);
                vx[i] = centre + q * (new Vector3(sx * h.x, sy * (h.y - k), sz * (h.z - k)) + off);
                vy[i] = centre + q * (new Vector3(sx * (h.x - k), sy * h.y, sz * (h.z - k)) + off);
                vz[i] = centre + q * (new Vector3(sx * (h.x - k), sy * (h.y - k), sz * h.z) + off);
            }
            for (int s = 0; s < 2; s++)
            {
                int x = s, y = s * 2, z = s * 4;
                float sign = s == 0 ? -1f : 1f;
                Quad(vx[x], vx[x | 2], vx[x | 6], vx[x | 4], q * new Vector3(sign, 0f, 0f));
                Quad(vy[y], vy[y | 1], vy[y | 5], vy[y | 4], q * new Vector3(0f, sign, 0f));
                Quad(vz[z], vz[z | 1], vz[z | 3], vz[z | 2], q * new Vector3(0f, 0f, sign));
            }
            for (int a = 0; a < 2; a++)
                for (int b = 0; b < 2; b++)
                {
                    float u = a == 0 ? -1f : 1f, w = b == 0 ? -1f : 1f;
                    int x0 = a * 2 + b * 4; Quad(vy[x0], vy[x0 | 1], vz[x0 | 1], vz[x0], q * new Vector3(0f, u, w));
                    int y0 = a + b * 4; Quad(vx[y0], vx[y0 | 2], vz[y0 | 2], vz[y0], q * new Vector3(u, 0f, w));
                    int z0 = a + b * 2; Quad(vx[z0], vx[z0 | 4], vy[z0 | 4], vy[z0], q * new Vector3(u, w, 0f));
                }
            for (int i = 0; i < 8; i++)
                Tri(vx[i], vy[i], vz[i], q * new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
        }

        /// <summary>A plain sharp box for small or thin parts.</summary>
        public void Box(Vector3 c, Vector3 size, Quaternion q)
        {
            Vector3 x = q * new Vector3(size.x * 0.5f, 0f, 0f), y = q * new Vector3(0f, size.y * 0.5f, 0f), z = q * new Vector3(0f, 0f, size.z * 0.5f);
            Quad(c + x - y - z, c + x + y - z, c + x + y + z, c + x - y + z, x);
            Quad(c - x - y - z, c - x + y - z, c - x + y + z, c - x - y + z, -x);
            Quad(c + y - x - z, c + y + x - z, c + y + x + z, c + y - x + z, y);
            Quad(c - y - x - z, c - y + x - z, c - y + x + z, c - y - x + z, -y);
            Quad(c + z - x - y, c + z + x - y, c + z + x + y, c + z - x + y, z);
            Quad(c - z - x - y, c - z + x - y, c - z + x + y, c - z - x + y, -z);
        }

        public void Box(Vector3 c, Vector3 size) => Box(c, size, Quaternion.identity);

        /// <summary>A bar between two points.</summary>
        public void Beam(Vector3 a, Vector3 b, float wide, float thick)
        {
            Vector3 d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            var q = Quaternion.LookRotation(d.normalized, Mathf.Abs(d.normalized.y) > 0.99f ? Vector3.right : Vector3.up);
            Box((a + b) * 0.5f, new Vector3(wide, thick, d.magnitude), q);
        }

        /// <summary>Round tube along a path, radius from r0 to r1, smooth, with end discs.</summary>
        public void Tube(IList<Vector3> path, float r0, float r1, int sides, bool caps = true, float rough = 0f, int seed = 0)
        {
            int n = path.Count;
            if (n < 2) return;
            var rng = new System.Random(seed);
            Vector3 side = Vector3.zero;
            var ring = new int[n * (sides + 1)];
            Vector3 first = _m.MultiplyPoint3x4(path[0]);
            _b = null; Seat(first);
            for (int i = 0; i < n; i++)
            {
                Vector3 d = (path[Mathf.Min(i + 1, n - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                if (i == 0) side = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                else side = Vector3.ProjectOnPlane(side, d).normalized;
                Vector3 up = Vector3.Cross(d, side);
                float r = Mathf.Lerp(r0, r1, i / (float)(n - 1));
                int start = 0;
                for (int s = 0; s <= sides; s++)
                {
                    float a = s * Mathf.PI * 2f / sides;
                    Vector3 o = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                    float rr = r * (1f + (s == sides ? 0f : rough * ((float)rng.NextDouble() - 0.5f)));
                    Vector3 p = s == sides ? _b.v[start] : _m.MultiplyPoint3x4(path[i] + o * rr);
                    ring[i * (sides + 1) + s] = Vert(p, _m.MultiplyVector(o));
                    if (s == 0) start = ring[i * (sides + 1)];
                }
            }
            for (int i = 0; i + 1 < n; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a = ring[i * (sides + 1) + s], b = ring[i * (sides + 1) + s + 1], c = ring[(i + 1) * (sides + 1) + s + 1], d = ring[(i + 1) * (sides + 1) + s];
                    Face(a, b, c); Face(a, c, d);
                }
            if (!caps) return;
            for (int e = 0; e < 2; e++)
            {
                int i = e == 0 ? 0 : n - 1;
                Vector3 d = (path[Mathf.Min(i + 1, n - 1)] - path[Mathf.Max(i - 1, 0)]).normalized * (e == 0 ? -1f : 1f);
                Vector3 nw = _m.MultiplyVector(d);
                int mid = Vert(_m.MultiplyPoint3x4(path[i]), nw);
                int prev = Vert(_b.v[ring[i * (sides + 1)]], nw);
                for (int s = 1; s <= sides; s++)
                {
                    int next = Vert(_b.v[ring[i * (sides + 1) + s]], nw);
                    Face(mid, prev, next);
                    prev = next;
                }
            }
        }

        public void Rod(Vector3 a, Vector3 b, float r, int sides = 6, bool caps = true) => Tube(new[] { a, b }, r, r, sides, caps);

        /// <summary>A hanging rope or wire.</summary>
        public void Cable(Vector3 a, Vector3 b, float sag, float r, int parts = 8)
        {
            var p = new Vector3[parts + 1];
            for (int i = 0; i <= parts; i++)
            {
                float u = i / (float)parts;
                p[i] = Vector3.Lerp(a, b, u) + Vector3.down * (sag * 4f * u * (1f - u));
            }
            Tube(p, r, r, 4, false);
        }

        /// <summary>Rivet or bolt head on a face.</summary>
        public void Rivet(Vector3 at, Vector3 normal, float r)
        {
            Vector3 u = Vector3.Cross(normal, Mathf.Abs(normal.y) > 0.9f ? Vector3.right : Vector3.up).normalized, w = Vector3.Cross(normal, u);
            Vector3 top = at + normal * (r * 0.8f);
            for (int i = 0; i < 5; i++)
            {
                float a = i * Mathf.PI * 0.4f, b = a + Mathf.PI * 0.4f;
                Vector3 p = at + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * r, o = at + (u * Mathf.Cos(b) + w * Mathf.Sin(b)) * r;
                Tri(p, o, top, p + o - at * 2f + normal * r);
            }
        }

        /// <summary>A flat outline (no self crossing) standing <paramref name="depth"/> out of a face, its top a little smaller: carvings and plates.</summary>
        public void Relief(IList<Vector2> poly, Vector3 origin, Vector3 right, Vector3 up, Vector3 outward, float depth, float shrink = 0.86f)
        {
            int n = poly.Count;
            Vector2 mid = Vector2.zero;
            for (int i = 0; i < n; i++) mid += poly[i];
            mid /= n;
            var foot = new Vector3[n]; var top = new Vector3[n];
            var flat = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                flat[i] = mid + (poly[i] - mid) * shrink;
                foot[i] = origin + right * poly[i].x + up * poly[i].y;
                top[i] = origin + right * flat[i].x + up * flat[i].y + outward * depth;
            }
            Vector3 centre = origin + right * mid.x + up * mid.y;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Quad(foot[i], foot[j], top[j], top[i], (foot[i] + foot[j]) * 0.5f - centre + outward * 0.02f);
            }
            foreach (int k in Ears(flat)) _ears.Add(k);
            for (int i = 0; i + 2 < _ears.Count; i += 3) Tri(top[_ears[i]], top[_ears[i + 1]], top[_ears[i + 2]], outward);
            _ears.Clear();
        }

        private readonly List<int> _ears = new List<int>();

        private static List<int> Ears(Vector2[] p)
        {
            var left = new List<int>();
            for (int i = 0; i < p.Length; i++) left.Add(i);
            float area = 0f;
            for (int i = 0; i < p.Length; i++) { var a = p[i]; var b = p[(i + 1) % p.Length]; area += a.x * b.y - b.x * a.y; }
            float turn = area >= 0f ? 1f : -1f;
            var o = new List<int>();
            int guard = 200;
            while (left.Count > 3 && guard-- > 0)
            {
                bool cut = false;
                for (int i = 0; i < left.Count && !cut; i++)
                {
                    int i0 = left[(i + left.Count - 1) % left.Count], i1 = left[i], i2 = left[(i + 1) % left.Count];
                    Vector2 a = p[i0], b = p[i1], c = p[i2];
                    if (((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x)) * turn <= 0f) continue;
                    bool inside = false;
                    foreach (int k in left)
                        if (k != i0 && k != i1 && k != i2 && In(p[k], a, b, c)) { inside = true; break; }
                    if (inside) continue;
                    o.Add(i0); o.Add(i1); o.Add(i2);
                    left.RemoveAt(i);
                    cut = true;
                }
                if (!cut) break;
            }
            if (left.Count == 3) o.AddRange(left);
            return o;
        }

        private static bool In(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float Side(Vector2 u, Vector2 v) => (v.x - u.x) * (p.y - u.y) - (v.y - u.y) * (p.x - u.x);
            float x = Side(a, b), y = Side(b, c), z = Side(c, a);
            return (x >= 0f && y >= 0f && z >= 0f) || (x <= 0f && y <= 0f && z <= 0f);
        }

        /// <summary>A two sided smooth sheet from a function over 0..1 (cloth, skin, torn plate). <paramref name="hole"/> leaves cells out.</summary>
        public void Sheet(Func<float, float, Vector3> f, int nx, int ny, float thick, Func<int, int, bool> hole = null, bool closed = false, Func<int, int, int, bool> cut = null)
        {
            var g = new Vector3[nx + 1, ny + 1];
            for (int i = 0; i <= nx; i++) for (int j = 0; j <= ny; j++) g[i, j] = _m.MultiplyPoint3x4(f(i / (float)nx, j / (float)ny));
            var nn = new Vector3[nx + 1, ny + 1];
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= ny; j++)
                {
                    Vector3 a = g[Mathf.Min(i + 1, nx), j] - g[Mathf.Max(i - 1, 0), j], b = g[i, Mathf.Min(j + 1, ny)] - g[i, Mathf.Max(j - 1, 0)], n = Vector3.Cross(a, b);
                    nn[i, j] = n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
                }
            _b = null; Seat(g[nx / 2, ny / 2]);
            if (closed)
            {
                // a closed bag needs only its outside
                Vector3 mid = Vector3.zero;
                foreach (var p in g) mid += p;
                mid /= g.Length;
                float away = 0f;
                for (int i = 0; i <= nx; i++) for (int j = 0; j <= ny; j++) away += Vector3.Dot(nn[i, j], g[i, j] - mid);
                if (away < 0f) for (int i = 0; i <= nx; i++) for (int j = 0; j <= ny; j++) nn[i, j] = -nn[i, j];
                thick = 0f;
            }
            for (int side = 0; side < (closed ? 1 : 2); side++)
            {
                float s = side == 0 ? 1f : -1f;
                var ids = new int[nx + 1, ny + 1];
                for (int i = 0; i <= nx; i++) for (int j = 0; j <= ny; j++) ids[i, j] = Vert(g[i, j] + nn[i, j] * (s * thick * 0.5f), nn[i, j] * s);
                for (int i = 0; i < nx; i++)
                    for (int j = 0; j < ny; j++)
                    {
                        if (hole != null && hole(i, j)) continue;
                        if (cut == null || !cut(i, j, 0)) Face(ids[i, j], ids[i + 1, j], ids[i + 1, j + 1]);
                        if (cut == null || !cut(i, j, 1)) Face(ids[i, j], ids[i + 1, j + 1], ids[i, j + 1]);
                    }
            }
        }

        /// <summary>For a thing that moves: one mesh in the space of a unit cube stretched to <paramref name="size"/>, a part per material.</summary>
        public Mesh Bake(JungleContext c, Vector3 size, out Material[] mats)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
            var parts = new List<List<int>>();
            var used = new List<Material>();
            var order = new List<int>(_bufs.Keys);
            order.Sort();
            foreach (int key in order)
            {
                var b = _bufs[key];
                if (b.t.Count == 0) continue;
                int first = v.Count;
                for (int i = 0; i < b.v.Count; i++)
                {
                    v.Add(new Vector3(b.v[i].x / size.x, b.v[i].y / size.y, b.v[i].z / size.z));
                    n.Add(Vector3.Scale(b.n[i], size).normalized);
                    uv.Add(b.uv[i]);
                }
                var t = new List<int>(b.t.Count);
                foreach (int i in b.t) t.Add(first + i);
                parts.Add(t);
                used.Add(RuinMats.Get(c, (RM)(key / 8)));
            }
            var mesh = new Mesh { name = "Ruin_moving" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
            mesh.subMeshCount = parts.Count;
            for (int i = 0; i < parts.Count; i++) mesh.SetTriangles(parts[i], i);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            c.MergedMeshes.Add(mesh);
            mats = used.ToArray();
            _bufs.Clear();
            _b = null;
            return mesh;
        }

        // few triangles are not worth a renderer of their own: the small join the big, rare materials are not cut into thirds
        private void Join()
        {
            void Move(int from, int to)
            {
                var a = _bufs[from];
                if (!_bufs.TryGetValue(to, out var b)) { _bufs[to] = a; _bufs.Remove(from); return; }
                int first = b.v.Count;
                b.v.AddRange(a.v); b.n.AddRange(a.n); b.uv.AddRange(a.uv);
                foreach (int i in a.t) b.t.Add(first + i);
                _bufs.Remove(from);
            }
            foreach (int key in new List<int>(_bufs.Keys))
                if ((key & 1) == 1 && _bufs[key].t.Count < 3 * 4000 && _bufs.ContainsKey(key - 1)) Move(key, key - 1);
            var sum = new int[64];
            foreach (var kv in _bufs) sum[kv.Key / 8] += kv.Value.t.Count / 3;
            foreach (int key in new List<int>(_bufs.Keys))
            {
                int home = key / 8 * 8 + 2 + (key & 1);
                if (key != home && sum[key / 8] < 12000) Move(key, home);
            }
        }

        public void Finish(JungleContext c, Transform home)
        {
            Join();
            foreach (var kv in _bufs)
            {
                var b = kv.Value;
                if (b.t.Count == 0) continue;
                var m = (RM)(kv.Key / 8);
                bool small = (kv.Key & 1) == 1;
                var mesh = new Mesh { name = $"Ruin_{m}_{(kv.Key % 8) / 2}{(small ? "_small" : "")}", indexFormat = b.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(b.v); mesh.SetNormals(b.n); mesh.SetUVs(0, b.uv); mesh.SetTriangles(b.t, 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                if (!c.Editor) mesh.UploadMeshData(false);
                c.MergedMeshes.Add(mesh);
                var go = new GameObject(mesh.name);
                go.transform.SetParent(home, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = RuinMats.Get(c, m);
                // specks, holes, rivets and cloth stay out of the ray traced scene; flat or tiny ones throw no shadow
                if (small || m == RM.Moss || m == RM.Black || m == RM.Paper) r.shadowCastingMode = ShadowCastingMode.Off;
                if (small || m == RM.Moss || m == RM.Black || m == RM.Paper || m == RM.Iron || m == RM.Canvas) r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                Renderers++;
            }
            _bufs.Clear();
            _b = null;
        }
    }
}
