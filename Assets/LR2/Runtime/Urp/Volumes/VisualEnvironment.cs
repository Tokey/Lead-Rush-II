using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Which sky is shown, and the wind that moves the clouds.</summary>
    [Serializable, VolumeComponentMenu("LR2/Visual Environment")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class VisualEnvironment : VolumeComponent
    {
        [Tooltip("1 = photo sky (HDRISky), 4 = calculated air (PhysicallyBasedSky).")]
        public NoInterpIntParameter skyType = new NoInterpIntParameter(0);
        [Tooltip("1 = the flat cloud layer is drawn over the sky.")]
        public NoInterpIntParameter cloudType = new NoInterpIntParameter(0);
        public EnumParameter<SkyAmbientMode> skyAmbientMode = new EnumParameter<SkyAmbientMode>(SkyAmbientMode.Dynamic);
        [Tooltip("Degrees the wind blows to, measured from the world x axis.")]
        public ClampedFloatParameter windOrientation = new ClampedFloatParameter(0f, 0f, 360f);
        [Tooltip("Kilometres per hour.")]
        public FloatParameter windSpeed = new FloatParameter(0f);
    }
}
