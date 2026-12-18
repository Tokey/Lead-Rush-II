using System.Collections.Generic;
using LR2.AI;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// Makes scene props, crates, barriers, furniture, glass windows, and fuel barrels destructible.
    /// Reacts to bullets with a physical jolt, shatters into dynamic debris chunks when depleted, updates CoverPoints,
    /// and optionally detonates (explosive barrels / gas cylinders) with radial splash damage and chain reactions.
    /// </summary>
    public class DestructibleProp : MonoBehaviour, IDamageable
    {
        [Header("Durability")]
        public float maxHealth = 90f;
        public SurfaceType surface = SurfaceType.Wood;

        [Header("Explosion (optional)")]
        public bool explosive;
        public float blastRadius = 5.5f;
        public float blastDamage = 85f;
        public GameObject explosionPrefab;

        private float _hp;
        private bool _destroyed;
        private int _damageStage;
        private Vector3 _restPos;
        private Quaternion _restRot;
        private float _joltTimer;
        private Vector3 _joltDir;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public bool CanBeDamaged => !_destroyed;

        private void Awake()
        {
            _hp = Mathf.Max(1f, maxHealth);
            _restPos = transform.localPosition;
            _restRot = transform.localRotation;
            _renderers = GetComponentsInChildren<Renderer>(true);
        }

        private void Update()
        {
            if (_joltTimer <= 0f) return;
            _joltTimer -= Time.deltaTime;
            if (_joltTimer <= 0f)
            {
                transform.localPosition = _restPos;
                transform.localRotation = _restRot;
                return;
            }
            float t = _joltTimer / 0.09f;
            Vector3 localDir = transform.parent != null ? transform.parent.InverseTransformDirection(_joltDir) : _joltDir;
            localDir.y = 0f;
            if (localDir.sqrMagnitude > 0.001f) localDir.Normalize();
            transform.localPosition = _restPos + localDir * (0.025f * t);
            Vector3 tiltAxis = Vector3.Cross(Vector3.up, localDir);
            transform.localRotation = _restRot * Quaternion.AngleAxis(3.5f * t, tiltAxis.sqrMagnitude > 0.001f ? tiltAxis : Vector3.right);
        }

        public float ApplyDamage(ref DamageInfo info)
        {
            if (_destroyed) return 0f;
            float incoming = info.type == DamageType.Explosion ? info.amount * 2.4f : info.amount;
            float applied = Mathf.Min(_hp, Mathf.Max(0f, incoming));
            _hp -= applied;

            _joltDir = info.direction.sqrMagnitude > 0.001f ? info.direction.normalized : -info.normal;
            _joltTimer = 0.09f;

            if (_hp <= 0f) Shatter(info);
            else UpdateDamageStage(info);
            return applied;
        }

        private void UpdateDamageStage(DamageInfo info)
        {
            float frac = _hp / Mathf.Max(1f, maxHealth);
            int stage = frac <= 0.30f ? 2 : (frac <= 0.65f ? 1 : 0);
            if (stage <= _damageStage) return;
            _damageStage = stage;

            // Review (12-14): no lean. The colliders sit on the same transform as the mesh, so a 1.8 + 4.2 degree lean tilted
            // the cover geometry and the carved NavMesh obstacle under players and bots; the darkening and the chip burst stay.

            if (_renderers != null)
            {
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                float tint = stage == 1 ? 0.80f : 0.62f;
                for (int i = 0; i < _renderers.Length; i++)
                {
                    var r = _renderers[i];
                    if (r == null || r is ParticleSystemRenderer) continue;
                    var mat = r.sharedMaterial;
                    Color baseCol = Color.white;
                    if (mat != null)
                    {
                        if (mat.HasProperty(BaseColorId)) baseCol = mat.GetColor(BaseColorId);
                        else if (mat.HasProperty(ColorId)) baseCol = mat.GetColor(ColorId);
                    }
                    Color darkened = new Color(baseCol.r * tint, baseCol.g * tint * 0.96f, baseCol.b * tint * 0.93f, baseCol.a);
                    r.GetPropertyBlock(_mpb);
                    _mpb.SetColor(BaseColorId, darkened);
                    _mpb.SetColor(ColorId, darkened);
                    r.SetPropertyBlock(_mpb);
                }
            }

            Vector3 fxPos = info.point.sqrMagnitude > 0.001f ? info.point : transform.position;
            Vector3 fxNorm = info.normal.sqrMagnitude > 0.001f ? info.normal : Vector3.up;
            ImpactSystem.SpawnBulletImpact(fxPos, fxNorm, info.direction, surface, false, null, false);
        }

        private void Shatter(DamageInfo info)
        {
            _destroyed = true;
            _joltTimer = 0f;

            Bounds b = ComputeWorldBounds();
            Vector3 center = b.center;
            Material chunkMat = ResolvePrimaryMaterial();

            ImpactSystem.ClearDecalsUnder(transform, b);
            ImpactSystem.SpawnBulletImpact(center, Vector3.up, info.direction, surface, true, null, false);
            SpawnDebrisChunks(b, info.direction, chunkMat);

            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = false;
            if (explosive) TriggerExplosion(center, info);

            // Notify AI cover registry cleanly so bots vacate ruined cover.
            for (int i = CoverPoint.All.Count - 1; i >= 0; i--)
            {
                var cp = CoverPoint.All[i];
                if (cp != null && (cp.transform.position - center).sqrMagnitude < 4.5f)
                    cp.gameObject.SetActive(false);
            }

            gameObject.SetActive(false);
        }

        private Bounds ComputeWorldBounds()
        {
            var rs = GetComponentsInChildren<Renderer>(true);
            bool has = false;
            Bounds b = new Bounds(transform.position, Vector3.one * 0.6f);
            foreach (var r in rs)
            {
                if (r is ParticleSystemRenderer) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        private Material ResolvePrimaryMaterial()
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                if (r.sharedMaterial != null) return r.sharedMaterial;
            }
            return null;
        }

        private const int MaxPooledChunks = 48;

        private struct DebrisSlot
        {
            public GameObject go;
            public Renderer renderer;
            public Rigidbody rb;
            public float expireAt;
            public bool active;
        }

        private sealed class DebrisPoolRunner : MonoBehaviour
        {
            private void Update() => TickDebrisPool();
        }

        private static readonly List<DebrisSlot> DebrisPool = new List<DebrisSlot>(MaxPooledChunks);
        private static Transform _debrisRoot;
        private static Material _defaultChunkMat;
        private static int _nextChunk;

        private void SpawnDebrisChunks(Bounds b, Vector3 impulseDir, Material mat)
        {
            int count = surface == SurfaceType.Glass ? 6 : 5;
            Vector3 dir = impulseDir.sqrMagnitude > 0.001f ? impulseDir.normalized : Vector3.forward;
            Vector3 chunkBase = new Vector3(
                Mathf.Clamp(b.size.x * 0.28f, 0.10f, 0.40f),
                Mathf.Clamp(b.size.y * 0.22f, 0.08f, 0.34f),
                Mathf.Clamp(b.size.z * 0.28f, 0.10f, 0.40f));

            for (int i = 0; i < count; i++)
            {
                int slotIndex = AcquireDebrisSlot();
                var slot = DebrisPool[slotIndex];
                var chunk = slot.go;
                chunk.transform.position = b.center + new Vector3(
                    Random.Range(-b.extents.x * 0.45f, b.extents.x * 0.45f),
                    Random.Range(-b.extents.y * 0.2f, b.extents.y * 0.4f),
                    Random.Range(-b.extents.z * 0.45f, b.extents.z * 0.45f));
                chunk.transform.rotation = Random.rotation;

                Vector3 shapeMult = new Vector3(Random.Range(0.55f, 1.25f), Random.Range(0.45f, 1.15f), Random.Range(0.55f, 1.25f));
                float speedScale = 1f;
                float mass = 1.2f;
                switch (surface)
                {
                    case SurfaceType.Wood:
                        shapeMult = new Vector3(Random.Range(0.85f, 1.55f), Random.Range(0.22f, 0.45f), Random.Range(0.45f, 0.90f));
                        speedScale = 1.05f;
                        mass = 0.85f;
                        break;
                    case SurfaceType.Metal:
                        shapeMult = new Vector3(Random.Range(0.45f, 0.90f), Random.Range(0.25f, 0.55f), Random.Range(0.45f, 0.90f));
                        speedScale = 1.25f;
                        mass = 2.1f;
                        break;
                    case SurfaceType.Glass:
                        shapeMult = new Vector3(Random.Range(0.35f, 0.75f), Random.Range(0.10f, 0.20f), Random.Range(0.35f, 0.75f));
                        speedScale = 1.35f;
                        mass = 0.45f;
                        break;
                    case SurfaceType.Concrete:
                        shapeMult = new Vector3(Random.Range(0.65f, 1.15f), Random.Range(0.55f, 1.05f), Random.Range(0.65f, 1.15f));
                        speedScale = 0.82f;
                        mass = 3.5f;
                        break;
                }

                chunk.transform.localScale = new Vector3(
                    chunkBase.x * shapeMult.x,
                    chunkBase.y * shapeMult.y,
                    chunkBase.z * shapeMult.z);

                if (slot.renderer != null) slot.renderer.sharedMaterial = mat != null ? mat : _defaultChunkMat;
                chunk.SetActive(true);
                slot.rb.linearVelocity = Vector3.zero;
                slot.rb.angularVelocity = Vector3.zero;
                slot.rb.mass = mass;
                Vector3 v = (dir * Random.Range(2.2f, 5.5f) + Vector3.up * Random.Range(1.8f, 4.4f) + Random.insideUnitSphere * 2.2f) * speedScale;
                slot.rb.AddForce(v, ForceMode.Impulse);
                slot.rb.angularVelocity = Random.insideUnitSphere * (9f * speedScale);

                slot.expireAt = Time.time + 4.2f;
                slot.active = true;
                DebrisPool[slotIndex] = slot;
            }
        }

        private static int AcquireDebrisSlot()
        {
            if (_debrisRoot == null)
            {
                var rootGo = new GameObject("[LR2 Debris Pool]");
                rootGo.AddComponent<DebrisPoolRunner>();
                _debrisRoot = rootGo.transform;
                DebrisPool.Clear();
                _nextChunk = 0;
            }

            if (DebrisPool.Count < MaxPooledChunks)
            {
                var slot = CreateDebrisSlot();
                DebrisPool.Add(slot);
                int idx = DebrisPool.Count - 1;
                _nextChunk = idx;
                return idx;
            }

            _nextChunk = (_nextChunk + 1) % DebrisPool.Count;
            if (DebrisPool[_nextChunk].go == null)
                DebrisPool[_nextChunk] = CreateDebrisSlot();
            return _nextChunk;
        }

        private static DebrisSlot CreateDebrisSlot()
        {
            var chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chunk.name = "DebrisChunk";
            chunk.layer = LR2Layers.Debris;
            chunk.transform.SetParent(_debrisRoot, false);
            var renderer = chunk.GetComponent<Renderer>();
            if (_defaultChunkMat == null && renderer != null) _defaultChunkMat = renderer.sharedMaterial;
            var rb = chunk.AddComponent<Rigidbody>();
            rb.interpolation = RigidbodyInterpolation.Interpolate;   // B290: physics runs 50 times a second; drawn smooth in between
            chunk.SetActive(false);
            return new DebrisSlot { go = chunk, renderer = renderer, rb = rb, expireAt = 0f, active = false };
        }

        private static void TickDebrisPool()
        {
            float now = Time.time;
            for (int i = 0; i < DebrisPool.Count; i++)
            {
                var slot = DebrisPool[i];
                if (!slot.active) continue;
                if (slot.go == null)
                {
                    slot.active = false;
                    DebrisPool[i] = slot;
                    continue;
                }
                if (now >= slot.expireAt)
                {
                    if (slot.rb != null)
                    {
                        slot.rb.linearVelocity = Vector3.zero;
                        slot.rb.angularVelocity = Vector3.zero;
                    }
                    slot.go.SetActive(false);
                    slot.active = false;
                    DebrisPool[i] = slot;
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDebrisPool()
        {
            DebrisPool.Clear();
            _debrisRoot = null;
            _defaultChunkMat = null;
            _nextChunk = 0;
        }

        private void TriggerExplosion(Vector3 center, DamageInfo triggerInfo)
        {
            // B112: the Particle Pack fireball (sized to the blast) and a light pulse; the old effect only without the pack
            var fxLib = LR2FxLibrary.Instance;
            // B296: in live play a ball of flame that rolls up and turns into black smoke (LR2Blast); automated runs as before
            if (LR2Blast.Fuel(center, blastRadius / 3.2f))
                ExplosionFlash.Spawn(center + Vector3.up * 0.6f, new Color(1f, 0.62f, 0.32f), 90000f, blastRadius * 3f, 0.7f);
            else if (fxLib != null && fxLib.packExplosion != null)
            {
                PackFx.Spawn(fxLib.packExplosion, center, Quaternion.identity, Mathf.Clamp(blastRadius / 2.2f, 1.4f, 3.2f), 5f);
                ExplosionFlash.Spawn(center + Vector3.up * 0.6f, new Color(1f, 0.62f, 0.32f), 60000f, blastRadius * 3f, 0.45f);
            }
            else if (explosionPrefab != null) LR2Pool.Spawn(explosionPrefab, center, Quaternion.identity, 4f);
            var s = LR2CommonSounds.Instance;
            if (s != null) LR2Audio.PlayAt(s.orbExplode, center);
            if (Physics.Raycast(center + Vector3.up * 0.35f, Vector3.down, out var groundHit, 3.0f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                ImpactSystem.SpawnBulletImpact(groundHit.point, groundHit.normal, Vector3.down, SurfaceDetector.Detect(groundHit.collider), true, groundHit.transform, true);
            GameEvents.RaiseNoise(triggerInfo.attacker, center, 48f, NoiseType.Explosion);

            var cols = Physics.OverlapSphere(center, blastRadius, LR2Layers.BulletMask, QueryTriggerInteraction.Ignore);
            var damagedRoots = new HashSet<IDamageable>();
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] == null || cols[i].transform.IsChildOf(transform)) continue;
                var hb = cols[i].GetComponent<Hitbox>();
                IDamageable dmg = hb != null && hb.Owner != null ? hb.Owner : cols[i].GetComponentInParent<IDamageable>();
                if (dmg == null || !dmg.CanBeDamaged || !damagedRoots.Add(dmg)) continue;
                Vector3 targetPos = (hb != null && hb.Combatant != null) ? hb.Combatant.ChestPosition : cols[i].bounds.center;
                float dist = Vector3.Distance(center, targetPos);
                if (dist > blastRadius) continue;
                if (Physics.Linecast(center + Vector3.up * 0.25f, targetPos, out var wallHit, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                    && wallHit.collider != cols[i]
                    && wallHit.collider.transform.root != cols[i].transform.root)
                    continue;
                float falloff = Mathf.Clamp01(1f - dist / Mathf.Max(0.1f, blastRadius));
                var splash = new DamageInfo
                {
                    amount = blastDamage * (0.25f + 0.75f * falloff),
                    type = DamageType.Explosion,
                    zone = HitZone.Generic,
                    attacker = triggerInfo.attacker,
                    source = gameObject,
                    weaponName = explosive ? "EXPLOSIVE" : "DEBRIS",
                    point = targetPos,
                    normal = (center - targetPos).normalized,
                    direction = (targetPos - center).normalized,
                    distance = dist,
                    force = 90f * falloff
                };
                dmg.ApplyDamage(ref splash);
            }
        }
    }
}
