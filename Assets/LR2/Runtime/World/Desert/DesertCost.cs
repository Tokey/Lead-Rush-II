using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Desert
{
    /// <summary>
    /// <c>-lr2DesertCost</c>: what the map costs. Logs triangles and shadow casters by part, then switches one part off at a time, many
    /// times in turn with the whole map, so that other load on the PC falls on both sides alike.
    /// </summary>
    public sealed class DesertCost : MonoBehaviour
    {
        private const float Skip = 0.2f, Span = 0.45f;
        private const int Rounds = 5;

        private IEnumerator Start()
        {
            yield return new WaitForSecondsRealtime(9f);
            var root = LR2Desert.Root;
            if (root == null) yield break;
            var parts = new SortedDictionary<string, List<Renderer>>();
            var stat = new SortedDictionary<string, long[]>();
            var planes = GeometryUtility.CalculateFrustumPlanes(Camera.main);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null) continue;
                var t = r.transform;
                while (t.parent != null && t.parent.parent != null && t.parent.parent.parent != root) t = t.parent;
                string key = t.name;
                if (!parts.TryGetValue(key, out var list)) { parts[key] = list = new List<Renderer>(); stat[key] = new long[5]; }
                list.Add(r);
                long tris = 0;
                for (int i = 0; i < f.sharedMesh.subMeshCount; i++) tris += f.sharedMesh.GetIndexCount(i) / 3;
                var s = stat[key];
                bool on = r.enabled && r.gameObject.activeInHierarchy;
                s[0]++; s[1] += tris;
                if (on && r.shadowCastingMode != ShadowCastingMode.Off) s[2] += tris;
                if (on && GeometryUtility.TestPlanesAABB(planes, r.bounds)) s[3] += tris;
                if (on && r.rayTracingMode != UnityEngine.Experimental.Rendering.RayTracingMode.Off) s[4] += tris;
            }
            var sb = new StringBuilder("[LR2] DESERT COST part: renderers, ktris all/shadow/in view/rays");
            foreach (var kv in stat) sb.Append($" | {kv.Key} {kv.Value[0]}, {kv.Value[1] / 1000}/{kv.Value[2] / 1000}/{kv.Value[3] / 1000}/{kv.Value[4] / 1000}");
            Debug.Log(sb.ToString());

            var states = new List<(string name, System.Action<bool> set)>();
            foreach (var kv in parts)
            {
                var list = kv.Value;
                var was = new bool[list.Count];
                states.Add(("no " + kv.Key, off =>
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i] == null) continue;
                        if (off) { was[i] = list[i].forceRenderingOff; list[i].forceRenderingOff = true; }
                        else list[i].forceRenderingOff = was[i];
                    }
                }));
            }
            var sun = RenderSettings.sun;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional && l.name == "Sun") sun = l;
            if (sun != null) states.Add(("no sun shadow", off => sun.shadows = off ? LightShadows.None : LightShadows.Soft));
            var decals = FindObjectsByType<DecalProjector>(FindObjectsSortMode.None);
            states.Add(($"no decals({decals.Length})", off => { foreach (var d in decals) if (d != null) d.enabled = !off; }));
            var effects = FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None);
            states.Add(($"no particles({effects.Length})", off => { foreach (var d in effects) if (d != null) d.forceRenderingOff = off; }));
            var camData = Camera.main.GetComponent<HDAdditionalCameraData>();
            if (camData != null)
                foreach (var field in new[] { FrameSettingsField.Volumetrics, FrameSettingsField.RayTracing, FrameSettingsField.ContactShadows, FrameSettingsField.Postprocess, FrameSettingsField.SSR })
                {
                    var f = field;
                    bool had = false;
                    states.Add(("no " + f, off =>
                    {
                        var mask = camData.renderingPathCustomFrameSettingsOverrideMask;
                        if (off) { had = camData.customRenderingSettings; camData.customRenderingSettings = true; mask.mask[(uint)f] = true; camData.renderingPathCustomFrameSettings.SetEnabled(f, false); }
                        else { mask.mask[(uint)f] = false; camData.customRenderingSettings = had; }
                        camData.renderingPathCustomFrameSettingsOverrideMask = mask;
                    }));
                }
            var every = new List<Renderer>();
            foreach (var kv in parts) every.AddRange(kv.Value);
            var were = new bool[every.Count];
            states.Add(("no whole map", off => { for (int i = 0; i < every.Count; i++) { if (off) { were[i] = every[i].forceRenderingOff; every[i].forceRenderingOff = true; } else every[i].forceRenderingOff = were[i]; } }));
            var casting = new ShadowCastingMode[every.Count];
            states.Add(("no map shadow casters", off => { for (int i = 0; i < every.Count; i++) { if (off) { casting[i] = every[i].shadowCastingMode; every[i].shadowCastingMode = ShadowCastingMode.Off; } else every[i].shadowCastingMode = casting[i]; } }));
            string only = LR2.Core.LR2RunFlags.Text("-lr2DesertCost", "");
            if (only.Length > 0 && only[0] != '-') states.RemoveAll(st => !only.Contains(st.name.Replace("no ", "").Split('(')[0]));
            states.Add(("nothing", off => { }));

            var with = new List<float>[states.Count];
            var without = new List<float>[states.Count];
            for (int i = 0; i < states.Count; i++) { with[i] = new List<float>(); without[i] = new List<float>(); }
            var all = new List<float>();
            for (int round = 0; round < Rounds; round++)
                for (int i = 0; i < states.Count; i++)
                    for (int half = 0; half < 2; half++)
                    {
                        bool off = half == (round & 1);
                        states[i].set(off);
                        float t0 = Time.realtimeSinceStartup;
                        while (Time.realtimeSinceStartup - t0 < Skip) yield return null;
                        var got = new List<float>();
                        while (Time.realtimeSinceStartup - t0 < Skip + Span) { yield return null; got.Add(Time.unscaledDeltaTime * 1000f); }
                        got.Sort();
                        if (got.Count > 0) { (off ? without[i] : with[i]).Add(got[got.Count / 2]); if (!off) all.Add(got[got.Count / 2]); }
                        if (off) states[i].set(false);
                    }
            float Mid(List<float> a) { a.Sort(); return a.Count == 0 ? 0f : a[a.Count / 2]; }
            sb = new StringBuilder($"[LR2] DESERT COST ms: whole map {Mid(all):F1}; saved by leaving out (median of {Rounds} pairs)");
            for (int i = 0; i < states.Count; i++)
            {
                var d = new List<float>();
                for (int k = 0; k < Mathf.Min(with[i].Count, without[i].Count); k++) d.Add(with[i][k] - without[i][k]);
                sb.Append($" | {states[i].name} {Mid(d):F1}");
            }
            Debug.Log(sb.ToString());
        }
    }
}
