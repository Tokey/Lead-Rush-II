using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B352 (user 12-22: "significantly improve the modular wall breaking system. Add more dust particles while breaking, make the
    /// breakage more jaggy realistic. Follow bf6"): what a wall breaks into.
    ///
    /// The 5 cm cells stay the truth (bullets, sight, support and the match log work on them), but they no longer leave one by one
    /// inside a circle. Every cell belongs to a facet, a piece the material really breaks into, laid out in world metres like the
    /// picture on the wall: half bricks along the drawn courses (24 x 8 cm), broken parts of 40 x 20 cm blocks, angular plates of cast
    /// concrete, long splinters of the boards. A hole takes whole facets, so its outline steps by courses, corners and splinters.
    ///
    /// The mesher asks here where the corner between two cells really lies: the line between two facets is never more than half a
    /// cell from the cells' own border, so a corner is moved onto it and the 5 cm stairs are gone. A corner's place depends only on
    /// the wall and the corner, never on which side is still solid: a piece that falls fits the gap it left, and a replay that
    /// takes the same cells out gets the same wall. <c>-lr2OldBreaks</c> brings the squares back.
    /// </summary>
    public sealed partial class CellWall
    {
        /// <summary>Rises when the same cells would give another shape or another set of cells leaves (written to the match log's Meta).
        /// 4: brick walls lose bricks that nothing carries, and whole ones under fire.</summary>
        public static int ShapeVersion => BricksOn ? 4 : 3;

        private static int s_jagged = -1;
        /// <summary>Broken edges along the material's facets, with an inner core and a set-back skin.</summary>
        public static bool JaggedOn
        {
            get
            {
                if (s_jagged < 0) s_jagged = LR2RunFlags.HasFlag("-lr2OldBreaks") ? 0 : 1;
                return s_jagged == 1;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetFacets() => s_jagged = -1;

        internal enum WallKind { Concrete, Brick, Render, Block, PlankH, PlankV, Sheet }

        internal WallKind Kind { get; private set; }
        /// <summary>World coordinate along the wall at u = 0, its direction, and the world height of the foot: the wall textures are
        /// laid out in world metres.</summary>
        private float _worldU0, _worldUs = 1f, _worldV0;
        private int[] _facet;
        private float[] _cornerU, _cornerV;
        private readonly Dictionary<int, byte> _facetHits = new Dictionary<int, byte>();
        private readonly Dictionary<int, bool> _facetGoes = new Dictionary<int, bool>();

        private bool Masonry => Kind == WallKind.Concrete || Kind == WallKind.Brick || Kind == WallKind.Render || Kind == WallKind.Block;

        private static WallKind KindOf(string material, SurfaceType surface)
        {
            string m = material ?? "";
            bool Has(string s) => m.IndexOf(s, System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (surface == SurfaceType.Wood || surface == SurfaceType.Plastic) return Has("Plank") ? WallKind.PlankH : WallKind.PlankV;
            if (surface == SurfaceType.Metal) return WallKind.Sheet;
            if (Has("Brick")) return WallKind.Brick;
            if (Has("Render")) return WallKind.Render;
            if (Has("Block")) return WallKind.Block;
            return WallKind.Concrete;
        }

        private void InitFacets()
        {
            var mat = _orig != null ? _orig.sharedMaterial : null;
            Kind = KindOf(mat != null ? mat.name : "", _surface);
            Vector3 along = WorldAxisL, foot = PlaneToWorld(0f, 0f, 0f);
            bool x = Mathf.Abs(along.x) >= Mathf.Abs(along.z);
            _worldUs = (x ? along.x : along.z) >= 0f ? 1f : -1f;
            _worldU0 = x ? foot.x : foot.z;
            _worldV0 = foot.y;
        }

        /// <summary>The usual width of a facet of this material (metres).</summary>
        private float FacetSize => Kind == WallKind.Brick || Kind == WallKind.Render ? 0.12f
            : Kind == WallKind.PlankH || Kind == WallKind.PlankV ? 0.20f : 0.14f;

        private static float H(int a, int b, int salt) => Hash01(a, b, salt);

        private static int Pack(int a, int b, int c) => 1 + ((((a & 0x3FFF) << 17) | ((b & 0x1FFF) << 4) | (c & 15)) & 0x7FFFFFFF);

        /// <summary>The facet at a point of the wall (metres along and up) and the facet's middle.</summary>
        private int FacetAt(float u, float v, out float fu, out float fv)
        {
            float U = _worldU0 + _worldUs * u, V = _worldV0 + v, cU, cV;
            int id;
            switch (Kind)
            {
                case WallKind.Brick:
                case WallKind.Render:
                {
                    // bricks of 24 cm in courses of 8 cm, every second course half a brick along; three in four are cracked across
                    int b = Mathf.FloorToInt(V / 0.08f);
                    float s = (b & 1) * 0.12f, x = (U - s) / 0.24f, y = V / 0.08f - b;
                    int a = Mathf.FloorToInt(x);
                    x -= a;
                    int part = 0;
                    float mid = 0.5f;
                    if (H(a, b, 11) < 0.75f)
                    {
                        float at = 0.5f + (H(a, b, 12) - 0.5f) * 0.4f;
                        part = x > at + (y - 0.5f) * (H(a, b, 13) - 0.5f) * 0.5f ? 1 : 0;
                        mid = part == 0 ? at * 0.5f : (1f + at) * 0.5f;
                    }
                    cU = (a + mid) * 0.24f + s;
                    cV = (b + 0.5f) * 0.08f;
                    id = Pack(a, b, part);
                    break;
                }
                case WallKind.Block:
                {
                    // blocks of 40 x 20 cm; each breaks into up to six corner pieces and webs
                    int b = Mathf.FloorToInt(V / 0.20f);
                    float s = (b & 1) * 0.20f;
                    int a = Mathf.FloorToInt((U - s) / 0.40f);
                    float x = (U - s) - a * 0.40f, y = V - b * 0.20f, best = float.MaxValue, bx = 0f, by = 0f;
                    int part = 0;
                    for (int q = 0; q < 2; q++)
                        for (int p = 0; p < 3; p++)
                        {
                            int n = q * 3 + p;
                            float sx = (p + 0.5f + (H(a * 7 + p, b, 21 + q) - 0.5f) * 0.8f) * 0.1333f, sy = (q + 0.5f + (H(a, b * 5 + q, 31 + p) - 0.5f) * 0.7f) * 0.10f;
                            float d = (x - sx) * (x - sx) + (y - sy) * (y - sy);
                            if (d < best) { best = d; part = n; bx = sx; by = sy; }
                        }
                    cU = a * 0.40f + s + bx;
                    cV = b * 0.20f + by;
                    id = Pack(a, b, part);
                    break;
                }
                case WallKind.PlankH:
                case WallKind.PlankV:
                {
                    // boards split along the grain into three splinters, each ending somewhere else
                    bool flat = Kind == WallKind.PlankH;
                    float g = flat ? U : V, w = flat ? V : U, board = flat ? 0.15f : 0.143f;
                    int b = Mathf.FloorToInt(w / board);
                    float y = w / board - b;
                    y += Mathf.Sin(g * 9f + b * 1.7f) * 0.05f;
                    int q = Mathf.Clamp(Mathf.FloorToInt(y * 3f), 0, 2);
                    float len = 0.20f + 0.24f * H(b, q, 41), off = H(b, q, 42) * len, skew = (y * 3f - q - 0.5f) * 0.09f * (H(b, q, 43) < 0.5f ? 1f : -1f);
                    float t = (g - off + skew) / len;
                    int a = Mathf.FloorToInt(t);
                    float cg = (a + 0.5f) * len + off, cw = (b + (q + 0.5f) / 3f) * board;
                    cU = flat ? cg : cw;
                    cV = flat ? cw : cg;
                    id = Pack(a, b * 3 + q, q);
                    break;
                }
                default:
                {
                    // plates of cast concrete, tongues of sheet metal: cells round scattered points
                    float g = Kind == WallKind.Sheet ? 0.17f : 0.145f;
                    float x = U / g, y = V / g, best = float.MaxValue, bx = 0f, by = 0f;
                    int a0 = Mathf.FloorToInt(x), b0 = Mathf.FloorToInt(y), ba = a0, bb = b0;
                    for (int b = b0 - 1; b <= b0 + 1; b++)
                        for (int a = a0 - 1; a <= a0 + 1; a++)
                        {
                            float sx = a + 0.5f + (H(a, b, 51) - 0.5f) * 0.92f, sy = b + 0.5f + (H(a, b, 52) - 0.5f) * 0.92f;
                            float d = (x - sx) * (x - sx) + (y - sy) * (y - sy);
                            if (d < best) { best = d; ba = a; bb = b; bx = sx; by = sy; }
                        }
                    cU = bx * g;
                    cV = by * g;
                    id = Pack(ba, bb, 0);
                    break;
                }
            }
            fu = (cU - _worldU0) * _worldUs;
            fv = cV - _worldV0;
            return id;
        }

        /// <summary>The facet a cell belongs to (its middle decides).</summary>
        private int FacetId(int k)
        {
            _facet ??= new int[_nu * _nv];
            int id = _facet[k];
            if (id != 0) return id;
            id = FacetAt((k % _nu + 0.5f) * _cu, (k / _nu + 0.5f) * _cv, out _, out _);
            _facet[k] = id;
            return id;
        }

        // ------------------------------------------------------------------------------------------------ corners

        /// <summary>How far the corner between four cells is moved so that it lies on the line between their facets (metres).</summary>
        private Vector2 Corner(int x, int y)
        {
            int n = y * (_nu + 1) + x;
            if (_cornerU == null)
            {
                _cornerU = new float[(_nu + 1) * (_nv + 1)];
                _cornerV = new float[_cornerU.Length];
                for (int i = 0; i < _cornerU.Length; i++) _cornerU[i] = float.NaN;
            }
            if (!float.IsNaN(_cornerU[n])) return new Vector2(_cornerU[n], _cornerV[n]);

            int seed = _wallSeed;
            float du = 0f, dv = 0f;
            bool wood = Kind == WallKind.PlankH || Kind == WallKind.PlankV;
            bool inU = x > 0 && x < _nu, inV = y > 0 && y < _nv;
            // no facet line here: the crack wanders by up to a third of a cell
            float loose = wood ? 0.35f : 0.7f, rough = wood ? 0.004f : 0.012f;
            if (inU)
            {
                if (!(y > 0 && CrossU(x, (y - 0.25f) * _cv, (y - 0.5f) * _cv, out du)) && !(y < _nv && CrossU(x, (y + 0.25f) * _cv, (y + 0.5f) * _cv, out du)))
                    du = (H(x, y, seed) - 0.5f) * loose * _cu;
                du = Mathf.Clamp(du + (H(x, y, seed + 1) - 0.5f) * rough, -0.48f * _cu, 0.48f * _cu);
            }
            if (inV)
            {
                if (!(x > 0 && CrossV(y, (x - 0.25f) * _cu, (x - 0.5f) * _cu, out dv)) && !(x < _nu && CrossV(y, (x + 0.25f) * _cu, (x + 0.5f) * _cu, out dv)))
                    dv = (H(x, y, seed + 2) - 0.5f) * loose * _cv;
                dv = Mathf.Clamp(dv + (H(x, y, seed + 3) - 0.5f) * rough, -0.48f * _cv, 0.48f * _cv);
            }
            _cornerU[n] = du;
            _cornerV[n] = dv;
            return new Vector2(du, dv);
        }

        private bool CrossU(int x, float v, float vMid, out float d)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                float at = pass == 0 ? v : vMid, lo = (x - 0.5f) * _cu, hi = (x + 0.5f) * _cu;
                int left = FacetAt(lo, at, out _, out _);
                if (FacetAt(hi, at, out _, out _) == left) continue;
                for (int s = 0; s < 5; s++)
                {
                    float m = (lo + hi) * 0.5f;
                    if (FacetAt(m, at, out _, out _) == left) lo = m; else hi = m;
                }
                d = (lo + hi) * 0.5f - x * _cu;
                return true;
            }
            d = 0f;
            return false;
        }

        private bool CrossV(int y, float u, float uMid, out float d)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                float at = pass == 0 ? u : uMid, lo = (y - 0.5f) * _cv, hi = (y + 0.5f) * _cv;
                int low = FacetAt(at, lo, out _, out _);
                if (FacetAt(at, hi, out _, out _) == low) continue;
                for (int s = 0; s < 5; s++)
                {
                    float m = (lo + hi) * 0.5f;
                    if (FacetAt(at, m, out _, out _) == low) lo = m; else hi = m;
                }
                d = (lo + hi) * 0.5f - y * _cv;
                return true;
            }
            d = 0f;
            return false;
        }

        // ------------------------------------------------------------------------------------------------ what leaves

        /// <summary>
        /// A hole of radius <paramref name="r"/> round <paramref name="c"/>: every facet whose middle lies inside a wandering outline
        /// goes, and always the one under the middle. With <paramref name="limitR"/> no facet goes that would reach past it.
        /// </summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void CarveFacets(Vector2 c, float r, int seed, Vector2 limitC, float limitR)
        {
            float s = (seed & 1023) * 0.613f, size = FacetSize, far = r * 1.3f + size * 1.6f;
            int i0 = Mathf.Max(0, Mathf.FloorToInt((c.x - far) / _cu)), i1 = Mathf.Min(_nu - 1, Mathf.CeilToInt((c.x + far) / _cu));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((c.y - far) / _cv)), j1 = Mathf.Min(_nv - 1, Mathf.CeilToInt((c.y + far) / _cv));
            int under = FacetAt(c.x, c.y, out _, out _);
            _facetGoes.Clear();
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    int k = j * _nu + i;
                    if (!_solid[k]) continue;
                    int id = FacetId(k);
                    if (!_facetGoes.TryGetValue(id, out bool go))
                    {
                        FacetAt((i + 0.5f) * _cu, (j + 0.5f) * _cv, out float fu, out float fv);
                        Vector2 d = new Vector2(fu - c.x, fv - c.y);
                        float ang = Mathf.Atan2(d.y, d.x);
                        float reach = r * (0.76f + 0.48f * Mathf.PerlinNoise(s + Mathf.Cos(ang) * 1.6f + 5f, s * 0.3f + Mathf.Sin(ang) * 1.6f + 5f))
                                      + (H(id, seed & 0xFFFF, 61) - 0.5f) * 0.7f * size;
                        go = id == under || d.magnitude <= reach;
                        if (go && id != under && (new Vector2(fu, fv) - limitC).magnitude + size * 0.4f > limitR) go = false;
                        _facetGoes[id] = go;
                    }
                    if (go) SetEmpty(i, j);
                }
        }

        /// <summary>The solid cell a round struck: the one under the point, else the nearest of those around it (the drawn edge lies
        /// up to half a cell from the cells' own).</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private bool SolidNear(Vector2 p, out int i, out int j)
        {
            i = Mathf.Clamp(Mathf.FloorToInt(p.x / _cu), 0, _nu - 1);
            j = Mathf.Clamp(Mathf.FloorToInt(p.y / _cv), 0, _nv - 1);
            if (_solid[j * _nu + i]) return true;
            float best = float.MaxValue;
            int bi = -1, bj = -1;
            for (int y = Mathf.Max(0, j - 1); y <= Mathf.Min(_nv - 1, j + 1); y++)
                for (int x = Mathf.Max(0, i - 1); x <= Mathf.Min(_nu - 1, i + 1); x++)
                {
                    if (!_solid[y * _nu + x]) continue;
                    float du = (x + 0.5f) * _cu - p.x, dv = (y + 0.5f) * _cv - p.y, d = du * du + dv * dv;
                    if (d < best) { best = d; bi = x; bj = y; }
                }
            if (bi < 0) return false;
            i = bi;
            j = bj;
            return true;
        }

        /// <summary>A round at the edge of a hole: the facet it struck counts it and breaks out when it has had enough.</summary>
        private void FacetHit(Vector2 p, Vector2 limitC, float limitR)
        {
            if (!SolidNear(p, out int i, out int j)) return;
            int id = FacetId(j * _nu + i);
            _facetHits.TryGetValue(id, out byte hits);
            int need = Kind == WallKind.Brick || Kind == WallKind.Render || Kind == WallKind.PlankH || Kind == WallKind.PlankV ? 2 : Kind == WallKind.Block ? 3 : 4;
            if (++hits < need) { _facetHits[id] = hits; return; }
            _facetHits.Remove(id);
            FacetAt((i + 0.5f) * _cu, (j + 0.5f) * _cv, out float fu, out float fv);
            if ((new Vector2(fu, fv) - limitC).magnitude > limitR) return;
            EmptyFacet(id, i, j);
            // bricks: every second time the other half comes out with it
            if (Bricked && H(id, _wallSeed, 81) < 0.5f && (new Vector2(fu, fv) - limitC).magnitude + 0.12f <= limitR) EmptyFacet(((id - 1) ^ 1) + 1, i, j);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void EmptyFacet(int id, int i, int j)
        {
            int ru = Mathf.CeilToInt(0.46f / _cu), rv = Mathf.CeilToInt((Kind == WallKind.PlankV ? 0.46f : 0.25f) / _cv);
            for (int y = Mathf.Max(0, j - rv); y <= Mathf.Min(_nv - 1, j + rv); y++)
                for (int x = Mathf.Max(0, i - ru); x <= Mathf.Min(_nu - 1, i + ru); x++)
                    if (_solid[y * _nu + x] && FacetId(y * _nu + x) == id) SetEmpty(x, y);
        }

        private readonly HashSet<int> _loose = new HashSet<int>();

        /// <summary>The new edge round something that fell: single facets break out of it, now and then a second one behind.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private void RoughenFacets(int a0, int a1, int b0, int b1)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                _loose.Clear();
                float share = pass == 0 ? 0.30f : 0.14f;
                for (int j = b0; j <= b1; j++)
                    for (int i = a0; i <= a1; i++)
                    {
                        int k = j * _nu + i;
                        if (!_solid[k]) continue;
                        bool rim = (i > 0 && !_solid[k - 1]) || (i < _nu - 1 && !_solid[k + 1]) || (j > 0 && !_solid[k - _nu]) || (j < _nv - 1 && !_solid[k + _nu]);
                        if (!rim) continue;
                        int id = FacetId(k);
                        if (H(id, _fallNo, 71 + pass) < share) _loose.Add(id);
                    }
                if (_loose.Count == 0) continue;
                for (int j = b0; j <= b1; j++)
                    for (int i = a0; i <= a1; i++)
                        if (_solid[j * _nu + i] && _loose.Contains(FacetId(j * _nu + i))) SetEmpty(i, j);
            }
        }
    }
}
