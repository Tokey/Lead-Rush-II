using System;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// The wooden crates. A case of single boards of uneven height on battens over a dark inside, the lid a hand above a black seam.
    /// Makes: 0 painted army case with rope handles and draw latches, 1 raw braced, 2 hinged chest with irons, 3 broken raw,
    /// 4 banded with rope handles, 5 braced painted with grip cleats and a framed lid.
    /// </summary>
    internal sealed partial class DetailCrates
    {
        private const float Batten = 0.020f, Board = 0.018f;
        private static readonly string[] s_signs = { "LOT 4170", "CAL 762", "PCS 41", "PCS 24", "FUZE 9", "HE 81", "SET 306", "LOT 2285" };
        private static readonly string[] s_lots = { "LOT 27-4", "NO 5193", "LOT 08-3", "SET 112" };

        /// <summary>One board of one side: middle height, height, how far behind the others, lean in degrees.</summary>
        private struct Row { public float Y, High, Sunk, Roll; }

        private sealed class Crate
        {
            public DetailHost H; public DetailSink S; public int Make, Rows, Front, End;
            public bool Raw, Skids, Broken, Chest, LongX;
            public Vector3 Old, Z, E2, A, B;          // A: the long way, B: across
            public float LenA, LenB, Foot, Y0, Y1, Yl, Top, Bw;
            public DetailMat Wood, Metal;
            public Row[][] Face;
            public float[] LidAt, LidWide;            // planks of the lid, across
            public int Lifted;
            public float HoleAt, HoleLen;             // the broken place of the lid, along

            public bool IsEnd(int f) => (f >= 2) == LongX;
        }

        private static Crate Setup(DetailHost h, DetailSink s, int make)
        {
            var c = new Crate { H = h, S = s, Make = make, Old = h.Size };
            c.Z = c.Old + new Vector3(2f * Batten, 2f * Batten, 2f * Batten); c.E2 = c.Z * 0.5f;
            c.Raw = make == 1 || make == 3; c.Skids = make == 0 || make == 1 || make == 4; c.Broken = make == 3; c.Chest = make == 2;
            c.Wood = c.Raw ? DetailMat.Wood : DetailMat.Host;
            c.Metal = DetailMat.Rust;
            c.Bw = c.Chest ? 0.060f : 0.072f;
            c.Foot = -c.Old.y * 0.5f;
            c.Y0 = c.Foot + (c.Skids ? 0.055f : 0.025f);
            c.Y1 = c.E2.y - 2f * Batten;
            c.Yl = c.Y1 - 0.060f;
            c.Top = c.Chest ? c.Yl - 0.003f : c.Y1 - 0.004f;
            c.LongX = c.Z.x >= c.Z.z * 0.95f;
            c.A = c.LongX ? Vector3.right : Vector3.forward; c.B = c.LongX ? Vector3.forward : Vector3.right;
            c.LenA = c.LongX ? c.Z.x : c.Z.z; c.LenB = c.LongX ? c.Z.z : c.Z.x;
            c.Front = c.LongX ? 0 : 2; c.End = c.LongX ? 2 : 0;
            c.Rows = Mathf.Max(3, Mathf.RoundToInt((c.Top - c.Y0) / 0.150f));

            // boards of uneven height that fill the side between the foot and the seam
            c.Face = new Row[4][];
            for (int f = 0; f < 4; f++)
            {
                var r = new DetailRng(h.Seed, 60 + f);
                var rows = c.Face[f] = new Row[c.Rows];
                var gap = new float[c.Rows];
                float sum = 0f, gaps = 0f;
                for (int k = 0; k < c.Rows; k++)
                {
                    rows[k].High = r.Range(0.85f, 1.15f); sum += rows[k].High;
                    gap[k] = k < c.Rows - 1 ? r.Range(0.004f, 0.008f) : 0f; gaps += gap[k];
                    rows[k].Sunk = r.Range(0f, 0.003f); rows[k].Roll = r.Range(-0.3f, 0.3f);
                }
                float scale = (c.Top - c.Y0 - gaps) / sum, y = c.Y0;
                for (int k = 0; k < c.Rows; k++)
                {
                    rows[k].High *= scale;
                    rows[k].Y = y + rows[k].High * 0.5f;
                    y += rows[k].High + gap[k];
                }
                // a board that has worked loose
                if (make == 1 && !c.IsEnd(f)) rows[r.Int(1, c.Rows)].Sunk = -0.005f;
            }

            float lb = c.Chest ? c.LenB - 2f * Batten : c.LenB;
            int lids = Mathf.Max(3, Mathf.RoundToInt(lb / 0.150f));
            c.LidAt = new float[lids]; c.LidWide = new float[lids];
            {
                var r = new DetailRng(h.Seed, 65);
                var gap = new float[lids];
                float sum = 0f, gaps = 0f;
                for (int k = 0; k < lids; k++)
                {
                    c.LidWide[k] = r.Range(0.85f, 1.15f); sum += c.LidWide[k];
                    gap[k] = k < lids - 1 ? r.Range(0.004f, 0.008f) : 0f; gaps += gap[k];
                }
                float scale = (lb - gaps) / sum, b = -lb * 0.5f;
                for (int k = 0; k < lids; k++)
                {
                    c.LidWide[k] *= scale;
                    c.LidAt[k] = b + c.LidWide[k] * 0.5f;
                    b += c.LidWide[k] + gap[k];
                }
                c.Lifted = r.Int(0, lids);
                c.HoleLen = r.Range(0.20f, 0.30f) * c.LenA; c.HoleAt = r.Range(-0.14f, 0.14f) * c.LenA;
            }
            return c;
        }

        private static void Case(DetailHost h, DetailSink s, int make)
        {
            // the boards lie on the old faces, so the old box can stay as the caster; the battens stand out by 2 cm
            var c = Setup(h, s, make);
            var r0 = new DetailRng(h.Seed);
            string sign = s_signs[r0.Int(0, s_signs.Length)], lot = s_lots[r0.Int(0, s_lots.Length)];
            int rows = c.Rows, lids = Mathf.Max(3, Mathf.RoundToInt(c.Z.z / 0.150f));
            float perRow = c.Raw ? 8f : 4f;
            s.Begin(c.Wood);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                s.Mat(c.Wood);
                if (e >= Batten)
                {
                    Skin(h, s, l, c.Old, c.Foot, c.Old.y * 0.5f, rows, lids, perRow, 0f);
                    continue;
                }
                bool gaps = e < 0.00475f, near = e < 0.0016f;
                float yb = !c.Skids && !gaps ? c.Foot : c.Y0, top = gaps ? c.Top : c.Y1;
                if (gaps) { Core(c, l); if (!c.Broken) Seam(c, l); }
                else Skin(h, s, l, new Vector3(c.Z.x - 2f * Batten, 0f, c.Z.z - 2f * Batten), yb, c.Y1 + Batten, rows, lids, perRow, Batten);
                for (int f = 0; f < 4; f++)
                {
                    if (gaps) Boards(c, l, f, near);
                    Battens(c, l, f, gaps, near, yb, top);
                }
                if (gaps) LidBoards(c, l, near);
                LidBattens(c, l, gaps, near);
                Under(c, l, gaps, near, yb);
                if (near) { s.Mat(c.Metal); Nails(c); }
                Hardware(c, l, e, sign, lot);
            }
            s.End();
        }

        /// <summary>One side of the case: rotation with +z out, x to the right as seen from inside.</summary>
        private static Quaternion Side(int f, out Vector3 n, out float deep, out float wide, Vector3 size)
        {
            n = f == 0 ? Vector3.back : f == 1 ? Vector3.forward : f == 2 ? Vector3.right : Vector3.left;
            deep = (f < 2 ? size.z : size.x) * 0.5f; wide = f < 2 ? size.x : size.z;
            return Quaternion.LookRotation(n, Vector3.up);
        }

        /// <summary>Five plain faces with the picture of whole rows of boards.</summary>
        private static void Skin(DetailHost h, DetailSink s, int l, Vector3 size, float y0, float y1, int rows, int lids, float perRow, float lid)
        {
            float x = size.x * 0.5f, z = size.z * 0.5f, v = rows / perRow;
            Vector3 P(float a, float b, float c) => new Vector3(a * x, b > 0f ? y1 : y0, c * z);
            for (int f = 0; f < 4; f++)
            {
                Side(f, out Vector3 n, out _, out float wide, size);
                Vector3 a = f < 2 ? P(-1f, 0f, n.z) : P(n.x, 0f, -1f), b = f < 2 ? P(1f, 0f, n.z) : P(n.x, 0f, 1f), up = Vector3.up * (y1 - y0 - lid);
                float w = wide * (perRow > 5f ? 0.8f : 1f), u = f * 0.31f, v0 = 0f;
                // raw: a stretch of the picture with no nail, from the row that keeps the joint of row 5 out
                bool raw = perRow > 5f;
                if (raw) { u = 0.52f; w = 0.22f; v0 = 0.375f; }
                s.Uv(Vector2.one, Vector2.zero);
                s.Q(s.V(a, n, new Vector2(u, v0)), s.V(b, n, new Vector2(u + w, v0)), s.V(b + up, n, new Vector2(u + w, v0 + v)), s.V(a + up, n, new Vector2(u, v0 + v)));
            }
            // the lid lies over the battens, to the full size
            float X = x + lid, Z = z + lid, t = lids / perRow;
            int L(float a, float b, float y, Vector3 n, float q) => s.V(new Vector3(a * X, y, b * Z), n, perRow > 5f ? new Vector2(0.63f + a * 0.11f, 0.375f + q) : new Vector2(a * X, q));
            s.Q(L(-1f, -1f, y1, Vector3.up, 0f), L(1f, -1f, y1, Vector3.up, 0f), L(1f, 1f, y1, Vector3.up, t), L(-1f, 1f, y1, Vector3.up, t));
            if (lid <= 0f) return;
            for (int f = 0; f < 4; f++)
            {
                Side(f, out Vector3 n, out _, out _, size);
                Vector3 r = Vector3.Cross(Vector3.up, n), c = new Vector3(n.x * X, y1, n.z * Z), w = f < 2 ? r * X : r * Z, d = Vector3.down * lid;
                float u0 = perRow > 5f ? 0.52f : 0f, u1 = perRow > 5f ? 0.74f : 1f;
                float hi = perRow > 5f ? 0.07f : 0.10f, lo = perRow > 5f ? 0.04f : 0.07f;
                s.Q(s.V(c - w, n, new Vector2(u0, hi)), s.V(c + w, n, new Vector2(u1, hi)), s.V(c + w + d, n, new Vector2(u1, lo)), s.V(c - w + d, n, new Vector2(u0, lo)));
            }
        }

        // ------------------------------------------------------------------------------------------------ wood

        /// <summary>The dark inside behind the boards. The broken case is open from above: walls of a pit under the lid.</summary>
        private static void Core(Crate c, int l)
        {
            var s = c.S;
            DetailWood.Dark(s, !c.Raw);
            // just behind the faces of the boards: no look through a gap round a corner
            float into = 2f * (Batten + 0.006f), top = c.Broken ? PitFloor(c) : c.Y1 + 0.002f;
            DetailKit.One(s, l, new Vector3(0f, (c.Y0 + top) * 0.5f, 0f), new Vector3(c.Z.x - into, top - c.Y0, c.Z.z - into), Quaternion.identity, Faces.Bottom);
            if (!c.Broken) return;
            // walls just inside the backs of the boards, the sunk ones too, so nothing shows past them; none where the board of one end is gone
            float wall = 2f * (Batten + Board + 0.004f);
            var pit = new Vector3(c.Z.x - wall, 0f, c.Z.z - wall);
            for (int f = 0; f < 4; f++)
            {
                if (f == c.End + 1) continue;
                Side(f, out Vector3 n, out float deep, out _, pit);
                Side(f, out _, out _, out float wide, c.Old);
                Vector3 r = Vector3.Cross(Vector3.up, n) * (wide * 0.5f), m = n * deep, low = Vector3.up * (top - 0.015f), high = Vector3.up * (c.Y1 + 0.004f);   // into the floor and past a lifted lid plank
                s.Quad(m - r + low, m + r + low, m + r + high, m - r + high, -n);
                // and from behind: a look through a split board or a lid gap must end in the dark, not leave the case
                s.Quad(m - r + low, m + r + low, m + r + high, m - r + high, n);
            }
        }

        /// <summary>Dark filling at the height of the seam: the core lies deep and the battens have no backs, so a look into the seam at a
        /// corner would leave the case.</summary>
        private static void Seam(Crate c, int l)
        {
            DetailWood.Dark(c.S, !c.Raw);
            float y0 = c.Top - (c.Chest ? 0.006f : 0.004f), y1 = c.Chest ? c.Yl + 0.006f : c.Y1 + 0.002f;
            DetailKit.One(c.S, l, new Vector3(0f, (y0 + y1) * 0.5f, 0f), new Vector3(c.Z.x - 0.016f, y1 - y0, c.Z.z - 0.016f), Quaternion.identity, Faces.Bottom | Faces.Top);
        }

        /// <summary>The broken case is empty down to under the board that is gone.</summary>
        private static float PitFloor(Crate c)
        {
            var row = c.Face[c.End + 1][c.Rows - 1];
            return row.Y - row.High * 0.5f - 0.003f;
        }

        private static void Boards(Crate c, int l, int f, bool near)
        {
            var s = c.S;
            var q = Side(f, out Vector3 n, out float deep, out _, c.Z);
            float plane = deep - Batten, len = f < 2 ? c.Z.x - 2f * Batten : c.Z.z - 2f * (Batten + Board);
            var pull = new DetailRng(c.H.Seed, 59);
            int pf = pull.Int(0, 4), pk = pull.Int(0, c.Rows);
            float way = pull.Chance(0.5f) ? 1f : -1f;
            for (int k = 0; k < c.Rows; k++)
            {
                var row = c.Face[f][k];
                int seed = c.H.Seed + f * 37 + k;
                Vector3 m = n * (plane - Board * 0.5f - row.Sunk) + Vector3.up * row.Y;
                var lean = Quaternion.AngleAxis(row.Roll, n) * q;
                // the top board of one end is gone
                if (c.Broken && f == c.End + 1 && k == c.Rows - 1) continue;
                if (c.Broken && f == c.Front && k == c.Rows / 2) { Split(c, q, n * plane + Vector3.up * row.Y, len, row.High, seed, near); continue; }
                float w = len;
                if (f == pf && k == pk) { w -= 0.006f; m += q * new Vector3(way * 0.003f, 0f, 0f); }
                DetailWood.Plank(s, l, m, lean, new Vector3(w, row.High, Board), seed, 0f, near ? 0.003f : 0f, Faces.Back | Faces.Ends | (near || c.Broken ? Faces.None : Faces.Bottom | Faces.Top));
            }
        }

        /// <summary>A board split along its grain: two pieces that meet on a ragged line, open at one end, with splinters.</summary>
        private static void Split(Crate c, Quaternion q, Vector3 at, float len, float high, int seed, bool near)
        {
            var s = c.S;
            var r = new DetailRng(seed, 67);
            var x = new float[5]; var y = new float[5]; var g = new float[5];
            for (int i = 0; i < 5; i++)
            {
                x[i] = -len * 0.5f + len * i / 4f + (i > 0 && i < 4 ? r.Range(-0.05f, 0.05f) : 0f);
                y[i] = (i % 2 == 0 ? -1f : 1f) * r.Range(0.004f, 0.026f);
                g[i] = Mathf.Lerp(0.016f, 0.002f, i / 4f) * 0.5f;
            }
            float h = high * 0.5f, cut = near ? 0.002f : 0f;
            var low = new Vector2[7]; var up = new Vector2[7];
            low[0] = new Vector2(-len * 0.5f, -h); low[1] = new Vector2(len * 0.5f, -h);
            up[5] = new Vector2(len * 0.5f, h); up[6] = new Vector2(-len * 0.5f, h);
            for (int i = 0; i < 5; i++) { low[6 - i] = new Vector2(x[i], y[i] - g[i]); up[i] = new Vector2(x[i], y[i] + g[i]); }
            DetailWood.Grain(s, seed, len * 0.5f, h, Board, false);
            Poly(s, low, Board, at, Quaternion.AngleAxis(-0.5f, q * Vector3.forward) * q, cut);
            Poly(s, up, Board, at + Vector3.up * 0.002f, Quaternion.AngleAxis(0.7f, q * Vector3.forward) * q, cut);
            if (!near) return;
            if (c.Raw) DetailWood.Bare(s);
            for (int i = 1; i <= 3; i++)
            {
                float way = i == 2 ? -1f : 1f, tip = r.Range(0.008f, 0.012f), long0 = r.Range(0.07f, 0.11f);
                Vector3 P(float a, float b, float d) => at + q * new Vector3(a, b, d);
                float by = y[i] - g[i] - 0.004f;
                Vector3 b0 = P(x[i], by - 0.008f, -0.001f), b1 = P(x[i], by + 0.007f, -0.001f), t = P(x[i] + way * long0, by + r.Range(-0.008f, 0.012f), tip);
                Vector3 back = q * new Vector3(0f, 0f, -0.007f);
                s.Tri(b0, b1, t, Vector3.Cross(b1 - b0, t - b0) * (Vector3.Dot(Vector3.Cross(b1 - b0, t - b0), q * Vector3.forward) < 0f ? -1f : 1f));
                s.Tri(b1, t, b1 + back, q * Vector3.up);
                s.Tri(b0, t, b0 + back, q * Vector3.down);
            }
        }

        /// <summary>Uprights, rails and what stands between them, by make.</summary>
        private static void Battens(Crate c, int l, int f, bool gaps, bool near, float yb, float top)
        {
            var s = c.S;
            var q = Side(f, out Vector3 n, out float deep, out float wide, c.Z);
            float plane = deep - Batten, span = f < 2 ? wide : wide - 2f * Batten, bw = c.Bw, cut = near ? 0.0025f : 0f;
            bool end = c.IsEnd(f);
            float ub = end ? bw - 0.012f : bw, mid = (yb + top) * 0.5f, tall = top - yb, free = span - 2f * ub, up = tall - 2f * bw;
            int seed = c.H.Seed + 400 + f * 23;
            Vector3 o = n * (plane + Batten * 0.5f);
            var stand = q * Quaternion.AngleAxis(90f, Vector3.forward);
            for (int i = -1; i <= 1; i += 2)
            {
                // uprights of two sides cover the ends of the others
                DetailWood.Plank(s, l, o + q * new Vector3(i * (span - ub) * 0.5f, mid, 0f), stand, new Vector3(tall, ub, Batten), ++seed, 0f, cut,
                    (gaps ? Faces.Back | Faces.Left : Faces.Back | Faces.Ends) | (f < 2 ? Faces.None : i < 0 ? Faces.Top : Faces.Bottom));
                DetailWood.Plank(s, l, o + Vector3.up * (i < 0 ? yb + bw * 0.5f : top - bw * 0.5f), q, new Vector3(free + 2f * cut, bw, Batten), ++seed, 0f, cut,
                    Faces.Back | Faces.Ends | (i < 0 ? Faces.Bottom : gaps ? Faces.None : Faces.Top));   // the top shows in the seam under the lid
            }
            void Stand(float x) => DetailWood.Plank(s, l, o + q * new Vector3(x, mid, 0f), stand, new Vector3(up + 2f * cut, bw, Batten), ++seed, 0f, cut, Faces.Back | Faces.Ends);
            Vector3 heart = o + Vector3.up * mid;
            // a long side is braced in bays, with an upright between two
            int bays = end || !gaps ? 1 : Mathf.Max(1, Mathf.RoundToInt(free / 1.0f));
            float bay = (free - (bays - 1) * bw) / bays;
            float Bay(int i) => -free * 0.5f + bay * 0.5f + i * (bay + bw);
            switch (c.Make)
            {
                case 1:
                    for (int i = 0; i < bays; i++) Brace(s, l, heart + q * new Vector3(Bay(i), 0f, 0f), q, bay, up, bw, (f + i & 1) == 0, ++seed, near);
                    for (int i = 1; i < bays; i++) Stand(Bay(i) - (bay + bw) * 0.5f);
                    break;
                case 5:
                    if (!end)
                    {
                        for (int i = 0; i < bays; i++)
                        {
                            var at = heart + q * new Vector3(Bay(i), 0f, 0f);
                            Brace(s, l, at, q, bay, up, bw, true, ++seed, near);
                            if (gaps) Brace(s, l, at - n * 0.003f, q, bay, up, bw, false, ++seed, near);
                        }
                        for (int i = 1; i < bays; i++) Stand(Bay(i) - (bay + bw) * 0.5f);
                    }
                    else if (!gaps) Brace(s, l, heart, q, free, up, bw, (f & 1) == 0, ++seed, false);
                    else
                    {
                        float yc = Mathf.Lerp(c.Y0, c.Y1, 0.70f), low = yb + bw, high = yc - 0.0225f;
                        Brace(s, l, o + Vector3.up * ((low + high) * 0.5f), q, free, high - low, bw, (f & 1) == 0, ++seed, true);
                        Grip(s, n * plane + Vector3.up * yc, q, Mathf.Min(0.30f, free - 0.06f), ++seed);
                    }
                    break;
                case 2:
                    if (!end) { Stand(-free / 6f); Stand(free / 6f); }
                    break;
                case 3:
                    if (end) break;
                    int m = span > 0.95f ? Mathf.Max(1, Mathf.RoundToInt(free / 0.42f) - 1) : 0;
                    for (int i = 1; i <= m; i++) Stand(-free * 0.5f + free * i / (m + 1));
                    if (f == c.Front && gaps) Hanging(c, q, n * (plane + Batten - 0.001f), free, yb + bw, up, near);
                    break;
                case 4:
                    if (!end && gaps) { Stand(-0.24f * wide); Stand(0.24f * wide); }
                    break;
            }
        }

        /// <summary>Diagonal batten that fills the field between the frame from corner to corner.</summary>
        private static void Brace(DetailSink s, int l, Vector3 c, Quaternion q, float w, float t, float band, bool rising, int seed, bool shut)
        {
            float len = Mathf.Sqrt(w * w + t * t), dx = Mathf.Min(w * 0.5f, band * 0.5f * len / t), dy = Mathf.Min(t * 0.5f, band * 0.5f * len / w), f = rising ? 1f : -1f, x = w * 0.5f, y = t * 0.5f, z = Batten * 0.5f;
            Vector2 along = new Vector2(w * f, t) / len, across = new Vector2(-along.y, along.x);
            DetailWood.Grain(s, seed, len * 0.5f, band * 0.5f, Batten, false);
            var p = new[] { new Vector2(-x, -y), new Vector2(-x + dx, -y), new Vector2(x, y - dy), new Vector2(x, y), new Vector2(x - dx, y), new Vector2(-x, -y + dy) };
            int V(int i, float d, Vector3 n) { Vector2 o = new Vector2(p[i].x * f, p[i].y); return s.V(c + q * new Vector3(o.x, o.y, d), q * n, new Vector2(Vector2.Dot(o, along), Vector2.Dot(o, across))); }
            Vector3 up = Vector3.forward;
            s.Q(V(0, z, up), V(1, z, up), V(2, z, up), V(3, z, up)); s.Q(V(0, z, up), V(3, z, up), V(4, z, up), V(5, z, up));
            Vector3 low = new Vector3(t * f, -w, 0f);
            s.Q(V(1, -z, low), V(2, -z, low), V(2, z, low), V(1, z, low)); s.Q(V(5, -z, -low), V(4, -z, -low), V(4, z, -low), V(5, z, -low));
            if (!shut) return;
            // the two sides and the top of its ends: a look down the joint would go into it
            Vector3 side = Vector3.right * f;
            s.Q(V(2, -z, side), V(3, -z, side), V(3, z, side), V(2, z, side)); s.Q(V(0, -z, -side), V(5, -z, -side), V(5, z, -side), V(0, z, -side));
            s.Q(V(3, -z, Vector3.up), V(4, -z, Vector3.up), V(4, z, Vector3.up), V(3, z, Vector3.up));
        }

        /// <summary>The front brace of the broken case: torn in two, the long lower piece hangs out of line on its nail.</summary>
        private static void Hanging(Crate c, Quaternion q, Vector3 face, float free, float y, float up, bool near)
        {
            var s = c.S;
            // as the reader sees it: x to the right, which is -x of q
            Vector2 a = new Vector2(-free * 0.5f + 0.02f, y), b = new Vector2(free * 0.5f - 0.02f, y + up), d = (b - a).normalized, w = new Vector2(-d.y, d.x) * 0.029f;
            float len = (b - a).magnitude, turn = -7f * Mathf.Deg2Rad;
            Vector2 pin = a + d * 0.05f;
            Vector2 Turned(Vector2 p) { Vector2 v = p - pin; return pin + new Vector2(v.x * Mathf.Cos(turn) - v.y * Mathf.Sin(turn), v.x * Mathf.Sin(turn) + v.y * Mathf.Cos(turn)); }
            Vector2 Flip(Vector2 p) => new Vector2(-p.x, p.y);
            var lower = new[] { a - w, a + d * len * 0.55f - w, a + d * len * 0.63f - w * 0.3f, a + d * len * 0.57f + w * 0.2f, a + d * len * 0.66f + w, a + w };
            for (int i = 0; i < lower.Length; i++) lower[i] = Flip(Turned(lower[i]));
            var stub = new[] { a + d * len * 0.80f - w, b - w, b + w, a + d * len * 0.84f + w, a + d * len * 0.78f + w * 0.1f, a + d * len * 0.83f - w * 0.4f };
            for (int i = 0; i < stub.Length; i++) stub[i] = Flip(stub[i]);
            // each piece in a frame of its own length, so the grain runs along it and stays inside one plank of the picture
            Along(lower, c.H.Seed + 71);
            Along(stub, c.H.Seed + 72);
            void Along(Vector2[] p, int seed)
            {
                Vector2 e = p[1] - p[0];
                if (e.x < 0f) e = -e;
                e *= 1f / e.magnitude;
                Vector2 o = new Vector2(-e.y, e.x), lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
                var own = new Vector2[p.Length];
                for (int i = 0; i < p.Length; i++) { own[i] = new Vector2(Vector2.Dot(p[i], e), Vector2.Dot(p[i], o)); lo = new Vector2(Mathf.Min(lo.x, own[i].x), Mathf.Min(lo.y, own[i].y)); hi = new Vector2(Mathf.Max(hi.x, own[i].x), Mathf.Max(hi.y, own[i].y)); }
                Vector2 mid = (lo + hi) * 0.5f, half = (hi - lo) * 0.5f;
                for (int i = 0; i < p.Length; i++) own[i] -= mid;
                DetailWood.Grain(s, seed, half.x, half.y, Batten, false);
                Vector2 m = e * mid.x + o * mid.y;
                Poly(s, own, Batten - 0.002f, face + q * new Vector3(m.x, m.y, 0f), q * Quaternion.AngleAxis(Mathf.Atan2(e.y, e.x) * Mathf.Rad2Deg, Vector3.forward), near ? 0.0025f : 0f);
            }
            if (!near) return;
            s.Mat(c.Metal);
            DetailWood.Nail(s, face + q * new Vector3(-pin.x, pin.y, 0f), q, 0.009f);
            s.Mat(c.Wood);
        }

        /// <summary>Grip cleat on an end: a bar with its underside cut back for the fingers.</summary>
        private static void Grip(DetailSink s, Vector3 at, Quaternion q, float wide, int seed)
        {
            const float deep = 0.0225f, high = 0.0225f, lip = -0.007f;
            float x = wide * 0.5f;
            DetailWood.Grain(s, seed, x, high, deep, false);
            Vector3 P(float a, float y, float d) => at + q * new Vector3(a, y, d);
            void Face(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n)
            {
                Vector3 nn = q * n;
                int V(Vector3 p) { Vector3 o = Quaternion.Inverse(q) * (p - at); return s.V(p, nn, new Vector2(o.x, o.y + o.z)); }
                s.Q(V(p0), V(p1), V(p2), V(p3));
            }
            Face(P(-x, lip, deep), P(x, lip, deep), P(x, high, deep), P(-x, high, deep), Vector3.forward);
            Face(P(-x, high, 0f), P(x, high, 0f), P(x, high, deep), P(-x, high, deep), Vector3.up);
            Face(P(-x, -high, 0f), P(x, -high, 0f), P(x, lip, deep), P(-x, lip, deep), new Vector3(0f, -deep, lip + high));
            for (int i = -1; i <= 1; i += 2) Face(P(i * x, -high, 0f), P(i * x, lip, deep), P(i * x, high, deep), P(i * x, high, 0f), Vector3.right * i);
        }

        private static void LidBoards(Crate c, int l, bool near)
        {
            var s = c.S;
            var q = Quaternion.LookRotation(Vector3.up, c.LongX ? Vector3.back : Vector3.right);
            float la = c.Chest ? c.LenA - 2f * Batten : c.LenA, cut = near ? 0.003f : 0f;
            int lids = c.LidAt.Length;
            for (int k = 0; k < lids; k++)
            {
                float w = c.LidWide[k], rise = k == c.Lifted ? 0.002f : 0f;
                Vector3 m = c.B * c.LidAt[k] + Vector3.up * (c.Y1 + Batten * 0.5f + rise);
                int seed = c.H.Seed + 600 + k;
                if (c.Broken && k == 1)
                {
                    // smashed through: two ragged ends, the shorter one has dropped into the case
                    for (int i = -1; i <= 1; i += 2)
                    {
                        float x0 = i * la * 0.5f, x1 = c.HoleAt + i * c.HoleLen * 0.5f, len = Mathf.Abs(x1 - x0), h = w * 0.5f;
                        bool sunk = c.HoleAt * i > 0f;
                        var p = new[] { new Vector2(x0, -h), new Vector2(x1 + i * 0.01f, -h), new Vector2(x1 - i * 0.035f, -h * 0.45f), new Vector2(x1 + i * 0.045f, -h * 0.05f), new Vector2(x1 - i * 0.015f, h * 0.35f), new Vector2(x1 + i * 0.03f, h), new Vector2(x0, h) };
                        Vector3 at = c.B * c.LidAt[k] + Vector3.up * (c.Y1 + Batten);
                        var tip = q;
                        if (sunk)
                        {
                            // turned about its nailed end
                            Vector3 pin = at + c.A * x0, axis = Vector3.Cross(c.A, Vector3.up);
                            var t = Quaternion.AngleAxis(i * 4f, axis);
                            if ((t * (-c.A * i)).y > 0f) t = Quaternion.AngleAxis(-i * 4f, axis);
                            at = pin + t * (at - pin) + Vector3.down * 0.006f; tip = t * q;
                        }
                        DetailWood.Grain(s, seed + i, len * 0.5f + 0.03f, h, Batten, false, (x0 + x1) * 0.5f);
                        Poly(s, p, Batten, at, tip, cut);
                    }
                    continue;
                }
                // which edge of the plank is the rim of the lid
                bool first = k == 0, last = k == lids - 1;
                bool top = c.LongX ? first : last, bottom = c.LongX ? last : first;
                // near, its underside too: a stacked crate is seen from below through the seam
                DetailWood.Plank(s, l, m, q, new Vector3(la, w, Batten), seed, c.Chest ? 0f : 0.004f, cut,
                    near ? Faces.None : Faces.Back | (c.Broken || top ? Faces.None : Faces.Top) | (c.Broken || bottom ? Faces.None : Faces.Bottom));
            }
            if (!c.Chest) return;
            // the skirt of the chest lid, over the body to the full size
            // further off the slot under the skirt is shut, so nothing shows through it
            float y0 = c.Yl + (near ? 0.003f : -0.003f), y1 = c.Y1 + Batten;
            for (int f = 0; f < 4; f++)
            {
                var side = Side(f, out Vector3 n, out float deep, out float wide, c.Z);
                bool end = c.IsEnd(f);
                DetailWood.Plank(s, l, n * (deep - Batten * 0.5f) + Vector3.up * ((y0 + y1) * 0.5f), side, new Vector3(end ? wide - 2f * Batten : wide, y1 - y0, Batten), c.H.Seed + 640 + f, 0f, cut,
                    (end ? Faces.Ends : Faces.None) | (near ? Faces.None : Faces.Bottom | Faces.Back));
            }
        }

        /// <summary>Where the battens of the lid lie, along the case.</summary>
        private static float[] Across(Crate c)
        {
            if (c.Make == 4) return new[] { -0.24f * c.LenA, 0.24f * c.LenA };
            if (c.Chest) return new[] { -c.LenA * 0.5f + 0.10f, c.LenA * 0.5f - 0.10f };
            int cross = c.LenA > 1.2f ? 3 : 2;
            var at = new float[cross];
            for (int i = 0; i < cross; i++) at[i] = Mathf.Lerp(-c.LenA * 0.5f + c.Bw * 1.3f, c.LenA * 0.5f - c.Bw * 1.3f, i / (cross - 1f));
            return at;
        }

        private static void LidBattens(Crate c, int l, bool gaps, bool near)
        {
            var s = c.S;
            float y = c.E2.y - Batten * 0.5f, cut = near ? 0.0025f : 0f, bw = c.Bw;
            int seed = c.H.Seed + 700;
            if (c.Make == 5 && gaps)
            {
                // a frame, mitred at the corners
                var flat = Quaternion.LookRotation(Vector3.up, Vector3.forward);
                float x = c.E2.x - 0.004f, z = c.E2.z - 0.004f;
                var o = new[] { new Vector2(-x, -z), new Vector2(x, -z), new Vector2(x, z), new Vector2(-x, z) };
                var i = new[] { new Vector2(-x + bw, -z + bw), new Vector2(x - bw, -z + bw), new Vector2(x - bw, z - bw), new Vector2(-x + bw, z - bw) };
                for (int k = 0; k < 4; k++)
                {
                    int j = (k + 1) % 4;
                    bool alongX = (k & 1) == 0;
                    Vector2 m = (o[k] + o[j] + i[k] + i[j]) * 0.25f;
                    var p = new[] { o[k] - m, o[j] - m, i[j] - m, i[k] - m };
                    if (!alongX) for (int v = 0; v < 4; v++) p[v] = new Vector2(p[v].y, -p[v].x);
                    DetailWood.Grain(s, ++seed, alongX ? x : z, bw * 0.5f, Batten, false);
                    // a quarter turn for the two sides that run the other way
                    var turn = alongX ? flat : flat * Quaternion.AngleAxis(90f, Vector3.forward);
                    var at = flat * new Vector3(m.x, m.y, 0f) + Vector3.up * c.E2.y;
                    Poly(s, p, Batten, at, turn, cut, true);      // underside: seen through the plank gaps
                }
                return;
            }
            var q = Quaternion.LookRotation(Vector3.up, c.LongX ? Vector3.right : Vector3.back);
            float len = c.Make == 4 ? c.LenB : c.Chest ? c.LenB - 2f * Batten - 0.01f : c.LenB - 0.03f;
            foreach (float a in Across(c))
            {
                Vector3 m = c.A * a + Vector3.up * y;
                if (c.Make == 1 && gaps)
                {
                    float x = len * 0.5f, h = bw * 0.5f, k = 0.02f;
                    DetailWood.Grain(s, ++seed, x, h, Batten, false);
                    Poly(s, new[] { new Vector2(-x, -h + k), new Vector2(-x + k, -h), new Vector2(x - k, -h), new Vector2(x, -h + k), new Vector2(x, h - k), new Vector2(x - k, h), new Vector2(-x + k, h), new Vector2(-x, h - k) },
                        Batten, m + Vector3.up * (Batten * 0.5f), q, cut);
                }
                else DetailWood.Plank(s, l, m, q, new Vector3(len, bw, Batten), ++seed, 0.004f, cut, Faces.Back);
            }
        }

        /// <summary>Skids with sloped ends, or two low battens under the ends: the case never sits flat on the floor.</summary>
        private static void Under(Crate c, int l, bool gaps, bool near, float yb)
        {
            var s = c.S;
            if (c.Skids)
            {
                float high = c.Y0 - c.Foot, len = c.Z.z - 0.05f;
                for (int i = -1; i <= 1; i += 2)
                {
                    var m = new Vector3(i * (c.E2.x - 0.11f), (c.Y0 + c.Foot) * 0.5f, 0f);
                    DetailWood.Grain(s, c.H.Seed + 800 + i, len * 0.5f, high * 0.5f, 0.09f, false);
                    if (!near) { if (c.Raw) DetailWood.Bare(s); DetailKit.One(s, l, m, new Vector3(0.09f, high, len), Quaternion.identity, Faces.Bottom | Faces.Top); continue; }
                    float x = len * 0.5f, h = high * 0.5f, k = 0.03f;
                    var side = new[] { new Vector2(-x + k, -h), new Vector2(x - k, -h), new Vector2(x, -h + k), new Vector2(x, h), new Vector2(-x, h), new Vector2(-x, -h + k) };
                    Poly(s, side, 0.09f, m + Vector3.right * 0.045f, Quaternion.LookRotation(Vector3.right, Vector3.up), 0.002f, true);
                }
            }
            else if (gaps)
            {
                for (int i = -1; i <= 1; i += 2)
                {
                    if (c.Raw) DetailWood.Bare(s);
                    else DetailWood.Grain(s, c.H.Seed + 800 + i, c.LenB * 0.5f, 0.0125f, c.Bw, false);
                    var size = c.A * c.Bw + Vector3.up * (yb - c.Foot) + c.B * (c.LenB - 0.012f);
                    DetailKit.One(s, l, c.A * (i * (c.LenA * 0.5f - c.Bw * 0.5f - 0.004f)) + Vector3.up * ((yb + c.Foot) * 0.5f), size, Quaternion.identity, Faces.Bottom | Faces.Top);
                }
            }
        }

        /// <summary>Nails where the boards cross the uprights and on the lid, some missing, none quite in line.</summary>
        private static void Nails(Crate c)
        {
            var s = c.S;
            var r = new DetailRng(c.H.Seed, 66);
            void Head(Vector3 at, Quaternion q)
            {
                float turn = r.Range(0f, 90f), d = r.Range(0.0055f, 0.0072f);
                if (!r.Chance(0.15f)) DetailWood.Nail(s, at, q * Quaternion.AngleAxis(turn, Vector3.forward), d);
            }
            for (int f = 0; f < 4; f++)
            {
                var q = Side(f, out Vector3 n, out float deep, out float wide, c.Z);
                float span = f < 2 ? wide : wide - 2f * Batten, ub = c.IsEnd(f) ? c.Bw - 0.012f : c.Bw, x = (span - ub) * 0.5f;
                for (int i = -1; i <= 1; i += 2)
                {
                    float at = i * x + r.Range(-0.006f, 0.006f);
                    for (int k = 0; k < c.Rows; k++)
                    {
                        var row = c.Face[f][k];
                        for (int m = -1; m <= 1; m += 2)
                            Head(n * deep + q * new Vector3(at + r.Range(-0.004f, 0.004f), row.Y + m * row.High * 0.27f, 0f), q);
                    }
                }
            }
            var up = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            if (c.Make != 5)
                foreach (float a in Across(c))
                    for (int k = 0; k < c.LidAt.Length; k++)
                        Head(c.A * (a + r.Range(-0.012f, 0.012f)) + c.B * c.LidAt[k] * 0.96f + Vector3.up * c.E2.y, up);
            float end = (c.Chest ? c.LenA - 2f * Batten : c.LenA) * 0.5f - 0.024f;
            for (int k = 0; k < c.LidAt.Length; k++)
                for (int i = -1; i <= 1; i += 2)
                {
                    if (c.Broken && k == 1 || c.Make == 5) continue;
                    Head(c.A * (i * end) + c.B * (c.LidAt[k] + r.Range(-0.25f, 0.25f) * c.LidWide[k]) + Vector3.up * (c.Y1 + Batten + (k == c.Lifted ? 0.002f : 0f)), up);
                }
        }

        // ------------------------------------------------------------------------------------------------ hardware

        private static void Hardware(Crate c, int l, float e, string sign, string lot)
        {
            bool near = e < 0.0016f, gaps = e < 0.00475f;
            // rope, hinges and lock are under a pixel wide from the fourth level on
            bool small = e < 0.012f;
            if ((c.Make == 0 || c.Make == 4) && small) Ropes(c, l, near, gaps);
            if (c.Chest && small) Chest(c, l, near, gaps);
            if (c.Chest || c.Make == 5) Irons(c, l, near, gaps);
            if (c.Make == 0 && gaps) Latches(c, l, near);
            if (c.Make == 4) Bands(c, l, near);
            if (c.Make == 1 && near) BentNail(c);
            if (c.Broken && gaps) Wreck(c, l, near);
            if (c.Make == 0 || c.Chest || c.Make == 4) Signs(c, l, e, sign, lot);
        }

        /// <summary>Rope handles on the ends: three strands through two wooden blocks, a knot in front of each.</summary>
        private static void Ropes(Crate c, int l, bool near, bool gaps)
        {
            var s = c.S;
            float y = Mathf.Lerp(c.Y0, c.Y1, 0.66f), bx = Mathf.Min(0.13f, 0.3f * c.LenB), kx = bx / 0.13f;
            for (int side = 0; side < 2; side++)
            {
                int f = c.End + side;
                var q = Side(f, out Vector3 n, out float deep, out _, c.Z);
                float plane = deep - Batten;
                Vector3 P(float x, float dy, float d) => n * (plane + d) + q * new Vector3(x, y + dy, 0f);
                s.Mat(c.Wood);
                for (int i = -1; i <= 1; i += 2)
                {
                    int seed = c.H.Seed + 900 + side * 2 + i;
                    DetailWood.Grain(s, seed, 0.05f, 0.04f, 0.02f, false);
                    if (!gaps) { DetailKit.One(s, l, P(i * bx, 0f, 0.01f), new Vector3(0.07f, 0.095f, 0.02f), q, Faces.Back); continue; }
                    const float w = 0.035f, h = 0.0475f, k = 0.018f;
                    Poly(s, new[] { new Vector2(-w, -h), new Vector2(w, -h), new Vector2(w, h - k), new Vector2(w - k, h), new Vector2(-w + k, h), new Vector2(-w, h - k) }, 0.020f, P(i * bx, 0f, 0.020f), q);
                }
                if (near)
                {
                    s.Mat(c.Metal);
                    for (int i = -1; i <= 1; i += 2)
                        for (int k = -1; k <= 1; k += 2) DetailWood.Nail(s, P(i * (bx + 0.012f * k), 0.028f + 0.004f * k * i, 0.020f), q, 0.008f);
                }
                s.Mat(c.Wood);
                // rope, knots and tail: one bare wood point of the board picture, so they are matte brown and not painted green
                s.Uv(Vector2.zero, new Vector2(0.787f, 0.451f));
                Vector3[] path =
                {
                    P(-bx, 0f, 0.012f), P(-bx + 0.002f * kx, -0.012f, 0.018f), P(-bx + 0.025f * kx, -0.055f, 0.019f), P(-bx + 0.075f * kx, -0.088f, 0.019f), P(0f, -0.093f, 0.0193f),
                    P(bx - 0.075f * kx, -0.088f, 0.019f), P(bx - 0.025f * kx, -0.055f, 0.019f), P(bx - 0.002f * kx, -0.012f, 0.018f), P(bx, 0f, 0.012f),
                };
                if (near) Wire(s, Even(path, 14), 0.0095f, 6, false, false, 0.55f, 0.0058f);
                else if (gaps) Wire(s, Even(path, 7), 0.009f, 5, false, false);
                else { Wire(s, new[] { path[0], path[2], path[4], path[6], path[8] }, 0.0095f, 4, false, false); s.Uv(Vector2.one, Vector2.zero); continue; }
                for (int i = -1; i <= 1; i += 2)
                    Wire(s, new[] { P(i * bx, 0f, 0.018f), P(i * bx, 0f, 0.0285f) }, 0.015f, 5, false, true, 0f, 0f, 0.010f);
                if (near && side == 0) Wire(s, new[] { P(bx, -0.008f, 0.022f), P(bx + 0.006f, -0.026f, 0.0225f), P(bx + 0.016f, -0.040f, 0.020f) }, 0.0062f, 4, false, true);
                s.Uv(Vector2.one, Vector2.zero);
            }
        }

        /// <summary>Draw latches in front, two butt hinges behind.</summary>
        private static void Latches(Crate c, int l, bool near)
        {
            var s = c.S;
            s.Mat(c.Metal);
            var q = Side(c.Front, out Vector3 n, out float deep, out float wide, c.Z);
            var back = Side(c.Front + 1, out Vector3 bn, out _, out _, c.Z);
            for (int i = -1; i <= 1; i += 2)
            {
                Vector3 P(float x, float y, float d) => n * (deep + d) + q * new Vector3(i * 0.28f * wide + x, y, 0f);
                DetailWood.Plank(s, l, P(0f, c.Y1 - 0.035f, 0.0015f), q, new Vector3(0.036f, 0.052f, 0.003f), 0);
                DetailWood.Plank(s, l, P(0f, c.Y1 + 0.010f, 0.0015f), q, new Vector3(0.036f, 0.019f, 0.003f), 0);
                DetailWood.Plank(s, l, P(0f, c.Y1 - 0.043f, 0.0045f), q, new Vector3(0.017f, 0.034f, 0.0045f), 0, 0f, near ? 0.0015f : 0f);
                if (near)
                {
                    Wire(s, new[] { P(-0.011f, c.Y1 - 0.030f, 0.0045f), P(-0.011f, c.Y1 + 0.006f, 0.0052f), P(-0.005f, c.Y1 + 0.013f, 0.0050f), P(0.005f, c.Y1 + 0.013f, 0.0050f), P(0.011f, c.Y1 + 0.006f, 0.0052f), P(0.011f, c.Y1 - 0.030f, 0.0045f) }, 0.0028f, 3, false, false);
                    DetailWood.Nail(s, P(0f, c.Y1 - 0.017f, 0.0032f), q, 0.008f);
                }
                Vector3 H(float x, float y, float d) => bn * (deep + d) + back * new Vector3(i * 0.30f * wide + x, y, 0f);
                Wire(s, new[] { H(-0.045f, c.Y1 - 0.002f, 0.002f), H(0.045f, c.Y1 - 0.002f, 0.002f) }, 0.006f, 4, true, true);
                DetailWood.Plank(s, l, H(0f, c.Y1 - 0.022f, 0.0013f), back, new Vector3(0.090f, 0.034f, 0.0026f), 0, 0f, 0f);
                DetailWood.Plank(s, l, H(0f, c.Y1 + 0.011f, 0.0013f), back, new Vector3(0.090f, 0.018f, 0.0026f), 0, 0f, 0f);
                if (!near) continue;
                DetailWood.Nail(s, H(0f, c.Y1 - 0.026f, 0.0026f), back, 0.010f);
            }
        }

        /// <summary>Drop handles on the ends, strap hinges behind, hasp and padlock in front.</summary>
        private static void Chest(Crate c, int l, bool near, bool gaps)
        {
            var s = c.S;
            s.Mat(c.Metal);
            for (int side = 0; side < 2; side++)
            {
                var q = Side(c.End + side, out Vector3 n, out float deep, out _, c.Z);
                float y = Mathf.Lerp(c.Y0, c.Yl, 0.55f), plane = deep - Batten;
                Vector3 P(float x, float dy, float d) => n * (plane + d) + q * new Vector3(x, y + dy, 0f);
                DetailWood.Plank(s, l, P(0f, 0f, 0.0015f), q, new Vector3(0.160f, 0.080f, 0.003f), 0);
                if (gaps) for (int i = -1; i <= 1; i += 2) DetailWood.Plank(s, l, P(i * 0.055f, 0.012f, 0.009f), q, new Vector3(0.024f, 0.022f, 0.012f), 0);
                Vector3[] grip = { P(-0.055f, 0.012f, 0.012f), P(-0.055f, -0.040f, 0.018f), P(-0.040f, -0.058f, 0.020f), P(0.040f, -0.058f, 0.020f), P(0.055f, -0.040f, 0.018f), P(0.055f, 0.012f, 0.012f) };
                Wire(s, gaps ? grip : new[] { grip[0], grip[2], grip[3], grip[5] }, 0.0075f, near ? 6 : gaps ? 5 : 4, false, false);
                if (near) for (int i = 0; i < 4; i++) DetailWood.Nail(s, P(((i & 1) * 2 - 1) * 0.068f, ((i >> 1) * 2 - 1) * 0.029f, 0.003f), q, 0.009f);
            }
            var front = Side(c.Front, out Vector3 fn, out float fd, out float wide, c.Z);
            var back = Side(c.Front + 1, out Vector3 bn, out _, out _, c.Z);
            float top = c.Y1 + Batten;
            var flat = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            for (int i = -1; i <= 1; i += 2)
            {
                // strap over the lid and down the skirt, knuckle, leaf on the body
                Vector3 H(float y, float d) => bn * (fd + d) + back * new Vector3(i * 0.27f * wide, y, 0f);
                DetailWood.Plank(s, l, H((top + c.Yl) * 0.5f, 0.0015f), back, new Vector3(0.038f, top - c.Yl, 0.003f), 0);
                DetailWood.Plank(s, l, H(c.Yl - 0.033f, 0.0015f), back, new Vector3(0.038f, 0.052f, 0.003f), 0);
                Wire(s, new[] { H(c.Yl, 0.001f) - back * new Vector3(0.021f, 0f, 0f), H(c.Yl, 0.001f) + back * new Vector3(0.021f, 0f, 0f) }, 0.008f, 4, true, true);
                if (!gaps) continue;
                Vector3 lay = bn * fd + back * new Vector3(i * 0.27f * wide, top + 0.003f, 0f);
                Vector3 T(float along, float across) => lay - bn * along + back * new Vector3(across, 0f, 0f);
                var p = new[] { T(0f, -0.019f), T(0f, 0.019f), T(0.17f, 0.012f), T(0.20f, 0f), T(0.17f, -0.012f) };
                Flat(s, p, Vector3.up, 0.003f);
                if (near)
                {
                    foreach (float along in new[] { 0.025f, 0.095f, 0.165f }) DetailWood.Nail(s, T(along, 0f), flat, 0.011f);
                    DetailWood.Nail(s, H(c.Yl - 0.045f, 0.003f), back, 0.010f);
                    DetailWood.Nail(s, H(c.Yl + 0.035f, 0.003f), back, 0.010f);
                }
            }
            // hasp: from the skirt over the rail, stepped back to the boards, the lock through its eye
            float fp = fd - Batten;
            Vector3 F(float y, float d) => fn * (fp + d) + front * new Vector3(0f, y, 0f);
            float rail = c.Top - c.Bw;
            DetailWood.Plank(s, l, F((c.Yl + 0.045f + rail) * 0.5f, Batten + 0.0018f), front, new Vector3(0.038f, c.Yl + 0.045f - rail, 0.0036f), 0);
            DetailWood.Plank(s, l, F(rail - 0.020f, 0.0045f), front, new Vector3(0.038f, 0.040f, 0.0036f), 0);
            if (gaps) Flat(s, new[] { F(rail, Batten + 0.0036f) - front * new Vector3(0.019f, 0f, 0f), F(rail, Batten + 0.0036f) + front * new Vector3(0.019f, 0f, 0f), F(rail - 0.012f, 0.0063f) + front * new Vector3(0.019f, 0f, 0f), F(rail - 0.012f, 0.0063f) - front * new Vector3(0.019f, 0f, 0f) }, fn, 0f);
            float lockY = rail - 0.058f;
            DetailWood.Plank(s, l, F(lockY, 0.016f), front, new Vector3(0.042f, 0.036f, 0.017f), 0, 0f, near ? 0.004f : 0f);
            if (gaps)
                Wire(s, new[] { F(lockY + 0.016f, 0.013f) - front * new Vector3(0.012f, 0f, 0f), F(lockY + 0.032f, 0.012f) - front * new Vector3(0.012f, 0f, 0f), F(lockY + 0.038f, 0.011f), F(lockY + 0.032f, 0.012f) + front * new Vector3(0.012f, 0f, 0f), F(lockY + 0.016f, 0.013f) + front * new Vector3(0.012f, 0f, 0f) }, 0.0035f, near ? 6 : 4, false, false);
            if (near)
            {
                DetailWood.Nail(s, F(c.Yl + 0.028f, Batten + 0.0036f), front, 0.011f);
                DetailWood.Nail(s, F(rail + 0.018f, Batten + 0.0036f), front, 0.011f);
                s.Mat(c.Wood);
                DetailWood.Dark(s, !c.Raw);
                DetailWood.Nail(s, F(lockY - 0.002f, 0.0246f), front * Quaternion.AngleAxis(45f, Vector3.forward), 0.009f);
                s.Mat(c.Metal);
            }
        }

        /// <summary>Irons round the eight corners, screwed on, with a plate on each corner of the lid.</summary>
        private static void Irons(Crate c, int l, bool near, bool gaps)
        {
            var s = c.S;
            s.Mat(c.Metal);
            const float leg = 0.085f, high = 0.055f, t = 0.003f;
            float upper = c.Chest ? c.Y1 + Batten - high * 0.5f - 0.002f : c.Y1 - 0.004f - high * 0.5f, lower = c.Y0 + high * 0.5f + 0.004f;
            float lid = c.Make == 5 ? c.E2.y : c.Y1 + Batten;
            for (int k = 0; k < 8; k++)
            {
                float x = (k & 1) * 2 - 1, z = (k & 2) - 1, y = (k & 4) == 0 ? lower : upper;
                Vector3 front = new Vector3(x * (c.E2.x - leg * 0.5f + t), y, z * (c.E2.z + t * 0.5f)), flank = new Vector3(x * (c.E2.x + t * 0.5f), y, z * (c.E2.z - leg * 0.5f + t));
                if (!gaps)
                {
                    // further off only the outer faces: the plates are thinner than a pixel
                    DetailKit.One(s, l, front, new Vector3(leg, high, t), Quaternion.identity, Faces.All & ~(z > 0f ? Faces.Front : Faces.Back));
                    DetailKit.One(s, l, flank, new Vector3(t, high, leg), Quaternion.identity, Faces.All & ~(x > 0f ? Faces.Right : Faces.Left));
                    continue;
                }
                var qf = Quaternion.LookRotation(new Vector3(0f, 0f, z), Vector3.up);
                var qs = Quaternion.LookRotation(new Vector3(x, 0f, 0f), Vector3.up);
                DetailWood.Plank(s, l, front, qf, new Vector3(leg, high, t), 0);
                DetailWood.Plank(s, l, flank, qs, new Vector3(leg, high, t), 0);
                if (near)
                    for (int i = -1; i <= 1; i += (k & 4) == 0 ? 4 : 2)   // one screw a leg low down
                    {
                        DetailWood.Nail(s, new Vector3(x * (c.E2.x - leg * 0.5f - i * 0.022f), y + i * 0.011f, z * (c.E2.z + t)), qf, 0.011f);
                        DetailWood.Nail(s, new Vector3(x * (c.E2.x + t), y + i * 0.011f, z * (c.E2.z - leg * 0.5f - i * 0.022f)), qs, 0.011f);
                    }
                if ((k & 4) == 0) continue;
                Vector3 corner = new Vector3(x * (c.E2.x + t), lid + 0.0025f, z * (c.E2.z + t));
                Flat(s, new[] { corner, corner - new Vector3(x * 0.085f, 0f, 0f), corner - new Vector3(0f, 0f, z * 0.085f) }, Vector3.up, 0.0025f);
                // its underside: the plate overhangs, and the eye is often below a lid
                s.Tri(corner - Vector3.up * 0.0025f, corner - new Vector3(x * 0.085f, 0.0025f, 0f), corner - new Vector3(0f, 0.0025f, z * 0.085f), Vector3.down);
                if (near) DetailWood.Nail(s, corner - new Vector3(x * 0.028f, 0f, z * 0.028f), Quaternion.LookRotation(Vector3.up, Vector3.forward), 0.012f);
            }
        }

        /// <summary>Two steel straps nailed round the case over their cleats, drawn tight and sealed.</summary>
        private static void Bands(Crate c, int l, bool near)
        {
            var s = c.S;
            s.Mat(c.Metal);
            const float wide = 0.019f, t = 0.0016f, k = 0.006f;
            float bh = c.LenB * 0.5f + 0.001f + t, top = c.E2.y + 0.001f + t, foot = c.Y0, seal = Mathf.Lerp(c.Y0, c.Y1, 0.35f);
            var q = Side(c.Front, out Vector3 n, out float deep, out _, c.Z);
            for (int i = -1; i <= 1; i += 2)
            {
                float a = i * 0.24f * c.LenA;
                Vector3 P(float along, float b, float y) => c.A * (a + along) + c.B * b + Vector3.up * y;
                if (!near)
                {
                    var front = c.A * wide + c.B * t;
                    for (int m = -1; m <= 1; m += 2)
                        DetailKit.One(s, l, P(0f, m * (bh - t * 0.5f), (foot + top) * 0.5f), front + Vector3.up * (top - foot), Quaternion.identity,
                            Faces.Bottom | (c.LongX ? m < 0 ? Faces.Front : Faces.Back : m < 0 ? Faces.Right : Faces.Left));
                    DetailKit.One(s, l, P(0f, 0f, top - t * 0.5f), c.A * wide + Vector3.up * t + c.B * (2f * bh), Quaternion.identity, Faces.Bottom);
                }
                else
                {
                    var path = new[] { new Vector2(-bh, foot), new Vector2(-bh, top - k), new Vector2(-bh + k, top), new Vector2(bh - k, top), new Vector2(bh, top - k), new Vector2(bh, foot) };
                    for (int j = 0; j + 1 < path.Length; j++)
                    {
                        Vector2 d = (path[j + 1] - path[j]).normalized, o = new Vector2(-d.y, d.x), in0 = path[j] - o * t, in1 = path[j + 1] - o * t;
                        Vector3 nn = c.B * o.x + Vector3.up * o.y;
                        float w = wide * 0.5f;
                        s.Quad(P(-w, path[j].x, path[j].y), P(w, path[j].x, path[j].y), P(w, path[j + 1].x, path[j + 1].y), P(-w, path[j + 1].x, path[j + 1].y), nn);
                        for (int m = -1; m <= 1; m += 2)
                            s.Quad(P(m * w, in0.x, in0.y), P(m * w, path[j].x, path[j].y), P(m * w, path[j + 1].x, path[j + 1].y), P(m * w, in1.x, in1.y), c.A * m);
                    }
                }
                // the seal that holds the overlap, and the nails
                float local = Vector3.Dot(q * Vector3.right, c.A) * a;
                Vector3 S(float x, float y, float d) => n * (deep + d) + q * new Vector3(local + x, y, 0f);
                DetailWood.Plank(s, l, S(0f, seal, 0.0045f), q, new Vector3(0.034f, 0.028f, 0.004f), 0);
                if (!near) continue;
                for (int m = -1; m <= 1; m += 2) DetailWood.Plank(s, l, S(0f, seal + m * 0.007f, 0.0075f), q, new Vector3(0.036f, 0.005f, 0.003f), 0, 0f, 0f, Faces.Back | Faces.Ends);
                DetailWood.Nail(s, S(0f, c.Y1 - 0.030f, 0.0028f), q, 0.008f);
                DetailWood.Nail(s, S(0f, c.Y0 + 0.030f, 0.0028f), q, 0.008f);
                if (i < 0) continue;
                // the cut end of the strap stands off
                var lean = Quaternion.AngleAxis(12f, n) * q;
                DetailWood.Plank(s, l, S(0f, seal - 0.012f, 0.0035f) + lean * new Vector3(0f, -0.022f, 0f), lean, new Vector3(wide, 0.044f, t), 0, 0f, 0f, Faces.None);
            }
        }

        private static void BentNail(Crate c)
        {
            var s = c.S;
            s.Mat(c.Metal);
            var q = Side(c.Front, out Vector3 n, out float deep, out float wide, c.Z);
            float x = ((c.Front < 2 ? wide : wide - 2f * Batten) - c.Bw) * 0.5f, y = Mathf.Lerp(c.Y0, c.Y1, 0.58f);
            Vector3 P(float dx, float dy, float d) => n * (deep + d) + q * new Vector3(x + dx, y + dy, 0f);
            Wire(s, new[] { P(0f, 0f, -0.001f), P(0.001f, 0.001f, 0.0065f), P(0.008f, -0.009f, 0.0068f) }, 0.0022f, 4, false, true);
        }

        /// <summary>What shows through the holes of the broken case: wood wool in the pit, two nails where a board was.</summary>
        private static void Wreck(Crate c, int l, bool near)
        {
            var s = c.S;
            var r = new DetailRng(c.H.Seed, 68);
            s.Mat(c.Wood);
            int count = near ? 40 : 14;
            for (int i = 0; i < count; i++)
            {
                float a = c.HoleAt + r.Range(-0.55f, 0.55f) * c.HoleLen, b = c.LidAt[1] + r.Range(-0.13f, 0.13f), y = PitFloor(c) + 0.015f + r.Range(0f, 0.095f);
                float yaw = r.Range(0f, 180f), lean = r.Range(-14f, 14f), len = r.Range(0.10f, 0.18f);
                var q = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(lean, Vector3.forward) * Quaternion.AngleAxis(-90f, Vector3.right);
                DetailWood.Plank(s, l, c.A * a + c.B * b + Vector3.up * y, q, new Vector3(len, 0.0085f, 0.001f), c.H.Seed + 1000 + i, 0f, 0f, Faces.All & ~Faces.Front);
            }
            if (!near) return;
            s.Mat(c.Metal);
            var side = Side(c.End + 1, out Vector3 n, out float deep, out float wide, c.Z);
            var row = c.Face[c.End + 1][c.Rows - 1];
            float x = ((c.End + 1 < 2 ? wide : wide - 2f * Batten) - (c.Bw - 0.012f)) * 0.5f;
            for (int i = -1; i <= 1; i += 2)
            {
                // still in the upright, bent where the board was torn off
                Vector3 P(float dx, float dy, float d) => n * (deep - Batten + d) + side * new Vector3(i * (x - 0.026f) + dx, row.Y + dy, 0f);
                Wire(s, new[] { P(i * 0.012f, 0f, 0.008f), P(-i * 0.002f, 0.002f, 0.010f), P(-i * 0.012f, -0.006f, 0.011f) }, 0.0022f, 4, true, true);
            }
        }

        /// <summary>Stencilled lines on one board of both long sides, two arrows on one end.</summary>
        private static void Signs(Crate c, int l, float e, string sign, string lot)
        {
            var s = c.S;
            s.Mat(DetailMat.Host3);
            float bw = c.Bw;
            for (int side = 0; side < 2; side++)
            {
                int f = c.Front + side, k = c.Rows - 2;
                var q = Side(f, out Vector3 n, out float deep, out float wide, c.Z);
                float span = f < 2 ? wide : wide - 2f * Batten, free = span - 2f * bw;
                var row = c.Face[f][k];
                float fit = free - 0.08f, left = 0f;
                if (c.Chest) { fit = free * 0.5f - free / 6f - bw * 0.5f - 0.03f; left = span * 0.5f - bw - 0.015f; }
                if (c.Make == 4) fit = wide * 0.48f - bw - 0.03f;
                float high = Mathf.Min(0.070f, Mathf.Min((row.High - 0.016f) / 1.85f, fit / DetailWood.StencilWidth(sign))), small = high * 0.55f;
                if (high < 0.02f || e >= high * 0.17f) continue;
                if (!c.Chest) left = high * DetailWood.StencilWidth(sign) * 0.5f;
                var lean = Quaternion.AngleAxis(row.Roll, n) * q;
                float foot = row.Y - high * 0.925f;
                Vector3 At(float y) => n * (deep - Batten - row.Sunk) + Vector3.up * y + lean * new Vector3(left, 0f, 0f);
                DetailWood.Stencil(s, sign, At(foot + high * 0.85f), lean, high);
                if (e < small * 0.17f) DetailWood.Stencil(s, lot, At(foot), lean, small);
            }
            if (e >= 0.00475f) return;
            {
                int f = c.End, k = c.Rows - 2;
                var q = Side(f, out Vector3 n, out float deep, out float wide, c.Z);
                float span = f < 2 ? wide : wide - 2f * Batten;
                var row = c.Face[f][k];
                float high = Mathf.Min(0.064f, row.High - 0.024f), x = Mathf.Min(span * 0.5f - bw - 0.052f, 0.25f);
                if (x < 0.19f && c.Make != 2) return;
                var lean = Quaternion.AngleAxis(row.Roll, n) * q;
                Vector3 m = n * (deep - Batten - row.Sunk + 0.0006f) + Vector3.up * row.Y;
                for (int i = -1; i <= 1; i += 2)
                {
                    float a = x + i * 0.022f;
                    Vector3 P(float dx, float y) => m + lean * new Vector3(a + dx, y * high, 0f);
                    Vector3 face = lean * Vector3.forward;
                    s.Quad(P(-0.005f, -0.5f), P(0.005f, -0.5f), P(0.005f, 0.04f), P(-0.005f, 0.04f), face);
                    s.Tri(P(-0.017f, 0.08f), P(0.017f, 0.08f), P(0f, 0.5f), face);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ shapes of one level

        /// <summary>A flat piece for the level that is written now: outline in x and y of <paramref name="q"/>, its face through
        /// <paramref name="c"/>, the sides go back by <paramref name="depth"/>. <paramref name="cut"/>: chamfer round the face.</summary>
        private static void Poly(DetailSink s, Vector2[] p, float depth, Vector3 c, Quaternion q, float cut = 0f, bool back = false)
        {
            float area = 0f;
            for (int i = 0; i < p.Length; i++) { Vector2 o = p[(i + 1) % p.Length]; area += p[i].x * o.y - o.x * p[i].y; }
            if (area < 0f) { p = (Vector2[])p.Clone(); Array.Reverse(p); }
            var f = cut > 0f ? DetailKit.Inset(p, cut) : p;
            var t = DetailKit.Triangulate(f);
            Vector3 n = q * Vector3.forward;
            int V(Vector2 v, float d, Vector3 nn, Vector2 uv) => s.V(c + q * new Vector3(v.x, v.y, d), nn, uv);
            for (int i = 0; i < t.Count; i += 3)
            {
                s.T(V(f[t[i]], 0f, n, f[t[i]]), V(f[t[i + 1]], 0f, n, f[t[i + 1]]), V(f[t[i + 2]], 0f, n, f[t[i + 2]]));
                if (back) s.T(V(p[t[i]], -depth, -n, p[t[i]]), V(p[t[i + 1]], -depth, -n, p[t[i + 1]]), V(p[t[i + 2]], -depth, -n, p[t[i + 2]]));
            }
            for (int i = 0; i < p.Length; i++)
            {
                int j = (i + 1) % p.Length;
                Vector2 g = p[j] - p[i];
                if (g.sqrMagnitude < 1e-8f) continue;
                Vector2 o2 = new Vector2(g.y, -g.x).normalized;
                Vector3 o = q * new Vector3(o2.x, o2.y, 0f);
                if (cut > 0f) s.Q(V(f[i], 0f, n + o, f[i]), V(f[j], 0f, n + o, f[j]), V(p[j], -cut, n + o, p[j] + o2 * cut), V(p[i], -cut, n + o, p[i] + o2 * cut));
                s.Q(V(p[i], -cut, o, p[i] + o2 * cut), V(p[j], -cut, o, p[j] + o2 * cut), V(p[j], -depth, o, p[j] + o2 * depth), V(p[i], -depth, o, p[i] + o2 * depth));
            }
        }

        /// <summary>A thin plate that lies on a surface: its face, the corners in order, and a rim down to it.</summary>
        private static void Flat(DetailSink s, Vector3[] p, Vector3 n, float thick)
        {
            Vector3 mid = Vector3.zero;
            foreach (var v in p) mid += v / p.Length;
            for (int i = 1; i + 1 < p.Length; i++) s.Tri(p[0], p[i], p[i + 1], n);
            if (thick <= 0f) return;
            Vector3 d = -DetailKit.Dir(n) * thick;
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 a = p[i], b = p[(i + 1) % p.Length], o = Vector3.Cross(b - a, n);
                if (Vector3.Dot(o, (a + b) * 0.5f - mid) < 0f) o = -o;
                s.Quad(a, b, b + d, a + d, DetailKit.Dir(o));
            }
        }

        /// <summary>The same line in <paramref name="parts"/> equal steps, rounded at its corners.</summary>
        private static Vector3[] Even(Vector3[] p, int parts)
        {
            const int sub = 6;
            var fine = new Vector3[(p.Length - 1) * sub + 1];
            for (int i = 0; i + 1 < p.Length; i++)
                for (int k = 0; k < sub; k++)
                {
                    Vector3 a = p[Math.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Math.Min(p.Length - 1, i + 2)];
                    float t = k / (float)sub, t2 = t * t, t3 = t2 * t;
                    fine[i * sub + k] = (b * 2f + (c - a) * t + (a * 2f - b * 5f + c * 4f - d) * t2 + (b * 3f - a - c * 3f + d) * t3) * 0.5f;
                }
            fine[fine.Length - 1] = p[p.Length - 1];
            var len = new float[fine.Length];
            for (int i = 1; i < fine.Length; i++) len[i] = len[i - 1] + (fine[i] - fine[i - 1]).magnitude;
            var o = new Vector3[parts + 1];
            int at = 1;
            for (int i = 0; i <= parts; i++)
            {
                float want = len[fine.Length - 1] * i / parts;
                while (at < fine.Length - 1 && len[at] < want) at++;
                o[i] = Vector3.Lerp(fine[at - 1], fine[at], (want - len[at - 1]) / Mathf.Max(1e-6f, len[at] - len[at - 1]));
            }
            return o;
        }

        /// <summary>Round line for the level that is written now. <paramref name="twist"/> and <paramref name="inner"/>: every second
        /// corner of the ring lies deeper and the ring turns along the way, so it reads as laid rope. <paramref name="tip"/>: radius at the end.</summary>
        private static void Wire(DetailSink s, Vector3[] p, float radius, int sides, bool capA, bool capB, float twist = 0f, float inner = 0f, float tip = 0f)
        {
            int m = p.Length;
            var at = new Vector3[m, sides];
            var mid = new Vector3[m, sides];
            Vector3 x = DetailKit.Across(DetailKit.Dir(p[1] - p[0]));
            var way = new Vector3[m];
            for (int i = 0; i < m; i++)
            {
                Vector3 d = way[i] = DetailKit.Dir(p[Math.Min(m - 1, i + 1)] - p[Math.Max(0, i - 1)]);
                x = DetailKit.Dir(x - d * Vector3.Dot(x, d));
                Vector3 y = Vector3.Cross(d, x);
                float r = tip > 0f && i == m - 1 ? tip : radius;
                for (int k = 0; k < sides; k++)
                {
                    float a = k * Mathf.PI * 2f / sides + i * twist;
                    Vector3 o = x * Mathf.Cos(a) + y * Mathf.Sin(a);
                    at[i, k] = p[i] + o * (inner > 0f && (k & 1) == 1 ? inner : r);
                    mid[i, k] = o;
                }
            }
            Vector3 Normal(int i, int k)
            {
                if (inner <= 0f) return mid[i, k];
                Vector3 n = Vector3.Cross(at[Math.Min(m - 1, i + 1), k] - at[Math.Max(0, i - 1), k], at[i, (k + 1) % sides] - at[i, (k + sides - 1) % sides]);
                if (Vector3.Dot(n, mid[i, k]) < 0f) n = -n;
                return DetailKit.Dir(DetailKit.Dir(n) + mid[i, k]);
            }
            float along = 0f;
            for (int i = 0; i + 1 < m; i++)
            {
                float len = (p[i + 1] - p[i]).magnitude, u = 2f * Mathf.PI * radius / sides;
                for (int k = 0; k < sides; k++)
                {
                    int j = (k + 1) % sides;
                    s.Q(s.V(at[i, k], Normal(i, k), new Vector2(along, k * u)), s.V(at[i, j], Normal(i, j), new Vector2(along, (k + 1) * u)),
                        s.V(at[i + 1, j], Normal(i + 1, j), new Vector2(along + len, (k + 1) * u)), s.V(at[i + 1, k], Normal(i + 1, k), new Vector2(along + len, k * u)));
                }
                along += len;
            }
            for (int end = 0; end < 2; end++)
            {
                if (end == 0 ? !capA : !capB) continue;
                int i = end == 0 ? 0 : m - 1;
                Vector3 n = end == 0 ? -way[i] : way[i];
                for (int k = 1; k + 1 < sides; k++) s.Tri(at[i, 0], at[i, k], at[i, k + 1], n);
            }
        }
    }
}
