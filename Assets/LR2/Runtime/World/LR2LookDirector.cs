using System;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B238: one runtime colour grade and lens layer for every match map. The map scenes were not rebuilt, so this adds one
    /// global <see cref="Volume"/> with its own profile at priority 5: above the map volume (0, and the lighting controller
    /// only touches volumes up to 1), below the bodycam lens volume (10) and the combat feedback volume (100).
    /// <list type="bullet">
    /// <item>Per map grade (<see cref="MapGrade"/>): white balance, split toning and shadows/midtones/highlights are set
    /// to small, mostly neutral values, which removes the single sepia or blue cast every map had. A custom tone curve
    /// (toe and shoulder) replaces the flat ACES greys and keeps highlights from clipping to white.</item>
    /// <item>Lens: bloom with a higher threshold and tighter scatter, lens dirt, lens flare and chromatic aberration
    /// reduced. Depth of field and motion blur are not used: post-processing depth of field cannot be limited to the
    /// weapon, and a blur on the sight hurts aiming. The bodycam volume's own aberration is scaled down at runtime.</item>
    /// <item>Short player-driven changes: a warm exposure kick on a kill, a short desaturated dip after a near explosion,
    /// a small vignette while aiming down sights. Low health desaturation and hit vignette stay in <c>CombatPostFX</c>; this
    /// class never touches contrast or saturation in a way that fights it (priority 100 replaces, it does not add).</item>
    /// </list>
    /// It does nothing when <see cref="LR2GraphicsCli.LegacyLighting"/> is true (the HLI bench pin), and nothing on a
    /// scripted run (<see cref="LR2RunFlags.IsAutomatedRun"/>) unless <c>-lr2Look</c> is on the command line, so pinned
    /// captures keep their rendering. <c>-lr2NoLook</c> turns it off. Bots are not affected: nothing here touches what a bot
    /// sees, hears, aims at or how it moves.
    /// </summary>
    public sealed class LR2LookDirector : MonoBehaviour
    {
        /// <summary>The grade of one map. Absolute values: they replace the map volume's, they are not added to it.</summary>
        [Serializable]
        public sealed class MapGrade
        {
            public string label = "Neutral";
            [Range(-100f, 100f)] public float whiteBalanceTemperature;
            [Range(-100f, 100f)] public float whiteBalanceTint;
            [Range(-100f, 100f)] public float saturation;
            [Range(-100f, 100f)] public float contrast = 6f;
            public float postExposure;
            public Vector4 shadows = new Vector4(1f, 1f, 1f, 0f);
            public Vector4 midtones = new Vector4(1f, 1f, 1f, 0f);
            public Vector4 highlights = new Vector4(1f, 1f, 1f, 0f);
            [Range(0f, 1f)] public float bloomIntensity = 0.09f;
            public float bloomThreshold = 1.8f;
            [Range(0f, 1f)] public float bloomScatter = 0.45f;
            public float lensDirt = 0.5f;
            [Range(0f, 1f)] public float vignette = 0.15f;
            [Range(0f, 1f)] public float aberration = 0.03f;
            public float flareIntensity = 0.16f;
            public float flareStreaks = 0.2f;

            /// <summary>Grade for a scene name (the scene file name, for example LR2_Foundry).</summary>
            public static MapGrade For(string sceneName)
            {
                if (sceneName == null) sceneName = "";
                if (sceneName.IndexOf("Saltworks", StringComparison.OrdinalIgnoreCase) >= 0) return Saltworks();
                if (sceneName.IndexOf("Deadsector", StringComparison.OrdinalIgnoreCase) >= 0) return Deadsector();
                if (sceneName.IndexOf("Foundry", StringComparison.OrdinalIgnoreCase) >= 0) return Foundry();
                if (sceneName.IndexOf("TestRange", StringComparison.OrdinalIgnoreCase) >= 0) return TestRange();
                if (sceneName.IndexOf("Manhattan", StringComparison.OrdinalIgnoreCase) >= 0) return Manhattan();
                if (sceneName.IndexOf("Jungle", StringComparison.OrdinalIgnoreCase) >= 0) return Jungle();
                if (sceneName.IndexOf("Desert", StringComparison.OrdinalIgnoreCase) >= 0) return Desert();
                if (sceneName.IndexOf("Mars", StringComparison.OrdinalIgnoreCase) >= 0) return Mars();
                if (sceneName.IndexOf("Moon", StringComparison.OrdinalIgnoreCase) >= 0) return Moon();
                if (sceneName.IndexOf("AimLab", StringComparison.OrdinalIgnoreCase) >= 0) return AimLab();
                return new MapGrade();
            }

            // Saltworks: dry afternoon. Warm key, slightly cool shadows. The map volume had +2 balance, saturation -14 and a
            // brown split toning on top of a 3900 K sun, which read as sepia on the whole frame.
            private static MapGrade Saltworks() => new MapGrade
            {
                label = "Saltworks",
                whiteBalanceTemperature = -10f, saturation = -2f, contrast = 8f, postExposure = 0f,
                shadows = new Vector4(0.96f, 1.00f, 1.05f, 0f), highlights = new Vector4(1.04f, 1.00f, 0.95f, 0f),
                bloomIntensity = 0.09f, bloomThreshold = 1.8f, bloomScatter = 0.45f, vignette = 0.17f,
            };

            // Deadsector: overcast and wet. Cold grey-green, low saturation, a small lift so the rain does not crush the frame.
            private static MapGrade Deadsector() => new MapGrade
            {
                label = "Deadsector",
                whiteBalanceTemperature = -3f, whiteBalanceTint = -3f, saturation = -6f, contrast = 10f, postExposure = 0.10f,
                shadows = new Vector4(0.97f, 1.00f, 1.03f, 0f), midtones = new Vector4(0.99f, 1.01f, 1.00f, 0f),
                bloomIntensity = 0.08f, bloomThreshold = 1.8f, bloomScatter = 0.5f, vignette = 0.20f,
            };

            // Foundry: the map is lit by a blue sky and measured blue already (mean red over mean blue 0.54 to 0.88 without this
            // grade, 12-15), so the first values here (balance -14, steel shadows) made it bluer. Warm the balance, leave the
            // shadows alone. Bloom threshold is higher because fires are the brightest thing on the map.
            private static MapGrade Foundry() => new MapGrade
            {
                label = "Foundry",
                whiteBalanceTemperature = 14f, saturation = -10f, contrast = 8f, postExposure = 0.05f,
                shadows = new Vector4(1.03f, 1.00f, 0.97f, 0f), highlights = new Vector4(1.02f, 1.00f, 0.98f, 0f),
                bloomIntensity = 0.08f, bloomThreshold = 2.2f, bloomScatter = 0.40f, vignette = 0.18f,
            };

            // Test Range: the map was cold blue and dim. Warm the balance a little, lift the exposure, keep it clean daylight.
            private static MapGrade TestRange() => new MapGrade
            {
                label = "Test Range",
                whiteBalanceTemperature = 9f, saturation = 2f, contrast = 8f, postExposure = 0.30f,
                shadows = new Vector4(0.99f, 1.00f, 1.03f, 0f), highlights = new Vector4(1.02f, 1.00f, 0.98f, 0f),
                bloomIntensity = 0.08f, bloomThreshold = 1.8f, vignette = 0.12f,
            };

            // B426, Manhattan: low sun under a storm front between brick and limestone. The colours of the other maps' gritty pass
            // (Gritty), with the sun left gold
            private static MapGrade Manhattan() => new MapGrade
            {
                label = "Manhattan",
                contrast = 8f, saturation = -4f, postExposure = 0.05f,
                bloomIntensity = 0.09f, bloomThreshold = 1.9f, bloomScatter = 0.45f, vignette = 0.17f,
            };

            private static MapGrade Jungle() => new MapGrade
            {
                label = "Jungle",
                whiteBalanceTemperature = 4f, contrast = 12f, saturation = 2f, postExposure = 0.10f,
                bloomIntensity = 0.08f, bloomThreshold = 1.9f, bloomScatter = 0.45f, vignette = 0.16f,
            };

            private static MapGrade Desert() => new MapGrade
            {
                label = "Desert",
                whiteBalanceTemperature = 6f, contrast = 14f, saturation = -2f, postExposure = 0.0f,
                bloomIntensity = 0.08f, bloomThreshold = 2.0f, bloomScatter = 0.42f, vignette = 0.14f,
            };

            // B433, Mars (Redrock Pit): warm dusty evening, restrained bloom so floodlights and beacons read clearly.
            private static MapGrade Mars() => new MapGrade
            {
                label = "Mars",
                contrast = 18f, saturation = 1f, postExposure = 0.12f,
                // shade neutral to cool against the dust, the sunlit side warm: depth without a filter
                shadows = new Vector4(0.93f, 0.98f, 1.07f, 0f), highlights = new Vector4(1.05f, 1.00f, 0.94f, 0f),
                whiteBalanceTemperature = 0f, bloomIntensity = 0.08f, bloomThreshold = 2.0f, bloomScatter = 0.45f, vignette = 0.16f,
            };

            // B434, Moon (Selena Base): airless high contrast, crisp neutral balance, tight bloom for floodlights and Earth limb.
            private static MapGrade Moon() => new MapGrade
            {
                label = "Moon",
                contrast = 14f, saturation = 0f, postExposure = 0.0f,
                whiteBalanceTemperature = -2f, bloomIntensity = 0.07f, bloomThreshold = 2.1f, bloomScatter = 0.38f, vignette = 0.14f,
            };

            // Aim Lab: a measurement room. Neutral colour, minimal lens effects, so targets keep their own colours.
            private static MapGrade AimLab() => new MapGrade
            {
                label = "Aim Lab",
                contrast = 4f, bloomIntensity = 0.05f, bloomThreshold = 2.2f, lensDirt = 0.2f, vignette = 0.08f,
                aberration = 0.0f, flareIntensity = 0.08f, flareStreaks = 0.1f,
            };
        }

        public enum TonemapChoice { KeepMap, Neutral, Custom }

        // The tone curve of the look. The HDR output (LR2HdrOutput) uses the dark and middle part of the same curve.
        public static float ToeStrength => LR2LightLook.Bland ? 0.10f : Tune("-lr2GradeToe", 0.20f);
        private static float Tune(string flag, float value) => LR2Edition.Research ? LR2RunFlags.Number(flag, value) : value;
        public const float ToeLength = 0.5f, ShoulderStrength = 0.55f, ShoulderLength = 2.0f, ShoulderAngle = 0.3f;

        [Header("Look")]
        [Tooltip("What replaces the map's ACES curve. KeepMap leaves it; Neutral is HDRP's low-hue-shift curve; Custom uses the toe/shoulder values below.")]
        [SerializeField] private TonemapChoice tonemap = TonemapChoice.Custom;
        [SerializeField, Range(0f, 1f)] private float toeStrength = 0.22f;   // set from ToeStrength in Configure
        [SerializeField, Range(0f, 1f)] private float toeLength = ToeLength;
        [SerializeField, Range(0f, 1f)] private float shoulderStrength = ShoulderStrength;
        // 2.0 puts the white point at 4.0 scene-linear. At 1.2 it was 2.3, so sunlit concrete, sky and fire clipped
        // earlier than with the ACES curve this replaces.
        [SerializeField, Min(0f)] private float shoulderLength = ShoulderLength;
        [SerializeField, Range(0f, 1f)] private float shoulderAngle = ShoulderAngle;
        [SerializeField, Min(0.001f)] private float gamma = 1f;

        [Header("Bodycam lens")]
        [Tooltip("Factor on the bodycam volume's chromatic aberration (it replaces the map's value while the bodycam look is on).")]
        [SerializeField, Range(0f, 1f)] private float bodycamAberrationScale = 0.55f;

        [Header("Player-driven changes")]
        [SerializeField] private bool playerDriven = true;
        [Tooltip("Added to the vignette at full ADS. Kept small so the edge of the sight picture is not hidden.")]
        [SerializeField, Range(0f, 0.15f)] private float adsVignette = 0.05f;
        [SerializeField] private float killExposure = 0.20f;
        [SerializeField] private float killSaturation = 6f;
        [SerializeField] private float killDecayPerSecond = 3.2f;
        [Tooltip("An explosion closer than this (m) dips the picture for a moment.")]
        [SerializeField] private float concussionRange = 10f;
        [SerializeField] private float concussionExposure = 0.30f;
        [SerializeField] private float concussionSaturation = 14f;
        [SerializeField] private float concussionDecayPerSecond = 1.4f;

        private const float Priority = 5f;
        private const float FadeInPerSecond = 0.7f;

        private static bool s_hooked;

        /// <summary>0..1 pins the strength of the look for comparison pictures (<see cref="LR2LookShots"/>), below 0 the setting counts.</summary>
        public static float ShotStrength = -1f;

        private Volume _volume;
        private VolumeProfile _profile;
        private MapGrade _grade;
        private Tonemapping _tone;
        private WhiteBalance _wb;
        private float _wbBase, _warmShown, _nightWarm;
        private float _darkLift, _liftShown;      // offset of the shadows at full dark (WeatherSystem.Night)
        /// <summary>B286: what the weather adds to the white balance of the map's grade (the dark cloud deck of a map takes the blue
        /// of the sky out of the picture). 0 without such a deck.</summary>
        public static float WeatherWarm;
        private SplitToning _split;
        private ShadowsMidtonesHighlights _smh;
        private ColorAdjustments _color;
        private Bloom _bloom;
        private Vignette _vignette;
        private ChromaticAberration _ca;
        private ScreenSpaceLensFlare _flare;

        private Volume _bodycamVolume;
        private ChromaticAberration _bodycamCa;
        private float _bodycamCaOriginal;

        private Combatant _player;
        private SoldierController _soldier;
        private float _nextPlayerLookup;
        private float _fade;
        private float _kick, _concuss;
        private bool _volumeOn = true;

        // ------------------------------------------------------------------ boot

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (s_hooked) SceneManager.sceneLoaded -= OnSceneLoaded;
            s_hooked = false;
            ShotStrength = -1f;
            WeatherWarm = 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!s_hooked)
            {
                s_hooked = true;
                SceneManager.sceneLoaded += OnSceneLoaded;
            }
            TryCreate(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) TryCreate(scene);
        }

        /// <summary>True when the look layer may run in this process: not on the pinned HLI rendering, not on a scripted run unless asked for.</summary>
        public static bool IsAllowedInThisRun()
        {
            if (LR2GraphicsCli.LegacyLighting) return false;
            if (LR2RunFlags.HasFlag("-lr2NoLook")) return false;
            if (LR2RunFlags.IsAutomatedRun && !LR2RunFlags.HasFlag("-lr2Look")) return false;
            return true;
        }

        private static void TryCreate(Scene scene)
        {
            string name = City.LR2City.Key(scene) ?? "";       // B426
            if (!name.StartsWith("LR2_", StringComparison.Ordinal) || name.IndexOf("MainMenu", StringComparison.OrdinalIgnoreCase) >= 0) return;
            if (!IsAllowedInThisRun()) return;
            if (FindFirstObjectByType<LR2LookDirector>() != null) return;
            var go = new GameObject("[LR2 LookDirector]");
            SceneManager.MoveGameObjectToScene(go, scene);
            var d = go.AddComponent<LR2LookDirector>();
            d.Configure(MapGrade.For(name));
        }

        // ------------------------------------------------------------------ build

        /// <summary>Builds the volume for a grade. Called once by <see cref="TryCreate"/>.</summary>
        public void Configure(MapGrade grade)
        {
            _grade = grade ?? new MapGrade();
            toeStrength = ToeStrength;
            if (!LR2LightLook.Bland && LR2LightLook.Grade && _grade.label != "Aim Lab") Gritty(_grade);
            else if (LR2LightLook.Grade && _grade.label != "Aim Lab")
            {
                // a camera's corners and shadows: less vignette, flatter contrast, and one warm shift less on Foundry
                _grade.vignette = 0.12f;
                _grade.contrast = _grade.label == "Deadsector" ? 2f : 3f;
                // its photographed surfaces are darker than the old ones: in the dark the black end of the picture is raised
                if (_grade.label == "Deadsector" && !(LR2.Core.LR2Edition.Research && LR2.Core.LR2RunFlags.HasFlag("-lr2DeadOld")))
                    _darkLift = LR2.Core.LR2Edition.Research ? LR2.Core.LR2RunFlags.Number("-lr2DeadShadow", 0.09f) : 0.09f;
                if (_grade.label == "Foundry") _grade.whiteBalanceTemperature = 4f;
                // and on Foundry the shaded walls beside the player, which more bounce hardly reached
                if (_grade.label == "Foundry") _darkLift = LR2.Core.LR2Edition.Research ? LR2.Core.LR2RunFlags.Number("-lr2FoundryShadow", 0.09f) : 0.09f;
            }
            var go = new GameObject("LookVolume");
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = Priority;
            _volume.weight = 0f;
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "LR2 Look (runtime) " + _grade.label;

            _tone = _profile.Add<Tonemapping>(false);
            _wb = _profile.Add<WhiteBalance>(false);
            _split = _profile.Add<SplitToning>(false);
            _smh = _profile.Add<ShadowsMidtonesHighlights>(false);
            _color = _profile.Add<ColorAdjustments>(false);
            _bloom = _profile.Add<Bloom>(false);
            _vignette = _profile.Add<Vignette>(false);
            _ca = _profile.Add<ChromaticAberration>(false);
            _flare = _profile.Add<ScreenSpaceLensFlare>(false);
            ApplyGrade();
            if (!LR2LightLook.Bland && LR2LightLook.Grade && _grade.label != "Aim Lab" && _grade.label != "Mars" && _grade.label != "Moon") ColoursApart();
            // The volume's own instance, not sharedProfile: SkyCloudMotion reads .profile of every volume that has a
            // sharedProfile, which clones it, and the per-frame writes below would then go to a profile nobody renders.
            _volume.profile = _profile;

            CaptureBodycam();
            LR2Settings.Changed += OnSettingsChanged;
            GameEvents.Killed += OnKilled;
            GameEvents.Noise += OnNoise;
            OnSettingsChanged();
            // Fully in from the first frame. The scene is still loading, so there is nothing to fade from, and a weight
            // between 0 and 1 mixes the numbers of two tone curves into a third curve that clips.
            _fade = LR2Settings.LookStrength;
            _volume.weight = _fade;
        }

        /// <summary>
        /// Owner, 12-28: "Looks bland and colorless", "not as wartorn gritty as i want it to be". The pass of 12-26 had taken the contrast to
        /// 3, halved the toe and raised the shadows: everything came out as one brown. Now deep blacks, and a white balance at which grey
        /// concrete is grey, so that rust, brick, paint, fire and low sun each keep a colour of their own. Old: <c>-lr2BlandOld</c>.
        /// </summary>
        private void Gritty(MapGrade g)
        {
            bool dead = g.label == "Deadsector", foundry = g.label == "Foundry", range = g.label == "Test Range";
            if (g.label == "Mars" || g.label == "Moon") return;
            if (g.label == "Manhattan")
            {
                g.contrast = Tune("-lr2GradeCon", 15f);
                g.saturation = Tune("-lr2GradeSat", 2f);
                g.whiteBalanceTemperature = Tune("-lr2GradeWarm", -5f);
                g.whiteBalanceTint = Tune("-lr2GradeTint", -2f);
                _nightWarm = Tune("-lr2GradeNight", -2f);
                g.vignette = 0.17f;
                _darkLift = Tune("-lr2GradeLift", 0.05f);
                return;
            }
            if (g.label == "Jungle")
            {
                g.contrast = Tune("-lr2GradeCon", 13f);
                g.saturation = Tune("-lr2GradeSat", 3f);
                g.whiteBalanceTemperature = Tune("-lr2GradeWarm", 3f);
                _nightWarm = 0f;
                g.vignette = 0.16f;
                _darkLift = Tune("-lr2GradeLift", 0.05f);
                return;
            }
            if (g.label == "Desert")
            {
                g.contrast = Tune("-lr2GradeCon", 14f);
                g.saturation = Tune("-lr2GradeSat", -1f);
                g.whiteBalanceTemperature = Tune("-lr2GradeWarm", 4f);
                _nightWarm = 0f;
                g.vignette = 0.14f;
                _darkLift = 0.02f;
                return;
            }
            g.contrast = Tune("-lr2GradeCon", dead ? 11f : range ? 20f : 17f);
            g.saturation = Tune("-lr2GradeSat", 4f);
            g.whiteBalanceTemperature = Tune("-lr2GradeWarm", dead ? -2f : foundry ? -12f : range ? -14f : -14f);
            g.whiteBalanceTint = Tune("-lr2GradeTint", dead ? -3f : range ? -7f : -4f);      // cooler light alone turns sand pink and the sky violet
            _nightWarm = -g.whiteBalanceTemperature;                                          // under dark clouds there is no orange sun to take back: no blue cast
            g.vignette = 0.17f;
            _darkLift = Tune("-lr2GradeLift", dead ? 0.06f : foundry ? 0.05f : 0.03f);
        }

        private static TextureCurve Curve(bool round, params float[] xy)
        {
            var k = new Keyframe[xy.Length / 2];
            for (int i = 0; i < k.Length; i++) k[i] = new Keyframe(xy[i * 2], xy[i * 2 + 1], 0f, 0f);
            return new TextureCurve(k, 0.5f, round, new Vector2(0f, 1f));
        }

        /// <summary>Colours apart from each other (0.5 = as it is, 1 = twice): sand and orange light, which covered everything, step back;
        /// brick, rust, green and blue paint come forward. The brightest things lose colour, so a flame is white-hot inside and not mustard.</summary>
        private void ColoursApart()
        {
            var c = _profile.Add<ColorCurves>(false);
            c.hueVsSat.Override(Curve(true, 0f, 0.60f, 0.045f, 0.50f, 0.085f, 0.39f, 0.14f, 0.42f, 0.22f, 0.55f, 0.34f, 0.62f, 0.5f, 0.54f, 0.62f, 0.52f, 0.75f, 0.5f, 0.94f, 0.58f));
            c.lumVsSat.Override(Curve(false, 0f, 0.5f, 0.15f, 0.56f, 0.45f, 0.53f, 0.8f, 0.44f, 1f, 0.33f));
        }

        private void ApplyGrade()
        {
            var g = _grade;

            switch (tonemap)
            {
                case TonemapChoice.Neutral:
                    _tone.mode.Override(TonemappingMode.Neutral);
                    break;
                case TonemapChoice.Custom:
                    _tone.mode.Override(TonemappingMode.Custom);
                    _tone.toeStrength.Override(toeStrength);
                    _tone.toeLength.Override(toeLength);
                    _tone.shoulderStrength.Override(shoulderStrength);
                    _tone.shoulderLength.Override(shoulderLength);
                    _tone.shoulderAngle.Override(shoulderAngle);
                    _tone.gamma.Override(gamma);
                    break;
            }

            _wbBase = g.whiteBalanceTemperature;
            _warmShown = WeatherWarm;
            _wb.temperature.Override(Mathf.Clamp(_wbBase + WeatherWarm, -100f, 100f));
            _wb.tint.Override(g.whiteBalanceTint);

            // grey is HDRP's "no tint": this removes the brown split toning the map volume carries
            _split.shadows.Override(Color.grey);
            _split.highlights.Override(Color.grey);
            _split.balance.Override(0f);

            _smh.shadows.Override(g.shadows);
            _smh.midtones.Override(g.midtones);
            _smh.highlights.Override(g.highlights);

            // contrast is set here so that CombatPostFX (0..12 at low health, priority 100) does not cause a jump
            _color.contrast.Override(g.contrast);
            _color.saturation.Override(g.saturation);
            _color.postExposure.Override(g.postExposure);

            _bloom.intensity.Override(g.bloomIntensity);
            _bloom.threshold.Override(g.bloomThreshold);
            _bloom.scatter.Override(g.bloomScatter);
            _bloom.dirtIntensity.Override(g.lensDirt);

            _vignette.intensity.Override(g.vignette);
            _vignette.smoothness.Override(0.5f);

            _ca.intensity.Override(g.aberration);
            _flare.intensity.Override(g.flareIntensity);
            _flare.streaksIntensity.Override(g.flareStreaks);
            // 12-19 (user: "there are floating lights ... those are lame"): the flare's ghosts drew a soft orange disc in the air
            // over every lamp and a second sun beside the sun (pictures q130 newlamp_0, _2, _4). The ghosts are off; the streaks stay.
            _flare.firstFlareIntensity.Override(0f);
            _flare.secondaryFlareIntensity.Override(0f);
            _flare.warpedFlareIntensity.Override(0f);
        }

        private void CaptureBodycam()
        {
            var cams = FindObjectsByType<BodycamPostFX>();
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i] == null || !cams[i].TryGetComponent(out Volume v)) continue;
                var p = v.profile;   // an instance of the scene profile, so the asset is not edited
                if (p != null && p.TryGet(out ChromaticAberration ca))
                {
                    _bodycamVolume = v;
                    _bodycamCa = ca;
                    _bodycamCaOriginal = ca.intensity.value;
                    return;
                }
            }
        }

        // ------------------------------------------------------------------ settings and events

        private void OnSettingsChanged()
        {
            float s = LR2Settings.LookStrength;
            if (_bodycamCa != null)
                _bodycamCa.intensity.value = _bodycamCaOriginal * Mathf.Lerp(1f, bodycamAberrationScale, s);
        }

        private void OnKilled(KillEvent e)
        {
            if (!playerDriven || e.killer == null || !e.killer.IsLocalPlayer || e.victim == e.killer) return;
            _kick = Mathf.Max(_kick, e.headshot ? 1f : 0.7f);
        }

        private void OnNoise(NoiseEvent e)
        {
            if (!playerDriven || e.type != NoiseType.Explosion || _player == null || !_player.IsAlive) return;
            float d = Vector3.Distance(e.position, _player.Position);
            if (d < concussionRange) _concuss = Mathf.Max(_concuss, 1f - d / concussionRange);
        }

        private void OnDestroy()
        {
            LR2Settings.Changed -= OnSettingsChanged;
            GameEvents.Killed -= OnKilled;
            GameEvents.Noise -= OnNoise;
            if (_bodycamCa != null) _bodycamCa.intensity.value = _bodycamCaOriginal;
            if (_profile != null)
            {
                // Destroy(profile) alone leaves its components behind, nine objects per scene load
                for (int i = 0; i < _profile.components.Count; i++)
                    if (_profile.components[i] != null) Destroy(_profile.components[i]);
                Destroy(_profile);
            }
        }

        // ------------------------------------------------------------------ per frame (no allocation)

        private void Update()
        {
            if (_volume == null) return;
            float dt = Time.unscaledDeltaTime;
            float target = ShotStrength >= 0f ? ShotStrength : LR2Settings.LookStrength;
            _fade = Mathf.MoveTowards(_fade, target, dt * FadeInPerSecond);
            bool on = _fade > 0.001f;
            if (on != _volumeOn) { _volumeOn = on; _volume.enabled = on; }
            if (!on) return;
            _volume.weight = _fade;
            if (_smh != null && _darkLift > 0f && Mathf.Abs(_darkLift * WeatherSystem.Night - _liftShown) > 0.002f)
            {
                _liftShown = _darkLift * WeatherSystem.Night;
                var s = _grade.shadows;
                s.w = _liftShown;
                _smh.shadows.Override(s);
            }
            float warm = WeatherWarm + _nightWarm * Mathf.Clamp01(WeatherSystem.Night);
            if (_wb != null && Mathf.Abs(warm - _warmShown) > 0.05f)
            {
                _warmShown = warm;
                _wb.temperature.Override(Mathf.Clamp(_wbBase + warm, -100f, 100f));
            }
            // The tone curve is switched, not blended (an enum parameter takes the new value at any weight above 0): it
            // is only on at full strength. Below that the map's own curve stays and the rest of the grade still blends.
            if (_tone != null) _tone.active = _fade >= 0.999f;

            if (_player == null && Time.unscaledTime >= _nextPlayerLookup)
            {
                _nextPlayerLookup = Time.unscaledTime + 1f;
                _player = Combatant.FindLocalPlayer();
                _soldier = _player != null ? _player.GetComponent<SoldierController>() : null;
            }

            _kick = Mathf.MoveTowards(_kick, 0f, dt * killDecayPerSecond);
            _concuss = Mathf.MoveTowards(_concuss, 0f, dt * concussionDecayPerSecond);
            float kick = _kick, concuss = _concuss;
            if (KillcamDirector.IsPlaying) { kick = 0f; concuss = 0f; _kick = 0f; _concuss = 0f; }   // the replay is the killer's view

            bool ownView = playerDriven && _soldier != null && !KillcamDirector.IsPlaying && _player != null && _player.IsAlive;
            float ads = ownView ? Mathf.Clamp01(_soldier.AimEased) : 0f;

            var g = _grade;
            float strike = LR2StormFx.ViewExposure;   // B289: the flash of a strike
            // 12-26: the iris jumps only a little, or the ground behind is as bright as the ground under the bolt
            if (strike > 0f && LR2LightLook.Grade) strike *= LR2LightLook.Bolt ? 0.2f : 0.6f;   // +2.6 stops on top of the bolt's own lamps lit the ground like noon
            _color.postExposure.value = g.postExposure + kick * killExposure - concuss * concussionExposure + strike;
            if (_flare != null) _flare.streaksIntensity.value = LR2StormFx.BoltShowing ? 0f : g.flareStreaks;
            _color.saturation.value = g.saturation + kick * killSaturation - concuss * concussionSaturation;
            _vignette.intensity.value = g.vignette + ads * adsVignette + concuss * 0.08f;
        }
    }
}
