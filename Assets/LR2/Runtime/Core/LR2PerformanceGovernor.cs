using System;
using LR2.Game;
using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// B226: automatic runtime performance governor. Watches unscaled frame time and, under sustained budget pressure,
    /// turns runtime DXR off, then lowers the dynamic-resolution scale, then steps the graphics preset down one level.
    /// DXR goes first and stays off (B236): it costs more than everything else together (17 of 30 ms at High Fidelity on an
    /// RTX 3080), and without it there is always room in the budget, so a governor that tried it again switched the light of
    /// the whole map every few seconds. It comes back when the player sets RAY TRACING again or restarts the game.
    /// A lowered preset stays as well (B257): one level up and down again changed lamps, probes and bounce light in mid-game.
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
        private bool _dxrSetting;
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
            if (LR2RunFlags.HasFlag("-lr2NoPerfGovernor")) return "-lr2NoPerfGovernor";
            if (LR2RunFlags.HasFlag("-lr2FilmStage") || LR2RunFlags.HasFlag("-lr2Trailer")) return "a film is made: every picture takes the time it needs";
            if (Forced) return "";
            string automated = LR2RunFlags.AutomationReason;
            if (automated != null) return automated;
            if (LR2GraphicsCli.LegacyLighting) return "-lr2LegacyLighting";
            if (LR2GraphicsCli.LightShots) return "-lr2LightShots";
            if (LR2GraphicsCli.QualityIndex >= 0) return "-lr2Quality";
            return "";
        }

        /// <summary>-lr2ForceGovernor: governs a scripted run too, to test the governor itself. -lr2GovernorFps N sets its budget there.</summary>
        public static bool Forced => LR2RunFlags.HasFlag("-lr2ForceGovernor");

        private static int _testFps = -1;

        private static int TestFps
        {
            get
            {
                if (_testFps >= 0) return _testFps;
                var a = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(a, "-lr2GovernorFps");
                return _testFps = Forced && i >= 0 && i + 1 < a.Length && int.TryParse(a[i + 1], out int n) ? n : 0;
            }
        }

        /// <summary>An experiment, a Turing test or Replay Studio runs: the picture must stay the same for all of it.</summary>
        internal static bool StudySessionActive =>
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
            _dxrSetting = LR2Settings.RayTracing;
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
            SuppressDxr(false);
            bool scaleChanged = !Mathf.Approximately(UpscalerBackend.GovernorScale, 1f);
            UpscalerBackend.GovernorScale = 1f;
            if (scaleChanged) UpscalerBackend.NotifyGovernorScaleChanged();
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
                LR2Settings.ApplyVSync(); // B333: the level's own V-sync must not replace the player's choice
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
            if (MatchManager.Instance == null) { _overBudgetSeconds = _underBudgetSeconds = 0f; return; }   // the menu says nothing about a match

            // The player (or the settings screen re-applying their preset) changed the level the governor had set.
            if (_forcedQualityLevel >= 0 && QualitySettings.GetQualityLevel() != _forcedQualityLevel)
            {
                _forcedQualityLevel = -1;
                if (CurrentTier > 2) CurrentTier = 2;
            }

            // The player touched RAY TRACING: it gets another try.
            if (LR2Settings.RayTracing != _dxrSetting)
            {
                _dxrSetting = LR2Settings.RayTracing;
                SuppressDxr(false);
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
            if (TestFps > 0) fpsLimit = TestFps;
            float targetMs = 1000f / fpsLimit;
            // The editor draws its own windows in the same frame and is slower than a build by a large and changing amount
            // (30.8 ms in the Unity 7 beta on 12-16 for a scene a build draws in about 10 ms). Judged by the build's budget it
            // switched ray tracing off, and the lights the user then looked at were not the game's lights. In the editor the
            // governor therefore steps in only below half the frame rate.
            if (Application.isEditor && TestFps <= 0) targetMs *= 2f;
            float ratio = SmoothedFrameMs / targetMs;

            bool dxr = LR2RayTracingController.DxrActive;
            if (CurrentTier < 3 || dxr)
            {
                float stepThreshold = dxr || CurrentTier == 0 ? 1.30f : CurrentTier == 1 ? 1.50f : 1.75f;
                // far over the budget with DXR on there is nothing to wait for: the light then changes during the countdown
                float requiredHold = dxr ? (ratio > 1.6f ? 1.5f : 4.0f) : CurrentTier == 0 ? 4.0f : CurrentTier == 1 ? 4.5f : 5.0f;
                if (ratio > stepThreshold)
                {
                    _overBudgetSeconds += dt;
                    _underBudgetSeconds = 0f;
                    if (_overBudgetSeconds >= requiredHold)
                    {
                        _overBudgetSeconds = 0f;
                        Debug.Log($"[LR2] governor: {SmoothedFrameMs:0.0} ms for a budget of {targetMs:0.0} ms, {(dxr ? "ray tracing goes off" : "step " + (CurrentTier + 1))}");
                        if (dxr) SuppressDxr(true);
                        else ApplyTier(CurrentTier + 1);
                    }
                    return;
                }
            }

            _overBudgetSeconds = 0f;
            if (CurrentTier > 0 && CurrentTier < 3 && ratio < 0.82f)
            {
                _underBudgetSeconds += dt;
                if (_underBudgetSeconds >= 8.0f)
                {
                    _underBudgetSeconds = 0f;
                    Debug.Log($"[LR2] governor: {SmoothedFrameMs:0.0} ms for a budget of {targetMs:0.0} ms, back to step {CurrentTier - 1}");
                    ApplyTier(CurrentTier - 1);
                }
            }
            else
            {
                _underBudgetSeconds = 0f;
            }
        }

        private void SuppressDxr(bool off)
        {
            if (_dxrSuppressedByGovernor == off) return;
            _dxrSuppressedByGovernor = off;
            LR2RayTracingController.RuntimeDxrSuppressed = off;
            // said, not done silently: the lights change when ray tracing goes (user 12-17 on the look without it)
            LR2.UI.HUDController.Notify(off ? "RAY TRACING OFF TO HOLD THE FRAME RATE" : "RAY TRACING BACK ON");
            if (LR2RayTracingController.Instance != null) LR2RayTracingController.ApplyAll();
        }

        private void ApplyTier(int tier)
        {
            tier = Mathf.Clamp(tier, 0, 3);
            if (tier == CurrentTier) return;
            CurrentTier = tier;

            // Review fix (12-14): the old ScalableBufferManager.ResizeBuffers call did nothing, because HDRP's software
            // dynamic resolution takes its scale from UpscalerBackend's scaler. With no upscaler possible there is no scaling.
            bool canScale = UpscalerBackend.ActiveKind != LR2UpscalerKind.Native || UpscalerBackend.IsModeSupported(LR2UpscalerKind.STP);
            float scale = !canScale || tier == 0 ? 1.0f : tier == 1 ? 0.85f : tier == 2 ? 0.75f : 0.67f;
            CurrentRenderScale = scale;
            bool scaleChanged = !Mathf.Approximately(UpscalerBackend.GovernorScale, scale);
            UpscalerBackend.GovernorScale = scale;
            if (scaleChanged) UpscalerBackend.NotifyGovernorScaleChanged();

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
                    LR2Settings.ApplyVSync(); // B333: Balanced and Performant carried V-sync on; a step down turned it on mid-match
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
