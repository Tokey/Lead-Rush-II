using System;
using System.Collections.Generic;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.Weapons.Special
{
    /// <summary>
    /// B429: 40 mm impact-detonated grenade fired by DRUMMER GL-6.
    /// Swept raycast per FixedUpdate prevents tunnelling; below <see cref="ArmDistance"/> it bounces once
    /// and detonates after a 0.45 s safety fuse so point-blank misfires can still punish the shooter.
    /// </summary>
    public sealed class LR2LaunchedGrenade : MonoBehaviour
    {
        public const float LaunchSpeed = 32f;
        public const float Gravity = 13f;
        public const float ArmDistance = 2.5f;
        public const float DirectDamage = 155f;
        public const float SplashDamage = 125f;
        public const float LethalRadius = 2.2f;
        public const float MaxRadius = 5.8f;

        /// <summary>Server hook: raised when a real 40 mm shell is fired so clients spawn a visual copy.</summary>
        public static Action<Combatant, Vector3, Vector3> NetLaunched;

        private static readonly Collider[] s_overlap = new Collider[256];
        private static readonly HashSet<Health> s_hit = new HashSet<Health>(16);

        private Combatant _thrower;
        private Vector3 _velocity;
        private float _travelled;
        private float _safetyFuse = 4.5f;
        private bool _bounced;
        private bool _cosmeticOnly;
        private bool _exploded;
        private MeshRenderer _mr;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => NetLaunched = null;

        public static LR2LaunchedGrenade Fire(Combatant thrower, Vector3 origin, Vector3 direction, bool cosmeticOnly = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "LR2_40mmShell";
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.position = origin;
            go.transform.rotation = Quaternion.LookRotation(direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.forward);
            go.transform.localScale = new Vector3(0.04f, 0.052f, 0.04f);       // a 40 mm shell: 4 cm thick, 10 cm long
            go.transform.Rotate(90f, 0f, 0f, Space.Self);
            go.layer = LR2Layers.Debris;

            var proj = go.AddComponent<LR2LaunchedGrenade>();
            proj._mr = go.GetComponent<MeshRenderer>();
            if (proj._mr != null) proj._mr.sharedMaterial = LR2SpecialGunGeo.GetMaterial(LR2SpecialGunGeo.MatAccent);
            proj._thrower = thrower;
            proj._velocity = direction.normalized * LaunchSpeed;
            proj._cosmeticOnly = cosmeticOnly;

            if (!cosmeticOnly) NetLaunched?.Invoke(thrower, origin, proj._velocity);
            return proj;
        }

        private void FixedUpdate()
        {
            if (_exploded) return;
            float dt = Time.fixedDeltaTime;
            _safetyFuse -= dt;
            if (_safetyFuse <= 0f)
            {
                Explode(transform.position, Vector3.up, null);
                return;
            }

            Vector3 prev = transform.position;
            _velocity += Vector3.down * (Gravity * dt);
            Vector3 step = _velocity * dt;
            float dist = step.magnitude;

            if (dist > 1e-4f)
            {
                if (Physics.Raycast(prev, step / dist, out var hit, dist + 0.05f, LR2Layers.BulletMask, QueryTriggerInteraction.Ignore))
                {
                    var hb = hit.collider.GetComponent<Hitbox>();
                    if (hb != null && _thrower != null && hb.Combatant == _thrower)
                    {
                        transform.position = prev + step;
                        _travelled += dist;
                        return;
                    }
                    _travelled += hit.distance;
                    if (_travelled < ArmDistance && !_bounced && hb == null)
                    {
                        // Short arming bounce: still dangerous after 0.45 s safety fuse
                        _bounced = true;
                        _safetyFuse = Mathf.Min(_safetyFuse, 0.45f);
                        transform.position = hit.point + hit.normal * 0.06f;
                        _velocity = Vector3.Reflect(_velocity, hit.normal) * 0.42f;
                        return;
                    }
                    Explode(hit.point + hit.normal * 0.08f, hit.normal, hit.collider);
                    return;
                }
            }

            transform.position = prev + step;
            _travelled += dist;
            if (_velocity.sqrMagnitude > 0.25f)
                transform.rotation = Quaternion.LookRotation(_velocity.normalized) * Quaternion.Euler(90f, 0f, 0f);
        }

        private void Explode(Vector3 pos, Vector3 normal, Collider directCol)
        {
            if (_exploded) return;
            _exploded = true;

            if (!_cosmeticOnly)
            {
                Health directHealth = null;
                if (directCol != null)
                {
                    var hb = directCol.GetComponent<Hitbox>();
                    directHealth = hb != null ? hb.Owner : directCol.GetComponentInParent<Health>();
                    if (directHealth != null && directHealth.IsAlive)
                    {
                        var dInfo = new DamageInfo
                        {
                            amount = DirectDamage,
                            type = DamageType.Explosion,
                            zone = hb != null ? hb.Zone : HitZone.UpperTorso,
                            attacker = _thrower,
                            source = gameObject,
                            weaponName = "DRUMMER",
                            point = pos,
                            normal = normal,
                            direction = _velocity.normalized,
                            distance = _travelled,
                            force = 110f,
                        };
                        directHealth.ApplyDamage(ref dInfo);
                    }
                }

                s_hit.Clear();
                if (directHealth != null) s_hit.Add(directHealth);
                int n = Physics.OverlapSphereNonAlloc(pos, MaxRadius, s_overlap, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var col = s_overlap[i];
                    if (col == null) continue;
                    var health = col.GetComponentInParent<Health>();
                    if (health == null || !health.IsAlive || !s_hit.Add(health)) continue;
                    var victim = health.GetComponent<Combatant>();
                    Vector3 target = victim != null ? victim.ChestPosition : col.bounds.center;
                    float dist = Vector3.Distance(pos, target);
                    float k = dist <= LethalRadius ? 1f : Mathf.Clamp01(1f - (dist - LethalRadius) / Mathf.Max(0.1f, MaxRadius - LethalRadius));
                    if (k <= 0f) continue;
                    if (Physics.Linecast(pos, target, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        k *= 0.25f;
                    var info = new DamageInfo
                    {
                        amount = SplashDamage * k * k,
                        type = DamageType.Explosion,
                        zone = HitZone.UpperTorso,
                        attacker = _thrower,
                        source = gameObject,
                        weaponName = "DRUMMER",
                        point = target,
                        normal = (target - pos).normalized,
                        direction = (target - pos).normalized,
                        distance = dist,
                        force = 95f * k,
                    };
                    health.ApplyDamage(ref info);
                }

                LR2.World.WallBreach.OnBlast(pos, 0.7f, _thrower);
            }

            // a shell with a fifth of a hand grenade's charge gives far less light: near the player no white screen
            LR2Blast.ChargeLight = 0.3f;
            bool drawn = LR2Blast.Frag(pos);
            LR2Blast.ChargeLight = 1f;
            if (!drawn)
                ExplosionFlash.Spawn(pos + Vector3.up * 0.8f, new Color(1f, 0.56f, 0.18f), 120000f, 24f, 0.25f);
            LR2Audio.PlayClip(LR2Grenade.GetMegaBoomClip(), pos, 0.92f, UnityEngine.Random.Range(1.06f, 1.16f), 12f, 180f, 0.85f, AudioCategory.Weapons, 16, 0f, null, true);
            GameEvents.RaiseNoise(_thrower, pos, 115f, NoiseType.Explosion, "40mm");
            LR2GunAudio.OnExplosionNearListener(pos, Vector3.Distance(LR2Audio.ListenerPosition, pos));
            Destroy(gameObject);
        }
    }
}
