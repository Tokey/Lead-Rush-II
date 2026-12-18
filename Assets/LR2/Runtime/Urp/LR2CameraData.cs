using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Serialization;

namespace LR2.Rendering
{
    /// <summary>Parts of the picture that can be left out for one camera (the camera behind the lens of a scope, the probes).</summary>
    [Flags]
    public enum CameraFeature
    {
        None = 0,
        AmbientOcclusion = 1 << 0,
        Reflections = 1 << 1,
        BouncedLight = 1 << 2,
        ContactShadows = 1 << 3,
        VolumetricFog = 1 << 4,
        MotionBlur = 1 << 5,
        DepthOfField = 1 << 6,
        Bloom = 1 << 7,
        LensFlare = 1 << 8,
        LensDistortion = 1 << 9,
        ChromaticAberration = 1 << 10,
        Vignette = 1 << 11,
        FilmGrain = 1 << 12,
        HeatDistortion = 1 << 13,
        Clouds = 1 << 14,
        /// <summary>Passes of the presenter and the sharp sight marks.</summary>
        OwnPasses = 1 << 15,
        Streaks = 1 << 16,
    }

    /// <summary>
    /// What the game wants from a camera beyond Unity's own settings. Kept in our own component, so that the rest of the game does not depend
    /// on the render pipeline; the values are handed on to URP's camera component.
    /// </summary>
    [DisallowMultipleComponent, ExecuteAlways, RequireComponent(typeof(Camera)), AddComponentMenu("LR2/Camera Data")]
    public sealed class LR2CameraData : MonoBehaviour
    {
        public enum ClearColorMode { Sky = 0, Color = 1, None = 2 }
        public enum AntialiasingMode { None = 0, FastApproximateAntialiasing = 1, TemporalAntialiasing = 2, SubpixelMorphologicalAntiAliasing = 3 }
        public enum SMAAQualityLevel { Low = 0, Medium = 1, High = 2 }
        public enum TAAQualityLevel { Low = 0, Medium = 1, High = 2 }

        [SerializeField, FormerlySerializedAs("clearColorMode")] private ClearColorMode m_Clear = ClearColorMode.Sky;
        [SerializeField, FormerlySerializedAs("backgroundColorHDR"), ColorUsage(true, true)] private Color m_Background = new Color(0.025f, 0.07f, 0.19f, 0f);
        [SerializeField, FormerlySerializedAs("volumeLayerMask")] private LayerMask m_VolumeLayers = 1;
        [SerializeField, FormerlySerializedAs("volumeAnchorOverride")] private Transform m_VolumeAnchor;
        [SerializeField, FormerlySerializedAs("antialiasing")] private AntialiasingMode m_Antialiasing = AntialiasingMode.None;
        [SerializeField, FormerlySerializedAs("SMAAQuality")] private SMAAQualityLevel m_SmaaQuality = SMAAQualityLevel.High;
        [SerializeField, FormerlySerializedAs("TAAQuality")] private TAAQualityLevel m_TaaQuality = TAAQualityLevel.Medium;
        [SerializeField, FormerlySerializedAs("taaSharpenStrength")] private float m_TaaSharpen = 0.5f;
        [SerializeField, FormerlySerializedAs("taaBaseBlendFactor")] private float m_TaaBlend = 0.875f;
        [SerializeField, FormerlySerializedAs("stopNaNs")] private bool m_StopNaNs;
        [SerializeField, FormerlySerializedAs("dithering")] private bool m_Dithering;
        [SerializeField, FormerlySerializedAs("allowDynamicResolution")] private bool m_AllowUpscaling;
        [SerializeField] private CameraFeature m_Off;

        private Camera _camera;
        private UniversalAdditionalCameraData _urp;
        private bool _pushing;

        public ClearColorMode clearColorMode { get => m_Clear; set { m_Clear = value; Push(); } }
        public Color backgroundColorHDR { get => m_Background; set { m_Background = value; Push(); } }
        public LayerMask volumeLayerMask { get => m_VolumeLayers; set { m_VolumeLayers = value; Push(); } }
        public Transform volumeAnchorOverride { get => m_VolumeAnchor; set { m_VolumeAnchor = value; Push(); } }
        public AntialiasingMode antialiasing { get => m_Antialiasing; set { if (m_Antialiasing == value) return; m_Antialiasing = value; Push(); } }
        public SMAAQualityLevel SMAAQuality { get => m_SmaaQuality; set { if (m_SmaaQuality == value) return; m_SmaaQuality = value; Push(); } }
        public TAAQualityLevel TAAQuality { get => m_TaaQuality; set { if (m_TaaQuality == value) return; m_TaaQuality = value; Push(); } }
        public float taaSharpenStrength { get => m_TaaSharpen; set { if (m_TaaSharpen == value) return; m_TaaSharpen = value; Push(); } }
        public float taaBaseBlendFactor { get => m_TaaBlend; set { if (m_TaaBlend == value) return; m_TaaBlend = value; Push(); } }
        public bool stopNaNs { get => m_StopNaNs; set { m_StopNaNs = value; Push(); } }
        public bool dithering { get => m_Dithering; set { m_Dithering = value; Push(); } }

        /// <summary>This camera may be drawn smaller and enlarged (DLSS, FSR, STP), see <see cref="LR2Upscaling"/>.</summary>
        public bool allowDynamicResolution { get => m_AllowUpscaling; set => m_AllowUpscaling = value; }

        /// <summary>Parts of the picture this camera leaves out.</summary>
        public CameraFeature Off { get => m_Off; set => m_Off = value; }

        /// <summary>Camera whose brightness this one takes over instead of measuring its own picture (the lens of a scope follows the eye).</summary>
        public Camera ExposureFrom { get; set; }

        /// <summary>
        /// The picture stays light: no tone curve, no colours, no bloom. For the camera behind a lens, whose picture is part of the scene another
        /// camera draws; that one gives it all of this once.
        /// </summary>
        public bool RawLight { get; set; }

        /// <summary>
        /// The eye of <see cref="ExposureFrom"/> adapts to what this camera sees: someone who looks through a scope has the bright round picture in
        /// the eye, not the black tube around it.
        /// </summary>
        public bool Leads { get; set; }

        /// <summary>Until this picture another camera looks for the eye of this one.</summary>
        internal int LedUntil { get; set; } = -1;

        /// <summary>Set when the next picture has nothing to do with the last one (cut, teleport, camera woken up).</summary>
        internal bool Cut { get; set; }

        /// <summary>Drops everything this camera remembers from earlier pictures: smoothing, brightness, movement.</summary>
        public static void CutHistory(Camera camera)
        {
            if (camera == null) return;
            if (camera.TryGetComponent<UniversalAdditionalCameraData>(out var u)) u.resetHistory = true;
            if (camera.TryGetComponent<LR2CameraData>(out var d)) d.Cut = true;
        }

        private void OnEnable() { Cut = true; Push(); }
        private void OnValidate() { if (isActiveAndEnabled) Push(); }

        internal void Push()
        {
            if (_pushing) return;
            if (_camera == null && !TryGetComponent(out _camera)) return;
            _pushing = true;
            try
            {
                if (_urp == null && !TryGetComponent(out _urp)) _urp = gameObject.AddComponent<UniversalAdditionalCameraData>();
                if (_urp == null) return;
                _camera.clearFlags = m_Clear == ClearColorMode.Sky ? CameraClearFlags.Skybox : m_Clear == ClearColorMode.Color ? CameraClearFlags.SolidColor : CameraClearFlags.Nothing;
                _camera.backgroundColor = m_Background;
                _urp.renderPostProcessing = true;
                _urp.renderShadows = true;
                _urp.volumeLayerMask = m_VolumeLayers;
                _urp.volumeTrigger = m_VolumeAnchor;
                _urp.stopNaN = m_StopNaNs;
                _urp.dithering = m_Dithering;
                switch (m_Antialiasing)
                {
                    case AntialiasingMode.FastApproximateAntialiasing: _urp.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.FastApproximateAntialiasing; break;
                    case AntialiasingMode.SubpixelMorphologicalAntiAliasing: _urp.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing; break;
                    case AntialiasingMode.TemporalAntialiasing: _urp.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.TemporalAntiAliasing; break;
                    default: _urp.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.None; break;
                }
                _urp.antialiasingQuality = m_SmaaQuality == SMAAQualityLevel.Low ? AntialiasingQuality.Low : m_SmaaQuality == SMAAQualityLevel.Medium ? AntialiasingQuality.Medium : AntialiasingQuality.High;
                ref var taa = ref _urp.taaSettings;
                taa.quality = m_TaaQuality == TAAQualityLevel.Low ? TemporalAAQuality.Medium : m_TaaQuality == TAAQualityLevel.Medium ? TemporalAAQuality.High : TemporalAAQuality.VeryHigh;
                taa.baseBlendFactor = Mathf.Clamp(m_TaaBlend, 0.6f, 0.98f);
                taa.contrastAdaptiveSharpening = Mathf.Clamp01(m_TaaSharpen);
            }
            finally { _pushing = false; }
        }
    }
}
