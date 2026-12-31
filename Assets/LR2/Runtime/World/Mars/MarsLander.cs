using LR2.Combat;
using UnityEngine;

namespace LR2.World.Mars
{
    public static partial class MarsStructures
    {
        /// <summary>The cargo lander that came down hard: torn skin over its ribs, crumpled foil, burnt bells, its load thrown about.</summary>
        private static void BuildCrashedLander(MarsContext c, Transform home, MarsShape s)
        {
            var root = MarsContext.Child(home, "CrashedLander");
            root.position = MarsPlan.LanderCenter + Vector3.up * 1.1f;
            root.rotation = Quaternion.Euler(MarsPlan.LanderPitch, MarsPlan.LanderYaw, -8f);
            Quaternion rot = root.rotation;
            Vector3 pos = root.position;
            Vector3 L(float x, float y, float z) => pos + rot * new Vector3(x, y, z);
            var rng = c.Rng("lander");
            float R() => (float)rng.NextDouble();

            c.Solid(root, "Lander_Floor", L(0f, -0.7f, 0f), new Vector3(4.6f, 0.45f, 7.6f), rot, SurfaceType.Metal, null);
            s.Bevel(MarsMat.DarkSteel, L(0f, -0.72f, 0f), new Vector3(4.55f, 0.4f, 7.55f), rot, 0.14f);
            for (float z = -3.5f; z < 3.6f; z += 0.5f) s.Bevel(MarsMat.RustMetal, L(0f, -0.46f, z), new Vector3(3.9f, 0.05f, 0.3f), rot, 0.012f);

            for (int side = -1; side <= 1; side += 2)
            {
                var wr = rot * Quaternion.Euler(0f, 0f, side * 14f);
                Vector3 wc = L(side * 2.35f, 0.9f, 0f);
                c.Solid(root, "Lander_Wall", wc, new Vector3(0.3f, 3.1f, 7f), wr, SurfaceType.Metal, null);
                // ribs inside, skin outside in plates, some torn away or bent out
                for (float z = -3.45f; z <= 3.5f; z += 1.15f)
                {
                    s.Bevel(MarsMat.DarkSteel, wc + wr * new Vector3(0f, 0f, z), new Vector3(0.2f, 3.15f, 0.12f), wr, 0.03f);
                    s.Cable(MarsMat.Rubber, wc + wr * new Vector3(-side * 0.13f, 1.2f, z), wc + wr * new Vector3(-side * 0.13f, 1f, z + 1.15f), 0.3f, 0.02f);
                }
                for (float y = -1f; y <= 1.1f; y += 1f)
                    s.Bevel(MarsMat.DarkSteel, wc + wr * new Vector3(0f, y, 0f), new Vector3(0.14f, 0.09f, 7f), wr, 0.02f);
                for (int i = 0; i < 6; i++)
                    for (int j = 0; j < 3; j++)
                    {
                        float z = -2.875f + i * 1.15f, y = -1.02f + j * 1.03f;
                        bool torn = (i == 3 && j == 2 && side > 0) || (i == 1 && j == 2 && side < 0) || (i == 5 && j > 0);
                        var at = wc + wr * new Vector3(side * 0.13f, y, z);
                        if (torn)
                        {
                            var bent = wr * Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(side * (35f + R() * 40f), 0f, R() * 20f - 10f);
                            s.Plate(MarsMat.LanderHull, at + wr * new Vector3(side * 0.3f, -0.45f, 0f), bent, 0.035f,
                                new(-0.55f, -0.1f), new(0.5f, -0.15f), new(0.42f, 0.35f + R() * 0.4f), new(0.12f, 0.2f), new(-0.05f, 0.5f + R() * 0.3f), new(-0.35f, 0.25f));
                            continue;
                        }
                        s.Bevel(MarsMat.LanderHull, at, new Vector3(0.07f, 0.99f, 1.11f), wr, 0.025f);
                        if ((i + j) % 4 == 1) s.Bevel(MarsMat.PaintRust, at + wr * new Vector3(side * 0.045f, 0f, 0f), new Vector3(0.02f, 0.22f, 1.11f), wr, 0.004f);
                        if (R() < 0.35f) MarsScatter.Pock(s, at + wr * new Vector3(side * 0.038f, R() * 0.6f - 0.3f, R() * 0.6f - 0.3f), wr * Vector3.right * side, 0.03f);
                        if (i == 2 && j == 1)
                        {
                            s.Lathe(MarsMat.DarkSteel, at + wr * new Vector3(side * 0.03f, 0f, 0f), wr * Quaternion.Euler(0f, 0f, -side * 90f), 20, new(0.4f, 0f), new(0.4f, 0.08f), new(0.3f, 0.1f), new(0.3f, 0.04f));
                            s.Lathe(MarsMat.GlassDirty, at + wr * new Vector3(side * 0.08f, 0f, 0f), wr * Quaternion.Euler(0f, 0f, -side * 90f), 20, new(0.3f, 0f), new(0f, 0.03f));
                        }
                    }
                // crumpled gold blanket along the foot
                Vector3 F(int i, int j)
                {
                    float z = -3.4f + i * 0.34f;
                    var p = new Vector3(side * (2.55f + 0.14f * MarsRocks.Noise3(new Vector3(i * 0.9f, j * 1.3f, side)) + j * -0.07f), -0.85f + j * 0.24f, z);
                    return pos + rot * p;
                }
                for (int i = 0; i < 20; i++)
                    for (int j = 0; j < 3; j++)
                        s.Face(MarsMat.LanderGold, F(i, j), F(i + 1, j), F(i + 1, j + 1), F(i, j + 1), rot * new Vector3(side, 0f, 0f));
            }

            c.Solid(root, "Lander_Roof", L(0f, 2.55f, -0.6f), new Vector3(4.1f, 0.45f, 5.2f), rot, SurfaceType.Metal, null);
            s.Bevel(MarsMat.LanderHull, L(0f, 2.55f, -1.2f), new Vector3(4.1f, 0.35f, 4f), rot, 0.14f);
            for (float z = 1f; z <= 2f; z += 0.5f) s.Bevel(MarsMat.DarkSteel, L(0f, 2.5f, z), new Vector3(4f, 0.14f, 0.1f), rot, 0.03f);
            for (int i = -1; i <= 1; i++)
                s.Lathe(MarsMat.PaintWhite, L(i * 1.1f, 2.7f, -1.4f), rot, 18, new(0.5f, 0f), new(0.46f, 0.3f), new(0.3f, 0.48f), new(0f, 0.55f));
            s.Lathe(MarsMat.LanderGold, L(0f, 0.7f, -3.55f), rot * Quaternion.Euler(-90f, 0f, 0f), 8, new(2.15f, 0f), new(1.8f, 0.6f), new(0.95f, 1.45f), new(0.6f, 1.6f), new(0f, 1.62f));
            s.Lathe(MarsMat.DarkSteel, L(0f, 0.7f, -3.55f), rot * Quaternion.Euler(-90f, 0f, 0f), 8, new(2.18f, -0.08f), new(2.2f, 0.08f));
            for (int k = -1; k <= 1; k += 2)
            {
                var bell = rot * Quaternion.Euler(90f, 0f, 0f);
                s.Lathe(MarsMat.Char, L(k * 1.3f, 0.3f, 3.7f), bell, 24, new(0.3f, 0f), new(0.42f, 0.2f), new(0.34f, 0.35f), new(0.6f, 0.7f), new(0.88f, 1.15f), new(1.05f, 1.55f),
                    new(0.98f, 1.55f), new(0.55f, 0.75f), new(0.3f, 0.35f), new(0f, 0.3f));
                for (int i = 0; i < 4; i++) s.Lathe(MarsMat.RustMetal, L(k * 1.3f, 0.3f, 4.45f + i * 0.2f), bell, 24, new(0.66f + i * 0.11f, -0.025f), new(0.7f + i * 0.11f, 0f), new(0.66f + i * 0.11f, 0.025f));
            }

            foreach (var leg in new[] { new Vector3(-2.2f, -0.5f, -2.5f), new Vector3(2.2f, -0.5f, -2.5f), new Vector3(-2.2f, -0.5f, 2.5f), new Vector3(2.2f, -0.5f, 2.5f) })
            {
                Vector3 hip = pos + rot * leg;
                Vector3 foot = hip + rot * new Vector3(Mathf.Sign(leg.x) * 2.3f, -1.9f, Mathf.Sign(leg.z) * 1f);
                foot.y = Mathf.Max(foot.y, MarsPlan.GroundY(foot.x, foot.z) + 0.1f);
                Vector3 knee = Vector3.Lerp(hip, foot, 0.55f) + Vector3.up * 0.25f;
                s.Tube(MarsMat.LanderHull, 0.15f, 12, hip, knee);
                s.Tube(MarsMat.DarkSteel, 0.1f, 10, knee, foot);
                s.Tube(MarsMat.DarkSteel, 0.06f, 8, hip + rot * new Vector3(0f, 1.3f, 0f), knee);
                s.Lathe(MarsMat.LanderGold, foot, Quaternion.Euler(leg.z * 4f, 0f, leg.x * 4f), 20, new(0f, -0.14f), new(0.66f, -0.1f), new(0.6f, 0.02f), new(0.2f, 0.14f), new(0f, 0.16f));
                MarsScatter.Drift(s, new Vector3(foot.x, MarsPlan.GroundY(foot.x, foot.z), foot.z), 1f, 1.2f, 0.26f, R() * 90f);
            }

            // the solar wing, snapped and half buried
            Vector3 wingAt = MarsPlan.LanderCenter + new Vector3(5.6f, 0.9f, -1.8f);
            Quaternion wingRot = Quaternion.Euler(26f, 44f, -19f);
            c.Solid(root, "Lander_SolarWing", wingAt, new Vector3(5.4f, 0.14f, 2.2f), wingRot, SurfaceType.Metal, null);
            for (int i = 0; i < 4; i++)
            {
                var at = wingAt + wingRot * new Vector3(-2.02f + i * 1.35f, 0f, 0f);
                var q = wingRot * Quaternion.Euler(0f, 0f, i == 3 ? -14f : 0f);
                s.Bevel(MarsMat.SolarCell, at, new Vector3(1.28f, 0.05f, 2.12f), q, 0.008f);
                for (int k = -1; k <= 1; k += 2)
                {
                    s.Bevel(MarsMat.PaintWhite, at + q * new Vector3(k * 0.65f, 0f, 0f), new Vector3(0.06f, 0.09f, 2.2f), q, 0.015f);
                    s.Bevel(MarsMat.PaintWhite, at + q * new Vector3(0f, 0f, k * 1.08f), new Vector3(1.32f, 0.09f, 0.06f), q, 0.015f);
                }
            }

            var pods = new[] { new Vector2(-6.2f, 10.5f), new Vector2(4.8f, 17.5f), new Vector2(-5.5f, 18.2f) };
            for (int i = 0; i < pods.Length; i++)
                MarsMachines.Pod(c, root, s, new MarsSpot(pods[i].x, pods[i].y, 18f + i * 47f), i == 1 ? MarsMat.PaintRust : MarsMat.LanderHull);

            // thrown parts and the furrow it ploughed
            for (int i = 0; i < 90; i++)
            {
                float a = R() * 6.283f, d = 3.5f + R() * R() * 11f;
                float x = -1f + Mathf.Cos(a) * d, z = 13f + Mathf.Sin(a) * d * 0.8f;
                if (!MarsScatter.Free(x, z, 0f)) continue;
                var at = new Vector3(x, MarsPlan.GroundY(x, z) + 0.03f, z);
                float w = 0.08f + R() * R() * 0.7f;
                var mat = i % 5 == 0 ? MarsMat.LanderGold : i % 3 == 0 ? MarsMat.DarkSteel : MarsMat.LanderHull;
                if (i % 7 == 3) s.Tube(MarsMat.DarkSteel, 0.035f, 6, at, at + new Vector3(R() - 0.5f, 0.05f + R() * 0.2f, R() - 0.5f) * 1.6f);
                else s.Plate(mat, at, Quaternion.Euler(65f + R() * 50f, R() * 360f, R() * 20f), 0.03f,
                    new(-w, -w * 0.4f), new(w * 0.5f, -w * 0.6f), new(w, 0f), new(w * 0.3f, w * 0.3f), new(-w * 0.1f, w * 0.8f), new(-w * 0.7f, w * 0.2f));
            }
            var tank = MarsPlan.OnGround(4.5f, 8.2f, 0.45f);
            s.Lathe(MarsMat.LanderGold, tank, Quaternion.Euler(70f, 30f, 0f), 18, new(0f, -0.6f), new(0.45f, -0.4f), new(0.6f, 0f), new(0.45f, 0.42f), new(0f, 0.6f));
            var back = Quaternion.Euler(0f, MarsPlan.LanderYaw, 0f) * Vector3.forward;
            Vector3 side2 = Vector3.Cross(Vector3.up, back);
            for (float d = 5f; d < 17f; d += 0.8f)
                for (int k = -1; k <= 1; k += 2)
                {
                    Vector3 p = MarsPlan.LanderCenter + back * d + side2 * (k * (2.1f - d * 0.05f));
                    float r = 0.2f + R() * 0.35f * (1f - d / 24f);
                    if (!MarsScatter.Free(p.x, p.z, 0.2f)) continue;
                    p.y = MarsPlan.GroundY(p.x, p.z);
                    MarsScatter.Drift(s, p, 0.75f, 0.9f, 0.3f * (1f - d / 20f), MarsPlan.LanderYaw);
                    MarsRocks.Add(s, 1, rng.Next(7), p + Vector3.up * r * 0.4f, new Vector3(r, r * 0.7f, r), Quaternion.Euler(R() * 40f, R() * 360f, 0f), MarsMat.RegolithDark, false);
                }
        }
    }
}
