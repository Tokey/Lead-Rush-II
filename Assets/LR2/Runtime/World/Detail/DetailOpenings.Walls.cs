using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    internal sealed partial class DetailOpenings
    {
        /// <summary>One part of a wall line and what stands on its faces.</summary>
        private sealed class Side
        {
            private readonly DetailHost _h; private readonly DetailWall _w; private readonly DetailMap _map; private readonly DetailSink s;
            private readonly Rect _r; private readonly float F; private readonly Stuff _stuff; private readonly bool _hall;
            /// <summary>Ends of the line drawn out to the outer corner of the building.</summary>
            private readonly float _low, _high; private readonly bool _ownLow, _ownHigh, _cornerLow, _cornerHigh;
            // the same for every part of the line, so all of them lay out the same wall
            private readonly int _line;
            /// <summary>Top and foot of the cornice, height of the plinth.</summary>
            private readonly float _top, _lo, _foot;
            private readonly List<float> _pipes = new List<float>(), _piers = new List<float>();
            /// <summary>Half the width of the gap that a downpipe needs.</summary>
            private readonly float _pipeGap;
            private readonly List<Vector2> _gaps = new List<Vector2>();

            public Side(DetailHost h, DetailWall w, DetailMap map, DetailSink sink)
            {
                _h = h; _w = w; _map = map; s = sink; F = w.Thick * 0.5f; _stuff = Of(h); _hall = w.Height > 5f;
                for (int i = 0; i < w.Parts.Count; i++) if (w.Parts[i] == h) _r = w.Rects[i];
                float a = Reach(0f, -1f, out _ownLow, out _cornerLow), b = Reach(w.Length, 1f, out _ownHigh, out _cornerHigh);
                _low = -a; _high = w.Length + b;
                _line = DetailRng.Hash(w.Building.Seed, w.Building.Walls.IndexOf(w) + 1);
                _foot = _hall ? 0.5f : 0.36f;
                _top = w.Height - 0.02f;
                if (_stuff == Stuff.Brick) { _top -= 0.08f - ToJointDown(_top); _lo = _top - 0.40f; }
                else if (_stuff == Stuff.Block) _lo = _top - 0.30f;
                else if (_hall) _lo = _top - 0.30f;
                else { _top = w.Height - 0.1f; _lo = _top - 0.18f; }
                _pipeGap = Downpipes();
                if (_stuff != Stuff.Render) PlacePiers();
            }

            /// <summary>Metres from an end of the line to the outer face of the wall that crosses there.</summary>
            private float Reach(float x, float dir, out bool own, out bool corner)
            {
                own = false; corner = false;
                Vector3 end = _w.World(x, 0f, 0f), d = (Vector3)_w.ToWorld.GetColumn(0) * dir;
                foreach (var o in _w.Building.Walls)
                {
                    if (o == _w || Vector3.Dot(o.Outward, d) < 0.95f) continue;
                    float g = Vector3.Dot(o.World(0f, 0f, o.Thick * 0.5f) - end, d);
                    if (g < -0.05f || g > 0.6f) continue;
                    own = g < 0.03f; corner = true;
                    return Mathf.Max(0f, g);
                }
                return 0f;
            }

            /// <summary>Where the roofs family hangs the downpipes of this side.</summary>
            private float Downpipes()
            {
                var c = DetailHouse.Of(_map, _w.Building);
                if (c == null) return 0f;
                Vector3 n = c.LocalDir(_w.Outward);
                if (Mathf.Abs(n.z) < 0.7f) return 0f;
                int k = n.z > 0f ? 1 : -1;
                foreach (float x in DetailRoofs.PipesAt(c, _map, k))
                    _pipes.Add(Vector3.Dot(c.World(new Vector3(x, 0f, k * c.Oz)) - (Vector3)_w.ToWorld.GetColumn(3), (Vector3)_w.ToWorld.GetColumn(0)));
                return c.Steel ? 0.12f : 0.18f;
            }

            private bool Pipe(float x, float reach)
            {
                foreach (float p in _pipes) if (Mathf.Abs(p - x) < reach) return true;
                return false;
            }

            public void Draw()
            {
                Cornice();
                Plinth();
                if (_stuff != Stuff.Render) { Piers(); Ties(); }
                else { Spalls(PlaceSpalls()); Patches(); }
                if (_hall) String();
                Quoins();
                Angle();
            }

            private bool First => _r.xMin < 0.01f;
            private bool Last => _r.xMax > _w.Length - 0.01f;

            /// <summary>Splits x of this part on a grid of the whole line; the ends of the line go out to the corner of the building.</summary>
            private List<Vector2> Cells(float grid)
            {
                var l = new List<Vector2>();
                int k0 = Mathf.FloorToInt((_r.xMin + 0.001f) / grid), k1 = Mathf.CeilToInt((_r.xMax - 0.001f) / grid);
                for (int k = k0; k < k1; k++)
                {
                    float a = Mathf.Max(_r.xMin, k * grid), b = Mathf.Min(_r.xMax, (k + 1) * grid);
                    if (b - a < 0.25f && l.Count > 0) { l[l.Count - 1] = new Vector2(l[l.Count - 1].x, b); continue; }
                    if (b - a > 0.02f) l.Add(new Vector2(a, b));
                }
                if (l.Count == 0) return l;
                if (l.Count > 1 && l[0].y - l[0].x < 0.25f) { l[1] = new Vector2(l[0].x, l[1].y); l.RemoveAt(0); }
                if (First) l[0] = new Vector2(_low, l[0].y);
                if (Last) l[l.Count - 1] = new Vector2(l[l.Count - 1].x, _high);
                return l;
            }

            /// <summary>What is left of a cell between the gaps in <see cref="_gaps"/>.</summary>
            private List<Vector2> Between(Vector2 cell)
            {
                var l = new List<Vector2> { cell };
                foreach (var g in _gaps)
                    for (int i = l.Count - 1; i >= 0; i--)
                    {
                        var c = l[i];
                        if (g.y <= c.x || g.x >= c.y) continue;
                        l.RemoveAt(i);
                        if (c.y - g.y > 0.06f) l.Insert(i, new Vector2(g.y, c.y));
                        if (g.x - c.x > 0.06f) l.Insert(i, new Vector2(c.x, g.x));
                    }
                return l;
            }

            /// <summary>Which ends of a moulding meet a corner of the building and are cut at 45 degrees.</summary>
            private int Mitre(Vector2 c) => (_cornerLow && c.x <= _low + 0.001f ? 1 : 0) | (_cornerHigh && c.y >= _high - 0.001f ? 2 : 0);

            /// <summary>What of the part holds a piece. A short end round a corner of the building hangs on the last 5 cm of the wall.</summary>
            private Rect OnPart(float a, float b, float y0, float y1)
            {
                float x0 = Mathf.Clamp(a, _r.xMin, _r.xMax - 0.05f);
                return Rect.MinMaxRect(x0, y0, Mathf.Max(x0 + 0.05f, Mathf.Min(b, _r.xMax)), y1);
            }

            private float ToJointDown(float y) => ToJoint(_w, y, 0.08f);
            /// <summary>Metres along the line from x to the next upright joint of the picture.</summary>
            private float ToJointX(float x, float step)
            {
                Vector3 p = _w.World(x, 0f, 0f), d = _w.ToWorld.GetColumn(0);
                float k = Vector3.Dot(p, d) / step;
                return (Mathf.Ceil(k - 0.001f) - k) * step;
            }

            /// <summary>A four-sided face that need not be flat: two triangles, each with its own normal on the side of <paramref name="to"/>.</summary>
            private void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 to)
            {
                Tri(a, b, c); Tri(a, c, d);
                void Tri(Vector3 p, Vector3 q, Vector3 r)
                {
                    Vector3 n = Vector3.Cross(q - p, r - p);
                    float m = n.magnitude;
                    if (m < 1e-7f) return;
                    n /= m;
                    s.Tri(p, q, r, Vector3.Dot(n, to) < 0f ? -n : n);
                }
            }

            // ---------------------------------------------------------------------------------------------------- top of the wall

            private bool Shot(int k) => new DetailRng(_line, 1000 + k).Chance(0.1f);

            /// <summary>Top of the wall under the eaves: brick courses that step out over a row of dentils, a cast ring beam on corbels, or a render
            /// cast band with a drip. Mitred at the corners, left open where a downpipe comes down.</summary>
            private void Cornice()
            {
                if (_r.yMax < _w.Height - 0.03f || _r.height < 0.7f) return;
                // a rendered house with a parapet has its own band on top: a second one under it looked stuck on
                if (_stuff == Stuff.Render && _w.Building.Parapets.Count > 0) return;
                bool brick = _stuff == Stuff.Brick, block = _stuff == Stuff.Block;
                float top = _top, lo = _lo, grid = brick ? 0.96f : 1.4f;
                bool teeth = brick && new DetailRng(_w.Building.Seed, 91).Next() < 0.75f;
                _gaps.Clear();
                foreach (float p in _pipes) _gaps.Add(new Vector2(p - _pipeGap, p + _pipeGap));
                int i = 0;
                foreach (var cell in Cells(grid))
                {
                    int seed = DetailRng.Hash(_h.Seed, 1000 + i++);
                    int k = Mathf.FloorToInt((cell.x + cell.y) * 0.5f / grid);
                    bool shot = Shot(k);                // knocked off here; no break may reach past its own edge, or a face turns inside out
                    Corner[] c;
                    int back;
                    if (brick)
                    {
                        float a = teeth ? 0.012f : 0.035f;
                        c = new[]
                        {
                            new Corner(F - 0.01f, lo), new Corner(F + a, lo), new Corner(F + a, lo + 0.08f), new Corner(F + 0.055f, lo + 0.08f), new Corner(F + 0.055f, lo + 0.16f),
                            new Corner(F + 0.075f, lo + 0.16f, -0.016f, 0.012f, 1), new Corner(F + 0.075f, lo + 0.24f), new Corner(F + 0.095f, lo + 0.24f, -0.016f, 0.02f, 2),
                            new Corner(F + 0.095f, top - 0.025f), new Corner(F + 0.07f, top), new Corner(F - 0.01f, top)
                        };
                        back = 1 << 10;
                        // the two outer courses are gone
                        if (shot) c = new[] { new Corner(F - 0.01f, lo), new Corner(F + a, lo), new Corner(F + a, lo + 0.08f), new Corner(F + 0.055f, lo + 0.08f), new Corner(F + 0.055f, lo + 0.16f, -0.026f, -0.022f, 1), new Corner(F + 0.06f, top - 0.07f, -0.03f, 0.02f, 2), new Corner(F + 0.02f, top), new Corner(F - 0.01f, top) };
                        if (shot) back = 1 << 7;
                    }
                    else if (block)
                    {
                        c = new[]
                        {
                            new Corner(F - 0.01f, lo), new Corner(F + 0.05f, lo), new Corner(F + 0.05f, lo + 0.015f), new Corner(F + 0.07f, lo + 0.015f), new Corner(F + 0.07f, lo),
                            new Corner(F + 0.085f, lo, -0.012f, 0.008f, 1), new Corner(F + 0.085f, top - 0.012f, -0.015f, -0.014f, 2),
                            new Corner(F + 0.07f, top), new Corner(F - 0.01f, top)
                        };
                        back = 1 << 8;
                        // knocked off: the drip goes with the edge, or the broken line would cross it
                        if (shot) c = new[] { new Corner(F - 0.01f, lo), new Corner(F + 0.05f, lo), new Corner(F + 0.085f, lo, -0.03f, 0.038f, 1), new Corner(F + 0.085f, top - 0.012f, -0.03f, -0.028f, 2), new Corner(F + 0.07f, top), new Corner(F - 0.01f, top) };
                        if (shot) back = 1 << 5;
                    }
                    else
                    {
                        float bed = _hall ? 0.1f : 0.06f;
                        c = new[]
                        {
                            new Corner(F - 0.01f, lo), new Corner(F + 0.04f, lo), new Corner(F + 0.04f, lo + bed), new Corner(F + 0.065f, lo + bed), new Corner(F + 0.065f, lo + bed - 0.015f),
                            // a steep weathered top that catches the sun over the shadow of the drip
                            new Corner(F + 0.08f, lo + bed - 0.015f, -0.012f, 0.009f, 1), new Corner(F + 0.08f, top - 0.036f, -0.014f, -0.012f, 2),
                            new Corner(F + 0.035f, top), new Corner(F - 0.01f, top)
                        };
                        back = 1 << 8;
                        if (shot) c = new[] { new Corner(F - 0.01f, lo), new Corner(F + 0.04f, lo), new Corner(F + 0.04f, lo + bed), new Corner(F + 0.08f, lo + bed, -0.03f, 0.028f, 1), new Corner(F + 0.08f, top - 0.036f, -0.03f, -0.022f, 2), new Corner(F + 0.035f, top), new Corner(F - 0.01f, top) };
                        if (shot) back = 1 << 6;
                    }
                    foreach (var seg in Between(cell))
                    {
                        // on rendered walls the band is cast concrete: in the wall's own render it showed only as two thin lines
                        s.Begin(brick ? DetailMat.Host : DetailMat.Concrete, indoor: false);
                        int mitre = Mitre(seg);
                        // an end is closed only where one can look into it: at a gap, a corner or next to a knocked off stretch
                        int ends = mitre | (shot || seg.x > cell.x + 0.001f || Shot(k - 1) ? 1 : 0) | (shot || seg.y < cell.y - 0.001f || Shot(k + 1) ? 2 : 0);
                        Rough(s, new Vector3(seg.x, 0f, 0f), new Vector3(seg.y, 0f, 0f), Out, Up, c, seed, brick ? 0.2f : 0.34f, shot ? Wear.Torn : Wear.Chips, back, mitre: mitre, pivot: F, ends: ends);
                        if (teeth) Dentils(seg, lo);
                        if (block) Corbels(seg, lo);
                        _w.Fix(s, OnPart(seg.x, seg.y, lo, top));
                        s.End();
                    }
                }
            }

            private void Dentils(Vector2 seg, float lo)
            {
                const float pitch = 0.24f, wide = 0.115f;
                float d0 = ToJointX(0f, pitch) + 0.06f;
                Vector3 o = _w.ToWorld.GetColumn(3), d = _w.ToWorld.GetColumn(0);
                int world = Mathf.RoundToInt((Vector3.Dot(o, d) + d0) / pitch);
                for (int n = Mathf.CeilToInt((seg.x - d0 - wide * 0.5f) / pitch); d0 + n * pitch + wide * 0.5f < seg.y; n++)
                {
                    float x = d0 + n * pitch;
                    if (_cornerLow && x < _low + 0.06f || _cornerHigh && x + wide > _high - 0.06f || Pipe(x + wide * 0.5f, _pipeGap + wide * 0.5f)) continue;
                    if (new DetailRng(_line, 3000 + world + n).Chance(0.1f)) continue;
                    for (int l = 0; l < s.Levels; l++)
                        if (s.Level(l) && s.Error(l) < 0.008f) DetailKit.One(s, l, new Vector3(x + wide * 0.5f, lo + 0.04f, F + 0.034f), new Vector3(wide, 0.07f, 0.044f), Quaternion.identity, DetailKit.Faces.Back | DetailKit.Faces.Top);
                }
            }

            /// <summary>Short brackets under a cast ring beam, each 1.2 m.</summary>
            private void Corbels(Vector2 seg, float lo)
            {
                const float pitch = 1.2f;
                for (int n = Mathf.CeilToInt((seg.x - 0.6f) / pitch); 0.6f + n * pitch < seg.y; n++)
                {
                    float x = 0.6f + n * pitch;
                    if (x < 0.3f || x > _w.Length - 0.3f || Pipe(x, _pipeGap + 0.08f)) continue;
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (!s.Level(l) || s.Error(l) > 0.02f) continue;
                        Vector3 P(float side, float up, float z) => new Vector3(x + side, lo + up, F + z);
                        s.Quad(P(-0.06f, -0.14f, 0.02f), P(0.06f, -0.14f, 0.02f), P(0.06f, -0.07f, 0.08f), P(-0.06f, -0.07f, 0.08f), new Vector3(0f, -0.65f, 0.76f));
                        s.Quad(P(-0.06f, -0.07f, 0.08f), P(0.06f, -0.07f, 0.08f), P(0.06f, 0f, 0.08f), P(-0.06f, 0f, 0.08f), Out);
                        s.Quad(P(-0.06f, -0.14f, 0f), P(0.06f, -0.14f, 0f), P(0.06f, -0.14f, 0.02f), P(-0.06f, -0.14f, 0.02f), -Up);
                        for (int side = -1; side <= 1; side += 2)
                            Face(P(side * 0.06f, -0.14f, 0f), P(side * 0.06f, -0.14f, 0.02f), P(side * 0.06f, -0.07f, 0.08f), P(side * 0.06f, 0f, 0.08f), Right * side);
                        for (int side = -1; side <= 1; side += 2) s.Tri(P(side * 0.06f, -0.14f, 0f), P(side * 0.06f, 0f, 0.08f), P(side * 0.06f, 0f, 0f), Right * side);
                    }
                }
            }

            // ---------------------------------------------------------------------------------------------------- foot and storey line

            /// <summary>Foot of the wall: cast cement plinth with a weathered top, in casts of 1.3 m with open joints; here and there one is broken
            /// down or gone.</summary>
            private void Plinth()
            {
                if (_r.yMin > 0.05f || _r.height < 0.45f) return;
                float high = _foot;
                _gaps.Clear();
                foreach (float p in _pipes) _gaps.Add(new Vector2(p - 0.08f, p + 0.08f));
                int i = 0;
                foreach (var cell in Cells(1.3f))
                {
                    int seed = DetailRng.Hash(_h.Seed, 2000 + i++);
                    float a = cell.x, b = cell.y;
                    // stays clear of the frames
                    foreach (var o in _w.Openings)
                    {
                        if (o.Rect.yMin > high + 0.1f) continue;
                        if (Mathf.Abs(a - o.Rect.xMax) < 0.02f) a = o.Rect.xMax + 0.19f;
                        if (Mathf.Abs(b - o.Rect.xMin) < 0.02f) b = o.Rect.xMin - 0.19f;
                    }
                    var r = new DetailRng(seed);
                    bool gone = r.Chance(0.07f), broken = r.Chance(0.15f);
                    if (b - a < 0.15f || gone) continue;
                    float fall = broken ? high * 0.45f : 0f;
                    // the wide foot stays under 15 cm over the floor, also where the floor lies lower than the wall begins
                    Vector3 at = _w.World((a + b) * 0.5f, 0.2f, F + 0.15f);
                    float step = Mathf.Clamp(0.12f - (at.y - 0.2f - _map.FloorAt(at)), -0.06f, 0.12f);
                    var c = new[]
                    {
                        new Corner(F - 0.008f, -0.12f), new Corner(F + 0.068f, -0.12f), new Corner(F + 0.068f, step), new Corner(F + 0.03f, step + 0.022f),
                        new Corner(F + 0.03f, high - 0.04f, -0.022f, broken ? 0.04f - fall : -0.026f, 1), new Corner(F + 0.001f, high, 0f, -fall, broken ? 1 : 0), new Corner(F - 0.008f, high, 0f, -fall, broken ? 1 : 0)
                    };
                    foreach (var seg in Between(new Vector2(a, b)))
                    {
                        int mitre = Mitre(seg);
                        float x0 = seg.x + ((mitre & 1) != 0 ? 0f : 0.003f), x1 = seg.y - ((mitre & 2) != 0 ? 0f : 0.003f);
                        s.Begin(DetailMat.Concrete, indoor: false);
                        Rough(s, new Vector3(x0, 0f, 0f), new Vector3(x1, 0f, 0f), Out, Up, c, seed, broken ? 0.11f : 0.17f, broken ? Wear.Torn : Wear.Chips, 1 << 6, mitre: mitre, pivot: F);
                        _w.Fix(s, OnPart(x0, x1, 0f, high));
                        s.End();
                    }
                }
            }

            /// <summary>Cast string course of the halls at storey height, with a drip under it. It stops at openings and wraps the piers.</summary>
            private void String()
            {
                float y = 3.84f + ToJoint(_w, 3.84f, 0.08f);
                // rendered walls have none, and under a cornice it would only make a second rail
                if (_stuff == Stuff.Render || _r.yMin > y || _r.yMax < y + 0.16f || _lo - (y + 0.16f) < 0.8f) return;
                _gaps.Clear();
                foreach (float p in _pipes) _gaps.Add(new Vector2(p - 0.12f, p + 0.12f));
                float half = _stuff == Stuff.Block ? 0.2f : 0.18f;
                foreach (float p in _piers) _gaps.Add(new Vector2(p - half - 0.03f, p + half + 0.03f));
                foreach (var o in _w.Openings) Keep(o, y);
                var c = new[]
                {
                    new Corner(F - 0.01f, y), new Corner(F + 0.055f, y), new Corner(F + 0.055f, y + 0.016f), new Corner(F + 0.075f, y + 0.016f),
                    new Corner(F + 0.075f, y + 0.115f, -0.026f, -0.022f, 1), new Corner(F + 0.002f, y + 0.16f), new Corner(F - 0.01f, y + 0.16f)
                };
                // the runs between gaps, the same for every part of the line: a short or blocked one is left out whole, so no stub floats
                var runs = Between(new Vector2(_low, _high));
                runs.RemoveAll(g => g.y - g.x < 0.5f || !Free(_map, _w, g.x, y, F + 0.01f, g.y, y + 0.16f, F + 0.08f));
                int i = 0;
                foreach (var cell in Cells(1.4f))
                {
                    int seed = DetailRng.Hash(_h.Seed, 4000 + i++);
                    foreach (var run in runs)
                    {
                        var seg = new Vector2(Mathf.Max(cell.x, run.x), Mathf.Min(cell.y, run.y));
                        if (seg.y - seg.x < 0.02f) continue;
                        int mitre = Mitre(seg);
                        s.Begin(DetailMat.Concrete, indoor: false);
                        Rough(s, new Vector3(seg.x, 0f, 0f), new Vector3(seg.y, 0f, 0f), Out, Up, c, seed, 0.28f, Wear.Chips, 1 << 6, mitre: mitre, pivot: F, until: 0.04f);
                        _w.Fix(s, OnPart(seg.x, seg.y, y, y + 0.16f));
                        s.End();
                    }
                }
                foreach (float p in _piers)
                {
                    float a = p - half - 0.03f, b = p + half + 0.03f;
                    if (p < _r.xMin || p >= _r.xMax || !Free(_map, _w, a, y, F + 0.01f, b, y + 0.16f, F + 0.1f)) continue;
                    var round = new[]
                    {
                        new Corner(F - 0.01f, y), new Corner(F + 0.075f, y), new Corner(F + 0.075f, y + 0.016f), new Corner(F + 0.095f, y + 0.016f),
                        new Corner(F + 0.095f, y + 0.115f, -0.02f, -0.02f, 1), new Corner(F + 0.05f, y + 0.16f), new Corner(F - 0.01f, y + 0.16f)
                    };
                    s.Begin(DetailMat.Concrete, indoor: false);
                    Rough(s, new Vector3(a, 0f, 0f), new Vector3(b, 0f, 0f), Out, Up, round, DetailRng.Hash(_h.Seed, 4500 + Mathf.RoundToInt(p * 10f)), 0.2f, Wear.Chips, 1 << 6, until: 0.04f);
                    _w.Fix(s, OnPart(a, b, y, y + 0.16f));
                    s.End();
                }
            }

            /// <summary>Keeps the string course off an opening and off what hangs over it: lintel, shutter box or the rail of a sliding gate.</summary>
            private void Keep(DetailOpening o, float y)
            {
                bool slides = o.Kind == OpeningKind.Gate && _stuff == Stuff.Render;
                float x0 = o.Rect.xMin, x1 = o.Rect.xMax, over = slides ? 0.55f : 0.15f;
                if (o.Rect.yMin > y + 0.31f || o.Rect.yMax + over < y) return;
                float a = x0 - 0.15f, b = x1 + 0.15f;
                if (slides)
                {
                    // the same reach as Hole.Slide gives its rail
                    float free0 = x0, free1 = _w.Length - x1, wide = x1 - x0;
                    foreach (var q in _w.Openings) { if (q == o || q.Rect.yMax < o.Rect.yMax - 0.3f) continue; if (q.Rect.xMin > x1) free1 = Mathf.Min(free1, q.Rect.xMin - x1); else if (q.Rect.xMax < x0) free0 = Mathf.Min(free0, x0 - q.Rect.xMax); }
                    if (free1 > free0) b = Mathf.Min(_w.Length, x1 + Mathf.Min(wide, free1 - 0.1f) + 0.1f);
                    else a = Mathf.Max(0f, x0 - Mathf.Min(wide, free0 - 0.1f) - 0.1f);
                }
                _gaps.Add(new Vector2(a, b));
            }

            // ---------------------------------------------------------------------------------------------------- corners

            /// <summary>Cast corner stones from the plinth to the cornice, long and short legs in turn.</summary>
            private void Quoins()
            {
                float course = _stuff == Stuff.Block ? 0.4f : 0.32f, joint = 0.012f, p = _stuff == Stuff.Render ? 0.022f : 0.025f;
                float from = _foot + ToJoint(_w, _foot, Course(_stuff)), to = _lo - joint;
                for (int end = 0; end < 2; end++)
                {
                    bool low = end == 0;
                    if (low ? !(First && _ownLow) : !(Last && _ownHigh)) continue;
                    float x = low ? _low : _high, dir = low ? 1f : -1f;
                    int start = DetailRng.Hash(_w.Building.Seed, 7 + Mathf.RoundToInt(_w.World(x, 0f, 0f).x + _w.World(x, 0f, 0f).z * 3f)) & 1;
                    var stones = new List<Vector4>(4);
                    int n = 0;
                    for (float y = from; y < to - 0.1f; y += course, n++)
                    {
                        float y1 = Mathf.Min(y + course - joint, to);
                        if (to - (y + course) < 0.14f) y1 = to;
                        float mid = (y + y1) * 0.5f;
                        bool wide = ((n + start) & 1) == 0;
                        if (mid >= _r.yMin && mid < _r.yMax) stones.Add(new Vector4(y, y1, wide ? 0.28f : 0.18f, wide ? 0.18f : 0.28f));
                        if (stones.Count == 4 || stones.Count > 0 && (y + course >= to - 0.14f || y1 >= to))
                        {
                            Stack(x, dir, p, stones, end * 40 + n);
                            stones.Clear();
                        }
                        if (y1 >= to) break;
                    }
                }
            }

            /// <summary>Up to four corner stones that fall together. Each stone: y0, y1, leg on this face, leg on the other.</summary>
            private void Stack(float x0, float dir, float p, List<Vector4> stones, int salt)
            {
                float y0 = stones[0].x, y1 = stones[stones.Count - 1].y;
                s.Begin(DetailMat.Concrete, indoor: false);
                _w.Fix(s, x0 < _w.Length * 0.5f ? Rect.MinMaxRect(0f, y0, 0.3f, y1) : Rect.MinMaxRect(_w.Length - 0.3f, y0, _w.Length, y1));
                for (int i = 0; i < stones.Count; i++) Stone(x0, dir, p, stones[i], DetailRng.Hash(_h.Seed, 700 + salt * 5 + i));
                // far away: one strip on each face
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l) || s.Error(l) < 0.02f || s.Error(l) > 0.04f) continue;
                    float a = x0 - dir * p, b = x0 + dir * 0.23f;
                    s.Quad(new Vector3(a, y0, F + p), new Vector3(b, y0, F + p), new Vector3(b, y1, F + p), new Vector3(a, y1, F + p), Out);
                    s.Quad(new Vector3(a, y0, F + p), new Vector3(a, y1, F + p), new Vector3(a, y1, F - 0.23f), new Vector3(a, y0, F - 0.23f), Right * -dir);
                }
                s.End();
            }

            private void Stone(float x0, float dir, float p, Vector4 st, int seed)
            {
                var r = new DetailRng(seed);
                p += r.Bell() * 0.003f;
                float legA = st.z + r.Bell() * 0.004f, legB = st.w + r.Bell() * 0.004f;
                int broke = r.Chance(0.17f) ? r.Int(0, 3) : -1;
                float bite = r.Range(0.6f, 1f);
                bool under = r.Chance(0.4f);
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l) || s.Error(l) > 0.02f) continue;
                    bool near = s.Error(l) < 0.002f, mid = s.Error(l) < 0.008f;
                    float cut = near ? 0.008f : 0f;
                    // corners of the L seen from above: u into the wall face from the corner of the building
                    var o = near
                        ? new[] { new Vector2(-p, F + p - cut), new Vector2(-p + cut, F + p), new Vector2(legA, F + p), new Vector2(legA, F - 0.01f), new Vector2(0.01f, F - 0.01f), new Vector2(0.01f, F - legB), new Vector2(-p, F - legB) }
                        : new[] { new Vector2(-p, F + p), new Vector2(legA, F + p), new Vector2(legA, F - 0.01f), new Vector2(0.01f, F - 0.01f), new Vector2(0.01f, F - legB), new Vector2(-p, F - legB) };
                    int n = o.Length, first = near ? 0 : -1;
                    Vector3 P(int i, int ring)
                    {
                        Vector2 q = o[i];
                        float y = ring == 0 ? st.x : ring == 1 ? st.x + cut : ring == 2 ? st.y - cut : st.y;
                        if (near && (ring == 0 || ring == 3))
                        {
                            // the rounded arris at the bed and top
                            int k = i;
                            if (k == 0 || k == 6) q.x += cut;
                            if (k == 1 || k == 2) q.y -= cut;
                            if (k == 2 || k == 3) q.x -= cut;
                            if (k == 5 || k == 6) q.y += cut;
                        }
                        // one corner knocked off
                        bool high = !under, atRing = high ? ring >= 2 : ring <= 1;
                        if (broke >= 0 && mid && atRing)
                        {
                            int k = near ? i : i == 0 ? 0 : i + 1;
                            float dy = (high ? -1f : 1f) * 0.045f * bite;
                            if (broke == 0 && k == 2) { q.x -= 0.055f * bite; q.y -= 0.014f; y += dy; }
                            if (broke == 1 && k <= 1) { q.x += 0.022f * bite; q.y -= 0.022f * bite; y += dy; }
                            if (broke == 2 && k == 6) { q.y += 0.055f * bite; q.x += 0.014f; y += dy; }
                        }
                        return new Vector3(x0 + dir * q.x, y, q.y);
                    }
                    void Band(int i, Vector3 nn)
                    {
                        int j = (i + 1) % n;
                        if (near)
                        {
                            Face(P(i, 0), P(j, 0), P(j, 1), P(i, 1), nn - Up);
                            Face(P(i, 1), P(j, 1), P(j, 2), P(i, 2), nn);
                            Face(P(i, 2), P(j, 2), P(j, 3), P(i, 3), nn + Up);
                        }
                        else Face(P(i, 0), P(j, 0), P(j, 3), P(i, 3), nn);
                    }
                    Vector3 alongA = Right * dir;
                    if (near) Band(0, (Out - alongA).normalized);
                    Band(1 + first, Out);
                    Band(2 + first, alongA);
                    Band(5 + first, -Out);
                    Band(6 + first, -alongA);
                    if (!mid) continue;
                    // bed and top, seen in the open joints
                    var flat = new Vector2[n];
                    for (int i = 0; i < n; i++) { var q = P(i, 3); flat[i] = new Vector2(q.x, q.z); }
                    var t = DetailKit.Triangulate(flat);
                    for (int k = 0; k < t.Count; k += 3)
                    {
                        s.Tri(P(t[k], 3), P(t[k + 1], 3), P(t[k + 2], 3), Up);
                        s.Tri(P(t[k], 0), P(t[k + 1], 0), P(t[k + 2], 0), -Up);
                    }
                }
            }

            /// <summary>Some corners of a rendered building still have the steel angle that guarded them.</summary>
            private void Angle()
            {
                if (_stuff != Stuff.Render || _r.height < _w.Height - 0.1f) return;
                for (int end = 0; end < 2; end++)
                {
                    bool low = end == 0;
                    if (low ? !(First && _ownLow) : !(Last && _ownHigh)) continue;
                    float x = low ? _low : _high, dir = low ? 1f : -1f, guard = 1.45f;
                    var r = new DetailRng(_h.Seed, 60 + end);
                    if (!r.Chance(0.34f)) continue;
                    s.Begin(DetailMat.Rust, indoor: false);
                    _w.Fix(s, low ? Rect.MinMaxRect(0f, 0f, 0.2f, guard) : Rect.MinMaxRect(_w.Length - 0.2f, 0f, _w.Length, guard));
                    const float t = 0.006f, q = 0.029f;
                    float bent = r.Range(0.001f, 0.004f);
                    var way = new[] { new Vector3(x - dir * q, 0.01f, F + q), new Vector3(x - dir * (q - bent), guard * r.Range(0.35f, 0.6f), F + q - bent), new Vector3(x - dir * q, guard, F + q) };
                    // legs: along +dir on the front, along -z on the end
                    var L = new DetailSection(new[] { new Vector2(0f, 0f), new Vector2(-0.09f, 0f), new Vector2(-0.09f, -t), new Vector2(-t, -t), new Vector2(-t, -0.09f), new Vector2(0f, -0.09f) }, new[] { new Vector2(0f, 0f), new Vector2(-0.09f, 0f), new Vector2(0f, -0.09f) }, 0.012f);
                    // going up x of the section points to -x: right for the low end when it runs down
                    if (!low) System.Array.Reverse(way);
                    DetailKit.Sweep(s, L, way, Out);
                    for (int k = 0; k < 3; k++) DetailKit.Rivet(s, new Vector3(x + dir * 0.03f, guard * (0.14f + 0.36f * k), F + q), Out, 0.024f);
                    s.End();
                }
            }

            // ---------------------------------------------------------------------------------------------------- piers

            /// <summary>Piers between the openings; the corners have their stones instead.</summary>
            private void PlacePiers()
            {
                float half = _stuff == Stuff.Brick ? 0.24f : 0.2f, top = _w.Height - 0.34f;
                int n = Mathf.Max(1, Mathf.RoundToInt(_w.Length / (_hall ? 4.4f : 3.6f)));
                for (int k = 1; k < n; k++)
                {
                    float x = _w.Length * k / n;
                    for (int t = 0; t < 7; t++)
                    {
                        float q = x + (t + 1) / 2 * ((t & 1) == 0 ? 0.35f : -0.35f);
                        q += ToJointX(q, half);
                        if (q > 1.2f && q < _w.Length - 1.2f && !Pipe(q, half + 0.3f) && _w.Free(Rect.MinMaxRect(q - half, 0f, q + half, top), 0.5f)) { _piers.Add(q); break; }
                    }
                }
            }

            /// <summary>Brick or block piers, 5 cm out: cast base block, a shaft with both arrises splayed wide, a corbelled head with its padstone.</summary>
            private void Piers()
            {
                bool brick = _stuff == Stuff.Brick;
                float half = brick ? 0.18f : 0.2f, course = Course(_stuff), head = _lo - 0.27f;
                const float foot = 0.56f, proud = 0.05f, splay = 0.042f;
                if (_r.yMin > 0.05f || _r.yMax < _lo - 0.01f) return;
                for (int k = 0; k < _piers.Count; k++)
                {
                    float mid = _piers[k], a = mid - half, b = mid + half;
                    if (mid < _r.xMin || mid >= _r.xMax) continue;
                    int seed = DetailRng.Hash(_h.Seed, 3000 + Mathf.RoundToInt(mid * 10f));
                    // shaft
                    float len = course * (brick ? 14f : 6f);
                    bool below = true;
                    for (float y = foot; y < head - 0.05f;)
                    {
                        float next = y + len;
                        next += ToJoint(_w, next, course);
                        if (next > head - 0.3f) next = head;
                        bool clear = Free(_map, _w, a - 0.06f, y, F + 0.01f, b + 0.06f, next, F + 0.1f);
                        if (clear)
                        {
                            s.Begin(DetailMat.Host, indoor: false);
                            var c = new[] { new Corner(a, F - 0.01f), new Corner(b, F - 0.01f), new Corner(b, F + proud - splay), new Corner(b - splay, F + proud), new Corner(a + splay, F + proud), new Corner(a, F + proud - splay) };
                            // section in x and z, pushed up
                            int ends = (below ? 0 : 1) | (next < head && !Free(_map, _w, a - 0.06f, next, F + 0.01f, b + 0.06f, next + 0.3f, F + 0.1f) ? 2 : 0);
                            Rough(s, new Vector3(0f, y, 0f), new Vector3(0f, next, 0f), Right, Out, c, seed, 2f, Wear.Chips, 1, ends: ends);
                            _w.Fix(s, OnPart(a, b, y, next));
                            s.End();
                        }
                        below = clear; y = next;
                    }
                    PierBase(mid, half + 0.07f, seed);
                    PierHead(mid, half + 0.06f, head, seed);
                }
            }

            private void PierBase(float mid, float half, int seed)
            {
                if (!Free(_map, _w, mid - half, 0f, F + 0.01f, mid + half, 0.56f, F + 0.1f)) return;
                s.Begin(DetailMat.Concrete, indoor: false);
                var c = new[] { new Corner(F - 0.008f, -0.1f), new Corner(F + 0.058f, -0.1f), new Corner(F + 0.058f, 0.515f, -0.022f, -0.02f, 1), new Corner(F + 0.02f, 0.56f), new Corner(F - 0.008f, 0.56f) };
                Rough(s, new Vector3(mid - half, 0f, 0f), new Vector3(mid + half, 0f, 0f), Out, Up, c, seed + 1, 0.13f, Wear.Chips, 1 << 4);
                _w.Fix(s, OnPart(mid - half, mid + half, 0f, 0.56f));
                s.End();
            }

            /// <summary>Two brick courses corbelled out and the padstone on them that the roof truss sits on.</summary>
            private void PierHead(float mid, float half, float y, int seed)
            {
                if (!Free(_map, _w, mid - half - 0.03f, y, F + 0.01f, mid + half + 0.03f, y + 0.27f, F + 0.12f)) return;
                s.Begin(DetailMat.Host, indoor: false);
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l) || s.Error(l) > 0.02f) continue;
                    DetailKit.One(s, l, new Vector3(mid, y + 0.0395f, F + 0.031f), new Vector3(half * 2f, 0.079f, 0.078f), Quaternion.identity, DetailKit.Faces.Back | DetailKit.Faces.Top);
                    DetailKit.One(s, l, new Vector3(mid, y + 0.1195f, F + 0.041f), new Vector3(half * 2f + 0.02f, 0.079f, 0.098f), Quaternion.identity, DetailKit.Faces.Back | DetailKit.Faces.Top);
                }
                s.Mat(DetailMat.Concrete);
                var c = new[] { new Corner(F - 0.008f, y + 0.159f), new Corner(F + 0.1f, y + 0.159f), new Corner(F + 0.1f, y + 0.238f, -0.022f, -0.018f, 1), new Corner(F + 0.004f, y + 0.27f), new Corner(F - 0.008f, y + 0.27f) };
                Rough(s, new Vector3(mid - half - 0.03f, 0f, 0f), new Vector3(mid + half + 0.03f, 0f, 0f), Out, Up, c, seed + 2, 0.14f, Wear.Chips, 1 << 4, until: 0.04f);
                _w.Fix(s, OnPart(mid - half, mid + half, y - 0.1f, y + 0.27f));
                s.End();
            }

            // ---------------------------------------------------------------------------------------------------- ties

            /// <summary>Plates of the rods that hold old brickwork together: round cast ones with spokes and flat S irons in turn.</summary>
            private void Ties()
            {
                if (!_hall || _r.height < 5f) return;
                int n = Mathf.Max(1, Mathf.RoundToInt(_w.Length / 4.4f));
                for (int k = 0; k < n; k++)
                {
                    bool iron = ((k + _line) & 1) != 0;
                    float x = _w.Length * (k + 0.5f) / n, rad = iron ? 0.13f : 0.18f, up = iron ? 0.32f : 0.18f;
                    // clear of the string course below and the cornice above
                    float y = Mathf.Max(_w.Height * 0.7f, 4.07f + up);
                    if (y + up > _lo - 0.05f) continue;
                    if (x < _r.xMin + rad || x > _r.xMax - rad || !_w.Free(Rect.MinMaxRect(x - rad, y - up, x + rad, y + up), 0.4f) || !Free(_map, _w, x - rad, y - up, F + 0.01f, x + rad, y + up, F + 0.15f)) continue;
                    s.Begin(DetailMat.Rust, indoor: false);
                    _w.Fix(s, Rect.MinMaxRect(x - rad, y - up, x + rad, y + up));
                    if (iron)
                    {
                        SIron(x, y);
                        DetailKit.Bolt(s, new Vector3(x, y, F + 0.028f), Out, 0.045f, true, 0.035f);
                    }
                    else
                    {
                        DetailKit.Lathe(s, new Vector3(x, y, F), Out, new[] { new Vector2(rad, 0f), new Vector2(rad, 0.012f), new Vector2(rad - 0.016f, 0.018f), new Vector2(0.06f, 0.018f), new Vector2(0.052f, 0.031f), new Vector2(0f, 0.033f) }, 24);
                        for (int q = 0; q < 8; q++)
                        {
                            float turn = q * 45f + 22.5f;
                            var d = new Vector3(Mathf.Cos(turn * Mathf.Deg2Rad), Mathf.Sin(turn * Mathf.Deg2Rad), 0f);
                            for (int l = 0; l < s.Levels; l++)
                                if (s.Level(l) && s.Error(l) < 0.012f) DetailKit.One(s, l, new Vector3(x, y, F + 0.025f) + d * 0.108f, new Vector3(0.105f, 0.022f, 0.02f), Quaternion.AngleAxis(turn, Out), DetailKit.Faces.Back);
                        }
                        DetailKit.Bolt(s, new Vector3(x, y, F + 0.033f), Out, 0.036f, false, 0.045f);
                    }
                    s.End();
                }
            }

            /// <summary>A flat bar bent to an S, 62 cm high, stood off the wall by its nut.</summary>
            private void SIron(float x, float y)
            {
                // +x is to the left of someone facing the wall
                Vector2[] half = { new Vector2(-0.105f, 0.205f), new Vector2(-0.09f, 0.265f), new Vector2(-0.035f, 0.305f), new Vector2(0.04f, 0.3f), new Vector2(0.09f, 0.245f), new Vector2(0.092f, 0.165f), new Vector2(0.055f, 0.085f) };
                var p = new Vector2[half.Length * 2 + 1];
                for (int i = 0; i < half.Length; i++) { p[i] = half[i]; p[p.Length - 1 - i] = -half[i]; }
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l) || s.Error(l) > 0.04f) continue;
                    int step = s.Error(l) < 0.002f ? 1 : s.Error(l) < 0.008f ? 2 : s.Error(l) < 0.02f ? 3 : 5;
                    // the way of the bar through the points that are kept, with its two edges
                    var at = new List<Vector2>();
                    for (int i = 0; i < p.Length - 1; i += step) at.Add(p[i]);
                    at.Add(p[p.Length - 1]);
                    var side = new Vector2[at.Count];
                    for (int i = 0; i < at.Count; i++)
                    {
                        Vector2 d = (at[Mathf.Min(i + 1, at.Count - 1)] - at[Mathf.Max(i - 1, 0)]).normalized;
                        side[i] = new Vector2(-d.y, d.x) * 0.028f;
                    }
                    Vector3 P(int i, int e, float z) { Vector2 q = at[i] + side[i] * e; return new Vector3(x + q.x, y + q.y, F + z); }
                    for (int i = 0; i + 1 < at.Count; i++)
                    {
                        Face(P(i, -1, 0.028f), P(i + 1, -1, 0.028f), P(i + 1, 1, 0.028f), P(i, 1, 0.028f), Out);
                        if (s.Error(l) > 0.02f) continue;
                        for (int e = -1; e <= 1; e += 2)
                        {
                            Vector2 o = (side[i] + side[i + 1]) * e;
                            Face(P(i, e, 0.012f), P(i + 1, e, 0.012f), P(i + 1, e, 0.028f), P(i, e, 0.028f), new Vector3(o.x, o.y, 0f));
                        }
                    }
                    if (s.Error(l) > 0.02f) continue;
                    foreach (int i in new[] { 0, at.Count - 1 })
                    {
                        Vector2 d = i == 0 ? at[0] - at[1] : at[i] - at[i - 1];
                        Face(P(i, -1, 0.012f), P(i, 1, 0.012f), P(i, 1, 0.028f), P(i, -1, 0.028f), new Vector3(d.x, d.y, 0f));
                    }
                }
            }

            /// <summary>Places on the outside of a rendered side where the render has come off, one to three, the same for all its parts.</summary>
            private List<Rect> PlaceSpalls()
            {
                var l = new List<Rect>();
                var r = new DetailRng(_line, 77);
                float L = _w.Length, H = _w.Height;
                if (L < 2.2f) return l;
                int n = L < 6f ? r.Int(1, 3) : r.Int(2, 4);
                for (int i = 0; i < n * 6 && l.Count < n; i++)
                {
                    float w = r.Range(0.85f, 1.7f), h = r.Range(0.4f, 0.85f);
                    float x = r.Range(0.36f + w * 0.5f, L - 0.36f - w * 0.5f);
                    // most of it where the splash and the knocks are
                    float y = r.Chance(0.65f) ? r.Range(0.55f + h * 0.5f, 1.7f) : r.Range(1.7f, Mathf.Max(1.8f, H - 0.55f - h * 0.5f));
                    var area = Rect.MinMaxRect(x - w * 0.5f, y - h * 0.5f, x + w * 0.5f, y + h * 0.5f);
                    if (area.yMax > _lo - 0.1f || area.xMin < 0.36f || area.xMax > L - 0.36f || !_w.Free(area, 0.22f)) continue;
                    if (_hall && area.yMin < 4.15f && area.yMax > 3.7f) continue;
                    bool over = false;
                    foreach (var o in l) over |= o.Overlaps(Rect.MinMaxRect(area.xMin - 0.5f, area.yMin - 0.3f, area.xMax + 0.5f, area.yMax + 0.3f));
                    foreach (float p in _pipes) over |= p > area.xMin - 0.25f && p < area.xMax + 0.25f;
                    if (over || !Free(_map, _w, area.xMin - 0.1f, area.yMin - 0.1f, F + 0.005f, area.xMax + 0.1f, area.yMax + 0.1f, F + 0.08f)) continue;
                    l.Add(area);
                }
                return l;
            }

            /// <summary>Render fallen off: real courses of brick show, inside the ragged rim of what still holds.</summary>
            private void Spalls(List<Rect> spalls)
            {
                Vector3 o = _w.ToWorld.GetColumn(3), d = _w.ToWorld.GetColumn(0);
                float along = Vector3.Dot(o, d);
                foreach (var area in spalls)
                {
                    Vector2 mid = area.center;
                    if (mid.x < _r.xMin || mid.x >= _r.xMax || mid.y < _r.yMin || mid.y >= _r.yMax) continue;
                    int seed = DetailRng.Hash(_line, Mathf.RoundToInt(area.xMin * 20f));
                    var r = new DetailRng(seed);
                    float y0 = area.yMin + ToJoint(_w, area.yMin, 0.08f);
                    int rows = Mathf.FloorToInt((area.yMax - y0) / 0.08f);
                    if (rows < 3) continue;
                    // where each row of bricks begins and ends: the outline of the hole
                    var from = new float[rows]; var to = new float[rows];
                    // the widest row lies anywhere, and each side wanders on its own
                    float lean = r.Bell() * 0.35f, peak = r.Range(0.18f, 0.82f), left = r.Range(0.4f, 1f), right = r.Range(0.4f, 1f);
                    for (int j = 0; j < rows; j++)
                    {
                        float t = (j + 0.5f) / rows, u = t < peak ? 0.5f * t / peak : 0.5f + 0.5f * (t - peak) / (1f - peak);
                        float wide = area.width * 0.5f * (0.52f + 0.48f * Mathf.Sqrt(Mathf.Sin(u * Mathf.PI)));
                        left = Mathf.Clamp(left + r.Bell() * 0.4f, 0.35f, 1.15f); right = Mathf.Clamp(right + r.Bell() * 0.4f, 0.35f, 1.15f);
                        float c = mid.x + lean * (t - 0.5f) * area.width * 0.5f;
                        from[j] = Mathf.Clamp(c - wide * left, area.xMin, mid.x - 0.07f); to[j] = Mathf.Clamp(c + wide * right, mid.x + 0.07f, area.xMax);
                        // no step between two courses longer than a brick half, or the rim folds over itself
                        if (j > 0) { from[j] = Mathf.Clamp(from[j], from[j - 1] - 0.08f, from[j - 1] + 0.08f); to[j] = Mathf.Clamp(to[j], to[j - 1] - 0.08f, to[j - 1] + 0.08f); }
                    }
                    // no single course may stick out: it reads as the point of an arrow
                    for (int j = 1; j < rows - 1; j++)
                    {
                        float low = Mathf.Min(from[j - 1], from[j + 1]), high = Mathf.Max(to[j - 1], to[j + 1]);
                        if (from[j] < low) from[j] = low;
                        if (to[j] > high) to[j] = high;
                    }
                    float top = y0 + rows * 0.08f;
                    // the edge that is left of the render
                    var inner = new List<Vector2>();
                    int across = Mathf.Max(2, Mathf.RoundToInt((to[0] - from[0]) / 0.16f));
                    for (int i = 0; i <= across; i++) inner.Add(new Vector2(Mathf.Lerp(from[0], to[0], i / (float)across), y0 - r.Range(0f, 0.035f)));
                    for (int j = 0; j < rows; j++) inner.Add(new Vector2(to[j] + r.Range(-0.012f, 0.03f), y0 + j * 0.08f + r.Range(0.02f, 0.06f)));
                    across = Mathf.Max(2, Mathf.RoundToInt((to[rows - 1] - from[rows - 1]) / 0.16f));
                    for (int i = across; i >= 0; i--) inner.Add(new Vector2(Mathf.Lerp(from[rows - 1], to[rows - 1], i / (float)across), top + r.Range(-0.008f, 0.032f)));
                    for (int j = rows - 1; j >= 0; j--) inner.Add(new Vector2(from[j] - r.Range(-0.012f, 0.03f), y0 + j * 0.08f + r.Range(0.02f, 0.06f)));
                    int n = inner.Count;
                    var outer = new Vector2[n];
                    float band = 0.07f;
                    for (int i = 0; i < n; i++)
                    {
                        // out from the edge itself (the outline runs counter-clockwise)
                        Vector2 e0 = (inner[i] - inner[(i + n - 1) % n]).normalized, e1 = (inner[(i + 1) % n] - inner[i]).normalized;
                        var away = new Vector2(e0.y + e1.y, -e0.x - e1.x);
                        band = Mathf.Clamp(band + r.Bell() * 0.05f, 0.04f, 0.11f);
                        outer[i] = inner[i] + away.normalized * band;
                    }

                    s.Begin(DetailMat.Rust, endsAt: 45f, indoor: false);
                    _w.Fix(s, area);
                    // the mortar bed behind them: joints and lost bricks must not show the paint of the face
                    s.Mat(DetailMat.Concrete);
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (!s.Level(l) || s.Error(l) > 0.008f) continue;
                        for (int j = 0; j < rows; j++)
                        {
                            // each row tapers to its neighbours, as the edge of the render runs
                            float a = y0 + j * 0.08f, c = a + 0.08f;
                            int down = Mathf.Max(0, j - 1), up = Mathf.Min(rows - 1, j + 1);
                            s.Quad(new Vector3((from[j] + from[down]) * 0.5f, a, F + 0.0015f), new Vector3((to[j] + to[down]) * 0.5f, a, F + 0.0015f),
                                new Vector3((to[j] + to[up]) * 0.5f, c, F + 0.0015f), new Vector3((from[j] + from[up]) * 0.5f, c, F + 0.0015f), Out);
                        }
                    }
                    s.Mat(DetailMat.Rust);
                    var b = new DetailRng(seed, 5);
                    for (int j = 0; j < rows; j++)
                    {
                        float y = y0 + j * 0.08f;
                        int course = Mathf.RoundToInt((o.y + y) / 0.08f);
                        float shift = (course & 1) != 0 ? 0.12f : 0f;
                        for (int k = Mathf.FloorToInt((along + from[j] - shift) / 0.24f); k * 0.24f + shift - along < to[j]; k++)
                        {
                            float x0 = k * 0.24f + shift - along + 0.0055f, x1 = x0 + 0.229f;
                            x0 = Mathf.Max(x0, from[j] - 0.01f); x1 = Mathf.Min(x1, to[j] + 0.01f);
                            float proud = b.Range(0.005f, 0.009f), turn = b.Bell() * 1.5f;
                            bool gone = b.Chance(0.07f);
                            if (x1 - x0 < 0.06f || gone) continue;
                            for (int l = 0; l < s.Levels; l++)
                                if (s.Level(l) && s.Error(l) < 0.008f)
                                    DetailKit.One(s, l, new Vector3((x0 + x1) * 0.5f, y + 0.04f, F + proud - 0.008f), new Vector3(x1 - x0, 0.069f, 0.016f), Quaternion.AngleAxis(turn, Out),
                                        DetailKit.Faces.Back | (x1 - x0 > 0.2f ? DetailKit.Faces.Ends : DetailKit.Faces.None));
                        }
                    }
                    // from 18 m one flat patch with the same outline
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (!s.Level(l) || s.Error(l) < 0.008f || s.Error(l) > 0.04f) continue;
                        var flat = DetailKit.Simplify(inner.ToArray(), s.Error(l) * 1.5f, true);
                        var tri = DetailKit.Triangulate(flat);
                        for (int k = 0; k < tri.Count; k += 3)
                        {
                            Vector2 p = flat[tri[k]], q = flat[tri[k + 1]], u = flat[tri[k + 2]];
                            s.Tri(new Vector3(p.x, p.y, F + 0.006f), new Vector3(q.x, q.y, F + 0.006f), new Vector3(u.x, u.y, F + 0.006f), Out);
                        }
                    }
                    s.Mat(DetailMat.Host);
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (!s.Level(l) || s.Error(l) > 0.008f) continue;
                        for (int i = 0; i < n; i++)
                        {
                            int j = (i + 1) % n;
                            Vector3 A = At(inner[i], 0.02f), B = At(inner[j], 0.02f);
                            Vector2 e = inner[j] - inner[i];
                            // lit as the flat wall it belongs to: only the broken edge shows
                            Vector3 C = At(outer[j], 0.002f), D = At(outer[i], 0.002f);
                            s.Tri(A, B, C, Out); s.Tri(A, C, D, Out);
                            // the broken edge, seen into the hole
                            Face(A, B, At(inner[j], 0f), At(inner[i], 0f), new Vector3(-e.y, e.x, 0f));
                        }
                        Vector3 At(Vector2 q, float z) => new Vector3(q.x, q.y, F + z);
                    }
                    s.End();
                }
            }

            /// <summary>Render that stands off the inside of the wall in ragged plates. Outside the fallen render with its brickwork stands for it: thin
            /// plates there showed only as stray dark lines.</summary>
            private void Patches()
            {
                var r = new DetailRng(_h.Seed, 41);
                int n = Mathf.Clamp(Mathf.RoundToInt(_r.width * _r.height * 0.09f), 0, 6);
                for (int i = 0; i < n; i++)
                {
                    float w = r.Range(0.35f, 1.1f), h = r.Range(0.3f, 0.95f), x = r.Range(_r.xMin, _r.xMax), y = r.Range(_r.yMin, _r.yMax), thick = r.Range(0.016f, 0.022f);
                    int side = r.Chance(0.6f) ? 1 : -1, seed = r.Int(1, 1 << 20);
                    if (side > 0) continue;
                    var area = Rect.MinMaxRect(x - w * 0.5f, y - h * 0.5f, x + w * 0.5f, y + h * 0.5f);
                    if (area.xMin < _r.xMin || area.xMax > _r.xMax || area.yMin < Mathf.Max(_r.yMin, 0.55f) || area.yMax > Mathf.Min(_r.yMax, _lo - 0.05f) || !_w.Free(area, 0.22f)) continue;
                    if (!Free(_map, _w, area.xMin, area.yMin, -F - 0.08f, area.xMax, area.yMax, -F - 0.005f)) continue;
                    s.Begin(DetailMat.Host, endsAt: 34f, indoor: false);
                    _w.Fix(s, area);
                    DetailKit.Slab(s, Ragged(w, h, seed, 18), thick, new Vector3(x, y, -(F + thick * 0.5f - 0.002f)), Quaternion.AngleAxis(180f, Up), 0f, true);
                    s.End();
                }
            }
        }
    }
}
