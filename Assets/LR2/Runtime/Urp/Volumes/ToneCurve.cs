using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>How the light of the scene is turned into the brightness of the screen.</summary>
    [Serializable, VolumeComponentMenu("LR2/Tone Curve")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class ToneCurve : VolumeComponent
    {
        public EnumParameter<ToneCurveMode> mode = new EnumParameter<ToneCurveMode>(ToneCurveMode.None);
        public ClampedFloatParameter toeStrength = new ClampedFloatParameter(0f, 0f, 1f);
        public ClampedFloatParameter toeLength = new ClampedFloatParameter(0.5f, 0f, 1f);
        public ClampedFloatParameter shoulderStrength = new ClampedFloatParameter(0f, 0f, 1f);
        public MinFloatParameter shoulderLength = new MinFloatParameter(0.5f, 0f);
        public ClampedFloatParameter shoulderAngle = new ClampedFloatParameter(0f, 0f, 1f);
        public MinFloatParameter gamma = new MinFloatParameter(1f, 0.001f);
                [Tooltip("Neutral curve on an HDR screen: how light above the peak of the screen is squeezed into it.")]
        public EnumParameter<NeutralRangeReductionMode> neutralHDRRangeReductionMode = new EnumParameter<NeutralRangeReductionMode>(NeutralRangeReductionMode.BT2390);
        public ClampedFloatParameter hueShiftAmount = new ClampedFloatParameter(0f, 0f, 1f);
        public BoolParameter detectPaperWhite = new BoolParameter(false);
        public ClampedFloatParameter paperWhite = new ClampedFloatParameter(300f, 0f, 400f);
        public BoolParameter detectBrightnessLimits = new BoolParameter(true);
        public ClampedFloatParameter minNits = new ClampedFloatParameter(0.005f, 0f, 50f);
        public ClampedFloatParameter maxNits = new ClampedFloatParameter(1000f, 0f, 5000f);
    }
}
