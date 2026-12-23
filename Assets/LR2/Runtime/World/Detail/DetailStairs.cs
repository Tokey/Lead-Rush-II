using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// Steps, stringers, landings and decks. A step is drawn after what it is made of: grating or folded plate on two stringers (open
    /// behind, as rounds pass it anyway), plate on a solid body, chipped concrete, planks. Stringers get the flanges of a channel, decks
    /// an edge channel and the beams that carry them.
    /// Step space: x across, y up, +z the way up; the old box has its nosing at -z.
    /// </summary>
    internal sealed class DetailStairs : DetailFamily
    {
        public override string Id => "stairs";
        public override int Budget => 84000;

        private static bool IsStep(DetailHost h) => h.Kind == HostKind.Stair && !h.Name.StartsWith("StepFill", StringComparison.Ordinal);
        private static bool IsDeck(DetailHost h) => h.Kind == HostKind.Deck && !h.Name.StartsWith("PipeBridge", StringComparison.Ordinal);
        private static bool Grated(DetailHost h) => h.Has("Grate");

        public override bool Takes(DetailHost h, DetailMap map) => IsStep(h) || IsDeck(h) || h.Name == "Stringer";
        public override bool Replaces(DetailHost h) => IsStep(h) || IsDeck(h) && Grated(h);

        public override void Draw(DetailHost h, DetailMap map, DetailSink s)
        {
            if (h.Name == "Stringer") { Stringer(h, map, s); return; }
            if (IsDeck(h)) { Deck(h, map, s); return; }
            string flight = Parent(h);
            bool solid = false;
            foreach (var o in map.Near(h.World(new Vector3(0f, -h.Size.y * 0.5f - 0.02f, 0f)), 0.05f)) if (o.Kind == HostKind.Stair && o.Name.StartsWith("StepFill", StringComparison.Ordinal) && Parent(o) == flight) solid = true;
            if (h.Has("Planks")) Wooden(h, s);
            else if (h.Has("Concrete") || h.Has("Floor") || h.Has("Block")) Concrete(h, s);
            else if (solid) Clad(h, s);
            else if (Grated(h)) Grating(h, s);
            else Folded(h, s);
        }

        private static string Parent(DetailHost h) { int c = h.Path.LastIndexOf('/'); return c > 0 ? h.Path.Substring(0, c) : ""; }
        private static Quaternion Turn(float y) => Quaternion.AngleAxis(y, Vector3.up);

        // ------------------------------------------------------------------------------------------------ steps

        /// <summary>Second hole of a tread end plate behind the first one, by the depth of the tread (DIN 24531).</summary>
        private static float Second(float depth) => depth < 0.25f ? 0.11f : depth < 0.29f ? 0.12f : 0.18f;

        /// <summary>Grating tread of 30 x 4 bars and cross rods between two end plates with bolts, perforated nosing in front.</summary>
        private static void Grating(DetailHost h, DetailSink s)
        {
            var r = new DetailRng(h.Seed, 11);
            float x = h.Size.x * 0.5f, y = h.Size.y * 0.5f, z0 = -h.Size.z * 0.5f - 0.012f, z1 = h.Size.z * 0.5f;
            const float Nose = 0.034f;
            float roll = r.Range(-0.25f, 0.25f) * Mathf.Deg2Rad;
            float sag = r.Chance(0.15f) ? r.Range(0.002f, 0.004f) : 0f;
            bool kink = r.Chance(0.08f);
            s.At = DetailSink.Matrix(Vector3.zero, new Vector3(Mathf.Cos(roll), Mathf.Sin(roll), 0f), new Vector3(-Mathf.Sin(roll), Mathf.Cos(roll), 0f), Vector3.forward);
            s.Begin(DetailMat.Host);
            TreadBars(s, new Vector3(0f, y, (z0 + Nose + z1) * 0.5f), h.Size.x - 0.01f, z1 - z0 - Nose, kink);
            for (int i = -1; i <= 1; i += 2) EndPlate(s, i * (x - 0.003f), 0.004f, y, z0, z1 - 0.001f);
            // nosing: rounded edge with a small raised lip, sometimes trodden down in the middle
            var nose = new DetailSection(new[] { new Vector2(-0.017f, -0.004f), new Vector2(-0.017f, 0f), new Vector2(0.009f, 0f), new Vector2(0.011f, 0.001f), new Vector2(0.014f, 0.001f), new Vector2(0.017f, -0.006f), new Vector2(0.017f, -0.036f), new Vector2(0.012f, -0.036f), new Vector2(0.012f, -0.008f), new Vector2(0.009f, -0.004f) },
                new[] { new Vector2(-0.017f, -0.03f), new Vector2(-0.017f, 0f), new Vector2(0.017f, 0f), new Vector2(0.017f, -0.036f) }, 0.028f);
            var from = new Vector3(-x, y + 0.001f, z0 + 0.017f);
            var to = new Vector3(x, y + 0.001f, z0 + 0.017f);
            if (sag > 0f) DetailKit.Sweep(s, nose, new[] { from, new Vector3(0f, y + 0.001f - sag, z0 + 0.017f), to }, Vector3.up);
            else DetailKit.Bar(s, nose, from, to, Vector3.up);
            s.End();
            // the punched holes of the plate, two staggered rows
            s.Begin(DetailMat.DarkMetal, false, 12f);
            if (s.Level(0))
                for (int row = 0; row < 2; row++)
                    for (float u = -x + 0.05f + row * 0.0475f; u <= x - 0.05f; u += 0.095f)
                    {
                        float top = y + 0.0016f - sag * (1f - Mathf.Abs(u) / x), w = z0 + 0.011f + row * 0.013f;
                        float a = u - 0.011f, b = u + 0.011f;
                        s.Quad(new Vector3(a, top, w - 0.0035f), new Vector3(b, top, w - 0.0035f), new Vector3(b, top, w + 0.0035f), new Vector3(a, top, w + 0.0035f), Vector3.up);
                    }
            s.End();
            TreadBolts(h, s, r, x - 0.005f, y, z0, z1);
            s.At = Matrix4x4.identity;
        }

        /// <summary>Two bolt heads in each end plate, seen from the other side of the tread; now and then one is gone.</summary>
        private static void TreadBolts(DetailHost h, DetailSink s, DetailRng r, float x, float y, float z0, float z1)
        {
            s.Begin(DetailMat.DarkMetal, false, 9f);
            for (int i = -1; i <= 1; i += 2)
                for (int k = 0; k < 2; k++)
                {
                    if (r.Chance(0.08f)) continue;
                    DetailKit.Drum(s, new Vector3(i * x, y - 0.055f, z0 + 0.035f + k * Second(z1 - z0)), new Vector3(-i, 0f, 0f), 0.0095f, 0.008f, 0f, 6, false);
                }
            s.End();
        }

        /// <summary>End plate of a tread: 70 high in front, 30 high at the back with a 30 mm chamfer. The last three levels keep a plain box.</summary>
        private static void EndPlate(DetailSink s, float x, float thick, float top, float z0, float z1)
        {
            float a = x - thick * 0.5f, b = x + thick * 0.5f, low = top - 0.07f;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                if (l >= 2)
                {
                    // as far as this only the two faces count; at the last level a plate of 68 mm is a sliver
                    if (l < 4) DetailKit.One(s, l, new Vector3(x, top - 0.034f, (z0 + z1) * 0.5f), new Vector3(thick + 0.002f, 0.068f, z1 - z0), Quaternion.identity, DetailKit.Faces.Top | DetailKit.Faces.Bottom | DetailKit.Faces.Front | DetailKit.Faces.Back);
                    continue;
                }
                var p = new[] { new Vector2(z0, top), new Vector2(z1, top), new Vector2(z1, top - 0.03f), new Vector2(z1 - 0.03f, low), new Vector2(z0, low) };
                Vector3 At(int i, float u) => new Vector3(u, p[i].y, p[i].x);
                for (int k = 0; k < 2; k++)
                {
                    float u = k == 0 ? a : b;
                    Vector3 n = k == 0 ? Vector3.left : Vector3.right;
                    s.Tri(At(0, u), At(1, u), At(2, u), n);
                    s.Tri(At(0, u), At(2, u), At(3, u), n);
                    s.Tri(At(0, u), At(3, u), At(4, u), n);
                }
                for (int i = 0; i < p.Length; i++)
                {
                    int j = (i + 1) % p.Length;
                    var n = new Vector3(0f, p[j].x - p[i].x, -(p[j].y - p[i].y)).normalized;
                    s.Quad(At(i, a), At(j, a), At(j, b), At(i, b), n);
                }
            }
        }

        /// <summary>Bearing bars along x with cross rods; half as many of double width at the second level, then a closed plate.</summary>
        private static void TreadBars(DetailSink s, Vector3 top, float width, float depth, bool kink)
        {
            const float Deep = 0.03f;
            int n = Mathf.Max(2, Mathf.RoundToInt(depth / 0.034f));
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                if (l >= 2) { DetailKit.One(s, l, top - Vector3.up * (Deep * 0.5f), new Vector3(width, Deep, depth), Quaternion.identity, l >= 3 ? DetailKit.Faces.Ends | DetailKit.Faces.Back : DetailKit.Faces.Ends); continue; }
                int m = n / (l + 1);
                float bar = 0.004f * (l + 1), p = depth / m;
                for (int i = 0; i < m; i++)
                {
                    Vector3 c = top + new Vector3(0f, -Deep * 0.5f, -depth * 0.5f + (i + 0.5f) * p);
                    if (i > 0 || l > 0 || !kink) { DetailKit.One(s, l, c, new Vector3(width, Deep, bar), Quaternion.identity, DetailKit.Faces.Ends); continue; }
                    // the front bar has been hit and is kinked down at mid span
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float a = Mathf.Atan(0.006f / (width * 0.5f)) * Mathf.Rad2Deg;
                        DetailKit.One(s, l, c + new Vector3(k * width * 0.25f, -0.003f, 0f), new Vector3(width * 0.5f, Deep, bar), Quaternion.AngleAxis(k * a, Vector3.forward), DetailKit.Faces.Ends);
                    }
                }
                if (l > 0) continue;
                // cross rods pressed into the bars: flat ribbons seen from above and from below
                int rods = Mathf.Max(2, Mathf.RoundToInt(width / 0.038f));
                float z0 = top.z - (depth - p) * 0.5f, z1 = top.z + (depth - p) * 0.5f, y1 = top.y - 0.001f, y0 = y1 - 0.00012f;
                for (int i = 0; i < rods; i++)
                {
                    float u = -width * 0.5f + (i + 0.5f) * width / rods;
                    s.Quad(new Vector3(u - 0.0025f, y1, z0), new Vector3(u + 0.0025f, y1, z0), new Vector3(u + 0.0025f, y1, z1), new Vector3(u - 0.0025f, y1, z1), Vector3.up);
                    s.Quad(new Vector3(u - 0.0025f, y0, z0), new Vector3(u + 0.0025f, y0, z0), new Vector3(u + 0.0025f, y0, z1), new Vector3(u - 0.0025f, y0, z1), Vector3.down);
                }
            }
        }

        /// <summary>Tread of 6 mm plate folded down in front and at the back, ribs along the edge, angles under its ends.</summary>
        private static void Folded(DetailHost h, DetailSink s)
        {
            var r = new DetailRng(h.Seed, 12);
            float x = h.Size.x * 0.5f, y = h.Size.y * 0.5f, f = h.Size.z * 0.5f + 0.015f, b = -h.Size.z * 0.5f, t = 0.006f;
            Vector2 P(float u, float v) => new Vector2(u, v);
            var fold = new DetailSection(new[] { P(f, -0.05f), P(f, -0.011f), P(f - 0.004f, -0.003f), P(f - 0.012f, 0f), P(b, 0f), P(b, -0.045f), P(b + t, -0.045f), P(b + t, -t), P(f - 0.013f, -t), P(f - t, -0.013f), P(f - t, -0.05f) },
                new[] { P(f, -0.05f), P(f, 0f), P(b, 0f), P(b, -0.045f) }, 0.04f);
            s.Begin(DetailMat.Host);
            // along +x the right of the way is -z: the front
            DetailKit.Bar(s, fold, new Vector3(-x, y, 0f), new Vector3(x, y, 0f), Vector3.up);
            for (int i = 0; i < 3; i++) DetailKit.Box(s, new Vector3(0f, y + 0.0012f, -f + 0.024f + i * 0.02f), new Vector3(h.Size.x - 0.05f, 0.0034f, 0.008f), 0f, DetailKit.Faces.Bottom);
            // end plates that carry it, with their bolts
            float front = -f + t + 0.001f, back = -b - t - 0.001f, under = y - t - 0.0005f;
            for (int i = -1; i <= 1; i += 2) EndPlate(s, i * (x - 0.0045f), 0.006f, under, front, back);
            s.End();
            TreadBolts(h, s, r, x - 0.0075f, y, -f, -b);
        }

        /// <summary>Plate on a solid body: two or three lengths with a gap, a lip over the edge, a riser plate with dents, countersunk bolts.</summary>
        private static void Clad(DetailHost h, DetailSink s)
        {
            var r = new DetailRng(h.Seed);
            float x = h.Size.x * 0.5f, y = h.Size.y * 0.5f, z = h.Size.z * 0.5f;
            int n = Mathf.Max(1, Mathf.RoundToInt(h.Size.x / 1.55f));
            float len = h.Size.x / n;
            const float Over = 0.018f, Lip = 0.034f;
            for (int i = 0; i < n; i++)
            {
                s.Begin(DetailMat.Host);
                float x0 = -x + i * len, x1 = x0 + len, g0 = i > 0 ? 0.003f : 0f, g1 = i + 1 < n ? 0.003f : 0f;
                float lift = r.Range(0f, 0.004f), tilt = r.Range(-0.0025f, 0.0025f);
                bool sprung = r.Chance(0.14f);      // a corner that has come up
                // the body: back, sides and what shows in the gaps
                DetailKit.Box(s, new Vector3((x0 + x1) * 0.5f, -0.004f, 0.001f), new Vector3(len, h.Size.y - 0.008f, h.Size.z - 0.002f), 0f,
                    DetailKit.Faces.Bottom | (i > 0 ? DetailKit.Faces.Left : 0) | (i + 1 < n ? DetailKit.Faces.Right : 0) | DetailKit.Faces.Front);
                // riser plate, 4 mm proud
                DetailKit.Box(s, new Vector3((x0 + g0 + x1 - g1) * 0.5f, -0.012f, -z - 0.002f + r.Range(0f, 0.0015f)), new Vector3(len - g0 - g1, h.Size.y - 0.03f, 0.006f), 0f, DetailKit.Faces.Front);
                Plate(s, x0 + g0, x1 - g1, y + 0.0015f, -z - Over, z, Lip, lift + tilt, lift - tilt, sprung ? 0.02f : 0f, r.Chance(0.5f));
                s.End();
                s.Begin(DetailMat.DarkMetal, false, 25f);
                for (int k = 0; k < 4; k++)
                {
                    float u = (k & 1) == 0 ? x0 + 0.07f : x1 - 0.07f, w = k < 2 ? -z + 0.05f : z - 0.06f;
                    if (r.Chance(0.12f)) continue;
                    DetailKit.Drum(s, new Vector3(u, y + 0.0014f + lift, w), Vector3.up, 0.013f, 0.003f, 0.001f, 8, false);
                }
                s.End();
            }
        }

        /// <summary>Tread plate with a rounded lip, its back edge on the step; the two ends may lie higher by a few millimetres.</summary>
        private static void Plate(DetailSink s, float x0, float x1, float y, float front, float back, float lip, float up0, float up1, float corner, bool left)
        {
            const float T = 0.006f;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                var p = e < 0.0025f ? new[] { new Vector2(back, 0f), new Vector2(front + 0.01f, 0f), new Vector2(front + 0.003f, -0.003f), new Vector2(front, -0.01f), new Vector2(front, -lip) }
                    : new[] { new Vector2(back, 0f), new Vector2(front, 0f), new Vector2(front, -lip) };
                bool rim = T > e * 0.5f;
                float h0 = e < 0.0045f ? up0 : 0f, h1 = e < 0.0045f ? up1 : 0f, c0 = e < 0.012f && left ? corner : 0f, c1 = e < 0.012f && !left ? corner : 0f;
                Vector3 A(int i, float d) => new Vector3(x0, y + p[i].y + h0 + (i > 0 ? c0 : 0f) - d, p[i].x);
                Vector3 B(int i, float d) => new Vector3(x1, y + p[i].y + h1 + (i > 0 ? c1 : 0f) - d, p[i].x);
                for (int i = 0; i + 1 < p.Length; i++)
                {
                    Vector3 n = Vector3.Cross(B(i, 0f) - A(i, 0f), A(i + 1, 0f) - A(i, 0f));
                    if (n.y < -1e-6f || Mathf.Abs(n.y) <= 1e-6f && n.z > 0f) n = -n;
                    s.Quad(A(i, 0f), B(i, 0f), B(i + 1, 0f), A(i + 1, 0f), n);
                }
                if (!rim) continue;
                int k = p.Length - 1;
                // the ends of the plate, the lower edge of the lip and its inner side
                s.Quad(A(0, 0f), A(1, 0f), A(1, T), A(0, T), Vector3.left);
                s.Quad(B(0, 0f), B(1, 0f), B(1, T), B(0, T), Vector3.right);
                Vector3 In(Vector3 v) => v + Vector3.forward * T;
                s.Quad(A(k, 0f), B(k, 0f), In(B(k, 0f)), In(A(k, 0f)), Vector3.down);
                s.Quad(In(A(k, 0f)), In(B(k, 0f)), In(B(1, T)), In(A(1, T)), Vector3.forward);
                s.Quad(A(1, T), B(1, T), new Vector3(x1, y - T + h1, front + 0.03f), new Vector3(x0, y - T + h0, front + 0.03f), Vector3.down);
                // the cut ends of the lip, fans round a point inside it
                for (int i = 1; i <= k; i++)
                {
                    s.Tri(A(i, 0f), i < k ? A(i + 1, 0f) : In(A(k, 0f)), new Vector3(x0, y + h0 - T, front + T), Vector3.left);
                    s.Tri(B(i, 0f), i < k ? B(i + 1, 0f) : In(B(k, 0f)), new Vector3(x1, y + h1 - T, front + T), Vector3.right);
                }
                s.Tri(A(1, 0f), A(1, T), new Vector3(x0, y + h0 - T, front + T), Vector3.left);
                s.Tri(B(1, 0f), B(1, T), new Vector3(x1, y + h1 - T, front + T), Vector3.right);
            }
        }

        /// <summary>A stretch of broken edge: how deep the break goes (z and y from the arris added) at its ends and at two places between.
        /// The two places sit off the thirds and lean differently, so the outline is ragged.</summary>
        private struct Break
        {
            public float A, B, D0, D1, D2, D3, P1, P2, Split, Lean;
            public float Depth(float x, int level, out float split)
            {
                split = Split;
                if (x < A - 1e-4f || x > B + 1e-4f) return 0f;
                float t = Mathf.Clamp01((x - A) / (B - A));
                if (level > 0) return t < P1 ? Mathf.Lerp(D0, D1, t / P1) : Mathf.Lerp(D1, D3, (t - P1) / (1f - P1));
                split = Split + (t < P1 ? Lean : t < (P1 + P2) * 0.5f ? Lean * 0.5f : -Lean);
                return t < P1 ? Mathf.Lerp(D0, D1, t / P1) : t < P2 ? Mathf.Lerp(D1, D2, (t - P1) / (P2 - P1)) : Mathf.Lerp(D2, D3, (t - P2) / (1f - P2));
            }
            public void Stations(List<float> xs, int level)
            {
                xs.Add(A); xs.Add(B); xs.Add(Mathf.Lerp(A, B, P1));
                if (level == 0) xs.Add(Mathf.Lerp(A, B, P2));
            }
        }

        /// <summary>What one cast step looks like, all drawn from its seed before any level is written.</summary>
        private sealed class CastStep
        {
            public float H, F, Back, Half, Joint, Low, Wear;
            public int LowSide;
            public bool Steel;
            public float LaneA, LaneB;
            public readonly List<Break> Breaks = new List<Break>();
            public float GapA = 1f, GapB = -1f;      // where the steel angle is gone

            private float Lane(float x)
            {
                float a = (x - LaneA) / 0.35f, b = (x - LaneB) / 0.35f;
                return Mathf.Min(1f, Mathf.Exp(-a * a) + Mathf.Exp(-b * b));
            }

            private float Depth(float x, int level, out float split)
            {
                float d = 0f; split = 0.5f;
                foreach (var k in Breaks) { float v = k.Depth(x, level, out float lean); if (v > d) { d = v; split = lean; } }
                return d;
            }

            /// <summary>Side view of the step at x as (z, y), from the back over tread, nosing and riser down to the foot.</summary>
            public void Profile(float x, int level, List<Vector2> p)
            {
                p.Clear();
                float H = this.H, F = this.F;
                if (level >= 2)
                {
                    p.Add(new Vector2(Back, H)); p.Add(new Vector2(F + 0.016f, H)); p.Add(new Vector2(F, H - 0.016f));
                    p.Add(new Vector2(F, H - 0.046f)); p.Add(new Vector2(F + 0.018f, H - 0.052f)); p.Add(new Vector2(F + 0.018f, -H));
                }
                float w = Lane(x), dip = Wear * w, d = level < 2 ? Depth(x, level, out float split) : Depth(x, 1, out split);
                bool end = level == 0 && Mathf.Abs(x) > Half - 1e-4f;
                bool nearEnd = Mathf.Abs(x) > Half - 0.02f;
                if (level < 2)
                {
                    p.Add(new Vector2(Back, H));
                    if (Steel)
                    {
                        // the seat of the angle; where the angle is gone it is what is left of the concrete
                        p.Add(new Vector2(F + 0.0485f, H - 0.0012f * w));
                        p.Add(new Vector2(F + 0.0465f, H - 0.007f));
                        p.Add(new Vector2(F + 0.006f, H - 0.007f));
                        p.Add(new Vector2(F + 0.006f, H - 0.052f));
                    }
                    else
                    {
                        p.Add(new Vector2(F + 0.1f, H));
                        float deep = nearEnd ? 0f : 0.0055f - 0.003f * w;
                        if (level == 0)
                            for (int i = 0; i < 3; i++)
                            {
                                float c = 0.078f - i * 0.022f, g = d > c - 0.008f ? 0f : deep;
                                p.Add(new Vector2(F + c + 0.0045f, H)); p.Add(new Vector2(F + c, H - g)); p.Add(new Vector2(F + c - 0.0045f, H));
                            }
                        else
                        {
                            float g = d > 0.048f ? 0f : deep * 1.2f;
                            p.Add(new Vector2(F + 0.063f, H)); p.Add(new Vector2(F + 0.056f, H - g)); p.Add(new Vector2(F + 0.049f, H));
                        }
                        float r = 0.012f + 0.012f * w;
                        int n = level == 0 ? 3 : 2;
                        for (int i = 0; i <= n; i++)
                        {
                            float a = Mathf.PI * 0.5f * i / n;
                            p.Add(new Vector2(F + r * (1f - Mathf.Sin(a)), H - r * (1f - Mathf.Cos(a))));
                        }
                        p.Add(new Vector2(F, H - 0.042f));
                        p.Add(new Vector2(F + 0.004f, H - 0.046f));
                    }
                    p.Add(new Vector2(F + 0.018f, H - 0.052f));
                    p.Add(new Vector2(F + 0.018f, -H + 0.008f));
                    p.Add(new Vector2(F + 0.026f, -H + 0.004f));
                    p.Add(new Vector2(F + 0.018f, -H));
                }
                float groove = level < 2 && Mathf.Abs(x - Joint) < 0.001f ? 0.01f : 0f;
                float low = level < 2 && (x - Joint) * LowSide > 0.001f ? Low : 0f;
                for (int i = 0; i < p.Count; i++)
                {
                    Vector2 q = p[i];
                    float front = Mathf.Clamp01((F + 0.1f - q.x) / 0.07f);
                    if (!Steel && level < 2 && q.y > H - 0.038f) q.y -= dip * front;
                    if (q.y > H - 0.06f) q.y -= low * front;
                    // broken: whatever stands out past the plane of the break is moved back onto it
                    float need = d - (q.x - F) - (H - q.y);
                    if (need > 0f && q.y > H - 0.053f)
                    {
                        q.x += need * split; q.y -= need * (1f - split);
                        // a deep break stops at the underside of the lip and runs back into it, it never folds under
                        if (q.y < H - 0.05f) { q.y = H - 0.05f; q.x = F + d - 0.05f; }
                    }
                    if (groove > 0f && i < p.Count - 3)
                    {
                        if (q.y > H - 0.03f) q.y -= q.x < F + 0.012f ? groove * 0.7f : groove;
                        if (q.x < F + 0.03f) q.x += q.y > H - 0.03f ? groove * 0.7f : groove;
                    }
                    // form chamfer round the two ends
                    if (end) { q.y = Mathf.Min(q.y, H - 0.012f); if (q.x < F + 0.03f) q.x += 0.012f; }
                    p[i] = q;
                }
            }
        }

        private static CastStep Cast(DetailHost h)
        {
            var r = new DetailRng(h.Seed, 31);
            var c = new CastStep { H = h.Size.y * 0.5f, F = -h.Size.z * 0.5f, Back = h.Size.z * 0.5f, Half = h.Size.x * 0.5f, Steel = h.Centre.x > 0f };
            float wide = h.Size.x;
            c.LaneA = -0.2f * wide; c.LaneB = 0.17f * wide;
            int step = h.Name.Length > 0 ? h.Name[h.Name.Length - 1] - '0' : 0;
            c.Joint = ((step & 1) == 1 ? -0.13f : 0.12f) * wide + r.Range(-0.06f, 0.06f);
            c.Low = r.Range(0.0008f, 0.0025f); c.LowSide = r.Chance(0.5f) ? 1 : -1;
            c.Wear = r.Range(0.004f, 0.009f);
            float x = c.Half;
            if (c.Steel)
            {
                if (r.Chance(0.3f))
                {
                    float len = r.Range(0.18f, 0.4f);
                    bool left = r.Chance(0.5f);
                    c.GapA = left ? -x : x - len; c.GapB = left ? -x + len : x;
                    float inner = left ? c.GapB : c.GapA;
                    // the concrete broke away with the piece: ragged, deepest towards the end of the step
                    float d0 = left ? r.Range(0.05f, 0.075f) : 0.016f, d3 = left ? 0.016f : r.Range(0.05f, 0.075f);
                    c.Breaks.Add(new Break { A = c.GapA, B = c.GapB, D0 = d0, D1 = r.Range(0.05f, 0.072f), D2 = r.Range(0.018f, 0.034f), D3 = d3, P1 = r.Range(0.22f, 0.4f), P2 = r.Range(0.6f, 0.8f), Split = r.Range(0.4f, 0.6f), Lean = r.Range(-0.15f, 0.15f) });
                }
            }
            else
            {
                int chips = 2 + (int)r.Range(0f, 2.99f);
                for (int i = 0; i < chips; i++)
                {
                    float len = r.Range(0.05f, 0.18f);
                    // most where the boots land
                    float at = r.Chance(0.55f) ? (r.Chance(0.5f) ? c.LaneA : c.LaneB) + r.Range(-0.3f, 0.3f) : r.Range(-x + 0.15f, x - 0.15f);
                    at = Mathf.Clamp(at - len * 0.5f, -x + 0.1f, x - 0.1f - len);
                    float d = 0.022f + r.Range(0.008f, 0.022f) * 1.6f;
                    // one flank steep, as a piece that was knocked off
                    float p1 = r.Range(0.1f, 0.3f), p2 = r.Range(0.55f, 0.82f);
                    if (r.Chance(0.5f)) { float t = p1; p1 = 1f - p2; p2 = 1f - t; }
                    c.Breaks.Add(new Break { A = at, B = at + len, D0 = 0f, D1 = d * r.Range(0.85f, 1.2f), D2 = d * r.Range(0.55f, 1f), D3 = 0f, P1 = p1, P2 = p2, Split = r.Range(0.42f, 0.58f), Lean = r.Range(-0.2f, 0.2f) });
                }
                if (r.Chance(0.2f))
                {
                    float len = r.Range(0.2f, 0.32f), at = r.Range(-x + 0.2f, x - 0.2f - len);
                    c.Breaks.Add(new Break { A = at, B = at + len, D0 = 0f, D1 = r.Range(0.068f, 0.076f), D2 = r.Range(0.062f, 0.072f), D3 = 0f, P1 = 0.18f, P2 = 0.78f, Split = r.Range(0.45f, 0.55f), Lean = r.Range(-0.1f, 0.1f) });
                    // deeper bites in the floor of the spall, so it is a broken face and not a sawn one
                    for (int i = 0; i < 2; i++)
                    {
                        float from = at + len * (0.14f + i * 0.4f + r.Range(0f, 0.08f)), wide2 = len * r.Range(0.2f, 0.3f);
                        c.Breaks.Add(new Break { A = from, B = from + wide2, D0 = 0.056f, D1 = r.Range(0.078f, 0.09f), D2 = r.Range(0.07f, 0.084f), D3 = 0.056f, P1 = 0.3f, P2 = 0.6f, Split = i == 0 ? r.Range(0.26f, 0.36f) : r.Range(0.62f, 0.72f), Lean = 0f });
                    }
                }
                for (int i = -1; i <= 1; i += 2)
                {
                    if (!r.Chance(0.4f)) continue;
                    float len = r.Range(0.04f, 0.09f), d = r.Range(0.045f, 0.065f);
                    var k = new Break { A = i < 0 ? -x : x - len, B = i < 0 ? -x + len : x, P1 = 0.33f, P2 = 0.67f, Split = r.Range(0.4f, 0.6f), Lean = r.Range(-0.15f, 0.15f) };
                    k.D0 = i < 0 ? d : 0f; k.D3 = i < 0 ? 0f : d; k.D1 = Mathf.Lerp(k.D0, k.D3, 0.33f) + 0.008f; k.D2 = Mathf.Lerp(k.D0, k.D3, 0.67f);
                    c.Breaks.Add(k);
                }
            }
            return c;
        }

        /// <summary>The body lofted along x through its side view, closed at both ends; open below and behind, where it lies on concrete.</summary>
        private static void Body(DetailSink s, CastStep c, int l)
        {
            float x = c.Half;
            var xs = new List<float> { -x, x };
            if (l == 0) { xs.Add(-x + 0.012f); xs.Add(x - 0.012f); }
            if (l < 2)
            {
                if (!c.Steel) { xs.Add(-x + 0.06f); xs.Add(x - 0.06f); }
                xs.Add(c.LaneA); xs.Add(c.LaneB);
                if (l == 0)
                    for (int i = -1; i <= 1; i += 2) { xs.Add(c.LaneA + i * 0.3f); xs.Add(c.LaneB + i * 0.3f); }
            }
            foreach (var k in c.Breaks)
                if (l < 2 || Mathf.Max(k.D1, k.D2) > 0.062f) k.Stations(xs, Mathf.Min(l, 1));
            // the joint keeps its own three stations; others closer than 4 mm to one another are one
            if (l < 2)
            {
                xs.RemoveAll(v => Mathf.Abs(v - c.Joint) < 0.01f);
                xs.Add(c.Joint - 0.006f); xs.Add(c.Joint); xs.Add(c.Joint + 0.006f);
            }
            xs.Sort();
            var keep = new List<float> { -x };
            foreach (float v in xs) if (v - keep[keep.Count - 1] > 0.004f && v < x - 0.004f) keep.Add(v);
            keep.Add(x);
            xs = keep;

            List<Vector2> a = new List<Vector2>(24), b = new List<Vector2>(24);
            c.Profile(xs[0], l, a);
            End(s, c, xs[0], a, Vector3.left);
            for (int i = 1; i < xs.Count; i++)
            {
                c.Profile(xs[i], l, b);
                for (int j = 0; j + 1 < a.Count; j++)
                {
                    Vector3 p0 = new Vector3(xs[i - 1], a[j].y, a[j].x), p1 = new Vector3(xs[i], b[j].y, b[j].x);
                    Vector3 p2 = new Vector3(xs[i], b[j + 1].y, b[j + 1].x), p3 = new Vector3(xs[i - 1], a[j + 1].y, a[j + 1].x);
                    Face(s, p0, p1, p2);
                    Face(s, p0, p2, p3);
                }
                var t = a; a = b; b = t;
            }
            End(s, c, xs[xs.Count - 1], a, Vector3.right);
        }

        /// <summary>A face of a loft: corners taken along x first and then down the side view give the outward side.</summary>
        private static void Face(DetailSink s, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-14f) return;
            s.Tri(a, b, c, n.normalized);
        }

        private static void End(DetailSink s, CastStep c, float x, List<Vector2> p, Vector3 n)
        {
            var middle = new Vector3(x, -0.01f, 0.02f);
            Vector3 At(Vector2 q) => new Vector3(x, q.y, q.x);
            for (int j = 0; j + 1 < p.Count; j++) s.Tri(middle, At(p[j]), At(p[j + 1]), n);
            var corner = new Vector3(x, -c.H, c.Back);
            s.Tri(middle, At(p[p.Count - 1]), corner, n);
            s.Tri(middle, corner, At(p[0]), n);
        }

        /// <summary>Steel angle cast into the arris between x0 and x1; lifted: metres its end at x1 (or x0) has come up.</summary>
        private static void Angle(DetailSink s, CastStep c, int l, float x0, float x1, float lift0, float lift1)
        {
            float H = c.H, F = c.F;
            var p = l == 0 ? new[] { new Vector2(F + 0.048f, H - 0.0045f), new Vector2(F + 0.048f, H + 0.0015f), new Vector2(F + 0.0015f, H + 0.0015f), new Vector2(F - 0.0015f, H - 0.0015f), new Vector2(F - 0.0015f, H - 0.05f), new Vector2(F + 0.0065f, H - 0.05f) }
                : l == 1 ? new[] { new Vector2(F + 0.048f, H - 0.0045f), new Vector2(F + 0.048f, H + 0.0015f), new Vector2(F - 0.0015f, H + 0.0015f), new Vector2(F - 0.0015f, H - 0.05f), new Vector2(F + 0.0065f, H - 0.05f) }
                : new[] { new Vector2(F + 0.048f, H + 0.002f), new Vector2(F - 0.0018f, H + 0.002f), new Vector2(F - 0.0018f, H - 0.05f) };
            var xs = new List<float> { x0, x1 };
            if (lift0 > 0f) xs.Insert(1, x0 + 0.12f);
            if (lift1 > 0f) xs.Insert(xs.Count - 1, x1 - 0.12f);
            float Up(int i) => i == 0 ? lift0 : i == xs.Count - 1 ? lift1 : 0f;
            for (int i = 1; i < xs.Count; i++)
                for (int j = 0; j + 1 < p.Length; j++)
                {
                    Vector3 p0 = new Vector3(xs[i - 1], p[j].y + Up(i - 1), p[j].x), p1 = new Vector3(xs[i], p[j].y + Up(i), p[j].x);
                    Vector3 p2 = new Vector3(xs[i], p[j + 1].y + Up(i), p[j + 1].x), p3 = new Vector3(xs[i - 1], p[j + 1].y + Up(i - 1), p[j + 1].x);
                    Face(s, p0, p1, p2);
                    Face(s, p0, p2, p3);
                }
            if (l > 1) return;
            // the cut ends: top leg and front leg
            for (int k = 0; k < 2; k++)
            {
                float u = k == 0 ? x0 : x1, up = Up(k == 0 ? 0 : xs.Count - 1);
                Vector3 n = k == 0 ? Vector3.left : Vector3.right;
                Vector3 At(float z, float y) => new Vector3(u, y + up, z);
                s.Quad(At(F - 0.0015f, H + 0.0015f), At(F + 0.048f, H + 0.0015f), At(F + 0.048f, H - 0.0045f), At(F - 0.0015f, H - 0.0045f), n);
                s.Quad(At(F - 0.0015f, H - 0.0045f), At(F + 0.0065f, H - 0.0045f), At(F + 0.0065f, H - 0.05f), At(F - 0.0015f, H - 0.05f), n);
            }
        }

        /// <summary>Precast step: rounded or steel-shod nosing over a set back riser, joints, worn walking lanes and broken places.</summary>
        private static void Concrete(DetailHost h, DetailSink s)
        {
            var c = Cast(h);
            var r = new DetailRng(h.Seed, 32);
            float x = c.Half;
            // the two lengths of angle, their ends and their screws
            float a0 = -x + 0.02f, a1 = c.Joint - 0.003f, b0 = c.Joint + 0.003f, b1 = x - 0.02f;
            if (c.GapB > c.GapA) { if (c.GapA < 0f) a0 = c.GapB; else b1 = c.GapA; }
            float lift = c.Steel && r.Chance(0.18f) ? 0.005f : 0f;
            bool liftLeft = r.Chance(0.5f);

            s.Begin(DetailMat.Host);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                if (l >= 3) { DetailKit.One(s, l, Vector3.zero, h.Size, Quaternion.identity, DetailKit.Faces.Bottom | DetailKit.Faces.Front); continue; }
                Body(s, c, l);
            }
            if (c.Steel)
            {
                s.Mat(DetailMat.Rust);
                for (int l = 0; l < 3; l++)
                {
                    if (!s.Level(l)) continue;
                    Angle(s, c, l, a0, a1, liftLeft ? lift : 0f, 0f);
                    Angle(s, c, l, b0, b1, 0f, liftLeft ? 0f : lift);
                }
            }
            s.End();

            if (c.Steel)
            {
                s.Begin(DetailMat.DarkMetal, false, 25f);
                for (float u = a0 + 0.09f; u < b1 - 0.05f; u += 0.42f)
                {
                    if (r.Chance(0.12f) || Mathf.Abs(u - c.Joint) < 0.03f || lift > 0f && (liftLeft ? u < a0 + 0.12f : u > b1 - 0.12f)) continue;
                    DetailKit.Drum(s, new Vector3(u, c.H + 0.0014f, c.F + 0.028f), Vector3.up, 0.008f, 0.0016f, 0f, 8, false);
                }
                s.End();
            }
            else
            {
                // a bar of the reinforcement shows where a large piece has gone
                foreach (var k in c.Breaks)
                {
                    if (Mathf.Min(k.D1, k.D2) < 0.06f || k.D0 > 0f || k.D3 > 0f) continue;
                    s.Begin(DetailMat.Rust, false, 25f);
                    float len = k.B - k.A;
                    DetailKit.Tube(s, new[] { new Vector3(k.A + len * 0.12f, c.H - 0.046f, c.F + 0.046f), new Vector3(k.A + len * 0.28f, c.H - 0.033f, c.F + 0.031f),
                        new Vector3(k.A + len * 0.7f, c.H - 0.035f, c.F + 0.029f), new Vector3(k.A + len * 0.86f, c.H - 0.048f, c.F + 0.044f) }, 0.0045f, 0.012f, false, 6);
                    s.End();
                }
            }

            // plugs of the form ties on both sides of the body under the step
            if (h.Name.EndsWith("0", StringComparison.Ordinal)) return;
            s.Begin(DetailMat.Host, false, 25f);
            for (int i = -1; i <= 1; i += 2)
                DetailKit.Drum(s, new Vector3(i * (x - 0.0052f), -c.H - 0.09f, 0f), new Vector3(i, 0f, 0f), 0.02f, 0.0028f, 0.001f, 8, false);
            s.End();
        }

        /// <summary>Two boards as tread, one as riser, a cleat under each end.</summary>
        private static void Wooden(DetailHost h, DetailSink s)
        {
            var r = new DetailRng(h.Seed);
            float x = h.Size.x * 0.5f, y = h.Size.y * 0.5f, z = h.Size.z * 0.5f, w = (h.Size.z + 0.02f) * 0.5f;
            const float T = 0.038f;
            s.Begin(DetailMat.Wood);
            for (int i = 0; i < 2; i++)
            {
                float c = -z - 0.02f + w * (i + 0.5f), dy = r.Range(-0.002f, 0.001f);
                DetailKit.Board(s, new Vector3(-x + 0.002f, y - T * 0.5f + dy, c), new Vector3(x - 0.002f, y - T * 0.5f + dy, c), w - 0.005f, T, Vector3.up, h.Seed + i, 0.004f, 0.004f);
            }
            DetailKit.Board(s, new Vector3(-x + 0.002f, -T * 0.5f - 0.005f, -z + 0.0098f), new Vector3(x - 0.002f, -T * 0.5f - 0.005f, -z + 0.0098f), h.Size.y - T + 0.009f, 0.022f, Vector3.back, h.Seed + 5, 0.004f, 0.002f);
            for (int i = -1; i <= 1; i += 2)
            {
                DetailKit.Grain(s, h.Seed + 9 + i, z, 0.024f, 0.045f, false);
                DetailKit.Box(s, new Vector3(i * (x - 0.024f), y - T - 0.024f, 0.012f), new Vector3(0.045f, 0.047f, h.Size.z - 0.03f), 0.002f, DetailKit.Faces.Top);
            }
            s.End();
            s.Begin(DetailMat.DarkMetal, false, 12f);
            for (int i = 0; i < 8; i++) DetailKit.Rivet(s, new Vector3(((i & 1) * 2 - 1) * (x - 0.024f + r.Range(-0.006f, 0.006f)), y - 0.001f, -z - 0.02f + w * ((i >> 2) + ((i & 2) == 0 ? 0.25f : 0.75f))), Vector3.up, 0.008f);
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ stringers

        /// <summary>The flat bar becomes a channel: flanges on its outer side, a splice, plates where it stands and where it hangs.</summary>
        private static void Stringer(DetailHost h, DetailMap map, DetailSink s)
        {
            string flight = Parent(h);
            float side = 0f;
            foreach (var o in map.Near(h.Centre, 0.6f)) if (IsStep(o) && Parent(o) == flight) { side = h.Local(o.Centre).x > 0f ? -1f : 1f; break; }
            if (side == 0f) return;
            float x = h.Size.x * 0.5f, y = h.Size.y * 0.5f, z = h.Size.z * 0.5f;
            const float Flange = 0.031f, T = 0.011f;
            int n = Mathf.CeilToInt(h.Size.z / 4.8f);
            for (int i = 0; i < n; i++)
            {
                float a = -z + h.Size.z * i / n, len = h.Size.z / n;
                s.Begin(DetailMat.Host);
                for (int k = -1; k <= 1; k += 2)
                    DetailKit.Box(s, new Vector3(side * (x + Flange * 0.5f - 0.001f), k * (y - T * 0.5f), a + len * 0.5f), new Vector3(Flange + 0.002f, T, len), 0.002f,
                        (side > 0f ? DetailKit.Faces.Left : DetailKit.Faces.Right) | (i > 0 ? DetailKit.Faces.Back : 0) | (i + 1 < n ? DetailKit.Faces.Front : 0));
                // the open ends of the channel are closed with a plate
                for (int end = -1; end <= 1; end += 2)
                {
                    if (end < 0 ? i > 0 : i + 1 < n) continue;
                    for (int l = 0; l < 2; l++)
                        DetailKit.One(s, l, new Vector3(side * (x + 0.015f), 0f, end * (z - 0.005f)), new Vector3(0.03f, h.Size.y - 0.002f, 0.008f), Quaternion.identity, side > 0f ? DetailKit.Faces.Left : DetailKit.Faces.Right);
                }
                s.End();
                if (i == 0) continue;
                // splice plate over the joint
                s.Begin(DetailMat.Host, false, 40f);
                var q = Quaternion.LookRotation(new Vector3(side, 0f, 0f), Vector3.up);
                DetailKit.Box(s, new Vector3(side * (x + 0.005f), 0f, a), new Vector3(0.32f, h.Size.y - T * 2f - 0.03f, 0.01f), q, 0.002f, DetailKit.Faces.Back);
                for (int k = 0; k < 6; k++) DetailKit.Bolt(s, new Vector3(side * (x + 0.01f), ((k & 1) * 2 - 1) * 0.065f, a + (k / 2 - 1) * 0.1f + (k / 2 == 1 ? 0.03f : 0f)), new Vector3(side, 0f, 0f), 0.014f, true, 0f, k);
                s.End();
            }
            UpperEnd(h, map, s, side);
            // two bolts through the web for each step, where the holes of the tread are
            foreach (var o in map.Near(h.Centre, h.Size.z * 0.5f))
            {
                if (!IsStep(o) || Parent(o) != flight || Mathf.Abs(h.Local(o.Centre).x) > o.Size.x * 0.5f + 0.1f) continue;
                s.Begin(DetailMat.DarkMetal, false, 25f);
                for (int k = -1; k <= 1; k += 2)
                {
                    float depth = o.Size.z + 0.012f;
                    Vector3 p = h.Local(o.World(new Vector3(0f, o.Size.y * 0.5f - 0.055f, -o.Size.z * 0.5f - 0.012f + 0.035f + (k + 1) / 2 * Second(depth))));
                    p.x = side * x;
                    if (Mathf.Abs(p.y) < y - 0.03f && Mathf.Abs(p.z) < z) DetailKit.Bolt(s, p, new Vector3(side, 0f, 0f), 0.013f, false, 0f, o.Id + k);
                }
                s.End();
            }
            // where it meets the floor: a plate with two anchors on its outer side
            for (int end = -1; end <= 1; end += 2)
            {
                Vector3 e = h.World(new Vector3(0f, 0f, end * (z - 0.05f)));
                Vector3 up = h.WorldDir(new Vector3(0f, 0f, end));
                if (up.y > 0f) continue;
                Vector3 way = h.WorldDir(new Vector3(0f, 0f, end)); way.y = 0f; way = way / way.magnitude;
                // go back up the bar until its lower edge leaves the floor
                float floor = map.FloorAt(e + Vector3.up * 0.3f), low = 1e9f, at = 0f;
                for (float t = 0f; t < 0.8f; t += 0.02f)
                {
                    Vector3 p = h.World(new Vector3(0f, -y, end * (z - t)));
                    if (Mathf.Abs(p.y - floor) < low) { low = Mathf.Abs(p.y - floor); at = t; }
                }
                Vector3 foot = h.World(new Vector3(side * (x + 0.05f), -y, end * (z - at))); foot.y = floor;
                if (low > 0.05f) continue;
                s.AtWorld(DetailSink.Matrix(foot, Quaternion.LookRotation(way, Vector3.up)));
                s.Begin(DetailMat.Host, false, 40f);
                DetailKit.FootPlate(s, new Vector3(0f, 0f, -0.06f), Vector3.up, Vector3.right, new Vector2(0.12f, 0.26f), 0.012f, 0.014f, 0.022f);
                s.End();
                s.At = Matrix4x4.identity;
            }
        }

        /// <summary>Where the stringer hangs on the landing: a bolted plate with two welds. The first stringer of a flight also ties it to the other.</summary>
        private static void UpperEnd(DetailHost h, DetailMap map, DetailSink s, float side)
        {
            float x = h.Size.x * 0.5f, z = h.Size.z * 0.5f;
            float up = h.WorldDir(new Vector3(0f, 0f, 1f)).y > 0f ? 1f : -1f;
            float at = up * (z - 0.12f);
            s.Begin(DetailMat.Host, false, 40f);
            for (int l = 0; l < 2; l++)
                DetailKit.One(s, l, new Vector3(side * (x + 0.005f), 0f, at), new Vector3(0.01f, 0.2f, 0.18f), Quaternion.identity, side > 0f ? DetailKit.Faces.Left : DetailKit.Faces.Right);
            for (int k = -1; k <= 1; k += 2) DetailKit.Weld(s, new Vector3(side * x, -0.098f, at + k * 0.091f), new Vector3(side * x, 0.098f, at + k * 0.091f), new Vector3(side, 0f, 0f), 0.008f, h.Seed + k);
            s.End();
            s.Begin(DetailMat.DarkMetal, false, 25f);
            for (int k = 0; k < 4; k++) DetailKit.Bolt(s, new Vector3(side * (x + 0.01f), ((k & 1) * 2 - 1) * 0.065f, at + ((k >> 1) * 2 - 1) * 0.06f), new Vector3(side, 0f, 0f), 0.016f, true, 0f, k * 0.6f);
            s.End();
            if (side > 0f) Tie(h, map, s, side);
        }

        /// <summary>One angle across the flight at mid length, under the treads, unless somebody would walk into it.</summary>
        private static void Tie(DetailHost h, DetailMap map, DetailSink s, float side)
        {
            string flight = Parent(h);
            DetailHost other = null, step = null;
            float best = 1e9f;
            foreach (var o in map.Near(h.Centre, h.Size.z * 0.5f + 0.5f))
            {
                if (Parent(o) != flight) continue;
                if (o != h && o.Name == "Stringer") other = o;
                if (IsStep(o) && Mathf.Abs(h.Local(o.Centre).z) < best) { best = Mathf.Abs(h.Local(o.Centre).z); step = o; }
            }
            if (other == null || step == null) return;
            float x = h.Size.x * 0.5f, far = h.Local(other.Centre).x;
            if (Mathf.Abs(far) < 0.3f) return;
            // its upright leg ends 5 mm under the lower edge of the end plates; mid is its underside
            Vector3 mid = step.World(new Vector3(0f, step.Size.y * 0.5f - 0.115f, 0f));
            if (mid.y - map.FloorAt(mid + Vector3.down * 0.45f) < 2.3f) return;    // from well below, or the step over it counts as floor
            Vector3 p = h.Local(mid), upDir = h.Local(mid + Vector3.up) - p;
            float from = -side * (x - 0.002f), to = far + side * (x - 0.002f);
            s.Begin(DetailMat.DarkMetal, false, 40f);
            DetailKit.Bar(s, DetailSection.L(0.04f, 0.04f, 0.004f), new Vector3(from, p.y, p.z), new Vector3(to, p.y, p.z), upDir);
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ decks

        private static void Deck(DetailHost h, DetailMap map, DetailSink s)
        {
            // deck space: x along the long side, y up from the upper face, z across
            float len = h.Length, wide = h.Thick, t = h.Size.y;
            Vector3 ax = h.LengthOnZ ? new Vector3(0f, 0f, 1f) : new Vector3(1f, 0f, 0f);
            var deck = DetailSink.Matrix(new Vector3(0f, t * 0.5f, 0f), ax, Vector3.up, Vector3.Cross(ax, Vector3.up));
            s.At = deck;
            Vector3 World(float x, float y, float z) => h.World(deck.MultiplyPoint3x4(new Vector3(x, y, z)));
            if (h.Has("Planks")) { Joists(h, s, len, wide, t, World, map); return; }
            float room = World(0f, -t, 0f).y - map.FloorAt(World(len * 0.31f, -t - 0.4f, wide * 0.3f));
            bool grated = Grated(h), low = room < 2.3f;
            if (grated) { GratedDeck(s, h, len, wide, t); Gussets(h, map, s, len, wide, t, deck); }
            else { Chequer(h, map, s, len, wide, deck); Joint(h, map, s, len, wide, deck); }
            // what is at an edge: 0 nothing, the edge is drawn; 1 something stands against it; 2 the next deck or a flight goes on there
            int At(float x, float z)
            {
                int k = 0;
                foreach (var o in map.Near(World(x, -t * 0.5f, z), 0.03f))
                {
                    if (o == h) continue;
                    if (o.Kind == HostKind.Stair || o.Kind == HostKind.Deck && o.Solid) return 2;
                    if (o.Solid && o.Kind != HostKind.Rail) k = 1;
                }
                return k;
            }
            var channel = DetailSection.U(0.18f, 0.066f, 0.008f, 0.011f);
            var r = new DetailRng(h.Seed, 33);
            for (int e = 0; e < 4; e++)
            {
                bool longSide = e < 2;
                float sg = (e & 1) * 2 - 1, run = longSide ? len : wide, off = (longSide ? wide : len) * 0.5f;
                int cells = Mathf.Max(1, Mathf.RoundToInt(run / 0.5f)), from = 0, kind = -1;
                for (int i = 0; i <= cells; i++)
                {
                    float m = -run * 0.5f + (i + 0.5f) * run / cells;
                    int k = i == cells ? -1 : longSide ? At(m, sg * (off + 0.06f)) : At(sg * (off + 0.06f), m);
                    if (k == kind) continue;
                    float a = -run * 0.5f + from * run / cells, b = -run * 0.5f + i * run / cells;
                    if (kind == 0)
                    {
                        // at a corner the long side runs on over the end of the short one
                        bool endA = longSide && !low && from == 0, endB = longSide && !low && i == cells;
                        if (endA) a -= 0.0655f;
                        if (endB) b += 0.0655f;
                        int parts = Mathf.CeilToInt((b - a) / 5.2f);
                        for (int j = 0; j < parts; j++)
                        {
                            float u = a + (b - a) * j / parts, v = a + (b - a) * (j + 1) / parts;
                            Edge(j > 0 ? u + 0.003f : u, j + 1 < parts ? v - 0.003f : v, endA && j == 0, endB && j + 1 == parts);
                            if (j > 0 && !low) Splice(u);
                        }
                    }
                    else if (kind == 1) Closing(a, b);
                    from = i; kind = k;
                }
                Vector3 P(float m, float y, float o) => longSide ? new Vector3(m, y, sg * o) : new Vector3(sg * o, y, m);
                Vector3 P2(float along, float high, float deep) => longSide ? new Vector3(along, high, deep) : new Vector3(deep, high, along);
                void Edge(float a, float b, bool endA, bool endB)
                {
                    Vector3 way = P(1f, 0f, 0f), outward = P(0f, 0f, 1f);
                    s.Begin(grated ? DetailMat.DarkMetal : DetailMat.Host);
                    if (low)
                    {
                        // little room below or a face people take cover at: a flat plate
                        DetailKit.Box(s, P((a + b) * 0.5f, -t * 0.5f, off + 0.004f), P2(b - a, t - 0.004f, 0.01f), 0.002f, (longSide ? (sg > 0 ? DetailKit.Faces.Back : DetailKit.Faces.Front) : (sg > 0 ? DetailKit.Faces.Left : DetailKit.Faces.Right)));
                        Nosing(a, b, off + 0.013f, 0.02f, 0f);
                        s.End();
                        s.Begin(DetailMat.DarkMetal, false, 25f);
                        for (float m = a + 0.2f; m < b; m += 0.6f) DetailKit.Bolt(s, P(m, -t * 0.5f, off + 0.009f), outward, 0.014f, true, 0f, m);
                        s.End();
                        return;
                    }
                    // right of the way = up x way has to be outside
                    bool turn = Vector3.Dot(Vector3.Cross(Vector3.up, way), outward) < 0f;
                    Vector3 p = P(a, -0.09f, off + 0.0325f), q = P(b, -0.09f, off + 0.0325f);
                    DetailKit.Bar(s, channel, turn ? q : p, turn ? p : q, Vector3.up);
                    // welded plate over an end of the channel that stands free
                    for (int l = 0; l < 2; l++)
                    {
                        if (endA) DetailKit.One(s, l, P(a - 0.0035f, -0.09f, off + 0.0325f), P2(0.009f, 0.182f, 0.069f), Quaternion.identity);
                        if (endB) DetailKit.One(s, l, P(b + 0.0035f, -0.09f, off + 0.0325f), P2(0.009f, 0.182f, 0.069f), Quaternion.identity);
                    }
                    Nosing(a, b, off + 0.0695f, 0.03f, 0.003f);
                    s.End();
                    s.Begin(DetailMat.DarkMetal, false, 25f);
                    for (float m = a + 0.45f; m < b - 0.3f; m += 1.5f)
                        for (int k = 0; k < 2; k++) Head(s, P(m, k == 0 ? -0.04f : -0.14f, off + 0.0074f), outward, 0.0105f, 0.009f, m + k);
                    s.End();
                }
                // the angle that edges the deck: top leg on the face, down leg over the outer face
                void Nosing(float a, float b, float outer, float drop, float push)
                {
                    int n = Mathf.Max(1, Mathf.CeilToInt((b - a) / 2.4f));
                    var section = new[] { new Vector2(0f, -drop), new Vector2(0f, -0.0035f), new Vector2(-0.0035f, 0f), new Vector2(-0.045f, 0f), new Vector2(-0.045f, -0.0045f), new Vector2(-0.0045f, -0.0045f), new Vector2(-0.0045f, -drop) };
                    s.Mat(DetailMat.Host);
                    for (int i = 0; i < n; i++)
                    {
                        float u = a + (b - a) * i / n + (i > 0 ? 0.002f : 0f), v = a + (b - a) * (i + 1) / n - (i + 1 < n ? 0.002f : 0f);
                        float y = 0.0047f + r.Range(0f, 0.0008f);
                        Vector3 p = P(u, y, outer), q = P(v, y, outer);
                        if (r.Chance(0.15f)) { Vector3 bent = P(0f, -0.002f, push); if (r.Chance(0.5f)) p += bent; else q += bent; }
                        for (int l = 0; l < 2; l++) if (s.Level(l)) Prism(s, section, p, q, P(0f, 0f, 1f));
                    }
                }
                // plate with four bolts over the joint of two lengths, inside the channel
                void Splice(float m)
                {
                    Vector3 outward = P(0f, 0f, 1f);
                    s.Begin(grated ? DetailMat.DarkMetal : DetailMat.Host);
                    for (int l = 0; l < 2; l++) DetailKit.One(s, l, P(m, -0.09f, off + 0.0115f), P2(0.3f, 0.11f, 0.009f), Quaternion.identity);
                    s.End();
                    s.Begin(DetailMat.DarkMetal, false, 25f);
                    for (int j = 0; j < 4; j++) Head(s, P(m + ((j & 1) * 2 - 1) * 0.095f, -0.09f + ((j >> 1) * 2 - 1) * 0.03f, off + 0.016f), outward, 0.022f, 0.012f, j + m);
                    s.End();
                }
                // where something stands against the edge: the deck is closed with a flat bar
                void Closing(float a, float b)
                {
                    s.Begin(grated ? DetailMat.DarkMetal : DetailMat.Host);
                    for (int l = 0; l < 2; l++) DetailKit.One(s, l, P((a + b) * 0.5f, -t * 0.5f, off), P2(b - a, t - 0.003f, 0.008f), Quaternion.identity);
                    s.End();
                }
            }
            if (low) return;
            Frame(h, map, s, len, wide, t, room, World);
        }

        /// <summary>A bar or angle from a to b with the section given as (out, up), flat ends; written at the level now chosen.</summary>
        private static void Prism(DetailSink s, Vector2[] c, Vector3 a, Vector3 b, Vector3 outward)
        {
            float area = 0f;
            for (int i = 0; i < c.Length; i++) { Vector2 p = c[i], q = c[(i + 1) % c.Length]; area += p.x * q.y - q.x * p.y; }
            float side = area > 0f ? 1f : -1f;
            Vector3 At(Vector3 o, Vector2 p) => o + outward * p.x + Vector3.up * p.y;
            for (int i = 0; i < c.Length; i++)
            {
                Vector2 p = c[i], q = c[(i + 1) % c.Length], g = q - p;
                Vector3 n = (outward * g.y - Vector3.up * g.x) * side;
                s.Quad(At(a, p), At(a, q), At(b, q), At(b, p), n.normalized);
            }
            var tri = DetailKit.Triangulate(c);
            Vector3 way = (b - a).normalized;
            for (int i = 0; i < tri.Count; i += 3)
            {
                s.Tri(At(a, c[tri[i]]), At(a, c[tri[i + 1]]), At(a, c[tri[i + 2]]), -way);
                s.Tri(At(b, c[tri[i]]), At(b, c[tri[i + 1]]), At(b, c[tri[i + 2]]), way);
            }
        }

        /// <summary>A flat hexagon head of d across, h high; written at the near level only.</summary>
        private static void Head(DetailSink s, Vector3 at, Vector3 normal, float d, float h, float turn)
        {
            if (!s.Level(0)) return;
            Vector3 n = normal.normalized, x = Vector3.Cross(Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right, n).normalized, y = Vector3.Cross(n, x);
            Vector3 Rim(int k, float up) { float a = turn + k * Mathf.PI / 3f; return at + (x * Mathf.Cos(a) + y * Mathf.Sin(a)) * (d * 0.57f) + n * up; }
            for (int k = 0; k < 6; k++)
            {
                float m = turn + (k + 0.5f) * Mathf.PI / 3f;
                s.Quad(Rim(k, 0f), Rim(k + 1, 0f), Rim(k + 1, h), Rim(k, h), x * Mathf.Cos(m) + y * Mathf.Sin(m));
            }
            for (int k = 1; k < 5; k++) s.Tri(Rim(0, h), Rim(k, h), Rim(k + 1, h), n);
        }

        /// <summary>A thin plate on the deck with cut edges: corners (x, z) round the outline, their top heights, foot at y0.</summary>
        private static void Tile(DetailSink s, Vector2[] c, float[] top, float y0, float cut)
        {
            var mid = (c[0] + c[1] + c[2] + c[3]) * 0.25f;
            var up = new Vector3[4];
            var down = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                Vector2 p = c[i], q = p + new Vector2(Mathf.Sign(mid.x - p.x), Mathf.Sign(mid.y - p.y)) * cut;
                up[i] = new Vector3(q.x, top[i], q.y);
                down[i] = new Vector3(p.x, y0, p.y);
            }
            void Face(Vector3 a, Vector3 b, Vector3 d, Vector3 e)
            {
                Vector3 n = Vector3.Cross(b - a, e - a);
                if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(d - b, e - b);
                if (n.y < 0f) n = -n;
                s.Quad(a, b, d, e, n.normalized);
            }
            Face(up[0], up[1], up[2], up[3]);
            for (int i = 0; i < 4; i++) Face(down[i], down[(i + 1) % 4], up[(i + 1) % 4], up[i]);
        }

        /// <summary>Chequer plate as it is laid: sheets of 1250 with open joints across and along, screws at their corners, welded patches.</summary>
        private static void Chequer(DetailHost h, DetailMap map, DetailSink s, float len, float wide, Matrix4x4 deck)
        {
            var r = new DetailRng(h.Seed, 31);
            const float Sheet = 1.25f, Gap = 0.004f, Cut = 0.004f, Top = 0.0028f;
            int n = Mathf.Max(1, (int)(len / Sheet));
            if (len - n * Sheet >= 0.5f) n++;
            int across = wide <= 4.5f ? 2 : 4;
            var z = new float[across + 1];
            for (int i = 0; i < n; i++)
            {
                float x0 = -len * 0.5f + i * Sheet, x1 = i + 1 < n ? x0 + Sheet : len * 0.5f;
                z[0] = -wide * 0.5f; z[across] = wide * 0.5f;
                // the joints along the deck do not run through from one row of sheets to the next
                for (int k = 1; k < across; k++) z[k] = -wide * 0.5f + wide * k / across + ((i & 1) * 2 - 1) * r.Range(0.05f, 0.15f);
                float a = i > 0 ? x0 + Gap : x0, b = i + 1 < n ? x1 - Gap : x1;
                var lost = new int[across];
                for (int k = 0; k < across; k++)
                {
                    float c = k > 0 ? z[k] + Gap : z[k], d = k + 1 < across ? z[k + 1] - Gap : z[k + 1];
                    var p = new[] { new Vector2(a, c), new Vector2(b, c), new Vector2(b, d), new Vector2(a, d) };
                    float y = Top + r.Range(0f, 0.001f);
                    var top = new[] { y, y, y, y };
                    // a corner that has come up
                    if (r.Chance(0.11f)) { int q = (int)r.Range(0f, 3.99f); if (Mathf.Abs(p[q].y) < wide * 0.3f) top[q] = 0.007f; }
                    for (int q = 0; q < 4; q++) if (r.Chance(0.12f)) lost[k] |= 1 << q;
                    s.Begin(DetailMat.Host);
                    if (s.Level(0)) Tile(s, p, top, 0.0003f, Cut);
                    s.End();
                }
                // dirt and shadow in the joints, and the screws
                s.Begin(DetailMat.DarkMetal, false, 25f);
                // the joints are still a line at the second level; the screws are not
                for (int l = 0; l < 2; l++)
                {
                    if (!s.Level(l)) continue;
                    void Strip(float u0, float u1, float w0, float w1) => s.Quad(new Vector3(u0, 0.0007f, w0), new Vector3(u1, 0.0007f, w0), new Vector3(u1, 0.0007f, w1), new Vector3(u0, 0.0007f, w1), Vector3.up);
                    if (i > 0) Strip(x0 - Gap, x0 + Gap, -wide * 0.5f, wide * 0.5f);
                    for (int k = 1; k < across; k++) Strip(a, b, z[k] - Gap, z[k] + Gap);
                }
                if (s.Level(0))
                {
                    for (int k = 0; k < across; k++)
                        for (int q = 0; q < 4; q++)
                        {
                            if ((lost[k] & 1 << q) != 0) continue;
                            var c = new Vector3((q & 1) == 0 ? a + 0.05f : b - 0.05f, Top + 0.0006f, q < 2 ? z[k] + 0.055f : z[k + 1] - 0.055f);
                            Vector3 Rim(int j) { float w = q + i + j * Mathf.PI / 3f; return c + new Vector3(Mathf.Cos(w), 0f, Mathf.Sin(w)) * 0.012f; }
                            for (int j = 0; j < 6; j++) s.Tri(c + Vector3.up * 0.0012f, Rim(j), Rim(j + 1), Vector3.up);
                        }
                }
                s.End();
            }
            Patches(h, map, s, len, wide, deck);
        }

        /// <summary>Plates welded over places that rusted or cracked through.</summary>
        private static void Patches(DetailHost h, DetailMap map, DetailSink s, float len, float wide, Matrix4x4 deck)
        {
            var r = new DetailRng(h.Seed, 32);
            int n = len > 15f ? 3 : len > 10f ? 2 : 1;
            for (int i = 0; i < n; i++)
            {
                float lx = r.Range(0.34f, 0.55f), lz = r.Range(0.26f, 0.4f);
                float x = 0f, z = 0f;
                // not under a crate or a post that stands on the deck
                for (int go = 0; go < 6; go++)
                {
                    x = -len * 0.5f + len * (i + r.Range(0.15f, 0.85f)) / n; z = r.Range(-1f, 1f) * (wide * 0.5f - 0.3f - lz * 0.5f);
                    bool covered = false;
                    foreach (var o in map.Near(h.World(deck.MultiplyPoint3x4(new Vector3(x, 0.06f, z))), 0.3f)) if (o != h && o.Solid) covered = true;
                    if (!covered) break;
                }
                var q = Turn(r.Range(-5f, 5f));
                var c = new Vector2[4];
                for (int k = 0; k < 4; k++)
                {
                    Vector3 v = q * new Vector3(((k == 1 || k == 2) ? lx : -lx) * 0.5f, 0f, (k >= 2 ? lz : -lz) * 0.5f);
                    c[k] = new Vector2(x + v.x, z + v.z);
                }
                // an offcut of other stock, so that it does not melt into the chequer plate round it
                s.Begin(DetailMat.Rust, false, 40f);
                for (int l = 0; l < 2; l++) if (s.Level(l)) Tile(s, c, new[] { 0.009f, 0.009f, 0.009f, 0.009f }, 0.0032f, 0.003f);
                // one closed bead round all four sides, its crest over the plate so that the ridge catches the light
                for (int k = 0; k < 4; k++)
                {
                    Vector3 a = new Vector3(c[k].x, 0.0048f, c[k].y), b = new Vector3(c[(k + 1) % 4].x, 0.0048f, c[(k + 1) % 4].y);
                    Vector3 along = (b - a).normalized;
                    // the run thins at its ends: it goes on past the corner so that the four meet
                    DetailKit.Weld(s, a - along * 0.006f, b + along * 0.006f, Vector3.up, 0.012f, DetailRng.Hash(h.Seed, i * 4 + k));
                }
                // screws that held the plate down while it was welded
                s.Mat(DetailMat.DarkMetal);
                for (int k = 0; k < 4; k++)
                {
                    Vector3 v = q * new Vector3(((k == 1 || k == 2) ? 1f : -1f) * (lx * 0.5f - 0.045f), 0f, (k >= 2 ? 1f : -1f) * (lz * 0.5f - 0.045f));
                    Head(s, new Vector3(x + v.x, 0.009f, z + v.z), Vector3.up, 0.022f, 0.004f, k + i);
                }
                s.End();
            }
        }

        /// <summary>Where two chequer decks meet side by side, a cover strip with screws over the joint. Drawn by one of the two.</summary>
        private static void Joint(DetailHost h, DetailMap map, DetailSink s, float len, float wide, Matrix4x4 deck)
        {
            var back = DetailSink.Inverse(deck);
            foreach (var o in map.Near(h.World(new Vector3(0f, h.Size.y * 0.5f, 0f)), len * 0.5f + 0.1f))
            {
                if (o == h || o.Id < h.Id || !IsDeck(o) || Grated(o) || o.Has("Planks")) continue;
                Vector3 min = new Vector3(1e9f, 1e9f, 1e9f), max = -min;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 v = Vector3.Scale(o.Size * 0.5f, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, ((i & 4) >> 1) - 1));
                    v = back.MultiplyPoint3x4(h.Local(o.World(v)));
                    min = Vector3.Min(min, v); max = Vector3.Max(max, v);
                }
                if (Mathf.Abs(max.y) > 0.02f) continue;
                for (int e = 0; e < 4; e++)
                {
                    bool longSide = e < 2;
                    float sg = (e & 1) * 2 - 1, off = (longSide ? wide : len) * 0.5f, half = (longSide ? len : wide) * 0.5f;
                    float near = sg > 0f ? (longSide ? min.z : min.x) : -(longSide ? max.z : max.x);
                    if (Mathf.Abs(near - off) > 0.03f) continue;
                    float a = Mathf.Max(-half, longSide ? min.x : min.z), b = Mathf.Min(half, longSide ? max.x : max.z);
                    if (b - a < 0.5f) continue;
                    Vector3 P(float m, float y, float w) => longSide ? new Vector3(m, y, sg * w) : new Vector3(sg * w, y, m);
                    int n = Mathf.CeilToInt((b - a) / 2.4f);
                    var section = new[] { new Vector2(-0.045f, -0.0055f), new Vector2(-0.038f, 0f), new Vector2(0.038f, 0f), new Vector2(0.045f, -0.0055f) };
                    for (int i = 0; i < n; i++)
                    {
                        float u = a + (b - a) * i / n + (i > 0 ? 0.002f : 0f), v = a + (b - a) * (i + 1) / n - (i + 1 < n ? 0.002f : 0f);
                        s.Begin(DetailMat.Host);
                        for (int l = 0; l < 2; l++) if (s.Level(l)) Prism(s, section, P(u, 0.0112f, off), P(v, 0.0112f, off), P(0f, 0f, 1f));
                        s.End();
                        s.Begin(DetailMat.DarkMetal, false, 25f);
                        for (float m = u + 0.12f; m < v - 0.05f; m += 0.4f) Head(s, P(m, 0.011f, off), Vector3.up, 0.018f, 0.003f, m);
                        s.End();
                    }
                }
            }
        }

        /// <summary>A high landing gets a gusset where each stringer hangs on its edge. The top step lies level with it and is its nosing.</summary>
        private static void Gussets(DetailHost h, DetailMap map, DetailSink s, float len, float wide, float t, Matrix4x4 deck)
        {
            var back = DetailSink.Inverse(deck);
            Vector3 In(Vector3 world) => back.MultiplyPoint3x4(h.Local(world));
            foreach (var o in map.Near(h.World(new Vector3(0f, h.Size.y * 0.5f, 0f)), len * 0.5f + 0.6f))
            {
                if (o.Name != "Stringer") continue;
                float z = o.Size.z * 0.5f, up = o.WorldDir(new Vector3(0f, 0f, 1f)).y > 0f ? 1f : -1f;
                Vector3 end = o.World(new Vector3(0f, 0f, up * z)), v = In(end);
                float ox = Mathf.Abs(v.x) - len * 0.5f, oz = Mathf.Abs(v.z) - wide * 0.5f;
                if (Mathf.Abs(v.y) > 0.4f || Mathf.Max(ox, oz) > 0.35f || Mathf.Max(ox, oz) < -0.2f) continue;
                if (end.y - 0.35f - map.FloorAt(end) < 2.2f) continue;
                bool longSide = oz > ox;
                float sg = Mathf.Sign(longSide ? v.z : v.x), off = (longSide ? wide : len) * 0.5f, run = (longSide ? len : wide) * 0.5f;
                float c = Mathf.Clamp(longSide ? v.x : v.z, 0.02f - run, run - 0.02f);
                // a triangle of plate: along the underside and down the edge
                var q = Quaternion.LookRotation(longSide ? new Vector3(1f, 0f, 0f) : new Vector3(0f, 0f, 1f), Vector3.up);
                Vector3 inward = longSide ? new Vector3(0f, 0f, -sg) : new Vector3(-sg, 0f, 0f);
                float k = Vector3.Dot(q * Vector3.right, inward);
                s.Begin(DetailMat.Host, false, 12f);
                DetailKit.Slab(s, new[] { new Vector2(0f, 0f), new Vector2(0.1f * k, 0f), new Vector2(0f, -0.1f) }, 0.01f, (longSide ? new Vector3(c, -t - 0.001f, sg * off) : new Vector3(sg * off, -t - 0.001f, c)), q);
                s.End();
            }
        }

        /// <summary>Bars across the deck over a closed plate: rounds stop at it, so nothing shows through. Each panel lies a little
        /// differently on its saddle clips; from below, flats on a dark plate read as the bearing bars.</summary>
        private static void GratedDeck(DetailSink s, DetailHost h, float len, float wide, float t)
        {
            var rng = new DetailRng(h.Seed, 34);
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 1f));
            float w = len / n;
            const float Deep = 0.03f, Band = 0.005f;
            var deck = s.At;
            for (int k = 0; k < n; k++)
            {
                float c = -len * 0.5f + (k + 0.5f) * w, p = w - 0.008f;
                float tilt = rng.Range(-0.0015f, 0.0015f), lift = Mathf.Abs(tilt) + rng.Range(0f, 0.0025f - Mathf.Abs(tilt));
                // 1 panel in 6 has a bar that was bent by something heavy
                int bent = rng.Chance(0.17f) ? 3 + (int)rng.Range(0f, 20f) : -1;
                float where = rng.Range(-0.2f, 0.2f) * wide;
                float a = Mathf.Atan(tilt / (wide * 0.5f));
                var laid = deck * DetailSink.Matrix(new Vector3(0f, lift, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a)), new Vector3(0f, -Mathf.Sin(a), Mathf.Cos(a)));
                s.Begin(DetailMat.Host);
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    if (l >= 2) { DetailKit.One(s, l, new Vector3(c, -t * 0.5f, 0f), new Vector3(w, t, wide), Quaternion.identity, (k > 0 ? DetailKit.Faces.Left : 0) | (k + 1 < n ? DetailKit.Faces.Right : 0)); continue; }
                    // the closed plate, and the lower face of the deck in the shade of the bars
                    s.At = deck;
                    s.Mat(DetailMat.Host);
                    DetailKit.One(s, l, new Vector3(c, -(t + Deep) * 0.5f, 0f), new Vector3(w, t - Deep, wide), Quaternion.identity, DetailKit.Faces.Bottom | (k > 0 ? DetailKit.Faces.Left : 0) | (k + 1 < n ? DetailKit.Faces.Right : 0));
                    s.Mat(DetailMat.DarkMetal);
                    s.Quad(new Vector3(c - w * 0.5f, -t, -wide * 0.5f), new Vector3(c + w * 0.5f, -t, -wide * 0.5f), new Vector3(c + w * 0.5f, -t, wide * 0.5f), new Vector3(c - w * 0.5f, -t, wide * 0.5f), Vector3.down);
                    s.Mat(DetailMat.Host);
                    s.At = laid;
                    int step = l + 1, m = Mathf.RoundToInt(p / 0.034f) / step;
                    for (int i = 1; i < m; i++)
                    {
                        float x = c - p * 0.5f + i * p / m;
                        if (l == 0 && i == bent % (m - 1) + 1) Bent(s, x, where, Band, Deep, wide - 0.01f);
                        else DetailKit.One(s, l, new Vector3(x, -Deep * 0.5f, 0f), new Vector3(Band * step, Deep, wide - 0.01f), Quaternion.identity, DetailKit.Faces.Bottom | DetailKit.Faces.Back | DetailKit.Faces.Front);
                    }
                    // the band round the panel
                    for (int i = -1; i <= 1; i += 2)
                    {
                        DetailKit.One(s, l, new Vector3(c + i * (p - 0.006f) * 0.5f, -Deep * 0.5f, 0f), new Vector3(0.006f, Deep, wide), Quaternion.identity, DetailKit.Faces.Bottom);
                        DetailKit.One(s, l, new Vector3(c, -Deep * 0.5f, i * (wide - 0.006f) * 0.5f), new Vector3(p - 0.012f, Deep, 0.006f), Quaternion.identity, DetailKit.Faces.Bottom | DetailKit.Faces.Ends);
                    }
                    if (l > 0) continue;
                    int r = Mathf.Max(1, Mathf.RoundToInt(wide / 0.076f));
                    for (int i = 1; i < r; i++) DetailKit.One(s, l, new Vector3(c, -0.0045f, -wide * 0.5f + i * wide / r), new Vector3(p - 0.012f, 0.006f, 0.006f), Quaternion.identity, DetailKit.Faces.Bottom | DetailKit.Faces.Ends);
                }
                s.At = laid;
                s.End();
                // saddle clips at the corners of the panel, each with its screw
                s.Begin(DetailMat.DarkMetal, false, 12f);
                for (int i = 0; i < 4; i++)
                {
                    if (rng.Chance(0.1f)) continue;
                    var at = new Vector3(c + ((i & 1) * 2 - 1) * (w * 0.5f - 0.06f), 0.0025f, ((i >> 1) * 2 - 1) * (wide * 0.5f - 0.055f));
                    for (int l = 0; l < 2; l++) DetailKit.One(s, l, at, new Vector3(0.062f, 0.003f, 0.042f), Turn((i * 37 + k * 11) % 9 - 4), DetailKit.Faces.Bottom);
                    Head(s, at + Vector3.up * 0.0015f, Vector3.up, 0.018f, 0.0055f, i + k);
                }
                s.End();
                s.At = deck;
            }
            // flats under the plate, clear of the cross beams
            int beams = Mathf.Max(1, Mathf.RoundToInt(len / 1.1f)), flats = Mathf.RoundToInt(len / 0.136f);
            for (int part = 0; part < n; part++)
            {
                s.Begin(DetailMat.Host, false, 25f);
                for (int i = part * flats / n; i < (part + 1) * flats / n; i++)
                {
                    float x = -len * 0.5f + (i + 0.5f) * len / flats;
                    float near = Mathf.Abs(Mathf.Repeat((x + len * 0.5f) * beams / len, 1f) - 0.5f) * len / beams;
                    if (near < 0.045f) continue;
                    DetailKit.One(s, 0, new Vector3(x, -t - 0.0042f, 0f), new Vector3(0.006f, 0.0085f, wide - 0.004f), Quaternion.identity, DetailKit.Faces.Top | DetailKit.Faces.Back | DetailKit.Faces.Front);
                }
                s.End();
            }
        }

        /// <summary>One bearing bar whose middle 300 mm sit 6 mm lower, still on the plate.</summary>
        private static void Bent(DetailSink s, float x, float z, float band, float deep, float span)
        {
            float half = span * 0.5f;
            var zs = new[] { -half, z - 0.2f, z - 0.13f, z + 0.13f, z + 0.2f, half };
            var ys = new[] { 0f, 0f, -0.007f, -0.007f, 0f, 0f };
            for (int i = 0; i + 1 < zs.Length; i++)
            {
                Vector3 a = new Vector3(x - band * 0.5f, ys[i], zs[i]), b = new Vector3(x - band * 0.5f, ys[i + 1], zs[i + 1]), d = Vector3.right * band, down = Vector3.up * (0.007f - deep);
                Vector3 up = Vector3.Cross(b - a, d);
                if (up.y < 0f) up = -up;
                s.Quad(a, b, b + d, a + d, up.normalized);
                s.Quad(a, b, b + down, a + down, Vector3.left);
                s.Quad(a + d, b + d, b + d + down, a + d + down, Vector3.right);
            }
        }

        /// <summary>Under a long grating deck: flat bars in a zigzag between the cross beams, a heavier beam at each end and, where
        /// something carries the deck there, a bolted bearing plate under each channel.</summary>
        private static void Bracing(DetailHost h, DetailMap map, DetailSink s, float len, float wide, float t, Func<float, float, float, Vector3> world)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 1.1f));
            float z = wide * 0.5f - 0.02f;
            for (int i = 0; i + 1 < n; i++)
            {
                float x0 = -len * 0.5f + (i + 0.5f) * len / n, x1 = x0 + len / n;
                float sg = (i & 1) * 2 - 1;
                Vector3 a = new Vector3(x0, -t - 0.014f, -sg * z), b = new Vector3(x1, -t - 0.014f, sg * z);
                s.Begin(DetailMat.Host);
                for (int l = 0; l < 2; l++) DetailKit.One(s, l, (a + b) * 0.5f, new Vector3(0.05f, 0.007f, (b - a).magnitude), Quaternion.LookRotation((b - a).normalized, Vector3.up));
                s.End();
            }
            for (int end = -1; end <= 1; end += 2)
            {
                float x = end * (len * 0.5f - 0.03f);
                s.Begin(DetailMat.Host);
                for (int l = 0; l < 2; l++)
                {
                    for (int k = 0; k < 2; k++) DetailKit.One(s, l, new Vector3(x, -t - 0.004f - k * 0.094f, 0f), new Vector3(0.055f, 0.007f, wide - 0.004f), Quaternion.identity);
                    DetailKit.One(s, l, new Vector3(x, -t - 0.051f, 0f), new Vector3(0.005f, 0.088f, wide - 0.006f), Quaternion.identity, DetailKit.Faces.Top | DetailKit.Faces.Bottom);
                }
                s.End();
                for (int k = -1; k <= 1; k += 2)
                {
                    bool carried = false;
                    foreach (var o in map.Near(world(end * (len * 0.5f - 0.03f), -0.22f, k * (wide * 0.5f + 0.03f)), 0.1f)) if (o != h && o.Solid && o.Kind != HostKind.Rail) carried = true;
                    if (!carried) continue;
                    var at = new Vector3(end * (len * 0.5f - 0.085f), -0.1865f, k * (wide * 0.5f + 0.035f));
                    s.Begin(DetailMat.Host);
                    for (int l = 0; l < 2; l++) DetailKit.One(s, l, at, new Vector3(0.16f, 0.012f, 0.12f), Quaternion.identity);
                    s.End();
                    s.Begin(DetailMat.DarkMetal, false, 25f);
                    for (int j = -1; j <= 1; j += 2) DetailKit.Bolt(s, at + new Vector3(j * 0.05f, -0.006f, k * 0.04f), Vector3.down, 0.016f, false, 0.01f, j);
                    s.End();
                }
            }
        }

        /// <summary>Beams under a steel deck: two along, cross beams between and out to the edges; heads on the pillars.</summary>
        private static void Frame(DetailHost h, DetailMap map, DetailSink s, float len, float wide, float t, float room, Func<float, float, float, Vector3> world)
        {
            bool big = len > 6f && wide > 3f;
            float y = -t - 0.001f;
            var cross = big ? DetailSection.I(0.14f, 0.073f, 0.005f, 0.007f) : DetailSection.I(0.078f, 0.05f, 0.0045f, 0.006f);
            float deep = big ? 0.14f : 0.078f, main = 0.2f, at = wide * 0.28f;
            // pillars whose head is at this deck: a heavy cross beam lies on them
            var heads = new List<Vector2>();
            foreach (var o in map.Near(world(0f, -t, 0f), Mathf.Max(len, wide) * 0.5f))
            {
                if (o.Kind != HostKind.Column) continue;
                Vector3 top = o.World(new Vector3(0f, o.Size.y * 0.5f, 0f));
                Vector3 v = s.Host.Local(top); v = DetailSink.Inverse(s.At).MultiplyPoint3x4(v);
                if (Mathf.Abs(v.y + t) < 0.2f && Mathf.Abs(v.x) < len * 0.5f && Mathf.Abs(v.z) < wide * 0.5f) heads.Add(new Vector2(v.x, v.z));
            }
            int n = Mathf.Max(1, Mathf.RoundToInt(len / (big ? 1.7f : 1.1f)));
            for (int i = 0; i < n; i++)
            {
                float x = -len * 0.5f + (i + 0.5f) * len / n;
                bool near = false; foreach (var c in heads) if (Mathf.Abs(c.x - x) < 0.35f) near = true;
                if (near) continue;
                s.Begin(DetailMat.Host);
                if (big)
                {
                    DetailKit.Bar(s, cross, new Vector3(x, y - deep * 0.5f, -at + 0.004f), new Vector3(x, y - deep * 0.5f, at - 0.004f), Vector3.up, false);
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float a = k * (at + 0.004f), b = k * (wide * 0.5f - 0.006f);
                        DetailKit.Bar(s, cross, new Vector3(x, y - deep * 0.5f, Mathf.Min(a, b)), new Vector3(x, y - deep * 0.5f, Mathf.Max(a, b)), Vector3.up);
                        // end plate welded on the cantilever
                        for (int l = 0; l < 2; l++) DetailKit.One(s, l, new Vector3(x, y - deep * 0.5f - 0.002f, k * (wide * 0.5f - 0.005f)), new Vector3(0.09f, deep + 0.004f, 0.008f), Quaternion.identity);
                    }
                }
                else
                {
                    DetailKit.Bar(s, cross, new Vector3(x, y - deep * 0.5f, 0.001f - wide * 0.5f), new Vector3(x, y - deep * 0.5f, wide * 0.5f - 0.001f), Vector3.up, false);
                    // the ends are closed near by only: at most edges the channel lies over them. Both faces of the end
                    // plate are drawn, its inner one shows between the flanges. It has no thickness: no slit at the rim
                    for (int l = 0; l < 2; l++)
                        for (int k = -1; k <= 1; k += 2)
                            DetailKit.One(s, l, new Vector3(x, y - deep * 0.5f, k * (wide * 0.5f - 0.001f)), new Vector3(0.05f, deep, 0f), Quaternion.identity,
                                DetailKit.Faces.Left | DetailKit.Faces.Right | DetailKit.Faces.Top | DetailKit.Faces.Bottom);
                }
                s.End();
            }
            if (!big)
            {
                if (len > 4f && h.Has("Grate")) Bracing(h, map, s, len, wide, t, world);
                return;
            }
            // flat stiffeners under the plate between the cross beams, stopping at the main beams
            for (int i = 1; i < n; i++)
            {
                float x = -len * 0.5f + i * len / n;
                s.Begin(DetailMat.Host);
                for (int l = 0; l < 2; l++)
                    for (int k = -1; k <= 1; k++)
                    {
                        float a = k == 0 ? -at + 0.052f : at + 0.052f, b = k == 0 ? at - 0.052f : wide * 0.5f - 0.012f;
                        float mid = k == 0 ? 0f : k * (a + b) * 0.5f;
                        DetailKit.One(s, l, new Vector3(x, y - 0.03f, mid), new Vector3(0.008f, 0.06f, b - a), Quaternion.identity, DetailKit.Faces.Top);
                    }
                s.End();
            }
            // web stiffeners of the main beams over the pillars
            foreach (var c in heads)
                for (int k = -1; k <= 1; k += 2)
                {
                    s.Begin(DetailMat.Host);
                    for (int l = 0; l < 2; l++)
                        for (int o = -1; o <= 1; o += 2)
                            for (int j = -1; j <= 1; j += 2)
                                DetailKit.One(s, l, new Vector3(c.x + j * 0.13f, y - main * 0.5f, k * at + o * 0.025f), new Vector3(0.008f, main - 0.018f, 0.045f), Quaternion.identity);
                    s.End();
                }
            var rail = DetailSection.I(main, 0.1f, 0.0056f, 0.0085f);
            int parts = Mathf.CeilToInt(len / 4.9f);
            for (int k = -1; k <= 1; k += 2)
                for (int i = 0; i < parts; i++)
                {
                    float a = -len * 0.5f + len * i / parts, b = a + len / parts;
                    s.Begin(DetailMat.Host);
                    DetailKit.Bar(s, rail, new Vector3(a, y - main * 0.5f, k * at), new Vector3(b, y - main * 0.5f, k * at), Vector3.up, i == 0 || i == parts - 1);
                    s.End();
                    if (i == 0) continue;
                    s.Begin(DetailMat.Host, false, 40f);
                    for (int o = -1; o <= 1; o += 2)
                    {
                        DetailKit.Box(s, new Vector3(a, y - main * 0.5f, k * at + o * 0.0078f), new Vector3(0.3f, 0.13f, 0.01f), 0.002f, o > 0 ? DetailKit.Faces.Back : DetailKit.Faces.Front);
                        for (int j = 0; j < 4; j++) DetailKit.Bolt(s, new Vector3(a + ((j & 1) * 2 - 1) * 0.09f, y - main * 0.5f + ((j >> 1) * 2 - 1) * 0.035f, k * at + o * 0.0128f), new Vector3(0f, 0f, o), 0.016f, false, 0f, j);
                    }
                    s.End();
                }
            foreach (var c in heads)
            {
                var head = DetailSection.I(0.22f, 0.2f, 0.01f, 0.015f);
                float reach = Mathf.Min(at + 0.25f, wide * 0.5f - 0.02f), under = y - main - 0.001f - 0.22f;
                if (room - main - 0.24f < 2.25f)
                {
                    // no room for a beam under the beams: a bracket plate and two braces
                    s.Begin(DetailMat.Host);
                    DetailKit.Bar(s, DetailSection.I(main - 0.002f, 0.16f, 0.01f, 0.014f), new Vector3(c.x, y - main * 0.5f, -at + 0.01f), new Vector3(c.x, y - main * 0.5f, at - 0.01f), Vector3.up, false);
                    DetailKit.Box(s, new Vector3(c.x, y - main - 0.008f, c.y), new Vector3(0.42f, 0.016f, 0.42f), 0.003f);
                    s.End();
                }
                else
                {
                    s.Begin(DetailMat.Host);
                    DetailKit.Bar(s, head, new Vector3(c.x, y - main - 0.111f, -reach), new Vector3(c.x, y - main - 0.111f, reach), Vector3.up);
                    DetailKit.Box(s, new Vector3(c.x, under - 0.008f, c.y), new Vector3(0.4f, 0.016f, 0.4f), 0.003f);
                    s.End();
                }
                float plate = room - main - 0.24f < 2.25f ? y - main - 0.016f : under - 0.016f;
                s.Begin(DetailMat.DarkMetal, false, 25f);
                for (int j = 0; j < 4; j++) DetailKit.Bolt(s, new Vector3(c.x + ((j & 1) * 2 - 1) * 0.17f, plate, c.y + ((j >> 1) * 2 - 1) * 0.17f), Vector3.down, 0.02f, true, 0.02f, j);
                s.End();
                // gussets between the pillar and its head plate
                s.Begin(DetailMat.Host, false, 40f);
                for (int j = 0; j < 4; j++)
                {
                    var q = Turn(j * 90f);
                    DetailKit.Slab(s, new[] { new Vector2(0f, 0f), new Vector2(0.056f, 0f), new Vector2(0.056f, -0.02f), new Vector2(0f, -0.13f) }, 0.012f, new Vector3(c.x, plate, c.y) + q * new Vector3(0.14f, 0f, 0f), q);
                }
                s.End();
            }
        }

        /// <summary>Joists and two steel beams under a floor of planks.</summary>
        private static void Joists(DetailHost h, DetailSink s, float len, float wide, float t, Func<float, float, float, Vector3> world, DetailMap map)
        {
            // joists run across the short way, on steel beams along the long one when the floor is wide
            int beams = wide > 5f ? 2 : 0, bays = beams + 1;
            float y = -t, deep = 0.125f, bay = wide / bays;
            int n = Mathf.Max(2, Mathf.RoundToInt(len / 0.62f));
            for (int i = 0; i < n; i++)
            {
                float x = -len * 0.5f + 0.05f + i * (len - 0.1f) / (n - 1);
                for (int k = 0; k < bays; k++)
                {
                    float a = -wide * 0.5f + k * bay, b = a + bay;
                    s.Begin(DetailMat.Wood);
                    DetailKit.Board(s, new Vector3(x, y - deep * 0.5f, a + 0.01f), new Vector3(x, y - deep * 0.5f, b - 0.01f), deep, 0.05f, Vector3.right, DetailRng.Hash(h.Seed, i * 7 + k), 0.004f, 0.003f);
                    s.End();
                }
            }
            for (int k = 0; k < beams; k++)
            {
                float z = -wide * 0.5f + (k + 1) * bay;
                int parts = Mathf.CeilToInt(len / 4.9f);
                for (int i = 0; i < parts; i++)
                {
                    float a = -len * 0.5f + len * i / parts, b = a + len / parts;
                    s.Begin(DetailMat.DarkMetal);
                    DetailKit.Bar(s, DetailSection.I(0.2f, 0.1f, 0.0056f, 0.0085f), new Vector3(a, y - deep - 0.101f, z), new Vector3(b, y - deep - 0.101f, z), Vector3.up, i == 0 || i == parts - 1);
                    s.End();
                }
            }
        }
    }
}
