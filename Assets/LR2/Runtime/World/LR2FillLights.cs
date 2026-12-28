using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// User 12-19: "there are floating lights ... make sure if u put a light, it makes sense". The map builders add fill lights with
    /// no fixture: the accent and bounce lights, the emergency bulbs, Deadsector's street and overhead lights, Proving Grounds'
    /// shadow bounces. They are there to lift dark cover so soldiers read, and on the floor and the walls they pass as light from
    /// off screen. In the volumetric fog of the weather maps, though, each one drew a glowing ball in the middle of the air with
    /// nothing under it. At load this takes such lights out of the fog: a point or spot light with no renderer of its own (no bulb,
    /// lens or housing under it), no lamp (<see cref="LR2Lamp"/>) and no fire or particles above or under it. What they light
    /// stays as it was. Live play and <c>-lr2Look</c> picture runs only; <c>-lr2FogFills</c> keeps the old glow for a comparison.
    /// <para>12-19 (user: "very dark and the lights in the game should shine through"): the same lights fade to
    /// <c>-lr2NightFill</c> (0.4) of their strength in the dark (<see cref="WeatherSystem.Night"/>), so the light that is left comes
    /// from lamps you can see, fires and muzzles.</para>
    /// </summary>
    public static class LR2FillLights
    {
        public static int LastCount { get; private set; }

        private static bool Enabled => !LR2RunFlags.HasFlag("-lr2FogFills") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Look"));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            LastCount = 0;
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            LR2WarLights.OnMapLoaded(scene);      // B420: the lights of the war (its own switch)
            if (!Enabled) return;
            int n = 0;
            var fills = new System.Collections.Generic.List<Light>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var l in root.GetComponentsInChildren<Light>(true))
                {
                    if (l.type != LightType.Point && l.type != LightType.Spot) continue;
                    if (HasSource(l)) continue;
                    if (l.intensity > 0f) fills.Add(l);
                    if (!l.TryGetComponent(out HDAdditionalLightData hd) || !hd.affectsVolumetric) continue;
                    hd.affectsVolumetric = false;
                    n++;
                }
            LastCount = n;
            if (fills.Count > 0)
            {
                var go = new GameObject("[LR2 Fill Lights]");
                SceneManager.MoveGameObjectToScene(go, scene);
                go.AddComponent<Dimmer>().Take(fills);
            }
            if (n > 0) Debug.Log($"[LR2] {n} fill lights with no fixture no longer glow in the fog ({scene.name})");
        }

        private sealed class Dimmer : MonoBehaviour
        {
            private Light[] _lights;
            private float[] _base;
            private float _applied = 1f, _next;
            private static float? s_nightFill;
            private static float NightFill => s_nightFill ??= LR2RunFlags.Number("-lr2NightFill", 0.4f);

            public void Take(System.Collections.Generic.List<Light> lights)
            {
                _lights = lights.ToArray();
                _base = new float[_lights.Length];
                for (int i = 0; i < _lights.Length; i++) _base[i] = _lights[i].intensity;
            }

            private void Update()
            {
                if (_lights == null || Time.time < _next) return;
                _next = Time.time + 0.25f;
                float k = Mathf.Lerp(1f, NightFill, WeatherSystem.Night);
                if (Mathf.Abs(k - _applied) < 0.01f) return;
                _applied = k;
                for (int i = 0; i < _lights.Length; i++) if (_lights[i] != null) _lights[i].intensity = _base[i] * k;
            }
        }

        /// <summary>Something you can see gives this light: a renderer on it or under it, a lamp, a fire or particles near it in
        /// the hierarchy.</summary>
        private static bool HasSource(Light l)
        {
            var t = l.transform;
            if (t.GetComponentInChildren<Renderer>(true) != null) return true;
            if (t.GetComponentInParent<LR2Lamp>(true) != null || t.GetComponentInParent<FireHazard>(true) != null || t.GetComponentInParent<LR2BlastSite>(true) != null) return true;
            if (t.GetComponentInParent<ParticleSystem>(true) != null || t.GetComponentInChildren<ParticleSystem>(true) != null) return true;
            var p = t.parent;
            if (p != null)
                for (int i = 0; i < p.childCount; i++)
                {
                    var sib = p.GetChild(i);
                    if (sib != t && (sib.GetComponent<Renderer>() != null || sib.GetComponent<ParticleSystem>() != null)
                        && (sib.position - t.position).sqrMagnitude < 1f) return true;   // a bulb or a flame beside it
                }
            return false;
        }
    }
}
