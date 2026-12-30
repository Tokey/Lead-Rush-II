using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.City
{
    /// <summary>
    /// Placeholder of lane A0 for the light of the run-time trial; lane E owns this file from here on. A low warm sun that shines along the
    /// cross street, fog that reaches up between the towers, and the weather system of the other maps, which the Aim Lab has not. The
    /// baked scene brings its own sun, volume and weather; there only what the trial needs is skipped.
    /// </summary>
    public static class CityAtmosphere
    {
        public static void Begin(LR2CityHost host)
        {
            if (host.gameObject.scene.name == CityPlan.SceneName) return;
            Light sun = null;
            Volume volume = null;
            foreach (var g in host.gameObject.scene.GetRootGameObjects())
            {
                foreach (var l in g.GetComponentsInChildren<Light>(true)) if (l.type == LightType.Directional && l.name == "Sun") sun = l;
                foreach (var v in g.GetComponentsInChildren<Volume>(true)) if (v.isGlobal && v.name == "GlobalVolume") volume = v;
            }
            if (sun == null || volume == null) { Debug.LogWarning("[LR2] CITY: no sun or volume in the host scene"); return; }
            sun.transform.rotation = Quaternion.Euler(LR2RunFlags.Number("-lr2CitySunUp", 13f), LR2RunFlags.Number("-lr2CitySunYaw", 97f), 0f);
            sun.colorTemperature = 3900f;
            sun.intensity = 26000f;
            var p = volume.profile;       // a copy of this run, the asset stays as it is
            if (p.TryGet(out Fog fog))
            {
                fog.enabled.Override(true);
                fog.meanFreePath.Override(260f);
                fog.baseHeight.Override(0f);
                fog.maximumHeight.Override(60f);
                fog.enableVolumetricFog.Override(true);
                fog.albedo.Override(new Color(0.86f, 0.80f, 0.72f));
                fog.anisotropy.Override(0.4f);
            }
            if (p.TryGet(out HDShadowSettings shadows)) shadows.maxShadowDistance.Override(140f);
            foreach (var probe in Object.FindObjectsByType<ReflectionProbe>())
            {
                probe.transform.position = new Vector3(0f, 6f, 0f);
                probe.size = new Vector3(100f, 60f, 108f);
                probe.RenderProbe();
            }

            var go = new GameObject("Weather");
            go.SetActive(false);
            go.transform.SetParent(host.transform, false);
            var ws = go.AddComponent<WeatherSystem>();
            ws.sun = sun;
            ws.globalVolume = volume;
            ws.startPreset = 1;
            ws.randomStart = false;
            ws.dynamicCycle = true;
            go.SetActive(true);

            // so that the station is not black before lane C hangs its tubes
            foreach (var at in CityPlan.StationLamps)
            {
                var lamp = new GameObject("TrialLamp");
                lamp.transform.SetParent(host.transform, false);
                lamp.transform.position = at;
                var l = lamp.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 13f;
                l.useColorTemperature = true;
                l.colorTemperature = 4300f;
                l.shadows = LightShadows.None;
                lamp.AddComponent<HDAdditionalLightData>();
                l.lightUnit = LightUnit.Lumen;
                l.intensity = 1500f;
            }
        }
    }
}
