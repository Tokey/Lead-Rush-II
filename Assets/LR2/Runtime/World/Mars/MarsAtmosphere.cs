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
        /// <summary>Elevation of the sun and the compass bearing it stands at (west-south-west: beside both teams).</summary>
        public const float SunElev = 27f;
        public const float SunBearing = 248f;
        public const float SunKelvin = 5300f;
        public const float SunLux = 72000f;
        public const float BaseFogMfp = 175f;
        private const float SkyNits = 8600f;

        private static Cubemap s_skyCube;
        private static VolumeProfile s_profile;
        private static Light s_sun;
        private static Fog s_fog;

        public static Light Sun => s_sun;
        public static Fog VolumeFog => s_fog;

        public static void Begin(LR2MarsHost host)
        {
            var scene = host.gameObject.scene;
            s_sun = null;
            foreach (var g in scene.GetRootGameObjects())
            {
                foreach (var l in g.GetComponentsInChildren<Light>(true))
                    if (l.type == LightType.Directional && (l.name == "Sun" || s_sun == null)) s_sun = l;
                // no weather of the Earth here: no rain, no cloud decks, no grey skies
                foreach (var w in g.GetComponentsInChildren<WeatherSystem>(true))
                {
                    if (w.rain != null) w.rain.gameObject.SetActive(false);
                    if (w.lightning != null) w.lightning.enabled = false;
                    w.enabled = false;
                }
                foreach (var drift in g.GetComponentsInChildren<SkyCloudMotion>(true)) drift.enabled = false;
            }
            if (s_sun == null)
            {
                Debug.LogWarning("[LR2] MARS: missing directional sun");
                return;
            }

            s_sun.transform.rotation = Quaternion.Euler(SunElev, SunBearing - 180f, 0f);
            s_sun.useColorTemperature = true;
            s_sun.colorTemperature = SunKelvin;
            s_sun.color = Color.white;
            s_sun.intensity = SunLux;
            s_sun.shadows = LightShadows.Soft;

            EnsureSkyCube();
            BuildVolume(host);
            if (scene.name != MarsPlan.SceneName) WallBreach.SetUpBuilt(scene);
            BuildProbes(host.transform);
            BuildDevils(host.transform);
            host.gameObject.AddComponent<MarsStorm>();
            host.gameObject.AddComponent<MarsAmbience>();
        }

        public static void TearDown()
        {
            if (Application.isPlaying)
            {
                if (s_skyCube != null) Object.Destroy(s_skyCube);
                if (s_profile != null)
                {
                    foreach (var part in s_profile.components) if (part != null) Object.Destroy(part);
                    Object.Destroy(s_profile);
                }
            }
            s_skyCube = null;
            s_profile = null;
            s_sun = null;
            s_fog = null;
        }

        /// <summary>Above every other volume of the scene: whatever the trial map's sky and weather do, this is what is seen.</summary>
        private static void BuildVolume(LR2MarsHost host)
        {
            var go = new GameObject("MarsSkyVolume");
            go.transform.SetParent(host.transform, false);
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 60f;
            s_profile = ScriptableObject.CreateInstance<VolumeProfile>();
            s_profile.name = "Mars sky (runtime)";

            var ve = s_profile.Add<VisualEnvironment>(false);
            ve.skyType.Override((int)SkyType.HDRI);
            ve.cloudType.Override(0);
            var sky = s_profile.Add<HDRISky>(false);
            sky.hdriSky.Override(s_skyCube);
            sky.distortionMode.Override(HDRISky.DistortionMode.None);
            sky.enableBackplate.Override(false);
            sky.rotation.Override(0f);
            sky.skyIntensityMode.Override(SkyIntensityMode.Multiplier);
            sky.multiplier.Override(SkyNits);
            sky.exposure.Override(0f);
            s_profile.Add<CloudLayer>(false).opacity.Override(0f);
            s_profile.Add<VolumetricClouds>(false).enable.Override(false);

            s_fog = s_profile.Add<Fog>(false);
            s_fog.enabled.Override(true);
            s_fog.meanFreePath.Override(BaseFogMfp);
            s_fog.baseHeight.Override(2f);
            s_fog.maximumHeight.Override(70f);
            s_fog.maxFogDistance.Override(2500f);
            s_fog.enableVolumetricFog.Override(true);
            s_fog.albedo.Override(new Color(0.91f, 0.79f, 0.68f));
            s_fog.anisotropy.Override(0.6f);
            s_fog.depthExtent.Override(120f);

            var ex = s_profile.Add<Exposure>(false);
            ex.mode.Override(ExposureMode.Automatic);
            ex.limitMin.Override(9.4f);
            ex.limitMax.Override(12.9f);
            ex.compensation.Override(0f);
            var shade = s_profile.Add<HDShadowSettings>(false);
            shade.maxShadowDistance.Override(70f);
            shade.cascadeShadowSplitCount.Override(3);
            // .profile, never .sharedProfile: SkyCloudMotion clones every volume with a sharedProfile, takes its clouds and switches them on
            volume.profile = s_profile;
        }

        private static Color Srgb(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f).linear;

        /// <summary>Butterscotch dust, paler to the horizon, a bluish glow round a small white sun.</summary>
        private static void EnsureSkyCube()
        {
            if (s_skyCube != null) return;
            const int size = 256;
            s_skyCube = new Cubemap(size, TextureFormat.RGBAHalf, true) { name = "MarsDustSky", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            Vector3 sunDir = Quaternion.Euler(SunElev, SunBearing - 180f, 0f) * Vector3.back;
            Color zenith = Srgb(128, 106, 94), mid = Srgb(190, 156, 126), horizon = Srgb(230, 204, 174), ground = Srgb(134, 104, 84);
            Color halo = Srgb(178, 186, 196), core = Srgb(196, 216, 240);

            var px = new Color[size * size];
            for (int f = 0; f < 6; f++)
            {
                var face = (CubemapFace)f;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        Vector3 d = FaceDir(face, (x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f).normalized;
                        Color c;
                        float veil = MarsRocks.Noise3(new Vector3(d.x * 2.2f, d.y * 11f, d.z * 2.2f));
                        if (d.y >= 0f)
                        {
                            c = d.y < 0.18f ? Color.Lerp(horizon, mid, d.y / 0.18f) : Color.Lerp(mid, zenith, Mathf.Clamp01((d.y - 0.18f) / 0.7f));
                            c *= 1f + veil * 0.09f * Mathf.Clamp01(1f - d.y * 1.6f);
                        }
                        else c = Color.Lerp(horizon, ground, Mathf.Clamp01(-d.y * 4f));
                        float dot = Mathf.Max(0f, Vector3.Dot(d, sunDir));
                        c = Color.Lerp(c, halo, Mathf.Pow(dot, 5f) * 0.75f);
                        c = Color.Lerp(c, core, Mathf.Pow(dot, 90f));
                        c += new Color(1f, 0.98f, 0.95f) * (Mathf.Pow(dot, 900f) * 1.4f + Mathf.Pow(dot, 9000f) * 9f);
                        c.a = 1f;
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

        /// <summary>Dust devils far out: thin turning columns beyond the walls, seen through the notches.</summary>
        private static void BuildDevils(Transform parent)
        {
            var mat = Resources.Load<Material>("LR2/FX/M_FX_Mist") ?? Resources.Load<Material>("LR2/FX/M_FX_SmokeLit");
            if (mat == null) return;
            var at = new[] { new Vector3(-150f, 2f, -40f), new Vector3(-40f, 3f, 175f), new Vector3(160f, 2f, 85f) };
            for (int i = 0; i < at.Length; i++)
            {
                var go = new GameObject("MarsDustDevil");
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(at[i], Quaternion.Euler(-90f, 0f, 0f));
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = true;
                main.prewarm = true;
                main.maxParticles = 90;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.startLifetime = 8f;
                main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 6f);
                main.startSize = new ParticleSystem.MinMaxCurve(4f, 8f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
                main.startColor = new Color(0.34f, 0.24f, 0.17f, 0.28f);
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 3.5f;
                shape.radius = 1.6f;
                var em = ps.emission;
                em.rateOverTime = 11f;
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.45f, 1f, 1.7f));
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
                col.color = grad;
                var r = ps.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                r.maxParticleSize = 3f;
                ps.Play();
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
            Make("MarsProbe_Exterior", new Vector3(8f, 7f, -10f), new Vector3(100f, 45f, 96f), 100);
            Make("MarsProbe_Greenhouse", new Vector3(-26f, MarsPlan.GreenhouseFloor + 2.4f, 0f), new Vector3(16f, 7f, 26f), 200);
        }
    }
}
