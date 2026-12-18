using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Factors on the ambient light and on the reflections.</summary>
    [Serializable, VolumeComponentMenu("LR2/Indirect Light")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class IndirectLightingController : VolumeComponent
    {
        public MinFloatParameter indirectDiffuseLightingMultiplier = new MinFloatParameter(1f, 0f);
        public MinFloatParameter reflectionLightingMultiplier = new MinFloatParameter(1f, 0f);
        public MinFloatParameter reflectionProbeIntensityMultiplier = new MinFloatParameter(1f, 0f);
    }
}
