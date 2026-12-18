using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>One or two flat layers of clouds drawn over the sky.</summary>
    [Serializable, VolumeComponentMenu("LR2/Cloud Layer")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class CloudLayer : VolumeComponent
    {
        public ClampedFloatParameter opacity = new ClampedFloatParameter(1f, 0f, 1f);
        public BoolParameter upperHemisphereOnly = new BoolParameter(true);
        public EnumParameter<CloudMapMode> layers = new EnumParameter<CloudMapMode>(CloudMapMode.Single);
        public EnumParameter<CloudResolution> resolution = new EnumParameter<CloudResolution>(CloudResolution.CloudResolution1024);
        
        [Serializable]
        public sealed class CloudMap
        {
            public Texture2DParameter cloudMap = new Texture2DParameter(null);
            public ClampedFloatParameter opacityR = new ClampedFloatParameter(1f, 0f, 1f);
            public ClampedFloatParameter opacityG = new ClampedFloatParameter(0f, 0f, 1f);
            public ClampedFloatParameter opacityB = new ClampedFloatParameter(0f, 0f, 1f);
            public ClampedFloatParameter opacityA = new ClampedFloatParameter(0f, 0f, 1f);
            [Tooltip("Metres above the ground.")]
            public MinFloatParameter altitude = new MinFloatParameter(2000f, 0f);
            public ClampedFloatParameter rotation = new ClampedFloatParameter(0f, 0f, 360f);
            public ColorParameter tint = new ColorParameter(Color.white, false, false, true);
            public FloatParameter exposure = new FloatParameter(0f);
            public EnumParameter<CloudDistortionMode> distortionMode = new EnumParameter<CloudDistortionMode>(CloudDistortionMode.None);
            public WindOrientationParameter scrollOrientation = new WindOrientationParameter();
            public WindSpeedParameter scrollSpeed = new WindSpeedParameter();
            public BoolParameter lighting = new BoolParameter(true);
            public ClampedIntParameter steps = new ClampedIntParameter(6, 2, 32);
            public ClampedFloatParameter thickness = new ClampedFloatParameter(0.5f, 0f, 1f);
            public ClampedFloatParameter ambientProbeDimmer = new ClampedFloatParameter(1f, 0f, 1f);
        }
        
        public CloudMap layerA = new CloudMap();
        public CloudMap layerB = new CloudMap();
    }
}
