using System;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B335 (user 12-19: "Also the big garbage thing needs modular destruction too."). The big roll-off dumpster (the pack's
    /// SM_Trashcan, 2.4 x 1.9 x 4.0 m, on Deadsector twice) used to be one prop: 75 hit points as "plastic", then it vanished
    /// into a few small chunks. Now it is made of parts cut from its own mesh by <c>LR2DumpsterBuilder</c> (same UVs and
    /// material): two halves of each long side, both ends, the floor, the top rim and four trash bag clumps that fill it.
    /// <list type="bullet">
    /// <item>Bullets wear a part down (it darkens in two stages) until it tears off and falls as a physics piece, which opens
    /// a gap in the cover; floor and rim only give way to blasts or to the collapse.</item>
    /// <item>A grenade hits every part in reach, so one close blast takes it apart.</item>
    /// <item>Four wall parts gone (or the rim or the floor) and the rest collapses.</item>
    /// <item>Each standing wall part carves its own patch of the NavMesh, so bots see the gaps; the PlayerClip block that keeps
    /// bodies out of the open box (B215) stays until the collapse, and bags fill the inside anyway.</item>
    /// </list>
    /// At most 12 bodies per dumpster; pieces settle into static rubble, and later shrink away. The swap happens when a map
    /// loads, at the place of every SM_Trashcan prop, so the layout, the bake and the benches' fingerprint do not change.
    /// Off: <c>-lr2NoModularDumpster</c>. Test hook <c>-lr2DumpsterTest</c>: once the match plays, a camera looks at the first
    /// dumpster from the map side, two half sides are shot off one after the other and then a grenade-sized blast goes off
    /// in front of it (for the in-game captures; the game's own player keeps playing behind that camera).
    /// </summary>
    public sealed class LR2ModularDumpster : MonoBehaviour
    {
        public const string PrefabPath = "LR2/LR2_DumpsterModular";
        // Benches have it as well: a map measured there has to have the cover the player's map has.
        public static bool Enabled => NetWorld.On || !LR2RunFlags.HasFlag("-lr2NoModularDumpster");

        private LR2DumpsterPart[] _parts;
        private Collider _moveBlock;
        private int _wallsGone;
        private bool _collapsed;
        private static bool s_logged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            s_logged = false;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!Enabled) return;
            GameObject prefab = null;
            int swapped = 0;
            // in the order of their paths: the new dumpsters get their numbers from it, and the match log names them by these
            var props = FindObjectsByType<DestructibleProp>(FindObjectsInactive.Exclude);
            var paths = new string[props.Length];
            for (int i = 0; i < props.Length; i++) paths[i] = props[i].name.StartsWith("SM_Trashcan", StringComparison.OrdinalIgnoreCase) ? WallBreach.PathOf(props[i].transform, true) : "";
            Array.Sort(paths, props, StringComparer.Ordinal);
            foreach (var dp in props)
            {
                if (dp == null || dp.gameObject.scene != scene || !dp.name.StartsWith("SM_Trashcan", StringComparison.OrdinalIgnoreCase)) continue;
                if (prefab == null) prefab = Resources.Load<GameObject>(PrefabPath);
                if (prefab == null) { Debug.Log("[LR2] Modular dumpster: prefab missing (run LR2 > Build > Modular dumpster), kept the old prop"); return; }
                if (Swap(dp, prefab)) swapped++;
            }
            if (swapped > 0) Debug.Log($"[LR2] Modular dumpster: {swapped} on {scene.name}");
            if (swapped > 0 && LR2RunFlags.HasFlag("-lr2DumpsterTest"))
            {
                var first = FindAnyObjectByType<LR2ModularDumpster>();
                if (first != null) first.StartCoroutine(first.Test());
            }
        }

        private static bool Swap(DestructibleProp dp, GameObject prefab)
        {
            Transform lod0 = null;
            foreach (var mf in dp.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null && mf.sharedMesh.name.Contains("LOD0")) { lod0 = mf.transform; break; }
            if (lod0 == null) return false;
            var srcRenderer = lod0.GetComponent<Renderer>();
            var mat = srcRenderer != null ? srcRenderer.sharedMaterial : null;

            var inst = Instantiate(prefab, lod0.position, lod0.rotation);
            inst.name = dp.name + " (modular)";
            inst.transform.localScale = lod0.lossyScale;
            inst.transform.SetParent(dp.transform.parent, true);
            var owner = inst.GetComponent<LR2ModularDumpster>();
            if (owner == null) owner = inst.AddComponent<LR2ModularDumpster>();
            int layer = dp.gameObject.layer;
            foreach (var part in inst.GetComponentsInChildren<LR2DumpsterPart>(true))
            {
                part.gameObject.layer = layer;
                if (part.kind != LR2DumpsterPart.Kind.Bag && mat != null)
                    foreach (var r in part.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = mat;
            }

            // the old prop: no picture, no hits, no carving; its PlayerClip block stays until the collapse
            foreach (var r in dp.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            var lods = dp.GetComponentInChildren<LODGroup>(true);
            if (lods != null) lods.enabled = false;
            foreach (var c in dp.GetComponentsInChildren<Collider>(true))
            {
                if (c.gameObject.layer == LR2Layers.PlayerClip) owner._moveBlock = c;
                else c.enabled = false;
            }
            foreach (var o in dp.GetComponentsInChildren<NavMeshObstacle>(true)) o.enabled = false;
            dp.enabled = false;

            if (!s_logged)
            {
                s_logged = true;
                var b = new Bounds(inst.transform.position, Vector3.zero);
                foreach (var r in inst.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                Debug.Log($"[LR2] Modular dumpster: {inst.GetComponentsInChildren<LR2DumpsterPart>().Length} parts, size {b.size.x:0.00} x {b.size.y:0.00} x {b.size.z:0.00} m, material {(mat != null ? mat.name : "none")}");
            }
            return true;
        }

        private void Awake()
        {
            _parts = GetComponentsInChildren<LR2DumpsterPart>(true);
            foreach (var p in _parts) p.owner = this;
        }

        private System.Collections.IEnumerator Test()
        {
            float give = Time.realtimeSinceStartup + 120f;
            while (Time.realtimeSinceStartup < give)
            {
                var mm = LR2.Game.MatchManager.Instance;
                if (mm != null && mm.State == MatchState.Playing) break;
                yield return null;
            }
            yield return new WaitForSeconds(3f);
            var b = new Bounds(transform.position, Vector3.zero);
            foreach (var r in GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            Vector3 toMap = -b.center; toMap.y = 0f;
            if (toMap.sqrMagnitude < 1f) toMap = Vector3.forward;
            toMap.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, toMap);
            var camGo = new GameObject("[LR2 Dumpster Test Camera]");
            var cam = camGo.AddComponent<Camera>();
            cam.depth = 100f;
            cam.fieldOfView = 55f;
            camGo.transform.position = b.center + toMap * 6.5f + side * 2.5f + Vector3.up * 1.4f;
            camGo.transform.LookAt(b.center + Vector3.up * 0.2f);
            Debug.Log($"[LR2] Dumpster test: camera at {camGo.transform.position}, dumpster at {b.center}");
            yield return new WaitForSeconds(2.5f);

            // shoot the two half sides that face the camera, one after the other
            Vector3 shotDir = (b.center - camGo.transform.position).normalized;
            var facing = new System.Collections.Generic.List<LR2DumpsterPart>();
            foreach (var p in _parts)
                if (p != null && p.kind == LR2DumpsterPart.Kind.Side) facing.Add(p);
            facing.Sort((x, y) => Vector3.Distance(x.GetComponent<Renderer>().bounds.center, camGo.transform.position)
                .CompareTo(Vector3.Distance(y.GetComponent<Renderer>().bounds.center, camGo.transform.position)));
            for (int k = 0; k < 2 && k < facing.Count; k++)
            {
                var part = facing[k];
                for (int shot = 0; shot < 12 && !part.Detached; shot++)
                {
                    var pc = part.GetComponent<Renderer>().bounds.center;
                    var info = new DamageInfo { amount = 28f, type = DamageType.Bullet, point = pc, normal = -shotDir, direction = shotDir, weaponName = "test" };
                    part.ApplyDamage(ref info);
                    yield return new WaitForSeconds(0.35f);
                }
                Debug.Log($"[LR2] Dumpster test: {part.name} {(part.Detached ? "torn off" : "still on")}");
                yield return new WaitForSeconds(2.5f);
            }
            // a grenade-sized blast at the near long side
            Vector3 at = b.center + toMap * (b.extents.magnitude * 0.45f);
            ExplosionFlash.Spawn(at + Vector3.up * 0.4f, new Color(1f, 0.62f, 0.32f), 90000f, 12f, 0.7f);
            foreach (var p in _parts)
            {
                if (p == null || p.Detached) continue;
                var pc = p.GetComponent<Renderer>().bounds.center;
                float d = Vector3.Distance(pc, at);
                var info = new DamageInfo { amount = 100f * Mathf.Clamp01(1f - d / 6f), type = DamageType.Explosion, point = pc, normal = (at - pc).normalized, direction = (pc - at).normalized, weaponName = "test" };
                p.ApplyDamage(ref info);
            }
            int gone = 0; foreach (var p in _parts) if (p == null || p.Detached) gone++;
            Debug.Log($"[LR2] Dumpster test: blast, {gone} of {_parts.Length} parts off, collapsed {_collapsed}");
            yield return new WaitForSeconds(10f);
            Debug.Log("[LR2] Dumpster test: done");
            Destroy(camGo);
        }

        internal void OnPartBroken(LR2DumpsterPart part, in DamageInfo info)
        {
            if (_collapsed) return;
            if (part.kind == LR2DumpsterPart.Kind.Side || part.kind == LR2DumpsterPart.Kind.End) _wallsGone++;
            if (_wallsGone >= 4 || part.kind == LR2DumpsterPart.Kind.Rim || part.kind == LR2DumpsterPart.Kind.Floor) Collapse(info);
        }

        private void Collapse(in DamageInfo info)
        {
            _collapsed = true;
            var b = new Bounds(transform.position, Vector3.zero);
            foreach (var p in _parts) if (p != null && !p.Detached) { var r = p.GetComponent<Renderer>(); if (r != null) b.Encapsulate(r.bounds); }
            foreach (var p in _parts) if (p != null && !p.Detached) p.Detach(info, true);
            if (_moveBlock != null) _moveBlock.enabled = false;
            LR2BreakSounds.Play(SurfaceType.Metal, b.center, b.size, true);
            LeaveCover(b.center);
        }

        private static void LeaveCover(Vector3 centre)
        {
            for (int i = CoverPoint.All.Count - 1; i >= 0; i--)
            {
                var cp = CoverPoint.All[i];
                if (cp != null && (cp.transform.position - centre).sqrMagnitude < 9f) cp.gameObject.SetActive(false);
            }
        }

        /// <summary>B329: the server of a network match says that the rest came down.</summary>
        internal void NetCollapse(in DamageInfo info) { if (!_collapsed) Collapse(info); }

        /// <summary>It came down before this PC came into the match; its parts are taken away one by one.</summary>
        internal void NetCollapsed()
        {
            if (_collapsed) return;
            _collapsed = true;
            if (_moveBlock != null) _moveBlock.enabled = false;
            var b = new Bounds(transform.position, Vector3.zero);
            foreach (var p in _parts) if (p != null && !p.Detached) { var r = p.GetComponent<Renderer>(); if (r != null) b.Encapsulate(r.bounds); }
            LeaveCover(b.center);
        }
    }
}
