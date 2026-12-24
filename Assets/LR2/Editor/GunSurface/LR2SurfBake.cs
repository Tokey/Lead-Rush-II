#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// B264: what the texture knows about the shape of the gun. For every texel: which triangle it lies on and where; how
    /// far the nearest sharp edge is (outward edges wear, inward edges collect dirt); and how much of its surroundings is
    /// closed off by the gun itself, near (dirt) and far (how exposed the place is to hands, slings and tables).
    /// </summary>
    internal sealed class LR2SurfBake
    {
        internal struct Tri
        {
            public Vector2 uv0, e1, e2; public float inv;       // texture side
            public Vector3 p0, E1, E2, ng;                      // gun side
            public Vector3 n0, n1, n2, t0, t1, t2; public float tw;
            public Vector3 pu, pv;                              // metres per whole texture along u and v
            public byte finish, tag; public int chart; public bool ok;
        }

        internal struct Point
        {
            public int tri;
            public Vector3 p, ns, ng, nRaw, tRaw; public float tw;
        }

        internal struct Edge { public Vector3 a, b, n1, n2; public float sharp; }

        public Tri[] tris;
        public int R;
        public int[] id;                 // per texel: triangle or -1
        public float texel;              // metres per texel, on average
        public int covered;
        public Edge[] outward, inward;
        private int[] _outStart, _outList, _inStart, _inList;
        private Vector3 _gridLo; private int _gx, _gy, _gz;
        private const float GridCell = 0.0025f, Reach = 0.003f;
        public int aoR; public float[] aoNear, aoFar; private int[] _aoId;
        private Bvh _bvh;

        public LR2SurfBake(LR2SurfGeo.Soup soup)
        {
            int n = soup.Tris;
            tris = new Tri[n];
            for (int t = 0; t < n; t++)
            {
                var r = new Tri
                {
                    uv0 = soup.uv[3 * t], e1 = soup.uv[3 * t + 1] - soup.uv[3 * t], e2 = soup.uv[3 * t + 2] - soup.uv[3 * t],
                    p0 = soup.p[3 * t], E1 = soup.p[3 * t + 1] - soup.p[3 * t], E2 = soup.p[3 * t + 2] - soup.p[3 * t],
                    n0 = soup.n[3 * t], n1 = soup.n[3 * t + 1], n2 = soup.n[3 * t + 2],
                    t0 = soup.tan[3 * t], t1 = soup.tan[3 * t + 1], t2 = soup.tan[3 * t + 2], tw = soup.tan[3 * t].w,
                    finish = soup.finish[t], chart = soup.chart[t], tag = soup.tag[t],
                };
                float det = r.e1.x * r.e2.y - r.e1.y * r.e2.x;
                Vector3 N = Vector3.Cross(r.E1, r.E2);
                r.ok = Mathf.Abs(det) > 1e-14f && N.magnitude > 2e-12f;
                if (r.ok)
                {
                    r.inv = 1f / det;
                    r.ng = LR2SurfNoise.Unit(N);
                    // the unwrap may mirror a piece: the outward side is the one the vertex normals point to
                    if (Vector3.Dot(r.ng, r.n0 + r.n1 + r.n2) < 0f) r.ng = -r.ng;
                    r.pu = (r.E1 * r.e2.y - r.E2 * r.e1.y) * r.inv;
                    r.pv = (r.E2 * r.e1.x - r.E1 * r.e2.x) * r.inv;
                }
                tris[t] = r;
            }
        }

        // ------------------------------------------------------------------ texels

        public static int[] Raster(Tri[] tris, int R, int gutter, out int covered)
        {
            var id = new int[R * R];
            for (int i = 0; i < id.Length; i++) id[i] = -1;
            Parallel.For(0, tris.Length, t =>
            {
                ref Tri r = ref tris[t];
                if (!r.ok) return;
                Vector2 a = r.uv0 * R, b = (r.uv0 + r.e1) * R, c = (r.uv0 + r.e2) * R;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - 0.5f));
                int x1 = Mathf.Min(R - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - 0.5f));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - 0.5f));
                int y1 = Mathf.Min(R - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - 0.5f));
                float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                if (Mathf.Abs(area) < 1e-9f) return;
                float inv = 1f / area;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f;
                        float wb = ((px - a.x) * (c.y - a.y) - (py - a.y) * (c.x - a.x)) * inv;
                        float wc = ((b.x - a.x) * (py - a.y) - (b.y - a.y) * (px - a.x)) * inv;
                        if (wb < -1e-4f || wc < -1e-4f || wb + wc > 1.0001f) continue;
                        id[y * R + x] = t;
                    }
            });
            covered = 0;
            var front = new List<int>();
            for (int i = 0; i < id.Length; i++)
            {
                if (id[i] < 0) continue;
                covered++;
                int x = i % R, y = i / R;
                if ((x > 0 && id[i - 1] < 0) || (x < R - 1 && id[i + 1] < 0) || (y > 0 && id[i - R] < 0) || (y < R - 1 && id[i + R] < 0)) front.Add(i);
            }
            // margin around every piece: the texel takes the triangle of its neighbour and is filled as if the triangle went on
            for (int pass = 0; pass < gutter && front.Count > 0; pass++)
            {
                var next = new List<int>(front.Count);
                foreach (int i in front)
                {
                    int x = i % R, y = i / R, t = id[i];
                    if (x > 0 && id[i - 1] < 0) { id[i - 1] = t; next.Add(i - 1); }
                    if (x < R - 1 && id[i + 1] < 0) { id[i + 1] = t; next.Add(i + 1); }
                    if (y > 0 && id[i - R] < 0) { id[i - R] = t; next.Add(i - R); }
                    if (y < R - 1 && id[i + R] < 0) { id[i + R] = t; next.Add(i + R); }
                }
                front = next;
            }
            return id;
        }

        public void RasterAll(int size, double area)
        {
            R = size;
            id = Raster(tris, R, Mathf.Max(4, R / 512), out covered);
            texel = (float)Math.Sqrt(area / Math.Max(1, covered));
        }

        /// <summary>The place on the gun of a point of the texture, on triangle t (also outside its border: the margin).</summary>
        public void At(int t, float u, float v, out Point q)
        {
            ref Tri r = ref tris[t];
            float du = u - r.uv0.x, dv = v - r.uv0.y;
            float b1 = Mathf.Clamp((du * r.e2.y - dv * r.e2.x) * r.inv, -2f, 3f);
            float b2 = Mathf.Clamp((r.e1.x * dv - r.e1.y * du) * r.inv, -2f, 3f);
            float b0 = 1f - b1 - b2;
            q.tri = t;
            q.p = r.p0 + r.E1 * b1 + r.E2 * b2;
            // inside the triangle the frame is the blend of the corners, as the graphics card blends it; in the margin it stays at the border
            float c1 = Mathf.Clamp01(b1), c2 = Mathf.Clamp01(b2), c0 = Mathf.Clamp01(b0);
            float s = c0 + c1 + c2; c0 /= s; c1 /= s; c2 /= s;
            q.nRaw = r.n0 * c0 + r.n1 * c1 + r.n2 * c2;
            q.tRaw = r.t0 * c0 + r.t1 * c1 + r.t2 * c2;
            q.tw = r.tw;
            q.ns = LR2SurfNoise.Unit(q.nRaw);
            q.ng = r.ng;
        }

        // ------------------------------------------------------------------ edges

        public string BuildEdges(LR2SurfGeo.Soup soup)
        {
            int n = soup.Tris;
            var weld = new Dictionary<long, int>();
            var vid = new int[n * 3];
            for (int i = 0; i < n * 3; i++)
            {
                Vector3 p = soup.p[i];
                long k = ((long)(Mathf.RoundToInt(p.x / 1e-5f) + 1000000) << 42) | ((long)(Mathf.RoundToInt(p.y / 1e-5f) + 1000000) << 21) | (long)(Mathf.RoundToInt(p.z / 1e-5f) + 1000000);
                if (!weld.TryGetValue(k, out int v)) weld[k] = v = weld.Count;
                vid[i] = v;
            }
            var first = new Dictionary<long, int>();   // edge -> corner index of its start in the first triangle
            var done = new HashSet<long>();
            var outs = new List<Edge>(); var ins = new List<Edge>();
            int smooth = 0;
            for (int t = 0; t < n; t++)
            {
                if (!tris[t].ok) continue;
                for (int c = 0; c < 3; c++)
                {
                    int ia = 3 * t + c, ib = 3 * t + (c + 1) % 3;
                    int va = vid[ia], vb = vid[ib];
                    if (va == vb) continue;
                    long key = va < vb ? ((long)va << 32) | (uint)vb : ((long)vb << 32) | (uint)va;
                    if (!first.TryGetValue(key, out int other)) { first[key] = ia; continue; }
                    if (!done.Add(key)) continue;
                    int t2 = other / 3;
                    if (t2 == t || !tris[t2].ok) continue;
                    Vector3 n1 = tris[t].ng, n2 = tris[t2].ng;
                    float cos = Vector3.Dot(n1, n2);
                    if (cos > 0.94f) continue;                                  // under 20 degrees: not an edge
                    // an edge the modeller shaded round is a curved surface, not an edge
                    int oa = other, ob = 3 * t2 + (other % 3 + 1) % 3;
                    Vector3 na = soup.n[ia], nb = soup.n[ib];
                    Vector3 ma = vid[oa] == va ? soup.n[oa] : soup.n[ob], mb = vid[oa] == va ? soup.n[ob] : soup.n[oa];
                    if (Vector3.Dot(na, ma) > 0.97f && Vector3.Dot(nb, mb) > 0.97f) { smooth++; continue; }
                    // outward or inward: is the third corner of the other triangle behind this one's plane
                    int oc = 3 * t2 + (other % 3 + 2) % 3;
                    float side = Vector3.Dot(n1, soup.p[oc] - soup.p[ia]);
                    float len = (soup.p[ib] - soup.p[ia]).magnitude;
                    if (Mathf.Abs(side) < 1e-6f || len < 1e-5f) continue;
                    float angle = Mathf.Acos(Mathf.Clamp(cos, -1f, 1f)) * Mathf.Rad2Deg;
                    var e = new Edge { a = soup.p[ia], b = soup.p[ib], n1 = n1, n2 = n2, sharp = Mathf.Clamp01((angle - 15f) / 50f) };
                    if (side < 0f) outs.Add(e); else ins.Add(e);
                }
            }
            outward = outs.ToArray(); inward = ins.ToArray();
            Vector3 lo = Vector3.one * 1e9f, hi = Vector3.one * -1e9f;
            for (int i = 0; i < n * 3; i++) { lo = Vector3.Min(lo, soup.p[i]); hi = Vector3.Max(hi, soup.p[i]); }
            _gridLo = lo - Vector3.one * (Reach + GridCell);
            Vector3 size = hi - lo + Vector3.one * 2f * (Reach + GridCell);
            _gx = Mathf.CeilToInt(size.x / GridCell); _gy = Mathf.CeilToInt(size.y / GridCell); _gz = Mathf.CeilToInt(size.z / GridCell);
            Bin(outward, out _outStart, out _outList);
            Bin(inward, out _inStart, out _inList);
            BuildContact(soup, lo, hi);
            return $"{outward.Length} outward and {inward.Length} inward sharp edges, {smooth} round ones left out";
        }

        private void Bin(Edge[] edges, out int[] start, out int[] list)
        {
            int cells = _gx * _gy * _gz;
            var count = new int[cells + 1];
            for (int pass = 0; pass < 2; pass++)
            {
                // pass 0 counts, pass 1 fills
                list0 = pass == 0 ? null : list0;
                for (int e = 0; e < edges.Length; e++)
                {
                    Vector3 lo = Vector3.Min(edges[e].a, edges[e].b) - Vector3.one * Reach - _gridLo;
                    Vector3 hi = Vector3.Max(edges[e].a, edges[e].b) + Vector3.one * Reach - _gridLo;
                    int x0 = Mathf.Max(0, (int)(lo.x / GridCell)), x1 = Mathf.Min(_gx - 1, (int)(hi.x / GridCell));
                    int y0 = Mathf.Max(0, (int)(lo.y / GridCell)), y1 = Mathf.Min(_gy - 1, (int)(hi.y / GridCell));
                    int z0 = Mathf.Max(0, (int)(lo.z / GridCell)), z1 = Mathf.Min(_gz - 1, (int)(hi.z / GridCell));
                    for (int z = z0; z <= z1; z++)
                        for (int y = y0; y <= y1; y++)
                            for (int x = x0; x <= x1; x++)
                            {
                                // skip cells the segment does not come near
                                Vector3 c = _gridLo + new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * GridCell;
                                if (SegDist(c, edges[e].a, edges[e].b) > Reach + GridCell * 0.87f) continue;
                                int cell = (z * _gy + y) * _gx + x;
                                if (pass == 0) count[cell + 1]++;
                                else list0[fill[cell]++] = e;
                            }
                }
                if (pass == 0)
                {
                    for (int i = 0; i < cells; i++) count[i + 1] += count[i];
                    list0 = new int[count[cells]];
                    fill = new int[cells];
                    Array.Copy(count, fill, cells);
                }
            }
            start = count; list = list0;
            list0 = null; fill = null;
        }
        private int[] list0, fill;

        private static float SegDist(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-12f, ab.sqrMagnitude));
            return (p - (a + ab * t)).magnitude;
        }

        /// <summary>
        /// As above for outward edges, and also the distance to the nearest edge that runs another way (Reach when there is
        /// none). Both are short only where edges meet: a corner takes more knocks than the middle of an edge.
        /// </summary>
        public float NearEdge(in Vector3 p, in Vector3 ng, out float sharp, out float corner)
        {
            corner = Reach;
            float best = NearEdge(true, p, ng, out _, out sharp);
            if (best >= Reach) return best;
            Vector3 q = (p - _gridLo) / GridCell;
            int cell = ((int)q.z * _gy + (int)q.y) * _gx + (int)q.x;
            Vector3 along = Vector3.zero;
            for (int pass = 0; pass < 2; pass++)
                for (int i = _outStart[cell]; i < _outStart[cell + 1]; i++)
                {
                    ref Edge e = ref outward[_outList[i]];
                    float m1 = Vector3.Dot(ng, e.n1), m2 = Vector3.Dot(ng, e.n2);
                    bool one = m1 >= m2;
                    if ((one ? m1 : m2) < 0.8f) continue;
                    if (Mathf.Abs(Vector3.Dot(p - e.a, one ? e.n1 : e.n2)) > 4e-4f) continue;
                    float d = SegDist(p, e.a, e.b);
                    if (pass == 0) { if (d <= best) along = LR2SurfNoise.Unit(e.b - e.a); }
                    else if (d < corner && Mathf.Abs(Vector3.Dot(along, LR2SurfNoise.Unit(e.b - e.a))) < 0.8f) corner = d;
                }
            return best;
        }

        /// <summary>Distance to the nearest sharp edge of the face the point lies on (Reach when there is none), and what lies across it.</summary>
        public float NearEdge(bool outwardEdges, in Vector3 p, in Vector3 ng, out Vector3 across, out float sharp)
        {
            across = ng; sharp = 0f;
            var edges = outwardEdges ? outward : inward;
            var start = outwardEdges ? _outStart : _inStart;
            var list = outwardEdges ? _outList : _inList;
            Vector3 q = (p - _gridLo) / GridCell;
            int x = (int)q.x, y = (int)q.y, z = (int)q.z;
            if (x < 0 || y < 0 || z < 0 || x >= _gx || y >= _gy || z >= _gz) return Reach;
            int cell = (z * _gy + y) * _gx + x;
            float best = Reach;
            for (int i = start[cell]; i < start[cell + 1]; i++)
            {
                ref Edge e = ref edges[list[i]];
                float m1 = Vector3.Dot(ng, e.n1), m2 = Vector3.Dot(ng, e.n2);
                bool one = m1 >= m2;
                if ((one ? m1 : m2) < 0.8f) continue;
                if (Mathf.Abs(Vector3.Dot(p - e.a, one ? e.n1 : e.n2)) > 4e-4f) continue;
                float d = SegDist(p, e.a, e.b);
                if (d < best) { best = d; across = one ? e.n2 : e.n1; sharp = e.sharp; }
            }
            return best;
        }

        // ------------------------------------------------------------------ what sticks out

        // Hands, slings, tables and walls touch what stands furthest out. For five directions (both sides, down, up, the
        // muzzle) a coarse depth picture of the gun says how far out the surface reaches at each place, and on average around
        // it over a few centimetres. Down to the rear is left out: the butt has its own places.
        private const float Bin3 = 0.003f;
        private static readonly int[] DirAxis = { 0, 0, 1, 1, 2 };
        private static readonly float[] DirSign = { 1f, -1f, -1f, 1f, 1f };
        private float[][] _outer, _around;
        private int[] _cw, _ch;
        private Vector3 _cLo;

        private static float Axis(in Vector3 v, int a) => a == 0 ? v.x : a == 1 ? v.y : v.z;
        private static void Plane(in Vector3 v, int a, out float u, out float w)
        {
            u = a == 2 ? v.x : v.z; w = a == 1 ? v.x : v.y;
        }

        private void BuildContact(LR2SurfGeo.Soup soup, Vector3 lo, Vector3 hi)
        {
            _cLo = lo - Vector3.one * Bin3;
            _outer = new float[5][]; _around = new float[5][]; _cw = new int[5]; _ch = new int[5];
            for (int d = 0; d < 5; d++)
            {
                int a = DirAxis[d]; float sg = DirSign[d];
                Plane(hi - _cLo, a, out float su, out float sv);
                int w = (int)(su / Bin3) + 3, h = (int)(sv / Bin3) + 3;
                var far = new float[w * h];
                for (int i = 0; i < far.Length; i++) far[i] = -1e9f;
                for (int t = 0; t < soup.Tris; t++)
                {
                    Vector3 p0 = soup.p[3 * t], e1 = soup.p[3 * t + 1] - p0, e2 = soup.p[3 * t + 2] - p0;
                    int steps = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(e1.magnitude, Mathf.Max(e2.magnitude, (e2 - e1).magnitude)) / (Bin3 * 0.6f)), 1, 600);
                    for (int i = 0; i <= steps; i++)
                        for (int j = 0; j <= steps - i; j++)
                        {
                            Vector3 p = p0 + e1 * ((float)i / steps) + e2 * ((float)j / steps);
                            Plane(p - _cLo, a, out float u, out float v);
                            int x = Mathf.Clamp((int)(u / Bin3), 0, w - 1), y = Mathf.Clamp((int)(v / Bin3), 0, h - 1);
                            float depth = Axis(p, a) * sg;
                            if (depth > far[y * w + x]) far[y * w + x] = depth;
                        }
                }
                // the furthest within a centimetre, and the mean over about 4 cm, both over places the gun covers
                var outer = new float[w * h]; var around = new float[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float best = -1e9f, sum = 0f; int n = 0;
                        for (int j = -7; j <= 7; j++)
                            for (int i = -7; i <= 7; i++)
                            {
                                int xx = x + i, yy = y + j;
                                if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                                float z = far[yy * w + xx];
                                if (z < -1e8f) continue;
                                sum += z; n++;
                                if (i >= -2 && i <= 2 && j >= -2 && j <= 2 && z > best) best = z;
                            }
                        outer[y * w + x] = best; around[y * w + x] = n > 0 ? sum / n : -1e9f;
                    }
                _outer[d] = outer; _around[d] = around; _cw[d] = w; _ch[d] = h;
            }
        }

        private static float Read(float[] m, int w, int h, float u, float v)
        {
            float fx = u / Bin3 - 0.5f, fy = v / Bin3 - 0.5f;
            int x = Mathf.Clamp(Mathf.FloorToInt(fx), 0, w - 2), y = Mathf.Clamp(Mathf.FloorToInt(fy), 0, h - 2);
            float ax = Mathf.Clamp01(fx - x), ay = Mathf.Clamp01(fy - y);
            float sum = 0f, sw = 0f;
            for (int j = 0; j <= 1; j++)
                for (int i = 0; i <= 1; i++)
                {
                    float z = m[(y + j) * w + x + i];
                    if (z < -1e8f) continue;
                    float g = (i == 0 ? 1f - ax : ax) * (j == 0 ? 1f - ay : ay) + 1e-4f;
                    sum += z * g; sw += g;
                }
            return sw > 0f ? sum / sw : -1e9f;
        }

        /// <summary>outer: 1 = nothing near reaches further out this way. proud: 1 = it also stands above its surroundings.</summary>
        public void Contact(in Vector3 p, in Vector3 n, out float outer, out float proud)
        {
            outer = 0f; proud = 0f;
            for (int d = 0; d < 5; d++)
            {
                int a = DirAxis[d]; float sg = DirSign[d];
                float facing = Mathf.Clamp01((Axis(n, a) * sg - 0.15f) / 0.55f);
                if (facing <= 0f) continue;
                Plane(p - _cLo, a, out float u, out float v);
                float depth = Axis(p, a) * sg;
                float far = Read(_outer[d], _cw[d], _ch[d], u, v), mean = Read(_around[d], _cw[d], _ch[d], u, v);
                if (far < -1e8f) continue;
                float o = facing * Mathf.Clamp01(1f - (far - depth - 0.0015f) / 0.006f);
                // the sides and the underside are touched more than the top, the muzzle end least
                o *= d == 3 ? 0.8f : d == 4 ? 0.7f : 1f;
                if (o > outer) outer = o;
                float pr = o * Mathf.Clamp01((depth - mean - 0.001f) / 0.007f);
                if (pr > proud) proud = pr;
            }
        }

        // ------------------------------------------------------------------ closed-off surroundings

        internal sealed class Bvh
        {
            private readonly float[] _lo, _hi; private readonly int[] _left, _count; private int _nodes;
            private readonly int[] _order; private readonly Vector3[] _v0, _e1, _e2, _c;

            public Bvh(Tri[] tris)
            {
                var list = new List<int>();
                for (int i = 0; i < tris.Length; i++) if (tris[i].ok) list.Add(i);
                _order = list.ToArray();
                int n = _order.Length;
                _v0 = new Vector3[tris.Length]; _e1 = new Vector3[tris.Length]; _e2 = new Vector3[tris.Length]; _c = new Vector3[tris.Length];
                foreach (int i in _order) { _v0[i] = tris[i].p0; _e1[i] = tris[i].E1; _e2[i] = tris[i].E2; _c[i] = tris[i].p0 + (tris[i].E1 + tris[i].E2) / 3f; }
                _lo = new float[n * 6 + 6]; _hi = new float[n * 6 + 6]; _left = new int[n * 2 + 2]; _count = new int[n * 2 + 2];
                if (n > 0) Build(0, n);
            }

            private int Build(int a, int b)
            {
                int node = _nodes++;
                Vector3 lo = Vector3.one * 1e9f, hi = Vector3.one * -1e9f, clo = lo, chi = hi;
                for (int i = a; i < b; i++)
                {
                    int t = _order[i];
                    Vector3 p0 = _v0[t], p1 = p0 + _e1[t], p2 = p0 + _e2[t];
                    lo = Vector3.Min(lo, Vector3.Min(p0, Vector3.Min(p1, p2))); hi = Vector3.Max(hi, Vector3.Max(p0, Vector3.Max(p1, p2)));
                    clo = Vector3.Min(clo, _c[t]); chi = Vector3.Max(chi, _c[t]);
                }
                _lo[node * 3] = lo.x; _lo[node * 3 + 1] = lo.y; _lo[node * 3 + 2] = lo.z;
                _hi[node * 3] = hi.x; _hi[node * 3 + 1] = hi.y; _hi[node * 3 + 2] = hi.z;
                if (b - a <= 4) { _left[node] = a; _count[node] = b - a; return node; }
                Vector3 ext = chi - clo;
                int axis = ext.x > ext.y ? (ext.x > ext.z ? 0 : 2) : (ext.y > ext.z ? 1 : 2);
                var keys = new float[b - a];
                var seg = new int[b - a];
                for (int i = a; i < b; i++) { keys[i - a] = _c[_order[i]][axis]; seg[i - a] = _order[i]; }
                Array.Sort(keys, seg);
                Array.Copy(seg, 0, _order, a, b - a);
                int mid = (a + b) / 2;
                _count[node] = 0;
                Build(a, mid);                    // left child is node + 1
                _left[node] = Build(mid, b);      // right child
                return node;
            }

            /// <summary>Distance to the first triangle the ray meets, either side, or tMax.</summary>
            public float Trace(in Vector3 o, in Vector3 d, float tMax, int[] stack)
            {
                if (_nodes == 0) return tMax;
                float ix = 1f / (Mathf.Abs(d.x) < 1e-9f ? 1e-9f : d.x), iy = 1f / (Mathf.Abs(d.y) < 1e-9f ? 1e-9f : d.y), iz = 1f / (Mathf.Abs(d.z) < 1e-9f ? 1e-9f : d.z);
                int sp = 0; stack[sp++] = 0;
                float best = tMax;
                while (sp > 0)
                {
                    int node = stack[--sp];
                    float t0 = (_lo[node * 3] - o.x) * ix, t1 = (_hi[node * 3] - o.x) * ix;
                    float lo = t0 < t1 ? t0 : t1, hi = t0 < t1 ? t1 : t0;
                    t0 = (_lo[node * 3 + 1] - o.y) * iy; t1 = (_hi[node * 3 + 1] - o.y) * iy;
                    float a = t0 < t1 ? t0 : t1, b = t0 < t1 ? t1 : t0;
                    if (a > lo) lo = a; if (b < hi) hi = b;
                    t0 = (_lo[node * 3 + 2] - o.z) * iz; t1 = (_hi[node * 3 + 2] - o.z) * iz;
                    a = t0 < t1 ? t0 : t1; b = t0 < t1 ? t1 : t0;
                    if (a > lo) lo = a; if (b < hi) hi = b;
                    if (hi < 0f || lo > hi || lo > best) continue;
                    int cnt = _count[node];
                    if (cnt == 0) { stack[sp++] = _left[node]; stack[sp++] = node + 1; continue; }
                    for (int i = _left[node]; i < _left[node] + cnt; i++)
                    {
                        int t = _order[i];
                        Vector3 e1 = _e1[t], e2 = _e2[t];
                        float px = d.y * e2.z - d.z * e2.y, py = d.z * e2.x - d.x * e2.z, pz = d.x * e2.y - d.y * e2.x;
                        float det = e1.x * px + e1.y * py + e1.z * pz;
                        if (det > -1e-14f && det < 1e-14f) continue;
                        float inv = 1f / det;
                        Vector3 v0 = _v0[t];
                        float sx = o.x - v0.x, sy = o.y - v0.y, sz = o.z - v0.z;
                        float u = (sx * px + sy * py + sz * pz) * inv;
                        if (u < 0f || u > 1f) continue;
                        float qx = sy * e1.z - sz * e1.y, qy = sz * e1.x - sx * e1.z, qz = sx * e1.y - sy * e1.x;
                        float v = (d.x * qx + d.y * qy + d.z * qz) * inv;
                        if (v < 0f || u + v > 1f) continue;
                        float tt = (e2.x * qx + e2.y * qy + e2.z * qz) * inv;
                        if (tt > 1e-6f && tt < best) best = tt;
                    }
                }
                return best;
            }
        }

        public const float NearRange = 0.012f, FarRange = 0.09f;

        /// <summary>Rays from every texel of a smaller map: how closed-off the place is, near and far.</summary>
        public void BuildOcclusion(int size, int rays)
        {
            _bvh = new Bvh(tris);
            aoR = size;
            _aoId = Raster(tris, aoR, 6, out _);
            aoNear = new float[aoR * aoR]; aoFar = new float[aoR * aoR];
            var dirs = new Vector3[rays];
            for (int k = 0; k < rays; k++)
            {
                // cosine weighted, evenly spread
                float u = (k + 0.5f) / rays, v = (k * 0.61803399f) % 1f;
                float r = Mathf.Sqrt(u), phi = 6.2831853f * v;
                dirs[k] = new Vector3(r * Mathf.Cos(phi), r * Mathf.Sin(phi), Mathf.Sqrt(1f - u));
            }
            Parallel.For(0, aoR, () => new int[96], (y, state, stack) =>
            {
                for (int x = 0; x < aoR; x++)
                {
                    int t = _aoId[y * aoR + x];
                    if (t < 0) continue;
                    At(t, (x + 0.5f) / aoR, (y + 0.5f) / aoR, out Point q);
                    Vector3 n = q.ng;
                    Vector3 tx = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, ty = Vector3.Cross(n, tx);
                    float turn = LR2SurfNoise.Hash01(x, y, 7, 11u) * 6.2831853f, cs = Mathf.Cos(turn), sn = Mathf.Sin(turn);
                    Vector3 o = q.p + n * 4e-5f;
                    float near = 0f, far = 0f;
                    for (int k = 0; k < dirs.Length; k++)
                    {
                        float dx = dirs[k].x * cs - dirs[k].y * sn, dy = dirs[k].x * sn + dirs[k].y * cs;
                        Vector3 d = tx * dx + ty * dy + n * dirs[k].z;
                        float hit = _bvh.Trace(o, d, FarRange, stack);
                        if (hit < NearRange) near += 1f - hit / NearRange;
                        if (hit < FarRange) { float f = 1f - hit / FarRange; far += f; }
                    }
                    aoNear[y * aoR + x] = near / dirs.Length;
                    aoFar[y * aoR + x] = far / dirs.Length;
                }
                return stack;
            }, _ => { });
            Soften(aoNear); Soften(aoFar);
        }

        private void Soften(float[] map)
        {
            var src = (float[])map.Clone();
            Parallel.For(0, aoR, y =>
            {
                for (int x = 0; x < aoR; x++)
                {
                    int i = y * aoR + x;
                    if (_aoId[i] < 0) continue;
                    float sum = 0f, w = 0f;
                    for (int j = -1; j <= 1; j++)
                        for (int k = -1; k <= 1; k++)
                        {
                            int xx = x + k, yy = y + j;
                            if (xx < 0 || yy < 0 || xx >= aoR || yy >= aoR || _aoId[yy * aoR + xx] < 0) continue;
                            float g = (k == 0 ? 2f : 1f) * (j == 0 ? 2f : 1f);
                            sum += src[yy * aoR + xx] * g; w += g;
                        }
                    map[i] = sum / w;
                }
            });
        }

        public void Occlusion(float u, float v, out float near, out float far)
        {
            float fx = u * aoR - 0.5f, fy = v * aoR - 0.5f;
            int x = Mathf.Clamp((int)fx, 0, aoR - 2), y = Mathf.Clamp((int)fy, 0, aoR - 2);
            float ax = Mathf.Clamp01(fx - x), ay = Mathf.Clamp01(fy - y);
            float wSum = 0f; near = 0f; far = 0f;
            for (int j = 0; j <= 1; j++)
                for (int i = 0; i <= 1; i++)
                {
                    int k = (y + j) * aoR + x + i;
                    if (_aoId[k] < 0) continue;
                    float w = (i == 0 ? 1f - ax : ax) * (j == 0 ? 1f - ay : ay) + 1e-4f;
                    near += aoNear[k] * w; far += aoFar[k] * w; wSum += w;
                }
            if (wSum > 0f) { near /= wSum; far /= wSum; }
        }
    }
}
#endif
