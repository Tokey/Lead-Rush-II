using System.Collections.Generic;
using LR2.Combat;
using LR2.World.Detail;
using UnityEngine;

namespace LR2.World.Detail
{
    internal sealed partial class DetailWrecks
    {
        /// <summary>One burnt bus for the desert oil field.</summary>
        internal static void DesertBus(DetailSink s, Matrix4x4 world, int seed)
        {
            Bus(s, world, seed, false);
            s.End();
        }
    }
}

namespace LR2.World.Desert
{
    /// <summary>The wrecks: the game's burnt cars, truck and bus; a downed helicopter and a burnt armoured carrier of no real type.</summary>
    internal static partial class OilArmy
    {
        private enum Kind { Hatch, Estate, Van, Truck, Bus }

        private static void Wrecks(OilSite s)
        {
            // where the old black blocks stood, and a few more; yaw turns the nose from east
            Wreck(s, Kind.Hatch, -3.7f, 1.0f, 84f, 0f, 601);        // under the culvert, along the west pier: the way through stays
            Wreck(s, Kind.Truck, 20.4f, -8.4f, 96f, 0f, 602);       // beside the checkpoint
            Wreck(s, Kind.Estate, 20.6f, 22.0f, -52f, -4f, 603);
            Wreck(s, Kind.Van, 30.4f, -37.5f, 62f, 0f, 604);
            Wreck(s, Kind.Bus, 14.2f, -40.9f, 3f, 0f, 605);
            Wreck(s, Kind.Hatch, 31.6f, 8.2f, 190f, 3f, 606);
        }

        private static void Wreck(OilSite s, Kind kind, float x, float z, float yaw, float roll, int seed)
        {
            Vector3 at = OilSite.On(x, z, -0.05f);
            var q = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(roll, Vector3.right);
            var world = Matrix4x4.TRS(at, q, Vector3.one);
            s.Draw("wreck" + seed, (pen, rng) =>
            {
                if (kind == Kind.Bus) DetailWrecks.DesertBus(pen.S, world, seed);
                else DetailWrecks.WarVehicle(pen.S, world, (int)kind, seed);
            });
            void Box(float x0, float x1, float y0, float y1, float wide) =>
                s.Block("Wreck" + kind, world.MultiplyPoint3x4(new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 0f)), new Vector3(x1 - x0, y1 - y0, wide), q);
            switch (kind)
            {
                case Kind.Hatch: Box(-2.1f, 2.1f, 0.12f, 0.92f, 1.76f); Box(-1.8f, 0.85f, 0.92f, 1.44f, 1.5f); break;
                case Kind.Estate: Box(-2.34f, 2.34f, 0.12f, 0.93f, 1.8f); Box(-2.15f, 1.0f, 0.93f, 1.47f, 1.55f); break;
                case Kind.Van: Box(-2.55f, 2.55f, 0.15f, 1.2f, 1.98f); Box(-2.48f, 1.6f, 1.2f, 2.18f, 1.85f); break;
                case Kind.Truck: Box(1.6f, 3.7f, 0.5f, 2.85f, 2.35f); Box(-3.6f, 1.6f, 0.45f, 1.55f, 2.35f); break;
                default: Box(-5.3f, 5.3f, 0.25f, 2.9f, 2.46f); break;
            }
            var side = q * Vector3.forward;
            float half = kind == Kind.Bus ? 4.5f : 1.8f;
            if (at.y > -0.5f) s.Drift(at + side * 0.8f - q * Vector3.right * half, at + side * 0.8f + q * Vector3.right * half, side, 0.7f, 0.2f, seed);
        }

        // ------------------------------------------------------------------------------------------------ helicopter

        private static Vector3[] Oval(float x, float cy, float ry, float rz, float flat, int n = 18)
        {
            var ring = new Vector3[n];
            for (int k = 0; k < n; k++)
            {
                float a = k * Mathf.PI * 2f / n, c = Mathf.Cos(a), si = Mathf.Sin(a);
                ring[k] = new Vector3(x, cy + Mathf.Sign(si) * Mathf.Pow(Mathf.Abs(si), flat) * ry, Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), flat) * rz);
            }
            return ring;
        }

        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        private static void Helicopter(OilSite s)
        {
            Vector3 at = OilSite.On(37.2f, -3.4f);
            var turn = Quaternion.Euler(0f, 148f, 0f);
            var q = turn * Quaternion.Euler(13f, 0f, -3f);   // lies over on one side, nose dug in
            s.Block("HeliCabin", at + q * V(0.3f, 1.15f, 0f), V(4.0f, 1.8f, 2.0f), q);
            s.Block("HeliNose", at + q * V(2.9f, 0.85f, 0f), V(1.4f, 1.2f, 1.5f), q);
            s.Beam("HeliBoom", at + turn * V(-1.7f, 1.35f, 0f), at + turn * V(-4.4f, 0.75f, 0.1f), 0.65f);
            s.Beam("HeliTail", at + turn * V(-4.7f, 0.35f, 0.5f), at + turn * V(-7.4f, 0.3f, 1.3f), 0.5f);
            s.Stain(at, 10f, 20f);
            s.SmokeAt = at + q * V(-0.9f, 2.4f, 0f);
            s.Drift(at + turn * V(-0.5f, 0f, 1.1f), at + turn * V(3.6f, 0f, 0.9f), turn * Vector3.forward, 1.3f, 0.32f, 611);

            s.Draw("heli", (p, r) =>
            {
                p.At(at, q);
                // fuselage
                p.Use(Oil.Olive);
                p.Loft(new List<Vector3[]>
                {
                    Oval(-1.9f, 1.35f, 0.5f, 0.45f, 0.8f), Oval(-1.2f, 1.25f, 0.82f, 0.88f, 0.6f), Oval(0f, 1.2f, 0.92f, 1.02f, 0.5f), Oval(1.3f, 1.18f, 0.92f, 1.02f, 0.5f),
                    Oval(2.2f, 1.05f, 0.8f, 0.92f, 0.6f)
                }, true, false);
                // the nose: burnt skin below, the panes mostly out
                p.Use(Oil.Soot);
                p.Loft(new List<Vector3[]> { Oval(2.2f, 0.82f, 0.56f, 0.91f, 0.65f), Oval(3.0f, 0.74f, 0.45f, 0.72f, 0.75f), Oval(3.5f, 0.7f, 0.28f, 0.42f, 0.85f), Oval(3.72f, 0.7f, 0.07f, 0.1f, 1f) }, false, true);
                p.Use(Oil.Dark);
                var frames = new[] { V(2.2f, 1.86f, 0f), V(2.95f, 1.6f, 0f), V(3.5f, 1.0f, 0f) };
                p.Tube(0.045f, 0.3f, 6, frames);
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    p.Tube(0.04f, 0.3f, 6, V(2.2f, 1.72f, sz * 0.62f), V(2.85f, 1.48f, sz * 0.55f), V(3.25f, 0.98f, sz * 0.5f));
                    p.Tube(0.045f, 0.2f, 6, V(2.2f, 1.25f, sz * 0.9f), V(3.0f, 1.12f, sz * 0.7f), V(3.55f, 0.92f, sz * 0.3f));
                    p.Rod(V(2.2f, 1.25f, sz * 0.9f), V(2.2f, 1.8f, sz * 0.55f), 0.045f, 6);
                }
                p.Rod(V(2.2f, 1.8f, -0.55f), V(2.2f, 1.8f, 0.55f), 0.05f, 6);
                p.Use(Oil.Glass, true);
                for (int l = 0; l < p.S.Levels; l++)
                    if (p.S.Level(l))
                    {
                        p.S.Quad(V(2.25f, 1.82f, 0.02f), V(2.9f, 1.58f, 0.02f), V(2.85f, 1.47f, 0.52f), V(2.25f, 1.71f, 0.58f), V(0.4f, 1f, 0.2f));
                        p.S.Tri(V(2.9f, 1.55f, -0.05f), V(3.45f, 1.02f, -0.05f), V(3.1f, 1.18f, -0.4f), V(0.8f, 0.6f, -0.2f));
                    }
                // cockpit: two seats and the panel
                p.Use(Oil.Canvas);
                foreach (float z in new[] { -0.4f, 0.4f }) { p.Box(2.35f, 0.95f, z, 0.45f, 0.12f, 0.45f, 0.04f); p.Box(V(2.1f, 1.3f, z), V(0.12f, 0.7f, 0.45f), Quaternion.Euler(0f, 0f, 8f), 0.04f); }
                p.Use(Oil.Dark);
                p.Box(V(2.95f, 1.08f, 0f), V(0.22f, 0.3f, 1.0f), Quaternion.Euler(0f, 0f, 25f), 0.06f);
                // side doors: one a dark hole with its frame, the slid door hanging off its rail
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float z = sz * 1.025f;
                    p.Use(Oil.Soot);
                    p.Box(0.15f, 1.15f, z - sz * 0.02f, 1.35f, 1.2f, 0.03f, 0.005f);
                    p.Use(Oil.Dark);
                    p.Box(-0.56f, 1.15f, z, 0.08f, 1.34f, 0.07f, 0.02f);
                    p.Box(0.86f, 1.15f, z, 0.08f, 1.34f, 0.07f, 0.02f);
                    p.Box(0.15f, 1.8f, z, 1.5f, 0.09f, 0.09f, 0.02f);
                    p.Box(0.15f, 0.5f, z, 1.5f, 0.08f, 0.09f, 0.02f);
                    p.Box(-0.5f, 1.86f, z + sz * 0.03f, 2.3f, 0.04f, 0.04f, 0.008f);
                }
                p.Use(Oil.Olive);
                p.Box(V(-0.95f, 0.9f, -1.14f), V(1.3f, 1.2f, 0.05f), Quaternion.Euler(0f, 0f, 14f), 0.02f);
                p.Use(Oil.Glass, true);
                p.Box(V(-1.02f, 1.15f, -1.175f), V(0.6f, 0.34f, 0.008f), Quaternion.Euler(0f, 0f, 14f), 0f);
                // engines on the roof, intakes and exhausts, the mast and hub
                p.Use(Oil.Olive);
                p.Loft(new List<Vector3[]> { Oval(-1.5f, 2.02f, 0.14f, 0.32f, 0.7f), Oval(-0.9f, 2.25f, 0.3f, 0.66f, 0.55f), Oval(0.7f, 2.27f, 0.32f, 0.68f, 0.55f), Oval(1.45f, 2.1f, 0.16f, 0.45f, 0.7f) });
                p.Use(Oil.Soot);
                foreach (float z in new[] { -0.5f, 0.5f })
                {
                    p.Lathe(V(-1.25f, 2.3f, z), Vector3.left, 14, new Vector2(0.17f, 0f), new Vector2(0.2f, 0.55f), new Vector2(0.17f, 0.56f), new Vector2(0.14f, 0.1f));
                    p.Lathe(V(1.1f, 2.26f, z), Vector3.right, 14, new Vector2(0.2f, 0f), new Vector2(0.22f, 0.32f), new Vector2(0.17f, 0.36f), new Vector2(0.12f, 0.05f));
                }
                p.Use(Oil.Dark);
                p.Disc(V(0.1f, 2.5f, 0f), Vector3.up, 0.2f, 0.5f, 12);
                p.Disc(V(0.1f, 3.0f, 0f), Vector3.up, 0.34f, 0.14f, 14);
                for (int i = 0; i < 4; i++)
                {
                    var d = Quaternion.Euler(0f, 32f + i * 90f, 0f) * Vector3.right;
                    p.Rod(V(0.1f, 3.07f, 0f), V(0.1f, 3.07f, 0f) + d * 0.75f, 0.055f, 6);
                    p.Rod(V(0.1f, 2.6f, 0f) + d * 0.18f, V(0.1f, 3.0f, 0f) + d * 0.45f, 0.02f, 4);
                }
                // torn skin, rivet lines, scorched patches
                p.Use(Oil.Soot);
                p.Torn(V(-0.9f, 1.95f, 0.88f), 0.8f, 0.55f, Quaternion.Euler(-18f, 0f, 0f), 0.25f, 60f, 31);
                p.Torn(V(1.4f, 2.0f, -0.7f), 0.6f, 0.5f, Quaternion.Euler(20f, 180f, 0f), 0.2f, 40f, 32);
                p.Use(Oil.Rust);
                foreach (float x in new[] { -1.15f, 1.3f })
                {
                    var seam = Oval(x, 1.2f, 0.935f, 1.035f, 0.52f);
                    var loop = new Vector3[seam.Length + 1];
                    for (int i = 0; i <= seam.Length; i++) loop[i] = seam[i % seam.Length];
                    p.Tube(0.014f, 0f, 5, loop);
                }
                // skids: one folded under, one splayed
                p.Use(Oil.Dark);
                p.Tube(0.065f, 0.3f, 8, V(-1.3f, 0.12f, 1.25f), V(1.9f, 0.1f, 1.3f), V(2.5f, 0.38f, 1.32f));
                p.Tube(0.065f, 0.3f, 8, V(-1.2f, 0.05f, -1.5f), V(1.1f, 0.3f, -1.35f), V(1.6f, 0.08f, -1.8f));
                foreach (float x in new[] { -0.6f, 1.2f })
                {
                    p.Tube(0.05f, 0.2f, 7, V(x, 0.12f, 1.27f), V(x, 0.3f, 0.9f), V(x, 0.45f, 0f), V(x, 0.3f, -0.9f), V(x, 0.14f, -1.4f));
                }

                // the boom broke off and lies behind with the fin and the tail rotor; the blades are around
                p.At(at, turn);
                p.Use(Oil.Olive);
                p.Loft(new List<Vector3[]> { Oval(-4.4f, 0.72f, 0.24f, 0.22f, 0.9f), Oval(-3.0f, 1.05f, 0.34f, 0.32f, 0.8f), Oval(-1.8f, 1.35f, 0.48f, 0.43f, 0.8f) }, false, false);
                p.Use(Oil.Rust);
                for (int i = 0; i < 6; i++) p.Tube(0.012f, 0.05f, 4, V(-4.4f, 0.72f + Mathf.Sin(i) * 0.2f, Mathf.Cos(i) * 0.19f), V(-4.65f, 0.6f + Mathf.Sin(i * 2.3f) * 0.3f, 0.1f + Mathf.Cos(i * 1.7f) * 0.3f));
                p.At(at + turn * V(-4.7f, 0.05f, 0.5f), turn * Quaternion.Euler(0f, -16f, 0f));
                p.Use(Oil.Olive);
                var tail = new List<Vector3[]> { Oval(-2.8f, 0.24f, 0.13f, 0.12f, 1f), Oval(-1.4f, 0.27f, 0.18f, 0.17f, 0.9f), Oval(0f, 0.3f, 0.25f, 0.23f, 0.9f) };
                p.Loft(tail, true, false);
                p.Slab(V(-2.7f, 0.2f, 0.05f), Quaternion.Euler(28f, 0f, 0f), 0.09f, new Vector2(-0.6f, 0f), new Vector2(0.45f, 0f), new Vector2(-0.15f, 1.3f), new Vector2(-0.65f, 1.35f));
                p.Slab(V(-1.7f, 0.22f, 0f), Quaternion.Euler(84f, 0f, 0f), 0.06f, new Vector2(-0.3f, -0.9f), new Vector2(0.3f, -0.9f), new Vector2(0.35f, 0.9f), new Vector2(-0.25f, 0.9f));
                p.Use(Oil.Dark);
                var hub = V(-2.85f, 0.95f, 0.62f);
                p.Disc(hub - V(0f, 0f, 0.08f), Vector3.forward, 0.11f, 0.16f, 12);
                p.Box(hub + V(0.12f, 0.45f, 0.1f), V(0.13f, 0.95f, 0.025f), Quaternion.Euler(0f, 0f, -16f), 0.008f);
                p.Box(hub + V(-0.1f, -0.36f, 0.1f), V(0.13f, 0.75f, 0.025f), Quaternion.Euler(12f, 0f, -16f), 0.008f);
                p.At(at, turn);
                Blade(p, V(0.6f, 2.55f, 0.5f), V(1.9f, 1.5f, 2.6f), V(2.6f, 0.06f, 4.4f));
                Blade(p, V(-0.4f, 2.9f, -0.6f), V(-1.3f, 2.9f, -2.3f), V(-1.9f, 2.45f, -3.3f));
                Blade(p, V(4.4f, 0.06f, -1.4f), V(4.9f, 0.08f, 0.5f), V(5.6f, 0.05f, 2.2f));
                p.Use(Oil.Olive);
                for (int i = 0; i < 16; i++)
                {
                    float a = OilSite.R(r, 0f, 6.28f), d = OilSite.R(r, 2.2f, 5.6f);
                    p.Use(i % 3 == 0 ? Oil.Soot : i % 3 == 1 ? Oil.Dark : Oil.Olive, true);
                    p.Box(V(Mathf.Cos(a) * d, 0.02f, Mathf.Sin(a) * d * 0.8f), V(OilSite.R(r, 0.1f, 0.6f), OilSite.R(r, 0.015f, 0.05f), OilSite.R(r, 0.08f, 0.35f)),
                        Quaternion.Euler(r.Next(36) - 18, r.Next(360), r.Next(36) - 18), 0.008f);
                }
            });
        }

        private static void Blade(OilPen p, Vector3 root, Vector3 mid, Vector3 tip)
        {
            p.Use(Oil.Dark);
            foreach (var (a, b) in new[] { (root, mid), (mid, tip) })
            {
                Vector3 d = b - a;
                p.Box((a + b) * 0.5f, V(0.3f, 0.04f, d.magnitude + 0.04f), Quaternion.LookRotation(d), 0.014f);
            }
            p.Use(Oil.Yellow, true);
            p.Box(Vector3.Lerp(mid, tip, 0.9f), V(0.31f, 0.045f, 0.22f), Quaternion.LookRotation(tip - mid), 0.005f);
        }

        // ------------------------------------------------------------------------------------------------ armoured carrier

        private static void Carrier(OilSite s)
        {
            Vector3 at = OilSite.On(24.1f, -28.2f);
            var q = Quaternion.Euler(0f, 112f, 0f);   // nose is x
            s.Block("CarrierHull", at + q * V(0f, 1.25f, 0f), V(5.9f, 1.2f, 2.6f), q);
            s.Block("CarrierWheels", at + q * V(0f, 0.45f, 0f), V(5.4f, 0.9f, 2.5f), q);
            s.Block("CarrierTurret", at + q * V(-0.3f, 2.16f, 0f), V(1.9f, 0.65f, 1.7f), q);
            s.Stain(at, 9f, 0f);
            s.Drift(at + q * V(-2.6f, 0f, 1.3f), at + q * V(2.6f, 0f, 1.3f), q * Vector3.forward, 0.9f, 0.24f, 621);
            s.Draw("carrier", (p, r) =>
            {
                p.At(at, q);
                for (int side = -1; side <= 1; side += 2)
                    for (int i = 0; i < 4; i++)
                    {
                        float x = -2.15f + i * 1.4f + (i > 1 ? 0.1f : 0f), z = side * 1.12f;
                        bool burnt = i == 2 && side < 0 || i == 0;
                        float rad = burnt ? 0.36f : 0.58f;
                        p.Use(burnt ? Oil.Rust : Oil.Rubber);
                        p.Lathe(V(x, 0.56f, z - 0.2f), Vector3.forward, 20, new Vector2(rad * 0.62f, 0.05f), new Vector2(rad * 0.74f, 0f), new Vector2(rad * 0.94f, 0.01f), new Vector2(rad, 0.08f), new Vector2(rad, 0.32f), new Vector2(rad * 0.94f, 0.39f), new Vector2(rad * 0.74f, 0.4f), new Vector2(rad * 0.62f, 0.35f));
                        p.Use(Oil.Soot);
                        p.Lathe(V(x, 0.56f, z + side * 0.1f), Vector3.forward * side, 16, new Vector2(0.37f, -0.06f), new Vector2(0.33f, 0.04f), new Vector2(0.16f, 0f), new Vector2(0.13f, 0.12f), new Vector2(0f, 0.13f));
                        p.Use(Oil.Soot, true);
                        for (int k = 0; k < 8; k++) p.Disc(V(x + Mathf.Cos(k * 0.785f) * 0.24f, 0.56f + Mathf.Sin(k * 0.785f) * 0.24f, z + side * 0.13f), Vector3.forward * side, 0.028f, 0.05f, 6);
                        if (burnt)
                            { p.Use(Oil.Soot); p.Box(x, 0.06f, z, 1.1f, 0.06f, 0.55f, 0.02f); }
                    }
                // hull: a boat shape with angled sides, station by station
                Vector3[] Sec(float x, float low, float wide, float shoulder, float top, float roof) => new[]
                {
                    V(x, low, -wide * 0.55f), V(x, low, 0f), V(x, low, wide * 0.55f), V(x, low + 0.35f, wide * 0.68f), V(x, shoulder - 0.05f, wide * 0.7f), V(x, shoulder, wide),
                    V(x, top, roof), V(x, top + 0.02f, 0f), V(x, top, -roof), V(x, shoulder, -wide), V(x, shoulder - 0.05f, -wide * 0.7f), V(x, low + 0.35f, -wide * 0.68f)
                };
                p.Use(Oil.Olive);
                p.Loft(new List<Vector3[]> { Sec(-3.0f, 0.8f, 1.22f, 1.3f, 1.72f, 0.95f), Sec(-2.7f, 0.55f, 1.34f, 1.25f, 1.84f, 1.0f), Sec(-0.5f, 0.5f, 1.36f, 1.25f, 1.86f, 1.02f) });
                p.Use(Oil.Soot);
                p.Loft(new List<Vector3[]> { Sec(-0.5f, 0.5f, 1.36f, 1.25f, 1.86f, 1.02f), Sec(1.6f, 0.52f, 1.34f, 1.26f, 1.84f, 0.95f), Sec(2.5f, 0.7f, 1.2f, 1.3f, 1.6f, 0.82f), Sec(3.15f, 1.0f, 0.85f, 1.2f, 1.3f, 0.6f) });
                // turret, askew, the gun drooping
                p.At(at + q * V(-0.3f, 1.86f, 0.05f), q * Quaternion.Euler(0f, 34f, 3f));
                p.Use(Oil.Olive);
                var rings = new List<Vector3[]>();
                float[] hs = { 0f, 0.16f, 0.5f, 0.62f }, rs = { 0.92f, 1.02f, 0.72f, 0.5f };
                for (int i = 0; i < 4; i++)
                {
                    var ring = new Vector3[10];
                    for (int k = 0; k < 10; k++) ring[k] = V(Mathf.Cos(k * 0.628f) * rs[i] * 1.08f, hs[i], Mathf.Sin(k * 0.628f) * rs[i] * 0.86f);
                    rings.Add(ring);
                }
                p.Loft(rings, false, true);
                p.Use(Oil.Dark);
                p.Box(1.0f, 0.3f, 0f, 0.4f, 0.3f, 0.45f, 0.09f);
                p.Lathe(V(1.15f, 0.3f, 0f), V(1f, -0.13f, 0f), 12, new Vector2(0.085f, 0f), new Vector2(0.08f, 0.7f), new Vector2(0.11f, 0.72f), new Vector2(0.11f, 1.0f), new Vector2(0.06f, 1.02f), new Vector2(0.055f, 2.3f), new Vector2(0.09f, 2.32f), new Vector2(0.09f, 2.55f), new Vector2(0.04f, 2.55f), new Vector2(0.04f, 2.3f));
                p.Use(Oil.Soot);
                p.Disc(V(-0.25f, 0.62f, -0.2f), Vector3.up, 0.27f, 0.05f, 16);
                p.Box(V(-0.55f, 0.82f, -0.2f), V(0.06f, 0.5f, 0.52f), Quaternion.Euler(0f, 0f, 28f), 0.02f);
                p.Use(Oil.Dark, true);
                for (int i = 0; i < 5; i++) p.Lathe(V(0.35f - i * 0.2f, 0.42f, 0.68f), V(0.2f, 0.6f, 1f), 8, new Vector2(0.06f, 0f), new Vector2(0.06f, 0.24f), new Vector2(0.045f, 0.24f), new Vector2(0.045f, 0.05f));
                p.Rod(V(-0.7f, 0.5f, 0.3f), V(-1.3f, 1.9f, 0.45f), 0.008f, 4);
                // fittings on the hull: hatches, lights, tools, tow eyes, stowed rolls
                p.At(at, q);
                p.Use(Oil.Dark);
                foreach (float z in new[] { -0.45f, 0.45f }) { p.Disc(V(1.5f, 1.85f, z), Vector3.up, 0.27f, 0.05f, 14); p.Box(V(2.35f, 1.7f, z), V(0.3f, 0.08f, 0.42f), Quaternion.Euler(0f, 0f, -17f), 0.02f); }
                for (int i = 0; i < 6; i++) p.Box(-2.5f + i * 0.14f, 1.87f, 0f, 0.07f, 0.04f, 1.4f, 0.008f);
                p.Box(-3.03f, 1.18f, 0f, 0.06f, 0.9f, 0.85f, 0.03f);
                p.Use(Oil.Rust);
                foreach (float z in new[] { -0.7f, 0.7f })
                {
                    p.Tube(0.035f, 0.08f, 6, V(3.08f, 1.02f, z * 0.6f - 0.1f), V(3.26f, 1.02f, z * 0.6f), V(3.08f, 1.02f, z * 0.6f + 0.1f));
                    p.Disc(V(2.86f, 1.36f, z), V(1f, 0.6f, 0f), 0.11f, 0.12f, 12);
                    p.Rod(V(-2.4f, 1.62f, z * 1.75f), V(-0.6f, 1.64f, z * 1.78f), 0.025f, 6);
                }
                p.Use(Oil.Canvas);
                p.Tube(0.17f, 0f, 10, V(-2.75f, 2.0f, -0.8f), V(-2.75f, 2.0f, 0.75f));
                p.Box(-1.8f, 1.97f, -0.7f, 0.7f, 0.22f, 0.4f, 0.09f);
                p.Use(Oil.Olive, true);
                for (int i = 0; i < 3; i++) p.Box(-2.2f + i * 0.24f, 1.56f, 1.34f, 0.17f, 0.46f, 0.3f, 0.05f);
            });
        }
    }
}
