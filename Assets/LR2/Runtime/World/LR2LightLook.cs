using LR2.Core;

namespace LR2.World
{
    /// <summary>
    /// 12-26, "make it photographic": the switches of the light, sky and wetness changes, so that before and after can be compared.
    /// <c>-lr2LightOld</c> puts all of them back. One at a time: <c>-lr2SkyOld</c> (brown cloud deck, one sky per map, old fog
    /// distance), <c>-lr2GradeOld</c> (darkness, warmth, sun colour, tone curve, vignette, contact darkening), <c>-lr2LampOld</c>
    /// (lamp colours, night gain, haze under lamps), <c>-lr2WetWallsOld</c> (walls as glossy as floors, a ring on every floor),
    /// <c>-lr2RainOld</c> (rain that falls at 20 m/s in long needles).
    /// Picture only: nothing here reaches play.
    /// </summary>
    internal static class LR2LightLook
    {
        private static bool? s_sky, s_grade, s_lamp, s_wet, s_rain, s_puddles;
        private static bool On(string off) => !LR2RunFlags.HasFlag("-lr2LightOld") && !LR2RunFlags.HasFlag(off) && !LR2GraphicsCli.LegacyLighting;
        public static bool Sky => s_sky ??= On("-lr2SkyOld");
        public static bool Grade => s_grade ??= On("-lr2GradeOld");
        public static bool Lamps => s_lamp ??= On("-lr2LampOld");
        public static bool Wet => s_wet ??= On("-lr2WetWallsOld");
        public static bool Rain => s_rain ??= On("-lr2RainOld");
        public static bool MapPuddles => s_puddles ??= On("-lr2MapPuddlesOld");
    }
}
