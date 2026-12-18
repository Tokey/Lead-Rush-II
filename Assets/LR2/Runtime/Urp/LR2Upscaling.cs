using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>
    /// The upscaler for the cameras that may be drawn smaller (<see cref="LR2CameraData.allowDynamicResolution"/>). URP knows one upscaler for
    /// the whole pipeline, so it is set anew in front of every camera: the lens of a scope, the probes and the previews are never enlarged.
    /// </summary>
    public static class LR2Upscaling
    {
        public const string None = "unity.auto", Stp = "unity.stp", Fsr1 = "amd.fsr1", Dlss = "nvidia.dlss4", Fsr2 = "amd.fsr2", Fsr3 = "amd.fsr3";

        /// <summary>Which one runs (one of the names above).</summary>
        public static string Method { get; set; } = None;

        /// <summary>Share of the full width and height that is drawn. DLSS decides this itself, from its quality mode.</summary>
        public static float Scale { get; set; } = 1f;

        /// <summary>Called once in front of every camera that may be enlarged, to renew the two above.</summary>
        public static Action BeforeView;

        public static bool Possible => UniversalRenderPipeline.asset != null;

        private static readonly Dictionary<string, bool> s_available = new Dictionary<string, bool>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Method = None; Scale = 1f; BeforeView = null; s_available.Clear(); }

        public static bool Available(string method)
        {
            if (s_available.TryGetValue(method, out bool known)) return known;
            if (!LR2UrpAccess.HasUpscalers) return false;      // the pipeline has not started yet: ask again later
            return s_available[method] = LR2UrpAccess.HasUpscaler(method);
        }

        /// <param name="quality">1 quality, 2 balanced, 3 performance, 4 ultra performance.</param>
        public static void SetQuality(int quality)
        {
#if ENABLE_NVIDIA && ENABLE_NVIDIA_MODULE
            if (LR2UrpAccess.UpscalerOptions(Dlss) is DLSSOptions o)
            {
                o.resolutionMode = UnityEngine.Rendering.UpscalerResolutionMode.QualityMode;
                o.dlssQualityMode = quality >= 4 ? UnityEngine.NVIDIA.DLSSQuality.UltraPerformance : quality == 3 ? UnityEngine.NVIDIA.DLSSQuality.MaximumPerformance
                    : quality == 2 ? UnityEngine.NVIDIA.DLSSQuality.Balanced : UnityEngine.NVIDIA.DLSSQuality.MaximumQuality;
            }
#endif
            foreach (string amd in new[] { Fsr2, Fsr3 })
            {
                var o2 = LR2UrpAccess.UpscalerOptions(amd);
                if (o2 != null) o2.resolutionMode = UnityEngine.Rendering.UpscalerResolutionMode.CustomScaling;
            }
        }

        /// <summary>In front of every camera, before URP looks at it.</summary>
        internal static void Select(Camera camera, UniversalRenderPipelineAsset asset)
        {
            bool may = camera.cameraType == CameraType.Game && camera.TryGetComponent<LR2CameraData>(out var d) && d.allowDynamicResolution;
            if (may) BeforeView?.Invoke();
            string method = may ? Method : None;
            LR2UrpAccess.UseUpscaler(method);
            float scale = !may || method == None || method == Dlss ? 1f : Mathf.Clamp(Scale, 0.25f, 1f);
            if (Mathf.Abs(asset.renderScale - scale) > 0.0005f) asset.renderScale = scale;
        }
    }
}
