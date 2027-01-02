using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Desert
{
    /// <summary>
    /// The desert's day on the match clock (the same on every PC): a clear golden hour, dust haze building, the wall of a sand storm
    /// that comes in from the west, stands over the field and passes, and the evening clearing again. Warm throughout.
    /// </summary>
    public static class DesertWeather
    {
        /// <summary>Thin dust in the air (0 clear) and the storm itself, at a share of the match.</summary>
        public static void At(float share, out float haze, out float storm)
        {
            haze = share < 0.46f ? 0.45f * Ramp(0.2f, 0.44f, share) : share < 0.72f ? 0.45f : Mathf.Lerp(0.45f, 0f, Ramp(0.72f, 0.93f, share));
            storm = share < 0.6f ? Ramp(0.455f, 0.515f, share) : 1f - Ramp(0.67f, 0.77f, share);
        }

        /// <summary>Where the storm's front stands (metres east of the middle), and whether it is to be drawn.</summary>
        public static bool Front(float share, out float x, out float thick)
        {
            x = Mathf.Lerp(-180f, 200f, Mathf.InverseLerp(0.36f, 0.66f, share));     // over the field as the storm rises, and away east
            thick = Ramp(0.36f, 0.4f, share) * (1f - Ramp(0.62f, 0.66f, share));
            return thick > 0.01f;
        }

        private static float Ramp(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));
    }
}
