using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>Corridors, airlocks and what stands inside the three domes.</summary>
    public static class MoonInteriors
    {
        private static System.Random s_r;
        private static float R(float a, float b) => a + (b - a) * (float)s_r.NextDouble();

        public static void Corridor(MoonContext c, Transform home, MoonShape s, string name, Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            var q = Quaternion.LookRotation(d / len);
            Vector3 mid = (a + b) * 0.5f;
            Vector3 L(float x, float y, float z) => mid + q * new Vector3(x, y, z);

            c.Solid(home, name + "_Floor", L(0f, -0.25f, 0f), new Vector3(3.8f, 0.5f, len + 1.4f), q, SurfaceType.Metal, null, false);
            c.Solid(home, name + "_WallL", L(-1.85f, 1.8f, 0f), new Vector3(0.32f, 3.6f, len), q, SurfaceType.Metal, null, false);
            c.Solid(home, name + "_WallR", L(1.85f, 1.8f, 0f), new Vector3(0.32f, 3.6f, len), q, SurfaceType.Metal, null, false);
            c.Solid(home, name + "_Roof", L(0f, 3.6f, 0f), new Vector3(4.0f, 0.34f, len + 0.6f), q, SurfaceType.Metal, null, false);
            s.Bevel(MoonMat.Floor, L(0f, -0.04f, 0f), new Vector3(3.5f, 0.16f, len + 0.8f), q, 0.02f);
            s.Bevel(MoonMat.HullGrey, L(0f, 3.62f, 0f), new Vector3(4.0f, 0.3f, len + 0.2f), q, 0.1f);
            MoonStructures.RoofClip(c, L(0f, 3.78f, 0f), new Vector3(4.0f, 2.4f, len + 0.6f), q);

            int n = Mathf.Max(3, Mathf.RoundToInt(len / 1.15f));
            float step = len / n;
            for (int sg = -1; sg <= 1; sg += 2)
            {
                s.Bevel(MoonMat.HullWhite, L(sg * 1.9f, 1.8f, 0f), new Vector3(0.2f, 3.6f, len), q, 0.05f);
                for (int i = 0; i < n; i++)
                {
                    float z = -len * 0.5f + step * (i + 0.5f);
                    s.Bevel(MoonMat.HullWhite, L(sg * 1.73f, 1.28f, z), new Vector3(0.09f, 1.9f, step - 0.07f), q, 0.03f);
                    s.Bevel(i % 2 == 0 ? MoonMat.HullGrey : MoonMat.HullDark, L(sg * 1.75f, 2.66f, z), new Vector3(0.07f, 0.7f, step - 0.07f), q, 0.025f);
                    if (i == 1) s.Picture(MoonMat.Screen, L(sg * 1.67f, 1.35f, z + sg * 0.26f), L(sg * 1.67f, 1.35f, z - sg * 0.26f),
                        L(sg * 1.67f, 1.68f, z - sg * 0.26f), L(sg * 1.67f, 1.68f, z + sg * 0.26f), new Rect(0f, 0f, 1f, 1f));
                    if (i == n - 2)
                    {
                        s.Bevel(MoonMat.HullDark, L(sg * 1.66f, 1.4f, z), new Vector3(0.14f, 0.6f, 0.46f), q, 0.03f);
                        s.Bevel(MoonMat.LampCyan, L(sg * 1.58f, 1.6f, z), new Vector3(0.02f, 0.04f, 0.14f), q, 0.008f);
                    }
                }
                s.Bevel(MoonMat.Rubber, L(sg * 1.72f, 0.18f, 0f), new Vector3(0.14f, 0.28f, len), q, 0.04f);
                s.Tube(MoonMat.HullDark, L(sg * 1.66f, 2.28f, -len * 0.5f), L(sg * 1.66f, 2.28f, len * 0.5f), 0.03f, 6);
                s.Bevel(MoonMat.LampCool, L(sg * 1.4f, 3.42f, 0f), new Vector3(0.14f, 0.05f, len - 0.6f), q, 0.015f);
            }
            s.Tube(MoonMat.SafetyAmber, L(-0.7f, 3.28f, -len * 0.5f), L(-0.7f, 3.28f, len * 0.5f), 0.1f, 8);
            s.Tube(MoonMat.HullGrey, L(-0.4f, 3.34f, -len * 0.5f), L(-0.4f, 3.34f, len * 0.5f), 0.07f, 8);
            s.Tube(MoonMat.HullWhite, L(0.55f, 3.24f, -len * 0.5f), L(0.55f, 3.24f, len * 0.5f), 0.17f, 10);
            for (int i = 0; i <= n; i += 2)
            {
                float z = -len * 0.5f + step * i;
                s.Bevel(MoonMat.HullDark, L(0f, 3.3f, z), new Vector3(1.9f, 0.3f, 0.07f), q, 0.02f);
                // inner and outer frame of the tube
                for (int sg = -1; sg <= 1; sg += 2) s.Bevel(MoonMat.HullDark, L(sg * 2.05f, 1.75f, z), new Vector3(0.22f, 3.7f, 0.22f), q, 0.06f);
                s.Bevel(MoonMat.HullDark, L(0f, 3.82f, z), new Vector3(4.32f, 0.2f, 0.22f), q, 0.06f);
            }
            // bags on the roof against radiation
            for (int i = 0; i < n + 1; i++)
                for (int k = -2; k <= 2; k++)
                    s.Bevel(MoonMat.Bag, L(k * 0.72f + R0(i, k) * 0.12f, 3.94f - Mathf.Abs(k) * 0.03f, -len * 0.5f + step * i), new Vector3(0.74f, 0.3f, step * 0.9f),
                        q * Quaternion.Euler(R0(k, i) * 7f, R0(i + 3, k) * 9f, k * 3f), 0.13f);
            MoonProps.Sign(s, L(-1.66f, 2.66f, 0f), q * Vector3.right, 1.3f, 3);
        }

        private static float R0(int a, int b) => Mathf.Sin(a * 12.9898f + b * 78.233f);

        /// <summary>An airlock along x: heavy walls, a framed door at both ends with its leaves half drawn back.</summary>
        public static void Airlock(MoonContext c, Transform home, MoonShape s, string name, Vector3 ctr, int number)
        {
            Vector3 L(float x, float y, float z) => ctr + new Vector3(x, y, z);
            var id = Quaternion.identity;
            c.Solid(home, name + "_Floor", L(0f, -0.25f, 0f), new Vector3(5.6f, 0.5f, 4.2f), id, SurfaceType.Metal, null, false);
            c.Solid(home, name + "_WallN", L(0f, 1.75f, 1.9f), new Vector3(5.4f, 3.5f, 0.36f), id, SurfaceType.Metal, null, false);
            c.Solid(home, name + "_WallS", L(0f, 1.75f, -1.9f), new Vector3(5.4f, 3.5f, 0.36f), id, SurfaceType.Metal, null, false);
            c.Solid(home, name + "_Roof", L(0f, 3.5f, 0f), new Vector3(5.6f, 0.36f, 4.2f), id, SurfaceType.Metal, null, false);
            s.Bevel(MoonMat.Floor, L(0f, -0.04f, 0f), new Vector3(5.6f, 0.16f, 3.6f), id, 0.02f);
            s.Bevel(MoonMat.HullGrey, L(0f, 3.52f, 0f), new Vector3(5.5f, 0.34f, 4.2f), id, 0.12f);
            MoonStructures.RoofClip(c, L(0f, 3.69f, 0f), new Vector3(5.6f, 2.4f, 4.2f), id);
            for (int sg = -1; sg <= 1; sg += 2)
            {
                s.Bevel(MoonMat.HullWhite, L(0f, 1.75f, sg * 1.92f), new Vector3(5.4f, 3.5f, 0.34f), id, 0.1f);
                for (int i = 0; i < 4; i++)
                {
                    float x = -1.95f + i * 1.3f;
                    s.Bevel(MoonMat.HullGrey, L(x, 1.3f, sg * 1.72f), new Vector3(1.2f, 1.7f, 0.08f), id, 0.025f);
                    s.Bevel(MoonMat.HullDark, L(x, 1.75f, sg * 2.13f), new Vector3(0.18f, 3.6f, 0.12f), id, 0.04f);
                }
                s.Bevel(MoonMat.LampCool, L(0f, 3.3f, sg * 1.3f), new Vector3(3.6f, 0.05f, 0.12f), id, 0.015f);
                s.Tube(MoonMat.SafetyAmber, L(-2.5f, 2.45f, sg * 1.66f), L(2.5f, 2.45f, sg * 1.66f), 0.07f, 8);

                // the two ends
                float x0 = sg * 2.7f;
                for (int k = -1; k <= 1; k += 2)
                {
                    c.Solid(home, name + "_Jamb", L(x0, 1.6f, k * 1.72f), new Vector3(0.5f, 3.2f, 0.6f), id, SurfaceType.Metal, null, false);
                    s.Bevel(MoonMat.HullDark, L(x0, 1.6f, k * 1.74f), new Vector3(0.5f, 3.2f, 0.6f), id, 0.1f);
                    c.Solid(home, name + "_Leaf", L(x0, 1.4f, k * 1.28f), new Vector3(0.16f, 2.8f, 0.34f), id, SurfaceType.Metal, null, false);
                    s.Bevel(MoonMat.HullWhite, L(x0, 1.4f, k * 1.28f), new Vector3(0.14f, 2.8f, 0.36f), id, 0.04f);
                    s.Bevel(MoonMat.Rubber, L(x0, 1.4f, k * 1.08f), new Vector3(0.17f, 2.8f, 0.07f), id, 0.02f);
                    for (int h = 0; h < 4; h++) s.Bevel(MoonMat.HullDark, L(x0 + sg * 0.28f, 0.45f + h * 0.75f, k * 1.74f), new Vector3(0.12f, 0.14f, 0.34f), id, 0.03f);
                }
                s.Bevel(MoonMat.HullDark, L(x0, 3.22f, 0f), new Vector3(0.5f, 0.5f, 4.1f), id, 0.1f);
                Vector3 hz = L(x0 + sg * 0.26f, 3.06f, 0f), rt = new Vector3(0f, 0f, sg * 1.7f), up = Vector3.up * 0.1f;
                s.Picture(MoonMat.Hazard, hz - rt - up, hz + rt - up, hz + rt + up, hz - rt + up, new Rect(0f, 0f, 11f, 0.6f));
                MoonProps.Sign(s, L(x0 + sg * 0.27f, 3.34f, 0f), new Vector3(sg, 0f, 0f), 1.6f, number);
                s.Bevel(MoonMat.LampRed, L(x0 + sg * 0.28f, 3.34f, 1.1f), new Vector3(0.05f, 0.1f, 0.16f), id, 0.02f);
                MoonProps.Sign(s, L(x0 + sg * 0.33f, 1.7f, -1.74f), new Vector3(sg, 0f, 0f), 0.5f, 0);
            }
            // control box, hand wheel, gauge
            s.Bevel(MoonMat.HullDark, L(0.9f, 1.35f, 1.62f), new Vector3(0.62f, 0.75f, 0.16f), id, 0.04f);
            s.Picture(MoonMat.Screen, L(0.66f, 1.38f, 1.53f), L(1.14f, 1.38f, 1.53f), L(1.14f, 1.66f, 1.53f), L(0.66f, 1.66f, 1.53f), new Rect(0f, 0f, 0.5f, 1f));
            s.Bevel(MoonMat.LampCyan, L(0.75f, 1.14f, 1.53f), new Vector3(0.08f, 0.08f, 0.02f), id, 0.01f);
            s.Bevel(MoonMat.LampRed, L(1.0f, 1.14f, 1.53f), new Vector3(0.08f, 0.08f, 0.02f), id, 0.01f);
            MoonProps.Wheel(s, L(-1.0f, 1.3f, 1.6f), Vector3.back, 0.28f);
            MoonProps.Sign(s, L(0f, 2.15f, -1.66f), Vector3.forward, 1.8f, 3);
            for (int i = 0; i < 3; i++) MoonProps.Bottle(s, L(-1.6f + i * 0.34f, 0.04f, -1.5f), 0.14f, 1.25f, i == 1 ? MoonMat.RedPaint : MoonMat.HullWhite);
            // roof plant
            s.Bevel(MoonMat.HullWhite, L(-0.8f, 3.95f, 0.4f), new Vector3(1.4f, 0.55f, 1.1f), id, 0.12f);
            s.Tube(MoonMat.HullGrey, new[] { L(-0.1f, 3.9f, 0.4f), L(0.7f, 3.9f, 0.4f), L(0.7f, 3.9f, -1.6f), L(0.7f, 3.5f, -2.2f), L(0.7f, 0.2f, -2.2f) }, 0.1f, 8);
        }

        // ------------------------------------------------------------------------------------------------- atrium

        public static void Atrium(MoonContext c, Transform home, MoonShape s)
        {
            s_r = c.Rng("atrium");
            Vector3 ctr = MoonPlan.AtriumCenter;
            float my = MoonPlan.AtriumMezzY;
            var id = Quaternion.identity;

            // the life support stack in the middle
            c.Solid(home, "Atrium_CorePillar", ctr + Vector3.up * 2.2f, new Vector3(2.7f, 4.4f, 2.7f), Quaternion.Euler(0f, 45f, 0f), SurfaceType.Metal, null, false);
            s.Lathe(MoonMat.HullWhite, ctr, id, new[] {
                new Vector2(1.75f, 0f), new Vector2(1.75f, 0.35f), new Vector2(1.45f, 0.5f), new Vector2(1.45f, 1.9f), new Vector2(1.62f, 1.96f),
                new Vector2(1.62f, 2.14f), new Vector2(1.45f, 2.2f), new Vector2(1.45f, 3.7f), new Vector2(1.0f, 4.3f), new Vector2(0.45f, 4.5f),
                new Vector2(0.45f, 5.6f), new Vector2(0.05f, 5.75f) }, 24);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f + 0.39f;
                Vector3 o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var q = Quaternion.LookRotation(o);
                s.Tube(i % 3 == 0 ? MoonMat.SafetyAmber : MoonMat.HullGrey, new[] { ctr + o * 1.85f + Vector3.up * 0.05f, ctr + o * 1.62f + Vector3.up * 0.6f,
                    ctr + o * 1.62f + Vector3.up * 3.6f, ctr + o * 1.05f + Vector3.up * 4.4f }, i % 2 == 0 ? 0.09f : 0.055f, 8);
                Vector3 p = ctr + Quaternion.Euler(0f, 22.5f, 0f) * o * 1.47f;
                var qp = Quaternion.LookRotation(Quaternion.Euler(0f, 22.5f, 0f) * o);
                if (i % 2 == 0)
                {
                    s.Bevel(MoonMat.HullDark, p + Vector3.up * 1.3f, new Vector3(0.66f, 0.9f, 0.12f), qp, 0.03f);
                    Vector3 rt = qp * Vector3.left * 0.26f, f = p + qp * Vector3.forward * 0.07f + Vector3.up * 1.4f;
                    s.Picture(MoonMat.Screen, f - rt - Vector3.up * 0.18f, f + rt - Vector3.up * 0.18f, f + rt + Vector3.up * 0.18f, f - rt + Vector3.up * 0.18f, new Rect(0f, 0f, 1f, 1f));
                }
                else MoonProps.Wheel(s, p + Vector3.up * 1.2f + qp * Vector3.forward * 0.1f, qp * Vector3.forward, 0.2f);
                s.Bevel(MoonMat.LampCyan, ctr + o * 1.66f + Vector3.up * 2.05f, new Vector3(0.3f, 0.05f, 0.03f), q, 0.01f);
            }

            // gallery
            void Deck(string n, float x, float z, float w, float l)
            {
                c.Solid(home, n, ctr + new Vector3(x, my - 0.15f, z), new Vector3(w, 0.3f, l), SurfaceType.Metal, null);
                s.Bevel(MoonMat.Floor, ctr + new Vector3(x, my - 0.04f, z), new Vector3(w, 0.09f, l), id, 0.02f);
                bool alongZ = l > w;
                for (int sg = -1; sg <= 1; sg += 2)
                    s.Bevel(MoonMat.HullDark, ctr + new Vector3(x + (alongZ ? sg * (w * 0.5f - 0.07f) : 0f), my - 0.2f, z + (alongZ ? 0f : sg * (l * 0.5f - 0.07f))),
                        alongZ ? new Vector3(0.12f, 0.24f, l) : new Vector3(w, 0.24f, 0.12f), id, 0.02f);
                for (float t = -0.5f; t <= 0.51f; t += 0.2f)
                    s.Bevel(MoonMat.HullGrey, ctr + new Vector3(x + (alongZ ? 0f : t * w * 0.96f), my - 0.2f, z + (alongZ ? t * l * 0.96f : 0f)),
                        alongZ ? new Vector3(w, 0.14f, 0.1f) : new Vector3(0.1f, 0.14f, l), id, 0.02f);
            }
            Deck("Atrium_MezzW", -5.8f, 0f, 4.4f, 8.2f);
            Deck("Atrium_MezzE", 5.8f, 0f, 4.4f, 8.2f);
            Deck("Atrium_MezzN", 0f, 5.2f, 7.4f, 2.6f);
            Deck("Atrium_MezzS", 0f, -5.2f, 7.4f, 2.6f);
            foreach (var p in new[] { new Vector2(-7.7f, -3.9f), new Vector2(-7.7f, 3.9f), new Vector2(7.7f, -3.9f), new Vector2(7.7f, 3.9f),
                                      new Vector2(-3.7f, -6.3f), new Vector2(-3.7f, 6.3f), new Vector2(3.7f, -6.3f), new Vector2(3.7f, 6.3f) })
            {
                Vector3 foot = ctr + new Vector3(p.x, 0f, p.y);
                c.Solid(home, "Atrium_Post", foot + Vector3.up * (my * 0.5f - 0.15f), new Vector3(0.26f, my - 0.3f, 0.26f), id, SurfaceType.Metal, null, false);
                s.Tube(MoonMat.HullWhite, foot, foot + Vector3.up * (my - 0.2f), 0.12f, 10);
                s.Bevel(MoonMat.HullDark, foot + Vector3.up * 0.08f, new Vector3(0.44f, 0.12f, 0.44f), id, 0.03f);
                s.Bevel(MoonMat.HullDark, foot + Vector3.up * (my - 0.38f), new Vector3(0.4f, 0.14f, 0.4f), id, 0.03f);
            }
            // rails along the inner edge of the gallery
            foreach (var (a, b) in new[] { (new Vector2(-3.65f, -3.9f), new Vector2(-3.65f, 3.9f)), (new Vector2(3.65f, -3.9f), new Vector2(3.65f, 3.9f)),
                                           (new Vector2(-3.65f, 3.95f), new Vector2(3.65f, 3.95f)), (new Vector2(-3.65f, -3.95f), new Vector2(3.65f, -3.95f)),
                                           (new Vector2(-8f, -4.05f), new Vector2(-6.75f, -4.05f)), (new Vector2(8f, 4.05f), new Vector2(6.75f, 4.05f)) })
                MoonProps.Rail(s, ctr + new Vector3(a.x, my, a.y), ctr + new Vector3(b.x, my, b.y));

            MoonHangar.Stair(c, home, s, ctr + new Vector3(-5.8f, 0f, -8.8f), ctr + new Vector3(-5.8f, my, -4.1f), 1.8f);
            MoonHangar.Stair(c, home, s, ctr + new Vector3(5.8f, 0f, 8.8f), ctr + new Vector3(5.8f, my, 4.1f), 1.8f);

            // walkway to the hangar
            c.Solid(home, "EVA_Catwalk", new Vector3(13.8f, 3.85f, 2.2f), new Vector3(9.4f, 0.3f, 2.2f), SurfaceType.Metal, null);
            s.Bevel(MoonMat.Floor, new Vector3(13.8f, 3.96f, 2.2f), new Vector3(9.4f, 0.09f, 2.2f), id, 0.02f);
            for (int sg = -1; sg <= 1; sg += 2)
            {
                s.Bevel(MoonMat.HullDark, new Vector3(13.8f, 3.76f, 2.2f + sg * 1.0f), new Vector3(9.4f, 0.26f, 0.12f), id, 0.02f);
                MoonProps.Rail(s, new Vector3(9.3f, 4f, 2.2f + sg * 1.04f), new Vector3(18f, 4f, 2.2f + sg * 1.04f));
            }

            // consoles as cover on the ground ring
            foreach (var p in new[] { new Vector3(-4.2f, 0f, -4.2f), new Vector3(4.2f, 0f, 4.2f) })
                MoonProps.Console(c, home, s, "Atrium_Cover", ctr + p, 45f);
            // planting troughs with living things in them, between the doors
            Trough(c, home, s, ctr + new Vector3(-7.4f, 0f, 3.6f), 115f, 2.6f, 0);
            Trough(c, home, s, ctr + new Vector3(7.6f, 0f, -3.4f), 115f, 2.6f, 1);
            Trough(c, home, s, ctr + new Vector3(-3.4f, 0f, 7.4f), 25f, 2.4f, 2);
            Trough(c, home, s, ctr + new Vector3(3.4f, 0f, -7.4f), 25f, 2.4f, 0);
            MoonProps.Crates(c, home, s, ctr + new Vector3(8.3f, 0f, 2.6f), 15f, 2);
            MoonProps.Crates(c, home, s, ctr + new Vector3(-8.3f, 0f, -2.8f), -20f, 3);
        }

        /// <summary>A raised bed: rim, soil, drip pipe, a lamp bar over it and plants of one kind.</summary>
        private static void Trough(MoonContext c, Transform home, MoonShape s, Vector3 at, float yaw, float len, int kind)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 L(float x, float y, float z) => at + q * new Vector3(x, y, z);
            c.Solid(home, "Trough", at + Vector3.up * 0.45f, new Vector3(1.1f, 0.9f, len), q, SurfaceType.Metal, null, false);
            for (int sg = -1; sg <= 1; sg += 2)
            {
                s.Bevel(MoonMat.HullWhite, L(sg * 0.52f, 0.6f, 0f), new Vector3(0.1f, 0.56f, len), q, 0.03f);
                s.Bevel(MoonMat.HullWhite, L(0f, 0.6f, sg * (len * 0.5f - 0.05f)), new Vector3(1.0f, 0.56f, 0.1f), q, 0.03f);
                s.Bevel(MoonMat.HullGrey, L(sg * 0.55f, 0.9f, 0f), new Vector3(0.16f, 0.07f, len + 0.08f), q, 0.025f);
                for (int e = -1; e <= 1; e += 2) s.Bevel(MoonMat.HullDark, L(sg * 0.46f, 0.18f, e * (len * 0.5f - 0.18f)), new Vector3(0.14f, 0.36f, 0.14f), q, 0.03f);
                s.Tube(MoonMat.HullGrey, L(sg * 0.5f, 0.9f, sg * len * 0.46f), L(sg * 0.5f, 2.05f, sg * len * 0.46f), 0.025f, 6);
            }
            s.Bevel(MoonMat.Soil, L(0f, 0.62f, 0f), new Vector3(0.98f, 0.42f, len - 0.12f), q, 0.02f);
            s.Tube(MoonMat.Rubber, L(0f, 0.85f, -len * 0.46f), L(0f, 0.85f, len * 0.46f), 0.018f, 5);
            s.Tube(MoonMat.HullGrey, L(-0.5f, 2.05f, -len * 0.46f), L(0.5f, 2.05f, len * 0.46f), 0.02f, 5);
            s.Bevel(MoonMat.HullDark, L(0f, 2.07f, 0f), new Vector3(0.22f, 0.07f, len * 0.9f), q, 0.02f);
            s.Bevel(MoonMat.LampGrow, L(0f, 2.025f, 0f), new Vector3(0.15f, 0.015f, len * 0.86f), q, 0.005f);
            var green = new MoonShape();
            for (float z = -len * 0.5f + 0.24f; z < len * 0.5f - 0.15f; z += kind == 2 ? 0.16f : 0.38f)
                for (int i = -1; i <= 1; i++)
                    Plant(green, L(i * 0.3f + R(-0.07f, 0.07f), 0.83f, z + R(-0.07f, 0.07f)), kind);
            Greenery(c, home, green, at);
        }

        // one bed's plants as meshes of their own, so that they go at a distance
        internal static void Greenery(MoonContext c, Transform home, MoonShape green, Vector3 at)
        {
            var go = new GameObject("Plants");
            go.transform.SetParent(home, false);
            go.transform.position = at + Vector3.up;
            foreach (var m in new[] { MoonMat.LeafA, MoonMat.LeafB, MoonMat.RedPaint, MoonMat.Stem, MoonMat.HullGrey })
            {
                var mesh = green.ToMesh(m, "Plants_" + m);
                if (mesh.vertexCount == 0) continue;
                c.MergedMeshes.Add(mesh);
                c.Count(mesh.GetIndexCount(0) / 3);
                var g = new GameObject("Plants_" + m);
                g.transform.SetParent(go.transform, false);
                g.transform.position = Vector3.zero;
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterial = c.Mat(m);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                if (!c.Editor) mesh.UploadMeshData(false);
            }
            var all = go.GetComponentsInChildren<MeshRenderer>();
            var group = go.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(0.035f, all) });
            group.RecalculateBounds();
        }

        // a chance that hangs on the place and not on the dice, so that these fall as before
        private static float Lot(Vector3 at, int i) => Mathf.Repeat(Mathf.Sin(at.x * 91.7f + at.z * 257.3f + i * 37.9f) * 719.31f, 1f);

        private static void Plant(MoonShape s, Vector3 at, int kind)
        {
            if (kind == 0)          // a head of lettuce: wide leaves lie out, young ones stand close in the heart
            {
                bool poor = Lot(at, 50) > 0.88f;
                float size = poor ? 0.62f : 0.82f + Lot(at, 51) * 0.34f;
                for (int i = 0; i < 11; i++)
                {
                    float a = i * 2.4f + R(-0.3f, 0.3f), up = 0.16f + i * i * 0.022f;
                    var dir = new Vector3(Mathf.Cos(a), up, Mathf.Sin(a)).normalized;
                    float len = R(0.15f, 0.23f) * (1f - i * 0.045f) * size, wide = R(0.065f, 0.1f) * size * (1f - i * 0.02f);
                    bool wilted = i < 4 && Lot(at, i) > (poor ? 0.35f : 0.87f);
                    s.Leaf(wilted ? MoonShape.LeafKind.Wilted : i > 5 || i == 3 && Lot(at, 52) > 0.5f ? MoonShape.LeafKind.LettucePale : MoonShape.LeafKind.Lettuce, at + Vector3.up * (i * 0.004f), dir, len, wide,
                        wilted ? 0.42f : 0.26f - i * 0.03f, wilted ? 0.7f : 0.26f + i * 0.03f, 0.2f);
                }
            }
            else if (kind == 1)     // a tomato plant on its stake
            {
                float h = R(0.6f, 0.95f);
                s.Tube(MoonMat.Stem, new[] { at, at + new Vector3(R(-0.04f, 0.04f), h * 0.5f, R(-0.04f, 0.04f)), at + new Vector3(R(-0.06f, 0.06f), h, R(-0.06f, 0.06f)) }, 0.008f, 5, false);
                s.Tube(MoonMat.HullGrey, at + new Vector3(0.02f, 0f, 0.015f), at + new Vector3(0.02f, h + 0.06f, 0.015f), 0.005f, 4);
                for (int i = 0; i < 15; i++)
                {
                    float a = i * 2.4f, y = h * (0.1f + 0.9f * i / 15f);
                    var dir = new Vector3(Mathf.Cos(a), R(-0.1f, 0.4f), Mathf.Sin(a)).normalized;
                    float len = R(0.14f, 0.24f) * (i > 11 ? 0.8f : 1.2f), wide = R(0.045f, 0.075f), fall = R(0.25f, 0.5f);
                    if (i < 3 && Lot(at, i) > 0.6f) s.Leaf(MoonShape.LeafKind.Wilted, at + Vector3.up * y, (dir + Vector3.down * 0.7f).normalized, len * 0.7f, wide * 0.6f, 0.5f, 0.8f);
                    else s.Leaf(MoonShape.LeafKind.Tomato, at + Vector3.up * y, dir, len, len * 0.42f * (0.85f + wide * 2f), fall, 0.22f);
                    if (i % 6 != 3) continue;
                    // the fruit hangs on a short stalk, drawn in at the top, its little star of leaves above
                    float r = 0.023f + Lot(at, i + 20) * 0.011f;
                    Vector3 f = at + Vector3.up * (y - 0.07f) + new Vector3(dir.x, 0f, dir.z).normalized * 0.05f;
                    var round = new Vector2[7];
                    for (int k = 0; k < 7; k++) { float e = k / 6f * Mathf.PI; round[k] = new Vector2(Mathf.Max(0.001f, Mathf.Sin(e) * r), -Mathf.Cos(e) * r * 0.86f - (k == 6 ? r * 0.16f : 0f)); }
                    s.Lathe(Lot(at, i + 30) > 0.3f ? MoonMat.RedPaint : MoonMat.Stem, f, Quaternion.Euler(Lot(at, i) * 20f, 0f, 8f), round, 9);
                    s.Tube(MoonMat.Stem, new[] { f + Vector3.up * (r * 0.7f), f + Vector3.up * (r + 0.02f), at + Vector3.up * (y - 0.01f) }, 0.0028f, 4, false);
                    for (int k = 0; k < 4; k++) { float e = k * 1.571f + a; s.Leaf(MoonShape.LeafKind.Blade, f + Vector3.up * (r * 0.74f), new Vector3(Mathf.Cos(e), 0.1f, Mathf.Sin(e)).normalized, r * 1.25f, 0.005f, 0.3f); }
                }
            }
            else                    // wheat
                for (int i = 0; i < 5; i++)
                {
                    var dir = new Vector3(R(-0.22f, 0.22f), 1f, R(-0.22f, 0.22f)).normalized;
                    s.Leaf(Lot(at, i) > 0.84f ? MoonShape.LeafKind.Straw : MoonShape.LeafKind.Blade, at, dir, R(0.34f, 0.55f), 0.008f, R(0.02f, 0.2f), 0.35f);
                }
        }

        // ------------------------------------------------------------------------------------------------- small domes

        public static void HabDome(MoonContext c, Transform home, MoonShape s)
        {
            s_r = c.Rng("hab");
            Vector3 ctr = MoonPlan.DomeACenter;
            Trough(c, home, s, ctr + new Vector3(-3.0f, 0f, 0f), 0f, 4.2f, 0);
            Trough(c, home, s, ctr + new Vector3(3.0f, 0f, 0f), 0f, 4.2f, 1);
            Trough(c, home, s, ctr + new Vector3(-0.2f, 0f, 2.9f), 90f, 2.2f, 2);
            MoonProps.Rack(c, home, s, ctr + new Vector3(-4.9f, 0f, 3.9f), 128f);
            // water tank and pumps
            Vector3 t = ctr + new Vector3(4.7f, 0f, 3.8f);
            c.Solid(home, "Hab_Tank", t + Vector3.up * 1.2f, new Vector3(1.6f, 2.4f, 1.6f), Quaternion.identity, SurfaceType.Metal, null, false);
            s.Lathe(MoonMat.HullWhite, t, Quaternion.identity, new[] { new Vector2(0.62f, 0f), new Vector2(0.85f, 0.35f), new Vector2(0.85f, 1.9f), new Vector2(0.6f, 2.3f), new Vector2(0.05f, 2.45f) }, 18);
            for (int i = 0; i < 2; i++) s.Lathe(MoonMat.HullDark, t + Vector3.up * (0.6f + i * 1.0f), Quaternion.identity, new[] { new Vector2(0.86f, 0f), new Vector2(0.9f, 0.04f), new Vector2(0.86f, 0.08f) }, 18);
            s.Tube(MoonMat.HullGrey, new[] { t + new Vector3(-0.85f, 0.4f, 0f), t + new Vector3(-1.4f, 0.12f, 0f), t + new Vector3(-1.7f, 0.12f, -2.4f), t + new Vector3(-1.7f, 0.12f, -3.8f) }, 0.07f, 8);
            MoonProps.Crates(c, home, s, ctr + new Vector3(1.8f, 0f, -3.6f), 30f, 3);
        }

        public static void CommandDome(MoonContext c, Transform home, MoonShape s)
        {
            s_r = c.Rng("ops");
            Vector3 ctr = MoonPlan.DomeBCenter;
            MoonProps.Console(c, home, s, "Cmd_ConsoleA", ctr + new Vector3(-2.8f, 0f, -1.6f), 0f);
            MoonProps.Console(c, home, s, "Cmd_ConsoleB", ctr + new Vector3(2.8f, 0f, 1.6f), 180f);
            MoonProps.Console(c, home, s, "Cmd_ConsoleC", ctr + new Vector3(2.6f, 0f, -3.0f), -35f);
            MoonProps.Chair(s, ctr + new Vector3(-2.8f, 0f, -2.6f), 10f);
            MoonProps.Chair(s, ctr + new Vector3(2.3f, 0f, 2.6f), 165f);
            MoonProps.Rack(c, home, s, ctr + new Vector3(-4.6f, 0f, 3.4f), 125f);
            MoonProps.Rack(c, home, s, ctr + new Vector3(-3.6f, 0f, 4.6f), 140f);
            // the map table
            Vector3 t = ctr + new Vector3(-1.5f, 0f, 2.3f);
            c.Solid(home, "Cmd_Table", t + Vector3.up * 0.5f, new Vector3(1.7f, 1.0f, 1.1f), Quaternion.identity, SurfaceType.Metal, null, false);
            s.Lathe(MoonMat.HullDark, t, Quaternion.identity, new[] { new Vector2(0.5f, 0f), new Vector2(0.3f, 0.12f), new Vector2(0.22f, 0.85f) }, 12);
            s.Bevel(MoonMat.HullGrey, t + Vector3.up * 0.92f, new Vector3(1.8f, 0.14f, 1.15f), Quaternion.identity, 0.05f);
            s.Picture(MoonMat.Screen, t + new Vector3(-0.82f, 0.995f, -0.49f), t + new Vector3(0.82f, 0.995f, -0.49f), t + new Vector3(0.82f, 0.995f, 0.49f), t + new Vector3(-0.82f, 0.995f, 0.49f), new Rect(0f, 0f, 1f, 1f));
        }
    }
}
