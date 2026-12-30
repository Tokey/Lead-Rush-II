using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.Core
{
    /// <summary>
    /// Applies the lighting settings (sky, global illumination, ray tracing) to the scene's global HDRP volumes at runtime and
    /// on every scene load. B213 revamp:
    /// <list type="bullet">
    /// <item>Sky: <see cref="LR2Settings.SkyMode"/> 1 swaps the built physical sky for the map's CC0 HDRI (<see cref="LR2SkyCatalog"/>),
    /// turned so its sun sits on the directional light's azimuth and scaled to a sky lux derived from that light; 0 keeps the
    /// physical sky, cloud layer and volumetric clouds the maps were built with.</item>
    /// <item>Global illumination: on DXR it is ray traced; without DXR it is screen-space (SSGI) on quality levels that support
    /// it (High Fidelity, Balanced). Before B213 non-DXR players had no GI at all.</item>
    /// <item>DXR (High Fidelity, RTX/RX6000+, Direct3D 12): ray-traced reflections, GI and AO as before, plus ray-traced sun
    /// shadows (<see cref="LR2Settings.RtSunShadows"/>).</item>
    /// <item>Volumetric cloud steps follow the quality level (Performant 32/4, Balanced 48/5, High Fidelity 64/6).</item>
    /// </list>
    /// <c>-lr2LegacyLighting</c> keeps the pre-B213 behaviour exactly (the HLI bench pins it), see <see cref="LR2GraphicsCli"/>.
    /// </summary>
    public class LR2RayTracingController : MonoBehaviour
    {
        public static LR2RayTracingController Instance { get; private set; }

        /// <summary>True while an HDRI sky is shown (SkyCloudMotion leaves the volumetric clouds off then).</summary>
        public static bool HdriSkyActive { get; private set; }
        /// <summary>One line describing what was applied last (logged, shown by LightingShots).</summary>
        public static string LastState { get; private set; } = "";

        // B334 (user 12-19: "whatever raytracing does. Try to do it normal lights. But more intense. So it looks even better than
        // raytracing"). Paired pictures (Foundry, 12-19) showed what ray tracing adds: shade and rooms stay dark and deep, while the
        // screen-space path lit every shaded wall with a strong cold bounce (the 2.25-2.65 indirect lift was set for ray traced
        // light) and lost the contact darkness. Without ray tracing the raster look now takes the lift down, deepens the ambient
        // occlusion and lengthens the contact shadows. -lr2NoRasterLook keeps the old raster values (A/B).
        public static readonly bool RasterLookOff = Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2NoRasterLook") >= 0;
        /// <summary>Factor on the indirect light the weather sets (1 with ray tracing).</summary>
        public static float IndirectScale { get; private set; } = 1f;
        // Second pictures (full look): the shaded walls still showed pale blotches and the containers glowed cyan without ray tracing:
        // sky reflection that ray traced reflections block in the shade leaks through the screen-space fallback (the profiles lift
        // reflections to 1.55), and that light lowers the exposure of the whole picture. The raster look cuts it too.
        // -lr2RasterIndirect, -lr2RasterRefl, -lr2RasterAo, -lr2RasterAoDirect set the four numbers for a picture run.
        private static readonly float RasterIndirect = LR2RunFlags.Number("-lr2RasterIndirect", 0.62f),
            RasterRefl = LR2RunFlags.Number("-lr2RasterRefl", 0.5f), RasterAo = LR2RunFlags.Number("-lr2RasterAo", 1.7f),
            RasterAoDirect = LR2RunFlags.Number("-lr2RasterAoDirect", 0.42f);
        private const float RasterContactLength = 0.32f;
        private static readonly Dictionary<VolumeProfile, Vector2> s_aoBase = new Dictionary<VolumeProfile, Vector2>();
        private static readonly Dictionary<VolumeProfile, float> s_reflBase = new Dictionary<VolumeProfile, float>();
        /// <summary>Raised after the sky changed (WeatherSystem rebinds its sky references).</summary>
        public static event Action SkyChanged;

        private sealed class SkyOriginal
        {
            public int skyType, cloudType;
            public bool cloudsEnabled, hasClouds;
        }

        private static readonly Dictionary<VolumeProfile, SkyOriginal> s_skyOriginals = new Dictionary<VolumeProfile, SkyOriginal>();
        private static readonly Dictionary<string, Cubemap> s_cubes = new Dictionary<string, Cubemap>();

        /// <summary>True while the runtime performance governor temporarily suppresses DXR under sustained GPU/frame pressure (never persisted).</summary>
        public static bool RuntimeDxrSuppressed { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            HdriSkyActive = false;
            RuntimeDxrSuppressed = false;
            LastState = "";
            SkyChanged = null;
            s_skyOriginals.Clear();
            s_cubes.Clear();
            s_half = s_weather = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("[LR2 RayTracingController]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<LR2RayTracingController>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            LR2Settings.Changed += ApplyAll;
            SceneManager.sceneLoaded += OnSceneLoaded;
            ApplyAll();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            LR2Settings.Changed -= ApplyAll;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) s_skyOriginals.Clear();   // the old scene's runtime profiles are gone
            LR2RtPlants.Sort(scene);
            LR2RtNear.Sort(scene);
            LR2RtMerge.Sort(scene);
            ApplyAll();
        }

        public static bool CanUseRayTracing()
        {
            if (Application.isBatchMode && !LR2RunFlags.HasFlag("-lr2BatchRt")) return false;     // only picture pairs ask for it without a window
            if (!SystemInfo.supportsRayTracing) return false;
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D12) return false;
            var hdrp = GraphicsSettings.currentRenderPipeline as HDRenderPipelineAsset;
            return hdrp != null && hdrp.currentPlatformRenderPipelineSettings.supportRayTracing;
        }

        /// <summary>DXR wanted (setting, not pinned off on the command line or suppressed by performance governor) and possible on this machine and quality level.</summary>
        public static bool DxrActive => LR2Settings.RayTracing && !LR2GraphicsCli.NoRayTracing && !RuntimeDxrSuppressed && !LR2.Game.ExperimentSessionRunner.PlainWorld && !HeldBySideBySide && CanUseRayTracing();

        private static readonly bool s_sideBySideRt = LR2RunFlags.HasFlag("-lr2SbsRayTracing");

        /// <summary>The side by side view draws the map twice. On a 10 GB card two ray traced pictures did not run smoothly (Saltworks
        /// 8 frames a second), so there both halves are drawn without ray tracing, from the first load of the study until the main
        /// menu loads. The setting is not touched. <c>-lr2SbsRayTracing</c> keeps ray tracing on.</summary>
        public static bool HeldBySideBySide => !s_sideBySideRt && LR2.Game.ReplayStudio.Mode == LR2.Game.ReplayStudioMode.SideBySide;

        /// <summary>Sky mode in effect: the command-line pin, else the setting (0 physical, 1 HDRI).</summary>
        public static int EffectiveSkyMode => LR2GraphicsCli.SkyOverride >= 0 ? LR2GraphicsCli.SkyOverride : LR2Settings.SkyMode;

        public static void ApplyAll()
        {
            if (LR2GraphicsCli.LegacyLighting) { ApplyLegacy(); return; }

            bool dxr = DxrActive;
            var hdrp = GraphicsSettings.currentRenderPipeline as HDRenderPipelineAsset;
            var rp = hdrp != null ? hdrp.currentPlatformRenderPipelineSettings : default;
            bool ssgiSupported = hdrp != null && rp.supportSSGI;
            bool ssrSupported = hdrp != null && rp.supportSSR;
            string qName = QualitySettings.names.Length > 0 ? QualitySettings.names[QualitySettings.GetQualityLevel()] : "?";
            // quality tier from the level's name, so it does not depend on the level order
            int tier = qName.IndexOf("Perf", StringComparison.OrdinalIgnoreCase) >= 0 ? 0
                     : qName.IndexOf("Bal", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 2;
            bool wantGi = LR2Settings.GlobalIllumination;
            bool giOn = wantGi && (dxr || ssgiSupported);
            // B258: "full" is what High Fidelity did before: eight 20 m rays per pixel for the ambient occlusion, and a reflection ray
            // at full resolution for every pixel, rough walls included. The light set keeps what can be seen (bounce light, sun
            // shadows, reflections on wet and polished surfaces at half resolution).
            bool full = (LR2GraphicsCli.RtQuality >= 0 ? LR2GraphicsCli.RtQuality : LR2Settings.RtQuality) > 0;
            bool rtGi = dxr && LR2GraphicsCli.RtPart("gi"), rtRefl = dxr && LR2GraphicsCli.RtPart("refl");
            bool rtAo = dxr && LR2GraphicsCli.RtPart("ao") && (full || LR2GraphicsCli.RtPartsPinned);
            bool rtSun = dxr && LR2Settings.RtSunShadows && LR2GraphicsCli.RtPart("sun");
            bool raster = !dxr && tier >= 1 && !RasterLookOff;
            IndirectScale = raster ? RasterIndirect : 1f;

            var volumes = FindObjectsByType<Volume>();
            for (int i = 0; i < volumes.Length; i++)
            {
                var v = volumes[i];
                if (v == null || !v.isGlobal || v.priority > 1f) continue;
                var profile = v.profile;
                if (profile == null) continue;

                if (profile.TryGet<ScreenSpaceReflection>(out var ssr))
                {
                    ssr.enabled.Override(rtRefl || ssrSupported);
                    ssr.tracing.Override(rtRefl ? RayCastingMode.RayTracing : RayCastingMode.RayMarching);
                    ssr.quality.Override(rtRefl && !full ? Mathf.Min(tier, 1) : tier);
                    ssr.layerMask.Override(full ? -1 : LR2RtPlants.ReflectionMask);
                }
                if (profile.TryGet<GlobalIllumination>(out var gi))
                {
                    gi.enable.Override(giOn);
                    gi.tracing.Override(rtGi ? RayCastingMode.RayTracing : RayCastingMode.RayMarching);
                    gi.mode.Override(RayTracingMode.Performance);
                    gi.layerMask.Override(full ? -1 : LR2RtPlants.BounceMask);
                    gi.quality.Override(tier >= 2 ? 1 : 0);   // SSGI medium on High Fidelity, low on Balanced
                    // a ray that hits right by a lamp is hundreds of times the rest; the denoiser left it as blocky gold blotches
                    // on surfaces near the eye. The clamp costs nothing.
                    float clamp = LR2RunFlags.Number("-lr2GiClamp", LR2.World.LR2LightLook.Grade ? 8f : 0f);
                    if (rtGi && clamp > 0f) (typeof(GlobalIllumination).GetField("m_ClampValue", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(gi) as MinFloatParameter)?.Override(clamp);
                }
                if (dxr)
                {
                    // B257: a bounce only sees the lamps on this list, and the list reached 10 m around the camera. In the halls the
                    // light of every lamp farther away left and entered the bounce light while the player walked.
                    if (!profile.TryGet<LightCluster>(out var cluster)) cluster = profile.Add<LightCluster>(false);
                    cluster.active = true;
                    cluster.cameraClusterRange.Override(LR2GraphicsCli.ClusterRange > 0f ? LR2GraphicsCli.ClusterRange : LampListRange);
                    // B283: which objects go into the ray tracing scene (pinned on the command line only, to measure)
                    if (LR2GraphicsCli.RtCull >= 0 || LR2GraphicsCli.RtShadowCull >= 0)
                    {
                        if (!profile.TryGet<RayTracingSettings>(out var rts)) rts = profile.Add<RayTracingSettings>(false);
                        rts.active = true;
                        if (LR2GraphicsCli.RtCull >= 0)
                        {
                            rts.cullingMode.Override((RTASCullingMode)LR2GraphicsCli.RtCull);
                            if (LR2GraphicsCli.RtCull == 1 && LR2GraphicsCli.RtCullValue > 0f) rts.cullingDistance.Override(LR2GraphicsCli.RtCullValue);
                            if (LR2GraphicsCli.RtCull == 3 && LR2GraphicsCli.RtCullValue > 0f) rts.minSolidAngle.Override(LR2GraphicsCli.RtCullValue);
                        }
                        if (LR2GraphicsCli.RtShadowCull >= 0) rts.extendShadowCulling.Override(LR2GraphicsCli.RtShadowCull > 0);
                    }
                }
                if (profile.TryGet<ScreenSpaceAmbientOcclusion>(out var ao))
                {
                    ao.rayTracing.Override(rtAo);
                    ao.quality.Override(tier);
                    if (!s_aoBase.TryGetValue(profile, out var aoBase))
                        s_aoBase[profile] = aoBase = new Vector2(ao.intensity.value, ao.directLightingStrength.value);
                    ao.intensity.Override(raster ? Mathf.Min(4f, aoBase.x * RasterAo) : aoBase.x);
                    ao.directLightingStrength.Override(raster ? Mathf.Max(aoBase.y, RasterAoDirect) : aoBase.y);
                    // under flat grey light things looked set on top of the ground: tighter and a bit stronger contact darkening
                    if (!raster && !rtAo && LR2.World.LR2LightLook.Grade && LR2.World.LR2LookDirector.IsAllowedInThisRun())
                    {
                        ao.intensity.Override(1.6f);
                        ao.radius.Override(0.8f);
                    }
                }
                if (profile.TryGet<IndirectLightingController>(out var ilc))
                {
                    if (!s_reflBase.TryGetValue(profile, out var reflBase)) s_reflBase[profile] = reflBase = ilc.reflectionLightingMultiplier.value;
                    ilc.reflectionLightingMultiplier.Override(raster ? reflBase * RasterRefl : reflBase);
                }
                if (profile.TryGet<ContactShadows>(out var cs))
                {
                    cs.enable.Override(tier >= 1);
                    cs.length.Override(raster ? RasterContactLength : 0.15f);
                    cs.opacity.Override(raster ? 0.9f : 0.75f);
                    cs.sampleCount = tier >= 2 ? 10 : 6;
                }
                if (profile.TryGet<VolumetricClouds>(out var clouds))
                {
                    clouds.numPrimarySteps.Override(tier == 0 ? 32 : tier == 1 ? 48 : 64);
                    clouds.numLightSteps.Override(tier == 0 ? 4 : tier == 1 ? 5 : 6);
                }
            }

            ApplySunShadows(rtSun);
            string sky = ApplySky(EffectiveSkyMode == 1);
            string state = $"quality {qName}, DXR {(dxr ? full ? "full" : "light" : "off")}, GI {(giOn ? (rtGi ? "ray traced" : "screen-space") : "off")}, " +
                           $"RT reflections {(rtRefl ? "on" : "off")}, RT AO {(rtAo ? "on" : "off")}, RT sun shadows {(rtSun ? "on" : "off")}, sky {sky}" +
                           (raster ? ", raster look" : "");
            if (dxr && (LR2GraphicsCli.RtCull >= 0 || LR2GraphicsCli.RtShadowCull >= 0))
                state += $", RT culling {(RTASCullingMode)Mathf.Max(0, LR2GraphicsCli.RtCull)} {LR2GraphicsCli.RtCullValue:0.##}, shadow culling {LR2GraphicsCli.RtShadowCull}";
            if (state != LastState) Debug.Log("[LR2] Lighting: " + state);   // Changed fires on every setting, log only news
            LastState = state;
        }

        /// <summary>Metres around the camera in which ray-traced bounces are lit by lamps (HDRP's default is 10). The longest hall has 26 m,
        /// and a lamp reaches up to 21 m.</summary>
        private const float LampListRange = 40f;

        /// <summary>The controller as it was before B213 (the HLI bench pins it with -lr2LegacyLighting).</summary>
        private static void ApplyLegacy()
        {
            bool enableDxr = LR2Settings.RayTracing && !LR2GraphicsCli.NoRayTracing && CanUseRayTracing();
            var volumes = FindObjectsByType<Volume>();
            for (int i = 0; i < volumes.Length; i++)
            {
                var v = volumes[i];
                if (v == null || !v.isGlobal || v.priority > 1f) continue;
                var profile = v.profile;
                if (profile == null) continue;

                if (profile.TryGet<ScreenSpaceReflection>(out var ssr))
                {
                    ssr.enabled.Override(true);
                    ssr.tracing.Override(enableDxr ? RayCastingMode.RayTracing : RayCastingMode.RayMarching);
                }
                if (profile.TryGet<GlobalIllumination>(out var gi))
                {
                    gi.enable.Override(enableDxr);
                    gi.tracing.Override(enableDxr ? RayCastingMode.RayTracing : RayCastingMode.RayMarching);
                    gi.mode.Override(RayTracingMode.Performance);
                }
                if (profile.TryGet<ScreenSpaceAmbientOcclusion>(out var ao))
                {
                    ao.rayTracing.Override(enableDxr);
                }
            }
            HdriSkyActive = false;
            LastState = $"legacy lighting, DXR {(enableDxr ? "on" : "off")}";
        }

        private static Light FindSun()
        {
            if (RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional) return RenderSettings.sun;
            Light best = null;
            foreach (var l in FindObjectsByType<Light>())
                if (l != null && l.type == LightType.Directional && l.isActiveAndEnabled && (best == null || l.intensity > best.intensity)) best = l;
            return best;
        }

        private static void ApplySunShadows(bool rayTraced)
        {
            var sun = FindSun();
            if (sun == null || !sun.TryGetComponent<HDAdditionalLightData>(out var hd)) return;
            // ray-traced shadows of a directional light go through the screen-space shadow path
            if (hd.useRayTracedShadows != rayTraced) hd.useRayTracedShadows = rayTraced;
            if (hd.useScreenSpaceShadows != rayTraced) hd.useScreenSpaceShadows = rayTraced;
            // B220: the volumes of all maps switched contact shadows on, but no light asked for them, so none was ever drawn. They close
            // the gap between a thing and its shadow map shadow; a ray traced shadow has no such gap.
            bool contact = ContactShadowsOn && !rayTraced && !s_contactOff;
            if (hd.useContactShadow.useOverride && hd.useContactShadow.@override == contact) return;
            hd.useContactShadow.useOverride = true;
            hd.useContactShadow.@override = contact;
        }

        private static bool ContactShadowsOn => !LR2RunFlags.HasFlag("-lr2NoContactShadows") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2ContactShadows") || LR2RunFlags.HasFlag("-lr2CompareAB"));
        private static bool s_contactOff;
        /// <summary>For the comparison runs: takes the sun's contact shadows away and gives them back.</summary>
        internal static void TestContactShadows(bool off) { s_contactOff = off; ApplyAll(); }

        private static Cubemap LoadCube(LR2SkyCatalog.Hdri h) => LoadCube(h, out _);

        /// <summary>The second photo of a map, for the grey weathers (LR2WeatherSky). It stays loaded with the map's own.</summary>
        internal static Cubemap LoadWeatherCube(LR2SkyCatalog.Hdri h)
        {
            if (h == null) return null;
            if (s_half != null && s_halfOf == h) return s_half;
            var big = LoadCube(h, out bool land);
            s_weather = big;
            // Soft cloud needs no 4096 px faces (about 133 MB): a copy of its second mip level on (about 33 MB) stands for it,
            // about one texel to a pixel of a 1440p picture. -lr2SkyFull keeps the whole cube.
            if (big == null || big.width <= 2048 || big.mipmapCount < 2 || LR2RunFlags.HasFlag("-lr2SkyFull")
                || (SystemInfo.copyTextureSupport & UnityEngine.Rendering.CopyTextureSupport.Basic) == 0) return big;
            var half = new Cubemap(big.width / 2, big.graphicsFormat, UnityEngine.Experimental.Rendering.TextureCreationFlags.MipChain
                | UnityEngine.Experimental.Rendering.TextureCreationFlags.DontInitializePixels, big.mipmapCount - 1)
                { name = big.name + " (half)", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear };
            half.Apply(false, true);      // no copy in main memory; the copies below go from card to card
            for (int face = 0; face < 6; face++)
                for (int mip = 0; mip < half.mipmapCount; mip++)
                    Graphics.CopyTexture(big, face, mip + 1, half, face, mip);
            var drop = new List<string>();
            foreach (var kv in s_cubes) if (kv.Value == big) drop.Add(kv.Key);
            foreach (var k in drop) s_cubes.Remove(k);
            Resources.UnloadAsset(big);
            if (s_half != null) UnityEngine.Object.Destroy(s_half);
            s_half = half;
            s_halfOf = h;
            s_weather = null;
            Debug.Log($"[LR2] Weather sky: {half.name}, {half.width} px faces, {(land ? "with land" : "no land")}");
            return half;
        }

        /// <summary>The second sky that LR2WeatherSky holds: it is not to be unloaded when the map's own sky is applied again.</summary>
        private static Cubemap s_weather, s_half;
        private static LR2SkyCatalog.Hdri s_halfOf;

        /// <summary>B323: the photo with its land when wanted and present, else the puresky photo.</summary>
        private static Cubemap LoadCube(LR2SkyCatalog.Hdri h, out bool land)
        {
            land = false;
            if (h == null) return null;
            if (LR2SkyCatalog.LandWanted && h.LandResourcePath != null)
            {
                if (!s_cubes.TryGetValue(h.landSlug, out var lc))
                {
                    lc = Resources.Load<Cubemap>(h.LandResourcePath);
                    s_cubes[h.landSlug] = lc;
                    if (lc == null) Debug.Log($"[LR2] B323 land photo {h.LandResourcePath} not present (Tools/hdri/fetch_land.py); the sky without land is used");
                }
                if (lc != null) { land = true; return lc; }
            }
            if (s_cubes.TryGetValue(h.slug, out var c) && c != null) return c;
            c = Resources.Load<Cubemap>(h.ResourcePath);
            if (c == null) Debug.LogWarning($"[LR2] Sky HDRI {h.ResourcePath} is missing (not imported as a cubemap?); keeping the physical sky");
            s_cubes[h.slug] = c;
            return c;
        }

        /// <summary>B323: a land photo's cube is about 133 MB of video memory (4096 px faces, BC6H, mips); only the one in use stays loaded.</summary>
        private static void ReleaseOtherCubes(Cubemap keep)
        {
            List<string> drop = null;
            foreach (var kv in s_cubes)
                if (kv.Value != null && kv.Value != keep && kv.Value != s_weather) (drop ??= new List<string>()).Add(kv.Key);
            if (drop == null) return;
            foreach (var k in drop)
            {
                Resources.UnloadAsset(s_cubes[k]);
                s_cubes.Remove(k);
            }
        }

        /// <summary>Switches the sky of every global volume that has a VisualEnvironment. Returns a short description.</summary>
        private static string ApplySky(bool wantHdri)
        {
            var hdri = wantHdri ? LR2SkyCatalog.ForScene(LR2.World.City.LR2City.Key(SceneManager.GetActiveScene())) : null;
            var cube = LoadCube(hdri, out bool land);
            bool useHdri = hdri != null && cube != null;
            var sun = FindSun();
            string desc = "physical";
            bool changed = false;

            var volumes = FindObjectsByType<Volume>();
            for (int i = 0; i < volumes.Length; i++)
            {
                var v = volumes[i];
                if (v == null || !v.isGlobal || v.priority > 1f) continue;
                var profile = v.profile;
                if (profile == null || !profile.TryGet<VisualEnvironment>(out var ve)) continue;
                profile.TryGet<VolumetricClouds>(out var clouds);
                if (!s_skyOriginals.TryGetValue(profile, out var orig))
                {
                    orig = new SkyOriginal
                    {
                        skyType = ve.skyType.value, cloudType = ve.cloudType.value,
                        hasClouds = clouds != null, cloudsEnabled = clouds != null && clouds.enable.value
                    };
                    s_skyOriginals[profile] = orig;
                }

                if (useHdri)
                {
                    if (!profile.TryGet<HDRISky>(out var hs)) hs = profile.Add<HDRISky>(true);
                    hs.active = true;
                    hs.hdriSky.Override(cube);
                    hs.distortionMode.Override(HDRISky.DistortionMode.None);
                    hs.enableBackplate.Override(false);
                    hs.skyIntensityMode.Override(SkyIntensityMode.Multiplier);
                    float rotation = 0f, skyLux = 4000f;
                    if (sun != null)
                    {
                        Vector3 toSun = -sun.transform.forward;
                        float lightAz = Mathf.Atan2(toSun.z, toSun.x) * Mathf.Rad2Deg;
                        // HDRP samples the cube at (world azimuth - rotation), so this puts the HDRI's sun on the light's azimuth
                        rotation = Mathf.Repeat(lightAz - hdri.sunAzimuth, 360f);
                        // the storm-free sun: WeatherSystem dims it in storms and flashes it for lightning, and scales the sky itself
                        var ws = LR2.World.WeatherSystem.Instance;
                        float sunLux = ws != null && ws.SunLight == sun && ws.BaseSunIntensity > 0f ? ws.BaseSunIntensity : sun.intensity;
                        float horizontalSun = sunLux * Mathf.Max(0.2f, toSun.y);
                        skyLux = hdri.skyToSunRatio * horizontalSun * LR2Settings.SkyBrightness;
                    }
                    hs.rotation.Override(rotation);
                    hs.multiplier.Override(Mathf.Max(0.01f, skyLux / Mathf.Max(0.05f, hdri.skyLuxAtUnit)));
                    ve.skyType.Override((int)SkyType.HDRI);
                    // the HDRI has its own fair-weather clouds; the scene's cloud layer stays on so SkyCloudMotion can close the
                    // sky over it in a storm (opacity 0 in clear weather)
                    ve.cloudType.Override(orig.cloudType);
                    if (clouds != null) clouds.enable.Override(false);
                    desc = $"HDRI {(land ? hdri.landSlug + " with land" : hdri.slug)} (rotation {rotation:F0} deg, sky {skyLux:F0} lux, x{hs.multiplier.value:F0})";
                    changed |= !HdriSkyActive;
                }
                else
                {
                    if (profile.TryGet<HDRISky>(out var hs) && ve.skyType.value == (int)SkyType.HDRI) changed = true;
                    ve.skyType.Override(orig.skyType == (int)SkyType.HDRI ? (int)SkyType.PhysicallyBased : orig.skyType);
                    ve.cloudType.Override(orig.cloudType);
                    if (clouds != null && orig.hasClouds) clouds.enable.Override(orig.cloudsEnabled);
                    if (wantHdri) desc = hdri == null ? "physical (no HDRI for this map)" : "physical (HDRI missing)";
                }
            }
            HdriSkyActive = useHdri;
            if (useHdri) ReleaseOtherCubes(cube);
            if (changed)
            {
                // realtime reflection probes rendered on load still show the old sky
                foreach (var probe in FindObjectsByType<HDProbe>())
                {
                    if (probe == null || probe.mode != ProbeSettings.Mode.Realtime) continue;
                    if (probe.realtimeMode != ProbeSettings.RealtimeMode.EveryFrame) probe.realtimeMode = ProbeSettings.RealtimeMode.OnDemand;
                    probe.RequestRenderNextUpdate();
                }
            }
            SkyChanged?.Invoke();
            return desc;
        }
    }
}
