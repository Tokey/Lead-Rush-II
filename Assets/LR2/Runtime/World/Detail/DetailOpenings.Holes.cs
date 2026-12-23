using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    internal sealed partial class DetailOpenings
    {
        /// <summary>One opening. x along the wall line, y up from its foot, z to the outside; F is the outer face.</summary>
        private sealed partial class Hole
        {
            private enum Jamb
            {
                /// <summary>Steel channel round the end of the wall, for lorry gates.</summary>
                Channel,
                /// <summary>Pressed steel door frame with a rebate.</summary>
                Pressed,
                /// <summary>Cast concrete surround.</summary>
                Cast,
                /// <summary>The frame is gone: bare courses.</summary>
                Bare
            }
            private enum Closing { None, Shutter, Slide, Leaves }

            private readonly DetailOpening _o; private readonly DetailWall _w; private readonly DetailMap _map; private readonly DetailSink s;
            private readonly float F, x0, x1, y0, y1, W, H; private readonly int _seed; private readonly Stuff _stuff;
            private DetailRng _r;
            /// <summary>Closed by a roller shutter.</summary>
            private bool _roller;

            public Hole(DetailOpening o, DetailMap map, DetailSink sink)
            {
                _o = o; _w = o.Wall; _map = map; s = sink; F = o.Wall.Thick * 0.5f; _seed = o.Seed; _r = new DetailRng(o.Seed, 3);
                x0 = o.Rect.xMin; x1 = o.Rect.xMax; y0 = o.Rect.yMin; y1 = o.Rect.yMax; W = x1 - x0; H = y1 - y0; _stuff = Of(o.Owner);
            }

            private float X(int side) => side > 0 ? x1 : x0;
            /// <summary>Held by the wall beside the opening.</summary>
            private void FixSide(int side, float a, float b, float wide = 0.12f) => _w.Fix(s, side > 0 ? Rect.MinMaxRect(x1, a, x1 + wide, b) : Rect.MinMaxRect(x0 - wide, a, x0, b));
            private void FixOver(float a, float b, float high = 0.2f) => _w.Fix(s, Rect.MinMaxRect(a, y1, b, y1 + high));

            public void Draw()
            {
                if (_o.Kind == OpeningKind.Window) { Window(); return; }
                bool gate = W >= 2.2f;
                float pick = _r.Next();
                var closing = Closing.None;
                Jamb jamb;
                if (_o.Kind == OpeningKind.Gate)
                {
                    closing = _stuff == Stuff.Render ? Closing.Slide : pick < 0.62f ? Closing.Shutter : Closing.Leaves;
                    jamb = closing == Closing.Slide && pick < 0.6f ? Jamb.Cast : Jamb.Channel;
                }
                else if (gate)
                {
                    closing = pick < (_stuff == Stuff.Render ? 0.36f : 0.6f) ? Closing.Shutter : Closing.None;
                    jamb = closing == Closing.Shutter ? Jamb.Channel : pick < 0.6f ? Jamb.Cast : pick < 0.88f ? Jamb.Pressed : Jamb.Bare;
                }
                else jamb = pick < 0.72f ? Jamb.Pressed : _stuff == Stuff.Render ? Jamb.Cast : Jamb.Bare;
                if (closing == Closing.Shutter && !(_o.Over != null && y1 + 0.42f < _w.Height && Free(_map, _w, x0 - 0.2f, y1 - 0.05f, F + 0.02f, x1 + 0.2f, y1 + 0.42f, F + 0.4f))) closing = Closing.None;
                _roller = closing == Closing.Shutter;
                if (_o.Kind == OpeningKind.Door && !_roller) { Door(jamb); return; }

                for (int side = -1; side <= 1; side += 2)
                {
                    if ((side > 0 ? _o.Right : _o.Left) == null) continue;
                    switch (jamb)
                    {
                        case Jamb.Channel: Channel(side); break;
                        case Jamb.Cast: Cast(side); break;
                        default: Bare(side); break;
                    }
                }
                if (_o.Over != null) Lintel(closing == Closing.Shutter);
                Threshold(gate);
                if (closing == Closing.Shutter) Shutter(); else if (closing == Closing.Slide) Slide(); else if (closing == Closing.Leaves) Leaves();
            }

            // -------------------------------------------------------------------------------------------- sides

            /// <summary>Way of a jamb so that x of the section points into the opening and y to the outside. The middle may be knocked in.</summary>
            private Vector3[] Way(int side, float a, float b, float dent = 0f, float at = 0.5f)
            {
                float x = X(side);
                var p = dent > 0f
                    ? new[] { new Vector3(x, a, 0f), new Vector3(x - side * dent * 0.25f, Mathf.Lerp(a, b, at - 0.22f), 0f), new Vector3(x - side * dent, Mathf.Lerp(a, b, at), 0f), new Vector3(x, Mathf.Lerp(a, b, at + 0.18f), 0f), new Vector3(x, b, 0f) }
                    : new[] { new Vector3(x, a, 0f), new Vector3(x, b, 0f) };
                if (side < 0) System.Array.Reverse(p);
                return p;
            }

            private void Channel(int side)
            {
                const float t = 0.007f, leg = 0.08f, web = 0.013f;
                Vector2 P(float x, float y) => new Vector2(x, y);
                var section = new DetailSection(new[] { P(-leg, F), P(0.003f, F), P(0.003f, -F), P(-leg, -F), P(-leg, -F - t), P(web, -F - t), P(web, F + t), P(-leg, F + t) },
                    new[] { P(-leg, -F - t), P(web, -F - t), P(web, F + t), P(-leg, F + t) }, 0.02f);
                int n = Mathf.Max(2, Mathf.RoundToInt(H / 1.15f));
                for (int i = 0; i < n; i++)
                {
                    float a = y0 + H * i / n, b = y0 + H * (i + 1) / n;
                    s.Begin(DetailMat.Rust, indoor: false);
                    FixSide(side, a, b);
                    // knocked by lorries at bumper height
                    float dent = i == 0 && _r.Chance(0.7f) ? _r.Range(0.006f, 0.014f) : 0f;
                    float where = _r.Range(0.4f, 0.7f);
                    if (i == 0) { if (side > 0) { _dentR = dent; _atR = where; } else { _dentL = dent; _atL = where; } }
                    DetailKit.Sweep(s, section, Way(side, a, b, dent, where), Out);
                    for (int k = 0; k < 2; k++)
                    {
                        float y = Mathf.Lerp(a, b, k == 0 ? 0.22f : 0.78f), x = X(side) + side * 0.048f;
                        // under a shutter the guide covers the outer face
                        if (_r.Chance(0.88f) && !_roller) DetailKit.Rivet(s, new Vector3(x, y, F + t), Out, 0.03f);
                        if (_r.Chance(0.88f)) DetailKit.Rivet(s, new Vector3(x, y, -F - t), -Out, 0.03f);
                    }
                    // foot welded to a plate
                    if (i == 0) for (int f = -1; f <= 1; f += 2)
                        DetailKit.Box(s, new Vector3(X(side) + side * 0.03f, y0 + 0.006f, f * (F + 0.05f)), new Vector3(0.16f, 0.012f, 0.09f), 0.002f, DetailKit.Faces.Bottom);
                    s.End();
                }
            }

            private void Cast(int side)
            {
                const float into = 0.026f, back = 0.17f, proud = 0.04f;
                int n = Mathf.Max(2, Mathf.RoundToInt(H / 1.1f));
                for (int i = 0; i < n; i++)
                {
                    float a = y0 + H * i / n + (i > 0 ? 0.002f : 0f), b = y0 + H * (i + 1) / n - (i < n - 1 ? 0.002f : 0f);
                    s.Begin(DetailMat.Concrete, indoor: false);
                    FixSide(side, a, b, 0.16f);
                    var c = new[]
                    {
                        new Corner(-back, -F - proud, 0.016f, 0.02f, 3), new Corner(into, -F - proud, -0.024f, 0.038f, 1), new Corner(into, F + proud, -0.025f, -0.038f, 2), new Corner(-back, F + proud, 0.02f, -0.022f, 4)
                    };
                    Rough(s, new Vector3(X(side), a, 0f), new Vector3(X(side), b, 0f), new Vector3(-side, 0f, 0f), Out, c, _seed + side * 7 + i * 31, 0.075f, i == 0 ? Wear.Torn : Wear.Chips);
                    s.End();
                }
                CornerAngle(side, into, proud);
            }

            /// <summary>Steel angle on the outer corner of a cast surround, bent and half torn off.</summary>
            private void CornerAngle(int side, float into, float proud)
            {
                if (!_r.Chance(0.55f)) return;
                float top = Mathf.Min(H - 0.1f, _r.Range(1.0f, 1.5f)), zf = F + proud;
                s.Begin(DetailMat.Rust, indoor: false);
                FixSide(side, y0, y0 + top);
                Vector3 P(float y, float off) => new Vector3(X(side) - side * (into + 0.004f), y0 + y, zf + 0.004f + off);
                // legs along the wall and into the opening's side
                var way = new[] { P(0.01f, 0f), P(top * 0.7f, 0f), P(top, _r.Range(0.004f, 0.011f)) };
                var L = new DetailSection(new[] { new Vector2(0f, 0f), new Vector2(-0.075f, 0f), new Vector2(-0.075f, -0.006f), new Vector2(-0.006f, -0.006f), new Vector2(-0.006f, -0.075f), new Vector2(0f, -0.075f) },
                    new[] { new Vector2(0f, 0f), new Vector2(-0.075f, 0f), new Vector2(0f, -0.075f) }, 0.012f);
                if (side < 0) System.Array.Reverse(way);
                DetailKit.Sweep(s, L, way, Out);
                for (int k = 0; k < 3; k++) DetailKit.Rivet(s, new Vector3(X(side) + side * 0.03f, y0 + top * (0.12f + 0.27f * k), zf + 0.004f), Out, 0.022f);
                s.End();
            }

            /// <summary>Broken ends of the courses, in the picture of the wall.</summary>
            private void Bare(int side)
            {
                float course = _stuff == Stuff.Render ? 0.2f : Course(_stuff);
                int n = Mathf.Max(2, Mathf.RoundToInt(H / 1.2f));
                for (int i = 0; i < n; i++)
                {
                    float a = y0 + H * i / n, b = y0 + H * (i + 1) / n;
                    s.Begin(_stuff == Stuff.Render ? DetailMat.Concrete : DetailMat.Host, indoor: false);
                    FixSide(side, a, b);
                    float p = 0.003f, m = 0.03f;
                    var c = new[]
                    {
                        new Corner(-0.16f, -F - p), new Corner(0.024f, -F - p, -m, 0.006f, 1), new Corner(0.024f, -0.012f, -m, 0f, 1), new Corner(0.024f, 0.012f, -m, 0f, 2), new Corner(0.024f, F + p, -m, -0.006f, 2), new Corner(-0.16f, F + p)
                    };
                    Rough(s, new Vector3(X(side), a, 0f), new Vector3(X(side), b, 0f), new Vector3(-side, 0f, 0f), Out, c, _seed + side * 5 + i * 37, course, Wear.Courses, 1 << 5, ToJoint(_w, a, course));
                    s.End();
                }
            }

            // -------------------------------------------------------------------------------------------- over and under

            private void Lintel(bool shutter)
            {
                // behind a shutter the face stands back, so the curtain can pass in front of it
                float bear = W > 2.2f ? 0.2f : 0.15f, high = W > 2.6f ? 0.26f : 0.2f, out_ = shutter ? 0.012f : 0.045f, in_ = 0.03f;
                float a = Mathf.Max(0.01f, x0 - bear), b = Mathf.Min(_w.Length - 0.01f, x1 + bear), lo = y1 - 0.024f, hi = y1 + high;
                foreach (var q in _w.Openings)
                {
                    if (q == _o || q.Rect.yMax < lo || q.Rect.yMin > hi) continue;
                    if (q.Rect.xMin > x1) b = Mathf.Min(b, q.Rect.xMin - 0.03f); else if (q.Rect.xMax < x0) a = Mathf.Max(a, q.Rect.xMax + 0.03f);
                }
                bool low = _map.FloorAt(_w.World((x0 + x1) * 0.5f, y0 + 0.2f, 0f)) + 2.2f > _w.World(0f, y1, 0f).y;
                // a stretch where the cover has fallen off and the bars show
                bool broken = !shutter && _r.Chance(0.25f);
                float g0 = Mathf.Lerp(a, b, _r.Range(0.2f, 0.5f)), g1 = g0 + _r.Range(0.35f, 0.75f);
                if (!broken) g0 = g1 = b;
                s.Begin(DetailMat.Concrete, indoor: false);
                _w.Fix(s, Rect.MinMaxRect(a, y1, b, hi));
                void Beam(float p, float q, int k, float front, float chip)
                {
                    if (q - p < 0.05f) return;
                    var c = new[] { new Corner(-F - in_, lo, 0.026f, 0.022f, 1), new Corner(F + front, lo, -chip * 0.6f, Mathf.Min(0.018f, chip), 2), new Corner(F + front, hi, -chip * 0.4f, -chip * 0.6f, 3), new Corner(-F - in_, hi, 0.014f, -0.014f, 4) };
                    Rough(s, new Vector3(p, 0f, 0f), new Vector3(q, 0f, 0f), Out, Up, c, _seed + 100 + k, 0.21f);
                }
                Beam(a, g0, 0, out_, shutter ? 0.008f : 0.017f);
                if (broken)
                {
                    Beam(g0, g1, 1, 0.004f, 0.003f);
                    Beam(g1, b, 2, out_, 0.017f);
                    BrokenCover(g0, g1, lo, hi, out_, low, _seed + 150);
                }
                s.End();
            }

            /// <summary>Where the cover of a lintel has broken away: slanted ragged ends, a rough core of uneven depth, one or two bent bars partly
            /// buried and at most two stirrups. The core beam behind stands 4 mm out of the face.</summary>
            private void BrokenCover(float g0, float g1, float lo, float hi, float front, bool low, int seed)
            {
                var r = new DetailRng(seed, 31);
                float h = hi - lo, len = g1 - g0, core = F + 0.004f;
                var reach = new float[2];
                for (int end = 0; end < 2; end++)
                {
                    float dir = end == 0 ? 1f : -1f, x = end == 0 ? g0 : g1;
                    float base_ = r.Range(0.015f, 0.05f), slant = r.Range(0.05f, Mathf.Min(0.14f, len * 0.3f)) * (r.Chance(0.5f) ? 1f : -1f);
                    Vector2 P(float t) => new Vector2(x + dir * Mathf.Max(0.008f, base_ + (slant > 0f ? slant * t : -slant * (1f - t)) + r.Range(-0.022f, 0.022f)), lo + 0.004f + (h - 0.012f) * t);
                    var o = new List<Vector2> { new Vector2(x - dir * 0.003f, lo + 0.004f), P(0f), P(r.Range(0.22f, 0.42f)), P(r.Range(0.6f, 0.78f)), P(1f), new Vector2(x - dir * 0.003f, hi - 0.008f) };
                    reach[end] = base_;
                    float deep = front - 0.005f;
                    DetailKit.Slab(s, o, deep, new Vector3(0f, 0f, core + deep * 0.5f), Quaternion.identity, 0.003f, true);
                }
                // the core: flat facets that stand out by different amounts, closed down to the beam at its rim
                int cols = Mathf.Max(3, Mathf.RoundToInt(len / 0.075f));
                const int rows = 3;
                var p = new Vector3[cols + 1, rows + 1];
                for (int i = 0; i <= cols; i++)
                    for (int j = 0; j <= rows; j++)
                    {
                        bool rim = i == 0 || i == cols || j == 0 || j == rows;
                        float x = g0 + len * (i + (i > 0 && i < cols ? r.Range(-0.35f, 0.35f) : 0f)) / cols;
                        float y = lo + 0.003f + (h - 0.008f) * (j + (j > 0 && j < rows ? r.Range(-0.35f, 0.35f) : 0f)) / rows;
                        p[i, j] = new Vector3(x, y, core + (rim ? 0.001f : r.Range(0.001f, 0.024f)));
                    }
                for (int l = 0; l < 3 && l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    int step = l < 2 ? 1 : 2;
                    for (int i = 0; i < cols; i += step)
                        for (int j = 0; j < rows; j++)
                        {
                            int k = Mathf.Min(cols, i + step);
                            Tri(p[i, j], p[k, j], p[k, j + 1]); Tri(p[i, j], p[k, j + 1], p[i, j + 1]);
                        }
                }
                void Tri(Vector3 a, Vector3 b, Vector3 c)
                {
                    Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                    s.Tri(a, b, c, n.z < 0f ? -n : n);
                }
                s.Mat(DetailMat.Rust);
                float y1 = lo + h * r.Range(0.22f, 0.38f), mid = g0 + len * r.Range(0.3f, 0.7f);
                DetailKit.Tube(s, new[] { new Vector3(g0 - 0.02f, y1, F + 0.012f), new Vector3(mid, y1 - (low ? 0f : r.Range(0.008f, 0.03f)), F + 0.035f), new Vector3(g1 + 0.02f, y1 + r.Range(-0.012f, 0.012f), F + 0.012f) }, 0.007f, 0.05f, false, 8);
                if (r.Chance(0.55f))
                {
                    // the upper bar is cut through: one end stands out, bent down
                    bool left = r.Chance(0.5f);
                    float x = left ? g0 : g1, d = left ? 1f : -1f, y2 = lo + h * r.Range(0.62f, 0.76f), far = len * r.Range(0.35f, 0.65f);
                    DetailKit.Tube(s, new[] { new Vector3(x - d * 0.02f, y2, F + 0.012f), new Vector3(x + d * far * 0.65f, y2 - 0.006f, F + 0.028f), new Vector3(x + d * far, y2 - r.Range(0.025f, 0.05f), F + 0.04f) }, 0.007f, 0.03f, true, 8);
                }
                for (int k = r.Int(0, 3); k > 0; k--)
                {
                    float x = g0 + len * (k == 1 ? r.Range(0.18f, 0.42f) : r.Range(0.55f, 0.85f));
                    DetailKit.Rod(s, new Vector3(x, y1 - 0.03f, F + 0.024f), new Vector3(x + r.Range(-0.04f, 0.04f), lo + h * r.Range(0.5f, 0.85f), F + 0.006f), 0.004f, true, 6);
                }
            }

            private void Threshold(bool gate)
            {
                float reach = F + (gate ? 0.09f : 0.04f), top = y0 + 0.012f;
                int n = Mathf.Max(1, Mathf.RoundToInt(W / 2f));
                for (int i = 0; i < n; i++)
                {
                    float a = Mathf.Lerp(x0, x1, i / (float)n), b = Mathf.Lerp(x0, x1, (i + 1f) / n);
                    s.Begin(DetailMat.Concrete, indoor: false);
                    FixSide(-1, y0, y0 + 0.4f, 0.3f); FixSide(1, y0, y0 + 0.4f, 0.3f);
                    float foot = y0 - 0.06f;
                    var c = new[] { new Corner(-reach, foot), new Corner(reach, foot), new Corner(reach, top - 0.008f, -0.05f, -0.004f, 1), new Corner(reach - 0.02f, top, -0.06f, 0f, 1), new Corner(-reach + 0.02f, top, 0.05f, 0f, 2), new Corner(-reach, top - 0.008f, 0.04f, -0.004f, 2) };
                    Rough(s, new Vector3(a, 0f, 0f), new Vector3(b, 0f, 0f), Out, Up, c, _seed + 200 + i, 0.11f, Wear.Torn, 1, caps: false);
                    if (_roller)
                    {
                        // steel strip under the curtain, its raised edge on the inner side
                        s.Mat(DetailMat.DarkMetal);
                        float z = F + 0.034f;
                        var strip = new DetailSection(new[] { new Vector2(-0.035f, 0f), new Vector2(0.035f, 0f), new Vector2(0.035f, 0.003f), new Vector2(-0.029f, 0.003f), new Vector2(-0.029f, 0.007f), new Vector2(-0.035f, 0.007f) },
                            new[] { new Vector2(-0.035f, 0f), new Vector2(0.035f, 0f), new Vector2(0.035f, 0.003f), new Vector2(-0.035f, 0.003f) }, 0.004f);
                        // run towards -x, so that x of the section is z of the wall
                        DetailKit.Bar(s, strip, new Vector3(b - 0.004f, top, z), new Vector3(a + 0.004f, top, z), Up);
                        for (int v = 0; v < 2; v++) Head(new Vector3(Mathf.Lerp(a, b, 0.18f + 0.64f * v), top + 0.003f, z + 0.008f), Up, 0.02f, 0.0015f, 0);
                    }
                    else if (gate)
                    {
                        // floor rail in the middle, worn bright, with studs
                        s.Mat(DetailMat.DarkMetal);
                        DetailKit.Bar(s, new DetailSection(new[] { new Vector2(-0.05f, 0f), new Vector2(0.05f, 0f), new Vector2(0.044f, 0.006f), new Vector2(0.016f, 0.006f), new Vector2(0.016f, 0.0025f), new Vector2(-0.016f, 0.0025f), new Vector2(-0.016f, 0.006f), new Vector2(-0.044f, 0.006f) },
                            new[] { new Vector2(-0.05f, 0f), new Vector2(0.05f, 0f), new Vector2(0.044f, 0.006f), new Vector2(-0.044f, 0.006f) }, 0.004f), new Vector3(a + 0.02f, top, 0f), new Vector3(b - 0.02f, top, 0f), Up);
                    }
                    s.End();
                }
            }

            // -------------------------------------------------------------------------------------------- what closed it

            /// <summary>Rail of a sliding gate over the opening, two trolleys left on it.</summary>
            private void Slide()
            {
                float free0 = x0, free1 = _w.Length - x1;
                foreach (var q in _w.Openings) { if (q == _o || q.Rect.yMax < y1 - 0.3f) continue; if (q.Rect.xMin > x1) free1 = Mathf.Min(free1, q.Rect.xMin - x1); else if (q.Rect.xMax < x0) free0 = Mathf.Min(free0, x0 - q.Rect.xMax); }
                int to = free1 > free0 ? 1 : -1;
                float a = to > 0 ? x0 - 0.1f : Mathf.Max(0.1f, x0 - Mathf.Min(W, free0 - 0.1f)), b = to > 0 ? Mathf.Min(_w.Length - 0.1f, x1 + Mathf.Min(W, free1 - 0.1f)) : x1 + 0.1f;
                float y = y1 + 0.40f, z = F + 0.13f;
                if (y + 0.2f > _w.Height || !Free(_map, _w, a, y - 0.25f, F + 0.05f, b, y + 0.12f, F + 0.22f)) return;
                // box rail open below: 90 x 80, 5 mm
                float h = 0.045f, d = 0.04f, t = 0.005f, slot = 0.013f;
                Vector2 P(float u, float v) => new Vector2(u, v);
                var rail = new DetailSection(new[] { P(-slot, -h), P(-slot, -h + t), P(-d + t, -h + t), P(-d + t, h - t), P(d - t, h - t), P(d - t, -h + t), P(slot, -h + t), P(slot, -h), P(d, -h), P(d, h), P(-d, h), P(-d, -h) },
                    new[] { P(-d, -h), P(d, -h), P(d, h), P(-d, h) }, 0.013f);
                int n = Mathf.Max(2, Mathf.RoundToInt((b - a) / 1.5f));
                float sag = _r.Range(0.02f, 0.07f);
                for (int i = 0; i < n; i++)
                {
                    float p = Mathf.Lerp(a, b, i / (float)n), q = Mathf.Lerp(a, b, (i + 1f) / n);
                    // the free end hangs down a little
                    bool last = to > 0 ? i == n - 1 : i == 0;
                    s.Begin(DetailMat.Rust, true, indoor: false);
                    _w.Fix(s, Rect.MinMaxRect(p, y - 0.05f, q, y + 0.2f));
                    float dp = last && to < 0 ? -sag : 0f, dq = last && to > 0 ? -sag : 0f;
                    DetailKit.Sweep(s, rail, new[] { new Vector3(p, y + dp, z), new Vector3(q, y + dq, z) }, Up);
                    // bracket: plate on the wall, arm, gusset
                    float x = Mathf.Lerp(p, q, last ? (to > 0 ? 0.2f : 0.8f) : 0.5f);
                    DetailKit.Box(s, new Vector3(x, y + 0.07f, F + 0.005f), new Vector3(0.12f, 0.24f, 0.01f), 0.002f, DetailKit.Faces.Back);
                    DetailKit.Box(s, new Vector3(x, y + h + 0.009f, F + 0.09f), new Vector3(0.07f, 0.012f, 0.17f), 0.002f, DetailKit.Faces.Back);
                    DetailKit.Slab(s, new[] { P(0f, 0f), P(0.13f, 0f), P(0f, 0.11f) }, 0.008f, new Vector3(x, y + h + 0.015f, F + 0.01f), Quaternion.LookRotation(-Right, Up));
                    for (int k = -1; k <= 1; k += 2) DetailKit.Bolt(s, new Vector3(x + k * 0.04f, y + 0.02f, F + 0.01f), Out, 0.016f, true, 0.015f, k);
                    s.End();
                }
                for (int k = 0; k < 2; k++)
                {
                    // trolley: four wheels in the rail, bolt, strap with a torn end
                    float x = Mathf.Lerp(x0, x1, k == 0 ? _r.Range(0.12f, 0.35f) : _r.Range(0.6f, 0.9f));
                    s.Begin(DetailMat.DarkMetal, true, indoor: false);
                    _w.Fix(s, Rect.MinMaxRect(x - 0.2f, y - 0.05f, x + 0.2f, y + 0.2f));
                    DetailKit.Rod(s, new Vector3(x, y - h + 0.02f, z), new Vector3(x, y - h - 0.07f, z), 0.009f, true, 8);
                    DetailKit.Bolt(s, new Vector3(x, y - h - 0.02f, z), Vector3.down, 0.018f);
                    var q0 = Quaternion.AngleAxis(_r.Range(-14f, 14f), Out);
                    DetailKit.TornPlate(s, new Vector3(x, y - h - 0.05f, z), new Vector2(0.07f, _r.Range(0.14f, 0.24f)), q0 * Quaternion.AngleAxis(180f, Out), 0.006f, 0.05f, _r.Range(-30f, 30f), _seed + 320 + k);
                    s.End();
                }
                // end stop
                s.Begin(DetailMat.DarkMetal, true, indoor: false);
                float ex = to > 0 ? a : b;
                _w.Fix(s, Rect.MinMaxRect(Mathf.Max(0f, ex - 0.15f), y - 0.05f, ex + 0.15f, y + 0.2f));
                DetailKit.Box(s, new Vector3(ex - to * 0.006f, y, z), new Vector3(0.012f, 0.14f, 0.12f), 0.002f);
                s.End();
            }

            /// <summary>Hook hinges of heavy double leaves: a narrow rusty plate on the channel with its pin standing off it, on some the eye and
            /// the torn strap of the leaf.</summary>
            private void Leaves()
            {
                for (int side = -1; side <= 1; side += 2)
                    for (int k = 0; k < 3; k++)
                    {
                        float y = y0 + H * (0.12f + 0.36f * k), face = F + 0.007f;
                        float plate = X(side) + side * 0.034f, pin = X(side) + side * 0.04f, zp = F + 0.04f;
                        s.Begin(DetailMat.Rust, endsAt: 60f, indoor: false);
                        FixSide(side, y - 0.15f, y + 0.15f, 0.3f);
                        DetailKit.Box(s, new Vector3(plate, y, face + 0.004f), new Vector3(0.09f, 0.18f, 0.008f), 0.002f, DetailKit.Faces.Back);
                        for (int q = 0; q < 4; q++) DetailKit.Bolt(s, new Vector3(plate + ((q & 1) * 2 - 1) * 0.027f, y + ((q >> 1) * 2 - 1) * 0.068f, face + 0.008f), Out, 0.011f, false, 0f, q * 1.7f);
                        // the hook: a stub out of the plate and the pin that stands up from it
                        DetailKit.Box(s, new Vector3(pin, y - 0.038f, (face + zp) * 0.5f + 0.006f), new Vector3(0.022f, 0.024f, zp - face), 0.003f, DetailKit.Faces.Back);
                        DetailKit.Drum(s, new Vector3(pin, y - 0.05f, zp), Up, 0.01f, 0.1f, 0.003f, 8);
                        if (_r.Chance(0.6f))
                        {
                            float len = _r.Range(0.25f, 0.55f);
                            DetailKit.Drum(s, new Vector3(pin, y - 0.025f, zp), Up, 0.016f, 0.052f, 0.002f, 10);
                            // the strap leaves the eye, in front of everything on the plate, and lies back along the wall
                            DetailKit.TornPlate(s, new Vector3(pin + side * 0.012f, y + 0.001f, zp + 0.004f), new Vector2(0.05f, len), DetailKit.Facing(Out, new Vector3(side, _r.Range(-0.2f, 0.08f), 0f)), 0.007f, 0.07f, _r.Range(0f, 2f), _seed + 340 + k * 3 + side);
                        }
                        s.End();
                    }
            }

            // -------------------------------------------------------------------------------------------- windows

            private void Window()
            {
                if (_o.Over != null) Lintel(false);
                Sill();
                Sides();
                if (_o.Glass != null) { Glazed(); return; }
                Frame();
            }

            private void Sill()
            {
                // concrete sill: falls to the outside, nose with a drip groove, flat stooled ends, bedding mortar under it
                float a = Mathf.Max(0.01f, x0 - 0.07f), b = Mathf.Min(_w.Length - 0.01f, x1 + 0.07f), nose = F + 0.045f;
                var r = new DetailRng(_seed, 402);
                s.Begin(DetailMat.Concrete, indoor: false);
                _w.Fix(s, Rect.MinMaxRect(x0, y0 - 0.15f, x1, y0));
                void Run(float p, float q, float drop, int k)
                {
                    float y = y0 - drop;
                    var c = new[]
                    {
                        new Corner(-F - 0.004f, y - 0.05f), new Corner(F + 0.012f, y - 0.05f), new Corner(F + 0.013f, y - 0.043f), new Corner(F + 0.023f, y - 0.043f), new Corner(F + 0.024f, y - 0.052f),
                        new Corner(nose - 0.002f, y - 0.052f, -0.01f, 0.006f, 1), new Corner(nose, y - 0.012f, -0.01f, -0.007f, 1), new Corner(F + 0.002f, y + 0.008f), new Corner(F * 0.25f + 0.02f, y + 0.012f), new Corner(-F - 0.004f, y + 0.012f)
                    };
                    Rough(s, new Vector3(p, 0f, 0f), new Vector3(q, 0f, 0f), Out, Up, c, _seed + 400 + k, 0.14f, skip: 1);
                }
                // some have cracked through: the outer part has settled
                if (r.Chance(0.45f))
                {
                    float c = x0 + W * r.Range(0.3f, 0.7f);
                    bool right = r.Chance(0.5f);
                    float drop = r.Range(0.003f, 0.006f);
                    Run(a, c - 0.002f, right ? 0f : drop, 0); Run(c + 0.002f, b, right ? drop : 0f, 1);
                }
                else Run(a, b, 0f, 0);
                // the stooled ends stand up from the slope and carry the jambs; now and then a nose corner is gone
                int gone = r.Chance(0.3f) ? (r.Chance(0.5f) ? 1 : -1) : 0;
                for (int side = -1; side <= 1; side += 2)
                {
                    float inner = X(side), outer = side > 0 ? b + 0.002f : a - 0.002f;
                    float back = F - 0.01f, front = nose + 0.002f, cut = side == gone ? r.Range(0.03f, 0.05f) : 0f;
                    var o = new List<Vector2> { new Vector2(inner, back), new Vector2(outer, back) };
                    if (cut > 0f) { o.Add(new Vector2(outer, front - cut)); o.Add(new Vector2(outer - side * cut * 0.55f, front - cut * 0.45f)); o.Add(new Vector2(outer - side * cut * 1.2f, front)); }
                    else o.Add(new Vector2(outer, front));
                    o.Add(new Vector2(inner, front));
                    // the outline is in x and z of the wall
                    DetailKit.Slab(s, o, 0.026f, new Vector3(0f, y0 - 0.001f, 0f), Quaternion.Euler(90f, 0f, 0f), 0.004f);
                }
                for (float p = a + r.Range(0f, 0.05f); p < b - 0.1f;)
                {
                    float q = Mathf.Min(b, p + r.Range(0.6f, 1.4f));
                    DetailKit.Box(s, new Vector3((p + q) * 0.5f, y0 - 0.055f, F + 0.001f), new Vector3(q - p, 0.01f, 0.01f), 0f, DetailKit.Faces.Back);
                    p = q + r.Range(0.02f, 0.07f);
                }
                s.End();
                Board();
            }

            /// <summary>Board inside: sits on the sill, runs back to the frame, its horns reach past the reveals.</summary>
            private void Board()
            {
                float back = _o.Glass != null ? -0.042f : F * 0.25f - 0.022f, edge = -F - 0.02f;
                s.Begin(DetailMat.Wood, indoor: false);
                _w.Fix(s, Rect.MinMaxRect(x0, y0 - 0.15f, x1, y0));
                float e0 = x0 - 0.04f, e1 = x1 + 0.04f;
                if (_r.Chance(0.5f)) e0 = Mathf.Lerp(x0, x1, _r.Range(0.1f, 0.4f)); else if (_r.Chance(0.6f)) e1 = Mathf.Lerp(x1, x0, _r.Range(0.1f, 0.4f));
                float a = Mathf.Max(0.01f, e0), b = Mathf.Min(e1, _w.Length - 0.01f), z = (back + edge) * 0.5f;
                var r = new DetailRng(_seed, 412);
                bool gone = r.Chance(0.2f);
                if (!gone) DetailKit.Board(s, new Vector3(a, y0 + 0.0155f, z), new Vector3(b, y0 + 0.0155f, z), back - edge, 0.025f, Up, _seed + 410, 0.04f, 0.006f);
                // bearer on the wall under the room edge
                DetailKit.Box(s, new Vector3((x0 + x1) * 0.5f, y0 - 0.004f, -F - 0.008f), new Vector3(W + 0.02f, 0.022f, 0.012f), 0f, DetailKit.Faces.Front);
                if (gone) for (int k = 0; k < 2; k++) Head(new Vector3(Mathf.Lerp(x0, x1, 0.2f + 0.6f * k), y0 + 0.012f, -F + 0.03f), Up, 0.009f, 0.006f, 0);
                s.End();
            }

            /// <summary>Reveals: cast in render walls, broken courses in brick.</summary>
            private void Sides()
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    if ((side > 0 ? _o.Right : _o.Left) == null) continue;
                    if (_stuff != Stuff.Render) { Bare(side); continue; }
                    s.Begin(DetailMat.Host, indoor: false);
                    FixSide(side, y0, y1, 0.14f);
                    // band of smooth render round the opening, 14 mm thick, with pieces broken off
                    var c = new[]
                    {
                        new Corner(-0.13f, -F - 0.012f, 0.05f, 0f, 4), new Corner(0.005f, -F - 0.012f, -0.005f, 0f, 1), new Corner(0.005f, F + 0.022f, -0.005f, 0f, 1), new Corner(-0.13f, F + 0.022f, 0.05f, 0f, 4)
                    };
                    Rough(s, new Vector3(X(side), y0 - 0.0f, 0f), new Vector3(X(side), y1, 0f), new Vector3(-side, 0f, 0f), Out, c, _seed + 420 + side, 0.11f, Wear.Torn);
                    s.End();
                }
            }

            private void FixAll() { FixSide(-1, y0, y1); FixSide(1, y0, y1); FixOver(x0, x1, 0.12f); _w.Fix(s, Rect.MinMaxRect(x0, y0 - 0.12f, x1, y0)); }

            /// <summary>Fillet of putty or pointing with the section of a half square, in the corner along a to b: one leg runs
            /// <paramref name="into"/> the light, the other stands out to <paramref name="outward"/>. Near levels only.</summary>
            private void Putty(Vector3 a, Vector3 b, Vector3 into, Vector3 outward, float leg = 0.01f)
            {
                Vector3 d = (b - a).normalized, n = (into + outward).normalized;
                for (int l = 0; l < 2 && l < s.Levels; l++)
                {
                    if (!s.Level(l) || leg < s.Error(l) * 1.5f) continue;
                    s.Quad(a + into * leg, b + into * leg, b + outward * leg, a + outward * leg, n);
                    s.Tri(a, a + into * leg, a + outward * leg, -d);
                    s.Tri(b, b + into * leg, b + outward * leg, d);
                }
            }

            /// <summary>Putty left round a light: on each of the four sides runs with gaps, <paramref name="keep"/> of the length.</summary>
            private void PuttyRound(float a, float b, float lo, float hi, float z, float face, float keep, ref DetailRng r)
            {
                Vector3 outward = Out * face;
                for (int k = 0; k < 4; k++)
                {
                    Vector3 p = k == 0 ? new Vector3(a, lo, z) : k == 1 ? new Vector3(b, lo, z) : k == 2 ? new Vector3(b, hi, z) : new Vector3(a, hi, z);
                    Vector3 q = k == 0 ? new Vector3(b, lo, z) : k == 1 ? new Vector3(b, hi, z) : k == 2 ? new Vector3(a, hi, z) : new Vector3(a, lo, z);
                    Vector3 into = k == 0 ? Up : k == 1 ? -Right : k == 2 ? -Up : Right;
                    float len = (q - p).magnitude;
                    Vector3 d = (q - p) / len;
                    // one gap on each side, sometimes the whole side is gone
                    if (r.Chance((1f - keep) * 0.5f)) continue;
                    float gap = len * (1f - keep) * r.Range(0.3f, 1.4f), at = r.Range(-0.2f, 1f) * len;
                    float g0 = Mathf.Clamp(at, 0f, len), g1 = Mathf.Clamp(at + gap, 0f, len);
                    if (g0 > 0.03f) Putty(p, p + d * g0, into, outward);
                    if (len - g1 > 0.03f) Putty(p + d * g1, q, into, outward);
                }
            }

            /// <summary>A piece of glass seen from both sides.</summary>
            private void Shard(Vector3 a, Vector3 b, Vector3 c)
            {
                s.Tri(a, b, c, Out);
                s.Tri(a, b, c, -Out);
            }

            /// <summary>The window the map has: a sash on each light over its bars, two glazing bars a side, putty, beads, hinges, handle and
            /// stay. The pane is not touched.</summary>
            private void Glazed()
            {
                float mid = (x0 + x1) * 0.5f, gl = _o.Glass.Length * 0.5f, gh = _o.Glass.Height * 0.5f;
                // the bars of the map stand 31 mm into the pane
                float half0 = gl - 0.0325f, cy = _o.Glass.Centre.y - _w.ToWorld.GetColumn(3).y, half1 = gh - 0.0325f;
                var r = new DetailRng(_seed, 430);
                int bent = r.Chance(0.25f) ? r.Int(0, 4) : -1;
                int handle = r.Chance(0.5f) ? 1 : -1;
                s.Begin(DetailMat.DarkMetal, endsAt: 40f, indoor: false);
                FixAll();
                for (int half = -1; half <= 1; half += 2)
                {
                    float a = half < 0 ? mid - gl + 0.022f : mid + 0.002f, b = half < 0 ? mid - 0.002f : mid + gl - 0.022f;
                    float lo = cy - gh + 0.022f, hi = cy + gh - 0.022f, m = (a + b) * 0.5f;
                    // sash proud of the bars of the map, then a step down to the glazing
                    DetailKit.Frame(s, new Vector3(m, lo, 0.0405f), b - a, hi - lo, Quaternion.identity, 0.03f, 0.011f, true, 0.003f);
                    float ia = a + 0.038f, ib = b - 0.038f, ilo = lo + 0.038f, ihi = hi - 0.038f;
                    float third = (ihi - ilo) / 3f;
                    for (int f = -1; f <= 1; f += 2)
                        for (int k = 1; k <= 2; k++)
                        {
                            float y = ilo + third * k, z = f * 0.021f;
                            if (f > 0 && bent == (half + 1) + k - 1)
                                DetailKit.Sweep(s, DetailSection.Box(0.018f, 0.012f), new[] { new Vector3(ia, y, z), new Vector3(Mathf.Lerp(ia, ib, r.Range(0.35f, 0.65f)), y - 0.007f, z + 0.006f), new Vector3(ib, y, z) }, Out);
                            // inside they reach on into the beads, which stand further out than the sash
                            else DetailKit.Box(s, new Vector3((ia + ib) * 0.5f, y, z), new Vector3(ib - ia + (f < 0 ? 0.03f : 0f), 0.018f, 0.012f), 0f, DetailKit.Faces.Ends | (f > 0 ? DetailKit.Faces.Back : DetailKit.Faces.Front));
                        }
                }
                s.End();
                // close up only: the step, the beads, the hardware and the putty, about a pixel from 12 m on
                s.Begin(DetailMat.DarkMetal, endsAt: 12f, indoor: false);
                FixAll();
                for (int half = -1; half <= 1; half += 2)
                {
                    float a = half < 0 ? mid - gl + 0.022f : mid + 0.002f, b = half < 0 ? mid - 0.002f : mid + gl - 0.022f;
                    float lo = cy - gh + 0.022f, hi = cy + gh - 0.022f, m = (a + b) * 0.5f;
                    DetailKit.Frame(s, new Vector3(m, lo + 0.03f, 0.029f), b - a - 0.06f, hi - lo - 0.06f, Quaternion.identity, 0.008f, 0.012f, true, 0f);
                    // beads inside
                    float c = half < 0 ? mid - half0 : mid + 0.015f, d = half < 0 ? mid - 0.015f : mid + half0;
                    DetailKit.Frame(s, new Vector3((c + d) * 0.5f, cy - half1, -0.02f), d - c, half1 * 2f, Quaternion.identity, 0.012f, 0.01f, true, 0f);
                    // screws of the sash
                    for (int k = 0; k < 3; k++)
                        for (int e = 0; e < 2; e++)
                            Head(new Vector3(e == 0 ? a + 0.009f : b - 0.009f, Mathf.Lerp(lo + 0.009f, hi - 0.009f, k * 0.5f), 0.0453f), Out, 0.012f, 0.0006f, 0);
                }
                for (int side = -1; side <= 1; side += 2)
                    for (int k = -1; k <= 1; k += 2)
                    {
                        Vector3 at = new Vector3(mid + side * (gl - 0.022f), cy + k * H * 0.3f, 0.04f);
                        DetailKit.Rod(s, at - Up * 0.045f, at + Up * 0.045f, 0.007f, true, 6);
                        DetailKit.Box(s, at + new Vector3(-side * 0.018f, 0f, 0.003f), new Vector3(0.026f, 0.07f, 0.004f), 0f, DetailKit.Faces.Back);
                    }
                // cockspur handle inside, beside the middle, and the stay lying on the bottom rail
                Handle(new Vector3(mid + handle * 0.024f, cy - gh * 0.08f, -0.029f), -1f, -handle, r.Range(0f, 25f));
                float sx = mid + handle * gl * 0.5f;
                DetailKit.Box(s, new Vector3(sx, cy - half1 + 0.022f, -0.043f), new Vector3(0.254f, 0.016f, 0.005f), Quaternion.AngleAxis(r.Range(-2f, 2f), Out), 0f, DetailKit.Faces.Front);
                for (int k = 0; k < 2; k++) Head(new Vector3(sx + (k - 0.5f) * 0.18f, cy - half1 + 0.022f, -0.045f), -Out, 0.012f, 0.001f, 0);
                // putty round the six panes outside
                s.Mat(DetailMat.Concrete);
                for (int half = -1; half <= 1; half += 2)
                {
                    float a = half < 0 ? mid - gl + 0.022f : mid + 0.002f, b = half < 0 ? mid - 0.002f : mid + gl - 0.022f;
                    float ilo = cy - gh + 0.06f, ihi = cy + gh - 0.06f, third = (ihi - ilo) / 3f;
                    for (int k = 0; k < 3; k++)
                        PuttyRound(a + 0.038f, b - 0.038f, ilo + third * k + (k > 0 ? 0.009f : 0f), ilo + third * (k + 1) - (k < 2 ? 0.009f : 0f), 0.0155f, 1f, 0.88f, ref r);
                }
                s.End();
            }

            /// <summary>Cockspur handle: plate, spindle and a lever with its nose. <paramref name="face"/>: side of the wall it stands on
            /// (1 outside); <paramref name="nose"/>: way the nose points; <paramref name="turn"/>: degrees the lever stands off upright.</summary>
            private void Handle(Vector3 at, float face, int nose, float turn)
            {
                Vector3 f = Out * face;
                var q = Quaternion.AngleAxis(turn * nose, Out);
                DetailKit.Box(s, at + f * 0.002f, new Vector3(0.022f, 0.07f, 0.004f), 0f);
                DetailKit.Rod(s, at + f * 0.003f, at + f * 0.01f, 0.007f, false, 6);
                DetailKit.Box(s, at + f * 0.009f + q * new Vector3(0f, -0.045f, 0f), new Vector3(0.015f, 0.11f, 0.008f), q, 0.002f);
                DetailKit.Box(s, at + f * 0.008f + q * new Vector3(nose * 0.014f, 0.008f, 0f), new Vector3(0.022f, 0.012f, 0.007f), q, 0f);
            }

            /// <summary>Steel window without most of its glass: rebated frame in the reveal with its lugs and pointing, one casement of small
            /// panes folded back on the wall, what is left of the glass and the putty.</summary>
            private void Frame()
            {
                float z = F * 0.25f, lo = y0 + 0.004f, hi = y1 - 0.024f;
                var r = new DetailRng(_seed, 440);
                s.Begin(DetailMat.Rust, indoor: false);
                FixAll();
                Vector2 P(float x, float y) => new Vector2(x, y);
                // x into the opening from the reveal, y to the outside: web, rebate for the glass, lip
                var sec = new DetailSection(new[] { P(-0.012f, -0.022f), P(0.025f, -0.022f), P(0.025f, -0.002f), P(0.015f, -0.002f), P(0.015f, 0.016f), P(-0.012f, 0.016f) },
                    new[] { P(-0.012f, -0.022f), P(0.025f, -0.022f), P(0.02f, 0.016f), P(-0.012f, 0.016f) }, 0.011f);
                DetailKit.Sweep(s, sec, new[] { new Vector3(x1, lo, z), new Vector3(x1, hi, z), new Vector3(x0, hi, z), new Vector3(x0, lo, z) }, Out, true);
                // pointing between the frame and the reveal, fallen out in places
                s.Mat(DetailMat.Concrete);
                for (int k = 0; k < 3; k++)
                {
                    float from = k == 1 ? x0 + 0.004f : lo, to = k == 1 ? x1 - 0.004f : hi;
                    for (float p = from + (r.Chance(0.4f) ? r.Range(0.05f, 0.3f) : 0f); p < to - 0.08f;)
                    {
                        float q = Mathf.Min(to, p + r.Range(0.25f, 0.7f));
                        if (k == 1) Putty(new Vector3(p, hi + 0.012f, z + 0.015f), new Vector3(q, hi + 0.012f, z + 0.015f), -Up, Out, 0.016f);
                        else
                        {
                            float x = k == 0 ? x0 + 0.002f : x1 - 0.002f;
                            Putty(new Vector3(x, p, z + 0.015f), new Vector3(x, q, z + 0.015f), k == 0 ? Right : -Right, Out, 0.014f);
                        }
                        p = q + r.Range(0.04f, 0.25f);
                    }
                }
                // putty left in the rebate
                PuttyRound(x0 + 0.015f, x1 - 0.015f, lo + 0.015f, hi - 0.015f, z - 0.002f, 1f, 0.6f, ref r);
                s.Mat(DetailMat.Glass);
                float bed = z - 0.001f;
                // low down only slivers stay: nothing may reach far into a window that is fired through
                Slivers(x0 + 0.015f, x1 - 0.015f, lo + 0.015f, hi - 0.015f, bed, ref r);
                // pieces that have dropped out lie on the sill
                for (int l = 0; l < 2 && l < s.Levels; l++)
                {
                    var g = new DetailRng(_seed, 441);
                    if (!s.Level(l)) continue;
                    for (int i = g.Int(2, 5); i > 0; i--)
                    {
                        float x = g.Range(x0 + 0.1f, x1 - 0.1f), at = g.Range(F * 0.45f, F - 0.012f), size = g.Range(0.035f, 0.08f), turn = g.Range(0f, 6.3f);
                        Vector3 Lie(float ang, float far)
                        {
                            float pz = at + Mathf.Sin(ang) * far * 0.6f;
                            return new Vector3(x + Mathf.Cos(ang) * far, y0 + 0.012f * Mathf.InverseLerp(F, z + 0.02f, pz) + 0.006f, pz);
                        }
                        s.Tri(Lie(turn, size * 0.65f), Lie(turn + 2.3f, size * 0.4f), Lie(turn + 4f, size * 0.55f), Up);
                    }
                }
                s.End();
                s.Begin(DetailMat.Rust, endsAt: 12f, indoor: false);
                FixAll();
                // lugs screwed into the joints
                for (int side = -1; side <= 1; side += 2)
                    for (int k = 0; k < 2; k++)
                    {
                        float y = y0 + H * (0.18f + 0.64f * k);
                        DetailKit.Box(s, new Vector3(X(side) - side * 0.01f, y, z + 0.019f), new Vector3(0.036f, 0.028f, 0.006f), 0f, DetailKit.Faces.Back);
                        Head(new Vector3(X(side) - side * 0.018f, y, z + 0.022f), Out, 0.012f, 0.004f, 0);
                    }
                s.End();
                Casement(z, lo, hi);
            }

            /// <summary>Thin broken ends of glass standing out of the putty, at most 11 mm.</summary>
            private void Slivers(float a, float b, float lo, float hi, float z, ref DetailRng r)
            {
                for (int l = 0; l < 2 && l < s.Levels; l++)
                {
                    var g = new DetailRng(_seed, 442);
                    if (!s.Level(l)) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        bool up = k == 1 || k == 3;
                        float len = up ? hi - lo : b - a;
                        for (float at = g.Range(0f, 0.12f); at < len - 0.05f;)
                        {
                            float wide = Mathf.Min(g.Range(0.04f, 0.16f), len - at), deep = g.Range(0.005f, 0.011f), peak = g.Range(0.15f, 0.85f);
                            Vector3 P(float t, float d) => k == 0 ? new Vector3(a + t, lo + d, z) : k == 1 ? new Vector3(b - d, lo + t, z) : k == 2 ? new Vector3(a + t, hi - d, z) : new Vector3(a + d, lo + t, z);
                            Shard(P(at, 0f), P(at + wide, 0f), P(at + wide * peak, deep));
                            at += wide + g.Range(0.02f, 0.3f);
                        }
                    }
                }
            }

            /// <summary>A whole pane with one corner broken off.</summary>
            private void Pane(float a, float b, float lo, float hi, float z, ref DetailRng r)
            {
                int corner = r.Int(0, 4);
                float u = r.Range(0.05f, 0.12f), v = r.Range(0.04f, 0.12f);
                var p = new List<Vector3>(5);
                for (int k = 0; k < 4; k++)
                {
                    float x = k == 1 || k == 2 ? b : a, y = k >= 2 ? hi : lo, sx = x > (a + b) * 0.5f ? -1f : 1f, sy = y > (lo + hi) * 0.5f ? -1f : 1f;
                    if (k != corner) { p.Add(new Vector3(x, y, z)); continue; }
                    var along = new Vector3(x + sx * u, y, z); var up = new Vector3(x, y + sy * v, z);
                    p.Add(k % 2 == 0 ? up : along); p.Add(k % 2 == 0 ? along : up);
                }
                for (int l = 0; l < 3 && l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    for (int k = 1; k + 1 < p.Count; k++) Shard(p[0], p[k], p[k + 1]);
                }
            }

            private void Casement(float z, float lo, float hi)
            {
                // the casement, folded flat on the wall outside
                float cw = Mathf.Min(0.62f, W * 0.46f), ch = Mathf.Min(H - 0.1f, 1.5f), zc = F + 0.03f;
                var r = new DetailRng(_seed, 450);
                float fate = r.Next();
                int side = _r.Chance(0.5f) ? 1 : -1;
                float cy = y0 + 0.05f;
                bool Room(float a, float b) => _w.Free(Rect.MinMaxRect(a, cy, b, cy + ch), 0.02f) && Free(_map, _w, a, cy, F + 0.005f, b, cy + ch, F + 0.06f);
                bool there = false;
                for (int t = 0; t < 2 && fate >= 0.25f; t++)
                {
                    float c0 = side > 0 ? x1 + 0.03f : x0 - 0.03f - cw;
                    if (Room(c0, c0 + cw)) { there = true; break; }
                    side = -side;
                }
                int rows = ch < 1.1f ? 3 : 4;
                float high = (ch - 0.062f) / rows;
                // the hinges sit at the first and last glazing bar, so their straps lie on steel and not across a light
                float hx = X(side) - side * 0.012f, y18 = cy + 0.031f + high, y82 = cy + ch - 0.031f - high;
                // where the straps turn out of the reveal
                Vector3 A(float y) => new Vector3(hx - side * 0.002f, y, z + 0.018f);
                Vector3 B(float y) => new Vector3(hx, y, F + 0.047f);
                var flat = DetailSection.Box(0.006f, 0.032f);
                void Knuckle(Vector3 k) => DetailKit.Rod(s, k - Up * 0.032f, k + Up * 0.032f, 0.009f, true, 8);
                if (!there)
                {
                    // torn off: the straps stay on the frame
                    s.Begin(DetailMat.Rust, indoor: false);
                    FixSide(side, y0, y1);
                    for (int k = 0; k < 2; k++)
                    {
                        float y = k == 0 ? y18 : y82;
                        DetailKit.Sweep(s, flat, new[] { A(y), B(y), B(y) + new Vector3(side * r.Range(0.035f, 0.065f), r.Range(-0.025f, 0.008f), r.Range(-0.012f, 0.008f)) }, Up);
                        Knuckle(B(y) + Right * (side * 0.012f));
                    }
                    s.End();
                    return;
                }
                float near = side > 0 ? x1 + 0.03f : x0 - 0.03f - cw;
                var foot = new Vector3(near + cw * 0.5f, cy, zc);
                // the upper hinge is torn and the sash has sagged away from the opening about the lower one
                bool hangs = fate < 0.4f && Room(side > 0 ? near : near - ch * 0.08f, side > 0 ? near + cw + ch * 0.08f : near + cw);
                var q = Quaternion.AngleAxis(-side * (hangs ? r.Range(2.8f, 4f) : r.Range(0.5f, 2f)), Out);
                // the knuckle of a hinge in the space of the sash, at the joint beside its stile
                Vector3 Joint(float y) => new Vector3(-side * (cw * 0.5f + 0.006f), y - cy, 0.018f);
                var pivot = foot + Joint(y18);
                foot = pivot - q * Joint(y18);
                // no corner under the sill line or into the ground
                float lowest = 1e9f;
                for (int k = 0; k < 4; k++) lowest = Mathf.Min(lowest, (foot + q * new Vector3(((k & 1) - 0.5f) * cw, (k >> 1) * ch, 0f)).y);
                float floor = _map.FloorAt(_w.World(foot.x, y0 + 0.3f, F + 0.2f)) - _w.ToWorld.GetColumn(3).y;
                foot.y += Mathf.Max(0f, Mathf.Max(y0 + 0.005f, floor + 0.02f) - lowest);
                float f0 = foot.x - cw * 0.5f, f1 = foot.x + cw * 0.5f;
                Vector3 k0 = foot + q * Joint(y18), k1 = foot + q * Joint(y82);
                s.Begin(DetailMat.Rust, indoor: false);
                _w.Fix(s, Rect.MinMaxRect(Mathf.Max(0f, f0), cy, Mathf.Min(_w.Length, f1), cy + ch));
                // the leaf of each hinge on the frame, out to the knuckle
                DetailKit.Sweep(s, flat, new[] { A(k0.y), B(k0.y), k0 }, Up);
                Knuckle(k0);
                if (hangs)
                {
                    DetailKit.Sweep(s, flat, new[] { A(y82), B(y82), B(y82) + new Vector3(side * 0.028f, -0.018f, 0.002f) }, Up);
                    Knuckle(B(y82) + Right * (side * 0.012f));
                }
                else { DetailKit.Sweep(s, flat, new[] { A(k1.y), B(k1.y), k1 }, Up); Knuckle(k1); }
                var at = s.At;
                s.At = at * DetailSink.Matrix(foot, q);
                // and the leaf on the sash, over the stile and along the bar
                for (int k = 0; k < 2; k++)
                {
                    Vector3 j = Joint(k == 0 ? y18 : y82);
                    var end = new Vector3(j.x + side * 0.095f, j.y, 0.022f);
                    if (k == 1 && hangs) DetailKit.Sweep(s, flat, new[] { new Vector3(j.x - side * 0.006f, j.y + 0.012f, 0.023f), new Vector3(j.x + side * 0.016f, j.y, 0.022f), end }, Up);
                    else DetailKit.Sweep(s, flat, new[] { j + Out * 0.004f, end }, Up);
                }
                // sash with its rebate and the weather lip round the outer edge
                DetailKit.Frame(s, Vector3.zero, cw, ch, Quaternion.identity, DetailSection.Rebate(0.034f, 0.026f, 0.016f, 0.011f), true);
                float ia = -cw * 0.5f + 0.031f, ib = -ia, ilo = 0.031f, ihi = ch - 0.031f;
                var bar = DetailSection.T(0.022f, 0.018f, 0.006f, 0.005f);
                DetailKit.Bar(s, bar, new Vector3(0f, ilo - 0.004f, 0f), new Vector3(0f, ihi + 0.004f, 0f), -Out, false);
                for (int k = 1; k < rows; k++)
                {
                    float y = ilo + high * k;
                    DetailKit.Bar(s, bar, new Vector3(ia - 0.004f, y, 0.001f), new Vector3(ib + 0.004f, y, 0.001f), -Out, false);
                }
                // which lights still hold glass
                var fill = new int[rows * 2];
                for (int i = 0; i < fill.Length; i++)
                {
                    float p = r.Next();
                    fill[i] = p < 0.2f ? 2 : p < 0.65f ? 1 : 0;
                    if (fill[i] == 2 && (i & 1) == 1 && fill[i - 1] == 2) fill[i] = 1;
                }
                void Light(int i, out float a, out float b, out float c, out float d)
                {
                    int col = i & 1, row = i >> 1;
                    a = col == 0 ? ia : 0.009f; b = col == 0 ? -0.009f : ib;
                    c = ilo + high * row + (row > 0 ? 0.009f : 0f); d = ilo + high * (row + 1) - (row < rows - 1 ? 0.009f : 0f);
                }
                s.Mat(DetailMat.Glass);
                for (int i = 0; i < fill.Length; i++)
                {
                    Light(i, out float a, out float b, out float c, out float d);
                    if (fill[i] == 2) { Pane(a, b, c, d, -0.001f, ref r); continue; }
                    if (fill[i] == 0) continue;
                    // one large piece left in a corner, short stubs round the rest
                    int k = r.Int(0, 4);
                    var corner = new Vector3((k & 1) == 0 ? a : b, k < 2 ? c : d, -0.001f);
                    Vector3 ex = Right * ((k & 1) == 0 ? b - a : a - b), ey = Up * (k < 2 ? d - c : c - d);
                    Vector3 m = corner + ex * r.Range(0.2f, 0.4f) + ey * r.Range(0.25f, 0.45f), u = corner + ex * r.Range(0.35f, 0.75f), v = corner + ey * r.Range(0.3f, 0.65f);
                    for (int l = 0; l < 3 && l < s.Levels; l++)
                    {
                        if (!s.Level(l)) continue;
                        Shard(corner, u, m); Shard(corner, m, v);
                    }
                    Teeth(a, b, c, d, -0.001f, 0.017f, 0.3f, 40 + i);
                }
                s.At = at;
                s.End();
                // close up only: screws, lip, handle, stay and putty
                s.Begin(DetailMat.Rust, endsAt: 12f, indoor: false);
                _w.Fix(s, Rect.MinMaxRect(Mathf.Max(0f, f0), cy, Mathf.Min(_w.Length, f1), cy + ch));
                s.At = at * DetailSink.Matrix(foot, q);
                for (int k = 0; k < 2; k++)
                {
                    Vector3 j = Joint(k == 0 ? y18 : y82);
                    Head(new Vector3(j.x + side * 0.03f, j.y, 0.025f), Out, 0.012f, 0.004f, 0);
                    Head(new Vector3(j.x + side * 0.08f, j.y, 0.025f), Out, 0.012f, 0.004f, 0);
                }
                DetailKit.Frame(s, new Vector3(0f, 0f, 0.0155f), cw, ch, Quaternion.identity, 0.012f, 0.007f, true, 0f);
                for (int k = 1; k < rows; k++) Head(new Vector3(0f, ilo + high * k, 0.012f), Out, 0.009f, 0.003f, 0);
                Handle(new Vector3(side * (cw * 0.5f - 0.016f), ch * 0.5f, 0.019f), 1f, -side, r.Range(0f, 12f));
                // the stay lies along the bottom rail, with its row of peg holes
                var tilt = Quaternion.AngleAxis(r.Range(-2.5f, 2.5f), Out);
                var pin = new Vector3(-side * cw * 0.2f, 0.019f, 0.022f);
                DetailKit.Box(s, pin + tilt * new Vector3(side * 0.117f, 0f, 0f), new Vector3(0.254f, 0.018f, 0.004f), tilt, 0f);
                for (int k = 0; k < 4; k++) Head(pin + tilt * new Vector3(side * (0.09f + 0.042f * k), 0f, 0.002f), Out, 0.01f, 0.002f, 0);
                s.Mat(DetailMat.Concrete);
                for (int i = 0; i < fill.Length; i++)
                {
                    Light(i, out float a, out float b, out float c, out float d);
                    PuttyRound(a, b, c, d, -0.002f, 1f, fill[i] == 2 ? 0.88f : 0.7f, ref r);
                }
                s.At = at;
                s.End();
            }

            /// <summary>Glass left in a frame: a ragged rim, at places only the putty, at others a splinter up to <paramref name="most"/> long.</summary>
            private void Teeth(float a, float b, float lo, float hi, float z, float most, float share, int salt)
            {
                var r = new DetailRng(_seed, 500 + salt);
                float w = b - a, h = hi - lo;
                most = Mathf.Min(most, Mathf.Min(w, h) * 0.42f);
                var foot = new List<Vector2>(); var tip = new List<Vector2>(); var deep = new List<float>();
                var corner = new[] { new Vector2(a, lo), new Vector2(b, lo), new Vector2(b, hi), new Vector2(a, hi) };
                for (int k = 0; k < 4; k++)
                {
                    Vector2 p = corner[k], d = corner[(k + 1) % 4] - p, before = p - corner[(k + 3) % 4];
                    float len = d.magnitude; d /= len; before /= before.magnitude;
                    var n = new Vector2(-d.y, d.x);
                    // splinters hold best in the corners
                    float c = most * r.Range(0.15f, 0.55f);
                    foot.Add(p); tip.Add(p + (d - before) * c); deep.Add(c);
                    float at = Mathf.Max(c * 1.1f, 0.01f);
                    while (at < len - most * 0.6f)
                    {
                        if (r.Chance(share))
                        {
                            // one splinter: rises steeply, falls in one or two breaks
                            float len0 = most * Mathf.Pow(r.Next(), 1.6f) + most * 0.1f, wide = most * r.Range(0.35f, 1.3f), lean = r.Range(-0.15f, 0.5f) * wide;
                            Put(at, r.Range(0f, 0.12f) * most, 0f);
                            Put(at + wide * r.Range(0.2f, 0.6f), len0, lean);
                            if (r.Chance(0.6f)) Put(at + wide * r.Range(0.65f, 0.9f), len0 * r.Range(0.25f, 0.6f), 0f);
                            at += wide;
                        }
                        else { Put(at, 0f, 0f); at += most * r.Range(0.4f, 1.6f); if (at < len - most * 0.6f) Put(at, 0f, 0f); }
                        at += 0.006f;
                    }
                    void Put(float t, float up, float lean)
                    {
                        t = Mathf.Min(t, len - most * 0.6f);
                        foot.Add(p + d * t); tip.Add(p + d * Mathf.Clamp(t + lean, 0f, len) + n * up); deep.Add(up);
                    }
                }
                for (int l = 0; l < s.Levels; l++)
                {
                    float e = s.Error(l) * 0.8f;
                    if (!s.Level(l) || most < e * 2f) continue;
                    for (int i = 0; i < foot.Count; i++)
                    {
                        int j = (i + 1) % foot.Count;
                        if (deep[i] < e && deep[j] < e) continue;
                        Vector3 A = foot[i], B = foot[j], C = tip[j], D = tip[i];
                        A.z = B.z = C.z = D.z = z;
                        for (int f = -1; f <= 1; f += 2)
                        {
                            if (deep[j] >= 0.002f) s.Tri(A, B, C, Out * f);
                            if (deep[i] >= 0.002f) s.Tri(A, C, D, Out * f);
                        }
                    }
                }
            }
        }
    }
}
