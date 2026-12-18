using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Depth of field: what is nearer or farther than the focus gets soft.</summary>
    [Serializable, VolumeComponentMenu("LR2/Focus Blur")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class FocusBlur : VolumeComponent
    {
        public NoInterpClampedIntParameter quality = new NoInterpClampedIntParameter(1, 0, 3);
        public EnumParameter<FocusBlurMode> focusMode = new EnumParameter<FocusBlurMode>(FocusBlurMode.Off);
        public MinFloatParameter focusDistance = new MinFloatParameter(10f, 0.1f);
        public MinFloatParameter nearFocusStart = new MinFloatParameter(0f, 0f);
        public MinFloatParameter nearFocusEnd = new MinFloatParameter(4f, 0f);
        public MinFloatParameter farFocusStart = new MinFloatParameter(10f, 0f);
        public MinFloatParameter farFocusEnd = new MinFloatParameter(20f, 0f);
        [SerializeField] private ClampedFloatParameter m_NearMaxBlur = new ClampedFloatParameter(4f, 0f, 8f);
        [SerializeField] private ClampedFloatParameter m_FarMaxBlur = new ClampedFloatParameter(8f, 0f, 16f);
        
        public float nearMaxBlur { get => m_NearMaxBlur.value; set { m_NearMaxBlur.overrideState = true; m_NearMaxBlur.value = value; } }
        public float farMaxBlur { get => m_FarMaxBlur.value; set { m_FarMaxBlur.overrideState = true; m_FarMaxBlur.value = value; } }
    }
}
