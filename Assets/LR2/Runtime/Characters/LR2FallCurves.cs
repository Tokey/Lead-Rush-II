using UnityEngine;

namespace LR2.Characters
{
    /// <summary>How hard a fall ends, by the height it came down (highest feet since the ground was left, minus where he lands).</summary>
    public enum LandGrade { None, Soft, Heavy }

    /// <summary>
    /// The numbers and curves of falls and landings (SPEC_FALLS), in one place for movement (what he may do), for the pose
    /// (<see cref="LR2Falls"/>) and for the offline check. Height in metres, time in seconds since touch-down.
    /// </summary>
    public static class LR2FallCurves
    {
        public const float SoftFrom = 0.5f, HeavyFrom = 2.4f;
        public const float JumpAfter = 0.35f;                   // a heavy landing: no jump before this
        public const float SlowFor = 0.55f, SlowTo = 0.35f;     // planar speed multiplier, from SlowTo back to 1

        // the roll (SPEC_FALLS 6)
        public const float RollFrom = 1.8f, RollSpeed = 3f, RollAngle = 45f;    // metres down, m/s over the ground, degrees from the look
        public const float RollEarly = 0.35f, RollLate = 0.10f;                 // the crouch before and after the touch-down
        public const float RollSeconds = LR2FallData.RollSeconds, RollSightAt = 0.55f, RollJumpAt = 0.50f;

        public static LandGrade Grade(float drop) => drop >= HeavyFrom ? LandGrade.Heavy : drop >= SoftFrom ? LandGrade.Soft : LandGrade.None;

        /// <summary>0 at the least heavy landing, 1 at the highest drop of the maps (5.2 m).</summary>
        public static float Hard(float drop) => Mathf.Clamp01((drop - HeavyFrom) / 2.8f);

        /// <summary>No sprint, fire, sight, reload, knife or grenade until so long after a heavy landing.</summary>
        public static float GunBusy(float drop) => 0.40f + 0.15f * Hard(drop);

        public static float HeavySpeed(float t) => Mathf.Lerp(SlowTo, 1f, Smooth(0f, SlowFor, t));

        /// <summary>The whole landing, after which nothing of it is left.</summary>
        public static float Length(LandGrade grade, float drop) =>
            grade == LandGrade.Heavy ? 0.60f + 0.20f * Hard(drop) : grade == LandGrade.Soft ? 0.45f : 0f;

        /// <summary>How deep the pelvis goes.</summary>
        public static float Depth(LandGrade grade, float drop) =>
            grade == LandGrade.Heavy ? 0.45f + 0.15f * Hard(drop) : grade == LandGrade.Soft ? Mathf.Min(0.27f, 0.06f + 0.09f * drop) : 0f;

        public static float BottomAt(LandGrade grade) => grade == LandGrade.Heavy ? 0.14f : 0.09f;

        /// <summary>
        /// The way down and up again, 0..1: a quarter sine to the bottom, then a critically damped way back, so the speed is 0
        /// at the bottom. The last part is faded to exactly 0 at the end of the landing.
        /// </summary>
        public static float Dip(LandGrade grade, float drop, float t, float bottom)
        {
            float length = Length(grade, drop);
            if (t < 0f || t >= length) return 0f;
            float d;
            if (t < bottom) d = Mathf.Sin(Mathf.PI * 0.5f * t / bottom);
            else
            {
                float x = (t - bottom) / (grade == LandGrade.Heavy ? 0.11f + 0.05f * Hard(drop) : 0.07f);
                d = (1f + x) * Mathf.Exp(-x);
            }
            return d * (1f - Smooth((grade == LandGrade.Heavy ? 0.7f : 0.6f) * length, length, t));
        }

        /// <summary>The eye comes down a little later than the hips on a high drop: under 3 cm a frame at 144 fps.</summary>
        public static float EyeBottomAt(LandGrade grade, float drop) => grade == LandGrade.Heavy ? 0.145f + 0.035f * Hard(drop) : 0.09f;

        public static float EyeDrop(LandGrade grade, float drop, float t) =>
            (grade == LandGrade.Heavy ? 0.8f : 0.6f) * Depth(grade, drop) * Dip(grade, drop, t, EyeBottomAt(grade, drop));

        /// <summary>The nod of the view, degrees down. A heavy one is over when the gun is free, so the sight is straight by then.</summary>
        public static float Nod(LandGrade grade, float drop, float t)
        {
            if (grade == LandGrade.Soft) return 2f * drop / HeavyFrom * Dip(grade, drop, t, BottomAt(grade));
            if (grade != LandGrade.Heavy) return 0f;
            return (8f + 4f * Hard(drop)) * HeavyNod(drop, t);
        }

        /// <summary>0..1 and back to 0 by <see cref="GunBusy"/>: the nod, and the bank toward the hand on the ground.</summary>
        public static float HeavyNod(float drop, float t)
        {
            const float Peak = 0.14f;
            if (t <= 0f) return 0f;
            return t < Peak ? Mathf.Sin(Mathf.PI * 0.5f * t / Peak) : 1f - Smooth(Peak, GunBusy(drop), t);
        }

        /// <summary>The left hand's way from the gun to the ground and back (0 on the gun).</summary>
        public static float Hand(float drop, float t) => Smooth(0.02f, 0.14f, t) * (1f - Smooth(0.30f, GunBusy(drop), t));

        /// <summary>The gun's way from the hands' place to the ribs and back.</summary>
        public static float GunAway(float drop, float t)
        {
            float free = GunBusy(drop);
            return Smooth(0f, 0.12f, t) * (1f - Smooth(free - 0.13f, free, t));
        }

        /// <summary>0 below a, 1 above b, smooth between.</summary>
        public static float Smooth(float a, float b, float t)
        {
            float x = Mathf.Clamp01((t - a) / Mathf.Max(1e-5f, b - a));
            return x * x * (3f - 2f * x);
        }
    }
}
