using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>
    /// B434: Selena Base (lunar colony) spatial plan, sculpted regolith heightfield with
    /// two walkable West Mare craters, pressurized geodesic domes, ribbed corridors, airlocks,
    /// east hangar bay, spawns, flags and Earth placement.
    /// </summary>
    public static class MoonPlan
    {
        public const string SceneName = "LR2_Moon";
        public const string DisplayName = "Selena Base";
        public const string RootName = "Moon";

        public const float HalfX = 43f;
        public const float HalfZ = 39f;
        public const float KillHeight = -12f;
        public const float ClipHigh = 20f;
        public const float ClipLow = -6f;

        // Dome elevations & radii
        public static readonly Vector3 AtriumCenter = new Vector3(0f, 0f, 0f);
        public const float AtriumRadius = 10.5f;
        public const float AtriumApex = 8.6f;
        public const float AtriumMezzY = 3.6f;

        public static readonly Vector3 DomeACenter = new Vector3(-10f, 0f, 21f);
        public static readonly Vector3 DomeBCenter = new Vector3(10f, 0f, -21f);
        public const float SmallDomeRadius = 7.5f;
        public const float SmallDomeApex = 6.6f;

        // East hangar
        public const float HangarX0 = 18f, HangarX1 = 37f;
        public const float HangarZ0 = -15f, HangarZ1 = 15f;
        public const float HangarCenterX = 27.5f;
        public const float HangarHeight = 8.4f;
        public const float HangarGantryY = 3.8f;

        // Earth low over the NNE lunar ridge (azimuth 25 deg, elevation 14 deg, distance 380 m)
        public static readonly Vector3 EarthPosition = new Vector3(152f, 122f, 326f);
        public const float EarthRadius = 44f;

        public readonly struct AirBox
        {
            public readonly string name;
            public readonly Vector3 center;
            public readonly Vector3 size;
            public readonly float margin;
            public readonly float pressureKpa;
            public readonly float tempC;
            public readonly float cycleSeconds;
            public readonly float yaw;
            public readonly bool round;

            public AirBox(string name, Vector3 center, Vector3 size, float margin, float pressureKpa, float tempC, float cycleSeconds = 2.4f, float yaw = 0f, bool round = false)
            {
                this.yaw = yaw;
                this.round = round;
                this.name = name;
                this.center = center;
                this.size = size;
                this.margin = margin;
                this.pressureKpa = pressureKpa;
                this.tempC = tempC;
                this.cycleSeconds = cycleSeconds;
            }
        }

        public static readonly AirBox[] AirVolumes =
        {
            new AirBox("Air_Atrium", new Vector3(0f, 4.1f, 0f), new Vector3(21f, 8.3f, 21f), 0.5f, 101.3f, 20f, 3.2f, 0f, true),
            new AirBox("Air_DomeA", new Vector3(-10f, 3.2f, 21f), new Vector3(15f, 6.5f, 15f), 0.5f, 101.3f, 21f, 3.2f, 0f, true),
            new AirBox("Air_DomeB", new Vector3(10f, 3.2f, -21f), new Vector3(15f, 6.5f, 15f), 0.5f, 101.3f, 19f, 3.2f, 0f, true),
            new AirBox("Air_Hangar", new Vector3(27.5f, 4.1f, 0f), new Vector3(18.2f, 8.3f, 29.2f), 1.2f, 101.3f, 17f, 3.8f),
            new AirBox("Air_CorridorN", new Vector3(-5.65f, 1.8f, 11.88f), new Vector3(3.8f, 3.6f, 6.4f), 0.5f, 101.3f, 20f, 2.2f, -25.6f),
            new AirBox("Air_CorridorS", new Vector3(5.65f, 1.8f, -11.88f), new Vector3(3.8f, 3.6f, 6.4f), 0.5f, 101.3f, 20f, 2.2f, -25.6f),
            new AirBox("Air_AirlockW", new Vector3(-13.2f, 1.8f, 0f), new Vector3(5.6f, 3.6f, 3.8f), 1.2f, 101.3f, 18f, 1.8f),
            new AirBox("Air_AirlockE", new Vector3(14.2f, 1.8f, 0f), new Vector3(7.4f, 3.6f, 4.0f), 1.2f, 101.3f, 18f, 1.8f),
        };

        // (x, z, radius, depth) of every crater; made first, the point lists below already ask for the ground height
        private static readonly Vector4[] Craters = MakeCraters();

        // craters sorted into squares of 16 m, so that a height costs a handful of them
        private const float Square = 16f;
        private const int Squares = 64;
        private static readonly int[][] ByPlace = Sort();

        private static int[][] Sort()
        {
            var lists = new System.Collections.Generic.List<int>[Squares * Squares];
            for (int i = 0; i < Craters.Length; i++)
            {
                var c = Craters[i];
                float lim = c.z * 1.9f;
                for (int a = At(c.x - lim); a <= At(c.x + lim); a++)
                    for (int b = At(c.y - lim); b <= At(c.y + lim); b++)
                        (lists[b * Squares + a] ??= new System.Collections.Generic.List<int>()).Add(i);
            }
            var all = new int[lists.Length][];
            for (int i = 0; i < all.Length; i++) all[i] = lists[i] != null ? lists[i].ToArray() : System.Array.Empty<int>();
            return all;
        }

        /// <summary>Under a building the ground stays flat.</summary>
        public static bool InBase(float x, float z, float margin)
        {
            bool Near(float cx, float cz, float r) => (x - cx) * (x - cx) + (z - cz) * (z - cz) < (r + margin) * (r + margin);
            return Near(0f, 0f, AtriumRadius + 1f) || Near(DomeACenter.x, DomeACenter.z, SmallDomeRadius + 1f) || Near(DomeBCenter.x, DomeBCenter.z, SmallDomeRadius + 1f)
                || (x > HangarX0 - margin && x < HangarX1 + margin && z > HangarZ0 - margin && z < HangarZ1 + margin)
                || (Mathf.Abs(z) < 2.6f + margin && x > -16.5f - margin && x < 18f + margin);
        }

        private static Vector4[] MakeCraters()
        {
            var rng = new System.Random(4343);
            var list = new System.Collections.Generic.List<Vector4>
            {
                new(-27f, -6f, 8.6f, 0.95f), new(-24f, 17f, 6.8f, 0.75f),
            };
            // many small ones, fewer large ones, on the whole field and the near apron
            for (int i = 0; i < 420; i++)
            {
                float x = -52f + 104f * (float)rng.NextDouble(), z = -48f + 96f * (float)rng.NextDouble();
                float r = 0.5f + 3.6f * Mathf.Pow((float)rng.NextDouble(), 3f);
                float d = r * (0.09f + 0.08f * (float)rng.NextDouble());
                if (!InBase(x, z, r * 1.6f)) list.Add(new Vector4(x, z, r, d));
            }
            // the far field
            for (int i = 0; i < 240; i++)
            {
                float a = (float)rng.NextDouble() * 6.283f, dist = 62f + 380f * (float)rng.NextDouble() * (float)rng.NextDouble();
                float r = 3f + 26f * Mathf.Pow((float)rng.NextDouble(), 2.5f);
                if (dist > r * 1.4f + 52f) list.Add(new Vector4(Mathf.Cos(a) * dist, Mathf.Sin(a) * dist, r, r * 0.13f));
            }
            return list.ToArray();
        }

        /// <summary>
        /// The regolith: gentle swells, craters of all sizes with raised rims, and soft mountains from 20 m beyond the field.
        /// The ground stays low towards the NNE, where the Earth hangs.
        /// </summary>
        public static float GroundY(float x, float z) => Ground(x, z, 0f);

        private static int At(float v) => Mathf.Clamp((int)((v + Square * Squares * 0.5f) / Square), 0, Squares - 1);

        /// <summary>The height, leaving out craters smaller than <paramref name="least"/> (the coarse far mesh cannot draw them).</summary>
        public static float Ground(float x, float z, float least)
        {
            float y = (Mathf.PerlinNoise(x * 0.11f + 31.7f, z * 0.11f + 17.3f) - 0.5f) * 0.22f
                    + (Mathf.PerlinNoise(x * 0.37f + 5.1f, z * 0.37f + 9.9f) - 0.5f) * 0.07f;
            float pad = InBase(x, z, 0.2f) ? 1f : 0f;
            y *= 1f - pad;

            var near = ByPlace[At(z) * Squares + At(x)];
            for (int i = 0; i < near.Length; i++)
            {
                var c = Craters[near[i]];
                if (c.z < least) continue;
                float dx = x - c.x, dz = z - c.y, lim = c.z * 1.9f;
                if (dx > lim || dx < -lim || dz > lim || dz < -lim) continue;
                float t = Mathf.Sqrt(dx * dx + dz * dz) / c.z;
                if (t > 1.9f) continue;
                if (t < 1f) y -= c.w * (1f - t * t * t);
                float rim = (t - 1.04f) / 0.32f;
                y += c.w * 0.42f * Mathf.Exp(-rim * rim);
            }

            float ex = Mathf.Max(0f, Mathf.Abs(x) - (HalfX + 8f));
            float ez = Mathf.Max(0f, Mathf.Abs(z) - (HalfZ + 8f));
            float edge = Mathf.Sqrt(ex * ex + ez * ez);
            if (edge > 0f)
            {
                float az = Mathf.Atan2(x, z) * Mathf.Rad2Deg;
                float saddle = SmoothStep(46f, 14f, Mathf.Abs(Mathf.DeltaAngle(az, 25f)));
                float big = Mathf.PerlinNoise(x * 0.0115f + 3.3f, z * 0.0115f + 8.8f);
                float mid = Mathf.PerlinNoise(x * 0.031f - 6.1f, z * 0.031f + 2.4f);
                float low = Mathf.PerlinNoise(x * 0.09f + 1.1f, z * 0.09f - 4.7f);
                float rise = SmoothStep(14f, 230f, edge) * (6f + 92f * big * big + 16f * mid) + SmoothStep(2f, 40f, edge) * (mid * 5f + low * 1.4f);
                // sharp crests and gullies on the slopes, so that a range does not read as a row of smooth dunes
                float ridge = 1f - Mathf.Abs(Mathf.PerlinNoise(x * 0.043f + 11.2f, z * 0.043f - 3.9f) * 2f - 1f);
                float fine = 1f - Mathf.Abs(Mathf.PerlinNoise(x * 0.12f - 7.7f, z * 0.12f + 5.3f) * 2f - 1f);
                rise += SmoothStep(16f, 110f, edge) * (ridge * ridge * (2f + 8f * big) + fine * fine * 0.7f - 3f);
                y += rise * (1f - 0.8f * saddle) - SmoothStep(380f, 700f, edge) * 60f;
            }
            return y;
        }

        public static Vector3 OnGround(float x, float z, float yOffset = 0f) =>
            new Vector3(x, GroundY(x, z) + yOffset, z);

        private static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        private static float RectMask(float x, float z, float x0, float x1, float z0, float z1, float f)
        {
            return Mathf.Min(SmoothStep(x0 - f, x0, x), SmoothStep(x1 + f, x1, x))
                 * Mathf.Min(SmoothStep(z0 - f, z0, z), SmoothStep(z1 + f, z1, z));
        }

        public static readonly Vector3[] TeamA = BuildGround(new Vector2[]
        {
            new(4f, -31f), new(9f, -32f), new(14f, -31f), new(21f, -29f),
            new(26f, -27f), new(-4f, -32f), new(-11f, -30f), new(17f, -25f),
        });

        public static readonly Vector3[] TeamB = BuildGround(new Vector2[]
        {
            new(-4f, 31f), new(-9f, 32f), new(-14f, 31f), new(-21f, 29f),
            new(-26f, 27f), new(4f, 32f), new(11f, 30f), new(-17f, 25f),
        });

        public static readonly Vector3[] BackA = BuildGround(new Vector2[]
        {
            new(2f, -36f), new(12f, -35f), new(24f, -33f), new(-9f, -35f),
        });

        public static readonly Vector3[] BackB = BuildGround(new Vector2[]
        {
            new(-2f, 36f), new(-12f, 35f), new(-24f, 33f), new(9f, 35f),
        });

        public static readonly Vector3[] FlankA = BuildGround(new Vector2[]
        {
            new(-24f, -29f), new(-30f, -23f), new(32f, -20f), new(35f, -16f),
        });

        public static readonly Vector3[] FlankB = BuildGround(new Vector2[]
        {
            new(24f, 29f), new(30f, 23f), new(-32f, 20f), new(-35f, 16f),
        });

        public static readonly Vector3[] Duel = BuildGround(new Vector2[]
        {
            new(-14f, -10f), new(14f, 10f), new(-27f, -6f), new(27f, 0f), new(0f, 14f), new(0f, -14f),
        });

        public static readonly Vector3[] Ffa = BuildGround(new Vector2[]
        {
            new(-36f, -26f), new(-27f, -6f), new(-36f, 10f), new(-24f, 17f),
            new(-16f, -20f), new(-10f, 21f), new(10f, -21f), new(0f, -7f),
            new(22f, -9f), new(22f, 9f), new(32f, -8f), new(32f, 8f),
            new(24f, -24f), new(24f, 24f), new(-18f, 0f), new(16f, 22f),
        });

        public static readonly string[] FlagNames =
        {
            "ATRIUM DOME", "HANGAR BAY", "WEST CRATER", "DOME B COMMAND", "DOME A HAB"
        };

        public static readonly Vector3[] Flags =
        {
            new Vector3(0f, 0f, -3.2f),
            new Vector3(27.5f, 0f, 0f),
            OnGround(-27f, -6f),
            new Vector3(10f, 0f, -21f),
            new Vector3(-10f, 0f, 21f),
        };

        public static readonly Vector3[] Crates =
        {
            new Vector3(0f, 0f, -8f),
            new Vector3(0f, 0f, 8f),
            new Vector3(22f, 0f, -11f),
            new Vector3(22f, 0f, 11f),
        };

        public static readonly Vector3[] GrenadeStations =
        {
            new Vector3(-21f, 0f, 18f),
            new Vector3(21f, 0f, -18f),
        };

        public static readonly Vector3[] Drops =
        {
            new Vector3(0f, AtriumMezzY, 5.2f), new Vector3(0f, 0f, 7.6f),
            new Vector3(0f, AtriumMezzY, -5.2f), new Vector3(0f, 0f, -7.6f),
            new Vector3(21.2f, HangarGantryY, 0f), new Vector3(24.0f, 0f, 0f),
            new Vector3(14.5f, 4.0f, 2.2f), new Vector3(14.5f, 0f, 5.0f),
        };

        // Basalt boulder cover in West Mare & perimeter aprons (6-9.5 m spacing)
        public static readonly Vector4[] Boulders =
        {
            new(-38f, -18f, 1.55f, 1.15f), new(-38f, -2f, 1.40f, 1.00f), new(-38f, 16f, 1.65f, 1.25f),
            new(-21f, -15f, 1.45f, 1.10f), new(-21f, 8f, 1.35f, 0.95f), new(-19f, -25f, 1.60f, 1.20f),
            new(-31f, -29f, 1.70f, 1.25f), new(-30f, 27f, 1.65f, 1.20f), new(-17f, 30f, 1.35f, 0.95f),
            new(18f, -28f, 1.45f, 1.05f), new(34f, -24f, 1.55f, 1.20f), new(34f, 24f, 1.55f, 1.20f),
            new(18f, 28f, 1.40f, 1.00f), new(-3f, -25f, 1.25f, 0.90f), new(3f, 25f, 1.25f, 0.90f),
            new(-30f, 4f, 1.20f, 0.85f), new(-24f, -14f, 1.15f, 0.80f), new(-28f, 22f, 1.20f, 0.90f),
        };

        // 6 exterior floodlight masts filling harsh black shadows
        public static readonly Vector3[] FloodMasts =
        {
            OnGround(-33f, -14f),
            OnGround(-33f, 12f),
            OnGround(-19f, -20f),
            OnGround(-19f, 24f),
            OnGround(27f, -22f),
            OnGround(27f, 22f),
        };

        private static Vector3[] BuildGround(Vector2[] pts)
        {
            var r = new Vector3[pts.Length];
            for (int i = 0; i < pts.Length; i++) r[i] = OnGround(pts[i].x, pts[i].y);
            return r;
        }
    }
}
