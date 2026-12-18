using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Short shadows of small things, found by marching towards the sun in the depth picture.</summary>
    [Serializable, VolumeComponentMenu("LR2/Contact Shadows")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class ContactShadows : VolumeComponent
    {
        public BoolParameter enable = new BoolParameter(false);
        [Tooltip("Length of the march in metres.")]
        public ClampedFloatParameter length = new ClampedFloatParameter(0.15f, 0f, 1f);
        public ClampedFloatParameter opacity = new ClampedFloatParameter(1f, 0f, 1f);
        public ClampedFloatParameter distanceScaleFactor = new ClampedFloatParameter(0.5f, 0f, 1f);
        public MinFloatParameter maxDistance = new MinFloatParameter(50f, 0f);
        public MinFloatParameter fadeDistance = new MinFloatParameter(5f, 0f);
        public ClampedFloatParameter rayBias = new ClampedFloatParameter(0.2f, 0f, 1f);
        public ClampedFloatParameter thicknessScale = new ClampedFloatParameter(0.15f, 0.02f, 1f);
        [SerializeField] private NoInterpClampedIntParameter m_SampleCount = new NoInterpClampedIntParameter(10, 4, 64);
        
        public int sampleCount { get => m_SampleCount.value; set { m_SampleCount.overrideState = true; m_SampleCount.value = value; } }
    }
}
