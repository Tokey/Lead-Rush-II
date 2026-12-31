using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>
    /// Single source of truth for Desert coordinates, dry riverbed (wadi) heightfield, landmarks, spawns, objectives, and lamps.
    /// Zero mosque or minaret silhouettes; vertical landmarks are an industrial water tower and a guyed lattice radio mast.
    /// </summary>
    public static class DesertPlan
    {
        public const string SceneName = "LR2_Desert";
        public const float HalfX = 48f, HalfZ = 44f;
        public const float KillY = -9f;
        public const float WadiY = -2.2f;
        public const float CulvertTopY = 0.4f;
        public const float RoofY = 3.8f;
        public const float WaterTowerDeckY = 5.2f;

        /// <summary>Winding dry riverbed centerline x(z).</summary>
        public static float WadiX(float z) => 4.0f * Mathf.Sin(z * 0.055f) - 2.0f;

        public static float WadiHalfWidth(float z) => 5.6f + 0.8f * Mathf.Sin(z * 0.08f);

        public static float GroundY(float x, float z)
        {
            float h = 0.18f * Mathf.Sin(x * 0.08f) * Mathf.Cos(z * 0.07f);

            // West mud-brick town pad
            float town = SmoothBox(x, z, -44f, -12f, -35f, 33f, 5f);
            h = Mathf.Lerp(h, 0.2f, town);

            // East oil field graded hardpack
            float oil = SmoothBox(x, z, 10f, 45f, -38f, 36f, 4f);
            h = Mathf.Lerp(h, 0.2f, oil);

            // Outer rolling sand dunes & desert mesas
            float edge = Mathf.Max(0f, Mathf.Max(Mathf.Abs(x) - (HalfX - 4f), Mathf.Abs(z) - (HalfZ - 4f)));
            if (edge > 0f)
            {
                float d = Mathf.Min(1f, edge / 260f);
                float dune = 3.8f * Mathf.Sin(x * 0.045f + z * 0.015f) + 2.4f * Mathf.Cos(z * 0.055f - x * 0.02f);
                float wadiOpen = 1f - 0.65f * Mathf.Exp(-Mathf.Pow((x - WadiX(z)) / 22f, 2f));
                h += (edge * 0.09f + dune * Mathf.Clamp01(edge / 30f) + 18f * d * d) * wadiOpen;
            }

            // Carve dry riverbed (wadi) with sloped egress ramps near z=-24, -10, +12, +26
            float rx = Mathf.Abs(x - WadiX(z));
            float rw = WadiHalfWidth(z);
            if (rx < rw + 4.8f)
            {
                float ramp = Mathf.Max(
                    Mathf.Max(Mathf.Exp(-Mathf.Pow((z + 24f) / 3.8f, 2f)), Mathf.Exp(-Mathf.Pow((z + 10f) / 3.8f, 2f))),
                    Mathf.Max(Mathf.Exp(-Mathf.Pow((z - 12f) / 3.8f, 2f)), Mathf.Exp(-Mathf.Pow((z - 26f) / 3.8f, 2f))));
                float slopeSpan = Mathf.Lerp(2.8f, 5.4f, ramp);
                float bank = 1f - Mathf.SmoothStep(rw - 1.4f, rw + slopeSpan, rx);
                h = Mathf.Lerp(h, WadiY, bank);
            }
            return h;
        }

        private static float SmoothBox(float x, float z, float x0, float x1, float z0, float z1, float blend)
        {
            float dx = Mathf.Max(0f, Mathf.Max(x0 - x, x - x1));
            float dz = Mathf.Max(0f, Mathf.Max(z0 - z, z - z1));
            return 1f - Mathf.SmoothStep(0f, blend, Mathf.Sqrt(dx * dx + dz * dz));
        }

        public readonly struct LampPlace
        {
            public readonly Vector3 at; public readonly bool warm, shadow, beacon; public readonly float range, candela;
            public LampPlace(float x, float y, float z, bool warm, float range, float candela, bool shadow = false, bool beacon = false)
            { at = new Vector3(x, y, z); this.warm = warm; this.range = range; this.candela = candela; this.shadow = shadow; this.beacon = beacon; }
        }

        public static readonly LampPlace[] Lamps =
        {
            // Market street hanging tungsten cage lanterns
            new LampPlace(-24f, 3.25f, -10f, true, 12f, 18000f),
            new LampPlace(-24f, 3.25f, 0f, true, 12f, 22000f),
            new LampPlace(-24f, 3.25f, 10f, true, 12f, 18000f),
            // Oil field sodium floods
            new LampPlace(22f, 5.2f, -20f, true, 22f, 48000f, true),
            new LampPlace(32f, 5.2f, 10f, true, 22f, 48000f),
            new LampPlace(22f, 4.6f, 26f, true, 18f, 32000f),
            // Water tower catwalk lamp & radio mast red aviation beacon
            new LampPlace(-20f, WaterTowerDeckY + 2.1f, 18f, true, 16f, 26000f),
            new LampPlace(18f, 28.4f, -18f, false, 10f, 8000f, false, true),
            new LampPlace(15.2f, 3.1f, -21f, true, 12f, 18000f),
        };

        public static readonly Vector3[] TeamA =
        {
            new Vector3(-32f, 0f, -31f), new Vector3(-28f, 0f, -33f), new Vector3(-24f, 0f, -30f),
            new Vector3(-35f, 0f, -29f), new Vector3(-22f, 0f, -34f), new Vector3(-30f, 0f, -35f),
        };
        public static readonly Vector3[] BackA =
        {
            new Vector3(-5f, 0f, -36f), new Vector3(0f, 0f, -35f), new Vector3(5f, 0f, -36f), new Vector3(13f, 0f, -34f),
        };
        public static readonly Vector3[] TeamB =
        {
            new Vector3(22f, 0f, 32f), new Vector3(26f, 0f, 34f), new Vector3(30f, 0f, 31f),
            new Vector3(18f, 0f, 35f), new Vector3(34f, 0f, 33f), new Vector3(28f, 0f, 35f),
        };
        public static readonly Vector3[] BackB =
        {
            new Vector3(-22f, 0f, 34f), new Vector3(-18f, 0f, 32f), new Vector3(-26f, 0f, 35f), new Vector3(-14f, 0f, 34f),
        };
        public static readonly Vector3[] Duel =
        {
            new Vector3(-16f, 0.2f, -8f), new Vector3(15f, 0.2f, 6f),
            new Vector3(-24f, 0.2f, 10f), new Vector3(26f, 0.2f, -14f),
            new Vector3(-2f, WadiY, 1f), new Vector3(26f, 0.2f, 12f),
        };
        public static readonly Vector3[] Ffa =
        {
            new Vector3(-38f, 0f, -28f), new Vector3(-22f, 0f, -29f), new Vector3(-8f, 0f, -31f), new Vector3(12f, 0f, -30f),
            new Vector3(32f, 0f, -32f), new Vector3(41f, 0f, -16f), new Vector3(41f, 0f, 6f), new Vector3(39f, 0f, 24f),
            new Vector3(26f, 0f, 33f), new Vector3(10f, 0f, 31f), new Vector3(-10f, 0f, 29f), new Vector3(-28f, 0f, 31f),
            new Vector3(-40f, 0f, 14f), new Vector3(-40f, 0f, -8f), new Vector3(-24f, 0.2f, 0f), new Vector3(26f, 0.2f, -6f),
        };

        public static readonly Vector3[] Flags =
        {
            new Vector3(0f, CulvertTopY, 1f),
            new Vector3(-24f, 0.2f, 0f),
            new Vector3(26f, 0.2f, -6f),
            new Vector3(-26f, 0.2f, -26f),
            new Vector3(26f, 0.2f, 26f),
        };
        public static readonly string[] FlagNames = { "Culvert Bridge", "Market Plaza", "Pump Field", "South Gate", "North Depot" };

        public static readonly Vector3[] Crates =
        {
            new Vector3(-26f, 0f, -24f), new Vector3(24f, 0f, 27f), new Vector3(-36f, 0f, 4f), new Vector3(37f, 0f, -14f),
        };
        public static readonly Vector3[] GrenadeStations =
        {
            new Vector3(-14f, 0.2f, -10f), new Vector3(16f, 0.2f, 8f),
        };

        public static readonly Vector3[] Drops =
        {
            new Vector3(-20f, WaterTowerDeckY, 15.2f), new Vector3(-20f, 0.2f, 11.2f),
            new Vector3(-33f, RoofY, -10f), new Vector3(-29f, 0.2f, -10f),
            new Vector3(-16f, RoofY, 6f), new Vector3(-12f, 0.2f, 6f),
        };

        // Radio mast boom event coordinates
        public static readonly Vector3 MastBoomStart = new Vector3(18f, 18.5f, -18f);
        public static readonly Vector3 MastBoomEnd = new Vector3(12.5f, 0.85f, -10.5f);
    }
}
