using System;
using System.Collections.Generic;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// Concrete and steel that stands about: jersey barriers with end joints, lifting holes, foot slots and broken edges, blocks, the columns of the range with their
    /// cage in the open, the spawn baffles as cast panels, and steel posts with flanges, stiffeners and foot plates.
    /// </summary>
    internal sealed partial class DetailBarriers : DetailFamily
    {
        public override string Id => "barriers";
        public override int Budget => 91000;

        private enum What { None, Jersey, Block, Column, Post, Baffle }

        private static What Of(DetailHost h)
        {
            switch (h.Kind)
            {
                // The box has to be the barrier itself (0.76 x 1.09 x 2.37), not the barrier with its loose chunks: from that box nobody can tell
                // where the barrier stands in it.
                case HostKind.Barrier: return h.Thick < 0.9f && h.Height > 0.8f && h.Height < 1.3f && h.Length > 1.5f && h.Length < 3f ? What.Jersey : What.None;
                case HostKind.Block: return What.Block;
                case HostKind.Baffle: return h.Height > 2f && h.Thick > 0.4f ? What.Baffle : What.None;
                case HostKind.Column:
                    if (h.Name.StartsWith("DeckSupport", StringComparison.Ordinal)) return What.None;
                    return h.Size.x < 0.65f && h.Size.z < 0.65f && h.Height > 2f ? What.Post : What.None;
                case HostKind.Other: return h.Name.StartsWith("SM_ConcreteColumn", StringComparison.Ordinal) && Mathf.Abs(h.Size.x - h.Size.z) < 0.03f && h.Size.x < 0.6f ? What.Column : What.None;
                default: return What.None;
            }
        }

        public override bool Takes(DetailHost h, DetailMap map) => Of(h) != What.None;
        public override bool Replaces(DetailHost h) { var w = Of(h); return w != What.None && w != What.Baffle; }

        public override void Draw(DetailHost h, DetailMap map, DetailSink s)
        {
            switch (Of(h))
            {
                case What.Jersey: Jersey(h, map, s); break;
                case What.Block: Block(h, map, s); break;
                case What.Column: Column(h, map, s); break;
                case What.Post: Post(h, map, s); break;
                case What.Baffle: Baffle(h, s); break;
            }
        }

        // ------------------------------------------------------------------------------------------------ broken edges

        /// <summary>Where an edge has been knocked, by the place along it: many small chips and a few deep ones.</summary>
        private sealed class Chips
        {
            private readonly float _from, _step; private readonly float[] _deep;
            public Chips(int seed, float from, float to, float step, float small, float big, float often)
            {
                var r = new DetailRng(seed);
                int n = Mathf.Max(2, Mathf.CeilToInt((to - from) / step));
                _from = from; _step = (to - from) / n; _deep = new float[n + 1];
                for (int i = 0; i <= n; i++) _deep[i] = r.Chance(often) ? r.Range(0.35f, 1f) * big : r.Next() * small;
            }
            public float At(float u)
            {
                float t = (u - _from) / _step; int i = Mathf.Clamp(Mathf.FloorToInt(t), 0, _deep.Length - 2);
                return Mathf.Lerp(_deep[i], _deep[i + 1], Mathf.Clamp01(t - i));
            }
        }

        private readonly struct Crater
        {
            public readonly float U, Y, Ru, Ry, Deep; private readonly float _phase, _rim;
            public Crater(float u, float y, float ru, float ry, float deep, float phase = -1f, float rim = 2.6f) { U = u; Y = y; Ru = ru; Ry = ry; Deep = deep; _phase = phase; _rim = rim; }
            /// <summary>Steep rim, flat floor, ragged outline, as concrete breaks. With no phase the outline is even.</summary>
            public float At(float u, float y)
            {
                float a = (u - U) / Ru, b = (y - Y) / Ry, d = Mathf.Sqrt(a * a + b * b);
                if (d >= 1f) return 0f;
                if (_phase >= 0f) { float w = Mathf.Atan2(b, a); d /= 0.78f + 0.13f * Mathf.Sin(3f * w + _phase) + 0.09f * Mathf.Sin(5f * w + _phase * 2.3f); }
                return Deep * Mathf.Clamp01((1f - d) * _rim);
            }
        }

        /// <summary>A stone on the ground beside the thing, its middle so much of its size over the ground; none where the ground is lower or higher there (steps, edges of a deck).</summary>
        private static void Stone(DetailHost h, DetailMap map, DetailSink s, Vector3 at, float big, ref DetailRng r, float lift = 0.25f)
        {
            Vector3 w = h.World(s.At.MultiplyPoint3x4(at));
            float floor = map != null ? map.FloorAt(w + Vector3.up * 0.1f) : w.y;
            if (Mathf.Abs(floor - w.y) > 0.07f) return;
            for (int i = 0; i < 4 && map != null; i++)
                if (Mathf.Abs(map.FloorAt(w + new Vector3((i & 1) * 0.3f - 0.15f, 0.1f, (i >> 1) * 0.3f - 0.15f)) - floor) > 0.05f) return;
            at.y += floor - w.y + big * lift;
            DetailLoft.Stone(s, at, big, ref r);
        }

        // ------------------------------------------------------------------------------------------------ jersey barrier

        /// <summary>A line along the barrier: height over the foot and half width, as parts of the whole (the profile the old mesh has too).</summary>
        private readonly struct Row
        {
            public readonly float Y, W; public readonly Part Is;
            public Row(float y, float w, Part p) { Y = y; W = w; Is = p; }
        }
        private enum Part { Foot, FootTop, Slope, Bend, Side, Shoulder, Top, Hit, Break, Pour, PourTop }
        private static readonly Row[] s_jersey =
        {
            new Row(0f, 1f, Part.Foot), new Row(0.092f, 0.985f, Part.FootTop), new Row(0.20f, 0.79f, Part.Slope), new Row(0.31f, 0.60f, Part.Bend), new Row(0.355f, 0.553f, Part.Bend),
            new Row(0.60f, 0.484f, Part.Side), new Row(0.915f, 0.409f, Part.Side), new Row(0.972f, 0.396f, Part.Shoulder), new Row(1f, 0.345f, Part.Top)
        };
        private static float HalfWidth(float y)
        {
            for (int i = 0; i + 1 < s_jersey.Length; i++) if (y <= s_jersey[i + 1].Y) return Mathf.Lerp(s_jersey[i].W, s_jersey[i + 1].W, Mathf.InverseLerp(s_jersey[i].Y, s_jersey[i + 1].Y, y));
            return s_jersey[s_jersey.Length - 1].W;
        }

        /// <summary>Sharp bites out of an edge that is else straight: a few corners each, deepest first.</summary>
        private sealed class Nicks
        {
            public readonly List<Vector2[]> All = new List<Vector2[]>();       // x: place along the edge, y: depth
            public float At(float u)
            {
                float d = 0f;
                foreach (var n in All)
                    for (int i = 0; i + 1 < n.Length; i++)
                        if (u >= n[i].x && u <= n[i + 1].x) d = Mathf.Max(d, Mathf.Lerp(n[i].y, n[i + 1].y, (u - n[i].x) / Mathf.Max(1e-5f, n[i + 1].x - n[i].x)));
                return d;
            }
            public void Add(float u, float length, float depth) => All.Add(new[] { new Vector2(u, 0f), new Vector2(u + length * 0.3f, depth), new Vector2(u + length * 0.7f, depth * 0.6f), new Vector2(u + length, 0f) });
            /// <summary>A bite with an outline of its own: two or three corners at free places, one of them the full depth.</summary>
            public void Ragged(float u, float length, float depth, ref DetailRng r)
            {
                int inner = r.Int(2, 4), deepest = r.Int(0, inner);
                var p = new Vector2[inner + 2];
                p[0] = new Vector2(u, 0f); p[inner + 1] = new Vector2(u + length, 0f);
                for (int i = 0; i < inner; i++) p[i + 1] = new Vector2(u + length * (i + r.Range(0.25f, 0.85f)) / inner, depth * (i == deepest ? 1f : r.Range(0.25f, 0.8f)));
                All.Add(p);
            }
            /// <summary>The corners of the bites deeper than this.</summary>
            public void Corners(List<float> into, float over, bool ends = false)
            {
                foreach (var n in All)
                {
                    float deep = 0f; foreach (var p in n) deep = Mathf.Max(deep, p.y);
                    if (deep <= over) continue;
                    if (ends) { into.Add(n[0].x); into.Add(n[n.Length - 1].x); }
                    else foreach (var p in n) into.Add(p.x);
                }
            }
        }

        /// <summary>A blind hole in a long face, round seen from the front: lifting hole or air bubble.</summary>
        private readonly struct Bore
        {
            public readonly float U, Y, Radius, Back, Deep; public readonly int Sides;
            public Bore(float u, float y, float radius, float back, float deep, int sides) { U = u; Y = y; Radius = radius; Back = back; Deep = deep; Sides = sides; }
        }

        private static void Jersey(DetailHost h, DetailMap map, DetailSink s)
        {
            var r = new DetailRng(h.Seed);
            // a few millimetres outside the old mesh, which stays as the shadow
            float L = h.Length * 0.5f, H = h.Height + 0.006f, W = h.Thick * 0.5f + 0.006f;
            s.At = h.WallSpace * DetailSink.Matrix(new Vector3(L, 0f, 0f), Quaternion.identity);
            const float half = 0.15f, chamfer = 0.028f, key = 0.065f, recess = 0.045f;
            float slot = Mathf.Min(0.62f, L - 0.36f), hook = Mathf.Min(0.54f, L - 0.36f), eye = Mathf.Min(0.60f, L - 0.30f), slim = Mathf.Min(1f, W / 0.39f);

            // damage: a bite out of the top, craters high on the sides, sharp nicks in the edges, broken corners
            var bite = new Nicks();
            // the first draw, as before this round: the bitten barriers are the only ones that carry steel
            bool bitten = r.Chance(0.45f);
            float biteU = 0f, biteHalf = r.Range(0.16f, 0.34f), biteDeep = r.Range(0.045f, 0.08f);
            if (bitten)
            {
                biteU = r.Range(-1f, 1f) * (L - biteHalf - 0.22f);
                bite.All.Add(new[] { new Vector2(biteU - biteHalf, 0f), new Vector2(biteU - biteHalf * 0.72f, biteDeep * r.Range(0.55f, 0.8f)), new Vector2(biteU - biteHalf * 0.2f, biteDeep),
                    new Vector2(biteU + biteHalf * 0.15f, biteDeep * r.Range(0.5f, 0.7f)), new Vector2(biteU + biteHalf * 0.62f, biteDeep * r.Range(0.7f, 0.9f)), new Vector2(biteU + biteHalf, 0f) });
            }
            var topNicks = new[] { new Nicks(), new Nicks() }; var footNicks = new[] { new Nicks(), new Nicks() };
            for (int g = 0; g < 2; g++)
            {
                int n = r.Int(0, 3);
                for (int i = 0; i < n; i++)
                {
                    float len = r.Range(0.04f, 0.25f), u = r.Range(-L + 0.2f, L - 0.2f - len);
                    float deep = r.Chance(0.2f) ? r.Range(0.022f, 0.045f) : r.Range(0.008f, 0.02f);
                    topNicks[g].Ragged(u, len, deep * slim, ref r);
                }
                n = r.Int(1, 4);
                for (int i = 0; i < n; i++)
                {
                    float len = r.Range(0.06f, 0.2f), u = r.Range(-L + 0.25f, L - 0.25f - len), deep = r.Range(0.01f, 0.02f);
                    if (Mathf.Abs(u + len * 0.5f - slot) > half + len * 0.5f && Mathf.Abs(u + len * 0.5f + slot) > half + len * 0.5f) footNicks[g].Add(u, len, deep);
                }
            }
            var crater = new[] { new List<Crater>(), new List<Crater>() };
            for (int g = 0; g < 2; g++)
                if (r.Chance(0.55f))
                {
                    float u = r.Range(-0.8f, 0.8f) * L, ry = r.Range(0.06f, 0.10f), y = r.Range(0.69f, 0.82f) * H;
                    crater[g].Add(new Crater(u, y, r.Range(0.08f, 0.17f), ry, r.Range(0.016f, 0.032f), r.Range(0f, 6.28f), 4f));
                }
            // corners knocked off: x how far along, y how far up or down; [side, end, lower or upper]
            var broke = new Vector2[2, 2, 2];
            for (int g = 0; g < 2; g++)
                for (int end = 0; end < 2; end++)
                {
                    if (r.Chance(0.3f)) broke[g, end, 1] = new Vector2(r.Range(0.07f, 0.2f), r.Range(0.08f, 0.24f));
                    if (r.Chance(0.2f)) broke[g, end, 0] = new Vector2(r.Range(0.04f, 0.11f), r.Range(0.12f, 0.18f));
                }
            float pour = 0.70f * H + r.Range(-0.04f, 0.04f);

            var row = new Row[2][];
            for (int g = 0; g < 2; g++)
            {
                var l = new List<Row>(s_jersey);
                void Add(float y, Part p)
                {
                    foreach (var o in l) if (Mathf.Abs(o.Y * H - y) < 0.008f) return;
                    l.Add(new Row(y / H, HalfWidth(y / H), p));
                }
                for (int end = 0; end < 2; end++)
                {
                    if (broke[g, end, 0].y > 0f) Add(broke[g, end, 0].y, Part.Break);
                    if (broke[g, end, 1].y > 0f) Add(H - broke[g, end, 1].y, Part.Break);
                }
                foreach (var c in crater[g]) for (int i = -2; i < 3; i++) Add(c.Y + c.Ry * i * 0.5f, Part.Hit);
                Add(pour, Part.Pour); Add(pour + 0.014f, Part.PourTop);
                l.Sort((p, q) => p.Y.CompareTo(q.Y));
                row[g] = l.ToArray();
            }

            // blind holes: two lifting holes in each face, a few air bubbles
            var bores = new[] { new List<Bore>(), new List<Bore>() };
            for (int g = 0; g < 2; g++)
            {
                for (int i = -1; i < 2; i += 2) bores[g].Add(new Bore(i * (eye + r.Range(-0.03f, 0.03f)), 0.515f * H, 0.052f, 0.043f, 0.055f, 6));
                for (int i = 0; i < 2; i++)
                {
                    float u = r.Range(-1f, 1f) * (L - 0.28f), y = r.Chance(0.3f) ? r.Range(0.40f, 0.55f) * H : r.Range(0.62f, 0.89f) * H, size = r.Range(0.010f, 0.017f);
                    bool free = true;
                    foreach (var o in bores[g]) free &= Mathf.Abs(o.U - u) > o.Radius + size + 0.04f;
                    if (free) bores[g].Add(new Bore(u, y, size, size * 0.6f, 0.012f, 5));
                }
                bores[g].RemoveAll(b => { foreach (var c in crater[g]) if (Mathf.Abs(c.U - b.U) < c.Ru + b.Radius + 0.03f && Mathf.Abs(c.Y - b.Y) < c.Ry + b.Radius + 0.03f) return true; return b.Y > 0.82f * H && bite.At(b.U) + bite.At(b.U - 0.04f) + bite.At(b.U + 0.04f) > 0f; });
            }

            float sharp = 1f;                                                                                         // the small bites: near only
            float Cut(int g, int end, float y)
            {
                float cut = 0f;
                Vector2 low = broke[g, end, 0], high = broke[g, end, 1];
                if (low.y > 0f) cut = low.x * Mathf.Max(0f, 1f - y / low.y);
                if (high.y > 0f) cut = Mathf.Max(cut, high.x * Mathf.Max(0f, 1f - (H - y) / high.y));
                // a broken face is not a clean plane
                if (cut > 0.004f) cut += 0.012f * ((DetailRng.Hash(h.Seed, 70 + g * 2 + end + (int)(y * 997f) * 4) & 255) / 255f - 0.5f);
                return Mathf.Max(0f, cut);
            }
            Vector3 Point(int g, int j, float u)
            {
                var o = row[g][j]; float side = g * 2 - 1, y = o.Y * H, w = o.W * W;
                float into = 0f, down = 0f;
                if (o.Is == Part.Top) { float c = topNicks[g].At(u) * sharp; into = c * 1.1f; down = c * 0.25f; }
                else if (o.Is == Part.Shoulder) { float c = topNicks[g].At(u) * sharp; into = c * 0.35f; down = c; }
                else if (o.Is == Part.Foot) into = footNicks[g].At(u) * sharp * 0.6f;
                else if (o.Is == Part.FootTop) into = footNicks[g].At(u) * sharp;
                else into = o.Is == Part.Pour ? 0.004f : 0f;
                foreach (var c in crater[g]) into += c.At(u, y);
                float b = bite.At(u);
                if (b > 0f && y > H - b * 2.4f) down = Mathf.Max(down, Mathf.Min(b + 0.25f * down, y - (H - b * 2.4f)) * (o.Is == Part.Top ? 1f : 0.9f));
                return new Vector3(u, y - down, side * Mathf.Max(0.02f, w - into));
            }

            s.Begin(DetailMat.Concrete);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l), thin = Mathf.Max(0.0025f, e * 0.6f);
                bool slots = e < 0.03f, fine = e < 0.009f, finest = e < 0.003f;
                // the joint recesses and the lifting holes stay to 36 m: at 18 m both are still several pixels wide
                bool shapes = e < 0.02f;
                sharp = fine ? 1f : 0f;

                // the rows of this level
                var used = new List<int>[2];
                for (int g = 0; g < 2; g++)
                {
                    used[g] = new List<int>();
                    for (int j = 0; j < row[g].Length; j++)
                    {
                        var kind = row[g][j].Is;
                        if (e > 0.03f && kind != Part.Foot && kind != Part.Bend && kind != Part.Top) continue;              // the outline only
                        if (kind == Part.Hit && e > 0.006f || kind == Part.Side && row[g][j].Y < 0.7f && (e > 0.006f || crater[g].Count == 0)) continue;
                        if (j > 0 && kind == Part.Bend && row[g][j - 1].Is == Part.Slope && e > 0.009f && e <= 0.03f) continue;    // the bend is one edge from 18 m
                        if ((kind == Part.Side || kind == Part.Break) && e > 0.02f || (kind == Part.Pour || kind == Part.PourTop) && !fine) continue;
                        used[g].Add(j);
                    }
                }
                // places along a side where a line gets a point: for all lines, and for single ones
                var hold = new List<float>[2][];
                var cuts = new List<(Bore bore, int low, int high)>[2];
                for (int g = 0; g < 2; g++)
                {
                    var all = new List<float>();
                    if (fine) foreach (var c in crater[g]) for (int i = -2; i < 3; i++) all.Add(c.U + c.Ru * (i == -1 || i == 1 ? 0.3f : 0.5f) * i);
                    if (e < 0.02f) bite.Corners(all, 0f);
                    hold[g] = new List<float>[row[g].Length];
                    foreach (int j in used[g])
                    {
                        var kind = row[g][j].Is;
                        var p = hold[g][j] = new List<float>(all);
                        if (fine && (kind == Part.Top || kind == Part.Shoulder)) topNicks[g].Corners(p, 0f);
                        if (fine && (kind == Part.Foot || kind == Part.FootTop)) footNicks[g].Corners(p, 0f);
                        // the next line has the two ends of each bite, so that its slanted triangles stay short
                        if (fine && kind == Part.Slope) footNicks[g].Corners(p, 0f, true);
                        if (fine && kind == Part.Side && row[g][j].Y > 0.9f) topNicks[g].Corners(p, 0f, true);
                    }
                    // each hole goes into the band of two rows that holds it whole
                    cuts[g] = new List<(Bore, int, int)>();
                    foreach (var b in bores[g])
                    {
                        if (!shapes || b.Radius < 0.03f && !finest) continue;
                        for (int k = 0; k + 1 < used[g].Count; k++)
                        {
                            int low = used[g][k], high = used[g][k + 1];
                            if (row[g][low].Y * H > b.Y - b.Radius - 0.004f || row[g][high].Y * H < b.Y + b.Radius + 0.004f) continue;
                            cuts[g].Add((b, low, high));
                            float wide = b.Radius + 0.012f;
                            // no other point may crowd the two the hole needs
                            foreach (int j in new[] { low, high })
                            {
                                hold[g][j].RemoveAll(x => Mathf.Abs(Mathf.Abs(x - b.U) - wide) < 0.006f);
                                hold[g][j].Add(b.U - wide); hold[g][j].Add(b.U + wide);
                            }
                        }
                    }
                    foreach (int j in used[g]) hold[g][j].Sort();
                }

                Vector3[] Run(Func<float, Vector3> at, List<float> stops, float from, float to)
                {
                    var all = new List<Vector3>();
                    float x0 = from;
                    for (int k = 0; k <= stops.Count; k++)
                    {
                        float x1 = k < stops.Count ? stops[k] : to;
                        if (k < stops.Count && (x1 < x0 + 0.004f || x1 > to - 0.004f)) continue;
                        int n = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / 0.0375f));
                        var p = new Vector3[n + 1];
                        for (int i = 0; i <= n; i++) p[i] = at(Mathf.Lerp(x0, x1, i / (float)n));
                        p = DetailLoft.Thin(p, thin);
                        for (int i = all.Count == 0 ? 0 : 1; i < p.Length; i++) all.Add(p[i]);
                        x0 = x1;
                    }
                    return all.ToArray();
                }
                Vector3[] Line(int g, int j, float from, float to) => e > 0.03f ? new[] { Point(g, j, from), Point(g, j, to) } : Run(u => Point(g, j, u), hold[g][j], from, to);
                Vector3[] Sub(Vector3[] line, float from, float to)
                {
                    var p = new List<Vector3>();
                    foreach (var v in line) if (v.x > from - 0.001f && v.x < to + 0.001f) p.Add(v);
                    return p.ToArray();
                }

                var a = new Vector3[2][][];
                for (int g = 0; g < 2; g++)
                {
                    float side = g * 2 - 1;
                    int last = -1;
                    a[g] = new Vector3[row[g].Length][];
                    foreach (int j in used[g])
                    {
                        float y = row[g][j].Y * H, from = -L + Cut(g, 0, y), to = L - Cut(g, 1, y);
                        var kind = row[g][j].Is;
                        Vector3 dir = new Vector3(0f, y < 0.4f * H ? 0.6f : 0.12f, side);
                        if (kind == Part.Foot && slots) continue;
                        if (kind == Part.FootTop && slots)
                        {
                            // foot between the slots: the upper line is put together from its parts, so nothing opens at their corners
                            var whole = new List<Vector3>();
                            int foot = 0;
                            float x = from, low = -L + Cut(g, 0, 0f), high = L - Cut(g, 1, 0f);
                            for (int k = 0; k < 5; k++)
                            {
                                bool open = (k & 1) == 1;
                                float to2 = k == 4 ? to : k == 0 ? -slot - half : k == 1 ? -slot + half : k == 2 ? slot - half : slot + half;
                                Vector3[] top;
                                if (!open) top = Line(g, j, x, to2);
                                else if (fine) top = new[] { Point(g, j, x), Point(g, j, x + chamfer), Point(g, j, to2 - chamfer), Point(g, j, to2) };
                                else top = new[] { Point(g, j, x), Point(g, j, to2) };
                                for (int i = k == 0 ? 0 : 1; i < top.Length; i++) whole.Add(top[i]);
                                if (!open) DetailLoft.Strip(s, Line(g, foot, k == 0 ? low : x, k == 4 ? high : to2), top, 0, new Vector3(0f, 0f, side), false);
                                else
                                {
                                    float tall = row[g][j].Y * H, up = fine ? 1f - chamfer / tall : 1f;
                                    Vector3 Face(int gg, float u, float t) => Vector3.Lerp(Point(gg, 0, u), Point(gg, 1, u), t);
                                    // the cut corners of the mouth
                                    if (fine)
                                    {
                                        s.Tri(Face(g, x, up), top[0], top[1], new Vector3(0f, 0f, side));
                                        s.Tri(Face(g, to2, up), top[3], top[2], new Vector3(0f, 0f, side));
                                    }
                                    // the way through, drawn with one side
                                    if (g == 0)
                                    {
                                        void Through(float u0, float t0, float u1, float t1, Vector3 n) => s.Quad(Face(0, u0, t0), Face(1, u0, t0), Face(1, u1, t1), Face(0, u1, t1), n);
                                        float c = fine ? chamfer : 0f;
                                        Through(x, 0f, x, up, Vector3.right); Through(to2, 0f, to2, up, Vector3.left);
                                        if (fine) { Through(x, up, x + c, 1f, new Vector3(1f, -1f, 0f)); Through(to2, up, to2 - c, 1f, new Vector3(-1f, -1f, 0f)); }
                                        Through(x + c, 1f, to2 - c, 1f, Vector3.down);
                                    }
                                }
                                x = to2;
                            }
                            a[g][j] = whole.ToArray(); last = j;
                            continue;
                        }
                        var drawn = Line(g, j, from, to);
                        // over a hole both lines of its band are straight, also under a bite: the face round the hole has only the two end points
                        foreach (var c in cuts[g])
                            if (c.low == j || c.high == j) drawn = Array.FindAll(drawn, p => Mathf.Abs(p.x - c.bore.U) > c.bore.Radius + 0.0115f);
                        a[g][j] = drawn;
                        if (last >= 0)
                        {
                            var lower = a[g][last]; var upper = a[g][j];
                            var here = cuts[g].FindAll(c => c.low == last && c.high == j);
                            if (here.Count == 0) DetailLoft.Strip(s, lower, upper, 0, dir, false);
                            else
                            {
                                here.Sort((p, q) => p.bore.U.CompareTo(q.bore.U));
                                float x0 = -L - 1f;
                                for (int k = 0; k <= here.Count; k++)
                                {
                                    float x1 = k < here.Count ? here[k].bore.U - here[k].bore.Radius - 0.012f : L + 1f;
                                    DetailLoft.Strip(s, Sub(lower, x0, x1), Sub(upper, x0, x1), 0, dir, false);
                                    if (k == here.Count) break;
                                    var b = here[k].bore;
                                    x0 = b.U + b.Radius + 0.012f;
                                    Sunk(s, Point(g, last, x1), Point(g, last, x0), Point(g, j, x1), Point(g, j, x0), b, side, fine ? b.Sides : 4);
                                }
                            }
                        }
                        last = j;
                    }
                }

                // the end cap rings take the last point of every line
                bool End(int g, int j, int v, out Vector3 p)
                {
                    p = default;
                    if (row[g][j].Is == Part.Foot && slots) { p = Point(g, j, v == 0 ? -L + Cut(g, 0, 0f) : L - Cut(g, 1, 0f)); return true; }
                    var line = a[g][j];
                    if (line == null) return false;
                    p = v == 0 ? line[0] : line[line.Length - 1];
                    return true;
                }
                var tl = a[0][row[0].Length - 1]; var tr = a[1][row[1].Length - 1];
                if (!shapes)
                {
                    // far: no joint at the ends, no pockets
                    DetailLoft.Strip(s, tl, tr, 0, Vector3.up, false);
                    for (int v = 0; v < 2; v++)
                    {
                        var ring = new List<Vector3>();
                        for (int j = 0; j < row[0].Length; j++) if (End(0, j, v, out var p)) ring.Add(p);
                        for (int j = row[1].Length - 1; j >= 0; j--) if (End(1, j, v, out var p)) ring.Add(p);
                        DetailLoft.Cap(s, ring, v == 0 ? Vector3.left : Vector3.right);
                    }
                    continue;
                }

                // the top: two flanks and a middle band as wide as the joint channels, with the anchor pockets in it
                float Top(float u) => H - bite.At(u);
                var pockets = new List<float>();
                for (int i = -1; i < 2; i += 2) if (fine && (!bitten || Mathf.Abs(i * hook - biteU) > biteHalf + 0.09f)) pockets.Add(i * hook);
                var stops = new List<float> { -L + recess, L - recess };
                bite.Corners(stops, 0f);
                if (fine) { topNicks[0].Corners(stops, 0f, true); topNicks[1].Corners(stops, 0f, true); }
                foreach (float p in pockets) { stops.RemoveAll(x => Mathf.Abs(Mathf.Abs(x - p) - 0.075f) < 0.006f); stops.Add(p - 0.075f); stops.Add(p + 0.075f); }
                stops.Sort();
                var kl = new Vector3[2][];
                for (int g = 0; g < 2; g++) { float z = (g * 2 - 1) * key; kl[g] = Run(u => new Vector3(u, Top(u), z), stops, -L, L); }
                DetailLoft.Strip(s, tl, kl[0], 0, Vector3.up, false);
                DetailLoft.Strip(s, kl[1], tr, 0, Vector3.up, false);
                float at = -L + recess;
                for (int k = 0; k <= pockets.Count; k++)
                {
                    float to = k < pockets.Count ? pockets[k] - 0.075f : L - recess;
                    DetailLoft.Strip(s, Sub(kl[0], at, to), Sub(kl[1], at, to), 0, Vector3.up, false);
                    if (k == pockets.Count) break;
                    float p = pockets[k], u0 = p - 0.075f, u1 = p + 0.075f, y = H, y1 = H - 0.030f, z = 0.030f;
                    for (int g = -1; g < 2; g += 2) s.Quad(new Vector3(u0, y, g * key), new Vector3(u1, y, g * key), new Vector3(u1, y, g * z), new Vector3(u0, y, g * z), Vector3.up);
                    for (int g = -1; g < 2; g += 2) s.Quad(new Vector3(u0, y, g * z), new Vector3(u1, y, g * z), new Vector3(u1, y1, g * z), new Vector3(u0, y1, g * z), new Vector3(0f, 0f, -g));
                    s.Quad(new Vector3(u0, y, -z), new Vector3(u0, y, z), new Vector3(u0, y1, z), new Vector3(u0, y1, -z), Vector3.right);
                    s.Quad(new Vector3(u1, y, -z), new Vector3(u1, y, z), new Vector3(u1, y1, z), new Vector3(u1, y1, -z), Vector3.left);
                    s.Quad(new Vector3(u0, y1, -z), new Vector3(u1, y1, -z), new Vector3(u1, y1, z), new Vector3(u0, y1, z), Vector3.up);
                    at = u1;
                }
                // both ends alike: a channel from top to foot for the joint
                for (int v = 0; v < 2; v++)
                {
                    float o = v == 0 ? -1f : 1f, x0 = o * L, x1 = o * (L - recess);
                    Vector3 n = new Vector3(o, 0f, 0f);
                    for (int g = 0; g < 2; g++)
                    {
                        float w = (g * 2 - 1) * key;
                        var ring = new List<Vector3> { new Vector3(x0, 0f, w) };
                        for (int j = 0; j < row[g].Length; j++) if (End(g, j, v, out var p)) ring.Add(p);
                        ring.Add(new Vector3(x0, H, w));
                        DetailLoft.Cap(s, ring, n, false);
                        s.Quad(new Vector3(x0, 0f, w), new Vector3(x1, 0f, w), new Vector3(x1, H, w), new Vector3(x0, H, w), new Vector3(0f, 0f, -(g * 2 - 1)));
                    }
                    s.Quad(new Vector3(x1, 0f, -key), new Vector3(x1, 0f, key), new Vector3(x1, H, key), new Vector3(x1, H, -key), n);
                }
            }

            // stones that came off, under the damage
            float hurt = bitten ? biteU : r.Range(-0.7f, 0.7f) * L, face = r.Chance(0.5f) ? 1f : -1f;
            for (int g = 0; g < 2; g++) for (int end = 0; end < 2; end++) if (broke[g, end, 1].y > 0f) { hurt = (end * 2 - 1) * (L - 0.1f); face = g * 2 - 1; }
            for (int i = 0; i < 4; i++)
            {
                float big = Mathf.Lerp(0.035f, 0.12f, r.Next() * r.Next()), g = i < 3 ? face : -face;
                Stone(h, map, s, new Vector3(Mathf.Clamp(hurt + r.Range(-0.35f, 0.35f), -L, L), 0f, g * (W + 0.02f + big * 0.5f + 0.12f * r.Next() * r.Next())), big, ref r, 0.1f);
            }

            // steel, on the bitten ones only (a draw for each barrier with it): loops in the joint channels, handles in the anchor pockets, a pin on some, a bar in the bite
            if (!bitten) { s.End(); return; }
            s.Mat(DetailMat.Rust);
            bool pinned = r.Chance(0.3f);
            int pinEnd = r.Int(0, 2);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || s.Error(l) > 0.009f) continue;
                bool finest = s.Error(l) < 0.003f;
                int sides = finest ? 5 : 4;
                for (int v = 0; v < 2; v++)
                {
                    float o = v == 0 ? -1f : 1f, w0 = o * (L - recess);
                    for (int k = 0; k < 2; k++)
                    {
                        float y = (v == 0 ? 0.36f : 0.43f) * H + k * 0.37f * H;
                        Vector3 P(float outward, float z) => new Vector3(w0 + o * outward, y, z);
                        Bent(s, finest ? new[] { P(-0.01f, -0.043f), P(0.028f, -0.036f), P(0.036f, 0f), P(0.028f, 0.036f), P(-0.01f, 0.043f) } : new[] { P(-0.01f, -0.043f), P(0.033f, -0.03f), P(0.033f, 0.03f), P(-0.01f, 0.043f) }, 0.008f, sides);
                    }
                }
                if (finest && pinned)
                {
                    float o = pinEnd == 0 ? -1f : 1f, u = o * (L - recess + 0.021f);
                    Bent(s, new[] { new Vector3(u, 0.31f * H, 0f), new Vector3(u, 0.86f * H, 0f) }, 0.0125f, 6);
                    DetailKit.One(s, l, new Vector3(u, 0.86f * H + 0.004f, 0f), new Vector3(0.04f, 0.012f, 0.056f), Quaternion.identity, Faces.None);
                }
                if (finest)
                    for (int i = -1; i < 2; i += 2)
                    {
                        float u = i * hook;
                        if (Mathf.Abs(u - biteU) <= biteHalf + 0.09f) continue;
                        Bent(s, new[] { new Vector3(u - 0.05f, H - 0.031f, 0f), new Vector3(u - 0.034f, H - 0.010f, 0f), new Vector3(u + 0.034f, H - 0.010f, 0f), new Vector3(u + 0.05f, H - 0.031f, 0f) }, 0.006f, 4);
                    }
                {
                    // the bar runs straight where it was cast, so it shows where the bite is deeper than its cover
                    float deep = biteDeep * 0.55f;
                    Bent(s, new[] { new Vector3(biteU - biteHalf, H - deep - 0.004f, 0.018f), new Vector3(biteU - biteHalf * 0.2f, H - deep, 0.026f), new Vector3(biteU + biteHalf, H - deep - 0.006f, 0.022f) }, 0.008f, sides);
                }
            }
            s.End();
        }

        /// <summary>A hole in the flat part of a face between two points of a lower and of an upper line: the face round it, its wall and its floor.</summary>
        private static void Sunk(DetailSink s, Vector3 low0, Vector3 low1, Vector3 high0, Vector3 high1, Bore b, float side, int sides)
        {
            float t = Mathf.InverseLerp(low0.y, high0.y, b.Y);
            Vector3 c = Vector3.Lerp(Vector3.Lerp(low0, high0, t), Vector3.Lerp(low1, high1, t), 0.5f), up = (high0 - low0).normalized;
            Vector3 n = Vector3.Cross(Vector3.right, up).normalized * side;
            if (n.z * side < 0f) n = -n;
            Vector3 into = new Vector3(0f, 0f, -side * b.Deep);
            var rect = new[] { high1, high0, low0, low1 };       // by quarters of the turn
            var mouth = new Vector3[sides]; var back = new Vector3[sides]; var off = new Vector3[sides]; var quarter = new int[sides];
            for (int k = 0; k < sides; k++)
            {
                float w = (k + 0.5f) * Mathf.PI * 2f / sides;
                off[k] = Vector3.right * Mathf.Cos(w) + up * Mathf.Sin(w);
                mouth[k] = c + off[k] * b.Radius; back[k] = c + off[k] * b.Back + into;
                quarter[k] = (int)(w / (Mathf.PI * 0.5f)) & 3;
            }
            for (int k = 0; k < sides; k++)
            {
                int m = (k + 1) % sides;
                s.Tri(mouth[k], rect[quarter[k]], mouth[m], n);
                if (quarter[m] != quarter[k]) s.Tri(rect[quarter[k]], rect[quarter[m]], mouth[m], n);
                s.Quad(mouth[k], mouth[m], back[m], back[k], -(off[k] + off[m]) + n * 0.4f);
            }
            for (int k = 1; k + 1 < sides; k++) s.Tri(back[0], back[k], back[k + 1], n);
        }

        /// <summary>A round bar along a path for one level (the caller chooses the levels), open at both ends.</summary>
        private static void Bent(DetailSink s, Vector3[] path, float radius, int sides)
        {
            int[] before = null;
            Vector3 x = default;
            for (int i = 0; i < path.Length; i++)
            {
                Vector3 d = (path[Mathf.Min(i + 1, path.Length - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                if (i == 0) x = Vector3.Cross(Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right, d).normalized;
                else x = (x - d * Vector3.Dot(x, d)).normalized;
                Vector3 y = Vector3.Cross(d, x);
                var ring = new int[sides];
                for (int k = 0; k < sides; k++)
                {
                    float w = k * Mathf.PI * 2f / sides;
                    Vector3 n = x * Mathf.Cos(w) + y * Mathf.Sin(w);
                    ring[k] = s.V(path[i] + n * radius, n, new Vector2(k * radius, i * 0.05f));
                }
                if (before != null)
                    for (int k = 0; k < sides; k++) { int m = (k + 1) % sides; s.T(before[k], before[m], ring[m]); s.T(before[k], ring[m], ring[k]); }
                before = ring;
            }
        }
    }
}
