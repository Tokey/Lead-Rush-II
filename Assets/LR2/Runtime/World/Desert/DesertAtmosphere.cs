using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Desert
{
    /// <summary>
    /// Low warm desert sun (14 deg elev, 3400 K, 52000 lux), dry clear base weather, reflection probe,
    /// <see cref="DesertSandstorm"/> (storm + heat shimmer + mast boom drop), <see cref="DesertMotion"/>, and <see cref="DesertAmbience"/>.
    /// </summary>
    public static class DesertAtmosphere
    {
        private const float SunUp = 14f, SunYaw = 248f, SunKelvin = 3900f, SunLux = 15000f;

        public static void Begin(LR2DesertHost host)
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
            if (sun == null || volume == null) { Debug.LogWarning("[LR2] DESERT: no sun or volume found"); return; }

            sun.transform.rotation = Quaternion.Euler(SunUp, SunYaw, 0f);
            sun.useColorTemperature = true;
            sun.colorTemperature = SunKelvin;
            sun.intensity = SunLux;

            var p = volume.profile;
            if (!p.TryGet(out Fog fog)) fog = p.Add<Fog>(false);
            fog.enabled.Override(true);
            fog.meanFreePath.Override(240f);
            fog.baseHeight.Override(-2f);
            fog.maximumHeight.Override(48f);
            fog.enableVolumetricFog.Override(true);
            fog.albedo.Override(new Color(0.86f, 0.77f, 0.62f));
            fog.anisotropy.Override(0.55f);
            fog.depthExtent.Override(220f);
            fog.maxFogDistance.Override(450f);
            if (p.TryGet(out HDShadowSettings shadows)) shadows.maxShadowDistance.Override(140f);

            if (!hasWeather)
            {
                var go = new GameObject("Weather (Desert)");
                go.SetActive(false);
                go.transform.SetParent(host.transform, false);
                var ws = go.AddComponent<WeatherSystem>();
                ws.sun = sun;
                ws.globalVolume = volume;
                ws.startPreset = 0; // DuskClear (dry!)
                ws.randomStart = false;
                ws.dynamicCycle = false;
                go.SetActive(true);
            }
            // the trial map's own weather turns by itself (its overcast sky made the evening cold): the desert stays clear
            var weather = WeatherSystem.Instance;
            if (weather != null) { weather.dynamicCycle = false; weather.ForceWeatherNow(WeatherKind.DuskClear); }
            LR2RayTracingController.ApplyAll();
            LR2GroundHaze.Ensure();
            if (scene.name != DesertPlan.SceneName) WallBreach.SetUpBuilt(scene);

            foreach (var g in scene.GetRootGameObjects())
                foreach (var pr in g.GetComponentsInChildren<HDAdditionalReflectionData>(true))
                    if (pr.isActiveAndEnabled)
                    {
                        pr.transform.position = new Vector3(0f, 6f, 0f);
                        pr.influenceVolume.shape = InfluenceShape.Box;
                        pr.influenceVolume.boxSize = new Vector3(110f, 40f, 100f);
                        pr.RequestRenderNextUpdate();
                        break;
                    }

            host.gameObject.AddComponent<DesertSandstorm>().Setup(volume);
            host.gameObject.AddComponent<DesertMotion>();
            host.gameObject.AddComponent<DesertSky>().Setup(volume);
            host.gameObject.AddComponent<DesertAmbience>();
        }
    }
}
