using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>
    /// Hands the look of a map (our volume components, blended for the camera that is about to be drawn) on to URP's own components. URP
    /// reads them from the blended stack, so the values are written there and not into any profile. Has to run for every camera.
    /// </summary>
    internal static class LR2VolumeBridge
    {
        /// <summary>Exposure the pictures of the reflection probes are taken with (EV at ISO 100). Only decides which range of brightness they can hold.</summary>
        private const float ProbeExposure = 10f;

        private static readonly int
            ToneCurveId = Shader.PropertyToID("_LR2ToneCurve"), ToneToeA = Shader.PropertyToID("_LR2ToneToeA"), ToneToeB = Shader.PropertyToID("_LR2ToneToeB"),
            ToneMidA = Shader.PropertyToID("_LR2ToneMidA"), ToneMidB = Shader.PropertyToID("_LR2ToneMidB"), ToneShoA = Shader.PropertyToID("_LR2ToneShoA"), ToneShoB = Shader.PropertyToID("_LR2ToneShoB");

        private static readonly HableCurve s_curve = new HableCurve();

        /// <summary>Measured exposure for this camera, or a fixed one?</summary>
        internal struct Eye
        {
            public bool measured, adapt;
            public float start, compensation, min, max, toBright, toDark;
            public Vector2 share;
        }

        internal static Eye Apply(VolumeStack s, Camera camera, CameraFeature off)
        {
            bool probe = camera.cameraType == CameraType.Reflection, preview = camera.cameraType == CameraType.Preview;
            if (probe) off |= CameraFeature.AmbientOcclusion | CameraFeature.Reflections | CameraFeature.BouncedLight | CameraFeature.ContactShadows | CameraFeature.VolumetricFog
                            | CameraFeature.MotionBlur | CameraFeature.DepthOfField | CameraFeature.Bloom | CameraFeature.LensFlare;
            var eye = BridgeExposure(s, probe, preview);
            BridgeOcclusion(s, off);
            BridgeReflections(s, off);
            BridgeBounces(s, off);
            BridgeFog(s, off, camera);
            BridgeToneCurve(s);
            BridgeBlur(s, off);
            BridgeLens(s, off);
            return eye;
        }

        private static bool Skips(CameraFeature off, CameraFeature f) => (off & f) != 0;

        private static Eye BridgeExposure(VolumeStack s, bool probe, bool preview)
        {
            var e = s.GetComponent<Exposure>();
            var urp = s.GetComponent<ExposureVolume>();
            var eye = new Eye { start = 0f, min = -1f, max = 14f, toBright = 3f, toDark = 1f, share = new Vector2(0.4f, 0.9f) };
            if (e == null || urp == null) return eye;
            bool fixedMode = e.mode.value != ExposureMode.Automatic && e.mode.value != ExposureMode.AutomaticHistogram;
            eye.compensation = e.compensation.value;
            eye.min = e.limitMin.value;
            eye.max = Mathf.Max(eye.min + 0.01f, e.limitMax.value);
            eye.adapt = e.adaptationMode.value == AdaptationMode.Progressive;
            eye.toBright = e.adaptationSpeedDarkToLight.value;
            eye.toDark = e.adaptationSpeedLightToDark.value;
            eye.share = e.histogramPercentages.value * 0.01f;
            eye.measured = !fixedMode && !probe && !preview;
            eye.start = preview ? -LR2Eye.LensLoss : probe ? ProbeExposure : fixedMode ? e.fixedExposure.value - e.compensation.value : 0.5f * (eye.min + eye.max);
            urp.mode.value = ExposureVolume.Mode.Fixed;
            urp.fixedExposure.value = eye.start + LR2Eye.LensLoss;
            return eye;
        }

        private static void BridgeOcclusion(VolumeStack s, CameraFeature off)
        {
            var a = s.GetComponent<AmbientOcclusion>();
            var urp = s.GetComponent<ScreenSpaceAmbientOcclusionVolumeOverride>();
            if (a == null || urp == null) return;
            urp.mode = ScreenSpaceAmbientOcclusionMode.GTAO;
            urp.intensity = Skips(off, CameraFeature.AmbientOcclusion) ? 0f : a.intensity.value;
            urp.radius = a.radius.value;
            urp.directLightingStrength = a.directLightingStrength.value;
            urp.falloffDistance = 200f;
            urp.quality = ScreenSpaceAmbientOcclusionQuality.Custom;
            urp.useComputeShader = true;
            urp.depthSource = ScreenSpaceAmbientOcclusionDepthSource.DepthNormals;
            int q = a.quality.value;
            urp.downsample = q < 2;
            urp.directionCount = q < 1 ? 1 : 2;
            urp.stepCount = q < 1 ? 4 : 6;
            urp.minimumRadiusInPixels = 40;
            urp.afterOpaque = false;
        }

        private static void BridgeReflections(VolumeStack s, CameraFeature off)
        {
            var r = s.GetComponent<ScreenSpaceReflection>();
            var urp = s.GetComponent<ScreenSpaceReflectionVolumeSettings>();
            if (r == null || urp == null) return;
            bool on = r.enabled.value && !Skips(off, CameraFeature.Reflections);
            int q = r.quality.value;
            urp.mode.value = on ? ScreenSpaceReflectionVolumeSettings.ReflectionMode.OpaquesOnly : ScreenSpaceReflectionVolumeSettings.ReflectionMode.Disabled;
            urp.resolution.value = q >= 2 ? ScreenSpaceReflectionVolumeSettings.Resolution.Full : ScreenSpaceReflectionVolumeSettings.Resolution.Half;
            urp.marchingMethod.value = ScreenSpaceReflectionVolumeSettings.MarchingMethod.Hierarchical;
            urp.upscalingMethod.value = ScreenSpaceReflectionVolumeSettings.UpscalingMethod.Bilateral;
            urp.minimumSmoothness.value = r.minSmoothness;
            urp.smoothnessFadeStart.value = r.smoothnessFadeStart;
            urp.screenEdgeFadeDistance.value = 0.1f;
            urp.maxRayLength.value = 50f;
            urp.maxRaySteps.value = q >= 1 ? 64 : 32;
            urp.objectThickness.value = 0.01f;
            urp.reflectSky.value = false;
            urp.temporalFiltering.value = true;
        }

        private static void BridgeBounces(VolumeStack s, CameraFeature off)
        {
            var g = s.GetComponent<GlobalIllumination>();
            var urp = s.GetComponent<SurfaceCacheGIVolumeOverride>();
            if (g == null || urp == null) return;
            urp.enabled.value = g.enable.value && !Skips(off, CameraFeature.BouncedLight);
        }

        private static void BridgeFog(VolumeStack s, CameraFeature off, Camera camera)
        {
#if VOLUMETRIC_FOG
            var f = s.GetComponent<Fog>();
            var urp = s.GetComponent<FogVolumeComponent>();
            if (f == null || urp == null) return;
            urp.volumetricFogEnabled.value = f.enabled.value && !Skips(off, CameraFeature.VolumetricFog);
            urp.volumetricFogDensityMode.value = VolumetricFogDensityMode.Height;
            urp.volumetricFogDensity.value = 1f / Mathf.Max(1f, f.meanFreePath.value);
            urp.volumetricFogBaseHeight.value = f.baseHeight.value;
            urp.volumetricFogMaximumHeight.value = Mathf.Max(f.baseHeight.value + 0.01f, f.maximumHeight.value);
            urp.volumetricFogAlbedo.value = f.albedo.value * f.tint.value;
            urp.anisotropy.value = f.anisotropy.value;
            urp.ambientMultiplier.value = f.globalLightProbeDimmer.value * LR2SkyView.FogLight(camera);
            urp.multipleScatteringIntensity.value = f.multipleScatteringIntensity.value;
            urp.lightFilter.value = VolumetricFogLightFilter.AllLights;
#endif
        }

        private static void BridgeToneCurve(VolumeStack s)
        {
            var t = s.GetComponent<ToneCurve>();
            var urp = s.GetComponent<Tonemapping>();
            if (t == null || urp == null) return;
            bool own = t.mode.value == ToneCurveMode.Custom;
            urp.mode.value = t.mode.value == ToneCurveMode.ACES ? TonemappingMode.ACES : t.mode.value == ToneCurveMode.Neutral ? TonemappingMode.Neutral : TonemappingMode.None;
            urp.neutralHDRRangeReductionMode.value = t.neutralHDRRangeReductionMode.value;
            urp.hueShiftAmount.value = t.hueShiftAmount.value;
            urp.detectPaperWhite.value = t.detectPaperWhite.value;
            urp.paperWhite.value = t.paperWhite.value;
            urp.detectBrightnessLimits.value = t.detectBrightnessLimits.value;
            urp.minNits.value = t.minNits.value;
            urp.maxNits.value = t.maxNits.value;
            if (!own) { Shader.SetGlobalVector(ToneCurveId, Vector4.zero); return; }
            s_curve.Init(t.toeStrength.value, t.toeLength.value, t.shoulderStrength.value, t.shoulderLength.value, t.shoulderAngle.value, t.gamma.value);
            var u = s_curve.uniforms;
            Vector4 c = u.curve;
            Shader.SetGlobalVector(ToneCurveId, new Vector4(c.x, c.y, c.z, 1f));
            Shader.SetGlobalVector(ToneToeA, u.toeSegmentA);
            Shader.SetGlobalVector(ToneToeB, u.toeSegmentB);
            Shader.SetGlobalVector(ToneMidA, u.midSegmentA);
            Shader.SetGlobalVector(ToneMidB, u.midSegmentB);
            Shader.SetGlobalVector(ToneShoA, u.shoSegmentA);
            Shader.SetGlobalVector(ToneShoB, u.shoSegmentB);
        }

        private static void BridgeBlur(VolumeStack s, CameraFeature off)
        {
            var m = s.GetComponent<MovementBlur>();
            var mb = s.GetComponent<MotionBlur>();
            if (m != null && mb != null)
            {
                mb.mode.value = MotionBlurMode.CameraAndObjects;
                mb.quality.value = m.sampleCount >= 10 ? MotionBlurQuality.High : m.sampleCount >= 6 ? MotionBlurQuality.Medium : MotionBlurQuality.Low;
                mb.intensity.value = Skips(off, CameraFeature.MotionBlur) ? 0f : Mathf.Clamp01(m.intensity.value);
                mb.clamp.value = Mathf.Clamp(m.maximumVelocity.value / 1080f, 0f, 0.2f);
            }
            var f = s.GetComponent<FocusBlur>();
            var d = s.GetComponent<DepthOfField>();
            if (f != null && d != null)
            {
                bool on = f.focusMode.value != FocusBlurMode.Off && !Skips(off, CameraFeature.DepthOfField) && f.farMaxBlur > 0.05f;
                d.mode.value = on ? DepthOfFieldMode.Gaussian : DepthOfFieldMode.Off;
                d.gaussianStart.value = f.farFocusStart.value;
                d.gaussianEnd.value = Mathf.Max(f.farFocusStart.value + 0.01f, f.farFocusEnd.value);
                d.gaussianMaxRadius.value = Mathf.Clamp(0.5f + f.farMaxBlur / 8f, 0.5f, 1.5f);
                d.highQualitySampling.value = f.quality.value >= 1;
            }
        }

        private static void BridgeLens(VolumeStack s, CameraFeature off)
        {
            if (off == CameraFeature.None) return;
            if (Skips(off, CameraFeature.Bloom)) { var c = s.GetComponent<Bloom>(); if (c != null) c.intensity.value = 0f; }
            if (Skips(off, CameraFeature.LensFlare)) { var c = s.GetComponent<ScreenSpaceLensFlare>(); if (c != null) c.intensity.value = 0f; }
            if (Skips(off, CameraFeature.LensDistortion)) { var c = s.GetComponent<LensDistortion>(); if (c != null) { c.intensity.value = 0f; c.scale.value = 1f; } }
            if (Skips(off, CameraFeature.ChromaticAberration)) { var c = s.GetComponent<ChromaticAberration>(); if (c != null) c.intensity.value = 0f; }
            if (Skips(off, CameraFeature.Vignette)) { var c = s.GetComponent<Vignette>(); if (c != null) c.intensity.value = 0f; }
            if (Skips(off, CameraFeature.FilmGrain)) { var c = s.GetComponent<FilmGrain>(); if (c != null) c.intensity.value = 0f; }
        }
    }
}
