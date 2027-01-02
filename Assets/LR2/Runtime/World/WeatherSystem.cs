using System;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Random = UnityEngine.Random;

namespace LR2.World
{
    public enum WeatherKind { DuskClear, Overcast, Drizzle, Thunderstorm, Fog }

    [Serializable]
    public class WeatherPreset
    {
        public string name = "Weather";
        public WeatherKind kind;
        [Tooltip("Sun intensity multiplier (1 = the map's configured sun).")]
        [Range(0f, 1.5f)] public float sun = 1f;
        [Tooltip("Fog density multiplier (2 = twice as thick).")]
        [Range(0.3f, 6f)] public float fog = 1f;
        [Range(0f, 1f)] public float rain;
        [Range(0f, 1f)] public float wind = 0.3f;
        [Tooltip("Lightning strikes per minute.")]
        [Range(0f, 12f)] public float lightning;
        [Tooltip("Exposure compensation offset (negative = darker).")]
        [Range(-2f, 1f)] public float exposure;
        public Color fogTint = new Color(0.6f, 0.68f, 0.66f);
    }

    /// <summary>
    /// Fully dynamic weather: cycles through presets (dusk, overcast, drizzle, thunderstorm, fog) with smooth
    /// transitions. Drives the sun, volumetric fog density/tint, exposure, rain particles (+ procedural rain hiss),
    /// wind (WindZone + plant sway), lightning flashes with distance-delayed thunder. Everything is editable here.
    /// </summary>
    public class WeatherSystem : MonoBehaviour
    {
        public static float Wind { get; private set; } = 0.3f;
        public static WeatherSystem Instance { get; private set; }
        /// <summary>12-22, <see cref="LR2LevoStrike"/>: how near the storm cell is that brings the lightning of the match, 0..1. It thickens the
        /// clouds one sees (<see cref="SkyCloudMotion"/>) and nothing else: sun, sky light, exposure and lamps stay as the map has them at
        /// that moment, and the map's own deck does not close any further while the cell is there, so nobody is harder to see for
        /// it (12-23). It brings no rain. And the gust that runs ahead of it, on top of the wind.</summary>
        internal static float StormCell, Gust;
        private float _cellGone = -999f;
        /// <summary>B213: the sun light this system dims for storms, and its storm-free intensity (the HDRI sky lux is derived from
        /// it, so a settings change mid-storm does not bake the storm into the sky's base).</summary>
        public Light SunLight => sun;
        public float BaseSunIntensity => _baseSun;

        /// <summary>The sun of a map that is built at load: a weather that stood in the scene before has read the scene's own sun.</summary>
        public void SetBaseSun(float lux)
        {
            Debug.Log($"[LR2] weather: base sun {_baseSun:F0} -> {lux:F0} lux");
            _baseSun = lux;
        }

        [Header("Cycle")]
        public bool dynamicCycle = true;
        public bool randomStart = false;
        public int startPreset = 0;
        [Tooltip("How long a weather state holds before changing (seconds, random in range).")]
        public Vector2 holdTime = new Vector2(70f, 150f);
        [Tooltip("Seconds to blend from one weather into the next.")]
        public float transitionTime = 30f;
        public WeatherPreset[] presets =
        {
            new WeatherPreset { name = "Dusk", kind = WeatherKind.DuskClear, sun = 1f, fog = 1f, wind = 0.25f },
            new WeatherPreset { name = "Overcast", kind = WeatherKind.Overcast, sun = 0.55f, fog = 1.6f, wind = 0.45f, exposure = -0.04f, fogTint = new Color(0.55f, 0.6f, 0.62f) },
            new WeatherPreset { name = "Drizzle", kind = WeatherKind.Drizzle, sun = 0.54f, fog = 2.2f, rain = 0.45f, wind = 0.55f, exposure = -0.02f, fogTint = new Color(0.5f, 0.56f, 0.6f) },
            new WeatherPreset { name = "Thunderstorm", kind = WeatherKind.Thunderstorm, sun = 0.45f, fog = 2.8f, rain = 1f, wind = 1f, lightning = 1.5f, exposure = -0.05f, fogTint = new Color(0.42f, 0.47f, 0.52f) },
            new WeatherPreset { name = "Fog", kind = WeatherKind.Fog, sun = 0.58f, fog = 4.5f, wind = 0.1f, exposure = -0.03f, fogTint = new Color(0.66f, 0.7f, 0.7f) },
        };

        [Header("Scene references (wired by the map builder)")]
        public Light sun;
        public Light lightning;
        public Volume globalVolume;
        public WindZone windZone;
        public ParticleSystem rain;
        public AudioClip[] thunderClips;
        [Range(0f, 1f)] public float rainVolume = 0.5f;
        public float maxRainRate = 5000f;
        public float lightningLux = 9000f;

        public string CurrentName => presets.Length > 0 ? presets[_to].name : "-";
        public WeatherKind ActiveWeatherKind => presets.Length > 0 ? presets[_to].kind : WeatherKind.DuskClear;
        public float EffectiveRain { get; private set; }
        public float LightningFlash => _flash;
        /// <summary>B281: how far the thunderstorm has come in, 0..1 (0 in automated runs without the new look).</summary>
        public float StormDeep => _stormDeep;
        internal LR2StormFx StormFx => _stormFx;
        internal float _stormDeep;      // internal, with s_darkAt and _blend: a replay sets them from the log
        private LR2StormFx _stormFx;
        private bool _stormFxTried;
        // B281: the light of a thunderstorm at its full weight (numbers after the flags, for picture runs)
        private static float? s_stormSun, s_stormSkyEv, s_stormSkyMul, s_stormEv, s_stormBounce;
        private static float StormSun => s_stormSun ??= Num("-lr2StormSun", LR2LightLook.Grade ? 0.12f : 0.06f);
        private static float StormSkyEv => s_stormSkyEv ??= Num("-lr2StormSkyEv", 0f);
        // 12-19 (user: "the maps lights needs to drastically change a lot when its fully overcast. its not as dark... its needs to
        // be very dark and the lights in the game should shine through" and "super dark when its not so the lights the muzzle and
        // what not pops"): the eye adapts back to most of the light the storm takes, so what is left of the change is what the
        // compensation takes off. 1.9 stops (storm) and 1 (deck) read as a dull afternoon; now 3 and 2.4.
        private static float StormSkyMul => s_stormSkyMul ??= Num("-lr2StormSkyMul", 3f);
        private static float StormEv => s_stormEv ??= Num("-lr2StormEv", (LR2LightLook.Grade ? 2.35f : 3f) + (LR2StormFx.War ? 0.08f : 0f));
        private static float? s_stormRain;
        private static float StormRain => s_stormRain ??= Num("-lr2StormRain", 0.2f);   // the rain is drawn without the eye: dimmer with the darker storm
        private float _rainDimmed;
        private static float StormBounce => s_stormBounce ??= Num("-lr2StormBounce", LR2LightLook.Grade ? 0.6f : 0.4f);
        // B286 (user 12-17: "make it like a dark evening .... not all maps." / "or just add clouds to make it dark" / "then thunderstorm
        // and stuff"): on Foundry and Deadsector a heavy cloud deck shuts the sun out from the first second, and the thunderstorm of
        // B281 comes in after about a minute. The weather there turns between storm, drizzle and the dark deck and never clears.
        // Sun and sky give a small part of their light, so lamps, fires and muzzle flashes carry the picture.
        // -lr2Dark 0|1 sets it by hand; the other numbers are for picture runs.
        // everybody in a match sees the same light: the numbers are for picture runs of the Research edition
        private static float Num(string flag, float normal) => LR2.Core.LR2Edition.Research ? LR2.Core.LR2RunFlags.Number(flag, normal) : normal;
        private static float? s_darkSun, s_darkSky, s_darkEv, s_darkKelvin;
        private static float DarkSun => s_darkSun ??= Num("-lr2DarkSun", LR2LightLook.Grade ? 0.10f : 0.05f);
        private static float DarkSky => s_darkSky ??= Num("-lr2DarkSky", LR2LightLook.Grade ? 0.07f : 0.04f);
        private static float DarkEv => s_darkEv ??= Num("-lr2DarkEv", LR2LightLook.Grade ? 1.95f : 2.4f);
        // 12-26: under the same numbers Foundry and Test Range came out far darker and flatter than Deadsector (dark brick and
        // concrete against its whitewash, its lower sun on the walls), so they get exposure, sky and bounce back in the dark
        private float _liftEv, _liftSky = 1f, _liftBounce = 1f;
        // and a pale sun through the deck for a lit and an unlit side, and on Foundry a thin cool haze that parts near from far
        private float _liftSun = 1f, _liftHaze;
        private void SetLift(string scene)
        {
            if (!s_newLook || !LR2LightLook.MapLift) return;
            // B426: between towers the dark takes everything below the second floor, so a lot of it comes back
            if (scene == "LR2_Manhattan") { _liftEv = Num("-lr2LiftEv", 1.05f); _liftBounce = Num("-lr2LiftBounce", 2.4f); _liftSky = Num("-lr2LiftSky", 2f); return; }
            if (scene == "LR2_Jungle") { _liftEv = Num("-lr2LiftEv", 0.6f); _liftBounce = Num("-lr2LiftBounce", 2.1f); _liftSky = Num("-lr2LiftSky", 1.4f); return; }
            if (scene == "LR2_Desert") { _liftEv = 0f; _liftBounce = 1.0f; _liftSky = 1.0f; return; }
            if (scene == "LR2_Deadsector")
            {
                // 12-26: the photographed surfaces are darker than what they replaced, and its shadowed sides sank into black. More light
                // off the surroundings and a raised black (LR2LookDirector), a little less exposure so that the lit parts stay where
                // they were (-lr2DeadOld: as before)
                if (LR2.Core.LR2Edition.Research && LR2.Core.LR2RunFlags.HasFlag("-lr2DeadOld")) return;
                // 01-01: measured in the thick of the storm, 39 to 80 % of the picture was nearly black at -0.3 / 1.5; 1 to 29 % at these
                _liftEv = Num("-lr2LiftEv", 0.7f);
                _liftBounce = Num("-lr2LiftBounce", 3.0f);
                return;
            }
            // B420: with the darker storm the corners of Saltworks were plain black (no lift there before): a little of it back
            if (scene == "LR2_Saltworks" && LR2StormFx.War) { _liftEv = Num("-lr2LiftEv", 0.55f); _liftBounce = Num("-lr2LiftBounce", 2.5f); return; }
            bool foundry = scene == "LR2_Foundry";
            if (!foundry && scene != "LR2_TestRange") return;
            _liftEv = Num("-lr2LiftEv", foundry ? 0.6f : 0.75f);
            _liftSky = Num("-lr2LiftSky", foundry ? 2.5f : 0.75f);
            _liftBounce = Num("-lr2LiftBounce", foundry ? 6.5f : 2.6f);
            _liftSun = Num("-lr2LiftSun", foundry ? 3f : 3.5f);
            _liftHaze = Num("-lr2LiftHaze", foundry ? 70f : 0f);
        }
        // 01-02, check of V106: with ray tracing gone (the governor takes it under load) Foundry in the storm was close to black, the gun and
        // the ground could hardly be told apart. The dark maps were lifted with ray traced bounce light; the raster picture gets its own share.
        // Deadsector gets little: at Foundry's numbers its storm looked like an overcast day
        private static float? s_rasterEv, s_rasterBounce;
        private float RasterEv => _darkRaster ? s_rasterEv ??= Num("-lr2RasterDarkEv", _isFoundry ? 0.7f : 0.2f) : 0f;
        private float RasterBounce => _darkRaster ? s_rasterBounce ??= Num("-lr2RasterDarkBounce", _isFoundry ? 1.6f : 1.15f) : 1f;
        private bool _darkRaster => DarkMap(gameObject.scene.name) && LR2.Core.LR2RayTracingController.IndirectScale < 1f;
        private static float? s_clearLift, s_goldLift, s_nightBounce;
        /// <summary>12-19 (user: "it needs to be brighter when the sun is out, brighter than now, golden hour ish"): stops added
        /// under an open sky (none in the dark), and more in the golden light at the end of a match.</summary>
        private static float ClearLift => s_clearLift ??= Num("-lr2ClearLift", 0.35f);
        private static float GoldLift => s_goldLift ??= Num("-lr2GoldLift", 0.25f);
        /// <summary>Share of the bounce light left under the full dark deck (the storm has its own, StormBounce).</summary>
        private static float NightBounce => s_nightBounce ??= Num("-lr2NightBounce", LR2LightLook.Grade ? 0.8f : 0.6f);
        /// <summary>0 in clear light, 1 under the full deck or in the storm: lamps burn brighter with it and fill lights with no
        /// fixture fade (LR2Lamp, LR2FillLights). 0 in scripted runs without -lr2Look.</summary>
        public static float Night { get; private set; }
        private static float DarkKelvin => s_darkKelvin ??= Num("-lr2DarkKelvin", LR2LightLook.Grade ? 6500f : 5600f);
        private static float? s_sunWarm, s_darkWarm;
        /// <summary>User 12-17 20:30: "while not dark, suns rays should hit yellow". The colour of the sun on a dark map while the
        /// deck is thin (before the storm and after it).</summary>
        private static float SunWarmKelvin => s_sunWarm ??= Num("-lr2SunWarmKelvin", LR2LightLook.Grade ? 3500f : 3300f);
        private static float? s_goldExtra, s_goldKelvin, s_goldHaze;
        /// <summary>White balance the golden end adds, per map: Saltworks has a warmer sun and less sky in view than the others.</summary>
        private float _goldExtra = 30f;
        private static float GoldExtraOf(string scene) => scene == "LR2_Foundry" ? 30f : scene == "LR2_Saltworks" ? 10f : scene == "LR2_Desert" ? 8f : 27f;
        private static float GoldKelvin => s_goldKelvin ??= Num("-lr2GoldKelvin", 2800f);
        /// <summary>How far the warm haze of the golden end reaches, in metres (0: none). It warms the sky near the horizon, which
        /// the photo has deep blue down to the ground.</summary>
        private static float GoldHaze => s_goldHaze ??= LR2LightLook.Grade ? Num("-lr2GoldHaze", 520f) : 0f;
        private static float? s_goldWarm;
        /// <summary>User 12-17 20:38, on the picture of the match start: "maybe golden hour yello ?". While the deck is thin the white
        /// balance of the picture goes this far to the warm side.</summary>
        private static float GoldWarm => s_goldWarm ??= Num("-lr2GoldWarm", LR2LightLook.Grade ? 10f : 18f);
        /// <summary>User 12-17 20:31: "looks very bluish". Under the deck all light comes from the blue of the sky; the white
        /// balance of the picture goes this far to the warm side at full deck weight.</summary>
        private static float DarkWarm => s_darkWarm ??= Num("-lr2DarkWarm", LR2LightLook.Grade ? 2f : 26f);
        private float _dark, _darkMap, _arcLast, _arcStarted, _arcHandsOffUntil;
        private bool _forced;
        private int _startPreset;
        /// <summary>B286: how much of the dark deck hangs over the map before the match (the middle has all of it, the end is set per map).</summary>
        private const float ArcBefore = 0.12f;
        internal static float? s_darkAt;
        /// <summary>The rain of a match that is replayed, as its log has it (null: the rain of the weather and of its showers).</summary>
        internal static float? s_rainAt;
        /// <summary><c>-lr2RainAt 1</c> pins the rain (0 to 1), <c>-lr2RainFrom 20</c> starts it so many seconds after the map has loaded (dry until
        /// then): to watch what rain does, for one thing to the fires.</summary>
        private static float? s_rainSet, s_rainFrom;
        private static float RainSet => s_rainSet ??= Num("-lr2RainAt", -1f);
        private static float RainFrom => s_rainFrom ??= Num("-lr2RainFrom", 0f);
        /// <summary><c>-lr2DarkAt 0.5</c> pins the place in the match the weather is drawn for (0 start, 1 end), for pictures.</summary>
        private static float DarkAt => s_darkAt ??= Num("-lr2DarkAt", -1f);
        /// <summary>0 on a map with open sky, 1 on a map that is played under the dark deck.</summary>
        public float DarkSkyWeight => _dark;
        /// <summary>A map under a dry clear sky (the desert): no opening shower at the start of a match.</summary>
        public bool DryMap => City.LR2City.Key(gameObject.scene) == Desert.DesertPlan.SceneName;
        // for the match log's once-a-second WORLD row, with StormDeep, EffectiveRain, Night and LightningFlash
        /// <summary>Weight of the dark cloud deck now, 0..1.</summary>
        public float Darkness => _dark;
        /// <summary>Weight of the clear yellow light at the end of a match now, 0..1.</summary>
        public float Gold => _gold;
        private static bool DarkMap(string scene) => scene == "LR2_Foundry" || scene == "LR2_Deadsector";

        /// <summary>
        /// B286 (user 12-17 20:33: "during the last 7% of the match the sky should be clear with yellow rays hitting. not for all the
        /// maps tho all the maps shopuld have some variation"): the weather of a match, one story per map.
        /// </summary>
        private struct MatchArc
        {
            /// <summary>Weight of the cloud deck in the middle of the match (1 = the dark evening of Foundry).</summary>
            public float deck;
            /// <summary>Weight of the deck in the last 7 % (0 = clear sky).</summary>
            public float deckAtEnd;
            public WeatherKind build, middle, ease, end;
            /// <summary>The last 7 % are clear with yellow light.</summary>
            public bool goldEnd;
        }
        private MatchArc _arc;
        private bool _jungle;
        private float _gold;
        private static MatchArc ArcOf(string scene)
        {
            switch (scene)
            {
                // dark evening, thunderstorm, and a clear yellow end
                case "LR2_Foundry": return new MatchArc { deck = 1f, deckAtEnd = 0f, build = WeatherKind.Overcast, middle = WeatherKind.Thunderstorm, ease = WeatherKind.Overcast, end = WeatherKind.DuskClear, goldEnd = true };
                // dark and wet from start to end: drizzle, thunderstorm, drizzle. The sky does not open
                case "LR2_Deadsector": return new MatchArc { deck = 1f, deckAtEnd = 0.5f, build = WeatherKind.Drizzle, middle = WeatherKind.Thunderstorm, ease = WeatherKind.Drizzle, end = WeatherKind.Overcast };
                // a grey afternoon with rain in the middle, not dark, and a clear yellow end
                case "LR2_Saltworks": return new MatchArc { deck = 0.6f, deckAtEnd = 0f, build = WeatherKind.Overcast, middle = WeatherKind.Drizzle, ease = WeatherKind.Overcast, end = WeatherKind.DuskClear, goldEnd = true };
                // B306 (user 12-18: "test range also needs similar weather stuff, lights, and rain etc..."): a grey range, drizzle, a
                // thunderstorm in the middle, drizzle again, and a clear yellow end (until 12-18: fog in the middle, no rain)
                case "LR2_TestRange": return new MatchArc { deck = 0.9f, deckAtEnd = 0f, build = WeatherKind.Drizzle, middle = WeatherKind.Thunderstorm, ease = WeatherKind.Drizzle, end = WeatherKind.DuskClear, goldEnd = true };
                // B426, Manhattan: dusk under a storm front that only comes on. Low sun under the deck at the start, then rain, then
                // lightning, and no clearing at the end. The deck is thinner than Foundry's: street canyons are dark by themselves
                case "LR2_Manhattan": return new MatchArc { deck = 0.7f, deckAtEnd = 0.7f, build = WeatherKind.Drizzle, middle = WeatherKind.Thunderstorm, ease = WeatherKind.Thunderstorm, end = WeatherKind.Thunderstorm };
                // B431, Jungle: warm humid rain and thunderstorm arc, easing slightly late.
                // after rain: the sun low through broken clouds, a dark rain phase from 40 to 72 % of the match, gold at the end
                case "LR2_Jungle": return new MatchArc { deck = 0.45f, deckAtEnd = 0f, build = WeatherKind.DuskClear, middle = WeatherKind.Drizzle, ease = WeatherKind.Overcast, end = WeatherKind.DuskClear, goldEnd = true };
                // B432, Desert: dry clear sky; sandstorm is driven by DesertSandstorm.
                case "LR2_Desert": return new MatchArc { deck = 0f, deckAtEnd = 0f, build = WeatherKind.DuskClear, middle = WeatherKind.DuskClear, ease = WeatherKind.DuskClear, end = WeatherKind.DuskClear };
            }
            return default;
        }
        private int PresetOf(WeatherKind kind) { for (int i = 0; i < presets.Length; i++) if (presets[i].kind == kind) return i; return -1; }
        public float CloudStormWeight { get; private set; }
        public float Wetness { get; internal set; }
        public bool CameraIndoors => _cameraIndoors;
        public bool IsNearRainPlaying => _rainNear != null && _rainNear.isPlaying;
        public bool IsHighRainPlaying => rain != null && rain.isPlaying;
        public int WetSurfaceCount => _wetMats.Count + _wetTerrainLayers.Count;

        private struct WetMatRecord
        {
            /// <summary>Road and pavement of Manhattan: under a film of water, so that they mirror lamps, fires and screens.</summary>
            public bool street; public float origBump;
            public Material mat;
            public bool isClothOrGear;
            public float exposure;      // B306: share of the rain this surface gets (1 under the open sky, less under a roof)
            public bool upright;         // a wall, a container side: water runs off it, so it darkens and stays mostly matt
            public bool hasBaseColor; public Color origColor;
            public bool hasSmoothness; public float origSmoothness;
            public bool hasRemapMin; public float origRemapMin;
            public bool hasRemapMax; public float origRemapMax;
            public bool hasCoatMask; public float origCoatMask;
            // B306: the building shader graph of the factory pack (S_Base_Buildings_Props): a tint, and a roughness value that it uses
            // where the material takes no texture inputs
            public bool isGraph; public Color origTint; public bool roughUsed; public float origRough;
        }

#pragma warning disable 0649
        private struct WetTerrainLayerRecord
        {
            public TerrainLayer layer;
            public float origSmoothness;
            public Color origDiffuseMax;
            public bool asSurface;      // darkens and shines like the wet materials, not like the other layers
        }
#pragma warning restore 0649

        private struct VisorDrop
        {
            public float x, y, speed, size, alpha, aspect;
        }

        private readonly System.Collections.Generic.List<WetMatRecord> _wetMats = new System.Collections.Generic.List<WetMatRecord>(64);
        private readonly System.Collections.Generic.List<WetTerrainLayerRecord> _wetTerrainLayers = new System.Collections.Generic.List<WetTerrainLayerRecord>(16);
        private readonly System.Collections.Generic.List<(Renderer renderer, Material[] origShared)> _swappedRenderers = new System.Collections.Generic.List<(Renderer, Material[])>(128);
        private readonly System.Collections.Generic.List<Material> _runtimeWetMatClones = new System.Collections.Generic.List<Material>(64);
        private bool _wetTargetsCollected;
        private bool _isFoundry, _city;
        private readonly LR2MapPuddles _mapPuddles = new LR2MapPuddles();
        private float _appliedWetness = -1f;
        private float _thunderStart = -999f;
        private float _thunderRainUntil = -999f;
        private float _thunderRainBoost;

        private ParticleSystem _splashBurstPS;
        private ParticleSystem _puddleRipplePS;
        private Texture2D _rainStreakTex;
        private Texture2D _rippleRingTex;
        private Texture2D _dropletTex;
        private Material _runtimeRainMat;
        /// <summary>A map's own word on its falling drops: times as wide, as opaque, as bright. Against bright mist the usual ones are less
        /// than a pixel at a fifth of its opacity, and the picture's gathering over frames wipes them out. Back to one when a map goes.</summary>
        public static Vector3 StreakGain = Vector3.one;
        private Vector3 _streakGain = Vector3.one;

        private Material _runtimeSplashMat;
        private Material _runtimeRippleMat;
        private AudioClip _procThunderClip;
        private ParticleSystem.EmitParams _splashEmit;
        private ParticleSystem _rainNear; // B93
        private bool _cameraIndoors;
        private ParticleSystem.EmitParams _rippleEmit;
        private float _splashAcc;
        private readonly VisorDrop[] _visorDrops = new VisorDrop[18];
        private bool _visorInited;

        private int _from, _to;
        internal float _blend = 1f;
        private float _blendTime, _nextChange, _nextStrike = float.MaxValue;
        private float _baseSun, _baseMfp, _baseExposure, _baseHdriExposure, _baseHdriMult, _basePhysExposure, _basePhysAerosol, _baseIndirectDiffuse = 2.25f;
        private Fog _fog;
        private Exposure _exposureOverride;
        private float _baseEvMin, _baseEvMax;
        /// <summary>The picture may not get brighter than this exposure (EV100) while the player aims (<see cref="LR2AimExposure"/>).</summary>
        public float ExposureFloor { get; set; } = float.NegativeInfinity;
        /// <summary>B423: the picture may not get darker than this exposure (EV100) just after a blast near the eye.</summary>
        public float ExposureCeiling { get; set; } = float.PositiveInfinity;
        private HDRISky _hdriSky;
        private readonly LR2WeatherSky _weatherSky = new LR2WeatherSky();
        private float _baseFogFar, _baseFogTop;
        /// <summary>0 the map's own photographed sky, 1 the overcast photo (LR2WeatherSky).</summary>
        internal float OvercastSky => _weatherSky.Share;
        private PhysicallyBasedSky _physSky;
        private IndirectLightingController _ilc;
        private AudioSource _rainSource;
        private AudioLowPassFilter _rainLowPass;
        private Combatant _cachedLocalCombatant;
        private SoldierController _cachedLocalSoldier;
        private float _nextIndoorsCheck;
        private Vector3 _lastIndoorsPos;
        private float _flash;
        private readonly System.Random _noise = new System.Random();
        private bool _startLogged;
        private int _strikesLogged;

        private void Awake()
        {
            Instance = this;
            if (sun != null) _baseSun = sun.intensity;
            string key = City.LR2City.Key(gameObject.scene);       // B426: the run-time Manhattan stands in the Aim Lab's scene
            _city = key == City.CityPlan.SceneName;
            _arc = ArcOf(key);
            _isFoundry = gameObject.scene.name == "LR2_Foundry";
            if (_arc.deck <= 0f && key != Desert.DesertPlan.SceneName) _arc = new MatchArc { deck = 1f, deckAtEnd = 0f, build = WeatherKind.Overcast, middle = WeatherKind.Thunderstorm, ease = WeatherKind.Overcast, end = WeatherKind.DuskClear, goldEnd = true, };
            _darkMap = s_newLook ? Mathf.Clamp01(Num("-lr2Dark", ArcOf(key).deck)) : 0f;
            _jungle = key == "LR2_Jungle";
            _dark = _jungle ? 0f : _darkMap * ArcBefore;
            SetLift(key);
            _goldExtra = GoldExtraOf(key);
            float extra = Num("-lr2GoldExtra", -1000f);
            s_goldExtra = extra > -999f ? extra : (float?)null;
            _arcStarted = Time.time;
            if (globalVolume != null)
            {
                var profile = globalVolume.profile; // runtime copy, assets stay untouched
                profile.TryGet(out _fog);
                profile.TryGet(out _exposureOverride);
                profile.TryGet(out _hdriSky);
                profile.TryGet(out _physSky);
                profile.TryGet(out _ilc);
                if (_fog != null) { _baseMfp = _fog.meanFreePath.value; _baseFogFar = _fog.maxFogDistance.value; _baseFogTop = _fog.maximumHeight.value; }
                if (_exposureOverride != null) { _baseExposure = _exposureOverride.compensation.value; _baseEvMin = _exposureOverride.limitMin.value; _baseEvMax = _exposureOverride.limitMax.value; }
                if (_ilc != null) _baseIndirectDiffuse = Mathf.Max(1.25f, _ilc.indirectDiffuseLightingMultiplier.value);
                if (_hdriSky != null)
                {
                    _baseHdriExposure = _hdriSky.exposure.value > 5f ? _hdriSky.exposure.value : 10.2f;
                    _baseHdriMult = _hdriSky.multiplier.value;
                }
                if (_physSky != null)
                {
                    float ev = _physSky.exposure.value;
                    _basePhysExposure = (ev >= -2f && ev <= 2f) ? ev : 0.0f;
                    _basePhysAerosol = _physSky.aerosolDensity.value;
                }
            }
            if (lightning != null) lightning.intensity = 0f;
            _from = _to = Mathf.Clamp(randomStart ? Random.Range(0, presets.Length) : startPreset, 0, Mathf.Max(0, presets.Length - 1));
            _nextChange = Time.time + Random.Range(holdTime.x, holdTime.y);
            _startPreset = _to;
            // B93 (user 11-19 00:27: "the rain is not visible at all. make it cinematic, visible, realism focused")
            maxRainRate = Mathf.Clamp(Mathf.Max(maxRainRate, 3400f), 2400f, 4200f);
            if (lightningLux < 2500f) lightningLux = 18000f;
            CreateRainAudio();
            EnsureRealisticRainRig();
            LR2.Core.LR2RayTracingController.SkyChanged += RebindSky;   // B213: the sky can switch to the HDRI at runtime
        }

        /// <summary>B213: storms and lightning drive the HDRI sky only while it is the shown sky (the controller adds it at runtime
        /// and rewrites its multiplier on every settings change, which becomes the new storm base).</summary>
        private void RebindSky()
        {
            if (globalVolume == null) return;
            var profile = globalVolume.profile;
            if (profile == null) return;
            _hdriSky = null;
            if (profile.TryGet(out VisualEnvironment ve) && ve.skyType.value == (int)SkyType.HDRI && profile.TryGet(out HDRISky h))
            {
                _hdriSky = h;
                _baseHdriExposure = h.exposure.value > 5f ? h.exposure.value : 10.2f;
                _baseHdriMult = h.multiplier.value;
            }
            _weatherSky.Bind(_hdriSky, _baseHdriMult);
        }

        private void OnDestroy()
        {
            Night = 0f;
            LR2.Core.LR2RayTracingController.SkyChanged -= RebindSky;
            if (Instance == this) { Instance = null; LR2LookDirector.WeatherWarm = 0f; }
            RestoreWetSurfaces();
            _mapPuddles.Destroy();
            _weatherSky.Release();
            if (_rainStreakTex != null) Destroy(_rainStreakTex);
            if (_rippleRingTex != null) Destroy(_rippleRingTex);
            if (_dropletTex != null) Destroy(_dropletTex);
            if (_runtimeRainMat != null) Destroy(_runtimeRainMat);
            if (_runtimeSplashMat != null) Destroy(_runtimeSplashMat);
            if (_runtimeRippleMat != null) Destroy(_runtimeRippleMat);
            if (_procThunderClip != null) Destroy(_procThunderClip);
            if (_stormFx != null) _stormFx.Destroy();
        }

        private void OnApplicationQuit() => RestoreWetSurfaces();

        /// <summary>The weather that is there or on its way, as the match log names it.</summary>
        internal string TargetName => presets.Length > 0 ? presets[_to].name : "";

        /// <summary>QA / features page: switch to the first preset of <paramref name="kind"/> immediately (no blend).</summary>
        public bool ForceWeatherNow(WeatherKind kind)
        {
            for (int i = 0; i < presets.Length; i++)
            {
                if (presets[i].kind != kind) continue;
                int before = _to;
                _from = _to = i;
                _blend = 1f;
                _blendTime = 0f;
                _forced = true;                                  // a tool set the weather: the match no longer moves it
                _nextChange = Time.time + Random.Range(holdTime.x, holdTime.y);
                if (i != before) LogWeather(presets[before].name, 0f, "tool");
                return true;
            }
            return false;
        }

        /// <summary>Force a weather state (blends over transitionTime). <paramref name="by"/> says who asked, for the match log:
        /// arc, key, cycle or tool.</summary>
        public void SetWeather(int index, float blendSeconds = 0f, string by = "tool")
        {
            if (presets.Length == 0) return;
            _from = _to;
            _to = Mathf.Clamp(index, 0, presets.Length - 1);
            _blend = 0f;
            _blendTime = blendSeconds;
            _nextChange = Time.time + transitionTime + Random.Range(holdTime.x, holdTime.y);
            if (_to != _from) LogWeather(presets[_from].name, blendSeconds > 0f ? blendSeconds : transitionTime, by);
        }

        // ---- match log: the weather changes what a player can see, and the player can change it (F7)
        private void LogWeather(string from, float blendSeconds, string by)
        {
            if (!LR2.Core.GameEvents.WorldLogWanted) return;
            LR2.Core.GameEvents.RaiseWorldLog(new LR2.Core.WorldLogEvent
            {
                type = "WEATHER", item = presets[_to].name,
                extra = FormattableString.Invariant($"from={from};blend_s={blendSeconds:0.##};by={by}")
            });
        }

        /// <summary>One row with the weather a match starts in: the map set it before anything listened.</summary>
        private void LogStartWeather()
        {
            bool logging = LR2.Core.GameEvents.WorldLogWanted;
            if (logging)
            {
                var mm = LR2.Game.MatchManager.Instance;
                logging = mm == null || mm.State == LR2.Core.MatchState.Playing;
            }
            if (logging && !_startLogged) LogWeather("", 0f, "start");
            _startLogged = logging;
        }

        /// <summary>A replay whose log holds the lightning of the match: the storm throws no bolts of its own (LR2StormFx).</summary>
        internal static bool StrikesFromLog;

        internal void StrikeFromLog(Vector3 at)
        {
            if (_stormFx != null && at != Vector3.zero) _stormFx.StrikeAt(ActiveViewCamera(), at, LR2Levolution.IsTop(at));     // (the flash of the old look has no place)
        }

        /// <summary>12-22: the bolt on the large thing of the map; false when this run draws no bolts (the fall comes all the same).</summary>
        internal bool StrikeThing(Vector3 top)
        {
            var cam = ActiveViewCamera();
            if (_stormFx == null || cam == null) return false;
            // -lr2BoltCueNear: a film's bolt cue draws it as a strike of the storm's own (ground light, flash in the view), for pictures
            _stormFx.StrikeAt(cam, top, !LR2.Core.LR2RunFlags.HasFlag("-lr2BoltCueNear"));
            return true;
        }

        /// <summary>12-22: a flash and its thunder in that direction, so many metres away.</summary>
        internal void Thunderhead(Vector3 toward, float metres) => _stormFx?.Thunderhead(ActiveViewCamera(), toward, metres);

        private void LogStrike(Vector3 at)
        {
            if (LR2.Core.GameEvents.WorldLogWanted)
                LR2.Core.GameEvents.RaiseWorldLog(new LR2.Core.WorldLogEvent { type = "LIGHTNING", position = at });
        }

        /// <summary>
        /// B286 (user 12-17 20:20: "make the weather clear up on the last 20% of the match... so first 20% weather start to get bad,
        /// 60% mid, weather is bad, last 20% weather starts becoming clearer."): on a map with the dark deck the weather follows
        /// the match clock. Before the match: the map's own weather under a thin deck. First fifth: the deck closes and the
        /// thunderstorm comes in. Middle three fifths: thunderstorm under the full deck. Last fifth: the rain stops, the deck
        /// thins, and the match ends in the first clear light.
        /// </summary>
        private void FollowMatch()
        {
            float length = 480f, p;
            var mm = LR2.Game.MatchManager.Instance;
            if (DarkAt >= 0f) p = Mathf.Clamp01(DarkAt);
            else if (mm != null && mm.Settings != null && mm.Settings.timeLimitSeconds > 1f)
            {
                length = mm.Settings.timeLimitSeconds;
                if (mm.State == LR2.Core.MatchState.Playing)
                    p = _arcLast = Mathf.Max(_arcLast, Mathf.Clamp01(1f - mm.TimeRemaining / length));   // extra time does not turn the weather back
                else if (mm.State == LR2.Core.MatchState.Ended) p = Mathf.Max(_arcLast, 0.999f);
                else p = _arcLast = 0f;
            }
            else p = Mathf.Clamp01((Time.time - _arcStarted) / length);                             // a map without a match: eight minutes

            // the deck is at its end weight when the last 7 % begin
            float want = p < 0.2f ? Mathf.Lerp(ArcBefore, 1f, Mathf.SmoothStep(0f, 1f, p / 0.2f))
                : p > 0.8f ? Mathf.Lerp(1f, _arc.deckAtEnd, Mathf.SmoothStep(0f, 1f, (p - 0.8f) / 0.13f)) : 1f;
            // Jungle: the sun stays out for the first part of the match, the rain cell comes over in the middle
            if (_jungle) want = Mathf.SmoothStep(0f, 1f, (p - 0.38f) / 0.14f) * (1f - Mathf.SmoothStep(0f, 1f, (p - 0.70f) / 0.16f));
            float gold = _arc.goldEnd ? Mathf.SmoothStep(0f, 1f, (p - 0.87f) / 0.06f) : 0f;
            _gold = DarkAt >= 0f ? gold : Mathf.MoveTowards(_gold, gold, Time.deltaTime / 6f);
            // the deck never jumps, also when a new match sets the clock back
            float deck = _darkMap * want;
            if (DarkAt >= 0f) _dark = deck;
            else
            {
                // the light stays what it was when the storm cell came (a match that points end early can have it while the deck still
                // closes); afterwards the deck closes slowly
                bool cell = StormCell > 0.01f;
                if (cell) { _cellGone = Time.time; deck = Mathf.Min(deck, _dark); }
                _dark = Mathf.MoveTowards(_dark, deck, Time.deltaTime / (deck > _dark && Time.time - _cellGone < 60f ? 45f : 8f));
            }
            if (_jungle && _liftEv != 0f)
            {
                float rainy = Mathf.Clamp01(_dark / 0.25f);
                _liftEv = Num("-lr2LiftEv", Mathf.Lerp(0.6f, 1.35f, rainy));
                _liftBounce = Num("-lr2LiftBounce", Mathf.Lerp(2.1f, 2.6f, rainy));
                _liftSky = Num("-lr2LiftSky", Mathf.Lerp(1.4f, 2.2f, rainy));
            }
            // Foundry: the 10 of warmth its grade lost comes back under an open sky only, so its storm stays neutral
            float open = 1f - Mathf.SmoothStep(0f, 1f, _dark);
            float ofMap = LR2LightLook.Grade && _isFoundry ? 10f : 0f;
            LR2LookDirector.WeatherWarm = DarkWarm * _dark + (GoldWarm + ofMap) * open + (LR2LightLook.Grade ? s_goldExtra ?? _goldExtra : 8f) * _gold;

            if (_forced || Time.time < _arcHandsOffUntil || _blend < 1f && !(_city && DarkAt >= 0f) || StormCell > 0.01f && DarkAt < 0f && p < 0.8f) return;
            // the change to the end weather starts early enough to be over when the last 7 % begin
            int next = p <= 0f ? _startPreset
                : p < (_jungle ? 0.40f : 0.09f) ? PresetOf(_arc.build)
                : p < (_jungle ? 0.72f : 0.80f) ? PresetOf(_arc.middle)
                : p < 0.865f ? PresetOf(_arc.ease)
                : PresetOf(_arc.end);
            if (next < 0 || next == _to) return;
            SetWeather(next, DarkAt >= 0f ? 0.1f : Mathf.Clamp(length * (p < 0.8f ? 0.095f : 0.06f), 6f, 60f), "arc");
        }

        // 12-26: the fires of the maps lay a pool about twice as wide in the dark. Once, when the map's fires have lit.
        private bool _poolsDone;
        private static float? s_firePool;
        // strong only on the two maps of dark materials: on the others the eye closed down to it and the whole picture went orange
        private static float FirePool => s_firePool ??= Num("-lr2FirePool", 0f);
        private void WidenFirePools()
        {
            _poolsDone = true;
            if (!s_newLook || !LR2LightLook.Pools || _darkMap <= 0f) return;
            var fires = FindObjectsByType<FireHazard>();
            string map = gameObject.scene.name;
            int wide = 0;
            for (int i = 0; i < fires.Length; i++)
            {
                var show = fires[i].Show;
                if (show == null) continue;
                bool strong = map == "LR2_Foundry" || map == "LR2_TestRange";
                show.InTheDark *= FirePool > 0f ? FirePool : strong ? 7f : 1.8f;
                var lights = fires[i].GetComponentsInChildren<Light>(true);
                for (int n = 0; n < lights.Length; n++)
                {
                    lights[n].range *= Num("-lr2FireReach", map == "LR2_Foundry" ? 1.15f : 1.7f);   // wider on Foundry cost 0.6 ms a frame
                    // above the rim: a light inside a drum is shadowed by it and leaves the ground round it dark
                    lights[n].transform.position += Vector3.up * 0.55f;
                    wide++;
                }
                if (strong) show.ShadowAgain();   // the kept shadow map was drawn from inside the drum: without this the ground round it got no light
                // the dry ground round a drum: the main lamp is low and near the walls, which it lights long before the floor (-lr2FireGround 0 turns it off)
                if (lights.Length > 0) show.GroundPool(lights[0].transform.position + Vector3.up * 0.35f, Num("-lr2FireGround", strong ? 3.5f : 2.5f), 5.5f);
            }
            Debug.Log($"[LR2] Fire pools: {fires.Length} fires, {wide} lights widened");
        }

        private void Update()
        {
            if (presets.Length == 0) return;
            if (!_poolsDone && Time.time - _arcStarted > 0.5f) WidenFirePools();
            LogStartWeather();
            // B281: F7 calls the thunderstorm in (and sends it away again), so nobody has to wait for the weather to turn
            if (s_newLook && !LR2.Core.LR2RunFlags.IsAutomatedRun)
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (kb != null && kb.f7Key.wasPressedThisFrame && _blend >= 1f && !TelemetryMatchReplayer.IsPlaying)     // a replay has the weather of its match
                {
                    bool stormNow = presets[_to].kind == WeatherKind.Thunderstorm;
                    int want = -1;
                    for (int i = 0; i < presets.Length && want < 0; i++)
                        if ((presets[i].kind == WeatherKind.Thunderstorm) != stormNow && (stormNow ? presets[i].kind == WeatherKind.DuskClear : true)) want = i;
                    if (want >= 0)
                    {
                        SetWeather(want, 0f, "key");
                        _arcHandsOffUntil = Time.time + 120f;       // the weather the player called stays for two minutes
                        LR2.UI.HUDController.Notify(stormNow ? "WEATHER CLEARING" : "STORM COMING");
                    }
                }
            }
            if (_darkMap > 0f) FollowMatch();
            else if (dynamicCycle && Time.time >= _nextChange && _blend >= 1f)
            {
                int next = _to;
                if (presets.Length > 1) while (next == _to) next = Random.Range(0, presets.Length);
                SetWeather(next, 0f, "cycle");
            }
            _blend = Mathf.MoveTowards(_blend, 1f, Time.deltaTime / Mathf.Max(0.1f, _blendTime > 0f ? _blendTime : transitionTime));
            float t = Mathf.SmoothStep(0f, 1f, _blend);
            var a = presets[_from];
            var b = presets[_to];

            float sunK = Mathf.Lerp(a.sun, b.sun, t);
            float fogK = Mathf.Lerp(a.fog, b.fog, t);
            float rainK = Mathf.Lerp(a.rain, b.rain, t);
            float windK = Mathf.Lerp(a.wind, b.wind, t);
            float strikes = Mathf.Lerp(a.lightning, b.lightning, t);
            float expo = Mathf.Lerp(a.exposure, b.exposure, t);
            Color tint = Color.Lerp(a.fogTint, b.fogTint, t);

            // gusts on top of the base wind (scaled by LR2World.WindFactor; 0 in Moon vacuum, exact 1 on Earth)
            float gust = Mathf.PerlinNoise(Time.time * 0.13f, 3.7f);
            Wind = Mathf.Clamp01((windK * (0.65f + gust * 0.7f) + Gust * 0.6f) * LR2.Core.LR2World.WindFactor);

            float thunderK = 0f;
            if (Time.time < _thunderRainUntil)
            {
                float fadeIn = Mathf.Clamp01((Time.time - _thunderStart) / 1.8f);
                float fadeOut = Mathf.Clamp01((_thunderRainUntil - Time.time) / 5f);
                thunderK = _thunderRainBoost * fadeIn * fadeOut;
            }
            float effectiveRain = s_rainAt ?? (RainSet >= 0f ? Time.timeSinceLevelLoad >= RainFrom ? Mathf.Clamp01(RainSet) : 0f : Mathf.Clamp01(Mathf.Max(rainK, thunderK)));
            // B281: the light goes while the storm is still coming in: fully dim at 70 % of the way, before the rain is at its heaviest
            float stormShare = a.kind == WeatherKind.Thunderstorm && b.kind == WeatherKind.Thunderstorm ? 1f
                : (a.kind == WeatherKind.Thunderstorm ? 1f - t : 0f) + (b.kind == WeatherKind.Thunderstorm ? t : 0f);
            _stormDeep = s_newLook ? Mathf.MoveTowards(_stormDeep, stormShare, Time.deltaTime / 6f) : 0f;
            float deep = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_stormDeep / 0.7f));
            Night = s_newLook ? Mathf.Clamp01(Mathf.Max(deep, _dark)) : 0f;
            // The rain is drawn without the scene's light, so the exposure does not reach it: in the dim storm it has to be dimmed
            // by hand, or every streak stands in the dark like a white bar.
            float rainDim = Mathf.Max(deep, _dark);
            // B306: a flash lights every drop in the air for its moment (the streaks stand out white against the dark sky)
            float rainLit = Mathf.Lerp(1f, StormRain, rainDim) * (1f + 3.2f * _flash);
            if (StreakGain != _streakGain) ApplyStreakGain();
            if (s_newLook && Mathf.Abs(rainLit - _rainDimmed) > 0.01f)
            {
                _rainDimmed = rainLit;
                float k = rainLit;
                if (_runtimeRainMat != null) _runtimeRainMat.SetFloat("_Intensity", 1.15f * k * StreakGain.z);
                if (_runtimeSplashMat != null) _runtimeSplashMat.SetFloat("_Intensity", 1.15f * k);
                if (_runtimeRippleMat != null) _runtimeRippleMat.SetFloat("_Intensity", 1.15f * k);
            }
            if (LR2.Core.LR2World.AirDensity < 0.2f) effectiveRain = 0f;
            EffectiveRain = effectiveRain;
            if (effectiveRain > 0.08f && LR2LensRain.Instance == null && LR2LensRain.Enabled) LR2LensRain.Ensure();   // B306: drops on the lens
            if (effectiveRain > 0.1f) Wind = Mathf.Max(Wind, (0.25f + effectiveRain * 0.70f) * LR2.Core.LR2World.WindFactor);
            Wind = Mathf.Max(Wind, Desert.DesertSandstorm.WindBoost);
            if (_exposureOverride != null) _exposureOverride.compensation.value = _baseExposure + Mathf.Max(0.15f, expo + 0.20f) - Mathf.Max(StormEv * deep, DarkEv * _dark)
                + (s_newLook ? ClearLift * (1f - Night) + GoldLift * _gold + (_liftEv + RasterEv) * Night : 0f);
            if (_exposureOverride != null)
            {
                float low = Mathf.Clamp(ExposureFloor, _baseEvMin, _baseEvMax);
                _exposureOverride.limitMin.value = low;
                _exposureOverride.limitMax.value = Mathf.Clamp(ExposureCeiling, low + 0.01f, _baseEvMax);
            }
            if (windZone != null)
            {
                windZone.windMain = Wind * 2.5f;
                windZone.windTurbulence = Wind * 1.5f;
            }

            // Darken sun, thicken storm fog & react clouds/sky when rain builds; flash illuminates storm clouds on lightning
            float stormDark = Mathf.Clamp01(Mathf.Max(effectiveRain * 0.85f, thunderK * 0.85f));
            WeatherKind wKind = ActiveWeatherKind;
            float kindWeight = wKind == WeatherKind.Thunderstorm ? 1f : wKind == WeatherKind.Drizzle ? 0.65f : wKind == WeatherKind.Overcast ? 0.42f : wKind == WeatherKind.Fog ? 0.30f : 0.0f;
            CloudStormWeight = Mathf.Clamp01(Mathf.Max(Mathf.Max(stormDark, kindWeight), 0.88f * _dark));
            if (sun != null)
            {
                float stormSun = Mathf.Max(0.45f, sunK * Mathf.Lerp(1f, 0.72f, stormDark));
                if (deep > 0f) stormSun = Mathf.Lerp(stormSun, StormSun, deep);      // B281: the sun is gone behind the storm
                stormSun = Mathf.Min(stormSun, Mathf.Lerp(1f, DarkSun, _dark));
                stormSun *= 1f + 0.5f * _gold;                                        // the last light of the match comes in strong (12-19: 0.3)
                stormSun *= Mathf.Lerp(1f, 0.7f, _weatherSky.Share * (1f - _dark));   // under an overcast sky the light comes from all of it
                stormSun *= Mathf.Lerp(1f, _liftSun, Night);
                stormSun += _flash * (LR2LightLook.Bolt ? 0.04f : LR2LightLook.Grade ? 0.45f : 1.35f);
                sun.intensity = _baseSun * stormSun;
                if (s_newLook && sun.useColorTemperature)
                {
                    if (_baseSunKelvin <= 0f) _baseSunKelvin = sun.colorTemperature;
                    float clear = _darkMap > 0f ? Mathf.Min(_baseSunKelvin, Mathf.Lerp(SunWarmKelvin, LR2LightLook.Grade ? GoldKelvin : 3000f, _gold)) : _baseSunKelvin;
                    float kelvin = Mathf.Lerp(Mathf.Lerp(clear, DarkKelvin, Mathf.SmoothStep(0f, 1f, _dark)), 9000f, _flash);   // the flash is blue-white
                    if (!Mathf.Approximately(sun.colorTemperature, kelvin)) sun.colorTemperature = kelvin;
                }
            }
            if (_fog != null)
            {
                float baseMfp = Mathf.Max(48f, _baseMfp / Mathf.Max(0.25f, fogK));
                if (stormDark > 0.05f)
                {
                    _fog.meanFreePath.value = Mathf.Max(45f, Mathf.Min(baseMfp, Mathf.Lerp(_baseMfp, Mathf.Max(_baseMfp * 0.75f, 75f), stormDark)));
                    tint = Color.Lerp(tint, new Color(0.38f, 0.44f, 0.52f), stormDark * 0.55f);
                }
                else _fog.meanFreePath.value = baseMfp;
                // 12-19: in the dark the fog takes less of the sky's light, so it stays dark between the lamps instead of grey
                float fogDim = Mathf.Lerp(1f, 0.55f, Night);
                if (GoldHaze > 0f) tint = Color.Lerp(tint, new Color(1f, 0.80f, 0.56f), _gold);
                if (_liftHaze > 0f && Night > 0f)
                {
                    _fog.meanFreePath.value = Mathf.Lerp(_fog.meanFreePath.value, _liftHaze, Night);
                    fogDim = Mathf.Lerp(fogDim, 1f, Night);
                    tint = Color.Lerp(tint, new Color(0.46f, 0.56f, 0.72f, tint.a), Night);
                }
                _fog.albedo.value = new Color(tint.r * fogDim, tint.g * fogDim, tint.b * fogDim, tint.a);
            }
            if (_fog != null && LR2LightLook.Sky) FogDistances(effectiveRain);
            if (_hdriSky != null)
            {
                // the grey weathers have their own photo; a dark deck needs it too
                float grey = Mathf.Clamp01(Mathf.Max(Mathf.Max(effectiveRain * 2.5f, wKind == WeatherKind.DuskClear ? 0f : 1f), _dark * 1.8f - 0.2f));
                if (s_newLook) _weatherSky.Tick(_hdriSky, grey, LR2FilmStage.Active || TelemetryMatchReplayer.IsPlaying && Time.timeSinceLevelLoad < 5f);
                float baseMult = s_newLook && _weatherSky.BaseMultiplier > 0f ? _weatherSky.BaseMultiplier : _baseHdriMult;
                _hdriSky.exposure.Override(Mathf.Max(9.8f, _baseHdriExposure - 0.42f * stormDark) - StormSkyEv * deep + _flash * (LR2LightLook.Grade ? 0.4f : 2.2f));
                _hdriSky.multiplier.Override(baseMult * (Mathf.Lerp(1f, 0.12f, stormDark) * Mathf.Lerp(1f, StormSkyMul, deep) * Mathf.Lerp(1f, DarkSky, _dark) * Mathf.Lerp(1f, _liftSky, Night) + _flash * (LR2LightLook.Bolt ? 0.06f : LR2LightLook.Grade ? 0.14f : 1.45f)));   // B213: a clear HDRI sky goes dark under a storm, as the physical sky does
            }
            else if (_physSky != null)
            {
                _physSky.skyIntensityMode.Override(SkyIntensityMode.Exposure);
                _physSky.aerosolDensity.Override(Mathf.Lerp(Mathf.Clamp(_basePhysAerosol, 0.10f, 0.20f), 0.34f, CloudStormWeight));
                _physSky.exposure.Override(_basePhysExposure + 0.25f - 0.12f * CloudStormWeight - StormSkyEv * deep + Mathf.Log(Mathf.Lerp(1f, DarkSky, _dark), 2f) + _flash * 1.6f);
            }
            PaceSkyUpdates();
            float bounceFlash = s_newLook ? 1f + (LR2LightLook.Bolt ? 0f : LR2LightLook.Grade ? 0.25f : 0.8f) * _flash : 1f;   // what a place gets from the sky, it gets more of: little indoors, much outdoors
            // 12-19: the cloud no longer adds bounce light in the dark (it did, up to 1.6 times), and the dark deck takes some away
            if (_ilc != null) _ilc.indirectDiffuseLightingMultiplier.Override(bounceFlash * Mathf.Lerp(1f, StormBounce, deep) * Mathf.Lerp(1f, NightBounce, _dark) * Mathf.Lerp(1f, _liftBounce * RasterBounce, Night)
                                                                                 * Mathf.Max(2.65f, _baseIndirectDiffuse * Mathf.Lerp(1.25f, 1.60f, CloudStormWeight * (1f - Night)))
                                                                                 * LR2.Core.LR2RayTracingController.IndirectScale);   // B334 raster look

            if (s_lightLog ??= LR2.Core.LR2RunFlags.HasFlag("-lr2LightLog")) LogLight(effectiveRain, deep);
            var cam = ActiveViewCamera();
            UpdateRain(effectiveRain, cam);
            UpdateGroundSplashesAndVisor(effectiveRain, cam);
            RainOfTheRightHalf(effectiveRain);
            UpdateWorldWetness(effectiveRain);
            if (s_newLook) LR2RainImpacts.Tick(cam, effectiveRain, Wetness, rainLit);   // B306: splashes where the rain meets the ground
            LR2RunOff.Tick(effectiveRain, Wetness, rainLit);                            // B306: drips from edges and rivulets down walls
            UpdateLightning(strikes);
        }

        // -lr2LightLog: once a second, what the weather sets on this map (to compare maps)
        private static bool? s_lightLog;
        private float _nextLightLog;
        private void LogLight(float rainAmount, float deep)
        {
            if (Time.unscaledTime < _nextLightLog) return;
            _nextLightLog = Time.unscaledTime + 1f;
            Debug.Log($"[LR2] LIGHT {gameObject.scene.name} kind {ActiveWeatherKind} rain {rainAmount:F2} deep {deep:F2} dark {_dark:F2} gold {_gold:F2} "
                + $"ev {(_exposureOverride != null ? _exposureOverride.compensation.value : 0f):F2} (base {_baseExposure:F2}) limits {(_exposureOverride != null ? _exposureOverride.limitMin.value : 0f):F1}..{(_exposureOverride != null ? _exposureOverride.limitMax.value : 0f):F1} "
                + $"sun {(sun != null ? sun.intensity : 0f):F0} (base {_baseSun:F0}, down {(sun != null ? -sun.transform.forward.y : 0f):F2}) "
                + $"sky x{(_hdriSky != null ? _hdriSky.multiplier.value : -1f):F1} cube {(_hdriSky != null && _hdriSky.hdriSky.value != null ? _hdriSky.hdriSky.value.name : "none")} "
                + $"bounce {(_ilc != null ? _ilc.indirectDiffuseLightingMultiplier.value : 0f):F2} (base {_baseIndirectDiffuse:F2}) mfp {(_fog != null ? _fog.meanFreePath.value : 0f):F0} warm {LR2LookDirector.WeatherWarm:F1} sunK {(sun != null ? sun.colorTemperature : 0f):F0} (base {_baseSunKelvin:F0})");
        }

        /// <summary>
        /// The sky behind the last object is drawn as if it were maxFogDistance away. The maps had 3 to 5 km there, so the land of the
        /// photographed sky lay behind an even grey sheet. Clear air ends it near the edge of the map; rain and fog push it out again.
        /// In rain the haze also reaches higher, so far towers go grey as they do in real rain.
        /// </summary>
        private void FogDistances(float rainAmount)
        {
            bool foggy = ActiveWeatherKind == WeatherKind.Fog;
            if (_city) { CityFogDistances(rainAmount); return; }
            if (_jungle || LR2.World.Jungle.LR2Jungle.Built)
            {
                // the ridges stand 100 to 350 m off and must go grey one behind the other
                _fog.maxFogDistance.Override(Num("-lr2FogFar", Mathf.Lerp(430f, 300f, Mathf.Clamp01(rainAmount * 1.4f))));
                _fog.maximumHeight.Override(Num("-lr2FogTop", 48f));
                return;
            }
            float clearFar = _fogFar ??= Num("-lr2FogFar", gameObject.scene.name == "LR2_Saltworks" ? 70f : 90f);
            float far = foggy ? 600f : Mathf.Lerp(clearFar, 220f, Mathf.Clamp01(rainAmount * 1.4f));
            float top = foggy ? 60f : Mathf.Lerp(_baseFogTop, 40f, Mathf.Clamp01(rainAmount * 1.2f));
            if (!foggy && GoldHaze > 0f)
            {
                float open = _gold * (1f - Mathf.Clamp01(rainAmount * 3f));
                far = Mathf.Lerp(far, GoldHaze, open);
                top = Mathf.Lerp(top, 45f, open);
            }
            float dt = LR2FilmStage.Active ? 1000f : Time.deltaTime;
            _fog.maxFogDistance.Override(Mathf.MoveTowards(_fog.maxFogDistance.value > 1000f ? far : _fog.maxFogDistance.value, far, dt * 12f));
            _fog.maximumHeight.Override(Mathf.MoveTowards(_fog.maximumHeight.value, top, dt * 1.5f));
        }
        /// <summary>B426: the other maps end their haze 90 to 220 m out and 10 to 40 m up. Manhattan has towers half a kilometre off and
        /// 150 m high: they must grey into the weather one behind the other, and their tops go into it.</summary>
        private void CityFogDistances(float rainAmount)
        {
            float far = Mathf.Lerp(Num("-lr2FogFar", 420f), 300f, Mathf.Clamp01(rainAmount * 1.4f));
            _fog.maxFogDistance.Override(far);
            _fog.maximumHeight.Override(Num("-lr2FogTop", 75f));
        }
        private float? _fogFar;      // per map: a static kept the first map's distance after a map change

        /// <summary>B258: wind, gusts and cloud cover change the sky's numbers a little in every frame, and HDRP answered each time with a
        /// new environment cube map, its ambient light and its blurred copies (1.6 ms of the graphics card per frame). Five times a
        /// second is enough for clouds. The visible sky itself is drawn in every frame as before.
        /// B257: during a flash the environment stands still. The flash makes the sky up to sixty times as bright, and as ambient light
        /// that reached every room, windows or not.</summary>
        private void PaceSkyUpdates()
        {
            if (!s_newLook) return;
            SkySettings sky = _hdriSky != null ? _hdriSky : _physSky;
            if (sky == null) return;
            var mode = _flash > 0.02f ? EnvironmentUpdateMode.OnDemand : EnvironmentUpdateMode.Realtime;
            if (!sky.updateMode.overrideState || sky.updateMode.value != mode) sky.updateMode.Override(mode);
            if (!sky.updatePeriod.overrideState || sky.updatePeriod.value != 0.2f) sky.updatePeriod.Override(0.2f);
        }

        // asked at first use, not when the type is loaded: Unity loads the type while it reads a scene, and Application may not be asked then
        private static bool? s_newLookAsked;
        // B306: a darker, glossier film on open ground in heavy rain, glass left out of it. Live play: on; automated runs: -lr2WetBoost.
        private static bool? s_wetBoost, s_wetNow;
        private static bool WetBoost => s_wetBoost ??= s_newLook && !LR2.Core.LR2RunFlags.HasFlag("-lr2WetOld")
            && (!LR2.Core.LR2RunFlags.IsAutomatedRun || LR2.Core.LR2RunFlags.HasFlag("-lr2WetBoost"));
        // B306 picture runs: wet at once (a run reaches the storm after 8 s, when the ground has only started to get wet)
        private static bool WetNow => s_wetNow ??= LR2.Core.LR2RunFlags.HasFlag("-lr2WetNow");
        public int WetMaterialCount => _wetMats.Count;
        private static bool s_newLook => s_newLookAsked ??= !LR2.Core.LR2RunFlags.IsAutomatedRun || LR2.Core.LR2RunFlags.HasFlag("-lr2Look");
        private float _baseSunKelvin;

        /// <summary>A picture run's own camera: rain, glows, lamps and mirrors are made for its eye instead of the player's.</summary>
        internal static Camera s_shotCamera;
        internal Camera ActiveViewCamera()
        {
            if (s_shotCamera != null) return s_shotCamera;
            if (_cachedLocalCombatant == null || !_cachedLocalCombatant.isActiveAndEnabled || !_cachedLocalCombatant.IsLocalPlayer)
            {
                _cachedLocalCombatant = Combatant.FindLocalPlayer();
                _cachedLocalSoldier = _cachedLocalCombatant != null ? _cachedLocalCombatant.GetComponent<SoldierController>() : null;
            }
            if (_cachedLocalSoldier != null && _cachedLocalSoldier.ViewCamera != null && _cachedLocalSoldier.ViewCamera.isActiveAndEnabled)
                return _cachedLocalSoldier.ViewCamera;
            return LR2.Core.LR2Math.CachedMainCamera();
        }

        private void UpdateRain(float amount, Camera cam)
        {
            bool rainActiveOrAudible = amount > 0.01f || (_rainSource != null && _rainSource.volume > 0.002f);
            if (cam == null || !rainActiveOrAudible)
            {
                _cameraIndoors = false;
            }
            else
            {
                Vector3 cp = cam.transform.position;
                if (Time.time >= _nextIndoorsCheck || (cp - _lastIndoorsPos).sqrMagnitude >= 0.16f)
                {
                    _nextIndoorsCheck = Time.time + 0.15f;
                    _lastIndoorsPos = cp;
                    _cameraIndoors = LR2Audio.IsIndoors(cp);
                }
            }
            float nearRain = _cameraIndoors ? 0f : amount;

            if (rain != null)
            {
                // B142: Keep high-altitude outdoor rain active even when camera is indoors, positioned well above
                // all roofs so the drops end on the roofs (EmitRain) while exterior rain outside windows/doors stays visible.
                if (cam != null)
                {
                    float spawnY = cam.transform.position.y + (SlowRain ? 14f : 22f);
                    if (_cameraIndoors && Physics.Raycast(cam.transform.position + Vector3.up * 0.5f, Vector3.up, out var roofHit, 24f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        spawnY = Mathf.Max(spawnY, roofHit.point.y + 10f);
                    Vector3 horizFwd = new Vector3(cam.transform.forward.x, 0f, cam.transform.forward.z);
                    if (horizFwd.sqrMagnitude > 1e-4f) horizFwd.Normalize();
                    else horizFwd = Vector3.forward;
                    rain.transform.position = new Vector3(cam.transform.position.x + horizFwd.x * 7f, spawnY, cam.transform.position.z + horizFwd.z * 7f);
                }
                float wx = Wind * 3.8f;
                if (amount > 0.01f && !rain.isPlaying) rain.Play();
                else if (amount <= 0.01f && rain.isPlaying) rain.Stop();
                // the box is moved against the wind, so the drops come down around the place it was meant for
                if (rain.isPlaying)
                {
                    // slower drops stay longer in the air: fewer a second for the same number alive
                    if (SlowRain) EmitRain(rain, new Vector3(36f, 2f, 36f), -wx * 1.3f, amount * maxRainRate * 0.5f, wx, 6.5f, 9f, 2.6f, 3.6f, ref _rainAcc);
                    else EmitRain(rain, new Vector3(36f, 2f, 36f), -wx * 1.1f, amount * maxRainRate, wx, 18f, 22f, 1.85f, 2.55f, ref _rainAcc);
                }
                if (_rainNear != null)
                {
                    if (cam != null && !_cameraIndoors)
                        _rainNear.transform.position = cam.transform.position + Vector3.up * 5f + cam.transform.forward * 2.5f;
                    if (_cameraIndoors && (_rainNear.isPlaying || _rainNear.particleCount > 0))
                        _rainNear.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    else if (nearRain > 0.01f && !_rainNear.isPlaying) _rainNear.Play();
                    else if (amount <= 0.01f && _rainNear.isPlaying) _rainNear.Stop();
                    if (_rainNear.isPlaying) EmitRain(_rainNear, new Vector3(10f, 1f, 10f), 0f, nearRain * (SlowRain ? 650f : 950f), wx,
                        SlowRain ? 5.5f : 17f, SlowRain ? 8.5f : 21f, SlowRain ? 0.8f : 0.45f, SlowRain ? 1.3f : 0.7f, ref _rainNearAcc);
                }
            }
            if (_rainSource != null && (s_oneRain == true || !LR2.Game.SideBySideView.IsMutedCamera(cam)))
            {
                bool indoors = cam != null ? _cameraIndoors : LR2Audio.IsIndoors(LR2Audio.ListenerPosition);
                float mix = LR2Audio.CategoryVolume(AudioCategory.Ambience) / 0.68f;
                _rainSource.volume = Mathf.Lerp(_rainSource.volume, amount * rainVolume * mix * (indoors ? 0.45f : 1f), 1f - Mathf.Exp(-2f * Time.deltaTime));
                if (_rainLowPass != null) _rainLowPass.cutoffFrequency = Mathf.Lerp(_rainLowPass.cutoffFrequency, indoors ? 1400f : 7000f, 1f - Mathf.Exp(-3f * Time.deltaTime));
            }
        }

        // ---- side by side (12-22: until then it rained around the left eye only, and the right half was dry as soon as the two
        // soldiers were 20 m apart). The falling rain, the rings and the test for a roof are done once more around the right eye.
        // About 0.2 ms of processor time in full rain (60 more rays and 5000 more drops), only in that view; -lr2OneRain leaves it out.
        private struct RainEye
        {
            public ParticleSystem far, near;
            public bool indoors;
            public float nextCheck, acc, nearAcc, splashAcc;
            public Vector3 checkedAt;
        }
        private RainEye _otherEye;
        private static bool? s_oneRain;

        private void SwapEyes()
        {
            (rain, _otherEye.far) = (_otherEye.far, rain);
            (_rainNear, _otherEye.near) = (_otherEye.near, _rainNear);
            (_cameraIndoors, _otherEye.indoors) = (_otherEye.indoors, _cameraIndoors);
            (_nextIndoorsCheck, _otherEye.nextCheck) = (_otherEye.nextCheck, _nextIndoorsCheck);
            (_lastIndoorsPos, _otherEye.checkedAt) = (_otherEye.checkedAt, _lastIndoorsPos);
            (_rainAcc, _otherEye.acc) = (_otherEye.acc, _rainAcc);
            (_rainNearAcc, _otherEye.nearAcc) = (_otherEye.nearAcc, _rainNearAcc);
            (_splashAcc, _otherEye.splashAcc) = (_otherEye.splashAcc, _splashAcc);
        }

        private void RainOfTheRightHalf(float amount)
        {
            var cam = LR2.Game.SideBySideView.RightCamera;
            if (cam == null || rain == null || _rainNear == null || (s_oneRain ??= LR2.Core.LR2RunFlags.HasFlag("-lr2OneRain"))) return;
            if (_otherEye.far == null)
            {
                ParticleSystem Copy(ParticleSystem of)
                {
                    var p = Instantiate(of, of.transform.parent);
                    p.name = of.name + " (right half)";
                    p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    return p;
                }
                _otherEye.far = Copy(rain);
                _otherEye.near = Copy(_rainNear);
            }
            SwapEyes();
            UpdateRain(amount, cam);
            UpdateGroundSplashesAndVisor(amount, cam);
            SwapEyes();
        }

        private static bool SlowRain => s_newLook && LR2LightLook.Rain;
        private ParticleSystem.EmitParams _rainEmit;
        private float _rainAcc, _rainNearAcc;
        private ParticleSystem.Particle[] _leakProbe;

        private float Rnd(float a, float b) => a + (b - a) * (float)_noise.NextDouble();

        private void ApplyStreakGain()
        {
            if (rain == null || _rainNear == null) return;
            float wide = StreakGain.x / _streakGain.x, clear = StreakGain.y / _streakGain.y;
            _streakGain = StreakGain;
            _rainDimmed = -1f;     // the brightness is set anew
            // that much more of it would show its blue: then the grey of the sky it stands before
            if (_runtimeRainMat != null) _runtimeRainMat.SetColor("_Color", StreakGain == Vector3.one ? new Color(0.80f, 0.87f, 0.95f, 0.62f) : new Color(0.89f, 0.88f, 0.86f, 0.62f));
            foreach (var ps in new[] { rain, _rainNear })
            {
                var m = ps.main;
                var s = m.startSize;
                m.startSize = new ParticleSystem.MinMaxCurve(s.constantMin * wide, s.constantMax * wide);
                Color a = m.startColor.colorMin, b = m.startColor.colorMax;
                a.a = Mathf.Min(1f, a.a * clear); b.a = Mathf.Min(1f, b.a * clear);
                m.startColor = new ParticleSystem.MinMaxGradient(a, b);
                var r = ps.GetComponent<ParticleSystemRenderer>();
                r.minParticleSize = 0.0008f * StreakGain.x;
                r.velocityScale *= Mathf.Sqrt(wide);      // not as much longer as wider, but a line still and no flake
            }
        }

        /// <summary>
        /// B236: new drops of one rain layer. A drop falls in a straight line, so one ray at its birth says where it ends, and its
        /// lifetime is cut to that point: roofs keep the rooms dry. The particle collision it replaces tested all 5000 living
        /// drops against the map in every frame (about 6 ms per frame on Saltworks).
        /// </summary>
        private void EmitRain(ParticleSystem ps, Vector3 box, float shiftX, float perSecond, float windX, float fallMin, float fallMax,
            float lifeMin, float lifeMax, ref float acc)
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;
            acc += perSecond * dt;
            int due = (int)acc;
            acc -= due;
            int n = Mathf.Min(due, ps.main.maxParticles - ps.particleCount);
            Vector3 c = ps.transform.position;
            c.x += shiftX;
            float skyY = c.y + box.y + 45f;
            for (int i = 0; i < n; i++)
            {
                var v = new Vector3(windX * Rnd(0.85f, 1.15f), -Rnd(fallMin, fallMax), Rnd(-0.35f, 0.35f));
                // part of the first frame's way, so the drops of one frame do not come down as one layer
                Vector3 p = c + new Vector3(Rnd(-0.5f, 0.5f) * box.x, Rnd(-0.5f, 0.5f) * box.y, Rnd(-0.5f, 0.5f) * box.z) + v * (dt * Rnd(0f, 1f));
                float speed = v.magnitude, life = Rnd(lifeMin, lifeMax);
                Vector3 dir = v / speed;
                // 12-18 (user: "ran falls indoors"): a drop may be born under a roof (the near layer starts 5 m over the head,
                // inside a taller building beside the player). The ray starts on the drop's own line high over every roof: a hit
                // before the drop's place means it was born under cover and is not made; otherwise its life ends at the first hit.
                float back = Mathf.Max(0f, (skyY - p.y) / Mathf.Max(0.2f, -dir.y));
                if (Physics.Raycast(p - dir * back, dir, out var end, back + speed * life, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                {
                    if (end.distance < back + 0.05f) continue;
                    life = (end.distance - back) / speed;
                }
                if (life < 0.02f) continue;
                _rainEmit.position = p;
                _rainEmit.velocity = v;
                _rainEmit.startLifetime = life;
                ps.Emit(_rainEmit, 1);
            }
        }

        /// <summary>Test: how many living drops have gone through a roof or a wall on their way (checked = drops looked at).</summary>
        public int CountRainLeaks(out int checkedDrops)
        {
            checkedDrops = 0;
            if (rain == null) return 0;
            _leakProbe ??= new ParticleSystem.Particle[6000];
            int n = rain.GetParticles(_leakProbe), leaks = 0;
            for (int i = 0; i < n; i += 4)
            {
                var d = _leakProbe[i];
                Vector3 v = d.totalVelocity;
                float way = v.magnitude * (d.startLifetime - d.remainingLifetime) - 0.2f;
                if (way < 0.5f) continue;
                checkedDrops++;
                Vector3 from = d.position - v.normalized * way;
                if (Physics.Raycast(from, v.normalized, way - 0.2f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) leaks++;
            }
            return leaks;
        }

        private void UpdateLightning(float perMinute)
        {
            // B281: with the new look the storm has its own flashes, bolts and thunder (own number sequence, nothing from Random)
            if (s_newLook)
            {
                if (!_stormFxTried) { _stormFxTried = true; _stormFx = LR2StormFx.Create(this); }
                if (_stormFx != null)
                {
                    _stormFx.Tick(_stormDeep, ActiveViewCamera());
                    if (_stormFx.Strikes != _strikesLogged) { _strikesLogged = _stormFx.Strikes; LogStrike(_stormFx.LastStrikePoint); }
                    _flash = _stormFx.Flash;
                    _nextStrike = float.MaxValue;
                    if (lightning != null) lightning.intensity = 0f;
                    return;
                }
            }
            if (perMinute <= 0.01f) _nextStrike = float.MaxValue;
            else if (_nextStrike == float.MaxValue) _nextStrike = Time.time + Random.Range(4f, 60f / perMinute);
            if (Time.time >= _nextStrike)
            {
                _nextStrike = Time.time + Random.Range(0.4f, 2f) * 60f / Mathf.Max(0.1f, perMinute);
                TriggerThunderRain(0.95f, 38f);
                StartCoroutine(Strike());
                LogStrike(Vector3.zero);      // the old look's flash has no place on the map
            }
            // B257: this lamp in the sky has no shadows (HDRP draws them for one directional light only), so every strike lit all rooms
            // through their roofs, two to five times in half a second. In play the flash comes from the sun light, which roofs stop.
            if (lightning != null) lightning.intensity = s_newLook ? 0f : _flash * lightningLux;
        }

        /// <summary>
        /// Called when thunder sounds (either storm lightning or external match-start thunder).
        /// Forces realistic storm rain + wind + gradual world wetness even if the current weather preset was dry.
        /// </summary>
        public void TriggerThunderRain(float intensity = 0.92f, float durationSec = 36f, bool withFlash = false)
        {
            if (Time.time >= _thunderRainUntil) _thunderStart = Time.time;
            _thunderRainUntil = Mathf.Max(_thunderRainUntil, Time.time + Mathf.Max(4f, durationSec));
            _thunderRainBoost = Mathf.Max(_thunderRainBoost, Mathf.Clamp01(intensity));
            if (withFlash) _flash = Mathf.Max(_flash, 0.75f);
        }

        /// <summary>B213 lighting shots: end a thunder shower now (the match-start one would otherwise rain on a forced clear sky).</summary>
        public void EndThunderRain()
        {
            _thunderRainUntil = -999f;
            _thunderRainBoost = 0f;
        }

        /// <summary>
        /// Immediately advances or tests storm wetness for deterministic verification or storm warmup.
        /// </summary>
        public void SetWetnessForWarmup(float targetWetness)
        {
            CollectWetSurfaceTargets();
            Wetness = Mathf.Clamp01(targetWetness);
            _appliedWetness = Wetness;
            ApplyWetnessToWorld(Wetness);
            _mapPuddles.Apply(Wetness);
        }

        private void EnsureRealisticRainRig()
        {
            if (lightning == null)
            {
                var lGo = new GameObject("LightningFlash_Runtime");
                lGo.transform.SetParent(transform, false);
                lGo.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
                lightning = lGo.AddComponent<Light>();
                lightning.type = LightType.Directional;
                lightning.color = new Color(0.84f, 0.91f, 1.0f);
                lightning.intensity = 0f;
                lightning.shadows = LightShadows.None;
            }

            if (rain == null)
            {
                var rGo = new GameObject("Rain_Runtime");
                rGo.transform.SetParent(transform, false);
                rain = rGo.AddComponent<ParticleSystem>();
            }

            _rainStreakTex = BuildRainStreakTexture();
            _rippleRingTex = BuildRippleRingTexture();
            _dropletTex = BuildDropletTexture();

            var pShader = Shader.Find("LR2/ParticleUnlit") ?? Shader.Find("Sprites/Default");
            _runtimeRainMat = new Material(pShader);
            _runtimeRainMat.SetTexture("_MainTex", _rainStreakTex);
            // B93: the streaks were 8-15 mm wide at ~15 % opacity, spawned 22 m up in a 34 m box: sub-pixel almost everywhere
            _runtimeRainMat.SetColor("_Color", new Color(0.80f, 0.87f, 0.95f, 0.62f));
            _runtimeRainMat.SetFloat("_Intensity", 1.15f);
            _runtimeRainMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _runtimeRainMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _runtimeRainMat.renderQueue = 3000;

            // Fine high-altitude optical rain streaks; EmitRain makes the drops and ends them at the first roof or floor
            var main = rain.main;
            main.loop = true;
            main.maxParticles = 5200;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSize = new ParticleSystem.MinMaxCurve(0.016f, 0.026f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.76f, 0.84f, 0.94f, 0.45f), new Color(0.90f, 0.95f, 1f, 0.75f));
            main.gravityModifier = 0.0f;

            var em = rain.emission; em.enabled = false;
            var vel = rain.velocityOverLifetime; vel.enabled = false;
            var col = rain.collision; col.enabled = false;

            var psr = rain.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = 0.042f;   // streaks as long as before: the drops no longer fly 20 m/s to the north as well
            psr.lengthScale = 0.3f;
            psr.cameraVelocityScale = 0.02f;
            psr.sharedMaterial = _runtimeRainMat;
            if (s_newLook)
            {
                // B306 (user 12-18: "can the rain droplets be improved to look more real?", "the rain falling effect also looks
                // extremely fake too."): the streaks were 16 to 26 mm wide, up to three quarters opaque and 84 cm long, which reads
                // as white bars. A drop is 2 to 5 mm wide, and in 1/60 s it falls a hand's width; it is seen as a faint line and
                // mostly against something dark or in a light. hud24 tried 5 to 9 mm at a quarter of the opacity: next to nothing was
                // left in the dim storm. Now 8 to 14 mm, half as opaque as at first, 45 cm.
                main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.014f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.76f, 0.84f, 0.94f, 0.24f), new Color(0.90f, 0.95f, 1f, 0.44f));
                psr.velocityScale = 0.022f;
                psr.lengthScale = 1f;
                psr.minParticleSize = 0.0008f;
                if (LR2LightLook.Rain)
                {
                    // thinner, and as long as a drop falls while the shutter is open (about 1/60 s)
                    main.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.010f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.76f, 0.84f, 0.94f, 0.28f), new Color(0.90f, 0.95f, 1f, 0.48f));
                    psr.velocityScale = 0.017f;
                }
            }

            // B93: a dense near layer around the camera: longer, brighter streaks with parallax, so the rain reads up close
            var nGo = new GameObject("RainNear_Runtime");
            nGo.transform.SetParent(transform, false);
            _rainNear = nGo.AddComponent<ParticleSystem>();
            _rainNear.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var nm = _rainNear.main;
            nm.loop = true;
            nm.playOnAwake = false;
            nm.maxParticles = 1600;
            nm.simulationSpace = ParticleSystemSimulationSpace.World;
            nm.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.02f);
            nm.startColor = new ParticleSystem.MinMaxGradient(new Color(0.78f, 0.86f, 0.95f, 0.32f), new Color(0.92f, 0.96f, 1f, 0.55f));
            var nem = _rainNear.emission; nem.enabled = false;
            var npsr = nGo.GetComponent<ParticleSystemRenderer>();
            npsr.renderMode = ParticleSystemRenderMode.Stretch;
            npsr.velocityScale = 0.034f;
            npsr.lengthScale = 0.25f;
            npsr.cameraVelocityScale = 0.02f;
            npsr.sharedMaterial = _runtimeRainMat;
            if (s_newLook)
            {
                nm.startSize = new ParticleSystem.MinMaxCurve(0.005f, 0.0085f);
                nm.startColor = new ParticleSystem.MinMaxGradient(new Color(0.78f, 0.86f, 0.95f, 0.26f), new Color(0.92f, 0.96f, 1f, 0.48f));
                npsr.velocityScale = 0.018f;
                npsr.lengthScale = 1f;
                npsr.minParticleSize = 0.0008f;
                if (LR2LightLook.Rain)
                {
                    nm.startSize = new ParticleSystem.MinMaxCurve(0.0035f, 0.006f);
                    npsr.velocityScale = 0.015f;
                }
            }

            // Ground impact crown droplet bursts
            var sGo = new GameObject("RainSplashBursts_Runtime");
            sGo.transform.SetParent(transform, false);
            _splashBurstPS = sGo.AddComponent<ParticleSystem>();
            var sm = _splashBurstPS.main;
            sm.loop = true;
            sm.playOnAwake = false;
            sm.maxParticles = 900;
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.24f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(1.1f, 2.4f);
            sm.startSize = s_newLook ? new ParticleSystem.MinMaxCurve(0.012f, 0.028f) : new ParticleSystem.MinMaxCurve(0.03f, 0.065f);   // B306: a crown of small drops, not blobs
            sm.gravityModifier = 2.4f;
            var sem = _splashBurstPS.emission; sem.enabled = false;
            var scol = _splashBurstPS.colorOverLifetime;
            scol.enabled = true;
            var sg = new Gradient();
            sg.SetKeys(
                new[] { new GradientColorKey(new Color(0.86f, 0.93f, 1f), 0f), new GradientColorKey(new Color(0.80f, 0.90f, 1f), 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            scol.color = sg;
            _runtimeSplashMat = new Material(_runtimeRainMat);
            _runtimeSplashMat.SetTexture("_MainTex", _dropletTex);
            _runtimeSplashMat.SetColor("_Color", new Color(0.86f, 0.94f, 1f, 0.85f));
            var spsr = sGo.GetComponent<ParticleSystemRenderer>();
            spsr.renderMode = ParticleSystemRenderMode.Billboard;
            spsr.sharedMaterial = _runtimeSplashMat;

            // Expanding concentric puddle ripples across horizontal surfaces
            var rpGo = new GameObject("RainPuddleRipples_Runtime");
            rpGo.transform.SetParent(transform, false);
            _puddleRipplePS = rpGo.AddComponent<ParticleSystem>();
            var rm = _puddleRipplePS.main;
            rm.loop = true;
            rm.playOnAwake = false;
            rm.maxParticles = 600;
            rm.simulationSpace = ParticleSystemSimulationSpace.World;
            rm.startLifetime = new ParticleSystem.MinMaxCurve(0.38f, 0.58f);
            rm.startSpeed = 0f;
            rm.startSize = new ParticleSystem.MinMaxCurve(0.32f, 0.56f);
            var rem = _puddleRipplePS.emission; rem.enabled = false;
            var rsz = _puddleRipplePS.sizeOverLifetime;
            rsz.enabled = true;
            rsz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.16f), new Keyframe(1f, 1.0f)));
            var rcol = _puddleRipplePS.colorOverLifetime;
            rcol.enabled = true;
            var rg = new Gradient();
            rg.SetKeys(
                new[] { new GradientColorKey(new Color(0.84f, 0.92f, 1f), 0f), new GradientColorKey(new Color(0.84f, 0.92f, 1f), 1f) },
                new[] { new GradientAlphaKey(0.65f, 0f), new GradientAlphaKey(0.32f, 0.55f), new GradientAlphaKey(0f, 1f) });
            rcol.color = rg;
            _runtimeRippleMat = new Material(_runtimeRainMat);
            _runtimeRippleMat.SetTexture("_MainTex", _rippleRingTex);
            _runtimeRippleMat.SetColor("_Color", new Color(0.82f, 0.92f, 1f, 0.72f));
            var rpsr = rpGo.GetComponent<ParticleSystemRenderer>();
            rpsr.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            rpsr.sharedMaterial = _runtimeRippleMat;

            // Play a procedural thunder fallback clip if map omitted thunderClips
            if (thunderClips == null || thunderClips.Length == 0)
            {
                _procThunderClip = BuildProceduralThunderClip();
                thunderClips = new[] { _procThunderClip };
            }
        }

        private void UpdateGroundSplashesAndVisor(float rainAmount, Camera cam)
        {
            if (rainAmount <= 0.04f || _splashBurstPS == null || _puddleRipplePS == null) return;
            if (cam == null) return;

            // Emit real ground crown splashes & concentric water ripples strictly on outdoor surfaces (still visible out windows/doors when indoors)
            float targetPerSec = Mathf.Lerp(60f, 340f, rainAmount); // B97: splashes you can see (10-90/s before)
            _splashAcc += targetPerSec * Time.deltaTime;
            int burstCount = Mathf.Min(14, Mathf.FloorToInt(_splashAcc));
            _splashAcc -= burstCount;

            Vector3 originCenter = cam.transform.position + cam.transform.forward * (_cameraIndoors ? 9f : 7f);
            float sampleRadius = _cameraIndoors ? 16f : 12f;
            int mask = LR2.Core.LR2Layers.EnvironmentMask;
            for (int i = 0; i < burstCount; i++)
            {
                float angle = (float)(_noise.NextDouble() * Mathf.PI * 2.0);
                float dist = Mathf.Sqrt((float)_noise.NextDouble()) * sampleRadius;
                Vector3 sampleTop = new Vector3(
                    originCenter.x + Mathf.Cos(angle) * dist,
                    cam.transform.position.y + 26f,
                    originCenter.z + Mathf.Sin(angle) * dist);
                if (!Physics.Raycast(sampleTop, Vector3.down, out var hit, 52f, mask, QueryTriggerInteraction.Ignore)) continue;
                if (Vector3.Dot(hit.normal, Vector3.up) < 0.65f) continue;
                if (_cameraIndoors && hit.point.y > cam.transform.position.y + 2.2f) continue; // skip roofs when viewing outside from indoors

                // Small 2-3 droplet upward splash crown (B306: none while LR2RainImpacts draws the splashes)
                int drops = LR2RainImpacts.Active ? 0 : _noise.Next(2, 4);
                for (int d = 0; d < drops; d++)
                {
                    _splashEmit.position = hit.point + hit.normal * 0.025f;
                    _splashEmit.velocity = new Vector3(
                        ((float)_noise.NextDouble() - 0.5f) * 1.4f,
                        1.15f + (float)_noise.NextDouble() * 1.25f,
                        ((float)_noise.NextDouble() - 0.5f) * 1.4f);
                    _splashBurstPS.Emit(_splashEmit, 1);
                }

                // Expanding horizontal water ripple once surfaces start getting wet (or heavy downpour)
                if ((Wetness > 0.12f || rainAmount > 0.5f) && OldRings)
                {
                    _rippleEmit.position = hit.point + hit.normal * 0.02f;
                    _rippleEmit.velocity = Vector3.zero;
                    _puddleRipplePS.Emit(_rippleEmit, 1);
                }
            }
        }

        /// <summary>One gate for every ring the weather draws itself (rain, footsteps, puddles): none while LR2RainImpacts draws
        /// its rings (with -lr2OldRings on every level floor, as before). -lr2LightOld brings them back.</summary>
        private static bool OldRings => !LR2RainImpacts.Active || !LR2LightLook.Wet;

        /// <summary>B97: a footstep on a wet outdoor surface throws a small crown of droplets (and a ripple once puddles form).</summary>
        public void EmitFootSplash(Vector3 position, float intensity)
        {
            if (_splashBurstPS == null) return;
            int drops = 3 + Mathf.RoundToInt(Mathf.Clamp01(intensity) * 4f);
            for (int d = 0; d < drops; d++)
            {
                _splashEmit.position = position + Vector3.up * 0.03f;
                _splashEmit.velocity = new Vector3(((float)_noise.NextDouble() - 0.5f) * 1.6f, 0.9f + (float)_noise.NextDouble() * 1.4f * (0.6f + intensity),
                    ((float)_noise.NextDouble() - 0.5f) * 1.6f);
                _splashBurstPS.Emit(_splashEmit, 1);
            }
            if (_puddleRipplePS != null && Wetness > 0.2f && OldRings)
            {
                _rippleEmit.position = position + Vector3.up * 0.02f;
                _rippleEmit.velocity = Vector3.zero;
                _puddleRipplePS.Emit(_rippleEmit, 1);
            }
        }

        private void UpdateWorldWetness(float rainAmount)
        {
            if (!_wetTargetsCollected && Time.frameCount > 3) CollectWetSurfaceTargets();

            if (rainAmount > 0.08f)
            {
                float targetWet = Mathf.Clamp01(0.35f + rainAmount * 0.70f);
                // Reaches full glistening wet sheen over ~16-22s of steady rain
                float rate = 0.042f + 0.040f * rainAmount;
                Wetness = Mathf.MoveTowards(Wetness, targetWet, rate * Time.deltaTime);
                if (WetNow) Wetness = Mathf.Max(Wetness, targetWet);   // B306 picture runs: the ground is as wet as the rain makes it
            }
            else if (Wetness > 0f)
            {
                // B306: a wet map stays wet for minutes after the rain (was dry within 55 s)
                Wetness = Mathf.MoveTowards(Wetness, 0f, (s_newLook ? 0.0045f : 0.018f) * Time.deltaTime);
            }

            if (Mathf.Abs(Wetness - _appliedWetness) >= 0.02f)
            {
                _appliedWetness = Wetness;
                ApplyWetnessToWorld(Wetness);
                _mapPuddles.Apply(Wetness);
            }
            // B306: puddles in the low spots under the open sky, with the wetness
            if (s_newLook && _wetTargetsCollected)
            {
                if (LR2Puddles.Instance == null && Wetness > 0.25f && LR2Puddles.Enabled) LR2Puddles.Ensure(transform);
                if (LR2Puddles.Instance != null) LR2Puddles.Instance.Tick(Wetness, rainAmount, ActiveViewCamera(), OldRings ? _puddleRipplePS : null, ref _rippleEmit);
            }
            // B306: soldiers and the guns in their hands get wet where the rain reaches them, and stay damp under a roof
            if (s_newLook && LR2SoldierWet.Enabled)
            {
                LR2SoldierWet.Tick(Time.deltaTime, rainAmount);
            }
        }

        /// <summary>B352: the wet copy of each material by shelter, as handed out when the map started.</summary>
        private readonly System.Collections.Generic.Dictionary<(Material, int), Material> _wetCopies = new System.Collections.Generic.Dictionary<(Material, int), Material>(64);

        /// <summary>The copy of a material that gets wet in the rain, for something that first appears during play (the inside of a
        /// broken wall). The material itself when nothing gets wet yet: the collection at the start of the map swaps it then.</summary>
        public static Material WetVersionOf(Material m, Bounds where)
        {
            var ws = Instance;
            if (ws == null || m == null || !ws._wetTargetsCollected || m.shader == null || !m.shader.name.Contains("Lit")) return m;
            int shelter = s_newLook ? ShelterOf(where) : 0;
            bool upright = Upright(where);
            int key = shelter + (upright ? 3 : 0);
            if (ws._wetCopies.TryGetValue((m, key), out var have) && have != null) return have;
            var clone = new Material(m) { name = m.name + " (WetRuntime)", hideFlags = HideFlags.DontSave };
            ws._wetCopies[(m, key)] = clone;
            ws._runtimeWetMatClones.Add(clone);
            var rec = new WetMatRecord { mat = clone, exposure = ShelterWet[shelter], upright = upright };
            if (clone.HasProperty("_BaseColor")) { rec.hasBaseColor = true; rec.origColor = clone.GetColor("_BaseColor"); }
            if (clone.HasProperty("_Smoothness")) { rec.hasSmoothness = true; rec.origSmoothness = clone.GetFloat("_Smoothness"); }
            if (clone.HasProperty("_SmoothnessRemapMin")) { rec.hasRemapMin = true; rec.origRemapMin = clone.GetFloat("_SmoothnessRemapMin"); }
            if (clone.HasProperty("_SmoothnessRemapMax")) { rec.hasRemapMax = true; rec.origRemapMax = clone.GetFloat("_SmoothnessRemapMax"); }
            if (clone.HasProperty("_CoatMask")) { rec.hasCoatMask = true; rec.origCoatMask = clone.GetFloat("_CoatMask"); }
            ws._wetMats.Add(rec);
            ws._appliedWetness = -1f;      // applied to all of them again in the next frame, this one included
            return clone;
        }

        /// <summary>A layer of the drawn ground made after the surfaces were collected, painted to match a surface: it gets wet as that does.</summary>
        public static void AddWetLayer(TerrainLayer layer)
        {
            var ws = Instance;
            if (ws == null || layer == null) return;
            ws._wetTerrainLayers.Add(new WetTerrainLayerRecord { layer = layer, origSmoothness = layer.smoothness, origDiffuseMax = layer.diffuseRemapMax, asSurface = true });
            ws._appliedWetness = -1f;
        }

        private void CollectWetSurfaceTargets()
        {
            _wetTargetsCollected = true;
            _mapPuddles.Collect(Wetness);
            // Asked again, it only adds what has appeared since. It used to put every material back and destroy the copies, but what was
            // built from a copy in between (the crests of the outer walls) had nothing else to go back to, and an empty slot is magenta
            // (owner 12-27: "i see pink").
            var swapped = new System.Collections.Generic.HashSet<Renderer>();
            foreach (var entry in _swappedRenderers) if (entry.renderer != null) swapped.Add(entry.renderer);
            var copies = new System.Collections.Generic.HashSet<Material>(_runtimeWetMatClones);
            var matToClone = _wetCopies;
            int[] byShelter = new int[3];
            // B306: which materials the wet look does not reach (shaders without "Lit" in the name), said once in the log
            var other = new System.Collections.Generic.HashSet<Material>();
            var otherShaders = new System.Collections.Generic.Dictionary<string, int>();

            foreach (var r in FindObjectsByType<Renderer>())
            {
                if (r == null || r is ParticleSystemRenderer || r.gameObject.layer == LR2.Core.LR2RtMerge.HiddenLayer) continue;     // the rays' own twins
                if (swapped.Contains(r)) continue;
                bool isCharacterOrWeapon = r is SkinnedMeshRenderer ||
                    r.GetComponentInParent<LR2.Characters.SoldierController>() != null ||
                    r.GetComponentInParent<LR2.Weapons.LR2Item>() != null;
                if (isCharacterOrWeapon && s_newLook && LR2SoldierWet.Enabled) continue;   // B306: LR2SoldierWet wets them by the sky above
                var origMats = r.sharedMaterials;
                if (origMats == null || origMats.Length == 0) continue;
                // B306 (user 12-18: "wetness stuff needs to happen in entire map"): a floor under a roof does not get the rain
                int shelter = s_newLook && !isCharacterOrWeapon ? ShelterOf(r.bounds) : 0;
                byShelter[shelter]++;
                bool upright = !isCharacterOrWeapon && Upright(r.bounds);
                int key = shelter + (upright ? 3 : 0);

                Material[] clonedMats = null;
                for (int i = 0; i < origMats.Length; i++)
                {
                    var m = origMats[i];
                    if (m == null || m.shader == null || copies.Contains(m)) continue;
                    if (m.name.StartsWith("M_JLand") || m.name.StartsWith("M_JungleRuin_Canvas") || m.name.StartsWith("M_JungleRuin_Tarp") || m.name.StartsWith("M_JungleRuin_Paper") || m.name.StartsWith("M_JungleRuin_Sack") || m.name.StartsWith("M_JungleRuin_Patch")) continue;   // jungle ground, rock, water carry their own wetness; wet sacks went black
                    string sName = m.shader.name;
                    bool graph = s_newLook && sName.EndsWith("S_Base_Buildings_Props") && m.HasProperty("_Base_Color_Tint");
                    if (!sName.Contains("Lit") && !graph) { if (other.Add(m)) { if (sName == "Hidden/InternalErrorShader") Debug.LogWarning($"[LR2] no shader: material {m.name} on {r.name} (under {(r.transform.parent != null ? r.transform.parent.name : "nothing")})"); otherShaders.TryGetValue(sName, out int c); otherShaders[sName] = c + 1; } continue; }
                    if (m == _runtimeRainMat || m == _runtimeSplashMat || m == _runtimeRippleMat) continue;
                    // B306: rain on glass does not make it darker and sharper; glass and other see-through surfaces stay as they are
                    // (only the transparent queues: cut-out leaves, fences and grates are opaque at 2450 and get wet)
                    if (WetBoost && (m.renderQueue > (int)UnityEngine.Rendering.RenderQueue.GeometryLast || (m.HasProperty("_SurfaceType") && m.GetFloat("_SurfaceType") > 0.5f))) continue;

                    if (!matToClone.TryGetValue((m, key), out var clone) || clone == null)
                    {
                        clone = new Material(m)
                        {
                            name = m.name + (shelter == 0 ? " (WetRuntime)" : shelter == 1 ? " (WetRuntime, half covered)" : " (WetRuntime, covered)"),
                            hideFlags = HideFlags.DontSave
                        };
                        matToClone[(m, key)] = clone;
                        _runtimeWetMatClones.Add(clone);

                        string mn = m.name ?? "";
                        bool fabricHint = isCharacterOrWeapon ||
                            mn.IndexOf("Glove", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                            mn.IndexOf("Cloth", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                            mn.IndexOf("Swat", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                            mn.IndexOf("Uniform", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                            mn.IndexOf("Mask", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                            mn.IndexOf("Skull", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                            mn.IndexOf("Balaclava", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                            mn.IndexOf("Helmet", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                            mn.IndexOf("Soldier", System.StringComparison.OrdinalIgnoreCase) >= 0;

                        var rec = new WetMatRecord { mat = clone, isClothOrGear = fabricHint, exposure = ShelterWet[shelter], upright = upright, street = _city && !upright && shelter < 2 && (mn.Contains("Asphalt") || mn.Contains("Sidewalk")) };
                        if (rec.street && clone.HasProperty("_NormalScale")) rec.origBump = clone.GetFloat("_NormalScale");
                        if (clone.HasProperty("_BaseColor")) { rec.hasBaseColor = true; rec.origColor = clone.GetColor("_BaseColor"); }
                        if (clone.HasProperty("_Smoothness")) { rec.hasSmoothness = true; rec.origSmoothness = clone.GetFloat("_Smoothness"); }
                        if (clone.HasProperty("_SmoothnessRemapMin")) { rec.hasRemapMin = true; rec.origRemapMin = clone.GetFloat("_SmoothnessRemapMin"); }
                        if (clone.HasProperty("_SmoothnessRemapMax")) { rec.hasRemapMax = true; rec.origRemapMax = clone.GetFloat("_SmoothnessRemapMax"); }
                        if (clone.HasProperty("_CoatMask")) { rec.hasCoatMask = true; rec.origCoatMask = clone.GetFloat("_CoatMask"); }
                        if (graph)
                        {
                            rec.isGraph = true;
                            rec.origTint = clone.GetColor("_Base_Color_Tint");
                            rec.roughUsed = clone.HasProperty("_Roughness") && clone.HasProperty("_Use_Texture_Inputs") && clone.GetFloat("_Use_Texture_Inputs") < 0.5f;
                            if (rec.roughUsed) rec.origRough = clone.GetFloat("_Roughness");
                        }
                        if (rec.hasSmoothness || rec.hasRemapMax || rec.hasBaseColor || rec.isGraph) _wetMats.Add(rec);
                    }

                    if (clonedMats == null)
                    {
                        clonedMats = new Material[origMats.Length];
                        System.Array.Copy(origMats, clonedMats, origMats.Length);
                    }
                    clonedMats[i] = clone;
                }

                if (clonedMats != null)
                {
                    _swappedRenderers.Add((r, origMats));
                    r.sharedMaterials = clonedMats;
                }
            }

            {
                var names = new System.Collections.Generic.List<string>();
                foreach (var kv in otherShaders) names.Add($"{kv.Value}x {kv.Key}");
                names.Sort((x, y) => int.Parse(y.Substring(0, y.IndexOf('x'))).CompareTo(int.Parse(x.Substring(0, x.IndexOf('x')))));
                if (names.Count > 12) names.RemoveRange(12, names.Count - 12);
                Debug.Log($"[LR2] Wet surfaces: {_swappedRenderers.Count} renderers ({byShelter[0]} under the open sky, {byShelter[1]} half covered, {byShelter[2]} covered), {_wetMats.Count} materials get wet; {other.Count} materials do not ({string.Join(", ", names)})");
            }

#if !UNITY_EDITOR
            var seenLayers = new System.Collections.Generic.HashSet<TerrainLayer>();
            foreach (var had in _wetTerrainLayers) seenLayers.Add(had.layer);
            foreach (var ter in Terrain.activeTerrains)
            {
                if (ter == null || ter.terrainData == null) continue;
                var layers = ter.terrainData.terrainLayers;
                if (layers == null) continue;
                for (int i = 0; i < layers.Length; i++)
                {
                    var l = layers[i];
                    if (l == null || !seenLayers.Add(l)) continue;
                    _wetTerrainLayers.Add(new WetTerrainLayerRecord
                    {
                        layer = l,
                        origSmoothness = l.smoothness,
                        origDiffuseMax = l.diffuseRemapMax
                    });
                }
            }
#endif
        }

        /// <summary>Taller than a kerb and not much flatter than it is wide: it stands, so no water stays on it.</summary>
        private static bool Upright(Bounds b) => LR2LightLook.Wet && b.size.y > 0.6f && b.size.y > 0.15f * Mathf.Max(b.size.x, b.size.z);

        // B306: how much of the rain reaches a surface that is under the open sky, half covered or under a roof (a covered
        // floor gets only what is carried in and what drips at the edges)
        private static readonly float[] ShelterWet = { 1f, 0.55f, 0.12f };

        /// <summary>
        /// B306: 0 when the sky is open above most of the top of these bounds, 1 when above about half, 2 when a roof or a
        /// ceiling covers nearly all of it. Five rays straight up from just above the top (the middle and four points toward
        /// the corners), 80 m long, against the level's geometry.
        /// </summary>
        private static int ShelterOf(Bounds b)
        {
            // B426: Manhattan has a station under its road. Its walls reach the underside of the road, so the rays from their top started above
            // it and the hall counted as open sky: the floor stood as wet and glossy as the street
            if (City.LR2City.Built && b.center.y < -1f) return 2;
            float y = b.max.y + 0.08f;
            Vector3 c = b.center, e = b.extents * 0.7f;
            int open = 0;
            for (int i = 0; i < 5; i++)
            {
                float dx = i == 0 ? 0f : (i & 1) == 1 ? e.x : -e.x, dz = i == 0 ? 0f : i < 3 ? e.z : -e.z;
                if (!Physics.Raycast(new Vector3(c.x + dx, y, c.z + dz), Vector3.up, 80f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) open++;
            }
            return open >= 4 ? 0 : open >= 2 ? 1 : 2;
        }

        private static float? s_streetFilm;
        private static float StreetFilm => s_streetFilm ??= Num("-lr2CityFilm", 0.72f);
        internal static void StreetFilmOff(bool off) { s_streetFilm = off ? 0.3f : (float?)null; if (Instance != null) Instance._appliedWetness = -1f; }
        private void ApplyWetnessToWorld(float wAll)
        {
            for (int i = 0; i < _wetMats.Count; i++)
            {
                var r = _wetMats[i];
                if (r.mat == null) continue;
                float w = wAll * (r.exposure > 0f ? r.exposure : 1f);
                if (r.isGraph)
                {
                    float gShade = Mathf.Lerp(1f, 0.80f, w);
                    r.mat.SetColor("_Base_Color_Tint", new Color(r.origTint.r * gShade, r.origTint.g * gShade, r.origTint.b * gShade, r.origTint.a));
                    if (r.roughUsed) r.mat.SetFloat("_Roughness", Mathf.Lerp(r.origRough, Mathf.Min(r.origRough, 0.25f), w));
                    continue;
                }
                if (r.isClothOrGear)
                {
                    // Keep soldiers/weapons legible in rain without turning uniforms black
                    float clothShade = Mathf.Lerp(1f, 0.96f, w);
                    if (r.hasBaseColor)
                        r.mat.SetColor("_BaseColor", new Color(r.origColor.r * clothShade, r.origColor.g * clothShade, r.origColor.b * clothShade, r.origColor.a));
                    if (r.hasSmoothness) r.mat.SetFloat("_Smoothness", Mathf.Lerp(r.origSmoothness, Mathf.Min(Mathf.Max(r.origSmoothness, 0.26f), 0.34f), w));
                    continue;
                }

                // B306 (user 12-18 16:05, the photo of rain on paving): open ground in heavy rain is dark and glossy under a film of
                // water. Darker (0.65 of dry, within the 0.5 to 0.7 of wet concrete), glossier (0.92) and a stronger coat where the
                // material has one. Lagarde 2013 ("Water drop 3b": wet surfaces are darker and smoother).
                float shade = Mathf.Lerp(1f, r.upright ? 0.72f : WetBoost ? 0.65f : 0.78f, w);
                if (r.hasBaseColor)
                {
                    Color wetCol = new Color(r.origColor.r * shade, r.origColor.g * shade, r.origColor.b * shade, r.origColor.a);
                    r.mat.SetColor("_BaseColor", wetCol);
                }
                // Only flat ground holds a film of water; walls and container sides darken and keep most of their own roughness
                bool old = !LR2LightLook.Wet;
                float gloss = r.upright ? 0.55f : old ? (WetBoost ? 0.92f : 0.88f) : 0.90f;
                float low = r.upright ? 0.15f : old ? (WetBoost ? 0.55f : 0.42f) : 0.30f;
                float high = r.upright ? 0.65f : old ? 0.94f : 0.96f;
                float coat = r.upright ? 0.15f : old ? (WetBoost ? 0.6f : 0.36f) : 0.55f;
                if (r.street)
                {
                    // the grain of the asphalt lies under water: what is left of it is a slow unevenness, dull only where stones stand out
                    low = StreetFilm; high = 0.985f; gloss = 0.93f;
                    if (r.origBump > 0f) r.mat.SetFloat("_NormalScale", r.origBump * Mathf.Lerp(1f, 0.4f, w));
                }
                if (r.hasSmoothness) r.mat.SetFloat("_Smoothness", Mathf.Lerp(r.origSmoothness, Mathf.Max(r.origSmoothness, gloss), w));
                if (r.hasRemapMin) r.mat.SetFloat("_SmoothnessRemapMin", Mathf.Lerp(r.origRemapMin, Mathf.Max(r.origRemapMin, low), w));
                if (r.hasRemapMax) r.mat.SetFloat("_SmoothnessRemapMax", Mathf.Lerp(r.origRemapMax, Mathf.Max(r.origRemapMax, high), w));
                if (r.hasCoatMask) r.mat.SetFloat("_CoatMask", Mathf.Lerp(r.origCoatMask, Mathf.Max(r.origCoatMask, coat), w));
            }

            for (int i = 0; i < _wetTerrainLayers.Count; i++)
            {
                var tr = _wetTerrainLayers[i];
                if (tr.layer == null) continue;
                tr.layer.smoothness = Mathf.Lerp(tr.origSmoothness, LR2LightLook.Wet ? 0.68f : 0.85f, wAll);
                Color dm = tr.origDiffuseMax;
                if (tr.asSurface)
                {
                    // the layer's tint is linear, that of a material is not
                    float s = Mathf.GammaToLinearSpace(Mathf.Lerp(1f, WetBoost ? 0.65f : 0.78f, wAll));
                    tr.layer.smoothness = Mathf.Lerp(tr.origSmoothness, 0.8f, wAll);
                    var low = tr.layer.maskMapRemapMin;
                    var high = tr.layer.maskMapRemapMax;
                    low.w = Mathf.Lerp(0f, 0.4f, wAll);
                    high.w = Mathf.Lerp(0.16f, 0.96f, wAll);
                    tr.layer.maskMapRemapMin = low;
                    tr.layer.maskMapRemapMax = high;
                    tr.layer.diffuseRemapMax = new Color(dm.r * s, dm.g * s, dm.b * s, dm.a);
                    continue;
                }
                tr.layer.diffuseRemapMax = new Color(dm.r * Mathf.Lerp(1f, 0.78f, wAll), dm.g * Mathf.Lerp(1f, 0.78f, wAll), dm.b * Mathf.Lerp(1f, 0.80f, wAll), dm.a);
            }
        }

        private void RestoreWetSurfaces()
        {
            for (int i = 0; i < _swappedRenderers.Count; i++)
            {
                var entry = _swappedRenderers[i];
                if (entry.renderer != null && entry.origShared != null)
                    entry.renderer.sharedMaterials = entry.origShared;
            }
            _swappedRenderers.Clear();

            for (int i = 0; i < _runtimeWetMatClones.Count; i++)
            {
                var clone = _runtimeWetMatClones[i];
                if (clone != null) Destroy(clone);
            }
            _runtimeWetMatClones.Clear();

            for (int i = 0; i < _wetTerrainLayers.Count; i++)
            {
                var tr = _wetTerrainLayers[i];
                if (tr.layer == null) continue;
                tr.layer.smoothness = tr.origSmoothness;
                tr.layer.diffuseRemapMax = tr.origDiffuseMax;
            }
            _wetMats.Clear();
            _wetCopies.Clear();
            _wetTerrainLayers.Clear();
        }

        private void OnGUI()
        {
            if (Application.isBatchMode || EffectiveRain < 0.25f || _dropletTex == null) return;
            if (LR2LensRain.Active || LR2LensRain.Hidden || LR2.Game.SideBySideView.Instance != null) return;     // B306: real drops on the lens replace these flat ones; two halves have no glass
            var cam = ActiveViewCamera();
            if (cam == null) return;
            // Subtle peripheral visor droplets only when outdoors under open rain
            if (_cameraIndoors) return;

            if (!_visorInited)
            {
                _visorInited = true;
                for (int i = 0; i < _visorDrops.Length; i++)
                {
                    bool leftEdge = (i % 2) == 0;
                    _visorDrops[i] = new VisorDrop
                    {
                        x = leftEdge ? Random.Range(0.02f, 0.22f) : Random.Range(0.78f, 0.96f),
                        y = Random.value,
                        speed = Random.Range(0.06f, 0.16f),
                        size = Random.Range(14f, 32f),
                        alpha = Random.Range(0.07f, 0.15f),
                        aspect = Random.Range(1.4f, 2.3f)
                    };
                }
            }

            Color prev = GUI.color;
            float dt = Time.deltaTime;
            for (int i = 0; i < _visorDrops.Length; i++)
            {
                ref var d = ref _visorDrops[i];
                d.y += d.speed * (0.6f + EffectiveRain) * dt;
                if (d.y > 1.05f) { d.y = -0.05f; d.x = ((i % 2) == 0) ? Random.Range(0.02f, 0.22f) : Random.Range(0.78f, 0.96f); }
                GUI.color = new Color(0.84f, 0.91f, 1f, d.alpha * Mathf.Clamp01((EffectiveRain - 0.2f) * 1.4f));
                GUI.DrawTexture(new Rect(d.x * Screen.width, d.y * Screen.height, d.size, d.size * d.aspect), _dropletTex);
            }
            GUI.color = prev;
        }

        private static Texture2D BuildRainStreakTexture()
        {
            const int w = 32, h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1);
                float vEnv = Mathf.Sin(v * Mathf.PI);
                vEnv = Mathf.Pow(vEnv, 0.55f);
                // Brighter leading drop tip toward lower half
                float headGlow = Mathf.Exp(-Mathf.Pow((v - 0.72f) / 0.22f, 2f));
                for (int x = 0; x < w; x++)
                {
                    float u = (x - (w - 1) * 0.5f) / (w * 0.5f);
                    float uEnv = Mathf.Exp(-u * u * 5.2f);
                    float a = Mathf.Clamp01(uEnv * vEnv * (0.45f + 0.55f * headGlow));
                    byte b = (byte)Mathf.RoundToInt(a * 255f);
                    px[y * w + x] = new Color32(226, 240, 255, b);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D BuildRippleRingTexture()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dx = (x - (s - 1) * 0.5f) / (s * 0.5f);
                    float dy = (y - (s - 1) * 0.5f) / (s * 0.5f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float outer = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.11f, 2f));
                    float inner = Mathf.Exp(-Mathf.Pow((r - 0.48f) / 0.09f, 2f)) * 0.5f;
                    float edgeFade = 1f - Mathf.SmoothStep(0.85f, 1.0f, r);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01((outer + inner) * edgeFade) * 255f);
                    px[y * s + x] = new Color32(225, 240, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D BuildDropletTexture()
        {
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dx = (x - (s - 1) * 0.5f) / (s * 0.5f);
                    float dy = (y - (s - 1) * 0.5f) / (s * 0.5f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float spec = Mathf.Exp(-((dx + 0.25f) * (dx + 0.25f) + (dy - 0.25f) * (dy - 0.25f)) * 12f);
                    float a = Mathf.Clamp01(1f - Mathf.SmoothStep(0.35f, 0.96f, r));
                    byte lum = (byte)Mathf.RoundToInt(Mathf.Lerp(210f, 255f, spec));
                    px[y * s + x] = new Color32(lum, (byte)Mathf.Min(255, lum + 8), 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        private static AudioClip BuildProceduralThunderClip()
        {
            const int sr = 44100;
            const float dur = 4.2f;
            int n = Mathf.RoundToInt(sr * dur);
            var data = new float[n];
            var rng = new System.Random(9001);
            float lp = 0f, lpSub = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float crack = Mathf.Exp(-t * 9f) * (0.65f + 0.35f * Mathf.Sin(t * 210f));
                float rumbleEnv = Mathf.Clamp01(t / 0.14f) * Mathf.Exp(-Mathf.Max(0f, t - 0.18f) * 0.85f) * (1f + 0.28f * Mathf.Sin(t * 14f));
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.032f * (w - lp);
                lpSub += 0.006f * (w - lpSub);
                data[i] = Mathf.Clamp((crack * lp * 1.4f + rumbleEnv * (lpSub * 4.5f + lp * 1.3f)) * 0.72f, -0.95f, 0.95f);
            }
            var clip = AudioClip.Create("ProceduralThunder", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private System.Collections.IEnumerator Strike()
        {
            if (lightning != null)
                lightning.transform.rotation = Quaternion.Euler(Random.Range(35f, 70f), Random.Range(0f, 360f), 0f);
            int flickers = Random.Range(2, 5);
            for (int i = 0; i < flickers; i++)
            {
                _flash = Random.Range(0.5f, 1f);
                yield return new WaitForSeconds(Random.Range(0.04f, 0.1f));
                _flash = 0f;
                yield return new WaitForSeconds(Random.Range(0.03f, 0.18f));
            }
            if (thunderClips != null && thunderClips.Length > 0)
            {
                float distance = Random.Range(400f, 2500f);
                Vector3 l = LR2Audio.ListenerPosition;
                Vector2 d = Random.insideUnitCircle.normalized * 60f;
                LR2Audio.PlayClip(thunderClips[Random.Range(0, thunderClips.Length)], l + new Vector3(d.x, 30f, d.y),
                    Mathf.Lerp(1f, 0.55f, distance / 2500f), Random.Range(0.85f, 1.05f), 30f, 400f, 0.6f, AudioCategory.Sfx, 30, distance / LR2.Core.LR2World.SpeedOfSound);
            }
        }

        // ---- procedural rain hiss (filtered noise with random droplet crackle)
        private void CreateRainAudio()
        {
            const int rate = 44100;
            var clip = AudioClip.Create("ProceduralRain", rate * 4, 2, rate, false);
            var data = new float[rate * 4 * 2];
            float b0 = 0f, b1 = 0f;
            for (int i = 0; i < data.Length; i += 2)
            {
                float white = (float)(_noise.NextDouble() * 2.0 - 1.0);
                b0 = 0.985f * b0 + white * 0.15f;           // pink-ish body
                b1 = 0.6f * b1 + white * 0.4f;              // hiss
                float drop = _noise.NextDouble() < 0.0009 ? (float)(_noise.NextDouble() * 0.8) : 0f;
                float s = (b0 * 0.5f + b1 * 0.35f) * 0.6f + drop;
                data[i] = s;
                data[i + 1] = s * 0.9f + (float)(_noise.NextDouble() - 0.5) * 0.05f;
            }
            clip.SetData(data, 0);
            var go = new GameObject("RainAudio");
            go.transform.SetParent(transform, false);
            _rainSource = go.AddComponent<AudioSource>();
            _rainSource.clip = clip;
            _rainSource.loop = true;
            _rainSource.spatialBlend = 0f;
            _rainSource.volume = 0f;
            _rainSource.Play();
            _rainLowPass = go.AddComponent<AudioLowPassFilter>();
            _rainLowPass.cutoffFrequency = 7000f;
        }
    }
}
