using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Single source of truth for Jungle coordinates, river heightfield, landmarks, spawns, objectives, and events.
    /// Every mesh, collider, plant, lamp, spawn, and minimap reads from here.
    /// </summary>
    public static class JunglePlan
    {
        public const string SceneName = "LR2_Jungle";
        public const float HalfX = 46f, HalfZ = 44f;
        public const float WaterY = -0.35f;
        public const float KillY = -8f;
        public const float TempleCourtyardY = 1.2f;
        public const float TempleSanctumY = 3.8f;
        public const float BridgeY = 2.4f;
        public const float AirstripY = 0.3f;
        public const float CommsDeckY = 2.8f;

        /// <summary>Meandering river centerline x(z).</summary>
        public static float RiverX(float z) => 3.2f * Mathf.Sin(z * 0.065f) - 1.5f;

        public static float RiverHalfWidth(float z) => 4.8f + 0.9f * Mathf.Cos(z * 0.09f);

        public static bool IsWater(float x, float z) => GroundY(x, z) < WaterY;

        /// <summary>Analytical ground height shared identically by visuals, physics, and placements.</summary>
        public static float GroundY(float x, float z)
        {
            // Base gentle tropical undulation
            float h = 0.25f * Mathf.Sin(x * 0.09f) * Mathf.Cos(z * 0.08f) + 0.14f * Mathf.Sin((x + z) * 0.17f);

            // West temple plateau (smooth blend)
            float tw = SmoothBox(x, z, -38f, -14f, -13f, 26f, 5f);
            h = Mathf.Lerp(h, TempleCourtyardY, tw);

            // East airstrip graded pad
            float air = SmoothBox(x, z, 17f, 36f, -37f, 35f, 4f);
            h = Mathf.Lerp(h, AirstripY, air);

            // Control hut pad
            float hut = SmoothBox(x, z, 35f, 44f, -24f, -9f, 2.5f);
            h = Mathf.Lerp(h, 0.45f, hut);

            // North ridge shoulder
            float ridge = SmoothBox(x, z, 6f, 24f, 30f, 42f, 5f);
            h = Mathf.Lerp(h, 0.95f, ridge);

            // Ridges outside the field, and the small relief inside it
            h += JungleLandHeight.Hills(x, z) + JungleLandHeight.Relief(x, z);

            // River step at the north end: a low fall with higher water behind it
            float up = Mathf.SmoothStep(0f, 1f, (z - 46.2f) / 1.6f);
            // River carve
            float rx = Mathf.Abs(x - RiverX(z));
            float rw = RiverHalfWidth(z);
            if (rx < rw + 4.5f)
            {
                // (Mathf.SmoothStep blends between its first two numbers: it is no edge function, and the river was never dug)
                float bank = 1f - JungleLandHeight.Step(rw - 1.3f, rw + 2.5f, rx);
                // Shallow rocky fords at z=-22 and z=+20
                float ford = Mathf.Max(Mathf.Exp(-Mathf.Pow((z + 22f) / 4.2f, 2f)), Mathf.Exp(-Mathf.Pow((z - 20f) / 4.2f, 2f)));
                float bed = Mathf.Lerp(-1.15f, -0.62f, ford);
                // ragged banks
                float wild = JungleLandHeight.Noise(x * 0.8f, z * 0.8f) - 0.5f;
                bank = Mathf.Clamp01(bank + wild * 0.22f * bank * (1f - bank) * 4f);
                bed += (JungleLandHeight.Noise(x * 1.9f, z * 1.9f) - 0.5f) * 0.14f;
                h = Mathf.Lerp(h, bed + up * 1.25f, bank);
                h += JungleLandHeight.Bar(x, z) * bank;
            }
            return h;
        }

        private static float SmoothBox(float x, float z, float x0, float x1, float z0, float z1, float blend)
        {
            float dx = Mathf.Max(0f, Mathf.Max(x0 - x, x - x1));
            float dz = Mathf.Max(0f, Mathf.Max(z0 - z, z - z1));
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            return 1f - JungleLandHeight.Step(0f, Mathf.Min(blend, 2.4f), d);
        }

        public readonly struct LampPlace
        {
            public readonly Vector3 at; public readonly bool warm, shadow, beacon; public readonly float range, candela;
            public LampPlace(float x, float y, float z, bool warm, float range, float candela, bool shadow = false, bool beacon = false)
            { at = new Vector3(x, y, z); this.warm = warm; this.range = range; this.candela = candela; this.shadow = shadow; this.beacon = beacon; }
        }

        public static readonly LampPlace[] Lamps =
        {
            // Temple stone braziers & work lamps
            new LampPlace(-26.5f, TempleSanctumY + 1.35f, 10f, true, 16f, 28000f, true),
            new LampPlace(-20.2f, TempleCourtyardY + 1.4f, 4.2f, true, 12f, 18000f),
            new LampPlace(-33.5f, TempleCourtyardY + 1.4f, 15.5f, true, 12f, 18000f),
            // Broken bridge sodium cages
            new LampPlace(-10.2f, BridgeY + 3.2f, -3.1f, true, 15f, 34000f),
            new LampPlace(9.4f, BridgeY + 3.2f, 3.1f, true, 15f, 34000f),
            // Airstrip & control hut floods + mast beacon
            new LampPlace(35.8f, 4.5f, -15.5f, true, 22f, 52000f, true),
            new LampPlace(35.8f, 4.5f, -21.5f, true, 18f, 38000f),
            new LampPlace(21.5f, 3.6f, -31.5f, true, 16f, 30000f),
            new LampPlace(40.2f, 8.6f, -16f, false, 8f, 6000f, false, true),
        };

        // Team spawns separated ~62 m; blocked from enemy sight by boulders, berms, ruins, and cargo stacks.
        public static readonly Vector3[] TeamA =
        {
            new Vector3(-28f, 0f, -32f), new Vector3(-25f, 0f, -34f), new Vector3(-22f, 0f, -31f),
            new Vector3(-31f, 0f, -29f), new Vector3(-20f, 0f, -35f), new Vector3(-34f, 0f, -33f),
        };
        public static readonly Vector3[] BackA =
        {
            new Vector3(21f, 0f, -34f), new Vector3(26f, 0f, -35f), new Vector3(31f, 0f, -33f), new Vector3(18f, 0f, -31f),
        };
        public static readonly Vector3[] TeamB =
        {
            new Vector3(14f, 0f, 33f), new Vector3(18f, 0f, 35f), new Vector3(22f, 0f, 32f),
            new Vector3(10f, 0f, 35f), new Vector3(26f, 0f, 34f), new Vector3(30f, 0f, 32f),
        };
        public static readonly Vector3[] BackB =
        {
            new Vector3(-22f, 0f, 34f), new Vector3(-17f, 0f, 33f), new Vector3(-27f, 0f, 32f), new Vector3(-13f, 0f, 35f),
        };
        public static readonly Vector3[] Duel =
        {
            new Vector3(-18f, TempleCourtyardY, -4f), new Vector3(15f, 0.3f, -11f),
            new Vector3(-15f, TempleCourtyardY, 20f), new Vector3(18f, 0.3f, 16f),
            new Vector3(-10f, BridgeY, 0.5f), new Vector3(29f, 0.3f, 4f),
        };
        public static readonly Vector3[] Ffa =
        {
            new Vector3(-35f, 0f, -32f), new Vector3(-20f, 0f, -30f), new Vector3(-13f, 0f, -20f), new Vector3(10f, 0f, -26f),
            new Vector3(25f, 0f, -33f), new Vector3(39f, 0f, -29f), new Vector3(39f, 0f, -6f), new Vector3(38f, 0f, 15f),
            new Vector3(28f, 0f, 32f), new Vector3(12f, 0f, 34f), new Vector3(-10f, 0f, 28f), new Vector3(-28f, 0f, 32f),
            new Vector3(-39f, 0f, 14f), new Vector3(-39f, 0f, -8f), new Vector3(-26.5f, TempleSanctumY, 10f), new Vector3(24.5f, AirstripY + 0.7f, 2f),
        };

        public static readonly Vector3[] Flags =
        {
            new Vector3(-4.5f, BridgeY, 0f),
            new Vector3(-26.5f, TempleSanctumY, 10f),
            new Vector3(24f, AirstripY, -7f),
            new Vector3(-21f, 0.3f, -27f),
            new Vector3(16f, 0.9f, 29f),
        };
        public static readonly string[] FlagNames = { "Broken Bridge", "Temple Sanctum", "Plane Wreck", "South Camp", "North Ridge" };

        public static readonly Vector3[] Crates =
        {
            new Vector3(-22f, 0f, -28f), new Vector3(17f, 0f, 28f), new Vector3(-31f, 0f, 6f), new Vector3(37.5f, 0f, -13f),
        };
        public static readonly Vector3[] GrenadeStations =
        {
            new Vector3(-10.5f, BridgeY, 0.5f), new Vector3(26f, AirstripY, -18f),
        };

        // One-way drop NavMeshLink pairs (start, end)
        public static readonly Vector3[] Drops =
        {
            new Vector3(-26.5f, TempleSanctumY, 2.2f), new Vector3(-26.5f, TempleCourtyardY, -1.5f),
            new Vector3(-32.8f, TempleSanctumY, 10f), new Vector3(-36.5f, TempleCourtyardY, 10f),
            new Vector3(36.2f, CommsDeckY, -12.5f), new Vector3(33.2f, AirstripY, -12.5f),
            new Vector3(-6.2f, BridgeY, 3.2f), new Vector3(-6.2f, -0.3f, 6.8f),
        };

        // Tree trunk positions (kept clear of runway center, temple floor, bridge deck, spawns)
        public static readonly Vector2[] CanopyRing =
        {
            new Vector2(-41f, -22f), new Vector2(-42f, -2f), new Vector2(-41f, 24f), new Vector2(-36f, 36f),
            new Vector2(-12f, 38f), new Vector2(4f, 37f), new Vector2(36f, 37f), new Vector2(41f, 22f),
            new Vector2(41f, 3f), new Vector2(41f, -31f), new Vector2(11f, -37f), new Vector2(-10f, -37f),
            new Vector2(-39f, -37f), new Vector2(-13f, -11f), new Vector2(-11f, 15f), new Vector2(11f, 14f),
            new Vector2(12f, -17f), new Vector2(13f, -30f), new Vector2(-15f, -27f), new Vector2(-14f, 26f),
        };

        // Event anchors
        public static readonly Vector3 TempleLintelStart = new Vector3(-19.5f, TempleSanctumY + 2.8f, 10f);
        public static readonly Vector3 TempleLintelEnd = new Vector3(-18.8f, TempleCourtyardY + 0.55f, 10f);
        public static readonly Vector3 BridgeSpanPivot = new Vector3(6.8f, BridgeY, 2.2f);
    }
}
