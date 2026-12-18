using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Rendering
{
    /// <summary>When the ambient light and the mirrored sky follow a change of the visible sky.</summary>
    public enum EnvironmentUpdateMode { OnChanged = 0, OnDemand = 1, Realtime = 2 }

    /// <summary>What every kind of sky has.</summary>
    public abstract class SkySettings : VolumeComponent
    {
        [Tooltip("Degrees around the vertical axis.")]
        public ClampedFloatParameter rotation = new ClampedFloatParameter(0f, 0f, 360f);
        public EnumParameter<SkyIntensityMode> skyIntensityMode = new EnumParameter<SkyIntensityMode>(SkyIntensityMode.Exposure);
        public FloatParameter exposure = new FloatParameter(0f);
        [Tooltip("Factor from the numbers of the sky to nits.")]
        public MinFloatParameter multiplier = new MinFloatParameter(1f, 0f);
        public MinFloatParameter upperHemisphereLuxValue = new MinFloatParameter(1f, 0f);
        public FloatParameter desiredLuxValue = new FloatParameter(20000f);
        [Tooltip("OnChanged: with every change. OnDemand: not at all, the light of the surroundings stands still. Realtime: once in every Update Period.")]
        public EnumParameter<EnvironmentUpdateMode> updateMode = new EnumParameter<EnvironmentUpdateMode>(EnvironmentUpdateMode.OnChanged);
        [Tooltip("Seconds between two updates with Realtime.")]
        public MinFloatParameter updatePeriod = new MinFloatParameter(0f, 0f);

        /// <summary>Factor from the numbers of the sky to nits.</summary>
        public float Intensity => skyIntensityMode.value == SkyIntensityMode.Exposure ? Mathf.Pow(2f, exposure.value)
            : skyIntensityMode.value == SkyIntensityMode.Multiplier ? multiplier.value
            : desiredLuxValue.value / Mathf.Max(0.0001f, upperHemisphereLuxValue.value);
    }
}
