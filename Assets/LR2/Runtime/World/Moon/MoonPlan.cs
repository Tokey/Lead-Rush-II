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
        public static readonly Vector3 EarthPosition = new Vector3(156f, 92f, 334f);
        public const float EarthRadius = 65f;

        public readonly struct AirBox
        {
            public readonly string name;
            public readonly Vector3 center;
            public readonly Vector3 size;
            public readonly float margin;
            public readonly float pressureKpa;
            public readonly float tempC;
            public readonly float cycleSeconds;

            public AirBox(string name, Vector3 center, Vector3 size, float margin, float pressureKpa, float tempC, float cycleSeconds = 2.4f)
            {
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
            new AirBox("Air_Atrium", new Vector3(0f, 4.1f, 0f), new Vector3(19.6f, 8.3f, 19.6f), 1.2f, 101.3f, 20f, 3.2f),
            new AirBox("Air_DomeA", new Vector3(-10f, 3.2f, 21f), new Vector3(13.8f, 6.5f, 13.8f), 1.2f, 101.3f, 21f, 3.2f),
            new AirBox("Air_DomeB", new Vector3(10f, 3.2f, -21f), new Vector3(13.8f, 6.5f, 13.8f), 1.2f, 101.3f, 19f, 3.2f),
            new AirBox("Air_Hangar", new Vector3(27.5f, 4.1f, 0f), new Vector3(18.2f, 8.3f, 29.2f), 1.2f, 101.3f, 17f, 3.8f),
            new AirBox("Air_CorridorN", new Vector3(-5f, 1.8f, 11.2f), new Vector3(4.0f, 3.6f, 10.2f), 0.9f, 101.3f, 20f, 2.2f),
            new AirBox("Air_CorridorS", new Vector3(5f, 1.8f, -11.2f), new Vector3(4.0f, 3.6f, 10.2f), 0.9f, 101.3f, 20f, 2.2f),
            new AirBox("Air_AirlockW", new Vector3(-13.2f, 1.8f, 0f), new Vector3(5.6f, 3.6f, 3.8f), 1.2f, 101.3f, 18f, 1.8f),
            new AirBox("Air_AirlockE", new Vector3(14.2f, 1.8f, 0f), new Vector3(7.4f, 3.6f, 4.0f), 1.2f, 101.3f, 18f, 1.8f),
        };

        /// <summary>
        /// Continuous sculpted lunar regolith. Colony pads sit flat at y = 0; West Mare contains
        /// two walkable impact craters with soft ejecta rims (&lt; 13 deg slope). Outer perimeter
        /// rises into lunar crater walls except for the NNE saddle framing Earth.
        /// </summary>
        public static float GroundY(float x, float z)
        {
            float y = 0f;
            float micro = Mathf.Sin(x * 0.17f - z * 0.11f) * 0.06f + Mathf.Cos(x * 0.27f + z * 0.21f) * 0.04f;

            // West Mare South Crater at (-27, -6), R = 9 m, depth -0.9 m, rim +0.5 m
            float sdx = x + 27f, sdz = z + 6f;
            float sr = Mathf.Sqrt(sdx * sdx + sdz * sdz);
            y -= 0.90f * SmoothStep(8.2f, 2.2f, sr);
            y += 0.50f * Mathf.Exp(-Mathf.Pow((sr - 9.4f) / 2.2f, 2f));

            // West Mare North Crater at (-24, 17), R = 7 m, depth -0.7 m, rim +0.4 m
            float ndx = x + 24f, ndz = z - 17f;
            float nr = Mathf.Sqrt(ndx * ndx + ndz * ndz);
            y -= 0.70f * SmoothStep(6.4f, 1.8f, nr);
            y += 0.40f * Mathf.Exp(-Mathf.Pow((nr - 7.4f) / 1.9f, 2f));

            // Flat sintered colony foundation mask
            float pad = RectMask(x, z, -17f, 38f, -31f, 31f, 3.2f);
            y = Mathf.Lerp(y + micro, 0f, pad);

            // Outer lunar ridge beyond play box, keeping NNE saddle open for Earth
            float ex = Mathf.Max(0f, Mathf.Abs(x) - (HalfX - 0.5f));
            float ez = Mathf.Max(0f, Mathf.Abs(z) - (HalfZ - 0.5f));
            float edge = Mathf.Sqrt(ex * ex + ez * ez);
            if (edge > 0f)
            {
                float az = Mathf.Atan2(x, z) * Mathf.Rad2Deg;
                float saddle = SmoothStep(38f, 12f, Mathf.Abs(az - 25f));
                float rise = Mathf.Min(20f, edge * 0.55f + edge * edge * 0.015f);
                y += rise * (1f - 0.78f * saddle);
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
            new(-16f, -20f), new(-10f, 21f), new(10f, -21f), new(0f, 0f),
            new(22f, -9f), new(22f, 9f), new(32f, -8f), new(32f, 8f),
            new(24f, -24f), new(24f, 24f), new(-18f, 0f), new(16f, 22f),
        });

        public static readonly string[] FlagNames =
        {
            "ATRIUM DOME", "HANGAR BAY", "WEST CRATER", "DOME B COMMAND", "DOME A HAB"
        };

        public static readonly Vector3[] Flags =
        {
            Vector3.zero,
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
