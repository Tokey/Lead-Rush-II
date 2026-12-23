using System;
using System.Collections.Generic;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// The shot up post of the range: a cast square column with a kicker joint and a pour line, two corners broken out to the cage of bars and
    /// links, bullet pocks, a slanted break at the top with its bars, the painted band, and a cracked pad with the rubble that came off.
    /// </summary>
    internal sealed partial class DetailBarriers
    {
        // 20 lines run up the post: at each corner two, and in the middle of each face three
        private const int Lines = 20;
        // chamfer strip, bar axis and link centre line, all in from the face
        private const float Bevel = 0.02f, BarIn = 0.058f, LinkIn = 0.044f;
        private const float BandLow = 0.99f, BandHigh = 1.21f;

        /// <summary>A profile up one line: pairs of height and value, straight between them, nothing outside.</summary>
        private sealed class Cut
        {
            public readonly List<Vector2> K = new List<Vector2>();
            public void Add(float y, float v) => K.Add(new Vector2(y, v));
            public float At(float y)
            {
                if (K.Count < 2 || y < K[0].x || y > K[K.Count - 1].x) return 0f;
                for (int i = 0; i + 1 < K.Count; i++)
                    if (y <= K[i + 1].x) return Mathf.Lerp(K[i].y, K[i + 1].y, (y - K[i].x) / Mathf.Max(1e-5f, K[i + 1].x - K[i].x));
                return 0f;
            }
        }

        /// <summary>A bullet or fragment hole between two lines of a face.</summary>
        private struct Pock { public int Line; public float Y, Radius, Deep; public int Seed; }

        private const float PockHalf = 0.07f;

        /// <summary>Turns a place given for the first corner to another one, a quarter turn each.</summary>
        private static Vector2 Quarter(int c, float x, float z)
        {
            switch (c & 3)
            {
                case 1: return new Vector2(-z, x);
                case 2: return new Vector2(-x, -z);
                case 3: return new Vector2(z, -x);
                default: return new Vector2(x, z);
            }
        }

        private static Vector3 Quarter3(int c, float x, float y, float z) { Vector2 p = Quarter(c, x, z); return new Vector3(p.x, y, p.y); }

        private static void Column(DetailHost h, DetailMap map, DetailSink s)
        {
            var r = new DetailRng(h.Seed);
            float a = h.Size.x * 0.5f, H = h.Height, size = Mathf.Clamp(a / 0.25f, 0.8f, 1.15f);
            // the box may begin a little over the ground
            if (map != null) H += Mathf.Clamp(h.Centre.y - H * 0.5f - map.FloorAt(h.Centre), 0f, 0.3f);
            s.At = DetailSink.Matrix(new Vector3(0f, h.Height * 0.5f - H, 0f), Quaternion.identity);

            int corner = r.Int(0, 4), other = (corner + 1 + r.Int(0, 3)) & 3;
            bool second = r.Chance(0.75f);
            float yA = r.Range(1.85f, 2.25f), halfA = r.Range(0.26f, 0.38f);
            float halfB = r.Range(0.15f, 0.21f), yB = r.Range(0.42f, Mathf.Min(0.6f, BandLow - 0.12f - halfB));

            var at = new Vector2[Lines];
            for (int c = 0; c < 4; c++)
            {
                at[c * 5] = Quarter(c, a, a - Bevel); at[c * 5 + 1] = Quarter(c, a - Bevel, a);
                at[c * 5 + 2] = Quarter(c, a * 0.42f, a); at[c * 5 + 3] = Quarter(c, 0f, a); at[c * 5 + 4] = Quarter(c, -a * 0.42f, a);
            }

            // ---- the break at the top: it falls to one side, about 30 degrees
            int kind = r.Int(0, 3);
            float fall = r.Range(0f, Mathf.PI * 2f);
            var dir = new Vector2(Mathf.Cos(fall), Mathf.Sin(fall));
            Vector2 sheared = Quarter((other + 2) & 3, a, a);
            if (Vector2.Dot(sheared, dir) < 0f) sheared = -sheared;
            float TopAt(float x, float z)
            {
                float side = x * dir.x + z * dir.y, t = H - 0.02f - 0.3f * Mathf.Clamp01((side + a * 1.1f) / (a * 2.2f));
                if (kind == 1 && side > a * 0.3f) t -= 0.18f;
                if (kind == 2) t -= 0.36f * Mathf.Clamp01(1f - (new Vector2(x, z) - sheared).magnitude / (a * 1.5f));
                return t;
            }
            var top = new float[Lines];
            for (int i = 0; i < Lines; i++) top[i] = Mathf.Min(H - 0.008f, TopAt(at[i].x, at[i].y) + r.Range(-0.035f, 0.035f));

            // ---- what is taken off the lines, fine (near) and coarse (further off)
            var fine = new List<Cut>[Lines]; var coarse = new List<Cut>[Lines]; var far = new Cut[Lines];
            var shift = new List<Cut>[Lines];               // sideways, along the face
            var held = new List<float>[Lines];             // heights every near level keeps
            var lows = new float[Lines, 2]; var highs = new float[Lines, 2];
            for (int i = 0; i < Lines; i++)
            {
                fine[i] = new List<Cut>(); coarse[i] = new List<Cut>(); shift[i] = new List<Cut>(); held[i] = new List<float>();
                lows[i, 0] = lows[i, 1] = 9f; highs[i, 0] = highs[i, 1] = -9f;
            }

            void Breach(int b, int k, float y, float half, float deepCorner, float deepSide, float deepMid)
            {
                int own = k * 5;
                float lo0 = y - half + r.Range(-0.05f, 0.05f), hi0 = y + half + r.Range(-0.05f, 0.05f);
                // the rim is ragged but never steps more than 30 mm from one line to the next, or a long black facet hangs off it
                for (int w = -3; w <= 4; w++)
                {
                    // lines of this corner: 0 and 1 at the edge, then the side line, the middle line and the clean one beyond, on both faces
                    int i = (own + w + Lines) % Lines, ring = w == 0 || w == 1 ? 0 : w == 2 || w == -1 ? 1 : w == 3 || w == -2 ? 2 : 3;
                    int from = ring == 3 ? 3 : ring;
                    float lo = lo0 + from * 0.011f + r.Range(-0.0095f, 0.0095f), hi = hi0 - from * 0.011f + r.Range(-0.0095f, 0.0095f);
                    lo = Mathf.Max(0.13f, lo); hi = Mathf.Min(hi, top[i] - 0.1f);
                    if (b == 1) hi = Mathf.Min(hi, BandLow - 0.05f);
                    // every line has a point beside the two ends of its neighbours
                    held[i].Add(lo); held[i].Add(hi);
                    if (ring == 3) continue;
                    float deep = (ring == 0 ? deepCorner : ring == 1 ? deepSide : deepMid);
                    lows[i, b] = lo; highs[i, b] = hi;
                    var f = new Cut(); var sh = new Cut();
                    float toward = w >= 0 ? 1f : -1f;      // which way along its face the corner lies
                    // the two lines beside the corner wander, so that the rim is crooked up and down too
                    float Slide() => ring == 2 ? toward * r.Range(0.004f, 0.03f) * size : ring == 1 ? toward * r.Range(-0.024f, 0.018f) * size : 0f;
                    float Bit() => Mathf.Clamp(deep + r.Range(-0.012f, 0.012f) * (ring == 2 ? 0.4f : 1f), 0.004f, 0.11f);
                    f.Add(lo, 0f); sh.Add(lo, 0f);
                    // roof and floor run out over 100 mm and more; no facet of the narrow corner strip is over about 110 mm long
                    float ramp = Mathf.Min(0.105f, (hi - lo) * 0.45f), y0 = lo + ramp, y1 = hi - ramp;
                    int n = Mathf.Max(1, Mathf.CeilToInt((y1 - y0) / (ring == 0 ? 0.105f : 0.13f)));
                    for (int q = 0; q <= n; q++)
                    {
                        float yq = Mathf.Lerp(y0, y1, q / (float)n) + (q > 0 && q < n ? r.Range(-0.012f, 0.012f) : 0f);
                        f.Add(yq, Bit()); sh.Add(yq, Slide());
                    }
                    f.Add(hi, 0f); sh.Add(hi, 0f);
                    fine[i].Add(f); shift[i].Add(sh);
                    var g = new Cut(); g.Add(lo, 0f); g.Add((lo + hi) * 0.5f, deep); g.Add(hi, 0f);
                    coarse[i].Add(g);
                    if (b == 0 && ring == 0) far[i] = g;
                }
                if (b == 0)
                    for (int c = 1; c < 4; c++)
                        for (int j = 0; j < 2; j++)
                        {
                            var flat = new Cut(); flat.Add(lo0, 0f); flat.Add(hi0, 0f);
                            far[((k + c) * 5 + j) % Lines] = flat;
                        }
            }
            Breach(0, corner, yA, halfA, r.Range(0.086f, 0.096f) * size, r.Range(0.056f, 0.066f) * size, 0.016f);
            if (second) Breach(1, other, yB, halfB, r.Range(0.068f, 0.08f) * size, r.Range(0.044f, 0.054f) * size, 0.008f);

            // sharp bites out of the cut edges, and the cover that came off under the low side of the break
            for (int c = 0; c < 4; c++)
            {
                for (int n = r.Int(3, 6); n > 0; n--)
                {
                    // short: the chamfer strip is 28 mm wide, a longer bite reads as a black blade
                    float u = r.Range(0.22f, H - 0.55f), len = r.Range(0.05f, 0.11f), deep = r.Chance(0.35f) ? r.Range(0.015f, 0.022f) : r.Range(0.007f, 0.012f);
                    if (u < BandHigh + 0.03f && u + len > BandLow - 0.03f) continue;
                    float to0 = r.Range(0.4f, 1f), to1 = r.Range(0.4f, 1f), peak = r.Range(0.2f, 0.8f);
                    for (int j = 0; j < 2; j++)
                    {
                        var f = new Cut(); float d = deep * (j == 0 ? to0 : to1);
                        f.Add(u, 0f); f.Add(u + len * peak * 0.8f, d); f.Add(u + len * (peak * 0.5f + 0.45f), d * 0.55f); f.Add(u + len, 0f);
                        fine[c * 5 + j].Add(f); if (deep > 0.016f) coarse[c * 5 + j].Add(f);
                    }
                    // the lines beside the edge keep the two ends, or the bite would pull a long crease over the face
                    foreach (int i in new[] { c * 5 + 2, (c * 5 + 19) % Lines }) { held[i].Add(u); held[i].Add(u + len); }
                }
            }
            var spall = new float[Lines];
            // one lower edge for the whole spall, a little ragged
            float spallEdge = 9f;
            for (int i = 0; i < Lines; i++) spallEdge = Mathf.Min(spallEdge, top[i]);
            spallEdge -= r.Range(0.11f, 0.15f);
            for (int i = 0; i < Lines; i++)
            {
                if (top[i] - spallEdge > 0.27f) continue;
                float len = spall[i] = top[i] - spallEdge + r.Range(-0.02f, 0.02f), deep = 0.052f * size + r.Range(-0.006f, 0.008f);
                var f = new Cut(); f.Add(top[i] - len, 0f); f.Add(top[i] - len + 0.022f, deep); f.Add(top[i] + 0.01f, deep * 0.85f);
                fine[i].Add(f); coarse[i].Add(f);
                held[i].Add(top[i] - len); held[i].Add(top[i] - len + 0.022f);
            }
            for (int i = 0; i < Lines; i++)
                foreach (int j in new[] { (i + 1) % Lines, (i + Lines - 1) % Lines })
                    if (spall[i] > 0f && spall[j] == 0f) held[j].Add(top[i] - spall[i] + 0.011f);

            // every line is flush just under and over the paint, so no slanted triangle cuts in behind it
            for (int i = 0; i < Lines; i++) { held[i].Add(BandLow - 0.012f); held[i].Add(BandHigh + 0.012f); }

            // kicker joint over the pad, and the line where the second pour began
            var kicker = new Cut(); kicker.Add(0.181f, 0f); kicker.Add(0.19f, 0.009f); kicker.Add(0.199f, 0f);
            float pourAt = 2.45f + r.Range(-0.06f, 0.06f);
            var pour = new Cut(); pour.Add(pourAt - 0.005f, 0f); pour.Add(pourAt + 0.005f, 0.0032f); pour.Add(H + 1f, 0.0032f);

            // ---- pocks, together on two faces that meet, at the height a person is shot at
            var pocks = new List<Pock>();
            int face = r.Int(0, 4), want = r.Int(3, 6);
            for (int tries = 0; tries < 60 && pocks.Count < want; tries++)
            {
                int c = (face + (r.Chance(0.5f) ? 1 : 0)) & 3, i = c * 5 + 1 + r.Int(0, 4), j = (i + 1) % Lines;
                float y = r.Range(1.3f, Mathf.Min(2.9f, H - 0.65f)), radius = r.Range(0.02f, 0.036f);
                bool free = Mathf.Abs(y - pourAt) > PockHalf + 0.02f;
                for (int b = 0; b < 2 && free; b++)
                    if (y + PockHalf + 0.02f > lows[i, b] && y - PockHalf - 0.02f < highs[i, b] || y + PockHalf + 0.02f > lows[j, b] && y - PockHalf - 0.02f < highs[j, b]) free = false;
                if (y + PockHalf > Mathf.Min(top[i], top[j]) - 0.3f) free = false;
                foreach (var o in pocks)
                {
                    int apart = Mathf.Abs(o.Line - i);
                    if ((apart <= 1 || apart == Lines - 1) && Mathf.Abs(o.Y - y) < PockHalf * 2f + 0.015f) free = false;
                }
                if (free) pocks.Add(new Pock { Line = i, Y = y, Radius = radius, Deep = radius * r.Range(0.5f, 0.7f), Seed = r.Int(0, 1 << 20) });
            }
            pocks.Sort((p, q) => p.Y.CompareTo(q.Y));

            // ---- one line at one of four fineness steps
            Vector3 P(int i, float y, int tier)
            {
                int c = i / 5, j = i % 5;
                float x = j == 0 ? a : j == 1 ? a - Bevel : j == 2 ? a * 0.42f : j == 3 ? 0f : -a * 0.42f, z = j == 0 ? a - Bevel : a;
                float into = 0f;
                if (tier == 0) { foreach (var f in fine[i]) into = Mathf.Max(into, f.At(y)); into = Mathf.Max(into, kicker.At(y)) + pour.At(y); foreach (var f in shift[i]) x += f.At(y); }
                else if (tier == 1) foreach (var f in coarse[i]) into = Mathf.Max(into, f.At(y));
                else if (tier == 2 && far[i] != null) into = far[i].At(y);
                if (j < 2) x -= into;
                z -= into;
                return Quarter3(c, x, y, z);
            }
            Vector3[] Line(int i, int tier, float thin)
            {
                var ys = new List<float> { 0f, top[i] };
                var keep = new List<float>();
                void Knots(Cut f, bool hold) { foreach (var k in f.K) if (k.x > 0.004f && k.x < top[i] - 0.006f) { ys.Add(k.x); if (hold) keep.Add(k.x); } }
                if (tier == 0)
                {
                    foreach (var f in fine[i]) Knots(f, false);
                    Knots(kicker, true); Knots(pour, true);
                    foreach (float y in held[i]) if (y > 0.004f && y < top[i] - 0.006f) { ys.Add(y); keep.Add(y); }
                    foreach (var p in pocks)
                    {
                        if (p.Line != i && (p.Line + 1) % Lines != i) continue;
                        ys.RemoveAll(y => y > p.Y - PockHalf - 0.004f && y < p.Y + PockHalf + 0.004f && !keep.Contains(y));
                        ys.Add(p.Y - PockHalf); ys.Add(p.Y + PockHalf); keep.Add(p.Y - PockHalf); keep.Add(p.Y + PockHalf);
                    }
                }
                else if (tier == 1)
                {
                    foreach (var f in coarse[i]) Knots(f, false);
                    foreach (float y in held[i]) if (y > 0.004f && y < top[i] - 0.006f) { ys.Add(y); keep.Add(y); }
                }
                else if (tier == 2 && far[i] != null) Knots(far[i], true);
                ys.Sort();
                for (int k = ys.Count - 2; k >= 0; k--) if (ys[k + 1] - ys[k] < 0.0015f && !keep.Contains(ys[k + 1])) ys.RemoveAt(k + 1);
                for (int k = ys.Count - 2; k >= 0; k--) if (ys[k + 1] - ys[k] < 1e-5f) ys.RemoveAt(k + 1);
                var p3 = new Vector3[ys.Count];
                for (int k = 0; k < p3.Length; k++) p3[k] = P(i, ys[k], tier);
                var thinned = DetailLoft.Thin(p3, thin);
                if (keep.Count == 0 || thinned.Length == p3.Length) return thinned;
                var line = new List<Vector3>(p3.Length);
                for (int k = 0, t = 0; k < p3.Length; k++)
                {
                    bool kept = t < thinned.Length && thinned[t].y == p3[k].y;
                    if (kept) t++;
                    if (kept || keep.Contains(ys[k])) line.Add(p3[k]);
                }
                return line.ToArray();
            }
            // which lines a level has: the middle lines go first, then all but one line a corner
            bool Has(int i, float e) => !(e > 0.02f && i % 5 != 0 || e > 0.009f && i % 5 == 3);
            int Tier(float e) => e < 0.006f ? 0 : e < 0.02f ? 1 : e < 0.03f ? 2 : 3;

            s.Begin(DetailMat.Concrete, shadow: true);
            var rc = new DetailRng(h.Seed, 7);
            int capSeed = rc.Int(0, 1 << 20);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l), thin = Mathf.Max(0.0028f, e * 0.6f);
                int tier = Tier(e);
                var lines = new List<Vector3[]>(); var ids = new List<int>();
                for (int i = 0; i < Lines; i++) if (Has(i, e)) { lines.Add(Line(i, tier, thin)); ids.Add(i); }
                var ring = new List<Vector3>();
                for (int i = 0; i < lines.Count; i++)
                {
                    var p = lines[i]; var q = lines[(i + 1) % lines.Count];
                    Vector3 o = p[0] + q[0]; o.y = 0f;
                    int from = 0, into = 0;
                    if (tier == 0)
                        foreach (var k in pocks)
                        {
                            if (k.Line != ids[i]) continue;
                            int p0 = Find(p, k.Y - PockHalf), p1 = Find(p, k.Y + PockHalf), q0 = Find(q, k.Y - PockHalf), q1 = Find(q, k.Y + PockHalf);
                            if (p0 < from || q0 < into || p1 < 0 || q1 < 0) continue;
                            Stretch(s, p, from, p0, q, into, q0, o);
                            Hole(s, k, p, p0, p1, q, q0, q1, o);
                            from = p1; into = q1;
                        }
                    Stretch(s, p, from, p.Length - 1, q, into, q.Length - 1, o);
                    ring.Add(p[p.Length - 1]);
                }
                if (e > 0.009f) DetailLoft.Cap(s, ring, Vector3.up, false);
                else Broken(s, ring, a, capSeed);
            }
            static int Find(Vector3[] p, float y) { for (int k = 0; k < p.Length; k++) if (Mathf.Abs(p[k].y - y) < 1e-4f) return k; return -1; }

            // ---- the pad it stands on, the slab of cover that lies against it, and what else came off
            var pad = new DetailRng(h.Seed, 11);
            float padHalf = a + 0.13f;
            Pad(s, padHalf, ref pad);
            {
                Vector3 c = Quarter3(other, pad.Range(-0.08f, 0.08f), 0.064f, padHalf + 0.074f);
                Quaternion q = Quaternion.Euler(0f, -90f * other + pad.Range(-9f, 9f), 0f) * Quaternion.Euler(28f, 0f, pad.Range(-3f, 3f)) * Quaternion.Euler(-90f, 0f, 0f);
                Vector3 w = h.World(s.At.MultiplyPoint3x4(c));
                if (map == null || Mathf.Abs(map.FloorAt(w + Vector3.up * 0.1f) - (w.y - 0.064f)) < 0.05f)
                    Slab(s, c, q, 0.046f, new[] { new Vector2(-0.15f, -0.085f), new Vector2(-0.02f, -0.09f), new Vector2(0.13f, -0.07f), new Vector2(0.15f, 0.02f), new Vector2(0.085f, 0.06f),
                        new Vector2(0.06f, 0.09f), new Vector2(-0.11f, 0.082f), new Vector2(-0.135f, 0.02f) });
            }
            for (int heap = 0; heap < 2; heap++)
            {
                int c = heap == 0 ? corner : other;
                for (int i = 0; i < 5; i++)
                {
                    float big = i == 0 ? pad.Range(0.1f, 0.13f) : Mathf.Lerp(0.04f, 0.11f, pad.Next() * pad.Next());
                    float u = pad.Range(-0.2f, 0.42f), v = pad.Range(0.04f, 0.4f) * (1f - Mathf.Abs(u) * 0.7f);
                    Vector2 g = pad.Chance(0.5f) ? Quarter(c, a + u, padHalf + v) : Quarter(c, padHalf + v, a + u);
                    Rubble(h, map, s, new Vector3(g.x, 0f, g.y), big, ref pad);
                }
            }
            for (int i = 0; i < 6; i++)
            {
                float big = pad.Range(0.03f, 0.06f);
                Vector2 g = Quarter(pad.Int(0, 4), pad.Range(-padHalf, padHalf), padHalf + big * 0.45f);
                Rubble(h, map, s, new Vector3(g.x, 0f, g.y), big, ref pad);
            }

            // ---- the cage: bars of 20 mm, links of 8 mm every 200 mm, seen where the corners are gone
            var steel = new DetailRng(h.Seed, 13);
            s.Mat(DetailMat.Rust);
            float barAt = a - BarIn, linkAt = a - LinkIn;
            for (int b = 0; b < (second ? 2 : 1); b++)
            {
                int k = b == 0 ? corner : other, edge = k * 5;
                float lo = Mathf.Min(lows[edge, b], lows[edge + 1, b]), hi = Mathf.Max(highs[edge, b], highs[edge + 1, b]), bow = b == 0 ? 0.028f : 0.01f;
                var bar = new Vector3[5];
                for (int i = 0; i < 5; i++)
                {
                    float t = i / 4f, y = Mathf.Lerp(lo - 0.06f, hi + 0.06f, t), out1 = bow * 0.7071f * (i == 0 || i == 4 ? 0f : i == 2 ? 1f : 0.62f);
                    bar[i] = Quarter3(k, barAt + out1, y, barAt + out1);
                }
                DetailKit.Tube(s, bar, 0.010f, 0.1f, false, 6);
                int n = 0;
                for (float y = Mathf.Ceil((lo + 0.06f) / 0.2f) * 0.2f; y < hi - 0.05f; y += 0.2f, n++)
                {
                    float y0 = y + steel.Range(-0.012f, 0.012f), y1 = y + steel.Range(-0.012f, 0.012f);
                    Vector3 from = Quarter3(k, 0f, y0, linkAt), turn = Quarter3(k, linkAt, y, linkAt), to = Quarter3(k, linkAt, y1, 0f);
                    if (b == 0 && n == 1)
                        // one link is torn: a leg ends early and its end is pulled out and down
                        DetailKit.Tube(s, new[] { from, turn, Quarter3(k, linkAt, y - 0.008f, 0.118f), Quarter3(k, linkAt + 0.026f, y - 0.045f, 0.088f) }, 0.0048f, 0.022f, true, 5);
                    else DetailKit.Tube(s, new[] { from, turn, to }, 0.0048f, 0.022f, false, 5);
                    if (b == 0 && n == 2 || b == 1 && n == 0)
                        // the closing hook of the link, bent back into the core
                        DetailKit.Tube(s, new[] { Quarter3(k, linkAt - 0.03f, y - 0.009f, linkAt), Quarter3(k, linkAt, y - 0.011f, linkAt - 0.002f), Quarter3(k, linkAt - 0.056f, y - 0.034f, linkAt - 0.058f) }, 0.0048f, 0.014f, true, 5);
                }
            }
            // the bars that stand out of the break, one of them bent right over
            int hard = steel.Int(0, 4) * 2;
            float best = -9f;
            for (int i = 0; i < 4; i++) { Vector2 g = Quarter(i, 1f, 1f); float side = Vector2.Dot(g, dir) + steel.Range(0f, 0.6f); if (side > best) { best = side; hard = i * 2; } }
            for (int i = 0; i < 8; i++)
            {
                Vector2 o = (i & 1) == 0 ? Quarter(i >> 1, barAt, barAt) : Quarter(i >> 1, 0f, barAt);
                if ((i & 1) == 1 && steel.Chance(0.3f)) continue;
                float break1 = TopAt(o.x, o.y), up = steel.Range(0.2f, 0.56f), lean = i == hard ? steel.Range(100f, 118f) : steel.Range(0f, 1f) * steel.Range(0f, 66f);
                if (i == hard) up = steel.Range(0.36f, 0.5f);
                float turn = fall + steel.Range(-0.7f, 0.7f), sin = Mathf.Sin(lean * Mathf.Deg2Rad), cos = Mathf.Cos(lean * Mathf.Deg2Rad), tail = up * 0.55f + 0.04f;
                Vector3 p = new Vector3(o.x, break1 - 0.14f, o.y), q = new Vector3(o.x + steel.Range(-0.012f, 0.012f), break1 + up * 0.55f, o.y + steel.Range(-0.012f, 0.012f));
                Vector3 end = q + new Vector3(Mathf.Cos(turn) * sin, cos, Mathf.Sin(turn) * sin) * tail;
                DetailKit.Tube(s, new[] { p, q, end }, 0.010f, 0.06f, true, 6);
            }
            {
                // a link of the top is left open on the low side, one end hanging out
                int low = 0; float least = 9f;
                for (int c = 0; c < 4; c++) if (top[c * 5] < least) { least = top[c * 5]; low = c; }
                float y = Mathf.Min(top[low * 5 + 1], Mathf.Min(top[(low * 5 + 19) % Lines], top[low * 5 + 3])) - steel.Range(0.035f, 0.07f);
                DetailKit.Tube(s, new[] { Quarter3(low, -0.06f, y + 0.012f, linkAt - 0.012f), Quarter3(low, linkAt, y, linkAt), Quarter3(low, linkAt + 0.004f, y - 0.01f, 0.02f),
                    Quarter3(low, linkAt + 0.055f, y - 0.052f, -0.015f), Quarter3(low, linkAt + 0.082f, y - 0.118f, -0.028f) }, 0.0048f, 0.022f, true, 5);
            }

            if (h.Materials.Length > 2) Band(h, s, at, a, P);
            s.End();
        }

        /// <summary>The pad under the post: its top edge broken all round and its corners knocked off. From 18 m on a plain block.</summary>
        private static void Pad(DetailSink s, float half, ref DetailRng r)
        {
            const int Each = 5, N = Each * 4;
            const float Top = 0.115f, Foot = -0.04f;
            var rim = new Vector3[N]; var lip = new Vector3[N]; var low = new Vector3[N];
            for (int i = 0; i < N; i++)
            {
                int side = i / Each, k = i % Each;
                float cut = r.Chance(0.3f) ? r.Range(0.045f, 0.085f) : r.Range(0.012f, 0.026f);
                // along this side from one cut corner to the next
                float x = k == 0 ? half - cut : k == Each - 1 ? cut - half : half - 2f * half * (k + r.Range(-0.3f, 0.3f)) / (Each - 1);
                float back = r.Chance(0.25f) ? r.Range(0.015f, 0.032f) : r.Range(0f, 0.006f);
                if (k == 0 || k == Each - 1) back = Mathf.Min(back, cut * 0.4f);      // or the outline folds at the corner
                float bite = r.Chance(0.3f) ? r.Range(0.026f, 0.042f) : r.Range(0.008f, 0.018f);
                low[i] = Quarter3(side, x, Foot, half - back);
                rim[i] = Quarter3(side, x, Top - bite * r.Range(0.7f, 1.2f), half - back);
                lip[i] = Quarter3(side, x * (1f - bite / half), Top, half - back - bite);
            }
            var flat = new Vector2[N];
            for (int i = 0; i < N; i++) flat[i] = new Vector2(lip[i].x, lip[i].z);
            var top = DetailKit.Triangulate(flat);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                if (s.Error(l) > 0.006f)
                {
                    DetailKit.One(s, l, new Vector3(0f, (Top + Foot) * 0.5f, 0f), new Vector3(half * 2f - 0.02f, Top - Foot, half * 2f - 0.02f), Quaternion.identity, Faces.Bottom);
                    continue;
                }
                for (int i = 0; i + 2 < top.Count; i += 3) s.Tri(lip[top[i]], lip[top[i + 1]], lip[top[i + 2]], Vector3.up);
                for (int i = 0; i < N; i++)
                {
                    int j = (i + 1) % N;
                    // the outline runs one way round, so outward follows from the edge, also where it folds in
                    Vector3 d = low[j] - low[i], away = new Vector3(d.z, 0f, -d.x).normalized;
                    Out(rim[i], rim[j], lip[j], away + Vector3.up); Out(rim[i], lip[j], lip[i], away + Vector3.up);
                    Out(low[i], low[j], rim[j], away); Out(low[i], rim[j], rim[i], away);
                }
            }
            void Out(Vector3 a, Vector3 b, Vector3 c, Vector3 way)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-14f) return;
                if (Vector3.Dot(n, way) < 0f) n = -n;
                s.Tri(a, b, c, n);
            }
        }

        /// <summary>A broken lump at the foot, only where it is more than a few pixels (to 18 m); none where the ground is lower or higher there.</summary>
        private static void Rubble(DetailHost h, DetailMap map, DetailSink s, Vector3 at, float big, ref DetailRng r)
        {
            var c = new Vector3[8];
            Quaternion q = Quaternion.Euler(r.Range(-18f, 18f), r.Range(0f, 360f), r.Range(-18f, 18f));
            float lx = r.Range(0.75f, 1.4f), ly = r.Range(0.45f, 0.8f);
            for (int i = 0; i < 8; i++)
            {
                float top = (i & 2) != 0 ? 1f : 0f, k = 0.5f - top * r.Range(0f, 0.3f);
                c[i] = q * new Vector3((i & 1) == 0 ? -k * lx : k * lx, (top - 0.5f) * ly - top * r.Range(0f, 0.22f), (i & 4) == 0 ? -k : k * r.Range(0.4f, 1f)) * big;
            }
            Vector3 w = h.World(s.At.MultiplyPoint3x4(at));
            float floor = map != null ? map.FloorAt(w + Vector3.up * 0.1f) : w.y;
            if (Mathf.Abs(floor - w.y) > 0.07f) return;
            for (int i = 0; i < 4 && map != null; i++)
                if (Mathf.Abs(map.FloorAt(w + new Vector3((i & 1) * 0.3f - 0.15f, 0.1f, (i >> 1) * 0.3f - 0.15f)) - floor) > 0.05f) return;
            at.y += floor - w.y + big * 0.22f;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || s.Error(l) > 0.006f) continue;
                Face(0, 1, 3, 2); Face(4, 5, 7, 6); Face(0, 4, 6, 2); Face(1, 5, 7, 3); Face(2, 3, 7, 6);
            }
            void Face(int i, int j, int k, int m) { Half(i, j, k); Half(i, k, m); }
            void Half(int i, int j, int k)
            {
                Vector3 n = Vector3.Cross(c[j] - c[i], c[k] - c[i]);
                if (n.sqrMagnitude < 1e-14f) return;
                if (Vector3.Dot(n, c[i] + c[j] + c[k]) < 0f) n = -n;
                s.Tri(at + c[i], at + c[j], at + c[k], n);
            }
        }

        /// <summary>A flat broken piece lying on an edge: its top and its sides, only to 18 m. The outline goes round without a fold back.</summary>
        private static void Slab(DetailSink s, Vector3 c, Quaternion q, float thick, Vector2[] o)
        {
            Vector3 At(int i, float side) => c + q * new Vector3(o[i].x, o[i].y, side * thick * 0.5f);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || s.Error(l) > 0.006f) continue;
                for (int i = 1; i + 1 < o.Length; i++) s.Tri(At(0, 1f), At(i, 1f), At(i + 1, 1f), q * Vector3.forward);
                for (int i = 0; i < o.Length; i++)
                {
                    int j = (i + 1) % o.Length;
                    Vector2 g = o[j] - o[i];
                    s.Quad(At(i, -1f), At(j, -1f), At(j, 1f), At(i, 1f), q * new Vector3(g.y, -g.x, 0f));
                }
            }
        }

        /// <summary>Joins a stretch of two lines of the post, flat faced.</summary>
        private static void Stretch(DetailSink s, Vector3[] p, int p0, int p1, Vector3[] q, int q0, int q1, Vector3 outside)
        {
            if (p1 <= p0 && q1 <= q0) return;
            var a = new Vector3[p1 - p0 + 1]; var b = new Vector3[q1 - q0 + 1];
            Array.Copy(p, p0, a, 0, a.Length); Array.Copy(q, q0, b, 0, b.Length);
            DetailLoft.Strip(s, a, b, 1, outside, false);
        }

        /// <summary>The window between two lines with a hole in it: the face round a crooked rim, and the flat facets down to the deepest point.</summary>
        private static void Hole(DetailSink s, Pock k, Vector3[] p, int p0, int p1, Vector3[] q, int q0, int q1, Vector3 outside)
        {
            Vector3 a0 = p[p0], a1 = p[p1], b0 = q[q0], b1 = q[q1];
            Vector3 n = outside.normalized, run = b0 - a0; run.y = 0f;
            float wide = Mathf.Max(0.03f, run.magnitude), tall = a1.y - a0.y;
            // the face this window lies on
            n = Vector3.Cross(Vector3.up, run.normalized); if (Vector3.Dot(n, outside) < 0f) n = -n;
            Vector3 At(Vector2 m) { float u = m.x / wide + 0.5f, v = m.y / tall + 0.5f; return Vector3.Lerp(Vector3.Lerp(a0, b0, u), Vector3.Lerp(a1, b1, u), v); }
            var rng = new DetailRng(k.Seed);
            const int Sides = 7;
            var rim = new Vector2[Sides];
            int pulled = rng.Int(0, Sides);
            float start = rng.Range(0f, 1f), mx = wide * 0.5f - 0.006f, my = tall * 0.5f - 0.01f;
            for (int i = 0; i < Sides; i++)
            {
                float w = (i + start + rng.Range(-0.22f, 0.22f)) * Mathf.PI * 2f / Sides, rad = k.Radius * rng.Range(0.72f, 1.22f) * (i == pulled ? 1.6f : 1f);
                rim[i] = new Vector2(Mathf.Clamp(Mathf.Cos(w) * rad, -mx, mx), Mathf.Clamp(Mathf.Sin(w) * rad, -my, my));
            }
            var box = new[] { new Vector2(wide * 0.5f, tall * 0.5f), new Vector2(-wide * 0.5f, tall * 0.5f), new Vector2(-wide * 0.5f, -tall * 0.5f), new Vector2(wide * 0.5f, -tall * 0.5f) };
            static float Angle(Vector2 v) { float w = Mathf.Atan2(v.y, v.x); return w < 0f ? w + Mathf.PI * 2f : w; }
            var order = new List<Vector2>(rim);
            order.Sort((x, y) => Angle(x).CompareTo(Angle(y)));
            // walk round both rings by angle: the face between window and rim
            int o = 0;
            float first = Angle(box[0]);
            for (int i = 1; i < Sides; i++) if (Mathf.Abs(Angle(order[i]) - first) < Mathf.Abs(Angle(order[o]) - first)) o = i;
            float Turned(float w) { float d = w - first; while (d < -Mathf.PI) d += Mathf.PI * 2f; while (d < 0f && d > -1e-4f) d += Mathf.PI * 2f; return d; }
            float from = Turned(Angle(order[o]));
            float Rim(int i) { float d = Angle(order[(o + i) % Sides]) - first; while (d - from < -1e-4f) d += Mathf.PI * 2f; while (d - from >= Mathf.PI * 2f - 1e-4f) d -= Mathf.PI * 2f; return i >= Sides ? from + Mathf.PI * 2f : d; }
            float Corner(int i) { float d = Angle(box[i % 4]) - first; if (d < -1e-4f) d += Mathf.PI * 2f; return i >= 4 ? Mathf.PI * 2f : d; }
            void Flat(Vector3 x, Vector3 y, Vector3 z)
            {
                Vector3 g = Vector3.Cross(y - x, z - x);
                if (g.sqrMagnitude < 1e-13f) return;
                if (Vector3.Dot(g, n) < 0f) g = -g;
                s.Tri(x, y, z, g);
            }
            int bi = 0, ri = 0;
            while (bi < 4 || ri < Sides)
            {
                Vector3 c = At(box[bi % 4]), d = At(order[(o + ri) % Sides]);
                if (ri >= Sides || bi < 4 && Corner(bi + 1) <= Rim(ri + 1)) { Flat(c, At(box[(bi + 1) % 4]), d); bi++; }
                else { Flat(c, At(order[(o + ri + 1) % Sides]), d); ri++; }
            }
            Vector3 bottom = At(new Vector2(rng.Range(-0.3f, 0.3f), rng.Range(-0.3f, 0.3f)) * k.Radius) - n * k.Deep;
            for (int i = 0; i < Sides; i++) Flat(At(order[i]), At(order[(i + 1) % Sides]), bottom);
        }

        /// <summary>The broken end of the post: the outline, an inner ring that stands up and down, and one point in the middle.</summary>
        private static void Broken(DetailSink s, List<Vector3> ring, float a, int seed)
        {
            const int Inner = 9;
            var r = new DetailRng(seed);
            static float Angle(Vector3 v) { float w = Mathf.Atan2(v.z, v.x); return w < 0f ? w + Mathf.PI * 2f : w; }
            int n = ring.Count, first = 0;
            for (int i = 1; i < n; i++) if (Angle(ring[i]) < Angle(ring[first])) first = i;
            Vector3 Out(int i) => ring[(first + i) % n];
            var inner = new Vector3[Inner];
            Vector3 mid = Vector3.zero;
            for (int k = 0; k < Inner; k++)
            {
                float w = (k + 0.5f + r.Range(-0.3f, 0.3f)) * Mathf.PI * 2f / Inner, x = Mathf.Cos(w), z = Mathf.Sin(w);
                float far = a * r.Range(0.5f, 0.68f) / Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)), y = 0f, sum = 0f;
                var p = new Vector3(x * far, 0f, z * far);
                for (int i = 0; i < n; i++) { float d = (new Vector2(ring[i].x, ring[i].z) - new Vector2(p.x, p.z)).sqrMagnitude + 0.001f, g = 1f / (d * d); y += ring[i].y * g; sum += g; }
                p.y = y / sum + r.Range(-0.045f, 0.06f);
                inner[k] = p; mid += p / Inner;
            }
            mid.x += r.Range(-0.04f, 0.04f); mid.z += r.Range(-0.04f, 0.04f); mid.y += r.Range(-0.04f, 0.05f);
            void Flat(Vector3 x, Vector3 y, Vector3 z)
            {
                Vector3 g = Vector3.Cross(y - x, z - x);
                if (g.sqrMagnitude < 1e-13f) return;
                if (g.y < 0f) g = -g;
                s.Tri(x, y, z, g);
            }
            int o = 0, m = 0;
            while (o < n || m < Inner)
            {
                float next = o < n ? (o + 1 < n ? Angle(Out(o + 1)) : Angle(Out(0)) + Mathf.PI * 2f) : 99f;
                float its = m < Inner ? (m + 1 < Inner ? Angle(inner[m + 1]) : Angle(inner[0]) + Mathf.PI * 2f) : 99f;
                if (next <= its) { Flat(Out(o), Out(o + 1), inner[m % Inner]); o++; }
                else { Flat(Out(o), inner[(m + 1) % Inner], inner[m % Inner]); m++; }
            }
            for (int k = 0; k < Inner; k++) Flat(inner[k], inner[(k + 1) % Inner], mid);
        }

        /// <summary>The painted band of the range: stripes that run one way all round, a little off the faces, with paint knocked off along one
        /// stretch of its lower edge and one of its upper edge.</summary>
        private static void Band(DetailHost h, DetailSink s, Vector2[] at, float a, Func<int, float, int, Vector3> P)
        {
            var r = new DetailRng(h.Seed, 17);
            var run = new float[Lines + 1];
            for (int i = 0; i < Lines; i++) run[i + 1] = run[i] + (at[(i + 1) % Lines] - at[i]).magnitude;
            // the picture has two pairs of stripes to one unit: whole pairs round the post, each stripe about 100 mm
            float scale = Mathf.Round(run[Lines] / 0.283f) * 0.5f / run[Lines];
            // the two edges of the paint: how far it is knocked back, at each line and at two places between it and the next
            const int Between = 3;
            var low = new float[Lines * Between]; var high = new float[Lines * Between];
            int face = r.Int(0, 4);
            for (int patch = 0; patch < 2; patch++)
            {
                int first = ((face + patch * (1 + r.Int(0, 3))) & 3) * 5 + 1 + r.Int(0, 3), count = r.Int(2, 4) * Between;
                var edge = patch == 0 ? low : high;
                // never over 40 mm of the 220, or the band reads as a painted shape
                for (int k = 1; k < count; k++) edge[(first * Between + k) % edge.Length] = (k & 1) == 0 ? r.Range(0.016f, 0.04f) : r.Range(0.003f, 0.026f);
            }
            s.Mat(DetailMat.Host3);
            s.Uv(new Vector2(scale, scale), default);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l), out1 = Mathf.Clamp(e * 0.8f, 0.0022f, 0.024f);
                bool near = e < 0.006f;
                var ids = new List<int>();
                for (int i = 0; i < Lines; i++) if (!(e > 0.02f && i % 5 != 0 || e > 0.009f && i % 5 == 3)) ids.Add(i);
                Vector3 Q(int i, float height)
                {
                    Vector3 p = P(i, height, 3);
                    if (Mathf.Abs(Mathf.Abs(at[i].x) - a) < 0.03f) p.x += Mathf.Sign(at[i].x) * out1;
                    if (Mathf.Abs(Mathf.Abs(at[i].y) - a) < 0.03f) p.z += Mathf.Sign(at[i].y) * out1;
                    return p;
                }
                for (int m = 0; m < ids.Count; m++)
                {
                    int i = ids[m], j = ids[(m + 1) % ids.Count];
                    float u0 = run[i], u1 = m + 1 == ids.Count ? run[Lines] : run[j];
                    Vector3 along = Q(j, BandLow) - Q(i, BandLow), n = Vector3.Cross(Vector3.up, along);
                    if (Vector3.Dot(n, Q(i, BandLow) + Q(j, BandLow) - new Vector3(0f, BandLow * 2f, 0f)) < 0f) n = -n;
                    void Cell(Vector3 p0, float y0, float x0, float top0, Vector3 p1, float y1, float x1, float top1)
                    {
                        int v0 = s.V(new Vector3(p0.x, y0, p0.z), n, new Vector2(x0, y0 - BandLow)), v1 = s.V(new Vector3(p1.x, y1, p1.z), n, new Vector2(x1, y1 - BandLow));
                        int v2 = s.V(new Vector3(p1.x, top1, p1.z), n, new Vector2(x1, top1 - BandLow)), v3 = s.V(new Vector3(p0.x, top0, p0.z), n, new Vector2(x0, top0 - BandLow));
                        s.Q(v0, v1, v2, v3);
                    }
                    Vector3 from = Q(i, BandLow), to = Q(j, BandLow);
                    bool whole = true;
                    for (int k = 0; k <= Between; k++) { int v = (i * Between + k) % low.Length; whole &= low[v] == 0f && high[v] == 0f; }
                    if (!near || whole) Cell(from, BandLow, u0, BandHigh, to, BandLow, u1, BandHigh);
                    else
                        for (int k = 0; k < Between; k++)
                        {
                            float t0 = k / (float)Between, t1 = (k + 1f) / Between;
                            int v = (i * Between + k) % low.Length, w = (v + 1) % low.Length;
                            Cell(Vector3.Lerp(from, to, t0), BandLow + low[v], Mathf.Lerp(u0, u1, t0), BandHigh - high[v], Vector3.Lerp(from, to, t1), BandLow + low[w], Mathf.Lerp(u0, u1, t1), BandHigh - high[w]);
                        }
                }
            }
        }
    }
}
