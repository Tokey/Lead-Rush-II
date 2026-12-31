using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Warm humid tropical lighting, low-lying river mist (<see cref="LocalVolumetricFog"/>), subtle canopy light shafts
    /// (alongside <see cref="LR2SunShafts"/>), ground haze, and rain/thunder <see cref="WeatherSystem"/> setup.
    /// </summary>
    public static class JungleAtmosphere
    {
        private const float SunUp = 28f, SunYaw = 62f, SunKelvin = 4400f, SunLux = 42000f;

        public static void Begin(LR2JungleHost host)
        {
            var scene = host.gameObject.scene;
            Light sun = null;
            Volume volume = null;
            bool hasWeather = false;
            foreach (var g in scene.GetRootGameObjects())
            {
                foreach (var l in g.GetComponentsInChildren<Light>(true)) if (l.type == LightType.Directional && l.name == "Sun") sun = l;
                foreach (var v in g.GetComponentsInChildren<Volume>(true)) if (v.isGlobal && v.name == "GlobalVolume") volume = v;
                if (g.GetComponentInChildren<WeatherSystem>(true) != null) hasWeather = true;
            }
            if (sun == null || volume == null) { Debug.LogWarning("[LR2] JUNGLE: no sun or volume found"); return; }

            sun.transform.rotation = Quaternion.Euler(SunUp, SunYaw, 0f);
            sun.useColorTemperature = true;
            sun.colorTemperature = SunKelvin;
            sun.intensity = SunLux;

            var p = volume.profile;
            if (!p.TryGet(out Fog fog)) fog = p.Add<Fog>(false);
            fog.enabled.Override(true);
            fog.meanFreePath.Override(165f);
            fog.baseHeight.Override(-0.5f);
            fog.maximumHeight.Override(42f);
            fog.enableVolumetricFog.Override(true);
            fog.albedo.Override(new Color(0.76f, 0.78f, 0.70f));
            fog.anisotropy.Override(0.58f);
            fog.depthExtent.Override(190f);
            if (p.TryGet(out HDShadowSettings shadows)) shadows.maxShadowDistance.Override(120f);

            if (!hasWeather)
            {
                var go = new GameObject("Weather (Jungle)");
                go.SetActive(false);
                go.transform.SetParent(host.transform, false);
                var ws = go.AddComponent<WeatherSystem>();
                ws.sun = sun;
                ws.globalVolume = volume;
                ws.startPreset = 2; // Drizzle
                ws.randomStart = false;
                ws.dynamicCycle = true;
                go.SetActive(true);
            }
            LR2RayTracingController.ApplyAll();
            LR2SunShafts.Ensure();
            LR2GroundHaze.Ensure();
            if (scene.name != JunglePlan.SceneName) WallBreach.SetUpBuilt(scene);

            var air = host.gameObject.AddComponent<JungleAir>();
            air.Build(sun.transform.forward);
            host.gameObject.AddComponent<JungleAmbience>();
        }

        private sealed class JungleAir : MonoBehaviour
        {
            private Texture3D _noise;
            private readonly List<MeshRenderer> _shafts = new List<MeshRenderer>(6);
            private Material _shaftMat;
            private float _nextProbe;
            private HDAdditionalReflectionData _probe;

            public void Build(Vector3 sunFwd)
            {
                _noise = Noise(32);
                // Low-lying warm mist banks hugging the river basin
                Bank("RiverMist_C", new Vector3(-1.5f, 1.1f, 0f), new Vector3(24f, 3.2f, 92f), 26f, new Color(0.74f, 0.76f, 0.68f), new Vector3(3.2f, 1f, 4.5f), new Vector3(0.008f, 0f, 0.004f));
                Bank("RiverMist_W", new Vector3(-22f, 2.0f, 8f), new Vector3(26f, 2.8f, 44f), 38f, new Color(0.72f, 0.75f, 0.66f), new Vector3(2.8f, 1f, 2.8f), new Vector3(0.005f, 0f, 0.003f));

                // Subtle canopy sun-shaft cards (fade smoothly when raining or close)
                var sh = Shader.Find("LR2/ParticleUnlit");
                if (sh != null)
                {
                    _shaftMat = new Material(sh) { name = "M_Jungle_Shaft", hideFlags = HideFlags.DontSave };
                    _shaftMat.SetColor("_BaseColor", new Color(1f, 0.88f, 0.64f, 0.055f));
                    _shaftMat.SetFloat("_Intensity", 0.55f);
                    Vector3[] gaps =
                    {
                        new Vector3(-25f, 7f, 6f), new Vector3(-20f, 6.5f, 14f), new Vector3(-6f, 5.5f, -14f),
                        new Vector3(4f, 5.5f, 10f), new Vector3(-12f, 6f, -3f), new Vector3(16f, 6.5f, -4f),
                    };
                    var quad = ShaftQuad();
                    for (int i = 0; i < gaps.Length; i++)
                    {
                        var g = new GameObject("CanopyShaft_" + i);
                        g.transform.SetParent(transform, false);
                        g.transform.SetPositionAndRotation(gaps[i], Quaternion.LookRotation(sunFwd) * Quaternion.Euler(78f, i * 33f, 0f));
                        g.transform.localScale = new Vector3(2.4f, 11f, 1f);
                        g.AddComponent<MeshFilter>().sharedMesh = quad;
                        var r = g.AddComponent<MeshRenderer>();
                        r.sharedMaterial = _shaftMat;
                        r.shadowCastingMode = ShadowCastingMode.Off;
                        r.receiveShadows = false;
                        _shafts.Add(r);
                    }
                }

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
                if (_shaftMat != null)
                {
                    float rain = WeatherSystem.Instance != null ? WeatherSystem.Instance.EffectiveRain : 0f;
                    float vis = Mathf.Clamp01(1f - rain * 1.4f);
                    _shaftMat.SetColor("_BaseColor", new Color(1f, 0.88f, 0.64f, 0.055f * vis));
                    for (int i = 0; i < _shafts.Count; i++) if (_shafts[i] != null) _shafts[i].enabled = vis > 0.04f;
                }
                if (_probe != null && Time.time >= _nextProbe)
                {
                    _nextProbe = Time.time + 12f;
                    _probe.RequestRenderNextUpdate();
                }
            }

            private void OnDestroy()
            {
                if (_noise != null) Destroy(_noise);
                if (_shaftMat != null) Destroy(_shaftMat);
            }

            private static Mesh ShaftQuad()
            {
                var m = new Mesh { name = "JungleShaftQuad" };
                m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
                m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
                m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                m.RecalculateNormals();
                return m;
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
