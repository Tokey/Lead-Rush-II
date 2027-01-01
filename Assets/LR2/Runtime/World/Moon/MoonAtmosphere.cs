using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Moon
{
    /// <summary>
    /// Airless lighting: a hard low sun, a black sky with faint stars, the Earth with its thin glow, and below the horizon
    /// the light that the sunlit ground throws back. An own volume above all others keeps clouds, fog and weather away.
    /// </summary>
    public static class MoonAtmosphere
    {
        public const float SunElev = 24f;
        /// <summary>Where the light travels to: the sun stands in the west-south-west.</summary>
        public const float SunYaw = 72f;
        public const float SunKelvin = 5700f;
        public const float SunLux = 14000f;

        private static Cubemap s_sky;
        private static Volume s_mine;
        private static VolumeProfile s_profile;

        public static void Begin(LR2MoonHost host)
        {
            var scene = host.gameObject.scene;
            Light sun = null;
            foreach (var g in scene.GetRootGameObjects())
                foreach (var l in g.GetComponentsInChildren<Light>(true))
                    if (l.type == LightType.Directional && (l.name == "Sun" || sun == null)) sun = l;
            if (sun == null) { Debug.LogWarning("[LR2] MOON: no sun in the scene"); return; }

            BuildSky();
            BuildVolume(host.transform);
            // shade is not black on the moon: the lit ground and mountains throw light back, the Earth adds a little. Two weak
            // lamps without shadows stand for both; the sun stays the only one that draws a shadow
            Fill(host.transform, "EarthShine", Quaternion.Euler(38f, 205f, 0f), 520f, new Color(0.96f, 0.98f, 1f));
            Fill(host.transform, "GroundBounce", Quaternion.Euler(-28f, SunYaw + 180f, 0f), 900f, new Color(1f, 0.95f, 0.87f));
            var er = MoonTerrain.EarthRenderer;
            var keeper = host.gameObject.AddComponent<MoonKeeper>();
            keeper.sun = sun;
            keeper.earth = er != null ? er.transform.parent : null;

            if (er != null) er.sharedMaterial.SetTexture("_BaseColorMap", MoonTextures.Earth());
            if (scene.name != MoonPlan.SceneName) WallBreach.SetUpBuilt(scene);
            BuildProbes(host.transform);
            host.gameObject.AddComponent<MoonAmbience>();
        }

        public static void TearDown()
        {
            if (Application.isPlaying)
            {
                if (s_sky != null) Object.Destroy(s_sky);
                // the clone that a reader of Volume.profile makes, if one did
                if (s_mine != null && s_mine.HasInstantiatedProfile() && s_mine.profile != s_profile) DestroyProfile(s_mine.profile);
                if (s_profile != null) DestroyProfile(s_profile);
            }
            s_sky = null;
            s_profile = null;
            s_mine = null;
        }

        private static void DestroyProfile(VolumeProfile p)
        {
            foreach (var part in p.components) if (part != null) Object.Destroy(part);
            Object.Destroy(p);
        }

        private static void Fill(Transform parent, string name, Quaternion towards, float lux, Color col)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.rotation = towards;
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = col;
            l.shadows = LightShadows.None;
            var hd = go.AddComponent<HDAdditionalLightData>();
            hd.affectSpecular = false;
            hd.volumetricDimmer = 0f;
            hd.angularDiameter = 0f;
            l.lightUnit = LightUnit.Lux;
            l.intensity = lux;
            go.SetActive(true);
        }

        private static void BuildVolume(Transform parent)
        {
            var go = new GameObject("MoonVolume");
            go.transform.SetParent(parent, false);
            s_mine = go.AddComponent<Volume>();
            s_mine.isGlobal = true;
            s_mine.priority = 40f;
            s_profile = ScriptableObject.CreateInstance<VolumeProfile>();
            s_profile.name = "LR2 Moon sky";
            s_profile.hideFlags = HideFlags.DontSave;

            var ve = s_profile.Add<VisualEnvironment>(false);
            ve.skyType.Override((int)SkyType.HDRI);
            ve.cloudType.Override(0);
            var hs = s_profile.Add<HDRISky>(false);
            hs.hdriSky.Override(s_sky);
            hs.skyIntensityMode.Override(SkyIntensityMode.Multiplier);
            hs.multiplier.Override(1f);
            hs.updateMode.Override(EnvironmentUpdateMode.OnChanged);
            s_profile.Add<CloudLayer>(false).opacity.Override(0f);
            s_profile.Add<VolumetricClouds>(false).enable.Override(false);
            var fog = s_profile.Add<Fog>(false);
            fog.enabled.Override(false);
            var ex = s_profile.Add<Exposure>(false);
            ex.mode.Override(ExposureMode.Automatic);
            ex.limitMin.Override(8.7f);
            ex.limitMax.Override(11.4f);
            ex.compensation.Override(-0.35f);
            var il = s_profile.Add<IndirectLightingController>(false);
            il.indirectDiffuseLightingMultiplier.Override(1.3f);
            var sh = s_profile.Add<HDShadowSettings>(false);
            sh.maxShadowDistance.Override(85f);
            s_mine.sharedProfile = s_profile;
        }

        // the sky cube holds light in nits: stars above, the sunlit ground below, a blue rim round the Earth
        private static void BuildSky()
        {
            const int size = 512;
            s_sky = new Cubemap(size, TextureFormat.RGBAHalf, true) { name = "MoonSky", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var rng = new System.Random(4340);
            Vector3 earth = MoonPlan.EarthPosition.normalized;
            float disc = Mathf.Asin(MoonPlan.EarthRadius / MoonPlan.EarthPosition.magnitude);
            Vector3 toSun = -(Quaternion.Euler(SunElev, SunYaw, 0f) * Vector3.forward);
            var px = new Color[size * size];
            for (int f = 0; f < 6; f++)
            {
                var face = (CubemapFace)f;
                System.Threading.Tasks.Parallel.For(0, size, y =>
                {
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                        Vector3 d;
                        switch (face)
                        {
                            case CubemapFace.PositiveX: d = new Vector3(1f, -v, -u); break;
                            case CubemapFace.NegativeX: d = new Vector3(-1f, -v, u); break;
                            case CubemapFace.PositiveY: d = new Vector3(u, 1f, v); break;
                            case CubemapFace.NegativeY: d = new Vector3(u, -1f, -v); break;
                            case CubemapFace.PositiveZ: d = new Vector3(u, -v, 1f); break;
                            default: d = new Vector3(-u, -v, -1f); break;
                        }
                        d.Normalize();
                        Color c = new Color(0.9f, 0.9f, 0.9f);
                        if (d.y < 0f) c = Color.Lerp(c, new Color(640f, 612f, 576f), Mathf.Clamp01(-d.y * 14f));
                        float ang = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d, earth), -1f, 1f));
                        if (ang < disc * 1.5f && ang > disc * 0.9f)
                        {
                            float k = Mathf.Exp(-Mathf.Max(0f, ang - disc) / (disc * 0.055f));
                            Vector3 side = (d - earth * Vector3.Dot(d, earth)).normalized;
                            float day = Mathf.Clamp01(Vector3.Dot(side, toSun) * 1.3f + 0.35f);
                            c += new Color(40f, 130f, 420f) * (k * day);
                        }
                        c.a = 1f;
                        px[y * size + x] = c;
                    }
                });
                for (int s = 0; s < 900; s++)
                {
                    int sx = 1 + rng.Next(size - 2), sy = 1 + rng.Next(size - 2);
                    float mag = 16f + 260f * Mathf.Pow((float)rng.NextDouble(), 7f);
                    Color sc = Color.Lerp(new Color(0.92f, 0.95f, 1f), new Color(1f, 0.92f, 0.78f), (float)rng.NextDouble()) * mag;
                    int i = sy * size + sx;
                    if (px[i].g > 2f) continue;       // no stars on the ground or in the glow
                    px[i] = sc;
                }
                s_sky.SetPixels(px, (CubemapFace)f);
            }
            s_sky.Apply(true, true);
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
            Make("MoonProbe_Exterior", new Vector3(-28f, 6f, 0f), new Vector3(140f, 40f, 140f), 100);
            Make("MoonProbe_Atrium", new Vector3(0f, 4.2f, 4f), new Vector3(22f, 10f, 22f), 200);
            Make("MoonProbe_Hangar", new Vector3(MoonPlan.HangarCenterX - 4f, 4.2f, 8f), new Vector3(22f, 11f, 32f), 200);
        }
    }

    /// <summary>The trial scene brings weather of its own (the grounds it is built in are rainy): it is taken away, also when it
    /// is added later, and the sun is held where the moon has it.</summary>
    public sealed class MoonKeeper : MonoBehaviour
    {
        internal static bool NoShadow;
        internal Light sun;
        internal Transform earth;
        private float _next, _until;
        private readonly System.Collections.Generic.List<VolumeProfile> _own = new System.Collections.Generic.List<VolumeProfile>();

        private void OnEnable() => _until = Time.time + 12f;

        // the copies gathered below belong to nobody: Unity frees them with the program only
        private void OnDestroy()
        {
            foreach (var p in _own)
            {
                if (p == null) continue;
                foreach (var part in p.components) if (part != null) Destroy(part);
                Destroy(p);
            }
        }

        private void LateUpdate()
        {
            if (Time.time < _until && Time.time >= _next)     // only while the scene settles: the search allocates
            {
                _next = Time.time + 0.25f;
                var w = WeatherSystem.Instance;
                if (w != null) Destroy(w.gameObject);
                foreach (var m in FindObjectsByType<SkyCloudMotion>(FindObjectsSortMode.None)) Destroy(m);
                // the drifting-sky script of the trial grounds had switched the puffs on again, also in the moon's own profile
                foreach (var v in FindObjectsByType<Volume>(FindObjectsSortMode.None))
                {
                    var p = v.HasInstantiatedProfile() ? v.profile : v.sharedProfile;
                    // never write into the loaded asset: v.profile makes this volume its own copy first
                    if (p != null && p.TryGet(out VolumetricClouds puffs) && puffs.enable.value && v.profile.TryGet(out VolumetricClouds own)) own.enable.value = false;
                    // a copy of the map's own asset, made here or by the look or the ray tracing before: it has no other owner
                    if (v.HasInstantiatedProfile() && v.sharedProfile != null && v.gameObject.scene == gameObject.scene && v.profile != v.sharedProfile
                        && v.profile.name == v.sharedProfile.name && !_own.Contains(v.profile)) _own.Add(v.profile);
                }
            }
            // the Earth is as good as infinitely far: it keeps its place in the sky, and its glow (painted there) stays round it
            var cam = Camera.main;
            if (cam != null && earth != null) earth.position = cam.transform.position + MoonPlan.EarthPosition;
            if (sun == null) return;
            var t = sun.transform;
            t.rotation = Quaternion.Euler(MoonAtmosphere.SunElev, MoonAtmosphere.SunYaw, 0f);
            sun.useColorTemperature = true;
            sun.colorTemperature = MoonAtmosphere.SunKelvin;
            sun.color = Color.white;
            sun.intensity = MoonAtmosphere.SunLux;
            sun.shadows = NoShadow ? LightShadows.None : LightShadows.Hard;
        }
    }
}
