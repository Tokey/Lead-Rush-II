using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Desert
{
    /// <summary>
    /// Desert sandstorm weather, distant-only heat shimmer (<c>LR2/HeatShimmer</c>), and radio mast auxiliary boom drop event.
    /// <see cref="Through"/> returns 1f instantly when inactive or on other maps; at peak storm it attenuates bot sight
    /// identically to human vision (~20 m visibility). Zero per-frame allocations.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class DesertSandstorm : MonoBehaviour
    {
        public static float Strength { get; private set; }
        public static float WindBoost { get; private set; }
        /// <summary>Thin dust before and after the storm, 0 to 0.45.</summary>
        public static float Haze { get; private set; }

        private static bool s_active;
        /// <summary>The desert map is up.</summary>
        public static bool Active => s_active;
        /// <summary>The bright sand throws a blast's light back twice as hard as other ground: its flashes are held down here.</summary>
        public static float BlastGlare => s_active ? 0.4f : 1f;
        private Fog _fog;
        private float _baseMfp = 240f, _baseFar = 450f;
        private Color _baseAlbedo = new Color(0.86f, 0.77f, 0.62f);
        private readonly Color _sandAlbedo = new Color(0.76f, 0.61f, 0.41f);
        private Texture3D _noise;
        private readonly List<LocalVolumetricFog> _banks = new List<LocalVolumetricFog>(2);
        private readonly List<MeshRenderer> _shimmers = new List<MeshRenderer>(6);
        private readonly List<Material> _shimmerMats = new List<Material>(6);
        private float _forced = -1f, _stormAt = -1f, _boomAt = -1f, _share = -1f;
        private Light _sun;
        private float _sunLux, _sunKelvin;
        private LocalVolumetricFog _front;
        private float[] _list;      // -lr2DesertWeatherList "0.3,0.47": one share for each five seconds of test views
        private bool _boomWarn, _boomDone;
        private NavMeshObstacle _boomObs;
        private Vector3 _boomStartPos;
        private Quaternion _boomStartRot;

        public static void ResetStatic()
        {
            s_active = false;
            Strength = 0f;
            Haze = 0f;
            WindBoost = 0f;
        }

        /// <summary>Hooked from <c>LR2DustSim.Through</c>. Returns 1f outside Desert sandstorm.</summary>
        public static float Through(Vector3 a, Vector3 b)
        {
            if (!s_active || Strength < 0.04f) return 1f;
            // At peak Strength = 1, optical density k = 0.106 /m -> exp(-0.106 * 20 m) = 0.12 (LR2DustPlan.BotsSee)
            float dist = Vector3.Distance(a, b);
            float k = Strength * 0.106f;
            return Mathf.Exp(-k * dist);
        }

        public void Setup(Volume volume)
        {
            s_active = true;
            if (volume != null && volume.profile != null && volume.profile.TryGet(out _fog))
            {
                _baseMfp = _fog.meanFreePath.value;
                _baseFar = _fog.maxFogDistance.value;
                _baseAlbedo = _fog.albedo.value;
            }
            _forced = LR2RunFlags.Number("-lr2DesertStorm", -1f);
            _stormAt = LR2RunFlags.Number("-lr2DesertStormAt", -1f);
            _boomAt = LR2RunFlags.Number("-lr2DesertBoomAt", -1f);
            _share = LR2RunFlags.Number("-lr2DesertWeather", -1f);
            string list = LR2RunFlags.Text("-lr2DesertWeatherList", "");
            if (list.Length > 0) _list = System.Array.ConvertAll(list.Split(','), s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
            foreach (var g in gameObject.scene.GetRootGameObjects())
                foreach (var l in g.GetComponentsInChildren<Light>(true)) if (l.type == LightType.Directional && l.name == "Sun") _sun = l;
            if (_sun != null) { _sunLux = _sun.intensity; _sunKelvin = _sun.colorTemperature; }

            if (DesertOilField.MastBoom != null)
            {
                _boomStartPos = DesertOilField.MastBoom.position;
                _boomStartRot = DesertOilField.MastBoom.rotation;
                _boomObs = DesertOilField.MastBoom.gameObject.AddComponent<NavMeshObstacle>();
                _boomObs.carving = true;
                _boomObs.size = Vector3.one;
                _boomObs.enabled = false;
            }

            BuildSandBanks();
            BuildDistantHeatShimmer();
            BuildFront();
        }

        private void BuildSandBanks()
        {
            _noise = Noise(32);
            Vector3[] centers = { new Vector3(0f, 5f, 0f), new Vector3(12f, 8f, 15f) };
            for (int i = 0; i < centers.Length; i++)
            {
                var go = new GameObject("SandBank_" + i);
                go.SetActive(false);
                go.transform.SetParent(transform, false);
                go.transform.position = centers[i];
                var fog = go.AddComponent<LocalVolumetricFog>();
                fog.parameters = new LocalVolumetricFogArtistParameters(_sandAlbedo, 400f, 0.3f)
                {
                    size = new Vector3(135f, 22f, 135f), volumeMask = _noise,
                    textureTiling = new Vector3(3f, 1.5f, 3f), textureScrollingSpeed = new Vector3(0.08f + i * 0.04f, 0f, 0.03f),
                    positiveFade = new Vector3(0.25f, 0.35f, 0.25f), negativeFade = new Vector3(0.25f, 0.1f, 0.25f),
                    distanceFadeStart = 120f, distanceFadeEnd = 160f,
                    blendingMode = LocalVolumetricFogBlendingMode.Additive, falloffMode = LocalVolumetricFogFalloffMode.Linear
                };
                go.SetActive(true);
                _banks.Add(fog);
            }
        }

        /// <summary>The wall of sand that is seen coming: a tall, thick bank that rolls in from the west.</summary>
        private void BuildFront()
        {
            var go = new GameObject("SandFront");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            _front = go.AddComponent<LocalVolumetricFog>();
            _front.parameters = new LocalVolumetricFogArtistParameters(new Color(0.66f, 0.47f, 0.28f), 400f, 0.2f)
            {
                size = new Vector3(46f, 40f, 260f), volumeMask = _noise,
                textureTiling = new Vector3(1.4f, 1.2f, 7f), textureScrollingSpeed = new Vector3(0.05f, 0.1f, 0.02f),
                positiveFade = new Vector3(0.2f, 0.4f, 0.1f), negativeFade = new Vector3(0.4f, 0.05f, 0.1f),
                distanceFadeStart = 300f, distanceFadeEnd = 340f,
                blendingMode = LocalVolumetricFogBlendingMode.Additive, falloffMode = LocalVolumetricFogFalloffMode.Linear
            };
        }

        /// <summary>Heat shimmer placed ONLY far away (48..135 m); smoothly fades to 0 when camera is &lt; 40 m or during sandstorm.</summary>
        private void BuildDistantHeatShimmer()
        {
            var lib = LR2FxLibrary.Instance;
            Material src = lib != null ? lib.heatHaze : null;
            if (src == null) return;
            Vector3[] places =
            {
                new Vector3(26f, 2.2f, 64f), new Vector3(26f, 2.2f, -66f),
                new Vector3(-72f, 3.4f, 24f), new Vector3(-68f, 3.2f, -34f),
                new Vector3(84f, 3.5f, 12f), new Vector3(0f, 3.0f, 92f),
            };
            var quad = QuadMesh();
            for (int i = 0; i < places.Length; i++)
            {
                var mat = new Material(src) { name = "M_Desert_FarShimmer_" + i, hideFlags = HideFlags.DontSave };
                mat.SetFloat("_Strength", 0f);
                mat.SetFloat("_Bend", 0.008f);
                mat.SetFloat("_MaxBendPx", 3.0f);
                mat.SetFloat("_Radial", 1f);
                var go = new GameObject("FarHeatShimmer_" + i);
                go.transform.SetParent(transform, false);
                go.transform.position = places[i];
                go.transform.localScale = new Vector3(28f, 6.5f, 1f);
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                _shimmers.Add(mr);
                _shimmerMats.Add(mat);
            }
        }

        private void LateUpdate()
        {
            var m = MatchManager.Instance;
            float elapsed = m != null ? m.ElapsedPlayingSeconds : Time.timeSinceLevelLoad;
            float total = m != null && m.Settings != null && m.Settings.timeLimitSeconds > 10f ? m.Settings.timeLimitSeconds : 600f;

            if (_list != null) _share = _list[Mathf.Clamp((int)((Time.timeSinceLevelLoad - 8.5f) / 5f), 0, _list.Length - 1)];
            float share = _share >= 0f ? _share : elapsed / total;
            DesertWeather.At(share, out float haze, out float storm);
            if (_forced >= 0f) { storm = Mathf.Clamp01(_forced); haze = 0f; }
            else if (_stormAt >= 0f) { storm = Mathf.Clamp01((elapsed - _stormAt) / 12f); haze = 0f; }
            Strength = storm;
            Haze = haze;
            WindBoost = Mathf.Max(haze * 0.7f, Strength * 0.85f);
            float dust = Mathf.Max(Strength, haze);

            // Fog tightening
            if (_fog != null)
            {
                float mfp = Mathf.Lerp(Mathf.Lerp(_baseMfp, 90f, haze / 0.45f), 18f, Strength);
                float far = Mathf.Lerp(_baseFar, 140f, Strength);
                _fog.meanFreePath.Override(mfp);
                _fog.maxFogDistance.Override(far);
                _fog.albedo.Override(Color.Lerp(_baseAlbedo, _sandAlbedo, dust));
            }
            for (int i = 0; i < _banks.Count; i++)
                if (_banks[i] != null)
                {
                    // gusts: each bank thickens and thins on its own
                    float gust = 0.55f + 1.1f * Mathf.PerlinNoise(elapsed * 0.22f, 3.7f * i + 0.5f);
                    _banks[i].parameters.meanFreePath = Mathf.Lerp(400f, Mathf.Clamp(16f / gust, 10f, 34f), Strength);
                }

            // the sun behind the dust: weaker and redder
            if (_sun != null)
            {
                _sun.intensity = _sunLux * (1f - 0.3f * haze) * Mathf.Lerp(1f, 0.45f, Strength);
                _sun.colorTemperature = _sunKelvin - 600f * haze - 500f * Strength;
            }
            if (_front != null)
            {
                bool seen = DesertWeather.Front(share, out float x, out float thick) && _forced < 0f && _stormAt < 0f;
                if (_front.gameObject.activeSelf != seen) _front.gameObject.SetActive(seen);
                if (seen)
                {
                    _front.transform.position = new Vector3(x, 14f, 0f);
                    _front.parameters.meanFreePath = Mathf.Lerp(400f, 9f, thick);
                }
            }

            var cam = LR2Math.CachedMainCamera();
            // Distant-only heat shimmer (never close, never in sandstorm)
            if (cam != null)
            {
                Vector3 eye = cam.transform.position;
                float clearGate = Mathf.Clamp01(1f - Strength * 4f);
                for (int i = 0; i < _shimmers.Count; i++)
                {
                    var mr = _shimmers[i];
                    if (mr == null) continue;
                    float dist = Vector3.Distance(eye, mr.transform.position);
                    float s = clearGate * Mathf.SmoothStep(40f, 65f, dist) * 0.65f;
                    mr.enabled = s > 0.01f;
                    if (mr.enabled)
                    {
                        mr.transform.LookAt(eye);
                        _shimmerMats[i].SetFloat("_Strength", s);
                    }
                }
            }

            UpdateMastBoom(elapsed, total);
        }

        private void UpdateMastBoom(float elapsed, float total)
        {
            if (DesertOilField.MastBoom == null || _boomDone) return;
            float at = _boomAt >= 0f ? _boomAt : total * 0.52f;
            if (!_boomWarn && elapsed >= at - 8f)
            {
                _boomWarn = true;
                LR2GroundHaze.AddSmoke(DesertPlan.MastBoomEnd, 2.0f, 0.35f, _sandAlbedo, 3f);
            }
            if (elapsed >= at - 8f && elapsed < at)
            {
                DesertOilField.MastBoom.rotation = _boomStartRot * Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 22f) * 2.5f);
            }
            else if (elapsed >= at)
            {
                float u = Mathf.Clamp01((elapsed - at) / 1.25f);
                float e = u * u;
                DesertOilField.MastBoom.position = Vector3.Lerp(_boomStartPos, DesertPlan.MastBoomEnd, e);
                DesertOilField.MastBoom.rotation = Quaternion.Slerp(_boomStartRot, Quaternion.Euler(0f, -35f, 88f), e);
                if (u >= 1f)
                {
                    _boomDone = true;
                    if (_boomObs != null) _boomObs.enabled = true;
                    LR2GroundHaze.Blast(DesertPlan.MastBoomEnd, 4.5f, 0.65f);
                }
            }
        }

        private void OnDestroy()
        {
            ResetStatic();
            if (_noise != null) Destroy(_noise);
            for (int i = 0; i < _shimmerMats.Count; i++) if (_shimmerMats[i] != null) Destroy(_shimmerMats[i]);
        }

        private static Mesh QuadMesh()
        {
            var m = new Mesh { name = "FarShimmerQuad" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            return m;
        }

        private static Texture3D Noise(int n)
        {
            var rng = new System.Random(432);
            var lat = new float[8 * 8 * 8];
            for (int i = 0; i < lat.Length; i++) lat[i] = (float)rng.NextDouble();
            var px = new Color32[n * n * n];
            for (int z = 0; z < n; z++)
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float v = 0.6f * Val(lat, x * 4f / n, y * 4f / n, z * 4f / n, 4) + 0.4f * Val(lat, x * 8f / n, y * 8f / n, z * 8f / n, 8);
                        px[x + n * (y + n * z)] = new Color32(255, 255, 255, (byte)(255f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.30f, 0.72f, v))));
                    }
            var t = new Texture3D(n, n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "LR2 desert sand" };
            t.SetPixels32(px); t.Apply(false, true);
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
