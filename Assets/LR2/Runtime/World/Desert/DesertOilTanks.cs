using System;
using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>The tank farm and the bund wall round it; one tank is torn open and burns.</summary>
    internal static partial class OilPlant
    {
        private static void Tanks(OilSite s)
        {
            Vector3 t0 = OilSite.On(33f, 15f), t1 = OilSite.On(33.2f, 22.4f), t2 = OilSite.On(40f, 18.6f);
            Tank(s, "tank0", t0, 2.6f, 5.8f, true, 200f);
            Tank(s, "tank1", t1, 2.6f, 6.4f, false, 185f);
            Tank(s, "tank2", t2, 2.7f, 7.0f, false, 250f);
            var fire = DesertContext.Child(s.Home, "TankFire").gameObject;
            fire.AddComponent<DesertTankFire>().at = t0 + Up * 2.2f;
            s.Stain(t0 + V(-2.6f, 0f, -1.4f), 6f, 40f);
            s.Stain(t1 + V(-3.0f, 0f, 1.0f), 4.5f, 130f);
            s.Stain(t2 + V(-2.2f, 0f, -2.6f), 5f, 10f);
            s.Stain(OilSite.On(30.4f, 19f), 3.5f, 75f);

            // the bund: a low cast wall round the farm, with ways in on every side and lengths knocked out
            Bund(s, V(28.6f, 0f, 10.6f), V(28.6f, 0f, 15.2f), 1);
            Bund(s, V(28.6f, 0f, 17.2f), V(28.6f, 0f, 23.8f), 2);
            Bund(s, V(29.2f, 0f, 11.7f), V(32.6f, 0f, 11.7f), 3);
            Bund(s, V(34.8f, 0f, 11.7f), V(41.5f, 0f, 11.7f), 4);
            Bund(s, V(43.6f, 0f, 12.4f), V(43.6f, 0f, 20.4f), 5);
        }

        private static void Bund(OilSite s, Vector3 a, Vector3 b, int seed)
        {
            a = OilSite.On(a.x, a.z); b = OilSite.On(b.x, b.z);
            Vector3 d = (b - a).normalized;
            float len = (b - a).magnitude;
            var q = Quaternion.LookRotation(d);
            var rng = s.C.Rng("oil bund " + seed);
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 1.15f));
            float each = len / n;
            var heights = new float[n];
            for (int i = 0; i < n; i++)
            {
                heights[i] = OilSite.R(rng, 0.98f, 1.12f);
                if (i > 0 && i < n - 1 && rng.Next(6) == 0) heights[i] = OilSite.R(rng, 0.5f, 0.72f);
                Vector3 mid = a + d * (each * (i + 0.5f));
                s.Block("Bund", mid + Up * (heights[i] * 0.5f - 0.05f), V(0.4f, heights[i] + 0.1f, each), q, SurfaceType.Concrete);
            }
            s.Draw("bund" + seed, (p, r) =>
            {
                for (int i = 0; i < n; i++)
                {
                    Vector3 mid = a + d * (each * (i + 0.5f));
                    float h = heights[i];
                    p.At(mid, q);
                    p.Use(Oil.Concrete);
                    p.Box(V(0f, h * 0.5f - 0.1f, 0f), V(0.4f, h + 0.2f, each - 0.035f), Quaternion.Euler(0f, OilSite.R(r, -1f, 1f), 0f), 0.05f);
                    p.Box(0f, 0.1f, 0f, 0.56f, 0.36f, each - 0.05f, 0.08f);
                    if (h < 0.85f)
                    {
                        p.Use(Oil.Rust, true);
                        for (int k = 0; k < 3; k++)
                        {
                            float z = OilSite.R(r, -0.4f, 0.4f);
                            p.Tube(0.012f, 0.05f, 4, V(0f, h - 0.1f, z), V(0.02f, h + 0.12f, z + 0.03f), V(OilSite.R(r, -0.2f, 0.2f), h + 0.22f, z + 0.1f));
                        }
                        p.Use(Oil.Concrete, true);
                        for (int k = 0; k < 7; k++)
                            p.Box(V(OilSite.R(r, 0.25f, 0.7f) * (r.Next(2) == 0 ? -1f : 1f), 0.03f, OilSite.R(r, -0.6f, 0.6f)), V(OilSite.R(r, 0.08f, 0.24f), 0.1f, OilSite.R(r, 0.08f, 0.2f)),
                                Quaternion.Euler(r.Next(40) - 20, r.Next(360), r.Next(40) - 20), 0.02f);
                    }
                }
            });
            s.Drift(a, b, Vector3.Cross(d, Up), 0.7f, 0.16f, 40 + seed);
        }

        private static void Tank(OilSite s, string name, Vector3 at, float r, float h, bool torn, float ladderDeg)
        {
            s.Round(name, at, r, torn ? 2.5f : h);
            s.Draw(name, (p, rng) =>
            {
                const int N = 36;
                p.At(at);
                p.Use(Oil.Concrete);
                p.Lathe(Vector3.zero, Up, 36, new Vector2(r + 0.3f, -0.1f), new Vector2(r + 0.3f, 0.2f), new Vector2(r + 0.18f, 0.3f), new Vector2(r - 0.1f, 0.3f));
                float top = torn ? 2.3f : h;
                p.Use(Oil.Cream);
                var rings = new List<Vector3[]>();
                int courses = Mathf.CeilToInt(top / 0.72f);
                for (int i = 0; i <= courses; i++) rings.Add(Ring(Mathf.Lerp(0.2f, top, i / (float)courses), r, N, i > 0 && i < courses ? 0.09f : 0f, rng));
                p.Loft(rings, false, false);
                // welded courses
                p.Use(Oil.Rust);
                for (float y = 1.45f; y <= top + 0.01f; y += 1.45f) Hoop(p, y, r + 0.02f, 0.035f, 36);
                p.Use(Oil.Steel);
                Hoop(p, 0.34f, r + 0.04f, 0.06f, 36);

                if (!torn)
                {
                    p.Use(Oil.Rust);
                    Hoop(p, h, r + 0.05f, 0.075f, 36);
                    p.Use(Oil.Cream);
                    var roof = new List<Vector3[]> { Ring(h, r + 0.06f, N, 0f, rng), Ring(h + 0.22f, r * 0.62f, N, 0.05f, rng), Ring(h + 0.4f, r * 0.2f, N, 0f, rng) };
                    p.Loft(roof, false, true);
                    p.Use(Oil.Dark);
                    p.Disc(V(0f, h + 0.38f, 0f), Up, 0.2f, 0.3f, 14);
                    p.Disc(V(0f, h + 0.68f, 0f), Up, 0.32f, 0.09f, 14);
                    p.Disc(V(r * 0.5f, h + 0.22f, -r * 0.3f), Up, 0.3f, 0.14f, 14);
                    p.Use(Oil.Yellow);
                    Hoop(p, h + 1.0f, r - 0.02f, 0.028f, 30);
                    Hoop(p, h + 0.55f, r - 0.02f, 0.018f, 30);
                    for (int k = 0; k < 14; k++)
                    {
                        float a = k * Mathf.PI * 2f / 14f;
                        p.Rod(V(Mathf.Cos(a) * (r - 0.02f), h, Mathf.Sin(a) * (r - 0.02f)), V(Mathf.Cos(a) * (r - 0.02f), h + 1.02f, Mathf.Sin(a) * (r - 0.02f)), 0.028f, 5);
                    }
                    Ladder(p, ladderDeg, r, h + 1.1f, rng);
                }
                else Ripped(p, rng, r, top, h);

                // rust running down from the seams and the rim
                p.Use(Oil.Rust, true);
                for (int i = 0; i < 70; i++)
                {
                    float a = OilSite.R(rng, 0f, 6.283f), y1 = torn ? top : (i % 3 == 0 ? h : i % 3 == 1 ? 2.9f : 4.35f);
                    float len = OilSite.R(rng, 0.15f, 0.9f) * (i % 11 == 0 ? 2f : 1f), w = OilSite.R(rng, 0.006f, 0.032f);
                    y1 = Mathf.Min(y1, top);
                    // a run wanders a little and thins out
                    float a2 = a + OilSite.R(rng, -0.012f, 0.012f);
                    var n = V(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var n2 = V(Mathf.Cos(a2), 0f, Mathf.Sin(a2));
                    var side = Vector3.Cross(n, Up) * w;
                    var head = n * (r + 0.011f) + Up * y1;
                    var mid = n2 * (r + 0.011f) + Up * Mathf.Max(0.25f, y1 - len * 0.45f);
                    var foot = n * (r + 0.011f) + Up * Mathf.Max(0.25f, y1 - len);
                    p.Quad(head - side, head + side, mid + side * 0.55f, mid - side * 0.55f, n);
                    p.Quad(mid - side * 0.55f, mid + side * 0.55f, foot + side * 0.12f, foot - side * 0.12f, n);
                }
                // war on the shell: soot licked up from the fire beside it, riveted patches, a dent's dark hollow, shot and shrapnel holes
                void OnShell(float a, float y, float wide, float high, float lift)
                {
                    var n = V(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var side = Vector3.Cross(Up, n).normalized * (wide * 0.5f);
                    var c = n * (r * Mathf.Cos(Mathf.Min(0.5f, wide * 0.5f / r)) + lift) + Up * y;
                    var up = Up * (high * 0.5f);
                    p.Quad(c - side - up * OilSite.R(rng, 0.6f, 1f), c + side - up, c + side * OilSite.R(rng, 0.4f, 0.9f) + up, c - side * OilSite.R(rng, 0.4f, 0.9f) + up * OilSite.R(rng, 0.7f, 1.2f), n);
                }
                float ceil = torn ? top : h;
                p.Use(Oil.Soot, true);
                for (int i = 0; i < 9; i++)
                    OnShell(OilSite.R(rng, 0f, 6.28f), OilSite.R(rng, 0.4f, 0.9f), OilSite.R(rng, 0.25f, 0.6f), OilSite.R(rng, 0.3f, 1.1f), 0.075f + i * 0.001f);
                for (int i = 0; i < 46; i++)
                {
                    float s = OilSite.R(rng, 0.04f, i % 9 == 0 ? 0.3f : 0.11f);
                    OnShell(OilSite.R(rng, 0f, 6.28f), OilSite.R(rng, 0.5f, ceil - 0.3f), s, s * OilSite.R(rng, 0.6f, 1.4f), 0.095f);
                }
                p.Use(Oil.Rust);
                for (int i = 0; i < 6; i++)
                {
                    float a = OilSite.R(rng, 0f, 6.28f), y = OilSite.R(rng, 0.9f, ceil - 0.6f);
                    OnShell(a, y, OilSite.R(rng, 0.8f, 1.5f), OilSite.R(rng, 0.6f, 1.3f), 0.115f);
                }
                p.Use(Oil.Dark, true);
                for (int i = 0; i < 3; i++) OnShell(2.6f + i * 0.09f, 1.9f - i * 0.12f, 0.75f - i * 0.2f, 0.9f - i * 0.25f, 0.086f + i * 0.004f);
                // inlet and drain with valves
                for (int k = 0; k < 2; k++)
                {
                    float a = (ladderDeg + 55f + k * 40f) * Mathf.Deg2Rad;
                    var n = V(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    p.Use(Oil.Steel);
                    p.Tube(0.11f, 0.22f, 10, n * (r - 0.1f) + Up * 0.75f, n * (r + 0.55f) + Up * 0.75f, n * (r + 0.55f) + Up * -0.1f);
                    Flange(p, n * (r + 0.05f) + Up * 0.75f, n, 0.11f);
                    Flange(p, n * (r + 0.34f) + Up * 0.75f, n, 0.11f);
                    p.Use(Oil.Red);
                    p.Disc(n * (r + 0.24f) + Up * 0.75f, n, 0.17f, 0.18f, 12);
                    p.Rod(n * (r + 0.33f) + Up * 0.75f, n * (r + 0.33f) + Up * 1.15f, 0.02f, 6);
                    OilWells.Wheel(p, n * (r + 0.33f) + Up * 1.16f, Up, 0.17f);
                }
            });
        }

        private static void Hoop(OilPen p, float y, float r, float thick, int n)
        {
            var path = new Vector3[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                path[i] = V(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
            }
            p.Tube(thick, 0f, 6, path);
        }

        public static void Flange(OilPen p, Vector3 at, Vector3 axis, float pipe)
        {
            axis.Normalize();
            p.Disc(at - axis * 0.035f, axis, pipe + 0.07f, 0.03f, 12);
            p.Disc(at + axis * 0.005f, axis, pipe + 0.07f, 0.03f, 12);
        }

        private static void Ladder(OilPen p, float deg, float r, float high, System.Random rng)
        {
            float a = deg * Mathf.Deg2Rad;
            var n = V(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var side = Vector3.Cross(n, Up) * 0.22f;
            var at = n * (r + 0.16f);
            p.Use(Oil.Yellow);
            p.Rod(at - side + Up * 0.25f, at - side + Up * high, 0.025f, 6);
            p.Rod(at + side + Up * 0.25f, at + side + Up * high, 0.025f, 6);
            p.Use(Oil.Yellow, true);
            for (float y = 0.55f; y < high; y += 0.3f) p.Rod(at - side + Up * y, at + side + Up * y, 0.013f, 5, false);
            for (float y = 2.4f; y < high; y += 0.9f)
                p.Tube(0.018f, 0.2f, 5, at - side + Up * y, at - side * 1.7f + n * 0.5f + Up * y, at + n * 0.72f + Up * y, at + side * 1.7f + n * 0.5f + Up * y, at + side + Up * y);
            for (int k = -1; k <= 1; k++) p.Rod(at + side * k * 1.5f + n * (k == 0 ? 0.72f : 0.55f) + Up * 2.4f, at + side * k * 1.5f + n * (k == 0 ? 0.72f : 0.55f) + Up * (high - 0.4f), 0.012f, 4);
        }

        // the tank that was hit: the shell stands to a ragged height, plates are folded out, the roof lies beside it
        private static void Ripped(OilPen p, System.Random rng, float r, float low, float h)
        {
            const int N = 72;
            var jag = new float[N];
            float drift = 1f;
            for (int k = 0; k < N; k++)
            {
                drift = Mathf.Clamp(drift + OilSite.R(rng, -0.32f, 0.32f), 0.2f, 2.3f);
                float open = Mathf.SmoothStep(0.1f, 1f, (Mathf.Abs(Mathf.DeltaAngle(k * 5f, 215f)) - 30f) / 45f);   // torn widest towards the field
                float tooth = rng.Next(7) == 0 ? OilSite.R(rng, 0.2f, 0.55f) : rng.Next(8) == 0 ? -0.35f : 0f;
                jag[k] = low + Mathf.Max(0.02f, drift * open + tooth * open + OilSite.R(rng, -0.08f, 0.08f));
            }
            var outer = new List<Vector3[]> { Ring(low, r, N, 0f, rng) };
            for (int c = 1; c <= 4; c++)
            {
                var ring = new Vector3[N];
                for (int k = 0; k < N; k++)
                {
                    float a = k * Mathf.PI * 2f / N, y = Mathf.Lerp(low, jag[k], c / 4f), over = Mathf.Max(0f, y - low);
                    float rr = r + over * over * (0.03f + 0.07f * Mathf.Sin(k * 0.55f) + 0.02f * Mathf.Sin(k * 1.9f));
                    ring[k] = V(Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr);
                }
                outer.Add(ring);
            }
            p.Use(Oil.Soot);
            p.Loft(outer, false, false);
            var inner = new List<Vector3[]> { Ring(0.3f, r - 0.05f, N, 0f, rng) };
            foreach (var ring in outer)
            {
                var copy = new Vector3[N];
                for (int k = 0; k < N; k++) copy[k] = V(ring[k].x * (1f - 0.05f / r), ring[k].y, ring[k].z * (1f - 0.05f / r));
                inner.Add(copy);
            }
            p.Loft(inner, false, false, true);
            // the floor inside and what fell in
            p.Disc(V(0f, 0.26f, 0f), Up, r - 0.05f, 0.08f, 36);
            for (int i = 0; i < 26; i++)
                p.Box(V(OilSite.R(rng, -1.7f, 1.7f), OilSite.R(rng, 0.35f, 0.7f), OilSite.R(rng, -1.7f, 1.7f)), V(OilSite.R(rng, 0.1f, 1.2f), OilSite.R(rng, 0.03f, 0.12f), OilSite.R(rng, 0.1f, 0.6f)),
                    Quaternion.Euler(rng.Next(70) - 35, rng.Next(360), rng.Next(70) - 35));
            // folded plates
            p.Use(Oil.Rust);
            for (int i = 0; i < 6; i++)
            {
                float deg = 150f + i * 27f + OilSite.R(rng, -8f, 8f), a = deg * Mathf.Deg2Rad;
                var n = V(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var q = Quaternion.LookRotation(n);
                p.Torn(n * (r + 0.02f) + Up * (low - 0.25f), OilSite.R(rng, 0.45f, 0.95f), OilSite.R(rng, 0.8f, 2.0f), q, OilSite.R(rng, 0.25f, 0.7f), OilSite.R(rng, 45f, 130f), rng.Next(9999));
            }
            // the roof, thrown down and leaning against the shell's far side
            p.Use(Oil.Soot);
            var lean = Quaternion.Euler(0f, 25f, 0f) * Quaternion.Euler(0f, 0f, -38f);
            var c0 = V(r + 1.15f, 1.0f, -0.6f);
            var cone = new List<Vector3[]>();
            float[] ys = { 0f, 0.2f, 0.34f }, rs = { r * 0.72f, r * 0.45f, 0.3f };
            for (int i = 0; i < 3; i++)
            {
                var ring = Ring(ys[i], rs[i], N, 0.12f, rng);
                for (int k = 0; k < N; k++) ring[k] = c0 + lean * ring[k];
                cone.Add(ring);
            }
            p.Loft(cone, false, true);
            // its plate seams, the rim angle and the hatch, so it reads as a roof
            p.Use(Oil.Rust);
            for (int k = 0; k < 12; k++)
            {
                float a = k * Mathf.PI / 6f;
                Vector3 At(int i) => c0 + lean * V(Mathf.Cos(a) * (rs[i] + 0.012f), ys[i] + 0.012f, Mathf.Sin(a) * (rs[i] + 0.012f));
                p.Tube(0.022f, 0f, 5, At(0), At(1), At(2));
            }
            for (int i = 0; i < 2; i++)
            {
                var rim = new Vector3[37];
                for (int k = 0; k <= 36; k++) rim[k] = c0 + lean * V(Mathf.Cos(k * 0.1745f) * rs[i], ys[i], Mathf.Sin(k * 0.1745f) * rs[i]);
                p.Tube(i == 0 ? 0.06f : 0.025f, 0f, 6, rim);
            }
            p.Disc(c0 + lean * V(-0.9f, 0.2f, 0.3f), lean * Up, 0.3f, 0.12f, 14);
        }
    }
}
