using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>Concrete roof of a house: a main beam under the slab and cross beams on it, bare bars where the slab broke or spalled, a drip
    /// edge of sheet, outlets, rainwater heads and downpipes.</summary>
    internal sealed partial class DetailRoofs
    {
        private static void House(DetailWork w)
        {
            var c = w.C;
            // the parts of the slab along the house, and the breach between them
            var parts = new List<Rect>(c.Roofs);
            parts.Sort((a, b) => a.xMin.CompareTo(b.xMin));
            var beams = new List<float>();
            for (int i = 0; i < parts.Count; i++)
            {
                bool lo = i > 0 && parts[i].xMin - parts[i - 1].xMax > 0.3f, hi = i + 1 < parts.Count && parts[i + 1].xMin - parts[i].xMax > 0.3f;
                float a = lo ? parts[i].xMin + 0.32f : -c.Hx, b = hi ? parts[i].xMax - 0.32f : c.Hx;
                int n = Mathf.Max(1, Mathf.RoundToInt((b - a) / 2.5f));
                for (int j = lo ? 0 : 1; j <= (hi ? n : n - 1); j++) beams.Add(Mathf.Lerp(a, b, j / (float)n));
                if (hi) Breach(w, parts[i].xMax, 1f, 0);
                if (lo) Breach(w, parts[i].xMin, -1f, 1);
            }
            float room = c.Under - c.Floor, deep = room > 3.6f ? 0.30f : 0.22f, main = room > 3.6f ? 0.42f : 0.30f;
            CrossBeams(w, beams, deep);
            MainBeam(w, beams, main);
            Spalls(w, beams);
            DripEdge(w);
            for (int k = -1; k <= 1; k += 2) RainHead(w, k);
        }

        /// <summary>Beams across the house, 20 cm wide, chipped at their lower edges; at some places the cover is off and the bars show.</summary>
        private static void CrossBeams(DetailWork w, List<float> xs, float deep)
        {
            var c = w.C; var s = w.S;
            int n = Mathf.Max(2, Mathf.RoundToInt(c.Hz * 2f / 3f));
            for (int i = 0; i < xs.Count; i++)
            {
                var rng = w.Rng(20 + i);
                int bare = rng.Int(0, n);
                for (int j = 0; j < n; j++)
                {
                    float z0 = Mathf.Lerp(-c.Hz - 0.02f, c.Hz + 0.02f, j / (float)n), z1 = Mathf.Lerp(-c.Hz - 0.02f, c.Hz + 0.02f, (j + 1f) / n), zm = (z0 + z1) * 0.5f, len = z1 - z0 + ((j & 1) == 0 ? 0.08f : 0f), more = (j & 1) == 0 ? 0.004f : 0f;
                    if (!w.Piece(DetailMat.Concrete, V(xs[i], c.Under, zm), 0.7f)) continue;
                    var skip = DetailKit.Faces.Top | (!Ends(w, xs[i], z0 - 0.4f) ? DetailKit.Faces.Back : 0) | (!Ends(w, xs[i], z1 + 0.4f) ? DetailKit.Faces.Front : 0);
                    DetailKit.ChippedBox(s, V(xs[i], c.Under - deep * 0.5f + 0.004f, zm), V(0.2f + more, deep + more, len), Quaternion.identity, 0.022f, c.Seed ^ (i * 31 + j), skip, 0.34f);
                    // haunch where it meets the slab
                    for (int e = -1; e <= 1; e += 2)
                        for (int l = 0; l < s.Levels; l++)
                            if (s.Level(l) && s.Error(l) < 0.03f) s.Quad(V(xs[i] + e * 0.07f, c.Under - 0.09f, z0), V(xs[i] + e * 0.16f, c.Under, z0), V(xs[i] + e * 0.16f, c.Under, z1), V(xs[i] + e * 0.07f, c.Under - 0.09f, z1), V(e, -1f, 0f));
                    s.End();
                    if (j == bare && rng.Chance(0.75f)) Bare(w, xs[i], c.Under - deep, Mathf.Lerp(z0, z1, rng.Range(0.35f, 0.65f)), rng);
                }
            }
        }
        /// <summary>True when the end of a beam can be seen: where the part next to it goes with the roof.</summary>
        private static bool Ends(DetailWork w, float x, float z) => Mathf.Abs(z) < w.C.Hz && DetailFalls.Hits(w.Map, w.C.World(V(x, w.C.Under, z)), 0.9f);

        /// <summary>Two bent bars and a few links that lie bare under a beam.</summary>
        private static void Bare(DetailWork w, float x, float y, float z, DetailRng rng)
        {
            float half = rng.Range(0.3f, 0.6f), hang = rng.Range(0.015f, 0.09f);
            if (!w.Piece(DetailMat.Rust, V(x, y, z), 0.6f, 40f)) return;
            for (int k = -1; k <= 1; k += 2)
                DetailKit.Tube(w.S, new[] { V(x + k * 0.06f, y + 0.02f, z - half), V(x + k * 0.062f, y - 0.004f, z - half * 0.6f), V(x + k * 0.066f, y - hang * (k > 0 ? 1f : 0.45f), z), V(x + k * 0.062f, y - 0.004f, z + half * 0.6f), V(x + k * 0.06f, y + 0.02f, z + half) }, 0.008f, 0f, false, 6);
            int n = 3 + rng.Int(0, 3);
            for (int i = 0; i < n; i++)
            {
                float t = z + half * 0.8f * ((i + 0.5f) / n * 2f - 1f) + rng.Range(-0.03f, 0.03f), lean = rng.Range(-0.03f, 0.03f);
                DetailKit.Tube(w.S, new[] { V(x - 0.104f, y + 0.12f, t), V(x - 0.104f, y - 0.006f, t + lean), V(x + 0.104f, y - 0.006f, t + lean), V(x + 0.104f, y + 0.12f, t) }, 0.004f, 0.02f, false, 6);
            }
            w.S.End();
        }

        /// <summary>The deeper beam along the house; in the breach it is broken and its bars hang out.</summary>
        private static void MainBeam(DetailWork w, List<float> xs, float deep)
        {
            var c = w.C; var s = w.S;
            var at = new List<float> { -c.Hx - 0.02f }; at.AddRange(xs); at.Add(c.Hx + 0.02f);
            float y = c.Under - deep * 0.5f + 0.006f;
            for (int i = 0; i + 1 < at.Count; i++)
            {
                float a = at[i], b = at[i + 1], xm = (a + b) * 0.5f;
                if (c.Roofed(xm, 0f))
                {
                    if (!w.Piece(DetailMat.Concrete, V(xm, y, 0f), 0.7f)) continue;
                    // every second one a little larger and longer, so the joints are closed
                    DetailKit.ChippedBox(s, V(xm, y, 0f), V(b - a + ((i & 1) == 0 ? 0.08f : 0f), deep + ((i & 1) == 0 ? 0.004f : 0f), (i & 1) == 0 ? 0.264f : 0.26f), Quaternion.identity, 0.026f, c.Seed ^ (900 + i), DetailKit.Faces.Top | DetailKit.Faces.Ends, 0.34f);
                    s.End();
                    continue;
                }
                for (int k = 0; k < 2; k++)
                {
                    var rng = w.Rng(60 + i * 2 + k);
                    float way = k == 0 ? 1f : -1f, from = k == 0 ? a : b, len = rng.Range(0.42f, 0.75f), end = from + way * len;
                    if (!w.Piece(DetailMat.Concrete, V(from + way * len * 0.5f, y, 0f), 0.5f)) continue;
                    // two broken lumps, the outer one smaller: no clean cut
                    DetailKit.ChippedBox(s, V(from + way * (len * 0.35f - 0.06f), y - 0.001f, 0f), V(len * 0.7f + 0.12f, deep, 0.262f), Quaternion.identity, 0.06f, c.Seed ^ (950 + i * 2 + k), DetailKit.Faces.None, 0.11f);
                    DetailKit.ChippedBox(s, V(from + way * len * 0.62f, y + deep * 0.12f, rng.Range(-0.02f, 0.02f)), V(len * 0.62f, deep * 0.66f, 0.2f), Quaternion.AngleAxis(rng.Range(-9f, 9f), X), 0.07f, c.Seed ^ (970 + i * 2 + k), DetailKit.Faces.None, 0.1f);
                    // the bars are of the same piece: on their own they can lie wholly over the gap and would stay when the slab falls
                    s.Mat(DetailMat.Rust);
                    for (int j = 0; j < 6; j++)
                    {
                        float zb = -0.085f + 0.085f * (j % 3), yb = y + (j < 3 ? -deep * 0.38f : deep * 0.36f), l = rng.Range(0.25f, 0.95f), down = rng.Range(0.1f, 0.8f) * l;
                        DetailKit.Tube(s, new[] { V(end - way * 0.25f, yb, zb), V(end + way * l * 0.4f, yb - down * 0.12f, zb + rng.Range(-0.03f, 0.03f)), V(end + way * l * 0.8f, yb - down * 0.6f, zb + rng.Range(-0.08f, 0.08f)), V(end + way * l, yb - down, zb + rng.Range(-0.16f, 0.16f)) }, 0.008f, 0.12f, true, 6);
                    }
                    // two links that slid along the bars
                    for (int j = 0; j < 2; j++)
                    {
                        float x = end + way * (0.03f + j * 0.13f), d = rng.Range(-0.05f, 0.05f);
                        DetailKit.Tube(s, new[] { V(x, y - deep * 0.42f, -0.1f), V(x + d, y + deep * 0.4f, -0.1f), V(x + d, y + deep * 0.4f, 0.1f), V(x, y - deep * 0.42f, 0.1f) }, 0.004f, 0.02f, false, 6, true);
                    }
                    s.End();
                }
            }
        }

        /// <summary>The broken edge of the slab: bars each 20 cm that hang out and down, a few with a lump of concrete on them.</summary>
        private static void Breach(DetailWork w, float edge, float way, int no)
        {
            var c = w.C; var s = w.S;
            var rng = w.Rng(200 + no);
            float y = c.Under + 0.055f, z = -c.Hz + 0.25f;
            while (z < c.Hz - 0.3f)
            {
                float to = Mathf.Min(z + 2.1f, c.Hz - 0.2f);
                bool on = w.Piece(DetailMat.Rust, V(edge, y, (z + to) * 0.5f), 0.9f, 60f);
                var lumps = new List<Vector4>();
                float at = z;
                int k = 0;
                while (at < to)
                {
                    float len = rng.Range(0.12f, 0.75f), down = rng.Chance(0.3f) ? len * rng.Range(0.7f, 1.0f) : len * rng.Range(0.05f, 0.5f), side = rng.Range(-0.12f, 0.12f), yb = y + (k++ % 3 == 0 ? 0.09f : 0f);
                    bool lump = down > len * 0.6f && rng.Chance(0.5f);
                    var a = V(edge - way * 0.35f, yb, at); var b = V(edge + way * len * 0.35f, yb - down * 0.08f, at + side * 0.2f);
                    var d = V(edge + way * len * 0.75f, yb - down * 0.5f, at + side * 0.7f); var e = V(edge + way * (len * (down > len * 0.6f ? 0.8f : 1f)), yb - down, at + side);
                    if (on) DetailKit.Tube(s, new[] { a, b, d, e }, 0.0065f, 0.1f, true, 6);
                    if (lump) lumps.Add(new Vector4(e.x, e.y + 0.04f, e.z, rng.Range(0.1f, 0.2f)));
                    at += rng.Range(0.14f, 0.26f);
                }
                // two bars along the edge, held by the others
                if (on) for (int j = 0; j < 2; j++) DetailKit.Rod(s, V(edge + way * (0.05f + j * 0.16f), y - 0.012f, z + rng.Range(0f, 0.6f)), V(edge + way * (0.02f + j * 0.2f), y - 0.012f - rng.Range(0f, 0.05f), to - rng.Range(0f, 0.7f)), 0.005f, true, 6);
                // the lumps are of the bars' piece: on their own they lie wholly over the gap and would stay when the slab falls
                if (on)
                {
                    s.Mat(DetailMat.Concrete);
                    foreach (var l in lumps)
                        DetailKit.ChippedBox(s, V(l.x, l.y, l.z), V(l.w * 1.2f, l.w * 0.7f, l.w), Quaternion.Euler(rng.Range(-40f, 40f), rng.Range(0f, 90f), rng.Range(-40f, 40f)), l.w * 0.3f, c.Seed ^ (int)(l.z * 100f), DetailKit.Faces.None, 0.07f);
                    s.End();
                }
                z = to;
            }
        }

        /// <summary>Places under the slab where the cover fell off: a net of bars half in the concrete.</summary>
        private static void Spalls(DetailWork w, List<float> beams)
        {
            var c = w.C; var s = w.S;
            var rng = w.Rng(300);
            for (int i = 0; i < 4; i++)
            {
                float x = rng.Range(-c.Hx + 0.8f, c.Hx - 0.8f), z = rng.Range(-c.Hz + 0.8f, c.Hz - 0.8f), h = rng.Range(0.35f, 0.65f), g = rng.Range(0.35f, 0.7f);
                foreach (float b in beams) if (Mathf.Abs(b - x) < h + 0.16f) x = b + Mathf.Sign(x - b) * (h + 0.17f);
                if (Mathf.Abs(z) < g + 0.2f) z = Mathf.Sign(z) * (g + 0.2f);
                if (!c.Roofed(x - h, z) || !c.Roofed(x + h, z) || !w.Piece(DetailMat.Rust, V(x, c.Under, z), 0.6f, 40f)) continue;
                for (int d = 0; d < 2; d++)
                {
                    float along = d == 0 ? h : g, across = d == 0 ? g : h;
                    int n = Mathf.Max(3, Mathf.RoundToInt(across * 2f / 0.16f));
                    for (int j = 0; j < n; j++)
                    {
                        float t = ((j + 0.5f) / n * 2f - 1f), l = along * Mathf.Sqrt(1f - t * t * 0.8f) * rng.Range(0.75f, 1f), o = t * across + rng.Range(-0.02f, 0.02f), y = c.Under - (d == 0 ? 0.002f : 0.009f), sag = rng.Chance(0.25f) ? rng.Range(0.02f, 0.07f) : 0.003f;
                        Vector3 p = d == 0 ? V(x - l, y + 0.006f, z + o) : V(x + o, y + 0.008f, z - l), q = d == 0 ? V(x + l, y + 0.006f, z + o) : V(x + o, y + 0.008f, z + l);
                        DetailKit.Tube(s, new[] { p, Vector3.Lerp(p, q, 0.3f) - Y * (sag * 0.7f), Vector3.Lerp(p, q, 0.65f) - Y * sag, q }, 0.005f, 0f, false, 6);
                    }
                }
                s.End();
            }
        }

        /// <summary>Outer face of the parapet on the side that looks along (x, z) of the house, from the middle of the house. 0: none.
        /// <paramref name="along"/>: only a parapet that stands at this place of the side counts (parapets have gaps at stairs).</summary>
        private static float ParapetFace(DetailHouse c, float x, float z, float along = float.NaN)
        {
            float best = 0f;
            foreach (var p in c.B.Parapets)
            {
                Vector3 at = c.Local(p.Centre);
                bool onZ = Mathf.Abs(at.z) / c.Oz > Mathf.Abs(at.x) / c.Ox;
                if (onZ ? z * at.z <= 0f : x * at.x <= 0f) continue;
                if (!float.IsNaN(along) && Mathf.Abs(along - (onZ ? at.x : at.z)) > p.Length * 0.5f) continue;
                best = Mathf.Max(best, Mathf.Abs(onZ ? at.z : at.x) + p.Thick * 0.5f);
            }
            return best;
        }

        // cross-sections of the edge trim in mm: x out from the edge line, y from the top of the slab; round the sheet clockwise
        private static readonly Vector2[] s_trim0 = { M(-60, 3), M(0, 3), M(0, -112), M(22, -134), M(22, -142), M(16, -142), M(16, -138), M(-3, -118), M(-3, 0), M(-60, 0) };
        private static readonly Vector2[] s_trim1 = { M(-60, 3), M(0, 3), M(0, -112), M(22, -134), M(22, -142), M(-3, -118), M(-3, 0), M(-60, 0) };
        private static readonly Vector2[] s_trim2 = { M(-60, 0), M(0, 0), M(0, -130) };
        private static readonly Vector2[] s_trim4 = { M(0, 0), M(0, -130) };
        // where the edge of the slab lies behind the face of the parapet: only a cover strip over the joint above the wall
        private static readonly Vector2[] s_strip = { M(0, -75), M(0, -200), M(12, -212), M(12, -218), M(-3, -206), M(-3, -75) };
        private static readonly Vector2[] s_stripFar = { M(0, -75), M(0, -215) };
        private static Vector2 M(float x, float y) => new Vector2(x * 0.001f, y * 0.001f);

        /// <summary>Folded sheet over the edge of the slab with a kick that throws the water off, in lengths of 2 m that lap and are nailed
        /// on. Some are bent out, some are gone and have left their clips.</summary>
        private static void DripEdge(DetailWork w)
        {
            var c = w.C; var s = w.S;
            for (int side = 0; side < 4; side++)
            {
                bool alongX = side < 2; float n = (side & 1) * 2f - 1f, half = alongX ? c.Ex : c.Ez, edge = alongX ? c.Ez : c.Ex;
                float par = ParapetFace(c, alongX ? 0f : n, alongX ? n : 0f);
                bool strip = par > 0f && edge <= par + 0.005f;
                float line = strip ? par + 0.003f : edge + 0.004f;
                if (strip) half = Mathf.Min(half, ParapetFace(c, -1f, 0f) > 0f && alongX ? line : half);
                Vector3 outward = (alongX ? Z : X) * n;
                int m = Mathf.Max(2, Mathf.RoundToInt(half * 2f / 2f));
                var rng = w.Rng(500 + side);
                for (int i = 0; i < m; i++)
                {
                    float t0 = Mathf.Lerp(-half, half, i / (float)m), t1 = Mathf.Lerp(-half, half, (i + 1f) / m) + (i + 1 < m ? 0.03f : 0f), tm = (t0 + t1) * 0.5f;
                    int state = rng.Chance(0.14f) ? 2 : rng.Chance(0.2f) ? 1 : 0;
                    float lift = state == 1 ? rng.Range(0.03f, 0.14f) : 0f, twist = state == 1 ? rng.Range(0.02f, 0.06f) : 0f;
                    // the wave of the sheet between the nails
                    var wave = new Vector2[4];
                    for (int j = 1; j < 3; j++) wave[j] = new Vector2(rng.Range(strip ? 0f : -0.004f, 0.005f), rng.Range(-0.003f, 0.002f));
                    float lap = 0.0015f * (i & 1);
                    bool toUp = rng.Chance(0.5f);
                    Vector3 At(float t, float o, float y) => (alongX ? V(t, c.Top + y, n * (line + o)) : V(n * (line + o), c.Top + y, t));
                    float inside = edge - 0.05f;
                    if (!c.Roofed(alongX ? t0 + 0.1f : n * inside, alongX ? n * inside : t0 + 0.1f) || !c.Roofed(alongX ? t1 - 0.13f : n * inside, alongX ? n * inside : t1 - 0.13f)) continue;
                    if (state == 2)
                    {
                        // the clips that held the length
                        if (!w.Piece(DetailMat.Sheet, At(tm, 0f, -0.05f), 0.4f, 40f, false, false)) continue;
                        for (int j = 1; j < 3; j++)
                        {
                            Vector3 at = At(Mathf.Lerp(t0, t1, j / 3f), 0.001f, strip ? -0.1f : -0.028f);
                            DetailKit.Box(s, at, alongX ? V(0.04f, 0.05f, 0.003f) : V(0.003f, 0.05f, 0.04f), Quaternion.AngleAxis(j == 1 ? 7f : -12f, outward), 0f);
                        }
                        s.End();
                        continue;
                    }
                    if (!w.Piece(DetailMat.Sheet, At(tm, 0f, -0.05f), 0.4f, 0f, false, false)) continue;
                    // one point of the section at station u (0..1) along the length
                    Vector3 P(Vector2 q, float u, int st)
                    {
                        float deep = Mathf.Clamp01(-q.y / 0.142f), bend = toUp ? u : 1f - u;
                        return At(Mathf.Lerp(t0, t1, u), q.x + lap + wave[st].x * (q.y < -0.05f ? 1f : 0.3f) + twist * bend * deep, q.y + lap + wave[st].y + lift * bend * bend * (strip ? 0.3f : 1f));
                    }
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (!s.Level(l)) continue;
                        float e = s.Error(l);
                        bool near = e < 0.008f;
                        var sec = strip ? (near ? s_strip : s_stripFar) : e < 0.002f ? s_trim0 : near ? s_trim1 : e < 0.04f ? s_trim2 : s_trim4;
                        int segs = near ? 3 : lift > 0f && e < 0.03f ? 2 : 1, edges = sec.Length > 3 ? sec.Length : sec.Length - 1;
                        for (int g = 0; g < segs; g++)
                        {
                            float u0 = g / (float)segs, u1 = (g + 1f) / segs;
                            int s0 = near ? g : 0, s1 = near ? g + 1 : 3;
                            for (int k = 0; k < edges; k++)
                            {
                                Vector2 p = sec[k], q = sec[(k + 1) % sec.Length], d = q - p;
                                s.Quad(P(p, u0, s0), P(q, u0, s0), P(q, u1, s1), P(p, u1, s1), outward * -d.y + Y * d.x);
                            }
                        }
                        if (!near) continue;
                        // ends of the sheet
                        var round = (Vector2[])sec.Clone();
                        Array.Reverse(round);
                        var tri = DetailKit.Triangulate(round);
                        for (int end = 0; end < 2; end++)
                        {
                            Vector3 face = (alongX ? X : Z) * (end * 2f - 1f);
                            for (int k = 0; k + 2 < tri.Count; k += 3) s.Tri(P(round[tri[k]], end, end * 3), P(round[tri[k + 1]], end, end * 3), P(round[tri[k + 2]], end, end * 3), face);
                        }
                        // strip over the joint
                        if (i > 0) DetailKit.One(s, l, P(new Vector2(0.0015f, strip ? -0.135f : -0.052f), 0.012f, 0), alongX ? V(0.06f, strip ? 0.118f : 0.108f, 0.004f) : V(0.004f, strip ? 0.118f : 0.108f, 0.06f), Quaternion.identity);
                        if (e > 0.002f) continue;
                        // nails
                        int nails = Mathf.Max(1, Mathf.RoundToInt((t1 - t0) / 0.3f));
                        for (int j = 0; j < nails; j++)
                        {
                            if ((c.Seed + side * 5 + i * 7 + j * 3) % 8 == 0) continue;
                            float u = (j + 0.6f) / (nails + 0.2f) * 3f;
                            int g = Mathf.Min(2, (int)u);
                            Vector2 q = new Vector2(0f, strip ? -0.135f : -0.035f);
                            Vector3 at = Vector3.Lerp(P(q, g / 3f, g), P(q, (g + 1f) / 3f, g + 1), u - g), a = (alongX ? X : Z) * 0.008f;
                            Vector3 tip = at + outward * 0.005f;
                            s.Tri(at - a, at + Y * 0.008f, tip, outward - a * 60f + Y * 0.5f);
                            s.Tri(at + Y * 0.008f, at + a, tip, outward + a * 60f + Y * 0.5f);
                            s.Tri(at + a, at - Y * 0.008f, tip, outward + a * 60f - Y * 0.5f);
                            s.Tri(at - Y * 0.008f, at - a, tip, outward - a * 60f - Y * 0.5f);
                        }
                    }
                    s.End();
                }
            }
        }

        /// <summary>The building of a parapet if its roof can be walked on: a landing or deck lies at the height of the roof. The others are not seen from above.</summary>
        private static DetailBuilding Walked(DetailHost parapet, DetailMap map)
        {
            foreach (var b in map.Buildings)
            {
                if (b.Roofs.Count == 0 || !b.Parapets.Contains(parapet)) continue;
                float top = b.Roofs[0].Centre.y + b.Roofs[0].Size.y * 0.5f;
                foreach (var d in map.Hosts)
                {
                    if (d.Kind != HostKind.Deck || Mathf.Abs(d.Centre.y + d.Size.y * 0.5f - top) > 0.3f) continue;
                    Vector3 p = b.Roofs[0].Local(d.Centre);
                    if (Mathf.Abs(p.x) < b.Roofs[0].Size.x * 0.5f + 2f && Mathf.Abs(p.z) < b.Roofs[0].Size.z * 0.5f + 2f) return b;
                }
            }
            return null;
        }

        /// <summary>Strip of felt with a cant and a clamping bar along the inner foot of a parapet. No coping: the tops are ragged (LR2WallTops).</summary>
        private static void Flashing(DetailHost h, DetailMap map, DetailSink s)
        {
            var b = Walked(h, map);
            if (b == null) return;
            var line = h.ToWorld * h.WallSpace;
            float n = Vector3.Dot(b.Centre - h.Centre, line.GetColumn(2)) >= 0f ? 1f : -1f, face = n * h.Thick * 0.5f;
            s.At = h.WallSpace;
            var felt = new DetailSection(new[] { new Vector2(0f, -0.002f), new Vector2(0.16f, -0.002f), new Vector2(0.16f, 0.005f), new Vector2(0.05f, 0.015f), new Vector2(0.008f, 0.055f), new Vector2(0.006f, 0.145f), new Vector2(0f, 0.145f) });
            var rng = new DetailRng(h.Seed, 31);
            int m = Mathf.Max(1, Mathf.RoundToInt(h.Length / 2.2f));
            for (int i = 0; i < m; i++)
            {
                float x0 = h.Length * i / m, x1 = h.Length * (i + 1f) / m - 0.004f, xm = (x0 + x1) * 0.5f;
                Vector3 at = line.MultiplyPoint3x4(V(xm, 0f, face + n * 0.1f)); at.y += 0.3f;
                float y = map.FloorAt(at) - line.MultiplyPoint3x4(Vector3.zero).y;
                // no roof there, a piece that is gone, or the place where the crane comes down
                if (y < -0.05f || y > 0.3f || rng.Chance(0.12f) || DetailFalls.Hits(map, at, 1f)) continue;
                s.Begin(DetailMat.DarkMetal, false, 40f, false);
                s.Fix(Rect.MinMaxRect(x0, 0f, x1, y + 0.2f));
                Vector3 a = V(n > 0f ? x0 : x1, y, face), c = V(n > 0f ? x1 : x0, y, face);
                if (Vector3.Cross(Y, c - a).z * n < 0f) { var q = a; a = c; c = q; }
                DetailKit.Bar(s, felt, a, c, Y);
                s.Mat(DetailMat.Sheet);
                DetailKit.Box(s, V(xm, y + 0.127f, face + n * 0.0085f), V(x1 - x0 - 0.02f, 0.025f, 0.005f), 0f, n > 0f ? DetailKit.Faces.Back : DetailKit.Faces.Front);
                s.End();
            }
        }

        /// <summary>Outlet through the parapet, cast rainwater head on the wall under it, downpipe.</summary>
        private static void RainHead(DetailWork w, int k)
        {
            var c = w.C;
            var at = PipesAt(c, w.Map, k);
            if (at.Count == 0) return;
            float x = at[0], top = c.Under - 0.05f;
            var rng = w.Rng(960 + k);
            Head(w, k, x, top, rng.Int(0, 4));
            Outlet(w, k, x, top);
            HouseDown(w, k, x, top - 0.325f, k > 0 == ((c.Seed & 1) == 0), 970 + k);
        }

        /// <summary>Sleeve in the parapet and the lead chute over the ledge of the slab, with the short drop into the head.</summary>
        private static void Outlet(DetailWork w, int k, float x, float top)
        {
            var c = w.C; var s = w.S;
            float par = ParapetFace(c, 0f, k, x), y0 = c.Top + 0.003f;
            // without a parapet on this side the chute just drains the edge, with no sleeve
            bool walled = par > 0f;
            if (!walled) par = c.Ez - 0.14f;
            // a broken corner stone stands 2 cm before the parapet where the head is near the end of the house: the sleeve starts in front of it
            else if (Mathf.Abs(x) > c.Ox - 0.63f && CornerStones(w)) par += 0.022f;
            float nose = c.Ez + 0.11f;
            if (!w.Piece(DetailMat.Sheet, V(x, c.Top, k * (par + 0.1f)), 0.2f, 0f, false, false)) return;
            // frame of the sleeve: the chute is its lower side
            for (int l = 0; l < s.Levels; l++)
            {
                if (!walled || !s.Level(l) || s.Error(l) > 0.03f) continue;
                if (s.Error(l) > 0.008f) { DetailKit.One(s, l, V(x, y0 + 0.105f, k * (par + 0.004f)), V(0.22f, 0.032f, 0.012f), Quaternion.identity, k > 0 ? DetailKit.Faces.Back : DetailKit.Faces.Front); continue; }
                DetailKit.One(s, l, V(x, y0 + 0.105f, k * (par + 0.004f)), V(0.22f, 0.032f, 0.012f), Quaternion.identity);
                for (int d = -1; d <= 1; d += 2) DetailKit.One(s, l, V(x + d * 0.095f, y0 + 0.045f, k * (par + 0.004f)), V(0.03f, 0.09f, 0.012f), Quaternion.identity);
            }
            s.Mat(DetailMat.DarkMetal);
            for (int l = 0; l < s.Levels; l++) if (walled && s.Level(l) && s.Error(l) < 0.04f) s.Quad(V(x - 0.08f, y0, k * (par + 0.002f)), V(x + 0.08f, y0, k * (par + 0.002f)), V(x + 0.08f, y0 + 0.09f, k * (par + 0.002f)), V(x - 0.08f, y0 + 0.09f, k * (par + 0.002f)), Z * k);
            s.Mat(DetailMat.Sheet);
            Vector3 P(float side, float up, float z) => V(x + side, y0 + up, k * z);
            float yb = 0.008f, ye = -0.006f;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (e > 0.03f) continue;
                s.Quad(P(-0.075f, yb, par), P(0.075f, yb, par), P(0.075f, ye, nose), P(-0.075f, ye, nose), Y);
                if (e < 0.02f) s.Quad(P(-0.077f, yb - 0.004f, par), P(0.077f, yb - 0.004f, par), P(0.077f, ye - 0.004f, nose), P(-0.077f, ye - 0.004f, nose), -Y);
                for (int d = -1; d <= 1; d += 2)
                {
                    s.Quad(P(d * 0.077f, yb - 0.004f, par), P(d * 0.077f, yb + 0.055f, par), P(d * 0.077f, ye + 0.04f, nose), P(d * 0.077f, ye - 0.004f, nose), X * d);
                    if (e < 0.02f) s.Quad(P(d * 0.074f, yb, par), P(d * 0.074f, yb + 0.055f, par), P(d * 0.074f, ye + 0.04f, nose), P(d * 0.074f, ye, nose), X * -d);
                }
                // stop end where no parapet hides the start of the chute
                if (!walled)
                    for (int d = -1; d <= 1; d += 2) s.Quad(P(-0.077f, yb - 0.004f, par + d * 0.0015f), P(0.077f, yb - 0.004f, par + d * 0.0015f), P(0.077f, yb + 0.062f, par + d * 0.0015f), P(-0.077f, yb + 0.062f, par + d * 0.0015f), Z * (d * k));
                if (e > 0.008f) continue;
                // the cut edges of the sheet at the nose
                for (int d = -1; d <= 1; d += 2) s.Quad(P(d * 0.074f, ye, nose), P(d * 0.077f, ye - 0.004f, nose), P(d * 0.077f, ye + 0.04f, nose), P(d * 0.074f, ye + 0.04f, nose), Z * k);
                s.Quad(P(-0.077f, ye - 0.004f, nose), P(0.077f, ye - 0.004f, nose), P(0.077f, ye, nose), P(-0.077f, ye, nose), Z * k);
                // lip turned down at the nose, both faces
                Vector3 lip = V(0f, -0.022f, k * 0.022f);
                s.Quad(P(-0.077f, ye, nose), P(0.077f, ye, nose), P(0.077f, ye, nose) + lip, P(-0.077f, ye, nose) + lip, V(0f, 1f, k));
                s.Quad(P(-0.077f, ye - 0.004f, nose), P(0.077f, ye - 0.004f, nose), P(0.077f, ye - 0.003f, nose) + lip, P(-0.077f, ye - 0.003f, nose) + lip, V(0f, -1f, -k));
                s.Quad(P(-0.077f, ye, nose) + lip, P(0.077f, ye, nose) + lip, P(0.077f, ye - 0.003f, nose) + lip, P(-0.077f, ye - 0.003f, nose) + lip, V(0f, -1f, k));
                for (int d = -1; d <= 1; d += 2) s.Quad(P(d * 0.077f, ye, nose), P(d * 0.077f, ye - 0.004f, nose), P(d * 0.077f, ye - 0.003f, nose) + lip, P(d * 0.077f, ye, nose) + lip, X * d);
            }
            // the rolled hem on the sides
            for (int d = -1; d <= 1; d += 2) Stick(s, P(d * 0.0755f, yb + 0.056f, par), P(d * 0.0755f, ye + 0.041f, nose), 0.006f, 6);
            DetailKit.Tube(s, new[] { V(x, y0 - 0.008f, k * (c.Ez + 0.075f)), V(x, top - 0.02f, k * (c.Ez + 0.075f)) }, 0.038f, 0f, false, 12);
            Band(s, V(x, y0 - 0.035f, k * (c.Ez + 0.075f)), new[] { new Vector2(0.038f, 0f), new Vector2(0.046f, 0.004f), new Vector2(0.046f, 0.027f), new Vector2(0.038f, 0.031f) }, 12);
            s.End();
        }

        /// <summary>True if the building has the blocks that close the corners of its parapets.</summary>
        private static bool CornerStones(DetailWork w)
        {
            var c = w.C;
            foreach (var h in w.Map.Hosts)
            {
                if (h.Name != "RS_ParapetCorner") continue;
                Vector3 p = c.Local(h.Centre);
                if (Mathf.Abs(p.x) < 1f && Mathf.Abs(p.z) < 1f) return true;
            }
            return false;
        }

        // rings of the head: half width, depth from the wall, height under its top
        private static readonly Vector3[] s_head =
        {
            new Vector3(0.165f, 0.2f, 0f), new Vector3(0.165f, 0.2f, -0.022f), new Vector3(0.155f, 0.19f, -0.03f), new Vector3(0.148f, 0.182f, -0.034f),
            new Vector3(0.148f, 0.182f, -0.17f), new Vector3(0.156f, 0.19f, -0.176f), new Vector3(0.156f, 0.19f, -0.188f), new Vector3(0.145f, 0.18f, -0.194f),
            new Vector3(0.06f, 0.13f, -0.285f), new Vector3(0.048f, 0.116f, -0.292f), new Vector3(0.048f, 0.116f, -0.33f)
        };
        private static readonly int[] s_head1 = { 0, 1, 4, 7, 8, 10 }, s_head2 = { 0, 7, 10 };

        /// <summary>Cast iron head with mouldings, a panel and two ears screwed to the wall. Variants: 2 narrower and plain, 3 hangs off level
        /// with one ear torn off.</summary>
        private static void Head(DetailWork w, int k, float x, float top, int kind)
        {
            var c = w.C; var s = w.S;
            float face = k * c.Oz, wide = kind == 2 ? 0.9f : 1f;
            if (!w.OnWall(DetailMat.Sheet)) return;
            w.Hold(0f, k, V(x, top - 0.2f, 0f), 0.3f, 0.3f);
            var was = s.At;
            if (kind == 3)
            {
                // turned about the outlet, so the pipe still fits
                var pivot = V(x, top - 0.33f, face);
                var turn = Quaternion.AngleAxis(k * ((c.Seed & 2) == 0 ? 4f : -4f), Z);
                s.At = was * DetailSink.Matrix(pivot - turn * pivot, turn);
            }
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                int count = e > 0.04f ? s_head2.Length : e > 0.008f ? s_head1.Length : s_head.Length;
                Vector3 Ring(int i) { var r = s_head[e > 0.04f ? s_head2[i] : e > 0.008f ? s_head1[i] : i]; return new Vector3(r.x * wide, r.y, top + r.z); }
                // the outlet is closed round the pipe
                Vector3 o = Ring(count - 1);
                s.Quad(V(x - o.x, o.z, face), V(x + o.x, o.z, face), V(x + o.x, o.z, face + k * o.y), V(x - o.x, o.z, face + k * o.y), -Y);
                for (int i = 0; i + 1 < count; i++)
                {
                    Vector3 a = Ring(i), b = Ring(i + 1);
                    float dy = a.z - b.z;
                    s.Quad(V(x - a.x, a.z, face + k * a.y), V(x + a.x, a.z, face + k * a.y), V(x + b.x, b.z, face + k * b.y), V(x - b.x, b.z, face + k * b.y), V(0f, -(a.y - b.y), k * dy));
                    for (int d = -1; d <= 1; d += 2)
                        s.Quad(V(x + d * a.x, a.z, face), V(x + d * a.x, a.z, face + k * a.y), V(x + d * b.x, b.z, face + k * b.y), V(x + d * b.x, b.z, face), V(d * dy, -(a.x - b.x), 0f));
                }
                if (e > 0.008f) continue;
                if (kind != 2)
                {
                    // raised panel in the front, in two steps
                    DetailKit.One(s, l, V(x, top - 0.102f, face + k * 0.185f), V(0.19f * wide, 0.096f, 0.008f), Quaternion.identity);
                    DetailKit.One(s, l, V(x, top - 0.102f, face + k * 0.192f), V(0.15f * wide, 0.062f, 0.008f), Quaternion.identity);
                }
                for (int d = -1; d <= 1; d += 2) DetailKit.One(s, l, V(x + d * 0.17f * wide, top - 0.1f, face + k * 0.005f), V(0.05f, 0.07f, 0.01f), Quaternion.identity);
            }
            // rim
            DetailKit.Box(s, V(x, top + 0.004f, face + k * 0.194f), V(0.342f * wide, 0.016f, 0.018f), 0.003f);
            for (int d = -1; d <= 1; d += 2) DetailKit.Box(s, V(x + d * 0.163f * wide, top + 0.004f, face + k * 0.093f), V(0.018f, 0.016f, 0.186f), 0.003f);
            for (int d = -1; d <= 1; d += 2) if (kind != 3 || d < 0) DetailKit.Bolt(s, V(x + d * 0.175f * wide, top - 0.1f, face + k * 0.01f), Z * k, 0.016f, false);
            s.Mat(DetailMat.DarkMetal);
            for (int l = 0; l < s.Levels; l++) if (s.Level(l) && s.Error(l) < 0.04f) s.Quad(V(x - 0.153f * wide, top - 0.003f, face), V(x + 0.153f * wide, top - 0.003f, face), V(x + 0.153f * wide, top - 0.003f, face + k * 0.188f), V(x - 0.153f * wide, top - 0.003f, face + k * 0.188f), Y);
            s.At = was;
            s.End();
        }

        /// <summary>Downpipe of a house: it stands off the wall on bobbins up high, sets back in a swan neck above the heads of soldiers and
        /// ends in a shoe. Lengths of 1.8 m with eared sockets. <paramref name="torn"/>: the lower part is gone.</summary>
        private static void HouseDown(DetailWork w, float nz, float x, float top, bool torn, int salt)
        {
            const float r = 0.038f, far = 0.075f, near = 0.016f;
            var c = w.C; var s = w.S;
            float wall = nz * c.Oz, ground = w.Map.FloorAt(c.World(V(x, c.Floor + 0.2f, nz * (c.Oz + 0.12f)))), neck = ground + 2.45f, low = neck - 0.2f;
            var rng = w.Rng(salt);
            float Off(float y) => Mathf.Lerp(near, far, Mathf.InverseLerp(low, neck, y));
            Vector3 Axis(float y, float dx) => V(x + dx, y, wall + nz * Off(y));
            float end = torn ? ground + 1.7f + rng.Range(0f, 0.45f) : ground;
            bool split = rng.Chance(0.25f);
            float lean = rng.Range(0.01f, 0.025f) * (rng.Chance(0.5f) ? 1f : -1f);
            float y = top, dx = 0f;
            for (int no = 0; y - end > 0.05f; no++)
            {
                float next = y - 1.8f;
                if (next < end + 0.6f) next = end;
                // no joint in the neck
                else if (next > low - 0.15f && next < neck + 0.15f) next = neck + 0.15f;
                bool last = next <= end;
                float dn = no == 0 && !last ? lean : 0f;
                float mid = (y + next) * 0.5f;
                if (w.OnWall(DetailMat.Sheet))
                {
                    w.Hold(0f, nz, V(x, mid, 0f), 0.24f, y - next - 0.02f);
                    var path = new List<Vector3> { Axis(y, dx) };
                    if (y > neck && next < neck) path.Add(Axis(neck, dx));
                    if (y > low && next < low) path.Add(Axis(low, dn));
                    if (last && !torn)
                    {
                        // the shoe throws the water out, under shin height
                        Vector3 bend = Axis(ground + 0.11f, dn), mouth = V(x + dn, ground + 0.055f, wall + nz * 0.13f), way = (mouth - bend).normalized;
                        path.Add(bend); path.Add(mouth);
                        DetailKit.Tube(s, path, r, 0.06f, true, 16);
                        DetailKit.Lathe(s, mouth - way * 0.022f, way, new[] { new Vector2(r, 0f), new Vector2(r + 0.007f, 0.004f), new Vector2(r + 0.007f, 0.022f), new Vector2(r - 0.006f, 0.022f) }, 16);
                    }
                    else
                    {
                        path.Add(Axis(next, dn));
                        DetailKit.Tube(s, path, r, 0.08f, last, 16);
                    }
                    // the socket that takes the length from above, with its ears
                    Socket(w, nz, Axis(y - 0.11f, dx), wall, r, ground);
                    if (y - next > 1.2f) Clamp(s, wall, nz, V(x + Mathf.Lerp(dx, dn, 0.5f), mid, 0f).x, mid, r, Off(mid));
                    if (split && no == 0)
                    {
                        // a seam that frost has split
                        float zf = wall + nz * (Off(y - 0.6f) + r + 0.0012f), xs = x + Mathf.Lerp(dx, dn, (y - 0.6f - next) > 0f ? 0.25f : 0f);
                        s.Mat(DetailMat.DarkMetal);
                        for (int l = 0; l < s.Levels; l++)
                        {
                            if (!s.Level(l) || s.Error(l) > 0.008f) continue;
                            s.Tri(V(xs - 0.001f, y - 0.48f, zf), V(xs + 0.005f, y - 0.6f, zf), V(xs - 0.004f, y - 0.58f, zf), Z * nz);
                            s.Tri(V(xs - 0.004f, y - 0.58f, zf), V(xs + 0.005f, y - 0.6f, zf), V(xs + 0.001f, y - 0.72f, zf), Z * nz);
                        }
                        s.Mat(DetailMat.Sheet);
                    }
                    if (last && torn)
                    {
                        // ragged end of the break
                        Vector3 foot = Axis(next, dn);
                        var rag = w.Rng(salt + 40);
                        for (int l = 0; l < s.Levels; l++)
                        {
                            var down = w.Rng(salt + 40);
                            if (!s.Level(l) || s.Error(l) > 0.012f) continue;
                            for (int i = 0; i < 6; i++)
                            {
                                float a0 = i * Mathf.PI / 3f, a1 = (i + 1) * Mathf.PI / 3f, am = (a0 + a1) * 0.5f;
                                Vector3 p0 = foot + V(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * r, p1 = foot + V(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * r, n = V(Mathf.Cos(am), 0f, Mathf.Sin(am));
                                Vector3 tip = foot + n * (r * down.Range(0.9f, 1.25f)) - Y * down.Range(0.012f, 0.06f);
                                s.Tri(p0, p1, tip, n);
                                s.Tri(p0, p1, tip, -n);
                            }
                        }
                    }
                    s.End();
                }
                y = next; dx = dn;
            }
            if (!torn) return;
            // the clamp that held the rest
            if (w.OnWall(DetailMat.Sheet, 25f)) { w.Hold(0f, nz, V(x, ground + 0.9f, 0f), 0.24f, 0.2f); Clamp(s, wall, nz, x, ground + 0.9f, r, near, true); s.End(); }
        }

        /// <summary>Socket at the head of a length, its foot at <paramref name="at"/>, with two ears to the wall.</summary>
        private static void Socket(DetailWork w, float nz, Vector3 at, float wall, float r, float ground)
        {
            var s = w.S;
            // low down the socket stays flat: the pipe may stand out 6 cm there
            float f = Mathf.Abs(at.z - wall) < 0.03f && at.y - ground < 2.3f ? 0.45f : 1f;
            Band(s, at, new[] { new Vector2(r, 0f), new Vector2(r + 0.01f * f, 0.012f), new Vector2(r + 0.01f * f, 0.028f), new Vector2(r + 0.006f * f, 0.032f), new Vector2(r + 0.006f * f, 0.092f), new Vector2(r + 0.012f * f, 0.098f), new Vector2(r + 0.012f * f, 0.11f), new Vector2(r, 0.112f) }, 16);
            Ears(s, nz, at.x, at.y + 0.055f, wall, r, Mathf.Abs(at.z - wall), 0.055f);
        }

        /// <summary>Two ears beside the pipe, screwed to the wall; on bobbins where the pipe stands off.</summary>
        private static void Ears(DetailSink s, float nz, float x, float y, float wall, float r, float off, float high)
        {
            float plane = off > 0.03f ? off - 0.012f : 0.004f;
            for (int d = -1; d <= 1; d += 2)
            {
                float ex = x + d * (r + 0.022f);
                for (int l = 0; l < s.Levels; l++)
                    if (s.Level(l) && s.Error(l) < 0.02f) DetailKit.One(s, l, V(ex, y, wall + nz * plane), V(0.032f, high, 0.007f), Quaternion.identity);
                if (plane > 0.03f) Stick(s, V(ex, y, wall), V(ex, y, wall + nz * (plane - 0.003f)), 0.012f, 8);
                DetailKit.Bolt(s, V(ex, y, wall + nz * (plane + 0.0035f)), Z * nz, 0.012f, false);
            }
        }

        /// <summary>A short upright turned part (x radius, y height) at the near levels: socket, band, collar.</summary>
        private static void Band(DetailSink s, Vector3 at, Vector2[] profile, int sides)
        {
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || s.Error(l) > 0.008f) continue;
                int n = s.Error(l) > 0.002f ? sides * 3 / 4 : sides;
                for (int i = 0; i + 1 < profile.Length; i++)
                {
                    Vector2 a = profile[i], b = profile[i + 1];
                    for (int k = 0; k < n; k++)
                    {
                        float a0 = k * Mathf.PI * 2f / n, a1 = (k + 1) * Mathf.PI * 2f / n, am = (a0 + a1) * 0.5f;
                        Vector3 p = V(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), q = V(Mathf.Cos(a1), 0f, Mathf.Sin(a1)), m = V(Mathf.Cos(am), 0f, Mathf.Sin(am));
                        s.Quad(at + p * a.x + Y * a.y, at + q * a.x + Y * a.y, at + q * b.x + Y * b.y, at + p * b.x + Y * b.y, m * (b.y - a.y) - Y * (b.x - a.x));
                    }
                }
            }
        }

        /// <summary>A small round stick without ends, only at the near levels.</summary>
        private static void Stick(DetailSink s, Vector3 a, Vector3 b, float radius, int sides)
        {
            Vector3 d = (b - a).normalized, u = Vector3.Cross(Mathf.Abs(d.y) < 0.9f ? Y : X, d).normalized, v = Vector3.Cross(d, u);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || s.Error(l) > 0.008f) continue;
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides, am = (a0 + a1) * 0.5f;
                    Vector3 p = (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * radius, q = (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * radius;
                    s.Quad(a + p, a + q, b + q, b + p, u * Mathf.Cos(am) + v * Mathf.Sin(am));
                    s.Tri(b, b + p, b + q, d);
                }
            }
        }

        /// <summary>Band round the pipe in the middle of a length, with its ears.</summary>
        private static void Clamp(DetailSink s, float wall, float nz, float x, float y, float r, float off, bool empty = false)
        {
            var p = new List<Vector2> { new Vector2(r, 0f), new Vector2(r + 0.006f, 0f), new Vector2(r + 0.006f, 0.032f), new Vector2(r, 0.032f) };
            // without its pipe the inside of the band shows
            if (empty) p.Add(p[0]);
            Band(s, V(x, y - 0.016f, wall + nz * off), p.ToArray(), 12);
            Ears(s, nz, x, y, wall, r, off, 0.03f);
        }
    }
}
