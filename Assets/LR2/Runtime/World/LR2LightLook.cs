using LR2.Core;

namespace LR2.World
{
    /// <summary>
    /// 12-26, "make it photographic": the switches of the light, sky and wetness changes, so that before and after can be compared.
    /// <c>-lr2LightOld</c> puts all of them back. One at a time: <c>-lr2SkyOld</c> (brown cloud deck, one sky per map, old fog
    /// distance), <c>-lr2GradeOld</c> (darkness, warmth, sun colour, tone curve, vignette, contact darkening), <c>-lr2LampOld</c>
    /// (lamp colours, night gain, haze under lamps), <c>-lr2WetWallsOld</c> (walls as glossy as floors, a ring on every floor),
    /// <c>-lr2RainOld</c> (rain that falls at 20 m/s in long needles), <c>-lr2MapLiftOld</c> (Foundry and Test Range as dark
    /// in the storm as their own materials make them), <c>-lr2PoolsOld</c> (small pools of light under lamps and fires), <c>-lr2HazeOld</c> (thicker ground haze drawn
    /// with half the steps, which showed a diagonal weave), <c>-lr2LensRainOld</c> (many round drops that stay on the lens),
    /// <c>-lr2BoltOld</c> (thick smooth bolt, and a strike that lights the scene flat like day).
    /// Picture only: nothing here reaches play.
    /// </summary>
    internal static class LR2LightLook
    {
        private static bool? s_bland, s_sky, s_grade, s_lamp, s_wet, s_rain, s_puddles, s_lift, s_pools, s_haze, s_drops, s_bolt;
        // the old looks are for comparing in the Research edition: in the released game everybody in a match sees the same light
        private static bool Asked(string off) => LR2Edition.Research && (LR2RunFlags.HasFlag("-lr2LightOld") || LR2RunFlags.HasFlag(off));
        private static bool On(string off) => !Asked(off) && !LR2GraphicsCli.LegacyLighting;
        public static bool Sky => s_sky ??= On("-lr2SkyOld");
        public static bool Grade => s_grade ??= On("-lr2GradeOld");
        /// <summary>The flat, pale picture of 12-26 to 12-27 (<c>-lr2BlandOld</c>), for comparing.</summary>
        public static bool Bland => s_bland ??= LR2Edition.Research && LR2RunFlags.HasFlag("-lr2BlandOld");
        public static bool Lamps => s_lamp ??= On("-lr2LampOld");
        public static bool Wet => s_wet ??= On("-lr2WetWallsOld");
        public static bool Rain => s_rain ??= On("-lr2RainOld");
        public static bool MapLift => s_lift ??= On("-lr2MapLiftOld");
        public static bool Pools => s_pools ??= On("-lr2PoolsOld");
        public static bool Haze => s_haze ??= On("-lr2HazeOld");
        public static bool Drops => s_drops ??= On("-lr2LensRainOld");
        public static bool Bolt => s_bolt ??= On("-lr2BoltOld");
        public static bool MapPuddles => s_puddles ??= On("-lr2MapPuddlesOld");
    }
}
