using System;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// Control desk: folded sheet housing in three bays, doors on posts, one bay open with its rails and cables, a sloping desk with
    /// instruments, a hood with a visor, removable panels behind. Levels are written by hand: 0 all, 1 no screws or print, 2 plain
    /// shapes, 3 body and dark fields, 4 the outline.
    /// </summary>
    internal sealed partial class DetailMachines
    {
        /// <summary>Which of the two desks a host shows: the north one has the handset on its cradle.</summary>
        private static int ConsoleMake(DetailHost h) => h.ToWorld.GetColumn(3).z > 0f ? 0 : 1;

        private static void Console(DetailHost h, DetailSink s)
        {
            Vector3 z = h.Size;
            int make = ConsoleMake(h);
            float foot = -z.y * 0.5f;
            // the floor lies a little under the box
            float fl = -Mathf.Clamp(h.ToWorld.GetColumn(3).y - z.y * 0.5f, 0f, 0.04f);
            var front = new Side(new Vector3(0f, foot, -0.45f), Vector3.right, Vector3.back);
            var rear = new Side(new Vector3(0f, foot, 0.45f), Vector3.left, Vector3.forward);
            Vector3 up = new Vector3(0f, 0.3183f, 0.9480f);
            var desk = new Side { O = new Vector3(0f, foot + 0.848f, -0.452f), X = Vector3.right, Y = up, Z = new Vector3(0f, up.z, -up.y) };
            Vector3 lean = new Vector3(0f, 0.984f, 0.177f);
            var hood = new Side { O = new Vector3(0f, foot + 1.080f, 0.240f), X = Vector3.right, Y = lean, Z = new Vector3(0f, lean.z, -lean.y) };
            var r = new DetailRng(h.Seed, 31);
            int open = make == 0 ? 1 : 4;

            s.Begin(DetailMat.Host);
            Housing(s, foot, fl);
            ConsoleFront(s, front, open, h.Seed);
            ConsoleBay(s, front, DoorX(open), fl, h.Seed);
            ConsoleDesk(s, desk, make, h.Seed);
            Handset(s, desk, foot, make);
            ConsoleHood(s, hood, foot, h.Seed);
            ConsoleRear(s, rear, fl, r);
            s.End();
        }

        private static float DoorX(int k) => (k / 2 - 1) * 0.8f + (k % 2 * 2 - 1) * 0.188f;

        // ------------------------------------------------------------------------------------------------ shared small shapes

        /// <summary>Outline (depth, height over the foot) pushed along x with chamfered ends.</summary>
        private static void Prism(DetailSink s, int lo, int hi, float foot, Vector2[] p, float x0, float x1, float c)
        {
            var inner = c > 0f ? DetailKit.Inset(p, c) : p;
            var t = DetailKit.Triangulate(inner);
            int n = p.Length;
            Vector3 At(float x, Vector2 v) => new Vector3(x, foot + v.y, v.x);
            for (int l = lo; l <= hi; l++)
            {
                if (!On(s, l)) continue;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    Vector2 g = (p[j] - p[i]).normalized;
                    Vector3 nn = new Vector3(0f, -g.x, g.y);
                    s.Quad(At(x0 + c, p[i]), At(x0 + c, p[j]), At(x1 - c, p[j]), At(x1 - c, p[i]), nn);
                    if (c <= 0f) continue;
                    s.Quad(At(x0, inner[i]), At(x0, inner[j]), At(x0 + c, p[j]), At(x0 + c, p[i]), (nn + Vector3.left).normalized);
                    s.Quad(At(x1 - c, p[i]), At(x1 - c, p[j]), At(x1, inner[j]), At(x1, inner[i]), (nn + Vector3.right).normalized);
                }
                for (int i = 0; i < t.Count; i += 3)
                {
                    s.Tri(At(x0, inner[t[i]]), At(x0, inner[t[i + 1]]), At(x0, inner[t[i + 2]]), Vector3.left);
                    s.Tri(At(x1, inner[t[i]]), At(x1, inner[t[i + 1]]), At(x1, inner[t[i + 2]]), Vector3.right);
                }
            }
        }

        /// <summary>Round wire or bar through the points, with fixed sides at the levels lo to hi. Cut to fit at the bends.</summary>
        private static void Wire(DetailSink s, int lo, int hi, int sides, float radius, params Vector3[] p)
        {
            int m = p.Length;
            var from = new Vector3[m - 1, sides];
            var to = new Vector3[m - 1, sides];
            var nn = new Vector3[m - 1, sides];
            Vector3 before = DetailKit.Dir(p[1] - p[0]), x = DetailKit.Across(before);
            for (int i = 0; i + 1 < m; i++)
            {
                Vector3 d = DetailKit.Dir(p[i + 1] - p[i]);
                x = Quaternion.FromToRotation(before, d) * x;
                x = DetailKit.Dir(x - d * Vector3.Dot(x, d));
                before = d;
                Vector3 y = Vector3.Cross(d, x);
                Vector3 a = i > 0 ? DetailKit.Dir(d + DetailKit.Dir(p[i] - p[i - 1])) : d, b = i + 2 < m ? DetailKit.Dir(d + DetailKit.Dir(p[i + 2] - p[i + 1])) : d;
                for (int k = 0; k < sides; k++)
                {
                    float w = (k + 0.5f) * Mathf.PI * 2f / sides;
                    Vector3 o = (x * Mathf.Cos(w) + y * Mathf.Sin(w)) * radius;
                    nn[i, k] = o / radius;
                    from[i, k] = p[i] + o - (Vector3.Dot(d, a) > 0.5f ? d * (Vector3.Dot(o, a) / Vector3.Dot(d, a)) : Vector3.zero);
                    to[i, k] = p[i + 1] + o - (Vector3.Dot(d, b) > 0.5f ? d * (Vector3.Dot(o, b) / Vector3.Dot(d, b)) : Vector3.zero);
                }
            }
            for (int l = lo; l <= hi; l++)
            {
                if (!On(s, l)) continue;
                for (int i = 0; i + 1 < m; i++)
                    for (int k = 0; k < sides; k++)
                    {
                        int j = (k + 1) % sides;
                        s.Q(s.V(from[i, k], nn[i, k], new Vector2(k * radius, 0f)), s.V(from[i, j], nn[i, j], new Vector2((k + 1) * radius, 0f)),
                            s.V(to[i, j], nn[i, j], new Vector2((k + 1) * radius, 0.05f)), s.V(to[i, k], nn[i, k], new Vector2(k * radius, 0.05f)));
                    }
                for (int e = 0; e < 2; e++)
                {
                    var ring = e == 0 ? from : to;
                    int i = e * (m - 2);
                    Vector3 n = DetailKit.Dir(e == 0 ? p[0] - p[1] : p[m - 1] - p[m - 2]);
                    for (int k = 1; k + 1 < sides; k++) s.Tri(ring[i, 0], ring[i, k], ring[i, k + 1], n);
                }
            }
        }

        /// <summary>A smooth line through the points (centripetal spline), <paramref name="steps"/> pieces to each span.</summary>
        private static Vector3[] Smooth(Vector3[] p, int steps)
        {
            var o = new Vector3[(p.Length - 1) * steps + 1];
            for (int i = 0; i + 1 < p.Length; i++)
            {
                Vector3 b = p[i], c = p[i + 1], a = i > 0 ? p[i - 1] : b * 2f - c, d = i + 2 < p.Length ? p[i + 2] : c * 2f - b;
                float t1 = Mathf.Sqrt(Mathf.Max((b - a).magnitude, 1e-4f)), t2 = t1 + Mathf.Sqrt(Mathf.Max((c - b).magnitude, 1e-4f)), t3 = t2 + Mathf.Sqrt(Mathf.Max((d - c).magnitude, 1e-4f));
                for (int k = 0; k < steps; k++)
                {
                    float t = Mathf.Lerp(t1, t2, k / (float)steps);
                    Vector3 a1 = a * ((t1 - t) / t1) + b * (t / t1), a2 = b * ((t2 - t) / (t2 - t1)) + c * ((t - t1) / (t2 - t1)), a3 = c * ((t3 - t) / (t3 - t2)) + d * ((t - t2) / (t3 - t2));
                    Vector3 b1 = a1 * ((t2 - t) / t2) + a2 * (t / t2), b2 = a2 * ((t3 - t) / (t3 - t1)) + a3 * ((t - t1) / (t3 - t1));
                    o[i * steps + k] = b1 * ((t2 - t) / (t2 - t1)) + b2 * ((t - t1) / (t2 - t1));
                }
            }
            o[o.Length - 1] = p[p.Length - 1];
            return o;
        }

        /// <summary>Flat frame between an outer and an inner rectangle, from depth z0 out to z1.</summary>
        private static void Ring(DetailSink s, in Side f, int lo, int hi, float cx, float cy, float w, float h, float iw, float ih, float z0, float z1)
        {
            Slope(s, f, lo, hi, cx, cy, w, h, z0, w, h, z1);
            Around(s, f, lo, hi, cx - w * 0.5f, cy - h * 0.5f, cx + w * 0.5f, cy + h * 0.5f, cx - iw * 0.5f, cy - ih * 0.5f, cx + iw * 0.5f, cy + ih * 0.5f, z1);
            Slope(s, f, lo, hi, cx, cy, iw, ih, z1, iw, ih, z0);
        }

        private static void Rect2(DetailSink s, in Side f, int lo, int hi, float cx, float cy, float w, float h, float z)
            => Flat(s, f, lo, hi, cx - w * 0.5f, cy - h * 0.5f, cx + w * 0.5f, cy + h * 0.5f, z);

        /// <summary>A thin straight mark from (x0, y0) to (x1, y1).</summary>
        private static void Stroke(DetailSink s, in Side f, int lo, int hi, float x0, float y0, float x1, float y1, float w, float z)
        {
            var d = new Vector2(x1 - x0, y1 - y0).normalized * (w * 0.5f);
            for (int l = lo; l <= hi; l++)
                if (On(s, l)) s.Quad(f.P(x0 - d.y, y0 + d.x, z), f.P(x0 + d.y, y0 - d.x, z), f.P(x1 + d.y * 0.6f, y1 - d.x * 0.6f, z), f.P(x1 - d.y * 0.6f, y1 + d.x * 0.6f, z), f.Z);
        }

        /// <summary>Louvre lips pressed out of a sheet at depth z, over dark slots.</summary>
        private static void Lips(DetailSink s, in Side f, float cx, float cy, float width, int count, float pitch, float z)
        {
            float w = width * 0.5f, high = count * pitch;
            s.Mat(DetailMat.DarkMetal);
            Rect2(s, f, 0, 1, cx, cy, width + 0.020f, high + 0.008f, z + 0.0006f);
            // further out the lips are gone: three thin slots and not one black block
            for (int i = -1; i <= 1; i++) Rect2(s, f, 2, 2, cx, cy + i * high * 0.31f, width, 0.006f, z + 0.0008f);
            s.Mat(DetailMat.Host);
            for (int i = 0; i < count; i++)
            {
                float y = cy + high * 0.5f - 0.004f - i * pitch;
                for (int l = 0; l < 2; l++)
                {
                    if (!On(s, l)) continue;
                    Vector3 a = f.P(cx - w, y, z + 0.001f), b = f.P(cx + w, y, z + 0.001f), c = f.P(cx + w - 0.006f, y - 0.010f, z + 0.008f), d = f.P(cx - w + 0.006f, y - 0.010f, z + 0.008f);
                    s.Quad(a, b, c, d, f.D(0f, 0.57f, 0.82f));
                    if (l != 0) continue;
                    Vector3 c0 = f.P(cx - w + 0.006f, y - 0.010f, z + 0.001f), c1 = f.P(cx + w - 0.006f, y - 0.010f, z + 0.001f);
                    s.Tri(a, d, c0, -f.X);
                    s.Tri(b, c, c1, f.X);
                    s.Mat(DetailMat.DarkMetal);
                    s.Tri(a, d, c0, f.X);
                    s.Tri(b, c, c1, -f.X);
                    s.Mat(DetailMat.Host);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ housing

        private static Vector2 M(float d, float y) => new Vector2(d * 0.001f, y * 0.001f);

        private static void Housing(DetailSink s, float foot, float fl)
        {
            var body = new[] { M(-450, 95), M(450, 95), M(450, 1165), M(430, 1185), M(258, 1180), M(240, 1080), M(-452, 848), M(-450, 806) };
            var far = new[] { M(-450, 95), M(450, 95), M(450, 1185), M(258, 1180), M(240, 1080), M(-452, 848) };
            s.Mat(DetailMat.Host);
            for (int k = -1; k <= 1; k++) Prism(s, 0, 2, foot, body, k * 0.8f - 0.398f, k * 0.8f + 0.398f, 0.003f);
            Prism(s, 3, 3, foot, body, -1.205f, 1.205f, 0f);
            // dark inside the seams
            s.Mat(DetailMat.DarkMetal);
            Prism(s, 0, 2, foot, DetailKit.Inset(body, 0.006f), -1.206f, 1.206f, 0f);
            s.Mat(DetailMat.Host);
            Prism(s, 4, 4, foot, far, -1.224f, 1.224f, 0f);
            // end cheeks, proud of the housing all round
            var cheek = DetailKit.Inset(body, 0.010f);
            for (int k = -1; k <= 1; k += 2)
            {
                s.Mat(DetailMat.Host);
                Prism(s, 0, 2, foot, cheek, k * 1.214f - 0.010f, k * 1.214f + 0.010f, 0.005f);
                Prism(s, 3, 3, foot, cheek, k * 1.214f - 0.010f, k * 1.214f + 0.010f, 0f);
                var end = new Side(new Vector3(k * 1.224f, foot, 0f), new Vector3(0f, 0f, k), new Vector3(k, 0f, 0f));
                float vx = -0.04f * k;
                s.Mat(DetailMat.DarkMetal);
                Rect2(s, end, 0, 2, vx, 0.33f, 0.232f, 0.132f, 0.0008f);
                s.Mat(DetailMat.Host);
                Ring(s, end, 0, 1, vx, 0.33f, 0.260f, 0.160f, 0.228f, 0.128f, 0f, 0.005f);
                for (int i = 0; i < 4; i++) Plate(s, end, 0, 1, vx, 0.330f + (i - 1.5f) * 0.026f, 0.228f, 0.011f, 0f, 0.0045f, 0.002f);
                s.Mat(DetailMat.DarkMetal);
                foreach (var p in new[] { M(-405, 150), M(405, 150), M(-405, 760), M(405, 760), M(330, 1120) }) Head(s, end, p.x * k, p.y, 0f, 0.013f);
            }
            // plinth: dark recess down to the floor, kick plates before and behind
            s.Mat(DetailMat.DarkMetal);
            float low = fl;
            var recess = new[] { M(-444, 0), M(444, 0), M(444, 96), M(-444, 96) };
            recess[0].y = recess[1].y = low;
            Prism(s, 0, 4, foot, recess, -1.197f, 1.197f, 0f);
            for (int side = 0; side < 2; side++)
            {
                var f = new Side(new Vector3(0f, foot, side == 0 ? -0.45f : 0.45f), side == 0 ? Vector3.right : Vector3.left, side == 0 ? Vector3.back : Vector3.forward);
                for (int k = 0; k < 3; k++)
                {
                    var p = f.At((k - 1) * 0.797f, (low + 0.088f) * 0.5f + 0.002f, side == 0 && k == 2 ? -0.35f : 0f);
                    float high = 0.084f - low;
                    Plate(s, p, 0, 1, 0f, 0f, 0.794f, high, -0.006f, 0.006f, 0.002f);
                    Rect2(s, p, 2, 2, 0f, 0f, 0.794f, high, 0.006f);
                    for (int i = 0; i < 4; i++) Head(s, p, (i - 1.5f) * 0.245f, high * 0.22f, 0.006f, 0.010f);
                }
                // drip flange under the doors
                s.Mat(DetailMat.Host);
                Plate(s, f, 0, 2, 0f, 0.102f, 2.40f, 0.012f, 0f, 0.008f, 0.002f);
                s.Mat(DetailMat.DarkMetal);
            }
            // rail before the desk edge
            float ry = foot + 0.827f, rz = -0.466f;
            Wire(s, 0, 1, 8, 0.0135f, new Vector3(-1.19f, ry, rz), new Vector3(1.19f, ry, rz));
            Wire(s, 2, 2, 4, 0.0135f, new Vector3(-1.19f, ry, rz), new Vector3(1.19f, ry, rz));
            for (int k = -2; k <= 2; k++)
            {
                Turn(s, 0, 1, new Vector3(k * 0.57f, ry, -0.450f), Vector3.back, 6, R(0.015f, 0f), R(0.015f, 0.004f), R(0.008f, 0.006f), R(0.008f, 0.012f));
                Turn(s, 0, 0, new Vector3(k * 0.57f - 0.017f, ry, rz), Vector3.right, 8, R(0f, 0f), R(0.0145f, 0f), R(0.0145f, 0.034f), R(0f, 0.034f));
            }
        }

        // ------------------------------------------------------------------------------------------------ front

        private static void ConsoleFront(DetailSink s, in Side f, int open, int seed)
        {
            var r = new DetailRng(seed, 33);
            // dark behind the gaps
            s.Mat(DetailMat.DarkMetal);
            Rect2(s, f, 0, 2, 0f, 0.450f, 2.36f, 0.670f, 0.001f);
            s.Mat(DetailMat.Host);
            for (int k = 0; k < 4; k++)
            {
                float x = k == 0 ? -1.189f : k == 1 ? -0.4f : k == 2 ? 0.4f : 1.189f, w = k == 0 || k == 3 ? 0.022f : 0.042f;
                Plate(s, f, 0, 2, x, 0.4475f, w, 0.685f, 0f, 0.014f, 0.003f);
                if (k == 1 || k == 2) continue;
                // the end posts stand past the body: without a back one looks into them from the slot beside the cheek
                for (int l = 0; l <= 2; l++)
                    if (On(s, l)) s.Quad(f.P(x - w * 0.5f, 0.105f, 0f), f.P(x + w * 0.5f, 0.105f, 0f), f.P(x + w * 0.5f, 0.790f, 0f), f.P(x - w * 0.5f, 0.790f, 0f), -f.Z);
            }
            for (int k = 0; k < 6; k++)
            {
                if (k == open) continue;
                float hinge = k % 2 == 0 ? -1f : 1f;
                var d = f.At(DoorX(k), 0.450f, r.Range(-0.25f, 0.25f));
                if (k == 2)
                {
                    // this one has not been shut properly
                    var q = Quaternion.AngleAxis(0.6f, Vector3.up);
                    Vector3 pin = d.P(hinge * 0.186f, 0f, 0.002f);
                    d.O = pin + q * (d.O - pin); d.X = q * d.X; d.Z = q * d.Z;
                }
                s.Mat(DetailMat.Host);
                Plate(s, d, 0, 1, 0f, 0f, 0.372f, 0.660f, 0.002f, 0.014f, 0.003f);
                Plate(s, d, 0, 1, 0f, 0f, 0.300f, 0.560f, 0.014f, 0.0185f, 0.0045f);
                Slope(s, d, 2, 2, 0f, 0f, 0.372f, 0.660f, 0f, 0.372f, 0.660f, 0.014f);
                Rect2(s, d, 2, 3, 0f, 0f, 0.372f, 0.660f, 0.014f);
                // hinge knuckles on the outer edge
                s.Mat(DetailMat.DarkMetal);
                for (int i = -1; i <= 1; i++)
                {
                    Vector3 at = d.P(hinge * 0.186f, i * 0.240f - 0.030f, 0.0165f);
                    Turn(s, 0, 0, at, d.Y, 6, R(0f, 0f), R(0.0058f, 0f), R(0.0058f, 0.060f), R(0f, 0.060f));
                    Turn(s, 1, 1, at, d.Y, 4, R(0.0058f, 0f), R(0.0058f, 0.060f), R(0f, 0.060f));
                }
                // swing handle
                var g = d.At(-hinge * 0.135f, 0.070f);
                Plate(s, g, 0, 1, 0f, 0f, 0.038f, 0.132f, 0.0185f, 0.022f, 0.002f);
                Turn(s, 0, 0, g.P(0f, -0.048f, 0.022f), g.Z, 8, R(0.008f, 0f), R(0.007f, 0.004f), R(0f, 0.004f));
                var grip = g.At(0f, 0.040f, r.Range(-8f, 8f));
                Plate(s, grip, 0, 1, 0f, -0.045f, 0.022f, 0.104f, 0.020f, 0.0255f, 0.003f);
                Rect2(s, grip, 2, 2, 0f, -0.045f, 0.028f, 0.110f, 0.0145f);
                Turn(s, 0, 1, grip.P(0f, 0f, 0.022f), grip.Z, 8, R(0.012f, 0f), R(0.011f, 0.005f), R(0f, 0.005f));
                if (k == 0 || k == 3 || k == 5) Lips(s, d, 0f, -0.175f, 0.210f, 6, 0.024f, 0.0185f);
                if (k == 2)
                {
                    s.Mat(DetailMat.Paint);
                    Plate(s, d, 0, 1, 0f, 0.225f, 0.140f, 0.060f, 0.0185f, 0.0205f, 0.001f);
                    Rect2(s, d, 2, 2, 0f, 0.225f, 0.140f, 0.060f, 0.020f);
                    s.Mat(DetailMat.DarkMetal);
                    Rect2(s, d, 0, 1, 0f, 0.237f, 0.100f, 0.012f, 0.021f);
                    Rect2(s, d, 0, 0, -0.012f, 0.217f, 0.076f, 0.006f, 0.021f);
                    Rect2(s, d, 0, 0, -0.022f, 0.206f, 0.056f, 0.006f, 0.021f);
                    for (int i = 0; i < 4; i++) Head(s, d, ((i & 1) * 2 - 1) * 0.062f, 0.225f + ((i & 2) - 1) * 0.022f, 0.0205f, 0.007f);
                }
                else
                {
                    // small warning tag
                    s.Mat(DetailMat.Paint);
                    if (k == 0 || k == 5) Plate(s, d, 0, 1, -0.01f, 0.190f, 0.090f, 0.050f, 0.0185f, 0.020f, 0.0008f);
                    s.Mat(DetailMat.DarkMetal);
                    if (k == 0 || k == 5) Rect2(s, d, 0, 1, -0.01f, 0.190f, 0.062f, 0.008f, 0.0206f);
                }
            }
        }

        /// <summary>The bay without its door: a raised surround, rails with terminals and relays, loose cables, the door on the floor.</summary>
        private static void ConsoleBay(DetailSink s, in Side f, float x, float low, int seed)
        {
            var r = new DetailRng(seed, 8);
            s.Mat(DetailMat.Host);
            Ring(s, f, 0, 2, x, 0.450f, 0.384f, 0.680f, 0.344f, 0.640f, 0f, 0.022f);
            Around(s, f, 3, 3, x - 0.192f, 0.110f, x + 0.192f, 0.790f, x - 0.172f, 0.130f, x + 0.172f, 0.770f, 0.022f);
            s.Mat(DetailMat.Host3);
            Rect2(s, f, 0, 3, x, 0.450f, 0.344f, 0.640f, 0.0016f);
            Rect2(s, f, 4, 4, x, 0.450f, 0.372f, 0.660f, 0.002f);
            // empty hinge knuckles
            s.Mat(DetailMat.DarkMetal);
            float side = x < 0f ? 1f : -1f;
            for (int i = -1; i <= 1; i += 2) Turn(s, 0, 1, f.P(x + side * 0.182f, 0.45f + i * 0.240f - 0.015f, 0.026f), Vector3.up, 8, R(0f, 0f), R(0.0058f, 0f), R(0.0058f, 0.030f), R(0f, 0.030f));
            // rails
            s.Mat(DetailMat.Paint);
            foreach (float y in new[] { 0.610f, 0.405f })
            {
                Plate(s, f, 0, 1, x, y, 0.332f, 0.035f, 0.002f, 0.008f, 0.0015f);
                Rect2(s, f, 2, 2, x, y, 0.332f, 0.035f, 0.008f);
            }
            // two rows of terminals, two of them gone
            int gone = r.Int(0, 12), gone2 = 12 + r.Int(0, 12);
            for (int i = 0; i < 24; i++)
            {
                if (i == gone || i == gone2) continue;
                float tx = x - 0.157f + i * 0.013f + (i >= 12 ? 0.004f : 0f);
                s.Mat(i % 12 == 11 || i % 7 == 3 ? DetailMat.Rubber : DetailMat.DarkMetal);
                Slope(s, f, 0, 0, tx, 0.610f, 0.0112f, 0.046f, 0.008f, 0.0112f, 0.046f, 0.018f);
                Rect2(s, f, 0, 0, tx, 0.610f, 0.0112f, 0.046f, 0.018f);
                s.Mat(DetailMat.Paint);
                Rect2(s, f, 0, 0, tx, 0.625f, 0.0045f, 0.0045f, 0.0186f);
                Rect2(s, f, 0, 0, tx, 0.595f, 0.0045f, 0.0045f, 0.0186f);
            }
            s.Mat(DetailMat.DarkMetal);
            for (int i = 0; i < 2; i++)
            {
                Slope(s, f, 1, 2, x - 0.0815f + i * 0.163f, 0.610f, 0.154f, 0.046f, 0.008f, 0.154f, 0.046f, 0.018f);
                Rect2(s, f, 1, 2, x - 0.0815f + i * 0.163f, 0.610f, 0.154f, 0.046f, 0.018f);
            }
            // relays
            for (int i = 0; i < 3; i++)
            {
                float rx = x - 0.100f + i * 0.092f + (i == 2 ? 0.014f : 0f);
                var c = f.At(rx, 0.405f, i == 1 ? r.Range(-5f, 5f) : 0f);
                s.Mat(i == 1 ? DetailMat.DarkMetal : DetailMat.Rubber);
                Plate(s, c, 0, 1, 0f, 0f, 0.064f, 0.076f, 0.008f, 0.021f, 0.003f);
                Slope(s, c, 2, 2, 0f, 0f, 0.064f, 0.076f, 0.008f, 0.064f, 0.076f, 0.021f);
                Rect2(s, c, 2, 2, 0f, 0f, 0.064f, 0.076f, 0.021f);
                s.Mat(DetailMat.Paint);
                Rect2(s, c, 0, 1, 0f, -0.020f, 0.046f, 0.018f, 0.0216f);
                Turn(s, 0, 0, c.P(0f, 0.014f, 0.0208f), c.Z, 8, R(0.011f, 0f), R(0.010f, 0.003f), R(0f, 0.003f));
                s.Mat(DetailMat.DarkMetal);
                Rect2(s, c, 0, 0, 0f, 0.014f, 0.0035f, 0.018f, 0.0244f);
            }
            // slotted duct, its cover half gone
            s.Mat(DetailMat.DarkMetal);
            Plate(s, f, 0, 1, x - 0.085f, 0.510f, 0.164f, 0.042f, 0.002f, 0.019f, 0.002f);
            Rect2(s, f, 2, 2, x, 0.510f, 0.336f, 0.040f, 0.019f);
            Rect2(s, f, 0, 1, x + 0.085f, 0.510f, 0.166f, 0.012f, 0.006f);
            for (int i = 0; i < 9; i++)
                for (int k = -1; k <= 1; k += 2)
                {
                    float tx = x + 0.009f + i * 0.019f;
                    Slope(s, f, 0, 0, tx, 0.510f + k * 0.0145f, 0.010f, 0.013f, 0.002f, 0.010f, 0.013f, 0.019f);
                    Rect2(s, f, 0, 0, tx, 0.510f + k * 0.0145f, 0.010f, 0.013f, 0.019f);
                    if (i == 0) Rect2(s, f, 1, 1, x + 0.085f, 0.510f + k * 0.0145f, 0.166f, 0.010f, 0.019f);
                }
            // the piece of cover, hanging by one end
            var cover = f.At(x + 0.070f, 0.300f, 62f);
            Plate(s, cover, 0, 1, 0f, 0f, 0.150f, 0.040f, 0.006f, 0.012f, 0.0015f);
            // cables: they sag from the terminals over to one side and run down there as one loom
            float loom = x - 0.150f;
            for (int i = 0; i < 8; i++)
            {
                s.Mat(i % 3 == 1 ? DetailMat.DarkMetal : DetailMat.Rubber);
                float ax = x - 0.152f + i * 0.042f + r.Range(-0.008f, 0.008f), lx = loom + (i % 4) * 0.0065f, lz = 0.011f + (i / 4) * 0.007f + (i % 2) * 0.002f;
                var p = new[] { f.P(ax, 0.590f, 0.012f), f.P(Mathf.Lerp(ax, lx, 0.30f), 0.528f - i * 0.006f + r.Range(-0.008f, 0.008f), 0.0235f), f.P(Mathf.Lerp(ax, lx, 0.80f), 0.455f - i * 0.012f, 0.022f),
                    f.P(lx, 0.310f - i * 0.004f, lz + 0.003f), f.P(lx + 0.003f, 0.142f, lz) };
                // the last one is cut and hangs beside the others
                if (i == 7) { p[3] = f.P(lx + 0.030f, 0.335f, 0.018f); p[4] = f.P(lx + 0.052f, 0.255f + r.Range(-0.02f, 0.02f), 0.020f); }
                Wire(s, 0, 0, 4, 0.0045f, Smooth(p, 3));
                Wire(s, 1, 1, 3, 0.0050f, p[0], p[1], p[2], p[3], p[4]);
                if (i % 2 == 0) Wire(s, 2, 2, 3, 0.006f, p[0], p[2], p[4]);
                if (i == 7) { s.Mat(DetailMat.Paint); Turn(s, 0, 0, p[4], (p[4] - p[3]).normalized, 6, R(0f, 0f), R(0.005f, 0f), R(0.0045f, 0.012f), R(0f, 0.012f)); }
            }
            // two ties hold the loom
            s.Mat(DetailMat.DarkMetal);
            foreach (float y in new[] { 0.265f, 0.180f }) Plate(s, f, 0, 1, loom + 0.011f, y, 0.040f, 0.011f, 0.002f, 0.027f, 0.003f);
            // one cable runs out over the sill to the floor
            s.Mat(DetailMat.Rubber);
            var run = new[] { f.P(x - 0.03f, 0.590f, 0.014f), f.P(x - 0.09f, 0.300f, 0.018f), f.P(x - 0.075f, 0.150f, 0.020f), f.P(x - 0.072f, 0.128f, 0.0265f), f.P(x - 0.070f, 0.105f, 0.026f),
                f.P(x - 0.082f, 0.040f, 0.022f), f.P(x - 0.085f, low + 0.014f, 0.050f), f.P(x - 0.040f, low + 0.006f, 0.120f), f.P(x + 0.075f, low + 0.006f, 0.190f) };
            Wire(s, 0, 0, 6, 0.0048f, run);
            Wire(s, 1, 2, 4, 0.0050f, run[0], run[2], run[3], run[5], run[6], run[8]);
            // the door on the floor
            float turn = r.Range(13f, 22f) * (r.Chance(0.5f) ? 1f : -1f);
            var q = Quaternion.AngleAxis(turn, Vector3.up);
            var d = new Side { O = f.P(x + 0.07f * side, low + 0.002f, 0.300f), X = q * Vector3.right, Y = q * Vector3.forward, Z = Vector3.up };
            s.Mat(DetailMat.Host);
            Plate(s, d, 0, 2, 0f, 0f, 0.660f, 0.372f, 0f, 0.011f, 0.003f);
            Rect2(s, d, 3, 4, 0f, 0f, 0.660f, 0.372f, 0.008f);
            // seen from inside: the folded edge and a stiffener
            Ring(s, d, 0, 1, 0f, 0f, 0.620f, 0.332f, 0.590f, 0.302f, 0.011f, 0.0135f);
            Plate(s, d, 0, 1, 0.02f, 0f, 0.040f, 0.302f, 0.011f, 0.014f, 0.001f);
            s.Mat(DetailMat.DarkMetal);
            Rect2(s, d, 0, 1, -0.235f, 0.040f, 0.030f, 0.100f, 0.0115f);
            for (int i = -1; i <= 1; i++) Rect2(s, d, 0, 0, i * 0.240f, 0.180f, 0.050f, 0.012f, 0.0142f);
        }

        // ------------------------------------------------------------------------------------------------ desk

        /// <summary>Square panel meter: bezel, pale dial with a scale, needle, cover and lens. state 1: lens gone, needle bent; 2: lens cracked.</summary>
        private static void Meter(DetailSink s, in Side f, float cx, float cy, float z, float size, float at, int state)
        {
            float k = size / 0.096f;
            var c = f.At(cx, cy);
            s.Mat(DetailMat.DarkMetal);
            Ring(s, c, 0, 1, 0f, 0f, size, size, size - 0.016f * k, size - 0.016f * k, z, z + 0.014f);
            Slope(s, c, 2, 2, 0f, 0f, size, size, z, size, size, z + 0.008f);
            Around(s, c, 2, 2, -size * 0.5f, -size * 0.5f, size * 0.5f, size * 0.5f, -size * 0.38f, -size * 0.38f, size * 0.38f, size * 0.38f, z + 0.008f);
            s.Mat(DetailMat.Paint);
            Rect2(s, c, 0, 2, 0f, 0f, size - 0.016f * k, size - 0.016f * k, z + 0.003f);
            Rect2(s, c, 3, 3, 0f, 0f, size * 0.8f, size * 0.8f, z + 0.002f);
            s.Mat(DetailMat.DarkMetal);
            float py = -0.026f * k, rad = 0.054f * k;
            Vector2 Arm(float deg, float len) => new Vector2(Mathf.Sin(deg * Mathf.Deg2Rad) * len, py + Mathf.Cos(deg * Mathf.Deg2Rad) * len);
            for (int i = 0; i <= 8; i++)
            {
                float deg = -42f + i * 10.5f;
                Vector2 a = Arm(deg, rad * (i % 4 == 0 ? 0.80f : 0.88f)), b = Arm(deg, rad);
                Stroke(s, c, 0, 0, a.x, a.y, b.x, b.y, 0.0018f * k, z + 0.0036f);
            }
            Vector2 tip = Arm(state == 1 ? -52f : at, rad * 0.96f);
            Stroke(s, c, 0, 1, 0f, py, tip.x, tip.y, 0.0030f * k, z + 0.0048f);
            Stroke(s, c, 2, 2, 0f, py, tip.x, tip.y, 0.006f * k, z + 0.0048f);
            Plate(s, c, 0, 1, 0f, -size * 0.5f + 0.020f * k, size - 0.018f * k, 0.022f * k, z + 0.003f, z + 0.009f, 0.0015f);
            s.Mat(DetailMat.Paint);
            Rect2(s, c, 0, 0, 0f, -size * 0.5f + 0.020f * k, 0.022f * k, 0.006f * k, z + 0.0096f);
            s.Mat(DetailMat.DarkMetal);
            for (int i = -1; i <= 1; i += 2) Head(s, c, i * size * 0.36f, -size * 0.5f + 0.020f * k, z + 0.009f, 0.007f);
            if (state == 1) return;
            if (state == 2)
            {
                s.Mat(DetailMat.Paint);
                Stroke(s, c, 0, 1, -0.012f, 0.006f, 0.038f * k, 0.030f * k, 0.0014f, z + 0.0125f);
                Stroke(s, c, 0, 0, -0.012f, 0.006f, -0.036f * k, 0.026f * k, 0.0010f, z + 0.0125f);
                Stroke(s, c, 0, 0, -0.012f, 0.006f, 0.004f, -0.020f * k, 0.0010f, z + 0.0125f);
            }
            s.Mat(DetailMat.Glass);
            Rect2(s, c, 0, 1, 0f, 0f, size - 0.016f * k, size - 0.016f * k, z + 0.012f);
        }

        private static void ConsoleDesk(DetailSink s, in Side f, int make, int seed)
        {
            var r = new DetailRng(seed, 21);
            const float face = 0.003f, t0 = 0.375f;
            for (int k = -1; k <= 1; k++)
            {
                s.Mat(DetailMat.DarkMetal);
                Rect2(s, f, 0, 2, k * 0.8f, t0, 0.756f, 0.576f, 0.0006f);
                s.Mat(k == 0 ? DetailMat.DarkMetal : DetailMat.Paint);
                Plate(s, f, 0, 1, k * 0.8f, t0, 0.740f, 0.560f, 0f, face, 0.0015f);
                Rect2(s, f, 2, 3, k * 0.8f, t0, 0.740f, 0.560f, face);
                s.Mat(k == 0 ? DetailMat.Paint : DetailMat.DarkMetal);
                for (int i = 0; i < 6; i++) Turn(s, 0, 0, f.P(k * 0.8f + (i % 3 - 1) * 0.355f, t0 + (i < 3 ? -0.265f : 0.265f), face), f.Z, 8, R(0.006f, 0f), R(0.004f, 0.0028f), R(0f, 0.0028f));
            }
            // rear edge strip
            s.Mat(DetailMat.DarkMetal);
            Plate(s, f, 0, 1, 0f, 0.700f, 2.36f, 0.010f, 0f, 0.006f, 0.002f);

            // left bay: push buttons with legends
            float x0 = -0.8f;
            for (int row = 0; row < 3; row++)
                for (int k = 0; k < 6; k++)
                {
                    float x = x0 - 0.215f + k * 0.086f, t = 0.165f + row * 0.090f;
                    bool gone = r.Chance(0.12f);
                    var cap = r.Chance(0.3f) ? DetailMat.Host3 : r.Chance(0.3f) ? DetailMat.Host : DetailMat.Rubber;
                    float high = r.Range(0.009f, 0.013f);
                    s.Mat(DetailMat.DarkMetal);
                    Vector3 at = f.P(x, t, face);
                    Turn(s, 0, 0, at, f.Z, 6, R(0.0165f, 0f), R(0.0140f, 0.004f), R(0f, 0.004f));
                    Rect2(s, f, 0, 0, x, t + 0.031f, 0.046f, 0.015f, face + 0.0012f);
                    if (gone) { Turn(s, 0, 1, at, f.Z, 8, R(0.0105f, 0.0046f), R(0f, 0.0046f)); }
                    else
                    {
                        s.Mat(cap);
                        Turn(s, 0, 0, at, f.Z, 6, R(0.0115f, 0.004f), R(0.0105f, high), R(0f, high + 0.0022f));
                        Turn(s, 1, 1, at, f.Z, 6, R(0.015f, 0f), R(0.0125f, high), R(0f, high));
                    }
                    s.Mat(DetailMat.Paint);
                    Rect2(s, f, 0, 0, x - 0.002f, t + 0.031f, 0.030f - (k * 7 + row) % 3 * 0.005f, 0.004f, face + 0.0018f);
                }
            s.Mat(DetailMat.DarkMetal);
            for (int row = 0; row < 3; row++) Rect2(s, f, 2, 2, x0, 0.165f + row * 0.090f, 0.455f, 0.022f, face + 0.001f);
            // emergency stop
            {
                float x = x0 + 0.305f, t = 0.250f;
                Plate(s, f, 0, 1, x, t, 0.072f, 0.072f, face, face + 0.004f, 0.0015f);
                Vector3 at = f.P(x, t, face + 0.004f);
                s.Mat(DetailMat.Paint);
                Turn(s, 0, 1, at, f.Z, 12, R(0.027f, 0f), R(0.025f, 0.005f), R(0.014f, 0.005f));
                s.Mat(DetailMat.Rubber);
                Turn(s, 0, 0, at, f.Z, 12, R(0.011f, 0f), R(0.011f, 0.018f), R(0.020f, 0.019f), R(0.0205f, 0.025f), R(0.015f, 0.031f), R(0f, 0.033f));
                Turn(s, 1, 2, at, f.Z, 8, R(0.012f, 0f), R(0.020f, 0.022f), R(0f, 0.030f));
            }
            for (int k = 0; k < 4; k++) Meter(s, f, x0 - 0.240f + k * 0.160f, 0.540f, face, 0.096f, r.Range(-38f, 30f), k == 2 ? 1 : 0);

            // middle bay: monitor in its bezel
            s.Mat(DetailMat.Host);
            const float mt = 0.485f;
            Slope(s, f, 0, 2, 0f, mt, 0.460f, 0.320f, face, 0.460f, 0.320f, 0.022f);
            Slope(s, f, 0, 1, 0f, mt, 0.460f, 0.320f, 0.022f, 0.450f, 0.310f, 0.027f);
            Around(s, f, 0, 1, -0.225f, mt - 0.155f, 0.225f, mt + 0.155f, -0.200f, mt - 0.130f, 0.200f, mt + 0.130f, 0.027f);
            Around(s, f, 2, 2, -0.230f, mt - 0.160f, 0.230f, mt + 0.160f, -0.196f, mt - 0.126f, 0.196f, mt + 0.126f, 0.022f);
            s.Mat(DetailMat.DarkMetal);
            Slope(s, f, 0, 1, 0f, mt, 0.400f, 0.260f, 0.027f, 0.376f, 0.236f, 0.0105f);
            s.Mat(DetailMat.Host3);
            Rect2(s, f, 0, 1, 0f, mt, 0.376f, 0.236f, 0.0105f);
            Rect2(s, f, 2, 2, 0f, mt, 0.396f, 0.256f, 0.005f);
            Rect2(s, f, 3, 3, 0f, mt, 0.400f, 0.260f, 0.0045f);
            Rect2(s, f, 4, 4, 0f, mt, 0.420f, 0.280f, 0.002f);
            s.Mat(DetailMat.Paint);
            {
                var c = new DetailRng(77 + make);
                float cx = make == 0 ? 0.085f : -0.100f, cy = mt + (make == 0 ? 0.035f : -0.030f);
                var ends = new Vector2[7];
                for (int i = 0; i < 7; i++)
                {
                    float a = i * 0.9f + c.Range(-0.3f, 0.3f), len = c.Range(0.05f, 0.13f);
                    var m = new Vector2(Mathf.Clamp(cx + Mathf.Cos(a) * len * 0.5f, -0.18f, 0.18f), Mathf.Clamp(cy + Mathf.Sin(a) * len * 0.5f + c.Range(-0.008f, 0.008f), mt - 0.11f, mt + 0.11f));
                    ends[i] = new Vector2(Mathf.Clamp(cx + Mathf.Cos(a) * len, -0.186f, 0.186f), Mathf.Clamp(cy + Mathf.Sin(a) * len, mt - 0.116f, mt + 0.116f));
                    Stroke(s, f, 0, 1, cx, cy, m.x, m.y, 0.0016f, 0.0112f);
                    Stroke(s, f, 0, 1, m.x, m.y, ends[i].x, ends[i].y, 0.0009f, 0.0112f);
                }
                for (int i = 0; i < 7; i += 2)
                {
                    Vector2 a = Vector2.Lerp(new Vector2(cx, cy), ends[i], 0.3f), b = Vector2.Lerp(new Vector2(cx, cy), ends[(i + 1) % 7], 0.34f);
                    Stroke(s, f, 0, 0, a.x, a.y, b.x, b.y, 0.0008f, 0.0112f);
                }
            }
            s.Mat(DetailMat.DarkMetal);
            for (int i = 0; i < 4; i++) Head(s, f, ((i & 1) * 2 - 1) * 0.214f, mt + ((i & 2) - 1) * 0.144f, 0.027f, 0.011f);
            // cam switches on their scales
            for (int k = 0; k < 5; k++)
            {
                float x = -0.240f + k * 0.120f, t = 0.205f, set = r.Range(-60f, 60f);
                s.Mat(DetailMat.Paint);
                Plate(s, f, 0, 1, x, t, 0.070f, 0.070f, face, face + 0.003f, 0.001f);
                Rect2(s, f, 0, 1, x, t + 0.052f, 0.050f, 0.014f, face + 0.001f);
                s.Mat(DetailMat.DarkMetal);
                Rect2(s, f, 0, 0, x, t + 0.052f, 0.034f, 0.004f, face + 0.0016f);
                for (int i = 0; i < 7; i++)
                {
                    float a = (i - 3) * 22f * Mathf.Deg2Rad;
                    Stroke(s, f, 0, 0, x + Mathf.Sin(a) * 0.024f, t + Mathf.Cos(a) * 0.024f, x + Mathf.Sin(a) * 0.032f, t + Mathf.Cos(a) * 0.032f, 0.002f, face + 0.0036f);
                }
                Vector3 at = f.P(x, t, face + 0.003f);
                Turn(s, 0, 0, at, f.Z, 10, R(0.019f, 0f), R(0.0185f, 0.011f), R(0.016f, 0.014f), R(0f, 0.014f));
                Turn(s, 1, 2, at, f.Z, 6, R(0.019f, 0f), R(0.018f, 0.014f), R(0f, 0.014f));
                var g = f.At(x, t, set);
                Plate(s, g, 0, 1, 0f, 0.003f, 0.012f, 0.048f, face + 0.015f, face + 0.028f, 0.003f);
                s.Mat(DetailMat.Paint);
                Rect2(s, g, 0, 0, 0f, 0.019f, 0.0025f, 0.012f, face + 0.0286f);
            }

            // right bay: toggles, key, meters, telephone
            x0 = 0.8f;
            for (int k = 0; k < 8; k++)
            {
                float x = x0 - 0.255f + (k % 4) * 0.075f, t = k < 4 ? 0.190f : 0.310f, way = r.Chance(0.5f) ? 1f : -1f;
                s.Mat(DetailMat.DarkMetal);
                Rect2(s, f, 0, 1, x, t - 0.037f, 0.044f, 0.013f, face + 0.0012f);
                Vector3 at = f.P(x, t, face);
                Turn(s, 0, 0, at, f.Z, 6, R(0.011f, 0f), R(0.0105f, 0.005f), R(0.006f, 0.0065f), R(0f, 0.0065f));
                Vector3 dir = (f.Z + f.Y * (0.42f * way)).normalized;
                Turn(s, 0, 1, at + f.Z * 0.004f, dir, 6, R(0.0038f, 0f), R(0.0048f, 0.026f), R(0.003f, 0.029f), R(0f, 0.029f));
                s.Mat(DetailMat.Paint);
                Rect2(s, f, 0, 0, x, t - 0.037f, 0.026f, 0.004f, face + 0.0018f);
                if (k == 1 || k == 6)
                {
                    s.Mat(DetailMat.DarkMetal);
                    for (int i = -1; i <= 1; i += 2)
                        Wire(s, 0, 1, 4, 0.0030f, f.P(x + i * 0.022f, t - 0.022f, face), f.P(x + i * 0.022f, t - 0.015f, 0.036f), f.P(x + i * 0.022f, t + 0.015f, 0.036f), f.P(x + i * 0.022f, t + 0.022f, face));
                }
            }
            s.Mat(DetailMat.DarkMetal);
            for (int row = 0; row < 2; row++) Rect2(s, f, 2, 2, x0 - 0.142f, 0.190f + row * 0.120f, 0.250f, 0.026f, face + 0.001f);
            {
                // key switch
                Vector3 at = f.P(x0 - 0.250f, 0.425f, face);
                Turn(s, 0, 1, at, f.Z, 12, R(0.022f, 0f), R(0.020f, 0.006f), R(0.012f, 0.007f), R(0.012f, 0.013f), R(0f, 0.013f));
                s.Mat(DetailMat.Paint);
                var key = f.At(x0 - 0.250f, 0.425f, 35f);
                Plate(s, key, 0, 0, 0f, 0f, 0.005f, 0.022f, face + 0.013f, face + 0.032f, 0.001f);
            }
            // a meter taken out: the hole and its wires
            s.Mat(DetailMat.Host3);
            Rect2(s, f, 0, 3, x0 - 0.105f, 0.540f, 0.092f, 0.092f, face + 0.001f);
            s.Mat(DetailMat.Paint);
            for (int i = 0; i < 4; i++) Head(s, f, x0 - 0.105f + ((i & 1) * 2 - 1) * 0.052f, 0.540f + ((i & 2) - 1) * 0.052f, face, 0.008f);
            for (int i = 0; i < 3; i++)
            {
                s.Mat(i == 1 ? DetailMat.DarkMetal : DetailMat.Rubber);
                float x = x0 - 0.125f + i * 0.022f;
                Vector3 a = f.P(x, 0.545f, face), b = f.P(x + r.Range(-0.03f, 0.01f), 0.525f - i * 0.008f, 0.030f), c = f.P(x - 0.035f + i * 0.030f, 0.470f - r.Range(0f, 0.03f), 0.008f), d = f.P(x - 0.030f + i * 0.045f, 0.440f - r.Range(0f, 0.04f), 0.008f);
                Wire(s, 0, 1, 4, 0.0036f, a, b, c, d);
                s.Mat(DetailMat.Paint);
                Turn(s, 0, 0, d, (d - c).normalized, 6, R(0f, 0f), R(0.0042f, 0f), R(0.0036f, 0.012f), R(0f, 0.012f));
            }
            for (int k = 0; k < 2; k++) Meter(s, f, x0 + 0.050f + k * 0.160f, 0.540f, face, 0.096f, r.Range(-38f, 30f), k == 1 ? 2 : 0);
        }

        private static void Handset(DetailSink s, in Side f, float foot, int make)
        {
            const float x = 1.030f, t = 0.285f, top = 0.037f;
            s.Mat(DetailMat.Rubber);
            Slope(s, f, 0, 1, x, t, 0.118f, 0.232f, 0.003f, 0.114f, 0.228f, 0.027f);
            Slope(s, f, 0, 1, x, t, 0.114f, 0.228f, 0.027f, 0.098f, 0.212f, top);
            Rect2(s, f, 0, 1, x, t, 0.098f, 0.212f, top);
            Slope(s, f, 2, 2, x, t, 0.118f, 0.232f, 0.003f, 0.106f, 0.220f, top);
            Rect2(s, f, 2, 2, x, t, 0.106f, 0.220f, top);
            for (int i = -1; i <= 1; i += 2)
                for (int k = -1; k <= 1; k += 2) Plate(s, f, 0, 1, x + k * 0.034f, t + i * 0.083f, 0.013f, 0.030f, top, top + 0.018f, 0.004f);
            // number strip
            s.Mat(DetailMat.Paint);
            if (make == 1) Rect2(s, f, 0, 1, x, t, 0.050f, 0.090f, top + 0.0008f);
            // the handset: on the cradle, or lying beside it
            var g = make == 0 ? f.At(x, t) : f.At(x - 0.135f, 0.140f, -62f);
            float z = make == 0 ? top + 0.008f : 0.003f;
            s.Mat(DetailMat.Rubber);
            for (int i = -1; i <= 1; i += 2)
            {
                Turn(s, 0, 1, g.P(0f, i * 0.083f, z), g.Z, 10, R(0f, 0f), R(0.024f, 0f), R(0.028f, 0.006f), R(0.027f, 0.022f), R(0.017f, 0.032f), R(0f, 0.033f));
                Slope(s, g, 2, 2, 0f, i * 0.083f, 0.052f, 0.052f, z, 0.040f, 0.040f, z + 0.032f);
                Rect2(s, g, 2, 2, 0f, i * 0.083f, 0.040f, 0.040f, z + 0.032f);
            }
            Wire(s, 0, 0, 8, 0.0135f, g.P(0f, -0.083f, z + 0.026f), g.P(0f, -0.050f, z + 0.043f), g.P(0f, 0f, z + 0.048f), g.P(0f, 0.050f, z + 0.043f), g.P(0f, 0.083f, z + 0.026f));
            Wire(s, 1, 2, 4, 0.014f, g.P(0f, -0.083f, z + 0.026f), g.P(0f, 0f, z + 0.048f), g.P(0f, 0.083f, z + 0.026f));
            // the cord: over the rail before the desk edge in a loop and back to the set
            Vector3 H(float hx, float y, float d) => new Vector3(hx, foot + y, d);
            var way = new[] { g.P(0f, -0.108f, z + 0.014f), f.P(x - 0.050f, 0.110f, 0.009f), f.P(x - 0.072f, 0.022f, 0.008f), H(x - 0.079f, 0.853f, -0.4670f), H(x - 0.082f, 0.805f, -0.4750f), H(x - 0.074f, 0.660f, -0.4750f),
                H(x - 0.030f, 0.582f, -0.4750f), H(x + 0.020f, 0.645f, -0.4750f), H(x + 0.036f, 0.805f, -0.4750f), H(x + 0.040f, 0.853f, -0.4670f), f.P(x + 0.045f, 0.022f, 0.008f), f.P(x + 0.030f, 0.166f, 0.012f) };
            Wire(s, 0, 0, 4, 0.0045f, Smooth(way, 4));
            Wire(s, 1, 2, 4, 0.0048f, Smooth(way, 2));
        }

        // ------------------------------------------------------------------------------------------------ hood

        private static void PilotLamp(DetailSink s, in Side f, float x, float y)
        {
            Vector3 at = f.P(x, y, 0f);
            s.Mat(DetailMat.Paint);
            Turn(s, 0, 1, at, f.Z, 8, R(0.0165f, 0f), R(0.0150f, 0.007f), R(0.0112f, 0.007f));
            s.Mat(DetailMat.Host3);
            Turn(s, 0, 0, at, f.Z, 8, R(0.0112f, 0.004f), R(0.0105f, 0.012f), R(0.007f, 0.017f), R(0f, 0.018f));
            Turn(s, 1, 2, at, f.Z, 6, R(0.015f, 0f), R(0.009f, 0.015f), R(0f, 0.016f));
        }

        private static void ConsoleHood(DetailSink s, in Side f, float foot, int seed)
        {
            var r = new DetailRng(seed, 41);
            const float y = 0.049f;
            // visor over the instruments, with a turned down lip
            s.Mat(DetailMat.Host);
            var visor = new[] { M(226, 1176.5f), M(232, 1176.5f), M(232, 1185.2f), M(432, 1185.2f), M(432, 1188), M(226, 1188) };
            Prism(s, 0, 2, foot, visor, -1.226f, 1.226f, 0.0008f);
            Prism(s, 3, 3, foot, new[] { M(226, 1178), M(432, 1185), M(432, 1188), M(226, 1188) }, -1.226f, 1.226f, 0f);
            // dark strip in its shade, so that the line holds far away
            s.Mat(DetailMat.DarkMetal);
            Rect2(s, f, 4, 4, 0f, 0.072f, 2.36f, 0.045f, 0.004f);
            float[] meters = { -1.040f, -0.815f, -0.590f, 0.610f, 0.815f };
            for (int k = 0; k < meters.Length; k++) Meter(s, f, meters[k], y, 0f, 0.092f, r.Range(-38f, 30f), k == 1 ? 2 : 0);
            foreach (float x in new[] { -0.928f, -0.703f, 0.950f, 1.025f, 1.100f }) PilotLamp(s, f, x, y);
            for (int i = 0; i < 2; i++) PilotLamp(s, f, -0.405f + i * 0.085f, y);
            // annunciator: eight windows, one lost
            s.Mat(DetailMat.DarkMetal);
            Plate(s, f, 0, 1, 0f, y, 0.344f, 0.092f, 0f, 0.008f, 0.002f);
            Slope(s, f, 2, 2, 0f, y, 0.344f, 0.092f, 0f, 0.344f, 0.092f, 0.008f);
            Rect2(s, f, 2, 3, 0f, y, 0.344f, 0.092f, 0.008f);
            int lost = r.Int(0, 8);
            for (int i = 0; i < 8; i++)
            {
                float x = (i % 4 - 1.5f) * 0.080f, wy = y + (i < 4 ? 0.0205f : -0.0205f);
                if (i == lost) { s.Mat(DetailMat.Host3); Rect2(s, f, 0, 1, x, wy, 0.070f, 0.032f, 0.0086f); continue; }
                s.Mat(DetailMat.Paint);
                Plate(s, f, 0, 1, x, wy, 0.072f, 0.034f, 0.008f, 0.013f, 0.0015f);
                Rect2(s, f, 2, 2, x, wy, 0.072f, 0.034f, 0.009f);
                s.Mat(DetailMat.DarkMetal);
                Rect2(s, f, 0, 0, x, wy + 0.005f, 0.052f - i % 3 * 0.008f, 0.0055f, 0.0136f);
                Rect2(s, f, 0, 0, x, wy - 0.007f, 0.030f + i % 2 * 0.012f, 0.0045f, 0.0136f);
            }
            s.Mat(DetailMat.DarkMetal);
            Head(s, f, -0.182f, y, 0f, 0.012f);
            // speaker
            s.Mat(DetailMat.Host);
            Ring(s, f, 0, 1, 0.430f, y, 0.124f, 0.090f, 0.106f, 0.076f, 0f, 0.006f);
            s.Mat(DetailMat.DarkMetal);
            Rect2(s, f, 0, 0, 0.430f, y, 0.106f, 0.076f, 0.0008f);
            s.Mat(DetailMat.Host);
            for (int i = 0; i < 5; i++) Plate(s, f, 0, 0, 0.430f, y + (i - 2) * 0.0145f, 0.106f, 0.0060f, 0f, 0.004f, 0.0015f);
            s.Mat(DetailMat.DarkMetal);
            Rect2(s, f, 1, 2, 0.430f, y, 0.100f, 0.070f, 0.001f);
        }

        // ------------------------------------------------------------------------------------------------ rear

        private static void ConsoleRear(DetailSink s, in Side f, float low, DetailRng r)
        {
            // f looks backward: its x runs against the x of the desk
            s.Mat(DetailMat.DarkMetal);
            Rect2(s, f, 0, 2, 0f, 0.470f, 2.300f, 0.704f, 0.001f);
            for (int k = -1; k <= 1; k++)
            {
                var p = k == 0 ? f.At(0.004f, 0.456f, 1.3f) : f.At(k * 0.764f, 0.470f, r.Range(-0.15f, 0.15f));
                s.Mat(DetailMat.Host);
                Plate(s, p, 0, 1, 0f, 0f, 0.760f, 0.700f, 0.001f, 0.012f, 0.003f);
                Slope(s, p, 2, 2, 0f, 0f, 0.760f, 0.700f, 0f, 0.760f, 0.700f, 0.012f);
                Rect2(s, p, 2, 3, 0f, 0f, 0.760f, 0.700f, 0.012f);
                Ring(s, p, 0, 1, 0f, 0f, 0.690f, 0.630f, 0.660f, 0.600f, 0.012f, 0.018f);
                s.Mat(DetailMat.DarkMetal);
                for (int i = 0; i < 6; i++)
                {
                    float x = (i % 3 - 1) * 0.358f, y = i < 3 ? -0.330f : 0.330f;
                    if (k == 0 && (i == 3 || i == 5)) { Turn(s, 0, 1, p.P(x, y, 0.012f), p.Z, 8, R(0.008f, 0.0006f), R(0f, 0.0006f)); continue; }
                    Turn(s, 0, 0, p.P(x, y, 0.012f), p.Z, 6, R(0.0095f, 0f), R(0.0085f, 0.006f), R(0f, 0.006f));
                    var slot = p.At(x, y, r.Range(-90f, 90f));
                    s.Mat(DetailMat.Paint);
                    Rect2(s, slot, 0, 0, 0f, 0f, 0.013f, 0.0028f, 0.0186f);
                    s.Mat(DetailMat.DarkMetal);
                }
            }
            // back of the hood with three louvre banks
            s.Mat(DetailMat.Host);
            Plate(s, f, 0, 2, 0f, 0.988f, 2.360f, 0.244f, 0f, 0.009f, 0.003f);
            for (int k = -1; k <= 1; k++) Lips(s, f, k * 0.740f, 0.988f, 0.340f, 5, 0.022f, 0.009f);
            s.Mat(DetailMat.DarkMetal);
            for (int i = 0; i < 8; i++) Head(s, f, (i % 4 - 1.5f) * 0.760f, 0.988f + (i < 4 ? -0.104f : 0.104f), 0.009f, 0.012f);
            // cable duct with cover joints
            s.Mat(DetailMat.Paint);
            Plate(s, f, 0, 2, 0f, 0.843f, 2.300f, 0.040f, 0f, 0.026f, 0.003f);
            s.Mat(DetailMat.DarkMetal);
            for (int i = 0; i < 6; i++) Rect2(s, f, 0, 1, -0.95f + i * 0.38f, 0.843f, 0.004f, 0.036f, 0.0266f);
            // gland plate and four cables (the desk's +x is -x here)
            Plate(s, f, 0, 2, -0.825f, 0.155f, 0.420f, 0.082f, 0.012f, 0.020f, 0.002f);
            for (int k = 0; k < 4; k++)
            {
                float x = -0.690f - k * 0.090f;
                Vector3 at = f.P(x, 0.155f, 0.017f);
                s.Mat(DetailMat.Paint);
                Turn(s, 0, 1, at, f.Z, 6, R(0.021f, 0f), R(0.021f, 0.006f), R(0.018f, 0.008f), R(0.013f, 0.008f));
                Turn(s, 2, 2, at, f.Z, 4, R(0.022f, 0f), R(0.014f, 0.008f), R(0f, 0.008f));
                s.Mat(DetailMat.Rubber);
                Turn(s, 0, 0, at, f.Z, 8, R(0.015f, 0.007f), R(0.012f, 0.012f), R(0f, 0.012f));
                // out of the gland, down in a bend and back in under the plinth
                float d = 0.060f + k * 0.012f, x1 = x - 0.030f + k * 0.006f;
                var p = new[] { f.P(x, 0.155f, 0.014f), f.P(x, 0.134f, 0.0180f), f.P(x, 0.100f, 0.040f), f.P(x1, low + 0.042f, d), f.P(x1 - 0.012f, low + 0.015f, d * 0.72f), f.P(x1 - 0.018f, low + 0.012f, 0.010f), f.P(x1 - 0.020f, low + 0.012f, -0.030f) };
                Wire(s, 0, 0, 6, 0.0085f, Smooth(p, 3));
                Wire(s, 1, 1, 4, 0.0085f, p);
                Wire(s, 2, 2, 3, 0.0095f, p[0], p[2], p[3], p[6]);
            }
            // junction box and its conduit to the floor
            s.Mat(DetailMat.Paint);
            Plate(s, f, 0, 2, 0.900f, 0.600f, 0.180f, 0.220f, 0.016f, 0.024f, 0.004f);
            s.Mat(DetailMat.DarkMetal);
            for (int i = 0; i < 4; i++) Head(s, f, 0.900f + ((i & 1) * 2 - 1) * 0.070f, 0.600f + ((i & 2) - 1) * 0.090f, 0.024f, 0.010f);
            Wire(s, 0, 1, 8, 0.006f, f.P(0.880f, 0.495f, 0.024f), f.P(0.880f, low, 0.024f));
            Wire(s, 2, 2, 3, 0.008f, f.P(0.880f, 0.495f, 0.022f), f.P(0.880f, low, 0.022f));
            foreach (float y in new[] { 0.130f, 0.420f }) Plate(s, f, 0, 1, 0.880f, y, 0.036f, 0.016f, 0.018f, 0.030f, 0.002f);
            // earth braid
            Turn(s, 0, 0, f.P(-1.130f, 0.165f, 0f), f.Z, 8, R(0.011f, 0f), R(0.011f, 0.012f), R(0f, 0.012f));
            s.Mat(DetailMat.Rust);
            Wire(s, 0, 1, 4, 0.005f, Smooth(new[] { f.P(-1.130f, 0.165f, 0.012f), f.P(-1.140f, 0.080f, 0.028f), f.P(-1.146f, low + 0.020f, 0.035f), f.P(-1.148f, low + 0.006f, 0.012f), f.P(-1.148f, low + 0.006f, -0.030f) }, 2));
        }
    }
}
