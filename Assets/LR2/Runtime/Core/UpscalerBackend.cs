using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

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
    /// HDRP 17.5 upscaler capability probe &amp; dynamic resolution controller (B48 / P3).
    /// Exposes built-in HDRP upscalers (Native 100%, STP, TAAU, FSR 1.0 EdgeAdaptiveScalingUpres)
    /// plus capability-gated DLSS and FSR 2 passes, wiring per-camera <see cref="HDAdditionalCameraData"/>
    /// and <see cref="DynamicResolutionHandler"/> scaling cleanly at runtime.
    /// </summary>
    public static class UpscalerBackend
    {
        public const float DefaultQualityScalePercent = 77f;
        private const float MinAdaptiveScalePercent = 68f;
        private const float MaxAdaptiveScalePercent = 85f;
        private const float TargetGpuBudgetMs = 13.5f;

        private static bool _scalerRegistered;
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
            _scalerRegistered = false;
            _requestedPercent = 100f;
            _adaptivePercent = DefaultQualityScalePercent;
            _nextAdaptiveUpdate = 0f;
            GovernorScale = 1f;
            GovernorScaleChanged = null;
        }

        public static bool SupportsHardwareDrs =>
            SystemInfo.supportsDynamicResolution
            && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11
            && SystemInfo.graphicsDeviceType != GraphicsDeviceType.OpenGLES3
            && SystemInfo.graphicsDeviceType != GraphicsDeviceType.OpenGLCore
            && SystemInfo.graphicsDeviceType != GraphicsDeviceType.WebGPU;

        public static bool IsDlssAvailable => HDDynamicResolutionPlatformCapabilities.DLSSDetected;
        public static bool IsFsr2Available => HDDynamicResolutionPlatformCapabilities.FSR2Detected;

        public static bool AssetSupportsDrs
        {
            get
            {
                if (!(GraphicsSettings.currentRenderPipeline is HDRenderPipelineAsset hdrp)) return false;
                var drs = hdrp.currentPlatformRenderPipelineSettings.dynamicResolutionSettings;
                return drs.enabled && ((drs.dynResType == DynamicResolutionType.Hardware && SupportsHardwareDrs) || drs.forceResolution);
            }
        }

        public static bool AssetSupportsStp => AssetSupportsDrs;
        public static bool SupportsStp => AssetSupportsDrs;

        public static bool IsModeSupported(LR2UpscalerKind kind)
        {
            switch (kind)
            {
                case LR2UpscalerKind.Native: return true;
                case LR2UpscalerKind.STP:
                case LR2UpscalerKind.TAAU:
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
                    // 12-19 (user: "the game looks softer"): only Auto gives way to the governor. A step the player picked stays,
                    // as the summary of FixedScale says; before, Balanced at 3440x1440 quietly became Performance (1720x720)
                    // after one long stretch of frames, and stayed there.
                    if (q < (int)LR2UpscaleQuality.Performance && GovernorScale < 0.9f)
                        q = Mathf.Min((int)LR2UpscaleQuality.Performance, q + (GovernorScale < 0.8f ? 2 : 1));
                }
                return (LR2UpscaleQuality)q;
            }
        }

        public static float ScalePercentFor(LR2UpscaleQuality q) =>
            q == LR2UpscaleQuality.Ultra ? 33.4f : q == LR2UpscaleQuality.Performance ? 50f : q == LR2UpscaleQuality.Balanced ? 58f : 66.7f;

        /// <summary>NVIDIA's own numbers for the modes (UnityEngine.NVIDIA.DLSSQuality): 0 performance, 1 balanced, 2 quality, 3 ultra performance.</summary>
        private static uint DlssMode(LR2UpscaleQuality q) =>
            q == LR2UpscaleQuality.Ultra ? 3u : q == LR2UpscaleQuality.Performance ? 0u : q == LR2UpscaleQuality.Balanced ? 1u : 2u;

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

        public static float CurrentScalePercent =>
            ActiveKind != LR2UpscalerKind.Native && ScalableBufferManager.widthScaleFactor > 0.05f
                ? Mathf.Clamp(ScalableBufferManager.widthScaleFactor * 100f, 25f, 100f)
                : RequestedScalePercent;

        public static string ActiveUpscalerLabel()
        {
            var req = RequestedKind;
            var active = ActiveKind;
            if (active != LR2UpscalerKind.Native)
            {
                if (req == LR2UpscalerKind.Native && active == LR2UpscalerKind.STP)
                    return $"HDRP STP (GOV {CurrentScalePercent:0}%)";
                string tag = active switch
                {
                    LR2UpscalerKind.STP => "HDRP STP",
                    LR2UpscalerKind.TAAU => "HDRP TAAU",
                    LR2UpscalerKind.FSR1 => "HDRP FSR 1.0",
                    LR2UpscalerKind.DLSS => "NVIDIA DLSS",
                    LR2UpscalerKind.FSR2 => "AMD FSR 2",
                    _ => "HDRP"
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
                return $"{dxrState} · FSR 2 UNAVAILABLE (NO AMD PLUGIN) · RENDERING NATIVE 100%";
            string builtin = AssetSupportsDrs ? "STP/TAAU/FSR1 READY" : "DRS INACTIVE";
            string dlss = IsDlssAvailable ? "DLSS READY" : "DLSS NO PLUGIN";
            string fsr2 = IsFsr2Available ? "FSR2 READY" : "FSR2 NO PLUGIN";
            return $"{dxrState} · {builtin} · {dlss} · {fsr2}";
        }

        public static void EnsureScalerRegistered()
        {
            if (_scalerRegistered) return;
            _scalerRegistered = true;
            DynamicResolutionHandler.SetDynamicResScaler(ResolveDynamicResolutionPercentage, DynamicResScalePolicyType.ReturnsPercentage);
        }

        /// <summary>
        /// HDRP takes the first upscaler of the asset's list that the camera allows (HDRenderPipeline.cs, SetupPartnerUpscalers). STP has no
        /// switch on the camera, so it has to be off the list while TAAU, FSR 1 or native runs.
        /// The list belongs to the asset: what is written here in the editor's play mode would be saved to disk (B258: that had emptied
        /// it), so leaving play mode puts the full list back.
        /// </summary>
        private static void SyncPipelineAdvancedPriority(LR2UpscalerKind active)
        {
            if (!(GraphicsSettings.currentRenderPipeline is HDRenderPipelineAsset hdrp)) return;
            SetUpscalerList(hdrp, active == LR2UpscalerKind.DLSS || active == LR2UpscalerKind.FSR2 || active == LR2UpscalerKind.STP);
#if UNITY_EDITOR
            if (!s_editorHooked)
            {
                s_editorHooked = true;
                UnityEditor.EditorApplication.playModeStateChanged += s =>
                {
                    if (s != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
                    for (int i = 0; i < QualitySettings.count; i++)
                        if (QualitySettings.GetRenderPipelineAssetAt(i) is HDRenderPipelineAsset a) SetUpscalerList(a, true);
                };
            }
#endif
        }

#if UNITY_EDITOR
        private static bool s_editorHooked;
#endif

        private static void SetUpscalerList(HDRenderPipelineAsset asset, bool withStp)
        {
            var list = asset.currentPlatformRenderPipelineSettings.dynamicResolutionSettings.advancedUpscalerNames;
            if (list == null) return;
            bool same = list.Count == (withStp ? 3 : 2) && list[0] == nameof(AdvancedUpscalers.DLSS) && list[1] == nameof(AdvancedUpscalers.FSR2)
                        && (!withStp || list[2] == nameof(AdvancedUpscalers.STP));
            if (same) return;
            list.Clear();
            list.Add(nameof(AdvancedUpscalers.DLSS));
            list.Add(nameof(AdvancedUpscalers.FSR2));
            if (withStp) list.Add(nameof(AdvancedUpscalers.STP));
        }

        private static HDRenderPipelineAsset s_presetAsset;

        /// <summary>-lr2DlssPreset: NVIDIA's model for this run. The presets live in the pipeline asset (per project, not per camera),
        /// so the asset in memory is changed once (never saved); that rebuilds the pipeline once.</summary>
        private static void ApplyDlssPreset()
        {
            int p = LR2GraphicsCli.DlssPreset;
            if (p < 0) return;
            var asset = GraphicsSettings.currentRenderPipeline as HDRenderPipelineAsset;
            if (asset == null || ReferenceEquals(asset, s_presetAsset)) return;
            s_presetAsset = asset;
            var s = asset.currentPlatformRenderPipelineSettings;
            var d = s.dynamicResolutionSettings;
            if (d.DLSSRenderPresetForPerformance == (uint)p && d.DLSSRenderPresetForBalanced == (uint)p && d.DLSSRenderPresetForQuality == (uint)p) return;
            d.DLSSRenderPresetForQuality = d.DLSSRenderPresetForBalanced = d.DLSSRenderPresetForPerformance = (uint)p;
            s.dynamicResolutionSettings = d;
            asset.currentPlatformRenderPipelineSettings = s;
            Debug.Log($"[LR2] DLSS render preset {p} for this run ({asset.name})");
        }

        public static void ApplyToCamera(Camera cam, int antiAliasingMode, int upscalerMode,
            float taaSharpen = 0.3f, float taaHistorySharpening = 0.15f, float taaAntiFlicker = 0.7f, float taaBaseBlend = 0.9f)
        {
            if (cam == null) return;
            EnsureScalerRegistered();

            var hd = cam.GetComponent<HDAdditionalCameraData>();
            if (hd == null) return;

            // PiP scope cameras render to a target texture and must always stay at 100% native resolution.
            if (cam.targetTexture != null)
            {
                hd.allowDynamicResolution = false;
                hd.allowDeepLearningSuperSampling = false;
                hd.allowFidelityFX2SuperResolution = false;
                return;
            }

            var req = ResolveAuto((LR2UpscalerKind)Mathf.Clamp(upscalerMode, 0, (int)LR2UpscalerKind.Auto));
            LR2UpscalerKind active;
            if (req != LR2UpscalerKind.Native)
                active = IsModeSupported(req) ? req : LR2UpscalerKind.Native;
            else if (IsGovernorScaling && IsModeSupported(LR2UpscalerKind.STP))
                active = LR2UpscalerKind.STP;
            else
                active = LR2UpscalerKind.Native;
            bool scaling = active != LR2UpscalerKind.Native;

            SyncPipelineAdvancedPriority(active);
            hd.allowDynamicResolution = scaling;
            hd.allowDeepLearningSuperSampling = active == LR2UpscalerKind.DLSS;
            hd.allowFidelityFX2SuperResolution = active == LR2UpscalerKind.FSR2;
            if (active == LR2UpscalerKind.DLSS)
            {
                // the mode per camera, so the pipeline asset stays as it is; NVIDIA's library then says how large the picture is
                hd.deepLearningSuperSamplingUseCustomQualitySettings = true;
                hd.deepLearningSuperSamplingQuality = DlssMode(EffectiveQuality);
                hd.deepLearningSuperSamplingUseCustomAttributes = true;
                hd.deepLearningSuperSamplingUseOptimalSettings = true;
                ApplyDlssPreset();
                LR2DlssKeeper.Hook();
            }
            if (active == LR2UpscalerKind.FSR1)
            {
                hd.fsrOverrideSharpness = true;
                hd.fsrSharpness = 0.85f;
                DynamicResolutionHandler.SetUpscaleFilter(cam, DynamicResUpscaleFilter.EdgeAdaptiveScalingUpres);
            }
            else if (active == LR2UpscalerKind.TAAU || active == LR2UpscalerKind.STP)
            {
                DynamicResolutionHandler.SetUpscaleFilter(cam, DynamicResUpscaleFilter.TAAU);
            }
            else
            {
                DynamicResolutionHandler.SetUpscaleFilter(cam, DynamicResUpscaleFilter.CatmullRom);
            }

            _requestedPercent = !scaling ? 100f
                : req == LR2UpscalerKind.Native ? Mathf.Clamp(GovernorScale * 100f, 50f, 100f)
                : active == LR2UpscalerKind.DLSS || FixedScale ? ScalePercentFor(EffectiveQuality) : _adaptivePercent;

            // HDRP 17.5 requires TemporalAntialiasing on HDCamera for STP / TAAU upscaling passes.
            if (active == LR2UpscalerKind.STP || active == LR2UpscalerKind.TAAU)
            {
                hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
                hd.TAAQuality = HDAdditionalCameraData.TAAQualityLevel.High;
                hd.taaSharpenMode = HDAdditionalCameraData.TAASharpenMode.ContrastAdaptiveSharpening;
                hd.taaSharpenStrength = taaSharpen;
                hd.taaHistorySharpening = taaHistorySharpening;
                hd.taaAntiFlicker = taaAntiFlicker;
                hd.taaBaseBlendFactor = taaBaseBlend;
                return;
            }

            switch (Mathf.Clamp(antiAliasingMode, 0, 3))
            {
                case 0:
                    hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
                    break;
                case 1:
                    hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.FastApproximateAntialiasing;
                    break;
                case 2:
                    hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                    hd.SMAAQuality = HDAdditionalCameraData.SMAAQualityLevel.High;
                    break;
                default:
                    hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
                    hd.TAAQuality = HDAdditionalCameraData.TAAQualityLevel.High;
                    hd.taaSharpenStrength = taaSharpen;
                    hd.taaHistorySharpening = taaHistorySharpening;
                    hd.taaAntiFlicker = taaAntiFlicker;
                    hd.taaBaseBlendFactor = taaBaseBlend;
                    break;
            }
        }

        private static float ResolveDynamicResolutionPercentage()
        {
            var active = ActiveKind;
            if (active == LR2UpscalerKind.Native)
            {
                _requestedPercent = 100f;
                return 100f;
            }

            if (RequestedKind == LR2UpscalerKind.Native)
            {
                _requestedPercent = Mathf.Clamp(GovernorScale * 100f, 50f, 100f);
                return _requestedPercent;
            }

            // DLSS starts here with the size of its mode; from its second frame on HDRP asks NVIDIA's library instead
            if (active == LR2UpscalerKind.DLSS || FixedScale)
            {
                _requestedPercent = ScalePercentFor(EffectiveQuality);
                return _requestedPercent;
            }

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
            return _requestedPercent;
        }
    }
}
