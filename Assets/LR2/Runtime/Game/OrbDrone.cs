using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.Game
{
    /// <summary>
    /// The legacy LeadRush "orb" enemy, re-imagined as a seeker drone: hovers toward the nearest soldier, telegraphs
    /// when close (light pulse + alert), and detonates on contact. Dies (pops) when shot.
    /// </summary>
    [RequireComponent(typeof(Combatant), typeof(Health))]
    public partial class OrbDrone : MonoBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float speed = 4.6f;
        [SerializeField] private float acceleration = 6f;
        [SerializeField] private float hoverHeight = 1.4f;
        [SerializeField] private float bobAmplitude = 0.12f;
        [SerializeField] private float avoidDistance = 2.2f;

        [Header("Attack")]
        [SerializeField] private float alertDistance = 8f;
        [SerializeField] private float detonateDistance = 1.3f;
        [SerializeField] private float blastRadius = 3.5f;
        [SerializeField] private float blastDamage = 75f;

        [Header("Visuals")]
        [SerializeField] private Transform spinner;
        [SerializeField] private Light glow;
        [SerializeField] private GameObject explosionPrefab;
        [SerializeField] private float spinSpeed = 220f;

        private Combatant _self;
        private Health _health;
        private Vector3 _velocity;
        private bool _alerted;
        private bool _dead;
        private float _baseGlow;
        private float _seed;
        private bool _rangeTargetMode;
        private Bounds _rangeBounds;
        private float _rangeSpeed = 2.8f;
        private Vector3 _rangeMoveDir;
        private float _nextRangeDirAt;
        private static Material _rangeShellMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRangeStatics() => _rangeShellMat = null;

        public GameObject ExplosionPrefab { get => explosionPrefab; set => explosionPrefab = value; }
        public bool IsRangeTarget => _rangeTargetMode;
        public bool IsDead => _dead;
        public float WorldRadius => 0.32f * Mathf.Max(0.1f, transform.lossyScale.x);
        public float SpawnTime { get; private set; }

        /// <summary>Configures this drone as a non-lethal AimLab range target gliding smoothly inside a bounded 3D plane.</summary>
        public void ConfigureRangeTarget(Bounds planeBounds, float moveSpeed = 2.8f, float maxHp = 35f)
        {
            _rangeTargetMode = true;
            _rangeBounds = planeBounds;
            _rangeSpeed = Mathf.Max(0.4f, moveSpeed);
            _rangeMoveDir = RandomRangeDir();
            _nextRangeDirAt = Time.time + Random.Range(0.9f, 2.0f);
            SpawnTime = Time.time;
            transform.localScale = Vector3.one * 1.15f;

            if (_self != null) _self.DisplayName = "TARGET DRONE";
            if (_health != null)
            {
                _health.MaxHealth = Mathf.Max(10f, maxHp);
                _health.Revive();
                _health.CancelSpawnProtection(); // AimLab targets must be immediately hittable from frame 0
            }
            var shell = transform.Find("Shell");
            if (shell != null)
            {
                var r = shell.GetComponent<Renderer>();
                if (r != null)
                {
                    if (_rangeShellMat == null && r.sharedMaterial != null)
                    {
                        _rangeShellMat = new Material(r.sharedMaterial);
                        _rangeShellMat.name = "AimLabRangeDrone_Mat";
                        Color cyan = new Color(0.08f, 0.86f, 1.0f, 1f);
                        if (_rangeShellMat.HasProperty("_BaseColor")) _rangeShellMat.SetColor("_BaseColor", cyan);
                        if (_rangeShellMat.HasProperty("_EmissiveColor")) _rangeShellMat.SetColor("_EmissiveColor", cyan * 450f);
                    }
                    if (_rangeShellMat != null) r.sharedMaterial = _rangeShellMat;
                }
            }
            if (glow != null)
            {
                glow.color = new Color(0.18f, 0.90f, 1.0f);
                glow.range = 4.5f;
                glow.intensity = _baseGlow = 1500f;
            }
        }

        private static Vector3 RandomRangeDir()
        {
            Vector3 d = new Vector3(Random.Range(-1f, 1f), Random.Range(-0.55f, 0.55f), Random.Range(-0.18f, 0.18f));
            return d.sqrMagnitude > 0.01f ? d.normalized : Vector3.right;
        }

        private void Awake()
        {
            _self = GetComponent<Combatant>();
            _health = GetComponent<Health>();
            _self.Team = TeamId.Hostile;
            _self.IsBot = true;
            _self.SetAimPoints(transform, transform, transform);
            if (string.IsNullOrEmpty(_self.DisplayName) || _self.DisplayName == "Soldier") _self.DisplayName = "SEEKER DRONE";
            _health.Died += OnDied;
            _health.CancelSpawnProtection();
            SpawnTime = Time.time;
            if (glow != null) _baseGlow = glow.intensity;
            _seed = Random.value * 10f;
        }

        private void OnDestroy()
        {
            if (_health != null) _health.Died -= OnDied;
        }

        private void Update()
        {
            if (_dead) return;
            if (_rangeTargetMode)
            {
                UpdateRangeTarget();
                return;
            }
            Combatant target = FindTarget(out float dist);
            _faceAt = target != null && dist < 40f ? target.ChestPosition : (Vector3?)null;
            Vector3 pos = transform.position;
            Vector3 desired = Vector3.zero;

            if (target != null)
            {
                Vector3 aim = target.ChestPosition;
                Vector3 to = aim - pos;
                desired = to.normalized * speed;
                if (dist < alertDistance && !_alerted)
                {
                    _alerted = true;
                    var s = LR2CommonSounds.Instance;
                    if (s != null) LR2Audio.PlayAt(s.orbAlert, pos);
                }
                if (dist < detonateDistance)
                {
                    Detonate();
                    return;
                }
            }

            // Keep hover height above ground and steer around obstacles.
            if (Physics.Raycast(pos, Vector3.down, out var ground, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                float targetY = ground.point.y + hoverHeight + Mathf.Sin(Time.time * 2.3f + _seed) * bobAmplitude;
                desired.y += (targetY - pos.y) * 3f;
            }
            if (_velocity.sqrMagnitude > 0.01f &&
                Physics.SphereCast(pos, 0.35f, _velocity.normalized, out var hit, avoidDistance, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                Vector3 slide = Vector3.ProjectOnPlane(desired, hit.normal);
                desired = slide + hit.normal * speed * 0.6f + Vector3.up * speed * 0.3f;
            }

            _velocity = Vector3.MoveTowards(_velocity, desired, acceleration * Time.deltaTime);
            transform.position = pos + _velocity * Time.deltaTime;
            if (_self != null) _self.Velocity = _velocity;

            if (spinner != null) spinner.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.Self);
            if (glow != null)
            {
                float pulse = _alerted ? 0.5f + 0.5f * Mathf.Sin(Time.time * 18f) : 0.85f + 0.15f * Mathf.Sin(Time.time * 3f);
                glow.intensity = _baseGlow * pulse * (_alerted ? 1.8f : 1f);
            }
        }

        private void UpdateRangeTarget()
        {
            float dt = Time.deltaTime;
            if (Time.time >= _nextRangeDirAt)
            {
                _nextRangeDirAt = Time.time + Random.Range(0.85f, 1.95f);
                _rangeMoveDir = RandomRangeDir();
            }

            Vector3 pos = transform.position;
            Vector3 min = _rangeBounds.min;
            Vector3 max = _rangeBounds.max;
            if (pos.x <= min.x && _rangeMoveDir.x < 0f) _rangeMoveDir.x = Mathf.Abs(_rangeMoveDir.x);
            else if (pos.x >= max.x && _rangeMoveDir.x > 0f) _rangeMoveDir.x = -Mathf.Abs(_rangeMoveDir.x);
            if (pos.y <= min.y && _rangeMoveDir.y < 0f) _rangeMoveDir.y = Mathf.Abs(_rangeMoveDir.y);
            else if (pos.y >= max.y && _rangeMoveDir.y > 0f) _rangeMoveDir.y = -Mathf.Abs(_rangeMoveDir.y);
            if (pos.z <= min.z && _rangeMoveDir.z < 0f) _rangeMoveDir.z = Mathf.Abs(_rangeMoveDir.z);
            else if (pos.z >= max.z && _rangeMoveDir.z > 0f) _rangeMoveDir.z = -Mathf.Abs(_rangeMoveDir.z);

            Vector3 desired = _rangeMoveDir * _rangeSpeed;
            desired.y += Mathf.Sin(Time.time * 2.4f + _seed) * 0.35f;
            _velocity = Vector3.MoveTowards(_velocity, desired, acceleration * dt);
            pos += _velocity * dt;
            pos.x = Mathf.Clamp(pos.x, min.x, max.x);
            pos.y = Mathf.Clamp(pos.y, min.y, max.y);
            pos.z = Mathf.Clamp(pos.z, min.z, max.z);
            transform.position = pos;
            if (_self != null) _self.Velocity = _velocity;

            if (spinner != null) spinner.Rotate(Vector3.up, spinSpeed * 1.4f * dt, Space.Self);
            if (glow != null) glow.intensity = _baseGlow * (0.9f + 0.1f * Mathf.Sin(Time.time * 4f + _seed));
        }

        private Combatant FindTarget(out float bestDist)
        {
            Combatant best = null;
            bestDist = float.MaxValue;
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || c == _self || !c.IsAlive || c.Team == TeamId.Hostile) continue;
                float d = Vector3.Distance(transform.position, c.ChestPosition);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = c;
                }
            }
            return best;
        }

        private void Detonate()
        {
            if (_dead) return;
            Vector3 pos = transform.position;
            foreach (var c in Combatant.All.ToArrayCopy())
            {
                if (c == null || c == _self || !c.IsAlive) continue;
                float d = Vector3.Distance(pos, c.ChestPosition);
                if (d > blastRadius) continue;
                if (Physics.Linecast(pos, c.ChestPosition, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                var health = c.Health;
                if (health == null) continue;
                var info = new DamageInfo
                {
                    amount = blastDamage * (1f - d / blastRadius),
                    type = DamageType.Explosion,
                    attacker = _self,
                    source = gameObject,
                    weaponName = "Drone",
                    point = c.ChestPosition,
                    direction = (c.ChestPosition - pos).normalized,
                    distance = d,
                    force = 120f
                };
                health.ApplyDamage(ref info);
            }
            GameEvents.RaiseNoise(_self, pos, 45f, NoiseType.Explosion, "drone");
            _health.Kill(DamageType.Explosion);
        }

        private void OnDied(DamageInfo info)
        {
            if (_dead) return;
            _dead = true;
            // B112: seeker drones burst in the Particle Pack's energy explosion
            var fxLib = LR2.FX.LR2FxLibrary.Instance;
            if (fxLib != null && fxLib.packEnergyExplosion != null)
            {
                LR2.FX.PackFx.Spawn(fxLib.packEnergyExplosion, transform.position, Quaternion.identity, 0.75f, 4f);
                LR2.FX.ExplosionFlash.Spawn(transform.position, new Color(0.55f, 0.75f, 1f), 30000f, 12f, 0.35f);
            }
            else if (explosionPrefab != null) LR2Pool.Spawn(explosionPrefab, transform.position, Quaternion.identity, 4f);
            var s = LR2CommonSounds.Instance;
            if (s != null)
            {
                // B126: the blast (heard across the map), then the debris rattle that used to be the only sound
                LR2Audio.PlayAt(s.droneExplode, transform.position);
                LR2Audio.PlayAt(s.orbExplode, transform.position, 0.8f, 0.05f);
            }
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = false;
            foreach (var col in GetComponentsInChildren<Collider>()) col.enabled = false;
            if (glow != null) glow.enabled = false;
            Destroy(gameObject, 0.2f);
        }
    }

    internal static class CombatantListExtensions
    {
        public static Combatant[] ToArrayCopy(this System.Collections.Generic.IReadOnlyList<Combatant> list)
        {
            var arr = new Combatant[list.Count];
            for (int i = 0; i < list.Count; i++) arr[i] = list[i];
            return arr;
        }
    }
}
