using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.City
{
    // In a file of its own with its own name: the bake saves this component in the scene, and Unity links a saved script by the name of its file.
    /// <summary>What of the dressing lives at run time, in the trial and in the baked scene alike: starts the lights and fires of the war, the steam, the
    /// floor marks, and flies the drones.</summary>
    public sealed class CityDressingLife : MonoBehaviour
    {
        private readonly List<Transform> _drones = new List<Transform>();
        private readonly List<Light> _beams = new List<Light>();

        private void Start()
        {
            if (!Application.isPlaying) return;
            var loose = transform.Find("Loose");
            for (int i = 0; loose != null && i < CityDressing.Patrols.Length; i++) { var d = loose.Find("Drone_" + i); if (d != null) _drones.Add(d); }
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (LR2RunFlags.IsAutomatedRun && !LR2RunFlags.HasFlag("-lr2Look") && !LR2RunFlags.HasFlag("-lr2WarLights")) return;
            LR2WarLights.City(gameObject.scene);
            LR2Places.CityGround(gameObject.scene);
            var lib = LR2FxLibrary.Instance; int n = 0;
            foreach (var j in CityDressing.Jets())
            {
                n++;
                // steam that only rises drifts and rolls (a pressure jet out of a stack was a string of white dots at dusk); a cut pipe blows
                if (j.way.y > 0.9f && LR2SmokeColumns.Enabled) LR2SmokeColumns.Add(transform, j.at - Vector3.up * 0.12f, (j.strength > 0.9f ? 3.4f : 2.2f) + 1.4f * LR2FireKit.Rnd(4260, n), false, j.strength > 0.9f ? 0.5f : 0.36f, 0f, 4260 + n).Pale = true;
                else if (lib != null) LR2SteamLeak.Create(lib, transform, j.at, j.way, 4260 + n, LR2SteamLeak.FullReach * j.strength);
            }
            // the lamps the trial hung into the station until these were there
            foreach (var l in FindObjectsByType<Light>())
            {
                if (l.name == "TrialLamp") l.gameObject.SetActive(false);
                else if (l.name == "StreetLight") _street.Add(l);
                else if (l.name == "StationLight") _station.Add(l);
                else if (l.name == "RoomLight") _room.Add((l, l.intensity, OffTheWalls(l.transform)));
            }
            StartCoroutine(Darkness());
            if (LR2RunFlags.HasFlag("-lr2CityDressCost")) StartCoroutine(Cost());
            foreach (var d in _drones)
            {
                var go = new GameObject("Beam"); go.SetActive(false); go.transform.SetParent(d, false); go.transform.localPosition = new Vector3(0f, -0.24f, 0.18f); go.transform.localRotation = Quaternion.Euler(62f, 0f, 0f);
                var l = go.AddComponent<Light>(); l.type = LightType.Spot; l.color = new Color(0.86f, 0.93f, 1f); l.spotAngle = 24f; l.innerSpotAngle = 10f; l.range = 46f; l.shadows = LightShadows.None;
                var hd = go.AddComponent<HDAdditionalLightData>(); hd.affectsVolumetric = true; hd.volumetricDimmer = 0.06f; l.lightUnit = LightUnit.Candela; l.intensity = 700000f; go.SetActive(true); _beams.Add(l);
            }
        }

        private readonly List<Light> _street = new List<Light>(), _station = new List<Light>();
        private readonly List<(Light lamp, float day, float room)> _room = new List<(Light, float, float)>();

        /// <summary>A battery lamp stands on a table at the wall, and in the storm its light grows sevenfold: 25 cm from the plaster that
        /// burned a white hole into the wall, far brighter than the lamp itself. The light (not the lamp) is moved out to a metre from
        /// every wall; where the room is too narrow for that, the share of the storm's strength it keeps is returned (1: all of it).</summary>
        private static float OffTheWalls(Transform light)
        {
            const float Clear = 1f;
            const int Rays = 16;
            Vector3 at = light.position;
            float near = Clear;
            for (int pass = 0; pass < 4; pass++)
            {
                Vector3 push = Vector3.zero;
                near = Clear;
                for (int k = 0; k < Rays; k++)
                {
                    Vector3 way = Quaternion.Euler(0f, k * 360f / Rays, 0f) * Vector3.forward;
                    if (!Physics.Raycast(at, way, out var wall, Clear, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                    push -= way * (Clear - wall.distance);
                    near = Mathf.Min(near, wall.distance);
                }
                if (pass == 3 || near > 0.9f * Clear || push.sqrMagnitude < 0.001f) break;
                push = push.normalized * Mathf.Min(Clear - near, 0.5f);
                if (Physics.Linecast(at, at + push, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) break;
                at += push;
            }
            light.position = at;
            return Mathf.Clamp(near * near / (Clear * Clear), 0.15f, 1f);
        }

        /// <summary>The picture of the storm is made dark by its exposure, so a lamp of one strength is a hint at dusk and nothing in the storm:
        /// the lamps grow with the darkness.</summary>
        private System.Collections.IEnumerator Darkness()
        {
            var wait = new WaitForSeconds(0.2f);
            // the lit windows of the town as well: seen by day as a yellow pane, in the storm as light
            var panes = new Dictionary<Material, Color>(); var walls = new HashSet<Material>();
            foreach (var r in transform.root.GetComponentsInChildren<MeshRenderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && !panes.ContainsKey(m) && m.name.StartsWith("M_City_", System.StringComparison.Ordinal) && m.HasProperty("_EmissiveColorMap") && m.GetTexture("_EmissiveColorMap") != null) panes[m] = m.GetColor("_EmissiveColor");
                    else if (m != null && m.HasProperty("_UnlitColor") && m.name.StartsWith("M_City_Dress_Screen", System.StringComparison.Ordinal)) walls.Add(m);
            float shown = -1f, beam = LR2RunFlags.Number("-lr2CityBeamNight", 5000000f), screen = LR2RunFlags.Number("-lr2CityScreenNight", 3.4f);
            while (true)
            {
                float night = WeatherSystem.Night;
                foreach (var l in _street) if (l != null) l.intensity = Mathf.Lerp(CityDressing.StreetCandela, LR2RunFlags.Number("-lr2CityLampNight", 11000000f), night);
                foreach (var l in _station) if (l != null) l.intensity = Mathf.Lerp(CityDressing.StationCandela, 260000f, night);
                foreach (var l in _room) if (l.lamp != null) l.lamp.intensity = l.day * Mathf.Lerp(1f, Mathf.Max(1f, 7f * l.room), night);
                foreach (var l in _beams) if (l != null) l.intensity = Mathf.Lerp(700000f, beam, night);
                if (Mathf.Abs(night - shown) > 0.02f) { shown = night; foreach (var m in walls) if (m != null) m.SetColor("_UnlitColor", Color.white * Mathf.Lerp(1.5f, screen, night)); foreach (var p in panes) if (p.Key != null) p.Key.SetColor("_EmissiveColor", p.Value * Mathf.Lerp(1f, 20f, night)); }
                yield return wait;
            }
        }

        private void OnDestroy() { if (gameObject.scene.name != CityPlan.SceneName) DressSkins.Forget(); }

        /// <summary>For the check (<c>-lr2CityDressCost</c>): everything drawn of the dressing on and off in turns, both frame times in the log.</summary>
        private System.Collections.IEnumerator Cost()
        {
            yield return new WaitForSeconds(12f);
            var clock = System.Diagnostics.Stopwatch.StartNew(); var order = new System.Random(5); var times = new[] { new List<float>(), new List<float>() };
            var mine = new List<Renderer>(GetComponentsInChildren<Renderer>(true)); var lights = new List<Light>(GetComponentsInChildren<Light>(true));
            for (int turn = 1; ; turn++)
            {
                int on = order.Next(2); foreach (var r in mine) if (r != null) r.forceRenderingOff = on == 0; foreach (var l in lights) if (l != null) l.enabled = on == 1;
                for (int i = 0; i < 24; i++) { clock.Restart(); yield return null; if (i >= 12) times[on].Add((float)clock.Elapsed.TotalMilliseconds); }
                if (turn % 20 != 0) continue;
                var a = times[0].ToArray(); var b = times[1].ToArray(); System.Array.Sort(a); System.Array.Sort(b);
                if (a.Length > 0 && b.Length > 0) Debug.Log($"[LR2] CITY dressing cost: off median {a[a.Length / 2]:F2} quarter {a[a.Length / 4]:F2} ({a.Length}), on median {b[b.Length / 2]:F2} quarter {b[b.Length / 4]:F2} ({b.Length}) ms");
            }
        }

        private void Update()
        {
            float t = Time.time;
            for (int i = 0; i < _drones.Count; i++)
            {
                if (_drones[i] == null) continue; var p = CityDressing.DroneAt(i, t, out var q); _drones[i].SetPositionAndRotation(p, q);
                if (i < _beams.Count) _beams[i].transform.localRotation = Quaternion.Euler(62f + 16f * Mathf.Sin(t * 0.37f + i), 24f * Mathf.Sin(t * 0.23f + i * 2f), 0f);
            }
        }
    }
}
