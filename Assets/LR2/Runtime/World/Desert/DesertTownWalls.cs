using System;
using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>A hole in a wall: from u0 to u1 along it, v0 to v1 up.</summary>
    public struct Opening
    {
        public float u0, u1, v0, v1;
        public int kind;            // 0 breach, 1 door, 2 window
        public bool soot, shut, leaf;
        public Opening(float mid, float width, float v0, float v1, int kind)
        { u0 = mid - width * 0.5f; u1 = mid + width * 0.5f; this.v0 = v0; this.v1 = v1; this.kind = kind; soot = false; shut = false; leaf = true; }
        public static Opening Door(float mid, bool leaf = true) { var o = new Opening(mid, 1.45f, 0f, 2.35f, 1); o.leaf = leaf; return o; }
        public static Opening Win(float mid, bool soot = false, float v0 = 1.1f) { var o = new Opening(mid, 0.95f, v0, v0 + 1.05f, 2); o.soot = soot; return o; }
        public static Opening Breach(float mid, float width, float v0, float v1) => new Opening(mid, width, v0, v1, 0);
    }

    /// <summary>
    /// Mud-brick walls with thickness: a mortar core, a skin of plaster on both faces that has fallen off in ragged patches,
    /// single bricks where it has, reveals in the openings, bullet marks, and box colliders that leave the openings free.
    /// </summary>
    public static partial class TownBuild
    {
        public const float Thick = 0.42f;

        private static float Hash(int a, int b, int s)
        {
            unchecked
            {
                uint h = (uint)(a * 374761393 + b * 668265263 + s * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        private static float Noise(float x, float y) => Mathf.PerlinNoise(x, y);

        public sealed class WallSpec
        {
            public Vector3 a, b;                    // foot line, world
            public float height, thick = Thick;
            public Vector3 outward;
            public TM outer = TM.Plaster, inner = TM.PlasterIn;
            public List<Opening> open = new List<Opening>();
            public Func<float, float> top;          // broken walls: height at u
            public float wear = 0.5f;               // 0..1: how much plaster is off
            public int marks = 14;
            public bool collide = true, endA = true, endB = true;
        }

        public static void Wall(TownKit k, System.Random rng, WallSpec w)
        {
            Vector3 along = w.b - w.a;
            float len = along.magnitude;
            along /= len;
            Vector3 n = w.outward.normalized;
            int seed = rng.Next(1, 100000);
            float half = w.thick * 0.5f;
            Vector3 P(float u, float v, float d) => w.a + along * u + Vector3.up * v + n * d;
            float Top(float u) => w.top == null ? w.height : Mathf.Min(w.height, w.top(u));

            // solid rectangles round the openings
            var rects = new List<Rect>();
            var sorted = new List<Opening>(w.open);
            sorted.Sort((x, y) => x.u0.CompareTo(y.u0));
            float at = 0f;
            foreach (var o in sorted)
            {
                if (o.u0 > at + 0.02f) rects.Add(Rect.MinMaxRect(at, 0f, o.u0, w.height));
                if (o.v0 > 0.02f) rects.Add(Rect.MinMaxRect(o.u0, 0f, o.u1, o.v0));
                if (w.height > o.v1 + 0.02f) rects.Add(Rect.MinMaxRect(o.u0, o.v1, o.u1, w.height));
                at = o.u1;
            }
            if (len > at + 0.02f) rects.Add(Rect.MinMaxRect(at, 0f, len, w.height));

            foreach (var r in rects)
            {
                if (w.collide) Colliders(k, w, r, along, n);
                Core(k, w, r, P, along, n, Top);
                Face(k, w, r, P, along, n, 1f, w.outer, seed, Top);
                Face(k, w, r, P, along, -n, -1f, w.inner, seed + 31, Top);
            }

            // ends and top of the plaster
            float back = half - 0.002f;
            if (w.endA && Top(0.01f) > 0.1f) k.Quad(w.outer, P(0f, -0.1f, -back), P(0f, -0.1f, back), P(0f, Top(0.01f), back), P(0f, Top(0.01f), -back), -along);
            if (w.endB && Top(len - 0.01f) > 0.1f) k.Quad(w.outer, P(len, -0.1f, -back), P(len, -0.1f, back), P(len, Top(len - 0.01f), back), P(len, Top(len - 0.01f), -back), along);
            if (w.top == null)
            {
                k.Quad(w.outer, P(0f, w.height, -back), P(len, w.height, -back), P(len, w.height, back), P(0f, w.height, back), Vector3.up);
            }
            foreach (var o in sorted) Reveal(k, rng, w, o, P, along, n);
            Marks(k, rng, w, P, along, n, len, Top);
        }

        private static void Colliders(TownKit k, WallSpec w, Rect r, Vector3 along, Vector3 n)
        {
            int parts = w.top == null ? 1 : Mathf.Max(1, Mathf.CeilToInt(r.width / 0.8f));
            for (int i = 0; i < parts; i++)
            {
                float u0 = r.xMin + r.width * i / parts, u1 = r.xMin + r.width * (i + 1) / parts, hi = r.yMax;
                if (w.top != null) hi = Mathf.Min(hi, (w.top(u0 + 0.1f) + w.top((u0 + u1) * 0.5f) + w.top(u1 - 0.1f)) / 3f);
                float lo = r.yMin <= 0f ? -0.35f : r.yMin;
                if (hi - lo < 0.15f) continue;
                Vector3 c = w.a + along * ((u0 + u1) * 0.5f) + Vector3.up * ((lo + hi) * 0.5f);
                k.Col("TownWall", c, new Vector3(u1 - u0, hi - lo, w.thick - 0.04f), SurfaceType.Concrete, Quaternion.LookRotation(n));
            }
        }

        private static void Core(TownKit k, WallSpec w, Rect r, Func<float, float, float, Vector3> P, Vector3 along, Vector3 n, Func<float, float> Top)
        {
            float d = w.thick * 0.5f - 0.055f;
            int parts = w.top == null ? 1 : Mathf.Max(1, Mathf.CeilToInt(r.width / 0.24f));
            float lo = r.yMin <= 0f ? -0.1f : r.yMin;
            // the broken top follows the break from point to point, jagged like the courses it tore through, not a stair of blocks
            float Edge(float u) => w.top == null ? r.yMax : Mathf.Clamp(Top(u) - 0.13f + (Hash(Mathf.RoundToInt(u * 40f), 5, 77) - 0.5f) * 0.14f, lo, r.yMax);
            for (int i = 0; i < parts; i++)
            {
                float u0 = r.xMin + r.width * i / parts, u1 = r.xMin + r.width * (i + 1) / parts;
                float h0 = Edge(u0), h1 = Edge(u1);
                if (Mathf.Max(h0, h1) <= lo + 0.02f) continue;
                k.Quad(TM.Mortar, P(u0, lo, d), P(u1, lo, d), P(u1, h1, d), P(u0, h0, d), n);
                k.Quad(TM.Mortar, P(u0, lo, -d), P(u1, lo, -d), P(u1, h1, -d), P(u0, h0, -d), -n);
                if (w.top != null)
                {
                    k.Quad(TM.BrickDark, P(u0, h0, -d), P(u1, h1, -d), P(u1, h1, d), P(u0, h0, d), Vector3.up);
                    if (i == 0) k.Quad(TM.Mortar, P(u0, lo, -d), P(u0, lo, d), P(u0, h0, d), P(u0, h0, -d), -along);
                    if (i == parts - 1) k.Quad(TM.Mortar, P(u1, lo, -d), P(u1, lo, d), P(u1, h1, d), P(u1, h1, -d), along);
                }
            }
        }

        /// <summary>One face of the plaster skin in one solid rectangle, with its holes and the bricks behind them.</summary>
        private static void Face(TownKit k, WallSpec w, Rect r, Func<float, float, float, Vector3> P, Vector3 along, Vector3 n, float side, TM skin, int seed, Func<float, float> Top)
        {
            const float Cell = 0.21f;
            int nu = Mathf.Max(1, Mathf.RoundToInt(r.width / Cell)), nv = Mathf.Max(1, Mathf.RoundToInt(r.height / Cell));
            float du = r.width / nu, dv = r.height / nv, d = w.thick * 0.5f;
            var state = new int[nu, nv];            // 0 plaster, 1 fallen off (bricks), 2 nothing there
            var mat = new TM[nu, nv];
            float cut = Mathf.Lerp(0.80f, 0.60f, side < 0f ? w.wear - 0.3f : w.wear);
            // how ready the plaster is to fall here: it comes off where this is above the cut
            float Off(float u, float v)
            {
                float f = Noise(u * 0.85f + seed % 97, v * 1.1f + seed % 53) * 0.72f + Noise(u * 2.7f + seed % 41, v * 3f) * 0.28f;
                if (v < 0.5f) f += 0.07f * (1f - v * 2f);       // the foot goes first
                if (w.top != null && v > Top(u) - 0.45f) f += 0.25f;
                return f;
            }
            for (int i = 0; i < nu; i++)
                for (int j = 0; j < nv; j++)
                {
                    float u = r.xMin + (i + 0.5f) * du, v = r.yMin + (j + 0.5f) * dv;
                    float top = Top(u);
                    if (v > top) { state[i, j] = 2; continue; }
                    state[i, j] = Off(u, v) > cut ? 1 : 0;
                    float low = 0.34f + Noise(u * 1.7f + 11f, seed % 13) * 0.5f;
                    mat[i, j] = skin;
                    if (v < low) mat[i, j] = TM.Dirty;
                    foreach (var o in w.open)
                    {
                        if (!o.soot) continue;
                        float m = (o.u0 + o.u1) * 0.5f, x = (u - m) / 0.85f, y = (v - o.v1 - 0.25f) / 0.95f;
                        if (v > o.v1 - 0.25f && x * x + y * y < 0.45f + Noise(u * 4f, v * 2f) * 0.8f) mat[i, j] = TM.Soot;
                    }
                }

            bool Hole(int i, int j) => i >= 0 && j >= 0 && i < nu && j < nv && state[i, j] != 0;
            bool Ragged(int i, int j)      // grid point (i,j) touches a hole
                => Hole(i, j) || Hole(i - 1, j) || Hole(i, j - 1) || Hole(i - 1, j - 1);
            var points = new Vector3?[nu + 1, nv + 1];
            Vector3 G(int i, int j) => points[i, j] ?? (points[i, j] = Point(i, j)).Value;
            Vector3 Point(int i, int j)
            {
                float u = r.xMin + i * du, v = r.yMin + j * dv, q = d;
                if (Ragged(i, j) && i > 0 && j > 0 && i < nu && j < nv)
                {
                    int gu = Mathf.RoundToInt(u * 20f), gv = Mathf.RoundToInt(v * 20f);
                    // slide the corner onto the line of the break, then roughen it
                    float f = Off(u, v), fu = (Off(u + 0.05f, v) - f) * 20f, fv = (Off(u, v + 0.05f) - f) * 20f, g2 = Mathf.Max(0.05f, fu * fu + fv * fv);
                    float mu = Mathf.Clamp((cut - f) * fu / g2, -du * 0.48f, du * 0.48f), mv = Mathf.Clamp((cut - f) * fv / g2, -dv * 0.48f, dv * 0.48f);
                    u += mu + (Hash(gu, gv, seed) - 0.5f) * du * 0.45f;
                    v += mv + (Hash(gv, gu, seed + 7) - 0.5f) * dv * 0.45f;
                    q = d - 0.006f;
                }
                if (r.yMin <= 0f && j == 0) v = -0.1f;
                v = Mathf.Min(v, Top(u) + 0.02f);
                return P(u, v, q * side);
            }
            bool Loose(int i, int j) => Ragged(i, j) || Ragged(i + 1, j) || Ragged(i, j + 1) || Ragged(i + 1, j + 1);

            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    if (state[i, j] != 0) continue;
                    int end = i + 1;
                    bool Flat(int x) => w.top == null || r.yMin + (j + 1) * dv < Top(r.xMin + (x + 0.5f) * du) - 0.3f;
                    if (!Loose(i, j) && Flat(i)) while (end < nu && state[end, j] == 0 && mat[end, j] == mat[i, j] && !Loose(end, j) && Flat(end)) end++;
                    Vector3 a = G(i, j), b = G(end, j), c = G(end, j + 1), e = G(i, j + 1);
                    k.Quad(mat[i, j], a, b, c, e, n);
                    // the broken edge of the skin
                    Vector3 back = -n * 0.03f;
                    if (Hole(i - 1, j)) k.Quad(mat[i, j], a, e, e + back, a + back, -along);
                    if (Hole(end, j)) k.Quad(mat[i, j], b, c, c + back, b + back, along);
                    if (Hole(i, j - 1)) k.Quad(mat[i, j], a, b, b + back, a + back, Vector3.down);
                    if (Hole(i, j + 1)) k.Quad(mat[i, j], e, c, c + back, e + back, Vector3.up);
                    i = end - 1;
                }
            Bricks(k, w, r, P, along, n, side, seed, state, nu, nv, du, dv, Top);
        }

        private static void Bricks(TownKit k, WallSpec w, Rect r, Func<float, float, float, Vector3> P, Vector3 along, Vector3 n, float side, int seed, int[,] state, int nu, int nv, float du, float dv, Func<float, float> Top)
        {
            const float Long = 0.35f, High = 0.118f;
            float d = w.thick * 0.5f;
            var q = Quaternion.LookRotation(n);
            int first = Mathf.FloorToInt(r.yMin / High), last = Mathf.CeilToInt(r.yMax / High);
            for (int c = first; c < last; c++)
            {
                float v0 = Mathf.Max(r.yMin, c * High), v1 = Mathf.Min(r.yMax, (c + 1) * High);
                if (v1 - v0 < 0.04f) continue;
                float off = (c & 1) * Long * 0.5f;
                for (int b = Mathf.FloorToInt((r.xMin - off) / Long); b * Long + off < r.xMax; b++)
                {
                    float u0 = Mathf.Max(r.xMin, b * Long + off), u1 = Mathf.Min(r.xMax, (b + 1) * Long + off);
                    if (u1 - u0 < 0.07f) continue;
                    float um = (u0 + u1) * 0.5f, vm = (v0 + v1) * 0.5f;
                    bool seen = false;
                    int i0 = Mathf.Clamp((int)((u0 - r.xMin) / du), 0, nu - 1), i1 = Mathf.Clamp((int)((u1 - r.xMin) / du), 0, nu - 1);
                    int j0 = Mathf.Clamp((int)((v0 - r.yMin) / dv), 0, nv - 1), j1 = Mathf.Clamp((int)((v1 - r.yMin) / dv), 0, nv - 1);
                    for (int i = i0; i <= i1; i++) for (int j = j0; j <= j1; j++) if (state[i, j] == 1) seen = true;
                    float top = Top(um);
                    bool crest = w.top != null && side > 0f && vm < top && vm > top - 0.24f;
                    if (!crest && (!seen || vm > top)) continue;
                    float h = Hash(b, c, seed);
                    TM m = h < 0.3f ? TM.BrickDark : TM.Brick;
                    float proud = d - 0.032f + (h - 0.5f) * 0.016f;
                    float deep = crest ? proud * 2f : 0.05f;
                    Vector3 p = P(um, vm, crest ? 0f : (proud - deep * 0.5f) * side);
                    var turn = crest ? q * Quaternion.Euler(0f, (h - 0.5f) * 14f, (Hash(c, b, seed) - 0.5f) * 5f) : q;
                    var size = new Vector3(u1 - u0 - 0.014f, v1 - v0 - 0.018f, deep);
                    if (crest) k.Box(m, p, turn, size);
                    else
                    {
                        // face, top and underside are all that shows of a brick that sits in the wall
                        Vector3 x = along * (size.x * 0.5f), y = Vector3.up * (size.y * 0.5f), z = n * (side * size.z * 0.5f), f = n * side;
                        k.Quad(m, p - x - y + z, p + x - y + z, p + x + y + z, p - x + y + z, f);
                        k.Quad(m, p - x + y - z, p + x + y - z, p + x + y + z, p - x + y + z, Vector3.up);
                        k.Quad(m, p - x - y - z, p + x - y - z, p + x - y + z, p - x - y + z, Vector3.down);
                    }
                }
            }
        }

        private static void Reveal(TownKit k, System.Random rng, WallSpec w, Opening o, Func<float, float, float, Vector3> P, Vector3 along, Vector3 n)
        {
            float d = w.thick * 0.5f;
            TM m = o.kind == 0 ? TM.BrickDark : w.outer;
            float lo = Mathf.Max(0f, o.v0), hi = Mathf.Min(o.v1, w.height);
            k.Quad(m, P(o.u0, lo, -d), P(o.u0, lo, d), P(o.u0, hi, d), P(o.u0, hi, -d), along);
            k.Quad(m, P(o.u1, lo, -d), P(o.u1, lo, d), P(o.u1, hi, d), P(o.u1, hi, -d), -along);
            if (o.v0 > 0.02f) k.Quad(m, P(o.u0, o.v0, -d), P(o.u1, o.v0, -d), P(o.u1, o.v0, d), P(o.u0, o.v0, d), Vector3.up);
            if (o.v1 < w.height) k.Quad(m, P(o.u0, o.v1, -d), P(o.u1, o.v1, -d), P(o.u1, o.v1, d), P(o.u0, o.v1, d), Vector3.down);
            if (o.kind == 1) DoorFit(k, rng, w, o, P, along, n);
            else if (o.kind == 2) WindowFit(k, rng, w, o, P, along, n);
            else
            {
                // loose bricks left standing in the broken edge
                for (float v = o.v0 + 0.05f; v < hi; v += 0.105f)
                {
                    float a = TownKit.R(rng, -0.02f, 0.16f), b = TownKit.R(rng, -0.02f, 0.16f);
                    if (a > 0.03f) k.Box(TM.Brick, P(o.u0 + a * 0.5f, v, 0f), Quaternion.LookRotation(n), new Vector3(a, 0.09f, w.thick * 0.8f));
                    if (b > 0.03f) k.Box(TM.Brick, P(o.u1 - b * 0.5f, v, 0f), Quaternion.LookRotation(n), new Vector3(b, 0.09f, w.thick * 0.8f));
                }
            }
        }

        private static void Marks(TownKit k, System.Random rng, WallSpec w, Func<float, float, float, Vector3> P, Vector3 along, Vector3 n, float len, Func<float, float> Top)
        {
            float d = w.thick * 0.5f;
            int left = w.marks;
            while (left > 0)
            {
                // bursts of fire leave rows of holes
                float u = TownKit.R(rng, 0.3f, len - 0.3f), v = TownKit.R(rng, 0.5f, 2.3f), step = TownKit.R(rng, 0.09f, 0.22f), rise = TownKit.R(rng, -0.07f, 0.11f);
                int burst = 2 + rng.Next(5);
                for (int i = 0; i < burst && left > 0; i++, left--, u += step, v += rise + TownKit.R(rng, -0.04f, 0.04f))
                {
                    if (u < 0.1f || u > len - 0.1f || v > Top(u) - 0.1f) continue;
                    bool inHole = false;
                    foreach (var o in w.open) if (u > o.u0 - 0.1f && u < o.u1 + 0.1f && v > o.v0 - 0.1f && v < o.v1 + 0.1f) inHole = true;
                    if (inHole) continue;
                    float big = TownKit.R(rng, 0.035f, 0.075f), turn = TownKit.R(rng, 0f, 6f);
                    Vector3 c = P(u, v, d + 0.004f);
                    for (int s = 0; s < 5; s++)
                    {
                        float a0 = turn + s * 1.2566f, a1 = a0 + 1.2566f;
                        float r0 = big * (0.6f + Hash(s, left, 3) * 0.8f), r1 = big * (0.6f + Hash((s + 1) % 5, left, 3) * 0.8f);
                        Vector3 x = along * Mathf.Cos(a0) + Vector3.up * Mathf.Sin(a0), y = along * Mathf.Cos(a1) + Vector3.up * Mathf.Sin(a1);
                        k.Quad(TM.Brick, c + x * r0 * 0.3f, c + x * r0, c + y * r1, c + y * r1 * 0.3f, n);
                        k.Tri(TM.Black, c + n * 0.002f, c + x * r0 * 0.32f + n * 0.002f, c + y * r1 * 0.32f + n * 0.002f, n);
                    }
                }
            }
        }
    }
}
