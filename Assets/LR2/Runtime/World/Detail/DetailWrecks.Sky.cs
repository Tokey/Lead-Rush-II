using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// The broken city and works far behind the walls: frames of high rise blocks with window rows, floors and torn tops, a tower
    /// crane, chimneys, silos and a gantry. Few triangles, no shadows: they are 50 to 110 m away.
    /// </summary>
    internal sealed partial class DetailWrecks
    {
        private const float FloorH = 3.2f;

        // the corners of the ground one can stand on (the outer walls of the four maps together): a face of a far thing that
        // looks away from the middle of the map may still look at one of them
        private static readonly Vector3[] PlayCorners = { new Vector3(-40f, 1.6f, -58f), new Vector3(-40f, 1.6f, 40f), new Vector3(55f, 1.6f, -58f), new Vector3(55f, 1.6f, 40f) };
        private static readonly bool s_farFaces = !LR2.Core.LR2RunFlags.HasFlag("-lr2NoFarFaces");

        /// <summary>Whether a face (its middle and outward side in the space of the thing) is seen from the edge of the ground.</summary>
        private static bool FromPlay(Matrix4x4 toLocal, Vector3 face, Vector3 n)
        {
            if (!s_farFaces) return false;
            foreach (var c in PlayCorners)
            {
                Vector3 d = toLocal.MultiplyPoint3x4(c) - face;
                d.y = 0f;
                if (Vector3.Dot(n, d.normalized) > 0.06f) return true;
            }
            return false;
        }

        /// <summary>A concrete footing from street level down below the sea: the land ends before most of these places.</summary>
        private static void Footing(DetailSink s, Vector3 at, float w, float d)
        {
            const float deep = 16f;
            s.Mat(DetailMat.Concrete);
            DetailKit.One(s, 0, at + new Vector3(0f, 0.05f - deep * 0.5f, 0f), new Vector3(w, deep, d), Quaternion.identity);
        }

        /// <summary>One high rise. Middle of the foot at (x, z), turned by yaw, w by d metres, floors storeys.</summary>
        private static void Tower(DetailSink s, float x, float z, float w, float d, int floors, DetailMat mat, int seed, float yaw, float tilt = 0f)
        {
            var r = new DetailRng(seed, 12);
            var world = At(x, -0.3f, z, yaw, tilt);
            s.AtWorld(world);
            // towards the middle of the map, in the space of the tower
            var to = DetailSink.Inverse(world).MultiplyVector(new Vector3(-x, 0f, -z)).normalized;
            int nx = Mathf.Max(3, Mathf.RoundToInt(w / 2.8f)), nz = Mathf.Max(3, Mathf.RoundToInt(d / 3f));
            float bw = w / nx, bd = d / nz;
            // how high each column of the frame still stands, and a bite out of one corner
            var top = new int[nx + 1, nz + 1];
            float lean = r.Range(-1f, 1f), corner = r.Chance(0.5f) ? 1f : -1f, bite = r.Range(0.2f, 0.55f);
            // the front: 0 windows in a frame, 1 long bands of window, 2 tall fins
            int style = seed % 3;
            float notch = r.Chance(0.4f) ? r.Range(0.3f, 0.6f) * floors : 0f;
            for (int i = 0; i <= nx; i++)
                for (int k = 0; k <= nz; k++)
                {
                    float u = i / (float)nx - 0.5f, v = k / (float)nz - 0.5f;
                    float cut = Mathf.Max(0f, u * corner + v * lean * 0.5f + 0.2f) * bite * floors * 1.6f;
                    cut += notch * Mathf.Max(0f, 1f - Mathf.Abs(u + v * 0.6f) * 4f);
                    float rough = Noise(new Vector3(i * 0.75f, k * 0.75f, 0.3f), seed) * 3.2f + Noise(new Vector3(i * 2.1f, k * 2.1f, 0.7f), seed + 1) * 1.3f;
                    top[i, k] = Mathf.Clamp(Mathf.RoundToInt(floors - cut + rough - 1.5f), 2, floors);
                }
            // holes blown into the faces
            var holes = new Vector4[3];
            for (int h = 0; h < holes.Length; h++) holes[h] = new Vector4(r.Range(-0.45f, 0.45f) * w, r.Range(0.2f, 0.85f) * floors * FloorH, r.Range(-0.45f, 0.45f) * d, r.Range(2f, 5.5f));
            bool Blown(Vector3 p) { foreach (var h in holes) if ((p - new Vector3(h.x, h.y, h.z)).sqrMagnitude < h.w * h.w) return true; return false; }

            s.Begin(mat, false, 0f, false);
            s.Uv(new Vector2(0.37f, 0.37f), default);      // a coarser picture, or the same stains stand in every window bay
            s.Group(100 + Quarter(x, z));
            {
                Footing(s, Vector3.zero, w + 1.2f, d + 1.2f);
                s.Mat(mat);
                var rr = new DetailRng(seed, 40);
                for (int f = 0; f < 4; f++)
                {
                    // the face: its outward side, the way along it, its bays
                    Vector3 n = f == 0 ? Vector3.forward : f == 1 ? Vector3.back : f == 2 ? Vector3.right : Vector3.left;
                    Vector3 along = f == 0 ? Vector3.right : f == 1 ? Vector3.left : f == 2 ? Vector3.back : Vector3.forward;
                    int bays = f < 2 ? nx : nz;
                    float bay = f < 2 ? bw : bd, half = (f < 2 ? w : d) * 0.5f, off = (f < 2 ? d : w) * 0.5f;
                    Vector3 O = n * off - along * half;
                    bool front = Vector3.Dot(n, to) > 0.04f;
                    bool seen = front || FromPlay(DetailSink.Inverse(world), n * off, n);
                    int Column(int i) => f == 0 ? top[i, nz] : f == 1 ? top[nx - i, 0] : f == 2 ? top[nx, nz - i] : top[0, i];
                    for (int i = 0; i < bays; i++)
                    {
                        int high = Mathf.Min(Column(i), Column(i + 1));
                        float x0 = i * bay, x1 = x0 + bay;
                        // the dark inside, set back from the frame
                        s.Mat(DetailMat.Rubber);       // dark and without shine: metal glittered in a low sun
                        float back = seen ? 1.1f : 0.05f, hh = Mathf.Max(0, high - 1) * FloorH;
                        if (hh > 0f) s.Quad(O + along * x0 - n * back, O + along * x1 - n * back, O + along * x1 - n * back + Vector3.up * hh, O + along * x0 - n * back + Vector3.up * hh, seen ? n : -n);
                        if (!seen) continue;
                        // a face drawn only for the corners of the ground has its back to the middle of the map: the dark wall is
                        // drawn from that side too, and no torn end stands above it, else slabs and sticks hung in the air there
                        // (just behind the face, where it was before: set further in, the side windows showed the sky past its end)
                        if (!front && hh > 0f) s.Quad(O + along * x0 - n * 0.05f, O + along * x1 - n * 0.05f, O + along * x1 - n * 0.05f + Vector3.up * hh, O + along * x0 - n * 0.05f + Vector3.up * hh, -n);
                        int cap = front ? floors + 1 : high - 1;
                        s.Mat(mat);
                        int peak = Mathf.Max(Column(i), Column(i + 1));
                        for (int k = 0; k < peak; k++)
                        {
                            float y = k * FloorH;
                            Vector3 P(float a, float b, float depth = 0f) => O + along * a + Vector3.up * b - n * depth;
                            bool gone = Blown(P((x0 + x1) * 0.5f, y + 1.6f)) || k >= high;
                            float roll = rr.Next();
                            // the floor slab stands a hand's width proud of the wall
                            if (k > 0 && k <= cap && (!gone || roll < (k >= high ? 0.25f : 0.6f)))
                            {
                                // a broken one hangs on the post that still stands, left or right (a post of n floors ends below level n)
                                float x0b = x0, x1b = x1, part = gone ? bay * (k >= high ? 0.15f + rr.Next() * 0.35f : 0.3f + rr.Next() * 0.7f) : bay;
                                if (Column(i) > k) x1b = x0 + part; else x0b = x1 - part;
                                s.Quad(P(x0b, y - 0.14f, -0.22f), P(x1b, y - 0.14f, -0.22f), P(x1b, y + 0.14f, -0.22f), P(x0b, y + 0.14f, -0.22f), n);
                                s.Quad(P(x0b, y - 0.14f, -0.22f), P(x1b, y - 0.14f, -0.22f), P(x1b, y - 0.14f, 0.9f), P(x0b, y - 0.14f, 0.9f), Vector3.down);
                            }
                            // the post at the left of the bay; a house with bands of windows shows it only beside an open bay
                            if (k < Column(i) && (style != 1 || i == 0 || gone || roll > 0.9f))
                            {
                                float ph = k == Column(i) - 1 ? FloorH * (0.45f + 0.5f * rr.Next()) : FloorH;
                                if (k < cap) s.Quad(P(x0 - 0.22f, y, -0.06f), P(x0 + 0.22f, y, -0.06f), P(x0 + 0.22f, y + ph, -0.06f), P(x0 - 0.22f, y + ph, -0.06f), n);
                                var edge = Vector3.Dot(along, to) > 0f ? along : -along;
                                float ex = edge == along ? 0.22f : -0.22f;
                                if (k < cap) s.Quad(P(x0 + ex, y, -0.06f), P(x0 + ex, y + ph, -0.06f), P(x0 + ex, y + ph, 0.4f), P(x0 + ex, y, 0.4f), edge);
                                if (k == Column(i) - 1 && front) Bars(s, mat, P(x0, y + ph, 0.1f), along, n, rr);
                            }
                            if (gone || roll > 0.9f) continue;
                            // sill wall under the window and the head over it
                            float sill = roll < 0.14f ? 0.4f : style == 1 ? 1.4f : style == 2 ? 0.7f : 1.15f;
                            s.Quad(P(x0 + 0.22f, y + 0.14f), P(x1, y + 0.14f), P(x1, y + sill), P(x0 + 0.22f, y + sill - (roll < 0.14f ? 0.25f : 0f)), n);
                            s.Quad(P(x0 + 0.22f, y + 2.6f), P(x1, y + 2.6f), P(x1, y + FloorH - 0.14f), P(x0 + 0.22f, y + FloorH - 0.14f), n);
                            // the frame of the window, where it is still in
                            if (roll > 0.45f && roll < 0.75f)
                                s.Quad(P((x0 + x1) * 0.5f + 0.1f, y + sill, 0.15f), P((x0 + x1) * 0.5f + 0.17f, y + sill, 0.15f), P((x0 + x1) * 0.5f + 0.17f, y + 2.6f, 0.15f), P((x0 + x1) * 0.5f + 0.1f, y + 2.6f, 0.15f), n);
                        }
                        // the last post of the face
                        if (i == bays - 1) { float ph = Column(bays) * FloorH; s.Quad(O + along * (x1 - 0.3f) + n * 0.06f, O + along * x1 + n * 0.06f, O + along * x1 + n * 0.06f + Vector3.up * ph, O + along * (x1 - 0.3f) + n * 0.06f + Vector3.up * ph, n); }
                    }
                }
                // the top: torn floors and hanging slabs, bent bars over the posts
                var rt = new DetailRng(seed, 50);
                for (int i = 0; i < nx; i++)
                    for (int k = 0; k < nz; k++)
                    {
                        int high = Mathf.Min(Mathf.Min(top[i, k], top[i + 1, k]), Mathf.Min(top[i, k + 1], top[i + 1, k + 1]));
                        float x0 = -w * 0.5f + i * bw, z0 = -d * 0.5f + k * bd, y = (high - 1) * FloorH;
                        s.Mat(mat);
                        s.Quad(new Vector3(x0, y, z0), new Vector3(x0 + bw, y, z0), new Vector3(x0 + bw, y, z0 + bd), new Vector3(x0, y, z0 + bd), Vector3.down);
                        if (rt.Chance(0.35f))
                        {
                            // a slab of the floor above, fallen on one edge
                            float keep = rt.Range(0.45f, 0.9f);
                            var q = Quaternion.Euler(rt.Range(-30f, 30f), rt.Range(-15f, 15f), rt.Range(-35f, 35f));
                            var slab = new Vector3(bw * keep, 0.24f, bd * keep);
                            // half of its height as it lies, so that its lowest edge is on the floor
                            float rest = 0.5f * (Mathf.Abs((q * Vector3.right).y) * slab.x + Mathf.Abs((q * Vector3.up).y) * slab.y + Mathf.Abs((q * Vector3.forward).y) * slab.z);
                            DetailKit.One(s, 0, new Vector3(x0 + bw * 0.5f, y + rest, z0 + bd * 0.5f), slab, q);
                        }
                    }
            }
            s.SameAllLevels();
            s.End();
        }

        /// <summary>Two bent steel bars out of the broken end of a post.</summary>
        private static void Bars(DetailSink s, DetailMat back, Vector3 foot, Vector3 along, Vector3 face, DetailRng r)
        {
            s.Mat(DetailMat.Rust);
            for (int b = -1; b <= 1; b += 2)
            {
                Vector3 at = foot + along * (b * 0.14f), up = (Vector3.up + along * r.Range(-0.7f, 0.7f)).normalized * r.Range(0.6f, 1.7f), across = along * 0.04f;
                s.Quad(at - across, at + across, at + up + across * 0.5f, at + up - across * 0.5f, face);
            }
            s.Mat(back);
        }

        /// <summary>The four groups of the far things, so each half of the sky is one or two renderers.</summary>
        private static int Quarter(float x, float z) => Mathf.Abs(x) > Mathf.Abs(z) ? x > 0f ? 0 : 1 : z > 0f ? 2 : 3;

        // ------------------------------------------------------------------------------------------------ crane

        /// <summary>A flat lattice between two chords: posts and diagonals, drawn facing face.</summary>
        private static void Lattice(DetailSink s, Vector3 a0, Vector3 b0, Vector3 a1, Vector3 b1, float pitch, float bar, Vector3 face)
        {
            float len = (b0 - a0).magnitude;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / (pitch)));
            void Line(Vector3 p, Vector3 q, float wide)
            {
                Vector3 across = Vector3.Cross(q - p, face).normalized * wide * 0.5f;
                if (across.sqrMagnitude < 1e-8f) return;
                s.Quad(p - across, q - across, q + across, p + across, face);
            }
            Line(a0, b0, bar * 1.7f);
            Line(a1, b1, bar * 1.7f);
            for (int i = 0; i < n; i++)
            {
                float t0 = i / (float)n, t1 = (i + 1f) / n;
                Vector3 p0 = Vector3.Lerp(a0, b0, t0), p1 = Vector3.Lerp(a1, b1, t0), q0 = Vector3.Lerp(a0, b0, t1), q1 = Vector3.Lerp(a1, b1, t1);
                if (i % 2 == 0) Line(p0, q1, bar); else Line(p1, q0, bar);
                Line(p0, p1, bar);
            }
        }

        /// <summary>A tower crane with its jib broken and hanging.</summary>
        private static void Crane(DetailSink s, float x, float z, float height, float yaw, int seed)
        {
            var world = At(x, -0.3f, z, yaw, 0f, 1.5f);
            s.AtWorld(world);
            var to = DetailSink.Inverse(world).MultiplyVector(new Vector3(-x, 0f, -z)).normalized;
            s.Begin(DetailMat.Rust, false, 0f, false);
            s.Group(100 + Quarter(x, z));
            {
                float h = 0.85f;
                Footing(s, Vector3.zero, 4.6f, 4.6f);
                s.Mat(DetailMat.Rust);
                // the mast: the two faces one sees
                foreach (var (n, along) in new[] { (Vector3.forward, Vector3.right), (Vector3.right, Vector3.forward), (Vector3.back, Vector3.right), (Vector3.left, Vector3.forward) })
                {
                    if (Vector3.Dot(n, to) < -0.2f && !FromPlay(DetailSink.Inverse(world), n * h, n)) continue;
                    var o = n * h;
                    Lattice(s, o - along * h, o - along * h + Vector3.up * height, o + along * h, o + along * h + Vector3.up * height, 2.2f, 0.16f, n);
                }
                // jib: the inner part level, the outer part bent down
                Vector3 face = new Vector3(0f, 0f, to.z >= 0f ? 1f : -1f);
                Vector3 root = new Vector3(0f, height, 0f), bend = root + new Vector3(19f, -0.6f, 0f), end = bend + new Vector3(8.5f, -11f, 1.5f);
                Lattice(s, root, bend, root + Vector3.up * 1.5f, bend + Vector3.up * 1.2f, 1.9f, 0.13f, face);
                Lattice(s, bend, end, bend + Vector3.up * 1.2f, end + new Vector3(0.9f, 0.7f, 0f), 1.9f, 0.13f, face);
                Lattice(s, root + new Vector3(-10f, 0f, 0f), root, root + new Vector3(-10f, 1.3f, 0f), root + Vector3.up * 1.5f, 2f, 0.14f, face);
                // apex, pendants, cab and counterweight
                Vector3 apex = root + Vector3.up * 6.5f;
                Lattice(s, root + Vector3.up * 1.4f + Vector3.left, apex, root + Vector3.up * 1.4f + Vector3.right, apex + Vector3.right * 0.3f, 1.6f, 0.13f, face);
                void Rope(Vector3 p, Vector3 q) { var across = Vector3.Cross(q - p, face).normalized * 0.04f; s.Quad(p - across, q - across, q + across, p + across, face); }
                Rope(apex, root + new Vector3(-9.5f, 1.3f, 0f));
                Rope(apex, root + new Vector3(9f, 1.4f, 0f));
                Rope(bend + new Vector3(-0.2f, 1.2f, 0f), bend + new Vector3(3f, -9f, 0.4f));
                s.Mat(DetailMat.DarkMetal);
                DetailKit.One(s, 0, root + new Vector3(0.6f, -0.95f, 1.15f), new Vector3(1.6f, 1.9f, 1.3f), Quaternion.identity);
                s.Mat(DetailMat.Concrete);
                DetailKit.One(s, 0, root + new Vector3(-8.6f, -0.2f, 0f), new Vector3(2.6f, 1.9f, 1.4f), Quaternion.identity);
                s.Mat(DetailMat.Rust);
                DetailKit.One(s, 0, bend + new Vector3(3f, -9.3f, 0.4f), new Vector3(0.6f, 0.8f, 0.4f), Quaternion.identity);
            }
            s.SameAllLevels();
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ works

        /// <summary>A lathe of its own: (radius, height) up from the foot, the top ragged by tear metres.</summary>
        private static void Turned(DetailSink s, Vector3 at, Vector2[] profile, int sides, float tear, int seed)
        {
            var r = new DetailRng(seed, 3);
            var jag = new float[sides];
            for (int i = 0; i < sides; i++) jag[i] = r.Range(-tear, tear * 0.4f);
            Vector3 P(int i, int j)
            {
                float a = (i % sides) * Mathf.PI * 2f / sides;
                float y = profile[j].y + (j == profile.Length - 1 ? jag[i % sides] : 0f);
                return at + new Vector3(Mathf.Cos(a) * profile[j].x, y, Mathf.Sin(a) * profile[j].x);
            }
            for (int i = 0; i < sides; i++)
                for (int j = 0; j + 1 < profile.Length; j++)
                {
                    float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                    Vector2 d = profile[j + 1] - profile[j];
                    float len = Mathf.Max(1e-4f, d.magnitude), nr = d.y / len, ny = -d.x / len;
                    Vector3 N(float a) => new Vector3(Mathf.Cos(a) * nr, ny, Mathf.Sin(a) * nr);
                    Quad(s, P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1), N(a0), N(a1), N(a1), N(a0));
                }
        }

        /// <summary>A brick or concrete chimney with steel bands, broken off at the top.</summary>
        private static void Chimney(DetailSink s, float x, float z, float height, float radius, int seed)
        {
            s.AtWorld(At(x, -0.3f, z, 0f));
            s.Begin(DetailMat.Concrete, false, 0f, false);
            s.Uv(new Vector2(0.37f, 0.37f), default);
            s.Group(100 + Quarter(x, z));
            {
                int sides = LR2BigDetail.On ? 40 : 14;
                Footing(s, Vector3.zero, radius * 3.6f, radius * 3.6f);
                Turned(s, Vector3.zero, new[] { new Vector2(radius * 1.45f, 0f), new Vector2(radius * 1.4f, 3f), new Vector2(radius * 1.12f, 4f), new Vector2(radius, height * 0.5f), new Vector2(radius * 0.82f, height) }, sides, radius * 1.4f, seed);
                // the dark inside at the mouth
                s.Mat(DetailMat.DarkMetal);
                Turned(s, Vector3.zero, new[] { new Vector2(radius * 0.79f, height - radius * 1.2f), new Vector2(radius * 0.79f, height - radius * 3f) }, sides, 0f, seed);
                s.Mat(DetailMat.Rust);
                for (float y = height * 0.3f; y < height - radius * 2f; y += height * 0.17f)
                {
                    float rr = Mathf.Lerp(radius, radius * 0.82f, (y - height * 0.5f) / (height * 0.5f)) + 0.07f;
                    Turned(s, Vector3.zero, new[] { new Vector2(rr, y), new Vector2(rr, y + 0.55f) }, sides, 0f, seed);
                }
                if (LR2BigDetail.On) ChimneyLife(s, x, z, height, radius, seed);
                // ladder up the near side
                Vector3 to = new Vector3(-x, 0f, -z).normalized, side = Vector3.Cross(Vector3.up, to);
                for (int e = -1; e <= 1; e += 2)
                {
                    Vector3 a = to * (radius * 1.22f) + side * (e * 0.3f) + Vector3.up * 4f, b = to * (radius * 0.9f) + side * (e * 0.3f) + Vector3.up * (height - radius * 2f);
                    s.Quad(a - side * 0.06f, a + side * 0.06f, b + side * 0.06f, b - side * 0.06f, to);
                }
            }
            s.SameAllLevels();
            s.End();
        }

        /// <summary>The radius of a chimney at a height, as its profile runs.</summary>
        private static float Stack(float radius, float height, float y) => Mathf.Lerp(radius, radius * 0.82f, (y - height * 0.5f) / (height * 0.5f));

        /// <summary>A patch with a ragged edge lying on a round wall: a shell bite, soot, a fallen piece of the skin.</summary>
        private static void Patch(DetailSink s, Vector3 at, float angle, float y, float radius, float wide, float high, float proud, DetailRng r)
        {
            const int Points = 11;
            Vector3 On(float a, float h, float out_) => at + new Vector3(Mathf.Cos(a) * (radius + out_), h, Mathf.Sin(a) * (radius + out_));
            Vector3 N(float a) => new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var a_ = new float[Points + 1];
            var h_ = new float[Points + 1];
            for (int i = 0; i < Points; i++)
            {
                float g = i * Mathf.PI * 2f / Points, k = r.Range(0.55f, 1.2f);
                a_[i] = angle + Mathf.Cos(g) * wide * 0.5f * k / radius;
                h_[i] = y + Mathf.Sin(g) * high * 0.5f * k;
            }
            a_[Points] = a_[0]; h_[Points] = h_[0];
            for (int i = 0; i < Points; i++)
                Quad(s, On(angle, y, proud), On(a_[i], h_[i], proud), On(a_[i + 1], h_[i + 1], proud), On(angle, y, proud), N(angle), N(a_[i]), N(a_[i + 1]), N(angle));
        }

        /// <summary>B420: a chimney that was shelled: black at the mouth, bites out of its side down to the lining, soot below them,
        /// the paint bands of an old works still on it, a gallery half torn off.</summary>
        private static void ChimneyLife(DetailSink s, float x, float z, float height, float radius, int seed)
        {
            var r = new DetailRng(seed, 71);
            float near = Mathf.Atan2(-z, -x);
            int sides = 40;
            // the bands: what was red once
            s.Mat(DetailMat.Rust);
            for (int k = 0; k < 3; k++)
            {
                float y = height * (0.62f + k * 0.11f);
                if (y + 1.6f > height - radius * 1.5f) break;
                Turned(s, Vector3.zero, new[] { new Vector2(Stack(radius, height, y) + 0.02f, y), new Vector2(Stack(radius, height, y + 1.5f) + 0.02f, y + 1.5f) }, sides, 0f, seed);
            }
            // soot at the mouth, running down in tongues
            s.Mat(DetailMat.Rubber);
            for (int k = 0; k < 16; k++)
            {
                float y = height - radius * r.Range(1.5f, 2.4f);
                Patch(s, Vector3.zero, k * 0.4f + r.Range(-0.1f, 0.1f), y, Stack(radius, height, y), r.Range(0.3f, 0.9f), r.Range(1f, 4f), 0.03f + k * 0.0015f, r);
            }
            // the bites
            for (int k = 0; k < 3; k++)
            {
                float a = near + r.Range(-1f, 1f), y = height * r.Range(0.3f, 0.8f), w = r.Range(0.9f, 1.9f), rr = Stack(radius, height, y);
                s.Mat(DetailMat.Rubber);
                Patch(s, Vector3.zero, a, y, rr, w, w * r.Range(1f, 1.7f), 0.1f, r);
                for (int j = 0; j < 4; j++) Patch(s, Vector3.zero, a + r.Range(-0.3f, 0.3f), y - w - j * 0.8f, rr, w * 0.35f, r.Range(1.5f, 3.5f), 0.05f + j * 0.004f, r);
                s.Mat(DetailMat.Rust);
                for (int j = 0; j < 9; j++) Patch(s, Vector3.zero, a + r.Range(-1.1f, 1.1f) * w / rr, y + r.Range(-1.2f, 1.2f) * w, rr, r.Range(0.12f, 0.35f), r.Range(0.12f, 0.4f), 0.13f, r);
            }
            // a gallery round it, a third of it gone
            float g = height * 0.55f, gr = Stack(radius, height, g);
            s.Mat(DetailMat.DarkMetal);
            for (int i = 0; i < 18; i++)
            {
                float a = near + 2.2f + i * 0.23f, b = a + 0.23f;
                Vector3 p = new Vector3(Mathf.Cos(a) * (gr + 0.8f), g, Mathf.Sin(a) * (gr + 0.8f)), q = new Vector3(Mathf.Cos(b) * (gr + 0.8f), g, Mathf.Sin(b) * (gr + 0.8f));
                Vector3 mid = (p + q) * 0.5f;
                var face = Quaternion.LookRotation(q - p);
                float len = (q - p).magnitude;
                DetailKit.One(s, 0, mid - mid.normalized * 0.1f * 0f, new Vector3(0.8f, 0.1f, len + 0.05f), face);
                DetailKit.One(s, 0, mid + Vector3.up * 1.05f, new Vector3(0.07f, 0.07f, len), face);
                DetailKit.One(s, 0, p + Vector3.up * 0.55f, new Vector3(0.07f, 1.05f, 0.07f), face);
            }
        }

        /// <summary>B420: seams of the plates, holes and burnt patches, rust from the joints.</summary>
        private static void SiloLife(DetailSink s, Vector3 at, Vector3 to, float radius, float h, int seed, bool crushed)
        {
            var r = new DetailRng(seed, 73);
            float near = Mathf.Atan2(to.z, to.x), top = crushed ? h * 0.5f : h - 0.3f;
            s.Mat(DetailMat.DarkMetal);
            for (int i = 0; i < 14; i++)
            {
                float a = i * Mathf.PI / 7f;
                DetailKit.One(s, 0, at + new Vector3(Mathf.Cos(a) * (radius + 0.01f), (3.2f + top) * 0.5f, Mathf.Sin(a) * (radius + 0.01f)), new Vector3(0.07f, top - 3.2f, 0.07f), Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f));
            }
            s.Mat(DetailMat.Rust);
            for (int i = 0; i < 16; i++)
            {
                float y = r.Range(4f, top);
                Patch(s, at, near + r.Range(-1.4f, 1.4f), y - 0.5f, radius, r.Range(0.12f, 0.5f), r.Range(0.8f, 3.2f), 0.02f + i * 0.0012f, r);
            }
            s.Mat(DetailMat.Rubber);
            for (int i = 0; i < 2; i++)
            {
                float a = near + r.Range(-0.9f, 0.9f), y = r.Range(5f, Mathf.Max(5.5f, top - 2f)), w = r.Range(0.6f, 1.6f);
                Patch(s, at, a, y, radius, w, w * 1.2f, 0.05f, r);
                Patch(s, at, a, y + w, radius, w * 1.3f, w * 2.2f, 0.035f, r);
            }
        }

        /// <summary>A row of steel silos with cone roofs on legs; one is crushed.</summary>
        private static void Silos(DetailSink s, float x, float z, float yaw, int count, float radius, float height, int seed)
        {
            var world = At(x, -0.3f, z, yaw);
            s.AtWorld(world);
            var to = DetailSink.Inverse(world).MultiplyVector(new Vector3(-x, 0f, -z)).normalized;
            var face = new Vector3(0f, 0f, to.z >= 0f ? 1f : -1f);
            s.Begin(DetailMat.Sheet, false, 0f, false);
            s.Group(100 + Quarter(x, z));
            var r = new DetailRng(seed, 8);
            int crushed = r.Int(0, count);
            {
                int sides = LR2BigDetail.On ? 36 : 12;
                Footing(s, Vector3.zero, count * radius * 2.15f + 3f, radius * 2.4f);
                for (int k = 0; k < count; k++)
                {
                    float cx = (k - (count - 1) * 0.5f) * radius * 2.15f, h = height * (k == crushed ? 0.62f : 1f);
                    var at = new Vector3(cx, 0f, 0f);
                    s.Mat(k % 2 == 0 ? DetailMat.Sheet : DetailMat.Paint);
                    if (k == crushed)
                        Turned(s, at, new[] { new Vector2(radius, 3.2f), new Vector2(radius, h * 0.55f), new Vector2(radius * 0.94f, h * 0.8f), new Vector2(radius, h) }, sides, radius * 0.8f, seed + k);
                    else
                        Turned(s, at, new[] { new Vector2(radius * 0.45f, 2.2f), new Vector2(radius, 3.2f), new Vector2(radius, h), new Vector2(radius * 0.95f, h + 0.1f), new Vector2(radius * 0.18f, h + radius * 0.55f), new Vector2(0.01f, h + radius * 0.55f) }, sides, 0f, seed + k);
                    if (LR2BigDetail.On) SiloLife(s, at, to, radius, h, seed + k, k == crushed);
                    s.Mat(DetailMat.Rust);
                    for (float y = 5.2f; y < h - 1f; y += 2.6f) Turned(s, at, new[] { new Vector2(radius + 0.06f, y), new Vector2(radius + 0.06f, y + 0.18f) }, sides, 0f, seed);
                    s.Mat(DetailMat.DarkMetal);
                    for (int i = 0; i < 4; i++)
                    {
                        float a = (i + 0.5f) * Mathf.PI * 0.5f;
                        var p = at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * 0.85f;
                        DetailKit.One(s, 0, p + Vector3.up * 1.7f, new Vector3(0.35f, 3.4f, 0.35f), Quaternion.identity);
                    }
                }
                // walkway over the roofs, broken at the crushed one
                s.Mat(DetailMat.Rust);
                for (int k = 0; k + 1 < count; k++)
                {
                    if (k == crushed || k + 1 == crushed) continue;
                    float cx = (k + 0.5f - (count - 1) * 0.5f) * radius * 2.15f;
                    Lattice(s, new Vector3(cx - radius * 1.1f, height + radius * 0.55f, 0f), new Vector3(cx + radius * 1.1f, height + radius * 0.55f, 0f), new Vector3(cx - radius * 1.1f, height + radius * 0.55f + 1.1f, 0f), new Vector3(cx + radius * 1.1f, height + radius * 0.55f + 1.1f, 0f), 1.2f, 0.11f, face);
                }
                // a feed pipe up the side
                s.Mat(DetailMat.DarkMetal);
                float px = -(count - 1) * 0.5f * radius * 2.15f - radius - 0.4f;
                DetailKit.One(s, 0, new Vector3(px, height * 0.55f, 0f), new Vector3(0.5f, height * 1.1f, 0.5f), Quaternion.identity);
            }
            s.SameAllLevels();
            s.End();
        }

        /// <summary>A portal gantry: two lattice legs, a girder with a trolley.</summary>
        private static void Gantry(DetailSink s, float x, float z, float yaw, float span, float height, int seed)
        {
            var world = At(x, -0.3f, z, yaw);
            s.AtWorld(world);
            var to = DetailSink.Inverse(world).MultiplyVector(new Vector3(-x, 0f, -z)).normalized;
            var face = new Vector3(0f, 0f, to.z >= 0f ? 1f : -1f);
            s.Begin(DetailMat.Rust, false, 0f, false);
            s.Group(100 + Quarter(x, z));
            {
                for (int e = -1; e <= 1; e += 2)
                {
                    float x0 = e * span * 0.5f;
                    for (int k = -1; k <= 1; k += 2)
                        Lattice(s, new Vector3(x0 - 0.7f, 0f, k * 2.4f), new Vector3(x0 - 0.35f, height, k * 0.7f), new Vector3(x0 + 0.7f, 0f, k * 2.4f), new Vector3(x0 + 0.35f, height, k * 0.7f), 2f, 0.16f, face);
                    DetailKit.One(s, 0, new Vector3(x0, height * 0.35f, 0f), new Vector3(0.3f, 0.3f, 3.6f), Quaternion.identity);
                    Footing(s, new Vector3(x0, 0f, 0f), 2.6f, 6.2f);
                    s.Mat(DetailMat.Rust);
                }
                Lattice(s, new Vector3(-span * 0.62f, height, 0.7f), new Vector3(span * 0.62f, height, 0.7f), new Vector3(-span * 0.62f, height + 1.8f, 0.7f), new Vector3(span * 0.62f, height + 1.8f, 0.7f), 2.1f, 0.18f, face);
                Lattice(s, new Vector3(-span * 0.62f, height, -0.7f), new Vector3(span * 0.62f, height, -0.7f), new Vector3(-span * 0.62f, height + 1.8f, -0.7f), new Vector3(span * 0.62f, height + 1.8f, -0.7f), 2.1f, 0.18f, face);
                s.Mat(DetailMat.DarkMetal);
                DetailKit.One(s, 0, new Vector3(span * 0.18f, height - 0.5f, 0f), new Vector3(2.2f, 1.1f, 2f), Quaternion.identity);
                DetailKit.One(s, 0, new Vector3(span * 0.18f, height - 3.8f, 0f), new Vector3(0.08f, 5.6f, 0.08f), Quaternion.identity);
                s.Mat(DetailMat.Rust);
                DetailKit.One(s, 0, new Vector3(span * 0.18f, height - 6.9f, 0f), new Vector3(0.9f, 0.7f, 0.5f), Quaternion.Euler(0f, 0f, 12f));
            }
            s.SameAllLevels();
            s.End();
        }
    }
}
