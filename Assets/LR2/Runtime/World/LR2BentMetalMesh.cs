using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// The skin of one piece of a hit bar. The bar is cut into rings: many at a wound or a torn end, a few where it is bent, none where
    /// it is straight. Every ring has nine points on each of the four sides; at a wound the points of its side move onto circles, so
    /// that a round hole with a torn rim stands in a square bar without a gap in the skin. Two parts: the bar's own material, and bare
    /// steel (<see cref="Bare"/>) in the holes, on their rims and at the torn ends, whose texture runs from the soot inside (u 0)
    /// over bright steel to the darker edge of the paint (u 1).
    /// </summary>
    internal sealed class LR2BentMesh
    {
        public readonly List<Vector3> V = new List<Vector3>(4096), N = new List<Vector3>(4096);
        public readonly List<Vector4> T = new List<Vector4>(4096);
        public readonly List<Vector2> UV = new List<Vector2>(4096);
        public readonly List<int> Skin = new List<int>(16384), Bare = new List<int>(4096);

        private const int Q = 9, Ring = 4 * Q;
        private const float Wall = 0.0026f;
        private static readonly float[] Spread = { -1f, -0.72f, -0.44f, -0.2f, 0f, 0.2f, 0.44f, 0.72f, 1f };
        private static readonly float[] TornRings = { 0f, 0.003f, 0.007f, 0.012f, 0.019f, 0.029f, 0.043f, 0.062f, 0.09f };

        private struct Line { public float s; public int wound; public int row; public int torn; }     // wound: index or -1; torn: 1 low end, 2 high end
        private readonly List<Line> _lines = new List<Line>(128);
        private readonly List<LR2BentBar.Wound> _close = new List<LR2BentBar.Wound>(8);
        private readonly List<float> _s = new List<float>(128);
        private Vector3[] _mid = new Vector3[128], _u = new Vector3[128], _v = new Vector3[128], _t = new Vector3[128];
        private Vector3[] _p = new Vector3[128 * Ring];
        private bool[] _bare = new bool[128 * 4 * 8];

        public void Clear() { V.Clear(); N.Clear(); T.Clear(); UV.Clear(); Skin.Clear(); Bare.Clear(); }

        private static float Hash(uint seed, uint k) => LR2BentBar.Hash(seed, k);

        /// <summary>Adds one piece. <paramref name="origin"/> is taken off every point. <paramref name="tube"/>: a square bar is drawn as a
        /// round tube of this radius, as the detail shows it while it is whole (LR2DetailBars); 0 draws it as it is. Look only: the numbers
        /// of the bar, which the next rounds, the colliders and a replay use, are the old ones again afterwards.</summary>
        public void Add(LR2BentBar b, int piece, LR2BentBar[] all, Vector3 origin, float settle = 1f, float tube = 0f)
        {
            if (tube <= 0f || b.round) { _from = Vector2.zero; Piece(b, piece, all, origin, settle); return; }
            _from = new Vector2(b.HalfAcross(0), b.HalfAcross(1));
            float hu = b.hu, hv = b.hv;
            b.hu = b.hv = tube;
            b.round = true;
            try { Piece(b, piece, all, origin, settle); }
            finally { b.hu = hu; b.hv = hv; b.round = false; }
        }

        private Vector2 _from;      // half sides of the square that is drawn round, or zero

        /// <summary>A hole as it fits on the round tube: at the same share of its side, and never wider than that.</summary>
        private LR2BentBar.Hole Fit(LR2BentBar b, in LR2BentBar.Hole hole, int f)
        {
            var h = hole;
            if (_from.x <= 0f || !h.on) return h;
            float half = b.HalfAcross(f), small = Mathf.Min(1f, half * 0.9f / Mathf.Max(1e-5f, h.bare));
            h.radius *= small;
            h.bare *= small;
            float room = half * 0.96f - h.bare;
            h.across = Mathf.Clamp(h.across * half / ((f & 1) == 0 ? _from.x : _from.y), -room, room);
            return h;
        }

        private void Piece(LR2BentBar b, int piece, LR2BentBar[] all, Vector3 origin, float settle)
        {
            float lo = b.Low(piece), hi = b.High(piece);
            bool tornLo = piece > 0, tornHi = piece < b.cuts.Count;
            Rings(b, lo, hi, tornLo, tornHi);
            int n = _lines.Count;
            if (n < 2) return;
            Room(n);
            _s.Clear();
            for (int i = 0; i < n; i++) _s.Add(_lines[i].s);
            b.Line(piece, _s, _mid, all, settle);
            for (int i = 0; i < n; i++)
            {
                Vector3 t = Slope(_mid[Mathf.Max(0, i - 1)], _mid[i], _mid[Mathf.Min(n - 1, i + 1)]);
                if (t == Vector3.zero) t = b.dir;
                _t[i] = t;
                _u[i] = (b.u - t * Vector3.Dot(b.u, t)).normalized;
                _v[i] = Vector3.Cross(t, _u[i]);
            }
            System.Array.Clear(_bare, 0, n * 32);
            for (int i = 0; i < n; i++) Section(b, i, piece, lo, hi, tornLo, tornHi);
            Skins(b, n, origin);
            End(b, 0, tornLo, tornLo ? b.cuts[piece - 1].seed : 0u, origin);
            End(b, n - 1, tornHi, tornHi ? b.cuts[piece].seed : 0u, origin);
        }

        /// <summary>The direction of a line in its middle point; the nearer neighbour counts more.</summary>
        private static Vector3 Slope(Vector3 before, Vector3 at, Vector3 after)
        {
            Vector3 p = at - before, q = after - at;
            float lp = (float)System.Math.Sqrt(p.sqrMagnitude), lq = (float)System.Math.Sqrt(q.sqrMagnitude);
            if (lp < 1e-7f) return LR2BentBar.Unit(q);
            if (lq < 1e-7f) return LR2BentBar.Unit(p);
            return LR2BentBar.Unit(p * (lq / lp) + q * (lp / lq));
        }

        private void Room(int n)
        {
            if (_mid.Length >= n) return;
            int m = Mathf.Max(n, _mid.Length * 2);
            _mid = new Vector3[m]; _u = new Vector3[m]; _v = new Vector3[m]; _t = new Vector3[m];
            _p = new Vector3[m * Ring];
            _bare = new bool[m * 32];
        }

        // ------------------------------------------------------------------------------------------------ where the rings are

        private void Rings(LR2BentBar b, float lo, float hi, bool tornLo, bool tornHi)
        {
            _lines.Clear();
            void Plain(float s) { if (s > lo + 0.001f && s < hi - 0.001f) _lines.Add(new Line { s = s, wound = -1 }); }
            float whole = hi - lo;
            if (!tornLo) _lines.Add(new Line { s = lo, wound = -1, torn = 0 });
            if (!tornHi) _lines.Add(new Line { s = hi, wound = -1, torn = 0 });
            for (int i = 0; i < TornRings.Length; i++)
            {
                if (TornRings[i] > whole * 0.45f) break;
                if (tornLo) _lines.Add(new Line { s = lo + TornRings[i], wound = -1, torn = 1, row = i });
                if (tornHi) _lines.Add(new Line { s = hi - TornRings[i], wound = -1, torn = 2, row = i });
            }
            for (int w = 0; w < b.wounds.Count; w++)
            {
                float s = b.wounds[w].s;
                if (s < lo + LR2BentBar.Hand + 0.002f || s > hi - LR2BentBar.Hand - 0.002f) continue;
                for (int r = 0; r < 7; r++) _lines.Add(new Line { s = s + (r - 3) / 3f * LR2BentBar.Hand, wound = w, row = r + 1 });
                if (b.wounds[w].pock) continue;
                for (int side = -1; side <= 1; side += 2)
                    foreach (float d in s_dent) Plain(s + side * d);
            }
            bool blown = b.field != null && b.field.blasts.Count > 0 && !b.fixedBar;
            // only a length that something bent needs rings of its own
            float from = float.MaxValue, to = float.MinValue;
            void Bent(float s)
            {
                float h0 = lo, h1 = hi;
                foreach (var j in b.joints) { if (j.s <= s && j.s > h0) h0 = j.s; if (j.s >= s && j.s < h1) h1 = j.s; }
                from = Mathf.Min(from, h0); to = Mathf.Max(to, h1);
            }
            foreach (var k in b.knocks)
            {
                if (k.s < lo || k.s > hi) continue;
                Bent(k.s);
                Plain(k.s);
                foreach (float d in s_knock) { Plain(k.s - d); Plain(k.s + d); }
            }
            if (tornLo) { Bent(lo); Plain(lo + 0.13f); }
            if (tornHi) { Bent(hi); Plain(hi - 0.13f); }
            if (blown || b.cuts.Count > 0 && b.joints.Count < 3) { from = lo; to = hi; }
            if (to > from)
            {
                float gap = blown ? 0.1f : 0.09f;
                int n = Mathf.Clamp(Mathf.CeilToInt((to - from) / gap), 1, 90);
                for (int i = 0; i <= n; i++) Plain(Mathf.Lerp(from, to, i / (float)n));
            }
            _lines.Sort((x, y) => x.s.CompareTo(y.s));
            // the rings of wounds and torn ends stay together; others give way to them and to each other
            for (int i = _lines.Count - 2; i > 0; i--)
            {
                var l = _lines[i];
                if (l.wound >= 0 || l.torn != 0) continue;
                bool inside = false;
                for (int w = 0; w < b.wounds.Count && !inside; w++) inside = Mathf.Abs(b.wounds[w].s - l.s) < LR2BentBar.Hand + 0.002f;
                if (inside || l.s - _lines[i - 1].s < 0.0045f || _lines[i + 1].s - l.s < 0.0045f) _lines.RemoveAt(i);
            }
            // a wound close to a torn end: the end's own rings beyond it would cut through it
            for (int i = _lines.Count - 2; i > 0; i--)
            {
                var l = _lines[i];
                if (l.wound >= 0 || l.torn == 0) continue;
                for (int w = 0; w < b.wounds.Count; w++)
                    if (Mathf.Abs(b.wounds[w].s - l.s) < LR2BentBar.Hand + 0.001f) { _lines.RemoveAt(i); break; }
            }
        }

        private static readonly float[] s_dent = { 0.02f, 0.03f, 0.045f }, s_knock = { 0.012f, 0.026f, 0.045f, 0.075f };

        // ------------------------------------------------------------------------------------------------ one ring

        private void Section(LR2BentBar b, int i, int piece, float lo, float hi, bool tornLo, bool tornHi)
        {
            var line = _lines[i];
            var wound = line.wound >= 0 ? b.wounds[line.wound] : null;
            // how flat it is here, and which way: the wall folds in where it was hit
            Vector2 flat = Vector2.zero;
            foreach (var k in b.knocks)
            {
                float d = (line.s - k.s) / 0.04f;
                if (d * d > 9f) continue;
                flat += new Vector2(Vector3.Dot(k.push, b.u), Vector3.Dot(k.push, b.v)) * (6.5f * Mathf.Exp(-d * d));
            }
            if (tornLo) flat += Pinch(b, b.cuts[piece - 1], line.s - lo);
            if (tornHi) flat += Pinch(b, b.cuts[piece], hi - line.s);
            float q = Mathf.Min(0.55f, flat.magnitude);
            Vector2 fold = q > 1e-4f ? flat.normalized : Vector2.right, wide = new Vector2(-fold.y, fold.x);

            _close.Clear();
            foreach (var w in b.wounds) if (Mathf.Abs(w.s - line.s) < 0.064f) _close.Add(w);

            // the tear ends before the next wound begins
            float torn = Mathf.Min(0.052f, (hi - lo) * 0.42f);
            if (line.torn != 0)
            {
                float end = line.torn == 1 ? lo : hi;
                foreach (var w in b.wounds)
                {
                    float d = line.torn == 1 ? w.s - end : end - w.s;
                    if (d > 0f) torn = Mathf.Min(torn, d - LR2BentBar.Hand - 0.002f);
                }
                torn = Mathf.Max(torn, 0.013f);
            }

            for (int f = 0; f < 4; f++)
            {
                float half = b.HalfAcross(f);
                Vector2 n = b.Normal(f);
                for (int j = 0; j < Q; j++)
                {
                    float across = Spread[j] * half, along = 0f, sink = 0f;
                    if (wound != null && wound.face[f].on && j >= 1 && j <= 7)
                    {
                        var h = Fit(b, wound.face[f], f);
                        int x = j - 4, y = line.row - 4, level = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y));      // 3 rim of the paint, 2 rim of the hole, 1 and 0 in it
                        float angle = Around(x, y, level);
                        uint tooth = (uint)Mathf.RoundToInt(angle * 24f / (2f * Mathf.PI)) % 24u;
                        float r = level == 3 ? h.bare * Mathf.Lerp(0.72f, 1f, Hash(h.seed, 40u + tooth))
                                : level == 2 ? h.radius * Mathf.Lerp(0.84f, 1.08f, Hash(h.seed, 70u + tooth))
                                : level == 1 ? h.radius * 0.62f : 0f;
                        across = h.across + Mathf.Cos(angle) * r;
                        along = wound.s + h.ds + Mathf.Sin(angle) * r - line.s;
                        float into = h.exit ? 1f : 0.6f;
                        if (h.through)
                            sink = level == 2 ? (h.exit ? -Mathf.Lerp(0.0012f, 0.0048f, Hash(h.seed, 100u + tooth)) : 0.0012f)
                                 : level == 1 ? 0.005f * into : level == 0 ? 0.009f : h.exit ? -0.0007f : 0f;
                        else sink = level == 1 ? h.depth * 0.12f : level == 0 ? h.depth * 0.16f : 0f;
                    }
                    Vector2 rest = b.OnFace(f, across), at = rest;
                    float s = line.s + along;
                    // dents: the skin goes in around every hole, also over the edge of the bar
                    for (int k = 0; k < _close.Count; k++)
                    {
                        var w = _close[k];
                        float away = s - w.s;
                        for (int g = 0; g < 4; g++)
                        {
                            if (!w.face[g].on) continue;
                            var h = Fit(b, w.face[g], g);
                            Vector2 c = rest - b.OnFace(g, h.across);
                            float ds = away - h.ds, soft = h.exit ? 0.009f : 0.004f + h.radius * 2.4f, e = (c.sqrMagnitude + ds * ds) / (soft * soft);
                            if (e > 7f) continue;
                            Vector2 to = b.round ? b.OnFace(g, h.across) / b.hu : b.Normal(g);
                            at += to * ((h.exit ? h.depth : -h.depth) * Mathf.Exp(-e));
                        }
                    }
                    if (sink != 0f) at -= (b.round ? rest / b.hu : n) * sink;
                    if (q > 1e-4f)
                    {
                        float x = Vector2.Dot(at, fold), y = Vector2.Dot(at, wide);
                        // folded more on the side the round came from
                        float share = x < 0f ? 1.25f : 0.75f;
                        at = fold * (x * Mathf.Max(0.3f, 1f - q * share)) + wide * (y * (1f + 0.42f * q));
                    }
                    if (line.torn != 0)
                    {
                        float d = TornRings[line.row], jag = Jag(line.torn == 1 ? b.cuts[piece - 1] : b.cuts[piece], f, j, b, out float lip);
                        jag *= torn / 0.052f;
                        float fade = Mathf.Clamp01(1f - d / torn);
                        // where the paint ends the line is ragged by itself
                        float flake = line.row >= 2 && line.row <= 3 && torn > 0.03f ? (Hash((uint)(f * 8 + j) & 31u, 500u + (uint)piece) - 0.5f) * 0.006f * Mathf.Clamp01(1f - jag / 0.05f) : 0f;
                        along += (line.torn == 1 ? 1f : -1f) * ((0.002f + jag) * fade + flake);
                        // the thin tongues between the cracks curl out or in
                        at += at.normalized * (lip * fade * fade);
                    }
                    _p[i * Ring + f * Q + j] = _mid[i] + _t[i] * along + _u[i] * at.x + _v[i] * at.y;
                }
                if (wound != null && wound.face[f].on && line.row < 7)
                    for (int j = 1; j < 7; j++) _bare[i * 32 + f * 8 + j] = true;
                if (line.torn == 1 && line.row < 3 || line.torn == 2 && line.row > 0 && line.row <= 3)
                    for (int j = 0; j < 8; j++) _bare[i * 32 + f * 8 + j] = true;
            }
        }

        private static Vector2 Pinch(LR2BentBar b, in LR2BentBar.Cut c, float d)
        {
            if (d > 0.13f) return Vector2.zero;
            float k = d / 0.05f;
            return new Vector2(Vector3.Dot(c.way, b.u), Vector3.Dot(c.way, b.v)) * (Mathf.Lerp(0.3f, 0.5f, Hash(c.seed, 6)) * Mathf.Exp(-k * k));
        }

        /// <summary>The tear: how far the end is torn back at this place round the bar, and how its tongue is turned.</summary>
        private static float Jag(in LR2BentBar.Cut c, int f, int j, LR2BentBar b, out float lip)
        {
            uint seed = c.seed;
            float w = f * 8 + j;       // 0..32 round the bar; the corner belongs to both sides
            float Wave(float of, uint k)
            {
                float x = w / 32f * of;
                int i = Mathf.FloorToInt(x);
                float t = x - i, p = Hash(seed, k + (uint)(i % (int)of)), q = Hash(seed, k + (uint)((i + 1) % (int)of));
                return Mathf.Lerp(p, q, t);
            }
            float big = Wave(5f, 200u), small = Wave(16f, 300u);
            lip = (Wave(6f, 400u) - 0.42f) * 0.015f * Mathf.Clamp01(b.hu / 0.02f);
            // what is left of the holes the break ran through: round bites in the side the rounds came from and in the far one
            float bite = 0f;
            Vector2 way = new Vector2(Vector3.Dot(c.way, b.u), Vector3.Dot(c.way, b.v));
            for (int k = 0; k < 3; k++)
            {
                float turn = (k == 1 ? Mathf.Atan2(way.y, way.x) : Mathf.Atan2(-way.y, -way.x)) / (2f * Mathf.PI) + (Hash(seed, 500u + (uint)k) - 0.5f) * 0.2f;
                float at = (w + 4f) / 32f - 0.125f - turn;
                at -= Mathf.Round(at);
                float x = at / Mathf.Lerp(0.035f, 0.06f, Hash(seed, 510u + (uint)k));
                if (x * x < 1f) bite = Mathf.Max(bite, Mathf.Sqrt(1f - x * x) * Mathf.Lerp(0.007f, 0.014f, Hash(seed, 520u + (uint)k)));
            }
            return big * big * 0.022f + small * 0.007f + bite;
        }

        /// <summary>The angle of a point on its square, evenly spread round it.</summary>
        private static float Around(int x, int y, int level)
        {
            if (level == 0) return 0f;
            float k = level, a;
            if (x == level && y > -level) a = y / k;                 // -1..1 : right
            else if (y == level) a = 2f - x / k;                      // 1..3 : top
            else if (x == -level) a = 4f - y / k;                     // 3..5 : left
            else a = 6f + x / k;                                      // 5..7 : bottom
            return a * Mathf.PI * 0.25f;
        }

        // ------------------------------------------------------------------------------------------------ the skin

        private Vector3 At(int i, int f, int j)
        {
            if (j < 0) { f = (f + 3) & 3; j += Q - 1; }
            else if (j >= Q) { f = (f + 1) & 3; j -= Q - 1; }
            return _p[i * Ring + f * Q + j];
        }

        private Vector3 NormalAt(LR2BentBar b, int i, int f, int j, int n)
        {
            Vector3 along = Slope(At(Mathf.Max(0, i - 1), f, j), At(i, f, j), At(Mathf.Min(n - 1, i + 1), f, j));
            Vector3 across = b.round ? At(i, f, j + 1) - At(i, f, j - 1) : _p[i * Ring + f * Q + Mathf.Min(Q - 1, j + 1)] - _p[i * Ring + f * Q + Mathf.Max(0, j - 1)];
            Vector3 c = Vector3.Cross(across, along);
            if (c.sqrMagnitude > 1e-24f) return LR2BentBar.Unit(c);
            Vector2 o = b.Normal(f);
            return _u[i] * o.x + _v[i] * o.y;
        }

        private void Skins(LR2BentBar b, int n, Vector3 origin)
        {
            int start = V.Count;
            for (int i = 0; i < n; i++)
                for (int f = 0; f < 4; f++)
                    for (int j = 0; j < Q; j++)
                    {
                        V.Add(_p[i * Ring + f * Q + j] - origin);
                        N.Add(NormalAt(b, i, f, j, n));
                        T.Add(new Vector4(_t[i].x, _t[i].y, _t[i].z, -1f));
                        UV.Add(new Vector2((f + (Spread[j] + 1f) * 0.5f) * 0.25f, _lines[i].s));
                    }
            for (int i = 0; i + 1 < n; i++)
                for (int f = 0; f < 4; f++)
                {
                    for (int j = 0; j < Q - 1; j++)
                    {
                        if (_bare[i * 32 + f * 8 + j]) continue;
                        int k = start + i * Ring + f * Q + j;
                        Quad(Skin, k, k + 1, k + Ring, k + Ring + 1);
                    }
                    if (_bare[i * 32 + f * 8 + 1]) Steel(b, start, i, f, n);
                }
        }

        private static void Quad(List<int> to, int a, int b, int c, int d) { to.Add(a); to.Add(b); to.Add(c); to.Add(b); to.Add(d); to.Add(c); }

        /// <summary>The bare cells between ring i and the next on one side, with points of their own (another texture place).</summary>
        private void Steel(LR2BentBar b, int start, int i, int f, int n)
        {
            bool torn = _lines[i].torn != 0;
            int from = torn ? 0 : 1, to = torn ? 8 : 7;
            int first = V.Count;
            for (int r = 0; r < 2; r++)
            {
                var line = _lines[i + r];
                for (int j = from; j <= to; j++)
                {
                    int k = start + (i + r) * Ring + f * Q + j;
                    V.Add(V[k]); N.Add(N[k]); T.Add(T[k]);
                    float u;
                    if (torn) u = line.row == 0 ? 0.32f : line.row == 1 ? 0.6f : line.row == 2 ? 0.82f : 1f;
                    else
                    {
                        int level = Mathf.Max(Mathf.Abs(j - 4), Mathf.Abs(line.row - 4));
                        bool through = b.wounds[line.wound].face[f].through;
                        u = level == 3 ? 1f : level == 2 ? through ? 0.3f : 0.62f : level == 1 ? through ? 0.1f : 0.5f : through ? 0f : 0.42f;
                    }
                    UV.Add(new Vector2(u, (f * 8 + j) / 32f * 2f + line.s * 6f));
                }
            }
            int w = to - from + 1;
            for (int j = 0; j < w - 1; j++) Quad(Bare, first + j, first + j + 1, first + j + w, first + j + w + 1);
        }

        // ------------------------------------------------------------------------------------------------ the ends

        private void End(LR2BentBar b, int i, bool torn, uint seed, Vector3 origin)
        {
            bool high = i > 0;
            Vector3 mid = Vector3.zero;
            for (int f = 0; f < 4; f++) for (int j = 0; j < Q - 1; j++) mid += _p[i * Ring + f * Q + j];
            mid /= 32f;
            if (!torn) { Cap(Skin, i, mid - origin, high ? _t[i] : -_t[i], high, 0, origin); return; }
            // over the thickness of the wall to the inside, a hand's breadth down the tube, and closed there
            Vector3 inward = high ? -_t[i] : _t[i];
            int start = V.Count, rows = 4;
            for (int r = 0; r < rows; r++)
            {
                // deep in the tube the hole is the plain one again
                int from = r == 3 ? DeepRing(i, 0.05f) : i;
                Vector3 centre = r == 3 ? Middle(from) : mid;
                Vector3 face = inward;
                float depth = r <= 1 ? 0f : r == 2 ? 0.006f : 0f;
                for (int f = 0; f < 4; f++)
                    for (int j = 0; j < Q; j++)
                    {
                        Vector3 p = _p[from * Ring + f * Q + j], c = centre + _t[from] * Vector3.Dot(p - centre, _t[from]), o = p - c;
                        float size = o.magnitude;
                        Vector3 way = size > 1e-6f ? o / size : _u[from];
                        float thin = r == 0 ? 0f : Mathf.Min(Wall, size * 0.4f);
                        V.Add(c + way * (size - thin) + face * depth - origin);
                        N.Add(r <= 1 ? (r == 0 ? LR2BentBar.Unit(way - face) : LR2BentBar.Unit(-way - face)) : -way);
                        T.Add(new Vector4(_t[i].x, _t[i].y, _t[i].z, -1f));
                        UV.Add(new Vector2(r == 0 ? 0.36f : r == 1 ? 0.3f : r == 2 ? 0.14f : 0f, (f * 8 + j) / 16f));
                    }
            }
            for (int r = 0; r + 1 < rows; r++)
                for (int f = 0; f < 4; f++)
                    for (int j = 0; j < Q - 1; j++)
                    {
                        int k = start + r * Ring + f * Q + j;
                        if (high) Quad(Bare, k, k + 1, k + Ring, k + Ring + 1); else Quad(Bare, k + 1, k, k + Ring + 1, k + Ring);
                    }
            int deep = start + (rows - 1) * Ring, hub = V.Count;
            Vector3 m = Middle(DeepRing(i, 0.05f)) - origin;
            V.Add(m); N.Add(-inward); T.Add(new Vector4(_u[i].x, _u[i].y, _u[i].z, -1f)); UV.Add(Vector2.zero);
            for (int f = 0; f < 4; f++)
                for (int j = 0; j < Q - 1; j++)
                {
                    int k = deep + f * Q + j;
                    if (high) { Bare.Add(hub); Bare.Add(k); Bare.Add(k + 1); } else { Bare.Add(hub); Bare.Add(k + 1); Bare.Add(k); }
                }
        }

        private Vector3 Middle(int i)
        {
            Vector3 mid = Vector3.zero;
            for (int f = 0; f < 4; f++) for (int j = 0; j < Q - 1; j++) mid += _p[i * Ring + f * Q + j];
            return mid / 32f;
        }

        private int DeepRing(int i, float depth)
        {
            int step = i == 0 ? 1 : -1, k = i;
            while (k + step >= 0 && k + step < _lines.Count && Mathf.Abs(_lines[k].s - _lines[i].s) < depth) k += step;
            return k;
        }

        private void Cap(List<int> to, int i, Vector3 mid, Vector3 normal, bool high, float u, Vector3 origin)
        {
            int first = V.Count;
            var tangent = new Vector4(_u[i].x, _u[i].y, _u[i].z, -1f);
            V.Add(mid); N.Add(normal); T.Add(tangent); UV.Add(new Vector2(u, 0f));
            for (int f = 0; f < 4; f++)
                for (int j = 0; j < Q; j++) { V.Add(_p[i * Ring + f * Q + j] - origin); N.Add(normal); T.Add(tangent); UV.Add(new Vector2(u, (f * 8 + j) / 32f)); }
            for (int f = 0; f < 4; f++)
                for (int j = 0; j < Q - 1; j++)
                {
                    int k = first + 1 + f * Q + j;
                    if (high) { to.Add(first); to.Add(k); to.Add(k + 1); } else { to.Add(first); to.Add(k + 1); to.Add(k); }
                }
        }

        // ------------------------------------------------------------------------------------------------ the steel

        /// <summary>The colours of <see cref="Bare"/>: u soot, burnt rim, bright steel with fine scratches, the heat's darker edge; v runs round. In sRGB.</summary>
        public static Color32[] SteelTexture(int w, int h)
        {
            var c = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float wave = 0.03f * Mathf.Sin(y * 2f * Mathf.PI * 3f / h + 1f) + 0.02f * Mathf.Sin(y * 2f * Mathf.PI * 7f / h);
                float streak = LR2BentBar.Hash(77u, (uint)y);
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w, grain = LR2BentBar.Hash((uint)(x + 1), (uint)y);
                    float steel = 0.63f + 0.10f * (streak - 0.5f) + 0.07f * (grain - 0.5f);
                    float soot = Mathf.InverseLerp(0.18f, 0.40f, u + wave), edge = Mathf.InverseLerp(0.74f, 1.0f, u + wave * 1.5f + 0.06f * (streak - 0.5f));
                    float v = Mathf.Lerp(0.045f, steel, soot * soot * (3f - 2f * soot));
                    v = Mathf.Lerp(v, 0.23f, edge * edge * 0.95f);
                    // the heat leaves a brown tone where the paint begins
                    float warm = 0.035f * edge + 0.02f * (1f - soot);
                    c[y * w + x] = new Color(Mathf.Clamp01(v + warm), Mathf.Clamp01(v + warm * 0.25f), Mathf.Clamp01(v - warm * 0.55f), 1f);
                }
            }
            return c;
        }
    }
}
