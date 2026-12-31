using System;
using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// B439: Modular breakage controller for small destructible props (<see cref="DestructibleProp"/>).
    /// Lazily splits a prop on its first hit (or network/replay event) into real mesh-cut parts by prop kind:
    /// crates lose boards/lids and fold when corners fail, barriers chip to rebar stubs and stay cover,
    /// steel barrels dent/leak and roll (never shatter), fuel barrels burn before detonating, pallets lose slats,
    /// sandbag/sack stacks burst singly and sag, glass cracks and drops shards, gas bottles rocket away on a jet,
    /// plastic props crack off corners, and desks/lockers tilt on broken legs or swing doors off hinges.
    /// Deterministic per-event seeds keep host, clients, and replays identical. Off with <c>-lr2NoPropParts</c>.
    /// </summary>
    public sealed class LR2PropParts : MonoBehaviour
    {
        public enum PropKind : byte
        {
            None = 0,
            WoodCrate,
            ConcreteBarrier,
            SteelBarrel,
            FuelBarrel,
            WoodPallet,
            SandbagGoods,
            GlassPane,
            GasBottle,
            PlasticProp,
            Furniture
        }

        // Bitmask layout (16 bits synced over network & match log)
        public const ushort MaskParts = 0x0FFF;      // bits 0..11: broken/detached part indices
        public const ushort BitArticulate = 1 << 12; // door swung open / table tilted
        public const ushort BitHoled = 1 << 13;      // barrel dented & leaking
        public const ushort BitBurning = 1 << 14;    // fuel barrel burning before blast
        public const ushort BitLaunched = 1 << 15;   // gas bottle jet launched / steel barrel tipped & rolling

        private const int MaxDebris = 48;
        private const float DebrisLife = 22f;
        private const float DebrisShrink = 1.2f;
        private const float DebrisSettleAt = 5f;
        private const float FuelBurnDuration = 1.5f;

        private static bool? s_enabled;
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoPropParts")
            && (NetWorld.On || !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2PropParts"));

        private static bool VisualsOn => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        // ------------------------------------------------------------------------------------------------ global debris runner

        private struct DebrisEntry
        {
            public GameObject go;
            public Rigidbody rb;
            public Vector3 baseScale;
            public float bornAt;
            public float expireAt;
            public bool settled;
            public bool ownedMesh;
            public Mesh mesh;
        }

        private sealed class DebrisRunner : MonoBehaviour
        {
            private void Update() => TickDebris();
            private void OnDestroy()
            {
                if (s_runner == this) { s_runner = null; s_debrisRoot = null; }
            }
        }

        private static readonly List<DebrisEntry> s_debris = new List<DebrisEntry>(MaxDebris);
        private static Transform s_debrisRoot;
        private static DebrisRunner s_runner;
        private static PhysicsMaterial s_debrisPhysMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_enabled = null;
            s_debris.Clear();
            s_debrisRoot = null;
            s_runner = null;
            s_debrisPhysMat = null;
            LR2PropMeshCut.ResetStatics();
            LR2PropFx.ResetStatics();
        }

        /// <summary>Removes all loose modular prop debris and active leak streams (used on replay seek).</summary>
        public static void ClearLoose()
        {
            for (int i = s_debris.Count - 1; i >= 0; i--)
                DestroyDebris(s_debris[i]);
            s_debris.Clear();
            LR2PropFx.ClearAll();
        }

        private static void EnsureDebrisRoot()
        {
            if (s_debrisRoot != null) return;
            var go = new GameObject("[LR2 Prop Debris]");
            s_runner = go.AddComponent<DebrisRunner>();
            s_debrisRoot = go.transform;
        }

        private static void DestroyDebris(in DebrisEntry e)
        {
            if (e.go != null) Destroy(e.go);
            if (e.ownedMesh && e.mesh != null) Destroy(e.mesh);
        }

        private static void TickDebris()
        {
            float now = Time.time;
            for (int i = s_debris.Count - 1; i >= 0; i--)
            {
                var e = s_debris[i];
                if (e.go == null)
                {
                    if (e.ownedMesh && e.mesh != null) Destroy(e.mesh);
                    s_debris.RemoveAt(i);
                    continue;
                }
                if (now >= e.expireAt)
                {
                    DestroyDebris(e);
                    s_debris.RemoveAt(i);
                    continue;
                }
                if (!e.settled && e.rb != null && !e.rb.isKinematic && now - e.bornAt > DebrisSettleAt
                    && (e.rb.IsSleeping() || now - e.bornAt > DebrisSettleAt + 3f))
                {
                    e.rb.isKinematic = true;
                    e.settled = true;
                    s_debris[i] = e;
                }
                float left = e.expireAt - now;
                if (left < DebrisShrink)
                    e.go.transform.localScale = e.baseScale * Mathf.Max(0.03f, left / DebrisShrink);
            }
        }

        // ------------------------------------------------------------------------------------------------ classification

        public static PropKind Classify(DestructibleProp prop)
        {
            if (prop == null) return PropKind.None;
            string n = prop.name;
            // Already handled by LR2ModularDumpster.
            if (n.StartsWith("SM_Trashcan", StringComparison.OrdinalIgnoreCase)) return PropKind.None;
            // Lockers break as before: the cut left two loose slabs and no cabinet between them (seen 12-30).
            if (n.StartsWith("Locker", StringComparison.OrdinalIgnoreCase)) return PropKind.None;
            if (prop.surface == SurfaceType.Glass || n.StartsWith("Glass", StringComparison.OrdinalIgnoreCase) || n.StartsWith("TestGlassPanel", StringComparison.OrdinalIgnoreCase))
                return PropKind.GlassPane;
            if (n.StartsWith("SM_Crate_01", StringComparison.OrdinalIgnoreCase) || n.StartsWith("SM_Crate_02", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Crate_B339", StringComparison.OrdinalIgnoreCase))
                return PropKind.WoodCrate;
            if (n.StartsWith("SM_Jersey", StringComparison.OrdinalIgnoreCase) || n.StartsWith("ConcreteBlock_Edge", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("ConcreteBlock_P", StringComparison.OrdinalIgnoreCase) || n.StartsWith("SM_ConcreteColumn", StringComparison.OrdinalIgnoreCase))
                return PropKind.ConcreteBarrier;
            if (n.StartsWith("SM_Woodpallet", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Barricade_ShelterRoof", StringComparison.OrdinalIgnoreCase))
                return PropKind.WoodPallet;
            if (n.StartsWith("GoodsPallet", StringComparison.OrdinalIgnoreCase) || string.Equals(n, "Goods", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("Goods_", StringComparison.OrdinalIgnoreCase) || n.IndexOf("sandbag", StringComparison.OrdinalIgnoreCase) >= 0)
                return PropKind.SandbagGoods;
            if (n.StartsWith("SM_Gascylender", StringComparison.OrdinalIgnoreCase) || n.StartsWith("SM_fireextinguisher", StringComparison.OrdinalIgnoreCase))
                return PropKind.GasBottle;
            if (n.StartsWith("SM_Barrel_01", StringComparison.OrdinalIgnoreCase) || (prop.explosive && prop.surface == SurfaceType.Metal && IsDrumName(n)))
                return PropKind.FuelBarrel;
            if (n.StartsWith("SM_Barrel_02", StringComparison.OrdinalIgnoreCase) || n.StartsWith("SM_Barrel_04", StringComparison.OrdinalIgnoreCase)
                || (!prop.explosive && prop.surface == SurfaceType.Metal && IsDrumName(n)))
                return PropKind.SteelBarrel;
            if (n.StartsWith("SM_Conebarrier", StringComparison.OrdinalIgnoreCase) || n.StartsWith("SM_Plasticbarrel", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("SM_Tire", StringComparison.OrdinalIgnoreCase))
                return PropKind.PlasticProp;
            if (n.StartsWith("Desk", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Workbench", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("Lockers", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Barricade_ShelterPost", StringComparison.OrdinalIgnoreCase))
                return PropKind.Furniture;
            return PropKind.None;
        }

        private static bool IsDrumName(string n)
        {
            return n.IndexOf("barrel", StringComparison.OrdinalIgnoreCase) >= 0
                   || n.IndexOf("drum", StringComparison.OrdinalIgnoreCase) >= 0
                   || n.IndexOf("fuel", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Gets or attaches an <see cref="LR2PropParts"/> controller for supported props; returns null otherwise.</summary>
        public static LR2PropParts For(DestructibleProp prop)
        {
            if (!Enabled || prop == null) return null;
            if (prop.TryGetComponent(out LR2PropParts existing))
            {
                existing._prop = prop; // rebind after replay rewind replaces DestructibleProp
                return existing;
            }
            PropKind kind = Classify(prop);
            if (kind == PropKind.None) return null;
            // Guard against huge 9 m tanks named "barrel".
            if (kind == PropKind.SteelBarrel || kind == PropKind.FuelBarrel)
            {
                Bounds lb = LR2PropMeshCut.ComputeLocalBounds(prop.transform, out _, out _, out _);
                Vector3 ws = Vector3.Scale(lb.size, prop.transform.lossyScale);
                float maxDim = Mathf.Max(Mathf.Abs(ws.x), Mathf.Max(Mathf.Abs(ws.y), Mathf.Abs(ws.z)));
                if (maxDim > 1.8f) return null;
            }
            var pp = prop.gameObject.AddComponent<LR2PropParts>();
            pp.Setup(prop, kind);
            return pp;
        }

        // ------------------------------------------------------------------------------------------------ instance state

        private sealed class PartState
        {
            public LR2PropMeshCut.PartSpec spec;
            public LR2PropMeshCut.CutPart cut;
            public GameObject go;
            public BoxCollider col;
            public MeshRenderer mr;
            public Transform hinge; // used for locker doors
            public float hp;
            public float maxHp;
            public bool broken;
            public bool doorSwung;
            public bool ownedMesh;
            public Vector3 restLocalPos;
            public Quaternion restLocalRot;
        }

        private DestructibleProp _prop;
        private PropKind _kind;
        private int _subVariant; // e.g. 0=default, 1=column/tire/locker/shelterPost/shelterRoof
        private bool _isShelterPost;
        private bool _isLocker;
        private bool _isTable;
        private bool _isColumn;
        private bool _split;
        private uint _propSeed;
        private uint _eventSeq;
        private ushort _brokenMask;
        private Bounds _localBounds;
        private PartState[] _parts;
        private Transform _tiltPivot;
        private float _tiltAngle;
        private float _tiltTarget;
        private Vector3 _tiltAxis = Vector3.right;
        private float _burnTimer;
        private GameObject _burnGo;
        private AudioSource _hissSrc;
        private int _dangerId;
        private DamageInfo _lastHitInfo;
        private bool _burning;
        private bool _launched;
        private bool _holed;
        private bool _glassCracked;
        private int _rebarCount;
        private float _sackSag;
        private LR2SandWear.Bag _bag;
        private bool _bagAsked;

        private readonly List<Renderer> _origRenderers = new List<Renderer>(8);
        private readonly List<Collider> _origColliders = new List<Collider>(4);
        private readonly List<LODGroup> _origLods = new List<LODGroup>(2);
        private readonly List<GameObject> _fxChildren = new List<GameObject>(4);

        public ushort BrokenMask => _brokenMask;
        public PropKind Kind => _kind;

        private void Setup(DestructibleProp prop, PropKind kind)
        {
            _prop = prop;
            _kind = kind;
            string n = prop.name;
            _isShelterPost = n.StartsWith("Barricade_ShelterPost", StringComparison.OrdinalIgnoreCase);
            _isLocker = n.StartsWith("Lockers", StringComparison.OrdinalIgnoreCase);
            _isTable = n.StartsWith("Desk", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Workbench", StringComparison.OrdinalIgnoreCase);
            _isColumn = n.StartsWith("SM_ConcreteColumn", StringComparison.OrdinalIgnoreCase);

            if (_isColumn) _subVariant = 1;
            else if (n.StartsWith("SM_Tire", StringComparison.OrdinalIgnoreCase)) _subVariant = 1;
            else if (n.StartsWith("SM_Plasticbarrel", StringComparison.OrdinalIgnoreCase)) _subVariant = 2;
            else if (_isLocker) _subVariant = 1;
            else if (_isShelterPost) _subVariant = 2;
            else if (n.StartsWith("Barricade_ShelterRoof", StringComparison.OrdinalIgnoreCase)) _subVariant = 1;
            else _subVariant = 0;

            _propSeed = (uint)WallBreach.StableHash(WallBreach.PathOf(prop.transform, true));
            if (_propSeed == 0u) _propSeed = 0x51A7C0DEu;
        }

        private void OnDestroy()
        {
            StopWarning();
            LR2PropFx.StopBurn(ref _burnGo);
            LR2PropFx.StopForProp(transform);
            DestroyPartMeshes();
        }

        private void StopWarning()
        {
            if (_dangerId > 0) { LR2BlastDanger.Remove(_dangerId); _dangerId = 0; }
            if (_hissSrc != null) { Destroy(_hissSrc.gameObject); _hissSrc = null; }
        }

        private void DestroyPartMeshes()
        {
            if (_parts == null) return;
            for (int i = 0; i < _parts.Length; i++)
            {
                var p = _parts[i];
                if (p != null && p.ownedMesh && p.cut != null && p.cut.mesh != null)
                {
                    Destroy(p.cut.mesh);
                    p.cut.mesh = null;
                }
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_burning && _burnTimer > 0f)
            {
                _burnTimer -= dt;
                if (_hissSrc != null && _burnTimer < 0.8f)
                    _hissSrc.pitch = Mathf.Lerp(1.42f, 1.0f, Mathf.Clamp01(_burnTimer / 0.8f));
                if (_burnTimer <= 0f)
                {
                    _burning = false;
                    StopWarning();
                    LR2PropFx.StopBurn(ref _burnGo);
                    if (_prop != null && _prop.CanBeDamaged && !NetWorld.Holds(_prop) && !TelemetryMatchReplayer.IsPlaying)
                        _prop.ShatterFromParts(_lastHitInfo, skipDebris: false, skipExplosion: false);
                }
            }

            if (_isTable && _tiltPivot != null && Mathf.Abs(_tiltAngle - _tiltTarget) > 0.05f)
            {
                _tiltAngle = Mathf.MoveTowards(_tiltAngle, _tiltTarget, 55f * dt);
                _tiltPivot.localRotation = Quaternion.AngleAxis(_tiltAngle, _tiltAxis);
            }
        }

        /// <summary>Called when <c>LR2Detail</c> adds LR2D_* renderers after this prop was already split.</summary>
        public void OnRenderersRefreshed()
        {
            if (!_split) return;
            var all = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var r = all[i];
                if (r == null || r is ParticleSystemRenderer) continue;
                if (r.name.StartsWith("LR2Part_", StringComparison.Ordinal) || r.name.StartsWith("LR2PropFx_", StringComparison.Ordinal)) continue;
                if (r.transform.parent != null && r.transform.parent.name.StartsWith("LR2Part_", StringComparison.Ordinal)) continue;
                if (r.enabled)
                {
                    if (!_origRenderers.Contains(r)) _origRenderers.Add(r);
                    r.enabled = false;
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ lazy split

        private void EnsureSplit()
        {
            if (_split || _prop == null) return;
            _split = true;

            _localBounds = LR2PropMeshCut.ComputeLocalBounds(transform, out _, out _, out _);

            // Snapshot originally enabled renderers, LODGroups, and colliders for clean replay rewind.
            _origRenderers.Clear();
            _origColliders.Clear();
            _origLods.Clear();
            var rs = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                if (r == null || r is ParticleSystemRenderer) continue;
                if (r.enabled) _origRenderers.Add(r);
            }
            var lods = GetComponentsInChildren<LODGroup>(true);
            for (int i = 0; i < lods.Length; i++)
            {
                if (lods[i] != null && lods[i].enabled) _origLods.Add(lods[i]);
            }
            var cs = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cs.Length; i++)
            {
                var c = cs[i];
                if (c == null || !c.enabled) continue;
                if (c.gameObject.layer == LR2Layers.PlayerClip) continue;
                _origColliders.Add(c);
            }

            bool isBarrel = _kind == PropKind.SteelBarrel || _kind == PropKind.FuelBarrel;
            if (isBarrel)
            {
                var wholeSpec = new LR2PropMeshCut.PartSpec[] { new LR2PropMeshCut.PartSpec("Body", Vector3.zero, Vector3.one, 1f, 22f, true, 0) };
                LR2PropMeshCut.CutPart cut = VisualsOn ? LR2PropMeshCut.CloneWhole(transform, _localBounds, true) : MakeEmptyCut(_localBounds.center, _localBounds.size);
                _parts = BuildPartObjects(wholeSpec, new LR2PropMeshCut.CutPart[] { cut }, addColliders: false);
                HideOriginals(keepColliders: true);
                return;
            }

            LR2PropMeshCut.PartSpec[] specs;
            LR2PropMeshCut.CutPart[] cuts;
            if (_kind == PropKind.GlassPane)
            {
                if (VisualsOn)
                {
                    cuts = LR2PropMeshCut.CutGlassShards(transform, _localBounds, _propSeed, out specs);
                }
                else
                {
                    specs = BuildGlassSpecs(_localBounds);
                    cuts = MakeEmptyCuts(_localBounds, specs);
                }
            }
            else
            {
                specs = BuildSpecs(_kind, _localBounds, _subVariant);
                bool allowCache = _kind == PropKind.WoodCrate || _kind == PropKind.ConcreteBarrier || _kind == PropKind.WoodPallet
                                  || _kind == PropKind.PlasticProp || _kind == PropKind.Furniture;
                bool concreteCap = _kind == PropKind.ConcreteBarrier;
                bool cylFallback = _kind == PropKind.GasBottle || (_kind == PropKind.PlasticProp && _subVariant == 2);
                cuts = VisualsOn
                    ? LR2PropMeshCut.CutProp(transform, _localBounds, specs, (int)_kind, _subVariant, allowCache, concreteCap, cylFallback, _propSeed)
                    : MakeEmptyCuts(_localBounds, specs);
            }

            bool keepRootCol = _isShelterPost || _kind == PropKind.GasBottle;
            _parts = BuildPartObjects(specs, cuts, addColliders: !keepRootCol);
            HideOriginals(keepColliders: keepRootCol);
        }

        private void HideOriginals(bool keepColliders)
        {
            for (int i = 0; i < _origLods.Count; i++)
                if (_origLods[i] != null) _origLods[i].enabled = false;
            for (int i = 0; i < _origRenderers.Count; i++)
                if (_origRenderers[i] != null) _origRenderers[i].enabled = false;
            if (!keepColliders)
            {
                for (int i = 0; i < _origColliders.Count; i++)
                    if (_origColliders[i] != null) _origColliders[i].enabled = false;
            }
        }

        private PartState[] BuildPartObjects(LR2PropMeshCut.PartSpec[] specs, LR2PropMeshCut.CutPart[] cuts, bool addColliders)
        {
            int n = specs.Length;
            var states = new PartState[n];
            Transform parent = transform;
            if (_isTable)
            {
                var pivotGo = new GameObject("LR2Part_TiltPivot") { layer = gameObject.layer };
                pivotGo.transform.SetParent(transform, false);
                pivotGo.transform.localPosition = new Vector3(_localBounds.center.x, _localBounds.min.y, _localBounds.center.z);
                _tiltPivot = pivotGo.transform;
                parent = _tiltPivot;
                _fxChildren.Add(pivotGo);
            }

            float baseHp = Mathf.Max(1f, _prop.maxHealth);
            for (int i = 0; i < n; i++)
            {
                var spec = specs[i];
                var cut = cuts[i];
                var go = new GameObject("LR2Part_" + i + "_" + spec.name) { layer = gameObject.layer };
                Transform attachTo = parent;
                Transform hinge = null;

                // Locker doors hang from their outer vertical edge so they can swing open.
                if (spec.role == 2 || spec.role == 3)
                {
                    var hingeGo = new GameObject("LR2Part_Hinge_" + i) { layer = gameObject.layer };
                    hingeGo.transform.SetParent(parent, false);
                    float edgeX = spec.role == 2 ? cut.localCenter.x - cut.localSize.x * 0.5f : cut.localCenter.x + cut.localSize.x * 0.5f;
                    hingeGo.transform.localPosition = new Vector3(edgeX, cut.localCenter.y, cut.localCenter.z);
                    attachTo = hingeGo.transform;
                    hinge = hingeGo.transform;
                    _fxChildren.Add(hingeGo);
                }

                go.transform.SetParent(attachTo, false);
                if (hinge != null)
                {
                    go.transform.position = transform.TransformPoint(cut.localCenter);
                }
                else if (_tiltPivot != null)
                {
                    go.transform.localPosition = cut.localCenter - _tiltPivot.localPosition;
                }
                else
                {
                    go.transform.localPosition = cut.localCenter;
                }

                MeshRenderer mr = null;
                if (VisualsOn && cut.mesh != null)
                {
                    go.AddComponent<MeshFilter>().sharedMesh = cut.mesh;
                    mr = go.AddComponent<MeshRenderer>();
                    if (cut.materials != null && cut.materials.Length > 0) mr.sharedMaterials = cut.materials;
                    mr.shadowCastingMode = ShadowCastingMode.On;
                    mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                }

                BoxCollider bc = null;
                if (addColliders)
                {
                    bc = go.AddComponent<BoxCollider>();
                    bc.center = Vector3.zero;
                    bc.size = new Vector3(
                        Mathf.Max(0.02f, cut.localSize.x),
                        Mathf.Max(0.02f, cut.localSize.y),
                        Mathf.Max(0.02f, cut.localSize.z));
                }

                float partHp = Mathf.Max(8f, baseHp * spec.hpShare);
                states[i] = new PartState
                {
                    spec = spec,
                    cut = cut,
                    go = go,
                    col = bc,
                    mr = mr,
                    hinge = hinge,
                    hp = partHp,
                    maxHp = partHp,
                    ownedMesh = cut.ownedMesh,
                    restLocalPos = go.transform.localPosition,
                    restLocalRot = go.transform.localRotation
                };
            }
            return states;
        }

        // ------------------------------------------------------------------------------------------------ damage routing

        public void OnHit(ref DamageInfo info, ref float currentHp, out bool forceCollapse, out bool delayShatter)
        {
            forceCollapse = false;
            delayShatter = false;
            if (_prop == null) return;
            EnsureSplit();
            _lastHitInfo = info;

            bool blast = info.type == DamageType.Explosion;
            Vector3 localPt = info.point.sqrMagnitude > 1e-4f
                ? transform.InverseTransformPoint(info.point)
                : _localBounds.center;
            Vector3 localDir = info.direction.sqrMagnitude > 1e-4f
                ? transform.InverseTransformDirection(info.direction).normalized
                : Vector3.forward;
            uint seed = NextEventSeed();
            ushort fresh = 0;

            if (_kind == PropKind.SteelBarrel || _kind == PropKind.FuelBarrel)
            {
                HandleBarrelHit(ref info, localPt, localDir, currentHp, blast, seed, ref fresh, out delayShatter);
            }
            else if (_kind == PropKind.GasBottle)
            {
                HandleGasBottleHit(ref info, localPt, currentHp, blast, seed, ref fresh, out forceCollapse);
            }
            else if (blast)
            {
                float incoming = info.amount * 2.4f;
                for (int i = 0; i < _parts.Length; i++)
                {
                    var p = _parts[i];
                    if (p.broken) continue;
                    float dist = Vector3.Distance(localPt, p.cut.localCenter);
                    float falloff = Mathf.Clamp01(1f - dist / Mathf.Max(0.4f, _localBounds.size.magnitude * 1.15f));
                    p.hp -= incoming * (0.45f + 0.55f * falloff);
                    if (p.hp <= 0f)
                    {
                        fresh |= (ushort)(1 << i);
                        DetachPart(i, true, info.direction, seed, quiet: false);
                    }
                }
                if (CheckCollapse()) forceCollapse = true;
            }
            else
            {
                int hitIdx = NearestIntactPart(localPt);
                if (hitIdx >= 0)
                {
                    var p = _parts[hitIdx];
                    if (_kind == PropKind.GlassPane && !p.broken && !_glassCracked)
                    {
                        _glassCracked = true;
                        if (VisualsOn)
                        {
                            Vector3 ln = info.normal.sqrMagnitude > 1e-4f ? transform.InverseTransformDirection(info.normal) : Vector3.forward;
                            LR2PropFx.SpawnGlassCrack(transform, localPt, ln, Mathf.Clamp(Mathf.Min(_localBounds.size.x, _localBounds.size.y) * 0.55f, 0.25f, 0.85f), seed);
                        }
                    }

                    // Locker doors swing open on first hit, detach on second.
                    if (_isLocker && (p.spec.role == 2 || p.spec.role == 3) && !p.doorSwung)
                    {
                        p.doorSwung = true;
                        SwingDoor(p, true, seed);
                        fresh |= BitArticulate;
                    }
                    else
                    {
                        p.hp -= info.amount;
                        if (p.hp <= 0f)
                        {
                            fresh |= (ushort)(1 << hitIdx);
                            DetachPart(hitIdx, false, info.direction, seed, quiet: false);

                            // Glass drops upper shard directly above the knocked-out pane too.
                            if (_kind == PropKind.GlassPane && hitIdx < 3)
                            {
                                int above = hitIdx + 3;
                                if (above < _parts.Length && !_parts[above].broken)
                                {
                                    fresh |= (ushort)(1 << above);
                                    DetachPart(above, false, info.direction, seed, quiet: false);
                                }
                            }
                            if (_kind == PropKind.ConcreteBarrier && p.spec.role != 5)
                            {
                                SpawnRebarForChunk(p, localPt, seed);
                            }
                            if (_kind == PropKind.SandbagGoods)
                            {
                                TriggerSackBurst(info);
                                SagUpperSacks();
                            }
                            if (_isTable && p.spec.role == 4)
                            {
                                fresh |= BitArticulate;
                                UpdateTableTilt();
                            }
                        }
                        else if (_kind == PropKind.SandbagGoods)
                        {
                            TriggerSackBurst(info);
                        }
                    }
                }
                if (CheckCollapse()) forceCollapse = true;
            }

            if (fresh != 0)
            {
                _brokenMask |= fresh;
                if (!TelemetryMatchReplayer.IsPlaying)
                {
                    if (GameEvents.WorldLogWanted)
                        NetWorld.Row(PartRow(fresh, seed, blast, info.attacker, info.point.sqrMagnitude > 1e-4f ? info.point : transform.position));
                    if (NetWorld.Decides)
                        NetWorld.PropPartBroken(_prop, fresh, info, seed);
                }
            }
        }

        private void HandleBarrelHit(ref DamageInfo info, Vector3 localPt, Vector3 localDir, float currentHp, bool blast, uint seed,
            ref ushort fresh, out bool delayShatter)
        {
            delayShatter = false;
            var body = _parts[0];

            // Dent the barrel mesh at the impact spot.
            if (VisualsOn && body.cut.mesh != null)
            {
                Vector3 meshPt = localPt - body.cut.localCenter;
                float radius = Mathf.Clamp(Mathf.Max(_localBounds.size.x, _localBounds.size.z) * 0.45f, 0.14f, 0.30f);
                LR2PropMeshCut.DentMesh(body.cut.mesh, meshPt, localDir, radius, blast ? 0.06f : 0.032f);
            }

            if (!_holed)
            {
                _holed = true;
                fresh |= BitHoled;
                if (!blast && !KillcamDirector.IsPlaying && VisualsOn)
                    LR2PropFx.SpawnBarrelLeak(transform, info.point.sqrMagnitude > 1e-4f ? info.point : transform.position,
                        info.normal.sqrMagnitude > 1e-4f ? info.normal : -info.direction);
            }

            if (_kind == PropKind.FuelBarrel)
            {
                bool instant = blast || info.amount >= 90f;
                if (!instant)
                {
                    if (!_burning)
                    {
                        _burning = true;
                        bool b440 = LR2GreatBlastGate.Enabled;
                        _burnTimer = b440 ? Mathf.Lerp(1.0f, 3.0f, LR2PropFx.Hash01(seed, 71u)) : FuelBurnDuration;
                        fresh |= BitBurning;
                        if (VisualsOn && _burnGo == null)
                            _burnGo = LR2PropFx.AttachBurn(transform, transform.TransformPoint(_localBounds.center));
                        if (b440)
                        {
                            LR2PropFx.SpawnFuelPuddle(transform,
                                info.point.sqrMagnitude > 1e-4f ? info.point : transform.position,
                                info.normal.sqrMagnitude > 1e-4f ? info.normal : -info.direction,
                                _burnTimer + 4.5f, seed);
                            if (VisualsOn && !KillcamDirector.IsPlaying && _hissSrc == null && LR2GreatBlastAudio.BarrelHiss != null)
                                _hissSrc = LR2GreatBlastAudio.AttachLoop(transform, LR2GreatBlastAudio.BarrelHiss, 0.72f, 3f, 32f, 92);
                            _dangerId = LR2BlastDanger.Register(transform.position, 7.5f, Time.time + _burnTimer + 0.5f);
                        }
                    }
                    else
                    {
                        _burnTimer = Mathf.Max(0.05f, _burnTimer - (LR2GreatBlastGate.Enabled ? 0.55f : 0.45f));
                        if (_dangerId > 0) LR2BlastDanger.UpdatePos(_dangerId, transform.position, Time.time + _burnTimer + 0.5f);
                    }
                    if (currentHp <= 0f && _burnTimer > 0.08f)
                        delayShatter = true;
                }
            }
        }

        private void HandleGasBottleHit(ref DamageInfo info, Vector3 localPt, float currentHp, bool blast, uint seed,
            ref ushort fresh, out bool forceCollapse)
        {
            forceCollapse = false;
            if (blast)
            {
                forceCollapse = true;
                return;
            }
            float y01 = Mathf.InverseLerp(_localBounds.min.y, _localBounds.max.y, localPt.y);
            if (!_launched && (y01 >= 0.72f || currentHp <= _prop.maxHealth * 0.55f))
            {
                _launched = true;
                fresh |= BitLaunched;
                forceCollapse = true;
            }
            else if (LR2GreatBlastGate.Enabled && !_launched && currentHp <= _prop.maxHealth * 0.88f)
            {
                if (VisualsOn && !KillcamDirector.IsPlaying && _hissSrc == null && LR2GreatBlastAudio.GasHiss != null)
                    _hissSrc = LR2GreatBlastAudio.AttachLoop(transform, LR2GreatBlastAudio.GasHiss, 0.65f, 2.5f, 28f, 94);
                if (_dangerId == 0)
                    _dangerId = LR2BlastDanger.Register(transform.position, 6.5f, Time.time + 5.0f);
            }
        }

        /// <summary>
        /// Custom final break handling called right before <c>DestructibleProp.Shatter</c>.
        /// Returns true if modular parts replaced generic chunk debris or delayed the explosion.
        /// </summary>
        public bool HandleFinalBreak(in DamageInfo info, out bool skipDebris, out bool skipExplosion)
        {
            skipDebris = false;
            skipExplosion = false;
            if (_prop == null) return false;
            EnsureSplit();
            uint seed = NextEventSeed();
            bool blast = info.type == DamageType.Explosion;

            if (_kind == PropKind.SteelBarrel)
            {
                // Steel barrel NEVER shatters into chunks: tips over and rolls as a whole dented body.
                _brokenMask |= BitLaunched;
                LaunchRollingBarrel(info.direction, blast, seed);
                skipDebris = true;
                skipExplosion = true;
                return true;
            }

            if (_kind == PropKind.FuelBarrel)
            {
                LR2PropFx.StopBurn(ref _burnGo);
                _burning = false;
                // Let DestructibleProp trigger the explosion + LR2BreakHull crushed drum.
                skipDebris = false;
                skipExplosion = false;
                return true;
            }

            if (_kind == PropKind.GasBottle && !blast)
            {
                _brokenMask |= BitLaunched;
                bool authoritative = !NetWorld.Shows && !TelemetryMatchReplayer.IsPlaying;
                DamageInfo delayedInfo = info;
                LaunchGasBottleJet(info.direction, seed, authoritative, _prop.explosive, pos =>
                {
                    if (_prop != null) _prop.TriggerDelayedBlastAt(pos, delayedInfo);
                });
                skipDebris = true;
                skipExplosion = true;
                return true;
            }

            // Detach all remaining parts outward on final collapse.
            for (int i = 0; i < _parts.Length; i++)
            {
                if (!_parts[i].broken)
                    DetachPart(i, blast, info.direction, seed, quiet: false);
            }
            skipDebris = true;
            return true;
        }

        public void OnShattered()
        {
            StopWarning();
            LR2PropFx.StopBurn(ref _burnGo);
            LR2PropFx.StopForProp(transform);
            _burning = false;
        }

        // ------------------------------------------------------------------------------------------------ part detachment & fx

        private void DetachPart(int idx, bool blast, Vector3 shotDir, uint seed, bool quiet)
        {
            if (_parts == null || idx < 0 || idx >= _parts.Length) return;
            var p = _parts[idx];
            if (p.broken) return;
            p.broken = true;
            _brokenMask |= (ushort)(1 << idx);
            if (p.col != null) p.col.enabled = false;
            if (p.go == null) return;

            if (quiet || !VisualsOn)
            {
                p.go.SetActive(false);
                return;
            }

            Vector3 worldPos = p.go.transform.position;
            Quaternion worldRot = p.go.transform.rotation;
            Vector3 worldScale = p.go.transform.lossyScale;

            p.go.SetActive(false);
            SpawnLoosePart(p, worldPos, worldRot, worldScale, shotDir, blast, seed ^ (uint)(idx * 7919));

            if (!KillcamDirector.IsPlaying)
            {
                Vector3 fxNorm = shotDir.sqrMagnitude > 1e-4f ? -shotDir.normalized : Vector3.up;
                ImpactSystem.SpawnBulletImpact(worldPos, fxNorm, shotDir, _prop.surface, false, null, false);
                if (_kind == PropKind.GlassPane)
                    LR2BreakSounds.Play(SurfaceType.Glass, worldPos, p.cut.localSize, blast);
                else if (_kind == PropKind.WoodCrate || _kind == PropKind.WoodPallet)
                    LR2BreakSounds.ChunkOff(worldPos, SurfaceType.Wood);
                else if (_kind == PropKind.ConcreteBarrier)
                    LR2BreakSounds.ChunkOff(worldPos, SurfaceType.Concrete);
            }
        }

        private void SpawnLoosePart(PartState p, Vector3 worldPos, Quaternion worldRot, Vector3 worldScale,
            Vector3 shotDir, bool blast, uint seed)
        {
            if (!VisualsOn || p.cut == null || p.cut.mesh == null) return;
            EnsureDebrisRoot();
            EvictIfFull();

            var go = new GameObject("LR2PropDebris_" + p.spec.name) { layer = LR2Layers.Debris };
            go.transform.SetParent(s_debrisRoot, true);
            go.transform.SetPositionAndRotation(worldPos, worldRot);
            go.transform.localScale = worldScale;

            go.AddComponent<MeshFilter>().sharedMesh = p.cut.mesh;
            var mr = go.AddComponent<MeshRenderer>();
            if (p.cut.materials != null && p.cut.materials.Length > 0) mr.sharedMaterials = p.cut.materials;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;

            var bc = go.AddComponent<BoxCollider>();
            bc.center = Vector3.zero;
            bc.size = new Vector3(
                Mathf.Max(0.03f, p.cut.localSize.x * 0.9f),
                Mathf.Max(0.03f, p.cut.localSize.y * 0.9f),
                Mathf.Max(0.03f, p.cut.localSize.z * 0.9f));
            bc.excludeLayers = 1 << LR2Layers.Debris;
            bc.sharedMaterial = DebrisPhysicsMat();

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.25f, p.spec.mass);
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.maxDepenetrationVelocity = 1.2f;

            Vector3 dir = shotDir.sqrMagnitude > 1e-4f ? shotDir.normalized : Vector3.forward;
            Vector3 spread = new Vector3(
                LR2PropFx.Hash01(seed, 1u) - 0.5f,
                LR2PropFx.Hash01(seed, 2u) * 0.8f,
                LR2PropFx.Hash01(seed, 3u) - 0.5f);
            float speed = blast ? Mathf.Lerp(5f, 9f, LR2PropFx.Hash01(seed, 4u)) : Mathf.Lerp(1.6f, 3.8f, LR2PropFx.Hash01(seed, 4u));
            if (_kind == PropKind.GlassPane) speed *= 0.85f;
            rb.linearVelocity = dir * speed + Vector3.up * (blast ? 2.8f : 1.0f) + spread * (blast ? 3.0f : 1.6f);
            rb.angularVelocity = spread * (blast ? 11f : 6.5f);

            var aud = go.AddComponent<LR2PropDebrisAudio>();
            aud.Init(_prop.surface, seed);

            s_debris.Add(new DebrisEntry
            {
                go = go,
                rb = rb,
                baseScale = worldScale,
                bornAt = Time.time,
                expireAt = Time.time + DebrisLife,
                ownedMesh = false, // owned by PartState or template cache
                mesh = p.cut.mesh
            });
        }

        private void LaunchRollingBarrel(Vector3 shotDir, bool blast, uint seed)
        {
            if (!VisualsOn || _parts == null || _parts.Length == 0) return;
            EnsureDebrisRoot();
            EvictIfFull();

            var body = _parts[0];
            Vector3 worldPos = body.go != null ? body.go.transform.position : transform.TransformPoint(_localBounds.center);
            Quaternion worldRot = body.go != null ? body.go.transform.rotation : transform.rotation;
            Vector3 worldScale = body.go != null ? body.go.transform.lossyScale : transform.lossyScale;

            // Transfer mesh ownership to debris so prop cleanup does not destroy the rolling barrel.
            Mesh mesh = body.cut.mesh;
            bool owned = body.ownedMesh;
            body.ownedMesh = false;
            body.cut.mesh = null;

            var go = new GameObject("LR2PropDebris_SteelBarrel") { layer = LR2Layers.Debris };
            go.transform.SetParent(s_debrisRoot, true);
            go.transform.SetPositionAndRotation(worldPos, worldRot);
            go.transform.localScale = worldScale;

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            if (body.cut.materials != null && body.cut.materials.Length > 0) mr.sharedMaterials = body.cut.materials;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;

            var cap = go.AddComponent<CapsuleCollider>();
            float rad = Mathf.Max(0.18f, Mathf.Min(body.cut.localSize.x, body.cut.localSize.z) * 0.48f);
            cap.radius = rad;
            cap.height = Mathf.Max(rad * 2.1f, body.cut.localSize.y * 0.96f);
            cap.excludeLayers = 1 << LR2Layers.Debris;
            cap.sharedMaterial = DebrisPhysicsMat();

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 24f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.maxDepenetrationVelocity = 1.0f;

            Vector3 flat = new Vector3(shotDir.x, 0f, shotDir.z);
            flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : transform.forward;
            rb.linearVelocity = flat * (blast ? 5.2f : 2.1f) + Vector3.up * (blast ? 2.4f : 0.85f);
            rb.angularVelocity = Vector3.Cross(Vector3.up, flat) * (blast ? 7f : 4.2f);

            var aud = go.AddComponent<LR2PropDebrisAudio>();
            aud.Init(SurfaceType.Metal, seed);

            s_debris.Add(new DebrisEntry
            {
                go = go,
                rb = rb,
                baseScale = worldScale,
                bornAt = Time.time,
                expireAt = Time.time + DebrisLife + 8f,
                ownedMesh = owned,
                mesh = mesh
            });
        }

        private void LaunchGasBottleJet(Vector3 shotDir, uint seed, bool authority, bool explosive, Action<Vector3> onDetonate)
        {
            if (!VisualsOn)
            {
                if (explosive && authority && onDetonate != null) onDetonate(transform.position);
                return;
            }
            EnsureDebrisRoot();
            EvictIfFull();

            var cut = LR2PropMeshCut.CloneWhole(transform, _localBounds, true);
            Vector3 worldPos = transform.TransformPoint(cut.localCenter);
            Vector3 flat = new Vector3(shotDir.x, 0f, shotDir.z);
            flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : transform.forward;
            // Tilt the bottle slightly sideways so jet thrust (-transform.up) sends it skidding/rocketing instead of into the floor.
            Quaternion tiltRot = Quaternion.FromToRotation(Vector3.up, (Vector3.up * 0.45f - flat * 0.88f).normalized);

            var go = new GameObject("LR2PropDebris_GasBottle") { layer = LR2Layers.Debris };
            go.transform.SetParent(s_debrisRoot, true);
            go.transform.SetPositionAndRotation(worldPos + Vector3.up * 0.08f, tiltRot);
            go.transform.localScale = transform.lossyScale;

            go.AddComponent<MeshFilter>().sharedMesh = cut.mesh;
            var mr = go.AddComponent<MeshRenderer>();
            if (cut.materials != null && cut.materials.Length > 0) mr.sharedMaterials = cut.materials;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;

            var cap = go.AddComponent<CapsuleCollider>();
            float rad = Mathf.Max(0.10f, Mathf.Min(cut.localSize.x, cut.localSize.z) * 0.46f);
            cap.radius = rad;
            cap.height = Mathf.Max(rad * 2.1f, cut.localSize.y * 0.96f);
            cap.excludeLayers = 1 << LR2Layers.Debris;
            cap.sharedMaterial = DebrisPhysicsMat();

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 8f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.maxDepenetrationVelocity = 1.2f;
            rb.linearVelocity = flat * 4.5f + Vector3.up * 3.0f;

            float jetDur = _prop.name.StartsWith("SM_fireextinguisher", StringComparison.OrdinalIgnoreCase) ? 1.20f : 0.90f;
            var jet = go.AddComponent<LR2PropJet>();
            jet.Init(rb, jetDur, seed, explosive, authority, onDetonate);

            var aud = go.AddComponent<LR2PropDebrisAudio>();
            aud.Init(SurfaceType.Metal, seed);

            s_debris.Add(new DebrisEntry
            {
                go = go,
                rb = rb,
                baseScale = transform.lossyScale,
                bornAt = Time.time,
                expireAt = Time.time + DebrisLife,
                ownedMesh = cut.ownedMesh,
                mesh = cut.mesh
            });
        }

        private void SwingDoor(PartState p, bool open, uint seed)
        {
            if (p.hinge == null) return;
            float sign = p.spec.role == 2 ? -1f : 1f;
            float angle = open ? sign * Mathf.Lerp(75f, 105f, LR2PropFx.Hash01(seed, 31u)) : 0f;
            p.hinge.localRotation = Quaternion.Euler(0f, angle, 0f);
        }

        private void UpdateTableTilt()
        {
            if (!_isTable || _tiltPivot == null) return;
            int brokenLegs = 0;
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < _parts.Length; i++)
            {
                if (_parts[i].spec.role == 4 && _parts[i].broken)
                {
                    brokenLegs++;
                    Vector3 d = _parts[i].cut.localCenter - _localBounds.center;
                    d.y = 0f;
                    sum += d;
                }
            }
            if (brokenLegs == 0) { _tiltTarget = 0f; return; }
            sum.y = 0f;
            if (sum.sqrMagnitude < 1e-4f) sum = Vector3.forward;
            _tiltAxis = Vector3.Cross(Vector3.up, sum.normalized);
            _tiltTarget = brokenLegs >= 2 ? 30f : 16f;
        }

        private void SpawnRebarForChunk(PartState p, Vector3 localPt, uint seed)
        {
            if (!VisualsOn || _rebarCount >= 6) return;
            Vector3 outDir = (p.cut.localCenter - _localBounds.center);
            if (outDir.sqrMagnitude < 1e-4f) outDir = Vector3.up;
            LR2PropFx.SpawnRebarStubs(transform, Vector3.Lerp(_localBounds.center, p.cut.localCenter, 0.72f), outDir, seed);
            _rebarCount += 2;
        }

        private void TriggerSackBurst(in DamageInfo info)
        {
            if (!_bagAsked)
            {
                _bagAsked = true;
                _bag = LR2SandWear.Find(transform);
            }
            if (_bag != null)
                LR2SandWear.Hit(_bag, transform, info.point, info.normal, 0.7f);
            if (!KillcamDirector.IsPlaying)
                ImpactSystem.SpawnBulletImpact(info.point, info.normal, info.direction, SurfaceType.Fabric, false, null, false);
        }

        private void SagUpperSacks()
        {
            _sackSag = Mathf.Min(0.18f, _sackSag + 0.06f);
            if (_parts == null) return;
            for (int i = 0; i < _parts.Length; i++)
            {
                var p = _parts[i];
                if (p.broken || p.go == null || p.spec.role != 9) continue;
                p.go.transform.localPosition = p.restLocalPos + Vector3.down * _sackSag;
            }
        }

        private bool CheckCollapse()
        {
            if (_parts == null) return false;
            int brokenCount = 0;
            int brokenStruct = 0;
            int totalStruct = 0;
            for (int i = 0; i < _parts.Length; i++)
            {
                if (_parts[i].broken) brokenCount++;
                if (_parts[i].spec.structural)
                {
                    totalStruct++;
                    if (_parts[i].broken) brokenStruct++;
                }
            }
            switch (_kind)
            {
                case PropKind.WoodCrate:
                    return brokenStruct >= 3 || brokenCount >= _parts.Length - 1;
                case PropKind.WoodPallet:
                    return brokenCount >= 4 || (totalStruct > 0 && brokenStruct >= totalStruct);
                case PropKind.SandbagGoods:
                    return brokenStruct >= 2 || brokenCount >= _parts.Length - 1;
                case PropKind.Furniture:
                    if (_isTable) return brokenStruct >= 3 || (_parts.Length > 0 && _parts[0].broken);
                    return brokenCount >= _parts.Length;
                case PropKind.GlassPane:
                    return brokenCount >= _parts.Length;
                default:
                    return false;
            }
        }

        private int NearestIntactPart(Vector3 localPt)
        {
            if (_parts == null) return -1;
            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < _parts.Length; i++)
            {
                var p = _parts[i];
                if (p.broken) continue;
                float d = (p.cut.localCenter - localPt).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------------------------------------------ network & replay

        public void ApplyNetParts(ushort freshMask, bool blast, Vector3 dir, uint seed, bool quiet)
        {
            if (_prop == null || freshMask == 0) return;
            EnsureSplit();
            _brokenMask |= freshMask;

            if ((freshMask & BitHoled) != 0 && !_holed)
            {
                _holed = true;
                if (!quiet && VisualsOn && _parts != null && _parts.Length > 0 && _parts[0].cut.mesh != null)
                {
                    Vector3 ldir = dir.sqrMagnitude > 1e-4f ? transform.InverseTransformDirection(dir).normalized : Vector3.forward;
                    LR2PropMeshCut.DentMesh(_parts[0].cut.mesh, -ldir * 0.2f, ldir, 0.22f, blast ? 0.06f : 0.032f);
                    if (!blast && !KillcamDirector.IsPlaying)
                        LR2PropFx.SpawnBarrelLeak(transform, transform.TransformPoint(_localBounds.center) - dir * 0.25f, -dir);
                }
            }
            if ((freshMask & BitBurning) != 0 && !_burning)
            {
                _burning = true;
                bool b440 = LR2GreatBlastGate.Enabled;
                _burnTimer = b440 ? Mathf.Lerp(1.0f, 3.0f, LR2PropFx.Hash01(seed, 71u)) : FuelBurnDuration;
                if (!quiet && VisualsOn && _burnGo == null)
                    _burnGo = LR2PropFx.AttachBurn(transform, transform.TransformPoint(_localBounds.center));
                if (!quiet && b440)
                {
                    LR2PropFx.SpawnFuelPuddle(transform, transform.TransformPoint(_localBounds.center), -dir, _burnTimer + 4.5f, seed);
                    if (VisualsOn && !KillcamDirector.IsPlaying && _hissSrc == null && LR2GreatBlastAudio.BarrelHiss != null)
                        _hissSrc = LR2GreatBlastAudio.AttachLoop(transform, LR2GreatBlastAudio.BarrelHiss, 0.72f, 3f, 32f, 92);
                    _dangerId = LR2BlastDanger.Register(transform.position, 7.5f, Time.time + _burnTimer + 0.5f);
                }
            }
            if ((freshMask & BitArticulate) != 0)
            {
                if (_isLocker && _parts != null)
                {
                    for (int i = 0; i < _parts.Length; i++)
                        if ((_parts[i].spec.role == 2 || _parts[i].spec.role == 3) && !_parts[i].doorSwung)
                        {
                            _parts[i].doorSwung = true;
                            SwingDoor(_parts[i], true, seed);
                        }
                }
                if (_isTable) UpdateTableTilt();
            }
            if (_parts != null)
            {
                for (int i = 0; i < _parts.Length && i < 12; i++)
                {
                    if ((freshMask & (1 << i)) == 0) continue;
                    DetachPart(i, blast, dir, seed, quiet);
                    if (!quiet && _kind == PropKind.ConcreteBarrier && _parts[i].spec.role != 5)
                        SpawnRebarForChunk(_parts[i], _parts[i].cut.localCenter, seed);
                    if (_kind == PropKind.SandbagGoods) SagUpperSacks();
                }
            }
            if (_isTable) UpdateTableTilt();
        }

        public void ReplaySet(ushort mask)
        {
            if (mask == 0) { RestoreWhole(); return; }
            EnsureSplit();
            _brokenMask = mask;
            _holed = (mask & BitHoled) != 0;
            _burning = (mask & BitBurning) != 0;
            _launched = (mask & BitLaunched) != 0;
            if (_parts != null)
            {
                for (int i = 0; i < _parts.Length && i < 12; i++)
                {
                    bool gone = (mask & (1 << i)) != 0;
                    _parts[i].broken = gone;
                    if (_parts[i].go != null) _parts[i].go.SetActive(!gone);
                    if (_parts[i].col != null) _parts[i].col.enabled = !gone;
                }
                if (_isLocker && (mask & BitArticulate) != 0)
                {
                    for (int i = 0; i < _parts.Length; i++)
                        if ((_parts[i].spec.role == 2 || _parts[i].spec.role == 3) && !_parts[i].broken)
                        {
                            _parts[i].doorSwung = true;
                            SwingDoor(_parts[i], true, _propSeed);
                        }
                }
            }
            if (_isTable) UpdateTableTilt();
            if (_tiltPivot != null) { _tiltAngle = _tiltTarget; _tiltPivot.localRotation = Quaternion.AngleAxis(_tiltAngle, _tiltAxis); }
        }

        public void RestoreWhole()
        {
            StopWarning();
            LR2PropFx.StopBurn(ref _burnGo);
            LR2PropFx.StopForProp(transform);
            _burning = false;
            _burnTimer = 0f;
            _holed = false;
            _launched = false;
            _glassCracked = false;
            _brokenMask = 0;
            _eventSeq = 0;
            _rebarCount = 0;
            _sackSag = 0f;
            _tiltAngle = 0f;
            _tiltTarget = 0f;

            if (_parts != null)
            {
                DestroyPartMeshes();
                for (int i = 0; i < _parts.Length; i++)
                    if (_parts[i] != null && _parts[i].go != null) Destroy(_parts[i].go);
                _parts = null;
            }
            for (int i = 0; i < _fxChildren.Count; i++)
                if (_fxChildren[i] != null) Destroy(_fxChildren[i]);
            _fxChildren.Clear();
            _tiltPivot = null;

            // Remove any leftover FX overlay children (rebar/crack).
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var ch = transform.GetChild(i);
                if (ch.name.StartsWith("LR2PropFx_", StringComparison.Ordinal)) Destroy(ch.gameObject);
            }

            if (_split)
            {
                for (int i = 0; i < _origLods.Count; i++) if (_origLods[i] != null) _origLods[i].enabled = true;
                for (int i = 0; i < _origRenderers.Count; i++) if (_origRenderers[i] != null) _origRenderers[i].enabled = true;
                for (int i = 0; i < _origColliders.Count; i++) if (_origColliders[i] != null) _origColliders[i].enabled = true;
                _split = false;
            }
        }

        // ------------------------------------------------------------------------------------------------ part layouts

        private static LR2PropMeshCut.PartSpec[] BuildGlassSpecs(Bounds b)
        {
            bool thinX = b.size.x <= b.size.z;
            var specs = new LR2PropMeshCut.PartSpec[6];
            for (int row = 0; row < 2; row++)
            {
                for (int col = 0; col < 3; col++)
                {
                    int idx = row * 3 + col;
                    Vector3 min01 = thinX ? new Vector3(0f, row * 0.5f, col / 3f) : new Vector3(col / 3f, row * 0.5f, 0f);
                    Vector3 max01 = thinX ? new Vector3(1f, (row + 1) * 0.5f, (col + 1) / 3f) : new Vector3((col + 1) / 3f, (row + 1) * 0.5f, 1f);
                    specs[idx] = new LR2PropMeshCut.PartSpec("Shard_" + row + "_" + col, min01, max01, 0.16f, 0.35f, false, 10);
                }
            }
            return specs;
        }

        private static LR2PropMeshCut.PartSpec[] BuildSpecs(PropKind kind, Bounds b, int sub)
        {
            bool longX = b.size.x >= b.size.z;
            Vector3 Map(float u0, float u1, float v0, float v1, float w0, float w1) =>
                longX ? new Vector3(u0, v0, w0) : new Vector3(w0, v0, u0);
            Vector3 MapMax(float u0, float u1, float v0, float v1, float w0, float w1) =>
                longX ? new Vector3(u1, v1, w1) : new Vector3(w1, v1, u1);

            switch (kind)
            {
                case PropKind.WoodCrate:
                    // a box of boards, hollow inside: four sides in two boards each, a floor and a lid = 10 parts
                    return new LR2PropMeshCut.PartSpec[]
                    {
                        new LR2PropMeshCut.PartSpec("LowFront", new Vector3(0f, 0f, 0.91f), new Vector3(1f, 0.5f, 1f), 0.25f, 2.2f, true, 0),
                        new LR2PropMeshCut.PartSpec("LowBack", new Vector3(0f, 0f, 0f), new Vector3(1f, 0.5f, 0.09f), 0.25f, 2.2f, true, 0),
                        new LR2PropMeshCut.PartSpec("LowLeft", new Vector3(0f, 0f, 0.09f), new Vector3(0.09f, 0.5f, 0.91f), 0.25f, 2f, true, 0),
                        new LR2PropMeshCut.PartSpec("LowRight", new Vector3(0.91f, 0f, 0.09f), new Vector3(1f, 0.5f, 0.91f), 0.25f, 2f, true, 0),
                        new LR2PropMeshCut.PartSpec("TopFront", new Vector3(0f, 0.5f, 0.91f), new Vector3(1f, 0.9f, 1f), 0.16f, 1.6f, false, 0),
                        new LR2PropMeshCut.PartSpec("TopBack", new Vector3(0f, 0.5f, 0f), new Vector3(1f, 0.9f, 0.09f), 0.16f, 1.6f, false, 0),
                        new LR2PropMeshCut.PartSpec("TopLeft", new Vector3(0f, 0.5f, 0.09f), new Vector3(0.09f, 0.9f, 0.91f), 0.16f, 1.4f, false, 0),
                        new LR2PropMeshCut.PartSpec("TopRight", new Vector3(0.91f, 0.5f, 0.09f), new Vector3(1f, 0.9f, 0.91f), 0.16f, 1.4f, false, 0),
                        new LR2PropMeshCut.PartSpec("Floor", new Vector3(0.09f, 0f, 0.09f), new Vector3(0.91f, 0.09f, 0.91f), 0.25f, 1.6f, false, 0),
                        new LR2PropMeshCut.PartSpec("Lid", new Vector3(0f, 0.9f, 0f), new Vector3(1f, 1f, 1f), 0.18f, 1.8f, false, 1)
                    };

                case PropKind.ConcreteBarrier:
                    if (sub == 1)
                    {
                        // Concrete column: 3 vertical chips + core.
                        return new LR2PropMeshCut.PartSpec[]
                        {
                            new LR2PropMeshCut.PartSpec("Core", new Vector3(0.15f, 0f, 0.15f), new Vector3(0.85f, 0.72f, 0.85f), 1.0f, 80f, true, 5),
                            new LR2PropMeshCut.PartSpec("LowChip", new Vector3(0f, 0f, 0f), new Vector3(1f, 0.36f, 1f), 0.28f, 12f, false),
                            new LR2PropMeshCut.PartSpec("MidChip", new Vector3(0f, 0.36f, 0f), new Vector3(1f, 0.72f, 1f), 0.28f, 12f, false),
                            new LR2PropMeshCut.PartSpec("TopCap", new Vector3(0f, 0.72f, 0f), new Vector3(1f, 1f, 1f), 0.24f, 10f, false)
                        };
                    }
                    // Jersey / ConcreteBlock: inner low core stays cover; 5 upper/corner chunks chip away to rebar.
                    return new LR2PropMeshCut.PartSpec[]
                    {
                        new LR2PropMeshCut.PartSpec("Core", Map(0.15f, 0.85f, 0f, 0.62f, 0f, 1f), MapMax(0.15f, 0.85f, 0f, 0.62f, 0f, 1f), 1.2f, 120f, true, 5),
                        new LR2PropMeshCut.PartSpec("CornerL", Map(0f, 0.22f, 0f, 0.62f, 0f, 1f), MapMax(0f, 0.22f, 0f, 0.62f, 0f, 1f), 0.26f, 18f, false),
                        new LR2PropMeshCut.PartSpec("CornerR", Map(0.78f, 1f, 0f, 0.62f, 0f, 1f), MapMax(0.78f, 1f, 0f, 0.62f, 0f, 1f), 0.26f, 18f, false),
                        new LR2PropMeshCut.PartSpec("CrestL", Map(0f, 0.33f, 0.62f, 1f, 0f, 1f), MapMax(0f, 0.33f, 0.62f, 1f, 0f, 1f), 0.22f, 14f, false),
                        new LR2PropMeshCut.PartSpec("CrestM", Map(0.33f, 0.67f, 0.62f, 1f, 0f, 1f), MapMax(0.33f, 0.67f, 0.62f, 1f, 0f, 1f), 0.22f, 14f, false),
                        new LR2PropMeshCut.PartSpec("CrestR", Map(0.67f, 1f, 0.62f, 1f, 0f, 1f), MapMax(0.67f, 1f, 0.62f, 1f, 0f, 1f), 0.22f, 14f, false)
                    };

                case PropKind.WoodPallet:
                    // 6 slats across the length (ends act as structural runners).
                    return new LR2PropMeshCut.PartSpec[]
                    {
                        new LR2PropMeshCut.PartSpec("RunnerL", Map(0f, 0.16f, 0f, 1f, 0f, 1f), MapMax(0f, 0.16f, 0f, 1f, 0f, 1f), 0.28f, 2.0f, true, 8),
                        new LR2PropMeshCut.PartSpec("Slat1", Map(0.16f, 0.33f, 0f, 1f, 0f, 1f), MapMax(0.16f, 0.33f, 0f, 1f, 0f, 1f), 0.18f, 1.4f, false, 8),
                        new LR2PropMeshCut.PartSpec("Slat2", Map(0.33f, 0.50f, 0f, 1f, 0f, 1f), MapMax(0.33f, 0.50f, 0f, 1f, 0f, 1f), 0.18f, 1.4f, false, 8),
                        new LR2PropMeshCut.PartSpec("Slat3", Map(0.50f, 0.67f, 0f, 1f, 0f, 1f), MapMax(0.50f, 0.67f, 0f, 1f, 0f, 1f), 0.18f, 1.4f, false, 8),
                        new LR2PropMeshCut.PartSpec("Slat4", Map(0.67f, 0.84f, 0f, 1f, 0f, 1f), MapMax(0.67f, 0.84f, 0f, 1f, 0f, 1f), 0.18f, 1.4f, false, 8),
                        new LR2PropMeshCut.PartSpec("RunnerR", Map(0.84f, 1f, 0f, 1f, 0f, 1f), MapMax(0.84f, 1f, 0f, 1f, 0f, 1f), 0.28f, 2.0f, true, 8)
                    };

                case PropKind.SandbagGoods:
                    // Pallet base + 3 lower sacks + 3 upper sacks.
                    return new LR2PropMeshCut.PartSpec[]
                    {
                        new LR2PropMeshCut.PartSpec("Pallet", new Vector3(0f, 0f, 0f), new Vector3(1f, 0.18f, 1f), 0.55f, 12f, false, 0),
                        new LR2PropMeshCut.PartSpec("LowSack0", Map(0f, 0.34f, 0.18f, 0.58f, 0f, 1f), MapMax(0f, 0.34f, 0.18f, 0.58f, 0f, 1f), 0.26f, 9f, true, 9),
                        new LR2PropMeshCut.PartSpec("LowSack1", Map(0.34f, 0.66f, 0.18f, 0.58f, 0f, 1f), MapMax(0.34f, 0.66f, 0.18f, 0.58f, 0f, 1f), 0.26f, 9f, true, 9),
                        new LR2PropMeshCut.PartSpec("LowSack2", Map(0.66f, 1f, 0.18f, 0.58f, 0f, 1f), MapMax(0.66f, 1f, 0.18f, 0.58f, 0f, 1f), 0.26f, 9f, true, 9),
                        new LR2PropMeshCut.PartSpec("TopSack0", Map(0f, 0.34f, 0.58f, 1f, 0f, 1f), MapMax(0f, 0.34f, 0.58f, 1f, 0f, 1f), 0.22f, 7f, false, 9),
                        new LR2PropMeshCut.PartSpec("TopSack1", Map(0.34f, 0.66f, 0.58f, 1f, 0f, 1f), MapMax(0.34f, 0.66f, 0.58f, 1f, 0f, 1f), 0.22f, 7f, false, 9),
                        new LR2PropMeshCut.PartSpec("TopSack2", Map(0.66f, 1f, 0.58f, 1f, 0f, 1f), MapMax(0.66f, 1f, 0.58f, 1f, 0f, 1f), 0.22f, 7f, false, 9)
                    };

                case PropKind.GasBottle:
                    return new LR2PropMeshCut.PartSpec[]
                    {
                        new LR2PropMeshCut.PartSpec("Tank", new Vector3(0f, 0f, 0f), new Vector3(1f, 0.78f, 1f), 0.90f, 7f, true, 0),
                        new LR2PropMeshCut.PartSpec("Valve", new Vector3(0.2f, 0.78f, 0.2f), new Vector3(0.8f, 1f, 0.8f), 0.25f, 0.8f, false, 6)
                    };

                case PropKind.PlasticProp:
                    if (sub == 1)
                    {
                        // Tire: 4 wedges.
                        return new LR2PropMeshCut.PartSpec[]
                        {
                            new LR2PropMeshCut.PartSpec("Wedge0", new Vector3(0f, 0f, 0f), new Vector3(0.5f, 1f, 0.5f), 0.3f, 2.2f, false),
                            new LR2PropMeshCut.PartSpec("Wedge1", new Vector3(0.5f, 0f, 0f), new Vector3(1f, 1f, 0.5f), 0.3f, 2.2f, false),
                            new LR2PropMeshCut.PartSpec("Wedge2", new Vector3(0f, 0f, 0.5f), new Vector3(0.5f, 1f, 1f), 0.3f, 2.2f, false),
                            new LR2PropMeshCut.PartSpec("Wedge3", new Vector3(0.5f, 0f, 0.5f), new Vector3(1f, 1f, 1f), 0.3f, 2.2f, false)
                        };
                    }
                    // Cone / plastic barrel: base + 2 body halves + top corner/collar.
                    return new LR2PropMeshCut.PartSpec[]
                    {
                        new LR2PropMeshCut.PartSpec("Base", new Vector3(0f, 0f, 0f), new Vector3(1f, 0.32f, 1f), 0.45f, 2.8f, true),
                        new LR2PropMeshCut.PartSpec("SideL", new Vector3(0f, 0.32f, 0f), new Vector3(0.5f, 0.75f, 1f), 0.28f, 1.4f, false),
                        new LR2PropMeshCut.PartSpec("SideR", new Vector3(0.5f, 0.32f, 0f), new Vector3(1f, 0.75f, 1f), 0.28f, 1.4f, false),
                        new LR2PropMeshCut.PartSpec("Top", new Vector3(0.15f, 0.75f, 0.15f), new Vector3(0.85f, 1f, 0.85f), 0.22f, 0.9f, false)
                    };

                case PropKind.Furniture:
                    if (sub == 1)
                    {
                        // Lockers: shell + 2 hinged doors.
                        return new LR2PropMeshCut.PartSpec[]
                        {
                            new LR2PropMeshCut.PartSpec("Shell", new Vector3(0f, 0f, 0f), new Vector3(1f, 1f, 0.90f), 0.85f, 26f, true, 12),
                            new LR2PropMeshCut.PartSpec("DoorL", new Vector3(0f, 0.05f, 0.90f), new Vector3(0.5f, 0.96f, 1f), 0.32f, 5.5f, false, 2),
                            new LR2PropMeshCut.PartSpec("DoorR", new Vector3(0.5f, 0.05f, 0.90f), new Vector3(1f, 0.96f, 1f), 0.32f, 5.5f, false, 3)
                        };
                    }
                    if (sub == 2)
                    {
                        // Shelter post: 3 vertical chips (root collider stays until collapse for LR2ShelterRoofs).
                        return new LR2PropMeshCut.PartSpec[]
                        {
                            new LR2PropMeshCut.PartSpec("Bot", new Vector3(0f, 0f, 0f), new Vector3(1f, 0.34f, 1f), 0.35f, 6f, true),
                            new LR2PropMeshCut.PartSpec("Mid", new Vector3(0f, 0.34f, 0f), new Vector3(1f, 0.67f, 1f), 0.35f, 6f, true),
                            new LR2PropMeshCut.PartSpec("Top", new Vector3(0f, 0.67f, 0f), new Vector3(1f, 1f, 1f), 0.35f, 6f, true)
                        };
                    }
                    // Desk / Workbench: top + 4 structural legs.
                    return new LR2PropMeshCut.PartSpec[]
                    {
                        new LR2PropMeshCut.PartSpec("Top", new Vector3(0f, 0.78f, 0f), new Vector3(1f, 1f, 1f), 0.48f, 14f, false, 7),
                        new LR2PropMeshCut.PartSpec("LegFL", new Vector3(0f, 0f, 0f), new Vector3(0.24f, 0.78f, 0.28f), 0.24f, 3.2f, true, 4),
                        new LR2PropMeshCut.PartSpec("LegFR", new Vector3(0.76f, 0f, 0f), new Vector3(1f, 0.78f, 0.28f), 0.24f, 3.2f, true, 4),
                        new LR2PropMeshCut.PartSpec("LegBL", new Vector3(0f, 0f, 0.72f), new Vector3(0.24f, 0.78f, 1f), 0.24f, 3.2f, true, 4),
                        new LR2PropMeshCut.PartSpec("LegBR", new Vector3(0.76f, 0f, 0.72f), new Vector3(1f, 0.78f, 1f), 0.24f, 3.2f, true, 4)
                    };

                default:
                    return new LR2PropMeshCut.PartSpec[] { new LR2PropMeshCut.PartSpec("Whole", Vector3.zero, Vector3.one, 1f, 10f, true) };
            }
        }

        // ------------------------------------------------------------------------------------------------ helpers

        private static LR2PropMeshCut.CutPart MakeEmptyCut(Vector3 center, Vector3 size) =>
            new LR2PropMeshCut.CutPart { mesh = null, materials = null, localCenter = center, localSize = Vector3.Max(size, Vector3.one * 0.02f), ownedMesh = false };

        private static LR2PropMeshCut.CutPart[] MakeEmptyCuts(Bounds b, LR2PropMeshCut.PartSpec[] specs)
        {
            var cuts = new LR2PropMeshCut.CutPart[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                Vector3 mn = b.min + Vector3.Scale(b.size, specs[i].min01);
                Vector3 mx = b.min + Vector3.Scale(b.size, specs[i].max01);
                cuts[i] = MakeEmptyCut((mn + mx) * 0.5f, mx - mn);
            }
            return cuts;
        }

        private WorldLogEvent PartRow(ushort fresh, uint seed, bool blast, Combatant by, Vector3 pos) => new WorldLogEvent
        {
            type = "PROP_PART",
            actor = by,
            position = pos,
            item = WallBreach.PathOf(transform, true),
            extra = string.Format(System.Globalization.CultureInfo.InvariantCulture, "mask={0:x};seed={1:x};by={2}", fresh, seed, blast ? "blast" : "bullet")
        };

        private uint NextEventSeed()
        {
            unchecked
            {
                _eventSeq++;
                uint h = _propSeed ^ (_eventSeq * 2654435761u) ^ ((uint)_brokenMask << 7);
                h ^= h >> 16;
                h *= 0x85EBCA6Bu;
                h ^= h >> 13;
                h *= 0xC2B2AE35u;
                return h ^ (h >> 16);
            }
        }

        private static void EvictIfFull()
        {
            while (s_debris.Count >= MaxDebris)
            {
                DestroyDebris(s_debris[0]);
                s_debris.RemoveAt(0);
            }
        }

        private static PhysicsMaterial DebrisPhysicsMat()
        {
            if (s_debrisPhysMat == null)
            {
                s_debrisPhysMat = new PhysicsMaterial("[LR2 prop debris]")
                {
                    bounciness = 0.2f,
                    dynamicFriction = 0.6f,
                    staticFriction = 0.65f,
                    frictionCombine = PhysicsMaterialCombine.Average
                };
            }
            return s_debrisPhysMat;
        }
    }
}
