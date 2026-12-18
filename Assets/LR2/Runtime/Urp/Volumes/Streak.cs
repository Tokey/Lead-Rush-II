using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Streaks of light beside very bright things (muzzle flashes, lamps, the sun). See LR2_Streak.shader.</summary>
    [Serializable, VolumeComponentMenu("LR2/Streak")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class Streak : VolumeComponent
    {
        [Tooltip("0: none.")]
        public ClampedFloatParameter intensity = new ClampedFloatParameter(0f, 0f, 1f);
        [Tooltip("Only light above this is drawn out. 1 is white in the finished picture.")]
        public MinFloatParameter threshold = new MinFloatParameter(5f, 0f);
        [Tooltip("How far they reach.")]
        public ClampedFloatParameter stretch = new ClampedFloatParameter(0.8f, 0f, 0.98f);
        public ColorParameter tint = new ColorParameter(new Color(0.62f, 0.78f, 1f), false, false, true);
    }
}
