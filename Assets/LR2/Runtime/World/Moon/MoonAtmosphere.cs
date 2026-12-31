using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Moon
{
    /// <summary>
    /// B434: Selena Base airless lighting — hard 5800 K sun, fog disabled, pitch-black starfield
    /// cubemap with very low ambient multiplier (0.025) so shadows drop dark before lamps fill them,
    /// procedural continents/clouds texture on Earth globe, and three reflection probes.
    /// </summary>
    public static class MoonAtmosphere
    {
        public const float SunElev = 16f;
        public const float SunYaw = 242f;
        public const float SunKelvin = 5800f;
        public const float SunLux = 20000f;

        private static Cubemap s_starCube;
        private static Texture2D s_earthTex;
        private static Volume s_volume;
        private static bool s_hooked;

        public static void Begin(LR2MoonHost host)
        {
            var scene = host.gameObject.scene;
            Light sun = null;
            s_volume = null;
            foreach (var g in scene.GetRootGameObjects())
            {
                foreach (var l in g.GetComponentsInChildren<Light>(true))
                    if (l.type == LightType.Directional && (l.name == "Sun" || sun == null)) sun = l;
                foreach (var v in g.GetComponentsInChildren<Volume>(true))
                    if (v.isGlobal && (v.name == "GlobalVolume" || s_volume == null)) s_volume = v;
            }
            if (sun == null || s_volume == null)
            {
                Debug.LogWarning("[LR2] MOON: missing directional sun or global volume");
                return;
            }

            sun.transform.rotation = Quaternion.Euler(SunElev, SunYaw, 0f);
            sun.useColorTemperature = true;
            sun.colorTemperature = SunKelvin;
            sun.intensity = SunLux;
            sun.shadows = LightShadows.Hard;

            var p = s_volume.profile;
            if (!p.TryGet(out Fog fog)) fog = p.Add<Fog>(false);
            fog.enabled.Override(false);
            if (p.TryGet(out HDShadowSettings sh)) sh.maxShadowDistance.Override(140f);

            EnsureStarCube();
            ApplyCustomSky();
            if (!s_hooked)
            {
                s_hooked = true;
                LR2RayTracingController.SkyChanged += ApplyCustomSky;
            }

            PaintEarth();
            if (scene.name != MoonPlan.SceneName) WallBreach.SetUpBuilt(scene);
            BuildProbes(host.transform);
            host.gameObject.AddComponent<MoonAmbience>();
        }

        public static void TearDown()
        {
            if (s_hooked)
            {
                LR2RayTracingController.SkyChanged -= ApplyCustomSky;
                s_hooked = false;
            }
            if (Application.isPlaying)
            {
                if (s_starCube != null) Object.Destroy(s_starCube);
                if (s_earthTex != null) Object.Destroy(s_earthTex);
            }
            s_starCube = null;
            s_earthTex = null;
            s_volume = null;
        }

        private static void ApplyCustomSky()
        {
            if (s_volume == null || s_starCube == null) return;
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
            hs.hdriSky.Override(s_starCube);
            hs.skyIntensityMode.Override(SkyIntensityMode.Multiplier);
            hs.multiplier.Override(0.025f);
        }

        private static void EnsureStarCube()
        {
            if (s_starCube != null) return;
            const int size = 128;
            s_starCube = new Cubemap(size, TextureFormat.RGBAHalf, true)
            {
                name = "MoonStarfieldSky",
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            var rng = new System.Random(4340);
            var px = new Color[size * size];
            for (int f = 0; f < 6; f++)
            {
                for (int i = 0; i < px.Length; i++) px[i] = new Color(0.004f, 0.005f, 0.008f, 1f);
                int stars = 140;
                for (int s = 0; s < stars; s++)
                {
                    int sx = rng.Next(size), sy = rng.Next(size);
                    float mag = Mathf.Pow((float)rng.NextDouble(), 3.2f) * 3.5f + 0.35f;
                    float tint = (float)rng.NextDouble();
                    Color sc = Color.Lerp(new Color(0.82f, 0.90f, 1f), new Color(1f, 0.94f, 0.80f), tint) * mag;
                    px[sy * size + sx] = sc;
                }
                s_starCube.SetPixels(px, (CubemapFace)f);
            }
            s_starCube.Apply(true, true);
        }

        private static void PaintEarth()
        {
            var er = MoonTerrain.EarthRenderer;
            if (er == null || er.sharedMaterial == null) return;
            if (s_earthTex == null)
            {
                const int w = 256, h = 128;
                s_earthTex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "EarthMarble", hideFlags = HideFlags.DontSave };
                var px = new Color[w * h];
                Vector3 sunDir = (Quaternion.Euler(SunElev, SunYaw, 0f) * Vector3.back).normalized;
                for (int y = 0; y < h; y++)
                {
                    float vf = y / (float)(h - 1);
                    float phi = (1f - vf) * Mathf.PI;
                    float polar = Mathf.Abs(vf - 0.5f) * 2f;
                    for (int x = 0; x < w; x++)
                    {
                        float uf = x / (float)(w - 1);
                        float theta = uf * Mathf.PI * 2f;
                        Vector3 n = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
                        float cont = Mathf.PerlinNoise(uf * 5.2f + 1.4f, vf * 2.8f + 0.7f);
                        float clouds = Mathf.PerlinNoise(uf * 9.5f + 6.2f, vf * 5.5f + 2.1f);
                        Color ocean = new Color(0.05f, 0.16f, 0.42f);
                        Color land = Color.Lerp(new Color(0.16f, 0.34f, 0.18f), new Color(0.62f, 0.54f, 0.38f), Mathf.Clamp01((cont - 0.5f) * 3f));
                        Color surf = polar > 0.84f ? new Color(0.88f, 0.92f, 0.96f) : (cont > 0.52f ? land : ocean);
                        float cl = Mathf.SmoothStep(0.50f, 0.78f, clouds);
                        surf = Color.Lerp(surf, Color.white, cl * 0.78f);
                        // Crisp sunlight terminator matching the lunar sun direction
                        float lit = Mathf.SmoothStep(-0.08f, 0.14f, Vector3.Dot(n, sunDir));
                        px[y * w + x] = surf * Mathf.Lerp(0.03f, 1.0f, lit);
                    }
                }
                s_earthTex.SetPixels(px);
                s_earthTex.Apply(true, true);
            }
            var mat = er.sharedMaterial;
            if (mat.HasProperty("_BaseColorMap")) mat.SetTexture("_BaseColorMap", s_earthTex);
            if (mat.HasProperty("_EmissiveColorMap"))
            {
                mat.EnableKeyword("_EMISSIVE_COLOR_MAP");
                mat.SetTexture("_EmissiveColorMap", s_earthTex);
                mat.SetColor("_EmissiveColor", Color.white * 1.4f);
            }
        }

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
            Make("MoonProbe_Exterior", new Vector3(0f, 8f, 0f), new Vector3(104f, 40f, 94f), 100);
            Make("MoonProbe_Atrium", new Vector3(0f, 4.2f, 0f), new Vector3(22f, 10f, 22f), 200);
            Make("MoonProbe_Hangar", new Vector3(MoonPlan.HangarCenterX, 4.2f, 0f), new Vector3(22f, 11f, 32f), 200);
        }
    }
}
