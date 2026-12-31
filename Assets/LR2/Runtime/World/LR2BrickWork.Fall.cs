using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// What leaves a brick wall: single bricks, halves, clumps that still hold together, crumbs, and plates of the coat. One row of the
    /// match log (the cells gone, the hole or the fall behind them, the side the blow went to) gives the same pieces, the same flights
    /// and the same heap every time, so a replay, a jump in it and the match itself show one thing.
    ///
    /// No rigid bodies: a piece flies on arcs to a place worked out before. The ground on both sides is a grid of heights that the heap
    /// grows on; a piece comes to rest on the lowest plane over the heights under it (its middle then lies between the points that carry
    /// it), and slides on where that plane is too steep.
    /// </summary>
    internal sealed partial class LR2BrickWork
    {
        public const float G = 0.03f, Beside = 1.5f, Away = 5f, Blocked = 1e6f;
        public static float Gravity => LR2.Core.LR2World.Gravity;
        public const int MostInRow = 230, MostAtRest = 440, MostInWall = 1100, Bodies = 320;
        /// <summary>A heap is no higher than this over the floor under it, and no steeper than this (35 degrees); nothing lies steeper than <see cref="MostTilt"/>.</summary>
        public const float HeapHigh = 0.6f, HeapSteep = 0.58f, MostTilt = 0.62f;

        /// <summary>What is known of a row besides its cells.</summary>
        public struct Row
        {
            public Vector3 hole;      // u, v, radius of a blast's hole (radius 0: none)
            public Vector4 fall;      // u0, v0, u1, v1 of a fall (z 0: none)
            public int side;          // the blow went towards the front (+1) or the back (-1)
            public int exitFace, before, after;      // cells gone before and after this row
        }

        public struct Piece
        {
            public int shape;
            public bool coat;
            public bool late;                       // not there before t0: a brick of a clump that broke on the ground
            public bool ends;                       // breaks where it meets the ground (at t3): its bricks go on, it does not
            public byte skin;                       // coat that still sticks to it: 1 on its front, 2 on its back
            public float deep;                      // scale through the leaf
            public float mass, groupMass;
            public Vector3 from, at, to;            // in the wall; where it goes its own way; at rest (middle of the piece, world)
            public Quaternion fromQ, atQ, toQ;
            public float t0, tg, t1, t2, t3;        // it leaves; its section broke; first, second contact; rest (seconds after the row)
            public Vector3 gv;                      // speed of the section, and its turn round pivot
            public Vector3 pivot;
            public float gw;
            public Vector3 v1, b1, v2, b2, v3;      // speeds at the start of each arc, and where it bounced
            public Vector3 axis;
            public float angle;
        }

        // ------------------------------------------------------------------------------------------------ the ground

        private float[] _ground, _floor;
        private int _gu, _gw;
        public int GroundU => _gu;
        public int GroundW => _gw;

        /// <summary>Heights over the wall's foot, asked for on a grid of <paramref name="step"/> metres from (-Beside, -Away) on.</summary>
        public void SetGround(float[] y, int nx, int nw, float step)
        {
            _gu = Mathf.CeilToInt((len + 2f * Beside) / G);
            _gw = Mathf.CeilToInt(2f * Away / G);
            _ground = new float[_gu * _gw];
            for (int j = 0; j < _gw; j++)
                for (int i = 0; i < _gu; i++)
                {
                    float x = (i + 0.5f) * G / step, w = (j + 0.5f) * G / step;
                    int a = Mathf.Clamp(Mathf.FloorToInt(x), 0, nx - 2), b = Mathf.Clamp(Mathf.FloorToInt(w), 0, nw - 2);
                    float p = y[b * nx + a], q = y[b * nx + a + 1], r = y[(b + 1) * nx + a], s = y[(b + 1) * nx + a + 1];
                    float lo = Mathf.Min(Mathf.Min(p, q), Mathf.Min(r, s)), hi = Mathf.Max(Mathf.Max(p, q), Mathf.Max(r, s)), fx = Mathf.Clamp01(x - a), fw = Mathf.Clamp01(w - b);
                    // a slope runs on between the points; at a step the nearest one counts
                    float h = hi - lo < 0.12f ? Mathf.Lerp(Mathf.Lerp(p, q, fx), Mathf.Lerp(r, s, fx), fw) : fw < 0.5f ? (fx < 0.5f ? p : q) : fx < 0.5f ? r : s;
                    float t = (j + 0.5f) * G - Away;
                    _ground[j * _gu + i] = Mathf.Abs(t) < thick * 0.5f + 0.015f ? Blocked : h;
                }
            _floor = (float[])_ground.Clone();
        }

        /// <summary>The heap so far.</summary>
        public float GroundAt(float u, float w)
        {
            int i = Mathf.FloorToInt((u + Beside) / G), j = Mathf.FloorToInt((w + Away) / G);
            return i < 0 || i >= _gu || j < 0 || j >= _gw ? Blocked : _ground[j * _gu + i];
        }

        /// <summary>What was there before the heap.</summary>
        public float FloorAt(float u, float w)
        {
            int i = Mathf.FloorToInt((u + Beside) / G), j = Mathf.FloorToInt((w + Away) / G);
            return i < 0 || i >= _gu || j < 0 || j >= _gw ? Blocked : _floor[j * _gu + i];
        }

        /// <summary>The height round a place; Blocked when something stands there.</summary>
        private float Round(float u, float w)
        {
            float a = GroundAt(u, w), b = GroundAt(u + 0.06f, w), c = GroundAt(u - 0.06f, w), d = GroundAt(u, w + 0.06f), e = GroundAt(u, w - 0.06f);
            return Mathf.Max(Mathf.Max(a, b), Mathf.Max(Mathf.Max(c, d), e)) >= Blocked ? Blocked : (a + b + c + d + e) * 0.2f;
        }

        /// <summary>
        /// The way down the heap from here: false where the ground is no steeper than <paramref name="steep"/> (35 degrees for a piece
        /// that looks for a place), so what lands on a slope that is full goes on down to its foot.
        /// </summary>
        private bool Downhill(Vector2 at, float turn, float steep, out Vector2 to)
        {
            to = at;
            float h = Round(at.x, at.y), most = steep;
            if (h >= Blocked) return false;
            for (int n = 0; n < 24; n++)
            {
                float far = n < 12 ? 0.24f : 0.45f, x = Mathf.Cos(turn + n * 0.5235988f), w = Mathf.Sin(turn + n * 0.5235988f);
                float low = Round(at.x + x * far, at.y + w * far);
                if (low >= Blocked || (h - low) / far <= most) continue;
                if (Round(at.x + x * 0.12f, at.y + w * 0.12f) >= Blocked) continue;
                most = (h - low) / far;
                to = new Vector2(at.x + x * 0.12f, at.y + w * 0.12f);
            }
            return most > steep;
        }

        /// <summary>Where the wall is gone down to its foot pieces can lie in its place.</summary>
        private void OpenFoot(bool[] solid)
        {
            int j0 = Mathf.Max(0, Mathf.FloorToInt((Away - thick * 0.5f - 0.05f) / G)), j1 = Mathf.Min(_gw - 1, Mathf.CeilToInt((Away + thick * 0.5f + 0.05f) / G));
            for (int i = 0; i < _gu; i++)
            {
                float u = (i + 0.5f) * G - Beside;
                if (u < 0f || u >= len) continue;
                // half a metre of it, or the heap would grow into what still hangs over the gap
                bool open = true;
                for (int v = 0, c = Mathf.Min(nu - 1, (int)(u / cu)); open && v < nv && v * cv < 0.5f; v++) open = !solid[v * nu + c];
                if (!open) continue;
                for (int j = j0; j <= j1; j++)
                    if (_ground[j * _gu + i] >= Blocked && Mathf.Abs((j + 0.5f) * G - Away) < thick * 0.5f + 0.02f) _ground[j * _gu + i] = _floor[j * _gu + i] = 0f;
            }
        }

        // ------------------------------------------------------------------------------------------------ the shapes

        /// <summary>One shape of the library: its bricks as (left, course, length, 0) from its own middle, metres.</summary>
        public sealed class Shape
        {
            public Vector4[] bricks;
            public Vector3 half;
            public float mass;
            public int kind;          // 0 brick, 1 half, 2 clump, 3 crumb, 4 plate of the coat, 5 a patch of crushed mortar and brick dust
        }

        // bricks of a clump: half bricks along, courses up (the same on even and odd courses)
        private static readonly int[][] Clumps =
        {
            new[] { 0, 0, 2, 0, -1, 1, 1, 1, 3, 1, 0, 2, 2, 2, 1, 3 },
            new[] { 0, 0, 2, 0, 1, 1, 3, 1, 2, 2, 0, 2 },
            new[] { 0, 0, 2, 0, -1, 1, 1, 1, 0, 2 },
            new[] { 0, 0, 2, 0, 1, 1, 3, 1 },
            new[] { 0, 0, 2, 0, -1, 1, 1, 1 },
            new[] { 0, 0, 1, 1, 0, 2, 1, 3 },
            new[] { 0, 0, 2, 0, 1, 1 },
            new[] { 0, 0, -1, 1, 1, 1 },
            new[] { 0, 0, 1, 1, 0, 2 },
            new[] { 0, 0, 1, 1 },
            new[] { 0, 0, -1, 1 },
            new[] { 0, 0, 2, 0 },
        };
        private const int Wholes = 8, Halves = 6, Crumbs = 4, Plates = 4, Spills = 4;
        private const int FirstHalf = Wholes, FirstClump = FirstHalf + Halves;
        private static readonly int FirstCrumb = FirstClump + Clumps.Length, FirstPlate = FirstCrumb + Crumbs, FirstSpill = FirstPlate + Plates;
        public static readonly Shape[] Shapes = MakeShapes();
        private static readonly float[] HalfLong = { 0.40f, 0.52f, 0.63f };

        private static Shape[] MakeShapes()
        {
            const float BL = Pitch - Joint, BH = Course - Joint, Density = 1800f;
            var all = new Shape[Wholes + Halves + Clumps.Length + Crumbs + Plates + Spills];
            for (int k = 0; k < Wholes; k++)
                all[k] = new Shape { kind = 0, bricks = new[] { new Vector4(-BL * 0.5f, 0f, BL, 0f) }, half = new Vector3(BL, BH, LeafDeep) * 0.5f, mass = BL * BH * LeafDeep * Density };
            for (int k = 0; k < Halves; k++)
            {
                float l = BL * (k % 3 == 0 ? 0.40f : k % 3 == 1 ? 0.52f : 0.63f);
                all[FirstHalf + k] = new Shape { kind = 1, bricks = new[] { new Vector4(-l * 0.5f, 0f, l, 0f) }, half = new Vector3(l, BH, LeafDeep) * 0.5f, mass = l * BH * LeafDeep * Density };
            }
            for (int k = 0; k < Clumps.Length; k++)
            {
                var c = Clumps[k];
                int x0 = 99, x1 = -99, y1 = 0;
                for (int i = 0; i < c.Length; i += 2) { x0 = Mathf.Min(x0, c[i]); x1 = Mathf.Max(x1, c[i] + 2); y1 = Mathf.Max(y1, c[i + 1] + 1); }
                float mx = (x0 + x1) * 0.25f * Pitch, my = y1 * 0.5f * Course;
                var s = new Shape { kind = 2, bricks = new Vector4[c.Length / 2], half = new Vector3((x1 - x0) * 0.25f * Pitch, my, LeafDeep * 0.5f) };
                for (int i = 0; i < c.Length; i += 2) s.bricks[i / 2] = new Vector4(c[i] * 0.5f * Pitch - mx + Joint * 0.5f, (c[i + 1] + 0.5f) * Course - my, BL, 0f);
                s.mass = s.bricks.Length * Pitch * Course * LeafDeep * Density;
                all[FirstClump + k] = s;
            }
            for (int k = 0; k < Crumbs; k++)
            {
                var half = new Vector3(0.030f + 0.010f * k, 0.018f + 0.005f * (k % 3), 0.024f + 0.007f * ((k + 1) % 3));
                all[FirstClump + Clumps.Length + k] = new Shape { kind = 3, bricks = new[] { new Vector4(-half.x, 0f, half.x * 2f, 0f) }, half = half, mass = 8f * half.x * half.y * half.z * Density };
            }
            for (int k = 0; k < Plates; k++)
            {
                var half = new Vector3(0.055f + 0.028f * k, 0.045f + 0.018f * ((k + 1) % 4), CoatThick * 0.5f);
                all[FirstClump + Clumps.Length + Crumbs + k] = new Shape { kind = 4, bricks = new[] { new Vector4(-half.x, 0f, half.x * 2f, 0f) }, half = half, mass = 8f * half.x * half.y * half.z * Density };
            }
            for (int k = 0; k < Spills; k++)
            {
                var half = new Vector3(0.18f + 0.07f * k, 0.15f + 0.06f * k, 0.012f);
                all[FirstSpill + k] = new Shape { kind = 5, bricks = new[] { new Vector4(-half.x, 0f, half.x * 2f, 0f) }, half = half, mass = 0.5f };
            }
            return all;
        }

        // columns and courses of the picture whose bricks are whole, without a crack, and smooth in the relief too
        private static readonly int[] Clean = { 7, 17, 2, 31, 4, 3, 1, 36, 2, 15, 11, 44, 3, 0, 2, 21, 8, 35, 5, 3, 15, 42, 0, 10, 4, 8, 11, 34, 15, 22, 13, 35, 15, 39, 2, 23, 7, 42, 4, 5, 5, 5, 7, 39, 2, 7, 2, 6, 9, 20, 8, 3, 15, 24, 1, 45 };
        // the burnt ones with a pitted relief: one brick in eight, as in the wall
        private static readonly int[] Pitted = { 9, 6, 2, 10, 12, 42, 11, 43, 2, 0, 5, 42, 2, 27, 8, 40 };

        /// <summary>The triangles of a shape, about its middle.</summary>
        public static void DrawShape(LR2BrickMesher m, int shape)
        {
            var s = Shapes[shape];
            m.ForPiece();
            if (s.kind == 5) { DrawSpill(m, shape); return; }
            var c = new Vector3[8];
            var cut = new float[8];
            var mats = new int[6];
            float R(int a, int salt) => CellWall.Hash01(a, shape, salt + 5000);
            for (int i = 0; i < s.bricks.Length; i++)
            {
                var b = s.bricks[i];
                bool crumb = s.kind == 3, plate = s.kind == 4;
                float hy = s.kind == 2 ? (Course - Joint) * 0.5f : s.half.y, hz = s.half.z;
                Vector3 mid = new Vector3(b.x + b.z * 0.5f, b.y, 0f);
                var from = (s.kind == 2 ? R(i, 18) < 0.125f : shape == Wholes - 1 || shape == FirstHalf) ? Pitted : Clean;
                int look = 2 * Mathf.Min(from.Length / 2 - 1, (int)(R(i, 1) * (from.Length / 2)));
                m.Look(mid, from[look], from[look + 1]);
                bool brokenEnd = s.kind == 1, spalled = s.kind == 0 && (shape == 3 || shape == 4);
                float turn = s.kind == 2 ? (R(i, 2) - 0.5f) * 0.03f : 0f, push = s.kind == 2 ? (R(i, 3) - 0.5f) * 0.006f : 0f;
                for (int k = 0; k < 8; k++)
                {
                    float x = (k & 1) == 0 ? -b.z * 0.5f : b.z * 0.5f, y = (k & 2) == 0 ? -hy : hy, z = (k & 4) == 0 ? -hz : hz;
                    float wild = crumb ? 0.55f : plate ? 0.45f : 0f;
                    x *= 1f - wild * R(i * 8 + k, 4);
                    y *= 1f - wild * R(i * 8 + k, 5);
                    if (crumb) z *= 1f - wild * R(i * 8 + k, 6);
                    if (brokenEnd && (k & 1) != 0) x -= 0.03f * R(k, 7);
                    c[k] = mid + new Vector3(x - z * turn, y, z + x * turn + push);
                    float worn = R(i * 8 + k, 8);
                    // corners knocked off: small ones everywhere, now and then a big one
                    cut[k] = plate ? 0.002f : crumb ? 0.006f + 0.008f * worn : worn > 0.86f ? 0.012f + 0.12f * (worn - 0.86f) : 0.003f + 0.003f * worn;
                }
                // one brick in some shapes lost a whole corner
                if (spalled) { int k = shape == 3 ? 5 : 2; cut[k] = 0.045f; c[k] = mid + (c[k] - mid) * 0.86f; }
                for (int q = 0; q < 6; q++) mats[q] = plate ? (q == 5 ? LR2BrickMesher.Face : LR2BrickMesher.Mortar) : crumb ? (q == 4 ? LR2BrickMesher.Face : LR2BrickMesher.Core) : LR2BrickMesher.Face;
                if (s.kind != 2 && !crumb && !plate && R(i, 9) < 0.4f) mats[3] = LR2BrickMesher.Core;
                m.Brick(c, cut, brokenEnd ? 63 & ~2 : 63, mats);
                if (brokenEnd) m.Broken(LR2BrickMesher.Core, c[1], c[3], c[7], c[5], Vector3.right, 0.018f, shape * 7);
                if (crumb || plate) continue;

                // mortar: the joints of a clump, and what still sticks to the bed and an end of a loose one
                float J = Joint, zi = hz - 0.005f;
                if (s.kind == 2)
                    for (int j = 0; j < s.bricks.Length; j++)
                    {
                        var o = s.bricks[j];
                        if (Mathf.Abs(o.y - b.y - Course) < 0.01f)
                        {
                            float x0 = Mathf.Max(b.x, o.x) - J * 0.5f, x1 = Mathf.Min(b.x + b.z, o.x + o.z) + J * 0.5f;
                            if (x1 - x0 > 0.02f) m.Lump(LR2BrickMesher.Mortar, new Vector3(x0, b.y + hy - 0.001f, -zi), new Vector3(x1, b.y + hy + J + 0.001f, zi), 63, 0.005f, i * 31 + j);
                        }
                        else if (Mathf.Abs(o.y - b.y) < 0.01f && Mathf.Abs(o.x - b.x - b.z - J) < 0.01f)
                            m.Lump(LR2BrickMesher.Mortar, new Vector3(b.x + b.z - 0.001f, b.y - hy, -zi), new Vector3(o.x + 0.001f, b.y + hy, zi), 63, 0.004f, i * 31 + j);
                    }
                bool free = true;
                for (int j = 0; j < s.bricks.Length; j++) free &= !(s.bricks[j].y > b.y + 0.01f && Mathf.Abs(s.bricks[j].x - b.x) < 0.2f);
                if (free && R(i, 10) < 0.75f)
                    for (int j = 0; j < 4; j++)
                    {
                        // patches of it, not a slab
                        int q = i * 4 + j;
                        if (R(q, 11) < 0.35f) continue;
                        float x0 = b.x + b.z * (0.24f * j + 0.03f * R(q, 12)), x1 = b.x + b.z * Mathf.Min(0.98f, 0.24f * j + 0.16f + 0.14f * R(q, 13));
                        float w0 = -zi * (0.15f + 0.85f * R(q, 14)), w1 = zi * (0.15f + 0.85f * R(q, 15));
                        m.Lump(LR2BrickMesher.Mortar, new Vector3(x0, b.y + hy - 0.004f, w0), new Vector3(x1, b.y + hy + 0.002f + 0.007f * R(q, 17), w1), 63 & ~4, 0.014f, q * 17 + 5);
                    }
                if (s.kind < 2 && R(i, 16) < 0.4f)
                    m.Lump(LR2BrickMesher.Mortar, new Vector3(b.x - 0.007f, b.y - hy * 0.8f, -zi * 0.8f), new Vector3(b.x + 0.003f, b.y + hy * 0.7f, zi * 0.6f), 63 & ~2, 0.006f, i * 17 + 6);
            }
        }

        /// <summary>A flat patch of crushed mortar, 2 cm high in its middle, with a ragged edge that goes into the ground.</summary>
        private static void DrawSpill(LR2BrickMesher m, int shape)
        {
            const int Sides = 15, Rings = 4;
            var half = Shapes[shape].half;
            Vector3 P(int ring, int k)
            {
                k %= Sides;
                float f = ring / (float)Rings, a = k * 6.2831853f / Sides, edge = 0.62f + 0.38f * CellWall.Hash01(k, shape, 5200), h = CellWall.Hash01(k, shape * 8 + ring, 5201);
                return new Vector3(Mathf.Cos(a) * half.x * f * Mathf.Lerp(1f, edge, f), Mathf.Sin(a) * half.y * f * Mathf.Lerp(1f, edge, f), ring == Rings ? -0.012f : (0.018f * (1f - f * f) + 0.010f * h) - 0.004f);
            }
            for (int ring = 0; ring < Rings; ring++)
                for (int k = 0; k < Sides; k++)
                {
                    if (ring > 0) m.Triangle(LR2BrickMesher.Mortar, P(ring, k), P(ring + 1, k), P(ring, k + 1), Vector3.forward);
                    m.Triangle(LR2BrickMesher.Mortar, P(ring, k + 1), P(ring + 1, k), P(ring + 1, k + 1), Vector3.forward);
                }
        }

        /// <summary>The coat that still sticks to the front (or the back) of a brick or a clump, broken off along its joints.</summary>
        public static void DrawSkin(LR2BrickMesher m, int shape, bool back)
        {
            var s = Shapes[shape];
            m.ForPiece();
            if (s.kind > 2) return;
            var c = new Vector3[8];
            var cut = new float[8];
            var mats = new int[6];
            int look = 2 * (int)(CellWall.Hash01(shape, back ? 1 : 0, 5100) * (Clean.Length / 2 - 0.01f)), lost = 0;
            m.Look(Vector3.zero, Clean[look], Clean[look + 1]);
            for (int q = 0; q < 6; q++) mats[q] = q == (back ? 4 : 5) ? LR2BrickMesher.Face : LR2BrickMesher.Mortar;
            for (int i = 0; i < s.bricks.Length; i++)
            {
                float R(int n, int salt) => CellWall.Hash01(i * 8 + n, shape * 2 + (back ? 1 : 0), salt + 5100);
                if (s.bricks.Length > 2 && lost < 2 && R(0, 1) < 0.12f) { lost++; continue; }
                var b = s.bricks[i];
                float hy = s.kind == 2 ? Course * 0.5f : s.half.y, wide = s.kind == 2 ? Joint * 0.5f : 0f, z0 = s.half.z - 0.001f, z1 = s.half.z + CoatThick;
                for (int k = 0; k < 8; k++)
                {
                    bool outer = (k & 4) != 0 != back;
                    float x = (k & 1) == 0 ? b.x - wide : b.x + b.z + wide, y = (k & 2) == 0 ? b.y - hy : b.y + hy;
                    // ragged where nothing goes on beside it
                    bool more = false;
                    foreach (var o in s.bricks) more |= Mathf.Abs(o.y - b.y) < 0.01f && Mathf.Abs(o.x - b.x + ((k & 1) == 0 ? Pitch : -Pitch)) < 0.02f;
                    if (!more) x += ((k & 1) == 0 ? 1f : -1f) * (0.035f * R(k & 3, 2) + (outer ? 0.006f : 0f));
                    c[k] = new Vector3(x, y, (back ? -1f : 1f) * (outer ? z1 : z0));
                    cut[k] = 0.0015f;
                }
                m.Brick(c, cut, 63 & ~(1 << (back ? 5 : 4)), mats);
            }
        }

        // ------------------------------------------------------------------------------------------------ what a row lets go

        private State _was, _is;
        private bool[][] _free;
        private readonly List<Piece> _out = new List<Piece>(256);
        private readonly List<(float key, int at)> _order = new List<(float, int)>(256);
        private int _laidDown;
        public int LaidDown => _laidDown;

        private Vector3 World(float X, float V, float t) => foot + axL * ((X - U0) * Us) + Vector3.up * (V - V0) + axT * t;
        private Vector3 World(Vector2 uw, float y) => foot + axL * uw.x + axT * uw.y + Vector3.up * y;
        private Vector2 OnGround(Vector3 p) { Vector3 d = p - foot; return new Vector2(Vector3.Dot(d, axL), Vector3.Dot(d, axT)); }

        /// <summary>The pieces of one row. Must be asked for in the order of the rows: each lies on what fell before.</summary>
        public Piece[] Plan(bool[] before, bool[] after, Row row)
        {
            _was ??= NewState();
            _is ??= NewState();
            StandingOf(before, _was);
            LeavesOf(_was, row.before, row.exitFace);
            StandingOf(after, _is);
            LeavesOf(_is, row.after, row.exitFace);
            _free ??= new[] { new bool[_slots], new bool[_slots] };
            int bricks = 0;
            for (int l = 0; l < leaves; l++)
                for (int s = 0; s < _slots; s++) { bool f = _was.leaf[l][s] && !_is.leaf[l][s] && _cellsIn[s] + _cellsIn[s ^ 1] > 0; _free[l][s] = f; if (f) bricks++; }
            OpenFoot(after);
            _out.Clear();
            // a part of the wall that falls always has its pieces: they are what is seen of it and what hurts
            int room = MostInWall - _laidDown;
            if (row.fall.z > row.fall.x) room = Mathf.Max(room, 120);
            if (bricks == 0 || room <= 0) return System.Array.Empty<Piece>();

            for (int l = 0; l < leaves; l++)
                for (int b = _b0; b < _b0 + _rows; b++)
                    for (int a = _a0; a < _a0 + _cols; a++)
                    {
                        if (Past(a, b)) continue;
                        bool cracked = Cracked(a, b), left = _free[l][Slot(a, b, 0)], right = cracked ? _free[l][Slot(a, b, 1)] : left;
                        if (!left && !right) continue;
                        How how = HowOf(a, b, l, row);
                        float dice = Rnd(a, b, 601 + l);
                        bool whole = left && right && (!cracked || Rnd(a, b, 603 + l) < 0.7f);
                        if (whole && Rnd(a, b, 605 + l) < how.clump && TakeClump(a, b, l, how, row)) continue;
                        if (left) _free[l][Slot(a, b, 0)] = false;
                        if (right && cracked) _free[l][Slot(a, b, 1)] = false;
                        if (dice < how.crushed)
                        {
                            if (dice < how.crushed * 0.45f) Loose(FirstCrumb + (int)(Rnd(a, b, 607 + l) * 3.999f), a, b, l, 0f, how, row, 0);
                            continue;
                        }
                        if (whole) Loose((int)(Rnd(a, b, 609 + l) * (Wholes - 0.001f)), a, b, l, 0f, how, row, 0);
                        else
                        {
                            float at = CrackAt(a, b, 0.5f);
                            if (!cracked) at = 0.5f;
                            if (left) Loose(FirstHalf + HalfOf(at) + (Rnd(a, b, 611) < 0.5f ? 3 : 0), a, b, l, (at - 1f) * 0.5f * Pitch, how, row, 0);
                            if (right) Loose(FirstHalf + HalfOf(1f - at) + (Rnd(a, b, 613) < 0.5f ? 3 : 0), a, b, l, at * 0.5f * Pitch, how, row, 1);
                        }
                        if (coat && Rnd(a, b, 615 + l) < 0.16f) Loose(FirstPlate + (int)(Rnd(a, b, 617 + l) * 3.999f), a, b, l, 0f, how, row, 2);
                    }

            // too many for one row: the smallest go as dust
            int most = Mathf.Min(MostInRow, room);
            if (_out.Count > most)
            {
                _order.Clear();
                for (int i = 0; i < _out.Count; i++) _order.Add((-_out[i].mass + 0.001f * i / _out.Count, i));
                _order.Sort();
                var keep = new List<Piece>(most);
                for (int i = 0; i < most; i++) keep.Add(_out[_order[i].at]);
                _out.Clear();
                _out.AddRange(keep);
            }
            Sections(row);
            for (int i = 0; i < _out.Count; i++) { var p = _out[i]; Launch(ref p); _out[i] = p; }
            _done.Clear();
            BreakClumps(row.fall.z > row.fall.x);
            // the first to come down lies lowest
            _order.Clear();
            for (int i = 0; i < _out.Count; i++) _order.Add((_out[i].t0 + _out[i].tg + _out[i].t1 + 1e-6f * i, i));
            _order.Sort();
            int rest = 0, mostAtRest = Mathf.Min(MostAtRest, room);
            foreach (var o in _order)
            {
                var p = _out[o.at];
                if (rest < mostAtRest && Rests(ref p, o.at)) rest++;
                else
                {
                    // no room for it: it is dust where it comes down
                    if (p.late) continue;
                    p.ends = true;
                    Fall(ref p, o.at, 0f);
                }
                _done.Add(p);
            }
            _laidDown += rest;
            Spill(bricks, rest);
            return _done.ToArray();
        }

        private readonly List<Piece> _done = new List<Piece>(512), _kids = new List<Piece>(512);

        /// <summary>A place for it: as it is, on the other side when something stands close to the wall on this one, or what is left of it.</summary>
        private bool Rests(ref Piece p, int no)
        {
            var was = p;
            if (LayDown(ref p, no, false)) return true;
            p = was;
            if (LayDown(ref p, no, true)) return true;
            p = was;
            if (!p.late || Shapes[p.shape].kind > 1) return false;
            // a crumb still finds a place where a brick does not
            p.shape = FirstCrumb + (no & 3);
            p.deep = 1f; p.skin = 0; p.mass = Shapes[p.shape].mass;
            if (LayDown(ref p, no, false)) return true;
            p = was;
            return false;
        }

        /// <summary>
        /// Most clumps do not outlive the ground: each flies on to where it meets it and is gone there, and its bricks, halves and
        /// crumbs go on from the places they have in it. What is under the top of a heap anyway is not made.
        /// </summary>
        private void BreakClumps(bool fall)
        {
            _kids.Clear();
            int inClumps = 0, others = 0;
            for (int i = 0; i < _out.Count; i++) { var s = Shapes[_out[i].shape]; if (s.kind == 2) inClumps += s.bricks.Length; else others++; }
            float make = Mathf.Min(1f, Mathf.Max(0f, MostAtRest - others) / Mathf.Max(1f, inClumps * 0.8f));
            for (int i = _out.Count - 1; i >= 0; i--)
            {
                var p = _out[i];
                var s = Shapes[p.shape];
                if (s.kind != 2) continue;
                float R(int n) => Rnd(i, (int)(p.t3 * 40f) + n * 131, 930);
                float stays = s.bricks.Length >= 6 ? 0.03f : s.bricks.Length > 3 ? 0.10f : s.bricks.Length == 3 ? 0.16f : 0.28f;
                if (R(0) < (fall ? stays : stays + 0.25f)) continue;
                float u = p.t3, v = p.t2;
                Fall(ref p, i, fall ? 0.3f * R(1) * R(2) : 0f);
                p.ends = true;
                _done.Add(p);
                _out.RemoveAt(i);
                Vector3 along = axL * Vector3.Dot(p.v1, axL) + axT * Vector3.Dot(p.v1, axT);
                float to = Vector3.Dot(p.v1, axT) >= 0f ? 1f : -1f;
                for (int k = 0; k < s.bricks.Length; k++)
                {
                    float Q(int n) => Rnd(i * 8 + k, (int)(u * 40f) + n * 131, 940);
                    if (Q(0) > make) continue;
                    float dice = Q(1);
                    if (dice > 0.92f) continue;
                    int shape = dice < 0.46f ? (int)(Q(2) * (Wholes - 0.001f)) : dice < 0.76f ? FirstHalf + (int)(Q(2) * (Halves - 0.001f)) : FirstCrumb + (int)(Q(2) * (Crumbs - 0.001f));
                    var t = Shapes[shape];
                    var q = new Piece { shape = shape, late = true, deep = t.kind < 3 ? p.deep : 1f, t0 = p.t0 + p.tg + p.t1, t3 = u + k * 0.07f, t2 = v };
                    q.mass = t.mass * q.deep;
                    if (p.skin != 0 && t.kind < 3 && Q(3) < 0.6f) q.skin = p.skin;
                    q.from = p.b1 + p.toQ * new Vector3(s.bricks[k].x + s.bricks[k].z * 0.5f, s.bricks[k].y, 0f);
                    q.from.y = Mathf.Max(q.from.y, foot.y + 0.04f);
                    q.fromQ = p.toQ;
                    // the most of it on the way the clump had, a third back through the gap
                    float way = Q(4) < 0.34f ? -to : to;
                    q.v1 = along * 0.35f + axT * (way * (0.3f + 2.7f * Q(5) * Q(5))) + axL * ((Q(6) - 0.5f) * 2.6f) + Vector3.up * (0.5f + 1.5f * Q(7));
                    Launch(ref q);
                    _kids.Add(q);
                }
            }
            _out.AddRange(_kids);
        }

        /// <summary>The way of a piece that ends where it meets the ground, <paramref name="over"/> metres of heap already there.</summary>
        private void Fall(ref Piece p, int no, float over)
        {
            Vector2 start = OnGround(p.at), speed = new Vector2(Vector3.Dot(p.v1, axL), Vector3.Dot(p.v1, axT)), land = start;
            for (int i = 1; i <= 10; i++)
            {
                Vector2 q = start + speed * (p.t1 * i * 0.1f);
                if (Mathf.Abs(q.y) > thick * 0.5f + 0.02f && GroundAt(q.x, q.y) >= Blocked) break;
                land = q;
            }
            float g = GroundAt(land.x, land.y);
            if (g >= Blocked) g = 0f;
            p.b1 = World(land, Mathf.Min(g + over, Mathf.Max(0.05f, p.at.y - foot.y - 0.05f)) + 0.06f);
            float vy = p.v1.y, high = Mathf.Max(0f, p.at.y - p.b1.y);
            p.t1 = Mathf.Max(0.06f, (vy + Mathf.Sqrt(vy * vy + 2f * Gravity * high)) / Gravity);
            p.v1 = Arc(p.at, p.b1, p.t1);
            p.t2 = p.t3 = p.t1;
            p.b2 = p.to = p.b1;
            float a = Rnd(no, (int)(land.x * 50f), 950), b = Rnd(no, (int)(land.x * 50f), 951);
            p.axis = (axL * (a < 0.5f ? 1f : -1f) + axT * (b - 0.5f) + Vector3.up * (a - 0.5f)).normalized;
            p.angle = 0.25f + 1.1f * b * Mathf.Clamp01(p.t1 * 2.5f);
            p.toQ = About(p.axis, p.angle) * p.atQ;
        }

        /// <summary>Crushed mortar on the ground under, between and beside the pieces of this row.</summary>
        private void Spill(int bricks, int rest)
        {
            int many = Mathf.Min(26, bricks / 9), n0 = _done.Count;
            for (int k = 0; k < many * 3 && many > 0 && rest > 0; k++)
            {
                float R(int n) => Rnd(k * 7 + n, bricks, 960);
                var by = _done[(int)(R(0) * (n0 - 0.001f))];
                if (by.ends) continue;
                Vector2 at = OnGround(by.to) + new Vector2(R(1) - 0.5f, R(2) - 0.5f) * 0.3f;
                int shape = FirstSpill + (int)(R(3) * (Spills - 0.001f));
                float wide = Shapes[shape].half.x, floor = FloorAt(at.x, at.y);
                bool flat = floor < Blocked;
                for (int c = 0; c < 8 && flat; c++) { float x = at.x + Mathf.Cos(c * 0.7854f) * wide, w = at.y + Mathf.Sin(c * 0.7854f) * wide; flat = Mathf.Abs(FloorAt(x, w) - floor) < 0.02f; }
                if (!flat) continue;
                float yaw = R(4) * 6.2831853f;
                Vector3 X = axL * Mathf.Cos(yaw) + axT * Mathf.Sin(yaw);
                var p = new Piece { shape = shape, late = true, deep = 1f, mass = 0.1f, to = World(at, floor), toQ = From(X, Vector3.Cross(Vector3.up, X), Vector3.up), t0 = by.t0 + by.tg + by.t1, t1 = 0.3f, t2 = 0.3f, t3 = 0.3f };
                // it comes up out of the ground as the dust settles
                p.from = p.at = p.to + Vector3.down * 0.03f;
                p.fromQ = p.atQ = p.toQ;
                p.b1 = p.b2 = p.to;
                p.v1 = Arc(p.at, p.to, p.t1);
                p.axis = Vector3.up;
                _done.Add(p);
                if (--many <= 0) break;
            }
        }

        private static int HalfOf(float share) => share < 0.46f ? 0 : share < 0.58f ? 1 : 2;

        /// <summary>How a brick leaves: thrown by a blast, struck out by a round, with a big fall, or just loose.</summary>
        private struct How { public int kind; public float clump, crushed, near; }      // kind 0 round, 1 blast, 2 fall, 3 loose

        private How HowOf(int a, int b, int l, Row row)
        {
            float X = LeftOf(a, b) + Pitch * 0.5f, u = (X - U0) * Us, v = (b + 0.5f) * Course - V0;
            if (row.hole.z > 0f)
            {
                float d = new Vector2(u - row.hole.x, v - row.hole.y).magnitude / row.hole.z;
                if (d < 1.45f || row.fall.z <= 0f)
                {
                    float k = Mathf.Clamp01(d);
                    return new How { kind = 1, near = k, crushed = Mathf.Lerp(0.62f, 0.14f, k), clump = Mathf.Lerp(0.08f, 0.75f, Mathf.Clamp01(k * 1.25f - 0.1f)) };
                }
            }
            if (row.fall.z > row.fall.x && u > row.fall.x - 0.12f && u < row.fall.z + 0.12f && v > row.fall.y - 0.1f && v < row.fall.w + 0.1f)
                return new How { kind = 2, crushed = 0.16f, clump = 0.9f, near = Mathf.InverseLerp(row.fall.y, row.fall.w, v) };
            bool under = Covered(_was.stands, a, b, LeftOf(a, b) + 0.05f, LeftOf(a, b) + Pitch - 0.05f, false);
            return under ? new How { kind = 0, crushed = 0.22f, clump = 0.06f } : new How { kind = 3, crushed = 0.05f, clump = 0.2f };
        }

        private bool TakeClump(int a, int b, int l, How how, Row row)
        {
            int first = how.kind == 2 ? (int)(Rnd(a, b, 621 + l) * 5.99f) : how.kind == 1 ? 1 + (int)(Rnd(a, b, 621 + l) * 9.99f) : 6 + (int)(Rnd(a, b, 621 + l) * 5.99f);
            for (int n = 0; n < Clumps.Length; n++)
            {
                int k = first + n;
                if (k >= Clumps.Length) return false;
                var c = Clumps[k];
                bool all = true;
                for (int i = 0; i < c.Length && all; i += 2)
                {
                    At(a, b, c[i], c[i + 1], out int q, out int r);
                    all = Inside(q, r) && !Past(q, r) && _free[l][Slot(q, r, 0)] && (!Cracked(q, r) || _free[l][Slot(q, r, 1)]) && WholeInWall(q, r);
                }
                if (!all) continue;
                for (int i = 0; i < c.Length; i += 2)
                {
                    At(a, b, c[i], c[i + 1], out int q, out int r);
                    _free[l][Slot(q, r, 0)] = _free[l][Slot(q, r, 1)] = false;
                }
                // the middle of the shape against that of its first brick
                var first0 = Shapes[FirstClump + k].bricks[0];
                Loose(FirstClump + k, a, b, l, -(first0.x + first0.z * 0.5f), how, row, 3, -first0.y);
                return true;
            }
            return false;
        }

        private bool WholeInWall(int a, int b)
        {
            float x0 = (LeftOf(a, b) - U0) * Us, x1 = x0 + Us * Pitch, v = b * Course - V0;
            return Mathf.Min(x0, x1) > -0.02f && Mathf.Max(x0, x1) < len + 0.02f && v > -0.02f && v + Course < height + 0.02f;
        }

        /// <summary>The brick a number of half bricks along and courses up from another one.</summary>
        private static void At(int a, int b, int dx, int dy, out int q, out int r)
        {
            r = b + dy;
            q = (2 * a + (b & 1) + dx - (r & 1)) >> 1;
        }

        /// <summary>Notes a piece where it sits in the wall, with the speed it leaves at.</summary>
        private void Loose(int shape, int a, int b, int l, float dx, How how, Row row, int salt, float dy = 0f)
        {
            var s = Shapes[shape];
            float X = LeftOf(a, b) + Pitch * 0.5f + dx, V = (b + 0.5f) * Course + dy, sign = l == 0 ? 1f : -1f;
            float t = leaves == 1 ? 0f : sign * (face - leaf * 0.5f);
            if (s.kind == 4) t = sign * (thick * 0.5f - CoatThick * 0.5f);
            if (s.kind == 3) { X += (Rnd(a, b, 631 + l) - 0.5f) * 0.16f; t += (Rnd(a, b, 632 + l) - 0.5f) * 0.05f; }
            float R(int n) => Rnd(a * 4 + salt, b, 640 + n + l * 50);
            var p = new Piece { shape = shape, coat = s.kind == 4, deep = s.kind < 3 ? leaf / LeafDeep : 1f, mass = s.mass * (s.kind < 3 ? leaf / LeafDeep : 1f) };
            p.from = World(X, V, t);
            p.fromQ = Turn(axL * Us);
            if (coat && s.kind <= 2)
            {
                float hold = how.kind == 1 ? Mathf.Lerp(0.1f, 0.7f, how.near) : how.kind == 2 ? 0.95f : 0.6f;
                if (leaves == 1) p.skin = R(12) < hold ? (byte)(R(13) < 0.5f ? 1 : 2) : (byte)0;
                else if (R(12) < hold) p.skin = (byte)((sign > 0f) == FrontIsZ ? 1 : 2);
            }
            float u = (X - U0) * Us, v = V - V0, away = row.side, up, along, pace;
            switch (how.kind)
            {
                case 1:
                {
                    // most of it with the blast; from the side that faced it a part is thrown back
                    bool faced = l == (row.side > 0 ? 1 : 0);
                    bool back = R(0) < (faced ? 0.46f : 0.10f);
                    if (back) away = -away;
                    pace = back ? Mathf.Lerp(3.2f, 0.9f, how.near) : Mathf.Lerp(7.5f, 1.3f, how.near);
                    pace *= 0.45f + 1.0f * R(1) * R(1) + 0.25f * R(2);
                    if (s.kind == 2) pace *= 0.62f;
                    Vector2 d = new Vector2(u - row.hole.x, v - row.hole.y) / Mathf.Max(0.1f, row.hole.z);
                    along = d.x * 1.3f + (R(3) - 0.5f) * 1.6f;
                    up = Mathf.Lerp(1.9f, 0.1f, how.near) * R(4) + d.y * 0.8f;
                    p.t0 = 0.02f * R(5);
                    break;
                }
                case 2:
                    away = -away;
                    pace = Mathf.Lerp(0.15f, 0.9f, how.near);
                    along = 0f; up = 0f;
                    break;
                case 0:
                    pace = 0.9f + 1.9f * R(1);
                    if (R(0) < 0.2f) { away = -away; pace *= 0.6f; }
                    along = (R(3) - 0.5f) * 1.1f;
                    up = 0.5f * R(4);
                    break;
                default:
                    away = R(0) < 0.5f ? 1f : -1f;
                    pace = 0.35f + 0.6f * R(1);
                    along = (R(3) - 0.5f) * 0.5f;
                    up = 0f;
                    p.t0 = 0.05f * R(5);
                    break;
            }
            p.v1 = axT * (away * pace) + axL * along + Vector3.up * up;
            // for the sections of a fall: which way, and how high it sat
            p.gw = how.kind == 2 ? away : 0f;
            p.angle = R(6);
            p.axis = new Vector3(R(7), R(8), R(9));
            p.t3 = u;
            p.t2 = v;
            _out.Add(p);
        }

        /// <summary>The wall's front lies on the pieces' own +z.</summary>
        private bool FrontIsZ => Vector3.Dot(Turn(axL * Us) * new Vector3(0f, 0f, 1f), axT) > 0f;

        /// <summary>The turn of a piece in the wall: its length along <paramref name="x"/>, upright.</summary>
        private static Quaternion Turn(Vector3 x)
        {
            Vector3 f = Vector3.Cross(x, Vector3.up);
            float yaw = Mathf.Atan2(f.x, f.z) * 0.5f;
            return new Quaternion(0f, Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
        }

        internal static Quaternion About(Vector3 axis, float radians)
        {
            float s = Mathf.Sin(radians * 0.5f);
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, Mathf.Cos(radians * 0.5f));
        }

        // ------------------------------------------------------------------------------------------------ parts of a wall that come down in one

        private sealed class Section { public float mass, u0 = 1e9f, u1 = -1e9f, v0 = 1e9f, v1 = -1e9f; public readonly List<int> own = new List<int>(); }
        private readonly Dictionary<int, Section> _sections = new Dictionary<int, Section>();

        /// <summary>
        /// What falls comes down in parts of about 1.1 by 0.8 m that drop and tip out; where a part meets the ground it breaks into its
        /// clumps and bricks, and those go on by themselves.
        /// </summary>
        private void Sections(Row row)
        {
            _sections.Clear();
            for (int i = 0; i < _out.Count; i++)
            {
                var p = _out[i];
                if (p.gw == 0f) continue;
                int r = Mathf.FloorToInt((p.t2 - row.fall.y) / 0.8f + 0.25f * (Rnd(i, 7, 701) - 0.5f)), c = Mathf.FloorToInt(p.t3 / 1.1f + 0.4f * (r & 1) + 0.12f * (Rnd(i, 7, 702) - 0.5f));
                int key = r * 4096 + c + 100;
                if (!_sections.TryGetValue(key, out var s)) _sections[key] = s = new Section();
                s.mass += p.mass;
                s.u0 = Mathf.Min(s.u0, p.t3); s.u1 = Mathf.Max(s.u1, p.t3);
                s.v0 = Mathf.Min(s.v0, p.t2); s.v1 = Mathf.Max(s.v1, p.t2);
                s.own.Add(i);
            }
            foreach (var kv in _sections)
            {
                var s = kv.Value;
                int key = kv.Key, r = key / 4096;
                float R(int n) => Rnd(key, 3, 710 + n);
                float away = _out[s.own[0]].gw * (R(9) < 0.3f ? -1f : 1f), high = Mathf.InverseLerp(row.fall.y, row.fall.w, (s.v0 + s.v1) * 0.5f);
                Vector3 pivot = foot + axL * ((s.u0 + s.u1) * 0.5f) + Vector3.up * s.v0;
                Vector3 v = axT * (away * Mathf.Lerp(0.25f, 1.1f, high) * (0.7f + 0.6f * R(0))) + Vector3.down * (0.2f + 0.4f * R(1)) + axL * ((R(2) - 0.5f) * 0.5f);
                float w = away * (0.35f + 1.3f * R(3)) * Mathf.Lerp(0.6f, 1.2f, high), t0 = 0.05f * R(4) + 0.04f * r;
                // a turn about the wall's length that takes the top out over the side it falls to
                float sense = Vector3.Dot(Vector3.Cross(axL, Vector3.up), axT) > 0f ? 1f : -1f;
                w *= sense;
                float t = 0f;
                for (; t < 2.2f; t += 1f / 120f)
                {
                    Quaternion q = About(axL, w * t);
                    Vector3 at = pivot + v * t + Vector3.down * (0.5f * Gravity * t * t);
                    bool hit = false;
                    for (int c = 0; c < 6 && !hit; c++)
                    {
                        Vector3 e = axL * ((c % 3 - 1) * 0.5f * (s.u1 - s.u0)) + Vector3.up * (c < 3 ? 0f : s.v1 - s.v0) + axT * (away * thick * 0.4f);
                        Vector3 x = at + q * e;
                        Vector2 g = OnGround(x);
                        float h = GroundAt(g.x, g.y);
                        // over its own wall's foot the ground beside it counts
                        if (h >= Blocked) h = Mathf.Abs(g.y) < thick ? 0f : GroundAt(g.x, away * thick);
                        hit = h < Blocked && x.y - foot.y < h + 0.04f;
                    }
                    if (hit) break;
                }
                foreach (int i in s.own)
                {
                    var p = _out[i];
                    p.t0 = t0;
                    p.tg = t;
                    p.gv = v;
                    p.gw = w;
                    p.pivot = pivot;
                    p.groupMass = s.mass;
                    // what it leaves the section with: less than the section had, and its own way
                    SectionPose(p, t, out p.at, out p.atQ);
                    Vector3 sv = v + Vector3.down * (Gravity * t) + Vector3.Cross(axL * w, p.at - (pivot + v * t + Vector3.down * (0.5f * Gravity * t * t)));
                    p.v1 = new Vector3(sv.x * 0.8f, sv.y * 0.55f, sv.z * 0.8f) + axT * ((p.axis.x - 0.35f) * away * 1.9f) + axL * ((p.axis.y - 0.5f) * 1.6f) + Vector3.up * (p.axis.z * 0.7f);
                    _out[i] = p;
                }
            }
        }

        private void SectionPose(in Piece p, float t, out Vector3 at, out Quaternion q)
        {
            Quaternion w = About(axL, p.gw * t);
            at = p.pivot + p.gv * t + Vector3.down * (0.5f * Gravity * t * t) + w * (p.from - p.pivot);
            q = w * p.fromQ;
        }

        // ------------------------------------------------------------------------------------------------ down, and to rest

        private void Launch(ref Piece p)
        {
            if (p.tg <= 0f)
            {
                p.at = p.from;
                p.atQ = p.fromQ;
                p.gw = 0f;
                // it must be out of the wall before it has dropped to the bricks under it
                Vector2 g = OnGround(p.at);
                float w = Vector3.Dot(p.v1, axT);
                if (Mathf.Abs(g.y) < thick * 0.5f + 0.1f && Mathf.Abs(w) < 0.55f) p.v1 += axT * ((w < 0f ? -0.55f : 0.55f) - w);
            }
            // time to about the ground
            float drop = Mathf.Max(0.02f, p.at.y - foot.y - 0.06f), vy = p.v1.y;
            p.t1 = (vy + Mathf.Sqrt(vy * vy + 2f * Gravity * drop)) / Gravity;
        }

        private readonly List<Vector4> _feet = new List<Vector4>(16), _lay = new List<Vector4>(8);

        private bool OnFeet(float x, float z)
        {
            for (int n = 0; n < _feet.Count; n++)
                if (Mathf.Abs(x - _feet[n].x) <= _feet[n].z + 0.008f && Mathf.Abs(z - _feet[n].y) <= _feet[n].w + 0.008f) return true;
            return false;
        }

        private bool LayDown(ref Piece p, int no, bool turned)
        {
            var s = Shapes[p.shape];
            int ra = no * 3 + (int)(p.t3 * 50f), rb = (int)(p.t2 * 50f);
            float R(int n) => Rnd(ra, rb, 800 + n);
            Vector2 start = OnGround(p.at), speed = new Vector2(Vector3.Dot(p.v1, axL), Vector3.Dot(p.v1, axT));
            if (turned) speed.y *= -0.6f;
            float side = speed.y >= 0f ? 1f : -1f;
            // the way out, up to the first thing in it
            Vector2 land = start + speed * p.t1;
            float edge = thick * 0.5f + 0.05f + s.half.y;
            int steps = Mathf.CeilToInt((land - start).magnitude / 0.05f);
            Vector2 good = new Vector2(Mathf.Clamp(start.x, -Beside + 0.3f, len + Beside - 0.3f), side * edge);
            if (GroundAt(good.x, good.y) >= Blocked) good.x = Mathf.Clamp(good.x, 0.2f, Mathf.Max(0.2f, len - 0.2f));
            if (GroundAt(good.x, good.y) >= Blocked) return false;
            for (int i = 0; i <= steps; i++)
            {
                Vector2 q = Vector2.Lerp(start, land, steps == 0 ? 1f : i / (float)steps);
                if (Mathf.Abs(q.y) < edge) continue;
                float h = GroundAt(q.x, q.y);
                if (h >= Blocked) break;
                good = q;
            }
            land = good;
            float impact = Mathf.Sqrt(Mathf.Max(0f, p.v1.y * p.v1.y + 2f * Gravity * Mathf.Max(0f, p.at.y - foot.y)));
            // it hops and slides on, less in a heap than on the floor
            float bare = Mathf.Clamp01(1f - (GroundAt(land.x, land.y) - 0.02f) / 0.12f);
            float hop = 2f * 0.17f * impact / Gravity * (s.kind == 3 ? 1.5f : 1f);
            Vector2 on = speed * (hop * 0.55f + 0.05f) * (0.35f + 0.65f * bare) * (0.6f + 0.8f * R(1)) + new Vector2(R(2) - 0.5f, (R(3) - 0.4f) * side) * 0.10f;
            Vector2 at = land;
            for (int i = 1; i <= 8; i++)
            {
                Vector2 q = land + on * (i / 8f);
                if (GroundAt(q.x, q.y) >= Blocked) break;
                at = q;
            }

            // how it lies: bricks mostly on their bed or their long side, clumps on the face
            float yaw = R(4) * 6.2832f, pick = R(5);
            bool onFace = s.kind == 2 || s.kind == 4 || pick > 0.62f;
            float hz = s.half.z * p.deep, tall = onFace ? hz : s.half.y;
            _feet.Clear();
            if (onFace)
                for (int i = 0; i < s.bricks.Length; i++) _feet.Add(new Vector4(s.bricks[i].x + s.bricks[i].z * 0.5f, s.bricks[i].y, s.bricks[i].z * 0.5f, s.kind == 2 ? Course * 0.5f : s.half.y));
            else _feet.Add(new Vector4(0f, 0f, s.half.x, hz));
            float reach = 0f;
            foreach (var f in _feet) reach = Mathf.Max(reach, new Vector2(Mathf.Abs(f.x) + f.z, Mathf.Abs(f.y) + f.w).magnitude);

            float sx = 0f, sy = 0f, y = 0f;
            bool lies = false;
            int slides = 0;
            for (int n = 0; n < 60 && !lies; n++)
            {
                // down the slope of the heap to where it is flat enough to stay
                for (; slides < 90 && Downhill(at, yaw, HeapSteep, out Vector2 lower); slides++) at = lower;
                if (!Under(at, yaw, reach))
                {
                    // part of it would be in the wall or another thing: a little further out, and turned along it
                    at.y += side * 0.03f;
                    if (n > 5) yaw += 0.5f;
                    if (n > 12) at.x += (len * 0.5f - at.x) * 0.08f;
                    continue;
                }
                y = Lowest(7, out sx, out sy);
                float slope = Mathf.Sqrt(sx * sx + sy * sy), tip = 0f;
                foreach (var f in _feet) tip = Mathf.Max(tip, Mathf.Abs(sx * f.x) + Mathf.Abs(sx) * f.z + Mathf.Abs(sy * f.y) + Mathf.Abs(sy) * f.w);
                bool tooHigh = y + tip + 2f * tall > Mathf.Min(FloorAt(at.x, at.y), 1e3f) + HeapHigh;
                if (slope < 0.45f && !tooHigh) { lies = true; break; }
                float cy = Mathf.Cos(yaw), si = Mathf.Sin(yaw);
                Vector2 go = slope > 0.05f ? new Vector2(-(sx * cy - sy * si), -(sx * si + sy * cy)) / slope : new Vector2(R(9) - 0.5f, side);
                // a full heap: on to its edge
                if (tooHigh || n > 14) go.y += side * 0.7f;
                Vector2 next = at + go * (tooHigh ? 0.12f : 0.07f);
                at = GroundAt(next.x, next.y) >= Blocked ? at + new Vector2(0f, side * 0.06f) : next;
            }
            if (!lies || !Under(at, yaw, reach)) return false;
            y = Lowest(11, out sx, out sy);
            // tilted it covers less ground than flat: again with the feet it has then, or it would rest on what lies beyond its ends
            int flat = _feet.Count;
            for (int n = 0; n < 2 && sx * sx + sy * sy > 0.02f; n++)
            {
                float kx = 1f / Mathf.Sqrt(1f + sx * sx), ky = 1f / Mathf.Sqrt(1f + sy * sy);
                for (int i = 0; i < flat; i++) { var f = _feet[i]; _feet.Add(new Vector4(f.x * kx, f.y * ky, f.z * kx, f.w * ky)); }
                _lay.Clear();
                for (int i = 0; i < flat; i++) _lay.Add(_feet[i]);
                _feet.RemoveRange(0, flat);
                bool free = Under(at, yaw, reach);
                if (free) y = Lowest(11, out sx, out sy);
                _feet.Clear();
                _feet.AddRange(_lay);
                if (!free) break;
            }
            if (sx * sx + sy * sy > MostTilt * MostTilt) return false;

            float g1 = GroundAt(land.x, land.y);
            // the heap grows by it: its top where that is over the cell, or its side
            float up = Mathf.Sqrt(1f + sx * sx + sy * sy), top = 2f * tall * up, lean = 2f * tall / up, lx = Mathf.Sqrt(1f + sx * sx), ly = Mathf.Sqrt(1f + sy * sy);
            Cells(at, yaw, reach + lean, Mathf.Min(0.06f, lean * Mathf.Max(Mathf.Abs(sx), Mathf.Abs(sy))));
            for (int i = 0; i < _cells.Count; i++)
            {
                int cell = _cells[i];
                Vector2 q = _cellAt[i];
                bool over = OnFeet((q.x + sx * lean) * lx, (q.y + sy * lean) * ly);
                if (!over && !OnFeet(q.x * lx, q.y * ly)) continue;
                float h = y + sx * q.x + sy * q.y + (over ? top : top * 0.5f);
                if (h > _ground[cell] || _ground[cell] >= Blocked) _ground[cell] = h;
            }

            float c1 = Mathf.Cos(yaw), s1 = Mathf.Sin(yaw);
            Vector3 dx = axL * c1 + axT * s1, dz = axT * c1 - axL * s1;
            Vector3 X = (dx + Vector3.up * sx).normalized, nor = Vector3.Cross(dz + Vector3.up * sy, dx + Vector3.up * sx);
            nor = (nor.y < 0f ? -nor : nor).normalized;
            Vector3 Z = Vector3.Cross(X, nor);
            if (Vector3.Dot(Z, dz) < 0f) Z = -Z;
            // foot (x, z) of the plane is (length, height) of a piece on its face, (length, depth) of one on its bed
            bool flip = R(6) < 0.5f;
            Vector3 zAxis, yAxis;
            if (onFace)
            {
                // its own y must be Z, its own z up or down: whichever keeps the three right-handed for Unity
                yAxis = Z;
                zAxis = Vector3.Cross(X, yAxis);
            }
            else
            {
                yAxis = flip ? -nor : nor;
                zAxis = Vector3.Cross(X, yAxis);
            }
            p.toQ = From(X, yAxis, zAxis);
            p.to = World(at, y) + nor * tall;

            // the arcs: down, a hop, a smaller one, and still
            Vector3 b1 = World(land, 0f);
            b1.y = Mathf.Max(p.to.y, foot.y + (g1 >= Blocked ? 0f : g1) + tall * 0.8f);
            float vy = p.v1.y, high = p.at.y - b1.y;
            p.t1 = high > 0.01f || vy > 0.5f ? (vy + Mathf.Sqrt(Mathf.Max(0.01f, vy * vy + 2f * Gravity * Mathf.Max(0f, high)))) / Gravity : 0.09f;
            p.t1 = Mathf.Max(0.06f, p.t1);
            p.v1 = Arc(p.at, b1, p.t1);
            Vector3 b2 = Vector3.Lerp(b1, p.to, 0.8f);
            b2.y = p.to.y;
            float T2 = Mathf.Max(Mathf.Clamp(hop, 0.07f, 0.42f), Mathf.Min(0.7f, (at - land).magnitude / 2.4f)), T3 = Mathf.Min(0.2f, T2 * 0.42f);
            p.b1 = b1;
            p.b2 = b2;
            p.v2 = Arc(b1, b2, T2);
            p.v3 = Arc(b2, p.to, T3);
            p.t2 = p.t1 + T2;
            p.t3 = p.t2 + T3;

            Quaternion turn = p.toQ * new Quaternion(-p.atQ.x, -p.atQ.y, -p.atQ.z, p.atQ.w);
            if (turn.w < 0f) turn = new Quaternion(-turn.x, -turn.y, -turn.z, -turn.w);
            var ax = new Vector3(turn.x, turn.y, turn.z);
            p.angle = 2f * Mathf.Atan2(ax.magnitude, turn.w);
            p.axis = ax.sqrMagnitude > 1e-9f ? ax.normalized : Vector3.up;
            // the faster it flew the more it turned over
            int more = Mathf.FloorToInt((speed.magnitude * 0.22f + impact * 0.05f) * (s.kind == 2 ? 0.45f : 1f) * R(7) * p.t1 * 2.2f + 0.3f);
            if (more > 0) p.angle += (R(8) < 0.5f ? -1f : 1f) * 6.2831853f * Mathf.Min(more, 3);
            return true;
        }

        private static Vector3 Arc(Vector3 a, Vector3 b, float t) => (b - a) / t + Vector3.up * (0.5f * Gravity * t);

        /// <summary>A turn whose x, y and z axes are these.</summary>
        internal static Quaternion From(Vector3 x, Vector3 y, Vector3 z)
        {
            float tr = x.x + y.y + z.z, s;
            Quaternion q;
            if (tr > 0f) { s = Mathf.Sqrt(tr + 1f) * 2f; q = new Quaternion((y.z - z.y) / s, (z.x - x.z) / s, (x.y - y.x) / s, 0.25f * s); }
            else if (x.x > y.y && x.x > z.z) { s = Mathf.Sqrt(1f + x.x - y.y - z.z) * 2f; q = new Quaternion(0.25f * s, (y.x + x.y) / s, (z.x + x.z) / s, (y.z - z.y) / s); }
            else if (y.y > z.z) { s = Mathf.Sqrt(1f + y.y - x.x - z.z) * 2f; q = new Quaternion((y.x + x.y) / s, 0.25f * s, (z.y + y.z) / s, (z.x - x.z) / s); }
            else { s = Mathf.Sqrt(1f + z.z - x.x - y.y) * 2f; q = new Quaternion((z.x + x.z) / s, (z.y + y.z) / s, 0.25f * s, (x.y - y.x) / s); }
            return q;
        }

        private readonly List<int> _cells = new List<int>(256);
        private readonly List<Vector2> _cellAt = new List<Vector2>(256);

        /// <summary>The cells of the ground under the feet, with their places from the middle, along and across the piece.</summary>
        private void Cells(Vector2 at, float yaw, float reach, float wider)
        {
            _cells.Clear();
            _cellAt.Clear();
            int i0 = Mathf.Max(0, Mathf.FloorToInt((at.x - reach + Beside) / G)), i1 = Mathf.Min(_gu - 1, Mathf.FloorToInt((at.x + reach + Beside) / G));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((at.y - reach + Away) / G)), j1 = Mathf.Min(_gw - 1, Mathf.FloorToInt((at.y + reach + Away) / G));
            float c = Mathf.Cos(yaw), s = Mathf.Sin(yaw);
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    float u = (i + 0.5f) * G - Beside - at.x, w = (j + 0.5f) * G - Away - at.y, x = u * c + w * s, z = w * c - u * s;
                    for (int n = 0; n < _feet.Count; n++)
                    {
                        var f = _feet[n];
                        if (Mathf.Abs(x - f.x) > f.z + wider || Mathf.Abs(z - f.y) > f.w + wider) continue;
                        _cells.Add(j * _gu + i);
                        _cellAt.Add(new Vector2(x, z));
                        break;
                    }
                }
        }

        private float[] _ux = new float[256], _uy = new float[256], _uh = new float[256];
        private int _un;
        private readonly Dictionary<int, int> _block = new Dictionary<int, int>();

        /// <summary>Collects the heights under the piece, of every four cells the highest; false when something stands there or the ground ends.</summary>
        private bool Under(Vector2 at, float yaw, float reach)
        {
            _un = 0;
            if (at.x - reach < -Beside || at.x + reach > len + Beside || Mathf.Abs(at.y) + reach > Away) return false;
            Cells(at, yaw, reach, 0.008f);
            if (_ux.Length < _cells.Count) { _ux = new float[_cells.Count]; _uy = new float[_cells.Count]; _uh = new float[_cells.Count]; }
            _block.Clear();
            for (int i = 0; i < _cells.Count; i++)
            {
                int cell = _cells[i];
                float h = _ground[cell];
                if (h >= Blocked) return false;
                int key = (cell / _gu >> 1) * 8192 + (cell % _gu >> 1);
                if (_cells.Count < 40) { Keep(_un++, i, h); continue; }
                if (!_block.TryGetValue(key, out int n)) { _block[key] = _un; Keep(_un++, i, h); }
                else if (h > _uh[n]) Keep(n, i, h);
            }
            return _un > 0;
        }

        private void Keep(int n, int i, float h) { _ux[n] = _cellAt[i].x; _uy[n] = _cellAt[i].y; _uh[n] = h; }

        private float Over(float sx, float sy)
        {
            float m = -1e9f;
            for (int i = 0; i < _un; i++) { float h = _uh[i] - sx * _ux[i] - sy * _uy[i]; if (h > m) m = h; }
            return m;
        }

        private const float Golden = 0.618034f, Steepest = 1.3f;

        private float LowestY(float sx, int steps, out float sy)
        {
            float lo = -Steepest, hi = Steepest, a = hi - (hi - lo) * Golden, b = lo + (hi - lo) * Golden, fa = Over(sx, a), fb = Over(sx, b);
            for (int k = 0; k < steps; k++)
            {
                if (fa <= fb) { hi = b; b = a; fb = fa; a = hi - (hi - lo) * Golden; fa = Over(sx, a); }
                else { lo = a; a = b; fa = fb; b = lo + (hi - lo) * Golden; fb = Over(sx, b); }
            }
            sy = (lo + hi) * 0.5f;
            return Mathf.Min(fa, fb);
        }

        /// <summary>The plane over all heights whose middle is lowest: how a stiff thing comes to rest on them.</summary>
        private float Lowest(int steps, out float sx, out float sy)
        {
            float first = _uh[0];
            bool flat = true;
            for (int i = 1; i < _un && flat; i++) flat = Mathf.Abs(_uh[i] - first) < 1e-4f;
            if (flat) { sx = sy = 0f; return first; }
            float lo = -Steepest, hi = Steepest, a = hi - (hi - lo) * Golden, b = lo + (hi - lo) * Golden, fa = LowestY(a, steps, out _), fb = LowestY(b, steps, out _);
            for (int k = 0; k < steps; k++)
            {
                if (fa <= fb) { hi = b; b = a; fb = fa; a = hi - (hi - lo) * Golden; fa = LowestY(a, steps, out _); }
                else { lo = a; a = b; fa = fb; b = lo + (hi - lo) * Golden; fb = LowestY(b, steps, out _); }
            }
            sx = (lo + hi) * 0.5f;
            LowestY(sx, steps, out sy);
            return Over(sx, sy);
        }

        // ------------------------------------------------------------------------------------------------ in the air

        /// <summary>Where a piece is so many seconds after its row; false once it lies still.</summary>
        public bool Pose(in Piece p, float t, out Vector3 at, out Quaternion q)
        {
            t -= p.t0;
            if (t <= 0f) { at = p.from; q = p.fromQ; return true; }
            if (t < p.tg) { SectionPose(p, t, out at, out q); return true; }
            t -= p.tg;
            if (t >= p.t3) { at = p.to; q = p.toQ; return false; }
            Vector3 b, v;
            float s;
            if (t < p.t1) { b = p.at; v = p.v1; s = t; }
            else if (t < p.t2) { b = p.b1; v = p.v2; s = t - p.t1; }
            else { b = p.b2; v = p.v3; s = t - p.t2; }
            at = b + v * s + Vector3.down * (0.5f * Gravity * s * s);
            // most of the turning in the air, the last of it dies out in the hops
            float a = t / p.t3, first = p.t1 / p.t3, k = p.ends ? a : a < first ? a / first * 0.8f : 0.8f + 0.2f * (1f - (1f - (a - first) / (1f - first)) * (1f - (a - first) / (1f - first)));
            q = About(p.axis, p.angle * k) * p.atQ;
            return true;
        }

        // ------------------------------------------------------------------------------------------------ what comes loose afterwards

        /// <summary>
        /// Bricks that nothing carries any more, course by course upwards: with most of the bed under a brick gone it drops, unless the
        /// mortar holds it, so what stays over a hole steps in from both sides like an arch. Single bricks on the rim lose their hold too.
        /// Gives (cell, seconds) for the wall to let go later, in at most six moments between 0.2 and 2 s.
        /// </summary>
        public void Unheld(bool[] solid, int rowNo, List<(float t, int cell)> into)
        {
            into.Clear();
            _is ??= NewState();
            StandingOf(solid, _is);
            var on = _is.stands;
            int found = 0;
            for (int b = _b0 + 1; b < _b0 + _rows; b++)
                for (int a = _a0; a < _a0 + _cols; a++)
                    for (int p = 0; p < (Cracked(a, b) ? 2 : 1); p++)
                    {
                        int s = Slot(a, b, p);
                        if (_cellsIn[s] == 0 || !on[s] || b * Course - V0 < 0.02f) continue;
                        float l = LeftOf(a, b), m = Cracked(a, b) ? l + CrackAt(a, b, 0.5f) * Pitch : l + Pitch, x0 = p == 0 ? l : m, x1 = p == 0 ? m : l + Pitch;
                        // a cracked brick still acts as one while both halves are there
                        if (Cracked(a, b) && on[s ^ 1]) { x0 = l; x1 = l + Pitch; }
                        float held = Held(on, a, b, x0, x1) / (x1 - x0);
                        if (held > 0.34f) continue;
                        bool lone = Up(on, a - 1, b, 1) && Up(on, a + 1, b, 0) && (p == 0 || on[s ^ 1]) && Covered(on, a, b, l, l + Pitch, true);
                        float goes = lone ? 0.35f : 0.88f;
                        if (Rnd(a, b, 901) > goes) continue;
                        on[s] = false;
                        if (Cracked(a, b) && on[s ^ 1]) on[s ^ 1] = false;
                        found++;
                        if (found > 70) return;
                        // the lowest first; one after the other
                        float t = 0.2f + 0.3f * Mathf.Min(5, Mathf.FloorToInt((b - _b0) % 7 * 0.45f + Rnd(a, b, 902) * 3.2f));
                        Give(a, b, t, solid, into);
                    }
            // a brick or two at the foot and the sides of the break that lost its neighbours
            if (found == 0) return;
            for (int b = _b0; b < _b0 + _rows; b++)
                for (int a = _a0; a < _a0 + _cols; a++)
                {
                    int s = Slot(a, b, 0);
                    if (!on[s] || Past(a, b) || Rnd(a, b, 903) > 0.14f) continue;
                    if (Up(on, a - 1, b, 1) && Up(on, a + 1, b, 0) || Covered(on, a, b, LeftOf(a, b), LeftOf(a, b) + Pitch, true)) continue;
                    Give(a, b, 0.5f + 0.3f * Mathf.Floor(Rnd(a, b, 904) * 5f), solid, into);
                }
        }

        private void Give(int a, int b, float t, bool[] solid, List<(float t, int cell)> into)
        {
            float x0 = (LeftOf(a, b) - U0) * Us, x1 = x0 + Us * Pitch, v = b * Course - V0;
            int i0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(x0, x1) / cu)), i1 = Mathf.Min(nu - 1, Mathf.FloorToInt(Mathf.Max(x0, x1) / cu));
            int j0 = Mathf.Max(0, Mathf.FloorToInt(v / cv)), j1 = Mathf.Min(nv - 1, Mathf.FloorToInt((v + Course) / cv)), s = Slot(a, b, 0);
            for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) if (solid[j * nu + i] && (_cellSlot[j * nu + i] | 1) == (s | 1)) into.Add((t, j * nu + i));
        }

        /// <summary>How much of the bed under a stretch of a course stands (metres).</summary>
        private float Held(bool[] on, int a, int b, float x0, float x1)
        {
            int r = b - 1;
            if (r < _b0) return x1 - x0;
            float sum = 0f;
            int first = (b & 1) == 0 ? a - 1 : a;
            for (int q = first; q <= first + 1; q++)
            {
                float l = LeftOf(q, r), m = Cracked(q, r) ? l + CrackAt(q, r, 1f) * Pitch : l + Pitch;
                if (Up(on, q, r, 0)) sum += Mathf.Max(0f, Mathf.Min(x1, m) - Mathf.Max(x0, l));
                if (Cracked(q, r) && Up(on, q, r, 1)) sum += Mathf.Max(0f, Mathf.Min(x1, l + Pitch) - Mathf.Max(x0, m));
            }
            return sum;
        }
    }
}
