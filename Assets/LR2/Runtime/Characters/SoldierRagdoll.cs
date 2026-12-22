using System;
using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.Characters
{
    [Serializable]
    public class RagdollBone
    {
        public Rigidbody body;
        public Collider collider;
    }

    /// <summary>
    /// The bone hitboxes double as ragdoll bodies: kinematic + Hitbox layer while alive (raycast only), dynamic +
    /// Ragdoll layer when dead. The killing bullet's impulse is applied at the hit point.
    /// </summary>
    public class SoldierRagdoll : MonoBehaviour
    {
        [SerializeField] private List<RagdollBone> bones = new List<RagdollBone>();
        [SerializeField] private float impulseScale = 1.35f;
        [SerializeField] private float maxImpulse = 135f;
        [SerializeField, Range(0f, 1f)] private float inheritVelocity = 0.85f;

        public bool IsActive { get; private set; }
        public IReadOnlyList<RagdollBone> Bones => bones;

        private Vector3[] _restLocalPos;
        private Quaternion[] _restLocalRot;
        private bool _restCaptured;
        private readonly List<Collider> _belly = new List<Collider>();

        public void SetBones(List<RagdollBone> newBones)
        {
            bones = newBones ?? new List<RagdollBone>();
            _restCaptured = false;
            CaptureRestPose();
        }

        private void Awake()
        {
            CaptureRestPose();
            CloseTorsoGap();
            SetKinematic(true);
        }

        /// <summary>
        /// The hip box ends at the Spine bone and the chest box begins at the Chest bone, so the 6 to 9 cm between them belonged to
        /// nobody and four of ten rounds aimed at the middle of the body went through it (found 12-21 in the match log's
        /// crosshair_target_id). A box on each bone in between closes the gap. It has no body of its own, so the ragdoll is as before,
        /// and it is off while the ragdoll falls.
        /// </summary>
        private void CloseTorsoGap()
        {
            Hitbox hips = null, chest = null;
            foreach (var b in bones)
            {
                var hb = b != null && b.collider is BoxCollider ? b.collider.GetComponent<Hitbox>() : null;
                if (hb == null) continue;
                if (hb.Zone == HitZone.LowerTorso) hips = hb;
                else if (hb.Zone == HitZone.UpperTorso) chest = hb;
            }
            if (hips == null || chest == null || !chest.transform.IsChildOf(hips.transform)) return;
            Vector3 like = Vector3.Scale(((BoxCollider)chest.GetComponent<Collider>()).size, chest.transform.lossyScale);
            for (Transform upper = chest.transform, t = upper.parent; t != null && t != hips.transform; upper = t, t = t.parent)
            {
                if (t.GetComponent<Collider>() != null) continue;
                Vector3 to = t.InverseTransformPoint(upper.position);
                float scale = Mathf.Max(0.0001f, Mathf.Abs(t.lossyScale.x));
                var box = t.gameObject.AddComponent<BoxCollider>();
                box.center = to * 0.5f;
                // 1.5 cm into both neighbours, so that a bent back opens no wedge
                box.size = new Vector3(like.x / scale, Mathf.Abs(to.y) + 0.03f / scale, like.z / scale);
                t.gameObject.AddComponent<Hitbox>().Configure(hips.Owner, HitZone.LowerTorso);
                _belly.Add(box);
            }
        }

        /// <summary>Snapshots authored bone rest transforms before physics ragdoll activation (B136h).</summary>
        private void CaptureRestPose()
        {
            if (_restCaptured || bones == null || bones.Count == 0) return;
            _restLocalPos = new Vector3[bones.Count];
            _restLocalRot = new Quaternion[bones.Count];
            for (int i = 0; i < bones.Count; i++)
            {
                var b = bones[i];
                if (b == null || b.body == null) continue;
                Transform tf = b.body.transform;
                _restLocalPos[i] = tf.localPosition;
                _restLocalRot[i] = tf.localRotation;
            }
            _restCaptured = true;
        }

        public void Activate(DamageInfo info)
        {
            LR2.Core.LR2HitchLog.Mark("ragdoll");
            CaptureRestPose();
            var animator = GetComponent<Animator>();
            if (animator != null) animator.enabled = false;
            var combatant = GetComponent<Combatant>();
            Vector3 velocity = combatant != null ? combatant.Velocity * inheritVelocity : Vector3.zero;

            Physics.SyncTransforms();
            SetKinematic(false);
            Rigidbody closest = null;
            float best = float.MaxValue;
            foreach (var b in bones)
            {
                if (b == null || b.body == null) continue;
                b.body.linearVelocity = velocity;
                b.body.angularVelocity = Vector3.zero;
                float d = (b.body.worldCenterOfMass - info.point).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    closest = b.body;
                }
            }

            if (closest != null && info.direction.sqrMagnitude > 0.001f)
            {
                float impulse = Mathf.Min(maxImpulse, Mathf.Max(info.force, 25f) * impulseScale);
                closest.AddForceAtPosition(info.direction.normalized * impulse, info.point, ForceMode.Impulse);
            }
            IsActive = true;
        }

        public void Deactivate()
        {
            SetKinematic(true);
            RestoreRestPose();
            Physics.SyncTransforms();
            IsActive = false;
        }

        private void RestoreRestPose()
        {
            if (!_restCaptured || bones == null || _restLocalPos == null || _restLocalRot == null) return;
            int n = Mathf.Min(bones.Count, Mathf.Min(_restLocalPos.Length, _restLocalRot.Length));
            for (int i = 0; i < n; i++)
            {
                var b = bones[i];
                if (b == null || b.body == null) continue;
                Transform tf = b.body.transform;
                tf.localPosition = _restLocalPos[i];
                tf.localRotation = _restLocalRot[i];
            }
        }

        private void SetKinematic(bool kinematic)
        {
            foreach (var box in _belly) if (box != null) box.enabled = kinematic;
            foreach (var b in bones)
            {
                if (b == null || b.body == null) continue;
                if (!kinematic)
                {
                    b.body.isKinematic = false;
                    b.body.interpolation = RigidbodyInterpolation.Interpolate;
                    b.body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                }
                else
                {
                    b.body.interpolation = RigidbodyInterpolation.None;
                    b.body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    if (!b.body.isKinematic)
                    {
                        b.body.linearVelocity = Vector3.zero;
                        b.body.angularVelocity = Vector3.zero;
                    }
                    b.body.isKinematic = true;
                }
                if (b.collider != null) b.collider.gameObject.layer = kinematic ? LR2Layers.Hitbox : LR2Layers.Ragdoll;
            }
        }
    }
}
