using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>How far from the camera lamps are considered by traced light.</summary>
    [Serializable, VolumeComponentMenu("LR2/Lamps in Bounces")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class LightCluster : VolumeComponent
    {
        public MinFloatParameter cameraClusterRange = new MinFloatParameter(10f, 0.001f);
    }
}
