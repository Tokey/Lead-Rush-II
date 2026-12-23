using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using LR2.Core;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// Finds what spoils the ray traced picture: <c>-lr2RtTest a,b</c> takes every renderer out of ray tracing whose name, mesh, material or
    /// shader holds one of the words (<c>*</c>: all, <c>!a</c>: all but those). With <c>-lr2ReplayCheck</c>. The log lists what is in the scene.
    /// </summary>
    public class LR2RtTest : MonoBehaviour
    {
        public static void Begin()
        {
            string w = LR2RunFlags.Text("-lr2RtTest", null);
            if (w == null) return;
            var go = new GameObject("[LR2 RtTest]");
            DontDestroyOnLoad(go);          // the trailer starts it in the menu
            go.AddComponent<LR2RtTest>()._words = w.ToLowerInvariant().Split(',');
        }
        private string[] _words;

        private IEnumerator Start()
        {
            for (int round = 0; ; round++)
            {
                int off = 0, all = 0;
                if (Array.IndexOf(_words, "#nofade") >= 0) foreach (var g in FindObjectsByType<LODGroup>()) g.fadeMode = LODFadeMode.None;
                if (Array.IndexOf(_words, "#nogroup") >= 0) foreach (var g in FindObjectsByType<LODGroup>()) g.enabled = false;
                var kinds = new Dictionary<string, int>();
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include))
                {
                    all++;
                    string text = Text(r);
                    bool hit = false, lods = r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null && mf.sharedMesh.lodCount > 1;
                    if (lods) kinds["with levels"] = kinds.TryGetValue("with levels", out int l) ? l + 1 : 1;
                    if (lods && Array.IndexOf(_words, "#force0") >= 0) r.forceMeshLod = 0;
                    if (lods && Array.IndexOf(_words, "#lods") >= 0) hit = true;
                    if (lods && Array.IndexOf(_words, "#one") >= 0) { var one = Instantiate(mf.sharedMesh); one.lodCount = 1; mf.sharedMesh = one; }
                    if (mf != null && mf.sharedMesh != null)
                    {
                        // by the numbers of the normals: #snorm16batched, #float16single, ...
                        string kind = "#" + mf.sharedMesh.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.Normal).ToString().ToLowerInvariant() + (r.isPartOfStaticBatch ? "batched" : "single");
                        hit |= Array.IndexOf(_words, kind) >= 0;
                    }
                    foreach (string w in _words)
                        hit |= w[0] == '#' ? hit : w == "*" || (w.StartsWith("!") ? !text.Contains(w.Substring(1)) : text.Contains(w));
                    if (hit) { r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off; off++; }
                    else if (r.enabled && r.gameObject.activeInHierarchy && r.rayTracingMode != UnityEngine.Experimental.Rendering.RayTracingMode.Off)
                        foreach (var m in r.sharedMaterials) { string k = m != null ? m.shader.name + " | " + m.name : "none"; kinds[k] = kinds.TryGetValue(k, out int n) ? n + 1 : 1; }
                }
                if (round == 4) { foreach (var g in FindObjectsByType<MeshRenderer>().Where(x => x.name.StartsWith("LR2D_")).GroupBy(x => System.Text.RegularExpressions.Regex.Replace(x.name, "[-0-9]+", "#") + " / " + (x.sharedMaterial != null ? x.sharedMaterial.name : ""))) Debug.Log("[LR2] RTNAME " + g.Key + " x" + g.Count()); }
                if (round == 4) foreach (var g in FindObjectsByType<LODGroup>().GroupBy(x => x.fadeMode + " " + x.lodCount + " " + (x.GetComponentInChildren<MeshRenderer>() is MeshRenderer mr && mr.sharedMaterial != null ? mr.sharedMaterial.name + (mr.isPartOfStaticBatch ? " batched" : "") : ""))) Debug.Log("[LR2] RTGROUP " + g.Key + " x" + g.Count());
                if (round == 4) foreach (var g in FindObjectsByType<MeshRenderer>().Where(x => x.GetComponent<MeshFilter>()?.sharedMesh != null).GroupBy(x => string.Join(" ", x.GetComponent<MeshFilter>().sharedMesh.GetVertexAttributes().Select(v => v.attribute.ToString().Substring(0, 3) + v.attribute.ToString().Last() + ":" + v.format + "x" + v.dimension + "/" + v.stream)) + (x.isPartOfStaticBatch ? " BATCHED" : "")))
                    Debug.Log("[LR2] RTLAYOUT x" + g.Count() + " " + g.Key + " | " + string.Join(", ", g.Where(x => x.sharedMaterial != null).Select(x => x.sharedMaterial.name.Replace(" (WetRuntime", "").Replace("M_LR2_", "")).Distinct().Take(12)) + " | " + string.Join(", ", g.Select(x => x.GetComponent<MeshFilter>().sharedMesh.name).Distinct().Take(4)));
                if (round == 4)
                {
                    Debug.Log($"[LR2] RTTEST {off} of {all} renderers out");
                    foreach (var k in kinds.OrderBy(k => k.Key, StringComparer.Ordinal)) Debug.Log($"[LR2] RTTEST in: {k.Key} x{k.Value}");
                    foreach (var f in FindObjectsByType<MeshFilter>()) Check(f);
                }
                yield return new WaitForSecondsRealtime(0.4f);
            }
        }

        private static readonly HashSet<Mesh> s_seen = new HashSet<Mesh>();
        private static void Check(MeshFilter f)
        {
            var m = f.sharedMesh;
            if (m == null || !s_seen.Add(m)) return;
            if (!m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal) || !m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent)
                || !m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0))
                Debug.Log($"[LR2] RTTEST mesh {m.name} of {f.name}: normal {m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal)}, tangent {m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent)}, uv {m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0)}");
        }

        private static string Text(Renderer r)
        {
            string s = r.name + "|" + r.GetType().Name;
            if (r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null) s += "|" + f.sharedMesh.name;
            foreach (var m in r.sharedMaterials) if (m != null) s += "|" + m.name + "|" + m.shader.name;
            return s.ToLowerInvariant();
        }
    }
}
