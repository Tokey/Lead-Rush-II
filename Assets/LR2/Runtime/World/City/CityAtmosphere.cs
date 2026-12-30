using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.City
{
    /// <summary>
    /// The air and light of Manhattan (B426, lane E): dusk under a storm front. A low warm sun along the cross street, haze that
    /// reaches up between the towers, low cloud that takes their tops, smoke that hangs round them, a probe of its own for the station,
    /// and the sounds of a besieged city (<see cref="CityAmbience"/>). Rain, lightning and the course of the storm are the weather
    /// system's, as on the other maps (<c>WeatherSystem.ArcOf("LR2_Manhattan")</c>).
    /// <para>The same for the run-time trial and the baked scene: it only needs a directional light named "Sun" and a global volume
    /// named "GlobalVolume", and it brings the weather system when the scene has none.</para>
    /// <c>-lr2CitySunUp/-lr2CitySunYaw</c> turn the sun, <c>-lr2CityClouds 0</c> leaves the cloud and smoke out, <c>-lr2CityCloud</c>
    /// scales how thick they are.
    /// </summary>
    public static class CityAtmosphere
    {
        private const float SunUp = 15f, SunYaw = 97f, SunKelvin = 3600f, SunLux = 30000f;

        public static void Begin(LR2CityHost host)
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
            if (sun == null || volume == null) { Debug.LogWarning("[LR2] CITY: no sun or volume in the scene, no atmosphere"); return; }
            sun.transform.rotation = Quaternion.Euler(LR2RunFlags.Number("-lr2CitySunUp", SunUp), LR2RunFlags.Number("-lr2CitySunYaw", SunYaw), 0f);
            sun.useColorTemperature = true;
            sun.colorTemperature = SunKelvin;
            sun.intensity = SunLux;

            var p = volume.profile;       // a copy of this run, the asset stays as it is
            if (!p.TryGet(out Fog fog)) fog = p.Add<Fog>(false);
            fog.enabled.Override(true);
            fog.meanFreePath.Override(230f);
            fog.baseHeight.Override(0f);
            fog.maximumHeight.Override(75f);
            fog.enableVolumetricFog.Override(true);
            fog.albedo.Override(new Color(0.84f, 0.77f, 0.68f));
            fog.anisotropy.Override(0.55f);
            // the cloud between the towers is volumetric: it has to be computed as far out as they stand
            fog.depthExtent.Override(230f);
            fog.sliceDistributionUniformity.Override(0.45f);
            if (p.TryGet(out HDShadowSettings shadows)) shadows.maxShadowDistance.Override(140f);

            if (!hasWeather)
            {
                var go = new GameObject("Weather (Manhattan)");
                go.SetActive(false);                       // wire it first: WeatherSystem reads its references in Awake
                go.transform.SetParent(host.transform, false);
                var ws = go.AddComponent<WeatherSystem>();
                ws.sun = sun;
                ws.globalVolume = volume;
                ws.startPreset = 1;
                ws.randomStart = false;
                ws.dynamicCycle = true;
                go.SetActive(true);
            }
            LR2RayTracingController.ApplyAll();            // the photographed sky turns its sun to where the light now stands

            // shot holes: lintels, warm-up and sheet panels. In the baked scene the hook has done it already: twice would double the panels
            if (scene.name != CityPlan.SceneName) WallBreach.SetUpBuilt(scene);
            StationLamps(host);
            host.gameObject.AddComponent<CityAir>().Build();
            host.gameObject.AddComponent<CityAmbience>();
        }

        /// <summary>So that the station is not black: only while nothing else lights it (lane C hangs its tubes there).</summary>
        private static void StationLamps(LR2CityHost host)
        {
            if (LR2City.Root != null)
                foreach (var l in LR2City.Root.GetComponentsInChildren<Light>(true)) if (l.transform.position.y < -0.5f) return;
            foreach (var at in CityPlan.StationLamps)
            {
                var lamp = new GameObject("StationLamp");
                lamp.transform.SetParent(host.transform, false);
                lamp.transform.position = at;
                var l = lamp.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 13f;
                l.useColorTemperature = true;
                l.colorTemperature = 4300f;
                l.shadows = LightShadows.None;
                lamp.AddComponent<HDAdditionalLightData>();
                l.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
                l.intensity = 900f;
            }
        }

        /// <summary>A ceiling or a wall has gone, or is back.</summary>
        internal static void DrawProbes() => CityAir.Again = true;

        /// <summary>Cloud, smoke and the probes, and their upkeep.</summary>
        private sealed class CityAir : MonoBehaviour
        {
            private Texture3D _noise;
            private HDAdditionalReflectionData _street, _station;
            private readonly System.Collections.Generic.List<HDAdditionalReflectionData> _yards = new System.Collections.Generic.List<HDAdditionalReflectionData>();
            /// <summary>Set when a wall or a ceiling has gone: the probes are drawn again.</summary>
            internal static bool Again;
            private float _night, _next, _toned = -1f;
            private int _turn;
            private readonly System.Collections.Generic.List<(LocalVolumetricFog fog, Color day)> _banks = new System.Collections.Generic.List<(LocalVolumetricFog, Color)>();

            public void Build()
            {
                float thick = LR2RunFlags.Number("-lr2CityCloud", 1f);
                if (LR2RunFlags.Number("-lr2CityClouds", 1f) > 0f && thick > 0f)
                {
                    _noise = Noise(48);
                    // the deck: it takes the tops of everything from about 90 m, the tall tower (150 m) goes right into it
                    Bank("LowCloud", new Vector3(0f, 108f, 0f), new Vector3(620f, 90f, 620f), 16f / thick, new Color(0.46f, 0.42f, 0.41f),
                        new Vector3(3.2f, 1f, 3.2f), new Vector3(0.006f, 0f, 0.002f), 0.45f, 0.2f);
                    // rags under it, moving faster
                    Bank("CloudRags", new Vector3(0f, 62f, 0f), new Vector3(420f, 34f, 420f), 48f / thick, new Color(0.52f, 0.47f, 0.44f),
                        new Vector3(5f, 1f, 5f), new Vector3(0.012f, 0.001f, 0.004f), 0.4f, 0.4f);
                    // brown smoke of the burning city hanging in the far blocks, above the streets of the fight
                    Bank("SmokeNorth", new Vector3(30f, 48f, 135f), new Vector3(150f, 60f, 110f), 55f / thick, new Color(0.25f, 0.19f, 0.15f),
                        new Vector3(2.4f, 1.4f, 2.4f), new Vector3(0.010f, -0.006f, 0f), 0.35f, 0.35f);
                    Bank("SmokeSouth", new Vector3(-45f, 40f, -140f), new Vector3(150f, 56f, 110f), 65f / thick, new Color(0.22f, 0.17f, 0.14f),
                        new Vector3(2.4f, 1.4f, 2.4f), new Vector3(0.009f, -0.005f, 0.002f), 0.35f, 0.35f);
                    Bank("SmokeEast", new Vector3(120f, 34f, -10f), new Vector3(110f, 50f, 90f), 60f / thick, new Color(0.27f, 0.20f, 0.15f),
                        new Vector3(2f, 1.2f, 2f), new Vector3(0.008f, -0.006f, 0.001f), 0.35f, 0.35f);
                }

                foreach (var g in gameObject.scene.GetRootGameObjects())
                    foreach (var pr in g.GetComponentsInChildren<HDAdditionalReflectionData>(true)) if (_street == null && pr.isActiveAndEnabled) _street = pr;
                if (_street != null) Fit(_street, new Vector3(0f, 6f, 0f), new Vector3(100f, 60f, 108f));
                // the station has its own, or its floor mirrors the sky
                // (its box reaches below the floor: with the floor in the fading edge three quarters of the picture there were sky, and the flood lay like snow)
                _station = Own("StationProbe", new Vector3(0f, CityPlan.Station + 1.7f, 0f), new Vector3(28.4f, 5.8f, 61.4f), 200);
                // the blocks: seen from a yard the houses fill most of the sky that the crossing sees; wet asphalt there was white
                foreach (float x in new[] { -29.5f, 29.5f }) foreach (float z in new[] { -28.5f, 28.5f })
                    _yards.Add(Own("YardProbe", new Vector3(x, 3f, z), new Vector3(29f, 9f, 39f), 100));
                Again = false;
                // what a mirrored ray hits is lit by the whole sky, though it lies between houses or under a ceiling: wet floors showed white houses
                // and the flooded station a white ceiling
                _mirrors = ScriptableObject.CreateInstance<VolumeProfile>();
                _mirrors.hideFlags = HideFlags.DontSave;
                _ssr = _mirrors.Add<ScreenSpaceReflection>(false);
                _ssr.ambientProbeDimmer.Override(StreetSky);
                var volume = new GameObject("CityMirrors").AddComponent<Volume>();
                volume.transform.SetParent(transform, false);
                volume.isGlobal = true; volume.priority = 60f; volume.sharedProfile = _mirrors;
            }

            private const float StreetSky = 0.4f, StationSky = 0.06f;
            private VolumeProfile _mirrors;
            private ScreenSpaceReflection _ssr;

            private void LateUpdate()
            {
                var eye = WeatherSystem.s_shotCamera != null ? WeatherSystem.s_shotCamera : Camera.main; if (eye == null || _ssr == null) return;
                float want = Mathf.Lerp(StationSky, StreetSky, Mathf.InverseLerp(-1.6f, 0.4f, eye.transform.position.y));
                if (Mathf.Abs(want - _ssr.ambientProbeDimmer.value) > 0.005f) _ssr.ambientProbeDimmer.value = want;
            }

            private HDAdditionalReflectionData Own(string name, Vector3 centre, Vector3 size, int importance)
            {
                var at = new GameObject(name);
                at.transform.SetParent(transform, false);
                at.SetActive(false);
                at.AddComponent<ReflectionProbe>();
                var probe = at.GetComponent<HDAdditionalReflectionData>() ?? at.AddComponent<HDAdditionalReflectionData>();
                probe.mode = ProbeSettings.Mode.Realtime;
                probe.realtimeMode = ProbeSettings.RealtimeMode.OnDemand;
                probe.timeSlicing = true;           // one side a frame
                probe.importance = importance;
                Fit(probe, centre, size);
                at.SetActive(true);
                probe.RequestRenderNextUpdate();
                return probe;
            }

            private static void Fit(HDAdditionalReflectionData probe, Vector3 centre, Vector3 size)
            {
                probe.transform.position = centre;
                probe.influenceVolume.shape = InfluenceShape.Box;
                probe.influenceVolume.boxSize = size;
                probe.influenceVolume.boxBlendDistancePositive = probe.influenceVolume.boxBlendDistanceNegative = Vector3.one * 0.4f;
                probe.RequestRenderNextUpdate();
            }

            private void Bank(string name, Vector3 centre, Vector3 size, float path, Color colour, Vector3 tiling, Vector3 scroll, float fadeSide, float fadeUp)
            {
                var go = new GameObject(name);
                go.SetActive(false);
                go.transform.SetParent(transform, false);
                go.transform.position = centre;
                var fog = go.AddComponent<LocalVolumetricFog>();
                fog.parameters = new LocalVolumetricFogArtistParameters(colour, path, 0.3f)
                {
                    size = size, volumeMask = _noise, textureTiling = tiling, textureScrollingSpeed = scroll,
                    positiveFade = new Vector3(fadeSide, fadeUp, fadeSide) * 0.5f, negativeFade = new Vector3(fadeSide, fadeUp, fadeSide) * 0.5f,
                    distanceFadeStart = 600f, distanceFadeEnd = 700f,
                    blendingMode = LocalVolumetricFogBlendingMode.Additive, falloffMode = LocalVolumetricFogFalloffMode.Linear
                };
                go.SetActive(true);
                _banks.Add((fog, colour));
            }

            /// <summary>At dusk the smoke and cloud are brown in the low sun. In the storm they are a dark neutral grey, or the whole sky goes brown.</summary>
            private void Tone(float night)
            {
                if (Mathf.Abs(night - _toned) < 0.03f) return;
                _toned = night;
                foreach (var (fog, day) in _banks)
                {
                    if (fog == null) continue;
                    float grey = 0.8f * (0.3f * day.r + 0.59f * day.g + 0.11f * day.b);
                    fog.parameters.albedo = Color.Lerp(day, new Color(grey * 0.99f, grey, grey * 1.03f), night);
                }
            }

            /// <summary>Torn cloud: three octaves of value noise that repeats on every side, clear sky between the lumps.</summary>
            private static Texture3D Noise(int n)
            {
                var rng = new System.Random(426);
                var lattice = new float[16 * 16 * 16];
                for (int i = 0; i < lattice.Length; i++) lattice[i] = (float)rng.NextDouble();
                var px = new Color32[n * n * n];
                for (int z = 0; z < n; z++)
                    for (int y = 0; y < n; y++)
                        for (int x = 0; x < n; x++)
                        {
                            float v = 0f, amp = 0.57f;
                            for (int cells = 4; cells <= 16; cells *= 2, amp *= 0.55f) v += amp * Value(lattice, x * cells / (float)n, y * cells / (float)n, z * cells / (float)n, cells);
                            byte a = (byte)(255f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 0.72f, v)));
                            px[x + n * (y + n * z)] = new Color32(255, 255, 255, a);
                        }
                var t = new Texture3D(n, n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "LR2 city cloud" };
                t.SetPixels32(px);
                t.Apply(false, true);
                return t;
            }

            private static float Value(float[] lattice, float x, float y, float z, int wrap)
            {
                int x0 = (int)x, y0 = (int)y, z0 = (int)z;
                float fx = x - x0, fy = y - y0, fz = z - z0;
                fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
                float At(int i, int j, int k) => lattice[(i % wrap) + 16 * ((j % wrap) + 16 * (k % wrap))];
                return Mathf.Lerp(
                    Mathf.Lerp(Mathf.Lerp(At(x0, y0, z0), At(x0 + 1, y0, z0), fx), Mathf.Lerp(At(x0, y0 + 1, z0), At(x0 + 1, y0 + 1, z0), fx), fy),
                    Mathf.Lerp(Mathf.Lerp(At(x0, y0, z0 + 1), At(x0 + 1, y0, z0 + 1), fx), Mathf.Lerp(At(x0, y0 + 1, z0 + 1), At(x0 + 1, y0 + 1, z0 + 1), fx), fy), fz);
            }

            // the probes were drawn in the light of the start; the storm takes most of it away, so they are drawn again when it has changed
            private void Update()
            {
                if (Time.time < _next) return;
                _next = Time.time + 2f;
                float night = WeatherSystem.Night;
                Tone(night);
                // one probe each two seconds
                if (_turn < _yards.Count) { if (_yards[_turn] != null) _yards[_turn].RequestRenderNextUpdate(); _turn++; }
                if (!Again && Mathf.Abs(night - _night) < 0.25f) return;
                _night = night;
                Again = false;
                _turn = 0;
                if (_street != null) _street.RequestRenderNextUpdate();
                if (_station != null) _station.RequestRenderNextUpdate();
            }

            private void OnDestroy() { if (_noise != null) Destroy(_noise); if (_mirrors != null) Destroy(_mirrors); }
        }
    }
}
