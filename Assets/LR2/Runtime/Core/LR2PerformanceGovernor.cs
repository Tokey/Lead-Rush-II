using System;
using LR2.Game;
using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// B226: automatic runtime performance governor. Watches unscaled frame time and, under sustained budget pressure,
    /// lowers the dynamic-resolution scale, then turns runtime DXR off, then steps the graphics preset down one level.
    /// It never writes PlayerPrefs. It is off on every scripted run (<see cref="LR2RunFlags"/>), under the graphics pins
    /// a bench uses, and it holds at full quality while an experiment, Turing or Replay Studio session runs, because a
    /// picture that changes mid-session confounds those studies.
    /// </summary>
    public sealed class LR2PerformanceGovernor : MonoBehaviour
    {
        public static LR2PerformanceGovernor Instance { get; private set; }
        public static int CurrentTier { get; private set; }
        public static float CurrentRenderScale { get; private set; } = 1f;
        public static float SmoothedFrameMs { get; private set; } = 16.67f;
        public static float P99FrameMs { get; private set; } = 16.67f;
        public static bool IsGoverning { get; private set; }
        public static string DisabledReason { get; private set; } = "";

        private const int RingSize = 120;
        private readonly float[] _ring = new float[RingSize];
        private readonly float[] _scratch = new float[RingSize];
        private int _ringIdx;
        private int _ringCount;
        private float _overBudgetSeconds;
        private float _underBudgetSeconds;
        private bool _dxrSuppressedByGovernor;
        // Review fix (12-14): the preset is read when the governor lowers it, not once at Awake, and only a level the
        // governor itself set is ever restored. A preset the player picks in the meantime wins and becomes the new baseline.
        private int _baselineQualityLevel = -1;
        private int _forcedQualityLevel = -1;
        private bool _heldForSession;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            CurrentTier = 0;
            CurrentRenderScale = 1f;
            SmoothedFrameMs = 16.67f;
            P99FrameMs = 16.67f;
            IsGoverning = false;
            DisabledReason = "";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null) return;
            string reason = CheckDisabledReason();
            if (!string.IsNullOrEmpty(reason))
            {
                DisabledReason = reason;
                IsGoverning = false;
                return;
            }
            var go = new GameObject("[LR2 Performance Governor]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<LR2PerformanceGovernor>();
        }

        private static string CheckDisabledReason()
        {
            string automated = LR2RunFlags.AutomationReason;
            if (automated != null) return automated;
            if (LR2GraphicsCli.LegacyLighting) return "-lr2LegacyLighting";
            if (LR2GraphicsCli.LightShots) return "-lr2LightShots";
            if (LR2GraphicsCli.QualityIndex >= 0) return "-lr2Quality";
            if (LR2RunFlags.HasFlag("-lr2NoPerfGovernor")) return "-lr2NoPerfGovernor";
            return "";
        }

        private static bool StudySessionActive =>
            ExperimentSessionRunner.IsSessionActive || TuringTestRunner.IsSessionActive || ReplayStudio.IsActive;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            IsGoverning = true;
            DisabledReason = "";
            CurrentTier = 0;
            UpscalerBackend.GovernorScale = 1f;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                RestoreBaseline();
                Instance = null;
                IsGoverning = false;
            }
        }

        private void OnApplicationQuit() => RestoreBaseline();

        private void RestoreBaseline()
        {
            if (_dxrSuppressedByGovernor)
            {
                LR2RayTracingController.RuntimeDxrSuppressed = false;
                _dxrSuppressedByGovernor = false;
                if (LR2RayTracingController.Instance != null) LR2RayTracingController.ApplyAll();
            }
            UpscalerBackend.GovernorScale = 1f;
            CurrentRenderScale = 1f;
            RestoreQuality();
            CurrentTier = 0;
            _overBudgetSeconds = 0f;
            _underBudgetSeconds = 0f;
        }

        private void RestoreQuality()
        {
            if (_forcedQualityLevel >= 0 && _baselineQualityLevel >= 0 && QualitySettings.GetQualityLevel() == _forcedQualityLevel)
            {
                QualitySettings.SetQualityLevel(_baselineQualityLevel, true);
                if (LR2RayTracingController.Instance != null) LR2RayTracingController.ApplyAll();
            }
            _forcedQualityLevel = -1;
        }

        private void Update()
        {
            if (StudySessionActive)
            {
                if (!_heldForSession) { RestoreBaseline(); _heldForSession = true; }
                return;
            }
            _heldForSession = false;

            // The player (or the settings screen re-applying their preset) changed the level the governor had set.
            if (_forcedQualityLevel >= 0 && QualitySettings.GetQualityLevel() != _forcedQualityLevel)
            {
                _forcedQualityLevel = -1;
                if (CurrentTier > 2) CurrentTier = 2;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || dt > 0.25f) return; // ignore scene-load / alt-tab hitches

            float ms = dt * 1000f;
            SmoothedFrameMs = Mathf.Lerp(SmoothedFrameMs, ms, 0.08f);
            _ring[_ringIdx] = ms;
            _ringIdx = (_ringIdx + 1) % RingSize;
            if (_ringCount < RingSize) _ringCount++;

            if (_ringCount >= 30 && _ringIdx % 15 == 0)
            {
                Array.Copy(_ring, _scratch, _ringCount);
                Array.Sort(_scratch, 0, _ringCount);
                int p99Index = Mathf.Clamp(Mathf.FloorToInt((_ringCount - 1) * 0.99f), 0, _ringCount - 1);
                P99FrameMs = _scratch[p99Index];
            }

            int fpsLimit = LR2Settings.FrameRateLimit > 0 ? Mathf.Clamp(LR2Settings.FrameRateLimit, 30, 120) : 60;
            float targetMs = 1000f / fpsLimit;
            float ratio = SmoothedFrameMs / targetMs;

            if (CurrentTier < 3)
            {
                float stepThreshold = CurrentTier == 0 ? 1.30f : CurrentTier == 1 ? 1.50f : 1.75f;
                float requiredHold = CurrentTier == 0 ? 4.0f : CurrentTier == 1 ? 4.5f : 5.0f;
                if (ratio > stepThreshold)
                {
                    _overBudgetSeconds += dt;
                    _underBudgetSeconds = 0f;
                    if (_overBudgetSeconds >= requiredHold)
                    {
                        _overBudgetSeconds = 0f;
                        ApplyTier(CurrentTier + 1);
                    }
                    return;
                }
            }

            _overBudgetSeconds = 0f;
            if (CurrentTier > 0 && ratio < 0.82f)
            {
                _underBudgetSeconds += dt;
                if (_underBudgetSeconds >= 8.0f)
                {
                    _underBudgetSeconds = 0f;
                    ApplyTier(CurrentTier - 1);
                }
            }
            else
            {
                _underBudgetSeconds = 0f;
            }
        }

        private void ApplyTier(int tier)
        {
            tier = Mathf.Clamp(tier, 0, 3);
            if (tier == CurrentTier) return;
            CurrentTier = tier;

            // Review fix (12-14): the old ScalableBufferManager.ResizeBuffers call did nothing, because HDRP's software
            // dynamic resolution takes its scale from UpscalerBackend's scaler. With no upscaler active there is no scaling,
            // so DXR goes off one tier earlier instead.
            bool canScale = UpscalerBackend.ActiveKind != LR2UpscalerKind.Native;
            float scale = !canScale || tier == 0 ? 1.0f : tier == 1 ? 0.85f : tier == 2 ? 0.75f : 0.67f;
            CurrentRenderScale = scale;
            UpscalerBackend.GovernorScale = scale;

            bool wantSuppressDxr = tier >= (canScale ? 2 : 1);
            if (wantSuppressDxr != _dxrSuppressedByGovernor)
            {
                _dxrSuppressedByGovernor = wantSuppressDxr;
                LR2RayTracingController.RuntimeDxrSuppressed = wantSuppressDxr;
                if (LR2RayTracingController.Instance != null) LR2RayTracingController.ApplyAll();
            }

            if (tier >= 3)
            {
                if (_forcedQualityLevel >= 0) return;
                int current = QualitySettings.GetQualityLevel();
                var basePreset = GraphicsPresetContract.FromQualityIndex(current);
                var loweredPreset = (LR2GraphicsPreset)Mathf.Max(0, (int)basePreset - 1);
                int q = GraphicsPresetContract.ResolveQualityIndex(loweredPreset);
                if (q >= 0 && q != current)
                {
                    _baselineQualityLevel = current;
                    _forcedQualityLevel = q;
                    QualitySettings.SetQualityLevel(q, true);
                    if (LR2RayTracingController.Instance != null) LR2RayTracingController.ApplyAll();
                }
            }
            else
            {
                RestoreQuality();
            }
        }
    }
}
