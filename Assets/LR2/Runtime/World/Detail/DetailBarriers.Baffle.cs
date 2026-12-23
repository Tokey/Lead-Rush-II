using System;
using System.Collections.Generic;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    internal sealed partial class DetailBarriers
    {
        // ------------------------------------------------------------------------------------------------ baffle

        // Side space of one face: x along, y up from the foot, z out of the face. The old face is dented up to 12 mm inward, so every part
        // starts 15 mm inside. The top of the wall is shot away: nothing over 1.70. The ends crumble: nothing within 0.1 of them but the foot.
        private const float BaffleBack = -0.015f;
        private const float LipFoot = 0.128f;                              // hidden in the foot
        private static readonly float[] s_tieY = { 0.45f, 1.35f };

        /// <summary>Lip beside a joint: distance from the joint line and height over the face. Groove, chamfer, back slope that dies in the face.</summary>
        private static readonly Vector2[] s_lip = { new Vector2(0.010f, BaffleBack), new Vector2(0.010f, 0.006f), new Vector2(0.026f, 0.022f), new Vector2(0.070f, 0.018f), new Vector2(0.150f, BaffleBack) };

        /// <summary>Spawn baffles as cast wall panels 2.4 m wide. They open like walls, so parts are only added, each held where it sits.</summary>
        private static void Baffle(DetailHost h, DetailSink s)
        {
            float L = h.Length, T = h.Thick * 0.5f;
            int n = Mathf.Max(1, Mathf.RoundToInt(L / 2.4f));
            float wide = L / n;
            for (int g = 0; g < 2; g++)
            {
                float side = g * 2 - 1;
                s.At = h.WallSpace * DetailSink.Matrix(new Vector3(0f, 0f, side * T), Vector3.right, Vector3.up, Vector3.forward * side);
                for (int i = 0; i < n; i++)
                {
                    var r = new DetailRng(h.Seed, 100 + g * 40 + i);
                    float x0 = i * wide, x1 = x0 + wide;
                    // the foot of the panel, 12 cm out and under 15 cm high, with a drain slot and 2 cm to the next
                    s.Begin(DetailMat.Host);
                    s.Fix(Rect.MinMaxRect(x0, 0f, x1, 0.3f));
                    PanelFoot(s, x0 + (i == 0 ? 0f : 0.01f), x1 - (i == n - 1 ? 0f : 0.01f), x0 + wide * r.Range(0.35f, 0.65f), ref r);
                    s.End();
                    // holes of the form ties, two near each end of the panel
                    for (int k = 0; k < 4; k++)
                        TieHole(s, new Vector2((k & 1) == 0 ? x0 + 0.45f + r.Range(-0.012f, 0.012f) : x1 - 0.45f + r.Range(-0.012f, 0.012f), (k < 2 ? 0.55f : 1.28f) + r.Range(-0.012f, 0.012f)), 6, ref r);
                    // the socket where a brace stood, on one face only, left and right in turn
                    if (g == 0)
                        Insert(s, new Vector2(x0 + wide * ((i & 1) == 0 ? 0.24f : 0.76f) + r.Range(-0.01f, 0.01f), 1.45f + r.Range(-0.01f, 0.01f)), r.Range(0f, 1f));
                    if (i == n - 1) continue;
                    bool tied = ((i + g) & 1) == 0;
                    Joint(s, x1, tied, ref r);
                    for (int k = 0; k < 2 && tied; k++) Tie(s, x1, s_tieY[k], ref r);
                }
            }
        }

        /// <summary>Two chamfered lips with a 2 cm groove between them, and the sealant deep in it. The upper ends are broken off.</summary>
        private static void Joint(DetailSink s, float xj, bool tied, ref DetailRng r)
        {
            s.Begin(DetailMat.Host);
            s.Fix(Rect.MinMaxRect(xj - 0.15f, LipFoot, xj + 0.15f, 1.7f));
            float lowest = 1.7f;
            for (int k = 0; k < 2; k++)
            {
                float sg = k * 2 - 1;
                float yTop = r.Range(tied ? 1.58f : 1.52f, 1.70f), lower = r.Range(0.04f, 0.09f);
                bool knock = r.Chance(0.7f);
                float at = r.Range(0.3f, 1.3f), len = r.Range(0.11f, 0.2f);
                if (tied)       // whole between the ties and their pockets
                {
                    if (at < 0.58f) at = 0.58f;
                    if (at + len > 1.22f) at = 1.22f - len;
                }
                lowest = Mathf.Min(lowest, yTop);
                Lip(s, xj, sg, yTop, lower, tied, knock ? at : -1f, len);
            }
            s.Mat(DetailMat.Rubber);
            // the sealant ends well under both broken lips; where it is torn out its ends are cut aslant
            float top = lowest - r.Range(0.095f, 0.14f), gap = r.Chance(0.35f) ? r.Range(0.15f, 0.35f) : 0f, from = r.Range(0.6f, 0.9f);
            float slant = (r.Chance(0.5f) ? 1f : -1f) * r.Range(0.015f, 0.03f);
            if (gap > 0f) { Sealant(s, xj, LipFoot, 0f, from, slant); Sealant(s, xj, from + gap, -slant * 0.6f, top, slant * 0.4f); }
            else Sealant(s, xj, LipFoot, 0f, top, slant * 0.5f);
            s.End();
        }

        /// <summary>A strip of sealant deep in the groove, its two ends each leaning by so much.</summary>
        private static void Sealant(DetailSink s, float xj, float y0, float lean0, float y1, float lean1)
        {
            const float Half = 0.006f, Front = 0.004f;
            Vector3 P(int side, bool upper, float z) => new Vector3(xj + side * Half, (upper ? y1 + side * lean1 * 0.5f : y0 + side * lean0 * 0.5f), z);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || s.Error(l) > 0.02f) continue;
                s.Quad(P(-1, false, Front), P(1, false, Front), P(1, true, Front), P(-1, true, Front), Vector3.forward);
                for (int k = -1; k < 2; k += 2) s.Quad(P(k, false, BaffleBack), P(k, false, Front), P(k, true, Front), P(k, true, BaffleBack), new Vector3(k, 0f, 0f));
                s.Quad(P(-1, true, BaffleBack), P(1, true, BaffleBack), P(1, true, Front), P(-1, true, Front), Vector3.up);
                if (y0 > LipFoot) s.Quad(P(-1, false, BaffleBack), P(1, false, BaffleBack), P(1, false, Front), P(-1, false, Front), Vector3.down);
            }
        }

        private static void Lip(DetailSink s, float xj, float sg, float yTop, float lower, bool tied, float knock, float len)
        {
            var ends = new List<Vector3>(8);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (e > 0.02f) continue;
                bool wedge = e > 0.011f;
                Vector2[] o = wedge ? new[] { s_lip[0], new Vector2(0.010f, 0.022f), s_lip[4] } : s_lip;
                int runs = tied && !wedge ? 3 : 1;
                for (int run = 0; run < runs; run++)
                {
                    float y0 = run == 0 ? LipFoot : s_tieY[run - 1] + 0.095f, y1 = run == runs - 1 ? yTop : s_tieY[run] - 0.095f;
                    bool cut = run == runs - 1, worn = e < 0.002f && knock > y0 && knock + len < y1;
                    var lines = new Vector3[o.Length][];
                    for (int j = 0; j < o.Length; j++)
                    {
                        // the broken upper end slants: the outer corners sit lower than the groove
                        float top = y1 - (!cut ? 0f : lower * Mathf.Clamp01((o[j].x - 0.012f) / 0.06f));
                        Vector3 P(float y, float du, float dz) => new Vector3(xj + sg * (o[j].x + du), y, o[j].y + dz);
                        bool hit = worn && (j == 2 || j == 1);
                        float du = j == 1 ? 0.007f : 0.01f, dz = j == 1 ? -0.002f : -0.007f;
                        lines[j] = hit ? new[] { P(y0, 0f, 0f), P(knock, 0f, 0f), P(knock + len * 0.3f, du, dz), P(knock + len * 0.7f, du * 0.8f, dz * 0.8f), P(knock + len, 0f, 0f), P(top, 0f, 0f) }
                                       : new[] { P(y0, 0f, 0f), P(top, 0f, 0f) };
                    }
                    for (int j = 0; j + 1 < o.Length; j++)
                    {
                        Vector2 d = o[j + 1] - o[j];
                        DetailLoft.Strip(s, lines[j], lines[j + 1], 1, new Vector3(-sg * d.y, 0f, d.x), false);
                    }
                    ends.Clear();
                    for (int j = 0; j < o.Length; j++) ends.Add(lines[j][lines[j].Length - 1]);
                    DetailLoft.Cap(s, ends, Vector3.up, false);
                    if (run == 0) continue;       // the lowest end stands in the foot
                    ends.Clear();
                    for (int j = 0; j < o.Length; j++) ends.Add(lines[j][0]);
                    DetailLoft.Cap(s, ends, Vector3.down);
                }
            }
        }

        /// <summary>Cast-in plates in a pocket of the lips and the strap welded across them; some straps are gone, some are bolted.</summary>
        private static void Tie(DetailSink s, float xj, float y, ref DetailRng r)
        {
            float how = r.Next(), tilt = r.Range(-4f, 4f), dy = r.Range(-0.015f, 0.015f);
            Quaternion q = Quaternion.AngleAxis(tilt, Vector3.forward);
            Vector3 c = new Vector3(xj, y + dy, 0.009f);
            s.Begin(DetailMat.Rust);
            s.Fix(new Rect(xj - 0.13f, y - 0.09f, 0.26f, 0.18f));
            for (int k = 0; k < 2; k++)
            {
                Quaternion tq = Quaternion.AngleAxis(r.Range(-1f, 1f), Vector3.forward);
                for (int l = 0; l < s.Levels; l++)
                    if (s.Error(l) < 0.02f) DetailKit.One(s, l, new Vector3(xj + (k * 2 - 1) * 0.070f, y, (BaffleBack + 0.004f) * 0.5f), new Vector3(0.11f, 0.17f, 0.004f - BaffleBack), tq, Faces.Back);
            }
            if (how < 0.17f)       // strap gone: the stubs of its welds stay
                DetailKit.Weld(s, c + new Vector3(-0.09f, -0.03f, -0.004f), c + new Vector3(-0.087f, 0.025f, -0.004f), Vector3.forward, 0.01f, r.Int(0, 1 << 20));
            else
            {
                for (int l = 0; l < s.Levels; l++)
                    if (s.Error(l) < 0.03f) DetailKit.One(s, l, c, new Vector3(0.18f, 0.075f, 0.01f), q, Faces.Back);
                if (how < 0.42f)
                    for (int k = -1; k <= 1; k += 2) DetailKit.Bolt(s, c + q * new Vector3(k * 0.062f, 0f, 0.005f), Vector3.forward, 0.022f, false, 0f, r.Range(0f, 1f));
                else
                    for (int k = -1; k <= 1; k += 2) DetailKit.Weld(s, c + q * new Vector3(k * 0.093f, -0.036f, -0.004f), c + q * new Vector3(k * 0.093f, 0.036f, -0.004f), Vector3.forward, 0.009f, r.Int(0, 1 << 20));
            }
            s.End();
        }

        /// <summary>Slope from one circle to another, round the z axis of the side.</summary>
        private static void Cone(DetailSink s, Vector2 c, float r0, float z0, float r1, float z1, int sides = 6)
        {
            float turn = Mathf.PI * 2f / sides;
            Vector3 P(int k, float radius, float z) => new Vector3(c.x + Mathf.Cos(k * turn) * radius, c.y + Mathf.Sin(k * turn) * radius, z);
            for (int k = 0; k < sides; k++)
            {
                float w = (k + 0.5f) * turn;
                Vector3 n = new Vector3(Mathf.Cos(w) * (z1 - z0), Mathf.Sin(w) * (z1 - z0), r0 - r1);
                s.Quad(P(k, r0, z0), P(k + 1, r0, z0), P(k + 1, r1, z1), P(k, r1, z1), n);
            }
        }
        private static void Flat(DetailSink s, Vector2 c, float radius, float z, int sides = 6)
        {
            Vector3 P(int k) => new Vector3(c.x + Mathf.Cos(k * Mathf.PI * 2f / sides) * radius, c.y + Mathf.Sin(k * Mathf.PI * 2f / sides) * radius, z);
            for (int k = 1; k + 1 < sides; k++) s.Tri(P(0), P(k), P(k + 1), Vector3.forward);
        }

        /// <summary>Hole of a form tie: a raised collar with a cone down to the dark. Some are plugged, some still have the rod.</summary>
        private static void TieHole(DetailSink s, Vector2 c, int sides, ref DetailRng r)
        {
            float how = r.Next();
            s.Begin(DetailMat.Host, endsAt: 40f);
            s.Fix(new Rect(c.x - 0.04f, c.y - 0.04f, 0.08f, 0.08f));
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || s.Error(l) > 0.011f) continue;
                bool near = s.Error(l) < 0.002f;
                s.Mat(DetailMat.Host);
                if (how < 0.2f) { Cone(s, c, 0.034f, -0.012f, 0.023f, 0.004f); Flat(s, c, 0.023f, 0.004f); continue; }
                Cone(s, c, 0.036f, -0.012f, 0.023f, 0.0055f, sides);
                if (near) Cone(s, c, 0.023f, 0.0055f, 0.015f, 0.001f, sides);
                s.Mat(DetailMat.Rubber);
                if (near) Flat(s, c, 0.0155f, 0.0012f, sides); else Flat(s, c, 0.020f, 0.0058f);
            }
            if (how > 0.92f)
            {
                s.Mat(DetailMat.Rust);
                DetailKit.Rod(s, new Vector3(c.x, c.y, 0f), new Vector3(c.x + 0.002f, c.y - 0.003f, 0.018f), 0.006f, true, 6);
            }
            s.End();
        }

        /// <summary>Recess of a lifting or brace insert with the head of the anchor in it.</summary>
        private static void Insert(DetailSink s, Vector2 c, float turn)
        {
            s.Begin(DetailMat.Host, endsAt: 40f);
            s.Fix(new Rect(c.x - 0.06f, c.y - 0.06f, 0.12f, 0.12f));
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || s.Error(l) > 0.011f) continue;
                s.Mat(DetailMat.Host);
                Cone(s, c, 0.058f, -0.012f, 0.042f, 0.009f, 8);
                Cone(s, c, 0.042f, 0.009f, 0.030f, 0.0015f, 8);
                s.Mat(DetailMat.Rubber);
                Flat(s, c, 0.0305f, 0.002f, 8);
            }
            s.Mat(DetailMat.Rust);
            DetailKit.Bolt(s, new Vector3(c.x, c.y, 0.002f), Vector3.forward, 0.016f, false, 0f, turn);
            s.End();
        }

        /// <summary>Foot of one panel: two runs with the drain slot between them, a clean front chamfer, few chips.</summary>
        private static void PanelFoot(DetailSink s, float x0, float x1, float slot, ref DetailRng r)
        {
            float dz = r.Range(-0.008f, 0.008f), dy = r.Range(-0.008f, 0.004f);
            float corner = r.Chance(0.5f) ? (r.Chance(0.5f) ? x0 : x1) : -10f;
            var c = new Chips(r.Int(0, 1 << 20), x0, x1, 0.22f, 0.003f, 0.030f, 0.10f);
            float[] ys = { -0.02f, 0.092f + dy, 0.110f + dy, 0.142f + dy, 0.142f + dy }, zs = { 0.12f + dz, 0.12f + dz, 0.103f + dz, 0.016f + dz, -0.03f };
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (e > 0.03f) Run(x0, x1, e);       // the slot is under a pixel
                else { Run(x0, slot - 0.14f, e); Run(slot + 0.14f, x1, e); Bridge(); }
            }
            void Bridge()
            {
                s.Mat(DetailMat.Host);
                float a = slot - 0.14f, b = slot + 0.14f, under = 0.062f;
                Vector3[] Line(float y, float z) => new[] { new Vector3(a, y, z), new Vector3(b, y, z) };
                var front = new[] { Line(under, zs[0]), Line(ys[1], zs[1]), Line(ys[2], zs[2]), Line(ys[3], zs[3]), Line(ys[4], zs[4]) };
                for (int j = 0; j < 4; j++) DetailLoft.Strip(s, front[j], front[j + 1], 0, j == 0 ? Vector3.forward : j == 3 ? Vector3.up : new Vector3(0f, 0.7f, 0.7f), false);
                s.Quad(new Vector3(a, under, zs[0]), new Vector3(b, under, zs[0]), new Vector3(b, under, -0.014f), new Vector3(a, under, -0.014f), Vector3.down);
                s.Mat(DetailMat.Rubber);
                s.Quad(new Vector3(a, 0f, 0.0015f), new Vector3(b, 0f, 0.0015f), new Vector3(b, under, 0.0015f), new Vector3(a, under, 0.0015f), Vector3.forward);
                s.Mat(DetailMat.Host);
            }
            void Run(float a, float b, float e)
            {
                int parts = e > 0.011f ? 1 : Mathf.Max(1, Mathf.RoundToInt((b - a) / 0.55f));
                Vector3[] before = null;
                var left = new List<Vector3>(); var right = new List<Vector3>();
                for (int j = 0; j < 5; j++)
                {
                    if (j == 2 && e > 0.011f) continue;
                    bool worn = e <= 0.011f && (j == 1 || j == 2);
                    int n = worn ? parts * 4 : parts;
                    var p = new Vector3[n + 1];
                    for (int i = 0; i <= n; i++)
                    {
                        float x = Mathf.Lerp(a, b, i / (float)n), k = worn && Mathf.Abs(x - slot) > 0.19f ? c.At(x) : 0f,   // whole at the slot, where the bridge meets it
                               broke = worn && Mathf.Abs(x - slot) > 0.19f ? Mathf.Clamp01(1f - Mathf.Abs(x - corner) / 0.12f) : 0f;
                        p[i] = new Vector3(x, ys[j] - k * (j == 2 ? 0.6f : 0.4f) - broke * 0.04f, zs[j] - k * (j == 2 ? 0.9f : 0.1f) - broke * 0.045f);
                    }
                    if (worn)
                    {
                        var all = new List<Vector3> { p[0] };
                        for (int k = 0; k < parts; k++) { var t = DetailLoft.Thin(p.AsSpan(k * 4, 5).ToArray(), Mathf.Max(0.004f, e * 0.6f)); for (int i = 1; i < t.Length; i++) all.Add(t[i]); }
                        p = all.ToArray();
                    }
                    if (before != null) DetailLoft.Strip(s, before, p, 0, j == 1 ? new Vector3(0f, 0.05f, 1f) : j == 4 ? Vector3.up : new Vector3(0f, 0.7f, 0.7f), false);
                    before = p; left.Add(p[0]); right.Add(p[p.Length - 1]);
                }
                left.Add(new Vector3(a, ys[0], -0.03f)); right.Add(new Vector3(b, ys[0], -0.03f));
                DetailLoft.Cap(s, left, Vector3.left); DetailLoft.Cap(s, right, Vector3.right);
            }
        }
    }
}
