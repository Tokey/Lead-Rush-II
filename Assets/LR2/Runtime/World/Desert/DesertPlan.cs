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
        public static float WadiX(float z) => 2.5f * Mathf.Sin(z * 0.055f) - 2.0f;

        /// <summary>Middle of the banks: half the width of the riverbed as the maps draw it.</summary>
        public static float WadiHalfWidth(float z) => BedHalf(z) + 1.1f;

        /// <summary>Half width of the flat floor of the riverbed.</summary>
        public static float BedHalf(float z) => 4.25f + 0.35f * Mathf.Sin(z * 0.21f);

        /// <summary>1 where a way leads out of the riverbed (both banks), 0 where the bank is a steep cut.</summary>
        public static float RampAt(float z)
        {
            float Bell(float at) { float d = (z - at) / 3.2f; return Mathf.Exp(-d * d * d * d); }
            return Mathf.Max(Mathf.Max(Bell(-24f), Bell(-10f)), Mathf.Max(Bell(12f), Bell(26f)));
        }

        /// <summary>Where a bank starts (distance from the centre line) and how wide its slope is.</summary>
        public static void Bank(float x, float z, out float foot, out float span, out float ramp)
        {
            ramp = RampAt(z);
            float calm = LandNoise.Step(4f, 8f, Mathf.Abs(z - 1f));   // straight under the culvert
            float side = x < WadiX(z) ? 0f : 57f;
            float gully = (LandNoise.Value(z * 0.31f + side, side, 11) - 0.5f) * 1.1f + (LandNoise.Value(z * 1.1f + side, side, 12) - 0.5f) * 0.4f;
            foot = BedHalf(z) - ramp * 1.3f + gully * calm * (1f - ramp);
            // the flood cut a bay into the east bank where the back spawn (0, -35) stands: it was a ledge without a way off
            float d = (z + 35f) / 2.8f;
            if (side > 0f) foot += 1.8f * Mathf.Exp(-d * d * d * d);
            span = Mathf.Lerp(2.4f, 4.7f, ramp) + LandNoise.Step(52f, 90f, Mathf.Abs(z)) * 6f;
        }

        /// <summary>Shell craters: x, z, radius, depth. Shallow enough to walk through.</summary>
        public static readonly Vector4[] Craters =
        {
            new Vector4(-3.2f, -26f, 2.2f, 0.32f), new Vector4(0.6f, 21f, 1.7f, 0.26f), new Vector4(-4.6f, 38f, 2.6f, 0.36f),
            new Vector4(9.5f, -19f, 2.0f, 0.14f), new Vector4(14f, 2.5f, 1.7f, 0.12f), new Vector4(40f, -34f, 2.8f, 0.14f),
            new Vector4(30f, -12.5f, 1.6f, 0.10f), new Vector4(-6f, -39f, 2.4f, 0.14f), new Vector4(8f, 36f, 2.4f, 0.14f),
            new Vector4(43f, 16f, 2.3f, 0.14f), new Vector4(-44f, 36f, 2.6f, 0.30f), new Vector4(-44f, -39f, 2.2f, 0.26f),
            new Vector4(58f, -20f, 4.5f, 0.9f), new Vector4(66f, 34f, 3.6f, 0.7f), new Vector4(-20f, 58f, 4f, 0.8f),
            new Vector4(-6f, 59f, 3.6f, 0.8f), new Vector4(38f, 68f, 4f, 0.8f), new Vector4(-40f, 72f, 3f, 0.6f), new Vector4(-22f, -70f, 4f, 0.8f),
            new Vector4(71f, -5f, 4f, 0.8f), new Vector4(79f, 24f, 5f, 1f), new Vector4(36f, -62f, 5f, 1.0f), new Vector4(5f, 66f, 3.2f, 0.6f), new Vector4(-55f, -55f, 4f, 0.8f),
        };

        public const float CoreX = 52f, CoreZ = 48f, Cell = 0.5f;
        public const int CoreNx = 208, CoreNz = 192;
        private static float[] s_grid;

        /// <summary>Heights of the ground mesh inside the core square, one for each vertex.</summary>
        public static float[] Grid
        {
            get
            {
                if (s_grid != null) return s_grid;
                var g = new float[(CoreNx + 1) * (CoreNz + 1)];
                for (int iz = 0; iz <= CoreNz; iz++)
                    for (int ix = 0; ix <= CoreNx; ix++)
                        g[iz * (CoreNx + 1) + ix] = RawY(-CoreX + ix * Cell, -CoreZ + iz * Cell);
                // every second point of the rim lies on the line of its neighbours: the outer ground joins with half as many
                for (int ix = 1; ix < CoreNx; ix += 2)
                {
                    int lo = ix, hi = CoreNz * (CoreNx + 1) + ix;
                    g[lo] = (g[lo - 1] + g[lo + 1]) * 0.5f;
                    g[hi] = (g[hi - 1] + g[hi + 1]) * 0.5f;
                }
                for (int iz = 1; iz < CoreNz; iz += 2)
                {
                    int lo = iz * (CoreNx + 1), hi = lo + CoreNx;
                    g[lo] = (g[lo - CoreNx - 1] + g[lo + CoreNx + 1]) * 0.5f;
                    g[hi] = (g[hi - CoreNx - 1] + g[hi + CoreNx + 1]) * 0.5f;
                }
                return s_grid = g;
            }
        }

        /// <summary>The height of the ground as the mesh and its collider have it (inside the core square exactly).</summary>
        public static float GroundY(float x, float z)
        {
            float fx = (x + CoreX) / Cell, fz = (z + CoreZ) / Cell;
            if (fx < 0f || fz < 0f || fx > CoreNx || fz > CoreNz) return RawY(x, z);
            var g = Grid;
            int ix = Mathf.Min((int)fx, CoreNx - 1), iz = Mathf.Min((int)fz, CoreNz - 1);
            fx -= ix; fz -= iz;
            int i = iz * (CoreNx + 1) + ix;
            if (fx + fz <= 1f) return g[i] + fx * (g[i + 1] - g[i]) + fz * (g[i + CoreNx + 1] - g[i]);
            float h = g[i + CoreNx + 2];
            return h + (1f - fx) * (g[i + CoreNx + 1] - h) + (1f - fz) * (g[i + 1] - h);
        }

        /// <summary>1 on the levelled ground of the town (west) and of the oil field (east).</summary>
        public static float PadAt(float x, float z) => Mathf.Max(SmoothBox(x, z, -44f, -12.6f, -35f, 33f, 4f), SmoothBox(x, z, 10f, 45f, -38f, 36f, 4f));

        /// <summary>1 on the ground of the oil field, fading at its edges.</summary>
        public static float OilFieldAt(float x, float z) => SmoothBox(x, z, 12f, 50f, -42f, 40f, 7f);

        /// <summary>
        /// How far a stone has to go down so that it lies in the ground all round: its lower points in ten directions from the
        /// middle, the lowest of each against the ground under it. On a slope or the lip of a bank the far side would hang in the air.
        /// </summary>
        public static float Hang(System.Collections.Generic.IList<Vector3> points, Vector3 centre, float most)
        {
            const int Ways = 10;
            var low = new float[Ways];
            for (int i = 0; i < Ways; i++) low[i] = float.MaxValue;
            float reach = 0f;
            foreach (var p in points) reach = Mathf.Max(reach, (p.x - centre.x) * (p.x - centre.x) + (p.z - centre.z) * (p.z - centre.z));
            foreach (var p in points)
            {
                float dx = p.x - centre.x, dz = p.z - centre.z;
                if (p.y > centre.y || dx * dx + dz * dz < reach * 0.2f) continue;
                int way = Mathf.Min(Ways - 1, (int)((Mathf.Atan2(dz, dx) / (2f * Mathf.PI) + 0.5f) * Ways));
                low[way] = Mathf.Min(low[way], p.y - GroundY(p.x, p.z));
            }
            float worst = -1f;
            foreach (float g in low) if (g < float.MaxValue) worst = Mathf.Max(worst, g);
            return Mathf.Clamp(worst + 0.05f, 0f, most);
        }

        public static float RawY(float x, float z)
        {
            float h = 0.18f * Mathf.Sin(x * 0.08f) * Mathf.Cos(z * 0.07f);
            float pad = PadAt(x, z);
            // drifted sand between the levelled places
            h += (LandNoise.Fbm(x * 0.16f, z * 0.16f, 3) - 0.45f) * 0.34f * (1f - pad);
            h = Mathf.Lerp(h, 0.2f, pad);

            float edge = Mathf.Max(0f, Mathf.Max(Mathf.Abs(x) - (HalfX - 1f), Mathf.Abs(z) - (HalfZ - 1f)));
            if (edge > 0f)
            {
                float d = Mathf.Min(1f, edge / 380f);
                float rise = edge * 0.012f + Dunes(x, z) * LandNoise.Step(2f, 45f, edge) + 11f * d * d;
                // the old quarters of the town, the road and the refinery stand on level ground
                float level = Mathf.Max(Mathf.Max(SmoothBox(x, z, -128f, -40f, -62f, 62f, 26f), SmoothBox(x, z, 20f, 32f, -260f, 260f, 12f)),
                    SmoothBox(x, z, 150f, 290f, -95f, 105f, 40f));
                h += rise * (1f - level * 0.94f) + EastRidges(x, z);
            }

            // shell craters: a bowl and a thrown up rim
            foreach (var c in Craters)
            {
                float dx = x - c.x, dz = z - c.y, r = c.z;
                if (dx > r * 2f || dx < -r * 2f || dz > r * 2f || dz < -r * 2f) continue;
                float q = Mathf.Sqrt(dx * dx + dz * dz) / r * (1f + (LandNoise.Value(dx * 1.3f + c.x, dz * 1.3f, 5) - 0.5f) * 0.3f);
                if (q < 1f) h -= c.w * (1f - q * q) - c.w * 0.45f * q * q * q * q;
                else if (q < 1.8f) h += c.w * 0.45f * LandNoise.Step(1.8f, 1f, q);
            }

            // the dry riverbed: flat gravel floor, cut banks with a ledge, ramps at four places
            float rx = Mathf.Abs(x - WadiX(z));
            if (rx < 20f)
            {
                Bank(x, z, out float foot, out float span, out float ramp);
                float t = (rx - foot) / span;
                if (t < 1f)
                {
                    float bars = (LandNoise.Value(x * 0.5f, z * 0.17f, 21) - 0.5f) * 0.14f + (LandNoise.Value(x * 1.6f, z * 0.9f, 22) - 0.5f) * 0.05f;
                    float floor = WadiY + bars * LandNoise.Step(3f, 7f, Mathf.Abs(z - 1f));
                    foreach (var c in Craters)
                    {
                        if (Mathf.Abs(c.x - WadiX(c.y)) > 4f) continue;
                        float q = Mathf.Sqrt((x - c.x) * (x - c.x) + (z - c.y) * (z - c.y)) / c.z;
                        if (q < 1f) floor -= c.w * (1f - q * q);
                        else if (q < 1.6f) floor += c.w * 0.3f * LandNoise.Step(1.6f, 1f, q);
                    }
                    float k = 0f;
                    if (t > 0f)
                    {
                        // two cut faces with a ledge between them
                        float cut = t < 0.34f ? LandNoise.Step(0f, 0.34f, t) * 0.47f : t < 0.56f ? 0.47f + (t - 0.34f) * 0.25f : 0.525f + LandNoise.Step(0.56f, 0.9f, t) * 0.475f;
                        k = Mathf.Lerp(cut, t, ramp);
                    }
                    h = Mathf.Lerp(floor, h, k);
                }
            }
            return h;
        }

        /// <summary>Three bands of dune ridge between the east fence and the refinery: the flat there read as empty.</summary>
        private static float EastRidges(float x, float z)
        {
            if (x < 54f || x > 140f) return 0f;
            float h = 0f;
            for (int i = 0; i < 3; i++)
            {
                float at = i == 0 ? 58f : i == 1 ? 77f : 124f, tall = i == 0 ? 1.3f : i == 1 ? 2.6f : 4f;
                float cx = at + (LandNoise.Value(z * 0.035f, i * 3.1f, 35) - 0.5f) * 9f, d = (x - cx) / (x < cx ? 6f : 3.5f);
                if (d > -1f && d < 1f) h += tall * (1f - d * d) * (1f - d * d) * (0.25f + 0.95f * LandNoise.Value(z * 0.06f, i * 7.7f, 36));
            }
            return h;
        }

        /// <summary>Long dune crests with a soft, irregular outline: gentle to the wind, steep behind.</summary>
        private static float Dunes(float x, float z)
        {
            float warp = LandNoise.Fbm(x * 0.012f, z * 0.012f, 31) * 2.6f;
            float s = Mathf.Repeat((x * 0.82f + z * 0.38f) / 46f + warp, 1f);
            float a = s < 0.72f ? LandNoise.Step(0f, 0.72f, s) : 1f - LandNoise.Step(0.72f, 1f, s);
            float big = a * (1.2f + 5.5f * LandNoise.Value(x * 0.017f, z * 0.017f, 33));
            float s2 = Mathf.Repeat((x * 0.55f + z * 0.9f) / 17f + warp * 2.3f, 1f);
            float b = s2 < 0.7f ? LandNoise.Step(0f, 0.7f, s2) : 1f - LandNoise.Step(0.7f, 1f, s2);
            return big + b * 0.9f * LandNoise.Value(x * 0.05f, z * 0.05f, 34) - 1.2f;
        }

        private static float SmoothBox(float x, float z, float x0, float x1, float z0, float z1, float blend)
        {
            float dx = Mathf.Max(0f, Mathf.Max(x0 - x, x - x1));
            float dz = Mathf.Max(0f, Mathf.Max(z0 - z, z - z1));
            return 1f - LandNoise.Step(0f, blend, Mathf.Sqrt(dx * dx + dz * dz));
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
            new LampPlace(-20f, WaterTowerDeckY + 2.1f, 18f, true, 16f, 5000f),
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
