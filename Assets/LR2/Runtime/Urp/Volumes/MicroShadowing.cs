using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Shadows of the small shapes painted into the textures, taken from their occlusion map.</summary>
    [Serializable, VolumeComponentMenu("LR2/Micro Shadows")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class MicroShadowing : VolumeComponent
    {
        public BoolParameter enable = new BoolParameter(false);
        public ClampedFloatParameter opacity = new ClampedFloatParameter(1f, 0f, 1f);
    }
}
