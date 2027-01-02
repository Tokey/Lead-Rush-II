using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>
    /// The small and the far shape of the jungle ground, on top of <see cref="JunglePlan.GroundY"/>: bumps, trodden paths
    /// with wheel ruts, root ridges, puddle hollows, craters, airstrip drains, and the steep ridges round the field.
    /// Pure math (no Unity calls but Mathf), so it is the same on every PC and may run on worker threads.
    /// </summary>
    public static class JungleLandHeight
    {
        public sealed class Trail
        {
            public readonly Vector2[] p; public readonly float half; public readonly bool wheels;
            public Trail(float half, bool wheels, params float[] xz)
            {
                this.half = half; this.wheels = wheels;
                p = new Vector2[xz.Length / 2];
                for (int i = 0; i < p.Length; i++) p[i] = new Vector2(xz[i * 2], xz[i * 2 + 1]);
            }
        }

        public static readonly Trail[] Trails =
        {
            new Trail(1.45f, true, -26f, -33f, -19f, -26f, -13f, -22.5f, -5f, -22f, 4f, -22f, 10f, -23f, 14.5f, -27f, 17.5f, -31f),
            new Trail(1.3f, true, -13f, -22.5f, -15f, -14f, -16.5f, -6f, -16f, 5f, -12.5f, 16f, -9f, 20f, 3f, 20f, 9f, 21f, 13f, 27f, 17f, 33f),
            new Trail(0.75f, false, -27f, -32f, -34f, -22f, -40f, -12f, -41f, 0f, -40f, 13f, -36f, 30f, -27f, 33f, -19f, 33f, -10f, 28f, -9f, 20f),
            new Trail(0.75f, false, 17.5f, -31f, 26f, -34f, 38f, -30f, 39f, -20f, 38f, -4f, 39f, 10f, 37f, 20f, 29f, 30f, 17f, 33f),
            new Trail(0.6f, false, 9f, 21f, 12f, 8f, 14f, -4f, 12f, -15f, 10f, -23f),
        };

        /// <summary>Puddle places: x, z, radius, depth of the hollow.</summary>
        public static readonly Vector4[] Hollows =
        {
            new Vector4(-19.5f, -25.6f, 1.7f, 0.10f), new Vector4(-9f, -22.3f, 1.2f, 0.09f), new Vector4(12.5f, -25f, 1.6f, 0.10f),
            new Vector4(-16f, -9.5f, 1.3f, 0.09f), new Vector4(-12f, 16.8f, 1.5f, 0.10f), new Vector4(11f, 23.5f, 1.4f, 0.09f),
            new Vector4(-33f, -24.5f, 1.8f, 0.10f), new Vector4(39.3f, 6f, 1.3f, 0.09f), new Vector4(-38.5f, 20f, 1.4f, 0.09f),
            new Vector4(13f, -8f, 1.5f, 0.09f), new Vector4(-23f, 30f, 1.3f, 0.08f), new Vector4(31.5f, -30.5f, 1.6f, 0.09f),
        };

        /// <summary>Shell craters: x, z, radius, depth.</summary>
        public static readonly Vector4[] Craters =
        {
            new Vector4(22.6f, -24f, 2.0f, 0.34f), new Vector4(30.4f, 11f, 2.3f, 0.38f), new Vector4(23.5f, 25f, 1.7f, 0.28f),
            new Vector4(12f, 2.5f, 1.9f, 0.34f), new Vector4(-19f, -16f, 1.6f, 0.30f), new Vector4(38.5f, 27f, 2.1f, 0.34f),
        };

        public static readonly float[] DrainX = { 19.0f, 34.0f };

        /// <summary>Sand and gravel bars in the river: x off the middle line, z, half length, half width.</summary>
        public static readonly Vector4[] Bars = { new Vector4(2.9f, 9.5f, 4.6f, 1.6f), new Vector4(-3.0f, -12f, 5.2f, 1.7f), new Vector4(2.4f, -35f, 4f, 1.5f), new Vector4(-2.6f, 33f, 4.5f, 1.6f) };

        public static float Bar(float x, float z)
        {
            float h = 0f;
            foreach (var q in Bars)
            {
                float dz = (z - q.y) / q.z;
                if (dz * dz >= 1f) continue;
                float dx = (x - JunglePlan.RiverX(z) - q.x) / q.w;
                float k = 1f - dx * dx - dz * dz;
                if (k > 0f) h = Mathf.Max(h, Mathf.Sqrt(k) * (0.62f + 0.3f * Noise(x * 2.3f, z * 2.3f)));
            }
            return h;
        }

        private static float Hash(int x, int z)
        {
            unchecked
            {
                int h = x * 374761393 + z * 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
            }
        }

        /// <summary>Value noise 0..1.</summary>
        public static float Noise(float x, float z)
        {
            int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z);
            float fx = x - ix, fz = z - iz;
            fx = fx * fx * (3f - 2f * fx); fz = fz * fz * (3f - 2f * fz);
            float a = Hash(ix, iz), b = Hash(ix + 1, iz), c = Hash(ix, iz + 1), d = Hash(ix + 1, iz + 1);
            return a + (b - a) * fx + (c - a + (a - b - c + d) * fx) * fz;
        }

        private static float Ridged(float x, float z) => 1f - Mathf.Abs(Noise(x, z) * 2f - 1f);

        public static float Step(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Distance to a trail, and which side of it.</summary>
        public static float TrailDistance(Trail t, float x, float z)
        {
            float best = 1e9f;
            for (int i = 0; i + 1 < t.p.Length; i++)
            {
                float ax = t.p[i].x, az = t.p[i].y, dx = t.p[i + 1].x - ax, dz = t.p[i + 1].y - az;
                float u = Mathf.Clamp01(((x - ax) * dx + (z - az) * dz) / (dx * dx + dz * dz));
                float ex = x - ax - dx * u, ez = z - az - dz * u;
                float d = ex * ex + ez * ez;
                if (d < best) best = d;
            }
            return Mathf.Sqrt(best);
        }

        public static float NearestTrail(float x, float z)
        {
            float best = 1e9f;
            foreach (var t in Trails) best = Mathf.Min(best, TrailDistance(t, x, z) - t.half);
            return best;
        }

        /// <summary>Small relief inside the field, in metres.</summary>
        public static float Relief(float x, float z)
        {
            float ax = Mathf.Abs(x), az = Mathf.Abs(z);
            if (ax > 49f || az > 47f) return 0f;
            float edge = Step(49f, 45f, ax) * Step(47f, 43f, az);
            // flat where people built: temple floor, strip, hut, bridge ramps
            float built = Mathf.Max(Box(x, z, -38f, -14f, -13f, 26f), Mathf.Max(Box(x, z, 19.6f, 33.4f, -36f, 34f), Box(x, z, 34.5f, 45f, -24f, -9f)));
            built = Mathf.Max(built, Box(x, z, -19f, 18f, -3.5f, 3.5f));
            float rough = 1f - 0.85f * built;

            float h = (Noise(x * 0.55f + 7f, z * 0.55f) - 0.5f) * 0.11f + (Noise(x * 1.7f, z * 1.7f + 3f) - 0.5f) * 0.035f;
            float trail = 0f;
            foreach (var t in Trails)
            {
                float d = TrailDistance(t, x, z);
                if (d > t.half + 0.6f) continue;
                float inside = Step(t.half + 0.6f, t.half - 0.3f, d);
                trail = Mathf.Max(trail, inside);
                h -= inside * 0.045f;
                if (t.wheels) h -= Mathf.Max(0f, 1f - Mathf.Abs(d - 0.78f) / 0.3f) * 0.05f;
            }
            h *= 1f - 0.4f * trail;

            // root ridges running out from the big trunks
            foreach (var p in JunglePlan.CanopyRing)
            {
                float dx = x - p.x, dz = z - p.y, r2 = dx * dx + dz * dz;
                if (r2 > 14f || r2 < 0.01f) continue;
                float r = Mathf.Sqrt(r2);
                float a = Mathf.Atan2(dz, dx) * 5f + Noise(x * 1.3f, z * 1.3f) * 3.5f + p.x;
                float spoke = Mathf.Max(0f, Mathf.Cos(a));
                h += spoke * spoke * spoke * 0.13f * Step(3.7f, 0.8f, r) * (1f - trail);
            }
            h *= rough;

            foreach (var q in Hollows)
            {
                float dx = x - q.x, dz = z - q.y, r2 = dx * dx + dz * dz, lim = q.z * 1.5f;
                if (r2 > lim * lim) continue;
                float r = Mathf.Sqrt(r2) * (0.75f + 0.5f * Noise(x * 1.4f, z * 1.4f));
                h -= q.w * Step(q.z, q.z * 0.25f, r);
            }
            foreach (var q in Craters)
            {
                float dx = x - q.x, dz = z - q.y, r2 = dx * dx + dz * dz, lim = q.z * 1.7f;
                if (r2 > lim * lim) continue;
                float r = Mathf.Sqrt(r2) / q.z * (0.85f + 0.3f * Noise(x * 2.1f, z * 2.1f));
                float bowl = r < 1f ? -q.w * (1f - r * r) : 0f;
                float rim = 0.09f * Mathf.Max(0f, 1f - Mathf.Abs(r - 1.05f) / 0.4f);
                h += bowl + rim * (0.5f + Noise(x * 3f, z * 3f));
            }
            for (int i = 0; i < DrainX.Length; i++)
            {
                float d = Mathf.Abs(x - DrainX[i]);
                if (d < 0.75f && z > -34f && z < 32f && Mathf.Abs(z) > 3.6f)
                    h -= 0.17f * Step(0.75f, 0.2f, d) * Step(3.6f, 5f, Mathf.Abs(z)) * Step(32f, 30f, z) * Step(-34f, -32f, z);
            }
            return h * edge;
        }

        private static float Box(float x, float z, float x0, float x1, float z0, float z1)
        {
            float dx = Mathf.Max(0f, Mathf.Max(x0 - x, x - x1)), dz = Mathf.Max(0f, Mathf.Max(z0 - z, z - z1));
            return 1f - Step(0f, 1.5f, Mathf.Sqrt(dx * dx + dz * dz));
        }

        // ------------------------------------------------------------ outside the field

        /// <summary>Metres beyond the edge of the field (0 inside it).</summary>
        public static float Beyond(float x, float z)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(x) - (JunglePlan.HalfX - 2f)), dz = Mathf.Max(0f, Mathf.Abs(z) - (JunglePlan.HalfZ - 2f));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>Height added outside the field: three ranges of steep ridges with gullies, cut by the river valley.</summary>
        public static float Hills(float x, float z)
        {
            float d = Beyond(x, z);
            if (d <= 0f) return 0f;
            float wx = x + (Noise(x * 0.021f, z * 0.021f) - 0.5f) * 34f, wz = z + (Noise(x * 0.021f + 40f, z * 0.021f) - 0.5f) * 34f;
            float crest = Ridged(wx * 0.017f, wz * 0.017f);
            float second = Ridged(wx * 0.009f + 9f, wz * 0.009f + 2f);
            float far = Noise(wx * 0.0065f + 3f, wz * 0.0065f + 17f);
            float gully = Ridged(wx * 0.07f, wz * 0.07f) * Noise(wx * 0.031f, wz * 0.031f);

            float near = Step(6f, 46f, d) * (1f - 0.55f * Step(55f, 95f, d));
            float mid = Step(62f, 125f, d) * (1f - 0.5f * Step(140f, 195f, d));
            float back = Step(165f, 290f, d);
            float h = d * 0.05f
                + near * (4f + 19f * crest * crest)
                + mid * (9f + 46f * second * second)
                + back * (26f + 72f * far)
                - gully * (near * 3.5f + mid * 8f + back * 9f)
                + (Noise(x * 0.16f, z * 0.16f) - 0.5f) * 2.2f * Step(8f, 22f, d);

            // limestone: in places the slope breaks into walls with ledges
            float stone = Step(0.58f, 0.72f, Noise(wx * 0.013f + 21f, wz * 0.013f + 5f)) * Step(30f, 55f, d);
            if (stone > 0f)
            {
                float tall = 13f + 9f * Noise(wx * 0.006f, wz * 0.006f);
                float k = h / tall + Noise(wx * 0.045f, wz * 0.045f) * 0.35f;
                float low = Mathf.Floor(k);
                h = Mathf.Lerp(h, (low + Step(0.38f, 0.64f, k - low)) * tall, stone);
            }

            // the river valley stays open to the north and south
            float rx = x - JunglePlan.RiverX(z);
            float wide = 9f + d * 0.17f;
            float az = Mathf.Abs(z), open = 1f - Step(68f, 100f, az);   // forested spurs close the valley far off
            float valley = 1f - 0.93f * Mathf.Exp(-(rx * rx) / (wide * wide)) * Step(38f, 50f, az) * open;
            float spur = 11f * Step(66f, 86f, az) * Mathf.Exp(-(rx * rx) / 900f) * (0.7f + 0.6f * Noise(x * 0.07f, z * 0.07f));
            return Mathf.Max(0f, h) * valley + spur;
        }

        /// <summary>Public for the plants: ground height outside the field.</summary>
        public static float OutsideHeight(float x, float z) => JunglePlan.GroundY(x, z);

        /// <summary>Public for the plants: steepness as rise over run (0 flat, 1 = 45 degrees).</summary>
        public static float OutsideSlope(float x, float z)
        {
            float gx = JunglePlan.GroundY(x + 1f, z) - JunglePlan.GroundY(x - 1f, z), gz = JunglePlan.GroundY(x, z + 1f) - JunglePlan.GroundY(x, z - 1f);
            return Mathf.Sqrt(gx * gx + gz * gz) * 0.5f;
        }
    }
}
