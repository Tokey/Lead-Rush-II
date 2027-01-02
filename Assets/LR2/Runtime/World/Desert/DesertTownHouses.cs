using System;
using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Desert
{
    /// <summary>Doors, shutters, grilles, roofs with joists and parapets, stairs, arches and whole houses.</summary>
    public static partial class TownBuild
    {
        public const float Slab = 0.28f;

        private static void DoorFit(TownKit k, System.Random rng, WallSpec w, Opening o, Func<float, float, float, Vector3> P, Vector3 along, Vector3 n)
        {
            var q = Quaternion.LookRotation(n);
            float d = w.thick * 0.5f, mid = (o.u0 + o.u1) * 0.5f, wide = o.u1 - o.u0;
            foreach (float u in new[] { o.u0 + 0.045f, o.u1 - 0.045f })
                k.Box(TM.Wood, P(u, o.v1 * 0.5f, d - 0.1f), q, new Vector3(0.09f, o.v1, 0.16f));
            k.Box(TM.Wood, P(mid, o.v1 + 0.08f, 0.02f), q, new Vector3(wide + 0.42f, 0.16f, w.thick + 0.08f), 0, 0.015f, rng);
            k.Box(TM.Mortar, P(mid, 0.015f, 0f), q, new Vector3(wide - 0.06f, 0.07f, w.thick + 0.12f), 1, 0.01f, rng);
            if (!o.leaf) return;
            // the leaf stands open into the room, out of the way
            float a = TownKit.R(rng, 92f, 112f) * Mathf.Deg2Rad, long_ = wide - 0.16f, high = o.v1 - 0.09f;
            Vector3 dir = along * Mathf.Cos(a) - n * Mathf.Sin(a);
            Vector3 hinge = P(o.u0 + 0.11f, 0.04f, -d + 0.05f);
            var turn = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up));
            TM paint = rng.Next(3) == 0 ? TM.Wood : rng.Next(2) == 0 ? TM.WoodBlue : TM.WoodGreen;
            float each = long_ / 5f;
            for (int i = 0; i < 5; i++)
            {
                float tall = high - (rng.Next(6) == 0 ? TownKit.R(rng, 0.3f, 0.9f) : TownKit.R(rng, 0f, 0.03f));
                k.Box(paint, hinge + dir * (each * (i + 0.5f)) + Vector3.up * (tall * 0.5f), turn, new Vector3(each - 0.012f, tall, 0.045f));
            }
            foreach (float y in new[] { 0.28f, high - 0.3f })
            {
                k.Box(TM.Wood, hinge + dir * (long_ * 0.5f) + Vector3.up * y, turn, new Vector3(long_, 0.11f, 0.075f));
                k.Box(TM.Iron, hinge + dir * 0.2f + Vector3.up * y, turn, new Vector3(0.4f, 0.035f, 0.09f));
            }
            k.Box(TM.Iron, hinge + dir * (long_ - 0.12f) + Vector3.up * 1.05f, turn, new Vector3(0.04f, 0.16f, 0.12f));
            k.Col("TownDoor", hinge + dir * (long_ * 0.5f) + Vector3.up * (high * 0.5f), new Vector3(long_, high, 0.07f), SurfaceType.Wood, turn);
        }

        private static void WindowFit(TownKit k, System.Random rng, WallSpec w, Opening o, Func<float, float, float, Vector3> P, Vector3 along, Vector3 n)
        {
            var q = Quaternion.LookRotation(n);
            float d = w.thick * 0.5f, mid = (o.u0 + o.u1) * 0.5f, wide = o.u1 - o.u0, high = o.v1 - o.v0, cv = (o.v0 + o.v1) * 0.5f;
            k.Box(TM.Wood, P(mid, o.v1 + 0.065f, 0.03f), q, new Vector3(wide + 0.34f, 0.13f, w.thick + 0.07f), 0, 0.012f, rng);
            k.Box(TM.Mortar, P(mid, o.v0 - 0.035f, 0.04f), q, new Vector3(wide + 0.16f, 0.08f, w.thick + 0.12f), 0, 0.012f, rng);
            foreach (float u in new[] { o.u0 + 0.03f, o.u1 - 0.03f }) k.Box(TM.Wood, P(u, cv, d - 0.13f), q, new Vector3(0.06f, high, 0.08f));
            k.Box(TM.Wood, P(mid, o.v1 - 0.03f, d - 0.13f), q, new Vector3(wide - 0.12f, 0.06f, 0.08f));
            k.Box(TM.Wood, P(mid, o.v0 + 0.03f, d - 0.13f), q, new Vector3(wide - 0.12f, 0.06f, 0.08f));
            // grille
            bool torn = rng.Next(5) == 0;
            for (int i = 1; i < 6; i++)
            {
                float u = o.u0 + wide * i / 6f;
                Vector3 lo = P(u, o.v0 + 0.02f, d - 0.05f), hi = P(u, o.v1 - 0.02f, d - 0.05f);
                if (torn && (i == 3 || i == 4)) hi = Vector3.Lerp(lo, hi, 0.45f) + n * 0.12f + along * 0.06f;
                k.Rod(TM.Iron, lo, hi, 0.012f, 4, -1f, false);
            }
            foreach (float f in new[] { 0.3f, 0.72f }) k.Box(TM.Iron, P(mid, o.v0 + high * f, d - 0.05f), q, new Vector3(wide, 0.028f, 0.016f));
            // shutters
            TM paint = rng.Next(3) == 0 ? TM.Wood : rng.Next(2) == 0 ? TM.WoodBlue : TM.WoodGreen;
            for (int s = 0; s < 2; s++)
            {
                if (rng.Next(9) == 0) continue;
                float open = o.shut ? 0f : TownKit.R(rng, 158f, 176f), tilt = !o.shut && rng.Next(6) == 0 ? TownKit.R(rng, 8f, 24f) * (s == 0 ? 1f : -1f) : 0f;
                float a = open * Mathf.Deg2Rad, sg = s == 0 ? 1f : -1f, leaf = wide * 0.5f;
                Vector3 dir = along * (Mathf.Cos(a) * sg) + n * Mathf.Sin(a);
                Vector3 hinge = P(s == 0 ? o.u0 : o.u1, o.v0, d + 0.035f);
                var turn = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up));
                turn = Quaternion.AngleAxis(tilt, turn * Vector3.forward) * turn;
                Vector3 c = hinge + turn * Vector3.right * 0f + dir * (leaf * 0.5f) + Vector3.up * (high * 0.5f - Mathf.Abs(tilt) * 0.004f);
                Vector3 tr = turn * Vector3.right, tu = turn * Vector3.up;
                if (Vector3.Dot(tr, dir) < 0f) tr = -tr;
                foreach (float x in new[] { -leaf * 0.5f + 0.03f, leaf * 0.5f - 0.03f }) k.Box(paint, c + tr * x, turn, new Vector3(0.055f, high, 0.034f));
                foreach (float y in new[] { -high * 0.5f + 0.03f, 0f, high * 0.5f - 0.03f }) k.Box(paint, c + tu * y, turn, new Vector3(leaf - 0.11f, 0.06f, 0.032f));
                for (float y = -high * 0.5f + 0.1f; y < high * 0.5f - 0.08f; y += 0.075f)
                {
                    if (Mathf.Abs(y) < 0.06f || rng.Next(12) == 0) continue;
                    k.Box(paint, c + tu * y, turn * Quaternion.Euler(28f, 0f, 0f), new Vector3(leaf - 0.11f, 0.055f, 0.012f));
                }
            }
        }

        public enum Side { S, N, W, E }

        public sealed class House
        {
            public string name;
            public float x0, x1, z0, z1, top = DesertPlan.RoofY, parapet = 0.9f, wear = 0.5f, floor = -1f;
            public TM skin = TM.Plaster;
            public readonly Dictionary<Side, List<Opening>> open = new Dictionary<Side, List<Opening>>
            { { Side.S, new List<Opening>() }, { Side.N, new List<Opening>() }, { Side.W, new List<Opening>() }, { Side.E, new List<Opening>() } };
            /// <summary>Gaps in the parapet, as distances along that side from its west or south end.</summary>
            public readonly Dictionary<Side, Vector2> gap = new Dictionary<Side, Vector2>();
            public bool joistsX = true;
        }

        private static (Vector3 a, Vector3 b, Vector3 n) Edge(House h, Side s, float y, float t)
        {
            float half = t * 0.5f;
            switch (s)
            {
                case Side.S: return (new Vector3(h.x0, y, h.z0 + half), new Vector3(h.x1, y, h.z0 + half), Vector3.back);
                case Side.N: return (new Vector3(h.x0, y, h.z1 - half), new Vector3(h.x1, y, h.z1 - half), Vector3.forward);
                case Side.W: return (new Vector3(h.x0 + half, y, h.z0 + t), new Vector3(h.x0 + half, y, h.z1 - t), Vector3.left);
                default: return (new Vector3(h.x1 - half, y, h.z0 + t), new Vector3(h.x1 - half, y, h.z1 - t), Vector3.right);
            }
        }

        public static void Walls(TownKit k, System.Random rng, House h)
        {
            float floor = h.floor < 0f ? DesertPlan.GroundY((h.x0 + h.x1) * 0.5f, (h.z0 + h.z1) * 0.5f) : h.floor;
            foreach (Side s in new[] { Side.S, Side.N, Side.W, Side.E })
            {
                var e = Edge(h, s, floor, Thick);
                var w = new WallSpec { a = e.a, b = e.b, outward = e.n, height = h.top - Slab - floor, outer = h.skin, wear = h.wear, endA = false, endB = false };
                w.open.AddRange(h.open[s]);
                w.marks = 6 + rng.Next(12);
                Wall(k, rng, w);
            }
            // earth floor
            k.Quad(TM.Earth, new Vector3(h.x0 + 0.1f, floor + 0.02f, h.z0 + 0.1f), new Vector3(h.x1 - 0.1f, floor + 0.02f, h.z0 + 0.1f),
                new Vector3(h.x1 - 0.1f, floor + 0.02f, h.z1 - 0.1f), new Vector3(h.x0 + 0.1f, floor + 0.02f, h.z1 - 0.1f), Vector3.up);
        }

        public static void Roof(TownKit k, System.Random rng, House h)
        {
            float cx = (h.x0 + h.x1) * 0.5f, cz = (h.z0 + h.z1) * 0.5f, w = h.x1 - h.x0, d = h.z1 - h.z0, y = h.top;
            k.Col("TownRoof", new Vector3(cx, y - Slab * 0.5f, cz), new Vector3(w + 0.1f, Slab, d + 0.1f));
            // mud top, a plastered rim, boards below
            float o = 0.05f;
            k.Quad(TM.Earth, new Vector3(h.x0 - o, y, h.z0 - o), new Vector3(h.x1 + o, y, h.z0 - o), new Vector3(h.x1 + o, y, h.z1 + o), new Vector3(h.x0 - o, y, h.z1 + o), Vector3.up);
            float lo = y - Slab;
            k.Quad(TM.Wood, new Vector3(h.x0 - o, lo, h.z0 - o), new Vector3(h.x1 + o, lo, h.z0 - o), new Vector3(h.x1 + o, lo, h.z1 + o), new Vector3(h.x0 - o, lo, h.z1 + o), Vector3.down);
            for (float x = h.x0 - o; x < h.x1 + o - 0.05f; x += 0.45f)
            {
                float x2 = Mathf.Min(x + 0.45f, h.x1 + o);
                float a = y + TownKit.R(rng, -0.035f, 0.025f), b = lo + TownKit.R(rng, -0.03f, 0.02f);
                k.Quad(TM.Dirty, new Vector3(x, b, h.z0 - o), new Vector3(x2, b, h.z0 - o), new Vector3(x2, a, h.z0 - o), new Vector3(x, a, h.z0 - o), Vector3.back);
                k.Quad(TM.Dirty, new Vector3(x, b, h.z1 + o), new Vector3(x2, b, h.z1 + o), new Vector3(x2, a, h.z1 + o), new Vector3(x, a, h.z1 + o), Vector3.forward);
            }
            for (float z = h.z0 - o; z < h.z1 + o - 0.05f; z += 0.45f)
            {
                float z2 = Mathf.Min(z + 0.45f, h.z1 + o);
                float a = y + TownKit.R(rng, -0.035f, 0.025f), b = lo + TownKit.R(rng, -0.03f, 0.02f);
                k.Quad(TM.Dirty, new Vector3(h.x0 - o, b, z), new Vector3(h.x0 - o, b, z2), new Vector3(h.x0 - o, a, z2), new Vector3(h.x0 - o, a, z), Vector3.left);
                k.Quad(TM.Dirty, new Vector3(h.x1 + o, b, z), new Vector3(h.x1 + o, b, z2), new Vector3(h.x1 + o, a, z2), new Vector3(h.x1 + o, a, z), Vector3.right);
            }
            // roof joists: round timbers that stick out of two walls
            float yj = lo - 0.085f;
            if (h.joistsX)
                for (float z = h.z0 + 0.65f; z < h.z1 - 0.5f; z += 0.8f)
                    k.Rod(TM.Wood, new Vector3(h.x0 - TownKit.R(rng, 0.2f, 0.45f), yj, z), new Vector3(h.x1 + TownKit.R(rng, 0.2f, 0.45f), yj + TownKit.R(rng, -0.02f, 0.02f), z), TownKit.R(rng, 0.07f, 0.095f), 8);
            else
                for (float x = h.x0 + 0.65f; x < h.x1 - 0.5f; x += 0.8f)
                    k.Rod(TM.Wood, new Vector3(x, yj, h.z0 - TownKit.R(rng, 0.2f, 0.45f)), new Vector3(x, yj, h.z1 + TownKit.R(rng, 0.2f, 0.45f)), TownKit.R(rng, 0.07f, 0.095f), 8);
            if (h.parapet <= 0f) return;
            foreach (Side s in new[] { Side.S, Side.N, Side.W, Side.E })
            {
                var e = Edge(h, s, y, 0.27f);
                float len = (e.b - e.a).magnitude;
                if (h.gap.TryGetValue(s, out var g))
                {
                    Vector3 dir = (e.b - e.a) / len;
                    float off = s == Side.W || s == Side.E ? 0.27f : 0f;
                    Parapet(k, rng, h, e.a, e.a + dir * Mathf.Clamp(g.x - off, 0f, len), e.n);
                    Parapet(k, rng, h, e.a + dir * Mathf.Clamp(g.y - off, 0f, len), e.b, e.n);
                }
                else Parapet(k, rng, h, e.a, e.b, e.n);
            }
        }

        private static void Parapet(TownKit k, System.Random rng, House h, Vector3 a, Vector3 b, Vector3 n)
        {
            if ((b - a).magnitude < 0.25f) return;
            float high = h.parapet, s = TownKit.R(rng, 0f, 50f);
            var w = new WallSpec
            {
                a = a, b = b, outward = n, height = high + 0.06f, thick = 0.27f, outer = h.skin, inner = h.skin, wear = h.wear + 0.1f, marks = rng.Next(5),
                top = u => high - Mathf.Max(0f, Mathf.PerlinNoise(u * 0.9f + s, s) - 0.55f) * 1.6f
            };
            Wall(k, rng, w);
        }

        /// <summary>A mud stair against a wall: from the ground up to <paramref name="y"/>, then a landing.</summary>
        public static void Stair(TownKit k, System.Random rng, Vector3 foot, Vector3 dir, float width, float y, float landing)
        {
            float rise = y - foot.y;
            int n = Mathf.CeilToInt(rise / 0.21f);
            float up = rise / n, going = 0.29f;
            var q = Quaternion.LookRotation(dir);
            for (int i = 0; i < n; i++)
            {
                float h = up * (i + 1);
                Vector3 c = foot + dir * (going * (i + 0.5f));
                k.Box(TM.Dirty, c + Vector3.up * ((h - 0.06f) * 0.5f - 0.1f), q, new Vector3(width - 0.02f, h - 0.06f + 0.2f, going), 1, 0.012f, rng);
                k.Box(rng.Next(3) == 0 ? TM.BrickDark : TM.Mortar, c + Vector3.up * (h - 0.035f), q, new Vector3(width + 0.03f, 0.07f, going + 0.02f), 0, 0.014f, rng);
            }
            Vector3 head = foot + dir * (going * n);
            Vector3 top = head + Vector3.up * rise;
            Vector3 run = top - foot;
            var tilt = Quaternion.LookRotation(run.normalized, Vector3.up);
            k.Col("TownStair", (foot + top) * 0.5f - tilt * Vector3.up * 0.15f + Vector3.up * 0.02f, new Vector3(width, 0.3f, run.magnitude), SurfaceType.Concrete, tilt);
            Vector3 land = head + dir * (landing * 0.5f);
            land.y = y - 0.14f;
            k.Col("TownLanding", land, new Vector3(width, Slab, landing), SurfaceType.Concrete, q);
            k.Box(TM.Earth, land, q, new Vector3(width + 0.02f, 0.27f, landing + 0.02f));
            // posts under the landing
            Vector3 side = q * Vector3.right * (width * 0.5f - 0.1f);
            foreach (var p in new[] { head + dir * (landing - 0.12f) + side, head + dir * (landing - 0.12f) - side })
                k.Rod(TM.Wood, new Vector3(p.x, foot.y - 0.2f, p.z), new Vector3(p.x, y - 0.25f, p.z), 0.085f, 8);
        }

        /// <summary>A round arch of mud bricks with the wall carried on over it. <paramref name="mid"/> is the middle of the opening on the ground.</summary>
        public static void Arch(TownKit k, System.Random rng, Vector3 mid, Vector3 along, float span, float spring, float top, float thick)
        {
            float rad = span * 0.5f;
            Vector3 n = Vector3.Cross(along, Vector3.up).normalized;
            var face = Quaternion.LookRotation(n);
            int count = Mathf.CeilToInt(Mathf.PI * rad / 0.13f);
            for (int i = 0; i < count; i++)
            {
                float a = Mathf.PI * (i + 0.5f) / count;
                Vector3 p = mid + along * (-Mathf.Cos(a) * (rad + 0.15f)) + Vector3.up * (spring + Mathf.Sin(a) * (rad + 0.15f));
                var turn = face * Quaternion.Euler(0f, 0f, 90f - a * Mathf.Rad2Deg);
                k.Box(i % 3 == 0 ? TM.BrickDark : TM.Brick, p, turn, new Vector3(Mathf.PI * (rad + 0.15f) / count - 0.016f, 0.3f, thick + TownKit.R(rng, -0.01f, 0.04f)), 0, 0.008f, rng);
            }
            float outer = rad + 0.3f;
            for (float u = -outer; u < outer - 0.01f; u += 0.14f)
            {
                float u2 = Mathf.Min(u + 0.14f, outer), m = (u + u2) * 0.5f;
                float lo = Mathf.Abs(m) < outer ? spring + Mathf.Sqrt(outer * outer - m * m) - 0.04f : spring;
                float hi = top - Mathf.Max(0f, Mathf.PerlinNoise(m * 1.3f + mid.x, mid.z) - 0.5f) * 0.9f;
                if (hi <= lo) continue;
                k.Box(TM.Plaster, mid + along * m + Vector3.up * ((lo + hi) * 0.5f), face, new Vector3(u2 - u, hi - lo, thick - 0.02f));
            }
            for (int i = 0; i < 9; i++)
                k.Box(TM.Brick, mid + along * TownKit.R(rng, -outer, outer) + Vector3.up * (top - 0.02f), face * Quaternion.Euler(0f, TownKit.R(rng, -12f, 12f), 0f), new Vector3(0.28f, 0.09f, thick * 0.8f));
            // jambs
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 c = mid + along * (s * (rad + 0.19f));
                k.Box(TM.Plaster, c + Vector3.up * (spring * 0.5f - 0.1f), face, new Vector3(0.38f, spring + 0.2f, thick + 0.02f), 0, 0.012f, rng);
                k.Box(TM.Dirty, c + Vector3.up * 0.2f, face, new Vector3(0.44f, 0.55f, thick + 0.09f), 0, 0.02f, rng);
                for (float v = 0.7f; v < spring - 0.1f; v += 0.21f)
                    if (rng.Next(2) == 0) k.Box(TM.Brick, c - along * (s * 0.17f) + Vector3.up * v, face, new Vector3(0.09f, 0.095f, thick + 0.05f));
                k.Col("TownArchJamb", c + Vector3.up * (top * 0.5f - 0.2f), new Vector3(0.38f, top + 0.3f, thick), SurfaceType.Concrete, face);
            }
            float from = spring + rad * 0.75f;
            if (top > from + 0.1f) k.Col("TownArchTop", mid + Vector3.up * ((from + top) * 0.5f), new Vector3(span, top - from, thick - 0.04f), SurfaceType.Concrete, face);
        }

        /// <summary>A free wall (yards, courts).</summary>
        public static void Yard(TownKit k, System.Random rng, Vector3 a, Vector3 b, float height, TM skin = TM.Plaster, bool broken = false)
        {
            float s = TownKit.R(rng, 0f, 50f);
            a.y = b.y = DesertPlan.GroundY(a.x, a.z);
            Vector3 n = Vector3.Cross((b - a).normalized, Vector3.up);
            var w = new WallSpec
            {
                a = a, b = b, outward = n, height = height, thick = 0.4f, outer = skin, inner = skin, wear = 0.6f, marks = 7 + rng.Next(8),
                top = broken ? u => height - Mathf.Max(0f, Mathf.PerlinNoise(u * 0.55f + s, s) - 0.3f) * height * 1.6f
                             : (Func<float, float>)(u => height - Mathf.Max(0f, Mathf.PerlinNoise(u * 1.1f + s, s) - 0.55f) * 0.8f)
            };
            Wall(k, rng, w);
        }

        public static void Lamp(TownKit k, Vector3 at, float candela, float range, float hang)
        {
            k.Wire(TM.Iron, at + Vector3.up * hang, at + Vector3.up * 0.12f, 0f, 0.006f, 1);
            k.Lathe(TM.Iron, at, Quaternion.identity, 8, 0.11f, 0.07f, 0.03f, 0.13f);
            k.Lathe(TM.Lamp, at, Quaternion.identity, 8, 0.035f, -0.08f, 0.055f, -0.02f, 0.035f, 0.07f);
            LR2Later.Do(() => MakeLamp(k, at, candela, range));
        }

        private static void MakeLamp(TownKit k, Vector3 at, float candela, float range)
        {
            var go = new GameObject("TownLamp");
            go.transform.SetParent(k.Home, false);
            go.transform.position = at + Vector3.down * 0.12f;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.68f, 0.34f);
            l.range = range;
            l.shadows = LightShadows.None;
            var hd = go.AddComponent<HDAdditionalLightData>();
            hd.fadeDistance = 26f;
            hd.affectsVolumetric = false;
            l.lightUnit = LightUnit.Candela;
            l.intensity = candela;
        }
    }
}
