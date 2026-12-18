using System;
using LR2.Rendering;
using UnityEngine;

namespace LR2.Core
{
    public enum LR2UpscalerKind
    {
        Native = 0,
        STP = 1,
        TAAU = 2,
        FSR1 = 3,
        DLSS = 4,
        FSR2 = 5,
        /// <summary>B258: DLSS where the card has it, else STP.</summary>
        Auto = 6
    }

    /// <summary>B258: share of the screen's width and height that is rendered before the upscaler runs.</summary>
    public enum LR2UpscaleQuality { Auto = 0, Quality = 1, Balanced = 2, Performance = 3, Ultra = 4 }

    /// <summary>
    /// Which upscaler runs and how large the picture is that it gets (B48, B258, B279). Built into Unity: STP and FSR 1. With a plugin of the
    /// card's maker: DLSS and FSR (3, else 2). URP has no TAAU of its own, so that old choice runs STP.
    /// The choice goes to <see cref="LR2Upscaling"/>, which hands it to URP for the cameras that may be enlarged.
    /// </summary>
    public static class UpscalerBackend
    {
        public const float DefaultQualityScalePercent = 77f;
        private const float MinAdaptiveScalePercent = 68f;
        private const float MaxAdaptiveScalePercent = 85f;
        private const float TargetGpuBudgetMs = 13.5f;

        private static float _requestedPercent = 100f;
        private static float _adaptivePercent = DefaultQualityScalePercent;
        private static readonly FrameTiming[] TimingScratch = new FrameTiming[1];
        private static float _nextAdaptiveUpdate;

        /// <summary>B226/B236: extra scale from LR2PerformanceGovernor (1 = none). When UpscalerMode is Native and GPU budget pressure engages the governor, STP scales down cleanly.</summary>
        public static float GovernorScale { get; set; } = 1f;
        public static event Action GovernorScaleChanged;
        internal static void NotifyGovernorScaleChanged() => GovernorScaleChanged?.Invoke();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _requestedPercent = 100f;
            _adaptivePercent = DefaultQualityScalePercent;
            _nextAdaptiveUpdate = 0f;
            GovernorScale = 1f;
            GovernorScaleChanged = null;
            LR2Upscaling.BeforeView = Tick;
        }

        public static bool IsDlssAvailable => LR2Upscaling.Available(LR2Upscaling.Dlss);
        public static bool IsFsr2Available => LR2Upscaling.Available(LR2Upscaling.Fsr3) || LR2Upscaling.Available(LR2Upscaling.Fsr2);

        /// <summary>Can this pipeline draw a smaller picture and enlarge it at all?</summary>
        public static bool AssetSupportsDrs => LR2Upscaling.Possible;
        public static bool AssetSupportsStp => AssetSupportsDrs && LR2Upscaling.Available(LR2Upscaling.Stp);
        public static bool SupportsStp => AssetSupportsStp;

        public static bool IsModeSupported(LR2UpscalerKind kind)
        {
            switch (kind)
            {
                case LR2UpscalerKind.Native: return true;
                case LR2UpscalerKind.STP:
                case LR2UpscalerKind.TAAU:
                    return AssetSupportsStp;
                case LR2UpscalerKind.FSR1:
                    return AssetSupportsDrs;
                case LR2UpscalerKind.DLSS:
                    return AssetSupportsDrs && IsDlssAvailable;
                case LR2UpscalerKind.FSR2:
                    return AssetSupportsDrs && IsFsr2Available;
                default:
                    return false;
            }
        }

        /// <summary>
        /// The wanted upscaler: the command-line pin, else native for a pinned bench (its pictures and times must not depend on what
        /// the player saved), else the setting. Auto is turned into DLSS or STP here, so it never leaves this property.
        /// </summary>
        public static LR2UpscalerKind RequestedKind
        {
            get
            {
                int pin = LR2GraphicsCli.Upscaler;
                if (pin < 0 && PinnedNative) return LR2UpscalerKind.Native;
                return ResolveAuto((LR2UpscalerKind)(pin >= 0 ? pin : LR2Settings.UpscalerMode));
            }
        }

        private static bool PinnedNative =>
            LR2GraphicsCli.LegacyLighting || LR2GraphicsCli.LightShots || (LR2RunFlags.IsAutomatedRun && LR2GraphicsCli.QualityIndex >= 0);

        private static LR2UpscalerKind ResolveAuto(LR2UpscalerKind kind)
        {
            if (kind != LR2UpscalerKind.Auto) return (LR2UpscalerKind)Mathf.Clamp((int)kind, 0, (int)LR2UpscalerKind.FSR2);
            return IsModeSupported(LR2UpscalerKind.DLSS) ? LR2UpscalerKind.DLSS
                 : IsModeSupported(LR2UpscalerKind.STP) ? LR2UpscalerKind.STP : LR2UpscalerKind.Native;
        }

        /// <summary>
        /// The quality in effect. Auto looks at what has to be drawn: ray tracing costs per rendered pixel, and a 3440x1440 screen
        /// has 2.4 times the pixels of 1080p. The governor's steps lower it by one or two, but never below Performance.
        /// </summary>
        public static LR2UpscaleQuality EffectiveQuality
        {
            get
            {
                int q = LR2GraphicsCli.UpscalerQuality >= 0 ? LR2GraphicsCli.UpscalerQuality : LR2Settings.UpscalerQuality;
                if (q == (int)LR2UpscaleQuality.Auto)
                {
                    float mp = Screen.width * (float)Screen.height / 1e6f;
                    bool rt = LR2RayTracingController.DxrActive;
                    q = mp > 6f ? (int)LR2UpscaleQuality.Performance
                      : mp > 4.5f ? (int)(rt ? LR2UpscaleQuality.Performance : LR2UpscaleQuality.Quality)
                      : mp > 2.5f ? (int)(rt ? LR2UpscaleQuality.Balanced : LR2UpscaleQuality.Quality)
                      : (int)LR2UpscaleQuality.Quality;
                }
                if (q < (int)LR2UpscaleQuality.Performance && GovernorScale < 0.9f)
                    q = Mathf.Min((int)LR2UpscaleQuality.Performance, q + (GovernorScale < 0.8f ? 2 : 1));
                return (LR2UpscaleQuality)q;
            }
        }

        public static float ScalePercentFor(LR2UpscaleQuality q) =>
            q == LR2UpscaleQuality.Ultra ? 33.4f : q == LR2UpscaleQuality.Performance ? 50f : q == LR2UpscaleQuality.Balanced ? 58f : 66.7f;

        /// <summary>A scale that does not move: the player picked a step, or a study is running (a picture that changes confounds it).</summary>
        private static bool FixedScale =>
            LR2GraphicsCli.UpscalerQuality > 0 || LR2Settings.UpscalerQuality > 0 || LR2PerformanceGovernor.StudySessionActive;

        public static bool IsGovernorScaling =>
            GovernorScale < 0.999f
            && (!LR2RunFlags.IsAutomatedRun || LR2PerformanceGovernor.Forced)
            && LR2GraphicsCli.QualityIndex < 0
            && !LR2GraphicsCli.LegacyLighting
            && !LR2GraphicsCli.LightShots;

        public static LR2UpscalerKind ActiveKind
        {
            get
            {
                var req = RequestedKind;
                if (req != LR2UpscalerKind.Native)
                    return IsModeSupported(req) ? req : LR2UpscalerKind.Native;
                if (IsGovernorScaling && IsModeSupported(LR2UpscalerKind.STP))
                    return LR2UpscalerKind.STP;
                return LR2UpscalerKind.Native;
            }
        }

        public static float RequestedScalePercent =>
            ActiveKind != LR2UpscalerKind.Native ? _requestedPercent : 100f;

        public static float CurrentScalePercent => RequestedScalePercent;

        public static string ActiveUpscalerLabel()
        {
            var req = RequestedKind;
            var active = ActiveKind;
            if (active != LR2UpscalerKind.Native)
            {
                if (req == LR2UpscalerKind.Native && active == LR2UpscalerKind.STP)
                    return $"STP (GOV {CurrentScalePercent:0}%)";
                string tag = active switch
                {
                    LR2UpscalerKind.STP => "STP",
                    LR2UpscalerKind.TAAU => "STP",
                    LR2UpscalerKind.FSR1 => "FSR 1.0",
                    LR2UpscalerKind.DLSS => "NVIDIA DLSS",
                    LR2UpscalerKind.FSR2 => LR2Upscaling.Available(LR2Upscaling.Fsr3) ? "AMD FSR 3" : "AMD FSR 2",
                    _ => "?"
                };
                return $"{tag} ({CurrentScalePercent:0}%->100%)";
            }
            if (req != LR2UpscalerKind.Native)
                return $"NATIVE ({req.ToString().ToUpperInvariant()} UNAVAILABLE)";
            return "NATIVE (100%)";
        }

        public static string GetCapabilitiesNote()
        {
            string dxrState = GraphicsPresetContract.SupportsRayTracing
                ? (LR2RayTracingController.CanUseRayTracing() && LR2Settings.RayTracing ? "DXR ON" : "DXR READY")
                : "DXR N/A";
            var req = RequestedKind;
            if (req == LR2UpscalerKind.DLSS && !IsDlssAvailable)
                return $"{dxrState} · DLSS UNAVAILABLE (NO NGX/RTX PLUGIN) · RENDERING NATIVE 100%";
            if (req == LR2UpscalerKind.FSR2 && !IsFsr2Available)
                return $"{dxrState} · FSR UNAVAILABLE (NO AMD PLUGIN) · RENDERING NATIVE 100%";
            string builtin = AssetSupportsDrs ? "STP/FSR1 READY" : "UPSCALING INACTIVE";
            string dlss = IsDlssAvailable ? "DLSS READY" : "DLSS NO PLUGIN";
            string fsr = IsFsr2Available ? "FSR READY" : "FSR NO PLUGIN";
            return $"{dxrState} · {builtin} · {dlss} · {fsr}";
        }

        public static void ApplyToCamera(Camera cam, int antiAliasingMode, int upscalerMode,
            float taaSharpen = 0.3f, float taaHistorySharpening = 0.15f, float taaAntiFlicker = 0.7f, float taaBaseBlend = 0.9f)
        {
            if (cam == null) return;
            var data = cam.GetComponent<LR2CameraData>();
            if (data == null) return;

            // PiP scope cameras render to a target texture and must always stay at 100% native resolution.
            if (cam.targetTexture != null) { data.allowDynamicResolution = false; return; }

            var req = ResolveAuto((LR2UpscalerKind)Mathf.Clamp(upscalerMode, 0, (int)LR2UpscalerKind.Auto));
            LR2UpscalerKind active;
            if (req != LR2UpscalerKind.Native)
                active = IsModeSupported(req) ? req : LR2UpscalerKind.Native;
            else if (IsGovernorScaling && IsModeSupported(LR2UpscalerKind.STP))
                active = LR2UpscalerKind.STP;
            else
                active = LR2UpscalerKind.Native;
            bool scaling = active != LR2UpscalerKind.Native;

            data.allowDynamicResolution = scaling;
            LR2Upscaling.Method = active switch
            {
                LR2UpscalerKind.DLSS => LR2Upscaling.Dlss,
                LR2UpscalerKind.FSR2 => LR2Upscaling.Available(LR2Upscaling.Fsr3) ? LR2Upscaling.Fsr3 : LR2Upscaling.Fsr2,
                LR2UpscalerKind.FSR1 => LR2Upscaling.Fsr1,
                LR2UpscalerKind.STP => LR2Upscaling.Stp,
                LR2UpscalerKind.TAAU => LR2Upscaling.Stp,
                _ => LR2Upscaling.None
            };
            LR2Upscaling.SetQuality((int)EffectiveQuality);

            _requestedPercent = !scaling ? 100f
                : req == LR2UpscalerKind.Native ? Mathf.Clamp(GovernorScale * 100f, 50f, 100f)
                : active == LR2UpscalerKind.DLSS || FixedScale ? ScalePercentFor(EffectiveQuality) : _adaptivePercent;
            LR2Upscaling.Scale = _requestedPercent * 0.01f;

            // a temporal upscaler does the smoothing itself; URP switches it on for the camera in that case
            if (active == LR2UpscalerKind.STP || active == LR2UpscalerKind.TAAU || active == LR2UpscalerKind.DLSS || active == LR2UpscalerKind.FSR2)
            {
                data.antialiasing = LR2CameraData.AntialiasingMode.TemporalAntialiasing;
                data.TAAQuality = LR2CameraData.TAAQualityLevel.High;
                data.taaSharpenStrength = active == LR2UpscalerKind.STP || active == LR2UpscalerKind.TAAU ? taaSharpen : 0f;
                data.taaBaseBlendFactor = taaBaseBlend;
                return;
            }

            switch (Mathf.Clamp(antiAliasingMode, 0, 3))
            {
                case 0:
                    data.antialiasing = LR2CameraData.AntialiasingMode.None;
                    break;
                case 1:
                    data.antialiasing = LR2CameraData.AntialiasingMode.FastApproximateAntialiasing;
                    break;
                case 2:
                    data.antialiasing = LR2CameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                    data.SMAAQuality = LR2CameraData.SMAAQualityLevel.High;
                    break;
                default:
                    data.antialiasing = LR2CameraData.AntialiasingMode.TemporalAntialiasing;
                    data.TAAQuality = LR2CameraData.TAAQualityLevel.High;
                    data.taaSharpenStrength = taaSharpen;
                    data.taaBaseBlendFactor = taaBaseBlend;
                    break;
            }
        }

        /// <summary>Once per picture of a camera that may be enlarged: the size for the next one.</summary>
        private static void Tick()
        {
            var active = ActiveKind;
            if (active == LR2UpscalerKind.Native) _requestedPercent = 100f;
            else if (RequestedKind == LR2UpscalerKind.Native) _requestedPercent = Mathf.Clamp(GovernorScale * 100f, 50f, 100f);
            // NVIDIA's library says itself how large the picture of a mode is
            else if (active == LR2UpscalerKind.DLSS || FixedScale) _requestedPercent = ScalePercentFor(EffectiveQuality);
            else
            {
                float now = Time.unscaledTime;
                if (now >= _nextAdaptiveUpdate && FrameTimingManager.IsFeatureEnabled())
                {
                    _nextAdaptiveUpdate = now + 0.5f;
                    FrameTimingManager.CaptureFrameTimings();
                    uint count = FrameTimingManager.GetLatestTimings(1, TimingScratch);
                    if (count > 0 && TimingScratch[0].gpuFrameTime > 0.1)
                    {
                        double gpuMs = TimingScratch[0].gpuFrameTime;
                        if (gpuMs > TargetGpuBudgetMs)
                            _adaptivePercent = Mathf.Max(MinAdaptiveScalePercent, _adaptivePercent - 2f);
                        else if (gpuMs < TargetGpuBudgetMs * 0.72f)
                            _adaptivePercent = Mathf.Min(MaxAdaptiveScalePercent, _adaptivePercent + 1f);
                    }
                }
                _requestedPercent = Mathf.Clamp(_adaptivePercent * Mathf.Clamp(GovernorScale, 0.5f, 1f), 50f, 100f);
            }
            LR2Upscaling.Scale = _requestedPercent * 0.01f;
        }
    }
}
