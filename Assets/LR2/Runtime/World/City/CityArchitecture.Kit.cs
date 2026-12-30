using System;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>The facade kit: a front is bays by storeys; every bay of a storey is wall pieces round recessed windows, and has a state (whole,
    /// taped and boarded, burnt, under soot, shot at, torn open). True sizes: storey 3.2 to 4 m, window 1.0 to 1.2 by 1.7 to 2 m.</summary>
    public static partial class CityArchitecture
    {
        internal const string Brick = "Brick", BrickDark = "BrickDark", Limestone = "Limestone", Brownstone = "Brownstone", Concrete = "Concrete", MetalDark = "MetalDark",
            MetalRust = "MetalRust", Wood = "Wood", Tin = "Tin", Rubble = "Rubble", Plaster = "Plaster", Tile = "Tile";

        internal enum State : byte { Whole, Worn, Smoked, Shot, Burnt, Sooted, Open, Blaze }

        /// <summary>One front, looked at from outside: x to the right, y up (absolute height), d outwards.</summary>
        internal readonly struct Face
        {
            public readonly Vector3 o, r, n; public readonly float width;
            public Face(Vector3 o, Vector3 r, Vector3 n, float width) { this.o = o; this.r = r; this.n = n; this.width = width; }
            public Vector3 P(float x, float y, float d) => new Vector3(o.x + r.x * x + n.x * d, y, o.z + r.z * x + n.z * d);
            /// <summary>Side of a rectangle: 0 south, 1 east, 2 north, 3 west.</summary>
            public static Face Of(float x0, float z0, float x1, float z1, int side)
            {
                switch (side)
                {
                    case 0: return new Face(new Vector3(x0, 0, z0), Vector3.right, Vector3.back, x1 - x0);
                    case 1: return new Face(new Vector3(x1, 0, z0), Vector3.forward, Vector3.right, z1 - z0);
                    case 2: return new Face(new Vector3(x1, 0, z1), Vector3.left, Vector3.forward, x1 - x0);
                    default: return new Face(new Vector3(x0, 0, z1), Vector3.back, Vector3.left, z1 - z0);
                }
            }
        }

        internal sealed class Style
        {
            public string name, wall = Brick, trim = Limestone, basis = Limestone, spandrel, frame = MetalDark;
            public float bay = 3f, floor = 3.5f, w = 1.1f, h = 1.8f, sill = 0.9f, gap = 0.3f, recess = 0.22f, deep, corner = 0.7f, cornice = 0.5f;
            public int n = 1, belt;
            public bool modern, lintel, curtain, fireEscape, steps, arches;
            /// <summary>Share of taped, boarded and broken windows; mean number of burnt places per 100 bays; torn open places.</summary>
            public float worn = 0.36f, burn = 1.5f, open = 0.4f;
        }

        // What stands in midtown: loft buildings of limestone, buff and brown set-back towers, brick tenements, deco piers, bronze and glass slabs,
        // white brick of the sixties, concrete grids.
        internal static readonly Style Loft = new Style { name = "loft", wall = Limestone, bay = 3.7f, floor = 3.9f, w = 1.2f, h = 2.2f, sill = 0.8f, n = 2, gap = 0.4f, recess = 0.3f, belt = 4, cornice = 1.1f };
        internal static readonly Style Tenement = new Style { name = "tenement", wall = Brick, trim = Limestone, bay = 2.5f, floor = 3.2f, w = 1.0f, h = 1.75f, sill = 0.8f, lintel = true, cornice = 0.7f, fireEscape = true, belt = 0 };
        internal static readonly Style Buffs = new Style { name = "buff", wall = CityMaterials.Buff, bay = 3.6f, floor = 3.5f, w = 1.1f, h = 1.85f, n = 2, gap = 0.35f, steps = true, belt = 9, cornice = 0.35f, deep = 0.12f, spandrel = CityMaterials.Buff };
        internal static readonly Style Browns = new Style { name = "brown", wall = BrickDark, trim = Limestone, bay = 2.9f, floor = 3.4f, w = 1.1f, h = 1.8f, lintel = true, steps = true, belt = 6, cornice = 0.4f };
        internal static readonly Style Deco = new Style { name = "deco", wall = Limestone, trim = Limestone, bay = 3.0f, floor = 3.6f, w = 1.35f, h = 2.0f, n = 1, deep = 0.45f, spandrel = CityMaterials.Bronze, recess = 0.14f, steps = true, cornice = 0.25f, corner = 1.6f };
        internal static readonly Style Reds = new Style { name = "red", wall = Brick, trim = Limestone, bay = 3.4f, floor = 3.4f, w = 1.05f, h = 1.8f, n = 2, gap = 0.45f, lintel = true, steps = true, belt = 8, cornice = 0.5f };
        internal static readonly Style Sixties = new Style { name = "white", wall = CityMaterials.White, trim = CityMaterials.White, basis = CityMaterials.Bronze, bay = 4.4f, floor = 3.0f, w = 1.25f, h = 1.55f, n = 3, gap = 0.04f, recess = 0.12f, modern = true, cornice = 0.05f, corner = 0.4f, steps = true };
        internal static readonly Style Grid = new Style { name = "grid", wall = Concrete, trim = Concrete, basis = Concrete, bay = 3f, floor = 3.7f, w = 1.15f, h = 2.7f, n = 2, gap = 0.05f, sill = 0.45f, recess = 0.6f, modern = true, cornice = 0.05f, corner = 0.4f };
        internal static readonly Style Slab = new Style { name = "slab", curtain = true, wall = CityMaterials.Bronze, basis = CityMaterials.Bronze, spandrel = MetalDark, bay = 1.55f, floor = 3.9f, modern = true, corner = 0f, cornice = 0.05f, burn = 0.5f };
        internal static readonly Style Pale = new Style { name = "pale", curtain = true, wall = CityMaterials.PaintWhite, basis = Limestone, spandrel = CityMaterials.Green, bay = 1.55f, floor = 3.8f, modern = true, corner = 0f, cornice = 0.05f, burn = 0.5f };

        // ------------------------------------------------------------------------------------------------ small pieces on a front

        private static CityShell s;

        /// <summary>The piece of dirt that belongs to a bay.</summary>
        private struct Dirt
        {
            public int cell; public float x, y, w, h;
            public Dirt(int cell, float x, float y, float w, float h) { this.cell = cell; this.x = x; this.y = y; this.w = w; this.h = h; }
            public Vector2 At(float px, float py) => CityShell.Cell(cell, (px - x) / w, (py - y) / h);
        }
        private static Dirt All(int cell) => new Dirt(cell, 0f, 0f, 50f, 50f);

        /// <summary>A piece of the front at depth d.</summary>
        private static void Front(in Face f, string mat, float x0, float y0, float x1, float y1, float d, in Dirt q)
        {
            if (x1 - x0 < 0.004f || y1 - y0 < 0.004f) return;
            float k = f.o.x * 0.31f + f.o.z * 0.17f;
            s.Quad(mat, f.P(x0, y0, d), f.P(x0, y1, d), f.P(x1, y1, d), f.P(x1, y0, d), f.n, f.r,
                new Vector2(x0 + k, y0), new Vector2(x0 + k, y1), new Vector2(x1 + k, y1), new Vector2(x1 + k, y0), q.At(x0, y0), q.At(x0, y1), q.At(x1, y1), q.At(x1, y0));
        }
        /// <summary>A cheek at x between the depths a and b (a the outer), facing right or left.</summary>
        private static void Cheek(in Face f, string mat, float x, float y0, float y1, float a, float b, bool right, in Dirt q)
        {
            Vector3 n = right ? f.r : -f.r, t = right ? -f.n : f.n;
            float l = right ? a : b, r = right ? b : a;
            s.Quad(mat, f.P(x, y0, l), f.P(x, y1, l), f.P(x, y1, r), f.P(x, y0, r), n, t, new Vector2(-l, y0), new Vector2(-l, y1), new Vector2(-r, y1), new Vector2(-r, y0),
                q.At(x, y0), q.At(x, y1), q.At(x, y1), q.At(x, y0));
        }
        /// <summary>A level piece at y between the depths a (outer) and b, seen from above or from below.</summary>
        private static void Level(in Face f, string mat, float x0, float x1, float y, float a, float b, bool up, in Dirt q)
        {
            float k = f.o.x * 0.31f + f.o.z * 0.17f;
            Vector2 da = q.At(x0, y), db = q.At(x1, y);
            if (up) s.Quad(mat, f.P(x0, y, a), f.P(x0, y, b), f.P(x1, y, b), f.P(x1, y, a), Vector3.up, f.r, new Vector2(x0 + k, -a), new Vector2(x0 + k, -b), new Vector2(x1 + k, -b), new Vector2(x1 + k, -a), da, da, db, db);
            else s.Quad(mat, f.P(x0, y, b), f.P(x0, y, a), f.P(x1, y, a), f.P(x1, y, b), Vector3.down, f.r, new Vector2(x0 + k, b), new Vector2(x0 + k, a), new Vector2(x1 + k, a), new Vector2(x1 + k, b), da, da, db, db);
        }
        /// <summary>A moulding: a box on the front from depth d0 out to d1. Its ends are closed.</summary>
        private static void Mould(in Face f, string mat, float x0, float x1, float y0, float y1, float d0, float d1, in Dirt q, bool ends = true, bool top = true)
        {
            Front(f, mat, x0, y0, x1, y1, d1, q);
            Level(f, mat, x0, x1, y0, d1, d0, false, q);
            if (top) Level(f, mat, x0, x1, y1, d1, d0, true, q);
            if (!ends) return;
            Cheek(f, mat, x1, y0, y1, d1, d0, true, q);
            Cheek(f, mat, x0, y0, y1, d1, d0, false, q);
        }
        /// <summary>One cell of a sheet of pictures, by 8 x 4 for the windows. The pane is tilted by a hair, as real ones are, so that each mirrors another
        /// piece of the sky.</summary>
        private static void Pane(in Face f, int cell, float x0, float y0, float x1, float y1, float d, System.Random rnd, bool flip = false)
        {
            float u0 = (cell % 8 + 0.01f) * 0.125f, u1 = (cell % 8 + 0.99f) * 0.125f, v0 = (3 - cell / 8 + 0.005f) * 0.25f, v1 = (3 - cell / 8 + 0.995f) * 0.25f;
            if (flip) { float t = u0; u0 = u1; u1 = t; }
            Vector3 n = (f.n + f.r * (((float)rnd.NextDouble() - 0.5f) * 0.05f) + Vector3.up * (((float)rnd.NextDouble() - 0.5f) * 0.05f)).normalized;
            s.Quad(CityMaterials.Window, f.P(x0, y0, d), f.P(x0, y1, d), f.P(x1, y1, d), f.P(x1, y0, d), n, f.r, new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0), default, default, default, default);
        }
        /// <summary>A part of the sheet of the shops, in shares of the sheet (v from the top).</summary>
        private static void ShopPiece(in Face f, float u0, float v0, float u1, float v1, float x0, float y0, float x1, float y1, float d) =>
            s.Quad(CityMaterials.Shop, f.P(x0, y0, d), f.P(x0, y1, d), f.P(x1, y1, d), f.P(x1, y0, d), f.n, f.r,
                new Vector2(u0, 1f - v1), new Vector2(u0, 1f - v0), new Vector2(u1, 1f - v0), new Vector2(u1, 1f - v1), default, default, default, default);
        private static void ShopFront(in Face f, int row, int col, float x0, float y0, float x1, float y1, float d) =>
            ShopPiece(f, 0.5f + 0.125f * col + 0.001f, row * 0.25f + 0.001f, 0.625f + 0.125f * col - 0.001f, row * 0.25f + 0.249f, x0, y0, x1, y1, d);
        private static void Sign(in Face f, int k, float x0, float y0, float x1, float y1, float d)
        {
            k = ((k % 12) + 12) % 12;
            ShopPiece(f, 0.002f, (k * 170 + 2) / 2048f, 0.498f, (k * 170 + 168) / 2048f, x0, y0, x1, y1, d);
            Level(f, MetalDark, x0, x1, y0, d, 0f, false, All(58)); Level(f, MetalDark, x0, x1, y1, d, 0f, true, All(58));
            Cheek(f, MetalDark, x1, y0, y1, d, 0f, true, All(58)); Cheek(f, MetalDark, x0, y0, y1, d, 0f, false, All(58));
        }

        // ------------------------------------------------------------------------------------------------ what happened to a front

        /// <summary>Burnt places are a few bays wide and one to three storeys high, with soot over them; shells tear one or a few bays open and leave a
        /// ring of splinter marks.</summary>
        private static State[,] Harm(int bays, int floors, Style st, System.Random rnd, float much)
        {
            var m = new State[bays, floors];
            float area = bays * floors * (st.curtain ? 0.4f : 1f);
            for (int i = 0; i < bays; i++) for (int j = 0; j < floors; j++) if (rnd.NextDouble() < st.worn) m[i, j] = State.Worn;
            int fires = Poisson(rnd, area * 0.01f * st.burn * much), shells = Poisson(rnd, area * 0.01f * st.open * much);
            int wide = st.curtain ? 2 : 1;
            for (int k = 0; k < fires; k++)
            {
                int w = wide * rnd.Next(1, 5), h = rnd.Next(1, 4), i0 = rnd.Next(-1, bays), j0 = rnd.Next(1, Mathf.Max(2, floors));
                for (int i = i0; i < i0 + w; i++) for (int j = j0; j < j0 + h; j++) if (In(m, i, j) && rnd.NextDouble() < 0.85) m[i, j] = State.Burnt;
            }
            for (int k = 0; k < shells; k++)
            {
                float ci = (float)rnd.NextDouble() * bays, cj = (float)rnd.NextDouble() * floors, r = 0.7f + 1.1f * (float)rnd.NextDouble();
                for (int i = 0; i < bays; i++) for (int j = 0; j < floors; j++)
                {
                    float d = new Vector2((i + 0.5f - ci) / wide, j + 0.5f - cj).magnitude + 0.35f * (float)rnd.NextDouble();
                    if (d < r) m[i, j] = State.Open; else if (d < r + 1.3f && m[i, j] < State.Burnt) m[i, j] = State.Shot;
                }
            }
            // where the front was torn from floor to floor, and where whole storeys burnt out
            if (floors > 7 && bays > 3)
            {
                for (int k = Poisson(rnd, 0.28f * Mathf.Min(2.5f, much)); k > 0; k--)
                {
                    float ci = (float)rnd.NextDouble() * bays, cj = (0.12f + 0.8f * (float)rnd.NextDouble()) * floors, rx = wide * (0.8f + 1.3f * (float)rnd.NextDouble()), ry = 1.6f + 2.8f * (float)rnd.NextDouble(), slant = ((float)rnd.NextDouble() - 0.5f) * 0.9f * wide;
                    for (int i = 0; i < bays; i++) for (int j = 0; j < floors; j++)
                    {
                        float dy = j + 0.5f - cj, d = new Vector2((i + 0.5f - ci - slant * dy) / rx, dy / ry).magnitude + 0.25f * (float)rnd.NextDouble();
                        if (d < 1f) m[i, j] = State.Open; else if (d < 1.7f && m[i, j] < State.Burnt) m[i, j] = rnd.Next(3) == 0 ? State.Burnt : State.Shot;
                    }
                }
                if (rnd.NextDouble() < 0.13 * much)
                {
                    int j0 = rnd.Next(2, floors - 2), h = rnd.Next(1, 4), a = rnd.Next(3) == 0 ? bays / 3 : 0, b = rnd.Next(3) == 0 ? bays - bays / 3 : bays;
                    for (int j = j0; j < Mathf.Min(floors, j0 + h); j++) for (int i = a; i < b; i++) if (m[i, j] != State.Open && rnd.NextDouble() < 0.93) m[i, j] = State.Burnt;
                }
            }
            // burnt glass fronts mostly lost their panes: settled here, so that the neighbours know where a cheek belongs
            if (st.curtain) for (int i = 0; i < bays; i++) for (int j = 0; j < floors; j++) if (m[i, j] == State.Burnt && rnd.Next(3) > 0) m[i, j] = State.Open;
            // soot rises over what burnt: black on the first storey above, streaks on the next two
            for (int i = 0; i < bays; i++) for (int j = 1; j < floors; j++)
                if (m[i, j] < State.Burnt && m[i, j - 1] == State.Burnt) { m[i, j] = State.Sooted; for (int q = j + 1; q < Mathf.Min(floors, j + 3) && m[i, q] < State.Shot; q++) m[i, q] = State.Smoked; }
            return m;
        }
        private static bool In(State[,] m, int i, int j) => i >= 0 && j >= 0 && i < m.GetLength(0) && j < m.GetLength(1);
        private static int Poisson(System.Random r, float mean) { int n = 0; float p = Mathf.Exp(-mean), q = (float)r.NextDouble(); float t = p; while (q > t && n < 40) { n++; p *= mean / n; t += p; } return n; }

        private static int DirtOf(State st, bool ground, System.Random rnd)
        {
            int k = rnd.Next(64);
            if (st == State.Burnt || st == State.Blaze) return 32 + k % 6;
            if (st == State.Sooted) return 38 + k % 4;
            if (st == State.Shot) return 42 + k % 6;
            if (st == State.Smoked) return 24 + k % 8;
            if (ground) return 48 + k % 8;
            return k < 8 ? k : 8 + k % 24;
        }
        private static int WindowOf(State st, bool modern, System.Random rnd, float lit)
        {
            double p = rnd.NextDouble();
            int k = rnd.Next(64);
            if (st == State.Burnt || st == State.Open) return modern ? 31 : 14 + k % 2;
            if (st == State.Sooted) return modern ? (k % 3 == 0 ? 27 : 31) : 9 + k % 2;
            if (p < lit) return modern ? 20 + k % 3 : 16 + (k % 9 == 0 ? 7 : k % 3);
            if (st == State.Shot) return modern ? (k % 3 == 0 ? 29 : 27) : new[] { 9, 10, 11, 8 }[k % 4];
            if (st == State.Worn || st == State.Smoked) return modern ? new[] { 27, 26, 29, 24, 28 }[k % 5] : new[] { 11, 8, 13, 9, 3, 12, 10, 13 }[k % 8];
            return modern ? new[] { 24, 25, 24, 28, 30, 24 }[k % 6] : new[] { 0, 1, 2, 4, 5, 6, 7, 0 }[k % 8];
        }

        /// <summary>A storey of <see cref="CityFires"/> on this front: its bays burn, what is over them is black.</summary>
        private struct Blazing { public int place, i0, i1, j0, j1; public bool Holds(int j) => place >= 0 && j >= j0 && j < j1; }
        private static Blazing Ignite(State[,] m, in Face f, float corner, float bw, float y0, float fh)
        {
            int bays = m.GetLength(0), floors = m.GetLength(1);
            var b = new Blazing { place = CityFires.On(f.o, f.r, f.n, f.width, y0, y0 + floors * fh, out float along) };
            if (b.place < 0) return b;
            var p = CityFires.Places[b.place];
            int n = Mathf.Clamp(Mathf.RoundToInt(p.wide / bw), 1, Mathf.Max(1, bays - 2));
            b.i0 = Mathf.Clamp(Mathf.RoundToInt((along - corner) / bw - n * 0.5f), bays > 2 ? 1 : 0, Mathf.Max(0, bays - n - (bays > 2 ? 1 : 0))); b.i1 = Mathf.Min(bays, b.i0 + n);
            b.j0 = Mathf.Clamp(Mathf.FloorToInt((p.at.y - y0) / fh), 0, floors - 1); b.j1 = Mathf.Min(floors, b.j0 + p.floors);
            for (int i = b.i0; i < b.i1; i++)
            {
                for (int j = b.j0; j < b.j1; j++) m[i, j] = State.Blaze;
                for (int j = b.j1; j < Mathf.Min(floors, b.j1 + 3); j++) if (m[i, j] < State.Open) m[i, j] = j == b.j1 ? State.Sooted : State.Smoked;
            }
            for (int j = b.j0; j < b.j1; j++) foreach (int i in new[] { b.i0 - 1, b.i1 }) if (i >= 0 && i < bays && m[i, j] < State.Burnt) m[i, j] = State.Burnt;
            return b;
        }
        /// <summary>The room behind the burning bays of storey j, from the left end x0 at height y.</summary>
        private static CityFires.Storey Burning(in Face f, in Blazing b, int j, float x0, float x1, float y, float high, float back)
        {
            var p = CityFires.Places[b.place];
            var r = new CityFires.Storey { name = p.name, place = b.place, origin = s.Placed(f.P(x0, y, 0f)), right = f.r, out_ = f.n, wide = x1 - x0, high = high, back = back, power = p.power, top = j == b.j1 - 1, column = p.column };
            CityFires.Built.Add(r);
            return r;
        }

        // ------------------------------------------------------------------------------------------------ a front

        /// <summary>A front from y0 to y1. lod 0 all of it, 1 without sills and lintels, 2 flat (more than about 130 m away or high up).</summary>
        private static void Wall(in Face f, Style st, float y0, float y1, System.Random rnd, int lod, float much, float lit, bool ground = false, float blank = 0f)
        {
            if (y1 - y0 < 1f || f.width < 1f) return;
            if (st.curtain) { Curtain(f, st, y0, y1, rnd, lod, much, lit); return; }
            float inner = f.width - 2f * st.corner;
            int bays = Mathf.Max(1, Mathf.RoundToInt(inner / st.bay)), floors = Mathf.Max(1, Mathf.RoundToInt((y1 - y0) / st.floor));
            float bw = inner / bays, fh = (y1 - y0) / floors, scale = fh / st.floor;
            var harm = Harm(bays, floors, st, rnd, much);
            var fire = Ignite(harm, f, st.corner, bw, y0, fh);
            float ww = Mathf.Min(st.w, (bw - 0.3f - (st.n - 1) * st.gap) / st.n), group = st.n * ww + (st.n - 1) * st.gap, wh = st.h * scale, sill = st.sill * scale, deep = lod == 2 ? 0f : st.deep;
            string span = st.spandrel ?? st.wall;
            for (int j = 0; j < floors; j++)
            {
                float y = y0 + j * fh, ys = y + sill, yh = ys + wh, top = y + fh;
                bool g = ground && j == 0;
                var room = fire.Holds(j) ? Burning(f, fire, j, st.corner + fire.i0 * bw, st.corner + fire.i1 * bw, y + 0.04f, fh - 0.3f, deep + (lod == 2 ? 0.01f : st.recess)) : null;
                foreach (float cx in new[] { 0f, f.width - st.corner }) Front(f, st.wall, cx, y, cx + st.corner, top, 0f, new Dirt(g ? 48 + rnd.Next(8) : rnd.Next(8), cx - 0.5f, y, st.corner + 1f, fh));
                for (int i = 0; i < bays; i++)
                {
                    float x = st.corner + i * bw, x1 = x + bw, gx0 = x + (bw - group) * 0.5f, gx1 = gx0 + group;
                    var state = harm[i, j];
                    if (lod == 2 && state == State.Open) state = State.Burnt;
                    var q = new Dirt(DirtOf(state, g, rnd), x, y, bw, fh);
                    if (blank > 0f && rnd.NextDouble() < blank && state < State.Burnt) { Front(f, st.wall, x, y, x1, top, 0f, state == State.Whole || state == State.Worn ? new Dirt(g ? q.cell : rnd.Next(8), x, y, bw, fh) : q); continue; }
                    if (state == State.Open)
                    {
                        Torn(f, st, x, x1, y, top, i > 0 && harm[i - 1, j] == State.Open, i < bays - 1 && harm[i + 1, j] == State.Open, j > 0 && harm[i, j - 1] == State.Open, j < floors - 1 && harm[i, j + 1] == State.Open, rnd);
                        continue;
                    }
                    Front(f, st.wall, x, y, gx0, top, 0f, q);
                    Front(f, st.wall, gx1, y, x1, top, 0f, q);
                    Front(f, span, gx0, y, gx1, ys, -deep, q);
                    Front(f, span, gx0, yh, gx1, top, -deep, q);
                    if (deep > 0.02f) { Cheek(f, st.wall, gx0, y, top, 0f, -deep, true, q); Cheek(f, st.wall, gx1, y, top, 0f, -deep, false, q); }
                    float rec = lod == 2 ? 0.01f : st.recess, back = -deep - rec;
                    for (int k = 0; k < st.n; k++)
                    {
                        float a = gx0 + k * (ww + st.gap), b = a + ww;
                        if (k > 0) { if (st.gap > 0.1f) Front(f, deep > 0.02f ? span : st.wall, a - st.gap, ys, a, yh, -deep, q); else Front(f, st.frame, a - st.gap, ys, a, yh, back + 0.03f, All(58)); }
                        if (state == State.Blaze)
                        {
                            // no pane: the room behind it burns. What is left of the frame stands black in the opening
                            room.windows.Add(new Vector4(a - st.corner - fire.i0 * bw, ys - y - 0.04f, b - st.corner - fire.i0 * bw, yh - y - 0.04f));
                            if (lod < 2 && (i + k + j) % 3 > 0) { float m = Mathf.Lerp(ys, yh, 0.5f); Front(f, MetalDark, a, m - 0.035f, b, m + 0.035f, back + 0.03f, All(60)); if ((i + k) % 2 == 0) Front(f, MetalDark, (a + b) * 0.5f - 0.03f, m, (a + b) * 0.5f + 0.03f, yh, back + 0.03f, All(60)); }
                        }
                        else Pane(f, WindowOf(state, st.modern, rnd, lit), a, ys, b, yh, back, rnd, rnd.Next(2) == 0);
                        if (lod == 2) continue;
                        bool left = k == 0 || st.gap > 0.1f, right = k == st.n - 1 || st.gap > 0.1f;
                        if (left) Cheek(f, st.wall, a, ys, yh, -deep, back, true, q);
                        if (right) Cheek(f, st.wall, b, ys, yh, -deep, back, false, q);
                        Level(f, st.wall, a, b, yh, -deep, back, false, q);
                        if (lod == 1 || st.sill < 0.5f) Level(f, st.trim, a, b, ys, -deep, back, true, q);
                        else if (st.gap > 0.1f)
                        {
                            Mould(f, st.trim, a - 0.07f, b + 0.07f, ys - 0.11f, ys, -deep, -deep + 0.07f, All(57));
                            Level(f, st.trim, a, b, ys, -deep, back, true, All(57));
                        }
                    }
                    if (lod == 0 && st.gap <= 0.1f && st.sill >= 0.5f) { Mould(f, st.trim, gx0 - 0.04f, gx1 + 0.04f, ys - 0.09f, ys, -deep, -deep + 0.05f, All(57)); Level(f, st.trim, gx0, gx1, ys, -deep, back, true, All(57)); }
                    if (lod == 0 && st.lintel && state != State.Burnt && state != State.Blaze) for (int k = 0; k < st.n; k++) { float a = gx0 + k * (ww + st.gap); Mould(f, st.trim, a - 0.12f, a + ww + 0.12f, yh, yh + 0.24f, 0f, 0.035f, q, false); }
                    if (lod == 0 && state == State.Burnt && rnd.Next(3) == 0) Hang(f, MetalDark, gx0 + group * 0.5f, ys, -deep, rnd);
                }
                if (st.belt > 0 && lod < 2 && j > 0 && j % st.belt == 0) { Mould(f, st.trim, -0.12f, f.width + 0.12f, y - 0.16f, y + 0.12f, 0f, 0.12f, All(57)); if (lod == 0) Mould(f, st.trim, -0.2f, f.width + 0.2f, y + 0.12f, y + 0.24f, 0f, 0.2f, All(62)); }
            }
        }

        /// <summary>Glass and thin posts. Vision glass, a panel under it, posts that stand proud. Broken fields show the floor behind.</summary>
        private static void Curtain(in Face f, Style st, float y0, float y1, System.Random rnd, int lod, float much, float lit)
        {
            int bays = Mathf.Max(1, Mathf.RoundToInt(f.width / st.bay)), floors = Mathf.Max(1, Mathf.RoundToInt((y1 - y0) / st.floor));
            float bw = f.width / bays, fh = (y1 - y0) / floors;
            var harm = Harm(bays, floors, st, rnd, much);
            var fire = Ignite(harm, f, 0f, bw, y0, fh);
            for (int j = 0; j < floors; j++)
            {
                var room = fire.Holds(j) ? Burning(f, fire, j, fire.i0 * bw, fire.i1 * bw, y0 + j * fh + 0.04f, fh - 0.3f, 0.12f) : null;
                float y = y0 + j * fh, glass = y + 1.05f, top = y + fh;
                // the offices of one floor have the same blinds, more or less
                bool on = rnd.NextDouble() < lit * 3f;
                for (int i = 0; i < bays; i++)
                {
                    float x = i * bw, x1 = x + bw;
                    var state = harm[i, j];
                    if (lod == 2 && state == State.Open) state = State.Burnt;
                    if (state == State.Open)
                    {
                        bool L = i > 0 && harm[i - 1, j] == State.Open, R = i < bays - 1 && harm[i + 1, j] == State.Open;
                        Torn(f, st, x, x1, y, top, L, R, j > 0 && harm[i, j - 1] == State.Open, j < floors - 1 && harm[i, j + 1] == State.Open, rnd);
                        continue;
                    }
                    int cell = state == State.Burnt || state == State.Blaze ? 60 : state == State.Sooted ? 62 : rnd.Next(5) == 0 ? 57 : 56;
                    Front(f, st.spandrel, x, y, x1, glass, -0.12f, All(cell));
                    if (state == State.Blaze) { room.windows.Add(new Vector4(x - fire.i0 * bw + 0.05f, 1.01f, x1 - fire.i0 * bw - 0.05f, fh - 0.3f)); Front(f, Concrete, x, top - 0.3f, x1, top, -0.12f, All(60)); }
                    else Pane(f, WindowOf(state, true, rnd, on ? 0.4f : 0f), x, glass, x1, top, -0.12f, rnd, rnd.Next(2) == 0);
                }
                if (lod < 2) { Front(f, st.wall, 0f, glass - 0.05f, f.width, glass + 0.03f, -0.06f, All(57)); Front(f, st.wall, 0f, top - 0.04f, f.width, top + 0.04f, -0.06f, All(57)); }
            }
            if (lod == 2) return;
            for (int i = 0; i <= bays; i++)
            {
                float x = Mathf.Clamp(i * bw, 0.03f, f.width - 0.03f);
                // posts are long pieces; where a floor is gone they are bent or missing
                for (int j = 0; j < floors; j++)
                {
                    bool gone = i > 0 && i < bays && harm[i - 1, j] == State.Open && harm[i, j] == State.Open;
                    if (gone) continue;
                    int j1 = j;
                    while (j1 + 1 < floors && !(i > 0 && i < bays && harm[i - 1, j1 + 1] == State.Open && harm[i, j1 + 1] == State.Open)) j1++;
                    float a = y0 + j * fh, b = y0 + (j1 + 1) * fh;
                    Front(f, st.wall, x - 0.035f, a, x + 0.035f, b, 0.06f, new Dirt(57, x - 0.5f, a, 1f, b - a));
                    Cheek(f, st.wall, x + 0.035f, a, b, 0.06f, -0.12f, true, All(57));
                    Cheek(f, st.wall, x - 0.035f, a, b, 0.06f, -0.12f, false, All(57));
                    j = j1;
                }
            }
        }

        /// <summary>A bay without its wall: the edge of the slabs, the ceiling, the room behind, broken edges, iron and a hanging piece.</summary>
        private static void Torn(in Face f, Style st, float x0, float x1, float y0, float y1, bool openL, bool openR, bool openD, bool openU, System.Random rnd)
        {
            const float Deep = 4.6f, Slab = 0.28f;
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            var black = All(60); var dark = All(62);
            float cut = R(0.02f, 0.5f);
            Level(f, Concrete, x0, x1, y0 + 0.02f, -cut, -Deep, true, dark);
            Front(f, Concrete, x0, y0 - Slab, x1, y0 + 0.02f, -cut, All(57));
            Level(f, Concrete, x0, x1, y0 - Slab, -cut, -Deep, false, black);
            Level(f, Concrete, x0, x1, y1 - Slab, openU ? -0.3f : 0f, -Deep, false, black);
            if (!openU) Front(f, Concrete, x0, y1 - Slab, x1, y1, -0.02f, dark);
            Front(f, Plaster, x0, y0, x1, y1 - Slab, -Deep, rnd.Next(2) == 0 ? black : dark);
            if (!openL) Cheek(f, st.curtain ? Plaster : st.wall, x0, y0, y1, 0f, -Deep, true, dark);
            if (!openR) Cheek(f, st.curtain ? Plaster : st.wall, x1, y0, y1, 0f, -Deep, false, dark);
            // the column behind the front, every third bay or so
            if (rnd.Next(st.curtain ? 4 : 2) == 0) { float c = Mathf.Lerp(x0, x1, 0.5f); Front(f, Concrete, c - 0.25f, y0, c + 0.25f, y1 - Slab, -0.9f, dark); Cheek(f, Concrete, c + 0.25f, y0, y1 - Slab, -0.9f, -1.4f, true, black); Cheek(f, Concrete, c - 0.25f, y0, y1 - Slab, -0.9f, -1.4f, false, black); }
            // the wall broke along its joints: teeth on the standing sides
            if (!st.curtain)
            {
                for (int side = 0; side < 2; side++)
                {
                    if (side == 0 ? openL : openR) continue;
                    for (float y = y0; y < y1 - 0.2f;)
                    {
                        float h = R(0.2f, 0.65f), w = R(0.05f, 0.6f);
                        h = Mathf.Min(h, y1 - y);
                        Mould(f, st.wall, side == 0 ? x0 : x1 - w, side == 0 ? x0 + w : x1, y, y + h, -0.35f, 0f, All(rnd.Next(2) == 0 ? 57 : 59));
                        y += h;
                    }
                }
                if (!openD) for (float x = x0; x < x1 - 0.1f;) { float w = Mathf.Min(R(0.25f, 0.8f), x1 - x); Mould(f, st.wall, x, x + w, y0 - 0.1f, y0 + R(0.05f, 0.8f), -0.35f, 0f, All(57)); x += w; }
                if (!openU) for (float x = x0; x < x1 - 0.1f;) { float w = Mathf.Min(R(0.25f, 0.8f), x1 - x); Mould(f, st.wall, x, x + w, y1 - R(0.1f, 0.7f), y1, -0.35f, 0f, All(62)); x += w; }
            }
            int bars = rnd.Next(2, 6);
            for (int k = 0; k < bars; k++)
            {
                float x = R(x0, x1), l = R(0.3f, 1.1f);
                Vector3 a = f.P(x, y0 - 0.12f, -cut), m = f.P(x + R(-0.1f, 0.1f), y0 - 0.12f - l * 0.25f, -cut + l * 0.6f), e = f.P(x + R(-0.25f, 0.25f), y0 - 0.12f - l, -cut + l * R(0.5f, 0.9f));
                s.Bar(MetalRust, a, m, 0.03f); s.Bar(MetalRust, m, e, 0.03f);
            }
            if (rnd.Next(4) == 0) Hang(f, st.curtain ? MetalDark : Concrete, (x0 + x1) * 0.5f, y0, 0f, rnd, true);
            // what lies on the floor
            for (int k = 0; k < 4; k++) s.Box(rnd.Next(2) == 0 ? Rubble : st.wall, f.P(R(x0 + 0.2f, x1 - 0.2f), y0 + 0.12f, -R(0.3f, 1.8f)), new Vector3(R(0.2f, 0.7f), R(0.15f, 0.4f), R(0.2f, 0.6f)), Quaternion.Euler(R(-20f, 20f), R(0f, 360f), R(-20f, 20f)), 57);
        }

        /// <summary>A piece that hangs on its irons from the edge of a floor: a slab, or a panel of the front by one corner.</summary>
        private static void Hang(in Face f, string mat, float x, float y, float d, System.Random rnd, bool big = false)
        {
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            float w = big ? R(1.2f, 2.4f) : R(0.5f, 1f), h = big ? R(1.4f, 2.6f) : R(0.6f, 1.2f), thick = big && mat == Concrete ? 0.22f : 0.05f;
            var turn = Quaternion.LookRotation(f.n, Vector3.up) * Quaternion.Euler(R(-22f, -6f), R(-10f, 10f), R(-28f, 28f));
            Vector3 at = f.P(x, y - h * 0.5f - 0.15f, d + 0.12f + 0.1f * h);
            s.Box(mat, at, new Vector3(w, h, thick), turn, 57);
            for (int k = -1; k <= 1; k += 2) s.Bar(MetalRust, at + turn * new Vector3(k * w * 0.35f, h * 0.5f, 0f), f.P(x + k * w * 0.3f, y + 0.05f, d - 0.05f), 0.03f);
        }

        // ------------------------------------------------------------------------------------------------ things on fronts and roofs

        /// <summary>The end of a front: mouldings that step out, brackets under the biggest of them.</summary>
        private static void Cornice(in Face f, Style st, float y, int lod, string mat = null)
        {
            float k = st.cornice;
            if (k < 0.1f || lod > 1) return;
            mat ??= st.trim;
            var q = All(57);
            Mould(f, mat, -k * 0.2f, f.width + k * 0.2f, y - k * 1.5f, y - k * 1.1f, 0f, k * 0.2f, q);
            if (lod == 0 && k > 0.45f)
                for (float x = 0.35f; x < f.width - 0.3f; x += 0.95f) Mould(f, mat, x, x + 0.18f, y - k * 0.95f, y - k * 0.4f, 0f, k * 0.62f, All(62), true, false);
            Mould(f, mat, -k * 0.45f, f.width + k * 0.45f, y - k * 0.42f, y - k * 0.12f, 0f, k * 0.7f, q);
            Mould(f, mat, -k, f.width + k, y - k * 0.12f, y + k * 0.22f, 0f, k, All(59));
        }

        /// <summary>Roof with its parapet; corners may be shot away.</summary>
        private static void RoofOf(float x0, float z0, float x1, float z1, float y, Style st, System.Random rnd, int lod, float high = 1.1f)
        {
            s.Flat(CityMaterials.Roof, new Vector3(x0, y, z0), new Vector3(x0, y, z1), new Vector3(x1, y, z1), new Vector3(x1, y, z0), 57);
            for (int side = 0; side < 4; side++)
            {
                var f = Face.Of(x0, z0, x1, z1, side);
                if (lod == 2) { Front(f, st.wall, 0f, y, f.width, y + high, 0f, All(57)); continue; }
                for (float x = 0f; x < f.width;)
                {
                    float w = Mathf.Min(f.width - x, 2.5f + 3f * (float)rnd.NextDouble()), h = rnd.Next(9) == 0 ? high * 0.35f : high;
                    if (f.width - x - w < 0.8f) w = f.width - x;
                    Front(f, st.wall, x, y, x + w, y + h, 0f, All(rnd.Next(3) == 0 ? 57 : 56));
                    s.Flat(st.wall, f.P(x + w, y, -0.3f), f.P(x + w, y + h, -0.3f), f.P(x, y + h, -0.3f), f.P(x, y, -0.3f), 57);
                    if (h < high) Level(f, st.wall, x, x + w, y + h, 0f, -0.3f, true, All(62));
                    else Mould(f, st.trim, x, x + w, y + h, y + h + 0.12f, -0.36f, 0.06f, All(59));
                    x += w;
                }
            }
        }

        /// <summary>A crown that lost its walls: columns of different height, beams, floors that end in the air, a corner of the front that still
        /// stands, pieces that hang.</summary>
        private static void Broken(float x0, float z0, float x1, float z1, float y, float high, Style st, System.Random rnd)
        {
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            int nx = Mathf.Max(2, Mathf.RoundToInt((x1 - x0) / 5f)), nz = Mathf.Max(2, Mathf.RoundToInt((z1 - z0) / 5f)), floors = Mathf.Max(2, Mathf.RoundToInt(high / st.floor));
            var up = new int[nx + 1, nz + 1];
            // it stands highest at one corner and falls away from there
            int cx = rnd.Next(2) * nx, cz = rnd.Next(2) * nz;
            float reach = R(0.85f, 1.15f) * new Vector2(nx, nz).magnitude;
            for (int i = 0; i <= nx; i++) for (int j = 0; j <= nz; j++) up[i, j] = Mathf.Clamp(Mathf.RoundToInt(floors * (1.15f - new Vector2(i - cx, j - cz).magnitude / reach) + R(-1f, 1f)), 0, floors);
            Vector3 P(int i, int j, float h) => new Vector3(Mathf.Lerp(x0 + 0.4f, x1 - 0.4f, i / (float)nx), y + h, Mathf.Lerp(z0 + 0.4f, z1 - 0.4f, j / (float)nz));
            void Beam(int i, int j, int i2, int j2, int k)
            {
                int a = up[i, j], b = up[i2, j2]; float h = k * st.floor;
                if (k <= a && k <= b) { if (rnd.Next(9) > 0) s.Bar(MetalRust, P(i, j, h), P(i2, j2, h), 0.36f, 57); }
                else if (k <= a || k <= b)
                {
                    // held at one end only: it sags
                    bool first = k <= a; Vector3 p = first ? P(i, j, h) : P(i2, j2, h), q = first ? P(i2, j2, h) : P(i, j, h);
                    if (rnd.Next(3) > 0) s.Bar(MetalRust, p, Vector3.Lerp(p, q, R(0.25f, 0.8f)) + Vector3.down * R(0.2f, 2.2f), 0.34f, 57);
                }
            }
            for (int i = 0; i <= nx; i++) for (int j = 0; j <= nz; j++)
            {
                if (up[i, j] > 0) { Vector3 lean = new Vector3(R(-0.25f, 0.25f), 0f, R(-0.25f, 0.25f)); s.Bar(MetalRust, P(i, j, 0f), P(i, j, up[i, j] * st.floor + R(0.1f, 1.8f)) + (up[i, j] < floors ? lean : Vector3.zero), 0.5f, 57); }
                for (int k = 1; k <= floors; k++)
                {
                    if (i < nx) Beam(i, j, i + 1, j, k);
                    if (j < nz) Beam(i, j, i, j + 1, k);
                    if (i == nx || j == nz) continue;
                    int whole = Mathf.Min(Mathf.Min(up[i, j], up[i + 1, j]), Mathf.Min(up[i, j + 1], up[i + 1, j + 1]));
                    Vector3 a = P(i, j, k * st.floor + 0.2f), b = P(i + 1, j + 1, k * st.floor + 0.42f);
                    if (k <= whole && rnd.Next(7) > 0) s.Box(Concrete, a.x, a.y, a.z, b.x, b.y, b.z, 62);
                    else if (k == whole + 1 && rnd.Next(2) == 0) s.Box(Concrete, new Vector3((a.x + b.x) * 0.5f, a.y - 1.3f, (a.z + b.z) * 0.5f), new Vector3((b.x - a.x) * R(0.5f, 0.95f), 0.24f, (b.z - a.z) * R(0.5f, 0.95f)), Quaternion.Euler(R(-32f, 32f), 0f, R(-32f, 32f)), 57);
                }
            }
            // what is left of the front: bays between columns that both stand
            for (int side = 0; side < 4; side++)
            {
                var f = Face.Of(x0, z0, x1, z1, side);
                bool alongX = side % 2 == 0; int n = alongX ? nx : nz;
                for (int i = 0; i < n; i++)
                {
                    int U(int q) => alongX ? up[side == 0 ? q : nx - q, side == 0 ? 0 : nz] : up[side == 1 ? nx : 0, side == 1 ? q : nz - q];
                    int stand = Mathf.Min(U(i), U(i + 1));
                    float a = i * f.width / n, b = (i + 1) * f.width / n;
                    for (int k = 0; k < stand; k++)
                    {
                        float h = y + k * st.floor;
                        if (rnd.NextDouble() < 0.25 + 0.55 * k / floors) continue;
                        float p = (b - a) * 0.22f;
                        foreach (float m in new[] { a, (a + b) * 0.5f - p * 0.5f, b - p }) Mould(f, st.curtain ? Concrete : st.wall, m, m + p, h, h + st.floor, -0.35f, 0f, new Dirt(38 + rnd.Next(4), m - 0.5f, h, p + 1f, st.floor));
                        Mould(f, st.curtain ? Concrete : st.wall, a, b, h, h + 0.9f, -0.35f, -0.01f, All(62)); Mould(f, st.curtain ? Concrete : st.wall, a, b, h + st.floor - 0.7f, h + st.floor, -0.35f, -0.01f, All(62));
                    }
                }
                for (int k = 0; k < 5; k++) { float x = R(0.5f, f.width - 0.5f); Hang(f, rnd.Next(2) == 0 ? Concrete : MetalDark, x, y + 0.3f, 0f, rnd, true); }
            }
            for (int k = 0; k < 26; k++) { float q = R(0.4f, 1.8f); s.Box(rnd.Next(2) == 0 ? Concrete : st.curtain ? Concrete : st.wall, new Vector3(R(x0 + 0.5f, x1 - 0.5f), y + 0.3f, R(z0 + 0.5f, z1 - 0.5f)), new Vector3(q, q * R(0.2f, 0.6f), q * R(0.5f, 1f)), Quaternion.Euler(R(-30f, 30f), R(0f, 360f), R(-30f, 30f)), 57); }
        }

        /// <summary>The wooden tank every old roof has: staves, hoops, a cone, four legs with crosses.</summary>
        private static void Tank(float x, float y, float z, float legs, float r, bool broken = false)
        {
            const int N = 14;
            float h = r * 2.0f, y0 = y + legs, y1 = y0 + h;
            for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2f / N, b = (i + 1) * Mathf.PI * 2f / N;
                if (broken && i > 3 && i < 7) continue;
                Vector3 pa = new Vector3(x + Mathf.Cos(a) * r, 0f, z + Mathf.Sin(a) * r), pb = new Vector3(x + Mathf.Cos(b) * r, 0f, z + Mathf.Sin(b) * r);
                Vector3 U(Vector3 p, float q) => new Vector3(p.x, q, p.z);
                s.Flat(CityMaterials.Planks, U(pb, y0), U(pb, y1), U(pa, y1), U(pa, y0), 57);
                if (!broken) s.Flat(MetalDark, U(pb, y1) + (U(pb, 0f) - new Vector3(x, 0f, z)) * 0.08f, new Vector3(x, y1 + r * 0.75f, z), new Vector3(x, y1 + r * 0.75f, z), U(pa, y1) + (U(pa, 0f) - new Vector3(x, 0f, z)) * 0.08f, 57);
                for (float hy = y0 + 0.25f; hy < y1; hy += h * 0.19f)
                {
                    Vector3 o = (pa + pb) * 0.5f - new Vector3(x, 0f, z); o = o.normalized * 0.03f;
                    s.Flat(MetalRust, U(pb, hy) + o, U(pb, hy + 0.06f) + o, U(pa, hy + 0.06f) + o, U(pa, hy) + o, 57);
                }
            }
            s.Box(MetalRust, x - r, y0 - 0.25f, z - r, x + r, y0, z + r, 57);
            float q = r * 0.75f;
            var c = new[] { new Vector3(x - q, y, z - q), new Vector3(x + q, y, z - q), new Vector3(x + q, y, z + q), new Vector3(x - q, y, z + q) };
            for (int i = 0; i < 4; i++)
            {
                Vector3 up = Vector3.up * (legs - 0.2f), n = c[(i + 1) % 4];
                s.Bar(MetalRust, c[i], c[i] + up, 0.18f, 57); s.Bar(MetalRust, c[i], n + up, 0.07f, 57); s.Bar(MetalRust, n, c[i] + up, 0.07f, 57);
            }
        }

        /// <summary>Iron balconies from floor to floor with ladders between them, on one bay of a brick front.</summary>
        private static void FireEscape(Face f, float x, float y0, float floor, int floors, System.Random rnd, int lod, float from = 3.4f)
        {
            const float Out = 1.05f, W = 3.1f; const string M = MetalDark;
            for (int j = 0; j < floors; j++)
            {
                float y = y0 + j * floor;
                if (y < from) continue;
                bool torn = rnd.Next(7) == 0;
                Vector3 P(float a, float b, float d) => f.P(x + a, y + b + (torn ? -a * 0.16f : 0f), d);
                for (float a = 0f; a <= W; a += lod == 0 ? 0.16f : 0.4f) if (a < 0.5f || a > 1.2f || j == 0) s.Flat(M, P(a, 0f, Out), P(a, 0f, 0f), P(a + 0.05f, 0f, 0f), P(a + 0.05f, 0f, Out), 57);
                for (float a = 0f; a <= W; a += lod == 0 ? 0.16f : 0.4f) if (a < 0.5f || a > 1.2f || j == 0) s.Flat(M, P(a, -0.03f, 0f), P(a, -0.03f, Out), P(a + 0.05f, -0.03f, Out), P(a + 0.05f, -0.03f, 0f), 57);
                foreach (float h in new[] { 0f, 0.5f, 0.95f }) { s.Bar(M, P(0f, h, Out), P(W, h, Out), 0.05f); s.Bar(M, P(0f, h, 0f), P(0f, h, Out), 0.05f); s.Bar(M, P(W, h, 0f), P(W, h, Out), 0.05f); }
                if (lod == 0) for (float a = 0f; a <= W + 0.01f; a += 0.155f) s.Bar(M, P(a, 0f, Out), P(a, 0.95f, Out), 0.018f);
                foreach (float a in new[] { 0.1f, W - 0.1f }) s.Bar(M, P(a, -0.75f, 0f), P(a, 0f, Out * 0.9f), 0.05f);
                if (j + 1 >= floors || torn) continue;
                Vector3 l0 = f.P(x + 2.7f, y, Out * 0.72f), l1 = f.P(x + 0.85f, y + floor, Out * 0.72f), side = f.n * 0.46f;
                s.Bar(M, l0, l1, 0.06f); s.Bar(M, l0 - side, l1 - side, 0.06f);
                int steps = lod == 0 ? 12 : 5;
                for (int k = 1; k < steps; k++) { Vector3 p = Vector3.Lerp(l0, l1, k / (float)steps); s.Box(M, p - side * 0.5f, new Vector3(0.16f, 0.02f, 0.46f), Quaternion.LookRotation(f.n), 57); }
            }
        }

        /// <summary>A repair scaffold nobody took down: tubes, planks every other metre, rags of its net.</summary>
        private static void Scaffold(Face f, float x0, float x1, float y0, float y1, System.Random rnd, int lod)
        {
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            const float In = 0.35f, Out = 1.35f;
            int n = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / 2.3f)), m = Mathf.Max(1, Mathf.RoundToInt((y1 - y0) / 2f));
            float w = (x1 - x0) / n, h = (y1 - y0) / m;
            for (int i = 0; i <= n; i++)
            {
                float x = x0 + i * w, top = y1 + R(0.2f, 1.3f) - (rnd.Next(5) == 0 ? h : 0f);
                s.Bar(MetalDark, f.P(x, y0, Out), f.P(x, top, Out), 0.055f, 59); s.Bar(MetalDark, f.P(x, y0, In), f.P(x, top, In), 0.055f, 57);
            }
            for (int j = 0; j <= m; j++)
            {
                float y = y0 + j * h;
                s.Bar(MetalDark, f.P(x0 - 0.2f, y, Out), f.P(x1 + 0.2f, y, Out), 0.05f, 59); s.Bar(MetalDark, f.P(x0 - 0.2f, y + 1f, Out), f.P(x1 + 0.2f, y + 1f, Out), 0.045f, 57);
                for (int i = 0; i <= n; i++) s.Bar(MetalDark, f.P(x0 + i * w, y, In - 0.3f), f.P(x0 + i * w, y, Out + 0.12f), 0.045f, 57);
                for (int i = 0; i < n; i++)
                {
                    if (rnd.Next(6) > 0) { var turn = Quaternion.LookRotation(f.n) * Quaternion.Euler(rnd.Next(7) == 0 ? R(-14f, 14f) : 0f, 0f, rnd.Next(7) == 0 ? R(-8f, 8f) : 0f); s.Box(CityMaterials.Planks, f.P(x0 + (i + 0.5f) * w, y + 0.05f, 0.85f), new Vector3(w * 1.02f, 0.045f, 0.85f), turn, 57); }
                    if (j == m) continue;
                    if ((i + j) % 3 == 0) s.Bar(MetalDark, f.P(x0 + i * w, y, Out), f.P(x0 + (i + 1) * w, y + h, Out), 0.04f, 57);
                    if (lod > 0 || rnd.Next(100) > 42) continue;
                    // net: strips that hang from the rail, torn at the foot
                    for (int k = 0; k < 4; k++)
                    {
                        float a = x0 + (i + k * 0.25f) * w, b = a + w * 0.25f, l0 = h * R(0.35f, 1.25f), l1 = h * R(0.35f, 1.25f), t = y + h, o = Out + 0.05f + 0.05f * (k % 2), o2 = Out + 0.05f + 0.05f * ((k + 1) % 2);
                        s.Flat(CityMaterials.Green, f.P(a, t - l0, o + 0.08f), f.P(a, t, o), f.P(b, t, o2), f.P(b, t - l1, o2 + 0.08f), 57); s.Flat(CityMaterials.Green, f.P(b, t - l1, o2 + 0.07f), f.P(b, t, o2 - 0.01f), f.P(a, t, o - 0.01f), f.P(a, t - l0, o + 0.07f), 58);
                    }
                }
            }
        }

        /// <summary>What the back of a house carries: rain pipes, a duct up to the roof, conditioners on brackets, cables.</summary>
        private static void BackThings(Face f, float y0, float y1, System.Random rnd, Func<float, float, float, bool> free)
        {
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            foreach (float x in new[] { 0.35f, f.width - 0.35f })
            {
                s.Bar(MetalRust, f.P(x, y0, 0.1f), f.P(x, y1, 0.1f), 0.12f, 57);
                for (float y = y0 + 1f; y < y1; y += 2.4f) s.Box(MetalDark, f.P(x, y, 0.06f), new Vector3(0.2f, 0.05f, 0.18f), Quaternion.LookRotation(f.n), 57);
            }
            for (int k = 0; k < 4; k++)
            {
                float x = R(1.4f, f.width - 1.4f), y = R(Mathf.Max(3.3f, y0), y1 - 1f);
                if (!free(x, y, 0.9f)) continue;
                s.Box(Tin, f.P(x, y, 0.3f), new Vector3(0.85f, 0.6f, 0.5f), Quaternion.LookRotation(f.n), 57); s.Box(MetalDark, f.P(x, y, 0.56f), new Vector3(0.5f, 0.46f, 0.02f), Quaternion.LookRotation(f.n), 58);
                foreach (float e in new[] { -0.3f, 0.3f }) s.Bar(MetalDark, f.P(x + e, y - 0.6f, 0f), f.P(x + e, y - 0.3f, 0.5f), 0.04f);
            }
            for (int tries = 0; tries < 6; tries++)
            {
                float x = R(1.2f, f.width - 1.2f);
                if (!free(x, 6.5f, 0.6f) || !free(x, 10f, 0.6f)) continue;
                s.Box(Tin, f.P(x, (4.9f + y1) * 0.5f + 0.3f, 0.24f), new Vector3(0.5f, y1 - 4.9f, 0.42f), Quaternion.LookRotation(f.n), 57);
                for (float y = 5.6f; y < y1; y += 1.8f) s.Box(Tin, f.P(x, y, 0.24f), new Vector3(0.55f, 0.05f, 0.47f), Quaternion.LookRotation(f.n), 58);
                break;
            }
            for (int k = 0; k < 3; k++)
            {
                float y = R(3.2f, 4.4f), dip = R(0.05f, 0.3f); Vector3 last = f.P(0.2f, y, 0.05f);
                for (int i = 1; i <= 6; i++) { float t = i / 6f; Vector3 p = f.P(Mathf.Lerp(0.2f, f.width - 0.2f, t), y - dip * 4f * t * (1f - t), 0.06f); s.Bar(MetalDark, last, p, 0.03f, 58); last = p; }
            }
        }

        /// <summary>The street floor: a stone foot, piers, and between them shops: sign, glass or boards or shutters, a door.</summary>
        private static void Shops(in Face f, Style st, float y0, float y1, System.Random rnd, int lod)
        {
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            int n = Mathf.Max(1, Mathf.RoundToInt(f.width / 6f));
            float w = f.width / n, pier = 0.75f, sign0 = y1 - 1.55f, sign1 = y1 - 0.65f;
            Front(f, st.basis, 0f, sign1, f.width, y1, 0.04f, All(57));
            Mould(f, st.basis, -0.15f, f.width + 0.15f, y1 - 0.2f, y1 + 0.1f, 0f, 0.22f, All(57));
            for (int i = 0; i <= n; i++)
            {
                float a = Mathf.Max(0f, i * w - pier * 0.5f), b = Mathf.Min(f.width, i * w + pier * 0.5f);
                Mould(f, st.basis, a, b, y0, sign1, -0.4f, 0.04f, new Dirt(48 + rnd.Next(8), a - 0.6f, y0, 2f, y1 - y0));
                Mould(f, st.basis, a - 0.05f, b + 0.05f, y0, y0 + 0.5f, -0.3f, 0.1f, All(58));
            }
            for (int i = 0; i < n; i++)
            {
                float a = i * w + pier * 0.5f, b = (i + 1) * w - pier * 0.5f;
                if (i == 0) a = pier * 0.5f; if (i == n - 1) b = f.width - pier * 0.5f;
                int kind = rnd.Next(5), units = Mathf.Max(2, Mathf.RoundToInt((b - a) / 1.35f)), door = rnd.Next(units);
                float u = (b - a) / units, d = -0.32f, foot = y0 + 0.55f;
                Front(f, MetalDark, a, sign0, b, sign1, -0.05f, All(58));
                if (rnd.Next(5) > 0) Sign(f, rnd.Next(12), a + 0.1f, sign0 + 0.05f, b - 0.1f, sign1 - 0.05f, 0.1f);
                Level(f, MetalDark, a, b, sign0, -0.05f, d, false, All(58));
                Level(f, Concrete, a, b, y0 + 0.01f, 0f, d, true, All(58));
                for (int k = 0; k < units; k++)
                {
                    float x0 = a + k * u, x1 = x0 + u;
                    if (k == door && kind != 1) { ShopFront(f, 3, rnd.Next(4), x0 + 0.06f, y0, x1 - 0.06f, y0 + 2.4f, d); ShopFront(f, 2, 0, x0, y0 + 2.4f, x1, sign0, d); continue; }
                    if (kind == 1) { ShopFront(f, 0, k % 4, x0, y0, x1, sign0, d + 0.06f); continue; }
                    Front(f, st.basis, x0, y0, x1, foot, d + 0.05f, All(58));
                    if (kind == 2 || rnd.Next(4) == 0) ShopFront(f, 1, rnd.Next(4), x0, foot, x1, sign0, d + 0.03f); else ShopFront(f, 2, rnd.Next(4), x0, foot, x1, sign0, d);
                    if (lod == 0) Mould(f, MetalDark, x0 - 0.03f, x0 + 0.03f, foot, sign0, d, d + 0.08f, All(58));
                }
                if (lod == 0 && rnd.Next(3) == 0)
                {
                    // an awning, torn at its hem
                    float o = R(0.9f, 1.3f), ya = sign0 + 0.02f; string m = rnd.Next(2) == 0 ? CityMaterials.Green : BrickDark;
                    s.Flat(m, f.P(a, ya - 0.75f, o), f.P(a, ya, 0.05f), f.P(b, ya, 0.05f), f.P(b, ya - 0.75f, o), 57);
                    s.Flat(m, f.P(b, ya - 0.76f, o), f.P(b, ya - 0.01f, 0.05f), f.P(a, ya - 0.01f, 0.05f), f.P(a, ya - 0.76f, o), 58);
                    for (float x = a; x < b - 0.05f; x += 0.4f) { float h = R(0.06f, 0.34f), x2 = Mathf.Min(b, x + 0.4f); s.Flat(m, f.P(x, ya - 0.75f - h, o), f.P(x, ya - 0.75f, o), f.P(x2, ya - 0.75f, o), f.P(x2, ya - 0.75f - h, o), 57); s.Flat(m, f.P(x2, ya - 0.75f - h, o), f.P(x2, ya - 0.75f, o), f.P(x, ya - 0.75f, o), f.P(x, ya - 0.75f - h, o), 58); }
                }
            }
        }
    }
}
