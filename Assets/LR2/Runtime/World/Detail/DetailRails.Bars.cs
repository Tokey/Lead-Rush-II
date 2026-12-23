using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// The look of the railing bars themselves: round tube, a bend into each end post, weld fillets where one tube meets another, domed
    /// ends on the stairs. Numbers only; <see cref="LR2DetailBars"/> puts the meshes on the bars. Each mesh is in metres, in the axes of its bar
    /// and round its middle, so the bar keeps its name, its box and its collider.
    /// </summary>
    internal sealed partial class DetailRails
    {
        internal enum BarKind { RailTop, RailMid, Post, StairTop, StairMid, StairPost }

        /// <summary>A bar of the map: its middle, the three axes of its transform and its size along them.</summary>
        internal struct BarIn { public BarKind Kind; public Vector3 C, X, Y, Z, Size; }

        internal sealed class BarMesh
        {
            public readonly List<Vector3> V = new List<Vector3>(512), N = new List<Vector3>(512);
            public readonly List<Vector2> UV = new List<Vector2>(512);
            public readonly List<int> T = new List<int>(1536);
        }

        /// <summary><see cref="Full"/> is only for a post that a rail bends into: drawn while that rail (<see cref="Rail"/>) is shot away or bent.
        /// The Mid meshes are the second level: 8 sides, no weld rings. Beyond that the bar's own box is drawn.</summary>
        internal sealed class BarPlan { public BarMesh Look, Full, Mid, FullMid; public int Rail = -1; }

        internal static bool BarKindOf(string name, out BarKind kind)
        {
            switch (name)
            {
                case "RailTop": kind = BarKind.RailTop; return true;
                case "RailMid": kind = BarKind.RailMid; return true;
                case "Post": kind = BarKind.Post; return true;
                case "StairRailTop": kind = BarKind.StairTop; return true;
                case "StairRailMid": kind = BarKind.StairMid; return true;
                case "StairPost": kind = BarKind.StairPost; return true;
                default: kind = BarKind.Post; return false;
            }
        }

        /// <summary>Outer radius of the tube: 48.3 mm posts and top rails, 40 mm knee rail and stair post, 42 and 30 mm stair rails. All inside the old box.</summary>
        internal static float Radius(BarKind k) => k == BarKind.RailTop || k == BarKind.Post ? 0.02415f : k == BarKind.StairTop ? 0.0212f : k == BarKind.StairMid ? 0.015f : 0.02f;

        private const float BendR = 0.075f;

        private struct Stick
        {
            public BarKind kind; public bool post; public Vector3 c, dir; public float half, r;
            public Vector3 A => c - dir * half;
            public Vector3 B => c + dir * half;
        }

        /// <summary>One end of a rail at a post: the bend, or a mitre or cap.</summary>
        private struct RailEnd { public bool bend; public int post; public Vector3 cut; }

        internal static BarPlan[] Bars(IReadOnlyList<BarIn> bars)
        {
            int n = bars.Count;
            var s = new Stick[n];
            for (int i = 0; i < n; i++)
            {
                var b = bars[i];
                int l = b.Size.x >= b.Size.y && b.Size.x >= b.Size.z ? 0 : b.Size.y >= b.Size.z ? 1 : 2;
                Vector3 dir = l == 0 ? b.X : l == 1 ? b.Y : b.Z;
                bool post = b.Kind == BarKind.Post || b.Kind == BarKind.StairPost;
                if (post && dir.y < 0f) dir = -dir;
                s[i] = new Stick { kind = b.Kind, post = post, c = b.C, dir = dir.normalized, half = b.Size[l] * 0.5f, r = Radius(b.Kind) };
            }

            var ends = new RailEnd[n * 2];
            for (int i = 0; i < n * 2; i++) ends[i].post = -1;
            var bentPost = new int[n];
            for (int i = 0; i < n; i++) bentPost[i] = -1;

            // where a deck rail ends on the top of a post
            for (int i = 0; i < n; i++)
            {
                if (s[i].kind != BarKind.RailTop) continue;
                for (int e = 0; e < 2; e++)
                {
                    Vector3 end = e == 0 ? s[i].A : s[i].B, outward = e == 0 ? -s[i].dir : s[i].dir;
                    int post = -1;
                    for (int j = 0; j < n; j++)
                        if (s[j].kind == BarKind.Post && Flat(s[j].c - end).magnitude < 0.03f && Mathf.Abs(s[j].B.y - end.y) < 0.04f) { post = j; break; }
                    if (post < 0) continue;
                    bool goesOn = false;
                    for (int j = 0; j < n && !goesOn; j++)
                    {
                        if (j == i || s[j].kind != BarKind.RailTop) continue;
                        Vector3 d = s[post].c - s[j].c; d.y = 0f;
                        float along = Vector3.Dot(d, s[j].dir);
                        goesOn = Mathf.Abs(s[j].c.y - end.y) < 0.05f && Mathf.Abs(along) < s[j].half + 0.06f && (d - s[j].dir * along).magnitude < 0.05f;
                    }
                    ends[i * 2 + e] = new RailEnd { post = post, bend = !goesOn && s[i].half > 0.2f && s[post].half > 0.2f, cut = outward };
                    if (ends[i * 2 + e].bend) bentPost[post] = i;
                }
            }

            var plans = new BarPlan[n];
            for (int i = 0; i < n; i++)
            {
                var p = plans[i] = new BarPlan();
                var q = bars[i];
                if (s[i].post)
                {
                    p.Look = PostMesh(s, i, bentPost[i] >= 0, q, false);
                    p.Mid = PostMesh(s, i, bentPost[i] >= 0, q, true);
                    if (bentPost[i] >= 0) { p.Rail = bentPost[i]; p.Full = PostMesh(s, i, false, q, false); p.FullMid = PostMesh(s, i, false, q, true); }
                }
                else { p.Look = RailMesh(s, i, ends, q, false); p.Mid = RailMesh(s, i, ends, q, true); }
            }
            return plans;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        // ------------------------------------------------------------------------------------------------ posts

        private static BarMesh PostMesh(Stick[] s, int i, bool bent, BarIn bar, bool mid)
        {
            var m = new BarMesh();
            var p = s[i];
            float r = p.r;
            Vector3 foot = p.A, up = p.dir, x = DetailKit.Across(up), z = Vector3.Cross(up, x);
            int Sides = mid ? 8 : 12;
            Vector3 E(int k) { float a = k * Mathf.PI * 2f / Sides; return x * Mathf.Cos(a) + z * Mathf.Sin(a); }

            // the rails that cross this post
            int saddle = -1, saddle2 = -1;
            var knees = new List<int>(2);
            for (int j = 0; j < s.Length; j++)
            {
                if (s[j].post || !Closest(foot, up, s[j].c, s[j].dir, out float h, out float a, out float gap)) continue;
                if (gap > 0.03f || Mathf.Abs(a) > s[j].half + 0.035f || h < 0.1f || h > p.half * 2f + 0.045f) continue;
                if (Mathf.Abs(h - p.half * 2f) < 0.07f) { if (saddle < 0) saddle = j; else saddle2 = j; }
                else knees.Add(j);
            }

            // top of the tube: under a rail it ends inside the rail's round all the way round, also where that is higher than the box
            float full = p.half * 2f;
            var top = new float[Sides];
            for (int k = 0; k < Sides; k++)
            {
                top[k] = bent ? full - BendR : full;
                if (bent || saddle < 0) continue;
                float t = Meet(foot + E(k) * r, up, s[saddle].c, s[saddle].dir, s[saddle].r, false);
                if (saddle2 >= 0) t = Mathf.Min(t, Meet(foot + E(k) * r, up, s[saddle2].c, s[saddle2].dir, s[saddle2].r, false));
                top[k] = Mathf.Min(full + 0.03f, t + 0.008f);
            }
            var low = new Vector3[Sides]; var high = new Vector3[Sides]; var nn = new Vector3[Sides];
            for (int k = 0; k < Sides; k++) { nn[k] = E(k); low[k] = foot + nn[k] * r; high[k] = foot + nn[k] * r + up * top[k]; }
            Band(m, low, nn, high, nn, 0f, full);
            Cover(m, high, up);
            Fan(m, low, -up);

            if (saddle >= 0 && !bent && !mid)
            {
                var onPost = new Vector3[Sides]; var half = new Vector3[Sides]; var onRail = new Vector3[Sides];
                var na = new Vector3[Sides]; var nm = new Vector3[Sides]; var nb = new Vector3[Sides];
                for (int k = 0; k < Sides; k++)
                {
                    float Under(float radius)
                    {
                        float t = Meet(foot + E(k) * radius, up, s[saddle].c, s[saddle].dir, s[saddle].r, false);
                        if (saddle2 >= 0) t = Mathf.Min(t, Meet(foot + E(k) * radius, up, s[saddle2].c, s[saddle2].dir, s[saddle2].r, false));
                        return Mathf.Min(t, full + 0.03f);
                    }
                    // the fillet never reaches wider than the rail above it, or its back would show at the flanks
                    Vector3 across = Vector3.Cross(up, s[saddle].dir).normalized;
                    float lean = Mathf.Abs(Vector3.Dot(E(k), across)), off = Mathf.Abs(Vector3.Dot(foot - s[saddle].c, across));
                    float widest = lean > 0.01f && saddle2 < 0 ? Mathf.Max(r - 0.0004f, (s[saddle].r * 0.97f - off) / lean) : r + 0.0035f;
                    float outer = Mathf.Min(r + 0.0035f, widest), inner = Mathf.Min(r + 0.0029f, widest);
                    onPost[k] = foot + E(k) * (r - 0.0004f) + up * (Under(r) - 0.0045f);
                    half[k] = foot + E(k) * inner + up * (Under(Mathf.Min(r + 0.002f, widest)) - 0.0022f);
                    onRail[k] = foot + E(k) * outer + up * (Under(outer) + 0.0008f);
                    na[k] = (E(k) - up * 0.35f).normalized; nm[k] = (E(k) - up * 0.45f).normalized; nb[k] = (E(k) * 0.5f - up).normalized;
                }
                Band(m, onPost, na, half, nm, 0f, 0.003f);
                Band(m, half, nm, onRail, nb, 0.003f, 0.006f);
            }

            foreach (int j in knees)
            {
                if (mid) break;
                Closest(foot, up, s[j].c, s[j].dir, out float h, out float a, out _);
                for (int side = -1; side <= 1; side += 2)
                {
                    // only on the side where the rail really goes on
                    if (side * s[j].half - a < 0.06f && side > 0 || a - (-s[j].half) < 0.06f && side < 0) continue;
                    Saddle(m, s[j].c + s[j].dir * a, s[j].dir * side, s[j].r, foot, up, r);
                }
            }
            return Local(m, bar);
        }

        /// <summary>Weld fillet where a tube (axis through <paramref name="c"/>, going <paramref name="dir"/>) runs out of the side of a post.</summary>
        private static void Saddle(BarMesh m, Vector3 c, Vector3 dir, float radius, Vector3 foot, Vector3 up, float post)
        {
            const int Sides = 12;
            Vector3 x = DetailKit.Across(dir), y = Vector3.Cross(dir, x);
            var a = new Vector3[Sides]; var b = new Vector3[Sides]; var d = new Vector3[Sides];
            var na = new Vector3[Sides]; var nb = new Vector3[Sides]; var nd = new Vector3[Sides];
            for (int k = 0; k < Sides; k++)
            {
                float w = k * Mathf.PI * 2f / Sides;
                Vector3 e = x * Mathf.Cos(w) + y * Mathf.Sin(w);
                float outer = radius + 0.0035f;
                a[k] = c + e * outer + dir * Meet(c + e * outer, dir, foot, up, post - 0.0004f, true);
                b[k] = c + e * (radius + 0.0028f) + dir * (Meet(c + e * (radius + 0.002f), dir, foot, up, post, true) + 0.002f);
                d[k] = c + e * (radius - 0.0004f) + dir * (Meet(c + e * radius, dir, foot, up, post, true) + 0.0048f);
                na[k] = (dir + e * 0.3f).normalized; nb[k] = (dir + e).normalized; nd[k] = (e + dir * 0.35f).normalized;
            }
            Band(m, a, na, b, nb, 0f, 0.003f);
            Band(m, b, nb, d, nd, 0.003f, 0.006f);
        }

        // ------------------------------------------------------------------------------------------------ rails

        private static BarMesh RailMesh(Stick[] s, int i, RailEnd[] ends, BarIn bar, bool mid)
        {
            var m = new BarMesh();
            var rail = s[i];
            float r = rail.r;
            int sides = mid ? 8 : r < 0.018f ? 10 : 12, steps = mid ? 3 : Steps;
            var path = new List<Vector3>(16);
            var dirs = new List<Vector3>(16);
            Vector3 A = rail.A, B = rail.B;
            // stair rails run a little past their end posts, so that the cap covers the post
            if (rail.kind == BarKind.StairTop || rail.kind == BarKind.StairMid) { A -= rail.dir * 0.022f; B += rail.dir * 0.022f; }
            var e0 = ends[i * 2]; var e1 = ends[i * 2 + 1];
            // a bend replaces the end: from the post axis, turned down
            if (e0.bend) Arc(s[e0.post], rail, A, -rail.dir, true, steps, path, dirs);
            else { path.Add(A); dirs.Add(rail.dir); }
            if (e1.bend) Arc(s[e1.post], rail, B, rail.dir, false, steps, path, dirs);
            else { path.Add(B); dirs.Add(rail.dir); }
            Tube(m, path, dirs, r, sides, out var firstRing, out var lastRing);

            for (int e = 0; e < 2; e++)
            {
                var end = e == 0 ? e0 : e1;
                Vector3 tip = e == 0 ? path[0] : path[path.Count - 1], outward = e == 0 ? -dirs[0] : dirs[dirs.Count - 1];
                if (mid)
                {
                    // flat ends on the tube's own ring, so no slit is left
                    if (!end.bend) Fan(m, e == 0 ? firstRing : lastRing, outward);
                }
                else if (end.bend)
                {
                    // beads where the elbow is welded to the rail and to the post
                    int at = e == 0 ? Steps : path.Count - 1 - Steps;
                    Bead(m, path[at], dirs[at], r, sides, 0.0022f, 0.008f);
                    Bead(m, tip, outward, r, sides, 0.0022f, 0.008f);
                }
                else if (rail.kind == BarKind.StairTop || rail.kind == BarKind.StairMid)
                {
                    Dome(m, tip, outward, r, sides);
                    Bead(m, tip - outward * 0.006f, outward, r, sides, 0.0016f, 0.005f);
                }
                else Lid(m, tip, outward, r, sides);
            }
            return Local(m, bar);
        }

        private const int Steps = 6;

        /// <summary>Quarter bend of 75 mm from the rail down into the post; added to the path in the order of the path.</summary>
        private static void Arc(Stick post, Stick rail, Vector3 end, Vector3 outward, bool first, int steps, List<Vector3> path, List<Vector3> dirs)
        {
            // where the post's axis passes the rail's height
            Vector3 axis = post.c + post.dir * ((end.y - post.c.y) / Mathf.Max(0.2f, post.dir.y));
            axis.y = end.y;
            Vector3 flat = Flat(outward).normalized, down = Vector3.down, middle = axis - flat * BendR + down * BendR;
            for (int k = 0; k <= steps; k++)
            {
                int j = first ? steps - k : k;
                float a = j * Mathf.PI * 0.5f / steps;
                path.Add(middle + (flat * Mathf.Sin(a) - down * Mathf.Cos(a)) * BendR);
                Vector3 t = flat * Mathf.Cos(a) + down * Mathf.Sin(a);
                dirs.Add(first ? -t : t);
            }
        }

        // ------------------------------------------------------------------------------------------------ pieces of a mesh

        private static void Tube(BarMesh m, List<Vector3> path, List<Vector3> dirs, float r, int sides, out Vector3[] first, out Vector3[] last)
        {
            first = null;
            Vector3 x = DetailKit.Across(dirs[0]);
            var a = new Vector3[sides]; var na = new Vector3[sides];
            float v = 0f;
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 d = dirs[i];
                x = (x - d * Vector3.Dot(x, d)).normalized;
                Vector3 y = Vector3.Cross(d, x);
                var b = new Vector3[sides]; var nb = new Vector3[sides];
                for (int k = 0; k < sides; k++) { float w = k * Mathf.PI * 2f / sides; nb[k] = x * Mathf.Cos(w) + y * Mathf.Sin(w); b[k] = path[i] + nb[k] * r; }
                if (i == 0) first = b;
                else
                {
                    float len = (path[i] - path[i - 1]).magnitude;
                    Band(m, a, na, b, nb, v, v + len);
                    v += len;
                }
                a = b; na = nb;
            }
            last = a;
        }

        private static Vector3[] Circle(Vector3 c, Vector3 axis, float r, int sides)
        {
            Vector3 x = DetailKit.Across(axis), y = Vector3.Cross(axis, x);
            var p = new Vector3[sides];
            for (int k = 0; k < sides; k++) { float w = k * Mathf.PI * 2f / sides; p[k] = c + (x * Mathf.Cos(w) + y * Mathf.Sin(w)) * r; }
            return p;
        }

        /// <summary>A raised ring round a tube.</summary>
        private static void Bead(BarMesh m, Vector3 c, Vector3 axis, float r, int sides, float high, float wide)
        {
            var p0 = Circle(c - axis * (wide * 0.5f), axis, r - 0.0003f, sides);
            var p1 = Circle(c - axis * (wide * 0.18f), axis, r + high, sides);
            var p2 = Circle(c + axis * (wide * 0.18f), axis, r + high, sides);
            var p3 = Circle(c + axis * (wide * 0.5f), axis, r - 0.0003f, sides);
            var mid = Circle(c, axis, r, sides);
            var n0 = new Vector3[sides]; var n1 = new Vector3[sides]; var n2 = new Vector3[sides]; var n3 = new Vector3[sides];
            for (int k = 0; k < sides; k++)
            {
                Vector3 o = (mid[k] - c) / r;
                n0[k] = (o - axis * 0.9f).normalized; n1[k] = (o - axis * 0.3f).normalized; n2[k] = (o + axis * 0.3f).normalized; n3[k] = (o + axis * 0.9f).normalized;
            }
            Band(m, p0, n0, p1, n1, 0f, 0.003f);
            Band(m, p1, n1, p2, n2, 0.003f, 0.006f);
            Band(m, p2, n2, p3, n3, 0.006f, 0.009f);
        }

        /// <summary>Pressed domed cap, 6 mm high.</summary>
        private static void Dome(BarMesh m, Vector3 c, Vector3 axis, float r, int sides)
        {
            float k = r / 0.0212f;
            var p0 = Circle(c, axis, r, sides);
            var p1 = Circle(c + axis * 0.0035f, axis, 0.018f * k, sides);
            var p2 = Circle(c + axis * 0.0055f, axis, 0.01f * k, sides);
            var n0 = new Vector3[sides]; var n1 = new Vector3[sides]; var n2 = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                Vector3 o = (p0[i] - c) / r;
                n0[i] = (o + axis * 0.4f).normalized; n1[i] = (o * 0.6f + axis).normalized; n2[i] = (o * 0.2f + axis).normalized;
            }
            Band(m, p0, n0, p1, n1, 0f, 0.005f);
            Band(m, p1, n1, p2, n2, 0.005f, 0.012f);
            Fan(m, p2, axis);
        }

        /// <summary>Flat end plate with a small chamfer.</summary>
        private static void Lid(BarMesh m, Vector3 c, Vector3 axis, float r, int sides)
        {
            var p0 = Circle(c, axis, r, sides);
            var p1 = Circle(c + axis * 0.0025f, axis, r - 0.0025f, sides);
            var n = new Vector3[sides];
            for (int i = 0; i < sides; i++) n[i] = ((p0[i] - c) / r + axis).normalized;
            Band(m, p0, n, p1, n, 0f, 0.003f);
            Fan(m, p1, axis);
        }

        private static void Band(BarMesh m, Vector3[] a, Vector3[] na, Vector3[] b, Vector3[] nb, float va, float vb)
        {
            int n = a.Length, start = m.V.Count;
            for (int k = 0; k <= n; k++)
            {
                m.V.Add(a[k % n]); m.N.Add(na[k % n]); m.UV.Add(new Vector2(k / (float)n, va));
                m.V.Add(b[k % n]); m.N.Add(nb[k % n]); m.UV.Add(new Vector2(k / (float)n, vb));
            }
            for (int k = 0; k < n; k++)
            {
                int i = start + k * 2;
                Triangle(m, i, i + 2, i + 3);
                Triangle(m, i, i + 3, i + 1);
            }
        }

        private static void Fan(BarMesh m, Vector3[] ring, Vector3 normal)
        {
            int start = m.V.Count;
            for (int k = 0; k < ring.Length; k++) { m.V.Add(ring[k]); m.N.Add(normal); m.UV.Add(new Vector2(k / (float)ring.Length, 0f)); }
            for (int k = 1; k + 1 < ring.Length; k++) Triangle(m, start, start + k, start + k + 1);
        }

        /// <summary>Closes a ring that is cut to a saddle: from its middle, as the ring is not flat.</summary>
        private static void Cover(BarMesh m, Vector3[] ring, Vector3 up)
        {
            Vector3 c = Vector3.zero;
            foreach (var p in ring) c += p;
            int start = m.V.Count, n = ring.Length;
            m.V.Add(c / n); m.N.Add(up); m.UV.Add(Vector2.zero);
            for (int k = 0; k < n; k++) { m.V.Add(ring[k]); m.N.Add(up); m.UV.Add(new Vector2(k / (float)n, 0f)); }
            for (int k = 0; k < n; k++) Triangle(m, start, start + 1 + k, start + 1 + (k + 1) % n);
        }

        /// <summary>Unity draws the side from which the corners run clockwise: the side that the normals name.</summary>
        private static void Triangle(BarMesh m, int a, int b, int c)
        {
            Vector3 x = Vector3.Cross(m.V[b] - m.V[a], m.V[c] - m.V[a]);
            if (x.sqrMagnitude < 1e-16f) return;
            bool turn = Vector3.Dot(x, m.N[a] + m.N[b] + m.N[c]) < 0f;
            m.T.Add(a); m.T.Add(turn ? c : b); m.T.Add(turn ? b : c);
        }

        private static BarMesh Local(BarMesh m, BarIn bar)
        {
            for (int i = 0; i < m.V.Count; i++)
            {
                Vector3 d = m.V[i] - bar.C, n = m.N[i];
                m.V[i] = new Vector3(Vector3.Dot(d, bar.X), Vector3.Dot(d, bar.Y), Vector3.Dot(d, bar.Z));
                m.N[i] = new Vector3(Vector3.Dot(n, bar.X), Vector3.Dot(n, bar.Y), Vector3.Dot(n, bar.Z));
            }
            return m;
        }

        // ------------------------------------------------------------------------------------------------ where tubes meet

        /// <summary>Along the line from p going d: how far to where it meets the round of a tube (axis through c going e, radius r). Without a
        /// meeting, the closest place. <paramref name="far"/>: the far crossing, else the near one.</summary>
        private static float Meet(Vector3 p, Vector3 d, Vector3 c, Vector3 e, float r, bool far)
        {
            Vector3 w = p - c, wp = w - e * Vector3.Dot(w, e), dp = d - e * Vector3.Dot(d, e);
            float a = dp.sqrMagnitude, b = 2f * Vector3.Dot(wp, dp), k = wp.sqrMagnitude - r * r;
            if (a < 1e-9f) return 0f;
            float root = Mathf.Sqrt(Mathf.Max(0f, b * b - 4f * a * k));
            return (far ? -b + root : -b - root) / (2f * a);
        }

        /// <summary>Closest places of two lines: t along the first, a along the second, gap between them.</summary>
        private static bool Closest(Vector3 p, Vector3 d, Vector3 c, Vector3 e, out float t, out float a, out float gap)
        {
            Vector3 w = p - c;
            float k = Vector3.Dot(d, e), den = 1f - k * k;
            t = a = gap = 0f;
            if (den < 0.05f) return false;
            t = (k * Vector3.Dot(w, e) - Vector3.Dot(w, d)) / den;
            a = Vector3.Dot(w + d * t, e);
            gap = (w + d * t - e * a).magnitude;
            return true;
        }
    }
}
