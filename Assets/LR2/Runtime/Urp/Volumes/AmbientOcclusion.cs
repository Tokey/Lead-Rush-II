using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Darkens corners and gaps that the sky cannot reach.</summary>
    [Serializable, VolumeComponentMenu("LR2/Ambient Occlusion")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class AmbientOcclusion : VolumeComponent
    {
        public NoInterpClampedIntParameter quality = new NoInterpClampedIntParameter(1, 0, 3);
        public BoolParameter rayTracing = new BoolParameter(false);
        public ClampedFloatParameter intensity = new ClampedFloatParameter(0f, 0f, 4f);
        public ClampedFloatParameter directLightingStrength = new ClampedFloatParameter(0f, 0f, 1f);
        public ClampedFloatParameter radius = new ClampedFloatParameter(2f, 0.25f, 5f);
    }
}
