using System.Collections.Generic;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    // Interlocking ballast blocks: cast with chamfered edges, studs or lifting pockets or fork slots, a lift line, air holes, and knocked about.
    internal sealed partial class DetailBarriers
    {
        private static void Block(DetailHost h, DetailMap map, DetailSink s) => new CastBlock(h, s).Draw(map);

        /// <summary>
        /// One block in its own frame: x along, y up from the foot, z across, middle of the foot at the origin. Twelve edges carry a chamfer as a chain
        /// of stations; the faces are polygons bounded by those chains, cut into level bands so that holes can be set into them.
        /// </summary>
        private sealed class CastBlock
        {
            private const float Cham = 0.02f, StudBase = 0.0975f, StudTop = 0.055f, StudHigh = 0.026f, SlotHalf = 0.085f, SlotHigh = 0.08f, SlotDeep = 0.14f, LiftUnder = 0.003f, LiftOver = 0.014f;

            /// <summary>A break out of an edge: three ragged points between its two ends.</summary>
            private struct Bite
            {
                public float T, Len, Deep, KA, KB, P1, P2, P3, F1, F2, F3, Hollow;
                public float At(float u) => u < P1 ? F1 * u / P1 : u < P2 ? Mathf.Lerp(F1, F2, (u - P1) / (P2 - P1)) : u < P3 ? Mathf.Lerp(F2, F3, (u - P2) / (P3 - P2)) : F3 * (1f - u) / (1f - P3);
            }
            private struct Station { public float T, WA, WB, Push; public bool Gap; public Vector3 A, B; }
            private struct Hole { public float P0, P1, Q0, Q1; public int Kind; public Vector2 C; public float R, Deep; }
            private struct Stud { public float X, Z, Turn; public bool Broken; public Vector4 High; public float Pull; public float Top(int k) => k == 0 ? High.x : k == 1 ? High.y : k == 2 ? High.z : High.w; }

            private readonly DetailHost _h;
            private readonly DetailSink _s;
            private readonly Vector3 _lo, _hi;
            private readonly float _long, _high, _wide;
            private readonly int _variant;                                  // 0 studs, 1 lifting pockets, 2 fork slots
            private readonly List<Bite>[] _bites = new List<Bite>[12];
            private readonly float[,] _back = new float[12, 2];             // how far each end of an edge stops short of its corner
            private readonly bool[] _broken = new bool[8];
            private readonly float[] _push = new float[8];
            private readonly Vector3[,] _jag = new Vector3[8, 3];           // a kink in the break line on each of the three faces
            private readonly List<Stud> _studs = new List<Stud>();
            private readonly List<Hole>[] _holes = new List<Hole>[6];       // air holes, by face
            private readonly float _yj, _anchorX;
            private readonly float[] _wx, _wxAt = new float[4], _wz = new float[4];

            // what the level now drawn has
            private bool _near, _mid, _part;
            private float _e;

            public CastBlock(DetailHost h, DetailSink s)
            {
                _h = h; _s = s;
                var r = new DetailRng(h.Seed);
                _long = h.Length + 0.006f; _high = h.Height + 0.003f; _wide = h.Thick + 0.006f;
                _lo = new Vector3(-_long * 0.5f, 0f, -_wide * 0.5f); _hi = new Vector3(_long * 0.5f, _high, _wide * 0.5f);
                float v = r.Next();
                _variant = h.Length > 2f || v < 0.55f ? 0 : v < 0.8f ? 1 : 2;

                // the lift line, wandering a little
                _yj = _high * r.Range(0.45f, 0.68f);
                float a = _hi.x - Cham;
                _wx = new[] { -a, -a / 3f, a / 3f, a };
                for (int i = 0; i < 4; i++) { _wxAt[i] = r.Range(-0.015f, 0.015f); _wz[i] = r.Range(-0.015f, 0.015f); }
                // _wz is the corners, x side * 2 + z side; _wxAt the two points between on each long face

                // studs and the anchor between two of them
                int nx = Mathf.Max(2, Mathf.FloorToInt(h.Length / 0.38f));
                _anchorX = (nx & 1) == 0 ? 0f : h.Length / (2 * nx);
                if (_variant == 0)
                {
                    int nz = h.Thick >= 0.66f ? 2 : 1;
                    float z = Mathf.Min(0.20f, h.Thick * 0.5f - 0.16f);
                    bool whole = false;
                    for (int i = 0; i < nx; i++)
                        for (int k = 0; k < nz; k++)
                        {
                            var d = new Stud { X = -h.Length * 0.5f + (i + 0.5f) * h.Length / nx, Z = nz == 1 ? 0f : (k * 2 - 1) * z, Turn = r.Range(-1.5f, 1.5f), Broken = r.Chance(0.2f) };
                            d.High = new Vector4(r.Range(0.006f, 0.016f), r.Range(0.006f, 0.016f), r.Range(0.006f, 0.016f), r.Range(0.006f, 0.016f));
                            d.Pull = r.Range(0.015f, 0.045f);
                            if (i == nx - 1 && k == nz - 1 && !whole) d.Broken = false;
                            whole |= !d.Broken;
                            _studs.Add(d);
                        }
                }

                // one top corner knocked off, now and then two
                for (int i = 0; i < 12; i++) { _bites[i] = new List<Bite>(); _back[i, 0] = _back[i, 1] = Cham; }
                if (r.Chance(0.45f))
                {
                    int first = r.Int(0, 4);
                    Break(first, ref r);
                    if (r.Chance(0.1f)) Break((first + 1 + r.Int(0, 3)) & 3, ref r);
                }

                // bites out of the edges
                for (int sz = 0; sz < 2; sz++) Bites(Edge(0, 1, sz), r.Int(1, 4), 0.07f, 0.22f, 0.012f, 0.036f, ref r, true);
                for (int sx = 0; sx < 2; sx++) Bites(Edge(2, sx, 1), r.Int(0, 3), 0.06f, 0.18f, 0.012f, 0.032f, ref r, false);
                for (int k = 0; k < 4; k++) Bites(Edge(1, k >> 1, k & 1), r.Int(0, 2), 0.08f, 0.2f, 0.012f, 0.03f, ref r, r.Chance(0.5f));
                for (int sz = 0; sz < 2; sz++) Bites(Edge(0, 0, sz), r.Int(0, 2), 0.05f, 0.15f, 0.012f, 0.025f, ref r, false);
                for (int sx = 0; sx < 2; sx++) Bites(Edge(2, sx, 0), r.Int(0, 2), 0.05f, 0.12f, 0.012f, 0.025f, ref r, true);
                if (_variant == 2)
                    for (int sz = 0; sz < 2; sz++)
                        _bites[Edge(0, 0, sz)].RemoveAll(b => Mathf.Abs(_lo.x + b.T + b.Len * 0.5f - SlotAt(0)) < SlotHalf + b.Len * 0.5f + 0.02f || Mathf.Abs(_lo.x + b.T + b.Len * 0.5f - SlotAt(1)) < SlotHalf + b.Len * 0.5f + 0.02f);

                // air holes in one high band of the long faces (each band cuts the whole face), a honeycombed corner on some
                for (int f = 0; f < 6; f++) _holes[f] = new List<Hole>();
                bool comb = _variant != 2 && r.Chance(0.4f);
                int combFace = r.Chance(0.5f) ? 5 : 4, combEnd = r.Chance(0.5f) ? 1 : -1;
                for (int f = 4; f < 6; f++)
                {
                    float keepL = _broken[2 + (f - 4) * 4] ? 0.24f : 0.08f, keepR = _broken[3 + (f - 4) * 4] ? 0.24f : 0.08f;
                    for (int band = 1; band < 2; band++)
                    {
                        float mid = _high * (band == 0 ? 0.27f : 0.80f), from = _lo.x + keepL, to = _hi.x - keepR;
                        int n = r.Int(1, 3);
                        float span = (to - from) / n;
                        for (int i = 0; i < n; i++)
                        {
                            float d = r.Range(0.023f, 0.034f), x = from + (i + r.Range(0.15f, 0.85f)) * span, y = mid + r.Range(-1f, 1f) * Mathf.Max(0f, 0.033f - d) * 0.5f, deep = r.Range(0.009f, 0.015f);
                            bool slot = _variant == 2 && band == 0 && mid - 0.02f < SlotHigh;
                            if (!slot) _holes[f].Add(new Hole { P0 = x - 0.018f, P1 = x + 0.018f, Q0 = mid - 0.018f, Q1 = mid + 0.018f, Kind = 0, C = new Vector2(x, y), R = d * 0.5f, Deep = deep });
                        }
                    }
                    if (comb && f == combFace)
                        for (int i2 = 0; i2 < 3; i2++)
                        {
                            float q0 = 0.05f, edge = combEnd > 0 ? _hi.x - 0.07f : _lo.x + 0.07f;
                            float p0 = edge - combEnd * i2 * 0.075f, p1 = p0 - combEnd * 0.07f;
                            float x0 = Mathf.Min(p0, p1), x1 = Mathf.Max(p0, p1), d = r.Range(0.03f, 0.048f);
                            _holes[f].Add(new Hole { P0 = x0, P1 = x1, Q0 = q0, Q1 = q0 + 0.065f, Kind = 0, C = new Vector2((x0 + x1) * 0.5f + r.Range(-0.008f, 0.008f), q0 + 0.0325f + r.Range(-0.007f, 0.007f)), R = d * 0.5f, Deep = r.Range(0.012f, 0.018f) });
                        }
                }
            }

            private static int Edge(int along, int si, int sj) => along * 4 + si * 2 + sj;
            private float SlotAt(int i) => (i * 2 - 1) * _h.Length * 0.25f;
            private static Vector3 Axis(int a, int side) { var v = Vector3.zero; v[a] = side * 2 - 1; return v; }

            /// <summary>Knocks off a top corner: n = x side + 2 * z side.</summary>
            private void Break(int n, ref DetailRng r)
            {
                int sx = n & 1, sz = n >> 1, c = sx + 2 + sz * 4;
                float D = r.Range(0.08f, 0.18f);
                float dx = D * r.Range(0.6f, 1f), dy = D * r.Range(0.6f, 1f), dz = Mathf.Min(D * r.Range(0.6f, 1f), _wide * 0.3f);
                // no stud may stand over the hole
                foreach (var t in _studs)
                {
                    float du = (sx == 0 ? t.X - _lo.x : _hi.x - t.X) - StudBase, dv = (sz == 0 ? t.Z - _lo.z : _hi.z - t.Z) - StudBase;
                    for (int i = 0; i < 6 && du / dx + dv / dz < 1.15f; i++) { dx *= 0.85f; dz *= 0.85f; }
                }
                _broken[c] = true; _push[c] = r.Range(0.015f, 0.025f);
                int ex = Edge(0, 1, sz), ey = Edge(1, sz, sx), ez = Edge(2, sx, 1);
                _back[ex, sx] = Mathf.Max(0.04f, dx); _back[ey, 1] = Mathf.Max(0.04f, dy); _back[ez, sz] = Mathf.Max(0.04f, dz);
                // kinks on the x, y and z face
                Vector3 corner = new Vector3(sx == 0 ? _lo.x : _hi.x, _high, sz == 0 ? _lo.z : _hi.z), ix = Axis(0, 1 - sx), iy = Vector3.down, iz = Axis(2, 1 - sz);
                Vector3 Kink(Vector3 u, float du, Vector3 v, float dv, ref DetailRng g)
                {
                    float t = g.Range(0.35f, 0.65f), out_ = g.Range(-0.28f, 0.28f);
                    Vector3 p = corner + u * (du * t) + v * (dv * (1f - t));
                    return p + (u * du + v * dv) * (out_ * 0.5f);
                }
                _jag[c, 0] = Kink(iy, _back[ey, 1], iz, _back[ez, sz], ref r);
                _jag[c, 1] = Kink(ix, _back[ex, sx], iz, _back[ez, sz], ref r);
                _jag[c, 2] = Kink(ix, _back[ex, sx], iy, _back[ey, 1], ref r);
            }

            private void Bites(int e, int n, float lenA, float lenB, float deepA, float deepB, ref DetailRng r, bool firstFace)
            {
                int along = e / 4;
                float from = _back[e, 0] + 0.04f, to = _hi[along] - _lo[along] - _back[e, 1] - 0.04f;
                if (n == 0 || to - from < lenA) return;
                float span = (to - from) / n;
                for (int i = 0; i < n; i++)
                {
                    float len = Mathf.Min(r.Range(lenA, lenB), span - 0.06f), t = from + i * span + r.Next() * Mathf.Max(0f, span - len - 0.06f), deep = r.Range(deepA, deepB), other = r.Range(0.2f, 0.7f);
                    var b = new Bite { T = t, Len = len, Deep = deep, KA = firstFace ? 1f : other, KB = firstFace ? other : 1f };
                    b.P1 = r.Range(0.08f, 0.3f); b.P2 = r.Range(0.4f, 0.6f); b.P3 = r.Range(0.72f, 0.92f);
                    b.F1 = r.Range(0.4f, 1f); b.F2 = r.Range(0.3f, 0.75f); b.F3 = r.Range(0.25f, 0.9f); b.Hollow = r.Range(0.05f, 0.25f);
                    if (len >= 0.035f) _bites[e].Add(b);
                }
            }

            // ------------------------------------------------------------------------------------------ drawing

            public void Draw(DetailMap map)
            {
                var s = _s;
                Matrix4x4 frame = _h.WallSpace * DetailSink.Matrix(new Vector3(_h.Length * 0.5f, 0f, 0f), Quaternion.identity);
                s.At = frame;
                s.Begin(DetailMat.Concrete);
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    _e = s.Error(l);
                    if (_e > 0.04f) { DetailKit.One(s, l, new Vector3(0f, _high * 0.5f, 0f), _hi - _lo, Quaternion.identity, Faces.Bottom); continue; }
                    _near = _e < 0.002f; _mid = _e < 0.006f; _part = _e < 0.02f;
                    Shell();
                    if (_part) Studs();
                }
                Stones(map);
                if (_variant != 2)
                {
                    // the pin head is too small to be worth a draw of its own, only the loops are in steel
                    if (_variant == 1) s.Mat(DetailMat.Rust);
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (!s.Level(l) || s.Error(l) >= 0.002f) continue;
                        Steel();
                    }
                }
                s.End();
            }

            private float Wander(float x, float z)
            {
                int sz = z > 0f ? 1 : 0;
                if (Mathf.Abs(Mathf.Abs(z) - _hi.z) < 0.001f)
                {
                    float x0 = Mathf.Clamp(x, _wx[0], _wx[3]);
                    for (int i = 0; i < 3; i++)
                        if (x0 <= _wx[i + 1])
                        {
                            float a = i == 0 ? _wz[sz] : _wxAt[sz * 2 + i - 1], b = i == 2 ? _wz[2 + sz] : _wxAt[sz * 2 + i];
                            return Mathf.Lerp(a, b, Mathf.InverseLerp(_wx[i], _wx[i + 1], x0));
                        }
                }
                int sx = x > 0f ? 1 : 0;
                return Mathf.Lerp(_wz[sx * 2], _wz[sx * 2 + 1], Mathf.InverseLerp(-_hi.z + Cham, _hi.z - Cham, z));
            }

            /// <summary>The lift line: points of the three rows move up and down along the block, the middle row sits in the face.</summary>
            private Vector3 Warp(Vector3 p, Vector3 n)
            {
                if (!_mid || Mathf.Abs(n.y) > 0.5f) return p;
                bool low = Mathf.Abs(p.y - (_yj - LiftUnder)) < 0.0004f, mid = Mathf.Abs(p.y - _yj) < 0.0004f, top = Mathf.Abs(p.y - (_yj + LiftOver)) < 0.0004f;
                if (!low && !mid && !top) return p;
                p.y += Wander(p.x, p.z);
                if (mid) p -= n * 0.005f;
                return p;
            }

            private void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 hint)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-13f) return;
                n.Normalize();
                if (Vector3.Dot(n, hint) < 0f) n = -n;
                if (Vector3.Dot(n, hint.normalized) > 0.9995f) n = hint.normalized;
                Vector2 Uv(Vector3 p) => Mathf.Abs(n.y) > 0.7f ? new Vector2(p.x, p.z) : Mathf.Abs(n.x) > 0.7f ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
                _s.T(_s.V(a, n, Uv(a)), _s.V(b, n, Uv(b)), _s.V(c, n, Uv(c)));
            }
            private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 hint) { Tri(a, b, c, hint); Tri(a, c, d, hint); }

            /// <summary>The stations of one edge at this level.</summary>
            private List<Station> Chain(int e)
            {
                int along = e / 4, i = (along + 1) % 3, j = (along + 2) % 3, si = (e >> 1) & 1, sj = e & 1;
                float len = _hi[along] - _lo[along], from = _back[e, 0], to = len - _back[e, 1];
                var ts = new List<float> { from, to };
                void At(float t) { if (t > from + 0.003f && t < to - 0.003f) ts.Add(t); }
                foreach (var b in _bites[e])
                {
                    if (!_part || !_mid && b.Deep < 0.025f) continue;
                    At(b.T); At(b.T + b.Len * b.P1); At(b.T + b.Len * b.P3); At(b.T + b.Len);
                    if (_mid) At(b.T + b.Len * b.P2);
                }
                if (along == 1)
                {
                    if (_mid) { At(_yj - LiftUnder); At(_yj); At(_yj + LiftOver); }
                    // where the bands of the long face cross this upright
                    if (_near) foreach (var o in _holes[4 + si]) { At(o.Q0); At(o.Q1); }
                    if (_variant == 2 && _mid) At(SlotHigh);
                }
                if (along == 2 && j == 1 && sj == 1 && _mid)
                {
                    float half = _variant == 1 ? 0.035f : 0.065f;
                    At(-half - _lo.z); At(half - _lo.z);
                }
                bool slots = _variant == 2 && _mid && along == 0 && si == 0;
                if (slots) for (int k = 0; k < 2; k++) { At(SlotAt(k) - SlotHalf - _lo.x); At(SlotAt(k) + SlotHalf - _lo.x); }
                ts.Sort();
                var list = new List<Station>();
                Vector3 na = Axis(i, si), nb = Axis(j, sj);
                float last = -1f;
                foreach (float t in ts)
                {
                    if (t - last < 0.0006f) continue;
                    last = t;
                    var st = new Station { T = t, WA = Cham, WB = Cham };
                    foreach (var b in _bites[e])
                    {
                        if (!_part || !_mid && b.Deep < 0.025f) continue;
                        float u = (t - b.T) / b.Len;
                        if (u <= 0.001f || u >= 0.999f) continue;
                        float k = b.At(u);
                        st.WA += b.Deep * b.KA * k; st.WB += b.Deep * b.KB * k;
                        if (_near) st.Push = b.Deep * b.Hollow * k;
                    }
                    if (slots)
                        for (int k = 0; k < 2; k++) st.Gap |= t + _lo.x > SlotAt(k) - SlotHalf - 0.001f && t + _lo.x < SlotAt(k) + SlotHalf - 0.001f;
                    Vector3 p = Vector3.zero;
                    p[along] = _lo[along] + t; p[i] = si == 0 ? _lo[i] : _hi[i]; p[j] = sj == 0 ? _lo[j] : _hi[j];
                    st.A = Warp(p - nb * st.WA, na); st.B = Warp(p - na * st.WB, nb);
                    list.Add(st);
                }
                return list;
            }

            /// <summary>Chamfers, corners and faces.</summary>
            private void Shell()
            {
                var chain = new List<Station>[12];
                for (int e = 0; e < 12; e++)
                {
                    chain[e] = Chain(e);
                    int along = e / 4;
                    Vector3 na = Axis((along + 1) % 3, (e >> 1) & 1), nb = Axis((along + 2) % 3, e & 1), hint = (na + nb).normalized;
                    for (int k = 0; k + 1 < chain[e].Count; k++)
                    {
                        Station p = chain[e][k], q = chain[e][k + 1];
                        if (p.Gap) continue;
                        if (p.Push <= 0f && q.Push <= 0f) { Quad(p.A, q.A, q.B, p.B, hint); continue; }
                        Vector3 m = (p.A + p.B) * 0.5f - hint * p.Push, n = (q.A + q.B) * 0.5f - hint * q.Push;
                        Quad(p.A, q.A, n, m, (na * 2f + nb).normalized); Quad(m, n, q.B, p.B, (na + nb * 2f).normalized);
                    }
                }
                // the point of face "face" at one end of edge e
                Vector3 End(int e, int end, int face)
                {
                    var st = end == 0 ? chain[e][0] : chain[e][chain[e].Count - 1];
                    int i = (e / 4 + 1) % 3;
                    return face == i * 2 + ((e >> 1) & 1) ? st.A : st.B;
                }

                // corners
                for (int c = 0; c < 8; c++)
                {
                    int sx = c & 1, sy = (c >> 1) & 1, sz = (c >> 2) & 1;
                    int ex = Edge(0, sy, sz), ey = Edge(1, sz, sx), ez = Edge(2, sx, sy);
                    int fx = sx, fy = 2 + sy, fz = 4 + sz;
                    var ring = new List<Vector3>();
                    void Add(Vector3 p) { foreach (var o in ring) if ((o - p).sqrMagnitude < 4e-6f) return; ring.Add(p); }
                    bool kink = _broken[c] && _mid;
                    Add(End(ex, sx, fy)); Add(End(ex, sx, fz)); if (kink) Add(_jag[c, 2]);
                    Add(End(ey, sy, fz)); Add(End(ey, sy, fx)); if (kink) Add(_jag[c, 0]);
                    Add(End(ez, sz, fx)); Add(End(ez, sz, fy)); if (kink) Add(_jag[c, 1]);
                    Vector3 hint = new Vector3(sx * 2 - 1, sy * 2 - 1, sz * 2 - 1).normalized;
                    if (ring.Count < 3) continue;
                    if (ring.Count == 3) { Tri(ring[0], ring[1], ring[2], hint); continue; }
                    Vector3 mid = Vector3.zero;
                    foreach (var p in ring) mid += p;
                    mid = mid / ring.Count - hint * (_broken[c] ? _push[c] : 0f);
                    for (int k = 0; k < ring.Count; k++) Tri(mid, ring[k], ring[(k + 1) % ring.Count], hint);
                }

                // faces, without the underside
                for (int face = 0; face < 6; face++)
                {
                    if (face == 2) continue;
                    int a = face / 2, side = face & 1, pa = a == 0 ? 2 : 0, qa = a == 1 ? 2 : 1;
                    var poly = new List<Vector2>();
                    int EdgeTo(int other, int os, out int along)
                    {
                        along = 3 - a - other;
                        int i = (along + 1) % 3;
                        return i == a ? Edge(along, side, os) : Edge(along, os, side);
                    }
                    void Put(Vector3 v, float q)
                    {
                        var p = new Vector2(v[pa], q);
                        if (poly.Count == 0 || (poly[poly.Count - 1] - p).sqrMagnitude > 1e-7f) poly.Add(p);
                    }
                    void Run(int other, int os, bool up)
                    {
                        int e = EdgeTo(other, os, out int along), i = (along + 1) % 3;
                        var list = chain[e];
                        for (int k = 0; k < list.Count; k++)
                        {
                            var st = list[up ? k : list.Count - 1 - k];
                            Vector3 v = i == a && ((e >> 1) & 1) == side ? st.A : st.B;
                            // the row of the lift line is put back when the point is mapped
                            Put(v, along == qa && qa == 1 ? _lo.y + st.T : v[qa]);
                        }
                    }
                    void Kink(int ps, int qs)
                    {
                        var at = new int[3]; at[a] = side; at[pa] = ps; at[qa] = qs;
                        int c = at[0] + at[1] * 2 + at[2] * 4;
                        if (_broken[c] && _mid) Put(_jag[c, a], _jag[c, a][qa]);
                    }
                    Run(qa, 0, true); Kink(1, 0); Run(pa, 1, true); Kink(1, 1); Run(qa, 1, false); Kink(0, 1); Run(pa, 0, false); Kink(0, 0);
                    if (poly.Count > 1 && (poly[0] - poly[poly.Count - 1]).sqrMagnitude <= 1e-7f) poly.RemoveAt(poly.Count - 1);
                    Face(face, pa, qa, poly);
                }
            }

            private List<Hole> HolesOf(int face)
            {
                var list = new List<Hole>();
                if (face == 3)
                {
                    if (!_mid) return list;
                    if (_variant != 1) list.Add(new Hole { P0 = _anchorX - 0.065f, P1 = _anchorX + 0.065f, Q0 = -0.065f, Q1 = 0.065f, Kind = 1, C = new Vector2(_anchorX, 0f) });
                    else
                        for (int k = 0; k < 2; k++)
                        {
                            float x = (k * 2 - 1) * _h.Length * 0.23f;
                            list.Add(new Hole { P0 = x - 0.085f, P1 = x + 0.085f, Q0 = -0.035f, Q1 = 0.035f, Kind = 2, C = new Vector2(x, 0f) });
                        }
                }
                else if (face >= 4)
                {
                    if (_near) list.AddRange(_holes[face]);
                    if (_variant == 2 && _mid) for (int k = 0; k < 2; k++) list.Add(new Hole { P0 = SlotAt(k) - SlotHalf, P1 = SlotAt(k) + SlotHalf, Q0 = -1f, Q1 = SlotHigh, Kind = 3, C = new Vector2(SlotAt(k), 0f) });
                }
                return list;
            }

            private static List<Vector2> Clip(List<Vector2> p, int axis, float at, bool keepAbove)
            {
                var o = new List<Vector2>();
                for (int i = 0; i < p.Count; i++)
                {
                    Vector2 a = p[i], b = p[(i + 1) % p.Count];
                    float da = ((axis == 0 ? a.x : a.y) - at) * (keepAbove ? 1f : -1f), db = ((axis == 0 ? b.x : b.y) - at) * (keepAbove ? 1f : -1f);
                    if (da >= 0f) o.Add(a);
                    if (da > 0f && db < 0f || da < 0f && db > 0f) { var c = Vector2.Lerp(a, b, da / (da - db)); if (axis == 0) c.x = at; else c.y = at; o.Add(c); }
                }
                return o;
            }

            private void Face(int face, int pa, int qa, List<Vector2> poly)
            {
                int a = face / 2, side = face & 1;
                Vector3 n = Axis(a, side);
                float plane = side == 0 ? _lo[a] : _hi[a];
                Vector3 Map(Vector2 p) { var v = Vector3.zero; v[a] = plane; v[pa] = p.x; v[qa] = p.y; return Warp(v, n); }

                var holes = HolesOf(face);
                var cuts = new List<float>();
                void Cut(float q) { foreach (float o in cuts) if (Mathf.Abs(o - q) < 0.0005f) return; cuts.Add(q); }
                foreach (var o in holes) { if (o.Q0 > -0.5f) Cut(o.Q0); Cut(o.Q1); }
                bool lift = _mid && qa == 1;
                if (lift) { Cut(_yj - LiftUnder); Cut(_yj); Cut(_yj + LiftOver); }
                cuts.Sort();

                var pieces = new List<List<Vector2>>();
                for (int k = 0; k <= cuts.Count; k++)
                {
                    float q0 = k == 0 ? -10f : cuts[k - 1], q1 = k == cuts.Count ? 10f : cuts[k];
                    var band = Clip(Clip(poly, 1, q0, true), 1, q1, false);
                    if (band.Count < 3) continue;
                    var here = holes.FindAll(o => o.Q0 < q1 - 0.001f && o.Q1 > q0 + 0.001f);
                    here.Sort((x, y) => x.P0.CompareTo(y.P0));
                    float x0 = -10f;
                    for (int i = 0; i <= here.Count; i++)
                    {
                        float x1 = i < here.Count ? here[i].P0 : 10f;
                        var piece = Clip(Clip(band, 0, x0, true), 0, x1, false);
                        if (piece.Count >= 3) pieces.Add(piece);
                        if (i < here.Count) x0 = here[i].P1;
                    }
                }
                // points on the cut lines, so that two bands meet point for point
                var line = new List<Vector2>();
                foreach (var piece in pieces) foreach (var p in piece) foreach (float q in cuts) if (Mathf.Abs(p.y - q) < 0.0002f) line.Add(p);
                if (lift && _near && face >= 4)
                    foreach (float q in new[] { _yj - LiftUnder, _yj, _yj + LiftOver }) for (int i = 1; i < 3; i++) line.Add(new Vector2(_wx[i], q));
                foreach (var piece in pieces)
                {
                    var p = new List<Vector2>();
                    for (int i = 0; i < piece.Count; i++)
                    {
                        Vector2 x = piece[i], y = piece[(i + 1) % piece.Count];
                        if (p.Count == 0 || (p[p.Count - 1] - x).sqrMagnitude > 1e-7f) p.Add(x);
                        if (Mathf.Abs(x.y - y.y) > 0.0002f) continue;
                        bool cut = false;
                        foreach (float q in cuts) cut |= Mathf.Abs(x.y - q) < 0.0002f;
                        if (!cut) continue;
                        var add = line.FindAll(v => Mathf.Abs(v.y - x.y) < 0.0002f && v.x > Mathf.Min(x.x, y.x) + 0.001f && v.x < Mathf.Max(x.x, y.x) - 0.001f);
                        add.Sort((u, v) => y.x > x.x ? u.x.CompareTo(v.x) : v.x.CompareTo(u.x));
                        foreach (var v in add) if ((p[p.Count - 1] - v).sqrMagnitude > 1e-6f) p.Add(v);
                    }
                    if (p.Count > 1 && (p[0] - p[p.Count - 1]).sqrMagnitude <= 1e-7f) p.RemoveAt(p.Count - 1);
                    if (p.Count < 3) continue;
                    var t = DetailKit.Triangulate(p.ToArray());
                    for (int i = 0; i < t.Count; i += 3) Tri(Map(p[t[i]]), Map(p[t[i + 1]]), Map(p[t[i + 2]]), n);
                }

                foreach (var o in holes)
                {
                    Vector3 P(float u, float v, float deep) => Map(new Vector2(u, v)) - n * deep;
                    if (o.Kind == 0) Pocket(o, n, P, 5);
                    else if (o.Kind == 1) Anchor(o, n, P);
                    else if (o.Kind == 2) Lifting(o, n, P);
                    else Slot(o, n, side);
                }
                // far off a fork slot is only a shaded patch
                if (_variant == 2 && !_mid && _part && face >= 4)
                    for (int k = 0; k < 2; k++)
                    {
                        float x = SlotAt(k), z = plane + n.z * 0.001f;
                        Vector3 shade = new Vector3(0f, -0.85f, n.z * 0.5f).normalized;
                        Vector3 A = new Vector3(x - SlotHalf, Cham, z), B = new Vector3(x + SlotHalf, Cham, z), C = new Vector3(x + SlotHalf, SlotHigh, z), D = new Vector3(x - SlotHalf, SlotHigh, z);
                        _s.Quad(A, B, C, D, shade);
                    }
            }

            private delegate Vector3 OnFace(float u, float v, float deep);

            /// <summary>The face round a round hole, from the corners of its square, and the hole as a shallow cone or a cup.</summary>
            private Vector3[] Rim(Hole o, Vector3 n, OnFace P, float radius, int sides, Vector3[] off)
            {
                var rect = new[] { P(o.P1, o.Q1, 0f), P(o.P0, o.Q1, 0f), P(o.P0, o.Q0, 0f), P(o.P1, o.Q0, 0f) };
                var mouth = new Vector3[sides]; var quarter = new int[sides];
                for (int k = 0; k < sides; k++)
                {
                    float w = (k + 0.5f) * Mathf.PI * 2f / sides;
                    var p = new Vector2(o.C.x + Mathf.Cos(w) * radius, o.C.y + Mathf.Sin(w) * radius);
                    mouth[k] = P(p.x, p.y, 0f);
                    off[k] = mouth[k] - P(o.C.x, o.C.y, 0f);
                    quarter[k] = (int)(w / (Mathf.PI * 0.5f)) & 3;
                }
                for (int k = 0; k < sides; k++)
                {
                    int m = (k + 1) % sides;
                    Tri(mouth[k], rect[quarter[k]], mouth[m], n);
                    for (int c = quarter[k]; c != quarter[m]; c = (c + 1) & 3) Tri(rect[c], rect[(c + 1) & 3], mouth[m], n);
                }
                return mouth;
            }

            private void Pocket(Hole o, Vector3 n, OnFace P, int sides)
            {
                var off = new Vector3[sides];
                var mouth = Rim(o, n, P, o.R, sides, off);
                Vector3 floor = P(o.C.x, o.C.y - o.R * 0.15f, o.Deep);
                for (int k = 0; k < sides; k++) { int m = (k + 1) % sides; Tri(mouth[k], mouth[m], floor, n * o.R - (off[k] + off[m]) * 0.5f * (o.Deep / o.R)); }
            }

            /// <summary>Half round recess of the pin anchor.</summary>
            private void Anchor(Hole o, Vector3 n, OnFace P)
            {
                int sides = 6;
                var off = new Vector3[sides];
                var mouth = Rim(o, n, P, 0.047f, sides, off);
                var mid = new Vector3[sides]; var floor = new Vector3[sides];
                for (int k = 0; k < sides; k++) { mid[k] = P(o.C.x, o.C.y, 0.024f) + off[k] * (0.037f / 0.047f); floor[k] = P(o.C.x, o.C.y, 0.045f) + off[k] * (0.018f / 0.047f); }
                for (int k = 0; k < sides; k++)
                {
                    int m = (k + 1) % sides;
                    Vector3 to = -(off[k] + off[m]).normalized;
                    Quad(mouth[k], mouth[m], mid[m], mid[k], to + n * 0.4f);
                    Quad(mid[k], mid[m], floor[m], floor[k], to * 0.7f + n);
                }
                for (int k = 1; k + 1 < sides; k++) Tri(floor[0], floor[k], floor[k + 1], n);
            }

            /// <summary>A pocket for a cast in lifting loop.</summary>
            private void Lifting(Hole o, Vector3 n, OnFace P)
            {
                Vector3[] top = { P(o.P0, o.Q0, 0f), P(o.P1, o.Q0, 0f), P(o.P1, o.Q1, 0f), P(o.P0, o.Q1, 0f) };
                float k = _near ? 0.008f : 0f;
                Vector3[] low = { P(o.P0 + k, o.Q0 + k, 0.04f), P(o.P1 - k, o.Q0 + k, 0.04f), P(o.P1 - k, o.Q1 - k, 0.04f), P(o.P0 + k, o.Q1 - k, 0.04f) };
                Vector3 centre = P(o.C.x, o.C.y, 0.02f);
                for (int i = 0; i < 4; i++) { int m = (i + 1) & 3; Vector3 to = centre - (top[i] + top[m]) * 0.5f; to.y = 0f; Quad(top[i], top[m], low[m], low[i], to.normalized + n * 0.2f); }
                Quad(low[0], low[1], low[2], low[3], n);
            }

            /// <summary>A blind fork slot at the foot.</summary>
            private void Slot(Hole o, Vector3 n, int side)
            {
                float x0 = o.P0, x1 = o.P1, zf = side == 0 ? _lo.z : _hi.z, zb = zf - n.z * SlotDeep, cut = _near ? 0.02f : 0f, lean = _near ? 0.01f : 0f, top = SlotHigh;
                Vector3[] front =
                {
                    new Vector3(x0, 0f, zf - n.z * Cham), new Vector3(x0, Cham, zf), new Vector3(x0, top - cut, zf), new Vector3(x0 + cut, top, zf),
                    new Vector3(x1 - cut, top, zf), new Vector3(x1, top - cut, zf), new Vector3(x1, Cham, zf), new Vector3(x1, 0f, zf - n.z * Cham)
                };
                Vector3[] back =
                {
                    new Vector3(x0 + lean, 0f, zb), new Vector3(x0 + lean, 0f, zb), new Vector3(x0 + lean, top - cut - lean * 0.5f, zb), new Vector3(x0 + cut + lean, top - lean * 0.5f, zb),
                    new Vector3(x1 - cut - lean, top - lean * 0.5f, zb), new Vector3(x1 - lean, top - cut - lean * 0.5f, zb), new Vector3(x1 - lean, 0f, zb), new Vector3(x1 - lean, 0f, zb)
                };
                Vector3 centre = new Vector3(o.C.x, 0.02f, (zf + zb) * 0.5f);
                for (int i = 0; i + 1 < 8; i++)
                {
                    Vector3 to = centre - (front[i] + front[i + 1]) * 0.5f; to.z = 0f;
                    Quad(front[i], front[i + 1], back[i + 1], back[i], to.normalized);
                }
                for (int i = 2; i < 6; i++) Tri(back[0], back[i], back[i + 1], n);
                if (cut > 0f) { Tri(front[2], new Vector3(x0, top, zf), front[3], n); Tri(front[4], new Vector3(x1, top, zf), front[5], n); }
            }

            private void Studs()
            {
                foreach (var d in _studs)
                {
                    Quaternion q = Quaternion.AngleAxis(d.Turn, Vector3.up);
                    Vector3 c = new Vector3(d.X, _high, d.Z);
                    Vector3 P(int k, float half, float y) => c + q * new Vector3(k == 0 || k == 3 ? -half : half, y, k < 2 ? -half : half);
                    Vector3 Out(int k) => q * (k == 0 ? Vector3.back : k == 1 ? Vector3.right : k == 2 ? Vector3.forward : Vector3.left);
                    if (d.Broken)
                    {
                        float half = StudBase - d.Pull;
                        for (int k = 0; k < 4; k++) { int m = (k + 1) & 3; Quad(P(k, StudBase, -0.001f), P(m, StudBase, -0.001f), P(m, half, d.Top(m)), P(k, half, d.Top(k)), Out(k) + Vector3.up * 0.6f); }
                        Tri(P(0, half, d.Top(0)), P(1, half, d.Top(1)), P(2, half, d.Top(2)), Vector3.up); Tri(P(0, half, d.Top(0)), P(2, half, d.Top(2)), P(3, half, d.Top(3)), Vector3.up);
                        continue;
                    }
                    float lip = 0f, ys = StudHigh - lip, hs = StudTop + lip * 0.7f;
                    for (int k = 0; k < 4; k++)
                    {
                        int m = (k + 1) & 3;
                        Quad(P(k, StudBase, -0.001f), P(m, StudBase, -0.001f), P(m, hs, ys), P(k, hs, ys), Out(k) + Vector3.up * 0.4f);
                        if (lip > 0f) Quad(P(k, hs, ys), P(m, hs, ys), P(m, StudTop - 0.004f, StudHigh), P(k, StudTop - 0.004f, StudHigh), Out(k) + Vector3.up);
                    }
                    float ht = lip > 0f ? StudTop - 0.004f : StudTop;
                    Quad(P(0, ht, StudHigh), P(1, ht, StudHigh), P(2, ht, StudHigh), P(3, ht, StudHigh), Vector3.up);
                }
            }

            private void Stones(DetailMap map)
            {
                // under a broken corner first, else under the deepest bite of a long edge
                var r = new DetailRng(_h.Seed, 31);
                float x = 0f, z = 0f, deep = 0f;
                for (int sz = 0; sz < 2; sz++)
                    foreach (var b in _bites[Edge(0, 1, sz)])
                        if (b.Deep > deep) { deep = b.Deep; x = _lo.x + b.T + b.Len * 0.5f; z = sz * 2 - 1; }
                for (int c = 0; c < 8; c++) if (_broken[c]) { x = (c & 1) == 0 ? _lo.x + 0.08f : _hi.x - 0.08f; z = c >= 4 ? 1f : -1f; deep = 1f; }
                if (deep <= 0f) return;
                const int n = 2;
                for (int i = 0; i < n; i++)
                {
                    float t = r.Next(), big = Mathf.Lerp(0.04f, 0.11f, t * t);
                    Stone(_h, map, _s, new Vector3(x + r.Range(-0.18f, 0.18f), 0f, z * (_hi.z + big * 0.55f + 0.1f * r.Next() * r.Next())), big, ref r, 0.15f);
                }
            }

            /// <summary>Pin head in its recess, or the two loops, none of it proud of the top.</summary>
            private void Steel()
            {
                if (_variant != 1)
                {
                    Vector3 c = new Vector3(_anchorX, _high, 0f);
                    Bent(_s, new[] { c + Vector3.down * 0.044f, c + Vector3.down * 0.02f }, 0.01f, 5);
                    Vector3 P(int k, float y) => c + new Vector3(Mathf.Cos(k * 1.0471976f) * 0.017f, y, Mathf.Sin(k * 1.0471976f) * 0.017f);
                    for (int k = 0; k < 6; k++) Quad(P(k, -0.02f), P(k + 1, -0.02f), P(k + 1, -0.011f), P(k, -0.011f), P(k, 0f) + P(k + 1, 0f) - 2f * c);
                    for (int k = 1; k < 5; k++) Tri(P(0, -0.011f), P(k, -0.011f), P(k + 1, -0.011f), Vector3.up);
                    return;
                }
                for (int i = -1; i < 2; i += 2)
                {
                    float x = i * _h.Length * 0.23f, y = _high;
                    Bent(_s, new[] { new Vector3(x - 0.05f, y - 0.042f, -0.012f), new Vector3(x - 0.042f, y - 0.012f, -0.002f), new Vector3(x, y - 0.01f, 0.01f), new Vector3(x + 0.042f, y - 0.012f, -0.002f), new Vector3(x + 0.05f, y - 0.042f, -0.012f) }, 0.008f, 5);
                }
            }
        }
    }
}
