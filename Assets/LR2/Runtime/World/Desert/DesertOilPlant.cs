using System;
using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>The working plant of the oil field: tank farm with its bund walls, pipe rack and valves, separator and heater, tank
    /// trailer, stacked pipe, cable drums and the generator.</summary>
    internal static partial class OilPlant
    {
        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        private static readonly Vector3 Up = Vector3.up;

        public static void Build(OilSite s)
        {
            Tanks(s);
            Rack(s);
            Separator(s, OilSite.On(33f, -18.5f));
            Trailer(s, OilSite.On(24.7f, 19f), 14f);
            PipeStack(s, OilSite.On(19f, -35.4f), 0f, 4.6f, 1);
            PipeStack(s, OilSite.On(16f, 26.4f), 90f, 5.6f, 2);
            PipeStack(s, OilSite.On(43.6f, -30f), 8f, 5.2f, 3);
            Drum(s, OilSite.On(33.6f, 3.4f), 25f, 0.85f, 1);
            Drum(s, OilSite.On(19.2f, 9.6f), 100f, 0.7f, 2);
            Drum(s, OilSite.On(44.4f, -17.5f), -40f, 0.95f, 3);
            Generator(s, OilSite.On(19.4f, -13f), 0f);
        }

        /// <summary>A ring of points round the y axis, a little out of round.</summary>
        public static Vector3[] Ring(float y, float r, int n, float dent, System.Random rng)
        {
            var ring = new Vector3[n];
            for (int k = 0; k < n; k++)
            {
                float a = k * Mathf.PI * 2f / n, rr = r + (dent > 0f && rng.Next(9) == 0 ? -dent * (float)rng.NextDouble() : 0f);
                ring[k] = V(Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr);
            }
            return ring;
        }

        private static void Rack(OilSite s)
        {
            // portals carry three lines from the plant in the west to the loading end in the east, over the road
            float[] xs = { 11f, 16.6f, 21.6f, 30.6f, 35.4f, 40f, 44.6f };
            const float Z0 = 3.6f, Z1 = 5.0f, High = 4.3f;
            foreach (float x in xs)
            {
                s.Block("RackPost", V(x, OilSite.G(x, Z0) + High * 0.5f, Z0), V(0.24f, High, 0.24f));
                s.Block("RackPost", V(x, OilSite.G(x, Z1) + High * 0.5f, Z1), V(0.24f, High, 0.24f));
            }
            s.Draw("rack", (p, r) =>
            {
                foreach (float x in xs)
                {
                    p.At(V(x, OilSite.G(x, Z0), 0f));
                    p.Use(Oil.Concrete);
                    p.Box(0f, 0.1f, Z0, 0.55f, 0.3f, 0.55f, 0.05f);
                    p.Box(0f, 0.1f, Z1, 0.55f, 0.3f, 0.55f, 0.05f);
                    p.Use(Oil.Rust);
                    foreach (float z in new[] { Z0, Z1 })
                    {
                        p.Box(0f, High * 0.5f, z, 0.03f, High, 0.17f, 0.004f);
                        p.Box(-0.09f, High * 0.5f, z, 0.025f, High, 0.2f, 0.004f);
                        p.Box(0.09f, High * 0.5f, z, 0.025f, High, 0.2f, 0.004f);
                    }
                    p.Box(0f, 3.85f, (Z0 + Z1) * 0.5f, 0.18f, 0.2f, Z1 - Z0 + 0.5f);
                    p.Rod(V(0f, 3.1f, Z0), V(0f, 3.8f, Z0 + 0.6f), 0.035f, 4);
                    p.Rod(V(0f, 3.1f, Z1), V(0f, 3.8f, Z1 - 0.6f), 0.035f, 4);
                }
                p.At(Vector3.zero);
                float y = 0.2f + 4.2f;
                p.Use(Oil.Rust);
                p.Tube(0.23f, 0.5f, 14, V(9.6f, 0.3f, 3.95f), V(9.6f, y, 3.95f), V(44.6f, y, 3.95f), V(46.4f, y, 3.95f), V(46.4f, 0f, 3.95f));
                p.Use(Oil.Cream);
                p.Tube(0.14f, 0.35f, 10, V(10.4f, 0.2f, 4.5f), V(10.4f, y - 0.1f, 4.5f), V(40f, y - 0.1f, 4.5f), V(40f, y - 0.1f, 7.6f), V(40f, 0.3f, 7.6f), V(40f, 0.3f, 16f));
                p.Use(Oil.Steel);
                p.Tube(0.1f, 0.25f, 9, V(11f, y - 0.14f, 4.88f), V(27.6f, y - 0.14f, 4.88f), V(28.4f, y - 0.5f, 5.05f), V(28.9f, y - 1.45f, 5.2f));   // shot through, hanging
                p.Tube(0.1f, 0.25f, 9, V(31.6f, y - 0.14f, 4.88f), V(44f, y - 0.14f, 4.88f), V(44.6f, y - 0.14f, 4.88f));
                p.Use(Oil.Dark);
                for (float x = 13.5f; x < 45f; x += 4.7f) { Flange(p, V(x, y, 3.95f), Vector3.right, 0.23f); if (x < 39f) Flange(p, V(x + 1.1f, y - 0.1f, 4.5f), Vector3.right, 0.14f); }
                // conduit tray with cables sagging between the portals
                p.Use(Oil.Dark, true);
                for (int i = 0; i + 1 < xs.Length; i++)
                    for (int k = 0; k < 2; k++)
                        p.Tube(0.018f, 0f, 4, V(xs[i], 3.7f, 4.1f + k * 0.25f), V((xs[i] + xs[i + 1]) * 0.5f, 3.35f - k * 0.2f, 4.15f + k * 0.25f), V(xs[i + 1], 3.7f, 4.1f + k * 0.25f));
                // bolts round the big flanges
                p.Use(Oil.Steel, true);
                for (float x = 13.5f; x < 45f; x += 4.7f)
                    for (int k = 0; k < 8; k++)
                        p.Disc(V(x - 0.06f, y + Mathf.Sin(k * 0.785f) * 0.27f, 3.95f + Mathf.Cos(k * 0.785f) * 0.27f), Vector3.right, 0.022f, 0.12f, 6);
            });

            // the low lines: cover to crouch behind, with ways through between the runs
            LowRun(s, 17.2f, 20.9f, 4.4f, 1);
            LowRun(s, 31.4f, 34.6f, 4.3f, 2);
            LowRun(s, 36.4f, 39.3f, 4.3f, 3);
            Manifold(s, OilSite.On(13.2f, 6.2f));
        }

        private static void LowRun(OilSite s, float x0, float x1, float z, int seed)
        {
            float g = OilSite.G((x0 + x1) * 0.5f, z);
            s.Block("LowLine", V((x0 + x1) * 0.5f, g + 0.55f, z), V(x1 - x0, 1.1f, 0.5f));
            s.Draw("lowrun" + seed, (p, r) =>
            {
                p.At(V(0f, g, 0f));
                for (float x = x0 + 0.3f; x < x1; x += (x1 - x0 - 0.6f) / 2f)
                {
                    p.Use(Oil.Concrete);
                    p.Box(x, 0.13f, z, 0.32f, 0.4f, 0.85f, 0.04f);
                    p.Use(Oil.Rust);
                    p.Box(x, 0.62f, z, 0.1f, 0.6f, 0.1f);
                }
                p.Use(seed == 2 ? Oil.Yellow : Oil.Rust);
                p.Tube(0.2f, 0f, 14, V(x0, 0.52f, z), V(x1, 0.52f, z));
                p.Use(Oil.Steel);
                p.Tube(0.12f, 0f, 10, V(x0, 0.97f, z - 0.03f), V(x1, 0.97f, z - 0.03f));
                p.Use(Oil.Dark);
                Flange(p, V(x0, 0.52f, z), Vector3.right, 0.2f); Flange(p, V(x1, 0.52f, z), Vector3.right, 0.2f);
                Flange(p, V((x0 + x1) * 0.5f, 0.52f, z), Vector3.right, 0.2f);
                Flange(p, V(x0, 0.97f, z - 0.03f), Vector3.right, 0.12f); Flange(p, V(x1, 0.97f, z - 0.03f), Vector3.right, 0.12f);
                p.Use(Oil.Red);
                float vx = x0 + (x1 - x0) * 0.3f;
                p.Disc(V(vx - 0.13f, 0.97f, z - 0.03f), Vector3.right, 0.18f, 0.26f, 12);
                p.Rod(V(vx, 0.97f, z), V(vx, 1.3f, z), 0.025f, 6);
                OilWells.Wheel(p, V(vx, 1.31f, z), Up, 0.19f);
            });
        }

        // a header with valve stems, the place where the wells' lines come together
        private static void Manifold(OilSite s, Vector3 at)
        {
            s.Block("Manifold", at + V(0f, 0.55f, 0f), V(3.0f, 1.1f, 0.8f));
            s.Draw("manifold", (p, r) =>
            {
                p.At(at);
                p.Use(Oil.Concrete);
                p.Box(0f, 0.05f, 0f, 3.4f, 0.22f, 1.4f, 0.05f);
                p.Use(Oil.Rust);
                p.Tube(0.17f, 0f, 12, V(-1.5f, 0.75f, 0f), V(1.5f, 0.75f, 0f));
                foreach (float x in new[] { -1.55f, 1.55f }) p.Disc(V(x - 0.03f, 0.75f, 0f), Vector3.right, 0.24f, 0.06f, 14);
                for (int i = 0; i < 4; i++)
                {
                    float x = -1.05f + i * 0.7f;
                    p.Use(Oil.Steel);
                    p.Tube(0.08f, 0.18f, 9, V(x, 0.75f, 0f), V(x, 0.75f, -0.5f), V(x, -0.1f, -0.5f));
                    Flange(p, V(x, 0.75f, -0.24f), Vector3.forward, 0.08f);
                    p.Use(Oil.Red);
                    p.Disc(V(x, 0.83f, 0f), Up, 0.13f, 0.16f, 10);
                    p.Rod(V(x, 0.9f, 0f), V(x, 1.22f + (i % 2) * 0.1f, 0f), 0.022f, 6);
                    OilWells.Wheel(p, V(x, 1.23f + (i % 2) * 0.1f, 0f), Up, 0.15f);
                }
                // flow lines off to the wells, lying on the ground
                p.At(Vector3.zero);
                p.Use(Oil.Rust, true);
                p.Tube(0.06f, 0.3f, 7, V(12.2f, 0.27f, 5.6f), V(12.2f, 0.27f, -0.4f), V(16f, 0.27f, -0.3f));
                p.Tube(0.06f, 0.3f, 7, V(12.6f, 0.27f, 7f), V(12.6f, 0.27f, 13.6f), V(14.5f, 0.27f, 13.7f));
                p.Tube(0.06f, 0.3f, 7, V(13.9f, 0.27f, 5.7f), V(17f, 0.27f, 3.2f), V(17f, 0.3f, -16f), V(31f, 0.3f, -18.5f));
            });
        }

        private static void Separator(OilSite s, Vector3 at)
        {
            s.Block("Separator", at + V(0f, 1.25f, 0f), V(5.3f, 2.5f, 1.9f));
            s.Round("Heater", at + V(4.3f, 0f, -0.2f), 0.75f, 3.6f);
            s.Draw("separator", (p, r) =>
            {
                p.At(at);
                // two saddles, the vessel with dished ends
                foreach (float x in new[] { -1.6f, 1.6f })
                {
                    p.Use(Oil.Concrete);
                    p.Box(x, 0.32f, 0f, 0.5f, 0.8f, 1.7f, 0.06f);
                    p.Use(Oil.Rust);
                    p.Box(x, 0.88f, 0f, 0.34f, 0.36f, 1.5f, 0.02f);
                }
                p.Use(Oil.Cream);
                var rings = new List<Vector3[]>();
                float[] xs = { -2.65f, -2.55f, -2.32f, -2.05f, -1f, 0f, 1f, 2.05f, 2.32f, 2.55f, 2.65f };
                float[] rs = { 0.25f, 0.62f, 0.86f, 0.92f, 0.92f, 0.92f, 0.92f, 0.92f, 0.86f, 0.62f, 0.25f };
                for (int i = 0; i < xs.Length; i++)
                {
                    var ring = new Vector3[24];
                    for (int k = 0; k < 24; k++) ring[k] = V(xs[i], 1.6f + Mathf.Sin(k * 0.2618f) * rs[i], Mathf.Cos(k * 0.2618f) * rs[i]);
                    rings.Add(ring);
                }
                p.Loft(rings);
                p.Use(Oil.Rust);
                foreach (float x in new[] { -2.05f, 0f, 2.05f }) p.Lathe(V(x - 0.05f, 1.6f, 0f), Vector3.right, 24, new Vector2(0.92f, 0f), new Vector2(0.955f, 0.02f), new Vector2(0.955f, 0.09f), new Vector2(0.92f, 0.11f));
                p.Use(Oil.Steel);
                p.Disc(V(0.9f, 2.45f, 0f), Up, 0.3f, 0.22f, 16);
                p.Disc(V(0.9f, 2.68f, 0f), Up, 0.37f, 0.07f, 16);
                p.Tube(0.09f, 0.2f, 9, V(-1.2f, 2.45f, 0f), V(-1.2f, 3.1f, 0f), V(-1.2f, 3.1f, -1.3f), V(-1.2f, 0f, -1.3f));
                p.Tube(0.12f, 0.24f, 10, V(2.4f, 1.6f, 0f), V(3.3f, 1.6f, 0f), V(3.3f, 0.6f, -0.2f), V(3.7f, 0.6f, -0.2f));
                Flange(p, V(-1.2f, 2.75f, 0f), Up, 0.09f);
                Flange(p, V(2.95f, 1.6f, 0f), Vector3.right, 0.12f);
                p.Use(Oil.Red);
                p.Disc(V(-1.2f, 1.2f, -1.3f), Up, 0.16f, 0.24f, 12);
                OilWells.Wheel(p, V(-1.2f, 1.32f, -1.48f), Vector3.back, 0.16f);
                p.Use(Oil.Steel, true);
                for (int k = 0; k < 14; k++) p.Disc(V(0.9f + Mathf.Cos(k * 0.449f) * 0.32f, 2.66f, Mathf.Sin(k * 0.449f) * 0.32f), Up, 0.022f, 0.12f, 6);
                for (int i = 0; i < 2; i++)
                {
                    p.Rod(V(-0.3f + i * 0.45f, 2.45f, 0.3f), V(-0.3f + i * 0.45f, 2.78f, 0.45f), 0.015f, 5);
                    p.Disc(V(-0.3f + i * 0.45f, 2.82f, 0.45f), Vector3.forward, 0.09f, 0.05f, 14);
                }
                p.Tube(0.02f, 0f, 5, V(1.9f, 0.9f, 0.96f), V(1.9f, 2.2f, 0.98f));
                // the heater: an upright vessel on a skirt with its chimney
                p.Use(Oil.Rust);
                p.Lathe(V(4.3f, 0f, -0.2f), Up, 20, new Vector2(0.62f, -0.1f), new Vector2(0.62f, 0.5f), new Vector2(0.75f, 0.52f), new Vector2(0.75f, 3.2f), new Vector2(0.6f, 3.45f), new Vector2(0.24f, 3.6f), new Vector2(0.24f, 6.3f), new Vector2(0.3f, 6.32f), new Vector2(0.3f, 6.55f), new Vector2(0.2f, 6.55f), new Vector2(0.2f, 6.2f));
                p.Use(Oil.Steel);
                foreach (float y in new[] { 0.9f, 1.9f, 2.9f }) p.Lathe(V(4.3f, y, -0.2f), Up, 20, new Vector2(0.75f, 0f), new Vector2(0.79f, 0.02f), new Vector2(0.79f, 0.1f), new Vector2(0.75f, 0.12f));
                p.Use(Oil.Dark);
                p.Box(4.3f, 1.1f, 0.57f, 0.5f, 0.6f, 0.08f, 0.02f);
                p.Rod(V(4.54f, 6.0f, -0.2f), V(5.9f, 0.1f, 0.7f), 0.012f, 4);
                p.Rod(V(4.06f, 6.0f, -0.2f), V(3.4f, 0.1f, -2.2f), 0.012f, 4);
            });
        }

        private static void Wheel6(OilPen p, float x, float y, float z, float r, float wide, float out_)
        {
            p.Use(Oil.Rubber);
            p.Lathe(V(x, y, z - wide * 0.5f), Vector3.forward, 20, new Vector2(r * 0.6f, 0.04f), new Vector2(r * 0.72f, 0f), new Vector2(r * 0.93f, 0.01f), new Vector2(r, 0.06f), new Vector2(r, wide - 0.06f), new Vector2(r * 0.93f, wide - 0.01f), new Vector2(r * 0.72f, wide), new Vector2(r * 0.6f, wide - 0.04f));
            p.Use(Oil.Rust);
            p.Lathe(V(x, y, z + out_ * wide * 0.3f), Vector3.forward * out_, 16, new Vector2(r * 0.6f, -0.02f), new Vector2(r * 0.55f, 0.02f), new Vector2(r * 0.3f, -0.02f), new Vector2(r * 0.2f, 0.09f), new Vector2(0f, 0.1f));
        }

        private static void Trailer(OilSite s, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw + 90f, 0f);   // the trailer's length is its x
            s.Block("TrailerTank", at + V(0f, 1.82f, 0f), V(6.0f, 1.75f, 2.15f), q);
            s.Block("TrailerBogie", at + q * V(-1.8f, 0.55f, 0f), V(2.6f, 1.1f, 2.2f), q);
            s.Block("TrailerLegs", at + q * V(2.2f, 0.55f, 0f), V(0.3f, 1.1f, 1.5f), q);
            s.Draw("trailer", (p, r) =>
            {
                p.At(at, q);
                p.Use(Oil.Rust);
                foreach (float z in new[] { -0.55f, 0.55f }) p.Box(-0.1f, 0.93f, z, 6.2f, 0.2f, 0.12f);
                foreach (float x in new[] { -2.9f, -1.5f, 0.2f, 1.9f, 2.9f }) p.Box(x, 0.9f, 0f, 0.14f, 0.14f, 1.2f);
                foreach (float x in new[] { -2.45f, -1.2f })
                {
                    Wheel6(p, x, 0.52f, 0.86f, 0.54f, 0.4f, 1f);
                    Wheel6(p, x, 0.52f, -0.86f, 0.54f, 0.4f, -1f);
                    p.Use(Oil.Dark);
                    p.Rod(V(x, 0.52f, -0.8f), V(x, 0.52f, 0.8f), 0.07f, 8);
                }
                p.Use(Oil.Cream);
                var rings = new List<Vector3[]>();
                float[] xs = { -3.05f, -2.98f, -2.8f, -1.4f, 0f, 1.4f, 2.8f, 2.98f, 3.05f };
                float[] fs = { 0.5f, 0.84f, 1f, 1f, 1f, 1f, 1f, 0.84f, 0.5f };
                for (int i = 0; i < xs.Length; i++)
                {
                    var ring = new Vector3[24];
                    for (int k = 0; k < 24; k++) ring[k] = V(xs[i], 1.84f + Mathf.Sin(k * 0.2618f) * 0.84f * fs[i], Mathf.Cos(k * 0.2618f) * 1.06f * fs[i]);
                    rings.Add(ring);
                }
                p.Loft(rings);
                p.Use(Oil.Dark);
                foreach (float x in new[] { -2.2f, 0f, 2.2f })
                {
                    var band = new Vector3[25];
                    for (int k = 0; k <= 24; k++) band[k] = V(x, 1.84f + Mathf.Sin(k * 0.2618f) * 0.86f, Mathf.Cos(k * 0.2618f) * 1.085f);
                    p.Tube(0.035f, 0f, 6, band);
                    p.Box(x, 1.05f, 0f, 0.16f, 0.25f, 1.5f);
                }
                foreach (float x in new[] { -1.5f, 1.0f }) { p.Disc(V(x, 2.66f, 0f), Up, 0.27f, 0.14f, 14); p.Disc(V(x, 2.8f, 0f), Up, 0.31f, 0.045f, 14); }
                p.Box(-0.2f, 2.71f, 0.38f, 4.6f, 0.035f, 0.24f, 0.004f);
                p.Use(Oil.Rust);
                foreach (float e in new[] { -1f, 1f })
                {
                    p.Disc(V(e * 3.05f - 0.02f, 1.84f, 0f), Vector3.right, 0.34f, 0.05f, 18);
                    for (int k = 0; k < 10; k++) p.Disc(V(e * 3.08f - 0.02f, 1.84f + Mathf.Sin(k * 0.628f) * 0.28f, Mathf.Cos(k * 0.628f) * 0.28f), Vector3.right, 0.022f, 0.05f, 6);
                    var lip = new Vector3[25];
                    for (int k = 0; k <= 24; k++) lip[k] = V(e * 2.8f, 1.84f + Mathf.Sin(k * 0.2618f) * 0.85f, Mathf.Cos(k * 0.2618f) * 1.07f);
                    p.Tube(0.03f, 0f, 6, lip);
                }
                // ladder, mudguards, rear bar, landing legs
                foreach (float z in new[] { 1.1f, -1.1f })
                {
                    p.Rod(V(-3.14f, 0.8f, z * 0.3f), V(-3.14f, 2.7f, z * 0.3f), 0.025f, 6);
                    p.Slab(V(-1.82f, 0f, z), Quaternion.identity, 0.05f, new Vector2(-1.4f, 0.75f), new Vector2(-1.1f, 1.18f), new Vector2(1.1f, 1.18f), new Vector2(1.4f, 0.75f), new Vector2(1.3f, 0.75f), new Vector2(1.04f, 1.1f), new Vector2(-1.04f, 1.1f), new Vector2(-1.3f, 0.75f));
                    p.Rod(V(2.2f, 0.95f, z * 0.6f), V(2.2f, 0.02f, z * 0.6f), 0.07f, 8);
                    p.Box(2.2f, 0.03f, z * 0.6f, 0.3f, 0.06f, 0.3f);
                }
                for (float y = 1.0f; y < 2.7f; y += 0.28f) p.Rod(V(-3.14f, y, -0.33f), V(-3.14f, y, 0.33f), 0.015f, 5);
                p.Box(-3.2f, 0.6f, 0f, 0.1f, 0.14f, 2.2f);
                p.Use(Oil.Red);
                p.Box(-3.26f, 0.6f, 0.85f, 0.03f, 0.1f, 0.3f);
                p.Box(-3.26f, 0.6f, -0.85f, 0.03f, 0.1f, 0.3f);
                p.Use(Oil.Rubber);
                p.Tube(0.08f, 0.35f, 9, V(-2.9f, 1.1f, 0.75f), V(-3.3f, 0.5f, 1.0f), V(-3.2f, 0.1f, 1.6f), V(-1.8f, 0.09f, 1.9f), V(-0.6f, 0.09f, 1.65f));
                // shot holes with rust round them
                p.Use(Oil.Soot, true);
                for (int i = 0; i < 9; i++)
                {
                    float a = OilSite.R(r, -0.4f, 0.8f), side = i % 2 == 0 ? 1f : -1f;
                    var n = V(0f, Mathf.Sin(a), Mathf.Cos(a) * side).normalized;
                    p.Disc(V(OilSite.R(r, -2.5f, 2.5f), 1.84f + Mathf.Sin(a) * 0.835f, Mathf.Cos(a) * side * 1.05f), n, OilSite.R(r, 0.02f, 0.055f), 0.012f, 8);
                }
            });
        }

        private static void PipeStack(OilSite s, Vector3 at, float yaw, float len, int seed)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);   // pipes run along z
            s.Block("Pipes", at + V(0f, 0.3f, 0f), V(2.1f, 0.6f, len), q);
            s.Block("Pipes", at + V(0f, 0.82f, 0f), V(1.3f, 0.48f, len), q);
            s.Draw("pipes" + seed, (p, r) =>
            {
                p.At(at, q);
                for (int row = 0; row < 3; row++)
                    for (int i = 0; i < 5 - row; i++)
                    {
                        float x = (i - (4 - row) * 0.5f) * 0.41f, y = 0.23f + row * 0.355f, z = OilSite.R(r, -0.25f, 0.25f), R = 0.2f;
                        p.Use((i + row + seed) % 4 == 0 ? Oil.Steel : Oil.Rust);
                        p.Lathe(V(x, y, -len * 0.5f + z), Vector3.forward, 14, new Vector2(R - 0.03f, 0.3f), new Vector2(R - 0.03f, 0f), new Vector2(R, 0f), new Vector2(R, len), new Vector2(R - 0.03f, len), new Vector2(R - 0.03f, len - 0.3f));
                    }
                p.Use(Oil.Wood);
                foreach (float z in new[] { -len * 0.32f, len * 0.32f })
                {
                    p.Box(0f, 0.01f, z, 2.5f, 0.1f, 0.14f);
                    p.Box(-1.14f, 0.18f, z, 0.18f, 0.24f, 0.13f);
                    p.Box(1.14f, 0.18f, z, 0.18f, 0.24f, 0.13f);
                }
            });
            s.Drift(at + q * V(-1.05f, 0f, -len * 0.45f), at + q * V(-1.05f, 0f, len * 0.45f), q * Vector3.left, 0.6f, 0.14f, 70 + seed);
        }

        private static void Drum(OilSite s, Vector3 at, float yaw, float r, int seed)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);   // the axle is x
            s.Block("CableDrum", at + V(0f, r, 0f), V(1.0f, r * 2f, r * 1.75f), q, SurfaceType.Wood);
            s.Block("CableDrum", at + V(0f, r, 0f), V(1.0f, r * 1.1f, r * 2f), q, SurfaceType.Wood);
            s.Draw("drum" + seed, (p, rng) =>
            {
                p.At(at, q);
                p.Use(Oil.Wood);
                foreach (float x in new[] { -0.5f, 0.4f })
                {
                    p.Disc(V(x, r - 0.02f, 0f), Vector3.right, r, 0.1f, 24);
                    for (int k = 0; k < 4; k++) p.Box(V(x + (x < 0f ? -0.015f : 0.115f), r - 0.02f, 0f), V(0.03f, r * 1.7f, 0.11f), Quaternion.Euler(k * 45f + 10f, 0f, 0f));
                }
                p.Disc(V(-0.4f, r - 0.02f, 0f), Vector3.right, r * 0.34f, 0.8f, 16);
                p.Use(Oil.Rubber);
                for (int i = 0; i < 11; i++) p.Lathe(V(-0.4f + i * 0.0727f, r - 0.02f, 0f), Vector3.right, 20, new Vector2(r * 0.6f, 0f), new Vector2(r * 0.68f + (i % 3) * 0.008f, 0.036f), new Vector2(r * 0.6f, 0.073f));
                p.Tube(0.035f, 0.3f, 7, V(0.1f, r * 1.66f, 0.1f), V(0.14f, r * 1.3f, r * 0.72f), V(0.2f, 0.05f, r * 0.95f), V(0.8f, 0.04f, r + 0.7f), V(0.3f, 0.04f, r + 1.5f));
                p.Use(Oil.Steel, true);
                foreach (float x in new[] { -0.53f, 0.53f })
                    for (int k = 0; k < 8; k++) p.Disc(V(x - 0.01f, r + Mathf.Sin(k * 0.785f) * r * 0.55f, Mathf.Cos(k * 0.785f) * r * 0.55f), Vector3.right, 0.028f, 0.02f, 8);
            });
        }

        private static void Generator(OilSite s, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            s.Block("Generator", at + V(0f, 0.9f, 0f), V(2.7f, 1.8f, 1.35f), q);
            s.Block("LightMast", at + q * V(-1.65f, 2.2f, 0f), V(0.18f, 4.4f, 0.18f), q);
            s.Draw("generator", (p, r) =>
            {
                p.At(at, q);
                p.Use(Oil.Dark);
                foreach (float z in new[] { -0.55f, 0.55f }) p.Box(0f, 0.07f, z, 2.85f, 0.18f, 0.16f, 0.02f);
                p.Box(0f, 0.34f, 0f, 2.5f, 0.36f, 1.15f, 0.05f);
                p.Use(Oil.Olive);
                p.Box(0f, 1.15f, 0f, 2.6f, 1.24f, 1.3f, 0.07f);
                p.Box(0f, 1.8f, 0f, 2.68f, 0.08f, 1.38f, 0.03f);
                p.Use(Oil.Dark, true);
                for (int i = 0; i < 9; i++)
                    foreach (float z in new[] { -0.665f, 0.665f })
                    {
                        p.Box(V(-0.75f, 0.75f + i * 0.095f, z), V(0.85f, 0.035f, 0.035f), Quaternion.Euler(z > 0f ? 25f : -25f, 0f, 0f), 0.004f);
                    }
                p.Box(0.6f, 1.2f, 0.665f, 0.7f, 0.55f, 0.03f);
                p.Use(Oil.Steel, true);
                for (int i = 0; i < 3; i++) p.Disc(V(0.4f + i * 0.2f, 1.32f, 0.675f), Vector3.forward, 0.065f, 0.03f, 12);
                for (int i = 0; i < 4; i++) p.Box(0.38f + i * 0.14f, 1.08f, 0.69f, 0.04f, 0.09f, 0.04f);
                p.Rod(V(1.06f, 1.0f, 0.68f), V(1.06f, 1.3f, 0.68f), 0.014f, 6);
                p.Use(Oil.Rust);
                p.Tube(0.08f, 0.14f, 9, V(0.95f, 1.8f, -0.25f), V(0.95f, 2.25f, -0.25f), V(1.2f, 2.45f, -0.25f));
                p.Use(Oil.Steel);
                p.Rod(V(-1.65f, -0.1f, 0f), V(-1.65f, 4.4f, 0f), 0.07f, 8);
                p.Box(-1.65f, 4.35f, 0f, 0.1f, 0.1f, 0.9f);
                foreach (float z in new[] { -0.38f, 0.38f })
                {
                    p.Use(Oil.Dark);
                    p.Box(V(-1.6f, 4.25f, z), V(0.2f, 0.26f, 0.32f), Quaternion.Euler(0f, 0f, -20f), 0.04f);
                    p.Use(Oil.Lamp, true);
                    p.Box(V(-1.49f, 4.21f, z), V(0.025f, 0.19f, 0.25f), Quaternion.Euler(0f, 0f, -20f), 0.005f);
                }
                p.Use(Oil.Rubber, true);
                p.Tube(0.03f, 0.25f, 6, V(-1.3f, 0.6f, 0.4f), V(-1.5f, 0.04f, 0.9f), V(-0.4f, 0.03f, 1.5f), V(0.7f, 0.03f, 1.3f), V(1.9f, 0.03f, 1.9f));
                p.Tube(0.022f, 0.2f, 5, V(-1.65f, 4.2f, 0.06f), V(-1.72f, 1.2f, 0.1f), V(-1.35f, 0.6f, 0.2f));
            });
            s.Drift(at + q * V(-1.3f, 0f, -0.68f), at + q * V(1.3f, 0f, -0.68f), q * Vector3.back, 0.55f, 0.15f, 91);
        }
    }
}
