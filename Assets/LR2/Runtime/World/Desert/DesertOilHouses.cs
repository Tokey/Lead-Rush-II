using System;
using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>Workshop of corrugated sheet, block pump house, site cabins (one stacked) and shipping containers. Every door can be
    /// walked through, every house that can be entered has two.</summary>
    internal static class OilHouses
    {
        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        private static readonly Vector3 Up = Vector3.up;

        private enum Skin { Tin, Block, Cabin }

        /// <summary>An opening in a wall: distance of its middle from the start, width, sill and head heights.</summary>
        private readonly struct Hole
        {
            public readonly float at, wide, low, high;
            public Hole(float at, float wide, float low, float high) { this.at = at; this.wide = wide; this.low = low; this.high = high; }
        }
        private static Hole Door(float at, float wide = 1.6f, float high = 2.4f) => new Hole(at, wide, 0f, high);
        private static Hole Window(float at, float wide = 1.3f) => new Hole(at, wide, 1.15f, 2.05f);

        public static void Build(OilSite s)
        {
            Workshop(s);
            PumpHouse(s);
            // site cabins: one to walk into in the north with a second on top, one by the riverbed
            Cabin(s, "cabinA", OilSite.On(14.4f, 39.2f), 0f, 6.2f, Oil.Cream, true);
            Cabin(s, "cabinB", OilSite.On(14.9f, 39.3f) + Up * 2.82f, 4f, 5.6f, Oil.Blue, false);
            Cabin(s, "cabinC", OilSite.On(11.6f, -18f), 90f, 5.6f, Oil.Olive, true);
            Container(s, "boxA", OilSite.On(45.9f, 6.5f), 90f, Oil.Red);
            Container(s, "boxB", OilSite.On(45.85f, 6.8f) + Up * 2.6f, 88f, Oil.Cream);
            Container(s, "boxC", OilSite.On(45.9f, 13.4f), 93f, Oil.Blue);
            Container(s, "boxD", OilSite.On(45.8f, -12f), 90f, Oil.Olive);
            Container(s, "boxE", OilSite.On(45.8f, 29f), 86f, Oil.Rust);
            Container(s, "boxF", OilSite.On(11.8f, 33.2f), 0f, Oil.Rust);
        }

        // ------------------------------------------------------------------------------------------------ walls

        /// <summary>A wall from a to b (both on the floor) with its openings: colliders for what stands, and the skin of it.</summary>
        private static void Wall(OilSite s, string name, Vector3 a, Vector3 b, float high, Skin skin, Oil paint, params Hole[] holes)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            d /= len;
            // right of the wall's frame is along the wall
            var q = Quaternion.LookRotation(Vector3.Cross(d, Up));
            var rects = new List<Rect>();
            float from = 0f;
            Array.Sort(holes, (x, y) => x.at.CompareTo(y.at));
            foreach (var h in holes)
            {
                float l = h.at - h.wide * 0.5f, r = h.at + h.wide * 0.5f;
                if (l - from > 0.02f) rects.Add(new Rect(from, 0f, l - from, high));
                if (h.low > 0.02f) rects.Add(new Rect(l, 0f, h.wide, h.low));
                if (high - h.high > 0.02f) rects.Add(new Rect(l, h.high, h.wide, high - h.high));
                from = r;
            }
            if (len - from > 0.02f) rects.Add(new Rect(from, 0f, len - from, high));

            float thick = skin == Skin.Block ? 0.24f : 0.12f;
            var surface = skin == Skin.Block ? SurfaceType.Concrete : SurfaceType.Metal;
            foreach (var rc in rects) s.Block(name, a + d * rc.center.x + Up * rc.center.y, V(rc.width, rc.height, thick), q, surface);
            if (skin == Skin.Block) Rendered(s, name, a, q, len, high, thick, rects, holes);

            s.Draw(name, (p, rng) =>
            {
                p.At(a, q);
                foreach (var rc in rects)
                {
                    float cx = rc.center.x, cy = rc.center.y, w = rc.width, h = rc.height;
                    if (skin == Skin.Block) continue;      // Rendered()
                    float dent = OilSite.R(rng, 0f, 0.03f), where = OilSite.R(rng, -w * 0.3f, w * 0.3f);
                    p.Use(paint);
                    p.Sheet(V(cx, cy, -0.02f), w, h, Quaternion.identity, skin == Skin.Tin ? 0.19f : 0.3f, skin == Skin.Tin ? 0.045f : 0.028f,
                        o => new Vector3(0f, 0f, -dent * Mathf.Max(0f, 1f - (o - new Vector2(where, 0f)).magnitude * 1.4f)));
                    p.Use(Oil.Rust);
                    // posts at the edges, rails at foot and head, a girt between
                    p.Box(rc.xMin + 0.03f, cy, 0f, 0.07f, h, 0.09f);
                    p.Box(rc.xMax - 0.03f, cy, 0f, 0.07f, h, 0.09f);
                    p.Box(cx, rc.yMin + 0.05f, 0f, w, 0.1f, 0.1f);
                    p.Box(cx, rc.yMax - 0.04f, 0f, w, 0.08f, 0.1f);
                    if (h > 1.8f) p.Box(cx, cy, -0.045f, w, 0.06f, 0.03f);
                    if (skin == Skin.Tin && w > 0.8f && h > 1.2f)
                    {
                        p.Use(Oil.Soot, true);
                        for (int i = 0; i < 4; i++)
                        {
                            var at = V(rc.xMin + OilSite.R(rng, 0.2f, w - 0.2f), rc.yMin + OilSite.R(rng, 0.5f, h - 0.3f), 0f);
                            foreach (float side in new[] { -1f, 1f }) p.Disc(at + V(0f, 0f, side * 0.028f - 0.006f), Vector3.forward, OilSite.R(rng, 0.012f, 0.03f), 0.012f, 7);
                        }
                    }
                }
                // frames round the openings, broken glass left in the windows
                foreach (var h in holes)
                {
                    float l = h.at - h.wide * 0.5f, r = h.at + h.wide * 0.5f, top = Mathf.Min(h.high, high);
                    p.Use(Oil.Rust);
                    p.Box(l - 0.035f, (h.low + top) * 0.5f, 0f, 0.07f, top - h.low, thick + 0.07f);
                    p.Box(r + 0.035f, (h.low + top) * 0.5f, 0f, 0.07f, top - h.low, thick + 0.07f);
                    p.Box(h.at, top + 0.035f, 0f, h.wide + 0.14f, 0.07f, thick + 0.07f);
                    if (h.low <= 0.02f) { p.Box(h.at, 0.015f, 0f, h.wide, 0.05f, thick + 0.12f); continue; }
                    p.Box(h.at, h.low - 0.035f, 0f, h.wide + 0.14f, 0.07f, thick + 0.12f);
                    p.Box(h.at, (h.low + top) * 0.5f, 0f, 0.035f, top - h.low, 0.04f);
                    // the window bars, one bent out
                    p.Use(Oil.Rust, true);
                    for (int i = 1; i < 4; i++)
                    {
                        float x = l + (r - l) * i / 4f, out_ = i == 3 ? 0.14f : 0f;
                        p.Tube(0.011f, 0.08f, 5, V(x, h.low, 0f), V(x + out_ * 0.3f, (h.low + top) * 0.5f, out_), V(x, top, 0f));
                    }
                }
            });
        }

        /// <summary>Block wall under mud render: a plinth of real sized concrete blocks (40 x 20 cm) shows below, the render above has
        /// fallen off in places, a coping on top, bullet pocks, a conduit run.</summary>
        private static void Rendered(OilSite s, string name, Vector3 a, Quaternion q, float len, float high, float thick, List<Rect> rects, Hole[] holes)
        {
            const float Plinth = 0.62f, Course = 0.205f, Long = 0.41f;
            s.Draw(name + "render", (p, rng) =>
            {
                p.At(a, q);
                void Blocks(float x0, float x1, float y0, float y1)
                {
                    for (float y = y0; y < y1 - 0.02f; y += Course)
                    {
                        float hh = Mathf.Min(Course, y1 - y), x = x0, first = Mathf.Repeat(y / Course, 2f) < 1f ? Long : Long * 0.5f;
                        while (x < x1 - 0.02f)
                        {
                            float ww = Mathf.Min(x == x0 ? first : Long, x1 - x);
                            p.Box(V(x + ww * 0.5f, y + hh * 0.5f, OilSite.R(rng, -0.004f, 0.004f)), V(ww - 0.012f, hh - 0.012f, thick), Quaternion.identity, 0.012f);
                            x += ww;
                        }
                    }
                }
                foreach (var rc in rects)
                {
                    float top = Mathf.Min(rc.yMax, Plinth);
                    p.Use(Oil.Concrete);
                    if (rc.yMin < Plinth) Blocks(rc.xMin, rc.xMax, rc.yMin, top);
                    float low = Mathf.Max(rc.yMin, Plinth);
                    if (rc.yMax > low)
                    {
                        p.Use(Oil.Render);
                        p.Box(V(rc.center.x, (low + rc.yMax) * 0.5f, 0f), V(rc.width, rc.yMax - low, thick + 0.012f), Quaternion.identity, 0.006f);
                    }
                    if (rc.yMax < high - 0.02f) continue;
                    p.Use(Oil.Concrete);
                    for (float x = rc.xMin; x < rc.xMax - 0.05f; x += 0.6f)
                    {
                        float ww = Mathf.Min(0.6f, rc.xMax - x);
                        if (rng.Next(9) != 0) p.Box(V(x + ww * 0.5f, high + 0.04f, 0f), V(ww - 0.012f, 0.08f, thick + 0.1f), Quaternion.Euler(0f, 0f, OilSite.R(rng, -1.5f, 1.5f)), 0.016f);
                    }
                }
                foreach (var h in holes)
                {
                    p.Use(Oil.Concrete);
                    p.Box(h.at, h.high + 0.14f, 0f, h.wide + 0.4f, 0.16f, thick + 0.05f);
                    if (h.low > 0.05f) p.Box(h.at, h.low - 0.1f, 0f, h.wide + 0.24f, 0.09f, thick + 0.16f);
                }
                // fallen render (the blocks' grey shows) and pocks, on both faces
                for (int i = 0; i < 34; i++)
                {
                    var rc = rects[rng.Next(rects.Count)];
                    if (rc.yMax < 1f || rc.width < 0.5f) continue;
                    float big = i < 6 ? OilSite.R(rng, 0.1f, 0.3f) : OilSite.R(rng, 0.018f, 0.05f);
                    float x = OilSite.R(rng, rc.xMin + big, rc.xMax - big), y = OilSite.R(rng, Mathf.Max(rc.yMin, Plinth) + big, rc.yMax - big);
                    if (y < rc.yMin + big) continue;
                    p.Use(i < 6 ? Oil.Concrete : Oil.Soot, true);
                    float side = i % 2 == 0 ? 1f : -1f, z = side * (thick * 0.5f + 0.01f + i * 0.0001f);
                    var mid = V(x, y, z);
                    for (int k = 0; k < 7; k++)
                    {
                        float a0 = k * 0.898f, a1 = a0 + 0.898f, r0 = big * (0.55f + 0.6f * Mathf.Abs(Mathf.Sin(k * 3.1f + i))), r1 = big * (0.55f + 0.6f * Mathf.Abs(Mathf.Sin((k + 1) % 7 * 3.1f + i)));
                        Vector3 one = mid + V(Mathf.Cos(a0) * r0, Mathf.Sin(a0) * r0, 0f), two = mid + V(Mathf.Cos(a1) * r1, Mathf.Sin(a1) * r1, 0f);
                        p.Quad(mid, side > 0f ? one : two, side > 0f ? two : one, mid, V(0f, 0f, side));
                    }
                }
                p.Use(Oil.Dark, true);
                foreach (float side in new[] { -1f, 1f })
                {
                    float z = side * (thick * 0.5f + 0.045f);
                    p.Rod(V(0.25f, high - 0.3f, z), V(len - 0.25f, high - 0.36f, z), 0.022f, 6);
                    p.Rod(V(len - 0.25f, high - 0.36f, z), V(len - 0.25f, 0.2f, z), 0.022f, 6);
                    p.Box(len - 0.25f, 1.35f, z, 0.24f, 0.32f, 0.08f, 0.014f);
                }
            });
        }

        // ------------------------------------------------------------------------------------------------ workshop

        private static void Workshop(OilSite s)
        {
            const float X0 = 36.4f, X1 = 45.6f, Z0 = -42.8f, Z1 = -35.6f, H = 3.2f, Ridge = 4.3f;
            float g = OilSite.G(41f, -39f);
            Vector3 C(float x, float z) => V(x, g, z);
            Wall(s, "shopW", C(X0, Z0), C(X0, Z1), H, Skin.Tin, Oil.Tin, Door(4.4f, 1.8f, 2.5f));
            Wall(s, "shopN", C(X0, Z1), C(X1, Z1), H, Skin.Tin, Oil.Tin, Door(3.2f, 3.0f, 2.75f), Window(6.9f));
            Wall(s, "shopE", C(X1, Z1), C(X1, Z0), H, Skin.Tin, Oil.Tin, Window(2.2f), Window(5.0f));
            Wall(s, "shopS", C(X1, Z0), C(X0, Z0), H, Skin.Tin, Oil.Tin, Window(2.4f, 1.6f), Window(6.4f, 1.6f));
            float mid = (Z0 + Z1) * 0.5f, half = (Z1 - Z0) * 0.5f + 0.25f;
            float slope = Mathf.Atan2(Ridge - H, half) * Mathf.Rad2Deg, run = Mathf.Sqrt(half * half + (Ridge - H) * (Ridge - H));
            for (int side = -1; side <= 1; side += 2)
                s.Block("shopRoof", V((X0 + X1) * 0.5f, g + (H + Ridge) * 0.5f + 0.03f, mid + side * half * 0.5f), V(X1 - X0 + 0.5f, 0.1f, run), Quaternion.Euler(side * slope, 0f, 0f), SurfaceType.Metal);
            // things inside, against the walls
            s.Block("Bench", V(43.2f, g + 0.47f, Z0 + 0.55f), V(3.2f, 0.94f, 0.75f), SurfaceType.Wood);
            s.Block("Shelves", V(X1 - 0.4f, g + 1.1f, -39.6f), V(0.55f, 2.2f, 2.6f));
            s.Block("EngineStand", V(40.6f, g + 0.6f, -39.4f), V(1.3f, 1.2f, 0.85f));
            s.Block("Tyres", V(37.2f, g + 0.45f, -42.0f), V(1.0f, 0.9f, 1.0f), SurfaceType.Wood);
            s.Lamp(V(41f, g + 2.85f, mid), 9f, 5200f);
            s.Draw("shop", (p, r) =>
            {
                p.At(V(0f, g, 0f));
                p.Use(Oil.Concrete);
                p.Box((X0 + X1) * 0.5f, -0.04f, mid, X1 - X0, 0.12f, Z1 - Z0, 0.02f);
                // roof sheets, two of them gone, on three trusses and purlins
                for (int side = -1; side <= 1; side += 2)
                {
                    var q = Quaternion.Euler(side * slope, 0f, 0f) * Quaternion.Euler(90f, 0f, 0f);
                    float w = (X1 - X0 + 0.5f) / 7f;
                    for (int i = 0; i < 7; i++)
                    {
                        if (side == 1 && i == 2 || side == -1 && i == 5) continue;
                        p.Use(i % 3 == 1 ? Oil.Rust : Oil.Tin);
                        float lift = side == 1 && i == 3 ? 0.14f : 0f;
                        p.Sheet(V(X0 - 0.25f + w * (i + 0.5f), (H + Ridge) * 0.5f + 0.07f + lift + (i % 2) * 0.008f, mid + side * half * 0.5f), w + 0.03f, run, q, 0.19f, 0.04f);
                    }
                    p.Use(Oil.Rust);
                    foreach (float f in new[] { 0.08f, 0.52f, 0.95f })
                        p.Box((X0 + X1) * 0.5f, Mathf.Lerp(H, Ridge, f) - 0.02f, mid + side * half * (1f - f), X1 - X0 + 0.3f, 0.07f, 0.07f);
                }
                foreach (float x in new[] { X0 + 0.1f, 39.5f, 42.6f, X1 - 0.1f })
                {
                    p.Use(Oil.Rust);
                    p.Box(x, H - 0.03f, mid, 0.08f, 0.1f, Z1 - Z0);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        p.Rod(V(x, H - 0.03f, mid + side * half), V(x, Ridge - 0.08f, mid), 0.035f, 4);
                        p.Rod(V(x, H, mid + side * half * 0.5f), V(x, (H + Ridge) * 0.5f, mid + side * half * 0.5f), 0.022f, 4);
                        p.Rod(V(x, H, mid), V(x, (H + Ridge) * 0.5f, mid + side * half * 0.5f), 0.022f, 4);
                    }
                    p.Rod(V(x, H, mid), V(x, Ridge - 0.1f, mid), 0.025f, 4);
                }
                // gable ends
                p.Use(Oil.Tin);
                foreach (float x in new[] { X0, X1 })
                    for (int i = 0; i < 16; i++)
                    {
                        float z = Mathf.Lerp(Z0, Z1, (i + 0.5f) / 16f), tall = (Ridge - H) * (1f - Mathf.Abs(z - mid) / half);
                        p.Box(x + (i % 2) * 0.02f, H + tall * 0.5f, z, 0.015f, tall, (Z1 - Z0) / 16f + 0.005f, 0f);
                    }
                // the roller door rolled up above the wide opening
                p.Use(Oil.Steel);
                p.Disc(V(X0 + 1.6f, 2.93f, Z1 + 0.14f), Vector3.right, 0.17f, 3.2f, 14);
                p.Sheet(V(X0 + 3.2f, 2.66f, Z1 + 0.29f), 3.0f, 0.3f, Quaternion.Euler(0f, 0f, 90f) , 0.08f, 0.02f);
                Bench(p, r, V(43.2f, 0f, Z0 + 0.55f));
                Shelves(p, r, V(X1 - 0.4f, 0f, -39.6f));
                Engine(p, V(40.6f, 0f, -39.4f));
                Tyres(p, r, V(37.2f, 0f, -42.0f));
                // chain hoist and the lamp under the truss
                p.Use(Oil.Dark, true);
                p.Rod(V(40.6f, H, -39.4f), V(40.6f, 2.0f, -39.4f), 0.012f, 4);
                p.Tube(0.015f, 0.05f, 5, V(40.6f, 2.0f, -39.4f), V(40.68f, 1.9f, -39.4f), V(40.6f, 1.82f, -39.4f), V(40.54f, 1.9f, -39.4f));
                p.Use(Oil.Yellow, true);
                p.Box(40.6f, H - 0.18f, -39.4f, 0.2f, 0.24f, 0.18f, 0.05f);
                p.Use(Oil.Dark, true);
                p.Rod(V(41f, H, mid), V(41f, 3.0f, mid), 0.008f, 4);
                p.Lathe(V(41f, 2.86f, mid), Up, 14, new Vector2(0.2f, 0f), new Vector2(0.06f, 0.16f), new Vector2(0f, 0.17f));
                p.Use(Oil.Lamp, true);
                p.Disc(V(41f, 2.84f, mid), Up, 0.07f, 0.05f, 10);
            });
            s.Drift(C(X0 - 0.06f, Z0), C(X0 - 0.06f, -40.0f), Vector3.left, 0.8f, 0.2f, 201);
            s.Drift(C(X1, Z1 + 0.07f), C(41.6f, Z1 + 0.07f), Vector3.forward, 0.9f, 0.22f, 202);
        }

        private static void Bench(OilPen p, System.Random r, Vector3 at)
        {
            p.Use(Oil.Wood);
            for (int i = 0; i < 4; i++) p.Box(at.x, 0.9f, at.z - 0.28f + i * 0.19f, 3.2f, 0.07f, 0.175f, 0.008f);
            p.Use(Oil.Rust);
            for (int i = 0; i < 6; i++) p.Box(at.x - 1.5f + i % 3 * 1.5f, 0.43f, at.z + (i / 3) * 0.56f - 0.28f, 0.07f, 0.88f, 0.07f);
            p.Box(at.x, 0.3f, at.z, 3.0f, 0.03f, 0.55f);
            p.Use(Oil.Red, true);
            p.Box(at.x - 1.0f, 1.04f, at.z, 0.5f, 0.2f, 0.24f, 0.03f);
            p.Tube(0.012f, 0.03f, 5, V(at.x - 1.14f, 1.14f, at.z), V(at.x - 1.14f, 1.2f, at.z), V(at.x - 0.86f, 1.2f, at.z), V(at.x - 0.86f, 1.14f, at.z));
            p.Use(Oil.Dark, true);
            p.Box(at.x + 1.2f, 1.02f, at.z + 0.12f, 0.2f, 0.16f, 0.26f, 0.04f);
            p.Rod(V(at.x + 1.2f, 1.05f, at.z + 0.2f), V(at.x + 1.2f, 1.05f, at.z + 0.45f), 0.018f, 6);
            for (int i = 0; i < 9; i++)
            {
                var a = V(at.x + OilSite.R(r, -0.6f, 0.9f), 0.95f, at.z + OilSite.R(r, -0.25f, 0.25f));
                float ang = OilSite.R(r, 0f, 6.28f);
                p.Rod(a, a + V(Mathf.Cos(ang) * 0.3f, 0f, Mathf.Sin(ang) * 0.3f), 0.016f, 6);
            }
        }

        private static void Shelves(OilPen p, System.Random r, Vector3 at)
        {
            p.Use(Oil.Steel);
            foreach (float z in new[] { -1.3f, 0f, 1.3f })
                foreach (float x in new[] { -0.27f, 0.27f }) p.Box(at.x + x, 1.1f, at.z + z, 0.04f, 2.2f, 0.04f);
            foreach (float y in new[] { 0.2f, 0.85f, 1.5f, 2.15f }) p.Box(at.x, y, at.z, 0.58f, 0.03f, 2.64f, 0.004f);
            foreach (float y in new[] { 0.22f, 0.87f, 1.52f })
                for (float z = -1.15f; z < 1.1f; )
                {
                    float w = OilSite.R(r, 0.22f, 0.5f), h = OilSite.R(r, 0.16f, 0.42f);
                    int k = r.Next(5);
                    if (k < 4)
                    {
                        p.Use(k == 0 ? Oil.Olive : k == 1 ? Oil.Wood : k == 2 ? Oil.Red : Oil.Steel, true);
                        if (k == 3) p.Disc(V(at.x, y, at.z + z + w * 0.5f), Up, w * 0.4f, h, 14);
                        else p.Box(V(at.x, y + h * 0.5f, at.z + z + w * 0.5f), V(0.42f, h, w - 0.04f), Quaternion.Euler(0f, r.Next(14) - 7, 0f), 0.02f);
                    }
                    z += w;
                }
        }

        private static void Engine(OilPen p, Vector3 at)
        {
            p.Use(Oil.Rust);
            foreach (float z in new[] { -0.3f, 0.3f })
            {
                p.Box(at.x, 0.06f, at.z + z, 1.3f, 0.09f, 0.09f);
                p.Box(at.x - 0.5f, 0.35f, at.z + z, 0.07f, 0.55f, 0.07f);
                p.Box(at.x + 0.5f, 0.35f, at.z + z, 0.07f, 0.55f, 0.07f);
                p.Box(at.x, 0.62f, at.z + z, 1.1f, 0.07f, 0.07f);
            }
            p.Use(Oil.Dark);
            p.Box(at.x, 0.85f, at.z, 0.9f, 0.42f, 0.46f, 0.08f);
            p.Disc(V(at.x - 0.62f, 0.82f, at.z), Vector3.right, 0.24f, 0.16f, 18);
            p.Use(Oil.Steel);
            for (int i = 0; i < 4; i++)
            {
                p.Disc(V(at.x - 0.3f + i * 0.2f, 1.05f, at.z - 0.08f), Up, 0.075f, 0.16f, 12);
                p.Tube(0.035f, 0.08f, 7, V(at.x - 0.3f + i * 0.2f, 0.92f, at.z + 0.2f), V(at.x - 0.3f + i * 0.2f, 0.92f, at.z + 0.36f), V(at.x - 0.2f + i * 0.2f, 0.62f, at.z + 0.36f));
            }
        }

        private static void Tyres(OilPen p, System.Random r, Vector3 at)
        {
            p.Use(Oil.Rubber);
            for (int i = 0; i < 4; i++)
                p.Lathe(at + V(OilSite.R(r, -0.05f, 0.05f), i * 0.235f, OilSite.R(r, -0.05f, 0.05f)), Up, 18, new Vector2(0.28f, 0.03f), new Vector2(0.34f, 0f), new Vector2(0.46f, 0.02f), new Vector2(0.49f, 0.06f), new Vector2(0.49f, 0.18f), new Vector2(0.46f, 0.22f), new Vector2(0.34f, 0.23f), new Vector2(0.28f, 0.2f), new Vector2(0.28f, 0.03f));
        }

        // ------------------------------------------------------------------------------------------------ pump house

        private static void PumpHouse(OilSite s)
        {
            const float X0 = 38.6f, X1 = 44.4f, Z0 = 33.4f, Z1 = 38.8f, H = 3.0f;
            float g = OilSite.G(41.5f, 36f);
            Vector3 C(float x, float z) => V(x, g, z);
            Wall(s, "pumpW", C(X0, Z0), C(X0, Z1), H, Skin.Block, Oil.Concrete, Door(1.6f, 1.5f, 2.4f));
            Wall(s, "pumpN", C(X0, Z1), C(X1, Z1), H, Skin.Block, Oil.Concrete, Window(2.9f));
            Wall(s, "pumpE", C(X1, Z1), C(X1, Z0), H, Skin.Block, Oil.Concrete, Window(1.5f, 1.0f), Window(3.9f, 1.0f));
            Wall(s, "pumpS", C(X1, Z0), C(X0, Z0), H, Skin.Block, Oil.Concrete, Door(1.7f, 1.6f, 2.4f), Window(4.2f, 1.1f));
            s.Block("pumpRoof", V((X0 + X1) * 0.5f, g + H + 0.11f, (Z0 + Z1) * 0.5f), V(X1 - X0 + 0.5f, 0.22f, Z1 - Z0 + 0.5f), SurfaceType.Concrete);
            s.Block("Pumps", V(43.2f, g + 0.45f, 36.9f), V(1.3f, 0.9f, 2.4f));
            s.Lamp(V(41.5f, g + 2.6f, 36.1f), 7f, 2600f);
            s.Draw("pumphouse", (p, r) =>
            {
                p.At(V(0f, g, 0f));
                float cx = (X0 + X1) * 0.5f, cz = (Z0 + Z1) * 0.5f;
                p.Use(Oil.Concrete);
                p.Box(cx, -0.04f, cz, X1 - X0, 0.12f, Z1 - Z0, 0.02f);
                p.Box(cx, H + 0.11f, cz, X1 - X0 + 0.5f, 0.22f, Z1 - Z0 + 0.5f, 0.05f);
                // parapet with a corner shot away
                for (float x = X0; x < X1 - 0.1f; x += 0.58f)
                {
                    if (x < X0 + 1.3f) p.Box(V(x + 0.3f, H + 0.28f, Z0), V(0.4f, 0.14f, 0.24f), Quaternion.Euler(0f, r.Next(30) - 15, r.Next(16) - 8), 0.04f);
                    else p.Box(x + 0.29f, H + 0.4f, Z0 - 0.1f, 0.565f, 0.36f, 0.2f, 0.03f);
                    p.Box(x + 0.29f, H + 0.4f, Z1 + 0.1f, 0.565f, 0.36f, 0.2f, 0.03f);
                }
                for (float z = Z0 + 0.3f; z < Z1 - 0.3f; z += 0.58f)
                {
                    p.Box(X0 - 0.1f, H + 0.4f, z + 0.29f, 0.2f, 0.36f, 0.565f, 0.03f);
                    p.Box(X1 + 0.1f, H + 0.4f, z + 0.29f, 0.2f, 0.36f, 0.565f, 0.03f);
                }
                p.Use(Oil.Rust);
                p.Tube(0.13f, 0.3f, 10, V(X1 - 0.8f, H, Z1 - 0.9f), V(X1 - 0.8f, H + 1.2f, Z1 - 0.9f), V(X1 - 0.8f, H + 1.2f, Z1 - 0.3f));
                // the pumps and their pipes
                for (int i = 0; i < 2; i++)
                {
                    float z = 36.3f + i * 1.15f;
                    p.Use(Oil.Concrete);
                    p.Box(43.2f, 0.1f, z, 1.4f, 0.22f, 0.7f, 0.04f);
                    p.Use(i == 0 ? Oil.Blue : Oil.Red);
                    p.Disc(V(43.0f, 0.55f, z), Vector3.right, 0.27f, 0.7f, 16);
                    for (int k = 0; k < 6; k++) p.Disc(V(43.08f + k * 0.09f, 0.55f, z), Vector3.right, 0.3f, 0.02f, 16);
                    p.Use(Oil.Dark);
                    p.Disc(V(42.62f, 0.55f, z), Vector3.right, 0.31f, 0.3f, 16);
                    p.Box(43.35f, 0.3f, z, 0.45f, 0.2f, 0.36f);
                    p.Use(Oil.Rust);
                    p.Tube(0.08f, 0.2f, 9, V(42.75f, 0.8f, z), V(42.75f, 1.5f + i * 0.3f, z), V(X1 - 0.1f, 1.5f + i * 0.3f, z));
                    p.Use(Oil.Red, true);
                    OilWells.Wheel(p, V(42.75f, 1.2f, z - 0.16f), Vector3.back, 0.12f);
                }
                p.Use(Oil.Steel);
                p.Box(40.0f, 1.3f, Z1 - 0.24f, 0.9f, 1.2f, 0.22f, 0.03f);
                p.Use(Oil.Dark, true);
                for (int i = 0; i < 3; i++) p.Disc(V(39.75f + i * 0.25f, 1.6f, Z1 - 0.37f), Vector3.back, 0.07f, 0.04f, 12);
                p.Tube(0.018f, 0.1f, 5, V(40.0f, 1.9f, Z1 - 0.15f), V(40.0f, 2.85f, Z1 - 0.15f), V(41.5f, 2.92f, 36.1f));
                p.Use(Oil.Lamp, true);
                p.Box(41.5f, 2.9f, 36.1f, 0.5f, 0.06f, 0.14f);
            });
            s.Drift(C(X0 - 0.13f, Z0 + 2.7f), C(X0 - 0.13f, Z1), Vector3.left, 0.9f, 0.3f, 203);
            s.Drift(C(X1 + 0.13f, Z1), C(X1 + 0.13f, Z0), Vector3.right, 0.7f, 0.26f, 204);
        }

        // ------------------------------------------------------------------------------------------------ cabins and containers

        // a site cabin, its length along its x; the doors: one in the long front, one in an end
        private static void Cabin(OilSite s, string name, Vector3 at, float yaw, float len, Oil paint, bool enter)
        {
            const float Wide = 2.7f, H = 2.6f;
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 P(float x, float y, float z) => at + q * V(x, y, z);
            float x0 = -len * 0.5f, x1 = len * 0.5f, z0 = -Wide * 0.5f, z1 = Wide * 0.5f, floor = 0.06f;
            var front = enter ? new[] { Door(1.3f, 1.3f, 2.3f), Window(len - 1.6f) } : new[] { Window(1.3f), Window(len - 1.6f) };
            var end = enter ? new[] { Door(Wide * 0.5f, 1.35f, 2.3f) } : Array.Empty<Hole>();
            Wall(s, name + "F", P(x0, floor, z0), P(x1, floor, z0), H, Skin.Cabin, paint, front);
            Wall(s, name + "R", P(x1, floor, z0), P(x1, floor, z1), H, Skin.Cabin, paint, end);
            Wall(s, name + "B", P(x1, floor, z1), P(x0, floor, z1), H, Skin.Cabin, paint, Window(len * 0.5f));
            Wall(s, name + "L", P(x0, floor, z1), P(x0, floor, z0), H, Skin.Cabin, paint);
            s.Block(name + "Roof", P(0f, H + 0.14f, 0f), V(len + 0.16f, 0.16f, Wide + 0.16f), q);
            if (enter) s.Block(name + "Desk", P(len * 0.5f - 1.5f, 0.45f, z1 - 0.42f), V(1.5f, 0.84f, 0.65f), q, SurfaceType.Wood);
            s.Draw(name + "body", (p, r) =>
            {
                p.At(at, q);
                p.Use(Oil.Dark);
                p.Box(0f, -0.02f, 0f, len, 0.15f, Wide, 0.02f);
                p.Use(Oil.Rust);
                p.Box(0f, H + 0.14f, 0f, len + 0.16f, 0.16f, Wide + 0.16f, 0.04f);
                p.Use(Oil.Tin);
                for (int i = 0; i < 4; i++) p.Sheet(V(x0 + len * (i + 0.5f) / 4f, H + 0.235f, 0f), len / 4f, Wide, Quaternion.Euler(90f, 0f, 0f), 0.24f, 0.022f, null, false);
                p.Use(Oil.Steel);
                p.Box(len * 0.18f, H + 0.42f, 0.2f, 0.95f, 0.36f, 0.75f, 0.06f);
                p.Use(Oil.Dark, true);
                p.Disc(V(len * 0.18f, H + 0.6f, 0.2f), Up, 0.27f, 0.025f, 16);
                for (int i = 0; i < 6; i++) p.Box(len * 0.18f, H + 0.28f + i * 0.055f, -0.19f, 0.8f, 0.022f, 0.02f, 0.003f);
                if (!enter) return;
                // the door leaf hangs open outside, a desk, a locker and papers inside
                p.Use(paint);
                p.Box(V(x0 + 0.62f - 0.3f, 1.18f, z0 - 0.62f), V(0.055f, 2.2f, 1.2f), Quaternion.Euler(0f, 26f, 0f), 0.012f);
                p.Use(Oil.Wood);
                p.Box(len * 0.5f - 1.5f, 0.85f, z1 - 0.42f, 1.5f, 0.05f, 0.65f, 0.008f);
                p.Use(Oil.Steel);
                for (int i = 0; i < 4; i++) p.Box(len * 0.5f - 2.2f + i % 2 * 1.4f, 0.42f, z1 - 0.7f + i / 2 * 0.55f, 0.05f, 0.82f, 0.05f);
                p.Box(x0 + 0.42f, 0.98f, z1 - 0.34f, 0.55f, 1.84f, 0.45f, 0.02f);
                p.Use(Oil.Dark, true);
                p.Box(x0 + 0.42f, 0.98f, z1 - 0.575f, 0.012f, 1.75f, 0.008f, 0f);
                p.Box(len * 0.5f - 1.3f, 1.08f, z1 - 0.35f, 0.42f, 0.34f, 0.3f, 0.03f);
                p.Use(Oil.Cream, true);
                for (int i = 0; i < 8; i++)
                    p.Box(V(OilSite.R(r, x0 + 0.5f, x1 - 0.5f), 0.065f + i * 0.001f, OilSite.R(r, -0.9f, 0.6f)), V(0.21f, 0.004f, 0.3f), Quaternion.Euler(0f, r.Next(360), 0f), 0f);
            });
        }

        private static void Container(OilSite s, string name, Vector3 at, float yaw, Oil paint)
        {
            const float L = 6.06f, W = 2.44f, H = 2.59f;
            var q = Quaternion.Euler(0f, yaw, 0f);   // length along its x, the doors at +x
            s.Block(name, at + Up * (H * 0.5f - 0.04f), V(L, H, W), q);
            s.Draw(name, (p, r) =>
            {
                p.At(at - Up * 0.04f, q);
                for (int side = -1; side <= 1; side += 2)
                {
                    float dx = OilSite.R(r, -2f, 2f), dent = OilSite.R(r, 0.01f, 0.07f);
                    p.Use(paint);
                    p.Sheet(V(0f, H * 0.5f, side * (W * 0.5f - 0.045f)), L - 0.2f, H - 0.24f, Quaternion.Euler(0f, side < 0 ? 180f : 0f, 0f), 0.28f, 0.036f,
                        o => new Vector3(0f, 0f, -dent * Mathf.Max(0f, 1f - (o - new Vector2(dx, -0.3f)).magnitude)), false);
                    p.Use(Oil.Rust);
                    p.Box(0f, 0.08f, side * (W * 0.5f - 0.06f), L, 0.16f, 0.12f, 0.015f);
                    p.Use(paint);
                    p.Box(0f, H - 0.06f, side * (W * 0.5f - 0.055f), L, 0.12f, 0.11f, 0.015f);
                    for (int e = -1; e <= 1; e += 2)
                    {
                        p.Box(e * (L * 0.5f - 0.06f), H * 0.5f, side * (W * 0.5f - 0.06f), 0.12f, H, 0.12f, 0.015f);
                        p.Use(Oil.Dark, true);
                        p.Box(e * (L * 0.5f - 0.06f), 0.06f, side * (W * 0.5f - 0.06f), 0.17f, 0.12f, 0.17f);
                        p.Box(e * (L * 0.5f - 0.06f), H - 0.06f, side * (W * 0.5f - 0.06f), 0.17f, 0.12f, 0.17f);
                        p.Use(paint);
                    }
                }
                p.Sheet(V(-L * 0.5f + 0.045f, H * 0.5f, 0f), W - 0.2f, H - 0.24f, Quaternion.Euler(0f, -90f, 0f), 0.28f, 0.036f, null, false);
                p.Box(0f, H - 0.02f, 0f, L - 0.12f, 0.03f, W - 0.14f, 0.005f);
                for (float x = -2.5f; x < 2.6f; x += 0.5f) p.Box(x, H + 0.004f, 0f, 0.2f, 0.024f, W - 0.3f, 0.008f);
                for (int e = -1; e <= 1; e += 2)
                {
                    p.Box(e * (L * 0.5f - 0.05f), H - 0.07f, 0f, 0.1f, 0.13f, W - 0.1f, 0.012f);
                    p.Box(e * (L * 0.5f - 0.05f), 0.08f, 0f, 0.1f, 0.16f, W - 0.1f, 0.012f);
                }
                // two door leaves with their lock rods
                foreach (float z in new[] { -0.57f, 0.57f })
                {
                    p.Use(paint);
                    p.Box(L * 0.5f - 0.06f, H * 0.5f, z, 0.05f, H - 0.3f, 1.11f, 0.01f);
                    foreach (float y in new[] { 0.55f, 1.3f, 2.05f }) p.Box(L * 0.5f - 0.03f, y, z, 0.03f, 0.09f, 1.0f, 0.008f);
                    p.Use(Oil.Steel);
                    foreach (float dz in new[] { -0.27f, 0.27f })
                    {
                        p.Rod(V(L * 0.5f, 0.16f, z + dz), V(L * 0.5f, H - 0.16f, z + dz), 0.018f, 6);
                        p.Box(L * 0.5f + 0.01f, 1.1f, z + dz + 0.1f, 0.02f, 0.035f, 0.24f, 0.004f);
                    }
                }
            });
            if (at.y < 1f) s.Drift(at + q * V(-2.9f, 0f, -1.22f), at + q * V(2.9f, 0f, -1.22f), q * Vector3.back, 0.65f, 0.19f, name.Length * 7 + (int)(at.z * 3f));
        }
    }
}
