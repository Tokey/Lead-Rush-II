using System.Collections.Generic;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// Plank cover walls, screens, low walls and the boarded window cover. Cover walls are wall space: x along, y up, z out, the old faces at
    /// z = +-half. Boards on the face side, lining, studs and fittings on the other.
    /// </summary>
    internal sealed partial class DetailShelters
    {
        private const float Cap = 0.024f, Frame89 = 0.089f, Lined = 0.006f, StudFace = 0.044f, BraceFace = 0.059f;

        private static bool Cover(DetailHost h) => h.Kind == HostKind.Panel && h.Name.StartsWith("WindowCover", System.StringComparison.Ordinal);

        /// <summary>A face board: <paramref name="c"/> is the middle of its face. <paramref name="crown"/>: the middle line stands out of (or sinks under)
        /// the face, <paramref name="wane"/>: 1 bark edge on top, -1 below, <paramref name="slantL"/>/<paramref name="slantR"/>: the top drops at an end.
        /// Near by 10 to 22 triangles, far off the face only.</summary>
        private static void Sawn(DetailSink s, Vector3 c, Quaternion q, Vector3 size, int seed, float jag, Faces skip, float crown = 0f, int wane = 0, float slantL = 0f, float slantR = 0f, Faces butt = Faces.None, bool back = false, float from = -99f, float to = 99f)
        {
            var pts = new Vector2[7];   // across the board: x is y, y is z
            for (int l = 0; l < s.Levels; l++)
            {
                float e = s.Error(l);
                if (size.y < e * 0.6f || !s.Level(l)) return;
                bool flat = size.z < e * 0.9f, ends = !flat && size.z >= e * 2.2f;
                float cut = 0.0025f > e ? 0.0025f : 0f, j = jag > e ? jag : 0f;
                float hy = size.y * 0.5f, hx = size.x * 0.5f, dz = size.z, crownNow = l == 0 ? crown : 0f;
                var r = new DetailRng(seed, 17);
                WoodGrain(s, seed, hx, hy, dz, false);
                float l0 = -hx + j * r.Next(), l1 = -hx + j * r.Next(), r0 = hx - j * r.Next(), r1 = hx - j * r.Next();
                // a length of the board, cut at from and to: its ends there are plain
                bool inL = from > -hx, inR = to < hx;
                float SlantAt(float x) => Mathf.Lerp(slantL, slantR, (x + hx) / (2f * hx));
                float topL = inL ? SlantAt(from) : slantL, topR = inR ? SlantAt(to) : slantR;
                if (inL) l0 = l1 = from;
                if (inR) r0 = r1 = to;
                Faces plain = butt | (inL ? Faces.Left : Faces.None) | (inR ? Faces.Right : Faces.None);
                int n = 0;
                float by = cut, bz = cut, ty = cut, tz = cut;
                if (l == 0 && wane < 0) { by = 0.014f; bz = 0.008f; }
                if (l == 0 && wane > 0) { ty = 0.014f; tz = 0.008f; }
                if (flat) { by = bz = ty = tz = 0f; }
                if (!flat) pts[n++] = new Vector2(-hy, -dz);
                if (by > 0f) pts[n++] = new Vector2(-hy, -bz);
                pts[n++] = new Vector2(-hy + by, 0f);
                if (crownNow != 0f) pts[n++] = new Vector2(0f, crownNow);
                pts[n++] = new Vector2(hy - ty, 0f);
                if (ty > 0f) pts[n++] = new Vector2(hy, -tz);
                if (!flat) pts[n++] = new Vector2(hy, -dz);

                Vector3 At(int i, bool right)
                {
                    float y = pts[i].x, z = pts[i].y, up = Mathf.Clamp01((y / hy + 1f) * 0.5f);
                    float x = right ? Mathf.Lerp(r0, r1, up) : Mathf.Lerp(l0, l1, up);
                    if (z >= 0f && ends && (plain & (right ? Faces.Right : Faces.Left)) == 0) x += right ? -cut : cut;
                    if (y > 0f) y -= (right ? topR : topL) * (y / hy);
                    return new Vector3(x, y, z);
                }
                int V(Vector3 p, Vector3 nn)
                {
                    float w = -p.z;
                    Vector2 uv = Mathf.Abs(nn.z) > 0.9f ? new Vector2(p.x, p.y) : new Vector2(p.x + (Mathf.Abs(nn.x) > 0.5f ? nn.x * w : 0f), p.y + (Mathf.Abs(nn.y) > 0.5f ? Mathf.Sign(nn.y) * w : 0f));
                    return s.V(c + q * p, q * nn, uv);
                }
                for (int i = 0; i + 1 < n; i++)
                {
                    Vector2 d = pts[i + 1] - pts[i];
                    // the two halves of a cupped face catch the light differently
                    if (crownNow != 0f && Mathf.Abs(d.y) <= Mathf.Abs(crownNow) + 1e-5f && d.x > 0.02f) d.y *= 0.07f / Mathf.Max(0.001f, Mathf.Abs(d.y) / d.x);
                    Vector3 nn = new Vector3(0f, -d.y, d.x).normalized;
                    if ((skip & Faces.Bottom) != 0 && nn.y < -0.9f || (skip & Faces.Top) != 0 && nn.y > 0.9f) continue;
                    s.Q(V(At(i, false), nn), V(At(i, true), nn), V(At(i + 1, true), nn), V(At(i + 1, false), nn));
                }
                // a board that stands free over what is behind it needs its back
                if (back)
                    s.Q(V(new Vector3(l0, -hy, -dz), Vector3.back), V(new Vector3(r0, -hy, -dz), Vector3.back), V(new Vector3(r1, hy - topR, -dz), Vector3.back), V(new Vector3(l1, hy - topL, -dz), Vector3.back));
                if (!ends) continue;
                for (int side = 0; side < 2; side++)
                {
                    if ((skip & (side == 0 ? Faces.Left : Faces.Right)) != 0) continue;
                    Vector3 nn = side == 0 ? Vector3.left : Vector3.right;
                    if ((plain & (side == 0 ? Faces.Left : Faces.Right)) != 0)
                    {
                        // an end in a joint is only seen down the gap: one flat face
                        float x = side == 0 ? l0 : r0, x1 = side == 0 ? l1 : r1, sl = side == 0 ? topL : topR;
                        int foot = V(new Vector3(x, -hy, 0f), nn), head = V(new Vector3(x1, hy - sl, 0f), nn), rear = V(new Vector3(x1, hy - sl, -dz), nn), keel = V(new Vector3(x, -hy, -dz), nn);
                        if (crownNow == 0f) s.Q(foot, head, rear, keel);
                        else
                        {
                            // the outline of a cupped face goes through its middle line
                            int belly = V(new Vector3((x + x1) * 0.5f, 0f, crownNow), nn);
                            s.T(foot, belly, keel); s.T(belly, head, rear); s.T(belly, rear, keel);
                        }
                        continue;
                    }
                    int first = V(At(0, side == 1), nn), last = V(At(1, side == 1), nn);
                    for (int i = 2; i < n; i++) { int next = V(At(i, side == 1), nn); s.T(first, last, next); last = next; }
                }
            }
        }

        /// <summary>Head of a nail on a face board: one triangle is enough at this size.</summary>
        private static void Spot(DetailSink s, Vector3 at, Quaternion q, float d)
        {
            Vector3 x = q * Vector3.right * (d * 0.55f), y = q * Vector3.up * (d * 0.55f), n = q * Vector3.forward, p = at + n * 0.0007f;
            s.Tri(p - x - y * 0.7f, p + x - y * 0.7f, p + y, n);
        }

        // ---------------------------------------------------------------- cover walls

        private static void CoverWall(DetailHost h, DetailSink s, DetailRng r, float side, bool roofed)
        {
            float L = h.Length, H = h.Height, half = h.Thick * 0.5f;
            bool thick = h.Thick > 0.25f, low = H < 1.3f, bench = h.Kind == HostKind.Furniture, posts = h.Thick > 0.18f;
            var mr = new DetailRng(h.Seed, 41);   // surface marks have their own numbers, so the boards keep their places
            var rows = new List<Vector2>();

            // the stud lines
            int n = Mathf.Max(2, Mathf.RoundToInt(L / 0.75f));
            float pitch = (L - Frame89) / n;
            var xs = new float[n + 1];
            for (int i = 0; i <= n; i++) xs[i] = Frame89 * 0.5f + i * pitch;

            Rect In(float x0, float y0, float x1, float y1) => Rect.MinMaxRect(Mathf.Clamp(x0, 0f, L - 0.02f), Mathf.Clamp(y0, 0f, H - 0.02f), Mathf.Clamp(x1, 0.02f, L), Mathf.Clamp(y1, 0.02f, H));
            // x stays along the wall on both faces
            Vector3 P(float f, float x, float y, float z) => new Vector3(x, y, f * (half + z));
            Quaternion Q(float f, float turn) => (f > 0f ? Quaternion.identity : Turned) * Quaternion.AngleAxis(turn * f, Vector3.forward);

            // one shot group on some walls
            bool shot = mr.Chance(0.3f);
            Vector2 aim = new Vector2(L * mr.Range(0.2f, 0.8f), H * mr.Range(0.35f, 0.75f));
            var holes = new Vector2[shot ? mr.Int(3, 7) : 0];
            for (int i = 0; i < holes.Length; i++) holes[i] = aim + new Vector2(mr.Bell() * 0.17f, mr.Bell() * 0.13f);

            Boards(side);
            if (thick) Boards(-side);
            else { Lining(-side); Framing(-side); }
            Ends();
            if (posts) Posts();
            if (low) Caps();
            if (!thick && L > 1.8f && r.Chance(0.55f)) Repair(side);

            void Boards(float f)
            {
                float y = 0.008f, top = H + (roofed || low ? -0.004f : 0.004f);
                int row = 0;
                while (y < top - 0.05f)
                {
                    float w = r.Range(0.13f, 0.19f);
                    if (top - y - w < 0.09f) w = top - y;
                    if (f == side) rows.Add(new Vector2(y, w));
                    bool last = y + w > H - 0.03f, first = row == 0;
                    if (last && !roofed && !low && !bench)
                    {
                        // the open top is two or three pieces that do not line up
                        int count = L > 1.7f ? r.Int(2, 4) : 2;
                        float x = 0f;
                        for (int k = 0; k < count; k++)
                        {
                            float to = k == count - 1 ? L : L * (k + 1) / count + r.Range(-0.12f, 0.12f);
                            float lift = r.Range(-0.012f, 0.024f), slant = r.Chance(0.4f) ? r.Range(0.008f, 0.020f) : 0f;
                            bool at = r.Chance(0.5f);
                            Board1(f, x, to, y, w, row, lift, at ? slant : 0f, at ? 0f : slant, true, false);
                            x = to;
                        }
                    }
                    else
                    {
                        float joint = L > 1.7f ? L * (row % 2 == 0 ? r.Range(0.30f, 0.46f) : r.Range(0.54f, 0.70f)) : 0f;
                        float more = L > 3.5f ? joint + (L - joint) * r.Range(0.42f, 0.58f) : 0f;
                        float x0 = 0f;
                        for (int k = 0; k < 3; k++)
                        {
                            float x1 = k == 0 && joint > 0f ? joint : k < 2 && more > 0f ? more : L;
                            Board1(f, x0, x1, y, w, row, 0f, 0f, 0f, false, !first && !last && r.Chance(0.07f));
                            x0 = x1;
                            if (x1 >= L) break;
                        }
                    }
                    y += w; row++;
                }
            }

            void Board1(float f, float x0, float x1, float y, float w, int row, float lift, float slantL, float slantR, bool topCut, bool repair)
            {
                int seed = DetailRng.Hash(h.Seed, r.Int(0, 1 << 20));
                float t = bench ? 0.018f : Mathf.Clamp(0.023f + r.Bell() * 0.006f, 0.018f, 0.028f), gap = r.Range(0.003f, 0.012f), tilt = topCut ? 0f : r.Bell() * 0.45f;
                bool first = row == 0;
                float a = x0 <= 0f ? -r.Range(0f, 0.014f) : x0 + 0.002f, b = x1 >= L ? L + r.Range(0f, 0.014f) : x1 - 0.002f;
                float jag = 0.004f, tall = w - gap + lift, yc = y;
                if (repair)
                {
                    // a newer board nailed over the hole, lapping its neighbours
                    a = Mathf.Max(-0.012f, a - 0.03f); b = Mathf.Min(L + 0.012f, b + 0.03f);
                    t += 0.007f; tall = w + 0.01f; yc = y + r.Range(-0.008f, 0.008f); tilt = r.Bell() * 0.9f;
                }
                else if (!first && !topCut && b - a > 0.8f && r.Chance(0.10f))
                {
                    float miss = r.Range(0.15f, 0.4f), from, to;
                    if (r.Chance(0.5f)) { from = Mathf.Max(0f, a); a += miss; to = a + 0.05f; }
                    else { to = Mathf.Min(L, b); b -= miss; from = b - 0.05f; }
                    jag = 0.045f;
                    // behind the broken end lies another board, the old face never shows
                    s.Begin(DetailMat.Wood);
                    s.Fix(In(from, y, to, y + w));
                    Sawn(s, P(f, (from + to) * 0.5f, y + w * 0.5f, 0.007f), Q(f, 0f), new Vector3(to - from, w - 0.005f, 0.007f), seed + 3, 0f, Faces.Back | Faces.Ends | Faces.Top | Faces.Bottom);
                    s.End();
                }
                bool loose = !first && !topCut && !repair && !bench && r.Chance(0.09f);
                float crown = mr.Chance(0.45f) ? mr.Chance(0.5f) ? 0.003f : -0.003f : 0f;
                int wane = mr.Chance(0.12f) ? mr.Chance(0.5f) ? 1 : -1 : 0;
                Quaternion q = Q(f, tilt);
                Vector3 c = P(f, (a + b) * 0.5f, yc + tall * 0.5f, t);
                float turn = 0f;
                if (loose) { turn = Mathf.Min(r.Range(0.5f, 1.1f), Mathf.Asin(0.024f / (b - a)) * Mathf.Rad2Deg) * (r.Chance(0.5f) ? 1f : -1f); q *= Quaternion.AngleAxis(turn, Vector3.up); c.z += f * Mathf.Sin(Mathf.Abs(turn) * Mathf.Deg2Rad) * (b - a) * 0.5f; }
                // ends that meet another board
                Faces joints = Faces.None;
                if (!repair && !loose && jag < 0.01f)
                {
                    if (x0 > 0f) joints |= f > 0f ? Faces.Left : Faces.Right;
                    if (x1 < L) joints |= f > 0f ? Faces.Right : Faces.Left;
                }
                // in lengths of about 0.3 m, so that what is shot away is open where the wall is open; a loose board goes as one
                int parts = loose || repair || bench ? 1 : Mathf.Max(1, Mathf.RoundToInt((b - a) / 0.32f));
                var marks = mr;
                for (int part = 0; part < parts; part++)
                {
                    bool head = part == 0, tail = part == parts - 1;
                    // along the wall, from the middle of the board
                    float lo = (b - a) * ((float)part / parts - 0.5f), hi = (b - a) * ((part + 1f) / parts - 0.5f), mid = (a + b) * 0.5f;
                    bool Here(float x) => (head || x >= lo) && (tail || x < hi);
                    mr = marks;
                    s.Begin(DetailMat.Wood);
                    s.Fix(In(head ? a : mid + lo, y, tail ? b : mid + hi, y + w));
                    // the dark behind its joints goes with the board: one sheet behind all of them stood on where the top was shot away
                    float d0 = head ? Mathf.Max(0.004f, x0) : mid + lo, d1 = tail ? Mathf.Min(L - 0.004f, x1) : mid + hi, e0 = Mathf.Max(0.01f, y), e1 = Mathf.Min(H - 0.04f, y + w);
                    if (e1 > e0 && d1 > d0) Black(s, P(f, d0, e0, 0.0008f), P(f, d1, e0, 0.0008f), P(f, d1, e1, 0.0008f), P(f, d0, e1, 0.0008f), new Vector3(0f, 0f, f), 0, 0);
                    // slant is given along the wall, the board's own x runs the other way on the back face
                    Sawn(s, c, q, new Vector3(b - a, tall, t), seed, jag, Faces.None, crown, wane, f > 0f ? slantL : slantR, f > 0f ? slantR : slantL, joints,
                         topCut || loose, f > 0f ? head ? -99f : lo : tail ? -99f : -hi, f > 0f ? tail ? 99f : hi : head ? 99f : -lo);
                    // an end that reaches past the wall is seen from behind from close by
                    if (!topCut && !loose && (a < -0.0015f || b > L + 0.0015f))
                        for (int l = 0; l < 2; l++)
                        {
                            if (!s.Level(l)) continue;
                            for (int e = -1; e <= 1; e += 2)
                            {
                                float from = e < 0 ? a : L, to = e < 0 ? 0f : b;
                                if (to - from < 0.0015f || !(e < 0 ? head : tail)) continue;
                                Vector3 X = q * Vector3.right * f, Y = q * Vector3.up, o = c - q * Vector3.forward * t;
                                float u0 = from - (a + b) * 0.5f, u1 = to - (a + b) * 0.5f, v = tall * 0.5f;
                                DetailWood.Dark(s, false);
                                s.Q(s.V(o + X * u0 - Y * v, -(q * Vector3.forward), default), s.V(o + X * u1 - Y * v, -(q * Vector3.forward), default), s.V(o + X * u1 + Y * v, -(q * Vector3.forward), default), s.V(o + X * u0 + Y * v, -(q * Vector3.forward), default));
                            }
                        }
                    if (s.Level(0))
                    {
                        Vector3 X = q * Vector3.right * f, Y = q * Vector3.up, Z = q * Vector3.forward;
                        float hx = (b - a) * 0.5f, u = hx - 0.028f, v = tall * 0.27f;
                        // a place on the face: along the wall from the middle of the board, up from its middle line
                        Vector3 On(float x, float yy, float over = 0f) => c + X * x + Y * yy + Z * (crown * Mathf.Clamp01(1f - Mathf.Abs(yy) / (tall * 0.5f)) + over);
                        s.Mat(DetailMat.Rust);
                        for (int i = 0; i < 4; i++)
                        {
                            float end = i < 2 ? -1f : 1f, up = (i & 1) == 0 ? -1f : 1f;
                            // the free end of a loose board has lost a nail
                            if (loose && up > 0f && end == -f * Mathf.Sign(turn)) continue;
                            Vector3 at = On(end * (u - mr.Range(0f, 0.012f)), up * v + mr.Range(-0.006f, 0.006f));
                            bool here = Here(end * u);
                            if (here) Spot(s, at, q * Quaternion.AngleAxis(mr.Range(-40f, 40f), Vector3.forward), mr.Range(0.009f, 0.0115f));
                            else mr.Next();
                            if (repair && up > 0f) Spot(s, at - X * end * 0.022f - Y * v * mr.Range(0.6f, 1.3f), q * Quaternion.AngleAxis(mr.Range(-40f, 40f), Vector3.forward), 0.011f);
                            if (mr.Chance(0.09f))
                            {
                                float len = mr.Range(0.03f, Mathf.Min(0.09f, tall * 0.5f + up * v - 0.008f)), nx = Vector3.Dot(at - c, X), ny = Vector3.Dot(at - c, Y);
                                float drip = mr.Range(-0.004f, 0.004f);
                                if (here) s.Tri(On(nx - 0.0035f, ny, 0.0008f), On(nx + 0.0035f, ny, 0.0008f), On(nx + drip, ny - len, 0.0008f), Z);
                            }
                        }
                        s.Mat(DetailMat.Wood);
                        DetailWood.Dark(s, false);
                        if (loose) DetailWood.Nail(s, On(-f * Mathf.Sign(turn) * u, v, 0.0002f), q, 0.007f);
                        if (mr.Chance(0.25f) && tall > 0.1f && b - a > 0.3f)
                            for (int k = mr.Chance(0.25f) ? 2 : 1; k > 0; k--)
                            {
                                float kx = mr.Range(-hx + 0.08f, hx - 0.08f), ky = mr.Range(-tall * 0.5f + 0.06f, tall * 0.5f - 0.06f) * 0.8f, wx = mr.Range(0.009f, 0.0175f), wy = mr.Range(0.006f, 0.011f);
                                var ring = new[] { On(kx - wx, ky, 0.0007f), On(kx - wx * 0.4f, ky + wy, 0.0007f), On(kx + wx * 0.5f, ky + wy * 0.85f, 0.0007f), On(kx + wx, ky - wy * 0.1f, 0.0007f), On(kx + wx * 0.35f, ky - wy, 0.0007f), On(kx - wx * 0.5f, ky - wy * 0.85f, 0.0007f) };
                                if (Here(kx)) for (int i = 1; i + 1 < ring.Length; i++) s.Tri(ring[0], ring[i], ring[i + 1], Z);
                            }
                        if (mr.Chance(0.18f) && b - a > 0.4f)
                        {
                            float end = mr.Chance(0.5f) ? -1f : 1f, sy = mr.Range(-0.3f, 0.3f) * tall, len = mr.Range(0.09f, 0.28f), wide = mr.Range(0.0015f, 0.003f);
                            float sx = end * (hx - (jag > 0.01f ? jag : 0.006f));
                            float tip = sy + mr.Range(-0.006f, 0.006f);
                            if (Here(sx)) s.Tri(On(sx, sy - wide, 0.0007f), On(sx, sy + wide, 0.0007f), On(sx - end * len, tip, 0.0007f), Z);
                        }
                        foreach (var p in holes)
                            if (f == side && Here(p.x - mid) && p.x > a + 0.01f && p.x < b - 0.01f && p.y > yc + 0.012f && p.y < yc + tall - 0.012f)
                                DetailWood.Nail(s, On(p.x - (a + b) * 0.5f, p.y - (yc + tall * 0.5f), 0.0002f), q * Quaternion.AngleAxis(mr.Range(0f, 90f), Vector3.forward), mr.Range(0.010f, 0.014f));
                    }
                    s.End();
                }
            }

            // the backs of the boards between the studs, so the old face never shows
            void Lining(float f)
            {
                // two lengths between two studs
                for (int i = 0; i < n * 2; i++)
                {
                    float Cut(int j) => j <= 0 ? 0f : j >= n * 2 ? L : (j & 1) == 0 ? xs[j / 2] : (xs[j / 2] + xs[j / 2 + 1]) * 0.5f;
                    float x0 = Cut(i), x1 = Cut(i + 1), xm = (x0 + x1) * 0.5f;
                    for (int k = 0; k < rows.Count; k++)
                    {
                        float y = rows[k].x, tall = rows[k].y - 0.005f;
                        s.Begin(DetailMat.Wood);
                        s.Fix(In(x0, y, x1, y + tall));
                        float e0 = Mathf.Max(0.01f, y), e1 = Mathf.Min(H - 0.01f, y + rows[k].y);
                        Black(s, P(f, x0, e0, 0.0008f), P(f, x1, e0, 0.0008f), P(f, x1, e1, 0.0008f), P(f, x0, e1, 0.0008f), new Vector3(0f, 0f, f), 0, 0);
                        Run(s, P(f, xm, y + tall * 0.5f, Lined), Q(f, 0f), new Vector3(x1 - x0, tall, Lined), h.Seed + 500 + k, L * 0.5f, (xm - L * 0.5f) * f, 0f, Faces.Back | Faces.Ends | Faces.Top | Faces.Bottom, 0f, 1);
                        s.End();
                    }
                    // in low bands, so what is shot away is open from this side too
                    int bands = Mathf.Max(1, Mathf.RoundToInt(H / 0.4f));
                    for (int k = 0; k < bands; k++)
                    {
                        float y0 = k == 0 ? 0.01f : H * k / bands, y1 = k == bands - 1 ? H - 0.01f : H * (k + 1) / bands;
                        s.Begin(DetailMat.Wood);
                        s.Fix(In(x0, y0, x1, y1));
                        // from far the lining is one face
                        for (int l = 2; l < s.Levels; l++)
                        {
                            if (!s.Level(l)) continue;
                            WoodGrain(s, h.Seed + 500 + i, (x1 - x0) * 0.5f, (y1 - y0) * 0.5f, Lined, true);
                            Vector3 nn = new Vector3(0f, 0f, f);
                            Vector2 Uv(float x, float y) => new Vector2(y - (y0 + y1) * 0.5f, x - xm);
                            s.Q(s.V(P(f, x0, y0, Lined), nn, Uv(x0, y0)), s.V(P(f, x1, y0, Lined), nn, Uv(x1, y0)), s.V(P(f, x1, y1, Lined), nn, Uv(x1, y1)), s.V(P(f, x0, y1, Lined), nn, Uv(x0, y1)));
                        }
                        s.End();
                    }
                }
            }

            void Framing(float f)
            {
                const float deep = StudFace - Lined;
                float y0 = Frame89, y1 = H - Frame89, nog = H * r.Range(0.46f, 0.56f);
                Quaternion flat = Q(f, 0f), up = Q(f, 90f);
                // foot and head plate, joints over a stud
                for (int e = 0; e < 2; e++)
                    for (int k = 0; k < n; k += 2)
                    {
                        float a = k == 0 ? 0f : xs[k] + 0.001f, b = k + 2 >= n ? L : xs[k + 2] - 0.001f, y = e == 0 ? Frame89 * 0.5f : H - Frame89 * 0.5f;
                        s.Begin(DetailMat.Wood);
                        s.Fix(In(a, y - 0.08f, b, y + 0.08f));
                        // the head plate reaches the old face, so nothing is seen down a slot behind it
                        Wood(s, P(f, (a + b) * 0.5f, y, StudFace), flat, new Vector3(b - a, Frame89, deep + (e == 1 ? Lined : 0f)), h.Seed + e * 40 + k, 0.002f);
                        s.End();
                    }
                for (int i = 0; i <= n; i++)
                {
                    float x = xs[i], lean = i == 0 || i == n ? 0f : r.Bell() * 0.006f, cut = low ? y1 : nog + (i % 2 == 0 ? 0.09f : -0.07f);
                    for (int k = 0; k < 2; k++)
                    {
                        float a = k == 0 ? y0 : cut, b = k == 0 ? cut : y1;
                        if (b - a < 0.05f) continue;
                        s.Begin(DetailMat.Wood);
                        s.Fix(In(x - 0.08f, a, x + 0.08f, b));
                        Vector3 c = P(f, x + lean, (a + b) * 0.5f, StudFace);
                        Wood(s, c, up, new Vector3(b - a, Frame89, deep), h.Seed + i * 7, 0f, Faces.Back | (k == 0 || cut < y1 ? Faces.Right : Faces.None) | Faces.Left, full: (y1 - y0) * 0.5f, off: ((a + b) - (y0 + y1)) * 0.5f * f);
                        // a nail in the foot and in the head
                        float at = k == 0 ? a + 0.035f : b - 0.035f;
                        Head(s, P(f, x + lean + (i % 2 == 0 ? -0.018f : 0.02f), at, StudFace), flat, 0.01f);
                        s.End();
                    }
                    if (i == n || low) continue;
                    // short piece between two studs, up and down in turn
                    float ny = nog + (i % 2 == 0 ? 0.04f : -0.04f);
                    if (r.Chance(0.12f)) continue;
                    s.Begin(DetailMat.Wood);
                    s.Fix(In(x, ny - 0.08f, x + pitch, ny + 0.08f));
                    Wood(s, P(f, x + pitch * 0.5f, ny, StudFace - 0.004f), Q(f, r.Bell() * 0.7f), new Vector3(pitch - Frame89 - 0.001f, 0.07f, deep - 0.004f), h.Seed + 90 + i, 0f, Faces.Back | Faces.Ends);
                    s.End();
                }
                if (s.Levels > 0 && !low) Fittings(f);
                if (low || L < 2f || H < 1.3f || r.Chance(0.2f)) return;
                if (L > 3.6f)
                {
                    Brace(f, new Vector2(0.07f, 0.11f), new Vector2(L * 0.5f - 0.05f, H - 0.11f), 120);
                    Brace(f, new Vector2(L * 0.5f + 0.05f, H - 0.11f), new Vector2(L - 0.07f, 0.11f), 124);
                }
                else if (r.Chance(0.5f)) Brace(f, new Vector2(0.07f, 0.11f), new Vector2(L - 0.07f, H - 0.11f), 120);
                else Brace(f, new Vector2(0.07f, H - 0.11f), new Vector2(L - 0.07f, 0.11f), 120);
            }

            // a diagonal over the studs, in two lengths
            void Brace(float f, Vector2 from, Vector2 to, int salt)
            {
                Vector2 d = to - from;
                float all = d.magnitude, turn = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                for (int k = 0; k < 2; k++)
                {
                    float a = k == 0 ? 0f : 0.5015f, b = k == 0 ? 0.4985f : 1f;
                    Vector2 p = from + d * a, o = from + d * b, m = (p + o) * 0.5f;
                    s.Begin(DetailMat.Wood);
                    s.Fix(In(m.x - 0.45f, m.y - 0.35f, m.x + 0.45f, m.y + 0.35f));
                    Vector3 c = P(f, m.x, m.y, BraceFace);
                    Quaternion q = Q(f, turn);
                    Wood(s, c, q, new Vector3(all * (b - a), 0.10f, BraceFace - StudFace), h.Seed + salt + k, 0.008f, Faces.None);
                    Vector3 X = q * Vector3.right, Y = q * Vector3.up;
                    float u = all * (b - a) * 0.5f - 0.04f;
                    Nails(s, c - X * u - Y * 0.022f, c - X * (u - 0.01f) + Y * 0.024f, q);
                    Nails(s, c + X * u - Y * 0.022f, c + X * (u - 0.01f) + Y * 0.024f, q);
                    s.End();
                }
            }

            // bent steel angles with a bolt where the end studs stand on the plates
            void Fittings(float f)
            {
                int absent = mr.Int(0, 4);
                for (int i = 0; i < 4; i++)
                {
                    if (i == absent) continue;
                    float way = i % 2 == 0 ? 1f : -1f, x = i % 2 == 0 ? Frame89 : L - Frame89, y = i < 2 ? Frame89 : H - Frame89, up = i < 2 ? 1f : -1f;
                    s.Begin(DetailMat.Rust, endsAt: 25f);
                    s.Fix(In(x - 0.1f, y - 0.1f, x + 0.1f, y + 0.1f));
                    if (s.Level(0))
                    {
                        // one leg flat over the joint, one turned up along the stud
                        float z = StudFace + 0.003f;
                        s.Quad(P(f, x - way * 0.043f, y - up * 0.021f, z), P(f, x + way * 0.003f, y - up * 0.021f, z), P(f, x + way * 0.003f, y + up * 0.045f, z), P(f, x - way * 0.043f, y + up * 0.045f, z), new Vector3(0f, 0f, f));
                        DetailKit.One(s, 0, P(f, x + way * 0.0015f, y + up * 0.027f, StudFace - 0.018f), new Vector3(0.003f, 0.054f, 0.04f), Quaternion.identity, (way > 0f ? Faces.Left : Faces.Right) | (f > 0f ? Faces.Back : Faces.Front));
                        DetailKit.One(s, 0, P(f, x - way * 0.02f, y + up * 0.022f, StudFace + 0.0065f), new Vector3(0.015f, 0.015f, 0.007f), Quaternion.AngleAxis(mr.Range(0f, 90f), Vector3.forward), f > 0f ? Faces.Back : Faces.Front);
                    }
                    s.End();
                }
            }

            // a board on each narrow side, where the wall was cut flat, on some a strap over the joint
            void Ends()
            {
                int strap = !posts && mr.Chance(0.5f) ? mr.Int(0, 2) : -1;
                for (int e = -1; e <= 1; e += 2)
                {
                    float x = e < 0 ? 0f : L, cut = low ? H : H * r.Range(0.42f, 0.6f);
                    Quaternion q = Quaternion.LookRotation(new Vector3(e, 0f, 0f), Vector3.up) * Quaternion.AngleAxis(90f, Vector3.forward);
                    for (int k = 0; k < 2; k++)
                    {
                        float a = k == 0 ? 0.006f : cut + 0.003f, b = k == 0 ? cut : H - 0.004f;
                        if (b - a < 0.05f) continue;
                        Vector3 c = new Vector3(x + e * 0.014f, (a + b) * 0.5f, r.Bell() * 0.003f);
                        s.Begin(DetailMat.Wood);
                        s.Fix(In(x - 0.1f, a, x + 0.1f, b));
                        Wood(s, c, q, new Vector3(b - a, h.Thick, 0.014f), h.Seed + 200 + e * 3 + k, 0.004f);
                        Nails(s, c + new Vector3(0f, (b - a) * 0.5f - 0.05f, 0.02f), c - new Vector3(0f, (b - a) * 0.5f - 0.05f, 0.015f), q);
                        s.End();
                    }
                    if (strap != (e + 1) / 2) continue;
                    float y = low ? H * 0.5f : cut;
                    s.Begin(DetailMat.Rust);
                    s.Fix(In(x - 0.1f, y - 0.1f, x + 0.1f, y + 0.1f));
                    for (int l = 0; l < 2; l++)
                        if (s.Level(l)) DetailKit.One(s, l, new Vector3(x + e * 0.0158f, y, 0.008f), new Vector3(0.003f, 0.16f, 0.04f), Quaternion.identity, e > 0 ? Faces.Left : Faces.Right);
                    if (s.Level(0))
                        for (int k = -1; k <= 1; k += 2) DetailWood.Nail(s, new Vector3(x + e * 0.0175f, y + k * 0.055f, 0.008f), q, 0.012f);
                    s.End();
                }
            }

            // square timbers at the four corners of a thick wall, their sawn tops at uneven height
            void Posts()
            {
                for (int i = 0; i < 4; i++)
                {
                    float e = i < 2 ? -1f : 1f, f = i % 2 == 0 ? 1f : -1f, x = e < 0f ? Frame89 * 0.5f - (bench ? 0.012f : 0.018f) : L - Frame89 * 0.5f + (bench ? 0.012f : 0.018f);
                    float top = H + (bench ? 0.002f : low ? Cap + r.Range(0f, 0.004f) : r.Range(0f, 0.022f));
                    // behind the board face 12 mm proud, on the stud side clear of the studs
                    float z = (bench ? 0.022f : thick || f == side ? 0.040f : 0.053f) - Frame89 * 0.5f;
                    s.Begin(DetailMat.Wood);
                    s.Fix(In(x - 0.08f, 0f, x + 0.08f, H));
                    Vector3 c = P(f, x, (0.004f + top) * 0.5f, z + Frame89 * 0.5f);
                    Wood(s, c, Q(f, 90f), new Vector3(top - 0.004f, Frame89, Frame89), h.Seed + 220 + i, 0.004f, f > 0f ? Faces.Left : Faces.Right, 0.006f, Faces.All, bench ? 2 : 1);
                    Nails(s, c + new Vector3(0f, (top - 0.004f) * 0.3f, 0f), c - new Vector3(0f, (top - 0.004f) * 0.36f, 0f), Q(f, 0f), 0.012f);
                    s.End();
                }
            }

            // boards along the top of a low wall, a lip in front of a work bench
            void Caps()
            {
                int count = Mathf.Clamp(Mathf.RoundToInt(L / 1.0f), 2, 3), m = thick ? 2 : 1, odd = r.Int(0, count);
                float wide = h.Thick + (bench ? 0.044f : 0.052f), most = bench ? 0.022f : 0.028f;
                for (int j = 0; j < m; j++)
                {
                    float x = -r.Range(0.008f, most);
                    for (int k = 0; k < count; k++)
                    {
                        float a = x, b = k == count - 1 ? L + r.Range(0.008f, most) : L * (k + 1) / count + r.Range(-0.14f, 0.14f), w = wide / m - 0.005f;
                        x = b + 0.005f;
                        float lift = k == odd && j == 0 ? 0.004f : 0f, skew = lift > 0f ? (r.Chance(0.5f) ? 0.4f : -0.4f) : r.Bell() * 0.2f;
                        Quaternion q = Quaternion.AngleAxis(skew, Vector3.up) * Quaternion.AngleAxis(-90f, Vector3.right);
                        Vector3 c = new Vector3((a + b) * 0.5f, H + Cap + lift, (j - (m - 1) * 0.5f) * wide / m);
                        s.Begin(DetailMat.Wood);
                        s.Fix(In(a, H - 0.25f, b, H));
                        Wood(s, c, q, new Vector3(b - a, w, Cap), h.Seed + 300 + k * 2 + j, 0.008f, Faces.None, 0.003f);
                        float u = (b - a) * 0.5f - 0.04f, v = w * 0.28f;
                        Nails(s, c + new Vector3(-u, 0f, -v), c + new Vector3(-u + 0.008f, 0f, v), q, 0.01f);
                        Nails(s, c + new Vector3(u, 0f, -v), c + new Vector3(u - 0.006f, 0f, v), q, 0.01f);
                        s.End();
                    }
                }
                if (!bench) return;
                s.Begin(DetailMat.Wood);
                s.Fix(In(0f, H - 0.25f, L, H));
                Wood(s, P(side, L * 0.5f, H - 0.037f, 0.028f), Q(side, 0f), new Vector3(L + 0.02f, 0.07f, 0.019f), h.Seed + 330, 0.006f, Faces.None, 0.003f);
                if (s.Level(0))
                    for (int i = 0; i <= n; i++) Nails(s, P(side, xs[i] - 0.015f, H - 0.035f, 0.028f), P(side, xs[i] + 0.015f, H - 0.04f, 0.028f), Q(side, 0f));
                s.End();
            }

            // repair on the boards: a torn piece of rusty sheet or a board nailed across
            void Repair(float f)
            {
                float x = L * r.Range(0.28f, 0.72f), y = H * r.Range(0.32f, 0.68f);
                Quaternion q = Q(f, r.Bell() * 7f);
                if (r.Chance(0.55f))
                {
                    float cx = r.Range(0.20f, 0.26f), cy = r.Range(0.16f, 0.19f);
                    s.Begin(DetailMat.Rust);
                    s.Fix(In(x - cx, y - cy, x + cx, y + cy));
                    Vector3 c = P(f, x, y, 0.039f);
                    // one corner bent forward, the top edge torn
                    DetailKit.Slab(s, new[] { new Vector2(-cx, -cy), new Vector2(cx - 0.07f, -cy), new Vector2(cx, -cy + 0.065f), new Vector2(cx, cy * 0.82f),
                                              new Vector2(cx * 0.55f, cy), new Vector2(cx * 0.3f, cy * 0.72f), new Vector2(-cx * 0.05f, cy * 0.93f), new Vector2(-cx * 0.4f, cy * 0.78f), new Vector2(-cx, cy) }, 0.003f, c, q, 0f, false);
                    if (s.Level(0))
                    {
                        Vector3 At(float u, float v, float z) => c + q * new Vector3(u, v, z);
                        s.Tri(At(cx - 0.07f, -cy, 0.0016f), At(cx, -cy + 0.065f, 0.0016f), At(cx - 0.012f, -cy + 0.008f, 0.016f), q * new Vector3(0.2f, -0.2f, 1f));
                        for (int i = 0; i < 8; i++)
                        {
                            float u = i < 6 ? (i % 3 - 1) * (cx - 0.035f) : (i == 6 ? -1f : 1f) * (cx - 0.03f), v = i < 6 ? (i / 3 * 2 - 1) * (cy - 0.055f) : 0f;
                            DetailWood.Nail(s, At(u + mr.Range(-0.008f, 0.008f), v + mr.Range(-0.008f, 0.008f), 0.0016f), q, 0.013f);
                        }
                    }
                    s.End();
                    return;
                }
                float turn = r.Range(14f, 38f) * (r.Chance(0.5f) ? 1f : -1f), len = Mathf.Min(1.15f, L * 0.45f);
                Quaternion p = Q(f, turn);
                Vector3 m = P(f, Mathf.Clamp(x, len * 0.5f, L - len * 0.5f), Mathf.Clamp(y, 0.45f, H - 0.45f), 0.054f), X = p * Vector3.right, Y = p * Vector3.up;
                s.Begin(DetailMat.Wood);
                s.Fix(In(m.x - len * 0.45f, m.y - 0.2f, m.x + len * 0.45f, m.y + 0.2f));
                Wood(s, m, p, new Vector3(len, 0.13f, 0.024f), h.Seed + 400, 0.014f, Faces.None);
                float g = len * 0.5f - 0.05f;
                Nails(s, m - X * g - Y * 0.03f, m - X * (g - 0.02f) + Y * 0.032f, p);
                Nails(s, m + X * g - Y * 0.03f, m + X * (g - 0.02f) + Y * 0.032f, p);
                s.End();
            }
        }

        // ---------------------------------------------------------------- window cover

        /// <summary>The pack pallet (host box 0.6 x 0.53 x 2.6) boarded up into a closed breastwork on two skids. The core keeps the old mesh of a
        /// panel, so the boards lie just outside its box.</summary>
        private static void WindowCover(DetailHost h, DetailSink s)
        {
            var r = new DetailRng(h.Seed);
            bool onZ = h.LengthOnZ;
            float u0 = h.Length * 0.5f, v0 = h.Height * 0.5f, w0 = h.Thick * 0.5f, U = u0 + 0.022f, V = v0 + 0.022f, W = w0 + 0.024f;
            Vector3 along = onZ ? Vector3.forward : Vector3.right, across = onZ ? Vector3.right : Vector3.forward;
            Vector3 P(float u, float v, float w) => along * u + Vector3.up * v + across * w;
            void Piece(Vector3 c, Vector3 face, Vector3 run, float len, float wide, float deep, int salt, float jag = 0.006f)
            {
                Quaternion q = Quaternion.LookRotation(face, Vector3.Cross(face, run));
                Wood(s, c, q, new Vector3(len, wide, deep), h.Seed + salt, jag, Faces.Back, 0.003f);
            }
            void Head2(Vector3 at, Vector3 face) => Head(s, at, Quaternion.LookRotation(face, face.y > 0.5f ? Vector3.forward : Vector3.up), 0.01f);

            float[] stays = { -U + 0.09f, r.Range(-0.12f, 0.12f), U - 0.09f };
            s.Begin(DetailMat.Wood);
            // the two long faces: four courses, two of them jointed, three uprights nailed over them
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 out_ = across * side;
                float gap = r.Range(0.004f, 0.008f), tall = (V + v0 - gap * 3f) / 4f;
                for (int i = 0; i < 4; i++)
                {
                    // the lowest course hangs below the box to meet the skids
                    float y0 = -v0 + i * (tall + gap) - (i == 0 ? 0.028f : 0f), y1 = -v0 + i * (tall + gap) + tall;
                    float joint = i == 1 || i == 2 && r.Chance(0.6f) ? r.Range(-0.6f, 0.6f) : 2f * U;
                    for (int k = 0; k < 2; k++)
                    {
                        float a = k == 0 ? -U + r.Range(0f, 0.012f) : joint + 0.002f, b = k == 0 ? Mathf.Min(joint - 0.002f, U - r.Range(0f, 0.012f)) : U - r.Range(0f, 0.012f);
                        if (b - a < 0.1f) continue;
                        float proud = r.Range(-0.002f, 0f);
                        Piece(P((a + b) * 0.5f, (y0 + y1) * 0.5f, side * (W + proud)), out_, along, b - a, y1 - y0, 0.022f, 600 + i * 4 + k + side);
                        if (s.Level(0))
                            foreach (float x in stays)
                                if (x < a + 0.02f && x > a - 0.02f || x > b - 0.02f && x < b + 0.02f) Head2(P(x < a + 0.02f ? a + 0.03f : b - 0.03f, (y0 + y1) * 0.5f, side * (W + proud)), out_);
                    }
                }
                for (int j = 0; j < 3; j++)
                {
                    float top = V - r.Range(0f, 0.02f), foot = -v0 - 0.028f, x = stays[j] + r.Range(-0.01f, 0.01f);
                    Piece(P(x, (top + foot) * 0.5f, side * (W + 0.018f)), out_, Vector3.up, top - foot, 0.089f, 0.024f, 640 + j + side, 0.008f);
                    for (int i = 0; i < 4; i++) Head2(P(x + (i % 2 == 0 ? -0.018f : 0.02f), -v0 + 0.065f + i * 0.133f, side * (W + 0.018f)), out_);
                }
            }
            // the top: four boards, one of them short over a lower one
            float wide = (W * 2f - 0.021f) / 4f;
            int brief = r.Int(0, 4);
            for (int i = 0; i < 4; i++)
            {
                float w = -W + wide * 0.5f + i * (wide + 0.007f), a = -U - r.Range(0f, 0.012f), b = U + r.Range(0f, 0.012f), y = V + r.Range(-0.003f, 0.004f);
                if (i == brief)
                {
                    b -= 0.12f;
                    Piece(P(U - 0.09f, V - 0.018f, w), Vector3.up, along, 0.19f, wide, 0.022f, 660 + i, 0.004f);
                }
                Piece(P((a + b) * 0.5f, y, w), Vector3.up, along, b - a, wide, 0.022f, 650 + i, i == brief ? 0.035f : 0.006f);
                // black under the ends that reach past the end boards
                Black(s, P(a, y - 0.0222f, w - wide * 0.5f), P(a + 0.03f, y - 0.0222f, w - wide * 0.5f), P(a + 0.03f, y - 0.0222f, w + wide * 0.5f), P(a, y - 0.0222f, w + wide * 0.5f), Vector3.down, 0, 1);
                Black(s, P(b - 0.03f, y - 0.0222f, w - wide * 0.5f), P(b, y - 0.0222f, w - wide * 0.5f), P(b, y - 0.0222f, w + wide * 0.5f), P(b - 0.03f, y - 0.0222f, w + wide * 0.5f), Vector3.down, 0, 1);
                for (int j = 0; j < 3; j++) Head2(P(j == 1 ? stays[1] : Mathf.Clamp(stays[j], a + 0.04f, b - 0.05f), y, w), Vector3.up);
            }
            // the ends: three upright boards
            float upright = (W * 2f - 0.014f) / 3f;
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 3; i++)
                {
                    float w = -W + upright * 0.5f + i * (upright + 0.007f), top = V - 0.022f - r.Range(0f, 0.008f), foot = -v0 - r.Range(0.004f, 0.027f);
                    Piece(P(side * (U - 0.001f), (top + foot) * 0.5f, w), along * side, Vector3.up, top - foot, upright, 0.020f, 670 + i + side * 5);
                    Head2(P(side * (U - 0.001f), top - 0.05f, w), along * side);
                    Head2(P(side * (U - 0.001f), foot + 0.06f, w), along * side);
                }
            // the dark inside, seen through the joints
            float iu = u0 + 0.0008f, iv = V - 0.016f, iw = w0 + 0.0008f, low = -v0 - 0.028f;   // as low as the boards hang
            for (int side = -1; side <= 1; side += 2)
            {
                Black(s, P(-iu, low, side * iw), P(iu, low, side * iw), P(iu, iv, side * iw), P(-iu, iv, side * iw), across * side);
                Black(s, P(side * iu, low, -iw), P(side * iu, low, iw), P(side * iu, iv, iw), P(side * iu, iv, -iw), along * side);
            }
            Black(s, P(-iu, iv, -iw), P(iu, iv, -iw), P(iu, iv, iw), P(-iu, iv, iw), Vector3.up);
            Black(s, P(-iu, low, -iw), P(iu, low, -iw), P(iu, low, iw), P(-iu, low, iw), Vector3.down, 0, 2);
            // two skid blocks across, on the floor under the box
            for (int side = -1; side <= 1; side += 2)
            {
                float u = side * (U - 0.35f) + r.Range(-0.03f, 0.03f), skew = r.Range(-3f, 3f);
                Vector3 c = P(u, -v0 - 0.029f - 0.078f, r.Range(-0.008f, 0.008f));
                WoodGrain(s, h.Seed + 690 + side, 0.28f, 0.078f, 0.1f, false);
                DetailKit.Box(s, c, onZ ? new Vector3(0.56f, 0.156f, 0.10f) : new Vector3(0.10f, 0.156f, 0.56f), Quaternion.AngleAxis(skew, Vector3.up), 0.01f);
            }
            s.End();
        }
    }
}
