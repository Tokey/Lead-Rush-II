using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>What the rubble is made of. One material each (Resources/LR2/Site), all mapped in the world, so no picture coordinates are needed.</summary>
    public enum LR2SiteMat { Dirt, Concrete, Sooty, Brick, Mortar, Coat, Steel, Skin, Char, Ash, Rubber, Count }

    /// <summary>
    /// 12-23: draws the rubble of <see cref="LR2BlastSiteShape"/> as numbers, in five levels of detail. No scene and no Unity objects: it runs on a
    /// worker thread while the map loads (<see cref="LR2BlastSite"/> makes the meshes) and in the offline pictures. Every random number comes
    /// from the seed of the piece and a place in it, never from an order, so all levels show the same thing.
    /// </summary>
    public sealed class LR2BlastSiteMesh
    {
        public const int Levels = 5;
        /// <summary>From these distances on the next level is drawn (metres to the middle of a cell). One output pixel is then 3, 6, 13 and 27 mm.</summary>
        public static readonly float[] From = { 0f, 8f, 16f, 32f, 64f };

        public sealed class Part
        {
            public readonly List<Vector3> P = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<int>[] I = { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };
        }

        /// <summary>Cells: the four corners between the ways, and the ground of the middle.</summary>
        public const int Cells = 5;
        public readonly Part[,] Parts = new Part[Cells, (int)LR2SiteMat.Count];
        /// <summary>Faces that glow: a skin a little over the broken pieces near a fire. x, y, z and how hot (w).</summary>
        public readonly List<Vector4> GlowAt = new List<Vector4>();
        public readonly List<Vector3> GlowN = new List<Vector3>();
        public readonly List<int> GlowI = new List<int>();

        private readonly LR2BlastSiteShape _s;
        private int _cell, _l, _seed;
        private LR2SiteMat _mat;
        private Vector3 _o;
        private Quaternion _q = Quaternion.identity;
        private float _hot;

        private LR2BlastSiteMesh(LR2BlastSiteShape s) => _s = s;

        public static LR2BlastSiteMesh Draw(LR2BlastSiteShape shape)
        {
            var m = new LR2BlastSiteMesh(shape);
            for (int l = 0; l < Levels; l++)
            {
                m._l = l;
                m.GroundLayer();
                foreach (var p in shape.Pieces) m.One(p);
                m.Loose();
                m.Heaps();
            }
            return m;
        }

        public long Triangles(int level)
        {
            long n = 0;
            foreach (var p in Parts) if (p != null) n += p.I[level].Count / 3;
            return n;
        }

        // ------------------------------------------------------------------------------------------------ tools

        private static float Hash(int x, int y, int z)
        {
            uint q = unchecked((uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791));
            q = unchecked((q ^ (q >> 13)) * 1274126177u);
            q ^= q >> 16;
            q = unchecked(q * 2246822519u);
            q ^= q >> 13;
            return (q & 0xffffff) / 16777215f;
        }
        private float H(int a, int b = 0) => Hash(_seed, a, b);
        private float R(float a, float b, int i, int k = 0) => a + (b - a) * H(i, k);

        internal static float Noise(float x, float y, float z)
        {
            int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y), k = Mathf.FloorToInt(z);
            float a = x - i, b = y - j, c = z - k;
            a = a * a * (3f - 2f * a); b = b * b * (3f - 2f * b); c = c * c * (3f - 2f * c);
            float L(float p, float q, float t) => p + (q - p) * t;
            return L(L(L(Hash(i, j, k), Hash(i + 1, j, k), a), L(Hash(i, j + 1, k), Hash(i + 1, j + 1, k), a), b),
                     L(L(Hash(i, j, k + 1), Hash(i + 1, j, k + 1), a), L(Hash(i, j + 1, k + 1), Hash(i + 1, j + 1, k + 1), a), b), c);
        }
        private float Noise(Vector3 p, float f, float off) => Noise(p.x * f + off + _seed % 97, p.y * f + off * 1.7f, p.z * f + _seed % 89);

        private int By(int a, int b, int c, int d, int e) => _l == 0 ? a : _l == 1 ? b : _l == 2 ? c : _l == 3 ? d : e;

        private Part Now => Parts[_cell, (int)_mat] ?? (Parts[_cell, (int)_mat] = new Part());

        private int V(Vector3 p, Vector3 n)
        {
            var w = Now;
            w.P.Add(_o + _q * p);
            w.N.Add(_q * n);
            return w.P.Count - 1;
        }

        private void Tri(int a, int b, int c)
        {
            var w = Now;
            Vector3 x = Vector3.Cross(w.P[b] - w.P[a], w.P[c] - w.P[a]);
            if (x.sqrMagnitude < 1e-14f) return;
            var i = w.I[_l];
            if (Vector3.Dot(x, w.N[a] + w.N[b] + w.N[c]) >= 0f) { i.Add(a); i.Add(b); i.Add(c); }
            else { i.Add(a); i.Add(c); i.Add(b); }
        }

        /// <summary>A flat triangle that looks away from <paramref name="inside"/>.</summary>
        private void Flat(Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-14f) return;
            n = n.normalized;
            if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0f) n = -n;
            Tri(V(a, n), V(b, n), V(c, n));
            if (_l == 0 && _hot > 0f) Glow(a, b, c, n);
        }

        private void Flat(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside)
        {
            Vector3 n = Vector3.Cross(c - a, d - b);
            if (n.sqrMagnitude < 1e-14f) return;
            n = n.normalized;
            if (Vector3.Dot(n, (a + b + c + d) * 0.25f - inside) < 0f) n = -n;
            int i = V(a, n), j = V(b, n), k = V(c, n), m = V(d, n);
            Tri(i, j, k);
            Tri(i, k, m);
            if (_l == 0 && _hot > 0f) { Glow(a, b, c, n); Glow(a, c, d, n); }
        }

        /// <summary>A flat triangle that looks to the side from which a, b, c run clockwise (the other way round with <paramref name="flip"/>).</summary>
        private void Side(Vector3 a, Vector3 b, Vector3 c, bool flip)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-14f) return;
            n = flip ? -n.normalized : n.normalized;
            Tri(V(a, n), V(b, n), V(c, n));
            if (_l == 0 && _hot > 0f) Glow(a, b, c, n);
        }

        private void Glow(Vector3 a, Vector3 b, Vector3 c, Vector3 n)
        {
            Vector3 mid = _o + _q * ((a + b + c) / 3f), way = _q * n;
            float near = 0f;
            foreach (var f in _s.Fires)
            {
                float d = (mid - f.position - Vector3.up * 0.15f).magnitude, reach = 0.45f + 0.45f * f.width;
                near = Mathf.Max(near, 1f - d / reach);
            }
            if (near < 0.05f || GlowI.Count > 9000) return;
            int i = GlowAt.Count;
            foreach (var p in new[] { a, b, c })
            {
                Vector3 w = _o + _q * p + way * 0.0025f;
                GlowAt.Add(new Vector4(w.x, w.y, w.z, near * _hot));
                GlowN.Add(way);
            }
            Vector3 x = Vector3.Cross((Vector3)GlowAt[i + 1] - (Vector3)GlowAt[i], (Vector3)GlowAt[i + 2] - (Vector3)GlowAt[i]);
            bool keep = Vector3.Dot(x, way) >= 0f;
            GlowI.Add(i); GlowI.Add(keep ? i + 1 : i + 2); GlowI.Add(keep ? i + 2 : i + 1);
        }

        /// <summary>A lump: a box whose faces are broken (0) or as they were cast (bits 1 -x, 2 +x, 4 -y, 8 +y, 16 -z, 32 +z).</summary>
        private void Lump(Vector3 size, int n, float rough, int cast)
        {
            Vector3 h = size * 0.5f;
            float least = Mathf.Min(size.x, Mathf.Min(size.y, size.z)), deep = rough * least;
            Vector3 Out(Vector3 p)
            {
                // corners and edges are gone the most
                Vector3 k = new Vector3(Mathf.Abs(p.x) / h.x, Mathf.Abs(p.y) / h.y, Mathf.Abs(p.z) / h.z);
                float edge = Mathf.Max(0f, k.x + k.y + k.z - 1.55f);
                float a = Noise(p, 2.1f / least, 3f), b = Noise(p, 5.3f / least, 11f);
                float take = Mathf.Min(deep * (0.7f * a + 0.3f * b) + deep * 1.35f * edge * edge * (0.35f + a), 0.23f * least);
                Vector3 r = p;
                float T(float v, float hh, int lo, int hi) { float s = Mathf.Abs(v) / hh; if (s < 0.985f) return v * (1f - 0.35f * take / hh * s); bool flat = (cast & (v < 0f ? lo : hi)) != 0; return Mathf.Sign(v) * (hh - (flat ? 0.12f * take * edge * 2f : take)); }
                r.x = T(p.x, h.x, 1, 2); r.y = T(p.y, h.y, 4, 8); r.z = T(p.z, h.z, 16, 32);
                return r;
            }
            for (int ax = 0; ax < 3; ax++)
                for (int side = -1; side <= 1; side += 2)
                {
                    // the same count on both sides of an edge, or gaps open: so one count for the whole lump
                    int u = (ax + 1) % 3, v = (ax + 2) % 3, nu = n, nv = n;
                    var at = new Vector3[(nu + 1) * (nv + 1)];
                    for (int j = 0; j <= nv; j++)
                        for (int i = 0; i <= nu; i++)
                        {
                            Vector3 p = Vector3.zero;
                            p[ax] = side * h[ax];
                            p[u] = (2f * i / nu - 1f) * h[u];
                            p[v] = (2f * j / nv - 1f) * h[v];
                            at[j * (nu + 1) + i] = Out(p);
                        }
                    for (int j = 0; j < nv; j++)
                        for (int i = 0; i < nu; i++)
                        {
                            int o = j * (nu + 1) + i;
                            bool flip = side < 0;
                            if (((i + j) & 1) == 0) { Side(at[o], at[o + 1], at[o + nu + 2], flip); Side(at[o], at[o + nu + 2], at[o + nu + 1], flip); }
                            else { Side(at[o], at[o + 1], at[o + nu + 1], flip); Side(at[o + 1], at[o + nu + 2], at[o + nu + 1], flip); }
                        }
                }
        }

        /// <summary>A round bar along a path.</summary>
        private void Tube(Vector3[] path, float radius, int sides, bool caps = true)
        {
            if (sides < 3) return;
            Vector3 t0 = (path[1] - path[0]).normalized, x = Vector3.Cross(t0, Mathf.Abs(t0.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var last = new int[sides + 1];
            for (int i = 0; i < path.Length; i++)
            {
                Vector3 t = (path[Mathf.Min(i + 1, path.Length - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                x = (x - t * Vector3.Dot(x, t)).normalized;
                Vector3 y = Vector3.Cross(t, x);
                var now = new int[sides + 1];
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * Mathf.PI * 2f / sides;
                    Vector3 n = x * Mathf.Cos(a) + y * Mathf.Sin(a);
                    now[k] = V(path[i] + n * radius, n);
                    if (i > 0 && k > 0) { Tri(last[k - 1], last[k], now[k]); Tri(last[k - 1], now[k], now[k - 1]); }
                }
                last = now;
                if (caps && (i == 0 || i == path.Length - 1) && (_l < 3 || radius > 0.04f))
                {
                    Vector3 n = i == 0 ? -t : t;
                    int c = V(path[i], n);
                    for (int k = 0; k < sides; k++)
                    {
                        float a = k * Mathf.PI * 2f / sides, b = (k + 1) * Mathf.PI * 2f / sides;
                        Tri(c, V(path[i] + (x * Mathf.Cos(a) + y * Mathf.Sin(a)) * radius, n), V(path[i] + (x * Mathf.Cos(b) + y * Mathf.Sin(b)) * radius, n));
                    }
                }
            }
        }

        private void Bar(Vector3 a, Vector3 b, float radius, int sides) => Tube(new[] { a, b }, radius, sides);

        private delegate Vector3 Surface(float u, float v);

        /// <summary>A plate of some thickness over a grid; u and v run from 0 to 1. Both faces and the rims.</summary>
        private void Plate(Surface f, int nu, int nv, float thick, bool closedU = false, LR2SiteMat? inner = null, float changeAt = -1f, LR2SiteMat? after = null)
        {
            // a rim that would be thinner than a pixel is left out: then both faces lie on each other, or one could look through the gap
            bool rims = thick * 1000f >= By(1, 3, 6, 13, 27);
            if (!rims) thick = 0f;
            var at = new Vector3[(nu + 1) * (nv + 1)];
            var no = new Vector3[at.Length];
            for (int j = 0; j <= nv; j++)
                for (int i = 0; i <= nu; i++) at[j * (nu + 1) + i] = f(i / (float)nu, j / (float)nv);
            for (int j = 0; j <= nv; j++)
                for (int i = 0; i <= nu; i++)
                {
                    int i0 = i > 0 ? i - 1 : closedU ? nu - 1 : 0, i1 = i < nu ? i + 1 : closedU ? 1 : nu, j0 = Mathf.Max(0, j - 1), j1 = Mathf.Min(nv, j + 1);
                    Vector3 du = at[j * (nu + 1) + i1] - at[j * (nu + 1) + i0], dv = at[j1 * (nu + 1) + i] - at[j0 * (nu + 1) + i];
                    no[j * (nu + 1) + i] = Vector3.Cross(dv, du).normalized;
                }
            var own = _mat;
            for (int side = 0; side < 2; side++)
            {
                float s = side == 0 ? 0.5f : -0.5f;
                for (int j = 0; j < nv; j++)
                {
                    _mat = side == 1 && inner.HasValue ? inner.Value : after.HasValue && (j + 0.5f) / nv > changeAt ? after.Value : own;
                    for (int i = 0; i < nu; i++)
                    {
                        int a = j * (nu + 1) + i, b = a + 1, c = a + nu + 2, d = a + nu + 1;
                        int va = V(at[a] + no[a] * (thick * s), no[a] * (2f * s)), vb = V(at[b] + no[b] * (thick * s), no[b] * (2f * s)), vc = V(at[c] + no[c] * (thick * s), no[c] * (2f * s)), vd = V(at[d] + no[d] * (thick * s), no[d] * (2f * s));
                        Tri(va, vb, vc);
                        Tri(va, vc, vd);
                    }
                }
            }
            _mat = own;
            if (!rims) return;
            void Rim(int a, int b, Vector3 inside) => Flat(at[a] + no[a] * (thick * 0.5f), at[b] + no[b] * (thick * 0.5f), at[b] - no[b] * (thick * 0.5f), at[a] - no[a] * (thick * 0.5f), inside);
            for (int i = 0; i < nu; i++)
            {
                Rim(i, i + 1, at[Mathf.Min(1, nv) * (nu + 1) + i]);
                Rim(nv * (nu + 1) + i, nv * (nu + 1) + i + 1, at[Mathf.Max(0, nv - 1) * (nu + 1) + i]);
            }
            if (closedU) return;
            for (int j = 0; j < nv; j++)
            {
                Rim(j * (nu + 1), (j + 1) * (nu + 1), at[j * (nu + 1) + 1]);
                Rim(j * (nu + 1) + nu, (j + 1) * (nu + 1) + nu, at[j * (nu + 1) + nu - 1]);
            }
        }

        /// <summary>A box; at the first levels with a cut edge.</summary>
        private void Block(Vector3 c, Vector3 size, Quaternion q, float cut)
        {
            Vector3 h = size * 0.5f;
            bool bevel = cut > 0f && (_l == 0 || _l == 1 && cut >= 0.01f);
            float b = bevel ? Mathf.Min(cut, 0.3f * Mathf.Min(size.x, Mathf.Min(size.y, size.z))) : 0f;
            for (int ax = 0; ax < 3; ax++)
                for (int s = -1; s <= 1; s += 2)
                {
                    int u = (ax + 1) % 3, v = (ax + 2) % 3;
                    Vector3 P(float x, float y, float d) { Vector3 p = Vector3.zero; p[ax] = s * (h[ax] - d); p[u] = x * (h[u] - b + d); p[v] = y * (h[v] - b + d); return c + q * p; }
                    Flat(P(-1, -1, 0f), P(1, -1, 0f), P(1, 1, 0f), P(-1, 1, 0f), c);
                }
            if (!bevel) return;
            for (int ax = 0; ax < 3; ax++)
            {
                int u = (ax + 1) % 3, v = (ax + 2) % 3;
                for (int s = -1; s <= 1; s += 2)
                    for (int t = -1; t <= 1; t += 2)
                    {
                        Vector3 P(float along, bool first) { Vector3 p = Vector3.zero; p[ax] = along * (h[ax] - b); p[u] = s * (h[u] - (first ? 0f : b)); p[v] = t * (h[v] - (first ? b : 0f)); return c + q * p; }
                        Flat(P(-1, true), P(1, true), P(1, false), P(-1, false), c);
                    }
            }
            for (int i = 0; i < 8; i++)
            {
                Vector3 s = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                Vector3 P(int full) { Vector3 p = Vector3.zero; for (int k = 0; k < 3; k++) p[k] = s[k] * (h[k] - (k == full ? 0f : b)); return c + q * p; }
                Flat(P(0), P(1), P(2), c);
            }
        }

        private static Quaternion Turn(Vector3 axis, float degrees)
        {
            float a = degrees * Mathf.Deg2Rad * 0.5f, s = Mathf.Sin(a);
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, Mathf.Cos(a));
        }

        private int CellOf(Vector3 p)
        {
            if (new Vector2(p.x, p.z).magnitude < _s.Radius * 0.45f) return 4;
            float a = Mathf.Atan2(p.z, p.x) * Mathf.Rad2Deg + _s.Yaw;
            return Mathf.FloorToInt(Mathf.Repeat(a, 360f) / 90f) & 3;
        }

        // ------------------------------------------------------------------------------------------------ pieces

        private void One(in LR2BlastSiteShape.Piece p)
        {
            _seed = p.seed;
            _o = p.position;
            _q = p.rotation;
            _cell = CellOf(p.position);
            _hot = p.heavyBurnt ? 1f : 0.6f;
            float big = Mathf.Max(p.size.x, Mathf.Max(p.size.y, p.size.z));
            if (big < 0.35f && _l == 4 || big < 0.2f && _l == 3) return;
            switch (p.kind)
            {
                case LR2BlastKind.Slab: SlabPiece(p.size); break;
                case LR2BlastKind.WallPiece: WallPiece(p.size); break;
                case LR2BlastKind.BrickClump: Clump(p.size); break;
                case LR2BlastKind.Block:
                    _mat = p.heavyBurnt ? LR2SiteMat.Sooty : LR2SiteMat.Concrete;
                    Lump(p.size, big > 0.5f ? By(8, 5, 3, 2, 1) : By(5, 3, 2, 1, 1), 0.30f, big > 0.5f ? 8 | 1 : 0);
                    if (big > 0.5f) Rebar(p.size, 4, 0.75f);
                    break;
                case LR2BlastKind.Beam: BeamPiece(p.size); break;
                case LR2BlastKind.Sheet: SheetPiece(p.size); break;
                case LR2BlastKind.MissileTail: Tail(p.size); break;
                case LR2BlastKind.MissileBody: Body(p.size); break;
                case LR2BlastKind.MissileMotor: Motor(p.size); break;
                case LR2BlastKind.Tyre: Tyre(p.size); break;
                case LR2BlastKind.BurntFrame: Frame(p.size); break;
            }
            _hot = 0f;
        }

        /// <summary>A floor slab: cast above and below, torn all round, with a crack across it and bars that stick out.</summary>
        private void SlabPiece(Vector3 size)
        {
            bool sooty = H(1) < 0.4f;
            _mat = sooty ? LR2SiteMat.Sooty : LR2SiteMat.Concrete;
            int round = By(52, 32, 20, 12, 8), rings = By(2, 1, 1, 1, 1), rows = By(4, 2, 1, 1, 1);
            float hy = size.y * 0.5f, fold = R(0.02f, 0.07f, 2), fx = R(-0.2f, 0.2f, 3) * size.x;
            // the outline: a rectangle with bites
            Vector3 Edge(float t, float row)
            {
                t = Mathf.Repeat(t, 1f);
                float a = t * Mathf.PI * 2f, c = Mathf.Cos(a), s = Mathf.Sin(a), k = 1f / Mathf.Max(Mathf.Abs(c), Mathf.Abs(s));
                float x = c * k * 0.5f * size.x, z = s * k * 0.5f * size.z;
                float n = Noise(c * 2.3f + 5f + _seed % 31, s * 2.3f, 1f), fine = Noise(c * 9f + _seed % 17, s * 9f, 4f + row * 1.3f), bite = Mathf.Clamp01((Noise(c * 3.7f, s * 3.7f + _seed % 13, 7f) - 0.62f) * 4f);
                float inward = 1f - 0.10f * n - 0.05f * fine - 0.16f * bite - 0.05f * Mathf.Sin(Mathf.PI * row) * (fine - 0.3f);
                return new Vector3(x * inward, 0f, z * inward);
            }
            float Fold(float x) => -fold * Mathf.Abs(x - fx) / size.x * 2f + fold * 0.6f;
            for (int face = -1; face <= 1; face += 2)
            {
                Vector3 n = new Vector3(0f, face, 0f), inside = Vector3.zero;
                for (int r = 0; r < rings; r++)
                    for (int i = 0; i < round; i++)
                    {
                        float a0 = i / (float)round, a1 = (i + 1f) / round, k0 = r / (float)rings, k1 = (r + 1f) / rings;
                        Vector3 At(float a, float k) { Vector3 e = Edge(a, 0f) * k; e.y = face * hy + Fold(e.x) + (k > 0.99f ? 0f : face * -0.004f); return e; }
                        Vector3 p0 = At(a0, k0), p1 = At(a1, k0), p2 = At(a1, k1), p3 = At(a0, k1);
                        if (r == 0) Flat(p0, p2, p3, new Vector3(p0.x, -face * 9f, p0.z));
                        else Flat(p0, p1, p2, p3, new Vector3(p0.x, -face * 9f, p0.z));
                    }
            }
            _mat = sooty ? LR2SiteMat.Sooty : LR2SiteMat.Concrete;
            for (int i = 0; i < round; i++)
                for (int r = 0; r < rows; r++)
                {
                    Vector3 At(int k, int row)
                    {
                        float v = row / (float)rows;
                        Vector3 e = Edge(k / (float)round, row == 0 || row == rows ? 0f : v);
                        if (row > 0 && row < rows) e *= 1f + 0.05f * (H(k % round, row) - 0.3f);
                        e.y = Mathf.Lerp(-hy, hy, v) + Fold(e.x);
                        return e;
                    }
                    Vector3 p0 = At(i, r), p1 = At(i + 1, r), p2 = At(i + 1, r + 1), p3 = At(i, r + 1);
                    Side(p0, p1, p2, true);
                    Side(p0, p2, p3, true);
                }
            Rebar(size, Mathf.RoundToInt(size.z / 0.17f), 1f);
        }

        /// <summary>Bars of 12 mm out of the broken sides, bent by the blast.</summary>
        private void Rebar(Vector3 size, int count, float much)
        {
            if (_l > 3) return;
            var own = _mat;
            float hot = _hot;
            _hot = 0f;
            _mat = LR2SiteMat.Steel;
            int sides = By(5, 4, 3, 3, 0), steps = By(6, 4, 3, 2, 1);
            for (int i = 0; i < count; i++)
                for (int end = -1; end <= 1; end += 2)
                {
                    int id = i * 4 + end + 1;
                    if (H(id, 21) > 0.62f * much) continue;
                    float z = ((i + 0.5f) / count - 0.5f) * size.z * 0.84f, len = Mathf.Lerp(0.10f, 0.55f, H(id, 22) * H(id, 22)) * much, up = R(-1.1f, 0.8f, id, 23), side = R(-0.8f, 0.8f, id, 24);
                    var path = new Vector3[steps + 1];
                    Vector3 at = new Vector3(end * size.x * 0.36f, R(-0.2f, 0.2f, id, 25) * size.y, z), dir = new Vector3(end, 0f, 0f);
                    float all = size.x * 0.12f + len;
                    for (int k = 0; k <= steps; k++)
                    {
                        path[k] = at;
                        float u = k / (float)steps, past = Mathf.Clamp01(u * 1.5f - 0.4f);
                        dir = (dir + new Vector3(0f, up, side) * (past * 1.7f / steps)).normalized;
                        at += dir * (all / steps);
                    }
                    Tube(path, 0.0065f, sides);
                }
            _mat = own;
            _hot = hot;
        }

        private const float Course = 0.077f, BrickLong = 0.215f, BrickHigh = 0.065f;

        /// <summary>What stands of a brick wall: every brick of its faces close by, whole courses further off, plaster on part of one side.</summary>
        private void WallPiece(Vector3 size)
        {
            int courses = Mathf.Max(3, Mathf.FloorToInt(size.y / Course));
            float hy = size.y * 0.5f, hz = size.z * 0.5f, hx = size.x * 0.5f, unit = BrickLong + 0.012f;
            // how far a course goes to the left and to the right, in steps of half bricks
            void Ends(int c, out float lo, out float hi)
            {
                float v = c / (float)courses, top = Mathf.Clamp01((v - 0.55f) / 0.45f), half = unit * 0.5f;
                float a = Noise(c * 0.33f, _seed % 41, 0.5f), b = Noise(c * 0.33f, _seed % 37, 9.5f);
                bool left = H(5) < 0.5f;
                lo = -hx + (0.22f * a * a + (left ? 0.62f : 0.18f) * top * (0.6f + 0.8f * a)) * size.x;
                hi = hx - (0.22f * b * b + (left ? 0.18f : 0.62f) * top * (0.6f + 0.8f * b)) * size.x;
                float shift = (c & 1) * half;
                lo = Mathf.Ceil((lo - shift) / half) * half + shift;
                hi = Mathf.Floor((hi - shift) / half) * half + shift;
                if (hi < lo + unit) hi = lo + unit;
            }
            // single bricks up to 32 m: a brick is still 35 pixels long at 16 m, and a wall that lost its pattern there would be seen to change
            if (_l <= 2)
            {
                // the mortar body, a little behind the bricks
                for (int c = 0; c < courses; c++)
                {
                    Ends(c, out float lo, out float hi);
                    float y0 = -hy + c * Course, y1 = y0 + Course;
                    _mat = LR2SiteMat.Mortar;
                    float inset = 0.007f;
                    Vector3 mid = new Vector3((lo + hi) * 0.5f, (y0 + y1) * 0.5f, 0f);
                    float hot = _hot; _hot = 0f;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float z = s * (hz - inset);
                        Flat(new Vector3(lo + 0.012f, y0, z), new Vector3(hi - 0.012f, y0, z), new Vector3(hi - 0.012f, y1, z), new Vector3(lo + 0.012f, y1, z), mid);
                        float x = s < 0 ? lo + 0.012f : hi - 0.012f;
                        Flat(new Vector3(x, y0, -hz + inset), new Vector3(x, y0, hz - inset), new Vector3(x, y1, hz - inset), new Vector3(x, y1, -hz + inset), mid);
                    }
                    Flat(new Vector3(lo + 0.012f, y1, -hz + inset), new Vector3(hi - 0.012f, y1, -hz + inset), new Vector3(hi - 0.012f, y1, hz - inset), new Vector3(lo + 0.012f, y1, hz - inset), mid);
                    _hot = hot;
                    _mat = LR2SiteMat.Brick;
                    Ends(Mathf.Min(courses - 1, c + 1), out float nl, out float nh);
                    if (c == courses - 1) nl = nh = 0f;
                    for (int s = -1; s <= 1; s += 2)
                        for (float x = lo; x < hi - 0.02f; x += unit)
                        {
                            float len = Mathf.Min(unit, hi - x) - 0.012f;
                            int id = c * 64 + Mathf.RoundToInt((x + 4f) / unit * 2f) * 2 + (s + 1) / 2;
                            bool end = x < lo + 0.01f || x + unit > hi - 0.02f, open = x < nl - 0.02f || x + len > nh + 0.02f;
                            if ((end || open) && H(id, 31) < 0.16f) continue;       // knocked out
                            Vector3 at = new Vector3(x + 0.006f + len * 0.5f, y0 + 0.006f + BrickHigh * 0.5f, s * (hz - 0.051f + (end ? R(-0.008f, 0.012f, id, 32) : R(-0.002f, 0.002f, id, 33))));
                            Vector3 box = new Vector3(len, BrickHigh, 0.102f);
                            if (end || open) Block(at, box, Turn(Vector3.up, R(-5f, 5f, id, 34)) * Turn(Vector3.forward, open ? R(-3f, 3f, id, 35) : 0f), _l < 2 ? 0.005f : 0f);
                            else Front(at, box, s, _l == 0 ? 0.0045f : 0f);
                        }
                }
            }
            else
            {
                _mat = LR2SiteMat.Brick;
                int step = By(1, 1, 2, 4, 8);
                for (int c = 0; c < courses; c += step)
                {
                    int to = Mathf.Min(courses, c + step);
                    Ends(Mathf.Min(courses - 1, c + step / 2), out float lo, out float hi);
                    Vector3 a = new Vector3(lo, -hy + c * Course, -hz), b = new Vector3(hi, -hy + to * Course, hz);
                    Block((a + b) * 0.5f, b - a, Quaternion.identity, 0f);
                }
            }
            // plaster that still holds, from the foot up, torn at its edge
            _mat = LR2SiteMat.Coat;
            float hot2 = _hot; _hot = 0f;
            int cu = By(18, 11, 6, 4, 2), cv = By(14, 8, 5, 3, 2);
            Plate((u, v) =>
            {
                float x = Mathf.Lerp(-0.92f, 0.55f, u) * hx, high = (0.34f + 0.42f * Noise(u * 4.1f + _seed % 11, 2f, 0f) + 0.10f * Noise(u * 15f, 5f, _seed % 7)) * size.y;
                float in0 = 0.07f * Noise(v * 9f, 3f, _seed % 5) * size.x;
                x = Mathf.Lerp(-0.9f * hx + in0, 0.5f * hx - in0 * 2.4f, u);
                return new Vector3(x, -hy + v * high, hz + 0.009f);
            }, cu, cv, 0.016f);
            _hot = hot2;
        }

        /// <summary>The visible end of a brick inside a wall: its face and the cut edge round it.</summary>
        private void Front(Vector3 c, Vector3 size, int s, float cut)
        {
            Vector3 h = size * 0.5f;
            float z = c.z + s * h.z;
            Vector3 P(float x, float y, float k, float dz) => new Vector3(c.x + x * (h.x - k), c.y + y * (h.y - k), z - s * dz);
            Vector3 far = new Vector3(c.x, c.y, c.z - s * 3f);
            Flat(P(-1, -1, cut, 0f), P(1, -1, cut, 0f), P(1, 1, cut, 0f), P(-1, 1, cut, 0f), far);
            if (cut <= 0f) return;
            const float back = 0.008f;
            Flat(P(-1, -1, cut, 0f), P(1, -1, cut, 0f), P(1, -1, 0f, back), P(-1, -1, 0f, back), c);
            Flat(P(-1, 1, cut, 0f), P(1, 1, cut, 0f), P(1, 1, 0f, back), P(-1, 1, 0f, back), c);
            Flat(P(-1, -1, cut, 0f), P(-1, 1, cut, 0f), P(-1, 1, 0f, back), P(-1, -1, 0f, back), c);
            Flat(P(1, -1, cut, 0f), P(1, 1, cut, 0f), P(1, 1, 0f, back), P(1, -1, 0f, back), c);
        }

        /// <summary>Bricks that still hold together, with bites at the corners.</summary>
        private void Clump(Vector3 size)
        {
            float ux = BrickLong + 0.012f, uz = 0.114f;
            int nx = Mathf.Max(1, Mathf.RoundToInt(size.x / ux)), ny = Mathf.Max(1, Mathf.RoundToInt(size.y / Course)), nz = Mathf.Max(1, Mathf.RoundToInt(size.z / uz));
            Vector3 unit = new Vector3(size.x / nx, size.y / ny, size.z / nz);
            if (_l >= 3) { _mat = LR2SiteMat.Brick; Lump(size * 0.95f, By(5, 5, 3, 2, 1), 0.28f, 0); return; }
            if (_l == 2) { _mat = LR2SiteMat.Mortar; Block(Vector3.zero, size * 0.8f, Quaternion.identity, 0f); }
            bool There(int x, int y, int z)
            {
                if (x < 0 || y < 0 || z < 0 || x >= nx || y >= ny || z >= nz) return false;
                Vector3 k = new Vector3(Mathf.Abs((x + 0.5f) / nx - 0.5f), Mathf.Abs((y + 0.5f) / ny - 0.5f), Mathf.Abs((z + 0.5f) / nz - 0.5f)) * 2f;
                float edge = k.x * k.x + k.y * k.y + k.z * k.z;
                return nx * ny * nz < 4 || edge < 1.15f + 1.0f * H(x * 31 + y * 7 + z, 41);
            }
            for (int y = 0; y < ny; y++)
                for (int z = 0; z < nz; z++)
                    for (int x = 0; x < nx; x++)
                    {
                        if (!There(x, y, z)) continue;
                        if (There(x - 1, y, z) && There(x + 1, y, z) && There(x, y - 1, z) && There(x, y + 1, z) && There(x, y, z - 1) && There(x, y, z + 1)) continue;
                        int id = x * 31 + y * 7 + z;
                        float shift = (y & 1) == 0 ? 0f : 0.25f * unit.x;
                        Vector3 at = Vector3.Scale(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), unit) - size * 0.5f + new Vector3(shift - 0.125f * unit.x, 0f, 0f);
                        _mat = LR2SiteMat.Brick;
                        Block(at, new Vector3(unit.x - 0.012f, unit.y - 0.011f, unit.z - 0.012f), Turn(Vector3.up, R(-2.5f, 2.5f, id, 42)) * Turn(Vector3.right, R(-1.5f, 1.5f, id, 43)), _l < 2 ? 0.006f : 0f);
                        if (_l == 2) continue;
                        _mat = LR2SiteMat.Mortar;
                        // mortar as far as the next brick, and a little behind the face where none is left
                        float a = There(x - 1, y, z) ? 0.5f * unit.x : 0.5f * unit.x - 0.016f, b = There(x + 1, y, z) ? 0.5f * unit.x : 0.5f * unit.x - 0.016f;
                        float c = There(x, y - 1, z) ? 0.5f * unit.y : 0.5f * unit.y - 0.010f, d = There(x, y + 1, z) ? 0.5f * unit.y : 0.5f * unit.y - 0.010f;
                        float e = There(x, y, z - 1) ? 0.5f * unit.z : 0.5f * unit.z - 0.014f, g = There(x, y, z + 1) ? 0.5f * unit.z : 0.5f * unit.z - 0.014f;
                        Block(at + new Vector3(b - a, d - c, g - e) * 0.5f, new Vector3(a + b, c + d, e + g), Quaternion.identity, 0f);
                    }
        }

        /// <summary>A rolled beam that the blast has bent, twisted at one end.</summary>
        private void BeamPiece(Vector3 size)
        {
            _mat = LR2SiteMat.Steel;
            float hot = _hot; _hot = 0f;
            int steps = By(14, 9, 5, 3, 1);
            float hx = size.x * 0.5f, hy = size.y * 0.5f, tf = 0.008f, tw = 0.0055f, bend = R(0.05f, 0.16f, 51) * (H(52) < 0.5f ? -1f : 1f), twist = R(-28f, 28f, 53), kink = R(0.45f, 0.7f, 54), lift = R(-0.04f, 0.07f, 55);
            // the rectangle that the plan knows stays the longest: it only bends inside about its own depth
            Vector3[] outline = _l >= 3
                ? new[] { new Vector3(-hx, -hy, 0f), new Vector3(hx, -hy, 0f), new Vector3(hx, hy, 0f), new Vector3(-hx, hy, 0f) }
                : new[] { new Vector3(-hx, -hy, 0f), new Vector3(hx, -hy, 0f), new Vector3(hx, -hy + tf, 0f), new Vector3(tw, -hy + tf, 0f), new Vector3(tw, hy - tf, 0f), new Vector3(hx, hy - tf, 0f), new Vector3(hx, hy, 0f), new Vector3(-hx, hy, 0f), new Vector3(-hx, hy - tf, 0f), new Vector3(-tw, hy - tf, 0f), new Vector3(-tw, -hy + tf, 0f), new Vector3(-hx, -hy + tf, 0f) };
            Vector3 At(Vector3 p, float u)
            {
                float past = Mathf.Max(0f, u - kink) / (1f - kink), a = (twist * past * past) * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
                float jag = (u < 0.001f || u > 0.999f) && _l < 2 ? 0.045f * (Noise(p.x * 14f + 3f, p.y * 14f + (u > 0.5f ? 7f : 0f), _seed % 29) - 0.5f) : 0f;
                return new Vector3(p.x * c - p.y * s + bend * past * past + 0.012f * Mathf.Sin(u * 9f), p.x * s + p.y * c + lift * past, (u - 0.5f) * size.z * (1f - 0.02f * past) + jag);
            }
            for (int i = 0; i < steps; i++)
                for (int k = 0; k < outline.Length; k++)
                {
                    float u0 = i / (float)steps, u1 = (i + 1f) / steps;
                    Vector3 a = outline[k], b = outline[(k + 1) % outline.Length], n = new Vector3(b.y - a.y, a.x - b.x, 0f).normalized, mid = (a + b) * 0.5f;
                    // from the middle of the drawn face, not of the bent one: with few steps these lie apart
                    Vector3 out0 = At(mid + n, (u0 + u1) * 0.5f) - At(mid, (u0 + u1) * 0.5f), a0 = At(a, u0), b0 = At(b, u0), b1 = At(b, u1), a1 = At(a, u1);
                    Flat(a0, b0, b1, a1, (a0 + b0 + b1 + a1) * 0.25f - out0);
                }
            for (int e = 0; e < 2; e++)
            {
                Vector3 inside = At(Vector3.zero, e == 0 ? 0.1f : 0.9f);
                float u = e;
                if (_l >= 3) { Flat(At(outline[0], u), At(outline[1], u), At(outline[2], u), At(outline[3], u), inside); continue; }
                Flat(At(outline[0], u), At(outline[1], u), At(outline[2], u), At(outline[11], u), inside);
                Flat(At(outline[5], u), At(outline[6], u), At(outline[7], u), At(outline[8], u), inside);
                Flat(At(outline[10], u), At(outline[3], u), At(outline[4], u), At(outline[9], u), inside);
            }
            _hot = hot;
        }

        /// <summary>Roof sheet with ribs, crumpled and torn.</summary>
        private void SheetPiece(Vector3 size)
        {
            _mat = H(61) < 0.5f ? LR2SiteMat.Steel : LR2SiteMat.Skin;
            float hot = _hot; _hot = 0f;
            float pitch = 0.076f;
            int waves = Mathf.Max(2, Mathf.RoundToInt(size.z / pitch)), nu = waves * By(4, 2, 2, 1, 1), nv = By(12, 7, 4, 3, 1);
            if (_l >= 3) nu = By(1, 1, 1, 4, 2);
            float roll = R(0.1f, 0.34f, 62), a = R(0f, 6.28f, 63), deep = _l >= 3 ? 0f : 0.009f;
            Plate((u, v) =>
            {
                float torn = 0.10f * Noise(u * 7f, _seed % 19, 0f) + 0.05f * Noise(u * 23f, _seed % 23, 2f), torn2 = 0.12f * Noise(u * 6f, _seed % 29, 5f) + 0.05f * Noise(u * 21f, _seed % 31, 7f);
                float t = Mathf.Lerp(torn, 1f - torn2, v), x = (t - 0.5f) * size.x, z = (u - 0.5f) * size.z;
                float y = deep * Mathf.Sin(u * waves * Mathf.PI * 2f);
                float curl = Mathf.Max(0f, t - 0.62f), dent = 0.05f * (Noise(x * 3.1f + 7f, z * 3.1f, _seed % 53) - 0.5f);
                y += dent * 1.4f + roll * curl * curl * 3.2f * (0.5f + 0.5f * Mathf.Sin(a + u * 3f)) + 0.10f * Mathf.Max(0f, 0.16f - t);
                return new Vector3(x, y - size.y * 0.1f, z);
            }, nu, nv, 0.0016f, false, LR2SiteMat.Steel);
            _hot = hot;
        }

        /// <summary>The motor case with the fins: 0.5 m wide, torn open in front, four fins, one bent and one torn off half way, cable duct, nozzle.</summary>
        private void Tail(Vector3 size)
        {
            float hot = _hot; _hot = 0f;
            float r = size.x * 0.5f - 0.012f, half = size.z * 0.5f;
            int round = By(40, 26, 18, 12, 8), along = By(22, 12, 7, 4, 3);
            float Dent(float a, float z) => 0.035f * Mathf.Clamp01(1f - Mathf.Abs(Mathf.DeltaAngle(a * 360f, 70f)) / 50f) * Mathf.Exp(-Mathf.Pow((z - 0.15f) / 0.28f, 2f)) + 0.006f * (Noise(a * 9f, z * 6f, _seed % 61) - 0.5f);
            _mat = LR2SiteMat.Char;
            // v = 0 is the torn end (-z); petals open outward there
            Plate((u, v) =>
            {
                float a = u * Mathf.PI * 2f, petals = Mathf.Abs(Mathf.Repeat(u * 7f + 0.3f * Mathf.Sin(a * 2f), 1f) - 0.5f) * 2f, tear = (0.20f * petals + 0.07f * Noise(Mathf.Cos(a) * 5f + 9f, Mathf.Sin(a) * 5f, _seed % 43)) * 0.9f;
                float w = v * v * 0.35f + v * 0.65f, z = Mathf.Lerp(-half + tear, half, w), open = Mathf.Clamp01((-half + 0.34f - z) / 0.34f);
                float rr = r - Dent(u, z) + 0.17f * open * open * (0.35f + 0.65f * (1f - petals)) * (0.6f + 0.8f * Noise(Mathf.Cos(a) * 2f, Mathf.Sin(a) * 2f, 3f));
                return new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, z);
            }, round, along, 0.005f, true, LR2SiteMat.Char, 0.42f, LR2SiteMat.Skin);
            // bands round the case, at the joints
            if (_l < 3)
                foreach (float z in new[] { -0.32f, 0.34f, half - 0.62f, half - 0.03f })
                {
                    _mat = z < 0f ? LR2SiteMat.Char : LR2SiteMat.Steel;
                    Plate((u, v) => { float a = u * Mathf.PI * 2f, zz = z + (v - 0.5f) * 0.045f, rr = r + 0.007f - Dent(u, zz); return new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, zz); }, round, 1, 0.008f, true);
                    if (_l == 0)
                        for (int i = 0; i < 16; i++) { float a = (i + 0.5f) / 18f * Mathf.PI * 2f; Vector3 n = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f), at = n * (r + 0.011f - Dent(i / 18f, z)) + Vector3.forward * z; Bar(at, at + n * 0.005f, 0.006f, 5); }
                }
            // duct of the cables along the case
            if (_l < 4)
            {
                _mat = LR2SiteMat.Skin;
                float da = 128f * Mathf.Deg2Rad;
                Vector3 n = new Vector3(Mathf.Cos(da), Mathf.Sin(da), 0f);
                Block(n * (r + 0.012f) + Vector3.forward * (0.18f * half + 0.05f), new Vector3(0.055f, 0.028f, 1.1f), Turn(Vector3.forward, 128f - 90f), 0.008f);
                _mat = LR2SiteMat.Rubber;
                for (int i = 0; i < 4 && _l < 3; i++)
                {
                    // torn wires out of the open end
                    var path = new Vector3[By(9, 6, 4, 2, 2)];
                    Vector3 at = n * (r - 0.05f - 0.03f * i) + Vector3.forward * (-half + 0.45f), dir = new Vector3(R(-0.3f, 0.3f, i, 71), R(-0.2f, 0.3f, i, 72), -1f).normalized;
                    for (int k = 0; k < path.Length; k++) { path[k] = at; dir = (dir + new Vector3(R(-0.5f, 0.5f, i * 16 + k, 73), -0.30f, R(-0.4f, 0.4f, i * 16 + k, 74))).normalized; at += dir * (R(0.35f, 0.7f, i, 75) / path.Length); }
                    Tube(path, 0.005f, By(6, 4, 3, 3, 0));
                }
            }
            // fins: root 0.52 m, span 0.36 m, swept
            for (int i = 0; i < 4; i++)
            {
                float a = (45f + 90f * i) * Mathf.Deg2Rad, bend = i == 1 ? 0.24f : i == 2 ? -0.05f : 0.02f, keep = i == 3 ? 0.46f : 1f;
                Vector3 n = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f), side = new Vector3(-n.y, n.x, 0f);
                _mat = LR2SiteMat.Skin;
                int nu = By(8, 5, 3, 2, 1), nv = By(8, 5, 3, 1, 1);
                Plate((u, v) =>
                {
                    float span = 0.36f * v * keep * (keep < 1f ? 0.8f + 0.5f * Noise(u * 6f, 3f, _seed % 7) : 1f);
                    float z0 = half - 0.60f + 0.30f * (span / 0.36f), z1 = half - 0.06f - 0.03f * (span / 0.36f), b = span / 0.36f;
                    return n * (r - 0.004f + span) + side * (bend * b * b) + Vector3.forward * Mathf.Lerp(z0, z1, u);
                }, nu, nv, 0.012f);
                if (_l > 2) continue;
                _mat = LR2SiteMat.Steel;
                Block(n * (r + 0.012f) + Vector3.forward * (half - 0.33f), new Vector3(0.05f, 0.03f, 0.5f), Turn(Vector3.forward, 45f + 90f * i - 90f), 0.006f);
            }
            // the bottom with the nozzle
            if (_l < 4)
            {
                _mat = LR2SiteMat.Char;
                Plate((u, v) => { float b = u * Mathf.PI * 2f, rr = Mathf.Lerp(0.115f, r - 0.004f, v); return new Vector3(Mathf.Cos(b) * rr, Mathf.Sin(b) * rr, half - 0.05f); }, By(28, 20, 12, 8, 4), 1, 0.01f, true);
                _mat = LR2SiteMat.Steel;
                Plate((u, v) => { float b = u * Mathf.PI * 2f, rr = Mathf.Lerp(0.06f, 0.15f, Mathf.Sqrt(v)); return new Vector3(Mathf.Cos(b) * rr, Mathf.Sin(b) * rr, half - 0.17f + 0.19f * v); }, By(28, 20, 12, 8, 4), By(6, 4, 2, 1, 1), 0.008f, true, LR2SiteMat.Char);
            }
            _hot = hot;
        }

        /// <summary>The middle of the missile: skin that was blown open, with ribs and stringers inside.</summary>
        private void Body(Vector3 size)
        {
            float hot = _hot; _hot = 0f;
            float r = size.x * 0.5f - 0.02f, half = size.z * 0.5f, arc = 0.70f;
            _mat = LR2SiteMat.Skin;
            Vector3 Skin(float u, float v, float into)
            {
                float t0 = 0.16f * Noise(u * 6f, 1f, _seed % 23) + 0.05f * Noise(u * 21f, 4f, _seed % 29), t1 = 0.20f * Noise(u * 5f, 7f, _seed % 31) + 0.05f * Noise(u * 19f, 9f, _seed % 37);
                float w = Mathf.Lerp(t0, 1f - t1, v), z = (w - 0.5f) * size.z, edge = Mathf.Max(Mathf.Abs(u - 0.5f) * 2f - 0.55f, 0f) / 0.45f, wave = 0.5f + 0.5f * Mathf.Sin(w * 7f + _seed % 9);
                float a = (u - 0.5f) * arc * Mathf.PI * 2f - 1.57f, rr = r - into + 0.13f * edge * edge * wave - 0.05f * Mathf.Exp(-Mathf.Pow((u - 0.35f) / 0.1f, 2f) - Mathf.Pow((w - 0.6f) / 0.15f, 2f));
                return new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, z);
            }
            Plate((u, v) => Skin(u, v, 0f), By(32, 20, 13, 8, 5), By(18, 10, 6, 3, 2), 0.0035f, false, LR2SiteMat.Char, 0.55f, LR2SiteMat.Char);
            if (_l < 3)
            {
                _mat = LR2SiteMat.Steel;
                foreach (float v in new[] { 0.22f, 0.5f, 0.76f })
                    Plate((u, w) => Skin(Mathf.Lerp(0.06f, 0.94f, u), v + (w - 0.5f) * 0.014f, 0.006f + 0.028f * Mathf.Abs(w - 0.5f) * 2f), By(26, 16, 9, 5, 3), 2, 0.003f);
                for (int i = 0; i < 6; i++)
                {
                    float u = 0.12f + 0.15f * i;
                    int k = By(9, 5, 3, 2, 2);
                    var path = new Vector3[k];
                    for (int j = 0; j < k; j++) path[j] = Skin(u, Mathf.Lerp(0.04f, 0.96f, j / (k - 1f)), 0.012f);
                    Tube(path, 0.009f, By(4, 4, 3, 3, 0));
                }
                _mat = LR2SiteMat.Char;         // what was in it
                _q = _q * Turn(Vector3.forward, 20f);
                Vector3 o = _o;
                _o += _q * new Vector3(0.02f, -r * 0.5f, 0.12f);
                Lump(new Vector3(0.24f, 0.2f, 0.42f), By(5, 4, 2, 1, 1), 0.4f, 0);
                _o = o;
            }
            _hot = hot;
        }

        private void Motor(Vector3 size)
        {
            float hot = _hot; _hot = 0f;
            float r = size.x * 0.5f, half = size.z * 0.5f;
            int round = By(32, 22, 14, 8, 5);
            _mat = LR2SiteMat.Steel;
            Vector3 On(float u, float rr, float z) { float a = u * Mathf.PI * 2f; return new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, z); }
            Plate((u, v) => { float t = 0.09f * Noise(Mathf.Cos(u * 6.283f) * 4f + 5f, Mathf.Sin(u * 6.283f) * 4f, _seed % 11); return On(u, r * Mathf.Lerp(0.42f, 0.96f, Mathf.Sqrt(v)), Mathf.Lerp(-half * 0.55f, half - t * v, v)); }, round, By(8, 5, 3, 2, 1), 0.007f, true, LR2SiteMat.Char);
            Plate((u, v) => On(u, Mathf.Lerp(r * 0.40f, r * 0.93f, v), -half * 0.58f), round, 1, 0.02f, true);
            Plate((u, v) => On(u, r * 0.44f, Mathf.Lerp(-half, -half * 0.55f, v)), round, 1, 0.012f, true, LR2SiteMat.Char);
            if (_l < 2)
                for (int i = 0; i < 12; i++) { Vector3 a = On((i + 0.5f) / 12f, r * 0.8f, -half * 0.58f - 0.010f); Bar(a, a - Vector3.forward * 0.014f, 0.011f, 6); }
            _hot = hot;
        }

        private void Tyre(Vector3 size)
        {
            float hot = _hot; _hot = 0f;
            float r = size.x * 0.5f, hy = size.y * 0.5f, sag = R(0.0f, 0.05f, 81);
            int round = By(36, 20, 13, 9, 7), turn = By(12, 8, 6, 5, 4);
            _mat = LR2SiteMat.Rubber;
            // v runs from the inner edge over the tread to the other inner edge
            Plate((u, v) =>
            {
                float a = u * Mathf.PI * 2f, k = (v - 0.5f) * 2f, w = Mathf.Abs(k), y = Mathf.Sign(k) * hy * (w < 0.45f ? w / 0.45f * 0.80f : 0.80f + 0.2f * Mathf.Sin((w - 0.45f) / 0.55f * Mathf.PI * 0.8f)), rr = w < 0.45f ? r - 0.02f * w * w : Mathf.Lerp(r - 0.004f, r * 0.60f, Mathf.Pow((w - 0.45f) / 0.55f, 1.25f));
                float lug = _l == 0 && w < 0.42f && (Mathf.RoundToInt(u * round) & 1) == 0 ? 0.010f : 0f;
                y -= sag * Mathf.Max(0f, Mathf.Cos(a)) * (k > 0f ? 1f : 0f);
                return new Vector3(Mathf.Cos(a) * (rr - lug), y, Mathf.Sin(a) * (rr - lug));
            }, round, turn, 0.012f, true);
            _hot = hot;
        }

        /// <summary>A steel trolley that carried a generator: tubes, rims, engine block, tank, all burnt.</summary>
        private void Frame(Vector3 size)
        {
            float hx = size.x * 0.5f - 0.03f, hy = size.y * 0.5f, hz = size.z * 0.5f - 0.03f, y0 = -hy + 0.24f, y1 = hy - 0.03f;
            int sides = By(8, 6, 4, 3, 3);
            float hot = _hot; _hot = 0f;
            _mat = LR2SiteMat.Steel;
            Vector3 Lean(float x, float y, float z) { float up = (y + hy) / size.y; return new Vector3(x + 0.07f * up * up, y - 0.05f * up * Mathf.Max(0f, x / hx), z + 0.03f * up * Mathf.Sin(x * 3f)); }
            void Pole(Vector3 a, Vector3 b, float r, float bow)
            {
                int k = By(4, 3, 2, 1, 1);
                var path = new Vector3[k + 1];
                Vector3 sideways = Vector3.Cross(b - a, Vector3.up).sqrMagnitude > 1e-4f ? Vector3.Cross(b - a, Vector3.up).normalized : Vector3.right;
                for (int i = 0; i <= k; i++) { float u = i / (float)k; Vector3 p = Vector3.Lerp(a, b, u) + sideways * (bow * Mathf.Sin(u * Mathf.PI)); path[i] = Lean(p.x, p.y, p.z); }
                Tube(path, r, sides);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Pole(new Vector3(-hx, y0, s * hz), new Vector3(hx, y0, s * hz), 0.024f, 0f);
                Pole(new Vector3(-hx, y1, s * hz), new Vector3(hx, y1, s * hz), 0.019f, s * 0.05f);
                Pole(new Vector3(s * hx, y0, -hz), new Vector3(s * hx, y0, hz), 0.024f, 0f);
                Pole(new Vector3(s * hx, y1, -hz), new Vector3(s * hx, y1, hz), 0.019f, 0.03f);
                for (int t = -1; t <= 1; t += 2) Pole(new Vector3(s * hx, y0, t * hz), new Vector3(s * hx, y1, t * hz), 0.019f, 0.02f);
                if (_l < 3) { Pole(new Vector3(-hx, y0, s * hz), new Vector3(-hx * 0.3f, y1, s * hz), 0.013f, 0.02f); Pole(new Vector3(hx * 0.4f, y0, s * hz), new Vector3(hx * 0.4f, y1, s * hz), 0.013f, 0f); }
            }
            // floor plate, warped
            _mat = LR2SiteMat.Char;
            Plate((u, v) => Lean(Mathf.Lerp(-hx, hx, v), y0 + 0.028f - 0.05f * Mathf.Sin(u * Mathf.PI) * Mathf.Sin(v * Mathf.PI), Mathf.Lerp(-hz, hz, u)), By(8, 5, 3, 1, 1), By(12, 7, 4, 2, 1), 0.004f);
            // engine: block, cylinder with cooling fins, flywheel housing, silencer
            Vector3 e = new Vector3(-0.32f, y0 + 0.25f, 0f);
            Block(e, new Vector3(0.46f, 0.40f, 0.36f), Turn(Vector3.forward, -4f), 0.03f);
            _mat = LR2SiteMat.Steel;
            if (_l < 3)
            {
                for (int i = 0; i < By(9, 5, 3, 0, 0); i++) Block(e + new Vector3(0f, 0.225f + i * By(1, 2, 3, 1, 1) * 0.02f, 0f), new Vector3(0.25f, 0.007f, 0.24f), Turn(Vector3.up, 2f * i), 0f);
                _mat = LR2SiteMat.Char;
                Block(e + new Vector3(0f, 0.29f, 0f), new Vector3(0.17f, 0.2f, 0.16f), Quaternion.identity, 0.01f);
                _mat = LR2SiteMat.Steel;
                Bar(e + new Vector3(0.23f, 0f, 0f), e + new Vector3(0.31f, 0f, 0f), 0.17f, By(24, 16, 10, 6, 4));
                Bar(e + new Vector3(-0.2f, 0.32f, 0.22f), e + new Vector3(0.16f, 0.32f, 0.22f), 0.055f, By(16, 11, 7, 5, 3));
            }
            // alternator with its slots, and the tank that swelled and split
            Bar(e + new Vector3(0.36f, 0f, 0f), e + new Vector3(0.78f, -0.01f, 0f), 0.15f, By(24, 16, 10, 6, 4));
            _mat = LR2SiteMat.Skin;
            Plate((u, v) =>
            {
                float a = u * Mathf.PI * 2f, k = 1f / Mathf.Pow(Mathf.Pow(Mathf.Abs(Mathf.Cos(a)), 4f) + Mathf.Pow(Mathf.Abs(Mathf.Sin(a)), 4f), 0.25f), swell = 0.8f + 0.25f * Mathf.Sin(v * Mathf.PI), split = Mathf.Abs(u - 0.25f) < 0.05f ? 0.03f : 0f;
                float end = v < 0.02f || v > 0.98f ? 0.55f : 1f;
                return new Vector3(Mathf.Lerp(-0.12f, 0.62f, v), y1 - 0.12f + Mathf.Sin(a) * k * 0.105f * swell * end + split, Mathf.Cos(a) * k * 0.2f * swell * end);
            }, By(24, 16, 10, 6, 4), By(8, 5, 3, 2, 1), 0.003f, true, LR2SiteMat.Char);
            // rims: the tyres are burnt off, wire is left
            _mat = LR2SiteMat.Steel;
            for (int s = -1; s <= 1; s += 2)
                for (int t = -1; t <= 1; t += 2)
                {
                    Vector3 c = new Vector3(s * hx * 0.66f, -hy + 0.17f, t * (hz - 0.02f));
                    Plate((u, v) => { float a = u * Mathf.PI * 2f, rr = 0.155f - 0.03f * Mathf.Sin(v * Mathf.PI); return c + new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, (v - 0.5f) * 0.085f); }, By(22, 15, 10, 6, 4), By(5, 3, 2, 1, 1), 0.004f, true);
                    if (_l > 2) continue;
                    Plate((u, v) => { float a = u * Mathf.PI * 2f, rr = Mathf.Lerp(0.03f, 0.13f, v); return c + new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, t * (0.02f - 0.015f * v)); }, By(16, 11, 8, 6, 4), 1, 0.004f, true);
                    if (_l == 0)
                        for (int w = 0; w < 3; w++)
                        {
                            var path = new Vector3[14];
                            for (int k = 0; k < path.Length; k++) { float a = k * 0.55f + w * 1.1f, rr = 0.165f + 0.018f * H(w * 20 + k, 91 + s + t); path[k] = c + new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, (H(w * 20 + k, 96 + s + t) - 0.5f) * 0.08f); }
                            Tube(path, 0.0014f, 3, false);
                        }
                }
            _hot = hot;
        }

        // ------------------------------------------------------------------------------------------------ the ground and the small stuff

        /// <summary>How much dirt and grit lies on the ground here: over 0 it covers the floor, under 0 the floor shows.</summary>
        private float Cover(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z), k = r / _s.Reach;
            float n = Noise(x * 0.9f + 3f, _s.Seed % 71, z * 0.9f), f = Noise(x * 3.3f, _s.Seed % 67, z * 3.3f + 5f), ff = Noise(x * 9.7f, 3f, z * 9.7f);
            return 0.05f * (1.06f - k * k * 1.15f) + 0.055f * (n - 0.5f) + 0.030f * (f - 0.5f) + 0.012f * (ff - 0.5f);
        }

        private void GroundLayer()
        {
            _o = Vector3.zero;
            _q = Quaternion.identity;
            _mat = LR2SiteMat.Dirt;
            _hot = 0f;
            int rings = By(46, 30, 19, 12, 7), sectors = By(112, 72, 46, 28, 18);
            float Y(float x, float z) => _s.Height(x, z) + Mathf.Clamp(Cover(x, z), -0.03f, 0.05f);
            var index = new int[(rings + 1) * (sectors + 1)];
            var have = new bool[index.Length];
            for (_cell = 0; _cell < Cells; _cell++)
            {
                Array.Clear(have, 0, have.Length);
                for (int i = 0; i < rings; i++)
                    for (int k = 0; k < sectors; k++)
                    {
                        Vector3 At(int ii, int kk) { float r = _s.Reach * Mathf.Pow(ii / (float)rings, 0.85f), a = kk * Mathf.PI * 2f / sectors; float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r; return new Vector3(x, Y(x, z), z); }
                        Vector3 p0 = At(i, k), p1 = At(i + 1, k), p2 = At(i + 1, k + 1), p3 = At(i, k + 1), mid = (p0 + p1 + p2 + p3) * 0.25f;
                        if (CellOf(mid) != _cell) continue;
                        float most = Mathf.Max(Mathf.Max(Cover(p0.x, p0.z), Cover(p1.x, p1.z)), Mathf.Max(Cover(p2.x, p2.z), Cover(p3.x, p3.z)));
                        if (most < -0.004f) continue;
                        int G(int ii, int kk, Vector3 p)
                        {
                            int o = ii * (sectors + 1) + kk;
                            if (have[o]) return index[o];
                            have[o] = true;
                            const float e = 0.05f;
                            return index[o] = V(p, new Vector3(Y(p.x - e, p.z) - Y(p.x + e, p.z), 2f * e, Y(p.x, p.z - e) - Y(p.x, p.z + e)).normalized);
                        }
                        int a0 = G(i, k, p0), a1 = G(i + 1, k, p1), a2 = G(i + 1, k + 1, p2), a3 = G(i, k + 1, p3);
                        Tri(a0, a1, a2);
                        if (i > 0) Tri(a0, a2, a3);
                    }
            }
        }

        private Quaternion Lie(Vector3 at)
        {
            Vector3 n = _s.Normal(at.x, at.z), axis = Vector3.Cross(Vector3.up, n);
            return Turn(axis.sqrMagnitude > 1e-6f ? axis.normalized : Vector3.right, Mathf.Acos(Mathf.Clamp(n.y, -1f, 1f)) * Mathf.Rad2Deg);
        }

        /// <summary>The body of the heaps: broken concrete from a fist to a hand's length and more, half sunk into what lies under it, densest in
        /// the middle; and grit on the ground between them.</summary>
        private void Heaps()
        {
            _hot = 0.6f;
            int all = By(640, 640, 640, 640, 0);
            for (int i = 0; i < all; i++)
            {
                _seed = _s.Seed * 57 + 11;
                var m = _s.Mounds[i % _s.Mounds.Count];
                float a = H(i, 1) * Mathf.PI * 2f, r = m.radius * 1.05f * Mathf.Pow(H(i, 2), 0.62f), u = H(i, 3), size = Mathf.Lerp(0.09f, 0.40f, Mathf.Pow(u, 1.6f)) * Mathf.Lerp(1.15f, 0.6f, r / m.radius);
                float x = m.at.x + Mathf.Cos(a) * r, z = m.at.y + Mathf.Sin(a) * r;
                if (Mathf.Min(_s.LaneAway(0, x, z), _s.LaneAway(1, x, z)) < 0.55f + size * 0.6f) continue;
                if (size < By(0, 11, 16, 26, 99) * 0.01f) continue;
                _seed = _s.Seed * 313 + i * 23;
                Vector3 dim = new Vector3(size, size * R(0.4f, 0.8f, 4), size * R(0.55f, 1f, 5));
                _o = new Vector3(x, _s.Height(x, z) + dim.y * R(0.05f, 0.32f, 6), z);
                _q = Lie(_o) * Turn(Vector3.up, H(7) * 360f) * Turn(Vector3.right, R(-32f, 32f, 8)) * Turn(Vector3.forward, R(-32f, 32f, 9));
                _cell = CellOf(_o);
                float what = H(10);
                _mat = what < 0.60f ? LR2SiteMat.Concrete : what < 0.78f ? LR2SiteMat.Sooty : what < 0.90f ? LR2SiteMat.Brick : LR2SiteMat.Coat;
                Lump(dim, size > 0.2f ? By(4, 3, 2, 1, 1) : By(2, 1, 1, 1, 1), 0.34f, H(11) < 0.35f ? 8 : 0);
            }
            _hot = 0f;
            int grit = By(900, 0, 0, 0, 0);
            for (int i = 0; i < grit; i++)
            {
                _seed = _s.Seed * 17 + 5;
                float a = H(i, 1) * Mathf.PI * 2f, r = _s.Reach * 0.98f * Mathf.Pow(H(i, 2), 0.62f), x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r, size = Mathf.Lerp(0.012f, 0.045f, H(i, 3) * H(i, 3));
                _seed = _s.Seed * 919 + i * 29;
                _o = new Vector3(x, _s.Height(x, z) + Mathf.Clamp(Cover(x, z), -0.01f, 0.05f) + size * 0.15f, z);
                _q = Turn(Vector3.up, H(1) * 360f) * Turn(Vector3.right, R(-40f, 40f, 2));
                _cell = CellOf(_o);
                float what = H(3);
                _mat = what < 0.7f ? LR2SiteMat.Concrete : what < 0.85f ? LR2SiteMat.Brick : LR2SiteMat.Char;
                Lump(new Vector3(size, size * 0.6f, size * R(0.6f, 1f, 4)), 1, 0.4f, 0);
            }
        }

        /// <summary>Bricks, halves, lumps, splinters and bent bars, thick on the heaps, thinner to the outside; ash round the fires.</summary>
        private void Loose()
        {
            _hot = 0.5f;
            int all = By(1000, 1000, 1000, 1000, 0);
            for (int i = 0; i < all; i++)
            {
                _seed = _s.Seed * 31 + 7;
                float pick = H(i, 1), a = H(i, 2) * Mathf.PI * 2f, big = H(i, 3), x, z;
                if (pick < 0.66f)
                {
                    var m = _s.Mounds[i % _s.Mounds.Count];
                    float r = m.radius * 1.12f * Mathf.Sqrt(H(i, 4));
                    x = m.at.x + Mathf.Cos(a) * r; z = m.at.y + Mathf.Sin(a) * r;
                }
                else
                {
                    float r = Mathf.Lerp(_s.Radius * 0.15f, _s.Reach * 0.97f, Mathf.Pow(H(i, 4), 0.8f));
                    x = Mathf.Cos(a) * r; z = Mathf.Sin(a) * r;
                }
                bool way = Mathf.Min(_s.LaneAway(0, x, z), _s.LaneAway(1, x, z)) < 0.62f;
                if (way && H(i, 5) < 0.62f) continue;
                float kind = H(i, 6), size;
                if (kind < 0.13f) size = 0.2f;                                         // a brick or its half
                else if (kind < 0.20f) size = 0.3f;                                    // a bar
                else size = Mathf.Lerp(0.022f, way ? 0.06f : 0.17f, big * big * big);
                // gone when it is under a pixel or two
                if (size < By(0, 40, 80, 170, 999) * 0.001f) continue;
                _seed = _s.Seed * 131 + i * 17;
                float y = _s.Height(x, z) + Mathf.Clamp(Cover(x, z), -0.01f, 0.05f);
                _o = new Vector3(x, y, z);
                _q = Lie(_o) * Turn(Vector3.up, H(11) * 360f) * Turn(Vector3.right, R(-16f, 16f, 12)) * Turn(Vector3.forward, R(-16f, 16f, 13));
                _cell = CellOf(_o);
                if (kind < 0.13f)
                {
                    float len = H(14) < 0.45f ? BrickLong : BrickLong * R(0.35f, 0.7f, 15);
                    _mat = H(16) < 0.12f ? LR2SiteMat.Char : LR2SiteMat.Brick;
                    if (len > 0.2f || _l > 1) Block(new Vector3(0f, 0.018f, 0f), new Vector3(len, BrickHigh, 0.102f), Quaternion.identity, 0.006f);
                    else { _o += Vector3.up * 0.018f; Lump(new Vector3(len, BrickHigh, 0.102f), By(3, 2, 1, 1, 1), 0.22f, 1 | 4 | 8 | 16 | 32); }
                }
                else if (kind < 0.20f)
                {
                    if (_l > 2) continue;
                    _mat = LR2SiteMat.Steel;
                    int k = By(5, 3, 2, 2, 1);
                    var path = new Vector3[k + 1];
                    float len = R(0.25f, 0.75f, 17), bow = R(-0.12f, 0.12f, 18), up = R(0f, 0.12f, 19);
                    for (int j = 0; j <= k; j++) { float u = j / (float)k; path[j] = new Vector3((u - 0.5f) * len, 0.004f + up * u * u, bow * Mathf.Sin(u * Mathf.PI)); }
                    Tube(path, 0.006f, By(5, 3, 3, 3, 0));
                }
                else if (kind < 0.29f && size > 0.05f)
                {
                    // splinters of roof timber, charred
                    _mat = LR2SiteMat.Char;
                    Block(new Vector3(0f, 0.012f, 0f), new Vector3(size * 3.2f, 0.022f + 0.02f * big, 0.03f + 0.03f * big), Quaternion.identity, 0f);
                }
                else
                {
                    _mat = H(20) < 0.55f ? LR2SiteMat.Concrete : H(21) < 0.45f ? LR2SiteMat.Brick : H(22) < 0.7f ? LR2SiteMat.Sooty : LR2SiteMat.Coat;
                    _o += _q * Vector3.up * (size * 0.12f);
                    Lump(new Vector3(size, size * R(0.45f, 0.85f, 23), size * R(0.6f, 1f, 24)), size > 0.09f ? By(3, 2, 1, 1, 1) : size > 0.045f ? By(2, 1, 1, 1, 1) : 1, 0.36f, 0);
                }
            }
            _hot = 0f;
            // ash and char where it burns: a thin crust with a ragged edge
            for (int f = 0; f < _s.Fires.Count; f++)
            {
                var fire = _s.Fires[f];
                _seed = fire.seed;
                _o = Vector3.zero;
                _q = Quaternion.identity;
                _cell = CellOf(fire.position);
                for (int layer = 0; layer < 2; layer++)
                {
                    _mat = layer == 0 ? LR2SiteMat.Char : LR2SiteMat.Ash;
                    float wide = (0.35f + 0.55f * fire.width) * (layer == 0 ? 1.25f : 0.7f), turn = fire.turn * Mathf.Deg2Rad, longer = fire.kind == LR2BlastSiteShape.FireKind.Edge ? 0.45f : 0.85f;
                    int round = By(30, 20, 12, 7, 0), rings = By(5, 4, 2, 1, 0);
                    if (round == 0) continue;
                    if (layer == 0 && _l < 2) _hot = 0.9f;
                    for (int r = 0; r < rings; r++)
                        for (int k = 0; k < round; k++)
                        {
                            Vector3 At(int rr, int kk)
                            {
                                float u = rr / (float)rings, b = (kk % round) * Mathf.PI * 2f / round, jag = 0.62f + 0.6f * Noise(Mathf.Cos(b) * 1.9f + 7f, Mathf.Sin(b) * 1.9f, fire.seed % 101 + layer * 5f);
                                float px = Mathf.Cos(b) * wide * jag * u, pz = Mathf.Sin(b) * wide * jag * u * longer;
                                float x = fire.position.x + px * Mathf.Cos(turn) + pz * Mathf.Sin(turn), z = fire.position.z - px * Mathf.Sin(turn) + pz * Mathf.Cos(turn);
                                float high = (layer == 0 ? 0.020f : 0.028f) * (1f - u * u) + (u > 0.99f ? -0.02f : 0.008f * Noise(x * 14f, 1f, z * 14f));
                                return new Vector3(x, _s.Height(x, z) + Mathf.Clamp(Cover(x, z), -0.03f, 0.05f) + high, z);
                            }
                            Vector3 p0 = At(r, k), p1 = At(r + 1, k), p2 = At(r + 1, k + 1), p3 = At(r, k + 1), under = p0 - Vector3.up * 9f;
                            if (r == 0) Flat(p0, p1, p2, under); else Flat(p0, p1, p2, p3, under);
                        }
                    _hot = 0f;
                }
            }
        }
    }
}
