using System;
using System.Collections.Generic;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// Goods on pallets (Saltworks shelves): EUR pallets under sewn salt sacks laid in a brick bond, or under cartons that are bulged,
    /// crushed, taped, partly open and strapped. Host space: origin in the middle of the box, x along the shelf.
    /// </summary>
    internal sealed partial class DetailCrates
    {
        // the shelf top under all ten loads, and the pallet on it (EUR: 144 high)
        private const float ShelfTop = -0.389f, Deck = ShelfTop + 0.144f, LoadTop = 0.361f;

        private static int LevelKind(float e) => e < 0.002f ? 0 : e < 0.007f ? 1 : e < 0.015f ? 2 : e < 0.03f ? 3 : 4;

        private static void Load(DetailHost h, DetailSink s)
        {
            Vector3 z = h.Size;
            int count = z.x > 1.62f ? 2 : 1;
            float length = z.x / count - (count > 1 ? 0.030f : 0f);
            var r = new DetailRng(h.Seed, 31);
            var pallets = new PalletSpec[count];
            for (int i = 0; i < count; i++)
                pallets[i] = new PalletSpec
                {
                    At = new Vector3((i - (count - 1) * 0.5f) * z.x / count, ShelfTop, r.Range(-0.006f, 0.006f)),
                    Turn = Quaternion.AngleAxis(r.Bell() * 0.6f, Vector3.up), Length = length, Seed = h.Seed + i * 100
                };
            s.Begin(DetailMat.Host);
            foreach (var p in pallets) Pallet(s, p);
            if (h.Has("Sack")) Sacks(h, s); else Cartons(h, s, pallets);
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ pallet

        private struct PalletSpec { public Vector3 At; public Quaternion Turn; public float Length; public int Seed; }

        private static readonly float[] DeckAt = { -0.3775f, -0.189f, 0f, 0.189f, 0.3775f };

        /// <summary>EUR pallet: five deck boards on three cross boards on nine blocks on three bottom boards.</summary>
        private static void Pallet(DetailSink s, PalletSpec p)
        {
            const float t = 0.022f, block = 0.078f, high = 0.144f;
            float len = p.Length, hl = len * 0.5f;
            var flat = Quaternion.LookRotation(Vector3.up, Vector3.back);
            var across = Quaternion.LookRotation(Vector3.up, Vector3.right);
            // wear: one broken deck corner, one cracked bottom board
            var wear = new DetailRng(p.Seed, 33);
            int broken = wear.Chance(0.3f) ? (wear.Chance(0.5f) ? 0 : 4) : -1, brokenEnd = wear.Chance(0.5f) ? 1 : -1;
            int cracked = wear.Chance(0.3f) ? (wear.Chance(0.5f) ? -1 : 1) : 9;
            float breakX = wear.Range(0.06f, 0.11f), breakY = wear.Range(0.07f, 0.1f), crackAt = (wear.Chance(0.5f) ? 1f : -1f) * len * wear.Range(0.18f, 0.3f);
            var pts = new List<Vector2>(8);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                int k = LevelKind(s.Error(l));
                if (k >= 3)
                {
                    s.Uv(new Vector2(0.8f, 0.6f), Vector2.zero);
                    DetailKit.One(s, l, p.At + Vector3.up * (high * 0.5f), new Vector3(len, high, 0.9f), p.Turn, Faces.Bottom);
                    s.Uv(Vector2.one, Vector2.zero);
                    continue;
                }
                var r = new DetailRng(p.Seed, 35);
                for (int i = 0; i < 5; i++)
                {
                    float dz = r.Range(-0.003f, 0.003f), turn = r.Range(-0.3f, 0.3f), a = r.Range(0f, 0.006f), b = r.Range(0f, 0.006f), dy = r.Range(0f, 0.0015f);
                    float w = 0.0725f;
                    pts.Clear();
                    // the near edge is -y of the board: the outer side of the last board, the far one of the first
                    int outer = i == 0 ? -1 : i == 4 ? 1 : 0;
                    float x0 = -hl + a, x1 = hl - b;
                    if (outer == 0 || k > 0 && !(k == 1 && i == broken)) { pts.Add(new Vector2(x0, -w)); pts.Add(new Vector2(x1, -w)); pts.Add(new Vector2(x1, w)); pts.Add(new Vector2(x0, w)); }
                    else
                    {
                        // the board's own y runs to -z of the pallet
                        int side = -outer;
                        float cl = 0.02f, cr = 0.02f, dl = 0.02f, dr = 0.02f;
                        if (i == broken) { if (brokenEnd < 0) { cl = breakX; dl = breakY; } else { cr = breakX; dr = breakY; } }
                        pts.Add(new Vector2(x0 + cl, w * side)); pts.Add(new Vector2(x1 - cr, w * side)); pts.Add(new Vector2(x1, (w - dr) * side));
                        pts.Add(new Vector2(x1, -w * side)); pts.Add(new Vector2(x0, -w * side)); pts.Add(new Vector2(x0, (w - dl) * side));
                    }
                    Vector3 c = p.At + p.Turn * new Vector3(0f, high - t * 0.5f - dy, DeckAt[i] + dz);
                    Slat(s, pts, t, k == 0 ? 0.003f : 0f, c, p.Turn * Quaternion.AngleAxis(turn, Vector3.up) * flat, true, true);
                }
                for (int i = -1; i <= 1; i++)
                {
                    float x = i * (hl - 0.0725f);
                    if (k < 2) DetailWood.Clean(s, p.Seed + 10 + i, -0.45f - t, 0.45f + t, -0.0725f - t, 0.0725f + t);
                    if (k < 2) DetailWood.Plank(s, l, p.At + p.Turn * new Vector3(x, high - t * 1.5f, 0f), p.Turn * across, new Vector3(0.9f, 0.145f, t), p.Seed + 10 + i, 0f, 0f, k == 0 ? Faces.None : Faces.Back);
                    for (int j = -1; j <= 1; j++)
                    {
                        float wide = j == 0 ? 0.145f : 0.1f, turn = r.Range(-1.5f, 1.5f), b = k == 0 ? 0.006f : 0f, tall = block + (k < 2 ? 0f : t);
                        var q = p.Turn * Quaternion.AngleAxis(j == 0 ? 0f : turn, Vector3.up);
                        float hx = 0.0725f, hz = wide * 0.5f;
                        pts.Clear();
                        if (b > 0f)
                        {
                            pts.Add(new Vector2(-hx + b, -hz)); pts.Add(new Vector2(hx - b, -hz)); pts.Add(new Vector2(hx, -hz + b)); pts.Add(new Vector2(hx, hz - b));
                            pts.Add(new Vector2(hx - b, hz)); pts.Add(new Vector2(-hx + b, hz)); pts.Add(new Vector2(-hx, hz - b)); pts.Add(new Vector2(-hx, -hz + b));
                        }
                        else { pts.Add(new Vector2(-hx, -hz)); pts.Add(new Vector2(hx, -hz)); pts.Add(new Vector2(hx, hz)); pts.Add(new Vector2(-hx, hz)); }
                        Slat(s, pts, tall, 0f, p.At + p.Turn * new Vector3(x, t + tall * 0.5f, j * 0.4f), q * flat, k == 0, k < 2);
                    }
                }
                for (int j = -1; j <= 1; j++)
                {
                    float w = j == 0 ? 0.0725f : 0.05f, cut = k == 0 && j != 0 ? 0.01f : 0f;
                    Vector3 c = p.At + p.Turn * new Vector3(0f, t * 0.5f, j * 0.4f);
                    if (j == cracked && k < 2)
                    {
                        // broken through between two blocks: ragged ends, one piece knocked aside
                        pts.Clear(); pts.Add(new Vector2(-hl, -w)); pts.Add(new Vector2(crackAt - 0.025f, -w)); pts.Add(new Vector2(crackAt + 0.012f, w)); pts.Add(new Vector2(-hl, w));
                        Slat(s, pts, t, cut, c, p.Turn * flat, true, true);
                        float from = crackAt + 0.004f;
                        pts.Clear(); pts.Add(new Vector2(from - crackAt, -w)); pts.Add(new Vector2(hl - crackAt - 0.008f, -w)); pts.Add(new Vector2(hl - crackAt - 0.008f, w)); pts.Add(new Vector2(from - crackAt + 0.03f, w));
                        Slat(s, pts, t - 0.004f, cut, c + p.Turn * new Vector3(crackAt, -0.002f, j * 0.004f), p.Turn * Quaternion.AngleAxis(j * 0.7f, Vector3.up) * flat, true, true);
                        continue;
                    }
                    pts.Clear(); pts.Add(new Vector2(-hl, -w)); pts.Add(new Vector2(hl, -w)); pts.Add(new Vector2(hl, w)); pts.Add(new Vector2(-hl, w));
                    Slat(s, pts, t, cut, c, p.Turn * flat, true, true);
                }
            }
            s.Uv(Vector2.one, Vector2.zero);
        }

        /// <summary>Convex outline in x and y of <paramref name="q"/>, thick along its z, with a chamfer round the +z face.</summary>
        private static void Slat(DetailSink s, List<Vector2> p, float thick, float cut, Vector3 c, Quaternion q, bool under, bool caps)
        {
            float h = thick * 0.5f;
            int n = p.Count;
            Vector2 mid = default;
            foreach (var v in p) mid += v;
            mid /= n;
            Vector3 W(Vector2 v, float z) => c + q * new Vector3(v.x, v.y, z);
            Vector2 In(Vector2 v) => cut > 0f ? new Vector2(v.x - Mathf.Sign(v.x - mid.x) * cut, v.y - Mathf.Sign(v.y - mid.y) * cut) : v;
            Vector3 up = q * Vector3.forward;
            // one clean plank of the picture over the whole piece: no painted joint or nail on a pallet
            Vector2 lo = p[0], hi = p[0];
            foreach (var v in p) { lo = new Vector2(Mathf.Min(lo.x, v.x), Mathf.Min(lo.y, v.y)); hi = new Vector2(Mathf.Max(hi.x, v.x), Mathf.Max(hi.y, v.y)); }
            DetailWood.Clean(s, Mathf.RoundToInt((c.x * 31f + c.y * 57f + c.z * 113f) * 100f), lo.x, hi.x + (hi.y - lo.y), lo.y - h, hi.y + h);
            for (int i = 0; i < n; i++)
            {
                Vector2 a = p[i], b = p[(i + 1) % n], g = b - a;
                if (g.sqrMagnitude < 1e-8f) continue;
                Vector2 o = new Vector2(g.y, -g.x);
                if (Vector2.Dot(o, a - mid) < 0f) o = -o;
                Vector3 side = q * new Vector3(o.x, o.y, 0f).normalized;
                float run = g.magnitude, end = Mathf.Abs(g.x) > Mathf.Abs(g.y) ? b.x : a.x + run;
                void Face(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 normal, float v0, float v1) =>
                    s.Q(s.V(p0, normal, new Vector2(a.x, v0)), s.V(p1, normal, new Vector2(end, v0)), s.V(p2, normal, new Vector2(end, v1)), s.V(p3, normal, new Vector2(a.x, v1)));
                Face(W(a, -h), W(b, -h), W(b, h - cut), W(a, h - cut), side, -h + a.y, h - cut + a.y);
                if (cut > 0f) Face(W(a, h - cut), W(b, h - cut), W(In(b), h), W(In(a), h), (side + up).normalized, h - cut + a.y, h + a.y);
            }
            if (!caps) return;
            for (int i = 1; i + 1 < n; i++)
            {
                s.T(V(In(p[0]), h, up), V(In(p[i]), h, up), V(In(p[i + 1]), h, up));
                if (under) s.T(V(p[0], -h, -up), V(p[i], -h, -up), V(p[i + 1], -h, -up));
            }
            int V(Vector2 v, float z, Vector3 normal) => s.V(W(v, z), normal, v);
        }

        // ------------------------------------------------------------------------------------------------ sacks

        private struct Sack
        {
            public Vector3 At; public Quaternion Turn;
            public float Length, Width, High, Slump, Dent; public int Outer, Layer;
        }

        private static List<Sack> Stack(DetailHost h)
        {
            Vector3 z = h.Size;
            const float pitch = 0.148f, tall = 0.165f;
            var r = new DetailRng(h.Seed, 4);
            var list = new List<Sack>(32);
            bool askew = false;
            for (int iy = 0; iy < 4; iy++)
            {
                float y = Deck + iy * pitch;
                // x, z, length, width, turned
                var cells = new List<(float x, float z, float len, float wide, bool turned)>(12);
                if ((iy & 1) == 0)
                {
                    int nl = Mathf.Max(1, Mathf.RoundToInt(z.x / 0.62f));
                    float len = z.x / nl;
                    for (int a = 0; a < nl; a++)
                        for (int w = -1; w <= 1; w += 2) cells.Add((-z.x * 0.5f + len * (a + 0.5f), w * 0.221f, len, 0.43f, false));
                }
                else
                {
                    for (int e = -1; e <= 1; e += 2)
                        for (int w = -1; w <= 1; w += 2) cells.Add((e * (z.x * 0.5f - 0.2f), w * 0.225f, 0.45f, 0.385f, true));
                    float middle = z.x - 0.8f;
                    int nl = Mathf.Max(1, Mathf.RoundToInt(middle / 0.62f));
                    float len = middle / nl;
                    for (int a = 0; a < nl; a++)
                        for (int w = -1; w <= 1; w += 2) cells.Add((-middle * 0.5f + len * (a + 0.5f), w * 0.221f, len, 0.43f, false));
                }
                foreach (var cell in cells)
                {
                    float yaw = r.Bell() * 4f, dx = r.Bell() * 0.012f, dz = r.Bell() * 0.012f, size = r.Range(0.97f, 1.03f), roll = r.Bell() * 3f;
                    float slump = r.Range(-0.1f, 0.1f), dent = r.Chance(0.5f) ? 0.3f : -0.3f;
                    bool flip = r.Chance(0.5f), missing = r.Chance(0.12f), worn = r.Chance(1f / 14f), lean = r.Chance(0.25f);
                    float leanBy = r.Range(8f, 15f) * (r.Chance(0.5f) ? 1f : -1f);
                    bool endX = Mathf.Abs(cell.x) + (cell.turned ? cell.wide : cell.len) * 0.5f > z.x * 0.5f - 0.02f;
                    // a hole at the corner of the small load would open a long face
                    if (iy == 3 && missing && !(z.x < 1.5f)) continue;
                    if (iy == 3 && !askew && lean && !endX) { yaw = leanBy; askew = true; }
                    float length = cell.len * Mathf.Min(1f, size) - 0.028f, wide = cell.wide * Mathf.Min(1.01f, size), high = tall * size;
                    var turn = Quaternion.AngleAxis((cell.turned ? 90f : 0f) + (flip ? 180f : 0f) + yaw, Vector3.up) * Quaternion.AngleAxis(roll, Vector3.right);
                    Vector3 outward = cell.turned ? new Vector3(Mathf.Sign(cell.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(cell.z));
                    int outer = !cell.turned || endX ? (Vector3.Dot(turn * Vector3.forward, outward) > 0f ? 1 : -1) : 0;
                    if (worn && outer != 0) { high *= 0.8f; wide *= 1.03f; slump *= 1.4f; }
                    // the box of the load holds them, the sewn end with its flat lip too
                    Vector3 along = turn * Vector3.right, over = turn * Vector3.forward;
                    float hl = length * 0.5f + 0.028f, hw = wide * 0.5f + 0.012f;
                    float ex = Mathf.Abs(along.x) * hl + Mathf.Abs(over.x) * hw, ez = Mathf.Abs(along.z) * hl + Mathf.Abs(over.z) * hw;
                    float x = Mathf.Clamp(cell.x + dx, -z.x * 0.5f + ex - 0.012f, z.x * 0.5f - ex + 0.012f), at = ez > 0.458f ? 0f : Mathf.Clamp(cell.z + dz, -0.458f + ez, 0.458f - ez);
                    list.Add(new Sack { At = new Vector3(x, y, at), Turn = turn, Length = length, Width = wide, High = high, Slump = slump, Dent = dent, Outer = outer, Layer = iy });
                }
            }
            return list;
        }

        // stations along the sack: width and height of the section, mirrored about the middle
        private static readonly float[] AlongU = { -1f, -0.93f, -0.72f, 0f, 0.72f, 0.93f, 1f };
        private static readonly float[] AlongW = { 0.75f, 0.93f, 1f, 0.99f, 1f, 0.93f, 0.75f };
        private static readonly float[] AlongH = { 0f, 0.78f, 0.95f, 1f, 0.95f, 0.78f, 0f };
        private static readonly int[] Stations = { 0, 1, 2, 3, 4, 5, 6 }, FewStations = { 0, 2, 3, 4, 6 };
        // section from the front foot over the top to the back foot
        private static readonly Vector2[] Ring =
        {
            new Vector2(0.82f, 0f), new Vector2(1f, 0.22f), new Vector2(0.96f, 0.62f), new Vector2(0.64f, 0.92f), new Vector2(0f, 1f),
            new Vector2(-0.64f, 0.92f), new Vector2(-0.96f, 0.62f), new Vector2(-1f, 0.22f), new Vector2(-0.82f, 0f)
        };
        private static readonly Vector2[] FewRing =
        {
            new Vector2(0.82f, 0f), new Vector2(1f, 0.32f), new Vector2(0.74f, 0.9f), new Vector2(0f, 1f), new Vector2(-0.74f, 0.9f), new Vector2(-1f, 0.32f), new Vector2(-0.82f, 0f)
        };

        private static void Sacks(DetailHost h, DetailSink s)
        {
            var list = Stack(h);
            s.Mat(DetailMat.Host2);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                int k = LevelKind(s.Error(l));
                if (k == 4)
                {
                    DetailKit.One(s, l, new Vector3(0f, (Deck + 0.34f) * 0.5f, 0f), new Vector3(h.Size.x - 0.05f, 0.34f - Deck, 0.85f), Quaternion.identity, Faces.Bottom);
                    continue;
                }
                foreach (var a in list)
                {
                    if (k == 3)
                    {
                        float high = a.High * 0.9f;
                        DetailKit.One(s, l, a.At + Vector3.up * (high * 0.5f), new Vector3(a.Length, high, a.Width * 0.92f), a.Turn, Faces.Bottom | (a.Layer < 2 ? Faces.Top : Faces.None));
                    }
                    else if (k == 2) FarSack(s, a);
                    else NearSack(s, a, k == 0);
                }
            }
        }

        private static void NearSack(DetailSink s, Sack a, bool near)
        {
            var use = near ? Stations : FewStations;
            var ring = near ? Ring : FewRing;
            int ni = use.Length, nj = ring.Length;
            float half = a.Length * 0.5f, side = a.Width * 0.5f, high = a.High, mid = high * 0.2f, top = LoadTop - a.At.y - 0.001f;
            var p = new Vector3[ni, nj];
            for (int i = 0; i < ni; i++)
            {
                int u = use[i];
                float at = u == 3 ? a.Dent : AlongU[u], wf = AlongW[u], hf = AlongH[u], full = high * (1f + a.Slump * at), sag = 1f - at * at;
                for (int j = 0; j < nj; j++)
                {
                    // the end is a flat lip: its points run straight across
                    float across = hf > 0f ? ring[j].x : Mathf.Clamp((1f - 2f * j / (nj - 1f)) * 1.34f, -1f, 1f);
                    float y = mid * (1f - hf) + ring[j].y * full * hf, z = across * side * wf, x = at * half;
                    int mine = z > 0.001f ? 1 : z < -0.001f ? -1 : 0;
                    if (u == 3 && ring[j].y > 0.9f) y -= high * (ring[j].x == 0f ? 0.12f : 0.05f);
                    // the outer side bulges low down and hangs over what carries it
                    if (a.Outer != 0 && mine == a.Outer && ring[j].y > 0.05f && ring[j].y < 0.95f)
                    {
                        z += mine * (ring[j].y < 0.4f ? 0.007f : 0.002f) * hf + mine * 0.005f * sag;
                        y -= 0.01f * sag * hf;
                    }
                    // creases of the filled cloth, seeded by the sack
                    if (near && hf > 0.3f && j > 0 && j < nj - 1)
                    {
                        float c0 = Mathf.Sin(a.Dent * 40f + a.Slump * 300f + u * 2.3f + j * 1.9f), c1 = Mathf.Sin(a.Length * 700f + u * 3.7f + j * 4.3f);
                        y += c0 * 0.0055f; z += c1 * 0.004f; x += c0 * c1 * 0.012f;
                    }
                    p[i, j] = new Vector3(x, Mathf.Min(y, top), z);
                }
            }
            Vector3 W(Vector3 v) => a.At + a.Turn * v;
            var arc = new float[nj];
            for (int j = 1; j < nj; j++) arc[j] = arc[j - 1] + new Vector2((ring[j].x - ring[j - 1].x) * side, (ring[j].y - ring[j - 1].y) * high).magnitude;
            // smooth over the faces round each corner
            var normals = new Vector3[ni, nj];
            for (int i = 0; i + 1 < ni; i++)
                for (int j = 0; j + 1 < nj; j++)
                {
                    Vector3 n = Vector3.Cross(p[i + 1, j + 1] - p[i, j], p[i, j + 1] - p[i + 1, j]);
                    normals[i, j] += n; normals[i + 1, j] += n; normals[i, j + 1] += n; normals[i + 1, j + 1] += n;
                }
            var v0 = new int[ni, nj];
            for (int i = 0; i < ni; i++)
                for (int j = 0; j < nj; j++) v0[i, j] = s.V(W(p[i, j]), a.Turn * normals[i, j], new Vector2(p[i, j].x, arc[j]));
            for (int i = 0; i + 1 < ni; i++)
            {
                for (int j = 0; j + 1 < nj; j++)
                {
                    if (i > 0 && i < ni - 2) { s.Q(v0[i, j], v0[i + 1, j], v0[i + 1, j + 1], v0[i, j + 1]); continue; }
                    // the ends are round as the rest; where the lip closes two corners meet, so a triangle may be empty
                    Full(i, j, i + 1, j, i + 1, j + 1); Full(i, j, i + 1, j + 1, i, j + 1);
                }
                // under the lifted ends
                if (AlongH[use[i]] < 0.97f || AlongH[use[i + 1]] < 0.97f) Q(p[i, 0], p[i + 1, 0], p[i + 1, nj - 1], p[i, nj - 1], Vector3.down);
            }
            void Full(int ai, int aj, int bi, int bj, int ci, int cj)
            {
                // smooth where the three corners agree with the face, its own side where the lip folds back
                Vector3 x = p[ai, aj], n = Vector3.Cross(p[bi, bj] - x, p[ci, cj] - x);
                if (n.sqrMagnitude <= 1e-14f) return;
                n = n.normalized;
                if (Agrees(ai, aj) && Agrees(bi, bj) && Agrees(ci, cj)) s.T(v0[ai, aj], v0[bi, bj], v0[ci, cj]);
                else s.T(Corner(ai, aj), Corner(bi, bj), Corner(ci, cj));
                bool Agrees(int i2, int j2) => Vector3.Dot(normals[i2, j2].normalized, n) > 0.2f;
                int Corner(int i2, int j2) => s.V(W(p[i2, j2]), a.Turn * n, new Vector2(p[i2, j2].x, arc[j2]));
            }
            float root = side * AlongW[6], tip = side * 0.72f, lip = 0.012f, ty = mid - 0.004f;
            Vector3 r0 = new Vector3(half, mid, root), r1 = new Vector3(half, mid, -root), t0 = new Vector3(half + lip, ty + 0.003f, tip), t1 = new Vector3(half + lip, ty + 0.003f, -tip);
            Q(r0, t0, t1, r1, Vector3.up);
            if (!near) { Q(r0, t0, t1, r1, Vector3.down); return; }
            Vector3 low = new Vector3(0f, -0.006f, 0f);
            Q(r0, t0 + low, t1 + low, r1, Vector3.down);
            Q(t0, t0 + low, t1 + low, t1, Vector3.right);
            T(r0, t0, t0 + low, Vector3.forward); T(r1, t1, t1 + low, Vector3.back);
            // the crepe tape that the end is sewn through
            Vector3 lift = new Vector3(0f, 0.0022f, 0f);
            Vector3 On(float f, float z) => new Vector3(half + lip * f, Mathf.Lerp(mid, ty + 0.003f, f), z);
            float z0 = Mathf.Lerp(root, tip, 0.2f), z1 = Mathf.Lerp(root, tip, 0.85f);
            // a low ridge, closed on all sides
            Vector3 ra = On(0.55f, z0) + lift, rb = On(0.55f, -z0) + lift;
            Q(On(0.15f, z0), ra, rb, On(0.15f, -z0), new Vector3(-0.4f, 1f, 0f));
            Q(ra, On(0.95f, z1), On(0.95f, -z1), rb, new Vector3(0.4f, 1f, 0f));
            T(On(0.15f, z0), ra, On(0.95f, z1), Vector3.forward); T(On(0.15f, -z0), rb, On(0.95f, -z1), Vector3.back);
            void Q(Vector3 b, Vector3 c, Vector3 d, Vector3 e, Vector3 hint) => FlatQuad(s, W(b), W(c), W(d), W(e), a.Turn * hint);
            void T(Vector3 b, Vector3 c, Vector3 d, Vector3 hint)
            {
                Vector3 n = Vector3.Cross(c - b, d - b);
                if (Vector3.Dot(n, hint) < 0f) n = -n;
                s.Tri(W(b), W(c), W(d), a.Turn * n.normalized);
            }
        }

        private static void FarSack(DetailSink s, Sack a)
        {
            float half = a.Length * 0.5f, side = a.Width * 0.5f, high = a.High, top = LoadTop - a.At.y - 0.001f;
            Vector2[] ring = { new Vector2(0.82f, 0f), new Vector2(1f, 0.4f), new Vector2(0f, 1f), new Vector2(-1f, 0.4f), new Vector2(-0.82f, 0f) };
            Vector3 W(float x, float y, float z) => a.At + a.Turn * new Vector3(x, Mathf.Min(y, top), z);
            var v = new int[3, 5];
            for (int i = -1; i <= 1; i++)
                for (int j = 0; j < 5; j++)
                {
                    float wf = i == 0 ? 1f : 0.9f, hf = i == 0 ? 1f : 0.55f;
                    var n = new Vector3(i * 0.5f, ring[j].y - 0.4f, ring[j].x);
                    v[i + 1, j] = s.V(W(i * half, ring[j].y * high * hf, ring[j].x * side * wf), a.Turn * n, new Vector2(i * half, ring[j].x * side + ring[j].y * high));
                }
            // seen from below on the upper shelf
            for (int i = 0; i < 2; i++) FlatQuad(s, W(i == 0 ? -half : 0f, 0f, ring[0].x * side * (i == 0 ? 0.9f : 1f)), W(i == 0 ? 0f : half, 0f, ring[0].x * side * (i == 0 ? 1f : 0.9f)),
                W(i == 0 ? 0f : half, 0f, ring[4].x * side * (i == 0 ? 1f : 0.9f)), W(i == 0 ? -half : 0f, 0f, ring[4].x * side * (i == 0 ? 0.9f : 1f)), a.Turn * Vector3.down);
            for (int i = 0; i < 2; i++)
                for (int j = 0; j < 4; j++) s.Q(v[i, j], v[i + 1, j], v[i + 1, j + 1], v[i, j + 1]);
            for (int i = -1; i <= 1; i += 2)
                for (int j = 1; j < 4; j++)
                    s.Tri(W(i * half, 0f, ring[0].x * side * 0.9f), W(i * half, ring[j].y * high * 0.55f, ring[j].x * side * 0.9f), W(i * half, ring[j + 1].y * high * 0.55f, ring[j + 1].x * side * 0.9f), a.Turn * new Vector3(i, 0f, 0f));
        }

        /// <summary>Four corners round the outline, flat, turned towards <paramref name="hint"/>.</summary>
        private static void FlatQuad(DetailSink s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 hint)
        {
            Vector3 n = Vector3.Cross(c - a, d - b);
            if (n.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(n, hint) < 0f) n = -n;
            s.Quad(a, b, c, d, n.normalized);
        }

        // ------------------------------------------------------------------------------------------------ cartons

        // the four upright faces in turn; face k lies between corner k - 1 and corner k
        private static readonly Vector3[] Out = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };

        private sealed class Carton
        {
            public Vector3 At; public Quaternion Turn; public float Hx, Hy, Hz;
            public int Pallet, Seed, Outer, Crushed = -1; public bool Upper, Open, Gone, Bare, AlongX;
            public float Crush, Edge; public readonly float[] Bulge = new float[4];
            public readonly bool[] Board = new bool[4];
            public float Half(int k) => (k & 1) == 0 ? Hz : Hx;         // to face k
            public float Span(int k) => (k & 1) == 0 ? Hx : Hz;         // half width of face k
            public Vector3 World(Vector3 p) => At + Turn * p;
            /// <summary>Corner k (between faces k and k + 1), foot or head, in the space of the carton.</summary>
            public Vector3 Corner(int k, bool head)
            {
                Vector3 d = Out[k] + Out[(k + 1) % 4];
                var p = new Vector3(d.x * Hx, head ? Hy : -Hy, d.z * Hz);
                if (head && k == Crushed) p -= new Vector3(d.x * 0.008f, Crush, d.z * 0.008f);
                if (!head && !Upper) p += new Vector3(d.x * 0.003f, 0f, d.z * 0.003f);
                return p;
            }
            /// <summary>Point on face k: u along the face, v up, both -1..1, lifted by <paramref name="off"/>.</summary>
            public Vector3 Face(int k, float u, float v, float off = 0f, float inset = 0f, float drop = 0f)
            {
                int a = (k + 3) % 4;
                Vector3 t = Out[(k + 1) % 4];
                Vector3 c0 = Corner(a, false) + t * inset, c1 = Corner(k, false) - t * inset, c2 = Corner(k, true) - t * inset - Vector3.up * drop, c3 = Corner(a, true) + t * inset - Vector3.up * drop;
                float fu = u * 0.5f + 0.5f, fv = v * 0.5f + 0.5f;
                return Vector3.Lerp(Vector3.Lerp(c0, c1, fu), Vector3.Lerp(c3, c2, fu), fv) + Out[k] * (off + Bulge[k] * (1f - Mathf.Abs(u)) * (1f - Mathf.Abs(v)));
            }
        }

        private static List<Carton> Lay(DetailHost h, PalletSpec[] pallets)
        {
            const float tier = 0.2995f;
            var r = new DetailRng(h.Seed, 3);
            var list = new List<Carton>(16);
            for (int n = 0; n < pallets.Length; n++)
            {
                var pal = pallets[n];
                int nx = Mathf.Max(2, Mathf.RoundToInt(pal.Length / 0.48f));
                float cx = pal.Length / nx;
                int bare = r.Int(0, 4);                              // the corner without its board
                for (int iy = 0; iy < 2; iy++)
                    for (int ix = 0; ix < nx; ix++)
                        for (int iz = 0; iz < 2; iz++)
                        {
                            var c = new Carton { Pallet = n, Upper = iy == 1 };
                            float yaw = r.Bell() * 2f, dx = r.Range(0.012f, 0.035f), dy = r.Range(0.001f, 0.007f), dz = r.Range(0.012f, 0.035f);
                            c.Gone = r.Chance(0.2f) && c.Upper; c.Open = r.Chance(0.22f) && c.Upper;
                            c.Seed = r.Int(0, 99999);
                            float high = tier - dy - (c.Open ? 0.062f : 0f);
                            c.Hx = (cx - dx) * 0.5f; c.Hy = high * 0.5f; c.Hz = (0.45f - dz) * 0.5f;
                            var local = new Vector3(-pal.Length * 0.5f + cx * (ix + 0.5f), 0f, (iz - 0.5f) * 0.45f);
                            var at = pal.At + pal.Turn * local;
                            c.At = new Vector3(at.x, Deck + iy * tier + c.Hy, at.z);
                            c.Turn = pal.Turn * Quaternion.AngleAxis(yaw, Vector3.up);
                            c.Outer = 1 << (iz == 0 ? 2 : 0);
                            // the sides between two pallets are deep in the gap
                            if (ix == 0 && (pallets.Length == 1 || n == 0)) c.Outer |= 1 << 3;
                            if (ix == nx - 1 && (pallets.Length == 1 || n == 1)) c.Outer |= 1 << 1;
                            var d = new DetailRng(c.Seed, 6);
                            // an open one has its inner walls behind the board: no dent in it
                            for (int k = 0; k < 4; k++) c.Bulge[k] = d.Chance(1f / 6f) && !c.Open ? -0.01f : (c.Upper ? 0.005f : 0.008f) * d.Range(0.7f, 1.15f);
                            c.Crush = d.Range(0.012f, 0.022f);
                            c.Crushed = c.Upper && !c.Open && d.Chance(1f / 3f) ? d.Int(0, 4) : -1;
                            c.AlongX = Mathf.Abs(c.Hx - c.Hz) < 0.03f ? d.Chance(0.5f) : c.Hx > c.Hz;
                            c.Edge = 0.003f + d.Range(0f, 0.002f);
                            bool end = ix == 0 || ix == nx - 1;
                            if (c.Upper && end && !c.Gone && !c.Open)
                            {
                                int sx = ix == 0 ? -1 : 1, sz = iz == 0 ? -1 : 1;
                                int k = sz > 0 ? (sx > 0 ? 0 : 3) : (sx > 0 ? 1 : 2);
                                if (k != bare) { c.Board[k] = true; if (c.Crushed == k) c.Crushed = -1; }
                            }
                            list.Add(c);
                        }
            }
            // a lower carton shows its top where the one over it is missing or open
            foreach (var c in list)
            {
                if (c.Upper) continue;
                c.Bare = true;
                foreach (var o in list)
                    if (o.Upper && !o.Gone && o.Pallet == c.Pallet && Mathf.Abs(o.At.x - c.At.x) < 0.1f && Mathf.Abs(o.At.z - c.At.z) < 0.1f) c.Bare = false;
            }
            return list;
        }

        private static void Cartons(DetailHost h, DetailSink s, PalletSpec[] pallets)
        {
            var list = Lay(h, pallets);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                int k = LevelKind(s.Error(l));
                s.Mat(DetailMat.Host2);
                if (k == 4)
                    foreach (var p in pallets)
                        DetailKit.One(s, l, new Vector3(p.At.x, Deck + 0.148f, p.At.z), new Vector3(p.Length - 0.03f, 0.296f, 0.87f), p.Turn, Faces.Bottom);
                foreach (var c in list)
                {
                    if (c.Gone) continue;
                    s.Mat(DetailMat.Host2);
                    if (k >= 2)
                    {
                        if (k == 4 && !c.Upper) continue;
                        DetailKit.One(s, l, c.At, new Vector3(c.Hx * 2f, c.Hy * 2f, c.Hz * 2f), c.Turn, Faces.Bottom | (k > 2 && !c.Upper && !c.Bare ? Faces.Top : Faces.None));
                        if (k > 2) continue;
                        if (c.Open) Flaps(s, l, c, true);
                        else
                        {
                            s.Mat(DetailMat.Host3);
                            float a = c.AlongX ? c.Hx : c.Hz;
                            Vector3 x = c.AlongX ? Vector3.right : Vector3.forward, z = c.AlongX ? Vector3.forward : Vector3.right, up = Vector3.up * (c.Hy + 0.001f);
                            if (c.Upper || c.Bare) FlatQuad(s, c.World(up - x * a - z * 0.024f), c.World(up + x * a - z * 0.024f), c.World(up + x * a + z * 0.024f), c.World(up - x * a + z * 0.024f), Vector3.up);
                        }
                        continue;
                    }
                    Body(s, c, k == 0);
                    if (c.Open) { Inside(s, c, k == 0 ? 0.004f : 0f); Flaps(s, l, c, false); }
                    else
                    {
                        Lid(s, c, k == 0);
                        Tape(s, c, k == 0);
                    }
                    if (c.Board[0] || c.Board[1] || c.Board[2] || c.Board[3]) { s.Mat(DetailMat.Host2); CornerBoard(s, c, k == 0); }
                }
                if (k < 2) { s.Mat(DetailMat.Host3); foreach (var p in pallets) Straps(s, list, pallets, p, Array.IndexOf(pallets, p)); }
            }
        }

        /// <summary>The four upright faces with their bulge or dent, rounded edges and the glued lap.</summary>
        private static void Body(DetailSink s, Carton c, bool near)
        {
            float bev = near ? 0.004f : 0f, drop = c.Open ? 0f : bev;
            for (int k = 0; k < 4; k++)
            {
                Vector3 n = Out[k], t = Out[(k + 1) % 4];
                float span = c.Span(k);
                if ((c.Outer & (1 << k)) == 0)
                {
                    // towards the next carton: flat
                    FlatQuad(s, c.World(c.Face(k, -1f, -1f, 0f, bev)), c.World(c.Face(k, 1f, -1f, 0f, bev)), c.World(c.Face(k, 1f, 1f, 0f, bev, drop)), c.World(c.Face(k, -1f, 1f, 0f, bev, drop)), c.Turn * n);
                }
                else
                {
                    var g = new int[9];
                    float tilt = c.Bulge[k] * 2.2f;
                    for (int i = -1; i <= 1; i++)
                        for (int j = -1; j <= 1; j++)
                        {
                            Vector3 p = c.Face(k, i, j, 0f, bev, drop);
                            Vector3 normal = (n + t * (i * tilt / span) + Vector3.up * (j * tilt / c.Hy)).normalized;
                            g[(i + 1) + (j + 1) * 3] = s.V(c.World(p), c.Turn * normal, new Vector2(i * span, p.y + c.Hy));
                        }
                    for (int i = 0; i < 2; i++)
                        for (int j = 0; j < 2; j++)
                        {
                            int o = i + j * 3;
                            s.Q(g[o], g[o + 1], g[o + 4], g[o + 3]);
                        }
                }
                if (bev <= 0f) continue;
                int m = (k + 1) % 4;
                int V(int face, float u, float v) { Vector3 p = c.Face(face, u, v, 0f, bev, drop); return s.V(c.World(p), c.Turn * Out[face], new Vector2(u * span, p.y + c.Hy)); }
                s.Q(V(k, 1f, -1f), V(m, -1f, -1f), V(m, -1f, 1f), V(k, 1f, 1f));
                if (c.Open) continue;
                Vector3 a = Top(c, (k + 3) % 4, bev), b = Top(c, k, bev);
                int ia = s.V(c.World(a), c.Turn * Vector3.up, new Vector2(-span, c.Hy * 2f)), ib = s.V(c.World(b), c.Turn * Vector3.up, new Vector2(span, c.Hy * 2f));
                s.Q(V(k, -1f, 1f), V(k, 1f, 1f), ib, ia);
                s.T(V(k, 1f, 1f), V(m, -1f, 1f), ib);
            }
            if (!near) return;
            // the glued lap down one corner
            var r = new DetailRng(c.Seed, 8);
            int face = -1;
            for (int i = 0; i < 4 && face < 0; i++) { int f = (i + r.Int(0, 4)) % 4; if ((c.Outer & (1 << f)) != 0) face = f; }
            if (face < 0) return;
            float w = 1f - 0.07f / (c.Span(face) * 2f), last = 1f - 0.008f / (c.Span(face) * 2f);
            for (int j = -1; j <= 0; j++)
            {
                Vector3 a = c.Face(face, w, j, 0.002f, 0.004f, drop), b = c.Face(face, last, j, 0.002f, 0.004f, drop), d = c.Face(face, last, j + 1, 0.002f, 0.004f, drop), e = c.Face(face, w, j + 1, 0.002f, 0.004f, drop);
                Vector3 a0 = c.Face(face, w, j, 0f, 0.004f, drop), e0 = c.Face(face, w, j + 1, 0f, 0.004f, drop);
                FlatQuad(s, c.World(a), c.World(b), c.World(d), c.World(e), c.Turn * Out[face]);
                FlatQuad(s, c.World(a0), c.World(a), c.World(e), c.World(e0), c.Turn * -Out[(face + 1) % 4]);
            }
        }

        private static Vector3 Top(Carton c, int k, float bev)
        {
            Vector3 d = Out[k] + Out[(k + 1) % 4];
            return c.Corner(k, true) - new Vector3(d.x * bev, 0f, d.z * bev);
        }

        /// <summary>Closed top: two flaps that meet in a slot, their edges standing up a little.</summary>
        private static void Lid(DetailSink s, Carton c, bool near)
        {
            float bev = near ? 0.004f : 0f;
            Vector3 t0 = Top(c, 0, bev), t1 = Top(c, 1, bev), t2 = Top(c, 2, bev), t3 = Top(c, 3, bev), up = c.Turn * Vector3.up;
            if (!c.Upper && !c.Bare) { FlatQuad(s, c.World(t0), c.World(t1), c.World(t2), c.World(t3), up); return; }
            // a along the slot, b across it
            Vector3 a = c.AlongX ? Vector3.right : Vector3.forward, b = c.AlongX ? Vector3.forward : Vector3.right;
            float ha = (c.AlongX ? c.Hx : c.Hz) - bev, gap = 0.0018f;
            var corners = new[] { t0, t1, t2, t3 };
            Vector3 Pick(int sa, int sb)
            {
                Vector3 best = corners[0];
                foreach (var t in corners) if (Vector3.Dot(t, a) * sa > 0f && Vector3.Dot(t, b) * sb > 0f) best = t;
                return best;
            }
            float Lift(int sb) => near ? (sb > 0 ? c.Edge + 0.0025f : c.Edge * 0.6f) : (sb > 0 ? 0.004f : 0f);
            for (int sb = -1; sb <= 1; sb += 2)
            {
                float lift = Lift(sb);
                Vector3 low0 = -a * ha + b * (sb * gap) + Vector3.up * c.Hy, low1 = a * ha + b * (sb * gap) + Vector3.up * c.Hy;
                Vector3 in0 = low0 + Vector3.up * lift, in1 = low1 + Vector3.up * lift, out0 = Pick(-1, sb), out1 = Pick(1, sb);
                FlatQuad(s, c.World(out0), c.World(out1), c.World(in1), c.World(in0), up);
                FlatQuad(s, c.World(low0), c.World(low1), c.World(in1), c.World(in0), c.Turn * (b * -sb));
            }
            Vector3 m = Vector3.up * c.Hy;
            FlatQuad(s, c.World(m - a * ha - b * gap), c.World(m + a * ha - b * gap), c.World(m + a * ha + b * gap), c.World(m - a * ha + b * gap), up);
            // the two ends: from the edge of the carton up to the raised edges of the flaps
            for (int sa = -1; sa <= 1; sa += 2)
            {
                Vector3 e0 = Pick(sa, -1), e1 = Pick(sa, 1), in0 = m + a * (sa * ha) - b * gap + Vector3.up * Lift(-1), in1 = m + a * (sa * ha) + b * gap + Vector3.up * Lift(1);
                // the lower flap edge is the reflex corner
                End(e0, e1, in0); End(e1, in1, in0);
                void End(Vector3 x, Vector3 y, Vector3 w)
                {
                    Vector3 n = Vector3.Cross(y - x, w - x);
                    if (n.sqrMagnitude < 1e-14f) return;
                    if (Vector3.Dot(n, a * sa + Vector3.up * 0.2f) < 0f) n = -n;
                    s.Tri(c.World(x), c.World(y), c.World(w), c.Turn * n.normalized);
                }
            }
        }

        /// <summary>Tape along the slot and down both ends, and a label on the long side.</summary>
        private static void Tape(DetailSink s, Carton c, bool near)
        {
            s.Mat(DetailMat.Host3);
            var r = new DetailRng(c.Seed, 9);
            float wide = 0.024f, down = r.Range(0.06f, 0.09f), off = 0.0009f;
            Vector3 a = c.AlongX ? Vector3.right : Vector3.forward, b = c.AlongX ? Vector3.forward : Vector3.right, up = c.Turn * Vector3.up;
            float ha = c.AlongX ? c.Hx : c.Hz, hb = c.AlongX ? c.Hz : c.Hx, bev = near ? 0.004f : 0f;
            float Lift(int sb) => near ? (sb > 0 ? c.Edge + 0.0025f : c.Edge * 0.6f) : (sb > 0 ? 0.004f : 0f);
            float High(int sb, float at) => c.Hy + off + Lift(sb) * Mathf.Clamp01((hb - at) / hb);
            Vector3 P(float along, float across, float y) => a * along + b * across + Vector3.up * y;
            if (c.Upper || c.Bare)
            {
                float e = ha - bev;
                for (int sb = -1; sb <= 1; sb += 2)
                    FlatQuad(s, c.World(P(-e, sb * wide, High(sb, wide))), c.World(P(e, sb * wide, High(sb, wide))), c.World(P(e, sb * 0.0018f, High(sb, 0.0018f))), c.World(P(-e, sb * 0.0018f, High(sb, 0.0018f))), up);
                FlatQuad(s, c.World(P(-e, -0.0018f, High(-1, 0.0018f))), c.World(P(e, -0.0018f, High(-1, 0.0018f))), c.World(P(e, 0.0018f, High(1, 0.0018f))), c.World(P(-e, 0.0018f, High(1, 0.0018f))), up);
            }
            int loose = near && r.Chance(0.5f) ? (r.Chance(0.5f) ? 1 : -1) : 0;
            for (int sa = -1; sa <= 1; sa += 2)
            {
                int k = c.AlongX ? (sa > 0 ? 1 : 3) : (sa > 0 ? 0 : 2);
                if ((c.Outer & (1 << k)) == 0) continue;
                float bulge = c.Bulge[k] * Mathf.Clamp01(down / c.Hy);
                Vector3 hint = c.Turn * (a * sa);
                float x0 = sa * (ha - bev), x1 = sa * (ha + off), x2 = sa * (ha + off + bulge);
                if (c.Upper || c.Bare)
                    FlatQuad(s, c.World(P(x0, -wide, High(-1, wide))), c.World(P(x0, wide, High(1, wide))), c.World(P(x1, wide, c.Hy - bev)), c.World(P(x1, -wide, c.Hy - bev)), c.Turn * (a * sa + Vector3.up));
                Vector3 e0 = P(x2, -wide, c.Hy - down), e1 = P(x2, wide, c.Hy - down);
                if (loose == sa) e1 += a * (sa * 0.009f) + Vector3.up * 0.008f;
                FlatQuad(s, c.World(P(x1, -wide, c.Hy - bev)), c.World(P(x1, wide, c.Hy - bev)), c.World(e1), c.World(e0), hint);
            }
            // label on a long side of the load
            int face = (c.Outer & 1) != 0 ? 0 : (c.Outer & 4) != 0 ? 2 : -1;
            if (face < 0 || r.Chance(0.2f)) return;
            float span = c.Span(face), at = r.Range(-0.35f, 0.35f), y = r.Range(-0.4f, 0.15f), turn = r.Range(-4f, 4f) * Mathf.Deg2Rad, cs = Mathf.Cos(turn), sn = Mathf.Sin(turn);
            Vector3 L(float u, float v) => c.World(c.Face(face, at + (u * cs - v * sn) / span, y + (u * sn + v * cs) / c.Hy, 0.0025f));
            FlatQuad(s, L(-0.052f, -0.036f), L(0.052f, -0.036f), L(0.052f, 0.036f), L(-0.052f, 0.036f), c.Turn * Out[face]);
        }

        /// <summary>Rim, inner walls and floor of an open carton.</summary>
        private static void Inside(DetailSink s, Carton c, float bev)
        {
            s.Mat(DetailMat.Host2);
            const float wall = 0.005f, deep = 0.085f;
            var head = new Vector3[4];
            for (int k = 0; k < 4; k++) head[k] = Top(c, k, wall);
            Vector3 up = c.Turn * Vector3.up, sink = Vector3.down * deep;
            for (int k = 0; k < 4; k++)
            {
                Vector3 a = head[(k + 3) % 4], b = head[k], o0 = c.Face(k, -1f, 1f, 0f, bev), o1 = c.Face(k, 1f, 1f, 0f, bev), next = c.Face((k + 1) % 4, -1f, 1f, 0f, bev);
                FlatQuad(s, c.World(o0), c.World(o1), c.World(b), c.World(a), up);
                if (bev > 0f) s.Tri(c.World(o1), c.World(next), c.World(b), up);
                FlatQuad(s, c.World(a), c.World(b), c.World(b + sink), c.World(a + sink), c.Turn * -Out[k]);
            }
            FlatQuad(s, c.World(head[0] + sink), c.World(head[1] + sink), c.World(head[2] + sink), c.World(head[3] + sink), up);
        }

        /// <summary>Flaps of an open carton: raised a little, fallen in, or folded down outside.</summary>
        private static void Flaps(DetailSink s, int l, Carton c, bool far)
        {
            s.Mat(DetailMat.Host2);
            var r = new DetailRng(c.Seed, 11);
            float wide = Mathf.Min(c.Hx, c.Hz) - 0.004f;
            bool hung = false;
            for (int k = 0; k < 4; k++)
            {
                bool longSide = c.Span(k) >= Mathf.Max(c.Hx, c.Hz) - 0.001f;
                float chance = r.Next(), up = r.Range(9f, 17f), fallen = r.Range(-48f, -18f);
                bool outer = (c.Outer & (1 << k)) != 0;
                float angle = outer && (chance < 0.45f || !hung && !longSide) ? 265f : chance < 0.75f ? up : fallen;
                if (angle > 90f) hung = true;
                if (far && !longSide) continue;
                float rad = angle * Mathf.Deg2Rad;
                Vector3 n = Out[k], d = -n * Mathf.Cos(rad) + Vector3.up * Mathf.Sin(rad), w = Vector3.up * Mathf.Cos(rad) + n * Mathf.Sin(rad);
                float len = c.Span(k) * 2f - 0.012f, broad = angle > 90f ? Mathf.Min(wide, c.Hy * 1.7f) : angle > 0f ? Mathf.Min(wide, 0.21f) : Mathf.Min(wide, 0.13f);
                Vector3 hinge = n * (c.Half(k) - 0.002f + (angle > 90f ? 0.004f : 0f)) + Vector3.up * c.Hy;
                DetailKit.One(s, l, c.World(hinge + d * (broad * 0.5f) + w * 0.002f), new Vector3(len, 0.004f, broad), c.Turn * Quaternion.LookRotation(d, w));
            }
        }

        /// <summary>Cardboard angle under the straps on a corner of the stack.</summary>
        private static void CornerBoard(DetailSink s, Carton c, bool near)
        {
            for (int k = 0; k < 4; k++)
            {
                if (!c.Board[k]) continue;
                Vector3 n0 = Out[k], n1 = Out[(k + 1) % 4], d = n0 + n1;
                float top = Mathf.Min(c.Hy + 0.006f, LoadTop - c.At.y), foot = top - 0.45f;
                const float leg = 0.045f, out0 = 0.0075f, in0 = 0.0035f;
                Vector3 corner = new Vector3(d.x * c.Hx, 0f, d.z * c.Hz);
                Vector3 P(float along0, float along1, float y) => c.World(corner + n0 * along0 + n1 * along1 + Vector3.up * y);
                // leg on face k runs back along -n1, leg on the next face along -n0
                for (int e = 0; e < 2; e++)
                {
                    Vector3 Q(float off, float back, float y) => e == 0 ? P(off, -back, y) : P(-back, off, y);
                    Vector3 face = c.Turn * (e == 0 ? n0 : n1), end = c.Turn * (e == 0 ? -n1 : -n0);
                    FlatQuad(s, Q(out0, -out0, foot), Q(out0, leg, foot), Q(out0, leg, top), Q(out0, -out0, top), face);
                    FlatQuad(s, Q(in0, leg, foot), Q(out0, leg, foot), Q(out0, leg, top), Q(in0, leg, top), end);
                    FlatQuad(s, Q(in0, -in0, foot), Q(in0, leg, foot), Q(in0, leg, top), Q(in0, -in0, top), -face);
                    if (!near) continue;
                    FlatQuad(s, Q(in0, -in0, top), Q(in0, leg, top), Q(out0, leg, top), Q(out0, -out0, top), c.Turn * Vector3.up);
                    FlatQuad(s, Q(in0, -in0, foot), Q(in0, leg, foot), Q(out0, leg, foot), Q(out0, -out0, foot), c.Turn * Vector3.down);
                }
            }
        }

        /// <summary>Two plastic straps over each pallet, drawn taut over whatever is under them.</summary>
        private static void Straps(DetailSink s, List<Carton> list, PalletSpec[] pallets, PalletSpec p, int n)
        {
            for (int e = -1; e <= 1; e += 2)
            {
                float x = p.At.x + e * 0.28f * p.Length;
                var pts = new List<Vector2>(32);                    // (z, y)
                const float edge = 0.4525f, under = Deck - 0.023f;
                pts.Add(new Vector2(p.At.z - edge, under)); pts.Add(new Vector2(p.At.z + edge, under));
                pts.Add(new Vector2(p.At.z - edge, Deck + 0.001f)); pts.Add(new Vector2(p.At.z + edge, Deck + 0.001f));
                foreach (var c in list)
                {
                    if (c.Gone || c.Pallet != n || Mathf.Abs(x - c.At.x) > c.Hx) continue;
                    float u = (x - c.At.x) / c.Hx;
                    for (int side = 0; side <= 2; side += 2)
                        for (int v = -1; v <= 1; v++)
                        {
                            Vector3 w = c.World(c.Face(side, side == 0 ? u : -u, v, 0.0035f));
                            pts.Add(new Vector2(w.z, w.y + (v == 1 ? 0.0065f : 0f)));
                        }
                }
                var hull = Over(pts);
                hull.Insert(0, new Vector2(p.At.z + 0.40f, under));
                hull.Add(new Vector2(p.At.z - 0.40f, under));
                var middle = new Vector2(p.At.z, under + 0.02f);
                for (int i = 0; i + 1 < hull.Count; i++)
                {
                    Vector2 a = hull[i], b = hull[i + 1], g = b - a;
                    if (g.sqrMagnitude < 1e-6f) continue;
                    var o = new Vector2(g.y, -g.x).normalized;
                    if (Vector2.Dot(o, (a + b) * 0.5f - middle) < 0f) o = -o;
                    Vector3 V(float wx, Vector2 q) => new Vector3(wx, Mathf.Min(q.y, LoadTop), q.x);
                    FlatQuad(s, V(x - 0.0095f, a), V(x + 0.0095f, a), V(x + 0.0095f, b), V(x - 0.0095f, b), new Vector3(0f, o.y, o.x));
                    // where it spans a gap its back is seen
                    FlatQuad(s, V(x - 0.0095f, a), V(x + 0.0095f, a), V(x + 0.0095f, b), V(x - 0.0095f, b), new Vector3(0f, -o.y, -o.x));
                }
            }
        }

        /// <summary>The upper side of the hull of the points, from the far foot over the top to the near foot.</summary>
        private static List<Vector2> Over(List<Vector2> pts)
        {
            pts.Sort((a, b) => a.x != b.x ? b.x.CompareTo(a.x) : b.y.CompareTo(a.y));
            var hull = new List<Vector2>(16);
            foreach (var p in pts)
            {
                while (hull.Count > 1)
                {
                    Vector2 a = hull[hull.Count - 2], b = hull[hull.Count - 1];
                    if ((b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x) > 1e-7f) break;
                    hull.RemoveAt(hull.Count - 1);
                }
                hull.Add(p);
            }
            float under = Deck - 0.023f;
            if (hull[0].y > under + 0.001f) hull.Insert(0, new Vector2(hull[0].x, under));
            return hull;
        }
    }
}
