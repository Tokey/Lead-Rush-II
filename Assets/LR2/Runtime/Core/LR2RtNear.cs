using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.Core
{
    /// <summary>
    /// 12-26: small things far off leave the ray traced scene. Before every ray traced pass the engine writes a record for every part of
    /// every object in it, six times a frame: on Saltworks 17 of the 27 ms of the render thread (profile <c>Logs/real1/prof</c>), most of
    /// it for thousands of nettles and ferns. HDRP can drop whatever looks small, but by one number for all: soldiers would lose their
    /// sun shadow at 26 m. Here a thing leaves at a distance that goes with its size and its kind: plants on the ground early, crates
    /// and barrels late, buildings never; soldiers and what they carry are not touched. Picture only.
    /// <c>-lr2RtNear 0</c> switches it off, another number scales the distances.
    /// </summary>
    internal sealed class LR2RtNear : MonoBehaviour
    {
        // distance in lengths of the thing (corner to corner): a crate of a metre throws its shadow out to 36 m, a heap of rubble to
        // 45, a bush to 30, a nettle to 13; full trees always
        private const float Things = 20f, Rubble = 9f, GroundPlants = 8f, Leaves = 4.5f, Farthest = 140f;
        private const int Rounds = 24;      // frames in which every thing is looked at once

        private struct Item { public Renderer r; public Vector3 at; public float reach; public bool on; public RayTracingMode was; }
        private static LR2RtNear s_instance;
        private readonly List<Item> _items = new List<Item>(8192);
        private readonly HashSet<Renderer> _known = new HashSet<Renderer>();
        private int _next;

        private static float Scale => LR2RunFlags.Number("-lr2RtNear", 1f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_instance = null; }

        /// <summary>Time on the map at which it was last looked through; the merging of what stands still waits for it.</summary>
        public static float SortedAt { get; private set; }

        /// <summary>What it watches now, with the mode each had before.</summary>
        public static Dictionary<Renderer, (float reach, RayTracingMode was)> Watched()
        {
            var found = new Dictionary<Renderer, (float, RayTracingMode)>();
            if (s_instance != null) foreach (var it in s_instance._items) if (it.r != null) found[it.r] = (it.reach, it.was);
            return found;
        }

        /// <summary>These are another's to look after from now on (<see cref="LR2RtMerge"/>).</summary>
        public static void Drop(HashSet<Renderer> these)
        {
            if (s_instance != null) s_instance._items.RemoveAll(it => these.Contains(it.r));
        }

        /// <summary>One comes back from there.</summary>
        public static void Back(Renderer r, Vector3 at, float reach, RayTracingMode was)
        {
            if (s_instance != null) s_instance._items.Add(new Item { r = r, at = at, reach = reach, on = true, was = was });
        }

        /// <summary>Looks through a map, or through what has just been added to it.</summary>
        public static void Sort(Scene scene, bool added = false)
        {
            float scale = Scale;
            if (scale <= 0f || Application.isBatchMode || !scene.IsValid() || !scene.isLoaded || !LR2RayTracingController.CanUseRayTracing()) return;
            if (s_instance == null)
            {
                var go = new GameObject("[LR2 RtNear]");
                DontDestroyOnLoad(go);
                s_instance = go.AddComponent<LR2RtNear>();
            }
            var me = s_instance;
            SortedAt = Time.timeSinceLevelLoad;
            if (!added) { me._items.Clear(); me._known.Clear(); me._next = 0; me._countAt = 16f; }
            int before = me._items.Count;
            foreach (var root in scene.GetRootGameObjects()) me.Take(root.transform, scale);
            Debug.Log($"[LR2] Ray tracing, {scene.name}: {me._items.Count - before} small things{(added ? " more" : "")} leave it with distance");
        }

        /// <summary>The small fittings of the guns of the others (sight, laser, magnifier) are nothing in a mirror and a crumb in a shadow, but
        /// eight soldiers brought 150 parts of them. The gun itself, its magazine and a silencer stay.</summary>
        public static void Carried(Transform gun, bool own)
        {
            if (own || Scale <= 0f || Application.isBatchMode) return;
            foreach (var r in gun.GetComponentsInChildren<MeshRenderer>(true))
                for (var t = r.transform; t != null && t != gun; t = t.parent)
                    if (t.name.StartsWith("LR2_Scope", System.StringComparison.Ordinal) || t.name.StartsWith("LR2_Laser", System.StringComparison.Ordinal))
                    {
                        r.rayTracingMode = RayTracingMode.Off;
                        break;
                    }
        }

        private void Take(Transform root, float scale)
        {
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.rayTracingMode == RayTracingMode.Off || !_known.Add(r)) continue;
                int layer = r.gameObject.layer;
                if (layer == LR2RtPlants.GroundLayer || layer == LR2RtPlants.LeafLayer || r.GetComponentInParent<LR2.Combat.Combatant>(true) == null)
                {
                    var b = r.bounds;
                    float size = b.size.magnitude;
                    string name = r.name;
                    // the soft planes of the fog are no surface that a ray should meet
                    if (name.StartsWith("P_FogPlane", System.StringComparison.Ordinal)) { r.rayTracingMode = RayTracingMode.Off; continue; }
                    bool rubble = layer == LR2Layers.Debris && (name == "near" || name == "far" || name == "crest" || name.StartsWith("LR2 debris", System.StringComparison.Ordinal));
                    float reach = size * (layer == LR2RtPlants.GroundLayer ? GroundPlants : layer == LR2RtPlants.LeafLayer ? Leaves : rubble ? Rubble : Things) * scale + size * 0.5f;
                    // under the low sun of the evening a far tree still darkens the ground at one's feet
                    if (layer == LR2RtPlants.LeafLayer) { if (b.size.y > 3.5f) continue; reach = Mathf.Max(reach, 30f * scale); }
                    if (size <= 0.001f || reach > Farthest) continue;
                    _items.Add(new Item { r = r, at = b.center, reach = Mathf.Max(3f, reach), on = true, was = r.rayTracingMode });
                }
            }
        }

        // for a check (-lr2RtCount): what is in the ray traced scene now, by kind; every part is one record in each of the six passes
        private float _countAt = 16f;
        private void Count()
        {
            _countAt = Time.timeSinceLevelLoad + 1000f;
            var cam = LR2Math.CachedMainCamera();
            Vector3 eye = cam.transform.position;
            var away = new HashSet<Renderer>();
            float perMetre = 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * QualitySettings.lodBias;
            foreach (var g in FindObjectsByType<LODGroup>())
            {
                if (!g.enabled) continue;
                var lods = g.GetLODs();
                float high = g.size * Mathf.Abs(g.transform.lossyScale.y) * perMetre / Mathf.Max(0.5f, Vector3.Distance(eye, g.transform.TransformPoint(g.localReferencePoint)));
                int now = 0;
                while (now < lods.Length && high < lods[now].screenRelativeTransitionHeight) now++;
                for (int i = 0; i < lods.Length; i++) if (i != now) foreach (var r in lods[i].renderers) if (r != null) away.Add(r);
                if (now < lods.Length) foreach (var r in lods[now].renderers) if (r != null) away.Remove(r);
            }
            var kinds = new Dictionary<string, (int n, int parts)>();
            int all = 0, parts = 0;
            foreach (var r in FindObjectsByType<Renderer>())
            {
                if (!r.enabled || r.forceRenderingOff || r.rayTracingMode == RayTracingMode.Off || away.Contains(r)) continue;
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                var t = r.transform;
                string k = System.Text.RegularExpressions.Regex.Replace((t.root != t ? t.root.name + "/.." : "") + (t.parent != null && t.parent != t.root ? t.parent.name + "/" : "") + t.name, "[-0-9_()]+", "#");
                int n = r.sharedMaterials.Length;
                kinds.TryGetValue(k, out var was);
                kinds[k] = (was.n + 1, was.parts + n);
                all++; parts += n;
            }
            var order = new List<KeyValuePair<string, (int n, int parts)>>(kinds);
            order.Sort((a, b) => b.Value.parts.CompareTo(a.Value.parts));
            var sb = new System.Text.StringBuilder($"[LR2] RTCOUNT {SceneManager.GetActiveScene().name}: {all} objects, {parts} parts, {_items.Count} watched");
            for (int i = 0; i < order.Count && i < 45; i++) sb.Append($"\n   {order[i].Value.parts,5} parts {order[i].Value.n,5} x {order[i].Key}");
            Debug.Log(sb.ToString());
        }
        private static bool? s_count;

        private void LateUpdate()
        {
            if ((s_count ??= LR2RunFlags.HasFlag("-lr2RtCount")) && Time.timeSinceLevelLoad > _countAt && LR2Math.CachedMainCamera() != null) Count();
            int all = _items.Count;
            if (all == 0) return;
            var cam = LR2Math.CachedMainCamera();
            if (cam == null) return;
            Vector3 eye = cam.transform.position;
            int turn = all / Rounds + 1;
            for (int i = 0; i < turn; i++)
            {
                if (_next >= _items.Count) _next = 0;
                var it = _items[_next];
                float d = (it.at - eye).sqrMagnitude, reach = it.on ? it.reach * 1.08f : it.reach;     // no flutter at the edge
                bool on = d < reach * reach;
                if (on != it.on)
                {
                    if (it.r != null) it.r.rayTracingMode = on ? it.was : RayTracingMode.Off;
                    it.on = on;
                    _items[_next] = it;
                }
                _next++;
            }
        }
    }
}
