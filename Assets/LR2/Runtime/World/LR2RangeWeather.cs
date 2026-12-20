using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// User 12-19: "need weather stuff in proving grounds too". Proving Grounds (scene LR2_TestRange) was built with no
    /// <see cref="WeatherSystem"/> and its fog switched off, so it stayed in clear midday while the other maps rain and storm. This
    /// adds the weather at load, wired to the map's own sun and global volume, with the fog of its profile switched on (a runtime
    /// copy; the asset stays as it is). The weather then runs the Proving Grounds arc that <see cref="WeatherSystem"/> already
    /// has for this map: drizzle, a thunderstorm in the middle of the match, drizzle again, and a clear golden end. The three
    /// range shelters (<see cref="LR2RangeShelters"/>) keep the rain off. Live play only, and picture runs with <c>-lr2Look</c>:
    /// the bot bench and the QA sight lines keep the dry map. Off: <c>-lr2NoRangeWeather</c>. A map rebuilt with its own weather
    /// keeps that one.
    /// </summary>
    public static class LR2RangeWeather
    {
        private const string Scene = "LR2_TestRange";
        // between Foundry (140 m) and the open sky of the old range (400 m): the far wall greys out, the lanes stay clear
        private const float FogMeanFreePath = 190f;
        public static bool Added { get; private set; }

        private static bool Enabled => !LR2RunFlags.HasFlag("-lr2NoRangeWeather") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Look"));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            Added = false;
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single || scene.name != Scene || !Enabled) return;
            try { Add(scene); }
            catch (System.Exception e) { Debug.LogWarning("[LR2] Proving Grounds weather failed: " + e.Message); }
        }

        private static void Add(Scene scene)
        {
            Light sun = null;
            Volume volume = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.GetComponentInChildren<WeatherSystem>(true) != null) return;
                foreach (var l in root.GetComponentsInChildren<Light>(true))
                    if (l.type == LightType.Directional && l.name == "Sun") sun = l;
                foreach (var v in root.GetComponentsInChildren<Volume>(true))
                    if (v.isGlobal && v.name == "GlobalVolume") volume = v;
            }
            if (sun == null || volume == null)
            {
                Debug.LogWarning($"[LR2] Proving Grounds weather: no {(sun == null ? "Sun" : "GlobalVolume")} found, left dry");
                return;
            }
            // the profile's fog was built switched off: on, with volumetric fog, as on the rain maps
            var profile = volume.profile;   // runtime copy; WeatherSystem reads this same copy in its Awake
            if (!profile.TryGet(out Fog fog)) fog = profile.Add<Fog>(true);
            fog.enabled.Override(true);
            fog.meanFreePath.Override(FogMeanFreePath);
            fog.baseHeight.Override(0f);
            fog.maximumHeight.Override(9.5f);
            fog.enableVolumetricFog.Override(true);
            fog.albedo.Override(new Color(0.62f, 0.66f, 0.70f));
            fog.anisotropy.Override(0.28f);
            fog.depthExtent.Override(90f);

            var go = new GameObject("Weather (Proving Grounds)");
            go.SetActive(false);                       // wire it first: WeatherSystem reads its references in Awake
            SceneManager.MoveGameObjectToScene(go, scene);
            var ws = go.AddComponent<WeatherSystem>();
            ws.sun = sun;
            ws.globalVolume = volume;
            ws.startPreset = 2;                        // drizzle, as Saltworks and Deadsector open
            ws.randomStart = false;
            ws.dynamicCycle = true;
            go.SetActive(true);
            Added = true;
            Debug.Log($"[LR2] Proving Grounds weather added (fog {FogMeanFreePath:0} m, starts in drizzle)");
        }
    }
}
