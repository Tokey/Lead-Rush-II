using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B424 (owner 12-29: "The holes in the screenshot looks like regular holes, not bullet holes."). What a hole is known by is what lies
    /// round a small round opening. Tin: a dimple (normals), a thin rim of bare steel, the grey smear of the bullet and a ring where the
    /// paint flaked off; where the round left, petals bent out. Wood: a small dark hole with a crushed rim and cracks along the grain; where
    /// it left, a long pale scar with standing splinters. The patch round the opening is own geometry on the skin with pictures of its own;
    /// its inner edge is the opening that is seen, the skin underneath is cut a little wider.
    /// </summary>
    public static partial class LR2SheetWalls
    {
        private const int Around = 24, TinStrips = 16;
        private static Material s_tinHole, s_woodHole;
        private static Texture2D s_tinHoleMap, s_tinHoleMask, s_woodHoleMap, s_woodHoleMask;

        /// <summary>Radius of the opening that is seen on the entry or the exit skin.</summary>
        private static float Opening(Hole h, bool exit, bool wood)
        {
            if (h.kind == Dent) return 0f;
            if (!wood) return exit ? h.r * 1.12f : h.r;
            float r = h.kind == Fragment ? Mathf.Clamp(h.r, 0.0018f, 0.008f) : Mathf.Clamp(h.r * 0.75f, 0.0032f, 0.0042f);
            return exit ? r * 1.15f : r;
        }

        /// <summary>A slanted round leaves an oval: its long axis on the sheet, and how much longer than wide (up to 3).</summary>
        private static float Oval(Hole h, float gap, out Vector2 axis)
        {
            var d = new Vector2(h.du, h.dv);
            float m = d.magnitude;
            axis = m > 0.004f ? d / m : Vector2.right;
            return Mathf.Min(3f, Mathf.Sqrt(1f + m * m / (gap * gap)));
        }

        public sealed partial class Panel
        {
            private struct PV { public Vector2 q; public Vector3 at, n; public Vector2 uv; }
            private struct Near { public Vector2 c, axis; public float r, k; }
            private static readonly List<Near> s_near = new List<Near>(8);
            private static readonly PV[] s_ring = new PV[(Around + 1) * 5];
            private static readonly PV[] s_cutPoly = new PV[8];

            private Vector3 SurfaceNormal(float u)
            {
                float slope = wood ? 0f : Wave * Mathf.PI / (2f * Quarter) * Mathf.Cos(u * Mathf.PI / (2f * Quarter));
                return (normal - along * slope).normalized * _s;
            }

            private PV At(float cu, float cv, Vector2 off, float lift, float tilt)
            {
                float u = Mathf.Clamp(cu + off.x, u0 + 0.002f, u1 - 0.002f), v = Mathf.Clamp(cv + off.y, v0 + 0.002f, v1 - 0.002f);
                Vector3 radial = (along * off.x + Vector3.up * off.y).normalized;
                return new PV { q = new Vector2(u, v), at = Surface(u, v, _s, lift), n = (SurfaceNormal(u) - radial * tilt).normalized };
            }

            /// <summary>Metres to the nearest other opening or torn edge; the patch of one hole must not cover another one.</summary>
            private float Uncovered(Vector2 q)
            {
                float best = 1f;
                for (int i = 0; i < s_near.Count; i++)
                {
                    var n = s_near[i];
                    Vector2 d = q - n.c;
                    float a = (d.x * n.axis.x + d.y * n.axis.y) / n.k, b = d.y * n.axis.x - d.x * n.axis.y;
                    best = Mathf.Min(best, Mathf.Sqrt(a * a + b * b) - n.r);
                }
                if (_cellsHere) best = Mathf.Min(best, cells.GoneDistance(q.x, q.y) - 0.002f);
                return best;
            }

            private void Triangle(PV a, PV b, PV c)
            {
                if (s_near.Count == 0 && !_cellsHere) { Put(a, b, c); return; }
                float fa = Uncovered(a.q), fb = Uncovered(b.q), fc = Uncovered(c.q);
                if (fa >= 0f && fb >= 0f && fc >= 0f) { Put(a, b, c); return; }
                int n = 0;
                Keep(a, fa, b, fb, ref n); Keep(b, fb, c, fc, ref n); Keep(c, fc, a, fa, ref n);
                for (int i = 2; i < n; i++) Put(s_cutPoly[0], s_cutPoly[i - 1], s_cutPoly[i]);
            }

            private static void Keep(PV x, float fx, PV y, float fy, ref int n)
            {
                if (fx >= 0f) s_cutPoly[n++] = x;
                if (fx >= 0f == fy >= 0f) return;
                float t = fx / (fx - fy);
                s_cutPoly[n++] = new PV { q = Vector2.Lerp(x.q, y.q, t), at = Vector3.Lerp(x.at, y.at, t), n = Vector3.Lerp(x.n, y.n, t).normalized, uv = Vector2.Lerp(x.uv, y.uv, t) };
            }

            private void Put(PV a, PV b, PV c)
            {
                int at = _p.v.Count;
                Add(a); Add(b); Add(c);
                Index(_p.hole, at, at + 1, at + 2);
            }

            private void Add(in PV x)
            {
                _p.v.Add(x.at); _p.n.Add(x.n); _p.uv.Add(x.uv);
                _p.t.Add(new Vector4(along.x, along.y, along.z, _s));
            }

            private void Join(int rings)
            {
                for (int j = 0; j + 1 < rings; j++)
                    for (int i = 0; i < Around; i++)
                    {
                        int a = j * (Around + 1) + i, b = a + Around + 1;
                        Triangle(s_ring[a], s_ring[b], s_ring[b + 1]);
                        Triangle(s_ring[a], s_ring[b + 1], s_ring[a + 1]);
                    }
            }

            private void Dress(Hole h, float lo, float hi, float a, float b)
            {
                bool exit = _s != h.face;
                if (h.kind == Dent && exit || !Shown(h)) return;
                On(h, _s, out float cu, out float cv, out _);
                if (cu < lo || cu >= hi || cv < a || cv >= b || cu < u0 || cu > u1 || cv < v0 || cv > v1) return;
                if (cells != null && cells.GoneDistance(cu, cv) < 0.004f) return;
                _cellsHere = cells != null && cells.GoneIn(cu - 0.09f, cv - 0.13f, cu + 0.09f, cv + 0.13f);
                s_near.Clear();
                float gap = 2f * SkinAt, r0 = Opening(h, exit, wood);
                foreach (var o in holes)
                {
                    if (o == h || o.kind == Dent || !Shown(o)) continue;
                    On(o, _s, out float ou, out float ov, out _);
                    if ((ou - cu) * (ou - cu) > 0.01f || (ov - cv) * (ov - cv) > 0.02f) continue;
                    float ok = Oval(o, gap, out Vector2 oa), or = Opening(o, _s != o.face, wood);
                    s_near.Add(new Near { c = new Vector2(ou, ov), axis = oa, r = or, k = ok });
                    // less than 6 mm of metal between two openings tears
                    float between = Mathf.Sqrt((ou - cu) * (ou - cu) + (ov - cv) * (ov - cv)) - or - r0;
                    if (!wood && between > 0f && between < 0.006f)
                        s_near.Add(new Near { c = new Vector2((ou + cu) * 0.5f, (ov + cv) * 0.5f), axis = new Vector2(ou - cu, ov - cv).normalized, r = Mathf.Min(or, r0) * 0.45f, k = 2.5f });
                }
                if (wood) Splintered(h, exit, cu, cv, r0, gap); else Punched(h, exit, cu, cv, r0, gap);
            }

            // -------------------------------------------------------------------------------------------- tin

            private void Punched(Hole h, bool exit, float cu, float cv, float r0, float gap)
            {
                int seed = h.seed + _s;
                float k = Oval(h, gap, out Vector2 e1);
                var e2 = new Vector2(-e1.y, e1.x);
                bool dent = h.kind == Dent, torn = h.kind == Fragment;
                float size = dent ? h.r : r0;
                float wide = exit ? Mathf.Lerp(1.7f, 2.3f, CellWall.Hash01(1, 1, seed)) : Mathf.Lerp(2.3f, 3.6f, CellWall.Hash01(1, 1, seed));
                float deep = exit ? -0.0016f : 0.0030f, dimple = Mathf.Max(size * 3.5f, size + 0.012f);
                float lift = 0.0013f + (seed & 15) * 0.00002f;
                int strip = (exit ? TinStrips / 2 : 0) + ((seed >> 4) & 7);
                for (int i = 0; i <= Around; i++)
                {
                    int w = i % Around;
                    // vertex i sits at the same angle on the wall for every hole (from its run towards its top): the picture's
                    // light and shadow stay above and below also on a slanted hit
                    float ang = w * Mathf.PI * 2f / Around - Mathf.Atan2(e1.y, e1.x), x = Mathf.Cos(ang), y = Mathf.Sin(ang);
                    float ri = r0 * (torn ? Corner(seed, w) : 0.93f + 0.14f * CellWall.Hash01(w, 3, seed));
                    // the flaked paint: a few lobes, and a jagged edge on them
                    float lobe = Mathf.PerlinNoise(x * 1.4f + (seed & 255) * 0.37f, y * 1.4f + 3f);
                    float ro = Mathf.Max(torn ? size * 1.4f + 0.004f : size + 0.0055f, size * wide * (0.45f + 0.9f * lobe + 0.45f * Mathf.PerlinNoise(x * 3.7f + (seed & 127), y * 3.7f)));
                    for (int j = 0; j < 5; j++)
                    {
                        float rho = j == 0 ? ri : j == 1 ? ri + 0.0014f : j == 2 ? ri + 0.0040f : j == 3 ? (ri + 0.0040f + ro) * 0.5f : ro;
                        float stretch = (k - 1f) * r0 * Mathf.Clamp01(1f - (rho - ri) / 0.02f);
                        Vector2 off = e1 * (x * (rho + stretch)) + e2 * (y * rho);
                        float q = Mathf.Clamp01((rho - r0) / (dimple - r0));
                        var p = At(cu, cv, off, lift, 2f * deep * (1f - q) / (dimple - r0));
                        float t = j == 0 ? 0.03f : j == 1 ? 0.22f : j == 2 ? 0.46f : j == 3 ? 0.72f : 0.97f;
                        p.uv = new Vector2(i / (float)Around, (strip + t) / TinStrips);
                        s_ring[j * (Around + 1) + i] = p;
                    }
                }
                Join(5);
                if (!exit || dent) return;
                var rnd = new System.Random(h.seed + 17);
                float Rand(float x0, float x1) => x0 + (x1 - x0) * (float)rnd.NextDouble();
                Vector3 look = normal * _s;
                int petals = torn ? 2 + rnd.Next(3) : 4 + rnd.Next(3);
                float turn = Rand(0f, 6.28f);
                for (int i = 0; i < petals; i++)
                {
                    float ang = turn + i * Mathf.PI * 2f / petals + Rand(-0.2f, 0.2f), half = Mathf.PI / petals * Rand(0.55f, 0.85f);
                    float len = Mathf.Clamp(r0 * Rand(1.2f, 2.4f), 0.005f, 0.012f), bend = Rand(0.55f, 1.1f);
                    Vector3 P(float t, float out_, float up)
                    {
                        Vector2 off = e1 * (Mathf.Cos(t) * (r0 + out_ + (k - 1f) * r0)) + e2 * (Mathf.Sin(t) * (r0 + out_));
                        return Surface(Mathf.Clamp(cu + off.x, u0, u1), Mathf.Clamp(cv + off.y, v0, v1), _s, lift + up);
                    }
                    Vector3 b0 = P(ang - half, 0f, 0f), b1 = P(ang + half, 0f, 0f);
                    Vector3 m0 = P(ang - half * 0.5f, len * 0.18f, len * bend * 0.6f), m1 = P(ang + half * 0.5f, len * 0.18f, len * bend * 0.6f);
                    Vector3 tip = P(ang + Rand(-0.15f, 0.15f), len * 0.55f, len * bend);
                    Loose(b0, b1, m1, look); Loose(b0, m1, m0, look); Loose(m0, m1, tip, look);
                }
            }

            /// <summary>The outline of a fragment: seven corners, straight between them.</summary>
            private static float Corner(int seed, int w)
            {
                float at = w * 7f / Around;
                int i = (int)at;
                return Mathf.Lerp(0.55f + 0.8f * CellWall.Hash01(i % 7, 9, seed), 0.55f + 0.8f * CellWall.Hash01((i + 1) % 7, 9, seed), at - i);
            }

            // -------------------------------------------------------------------------------------------- wood

            private void Splintered(Hole h, bool exit, float cu, float cv, float r0, float gap)
            {
                int seed = h.seed + _s;
                float k = Oval(h, gap, out Vector2 e1);
                var e2 = new Vector2(-e1.y, e1.x);
                float big = Mathf.Clamp(h.r / 0.0048f, 0.6f, 1.3f);
                float hw = exit ? Mathf.Lerp(0.008f, 0.015f, CellWall.Hash01(2, 1, seed)) * big : r0 * Mathf.Lerp(2.6f, 3.4f, CellWall.Hash01(2, 1, seed));
                float hl = exit ? Mathf.Lerp(0.025f, 0.055f, CellWall.Hash01(3, 1, seed)) * big : hw * 1.45f;
                float shift = exit ? hl * (CellWall.Hash01(4, 1, seed) - 0.5f) * 0.7f : 0f;
                float lift = 0.0009f + (seed & 15) * 0.00002f;
                int cell = (exit ? 8 : 0) + ((seed >> 4) & 7);
                for (int i = 0; i <= Around; i++)
                {
                    int w = i % Around;
                    float ang = w * Mathf.PI * 2f / Around, x = Mathf.Cos(ang), y = Mathf.Sin(ang);
                    float ri = r0 * (0.88f + 0.24f * CellWall.Hash01(w, 3, seed));
                    // splinters end in points along the grain
                    float spike = exit && (w & 1) == 1 ? 0.62f + 0.3f * CellWall.Hash01(w, 6, seed) : 1f;
                    float ox = x * hw * (exit ? 0.55f + 0.6f * CellWall.Hash01(w, 4, seed) : 0.75f + 0.45f * CellWall.Hash01(w, 4, seed));
                    float oy = y * hl * spike * (0.75f + 0.35f * CellWall.Hash01(w, 5, seed)) + shift * Mathf.Abs(y);
                    Vector2 open = e1 * (x * (ri + (k - 1f) * r0)) + e2 * (y * ri);
                    for (int j = 0; j < 3; j++)
                    {
                        Vector2 off = j == 0 ? open : j == 1 ? Vector2.Lerp(open, new Vector2(ox, oy), 0.45f) : new Vector2(ox, oy);
                        var p = At(cu, cv, off, lift, j == 0 && !exit ? 0.7f : 0f);
                        float px = Mathf.Clamp(0.5f + off.x / (hw * 2.4f), 0.02f, 0.98f), py = Mathf.Clamp(0.5f + off.y / (hl * 2.4f), 0.02f, 0.98f);
                        p.uv = new Vector2((cell % 4 + px) / 4f, (cell / 4 + py) / 4f);
                        s_ring[j * (Around + 1) + i] = p;
                    }
                }
                Join(3);
                var rnd = new System.Random(h.seed + 17 + _s);
                float Rand(float x0, float x1) => x0 + (x1 - x0) * (float)rnd.NextDouble();
                Vector3 look = normal * _s;
                if (!exit)
                {
                    // a short crack or two along the grain: dark slivers with the colour of the middle of the hole
                    var dark = new Vector2((cell % 4 + 0.5f) / 4f, (cell / 4 + 0.5f) / 4f);
                    int cracks = 1 + rnd.Next(2);
                    for (int i = 0; i < cracks; i++)
                    {
                        float way = (i == 0) == ((seed & 1) == 0) ? 1f : -1f, x = Rand(-0.6f, 0.6f) * r0;
                        float length = Rand(0.012f, 0.038f) * big;
                        var p0 = At(cu, cv, new Vector2(x - 0.0007f, way * r0 * 0.8f), lift + 0.0004f, 0f);
                        var p1 = At(cu, cv, new Vector2(x + 0.0007f, way * r0 * 0.8f), lift + 0.0004f, 0f);
                        var p2 = At(cu, cv, new Vector2(x + Rand(-0.003f, 0.003f), way * (r0 + length)), lift + 0.0004f, 0f);
                        p0.uv = p1.uv = p2.uv = dark;
                        Triangle(p0, p1, p2);
                    }
                    return;
                }
                int splinters = 3 + rnd.Next(3);
                for (int i = 0; i < splinters; i++)
                {
                    float way = (i & 1) == 0 ? 1f : -1f, x = Rand(-0.6f, 0.6f) * hw, wd = Rand(0.0012f, 0.003f);
                    float foot = way * Mathf.Max(r0, hl * Rand(0.2f, 0.75f)), length = Rand(0.012f, 0.035f) * big;
                    Vector3 P(float dx, float dy, float up) => Surface(Mathf.Clamp(cu + dx, u0, u1), Mathf.Clamp(cv + dy, v0, v1), _s, lift + up);
                    // torn loose at the end away from the hole or at the hole's side
                    bool inward = (i & 2) != 0;
                    float from = inward ? foot : way * r0, to = inward ? from - way * length * 0.6f : from + way * length;
                    float gx = (cell % 4 + Rand(0.25f, 0.7f)) / 4f, gy = (cell / 4 + 0.2f) / 4f;
                    Splinter(P(x - wd, from, 0f), P(x + wd, from, 0f), P(x + Rand(-0.006f, 0.006f), to, Rand(0.004f, 0.015f)), look,
                        new Vector2(gx, gy), new Vector2(gx + 0.02f, gy), new Vector2(gx + 0.01f, gy + 0.15f));
                }
            }
        }

        public sealed partial class Panel
        {
            private void Splinter(Vector3 a, Vector3 b, Vector3 c, Vector3 look, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                for (int side = 1; side >= -1; side -= 2)
                {
                    Vector3 n = Vector3.Cross(b - a, c - a).normalized * side;
                    if (Vector3.Dot(n, look) < 0f) n = (n + look * 0.7f).normalized;
                    int at = _p.v.Count;
                    _p.v.Add(a); _p.v.Add(side > 0 ? b : c); _p.v.Add(side > 0 ? c : b);
                    _p.uv.Add(ua); _p.uv.Add(side > 0 ? ub : uc); _p.uv.Add(side > 0 ? uc : ub);
                    for (int i = 0; i < 3; i++) { _p.n.Add(n); _p.t.Add(new Vector4(along.x, along.y, along.z, 1f)); }
                    _p.hole.Add(at); _p.hole.Add(at + 1); _p.hole.Add(at + 2);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ pictures round the openings

        private static Texture2D Picture(Color32[] px, int w, int h, bool linear, string name)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear) { name = name, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, anisoLevel = 8, hideFlags = HideFlags.DontSave };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        private static Task<Color32[][]> s_holePixels;

        /// <summary>The pictures round the openings are computed beside the game, begun with the first scene, so that a map load does not
        /// wait for them.</summary>
        internal static void BeginHolePictures()
        {
            if (s_holePixels == null) s_holePixels = Task.Run(HolePixels);
        }

        private static void PaintHoles()
        {
            BeginHolePictures();
            var px = s_holePixels.Result;
            s_tinHoleMap = Picture(px[0], 512, 64 * TinStrips, false, "B424 tin holes");
            s_tinHoleMask = Picture(px[1], 512, 64 * TinStrips, true, "B424 tin holes mask");
            s_woodHoleMap = Picture(px[2], 1024, 1024, false, "B424 wood holes");
            s_woodHoleMask = Picture(px[3], 1024, 1024, true, "B424 wood holes mask");
        }

        private static Color32[][] HolePixels()
        {
            const int W = 512, H = 64;
            var map = new Color32[W * H * TinStrips]; var mask = new Color32[W * H * TinStrips];
            for (int strip = 0; strip < TinStrips; strip++)
            {
                bool exit = strip >= TinStrips / 2;
                var rnd = new System.Random(1000 + strip);
                var cracks = new float[3];
                for (int i = 0; i < 3; i++) cracks[i] = (float)rnd.NextDouble();
                for (int y = 0; y < H; y++)
                {
                    float t = (y + 0.5f) / H;
                    for (int x = 0; x < W; x++)
                    {
                        float a = x / (float)W;
                        // round in a circle, so that the noise closes on itself
                        float cx = Mathf.Cos(a * 6.2832f), cy = Mathf.Sin(a * 6.2832f);
                        float n = Mathf.PerlinNoise(cx * 9f + strip * 5.3f + t * 3f, cy * 9f + t * 5f);
                        float m = Mathf.PerlinNoise(cx * 3f + strip * 2.1f, cy * 3f + t * 2.5f);
                        float fine = Mathf.PerlinNoise(x * 0.23f + strip * 17f, y * 0.23f);
                        // the angle runs from the wall's run towards its top: the upper wall of a dent looks down and is dark, the lower
                        // one looks up and is bright. Without that the ring reads as a flat washer round a bead
                        float up = Mathf.Sin(a * 6.2832f);
                        Color c; float metal, smooth;
                        Color steel = new Color(0.40f, 0.39f, 0.37f) * (0.7f + 0.6f * fine);
                        Color lead = new Color(0.035f, 0.035f, 0.040f) * (0.6f + 0.8f * fine);
                        float rim = 0.10f + (n - 0.5f) * 0.16f;
                        if (!exit)
                        {
                            float flaked = 0.56f + (m - 0.5f) * 0.45f;
                            if (t < rim && m > 0.40f) { c = steel; metal = 0.9f; smooth = 0.42f; }
                            else if (t < flaked)
                            {
                                // the grey-black smear of the bullet, thinning outwards to scraped metal
                                float smear = Mathf.Clamp01((flaked - t) * 3.2f + (fine - 0.5f) * 0.6f);
                                c = Color.Lerp(steel * 0.55f, lead, smear);
                                metal = 0.45f; smooth = 0.30f;
                            }
                            else
                            {
                                // the paint is off: primer and dull zinc, rust where it had crept under
                                c = Color.Lerp(new Color(0.33f, 0.32f, 0.29f), new Color(0.19f, 0.16f, 0.13f), Mathf.Clamp01((n - 0.45f) * 3f)) * (0.75f + 0.5f * fine);
                                if (m * 0.6f + fine * 0.4f > 0.64f) c = new Color(0.17f, 0.09f, 0.045f) * (0.8f + 0.4f * fine);
                                metal = 0.15f; smooth = 0.22f;
                            }
                            c *= 1f - up * (t < flaked ? 0.62f : 0.2f);
                            // the paint left standing throws a thin shadow on the upper side and catches light on the lower
                            if (t > 0.90f) { c *= up > 0f ? 0.3f : 0.75f; metal = 0.1f; smooth = 0.15f; }
                        }
                        else
                        {
                            // where it left: bright torn steel right at the edge, shadow between the petals, paint cracked off round it
                            if (t < rim + 0.04f) { c = steel * 1.15f; metal = 0.9f; smooth = 0.45f; }
                            else if (t < 0.45f + (m - 0.5f) * 0.3f) { c = lead * 1.6f; metal = 0.4f; smooth = 0.25f; }
                            else { c = Color.Lerp(new Color(0.34f, 0.33f, 0.30f), new Color(0.17f, 0.11f, 0.075f), Mathf.Clamp01((n - 0.4f) * 3f)) * (0.75f + 0.5f * fine); metal = 0.2f; smooth = 0.22f; }
                            c *= 1f + up * 0.25f;
                            if (t > 0.92f) c *= 0.55f;
                        }
                        for (int i = 0; i < 3; i++)
                        {
                            float off = Mathf.Abs(Mathf.Repeat(a - cracks[i] + (Mathf.PerlinNoise(t * 9f, i * 3f + strip) - 0.5f) * 0.05f + 0.5f, 1f) - 0.5f);
                            if (t > 0.3f && off < 0.006f * (1.2f - t) + 0.0015f) { c *= 0.35f; smooth = 0.12f; metal = 0.1f; }
                        }
                        c.a = 1f;
                        int at = (strip * H + y) * W + x;
                        map[at] = c;
                        mask[at] = new Color(metal, 1f, 0f, smooth);
                    }
                }
            }

            const int C = 256, S = C * 4;
            var wm = new Color32[S * S]; var wk = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int cell = y / C * 4 + x / C;
                    bool exit = cell >= 8;
                    float px = (x % C + 0.5f) / C - 0.5f, py = (y % C + 0.5f) / C - 0.5f;
                    float fibre = Mathf.PerlinNoise(px * 38f + cell * 7f + Mathf.PerlinNoise(px * 6f, py * 3f) * 3f, py * 3.5f);
                    float fine = Mathf.PerlinNoise(x * 0.31f, y * 0.07f + cell);
                    float rho = Mathf.Sqrt(px * px + py * py);
                    Color c;
                    if (exit)
                    {
                        c = Color.Lerp(new Color(0.52f, 0.37f, 0.21f), new Color(0.74f, 0.58f, 0.37f), Mathf.Clamp01((fibre - 0.3f) * 2.2f)) * (0.85f + 0.3f * fine);
                        c = Color.Lerp(c, new Color(0.24f, 0.15f, 0.08f), Mathf.Clamp01((0.28f - fibre) * 6f));
                        c = Color.Lerp(c, new Color(0.10f, 0.06f, 0.035f), Mathf.Clamp01((0.11f - rho) * 14f));
                        c = Color.Lerp(c, new Color(0.30f, 0.21f, 0.12f), Mathf.Clamp01((Mathf.Abs(px) - 0.27f) * 7f));
                    }
                    else
                    {
                        float q = rho + (fibre - 0.5f) * 0.18f;
                        c = Color.Lerp(new Color(0.045f, 0.030f, 0.020f), new Color(0.13f, 0.085f, 0.05f), Mathf.Clamp01((q - 0.17f) * 9f));
                        c = Color.Lerp(c, Color.Lerp(new Color(0.16f, 0.11f, 0.07f), new Color(0.40f, 0.30f, 0.18f), Mathf.Clamp01((fibre - 0.45f) * 3f)), Mathf.Clamp01((q - 0.27f) * 9f));
                        c *= 0.8f + 0.4f * fine;
                    }
                    c.a = 1f;
                    wm[y * S + x] = c;
                    wk[y * S + x] = new Color(0f, 1f, 0f, exit ? 0.16f : 0.08f);
                }
            return new[] { map, mask, wm, wk };
        }
    }
}
