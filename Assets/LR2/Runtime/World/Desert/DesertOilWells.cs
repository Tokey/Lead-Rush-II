using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;
using P = LR2.World.Desert.DesertOilPump;

namespace LR2.World.Desert
{
    /// <summary>Three pump jacks inside pipe fences and the workover rig one walks under.</summary>
    internal static class OilWells
    {
        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        private static readonly Quaternion Side = Quaternion.Euler(0f, -90f, 0f);   // an outline's x runs along z

        public static void Build(OilSite s)
        {
            var motion = DesertContext.Child(s.Home, "Motion");
            Jack(s, motion, 0, 16f, -3f, 0f);
            Jack(s, motion, 1, 41f, -23f, 180f);
            Jack(s, motion, 2, 14.5f, 16.5f, 180f);
            Rig(s, OilSite.On(33f, -27f));
        }

        private static void Jack(OilSite s, Transform motion, int i, float x, float z, float yaw)
        {
            Vector3 at = OilSite.On(x, z);
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 W(float a, float b, float c) => at + q * V(a, b, c);
            s.Draw("jack" + i, (p, r) => { p.At(at, yaw); Frame(p); Head(p); Fence(p, r, i); });

            s.Block("PumpPad", W(0f, 0.08f, -1.3f), V(2.3f, 0.24f, 5.4f), q, SurfaceType.Concrete);
            s.Block("PumpDrive", W(0f, 1.0f, -3.05f), V(1.0f, 1.7f, 1.3f), q);
            s.Block("PumpCranks", W(0f, 1.15f, -2.25f), V(1.45f, 1.5f, 1.1f), q);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                s.Beam("PumpLeg", W(sx * 0.75f, 0.3f, 0.8f), W(sx * 0.14f, 3.7f, 0.07f), 0.18f);
                s.Beam("PumpLeg", W(sx * 0.55f, 0.3f, -0.95f), W(sx * 0.14f, 3.7f, -0.07f), 0.18f);
            }
            s.Block("Wellhead", W(0f, 0.55f, P.HeadR), V(0.62f, 1.1f, 0.62f), q);
            // fence rails: they stop a walker, rounds pass between them
            foreach (var (a, b) in Rails())
                foreach (float h in new[] { 0.62f, 1.16f })
                    s.Block("Rail", at + q * ((a + b) * 0.5f) + Vector3.up * h, V(0.08f, 0.09f, (b - a).magnitude), q * Quaternion.LookRotation(b - a));
            s.Stain(W(0.2f, 0f, P.HeadR - 0.2f), 3.2f, i * 70f);

            var root = DesertContext.Child(s.Home, "Jack" + i);
            root.SetPositionAndRotation(at, q);
            var beam = DesertContext.Child(motion, "PumpBeam_" + i);
            beam.SetPositionAndRotation(W(0f, P.PivotY, P.PivotZ), q);
            var pen = new OilPen();
            WalkingBeam(pen);
            OilEmit.Thing(beam, "Beam", pen, OilMats.Moving(s.C, Oil.Yellow));
            DesertOilField.PumpBeams.Add(beam);

            var jack = new P.Jack { root = root };
            jack.crank = DesertContext.Child(root, "Crank");
            jack.crank.localPosition = V(0f, P.AxleY, P.AxleZ);
            pen = new OilPen();
            Cranks(pen);
            OilEmit.Thing(jack.crank, "Cranks", pen, OilMats.Moving(s.C, Oil.Rust));
            var arms = DesertContext.Child(root, "Pitmans");
            pen = new OilPen();
            pen.Use(Oil.Dark);
            for (int sx = -1; sx <= 1; sx += 2) pen.Rod(V(sx * 0.66f, 0f, 0f), V(sx * 0.66f, 1f, 0f), 0.06f, 8);
            OilEmit.Thing(arms, "Arms", pen, OilMats.Moving(s.C, Oil.Dark));
            jack.armL = arms;
            jack.bridle = DesertContext.Child(root, "Bridle");
            pen = new OilPen();
            Bridle(pen);
            OilEmit.Thing(jack.bridle, "Bridle", pen, OilMats.Moving(s.C, Oil.Steel), false);
            P.Pose(jack, i * 2.1f);
            s.Jacks.Add(jack);
        }

        private static void Frame(OilPen p)
        {
            p.Use(Oil.Concrete);
            p.Box(0f, 0.06f, -1.3f, 2.3f, 0.3f, 5.4f, 0.04f);
            p.Box(0f, 0.08f, P.HeadR, 1.2f, 0.22f, 1.2f, 0.04f);
            // skid of two I-beams
            p.Use(Oil.Rust);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                p.Box(sx * 0.75f, 0.35f, -1.3f, 0.05f, 0.24f, 5.2f, 0.005f);
                p.Box(sx * 0.75f, 0.23f, -1.3f, 0.2f, 0.03f, 5.2f, 0.005f);
                p.Box(sx * 0.75f, 0.47f, -1.3f, 0.2f, 0.03f, 5.2f, 0.005f);
            }
            foreach (float z in new[] { -3.7f, -2.6f, -0.95f, 0.8f, 1.25f }) p.Box(0f, 0.34f, z, 1.5f, 0.18f, 0.16f);
            // Samson post
            p.Use(Oil.Yellow);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                p.Rod(V(sx * 0.75f, 0.45f, 0.8f), V(sx * 0.14f, 3.7f, 0.07f), 0.095f, 4);
                p.Rod(V(sx * 0.55f, 0.45f, -0.95f), V(sx * 0.14f, 3.7f, -0.07f), 0.095f, 4);
                p.Rod(V(sx * 0.6f, 1.25f, 0.65f), V(sx * 0.46f, 1.25f, -0.74f), 0.04f, 4);
                p.Rod(V(sx * 0.41f, 2.3f, 0.43f), V(sx * 0.31f, 2.3f, -0.47f), 0.035f, 4);
                p.Rod(V(sx * 0.6f, 1.25f, 0.65f), V(sx * 0.31f, 2.3f, -0.47f), 0.028f, 4);
                p.Box(sx * 0.75f, 0.5f, 0.8f, 0.3f, 0.04f, 0.3f);
                p.Box(sx * 0.55f, 0.5f, -0.95f, 0.3f, 0.04f, 0.3f);
            }
            p.Rod(V(-0.45f, 2.05f, 0.5f), V(0.45f, 2.05f, 0.5f), 0.035f, 4);
            p.Box(0f, 3.72f, 0f, 0.5f, 0.1f, 0.42f, 0.02f);
            p.Use(Oil.Dark);
            p.Disc(V(-0.3f, 3.82f, 0f), Vector3.right, 0.11f, 0.6f, 12);
            // ladder up the back legs
            p.Use(Oil.Rust, true);
            p.Rod(V(-0.17f, 0.5f, -1.18f), V(-0.14f, 3.6f, -0.32f), 0.018f, 6);
            p.Rod(V(0.17f, 0.5f, -1.18f), V(0.14f, 3.6f, -0.32f), 0.018f, 6);
            for (int k = 1; k < 11; k++)
            {
                float f = k / 11f, y = Mathf.Lerp(0.5f, 3.6f, f), z = Mathf.Lerp(-1.18f, -0.32f, f);
                p.Rod(V(-0.16f, y, z), V(0.16f, y, z), 0.012f, 4);
            }
            // gear box on its pedestal, motor, belt guard, brake
            p.Use(Oil.Dark);
            p.Box(0f, 0.66f, P.AxleZ, 0.66f, 0.42f, 0.92f, 0.04f);
            p.Box(0f, P.AxleY, P.AxleZ, 0.78f, 0.82f, 1.0f, 0.2f);
            p.Disc(V(-0.5f, P.AxleY, P.AxleZ), Vector3.right, 0.22f, 1.0f, 16);
            p.Disc(V(0f, P.AxleY + 0.38f, P.AxleZ + 0.15f), Vector3.up, 0.07f, 0.14f, 10);
            p.Use(Oil.Steel);
            p.Box(0f, 0.6f, -3.45f, 0.55f, 0.22f, 0.6f, 0.02f);
            p.Disc(V(-0.34f, 0.95f, -3.45f), Vector3.right, 0.27f, 0.68f, 16);
            p.Use(Oil.Steel, true);
            for (int k = 0; k < 7; k++) p.Disc(V(-0.26f + k * 0.085f, 0.95f, -3.45f), Vector3.right, 0.3f, 0.018f, 16);
            p.Box(-0.38f, 1.25f, -3.45f, 0.14f, 0.14f, 0.2f);
            p.Use(Oil.Yellow);
            p.Slab(V(0.46f, 0f, 0f), Side, 0.06f, new Vector2(-3.75f, 0.85f), new Vector2(-3.55f, 0.66f), new Vector2(-2.6f, 0.92f), new Vector2(-2.45f, 1.3f), new Vector2(-2.75f, 1.55f), new Vector2(-3.65f, 1.22f));
            p.Use(Oil.Red, true);
            p.Rod(V(0.42f, 1.55f, -2.9f), V(0.42f, 2.1f, -3.2f), 0.02f, 6);
            p.Box(0.42f, 2.12f, -3.21f, 0.06f, 0.14f, 0.06f);
        }

        private static void Head(OilPen p)
        {
            float z = P.HeadR;
            p.Use(Oil.Rust);
            p.Disc(V(0f, 0.18f, z), Vector3.up, 0.3f, 0.08f, 16);
            p.Lathe(V(0f, 0.2f, z), Vector3.up, 14, new Vector2(0.17f, 0f), new Vector2(0.17f, 0.34f), new Vector2(0.23f, 0.35f), new Vector2(0.23f, 0.43f), new Vector2(0.12f, 0.45f), new Vector2(0.12f, 0.68f), new Vector2(0.18f, 0.7f), new Vector2(0.18f, 0.77f), new Vector2(0.07f, 0.8f), new Vector2(0.07f, 0.96f), new Vector2(0f, 0.97f));
            p.Tube(0.06f, 0.14f, 8, V(0f, 0.74f, z), V(0.55f, 0.74f, z), V(0.55f, 0.18f, z), V(2.1f, 0.14f, z));
            p.Tube(0.05f, 0.1f, 8, V(0f, 0.55f, z), V(-0.42f, 0.55f, z));
            p.Use(Oil.Red);
            foreach (var at in new[] { V(0.33f, 0.74f, z), V(-0.42f, 0.55f, z) })
            {
                p.Disc(at - V(0.06f, 0f, 0f), Vector3.right, 0.11f, 0.12f, 10);
                p.Rod(at, at + V(0f, 0.22f, 0f), 0.02f, 6);
                Wheel(p, at + V(0f, 0.23f, 0f), Vector3.up, 0.13f);
            }
            p.Use(Oil.Steel, true);
            p.Rod(V(0f, 0.8f, z), V(0.09f, 1.05f, z + 0.12f), 0.012f, 6);
            p.Disc(V(0.09f, 1.05f, z + 0.12f), Vector3.forward, 0.055f, 0.04f, 12);
        }

        /// <summary>A hand wheel: rim and three spokes round <paramref name="axis"/>.</summary>
        public static void Wheel(OilPen p, Vector3 at, Vector3 axis, float r)
        {
            var q = Quaternion.FromToRotation(Vector3.up, axis);
            var rim = new Vector3[13];
            for (int i = 0; i <= 12; i++) rim[i] = at + q * V(Mathf.Cos(i * Mathf.PI / 6f) * r, 0f, Mathf.Sin(i * Mathf.PI / 6f) * r);
            p.Tube(r * 0.11f, 0f, 6, rim);
            for (int i = 0; i < 3; i++) p.Rod(at, rim[i * 4], r * 0.07f, 4, false);
        }

        private static void Fence(OilPen p, System.Random r, int i)
        {
            foreach (var (a, b) in Rails())
            {
                p.Use(i == 1 ? Oil.Rust : Oil.Yellow);
                foreach (float h in new[] { 0.62f, 1.16f }) p.Rod(a + V(0f, h, 0f), b + V(0f, h + OilSite.R(r, -0.02f, 0.02f), 0f), 0.032f, 6);
                int n = Mathf.CeilToInt((b - a).magnitude / 1.6f);
                for (int k = 0; k <= n; k++)
                {
                    Vector3 f = Vector3.Lerp(a, b, k / (float)n);
                    p.Rod(f + V(0f, -0.15f, 0f), f + V(OilSite.R(r, -0.03f, 0.03f), 1.24f, 0f), 0.042f, 6);
                }
            }
            // a warning plate, shot through
            p.Use(Oil.Red, true);
            p.Box(2.3f, 0.9f, 1.8f, 0.02f, 0.32f, 0.46f, 0.004f);
            p.Use(Oil.Cream, true);
            p.Box(2.315f, 0.9f, 1.8f, 0.012f, 0.06f, 0.36f, 0.002f);
        }

        // two ways in: one on each long side
        private static IEnumerable<(Vector3, Vector3)> Rails()
        {
            const float x = 2.3f, z0 = -4.6f, z1 = 3.9f;
            yield return (V(-x, 0f, z0), V(x, 0f, z0));
            yield return (V(-x, 0f, z1), V(x, 0f, z1));
            yield return (V(x, 0f, z0), V(x, 0f, -1.4f));
            yield return (V(x, 0f, 0.5f), V(x, 0f, z1));
            yield return (V(-x, 0f, z0), V(-x, 0f, -3.4f));
            yield return (V(-x, 0f, -1.6f), V(-x, 0f, z1));
        }

        /// <summary>The beam about its pivot, nose along +z, with the horse's head and the equaliser.</summary>
        private static void WalkingBeam(OilPen p)
        {
            p.Use(Oil.Yellow);
            p.Box(0f, 0f, -0.1f, 0.07f, 0.44f, 4.6f, 0.005f);
            p.Box(0f, 0.23f, -0.1f, 0.3f, 0.045f, 4.6f, 0.008f);
            p.Box(0f, -0.23f, -0.1f, 0.3f, 0.045f, 4.6f, 0.008f);
            foreach (float z in new[] { -2.3f, -1.2f, 0f, 1.1f, 2.1f }) p.Box(0f, 0f, z, 0.26f, 0.42f, 0.04f, 0.004f);
            p.Box(0f, -0.3f, 0f, 0.34f, 0.12f, 0.4f);
            var head = new List<Vector2>();
            for (int i = 0; i <= 10; i++)
            {
                float a = Mathf.Lerp(-27f, 15f, i / 10f) * Mathf.Deg2Rad, rad = P.HeadR - 0.07f;
                head.Add(new Vector2(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad));
            }
            head.Add(new Vector2(2.15f, 0.42f)); head.Add(new Vector2(2.05f, -0.28f)); head.Add(new Vector2(2.3f, -0.8f));
            p.Slab(Vector3.zero, Side, 0.46f, head.ToArray());
            p.Use(Oil.Dark);
            p.Box(0f, P.RearY, P.RearZ, 1.45f, 0.17f, 0.2f, 0.03f);
            p.Disc(V(-0.76f, P.RearY, P.RearZ), Vector3.right, 0.09f, 1.52f, 10);
            p.Box(0f, -0.12f, P.RearZ, 0.24f, 0.2f, 0.26f);
        }

        private static void Cranks(OilPen p)
        {
            p.Use(Oil.Rust);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                float x = sx * 0.56f;
                p.Box(x, 0f, 0.26f, 0.09f, 0.24f, 0.72f, 0.03f);
                var w = new List<Vector2> { new Vector2(0.1f, -0.13f) };
                for (int i = 0; i <= 8; i++)
                {
                    float a = Mathf.Lerp(-40f, 40f, i / 8f) * Mathf.Deg2Rad;
                    w.Add(new Vector2(Mathf.Cos(a) * 0.95f, Mathf.Sin(a) * 0.95f));
                }
                w.Add(new Vector2(0.1f, 0.13f));
                p.Slab(V(x + sx * 0.08f, 0f, 0f), Side, 0.15f, w.ToArray());
                p.Disc(V(x - 0.08f, 0f, P.CrankR), Vector3.right, 0.07f, 0.16f, 10);
                p.Disc(V(x - 0.1f, 0f, 0f), Vector3.right, 0.13f, 0.2f, 12);
            }
        }

        private static void Bridle(OilPen p)
        {
            p.Use(Oil.Dark);
            p.Box(0f, 0f, 0f, 0.52f, 0.075f, 0.12f);
            p.Rod(V(-0.19f, 0f, 0f), V(-0.19f, 2.25f, -0.02f), 0.013f, 6);
            p.Rod(V(0.19f, 0f, 0f), V(0.19f, 2.25f, -0.02f), 0.013f, 6);
            p.Rod(V(0f, 0.16f, 0f), V(0f, -1.5f, 0f), 0.028f, 8);
            p.Disc(V(0f, 0.03f, 0f), Vector3.up, 0.065f, 0.09f, 10);
        }

        private static void Rig(OilSite s, Vector3 at)
        {
            const float H = 23f, B = 3f, T = 0.8f;
            float[] levels = { 0f, 3.6f, 6.9f, 10f, 12.9f, 15.6f, 18.1f, 20.5f, H };
            Vector3 Leg(int k, float y)
            {
                float half = Mathf.Lerp(B, T, y / H);
                return V(k == 0 || k == 3 ? -half : half, y, k < 2 ? -half : half);
            }
            for (int k = 0; k < 4; k++)
            {
                s.Beam("RigLeg", at + Leg(k, 0f), at + Leg(k, 7f), 0.26f);
                s.Block("RigFoot", at + Leg(k, 0f) + V(0f, 0.2f, 0f), V(0.8f, 0.5f, 0.8f), SurfaceType.Concrete);
            }
            s.Round("Bop", at, 0.55f, 1.75f);
            s.Block("Drawworks", at + V(0f, 0.75f, -2.0f), V(2.8f, 1.5f, 1.1f));
            s.Stain(at + V(0.6f, 0f, 0.5f), 5.5f, 30f);

            s.Draw("rig", (p, r) =>
            {
                p.At(at);
                for (int k = 0; k < 4; k++)
                {
                    p.Use(Oil.Concrete);
                    p.Box(Leg(k, 0f) + V(0f, 0.18f, 0f), V(0.8f, 0.5f, 0.8f), Quaternion.identity, 0.05f);
                    p.Use(Oil.Rust);
                    p.Rod(Leg(k, 0.3f), Leg(k, H), 0.13f, 8);
                    p.Use(Oil.Steel);
                    for (int l = 1; l < levels.Length - 1; l++) p.Disc(Leg(k, levels[l]) - V(0f, 0.09f, 0f), Vector3.up, 0.17f, 0.18f, 10);
                }
                for (int l = 1; l < levels.Length; l++)
                    for (int k = 0; k < 4; k++)
                    {
                        float y = levels[l], below = levels[l - 1];
                        p.Use(l % 2 == 0 ? Oil.Red : Oil.Rust);
                        p.Rod(Leg(k, y), Leg((k + 1) % 4, y), 0.055f, 6);
                        if (l < 2) continue;   // the bottom stays open to walk through
                        p.Use(Oil.Rust);
                        p.Rod(Leg(k, below), Leg((k + 1) % 4, y), 0.032f, 5);
                        if (!(k == 2 && l == 4)) p.Rod(Leg((k + 1) % 4, below), Leg(k, y), 0.032f, 5);
                        else p.Rod(Leg((k + 1) % 4, below), Leg((k + 1) % 4, below) + V(-0.3f, -1.9f, 0.4f), 0.032f, 5);   // a brace shot loose
                    }
                // crown block with its sheaves
                p.Use(Oil.Yellow);
                p.Box(0f, H + 0.12f, 0f, 2.2f, 0.22f, 2.2f, 0.04f);
                for (int i = 0; i < 4; i++)
                {
                    var q = Quaternion.Euler(0f, i * 90f, 0f);
                    p.Rod(q * V(-1.1f, H + 1.15f, 1.1f), q * V(1.1f, H + 1.15f, 1.1f), 0.03f, 5);
                    p.Rod(q * V(1.1f, H + 0.2f, 1.1f), q * V(1.1f, H + 1.2f, 1.1f), 0.035f, 5);
                }
                p.Use(Oil.Dark);
                for (int i = -1; i <= 1; i++) p.Disc(V(i * 0.3f - 0.06f, H + 0.65f, 0f), Vector3.right, 0.45f, 0.12f, 16);
                // monkey board with rail
                float half = Mathf.Lerp(B, T, 15.6f / H);
                p.Use(Oil.Rust);
                for (int i = 0; i < 9; i++) p.Box(-half + i * half * 0.25f, 15.7f, -half * 0.55f, half * 0.14f, 0.05f, half * 0.9f, 0.005f);
                p.Rod(V(-half, 16.7f, -0.1f), V(half, 16.7f, -0.1f), 0.03f, 5);
                for (int i = 0; i < 4; i++) p.Rod(V(-half + i * half * 0.66f, 15.7f, -0.1f), V(-half + i * half * 0.66f, 16.7f, -0.1f), 0.025f, 5);
                // stands of drill pipe racked against it
                p.Use(Oil.Steel);
                for (int i = 0; i < 9; i++)
                {
                    float x = -1.5f + i * 0.17f + OilSite.R(r, -0.03f, 0.03f);
                    p.Rod(V(x * 1.25f, 0.2f, 1.9f + (i % 2) * 0.2f), V(x * 0.75f, 16.6f, 0.45f + (i % 2) * 0.12f), 0.062f, 7);
                }
                // travelling block and hook on their lines
                p.Use(Oil.Dark);
                p.Rod(V(-0.12f, H + 0.3f, 0f), V(-0.14f, 9.4f, 0f), 0.014f, 4);
                p.Rod(V(0.12f, H + 0.3f, 0f), V(0.14f, 9.4f, 0f), 0.014f, 4);
                p.Use(Oil.Yellow);
                p.Box(0f, 8.8f, 0f, 0.62f, 1.3f, 0.36f, 0.16f);
                p.Use(Oil.Dark);
                p.Tube(0.07f, 0.12f, 8, V(0f, 8.2f, 0f), V(0f, 7.55f, 0f), V(0.28f, 7.45f, 0f), V(0.28f, 7.75f, 0f));
                // the blow out preventer on the well
                p.Use(Oil.Red);
                p.Lathe(Vector3.zero, Vector3.up, 16, new Vector2(0.3f, 0f), new Vector2(0.3f, 0.35f), new Vector2(0.55f, 0.36f), new Vector2(0.55f, 0.52f), new Vector2(0.4f, 0.53f), new Vector2(0.4f, 1.05f), new Vector2(0.55f, 1.06f), new Vector2(0.55f, 1.22f), new Vector2(0.26f, 1.25f), new Vector2(0.26f, 1.6f), new Vector2(0.36f, 1.62f), new Vector2(0.36f, 1.74f), new Vector2(0f, 1.76f));
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    p.Disc(V(sx * 0.35f - 0.22f, 0.8f, 0f), Vector3.right, 0.17f, 0.44f, 12);
                    OilWells.Wheel(p, V(sx * 0.72f, 0.8f, 0f), Vector3.right, 0.16f);
                }
                p.Use(Oil.Steel, true);
                for (int i = 0; i < 12; i++)
                    foreach (float y in new[] { 0.57f, 1.27f }) p.Disc(V(Mathf.Cos(i * 0.524f) * 0.48f, y - 0.06f, Mathf.Sin(i * 0.524f) * 0.48f), Vector3.up, 0.028f, 0.09f, 6);
                p.Use(Oil.Dark);
                p.Tube(0.07f, 0.25f, 8, V(0f, 1.45f, 0f), V(0f, 1.45f, 1.0f), V(0.2f, 0.12f, 1.5f), V(4.2f, 0.1f, 2.2f));
                // draw works: drum with wound rope between two cheeks, engine box, brake levers
                p.Use(Oil.Yellow);
                for (int sx = -1; sx <= 1; sx += 2) p.Box(sx * 0.8f, 0.75f, -2.0f, 0.1f, 1.3f, 1.05f, 0.08f);
                p.Box(0f, 0.14f, -2.0f, 2.9f, 0.14f, 1.2f);
                p.Use(Oil.Dark);
                p.Disc(V(-0.78f, 0.85f, -2.0f), Vector3.right, 0.3f, 1.56f, 16);
                for (int i = 0; i < 18; i++) p.Disc(V(-0.68f + i * 0.076f, 0.85f, -2.0f), Vector3.right, 0.4f, 0.055f, 14);
                p.Box(1.25f, 0.75f, -2.0f, 0.62f, 1.05f, 0.9f, 0.1f);
                p.Use(Oil.Red, true);
                for (int i = 0; i < 3; i++)
                {
                    p.Rod(V(-1.05f - i * 0.12f, 0.2f, -1.6f), V(-1.05f - i * 0.12f, 1.25f, -1.35f), 0.022f, 6);
                    p.Disc(V(-1.05f - i * 0.12f, 1.24f, -1.36f), Vector3.up, 0.04f, 0.1f, 8);
                }
                p.Use(Oil.Dark);
                p.Rod(V(0f, 1.2f, -2.0f), V(0f, H + 0.6f, -0.3f), 0.016f, 4);
                // ladder up one leg
                p.Use(Oil.Yellow, true);
                Vector3 off = V(0f, 0f, 0.34f);
                for (float y = 0.5f; y < H - 0.5f; y += 0.38f)
                    p.Rod(Leg(1, y) + V(0.16f, 0f, 0.12f), Leg(1, y) + V(0.16f, 0f, 0.12f) + off, 0.013f, 4);
                p.Rod(Leg(1, 0.4f) + V(0.16f, 0f, 0.12f), Leg(1, H) + V(0.16f, 0f, 0.12f), 0.018f, 5);
                p.Rod(Leg(1, 0.4f) + V(0.16f, 0f, 0.12f) + off, Leg(1, H) + V(0.16f, 0f, 0.12f) + off, 0.018f, 5);
            });
        }
    }
}
