using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>The city bus, the tram and the flatbed truck. Sizes of the real ones: a midi bus of 9.4 by 2.55 m, a tram of 14 by
    /// 2.5 m (the common four axle car), a three axle truck of 7.6 m.</summary>
    internal sealed partial class DetailWrecks
    {
        /// <summary>A long body: sections with the given points, ends rounded in plan over <paramref name="round"/> metres.</summary>
        private static Vector2[] Long(float x, float half, float round, float narrow, Vector2[] pts, Func<float, float> floor)
        {
            float t = Mathf.Clamp01((Mathf.Abs(x) - (half - round)) / round), w = 1f - narrow * t * t;
            var o = new Vector2[pts.Length];
            for (int i = 0; i < pts.Length; i++)
            {
                float y = pts[i].x;
                if (i < 2) y = Mathf.Max(y, floor(x));
                else if (i == 2) y = Mathf.Max(y, floor(x) + 0.04f);
                // the roof falls a little at the very ends
                if (i >= pts.Length - 3) y -= t * t * 0.12f;
                o[i] = new Vector2(y, pts[i].y * w);
            }
            return o;
        }

        private static void LongStations(Loft f, float half, float round, float[] pillars, float pillarHalf, float[] holes)
        {
            f.At(-half, 4); f.At(half, 4); f.At(-half + round, 3); f.At(half - round, 3);
            foreach (float k in new[] { 0.3f, 0.65f }) { f.At(-half + round * k, 1); f.At(half - round * k, 1); }
            foreach (float x in pillars) { f.At(x - pillarHalf, 3); f.At(x + pillarHalf, 3); }
            foreach (float x in holes) f.At(x, 3);
            f.Fill(-half, half, 1.3f, 0);
            f.Fill(-half, half, 2.4f, 2);
        }

        private static float ArchAt(float x, float axle, float radius, float centre, float floor)
        {
            float d = Mathf.Abs(x - axle), a = radius + 0.09f;
            return d < a ? Mathf.Max(floor, centre + Mathf.Sqrt(a * a - d * d)) : floor;
        }

        private static readonly int[] s_longKeep = { 4, 4, 2, 4, 4, 3, 2, 4 };

        // ------------------------------------------------------------------------------------------------ bus

        private const float BusHalf = 4.7f, BusFront = 2.95f, BusRear = -2.55f, BusWheel = 0.5f;
        private static readonly Vector2[] s_bus = { new Vector2(0.42f, 0f), new Vector2(0.42f, 1.22f), new Vector2(0.8f, 1.275f), new Vector2(1.25f, 1.275f), new Vector2(2.45f, 1.25f), new Vector2(2.82f, 1.17f), new Vector2(3.0f, 0.82f), new Vector2(3.07f, 0f) };
        private static readonly float[] s_busPillars = { -3.55f, -2.2f, -0.95f, 0.35f, 1.65f, 2.95f };

        /// <summary>Lies on its roof: <paramref name="world"/> stands on what the roof rests on.</summary>
        private static void Bus(DetailSink s, Matrix4x4 world, int seed, bool crumbs)
        {
            var r = new DetailRng(seed, 2);
            var f = new Loft { Keep = s_longKeep, Thick = 0.04f, InsideTo = 4, Section = x => Long(x, BusHalf, 0.45f, 0.14f, s_bus, v => Mathf.Max(ArchAt(v, BusFront, BusWheel, BusWheel, 0.42f), ArchAt(v, BusRear, BusWheel, BusWheel, 0.42f))) };
            float[] doors = { 3.2f, 4.25f, -0.35f, 0.95f };
            LongStations(f, BusHalf, 0.45f, s_busPillars, 0.07f, doors);
            foreach (float xa in new[] { BusFront, BusRear }) foreach (float k in new[] { -0.59f, -0.42f, 0f, 0.42f, 0.59f }) f.At(xa + k, k == 0f || Mathf.Abs(k) > 0.5f ? 3 : 1);
            f.Cell = (side, x, j, m) =>
            {
                var mat = Burnt(m, seed, j >= 4 ? 0.25f : -0.1f);
                if (side == 0)
                {
                    // windscreen and rear pane
                    if (j >= 3 && j <= 3) return null;
                    if (x > 0f && j == 2) return null;
                    return mat;
                }
                if (side > 0 && (x > doors[0] && x < doors[1] || x > doors[2] && x < doors[3]) && j >= 1 && j <= 3) return null;
                if (j == 3)
                {
                    foreach (float p in s_busPillars) if (Mathf.Abs(x - p) < 0.071f) return mat;
                    return Mathf.Abs(x) > BusHalf - 0.3f ? mat : (DetailMat?)null;
                }
                // a panel torn off here and there
                if (j <= 2 && j >= 1 && Noise(new Vector3(x * 0.9f, j * 2.3f, side * 3f), seed + 44) > 0.62f) return null;
                return j == 0 ? DetailMat.DarkMetal : mat;
            };
            f.Bend = q =>
            {
                // the roof it lies on is pressed in, and the body is twisted
                float crush = Mathf.Clamp01((q.y - 2.45f) / 0.62f);
                q.y -= crush * (0.14f + 0.07f * Noise(new Vector3(q.x * 0.8f, q.z, 0f), seed));
                q.z *= 1f + 0.04f * crush + 0.015f * Noise(new Vector3(q.x * 0.6f, q.y, 1f), seed + 2);
                q.z += (q.x / BusHalf) * 0.06f * (q.y - 0.4f);
                return Dents(q, seed, 0.035f);
            };
            // upside down: turned about the length axis, the pressed roof on the ground
            var flip = DetailSink.Matrix(new Vector3(0f, 2.9f, 0f), Vector3.right, -Vector3.up, -Vector3.forward);
            s.AtWorld(world * flip);
            s.Begin(DetailMat.Rust, true, 0f, false);
            for (int l = 0; l < s.Levels; l++) if (s.Level(l)) DrawLoft(s, f, l);
            Vector3 B(float x, float y, float z) => f.Bend(new Vector3(x, y, z));
            s.Mat(DetailMat.Rust);
            foreach (float p in s_busPillars)
                for (int side = -1; side <= 1; side += 2) Strut(s, B(p, 1.22f, side * 1.27f), B(p + (r.Next() - 0.5f) * 0.08f, 2.47f, side * 1.245f), 0.1f, 0.05f);
            // waist and cant rails that hold the sides together
            foreach (float y in new[] { 1.23f, 2.44f })
                for (int side = -1; side <= 1; side += 2)
                    DetailKit.Sweep(s, DetailSection.Box(0.06f, 0.075f), new[] { B(-BusHalf + 0.2f, y, side * 1.25f), B(-1.5f, y, side * 1.275f), B(1.5f, y, side * 1.275f), B(BusHalf - 0.2f, y, side * 1.25f) }, Vector3.up);
            // underside, now on top: frame, axles, tank, engine, exhaust and prop shaft
            s.Mat(DetailMat.DarkMetal);
            for (int side = -1; side <= 1; side += 2) DetailKit.Bar(s, DetailSection.Box(0.08f, 0.2f), B(-4.3f, 0.36f, side * 0.48f), B(4.3f, 0.36f, side * 0.48f), Vector3.up);
            for (float x = -4.1f; x <= 4.2f; x += 1.17f) DetailKit.Box(s, B(x, 0.37f, 0f), new Vector3(0.09f, 0.14f, 0.94f), 0.012f);
            foreach (float xa in new[] { BusFront, BusRear })
            {
                DetailKit.Rod(s, B(xa, BusWheel, -1.0f), B(xa, BusWheel, 1.0f), 0.07f, true, 6);
                for (int side = -1; side <= 1; side += 2)
                {
                    // leaf springs
                    for (int k = 0; k < 3; k++) DetailKit.Tube(s, new[] { B(xa - 0.55f + k * 0.08f, 0.33f - k * 0.03f, side * 0.62f), B(xa, 0.42f - k * 0.04f, side * 0.62f), B(xa + 0.55f - k * 0.08f, 0.33f - k * 0.03f, side * 0.62f) }, 0.018f, 0f, false, 4);
                }
            }
            DetailKit.Box(s, B(BusRear, BusWheel, 0.0f), new Vector3(0.34f, 0.3f, 0.34f), 0.08f);
            DetailKit.Rod(s, B(BusRear + 0.2f, 0.42f, 0f), B(1.4f, 0.34f, 0.04f), 0.045f, true, 6);
            DetailKit.Box(s, B(-3.7f, 0.33f, -0.3f), new Vector3(1.0f, 0.4f, 0.85f), 0.06f);
            DetailKit.Tube(s, new[] { B(-3.3f, 0.25f, 0.6f), B(-1.6f, 0.25f, 0.75f), B(0.3f, 0.3f, 0.72f), B(0.5f, 0.3f, 1.0f), B(1.0f, 0.3f, 1.0f) }, 0.055f, 0.2f, true, 6);
            s.Mat(DetailMat.Rust);
            DetailKit.Lathe(s, B(0.6f, 0.28f, -0.82f), Vector3.right, new[] { new Vector2(0f, -0.55f), new Vector2(0.17f, -0.55f), new Vector2(0.2f, -0.45f), new Vector2(0.2f, 0.45f), new Vector2(0.17f, 0.55f), new Vector2(0f, 0.55f) }, 14);
            for (int k = 0; k < 2; k++) DetailKit.Box(s, B(1.6f + k * 0.5f, 0.3f, 0.8f), new Vector3(0.42f, 0.24f, 0.36f), 0.03f);
            // wheels: single in front, double behind; the rubber burnt off some
            for (int k = 0; k < 4; k++)
            {
                float x = k < 2 ? BusFront : BusRear, side = k % 2 == 0 ? 1f : -1f;
                int state = k == 1 ? 2 : k == 2 ? 0 : 1;
                HeavyWheel(s, B(x, BusWheel, side * 1.1f), new Vector3(0f, 0f, side), BusWheel, state, seed + k, k >= 2);
            }
            // seats and poles inside
            s.Begin(DetailMat.DarkMetal, true, Mid, false);
            for (float x = -3.6f; x < 2.6f; x += 0.82f)
                for (int side = -1; side <= 1; side += 2)
                {
                    if (side > 0 && x > -0.8f && x < 1.3f || r.Chance(0.12f)) continue;
                    float z = side * 0.78f, lean = r.Range(-0.08f, 0.08f);
                    Vector3 a = B(x, 0.45f, z - 0.36f), b = B(x - 0.12f + lean, 1.52f, z - 0.34f), c = B(x - 0.12f + lean, 1.52f, z + 0.34f), d = B(x, 0.45f, z + 0.36f);
                    DetailKit.Tube(s, new[] { a, b, c, d }, 0.022f, 0f, false, 4);
                    DetailKit.Box(s, B(x - 0.06f, 1.12f, z), new Vector3(0.035f, 0.5f, 0.68f), 0.01f);
                    DetailKit.Box(s, B(x + 0.18f, 0.9f, z), new Vector3(0.42f, 0.04f, 0.7f), 0.01f);
                }
            s.Mat(DetailMat.Rust);
            for (float x = -2.9f; x < 4f; x += 1.3f) DetailKit.Rod(s, B(x, 0.45f, 0.36f), B(x + r.Bell() * 0.15f, 2.85f, 0.34f), 0.018f, false, 4);
            for (int side = -1; side <= 1; side += 2) DetailKit.Rod(s, B(-3.9f, 2.55f, side * 0.45f), B(3.9f, 2.5f, side * 0.47f), 0.018f, false, 4);
            s.Begin(DetailMat.Rust, true, 0f, false);
            // torn sheets hanging from the sides
            for (int k = 0; k < 2; k++)
            {
                float x = r.Range(-4f, 3.6f), side = r.Chance(0.5f) ? 1f : -1f, len = r.Range(0.6f, 1.2f);
                var q = Quaternion.LookRotation(new Vector3(0f, 0f, side)) * Quaternion.Euler(r.Range(-35f, 5f), 0f, r.Range(-20f, 20f));
                s.Mat(r.Chance(0.5f) ? DetailMat.Rust : DetailMat.DarkMetal);
                DetailKit.TornPlate(s, B(x, 1.2f, side * 1.3f), new Vector2(len, r.Range(0.3f, 0.6f)), q, 0.008f, 0.12f, r.Range(20f, 70f), seed + k * 7);
            }
            if (crumbs)
            {
                s.At = Matrix4x4.identity;
                s.AtWorld(world);
                s.Begin(DetailMat.Glass, false, Near, false);
                Crumbs(s, BusHalf, 1.5f, seed, 90);
            }
            s.End();
        }

        private static void Crumbs(DetailSink s, float half, float halfW, int seed, int many)
        {
            if (!s.Level(0)) return;
            var r = new DetailRng(seed, 71);
            for (int i = 0; i < many; i++)
            {
                var c = new Vector3(r.Range(-half, half), r.Range(0.008f, 0.02f), (r.Chance(0.5f) ? 1f : -1f) * (halfW + r.Bell() * 0.9f));
                float a = r.Range(0f, 6.28f), size = r.Range(0.02f, 0.06f);
                Vector3 u = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * size, v = new Vector3(-u.z, r.Range(-0.4f, 0.4f) * size, u.x);
                s.Tri(c - u, c + u * 0.6f + v * 0.3f, c + v, Vector3.up);
            }
        }

        /// <summary>A wheel of a heavy vehicle at its middle, outer face along axis. 0: rim, 1: burnt flat tyre.</summary>
        private static void HeavyWheel(DetailSink s, Vector3 c, Vector3 axis, float radius, int state, int seed, bool twin)
        {
            float rim = radius * 0.6f;
            var q = Quaternion.LookRotation(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up);
            for (int w = 0; w < (twin ? 2 : 1); w++)
            {
                Vector3 at = c - axis * (w * 0.3f);
                s.Mat(DetailMat.Rust);
                DetailKit.Lathe(s, at, axis, new[] { new Vector2(0f, 0.12f), new Vector2(rim * 0.35f, 0.12f), new Vector2(rim * 0.42f, 0.02f), new Vector2(rim * 0.8f, -0.02f), new Vector2(rim * 0.95f, 0.1f), new Vector2(rim * 1.04f, 0.1f), new Vector2(rim, -0.12f), new Vector2(0f, -0.12f) }, 12);
                if (state == 1) Tyre(s, at, q, rim * 0.98f, radius, -100f, seed + w, 1.15f);
            }
            s.Mat(DetailMat.DarkMetal);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f + 0.2f;
                Vector3 h = c + q * new Vector3(Mathf.Cos(a) * rim * 0.6f, Mathf.Sin(a) * rim * 0.6f, 0.012f), u = q * new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * rim * 0.16f, v = q * new Vector3(-Mathf.Sin(a), Mathf.Cos(a), 0f) * rim * 0.11f;
                for (int l = 0; l < 3; l++) if (s.Level(l)) s.Quad(h - u, h - v, h + u, h + v, axis);
                DetailKit.Drum(s, c + q * new Vector3(Mathf.Cos(a) * rim * 0.22f, Mathf.Sin(a) * rim * 0.22f, 0.12f), axis, 0.022f, 0.035f, 0f, 6, false);
            }
        }

        // ------------------------------------------------------------------------------------------------ tram

        private const float TramHalf = 7.0f, TramBogie = 3.9f;
        private static readonly Vector2[] s_tram = { new Vector2(0.55f, 0f), new Vector2(0.55f, 1.14f), new Vector2(0.95f, 1.25f), new Vector2(1.42f, 1.25f), new Vector2(2.5f, 1.22f), new Vector2(2.82f, 1.13f), new Vector2(3.02f, 0.78f), new Vector2(3.12f, 0f) };
        private static readonly float[] s_tramPillars = { -6.0f, -5.1f, -3.75f, -2.65f, -1.5f, -0.35f, 1.45f, 2.6f, 3.75f, 4.85f, 6.0f };

        /// <summary>Stands on y = 0 of the rail head, nose to +x.</summary>
        private static void Tram(DetailSink s, Matrix4x4 world, int seed)
        {
            var r = new DetailRng(seed, 4);
            var f = new Loft { Keep = s_longKeep, Thick = 0.045f, InsideTo = 4, Section = x => Long(x, TramHalf, 1.25f, 0.45f, s_tram, v => 0.55f) };
            float[] doors = { 4.95f, 5.9f, 0.05f, 1.35f, -4.95f, -3.95f };
            LongStations(f, TramHalf, 1.25f, s_tramPillars, 0.065f, doors);
            f.Cell = (side, x, j, m) =>
            {
                var mat = Burnt(m, seed, j >= 4 ? 0.2f : j <= 2 ? -0.05f : 0f);
                if (side == 0) return j == 3 || j == 2 && x > 0f ? (DetailMat?)null : mat;
                if (side > 0 && j >= 1 && j <= 3)
                    for (int i = 0; i < doors.Length; i += 2) if (x > doors[i] && x < doors[i + 1]) return null;
                if (j == 3)
                {
                    foreach (float p in s_tramPillars) if (Mathf.Abs(x - p) < 0.066f) return mat;
                    return Mathf.Abs(x) > TramHalf - 0.2f ? mat : (DetailMat?)null;
                }
                if (j <= 2 && j >= 1 && Noise(new Vector3(x * 0.8f, j * 2.1f, side * 3f), seed + 44) > 0.6f) return null;
                // the roof torn open in two places
                if (j >= 5 && Noise(new Vector3(x * 0.55f, side * 0.7f + j, 0f), seed + 61) > 0.58f) return null;
                return j == 0 ? DetailMat.DarkMetal : mat;
            };
            f.Bend = q =>
            {
                float nose = Mathf.Clamp01((q.x - (TramHalf - 1.6f)) / 1.6f);
                q.x -= nose * nose * (0.3f + 0.2f * Noise(new Vector3(q.y * 1.7f, q.z * 1.9f, 0f), seed));
                // the middle sags
                float m = q.x / TramHalf;
                q.y -= (1f - m * m) * 0.1f * Mathf.Clamp01(q.y);
                return Dents(q, seed, 0.035f);
            };
            s.AtWorld(world);
            s.Begin(DetailMat.Rust, true, 0f, false);
            for (int l = 0; l < s.Levels; l++) if (s.Level(l)) DrawLoft(s, f, l);
            Vector3 B(float x, float y, float z) => f.Bend(new Vector3(x, y, z));
            s.Mat(DetailMat.Rust);
            foreach (float p in s_tramPillars)
                for (int side = -1; side <= 1; side += 2)
                {
                    float z = Long(p, TramHalf, 1.25f, 0.45f, s_tram, v => 0.55f)[3].y;
                    Strut(s, B(p, 1.4f, side * z), B(p + r.Bell() * 0.04f, 2.52f, side * z * 0.978f), 0.085f, 0.045f);
                }
            foreach (float y in new[] { 1.4f, 2.48f })
                for (int side = -1; side <= 1; side += 2)
                {
                    float z = y < 2f ? 1.25f : 1.22f;
                    DetailKit.Sweep(s, DetailSection.Box(0.05f, 0.08f), new[] { B(-TramHalf + 0.3f, y, side * z * 0.68f), B(-TramHalf + 1.0f, y, side * z * 0.95f), B(-TramHalf + 1.9f, y, side * z), B(0f, y, side * z), B(TramHalf - 1.9f, y, side * z), B(TramHalf - 1.0f, y, side * z * 0.95f), B(TramHalf - 0.3f, y, side * z * 0.68f) }, Vector3.up);
                }
            // lamps and the frame of the destination box on the nose
            float zn = 0.5f;
            for (int side = -1; side <= 1; side += 2)
            {
                s.Mat(DetailMat.Rust);
                var lamp = B(TramHalf + 0.02f, 0.95f, side * zn);
                DetailKit.Lathe(s, lamp, Vector3.right, new[] { new Vector2(0.06f, -0.03f), new Vector2(0.1f, 0.03f), new Vector2(0.135f, 0.05f), new Vector2(0.14f, -0.04f) }, 14);
                s.Mat(DetailMat.DarkMetal);
                DetailKit.Drum(s, lamp - new Vector3(0.03f, 0f, 0f), Vector3.right, 0.08f, 0.02f, 0f, 10, false);
            }
            s.Mat(DetailMat.DarkMetal);
            DetailKit.Box(s, B(TramHalf - 0.05f, 2.72f, 0f), new Vector3(0.12f, 0.28f, 0.95f), 0.03f);
            DetailKit.Sweep(s, DetailSection.Bar(0.09f, 0.16f, 0.02f), new[] { B(TramHalf - 0.35f, 0.58f, -0.9f), B(TramHalf + 0.12f, 0.55f, -0.45f), B(TramHalf + 0.12f, 0.52f, 0.45f), B(TramHalf - 0.4f, 0.38f, 0.95f) }, Vector3.up);
            // the skirt, the bogies and their wheels
            for (int side = -1; side <= 1; side += 2)
                foreach (var (a, b) in new[] { (-TramHalf + 0.6f, -TramBogie - 1.2f), (-TramBogie + 1.2f, TramBogie - 1.2f), (TramBogie + 1.2f, TramHalf - 0.6f) })
                    DetailKit.Box(s, B((a + b) * 0.5f, 0.42f, side * 1.13f), new Vector3(b - a, 0.26f, 0.04f), 0.008f);
            foreach (float xb in new[] { -TramBogie, TramBogie })
            {
                s.Mat(DetailMat.DarkMetal);
                DetailKit.Box(s, B(xb, 0.52f, 0f), new Vector3(2.0f, 0.12f, 1.5f), 0.03f);
                for (int side = -1; side <= 1; side += 2)
                {
                    DetailKit.Sweep(s, DetailSection.Bar(0.1f, 0.12f, 0.02f), new[] { B(xb - 1.2f, 0.42f, side * 0.88f), B(xb - 0.75f, 0.5f, side * 0.88f), B(xb - 0.3f, 0.3f, side * 0.88f), B(xb + 0.3f, 0.3f, side * 0.88f), B(xb + 0.75f, 0.5f, side * 0.88f), B(xb + 1.2f, 0.42f, side * 0.88f) }, Vector3.up);
                    for (int k = 0; k < 2; k++) DetailKit.Lathe(s, B(xb - 0.12f + k * 0.24f, 0.33f, side * 0.93f), Vector3.up, new[] { new Vector2(0.08f, 0f), new Vector2(0.08f, 0.18f), new Vector2(0f, 0.18f) }, 10);
                }
                foreach (float xa in new[] { -0.95f, 0.95f })
                {
                    DetailKit.Rod(s, B(xb + xa, 0.35f, -0.82f), B(xb + xa, 0.35f, 0.82f), 0.06f, true, 6);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        s.Mat(DetailMat.Rust);
                        DetailKit.Lathe(s, B(xb + xa, 0.35f, side * 0.74f), new Vector3(0f, 0f, side), new[] { new Vector2(0f, -0.06f), new Vector2(0.39f, -0.06f), new Vector2(0.39f, -0.035f), new Vector2(0.35f, -0.02f), new Vector2(0.34f, 0.07f), new Vector2(0.26f, 0.05f), new Vector2(0.1f, 0.03f), new Vector2(0.09f, 0.14f), new Vector2(0f, 0.14f) }, 12);
                        s.Mat(DetailMat.DarkMetal);
                    }
                }
            }
            // roof: boxes, and the pantograph knocked down across the roof
            s.Mat(DetailMat.Sheet);
            DetailKit.Box(s, B(-3.2f, 3.2f, 0.05f), new Vector3(1.9f, 0.22f, 1.25f), 0.05f);
            DetailKit.Box(s, B(-0.8f, 3.17f, -0.1f), new Vector3(1.0f, 0.16f, 0.9f), 0.04f);
            s.Mat(DetailMat.DarkMetal);
            Vector3 foot = B(2.6f, 3.2f, 0f);
            foreach (int side in new[] { -1, 1 })
            {
                DetailKit.Rod(s, foot + new Vector3(-0.5f, -0.05f, side * 0.45f), foot + new Vector3(-0.5f, 0.06f, side * 0.45f), 0.06f, true, 6);
                DetailKit.Tube(s, new[] { foot + new Vector3(-0.5f, 0.06f, side * 0.45f), foot + new Vector3(1.0f, 0.75f, side * 0.3f), foot + new Vector3(-0.15f, 1.65f, side * 0.14f) }, 0.028f, 0.05f, true, 6);
                DetailKit.Rod(s, foot + new Vector3(0.8f, -0.05f, side * 0.45f), foot + new Vector3(1.0f, 0.75f, side * 0.3f), 0.016f, false, 5);
            }
            DetailKit.Rod(s, foot + new Vector3(-0.15f, 1.65f, -0.8f), foot + new Vector3(-0.1f, 1.68f, 0.8f), 0.024f, true, 6);
            DetailKit.Tube(s, new[] { foot + new Vector3(-0.1f, 1.68f, 0.8f), foot + new Vector3(-0.1f, 1.5f, 1.0f) }, 0.02f, 0f, false, 5);
            DetailKit.Cable(s, foot + new Vector3(-0.1f, 1.68f, -0.5f), B(5.8f, 2.4f, -1.3f), 0.5f, 0.012f, 10);
            // seats and hand rails inside
            s.Begin(DetailMat.DarkMetal, true, Mid, false);
            for (float x = -5.6f; x < 4.6f; x += 0.84f)
            {
                int side = -1;
                float z = side * 0.78f;
                if (r.Chance(0.15f)) continue;
                DetailKit.Box(s, B(x - 0.06f, 1.3f, z), new Vector3(0.04f, 0.55f, 0.5f), 0.01f);
                DetailKit.Box(s, B(x + 0.16f, 1.02f, z), new Vector3(0.4f, 0.04f, 0.52f), 0.01f);
                DetailKit.Rod(s, B(x, 0.58f, z), B(x, 1.05f, z), 0.025f, false, 5);
                if (x > -3.8f && x < -0.4f) DetailKit.Box(s, B(x - 0.06f, 1.3f, -z), new Vector3(0.04f, 0.55f, 0.5f), 0.01f);
            }
            s.Mat(DetailMat.Rust);
            for (float x = -5.4f; x < 5.6f; x += 1.55f) DetailKit.Rod(s, B(x, 0.58f, 0.3f), B(x + r.Bell() * 0.2f, 2.95f, 0.3f), 0.019f, false, 4);
            for (int side = -1; side <= 1; side += 2) DetailKit.Rod(s, B(-5.8f, 2.55f, side * 0.45f), B(5.8f, 2.5f, side * 0.47f), 0.018f, false, 4);
            s.Begin(DetailMat.Rust, true, 0f, false);
            for (int k = 0; k < 3; k++)
            {
                float x = r.Range(-5.4f, 5.4f), side = r.Chance(0.5f) ? 1f : -1f;
                var q = Quaternion.LookRotation(new Vector3(0f, 0f, side)) * Quaternion.Euler(r.Range(-25f, 10f), 0f, r.Range(-20f, 20f) + (k % 2 == 0 ? 180f : 0f));
                s.Mat(r.Chance(0.5f) ? DetailMat.Rust : DetailMat.DarkMetal);
                DetailKit.TornPlate(s, B(x, k % 2 == 0 ? 1.4f : 2.55f, side * 1.28f), new Vector2(r.Range(0.5f, 1.1f), r.Range(0.3f, 0.6f)), q, 0.008f, 0.12f, r.Range(20f, 65f), seed + k * 7);
            }
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ truck

        private static readonly Vector2[] s_cab = { new Vector2(1.05f, 0f), new Vector2(1.05f, 1.15f), new Vector2(1.55f, 1.23f), new Vector2(1.95f, 1.23f), new Vector2(2.7f, 1.17f), new Vector2(2.92f, 1.04f), new Vector2(3.02f, 0.75f), new Vector2(3.06f, 0f) };
        private static readonly int[] s_cabKeep = { 4, 4, 2, 4, 4, 3, 2, 4 };

        /// <summary>Stands on its wheels at y = 0, nose to +x. Axles at 2.75, -1.4 and -2.75.</summary>
        private static void Truck(DetailSink s, Matrix4x4 world, int seed)
        {
            var r = new DetailRng(seed, 6);
            var f = new Loft
            {
                Keep = s_cabKeep, Thick = 0.04f,
                Section = x =>
                {
                    var o = Long(x, 10f, 0f + 0.001f, 0f, s_cab, v => Mathf.Max(1.05f, ArchAt(v, 2.75f, 0.54f, 0.54f, 0.75f)));
                    // the front leans back over the screen
                    return o;
                }
            };
            foreach (float x in new[] { 1.65f, 1.75f, 2.1f, 2.45f, 2.75f, 3.05f, 3.4f, 3.62f, 3.8f }) f.At(x, x == 1.65f || x == 3.8f || x == 1.75f || x == 3.62f ? 4 : 2);
            f.Fill(1.65f, 3.8f, 0.3f, 0);
            f.Cell = (side, x, j, m) =>
            {
                var mat = Burnt(m, seed, j >= 4 ? 0.3f : -0.05f);
                if (side == 0) return x > 2.5f && j == 3 ? (DetailMat?)null : mat;
                if (j == 3 && x > 1.75f && x < 3.62f) return null;
                // one door gone
                if (side > 0 && j >= 1 && j <= 2 && x > 2.1f && x < 3.4f) return null;
                return j == 0 ? DetailMat.DarkMetal : mat;
            };
            f.Bend = q =>
            {
                float nose = Mathf.Clamp01((q.x - 2.9f) / 0.9f);
                q.x -= nose * (0.18f + 0.25f * Mathf.Clamp01((q.z + 0.4f) / 1.6f)) * (1f - 0.4f * Mathf.Clamp01((q.y - 1.9f)));
                float high = Mathf.Clamp01((q.y - 2.1f) / 0.9f);
                q.y -= high * (0.12f + 0.12f * Mathf.Clamp01(q.z));
                q.x -= high * 0.1f;
                return Dents(q, seed, 0.04f);
            };
            s.AtWorld(world);
            s.Begin(DetailMat.Rust, true, 0f, false);
            for (int l = 0; l < s.Levels; l++) if (s.Level(l)) DrawLoft(s, f, l);
            Vector3 B(float x, float y, float z) => f.Bend(new Vector3(x, y, z));
            s.Mat(DetailMat.Rust);
            for (int side = -1; side <= 1; side += 2)
            {
                Strut(s, B(1.72f, 1.95f, side * 1.22f), B(1.72f, 2.72f, side * 1.165f), 0.14f, 0.07f);
                Strut(s, B(3.68f, 1.95f, side * 1.22f), B(3.64f, 2.72f, side * 1.165f), 0.1f, 0.07f);
                Strut(s, B(1.72f, 2.7f, side * 1.17f), B(3.66f, 2.7f, side * 1.17f), 0.08f, 0.06f);
                Strut(s, B(1.72f, 1.95f, side * 1.23f), B(3.7f, 1.95f, side * 1.23f), 0.07f, 0.06f);
                // mudguards
                var arch = new Vector3[7];
                for (int i = 0; i < 7; i++) { float a = Mathf.PI * (0.08f + 0.84f * i / 6f); arch[i] = new Vector3(2.75f + Mathf.Cos(a) * 0.68f, 0.54f + Mathf.Sin(a) * 0.68f, side * 1.14f); }
                DetailKit.Sweep(s, DetailSection.Bar(0.36f, 0.04f, 0.008f), arch, new Vector3(0f, 0f, 1f));
            }
            // grille, bumper, lamps
            s.Mat(DetailMat.DarkMetal);
            for (int k = 0; k < 6; k++) Strut(s, B(3.81f, 1.25f + k * 0.09f, -0.75f), B(3.81f, 1.25f + k * 0.09f, 0.75f), 0.035f, 0.035f);
            DetailKit.Sweep(s, DetailSection.Bar(0.14f, 0.22f, 0.03f), new[] { new Vector3(3.55f, 0.78f, -1.22f), new Vector3(3.78f, 0.78f, -0.8f), new Vector3(3.7f, 0.74f, 0.5f), new Vector3(3.35f, 0.55f, 1.22f) }, Vector3.up);
            s.Mat(DetailMat.Rust);
            for (int side = -1; side <= 1; side += 2) DetailKit.Lathe(s, new Vector3(3.8f, 0.98f, side * 0.95f), Vector3.right, new[] { new Vector2(0.06f, -0.08f), new Vector2(0.11f, 0f), new Vector2(0.13f, 0.02f), new Vector2(0.13f, -0.08f) }, 12);
            // frame rails and cross members
            s.Mat(DetailMat.DarkMetal);
            for (int side = -1; side <= 1; side += 2) DetailKit.Bar(s, DetailSection.Box(0.09f, 0.26f), new Vector3(-3.75f, 0.92f, side * 0.46f), new Vector3(3.5f, 0.92f, side * 0.46f), Vector3.up);
            for (float x = -3.6f; x < 3.5f; x += 1.15f) DetailKit.Box(s, new Vector3(x, 0.93f, 0f), new Vector3(0.1f, 0.18f, 0.9f), 0.012f);
            DetailKit.Box(s, new Vector3(2.6f, 0.95f, 0f), new Vector3(0.9f, 0.45f, 0.7f), 0.08f);
            DetailKit.Rod(s, new Vector3(2.1f, 0.8f, 0f), new Vector3(-2.75f, 0.54f, 0f), 0.055f, true, 6);
            // exhaust stack behind the cab, fuel tank, spare
            DetailKit.Tube(s, new[] { new Vector3(1.7f, 0.85f, -0.7f), new Vector3(1.45f, 0.85f, -0.9f), new Vector3(1.45f, 2.9f, -0.95f), new Vector3(1.3f, 3.05f, -0.95f) }, 0.08f, 0.15f, false, 10);
            s.Mat(DetailMat.Rust);
            DetailKit.Lathe(s, new Vector3(0.7f, 0.85f, 0.9f), Vector3.right, new[] { new Vector2(0f, -0.6f), new Vector2(0.29f, -0.6f), new Vector2(0.32f, -0.55f), new Vector2(0.32f, -0.3f), new Vector2(0.335f, -0.28f), new Vector2(0.32f, -0.25f), new Vector2(0.32f, 0.25f), new Vector2(0.335f, 0.28f), new Vector2(0.32f, 0.3f), new Vector2(0.32f, 0.55f), new Vector2(0.29f, 0.6f), new Vector2(0f, 0.6f) }, 16);
            // axles and wheels
            s.Mat(DetailMat.DarkMetal);
            foreach (float xa in new[] { 2.75f, -1.4f, -2.75f })
            {
                DetailKit.Rod(s, new Vector3(xa, 0.54f, -1.0f), new Vector3(xa, 0.54f, 1.0f), 0.08f, true, 6);
                for (int side = -1; side <= 1; side += 2)
                {
                    int state = xa < 0f && side > 0 && xa < -2f ? 0 : 1;
                    HeavyWheel(s, new Vector3(xa, state == 0 ? 0.4f : 0.54f, side * 1.08f), new Vector3(0f, 0f, side), 0.54f, state, seed + (int)(xa * 7f) + side, xa < 0f);
                }
            }
            // the load bed: boards on bearers, sides of steel, one down and one torn
            for (float x = -3.6f; x < 1.2f; x += 0.95f) { s.Mat(DetailMat.DarkMetal); DetailKit.Box(s, new Vector3(x, 1.11f, 0f), new Vector3(0.09f, 0.1f, 2.36f), 0.01f); }
            s.Mat(DetailMat.DarkMetal);
            for (int k = 0; k < 9; k++)
            {
                if (k == 6) continue;
                float z = -1.07f + k * 0.268f, from = -3.8f + (r.Chance(0.3f) ? r.Range(0.2f, 1.2f) : 0f);
                DetailKit.Board(s, new Vector3(from, 1.19f, z), new Vector3(1.25f, 1.19f - (k == 5 ? 0.04f : 0f), z), 0.25f, 0.05f, Vector3.up, seed + k, 0.05f);
            }
            s.Mat(DetailMat.Rust);
            // headboard with its bars
            for (int k = 0; k < 5; k++) DetailKit.Box(s, new Vector3(1.32f, 1.65f, -1.1f + k * 0.55f), new Vector3(0.05f, 0.95f, 0.07f), 0.01f);
            DetailKit.Box(s, new Vector3(1.32f, 2.12f, 0f), new Vector3(0.07f, 0.09f, 2.35f), 0.012f);
            DetailKit.Box(s, new Vector3(1.32f, 1.42f, 0f), new Vector3(0.04f, 0.4f, 2.35f), 0.01f);
            // the near side hangs open, the other stands, the tail gate is bent
            void Gate(Vector3 hinge, Quaternion q, float len)
            {
                DetailKit.Box(s, hinge + q * new Vector3(0f, 0.22f, 0f), new Vector3(len, 0.44f, 0.03f), q, 0.008f);
                for (float x = -len * 0.5f + 0.1f; x <= len * 0.5f; x += 0.55f) DetailKit.Box(s, hinge + q * new Vector3(x, 0.22f, 0.025f), new Vector3(0.05f, 0.42f, 0.03f), q, 0.008f);
                DetailKit.Box(s, hinge + q * new Vector3(0f, 0.445f, 0f), new Vector3(len, 0.05f, 0.06f), q, 0.012f);
            }
            Gate(new Vector3(-2.45f, 1.22f, -1.2f), Quaternion.Euler(-8f, 180f, 0f), 2.6f);
            Gate(new Vector3(0.0f, 1.22f, -1.2f), Quaternion.Euler(14f, 180f, 2f), 2.2f);
            Gate(new Vector3(-1.2f, 1.18f, 1.22f), Quaternion.Euler(158f, 0f, -3f), 2.4f);
            Gate(new Vector3(-3.8f, 1.2f, 0f), Quaternion.Euler(52f, 270f, 0f), 2.3f);
            // what is left of the load
            s.Mat(DetailMat.Concrete);
            for (int k = 0; k < 4; k++)
                DetailKit.ChippedBox(s, new Vector3(r.Range(-3.2f, 0.7f), 1.34f + (k > 2 ? 0.25f : 0f), r.Range(-0.8f, 0.8f)), new Vector3(r.Range(0.4f, 0.9f), r.Range(0.18f, 0.3f), r.Range(0.3f, 0.6f)), Quaternion.Euler(r.Range(-10f, 10f), r.Range(0f, 180f), r.Range(-10f, 10f)), 0.06f, seed + k, DetailKit.Faces.Bottom, 0.25f);
            s.Mat(DetailMat.Rust);
            for (int k = 0; k < 4; k++) DetailKit.Rod(s, new Vector3(-3.6f + k * 0.2f, 1.26f + k * 0.012f, 0.3f - k * 0.15f), new Vector3(-4.7f, 0.2f + k * 0.1f, 0.6f - k * 0.3f), 0.012f, false, 5);
            s.End();
        }
    }
}
