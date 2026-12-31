using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>
    /// B433: Redrock Pit (Mars mining outpost) spatial plan, continuous canyon heightfield,
    /// spawns, flags, air volumes and structure footprints. Single source of truth for
    /// runtime generation (-lr2Mars) and editor baking (LR2_Mars).
    /// </summary>
    public static class MarsPlan
    {
        public const string SceneName = "LR2_Mars";
        public const string DisplayName = "Redrock Pit";
        public const string RootName = "Mars";

        public const float HalfX = 42f;
        public const float HalfZ = 40f;
        public const float KillHeight = -12f;
        public const float ClipHigh = 18f;
        public const float ClipLow = -6f;

        // Key elevations (m)
        public const float GreenhouseFloor = 0.6f;
        public const float GreenhouseApex = 5.6f;
        public const float AssayFloor = 0.8f;
        public const float AssayCatwalk = 4.2f;
        public const float DrillDeckY = 2.4f;
        public const float SlurryBridgeY = 3.2f;

        // Key landmarks
        public static readonly Vector3 DrillCenter = new Vector3(0f, -1.8f, -4f);
        public static readonly Vector3 LanderCenter = new Vector3(-1f, -1.45f, 13f);
        public const float LanderYaw = 22f;
        public const float LanderPitch = 14f;

        public readonly struct AirBox
        {
            public readonly string name;
            public readonly Vector3 center;
            public readonly Vector3 size;
            public readonly float margin;
            public readonly float pressureKpa;
            public readonly float tempC;

            public AirBox(string name, Vector3 center, Vector3 size, float margin, float pressureKpa, float tempC)
            {
                this.name = name;
                this.center = center;
                this.size = size;
                this.margin = margin;
                this.pressureKpa = pressureKpa;
                this.tempC = tempC;
            }
        }

        public static readonly AirBox[] AirVolumes =
        {
            new AirBox("Air_Greenhouse", new Vector3(-26f, GreenhouseFloor + 2.4f, 0f), new Vector3(13.6f, 4.9f, 23.4f), 1.1f, 101.3f, 22f),
            new AirBox("Air_AssayLab", new Vector3(26f, AssayFloor + 1.9f, 0f), new Vector3(12.8f, 3.9f, 9.6f), 1.0f, 101.3f, 20f),
        };

        /// <summary>
        /// Continuous sculpted Martian canyon floor. Drill pit dips to -1.8 m, lander crater
        /// dips to -1.5 m with a gentle ejecta berm, side benches sit at +0.6/+0.8 m, and
        /// team shelves sit at +1.0 m. All navigable slopes remain under 14 degrees.
        /// </summary>
        public static float GroundY(float x, float z)
        {
            float y = 0f;

            // Gentle natural ripples so no flat ground slab reads as CG
            float ripple = Mathf.Sin(x * 0.14f + z * 0.08f) * 0.09f
                         + Mathf.Cos(x * 0.23f - z * 0.19f) * 0.06f;

            // Central drill pit basin at (0, -4)
            float pdx = x - 0f, pdz = z + 4f;
            float pr = Mathf.Sqrt(pdx * pdx + pdz * pdz);
            float pit = SmoothStep(17.5f, 5.5f, pr);
            y -= 1.8f * pit;

            // Lander impact crater at (-1, 13) + soft ejecta berm
            float ldx = x + 1f, ldz = z - 13f;
            float lr = Mathf.Sqrt(ldx * ldx + ldz * ldz);
            float crater = SmoothStep(8.2f, 2.5f, lr);
            float berm = Mathf.Exp(-Mathf.Pow((lr - 9.2f) / 2.2f, 2f)) * 0.45f;
            y -= 1.45f * crater;
            y += berm;

            // West Greenhouse terrace: x -34..-18, z -13..+13 at +0.6 m
            float ghMask = RectMask(x, z, -34f, -18f, -13f, 13f, 3.6f);
            // East Assay/Crusher terrace: x +18..+34, z -12..+12 at +0.8 m
            float eastMask = RectMask(x, z, 18f, 34f, -12f, 12f, 3.6f);
            // South & North spawn shelves at +1.0 m
            float southMask = SmoothStep(-21f, -31f, z);
            float northMask = SmoothStep(21f, 31f, z);

            y = Mathf.Lerp(y, 0.6f, ghMask);
            y = Mathf.Lerp(y, 0.8f, eastMask);
            y = Mathf.Lerp(y, 1.0f, Mathf.Max(southMask, northMask) * 0.85f);

            // Dampen micro-ripples cleanly inside leveled building pads
            float flatPad = Mathf.Max(ghMask, eastMask);
            y += ripple * (1f - flatPad * 0.92f);

            // Outside play boundary rise naturally into canyon floor aprons
            float ex = Mathf.Max(0f, Mathf.Abs(x) - (HalfX - 1f));
            float ez = Mathf.Max(0f, Mathf.Abs(z) - (HalfZ - 1f));
            float edge = Mathf.Sqrt(ex * ex + ez * ez);
            if (edge > 0f)
            {
                // Keep WNW evening-sun notch low so sun rays slash across the pit
                float notch = SmoothStep(18f, 4f, Mathf.Abs(z + 3f)) * (x < -30f ? 1f : 0f);
                float rise = Mathf.Min(18f, edge * 0.65f + edge * edge * 0.018f);
                y += rise * (1f - 0.72f * notch);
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

        private static float RectMask(float x, float z, float x0, float x1, float z0, float z1, float feather)
        {
            float mx = Mathf.Min(SmoothStep(x0 - feather, x0, x), SmoothStep(x1 + feather, x1, x));
            float mz = Mathf.Min(SmoothStep(z0 - feather, z0, z), SmoothStep(z1 + feather, z1, z));
            return mx * mz;
        }

        // Team spawns (~64 m center-to-center: 5.2 s sprint to contact)
        public static readonly Vector3[] TeamA = BuildGround(new Vector2[]
        {
            new(-11f, -32f), new(-7f, -33f), new(-2f, -31f), new(3f, -33f),
            new(8f, -32f), new(13f, -31f), new(-15f, -29f), new(11f, -28f),
        });

        public static readonly Vector3[] TeamB = BuildGround(new Vector2[]
        {
            new(11f, 32f), new(7f, 33f), new(2f, 31f), new(-3f, 33f),
            new(-8f, 32f), new(-13f, 31f), new(15f, 29f), new(-11f, 28f),
        });

        public static readonly Vector3[] BackA = BuildGround(new Vector2[]
        {
            new(-18f, -36f), new(-5f, -37f), new(6f, -36f), new(16f, -35f),
        });

        public static readonly Vector3[] BackB = BuildGround(new Vector2[]
        {
            new(18f, 36f), new(5f, 37f), new(-6f, 36f), new(-16f, 35f),
        });

        public static readonly Vector3[] FlankA = BuildGround(new Vector2[]
        {
            new(-35f, -24f), new(-32f, -16f), new(29f, -24f), new(33f, -16f),
        });

        public static readonly Vector3[] FlankB = BuildGround(new Vector2[]
        {
            new(35f, 24f), new(32f, 16f), new(-29f, 24f), new(-33f, 16f),
        });

        public static readonly Vector3[] Duel = BuildGround(new Vector2[]
        {
            new(-12f, -14f), new(12f, 14f), new(-22f, 0f), new(22f, 0f), new(-8f, 20f), new(8f, -20f),
        });

        public static readonly Vector3[] Ffa = BuildGround(new Vector2[]
        {
            new(-34f, -26f), new(-20f, -28f), new(-6f, -33f), new(10f, -32f),
            new(27f, -26f), new(34f, -14f), new(-34f, 0f), new(-21f, -8f),
            new(21f, 8f), new(34f, 14f), new(27f, 26f), new(10f, 32f),
            new(-6f, 33f), new(-20f, 28f), new(-34f, 26f), new(10f, 2f),
        });

        public static readonly string[] FlagNames =
        {
            "DRILL PIT", "GREENHOUSE", "CRASHED LANDER", "SOUTH CAMP", "NORTH CONVEYOR"
        };

        public static readonly Vector3[] Flags =
        {
            OnGround(0f, -4f),
            new Vector3(-26f, GreenhouseFloor, 0f),
            OnGround(-1f, 13f),
            OnGround(-26f, -21f),
            OnGround(26f, 21f),
        };

        public static readonly Vector3[] Crates =
        {
            new Vector3(-26f, GreenhouseFloor, -9f),
            new Vector3(26f, AssayFloor, 9f),
            OnGround(-10f, -28f),
            OnGround(10f, 28f),
        };

        public static readonly Vector3[] GrenadeStations =
        {
            new Vector3(-20f, GreenhouseFloor, 7f),
            new Vector3(20f, AssayFloor, -7f),
        };

        // Pairs of (start, end) one-way drop links for bots
        public static readonly Vector3[] Drops =
        {
            new Vector3(5.6f, DrillDeckY, -4f), OnGround(7.8f, -4f),
            new Vector3(-5.6f, DrillDeckY, -4f), OnGround(-7.8f, -4f),
            new Vector3(0f, SlurryBridgeY, -13.6f), OnGround(0f, -11.4f),
            new Vector3(21.5f, AssayCatwalk, 0f), new Vector3(18.8f, AssayFloor, 0f),
        };

        // Cover boulder placements around key lanes (6-9.5 m spacing, sunk deeply into ground)
        public static readonly Vector4[] Boulders =
        {
            // (x, z, radius, heightScale)
            new(-14.5f, -21f, 1.45f, 1.15f), new(-8.5f, -19.5f, 1.15f, 0.85f), new(8.5f, -21f, 1.35f, 1.10f),
            new(14.5f, -26f, 1.65f, 1.35f), new(22.5f, -20f, 1.50f, 1.20f), new(29.5f, -28f, 1.75f, 1.40f),
            new(-15.5f, -5f, 1.25f, 0.90f), new(12.2f, -10.5f, 1.35f, 1.05f), new(11.8f, 3.5f, 1.25f, 0.95f),
            new(-13.5f, 6.5f, 1.45f, 1.15f), new(-15.0f, 18.5f, 1.35f, 1.05f), new(12.5f, 18.5f, 1.45f, 1.20f),
            new(14.5f, 26f, 1.60f, 1.25f), new(22.5f, 21f, 1.45f, 1.10f), new(-21f, 29f, 1.50f, 1.10f),
            new(-34f, -14f, 1.55f, 1.30f), new(-34f, 14f, 1.55f, 1.30f), new(35f, -20f, 1.70f, 1.40f),
            new(35f, 20f, 1.70f, 1.40f), new(-4f, -24f, 1.10f, 0.80f), new(4f, 25f, 1.25f, 0.90f),
            new(-31f, -31f, 1.80f, 1.35f), new(31f, 31f, 1.80f, 1.35f), new(22f, -33f, 1.50f, 1.10f),
            new(-22f, 34f, 1.50f, 1.10f), new(9f, 9f, 1.15f, 0.85f), new(-10f, -11f, 1.15f, 0.85f),
        };

        // Floodlight mast anchors (all paired with real lights <= 18 total)
        public static readonly Vector3[] FloodMasts =
        {
            OnGround(-22f, -24f),
            OnGround(-22f, 24f),
            OnGround(14f, -8f),
            OnGround(14f, 14f),
        };

        public static readonly Vector3[] Probes =
        {
            OnGround(0f, -4f),
            new Vector3(-26f, GreenhouseFloor, 0f),
            new Vector3(26f, AssayFloor, 0f),
            new Vector3(0f, DrillDeckY, -4f),
            new Vector3(0f, SlurryBridgeY, -15f),
            OnGround(-1f, 13f),
        };

        public static readonly string[] ProbeNames =
        {
            "drill pit", "greenhouse", "assay lab", "drill deck", "slurry bridge", "lander"
        };

        private static Vector3[] BuildGround(Vector2[] pts)
        {
            var r = new Vector3[pts.Length];
            for (int i = 0; i < pts.Length; i++) r[i] = OnGround(pts[i].x, pts[i].y);
            return r;
        }
    }
}
