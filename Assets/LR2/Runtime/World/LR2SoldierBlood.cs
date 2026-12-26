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
    /// </summary>
    public sealed class LR2SoldierBlood : MonoBehaviour
    {
        private const int Most = 4;
        private Health _health;
        private Transform[] _bones;
        private readonly DecalProjector[] _marks = new DecalProjector[Most];
        private int _next;

        private static readonly string[] Wounded =
        {
            "Hips", "Spine", "Spine1", "Spine2", "Head", "LeftArm", "LeftForeArm", "RightArm", "RightForeArm",
            "LeftUpLeg", "LeftLeg", "RightUpLeg", "RightLeg",
        };

        private void Start()
        {
            _health = GetComponent<Health>();
            if (_health == null) return;
            _health.Damaged += Wound;
            _health.Died += Fatal;
            _health.Revived += Clean;
        }

        private void OnDestroy()
        {
            if (_health != null) { _health.Damaged -= Wound; _health.Died -= Fatal; _health.Revived -= Clean; }
            for (int i = 0; i < Most; i++) if (_marks[i] != null) Destroy(_marks[i].gameObject);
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

        private void Mark(DamageInfo hit, float size)
        {
            var lib = SurfaceLibrary.Instance;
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
            _next = (_next + 1) % Most;
            var t = mark.transform;
            mark.gameObject.SetActive(false);
            t.SetParent(null, false);
            Vector3 dir = hit.direction.normalized;
            // the point may lie on the hit box, a little off the body, or (a staged hit) in its middle: the box is deep enough for both
            t.SetPositionAndRotation(hit.point - dir * 0.02f,
                Quaternion.LookRotation(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.forward : Vector3.up) * Quaternion.Euler(0f, 0f, (hit.point.x * 7919f) % 360f));
            t.localScale = Vector3.one;
            mark.size = new Vector3(size, size * 1.25f, 0.36f);
            mark.pivot = Vector3.zero;
            t.SetParent(bone, true);
            mark.gameObject.SetActive(true);
            if (LR2.Core.LR2RunFlags.HasFlag("-lr2SoldierWoundLog")) Debug.Log($"[LR2] WOUND {name} on {bone.name}, {size:F2} m");
        }
    }
}
