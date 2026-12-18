using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Fog that gets thinner with height. Lit by the sun and the lamps when the volumetric part is on.</summary>
    [Serializable, VolumeComponentMenu("LR2/Fog")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class Fog : VolumeComponent
    {
        public BoolParameter enabled = new BoolParameter(false);
        public NoInterpClampedIntParameter quality = new NoInterpClampedIntParameter(1, 0, 3);
        [Tooltip("Metres light travels through the fog before about two thirds of it are scattered. Small = thick.")]
        public MinFloatParameter meanFreePath = new MinFloatParameter(400f, 1f);
        [Tooltip("Below this height the fog has its full thickness.")]
        public FloatParameter baseHeight = new FloatParameter(0f);
        [Tooltip("At this height about one percent of the fog is left.")]
        public FloatParameter maximumHeight = new FloatParameter(50f);
        public MinFloatParameter maxFogDistance = new MinFloatParameter(5000f, 0f);
        public BoolParameter enableVolumetricFog = new BoolParameter(false);
        public ColorParameter albedo = new ColorParameter(Color.white);
        public ColorParameter tint = new ColorParameter(Color.white, true, false, true);
        public ClampedFloatParameter globalLightProbeDimmer = new ClampedFloatParameter(1f, 0f, 1f);
        [Tooltip("Metres in front of the camera that are calculated as a volume.")]
        public MinFloatParameter depthExtent = new MinFloatParameter(64f, 0.1f);
        [Tooltip("How much light is scattered forward (towards a viewer who looks at the light).")]
        public ClampedFloatParameter anisotropy = new ClampedFloatParameter(0f, -1f, 1f);
        public ClampedFloatParameter multipleScatteringIntensity = new ClampedFloatParameter(0f, 0f, 2f);
        [Tooltip("Share of the full cost that may be spent on the volume (0..1).")]
        public ClampedFloatParameter fogBudget = new ClampedFloatParameter(0.25f, 0f, 1f);
        
        public float volumetricFogBudget { get => fogBudget.value; set => fogBudget.Override(value); }
    }
}
