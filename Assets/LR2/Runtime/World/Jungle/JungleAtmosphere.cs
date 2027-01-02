using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Warm humid tropical lighting, low-lying river mist (<see cref="LocalVolumetricFog"/>), light shafts from the volumetric light
    /// (<see cref="LR2SunShafts"/>), ground haze, and rain/thunder <see cref="WeatherSystem"/> setup.
    /// </summary>
    public static class JungleAtmosphere
    {
        // after rain: a low warm sun through a gap in the clouds, long shadows
        private const float SunUp = 23f, SunYaw = 62f, SunKelvin = 4100f, SunLux = 15000f;   // at 68000 sunlit leaves were eight times too bright for an eye set to the shade: a white slope

        public static void Begin(LR2JungleHost host)
        {
            var scene = host.gameObject.scene;
            Light sun = null;
            Volume volume = null;
            bool hasWeather = false;
            WeatherSystem weather = null;
            foreach (var g in scene.GetRootGameObjects())
            {
                foreach (var l in g.GetComponentsInChildren<Light>(true)) if (l.type == LightType.Directional && l.name == "Sun") sun = l;
                foreach (var v in g.GetComponentsInChildren<Volume>(true)) if (v.isGlobal && v.name == "GlobalVolume") volume = v;
                if (g.GetComponentInChildren<WeatherSystem>(true) is WeatherSystem ws0 && ws0 != null) { hasWeather = true; weather = ws0; }
            }
            if (sun == null || volume == null) { Debug.LogWarning("[LR2] JUNGLE: no sun or volume found"); return; }

            sun.transform.rotation = Quaternion.Euler(SunUp, SunYaw, 0f);
            sun.useColorTemperature = true;
            sun.colorTemperature = SunKelvin;
            sun.intensity = LR2.Core.LR2RunFlags.Number("-lr2JungleSun", SunLux);
            if (weather != null) weather.SetBaseSun(sun.intensity);

            var p = volume.profile;
            if (!p.TryGet(out Fog fog)) fog = p.Add<Fog>(false);
            fog.enabled.Override(true);
            fog.meanFreePath.Override(430f);
            fog.baseHeight.Override(-0.5f);
            fog.maximumHeight.Override(42f);
            fog.enableVolumetricFog.Override(true);
            fog.albedo.Override(new Color(0.80f, 0.74f, 0.60f));
            fog.anisotropy.Override(0.52f);
            fog.depthExtent.Override(190f);
            // the eye may not open so far in the shade that the sunlit forest turns white
            if (p.TryGet(out Exposure exposure))
            {
                Debug.Log($"[LR2] JUNGLE exposure {exposure.mode.value} {exposure.limitMin.value}..{exposure.limitMax.value} comp {exposure.compensation.value}");
                exposure.limitMin.Override(Mathf.Max(exposure.limitMin.value, Mathf.Min(9.3f, exposure.limitMax.value - 1.5f)));
                exposure.compensation.Override(exposure.compensation.value - 0.1f);
            }
            if (p.TryGet(out HDShadowSettings shadows)) shadows.maxShadowDistance.Override(120f);

            if (!hasWeather)
            {
                var go = new GameObject("Weather (Jungle)");
                go.SetActive(false);
                go.transform.SetParent(host.transform, false);
                var ws = go.AddComponent<WeatherSystem>();
                ws.sun = sun;
                ws.globalVolume = volume;
                ws.startPreset = 0; // clear: the rain has just stopped, the ground is still wet
                ws.randomStart = false;
                ws.dynamicCycle = false;       // a match on the baked map has its own arc; F7 calls the storm
                go.SetActive(true);
            }
            LR2RayTracingController.ApplyAll();
            LR2SunShafts.Ensure();
            LR2GroundHaze.Ensure();
            if (!LR2Jungle.Baked(scene)) WallBreach.SetUpBuilt(scene);

            var air = host.gameObject.AddComponent<JungleAir>();
            air.Build();
            host.gameObject.AddComponent<JungleAmbience>();
        }

        private sealed class JungleAir : MonoBehaviour
        {
            private Texture3D _noise;
            private float _nextProbe;
            private HDAdditionalReflectionData _probe;

            public void Build()
            {
                _noise = Noise(32);
                // Low-lying warm mist banks hugging the river basin
                Bank("RiverMist_C", new Vector3(-1.5f, 0.3f, 0f), new Vector3(17f, 2.1f, 96f), 26f, new Color(0.80f, 0.81f, 0.74f), new Vector3(3.2f, 1f, 9f), new Vector3(0.008f, 0f, 0.016f));
                Bank("RiverMist_Fall", new Vector3(JunglePlan.RiverX(46f), 1.1f, 45.5f), new Vector3(16f, 4.5f, 9f), 9f, new Color(0.88f, 0.9f, 0.86f), new Vector3(2f, 1.5f, 1.5f), new Vector3(0.02f, 0.05f, 0f));
                // steam rising off the wet ground where the sun has come through
                Bank("Steam_W", new Vector3(-22f, 1.7f, -22f), new Vector3(30f, 1.6f, 22f), 24f, new Color(0.84f, 0.82f, 0.72f), new Vector3(5f, 1f, 4f), new Vector3(0.012f, 0.03f, 0.006f));
                Bank("Steam_E", new Vector3(13f, 0.9f, 8f), new Vector3(14f, 1.6f, 48f), 25f, new Color(0.84f, 0.82f, 0.72f), new Vector3(3f, 1f, 9f), new Vector3(0.012f, 0.03f, 0.006f));

                foreach (var g in gameObject.scene.GetRootGameObjects())
                    foreach (var pr in g.GetComponentsInChildren<HDAdditionalReflectionData>(true)) if (_probe == null && pr.isActiveAndEnabled) _probe = pr;
                if (_probe != null)
                {
                    _probe.transform.position = new Vector3(0f, 6f, 0f);
                    _probe.influenceVolume.shape = InfluenceShape.Box;
                    _probe.influenceVolume.boxSize = new Vector3(100f, 36f, 100f);
                    _probe.RequestRenderNextUpdate();
                }
            }

            private void Bank(string name, Vector3 centre, Vector3 size, float path, Color colour, Vector3 tiling, Vector3 scroll)
            {
                var go = new GameObject(name);
                go.SetActive(false);
                go.transform.SetParent(transform, false);
                go.transform.position = centre;
                var fog = go.AddComponent<LocalVolumetricFog>();
                fog.parameters = new LocalVolumetricFogArtistParameters(colour, path, 0.4f)
                {
                    size = size, volumeMask = _noise, textureTiling = tiling, textureScrollingSpeed = scroll,
                    positiveFade = new Vector3(0.28f, 0.45f, 0.22f), negativeFade = new Vector3(0.28f, 0.15f, 0.22f),
                    distanceFadeStart = 180f, distanceFadeEnd = 240f,
                    blendingMode = LocalVolumetricFogBlendingMode.Additive, falloffMode = LocalVolumetricFogFalloffMode.Linear
                };
                go.SetActive(true);
            }

            private void Update()
            {
                if (_probe != null && Time.time >= _nextProbe)
                {
                    _nextProbe = Time.time + 12f;
                    _probe.RequestRenderNextUpdate();
                }
            }

            private void OnDestroy()
            {
                if (_noise != null) Destroy(_noise);
            }

            private static Texture3D Noise(int n)
            {
                var rng = new System.Random(431);
                var lat = new float[8 * 8 * 8];
                for (int i = 0; i < lat.Length; i++) lat[i] = (float)rng.NextDouble();
                var px = new Color32[n * n * n];
                for (int z = 0; z < n; z++)
                    for (int y = 0; y < n; y++)
                        for (int x = 0; x < n; x++)
                        {
                            float v = 0.6f * Val(lat, x * 4f / n, y * 4f / n, z * 4f / n, 4) + 0.4f * Val(lat, x * 8f / n, y * 8f / n, z * 8f / n, 8);
                            byte a = (byte)(255f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 0.72f, v)));
                            px[x + n * (y + n * z)] = new Color32(255, 255, 255, a);
                        }
                var t = new Texture3D(n, n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "LR2 jungle mist" };
                t.SetPixels32(px);
                t.Apply(false, true);
                return t;
            }

            private static float Val(float[] lat, float x, float y, float z, int w)
            {
                int ix = (int)x, iy = (int)y, iz = (int)z;
                float fx = x - ix, fy = y - iy, fz = z - iz;
                fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
                float A(int i, int j, int k) => lat[(i % w) + 8 * ((j % w) + 8 * (k % w))];
                return Mathf.Lerp(
                    Mathf.Lerp(Mathf.Lerp(A(ix, iy, iz), A(ix + 1, iy, iz), fx), Mathf.Lerp(A(ix, iy + 1, iz), A(ix + 1, iy + 1, iz), fx), fy),
                    Mathf.Lerp(Mathf.Lerp(A(ix, iy, iz + 1), A(ix + 1, iy, iz + 1), fx), Mathf.Lerp(A(ix, iy + 1, iz + 1), A(ix + 1, iy + 1, iz + 1), fx), fy), fz);
            }
        }
    }
}
