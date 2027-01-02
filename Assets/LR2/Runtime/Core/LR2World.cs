using System;
using LR2.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.Core
{
    /// <summary>Sky look for a world: Earth HDRI/weather sky, dusty Martian sky, or airless lunar sky.</summary>
    public enum LR2SkyKind
    {
        EarthHdri = 0,
        MarsDust = 1,
        MoonSpace = 2
    }

    /// <summary>
    /// Physical rules of one world (gravity, air, sound transmission, wind, sky and outside suit readings).
    /// Earth holds the exact numbers the game already uses, so nothing changes on the five existing maps.
    /// </summary>
    public readonly struct LR2WorldRules
    {
        public readonly string Name;
        /// <summary>Surface gravity in m/s^2 (Earth 9.81, Mars 3.71, Moon 1.62).</summary>
        public readonly float Gravity;
        /// <summary>Air density relative to Earth sea level (Earth 1.0, Mars 0.015, Moon 0.0).</summary>
        public readonly float AirDensity;
        /// <summary>True when soldiers can breathe outside without a sealed suit.</summary>
        public readonly bool Breathable;
        /// <summary>Outside airborne sound transmission factor, 0..1 (Earth 1.0, Mars 0.22, Moon 0.0).</summary>
        public readonly float SoundFactor;
        /// <summary>Wind strength multiplier relative to Earth weather (Earth 1.0, Mars 0.35, Moon 0.0).</summary>
        public readonly float Wind;
        public readonly LR2SkyKind SkyKind;
        /// <summary>Outside pressure in kPa for suit read-outs (Earth 101.3, Mars 0.61, Moon 0.0).</summary>
        public readonly float PressureKpa;
        /// <summary>Outside temperature in degrees Celsius for suit read-outs (Earth 16, Mars -60, Moon -130).</summary>
        public readonly float TemperatureC;

        public LR2WorldRules(string name, float gravity, float airDensity, bool breathable,
            float soundFactor, float wind, LR2SkyKind skyKind, float pressureKpa, float temperatureC)
        {
            Name = name;
            Gravity = Mathf.Max(0.1f, gravity);
            AirDensity = Mathf.Max(0f, airDensity);
            Breathable = breathable;
            SoundFactor = Mathf.Clamp01(soundFactor);
            Wind = Mathf.Max(0f, wind);
            SkyKind = skyKind;
            PressureKpa = Mathf.Max(0f, pressureKpa);
            TemperatureC = temperatureC;
        }

        public static readonly LR2WorldRules Earth = new LR2WorldRules(
            "Earth", 9.81f, 1f, true, 1f, 1f, LR2SkyKind.EarthHdri, 101.3f, 16f);

        public static readonly LR2WorldRules Mars = new LR2WorldRules(
            "Mars", 3.71f, 0.015f, false, 0.22f, 0.35f, LR2SkyKind.MarsDust, 0.61f, -60f);

        public static readonly LR2WorldRules Moon = new LR2WorldRules(
            "Moon", 1.62f, 0f, false, 0f, 0f, LR2SkyKind.MoonSpace, 0f, -130f);
    }

    /// <summary>
    /// B430: active world rules for the loaded scene. Picked automatically by scene name, with optional
    /// command-line overrides <c>-lr2Gravity x</c> and <c>-lr2Air x</c> so Mars or Moon physics can be tested on any map.
    /// On all five existing Earth maps without overrides every helper returns the exact neutral identity (1.0 or 9.81).
    /// </summary>
    public static class LR2World
    {
        public const float EarthGravity = 9.81f;
        public const float EarthSpeedOfSound = 343f;
        private const float MarsSpeedOfSound = 240f;

        private static LR2WorldRules _current = LR2WorldRules.Earth;
        private static bool _initialized;
        private static bool _isEarthDefault = true;
        private static float _gravityScale = 1f;
        private static float _jumpVelocityScale = 1f;
        private static float _airControlScale = 1f;
        private static float _slideFrictionScale = 1f;
        private static float _jumpHangScale = 1f;
        private static float _stepDownScale = 1f;
        private static float _speedOfSound = EarthSpeedOfSound;

        public static event Action<LR2WorldRules> Changed;

        public static LR2WorldRules Current
        {
            get
            {
                if (!_initialized) ApplyScene(SceneManager.GetActiveScene().name);
                return _current;
            }
        }

        public static string Name => Current.Name;
        /// <summary>World gravity in m/s^2 (9.81 on Earth, 3.71 on Mars, 1.62 on Moon).</summary>
        public static float Gravity => Current.Gravity;
        /// <summary>Gravity divided by 9.81 (exact 1.0 on Earth).</summary>
        public static float GravityScale => _initialized ? _gravityScale : Current.Gravity / EarthGravity;
        /// <summary>Air density relative to Earth (1.0 on Earth, 0.015 on Mars, 0.0 on Moon).</summary>
        public static float AirDensity => Current.AirDensity;
        /// <summary>True on Earth; false on Mars, Moon, or thin-air overrides.</summary>
        public static bool Breathable => Current.Breathable;
        /// <summary>Outside airborne sound factor, 0..1 (1.0 on Earth).</summary>
        public static float SoundFactor => Current.SoundFactor;
        /// <summary>Wind strength multiplier (1.0 on Earth, 0.35 on Mars, 0.0 on Moon).</summary>
        public static float WindFactor => Current.Wind;
        public static LR2SkyKind SkyKind => Current.SkyKind;
        public static float PressureKpa => Current.PressureKpa;
        public static float TemperatureC => Current.TemperatureC;

        /// <summary>True when running unmodified Earth rules (fast-path guard so existing maps stay bit-identical).</summary>
        public static bool IsEarthDefault => _initialized ? _isEarthDefault : Current.Name == "Earth" && _isEarthDefault;

        /// <summary>True when outside air is effectively vacuum (below 0.005 of Earth density).</summary>
        public static bool IsVacuum => Current.AirDensity < 0.005f;

        /// <summary>True when outside atmosphere supports open combustion (oxygen and air pressure).</summary>
        public static bool SupportsFire => Current.Breathable && Current.AirDensity >= 0.1f;

        /// <summary>Buoyancy factor for hot gas and smoke (1.0 on Earth, 0.0 in vacuum).</summary>
        public static float BuoyancyScale => Current.AirDensity;

        /// <summary>Airborne speed of sound in m/s (343 on Earth, ~240 on Mars).</summary>
        public static float SpeedOfSound => _initialized ? _speedOfSound : EarthSpeedOfSound;

        /// <summary>Air-control responsiveness multiplier for SoldierMovement (1.0 on Earth, up to ~1.71 on Moon).</summary>
        public static float AirControlScale => _initialized ? _airControlScale : 1f;

        /// <summary>Slide brake friction multiplier for SoldierMovement (1.0 on Earth, ~0.85 on Mars, ~0.76 on Moon).</summary>
        public static float SlideFrictionScale => _initialized ? _slideFrictionScale : 1f;

        /// <summary>Jump hang-time ratio vs Earth (1.0 on Earth, ~2.07 on Mars, 3.5 capped on Moon), used by bots.</summary>
        public static float JumpHangScale => _initialized ? _jumpHangScale : 1f;

        /// <summary>Step-down grace time multiplier (1.0 on Earth), keeps small curbs from triggering fall poses in low-g.</summary>
        public static float StepDownScale => _initialized ? _stepDownScale : 1f;

        /// <summary>Scales a soldier's configured movement gravity (17 m/s^2 on Earth -> 6.43 Mars, 2.81 Moon).</summary>
        public static float ScaleSoldierGravity(float earthSoldierGravity) =>
            IsEarthDefault ? earthSoldierGravity : earthSoldierGravity * _gravityScale;

        /// <summary>
        /// Scales jump take-off velocity by gScale^0.25 so peak height grows by 1/sqrt(gScale) without breaking map ceilings:
        /// Earth 0.80 m / 0.61 s, Mars 1.29 m / 1.27 s, Moon 1.95 m / 2.36 s.
        /// </summary>
        public static float ScaleJumpVelocity(float earthJumpVelocity) =>
            IsEarthDefault ? earthJumpVelocity : earthJumpVelocity * _jumpVelocityScale;

        /// <summary>
        /// Dust particle gravityModifier: stays exact on Earth; in vacuum becomes +1.0 so dust falls in clean parabolic arcs
        /// under the world's gravity instead of floating.
        /// </summary>
        public static float DustGravityModifier(float earthModifier)
        {
            float air = Current.AirDensity;
            if (air >= 0.99f) return earthModifier;
            return Mathf.Lerp(1f, earthModifier, Mathf.Clamp01(air * 3f));
        }

        /// <summary>True when fire can burn at <paramref name="worldPosition"/> (Earth outside, or inside a pressurized LR2AirVolume).</summary>
        public static bool SupportsFireAt(Vector3 worldPosition)
        {
            if (SupportsFire) return true;
            return LR2AirVolume.HasAny && LR2AirVolume.BreathableAt(worldPosition);
        }

        /// <summary>Selects world rules from a scene name. All present maps and unknown names default to Earth.</summary>
        public static LR2WorldRules RulesForScene(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return LR2WorldRules.Earth;
            if (sceneName.IndexOf("Mars", StringComparison.OrdinalIgnoreCase) >= 0) return LR2WorldRules.Mars;
            if (sceneName.IndexOf("Moon", StringComparison.OrdinalIgnoreCase) >= 0
                || sceneName.IndexOf("Lunar", StringComparison.OrdinalIgnoreCase) >= 0) return LR2WorldRules.Moon;
            return LR2WorldRules.Earth;
        }

        /// <summary>Applies scene rules plus any <c>-lr2Gravity</c> / <c>-lr2Air</c> command-line switches.</summary>
        public static void ApplyScene(string sceneName)
        {
            var rules = ApplyCommandLine(RulesForScene(sceneName));
            ApplyRules(rules);
        }

        /// <summary>Applies an explicit ruleset and syncs <see cref="Physics.gravity"/>.</summary>
        public static void ApplyRules(LR2WorldRules rules)
        {
            _current = rules;
            _initialized = true;

            _isEarthDefault = Mathf.Approximately(rules.Gravity, EarthGravity)
                && Mathf.Approximately(rules.AirDensity, 1f)
                && rules.Breathable
                && Mathf.Approximately(rules.SoundFactor, 1f)
                && Mathf.Approximately(rules.Wind, 1f)
                && rules.SkyKind == LR2SkyKind.EarthHdri;

            if (_isEarthDefault)
            {
                _gravityScale = 1f;
                _jumpVelocityScale = 1f;
                _airControlScale = 1f;
                _slideFrictionScale = 1f;
                _jumpHangScale = 1f;
                _stepDownScale = 1f;
                _speedOfSound = EarthSpeedOfSound;
            }
            else
            {
                float s = Mathf.Clamp(rules.Gravity / EarthGravity, 0.05f, 4f);
                _gravityScale = rules.Gravity / EarthGravity;
                _jumpVelocityScale = Mathf.Pow(s, 0.25f);
                _airControlScale = s < 1f ? Mathf.Lerp(1f, 1.85f, Mathf.Clamp01(1f - s)) : 1f;
                _slideFrictionScale = s <= 1f ? Mathf.Lerp(0.60f, 1f, Mathf.Sqrt(Mathf.Clamp01(s))) : Mathf.Min(1.4f, Mathf.Sqrt(s));
                _jumpHangScale = Mathf.Clamp(Mathf.Pow(s, -0.75f), 0.5f, 3.5f);
                _stepDownScale = 1f / Mathf.Sqrt(Mathf.Clamp(s, 0.25f, 2f));
                _speedOfSound = rules.SkyKind == LR2SkyKind.MarsDust
                    ? MarsSpeedOfSound
                    : Mathf.Lerp(MarsSpeedOfSound, EarthSpeedOfSound, Mathf.Clamp01(rules.AirDensity));
            }

            Physics.gravity = new Vector3(0f, -rules.Gravity, 0f);
            Changed?.Invoke(rules);
        }

        private static LR2WorldRules ApplyCommandLine(LR2WorldRules baseRules)
        {
            float grav = LR2RunFlags.Number("-lr2Gravity", -1f);
            float air = LR2RunFlags.Number("-lr2Air", -1f);
            bool hasGrav = grav > 0f;
            bool hasAir = air >= 0f;
            if (!hasGrav && !hasAir) return baseRules;

            float g = hasGrav ? Mathf.Clamp(grav, 0.1f, 40f) : baseRules.Gravity;
            float a = hasAir ? Mathf.Clamp(air, 0f, 4f) : baseRules.AirDensity;
            bool breathable = hasAir ? a >= 0.35f : baseRules.Breathable;
            float sound = hasAir ? (a <= 0.001f ? 0f : Mathf.Clamp01(Mathf.Pow(a, 0.36f))) : baseRules.SoundFactor;
            float wind = hasAir ? (a <= 0.001f ? 0f : Mathf.Min(1f, Mathf.Pow(a, 0.25f))) : baseRules.Wind;
            float kpa = hasAir ? 101.3f * a : baseRules.PressureKpa;
            float tempC = hasAir && a < 0.35f
                ? Mathf.Lerp(-130f, -35f, Mathf.Clamp01(a / 0.35f))
                : baseRules.TemperatureC;
            string name = hasGrav || hasAir ? baseRules.Name + "*" : baseRules.Name;
            return new LR2WorldRules(name, g, a, breathable, sound, wind, baseRules.SkyKind, kpa, tempC);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _initialized = false;
            _current = LR2WorldRules.Earth;
            _isEarthDefault = true;
            _gravityScale = _jumpVelocityScale = _airControlScale = _slideFrictionScale = _jumpHangScale = _stepDownScale = 1f;
            _speedOfSound = EarthSpeedOfSound;
            Changed = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void HookScenes()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            ApplyScene(SceneManager.GetActiveScene().name);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            ApplyScene(World.City.LR2City.Key(scene));    // a map built in the trial scene has its own world, whichever hook runs first
        }
    }
}
