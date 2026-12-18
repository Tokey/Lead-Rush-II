using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>How bright the picture is: fixed, or measured from the picture like an eye that adapts.</summary>
    [Serializable, VolumeComponentMenu("LR2/Exposure")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class Exposure : VolumeComponent
    {
        public EnumParameter<ExposureMode> mode = new EnumParameter<ExposureMode>(ExposureMode.Fixed);
        [Tooltip("EV at ISO 100, used in the fixed mode.")]
        public FloatParameter fixedExposure = new FloatParameter(0f);
        public FloatParameter compensation = new FloatParameter(0f);
        public FloatParameter limitMin = new FloatParameter(-1f);
        public FloatParameter limitMax = new FloatParameter(14f);
        public EnumParameter<AdaptationMode> adaptationMode = new EnumParameter<AdaptationMode>(AdaptationMode.Progressive);
        public MinFloatParameter adaptationSpeedDarkToLight = new MinFloatParameter(3f, 0.001f);
        public MinFloatParameter adaptationSpeedLightToDark = new MinFloatParameter(1f, 0.001f);
        [Tooltip("Share of the dark and bright pixels that is ignored, as percentages of the sorted picture.")]
        public SpanParameter histogramPercentages = new SpanParameter(new Vector2(40f, 90f));
    }
}
