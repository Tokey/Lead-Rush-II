using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// B290, part 1.1: how a body gives way. At a death every part used to get the same speed and to go limp in one step, so the legs
    /// of a runner stopped in the air. Now every part goes on with the speed it had in the last frames, and the muscles let go over
    /// about half a second: the trunk last, the legs early, the part that was hit at once. After a shot in the head hardly anything
    /// is held. Looks only: when a soldier dies, where the bullet pushes and what stops bullets is as before. Live play; automated
    /// runs only with <c>-lr2LivingFall</c>, off with <c>-lr2NoLivingFall</c>.
    /// </summary>
    public partial class SoldierRagdoll
    {
        private static bool? s_living;
        public static bool LivingFall => s_living ??= !LR2RunFlags.HasFlag("-lr2NoLivingFall") && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2LivingFall"));

        // a held joint swings back about 2.8 times a second, damped at 70 %; weak enough for the 0.02 s step
        private const float Pull = 300f, Brake = 24f;
        private const float MostSpeed = 6f, MostTurn = 14f;      // of a part against the body, m/s and rad/s
        private const float MostYaw = 4f;                        // rad/s of his own turn: a flick of the mouse does not whirl a body round

        private struct Part
        {
            public Vector3 at;                   // in the space of the soldier
            public Quaternion turn;
            public Vector3 speed, spin;          // along the axes of the world
            public Rigidbody holds;              // the part it hangs on
            public Quaternion held;              // how it sat on that part at the death
            public float tone;                   // share of the pull, 0 = limp
        }
        private Part[] _parts;
        private bool _seen;
        private Quaternion _facing;              // of the soldier when the parts were measured
        private float _toneFor, _toneSince;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetLiving() => s_living = null;
        /// <summary>For a comparison in one run; null: what the command line says.</summary>
        internal static void Test(bool? on) => s_living = on;

        // the speed of every part from the poses of the last frames: bodies moved by the animation have none of their own
        private void LateUpdate()
        {
            if (IsActive || !LivingFall || bones == null || bones.Count == 0) return;
            float dt = Time.deltaTime;
            if (dt < 1e-4f) return;
            if (_parts == null || _parts.Length != bones.Count) { _parts = new Part[bones.Count]; _seen = false; }
            Quaternion facing = transform.rotation, back = Quaternion.Inverse(facing);
            Vector3 root = transform.position;
            float own = _seen ? Axis(facing * Quaternion.Inverse(_facing)).y / dt : 0f, flick = Mathf.Max(0f, Mathf.Abs(own) - MostYaw);
            for (int i = 0; i < _parts.Length; i++)
            {
                var b = bones[i];
                if (b == null || b.body == null) continue;
                b.body.transform.GetPositionAndRotation(out Vector3 at, out Quaternion turn);
                at -= root;
                ref Part p = ref _parts[i];
                if (_seen)
                {
                    Vector3 spin = Axis(turn * Quaternion.Inverse(_facing * p.turn)) / dt, speed = (at - _facing * p.at) / dt;
                    if (flick > 0f && spin.y * own > 0f)
                    {
                        float over = Mathf.Min(flick, Mathf.Max(0f, Mathf.Abs(spin.y) - MostYaw)) * Mathf.Sign(own);
                        spin.y -= over;
                        speed -= Vector3.Cross(new Vector3(0f, over, 0f), at);
                    }
                    p.speed = Vector3.Lerp(p.speed, Vector3.ClampMagnitude(speed, MostSpeed), 0.5f);
                    p.spin = Vector3.Lerp(p.spin, Vector3.ClampMagnitude(spin, MostTurn), 0.5f);
                }
                else p.speed = p.spin = Vector3.zero;
                p.at = back * at;
                p.turn = back * turn;
            }
            _facing = facing;
            _seen = true;
        }

        /// <summary>A turn as axis times angle in radians, the short way round.</summary>
        private static Vector3 Axis(Quaternion q)
        {
            if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            Vector3 v = new Vector3(q.x, q.y, q.z);
            float s = v.magnitude;
            return s < 1e-5f ? v * 2f : v * (2f * Mathf.Atan2(s, q.w) / s);
        }

        /// <summary>The body falls from the pose that was drawn last: a frag or a fire kills after the frame has put the clip's legs back. After a bullet it changes nothing.</summary>
        public void BackToDrawn()
        {
            if (IsActive || !LivingFall || !_seen || _parts == null || _parts.Length != bones.Count) return;
            transform.GetPositionAndRotation(out Vector3 root, out Quaternion facing);
            for (int i = 0; i < _parts.Length; i++)          // the list has every part behind the one it hangs on
            {
                var b = bones[i];
                if (b != null && b.body != null) b.body.transform.SetPositionAndRotation(root + facing * _parts[i].at, facing * _parts[i].turn);
            }
        }

        /// <summary>After the bodies are free and have the speed of the soldier, before the push of the bullet.</summary>
        private void BeginFall(DamageInfo info, Rigidbody struck)
        {
            _toneFor = 0f;
            if (!LivingFall || _parts == null || _parts.Length != bones.Count) return;
            bool head = info.zone == HitZone.Head || info.zone == HitZone.Neck;
            float all = head ? 0.12f : info.type == DamageType.Explosion ? 0.35f : 1f;
            _toneFor = head ? 0.2f : 0.35f + 0.25f * Mathf.Repeat(transform.position.x * 7.31f + transform.position.z * 3.17f, 1f);
            _toneSince = 0f;
            for (int i = 0; i < _parts.Length; i++)
            {
                var b = bones[i];
                if (b == null || b.body == null) continue;
                ref Part p = ref _parts[i];
                if (_seen)
                {
                    // measured at the joint; a body wants the speed of its middle
                    b.body.linearVelocity += p.speed + Vector3.Cross(p.spin, b.body.worldCenterOfMass - b.body.position);
                    b.body.angularVelocity = p.spin;
                }
                var joint = b.body.GetComponent<Joint>();
                p.holds = joint != null ? joint.connectedBody : null;
                if (p.holds == null) continue;
                p.held = Quaternion.Inverse(p.holds.rotation) * b.body.rotation;
                var hit = b.collider != null ? b.collider.GetComponent<Hitbox>() : null;
                HitZone zone = hit != null ? hit.Zone : HitZone.Generic;
                p.tone = all * (zone == HitZone.Leg ? 0.3f : zone == HitZone.Arm ? 0.55f : zone == HitZone.Head ? 0.7f : 1f);
                // what was hit lets go, and with it what hangs on it
                if (struck != null && (b.body == struck || b.body.transform.IsChildOf(struck.transform)) && (zone == HitZone.Leg || zone == HitZone.Arm)) p.tone *= 0.1f;
            }
        }

        private void FixedUpdate()
        {
            if (!IsActive || _toneFor <= 0f || _parts == null) return;
            _toneSince += Time.fixedDeltaTime;
            float left = 1f - _toneSince / _toneFor;
            if (left <= 0f) { _toneFor = 0f; return; }
            left *= left;
            for (int i = 0; i < _parts.Length && i < bones.Count; i++)
            {
                ref Part p = ref _parts[i];
                var body = bones[i]?.body;
                if (body == null || p.holds == null || p.tone <= 0f) continue;
                Vector3 off = Axis(p.holds.rotation * p.held * Quaternion.Inverse(body.rotation));
                Vector3 pull = (off * Pull - (body.angularVelocity - p.holds.angularVelocity) * Brake) * (p.tone * left);
                // muscles pull at both ends: what turns the part turns the one it hangs on the other way
                Quaternion axes = body.rotation * body.inertiaTensorRotation;
                Vector3 torque = axes * Vector3.Scale(body.inertiaTensor, Quaternion.Inverse(axes) * pull);
                body.AddTorque(torque);
                p.holds.AddTorque(-torque);
            }
        }
    }
}
