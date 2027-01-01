using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>Rounded boxes, tubes, turned shapes, rocks and picture quads for the moon base.</summary>
    public sealed partial class MoonShape
    {
        private static void V(Part p, Vector3 v, Vector3 n)
        {
            p.v.Add(v); p.n.Add(n); p.c.Add(White);
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            p.uv.Add(ay >= ax && ay >= az ? new Vector2(v.x, v.z) : ax >= az ? new Vector2(v.z, v.y) : new Vector2(v.x, v.y));
        }

        // winding follows the vertex normals, so callers need not care about order
        private static void Tri(Part p, int a, int b, int c)
        {
            Vector3 f = Vector3.Cross(p.v[b] - p.v[a], p.v[c] - p.v[a]);
            if (Vector3.Dot(f, p.n[a] + p.n[b] + p.n[c]) < 0f) { int t = b; b = c; c = t; }
            p.tri.Add(a); p.tri.Add(b); p.tri.Add(c);
        }

        private static void Face4(Part p, int a, int b, int c, int d) { Tri(p, a, b, c); Tri(p, a, c, d); }

        /// <summary>A box with rounded-off edges: no edge of it reads as a plain block.</summary>
        public void Bevel(MoonMat m, Vector3 center, Vector3 size, Quaternion rot, float bevel)
        {
            var p = Of(m);
            Vector3 h = size * 0.5f;
            float b = Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.95f);
            Vector3 k = h - Vector3.one * b;
            int o = p.v.Count;
            // three vertices per corner: one on each of the faces that meet there
            for (int i = 0; i < 8; i++)
            {
                var s = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                for (int ax = 0; ax < 3; ax++)
                {
                    Vector3 q = Vector3.Scale(s, k);
                    q[ax] = s[ax] * h[ax];
                    Vector3 n = Vector3.zero; n[ax] = s[ax];
                    V(p, center + rot * q, rot * n);
                }
            }
            int I(int corner, int ax) => o + corner * 3 + ax;
            for (int ax = 0; ax < 3; ax++)
            {
                int u = 1 << ((ax + 1) % 3), w = 1 << ((ax + 2) % 3);
                for (int side = 0; side < 2; side++)
                {
                    int c0 = side << ax;
                    Face4(p, I(c0, ax), I(c0 | u, ax), I(c0 | u | w, ax), I(c0 | w, ax));
                }
                // the four edges that run along this axis
                int e = 1 << ax, a1 = (ax + 1) % 3, a2 = (ax + 2) % 3;
                for (int j = 0; j < 4; j++)
                {
                    int c0 = ((j & 1) << a1) | (((j >> 1) & 1) << a2);
                    Face4(p, I(c0, a1), I(c0 | e, a1), I(c0 | e, a2), I(c0, a2));
                }
            }
            for (int i = 0; i < 8; i++) Tri(p, I(i, 0), I(i, 1), I(i, 2));
        }

        /// <summary>A round pipe or bar through the points.</summary>
        public void Tube(MoonMat m, IList<Vector3> pts, float r, int sides = 8, bool caps = true)
        {
            var p = Of(m);
            int o = p.v.Count, n = pts.Count;
            Vector3 prev = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = (pts[Mathf.Min(i + 1, n - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 u = i == 0 ? Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized
                    : Vector3.ProjectOnPlane(prev, d).normalized;
                prev = u;
                Vector3 w = Vector3.Cross(d, u);
                for (int s = 0; s < sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    Vector3 dir = u * Mathf.Cos(a) + w * Mathf.Sin(a);
                    V(p, pts[i] + dir * r, dir);
                }
            }
            for (int i = 0; i + 1 < n; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a = o + i * sides + s, b = o + i * sides + (s + 1) % sides;
                    Face4(p, a, b, b + sides, a + sides);
                }
            if (!caps) return;
            for (int end = 0; end < 2; end++)
            {
                int ring = end == 0 ? 0 : n - 1;
                Vector3 d = (pts[end == 0 ? 0 : n - 1] - pts[end == 0 ? 1 : n - 2]).normalized;
                int c0 = p.v.Count;
                V(p, pts[ring], d);
                for (int s = 0; s < sides; s++) V(p, p.v[o + ring * sides + s], d);
                for (int s = 0; s < sides; s++) Tri(p, c0, c0 + 1 + s, c0 + 1 + (s + 1) % sides);
            }
        }

        public void Tube(MoonMat m, Vector3 a, Vector3 b, float r, int sides = 8) => Tube(m, new[] { a, b }, r, sides);

        /// <summary>A turned shape: the profile (radius, height) goes round the local y axis; each step keeps its own crisp normal.
        /// Ordered from the bottom up the faces look outwards.</summary>
        public void Lathe(MoonMat m, Vector3 origin, Quaternion rot, IList<Vector2> prof, int sides, float from = 0f, float to = 360f)
        {
            var p = Of(m);
            for (int k = 0; k + 1 < prof.Count; k++)
            {
                Vector2 a = prof[k], b = prof[k + 1];
                Vector2 pn = new Vector2(b.y - a.y, a.x - b.x).normalized;
                int o = p.v.Count;
                for (int s = 0; s <= sides; s++)
                {
                    float t = Mathf.Lerp(from, to, s / (float)sides) * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Cos(t), 0f, Mathf.Sin(t));
                    Vector3 n = rot * (dir * pn.x + Vector3.up * pn.y);
                    V(p, origin + rot * (dir * a.x + Vector3.up * a.y), n);
                    V(p, origin + rot * (dir * b.x + Vector3.up * b.y), n);
                }
                for (int s = 0; s < sides; s++)
                {
                    int i = o + s * 2;
                    Face4(p, i, i + 1, i + 3, i + 2);
                }
            }
        }

        /// <summary>A tomato: round all over, a little flat, drawn in at the top, with five soft ribs there.</summary>
        public void Fruit(MoonMat m, Vector3 origin, Quaternion rot, float r)
        {
            const int sides = 15, rings = 8;
            var p = Of(m);
            int o = p.v.Count;
            Vector3 At(float e, float a)
            {
                float up = Mathf.Max(0f, -Mathf.Cos(e)), rib = 1f + 0.05f * up * Mathf.Cos(a * 5f), dent = Mathf.Exp(-Mathf.Pow((Mathf.PI - e) / 0.42f, 2f)) * 0.2f;
                float wide = Mathf.Sin(e) * r * rib;
                return new Vector3(Mathf.Cos(a) * wide, (-Mathf.Cos(e) * 0.86f - dent) * r, Mathf.Sin(a) * wide);
            }
            for (int k = 0; k <= rings; k++)
                for (int s = 0; s <= sides; s++)
                {
                    float e = k / (float)rings * Mathf.PI, a = s / (float)sides * Mathf.PI * 2f, in_ = Mathf.Clamp(e, 0.05f, Mathf.PI - 0.05f);
                    Vector3 n = Vector3.Cross(At(in_ + 0.04f, a) - At(in_ - 0.04f, a), At(in_, a + 0.04f) - At(in_, a - 0.04f));
                    float l = Mathf.Sqrt(n.sqrMagnitude);
                    n = k == 0 ? Vector3.down : k == rings ? Vector3.up : l > 1e-12f ? n / l : Vector3.up;
                    V(p, origin + rot * At(e, a), rot * n);
                }
            for (int k = 0; k < rings; k++)
                for (int s = 0; s < sides; s++)
                {
                    int q = o + k * (sides + 1) + s, w = q + sides + 1;
                    if (k > 0) Tri(p, q, w, q + 1);
                    if (k < rings - 1) Tri(p, q + 1, w, w + 1);
                }
        }

        /// <summary>A flat quad with a piece of a picture on it: a bottom left, b bottom right, c top right, d top left.</summary>
        public void Picture(MoonMat m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Rect uv)
        {
            var p = Of(m);
            int o = p.v.Count;
            Vector3 n = Vector3.Cross(d - a, b - a).normalized;
            V(p, a, n); V(p, b, n); V(p, c, n); V(p, d, n);
            p.uv[o] = new Vector2(uv.xMin, uv.yMin); p.uv[o + 1] = new Vector2(uv.xMax, uv.yMin);
            p.uv[o + 2] = new Vector2(uv.xMax, uv.yMax); p.uv[o + 3] = new Vector2(uv.xMin, uv.yMax);
            Face4(p, o, o + 1, o + 2, o + 3);
        }

        /// <summary>The leaves on the picture of <see cref="MoonTextures"/>: where each begins and how wide it is.</summary>
        public enum LeafKind { Lettuce, LettucePale, Tomato, Blade, Straw, Wilted, Seedling }
        private static readonly Vector2[] LeafAt = { new(0f, 192f), new(192f, 192f), new(384f, 256f), new(640f, 64f), new(704f, 64f), new(768f, 160f), new(928f, 96f) };

        /// <summary>A leaf: a strip that carries the picture, whose transparent part gives it its edge. It rises on its midrib and hangs over
        /// at the tip, folded a little along the rib; <paramref name="frill"/> waves its edges. The upper side is lit as any surface; the
        /// under side has the light that falls on the upper one, yellower and weaker: what shines through.</summary>
        public void Leaf(LeafKind kind, Vector3 root, Vector3 dir, float len, float width, float droop, float fold = 0.3f, float frill = 0f)
        {
            Vector3 side = Vector3.Cross(dir, Vector3.up);
            side = side.sqrMagnitude < 1e-4f ? Vector3.right : side.normalized;
            Vector3 bend = root + dir * (len * 0.55f) + Vector3.up * (len * (0.2f + droop * 0.35f));
            Vector3 tip = root + dir * len - Vector3.up * (len * droop);
            float turn = Mathf.Sin((root.x * 31f + root.z * 17f + dir.x * 7f) * 3f);
            bool thin = kind == LeafKind.Blade || kind == LeafKind.Straw;
            int seg = thin ? 4 : frill > 0f ? 6 : 5, cols = thin ? 2 : frill > 0f ? 5 : 3;
            var at = new Vector3[(seg + 1) * cols];
            var nor = new Vector3[at.Length];
            var uv = new Vector2[at.Length];
            Vector2 pic = LeafAt[(int)kind];
            for (int i = 0; i <= seg; i++)
            {
                float t = i / (float)seg;
                Vector3 mid = Vector3.Lerp(Vector3.Lerp(root, bend, t), Vector3.Lerp(bend, tip, t), t);
                Vector3 along = (Vector3.Lerp(bend, tip, t) - Vector3.Lerp(root, bend, t)).normalized;
                Vector3 across = Quaternion.AngleAxis(turn * 28f * t, along) * side;
                Vector3 up = Vector3.Cross(across, along);
                if (up.y < 0f) up = -up;
                for (int k = 0; k < cols; k++)
                {
                    float w = k / (cols - 1f) * 2f - 1f, out_ = Mathf.Abs(w);
                    float wave = frill * out_ * out_ * Mathf.Sin(i * 2.3f + k * 1.9f + turn * 9f) * Mathf.Clamp01(t * 3f);
                    at[i * cols + k] = mid + across * (w * width * (1f - 0.25f * fold * out_)) + up * (width * (fold * out_ + wave));
                    uv[i * cols + k] = new Vector2((pic.x + 3f + (w * 0.5f + 0.5f) * (pic.y - 6f)) / 1024f, 0.004f + t * 0.99f);
                }
            }
            for (int i = 0; i <= seg; i++)
                for (int k = 0; k < cols; k++)
                {
                    Vector3 a = at[Mathf.Min(i + 1, seg) * cols + k] - at[Mathf.Max(i - 1, 0) * cols + k], b = at[i * cols + Mathf.Min(k + 1, cols - 1)] - at[i * cols + Mathf.Max(k - 1, 0)];
                    Vector3 n = Vector3.Cross(b, a);
                    n = n.sqrMagnitude > 1e-14f ? n / Mathf.Sqrt(n.sqrMagnitude) : Vector3.up;
                    nor[i * cols + k] = n.y < 0f && dir.y < 0.9f ? -n : n;
                }
            bool faceUp = Vector3.Dot(Vector3.Cross(at[cols + 1] - at[0], at[1] - at[0]), nor[1]) > 0f;
            for (int under = 0; under < 2; under++)
            {
                var p = Of(under == 0 ? MoonMat.LeafA : MoonMat.LeafB);
                int o = p.v.Count;
                for (int i = 0; i < at.Length; i++) { p.v.Add(at[i]); p.n.Add(nor[i]); p.c.Add(White); p.uv.Add(uv[i]); }
                for (int i = 0; i < seg; i++)
                    for (int k = 0; k + 1 < cols; k++)
                    {
                        int q = o + i * cols + k;
                        int[] f = { q, q + cols + 1, q + 1, q, q + cols, q + cols + 1 };
                        bool flip = faceUp == (under == 1);
                        for (int j = 0; j < 6; j += 3) { p.tri.Add(f[j]); p.tri.Add(f[j + (flip ? 2 : 1)]); p.tri.Add(f[j + (flip ? 1 : 2)]); }
                    }
            }
        }

        /// <summary>Stamps a ready mesh (rock) at a place.</summary>
        public void Stamp(MoonMat m, MoonRockMesh rock, Vector3 at, Quaternion rot, Vector3 scale)
        {
            var p = Of(m);
            int o = p.v.Count;
            var inv = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            for (int i = 0; i < rock.v.Length; i++)
                V(p, at + rot * Vector3.Scale(rock.v[i], scale), (rot * Vector3.Scale(rock.n[i], inv)).normalized);
            for (int i = 0; i < rock.t.Length; i++) p.tri.Add(o + rock.t[i]);
        }
    }

    /// <summary>An angular boulder of unit radius: an icosphere pushed about by noise and cut by a few flat planes.</summary>
    public sealed class MoonRockMesh
    {
        public Vector3[] v, n;
        public int[] t;

        public static MoonRockMesh Make(System.Random rng, int sub, float rough, float soft = 0.6f)
        {
            float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var pts = new List<Vector3> {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1) };
            for (int i = 0; i < pts.Count; i++) pts[i] = pts[i].normalized;
            var tris = new List<int> { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                                       3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            for (int s = 0; s < sub; s++)
            {
                var mid = new Dictionary<long, int>();
                var next = new List<int>(tris.Count * 4);
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (mid.TryGetValue(key, out int i)) return i;
                    pts.Add(((pts[a] + pts[b]) * 0.5f).normalized);
                    return mid[key] = pts.Count - 1;
                }
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = next;
            }
            var lumps = new Vector4[9];
            for (int i = 0; i < lumps.Length; i++)
            {
                Vector3 d = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f).normalized;
                lumps[i] = new Vector4(d.x, d.y, d.z, 0.55f + 0.35f * (float)rng.NextDouble());
            }
            var shaped = new Vector3[pts.Count];
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 q = pts[i] * (1f + rough * ((float)rng.NextDouble() - 0.5f));
                // broad lumps and finer knobs, each shape its own
                Vector3 u = q + new Vector3(lumps[0].x, lumps[0].y, lumps[0].z) * 7f;
                q *= 1f + 0.55f * (Mathf.PerlinNoise(u.x * 1.4f + u.z * 0.6f, u.y * 1.4f - u.z * 0.8f) - 0.5f)
                        + 0.24f * (Mathf.PerlinNoise(u.y * 3.7f + u.x, u.z * 3.7f - u.x) - 0.5f);
                // flat fracture faces
                for (int k = 0; k < lumps.Length; k++)
                {
                    var d = new Vector3(lumps[k].x, lumps[k].y, lumps[k].z);
                    float over = Vector3.Dot(q, d) - lumps[k].w - 0.12f;
                    if (over > 0f) q -= d * over;
                }
                shaped[i] = q;
            }
            var smooth = new Vector3[shaped.Length];
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 f = Vector3.Cross(shaped[tris[i + 1]] - shaped[tris[i]], shaped[tris[i + 2]] - shaped[tris[i]]);
                if (Vector3.Dot(f, shaped[tris[i]]) < 0f) { int t2 = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = t2; f = -f; }
                smooth[tris[i]] += f; smooth[tris[i + 1]] += f; smooth[tris[i + 2]] += f;
            }
            // half faceted: each corner keeps mostly the normal of its face
            var r = new MoonRockMesh { v = new Vector3[tris.Count], n = new Vector3[tris.Count], t = new int[tris.Count] };
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 f = Vector3.Cross(shaped[tris[i + 1]] - shaped[tris[i]], shaped[tris[i + 2]] - shaped[tris[i]]).normalized;
                for (int k = 0; k < 3; k++)
                {
                    r.v[i + k] = shaped[tris[i + k]];
                    r.n[i + k] = Vector3.Slerp(f, smooth[tris[i + k]].normalized, soft);
                    r.t[i + k] = i + k;
                }
            }
            return r;
        }

        /// <summary>A convex collider of the shape; <paramref name="step"/> takes every so many corners, which changes it little.</summary>
        public Mesh Hull(int step = 1)
        {
            var m = new Mesh { name = "MoonRockHull" };
            var pts = new Vector3[Mathf.Max(3, v.Length / step / 3 * 3)];
            for (int i = 0; i < pts.Length; i++) pts[i] = v[i * step % v.Length];
            var tri = new int[pts.Length];
            for (int i = 0; i < tri.Length; i++) tri[i] = i;
            m.vertices = pts;
            m.triangles = tri;
            m.RecalculateBounds();
            return m;
        }
    }
}
