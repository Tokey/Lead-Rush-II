using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Reflections found in the picture itself (and with rays, when ray tracing is on).</summary>
    [Serializable, VolumeComponentMenu("LR2/Reflections")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class ScreenSpaceReflection : VolumeComponent
    {
        public BoolParameter enabled = new BoolParameter(true);
        public EnumParameter<RayCastingMode> tracing = new EnumParameter<RayCastingMode>(RayCastingMode.RayMarching);
        public NoInterpClampedIntParameter quality = new NoInterpClampedIntParameter(1, 0, 3);
        [SerializeField] private ClampedFloatParameter m_MinSmoothness = new ClampedFloatParameter(0.6f, 0f, 1f);
        [SerializeField] private ClampedFloatParameter m_SmoothnessFadeStart = new ClampedFloatParameter(0.7f, 0f, 1f);
        
        public float minSmoothness { get => m_MinSmoothness.value; set { m_MinSmoothness.overrideState = true; m_MinSmoothness.value = value; } }
        public float smoothnessFadeStart { get => m_SmoothnessFadeStart.value; set { m_SmoothnessFadeStart.overrideState = true; m_SmoothnessFadeStart.value = value; } }
    }
}
