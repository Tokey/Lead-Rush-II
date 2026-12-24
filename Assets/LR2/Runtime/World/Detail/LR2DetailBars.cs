using System;
using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World.Detail
{
    /// <summary>
    /// 12-23: round railings. The bars of a map stay what they are (name, collider, material, <see cref="LR2BentMetal"/> breaks them);
    /// while the detail is shown, each one has a LODGroup of its own: a round mesh near by, a plainer one from about 9 m and from
    /// about 18 m the bar's own box again. The round meshes are batched like the boxes were, so there is no draw more. They follow
    /// their bar: hidden when the bar is hit and redrawn bent.
    /// </summary>
    public sealed class LR2DetailBars : MonoBehaviour
    {
        /// <summary>Hit bars are drawn round too (look only, see LR2BentMesh.Add).</summary>
        public static bool Round { get; private set; }

        private sealed class Bar
        {
            public MeshRenderer source, look, full, mid, fullMid;
            public LODGroup group;
            /// <summary>The rail that bends into this post, or -1.</summary>
            public int rail = -1;
        }

        private readonly List<Bar> _bars = new List<Bar>();
        private readonly List<Mesh> _made = new List<Mesh>();
        private bool _on;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            Round = false;
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!LR2Detail.Enabled || scene.name != "LR2_Saltworks" && scene.name != "LR2_Foundry" && scene.name != "LR2_Deadsector" && scene.name != "LR2_TestRange") return;
            string only = LR2RunFlags.Text("-lr2DetailOnly", null);
            if (!string.IsNullOrEmpty(only) && Array.IndexOf(only.ToLowerInvariant().Split(','), "rails") < 0) return;
            var go = new GameObject("[LR2 Rail bars]");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<LR2DetailBars>();
        }

        private void Start()
        {
            try { Make(); }
            catch (Exception e) { Debug.LogWarning("[LR2] Detail: the railings keep their boxes: " + e); enabled = false; }
        }

        private void Make()
        {
            var input = new List<DetailRails.BarIn>();
            var sources = new List<MeshRenderer>();
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (root.transform.Find("Environment") == null) continue;
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!r.enabled || !DetailRails.BarKindOf(r.name, out var kind) || r.GetComponentInParent<DestructibleProp>() != null) continue;
                    var t = r.transform;
                    Vector3 s = t.lossyScale;
                    float big = Mathf.Max(s.x, Mathf.Max(s.y, s.z)), small = Mathf.Min(s.x, Mathf.Min(s.y, s.z));
                    // the same thin boxes that can be shot
                    if (big < 0.25f || small < 0.01f || s.x + s.y + s.z - big > 0.24f) continue;
                    input.Add(new DetailRails.BarIn { Kind = kind, C = t.position, X = t.right, Y = t.up, Z = t.forward, Size = s });
                    sources.Add(r);
                }
            }
            if (input.Count == 0) { enabled = false; return; }
            var plans = DetailRails.Bars(input);
            var children = new List<GameObject>();
            for (int i = 0; i < plans.Length; i++)
            {
                var bar = new Bar { source = sources[i], rail = plans[i].Rail };
                var holder = Holder(sources[i]);
                bar.look = Child(sources[i], holder, plans[i].Look, children);
                bar.mid = Child(sources[i], holder, plans[i].Mid, children);
                if (plans[i].Full != null)
                {
                    bar.full = Child(sources[i], holder, plans[i].Full, children);
                    bar.fullMid = Child(sources[i], holder, plans[i].FullMid, children);
                }
                bar.group = Levels(holder, input[i].Size, bar);
                _bars.Add(bar);
            }
            // while they are all enabled: only those are batched
            StaticBatchingUtility.Combine(children.ToArray(), gameObject);
            foreach (var b in _bars)
            {
                b.look.enabled = b.mid.enabled = false;
                if (b.full != null) b.full.enabled = b.fullMid.enabled = false;
            }
        }

        /// <summary>A child of the bar with world scale 1, as the meshes are in metres. Its name keeps the map readers off it.</summary>
        private static Transform Holder(MeshRenderer source)
        {
            var go = new GameObject("LR2D_BarLevels") { layer = source.gameObject.layer };
            Vector3 s = source.transform.lossyScale;
            go.transform.SetParent(source.transform, false);
            go.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
            return go.transform;
        }

        /// <summary>Distances to switch at, from the near end of the bar: rails are up to 8.4 m long, so half the length is added.</summary>
        private static LODGroup Levels(Transform holder, Vector3 size, Bar bar)
        {
            float length = Mathf.Max(size.x, Mathf.Max(size.y, size.z)), tan = 2f * Mathf.Tan(30f * Mathf.Deg2Rad);
            var group = holder.gameObject.AddComponent<LODGroup>();
            group.enabled = false;
            group.fadeMode = LODFadeMode.None;
            group.localReferencePoint = Vector3.zero;
            group.size = length;
            float Height(float near) => Mathf.Min(0.99f, length / ((near + length * 0.5f) * tan));
            group.SetLODs(new[]
            {
                new LOD(Height(9f), bar.full != null ? new Renderer[] { bar.look, bar.full } : new Renderer[] { bar.look }),
                new LOD(Height(18f), bar.full != null ? new Renderer[] { bar.mid, bar.fullMid } : new Renderer[] { bar.mid }),
                new LOD(0.00001f, new Renderer[] { bar.source })
            });
            return group;
        }

        private MeshRenderer Child(MeshRenderer source, Transform holder, DetailRails.BarMesh from, List<GameObject> all)
        {
            var mesh = new Mesh { name = "LR2D_Bar", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(from.V);
            mesh.SetNormals(from.N);
            mesh.SetUVs(0, from.UV);
            mesh.SetTriangles(from.T, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            _made.Add(mesh);
            var go = new GameObject("LR2D_Bar") { layer = source.gameObject.layer };
            go.transform.SetParent(holder, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = source.sharedMaterial;
            r.shadowCastingMode = source.shadowCastingMode;
            r.receiveShadows = source.receiveShadows;
            r.renderingLayerMask = source.renderingLayerMask;
            r.lightProbeUsage = source.lightProbeUsage;
            r.reflectionProbeUsage = source.reflectionProbeUsage;
            if (source.HasPropertyBlock())
            {
                var block = new MaterialPropertyBlock();
                source.GetPropertyBlock(block);
                r.SetPropertyBlock(block);
            }
            all.Add(go);
            return r;
        }

        private void LateUpdate()
        {
            bool on = LR2Detail.InForce > 0 && !LR2Detail.Hidden;
            // without its group a bar draws its own box at every distance, as before
            if (on != _on) { _on = on; Round = on; foreach (var b in _bars) if (b.group != null) b.group.enabled = on; }
            foreach (var b in _bars)
            {
                var from = b.source;
                if (from == null) continue;
                bool there = on && from.enabled;
                // a post whose rail is shot: without the bend, up to where the rail was
                bool whole = b.full != null && !(_bars[b.rail].source != null && _bars[b.rail].source.enabled);
                Show(b.look, from, there && !whole);
                Show(b.mid, from, there && !whole);
                if (b.full != null) { Show(b.full, from, there && whole); Show(b.fullMid, from, there && whole); }
            }
        }

        private static void Show(MeshRenderer r, MeshRenderer from, bool on)
        {
            if (r.enabled != on) r.enabled = on;
            // the rain gives the map copies of its materials
            if (on && r.sharedMaterial != from.sharedMaterial) r.sharedMaterial = from.sharedMaterial;
        }

        private void OnDestroy()
        {
            Round = false;
            foreach (var b in _bars) if (b.group != null) b.group.enabled = false;
            foreach (var m in _made) if (m != null) Destroy(m);
        }
    }
}
