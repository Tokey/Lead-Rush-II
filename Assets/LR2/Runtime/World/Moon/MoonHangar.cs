using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>The hangar: plated walls between pilasters, roof trusses, the gantry, a lander one walks round, the workshop.</summary>
    public static class MoonHangar
    {
        private static readonly Quaternion Id = Quaternion.identity;

        // a wall: invisible collider, plated skin, pilasters outside and in
        private static void Wall(MoonContext c, Transform home, MoonShape s, string name, Vector3 center, Vector3 size, MoonMat mat)
        {
            c.Solid(home, name, center, size, Id, SurfaceType.Metal, null, false);
            bool alongZ = size.z > size.x;
            float len = alongZ ? size.z : size.x;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / 2.2f));
            Vector3 along = alongZ ? Vector3.forward : Vector3.right, across = alongZ ? Vector3.right : Vector3.forward;
            float low = center.y - size.y * 0.5f, thick = alongZ ? size.x : size.z;
            for (int i = 0; i < n; i++)
            {
                Vector3 m = center + along * (-len * 0.5f + len * (i + 0.5f) / n);
                float w = len / n - 0.05f;
                s.Bevel(mat, m, alongZ ? new Vector3(thick * 0.7f, size.y, w) : new Vector3(w, size.y, thick * 0.7f), Id, 0.06f);
                if (low > 0.5f) continue;
                for (int sg = -1; sg <= 1; sg += 2)
                {
                    Vector3 f = m + across * (sg * thick * 0.42f);
                    s.Bevel(MoonMat.HullGrey, new Vector3(f.x, 1.35f, f.z), alongZ ? new Vector3(0.1f, 2.0f, w - 0.25f) : new Vector3(w - 0.25f, 2.0f, 0.1f), Id, 0.03f);
                    s.Bevel(MoonMat.HullDark, new Vector3(f.x, 0.14f, f.z), alongZ ? new Vector3(0.18f, 0.28f, w) : new Vector3(w, 0.28f, 0.18f), Id, 0.04f);
                    // no two bays alike
                    Vector3 o = across * sg, g = m + across * (sg * (thick * 0.42f + 0.07f));
                    var q = Quaternion.LookRotation(o);
                    Vector3 P(float side, float y) => new Vector3(g.x, y, g.z) + along * side;
                    int kind = (i * 5 + (sg + 1) + name.Length + (int)Mathf.Abs(center.x + center.z)) % 6;
                    for (int k = 0; k < 5; k++)      // grey dust thrown up the foot of the wall
                        s.Bevel(MoonMat.Regolith, P((k - 2) * w * 0.19f, 0.3f + 0.04f * ((k * 7 + i) % 3)), new Vector3(w * 0.14f, 0.1f + 0.07f * ((k + i) % 3), 0.012f), q, 0.004f);
                    if (kind == 0)
                    {
                        s.Bevel(MoonMat.HullDark, P(0f, 1.25f), new Vector3(0.9f, 1.5f, 0.05f), q, 0.12f);
                        s.Bevel(MoonMat.HullWhite, P(0f, 1.25f) + o * 0.03f, new Vector3(0.72f, 1.32f, 0.03f), q, 0.08f);
                        MoonProps.Wheel(s, P(0f, 1.3f) + o * 0.09f, o, 0.14f);
                    }
                    else if (kind == 1)
                        for (int l = 0; l < 7; l++) s.Bevel(MoonMat.HullDark, P(0f, 1.7f + l * 0.09f), new Vector3(0.9f, 0.04f, 0.07f), q, 0.012f);
                    else if (kind == 2)
                    {
                        for (int l = 0; l < 3; l++) s.Tube(l == 1 ? MoonMat.SafetyAmber : MoonMat.Rubber, P(-w * 0.5f, 2.5f + l * 0.09f) + o * 0.03f, P(w * 0.5f, 2.5f + l * 0.09f) + o * 0.03f, 0.028f, 5);
                        s.Tube(MoonMat.Rubber, P(0.3f, 2.5f) + o * 0.03f, P(0.3f, 1.55f) + o * 0.03f, 0.028f, 5);
                        s.Bevel(MoonMat.HullDark, P(0.3f, 1.35f) + o * 0.03f, new Vector3(0.34f, 0.44f, 0.12f), q, 0.04f);
                        s.Bevel(MoonMat.LampCyan, P(0.3f, 1.45f) + o * 0.1f, new Vector3(0.14f, 0.04f, 0.01f), q, 0.004f);
                    }
                    else if (kind == 3)
                    {
                        s.Tube(MoonMat.RedPaint, P(-0.3f, 0.75f) + o * 0.06f, P(-0.3f, 1.3f) + o * 0.06f, 0.09f, 8);
                        s.Bevel(MoonMat.HullDark, P(-0.3f, 1.38f) + o * 0.06f, new Vector3(0.09f, 0.14f, 0.09f), q, 0.02f);
                    }
                    else if (kind == 4) MoonProps.Sign(s, P(0f, 1.95f), o, 1.1f, (i + (sg + 1)) % 6);
                    else
                        for (int l = 0; l < 3; l++) s.Bevel(MoonMat.HullWhite, P((l - 1) * 0.22f * w, 1.2f + 0.3f * (l % 2)), new Vector3(w * 0.19f, 0.55f, 0.04f), q, 0.02f);
                }
            }
            for (int i = 0; i <= n; i++)
            {
                Vector3 m = center + along * (-len * 0.5f + len * i / n);
                s.Bevel(MoonMat.HullDark, m, alongZ ? new Vector3(thick + 0.22f, size.y + 0.02f, 0.22f) : new Vector3(0.22f, size.y + 0.02f, thick + 0.22f), Id, 0.06f);
            }
        }

        public static void Build(MoonContext c, Transform home, MoonShape s)
        {
            float cx = MoonPlan.HangarCenterX, w = MoonPlan.HangarX1 - MoonPlan.HangarX0, l = MoonPlan.HangarZ1 - MoonPlan.HangarZ0;
            float h = MoonPlan.HangarHeight;
            var hg = MoonContext.Child(home, "HangarBay");

            c.Solid(hg, "Hangar_Floor", new Vector3(cx, -0.45f, 0f), new Vector3(w + 0.8f, 0.9f, l + 0.8f), Id, SurfaceType.Concrete, null, false);
            s.Bevel(MoonMat.Floor, new Vector3(cx, -0.06f, 0f), new Vector3(w + 0.8f, 0.14f, l + 0.8f), Id, 0.04f);
            // painted bay markings
            for (int sg = -1; sg <= 1; sg += 2)
            {
                s.Bevel(MoonMat.SafetyAmber, new Vector3(cx + sg * 4.4f, 0.012f, 0f), new Vector3(0.14f, 0.008f, 20f), Id, 0.003f);
                s.Bevel(MoonMat.SafetyAmber, new Vector3(cx, 0.012f, sg * 10f), new Vector3(8.94f, 0.008f, 0.14f), Id, 0.003f);
            }

            Wall(c, hg, s, "Hangar_WallE", new Vector3(MoonPlan.HangarX1, h * 0.5f, 0f), new Vector3(0.45f, h, l), MoonMat.HullWhite);
            Wall(c, hg, s, "Hangar_WallW_S", new Vector3(MoonPlan.HangarX0, h * 0.5f, -8.8f), new Vector3(0.45f, h, 12.4f), MoonMat.HullWhite);
            Wall(c, hg, s, "Hangar_WallW_N", new Vector3(MoonPlan.HangarX0, h * 0.5f, 8.8f), new Vector3(0.45f, h, 12.4f), MoonMat.HullWhite);
            Wall(c, hg, s, "Hangar_WallW_L", new Vector3(MoonPlan.HangarX0, 5.7f, 0f), new Vector3(0.45f, 5.4f, 5.2f), MoonMat.HullGrey);
            for (int end = -1; end <= 1; end += 2)
            {
                float z = end * 14.8f;
                Wall(c, hg, s, "Hangar_EndL", new Vector3(cx - 5.8f, h * 0.5f, z), new Vector3(7.4f, h, 0.45f), MoonMat.HullWhite);
                Wall(c, hg, s, "Hangar_EndR", new Vector3(cx + 5.8f, h * 0.5f, z), new Vector3(7.4f, h, 0.45f), MoonMat.HullWhite);
                Wall(c, hg, s, "Hangar_EndLin", new Vector3(cx, 5.7f, z), new Vector3(4.2f, 5.4f, 0.45f), MoonMat.HullGrey);
                // door frame, rolled-up door and signs
                for (int k = -1; k <= 1; k += 2) s.Bevel(MoonMat.HullDark, new Vector3(cx + k * 2.16f, 1.5f, z), new Vector3(0.34f, 3.0f, 0.75f), Id, 0.08f);
                s.Tube(MoonMat.HullGrey, new Vector3(cx - 2.3f, 3.38f, z + end * 0.3f), new Vector3(cx + 2.3f, 3.38f, z + end * 0.3f), 0.32f, 14);
                for (int face = -1; face <= 1; face += 2)
                {
                    Vector3 at = new Vector3(cx, 3.02f, z + face * 0.4f), rt = new Vector3(-face * 2.3f, 0f, 0f), up = Vector3.up * 0.1f;
                    s.Picture(MoonMat.Hazard, at - rt - up, at + rt - up, at + rt + up, at - rt + up, new Rect(0f, 0f, 14f, 0.6f));
                    MoonProps.Sign(s, new Vector3(cx, 4.3f, z + face * 0.3f), new Vector3(0f, 0f, face), 3.2f, face == end ? 6 : 1);
                }
            }
            Wheelhouse(c, s);

            // roof, trusses, lamps
            c.Solid(hg, "Hangar_Roof", new Vector3(cx, h, 0f), new Vector3(w + 1.0f, 0.45f, l + 1.0f), Id, SurfaceType.Metal, null, false);
            for (int i = 0; i < 6; i++)
                s.Bevel(MoonMat.HullGrey, new Vector3(cx, h + 0.05f, -l * 0.5f - 0.5f + (l + 1f) * (i + 0.5f) / 6f), new Vector3(w + 1.0f, 0.4f, (l + 1f) / 6f - 0.04f), Id, 0.1f);
            foreach (float z in new[] { -10f, -3.3f, 3.3f, 10f })
            {
                float top = h - 0.35f, bot = h - 1.0f, x0 = MoonPlan.HangarX0 + 0.3f, x1 = MoonPlan.HangarX1 - 0.3f;
                s.Tube(MoonMat.HullDark, new Vector3(x0, top, z), new Vector3(x1, top, z), 0.08f, 6);
                s.Tube(MoonMat.HullDark, new Vector3(x0, bot, z), new Vector3(x1, bot, z), 0.09f, 6);
                for (int i = 0; i <= 12; i++)
                {
                    float x = Mathf.Lerp(x0, x1, i / 12f), nx = Mathf.Lerp(x0, x1, (i + 1) / 12f);
                    s.Tube(MoonMat.HullDark, new Vector3(x, top, z), new Vector3(x, bot, z), 0.045f, 5);
                    if (i < 12) s.Tube(MoonMat.HullDark, new Vector3(x, i % 2 == 0 ? top : bot, z), new Vector3(nx, i % 2 == 0 ? bot : top, z), 0.04f, 5);
                }
                s.Bevel(MoonMat.HullDark, new Vector3(cx, bot - 0.14f, z), new Vector3(5.8f, 0.14f, 0.46f), Id, 0.04f);
                s.Bevel(MoonMat.LampCool, new Vector3(cx, bot - 0.215f, z), new Vector3(5.6f, 0.03f, 0.32f), Id, 0.008f);
            }
            s.Tube(MoonMat.HullWhite, new Vector3(36.3f, 6.2f, -14.5f), new Vector3(36.3f, 6.2f, 14.5f), 0.26f, 10);
            s.Tube(MoonMat.SafetyAmber, new Vector3(36.5f, 5.55f, -14.5f), new Vector3(36.5f, 5.55f, 14.5f), 0.09f, 8);
            s.Tube(MoonMat.HullGrey, new Vector3(36.5f, 5.2f, -14.5f), new Vector3(36.5f, 5.2f, 14.5f), 0.07f, 8);

            // gantry along the west wall
            c.Solid(hg, "Hangar_Gantry", new Vector3(20.1f, MoonPlan.HangarGantryY - 0.15f, 0f), new Vector3(3.2f, 0.3f, 18.0f), Id, SurfaceType.Metal, null, false);
            s.Bevel(MoonMat.Floor, new Vector3(20.1f, MoonPlan.HangarGantryY - 0.04f, 0f), new Vector3(3.2f, 0.09f, 18f), Id, 0.02f);
            for (int sg = -1; sg <= 1; sg += 2) s.Bevel(MoonMat.HullDark, new Vector3(20.1f + sg * 1.52f, 3.6f, 0f), new Vector3(0.14f, 0.26f, 18f), Id, 0.02f);
            for (int i = 0; i <= 12; i++) s.Bevel(MoonMat.HullGrey, new Vector3(20.1f, 3.6f, -9f + i * 1.5f), new Vector3(3.1f, 0.14f, 0.1f), Id, 0.02f);
            foreach (float z in new[] { -8.7f, -3.2f, 3.2f, 8.7f })
            {
                c.Solid(hg, "Gantry_Post", new Vector3(21.55f, 1.75f, z), new Vector3(0.24f, 3.5f, 0.24f), Id, SurfaceType.Metal, null, false);
                s.Tube(MoonMat.HullGrey, new Vector3(21.55f, 0f, z), new Vector3(21.55f, 3.6f, z), 0.11f, 8);
                s.Tube(MoonMat.HullGrey, new Vector3(21.55f, 2.6f, z), new Vector3(20.4f, 3.55f, z), 0.06f, 6);
                s.Bevel(MoonMat.HullDark, new Vector3(21.55f, 0.08f, z), new Vector3(0.42f, 0.14f, 0.42f), Id, 0.03f);
            }
            MoonProps.Rail(s, new Vector3(21.65f, 3.8f, -9f), new Vector3(21.65f, 3.8f, 1.0f));
            MoonProps.Rail(s, new Vector3(21.65f, 3.8f, 3.4f), new Vector3(21.65f, 3.8f, 9f));
            Stair(c, hg, s, new Vector3(20.1f, 0f, -13.6f), new Vector3(20.1f, MoonPlan.HangarGantryY, -9.0f), 1.8f);
            Stair(c, hg, s, new Vector3(20.1f, 0f, 13.6f), new Vector3(20.1f, MoonPlan.HangarGantryY, 9.0f), 1.8f);

            Lander(c, hg, s, new Vector3(cx + 0.9f, 0f, -2.6f), 20f);

            // workshop and stores
            MoonProps.SuitRack(c, hg, s, new Vector3(36.0f, 0f, -7.5f), -90f, 4);
            MoonProps.SuitRack(c, hg, s, new Vector3(36.0f, 0f, 7.0f), -90f, 3);
            MoonProps.Bench(c, hg, s, new Vector3(35.9f, 0f, -0.5f), -90f);
            MoonProps.Bench(c, hg, s, new Vector3(23.4f, 0f, -12.6f), 8f);
            MoonProps.Crates(c, hg, s, new Vector3(28.2f, 0f, 7.0f), 12f, 3);
            MoonProps.Crates(c, hg, s, new Vector3(32.4f, 0f, 5.2f), 80f, 2);
            MoonProps.Crates(c, hg, s, new Vector3(24.4f, 0f, 3.6f), -25f, 2);
            MoonProps.Crates(c, hg, s, new Vector3(33.8f, 0f, -11.6f), 40f, 3);
            MoonProps.Crates(c, hg, s, new Vector3(34.4f, 0f, 12.2f), 0f, 2);
            MoonProps.Crates(c, hg, s, new Vector3(24.2f, 0f, 9.8f), 65f, 1);
            Cart(c, hg, s, new Vector3(31.4f, 0f, 10.4f), 62f);
            for (int i = 0; i < 6; i++)
                MoonProps.Bottle(s, new Vector3(36.35f, 0f, 1.9f + i * 0.4f), 0.16f, 1.45f, i % 3 == 0 ? MoonMat.RedPaint : i % 3 == 1 ? MoonMat.HullWhite : MoonMat.SafetyAmber);
            s.Tube(MoonMat.HullGrey, new Vector3(36.5f, 1.0f, 1.7f), new Vector3(36.5f, 1.0f, 4.1f), 0.025f, 5);
            // cables on the floor
            s.Tube(MoonMat.Rubber, new[] { new Vector3(35.6f, 0.03f, -0.4f), new Vector3(33f, 0.03f, -0.9f), new Vector3(31.5f, 0.03f, -2.2f), new Vector3(30.3f, 0.03f, -2.4f) }, 0.035f, 6);
            s.Tube(MoonMat.SafetyAmber, new[] { new Vector3(36.4f, 0.03f, 6f), new Vector3(33.5f, 0.03f, 3.5f), new Vector3(33.2f, 0.03f, 0.4f), new Vector3(30.4f, 0.03f, -1.2f) }, 0.03f, 6);
        }

        // the lock wheel and control post beside the west door
        private static void Wheelhouse(MoonContext c, MoonShape s)
        {
            MoonProps.Sign(s, new Vector3(MoonPlan.HangarX0 - 0.45f, 4.0f, 6f), Vector3.left, 2.6f, 6);
            MoonProps.Sign(s, new Vector3(MoonPlan.HangarX1 - 0.45f, 4.2f, 0f), Vector3.left, 3.4f, 7);
            MoonProps.Wheel(s, new Vector3(MoonPlan.HangarX0 + 0.38f, 1.3f, 3.6f), Vector3.right, 0.26f);
            s.Bevel(MoonMat.HullDark, new Vector3(MoonPlan.HangarX0 + 0.34f, 1.4f, -3.5f), new Vector3(0.18f, 0.8f, 0.6f), Id, 0.04f);
            s.Picture(MoonMat.Screen, new Vector3(18.44f, 1.45f, -3.28f), new Vector3(18.44f, 1.45f, -3.72f), new Vector3(18.44f, 1.72f, -3.72f), new Vector3(18.44f, 1.72f, -3.28f), new Rect(0.5f, 0f, 0.5f, 1f));
        }

        // a small lander: gold-wrapped descent stage on four legs, cabin with windows on top
        internal static void Lander(MoonContext c, Transform home, MoonShape s, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 L(float x, float y, float z) => at + q * new Vector3(x, y, z);
            c.Solid(home, "Lander_Stage", L(0f, 1.6f, 0f), new Vector3(3.7f, 1.7f, 3.7f), q, SurfaceType.Metal, null, false);
            c.Solid(home, "Lander_StageTurned", L(0f, 1.6f, 0f), new Vector3(3.2f, 1.68f, 3.2f), q * Quaternion.Euler(0f, 45f, 0f), SurfaceType.Metal, null, false);
            c.Solid(home, "Lander_Cabin", L(0f, 3.55f, -0.1f), new Vector3(2.6f, 2.0f, 2.6f), q, SurfaceType.Metal, null, false);
            s.Lathe(MoonMat.FoilGold, at, q * Quaternion.Euler(0f, 22.5f, 0f), new[] {
                new Vector2(0.8f, 0.72f), new Vector2(2.05f, 0.82f), new Vector2(2.2f, 1.0f), new Vector2(2.2f, 2.3f), new Vector2(2.05f, 2.46f) }, 8);
            s.Lathe(MoonMat.HullGrey, at, q * Quaternion.Euler(0f, 22.5f, 0f), new[] { new Vector2(2.1f, 2.46f), new Vector2(0.1f, 2.56f) }, 8);
            s.Lathe(MoonMat.HullDark, at, q, new[] { new Vector2(0.8f, 0.16f), new Vector2(0.62f, 0.4f), new Vector2(0.36f, 0.62f), new Vector2(0.45f, 0.8f) }, 20);
            s.Lathe(MoonMat.HullWhite, L(0f, 2.5f, -0.1f), q * Quaternion.Euler(0f, 22.5f, 0f), new[] {
                new Vector2(1.2f, 0f), new Vector2(1.5f, 0.35f), new Vector2(1.5f, 1.55f), new Vector2(1.05f, 2.05f), new Vector2(0.45f, 2.2f), new Vector2(0.05f, 2.22f) }, 8);
            for (int i = 0; i < 8; i++)
            {
                var o = q * Quaternion.Euler(0f, i * 45f, 0f);
                Vector3 f = at + o * Vector3.forward * 2.05f;
                s.Bevel(MoonMat.HullDark, f + Vector3.up * 1.65f, new Vector3(0.07f, 1.4f, 0.07f), o, 0.02f);
                s.Bevel(MoonMat.HullGrey, f + Vector3.up * 2.42f, new Vector3(1.66f, 0.12f, 0.12f), o, 0.03f);
            }
            // windows and hatch
            for (int sg = -1; sg <= 1; sg += 2)
            {
                var o = q * Quaternion.Euler(0f, sg * 45f, 0f);
                Vector3 f = L(0f, 0f, -0.1f) + o * Vector3.forward * 1.4f + Vector3.up * 3.75f, rt = o * Vector3.right, fw = o * Vector3.forward;
                s.Bevel(MoonMat.HullDark, f, new Vector3(0.72f, 0.56f, 0.12f), o, 0.05f);
                Vector3 g = f + fw * 0.065f;
                s.Picture(MoonMat.Screen, g + rt * 0.27f - Vector3.up * 0.18f, g - rt * 0.27f - Vector3.up * 0.18f, g - rt * 0.17f + Vector3.up * 0.2f, g + rt * 0.17f + Vector3.up * 0.2f, new Rect(0.45f, 0.45f, 0.08f, 0.08f));
            }
            Vector3 hatch = L(0f, 3.35f, 1.31f);
            s.Bevel(MoonMat.HullGrey, hatch, new Vector3(0.86f, 1.15f, 0.14f), q, 0.06f);
            MoonProps.Wheel(s, hatch + q * Vector3.forward * 0.12f, q * Vector3.forward, 0.17f);
            MoonProps.Sign(s, L(0f, 4.15f, 1.34f), q * Vector3.forward, 1.0f, 3);
            // ladder
            for (int sg = -1; sg <= 1; sg += 2) s.Tube(MoonMat.HullGrey, L(sg * 0.3f, 0.3f, 2.62f), L(sg * 0.3f, 2.85f, 2.02f), 0.035f, 6);
            for (int i = 0; i < 9; i++) s.Tube(MoonMat.HullGrey, L(-0.3f, 0.45f + i * 0.28f, 2.59f - i * 0.066f), L(0.3f, 0.45f + i * 0.28f, 2.59f - i * 0.066f), 0.022f, 5);
            s.Bevel(MoonMat.Floor, L(0f, 2.62f, 1.75f), new Vector3(1.1f, 0.07f, 0.8f), q, 0.02f);
            // legs
            for (int i = 0; i < 4; i++)
            {
                var o = q * Quaternion.Euler(0f, 45f + i * 90f, 0f);
                Vector3 foot = at + o * Vector3.forward * 3.1f, hip = at + o * Vector3.forward * 2.15f + Vector3.up * 2.2f;
                c.Solid(home, "Lander_Leg", (foot + hip) * 0.5f, new Vector3(0.24f, 0.24f, Vector3.Distance(foot, hip)), Quaternion.LookRotation(hip - foot), SurfaceType.Metal, null, false);
                s.Tube(MoonMat.HullWhite, foot + Vector3.up * 0.14f, hip, 0.1f, 8);
                s.Tube(MoonMat.FoilGold, Vector3.Lerp(foot, hip, 0.5f), hip, 0.14f, 8);
                for (int sg = -1; sg <= 1; sg += 2)
                    s.Tube(MoonMat.HullGrey, Vector3.Lerp(foot, hip, 0.35f), at + o * Quaternion.Euler(0f, sg * 26f, 0f) * Vector3.forward * 2.0f + Vector3.up * 1.05f, 0.05f, 6);
                s.Lathe(MoonMat.HullGrey, foot, Id, new[] { new Vector2(0.45f, 0f), new Vector2(0.42f, 0.09f), new Vector2(0.14f, 0.18f) }, 14);
                // thruster quads and tanks
                Vector3 r = at + o * Vector3.forward * 1.55f + Vector3.up * 3.3f;
                s.Bevel(MoonMat.HullGrey, r, new Vector3(0.22f, 0.3f, 0.3f), o, 0.05f);
                foreach (var d in new[] { Vector3.up, Vector3.down, o * Vector3.right, o * Vector3.left })
                    s.Lathe(MoonMat.HullDark, r + d * 0.14f, Quaternion.FromToRotation(Vector3.up, d), new[] { new Vector2(0.045f, 0f), new Vector2(0.09f, 0.17f) }, 8);
            }
            // dish and whip aerials
            Vector3 mast = L(0.6f, 4.65f, -0.6f);
            s.Tube(MoonMat.HullGrey, mast - Vector3.up * 0.3f, mast + Vector3.up * 0.55f, 0.035f, 6);
            s.Lathe(MoonMat.HullWhite, mast + Vector3.up * 0.55f, q * Quaternion.Euler(50f, 140f, 0f), new[] { new Vector2(0.03f, 0f), new Vector2(0.28f, 0.06f), new Vector2(0.46f, 0.18f) }, 16);
            s.Tube(MoonMat.HullGrey, L(-0.7f, 4.6f, -0.3f), L(-0.95f, 5.7f, -0.35f), 0.012f, 4);
        }

        private static void Cart(MoonContext c, Transform home, MoonShape s, Vector3 at, float yaw)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 L(float x, float y, float z) => at + q * new Vector3(x, y, z);
            c.Solid(home, "Cart", L(0f, 0.75f, 0f), new Vector3(1.5f, 1.2f, 2.6f), q, SurfaceType.Metal, null, false);
            s.Bevel(MoonMat.SafetyAmber, L(0f, 0.55f, 0f), new Vector3(1.5f, 0.34f, 2.6f), q, 0.09f);
            MoonProps.Case(s, L(0f, 0.72f, -0.5f), new Vector3(1.2f, 0.62f, 1.3f), yaw, MoonMat.HullWhite);
            s.Bevel(MoonMat.HullDark, L(0f, 1.0f, 0.9f), new Vector3(1.3f, 0.6f, 0.5f), q, 0.14f);
            for (int sg = -1; sg <= 1; sg += 2)
                for (int k = -1; k <= 1; k += 2)
                    s.Tube(MoonMat.Rubber, L(sg * 0.66f, 0.3f, k * 0.9f), L(sg * 0.88f, 0.3f, k * 0.9f), 0.3f, 14);
        }

        public static void Stair(MoonContext c, Transform parent, MoonShape s, Vector3 foot, Vector3 head, float width)
        {
            const float Thick = 0.26f;
            Vector3 run = head - foot;
            float len = run.magnitude;
            var turn = Quaternion.LookRotation(run.normalized, Vector3.Cross(run, Vector3.Cross(Vector3.up, run)).normalized);
            Vector3 mid = (foot + head) * 0.5f - turn * Vector3.up * (Thick * 0.5f);
            c.Solid(parent, "StairRamp", mid, new Vector3(width, Thick, len), turn, SurfaceType.Metal, null, false);

            int steps = Mathf.Max(4, Mathf.RoundToInt(Mathf.Abs(run.y) / 0.22f));
            Vector3 flat = new Vector3(run.x, 0f, run.z);
            var level = Quaternion.LookRotation(flat.normalized);
            float going = flat.magnitude / steps, rise = run.y / steps;
            for (int i = 0; i < steps; i++)
                s.Bevel(MoonMat.Floor, foot + flat.normalized * (going * (i + 0.5f)) + Vector3.up * (rise * (i + 0.5f)),
                    new Vector3(width - 0.08f, 0.06f, going + 0.04f), level, 0.015f);

            Vector3 side = Vector3.Cross(Vector3.up, flat.normalized);
            foreach (float sg in new[] { -1f, 1f })
            {
                Vector3 off = side * (sg * (width * 0.5f));
                s.Bevel(MoonMat.HullDark, (foot + head) * 0.5f + off - Vector3.up * 0.1f, new Vector3(0.09f, 0.26f, len), turn, 0.02f);
                MoonProps.Rail(s, foot + off, head + off);
                var rail = new GameObject("Clip_StairRail");
                rail.transform.SetParent(parent, false);
                rail.transform.SetPositionAndRotation(mid + off + Vector3.up * 0.65f, turn);
                rail.layer = LR2Layers.PlayerClip;
                rail.AddComponent<BoxCollider>().size = new Vector3(0.08f, 1.3f, len);
            }
        }
    }
}
