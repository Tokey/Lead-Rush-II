using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;

namespace LR2.Core
{
    /// <summary>
    /// 12-25, for checks (<c>-lr2MemCensus</c> with <c>-lr2ExpRun</c>): what the game holds in memory after each match, by kind, and which
    /// names have grown most since the first census of the same map. Written to find what piles up over an evening.
    /// </summary>
    internal static class LR2MemoryCensus
    {
        public static bool Wanted => LR2Edition.Research && LR2RunFlags.HasFlag("-lr2MemCensus");

        private static readonly Dictionary<string, Dictionary<string, (int n, long b)>> s_first = new Dictionary<string, Dictionary<string, (int, long)>>();

        // -lr2MemKeep Shader,Mesh,Material: holds on to every object of these kinds, so that the next map load finds them still there
        private static readonly HashSet<UnityEngine.Object> s_kept = new HashSet<UnityEngine.Object>();
        private static void Keep(string label)
        {
            string list = LR2RunFlags.Text("-lr2MemKeep", null);
            if (list == null) return;
            foreach (string kind in list.Split(','))
            {
                int all = 0, fresh = 0;
                var sb = new StringBuilder();
                foreach (var o in Resources.FindObjectsOfTypeAll<UnityEngine.Object>())
                {
                    if (o == null || !string.Equals(o.GetType().Name, kind, StringComparison.OrdinalIgnoreCase)) continue;
                    all++;
                    if (!s_kept.Add(o)) continue;
                    if (++fresh <= 12) sb.Append(" | " + o.name);
                }
                Debug.Log($"[LR2] MEMKEEP {label} {kind}: {all} there, {fresh} new{sb}");
            }
        }

        /// <summary>What <c>-lr2RtTest</c> left in ray tracing, by kind of renderer, normals and material.</summary>
        private static void StillTraced(string label)
        {
            var kinds = new Dictionary<string, (int n, long tris)>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>())
            {
                if (!r.enabled || r.rayTracingMode == UnityEngine.Experimental.Rendering.RayTracingMode.Off) continue;
                string kind = r.GetType().Name;
                long tris = 0;
                Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;
                if (mesh != null)
                {
                    kind += " " + mesh.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.Normal) + (r.isPartOfStaticBatch ? " batched" : " single") + " lods " + mesh.lodCount;
                    for (int i = 0; i < mesh.subMeshCount; i++) tris += mesh.GetIndexCount(i) / 3;
                }
                else kind += " no mesh";
                kind += " " + r.rayTracingMode + " | " + (r.sharedMaterial != null ? r.sharedMaterial.shader.name : "no material");
                kinds.TryGetValue(kind, out var k);
                kinds[kind] = (k.n + 1, k.tris + tris);
            }
            Debug.Log($"[LR2] STILLTRACED {label}: " + string.Join("; ", kinds.OrderByDescending(k => k.Value.tris).Select(k => $"{k.Key} x{k.Value.n} {k.Value.tris / 1000}k")));
        }

        /// <summary><c>-lr2MemLeave off|destroy|empty</c>: before the next map is loaded the old one is taken out of ray tracing, its renderers
        /// are destroyed, or an empty scene is shown for a few frames. True when it does the loading.</summary>
        public static bool LoadMap(string scene)
        {
            string how = Wanted ? LR2RunFlags.Text("-lr2MemLeave", null) : null;
            if (how == null) return false;
            var go = new GameObject("[LR2 MemLeave]");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Leaver>().StartCoroutine(Leave(go, how, scene));
            return true;
        }
        private sealed class Leaver : MonoBehaviour { }
        private static System.Collections.IEnumerator Leave(GameObject me, string how, string scene)
        {
            int n = 0;
            if (how != "empty")
                foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
                {
                    n++;
                    if (how == "off") r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                    else UnityEngine.Object.Destroy(r);
                }
            for (int i = 0; i < 12; i++) yield return null;
            if (how == "empty")
            {
                var old = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                var none = UnityEngine.SceneManagement.SceneManager.CreateScene("LR2 empty " + Time.frameCount);
                UnityEngine.SceneManagement.SceneManager.SetActiveScene(none);
                yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(old);
                yield return Resources.UnloadUnusedAssets();
                for (int i = 0; i < 12; i++) yield return null;
            }
            Debug.Log($"[LR2] MEMLEAVE {how}, {n} renderers");
            UnityEngine.SceneManagement.SceneManager.LoadScene(scene);
            UnityEngine.Object.Destroy(me);
        }

        // -lr2MemSizes (with -lr2MemCensus): the same census in detail: every texture and mesh by name with its size worked out from its shape (the player's
        // own count leaves textures out), the managed heap, and what an aggressive collection gives back
        private static void Probe(string label)
        {
            if (!LR2RunFlags.HasFlag("-lr2MemSizes")) return;
            string dir = LR2RunFlags.Text("-lr2OutDir", ".");
            var rows = new StringBuilder("kind\tname\tw\th\td\tmips\tformat\treadable\tbytes\n");
            foreach (var o in Resources.FindObjectsOfTypeAll<UnityEngine.Object>())
            {
                if (o is Texture t)
                {
                    int d = t is Texture2DArray a ? a.depth : t is Texture3D v ? v.depth : t is Cubemap ? 6 : t is CubemapArray c ? c.cubemapCount * 6 :
                            t is RenderTexture r0 ? r0.volumeDepth * (r0.dimension == UnityEngine.Rendering.TextureDimension.Cube || r0.dimension == UnityEngine.Rendering.TextureDimension.CubeArray ? 6 : 1) : 1;
                    long b = 0;
                    var f = t.graphicsFormat;
                    var rt = t as RenderTexture;
                    for (int m = 0; m < Mathf.Max(1, t.mipmapCount); m++)
                    {
                        int w = Mathf.Max(1, t.width >> m), h = Mathf.Max(1, t.height >> m);
                        if (f != UnityEngine.Experimental.Rendering.GraphicsFormat.None) b += (long)UnityEngine.Experimental.Rendering.GraphicsFormatUtility.ComputeMipmapSize(w, h, f) * (t is Texture3D ? Mathf.Max(1, d >> m) : d);
                    }
                    if (rt != null && rt.depthStencilFormat != UnityEngine.Experimental.Rendering.GraphicsFormat.None) b += (long)t.width * t.height * 4 * d;
                    if (rt != null) b *= Mathf.Max(1, rt.antiAliasing);
                    string fmt = rt != null && f == UnityEngine.Experimental.Rendering.GraphicsFormat.None ? rt.depthStencilFormat.ToString() : f.ToString();
                    rows.Append($"{t.GetType().Name}\t{t.name}\t{t.width}\t{t.height}\t{d}\t{t.mipmapCount}\t{fmt}\t{(t.isReadable && rt == null ? 1 : 0)}\t{(rt != null && !rt.IsCreated() ? 0 : b)}\n");
                }
                else if (o is Mesh me)
                    rows.Append($"Mesh\t{me.name}\t{me.vertexCount}\t{me.subMeshCount}\t{me.blendShapeCount}\t0\t-\t{(me.isReadable ? 1 : 0)}\t{Profiler.GetRuntimeMemorySizeLong(me)}\n");
                else if (o is AudioClip au)
                    rows.Append($"AudioClip\t{au.name}\t{au.samples}\t{au.channels}\t{au.frequency}\t0\t{au.loadType}/{au.loadState}\t{(au.preloadAudioData ? 1 : 0)}\t{(long)au.samples * au.channels * 2}\n");
                else if (o is TextAsset ta)
                    rows.Append($"TextAsset\t{ta.name}\t0\t0\t0\t0\t-\t0\t{ta.dataSize}\n");
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "probe_" + label.Replace(' ', '_') + ".tsv"), rows.ToString());
            Heap(label + " as it is");
            GC.Collect(2, GCCollectionMode.Forced, true);
            Heap(label + " collected");
            GC.Collect(2, GCCollectionMode.Aggressive, true, true);
            Heap(label + " aggressive");
        }

        private static void Heap(string label)
        {
            var i = GC.GetGCMemoryInfo();
            long process;
            using (var me = System.Diagnostics.Process.GetCurrentProcess()) process = me.PrivateMemorySize64;
            Debug.Log(FormattableString.Invariant($"[LR2] HEAP {label}: process {process >> 20} MB, committed {i.TotalCommittedBytes >> 20} MB, heap {i.HeapSizeBytes >> 20} MB, fragmented {i.FragmentedBytes >> 20} MB, live {GC.GetTotalMemory(false) >> 20} MB, engine used {Profiler.GetTotalAllocatedMemoryLong() >> 20} reserved {Profiler.GetTotalReservedMemoryLong() >> 20}"));
        }

        public static void Take(string map, string label)
        {
            Keep(label);
            Probe(label);
            Debug.Log($"[LR2] MEMRT {label}: ray tracing {LR2RayTracingController.DxrActive}, structure holds {LR2.World.LR2RenderProbes.RtasInstances()}, frame {Time.frameCount}, passes {LR2.World.LR2RenderProbes.RayState()}");
            if (LR2RunFlags.Text("-lr2RtTest", null) != null) StillTraced(label);
            var names = new Dictionary<string, (int n, long b)>();
            var kinds = new Dictionary<string, (int n, long b)>();
            foreach (var o in Resources.FindObjectsOfTypeAll<UnityEngine.Object>())
            {
                if (o == null) continue;
                string kind = o is ScriptableObject ? "ScriptableObject" : o is MonoBehaviour ? "Script" : o.GetType().Name;
                long bytes = o is Component || o is GameObject ? 0 : Profiler.GetRuntimeMemorySizeLong(o);
                kinds.TryGetValue(kind, out var k);
                kinds[kind] = (k.n + 1, k.b + bytes);
                string key = o is MonoBehaviour || o is ScriptableObject ? o.GetType().Name : kind + " " + Plain(o.name);
                names.TryGetValue(key, out var e);
                names[key] = (e.n + 1, e.b + bytes);
            }
            const float MB = 1f / 1048576f;
            var sb = new StringBuilder();
            long process;
            using (var me = System.Diagnostics.Process.GetCurrentProcess()) process = me.PrivateMemorySize64;
            sb.Append(FormattableString.Invariant($"[LR2] MEMORY {label} {map}: process {process * MB:0} MB, used {Profiler.GetTotalAllocatedMemoryLong() * MB:0} MB, reserved {Profiler.GetTotalReservedMemoryLong() * MB:0} MB, graphics {Profiler.GetAllocatedMemoryForGraphicsDriver() * MB:0} MB, scripts {Profiler.GetMonoUsedSizeLong() * MB:0} of {Profiler.GetMonoHeapSizeLong() * MB:0} MB;"));
            foreach (var k in kinds.Where(k => k.Value.b > 1048576 || k.Value.n > 500).OrderByDescending(k => k.Value.b).Take(12))
                sb.Append(FormattableString.Invariant($" {k.Key} {k.Value.n}/{k.Value.b * MB:0.0} MB"));
            Debug.Log(sb.ToString());
            if (!s_first.TryGetValue(map, out var was)) { s_first[map] = names; return; }
            sb.Clear();
            sb.Append($"[LR2] MEMORY {label} {map}, more than the first time:");
            foreach (var d in names.Select(p => (p.Key, n: p.Value.n - (was.TryGetValue(p.Key, out var w) ? w.n : 0), b: p.Value.b - (was.TryGetValue(p.Key, out var v) ? v.b : 0)))
                         .Where(d => d.n > 4 || d.b > 200000).OrderByDescending(d => d.b).ThenByDescending(d => d.n).Take(26))
                sb.Append(FormattableString.Invariant($"\n    {d.Key}: {d.n:+0;-0;0}, {d.b * MB:0.00} MB"));
            Debug.Log(sb.ToString());
        }

        /// <summary>Without numbers, so that "Hole 17" and "Hole 18" are one name.</summary>
        private static string Plain(string name)
        {
            if (string.IsNullOrEmpty(name)) return "(no name)";
            var sb = new StringBuilder(name.Length);
            foreach (char c in name) if (!char.IsDigit(c) && c != '-') sb.Append(c);
            return sb.ToString();
        }
    }
}
