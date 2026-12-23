using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// What the ground is made of: coping, form joints, spouts and rungs of the trench, its drain, kerb stones of the
    /// sidewalks, gullies, manholes, joints between slabs, the edge of the dock with its bumpers, and rubble that is worth a look.
    /// What lies where people walk is at most 1 cm high, as it has no collider.
    /// </summary>
    internal sealed partial class DetailGround : DetailFamily
    {
        public override string Id => "ground";
        public override int Budget => 56000;

        private static bool Is(DetailHost h, string name) => h.Name.StartsWith(name, StringComparison.Ordinal);
        private static bool IsOpenGround(DetailHost h) => h.Kind == HostKind.Ground && h.Size.x > 15f && h.Size.z > 10f && h.Size.y >= 0.4f && h.Path.Contains("/Ground/") && !Is(h, "TrenchFloor");

        public override bool Takes(DetailHost h, DetailMap map)
        {
            if (h.Kind == HostKind.Trench || IsOpenGround(h)) return true;
            if (h.Kind == HostKind.Ground) return Is(h, "TrenchFloor") || Is(h, "Sidewalk") || Is(h, "Platform") && h.Path.Contains("Dock") || Is(h, "Curb") && h.Path.Contains("Quay");
            if (Is(h, "Bumper") && h.Path.Contains("Dock")) return true;
            return Is(h, "RubbleChunk") && Seen(h, map);
        }
        public override bool Replaces(DetailHost h) => Is(h, "Bumper") || Is(h, "RubbleChunk") && RubbleVariant(h) >= 0;

        public override void Draw(DetailHost h, DetailMap map, DetailSink s)
        {
            if (h.Kind == HostKind.Trench) Trench(h, map, s);
            else if (Is(h, "TrenchFloor")) Channel(h, s);
            else if (Is(h, "Sidewalk")) Sidewalk(h, map, s);
            else if (Is(h, "Platform")) Dock(h, map, s);
            else if (Is(h, "Bumper")) Bumper(h, map, s);
            else if (Is(h, "RubbleChunk")) { int v = RubbleVariant(h); if (v >= 0) Chunk(h, v, s); else Rubble(h, s); }
            else if (Is(h, "Curb")) Curb(h, s);
            else Open(h, map, s);
        }

        // ------------------------------------------------------------------------------------------------ trench

        private static void Trench(DetailHost h, DetailMap map, DetailSink s)
        {
            float len = h.Length, high = h.Height, face = h.Thick * 0.5f;
            var m = h.WallSpace;
            // the side that is not in the ground
            float side = 1f;
            foreach (var o in map.Near(h.World(m.MultiplyPoint3x4(new Vector3(len * 0.5f, high * 0.8f, face + 0.4f))), 0.01f)) if (o.Kind == HostKind.Ground) side = -1f;
            s.At = side > 0f ? m : m * DetailSink.Matrix(new Vector3(len, 0f, 0f), Vector3.left, Vector3.up, Vector3.back);
            // from here on x runs so that +z looks into the trench; rects of Fix are in the metres of the wall
            void Hold(float x0, float y0, float x1, float y1) { x0 = Mathf.Max(0f, x0); x1 = Mathf.Min(len, x1); s.Fix(side > 0f ? Rect.MinMaxRect(x0, y0, x1, y1) : Rect.MinMaxRect(len - x1, y0, len - x0, y1)); }
            var r = new DetailRng(h.Seed);

            // coping stones: 45 mm over the face, 8 mm over the floor behind; the overhang casts its own dark line
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 1.35f));
            float w = len / n;
            int broken = (h.Seed & 2) != 0 ? new DetailRng(h.Seed, 5).Int(0, n) : -1;
            for (int i = 0; i < n; i++)
            {
                float x = (i + 0.5f) * w, y1 = high + r.Range(0.006f, 0.0105f), y0 = high - 0.105f;
                s.Begin(DetailMat.Concrete);
                Hold(x - w * 0.5f, high - 0.3f, x + w * 0.5f, high);
                float shift = r.Range(-0.003f, 0.003f);
                var middle = new Vector3(x, (y0 + y1) * 0.5f, shift);
                var size = new Vector3(w - 0.009f, y1 - y0, face * 2f + 0.09f);
                float worn = i != broken ? r.Range(0.0065f, 0.0085f) : 0f;
                if (i != broken)
                    // its arrises worn to a narrow chamfer
                    DetailKit.Box(s, middle, size, worn, DetailKit.Faces.Back | DetailKit.Faces.Bottom);
                else
                {
                    DetailKit.ChippedBox(s, middle, size, Quaternion.identity, 0.022f, h.Seed + i * 31, DetailKit.Faces.Back | DetailKit.Faces.Bottom, 0.34f);
                    // a plain core deeper in than any chip, so that a pinhole between two chips shows concrete
                    for (int l = 0; l < 2; l++) DetailKit.One(s, l, middle, size - Vector3.one * 0.05f, Quaternion.identity);
                }
                // the bottom and the back are flat: closed where they can be seen, their corners cut as the chamfers cut them
                float a = x - size.x * 0.5f, b = x + size.x * 0.5f, back = shift - size.z * 0.5f, front = shift + size.z * 0.5f;
                for (int l = 0; l < 3; l++)
                    if (s.Level(l))
                    {
                        float c = l == 0 ? worn : 0f;
                        var under = new[] { new Vector3(a, y0, back), new Vector3(b, y0, back), new Vector3(b, y0, front - c), new Vector3(b - c, y0, front), new Vector3(a + c, y0, front), new Vector3(a, y0, front - c) };
                        var behind = new[] { new Vector3(a, y0, back), new Vector3(b, y0, back), new Vector3(b, y1 - c, back), new Vector3(b - c, y1, back), new Vector3(a + c, y1, back), new Vector3(a, y1 - c, back) };
                        for (int k = 1; k < 5; k++)
                        {
                            if (c <= 0f && (k == 2 || k == 4)) continue;
                            s.Tri(under[0], under[k], under[k + 1], Vector3.down);
                            s.Tri(behind[0], behind[k], behind[k + 1], Vector3.back);
                        }
                    }
                s.End();
            }
            // the face, in bays of 1.5 m: haunch at the foot, ridge of the form boards, holes of the ties, joint each second bay
            int bays = Mathf.Max(1, Mathf.RoundToInt(len / 1.5f));
            float bay = len / bays;
            for (int i = 0; i < bays; i++)
            {
                float x0 = i * bay, x1 = x0 + bay;
                var q = new DetailRng(h.Seed, 40 + i);
                s.Begin(DetailMat.Concrete, false, 36f);
                Hold(x0, 0f, x1, 0.3f);
                Haunch(s, x0 + 0.006f, x1 - 0.006f, face, q.Chance(0.34f), DetailRng.Hash(h.Seed, 60 + i));
                s.End();
                s.Begin(DetailMat.Concrete, false, 40f);
                Hold(x0, 0.3f, x1, 1.2f);
                float ry = 0.74f + r.Range(-0.003f, 0.003f), rh = r.Range(0.012f, 0.016f), lean = r.Range(-0.1f, 0.1f);
                if (q.Chance(0.34f))
                    // the boards of one half were set a little higher
                    for (int k = 0; k < 2; k++) DetailKit.Box(s, new Vector3(x0 + bay * (0.25f + k * 0.5f), ry + k * 0.008f, face + 0.004f), new Vector3(bay * 0.5f - 0.014f, rh, 0.008f), 0.002f, DetailKit.Faces.Back);
                else DetailKit.Box(s, new Vector3((x0 + x1) * 0.5f, ry, face + 0.004f), new Vector3(bay - 0.03f, rh, 0.008f), Quaternion.AngleAxis(lean, Vector3.forward), 0.002f, DetailKit.Faces.Back);
                if (r.Chance(0.6f)) DetailKit.Box(s, new Vector3(x0 + bay * 0.5f, 1.07f, face + 0.0015f), new Vector3(0.008f, 0.62f, 0.006f), 0.001f, DetailKit.Faces.Back);
                s.End();
                s.Begin(DetailMat.DarkMetal, false, 25f);
                Hold(x0, 0.2f, x1, 1.3f);
                for (int k = 0; k < 4; k++) TieHole(s, new Vector3(x0 + bay * ((k & 1) == 0 ? 0.25f : 0.75f), k < 2 ? 0.36f : 1.12f, face), r.Next(), q.Chance(0.16f));
                s.End();
                if (i > 0 && (i & 1) == 0)
                {
                    s.Begin(DetailMat.DarkMetal, false, 40f);
                    Hold(x0 - 0.03f, 0.11f, x0 + 0.03f, high - 0.12f);
                    VJoint(s, x0, 0.11f, high - 0.118f, face);
                    s.End();
                }
            }
            if (len < 5f) return;
            // spouts that drain the ground behind, each with a lip under it
            for (float x = 2.2f; x < len - 1f; x += 4.1f)
            {
                var at = new Vector3(x, 0.27f, face);
                s.Begin(DetailMat.DarkMetal, false, 40f);
                Hold(x - 0.12f, 0.1f, x + 0.12f, 0.45f);
                DetailKit.Lathe(s, at, Vector3.forward, new[] { new Vector2(0.056f, 0f), new Vector2(0.056f, 0.048f), new Vector2(0.049f, 0.048f), new Vector2(0.049f, 0.002f) }, 16);
                DetailKit.Lathe(s, at + Vector3.forward * 0.001f, Vector3.forward, new[] { new Vector2(0.05f, 0f), new Vector2(0f, 0.001f) }, 12);
                s.End();
                s.Begin(DetailMat.Concrete, false, 14f);
                Hold(x - 0.12f, 0.1f, x + 0.12f, 0.45f);
                var lip = new List<Vector2>(10);
                for (int k = 0; k <= 8; k++) { float t = k * Mathf.PI / 8f; lip.Add(new Vector2(Mathf.Cos(t) * 0.06f, Mathf.Sin(t) * 0.043f)); }
                DetailKit.Slab(s, lip, 0.022f, new Vector3(x, 0.2f, face), Quaternion.AngleAxis(90f, Vector3.right), 0f, false);
                s.End();
            }
            // step irons in one place
            float rung = r.Chance(0.5f) ? 1.05f : len - 1.05f;
            for (int k = 0; k < 4; k++)
            {
                float y = 0.28f + k * 0.3f, d = r.Range(-0.005f, 0.005f), z = face + 0.043f;
                // from 18 m a flat bar is enough
                s.Begin(DetailMat.DarkMetal, false, 36f);
                Hold(rung - 0.2f, y - 0.05f, rung + 0.2f, y + 0.05f);
                if (s.Level(2)) Front(s, rung - 0.165f, y - 0.013f, rung + 0.165f, y + 0.013f, face + 0.05f);
                s.End();
                s.Begin(DetailMat.DarkMetal, false, 14f);
                Hold(rung - 0.2f, y - 0.05f, rung + 0.2f, y + 0.05f);
                DetailKit.Tube(s, new[] { new Vector3(rung - 0.1525f, y, face - 0.01f), new Vector3(rung - 0.1525f, y + d, z), new Vector3(rung + 0.1525f, y - d, z), new Vector3(rung + 0.1525f, y, face - 0.01f) }, 0.0125f, 0.03f, false, 8);
                s.End();
                s.Begin(DetailMat.DarkMetal, false, 14f);
                Hold(rung - 0.2f, y - 0.05f, rung + 0.2f, y + 0.05f);
                for (int e = -1; e <= 1; e += 2) DetailKit.Box(s, new Vector3(rung + e * 0.12f, y - e * d * 0.8f + 0.004f, z), new Vector3(0.014f, 0.036f, 0.026f), 0f, DetailKit.Faces.Bottom);
                for (int t = -2; t <= 2; t++) DetailKit.One(s, 0, new Vector3(rung + t * 0.036f, y - d * t * 0.23f + 0.0135f, z), new Vector3(0.008f, 0.004f, 0.022f), Quaternion.identity, DetailKit.Faces.Bottom | DetailKit.Faces.Ends);
                s.Mat(DetailMat.Concrete);
                for (int e = -1; e <= 1; e += 2) DetailKit.Lathe(s, new Vector3(rung + e * 0.1525f, y, face), Vector3.forward, new[] { new Vector2(0.034f, 0f), new Vector2(0.024f, 0.008f) }, 8);
                s.End();
            }
            // conduit with saddle clips on every second wall, a junction box with a drop
            if ((h.Seed & 1) == 0) return;
            const float Line = 1.27f;
            float boxX = len * 0.5f + ((h.Seed & 4) == 0 ? -1.2f : 1.2f);
            foreach (var o in map.Near(h.World(s.At.MultiplyPoint3x4(new Vector3(boxX, Line, face + 0.05f))), 0.3f))
                if (o.Path.Contains("Lamp")) { boxX += boxX < len * 0.5f ? 0.6f : -0.6f; break; }
            for (int i = 0; i < bays; i++)
            {
                float x0 = i * bay, x1 = x0 + bay, x = x0 + bay * 0.5f;
                if (Mathf.Abs(x - boxX) < 0.14f) x += 0.3f;
                s.Begin(DetailMat.DarkMetal);
                Hold(x0, Line - 0.06f, x1, Line + 0.06f);
                DetailKit.Rod(s, new Vector3(x0, Line, face + 0.028f), new Vector3(x1, Line, face + 0.028f), 0.0165f, i == 0 || i == bays - 1, 12);
                s.End();
                s.Begin(DetailMat.DarkMetal, false, 14f);
                Hold(x0, Line - 0.06f, x1, Line + 0.06f);
                if (i < bays - 1) DetailKit.Rod(s, new Vector3(x1 - 0.03f, Line, face + 0.028f), new Vector3(x1 + 0.03f, Line, face + 0.028f), 0.022f, true, 8);
                s.Mat(DetailMat.Rust);
                var ring = new[] { new Vector3(x, Line + 0.0205f, face), new Vector3(x, Line + 0.0195f, face + 0.036f), new Vector3(x, Line, face + 0.0485f), new Vector3(x, Line - 0.0195f, face + 0.036f), new Vector3(x, Line - 0.0205f, face) };
                DetailKit.Tube(s, ring, 0.0045f, 0f, false, 4);
                for (int e = -1; e <= 1; e += 2)
                {
                    DetailKit.Box(s, new Vector3(x, Line + e * 0.035f, face + 0.0025f), new Vector3(0.018f, 0.032f, 0.005f), 0f, DetailKit.Faces.Back);
                    FlatDisc(s, new Vector3(x, Line + e * 0.039f, face + 0.0058f), Vector3.forward, 0.006f);
                }
                s.End();
            }
            s.Begin(DetailMat.Rust, false, 14f);
            Hold(boxX - 0.1f, 0.08f, boxX + 0.1f, Line + 0.08f);
            DetailKit.Box(s, new Vector3(boxX, Line, face + 0.024f), new Vector3(0.16f, 0.11f, 0.048f), 0.006f, DetailKit.Faces.Back);
            DetailKit.Box(s, new Vector3(boxX, Line, face + 0.05f), new Vector3(0.136f, 0.086f, 0.005f), 0.0015f, DetailKit.Faces.Back);
            s.Mat(DetailMat.DarkMetal);
            for (int k = 0; k < 4; k++) FlatDisc(s, new Vector3(boxX + ((k & 1) * 2 - 1) * 0.055f, Line + (k < 2 ? -0.03f : 0.03f), face + 0.0535f), Vector3.forward, 0.0055f);
            // the drop goes into the haunch at the foot, held by two clips
            DetailKit.Rod(s, new Vector3(boxX, 0.085f, face + 0.02f), new Vector3(boxX, Line - 0.055f, face + 0.02f), 0.0125f, false, 10);
            for (float y = 0.45f; y < 1f; y += 0.4f) DetailKit.Box(s, new Vector3(boxX, y, face + 0.017f), new Vector3(0.042f, 0.022f, 0.034f), 0.003f, DetailKit.Faces.Back);
            s.End();
        }

        /// <summary>A flat four-sided face that looks to +z.</summary>
        private static void Front(DetailSink s, float x0, float y0, float x1, float y1, float z)
            => s.Quad(new Vector3(x0, y0, z), new Vector3(x1, y0, z), new Vector3(x1, y1, z), new Vector3(x0, y1, z), Vector3.forward);

        /// <summary>A flat round head, for countersunk bolts and screws; only near.</summary>
        private static void FlatDisc(DetailSink s, Vector3 at, Vector3 normal, float radius)
        {
            Vector3 u = Vector3.Cross(Mathf.Abs(normal.y) > 0.9f ? Vector3.right : Vector3.up, normal).normalized, v = Vector3.Cross(normal, u);
            for (int l = 0; l < 2; l++)
            {
                if (!s.Level(l) || radius < s.Error(l) * 3f) continue;
                Vector3 P(int k) { float a = k * Mathf.PI / 3f + 0.4f; return at + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * radius; }
                for (int k = 1; k < 5; k++) s.Tri(P(0), P(k), P(k + 1), normal);
            }
        }

        /// <summary>Hole of a form tie on a wall that looks to +z: a cone rim round a dark middle, or a plug of grout.</summary>
        private static void TieHole(DetailSink s, Vector3 at, float turn, bool plug)
        {
            Vector3 P(int k, float rad, float z) { float a = turn + k * Mathf.PI * 0.25f; return at + new Vector3(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad, z); }
            Vector3 Out(int k, float z) { float a = turn + (k + 0.5f) * Mathf.PI * 0.25f; return new Vector3(Mathf.Cos(a), Mathf.Sin(a), z); }
            if (s.Level(0))
            {
                s.Mat(DetailMat.Host);
                for (int k = 0; k < 8; k++)
                    if (plug)
                    {
                        s.Quad(P(k, 0.027f, 0f), P(k + 1, 0.027f, 0f), P(k + 1, 0.022f, 0.005f), P(k, 0.022f, 0.005f), Out(k, 1f));
                        s.Tri(at + Vector3.forward * 0.006f, P(k, 0.022f, 0.005f), P(k + 1, 0.022f, 0.005f), Vector3.forward);
                    }
                    else
                    {
                        // the rim stands proud and falls to the wall outward
                        s.Quad(P(k, 0.029f, 0f), P(k + 1, 0.029f, 0f), P(k + 1, 0.018f, 0.0045f), P(k, 0.018f, 0.0045f), Out(k, 2f));
                    }
                s.Mat(DetailMat.DarkMetal);
                if (!plug) for (int k = 1; k < 7; k++) s.Tri(P(0, 0.018f, 0.0046f), P(k, 0.018f, 0.0046f), P(k + 1, 0.018f, 0.0046f), Vector3.forward);
            }
            if (s.Level(1) && !plug) for (int k = 2; k < 8; k += 2) s.Tri(P(0, 0.018f, 0.0012f), P(k, 0.018f, 0.0012f), P(k + 2, 0.018f, 0.0012f), Vector3.forward);
        }

        /// <summary>Joint of two chamfered edges with a gap of 10 mm, on a wall that looks to +z.</summary>
        private static void VJoint(DetailSink s, float x, float y0, float y1, float face)
        {
            const float Gap = 0.005f, Wide = 0.023f, Proud = 0.005f;
            s.Mat(DetailMat.DarkMetal);
            for (int l = 0; l < 3 && l < s.Levels; l++)
                if (s.Level(l)) Front(s, x - (l < 2 ? Gap : 0.008f), y0, x + (l < 2 ? Gap : 0.008f), y1, face + 0.0012f);
            s.Mat(DetailMat.Host);
            for (int l = 0; l < 2; l++)
            {
                if (!s.Level(l)) continue;
                for (int e = -1; e <= 1; e += 2)
                {
                    float a = x + e * Wide, b = x + e * Gap;
                    s.Quad(new Vector3(a, y0, face), new Vector3(a, y1, face), new Vector3(b, y1, face + Proud), new Vector3(b, y0, face + Proud), new Vector3(e * Proud, 0f, Wide - Gap));
                    s.Quad(new Vector3(b, y0, face), new Vector3(b, y1, face), new Vector3(b, y1, face + Proud), new Vector3(b, y0, face + Proud), new Vector3(-e, 0f, 0f));
                    s.Tri(new Vector3(a, y0, face), new Vector3(b, y0, face + Proud), new Vector3(b, y0, face), Vector3.down);
                }
            }
        }

        /// <summary>Haunch of 40 by 110 mm along the foot of a wall, its edge chamfered; a broken one has an edge that wanders.</summary>
        private static void Haunch(DetailSink s, float x0, float x1, float face, bool broken, int seed)
        {
            const float High = 0.11f, Out = 0.04f;
            for (int l = 0; l < 3 && l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                int parts = broken && l < 2 ? 6 : 1;
                Vector2 Cut(int i)
                {
                    var r = new DetailRng(seed, i);
                    float c = l == 2 ? 0f : 0.02f;
                    // x of the pair: how deep the edge is gone at the top and at the front
                    return broken && l < 2 && i > 0 && i < parts && r.Chance(0.7f) ? new Vector2(r.Range(0.015f, 0.036f), r.Range(0.02f, 0.065f)) : new Vector2(c, c);
                }
                for (int i = 0; i < parts; i++)
                {
                    float a = Mathf.Lerp(x0, x1, i / (float)parts), b = Mathf.Lerp(x0, x1, (i + 1f) / parts);
                    Vector2 ca = Cut(i), cb = Cut(i + 1);
                    Vector3 ta = new Vector3(a, High, face), tb = new Vector3(b, High, face);
                    Vector3 ua = new Vector3(a, High, face + Out - ca.x), ub = new Vector3(b, High, face + Out - cb.x);
                    Vector3 va = new Vector3(a, High - ca.y, face + Out), vb = new Vector3(b, High - cb.y, face + Out);
                    Vector3 fa = new Vector3(a, 0f, face + Out), fb = new Vector3(b, 0f, face + Out);
                    s.Quad(ta, tb, ub, ua, Vector3.up);
                    if (l < 2) s.Quad(ua, ub, vb, va, new Vector3(0f, 1f, 1f));
                    s.Quad(va, vb, fb, fa, Vector3.forward);
                    for (int e = 0; e < 2; e++)
                    {
                        if (e == 0 ? i > 0 : i < parts - 1) continue;
                        Vector3 n = e == 0 ? Vector3.left : Vector3.right, t = e == 0 ? ta : tb, u = e == 0 ? ua : ub, v = e == 0 ? va : vb, f = e == 0 ? fa : fb, o = new Vector3(t.x, 0f, face);
                        s.Tri(o, t, u, n);
                        if (l < 2) { s.Tri(o, u, v, n); s.Tri(o, v, f, n); } else s.Tri(o, u, f, n);
                    }
                }
            }
        }

        /// <summary>A dark spot with eight corners, flat on a wall that looks to +z.</summary>
        private static void Hole(DetailSink s, Vector3 at, float radius, float turn)
        {
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || radius * 2f < s.Error(l) * 2f) continue;
                Vector3 P(int k) { float a = turn + k * Mathf.PI * 0.25f; return at + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius; }
                for (int k = 1; k < 7; k++) s.Tri(P(0), P(k), P(k + 1), Vector3.forward);
            }
        }

        /// <summary>Drain down the middle of the trench: grates 25 cm wide in a frame.</summary>
        private static void Channel(DetailHost h, DetailSink s)
        {
            float y = h.Size.y * 0.5f, half = h.Size.z * 0.5f - 5.6f;
            int n = Mathf.RoundToInt(half * 2f / 1.5f);
            float len = half * 2f / n;
            for (int i = 0; i < n; i++)
            {
                s.At = DetailSink.Matrix(new Vector3(0f, y, -half + (i + 0.5f) * len), Quaternion.AngleAxis(90f, Vector3.up));
                Grate(s, new Vector2(len - 0.004f, 0.27f), 0.045f, 0.022f, h.Seed + i, 0.07f);
            }
        }

        /// <summary>Cast grate, flat on y = 0, 9 mm high: dark ground, frame, bars across x. A bar may be missing.</summary>
        private static void Grate(DetailSink s, Vector2 size, float pitch, float bar, int seed, float gone = 0f)
        {
            const float High = 0.009f, Rim = 0.02f;
            s.Begin(DetailMat.DarkMetal);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float x = size.x * 0.5f, z = size.y * 0.5f, y = l < 2 ? 0.0015f : 0.006f;
                s.Quad(new Vector3(-x, y, -z), new Vector3(x, y, -z), new Vector3(x, y, z), new Vector3(-x, y, z), Vector3.up);
            }
            s.Mat(DetailMat.Rust);
            int n = Mathf.Max(2, Mathf.RoundToInt((size.x - Rim * 2f) / pitch));
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || bar < s.Error(l) * 0.9f) continue;
                var r = new DetailRng(seed);
                bool near = l == 0;
                for (int k = -1; k <= 1; k += 2)
                {
                    DetailKit.One(s, l, new Vector3(0f, High * 0.5f, k * (size.y - Rim) * 0.5f), new Vector3(size.x, High, Rim), Quaternion.identity, DetailKit.Faces.Bottom);
                    DetailKit.One(s, l, new Vector3(k * (size.x - Rim) * 0.5f, High * 0.5f, 0f), new Vector3(Rim, High, size.y - Rim * 2f), Quaternion.identity, DetailKit.Faces.Bottom | DetailKit.Faces.Back | DetailKit.Faces.Front);
                }
                for (int i = 0; i < n; i++)
                {
                    bool lost = r.Chance(gone);
                    if (lost) continue;
                    DetailKit.One(s, l, new Vector3(-size.x * 0.5f + Rim + (i + 0.5f) * (size.x - Rim * 2f) / n, (High - 0.0015f) * 0.5f, 0f), new Vector3(bar, High - 0.0015f, size.y - Rim * 2f), Quaternion.identity,
                        DetailKit.Faces.Bottom | DetailKit.Faces.Back | DetailKit.Faces.Front | (near ? 0 : DetailKit.Faces.Ends));
                }
            }
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ sidewalk

        /// <summary>Kerb units and channel blocks on the sides to the road, silt in the angle, two gullies, and what is set in the flags.</summary>
        private static void Sidewalk(DetailHost h, DetailMap map, DetailSink s)
        {
            Vector3 mid = h.Centre;
            float deep = h.Size.y, top = deep * 0.5f;
            var outward = new Vector3[2];
            for (int d = 0; d < 2; d++)
            {
                // outward: to the middle of the map, along one axis
                Vector3 to = h.Local(mid + (d == 0 ? new Vector3(-mid.x, 0f, 0f) : new Vector3(0f, 0f, -mid.z))); to.y = 0f;
                if (to.magnitude < 1f) continue;
                outward[d] = Mathf.Abs(to.x) > Mathf.Abs(to.z) ? new Vector3(Mathf.Sign(to.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(to.z));
            }
            for (int d = 0; d < 2; d++)
            {
                Vector3 o = outward[d];
                if (o == Vector3.zero) continue;
                Vector3 a = Vector3.Cross(Vector3.up, o);
                float reach = Mathf.Abs(o.x) > 0.5f ? h.Size.x * 0.5f : h.Size.z * 0.5f, run = Mathf.Abs(o.x) > 0.5f ? h.Size.z : h.Size.x;
                // the end where the two road sides meet: 1 high x, -1 low x, 0 none
                float dot = Vector3.Dot(a, outward[1 - d]);
                int corner = dot > 0.5f ? 1 : dot < -0.5f ? -1 : 0;
                // x along the edge, z over the edge to the road, y = 0 on the flags
                Matrix4x4 frame = DetailSink.Matrix(o * reach + Vector3.up * top, a, Vector3.up, o);
                s.At = frame;
                var gullies = new List<float>(2);
                foreach (float gx in new[] { -run * 0.5f + 7.875f, run * 0.5f - 2.625f })
                {
                    Vector3 w = h.World(frame.MultiplyPoint3x4(new Vector3(gx, -deep, GullyZ)));
                    if (!map.Blocked(new Bounds(w + Vector3.up * 0.5f, new Vector3(0.58f, 0.6f, 0.58f)), h)) gullies.Add(gx);
                }
                KerbRun(s, run, deep, DetailRng.Hash(h.Seed, d * 100), corner, gullies);
                for (int i = 0; i < gullies.Count; i++)
                {
                    s.At = frame * DetailSink.Matrix(new Vector3(gullies[i], -deep, GullyZ), Quaternion.identity);
                    Gully(s, DetailRng.Hash(h.Seed, d * 100 + 60 + i));
                    s.At = frame;
                }
                Flags(h, map, s, frame, run, DetailRng.Hash(h.Seed, d * 100 + 70), corner, d);
            }
        }

        private const float Play = 23f, GullyZ = 0.292f, GullyCut = 0.332f;

        /// <summary>Height of the channel block over the road at z out from the old face of the sidewalk.</summary>
        private static float ChannelTop(float z) => z < 0.09f ? 0.004f - 0.001f * Mathf.Clamp01((z - 0.031f) / 0.059f) : 0.003f + 0.005f * Mathf.Clamp01((z - 0.09f) / 0.193f);

        /// <summary>One run of precast kerb (915 long, battered face, rounded arris) with its channel blocks, silt and tyre marks.</summary>
        private static void KerbRun(DetailSink s, float run, float deep, int seed, int corner, List<float> gullies)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(run / 0.921f)), pieces = Mathf.Max(1, Mathf.RoundToInt(run / 4.2f));
            float w = run / n, half = run * 0.5f;
            float End(float z) => corner * (half + z);
            bool Near(float x, float by) { foreach (float g in gullies) if (Mathf.Abs(x - g) < by) return true; return false; }
            for (int piece = 0; piece < pieces; piece++)
            {
                int i0 = piece * n / pieces, i1 = (piece + 1) * n / pieces;
                float from = -half + i0 * w, to = -half + i1 * w;
                s.Begin(DetailMat.Concrete);
                for (int i = i0; i < i1; i++)
                {
                    var r = new DetailRng(seed, i);
                    var u = new KerbUnit();
                    float gap = r.Range(0.007f, 0.011f);
                    u.A = -half + i * w + gap * 0.5f; u.B = u.A + w - gap;
                    u.MitreA = corner < 0 && i == 0; u.MitreB = corner > 0 && i == n - 1;
                    if (u.MitreA) u.A = -half;
                    if (u.MitreB) u.B = half;
                    u.FreeA = i == 0 && !u.MitreA; u.FreeB = i == n - 1 && !u.MitreB;
                    float z = r.Range(-0.004f, 0.005f), turn = Mathf.Clamp(r.Range(-0.004f, 0.004f), -(z + 0.005f), z + 0.005f), y = r.Range(0.004f, 0.007f), tip = r.Range(-0.002f, 0.002f);
                    u.Za = z - turn; u.Zb = z + turn; u.Ya = y - tip; u.Yb = y + tip;
                    float kind = r.Next();
                    u.Broken = kind < 0.12f ? (r.Chance(0.5f) ? -1 : 1) : 0;
                    u.Chipped = kind >= 0.12f && kind < 0.24f;
                    if (u.Broken < 0 && u.MitreA || u.Broken > 0 && u.MitreB) u.Broken = -u.Broken;
                    if (kind >= 0.24f && kind < 0.29f)
                    {
                        // cracked through: two halves, one has sunk a little
                        float t = r.Range(0.3f, 0.7f), x = Mathf.Lerp(u.A, u.B, t);
                        KerbUnit p = u, q = u;
                        p.B = x - 0.0025f; p.MitreB = false; p.CrackB = true; p.Zb = Mathf.Lerp(u.Za, u.Zb, t); p.Yb = Mathf.Lerp(u.Ya, u.Yb, t);
                        q.A = x + 0.0025f; q.MitreA = false; q.CrackA = true; q.Za = p.Zb + 0.002f; q.Ya = p.Yb - 0.004f; q.Yb -= 0.004f;
                        DrawKerb(s, p, deep, DetailRng.Hash(seed, i + 500), corner, half);
                        DrawKerb(s, q, deep, DetailRng.Hash(seed, i + 500), corner, half);
                    }
                    else DrawKerb(s, u, deep, DetailRng.Hash(seed, i + 500), corner, half);
                    // far away: plain blocks, the furthest one for two units
                    for (int l = 3; l < s.Levels; l++)
                    {
                        if (!s.Level(l) || l > 3 && ((i - i0) & 1) != 0) continue;
                        float wide = l > 3 && i + 1 < i1 ? w * 2f : w;
                        DetailKit.One(s, l, new Vector3(-half + i * w + wide * 0.5f, (0.006f - deep) * 0.5f, -0.051f), new Vector3(wide, deep + 0.006f, 0.146f), Quaternion.identity, DetailKit.Faces.Bottom | DetailKit.Faces.Back | DetailKit.Faces.Ends);
                    }
                }
                // channel blocks, their joints half a unit from those of the kerb
                for (int k = 0; k <= n; k++)
                {
                    float a = -half + (k - 0.5f) * w, b = a + w;
                    if (a + w * 0.5f < from - 0.001f || a + w * 0.5f >= to - 0.001f && !(k == n && piece == pieces - 1)) continue;
                    a = Mathf.Max(a + 0.004f, -half); b = Mathf.Min(b - 0.004f, half);
                    var r = new DetailRng(seed, 900 + k);
                    float lift = r.Range(-0.0012f, 0.0012f);
                    bool cracked = r.Chance(0.125f), ma = corner < 0 && k == 0, mb = corner > 0 && k == n;
                    var spans = new List<Vector2> { new Vector2(a, b) };
                    foreach (float g in gullies)
                        for (int j = spans.Count - 1; j >= 0; j--)
                        {
                            Vector2 p = spans[j];
                            if (p.y <= g - GullyCut || p.x >= g + GullyCut) continue;
                            spans.RemoveAt(j);
                            if (p.x < g - GullyCut - 0.02f) spans.Add(new Vector2(p.x, g - GullyCut));
                            if (p.y > g + GullyCut + 0.02f) spans.Add(new Vector2(g + GullyCut, p.y));
                        }
                    foreach (var p in spans)
                    {
                        if (cracked && p.y - p.x > 0.4f)
                        {
                            float x = Mathf.Lerp(p.x, p.y, r.Range(0.35f, 0.65f));
                            ChannelBlock(s, p.x, x - 0.004f, deep, lift, ma && p.x == a, false, 0, r.Int(1, 9999), half, corner);
                            ChannelBlock(s, x + 0.004f, p.y, deep, lift - 0.001f, false, mb && p.y == b, r.Int(1, 9999), 0, half, corner);
                        }
                        else ChannelBlock(s, p.x, p.y, deep, lift, ma && p.x == a, mb && p.y == b, 0, 0, half, corner);
                    }
                }
                // the dark line of silt that the rain leaves against the kerb, and grit; thin, a wide one looks like a slot
                s.Mat(DetailMat.DarkMetal);
                {
                    float x0 = from, x1 = to;
                    int m = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / 0.2f));
                    for (int l = 0; l < 2; l++)
                    {
                        if (!s.Level(l)) continue;
                        int step = l == 0 ? 1 : 2;
                        bool At(int j, out Vector3 inner, out Vector3 outer)
                        {
                            var r = new DetailRng(seed, 2000 + piece * 100 + j);
                            float x = Mathf.Lerp(x0, x1, j / (float)m), wide = r.Range(0.004f, 0.01f), high = r.Range(0.0055f, 0.0075f);
                            bool none = r.Chance(0.36f);
                            if (Near(x, 0.4f)) { wide = 0.012f; high = 0.008f; none = false; }
                            if (none) { wide = 0.001f; high = 0.005f; }
                            float z = 0.029f + wide;
                            inner = new Vector3(corner != 0 && Mathf.Abs(x - corner * half) < 0.01f ? End(0.029f) : x, -deep + high, 0.029f);
                            outer = new Vector3(corner != 0 && Mathf.Abs(x - corner * half) < 0.01f ? End(z) : x, -deep + ChannelTop(z) + 0.0012f, z);
                            return !none;
                        }
                        for (int j = 0; j < m; j += step)
                        {
                            int e = Mathf.Min(m, j + step);
                            bool one = At(j, out Vector3 a0, out Vector3 b0), two = At(e, out Vector3 a1, out Vector3 b1);
                            if (!one && !two || Near((a0.x + a1.x) * 0.5f, GullyCut - 0.04f)) continue;
                            s.Tri(a0, a1, b1, new Vector3(0f, 1f, 0.2f)); s.Tri(a0, b1, b0, new Vector3(0f, 1f, 0.2f));
                        }
                    }
                    if (s.Level(0))
                    {
                        var r = new DetailRng(seed, 3000 + piece);
                        for (float x = x0 + r.Range(0.1f, 0.6f); x < x1; x += r.Range(0.25f, 0.6f))
                            if (!Near(x, GullyCut)) Flake(s, new Vector3(x, -deep, r.Range(0.07f, 0.24f)), r.Range(0.008f, 0.02f), r.Next() * 6.28f, ref r);
                        foreach (float g in gullies)
                        {
                            if (g < x0 || g >= x1) continue;
                            for (int k = 0; k < 16; k++)
                            {
                                float side = (k & 1) * 2 - 1, far = r.Range(0f, 0.3f);
                                Flake(s, new Vector3(g + side * (GullyCut - 0.02f + far), -deep, r.Range(0.05f, 0.2f - far * 0.4f)), r.Range(0.009f, 0.024f), r.Next() * 6.28f, ref r);
                            }
                        }
                    }
                }
                // tyre marks on the face: two thin streaks
                s.Mat(DetailMat.DarkMetal);
                for (int i = i0; i < i1; i++)
                {
                    var r = new DetailRng(seed, 4000 + i);
                    if (!r.Chance(0.15f)) continue;
                    float len = r.Range(0.12f, 0.32f), x = -half + i * w + r.Range(0.05f, w - len - 0.08f), y = -deep + r.Range(0.035f, 0.065f), lean = r.Range(-0.015f, 0.015f);
                    var kr = new DetailRng(seed, i);
                    kr.Range(0f, 1f);
                    float z = kr.Range(-0.004f, 0.005f);
                    Vector3 Face(float xx, float yy) => new Vector3(xx, yy, z + 0.0135f + 0.023f * Mathf.Clamp01((-0.008f - yy) / (deep - 0.008f)));
                    for (int l = 0; l < 2; l++)
                        if (s.Level(l))
                            for (int k = 0; k < 2; k++)
                            {
                                float x0 = x + k * 0.035f, y0 = y - k * 0.016f, thick = 0.007f - k * 0.003f, much = 1f - k * 0.35f;
                                Vector3 a = Face(x0, y0), b = Face(x0 + len * 0.3f * much, y0 + lean * 0.3f + thick), c = Face(x0 + len * much, y0 + lean), e = Face(x0 + len * 0.45f * much, y0 + lean * 0.45f);
                                var nn = new Vector3(0f, 0.2f, 1f);
                                s.Tri(a, b, e, nn); s.Tri(b, c, e, nn);
                            }
                }
                s.End();
            }
        }

        /// <summary>A flat chip of grit on the channel.</summary>
        private static void Flake(DetailSink s, Vector3 at, float size, float turn, ref DetailRng r)
        {
            at.y += ChannelTop(at.z);
            Vector3 a = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * size * 0.5f, b = new Vector3(-a.z, 0f, a.x) * r.Range(0.5f, 0.9f);
            Vector3 p = at - a, q = at + b + Vector3.up * r.Range(0.002f, 0.005f), c = at + a * r.Range(0.7f, 1.2f), e = at - b;
            s.Tri(p, q, c, Vector3.up); s.Tri(p, c, e, Vector3.up);
        }

        private struct KerbUnit
        {
            public float A, B, Za, Zb, Ya, Yb;
            public bool MitreA, MitreB, FreeA, FreeB, CrackA, CrackB, Chipped;
            /// <summary>A corner is knocked off: -1 at A, 1 at B.</summary>
            public int Broken;
        }

        /// <summary>A kerb unit at the near levels: profile lofted along x. Points 0 back top, 1 to 3 the round arris, 4 foot of the face.</summary>
        private static void DrawKerb(DetailSink s, KerbUnit u, float deep, int seed, int corner, float half)
        {
            const float Back = -0.125f;
            Vector3[] Station(float x, float end = 0f, bool mitre = false)
            {
                float t = (x - u.A) / Mathf.Max(0.001f, u.B - u.A), y = Mathf.Lerp(u.Ya, u.Yb, t), z = Mathf.Lerp(u.Za, u.Zb, t);
                var p = new[] { new Vector3(x, y, Back), new Vector3(x, y, z - 0.008f), new Vector3(x, y - 0.0045f, z + 0.0015f), new Vector3(x, y - 0.015f, z + 0.0075f), new Vector3(x, -deep, z + 0.030f) };
                if (mitre) for (int j = 0; j < 5; j++) p[j].x = corner * (half + p[j].z);
                if (end != 0f)
                {
                    // the chamfer of the end
                    p[0].y -= 0.004f; p[1].y -= 0.004f; p[2] += new Vector3(0f, -0.003f, -0.003f); p[3].z -= 0.004f; p[4].z -= 0.004f;
                }
                return p;
            }
            var r = new DetailRng(seed);
            float broke = r.Range(0.05f, 0.11f), down = r.Range(0.028f, 0.052f), into = r.Range(0.022f, 0.042f);
            Vector3[] Broke(Vector3[] p, float how, ref DetailRng rr)
            {
                float z = p[1].z + 0.008f;
                p[1].z -= into * how * rr.Range(0.8f, 1.2f); p[1].y -= 0.004f * how;
                p[2] = new Vector3(p[2].x, p[2].y - down * 0.55f * how, p[2].z - into * 0.6f * how);
                p[3] = new Vector3(p[3].x, p[3].y - down * how * rr.Range(0.8f, 1.15f), z + 0.007f + 0.023f * Mathf.Clamp01(down * how / deep));
                return p;
            }
            for (int l = 0; l < 3 && l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                var rr = new DetailRng(seed, 7);
                var list = new List<(Vector3[] p, bool rough)>();
                // station and whether the strip that ends at it is rough
                bool chamferA = l == 0 && !u.MitreA && !u.CrackA && u.Broken >= 0, chamferB = l == 0 && !u.MitreB && !u.CrackB && u.Broken <= 0;
                float first = u.A, last = u.B;
                if (l < 2 && u.Broken < 0)
                {
                    list.Add((Broke(Station(u.A), 1f, ref rr), false));
                    var m = Broke(Station(u.A + broke * 0.55f), 0.6f, ref rr);
                    list.Add((m, true));
                    first = u.A + broke;
                    list.Add((Station(first), true));
                }
                else
                {
                    if (chamferA) { list.Add((Station(u.A, 1f), false)); first = u.A + 0.004f; }
                    var p = Station(first, 0f, u.MitreA);
                    if (u.CrackA) for (int j = 0; j < 5; j++) p[j].x += rr.Range(0f, 0.009f);
                    list.Add((p, chamferA));
                }
                if (chamferB) last = u.B - 0.004f;
                if (l == 0 && u.Chipped)
                {
                    for (float x = first + 0.14f; x < last - 0.08f; x += rr.Range(0.1f, 0.2f))
                    {
                        var p = Station(x);
                        float bite = rr.Chance(0.6f) ? rr.Range(0.004f, 0.016f) : 0f;
                        p[1].z -= bite; p[2] += new Vector3(rr.Range(-0.02f, 0.02f), -bite * 0.8f, -bite * 0.7f); p[3] += new Vector3(rr.Range(-0.02f, 0.02f), -bite, 0f);
                        list.Add((p, true));
                    }
                }
                if (l < 2 && u.Broken > 0)
                {
                    list.Add((Station(u.B - broke), u.Chipped));
                    list.Add((Broke(Station(u.B - broke * 0.55f), 0.6f, ref rr), true));
                    list.Add((Broke(Station(u.B), 1f, ref rr), true));
                }
                else
                {
                    var p = Station(last, 0f, u.MitreB);
                    if (u.CrackB) for (int j = 0; j < 5; j++) p[j].x -= rr.Range(0f, 0.009f);
                    list.Add((p, l == 0 && u.Chipped));
                    if (chamferB) list.Add((Station(u.B, 1f), true));
                }
                // a unit with an end in view keeps all five points at level 1, or the fan of the end and the strips do not meet
                bool ends = u.Broken != 0 || u.FreeA || u.FreeB || u.CrackA || u.CrackB;
                int[] use = l == 0 || l == 1 && ends ? new[] { 0, 1, 2, 3, 4 } : l == 1 ? new[] { 0, 1, 2, 4 } : new[] { 0, 2, 4 };
                Vector3 face = new Vector3(0f, 0.19f, 0.98f), up = Vector3.up, round = new Vector3(0f, 0.75f, 0.66f);
                Vector3 Normal(int j) => j < 2 ? up : j == 2 ? round : face;
                for (int i = 1; i < list.Count; i++)
                {
                    var a = list[i - 1].p; var b = list[i].p;
                    for (int k = 0; k + 1 < use.Length; k++)
                    {
                        int j = use[k], j2 = use[k + 1];
                        Vector3 outward = new Vector3(0f, a[j2].z - a[j].z, a[j].y - a[j2].y);
                        if (list[i].rough)
                        {
                            void Flat(Vector3 p0, Vector3 p1, Vector3 p2) { Vector3 nn = Vector3.Cross(p1 - p0, p2 - p0); if (Vector3.Dot(nn, outward) < 0f) nn = -nn; if (nn.sqrMagnitude > 1e-14f) s.Tri(p0, p1, p2, nn); }
                            Flat(a[j], b[j], b[j2]); Flat(a[j], b[j2], a[j2]);
                            continue;
                        }
                        // the top and the face are flat, the arris between them is smooth
                        Vector3 n0 = l > 1 || j == 0 ? outward.normalized : Normal(j), n1 = l > 1 || j == 0 ? n0 : Normal(j2);
                        s.Q(s.V(a[j], n0, new Vector2(a[j].x, a[j].z)), s.V(b[j], n0, new Vector2(b[j].x, b[j].z)), s.V(b[j2], n1, new Vector2(b[j2].x, b[j2].y)), s.V(a[j2], n1, new Vector2(a[j2].x, a[j2].y)));
                    }
                    if (l < 2) s.Quad(a[0], b[0], new Vector3(b[0].x, 0f, Back), new Vector3(a[0].x, 0f, Back), Vector3.back);
                }
                // the ends, down the joint
                for (int k = 0; k < 2; k++)
                {
                    bool mitre = k == 0 ? u.MitreA : u.MitreB, free = k == 0 ? u.FreeA : u.FreeB, broken = u.Broken == (k == 0 ? -1 : 1), crack = k == 0 ? u.CrackA : u.CrackB;
                    if (mitre || l > 1 || l == 1 && !free && !broken && !crack) continue;
                    var p = list[k == 0 ? 0 : list.Count - 1].p;
                    // the middle of the fan lies under the deepest break, so no triangle sticks out of the outline
                    Vector3 nn = k == 0 ? Vector3.left : Vector3.right, c = new Vector3(p[1].x, -0.085f, -0.02f);
                    s.Tri(c, new Vector3(p[0].x, 0f, Back), p[0], nn);
                    for (int j = 0; j < 4; j++) s.Tri(c, p[j], p[j + 1], nn);
                    s.Tri(c, p[4], new Vector3(p[4].x, -deep, 0f), nn);
                }
            }
        }

        /// <summary>A flat channel block with a shallow dish. crackA and crackB: seeds of broken ends.</summary>
        private static void ChannelBlock(DetailSink s, float a, float b, float deep, float lift, bool mitreA, bool mitreB, int crackA, int crackB, float half, int corner)
        {
            var z = new[] { 0.031f, 0.09f, 0.283f, 0.289f };
            var y = new[] { 0.0045f, 0.0032f, 0.0082f, 0.0008f };
            Vector3 P(float x, int j, bool mitre, int crack)
            {
                if (mitre) x = corner * (half + z[j]);
                if (crack != 0) x += new DetailRng(crack, j).Range(-0.02f, 0.02f);
                return new Vector3(x, -deep + y[j] + (j < 3 ? lift : 0f), z[j]);
            }
            for (int l = 0; l < 3 && l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                int[] use = l == 0 ? new[] { 0, 1, 2, 3 } : l == 1 ? new[] { 0, 2, 3 } : new[] { 0, 3 };
                for (int k = 0; k + 1 < use.Length; k++)
                {
                    int j = use[k], j2 = use[k + 1];
                    Vector3 p = P(a, j, mitreA, crackA), q = P(b, j, mitreB, crackB), t = P(b, j2, mitreB, crackB), v = P(a, j2, mitreA, crackA);
                    Vector3 n = new Vector3(0f, z[j2] - z[j], -(y[j2] - y[j]));
                    s.Tri(p, q, t, n); s.Tri(p, t, v, n);
                    if (l > 0) continue;
                    if (!mitreA) s.Quad(p, v, new Vector3(v.x, -deep, v.z), new Vector3(p.x, -deep, p.z), Vector3.left);
                    if (!mitreB) s.Quad(q, t, new Vector3(t.x, -deep, t.z), new Vector3(q.x, -deep, q.z), Vector3.right);
                }
            }
        }

        /// <summary>A flat four-sided face that looks up, from the corner x0 z0 to x1 z1.</summary>
        private static void Flat(DetailSink s, float x0, float z0, float x1, float z1, float y)
            => s.Quad(new Vector3(x0, y, z0), new Vector3(x1, y, z0), new Vector3(x1, y, z1), new Vector3(x0, y, z1), Vector3.up);

        /// <summary>A rectangular frame round the middle: flat top, sloped outer edge down to low, inner wall down to floor.</summary>
        private static void RectFrame(DetailSink s, float ix, float iz, float ox, float oz, float top, float slope, float low, float floor)
        {
            Vector3 C(float x, float z, float y, int k) => new Vector3(k == 0 || k == 3 ? -x : x, y, k < 2 ? -z : z);
            for (int k = 0; k < 4; k++)
            {
                int m = (k + 1) & 3;
                s.Quad(C(ix, iz, top, k), C(ix, iz, top, m), C(ox - slope, oz - slope, top, m), C(ox - slope, oz - slope, top, k), Vector3.up);
                Vector3 side = k == 0 ? Vector3.back : k == 1 ? Vector3.right : k == 2 ? Vector3.forward : Vector3.left;
                if (slope > 0f) s.Quad(C(ox - slope, oz - slope, top, k), C(ox - slope, oz - slope, top, m), C(ox, oz, low, m), C(ox, oz, low, k), side + Vector3.up);
                if (floor < top) s.Quad(C(ix, iz, top, k), C(ix, iz, top, m), C(ix, iz, floor, m), C(ix, iz, floor, k), -side);
            }
        }

        /// <summary>Road gully: frame 580 by 525 in a concrete bed, grating 450 with two rows of slots. y = 0 on the road, +z out from the kerb.</summary>
        private static void Gully(DetailSink s, int seed)
        {
            var r = new DetailRng(seed);
            const float High = 0.0088f, Floor = 0.0012f, Half = 0.2245f, Row = 0.194f, Mid = 0.015f, Slot = 0.028f, Step = 0.055f, Cut = 0.01f;
            bool choked = r.Chance(0.25f), longSlots = r.Chance(0.25f);
            int first = r.Int(0, 5);
            s.Begin(DetailMat.Concrete);
            for (int l = 0; l < 2; l++)
                if (s.Level(l))
                {
                    // bed, on the two sides and the road side
                    Flat(s, -GullyCut, -0.262f, -0.29f, 0.2625f, 0.0052f); Flat(s, 0.29f, -0.262f, GullyCut, 0.2625f, 0.0052f);
                    Flat(s, -GullyCut, 0.2625f, GullyCut, 0.305f, 0.0052f);
                    s.Quad(new Vector3(-GullyCut, 0.0052f, 0.305f), new Vector3(GullyCut, 0.0052f, 0.305f), new Vector3(GullyCut, 0f, 0.312f), new Vector3(-GullyCut, 0f, 0.312f), new Vector3(0f, 1f, 1f));
                }
            // the dark below
            s.Mat(DetailMat.DarkMetal);
            for (int l = 0; l < s.Levels; l++)
                if (s.Level(l)) Flat(s, -0.2275f, -0.2275f, 0.2275f, 0.2275f, l < 3 ? Floor : 0.006f);
            s.Mat(DetailMat.Rust);
            for (int l = 0; l < 3 && l < s.Levels; l++)
                if (s.Level(l)) RectFrame(s, 0.2275f, 0.2275f, 0.29f, 0.2625f, High + 0.0004f, 0.012f, 0.002f, l == 0 ? Floor : High + 0.0004f);
            // grating: border and middle bar
            for (int l = 0; l < 2; l++)
                if (s.Level(l))
                {
                    float edge = 3f * Step + Slot * 0.5f;
                    Flat(s, -Half, -Half, -edge, Half, High); Flat(s, edge, -Half, Half, Half, High);
                    Flat(s, -edge, -Half, edge, -Row, High); Flat(s, -edge, Row, edge, Half, High);
                    if (!longSlots) Flat(s, -edge, -Mid, edge, Mid, High);
                    if (l == 0)
                        for (int row = 0; row < (longSlots ? 1 : 2); row++)
                        {
                            float z0 = longSlots ? -Row : row == 0 ? -Row : Mid, z1 = longSlots ? Row : row == 0 ? -Mid : Row;
                            for (int k = -3; k <= 3; k++)
                            {
                                float x0 = k * Step - Slot * 0.5f, x1 = x0 + Slot;
                                s.Mat(DetailMat.DarkMetal);
                                s.Quad(new Vector3(x0, High, z0), new Vector3(x0, High, z1), new Vector3(x0, Floor, z1), new Vector3(x0, Floor, z0), Vector3.right);
                                s.Quad(new Vector3(x1, High, z0), new Vector3(x1, High, z1), new Vector3(x1, Floor, z1), new Vector3(x1, Floor, z0), Vector3.left);
                                s.Quad(new Vector3(x0, High, z0), new Vector3(x1, High, z0), new Vector3(x1, Floor, z0), new Vector3(x0, Floor, z0), Vector3.forward);
                                s.Quad(new Vector3(x0, High, z1), new Vector3(x1, High, z1), new Vector3(x1, Floor, z1), new Vector3(x0, Floor, z1), Vector3.back);
                                // cut corners of the slot
                                s.Mat(DetailMat.Rust);
                                for (int c = 0; c < 4; c++)
                                {
                                    float cx = (c & 1) == 0 ? x0 : x1, cz = (c & 2) == 0 ? z0 : z1;
                                    s.Tri(new Vector3(cx, High, cz), new Vector3(cx + ((c & 1) == 0 ? Cut : -Cut), High, cz), new Vector3(cx, High, cz + ((c & 2) == 0 ? Cut : -Cut)), Vector3.up);
                                }
                            }
                        }
                }
            // bars between the slots
                        for (int l = 0; l < 3 && l < s.Levels; l++)
                if (s.Level(l))
                    for (int k = -3; k < 3; k++)
                    {
                        float x0 = k * Step + Slot * 0.5f, x1 = (k + 1) * Step - Slot * 0.5f;
                        if (longSlots || l > 1) Flat(s, x0, -Row, x1, Row, High);
                        else { Flat(s, x0, -Row, x1, -Mid, High); Flat(s, x0, Mid, x1, Row, High); }
                    }
            s.Mat(DetailMat.DarkMetal);
            if (s.Level(0))
            {
                for (int k = -1; k <= 1; k += 2) DetailKit.One(s, 0, new Vector3(k * 0.13f, 0.0075f, 0.243f), new Vector3(0.05f, 0.004f, 0.02f), Quaternion.identity, DetailKit.Faces.Bottom);
                s.Mat(DetailMat.DarkMetal);
                Flat(s, -0.022f, -0.214f, 0.022f, -0.201f, High + 0.0004f);
            }
            // silt and leaves choke some slots
            if (choked)
            {
                s.Mat(DetailMat.Concrete);
                float x = -3.5f * Step + first * Step;
                for (int l = 0; l < 2; l++)
                    if (s.Level(l))
                    {
                        Vector3 m = new Vector3(x + 0.08f, High + 0.0006f, -0.13f);
                        Vector3 P(int k) { var q = new DetailRng(seed, k % 9 + 20); float t = k % 9 * Mathf.PI * 2f / 9f; return m + new Vector3(Mathf.Cos(t) * q.Range(0.05f, 0.11f), -0.0002f, Mathf.Sin(t) * q.Range(0.04f, 0.095f)); }
                        for (int k = 0; k < 9; k++) s.Tri(m, P(k), P(k + 1), Vector3.up);
                    }
            }
            s.End();
        }

        /// <summary>A dark strip through the points, its width wandering: sealed cracks and the bitumen round a repair.</summary>
        private static void Ribbon(DetailSink s, List<Vector3> p, float width, int seed, bool closed, float[] widths = null)
        {
            int n = p.Count;
            for (int l = 0; l < 2; l++)
            {
                if (!s.Level(l)) continue;
                var use = new List<int>();
                for (int i = 0; i < n; i += l == 0 ? 1 : 2) use.Add(i);
                if (!closed && use[use.Count - 1] != n - 1) use.Add(n - 1);
                Vector3 Side(int i, float side)
                {
                    Vector3 a = p[closed ? (i + n - 1) % n : Mathf.Max(0, i - 1)], b = p[closed ? (i + 1) % n : Mathf.Min(n - 1, i + 1)], d = b - a;
                    Vector3 x = Vector3.Cross(Vector3.up, d.normalized);
                    float w = (widths != null ? widths[i] : width * new DetailRng(seed, i).Range(0.65f, 1.3f)) * (!closed && (i == 0 || i == n - 1) ? 0.15f : 1f);
                    return p[i] + x * (side * w * 0.5f);
                }
                int m = closed ? use.Count : use.Count - 1;
                for (int i = 0; i < m; i++)
                {
                    int a = use[i], b = use[(i + 1) % use.Count];
                    s.Tri(Side(a, -1f), Side(a, 1f), Side(b, 1f), Vector3.up); s.Tri(Side(a, -1f), Side(b, 1f), Side(b, -1f), Vector3.up);
                }
            }
        }

        /// <summary>A wandering line from a to b, a point every step.</summary>
        private static List<Vector3> Wander(Vector3 a, Vector3 b, float step, float jitter, int seed)
        {
            var r = new DetailRng(seed);
            int n = Mathf.Max(1, Mathf.RoundToInt((b - a).magnitude / step));
            var x = Vector3.Cross(Vector3.up, (b - a).normalized);
            var p = new List<Vector3>(n + 1);
            for (int i = 0; i <= n; i++) p.Add(Vector3.Lerp(a, b, i / (float)n) + x * (i == 0 || i == n ? 0f : r.Range(-jitter, jitter)));
            return p;
        }

        /// <summary>A newer piece of concrete with a ragged edge and a joint round it.</summary>
        private static void Patch(DetailSink s, float x, float z, float hx, float hz, int seed)
        {
            var r = new DetailRng(seed);
            var p = new List<Vector3>(16);
            for (int k = 0; k < 16; k++)
            {
                int side = k / 4; float t = (k % 4) / 4f * 2f - 1f;
                Vector2 c = side == 0 ? new Vector2(t, -1f) : side == 1 ? new Vector2(1f, t) : side == 2 ? new Vector2(-t, 1f) : new Vector2(-1f, -t);
                p.Add(new Vector3(x + c.x * hx + r.Bell() * 0.018f, 0.0036f, z + c.y * hz + r.Bell() * 0.018f));
            }
            s.Begin(DetailMat.Concrete);
            for (int l = 0; l < 2; l++)
                if (s.Level(l))
                    for (int k = 0; k < 16; k += l + 1) s.Tri(new Vector3(x, 0.0036f, z), p[k], p[(k + l + 1) % 16], Vector3.up);
            for (int k = 0; k < 16; k++) p[k] += Vector3.up * 0.0006f;
            s.Mat(DetailMat.DarkMetal);
            Ribbon(s, p, 0.008f, seed + 1, true);
            s.End();
        }

        /// <summary>A small surface box: frame, dark gap, lid with ribs or a concrete filling.</summary>
        private static void SurfaceBox(DetailSink s, Vector2 lid, float frame, int ribs, bool filled, int seed)
        {
            var r = new DetailRng(seed);
            float x = lid.x * 0.5f, z = lid.y * 0.5f, gap = ribs > 3 ? 0.005f : 0.0035f;
            s.Begin(DetailMat.Rust);
            for (int l = 0; l < 3 && l < s.Levels; l++)
                if (s.Level(l)) RectFrame(s, x + gap, z + gap, x + frame, z + frame, 0.008f, 0.006f, 0.001f, l < 2 ? 0.002f : 0.008f);
            s.Mat(DetailMat.DarkMetal);
            for (int l = 0; l < 2; l++)
                if (s.Level(l)) Flat(s, -x - gap, -z - gap, x + gap, z + gap, 0.0025f);
            s.Mat(filled ? DetailMat.Concrete : DetailMat.Rust);
            for (int l = 0; l < 2; l++)
                if (s.Level(l)) RectFrame(s, 0f, 0f, x, z, 0.0068f, 0f, 0.0025f, 0.0068f);
            if (s.Level(0))
            {
                for (int k = 0; k < 4; k++) { Vector3 a = new Vector3(k == 0 || k == 3 ? -x : x, 0.0025f, k < 2 ? -z : z), b = new Vector3(k < 2 ? x : -x, 0.0025f, k == 0 || k == 3 ? -z : z); s.Quad(a, b, b + Vector3.up * 0.0043f, a + Vector3.up * 0.0043f, (a + b) * 0.5f); }
                s.Mat(DetailMat.DarkMetal);
                for (int k = 0; k < ribs; k++)
                    DetailKit.One(s, 0, new Vector3(0f, 0.0076f, (k - (ribs - 1) * 0.5f) * lid.y * 0.8f / ribs), new Vector3(lid.x * 0.68f, 0.0018f, lid.y * 0.32f / ribs), Quaternion.identity, DetailKit.Faces.Bottom);
                if (filled)
                    for (int k = 0; k < 4; k++) Flat(s, (k & 1) == 0 ? -x + 0.015f : x - 0.055f, (k & 2) == 0 ? -z + 0.015f : z - 0.055f, (k & 1) == 0 ? -x + 0.055f : x - 0.015f, (k & 2) == 0 ? -z + 0.055f : z - 0.015f, 0.0075f);
                s.Mat(DetailMat.DarkMetal);
                Flat(s, -0.016f, z - 0.017f, 0.016f, z - 0.005f, 0.0078f);
            }
            s.End();
        }

        /// <summary>What is set in the flags near one road side: joints, broken corners, a patch, a trench and surface boxes.</summary>
        private static void Flags(DetailHost h, DetailMap map, DetailSink s, Matrix4x4 frame, float run, int seed, int corner, int d)
        {
            const float Far = -1.9f;
            float half = run * 0.5f;
            var r = new DetailRng(seed);
            s.At = frame;
            bool Free(float x, float z, float size)
            {
                Vector3 w = h.World(frame.MultiplyPoint3x4(new Vector3(x, 0f, z)));
                if (Mathf.Abs(w.x) > Play + 1f || Mathf.Abs(w.z) > Play + 1f) return false;
                return Mathf.Abs(map.FloorAt(w + Vector3.up * 0.1f) - w.y) < 0.012f && !map.Indoor(w + Vector3.up, out _) && !map.Blocked(new Bounds(w + Vector3.up * 0.55f, new Vector3(size, 0.9f, size)), h);
            }
            // the corner square belongs to the first side
            float lo = -half + 0.02f, hi = half - 0.02f, keep = d == 0 ? 0.135f : -Far;
            if (corner > 0) hi = half - keep;
            if (corner < 0) lo = -half + keep;
            int n = Mathf.Max(1, Mathf.RoundToInt((hi - lo) / 1.3f));
            for (int i = 0; i < n; i++)
            {
                float x0 = Mathf.Lerp(lo, hi, i / (float)n), x1 = Mathf.Lerp(lo, hi, (i + 1f) / n);
                if (!Free(x0, Far, 0.05f) || !Free(x1, Far, 0.05f) || !Free((x0 + x1) * 0.5f, Far, 0.05f)) continue;
                s.Begin(DetailMat.DarkMetal, false, 40f);
                Joint(s, new Vector3(x0, 0f, Far), new Vector3(x1, 0f, Far), 0.01f, DetailRng.Hash(seed, i));
                s.End();
            }
            float step = 2f * run / Mathf.Max(1, Mathf.RoundToInt(run / 0.921f));
            int flag = 0;
            for (float x = -half + step; x < half - 0.3f; x += step, flag++)
            {
                if (x < lo || x > hi || !Free(x, -0.2f, 0.05f) || !Free(x, -1f, 0.05f) || !Free(x, Far, 0.05f)) continue;
                s.Begin(DetailMat.DarkMetal, false, 40f);
                Joint(s, new Vector3(x, 0f, -0.128f), new Vector3(x, 0f, Far), 0.01f, DetailRng.Hash(seed, 100 + flag));
                s.End();
                var q = new DetailRng(seed, 200 + flag);
                if (!q.Chance(0.3f)) continue;
                // a corner of the flag is broken off
                float sx = q.Chance(0.5f) ? 1f : -1f, sz = q.Chance(0.5f) ? 1f : -1f, z = sz > 0f ? Far : -0.135f, ax = q.Range(0.1f, 0.25f), az = q.Range(0.1f, 0.25f);
                if (!Free(x + sx * ax, z + sz * az * 0.5f, 0.05f)) continue;
                Vector3 a = new Vector3(x, 0.0042f, z), b = new Vector3(x + sx * ax, 0.0042f, z), c = new Vector3(x, 0.0042f, z + sz * az);
                s.Begin(DetailMat.Concrete, false, 40f);
                for (int l = 0; l < 2; l++) if (s.Level(l)) s.Tri(a, b, c, Vector3.up);
                s.Mat(DetailMat.DarkMetal);
                var line = Wander(b, c, 0.06f, 0.012f, seed + flag);
                for (int k = 0; k < line.Count; k++) line[k] += Vector3.up * 0.0008f;
                Ribbon(s, line, 0.009f, seed + 7 + flag, false);
                s.End();
            }
            // one repair in newer concrete
            for (int i = 0; i < 12; i++)
            {
                float hx = r.Range(0.45f, 0.9f), hz = r.Range(0.3f, 0.55f), x = r.Range(lo + hx, hi - hx), z = -r.Range(hz + 0.25f, 2.7f - hz);
                if (!Free(x, z, hx * 2f) || !Free(x - hx, z - hz, 0.05f) || !Free(x + hx, z - hz, 0.05f)) continue;
                Patch(s, x, z, hx, hz, seed + 31);
                break;
            }
            // surface boxes: a stop tap on each side, a recessed cover on one, a hydrant lid by the hydrant
            void Set(float x, float z, Vector2 lid, float edge, int ribs, bool filled, int salt)
            {
                s.At = frame * DetailSink.Matrix(new Vector3(x, 0f, z), Quaternion.AngleAxis(new DetailRng(seed, salt).Range(-2f, 2f), Vector3.up));
                SurfaceBox(s, lid, edge, ribs, filled, seed + salt);
                s.At = frame;
            }
            var used = new List<float>();
            bool Place(float size, out float x, out float z, ref DetailRng rr)
            {
                for (int i = 0; i < 16; i++)
                {
                    x = rr.Range(lo + 0.5f, hi - 0.5f); z = -rr.Range(0.5f, 1.55f);
                    bool near = false;
                    foreach (float u in used) near |= Mathf.Abs(u - x) < 1.2f;
                    if (near || !Free(x, z, size)) continue;
                    used.Add(x);
                    return true;
                }
                x = z = 0f;
                return false;
            }
            if (Place(0.3f, out float tx, out float tz, ref r))
            {
                Set(tx, tz, new Vector2(0.15f, 0.15f), 0.022f, 3, false, 41);
                // the trench that was dug for its pipe
                float back = tz + 0.14f;
                if (back < -0.3f && Free(tx, (back - 0.128f) * 0.5f, 0.3f)) Patch(s, tx, (back - 0.128f) * 0.5f, 0.175f, (-0.128f - back) * 0.5f, seed + 43);
            }
            if (d == 0 && Place(0.6f, out float cx, out float cz, ref r)) Set(cx, cz, new Vector2(0.6f, 0.45f), 0.035f, 0, true, 45);
            Vector3 mid = h.Centre;
            if (d == 0 && mid.x * mid.z > 0f)
            {
                Vector3 p = h.Local(new Vector3(Mathf.Sign(mid.x) * 7.8f, 0f, Mathf.Sign(mid.z) * 8.5f));
                p = DetailSink.Inverse(frame).MultiplyPoint3x4(new Vector3(p.x, h.Size.y * 0.5f, p.z));
                if (p.z < -0.3f && p.z > -2f && Free(p.x, p.z, 0.4f)) Set(p.x, p.z, new Vector2(0.23f, 0.38f), 0.036f, 5, false, 47);
            }
        }

        /// <summary>Filled joint: a dark strip 3 mm high whose edges wander.</summary>
        private static void Joint(DetailSink s, Vector3 a, Vector3 b, float width, int seed)
        {
            Vector3 d = b - a; float len = d.magnitude; d = d / len;
            Vector3 x = Vector3.Cross(Vector3.up, d);
            const int Parts = 6;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || width < s.Error(l) * 0.8f) continue;
                int k = l == 0 ? Parts : l == 1 ? 3 : 1;
                Vector3 P(int i, float side)
                {
                    int j = i * (Parts / k);
                    var r = new DetailRng(seed, j * 2 + (side > 0f ? 1 : 0));
                    return a + d * (len * j / Parts) + x * (side * width * 0.5f * r.Range(0.75f, 1.35f)) + Vector3.up * 0.003f;
                }
                for (int i = 0; i < k; i++) s.Quad(P(i, -1f), P(i, 1f), P(i + 1, 1f), P(i + 1, -1f), Vector3.up);
            }
        }

        // ------------------------------------------------------------------------------------------------ open ground

        /// <summary>Manholes and the joints between slabs where people fight; only on ground that is free.</summary>
        private static void Open(DetailHost h, DetailMap map, DetailSink s)
        {
            var r = new DetailRng(h.Seed);
            float top = h.Size.y * 0.5f;
            bool road = h.Has("Asphalt");
            const float Play = 23f;
            bool Free(Vector3 w, float size)
            {
                if (Mathf.Abs(w.x) > Play || Mathf.Abs(w.z) > Play) return false;
                return Mathf.Abs(map.FloorAt(w + Vector3.up * 0.1f) - w.y) < 0.01f && !map.Indoor(w + Vector3.up, out _) && !map.Blocked(new Bounds(w + Vector3.up * 0.55f, new Vector3(size, 0.9f, size)), h);
            }
            int want = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(h.Size.x, Play * 2f) * Mathf.Min(h.Size.z, Play * 2f) / 420f), 1, 4), have = 0;
            var done = new List<Vector3>();
            for (int i = 0; i < 60 && have < want; i++)
            {
                Vector3 p = new Vector3(r.Range(-0.5f, 0.5f) * h.Size.x, top, r.Range(-0.5f, 0.5f) * h.Size.z), w = h.World(p);
                bool ok = Free(w, 1.3f);
                foreach (var o in done) if ((o - w).magnitude < 11f) ok = false;
                if (!ok) continue;
                done.Add(w); have++;
                s.At = DetailSink.Matrix(p, Quaternion.AngleAxis(r.Range(-8f, 8f), Vector3.up));
                Manhole(s, r.Int(0, 99999), road);
            }
            if (road) { Repairs(h, map, s, done, Free); return; }
            // slabs of 5 m: their joints, in the middle of the map only
            const float Slab = 5f, Near = 10f;
            s.At = Matrix4x4.identity;
            for (int axis = 0; axis < 2; axis++)
                for (float u = -Near; u <= Near; u += Slab)
                    for (float v = -Near; v < Near; v += 2.5f)
                    {
                        Vector3 A(float t) => axis == 0 ? new Vector3(u + 0.6f, 0f, v + t) : new Vector3(v + t, 0f, u + 0.6f);
                        Vector3 w0 = A(0f), w1 = A(2.5f), wm = A(1.25f);
                        w0.y = w1.y = wm.y = h.World(new Vector3(0f, top, 0f)).y;
                        Vector3 l0 = h.Local(w0), l1 = h.Local(w1);
                        if (!In(l0) || !In(l1) || !Free(w0, 0.1f) || !Free(w1, 0.1f) || !Free(wm, 0.1f)) continue;
                        s.Begin(DetailMat.DarkMetal, false, 40f);
                        Joint(s, l0, l1, 0.017f, DetailRng.Hash(h.Seed, Mathf.RoundToInt(u * 40f) * 1000 + Mathf.RoundToInt(v * 10f) * 2 + axis));
                        s.End();
                    }
            bool In(Vector3 p) => Mathf.Abs(p.x) < h.Size.x * 0.5f - 0.1f && Mathf.Abs(p.z) < h.Size.z * 0.5f - 0.1f;
        }

        /// <summary>Cast cover in its frame, round or of two leaves, with the repair of the ground round it; all of it under 1 cm.</summary>
        private static void Manhole(DetailSink s, int seed, bool road)
        {
            var r = new DetailRng(seed);
            bool round = road ? r.Chance(0.75f) : r.Chance(0.5f), dark = r.Chance(0.33f);
            float yaw = round && road ? r.Range(0f, 360f) : r.Range(-4f, 4f);
            Matrix4x4 at = s.At, turned = at * DetailSink.Matrix(Vector3.zero, Quaternion.AngleAxis(yaw, Vector3.up));
            s.At = turned;
            Surround(s, seed, road, round);
            // the cover and its frame are one dark cast iron; only the thin seating ring outside has rusted
            var ring = dark ? DetailMat.DarkMetal : DetailMat.Rust;
            if (round)
            {
                s.Begin(DetailMat.DarkMetal);
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    s.Mat(ring);
                    if (l < 2) Bands(s, l == 0 ? 32 : 16, 0.4f, 0.002f, 0.39f, 0.0088f, 0.375f, 0.0088f);
                    s.Mat(DetailMat.DarkMetal);
                    if (l < 2) Bands(s, l == 0 ? 32 : 16, 0.375f, 0.0088f, 0.334f, 0.0088f, 0.333f, 0.0012f);
                    else if (l == 2) Bands(s, 12, 0.392f, 0.0088f, 0.327f, 0.0088f);
                }
                s.Mat(DetailMat.DarkMetal);
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    if (l == 0) { Bands(s, 32, 0.3345f, 0.0012f, 0.32f, 0.0012f); Bands(s, 32, 0.327f, 0.0012f, 0.327f, 0.0055f, 0.325f, 0.0078f, 0.291f, 0.0078f, 0.289f, 0.0045f, 0f, 0.0045f); }
                    else if (l == 1) { Bands(s, 16, 0.334f, 0.0012f, 0.32f, 0.0012f); Bands(s, 16, 0.327f, 0.0012f, 0.327f, 0.0078f, 0.291f, 0.0078f, 0.289f, 0.0045f, 0f, 0.0045f); }
                    else Bands(s, l == 2 ? 12 : 8, l == 2 ? 0.327f : 0.39f, 0.007f, 0f, 0.007f);
                }
                s.End();
                s.Begin(DetailMat.DarkMetal, false, 18f);
                // the badge in the middle with its two bars
                for (int l = 0; l < 2; l++)
                    if (s.Level(l))
                    {
                        Disc(s, 0.092f, 0.0045f, 0.0076f, l == 0 ? 24 : 12);
                        for (int k = -1; k <= 1; k += 2) DetailKit.One(s, l, new Vector3(0f, 0.0082f, k * 0.027f), new Vector3(0.11f, 0.0018f, 0.016f), Quaternion.identity, DetailKit.Faces.Bottom);
                    }
                Checker(s, ref r, 0.107f, 0.281f, false);
                s.Mat(DetailMat.DarkMetal);
                for (int k = -1; k <= 1; k += 2)
                {
                    // keyways: a dark hole with a lip and the pin the key hooks under
                    if (s.Level(0))
                    {
                        s.Mat(DetailMat.DarkMetal);
                        Flat(s, k * 0.307f - 0.012f, -0.035f, k * 0.307f + 0.012f, 0.035f, 0.0081f);
                        s.Mat(DetailMat.DarkMetal);
                        RectAt(s, new Vector3(k * 0.307f, 0f, 0f), 0.012f, 0.035f, 0.017f, 0.04f, 0.0091f, 0.0078f);
                        DetailKit.One(s, 0, new Vector3(k * 0.307f, 0.0085f, 0f), new Vector3(0.025f, 0.0012f, 0.011f), Quaternion.identity, DetailKit.Faces.Bottom);
                        s.Mat(DetailMat.DarkMetal);
                    }
                }
                s.End();
            }
            else
            {
                s.Begin(DetailMat.DarkMetal);
                for (int l = 0; l < 4 && l < s.Levels; l++)
                    if (s.Level(l))
                    {
                        s.Mat(DetailMat.DarkMetal);
                        RectFrame(s, 0.305f, 0.305f, 0.353f, 0.353f, 0.0088f, 0f, 0.0088f, l < 2 ? 0.0012f : 0.0088f);
                        s.Mat(ring);
                        RectFrame(s, 0.353f, 0.353f, 0.375f, 0.375f, 0.0088f, 0.012f, 0.002f, 0.0088f);
                    }
                s.Mat(DetailMat.DarkMetal);
                for (int l = 0; l < 2; l++) if (s.Level(l)) Flat(s, -0.305f, -0.305f, 0.305f, 0.305f, 0.0012f);
                s.Mat(DetailMat.DarkMetal);
                const float H = 0.3f, Y = 0.0048f, Gap = 0.004f;
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    if (l >= 3) { Flat(s, -H, -H, H, H, Y); continue; }
                    // two leaves, split along the diagonal
                    s.Tri(new Vector3(-H + Gap, Y, -H), new Vector3(H, Y, -H), new Vector3(H, Y, H - Gap), Vector3.up);
                    s.Tri(new Vector3(-H, Y, -H + Gap), new Vector3(H - Gap, Y, H), new Vector3(-H, Y, H), Vector3.up);
                    if (l < 2) RectFrame(s, H - 0.035f, H - 0.035f, H, H, 0.0078f, 0.002f, Y, Y);
                }
                s.End();
                s.Begin(DetailMat.DarkMetal, false, 18f);
                Checker(s, ref r, 0f, 0.262f, true);
                s.Mat(DetailMat.DarkMetal);
                if (s.Level(0))
                {
                    s.Mat(DetailMat.DarkMetal);
                    for (int k = 0; k < 4; k++) { float x = (k & 1) * 0.38f - 0.19f, z = (k & 2) == 0 ? -0.283f : 0.283f; Flat(s, x - 0.015f, z - 0.007f, x + 0.015f, z + 0.007f, 0.0083f); }
                }
                s.End();
            }
            s.At = at;
        }

        /// <summary>Rings round the middle through pairs of radius and height, from outside to inside; radius 0 closes.</summary>
        private static void Bands(DetailSink s, int sides, params float[] rh)
        {
            for (int i = 0; i + 3 < rh.Length; i += 2)
                for (int k = 0; k < sides; k++)
                {
                    float a0 = k * Mathf.PI * 2f / sides, a1 = (k + 1) * Mathf.PI * 2f / sides, m = (a0 + a1) * 0.5f;
                    Vector3 P(float a, int j) => new Vector3(Mathf.Cos(a) * rh[j], rh[j + 1], Mathf.Sin(a) * rh[j]);
                    // outward and up of the line from the one pair to the next
                    float dr = rh[i + 2] - rh[i], dy = rh[i + 3] - rh[i + 1];
                    Vector3 n = new Vector3(Mathf.Cos(m) * dy, -dr, Mathf.Sin(m) * dy);
                    if (rh[i + 2] <= 0f) s.Tri(P(a0, i), P(a1, i), P(a0, i + 2), n); else s.Quad(P(a0, i), P(a1, i), P(a1, i + 2), P(a0, i + 2), n);
                }
        }

        /// <summary>A low round boss with a sloped edge.</summary>
        private static void Disc(DetailSink s, float radius, float from, float top, int sides)
        {
            Vector3 P(int k, float rad, float y) { float a = k * Mathf.PI * 2f / sides; return new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad); }
            for (int k = 0; k < sides; k++)
            {
                s.Tri(new Vector3(0f, top, 0f), P(k, radius - 0.003f, top), P(k + 1, radius - 0.003f, top), Vector3.up);
                Vector3 n = P(k, 1f, 0f) + P(k + 1, 1f, 0f) + Vector3.up * 1.2f;
                s.Quad(P(k, radius, from), P(k + 1, radius, from), P(k + 1, radius - 0.003f, top), P(k, radius - 0.003f, top), n);
            }
        }

        private static void RectAt(DetailSink s, Vector3 c, float ix, float iz, float ox, float oz, float top, float low)
        {
            Matrix4x4 at = s.At;
            s.At = at * DetailSink.Matrix(c, Quaternion.identity);
            RectFrame(s, ix, iz, ox, oz, top, 0.002f, low, low);
            s.At = at;
        }

        /// <summary>Raised square blocks on a grid of 52 mm, between two radii or in the square clear of the diagonal; some worn down.</summary>
        private static void Checker(DetailSink s, ref DetailRng r, float inner, float outer, bool square)
        {
            const float H = 0.017f, From = 0.0045f, Pitch = 0.052f;
            // where the wheels run the black is gone from a few blocks, all in one patch
            float turn = r.Range(0f, 6.28f), wearX = Mathf.Cos(turn) * outer * 0.6f, wearZ = Mathf.Sin(turn) * outer * 0.6f;
            for (int i = -6; i < 6; i++)
                for (int j = -6; j < 6; j++)
                {
                    float x = (i + 0.5f) * Pitch, z = (j + 0.5f) * Pitch, ax = Mathf.Abs(x), az = Mathf.Abs(z);
                    if (square) { if (Mathf.Max(ax, az) + H > outer || Mathf.Abs(x - z) < 0.035f) continue; }
                    else if (new Vector2(ax + H, az + H).magnitude > outer || new Vector2(Mathf.Max(0f, ax - H), Mathf.Max(0f, az - H)).magnitude < inner) continue;
                    bool worn = r.Chance(new Vector2(x - wearX, z - wearZ).magnitude < 0.1f ? 0.55f : 0.012f);
                    float top = r.Chance(0.07f) ? 0.0056f : 0.0095f;
                    // a worn top has lost its black and shows rust
                    s.Mat(worn ? DetailMat.Rust : DetailMat.DarkMetal);
                    Vector3 P(int k, float h, float y) => new Vector3(x + (k == 0 || k == 3 ? -h : h), y, z + (k < 2 ? -h : h));
                    for (int l = 0; l < 2; l++)
                    {
                        if (!s.Level(l)) continue;
                        float t = l == 0 ? H - 0.003f : H;
                        s.Quad(P(0, t, top), P(1, t, top), P(2, t, top), P(3, t, top), Vector3.up);
                        if (l > 0) continue;
                        for (int k = 0; k < 4; k++)
                            s.Quad(P(k, H, From), P(k + 1 & 3, H, From), P(k + 1 & 3, t, top), P(k, t, top), (k == 0 ? Vector3.back : k == 1 ? Vector3.right : k == 2 ? Vector3.forward : Vector3.left) + Vector3.up);
                    }
                }
        }

        /// <summary>On the road a ring of bitumen and cracks from the frame; on a floor a collar of newer concrete with broken corners.</summary>
        private static void Surround(DetailSink s, int seed, bool road, bool round)
        {
            var r = new DetailRng(seed, 3);
            const int N = 20;
            // a point of the outline at angle k, on a circle or a square of the given half size
            Vector3 P(int k, float size, float y)
            {
                float a = k * Mathf.PI * 2f / N, c = Mathf.Cos(a), z = Mathf.Sin(a), m = round ? 1f : 1f / Mathf.Max(Mathf.Abs(c), Mathf.Abs(z));
                return new Vector3(c * size * m, y, z * size * m);
            }
            if (road)
            {
                var ring = new List<Vector3>(N * 2);
                float far = round ? 0.49f : 0.465f, wave = r.Range(0f, 6.28f);
                for (int k = 0; k < N * 2; k++) ring.Add((P(k / 2, 1f, 0f) + P((k + 1) / 2, 1f, 0f)) * 0.5f * (far + 0.018f * Mathf.Sin(wave + k * 0.47f) + r.Range(-0.008f, 0.008f)) + Vector3.up * 0.0022f);
                s.Begin(DetailMat.DarkMetal, false, 40f);
                Ribbon(s, ring, 0.028f, seed + 5, true);
                int cracks = r.Int(2, 4);
                float turn = r.Range(0f, 6.28f);
                for (int i = 0; i < cracks; i++)
                {
                    float a = turn + i * 6.28f / cracks + r.Range(-0.5f, 0.5f);
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), from = d * 0.392f + Vector3.up * 0.0018f;
                    Ribbon(s, Wander(from, from + d * r.Range(0.3f, 0.6f), 0.07f, 0.035f, seed + 9 + i), r.Range(0.009f, 0.014f), seed + 11 + i, false);
                }
                s.End();
                return;
            }
            var edge = new Vector3[N];
            for (int k = 0; k < N; k++) edge[k] = P(k, (round ? 0.5f : 0.49f) + r.Range(-0.022f, 0.022f), 0.0032f);
            // two corners have broken away
            int gone = r.Int(0, N);
            edge[gone] *= 0.86f; edge[(gone + 7 + r.Int(0, 6)) % N] *= 0.85f;
            float hole = round ? 0.392f : 0.37f;
            s.Begin(DetailMat.Concrete);
            for (int l = 0; l < 3 && l < s.Levels; l++)
                if (s.Level(l))
                    for (int k = 0; k < N; k += l * 2 + 1)
                    {
                        int e = (k + l * 2 + 1) % N;
                        Vector3 a = P(k, hole, 0.0032f), b = P(e, hole, 0.0032f);
                        s.Tri(a, edge[k], edge[e], Vector3.up); s.Tri(a, edge[e], b, Vector3.up);
                    }
            s.End();
            s.Begin(DetailMat.DarkMetal, false, 40f);
            // the joint round the collar is fine and has filled up here and there
            int first = r.Int(0, N);
            for (int run = 0, k = 0; run < 3 && k < N; run++)
            {
                int length = r.Int(3, 6);
                var line = new List<Vector3>(length + 1);
                for (int j = 0; j <= length; j++) line.Add(edge[(first + k + j) % N] + Vector3.up * 0.0006f);
                Ribbon(s, line, 0.005f, seed + 5 + run, false);
                k += length + r.Int(1, 3);
            }
            float w = r.Range(0f, 6.28f);
            Vector3 dir = new Vector3(Mathf.Cos(w), 0f, Mathf.Sin(w)), start = dir * 0.39f + Vector3.up * 0.004f;
            Ribbon(s, Wander(start, dir * 0.54f + Vector3.up * 0.004f, 0.04f, 0.02f, seed + 9), 0.008f, seed + 11, false);
            s.End();
        }

        /// <summary>Repairs of the road: seals round four patches and eight filled cracks, away from the manholes and the kerbs.</summary>
        private static void Repairs(DetailHost h, DetailMap map, DetailSink s, List<Vector3> holes, Func<Vector3, float, bool> free)
        {
            var r = new DetailRng(h.Seed, 11);
            float top = h.Size.y * 0.5f;
            var made = new List<Vector3>(holes);
            s.At = Matrix4x4.identity;
            int patches = 0, cracks = 0;
            for (int i = 0; i < 400 && (patches < 4 || cracks < 8); i++)
            {
                bool patch = patches < 4;
                Vector3 p = new Vector3(r.Range(-21f, 21f), top + 0.0022f, r.Range(-21f, 21f));
                // most of them in the two streets
                if (r.Chance(0.5f)) p.x = r.Range(-5.5f, 5.5f); else p.z = r.Range(-5.5f, 5.5f);
                Vector3 w = h.World(p);
                Vector3 along = Mathf.Abs(w.x) < 7f ? h.Local(w + Vector3.forward) - h.Local(w) : h.Local(w + Vector3.right) - h.Local(w);
                // each patch has its own shape: a big one, a long trench, a small square one, one across the lane
                float hz = patch ? (patches == 0 ? 0.95f : patches == 1 ? 1.55f : patches == 2 ? 0.36f : 0.42f) * r.Range(0.88f, 1.12f) : r.Range(0.6f, 1.7f);
                float hx = patch ? (patches == 0 ? 0.68f : patches == 1 ? 0.24f : patches == 2 ? 0.33f : 0.92f) * r.Range(0.88f, 1.12f) : 0.3f;
                if (patch) along = Quaternion.AngleAxis(r.Range(3f, 12f) * (r.Chance(0.5f) ? 1f : -1f), Vector3.up) * along;
                Vector3 across = Vector3.Cross(Vector3.up, along);
                bool ok = true;
                foreach (var o in made) ok &= (o - w).magnitude > hz + 1.2f;
                for (int k = 0; k < 4 && ok; k++) ok = free(h.World(p + across * ((k & 1) == 0 ? -hx : hx) + along * (k < 2 ? -hz : hz)), 0.3f);
                if (!ok) continue;
                made.Add(w);
                int seed = DetailRng.Hash(h.Seed, 300 + i);
                if (patch)
                {
                    Seal(s, p, across, along, hx, hz, patches, seed);
                    patches++;
                }
                else
                {
                    cracks++;
                    var line = new List<Vector3> { p - along * hz };
                    var q = new DetailRng(seed);
                    float turn = q.Range(-25f, 25f);
                    for (float t = 0.2f; t < hz * 2f; t += 0.2f)
                    {
                        turn = Mathf.Clamp(turn + q.Range(-35f, 35f), -45f, 45f);
                        line.Add(line[line.Count - 1] + Quaternion.AngleAxis(turn, Vector3.up) * along * 0.2f);
                    }
                    s.Begin(DetailMat.DarkMetal, false, 40f);
                    Ribbon(s, line, q.Range(0.016f, 0.028f), seed + 1, false);
                    if (q.Chance(0.5f))
                    {
                        Vector3 a = line[line.Count / 2], d = Quaternion.AngleAxis(q.Chance(0.5f) ? 55f : -55f, Vector3.up) * along;
                        Ribbon(s, Wander(a, a + d * q.Range(0.3f, 0.7f), 0.12f, 0.035f, seed + 2), 0.015f, seed + 3, false);
                    }
                    s.End();
                }
            }
        }

        /// <summary>The bitumen run round a repair: round corners, its width uneven with a few blobs; on every second one a side
        /// has come off, whole or in part. Filled cracks run off a corner or two.</summary>
        private static void Seal(DetailSink s, Vector3 p, Vector3 across, Vector3 along, float hx, float hz, int nth, int seed)
        {
            var q = new DetailRng(seed);
            float round = q.Range(0.12f, 0.18f);
            var line = new List<Vector2>(64);
            var side = new List<int>(64);
            for (int c = 0; c < 4; c++)
            {
                // corner c, then the straight run to the next
                float sx = c == 0 || c == 3 ? -1f : 1f, sz = c < 2 ? -1f : 1f;
                var mid = new Vector2(sx * (hx - round), sz * (hz - round));
                for (int k = 0; k <= 3; k++)
                {
                    float a = (180f + c * 90f + k * 30f) * Mathf.Deg2Rad;
                    line.Add(mid + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * round); side.Add(-1);
                }
                Vector2 from = line[line.Count - 1], to = c == 0 ? new Vector2(hx - round, -hz) : c == 1 ? new Vector2(hx, hz - round) : c == 2 ? new Vector2(-hx + round, hz) : new Vector2(-hx, -hz + round);
                int m = Mathf.Max(2, Mathf.RoundToInt((to - from).magnitude / 0.22f));
                Vector2 d = (to - from).normalized, out0 = new Vector2(d.y, -d.x);
                for (int k = 1; k < m; k++) { line.Add(Vector2.Lerp(from, to, k / (float)m) + out0 * q.Range(-0.012f, 0.012f)); side.Add(c); }
            }
            int n = line.Count;
            // the stretch that is gone
            int gone = q.Int(0, 4), start = 0, count = n;
            bool closed = (nth & 1) == 0;
            if (!closed)
            {
                int i0 = side.IndexOf(gone), i1 = side.LastIndexOf(gone);
                if (nth % 4 == 3) { int cut = (i1 - i0) / 4; i0 += cut; i1 -= cut; }
                start = (i1 + 1) % n;
                count = n - (i1 - i0 + 1);
            }
            var path = new List<Vector3>(count);
            var wide = new float[count];
            for (int k = 0; k < count; k++)
            {
                Vector2 v = line[(start + k) % n];
                path.Add(p + across * v.x + along * v.y);
                wide[k] = q.Range(0.022f, 0.046f);
            }
            // overbanding: the man with the lance stood still here and there
            for (int k = 0; k < 4; k++) { int at = q.Int(1, count - 2); wide[at] = q.Range(0.075f, 0.11f); wide[at + 1] = wide[at] * 0.7f; }
            s.Begin(DetailMat.DarkMetal, false, 40f);
            Ribbon(s, path, 0.034f, seed + 1, closed, wide);
            int cracks = q.Int(1, 3), corner = q.Int(0, 4);
            for (int k = 0; k < cracks; k++, corner = (corner + 2) & 3)
            {
                float sx = corner == 0 || corner == 3 ? -1f : 1f, sz = corner < 2 ? -1f : 1f;
                Vector3 from = p + across * (sx * (hx - round * 0.5f)) + along * (sz * (hz - round * 0.5f));
                Vector3 way = (across * sx * q.Range(0.4f, 1.2f) + along * sz * q.Range(0.4f, 1.2f)).normalized;
                Ribbon(s, Wander(from, from + way * q.Range(0.35f, 0.8f), 0.09f, 0.03f, seed + 4 + k), q.Range(0.012f, 0.018f), seed + 6 + k, false);
            }
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ dock

        /// <summary>Front of the loading dock: dented steel angle with splice plates, rub strips beside the bumpers, step pockets,
        /// weep pipes, a kicker along the foot and the joints of the slab.</summary>
        private static void Dock(DetailHost h, DetailMap map, DetailSink s)
        {
            float len = h.Length, high = h.Height, face = h.Thick * 0.5f;
            var m = h.WallSpace;
            Vector3 W(float z) => h.World(m.MultiplyPoint3x4(new Vector3(len * 0.5f, high * 0.5f, z)));
            // the bumpers are on the front
            float side = 1f;
            foreach (var o in map.Hosts) if (Is(o, "Bumper") && (o.Centre - W(-face)).sqrMagnitude < (o.Centre - W(face)).sqrMagnitude && o.Path.Contains("Dock")) { side = -1f; break; }
            s.At = side > 0f ? m : m * DetailSink.Matrix(new Vector3(len, 0f, 0f), Vector3.left, Vector3.up, Vector3.back);
            var r = new DetailRng(h.Seed);
            int n = Mathf.RoundToInt(len / 3f);
            float w = len / n;
            // where things stand along the front
            var back = DetailSink.Inverse(s.At);
            float Along(Vector3 world) => back.MultiplyPoint3x4(h.Local(world)).x;
            var strips = new List<float>();
            foreach (var o in map.Hosts)
                if (Is(o, "Bumper") && o.Path.Contains("Dock"))
                    for (int e = -1; e <= 1; e += 2) { float x = Along(o.Centre) + e * 0.42f; if (x > 0.1f && x < len - 0.1f) strips.Add(x); }
            var pockets = new List<float>();
            for (int e = -1; e <= 1; e += 2) { float x = Along(new Vector3(e * 6.4f, h.Centre.y, h.Centre.z)); if (x > 0.3f && x < len - 0.3f) pockets.Add(x); }
            bool Near(float x, float by) { foreach (float a in strips) if (Mathf.Abs(x - a) < by) return true; foreach (float a in pockets) if (Mathf.Abs(x - a) < by + 0.12f) return true; return false; }
            float line = high - 0.052f;

            for (int i = 0; i < n; i++)
            {
                float x = (i + 0.5f) * w, x0 = i * w, x1 = x0 + w;
                var q = new DetailRng(h.Seed, 20 + i);
                // the angle, bent in where something hit it
                s.Begin(DetailMat.Rust);
                float tilt = r.Range(-0.08f, 0.08f), dw = q.Range(0.25f, 0.4f), dx = q.Range(x0 + 0.4f, x1 - 0.4f - dw), bend = q.Range(0.6f, 1.2f) * (q.Chance(0.5f) ? 1f : -1f);
                bool dent = q.Chance(0.75f);
                for (int l = 0; l < 3 && l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    if (dent && l < 2)
                    {
                        DetailKit.One(s, l, new Vector3((x0 + 0.003f + dx) * 0.5f, line, face + 0.004f), new Vector3(dx - x0 - 0.003f, 0.1f, 0.012f), Quaternion.identity, DetailKit.Faces.Back);
                        DetailKit.One(s, l, new Vector3(dx + dw * 0.5f, line - 0.003f, face + 0.001f), new Vector3(dw + 0.004f, 0.099f, 0.012f), Quaternion.AngleAxis(bend, Vector3.forward), DetailKit.Faces.Back);
                        DetailKit.One(s, l, new Vector3((dx + dw + x1 - 0.003f) * 0.5f, line, face + 0.004f), new Vector3(x1 - 0.003f - dx - dw, 0.1f, 0.012f), Quaternion.identity, DetailKit.Faces.Back);
                    }
                    else DetailKit.One(s, l, new Vector3(x, line, face + 0.004f), new Vector3(w - 0.006f, 0.1f, 0.012f), Quaternion.AngleAxis(tilt, Vector3.forward), DetailKit.Faces.Back);
                }
                for (int l = 3; l < s.Levels; l++) if (s.Level(l)) Front(s, x0 + 0.003f, high - 0.102f, x1 - 0.003f, high - 0.002f, face + 0.01f);
                // the shadow under its toe
                s.Mat(DetailMat.DarkMetal);
                for (int l = 0; l < 3; l++) if (s.Level(l)) Front(s, x0 + 0.003f, high - 0.108f, x1 - 0.003f, high - 0.103f, face + 0.003f);
                s.End();
                s.Begin(DetailMat.Rust, false, 25f);
                for (int k = 0; k < 4; k++) DetailKit.Bolt(s, new Vector3(x + (k - 1.5f) * w * 0.25f, high - 0.055f, face + 0.01f), Vector3.forward, 0.02f, true, 0f, r.Next());
                s.End();
                if (i > 0)
                {
                    // splice plate over the joint of two angles
                    s.Begin(DetailMat.Rust, false, 14f);
                    DetailKit.Box(s, new Vector3(x0, line - 0.002f, face + 0.012f), new Vector3(0.12f, 0.082f, 0.007f), 0.002f, DetailKit.Faces.Back);
                    for (int e = -1; e <= 1; e += 2) DetailKit.Bolt(s, new Vector3(x0 + e * 0.032f, line - 0.002f, face + 0.0155f), Vector3.forward, 0.016f, false, 0f, q.Next());
                    s.End();
                    s.Begin(DetailMat.DarkMetal, false, 40f);
                    VJoint(s, x0, 0.1f, high - 0.113f, face);
                    s.End();
                }
                s.Begin(DetailMat.DarkMetal, false, 14f);
                for (int k = 0; k < 4; k++)
                {
                    float hx = x + ((k & 1) * 2 - 1) * w * 0.25f, turn = r.Next();
                    if (!Near(hx, 0.09f)) TieHole(s, new Vector3(hx, k < 2 ? 0.3f : 0.85f, face), turn, q.Chance(0.16f));
                }
                s.End();
                // weep pipe
                float wx = x0 + 0.9f;
                while (Near(wx, 0.2f)) wx += 0.25f;
                s.Begin(DetailMat.DarkMetal, false, 14f);
                var at = new Vector3(wx, 0.19f, face);
                DetailKit.Lathe(s, at, Vector3.forward, new[] { new Vector2(0.0375f, 0f), new Vector2(0.0375f, 0.018f), new Vector2(0.031f, 0.018f), new Vector2(0.031f, 0.002f) }, 12);
                DetailKit.Lathe(s, at + Vector3.forward * 0.001f, Vector3.forward, new[] { new Vector2(0.032f, 0f), new Vector2(0f, 0.001f) }, 10);
                s.End();
                // kicker along the foot
                s.Begin(DetailMat.Concrete, false, 36f);
                Haunch(s, x0 + 0.005f, x1 - 0.005f, face, q.Chance(0.5f), DetailRng.Hash(h.Seed, 80 + i));
                s.End();
            }
            // rub strips of steel beside each bumper
            foreach (float x in strips)
            {
                s.Begin(DetailMat.Rust, false, 36f);
                var q = new DetailRng(h.Seed, (int)(x * 97f));
                for (int l = 0; l < 3 && l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    const float Hx = 0.04f, Y0 = 0.35f, Y1 = 1.05f, C = 0.022f, Z = 0.011f;
                    if (l == 2) { Front(s, x - Hx, Y0, x + Hx, Y1, face + Z); continue; }
                    var p = new[] { new Vector2(x - Hx + C, Y0), new Vector2(x + Hx - C, Y0), new Vector2(x + Hx, Y0 + C), new Vector2(x + Hx, Y1 - C), new Vector2(x + Hx - C, Y1), new Vector2(x - Hx + C, Y1), new Vector2(x - Hx, Y1 - C), new Vector2(x - Hx, Y0 + C) };
                    Vector3 P(int k, float z) => new Vector3(p[k & 7].x, p[k & 7].y, z);
                    for (int k = 1; k < 7; k++) s.Tri(P(0, face + Z), P(k, face + Z), P(k + 1, face + Z), Vector3.forward);
                    for (int k = 0; k < 8; k++)
                    {
                        Vector2 d = p[(k + 1) & 7] - p[k];
                        s.Quad(P(k, face), P(k + 1, face), P(k + 1, face + Z), P(k, face + Z), new Vector3(d.y, -d.x, 0f));
                    }
                }
                s.Mat(DetailMat.DarkMetal);
                for (int k = 0; k < 3; k++) FlatDisc(s, new Vector3(x + q.Range(-0.004f, 0.004f), 0.43f + k * 0.27f, face + 0.012f), Vector3.forward, 0.015f);
                s.End();
            }
            // foot holds in the face: an arched steel lining round the dark, a worn tread at its foot
            foreach (float x in pockets)
                for (int k = 0; k < 2; k++)
                {
                    float y = 0.3f + k * 0.35f;
                    s.Begin(DetailMat.DarkMetal, false, 36f);
                    for (int l = 0; l < 3 && l < s.Levels; l++)
                    {
                        if (!s.Level(l)) continue;
                        if (l == 2) { s.Mat(DetailMat.DarkMetal); Front(s, x - 0.12f, y, x + 0.12f, y + 0.13f, face + 0.004f); continue; }
                        int parts = l == 0 ? 8 : 4;
                        // the arch: straight jambs and half an ellipse over them
                        Vector3 A(int i, float grow, float z) { float t = Mathf.PI * i / parts; return new Vector3(x + Mathf.Cos(t) * (0.115f + grow), y + 0.05f + Mathf.Sin(t) * (0.085f + grow), face + z); }
                        Vector3 Low(float side, float grow, float z) => new Vector3(x + side * (0.115f + grow), y, face + z);
                        s.Mat(DetailMat.DarkMetal);
                        var mid = new Vector3(x, y, face + 0.0015f);
                        for (int i = 0; i < parts; i++) s.Tri(mid, A(i, 0f, 0.0015f), A(i + 1, 0f, 0.0015f), Vector3.forward);
                        s.Tri(mid, Low(1f, 0f, 0.0015f), A(0, 0f, 0.0015f), Vector3.forward); s.Tri(mid, A(parts, 0f, 0.0015f), Low(-1f, 0f, 0.0015f), Vector3.forward);
                        s.Mat(DetailMat.Rust);
                        // from the end of one jamb over the arch to the other
                        Vector3 R(int i, float grow, float z) => i < 0 ? Low(1f, grow, z) : i > parts ? Low(-1f, grow, z) : A(i, grow, z);
                        for (int i = -1; i <= parts; i++)
                        {
                            Vector3 o = (R(i, 0.01f, 0f) + R(i + 1, 0.01f, 0f)) * 0.5f - new Vector3(x, y + 0.05f, face);
                            o.z = 0f;
                            s.Quad(R(i, 0f, 0.022f), R(i + 1, 0f, 0.022f), R(i + 1, 0.018f, 0.022f), R(i, 0.018f, 0.022f), Vector3.forward);
                            s.Quad(R(i, 0.026f, 0f), R(i + 1, 0.026f, 0f), R(i + 1, 0.018f, 0.022f), R(i, 0.018f, 0.022f), o.normalized + Vector3.forward);
                            s.Quad(R(i, 0f, 0.0015f), R(i + 1, 0f, 0.0015f), R(i + 1, 0f, 0.022f), R(i, 0f, 0.022f), -o.normalized);
                        }
                    }
                    s.End();
                    s.Begin(DetailMat.Rust, false, 14f);
                    DetailKit.Box(s, new Vector3(x, y - 0.012f, face + 0.0145f), new Vector3(0.29f, 0.026f, 0.029f), 0.007f, DetailKit.Faces.Back);
                    s.End();
                }
        }

        /// <summary>Dock bumper of rubber slices on two tie rods between steel end angles. Its box is the collider; the back is at the dock.</summary>
        private static void Bumper(DetailHost h, DetailMap map, DetailSink s)
        {
            var r = new DetailRng(h.Seed);
            float x = h.Size.x * 0.5f, y = h.Size.y * 0.5f, z = h.Size.z * 0.5f, back = 1f;
            foreach (var o in map.Near(h.World(new Vector3(0f, 0f, -z)), 0.12f)) if (Is(o, "Platform")) back = -1f;
            Quaternion q = Quaternion.AngleAxis(back < 0f ? 0f : 180f, Vector3.up);
            s.At = DetailSink.Matrix(Vector3.zero, q);
            // from here on +z is away from the dock
            float half = x - 0.045f;
            // the end angles wrap over the front of the outer slices; all of it stays inside the box of the collider
            const float Wrap = 0.04f;
            float lip = z - 0.022f;
            s.Begin(DetailMat.Rust);
            for (int i = -1; i <= 1; i += 2)
            {
                // end angle: the flange beside the rubber, the leg over its front and the lug against the wall
                DetailKit.Box(s, new Vector3(i * (half + 0.003f), 0f, (-z + lip + 0.009f) * 0.5f), new Vector3(0.006f, y * 2f, z + lip + 0.009f), 0.0015f, DetailKit.Faces.Back);
                for (int l = 0; l < 2; l++) DetailKit.One(s, l, new Vector3(i * (half - Wrap * 0.5f), 0f, lip + 0.0045f), new Vector3(Wrap, y * 2f, 0.009f), Quaternion.identity, DetailKit.Faces.Back);
                DetailKit.Box(s, new Vector3(i * (half + 0.025f), 0f, -z + 0.004f), new Vector3(0.038f, y * 2f, 0.008f), 0.0015f, DetailKit.Faces.Back);
            }
            s.End();
            s.Begin(DetailMat.Rust, false, 40f);
            for (int i = -1; i <= 1; i += 2)
                for (int k = -1; k <= 1; k += 2)
                {
                    DetailKit.Bolt(s, new Vector3(i * (half - Wrap * 0.5f), k * 0.17f, lip + 0.009f), Vector3.forward, 0.017f, true, 0f, i * k * 0.4f);
                    DetailKit.Bolt(s, new Vector3(i * (half + 0.025f), k * 0.23f, -z + 0.008f), Vector3.forward, 0.017f, true, 0.004f, i + k * 0.7f);
                }
            s.End();
            // the slices, each its own width, face and height; one or two have lost a lower corner
            const int Slices = 20;
            const float Gap = 0.0035f;
            var wide = new float[Slices];
            float sum = 0f;
            for (int i = 0; i < Slices; i++) sum += wide[i] = r.Range(0.016f, 0.024f);
            float fit = (half * 2f - Gap * (Slices - 1)) / sum;
            int torn = r.Int(2, 9), torn2 = r.Chance(0.6f) ? r.Int(11, 18) : -1;
            s.Begin(DetailMat.Rubber);
            float from = -half;
            for (int i = 0; i < Slices; i++)
            {
                float a = from, b = a + wide[i] * fit;
                from = b + Gap;
                float front = z - r.Range(0f, 0.009f), top = y - 0.004f - r.Range(0f, 0.008f), foot = -y + 0.004f + r.Range(0f, 0.006f);
                float cut = r.Range(0.06f, 0.11f), deep = r.Range(0.018f, 0.03f), slant = r.Range(0.01f, 0.04f);
                // under the angles the rubber is held back behind them
                if (a < -half + Wrap - 0.004f || b > half - Wrap + 0.004f) front = lip - 0.001f;
                for (int l = 0; l < 2; l++)
                {
                    if (!s.Level(l)) continue;
                    if (i == torn || i == torn2)
                    {
                        Slice(s, a, b, foot + cut, top, -z, front, 0f);
                        // the torn end: a slanted break down to what is left
                        float low = front - deep;
                        Slice(s, a, b, foot, foot + cut - slant, -z, low, 0f);
                        float y0 = foot + cut - slant, y1 = foot + cut;
                        s.Quad(new Vector3(a, y0, low), new Vector3(b, y0, low), new Vector3(b, y1, front), new Vector3(a, y1, front), new Vector3(0f, -deep, slant));
                        for (int e = 0; e < 2; e++)
                        {
                            float ex = e == 0 ? a : b;
                            Vector3 nx = e == 0 ? Vector3.left : Vector3.right;
                            s.Quad(new Vector3(ex, y0, -z), new Vector3(ex, y0, low), new Vector3(ex, y1, front), new Vector3(ex, y1, -z), nx);
                        }
                    }
                    else Slice(s, a, b, foot, top, -z, front, l == 0 ? 0.0035f : 0f);
                }
            }
            for (int l = 2; l < s.Levels; l++)
                if (s.Level(l)) Slice(s, -half, half, -y + 0.006f, y - 0.008f, -z, z - 0.006f, 0f);
            s.End();
        }

        /// <summary>One slice of rubber without its back, its two front edges chamfered by c, so that each lamination catches light.</summary>
        private static void Slice(DetailSink s, float a, float b, float y0, float y1, float z0, float z1, float c)
        {
            Vector3[] Ring(float y) => c > 0f
                ? new[] { new Vector3(a, y, z0), new Vector3(a, y, z1 - c), new Vector3(a + c, y, z1), new Vector3(b - c, y, z1), new Vector3(b, y, z1 - c), new Vector3(b, y, z0) }
                : new[] { new Vector3(a, y, z0), new Vector3(a, y, z1), new Vector3(b, y, z1), new Vector3(b, y, z0) };
            Vector3[] lo = Ring(y0), hi = Ring(y1);
            int n = lo.Length;
            for (int k = 0; k + 1 < n; k++)
            {
                Vector3 d = lo[k + 1] - lo[k];
                s.Quad(lo[k], lo[k + 1], hi[k + 1], hi[k], new Vector3(-d.z, 0f, d.x));
            }
            for (int k = 1; k + 1 < n; k++)
            {
                s.Tri(hi[0], hi[k], hi[k + 1], Vector3.up);
                s.Tri(lo[0], lo[k], lo[k + 1], Vector3.down);
            }
        }

        // ------------------------------------------------------------------------------------------------ quay

        /// <summary>The yellow curb of the quay as cast units of 1.5 m: joints, a rusty steel nosing on the water side, chips in the
        /// paint and a scupper in every second unit. Host space, +z to the water.</summary>
        private static void Curb(DetailHost h, DetailSink s)
        {
            float half = h.Size.x * 0.5f, y = h.Size.y * 0.5f, z = h.Size.z * 0.5f;
            int n = Mathf.Max(1, Mathf.RoundToInt(h.Size.x / 1.5f));
            float unit = h.Size.x / n;
            float At(int i) => -half + i * unit + (i == 0 || i == n ? 0f : new DetailRng(h.Seed, i).Range(-0.02f, 0.02f));
            s.At = Matrix4x4.identity;
            for (int first = 0; first < n; first += 2)
            {
                int to = Mathf.Min(n, first + 2);
                float a0 = At(first), a1 = At(to);
                // nosing: an angle of 80 by 80 over the edge to the water
                s.Begin(DetailMat.Rust);
                for (int i = first; i < to; i++)
                {
                    float a = At(i) + 0.0075f, b = At(i + 1) - 0.0075f;
                    var r = new DetailRng(h.Seed, 100 + i);
                    float lift = r.Range(0f, 0.0015f);
                    DetailKit.One(s, 0, new Vector3((a + b) * 0.5f, y + 0.001f + lift, z - 0.036f), new Vector3(b - a, 0.007f, 0.08f), Quaternion.identity, DetailKit.Faces.Bottom);
                    DetailKit.One(s, 0, new Vector3((a + b) * 0.5f, y - 0.041f + lift, z + 0.001f), new Vector3(b - a, 0.077f, 0.006f), Quaternion.identity, DetailKit.Faces.Back | DetailKit.Faces.Top);
                }
                for (int l = 1; l < 3; l++)
                {
                    if (!s.Level(l)) continue;
                    s.Quad(new Vector3(a0, y + 0.004f, z - 0.076f), new Vector3(a1, y + 0.004f, z - 0.076f), new Vector3(a1, y + 0.004f, z + 0.004f), new Vector3(a0, y + 0.004f, z + 0.004f), Vector3.up);
                    Front(s, a0, y - 0.08f, a1, y + 0.004f, z + 0.004f);
                }
                s.End();
                s.Begin(DetailMat.DarkMetal, false, 14f);
                for (int i = first; i < to; i++)
                    for (float x = At(i) + 0.19f; x < At(i + 1) - 0.1f; x += 0.375f) FlatDisc(s, new Vector3(x, y + 0.0062f, z - 0.04f), Vector3.up, 0.0095f);
                s.End();
                // joints between the units
                s.Begin(DetailMat.DarkMetal, false, 36f);
                for (int i = Mathf.Max(1, first); i < to; i++)
                {
                    float x = At(i);
                    for (int l = 0; l < 3 && l < s.Levels; l++)
                    {
                        if (!s.Level(l)) continue;
                        float g = l < 2 ? 0.006f : 0.009f, zi = z - 0.028f;
                        s.Quad(new Vector3(x - g, y + 0.002f, -zi), new Vector3(x + g, y + 0.002f, -zi), new Vector3(x + g, y + 0.002f, z - 0.082f), new Vector3(x - g, y + 0.002f, z - 0.082f), Vector3.up);
                        // the round edge of the land side
                        s.Quad(new Vector3(x - g, y + 0.002f, -zi), new Vector3(x + g, y + 0.002f, -zi), new Vector3(x + g, y - 0.03f, -z - 0.0015f), new Vector3(x - g, y - 0.03f, -z - 0.0015f), new Vector3(0f, 1f, -1f));
                        for (int e = -1; e <= 1; e += 2)
                            s.Quad(new Vector3(x - g, -y, e * (z + 0.0015f)), new Vector3(x + g, -y, e * (z + 0.0015f)), new Vector3(x + g, y - (e < 0 ? 0.03f : 0.08f), e * (z + 0.0015f)), new Vector3(x - g, y - (e < 0 ? 0.03f : 0.08f), e * (z + 0.0015f)), new Vector3(0f, 0f, e));
                    }
                }
                s.End();
                // where the yellow paint has come off: long ragged chips over the edge to the land, most of them from a joint
                s.Begin(DetailMat.Concrete, false, 14f);
                for (int i = first; i < to; i++)
                {
                    float a = At(i) + 0.007f, b = At(i + 1) - 0.007f;
                    var r = new DetailRng(h.Seed, 200 + i);
                    int chips = r.Int(2, 5);
                    for (int k = 0; k < chips; k++)
                    {
                        float len = r.Range(0.1f, 0.3f), wide = len * r.Range(0.26f, 0.38f);
                        // one in a part of the unit of its own, so that they do not lie on each other
                        float x0 = k == 0 ? a : k == 1 ? b - len : Mathf.Lerp(a + 0.34f, b - 0.6f, (k - 2 + r.Range(0.1f, 0.6f)) / 2f);
                        ArrisChip(s, x0, len, wide, y, z, r.Range(0.3f, 0.7f), k == 0 ? -1 : k == 1 ? 1 : 0, DetailRng.Hash(h.Seed, i * 8 + k));
                    }
                }
                s.End();
                // scuppers: a dark slot at the foot, a frame round it
                s.Begin(DetailMat.DarkMetal, false, 36f);
                for (int i = first; i < to; i++)
                {
                    if ((i & 1) != 0) continue;
                    float x = (At(i) + At(i + 1)) * 0.5f;
                    for (int e = -1; e <= 1; e += 2)
                    {
                        float zz = e * (z + 0.0015f);
                        s.Mat(DetailMat.DarkMetal);
                        for (int l = 0; l < 3 && l < s.Levels; l++)
                            if (s.Level(l)) s.Quad(new Vector3(x - 0.11f, -y, zz), new Vector3(x + 0.11f, -y, zz), new Vector3(x + 0.11f, -y + 0.06f, zz), new Vector3(x - 0.11f, -y + 0.06f, zz), new Vector3(0f, 0f, e));
                        s.Mat(DetailMat.Concrete);
                        var hide = e > 0 ? DetailKit.Faces.Back : DetailKit.Faces.Front;
                        for (int l = 0; l < 1; l++)
                        {
                            DetailKit.One(s, l, new Vector3(x, -y + 0.067f, e * (z + 0.003f)), new Vector3(0.25f, 0.014f, 0.006f), Quaternion.identity, hide);
                            for (int k = -1; k <= 1; k += 2) DetailKit.One(s, l, new Vector3(x + k * 0.118f, -y + 0.03f, e * (z + 0.003f)), new Vector3(0.014f, 0.06f, 0.006f), Quaternion.identity, hide | DetailKit.Faces.Bottom);
                        }
                    }
                }
                s.End();
            }
        }

        /// <summary>A chip in the paint folded over the rounded edge (radius 30 mm) between the top and the land face: along x from
        /// x0, about wide across, share of it on the top. end: -1 or 1 keeps its full width at that end, at a joint.</summary>
        private static void ArrisChip(DetailSink s, float x0, float len, float wide, float y, float z, float share, int end, int seed)
        {
            const float Round = 0.03f, Lift = 0.0015f;
            const int Parts = 7;
            for (int l = 0; l < 2; l++)
            {
                if (!s.Level(l)) continue;
                int step = l == 0 ? 1 : Parts;
                (Vector3 p, Vector3 n)[] Section(int i)
                {
                    var q = new DetailRng(seed, i);
                    float t = i / (float)Parts;
                    float taper = end < 0 ? Mathf.Clamp01((1f - t) * 2.2f) : end > 0 ? Mathf.Clamp01(t * 2.2f) : Mathf.Clamp01(Mathf.Min(t, 1f - t) * 3.5f);
                    float up = wide * share * taper * q.Range(0.35f, 1.6f), down = wide * (1f - share) * taper * q.Range(0.35f, 1.6f);
                    float x = x0 + len * (i == 0 || i == Parts ? t : t + q.Range(-0.4f, 0.4f) / Parts);
                    (Vector3, Vector3) At(float angle, float more, float less)
                    {
                        var n = new Vector3(0f, Mathf.Cos(angle), -Mathf.Sin(angle));
                        return (new Vector3(x, y - Round + n.y * (Round + Lift) - less, -z + Round + n.z * (Round + Lift) + more), n);
                    }
                    // the two ends of the chip stay on the round edge where it has no width
                    float a0 = (1f - Mathf.Clamp01(up / 0.012f)) * 0.7f, a1 = 1.5708f - (1f - Mathf.Clamp01(down / 0.012f)) * 0.7f;
                    return new[] { At(a0, up, 0f), At(a0, 0f, 0f), At((a0 + a1) * 0.5f, 0f, 0f), At(a1, 0f, 0f), At(a1, 0f, down) };
                }
                if (l == 1 && len < 0.14f) continue;
                if (l == 1) step = 2;
                for (int i = 0; i < Parts; i += step)
                {
                    var p = Section(i); var q = Section(Mathf.Min(Parts, i + step));
                    for (int k = 0; k < 4; k++)
                    {
                        if ((p[k].p - p[k + 1].p).sqrMagnitude < 1e-8f && (q[k].p - q[k + 1].p).sqrMagnitude < 1e-8f) continue;
                        Vector3 n = p[k].n + p[k + 1].n;
                        if ((p[k + 1].p - p[k].p).sqrMagnitude > 1e-8f) s.Tri(p[k].p, q[k].p, p[k + 1].p, n);
                        if ((q[k + 1].p - q[k].p).sqrMagnitude > 1e-8f) s.Tri(p[k + 1].p, q[k].p, q[k + 1].p, n);
                    }
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ rubble

        /// <summary>Lies on the side of the play: no heap, wall or fence between it and the middle of the map.</summary>
        private static bool Seen(DetailHost h, DetailMap map)
        {
            Vector3 c = h.Centre, to = new Vector3(-c.x, 0f, -c.z);
            to = to / Mathf.Max(0.01f, to.magnitude);
            for (float t = 0f; t < 3.2f; t += 0.4f)
                foreach (var o in map.Near(c + to * t + Vector3.up * 0.5f, 0.05f))
                    if (o != h && (o.Kind == HostKind.OuterWall || o.Kind == HostKind.Fence || o.Kind == HostKind.Berm && o.Solid)) return false;
            return true;
        }

        /// <summary>What lies round a lump of rubble, in one of eight ways: a piece of slab, blocks and halves of them, bent bars, splinters.
        /// All of it flat on the ground; the lump keeps its own look, so its shadow still fits.</summary>
        private static void Rubble(DetailHost h, DetailSink s)
        {
            int shape = h.Seed & 7;
            var r = new DetailRng(h.Seed);
            float X = h.Size.x * 0.5f, Z = h.Size.z * 0.5f;
            // the lump is sunk into the ground, which is at zero at the edge of the maps
            float ground = Mathf.Clamp(h.Local(new Vector3(h.Centre.x, 0f, h.Centre.z)).y, -h.Size.y * 0.5f, 0.02f);
            // places round the lump, so that nothing lies in each other
            float turn = r.Range(0f, 6.28f);
            int slot = 0;
            const int Slots = 7;
            Vector3 Place(float far) { float w = turn + (slot++ + r.Range(-0.22f, 0.22f)) * Mathf.PI * 2f / Slots; return new Vector3(Mathf.Cos(w) * X * far, ground, Mathf.Sin(w) * Z * far); }
            s.Begin(DetailMat.Host);
            if ((shape & 1) == 0)
            {
                // a flake of slab, one edge up on what is under it
                var o = new List<Vector2>();
                int n = 6; float a0 = r.Range(0f, 1f);
                for (int i = 0; i < n; i++) { float t = a0 + i * Mathf.PI * 2f / n; o.Add(new Vector2(Mathf.Cos(t) * r.Range(0.15f, 0.25f), Mathf.Sin(t) * r.Range(0.11f, 0.18f))); }
                DetailKit.Slab(s, o, r.Range(0.045f, 0.065f), Place(1.25f) + Vector3.up * 0.032f, Quaternion.AngleAxis(r.Range(-7f, 7f), Vector3.right) * Quaternion.LookRotation(Vector3.up, Vector3.forward), 0.008f, true);
            }
            int blocks = 2 + (shape >> 1);
            for (int i = 0; i < blocks; i++)
            {
                bool whole = r.Chance(0.35f);
                Vector3 b = new Vector3(whole ? 0.215f : r.Range(0.08f, 0.15f), 0.065f, 0.1025f), p = Place(r.Range(1.05f, 1.5f));
                var q = Quaternion.AngleAxis(r.Range(0f, 180f), Vector3.up) * Quaternion.AngleAxis(r.Range(-6f, 6f), Vector3.right) * Quaternion.AngleAxis(r.Range(-4f, 4f), Vector3.forward);
                p.y += 0.026f;
                if (whole) DetailKit.Box(s, p, b, q, 0.005f, DetailKit.Faces.Bottom); else DetailKit.ChippedBox(s, p, b, q, 0.014f, h.Seed + 10 + i, DetailKit.Faces.Bottom, 0.1f);
            }
            s.End();
            // splinters
            s.Begin(DetailMat.Host, false, 25f);
            for (int i = 0; i < 11; i++)
            {
                float w = r.Range(0f, 6.28f), far = r.Range(0.95f, 1.8f), size = r.Range(0.016f, 0.05f), high = size * r.Range(0.3f, 0.6f), thin = r.Range(0.45f, 0.9f), lean = r.Range(0.1f, 0.3f);
                Vector3 p = new Vector3(Mathf.Cos(w) * X * far, ground, Mathf.Sin(w) * Z * far), tip = p + new Vector3(r.Bell() * size * 0.3f, high, r.Bell() * size * 0.3f);
                var ring = new Vector3[4];
                for (int k = 0; k < 4; k++) { float t = w + (k + r.Range(-0.3f, 0.3f)) * 1.57f; ring[k] = p + Quaternion.AngleAxis(i * 77f, Vector3.up) * new Vector3(Mathf.Cos(t) * 1.25f, 0f, Mathf.Sin(t) * thin) * (size * r.Range(0.7f, 1f)); }
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l) || size < s.Error(l) * 2f) continue;
                    // a flat flake: four steep sides and a wide top, lower on one side
                    Vector3 Top(int k) => Vector3.Lerp(tip, ring[k & 3], 0.8f) + Vector3.up * (high * (((k + i) & 3) < 2 ? 0.75f : 0.75f - lean * 2f));
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 a = ring[k], b = ring[(k + 1) & 3], u = Top(k), v = Top(k + 1), n = Vector3.Cross(b - a, u - a);
                        if (Vector3.Dot(n, (a + b) * 0.5f - p + Vector3.up * 0.01f) < 0f) n = -n;
                        s.Tri(a, b, u, n);
                        Vector3 m = Vector3.Cross(b - v, u - v);
                        if (Vector3.Dot(m, (a + b) * 0.5f - p + Vector3.up * 0.01f) < 0f) m = -m;
                        s.Tri(b, v, u, m);
                    }
                    s.Tri(Top(0), Top(1), Top(2), Vector3.up); s.Tri(Top(0), Top(2), Top(3), Vector3.up);
                }
            }
            s.End();
            // a bar that lies there, bent
            if (shape != 3 && shape != 5 && shape != 7) return;
            s.Begin(DetailMat.Rust, false, 40f);
            for (int i = 0; i < 2; i++)
            {
                Vector3 a = Place(0.8f), away = new Vector3(a.x, 0f, a.z); away = Quaternion.AngleAxis(r.Range(-50f, 50f), Vector3.up) * (away / Mathf.Max(0.01f, away.magnitude));
                Vector3 b = a + away * r.Range(0.2f, 0.35f), e = b + Quaternion.AngleAxis(r.Range(15f, 60f), Vector3.up) * away * r.Range(0.12f, 0.3f);
                a.y = ground + r.Range(0.05f, 0.1f); b.y = ground + 0.009f; e.y = ground + r.Range(0.008f, 0.05f);
                DetailKit.Tube(s, new[] { a, b, e }, 0.0065f, 0.05f, true, 8);
            }
            s.End();
        }
    }
}
