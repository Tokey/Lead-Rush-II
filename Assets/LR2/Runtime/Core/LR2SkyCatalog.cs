using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// B213: the CC0 sky HDRIs shipped in Resources/HDRI (Poly Haven, 4k Radiance .hdr, see THIRD_PARTY_ASSETS.md) and which
    /// map uses which. The numbers were measured from the files (Tools/hdri/hdri_measure.py):
    /// <list type="bullet">
    /// <item><c>sunAzimuth</c>, <c>sunElevation</c>: direction of the HDRI's sun as atan2(z, x) in the imported cube. The lat-long
    /// importer puts +Z at the image centre (HDRP's convention: atan2(z, x) = (0.5 - u) * 360 + 90 degrees), checked 12-12 with
    /// -lr2LightShots on Foundry, where the measured +X-centre values left the HDRI sun exactly 90 degrees from the light.</item>
    /// <item><c>clampLuminance</c>: the import clamps texels above this (the sun disc, up to 150 000), so the HDRI does not light
    /// the scene a second time next to the directional light; 0 = no disc, nothing clamped.</item>
    /// <item><c>skyLuxAtUnit</c>: horizontal illuminance of the clamped upper hemisphere at multiplier 1, which turns a target
    /// sky lux into the HDRISky multiplier (HDRP only measures this in the editor inspector, never at runtime).</item>
    /// <item><c>skyToSunRatio</c>: diffuse sky lux per lux of horizontal sun, from the HDRI itself where it has a sun.</item>
    /// </list>
    /// </summary>
    public static class LR2SkyCatalog
    {
        public sealed class Hdri
        {
            public string slug;
            public float sunAzimuth, sunElevation, clampLuminance, skyLuxAtUnit, skyToSunRatio;
            /// <summary>B323: the same photo with its land (Poly Haven's full version, 8k), or null. Same sky, same sun.</summary>
            public string landSlug;
            public string ResourcePath => "HDRI/" + slug + "_4k";
            public string LandResourcePath => string.IsNullOrEmpty(landSlug) ? null : "HDRI/" + landSlug;
        }

        /// <summary>
        /// B323 (user 12-18 12:02: "The bg looks like a joke. This has to look real damn. This looks like a cartoon."): the sky
        /// shows the photo's own land at the horizon instead of the drawn landscape of B317. Poly Haven's "puresky" files are the
        /// same photos with the ground painted out; the full 8k files keep the real fields, tree lines, hills and town. Measured
        /// 12-18 with Tools/hdri/hdri_measure.py: sun direction within 1.6 deg and upper-sky lux within 0.3 percent of the puresky
        /// files, so the sky and the sun light stay as they were. The 8k files (about 100 MB each) are not in git:
        /// Tools/hdri/fetch_land.py downloads them; without them the puresky sky is used. Live play only;
        /// <c>-lr2LandSky</c> in scripted runs, <c>-lr2NoLandSky</c> off.
        /// </summary>
        public static bool LandWanted => !LR2RunFlags.HasFlag("-lr2NoLandSky") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2LandSky"));

        public static readonly Hdri KloofendalPartlyCloudy = new Hdri
        { slug = "kloofendal_48d_partly_cloudy_puresky", landSlug = "kloofendal_48d_partly_cloudy_8k", sunAzimuth = 55.74f, sunElevation = 47.9f, clampLuminance = 104.66f, skyLuxAtUnit = 1.611f, skyToSunRatio = 0.51f };
        public static readonly Hdri AutumnField = new Hdri
        { slug = "autumn_field_puresky", landSlug = "autumn_field_8k", sunAzimuth = 53.75f, sunElevation = 29.1f, clampLuminance = 29.458f, skyLuxAtUnit = 0.900f, skyToSunRatio = 0.22f };
        public static readonly Hdri CitrusOrchardRoad = new Hdri
        { slug = "citrus_orchard_road_puresky", landSlug = "citrus_orchard_road_8k", sunAzimuth = 60.63f, sunElevation = 30.4f, clampLuminance = 0f, skyLuxAtUnit = 4.095f, skyToSunRatio = 0.40f };
        public static readonly Hdri OvercastSoil = new Hdri
        { slug = "overcast_soil_puresky", landSlug = "overcast_soil_8k", sunAzimuth = 101.76f, sunElevation = 34.9f, clampLuminance = 0f, skyLuxAtUnit = 4.670f, skyToSunRatio = 0.60f };

        // the same sky without its orchard land: the jungle has its own horizon
        public static readonly Hdri CitrusBroken = new Hdri
        { slug = "citrus_orchard_road_puresky", sunAzimuth = 60.63f, sunElevation = 30.4f, clampLuminance = 0f, skyLuxAtUnit = 4.095f, skyToSunRatio = 0.55f };

        // the desert too: the photo's meadows and trees do not belong behind its dunes (live play shows the land, scripted runs do not)
        public static readonly Hdri AutumnClear = new Hdri
        { slug = "autumn_field_puresky", sunAzimuth = 53.75f, sunElevation = 29.1f, clampLuminance = 29.458f, skyLuxAtUnit = 0.900f, skyToSunRatio = 0.22f };

        public static readonly Hdri[] All = { KloofendalPartlyCloudy, AutumnField, CitrusOrchardRoad, OvercastSoil };

        /// <summary>The HDRI of a scene (matched on sun height and mood), or null to keep the physical sky.</summary>
        public static Hdri ForScene(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return null;
            if (sceneName.Contains("Saltworks")) return CitrusOrchardRoad;      // low warm sun (21 deg)
            if (sceneName.Contains("Deadsector")) return OvercastSoil;         // overcast and rain
            if (sceneName.Contains("Foundry")) return AutumnField;             // sun 34 deg, HDRI sun 29 deg
            if (sceneName.Contains("TestRange")) return KloofendalPartlyCloudy; // sun 46 deg, HDRI sun 48 deg
            if (sceneName.Contains("Manhattan")) return CitrusOrchardRoad;      // B426: low warm sun under the storm front
            if (sceneName.Contains("Jungle")) return CitrusBroken;              // broken clouds after rain, the sun low
            if (sceneName.Contains("Desert")) return AutumnClear;               // B432: a clear evening with the sun in sight (the other one was a grey cloud deck)
            if (sceneName.Contains("AimLab")) return KloofendalPartlyCloudy;    // sun 52 deg
            if (sceneName.Contains("MainMenu")) return CitrusOrchardRoad;
            return null;
        }

        /// <summary>Clamp threshold for an imported file name (editor import uses it), 0 = none.</summary>
        public static float ClampFor(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return 0f;
            foreach (var h in All)
                if (fileName.StartsWith(h.slug, System.StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrEmpty(h.landSlug) && fileName.StartsWith(h.landSlug, System.StringComparison.OrdinalIgnoreCase)))
                    return h.clampLuminance;
            return 0f;
        }
    }
}
