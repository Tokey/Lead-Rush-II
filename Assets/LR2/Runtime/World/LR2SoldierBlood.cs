using LR2.Combat;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// Blood on the clothes where a round went in: a small decal that rides the nearest bone, so a wounded or fallen soldier no longer
    /// looks untouched. Up to <see cref="Most"/> a man, the oldest moved to the new wound; gone when he comes back to life. For the eye
    /// only (nothing here is hit, heard or seen by the game). Part of the new soldier look (off: <c>-lr2NoSoldierLook</c>).
    /// The box is thin and set on the skin itself (found in the posed mesh), and marked for the soldiers' rendering layer alone, so it
    /// prints on no wall or floor (needs decal layers in the HDRP assets: the content builder turns them on). The local player gets
    /// none: a stain on your own sleeve in front of the eye reads as dirt on the screen.
    /// 12-31: the stains in the cloth (<c>LR2Dismember.Wounds</c>) take their place; these decals are only for -lr2NoWoundStains.
    /// </summary>
    public sealed class LR2SoldierBlood : MonoBehaviour
    {
        private const int Most = 4;
        private Health _health;
        private Transform[] _bones;
        private readonly DecalProjector[] _marks = new DecalProjector[Most];
        private int _next;
        /// <summary>The rendering layer of other soldiers' bodies that wound decals print on (4 to 7 are light layers in use).</summary>
        private const uint WoundLayer = 1u << 9;
        private const float Depth = 0.14f, Reach = 0.35f, NearLine = 0.06f;
        private Combatant _who;
        private SkinnedMeshRenderer[] _skins;
        private static Mesh s_posed;
        // the pose as last baked, kept for the frame: several rounds that reach a man in one frame bake him once
        private System.Collections.Generic.List<Vector3>[] _points;
        private int[] _bakedAt;

        private static readonly string[] Wounded =
        {
            "Hips", "Spine", "Spine1", "Spine2", "Head", "LeftArm", "LeftForeArm", "RightArm", "RightForeArm",
            "LeftUpLeg", "LeftLeg", "RightUpLeg", "RightLeg",
        };

        /// <summary>Poses baked so far (checks).</summary>
        public static int Bakes { get; private set; }
        private static bool? s_woundLog;
        private static readonly System.Diagnostics.Stopwatch s_watch = new System.Diagnostics.Stopwatch();

        private void Start()
        {
            _health = GetComponent<Health>();
            _who = GetComponent<Combatant>();
            LR2.Core.LR2Settings.Changed -= OnSettingsChanged;
            LR2.Core.LR2Settings.Changed += OnSettingsChanged;
            if (_health == null) return;
            _health.Damaged += Wound;
            _health.Died += Fatal;
            _health.Revived += Clean;
        }

        private void OnDestroy()
        {
            LR2.Core.LR2Settings.Changed -= OnSettingsChanged;
            if (_health != null) { _health.Damaged -= Wound; _health.Died -= Fatal; _health.Revived -= Clean; }
            for (int i = 0; i < Most; i++) if (_marks[i] != null) Destroy(_marks[i].gameObject);
        }

        private void OnSettingsChanged()
        {
            if (LR2Dismember.ReducedBlood) Clean();
        }

        private void Wound(DamageInfo hit) => Mark(hit, 0.17f);
        private void Fatal(DamageInfo hit) => Mark(hit, 0.32f);

        private void Clean()
        {
            for (int i = 0; i < Most; i++) if (_marks[i] != null) _marks[i].gameObject.SetActive(false);
            _next = 0;
        }

        private Transform Nearest(Vector3 point)
        {
            if (_bones == null || _bones.Length == 0 || _bones[0] == null)
            {
                var found = new System.Collections.Generic.List<Transform>(Wounded.Length);
                foreach (var t in GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name;
                    int colon = n.LastIndexOf(':');
                    if (System.Array.IndexOf(Wounded, colon >= 0 ? n.Substring(colon + 1) : n) >= 0) found.Add(t);
                }
                _bones = found.ToArray();
            }
            Transform best = null;
            float nearest = 0.45f * 0.45f;
            foreach (var b in _bones)
            {
                if (b == null) continue;
                // a bone's transform is at its upper joint: judge from half way to the next one
                Vector3 middle = b.childCount > 0 ? Vector3.Lerp(b.position, b.GetChild(0).position, 0.5f) : b.position;
                float d = (middle - point).sqrMagnitude;
                if (d < nearest) { nearest = d; best = b; }
            }
            return best;
        }

        private void FindSkins()
        {
            if (_skins != null && _skins.Length > 0 && _skins[0] != null) return;
            var found = new System.Collections.Generic.List<SkinnedMeshRenderer>(4);
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (r.sharedMesh != null && r.GetComponentInParent<LR2.Weapons.LR2Item>(true) == null) found.Add(r);
            _skins = found.ToArray();
            _points = new System.Collections.Generic.List<Vector3>[_skins.Length];
            _bakedAt = new int[_skins.Length];
        }

        /// <summary>Where the round's line first meets the posed body: the hit point lies on a hit box, some way off the skin (or, for
        /// a staged hit, inside the man). False when no skin is near that line.</summary>
        private bool OnSkin(Vector3 point, Vector3 dir, out Vector3 skin)
        {
            if (s_posed == null) s_posed = new Mesh { name = "LR2 wound pose", hideFlags = HideFlags.HideAndDontSave };
            float first = float.MaxValue;
            for (int k = 0; k < _skins.Length; k++)
            {
                var r = _skins[k];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if ((r.bounds.SqrDistance(point)) > Reach * Reach) continue;
                var points = _points[k] ??= new System.Collections.Generic.List<Vector3>();
                if (_bakedAt[k] != Time.frameCount)
                {
                    _bakedAt[k] = Time.frameCount;
                    r.BakeMesh(s_posed, false);
                    s_posed.GetVertices(points);
                    Bakes++;
                }
                var t = r.transform;
                Quaternion back = Quaternion.Inverse(t.rotation);
                Vector3 p = back * (point - t.position), d = back * dir;
                for (int i = 0; i < points.Count; i++)
                {
                    Vector3 v = points[i] - p;
                    float along = Vector3.Dot(v, d);
                    if (along >= first || along < -Reach || along > Reach) continue;
                    if (v.sqrMagnitude - along * along < NearLine * NearLine) first = along;
                }
            }
            skin = point + dir * first;
            return first < float.MaxValue;
        }

        private void Mark(DamageInfo hit, float size)
        {
            if (LR2Dismember.ReducedBlood || LR2Dismember.WoundStains) return;     // the blood is in the cloth itself now
            var lib = SurfaceLibrary.Instance;
            if (_who != null && _who.IsLocalPlayer) return;
            if (hit.type != DamageType.Bullet && hit.type != DamageType.Melee) return;
            if (lib == null || lib.bloodDecal == null || hit.point == Vector3.zero || hit.direction.sqrMagnitude < 0.01f) return;
            var bone = Nearest(hit.point);
            if (bone == null) return;
            var mark = _marks[_next];
            if (mark == null)
            {
                var go = new GameObject("WoundDecal");
                go.SetActive(false);
                mark = _marks[_next] = go.AddComponent<DecalProjector>();
                mark.material = lib.bloodDecal;
                mark.drawDistance = 30f;
                mark.startAngleFade = 60f;
                mark.endAngleFade = 85f;
            }
            Vector3 dir = hit.direction.normalized;
            FindSkins();
            int bakes = Bakes;
            s_watch.Restart();
            bool found = OnSkin(hit.point, dir, out Vector3 at);
            s_watch.Stop();
            if (s_woundLog ??= LR2.Core.LR2RunFlags.HasFlag("-lr2SoldierWoundLog"))
                Debug.Log($"[LR2] WOUND cost {s_watch.Elapsed.TotalMilliseconds:F2} ms, {Bakes - bakes} bakes, frame {Time.frameCount}, {name}, {(found ? "on skin" : "no skin")}");
            if (!found) return;
            foreach (var r in _skins) if (r != null) r.renderingLayerMask |= WoundLayer;
            mark.decalLayerMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)WoundLayer;
            _next = (_next + 1) % Most;
            var t = mark.transform;
            mark.gameObject.SetActive(false);
            t.SetParent(null, false);
            t.SetPositionAndRotation(at + dir * 0.02f,
                Quaternion.LookRotation(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.forward : Vector3.up) * Quaternion.Euler(0f, 0f, (hit.point.x * 7919f) % 360f));
            t.localScale = Vector3.one;
            mark.size = new Vector3(size, size * 1.25f, Depth);
            mark.pivot = Vector3.zero;
            t.SetParent(bone, true);
            mark.gameObject.SetActive(true);
            if (s_woundLog ??= LR2.Core.LR2RunFlags.HasFlag("-lr2SoldierWoundLog")) Debug.Log($"[LR2] WOUND {name} on {bone.name}, {size:F2} m");
        }
    }
}
