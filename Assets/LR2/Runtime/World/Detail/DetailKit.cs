using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// Shapes for detail. Each one is called between Begin and End of a sink and writes all levels by itself: what is smaller than one
    /// pixel at a level (<see cref="DetailSink.Error"/>) goes, round things get fewer sides. Metres, in the space of the sink.
    /// </summary>
    public static partial class DetailKit
    {
        /// <summary>Sides of a box, in its own axes.</summary>
        [Flags] public enum Faces { None = 0, Left = 1, Right = 2, Bottom = 4, Top = 8, Back = 16, Front = 32, Ends = Left | Right, All = 63 }

        private static readonly int[] s_sides = { 4, 6, 8, 12, 16, 24, 32, 48 };

        /// <summary>Sides of a round thing so that it is off by less than half a pixel.</summary>
        public static int Sides(float radius, float error, int most = 24)
        {
            foreach (int n in s_sides) if (n >= most || radius * (1f - Mathf.Cos(Mathf.PI / n)) <= error * 0.5f) return Mathf.Min(n, most);
            return Mathf.Min(48, most);
        }

        internal static Vector3 Dir(Vector3 v) { float m = v.magnitude; return m > 1e-12f ? v / m : Vector3.up; }
        internal static Vector3 Across(Vector3 d) => Dir(Vector3.Cross(Mathf.Abs(d.y) < 0.95f ? Vector3.up : Vector3.right, d));
        /// <summary>Rotation with +y along <paramref name="axis"/>.</summary>
        public static Quaternion Along(Vector3 axis) => Quaternion.FromToRotation(Vector3.up, Dir(axis));
        /// <summary>Rotation with +z along <paramref name="z"/> and +y as near to <paramref name="up"/> as it goes.</summary>
        public static Quaternion Facing(Vector3 z, Vector3 up) => Quaternion.LookRotation(Dir(z), up);

        // ------------------------------------------------------------------------------------------------ box

        /// <summary>Box with cut edges whose normals belong to the large faces, so the edge catches light like a rounded one. 44 triangles,
        /// 12 without the edges. <paramref name="skip"/>: sides nobody sees; edges to them stay sharp.</summary>
        public static void Box(DetailSink s, Vector3 c, Vector3 size, Quaternion q, float bevel = 0f, Faces skip = Faces.None)
        {
            Vector3 h = size * 0.5f;
            float min = Mathf.Min(size.x, Mathf.Min(size.y, size.z)), max = Mathf.Max(size.x, Mathf.Max(size.y, size.z)), mid = size.x + size.y + size.z - min - max;
            bevel = Mathf.Min(bevel, min * 0.45f);
            var v = s_boxV ??= new int[24];
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (mid < e * 0.9f || max < e * 3f) continue;
                float b = bevel >= e * 0.7f ? bevel : 0f;
                for (int a = 0; a < 3; a++)
                    for (int sa = 0; sa < 2; sa++)
                    {
                        if (Skips(skip, a, sa)) continue;
                        int o = (a + 1) % 3, w = (a + 2) % 3;
                        // a plate thinner than half a pixel: its rim goes
                        if (ThinRim(h, a, e)) continue;
                        Vector3 n = Vector3.zero; n[a] = sa * 2 - 1;
                        Vector3 nn = q * n;
                        for (int k = 0; k < 4; k++)
                        {
                            int so = k == 1 || k == 2 ? 1 : 0, sw = k >> 1;
                            Vector3 p = Vector3.zero;
                            p[a] = n[a] * h[a];
                            p[o] = (so * 2 - 1) * (h[o] - (b > 0f && !Skips(skip, o, so) ? b : 0f));
                            p[w] = (sw * 2 - 1) * (h[w] - (b > 0f && !Skips(skip, w, sw) ? b : 0f));
                            // pictures stand upright on the sides and run along the longer way on top
                            Vector2 uv = a == 0 ? new Vector2(p.z, p.y) : a == 1 ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y);
                            v[(a * 2 + sa) * 4 + so + sw * 2] = s.V(c + q * p, nn, uv);
                        }
                        int f = (a * 2 + sa) * 4;
                        s.Q(v[f], v[f + 1], v[f + 3], v[f + 2]);
                    }
                if (b <= 0f) continue;
                // edges between side a and side o = a + 1, along w
                for (int a = 0; a < 3; a++)
                {
                    int o = (a + 1) % 3;
                    for (int sa = 0; sa < 2; sa++)
                        for (int so = 0; so < 2; so++)
                        {
                            if (Skips(skip, a, sa) || Skips(skip, o, so)) continue;
                            // side a counts (o, w), side o counts (w, a)
                            int fa = (a * 2 + sa) * 4, fo = (o * 2 + so) * 4;
                            s.Q(v[fa + so], v[fa + so + 2], v[fo + 1 + sa * 2], v[fo + sa * 2]);
                        }
                }
                for (int k = 0; k < 8; k++)
                {
                    int x = k & 1, y = (k >> 1) & 1, z = k >> 2;
                    if (Skips(skip, 0, x) || Skips(skip, 1, y) || Skips(skip, 2, z)) continue;
                    s.T(v[x * 4 + y + z * 2], v[8 + y * 4 + z + x * 2], v[16 + z * 4 + x + y * 2]);
                }
            }
        }
        [ThreadStatic] private static int[] s_boxV;
        public static void Box(DetailSink s, Vector3 c, Vector3 size, float bevel = 0f, Faces skip = Faces.None) => Box(s, c, size, Quaternion.identity, bevel, skip);
        private static bool Skips(Faces f, int axis, int side) => ((int)f & (1 << (axis * 2 + side))) != 0;
        private static bool ThinRim(Vector3 h, int a, float e)
        {
            int thin = h.x <= h.y && h.x <= h.z ? 0 : h.y <= h.z ? 1 : 2;
            return a != thin && h[thin] * 2f < e * 0.5f;
        }

        // ------------------------------------------------------------------------------------------------ round things

        /// <summary>Tube along a path. <paramref name="bend"/>: radius of the bends at its corners (0: cut at the corner).</summary>
        public static void Tube(DetailSink s, IReadOnlyList<Vector3> path, float radius, float bend = 0f, bool caps = true, int sides = 24, bool closed = false)
        {
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (radius * 2f < e * 0.9f) continue;
                var p = Bend(path, bend, e, closed);
                int n = Sides(radius, e, sides), m = p.Count;
                if (m < 2) return;
                Vector3 d0 = Dir(p[1] - p[0]), x = Across(d0);
                Vector3 before = d0;
                float at = 0f;
                int[] ring = null, first = null;
                var off = new Vector3[n + 1];
                int segs = closed ? m : m - 1;
                for (int i = 0; i < segs; i++)
                {
                    Vector3 a = p[i], b = p[(i + 1) % m], d = Dir(b - a);
                    // carry the start of the ring along, without twist
                    x = Dir(Quaternion.FromToRotation(before, d) * x - d * Vector3.Dot(Quaternion.FromToRotation(before, d) * x, d));
                    before = d;
                    Vector3 y = Vector3.Cross(d, x);
                    float turn0 = n == 4 ? Mathf.PI * 0.25f : 0f;
                    for (int k = 0; k <= n; k++) { float w = turn0 + (k % n) * Mathf.PI * 2f / n; off[k] = (x * Mathf.Cos(w) + y * Mathf.Sin(w)) * radius; }
                    bool hasA = closed || i > 0, hasB = closed || i + 2 < m;
                    Vector3 da = hasA ? Dir(a - p[(i - 1 + m) % m]) : d, db = hasB ? Dir(p[(i + 2) % m] - b) : d;
                    var r0 = ring; var r1 = new int[n + 1];
                    float len = (b - a).magnitude, u = 2f * Mathf.PI * radius / n;
                    bool smoothA = Vector3.Dot(da, d) > 0.75f, smoothB = Vector3.Dot(db, d) > 0.75f;
                    if (r0 == null || !smoothA)
                    {
                        r0 = new int[n + 1];
                        for (int k = 0; k <= n; k++) r0[k] = s.V(a + Miter(off[k], d, da), smoothA ? off[k] - da * Vector3.Dot(off[k], da) * 0.5f : off[k], new Vector2(k * u, at));
                        if (i == 0) first = r0;
                    }
                    for (int k = 0; k <= n; k++) r1[k] = s.V(b + Miter(off[k], d, db), smoothB ? off[k] - db * Vector3.Dot(off[k], db) * 0.5f : off[k], new Vector2(k * u, at + len));
                    for (int k = 0; k < n; k++) s.Q(r0[k], r0[k + 1], r1[k + 1], r1[k]);
                    if (caps && !closed && i == 0) Disc(s, a, off, n, -d);
                    if (caps && !closed && i == segs - 1) Disc(s, b, off, n, d);
                    ring = r1; at += len;
                }
            }
        }
        /// <summary>Straight round bar.</summary>
        public static void Rod(DetailSink s, Vector3 a, Vector3 b, float radius, bool caps = true, int sides = 24) => Tube(s, new[] { a, b }, radius, 0f, caps, sides);

        /// <summary>Moves a point of the ring along the bar until it lies in the cut between two bars.</summary>
        private static Vector3 Miter(Vector3 o, Vector3 d, Vector3 other)
        {
            Vector3 m = d + other;
            float k = Vector3.Dot(d, m);
            return Mathf.Abs(k) < 0.05f ? o : o - d * (Vector3.Dot(o, m) / k);
        }

        private static void Disc(DetailSink s, Vector3 c, Vector3[] off, int n, Vector3 normal)
        {
            Vector3 x = Dir(off[0]), y = Vector3.Cross(normal, x);
            int P(int k) => s.V(c + off[k], normal, new Vector2(Vector3.Dot(off[k], x), Vector3.Dot(off[k], y)));
            // zigzag, not a fan: fewer thin triangles
            int lo = 0, hi = n - 1;
            while (hi - lo >= 2) { s.T(P(lo), P(lo + 1), P(hi)); lo++; if (hi - lo < 2) break; s.T(P(lo), P(hi - 1), P(hi)); hi--; }
        }

        private static List<Vector3> Bend(IReadOnlyList<Vector3> path, float bend, float e, bool closed)
        {
            var p = new List<Vector3>(path.Count + 8);
            int m = path.Count;
            for (int i = 0; i < m; i++)
            {
                bool inner = closed || (i > 0 && i < m - 1);
                if (!inner || bend <= 0f) { p.Add(path[i]); continue; }
                Vector3 a = path[(i - 1 + m) % m] - path[i], b = path[(i + 1) % m] - path[i];
                float la = a.magnitude, lb = b.magnitude, cos = Mathf.Clamp(Vector3.Dot(a, b) / (la * lb), -1f, 1f), half = Mathf.Acos(cos) * 0.5f;
                float turn = Mathf.PI - half * 2f;
                if (turn < 0.03f) { p.Add(path[i]); continue; }
                float cut = Mathf.Min(bend / Mathf.Tan(half), Mathf.Min(la, lb) * 0.49f), r = cut * Mathf.Tan(half);
                if (r * turn < e) { p.Add(path[i]); continue; }
                a /= la; b /= lb;
                Vector3 mid = path[i] + Dir(a + b) * (r / Mathf.Sin(half)), from = path[i] + a * cut - mid, to = path[i] + b * cut - mid;
                int k = Mathf.Clamp(Mathf.CeilToInt(turn / (2f * Mathf.Acos(Mathf.Clamp(1f - e * 0.5f / r, 0f, 0.99f)))), 1, 12);
                float w = Mathf.Sin(turn);
                for (int j = 0; j <= k; j++)
                {
                    float t = j / (float)k;
                    p.Add(mid + (Mathf.Abs(w) < 1e-3f ? Vector3.Lerp(from, to, t) : from * (Mathf.Sin((1f - t) * turn) / w) + to * (Mathf.Sin(t * turn) / w)));
                }
            }
            return p;
        }

        /// <summary>Turned shape: x of the profile is the radius, y the height along <paramref name="axis"/> from <paramref name="at"/>, in
        /// order from one end to the other. Radius 0 at an end closes it. Corners over 35 degrees stay sharp.</summary>
        public static void Lathe(DetailSink s, Vector3 at, Vector3 axis, IReadOnlyList<Vector2> profile, int sides = 24, float turn = 0f)
        {
            var src = new Vector2[profile.Count];
            float big = 0f, lo = 1e9f, hi = -1e9f;
            for (int i = 0; i < src.Length; i++) { src[i] = profile[i]; big = Mathf.Max(big, src[i].x); lo = Mathf.Min(lo, src[i].y); hi = Mathf.Max(hi, src[i].y); }
            Quaternion q = Along(axis);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (big * 2f < e * 0.9f || Mathf.Max(big * 2f, hi - lo) < e * 3f) continue;
                var p = Simplify(src, e * 0.5f, false);
                int n = Sides(big, e, sides);
                // outside is to the right of the way the profile runs up
                float side = 0f;
                for (int i = 0; i + 1 < p.Length; i++) side += (p[i + 1].y - p[i].y) * (p[i].x + p[i + 1].x);
                side = side >= 0f ? 1f : -1f;
                for (int i = 0; i + 1 < p.Length; i++)
                {
                    Vector2 d = p[i + 1] - p[i];
                    if (d.sqrMagnitude < 1e-12f) continue;
                    Vector2 m = new Vector2(d.y, -d.x) * (side / d.magnitude), ma = m, mb = m;
                    if (i > 0) ma = Soft(m, p[i] - p[i - 1], side);
                    if (i + 2 < p.Length) mb = Soft(m, p[i + 2] - p[i + 1], side);
                    float w = d.magnitude, u = 2f * Mathf.PI * Mathf.Max(p[i].x, p[i + 1].x) / n;
                    for (int k = 0; k < n; k++)
                    {
                        float a0 = turn + k * Mathf.PI * 2f / n, a1 = turn + ((k + 1) % n) * Mathf.PI * 2f / n;
                        int V(Vector2 r, Vector2 nn, float a, float uu, float vv) { float c = Mathf.Cos(a), z = Mathf.Sin(a); return s.V(at + q * new Vector3(r.x * c, r.y, r.x * z), q * new Vector3(nn.x * c, nn.y, nn.x * z), new Vector2(uu, vv)); }
                        int a = V(p[i], ma, a0, k * u, p[i].y), b = V(p[i], ma, a1, (k + 1) * u, p[i].y), f = V(p[i + 1], mb, a1, (k + 1) * u, p[i].y + w), g = V(p[i + 1], mb, a0, k * u, p[i].y + w);
                        if (p[i].x < 1e-5f) s.T(a, f, g); else if (p[i + 1].x < 1e-5f) s.T(a, b, g); else s.Q(a, b, f, g);
                    }
                }
            }
        }
        private static Vector2 Soft(Vector2 m, Vector2 next, float side)
        {
            float k = next.magnitude;
            if (k < 1e-6f) return m;
            Vector2 o = new Vector2(next.y, -next.x) * (side / k);
            return Vector2.Dot(m, o) > 0.82f ? (m + o) * 0.5f : m;
        }
        /// <summary>Round disc or short drum with a cut rim, standing on <paramref name="at"/>.</summary>
        public static void Drum(DetailSink s, Vector3 at, Vector3 axis, float radius, float height, float cut = 0f, int sides = 24, bool bottom = true)
        {
            cut = Mathf.Min(cut, Mathf.Min(radius, height * 0.5f) * 0.9f);
            var p = new List<Vector2>(8);
            if (bottom) p.Add(new Vector2(0f, 0f));
            if (bottom && cut > 0f) { p.Add(new Vector2(radius - cut, 0f)); p.Add(new Vector2(radius, cut)); } else p.Add(new Vector2(radius, 0f));
            if (cut > 0f) { p.Add(new Vector2(radius, height - cut)); p.Add(new Vector2(radius - cut, height)); } else p.Add(new Vector2(radius, height));
            p.Add(new Vector2(0f, height));
            Lathe(s, at, axis, p, sides);
        }

        // ------------------------------------------------------------------------------------------------ bars of any section

        /// <summary>A section pushed along a path, cut to fit at the corners. y of the section points along <paramref name="up"/> (which must
        /// stand across the path), x to the right of the way: right = up x way. Closed: a frame.</summary>
        public static void Sweep(DetailSink s, DetailSection section, IReadOnlyList<Vector3> path, Vector3 up, bool closed = false, bool caps = true)
        {
            int m = path.Count, segs = closed ? m : m - 1;
            float w = 0f, thin = 1e9f;
            {
                float x0 = 1e9f, x1 = -1e9f, y0 = 1e9f, y1 = -1e9f;
                foreach (var o in section.Outline) { x0 = Mathf.Min(x0, o.x); x1 = Mathf.Max(x1, o.x); y0 = Mathf.Min(y0, o.y); y1 = Mathf.Max(y1, o.y); }
                w = Mathf.Max(x1 - x0, y1 - y0); thin = Mathf.Min(x1 - x0, y1 - y0);
            }
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (w < e * 0.9f) continue;
                var c = section.For(e);
                int n = c.Length;
                float at = 0f;
                for (int i = 0; i < segs; i++)
                {
                    Vector3 a = path[i], b = path[(i + 1) % m], d = Dir(b - a);
                    Vector3 y = Dir(up - d * Vector3.Dot(up, d)), x = Vector3.Cross(y, d);
                    Vector3 da = closed || i > 0 ? Dir(a - path[(i - 1 + m) % m]) : d, db = closed || i + 2 < m ? Dir(path[(i + 2) % m] - b) : d;
                    float len = (b - a).magnitude, round = 0f;
                    for (int k = 0; k < n; k++)
                    {
                        Vector2 p = c[k], r = c[(k + 1) % n], g = r - p;
                        float gl = g.magnitude;
                        if (gl < 1e-6f) continue;
                        Vector3 nn = x * (g.y / gl) - y * (g.x / gl), op = x * p.x + y * p.y, or = x * r.x + y * r.y;
                        s.Q(s.V(a + Miter(op, d, da), nn, new Vector2(round, at)), s.V(a + Miter(or, d, da), nn, new Vector2(round + gl, at)),
                            s.V(b + Miter(or, d, db), nn, new Vector2(round + gl, at + len)), s.V(b + Miter(op, d, db), nn, new Vector2(round, at + len)));
                        round += gl;
                    }
                    if (caps && !closed && i == 0) Cap(s, c, a, x, y, -d);
                    if (caps && !closed && i == segs - 1) Cap(s, c, b, x, y, d);
                    at += len;
                }
            }
        }
        /// <summary>Straight bar from a to b.</summary>
        public static void Bar(DetailSink s, DetailSection section, Vector3 a, Vector3 b, Vector3 up, bool caps = true) => Sweep(s, section, new[] { a, b }, up, false, caps);

        private static void Cap(DetailSink s, Vector2[] c, Vector3 o, Vector3 x, Vector3 y, Vector3 n)
        {
            var t = Triangulate(c);
            for (int i = 0; i < t.Count; i += 3) s.T(P(t[i]), P(t[i + 1]), P(t[i + 2]));
            int P(int k) => s.V(o + x * c[k].x + y * c[k].y, n, c[k]);
        }

        // ------------------------------------------------------------------------------------------------ plates

        /// <summary>Flat shape with a thickness: the outline lies in x and y of <paramref name="q"/>, the thickness along z, <paramref name="c"/>
        /// in the middle of the thickness. <paramref name="bevel"/> cuts the edge of the front (and back, unless skipped).</summary>
        public static void Slab(DetailSink s, IReadOnlyList<Vector2> outline, float thick, Vector3 c, Quaternion q, float bevel = 0f, bool skipBack = false)
        {
            var src = new Vector2[outline.Count];
            float area = 0f, x0 = 1e9f, x1 = -1e9f, y0 = 1e9f, y1 = -1e9f;
            for (int i = 0; i < src.Length; i++)
            {
                src[i] = outline[i]; Vector2 o = outline[(i + 1) % src.Length]; area += src[i].x * o.y - o.x * src[i].y;
                x0 = Mathf.Min(x0, src[i].x); x1 = Mathf.Max(x1, src[i].x); y0 = Mathf.Min(y0, src[i].y); y1 = Mathf.Max(y1, src[i].y);
            }
            if (area < 0f) Array.Reverse(src);
            float big = Mathf.Max(x1 - x0, y1 - y0), small = Mathf.Min(x1 - x0, y1 - y0), h = thick * 0.5f;
            bevel = Mathf.Min(bevel, thick * 0.45f);
            Vector3 X = q * Vector3.right, Y = q * Vector3.up, Z = q * Vector3.forward;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (big < e * 3f || Mathf.Max(small, thick) < e * 0.9f) continue;
                var p = Simplify(src, e * 0.6f, true);
                int n = p.Length;
                float b = bevel >= e * 0.7f ? bevel : 0f;
                var inner = b > 0f ? Inset(p, b) : p;
                var t = Triangulate(inner);
                int F(int k, float side) => s.V(c + X * inner[k].x + Y * inner[k].y + Z * (h * side), Z * side, inner[k]);
                for (int i = 0; i < t.Count; i += 3)
                {
                    s.T(F(t[i], 1f), F(t[i + 1], 1f), F(t[i + 2], 1f));
                    if (!skipBack) s.T(F(t[i], -1f), F(t[i + 1], -1f), F(t[i + 2], -1f));
                }
                if (thick < e * 0.5f) continue;
                float back = skipBack ? -h : -(h - b);
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    Vector2 g = p[j] - p[i];
                    float gl = g.magnitude;
                    if (gl < 1e-6f) continue;
                    Vector3 nn = X * (g.y / gl) - Y * (g.x / gl), a = c + X * p[i].x + Y * p[i].y, d = c + X * p[j].x + Y * p[j].y;
                    Vector3 z = Mathf.Abs(g.y) > Mathf.Abs(g.x) ? new Vector3(1f, 0f, 0f) : new Vector3(0f, 1f, 0f);
                    // the picture goes on round the edge
                    Vector2 Side(Vector2 o, float t) => new Vector2(o.x + z.x * t, o.y + z.y * t);
                    int a1 = s.V(a + Z * (h - b), nn, Side(p[i], h - b)), d1 = s.V(d + Z * (h - b), nn, Side(p[j], h - b));
                    int a0 = s.V(a + Z * back, nn, Side(p[i], back)), d0 = s.V(d + Z * back, nn, Side(p[j], back));
                    s.Q(a0, d0, d1, a1);
                    if (b > 0f)
                    {
                        s.Q(a1, d1, F(j, 1f), F(i, 1f));
                        if (!skipBack) s.Q(a0, d0, F(j, -1f), F(i, -1f));
                    }
                }
            }
        }

        /// <summary>Sheet of steel held at its lower edge (<paramref name="foot"/>, middle), <paramref name="size"/> x wide along x of q, y high
        /// along y. The upper edge is torn by up to <paramref name="tear"/> metres and the sheet bends to +z by <paramref name="bend"/> degrees
        /// from <paramref name="bendFrom"/> of its height on.</summary>
        public static void TornPlate(DetailSink s, Vector3 foot, Vector2 size, Quaternion q, float thick, float tear, float bend, int seed, float bendFrom = 0.4f)
        {
            var r = new DetailRng(seed);
            int k = Mathf.Clamp(Mathf.RoundToInt(size.x / 0.035f), 4, 28);
            var top = new Vector2[k + 1];
            float drift = r.Range(0f, 1f);
            for (int i = 0; i <= k; i++)
            {
                drift = Mathf.Clamp01(drift + r.Bell() * 0.45f);
                float spike = r.Chance(0.2f) ? r.Range(0.3f, 0.8f) : 0f;
                top[i] = new Vector2(-size.x * 0.5f + size.x * i / k, size.y - tear * Mathf.Clamp01(drift * 0.7f + spike * 0.5f));
            }
            float rad = bend * Mathf.Deg2Rad, y0 = size.y * bendFrom, arc = size.y - y0;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (Mathf.Max(size.x, size.y) < e * 3f || Mathf.Min(size.x, size.y) < e * 0.9f) continue;
                var p = Simplify(top, e * 0.7f, false);
                int rows = Mathf.Abs(rad) < 0.02f ? 1 : 1 + Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(rad) / (2f * Mathf.Acos(Mathf.Clamp(1f - e * 0.5f * Mathf.Abs(rad) / arc, 0f, 0.995f)))), 1, 8);
                bool rim = thick >= e * 0.5f;
                Vector3 At(float x, float y, float side, out Vector3 n)
                {
                    float w = arc > 0f ? Mathf.Clamp01((y - y0) / arc) * rad : 0f;
                    Vector3 o;
                    if (y <= y0 || Mathf.Abs(rad) < 0.02f) o = new Vector3(x, y, 0f);
                    else { float R = arc / rad; o = new Vector3(x, y0 + R * Mathf.Sin(w), R * (1f - Mathf.Cos(w))); }
                    n = new Vector3(0f, -Mathf.Sin(w), Mathf.Cos(w));
                    return o + n * (thick * 0.5f * side);
                }
                float Row(int j, float yTop) => rows == 1 ? (j == 0 ? 0f : yTop) : j == 0 ? 0f : Mathf.Lerp(Mathf.Min(y0, yTop * 0.6f), yTop, (j - 1f) / (rows - 1f));
                int G(int i, int j, float side) { float y = Row(j, p[i].y); Vector3 o = At(p[i].x, y, side, out var n); return s.V(foot + q * o, q * (n * side), new Vector2(p[i].x, y)); }
                for (int i = 0; i + 1 < p.Length; i++)
                {
                    for (int j = 0; j < rows; j++)
                    {
                        s.Q(G(i, j, 1f), G(i + 1, j, 1f), G(i + 1, j + 1, 1f), G(i, j + 1, 1f));
                        s.Q(G(i, j, -1f), G(i + 1, j, -1f), G(i + 1, j + 1, -1f), G(i, j + 1, -1f));
                    }
                    if (!rim) continue;
                    Vector3 a = At(p[i].x, p[i].y, 1f, out var na), b = At(p[i].x, p[i].y, -1f, out _), c = At(p[i + 1].x, p[i + 1].y, -1f, out _), d = At(p[i + 1].x, p[i + 1].y, 1f, out _);
                    Vector3 up = Dir(Vector3.Cross(na, d - a)); if (Vector3.Dot(up, Vector3.up) < 0f && Mathf.Abs(rad) < 1.5f) up = -up;
                    s.Quad(foot + q * a, foot + q * d, foot + q * c, foot + q * b, q * up);
                }
                if (!rim) continue;
                for (int side = 0; side < 2; side++)
                {
                    int i = side == 0 ? 0 : p.Length - 1;
                    for (int j = 0; j < rows; j++)
                    {
                        float ya = Row(j, p[i].y), yb = Row(j + 1, p[i].y);
                        s.Quad(foot + q * At(p[i].x, ya, 1f, out _), foot + q * At(p[i].x, yb, 1f, out _), foot + q * At(p[i].x, yb, -1f, out _), foot + q * At(p[i].x, ya, -1f, out _), q * new Vector3(side * 2 - 1, 0f, 0f));
                    }
                }
            }
        }

        /// <summary>Trapezoid sheet with real ribs. The ribs run along y of <paramref name="q"/>, follow each other along x and stand out to +z by
        /// <paramref name="depth"/>; <paramref name="c"/> is the middle of the sheet in the plane of its valleys. <paramref name="crest"/>: part of
        /// a rib that is crest; <paramref name="flank"/>: part of one slope. <paramref name="warp"/>: dents, moves the point (x, y) of the sheet;
        /// then <paramref name="rows"/> rows along the ribs at the near level. <paramref name="back"/>: also seen from behind.</summary>
        public static void Sheet(DetailSink s, Vector3 c, Vector2 size, Quaternion q, float pitch, float depth, bool back = false, float crest = 0.35f, float flank = 0.15f,
            Func<Vector2, Vector3> warp = null, int rows = 8)
        {
            int ribs = Mathf.Max(1, Mathf.RoundToInt(size.x / pitch));
            float pit = size.x / ribs, valley = 1f - crest - flank * 2f, w0 = -size.x * 0.5f;
            var line = new List<Vector2>(ribs * 4 + 2);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (Mathf.Min(size.x, size.y) < e * 0.9f) continue;
                line.Clear();
                if (depth < e * 0.8f) { line.Add(new Vector2(w0, depth * 0.5f)); line.Add(new Vector2(-w0, depth * 0.5f)); }
                else if (depth < e * 1.8f)
                {
                    line.Add(new Vector2(w0, 0f));
                    for (int i = 0; i < ribs; i++) { line.Add(new Vector2(w0 + (i + 0.5f) * pit, depth)); line.Add(new Vector2(w0 + (i + 1f) * pit, 0f)); }
                }
                else
                {
                    line.Add(new Vector2(w0, 0f));
                    for (int i = 0; i < ribs; i++)
                    {
                        float x = w0 + (i + valley * 0.5f) * pit;
                        line.Add(new Vector2(x, 0f)); line.Add(new Vector2(x + flank * pit, depth)); line.Add(new Vector2(x + (flank + crest) * pit, depth)); line.Add(new Vector2(x + (flank * 2f + crest) * pit, 0f));
                    }
                    line.Add(new Vector2(-w0, 0f));
                }
                int r = warp == null ? 1 : Mathf.Max(1, rows >> l);
                Vector3 P(int i, int j)
                {
                    float y = -size.y * 0.5f + size.y * j / r;
                    var o = new Vector3(line[i].x, y, line[i].y);
                    return warp == null ? o : o + warp(new Vector2(o.x, y));
                }
                float u = 0f;
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    float g = (line[i + 1] - line[i]).magnitude;
                    for (int j = 0; j < r; j++)
                    {
                        Vector3 N(int a, int b) => Vector3.Cross(P(a + 1, b) - P(a, b), P(a, Mathf.Min(r, b + 1)) - P(a, Mathf.Max(0, b - 1)));
                        Vector3 n0 = N(i, j), n1 = N(i, j + 1);
                        float v0 = -size.y * 0.5f + size.y * j / r, v1 = v0 + size.y / r;
                        for (int side = 1; side >= (back ? -1 : 1); side -= 2)
                            s.Q(s.V(c + q * P(i, j), q * (n0 * side), new Vector2(u, v0)), s.V(c + q * P(i + 1, j), q * (n0 * side), new Vector2(u + g, v0)),
                                s.V(c + q * P(i + 1, j + 1), q * (n1 * side), new Vector2(u + g, v1)), s.V(c + q * P(i, j + 1), q * (n1 * side), new Vector2(u, v1)));
                    }
                    u += g;
                }
            }
        }
    }
}
