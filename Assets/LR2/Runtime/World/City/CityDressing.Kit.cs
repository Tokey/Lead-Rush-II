using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.City
{
    /// <summary>
    /// What the things of the street are drawn with: metres, a place (<see cref="At"/>), a material, and simple bodies: bevelled boxes, tubes, turned
    /// bodies, plates, broken lumps. The normal a caller gives decides which side shows, so the order of corners never matters. Materials of
    /// <see cref="CityMat"/> go to the context, those of <see cref="DressMat"/> into meshes of their own for the south and the north half.
    /// </summary>
    internal sealed class DressKit
    {
        private sealed class Buf
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
        }

        private readonly CityContext _c;
        private readonly SortedDictionary<(int mat, int zone, int x, int z), Buf> _bufs = new SortedDictionary<(int, int, int, int), Buf>();
        private const int Own = 100;
        public System.Random Rnd;
        private Matrix4x4 _at = Matrix4x4.identity;
        private int _mat, _zone;
        private Buf _buf;
        private bool _onSheet;
        private Rect _cell;
        private float _span = 1f;
        private Vector2 _shift;

        public DressKit(CityContext c, string part) { _c = c; Rnd = c.Rng(part); }

        public float R(float a, float b) => a + (b - a) * (float)Rnd.NextDouble();
        public int I(int n) => Rnd.Next(n);
        public bool Chance(float p) => Rnd.NextDouble() < p;

        /// <summary>The place of what comes next; its meshes go into the square of that place.</summary>
        public Matrix4x4 At
        {
            get => _at;
            set { _at = value; _shift = new Vector2(R(0f, 7f), R(0f, 7f)); Seat(); }
        }
        public void Place(Vector3 p, float yaw = 0f, float pitch = 0f, float roll = 0f) => At = Matrix4x4.TRS(p, Quaternion.Euler(pitch, yaw, roll), Vector3.one);

        /// <summary>Little things that throw no shadow worth its cost go into meshes that cast none.</summary>
        public bool Small { get => _small; set { _small = value; Seat(); } }
        private bool _small;

        public void Mat(CityMat m) { _mat = (int)m; _onSheet = false; Seat(); }
        public void Mat(DressMat m) { _mat = Own + (int)m; _onSheet = false; Seat(); }
        /// <summary>A place on the sheet of signs. <paramref name="span"/>: this many metres of a body go over its width; 0 only for
        /// <see cref="Picture"/>, which lays it out whole.</summary>
        public void Sign(Rect cell, float span = 1f) { _mat = Own + (int)DressMat.Sign; _cell = cell; _span = span; _onSheet = true; Seat(); }

        private void Seat()
        {
            Vector3 p = _at.GetColumn(3);
            bool far = Mathf.Abs(p.x) > 62f || Mathf.Abs(p.z) > 66f;
            (int, int, int, int) key = far ? (_mat, _small ? 3 : 1, p.z > 0f ? 1 : 0, 0)
                : _mat >= Own ? (_mat, _small ? 2 : 0, 0, p.z > 0f ? 1 : 0) : (_mat, _small ? 2 : 0, Mathf.FloorToInt(p.x / 24f), Mathf.FloorToInt(p.z / 24f));
            _zone = key.Item2;
            if (!_bufs.TryGetValue(key, out _buf)) _bufs[key] = _buf = new Buf();
        }

        // ------------------------------------------------------------------------------------------------ corners

        private Vector2 Uv(Vector3 p, Vector3 n)
        {
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            var u = ay >= ax && ay >= az ? new Vector2(p.x, p.z) : ax >= az ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
            if (!_onSheet) return u + _shift;
            // there and back again inside the cell, never over its edge
            return new Vector2(_cell.x + _cell.width * Mathf.PingPong(u.x / _span + _shift.x, 1f), _cell.y + _cell.height * Mathf.PingPong(u.y / _span + _shift.y, 1f));
        }

        public int V(Vector3 p, Vector3 n) => V(p, n, Uv(p, n));
        public int V(Vector3 p, Vector3 n, Vector2 uv)
        {
            _buf.v.Add(_at.MultiplyPoint3x4(p));
            _buf.n.Add(_at.MultiplyVector(n).normalized);
            _buf.uv.Add(uv);
            return _buf.v.Count - 1;
        }

        /// <summary>Three corners, seen from the side their first normal points to.</summary>
        public void T(int a, int b, int c)
        {
            Vector3 p = _buf.v[a], f = Vector3.Cross(_buf.v[b] - p, _buf.v[c] - p);
            if (f.sqrMagnitude < 1e-14f) return;
            bool turn = Vector3.Dot(f, _buf.n[a] + _buf.n[b] + _buf.n[c]) < 0f;
            _buf.t.Add(a); _buf.t.Add(turn ? c : b); _buf.t.Add(turn ? b : c);
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-14f) return;
            n.Normalize(); if (Vector3.Dot(n, outward) < 0f) n = -n;
            T(V(a, n), V(b, n), V(c, n));
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
        {
            Vector3 n = Vector3.Cross(c - a, d - b);
            if (n.sqrMagnitude < 1e-14f) return;
            n.Normalize(); if (Vector3.Dot(n, outward) < 0f) n = -n;
            int i = V(a, n), j = V(b, n), k = V(c, n), l = V(d, n);
            T(i, j, k); T(i, k, l);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
        {
            // laid out from one side, or the picture is drawn out where the corners look different ways
            Vector3 one = na + nb + nc + nd;
            int i = V(a, na, Uv(a, one)), j = V(b, nb, Uv(b, one)), k = V(c, nc, Uv(c, one)), l = V(d, nd, Uv(d, one));
            T(i, j, k); T(i, k, l);
        }

        /// <summary>A flat picture: <paramref name="q"/> looks out of it (z) with y up; u runs to the reader's right.</summary>
        public void Picture(Vector3 c, Vector2 size, Quaternion q, Rect cell, DressMat m = DressMat.Sign)
        {
            Mat(m);
            Vector3 r = q * Vector3.left * (size.x * 0.5f), u = q * Vector3.up * (size.y * 0.5f), n = q * Vector3.forward;
            int a = V(c - r - u, n, new Vector2(cell.xMin, cell.yMin)), b = V(c - r + u, n, new Vector2(cell.xMin, cell.yMax)),
                d = V(c + r + u, n, new Vector2(cell.xMax, cell.yMax)), e = V(c + r - u, n, new Vector2(cell.xMax, cell.yMin));
            T(a, b, d); T(a, d, e);
        }

        /// <summary>A ready mesh, put at a place of its own and then bent; the normals follow the bend.</summary>
        public void Add(Vector3[] v, Vector3[] n, Vector2[] uv, int[] t, Matrix4x4 own, Func<Vector3, Vector3> bend)
        {
            int first = _buf.v.Count; const float E = 0.004f;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = own.MultiplyPoint3x4(v[i]), o = own.MultiplyVector(n[i]);
                if (bend != null)
                {
                    Vector3 a = Vector3.Cross(Mathf.Abs(o.y) < 0.9f ? Vector3.up : Vector3.right, o).normalized, b = Vector3.Cross(o, a), q = bend(p);
                    o = Vector3.Cross((bend(p + a * E) - q) / E, (bend(p + b * E) - q) / E); p = q;
                }
                // "normalized" gives nothing for a very short one, and a normal of no length is a black picture
                float l = o.magnitude; o = l > 1e-9f ? o / l : Vector3.up;
                _buf.v.Add(_at.MultiplyPoint3x4(p)); _buf.n.Add(_at.MultiplyVector(o).normalized); _buf.uv.Add(uv[i]);
            }
            for (int i = 0; i < t.Length; i++) _buf.t.Add(first + t[i]);
        }

        // ------------------------------------------------------------------------------------------------ bodies

        public void Box(Vector3 c, Vector3 size, float bevel = 0f) => Box(c, size, Quaternion.identity, bevel);

        /// <summary>A box; with a bevel its edges catch the light.</summary>
        public void Box(Vector3 c, Vector3 size, Quaternion q, float bevel = 0f)
        {
            Vector3 h = size * 0.5f, x = q * Vector3.right, y = q * Vector3.up, z = q * Vector3.forward;
            float b = Mathf.Min(bevel, 0.45f * Mathf.Min(size.x, Mathf.Min(size.y, size.z)));
            Vector3 P(float i, float j, float k) => c + x * i + y * j + z * k;
            Vector3 i0 = new Vector3(h.x - b, h.y - b, h.z - b);
            for (int s = -1; s <= 1; s += 2)
            {
                Quad(P(s * h.x, -i0.y, -i0.z), P(s * h.x, i0.y, -i0.z), P(s * h.x, i0.y, i0.z), P(s * h.x, -i0.y, i0.z), x * s);
                Quad(P(-i0.x, s * h.y, -i0.z), P(i0.x, s * h.y, -i0.z), P(i0.x, s * h.y, i0.z), P(-i0.x, s * h.y, i0.z), y * s);
                Quad(P(-i0.x, -i0.y, s * h.z), P(i0.x, -i0.y, s * h.z), P(i0.x, i0.y, s * h.z), P(-i0.x, i0.y, s * h.z), z * s);
            }
            if (b <= 0f) return;
            for (int s = -1; s <= 1; s += 2)
                for (int t = -1; t <= 1; t += 2)
                {
                    Quad(P(-i0.x, s * h.y, t * i0.z), P(i0.x, s * h.y, t * i0.z), P(i0.x, s * i0.y, t * h.z), P(-i0.x, s * i0.y, t * h.z), y * s + z * t);
                    Quad(P(s * h.x, -i0.y, t * i0.z), P(s * h.x, i0.y, t * i0.z), P(s * i0.x, i0.y, t * h.z), P(s * i0.x, -i0.y, t * h.z), x * s + z * t);
                    Quad(P(s * h.x, t * i0.y, -i0.z), P(s * h.x, t * i0.y, i0.z), P(s * i0.x, t * h.y, i0.z), P(s * i0.x, t * h.y, -i0.z), x * s + y * t);
                    for (int u = -1; u <= 1; u += 2) Tri(P(s * h.x, t * i0.y, u * i0.z), P(s * i0.x, t * h.y, u * i0.z), P(s * i0.x, t * i0.y, u * h.z), x * s + y * t + z * u);
                }
        }

        /// <summary>A box from a to b, standing upright on that line as far as it can.</summary>
        public void Beam(Vector3 a, Vector3 b, float wide, float thick, float bevel = 0f)
        {
            Vector3 d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            Box((a + b) * 0.5f, new Vector3(wide, thick, d.magnitude), Quaternion.LookRotation(d, Mathf.Abs(d.normalized.y) > 0.98f ? Vector3.right : Vector3.up), bevel);
        }

        /// <summary>A bar of one height and thickness bent along a line that lies level: a bumper.</summary>
        public void Strip(IReadOnlyList<Vector3> path, float thick, float high)
        {
            int n = path.Count; var o = new Vector3[n];
            for (int i = 0; i < n; i++) o[i] = Vector3.Cross(Vector3.up, path[Mathf.Min(i + 1, n - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 P(int i, float t, float h) => path[i] + o[i] * (t * thick * 0.5f) + Vector3.up * (h * high * 0.5f);
            for (int i = 0; i + 1 < n; i++)
            {
                foreach (float s in new[] { -1f, 1f })
                {
                    Quad(P(i, s, -0.7f), P(i + 1, s, -0.7f), P(i + 1, s, 0.7f), P(i, s, 0.7f), o[i] * s, o[i + 1] * s, o[i + 1] * s, o[i] * s);
                    Quad(P(i, s, 0.7f), P(i + 1, s, 0.7f), P(i + 1, s * 0.6f, 1f), P(i, s * 0.6f, 1f), o[i] * s + Vector3.up, o[i + 1] * s + Vector3.up, o[i + 1] * s + Vector3.up, o[i] * s + Vector3.up);
                    Quad(P(i, s, -0.7f), P(i + 1, s, -0.7f), P(i + 1, s * 0.6f, -1f), P(i, s * 0.6f, -1f), o[i] * s - Vector3.up, o[i + 1] * s - Vector3.up, o[i + 1] * s - Vector3.up, o[i] * s - Vector3.up);
                }
                Quad(P(i, -0.6f, 1f), P(i, 0.6f, 1f), P(i + 1, 0.6f, 1f), P(i + 1, -0.6f, 1f), Vector3.up); Quad(P(i, -0.6f, -1f), P(i, 0.6f, -1f), P(i + 1, 0.6f, -1f), P(i + 1, -0.6f, -1f), Vector3.down);
            }
            foreach (int e in new[] { 0, n - 1 }) Quad(P(e, -1f, -0.7f), P(e, 1f, -0.7f), P(e, 1f, 0.7f), P(e, -1f, 0.7f), e == 0 ? path[0] - path[1] : path[n - 1] - path[n - 2]);
        }

        public void Tube(float r, int sides, params Vector3[] path) => Tube(path, r, sides, false);

        public void Tube(IReadOnlyList<Vector3> path, float r, int sides, bool closed)
        {
            int n = path.Count;
            if (n < 2) return;
            Vector3 up = Vector3.zero;
            int first = _buf.v.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = closed ? path[(i + 1) % n] - path[(i + n - 1) % n] : path[Mathf.Min(i + 1, n - 1)] - path[Mathf.Max(i - 1, 0)];
                d = d.sqrMagnitude > 1e-12f ? d.normalized : Vector3.up;
                if (up == Vector3.zero) up = Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right;
                Vector3 side = Vector3.Cross(d, up).normalized;
                up = Vector3.Cross(side, d).normalized;
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * Mathf.PI * 2f / sides;
                    Vector3 o = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                    V(path[i] + o * r, o);
                }
            }
            int ring = sides + 1, spans = closed ? n : n - 1;
            for (int i = 0; i < spans; i++)
                for (int k = 0; k < sides; k++)
                {
                    int a = first + i * ring + k, b = first + (i + 1) % n * ring + k;
                    T(a, b, b + 1); T(a, b + 1, a + 1);
                }
            if (closed || r < 0.02f) return;
            for (int e = 0; e < 2; e++)
            {
                Vector3 o = e == 0 ? path[0] - path[1] : path[n - 1] - path[n - 2];
                int mid = V(path[e == 0 ? 0 : n - 1], o), from = _buf.v.Count;
                for (int k = 0; k < sides; k++)
                {
                    int q = first + (e == 0 ? 0 : (n - 1) * ring) + k;
                    _buf.v.Add(_buf.v[q]); _buf.n.Add(_at.MultiplyVector(o).normalized); _buf.uv.Add(_buf.uv[mid]);
                }
                for (int k = 0; k < sides; k++) T(mid, from + k, from + (k + 1) % sides);
            }
        }

        /// <summary>A turned body: profile points are (radius, height along the axis), from below to above; sharp where it turns by more than about 40 degrees.</summary>
        public void Lathe(Vector3 at, Vector3 axis, IReadOnlyList<Vector2> profile, int sides, float squash = 0f)
        {
            axis = axis.normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized, w = Vector3.Cross(u, axis);
            int m = profile.Count;
            var fn = new Vector2[m - 1];
            for (int j = 0; j + 1 < m; j++) { Vector2 d = profile[j + 1] - profile[j]; fn[j] = new Vector2(d.y, -d.x).normalized; }
            for (int j = 0; j + 1 < m; j++)
            {
                Vector2 na = fn[j], nb = fn[j];
                if (j > 0 && Vector2.Dot(fn[j - 1], fn[j]) > 0.76f) na = (fn[j - 1] + fn[j]).normalized;
                if (j + 2 < m && Vector2.Dot(fn[j + 1], fn[j]) > 0.76f) nb = (fn[j + 1] + fn[j]).normalized;
                int first = _buf.v.Count;
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * Mathf.PI * 2f / sides;
                    Vector3 o = u * Mathf.Cos(a) + w * Mathf.Sin(a);
                    for (int e = 0; e < 2; e++)
                    {
                        Vector2 p = profile[j + e], n = e == 0 ? na : nb;
                        Vector3 q = at + o * p.x + axis * p.y;
                        if (squash > 0f && o.y < 0f) q.y += squash * p.x * Mathf.Pow(-o.y, 6f);
                        V(q, o * n.x + axis * n.y, _onSheet ? Uv(q, o) : new Vector2(a * Mathf.Max(0.05f, p.x), p.y) + _shift);
                    }
                }
                for (int k = 0; k < sides; k++) { int i = first + k * 2; T(i, i + 1, i + 3); T(i, i + 3, i + 2); }
            }
        }

        public void Drum(Vector3 foot, Vector3 axis, float r, float h, int sides, float cut = 0f) =>
            Lathe(foot, axis, cut > 0f ? new[] { new Vector2(0f, 0f), new Vector2(r - cut, 0f), new Vector2(r, cut), new Vector2(r, h - cut), new Vector2(r - cut, h), new Vector2(0f, h) }
                : new[] { new Vector2(0f, 0f), new Vector2(r, 0f), new Vector2(r, h), new Vector2(0f, h) }, sides);

        /// <summary>A bar of the section (x to the side, y up), given round it, drawn from a to b; both ends closed.</summary>
        public void Prism(IReadOnlyList<Vector2> section, Vector3 a, Vector3 b, Vector3 up)
        {
            Vector3 d = (b - a).normalized, side = Vector3.Cross(up, d).normalized; up = Vector3.Cross(d, side);
            int n = section.Count;
            Vector2 mid = Vector2.zero; foreach (var s in section) mid += s / n;
            Vector3 P(Vector3 o, Vector2 s) => o + side * s.x + up * s.y;
            // which way round it was given: the middle does not tell the outside of a section with a waist (the foot of a T-wall)
            float round = 0f; for (int i = 0; i < n; i++) { Vector2 p = section[i], q = section[(i + 1) % n]; round += p.x * q.y - q.x * p.y; }
            for (int i = 0; i < n; i++)
            {
                Vector2 p = section[i], q = section[(i + 1) % n], o = new Vector2(q.y - p.y, p.x - q.x);
                if (round < 0f) o = -o;
                Quad(P(a, p), P(a, q), P(b, q), P(b, p), side * o.x + up * o.y);
                Tri(P(a, mid), P(a, p), P(a, q), -d); Tri(P(b, mid), P(b, p), P(b, q), d);
            }
        }

        private readonly Vector3[] _p = new Vector3[24];
        private readonly int[] _ring = new int[8];

        /// <summary>A broken lump: a box whose corners are knocked off unevenly.</summary>
        public void Chunk(Vector3 c, Vector3 size, Quaternion q, float chip)
        {
            Vector3 h = size * 0.5f;
            for (int i = 0; i < 8; i++)
            {
                var s = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                float much = I(6) == 0 ? 2.4f : 1f;
                for (int a = 0; a < 3; a++)
                {
                    Vector3 l = Vector3.Scale(s, h);
                    l[a] -= s[a] * Mathf.Min(h[a] * 0.85f, chip * R(0.3f, 1.3f) * much);
                    l += new Vector3(R(-1f, 1f), R(-1f, 1f), R(-1f, 1f)) * (chip * 0.2f);
                    _p[i * 3 + a] = c + q * l;
                }
            }
            for (int axis = 0; axis < 3; axis++)
                for (int end = 0; end < 2; end++)
                {
                    int u = (axis + 1) % 3, v = (axis + 2) % 3;
                    for (int k = 0; k < 4; k++)
                    {
                        int bu = k == 1 || k == 2 ? 1 : 0, bv = k >= 2 ? 1 : 0, corner = end << axis | bu << u | bv << v;
                        bool uFirst = (k & 1) == 1;
                        _ring[k * 2] = corner * 3 + (uFirst ? u : v);
                        _ring[k * 2 + 1] = corner * 3 + (uFirst ? v : u);
                    }
                    Vector3 mid = Vector3.zero, o = Vector3.zero;
                    for (int k = 0; k < 8; k++) mid += _p[_ring[k]] / 8f;
                    o[axis] = end == 0 ? -1f : 1f; o = q * o;
                    for (int k = 0; k < 8; k++) Tri(mid, _p[_ring[k]], _p[_ring[(k + 1) % 8]], o);
                }
            for (int i = 0; i < 8; i++) Tri(_p[i * 3], _p[i * 3 + 1], _p[i * 3 + 2], (_p[i * 3] + _p[i * 3 + 1] + _p[i * 3 + 2]) / 3f - c);
        }

        /// <summary>A small stone or brick: five sides, nothing below; 10 to 12 triangles.</summary>
        public void Bit(Vector3 c, Vector3 size, Quaternion q, float jitter)
        {
            Vector3 h = size * 0.5f;
            for (int i = 0; i < 8; i++)
                _p[i] = c + q * Vector3.Scale(h, new Vector3(((i & 1) == 0 ? -1f : 1f) + R(-jitter, jitter), ((i & 2) == 0 ? -1f : 1f) + R(-jitter, jitter), ((i & 4) == 0 ? -1f : 1f) + R(-jitter, jitter)));
            Quad(_p[2], _p[3], _p[7], _p[6], q * Vector3.up);
            Quad(_p[0], _p[1], _p[3], _p[2], q * Vector3.back); Quad(_p[4], _p[5], _p[7], _p[6], q * Vector3.forward);
            Quad(_p[0], _p[2], _p[6], _p[4], q * Vector3.left); Quad(_p[1], _p[3], _p[7], _p[5], q * Vector3.right);
        }

        /// <summary>A sagging line between two places.</summary>
        public void Cable(Vector3 a, Vector3 b, float sag, float r, int parts = 10, int sides = 5)
        {
            var p = new Vector3[parts + 1];
            for (int i = 0; i <= parts; i++) { float u = i / (float)parts; p[i] = Vector3.Lerp(a, b, u) + Vector3.down * (sag * 4f * u * (1f - u)); }
            Tube(p, r, sides, false);
        }

        /// <summary>A thin sheet over a grid of points, seen from both sides.</summary>
        public void Cloth(Func<float, float, Vector3> f, int nx, int ny)
        {
            var g = new Vector3[nx + 1, ny + 1];
            for (int i = 0; i <= nx; i++) for (int j = 0; j <= ny; j++) g[i, j] = f(i / (float)nx, j / (float)ny);
            Vector3 N(int i, int j)
            {
                Vector3 a = g[Mathf.Min(i + 1, nx), j] - g[Mathf.Max(i - 1, 0), j], b = g[i, Mathf.Min(j + 1, ny)] - g[i, Mathf.Max(j - 1, 0)], n = Vector3.Cross(a, b);
                return n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
            }
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    Vector3 a = N(i, j), b = N(i + 1, j), c = N(i + 1, j + 1), d = N(i, j + 1);
                    Quad(g[i, j], g[i + 1, j], g[i + 1, j + 1], g[i, j + 1], a, b, c, d);
                    Quad(g[i, j], g[i + 1, j], g[i + 1, j + 1], g[i, j + 1], -a, -b, -c, -d);
                }
        }

        // ------------------------------------------------------------------------------------------------ the end

        public int Triangles { get; private set; }
        public int Renderers { get; private set; }

        /// <summary>Hands everything over: the city's materials to the context, the rest to renderers of its own.</summary>
        public void Finish(Transform home)
        {
            foreach (var kv in _bufs)
            {
                var b = kv.Value;
                if (b.t.Count == 0) continue;
                Triangles += b.t.Count / 3;
                if (kv.Key.mat < Own) { _c.Draw((CityMat)kv.Key.mat, b.v, b.n, b.uv, b.t); continue; }
                var what = (DressMat)(kv.Key.mat - Own);
                bool near = kv.Key.zone == 0 || kv.Key.zone == 2;
                Show(_c, home, $"Dress_{what}{(kv.Key.zone >= 2 ? "_small" : "")}_{(near ? "" : "ring_")}{kv.Key.x}_{kv.Key.z}", what, b.v, b.n, b.uv, b.t, kv.Key.zone < 2 && what != DressMat.Mark && what != DressMat.Wear && what != DressMat.Screen && what != DressMat.Glass, near && kv.Key.zone == 0);
                Renderers++;
            }
            _bufs.Clear();
            Seat();
        }

        private static GameObject Show(CityContext c, Transform home, string name, DressMat what, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, bool shadow, bool traced)
        {
            var mesh = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            c.MergedMeshes.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(home, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = DressSkins.Get(what);
            r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (what == DressMat.Mark || what == DressMat.Wear) r.receiveShadows = false;
            if (!traced || what == DressMat.Mark || what == DressMat.Wear) r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            return go;
        }

        /// <summary>One thing that moves on its own: everything drawn so far, in the space of <paramref name="origin"/>, a renderer for each material.</summary>
        public Transform Loose(Transform home, string name, Vector3 origin, Quaternion turn)
        {
            var root = CityContext.Child(home, name);
            root.SetPositionAndRotation(origin, turn);
            var back = Matrix4x4.TRS(origin, turn, Vector3.one).inverse;
            foreach (var kv in _bufs)
            {
                var b = kv.Value;
                if (b.t.Count == 0) continue;
                for (int i = 0; i < b.v.Count; i++) { b.v[i] = back.MultiplyPoint3x4(b.v[i]); b.n[i] = back.MultiplyVector(b.n[i]); }
                Triangles += b.t.Count / 3;
                if (kv.Key.mat >= Own) { var d = (DressMat)(kv.Key.mat - Own); Show(_c, root, name + "_" + d, d, b.v, b.n, b.uv, b.t, d != DressMat.Screen, false); }
                else
                {
                    var go = Show(_c, root, name + "_" + (CityMat)kv.Key.mat, DressMat.Sign, b.v, b.n, b.uv, b.t, true, false);
                    go.GetComponent<MeshRenderer>().sharedMaterial = _c.Mat((CityMat)kv.Key.mat);
                }
                Renderers++;
            }
            _bufs.Clear();
            Seat();
            return root;
        }
    }
}
