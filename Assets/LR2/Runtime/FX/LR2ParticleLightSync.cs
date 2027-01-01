using LR2.Audio;
using LR2.Core;
using LR2.World;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// B242: feeds the shader "LR2/ParticleLit" with the sun and the sky. Three globals, set from script (no HDRP API needed):
    /// <c>_LR2SunDir</c> (xyz = direction to the sun, w = 1 outside and about 0.15 under a roof), <c>_LR2SunColor</c> (colour times
    /// the sun's lux) and <c>_LR2Ambient</c> (a share of the sun's lux, with a floor for night). The shader multiplies by HDRP's
    /// current exposure itself. It hands the ways of the last rounds to the smoke cards (<c>_LR2SmokeShotA</c>, <c>B</c>, <c>Count</c>;
    /// LR2_BulletCarve.hlsl cuts tunnels there). Also keeps <see cref="ViewPosition"/>, the position of the main camera, so a gun can skip
    /// smoke when it is far from the player without calling Camera.main itself. One instance, created on first use.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LR2ParticleLightSync : MonoBehaviour
    {
        private static readonly int SunDirId = Shader.PropertyToID("_LR2SunDir");
        private static readonly int SunColorId = Shader.PropertyToID("_LR2SunColor");
        private static readonly int AmbientId = Shader.PropertyToID("_LR2Ambient");
        private static readonly int SmokeShotAId = Shader.PropertyToID("_LR2SmokeShotA");
        private static readonly int SmokeShotBId = Shader.PropertyToID("_LR2SmokeShotB");
        private static readonly int SmokeShotCountId = Shader.PropertyToID("_LR2SmokeShotCount");
        private static LR2ParticleLightSync _instance;

        private const int MaxSmokeShots = 16, KeptSmokeShots = 96;      // more are kept than drawn: the killcam shows a moment some seconds back
        private const float SmokeShotLife = 2.6f;
        private struct SmokeShot { public Vector3 a, b; public float born; }
        private static readonly SmokeShot[] s_smokeShots = new SmokeShot[KeptSmokeShots];
        private static readonly Vector4[] s_smokeShotA = new Vector4[MaxSmokeShots];
        private static readonly Vector4[] s_smokeShotB = new Vector4[MaxSmokeShots];
        private static int s_nextSmokeShot;
        private static bool s_hadSmokeShots;
        /// <summary>For the picture runs: the same moment without the holes of rounds and blasts, in cards, haze and dust.</summary>
        internal static bool HolesOff;

        [Tooltip("Ambient light as a share of the sun's lux (a clear sky gives about 0.2 of the direct light).")]
        [SerializeField, Range(0f, 0.5f)] private float ambientShare = 0.20f;
        [Tooltip("Lowest ambient, in lux, so smoke is not black at night. Exposure is high at night, so keep it small.")]
        [SerializeField, Min(0f)] private float ambientFloorLux = 3f;
        [Tooltip("Share of the sun kept under a roof (no shadow maps are read, so a roof test stands in for them).")]
        [SerializeField, Range(0f, 1f)] private float indoorSunScale = 0.15f;
        [SerializeField, Min(0.05f)] private float refreshSeconds = 0.25f;

        /// <summary>About how much light falls on the player now, in lux: half the sun (the side away from it gets none) plus the
        /// sky, both cut to a tenth under a roof (no lamps: indoors the guess is rough). 2000 before the first frame. Used by
        /// LR2ShooterGlow to set the muzzle glow on the player's own gun and hands against the light already there.</summary>
        public static float SceneLux => _instance == null ? 2000f : _instance.Lux();

        /// <summary>The same for the open sky, wherever the player stands: how dark the day is.</summary>
        public static float OpenLux => _instance == null ? 20000f
            : Mathf.Max(_instance._color.x, _instance._color.y) * Mathf.Clamp01(_instance._dir.y * 4f + 0.5f) * 0.5f + Mathf.Max(_instance._ambient.y, _instance._ambient.z);

        private float Lux()
        {
            float sun = Mathf.Max(_color.x, Mathf.Max(_color.y, _color.z)) * Mathf.Clamp01(_dir.y * 4f + 0.5f);
            float sky = Mathf.Max(_ambient.x, Mathf.Max(_ambient.y, _ambient.z));
            float inside = Mathf.InverseLerp(1f, indoorSunScale, _sunScale);     // 0 outdoors, 1 under a roof
            return (sun * 0.5f * _sunScale + sky) * Mathf.Lerp(1f, 0.1f, inside);
        }

        /// <summary>Position of the main camera as of the last frame (zero before the first one).</summary>
        public static Vector3 ViewPosition { get; private set; }
        public static bool HasView { get; private set; }
        /// <summary>The view nearest to a point: side by side the right half has an eye of its own.</summary>
        public static Vector3 ViewNear(Vector3 at) =>
            LR2.Game.SideBySideView.TryRightEye(out Vector3 right) && (right - at).sqrMagnitude < (ViewPosition - at).sqrMagnitude ? right : ViewPosition;

        /// <summary>Direction to the sun.</summary>
        public static Vector3 ToSun => _instance != null ? (Vector3)_instance._dir : Vector3.up;

        /// <summary>Share of the sun the particles get now (1 in the open, small under a roof).</summary>
        public static float SunShare => _instance != null ? _instance._sunScale : 1f;

        /// <summary>The light of the sky the particles get now, in lux.</summary>
        internal static float SkyLux => _instance != null ? Mathf.Max(0.01f, _instance._ambient.y) : 8000f;

        private Light _sun;
        private float _nextRefresh;
        private float _sunScale = 1f;
        private float _sunScaleTarget = 1f;
        private Vector4 _dir = new Vector4(0.35f, 0.8f, 0.45f, 1f);
        private Vector4 _color = new Vector4(1f, 0.95f, 0.85f, 1f) * 60000f;
        private Vector4 _ambient = new Vector4(0.55f, 0.65f, 0.8f, 1f) * 8000f;

        /// <summary>Creates the sync object once, if the weapon effects are on.</summary>
        public static void Ensure()
        {
            if (_instance != null || !LR2WeaponFxSettings.Enabled) return;
            var go = new GameObject("LR2 Particle Light Sync");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<LR2ParticleLightSync>();
        }

        /// <summary>
        /// A round's way, for the smoke cards (LR2_SiteSmoke, LR2_ParticleLit). It starts 0.55 m ahead of the muzzle, so the gun's own smoke is
        /// left alone. A live round comes here through GameEvents.ShotFired; a round that raises no event (a recorded match, a picture run)
        /// through LR2DustSim.Shot or LR2GroundHaze.TestRound. Once for each round: a second entry takes a slot and cuts the hole twice.
        /// </summary>
        internal static void RecordSmokeShot(Vector3 from, Vector3 to)
        {
            Vector3 diff = to - from;
            float dist = diff.magnitude;
            if (dist <= 0.6f) return;
            Vector3 dir = diff / dist;
            float clamped = Mathf.Min(dist, 70f);
            s_smokeShots[s_nextSmokeShot] = new SmokeShot { a = from + dir * 0.55f, b = from + dir * clamped, born = Time.time };
            s_nextSmokeShot = (s_nextSmokeShot + 1) % KeptSmokeShots;
        }

        internal static void ClearSmokeShots()
        {
            System.Array.Clear(s_smokeShots, 0, s_smokeShots.Length);
            s_nextSmokeShot = 0;
            if (s_hadSmokeShots)
            {
                Shader.SetGlobalInt(SmokeShotCountId, 0);
                s_hadSmokeShots = false;
            }
        }

        private void OnShot(ShotEvent e)
        {
            Vector3 dir = (e.roundDirection.sqrMagnitude > 0.5f ? e.roundDirection : e.direction).normalized;
            Vector3 end = e.hasEndPoint ? e.endPoint : e.origin + dir * 60f;
            RecordSmokeShot(e.origin, end);
        }

        private void Awake()
        {
            GameEvents.ShotFired += OnShot;
            Refresh();
            Push();
        }

        private void Update()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                ViewPosition = cam.transform.position;
                HasView = true;
            }
            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + refreshSeconds;
                Refresh();
            }
            // a flash of the storm is over in a tenth of a second: while one lasts the sun is read in every frame
            var weather = WeatherSystem.Instance;
            bool flash = weather != null && weather.LightningFlash > 0.004f;
            if (flash || _flash) ReadSun();
            _flash = flash;
            _sunScale = Mathf.MoveTowards(_sunScale, _sunScaleTarget, Time.unscaledDeltaTime * 2f);
            if (_dir.w != _sunScale) LR2HitFx.Relight(_sunScale);
            _dir.w = _sunScale;
            Push();
        }

        private bool _flash;

        private void ReadSun()
        {
            if (_sun == null)
            {
                var weather = WeatherSystem.Instance;
                _sun = weather != null && weather.SunLight != null ? weather.SunLight : RenderSettings.sun;
            }
            if (_sun != null)
            {
                Vector3 toSun = -_sun.transform.forward;
                _dir.x = toSun.x; _dir.y = toSun.y; _dir.z = toSun.z;
                Color c = _sun.color;
                float lux = Mathf.Max(0f, _sun.intensity);
                _color.x = c.r * lux; _color.y = c.g * lux; _color.z = c.b * lux;
                float amb = Mathf.Max(lux * ambientShare, ambientFloorLux);
                // sky tint: slightly blue, so shadowed smoke is cooler than the sunlit side
                _ambient.x = 0.78f * amb; _ambient.y = 0.88f * amb; _ambient.z = 1.0f * amb;
            }
        }

        private void Refresh()
        {
            ReadSun();
            var cam = Camera.main;
            // five raycasts at 4 Hz at most; the bots' guns share the answer for the player's position
            _sunScaleTarget = cam != null && LR2Audio.IsIndoors(cam.transform.position) ? indoorSunScale : 1f;
            // two halves share the one value: the mean of both places
            if (LR2.Game.SideBySideView.TryRightEye(out Vector3 right)) _sunScaleTarget = 0.5f * (_sunScaleTarget + (LR2Audio.IsIndoors(right) ? indoorSunScale : 1f));
        }

        private void Push()
        {
            Shader.SetGlobalVector(SunDirId, _dir);
            Shader.SetGlobalVector(SunColorId, _color);
            Shader.SetGlobalVector(AmbientId, _ambient);
            PushSmokeShots();
        }

        /// <summary>How open the hole of a round or a blast still is, for dust, fog and smoke; <paramref name="u"/> = its age, 0 to 1. Right before
        /// its end SmoothStep gives a hair more than 1, and the power of a number below zero is none: one such hole turned the whole layer of fog,
        /// and with it the floor, black for a frame (1 January 2027).</summary>
        internal static float StillOpen(float u, float power) => Mathf.Pow(Mathf.Max(0f, 1f - Mathf.SmoothStep(0.28f, 1f, u)), power);

        private static void PushSmokeShots()
        {
            float now = LR2DustSim.Now;         // the moment that is shown: in the killcam an earlier one
            int n = 0;
            // the newest first: heavy fire keeps the holes that are widest open
            for (int k = 1; k <= KeptSmokeShots && n < MaxSmokeShots; k++)
            {
                var s = s_smokeShots[(s_nextSmokeShot - k + KeptSmokeShots) % KeptSmokeShots];
                if (s.born <= 0f) continue;
                float age = now - s.born;
                if (age < 0f || age > SmokeShotLife) continue;
                float u = age / SmokeShotLife;
                float rad = 0.24f + 0.36f * Mathf.SmoothStep(0f, 1f, age / 0.12f) - 0.42f * Mathf.SmoothStep(0.24f, 1f, u);
                float open = 0.98f * StillOpen(u, 1.20f);
                s_smokeShotA[n] = new Vector4(s.a.x, s.a.y, s.a.z, rad);
                s_smokeShotB[n++] = new Vector4(s.b.x, s.b.y, s.b.z, open);
            }
            if (HolesOff) n = 0;
            if (n > 0)
            {
                Shader.SetGlobalInt(SmokeShotCountId, n);
                Shader.SetGlobalVectorArray(SmokeShotAId, s_smokeShotA);
                Shader.SetGlobalVectorArray(SmokeShotBId, s_smokeShotB);
                s_hadSmokeShots = true;
            }
            else if (s_hadSmokeShots)
            {
                Shader.SetGlobalInt(SmokeShotCountId, 0);
                s_hadSmokeShots = false;
            }
        }

        private void OnDestroy()
        {
            GameEvents.ShotFired -= OnShot;
            if (_instance == this) _instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            HasView = false;
            HolesOff = false;
            System.Array.Clear(s_smokeShots, 0, s_smokeShots.Length);
            s_nextSmokeShot = 0;
            s_hadSmokeShots = false;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                Shader.SetGlobalInt(SmokeShotCountId, 0);
        }
    }
}
