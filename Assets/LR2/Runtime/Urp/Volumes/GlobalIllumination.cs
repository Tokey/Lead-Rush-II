using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Light that bounces from surface to surface, calculated while the game runs.</summary>
    [Serializable, VolumeComponentMenu("LR2/Bounced Light")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class GlobalIllumination : VolumeComponent
    {
        public BoolParameter enable = new BoolParameter(false);
        public EnumParameter<RayCastingMode> tracing = new EnumParameter<RayCastingMode>(RayCastingMode.RayMarching);
        public EnumParameter<RayTracingMode> mode = new EnumParameter<RayTracingMode>(RayTracingMode.Quality);
        public NoInterpClampedIntParameter quality = new NoInterpClampedIntParameter(1, 0, 3);
    }
}
