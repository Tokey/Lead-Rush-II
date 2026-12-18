using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>A photographed sky (HDRI cube) as background and as source of the ambient light and the reflections.</summary>
    [Serializable, VolumeComponentMenu("LR2/Photo Sky")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class HDRISky : SkySettings
    {
        public enum DistortionMode { None = 0, Procedural = 1, Flowmap = 2 }
        
        public CubemapParameter hdriSky = new CubemapParameter(null);
        public EnumParameter<DistortionMode> distortionMode = new EnumParameter<DistortionMode>(DistortionMode.None);
        public WindOrientationParameter scrollOrientation = new WindOrientationParameter();
        public WindSpeedParameter scrollSpeed = new WindSpeedParameter();
        public BoolParameter enableBackplate = new BoolParameter(false);
    }
}
