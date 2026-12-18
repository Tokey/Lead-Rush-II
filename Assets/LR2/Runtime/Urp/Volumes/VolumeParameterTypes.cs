using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Rendering
{
    // Value types shared by the volume components in this folder. The numbers of the enum members are saved in the profiles of
    // the maps, so they must never change.

    public enum SkyType { HDRI = 1, Procedural = 2, Gradient = 3, PhysicallyBased = 4 }
    public enum CloudType { CloudLayer = 1 }
    public enum SkyAmbientMode { Static = 0, Dynamic = 1 }
    public enum SkyIntensityMode { Exposure = 0, Lux = 1, Multiplier = 2 }
    public enum CloudMapMode { Single = 0, Double = 1 }
    public enum CloudResolution { CloudResolution256 = 256, CloudResolution512 = 512, CloudResolution1024 = 1024, CloudResolution2048 = 2048, CloudResolution4096 = 4096, CloudResolution8192 = 8192 }
    public enum CloudDistortionMode { None = 0, Procedural = 1, Flowmap = 2 }
    public enum PhysicallyBasedSkyModel { EarthSimple = 0, EarthAdvanced = 1, Custom = 2 }
    public enum ExposureMode { Fixed = 0, Automatic = 1, CurveMapping = 2, UsePhysicalCamera = 3, AutomaticHistogram = 4 }
    public enum AdaptationMode { Fixed = 0, Progressive = 1 }
    /// <summary>How reflections and bounced light are traced: in the picture itself, or in the scene with ray tracing.</summary>
    public enum RayCastingMode { RayMarching = 1, RayTracing = 2, Mixed = 4 }
    public enum RayTracingMode { Performance = 1, Quality = 2 }
    public enum ToneCurveMode { None = 0, Neutral = 1, ACES = 2, Custom = 3, External = 4 }
    public enum FocusBlurMode { Off = 0, UsePhysicalCamera = 1, Manual = 2 }

    /// <summary>A wind value of its own or one derived from the wind of the <see cref="VisualEnvironment"/>.</summary>
    [Serializable]
    public abstract class WindParameter : VolumeParameter<WindParameter.WindParamaterValue>
    {
        public enum WindOverrideMode { Custom = 0, Global = 1, Additive = 2, Multiply = 3 }

        [Serializable]
        public struct WindParamaterValue
        {
            public WindOverrideMode mode;
            public float customValue, additiveValue, multiplyValue;
            public override string ToString() => mode == WindOverrideMode.Custom ? customValue.ToString() : mode.ToString();
        }

        protected WindParameter(float v, WindOverrideMode mode, bool overrideState) : base(default, overrideState)
        {
            value = new WindParamaterValue { mode = mode, customValue = v, additiveValue = 0f, multiplyValue = 1f };
        }

        public override void Interp(WindParamaterValue from, WindParamaterValue to, float t)
        {
            m_Value.mode = t > 0f ? to.mode : from.mode;
            m_Value.customValue = from.customValue + (to.customValue - from.customValue) * t;
            m_Value.additiveValue = from.additiveValue + (to.additiveValue - from.additiveValue) * t;
            m_Value.multiplyValue = from.multiplyValue + (to.multiplyValue - from.multiplyValue) * t;
        }

        /// <summary>The wind in effect, given the wind of the environment.</summary>
        public float Resolve(float global)
        {
            switch (value.mode)
            {
                case WindOverrideMode.Global: return global;
                case WindOverrideMode.Additive: return global + value.additiveValue;
                case WindOverrideMode.Multiply: return global * value.multiplyValue;
                default: return value.customValue;
            }
        }
    }

    [Serializable]
    public sealed class WindOrientationParameter : WindParameter
    {
        public WindOrientationParameter() : base(0f, WindOverrideMode.Global, false) { }
    }

    /// <summary>Kilometres per hour.</summary>
    [Serializable]
    public sealed class WindSpeedParameter : WindParameter
    {
        public WindSpeedParameter() : base(100f, WindOverrideMode.Global, false) { }
    }

    /// <summary>Two values of which the first is never above the second.</summary>
    [Serializable]
    public sealed class SpanParameter : VolumeParameter<Vector2>
    {
        public SpanParameter(Vector2 v, bool overrideState = false) : base(v, overrideState) { }
        public override void Interp(Vector2 from, Vector2 to, float t) => m_Value = Vector2.LerpUnclamped(from, to, t);
    }
}
