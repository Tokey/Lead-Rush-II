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
        private LR2SandWear.Bag _bag;       // B220: set at the first hit, when the prop is made of sacks
        private bool _bagAsked;
        private LR2PropParts _parts;        // B439: lazy modular parts controller
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public bool CanBeDamaged => !_destroyed;
        internal ushort PartsMask => _parts != null ? _parts.BrokenMask : (ushort)0;

        /// <summary>A plank roof (LR2ShelterRoofs): it lies on its walls, so a hit does not shake it, and its boards drop.</summary>
        private bool _roof;

        internal static DestructibleProp Roof(GameObject go, float health)
        {
            // the map builder made it a prop already
            if (!go.TryGetComponent(out DestructibleProp p)) p = go.AddComponent<DestructibleProp>();
            p.maxHealth = p._hp = health;
            p.surface = SurfaceType.Wood;
            p._roof = true;
            return p;
        }

        /// <summary>A replay that goes back puts a new part in the place of the broken one.</summary>
        internal void CopyKind(DestructibleProp old) => _roof = old._roof;

        /// <summary>Nothing holds it any more.</summary>
        internal void ComeDown(Combatant by)
        {
            if (!_destroyed) Shatter(new DamageInfo { type = DamageType.Bullet, attacker = by, direction = Vector3.down, normal = Vector3.up, point = transform.position });
        }

        /// <summary>12-23: detail was hung on it (LR2Detail); it gets darker with the prop.</summary>
        internal void RefreshRenderers()
        {
            _renderers = GetComponentsInChildren<Renderer>(true);
            _parts?.OnRenderersRefreshed();
        }

        private void Awake()
        {
            _hp = Mathf.Max(1f, maxHealth);
            _restPos = transform.localPosition;
            _restRot = transform.localRotation;
            _renderers = GetComponentsInChildren<Renderer>(true);
            LR2BreakSounds.Warm(surface);   // B220: the break sound is made before the first prop of its kind breaks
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
            // B329: on a client of a network match hits only wear it; the server says when it breaks (NetBreak)
            if (NetWorld.Holds(this)) applied = Mathf.Min(applied, Mathf.Max(0f, _hp - 1f));
            _hp -= applied;

            _joltDir = info.direction.sqrMagnitude > 0.001f ? info.direction.normalized : -info.normal;
            _joltTimer = _roof ? 0f : 0.09f;

            if (LR2PropParts.Enabled && !NetWorld.Holds(this))
            {
                if (_parts == null) _parts = LR2PropParts.For(this);
                if (_parts != null)
                {
                    _parts.OnHit(ref info, ref _hp, out bool forceCollapse, out bool delayShatter);
                    if (delayShatter)
                    {
                        _hp = Mathf.Max(_hp, 1f);
                        return applied;
                    }
                    if (forceCollapse) _hp = 0f;
                    if (_hp <= 0f)
                    {
                        bool skipDebris = false, skipExplosion = false;
                        _parts.HandleFinalBreak(info, out skipDebris, out skipExplosion);
                        Shatter(info, skipDebris, skipExplosion);
                    }
                    else if (info.type != DamageType.Explosion && _parts.Kind != LR2PropParts.PropKind.SandbagGoods)
                    {
                        WearBag(info);
                    }
                    return applied;
                }
            }

            if (_hp <= 0f) Shatter(info);
            else
            {
                UpdateDamageStage(info);
                if (info.type != DamageType.Explosion) WearBag(info);
            }
            return applied;
        }

        // B220: a sack lets its filling run out of the hole and sags a little (look only)
        private void WearBag(DamageInfo info)
        {
            if (IsBag) LR2SandWear.Hit(_bag, transform, info.point, info.normal, 1f - _hp / Mathf.Max(1f, maxHealth));
        }

        private bool IsBag
        {
            get
            {
                if (!_bagAsked)
                {
                    _bagAsked = true;
                    _bag = LR2SandWear.Find(transform);
                }
                return _bag != null;
            }
        }

        /// <summary>B220: what a hit on this collider looks like. Sacks on a pallet are Wood for the bullet (its way through is unchanged),
        /// but no splinters come out of cloth: they give a little dust.</summary>
        public static SurfaceType LookOf(Collider c, SurfaceType surface)
        {
            if (surface != SurfaceType.Wood || !LR2SandWear.Enabled || c == null) return surface;
            var prop = c.GetComponentInParent<DestructibleProp>();
            return prop != null && prop.IsBag ? SurfaceType.Fabric : surface;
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
                float tint = IsBag ? (stage == 1 ? 0.95f : 0.90f) : stage == 1 ? 0.80f : 0.62f;     // cloth shows holes, it does not char
                for (int i = 0; i < _renderers.Length; i++)
                {
                    var r = _renderers[i];
                    if (r == null || r is ParticleSystemRenderer) continue;
                    if (r.name.StartsWith("LR2D_", System.StringComparison.Ordinal)) { DarkenEach(r, tint); continue; }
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
            ImpactSystem.SpawnBulletImpact(fxPos, fxNorm, info.direction, IsBag ? SurfaceType.Fabric : surface, false, null, false);
        }

        /// <summary>Detail has several materials in one renderer (boards, frame, steel); each keeps its own colour.</summary>
        private void DarkenEach(Renderer r, float tint)
        {
            var mats = r.sharedMaterials;
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] == null || !mats[m].HasProperty(BaseColorId)) continue;
                Color c = mats[m].GetColor(BaseColorId);
                r.GetPropertyBlock(_mpb, m);
                _mpb.SetColor(BaseColorId, new Color(c.r * tint, c.g * tint * 0.96f, c.b * tint * 0.93f, c.a));
                r.SetPropertyBlock(_mpb, m);
            }
        }

        private void Shatter(DamageInfo info, bool skipDebris = false, bool skipExplosion = false)
        {
            _destroyed = true;
            _joltTimer = 0f;
            _parts?.OnShattered();
            LR2SandWear.Broke(transform);

            Bounds b = ComputeWorldBounds();
            Vector3 center = b.center;
            Material chunkMat = ResolvePrimaryMaterial();

            // for the match log: the cover is gone from here on, and a replay cannot tell which round did it
            if (GameEvents.WorldLogWanted) NetWorld.Row(BreakRow(center, info.type == DamageType.Explosion, info.attacker));
            if (NetWorld.Decides) NetWorld.Broken(this, info);

            ImpactSystem.ClearDecalsUnder(transform, b);
            ImpactSystem.SpawnBulletImpact(center, Vector3.up, info.direction, IsBag ? SurfaceType.Fabric : surface, true, null, false);
            if (!skipDebris) SpawnDebrisChunks(b, info.direction, chunkMat);
            LR2BreakSounds.Play(surface, center, b.size, explosive);   // B220: the pane breaking, a crate splitting, a drum's hull landing
            if (!explosive) LR2LingerSmoke.Wreck(center, b.size, surface);
            LR2RainImpacts.Invalidate(b);   // B306: the ground under it gets rain splashes again

            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = false;
            if (explosive && !skipExplosion) TriggerExplosion(center, info);

            LeaveCover(center);
            gameObject.SetActive(false);
        }

        /// <summary>B439: called by <see cref="LR2PropParts"/> when a fuel barrel's burn timer expires.</summary>
        internal void ShatterFromParts(DamageInfo info, bool skipDebris = false, bool skipExplosion = false)
        {
            if (!_destroyed) Shatter(info, skipDebris, skipExplosion);
        }

        /// <summary>B439: triggers an explosive gas bottle's blast at its final jet destination.</summary>
        internal void TriggerDelayedBlastAt(Vector3 at, DamageInfo info)
        {
            if (explosive) TriggerExplosion(at, info);
        }

        /// <summary>Notify AI cover registry cleanly so bots vacate ruined cover.</summary>
        private static void LeaveCover(Vector3 center)
        {
            for (int i = CoverPoint.All.Count - 1; i >= 0; i--)
            {
                var cp = CoverPoint.All[i];
                if (cp != null && (cp.transform.position - center).sqrMagnitude < 4.5f)
                    cp.gameObject.SetActive(false);
            }
        }

        private WorldLogEvent BreakRow(Vector3 center, bool blast, Combatant by) => new WorldLogEvent
        {
            type = "PROP_BREAK", actor = by, position = center, item = WallBreach.PathOf(transform, true), extra = blast ? "by=blast" : "by=bullet"
        };

        /// <summary>B329: the server of a network match says that it broke.</summary>
        internal void NetBreak(bool blast, Vector3 dir, Combatant by)
        {
            if (_destroyed) return;
            var info = new DamageInfo { type = blast ? DamageType.Explosion : DamageType.Bullet, attacker = by, direction = dir, normal = -dir, point = transform.position };
            bool skipDebris = false, skipExplosion = false;
            if (LR2PropParts.Enabled && _parts == null) _parts = LR2PropParts.For(this);
            if (_parts != null) _parts.HandleFinalBreak(info, out skipDebris, out skipExplosion);
            Shatter(info, skipDebris, skipExplosion);
        }

        /// <summary>B439: the server of a network match says modular parts broke on this prop.</summary>
        internal void NetPartBreak(ushort fresh, bool blast, Vector3 dir, uint seed, Combatant by)
        {
            if (_destroyed || !LR2PropParts.Enabled) return;
            if (_parts == null) _parts = LR2PropParts.For(this);
            if (_parts == null) return;
            _parts.ApplyNetParts(fresh, blast, dir, seed, quiet: false);
            if (GameEvents.WorldLogWanted)
            {
                NetWorld.Row(new WorldLogEvent
                {
                    type = "PROP_PART", actor = by, position = transform.position, item = WallBreach.PathOf(transform, true),
                    extra = string.Format(System.Globalization.CultureInfo.InvariantCulture, "mask={0:x};seed={1:x};by={2}", fresh, seed, blast ? "blast" : "bullet")
                });
            }
        }

        /// <summary>B439: modular parts broke before this PC joined; applied silently.</summary>
        internal WorldLogEvent NetPartsGone(ushort fresh)
        {
            if (LR2PropParts.Enabled && _parts == null) _parts = LR2PropParts.For(this);
            _parts?.ApplyNetParts(fresh, false, Vector3.down, 0u, quiet: true);
            return new WorldLogEvent
            {
                type = "PROP_PART", position = transform.position, item = WallBreach.PathOf(transform, true),
                extra = string.Format(System.Globalization.CultureInfo.InvariantCulture, "mask={0:x};seed=0;by=bullet", fresh)
            };
        }

        /// <summary>B439: replay seek sets exact modular part mask silently.</summary>
        internal void ReplaySetParts(ushort mask)
        {
            if (!LR2PropParts.Enabled) return;
            if (mask == 0) { _parts?.RestoreWhole(); return; }
            if (_parts == null) _parts = LR2PropParts.For(this);
            _parts?.ReplaySet(mask);
        }

        /// <summary>B439: replay live playback breaks a modular part with its recorded seed.</summary>
        internal void ReplayPartBreak(ushort fresh, bool blast, Vector3 dir, uint seed)
        {
            if (_destroyed || !LR2PropParts.Enabled) return;
            if (_parts == null) _parts = LR2PropParts.For(this);
            _parts?.ApplyNetParts(fresh, blast, dir, seed, quiet: false);
        }

        /// <summary>B439: restores the prop's original renderers/colliders before replay destroys the old component.</summary>
        internal void RestoreWholeForReplay() => _parts?.RestoreWhole();

        /// <summary>It broke before this PC came into the match: it is gone, without pieces, sound or blast. Its row for the match log.</summary>
        internal WorldLogEvent NetGone(bool blast)
        {
            Bounds b = ComputeWorldBounds();
            var row = BreakRow(b.center, blast, null);
            _destroyed = true;
            _joltTimer = 0f;
            LR2SandWear.Broke(transform);
            LR2RainImpacts.Invalidate(b);
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = false;
            LeaveCover(b.center);
            gameObject.SetActive(false);
            return row;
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

        private const int MaxPooledChunksOld = 48, MaxPooledChunksV2 = 96;
        private static int MaxPooledChunks => LR2BreakHull.Enabled ? MaxPooledChunksV2 : MaxPooledChunksOld;

        private struct DebrisSlot
        {
            public GameObject go;
            public Renderer renderer;
            public Rigidbody rb;
            public float expireAt;
            public bool active;
            public Vector3 scale;
            public bool shrink;
        }

        private sealed class DebrisPoolRunner : MonoBehaviour
        {
            private void Update() => TickDebrisPool();
        }

        private static readonly List<DebrisSlot> DebrisPool = new List<DebrisSlot>(MaxPooledChunksV2);
        private static Transform _debrisRoot;
        private static Material _defaultChunkMat;
        private static int _nextChunk;

        private void SpawnDebrisChunks(Bounds b, Vector3 impulseDir, Material mat)
        {
            if (LR2BreakHull.Enabled && SpawnPieces(b, impulseDir, mat)) return;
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
                // a slot of the pool may still hold the torn sheet of a piece of metal
                if (_cubeMesh != null && chunk.TryGetComponent<MeshFilter>(out var drawn)) drawn.sharedMesh = _cubeMesh;
                chunk.SetActive(true);
                slot.rb.linearVelocity = Vector3.zero;
                slot.rb.angularVelocity = Vector3.zero;
                slot.rb.mass = mass;
                Vector3 v = (dir * Random.Range(2.2f, 5.5f) + Vector3.up * Random.Range(1.8f, 4.4f) + Random.insideUnitSphere * 2.2f) * speedScale;
                slot.rb.AddForce(v, ForceMode.Impulse);
                slot.rb.angularVelocity = Random.insideUnitSphere * (9f * speedScale);

                slot.expireAt = Time.time + 4.2f;
                slot.active = true;
                slot.shrink = false;
                DebrisPool[slotIndex] = slot;
            }
        }

        /// <summary>
        /// B220: pieces that fit the material. Wood splits into planks and splinters, glass into thin shards that fly out of the
        /// pane along the shot, a drum tears into pieces of sheet and leaves its crushed hull (<see cref="LR2BreakHull"/>),
        /// plastic into light pieces. Sizes in metres, not scaled from the prop, so a big crate gives longer planks but not
        /// fat ones. They shrink away over their last half second. False for anything else (the old chunks).
        /// </summary>
        private bool SpawnPieces(Bounds b, Vector3 impulseDir, Material mat)
        {
            Vector3 dir = impulseDir.sqrMagnitude > 0.001f ? impulseDir.normalized : Vector3.forward;
            float span = Mathf.Max(b.size.x, b.size.z);
            switch (surface)
            {
                case SurfaceType.Wood when _roof:
                    Boards(mat);
                    return true;
                case SurfaceType.Wood:
                    for (int i = 0; i < 6; i++)
                        Piece(b, 0.45f, mat, new Vector3(Mathf.Clamp(span * Random.Range(0.45f, 0.85f), 0.25f, 1.0f), Random.Range(0.018f, 0.03f), Random.Range(0.07f, 0.14f)),
                              dir * Random.Range(1.5f, 4f) + Vector3.up * Random.Range(2f, 4.5f) + Random.insideUnitSphere * 1.8f, 6f, 0.6f, 9f);
                    for (int i = 0; i < 9; i++)
                        Piece(b, 0.4f, mat, new Vector3(Random.Range(0.08f, 0.25f), Random.Range(0.008f, 0.015f), Random.Range(0.015f, 0.035f)),
                              dir * Random.Range(2.5f, 6f) + Vector3.up * Random.Range(2f, 5f) + Random.insideUnitSphere * 3f, 20f, 0.03f, 6f);
                    return true;
                case SurfaceType.Glass:
                    for (int i = 0; i < 16; i++)
                        Piece(b, 0.5f, mat, new Vector3(Random.Range(0.04f, 0.16f), 0.006f, Random.Range(0.04f, 0.14f)),
                              dir * Random.Range(1f, 3.5f) + Vector3.up * Random.Range(0.5f, 2.5f) + Random.insideUnitSphere * 1.5f, 15f, 0.02f, 6f);
                    return true;
                case SurfaceType.Metal:
                {
                    // a drum or cylinder leaves its crushed hull; a locker, vent or rack only comes apart in pieces of sheet
                    // a drum or a gas cylinder of normal size; a 9 m tank that is called a barrel is not one
                    bool drum = (explosive || IsDrum(name)) && Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) < 1.6f;
                    int sheets = drum ? 5 : 7;
                    float up = drum ? 5f : 2f, upMax = drum ? 9f : 4.5f;
                    for (int i = 0; i < sheets; i++)
                        Piece(b, 0.35f, mat, new Vector3(Random.Range(0.18f, 0.4f), 0.01f, Random.Range(0.12f, 0.3f)),
                              dir * (drum ? 0f : Random.Range(1.5f, 3.5f)) + Vector3.up * Random.Range(up, upMax) + Random.insideUnitSphere * (drum ? 5f : 2.5f), 14f, 0.4f, 10f, TornSheet);
                    if (drum) LR2BreakHull.Leave(gameObject, explosive, dir);
                    return true;
                }
                case SurfaceType.Plastic:
                    for (int i = 0; i < 7; i++)
                        Piece(b, 0.4f, mat, new Vector3(Random.Range(0.06f, 0.2f), Random.Range(0.02f, 0.06f), Random.Range(0.05f, 0.16f)),
                              dir * Random.Range(2f, 4.5f) + Vector3.up * Random.Range(1.5f, 4f) + Random.insideUnitSphere * 2f, 12f, 0.15f, 6f);
                    return true;
            }
            return false;
        }

        /// <summary>The boards of a roof: they lie side by side where they were, drop, and stay for a while.</summary>
        private void Boards(Material mat)
        {
            Vector3 s = transform.lossyScale;
            bool longX = s.x >= s.z;
            float across = longX ? s.z : s.x, along = longX ? s.x : s.z;
            int n = Mathf.Clamp(Mathf.RoundToInt(across / 0.19f), 8, 20);
            var flat = new Bounds(transform.position, Vector3.zero);
            for (int i = 0; i < n; i++)
            {
                // most boards break once, somewhere in their middle half
                float cut = Random.value < 0.7f ? Random.Range(0.3f, 0.7f) : 1f, o = ((i + 0.5f) / n - 0.5f) * across, from = -0.5f;
                foreach (float part in cut < 1f ? new[] { cut, 1f - cut } : new[] { 1f })
                {
                    float len = part * along, mid = (from + part * 0.5f) * along;
                    from += part;
                    flat.center = transform.position + transform.rotation * (longX ? new Vector3(mid, 0f, o) : new Vector3(o, 0f, mid));
                    Vector3 size = new Vector3(len * 0.98f, Random.Range(0.022f, 0.034f), across / n * 0.94f);
                    Piece(flat, 0f, mat, size, Vector3.down * Random.Range(0.2f, 1.4f) + Random.insideUnitSphere * 0.7f, 1.6f, 3f, 16f);
                    var last = DebrisPool[_nextChunk].go.transform;
                    last.rotation = transform.rotation * (longX ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f)) * Quaternion.Euler(Random.Range(-4f, 4f), Random.Range(-3f, 3f), Random.Range(-4f, 4f));
                }
            }
        }

        private static bool IsDrum(string propName)
        {
            string n = propName.ToLowerInvariant();
            return n.Contains("barrel") || n.Contains("drum") || n.Contains("gascyl") || n.Contains("fuel");
        }

        private static void Piece(Bounds b, float spread, Material mat, Vector3 size, Vector3 velocity, float spin, float mass, float life, Mesh shape = null)
        {
            int slotIndex = AcquireDebrisSlot();
            var slot = DebrisPool[slotIndex];
            var chunk = slot.go;
            chunk.transform.position = b.center + Vector3.Scale(b.extents, new Vector3(Random.Range(-spread, spread), Random.Range(-spread, spread), Random.Range(-spread, spread)));
            chunk.transform.rotation = Random.rotation;
            chunk.transform.localScale = size;
            if (slot.renderer != null) slot.renderer.sharedMaterial = mat != null ? mat : _defaultChunkMat;
            // only what is drawn: the collider stays the box it was
            if (chunk.TryGetComponent<MeshFilter>(out var drawn))
            {
                if (_cubeMesh == null) _cubeMesh = drawn.sharedMesh;
                drawn.sharedMesh = shape != null ? shape : _cubeMesh;
            }
            chunk.SetActive(true);
            slot.rb.mass = mass;
            slot.rb.linearVelocity = velocity;
            slot.rb.angularVelocity = Random.insideUnitSphere * spin;
            slot.expireAt = Time.time + life * Random.Range(0.85f, 1.15f);
            slot.active = true;
            slot.scale = size;
            slot.shrink = true;
            DebrisPool[slotIndex] = slot;
        }

        private static Mesh _cubeMesh, _tornSheet;

        /// <summary>A bent, torn piece of sheet metal in the box of a cube. The pieces are scaled to about 1 cm thick, so its bend stands
        /// in the thickness: some cm once scaled.</summary>
        private static Mesh TornSheet
        {
            get
            {
                if (_tornSheet != null) return _tornSheet;
                const int w = 6, h = 4;
                var v = new Vector3[w * h * 2];
                var t = new int[(w - 1) * (h - 1) * 12];
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = x / (w - 1f) - 0.5f, q = y / (h - 1f) - 0.5f;
                    bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                    float torn = edge ? 0.55f + 0.45f * ((x * 7 + y * 11) % 5 / 4f) : 1f;
                    var p = new Vector3(u * torn * (1f + 0.25f * q), 5f - 20f * u * u + 3f * q * u + ((x * 3 + y * 5) % 4) * 0.5f, q * torn * (1f - 0.3f * u));
                    v[y * w + x] = p; v[w * h + y * w + x] = p;
                }
                int n = 0;
                for (int side = 0; side < 2; side++)
                for (int y = 0; y < h - 1; y++)
                for (int x = 0; x < w - 1; x++)
                {
                    int a = side * w * h + y * w + x, b = a + w;
                    if (side == 0) { t[n++] = a; t[n++] = b; t[n++] = a + 1; t[n++] = a + 1; t[n++] = b; t[n++] = b + 1; }
                    else { t[n++] = a; t[n++] = a + 1; t[n++] = b; t[n++] = a + 1; t[n++] = b + 1; t[n++] = b; }
                }
                _tornSheet = new Mesh { name = "LR2 torn sheet", hideFlags = HideFlags.DontSave, vertices = v, triangles = t };
                _tornSheet.RecalculateNormals();
                _tornSheet.RecalculateTangents();
                return _tornSheet;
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
                if (slot.shrink && now < slot.expireAt && now > slot.expireAt - 0.5f)
                    slot.go.transform.localScale = slot.scale * Mathf.Max(0.05f, (slot.expireAt - now) / 0.5f);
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
            GameEvents.RaiseNoise(triggerInfo.attacker, center, 48f, NoiseType.Explosion, IsDrum(name) ? "drum" : "prop");
            // a drum or a fuel tank is felt in the view. Not LR2BodyMotion.Blast: that moves the eye, and shots start at the eye
            LR2.Characters.CameraShake.BlastRumble(center, 8f + blastRadius * 4f);
            if (LR2Audio.BlastAudioFixEnabled && LR2Audio.HasActiveListener)
            {
                float listenerDist = Vector3.Distance(center, LR2Audio.ListenerPosition);
                if (listenerDist <= LR2GunAudio.ExplosionMuffleRadius)
                {
                    LR2Audio.Duck(0.85f);
                    LR2GunAudio.OnExplosionNearListener(center, listenerDist);
                }
                else if (listenerDist < 24f)
                {
                    LR2Audio.Duck(Mathf.Lerp(0.65f, 0.20f, (listenerDist - LR2GunAudio.ExplosionMuffleRadius) / (24f - LR2GunAudio.ExplosionMuffleRadius)));
                }
            }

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
            // B329: a burning drum opens the building wall beside it; last, so that nobody behind the wall is hit through the new hole
            WallBreach.OnBlast(center, 0.8f, triggerInfo.attacker);
        }
    }
}
