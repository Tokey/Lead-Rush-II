using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Moon
{
    /// <summary>What costs a frame on the moon (<c>-lr2MoonPerf</c>): switches one group of things off at a time, in turn and
    /// several times over, so that all see the same load on the PC. A MOON PERF line for every measure.</summary>
    public sealed class MoonPerf : MonoBehaviour
    {
        private readonly List<(string name, Action<bool> set)> _tries = new List<(string, Action<bool>)>();
        private Volume _fx;

        private void Toggle<T>(string name, IEnumerable<T> things, Action<T, bool> set)
        {
            var list = new List<T>(things);
            _tries.Add((name, on => { foreach (var t in list) set(t, on); }));
        }

        private IEnumerator Start()
        {
            yield return new WaitForSeconds(14f);
            var all = LR2Moon.Root.GetComponentsInChildren<MeshRenderer>(true);
            var tris = new SortedDictionary<string, long>();
            foreach (var r in all)
            {
                var f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null) continue;
                var p = r.name.Split('_');
                string key = p.Length > 1 ? p[0] + "_" + p[1] : p[0];
                long n = 0;
                for (int i = 0; i < f.sharedMesh.subMeshCount; i++) n += (long)f.sharedMesh.GetIndexCount(i) / 3;
                tris[key] = tris.TryGetValue(key, out var had) ? had + n : n;
            }
            var sb = new StringBuilder($"[LR2] MOON PERF renderers {all.Length}, triangles:");
            foreach (var kv in tris) sb.Append($" {kv.Key}={kv.Value}");
            Debug.Log(sb.ToString());

            List<MeshRenderer> Named(params string[] keys)
            {
                var l = new List<MeshRenderer>();
                foreach (var r in all) foreach (var k in keys) if (r.name.Contains(k)) { l.Add(r); break; }
                return l;
            }
            _tries.Add(("base", on => { }));
            _tries.Add(("sunShadow", on => MoonKeeper.NoShadow = !on));
            var lamps = new List<Light>();
            foreach (var l in LR2Moon.Root.GetComponentsInChildren<Light>()) if (l.enabled) lamps.Add(l);
            Toggle("lamps", lamps, (l, on) => l.enabled = on);
            Toggle("glass", Named("Glass"), (r, on) => r.enabled = on);
            Toggle("bags", Named("_Bag_"), (r, on) => r.enabled = on);
            Toggle("hulls", Named("_Hull", "_Rubber_"), (r, on) => r.enabled = on);
            Toggle("rocks", Named("_Rock_", "_Grit_"), (r, on) => r.enabled = on);
            Toggle("ground", Named("MoonGround"), (r, on) => r.enabled = on);
            Toggle("mountains", Named("MoonMountains", "Ring_", "Far_"), (r, on) => r.enabled = on);
            Toggle("allMoon", all, (r, on) => r.enabled = on);
            Toggle("decals", LR2Moon.Root.GetComponentsInChildren<DecalProjector>(), (d, on) => d.enabled = on);
            Toggle("probes", FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None), (p, on) => p.enabled = on);
            var shadowed = new List<(MeshRenderer, ShadowCastingMode)>();
            foreach (var r in all) if (r.shadowCastingMode != ShadowCastingMode.Off) shadowed.Add((r, r.shadowCastingMode));
            Toggle("casters", shadowed, (t, on) => t.Item1.shadowCastingMode = on ? t.Item2 : ShadowCastingMode.Off);
            var traced = new List<(MeshRenderer, UnityEngine.Experimental.Rendering.RayTracingMode)>();
            foreach (var r in all) traced.Add((r, r.rayTracingMode));
            Toggle("traced", traced, (t, on) => t.Item1.rayTracingMode = on ? t.Item2 : UnityEngine.Experimental.Rendering.RayTracingMode.Off);

            var go = new GameObject("MoonPerfFx");
            _fx = go.AddComponent<Volume>();
            _fx.isGlobal = true;
            _fx.priority = 200f;
            var p2 = ScriptableObject.CreateInstance<VolumeProfile>();
            _fx.sharedProfile = p2;
            _fx.enabled = false;
            void Fx(string name, Action<VolumeProfile> set)
            {
                _tries.Add((name, on =>
                {
                    if (on) { _fx.enabled = false; p2.components.Clear(); }
                    else { p2.components.Clear(); set(p2); _fx.enabled = true; }
                    p2.isDirty = true;
                }
                ));
            }
            Fx("ssr", p => p.Add<ScreenSpaceReflection>(false).enabled.Override(false));
            Fx("gi", p => p.Add<GlobalIllumination>(false).enable.Override(false));
            Fx("ao", p => p.Add<ScreenSpaceAmbientOcclusion>(false).intensity.Override(0f));
            Fx("contact", p => p.Add<ContactShadows>(false).enable.Override(false));
            Fx("shadow60", p => p.Add<HDShadowSettings>(false).maxShadowDistance.Override(60f));

            var times = new List<float>(512);
            for (; ; )
            {
                foreach (var (name, set) in _tries)
                {
                    set(false);
                    yield return new WaitForSeconds(0.3f);
                    times.Clear();
                    float began = Time.time;
                    while (Time.time - began < 0.8f) { times.Add(Time.unscaledDeltaTime); yield return null; }
                    set(true);
                    times.Sort();
                    var cam = Camera.main;
                    Debug.Log($"[LR2] MOON PERF {name} {times[times.Count / 2] * 1000f:0.00} at {(cam != null ? cam.transform.position.ToString("F0") : "-")}");
                }
            }
        }
    }
}
