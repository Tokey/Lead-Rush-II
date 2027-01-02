using System;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// 12-22 20:30 (user: "instead of making the entire game brighter, when ads, just make the ads sight bright, keep rest as is"): the
    /// raised sight is a large dark thing in the middle of the picture, so the automatic exposure took the place for darker and made
    /// everything brighter (Foundry at night: 1.74 times). While the player aims, the picture may not get brighter than it was when the
    /// sight came up. It may still get darker (aiming out into the light), and with the sight up for long the eye goes on getting used to
    /// the dark, slowly (<see cref="Drift"/>). The light through the glass itself is <see cref="LR2.Weapons.LR2SightMirror"/>.
    /// <para>The exposure is read back from the graphics card (one texel) while nobody aims, and given to HDRP as the lower limit
    /// (<see cref="WeatherSystem.ExposureFloor"/>). Live play; automated runs only with <c>-lr2Look</c>; off with <c>-lr2NoAimExposure</c>.</para>
    /// </summary>
    [DefaultExecutionOrder(-50)]        // before WeatherSystem hands the limit to the volume
    public sealed class LR2AimExposure : MonoBehaviour
    {
        private const float Room = 0.08f;           // EV the picture may get brighter at once
        private const float Wait = 1.5f, Drift = 0.12f;     // seconds, then EV a second
        private const float Every = 0.1f;
        private static readonly int LensNightId = Shader.PropertyToID("_LR2LensNight");        // LR2_PipScope.shader

        private Action<AsyncGPUReadbackRequest> _answer;
        private Camera _cam;
        private bool _asked, _aiming;
        private static float s_blastUntil, s_blastEv;
        private float _askedAt, _ev, _held, _since;

        /// <summary>Test pictures: false lets the exposure go as before.</summary>
        public static bool On = true;
        /// <summary>The exposure read last (EV100), 0 while nothing is known.</summary>
        public static float Read { get; private set; }

        /// <summary>B423: a blast this far from the eye: for a moment the exposure does not close further than it stands now, or the view
        /// is black behind the flash.</summary>
        public static void Blast(float distance)
        {
            if (Read == 0f || distance > 14f) return;
            if (Time.time >= s_blastUntil) s_blastEv = Read;
            s_blastUntil = Time.time + 1.6f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { On = true; Read = 0f; s_blastUntil = 0f; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (LR2RunFlags.HasFlag("-lr2NoAimExposure") || (LR2RunFlags.IsAutomatedRun && !LR2RunFlags.HasFlag("-lr2Look"))
                || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var go = new GameObject("[LR2 Aim Exposure]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2AimExposure>();
        }

        private void Awake() { _answer = Answer; }

        private void Update()
        {
            var weather = WeatherSystem.Instance;
            var cam = LR2Math.CachedMainCamera();
            Shader.SetGlobalFloat(LensNightId, weather == null ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.8f, WeatherSystem.Night)));
            if (weather == null || cam == null || SideBySideView.Instance != null) { _aiming = false; _ev = 0f; Read = 0f; s_blastUntil = 0f; if (weather != null) { weather.ExposureFloor = float.NegativeInfinity; weather.ExposureCeiling = float.PositiveInfinity; } return; }
            if (cam != _cam) { _cam = cam; _ev = 0f; Read = 0f; s_blastUntil = 0f; }
            bool aiming = On && Aims();
            if (aiming && !_aiming) { _held = _ev; _since = Time.time; }
            _aiming = aiming;
            weather.ExposureFloor = aiming && _held != 0f ? _held - Room - Drift * Mathf.Max(0f, Time.time - _since - Wait) : float.NegativeInfinity;
            weather.ExposureCeiling = Time.time < s_blastUntil ? s_blastEv + 0.1f : float.PositiveInfinity;
            // over the desert's bright sand a near blast washes everything white: the eye stops down at once and opens again
            if (Time.time < s_blastUntil && Desert.DesertSandstorm.Active)
            {
                float since = 1.6f - (s_blastUntil - Time.time);
                float low = s_blastEv + 0.6f * Mathf.Clamp01(since / 0.1f) * Mathf.Clamp01((s_blastUntil - Time.time) / 1.2f);
                weather.ExposureFloor = Mathf.Max(weather.ExposureFloor, low);
                weather.ExposureCeiling = Mathf.Max(weather.ExposureCeiling, low + 0.1f);
            }
            float now = Time.unscaledTime;
            if (_asked ? now < _askedAt + 1f : now < _askedAt + Every) return;
            var history = HDCamera.GetOrCreate(cam).GetCurrentFrameRT((int)HDCameraFrameHistoryType.Exposure);     // red: multiplier, green: EV
            if (history == null || history.rt == null) return;
            _asked = true;
            _askedAt = now;
            AsyncGPUReadback.Request(history.rt, 0, 0, 1, 0, 1, 0, 1, _answer);
        }

        private static bool Aims()
        {
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || !c.IsLocalPlayer) continue;
                if (!c.IsAlive || !c.TryGetComponent<SoldierController>(out var s)) return false;
                return s.ActiveFirearm != null && s.ActiveFirearm.AdsEased > 0.02f;
            }
            return false;
        }

        private void Answer(AsyncGPUReadbackRequest request)
        {
            _asked = false;
            if (request.hasError) return;
            var texel = request.GetData<float>();
            if (texel.Length < 2 || texel[0] <= 0f || texel[0] >= 0.25f) return;       // 1 is a texture nobody has measured into yet
            Read = _ev = texel[1];
        }
    }
}
