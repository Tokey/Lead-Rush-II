using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Smears what moves across the screen, like the open shutter of a camera.</summary>
    [Serializable, VolumeComponentMenu("LR2/Movement Blur")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class MovementBlur : VolumeComponent
    {
        public NoInterpClampedIntParameter quality = new NoInterpClampedIntParameter(1, 0, 3);
        public MinFloatParameter intensity = new MinFloatParameter(0f, 0f);
        [Tooltip("Longest smear in pixels of a picture 1080 lines high.")]
        public ClampedFloatParameter maximumVelocity = new ClampedFloatParameter(200f, 0f, 1500f);
        [Tooltip("Movement below this many pixels stays sharp.")]
        public ClampedFloatParameter minimumVelocity = new ClampedFloatParameter(2f, 0f, 64f);
        [Tooltip("Off = only things that move by themselves are smeared, not the world when the player turns.")]
        public BoolParameter cameraMotionBlur = new BoolParameter(true);
        public ClampedFloatParameter depthComparisonExtent = new ClampedFloatParameter(1f, 0f, 20f);
        [SerializeField] private NoInterpClampedIntParameter m_SampleCount = new NoInterpClampedIntParameter(8, 2, 32);
        
        public int sampleCount { get => m_SampleCount.value; set { m_SampleCount.overrideState = true; m_SampleCount.value = value; } }
    }
}
