using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>Parts made of the basic shapes: bolts, flanges, welds, hinges, frames, boards, louvres, gratings, cables, chipped edges.</summary>
    public static partial class DetailKit
    {
        // ------------------------------------------------------------------------------------------------ fasteners

        /// <summary>Hexagon head with washer. <paramref name="d"/> is the thread: 0.012 for M12, 0.016, 0.024. <paramref name="stud"/>: thread that
        /// stands out of a nut (anchor bolts). About 60 triangles near, 16 at the next level, then gone.</summary>
        public static void Bolt(DetailSink s, Vector3 at, Vector3 normal, float d, bool washer = true, float stud = 0f, float turn = 0.3f)
        {
            float head = d * 0.65f, r = d * 0.92f, w = washer ? d * 0.16f : 0f;
            Quaternion q = Along(normal);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (head < e * 2f) continue;
                bool near = d * 0.1f >= e * 0.7f;
                if (washer && near) Ring(8, d * 1.1f, 0f, w, 0f);
                float cut = near ? d * 0.09f : 0f;
                Ring(6, r, near ? w : 0f, w + head, cut);
                if (stud > e * 2f) Ring(near ? 8 : 6, d * 0.5f, w + head, w + head + stud, 0f);

                void Ring(int n, float rad, float y0, float y1, float c)
                {
                    Vector3 P(int k, float rr, float y) { float a = turn + k * Mathf.PI * 2f / n; return at + q * new Vector3(rr * Mathf.Cos(a), y, rr * Mathf.Sin(a)); }
                    Vector3 up = q * Vector3.up;
                    int Top(int k) { Vector3 p = P(k, rad - c, y1); return s.V(p, up, new Vector2(Vector3.Dot(p - at, q * Vector3.right), Vector3.Dot(p - at, q * Vector3.forward))); }
                    for (int k = 0; k < n; k++)
                    {
                        float m = turn + (k + 0.5f) * Mathf.PI * 2f / n, len = 2f * rad * Mathf.Sin(Mathf.PI / n);
                        Vector3 nn = q * new Vector3(Mathf.Cos(m), 0f, Mathf.Sin(m));
                        int a = s.V(P(k, rad, y0), nn, new Vector2(k * len, y0)), b = s.V(P(k + 1, rad, y0), nn, new Vector2((k + 1) * len, y0));
                        int g = s.V(P(k + 1, rad, y1 - c), nn, new Vector2((k + 1) * len, y1 - c)), f = s.V(P(k, rad, y1 - c), nn, new Vector2(k * len, y1 - c));
                        s.Q(a, b, g, f);
                        if (c > 0f) s.Q(f, g, Top((k + 1) % n), Top(k));
                    }
                    int lo = 0, hi = n - 1;
                    while (hi - lo >= 2) { s.T(Top(lo), Top(lo + 1), Top(hi)); lo++; if (hi - lo < 2) break; s.T(Top(lo), Top(hi - 1), Top(hi)); hi--; }
                }
            }
        }

        /// <summary>Round rivet or screw head.</summary>
        public static void Rivet(DetailSink s, Vector3 at, Vector3 normal, float d)
            => Lathe(s, at, normal, new[] { new Vector2(d * 0.5f, 0f), new Vector2(d * 0.42f, d * 0.18f), new Vector2(d * 0.2f, d * 0.3f), new Vector2(0f, d * 0.33f) }, 8);

        /// <summary>Disc on a tube with a ring of bolts; its back lies on <paramref name="at"/>, it faces <paramref name="axis"/>.</summary>
        public static void Flange(DetailSink s, Vector3 at, Vector3 axis, float radius, float thick, int bolts, float boltSize, float inner = 0f)
        {
            Vector3 d = Dir(axis), x = Across(d), y = Vector3.Cross(d, x);
            if (inner > 0f) Lathe(s, at, d, new[] { new Vector2(radius, 0f), new Vector2(radius, thick), new Vector2(inner, thick) });
            else Drum(s, at, d, radius, thick, thick * 0.12f, 24, false);
            float r = Mathf.Max((radius + inner) * 0.5f, radius - boltSize * 1.7f);
            for (int i = 0; i < bolts; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / bolts;
                Bolt(s, at + d * thick + (x * Mathf.Cos(a) + y * Mathf.Sin(a)) * r, d, boltSize, false, 0f, a);
            }
        }

        /// <summary>Foot plate with four anchor bolts, flat on <paramref name="at"/>, facing <paramref name="normal"/>; size x and z of the plate.</summary>
        public static void FootPlate(DetailSink s, Vector3 at, Vector3 normal, Vector3 along, Vector2 size, float thick, float bolt, float stud = 0.02f)
        {
            Vector3 n = Dir(normal), x = Dir(along - n * Vector3.Dot(along, n)), z = Vector3.Cross(x, n);
            Box(s, at + n * (thick * 0.5f), new Vector3(size.x, thick, size.y), Quaternion.LookRotation(z, n), Mathf.Min(0.002f, thick * 0.2f), Faces.Bottom);
            float a = size.x * 0.5f - bolt * 2f, b = size.y * 0.5f - bolt * 2f;
            for (int i = 0; i < 4; i++) Bolt(s, at + n * thick + x * ((i & 1) * 2 - 1) * a + z * ((i >> 1) * 2 - 1) * b, n, bolt, true, stud, i * 0.7f);
        }

        /// <summary>Weld bead from a to b, half round, with the ripples of the pool. Near level only.</summary>
        public static void Weld(DetailSink s, Vector3 a, Vector3 b, Vector3 normal, float width, int seed)
        {
            Vector3 d = Dir(b - a), n = Dir(normal), x = Vector3.Cross(n, d);
            float len = (b - a).magnitude, h = width * 0.5f;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || h < s.Error(l)) continue;
                var r = new DetailRng(seed);
                int k = Mathf.Clamp(Mathf.CeilToInt(len / (width * 2.4f)), 1, 60);
                int p0 = 0, p1 = 0, p2 = 0;
                for (int i = 0; i <= k; i++)
                {
                    float w = i == 0 || i == k ? 0.35f : r.Range(0.75f, 1.15f), side = r.Range(-0.12f, 0.12f) * width;
                    Vector3 c = a + d * (len * i / k) + x * side;
                    float v = len * i / k;
                    int q0 = s.V(c - x * (h * w), n * 0.35f - x, new Vector2(-h, v)), q1 = s.V(c + n * (h * w), n, new Vector2(0f, v)), q2 = s.V(c + x * (h * w), n * 0.35f + x, new Vector2(h, v));
                    if (i > 0) { s.Q(p0, q0, q1, p1); s.Q(p1, q1, q2, p2); }
                    p0 = q0; p1 = q1; p2 = q2;
                }
            }
        }

        /// <summary>Hinge: three knuckles on a pin along <paramref name="axis"/>, and two leaves that lie flat with <paramref name="outward"/> as normal.</summary>
        public static void Hinge(DetailSink s, Vector3 at, Vector3 axis, Vector3 outward, float length, float d, float leaf = 0.04f)
        {
            Vector3 a = Dir(axis), o = Dir(outward - a * Vector3.Dot(outward, a)), x = Vector3.Cross(a, o);
            float gap = Mathf.Min(0.0015f, length * 0.02f), k = (length - gap * 2f) / 3f;
            for (int i = 0; i < 3; i++) Drum(s, at + a * (-length * 0.5f + i * (k + gap)), a, d * 0.5f, k, 0f, 12);
            Drum(s, at - a * (length * 0.5f + d * 0.25f), a, d * 0.28f, length + d * 0.5f, 0f, 8);
            if (leaf <= 0f) return;
            Quaternion q = Quaternion.LookRotation(o, a);
            for (int i = -1; i <= 1; i += 2)
                Box(s, at - o * (d * 0.35f) + x * (i * (leaf * 0.5f + d * 0.3f)), new Vector3(leaf, length, d * 0.2f), q, 0f, Faces.Back);
        }

        // ------------------------------------------------------------------------------------------------ frames, boards, louvres

        /// <summary>Frame round an opening: x and y of <paramref name="q"/> span the opening, <paramref name="foot"/> is the middle of its lower edge.
        /// The section lies inside the opening (x of the section points into it, y along z of q). Without sill it stands open at the foot.</summary>
        public static void Frame(DetailSink s, Vector3 foot, float width, float height, Quaternion q, DetailSection section, bool sill)
        {
            float half = 0f, tall = 0f;
            foreach (var p in section.Outline) { half = Mathf.Max(half, Mathf.Abs(p.x)); tall = Mathf.Max(tall, Mathf.Abs(p.y)); }
            float x = width * 0.5f - half, y0 = sill ? half : 0f, y1 = height - half;
            // way round so that "right" points into the opening
            var path = new[] { foot + q * new Vector3(x, y0, 0f), foot + q * new Vector3(x, y1, 0f), foot + q * new Vector3(-x, y1, 0f), foot + q * new Vector3(-x, y0, 0f) };
            Vector3 d = Dir(path[1] - path[0]), up = q * Vector3.forward;
            if (Vector3.Dot(Vector3.Cross(up, d), q * Vector3.left) < 0f) Array.Reverse(path);
            Sweep(s, section, path, up, sill);
        }
        /// <summary>The same with a plain bar of width by depth.</summary>
        public static void Frame(DetailSink s, Vector3 foot, float width, float height, Quaternion q, float bar, float depth, bool sill, float cut = 0.003f)
            => Frame(s, foot, width, height, q, cut > 0f ? DetailSection.Bar(bar, depth, cut) : DetailSection.Box(bar, depth), sill);

        /// <summary>Sawn board from a to b with uneven ends; <paramref name="face"/> is the normal of its wide side. <paramref name="rough"/>: how far
        /// the ends go in and out; 0.005 sawn, 0.03 and more broken.</summary>
        public static void Board(DetailSink s, Vector3 a, Vector3 b, float width, float thick, Vector3 face, int seed, float rough = 0.006f, float bevel = 0.002f)
        {
            var r = new DetailRng(seed);
            Vector3 d = Dir(b - a), n = Dir(face - d * Vector3.Dot(face, d));
            float len = (b - a).magnitude * 0.5f, w = width * 0.5f * r.Range(0.985f, 1f);
            var o = new List<Vector2>(12);
            int k = rough > 0.015f ? 5 : 3;
            float slant = r.Bell() * rough * 0.7f;
            for (int i = 0; i <= k; i++) { float t = i / (float)k; o.Add(new Vector2(Mathf.Lerp(-w, w, t), -len + rough * r.Next() * (rough > 0.015f ? 1f : 0.5f) + slant * (t - 0.5f) + Mathf.Abs(slant) * 0.5f)); }
            slant = r.Bell() * rough * 0.7f;
            for (int i = 0; i <= k; i++) { float t = i / (float)k; o.Add(new Vector2(Mathf.Lerp(w, -w, t), len - rough * r.Next() * (rough > 0.015f ? 1f : 0.5f) + slant * (t - 0.5f) - Mathf.Abs(slant) * 0.5f)); }
            Grain(s, seed, len, w, thick, true);
            Slab(s, o, thick, (a + b) * 0.5f, Quaternion.LookRotation(n, d), bevel);
        }

        // rows of the plank picture: clean stretch between two joints
        private static readonly float[] s_plank = { 0.285f, 0.755f, 0.405f, 0.99f, 0.325f, 0.745f, 0.39f, 0.875f, 0.37f, 0.945f, 0.17f, 0.58f, 0.37f, 0.895f, 0.44f, 0.895f };

        /// <summary>Lays one plank of the wood picture over a piece that is 2 x halfLength long and 2 x halfWidth wide round its middle, so no
        /// joint of the picture runs across a board. For DetailMat.Wood and for hosts with M_LR2_RS_CrateBoards (green paint, four rows);
        /// other materials are left alone. <paramref name="alongY"/>: the length runs along y of the texture coordinates (Slab, Board; for a
        /// Box see its faces), else along x.</summary>
        public static void Grain(DetailSink s, int seed, float halfLength, float halfWidth, float thick, bool alongY)
        {
            bool crate = s.MatNow == DetailMat.Host && s.Host != null && s.Host.Materials.Length > 0 && s.Host.Materials[0].EndsWith("CrateBoards", StringComparison.Ordinal);
            if (!crate && s.MatNow != DetailMat.Wood) return;
            var r = new DetailRng(seed, 91);
            int row = r.Int(0, crate ? 4 : 8);
            float rows = crate ? 4f : 8f, v0 = 1f - (row + 0.9f) / rows, v1 = 1f - (row + 0.1f) / rows, u0 = crate ? r.Range(0f, 1f) : s_plank[row * 2], u1 = crate ? u0 + Mathf.Min(1f, halfLength * 2f) : s_plank[row * 2 + 1];
            float l = halfLength + thick, w = halfWidth + thick;
            if (r.Chance(0.5f)) { float t = u0; u0 = u1; u1 = t; }
            s.Uv(new Vector2((u1 - u0) / (2f * l), (v1 - v0) / (2f * w)), new Vector2((u0 + u1) * 0.5f, (v0 + v1) * 0.5f), alongY);
        }

        /// <summary>Louvre or grille: frame with sloping blades and a dark back. x and y of <paramref name="q"/> span it, it stands out to +z from
        /// <paramref name="c"/>. The back uses <paramref name="back"/>.</summary>
        public static void Louvre(DetailSink s, Vector3 c, Vector2 size, Quaternion q, float depth, int blades, float bar = 0.025f, DetailMat back = DetailMat.DarkMetal)
        {
            var front = s.MatNow;
            Vector3 z = q * Vector3.forward;
            Frame(s, c + z * (depth * 0.5f) - q * new Vector3(0f, size.y * 0.5f, 0f), size.x, size.y, q, DetailSection.Bar(bar, depth, 0.002f), true);
            float h = size.y - bar * 2f, w = size.x - bar * 2f, step = h / blades;
            s.Mat(back);
            Box(s, c + z * 0.001f, new Vector3(w, h, 0.002f), q, 0f, Faces.All & ~Faces.Front);
            s.Mat(front);
            Quaternion tilt = q * Quaternion.AngleAxis(40f, Vector3.right);
            for (int i = 0; i < blades; i++)
                Box(s, c + z * (depth * 0.5f) + q * new Vector3(0f, -h * 0.5f + step * (i + 0.5f), 0f), new Vector3(w, Mathf.Min(step * 1.15f, depth * 1.2f), 0.002f), tilt, 0f, Faces.Ends);
        }

        /// <summary>Steel grating, <paramref name="top"/> is the middle of its upper face, size x by z of <paramref name="q"/>, the bearing bars along z.
        /// Near: real bars over a dark plate, so nothing solid looks open. Further off: a flat board in <paramref name="flat"/>, the look of
        /// the old grating. Without plate (<paramref name="open"/>) only where feet and rounds really go through.</summary>
        public static void Grating(DetailSink s, Vector3 top, Vector2 size, Quaternion q, float deep = 0.03f, float pitch = 0.034f, float bar = 0.005f, DetailMat flat = DetailMat.Host, bool open = false)
        {
            var metal = s.MatNow;
            Vector3 y = q * Vector3.up;
            int n = Mathf.Max(1, Mathf.RoundToInt((size.x - bar) / pitch)), m = Mathf.Max(1, Mathf.RoundToInt(size.y / 0.1f));
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                bool near = bar >= s.Error(l) * 1.15f;
                if (!near) { s.Mat(flat); One(s, l, top - y * (deep * 0.5f), new Vector3(size.x, deep, size.y), q, Faces.None); s.Mat(metal); continue; }
                float px = (size.x - bar) / n, pz = size.y / m;
                for (int i = 0; i <= n; i++)
                    One(s, l, top + q * new Vector3(-size.x * 0.5f + bar * 0.5f + i * px, -deep * 0.5f, 0f), new Vector3(bar, deep, size.y), q, i == 0 || i == n ? Faces.None : open ? Faces.Back | Faces.Front : Faces.Bottom | Faces.Back | Faces.Front);
                // cross bars, twisted square rod: only their top shows
                for (int i = 0; i < m; i++)
                    One(s, l, top + q * new Vector3(0f, -0.004f, -size.y * 0.5f + (i + 0.5f) * pz), new Vector3(size.x - bar * 2f, 0.006f, 0.006f), q, open ? Faces.Ends : Faces.Ends | Faces.Bottom);
                for (int i = -1; i <= 1; i += 2)
                    One(s, l, top + q * new Vector3(0f, -deep * 0.5f, i * (size.y * 0.5f - bar * 0.5f)), new Vector3(size.x, deep, bar), q, Faces.None);
                if (open) continue;
                One(s, l, top - y * (deep - 0.001f), new Vector3(size.x - bar, 0.002f, size.y - bar), q, Faces.Ends | Faces.Back | Faces.Front);
            }
        }

        /// <summary>A plain box at one level only, for shapes that choose their levels themselves.</summary>
        public static void One(DetailSink s, int level, Vector3 c, Vector3 size, Quaternion q, Faces skip = Faces.None)
        {
            if (!s.Level(level)) return;
            Vector3 h = size * 0.5f;
            for (int a = 0; a < 3; a++)
                for (int sa = 0; sa < 2; sa++)
                {
                    if (Skips(skip, a, sa)) continue;
                    Vector3 n = Vector3.zero; n[a] = sa * 2 - 1;
                    int o = (a + 1) % 3, w = (a + 2) % 3, i0 = 0, i1 = 0, i2 = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 p = Vector3.zero;
                        p[a] = n[a] * h[a]; p[o] = (k == 1 || k == 2 ? 1f : -1f) * h[o]; p[w] = (k >= 2 ? 1f : -1f) * h[w];
                        int i = s.V(c + q * p, q * n, a == 0 ? new Vector2(p.z, p.y) : a == 1 ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y));
                        if (k == 0) i0 = i; else if (k == 1) i1 = i; else if (k == 2) i2 = i; else s.Q(i0, i1, i2, i);
                    }
                }
        }

        // ------------------------------------------------------------------------------------------------ cables

        /// <summary>Cable that hangs from a to b, <paramref name="sag"/> metres down in the middle.</summary>
        public static void Cable(DetailSink s, Vector3 a, Vector3 b, float sag, float radius, int parts = 12)
        {
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (radius * 2f < e * 0.9f) continue;
                // the arc is off by sag / parts squared
                int k = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(Mathf.Abs(sag) / Mathf.Max(1e-5f, e * 0.7f))), 1, parts);
                var p = new Vector3[k + 1];
                for (int i = 0; i <= k; i++) { float t = i / (float)k; p[i] = Vector3.Lerp(a, b, t) + Vector3.down * (4f * sag * t * (1f - t)); }
                TubeAt(s, l, p, radius, 8);
            }
        }
        private static void TubeAt(DetailSink s, int level, Vector3[] p, float radius, int sides)
        {
            int n = Sides(radius, s.Error(level), sides);
            Vector3 x = Across(Dir(p[1] - p[0])), before = Dir(p[1] - p[0]);
            int[] last = null;
            float at = 0f;
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 d = Dir(p[Mathf.Min(i + 1, p.Length - 1)] - p[Mathf.Max(0, i - 1)]);
                x = Quaternion.FromToRotation(before, d) * x; x = Dir(x - d * Vector3.Dot(x, d)); before = d;
                Vector3 y = Vector3.Cross(d, x);
                var ring = new int[n + 1];
                if (i > 0) at += (p[i] - p[i - 1]).magnitude;
                for (int k = 0; k <= n; k++) { float w = (k % n) * Mathf.PI * 2f / n; Vector3 o = x * Mathf.Cos(w) + y * Mathf.Sin(w); ring[k] = s.V(p[i] + o * radius, o, new Vector2(k * Mathf.PI * 2f * radius / n, at)); }
                if (last != null) for (int k = 0; k < n; k++) s.Q(last[k], last[k + 1], ring[k + 1], ring[k]);
                if (i == 0 || i == p.Length - 1)
                {
                    var off = new Vector3[n + 1];
                    for (int k = 0; k <= n; k++) { float w = (k % n) * Mathf.PI * 2f / n; off[k] = (x * Mathf.Cos(w) + y * Mathf.Sin(w)) * radius; }
                    Disc(s, p[i], off, n, i == 0 ? -d : d);
                }
                last = ring;
            }
        }

        // ------------------------------------------------------------------------------------------------ chipped edges

        /// <summary>Box of concrete or stone with chips along its edges, up to <paramref name="chip"/> deep. The faces stay flat and closed. About 300
        /// triangles near, 12 when the chips are under a pixel. <paramref name="step"/>: mean distance of the points along an edge.</summary>
        public static void ChippedBox(DetailSink s, Vector3 c, Vector3 size, Quaternion q, float chip, int seed, Faces skip = Faces.None, float step = 0.12f)
        {
            Vector3 h = size * 0.5f;
            chip = Mathf.Min(chip, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.6f);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) < e * 3f) continue;
                if (chip * 0.6f < e * 0.7f) { One(s, l, c, size, q, skip); continue; }
                for (int a = 0; a < 3; a++)
                    for (int sa = 0; sa < 2; sa++)
                    {
                        if (Skips(skip, a, sa)) continue;
                        int o = (a + 1) % 3, w = (a + 2) % 3;
                        Vector3 n = Vector3.zero; n[a] = sa * 2 - 1;
                        float I(int ax, int side) => Skips(skip, ax, side) ? 0f : chip;
                        Vector3 C(int so, int sw) { Vector3 p = Vector3.zero; p[a] = n[a] * h[a]; p[o] = so == 0 ? -h[o] + I(o, 0) : h[o] - I(o, 1); p[w] = sw == 0 ? -h[w] + I(w, 0) : h[w] - I(w, 1); return p; }
                        int F(Vector3 p, Vector3 nn) => s.V(c + q * p, q * nn, a == 0 ? new Vector2(p.z, p.y) : a == 1 ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y));
                        int f0 = F(C(0, 0), n), f1 = F(C(1, 0), n), f2 = F(C(1, 1), n), f3 = F(C(0, 1), n);
                        s.Q(f0, f1, f2, f3);
                        for (int k = 0; k < 4; k++)
                        {
                            // the edge from corner k to the next one, shared with side "to"
                            int so1 = k == 0 || k == 1 ? 1 : 0, sw1 = k == 1 || k == 2 ? 1 : 0;
                            int ax = k == 0 || k == 2 ? w : o, side = k == 0 || k == 3 ? 0 : 1, run = ax == w ? o : w;
                            if (Skips(skip, ax, side)) continue;
                            var crest = Crest(h, a, sa, ax, side, run, chip, seed, step, skip, e);
                            // the crest runs from low to high along "run"; here maybe the other way round
                            bool up = (run == o ? so1 : sw1) == 1;
                            int m = crest.Count;
                            Vector3 away = n; away[ax] = side * 2 - 1;
                            Vector3 P(int i) => crest[up ? i : m - 1 - i];
                            // the line on the face: a hair further in and lower than the face reaches, so no gap can show between them
                            Vector3 In(int i)
                            {
                                Vector3 p = P(i);
                                float lo = -h[run] + (Skips(skip, run, 0) ? 0f : chip + 0.002f), hi = h[run] - (Skips(skip, run, 1) ? 0f : chip + 0.002f);
                                p[run] = i == 0 ? (up ? lo : hi) : i == m - 1 ? (up ? hi : lo) : Mathf.Clamp(p[run], lo, hi);
                                p[ax] = (side * 2 - 1) * (h[ax] - chip - 0.002f); p[a] = n[a] * (h[a] - 0.0004f);
                                return p;
                            }
                            void Facet(Vector3 x, Vector3 y, Vector3 z)
                            {
                                Vector3 g = Vector3.Cross(y - x, z - x);
                                if (g.sqrMagnitude < 1e-16f) return;
                                g = Dir(g);
                                if (Vector3.Dot(g, away) < 0f) g = -g;
                                if (Vector3.Dot(g, n) > 0.998f) g = n;      // not chipped here: one plane with the face
                                s.T(F(x, g), F(y, g), F(z, g));
                            }
                            for (int i = 0; i + 1 < m; i++)
                            {
                                Vector3 x = In(i), y = In(i + 1), c0 = P(i), c1 = P(i + 1);
                                // the shorter diagonal
                                if ((c1 - x).sqrMagnitude < (c0 - y).sqrMagnitude) { Facet(x, y, c1); Facet(x, c1, c0); } else { Facet(x, y, c0); Facet(y, c1, c0); }
                            }
                        }
                    }
            }
        }

        /// <summary>The broken line of one edge of a box, the same whichever of its two sides asks.</summary>
        private static List<Vector3> Crest(Vector3 h, int a, int sa, int b, int sb, int run, float chip, int seed, float step, Faces skip, float e)
        {
            int lo = Mathf.Min(a, b), slo = lo == a ? sa : sb, hi = Mathf.Max(a, b), shi = hi == a ? sa : sb;
            var r = new DetailRng(seed, lo * 100 + slo * 10 + hi * 1000 + shi);
            int k = Mathf.Clamp(Mathf.RoundToInt(h[run] * 2f / step), 2, 24);
            var line = new List<Vector3>(k + 1);
            float deep = 0f;
            for (int i = 0; i <= k; i++)
            {
                Vector3 p = Vector3.zero;
                p[lo] = (slo * 2 - 1) * h[lo]; p[hi] = (shi * 2 - 1) * h[hi];
                float t = i / (float)k;
                if (i > 0 && i < k) t += r.Range(-0.3f, 0.3f) / k;
                p[run] = Mathf.Lerp(-h[run], h[run], t);
                if (i == 0 || i == k)
                {
                    // corners: a little off, the same for all three edges
                    int sr = i == 0 ? 0 : 1;
                    if (!Skips(skip, run, sr))
                    {
                        int bits = (slo << lo) + (shi << hi) + (sr << run);
                        float cut = chip * (0.15f + 0.5f * new DetailRng(seed, 7000 + bits).Next()) * 0.5f;
                        p[0] -= Mathf.Sign(p[0]) * cut; p[1] -= Mathf.Sign(p[1]) * cut; p[2] -= Mathf.Sign(p[2]) * cut;
                    }
                }
                else
                {
                    deep = r.Chance(0.42f) ? r.Range(0.35f, 1f) : r.Range(0f, 0.12f);
                    float cut = chip * deep * 0.75f, tilt = r.Range(0.6f, 1.3f);
                    p[lo] -= Mathf.Sign(p[lo]) * Mathf.Min(chip * 0.95f, cut * tilt); p[hi] -= Mathf.Sign(p[hi]) * Mathf.Min(chip * 0.95f, cut * (1.9f - tilt));
                }
                line.Add(p);
            }
            // points that make less than half a pixel go
            float keep = e * 0.5f;
            for (int i = line.Count - 2; i > 0; i--)
            {
                Vector3 x = line[i - 1], y = line[i + 1], g = y - x;
                float t = Mathf.Clamp01(Vector3.Dot(line[i] - x, g) / Mathf.Max(1e-9f, g.sqrMagnitude));
                if (line.Count > 3 && (line[i] - (x + g * t)).magnitude < keep) line.RemoveAt(i);
            }
            return line;
        }

        // ------------------------------------------------------------------------------------------------ outlines

        /// <summary>The outline without the points that make less than <paramref name="error"/> of difference (Douglas and Peucker).</summary>
        public static Vector2[] Simplify(Vector2[] p, float error, bool closed)
        {
            int n = p.Length;
            if (n <= (closed ? 3 : 2)) return p;
            var keep = new bool[n];
            if (closed)
            {
                // start from the two points that are farthest from each other as seen from the first one
                int far = 0; float best = -1f;
                for (int i = 1; i < n; i++) { float d = (p[i] - p[0]).sqrMagnitude; if (d > best) { best = d; far = i; } }
                int a = far; best = -1f; int b = 0;
                for (int i = 0; i < n; i++) { float d = (p[i] - p[a]).sqrMagnitude; if (d > best) { best = d; b = i; } }
                int lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
                keep[lo] = keep[hi] = true;
                Split(p, lo, hi, error, keep, n); Split(p, hi, lo + n, error, keep, n);
                int c = 0; foreach (bool k in keep) if (k) c++;
                if (c < 3)
                {
                    int third = 0; best = -1f;
                    Vector2 g = p[hi] - p[lo];
                    for (int i = 0; i < n; i++) { float d = Mathf.Abs((p[i].x - p[lo].x) * g.y - (p[i].y - p[lo].y) * g.x); if (d > best) { best = d; third = i; } }
                    keep[third] = true;
                }
            }
            else { keep[0] = keep[n - 1] = true; Split(p, 0, n - 1, error, keep, n); }
            var l = new List<Vector2>(n);
            for (int i = 0; i < n; i++) if (keep[i]) l.Add(p[i]);
            return l.Count == n ? p : l.ToArray();
        }
        private static void Split(Vector2[] p, int a, int b, float error, bool[] keep, int n)
        {
            if (b - a < 2) return;
            Vector2 x = p[a % n], g = p[b % n] - x;
            float len = g.magnitude, best = -1f; int at = -1;
            for (int i = a + 1; i < b; i++)
            {
                Vector2 o = p[i % n] - x;
                float t = len > 1e-9f ? Mathf.Clamp01(Vector2.Dot(o, g) / (len * len)) : 0f, d = (o - g * t).magnitude;
                if (d > best) { best = d; at = i; }
            }
            if (best <= error) return;
            keep[at % n] = true;
            Split(p, a, at, error, keep, n); Split(p, at, b, error, keep, n);
        }

        /// <summary>The outline (counter-clockwise) moved in by <paramref name="d"/>.</summary>
        public static Vector2[] Inset(Vector2[] p, float d)
        {
            int n = p.Length;
            var o = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 a = p[i] - p[(i + n - 1) % n], b = p[(i + 1) % n] - p[i];
                a = a / Mathf.Max(1e-9f, a.magnitude); b = b / Mathf.Max(1e-9f, b.magnitude);
                Vector2 na = new Vector2(-a.y, a.x), nb = new Vector2(-b.y, b.x), m = na + nb;
                float k = 1f + Vector2.Dot(na, nb);
                o[i] = p[i] + m * (d / Mathf.Max(0.35f, k));
            }
            return o;
        }

        /// <summary>Triangles of a simple outline (counter-clockwise), three indices each; the fattest ear first.</summary>
        public static List<int> Triangulate(Vector2[] p)
        {
            var t = new List<int>((p.Length - 2) * 3);
            var left = new List<int>(p.Length);
            for (int i = 0; i < p.Length; i++) left.Add(i);
            float Area(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
            while (left.Count > 3)
            {
                int best = -1; float score = -1e9f;
                for (int i = 0; i < left.Count; i++)
                {
                    int n = left.Count, ia = left[(i + n - 1) % n], ib = left[i], ic = left[(i + 1) % n];
                    Vector2 a = p[ia], b = p[ib], c = p[ic];
                    float ar = Area(a, b, c);
                    if (ar <= 1e-12f) { if (Mathf.Abs(ar) <= 1e-12f && score < -1f) { score = -1f; best = i; } continue; }
                    bool free = true;
                    foreach (int k in left)
                    {
                        if (k == ia || k == ib || k == ic) continue;
                        if (Area(a, b, p[k]) >= 0f && Area(b, c, p[k]) >= 0f && Area(c, a, p[k]) >= 0f) { free = false; break; }
                    }
                    if (!free) continue;
                    float longest = Mathf.Max((b - a).sqrMagnitude, Mathf.Max((c - b).sqrMagnitude, (a - c).sqrMagnitude)), q = ar / longest;
                    if (q > score) { score = q; best = i; }
                }
                if (best < 0) best = 0;     // crossed outline: go on anyway
                int m = left.Count;
                t.Add(left[(best + m - 1) % m]); t.Add(left[best]); t.Add(left[(best + 1) % m]);
                left.RemoveAt(best);
            }
            t.Add(left[0]); t.Add(left[1]); t.Add(left[2]);
            return t;
        }
    }
}
