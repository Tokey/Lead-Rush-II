using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>
    /// The sky line of stone: eroded mesas and buttes on their talus, two rocky ridges far out, and outcrops of bedded rock in the dunes
    /// round the field. All of it is only seen (the player clip stands before it).
    /// </summary>
    public static class DesertLandHorizon
    {
        /// <summary>Shapes the stone of the sky line (plain arithmetic, fit for a worker); what comes back makes the objects.</summary>
        public static System.Action<DesertContext, Transform> Shape(DesertContext c)
        {
            var strata = new LandMesh[12];
            for (int i = 0; i < strata.Length; i++) strata[i] = new LandMesh();
            var scree = new LandMesh();
            var rng = c.Rng("land mesas");
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            LandMesh Sector(float x, float z) => strata[(x >= 0f ? 1 : 0) + (z >= 0f ? 2 : 0)];

            // x, z, radius, height, long side
            float[,] mesas =
            {
                { -235f, 55f, 38f, 46f, 1.5f }, { -300f, -150f, 55f, 60f, 1.2f }, { -130f, -265f, 34f, 40f, 1.9f }, { 70f, -325f, 66f, 62f, 1.3f },
                { 250f, -235f, 40f, 42f, 1.6f }, { 385f, 40f, 62f, 66f, 1.4f }, { 250f, 270f, 46f, 50f, 1.2f }, { 25f, 330f, 70f, 64f, 1.5f },
                { -225f, 245f, 42f, 44f, 1.1f }, { -385f, 90f, 66f, 80f, 1.4f }, { 330f, -110f, 30f, 36f, 2.1f }, { -60f, 420f, 60f, 76f, 1.1f },
                // buttes and spires nearer in
                { -185f, -75f, 12f, 27f, 1.3f }, { -168f, 128f, 17f, 31f, 1.6f }, { 45f, -178f, 13f, 22f, 1.8f }, { -66f, 190f, 15f, 25f, 1.2f },
                { 148f, -138f, 9f, 20f, 1.1f }, { 96f, 168f, 7f, 27f, 1f }, { -196f, -96f, 4.5f, 33f, 1f }, { 118f, 150f, 12f, 16f, 1.7f },
            };
            for (int i = 0; i < mesas.GetLength(0); i++)
            {
                float x = mesas[i, 0], z = mesas[i, 1];
                Mesa(strata[(x >= 0f ? 1 : 0) + (z >= 0f ? 2 : 0) + 4 * (i % 3)], scree, new Vector3(x, DesertPlan.GroundY(x, z) - 1.5f, z), mesas[i, 2], mesas[i, 3], mesas[i, 4], R(0f, 180f), 900 + i * 7, rng, (i * 2 + i / 3) % 3);
            }
            Ridge(strata[2], 96f, 196f, 395f, 44f, 61);
            Ridge(strata[0], 196f, 250f, 430f, 34f, 62);
            Ridge(strata[1], 296f, 344f, 405f, 30f, 63);

            var outcrops = Outcrops(c);
            return (ctx, home) =>
            {
                for (int i = 0; i < strata.Length; i++) strata[i].Make(ctx, home, "Far_Mesas_" + i, DesertLandMats.StrataTint(ctx, i / 4), false, false);
                scree.Make(ctx, home, "Far_Scree", DesertLandMats.Rock(ctx, true), false, false);
                outcrops(ctx, home);
            };
        }

        private static void Mesa(LandMesh m, LandMesh scree, Vector3 at, float radius, float height, float longSide, float yaw, int seed, System.Random rng, int profile)
        {
            const int Sides = 104;
            var q = Quaternion.Euler(0f, yaw, 0f);
            // the outline: bays and capes, narrow gullies cut into them
            var outline = new float[Sides];
            var gully = new float[Sides];
            for (int i = 0; i < Sides; i++)
            {
                float a = i * Mathf.PI * 2f / Sides, cx = Mathf.Cos(a) * 2.3f + seed % 31, cz = Mathf.Sin(a) * 2.3f;
                // broad bays, then ribs and clefts a few metres wide, so no face stands as one flat slab
                float rib = Mathf.Abs(LandNoise.Value(cx * 7.3f, cz * 7.3f, seed + 5) - 0.5f) + 0.5f * Mathf.Abs(LandNoise.Value(cx * 15.7f, cz * 15.7f, seed + 6) - 0.5f);
                outline[i] = 0.64f + 0.66f * LandNoise.Fbm(cx, cz, seed) + 0.2f * rib;
                gully[i] = LandNoise.Step(0.52f, 0.8f, LandNoise.Value(cx * 4.1f, cz * 4.1f, seed + 3));
            }
            // share of the height, share of the radius, how deep the gullies cut here
            float[,] shape =
            {
                { -0.05f, 2.05f, 0.00f }, { 0.07f, 1.75f, 0.07f }, { 0.20f, 1.42f, 0.14f }, { 0.34f, 1.18f, 0.17f }, { 0.43f, 1.04f, 0.10f },
                { 0.45f, 0.99f, 0.17f }, { 0.60f, 0.955f, 0.19f }, { 0.615f, 0.90f, 0.10f }, { 0.64f, 0.885f, 0.12f }, { 0.80f, 0.865f, 0.17f },
                { 0.815f, 0.81f, 0.06f }, { 0.84f, 0.80f, 0.08f }, { 0.97f, 0.785f, 0.13f }, { 1.00f, 0.73f, 0.10f },
            };
            // 0 stepped table, 1 sheer butte standing on a short apron, 2 worn cone with a small cap
            if (profile == 1)
                shape = new float[,] { { -0.05f, 1.7f, 0f }, { 0.12f, 1.35f, 0.08f }, { 0.24f, 0.98f, 0.20f }, { 0.50f, 0.93f, 0.26f }, { 0.52f, 0.84f, 0.10f }, { 0.74f, 0.81f, 0.22f }, { 0.93f, 0.80f, 0.24f }, { 0.95f, 0.70f, 0.08f }, { 1.02f, 0.62f, 0.05f } };
            else if (profile == 2)
                shape = new float[,] { { -0.05f, 2.4f, 0f }, { 0.10f, 1.9f, 0.10f }, { 0.28f, 1.38f, 0.20f }, { 0.46f, 1.02f, 0.24f }, { 0.48f, 0.82f, 0.08f }, { 0.62f, 0.66f, 0.14f }, { 0.64f, 0.52f, 0.05f }, { 0.82f, 0.46f, 0.12f }, { 0.84f, 0.34f, 0.04f }, { 0.92f, 0.20f, 0.02f } };
            int rings = shape.GetLength(0);
            var p = new Vector3[rings, Sides + 1];
            float round = Mathf.PI * 2f * radius * Mathf.Sqrt(longSide);
            for (int r = 0; r < rings; r++)
                for (int i = 0; i <= Sides; i++)
                {
                    int s = i % Sides;
                    float a = i * Mathf.PI * 2f / Sides;
                    float jag = (LandNoise.Value(s * 0.45f, r * 1.3f + seed, 141) - 0.5f) * 0.13f + (LandNoise.Value(s * 1.7f, r * 2.9f + seed, 144) - 0.5f) * 0.05f;
                    float k = shape[r, 1] * (outline[s] + jag) - gully[s] * shape[r, 2];
                    float y = shape[r, 0] * height + (r > 0 ? (LandNoise.Value(s * 0.135f + seed, r * 0.5f, 142) - 0.5f) * height * 0.09f : 0f);
                    if (r >= rings - 2) y -= LandNoise.Value(s * 0.08f + seed, 3f, 143) * height * 0.17f + LandNoise.Value(s * 0.5f + seed, 5f, 145) * height * 0.06f;
                    p[r, i] = at + q * new Vector3(Mathf.Cos(a) * radius * k * longSide, y, Mathf.Sin(a) * radius * k);
                }
            Vector2 U(int r, int i) => new Vector2(i / (float)Sides * Mathf.Max(1f, Mathf.Round(round / 60f)), (p[r, i].y - at.y) / 80f + seed * 0.13f);
            for (int r = 0; r + 1 < rings; r++)
                for (int i = 0; i < Sides; i++)
                    m.Quad(p[r, i], p[r + 1, i], p[r + 1, i + 1], p[r, i + 1], U(r, i), U(r + 1, i), U(r + 1, i + 1), U(r, i + 1));
            Vector3 mid = Vector3.zero;
            for (int i = 0; i < Sides; i++) mid += p[rings - 1, i];
            mid = mid / Sides + Vector3.up * height * 0.03f;
            for (int i = 0; i < Sides; i++) m.Tri(mid, p[rings - 1, i + 1], p[rings - 1, i]);
            // blocks that came down lie on the talus
            for (int i = 0; i < 44; i++)
            {
                int s = rng.Next(Sides), r = 1 + rng.Next(i < 24 ? 2 : 3);
                float size = radius * (0.025f + 0.07f * (float)rng.NextDouble() * (float)rng.NextDouble()) * (4 - r) * 0.6f;
                scree.Boulder(p[r, s] + Vector3.up * size * 0.2f, new Vector3(size, size * 0.75f, size * 1.2f), Quaternion.Euler(rng.Next(-20, 20), rng.Next(360), rng.Next(-20, 20)), seed + i, 0);
            }
        }

        /// <summary>A long saw tooth ridge on an arc round the field (compass as in the maths: 0 east, 90 north).</summary>
        private static void Ridge(LandMesh m, float from, float to, float far, float height, int seed)
        {
            const int Steps = 80;
            var p = new Vector3[5, Steps + 1];
            for (int i = 0; i <= Steps; i++)
            {
                float t = i / (float)Steps, a = Mathf.Lerp(from, to, t) * Mathf.Deg2Rad;
                float ends = Mathf.Min(1f, Mathf.Min(t, 1f - t) * 6f);
                float crest = height * ends * (0.35f + 0.65f * LandNoise.Fbm(t * 9f, seed, seed)) + height * ends * 0.35f * Mathf.Abs(LandNoise.Value(t * 37f, seed, seed + 1) - 0.5f);
                float wander = (LandNoise.Value(t * 13f, seed, seed + 2) - 0.5f) * 40f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float[] back = { -48f, -22f, -6f, 0f, 30f }, up = { -0.1f, 0.34f, 0.62f, 1f, -0.1f };
                for (int r = 0; r < 5; r++)
                {
                    Vector3 q = dir * (far + wander + back[r] + (LandNoise.Value(t * 61f, r * 3.1f, seed + 3) - 0.5f) * 14f);
                    float gy = DesertPlan.GroundY(q.x, q.z);
                    float y = gy + up[r] * crest * (r == 1 || r == 2 ? 0.75f + 0.5f * LandNoise.Value(t * 47f, r, seed + 4) : 1f) - (r == 0 || r == 4 ? 3f : 0f);
                    p[r, i] = new Vector3(q.x, y, q.z);
                }
            }
            Vector2 U(int r, int i) => new Vector2(i * 0.09f, p[r, i].y / 80f);
            for (int r = 0; r < 4; r++)
                for (int i = 0; i < Steps; i++)
                    // the angle rises: seen from the field the next step stands to the left
                    m.Quad(p[r, i + 1], p[r + 1, i + 1], p[r + 1, i], p[r, i], U(r, i + 1), U(r + 1, i + 1), U(r + 1, i), U(r, i));
        }

        /// <summary>Heaps of bedded rock in the sand all round, the nearest a few metres past the clip.</summary>
        private static System.Action<DesertContext, Transform> Outcrops(DesertContext c)
        {
            var rng = c.Rng("land outcrops");
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var rock = new[] { new LandMesh(), new LandMesh(), new LandMesh(), new LandMesh() };
            var banks = new LandMesh();
            // x, z, size
            float[,] at =
            {
                { 57f, -36f, 1.1f }, { 60f, 8f, 0.8f }, { 56f, 43f, 1.2f }, { 78f, -8f, 1.7f }, { 92f, 62f, 2.4f }, { 70f, -68f, 2.0f },
                { 18f, -56f, 0.9f }, { -30f, -57f, 1.2f }, { -18f, -74f, 2.0f }, { 48f, -92f, 2.6f }, { -52f, -82f, 1.8f },
                { -40f, 92f, 1.4f }, { 14f, 57f, 0.8f }, { 46f, 74f, 2.2f }, { -44f, 80f, 2.3f }, { -8f, 98f, 1.6f },
                { -54f, 60f, 1.1f }, { -55f, -61f, 1.0f }, { 104f, -40f, 2.2f }, { 130f, 92f, 3.0f }, { -90f, 96f, 2.8f }, { -96f, -90f, 3.1f },
            };
            for (int i = 0; i < at.GetLength(0); i++)
            {
                float x = at[i, 0], z = at[i, 1], s = at[i, 2];
                var m = rock[(x >= 0f ? 1 : 0) + (z >= 0f ? 2 : 0)];
                float yaw = R(0f, 180f);
                int blocks = 3 + rng.Next(2);
                // sand banked against the foot
                for (int b = 0; b < 3; b++)
                {
                    float sx = x + R(-3f, 3f) * s, sz = z + R(-2.5f, 2.5f) * s;
                    if (Mathf.Abs(sx) < 53f && Mathf.Abs(sz) < 49f) continue;
                    banks.Boulder(new Vector3(sx, DesertPlan.GroundY(sx, sz) - 0.25f * s, sz), new Vector3(R(3f, 5f), 0.85f, R(2f, 3.4f)) * s, Quaternion.Euler(0f, R(0f, 360f), 0f), rng.Next(1, 9000), 1);
                }
                for (int b = 0; b < blocks; b++)
                {
                    float big = s * (b == 0 ? 1f : R(0.35f, 0.7f));
                    float ox = b == 0 ? 0f : R(-3.6f, 3.6f) * s, oz = b == 0 ? 0f : R(-2.6f, 2.6f) * s;
                    float gy = DesertPlan.GroundY(x + ox, z + oz);
                    if (b > 0 && b % 2 == 0)
                        m.Boulder(new Vector3(x + ox, gy + 0.7f * big, z + oz), new Vector3(R(1.6f, 2.8f), R(1.4f, 2.6f), R(1.4f, 2.4f)) * big, Quaternion.Euler(R(-30f, 30f), R(0f, 360f), R(-30f, 30f)), rng.Next(1, 9000), 2);
                    else
                        m.Slab(new Vector3(x + ox, gy - 0.6f * big, z + oz), new Vector3(R(2.6f, 5.6f), R(1.6f, 4.6f), R(1.8f, 3.8f)) * big,
                            Quaternion.Euler(R(-16f, 16f), yaw + R(-70f, 70f), R(-24f, 24f)), rng.Next(1, 9000), 2 + rng.Next(4));
                }
                for (int b = 0; b < 9; b++)
                {
                    float sx = x + R(-5f, 5f) * s, sz = z + R(-4f, 4f) * s, size = R(0.12f, 0.55f) * s;
                    if (Mathf.Abs(sx) < 49.5f && Mathf.Abs(sz) < 45.5f) continue;
                    m.Boulder(new Vector3(sx, DesertPlan.GroundY(sx, sz) + size * 0.2f, sz), new Vector3(size, size * 0.7f, size * 1.2f), Quaternion.Euler(R(-20f, 20f), R(0f, 360f), R(-20f, 20f)), rng.Next(1, 9000), size > 0.7f ? 1 : 0);
                }
            }
            return (ctx, home) =>
            {
                for (int i = 0; i < 4; i++) rock[i].Make(ctx, home, "Far_Outcrops_" + i, DesertLandMats.Rock(ctx, i == 1 || i == 2), false, false);
                banks.Make(ctx, home, "Far_Banks", ctx.Mat(DesertMat.SandPacked), false, false);
            };
        }
    }
}
