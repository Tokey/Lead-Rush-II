using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B424 (owner 12-29: "The holes in the screenshot looks like regular holes, not bullet holes."; third look: "Tin entry at 0.4 m looks like
    /// a paper flower pasted on; tin exit like a bottle cap"). Tin: the sheet itself is pushed in round the opening, a smooth dent of the
    /// sheet's own picture whose shade runs out into it without a line; on it an angular patch where the paint flaked off to bare metal, with
    /// loose flecks round it, a thin uneven bright rim, a soft dark in the dent; where the round left, four to six unequal petals of torn
    /// steel stand out of the bulge. Wood: a small dark hole with a crushed rim and cracks along the grain; where it left, a long pale scar
    /// with standing splinters.
    /// </summary>
    public static partial class LR2SheetWalls
    {
        private const int Around = 20, Rings = 6, Cells = 4;
        private static Material s_tinHole, s_woodHole;
        private static Texture2D s_tinHoleMap, s_tinHoleMask, s_woodHoleMap, s_woodHoleMask;

        /// <summary>Radius of the opening that is seen on the entry or the exit side.</summary>
        private static float Opening(Hole h, bool exit, bool wood)
        {
            if (h.kind == Dent) return 0f;
            if (!wood) return h.r;
            float r = h.kind == Fragment ? Mathf.Clamp(h.r, 0.0018f, 0.008f) : Mathf.Clamp(h.r * 0.82f, 0.0036f, 0.0046f);
            return exit ? r * 1.15f : r;
        }

        /// <summary>How far round a hole the tin is pushed in, and how deep.</summary>
        private static float DishRadius(Hole h) => h.kind == Dent ? h.r * 1.6f + 0.012f : h.kind == Fragment ? h.r * 1.5f + 0.010f : h.r * 2.2f + 0.0095f;
        private static float DishDepth(Hole h) => h.kind == Dent ? 0.003f + h.r * 0.25f : Mathf.Lerp(0.0036f, 0.0056f, CellWall.Hash01(8, 1, h.seed)) * (h.kind == Fragment ? 0.7f : 1f);

        /// <summary>A slanted round leaves an oval: its long axis on the sheet, and how much longer than wide (up to 3).</summary>
        private static float Oval(Hole h, float gap, out Vector2 axis)
        {
            var d = new Vector2(h.du, h.dv);
            float m = d.magnitude;
            axis = m > 0.004f ? d / m : Vector2.right;
            return Mathf.Min(3f, Mathf.Sqrt(1f + m * m / (gap * gap)));
        }

        /// <summary>A point of a picture of the tin's atlas (4 by 4 pictures, each 5 cm wide), metres from its middle.</summary>
        private static Vector2 SwatchAt(int cell, Vector2 off)
            => new Vector2((cell % Cells + 0.5f + Mathf.Clamp(off.x / 0.05f, -0.47f, 0.47f)) / Cells, (cell / Cells + 0.5f + Mathf.Clamp(off.y / 0.05f, -0.47f, 0.47f)) / Cells);

        public sealed partial class Panel
        {
            private struct PV { public Vector2 q; public Vector3 at, n; public Vector2 uv; }
            private struct Near { public Vector2 c, axis; public float r, k; public bool only; }
            private static readonly List<Near> s_near = new List<Near>(8);
            private static readonly PV[] s_ring = new PV[(Around + 1) * Rings];
            private static readonly PV[] s_cutPoly = new PV[10];
            private Vector2 _own;               // the hole that is dressed now

            // ------------------------------------------------------------------ the dents of the holes here

            private struct Dip { public Vector2 c, axis; public float r0, rd, k, h; }
            private static readonly List<Dip> s_dips = new List<Dip>(8);

            /// <summary>How far the sheet is pushed out of its place at a point (along the normal), and the slope of it.</summary>
            private static float DipAt(float u, float v, out Vector2 slope)
            {
                float best = 0f; slope = Vector2.zero;
                for (int i = 0; i < s_dips.Count; i++)
                {
                    var d = s_dips[i];
                    float dx = u - d.c.x, dy = v - d.c.y, a = (dx * d.axis.x + dy * d.axis.y) / d.k, b = dy * d.axis.x - dx * d.axis.y;
                    float rho = Mathf.Sqrt(a * a + b * b);
                    if (rho >= d.rd) continue;
                    float q = Mathf.Clamp01((rho - d.r0) / (d.rd - d.r0)), left = 1f - q, f = d.h * left * left * Mathf.Sqrt(left);
                    if (Mathf.Abs(f) <= Mathf.Abs(best)) continue;
                    best = f;
                    if (rho < 1e-5f) { slope = Vector2.zero; continue; }
                    float g = -2.5f * d.h * left * Mathf.Sqrt(left) / (d.rd - d.r0) / rho;
                    if (d.r0 <= 0f) g *= Mathf.Clamp01(rho / (d.rd * 0.3f));
                    a = a * g / d.k; b *= g;
                    slope = new Vector2(a * d.axis.x - b * d.axis.y, a * d.axis.y + b * d.axis.x);
                }
                return best;
            }

            private float _plane; private bool _onTimber, _grainU;      // a hole in a timber lies on a flat face

            private Vector3 Put(float u, float v, float lift)
                => _onTimber ? At(u, v, _plane + _s * lift) : wood ? Surface(u, v, _s, lift) : At(u, v, SurfaceT(u, v, _s, lift) + DipAt(u, v, out _));

            private PV Point(float cu, float cv, Vector2 off, float lift, float tilt = 0f)
            {
                float u = Mathf.Clamp(cu + off.x, u0 + 0.002f, u1 - 0.002f), v = Mathf.Clamp(cv + off.y, v0 + 0.002f, v1 - 0.002f);
                if (_onTimber || wood)
                {
                    if (!_onTimber)
                    {
                        // it stays on its board
                        int k = ColumnAt(lie ? _own.y : _own.x);
                        float lo = _col[k] + _gl[k] + 0.0005f, hi = _col[k + 1] - _gr[k] - 0.0005f;
                        if (lie) v = Mathf.Clamp(v, lo, hi); else u = Mathf.Clamp(u, lo, hi);
                    }
                    Vector3 radial = (along * off.x + Vector3.up * off.y).normalized;
                    return new PV { q = new Vector2(u, v), at = Put(u, v, lift), n = (normal * _s - radial * tilt).normalized };
                }
                float dip = DipAt(u, v, out Vector2 g);
                float slope = Wave * Mathf.PI / (2f * Quarter) * Mathf.Cos(u * Mathf.PI / (2f * Quarter));
                return new PV { q = new Vector2(u, v), at = At(u, v, SurfaceT(u, v, _s, lift) + dip), n = (normal - along * (slope + g.x) - Vector3.up * g.y).normalized * _s };
            }

            /// <summary>Metres to the nearest other opening or torn edge, and to the line half way to the next hole: the dent of one hole does not
            /// lie on that of another.</summary>
            private float Uncovered(Vector2 q)
            {
                float best = 1f;
                for (int i = 0; i < s_near.Count; i++)
                {
                    var n = s_near[i];
                    Vector2 d = q - n.c;
                    if (!n.only) best = Mathf.Min(best, (d.magnitude - (q - _own).magnitude) * 0.5f + 0.0002f);
                    float a = (d.x * n.axis.x + d.y * n.axis.y) / n.k, b = d.y * n.axis.x - d.x * n.axis.y;
                    best = Mathf.Min(best, Mathf.Sqrt(a * a + b * b) - n.r);
                }
                if (_cellsHere) best = Mathf.Min(best, cells.GoneSoft(q.x, q.y));
                return best;
            }

            private void Triangle(PV a, PV b, PV c, int into)
            {
                if (s_near.Count == 0 && !_cellsHere) { Put(a, b, c, into); return; }
                float fa = Uncovered(a.q), fb = Uncovered(b.q), fc = Uncovered(c.q);
                if (fa >= 0f && fb >= 0f && fc >= 0f) { Put(a, b, c, into); return; }
                int n = 0;
                Keep(a, fa, b, fb, ref n); Keep(b, fb, c, fc, ref n); Keep(c, fc, a, fa, ref n);
                for (int i = 2; i < n; i++) Put(s_cutPoly[0], s_cutPoly[i - 1], s_cutPoly[i], into);
            }

            private static void Keep(PV x, float fx, PV y, float fy, ref int n)
            {
                if (fx >= 0f) s_cutPoly[n++] = x;
                if (fx >= 0f == fy >= 0f) return;
                float t = fx / (fx - fy);
                s_cutPoly[n++] = new PV { q = Vector2.Lerp(x.q, y.q, t), at = Vector3.Lerp(x.at, y.at, t), n = Vector3.Lerp(x.n, y.n, t).normalized, uv = Vector2.Lerp(x.uv, y.uv, t) };
            }

            private void Put(PV a, PV b, PV c, int into)
            {
                int at = _p.v.Count;
                Add(a); Add(b); Add(c);
                Index(_p.tri[into], at, at + 1, at + 2);
            }

            private void Add(in PV x)
            {
                _p.v.Add(x.at); _p.n.Add(x.n); _p.uv.Add(x.uv);
                _p.t.Add(new Vector4(along.x, along.y, along.z, _s));
            }

            private void Join(int rings, int into)
            {
                for (int j = 0; j + 1 < rings; j++)
                    for (int i = 0; i < Around; i++)
                    {
                        int a = j * (Around + 1) + i, b = a + Around + 1;
                        Triangle(s_ring[a], s_ring[b], s_ring[b + 1], into);
                        Triangle(s_ring[a], s_ring[b + 1], s_ring[a + 1], into);
                    }
            }

            /// <summary>The middle of the opening on one side.</summary>
            internal Vector3 Middle(Hole h, int s) => Surface(h.su, h.sv, s, 0f) - normal * (wood ? 0f : h.face * DishDepth(h));

            private void Dress(Hole h)
            {
                bool exit = _s != h.face;
                if (h.kind == Dent && wood) return;
                float cu = h.su, cv = h.sv;
                if (cu < u0 || cu > u1 || cv < v0 || cv > v1) return;
                _own = new Vector2(cu, cv);
                if (wood)
                {
                    Standing(ColumnAt(lie ? cv : cu));
                    float b = lie ? cu : cv; bool on = false;
                    foreach (var g in _segsNow) on |= b > g.a + (g.brokenA ? 0.08f : 0f) && b < g.b - (g.brokenB ? 0.08f : 0f);
                    if (!on) return;
                    _cellsHere = false;
                }
                else
                {
                    if (cells != null && cells.GoneSoft(cu, cv) < 0.004f) return;
                    _cellsHere = cells != null && cells.GoneIn(Mathf.Max(0f, cu - 0.12f), Mathf.Max(0f, cv - 0.12f), cu + 0.12f, cv + 0.12f);
                }
                s_near.Clear(); s_dips.Clear();
                float gap = 2f * SkinAt, r0 = Opening(h, exit, wood);
                foreach (var o in holes)
                {
                    if (!Shown(o)) continue;
                    float ou = o.su, ov = o.sv;
                    if (o != h && ((ou - cu) * (ou - cu) > 0.006f || (ov - cv) * (ov - cv) > (wood ? 0.02f : 0.006f))) continue;
                    if (wood && o.kind == Dent) continue;
                    float ok = Oval(o, gap, out Vector2 oa), or = Opening(o, exit, wood);
                    if (!wood) { float rd = DishRadius(o); s_dips.Add(new Dip { c = new Vector2(ou, ov), axis = oa, r0 = or, rd = rd, k = (rd + (ok - 1f) * or) / rd, h = -o.face * DishDepth(o) }); }
                    if (o == h) continue;
                    s_near.Add(new Near { c = new Vector2(ou, ov), axis = oa, r = or, k = ok, only = wood });
                    // less than 6 mm of metal between two openings tears
                    float between = Mathf.Sqrt((ou - cu) * (ou - cu) + (ov - cv) * (ov - cv)) - or - r0;
                    if (!wood && h.kind != Dent && o.kind != Dent && between > 0f && between < 0.006f)
                        s_near.Add(new Near { c = new Vector2((ou + cu) * 0.5f, (ov + cv) * 0.5f), axis = new Vector2(ou - cu, ov - cv).normalized, r = Mathf.Min(or, r0) * 0.45f, k = 2.5f, only = true });
                }
                if (wood) { _grainU = lie; Splintered(h, exit, cu, cv, r0, gap); }
                else Punched(h, exit, cu, cv, r0, gap);
            }

            // -------------------------------------------------------------------------------------------- tin

            private void Punched(Hole h, bool exit, float cu, float cv, float r0, float gap)
            {
                int seed = h.seed;
                float k = Oval(h, gap, out Vector2 e1);
                var e2 = new Vector2(-e1.y, e1.x);
                bool dent = h.kind == Dent, torn = h.kind == Fragment;
                float rd = DishRadius(h);
                int plate = PlateOf(cu);
                Vector2 Off(float x, float y, float rho)
                {
                    float stretch = (k - 1f) * r0 * Mathf.Clamp01(1f - (rho - r0) / (rd - r0) * 0.0f);
                    return e1 * (x * (rho + stretch)) + e2 * (y * rho);
                }
                float Rim(int w) => r0 * (torn ? Corner(seed, w) : 0.94f + 0.12f * CellWall.Hash01(w % Around, 3, seed));

                // the sheet itself, bent
                for (int i = 0; i <= Around; i++)
                {
                    float ang = i * Mathf.PI * 2f / Around, x = Mathf.Cos(ang), y = Mathf.Sin(ang), ri = dent ? 0f : Rim(i % Around);
                    for (int j = 0; j < Rings; j++)
                    {
                        float f = j / (Rings - 1f);
                        var p = Point(cu, cv, Off(x, y, Mathf.Lerp(ri, rd, f * Mathf.Lerp(0.55f, 1f, f))), 0.0002f);
                        p.uv = TinUv(plate, p.q.x, p.q.y);
                        s_ring[j * (Around + 1) + i] = p;
                    }
                }
                Join(Rings, Sheet);
                // the soft dark in the dent: grease and lead of the round, and what the hollow keeps from the sky
                for (int g = 0; g < 3; g++)
                    for (int i = 0; i <= Around; i++)
                    {
                        int j = g == 0 ? 0 : g == 1 ? 2 : Rings - 1;       // three rings are enough for it
                        ref var p = ref s_ring[g * (Around + 1) + i];
                        p = s_ring[j * (Around + 1) + i];
                        p.at += normal * (_s * 0.0013f);
                        p.uv = new Vector2(i * 2f / Around + (seed & 7) * 0.13f, dent ? 0.45f + 0.5f * j / (Rings - 1f) : 0.02f + 0.96f * j / (Rings - 1f));
                    }
                Join(3, Soot);
                if (dent) return;

                float R(int i, float a, float b) => Mathf.Lerp(a, b, CellWall.Hash01(i, exit ? 41 : 40, seed));
                // where the paint sprang off: an angular patch, no two alike
                int swatch = exit ? 6 + ((seed >> 4) & 3) : (seed >> 4) % 6, corners = 9 + (seed & 3);
                float turn = R(1, 0f, 6.28f), reach = exit ? R(2, 1.25f, 1.6f) : R(2, 1.75f, 2.7f);
                float around = R(3, 0f, 6.28f);
                PV first0 = default, first1 = default, first2 = default, was0 = default, was1 = default, was2 = default;
                for (int i = 0; i <= corners; i++)
                {
                    int w = i % corners;
                    float ang = turn + (w + (CellWall.Hash01(w, 43, seed) - 0.5f) * 0.75f) * Mathf.PI * 2f / corners, x = Mathf.Cos(ang), y = Mathf.Sin(ang);
                    float ri = r0 * 0.95f, ro = r0 * reach * Mathf.Lerp(0.62f, 1.38f, CellWall.Hash01(w, 44, seed)) * (1f + 0.25f * Mathf.Cos(ang - around)) + 0.0010f;
                    ro = Mathf.Clamp(ro, ri + 0.0006f, rd * 0.93f);
                    PV A(float rho) { var p = Point(cu, cv, Off(x, y, rho), 0.0009f); p.uv = SwatchAt(swatch, p.q - _own); return p; }
                    PV a0 = A(ri), a1 = A(Mathf.Lerp(ri, ro, 0.4f)), a2 = A(ro);
                    if (i > 0)
                    {
                        Triangle(was0, was1, a1, Round); Triangle(was0, a1, a0, Round);
                        Triangle(was1, was2, a2, Round); Triangle(was1, a2, a1, Round);
                    }
                    else { first0 = a0; first1 = a1; first2 = a2; }
                    was0 = a0; was1 = a1; was2 = a2;
                }
                // loose flecks off it
                int flecks = exit ? 2 + (seed >> 9 & 1) : 4 + (seed >> 9 & 3);
                for (int i = 0; i < flecks; i++)
                {
                    float ang = R(50 + i * 5, 0f, 6.28f), rho = Mathf.Lerp(r0 * reach * 0.9f, rd * 1.15f, R(51 + i * 5, 0f, 1f)), big = R(52 + i * 5, 0.0004f, 0.0015f);
                    Vector2 c = Off(Mathf.Cos(ang), Mathf.Sin(ang), rho);
                    PV C(int j) { float t = ang + j * 1.5708f + CellWall.Hash01(i, j + 61, seed); var p = Point(cu, cv, c + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * big * (0.5f + CellWall.Hash01(i, j + 65, seed)), 0.0008f); p.uv = SwatchAt(swatch, c * 0.6f); return p; }
                    PV c0 = C(0), c1 = C(1), c2 = C(2), c3 = C(3);
                    Triangle(c0, c1, c2, Round); Triangle(c0, c2, c3, Round);
                }
                float into = -h.face;      // the way it flew, along the normal
                if (!exit)
                {
                    // the bright cut edge, thick here and thin there, and the lip that goes in with the round
                    for (int i = 0; i < Around; i++)
                    {
                        PV E(int w, float rho, float lift, Vector2 uv) { float ang = w * Mathf.PI * 2f / Around; var p = Point(cu, cv, Off(Mathf.Cos(ang), Mathf.Sin(ang), rho), lift); p.uv = uv; return p; }
                        float w0 = Mathf.Max(0f, Mathf.PerlinNoise(i * 0.55f + (seed & 63), 2f) - 0.30f) * 0.0026f, w1 = Mathf.Max(0f, Mathf.PerlinNoise((i + 1) % Around * 0.55f + (seed & 63), 2f) - 0.30f) * 0.0026f;
                        Vector2 bright = SwatchAt(10, new Vector2(i * 0.002f - 0.02f, 0f));
                        float a = Rim(i), b = Rim(i + 1);
                        PV p0 = E(i, a, 0.0012f, bright), p1 = E(i + 1, b, 0.0012f, bright), q0 = E(i, a + w0, 0.0012f, bright), q1 = E(i + 1, b + w1, 0.0012f, bright);
                        Triangle(p0, q0, q1, Round); Triangle(p0, q1, p1, Round);
                        Vector3 deep = normal * (into * 0.0013f), mid0 = (p0.at + p1.at) * 0.5f, axis = Put(cu, cv, 0f);
                        Vector3 look = Vector3.ProjectOnPlane(axis - mid0, normal).normalized;
                        PV l0 = p0, l1 = p1; l0.at += deep; l1.at += deep;
                        p0.n = p1.n = l0.n = l1.n = (look + normal * (_s * 0.35f)).normalized;
                        p0.uv = p1.uv = SwatchAt(11, new Vector2(i * 0.002f - 0.02f, 0.01f)); l0.uv = l1.uv = SwatchAt(15, Vector2.zero);
                        Triangle(p0, l0, l1, Round); Triangle(p0, l1, p1, Round);
                    }
                    return;
                }
                Petals(h, cu, cv, r0, into, torn, Off);
            }

            private static readonly float[] s_cut = new float[9];

            /// <summary>The torn lip: four to six pieces, each of its own width, length and bend, curved like the tube they were torn from.</summary>
            private void Petals(Hole h, float cu, float cv, float r0, float into, bool torn, System.Func<float, float, float, Vector2> off)
            {
                var rnd = new System.Random(h.seed + 17);
                float Rand(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
                int n = torn ? 2 + rnd.Next(3) : 4 + rnd.Next(3);
                float turn = Rand(0f, 6.28f), sum = 0f;
                for (int i = 0; i < n; i++) { s_cut[i] = Rand(0.55f, 1.6f); sum += s_cut[i]; }
                float at = turn;
                for (int i = 0; i < n; i++)
                {
                    float wide = s_cut[i] / sum * 6.2832f, a0 = at, a1 = at + wide;
                    at = a1;
                    if (rnd.Next(torn ? 4 : 7) == 0) continue;
                    float len = Mathf.Clamp(r0 * Rand(0.8f, 2.3f) * Mathf.Lerp(0.75f, 1.2f, wide / 1.8f), 0.0030f, 0.0120f);
                    // they peel back: steep at the root, flatter to the tip; one in five stands straight out
                    bool up = rnd.Next(5) == 0;
                    float start = up ? Rand(1.0f, 1.3f) : Rand(0.75f, 1.05f), stop = up ? start + Rand(-0.2f, 0.4f) : Rand(-0.15f, 0.75f), lean = Rand(-0.25f, 0.25f), tipAt = Rand(0.3f, 0.7f);
                    const int Rows = 4;
                    float x = 0f, z = 0f;
                    for (int j = 0; j <= Rows; j++)
                    {
                        float f = j / (float)Rows, ang = Mathf.Lerp(start, stop, f);
                        if (j > 0) { x += len / Rows * Mathf.Cos(ang); z += len / Rows * Mathf.Sin(ang); }
                        // it narrows to its tip in a curve; the tip lies off the middle
                        float half = 0.5f * (1f - Mathf.Pow(f, 1.2f) * 0.93f), m = Mathf.Lerp(0.5f, tipAt, f);
                        for (int c = 0; c < 3; c++)
                        {
                            float g = Mathf.Clamp01(m + (c - 1) * half + (c != 1 && j > 0 ? (float)rnd.NextDouble() * 0.10f - 0.05f : 0f));
                            float t = Mathf.Lerp(a0 + 0.03f, a1 - 0.03f, g) + lean * f * 0.4f;
                            float hollow = c == 1 ? 0.0006f * f : 0f;       // still bent like the tube
                            Vector2 o = off(Mathf.Cos(t), Mathf.Sin(t), r0 * 0.97f + x + hollow);
                            s_pet[j * 3 + c] = Put(cu + o.x, cv + o.y, 0f) + normal * (into * z);
                        }
                    }
                    int bare = 10, dull = 6 + (h.seed >> 5 & 3);
                    for (int j = 0; j < Rows; j++)
                        for (int c = 0; c < 2; c++)
                        {
                            Vector3 p0 = s_pet[j * 3 + c], p1 = s_pet[j * 3 + 3 + c], p2 = s_pet[j * 3 + 4 + c], p3 = s_pet[j * 3 + 1 + c];
                            Vector3 nn = Vector3.Cross(p2 - p0, p3 - p1);
                            if (nn.sqrMagnitude < 1e-16f) continue;
                            nn.Normalize();
                            // the inner face, that the round scraped, is bright; the outer still has some of the old skin
                            Vector3 middle = Put(cu, cv, 0f) + normal * (into * 0.004f);
                            bool inner = Vector3.Dot(nn, middle - p0) > 0f;
                            for (int face = 1; face >= -1; face -= 2)
                            {
                                bool isInner = inner == (face > 0);
                                var o = new Vector2((c - 0.5f + j) * 0.004f, j * 0.0035f + i * 0.004f - 0.01f);
                                Vector2 uv = isInner ? SwatchAt(j == 0 ? 15 : j == Rows - 1 ? 10 : 11, o) : j >= Rows - 1 ? SwatchAt(bare, o) : SwatchAt(dull, o * 1.5f + new Vector2(0.012f, 0f));
                                int v0i = _p.v.Count;
                                _p.v.Add(p0); _p.v.Add(p1); _p.v.Add(p2); _p.v.Add(p3);
                                for (int q = 0; q < 4; q++) { _p.n.Add(nn * face); _p.t.Add(new Vector4(along.x, along.y, along.z, 1f)); _p.uv.Add(uv); }
                                Index(_p.tri[Round], v0i, v0i + 1, v0i + 2); Index(_p.tri[Round], v0i, v0i + 2, v0i + 3);
                            }
                        }
                }
            }

            private static readonly Vector3[] s_pet = new Vector3[16];

            /// <summary>The outline of a fragment: seven corners, straight between them.</summary>
            private static float Corner(int seed, int w)
            {
                float at = (w % Around) * 7f / Around;
                int i = (int)at;
                return Mathf.Lerp(0.55f + 0.8f * CellWall.Hash01(i % 7, 9, seed), 0.55f + 0.8f * CellWall.Hash01((i + 1) % 7, 9, seed), at - i);
            }

            // -------------------------------------------------------------------------------------------- wood

            private void Splintered(Hole h, bool exit, float cu, float cv, float r0, float gap)
            {
                int seed = h.seed + _s;
                int into = _onTimber ? InTimber : Round;
                float k = Oval(h, gap, out Vector2 e1);
                Vector2 W(float across, float grain) => _grainU ? new Vector2(grain, across) : new Vector2(across, grain);
                float big = Mathf.Clamp(h.r / 0.0048f, 0.6f, 1.3f);
                float hw = exit ? Mathf.Lerp(0.008f, 0.015f, CellWall.Hash01(2, 1, seed)) * big : r0 * Mathf.Lerp(2.4f, 3.1f, CellWall.Hash01(2, 1, seed));
                float hl = exit ? Mathf.Lerp(0.025f, 0.055f, CellWall.Hash01(3, 1, seed)) * big : hw * 1.45f;
                float shift = exit ? hl * (CellWall.Hash01(4, 1, seed) - 0.5f) * 0.7f : 0f;
                float lift = 0.0007f + (seed & 15) * 0.00002f;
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
                    Vector2 dir = W(x, y), open = dir * ri + e1 * (Vector2.Dot(dir, e1) * (k - 1f) * r0), outer = W(ox, oy);
                    for (int j = 0; j < 3; j++)
                    {
                        Vector2 o = j == 0 ? open : j == 1 ? Vector2.Lerp(open, outer, 0.45f) : outer;
                        var p = Point(cu, cv, o, lift, j == 0 && !exit ? 0.7f : 0f);
                        float gx = _grainU ? o.y : o.x, gy = _grainU ? o.x : o.y;
                        float px = Mathf.Clamp(0.5f + gx / (hw * 2.4f), 0.02f, 0.98f), py = Mathf.Clamp(0.5f + gy / (hl * 2.4f), 0.02f, 0.98f);
                        p.uv = new Vector2((cell % 4 + px) / 4f, (cell / 4 + py) / 4f);
                        s_ring[j * (Around + 1) + i] = p;
                    }
                }
                Join(3, into);
                // the way in: a few mm of dark wall, or the closed dark end of a hole in a timber
                int from = (seed >> 4) & 7;
                var dark = new Vector2((from % 4 + 0.5f) / 4f, (from / 4 + 0.5f) / 4f);
                for (int i = 0; i < Around; i++)
                {
                    PV a = s_ring[i], b = s_ring[i + 1], c = a, d = b;
                    c.at -= normal * (_s * 0.0016f); d.at -= normal * (_s * 0.0016f);      // no deeper: it is seen through also from far aside
                    a.uv = b.uv = c.uv = d.uv = dark;
                    if (_onTimber)
                    {
                        var m = Point(cu, cv, Vector2.zero, 0.0004f);
                        m.uv = dark; a.at = Point(cu, cv, a.q - new Vector2(cu, cv), 0.0004f).at; b.at = Point(cu, cv, b.q - new Vector2(cu, cv), 0.0004f).at;
                        Put(m, a, b, into);
                        continue;
                    }
                    Vector3 look = Vector3.ProjectOnPlane(Put(cu, cv, 0f) - a.at, normal).normalized;
                    a.n = b.n = c.n = d.n = look;
                    Triangle(a, c, d, into); Triangle(a, d, b, into);
                }
                var rnd = new System.Random(h.seed + 17 + _s);
                float Rand(float x0, float x1) => x0 + (x1 - x0) * (float)rnd.NextDouble();
                if (!exit)
                {
                    // a short crack or two along the grain: dark slivers with the colour of the middle of the hole
                    int cracks = 1 + rnd.Next(2);
                    for (int i = 0; i < cracks; i++)
                    {
                        float way = (i == 0) == ((seed & 1) == 0) ? 1f : -1f, x = Rand(-0.6f, 0.6f) * r0;
                        float length = Rand(0.012f, 0.038f) * big;
                        var p0 = Point(cu, cv, W(x - 0.0007f, way * r0 * 0.8f), lift + 0.0004f);
                        var p1 = Point(cu, cv, W(x + 0.0007f, way * r0 * 0.8f), lift + 0.0004f);
                        var p2 = Point(cu, cv, W(x + Rand(-0.003f, 0.003f), way * (r0 + length)), lift + 0.0004f);
                        p0.uv = p1.uv = p2.uv = dark;
                        Triangle(p0, p1, p2, into);
                    }
                    return;
                }
                int splinters = 3 + rnd.Next(3);
                for (int i = 0; i < splinters; i++)
                {
                    float way = (i & 1) == 0 ? 1f : -1f, x = Rand(-0.6f, 0.6f) * hw, wd = Rand(0.0012f, 0.003f);
                    float foot = way * Mathf.Max(r0, hl * Rand(0.2f, 0.75f)), length = Rand(0.012f, 0.035f) * big;
                    Vector3 P(float dx, float dy, float up) => Point(cu, cv, W(dx, dy), lift + up).at;
                    // torn loose at the end away from the hole or at the hole's side
                    bool inward = (i & 2) != 0;
                    float start = inward ? foot : way * r0, to = inward ? start - way * length * 0.6f : start + way * length;
                    float gx = (cell % 4 + Rand(0.25f, 0.7f)) / 4f, gy = (cell / 4 + 0.2f) / 4f;
                    Vector3 tip = P(x + Rand(-0.006f, 0.006f), to, Rand(0.004f, 0.015f));
                    Loose4(P(x - wd, start, 0f), tip, tip + along * 0.0002f, P(x + wd, start, 0f), new Vector2(gx, gy), new Vector2(gx + 0.005f, gy + 0.15f), new Vector2(gx + 0.01f, gy + 0.15f), new Vector2(gx + 0.02f, gy), into, into);
                }
            }

            /// <summary>The hole a round leaves in a timber of the frame that stood in its way.</summary>
            private void InFrame(Hole h)
            {
                if (h.kind == Dent) return;
                Vector3 enter = new Vector3(h.u, h.v, h.face * SkinAt), way = new Vector3(h.du, h.dv, -2f * h.face * SkinAt);
                for (int i = 0; i < _bars.Count; i++)
                {
                    var b = _bars[i];
                    float f = (b.t1 - enter.z) / way.z;
                    if (f < -0.05f || f > 1.05f) continue;
                    float u = enter.x + way.x * f, v = enter.y + way.y * f;
                    if (u < b.u0 + 0.006f || u > b.u1 - 0.006f || v < b.v0 + 0.006f || v > b.v1 - 0.006f) continue;
                    if (cells != null && cells.GoneAt(u, v)) continue;
                    _s = -side; _plane = b.t1; _onTimber = true; _grainU = b.lies; _own = new Vector2(u, v);
                    s_near.Clear(); _cellsHere = false;
                    Splintered(h, h.face == side, u, v, Opening(h, h.face == side, true), 2f * SkinAt);
                    _onTimber = false;
                    return;
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ pictures round the openings

        private static Texture2D Picture(int w, int h, bool linear, string name)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Clamp, anisoLevel = 8, hideFlags = HideFlags.DontSave };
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
            s_tinHoleMap = Picture(1024, 1024, false, "B424 tin holes");
            s_tinHoleMask = Picture(1024, 1024, true, "B424 tin holes mask");
            s_woodHoleMap = Picture(1024, 1024, false, "B424 wood holes");
            s_woodHoleMask = Picture(1024, 1024, true, "B424 wood holes mask");
            s_filled = 0;
        }

        private static int s_filled = 4;

        /// <summary>The computed pictures reach the graphics card, one a frame, as soon as they are ready; no load and no hit waits for them.</summary>
        internal static void FillHolePictures()
        {
            if (s_filled >= 4 || s_holePixels == null || !s_holePixels.IsCompleted) return;
            if (s_holePixels.IsFaulted) { Debug.LogException(s_holePixels.Exception); s_filled = 4; return; }
            var t = s_filled == 0 ? s_tinHoleMap : s_filled == 1 ? s_tinHoleMask : s_filled == 2 ? s_woodHoleMap : s_woodHoleMask;
            if (t != null) { t.SetPixels32(s_holePixels.Result[s_filled]); t.Apply(true, true); }
            if (++s_filled == 4) s_holePixels = null;
        }

        /// <summary>The soft dark laid on a dent: strongest at the opening, nothing at its rim; no line anywhere.</summary>
        private static Material SootMaterial()
        {
            var shader = Shader.Find("LR2/ParticleUnlit");
            const int W = 64, H = 64;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, true, true) { name = "B424 dent", wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float q = y / (H - 1f), ang = x / (float)W * 6.2832f;
                    float n = Mathf.PerlinNoise(Mathf.Cos(ang) * 1.7f + 4f, Mathf.Sin(ang) * 1.7f + 4f + q);
                    float a = Mathf.Pow(1f - q, 1.6f) * (0.65f + 0.7f * n);
                    px[y * W + x] = new Color(0f, 0f, 0f, Mathf.Clamp01(a));
                }
            t.SetPixels32(px); t.Apply(true, true);
            var m = new Material(shader) { name = "B424 dent dark", hideFlags = HideFlags.DontSave, renderQueue = 2990 };
            m.SetTexture("_MainTex", t);
            m.SetColor("_Color", new Color(0f, 0f, 0f, 0.62f));
            m.SetFloat("_SrcBlend", 5f); m.SetFloat("_DstBlend", 10f); m.SetFloat("_Cull", 2f); m.SetFloat("_SoftFade", 0f);
            return m;
        }

        private static Color32[][] HolePixels()
        {
            const int C = 256, S = C * 4;
            var map = new Color32[S * S]; var mask = new Color32[S * S];
            Parallel.For(0, S, y =>
            {
                for (int x = 0; x < S; x++)
                {
                    int cell = y / C * 4 + x / C;
                    // metres from the middle of the picture, 5 cm wide
                    float px = ((x % C + 0.5f) / C - 0.5f) * 0.05f, py = ((y % C + 0.5f) / C - 0.5f) * 0.05f, rho = Mathf.Sqrt(px * px + py * py), ang = Mathf.Atan2(py, px);
                    float fine = Mathf.PerlinNoise(x * 0.27f + cell * 3f, y * 0.27f), grain = Mathf.PerlinNoise(x * 0.055f + cell * 9f, y * 0.055f + 7f);
                    float scratch = Mathf.PerlinNoise(ang * 9f + cell * 5f, rho * 160f);
                    Color c; float metal, smooth;
                    if (cell < 10)
                    {
                        // the bare sheet under the paint: pale dull zinc and primer, scraped outwards from the hole, wiped dark close to it
                        c = Color.Lerp(new Color(0.53f, 0.52f, 0.49f), new Color(0.66f, 0.65f, 0.62f), grain) * (0.86f + 0.24f * fine);
                        c = Color.Lerp(c, new Color(0.42f, 0.41f, 0.39f), Mathf.Clamp01((scratch - 0.55f) * 3f) * 0.6f);
                        float wipe = Mathf.Clamp01((0.0082f + (grain - 0.5f) * 0.006f - rho) / 0.0042f);
                        c = Color.Lerp(c, new Color(0.17f, 0.165f, 0.165f) * (0.7f + 0.6f * scratch), wipe * 0.85f);
                        float rust = Mathf.Clamp01((Mathf.PerlinNoise(x * 0.03f + cell * 13f, y * 0.03f) + fine * 0.35f - 0.86f) * 7f) * Mathf.Clamp01((rho - 0.007f) / 0.004f);
                        if (cell >= 6) rust = Mathf.Clamp01(rust * 1.5f + 0.1f);
                        c = Color.Lerp(c, new Color(0.34f, 0.19f, 0.11f), rust * 0.8f);
                        metal = Mathf.Lerp(0.55f, 0.1f, Mathf.Max(wipe * 0.6f, rust)); smooth = Mathf.Lerp(0.40f, 0.18f, Mathf.Max(wipe, rust));
                    }
                    else if (cell == 10 || cell == 14) { c = new Color(0.78f, 0.77f, 0.74f) * (0.85f + 0.2f * fine); metal = 0.85f; smooth = 0.55f; }        // freshly torn steel
                    else if (cell == 11) { c = new Color(0.50f, 0.49f, 0.47f) * (0.7f + 0.5f * fine); metal = 0.8f; smooth = 0.45f; }                          // steel the round went over
                    else if (cell == 12) { c = Color.Lerp(new Color(0.42f, 0.41f, 0.39f), new Color(0.30f, 0.18f, 0.11f), grain) * (0.8f + 0.3f * fine); metal = 0.4f; smooth = 0.3f; }    // heads of screws
                    else if (cell == 13) { c = new Color(0.36f, 0.20f, 0.11f) * (0.7f + 0.6f * fine); metal = 0.05f; smooth = 0.12f; }
                    else { c = new Color(0.10f, 0.10f, 0.10f); metal = 0.2f; smooth = 0.2f; }
                    c.a = 1f;
                    map[y * S + x] = c;
                    mask[y * S + x] = new Color(metal, 1f, 0f, smooth);
                }
            });
            var wm = new Color32[S * S]; var wk = new Color32[S * S];
            Parallel.For(0, S, y =>
            {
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
                        c = Color.Lerp(new Color(0.35f, 0.29f, 0.225f), new Color(0.54f, 0.475f, 0.385f), Mathf.Clamp01((fibre - 0.3f) * 2.2f)) * (0.85f + 0.3f * fine);
                        c = Color.Lerp(c, new Color(0.20f, 0.14f, 0.09f), Mathf.Clamp01((0.28f - fibre) * 6f));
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
            });
            return new[] { map, mask, wm, wk };
        }
    }
}
