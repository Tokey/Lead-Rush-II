using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-23: what comes out of a wall, a blast or a fallen tower, as numbers for the simulation (<see cref="LR2DustCloud"/>). One event of the game
    /// becomes a few puffs: a place, a time, how much dust, how fast. All numbers one may want to change stand here (and in
    /// <see cref="LR2DustCloud.Tune"/>): <see cref="Much"/> is the gain of all of it. Numbers only: the offline pictures run the same code.
    /// </summary>
    internal static class LR2DustPlan
    {
        /// <summary>Gain of all dust. 1 = nothing can be seen through a fallen wall section for some three seconds. <c>-lr2DustGain X</c>.</summary>
        public static float Much = 1f;

        /// <summary>A bot makes out a soldier while at least this share of the light gets through the dust. The eye loses a man in motion at about a tenth.</summary>
        public static float BotsSee = 0.12f;

        public enum What : byte { Blast, Fuel, Torn, Seam, Landed, Fall, Walk, Round, Muzzle, Wreck }

        /// <summary>Something that happened. Times are those of the clock of the simulation.</summary>
        public struct Event
        {
            public float at;
            public What what;
            public Vector3 a, b;            // the line or the box it happened along (its two corners)
            public Vector3 way;             // unit vector: through the wall, along a round, where a tower was going
            public float size;              // m2 of wall, or as each kind says
            public float power;
            public Color colour;            // of the dust in white light, linear
            public int seed;
        }

        /// <summary>One source: a capsule from a to b that is there for some time.</summary>
        public struct Puff
        {
            public float from, seconds;
            public Vector3 a, b;
            public float radius;
            public float dust;              // 1/m in its middle when all of it is out; below 0: clears a way, share per second
            public Vector3 speed;           // it gives the air (m/s)
            public float outward;           // speed away from its middle line (m/s)
            public float share;             // of the air it takes along, in a sixtieth of a second
            public float heat, swell;       // lift in m/s2 per second; how fast it gets bigger, 1/s
            public float lumpy;
            public Color colour;
            public int seed;
        }

        /// <summary>The dust of what a wall is made of (as it looks in white light), linear.</summary>
        public static Color ColourOf(int kind)
        {
            switch (kind)
            {
                case 1: return new Color(0.49f, 0.345f, 0.27f, 1f);          // brick: red brown, with the mortar in it
                case 2: return new Color(0.66f, 0.61f, 0.545f, 1f);           // plaster on brick: nearly white, warm
                case 3: return new Color(0.40f, 0.30f, 0.20f, 1f);            // wood
                case 4: return new Color(0.27f, 0.22f, 0.18f, 1f);            // sheet metal: rust and paint
                default: return new Color(0.47f, 0.445f, 0.405f, 1f);         // concrete: grey
            }
        }

        private static readonly Color s_blast = new Color(0.25f, 0.23f, 0.205f, 1f), s_soot = new Color(0.045f, 0.042f, 0.04f, 1f);

        /// <summary>Single rounds chip and knock out bricks all the time: that stays the business of the small hit effects (owner: thin, so that aiming
        /// feels sharp). Only what is larger than this (m2) smokes here, also inside a cloud that is there.</summary>
        public const float LeastTorn = 0.4f, LeastLanded = 0.3f;

        /// <summary>How large a cell a cloud needs for this, in cells of the level (1: 0.2 m, 2: 0.4 m); 0: this starts no cloud, it only goes into one that is there.</summary>
        public static int Starts(in Event e)
        {
            switch (e.what)
            {
                case What.Fall: return e.power > 0.3f ? 2 : 1;
                case What.Torn: return e.size > LeastTorn ? 1 : 0;
                case What.Seam: return e.size > 0.5f ? 1 : 0;
                case What.Landed: return e.size > 0.9f ? 1 : 0;
                case What.Wreck: return e.size > 1.2f ? 1 : 0;
                default: return 0;
            }
        }

        /// <summary>How far from its place the dust of an event has come after some seconds (m); 0: it brings none.</summary>
        public static float Wide(in Event e, float age)
        {
            switch (e.what)
            {
                case What.Fall: return 5f + Vector3.Distance(e.a, e.b) * 0.5f + 14f * e.power * (1f - Mathf.Exp(-age / 2f));
                case What.Blast: case What.Fuel: return 3f + 3.5f * (1f - Mathf.Exp(-age / 2f));
                case What.Torn: case What.Seam: case What.Landed: case What.Wreck: return 3f + 5f * (1f - Mathf.Exp(-age / 3f)) * Mathf.Clamp01(0.4f + e.size * 0.3f);
                default: return 0f;
            }
        }

        private static float Some(int n) => Mathf.Repeat(Mathf.Sin(n * 12.9898f) * 43758.547f, 1f);

        public static void Add(in Event e, List<Puff> to)
        {
            Vector3 mid = (e.a + e.b) * 0.5f, box = e.b - e.a;
            box = new Vector3(Mathf.Abs(box.x), Mathf.Abs(box.y), Mathf.Abs(box.z));
            // the longer flat side of the box is the way along the wall
            Vector3 along = box.x >= box.z ? new Vector3(box.x * 0.5f, 0f, 0f) : new Vector3(0f, 0f, box.z * 0.5f);
            float k = Much;
            switch (e.what)
            {
                case What.Blast:
                {
                    // the pressure first: whatever hangs there is swept out, through holes and doors
                    Vector3 c = e.a + Vector3.up * 0.45f;
                    float p = e.power;
                    to.Add(new Puff { from = e.at, seconds = 0.07f, a = c, b = c, radius = 1.35f * p, swell = 34f, outward = 13f, share = 0.75f, heat = 26f, dust = 1.5f * k, lumpy = 0.75f, colour = s_blast, seed = e.seed });
                    // dirt and dust of the ground in a ring, and the smoke of the charge that goes up
                    to.Add(new Puff { from = e.at + 0.03f, seconds = 0.22f, a = e.a + Vector3.up * 0.2f, b = e.a + Vector3.up * 0.25f, radius = 1.8f * p, outward = 6f, share = 0.3f, dust = 1.0f * k, lumpy = 0.9f, colour = Color.Lerp(s_blast, e.colour, 0.6f), seed = e.seed + 1 });
                    to.Add(new Puff { from = e.at + 0.06f, seconds = 0.7f, a = c, b = c + Vector3.up * 0.7f, radius = 0.75f, speed = Vector3.up * 2.4f, share = 0.10f, heat = 5f, dust = 0.9f * k, lumpy = 0.8f, colour = s_blast, seed = e.seed + 2 });
                    break;
                }
                case What.Fuel:
                {
                    Vector3 c = e.a + Vector3.up * 0.8f;
                    float p = Mathf.Clamp(e.power, 0.5f, 2.5f);
                    to.Add(new Puff { from = e.at, seconds = 0.12f, a = c, b = c, radius = 1.3f * p, swell = 22f, outward = 9f, share = 0.6f, heat = 40f, dust = 1.2f * k, lumpy = 0.7f, colour = s_soot, seed = e.seed });
                    to.Add(new Puff { from = e.at + 0.1f, seconds = 5f, a = e.a + Vector3.up * 0.4f, b = e.a + Vector3.up * 1f, radius = 0.6f * p, speed = Vector3.up * 2.2f, share = 0.05f, heat = 9f, dust = 7f * k, lumpy = 0.8f, colour = s_soot, seed = e.seed + 1 });
                    break;
                }
                case What.Torn:
                {
                    // masonry ground to powder: a jet out of the far side, a smaller one back
                    float s = Mathf.Clamp(e.size, 0.05f, 6f), r = Mathf.Clamp(0.28f + 0.16f * Mathf.Sqrt(s), 0.28f, 0.8f), thick = Mathf.Clamp01(0.25f + s * 0.45f);
                    float v = 10f * Mathf.Clamp(e.power, 0.4f, 2f);
                    Vector3 l = along * 0.7f, high = new Vector3(0f, Mathf.Max(0f, box.y * 0.5f - r * 0.5f), 0f);
                    int rows = box.y > 1.4f ? 2 : 1;
                    for (int i = 0; i < rows; i++)
                    {
                        Vector3 c = mid + (rows == 1 ? Vector3.zero : high * (i == 0 ? -0.6f : 0.6f));
                        to.Add(new Puff { from = e.at, seconds = 0.24f, a = c - l + e.way * (r * 0.9f), b = c + l + e.way * (r * 0.9f), radius = r, speed = e.way * v, outward = 3f, swell = 16f, share = 0.6f, dust = 5f * thick * k, lumpy = 0.85f, colour = e.colour, seed = e.seed + i * 3 });
                        to.Add(new Puff { from = e.at + 0.02f, seconds = 0.30f, a = c - l - e.way * (r * 0.9f), b = c + l - e.way * (r * 0.9f), radius = r, speed = e.way * (-0.65f * v), outward = 5f, swell = 16f, share = 0.5f, dust = 4f * thick * k, lumpy = 0.9f, colour = e.colour, seed = e.seed + i * 3 + 1 });
                    }
                    // single jets shoot out ahead of it and pull the cloud into fingers: a break is never one ball
                    for (int i = 0; i < 6; i++)
                    {
                        float back = i < 4 ? 1f : -1f, a = Some(e.seed + i * 13), u = Some(e.seed + i * 29 + 5), w = Some(e.seed + i * 41 + 9);
                        Vector3 side = along.sqrMagnitude > 1e-4f ? along.normalized : Vector3.Cross(Vector3.up, e.way);
                        Vector3 d = (e.way * back + side * ((a - 0.5f) * 1.5f) + Vector3.up * (u * 0.75f - 0.2f)).normalized;
                        Vector3 c = mid + along * ((w - 0.5f) * 1.2f) + Vector3.up * ((u - 0.5f) * box.y * 0.5f) + e.way * (back * 0.3f);
                        to.Add(new Puff { from = e.at + 0.03f * w, seconds = 0.26f + 0.12f * a, a = c, b = c + d * (1.1f + 0.9f * w), radius = 0.30f, speed = d * (v * (back > 0f ? 1.9f : 1.4f) * (0.7f + 0.5f * u)), share = 0.55f, dust = 3.4f * thick * k, lumpy = 0.6f, colour = e.colour, seed = e.seed + 20 + i });
                    }
                    // it goes on trickling out of the hole
                    if (s > 0.4f) to.Add(new Puff { from = e.at + 0.2f, seconds = 2.2f, a = mid - l, b = mid + l, radius = r * 0.8f, speed = Vector3.down * 0.7f + e.way * 0.3f, share = 0.03f, dust = 1.3f * thick * k, lumpy = 1f, colour = e.colour, seed = e.seed + 7 });
                    break;
                }
                case What.Seam:
                {
                    // the section lets go: dust along its edge, then it drops and presses the air out on both sides of its foot
                    float s = Mathf.Clamp(e.size, 0.2f, 14f), thick = Mathf.Clamp01(0.35f + s * 0.16f);
                    Vector3 top = mid + Vector3.up * (box.y * 0.5f - 0.1f), foot = mid - Vector3.up * (box.y * 0.5f - 0.35f);
                    for (int i = 0; i < 2; i++)
                    {
                        float side = i == 0 ? 1f : -1f;
                        to.Add(new Puff { from = e.at, seconds = 0.35f, a = top - along + e.way * (side * 0.35f), b = top + along + e.way * (side * 0.35f), radius = 0.5f, speed = e.way * (side * 3.2f) + Vector3.down * 1.2f, share = 0.3f, dust = 3f * thick * k, lumpy = 0.9f, colour = e.colour, seed = e.seed + i });
                        to.Add(new Puff { from = e.at + 0.10f, seconds = 0.45f, a = mid - along * 0.9f + e.way * (side * 0.4f), b = mid + along * 0.9f + e.way * (side * 0.4f), radius = 0.65f, speed = e.way * (side * 1.8f) + Vector3.down * 3.5f, share = 0.25f, dust = 2.8f * thick * k, lumpy = 1f, colour = e.colour, seed = e.seed + 4 + i });
                        // the falling front of masonry drives a flat jet ahead of itself
                        to.Add(new Puff { from = e.at + 0.42f, seconds = 0.35f, a = foot - along * 0.9f + e.way * (side * 0.55f), b = foot + along * 0.9f + e.way * (side * 0.55f), radius = 0.65f, speed = e.way * (side * (7.5f + 3f * thick)) + Vector3.up * 1.6f, swell = 9f, share = 0.45f, dust = 6f * thick * k, lumpy = 0.85f, colour = e.colour, seed = e.seed + 8 + i });
                    }
                    // and the heap smokes
                    to.Add(new Puff { from = e.at + 0.8f, seconds = 6f, a = foot - along, b = foot + along, radius = 0.8f, speed = Vector3.up * 0.8f, share = 0.03f, heat = 0.3f, dust = 3.2f * thick * k, lumpy = 1f, colour = e.colour, seed = e.seed + 15 });
                    break;
                }
                case What.Landed:
                {
                    float s = Mathf.Clamp(e.size, 0.02f, 4f), hard = Mathf.Clamp(e.power / 5f, 0.35f, 1.5f), r = Mathf.Clamp(0.3f + 0.22f * Mathf.Sqrt(s), 0.3f, 0.8f);
                    Vector3 foot = new Vector3(mid.x, e.a.y + 0.15f, mid.z), l = along * 0.6f;
                    to.Add(new Puff { from = e.at, seconds = 0.14f, a = foot - l, b = foot + l, radius = r, outward = 4.2f * hard, speed = Vector3.up * 0.7f, share = 0.35f, dust = 2.4f * Mathf.Clamp01(0.12f + s * 0.8f) * hard * k, lumpy = 0.8f, colour = e.colour, seed = e.seed });
                    break;
                }
                case What.Wreck:
                {
                    float s = Mathf.Clamp(e.size, 0.1f, 4f);
                    to.Add(new Puff { from = e.at, seconds = 0.15f, a = mid - along * 0.5f, b = mid + along * 0.5f, radius = Mathf.Clamp(box.y * 0.5f, 0.35f, 0.9f), outward = 4f, share = 0.4f, dust = 1.2f * Mathf.Clamp01(0.3f + s * 0.2f) * k, lumpy = 0.9f, colour = e.colour, seed = e.seed });
                    break;
                }
                case What.Fall:
                {
                    // tons that land: the air under them leaves as a flat jet to both sides and drags the dust 15 to 25 m over the ground
                    float p = Mathf.Clamp(e.power, 0.2f, 1.2f);
                    Vector3 half = (e.b - e.a) * 0.5f, c = mid + Vector3.up * 0.7f;
                    float wide = Mathf.Max(e.size, 0.5f) + 0.9f;
                    Vector3 flat = new Vector3(half.x, 0f, half.z), across = flat.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, flat).normalized : Vector3.right;
                    to.Add(new Puff { from = e.at, seconds = 0.30f, a = c - half, b = c + half, radius = wide, swell = 11f * p, outward = 18f * p, speed = e.way * (5f * p) + Vector3.up * 0.5f, share = 0.65f, dust = 3.2f * p * k, lumpy = 0.7f, colour = e.colour, seed = e.seed });
                    for (int i = 0; i < 2; i++)
                    {
                        Vector3 d = across * (i == 0 ? 1f : -1f);
                        to.Add(new Puff { from = e.at + 0.12f, seconds = 1.0f, a = mid - half + d * (wide + 0.8f) + Vector3.up * 0.9f, b = mid + half + d * (wide + 2.6f) + Vector3.up * 0.9f, radius = 1.4f, speed = d * (24f * p) + e.way * (3.5f * p) + Vector3.up * 2.2f, swell = 2.5f * p, share = 0.45f, dust = 3.6f * p * k, lumpy = 0.85f, colour = e.colour, seed = e.seed + 3 + i });
                    }
                    // a cloud over the blow, and what goes on coming out of the heap
                    to.Add(new Puff { from = e.at + 0.08f, seconds = 0.8f, a = c - half * 0.8f, b = c + half * 0.8f, radius = wide, speed = Vector3.up * (11f * p), share = 0.22f, heat = 1.6f, dust = 3.0f * p * k, lumpy = 0.9f, colour = e.colour, seed = e.seed + 5 });
                    to.Add(new Puff { from = e.at + 0.7f, seconds = 9f, a = mid - half + Vector3.up * 0.8f, b = mid + half + Vector3.up * 0.8f, radius = wide, speed = Vector3.up * 0.9f, share = 0.03f, heat = 0.3f, dust = 6f * p * k, lumpy = 1f, colour = e.colour, seed = e.seed + 6 });
                    break;
                }
                case What.Muzzle:
                    to.Add(new Puff { from = e.at, seconds = 0.05f, a = e.a + e.way * 0.25f, b = e.a + e.way * 1.3f, radius = 0.30f, speed = e.way * (9f * e.power), outward = 2.5f * e.power, share = 0.5f, seed = e.seed });
                    break;
                case What.Round:
                    // the air follows a round, and what it throws aside leaves a hole as wide as a hand for a moment. Bots look through this grid: a
                    // wider or longer puff lets them see sooner. The wide tunnel that the player sees is drawn by the shader (LR2_Dust.hlsl).
                    to.Add(new Puff { from = e.at, seconds = 0.05f, a = e.a, b = e.b, radius = 0.20f, speed = e.way * 10f, outward = 4f, share = 0.5f, dust = -90f, seed = e.seed });
                    break;
                case What.Walk:
                    // a man takes the air along and leaves a lane that closes behind him
                    to.Add(new Puff { from = e.at, seconds = e.size, a = e.a + Vector3.up * 0.25f, b = e.b + Vector3.up * 1.5f, radius = 0.42f, speed = e.way * (1.0f * e.power), outward = 0.8f * e.power, share = 0.5f, dust = -4f * e.power, seed = e.seed });
                    break;
            }
        }
    }
}
