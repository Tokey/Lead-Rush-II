using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B430: a fallen man rests on his helmet and pack. The ragdoll's own shapes are those of a bare head and chest, so both sank into
    /// the ground. Two more shapes on the same bodies, on only while he is dead: they are no hitboxes of the living.
    /// </summary>
    public sealed partial class LR2SpaceSuit
    {
        private Transform _helmBone, _packBone;
        private Vector3 _helmAt, _packAt;
        private Quaternion _packRot;
        private float _helmRadius;
        private SphereCollider _helmBall;
        private BoxCollider _packBox;
        private bool _lying;

        private void Lie(bool dead)
        {
            if (dead == _lying) return;
            _lying = dead;
            if (dead && _helmBall == null) MakeRest();
            if (_helmBall != null) _helmBall.enabled = dead;
            if (_packBox != null) _packBox.enabled = dead;
        }

        private void MakeRest()
        {
            var ragdoll = GetComponent<SoldierRagdoll>();
            if (ragdoll == null) return;
            foreach (var b in ragdoll.Bones)
            {
                if (b == null || b.body == null || b.collider == null || !b.collider.TryGetComponent<Hitbox>(out var box)) continue;
                if (box.Zone == HitZone.Head && _helmBall == null && _helmBone != null)
                {
                    var go = Rest("helmet", b.body.transform, _helmBone.TransformPoint(_helmAt), Quaternion.identity);
                    _helmBall = go.AddComponent<SphereCollider>();
                    _helmBall.radius = _helmRadius;
                }
                else if (box.Zone == HitZone.UpperTorso && _packBox == null && _packBone != null)
                {
                    var go = Rest("pack", b.body.transform, _packBone.TransformPoint(_packAt), _packBone.rotation * _packRot);
                    _packBox = go.AddComponent<BoxCollider>();
                    _packBox.size = new Vector3(0.28f, 0.38f, 0.12f);
                }
            }
        }

        // a child of the ragdoll body in world sizes
        private static GameObject Rest(string what, Transform body, Vector3 at, Quaternion rot)
        {
            var go = new GameObject("Suit rest " + what) { layer = LR2Layers.Ragdoll };
            go.transform.SetPositionAndRotation(at, rot);
            go.transform.SetParent(body, true);
            go.transform.localScale = Vector3.one / Mathf.Max(0.001f, Mathf.Abs(body.lossyScale.x));
            return go;
        }
    }
}
