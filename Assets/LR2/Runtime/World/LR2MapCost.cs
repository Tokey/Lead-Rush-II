using System.Collections;
using System.Collections.Generic;
using System.Text;
using LR2.Core;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// <c>-lr2MapCost</c> (jungle and desert; with <c>-lr2QaViews</c> and a long <c>-lr2QaViewSecs</c>): what the map costs at a fixed
    /// view. For every view: triangles and shadow casters by part, then one part is switched off at a time, many times in turn with the
    /// whole map, so that other load on the PC falls on both sides alike. The counted triangles and draws do not depend on the load at
    /// all. A list of names behind the switch measures only those.
    /// </summary>
    public sealed class LR2MapCost : MonoBehaviour
    {
        private const float Skip = 0.15f, Span = 0.3f;
        private const int Rounds = 5;

        public Transform root;
        public string map;
        /// <summary>Things that are not renderers (plants drawn by hand): name and switch.</summary>
        public readonly List<(string name, System.Action<bool> off)> extra = new List<(string, System.Action<bool>)>();

        private ProfilerRecorder _tris, _draws, _casters;
        private readonly FrameTiming[] _timing = new FrameTiming[1];

        private void OnDestroy() { _tris.Dispose(); _draws.Dispose(); _casters.Dispose(); }

        private static long Tris(Renderer r)
        {
            var f = r.GetComponent<MeshFilter>();
            if (f == null || f.sharedMesh == null) return 0;
            long tris = 0;
            for (int i = 0; i < f.sharedMesh.subMeshCount; i++) tris += f.sharedMesh.GetIndexCount(i) / 3;
            return tris;
        }

        private IEnumerator Start()
        {
            _tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _casters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
            yield return new WaitForSecondsRealtime(8f);
            var last = Vector3.one * 999f;
            while (true)
            {
                var cam = LR2Math.CachedMainCamera();
                if (cam == null || (cam.transform.position - last).sqrMagnitude < 4f) { yield return null; continue; }
                last = cam.transform.position;
                yield return new WaitForSecondsRealtime(2.5f);
                cam = LR2Math.CachedMainCamera();
                if (cam == null) continue;
                last = cam.transform.position;
                yield return Measure(cam, last);
            }
        }

        private IEnumerator Measure(Camera cam, Vector3 at)
        {
            if (root == null) yield break;
            var parts = new SortedDictionary<string, List<Renderer>>();
            var stat = new SortedDictionary<string, long[]>();
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                long tris = Tris(r);
                if (tris == 0) continue;
                // the child of Structures, Props ... ; one step deeper for a part that holds parts
                var t = r.transform;
                while (t.parent != null && t.parent.parent != null && t.parent.parent.parent != root) t = t.parent;
                string key = t.name;
                if (!parts.TryGetValue(key, out var list)) { parts[key] = list = new List<Renderer>(); stat[key] = new long[6]; }
                list.Add(r);
                var s = stat[key];
                bool on = r.enabled && r.gameObject.activeInHierarchy;
                s[0]++; s[1] += tris;
                if (!on) continue;
                if (r.shadowCastingMode != ShadowCastingMode.Off) s[2] += tris;
                if (GeometryUtility.TestPlanesAABB(planes, r.bounds)) { s[3] += tris; s[5] += r.sharedMaterials.Length; }
                if (r.rayTracingMode != UnityEngine.Experimental.Rendering.RayTracingMode.Off) s[4] += tris;
            }
            var sb = new StringBuilder($"[LR2] {map} COST at {at:F0} part: renderers, ktris all/shadow/in view/rays, draws in view");
            foreach (var kv in stat) sb.Append($" | {kv.Key} {kv.Value[0]}, {kv.Value[1] / 1000}/{kv.Value[2] / 1000}/{kv.Value[3] / 1000}/{kv.Value[4] / 1000}, {kv.Value[5]}");
            Debug.Log(sb.ToString());

            var states = new List<(string name, System.Action<bool> set)> { ("nothing", off => { }) };
            foreach (var kv in parts)
            {
                if (stat[kv.Key][1] < 2000) continue;
                var list = kv.Value;
                var was = new bool[list.Count];
                states.Add((kv.Key, off =>
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i] == null) continue;
                        if (off) { was[i] = list[i].forceRenderingOff; list[i].forceRenderingOff = true; }
                        else list[i].forceRenderingOff = was[i];
                    }
                }));
            }
            states.AddRange(extra);
            var every = new List<Renderer>();
            foreach (var kv in parts) every.AddRange(kv.Value);
            var were = new bool[every.Count];
            states.Add(("whole map", off => { for (int i = 0; i < every.Count; i++) { if (off) { were[i] = every[i].forceRenderingOff; every[i].forceRenderingOff = true; } else every[i].forceRenderingOff = were[i]; } foreach (var x in extra) x.off(off); }));
            var casting = new ShadowCastingMode[every.Count];
            states.Add(("map shadow casters", off => { for (int i = 0; i < every.Count; i++) { if (off) { casting[i] = every[i].shadowCastingMode; every[i].shadowCastingMode = ShadowCastingMode.Off; } else every[i].shadowCastingMode = casting[i]; } }));
            Light sun = null;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional && l.name == "Sun") sun = l;
            if (sun != null) states.Add(("sun shadow", off => sun.shadows = off ? LightShadows.None : LightShadows.Soft));
            var decals = FindObjectsByType<DecalProjector>(FindObjectsSortMode.None);
            states.Add(($"decals({decals.Length})", off => { foreach (var d in decals) if (d != null) d.enabled = !off; }));
            var mist = FindObjectsByType<LocalVolumetricFog>(FindObjectsSortMode.None);
            states.Add(($"mist({mist.Length})", off => { foreach (var d in mist) if (d != null) d.enabled = !off; }));
            var effects = FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None);
            states.Add(($"particles({effects.Length})", off => { foreach (var d in effects) if (d != null) d.forceRenderingOff = off; }));
            var camData = cam.GetComponent<HDAdditionalCameraData>();
            if (camData != null)
                foreach (var field in new[] { FrameSettingsField.Volumetrics, FrameSettingsField.RayTracing, FrameSettingsField.ContactShadows, FrameSettingsField.SSR, FrameSettingsField.Refraction, FrameSettingsField.TransparentObjects })
                {
                    var f = field;
                    bool had = false;
                    states.Add((f.ToString(), off =>
                    {
                        var mask = camData.renderingPathCustomFrameSettingsOverrideMask;
                        if (off) { had = camData.customRenderingSettings; camData.customRenderingSettings = true; mask.mask[(uint)f] = true; camData.renderingPathCustomFrameSettings.SetEnabled(f, false); }
                        else { mask.mask[(uint)f] = false; camData.customRenderingSettings = had; }
                        camData.renderingPathCustomFrameSettingsOverrideMask = mask;
                    }));
                }
            string only = LR2RunFlags.Text("-lr2MapCost", "");
            if (only.Length > 0 && only[0] != '-') states.RemoveAll(st => st.name != "nothing" && !only.Contains(st.name.Split('(')[0]));

            int n = states.Count;
            var gain = new List<float>[n]; var card = new List<float>[n];
            var counts = new long[n, 3];
            for (int i = 0; i < n; i++) { gain[i] = new List<float>(); card[i] = new List<float>(); }
            var all = new List<float>(); var allCard = new List<float>();
            long tris0 = 0, draws0 = 0, casters0 = 0;
            bool moved = false;
            int round = 0;
            for (; round < Rounds && !moved; round++)
                for (int i = 0; i < n && !moved; i++)
                {
                    float[] ms = new float[2], gpu = new float[2];
                    for (int half = 0; half < 2; half++)
                    {
                        bool off = half == (round & 1);
                        if (off) states[i].set(true);
                        float t0 = Time.realtimeSinceStartup;
                        while (Time.realtimeSinceStartup - t0 < Skip) yield return null;
                        var got = new List<float>(); var gg = new List<float>();
                        while (Time.realtimeSinceStartup - t0 < Skip + Span)
                        {
                            yield return null;
                            got.Add(Time.unscaledDeltaTime * 1000f);
                            FrameTimingManager.CaptureFrameTimings();
                            if (FrameTimingManager.GetLatestTimings(1, _timing) > 0 && _timing[0].gpuFrameTime > 0.01) gg.Add((float)_timing[0].gpuFrameTime);
                        }
                        ms[off ? 1 : 0] = Mid(got); gpu[off ? 1 : 0] = Mid(gg);
                        if (off) { counts[i, 0] = _tris.LastValue; counts[i, 1] = _draws.LastValue; counts[i, 2] = _casters.LastValue; states[i].set(false); }
                        else { all.Add(ms[0]); allCard.Add(gpu[0]); tris0 = _tris.LastValue; draws0 = _draws.LastValue; casters0 = _casters.LastValue; }
                    }
                    gain[i].Add(ms[0] - ms[1]); card[i].Add(gpu[0] - gpu[1]);
                    moved = cam == null || (cam.transform.position - at).sqrMagnitude > 4f;
                }
            sb = new StringBuilder($"[LR2] {map} COST at {at:F0} ms: frame {Mid(all):F1}, card {Mid(allCard):F1}, {tris0 / 1000}k tris {draws0} draws {casters0} casters; leaving out saves frame/card ms, ktris, draws (median of {round} pairs)");
            for (int i = 0; i < n; i++)
                sb.Append($" | {states[i].name} {Mid(gain[i]):F1}/{Mid(card[i]):F1}, {(tris0 - counts[i, 0]) / 1000}, {draws0 - counts[i, 1]}");
            Debug.Log(sb.ToString());
        }

        private static float Mid(List<float> a) { if (a.Count == 0) return 0f; var b = new List<float>(a); b.Sort(); return b[b.Count / 2]; }
    }
}
