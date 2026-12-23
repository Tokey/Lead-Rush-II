using System.Collections.Generic;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// The timber shelters: the roofed plank walls, the timber posts and the roof. Frame of a roof: x across, +z toward the back wall,
    /// the water runs that way.
    /// </summary>
    internal sealed partial class DetailShelters
    {
        /// <summary>A plank wall of a shelter. Low cover walls that only stand near a roof keep their own drawing.</summary>
        private static bool Shed(DetailHost h) => h.Name.Contains("ShelterWall") || h.Name.Contains("ShedWall") || h.Name.StartsWith("Shelter", System.StringComparison.Ordinal);

        /// <summary>The way to the back of a roof, in its own space: toward the back wall, else away from the post.</summary>
        private static Vector3 Back(DetailHost roof, DetailMap map)
        {
            Vector3 at = default, post = default;
            float best = 1e9f, near = 1e9f;
            foreach (var o in map.Near(roof.Centre, 2.6f))
            {
                Vector3 p = roof.Local(o.Centre);
                float d = p.x * p.x + p.z * p.z;
                if (Planks(o) && o.Name.Contains("Back") && d < best) { best = d; at = p; }
                if (Post(o) && d < near) { near = d; post = -p; }
            }
            if (best > 1e8f) at = near < 1e8f ? new Vector3(0f, 0f, post.z) : Vector3.forward;
            return Mathf.Abs(at.x) / roof.Size.x > Mathf.Abs(at.z) / roof.Size.z ? new Vector3(Mathf.Sign(at.x), 0f, 0f) : new Vector3(0f, 0f, at.z < 0f ? -1f : 1f);
        }

        /// <summary>A length of a longer board: the picture of the wood goes on where it is split behind a stud. <paramref name="full"/>: half the
        /// length of the whole board, <paramref name="off"/>: middle of this length from the middle of the board. <paramref name="pastLeft"/>,
        /// <paramref name="pastRight"/>: how far an end sticks out past the wall; from level 2 on it is cut back to the wall.</summary>
        private static void Run(DetailSink s, Vector3 c, Quaternion q, Vector3 size, int seed, float full, float off, float jag, Faces skip, float cut = 0.0025f, int last = 9, float pastLeft = 0f, float pastRight = 0f, Faces sawnOff = Faces.None)
        {
            c -= q * Vector3.forward * (size.z * 0.5f);
            Vector3 h = size * 0.5f;
            for (int l = 0; l < s.Levels && l <= last; l++)
            {
                float e = s.Error(l);
                if (size.y < e * 0.6f || !s.Level(l)) return;
                Faces no = skip | (size.z < e * 0.9f ? Faces.Ends | Faces.Top | Faces.Bottom : size.z < e * 2.2f && (skip & Faces.Back) != 0 ? Faces.Ends : Faces.None);
                // far off no end sticks out, so nothing is seen from behind
                float inL = 0f, inR = 0f;
                if (l >= 2 && (pastLeft > 0f || pastRight > 0f)) { inL = pastLeft; inR = pastRight; no |= Faces.Back | Faces.Ends; }
                var r = new DetailRng(seed, DetailRng.Hash(17, Mathf.RoundToInt(off * 100f)));
                WoodGrain(s, seed, full, h.y, size.z, false);
                float j = jag > e ? jag : 0f, k = cut > e ? cut : 0f;
                Shape(s, c, q, size, ref r, no, (skip & Faces.Left) == 0 ? j : 0f, (skip & Faces.Right) == 0 ? j : 0f, k, inL, inR, off);
                // the end of a length is only seen when the next length has been shot away
                if (l == 0 && sawnOff != Faces.None)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if ((sawnOff & (side < 0 ? Faces.Left : Faces.Right)) == 0) continue;
                        Vector3 nn = q * new Vector3(side, 0f, 0f), at = c + q * new Vector3(side * h.x, 0f, 0f), up = q * new Vector3(0f, h.y, 0f), deep = q * new Vector3(0f, 0f, h.z);
                        float u = side * h.x + off;
                        s.Q(s.V(at - up + deep, nn, new Vector2(u, -h.y)), s.V(at + up + deep, nn, new Vector2(u, h.y)), s.V(at + up - deep, nn, new Vector2(u + side * size.z, h.y)), s.V(at - up - deep, nn, new Vector2(u + side * size.z, -h.y)));
                    }
            }
        }

        /// <summary>The faces of a sawn piece round its middle <paramref name="c"/>, +z of <paramref name="q"/> its face. <paramref name="jl"/>,
        /// <paramref name="jr"/>: how uneven its ends are.</summary>
        private static void Shape(DetailSink s, Vector3 c, Quaternion q, Vector3 size, ref DetailRng r, Faces no, float jl, float jr, float k, float inL, float inR, float off)
        {
            Vector3 h = size * 0.5f;
            bool L = (no & Faces.Left) == 0, R = (no & Faces.Right) == 0, B = (no & Faces.Bottom) == 0, T = (no & Faces.Top) == 0;
            Vector3 a = new Vector3(-h.x + inL + jl * r.Next(), -h.y, h.z), b = new Vector3(h.x - inR - jr * r.Next(), -h.y, h.z), d = new Vector3(h.x - inR - jr * r.Next(), h.y, h.z), g = new Vector3(-h.x + inL + jl * r.Next(), h.y, h.z);
            Vector3 fa = a + new Vector3(L ? k : 0f, B ? k : 0f, 0f), fb = b + new Vector3(R ? -k : 0f, B ? k : 0f, 0f), fd = d + new Vector3(R ? -k : 0f, T ? -k : 0f, 0f), fg = g + new Vector3(L ? k : 0f, T ? -k : 0f, 0f);
            Vector3 deep = new Vector3(0f, 0f, -size.z), dn = new Vector3(0f, 0f, -k);
            Face(fa, fb, fd, fg, Vector3.forward);
            if ((no & Faces.Back) == 0) Face(a + deep, b + deep, d + deep, g + deep, Vector3.back);
            if (B) Side(a, b, fa, fb, Vector3.down);
            if (T) Side(d, g, fd, fg, Vector3.up);
            if (R) Side(b, d, fb, fd, Vector3.right);
            if (L) Side(g, a, fg, fa, Vector3.left);

            void Side(Vector3 p, Vector3 o, Vector3 fp, Vector3 fo, Vector3 n)
            {
                Face(p + deep, o + deep, o + (k > 0f ? dn : Vector3.zero), p + (k > 0f ? dn : Vector3.zero), n);
                if (k > 0f) Face(p + dn, o + dn, fo, fp, n + Vector3.forward);
            }
            void Face(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n) => s.Q(V(p0, n), V(p1, n), V(p2, n), V(p3, n));
            int V(Vector3 p, Vector3 n)
            {
                float w = h.z - p.z;
                Vector2 uv = Mathf.Abs(n.z) > 0.9f ? new Vector2(p.x, p.y) : new Vector2(p.x + (Mathf.Abs(n.x) > 0.5f ? n.x * w : 0f), p.y + (Mathf.Abs(n.y) > 0.5f ? Mathf.Sign(n.y) * w : 0f));
                return s.V(c + q * p, q * n, new Vector2(uv.x + off, uv.y));
            }
        }

        /// <summary>Flat four corners in the black of a joint, on the levels <paramref name="from"/> to <paramref name="to"/>.</summary>
        private static void Black(DetailSink s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, int from = 0, int to = 9)
        {
            for (int l = from; l < s.Levels && l <= to; l++)
            {
                if (!s.Level(l)) continue;
                DetailWood.Dark(s, false);
                s.Q(s.V(a, n, default), s.V(b, n, default), s.V(c, n, default), s.V(d, n, default));
            }
        }

        private static void Head(DetailSink s, Vector3 at, Quaternion q, float d = 0.009f)
        {
            if (!s.Level(0)) return;
            s.Mat(DetailMat.Rust);
            DetailWood.Nail(s, at, q, d);
            s.Mat(DetailMat.Wood);
        }

        // ---------------------------------------------------------------- walls

        private static void ShedWall(DetailHost h, DetailMap map, DetailSink s, DetailRng r, float side, DetailHost roof)
        {
            float L = h.Length, H = h.Height, half = h.Thick * 0.5f;
            Rect In(float x0, float y0, float x1, float y1) => Rect.MinMaxRect(Mathf.Clamp(x0, 0f, L - 0.02f), Mathf.Clamp(y0, 0f, H - 0.02f), Mathf.Clamp(x1, 0.02f, L), Mathf.Clamp(y1, 0.02f, H));
            Vector3 P(float f, float x, float y, float z) => new Vector3(x, y, f * (half + z));
            Quaternion Q(float f, float turn) => (f > 0f ? Quaternion.identity : Turned) * Quaternion.AngleAxis(turn * f, Vector3.forward);
            Faces Low(float f) => f > 0f ? Faces.Left : Faces.Right;
            Faces High(float f) => f > 0f ? Faces.Right : Faces.Left;

            // the stud lines, the same for both faces
            int n = Mathf.Max(2, Mathf.RoundToInt(L / 0.6f));
            float pitch = (L - StudWide) / n;
            var xs = new float[n + 1];
            for (int i = 0; i <= n; i++) xs[i] = StudWide * 0.5f + i * pitch;
            var rows = new List<Vector2>();
            var cuts = new List<float>();

            // the ends of the lengths between two ends of a board: on the stud lines and half way between two, so that what is shot away
            // is open where the wall is open. The length that has come loose stays in one piece up to a stud.
            void Split(float a, float b, bool longLow = false, bool longHigh = false)
            {
                cuts.Clear(); cuts.Add(a);
                float at = a, end = b;
                if (longLow)
                {
                    float far = -1f;
                    foreach (float x in xs) if (x > a + 0.2f && x - a <= 1.3f && b - x > 0.2f) far = x;
                    if (far < 0f) { cuts.Add(b); return; }
                    cuts.Add(far); at = far;
                }
                if (longHigh)
                {
                    float far = -1f;
                    foreach (float x in xs) if (far < 0f && b - x <= 1.3f && b - x > 0.2f && x > at + 0.2f) far = x;
                    if (far < 0f) { cuts.Add(b); return; }
                    end = far;
                }
                while (end - at > 0.47f)
                {
                    float next = -1f;
                    for (int i = 0; i < xs.Length * 2 - 1; i++)
                    {
                        float x = (i & 1) == 0 ? xs[i / 2] : (xs[i / 2] + xs[i / 2 + 1]) * 0.5f;
                        if (x > at + 0.1f && x - at <= 0.47f && end - x > 0.1f) next = x;
                    }
                    if (next < 0f) break;
                    cuts.Add(next); at = next;
                }
                if (end < b) cuts.Add(end);
                cuts.Add(b);
            }

            Outer(side);
            Lining(-side);
            Frame(-side);
            Ends();
            if (L > 1.8f && r.Chance(0.55f)) Patch(h, s, ref r, side);

            // sawn cladding: every length nailed twice to every stud, ends by eye
            void Outer(float f)
            {
                float y = 0.008f, top = H - 0.004f;
                int row = 0;
                while (y < top - 0.05f)
                {
                    float w = r.Range(0.125f, 0.195f);
                    if (top - y - w < 0.09f) w = top - y;
                    rows.Add(new Vector2(y, w));
                    int seed = DetailRng.Hash(h.Seed, row * 16 + 1);
                    float t = r.Range(0.016f, 0.025f), gap = r.Range(0.004f, 0.010f), tilt = r.Bell() * 0.35f;
                    float a = -r.Range(0.004f, 0.026f), b = L + r.Range(0.004f, 0.026f);
                    bool first = row == 0, last = y + w > H - 0.03f;
                    if (last) tilt = 0f;
                    if (r.Chance(0.1f)) { if (r.Chance(0.5f)) a = r.Range(0.02f, 0.07f); else b = L - r.Range(0.02f, 0.07f); }
                    float joint = L > 1.8f && r.Chance(0.35f) ? xs[r.Int(1, n)] : 0f;
                    bool gone = !first && r.Chance(0.07f), loose = !first && !last && !gone && r.Chance(0.09f);
                    float shortA = 0f, shortB = 0f;
                    if (!first && !last && !gone && r.Chance(0.10f)) { if (r.Chance(0.5f)) shortA = r.Range(0.15f, 0.4f); else shortB = r.Range(0.15f, 0.4f); }
                    bool looseHigh = r.Chance(0.5f);
                    float tall = w - gap;
                    // the piece that broke off was made good with a thin board
                    if (shortA > 0f) { Board(f, a, a + shortA - 0.006f, y, tall, 0.006f, 0f, seed + 9, false, false, false); a += shortA; }
                    if (shortB > 0f) { Board(f, b - shortB + 0.006f, b, y, tall, 0.006f, 0f, seed + 10, false, false, false); b -= shortB; }
                    if (joint > a + 0.3f && joint < b - 0.3f)
                    {
                        Board(f, a, joint - 0.0015f, y, tall, gone ? 0.006f : t, tilt, seed, !gone, loose && !looseHigh, false);
                        Board(f, joint + 0.0015f, b, y, tall, gone ? 0.006f : r.Range(0.016f, 0.025f), last ? 0f : r.Bell() * 0.35f, seed + 5, !gone, false, loose && looseHigh);
                    }
                    else Board(f, a, b, y, tall, gone ? 0.006f : t, tilt, seed, !gone, loose && !looseHigh, loose && looseHigh);
                    y += w; row++;
                }
            }

            // one board between two real ends, in one or more lengths
            void Board(float f, float a, float b, float y, float tall, float t, float tilt, int seed, bool nailed, bool looseLow, bool looseHigh)
            {
                Split(a, b, looseLow, looseHigh);
                float full = (b - a) * 0.5f, mid = (a + b) * 0.5f, jag = (a > 0.1f || b < L - 0.1f) && b - a > 0.8f ? 0.035f : 0.004f;
                float slope = Mathf.Tan(tilt * Mathf.Deg2Rad);
                for (int k = 0; k + 1 < cuts.Count; k++)
                {
                    float x0 = cuts[k], x1 = cuts[k + 1], xm = (x0 + x1) * 0.5f, ym = y + tall * 0.5f + slope * (xm - mid);
                    bool end0 = k == 0, end1 = k + 2 == cuts.Count;
                    bool past = end0 && x0 < 0f || end1 && x1 > L;
                    Faces skip = (past ? Faces.None : Faces.Back) | (end0 ? Faces.None : Low(f)) | (end1 ? Faces.None : High(f));
                    Quaternion q = Q(f, tilt);
                    Vector3 c = P(f, xm, ym, t);
                    bool loose = looseLow && end0 || looseHigh && end1;
                    if (loose)
                    {
                        float lift = 0.022f, yaw = Mathf.Asin(lift / Mathf.Max(0.2f, x1 - x0)) * Mathf.Rad2Deg * (looseHigh ? -f : f);
                        q *= Quaternion.AngleAxis(yaw, Vector3.up);
                        c.z += f * lift * 0.5f;
                        skip &= ~Faces.Back;
                    }
                    s.Begin(DetailMat.Wood);
                    s.Fix(In(x0, y, x1, y + tall));
                    float outLow = end0 ? Mathf.Max(0f, -x0) : 0f, outHigh = end1 ? Mathf.Max(0f, x1 - L) : 0f;
                    Run(s, c, q, new Vector3(x1 - x0, tall, t), seed, full, (xm - mid) * f, jag, skip, pastLeft: f > 0f ? outLow : outHigh, pastRight: f > 0f ? outHigh : outLow, sawnOff: (end0 ? Faces.None : Low(f)) | (end1 ? Faces.None : High(f)));
                    // the gap over the board is a dark line
                    float over = Mathf.Max(x0, 0f), to = Mathf.Min(x1, L), z = 0.0008f;
                    if (y + tall < H - 0.02f) Black(s, P(f, over, y + tall - 0.003f, z), P(f, to, y + tall - 0.003f, z), P(f, to, y + tall + 0.012f, z), P(f, over, y + tall + 0.012f, z), new Vector3(0f, 0f, f), 0, 1);
                    if (nailed)
                    {
                        Vector3 X = q * Vector3.right * f, Y = q * Vector3.up;
                        for (int i = 0; i <= n; i++)
                        {
                            // where a board ends or is jointed on a stud both lengths are nailed
                            float x = xs[i];
                            if (x < x0 - 0.001f || x > x1 + 0.001f || !end0 && x < x0 + 0.001f) continue;
                            if (Mathf.Abs(x - x0) < 0.02f) x = x0 + 0.02f; else if (Mathf.Abs(x - x1) < 0.02f) x = x1 - 0.02f;
                            float jitter = ((DetailRng.Hash(seed, i) & 15) - 7.5f) * 0.0008f;
                            Vector3 at = c + X * (x - xm + jitter);
                            Head(s, at - Y * (tall * 0.27f), q);
                            Head(s, at + Y * (tall * 0.27f) + X * 0.004f, q);
                        }
                    }
                    s.End();
                }
            }

            // inside: the same boards seen from behind, thin, so the old face never shows between the studs
            void Lining(float f)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    Split(0f, L);
                    float y = rows[i].x, tall = rows[i].y - 0.006f;
                    for (int k = 0; k + 1 < cuts.Count; k++)
                    {
                        float x0 = cuts[k], x1 = cuts[k + 1], xm = (x0 + x1) * 0.5f;
                        s.Begin(DetailMat.Wood);
                        s.Fix(In(x0, y, x1, y + tall));
                        // behind the gap black
                        float e0 = Mathf.Max(0.008f, y), e1 = Mathf.Min(H - 0.008f, y + rows[i].y);
                        Black(s, P(f, x0, e0, 0.0008f), P(f, x1, e0, 0.0008f), P(f, x1, e1, 0.0008f), P(f, x0, e1, 0.0008f), new Vector3(0f, 0f, f), 0, 1);
                        Run(s, P(f, xm, y + tall * 0.5f, 0.006f), Q(f, 0f), new Vector3(x1 - x0, tall, 0.006f), h.Seed + 500 + i, L * 0.5f, (xm - L * 0.5f) * f, 0f, Faces.Back | Faces.Ends, 0f, 1);
                        s.End();
                    }
                }
                // from far the lining in one face
                for (int i = 0; i < n; i += 2)
                {
                    float x0 = i == 0 ? 0f : xs[i], x1 = i + 2 >= n ? L : xs[i + 2], xm = (x0 + x1) * 0.5f;
                    // in low bands, so what is shot away is open from this side too
                    int bands = Mathf.Max(1, Mathf.RoundToInt(H / 0.5f));
                    for (int k = 0; k < bands; k++)
                    {
                        float y0 = k == 0 ? 0.008f : H * k / bands, y1 = k == bands - 1 ? H - 0.008f : H * (k + 1) / bands;
                        s.Begin(DetailMat.Wood);
                        s.Fix(In(x0, y0, x1, y1));
                        for (int l = 2; l < s.Levels; l++)
                        {
                            if (!s.Level(l)) continue;
                            WoodGrain(s, h.Seed + 500 + i, (x1 - x0) * 0.5f, (y1 - y0) * 0.5f, 0.006f, true);
                            Vector3 nn = new Vector3(0f, 0f, f);
                            Vector2 Uv(float x, float y) => new Vector2(y - (y0 + y1) * 0.5f, x - xm);
                            s.Q(s.V(P(f, x0, y0, 0.006f), nn, Uv(x0, y0)), s.V(P(f, x1, y0, 0.006f), nn, Uv(x1, y0)), s.V(P(f, x1, y1, 0.006f), nn, Uv(x1, y1)), s.V(P(f, x0, y1, 0.006f), nn, Uv(x0, y1)));
                        }
                        s.End();
                    }
                }
            }

            // plates, studs, noggings and a brace, on the lining
            void Frame(float f)
            {
                const float lined = 0.006f, face = lined + Stud;
                float y0 = StudWide, y1 = H - StudWide, nog = H * r.Range(0.46f, 0.56f);
                Quaternion flat = Q(f, 0f), up = Q(f, 90f);
                for (int e = 0; e < 2; e++)
                    for (int k = 0; k < n; k += 2)
                    {
                        float a = k == 0 ? 0f : xs[k] + 0.001f, b = k + 2 >= n ? L : xs[k + 2] - 0.001f, y = e == 0 ? StudWide * 0.5f : H - StudWide * 0.5f;
                        s.Begin(DetailMat.Wood);
                        s.Fix(In(a, y - 0.08f, b, y + 0.08f));
                        // the head plate reaches the old face, so nothing is seen down a slot behind it
                        Wood(s, P(f, (a + b) * 0.5f, y, face), flat, new Vector3(b - a, StudWide, Stud + (e == 1 ? lined : 0f)), h.Seed + e * 40 + k, 0.002f);
                        s.End();
                    }
                for (int i = 0; i <= n; i++)
                {
                    float x = xs[i], lean = i == 0 || i == n ? 0f : r.Bell() * 0.006f, cut = nog + (i % 2 == 0 ? 0.09f : -0.07f);
                    for (int k = 0; k < 2; k++)
                    {
                        float a = k == 0 ? y0 : cut + 0.001f, b = k == 0 ? cut : y1;
                        s.Begin(DetailMat.Wood);
                        s.Fix(In(x - 0.08f, a, x + 0.08f, b));
                        Vector3 c = P(f, x + lean, (a + b) * 0.5f, face);
                        Wood(s, c, up, new Vector3(b - a, StudWide, Stud), h.Seed + i * 7, 0f, Faces.Back | Faces.Ends, 0.003f, full: (y1 - y0) * 0.5f, off: ((a + b) - (y0 + y1)) * 0.5f * f);
                        // two nails driven slant at the foot and the head
                        float at = k == 0 ? a + 0.032f : b - 0.032f;
                        Head(s, P(f, x + lean - 0.012f, at, face), flat);
                        Head(s, P(f, x + lean + 0.012f, at + (k == 0 ? 0.018f : -0.018f), face), flat);
                        s.End();
                    }
                    if ((i == 0 || i == n) && H > 1.5f)
                    {
                        // a block under the head plate
                        float bx = x + (i == 0 ? 1f : -1f) * (StudWide * 0.5f + 0.031f);
                        s.Begin(DetailMat.Wood);
                        s.Fix(In(bx - 0.08f, y1 - 0.14f, bx + 0.08f, y1));
                        Wood(s, P(f, bx, y1 - 0.056f, face), up, new Vector3(0.11f, 0.06f, Stud), h.Seed + 70 + i, 0.004f, last: 1);
                        Head(s, P(f, bx, y1 - 0.085f, face), flat);
                        Head(s, P(f, bx, y1 - 0.03f, face), flat);
                        s.End();
                    }
                    if (i == n) continue;
                    float ny = nog + (i % 2 == 0 ? 0.045f : -0.045f);
                    if (r.Chance(0.12f)) continue;
                    s.Begin(DetailMat.Wood);
                    s.Fix(In(x, ny - 0.08f, x + pitch, ny + 0.08f));
                    Wood(s, P(f, x + pitch * 0.5f, ny, face - 0.002f), Q(f, r.Bell() * 0.8f), new Vector3(pitch - StudWide - 0.001f, StudWide, Stud - 0.002f), h.Seed + 90 + i, 0f, Faces.Back | Faces.Ends, last: 1);
                    s.End();
                }
                if (L < 2f || L > 3.6f || r.Chance(0.25f)) return;
                bool rise = r.Chance(0.5f);
                Vector2 from = new Vector2(0.06f, 0.10f), to = new Vector2(L - 0.06f, H - 0.10f), d = to - from;
                float all = d.magnitude, turn = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg * (rise ? 1f : -1f);
                for (int k = 0; k < 2; k++)
                {
                    float a = k == 0 ? 0f : 0.503f, b = k == 0 ? 0.497f : 1f;
                    Vector2 p = from + d * a, o = from + d * b, m = (p + o) * 0.5f;
                    if (!rise) m.y = H - m.y;
                    s.Begin(DetailMat.Wood);
                    s.Fix(In(m.x - 0.45f, m.y - 0.35f, m.x + 0.45f, m.y + 0.35f));
                    Vector3 c = P(f, m.x, m.y, 0.059f);
                    Quaternion q = Q(f, turn);
                    Wood(s, c, q, new Vector3(all * (b - a), 0.095f, 0.059f - face), h.Seed + 120 + k, 0.012f, Faces.None);
                    Vector3 X = q * Vector3.right, Y = q * Vector3.up;
                    float u = all * (b - a) * 0.5f - 0.04f;
                    Nails(s, c - X * u - Y * 0.02f, c - X * (u - 0.01f) + Y * 0.022f, q);
                    Nails(s, c + X * u - Y * 0.02f, c + X * (u - 0.01f) + Y * 0.022f, q);
                    s.End();
                }
            }

            // the end studs stand only a little proud, so the board ends cast a saw line; corner boards on the open end of a side wall
            void Ends()
            {
                int front = -1;
                if (roof != null && map != null)
                {
                    float d = Vector3.Dot(h.WorldDir(h.LengthOnZ ? Vector3.forward : Vector3.right), roof.WorldDir(Back(roof, map)));
                    if (Mathf.Abs(d) > 0.7f) front = d > 0f ? 0 : 1;
                }
                for (int e = 0; e < 2; e++)
                {
                    float x = e == 0 ? 0f : L, way = e == 0 ? -1f : 1f, cut = H * r.Range(0.42f, 0.6f);
                    for (int k = 0; k < 2; k++)
                    {
                        float a = k == 0 ? 0.006f : cut + 0.003f, b = k == 0 ? cut : H - 0.004f;
                        Quaternion q = Quaternion.LookRotation(new Vector3(way, 0f, 0f), Vector3.up) * Quaternion.AngleAxis(90f, Vector3.forward);
                        // wide enough to close the lining too
                        Vector3 c = new Vector3(x + way * 0.006f, (a + b) * 0.5f, -side * 0.003f);
                        s.Begin(DetailMat.Wood);
                        s.Fix(In(x - 0.1f, a, x + 0.1f, b));
                        Wood(s, c, q, new Vector3(b - a, h.Thick + 0.006f, 0.006f), h.Seed + 200 + e * 3 + k, 0.004f);
                        Nails(s, c + new Vector3(0f, (b - a) * 0.5f - 0.05f, 0.02f), c - new Vector3(0f, (b - a) * 0.5f - 0.05f, 0.015f), q);
                        s.End();
                    }
                    if (e != front) continue;
                    cut = H * r.Range(0.35f, 0.65f);
                    for (int k = 0; k < 2; k++)
                    {
                        float a = k == 0 ? r.Range(0.004f, 0.016f) : cut + 0.004f, b = k == 0 ? cut : H - r.Range(0.004f, 0.016f);
                        float cx = x - way * (0.035f + r.Range(-0.002f, 0.004f));
                        s.Begin(DetailMat.Wood);
                        s.Fix(In(cx - 0.05f, a, cx + 0.05f, b));
                        Vector3 c = P(side, cx, (a + b) * 0.5f, 0.045f);
                        Quaternion q = Q(side, 90f);
                        Wood(s, c, q, new Vector3(b - a, 0.07f, 0.018f), h.Seed + 260 + k, 0.012f, Faces.None, 0.003f, Faces.All, 2);
                        for (int i = -1; i <= 1; i++) Head(s, c + new Vector3((i & 1) * 0.008f, i * ((b - a) * 0.5f - 0.06f), 0f), Q(side, 0f), 0.01f);
                        s.End();
                    }
                }
            }
        }

        // ---------------------------------------------------------------- timber posts

        private static void TimberPost(DetailHost h, DetailMap map, DetailSink s)
        {
            var r = new DetailRng(h.Seed);
            Vector3 z = h.Size;
            float foot = -z.y * 0.5f, top = z.y * 0.5f, w = z.x;
            // the way the header runs, from the roof that rests on the post
            bool alongX = true;
            if (map != null)
                foreach (var o in map.Near(h.Centre, 2.6f))
                    if (Roof(o))
                    {
                        Vector3 back = Back(o, map), across = h.Local(h.Centre + o.WorldDir(Vector3.Cross(Vector3.up, back)));
                        alongX = Mathf.Abs(across.x) > Mathf.Abs(across.z);
                    }
            s.Begin(DetailMat.Wood);
            WoodGrain(s, h.Seed, z.y * 0.5f, w * 0.5f, w, true);
            DetailKit.Box(s, Vector3.zero, new Vector3(w, z.y, w), 0.012f, Faces.Bottom);
            // drying cracks: dark slits that follow the grain
            int first = r.Int(0, 4);
            for (int i = 0; i < 2; i++)
            {
                Quaternion q = Quaternion.AngleAxis((first + i) * 90f, Vector3.up);
                for (int k = 0; k < 2; k++)
                {
                    float len = r.Range(0.25f, 0.7f), y = k == 0 ? r.Range(-0.75f, -0.1f) : r.Range(0.05f, top - len * 0.5f - 0.15f), x = r.Range(0.012f, 0.045f) * (k == 0 ? 1f : -1f), lean = r.Bell() * 0.008f;
                    Vector3 n = q * Vector3.forward, o = q * new Vector3(x, y, w * 0.5f + 0.0006f), a = Vector3.up * len * 0.5f + q * new Vector3(lean, 0f, 0f), b = q * Vector3.right * 0.0014f;
                    Black(s, o - a, o + b, o + a, o - b, n, 0, 1);
                }
            }
            // steel: a shoe on a base plate with two straps, a saddle that takes the header
            s.Mat(DetailMat.Rust);
            // the post can reach down into the floor, the shoe stands on top of it
            float shoe = map != null ? Mathf.Clamp(map.FloorAt(h.World(new Vector3(0f, foot + 0.5f, 0f))) - h.Centre.y, foot, foot + 0.4f) : foot;
            for (int l = 0; l < 3; l++)
                if (s.Level(l)) DetailKit.One(s, l, new Vector3(0f, shoe + 0.002f, 0f), new Vector3(w + 0.04f, 0.004f, 0.11f), Quaternion.identity, Faces.Bottom);
            for (int i = -1; i <= 1; i += 2)
            {
                DetailKit.Box(s, new Vector3(i * (w * 0.5f + 0.0025f), shoe + 0.09f, 0f), new Vector3(0.005f, 0.18f, 0.07f), 0.001f, Faces.Bottom);
                for (int k = 0; k < 2; k++) DetailKit.Bolt(s, new Vector3(i * (w * 0.5f + 0.005f), shoe + 0.06f + k * 0.055f, 0f), new Vector3(i, 0f, 0f), 0.014f, false);
                Vector3 n = alongX ? new Vector3(0f, 0f, i) : new Vector3(i, 0f, 0f), along = alongX ? Vector3.right : Vector3.forward;
                for (int l = 0; l < 3; l++)
                    if (s.Level(l)) DetailKit.One(s, l, n * (w * 0.5f + 0.002f) + new Vector3(0f, top - 0.066f, 0f), along * 0.09f + new Vector3(Mathf.Abs(n.x), 0f, Mathf.Abs(n.z)) * 0.004f + new Vector3(0f, 0.13f, 0f), Quaternion.identity);
                for (int l = 0; l < 2; l++)
                {
                    if (!s.Level(l)) continue;
                    Quaternion q = DetailKit.Facing(n, Vector3.up);
                    for (int k = 0; k < 2; k++)
                        DetailKit.One(s, l, n * (w * 0.5f + 0.007f) + new Vector3(0f, top - 0.035f - k * 0.065f, 0f) + along * ((k * 2 - 1) * 0.022f), new Vector3(0.018f, 0.018f, 0.007f), q, Faces.Back);
                }
            }
            s.End();
        }

        // ---------------------------------------------------------------- roof

        /// <summary>Boards on rafters and two doubled headers, a fascia board, on top corrugated sheet. No slits to the sky:
        /// rounds stop here.</summary>
        private static void TimberRoof(DetailHost h, DetailMap map, DetailSink s)
        {
            var r = new DetailRng(h.Seed);
            Vector3 size = h.Size, way = map != null ? Back(h, map) : Vector3.forward;
            bool turned = way.x != 0f;
            float X = (turned ? size.z : size.x) * 0.5f, Y = size.y * 0.5f, Z = (turned ? size.x : size.z) * 0.5f;
            s.At = DetailSink.Matrix(Vector3.zero, Vector3.Cross(Vector3.up, way), Vector3.up, way);
            Quaternion down = Quaternion.AngleAxis(90f, Vector3.right), up = Quaternion.AngleAxis(-90f, Vector3.right);
            r.Next();   // keeps the numbers of everything below in their places

            Vector3 below = h.World(new Vector3(0f, -Y, 0f));
            // the floor under the middle, and the highest floor anywhere under the roof (a kerb or a step)
            float middle = map != null ? map.FloorAt(new Vector3(below.x, below.y - 1.5f, below.z)) : below.y - 2.5f, floor = middle;
            if (map != null)
                for (int i = -5; i <= 5; i++)
                    for (int k = -5; k <= 5; k++)
                    {
                        Vector3 p = h.World(new Vector3(i * size.x * 0.1f, -Y, k * size.z * 0.1f));
                        floor = Mathf.Max(floor, map.FloorAt(new Vector3(p.x, p.y - 1.5f, p.z)));
                    }
            float clear = below.y - floor;
            // flat rafters where a soldier stands close under them
            float deep = below.y - middle < 2.4f ? 0.028f : 0.075f, headDeep = Mathf.Min(0.14f, clear - 2.22f);

            // where the posts stand
            var posts = new List<Vector3>();
            if (map != null)
                foreach (var o in map.Near(h.Centre, 2.6f))
                    if (Post(o))
                    {
                        Vector3 p = h.Local(o.Centre);
                        var at = new Vector3(Vector3.Dot(p, Vector3.Cross(Vector3.up, way)), 0f, Vector3.Dot(p, way));
                        if (Mathf.Abs(at.x) < X && Mathf.Abs(at.z) < Z) posts.Add(at);
                    }
            float frontZ = -(Z - 0.2f), backZ = Z - 0.2f;
            foreach (var p in posts) if (p.z < 0f) frontZ = p.z;

            // rafters along the fall
            int n = Mathf.Max(4, Mathf.RoundToInt(X * 2f / 0.6f) + 1);
            var rafter = new float[n];
            for (int i = 0; i < n; i++) rafter[i] = Mathf.Lerp(-X + 0.07f, X - 0.07f, i / (n - 1f)) + (i == 0 || i == n - 1 ? 0f : r.Bell() * 0.012f);
            Quaternion raft = Quaternion.LookRotation(Vector3.down, Vector3.right);
            s.Begin(DetailMat.Wood);
            for (int i = 0; i < n; i++)
                Wood(s, new Vector3(rafter[i], -Y - deep, 0f), raft, new Vector3(Z * 2f - 0.04f, 0.047f, deep), h.Seed + 60 + i, 0f, Faces.Back, 0.003f, last: 2);
            if (r.Chance(0.6f))
            {
                // a piece nailed beside a cracked one
                int i = r.Int(1, n - 1);
                float x = rafter[i] + 0.048f, z = r.Range(-0.3f, 0.3f);
                Wood(s, new Vector3(x, -Y - deep + 0.003f, z), raft, new Vector3(0.9f, 0.047f, deep - 0.003f), h.Seed + 75, 0.006f, Faces.Back, 0.003f, Faces.All);
                if (s.Level(0))
                    for (int k = -1; k <= 1; k++) Head(s, new Vector3(x, -Y - deep + 0.003f, z + k * 0.32f), down, 0.012f);
            }
            if (deep > 0.05f)
                for (int i = 0; i + 1 < n; i++)
                {
                    float a = rafter[i] + 0.024f, b = rafter[i + 1] - 0.024f;
                    for (int l = 0; l < 2; l++)
                        if (s.Level(l))
                            Timber(s, l, new Vector3((a + b) * 0.5f, -Y - deep * 0.5f, (i % 2 == 0 ? 0.06f : -0.06f)), Quaternion.identity, new Vector3(b - a, deep - 0.004f, 0.047f), h.Seed + 130 + i, 0f, 0f, Faces.Ends | Faces.Top);
                }
            s.End();

            // ceiling boards on the rafters, joints only over a rafter
            s.Begin(DetailMat.Wood);
            float z0 = -Z;
            int row = 0;
            while (z0 < Z - 0.03f)
            {
                float w = r.Range(0.15f, 0.21f);
                if (Z - z0 - w < 0.10f) w = Z - z0;
                float gap = r.Range(0.006f, 0.009f), joint = rafter[r.Int(1, n - 1)], a = -X, b = joint;
                for (int k = 0; k < 2; k++)
                {
                    float sag = r.Range(0f, 0.006f);
                    Run(s, new Vector3((a + b) * 0.5f, -Y - sag, z0 + w * 0.5f), down * Quaternion.AngleAxis(r.Bell() * 0.12f, Vector3.forward), new Vector3(b - a - 0.004f, w - gap, 0.022f), h.Seed + row * 2 + k, (b - a) * 0.5f, 0f, 0.004f, Faces.Back, 0f, 1);
                    a = joint; b = X;
                }
                z0 += w; row++;
            }
            // from far the boards are one face
            for (int l = 2; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                WoodGrain(s, h.Seed, X, Z, 0.022f, false);
                float y = -Y - 0.003f;
                s.Q(s.V(new Vector3(-X, y, -Z), Vector3.down, new Vector2(-X, -Z)), s.V(new Vector3(X, y, -Z), Vector3.down, new Vector2(X, -Z)), s.V(new Vector3(X, y, Z), Vector3.down, new Vector2(X, Z)), s.V(new Vector3(-X, y, Z), Vector3.down, new Vector2(-X, Z)));
            }
            // what lies in the dark between the boards, above and below
            float dy = -Y + 0.012f, uy = Y - 0.017f;   // under the lowest top of a fascia, so no slot looks in
            Black(s, new Vector3(-X, dy, -Z), new Vector3(X, dy, -Z), new Vector3(X, dy, Z), new Vector3(-X, dy, Z), Vector3.down, 0, 1);
            Black(s, new Vector3(-X, uy, -Z - 0.012f), new Vector3(X, uy, -Z - 0.012f), new Vector3(X, uy, Z + 0.012f), new Vector3(-X, uy, Z + 0.012f), Vector3.up);
            s.End();

            // two doubled headers carry the rafters
            if (headDeep >= 0.05f)
            {
                Quaternion head = Quaternion.LookRotation(Vector3.down, Vector3.forward);
                for (int e = 0; e < 2; e++)
                {
                    float z = e == 0 ? frontZ : backZ, face = e == 0 ? -1f : 1f;
                    for (int k = -1; k <= 1; k += 2)
                    {
                        s.Begin(DetailMat.Wood);
                        Wood(s, new Vector3(0f, -Y - headDeep + (k < 0 ? 0f : 0.003f), z + k * 0.025f), head, new Vector3(X * 2f - 0.06f, 0.047f, headDeep), h.Seed + 140 + e * 2 + k, 0.01f, Faces.Back, 0.003f, Faces.All);
                        s.End();
                    }
                    s.Begin(DetailMat.Rust);
                    float out_ = z + face * 0.0485f;
                    if (e == 0)
                        foreach (var p in posts)
                        {
                            if (p.z > 0f) continue;
                            for (int k = -1; k <= 1; k += 2)
                                DetailKit.Bolt(s, new Vector3(p.x + k * 0.04f, -Y - headDeep * 0.5f + k * 0.012f, out_), new Vector3(0f, 0f, face), 0.014f);
                        }
                    // straps from rafter to header, on the inner face
                    float hang = Mathf.Min(0.06f, headDeep - deep - 0.008f);
                    if (hang > 0.02f && s.Level(0))
                    {
                        float zi = z - face * 0.0495f;
                        for (int i = e; i < n; i += 2)
                        {
                            float x = rafter[i] + (rafter[i] > 0f ? -0.026f : 0.026f), sx = rafter[i] > 0f ? -1f : 1f, zs = zi - face * 0.016f, yb = -Y - deep;
                            var back = new Vector3(0f, 0f, -face);
                            s.Quad(new Vector3(x - 0.015f, yb - hang, zi - face * 0.0004f), new Vector3(x + 0.015f, yb - hang, zi - face * 0.0004f), new Vector3(x + 0.015f, yb, zi - face * 0.0004f), new Vector3(x - 0.015f, yb, zi - face * 0.0004f), back);
                            float xf = rafter[i] + sx * 0.0245f;
                            s.Quad(new Vector3(xf, yb + 0.002f, zi), new Vector3(xf, yb + 0.002f, zs - face * 0.015f), new Vector3(xf, yb + deep * 0.8f, zs - face * 0.015f), new Vector3(xf, yb + deep * 0.8f, zi), new Vector3(sx, 0f, 0f));
                            DetailWood.Nail(s, new Vector3(x, yb - hang * 0.6f, zi - face * 0.0006f), Quaternion.LookRotation(back), 0.009f);
                        }
                    }
                    s.End();
                }
            }

            // the fascia: a deeper board in front, the sides falling to the back, none quite level
            float tall = Mathf.Clamp(clear - 2.22f + Y * 2f, Y * 2f + 0.012f, 0.15f), low = Mathf.Min(tall, 0.11f);
            int split = r.Chance(0.6f) ? r.Int(0, 2) : -1;
            for (int e = 0; e < 2; e++)
            {
                float z = e == 0 ? -(Z + 0.022f) : Z + 0.022f, high = e == 0 ? tall : low, drop = r.Range(0f, 0.014f), tilt = r.Bell() * 0.3f;
                Quaternion q = (e == 0 ? Quaternion.AngleAxis(180f, Vector3.up) : Quaternion.identity) * Quaternion.AngleAxis(tilt, Vector3.forward);
                float a = -(X + 0.026f), b = X + 0.026f, joint = split == e ? r.Range(-0.35f, 0.35f) * X : b;
                for (int k = 0; k < 2 && a < b - 0.1f; k++)
                {
                    float to = k == 0 ? joint : b, y = Y - 0.002f - drop - high * 0.5f - k * 0.008f;
                    var c = new Vector3((a + to) * 0.5f, y, z);
                    s.Begin(DetailMat.Wood);
                    Wood(s, c, q, new Vector3(to - a - (k == 0 && split == e ? 0.006f : 0f), high, 0.022f), h.Seed + 80 + e * 2 + k, 0.012f, Faces.None, 0.0025f, Faces.All);
                    for (float x = a + 0.08f; x < to - 0.05f; x += 0.62f)
                        Nails(s, c + new Vector3(x - c.x, high * 0.28f, 0f), c + new Vector3(x - c.x + 0.012f, -high * 0.18f, 0f), q, 0.01f);
                    s.End();
                    a = to;
                }
                if (split != e) continue;
                // black close behind the joint and the step of the two boards
                float back = z + (e == 0 ? 0.0112f : -0.0112f), top = Y - 0.002f - drop, under = top - high;
                s.Begin(DetailMat.Wood);
                Black(s, new Vector3(joint - 0.025f, under, back), new Vector3(joint + 0.025f, under, back), new Vector3(joint + 0.025f, top + 0.004f, back), new Vector3(joint - 0.025f, top + 0.004f, back), e == 0 ? Vector3.back : Vector3.forward);
                s.End();
            }
            for (int e = -1; e <= 1; e += 2)
            {
                float drop = r.Range(0f, 0.014f), front = Mathf.Min(tall, 0.13f), back = Mathf.Min(tall, 0.115f), yt = Y - 0.002f - drop, lift = r.Bell() * 0.006f, x = e * (X + 0.011f);
                s.Begin(DetailMat.Wood);
                WoodGrain(s, h.Seed + 90 + e, Z, front * 0.5f, 0.022f, false);
                float mid = yt - front * 0.5f, h2 = front * 0.5f;
                var o = new[] { new Vector2(-Z, -h2), new Vector2(Z - 0.004f, h2 - back + lift), new Vector2(Z, h2 + lift), new Vector2(-Z + 0.006f, h2) };
                DetailKit.Slab(s, o, 0.022f, new Vector3(x, mid, 0f), Quaternion.AngleAxis(-90f, Vector3.up), 0.0025f);
                Vector3 face = new Vector3(e * (X + 0.022f), 0f, 0f);
                Quaternion q = Quaternion.LookRotation(new Vector3(e, 0f, 0f));
                for (float z = -Z + 0.09f; z < Z; z += 0.62f) Nails(s, face + new Vector3(0f, yt - 0.03f, z), face + new Vector3(0f, yt - 0.085f, z + 0.012f), q, 0.01f);
                s.End();
            }

            Sheets();

            void Sheets()
            {
                float all = X * 2f + 0.07f;
                int k = Mathf.Max(3, Mathf.RoundToInt((all / 0.076f + 3f) / 4f));
                float pit = all / (4 * k - 3), wide = k * pit, step = (k - 1) * pit;
                int slid = r.Chance(0.6f) ? r.Int(0, 4) : -1;
                for (int i = 0; i < 4; i++)
                {
                    float x = -all * 0.5f + wide * 0.5f + i * step, y = Y + 0.002f + 0.004f * (i % 2), z = i == slid ? 0.06f : 0f, yaw = r.Bell() * 0.6f;
                    Quaternion q = Quaternion.AngleAxis(yaw, Vector3.up);
                    s.Begin(DetailMat.Rust);
                    DetailKit.Sheet(s, new Vector3(x, y, z), new Vector2(wide, Z * 2f + 0.08f), q * up, pit, 0.018f, false, 0.3f, 0.2f);
                    Vector3 A(float u, float v) => new Vector3(x, y - 0.0012f, z) + q * new Vector3(u, 0f, v);
                    float hw = wide * 0.5f, hz = Z + 0.04f;
                    // the underside of the sheet, so no sky shows between it and the fascia
                    s.Mat(DetailMat.Wood);
                    Black(s, A(-hw, -hz), A(hw, -hz), A(hw, hz), A(-hw, hz), Vector3.down);
                    // the ends of the ribs are dark, not open: a shape under each rib, so nothing of it shows from above
                    s.Mat(DetailMat.Wood);
                    for (int l = 0; l < 2; l++)
                    {
                        if (!s.Level(l)) continue;
                        DetailWood.Dark(s, false);
                        for (int e = -1; e <= 1; e += 2)
                        {
                            float ez = e * hz;
                            Vector3 n = q * new Vector3(0f, 0f, e), top = new Vector3(0f, 0.0192f, 0f), gap = new Vector3(0f, 0.0012f, 0f);
                            for (int c = 0; c < k; c++)
                            {
                                float u = -hw + c * pit;
                                s.Q(s.V(A(u + pit * 0.15f, ez) + gap, n, default), s.V(A(u + pit * 0.85f, ez) + gap, n, default), s.V(A(u + pit * 0.65f, ez) + top, n, default), s.V(A(u + pit * 0.35f, ez) + top, n, default));
                            }
                            // and the hairline under the flat of the sheet
                            s.Q(s.V(A(-hw, ez), n, default), s.V(A(hw, ez), n, default), s.V(A(hw, ez) + gap, n, default), s.V(A(-hw, ez) + gap, n, default));
                        }
                        if (i == 0 || i == 3)
                        {
                            float eu = i == 0 ? -hw : hw;
                            Vector3 n = q * new Vector3(i == 0 ? -1f : 1f, 0f, 0f), gap = new Vector3(0f, 0.0012f, 0f);
                            s.Q(s.V(A(eu, -hz), n, default), s.V(A(eu, hz), n, default), s.V(A(eu, hz) + gap, n, default), s.V(A(eu, -hz) + gap, n, default));
                        }
                    }
                    s.Mat(DetailMat.Rust);
                    if (s.Level(0))
                        for (int e = -1; e <= 1; e += 2)
                            for (int c = 1; c < k; c += 3)
                                DetailWood.Nail(s, new Vector3(x, y + 0.0182f, z) + q * new Vector3(-hw + (c + 0.5f) * pit, 0f, e * (Z - 0.2f)), up, 0.022f);
                    s.End();
                }
                if (r.Chance(0.3f)) return;
                // boards laid across as weights
                for (int i = 0; i < 2; i++)
                {
                    float z = (i == 0 ? -0.45f : 0.4f) * Z + r.Bell() * 0.15f, len = X * 2f - r.Range(0.1f, 0.7f), x = r.Bell() * 0.15f;
                    s.Begin(DetailMat.Wood);
                    Wood(s, new Vector3(x, Y + 0.047f, z), up * Quaternion.AngleAxis(r.Bell() * 4f, Vector3.forward), new Vector3(len, 0.1f, 0.022f), h.Seed + 180 + i, 0.02f, Faces.Back, 0.003f, Faces.All);
                    s.End();
                }
            }
        }
    }
}
