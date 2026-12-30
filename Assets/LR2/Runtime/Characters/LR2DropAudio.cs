using System.Collections.Generic;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// Physics-synced body-fall thuds for ragdolls and ground-impact clatter for dropped weapons, replacing the
    /// hardcoded 0.22 s / 0.28 s death delays and silent weapon drops. Uses LR2QolAudio's own dice so bot RNG
    /// stays untouched. Off with <c>-lr2NoDropAudio</c>.
    /// </summary>
    public static class LR2DropAudio
    {
        private static bool? s_enabled;
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoDropAudio");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_enabled = null;
        }
    }

    /// <summary>Listens for ragdoll torso/head collisions after death and triggers velocity-scaled body-fall audio.</summary>
    public sealed class LR2RagdollFallAudio : MonoBehaviour
    {
        private bool _wired;
        private bool _armed;
        private bool _isLocal;
        private int _hits;
        private float _armedAt;
        private float _lastHit = -1f;
        private Rigidbody _torsoBody;

        public void Arm(IReadOnlyList<RagdollBone> bones, bool isLocal)
        {
            if (!_wired && bones != null)
            {
                _wired = true;
                int attached = 0;
                for (int i = 0; i < bones.Count && attached < 4; i++)
                {
                    var b = bones[i];
                    if (b == null || b.body == null || b.collider == null) continue;
                    if (!b.collider.TryGetComponent<Hitbox>(out var hb)) continue;
                    if (hb.Zone != HitZone.LowerTorso && hb.Zone != HitZone.UpperTorso && hb.Zone != HitZone.Head) continue;
                    if (_torsoBody == null && (hb.Zone == HitZone.LowerTorso || hb.Zone == HitZone.UpperTorso))
                        _torsoBody = b.body;
                    var tap = b.body.gameObject.GetComponent<LR2RagdollBoneTap>();
                    if (tap == null) tap = b.body.gameObject.AddComponent<LR2RagdollBoneTap>();
                    tap.owner = this;
                    attached++;
                }
                if (attached == 0)
                {
                    for (int i = 0; i < bones.Count && attached < 3; i++)
                    {
                        var b = bones[i];
                        if (b == null || b.body == null) continue;
                        if (_torsoBody == null) _torsoBody = b.body;
                        var tap = b.body.gameObject.GetComponent<LR2RagdollBoneTap>();
                        if (tap == null) tap = b.body.gameObject.AddComponent<LR2RagdollBoneTap>();
                        tap.owner = this;
                        attached++;
                    }
                }
            }
            _armed = true;
            _isLocal = isLocal;
            _hits = 0;
            _armedAt = Time.time;
            _lastHit = -1f;
        }

        public void Disarm()
        {
            _armed = false;
        }

        internal void OnBoneHit(Collision c, Vector3 fallbackPos)
        {
            if (!_armed || _hits >= 2 || Time.time - _lastHit < 0.12f) return;
            if (c.transform.IsChildOf(transform)) return;
            float speed = c.relativeVelocity.magnitude;
            if (speed < 1.2f) return;
            _lastHit = Time.time;
            Vector3 pt = c.contactCount > 0 ? c.GetContact(0).point : fallbackPos;
            float vol = Mathf.Clamp(speed / 4.2f, 0.35f, 1f) * (_hits == 0 ? 1f : 0.45f);
            var common = LR2CommonSounds.Instance;
            if (common != null && common.bodyFall != null && common.bodyFall.IsValid)
            {
                if (_isLocal)
                    LR2QolAudio.PlaySet(common.bodyFall, Vector3.zero, vol, 0f, true, _hits == 0 ? 1f : 1.06f, 0f, 16);
                else
                    LR2QolAudio.PlaySet(common.bodyFall, pt, vol, 0f, false, _hits == 0 ? 1f : 1.06f, 1f);
            }
            if (_hits == 0)
            {
                var fl = FoleyLibrary.Instance;
                if (fl != null && fl.clothWalk != null && fl.clothWalk.IsValid)
                {
                    if (_isLocal)
                        LR2QolAudio.PlaySet(fl.clothWalk, Vector3.zero, 0.42f, 0.02f, true, 0.94f, 0f, 20);
                    else
                        LR2QolAudio.PlaySet(fl.clothWalk, pt, 0.42f, 0.02f, false, 0.94f, 1f);
                }
            }
            _hits++;
        }

        private void Update()
        {
            if (!_armed) return;
            float age = Time.time - _armedAt;
            if (_hits == 0 && age >= 0.38f && (_torsoBody == null || _torsoBody.linearVelocity.sqrMagnitude < 0.25f))
            {
                var common = LR2CommonSounds.Instance;
                if (common != null && common.bodyFall != null && common.bodyFall.IsValid)
                {
                    if (_isLocal)
                        LR2QolAudio.PlaySet(common.bodyFall, Vector3.zero, 0.55f, 0f, true, 0.96f, 0f, 16);
                    else
                        LR2QolAudio.PlaySet(common.bodyFall, transform.position, 0.55f, 0f, false, 0.96f, 1f);
                }
                _armed = false;
                return;
            }
            if (age > 3.5f) _armed = false;
        }
    }

    internal sealed class LR2RagdollBoneTap : MonoBehaviour
    {
        public LR2RagdollFallAudio owner;

        private void OnCollisionEnter(Collision c)
        {
            if (owner != null) owner.OnBoneHit(c, transform.position);
        }
    }

    /// <summary>Velocity-scaled ground-impact clatter for a dropped weapon prop (max 2 impacts).</summary>
    public sealed class LR2DroppedWeaponAudio : MonoBehaviour
    {
        private int _hits;
        private float _lastHit = -1f;

        private void OnCollisionEnter(Collision c)
        {
            float speed = c.relativeVelocity.magnitude;
            if (_hits >= 2 || speed < 0.7f || Time.time - _lastHit < 0.08f) return;
            _lastHit = Time.time;
            var lib = FoleyLibrary.Instance;
            if (lib == null) return;
            var set = _hits == 0 ? lib.weaponLand : lib.weaponRattle;
            if (set == null || !set.IsValid) return;
            Vector3 pt = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
            LR2QolAudio.PlaySet(set, pt, Mathf.Clamp(speed / 4.8f, 0.2f, 1f) * (_hits == 0 ? 1f : 0.45f));
            _hits++;
        }
    }
}
