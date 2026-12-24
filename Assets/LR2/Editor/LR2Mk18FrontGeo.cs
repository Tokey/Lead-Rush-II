#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// The shapes of the MK18's new front end, in the gun's own space (metres, +z to the muzzle, bore at y = 0.010):
    /// a free-float handguard with long open slots, the barrel with its gas block and tube, and a muzzle brake.
    /// Pure geometry (no assets), so it can be checked outside Unity. <see cref="LR2Mk18BarrelBuilder"/> puts it on the gun.
    /// </summary>
    internal static class LR2Mk18FrontGeo
    {
        public const float BoreY = 0.010f;
        public const float TipZ = 0.5174f;               // the muzzle stays where the flash hider's tip was
        public const float HandguardRearZ = 0.0706f;
        public const float HandguardFrontZ = 0.3233f;
        public const float BrakeRearZ = 0.4574f;

        /// <summary>Vertices and triangles of one part, with explicit normals: flat faces and bevels stay crisp, round ones smooth.</summary>
        internal sealed class Part
        {
            public readonly List<Vector3> P = new List<Vector3>(8192);
            public readonly List<Vector3> N = new List<Vector3>(8192);
            public readonly List<int> T = new List<int>(24576);
            private readonly Dictionary<(int, int, int, int, int, int), int> _weld = new Dictionary<(int, int, int, int, int, int), int>();

            private int Add(Vector3 p, Vector3 n)
            {
                var key = (Mathf.RoundToInt(p.x * 200000f), Mathf.RoundToInt(p.y * 200000f), Mathf.RoundToInt(p.z * 200000f),
                           Mathf.RoundToInt(n.x * 500f), Mathf.RoundToInt(n.y * 500f), Mathf.RoundToInt(n.z * 500f));
                if (_weld.TryGetValue(key, out int i)) return i;
                i = P.Count;
                P.Add(p); N.Add(n);
                _weld[key] = i;
                return i;
            }

            /// <summary>Winds the triangle so that its front shows to the side its normals point to. Slivers without area are dropped.</summary>
            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
            {
                Vector3 face = Vector3.Cross(b - a, c - a);
                if (face.sqrMagnitude < 1e-17f) return;
                int i = Add(a, na), j = Add(b, nb), k = Add(c, nc);
                if (i == j || j == k || i == k) return;
                if (Vector3.Dot(face, na + nb + nc) < 0f) { int s = j; j = k; k = s; }
                T.Add(i); T.Add(j); T.Add(k);
            }

            /// <summary>Corners in order around the quad.</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
            {
                Tri(a, b, c, na, nb, nc);
                Tri(a, c, d, na, nc, nd);
            }

            public void FlatTri(Vector3 a, Vector3 b, Vector3 c, Vector3 toward)
            {
                Vector3 n = Unit(Vector3.Cross(b - a, c - a));
                if (Vector3.Dot(n, toward) < 0f) n = -n;
                Tri(a, b, c, n, n, n);
            }

            public void Flat(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 toward)
            {
                FlatTri(a, b, c, toward);
                FlatTri(a, c, d, toward);
            }
        }

        // Vector3.normalized gives zero below 1e-5, and many of these edges are that short.
        internal static Vector3 Unit(Vector3 v)
        {
            float m = Mathf.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
            return m > 1e-20f ? new Vector3(v.x / m, v.y / m, v.z / m) : Vector3.zero;
        }

        private static Vector3 V(float xMm, float yMm, float zMm) => new Vector3(xMm * 0.001f, yMm * 0.001f, zMm * 0.001f);
        private static Vector2 Unit2(float x, float y)
        {
            float m = Mathf.Sqrt(x * x + y * y);
            return m > 1e-20f ? new Vector2(x / m, y / m) : Vector2.zero;
        }

        // ------------------------------------------------------------------ what comes off the gun

        /// <summary>
        /// The triangles of a body mesh that the new front end replaces: whole connected pieces of the old mesh (the quad rail's
        /// four shells, its clamp and screws, the eight-sided barrel, gas tube, gas block and flash hider, the hider where it was
        /// first or where the long barrel moved it). Positions in gun space; three indices per triangle.
        /// </summary>
        public static bool[] OldFront(Vector3[] pos, int[] tris, out int pieces)
        {
            var weld = new Dictionary<(int, int, int), int>();
            var of = new int[pos.Length];
            for (int i = 0; i < pos.Length; i++)
            {
                var key = (Mathf.RoundToInt(pos[i].x * 20000f), Mathf.RoundToInt(pos[i].y * 20000f), Mathf.RoundToInt(pos[i].z * 20000f));
                if (!weld.TryGetValue(key, out int w)) weld[key] = w = weld.Count;
                of[i] = w;
            }
            var parent = new int[weld.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Root(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int a = Root(of[tris[t]]);
                parent[Root(of[tris[t + 1]])] = a;
                parent[Root(of[tris[t + 2]])] = a;
            }
            var box = new Dictionary<int, (Vector3 lo, Vector3 hi, float r)>();
            for (int i = 0; i < tris.Length; i++)
            {
                int c = Root(of[tris[i]]);
                Vector3 p = pos[tris[i]];
                float r = Mathf.Sqrt(p.x * p.x + (p.y - BoreY) * (p.y - BoreY));
                box[c] = box.TryGetValue(c, out var b) ? (Vector3.Min(b.lo, p), Vector3.Max(b.hi, p), Mathf.Max(b.r, r)) : (p, p, r);
            }
            var gone = new HashSet<int>();
            foreach (var kv in box)
            {
                var (lo, hi, r) = kv.Value;
                float length = hi.z - lo.z;
                bool rail = lo.z >= 0.068f && hi.z <= 0.326f && length > 0.2f && r <= 0.034f;
                bool barrel = lo.z >= 0.055f && lo.z <= 0.075f && hi.z >= 0.30f && hi.z <= 0.345f && r <= 0.0135f;
                bool tube = lo.z < 0.04f && hi.z >= 0.25f && hi.z <= 0.28f && lo.y >= 0.015f && lo.x >= -0.003f && hi.x <= 0.003f;
                bool block = lo.z >= 0.25f && hi.z <= 0.285f && lo.y >= 0.012f && hi.y <= 0.030f && lo.x >= -0.005f && hi.x <= 0.005f;
                bool hider = lo.z >= 0.30f && hi.z <= 0.53f && length <= 0.065f && r <= 0.0135f;
                // the old rail's clamp at the receiver and its screw heads sat on the faces that are gone
                bool clamp = lo.z >= 0.068f && hi.z <= 0.097f && length > 0.015f && hi.x - lo.x > 0.04f;
                bool screw = lo.z >= 0.066f && hi.z <= 0.074f && hi.x - lo.x < 0.008f && hi.y - lo.y < 0.008f;
                if (rail || barrel || tube || block || hider || clamp || screw) gone.Add(kv.Key);
            }
            pieces = gone.Count;
            var result = new bool[tris.Length / 3];
            for (int t = 0; t < result.Length; t++) result[t] = gone.Contains(Root(of[tris[3 * t]]));
            return result;
        }

        // ------------------------------------------------------------------ prisms (rail teeth, gas block)

        /// <summary>The convex polygon (counterclockwise, mm) with each edge moved inward by its own distance.</summary>
        private static Vector2[] Inset(Vector2[] poly, float[] by)
        {
            int n = poly.Length;
            var result = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                int h = (i + n - 1) % n;
                Vector2 d0 = Unit2(poly[i].x - poly[h].x, poly[i].y - poly[h].y);
                Vector2 d1 = Unit2(poly[(i + 1) % n].x - poly[i].x, poly[(i + 1) % n].y - poly[i].y);
                Vector2 p0 = poly[i] + new Vector2(-d0.y, d0.x) * by[h];
                Vector2 p1 = poly[i] + new Vector2(-d1.y, d1.x) * by[i];
                float cross = d0.x * d1.y - d0.y * d1.x;
                if (Mathf.Abs(cross) < 1e-5f) { result[i] = p0; continue; }
                Vector2 w = p1 - p0;
                float t = (w.x * d1.y - w.y * d1.x) / cross;
                result[i] = p0 + d0 * t;
            }
            return result;
        }

        /// <summary>
        /// A bar along z with a convex cross section (x, y in mm, counterclockwise) and chamfered ends. <paramref name="flush"/>
        /// marks the edges that lie on another part and get no chamfer.
        /// </summary>
        private static void Prism(Part m, Vector2[] poly, float z0, float z1, float chamfer, bool[] flush = null)
        {
            int n = poly.Length;
            var by = new float[n];
            for (int i = 0; i < n; i++) by[i] = flush != null && flush[i] ? 0f : chamfer;
            var inner = Inset(poly, by);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector2 d = Unit2(poly[j].x - poly[i].x, poly[j].y - poly[i].y);
                var side = new Vector3(d.y, -d.x, 0f);
                m.Flat(V(poly[i].x, poly[i].y, z0 + chamfer), V(poly[j].x, poly[j].y, z0 + chamfer),
                       V(poly[j].x, poly[j].y, z1 - chamfer), V(poly[i].x, poly[i].y, z1 - chamfer), side);
                m.Flat(V(inner[i].x, inner[i].y, z0), V(inner[j].x, inner[j].y, z0),
                       V(poly[j].x, poly[j].y, z0 + chamfer), V(poly[i].x, poly[i].y, z0 + chamfer), side - Vector3.forward);
                m.Flat(V(inner[i].x, inner[i].y, z1), V(inner[j].x, inner[j].y, z1),
                       V(poly[j].x, poly[j].y, z1 - chamfer), V(poly[i].x, poly[i].y, z1 - chamfer), side + Vector3.forward);
            }
            for (int i = 1; i + 1 < n; i++)
            {
                m.FlatTri(V(inner[0].x, inner[0].y, z0), V(inner[i].x, inner[i].y, z0), V(inner[i + 1].x, inner[i + 1].y, z0), Vector3.back);
                m.FlatTri(V(inner[0].x, inner[0].y, z1), V(inner[i].x, inner[i].y, z1), V(inner[i + 1].x, inner[i + 1].y, z1), Vector3.forward);
            }
        }

        private static Vector2[] XY(params float[] v)
        {
            var r = new Vector2[v.Length / 2];
            for (int i = 0; i < r.Length; i++) r[i] = new Vector2(v[2 * i], v[2 * i + 1]);
            return r;
        }

        // ------------------------------------------------------------------ handguard

        // Outer cross section, mm, counterclockwise seen from the muzzle. It stays inside the old quad rail's outline; the faces
        // lie where the old rails had the floors of their grooves, so the hand and the clamps are where they were.
        private static readonly Vector2[] Outer = XY(9.5f, -12f, 19.5f, -1.5f, 19.5f, 20.5f, 10.5f, 28.7f,
                                                     -10.5f, 28.7f, -19.5f, 20.5f, -19.5f, -1.5f, -9.5f, -12f);
        private const float Wall = 3.0f, CornerBevel = 0.7f, RimBevel = 0.6f, EndBevel = 0.7f;
        // Ends of the four bays, mm: ribs of 8 mm between the slots, the same on all faces.
        private static readonly float[] Bays = { 70.6f, 152f, 206f, 260f, 323.3f };
        private static readonly float[] SlotFrom = { 102f, 156f, 210f, 264f };
        private static readonly float[] SlotTo = { 148f, 202f, 256f, 310f };

        private struct Slot
        {
            public float z0, z1, half;       // mm; half = half of the width across the face
            public bool Is => half > 0f;
        }

        /// <summary>The slot of one face (0 lower right, 1 right, 2 upper right, 3 top, 4 upper left, 5 left, 6 lower left, 7 bottom) in one bay.</summary>
        private static Slot SlotOf(int face, int bay)
        {
            var s = new Slot { z0 = SlotFrom[bay], z1 = SlotTo[bay] };
            switch (face)
            {
                case 1: s.half = bay < 2 ? 8f : 0f; break;                 // the laser's rail covers the front of the right side
                case 5: s.half = 8f; break;
                case 2: case 4: s.half = 3.5f; break;
                case 0: case 6: s.half = 4.7f; break;
                case 7:                                                    // the middle of the bottom carries the grip rail
                    s.half = bay == 1 ? 0f : 6f;
                    if (bay == 2) s.z0 = 231f;
                    break;
                default: s.half = 0f; break;                               // the top rail lies on the top face
            }
            return s;
        }

        private const int ArcSteps = 5;

        /// <summary>Outline of a slot grown by <paramref name="grow"/> (mm), as (across, along) with the outward direction of each point.</summary>
        private static void Loop(Slot s, float grow, Vector2[] at, Vector2[] outward)
        {
            float r = s.half * 0.85f;
            float sx = s.half - r, z0 = s.z0 + r, z1 = s.z1 - r;
            for (int c = 0; c < 4; c++)
            {
                float cs = c < 2 ? sx : -sx, cz = c == 1 || c == 2 ? z1 : z0;
                for (int k = 0; k <= ArcSteps; k++)
                {
                    float a = (-90f + 90f * c + 90f * k / ArcSteps) * Mathf.Deg2Rad;
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    at[c * (ArcSteps + 1) + k] = new Vector2(cs, cz) + d * (r + grow);
                    outward[c * (ArcSteps + 1) + k] = d;
                }
            }
        }

        public static Part Handguard()
        {
            var m = new Part();
            int faces = Outer.Length;
            var by = new float[faces];
            for (int i = 0; i < faces; i++) by[i] = Wall;
            var inner = Inset(Outer, by);
            var dir = new Vector2[faces];
            var nrm = new Vector3[faces];
            var start = new Vector2[faces];          // where the flat part of an outer face begins and ends (mm)
            var end = new Vector2[faces];
            for (int i = 0; i < faces; i++)
            {
                Vector2 a = Outer[i], b = Outer[(i + 1) % faces];
                dir[i] = Unit2(b.x - a.x, b.y - a.y);
                nrm[i] = new Vector3(dir[i].y, -dir[i].x, 0f);
                start[i] = a + dir[i] * CornerBevel;
                end[i] = b - dir[i] * CornerBevel;
            }
            int bays = Bays.Length - 1, points = 4 * (ArcSteps + 1);
            var at = new Vector2[points]; var away = new Vector2[points];
            var wide = new Vector2[points]; var unused = new Vector2[points];

            for (int f = 0; f < faces; f++)
            {
                Vector3 n = nrm[f];
                Vector2 a = Outer[f], b = Outer[(f + 1) % faces];
                Vector2 mid = (a + b) * 0.5f;
                Vector2 midIn = mid + new Vector2(-dir[f].y, dir[f].x) * Wall;
                int g = (f + 1) % faces;
                for (int bay = 0; bay < bays; bay++)
                {
                    float z0 = Bays[bay], z1 = Bays[bay + 1];
                    float o0 = bay == 0 ? z0 + EndBevel : z0, o1 = bay == bays - 1 ? z1 - EndBevel : z1;
                    Slot slot = SlotOf(f, bay);

                    // outer and inner face of this bay, around the slot
                    for (int side = 0; side < 2; side++)
                    {
                        bool outside = side == 0;
                        Vector2 lo = outside ? start[f] : inner[f], hi = outside ? end[f] : inner[g];
                        Vector2 centre = outside ? mid : midIn;
                        Vector3 nn = outside ? n : -n;
                        float c0 = outside ? o0 : z0, c1 = outside ? o1 : z1;
                        Vector3 c00 = V(lo.x, lo.y, c0), c10 = V(hi.x, hi.y, c0), c11 = V(hi.x, hi.y, c1), c01 = V(lo.x, lo.y, c1);
                        if (!slot.Is) { m.Quad(c00, c10, c11, c01, nn, nn, nn, nn); continue; }
                        Loop(slot, RimBevel, at, away);
                        var p = new Vector3[points];
                        for (int i = 0; i < points; i++)
                        {
                            Vector2 q = centre + dir[f] * at[i].x;
                            p[i] = V(q.x, q.y, at[i].y);
                        }
                        // the arcs fan from the corner of the bay they face; four bands join the corners
                        Vector3[] corner = { c10, c11, c01, c00 };
                        for (int c = 0; c < 4; c++)
                        {
                            int first = c * (ArcSteps + 1), last = first + ArcSteps, next = ((c + 1) % 4) * (ArcSteps + 1);
                            for (int k = first; k < last; k++) m.Tri(corner[c], p[k], p[k + 1], nn, nn, nn);
                            m.Tri(corner[c], p[last], p[next], nn, nn, nn);
                            m.Tri(corner[c], p[next], corner[(c + 1) % 4], nn, nn, nn);
                        }
                    }

                    if (slot.Is)
                    {
                        // the rim: bevel, wall through, bevel
                        Loop(slot, RimBevel, wide, unused);
                        Loop(slot, 0f, at, away);
                        for (int i = 0; i < points; i++)
                        {
                            int j = (i + 1) % points;
                            Vector3 At(Vector2 l, float depth)
                            {
                                Vector2 q = mid + dir[f] * l.x + new Vector2(-dir[f].y, dir[f].x) * depth;
                                return V(q.x, q.y, l.y);
                            }
                            Vector3 Into(Vector2 d) => Unit(new Vector3(-dir[f].x * d.x, -dir[f].y * d.x, -d.y));
                            Vector3 wi = Into(away[i]), wj = Into(away[j]);
                            m.Flat(At(wide[i], 0f), At(wide[j], 0f), At(at[j], RimBevel), At(at[i], RimBevel), Unit(n + wi + wj));
                            m.Quad(At(at[i], RimBevel), At(at[j], RimBevel), At(at[j], Wall - RimBevel), At(at[i], Wall - RimBevel), wi, wj, wj, wi);
                            m.Flat(At(at[i], Wall - RimBevel), At(at[j], Wall - RimBevel), At(wide[j], Wall), At(wide[i], Wall), Unit(-n + wi + wj));
                        }
                    }

                    // the bevelled corner between this face and the next
                    m.Flat(V(end[f].x, end[f].y, o0), V(start[g].x, start[g].y, o0), V(start[g].x, start[g].y, o1), V(end[f].x, end[f].y, o1), n + nrm[g]);
                }

                // the two end rings, with a bevel on the outer edge
                for (int e = 0; e < 2; e++)
                {
                    float z = e == 0 ? Bays[0] : Bays[bays], zi = e == 0 ? z + EndBevel : z - EndBevel;
                    Vector3 face = e == 0 ? Vector3.back : Vector3.forward;
                    Vector2 back = new Vector2(-dir[f].y, dir[f].x) * EndBevel, backG = new Vector2(-dir[g].y, dir[g].x) * EndBevel;
                    Vector2 s = start[f] + back, t = end[f] + back, u = start[g] + backG;
                    m.Flat(V(start[f].x, start[f].y, zi), V(end[f].x, end[f].y, zi), V(t.x, t.y, z), V(s.x, s.y, z), n + face);
                    m.Flat(V(end[f].x, end[f].y, zi), V(start[g].x, start[g].y, zi), V(u.x, u.y, z), V(t.x, t.y, z), n + nrm[g] + face);
                    m.Flat(V(s.x, s.y, z), V(t.x, t.y, z), V(inner[g].x, inner[g].y, z), V(inner[f].x, inner[f].y, z), face);
                    m.FlatTri(V(t.x, t.y, z), V(u.x, u.y, z), V(inner[g].x, inner[g].y, z), face);
                }
            }
            Clamp(m);
            TopRail(m);
            SideRail(m);
            BottomRail(m);
            return m;
        }

        /// <summary>The thick rear end that clamps the handguard on the barrel nut, with its cross screws.</summary>
        private static void Clamp(Part m)
        {
            var by = new float[Outer.Length];
            for (int i = 0; i < by.Length; i++) by[i] = i == 3 ? 0f : -1.5f;     // proud of the tube, level under the rail
            Prism(m, Inset(Outer, by), 68f, 96f, 0.8f);
            for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i < 2; i++)
                    Screw(m, s, 4f + 11f * i, 76f + 12f * i);
        }

        /// <summary>A socket head on a side face of the clamp: a low ring with a six-sided hollow.</summary>
        private static void Screw(Part m, int side, float yMm, float zMm)
        {
            const float face = 21f, top = 22.1f, head = 3.2f, socket = 1.5f;
            const int n = 12;
            var across = new Vector3(side, 0f, 0f);
            Vector3 At(float x, float r, float a) => V(side * x, yMm + r * Mathf.Sin(a), zMm + r * Mathf.Cos(a));
            for (int i = 0; i < n; i++)
            {
                float a = 2f * Mathf.PI * i / n, b = 2f * Mathf.PI * (i + 1) / n;
                Vector3 ra = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a)), rb = new Vector3(0f, Mathf.Sin(b), Mathf.Cos(b));
                m.Quad(At(face - 0.2f, head, a), At(face - 0.2f, head, b), At(top - 0.4f, head, b), At(top - 0.4f, head, a), ra, rb, rb, ra);
                m.Flat(At(top - 0.4f, head, a), At(top - 0.4f, head, b), At(top, head - 0.4f, b), At(top, head - 0.4f, a), across + ra);
                m.Flat(At(top, head - 0.4f, a), At(top, head - 0.4f, b), At(top, socket, b), At(top, socket, a), across);
                m.Flat(At(top, socket, a), At(top, socket, b), At(face, socket, b), At(face, socket, a), -(ra + rb));
                m.FlatTri(At(face, 0f, 0f), At(face, socket, a), At(face, socket, b), across);
            }
        }

        /// <summary>The top picatinny rail, at the places of the old one (the iron front sight stands on it).</summary>
        private static void TopRail(Part m)
        {
            const float x = 8.6f, y0 = 28.2f, w0 = 30f, w1 = 33.8f, y1 = 35f, front = 323.3f;
            var teeth = new List<Vector2> { new Vector2(70.6f, 73.6f) };
            for (int i = 0; i < 24; i++) teeth.Add(new Vector2(78.3f + 10f * i, 83.6f + 10f * i));
            teeth.Add(new Vector2(318.4f, front));
            var windows = new List<Vector2>();
            for (int i = 0; i < 21; i++) windows.Add(new Vector2(104f + 10f * i, 108.5f + 10f * i));

            var zs = new SortedSet<float> { HandguardRearZ * 1000f, front };
            foreach (var t in teeth) { zs.Add(t.x); zs.Add(t.y); }
            foreach (var w in windows) { zs.Add(w.x); zs.Add(w.y); }
            var z = new List<float>(zs);
            float[] ys = { y0, w0, w1, y1 };
            for (int i = 0; i + 1 < z.Count; i++)
            {
                float a = z[i], b = z[i + 1], c = (a + b) * 0.5f;
                bool open = windows.Exists(w => c > w.x && c < w.y);
                for (int k = 0; k < 3; k++)
                {
                    if (k == 1 && open) continue;
                    for (int s = -1; s <= 1; s += 2)
                        m.Flat(V(s * x, ys[k], a), V(s * x, ys[k + 1], a), V(s * x, ys[k + 1], b), V(s * x, ys[k], b), Vector3.right * s);
                }
                m.Flat(V(-x, y1, a), V(x, y1, a), V(x, y1, b), V(-x, y1, b), Vector3.up);     // under the teeth too: their bevels leave corner gaps
                m.Flat(V(-x, y0, a), V(x, y0, a), V(x, y0, b), V(-x, y0, b), Vector3.down);
                if (open)
                {
                    m.Flat(V(-x, w0, a), V(x, w0, a), V(x, w0, b), V(-x, w0, b), Vector3.up);
                    m.Flat(V(-x, w1, a), V(x, w1, a), V(x, w1, b), V(-x, w1, b), Vector3.down);
                }
            }
            foreach (var w in windows)
            {
                m.Flat(V(-x, w0, w.x), V(x, w0, w.x), V(x, w1, w.x), V(-x, w1, w.x), Vector3.forward);
                m.Flat(V(-x, w0, w.y), V(x, w0, w.y), V(x, w1, w.y), V(-x, w1, w.y), Vector3.back);
            }
            for (int e = 0; e < 2; e++)
            {
                float at = e == 0 ? z[0] : z[z.Count - 1];
                for (int k = 0; k < 3; k++)
                    m.Flat(V(-x, ys[k], at), V(x, ys[k], at), V(x, ys[k + 1], at), V(-x, ys[k + 1], at), e == 0 ? Vector3.back : Vector3.forward);
            }
            var tooth2 = XY(-8.6f, 35f, 8.6f, 35f, 11.5f, 37.2f, 11.5f, 37.8f, 8.9f, 40f, -8.9f, 40f, -11.5f, 37.8f, -11.5f, 37.2f);
            var flush = new bool[tooth2.Length];
            flush[0] = true;
            foreach (var t in teeth) Prism(m, tooth2, t.x, t.y, 0.4f, flush);
        }

        /// <summary>A short rail on the right side, where the laser device is clamped.</summary>
        private static void SideRail(Part m)
        {
            var floor = XY(19.4f, 0.9f, 21f, -1f, 21f, 20.2f, 19.4f, 18.5f);
            var tooth = XY(19.4f, 0.9f, 21f, -1f, 24f, 1.7f, 24f, 17.4f, 21f, 20.2f, 19.4f, 18.5f);
            Prism(m, floor, 223.8f, 323.3f, 0.4f);
            for (int i = 0; i < 8; i++) Prism(m, tooth, 228.8f + 10f * i, 233.5f + 10f * i, 0.4f);
            Prism(m, tooth, 308.8f, 323.3f, 0.4f);
        }

        /// <summary>A short rail below, where the fore grips are clamped.</summary>
        private static void BottomRail(Part m)
        {
            var floor = XY(-10.6f, -13.7f, 10.6f, -13.7f, 7.8f, -11.9f, -7.8f, -11.9f);
            var tooth = XY(-10.6f, -13.7f, -7.8f, -16.7f, 7.8f, -16.7f, 10.6f, -13.7f, 7.8f, -11.9f, -7.8f, -11.9f);
            Prism(m, floor, 158.8f, 223.5f, 0.4f);
            for (int i = 0; i < 7; i++) Prism(m, tooth, 158.8f + 10f * i, 163.5f + 10f * i, 0.4f);
        }

        // ------------------------------------------------------------------ round parts

        /// <summary>
        /// A surface of revolution around the bore from a profile of (z, radius) in mm, walked so that the outside is on its
        /// left (+z along the outside of a tube). Corners are rounded with the given radius; 0 keeps them sharp.
        /// </summary>
        private static void Lathe(Part m, float[] zr, float[] round, float[] angles, float flat = 0f)
        {
            int n = zr.Length / 2;
            var pts = new List<Vector2>();
            var na = new List<Vector2>();            // normal of the piece that leaves a point
            var nb = new List<Vector2>();            // normal of the piece that arrives at it
            Vector2 P(int i) => new Vector2(zr[2 * i], zr[2 * i + 1]);
            Vector2 Side(Vector2 a, Vector2 b) { var d = Unit2(b.x - a.x, b.y - a.y); return new Vector2(-d.y, d.x); }
            for (int i = 0; i < n; i++)
            {
                Vector2 c = P(i);
                if (i == 0) { pts.Add(c); nb.Add(Side(c, P(1))); na.Add(Side(c, P(1))); continue; }
                if (i == n - 1) { var s = Side(P(i - 1), c); pts.Add(c); nb.Add(s); na.Add(s); continue; }
                Vector2 before = Side(P(i - 1), c), after = Side(c, P(i + 1));
                float cos = Mathf.Clamp(Vector2.Dot(before, after), -1f, 1f), turn = Mathf.Acos(cos);
                float r = round != null ? round[i] : 0f;
                if (r <= 0f || turn < 0.02f || turn > 3f) { pts.Add(c); nb.Add(before); na.Add(after); continue; }
                Vector2 din = Unit2(c.x - P(i - 1).x, c.y - P(i - 1).y), dout = Unit2(P(i + 1).x - c.x, P(i + 1).y - c.y);
                float cut = Mathf.Min(r * Mathf.Tan(turn * 0.5f), Mathf.Min((c - P(i - 1)).magnitude, (P(i + 1) - c).magnitude) * 0.45f);
                const int steps = 3;
                Vector2 from = c - din * cut, to = c + dout * cut;
                for (int k = 0; k <= steps; k++)
                {
                    float t = k / (float)steps;
                    Vector2 q = from * ((1f - t) * (1f - t)) + c * (2f * t * (1f - t)) + to * (t * t);
                    Vector2 nrm = Unit2(before.x + (after.x - before.x) * t, before.y + (after.y - before.y) * t);
                    pts.Add(q); nb.Add(nrm); na.Add(nrm);
                }
            }
            for (int i = 0; i + 1 < pts.Count; i++)
                for (int s = 0; s + 1 < angles.Length; s++)
                {
                    float a0 = angles[s], a1 = angles[s + 1];
                    Vector3 p00 = Around(pts[i].x, pts[i].y, a0, flat), p01 = Around(pts[i].x, pts[i].y, a1, flat);
                    Vector3 p11 = Around(pts[i + 1].x, pts[i + 1].y, a1, flat), p10 = Around(pts[i + 1].x, pts[i + 1].y, a0, flat);
                    bool onFlat = Flattened(pts[i].y, a0, a1, flat) && Flattened(pts[i + 1].y, a0, a1, flat);
                    float mid = (a0 + a1) * 0.5f;
                    Vector3 N(Vector2 side, float a) => Unit(onFlat
                        ? new Vector3(0f, (Mathf.Sin(mid) > 0f ? 1f : -1f) * side.y, side.x)
                        : new Vector3(Mathf.Cos(a) * side.y, Mathf.Sin(a) * side.y, side.x));
                    m.Quad(p00, p01, p11, p10, N(na[i], a0), N(na[i], a1), N(nb[i + 1], a1), N(nb[i + 1], a0));
                }
        }

        /// <summary>A point at radius r (mm) around the bore; <paramref name="flat"/> cuts wrench flats above and below.</summary>
        private static Vector3 Around(float zMm, float rMm, float angle, float flat)
        {
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
            if (flat > 0f && rMm * Mathf.Abs(s) > flat) rMm = flat / Mathf.Abs(s);
            return new Vector3(c * rMm * 0.001f, BoreY + s * rMm * 0.001f, zMm * 0.001f);
        }

        private static bool Flattened(float r, float a0, float a1, float flat) =>
            flat > 0f && r * Mathf.Abs(Mathf.Sin(a0)) > flat - 1e-3f && r * Mathf.Abs(Mathf.Sin(a1)) > flat - 1e-3f;

        private static float[] Circle(int steps, params float[] extraDegrees)
        {
            var set = new List<float>();
            for (int i = 0; i <= steps; i++) set.Add(360f * i / steps);
            foreach (float e in extraDegrees)
            {
                float d = e < 0f ? e + 360f : e;
                if (!set.Exists(x => Mathf.Abs(x - d) < 0.8f)) set.Add(d);
                else set[set.FindIndex(x => Mathf.Abs(x - d) < 0.8f)] = d;
            }
            set.Sort();
            var r = new float[set.Count];
            for (int i = 0; i < r.Length; i++) r[i] = set[i] * Mathf.Deg2Rad;
            return r;
        }

        // ------------------------------------------------------------------ barrel, gas block, gas tube

        public static Part Barrel()
        {
            var m = new Part();
            var round = Circle(32);
            // government profile: chamber, the step under the collar, the gas block's seat, thinner in front of it, the
            // grenade launcher notch, the heavy front and the thread shoulder inside the brake
            float[] zr =
            {
                66f, 0f, 66f, 12.6f, 90f, 12.6f, 104f, 9.6f, 258f, 9.6f, 260f, 9.2f, 293f, 9.2f, 297f, 8.2f,
                371f, 8.2f, 376f, 7.0f, 403f, 7.0f, 408f, 9.3f, 446f, 9.3f, 450f, 8.3f, 459f, 8.3f, 459f, 0f,
            };
            float[] soft = { 0f, 0.5f, 3f, 4f, 3f, 1f, 1f, 2.5f, 2.5f, 2.5f, 2.5f, 2.5f, 2f, 1f, 0.4f, 0f };
            Lathe(m, zr, soft, round);

            // gas block: a ring around the barrel with a saddle for the tube on top
            var block = new List<Vector2>();
            for (int i = 0; i <= 18; i++)
            {
                float a = (135f + 270f * i / 18f) * Mathf.Deg2Rad;
                block.Add(new Vector2(11.4f * Mathf.Cos(a), 10f + 11.4f * Mathf.Sin(a)));
            }
            block.Add(new Vector2(5f, 23.9f)); block.Add(new Vector2(4.2f, 24.8f));
            block.Add(new Vector2(-4.2f, 24.8f)); block.Add(new Vector2(-5f, 23.9f));
            Prism(m, block.ToArray(), 262f, 291f, 0.7f);
            // two cross pins of the block, standing a little proud below
            for (int i = 0; i < 2; i++)
            {
                float z = 269f + 15f * i;
                Prism(m, XY(-2.2f, -2.1f, 2.2f, -2.1f, 2.2f, -0.6f, -2.2f, -0.6f), z - 2.2f, z + 2.2f, 0.4f);
            }

            Tube(m, new[] { new Vector2(30f, 23.4f), new Vector2(92f, 23.4f), new Vector2(128f, 21.8f), new Vector2(264f, 21.8f) }, 2.2f, 10);
            return m;
        }

        /// <summary>A round tube along a path of (z, y) in mm in the middle plane of the gun, with mitred bends.</summary>
        private static void Tube(Part m, Vector2[] path, float radius, int sides)
        {
            var ring = new Vector3[path.Length, sides];
            var nr = new Vector3[path.Length, sides];
            for (int i = 0; i < path.Length; i++)
            {
                Vector2 a = path[Mathf.Max(0, i - 1)], b = path[Mathf.Min(path.Length - 1, i + 1)];
                Vector2 d = Unit2(b.x - a.x, b.y - a.y);
                for (int s = 0; s < sides; s++)
                {
                    float ang = 2f * Mathf.PI * s / sides;
                    var n = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang) * d.x, -Mathf.Sin(ang) * d.y);
                    nr[i, s] = Unit(n);
                    ring[i, s] = V(0f, path[i].y, path[i].x) + nr[i, s] * (radius * 0.001f);
                }
            }
            for (int i = 0; i + 1 < path.Length; i++)
                for (int s = 0; s < sides; s++)
                {
                    int t = (s + 1) % sides;
                    m.Quad(ring[i, s], ring[i, t], ring[i + 1, t], ring[i + 1, s], nr[i, s], nr[i, t], nr[i + 1, t], nr[i + 1, s]);
                }
            for (int s = 1; s + 1 < sides; s++)
            {
                m.FlatTri(ring[0, 0], ring[0, s], ring[0, s + 1], Vector3.back);
                m.FlatTri(ring[path.Length - 1, 0], ring[path.Length - 1, s], ring[path.Length - 1, s + 1], Vector3.forward);
            }
        }

        // ------------------------------------------------------------------ muzzle brake

        private const float Body = 11.6f, Chamber = 5.2f, Bore = 3.0f, PortBevel = 0.4f;
        private const float SideHalf = 36f, TopHalf = 12f;             // half angle of the ports, degrees
        private static readonly float[] PortFrom = { 485.5f, 495.5f, 505.5f };
        private static readonly float[] PortTo = { 491.5f, 501.5f, 511.5f };
        private const float WrenchRadius = 11.3f, WrenchFlat = 9.4f;

        public static Part Brake()
        {
            var m = new Part();
            float rim = PortBevel / Body * Mathf.Rad2Deg;
            float corner = Mathf.Asin(WrenchFlat / WrenchRadius) * Mathf.Rad2Deg;
            float inner = Mathf.Asin(WrenchFlat / (WrenchRadius - 0.5f)) * Mathf.Rad2Deg;
            var marks = new List<float> { corner, 180f - corner, 180f + corner, 360f - corner, inner, 180f - inner, 180f + inner, 360f - inner };
            foreach (float centre in new[] { 0f, 180f })
                foreach (float e in new[] { -SideHalf - rim, -SideHalf, SideHalf, SideHalf + rim }) marks.Add(centre + e);
            foreach (float e in new[] { -TopHalf - rim, -TopHalf, TopHalf, TopHalf + rim }) marks.Add(90f + e);
            var a = Circle(40, marks.ToArray());

            // rear face and crush washer
            Lathe(m, new[] { 457.4f, 8.2f, 457.4f, 10.2f, 457.8f, 10.6f, 459.7f, 10.6f, 460.1f, 10.2f, 460.1f, 9.4f, 460.6f, 9.4f }, null, a);
            // wrench flats
            Lathe(m, new[] { 460.6f, WrenchFlat, 460.6f, 10.8f, 461.1f, WrenchRadius, 471.9f, WrenchRadius, 472.4f, 10.8f, 472.4f, WrenchFlat }, null, a, WrenchFlat);
            // relief groove: here the suppressor's rear wall passes, so it is as narrow as the hole in that wall
            Lathe(m, new[] { 472.4f, WrenchFlat, 473f, 9.0f, 481.2f, 9.0f, 481.5f, 9.4f, 481.5f, 11.1f, 482f, Body },
                  new[] { 0f, 0.3f, 0.5f, 0.2f, 0f, 0f }, a);
            // crown, bore and the walls of the expansion chamber
            Lathe(m, new[] { 516.6f, Body, 517.4f, 10.8f, 517.4f, 3.6f, 516.8f, Bore, 513.8f, Bore, 513.8f, Chamber }, null, a);
            // the barrel's face at the back of the chamber, with its own bore running into the dark
            Lathe(m, new[] { 482f, Chamber, 482f, 2.85f, 470f, 2.85f, 470f, 0f }, null, a);

            PortedShell(m, a, Body, 482f, 516.6f, true);
            PortedShell(m, a, Chamber, 482f, 513.8f, false);
            PortWalls(m, a);
            return m;
        }

        private static bool InPort(float degrees, float z, float grow, float growDeg)
        {
            bool along = false;
            for (int i = 0; i < PortFrom.Length; i++)
                if (z >= PortFrom[i] - grow && z <= PortTo[i] + grow) along = true;
            if (!along) return false;
            float right = Mathf.Abs(Mathf.DeltaAngle(degrees, 0f)), left = Mathf.Abs(Mathf.DeltaAngle(degrees, 180f));
            if (Mathf.Min(right, left) <= SideHalf + growDeg) return true;
            // top ports only over the first two side ports
            return z <= PortTo[1] + grow && Mathf.Abs(Mathf.DeltaAngle(degrees, 90f)) <= TopHalf + growDeg;
        }

        private static List<float> ShellZ(float z0, float z1)
        {
            var zs = new SortedSet<float> { z0, z1 };
            for (int i = 0; i < PortFrom.Length; i++)
                foreach (float z in new[] { PortFrom[i] - PortBevel, PortFrom[i], PortTo[i], PortTo[i] + PortBevel })
                    if (z > z0 && z < z1) zs.Add(z);
            return new List<float>(zs);
        }

        /// <summary>A cylinder of the brake with the ports left open. The outer one gets a bevel around each port.</summary>
        private static void PortedShell(Part m, float[] a, float r, float z0, float z1, bool outside)
        {
            var z = ShellZ(z0, z1);
            float R(float angle, float at) => outside && InPort(angle * Mathf.Rad2Deg, at, 0.001f, 0.01f) ? r - PortBevel : r;
            for (int i = 0; i + 1 < z.Count; i++)
                for (int s = 0; s + 1 < a.Length; s++)
                {
                    float mid = (a[s] + a[s + 1]) * 0.5f;
                    if (InPort(mid * Mathf.Rad2Deg, (z[i] + z[i + 1]) * 0.5f, 0f, 0f)) continue;
                    float r00 = R(a[s], z[i]), r01 = R(a[s + 1], z[i]), r11 = R(a[s + 1], z[i + 1]), r10 = R(a[s], z[i + 1]);
                    Vector3 p00 = Around(z[i], r00, a[s], 0f), p01 = Around(z[i], r01, a[s + 1], 0f);
                    Vector3 p11 = Around(z[i + 1], r11, a[s + 1], 0f), p10 = Around(z[i + 1], r10, a[s], 0f);
                    float sign = outside ? 1f : -1f;
                    Vector3 Radial(float angle) => new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * sign;
                    if (r00 == r && r01 == r && r11 == r && r10 == r) m.Quad(p00, p01, p11, p10, Radial(a[s]), Radial(a[s + 1]), Radial(a[s + 1]), Radial(a[s]));
                    else
                    {
                        m.FlatTri(p00, p01, p11, Radial(mid));
                        m.FlatTri(p00, p11, p10, Radial(mid));
                    }
                }
        }

        /// <summary>The walls of the ports, from the outer bevel down into the chamber.</summary>
        private static void PortWalls(Part m, float[] a)
        {
            var z = ShellZ(482f, 513.8f);
            int cols = a.Length - 1, rows = z.Count - 1;
            bool Open(int s, int i)
            {
                if (i < 0 || i >= rows) return false;
                s = (s + cols) % cols;
                return InPort((a[s] + a[s + 1]) * 0.5f * Mathf.Rad2Deg, (z[i] + z[i + 1]) * 0.5f, 0f, 0f);
            }
            for (int i = 0; i < rows; i++)
                for (int s = 0; s < cols; s++)
                {
                    if (!Open(s, i)) continue;
                    for (int e = 0; e < 2; e++)
                    {
                        // the edge toward the lower and the higher angle
                        float edge = a[s + e];
                        if (!Open(s + (e == 0 ? -1 : 1), i))
                        {
                            Vector3 into = new Vector3(-Mathf.Sin(edge), Mathf.Cos(edge), 0f) * (e == 0 ? 1f : -1f);
                            m.Flat(Around(z[i], Body - PortBevel, edge, 0f), Around(z[i + 1], Body - PortBevel, edge, 0f),
                                   Around(z[i + 1], Chamber, edge, 0f), Around(z[i], Chamber, edge, 0f), into);
                        }
                        // the edge toward the rear and the muzzle
                        if (!Open(s, i + (e == 0 ? -1 : 1)))
                        {
                            float at = z[i + e];
                            Vector3 into = e == 0 ? Vector3.forward : Vector3.back;
                            m.Flat(Around(at, Body - PortBevel, a[s], 0f), Around(at, Body - PortBevel, a[s + 1], 0f),
                                   Around(at, Chamber, a[s + 1], 0f), Around(at, Chamber, a[s], 0f), into);
                        }
                    }
                }
        }
    }
}
#endif
