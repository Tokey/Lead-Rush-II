using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.City
{
    public static partial class CityDressing
    {
        private static bool OverLid(float x, float z, float r = 0.6f) => x > 1f - r && x < 8f + r && z > -13f - r && z < -6f + r;

        // ------------------------------------------------------------------------------------------------ road paint, stencils, soot

        private static void Lie(DressKit k, float x, float z, Vector2 size, float yaw, Rect cell, float lift = 0.012f)
        {
            if (OverLid(x, z, 0.2f + size.magnitude * 0.3f)) return;        // the road there goes away in an event
            k.Place(new Vector3(x, 0f, z)); 
            k.Picture(new Vector3(0f, CityPlan.GroundY(x, z) + lift, 0f), size, Quaternion.LookRotation(Vector3.up, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward), cell, DressMat.Mark);
        }

        private static void Marks(CityContext c, DressKit k)
        {
            k.Small = true;
            // the avenue runs north: five lanes
            for (float z = -128f; z < 128f; z += 9f)
                foreach (float x in new[] { -5.4f, -1.8f, 1.8f, 5.4f })
                {
                    if (Mathf.Abs(z) < 12f || k.Chance(0.06f)) continue;
                    Lie(k, x, z, new Vector2(0.15f, 3f), 0f, DressSheet.Mark.LineWhite);
                }
            foreach (float z in new[] { -21f, 32f, -78f, 88f }) foreach (float x in new[] { -3.6f, 0f, 3.6f }) if (!k.Chance(0.2f)) Lie(k, x, z, new Vector2(1.1f, 3.2f), 0f, DressSheet.Mark.Arrow);
            foreach (float z in new[] { -34f, 24f }) { Lie(k, 7.2f, z, new Vector2(2.3f, 2.8f), 0f, DressSheet.Mark.Bus); Lie(k, 7.2f, z + 4f, new Vector2(2.3f, 2.8f), 0f, DressSheet.Mark.Only); }
            // the cross street: two yellow lines
            for (float x = -126f; x < 126f; x += 3f) { if (Mathf.Abs(x) < 12f) continue; foreach (float z in new[] { -0.12f, 0.12f }) if (!k.Chance(0.1f)) Lie(k, x, z, new Vector2(0.12f, 3f), 90f, DressSheet.Mark.LineYellow); }
            // crossings and stop lines on all four sides
            foreach (float s in new[] { -1f, 1f })
            {
                for (float x = -8.1f; x < 8.5f; x += 1.15f) Lie(k, x, s * 7.4f, new Vector2(0.58f, 3.2f), 0f, DressSheet.Mark.Bar);
                for (float z = -4.2f; z < 4.5f; z += 1.15f) Lie(k, s * 11.6f, z, new Vector2(0.58f, 3.2f), 90f, DressSheet.Mark.Bar);
                for (float x = -7.4f; x < 8f; x += 3.1f) Lie(k, x, s * 10.4f, new Vector2(0.42f, 3.1f), 90f, DressSheet.Mark.Bar);
            }
            Worn(k);
            // tar, patches
            for (int i = 0; i < 46; i++)
            {
                bool avenue = k.Chance(0.65f); float x = avenue ? k.R(-8f, 8f) : k.R(-42f, 42f), z = avenue ? k.R(-46f, 46f) : k.R(-4f, 4f);
                if (k.Chance(0.7f)) Lie(k, x, z, new Vector2(0.45f, k.R(2.4f, 4.5f)), k.R(0f, 360f), DressSheet.Mark.Tar, 0.010f); else Lie(k, x, z, new Vector2(k.R(1.4f, 2.6f), k.R(1.6f, 3.4f)), k.Chance(0.5f) ? 0f : 90f, DressSheet.Mark.Patch, 0.008f);
            }
            // a red word before each end wall, a number at the station
            Lie(k, 0f, -44.8f + 3.6f, new Vector2(5.2f, 1.9f), 180f, DressSheet.Mark.Halt); Lie(k, 0f, 41.2f, new Vector2(5.2f, 1.9f), 0f, DressSheet.Mark.Halt);
            Lie(k, 12f, -15.4f, new Vector2(2.2f, 1.0f), 180f, DressSheet.Mark.Keep); Lie(k, -12f, 15.4f, new Vector2(2.2f, 1.0f), 0f, DressSheet.Mark.Keep);
            // soot up the walls over what burnt
            void Climb(float x, float y, float z, float yaw, float w, float h) { k.Place(new Vector3(x, 0f, z)); k.Picture(new Vector3(0f, y, 0f), new Vector2(w, h), Quaternion.Euler(0f, yaw, 0f), DressSheet.Mark.Soot, DressMat.Mark); }
            Climb(-25.7f, 1.9f, 8.985f, 180f, 4.2f, 4.4f); Climb(25.7f, 1.9f, -8.985f, 0f, 4.2f, 4.4f);
        }

        /// <summary>What months left on the floors that were too clean: the deck first (its road, its low walls), then the streets and the feet of the barriers.</summary>
        private static void Worn(DressKit k)
        {
            Quaternion Down(float yaw) => Quaternion.LookRotation(Vector3.up, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
            for (int h = 0; h < 2; h++)
            {
                void Deck(float x, float z, Vector2 size, float yaw, Rect cell, float lift) { Spot(k, h, x, 5f, z); k.Picture(new Vector3(0f, lift, 0f), size, Down(yaw), cell, DressMat.Wear); }
                for (int i = 0; i < 7; i++) foreach (float z in new[] { -1.15f, 1.05f }) if (!k.Chance(0.2f)) Deck(-42f + i * 4.0f + k.R(-0.4f, 0.4f), z + k.R(-0.25f, 0.25f), new Vector2(1.9f, 4.2f), k.Chance(0.5f) ? 90f : -90f, DressSheet.Wear.Wheels, 0.005f);
                Deck(-30.6f, -0.9f, new Vector2(1.9f, 5.2f), 84f, DressSheet.Wear.Skid, 0.007f); Deck(-19.6f, 0.5f, new Vector2(1.8f, 4.4f), -98f, DressSheet.Wear.Skid, 0.007f);
                Deck(-27.7f, 1.1f, new Vector2(1.9f, 1.8f), 40f, DressSheet.Wear.Oil0, 0.009f); Deck(-35.2f, 1.5f, new Vector2(1.2f, 1.1f), 200f, DressSheet.Wear.Oil1, 0.009f); Deck(-22f, -1.6f, new Vector2(0.9f, 0.9f), 100f, DressSheet.Wear.Oil1, 0.009f);
                for (int i = 0; i < 9; i++) Deck(k.R(-43f, -16f), k.R(-2.2f, 2.2f), Vector2.one * k.R(1.1f, 2.6f), k.R(0f, 360f), i % 3 == 0 ? DressSheet.Wear.Tide : i % 3 == 1 ? DressSheet.Wear.Dust : DressSheet.Wear.Soot, 0.0045f);
                for (int i = 0; i < 7; i++) Deck(k.R(-43f, -16f), k.R(-2.2f, 2.2f), i % 2 == 0 ? Vector2.one * k.R(0.8f, 1.5f) : new Vector2(2.6f, 1.3f), k.R(0f, 360f), i % 2 == 0 ? DressSheet.Wear.Chips : DressSheet.Wear.Crack, 0.011f);
                Deck(-24.2f, -2.3f, new Vector2(1.3f, 1.2f), 10f, DressSheet.Wear.Rust, 0.006f); Deck(-37.7f, -1.5f, new Vector2(3.0f, 2.0f), 90f, DressSheet.Wear.Dust, 0.006f);
                // dirt against the low walls, and what the rain washes down on them
                for (float x = -43f; x < -16f; x += 2.7f)
                {
                    if (x > -42.4f && x < -21.2f || x > -18.8f) { Deck(x, -2.44f, new Vector2(2.9f, 0.62f), 180f, k.Chance(0.5f) ? DressSheet.Wear.Edge0 : DressSheet.Wear.Edge1, 0.008f); Side(x, -2.745f, 0f); Side(x, -3.005f, 180f); }
                    if (x < -32f || x > -30f && x < -17.2f) { Deck(x, 2.44f, new Vector2(2.9f, 0.62f), 0f, k.Chance(0.5f) ? DressSheet.Wear.Edge0 : DressSheet.Wear.Edge1, 0.008f); Side(x, 2.745f, 180f); Side(x, 3.005f, 0f); }
                }
                void Side(float x, float z, float yaw)
                {
                    if (k.Chance(0.25f)) return;
                    Spot(k, h, x, 5f, z, yaw); k.Picture(new Vector3(0f, 0.62f, 0.006f), new Vector2(k.R(1.4f, 2.4f), 0.95f), Quaternion.identity, DressSheet.Wear.Runs, DressMat.Wear);
                    if (k.Chance(0.4f)) k.Picture(new Vector3(k.R(-0.6f, 0.6f), 0.55f, 0.009f), Vector2.one * k.R(0.6f, 0.95f), Quaternion.identity, DressSheet.Wear.Chips, DressMat.Wear);
                    if (k.Chance(0.22f)) k.Picture(new Vector3(k.R(-0.6f, 0.6f), 0.5f, 0.007f), Vector2.one * k.R(0.7f, 0.95f), Quaternion.identity, k.Chance(0.5f) ? DressSheet.Wear.Rust : DressSheet.Wear.Soot, DressMat.Wear);
                }
            }
            void Street(float x, float z, Vector2 size, float yaw, Rect cell, float lift)
            {
                if (OverLid(x, z, 0.2f + size.magnitude * 0.3f) || !Open(x, z)) return;
                k.Place(new Vector3(x, 0f, z)); k.Picture(new Vector3(0f, CityPlan.GroundY(x, z) + lift, 0f), size, Down(yaw), cell, DressMat.Wear);
            }
            for (int i = 0; i < 26; i++)
            {
                bool avenue = k.Chance(0.6f); float x = avenue ? k.R(-7f, 7f) : k.R(-40f, 40f), z = avenue ? k.R(-42f, 42f) : k.R(-3f, 3f), along = (avenue ? 0f : 90f) + (k.Chance(0.5f) ? 180f : 0f) + k.R(-9f, 9f);
                if (i % 3 == 0) Street(x, z, new Vector2(1.85f, k.R(4f, 6.5f)), along, DressSheet.Wear.Skid, 0.007f); else if (i % 3 == 1) Street(x, z, new Vector2(1.9f, 4.2f), along, DressSheet.Wear.Wheels, 0.005f); else Street(x, z, Vector2.one * k.R(0.8f, 1.9f), k.R(0f, 360f), k.Chance(0.5f) ? DressSheet.Wear.Oil0 : DressSheet.Wear.Oil1, 0.009f);
            }
        }

        // ------------------------------------------------------------------------------------------------ rubble

        private static void Bars(DressKit k, Vector3 at, int n, float len)
        {
            k.Mat(CityMat.MetalRust);
            for (int i = 0; i < n; i++)
            {
                Vector3 a = at + new Vector3(k.R(-0.5f, 0.5f), 0f, k.R(-0.5f, 0.5f)), d = new Vector3(k.R(-1f, 1f), k.R(0.2f, 1.2f), k.R(-1f, 1f)).normalized; float l = len * k.R(0.5f, 1f);
                Vector3 b = a + d * l * 0.5f; d = (d + new Vector3(k.R(-0.7f, 0.7f), k.R(-0.9f, 0.1f), k.R(-0.7f, 0.7f))).normalized; k.Tube(0.012f, 4, a, b, b + d * l * 0.3f, b + d * l * 0.5f + Vector3.down * 0.1f);
            }
        }

        /// <summary>A floor slab that came down: broken edge, bars out of it.</summary>
        private static void Slab(DressKit k, Vector3 c, Vector3 size, Quaternion q)
        {
            k.Mat(CityMat.Concrete); k.Chunk(c, size, q, 0.22f);
            k.Mat(CityMat.MetalRust);
            for (int e = 0; e < 2; e++)
                for (float z = -size.z * 0.42f; z < size.z * 0.42f; z += 0.32f)
                {
                    if (k.Chance(0.3f)) continue; float s = e == 0 ? -1f : 1f, l = k.R(0.3f, 1.1f);
                    Vector3 a = c + q * new Vector3(s * (size.x * 0.5f - 0.2f), k.R(-0.05f, 0.05f), z), b = c + q * new Vector3(s * (size.x * 0.5f + l * 0.6f), k.R(-0.1f, 0.1f), z + k.R(-0.1f, 0.1f)); k.Tube(0.012f, 4, a, b, b + new Vector3(k.R(-0.15f, 0.15f), -l * k.R(0.1f, 0.6f), k.R(-0.15f, 0.15f)));
                }
        }

        private static void Collapse(DressKit k, Vector3 at, float yaw, float rx, float rz, float high, int slabs)
        {
            k.Place(at, yaw);
            float px = k.R(-0.25f, 0.25f), pz = k.R(-0.25f, 0.25f);
            k.Mat(DressMat.Rubble); Heap(k, Vector3.zero, rx, rz, high, 1.5f, false, px, pz);
            float Y(float x, float z) { float u = x / rx - px, v = z / rz - pz, r = Mathf.Sqrt(u * u + v * v); return high * Mathf.Pow(Mathf.Clamp01(1f - r / Mathf.Max(0.2f, 1f + (u * px + v * pz) / Mathf.Max(0.01f, r))), 0.8f); }
            for (int i = 0; i < slabs; i++)
            {
                float a = k.R(0f, 6.28f), r = k.R(0.1f, 0.75f), x = Mathf.Cos(a) * r * rx, z = Mathf.Sin(a) * r * rz;
                Slab(k, new Vector3(x, Y(x, z) + 0.4f, z), new Vector3(k.R(1.8f, 5f), k.R(0.22f, 0.34f), k.R(1.6f, 3.6f)), Quaternion.Euler(k.R(-38f, 38f), k.R(0f, 360f), k.R(-38f, 38f)));
            }
            for (int i = 0; i < slabs * 9; i++)
            {
                float a = k.R(0f, 6.28f), r = Mathf.Sqrt(k.R(0f, 1.1f)), x = Mathf.Cos(a) * r * rx, z = Mathf.Sin(a) * r * rz, s = k.R(0.25f, 0.95f);
                int what = k.I(5); if (what < 2) k.Mat(CityMat.Concrete); else if (what == 2) k.Mat(CityMat.Brick); else if (what == 3) k.Mat(CityMat.Limestone); else k.Mat(CityMat.BrickDark);
                k.Chunk(new Vector3(x, Mathf.Max(0f, Y(x, z)) + s * 0.2f, z), new Vector3(s * k.R(0.8f, 1.6f), s * k.R(0.45f, 0.8f), s), Quaternion.Euler(k.R(-35f, 35f), k.R(0f, 360f), k.R(-35f, 35f)), s * 0.16f);
            }
            // the small stuff between: this is what makes a heap of a house and not of sand
            for (int i = 0; i < slabs * 75; i++)
            {
                float a = k.R(0f, 6.28f), r = Mathf.Sqrt(k.R(0f, 1.05f)), x = Mathf.Cos(a) * r * rx, z = Mathf.Sin(a) * r * rz, s = k.R(0.08f, 0.34f); int what = k.I(6);
                if (what < 2) k.Mat(CityMat.Concrete); else if (what < 4) k.Mat(CityMat.Brick); else if (what == 4) k.Mat(CityMat.BrickDark); else k.Sign(s_brick[k.I(s_brick.Length)], 0.5f);
                k.Bit(new Vector3(x, Mathf.Max(0f, Y(x, z)) + s * 0.3f + k.R(-0.1f, 0.25f), z), new Vector3(s * k.R(1f, 2f), s * k.R(0.5f, 0.9f), s), Quaternion.Euler(k.R(-40f, 40f), k.R(0f, 360f), k.R(-40f, 40f)), 0.3f);
            }
            // boards, pipes
            for (int i = 0; i < slabs * 3; i++)
            {
                float a = k.R(0f, 6.28f), r = k.R(0.1f, 0.9f), x = Mathf.Cos(a) * r * rx, z = Mathf.Sin(a) * r * rz; Vector3 p = new Vector3(x, Y(x, z), z), d = new Vector3(k.R(-1f, 1f), k.R(-0.05f, 0.5f), k.R(-1f, 1f)).normalized * k.R(0.8f, 3f);
                if (i % 3 == 0) { k.Mat(CityMat.MetalRust); k.Tube(0.035f, 6, p, p + d); } else { k.Mat(CityMat.Wood); k.Beam(p, p + d, 0.14f, 0.045f); }
            }
            // steel of the frame
            for (int i = 0; i < slabs / 2 + 2; i++)
            {
                float a = k.R(0f, 6.28f), r = k.R(0f, 0.6f); Vector3 p = new Vector3(Mathf.Cos(a) * r * rx, 0f, Mathf.Sin(a) * r * rz); p.y = Y(p.x, p.z) - 0.4f;
                Vector3 d = new Vector3(k.R(-1f, 1f), k.R(0.05f, 0.75f), k.R(-1f, 1f)).normalized; k.Mat(i % 2 == 0 ? CityMat.MetalRust : CityMat.MetalDark); Girder(k, p, p + d * k.R(4f, 8.5f), 0.32f);
            }
            for (int i = 0; i < slabs; i++) { float a = k.R(0f, 6.28f), r = k.R(0f, 0.7f), x = Mathf.Cos(a) * r * rx, z = Mathf.Sin(a) * r * rz; Bars(k, new Vector3(x, Y(x, z), z), 5, 2.2f); }
        }

        /// <summary>An I of steel.</summary>
        private static void Girder(DressKit k, Vector3 a, Vector3 b, float h)
        {
            Vector3 d = (b - a).normalized, side = Vector3.Cross(Vector3.up, d).normalized, up = Vector3.Cross(d, side); var q = Quaternion.LookRotation(d, up); float l = (b - a).magnitude; Vector3 m = (a + b) * 0.5f;
            k.Box(m, new Vector3(0.02f, h, l), q); foreach (float s in new[] { -1f, 1f }) k.Box(m + up * (s * h * 0.5f), new Vector3(h * 0.6f, 0.025f, l), q);
        }

        private static void Ruins(CityContext c, DressKit k)
        {
            // what the houses at both ends of the streets left: behind the walls that close the map, higher than them
            Collapse(k, new Vector3(9.5f, 0f, -57f), 12f, 9.5f, 8f, 6.4f, 9); Collapse(k, new Vector3(-10.5f, 0f, -66f), -20f, 7f, 9f, 4.6f, 7);
            Collapse(k, new Vector3(-9.5f, 0f, 58f), 190f, 9.5f, 8f, 7.2f, 10); Collapse(k, new Vector3(11f, 0f, 68f), 150f, 6.5f, 9f, 4.2f, 6);
            Collapse(k, new Vector3(-55f, 0f, -5.5f), 80f, 6f, 8f, 5.2f, 7); Collapse(k, new Vector3(55f, 0f, 5.5f), 260f, 6f, 8f, 5.6f, 7);
            Collapse(k, new Vector3(-66f, 0f, 6f), 40f, 6f, 6f, 3.4f, 4); Collapse(k, new Vector3(66f, 0f, -6f), 220f, 6f, 6f, 3.4f, 4);
            // aprons along the fronts: nothing higher than a step where one walks, a little more in the corner of the wall
            for (int h = 0; h < 2; h++)
            {
                Apron(k, h, -14.65f, -12.4f, -26.5f, true, 1f); Apron(k, h, 14.65f, -14.5f, -16.5f, true, 1f); Apron(k, h, 14.65f, -27.5f, -24f, true, 1f);
                Apron(k, h, -8.65f, -32f, -24f, false, 1f); Apron(k, h, -8.65f, 16f, 27f, false, 1f);
            }
        }

        /// <summary>Broken wall at the foot of a front that runs along z (or along x), from a to b.</summary>
        private static void Apron(DressKit k, int h, float line, float a, float b, bool alongZ, float much, float side = 0f)
        {
            if (a > b) (a, b) = (b, a);
            float outward = side != 0f ? side : line < 0f ? 1f : -1f;
            for (float t = a; t < b; t += 2.2f)
            {
                if (k.Chance(0.35f) || much < 1f && k.Chance(1f - much)) continue;
                float w = k.R(0.7f, 1.3f);
                float x = alongZ ? line : t, z = alongZ ? t : line;
                foreach (var o in CityPlan.Openings) if (o.floor == 1 && o.IsDoor && ((h == 0 ? o.at : new Vector3(-o.at.x, o.at.y, -o.at.z)) - new Vector3(x, 0.15f, z)).sqrMagnitude < 5f) { x = float.NaN; break; }
                if (float.IsNaN(x)) continue;
                Spot(k, h, x, 0.15f, z, alongZ ? 90f : 0f);
                float s = alongZ ? outward : outward;
                k.Mat(DressMat.Rubble); Heap(k, new Vector3(0f, -0.02f, 0f), w, 0.62f, 0.26f, 0.10f, false, 0f, alongZ ? -0.5f * s : -0.5f * s);
                for (int i = 0; i < 9; i++)
                {
                    float q = k.R(0.05f, 0.16f), d = k.R(-0.25f, 0.30f); int what = k.I(4); if (what == 0) k.Mat(CityMat.Concrete); else if (what == 1) k.Mat(CityMat.Limestone); else k.Mat(CityMat.Brick);
                    k.Chunk(new Vector3(k.R(-w, w), q * 0.4f, d * s), new Vector3(q * 1.7f, q * 0.8f, q), Quaternion.Euler(k.R(-20f, 20f), k.R(0f, 360f), k.R(-20f, 20f)), q * 0.18f);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ litter

        private static readonly Rect[] s_paper = { DressSheet.Sign.News, DressSheet.Sign.News, DressSheet.Sign.Form, DressSheet.Sign.Card, DressSheet.Sign.Ration, DressSheet.Sign.White };
        private static readonly Rect[] s_brick = { DressSheet.Sign.BrickRed, DressSheet.Sign.BrickOld, DressSheet.Sign.BrickOld, DressSheet.Sign.BrickBlack, DressSheet.Sign.Stone, DressSheet.Sign.StoneDark };

        internal static bool Open(float x, float z)
        {
            // over the way down to the station there is no ground
            float ax = z < 0f ? x : -x, az = z < 0f ? z : -z;
            return !(ax > 10.2f && ax < 13.8f && az < -16.7f && az > -26.2f) && !OverLid(x, z);
        }

        private static void Litter(CityContext c, DressKit k)
        {
            k.Small = true;
            Vector3 Where(out bool inside)
            {
                inside = false; float x, z;
                do
                {
                    if (k.Chance(0.24f)) { InYard(k, out x, out z); continue; }
                    if (k.Chance(0.62f)) { x = k.R(-14.6f, 14.6f); z = k.R(-47f, 47f); } else { x = k.R(-43f, 43f); z = k.R(-8.7f, 8.7f); }
                    // most of it lies along the kerbs and at the walls
                    if (k.Chance(0.5f)) { if (Mathf.Abs(z) > 9f) x = Mathf.Sign(x) * (k.Chance(0.5f) ? k.R(7.6f, 9.6f) : k.R(12.8f, 14.8f)); else if (Mathf.Abs(x) > 15f) z = Mathf.Sign(z) * (k.Chance(0.5f) ? k.R(3.8f, 5.6f) : k.R(7.4f, 8.8f)); }
                } while (!Open(x, z));
                return new Vector3(x, CityPlan.GroundY(x, z), z);
            }
            for (int i = 0; i < 800; i++)
            {
                Vector3 p = Where(out _); int what = k.I(s_paper.Length); var size = what < 2 ? new Vector2(0.42f, 0.56f) : what == 2 ? new Vector2(0.21f, 0.29f) : what == 3 ? new Vector2(0.17f, 0.12f) : new Vector2(0.24f, 0.17f);
                k.Place(p, k.R(0f, 360f));
                // sheets are never flat: two halves with a fold
                var cell = s_paper[what]; float up = k.R(0.005f, 0.05f), hx = size.x * 0.5f, hy = size.y * 0.5f; Vector3 n = Vector3.up;
                k.Mat(DressMat.Sign); float cx = cell.center.x;
                Vector3 a = new Vector3(-hx, 0.012f + up, -hy), b = new Vector3(-hx, 0.012f + up * 0.6f, hy), d = new Vector3(0f, 0.012f, hy), e = new Vector3(0f, 0.012f, -hy), f = new Vector3(hx, 0.012f + up * 0.4f, hy), g = new Vector3(hx, 0.012f + up * 1.2f, -hy);
                int ia = k.V(a, n, new Vector2(cell.xMin, cell.yMin)), ib = k.V(b, n, new Vector2(cell.xMin, cell.yMax)), id = k.V(d, n, new Vector2(cx, cell.yMax)), ie = k.V(e, n, new Vector2(cx, cell.yMin)), fi = k.V(f, n, new Vector2(cell.xMax, cell.yMax)), ig = k.V(g, n, new Vector2(cell.xMax, cell.yMin));
                k.T(ia, ib, id); k.T(ia, id, ie); k.T(ie, id, fi); k.T(ie, fi, ig);
            }
            // bricks and stones, in throws: many small, few large, never over 0.12 m
            for (int i = 0; i < 150; i++)
            {
                Vector3 p = Where(out _); int n = 6 + k.I(18); float spread = k.R(0.5f, 2.2f);
                for (int j = 0; j < n; j++)
                {
                    float a = k.R(0f, 6.28f), r = spread * k.R(0f, 1f) * k.R(0.2f, 1f), x = p.x + Mathf.Cos(a) * r, z = p.z + Mathf.Sin(a) * r;
                    if (!Open(x, z) || Mathf.Abs(x) > 14.8f && Mathf.Abs(z) > 8.8f && !Outside(x, z)) continue;
                    k.Place(new Vector3(x, CityPlan.GroundY(x, z), z), k.R(0f, 360f), k.R(-12f, 12f)); k.Sign(s_brick[k.I(s_brick.Length)], 0.5f);
                    if (k.Chance(0.35f)) k.Bit(Vector3.up * 0.03f, new Vector3(0.20f, 0.065f, 0.095f), Quaternion.identity, 0.08f); else { float s = k.R(0.02f, 0.09f); k.Bit(Vector3.up * s * 0.35f, new Vector3(s * k.R(1f, 1.7f), s * 0.8f, s), Quaternion.identity, 0.35f); }
                }
            }
            // glass under the windows: crumbs and splinters
            foreach (var o in CityPlan.Openings)
            {
                if (o.floor > 2 || o.IsDoor || k.Chance(0.35f)) continue;
                Vector3 foot = o.at + o.Out * k.R(0.35f, 0.7f); if (Mathf.Abs(foot.x) > 43f || Mathf.Abs(foot.z) > 47f || !Open(foot.x, foot.z)) continue;
                Vector3 side = Vector3.Cross(Vector3.up, o.Out);
                for (int j = 0; j < 26; j++)
                {
                    Vector3 p = foot + side * (k.R(-0.7f, 0.7f) * o.width) + o.Out * (k.R(-0.25f, 1f) * k.R(0.2f, 1.3f)); if (!Open(p.x, p.z)) continue; p.y = CityPlan.GroundY(p.x, p.z);
                    k.Place(p, k.R(0f, 360f)); k.Sign(DressSheet.Sign.GlassGreen, 0.5f); float s = k.R(0.015f, 0.08f); k.Tri(new Vector3(-s, 0.004f, -s * 0.5f), new Vector3(s * k.R(0.4f, 1f), 0.006f + s * 0.1f, -s * 0.3f), new Vector3(k.R(-s, s) * 0.5f, 0.012f, s), Vector3.up);
                }
            }
            // cans, bottles, cartridge cases by the barriers
            for (int i = 0; i < 90; i++)
            {
                Vector3 p = Where(out _); k.Place(p, k.R(0f, 360f)); int w = k.I(3);
                k.Sign(w == 0 ? DressSheet.Sign.Silver : w == 1 ? DressSheet.Sign.ClothRed : DressSheet.Sign.GlassGreen, 0.4f);
                if (w < 2) k.Drum(new Vector3(0f, 0.033f, -0.055f), Vector3.forward, 0.032f, 0.115f, 9, 0.006f); else k.Lathe(new Vector3(0f, 0.034f, -0.12f), Vector3.forward, new[] { new Vector2(0f, 0f), new Vector2(0.033f, 0.004f), new Vector2(0.033f, 0.14f), new Vector2(0.013f, 0.19f), new Vector2(0.014f, 0.24f) }, 9);
            }
            k.Sign(DressSheet.Sign.Brass, 0.3f);
            foreach (var b in CityPlan.Solids)
            {
                if (b.kind != CityPlan.Kind.Low) continue;
                for (int i = 0; i < 16; i++)
                {
                    Vector3 p = b.Centre; Vector3 s = b.Size * 0.5f; float side = k.Chance(0.5f) ? 1f : -1f;
                    if (s.x > s.z) p += new Vector3(k.R(-s.x, s.x), 0f, side * (s.z + k.R(0.12f, 0.7f))); else p += new Vector3(side * (s.x + k.R(0.12f, 0.7f)), 0f, k.R(-s.z, s.z));
                    if (!Open(p.x, p.z)) continue; k.Place(new Vector3(p.x, CityPlan.GroundY(p.x, p.z), p.z), k.R(0f, 360f)); k.Sign(DressSheet.Sign.Brass, 0.3f); k.Tube(0.005f, 5, new Vector3(0f, 0.006f, 0f), new Vector3(0f, 0.006f, 0.044f));
                }
            }
        }
    }
}
