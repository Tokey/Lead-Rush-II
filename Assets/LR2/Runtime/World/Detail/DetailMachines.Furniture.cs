using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>Office and workshop: desk, lockers, chairs, bench, lantern, and the pallet racks.</summary>
    internal sealed partial class DetailMachines
    {
        /// <summary>Hurricane lantern: tank, side tubes, globe behind wires, chimney, bail.</summary>
        private static void Lantern(DetailHost h, DetailSink s)
        {
            Vector3 z = h.Size;
            float H = z.y, foot = -H * 0.5f, R = Mathf.Min(z.x, z.z) * 0.5f;
            Vector2 P(float r, float y) => new Vector2(r * R, y * H);
            Vector3 f = V(0f, foot, 0f);
            s.Begin(DetailMat.Host3);
            DetailKit.Lathe(s, f, Vector3.up, new[] { P(0.74f, 0f), P(0.78f, 0.02f), P(0.78f, 0.13f), P(0.70f, 0.17f), P(0.34f, 0.20f), P(0.34f, 0.25f), P(0.48f, 0.27f), P(0.48f, 0.29f), P(0f, 0.29f) }, 20);
            DetailKit.Lathe(s, f, Vector3.up, new[] { P(0.42f, 0.62f), P(0.46f, 0.64f), P(0.36f, 0.70f), P(0.30f, 0.72f), P(0.30f, 0.80f), P(0.44f, 0.82f), P(0.20f, 0.87f), P(0f, 0.88f) }, 18);
            for (int i = -1; i <= 1; i += 2)
                DetailKit.Tube(s, new[] { f + V(i * R * 0.62f, H * 0.14f, 0f), f + V(i * R * 0.80f, H * 0.24f, 0f), f + V(i * R * 0.80f, H * 0.62f, 0f), f + V(i * R * 0.26f, H * 0.78f, 0f) }, R * 0.10f, R * 0.3f, false, 8);
            s.Mat(DetailMat.Host2);
            DetailKit.Lathe(s, f, Vector3.up, new[] { P(0.36f, 0.29f), P(0.52f, 0.38f), P(0.55f, 0.45f), P(0.48f, 0.54f), P(0.36f, 0.63f) }, 18);
            s.Mat(DetailMat.Host);
            for (int k = 0; k < 2; k++)
            {
                var ring = new Vector3[14];
                for (int i = 0; i < ring.Length; i++) { float a = i * Mathf.PI * 2f / ring.Length; ring[i] = f + V(Mathf.Cos(a) * R * 0.60f, H * (0.40f + k * 0.11f), Mathf.Sin(a) * R * 0.60f); }
                DetailKit.Tube(s, ring, 0.0022f, 0f, false, 4, true);
            }
            DetailKit.Drum(s, f + V(0f, H * 0.18f, -R * 0.55f), V(0f, 0.6f, -0.8f), R * 0.16f, R * 0.14f, 0.002f, 10, false);
            DetailKit.Tube(s, new[] { f + V(-R * 0.86f, H * 0.60f, 0f), f + V(-R * 0.70f, H * 0.93f, 0.01f), f + V(0f, H * 0.995f, 0.015f), f + V(R * 0.70f, H * 0.93f, 0.01f), f + V(R * 0.86f, H * 0.60f, 0f) }, 0.003f, 0.06f, true, 6);
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ pallet racks

        // folded post, (depth into the board from the aisle front, across the face): two ribs 4 mm proud, a groove down each side
        private static readonly DetailSection RackPost = PostSection();
        private static DetailSection PostSection()
        {
            float[] p = { -6,-46, -6,-37, -10,-35, -10,-29, -6,-27, -6,27, -10,29, -10,35, -6,37, -6,46, 22,46, 27,41, 37,41, 42,46, 70,46, 70,-46, 42,-46, 37,-41, 27,-41, 22,-46 };
            var o = new Vector2[p.Length / 2];
            // the sweep up a post has its x against the depth
            for (int i = 0; i < o.Length; i++) o[i] = new Vector2(-p[i * 2], p[i * 2 + 1]) * 0.001f;
            return new DetailSection(o, new[] { new Vector2(0.006f, -0.046f), new Vector2(0.006f, 0.046f), new Vector2(-0.070f, 0.046f), new Vector2(-0.070f, -0.046f) }, 0.006f);
        }

        /// <summary>Six-sided bolt or hook head: sides and top, only close by.</summary>
        private static void Head(DetailSink s, Vector3 at, Vector3 n, float r, float high)
        {
            Vector3 u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, v = Vector3.Cross(n, u), top = at + n * high;
            Vector3 P(int k) => u * (Mathf.Cos(k * Mathf.PI / 3f) * r) + v * (Mathf.Sin(k * Mathf.PI / 3f) * r);
            for (int k = 0; k < 6; k++) s.Quad(at + P(k), at + P(k + 1), top + P(k + 1), top + P(k), (P(k) + P(k + 1)).normalized);
            for (int k = 1; k < 5; k++) s.Tri(top + P(0), top + P(k), top + P(k + 1), n);
        }

        /// <summary>C channel of a brace on the face that looks along <paramref name="n"/>, its open side outward. Back side left out.</summary>
        private static void Channel(DetailSink s, int level, Vector3 a, Vector3 b, Vector3 n)
        {
            Vector3 d = (b - a).normalized, v = Vector3.Cross(d, n).normalized;
            const float half = 0.020f, deep = 0.016f, t = 0.003f;
            if (level >= 2) { Vector3 m = n * (deep * 0.5f), w = v * half; s.Quad(a - w + m, b - w + m, b + w + m, a + w + m, n); return; }
            bool open = level == 0;
            Vector3 z = n * deep, f = n * t;
            for (int i = -1; i <= 1; i += 2)
            {
                Vector3 o = v * (i * half), q = v * (i * (half - t));
                s.Quad(a + o, b + o, b + o + z, a + o + z, v * i);
                // the lip is a thin wedge, closed at its ends by one triangle each
                if (open)
                {
                    s.Quad(a + q + f, b + q + f, b + o + z, a + o + z, (-v * i) * 0.97f + n * 0.23f);
                    s.Tri(a + o + f, a + q + f, a + o + z, -d); s.Tri(b + o + f, b + q + f, b + o + z, d);
                }
            }
            Vector3 e = v * (open ? half - t : half), g = open ? f : z;
            s.Quad(a - e + g, b - e + g, b + e + g, a + e + g, n);
            Vector3 c = v * half;
            // the brace stands a little off the post and the sheet: without a back one looks into it from the side
            s.Quad(a - c, b - c, b + c, a + c, -n);
            s.Quad(a - c, a + c, a + c + g, a - c + g, -d); s.Quad(b - c, b + c, b + c + g, b - c + g, d);
        }

        /// <summary>The upright is a solid yellow board that opens under fire and stays; on it come the two folded posts with their slots, a dark
        /// profiled guard sheet on both faces, bolted channel bracing, feet and column guards. Nothing goes past 3 cm.</summary>
        private static void Upright(DetailHost h, DetailSink s)
        {
            s.At = h.WallSpace;
            float L = h.Length, H = h.Height, half = h.Thick * 0.5f;
            const int cuts = 2;
            var r = new DetailRng(h.Seed, 31);
            Rect Held(float x0, float y0, float x1, float y1) => Rect.MinMaxRect(Mathf.Clamp(x0, 0f, L), y0, Mathf.Clamp(x1, 0f, L), y1);
            for (int e = 0; e < 2; e++)
            {
                float x = e == 0 ? 0f : L, sx = e == 0 ? -1f : 1f;
                // x at a depth into the board from this front
                float X(float depth) => x - sx * depth;
                Rect Post(float y0, float y1) => Held(Mathf.Min(X(0f), X(0.075f)), y0, Mathf.Max(X(0f), X(0.075f)), y1);
                for (int k = 0; k < cuts; k++)
                {
                    float y0 = H * k / cuts, y1 = H * (k + 1) / cuts;
                    s.Begin(DetailMat.Host);
                    s.Fix(Post(y0, y1));
                    DetailKit.Sweep(s, RackPost, new[] { V(x, y0, 0f), V(x, y1, 0f) }, V(0f, 0f, -sx), false, false);
                    s.Mat(DetailMat.DarkMetal);
                    if (k == cuts - 1) DetailKit.Box(s, V(X(0.030f), H, 0f), V(0.082f, 0.004f, 0.094f), 0f, Faces.Bottom);
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (!s.Level(l) || s.Error(l) > 0.0045f) continue;
                        // teardrop slots, two columns to the aisle and one on each side
                        float step = l == 0 ? 0.05f : 0.10f;
                        // none behind the column guard
                        for (float y = 0.28f; y < 2.40f; y += step)
                        {
                            if (y < y0 || y >= y1) continue;
                            for (int i = -1; i <= 1; i += 2) Slot(V(X(-0.0066f), y, i * 0.018f), V(0f, 0f, 1f), V(sx, 0f, 0f), 0.012f, 0.007f, 0.022f);
                        }
                        if (l > 0) continue;
                        for (float y = 0.23f; y < 2.55f; y += 0.10f)
                        {
                            if (y < y0 || y >= y1) continue;
                            for (int i = -1; i <= 1; i += 2) Slot(V(X(0.011f), y, i * 0.0466f), V(1f, 0f, 0f), V(0f, 0f, i), 0.010f, 0.007f, 0.018f);
                        }
                    }
                    s.End();
                    void Slot(Vector3 m, Vector3 along, Vector3 n, float wide, float narrow, float high)
                    {
                        // wider above than below, as the hooks need it
                        Vector3 a = along * (narrow * 0.5f), b = along * (wide * 0.5f), v = Vector3.up * (high * 0.5f);
                        s.Quad(m - a - v, m + a - v, m + b + v, m - b + v, n);
                    }
                }
                // foot plate with anchors, under one post in two a rusty shim
                bool shim = r.Chance(0.5f);
                float turn = r.Range(-6f, 6f), lift = shim ? 0.004f : 0f;
                s.Begin(DetailMat.DarkMetal, endsAt: 40f);
                s.Fix(Held(Mathf.Min(X(-0.05f), X(0.10f)), 0f, Mathf.Max(X(-0.05f), X(0.10f)), 0.15f));
                DetailKit.Box(s, V(X(0.022f), lift + 0.004f, 0f), V(0.13f, 0.008f, 0.17f), 0.002f, Faces.Bottom);
                for (int i = -1; i <= 1; i += 2) DetailKit.Bolt(s, V(X(0.022f), lift + 0.008f, i * 0.066f), Vector3.up, 0.014f, false, 0.025f);
                if (shim)
                {
                    s.Mat(DetailMat.Rust);
                    DetailKit.Box(s, V(X(0.022f), 0.002f, 0f), V(0.11f, 0.004f, 0.14f), Quaternion.AngleAxis(turn, Vector3.up), 0f, Faces.Bottom);
                }
                s.End();
                // column guard: bent plate round the post front, knocked about
                float lean = Mathf.Tan(r.Range(-1f, 1f) * Mathf.Deg2Rad), dent = r.Chance(0.25f) ? 0.007f : 0f;
                s.Begin(DetailMat.DarkMetal);
                s.Fix(Post(0.008f, 0.27f));
                for (int l = 0; l < s.Levels && l < 3; l++)
                {
                    if (!s.Level(l)) continue;
                    Vector3 G(float y, float w, float depth) => V(X(depth), y, w + y * lean);
                    Vector3 front = V(sx, 0f, 0f);
                    if (l == 2)
                    {
                        for (int i = -1; i <= 1; i += 2) s.Quad(G(0.008f, -0.060f, -0.028f), G(0.008f, 0.060f, -0.028f), G(0.262f, 0.060f, -0.028f), G(0.262f, -0.060f, -0.028f), front * i);
                        continue;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        float y0 = k == 0 ? 0.008f : k == 1 ? 0.135f : 0.245f, y1 = k == 0 ? 0.135f : k == 1 ? 0.245f : 0.27f;
                        float w0 = 0.060f, w1 = k == 2 ? 0.036f : 0.060f, d0 = -0.028f + (k == 1 ? dent : 0f), d1 = -0.028f + (k == 0 ? dent : 0f);
                        s.Quad(G(y0, -w0, d0), G(y0, w0, d0), G(y1, w1, d1), G(y1, -w1, d1), front);
                        s.Quad(G(y0, -w0, d0 + 0.005f), G(y0, w0, d0 + 0.005f), G(y1, w1, d1 + 0.005f), G(y1, -w1, d1 + 0.005f), -front);
                        for (int i = -1; i <= 1; i += 2) s.Quad(G(y0, i * w0, d0), G(y0, i * w0, d0 + 0.005f), G(y1, i * w1, d1 + 0.005f), G(y1, i * w1, d1), V(0f, k == 2 ? 0.7f : 0f, i));
                    }
                    s.Quad(G(0.27f, -0.036f, -0.028f), G(0.27f, 0.036f, -0.028f), G(0.27f, 0.036f, -0.023f), G(0.27f, -0.036f, -0.023f), Vector3.up);
                    // the two returns
                    for (int i = -1; i <= 1; i += 2)
                    {
                        float w0 = i * 0.051f, w1 = i * 0.056f;
                        s.Quad(G(0.008f, w1, -0.024f), G(0.008f, w1, 0.030f), G(0.22f, w1, 0.030f), G(0.245f, w1, -0.024f), V(0f, 0f, i));
                        s.Quad(G(0.008f, w0, -0.024f), G(0.008f, w0, 0.030f), G(0.22f, w0, 0.030f), G(0.245f, w0, -0.024f), V(0f, 0f, -i));
                        s.Quad(G(0.008f, w0, 0.030f), G(0.008f, w1, 0.030f), G(0.22f, w1, 0.030f), G(0.22f, w0, 0.030f), -front);
                        s.Quad(G(0.22f, w0, 0.030f), G(0.22f, w1, 0.030f), G(0.245f, w1, -0.024f), G(0.245f, w0, -0.024f), Vector3.up);
                    }
                }
                s.End();
            }
            // guard sheet in two heights, trapezoid ribs; the yellow shows as a band under and over it
            float xa = 0.070f, xb = L - 0.070f, xc = L * 0.5f;
            for (int n = 0; n < 2; n++)
            {
                float y0 = n == 0 ? 0.17f : 1.30f, y1 = n == 0 ? 1.33f : 2.44f, plane = half + 0.0015f + n * 0.0015f;
                s.Begin(DetailMat.Rust);
                s.Fix(Held(xa, y0, xb, y1));
                for (int i = -1; i <= 1; i += 2)
                {
                    float shift = r.Range(-0.008f, 0.008f), tilt = Mathf.Tan(r.Range(-0.4f, 0.4f) * Mathf.Deg2Rad);
                    int bent = r.Chance(0.33f) ? (r.Chance(0.5f) ? -1 : 1) : 0;
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (!s.Level(l)) continue;
                        Vector3 P(float x, float y, float d) => V(x, y + shift + (x - xc) * tilt, i * (plane + d));
                        if (l >= 2) { s.Quad(P(xa, y0, 0.0005f), P(xb, y0, 0.0005f), P(xb, y1, 0.0005f), P(xa, y1, 0.0005f), V(0f, 0f, i)); continue; }
                        int ribs = Mathf.Max(1, Mathf.RoundToInt((xb - xa) / 0.11f));
                        float pitch = (xb - xa) / ribs;
                        var line = new System.Collections.Generic.List<Vector2>(ribs * 4 + 2) { new Vector2(xa, 0f) };
                        for (int k = 0; k < ribs; k++)
                        {
                            float at = xa + k * pitch;
                            line.Add(new Vector2(at + pitch * 0.17f, 0f)); line.Add(new Vector2(at + pitch * 0.31f, 0.011f));
                            line.Add(new Vector2(at + pitch * 0.69f, 0.011f)); line.Add(new Vector2(at + pitch * 0.83f, 0f));
                        }
                        line.Add(new Vector2(xb, 0f));
                        // the narrow slot between sheet and board is closed at the posts
                        foreach (float ex in new[] { xa, xb })
                            s.Quad(V(ex, y0 + shift + (ex - xc) * tilt, i * (half + 0.0002f)), V(ex, y0 + shift + (ex - xc) * tilt, i * plane),
                                V(ex, y1 + shift + (ex - xc) * tilt, i * plane), V(ex, y1 + shift + (ex - xc) * tilt, i * (half + 0.0002f)), V(ex < xc ? -1f : 1f, 0f, 0f));
                        for (int k = 0; k + 1 < line.Count; k++)
                        {
                            Vector2 p = line[k], q = line[k + 1];
                            Vector3 nn = V(-(q.y - p.y), 0f, i * (q.x - p.x)).normalized;
                            // one lower corner now and then bent out
                            float bp = bent != 0 && (bent < 0 ? k == 0 : k + 2 == line.Count) ? (bent < 0 ? 0.009f : 0f) : 0f;
                            float bq = bent != 0 && (bent < 0 ? k == 0 : k + 2 == line.Count) ? (bent > 0 ? 0.009f : 0f) : 0f;
                            float ym = bp + bq > 0f ? y0 + 0.28f : y0;
                            if (bp + bq > 0f) s.Quad(P(p.x, y0, p.y + bp), P(q.x, y0, q.y + bq), P(q.x, ym, q.y), P(p.x, ym, p.y), nn);
                            s.Quad(P(p.x, ym, p.y), P(q.x, ym, q.y), P(q.x, y1, q.y), P(p.x, y1, p.y), nn);
                        }
                    }
                }
                s.End();
            }
            // bracing: yellow channels bolted on the ribs, horizontals and a zigzag, both faces
            const int fields = 4;
            float a = 0.055f, b = L - 0.055f, low = 0.15f, st = 0.582f, zb = half + 0.014f;
            for (int k = 0; k < fields; k++)
            {
                float y0 = low + st * k, y1 = y0 + st;
                bool last = k == fields - 1;
                s.Begin(DetailMat.Host);
                s.Fix(Held(a, y0 - 0.02f, b, y1 + (last ? 0.02f : 0f)));
                for (int l = 0; l < s.Levels && l < 4; l++)
                {
                    if (!s.Level(l)) continue;
                    for (int i = -1; i <= 1; i += 2)
                    {
                        Vector3 n = V(0f, 0f, i);
                        float z = i * zb;
                        Channel(s, l, V(a, y0, z), V(b, y0, z), n);
                        Channel(s, l, V((k & 1) == 0 ? a + 0.02f : b - 0.02f, y0 + 0.030f, z - i * 0.001f), V((k & 1) == 0 ? b - 0.02f : a + 0.02f, y1 - 0.030f, z - i * 0.001f), n);
                        if (last) Channel(s, l, V(a, y1, z), V(b, y1, z), n);
                    }
                }
                s.Mat(DetailMat.DarkMetal);
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l) || s.Error(l) > 0.004f) continue;
                    for (int i = -1; i <= 1; i += 2)
                        for (int j = -1; j <= 1; j += 2)
                        {
                            float x = j < 0 ? a + 0.018f : b - 0.018f;
                            Head(s, V(x, y0, i * (zb + 0.003f)), V(0f, 0f, i), 0.010f, 0.005f);
                            if (last) Head(s, V(x, y1, i * (zb + 0.003f)), V(0f, 0f, i), 0.010f, 0.005f);
                        }
                }
                s.End();
            }
            // load plate on one upright in four
            if ((h.Seed & 3) == 0 && L > 0.9f)
            {
                float z = half + 0.015f;
                var q = Quaternion.AngleAxis(r.Range(-1.5f, 1.5f), Vector3.forward);
                Vector3 c = V(0.28f, 1.75f, z);
                s.Begin(DetailMat.Host, endsAt: 40f);
                s.Fix(Held(0.12f, 1.64f, 0.44f, 1.86f));
                DetailKit.Box(s, c, V(0.30f, 0.21f, 0.004f), q, 0f, Faces.Back);
                s.Mat(DetailMat.DarkMetal);
                for (int k = 0; k < 3; k++)
                {
                    float wide = 0.22f - k * 0.05f;
                    DetailKit.Box(s, c + q * V((wide - 0.24f) * 0.5f, 0.055f - k * 0.05f, 0.002f), V(wide, k == 0 ? 0.026f : 0.016f, 0.002f), q, 0f, Faces.Back);
                }
                for (int k = 0; k < 4; k++) DetailKit.Rivet(s, c + q * V(((k & 1) * 2 - 1) * 0.136f, ((k & 2) - 1) * 0.091f, 0.002f), Vector3.forward, 0.010f);
                s.End();
            }
        }

        /// <summary>Extrusion of a closed outline given as (across z, height) along x; the middle may hang.</summary>
        private static void Beam(DetailSink s, Vector2[] o, float x0, float x1, float y, float z, float sag)
        {
            float area = 0f;
            for (int k = 0, j = o.Length - 1; k < o.Length; j = k++) area += o[j].x * o[k].y - o[k].x * o[j].y;
            float turn = area < 0f ? -1f : 1f, xm = (x0 + x1) * 0.5f;
            int parts = sag > 0f ? 2 : 1;
            for (int k = 0; k < o.Length; k++)
            {
                Vector2 p = o[k], q = o[(k + 1) % o.Length], g = (q - p).normalized;
                Vector3 n = V(0f, -g.x * turn, g.y * turn);
                for (int i = 0; i < parts; i++)
                {
                    float a = i == 0 ? x0 : xm, b = i == parts - 1 ? x1 : xm, ya = y - (i == 1 ? sag : 0f), yb = y - (parts == 2 && i == 0 ? sag : 0f);
                    s.Quad(V(a, ya + p.y, z + p.x), V(b, yb + p.y, z + p.x), V(b, yb + q.y, z + q.x), V(a, ya + q.y, z + q.x), n);
                }
            }
        }

        /// <summary>Shelf of a rack: two step beams hooked into the posts, bars front to back, and on them sawn boards or a wire mesh.</summary>
        private static void Shelf(DetailHost h, DetailSink s)
        {
            Vector3 z = h.Size;
            bool longX = z.x >= z.z;
            if (!longX) s.At = DetailSink.Matrix(Vector3.zero, Quaternion.AngleAxis(90f, Vector3.up));
            float L = h.Length, D = h.Thick, top = z.y * 0.5f, t = 0.026f;
            int bays = Mathf.Max(1, Mathf.RoundToInt(L / 2.6f));
            float bay = L / bays;
            var r = new DetailRng(h.Seed, 7);
            bool mesh = (h.Seed & 3) == 0;
            // step beam, (outward, up) from its middle: a notch for the deck on the inner top corner, a groove in the face
            float[] step = { -25,-50, -21,-54, 21,-54, 25,-50, 25,-15, 22,-12, 22,12, 25,15, 25,50, 21,54, 2,54, 0,52, 0,22, -21,22, -25,18 };
            float[] plain = { -25,-54, 25,-54, 25,54, -25,54 };
            Vector2[] Section(float[] p, int side)
            {
                var o = new Vector2[p.Length / 2];
                for (int i = 0; i < o.Length; i++) o[i] = new Vector2(side * p[i * 2], p[i * 2 + 1]) * 0.001f;
                return o;
            }
            float yb = top + 0.004f - 0.054f;
            for (int k = 0; k < bays; k++)
            {
                float x0 = -L * 0.5f + bay * k, x1 = x0 + bay, xm = (x0 + x1) * 0.5f;
                s.Begin(DetailMat.Rust);
                for (int i = -1; i <= 1; i += 2)
                {
                    float zc = i * (D * 0.5f - 0.021f), sag = r.Range(0f, 0.004f);
                    Vector3 out_ = V(0f, 0f, i);
                    s.Mat(DetailMat.Rust);
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (!s.Level(l)) continue;
                        Beam(s, Section(l < 2 ? step : plain, i), x0 + 0.042f, x1 - 0.042f, yb, zc, l < 2 ? sag : 0f);
                    }
                    // end connectors: an angle plate over the post front with two hooks and the locking pin
                    for (int e = 0; e < 2; e++)
                    {
                        float x = e == 0 ? x0 : x1, g = e == 0 ? 1f : -1f, back = D * 0.5f + 0.006f, face = back + 0.005f;
                        Vector3 C(float t_, float y, float d) => V(x + g * t_, top + y, i * d);
                        var plate = new[] { new Vector2(0.005f, 0.012f), new Vector2(0.050f, 0.012f), new Vector2(0.050f, -0.100f), new Vector2(0.024f, -0.170f), new Vector2(0.005f, -0.170f) };
                        s.Mat(DetailMat.Rust);
                        for (int l = 0; l < s.Levels && l < 3; l++)
                        {
                            if (!s.Level(l)) continue;
                            if (l == 2) { s.Quad(C(0.005f, 0.012f, face), C(0.050f, 0.012f, face), C(0.050f, -0.140f, face), C(0.005f, -0.170f, face), out_); continue; }
                            for (int j = 1; j + 1 < plate.Length; j++) s.Tri(C(plate[0].x, plate[0].y, face), C(plate[j].x, plate[j].y, face), C(plate[j + 1].x, plate[j + 1].y, face), out_);
                            // seen from behind where it stands out beside the post
                            for (int j = 1; j + 1 < plate.Length; j++) s.Tri(C(plate[0].x, plate[0].y, back), C(plate[j].x, plate[j].y, back), C(plate[j + 1].x, plate[j + 1].y, back), -out_);
                            for (int j = 0; j < plate.Length; j++)
                            {
                                Vector2 p = plate[j], q = plate[(j + 1) % plate.Length], d = (q - p).normalized;
                                s.Quad(C(p.x, p.y, back), C(q.x, q.y, back), C(q.x, q.y, face), C(p.x, p.y, face), V(-d.y * g, d.x, 0f));
                            }
                            // the second leg, along the beam face
                            DetailKit.One(s, l, C(0.058f, -0.050f, D * 0.5f + 0.006f), V(0.028f, 0.108f, 0.004f), Quaternion.identity);
                        }
                        s.Mat(DetailMat.DarkMetal);
                        for (int l = 0; l < s.Levels; l++)
                        {
                            if (!s.Level(l) || s.Error(l) > 0.004f) continue;
                            Head(s, C(0.020f, -0.016f, face), out_, 0.009f, 0.004f);
                            Head(s, C(0.020f, -0.118f, face), out_, 0.009f, 0.004f);
                            Head(s, C(0.034f, -0.064f, face), out_, 0.0055f, 0.006f);
                        }
                    }
                }
                // bars from beam to beam under the deck, lighter under a mesh so that they show against it
                s.Mat(mesh ? DetailMat.Rust : DetailMat.DarkMetal);
                int bars = bay > 2.6f ? 3 : 2;
                float barTop = top - (mesh ? 0.012f : t);
                for (int j = 1; j <= bars; j++)
                    for (int l = 0; l < s.Levels && l < 3; l++)
                        DetailKit.One(s, l, V(x0 + bay * j / (bars + 1), barTop - 0.013f, 0f), V(0.04f, 0.026f, D - 0.092f), Quaternion.identity, l < 2 ? Faces.Back | Faces.Front : Faces.All & ~Faces.Bottom);
                s.End();
                float wide = bay - 0.02f;
                if (mesh)
                {
                    s.Begin(DetailMat.DarkMetal);
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (!s.Level(l)) continue;
                        float e = s.Error(l);
                        DetailKit.One(s, l, V(xm, top - 0.010f, 0f), V(wide, 0.004f, D - 0.046f), Quaternion.identity, e > 0.0045f ? Faces.Ends : Faces.None);
                    }
                    // galvanised wires gone rusty
                    s.Mat(DetailMat.Rust);
                    // and the same mesh seen from below: flat strips just under the plate
                    for (int l = 0; l < 2 && l < s.Levels; l++)
                    {
                        if (!s.Level(l)) continue;
                        float y = top - 0.0128f;
                        void Strip(float x0_, float z0_, float x1_, float z1_) => s.Quad(V(x0_, y, z0_), V(x1_, y, z0_), V(x1_, y, z1_), V(x0_, y, z1_), Vector3.down);
                        for (int i = -1; i <= 1; i++) Strip(xm - wide * 0.5f, i * D * 0.22f - 0.005f, xm + wide * 0.5f, i * D * 0.22f + 0.005f);
                        int under = Mathf.Max(2, Mathf.RoundToInt(wide / (l == 0 ? 0.2f : 0.3f)));
                        for (int i = 1; i < under; i++) { float x = xm - wide * 0.5f + wide * i / under; Strip(x - 0.004f, -D * 0.5f + 0.03f, x + 0.004f, D * 0.5f - 0.03f); }
                    }
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (!s.Level(l) || s.Error(l) > 0.0045f) continue;
                        int across = Mathf.RoundToInt(wide / 0.1f);
                        for (int i = 0; i <= across; i++)
                            DetailKit.One(s, l, V(x0 + 0.013f + (wide - 0.006f) * i / across, top - 0.001f, 0f), V(0.006f, 0.006f, D - 0.05f), Quaternion.identity, Faces.Bottom | Faces.Back | Faces.Front);
                        for (int i = 0; i < 6; i++)
                            DetailKit.One(s, l, V(xm, top - 0.002f, -0.475f + i * 0.19f), V(wide, 0.006f, 0.006f), Quaternion.identity, Faces.Bottom | Faces.Ends);
                    }
                    s.End();
                    continue;
                }
                s.Begin(DetailMat.Wood);
                int n = Mathf.Max(4, Mathf.RoundToInt(wide / 0.19f));
                float st = wide / n;
                int seed = h.Seed + k * 977;
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    float e = s.Error(l);
                    if (e > 0.012f) { s.Uv(new Vector2(0.65f, 1f), Vector2.zero, true); DetailKit.One(s, l, V(xm, top - t * 0.5f, 0f), V(wide, t, D - 0.05f), Quaternion.identity, Faces.Front | Faces.Back | Faces.Ends); continue; }
                    for (int i = 0; i < n; i++)
                    {
                        // no two boards lie alike
                        var b = new DetailRng(seed + i, 11);
                        float x = x0 + 0.01f + st * (i + 0.5f), drop = b.Range(0f, 0.003f), slide = b.Range(-0.006f, 0.006f), yaw = b.Range(-0.6f, 0.6f);
                        DetailWood.Plank(s, l, V(x, top - t * 0.5f - drop, slide), Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.LookRotation(Vector3.up, Vector3.right),
                            V(D - 0.062f, st - 0.007f, t), seed + i, l < 2 ? 0.006f : 0f, 0f, l < 2 ? Faces.None : Faces.Ends | Faces.Top | Faces.Bottom);
                    }
                    // the gaps are dark: a plate inside the thickness of the boards
                    DetailWood.Dark(s, false);
                    DetailKit.One(s, l, V(xm, top - 0.018f, 0f), V(bay - 0.03f, 0.004f, D - 0.06f), Quaternion.identity, Faces.Ends);
                }
                s.End();
            }
        }
    }
}
