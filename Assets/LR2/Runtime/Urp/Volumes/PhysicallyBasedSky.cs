using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>A clear sky calculated from the air and the position of the sun.</summary>
    [Serializable, VolumeComponentMenu("LR2/Calculated Air Sky")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class PhysicallyBasedSky : SkySettings
    {
        public EnumParameter<PhysicallyBasedSkyModel> type = new EnumParameter<PhysicallyBasedSkyModel>(PhysicallyBasedSkyModel.EarthAdvanced);
        public ClampedFloatParameter aerosolDensity = new ClampedFloatParameter(0.01192826f, 0f, 1f);
        public ColorParameter aerosolTint = new ColorParameter(new Color(0.9f, 0.9f, 0.9f), false, false, true);
        public ClampedFloatParameter aerosolAnisotropy = new ClampedFloatParameter(0.8f, -1f, 1f);
        public ColorParameter groundTint = new ColorParameter(new Color(0.12f, 0.10f, 0.09f), false, false, false);
        public ClampedFloatParameter colorSaturation = new ClampedFloatParameter(1f, 0f, 1f);
        public ColorParameter horizonTint = new ColorParameter(Color.white, false, false, true);
        public ColorParameter zenithTint = new ColorParameter(Color.white, false, false, true);
        public ClampedFloatParameter horizonZenithShift = new ClampedFloatParameter(0f, -1f, 1f);
    }
}
