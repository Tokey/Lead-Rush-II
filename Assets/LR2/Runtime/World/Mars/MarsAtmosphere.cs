using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Mars
{
    /// <summary>
    /// B433: evening Martian lighting, volumetric rust-dust fog, procedural dusty butterscotch sky cubemap,
    /// and reflection probes. Subscribes to <see cref="LR2RayTracingController.SkyChanged"/> so our custom
    /// HDRI cubemap is preserved when ray tracing refreshes the sky.
    /// </summary>
    public static class MarsAtmosphere
    {
        public const float SunElev = 11f;
        public const float SunYaw = 292f;
        public const float SunKelvin = 5200f;
        public const float SunLux = 24000f;
        public const float BaseFogMfp = 145f;

        private static Cubemap s_skyCube;
        private static Volume s_volume;
        private static Light s_sun;
        private static Fog s_fog;
        private static bool s_hooked;

        public static Light Sun => s_sun;
        public static Fog VolumeFog => s_fog;

        public static void Begin(LR2MarsHost host)
        {
            var scene = host.gameObject.scene;
            s_sun = null;
            s_volume = null;
            foreach (var g in scene.GetRootGameObjects())
            {
                foreach (var l in g.GetComponentsInChildren<Light>(true))
                    if (l.type == LightType.Directional && (l.name == "Sun" || s_sun == null)) s_sun = l;
                foreach (var v in g.GetComponentsInChildren<Volume>(true))
                    if (v.isGlobal && (v.name == "GlobalVolume" || s_volume == null)) s_volume = v;
            }
            if (s_sun == null || s_volume == null)
            {
                Debug.LogWarning("[LR2] MARS: missing directional sun or global volume");
                return;
            }

            s_sun.transform.rotation = Quaternion.Euler(SunElev, SunYaw, 0f);
            s_sun.useColorTemperature = true;
            s_sun.colorTemperature = SunKelvin;
            s_sun.intensity = SunLux;
            s_sun.shadows = LightShadows.Soft;

            var p = s_volume.profile;
            if (!p.TryGet(out s_fog)) s_fog = p.Add<Fog>(false);
            s_fog.enabled.Override(true);
            s_fog.meanFreePath.Override(BaseFogMfp);
            s_fog.baseHeight.Override(-3f);
            s_fog.maximumHeight.Override(85f);
            s_fog.enableVolumetricFog.Override(true);
            s_fog.albedo.Override(new Color(0.80f, 0.66f, 0.54f));
            s_fog.anisotropy.Override(0.62f);
            s_fog.depthExtent.Override(200f);
            if (p.TryGet(out HDShadowSettings sh)) sh.maxShadowDistance.Override(130f);

            EnsureSkyCube();
            ApplyCustomSky();
            if (!s_hooked)
            {
                s_hooked = true;
                LR2RayTracingController.SkyChanged += ApplyCustomSky;
            }

            if (scene.name != MarsPlan.SceneName) WallBreach.SetUpBuilt(scene);
            BuildProbes(host.transform);
            host.gameObject.AddComponent<MarsStorm>();
            host.gameObject.AddComponent<MarsAmbience>();
        }

        public static void TearDown()
        {
            if (s_hooked)
            {
                LR2RayTracingController.SkyChanged -= ApplyCustomSky;
                s_hooked = false;
            }
            if (s_skyCube != null && Application.isPlaying) Object.Destroy(s_skyCube);
            s_skyCube = null;
            s_volume = null;
            s_sun = null;
            s_fog = null;
        }

        private static void ApplyCustomSky()
        {
            if (s_volume == null || s_skyCube == null) return;
            var p = s_volume.profile;
            if (p == null) return;
            if (!p.TryGet(out VisualEnvironment ve)) ve = p.Add<VisualEnvironment>(true);
            if (!p.TryGet(out HDRISky hs)) hs = p.Add<HDRISky>(true);
            ve.skyType.Override((int)SkyType.HDRI);
            // no water clouds here: the trial map's own cloud layers off
            foreach (var root in s_volume.gameObject.scene.GetRootGameObjects())
            {
                foreach (var drift in root.GetComponentsInChildren<SkyCloudMotion>(true)) drift.enabled = false;
                foreach (var v in root.GetComponentsInChildren<Volume>(true))
                {
                    var q = v.profile;
                    if (q == null) continue;
                    if (q.TryGet(out CloudLayer layer)) layer.active = false;
                    if (q.TryGet(out VolumetricClouds puffs)) { puffs.enable.Override(false); puffs.active = true; }
                }
            }
            ve.cloudType.Override(0);
            hs.active = true;
            hs.hdriSky.Override(s_skyCube);
            hs.skyIntensityMode.Override(SkyIntensityMode.Multiplier);
            hs.multiplier.Override(1.15f);
        }

        private static void EnsureSkyCube()
        {
            if (s_skyCube != null) return;
            const int size = 128;
            s_skyCube = new Cubemap(size, TextureFormat.RGBAHalf, true)
            {
                name = "MarsDustSky",
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            Vector3 sunDir = Quaternion.Euler(SunElev, SunYaw, 0f) * Vector3.back;
            Color zenith = new Color(0.40f, 0.31f, 0.24f);
            Color mid = new Color(0.60f, 0.46f, 0.34f);
            Color horizon = new Color(0.74f, 0.57f, 0.42f);
            Color ground = new Color(0.26f, 0.17f, 0.12f);

            var px = new Color[size * size];
            for (int f = 0; f < 6; f++)
            {
                var face = (CubemapFace)f;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) / size * 2f - 1f;
                        float v = (y + 0.5f) / size * 2f - 1f;
                        Vector3 d = FaceDir(face, u, v).normalized;
                        Color c;
                        if (d.y >= 0f)
                        {
                            float h = Mathf.Pow(d.y, 0.45f);
                            c = d.y < 0.32f ? Color.Lerp(horizon, mid, d.y / 0.32f) : Color.Lerp(mid, zenith, (h - 0.58f) / 0.42f);
                            float dot = Mathf.Max(0f, Vector3.Dot(d, sunDir));
                            // Soft dusty solar aureole (classic butterscotch-to-cool halo feel)
                            c += new Color(0.80f, 0.84f, 0.92f) * (Mathf.Pow(dot, 12f) * 0.65f + Mathf.Pow(dot, 220f) * 2.2f);
                        }
                        else
                        {
                            c = Color.Lerp(horizon, ground, Mathf.Clamp01(-d.y * 2.6f));
                        }
                        px[y * size + x] = c;
                    }
                s_skyCube.SetPixels(px, face);
            }
            s_skyCube.Apply(true, true);
        }

        private static Vector3 FaceDir(CubemapFace f, float u, float v) => f switch
        {
            CubemapFace.PositiveX => new(1f, -v, -u),
            CubemapFace.NegativeX => new(-1f, -v, u),
            CubemapFace.PositiveY => new(u, 1f, v),
            CubemapFace.NegativeY => new(u, -1f, -v),
            CubemapFace.PositiveZ => new(u, -v, 1f),
            _ => new(-u, -v, -1f),
        };

        private static void BuildProbes(Transform parent)
        {
            void Make(string name, Vector3 pos, Vector3 size, int imp)
            {
                var go = new GameObject(name);
                go.SetActive(false);
                go.transform.SetParent(parent, false);
                go.transform.position = pos;
                go.AddComponent<ReflectionProbe>();
                var hd = go.GetComponent<HDAdditionalReflectionData>() ?? go.AddComponent<HDAdditionalReflectionData>();
                hd.mode = ProbeSettings.Mode.Realtime;
                hd.realtimeMode = ProbeSettings.RealtimeMode.OnDemand;
                hd.importance = imp;
                hd.influenceVolume.shape = InfluenceShape.Box;
                hd.influenceVolume.boxSize = size;
                go.SetActive(true);
                hd.RequestRenderNextUpdate();
            }
            Make("MarsProbe_Exterior", new Vector3(0f, 8f, 0f), new Vector3(100f, 45f, 96f), 100);
            Make("MarsProbe_Greenhouse", new Vector3(-26f, MarsPlan.GreenhouseFloor + 2.4f, 0f), new Vector3(16f, 7f, 26f), 200);
        }
    }
}
