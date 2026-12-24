using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B329 stage 4, the small roofs (12-23): the plank roofs of the shelters stood in the air when their thin walls were shot away. Each
    /// is a <see cref="DestructibleProp"/> now, so rounds and blasts break it, and the pieces, the match log, replays and network matches
    /// treat it as they treat a crate. And it comes down by itself when what still stands under it (the tops of its walls, its posts) no
    /// longer lies all round its middle. The large roofs of the buildings stay. Off with <c>-lr2NoRoofs</c>; automated runs only with
    /// <c>-lr2Collapse</c>.
    /// </summary>
    internal sealed class LR2ShelterRoofs : MonoBehaviour
    {
        private const float Health = 420f, LookEvery = 0.25f;

        private sealed class Roof
        {
            public DestructibleProp prop;
            public Vector3 middle;
            /// <summary>Places under it that carry; a post or a crate is no wall and carries until it is broken itself.</summary>
            public readonly List<(Collider part, bool wall, Vector3 at)> on = new List<(Collider, bool, Vector3)>();
            public int posts;
        }

        private readonly List<Roof> _roofs = new List<Roof>();
        private int _seen;
        private float _next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
        }

        // before the match gives everything that can break its number (NetWorld.Number), on every PC alike
        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!WallBreach.Enabled || LR2RunFlags.HasFlag("-lr2NoRoofs") || LR2RunFlags.IsAutomatedRun && !NetWorld.On && !LR2RunFlags.HasFlag("-lr2Collapse")) return;
            List<BoxCollider> found = null;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var box in root.GetComponentsInChildren<BoxCollider>())
                    if (box.name.StartsWith("Barricade_ShelterRoof", System.StringComparison.Ordinal) && !box.isTrigger && box.transform.up.y > 0.97f)
                        (found ??= new List<BoxCollider>()).Add(box);
            if (found == null) return;
            var go = new GameObject("[LR2 Shelter roofs]");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<LR2ShelterRoofs>().Setup(found);
        }

        private void Setup(List<BoxCollider> boxes)
        {
            Physics.SyncTransforms();
            var walls = new List<BoxCollider>();
            foreach (var root in gameObject.scene.GetRootGameObjects())
                foreach (var w in root.GetComponentsInChildren<BoxCollider>())
                    if (w.enabled && !w.isTrigger && CellWall.IsWallShape(w.transform, w, out _) && !CellWall.IsOuterWall(w.transform)) walls.Add(w);
            int free = 0;
            foreach (var box in boxes)
            {
                var roof = new Roof { prop = DestructibleProp.Roof(box.gameObject, Health), middle = box.bounds.center };
                float under = box.bounds.min.y;
                foreach (var w in walls)
                {
                    var t = w.transform;
                    Vector3 s = t.lossyScale;
                    float top = t.position.y + s.y * 0.5f, len = Mathf.Max(s.x, s.z);
                    if (Mathf.Abs(top - under) > 0.25f) continue;
                    int n = Mathf.Max(2, Mathf.RoundToInt(len / 0.2f));
                    for (int i = 0; i < n; i++)
                    {
                        float a = (i + 0.5f) / n - 0.5f;
                        Vector3 at = t.TransformPoint(s.z > s.x ? new Vector3(0f, 0.5f, a) : new Vector3(a, 0.5f, 0f)) + Vector3.down * 0.08f;
                        if (Under(box, at)) roof.on.Add((w, true, at));
                    }
                }
                foreach (var c in Physics.OverlapBox(new Vector3(roof.middle.x, under - 0.12f, roof.middle.z), Half(box), box.transform.rotation, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    if (c != box && !(c is BoxCollider b && walls.Contains(b))) roof.on.Add((c, false, c.bounds.center));
                // a roof that already hangs out over what carries it stays until it is shot
                if (Carried(roof)) _roofs.Add(roof); else free++;
                roof.posts = Posts(roof);
            }
            _seen = CellWall.GoneAnywhere;
            Debug.Log($"[LR2] B329 shelter roofs: {boxes.Count} can break, {_roofs.Count} come down with their walls" + (free > 0 ? $", {free} stand on nothing that breaks" : ""));
        }

        private static Vector3 Half(BoxCollider box)
        {
            Vector3 s = Vector3.Scale(box.size, box.transform.lossyScale) * 0.5f;
            return new Vector3(Mathf.Abs(s.x), 0.06f, Mathf.Abs(s.z));
        }

        private static bool Under(BoxCollider box, Vector3 at)
        {
            Vector3 l = box.transform.InverseTransformPoint(at) - box.center;
            return Mathf.Abs(l.x) < box.size.x * 0.52f && Mathf.Abs(l.z) < box.size.z * 0.52f;
        }

        private void Update()
        {
            if (Time.time < _next) return;
            _next = Time.time + LookEvery;
            if (NetWorld.Shows || !CellWall.CollapseOn) return;
            bool walls = _seen != CellWall.GoneAnywhere;
            _seen = CellWall.GoneAnywhere;
            for (int i = _roofs.Count - 1; i >= 0; i--)
            {
                var r = _roofs[i];
                int posts = Posts(r);
                if (!walls && posts == r.posts) continue;
                r.posts = posts;
                if (r.prop != null && r.prop.CanBeDamaged && Carried(r)) continue;
                _roofs.RemoveAt(i);
                if (r.prop == null || !r.prop.CanBeDamaged) continue;
                Combatant by = null;
                foreach (var (part, wall, _) in r.on) if (wall && part != null && part.TryGetComponent(out CellWall w) && w.LastBy != null) by = w.LastBy;
                Debug.Log($"[LR2] B329 roof {r.prop.name} comes down, nothing holds it any more");
                r.prop.ComeDown(by);
            }
        }

        /// <summary>What still stands under it besides the walls' cells: posts, and walls not yet cut into cells. A broken one has its
        /// collider off.</summary>
        private static int Posts(Roof roof)
        {
            int n = 0;
            foreach (var s in roof.on) if (Stands(s) && !(s.wall && s.part.TryGetComponent(out CellWall _))) n++;
            return n;
        }

        private static bool Stands(in (Collider part, bool wall, Vector3 at) s)
        {
            if (s.part == null) return false;
            // a wall that was hit has its own box off, and its cells say what stands
            if (s.wall && s.part.TryGetComponent(out CellWall w)) return w.gameObject.activeInHierarchy && w.StandsAt(s.at);
            return s.part.enabled && s.part.gameObject.activeInHierarchy;
        }

        /// <summary>What carries lies on all sides of the middle: seen from there, no gap of half a turn between two places.</summary>
        private static bool Carried(Roof roof)
        {
            s_angles.Clear();
            foreach (var s in roof.on)
            {
                if (!Stands(s)) continue;
                Vector3 d = s.at - roof.middle;
                if (d.x * d.x + d.z * d.z < 0.01f) return true;
                s_angles.Add(Mathf.Atan2(d.z, d.x));
            }
            if (s_angles.Count < 2) return false;
            s_angles.Sort();
            float gap = s_angles[0] + 2f * Mathf.PI - s_angles[s_angles.Count - 1];
            for (int i = 1; i < s_angles.Count; i++) gap = Mathf.Max(gap, s_angles[i] - s_angles[i - 1]);
            return gap < Mathf.PI * 1.02f;
        }

        /// <summary>For the picture run: the roofs that can come down, and the places on the walls under them.</summary>
        internal static List<(DestructibleProp roof, List<Vector3> walls)> Places()
        {
            var list = new List<(DestructibleProp, List<Vector3>)>();
            var all = FindFirstObjectByType<LR2ShelterRoofs>();
            if (all != null)
                foreach (var r in all._roofs)
                    if (r.prop != null) list.Add((r.prop, r.on.FindAll(x => x.wall).ConvertAll(x => x.at)));
            return list;
        }

        private static readonly List<float> s_angles = new List<float>(64);
    }
}
