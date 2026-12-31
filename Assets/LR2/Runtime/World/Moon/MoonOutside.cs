using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>
    /// The ground outside the pressure hulls: walls of regolith bags, habitat modules under bags, solar arrays, rovers,
    /// cryogenic tanks, the landing pad, masts, battle damage, and the outposts far off.
    /// </summary>
    public static class MoonOutside
    {
        private static readonly Quaternion Id = Quaternion.identity;
        private static System.Random s_r;
        private static float R(float a, float b) => a + (b - a) * (float)s_r.NextDouble();

        public static void Build(MoonContext c)
        {
            s_r = c.Rng("outside");
            var home = MoonContext.Child(c.Props, "Outside");
            var s = new MoonShape();

            // bag walls across the long lanes: (x, z, turn, length, height)
            float[,] walls =
            {
                { -24f, -24.5f, 0f, 7f, 2.1f }, { -9f, -23f, 8f, 6f, 2.1f }, { 21f, -21.3f, 0f, 7f, 2.1f }, { 31f, -23.8f, -10f, 6f, 2.1f }, { 39.5f, -27f, 0f, 6f, 2.1f },
                { 22.5f, 21.3f, 0f, 7f, 2.1f }, { 9f, 23f, 8f, 6f, 2.1f }, { -21f, 23f, 0f, 8f, 2.1f }, { -31f, 24f, -10f, 6f, 2.1f }, { -39.5f, 28f, 0f, 6f, 2.1f },
                { -39.5f, -5f, 4f, 5f, 2.1f }, { -19.5f, -10.5f, -15f, 4.5f, 1.35f }, { -16.5f, 8f, 0f, 5f, 2.1f }, { -39f, 3.5f, 90f, 4f, 1.35f },
                { 40f, -8f, 0f, 5f, 2.1f }, { 40f, 9f, 0f, 5f, 2.1f }, { 32f, 19f, 20f, 5f, 1.35f }, { 13f, -8.5f, 70f, 3.6f, 1.35f }, { -13f, 9f, -70f, 3.6f, 1.35f },
                { 2f, -20f, 90f, 5f, 2.1f }, { -2f, 20f, 90f, 5f, 2.1f }, { -3f, -33.5f, 90f, 4f, 2.1f }, { 3f, 33.5f, 90f, 4f, 2.1f },
                { -10f, -15.5f, 0f, 4.5f, 1.35f }, { 10f, 15.5f, 0f, 4.5f, 1.35f }, { 20f, -34f, 80f, 4f, 2.1f }, { -20f, 34f, 80f, 4f, 2.1f },
            };
            for (int i = 0; i < walls.GetLength(0); i++)
                BagWall(c, home, s, walls[i, 0], walls[i, 1], walls[i, 2], walls[i, 3], walls[i, 4]);

            Module(c, home, s, -31f, -15.5f, 4f, 9f, 3);
            Module(c, home, s, -31f, 11.5f, -6f, 9f, 4);
            Module(c, home, s, 31f, 31.5f, 0f, 8f, 5);

            foreach (var p in new[] { new Vector3(-37f, -21f, 18f), new Vector3(-37f, -10.5f, -12f), new Vector3(-37f, 11f, 18f), new Vector3(-37f, 21f, -12f),
                                      new Vector3(-15f, -36f, 6f), new Vector3(-33f, 33f, -10f), new Vector3(14f, 36f, 170f) })
                Solar(c, home, s, p.x, p.y, p.z);

            Rover(c, home, s, new Vector3(-24.5f, 0f, -3.5f), 34f, false);
            Rover(c, home, s, new Vector3(13f, 0f, 33f), 115f, true);

            Tank(c, home, s, 40.3f, -1f);
            Tank(c, home, s, 40.3f, -17.5f);
            Tank(c, home, s, 40.3f, 17.5f);
            // the pipes that join the tanks to the hangar
            s.Tube(MoonMat.HullGrey, new[] { new Vector3(40.3f, 0.5f, -17.5f), new Vector3(42.3f, 0.45f, -15f), new Vector3(42.3f, 0.45f, 15f), new Vector3(40.3f, 0.5f, 17.5f) }, 0.16f, 8);
            for (float z = -13f; z <= 13f; z += 4.3f) s.Bevel(MoonMat.HullDark, new Vector3(42.3f, 0.2f, z), new Vector3(0.6f, 0.4f, 0.24f), Id, 0.05f);
            s.Tube(MoonMat.SafetyAmber, new[] { new Vector3(41f, 0.3f, -1f), new Vector3(39f, 0.3f, -1f), new Vector3(38f, 1.6f, -1f), new Vector3(37.2f, 1.6f, -1f) }, 0.1f, 8);

            Pad(c, home, s, new Vector3(-33.5f, 0f, -31.5f));

            // cargo left standing where people pass
            float[,] stacks =
            {
                { -20f, -33f, 15f, 3 }, { -34f, -3f, -30f, 2 }, { -17f, -3.5f, 80f, 2 }, { -27f, 29.5f, 10f, 1 }, { -29f, -24f, 60f, 2 },
                { -6f, -37f, 0f, 2 }, { 30f, -30f, -40f, 3 }, { 40f, 30f, 25f, 2 }, { 17f, 20f, 50f, 3 }, { 26f, 34f, -10f, 2 }, { -2f, 29f, 70f, 1 },
                { 2f, -29.5f, -70f, 2 }, { 39.5f, -33f, 30f, 2 }, { -40f, 34f, 0f, 3 }, { -40f, -36f, 45f, 2 }, { 33f, 24.5f, 90f, 2 },
                { -12f, 16f, 20f, 1 }, { 19f, -17f, -15f, 2 }, { 30f, -16.8f, 0f, 1 }, { 32f, 16.8f, 5f, 2 },
            };
            for (int i = 0; i < stacks.GetLength(0); i++)
                MoonProps.Crates(c, home, s, MoonPlan.OnGround(stacks[i, 0], stacks[i, 1], -0.05f), stacks[i, 2], (int)stacks[i, 3]);

            foreach (var p in new[] { new Vector2(-41f, 26f), new Vector2(-19f, -20f), new Vector2(27f, -26f), new Vector2(36f, 36f), new Vector2(-33f, -23f) })
                Mast(c, home, s, p.x, p.y);
            Damage(s);
            s.FlushTo(c, -1);
            Outposts(c);
        }

        private static void BagWall(MoonContext c, Transform home, MoonShape s, float x, float z, float yaw, float len, float height)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 foot = MoonPlan.OnGround(x, z, -0.08f);
            c.Solid(home, "BagWall", foot + Vector3.up * (height * 0.5f), new Vector3(len - 0.15f, height, 0.72f), q, SurfaceType.Dirt, null, false);
            var bags = new MoonBags();
            int rows = Mathf.RoundToInt(height / 0.3f);
            float h = height / rows;
            for (int r = 0; r < rows; r++)
            {
                int n = Mathf.RoundToInt(len / 0.78f);
                float w = len / n, deep = r < rows - 2 ? 0.86f : 0.74f;
                bool shift = r % 2 == 1;
                for (int i = 0; i < (shift ? n - 1 : n); i++)
                {
                    float bx = -len * 0.5f + w * (i + (shift ? 1f : 0.5f));
                    bags.Add(foot + q * new Vector3(bx + R(-0.04f, 0.04f), h * (r + 0.5f), R(-0.07f, 0.07f)),
                        new Vector3(w * R(1.03f, 1.12f), h * R(1.2f, 1.34f), deep * R(0.95f, 1.06f)), q * Quaternion.Euler(R(-5f, 5f), R(-8f, 8f), R(-5f, 5f)));
                }
                if (shift)
                    for (int sg = -1; sg <= 1; sg += 2)
                        bags.Add(foot + q * new Vector3(sg * (len * 0.5f - w * 0.25f), h * (r + 0.5f), 0f), new Vector3(w * 0.56f, h * 1.2f, deep), q);
            }
            bags.Build(c, home, "wall_" + x.ToString("F0") + "_" + z.ToString("F0"));
            // posts and a strap that hold it
            for (int sg = -1; sg <= 1; sg += 2)
                for (int k = -1; k <= 1; k += 2)
                    s.Tube(MoonMat.HullGrey, foot + q * new Vector3(sg * len * 0.3f, -0.1f, k * 0.48f), foot + q * new Vector3(sg * len * 0.3f, height + 0.18f, k * 0.42f), 0.035f, 6);
            // spilled dust at the foot
            for (int i = 0; i < (int)(len * 1.6f); i++)
            {
                float bx = R(-len * 0.5f, len * 0.5f), side = R(0f, 1f) < 0.5f ? -1f : 1f;
                s.Bevel(MoonMat.Regolith, foot + q * new Vector3(bx, 0.06f, side * R(0.42f, 0.52f)), new Vector3(R(0.3f, 0.8f), R(0.1f, 0.2f), R(0.2f, 0.45f)), q * Quaternion.Euler(0f, R(-30f, 30f), 0f), 0.09f);
            }
        }

        // a habitat module: a tube with domed ends, hatches, and rows of regolith bags over its back
        private static void Module(MoonContext c, Transform home, MoonShape s, float x, float z, float yaw, float len, int sign)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 foot = MoonPlan.OnGround(x, z, -0.08f);
            Vector3 L(float a, float y, float b) => foot + q * new Vector3(a, y, b);
            const float Rad = 1.6f, Mid = 1.75f;
            float h = len * 0.5f;
            c.Solid(home, "Module", L(0f, 1.65f, 0f), new Vector3(len - 0.5f, 3.3f, 3.4f), q, SurfaceType.Metal, null, false);
            MoonStructures.RoofClip(c, L(0f, 3.32f, 0f), new Vector3(len - 0.5f, 2.4f, 3.4f), q);
            var axis = q * Quaternion.Euler(0f, 0f, -90f);
            s.Lathe(MoonMat.HullWhite, L(0f, Mid, 0f), axis, new[] {
                new Vector2(0.05f, -h - 0.35f), new Vector2(0.9f, -h - 0.2f), new Vector2(Rad, -h + 0.15f), new Vector2(Rad, h - 0.15f), new Vector2(0.9f, h + 0.2f), new Vector2(0.05f, h + 0.35f) }, 28);
            for (float a = -h + 0.3f; a <= h; a += (len - 0.6f) / 3f)
                s.Lathe(MoonMat.HullDark, L(a, Mid, 0f), axis, new[] { new Vector2(Rad + 0.02f, -0.1f), new Vector2(Rad + 0.11f, -0.06f), new Vector2(Rad + 0.11f, 0.06f), new Vector2(Rad + 0.02f, 0.1f) }, 28);
            for (int sg = -1; sg <= 1; sg += 2)
            {
                // end hatch with its frame and wheel, a window, a lamp
                Vector3 o = q * new Vector3(sg, 0f, 0f);
                var eq = Quaternion.LookRotation(o);
                Vector3 end = L(sg * (h + 0.3f), 1.35f, 0f);
                s.Bevel(MoonMat.HullDark, end, new Vector3(1.3f, 2.1f, 0.3f), eq, 0.25f);
                s.Bevel(MoonMat.HullGrey, end + o * 0.14f, new Vector3(1.0f, 1.8f, 0.14f), eq, 0.2f);
                MoonProps.Wheel(s, end + o * 0.28f, o, 0.22f);
                MoonProps.Sign(s, end + o * 0.18f + Vector3.up * 1.22f, o, 1.2f, sign);
                s.Bevel(MoonMat.LampWarm, end + o * 0.14f + Vector3.up * 1.44f, new Vector3(0.5f, 0.08f, 0.1f), eq, 0.02f);
                // saddles
                for (int k = -1; k <= 1; k += 2)
                {
                    s.Bevel(MoonMat.HullDark, L(sg * (h - 1.2f), 0.35f, k * 1.05f), new Vector3(0.4f, 0.8f, 0.35f), q * Quaternion.Euler(k * 25f, 0f, 0f), 0.08f);
                    s.Bevel(MoonMat.HullGrey, L(sg * (h - 1.2f), 0.06f, k * 1.25f), new Vector3(0.8f, 0.14f, 0.7f), q, 0.05f);
                }
            }
            // bags over the back
            int n = Mathf.RoundToInt(len / 0.82f);
            var bags = new MoonBags();
            for (int i = 0; i < n; i++)
                for (int k = -5; k <= 5; k++)
                {
                    float ang = k * 13f + (i % 2) * 5f - 2.5f, ra = ang * Mathf.Deg2Rad;
                    Vector3 p = L(-h + len * (i + 0.5f) / n + R(-0.05f, 0.05f), Mid + Mathf.Cos(ra) * (Rad + 0.12f), Mathf.Sin(ra) * (Rad + 0.12f));
                    if (R(0f, 1f) < 0.04f) continue;
                    bags.Add(p, new Vector3(len / n * 1.04f, 0.3f, 0.48f), q * Quaternion.Euler(ang + R(-5f, 5f), R(-6f, 6f), R(-5f, 5f)));
                }
            bags.Build(c, home, "module_" + sign);
            // pipe run and boxes on the side
            s.Tube(MoonMat.SafetyAmber, L(-h, 0.55f, 1.62f), L(h, 0.55f, 1.62f), 0.07f, 8);
            s.Bevel(MoonMat.HullGrey, L(-1.2f, 0.75f, -1.72f), new Vector3(0.9f, 0.8f, 0.4f), q, 0.08f);
            s.Bevel(MoonMat.LampCyan, L(-1.2f, 0.95f, -1.93f), new Vector3(0.2f, 0.05f, 0.02f), q, 0.008f);
        }

        // a row of panels on a truss, tipped so that its lower edge nearly touches the ground: cover at eye height
        private static void Solar(MoonContext c, Transform home, MoonShape s, float x, float z, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw + 90f, 0f);
            Vector3 foot = MoonPlan.OnGround(x, z, -0.05f);
            Vector3 L(float a, float y, float b) => foot + q * new Vector3(a, y, b);
            var tilt = q * Quaternion.Euler(-58f, 0f, 0f);
            c.Solid(home, "SolarArray", L(0f, 1.3f, 0f), new Vector3(5.2f, 1.9f, 0.14f), tilt * Quaternion.Euler(90f, 0f, 0f), SurfaceType.Metal, null, false);
            c.Solid(home, "SolarFoot", L(0f, 0.6f, 0f), new Vector3(4.6f, 1.2f, 0.4f), q, SurfaceType.Metal, null, false);
            for (int i = -1; i <= 1; i++)
            {
                Vector3 m = L(i * 1.75f, 1.35f, 0f), n = tilt * Vector3.up, rt = tilt * Vector3.right * 0.8f, up = tilt * Vector3.forward * 1.05f;
                s.Bevel(MoonMat.HullWhite, m, new Vector3(1.72f, 0.09f, 2.2f), tilt, 0.025f);
                Vector3 f = m + n * 0.05f;
                s.Picture(MoonMat.Solar, f - rt - up, f + rt - up, f + rt + up, f - rt + up, new Rect(0f, 0f, 1f, 1.3f));
                Vector3 b = m - n * 0.05f;
                s.Picture(MoonMat.Solar, b + rt - up, b - rt - up, b - rt + up, b + rt + up, new Rect(0f, 0f, 0.2f, 0.2f));
                s.Tube(MoonMat.HullDark, m - n * 0.08f - up, m - n * 0.08f + up, 0.04f, 5);
            }
            s.Tube(MoonMat.HullGrey, L(-2.7f, 1.25f, 0.12f), L(2.7f, 1.25f, 0.12f), 0.09f, 8);
            for (int sg = -1; sg <= 1; sg += 2)
            {
                s.Tube(MoonMat.HullGrey, L(sg * 1.9f, 0f, 0.14f), L(sg * 1.9f, 1.3f, 0.14f), 0.09f, 8);
                s.Tube(MoonMat.HullDark, L(sg * 1.9f, 0.05f, 0.9f), L(sg * 1.9f, 1.1f, 0.14f), 0.045f, 6);
                s.Bevel(MoonMat.Pad, L(sg * 1.9f, 0.08f, 0.14f), new Vector3(0.6f, 0.18f, 0.6f), q, 0.05f);
                s.Bevel(MoonMat.Pad, L(sg * 1.9f, 0.06f, 0.95f), new Vector3(0.3f, 0.14f, 0.3f), q, 0.04f);
            }
            s.Bevel(MoonMat.HullDark, L(0f, 0.45f, 0.3f), new Vector3(0.6f, 0.45f, 0.35f), q, 0.06f);
            s.Tube(MoonMat.Rubber, new[] { L(0f, 0.3f, 0.45f), L(0.2f, 0.04f, 1.1f), L(1.6f, 0.04f, 1.6f), L(3.6f, 0.04f, 1.4f) }, 0.035f, 5);
        }

        // an open six-wheeled rover; wrecked: burnt, a wheel off, leaning
        private static void Rover(MoonContext c, Transform home, MoonShape s, Vector3 at, float yaw, bool wrecked)
        {
            var q = Quaternion.Euler(wrecked ? 4f : 0f, yaw, wrecked ? -9f : 0f);
            at.y = MoonPlan.GroundY(at.x, at.z);
            Vector3 L(float x, float y, float z) => at + q * new Vector3(x, y, z);
            MoonMat body = wrecked ? MoonMat.HullDark : MoonMat.HullWhite;
            c.Solid(home, "Rover_Deck", L(0f, 0.9f, 0f), new Vector3(2.3f, 0.7f, 4.4f), q, SurfaceType.Metal, null, false);
            c.Solid(home, "Rover_Cab", L(0f, 1.6f, 0.9f), new Vector3(1.9f, 0.9f, 1.6f), q, SurfaceType.Metal, null, false);
            s.Bevel(body, L(0f, 0.95f, 0f), new Vector3(1.7f, 0.42f, 4.3f), q, 0.14f);
            s.Bevel(MoonMat.HullDark, L(0f, 0.68f, 0f), new Vector3(1.2f, 0.24f, 4.0f), q, 0.07f);
            s.Bevel(body, L(0f, 1.34f, 1.75f), new Vector3(1.7f, 0.4f, 0.8f), q * Quaternion.Euler(14f, 0f, 0f), 0.14f);
            // roll cage, seats, controls
            for (int sg = -1; sg <= 1; sg += 2)
            {
                var hoop = new[] { L(sg * 0.85f, 1.1f, 1.45f), L(sg * 0.82f, 2.15f, 1.05f), L(sg * 0.82f, 2.2f, 0.1f), L(sg * 0.85f, 1.1f, -0.15f) };
                s.Tube(MoonMat.SafetyAmber, hoop, 0.05f, 8);
                MoonProps.Chair(s, L(sg * 0.42f, 0.95f, 0.55f), yaw);
            }
            s.Tube(MoonMat.SafetyAmber, L(-0.82f, 2.15f, 1.05f), L(0.82f, 2.15f, 1.05f), 0.045f, 8);
            s.Tube(MoonMat.SafetyAmber, L(-0.82f, 2.2f, 0.1f), L(0.82f, 2.2f, 0.1f), 0.045f, 8);
            s.Bevel(MoonMat.HullDark, L(0f, 1.45f, 1.3f), new Vector3(1.0f, 0.3f, 0.2f), q, 0.05f);
            for (int i = -1; i <= 1; i += 2) s.Bevel(MoonMat.LampCool, L(i * 0.6f, 1.05f, 2.18f), new Vector3(0.2f, 0.14f, 0.05f), q, 0.03f);
            // cargo behind
            MoonProps.Case(s, L(-0.35f, 1.16f, -1.15f), new Vector3(0.8f, 0.55f, 1.0f), yaw, MoonMat.HullGrey);
            MoonProps.Bottle(s, L(0.5f, 1.16f, -0.9f), 0.2f, 0.9f, MoonMat.HullWhite);
            MoonProps.Bottle(s, L(0.5f, 1.16f, -1.45f), 0.2f, 0.9f, MoonMat.RedPaint);
            s.Tube(MoonMat.HullGrey, L(0f, 1.2f, -2.0f), L(0f, 3.0f, -2.05f), 0.035f, 6);
            s.Lathe(MoonMat.HullWhite, L(0f, 3.0f, -2.05f), q * Quaternion.Euler(-35f, 0f, 0f), new[] { new Vector2(0.04f, 0f), new Vector2(0.35f, 0.08f), new Vector2(0.55f, 0.22f) }, 18);
            // wheels with tread bars
            for (int sg = -1; sg <= 1; sg += 2)
                for (int k = -1; k <= 1; k++)
                {
                    bool off = wrecked && sg == 1 && k == 1;
                    Vector3 w = off ? MoonPlan.OnGround(L(2.3f, 0f, 2.4f).x, L(2.3f, 0f, 2.4f).z, 0.16f) : L(sg * 1.12f, 0.48f, k * 1.55f);
                    Vector3 ax = off ? Vector3.up : q * Vector3.right, u = off ? Vector3.right : q * Vector3.up, v = Vector3.Cross(ax, u);
                    var lay = Quaternion.FromToRotation(Vector3.up, ax);
                    s.Lathe(MoonMat.Rubber, w, lay, new[] { new Vector2(0.27f, -0.19f), new Vector2(0.46f, -0.16f), new Vector2(0.49f, 0f), new Vector2(0.46f, 0.16f), new Vector2(0.27f, 0.19f) }, 20);
                    s.Lathe(MoonMat.HullGrey, w, lay, new[] { new Vector2(0.05f, -0.21f), new Vector2(0.27f, -0.17f) }, 12);
                    s.Lathe(MoonMat.HullGrey, w, lay, new[] { new Vector2(0.27f, 0.17f), new Vector2(0.05f, 0.21f) }, 12);
                    for (int t = 0; t < 16; t++)
                    {
                        float a = t * Mathf.PI / 8f;
                        Vector3 d = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                        s.Bevel(MoonMat.Rubber, w + d * 0.49f, new Vector3(0.34f, 0.06f, 0.08f), Quaternion.LookRotation(Vector3.Cross(ax, d), d), 0.015f);
                    }
                    if (off) continue;
                    s.Tube(MoonMat.HullDark, L(sg * 0.7f, 0.85f, k * 1.55f), w, 0.075f, 6);
                    s.Bevel(body, L(sg * 1.12f, 1.05f, k * 1.55f), new Vector3(0.45f, 0.06f, 0.9f), q, 0.025f);
                }
        }

        private static void Tank(MoonContext c, Transform home, MoonShape s, float x, float z)
        {
            Vector3 foot = MoonPlan.OnGround(x, z, -0.05f);
            c.Solid(home, "CryoTank", foot + Vector3.up * 1.9f, new Vector3(2.5f, 3.8f, 2.5f), Quaternion.Euler(0f, 45f, 0f), SurfaceType.Metal, null, false);
            var prof = new List<Vector2>();
            for (int i = 0; i <= 10; i++)
            {
                float a = -Mathf.PI * 0.5f + Mathf.PI * i / 10f;
                prof.Add(new Vector2(Mathf.Max(0.04f, Mathf.Cos(a) * 1.55f), 2.2f + Mathf.Sin(a) * 1.55f));
            }
            s.Lathe(MoonMat.FoilGold, foot, Id, prof, 24);
            s.Lathe(MoonMat.HullWhite, foot + Vector3.up * 2.2f, Id, new[] { new Vector2(1.56f, -0.14f), new Vector2(1.64f, -0.09f), new Vector2(1.64f, 0.09f), new Vector2(1.56f, 0.14f) }, 24);
            for (int i = 0; i < 4; i++)
            {
                var q = Quaternion.Euler(0f, i * 90f + 45f, 0f);
                Vector3 f = foot + q * new Vector3(0f, 0f, 1.65f);
                s.Tube(MoonMat.HullGrey, f, foot + q * new Vector3(0f, 2.2f, 1.45f), 0.09f, 8);
                s.Tube(MoonMat.HullDark, f + Vector3.up * 0.2f, foot + q * new Vector3(1.0f, 1.3f, 1.0f), 0.04f, 5);
                s.Bevel(MoonMat.Pad, f + Vector3.up * 0.06f, new Vector3(0.55f, 0.16f, 0.55f), q, 0.05f);
            }
            s.Lathe(MoonMat.HullDark, foot + Vector3.up * 3.72f, Id, new[] { new Vector2(0.45f, 0f), new Vector2(0.45f, 0.18f), new Vector2(0.05f, 0.3f) }, 12);
            s.Tube(MoonMat.HullGrey, new[] { foot + Vector3.up * 3.95f, foot + new Vector3(-1.75f, 3.4f, 0f), foot + new Vector3(-1.75f, 0.2f, 0f) }, 0.06f, 6);
            MoonProps.Sign(s, foot + new Vector3(-1.68f, 2.2f, 0f), Vector3.left, 1.4f, 7);
        }

        private static void Pad(MoonContext c, Transform home, MoonShape s, Vector3 at)
        {
            s.Lathe(MoonMat.Pad, at, Id, new[] { new Vector2(7.2f, -0.2f), new Vector2(6.8f, 0.035f), new Vector2(0.05f, 0.035f) }, 48);
            s.Lathe(MoonMat.SafetyAmber, at, Id, new[] { new Vector2(5.6f, 0.045f), new Vector2(5.2f, 0.045f) }, 48);
            s.Lathe(MoonMat.HullWhite, at, Id, new[] { new Vector2(2.2f, 0.045f), new Vector2(1.95f, 0.045f) }, 36);
            for (int i = -1; i <= 1; i += 2) s.Bevel(MoonMat.HullWhite, at + new Vector3(i * 0.7f, 0.04f, 0f), new Vector3(0.3f, 0.02f, 2.2f), Id, 0.008f);
            s.Bevel(MoonMat.HullWhite, at + Vector3.up * 0.04f, new Vector3(1.4f, 0.02f, 0.3f), Id, 0.008f);
            for (int i = 0; i < 16; i++)
            {
                Vector3 p = at + Quaternion.Euler(0f, i * 22.5f, 0f) * new Vector3(0f, 0f, 6.3f);
                s.Lathe(MoonMat.HullDark, p, Id, new[] { new Vector2(0.17f, 0f), new Vector2(0.14f, 0.16f) }, 8);
                s.Lathe(i % 4 == 0 ? MoonMat.LampRed : MoonMat.LampCyan, p + Vector3.up * 0.16f, Id, new[] { new Vector2(0.11f, 0f), new Vector2(0.08f, 0.07f), new Vector2(0.01f, 0.09f) }, 8);
            }
            // a second lander stands on its pad
            MoonHangar.Lander(c, home, s, at, 55f);
            MoonProps.Crates(c, home, s, at + new Vector3(5.2f, 0f, 1.6f), 30f, 3);
            MoonProps.Crates(c, home, s, at + new Vector3(-4.6f, 0f, -2.5f), -55f, 2);
        }

        private static void Mast(MoonContext c, Transform home, MoonShape s, float x, float z)
        {
            Vector3 foot = MoonPlan.OnGround(x, z, -0.1f);
            const float H = 7.5f;
            c.Solid(home, "Mast", foot + Vector3.up * (H * 0.5f), new Vector3(0.6f, H, 0.6f), Id, SurfaceType.Metal, null, false);
            var leg = new Vector3[3];
            for (int i = 0; i < 3; i++) leg[i] = Quaternion.Euler(0f, i * 120f, 0f) * new Vector3(0f, 0f, 0.42f);
            for (int i = 0; i < 3; i++)
            {
                s.Tube(MoonMat.HullGrey, foot + leg[i], foot + leg[i] * 0.35f + Vector3.up * H, 0.045f, 6);
                for (int k = 0; k < 9; k++)
                {
                    float y0 = H * k / 9f, y1 = H * (k + 1f) / 9f;
                    s.Tube(MoonMat.HullGrey, foot + leg[i] * Mathf.Lerp(1f, 0.35f, k / 9f) + Vector3.up * y0, foot + leg[(i + 1) % 3] * Mathf.Lerp(1f, 0.35f, (k + 1f) / 9f) + Vector3.up * y1, 0.022f, 4);
                }
                s.Tube(MoonMat.Rubber, foot + Vector3.up * (H * 0.8f) + leg[i] * 0.4f, foot + leg[i] * 7f, 0.012f, 3);
            }
            s.Bevel(MoonMat.Pad, foot + Vector3.up * 0.14f, new Vector3(1.2f, 0.3f, 1.2f), Id, 0.08f);
            for (int i = -1; i <= 1; i++)
            {
                s.Bevel(MoonMat.HullDark, foot + new Vector3(i * 0.42f, H, 0f), new Vector3(0.36f, 0.3f, 0.22f), Quaternion.Euler(35f, i * 30f, 0f), 0.05f);
                s.Bevel(MoonMat.LampCool, foot + new Vector3(i * 0.42f, H, 0f) + Quaternion.Euler(35f, i * 30f, 0f) * Vector3.forward * 0.115f, new Vector3(0.28f, 0.22f, 0.02f), Quaternion.Euler(35f, i * 30f, 0f), 0.008f);
            }
            s.Tube(MoonMat.HullGrey, foot + Vector3.up * H, foot + Vector3.up * (H + 1.6f), 0.025f, 5);
            s.Bevel(MoonMat.LampRed, foot + Vector3.up * (H + 1.65f), Vector3.one * 0.13f, Id, 0.05f);
        }

        // the fight that has been here: torn plates, burnt cases, thrown pieces
        private static void Damage(MoonShape s)
        {
            float[,] sites = { { -15f, -22f }, { 14.5f, 18f }, { -28f, 2f }, { 36f, -26f }, { -6f, 30f }, { 16f, -4f }, { -35f, 27f }, { 7f, -34f } };
            for (int k = 0; k < sites.GetLength(0); k++)
            {
                Vector3 c = MoonPlan.OnGround(sites[k, 0], sites[k, 1]);
                for (int i = 0; i < 34; i++)
                {
                    float a = R(0f, 6.28f), d = Mathf.Pow(R(0f, 1f), 0.7f) * 2.6f;
                    Vector3 p = c + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
                    p.y = MoonPlan.GroundY(p.x, p.z) + 0.03f;
                    var q = Quaternion.Euler(R(-25f, 25f), R(0f, 360f), R(-25f, 25f));
                    if (i % 9 == 0) s.Tube(MoonMat.HullGrey, new[] { p, p + q * new Vector3(0.35f, 0.12f, 0f), p + q * new Vector3(0.7f, 0.02f, 0.25f) }, 0.035f, 5);
                    else s.Bevel(i % 3 == 0 ? MoonMat.HullWhite : i % 3 == 1 ? MoonMat.HullDark : MoonMat.Rock, p, new Vector3(R(0.08f, 0.45f), R(0.015f, 0.07f), R(0.06f, 0.3f)), q, 0.012f);
                }
            }
        }

        // far off: more of the base and its plant, so that the field does not end in nothing
        private static void Outposts(MoonContext c)
        {
            var s = new MoonShape();
            Vector3 At(float x, float z, float y = 0f) => MoonPlan.OnGround(x, z, y);
            foreach (var d in new[] { new Vector3(-82f, 18f, 9f), new Vector3(-96f, -8f, 6f), new Vector3(74f, -38f, 8f), new Vector3(-20f, -84f, 10f) })
            {
                Vector3 p = At(d.x, d.y, -0.5f);
                var prof = new List<Vector2>();
                for (int i = 0; i <= 6; i++) { float a = i / 6f * 1.45f; prof.Add(new Vector2(Mathf.Cos(a) * d.z, Mathf.Sin(a) * d.z * 0.8f)); }
                s.Lathe(MoonMat.HullWhite, p, Id, prof, 24);
                for (int i = 0; i < 8; i++)
                {
                    var rib = new List<Vector3>();
                    foreach (var v in prof) rib.Add(p + Quaternion.Euler(0f, i * 45f, 0f) * new Vector3(v.x * 1.02f, v.y * 1.02f, 0f));
                    s.Tube(MoonMat.HullDark, rib, 0.25f, 5);
                }
                s.Lathe(MoonMat.LampWarm, p, Id, new[] { new Vector2(d.z * 1.01f, 1.4f), new Vector2(d.z * 0.99f, 2.0f) }, 24);
                var run = new List<Vector3>();
                for (int i = 0; i <= 10; i++) { float k = Mathf.Lerp(1f, 0.64f, i / 10f); run.Add(At(d.x * k, d.y * k, 0.25f)); }
                s.Tube(MoonMat.HullGrey, run, 0.75f, 14);
                var along = run[10] - run[9];
                var turn = Quaternion.LookRotation(new Vector3(along.x, 0f, along.z).normalized);
                for (int i = 2; i < 10; i += 2) s.Bevel(MoonMat.HullDark, run[i] + Vector3.down * 0.55f, new Vector3(2f, 0.9f, 0.7f), turn, 0.12f);
                Vector3 house = At(d.x * 0.63f, d.y * 0.63f, 0.8f);
                s.Bevel(MoonMat.HullWhite, house, new Vector3(2.8f, 2.2f, 2.8f), turn, 0.45f);
                s.Bevel(MoonMat.HullDark, house + Vector3.up * 1.2f, new Vector3(2.2f, 0.3f, 2.2f), turn, 0.1f);
                s.Bevel(MoonMat.LampWarm, house + turn * new Vector3(0f, 0.3f, 1.42f), new Vector3(0.6f, 0.14f, 0.05f), turn, 0.02f);
            }
            for (int r = 0; r < 4; r++)
                for (int i = 0; i < 9; i++)
                {
                    float x = 70f + i * 7f + R(-0.4f, 0.4f), z = 30f + r * 10f + R(-0.6f, 0.6f);
                    var q = Quaternion.Euler(-35f + R(-7f, 7f), 70f + R(-4f, 4f), R(-2f, 2f));
                    Vector3 mid = At(x, z, 2.1f);
                    bool gone = (i * 7 + r * 3) % 11 == 0;
                    for (int leg = -1; leg <= 1; leg += 2)
                    {
                        Vector3 top = mid + q * new Vector3(leg * 1.9f, -0.1f, 0f);
                        s.Tube(MoonMat.HullGrey, At(top.x, top.z, -0.4f), top, 0.13f, 6);
                        s.Tube(MoonMat.HullDark, At(top.x, top.z + 1.1f, -0.3f), Vector3.Lerp(At(top.x, top.z, 0f), top, 0.6f), 0.07f, 5);
                    }
                    for (int e = -1; e <= 1; e += 2)
                    {
                        s.Bevel(MoonMat.HullWhite, mid + q * new Vector3(0f, 0.02f, e * 1.7f), new Vector3(5.6f, 0.16f, 0.14f), q, 0.04f);
                        s.Bevel(MoonMat.HullWhite, mid + q * new Vector3(e * 2.76f, 0.02f, 0f), new Vector3(0.14f, 0.16f, 3.4f), q, 0.04f);
                    }
                    for (int cell = 0; cell < 4; cell++)
                        if (!gone || cell % 3 == 0)
                            s.Bevel(MoonMat.Solar, mid + q * new Vector3(-2.02f + cell * 1.35f, 0f, 0f), new Vector3(1.28f, 0.08f, 3.28f), q, 0.02f);
                }
            // a relay tower and a great dish
            Vector3 t = At(-60f, 78f, -0.5f);
            for (int i = 0; i < 3; i++)
            {
                Vector3 l = Quaternion.Euler(0f, i * 120f, 0f) * new Vector3(0f, 0f, 3f), n = Quaternion.Euler(0f, (i + 1) * 120f, 0f) * new Vector3(0f, 0f, 3f);
                s.Tube(MoonMat.HullGrey, t + l, t + l * 0.15f + Vector3.up * 34f, 0.22f, 5);
                for (int k = 0; k < 8; k++) s.Tube(MoonMat.HullGrey, t + l * Mathf.Lerp(1f, 0.15f, k / 8f) + Vector3.up * (k * 4.25f), t + n * Mathf.Lerp(1f, 0.15f, (k + 1f) / 8f) + Vector3.up * ((k + 1) * 4.25f), 0.1f, 4);
            }
            s.Bevel(MoonMat.LampRed, t + Vector3.up * 34.4f, Vector3.one * 0.8f, Id, 0.3f);
            Vector3 dish = At(88f, -80f, -0.5f);
            s.Tube(MoonMat.HullGrey, dish, dish + Vector3.up * 8f, 1.6f, 10);
            s.Lathe(MoonMat.HullWhite, dish + Vector3.up * 8f, Quaternion.Euler(35f, -40f, 0f), new[] { new Vector2(0.5f, 0f), new Vector2(5f, 1.1f), new Vector2(9f, 3.4f) }, 28);
            s.Lathe(MoonMat.HullGrey, dish + Vector3.up * 8f, Quaternion.Euler(35f, -40f, 0f), new[] { new Vector2(9f, 3.3f), new Vector2(5f, 0.8f), new Vector2(0.5f, -0.3f) }, 28);
            s.FlushTo(c, 1);
        }
    }
}
