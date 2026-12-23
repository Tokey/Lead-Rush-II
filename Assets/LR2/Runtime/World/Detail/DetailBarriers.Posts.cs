using System;
using System.Collections.Generic;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// Steel posts: an H section with chamfered flange tips and a fillet or root radius at the web, on a grouted base plate with shim packs and anchors, stiffened
    /// only where something loads it, and a head that fits what it carries.
    /// </summary>
    internal sealed partial class DetailBarriers
    {
        private sealed class Steel
        {
            public float H, X, Z, W, F, Rec, Root, Floor, Top;      // half width of flange, half depth, web face, inner face of flange
            public bool Welded;                                       // built up from plate (fillet weld), else rolled
            public DetailMat Mat;
            // one dented flange tip
            public int DentX, DentZ; public float DentY, Dent;
        }

        private enum Head { Cap, Beam, Deck, Roof }

        /// <summary>Rolled or built-up H post inside the old box. The recess stays shallow, because rounds stop at the box and not at the web.</summary>
        private static void Post(DetailHost h, DetailMap map, DetailSink s)
        {
            float H = h.Height;
            var r = new DetailRng(h.Seed, 41);
            // flanges stand across the longer side
            bool turn = h.Size.x > h.Size.z;
            float b = (turn ? h.Size.z : h.Size.x) + 0.004f, d = (turn ? h.Size.x : h.Size.z) + 0.004f;      // width of the flange, depth of the profile
            Vector3 X = turn ? Vector3.back : Vector3.right, Z = turn ? Vector3.right : Vector3.forward;
            Matrix4x4 frame = DetailSink.Matrix(new Vector3(0f, -H * 0.5f, 0f), X, Vector3.up, Z);
            s.At = frame;
            Vector3 centre = h.Centre;
            float ground = centre.y - H * 0.5f;
            var p = new Steel { H = H, X = b * 0.5f, Z = d * 0.5f, Mat = h.Has("DarkMetal") ? DetailMat.DarkMetal : DetailMat.Host };
            p.Floor = map != null ? Mathf.Clamp(map.FloorAt(centre) - ground, 0f, 0.3f) : 0f;

            // what the head carries
            var head = Head.Cap;
            float under = 0f;
            p.Top = H - 0.030f;
            if (map != null)
            {
                Vector3 top = centre + Vector3.up * (H * 0.5f);
                if (h.Name.StartsWith("PipeBridgeSupport", StringComparison.Ordinal)) head = Head.Beam;
                foreach (var o in map.Near(top, 0.5f))
                {
                    float low = o.Centre.y - o.Size.y * 0.5f;
                    if (o.Kind == HostKind.Deck && head == Head.Cap && Mathf.Max(o.Size.x, o.Size.z) > 6f && Mathf.Min(o.Size.x, o.Size.z) > 3f && Mathf.Abs(low - top.y) < 0.2f)
                    {
                        head = Head.Deck; under = low - ground;
                    }
                    if (o.Kind == HostKind.Roof && head == Head.Cap && H > 5f && Mathf.Abs(low - top.y) < 0.3f) { head = Head.Roof; under = low - ground; }
                }
            }
            // the stair family draws a head beam and its plate under a wide deck; the roof family draws the rafter and its end plate
            if (head == Head.Deck) p.Top = under - (under - p.Floor - 0.44f < 2.25f ? 0.216f : 0.4375f);
            if (head == Head.Roof) p.Top = under - 0.715f;

            p.Welded = head == Head.Beam;
            float fl = p.Welded ? 0.026f : 0.018f;
            p.Rec = Mathf.Min(head == Head.Deck ? 0.058f : 0.060f, b * 0.24f);
            p.W = p.X - p.Rec; p.F = p.Z - fl;
            p.Root = p.Welded ? 0.012f : head == Head.Deck ? 0.024f : 0.015f;
            if (r.Chance(0.5f) || h.Name.StartsWith("PipeBridgeSupportW_S", StringComparison.Ordinal))
            {
                p.DentX = r.Chance(0.5f) ? 1 : -1; p.DentZ = r.Chance(0.5f) ? 1 : -1;
                p.DentY = p.Floor + r.Range(0.45f, 0.95f); p.Dent = r.Range(0.009f, 0.012f);
            }

            int parts = H > 5f ? 2 : 1;
            float joint = parts == 2 ? H * 0.5f : -1f;
            int doubler = head == Head.Deck && !r.Chance(0.34f) ? 0 : r.Chance(0.5f) ? 1 : -1;
            float plateLow = p.Floor + 0.55f + r.Range(-0.15f, 0.15f), plateHigh = plateLow + 1.0f;

            // brace foot on a roof column, a bit under two thirds of a metre below the rafter
            float raUnder = under - 0.515f, braceFoot = raUnder - 0.665f;

            for (int part = 0; part < parts; part++)
            {
                float y0 = part == 0 ? p.Floor + 0.050f : joint, y1 = part == parts - 1 ? p.Top : joint;
                s.Begin(p.Mat);
                Shaft(s, p, y0, y1, part > 0, part < parts - 1);
                // stiffeners only where something loads the section
                var at = new List<float>();
                if (head == Head.Beam) { at.Add(H - 0.60f); at.Add(H - 0.075f); }
                else if (head == Head.Roof) { if (part == 0) at.Add(joint - 0.33f); else { at.Add(joint + 0.33f); at.Add(braceFoot); at.Add(p.Top - 0.06f); } }
                else at.Add(p.Top - 0.006f);
                for (int i = 0; i < at.Count; i++)
                    for (int g = -1; g < 2; g += 2)
                        Stiffener(s, p, g, at[i], head == Head.Deck ? p.X - 0.001f : p.X - 0.004f, DetailRng.Hash(h.Seed, i * 2 + g + part * 16));
                if (part == 0 && doubler != 0) Doubler(s, p, doubler, plateLow, plateHigh, h.Seed);
                if (part == 1)
                {
                    // splice: a cover plate with eight bolts on each flange, a plate on each side of the web
                    for (int g = -1; g < 2; g += 2)
                    {
                        DetailKit.Box(s, new Vector3(0f, joint, g * (p.Z + 0.006f)), new Vector3(b * 0.82f, 0.52f, 0.012f), 0.002f, g > 0 ? Faces.Back : Faces.Front);
                        for (int k = 0; k < 8; k++)
                            DetailKit.Bolt(s, new Vector3(((k & 1) * 2 - 1) * 0.085f, joint + (k < 4 ? -1f : 1f) * ((k & 2) == 0 ? 0.075f : 0.185f), g * (p.Z + 0.012f)), new Vector3(0f, 0f, g), 0.02f, false, 0f, k * 0.7f);
                        for (int l = 0; l < 2; l++) DetailKit.One(s, l, new Vector3(g * (p.W + 0.005f), joint, 0f), new Vector3(0.010f, 0.30f, 0.20f), Quaternion.identity, g > 0 ? Faces.Left : Faces.Right);
                    }
                }
                if (part == parts - 1) Top(s, p, head, under, ref r);
                // in the same piece as the upper shaft: a piece of their own up there would cost a draw for each column
                if (part == 1 && map != null && head == Head.Roof) { RoofBraces(h, map, s, p, raUnder, braceFoot); s.At = frame; }
                s.End();
            }
            Base(h, s, p, b, d, ref r);
            Small(s, p, head, doubler, ref r);
            if (map != null && head == Head.Beam) Brace(h, map, s, H, p.Mat);
        }

        /// <summary>The section as points (x, z) round the outline, counter-clockwise, and which of them belong to the dented tip.</summary>
        private static List<Vector2> Outline(Steel p, int level, List<bool> tip)
        {
            float x = p.X, z = p.Z, w = p.W, f = p.F, c = level == 0 ? 0.003f : 0f, t = p.Root;
            var o = new List<Vector2>(32);
            if (level >= 3) { foreach (var q in new[] { new Vector2(x, -z), new Vector2(x, z), new Vector2(-x, z), new Vector2(-x, -z) }) { o.Add(q); tip.Add(false); } return o; }
            // the right side from the back flange to the front flange, then the same turned half round
            for (int side = 1; side >= -1; side -= 2)
            {
                var half = new List<Vector2>(16);
                var moved = new List<bool>(16);
                void Add(float u, float v, bool m = false) { half.Add(new Vector2(u, v)); moved.Add(m); }
                for (int flange = -1; flange <= 1; flange += 2)
                {
                    bool dented = level < 2 && p.Dent > 0f && p.DentX == side && p.DentZ == flange * side;
                    float outer = flange * z, inner = flange * f;
                    if (flange < 0)
                    {
                        if (dented) Add(x - 0.11f, outer);
                        if (c > 0f) { Add(x - c, outer, dented); Add(x, outer + c, dented); Add(x, inner - c, dented); Add(x - c, inner, dented); }
                        else { Add(x, outer, dented); Add(x, inner, dented); }
                        if (dented) Add(x - 0.11f, inner);
                        if (level >= 2) { Add(w, inner); continue; }
                        Add(w + t, inner);
                        if (!p.Welded && level == 0) Add(w + t * 0.293f, inner + t * 0.293f);
                        Add(w, inner + t);
                    }
                    else
                    {
                        if (level >= 2) Add(w, inner);
                        else
                        {
                            Add(w, inner - t);
                            if (!p.Welded && level == 0) Add(w + t * 0.293f, inner - t * 0.293f);
                            Add(w + t, inner);
                        }
                        if (dented) Add(x - 0.11f, inner);
                        if (c > 0f) { Add(x - c, inner, dented); Add(x, inner + c, dented); Add(x, outer - c, dented); Add(x - c, outer, dented); }
                        else { Add(x, inner, dented); Add(x, outer, dented); }
                        if (dented) Add(x - 0.11f, outer);
                    }
                }
                for (int i = 0; i < half.Count; i++) { o.Add(half[i] * side); tip.Add(moved[i]); }
            }
            return o;
        }

        /// <summary>Height from the middle of the dent and how deep it is there.</summary>
        private static readonly (float, float)[] s_dent = { (-0.15f, 0f), (-0.09f, 0.18f), (-0.045f, 0.65f), (0f, 1f), (0.04f, 0.75f), (0.09f, 0.22f), (0.14f, 0f) };

        /// <summary>The shaft from y0 to y1; at a joint the end draws in by a few millimetres, which leaves a groove round the post.</summary>
        private static void Shaft(DetailSink s, Steel p, float y0, float y1, bool jointLow, bool jointHigh)
        {
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                var tip = new List<bool>();
                var o = Outline(p, l, tip);
                var rings = new List<(float y, float dent, float draw)>();
                if (jointLow && l == 0) { rings.Add((y0, 0f, 0.004f)); rings.Add((y0 + 0.004f, 0f, 0f)); } else rings.Add((y0, 0f, 0f));
                if (l < 2 && p.Dent > 0f && p.DentY > y0 && p.DentY < y1)
                {
                    foreach (var (dy, deep) in s_dent) rings.Add((p.DentY + dy, deep, 0f));
                }
                if (jointHigh && l == 0) { rings.Add((y1 - 0.004f, 0f, 0f)); rings.Add((y1, 0f, 0.004f)); } else rings.Add((y1, 0f, 0f));
                Vector3 At(int i, int k)
                {
                    Vector2 q = o[i];
                    var ring = rings[k];
                    q.x -= Mathf.Sign(q.x) * ring.draw; q.y -= Mathf.Sign(q.y) * ring.draw;
                    // the tip is bent in toward the middle of the post, never out
                    if (tip[i] && ring.dent > 0f) { q.x -= p.DentX * p.Dent * ring.dent * 0.4f; q.y -= p.DentZ * p.Dent * ring.dent; }
                    return new Vector3(q.x, ring.y, q.y);
                }
                for (int i = 0; i < o.Count; i++)
                {
                    int j = (i + 1) % o.Count;
                    Vector2 g = o[j] - o[i];
                    var a = new Vector3[rings.Count]; var c = new Vector3[rings.Count];
                    for (int k = 0; k < rings.Count; k++) { a[k] = At(i, k); c[k] = At(j, k); }
                    // light runs over the bent metal, else the dent reads as a square window
                    DetailLoft.Strip(s, a, c, 1, new Vector3(g.y, 0f, -g.x).normalized, tip[i] || tip[j]);
                }
            }
        }

        /// <summary>A flat plate lying level, corners (x, z) round its outline, from y0 up to y1; written at the level now chosen.</summary>
        private static void Level(DetailSink s, Vector2[] o, float y0, float y1)
        {
            float area = 0f;
            for (int i = 0; i < o.Length; i++) { Vector2 a = o[i], c = o[(i + 1) % o.Length]; area += a.x * c.y - c.x * a.y; }
            float side = area > 0f ? 1f : -1f;
            Vector3 At(Vector2 q, float y) => new Vector3(q.x, y, q.y);
            for (int i = 0; i < o.Length; i++)
            {
                Vector2 a = o[i], c = o[(i + 1) % o.Length], g = c - a;
                s.Quad(At(a, y0), At(c, y0), At(c, y1), At(a, y1), new Vector3(g.y, 0f, -g.x).normalized * side);
            }
            var t = DetailKit.Triangulate(o);
            for (int i = 0; i < t.Count; i += 3)
            {
                s.Tri(At(o[t[i]], y1), At(o[t[i + 1]], y1), At(o[t[i + 2]], y1), Vector3.up);
                s.Tri(At(o[t[i]], y0), At(o[t[i + 1]], y0), At(o[t[i + 2]], y0), Vector3.down);
            }
        }

        /// <summary>A 10 mm plate that fills one recess, its inner corners sniped, welded round its underside.</summary>
        private static void Stiffener(DetailSink s, Steel p, int g, float y, float outer, int seed)
        {
            float w = p.W, f = p.F, snip = p.Root + 0.004f;
            var full = new[] { new Vector2(g * w, -f + snip), new Vector2(g * (w + snip), -f), new Vector2(g * outer, -f), new Vector2(g * outer, f), new Vector2(g * (w + snip), f), new Vector2(g * w, f - snip) };
            var plain = new[] { new Vector2(g * w, -f), new Vector2(g * outer, -f), new Vector2(g * outer, f), new Vector2(g * w, f) };
            for (int l = 0; l < 3; l++)
                if (s.Level(l)) Level(s, l < 2 ? full : plain, y - 0.005f, y + 0.005f);
            DetailKit.Weld(s, new Vector3(g * (w + 0.002f), y - 0.006f, -f + snip), new Vector3(g * (w + 0.002f), y - 0.006f, f - snip), new Vector3(g, -1f, 0f), 0.010f, seed);
            for (int k = -1; k <= 1; k += 2)
                DetailKit.Weld(s, new Vector3(g * (w + snip), y - 0.006f, k * (f - 0.002f)), new Vector3(g * (outer - 0.004f), y - 0.006f, k * (f - 0.002f)), new Vector3(0f, -1f, -k), 0.010f, seed + k);
        }

        /// <summary>A plate welded on one side of the web, its corners clipped.</summary>
        private static void Doubler(DetailSink s, Steel p, int g, float y0, float y1, int seed)
        {
            float half = p.F - 0.045f, clip = 0.030f, x0 = g * p.W, x1 = g * (p.W + 0.009f);
            var o = new[] { new Vector2(-half + clip, y0), new Vector2(half - clip, y0), new Vector2(half, y0 + clip), new Vector2(half, y1 - clip), new Vector2(half - clip, y1), new Vector2(-half + clip, y1), new Vector2(-half, y1 - clip), new Vector2(-half, y0 + clip) };
            for (int l = 0; l < 2; l++)
            {
                if (!s.Level(l)) continue;
                Vector3 Front(Vector2 q) => new Vector3(x1, q.y, q.x);
                Vector3 Back(Vector2 q) => new Vector3(x0, q.y, q.x);
                for (int i = 1; i + 1 < o.Length; i++) s.Tri(Front(o[0]), Front(o[i]), Front(o[i + 1]), new Vector3(g, 0f, 0f));
                for (int i = 0; i < o.Length; i++)
                {
                    Vector2 a = o[i], c = o[(i + 1) % o.Length], e = c - a;
                    s.Quad(Back(a), Back(c), Front(c), Front(a), new Vector3(0f, -e.x, e.y).normalized);
                }
            }
            for (int k = 0; k < 2; k++)
            {
                float y = k == 0 ? y0 - 0.001f : y1 + 0.001f;
                DetailKit.Weld(s, new Vector3(g * (p.W + 0.002f), y, -half + clip), new Vector3(g * (p.W + 0.002f), y, half - clip), new Vector3(g, k == 0 ? -0.7f : 0.7f, 0f), 0.009f, seed + 300 + k);
            }
        }

        private static void Top(DetailSink s, Steel p, Head head, float under, ref DetailRng r)
        {
            float x = p.X, z = p.Z, y = p.Top;
            if (head == Head.Deck) return;                                  // the stairs draw the plate, its bolts and the gussets
            if (head == Head.Roof)
            {
                // cap on which the end plates of the two rafters sit, a stool up to the haunch on each side
                DetailKit.Box(s, new Vector3(0f, y + 0.010f, 0f), new Vector3(0.40f, 0.020f, 0.40f), 0.003f);
                float low = y + 0.020f, high = under - 0.618f, tall = high - low;
                for (int l = 0; l < 2; l++)
                {
                    for (int k = -1; k <= 1; k += 2) DetailKit.One(s, l, new Vector3(0f, low + tall * 0.5f, k * 0.09f), new Vector3(0.15f, tall, 0.012f), Quaternion.identity, Faces.Bottom);
                    DetailKit.One(s, l, new Vector3(0f, low + tall * 0.5f, 0f), new Vector3(0.008f, tall, 0.168f), Quaternion.identity, Faces.Bottom | Faces.Front | Faces.Back);
                }
                for (int k = 0; k < 4; k++) DetailKit.Bolt(s, new Vector3(((k & 1) * 2 - 1) * 0.188f, y, ((k >> 1) * 2 - 1) * 0.12f), Vector3.down, 0.016f, false, 0f, k);
                return;
            }
            DetailKit.Box(s, new Vector3(0f, y + 0.011f, 0f), new Vector3(x * 2f + 0.10f, 0.022f, z * 2f + 0.08f), 0.002f);
            for (int k = 0; k < 4; k++) DetailKit.Bolt(s, new Vector3(((k & 1) * 2 - 1) * (x + 0.026f), y, ((k >> 1) * 2 - 1) * p.F * 0.55f), Vector3.down, 0.02f, true, 0f, k);
            // a thin packing plate between cap and beam
            for (int l = 0; l < 2; l++) DetailKit.One(s, l, new Vector3(r.Range(-0.04f, 0.04f), y + 0.0235f, (r.Chance(0.5f) ? 1f : -1f) * (z - 0.10f)), new Vector3(0.30f, 0.004f, 0.22f), Quaternion.identity, Faces.Bottom);
        }

        /// <summary>Mortar, shim packs, the plate, four anchors with square plate washers, a rib on each flange side.</summary>
        private static void Base(DetailHost h, DetailSink s, Steel p, float b, float d, ref DetailRng r)
        {
            float floor = p.Floor, px = b + 0.17f, pz = d + 0.15f;
            s.Begin(DetailMat.Concrete);
            DetailKit.ChippedBox(s, new Vector3(0f, floor + 0.018f, 0f), new Vector3(px + 0.07f, 0.040f, pz + 0.07f), Quaternion.identity, 0.014f, h.Seed, Faces.Bottom, 0.2f);
            s.Mat(p.Mat);
            DetailKit.Box(s, new Vector3(0f, floor + 0.0495f, 0f), new Vector3(px, 0.025f, pz), 0.003f, Faces.Bottom);
            int bare = (int)(r.Next() * 4f) & 3;
            // packs of flat steel left in the joint, at three of the edges
            for (int k = 0; k < 4; k++)
            {
                if (k == bare) continue;
                bool alongX = (k & 2) == 0; float side = (k & 1) * 2 - 1;
                float u = r.Range(-0.5f, 0.5f) * (alongX ? px - 0.2f : pz - 0.2f), outBy = r.Range(0.015f, 0.025f);
                for (int i = 0; i < 2; i++)
                {
                    float reach = (alongX ? pz : px) * 0.5f + outBy - i * 0.007f - 0.0275f;
                    Vector3 c = alongX ? new Vector3(u + i * 0.008f, 0f, side * reach) : new Vector3(side * reach, 0f, u + i * 0.008f);
                    c.y = floor + 0.041f + i * 0.0065f;
                    var q = Quaternion.AngleAxis((alongX ? 0f : 90f) + (i == 1 ? r.Range(3f, 8f) : 0f), Vector3.up);
                    for (int l = 0; l < 2; l++) DetailKit.One(s, l, c, new Vector3(0.09f, 0.006f, 0.055f), q, Faces.Bottom);
                }
            }
            for (int k = 0; k < 4; k++)
            {
                Vector3 at = new Vector3(((k & 1) * 2 - 1) * (p.X + 0.045f), floor + 0.062f, ((k >> 1) * 2 - 1) * (p.Z - 0.06f));
                var q = Quaternion.AngleAxis(r.Range(-12f, 12f), Vector3.up);
                for (int l = 0; l < 2; l++) DetailKit.One(s, l, at + Vector3.up * 0.004f, new Vector3(0.07f, 0.008f, 0.07f), q, Faces.Bottom);
                if (r.Chance(0.07f)) DetailKit.Rod(s, at + Vector3.up * 0.006f, at + Vector3.up * 0.055f, 0.012f, true, 8);
                else DetailKit.Bolt(s, at + Vector3.up * 0.008f, Vector3.up, 0.024f, true, 0.022f, r.Range(0f, 1f));
            }
            s.End();
            // short ribs between the flanges and the plate, near only
            s.Begin(p.Mat, false, 14f);
            for (int k = 0; k < 4; k++)
            {
                float g = (k & 1) * 2 - 1, t = (k >> 1) * 2 - 1, y = floor + 0.061f;
                Vector3 foot = new Vector3(g * p.X * 0.5f, y, t * p.Z);
                DetailKit.Slab(s, new[] { new Vector2(-0.002f, 0f), new Vector2(0.073f, 0f), new Vector2(0.073f, 0.012f), new Vector2(0.012f, 0.082f), new Vector2(-0.002f, 0.082f) }, 0.012f, foot, DetailKit.Facing(new Vector3(-t, 0f, 0f), Vector3.up));
                DetailKit.Weld(s, foot + new Vector3(0f, 0.002f, t * 0.002f), foot + new Vector3(0f, 0.082f, t * 0.002f), new Vector3(0f, 0f, t), 0.022f, h.Seed + 40 + k);
                DetailKit.Weld(s, foot + new Vector3(0f, 0.001f, 0f), foot + new Vector3(0f, 0.001f, t * 0.072f), Vector3.up, 0.022f, h.Seed + 50 + k);
            }
            s.End();
        }

        /// <summary>Earth lug on a flange, two cable cleat strips on the web. Near only.</summary>
        private static void Small(DetailSink s, Steel p, Head head, int doubler, ref DetailRng r)
        {
            s.Begin(p.Mat, false, 25f);
            float side = r.Chance(0.5f) ? 1f : -1f;
            Vector3 lug = new Vector3(r.Range(-0.4f, 0.4f) * p.X, p.Floor + 0.35f, side * (p.Z + 0.003f));
            DetailKit.One(s, 0, lug, new Vector3(0.05f, 0.04f, 0.006f), Quaternion.identity, side > 0f ? Faces.Back : Faces.Front);
            DetailKit.Bolt(s, lug + new Vector3(0f, 0f, side * 0.003f), new Vector3(0f, 0f, side), 0.012f, true, 0.006f, 0.4f);
            if (head == Head.Beam || head == Head.Roof)
            {
                float g = doubler != 0 ? -doubler : 1f;
                for (int k = 0; k < 2; k++)
                {
                    Vector3 c = new Vector3(g * (p.W + 0.003f), p.Floor + (k == 0 ? 1.35f : 2.3f), r.Range(-0.05f, 0.05f));
                    DetailKit.One(s, 0, c, new Vector3(0.006f, 0.04f, 0.12f), Quaternion.identity, g > 0f ? Faces.Left : Faces.Right);
                    DetailKit.Bolt(s, c + new Vector3(g * 0.003f, 0f, 0.035f), new Vector3(g, 0f, 0f), 0.012f, false, 0.008f, k);
                }
            }
            s.End();
        }

        /// <summary>Two angles back to back from a to b, the gap between them along <paramref name="t"/>, with two bolts through each end.</summary>
        private static void Angles(DetailSink s, Vector3 a, Vector3 b, Vector3 t, float leg, float thick, float gap, int bolts)
        {
            Vector3 way = (b - a).normalized;
            float len = (b - a).magnitude;
            for (int g = -1; g < 2; g += 2)
            {
                var section = new DetailSection(new[] { new Vector2(0f, 0f), new Vector2(g * leg, 0f), new Vector2(g * leg, thick), new Vector2(g * thick, thick), new Vector2(g * thick, leg), new Vector2(0f, leg) });
                DetailKit.Bar(s, section, a + t * (g * gap * 0.5f), b + t * (g * gap * 0.5f), Vector3.Cross(t, way), true);
            }
            // the other leg of the section lies on this side of the line
            Vector3 up = Vector3.Cross(t, way);
            for (int g = -1; g < 2; g += 2)
                for (int end = 0; end < 2; end++)
                    for (int k = 0; k < bolts; k++)
                    {
                        Vector3 at = a + way * (end == 0 ? 0.04f + k * 0.07f : len - 0.04f - k * 0.07f) + up * (leg * 0.55f) + t * (g * (gap * 0.5f + thick));
                        DetailKit.Bolt(s, at, t * g, 0.016f, false, 0f, k + end);
                    }
        }

        /// <summary>Two angles from the web of a bridge post out to the beam it carries, over head height.</summary>
        private static void Brace(DetailHost h, DetailMap map, DetailSink s, float H, DetailMat mat)
        {
            Vector3 top = h.World(new Vector3(0f, H * 0.5f, 0f));
            DetailHost beam = null;
            foreach (var o in map.Near(top, 0.4f)) if (o.Kind == HostKind.Deck && o.Size.x > 6f) beam = o;
            if (beam == null) return;
            Vector3 way = beam.Centre - top; way.y = 0f; way = way.normalized;
            Vector3 lx = new Vector3(Vector3.Dot(way, h.WorldDir(Vector3.right)), 0f, Vector3.Dot(way, h.WorldDir(Vector3.forward)));
            bool alongX = Mathf.Abs(lx.x) > Mathf.Abs(lx.z);
            Vector3 n = alongX ? new Vector3(Mathf.Sign(lx.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(lx.z)), t = new Vector3(-n.z, 0f, n.x);
            float face = (alongX ? h.Size.x : h.Size.z) * 0.5f;
            float web = face + 0.002f - Mathf.Min(0.060f, (alongX ? h.Size.z : h.Size.x) * 0.24f);
            s.At = DetailSink.Matrix(new Vector3(0f, -H * 0.5f, 0f), Quaternion.identity);
            s.Begin(mat);
            Vector3 a = n * (face + 0.02f) + Vector3.up * (H - 0.57f), b = n * (face + 0.56f) + Vector3.up * (H - 0.03f);
            Angles(s, a, b, t, 0.08f, 0.008f, 0.012f, 2);
            // foot gusset welded to the web
            var q = Quaternion.LookRotation(Vector3.Cross(n, Vector3.up), Vector3.up);
            float out_ = face + 0.17f - web;
            DetailKit.Slab(s, new[] { new Vector2(0f, -0.66f), new Vector2(0.06f, -0.66f), new Vector2(out_, -0.50f), new Vector2(out_, -0.40f), new Vector2(0f, -0.40f) }, 0.012f, n * web + Vector3.up * H, q);
            for (int k = -1; k <= 1; k += 2)
                DetailKit.Weld(s, n * (web + 0.001f) + t * (k * 0.007f) + Vector3.up * (H - 0.655f), n * (web + 0.001f) + t * (k * 0.007f) + Vector3.up * (H - 0.405f), n + t * k, 0.009f, h.Seed + 70 + k);
            DetailKit.Slab(s, new[] { new Vector2(-0.16f, 0f), new Vector2(0.10f, 0f), new Vector2(0.10f, -0.10f), new Vector2(-0.02f, -0.17f) }, 0.012f, n * (face + 0.55f) + Vector3.up * (H - 0.004f), q);
            s.End();
        }

        /// <summary>A 10 mm gusset standing in the plane of m and up, corners (out along m, up) round its outline; at the level now chosen.</summary>
        private static void Gusset(DetailSink s, Vector2[] o, Vector3 at, Vector3 m, Vector3 t)
        {
            float area = 0f;
            for (int i = 0; i < o.Length; i++) { Vector2 a = o[i], c = o[(i + 1) % o.Length]; area += a.x * c.y - c.x * a.y; }
            float side = area > 0f ? 1f : -1f;
            Vector3 P(Vector2 q, float z) => at + m * q.x + Vector3.up * q.y + t * z;
            for (int i = 0; i < o.Length; i++)
            {
                Vector2 a = o[i], c = o[(i + 1) % o.Length], e = c - a;
                s.Quad(P(a, -0.005f), P(c, -0.005f), P(c, 0.005f), P(a, 0.005f), (m * e.y - Vector3.up * e.x).normalized * side);
            }
            var tri = DetailKit.Triangulate(o);
            for (int i = 0; i < tri.Count; i += 3)
                for (int k = -1; k <= 1; k += 2) s.Tri(P(o[tri[i]], k * 0.005f), P(o[tri[i + 1]], k * 0.005f), P(o[tri[i + 2]], k * 0.005f), t * k);
        }

        /// <summary>Knee braces from a roof column up to the rafter on both sides of it. Now and then one is gone, its plates stay.</summary>
        private static void RoofBraces(DetailHost h, DetailMap map, DetailSink s, Steel p, float raUnder, float foot)
        {
            // the rafters run across the line of the columns
            DetailHost near = null;
            float best = 1e9f;
            foreach (var o in map.Hosts)
            {
                if (o == h || o.Kind != HostKind.Column || Mathf.Abs(o.Height - h.Height) > 0.1f) continue;
                float m = (o.Centre - h.Centre).sqrMagnitude;
                if (m < best) { best = m; near = o; }
            }
            if (near == null) return;
            Vector3 line = (near.Centre - h.Centre).normalized;
            Vector3 ax = h.WorldDir(Vector3.right), az = h.WorldDir(Vector3.forward);
            bool alongX = Mathf.Abs(Vector3.Dot(line, ax)) < Mathf.Abs(Vector3.Dot(line, az));
            Vector3 n = alongX ? Vector3.right : Vector3.forward;
            float face = (alongX ? h.Size.x : h.Size.z) * 0.5f + 0.002f;
            s.At = DetailSink.Matrix(new Vector3(0f, -p.H * 0.5f, 0f), Quaternion.identity);
            for (int k = -1; k <= 1; k += 2)
            {
                Vector3 m = n * k, t = Vector3.Cross(Vector3.up, m);
                // the gussets are near only: 10 mm of plate is under a pixel further out
                for (int l = 0; l < 2; l++)
                {
                    if (!s.Level(l)) continue;
                    Gusset(s, new[] { new Vector2(0f, -0.09f), new Vector2(0.05f, -0.09f), new Vector2(0.13f, 0.02f), new Vector2(0.13f, 0.11f), new Vector2(0f, 0.11f) }, m * face + Vector3.up * foot, m, t);
                    Gusset(s, new[] { new Vector2(-0.09f, 0f), new Vector2(0.09f, 0f), new Vector2(0.06f, -0.07f), new Vector2(-0.04f, -0.11f), new Vector2(-0.09f, -0.06f) }, m * 0.76f + Vector3.up * (raUnder + 0.002f), m, t);
                }
                if ((DetailRng.Hash(h.Seed, 90 + k) & 7) != 0)
                    Angles(s, m * (face + 0.03f) + Vector3.up * (foot + 0.01f), m * 0.76f + Vector3.up * (raUnder - 0.035f), t, 0.06f, 0.006f, 0.010f, 1);
            }
        }
    }
}
