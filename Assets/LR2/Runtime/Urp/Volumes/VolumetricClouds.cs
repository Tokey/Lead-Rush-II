using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Clouds with a volume, marched through above the map.</summary>
    [Serializable, VolumeComponentMenu("LR2/Volumetric Clouds")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class VolumetricClouds : VolumeComponent
    {
        public enum CloudControl { Simple = 0, Advanced = 1, Manual = 2 }
        public enum CloudSimpleMode { Performance = 0, Quality = 1 }
        public enum CloudShadowResolution { VeryLow64 = 64, Low128 = 128, Medium256 = 256, High512 = 512, Ultra1024 = 1024 }
        
        public BoolParameter enable = new BoolParameter(false);
        [Tooltip("0: fair weather, single heaps. 1: a thunderstorm, dark and nearly closed.")]
        public ClampedFloatParameter storm = new ClampedFloatParameter(0f, 0f, 1f);
        [Tooltip("How far the clouds have built up.")]
        public ClampedFloatParameter deck = new ClampedFloatParameter(1f, 0f, 1f);
        [Tooltip("Curtains of rain under them.")]
        public ClampedFloatParameter curtains = new ClampedFloatParameter(0f, 0f, 1f);
        public EnumParameter<CloudControl> cloudControl = new EnumParameter<CloudControl>(CloudControl.Simple);
        public EnumParameter<CloudSimpleMode> cloudSimpleMode = new EnumParameter<CloudSimpleMode>(CloudSimpleMode.Performance);
        public MinFloatParameter bottomAltitude = new MinFloatParameter(1200f, 0.01f);
        public MinFloatParameter altitudeRange = new MinFloatParameter(2000f, 100f);
        public ClampedIntParameter numPrimarySteps = new ClampedIntParameter(64, 16, 1024);
        public ClampedIntParameter numLightSteps = new ClampedIntParameter(6, 1, 32);
        public AnimationCurveParameter densityCurve = new AnimationCurveParameter(new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.15f, 1f), new Keyframe(1f, 0.1f)), false);
        public ColorParameter scatteringTint = new ColorParameter(new Color(0f, 0f, 0f, 1f));
        public ClampedFloatParameter powderEffectIntensity = new ClampedFloatParameter(0.25f, 0f, 1f);
        public ClampedFloatParameter multiScattering = new ClampedFloatParameter(0.5f, 0f, 1f);
        public ClampedFloatParameter densityMultiplier = new ClampedFloatParameter(0.4f, 0f, 1f);
        public ClampedFloatParameter shapeFactor = new ClampedFloatParameter(0.9f, 0f, 1f);
        public MinFloatParameter shapeScale = new MinFloatParameter(5f, 0.1f);
        public ClampedFloatParameter erosionFactor = new ClampedFloatParameter(0.8f, 0f, 1f);
        public MinFloatParameter erosionScale = new MinFloatParameter(107f, 1f);
        public BoolParameter microErosion = new BoolParameter(false);
        public ClampedFloatParameter microErosionFactor = new ClampedFloatParameter(0.5f, 0f, 1f);
        public MinFloatParameter microErosionScale = new MinFloatParameter(200f, 0.1f);
        public ClampedFloatParameter ambientLightProbeDimmer = new ClampedFloatParameter(1f, 0f, 1f);
        public ClampedFloatParameter sunLightDimmer = new ClampedFloatParameter(1f, 0f, 1f);
        public WindSpeedParameter globalWindSpeed = new WindSpeedParameter();
        public WindOrientationParameter orientation = new WindOrientationParameter();
        public FloatParameter verticalShapeWindSpeed = new FloatParameter(0f);
        public FloatParameter verticalErosionWindSpeed = new FloatParameter(0f);
        public BoolParameter shadows = new BoolParameter(false);
        public EnumParameter<CloudShadowResolution> shadowResolution = new EnumParameter<CloudShadowResolution>(CloudShadowResolution.Medium256);
        public ClampedFloatParameter shadowOpacity = new ClampedFloatParameter(1f, 0f, 1f);
    }
}
