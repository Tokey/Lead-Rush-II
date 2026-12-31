using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B440: One great explosive tank per combat map, once per match:
    /// Saltworks = 56 m tanker ship lying off the quay, Foundry = horizontal refinery tank,
    /// Deadsector = road fuel tanker truck, TestRange = vertical bulk storage tank.
    /// Needs many hits or a grenade, burns with an industrial siren and 6–8 s warning,
    /// registers a danger zone so bots flee, then triggers <see cref="LR2GreatBlast"/>.
    /// Off with <c>-lr2NoGreatBlast</c> or <c>-lr2NoGreatTank</c>.
    /// </summary>
    public sealed class LR2GreatTank : MonoBehaviour, IDamageable
    {
        public enum Phase : byte { Intact = 0, Burning = 1, Exploded = 2 }

        private const string RootName = "[LR2 GreatTank]";
        private const float MaxHpDefault = 420f;
        private static readonly HashSet<SceneHandle> s_doneScenes = new HashSet<SceneHandle>();

        public static LR2GreatTank Active { get; private set; }

        internal LR2GreatTankMesh.TankKind Kind { get; private set; }
        public Phase CurrentPhase { get; private set; } = Phase.Intact;
        public bool CanBeDamaged => CurrentPhase == Phase.Intact;
        public bool IsShip => Kind == LR2GreatTankMesh.TankKind.HarbourShip;
        public float HealthFraction => Mathf.Clamp01(_hp / Mathf.Max(1f, maxHealth));

        public float maxHealth = MaxHpDefault;

        private float _hp;
        private int _seed;
        private int _burnSeed;
        private float _warnSeconds = 7f;
        private float _burnElapsed;
        private int _dangerId;
        private Combatant _lastAttacker;

        private LR2GreatTankMesh.BuiltTank _built;
        private GameObject _intactObj;
        private GameObject _wreckObj;
        private GameObject _burnFx;
        private ParticleSystem _smokePs;
        private ParticleSystem _flamePs;
        private Light _fireLight;
        private Light _beaconLight;
        private AudioSource _sirenSrc;
        private LR2FireSounds.Loop _fireLoop;
        private NavMeshObstacle _navObs;

        private Vector3 _restPos;
        private Quaternion _restRot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Hook()
        {
            s_doneScenes.Clear();
            Active = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) { s_doneScenes.Clear(); Active = null; }
            if (!LR2GreatBlastGate.GreatTankOn) return;
            Ensure(scene);
        }

        public static void Ensure(Scene scene, bool force = false)
        {
            if (!scene.IsValid() || !TryMapKind(scene.name, out var kind)) return;
            if (!force && !LR2GreatBlastGate.GreatTankOn) return;
            if (!s_doneScenes.Add(scene.handle)) return;
            if (Active != null && Active.gameObject.scene == scene) return;

            try { BuildForScene(scene, kind); }
            catch (System.Exception e) { Debug.LogWarning("[LR2] B440 great tank failed: " + e.Message); }
        }

        private static bool TryMapKind(string sceneName, out LR2GreatTankMesh.TankKind kind)
        {
            switch (sceneName)
            {
                case "LR2_Saltworks": kind = LR2GreatTankMesh.TankKind.HarbourShip; return true;
                case "LR2_Foundry": kind = LR2GreatTankMesh.TankKind.RefineryHorizontal; return true;
                case "LR2_Deadsector": kind = LR2GreatTankMesh.TankKind.RoadTanker; return true;
                case "LR2_TestRange": kind = LR2GreatTankMesh.TankKind.BulkVertical; return true;
                default: kind = LR2GreatTankMesh.TankKind.BulkVertical; return false;
            }
        }

        private static void BuildForScene(Scene scene, LR2GreatTankMesh.TankKind kind)
        {
            int mapSeed = 1717;
            var spawns = new List<Vector3>(24);
            foreach (var root in scene.GetRootGameObjects())
            {
                var mr = root.GetComponentInChildren<MapRoot>(true);
                if (mr != null && mr.config != null) mapSeed = mr.config.seed;
                foreach (var sp in root.GetComponentsInChildren<SpawnPoint>(true))
                    if (sp != null) spawns.Add(sp.transform.position);
            }

            int seed = mapSeed ^ WallBreach.StableHash(scene.name + "|B440GreatTank");
            if (!TryPickPlacement(scene, kind, spawns, out Vector3 pos, out float yawDeg))
            {
                Debug.LogWarning($"[LR2] B440 great tank: no valid place on {scene.name}");
                return;
            }

            if (LR2GreatBlastGate.Enabled)
            {
                LR2GreatBlastAudio.Warm();
                LR2FireSounds.Warm();
            }

            var go = new GameObject(RootName) { layer = LR2Layers.Default };
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yawDeg, 0f));
            go.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Metal;

            var tank = go.AddComponent<LR2GreatTank>();
            tank.Init(kind, seed, pos, Quaternion.Euler(0f, yawDeg, 0f));
            Active = tank;

            if (GameEvents.WorldLogWanted)
                NetWorld.Row(new WorldLogEvent { type = "GREAT_TANK_STANDS", position = pos, item = kind.ToString(), extra = "seed=" + seed });

            Debug.Log($"[LR2] B440 great tank ({kind}) placed on {scene.name} at {pos}, yaw {yawDeg:0.0}");
        }

        private static bool TryPickPlacement(Scene scene, LR2GreatTankMesh.TankKind kind, List<Vector3> spawns, out Vector3 pos, out float yawDeg)
        {
            pos = Vector3.zero;
            yawDeg = 0f;

            if (kind == LR2GreatTankMesh.TankKind.HarbourShip)
            {
                Transform curb = null;
                foreach (var top in scene.GetRootGameObjects())
                {
                    foreach (var t in top.GetComponentsInChildren<Transform>(true))
                        if (t.name == "Curb" && t.parent != null && t.parent.name == "Quay") { curb = t; break; }
                    if (curb != null) break;
                }
                if (curb != null && curb.TryGetComponent(out Collider cCol))
                {
                    Bounds b = cCol.bounds;
                    float x = b.center.x - 14f;
                    float z = b.max.z + 25f;
                    float waterY = -1.1f;
                    if (Physics.Raycast(new Vector3(x, b.max.y + 8f, z), Vector3.down, out var wHit, 20f, 1 << LR2Layers.Water, QueryTriggerInteraction.Collide))
                        waterY = wHit.point.y;
                    pos = new Vector3(x, waterY, z);
                    yawDeg = 8f;
                    return true;
                }
                pos = new Vector3(-12f, -1.1f, 54f);
                yawDeg = 8f;
                return true;
            }

            Vector3[] candidates;
            float yaw;
            Vector3 avoid;
            float minAvoid;
            Vector3 halfExtents;

            if (kind == LR2GreatTankMesh.TankKind.RefineryHorizontal)
            {
                candidates = new[] { new Vector3(23f, 0f, -15f), new Vector3(-24f, 0f, -17f), new Vector3(19f, 0f, 17f) };
                yaw = 18f;
                avoid = new Vector3(-17.6f, 0f, 12.4f);
                minAvoid = 8f;
                halfExtents = new Vector3(4.0f, 1.8f, 1.6f);
            }
            else if (kind == LR2GreatTankMesh.TankKind.RoadTanker)
            {
                candidates = new[] { new Vector3(21f, 0f, 20f), new Vector3(-22f, 0f, -21f), new Vector3(24f, 0f, -12f) };
                yaw = -24f;
                avoid = new Vector3(-38.16f, 0f, 38.77f);
                minAvoid = 12f;
                halfExtents = new Vector3(5.6f, 1.7f, 1.5f);
            }
            else
            {
                candidates = new[] { new Vector3(-24f, 0f, 16f), new Vector3(-22f, 0f, -18f), new Vector3(18f, 0f, -22f) };
                yaw = 0f;
                avoid = new Vector3(33f, 0f, 3f);
                minAvoid = 10f;
                halfExtents = new Vector3(3.2f, 2.5f, 3.2f);
            }

            for (int i = 0; i < candidates.Length; i++)
            {
                Vector3 c = candidates[i];
                if (!Physics.Raycast(c + Vector3.up * 10f, Vector3.down, out var hit, 20f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    continue;
                Vector3 g = hit.point;
                if ((g - avoid).sqrMagnitude < minAvoid * minAvoid) continue;
                bool nearSpawn = false;
                for (int s = 0; s < spawns.Count; s++)
                {
                    if ((spawns[s] - g).sqrMagnitude < 10f * 10f) { nearSpawn = true; break; }
                }
                if (nearSpawn) continue;
                if (Physics.CheckBox(g + Vector3.up * (halfExtents.y + 0.35f), halfExtents * 0.72f, Quaternion.Euler(0f, yaw, 0f), LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    continue;
                pos = g;
                yawDeg = yaw;
                return true;
            }

            // Fallback: use first candidate grounded on terrain/floor so the map always has its landmark.
            Vector3 fb = candidates[0];
            if (Physics.Raycast(fb + Vector3.up * 12f, Vector3.down, out var fbHit, 25f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                pos = fbHit.point;
            else
                pos = fb;
            yawDeg = yaw;
            return true;
        }

        private void Init(LR2GreatTankMesh.TankKind kind, int seed, Vector3 pos, Quaternion rot)
        {
            Kind = kind;
            _seed = seed;
            _hp = maxHealth = kind == LR2GreatTankMesh.TankKind.HarbourShip ? 560f : MaxHpDefault;
            _restPos = pos;
            _restRot = rot;
            CurrentPhase = Phase.Intact;

            bool hasGraphics = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            _built = LR2GreatTankMesh.Build(gameObject, kind, seed);

            _intactObj = BuildSubObject("Intact", _built.intactMesh, _built.intactMats, _built.intactColliders, hasGraphics);
            _wreckObj = BuildSubObject("Wreck", _built.wreckMesh, _built.wreckMats, _built.wreckColliders, hasGraphics);
            _wreckObj.SetActive(false);

            if (!IsShip)
            {
                _navObs = gameObject.AddComponent<NavMeshObstacle>();
                _navObs.shape = NavMeshObstacleShape.Box;
                _navObs.carving = true;
                if (_built.intactColliders.Count > 0)
                {
                    _navObs.center = _built.intactColliders[0].center;
                    _navObs.size = _built.intactColliders[0].size;
                }
            }
        }

        private GameObject BuildSubObject(string label, Mesh mesh, Material[] mats, List<LR2GreatTankMesh.BoxColliderSpec> colSpecs, bool hasGraphics)
        {
            var go = new GameObject(label) { layer = LR2Layers.Default };
            go.transform.SetParent(transform, false);
            if (hasGraphics && mesh != null)
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = ShadowCastingMode.On;
            }
            for (int i = 0; i < colSpecs.Count; i++)
            {
                var bc = go.AddComponent<BoxCollider>();
                bc.center = colSpecs[i].center;
                bc.size = colSpecs[i].size;
            }
            return go;
        }

        private void OnDestroy()
        {
            if (_dangerId > 0) { LR2BlastDanger.Remove(_dangerId); _dangerId = 0; }
            if (_fireLoop != null) { _fireLoop.Stop(); _fireLoop = null; }
            if (Active == this) Active = null;
        }

        // ------------------------------------------------------------------------------------------------ Damage

        public float ApplyDamage(ref DamageInfo info)
        {
            if (CurrentPhase != Phase.Intact || info.amount <= 0f) return 0f;
            if (NetWorld.Shows || TelemetryMatchReplayer.IsPlaying) return 0f;

            float mult = info.type == DamageType.Explosion ? 3.5f : 1.0f;
            float dmg = info.amount * mult;
            float applied = Mathf.Min(_hp, dmg);
            _hp -= applied;
            _lastAttacker = info.attacker;

            if (_hp > 0f && _hp < maxHealth * 0.5f && _smokePs == null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                CreateSmoke(false);

            if (_hp <= 0f)
            {
                int burnSeed = _seed ^ (int)(Time.time * 100f) ^ 0x5A17;
                float warn = 6.0f + 2.0f * Hash01(burnSeed);
                BeginBurn(burnSeed, warn, info.attacker, since: 0f, quiet: false);
                if (NetWorld.Decides) NetWorld.GreatTankBurned(burnSeed, warn, info.attacker);
            }
            return applied;
        }

        private void BeginBurn(int seed, float warnSec, Combatant by, float since, bool quiet)
        {
            if (CurrentPhase != Phase.Intact) return;
            CurrentPhase = Phase.Burning;
            _burnSeed = seed;
            _warnSeconds = Mathf.Clamp(warnSec, 6f, 8.5f);
            _burnElapsed = Mathf.Max(0f, since);
            _lastAttacker = by;

            if (!quiet && GameEvents.WorldLogWanted)
                NetWorld.Row(new WorldLogEvent { type = "GREAT_TANK_BURN", actor = by, position = transform.position, size = _warnSeconds, item = Kind.ToString(), extra = "seed=" + seed });

            float dangerRadius = IsShip ? 26f : 18f;
            float left = Mathf.Max(0.5f, _warnSeconds - _burnElapsed);
            _dangerId = LR2BlastDanger.Register(transform.position, dangerRadius, Time.time + left + 0.5f);

            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            BuildBurnFx();
            if (!quiet && !KillcamDirector.IsPlaying && LR2GreatBlastAudio.TankSiren != null)
                _sirenSrc = LR2GreatBlastAudio.AttachLoop(transform, LR2GreatBlastAudio.TankSiren, 0.85f, 22f, 220f, 20);
        }

        private void BuildBurnFx()
        {
            if (_burnFx != null) return;
            _burnFx = new GameObject("GreatTankBurnFx") { layer = LR2Layers.Debris };
            _burnFx.transform.SetParent(transform, false);
            _burnFx.transform.localPosition = _built.fireAnchor;

            CreateSmoke(true);
            var lib = LR2FxLibrary.Instance;
            if (!LR2PropFx.FireCards(_burnFx.transform, IsShip ? 3.6f : 1.5f, IsShip ? 6.5f : 3.6f, 14, _burnSeed) && lib != null && lib.fire != null)
            {
                var fg = new GameObject("BurnFlames") { layer = LR2Layers.Debris };
                fg.transform.SetParent(_burnFx.transform, false);
                fg.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                _flamePs = fg.AddComponent<ParticleSystem>();
                var main = _flamePs.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(IsShip ? 2.8f : 1.4f, IsShip ? 5.6f : 2.8f);
                main.maxParticles = 32;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var em = _flamePs.emission;
                em.rateOverTime = 26f;
                var sh = _flamePs.shape;
                sh.shapeType = ParticleSystemShapeType.Circle;
                sh.radius = IsShip ? 3.2f : 1.2f;
                LR2FxLibrary.ApplyFlipbook(_flamePs, lib.fireTiles, 1f);
                var pr = fg.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = lib.fire;
                pr.shadowCastingMode = ShadowCastingMode.Off;
                pr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            }

            // Fire light
            var lg = new GameObject("BurnLight") { layer = LR2Layers.Debris };
            lg.transform.SetParent(_burnFx.transform, false);
            lg.transform.localPosition = Vector3.up * 1.4f;
            _fireLight = lg.AddComponent<Light>();
            _fireLight.type = LightType.Point;
            _fireLight.shadows = LightShadows.None;
            _fireLight.lightUnit = LightUnit.Lumen;
            _fireLight.range = IsShip ? 45f : 28f;
            _fireLight.color = new Color(1f, 0.5f, 0.16f);
            _fireLight.intensity = IsShip ? 480000f : 220000f;
            if (!lg.TryGetComponent<HDAdditionalLightData>(out _)) lg.AddComponent<HDAdditionalLightData>();

            // Pulsing hazard beacon light
            var bg = new GameObject("BeaconLight") { layer = LR2Layers.Debris };
            bg.transform.SetParent(transform, false);
            bg.transform.localPosition = _built.beaconAnchor;
            _beaconLight = bg.AddComponent<Light>();
            _beaconLight.type = LightType.Point;
            _beaconLight.shadows = LightShadows.None;
            _beaconLight.lightUnit = LightUnit.Lumen;
            _beaconLight.range = 24f;
            _beaconLight.color = new Color(1f, 0.25f, 0.05f);
            _beaconLight.intensity = 180000f;
            if (!bg.TryGetComponent<HDAdditionalLightData>(out _)) bg.AddComponent<HDAdditionalLightData>();

            _fireLoop = new LR2FireSounds.Loop(_burnFx.transform, Vector3.zero, 8f, 80f, 1f);
        }

        private void CreateSmoke(bool heavy)
        {
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.smokeLit == null) return;
            if (_smokePs == null)
            {
                var sg = new GameObject("TankSmoke") { layer = LR2Layers.Debris };
                sg.transform.SetParent(transform, false);
                sg.transform.localPosition = _built.fireAnchor + Vector3.up * 0.5f;
                sg.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                _smokePs = sg.AddComponent<ParticleSystem>();
                var main = _smokePs.main;
                main.loop = true;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 32;
                var sh = _smokePs.shape;
                sh.shapeType = ParticleSystemShapeType.Circle;
                sh.radius = IsShip ? 2.8f : 1.0f;
                LR2FxLibrary.ApplyFlipbook(_smokePs, lib.smokeLitTiles, 1f);
                var pr = sg.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = lib.smokeLit;
                pr.shadowCastingMode = ShadowCastingMode.Off;
                pr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            }
            var m = _smokePs.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(heavy ? 3.2f : 2.0f, heavy ? 5.2f : 3.2f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(heavy ? 2.8f : 1.4f, heavy ? 5.5f : 2.5f);
            m.startSize = new ParticleSystem.MinMaxCurve(heavy ? (IsShip ? 4.5f : 2.4f) : 1.2f, heavy ? (IsShip ? 8.5f : 4.2f) : 2.2f);
            m.startColor = heavy ? new Color(0.08f, 0.07f, 0.06f, 0.85f) : new Color(0.18f, 0.16f, 0.14f, 0.45f);
            var em = _smokePs.emission;
            em.rateOverTime = heavy ? 12f : 4f;
        }

        private void StopBurnFx()
        {
            if (_dangerId > 0) { LR2BlastDanger.Remove(_dangerId); _dangerId = 0; }
            if (_sirenSrc != null) { Destroy(_sirenSrc.gameObject); _sirenSrc = null; }
            if (_fireLoop != null) { _fireLoop.Stop(); _fireLoop = null; }
            if (_burnFx != null) { Destroy(_burnFx); _burnFx = null; _flamePs = null; _fireLight = null; }
            if (_beaconLight != null) { Destroy(_beaconLight.gameObject); _beaconLight = null; }
            if (_smokePs != null) { Destroy(_smokePs.gameObject); _smokePs = null; }
        }

        private void Detonate(int seed, Combatant by, float since, bool quiet)
        {
            if (CurrentPhase == Phase.Exploded) return;
            CurrentPhase = Phase.Exploded;
            StopBurnFx();

            if (_intactObj != null) _intactObj.SetActive(false);
            if (_wreckObj != null) _wreckObj.SetActive(true);
            if (IsShip) transform.rotation = _restRot * Quaternion.Euler(7f, 0f, -2.5f); // listing wreck in harbour

            if (!quiet && GameEvents.WorldLogWanted)
                NetWorld.Row(new WorldLogEvent { type = "GREAT_TANK_BLAST", actor = by, position = transform.position, item = Kind.ToString(), extra = "seed=" + seed });

            if (!quiet && since < 2.0f)
            {
                Vector3 blastPos = transform.TransformPoint(_built.blastAnchor);
                bool authoritative = !NetWorld.Shows && !TelemetryMatchReplayer.IsPlaying;
                LR2GreatBlast.Detonate(blastPos, _built.blastScale, seed, by, IsShip, authoritative);
            }
        }

        private void Update()
        {
            if (CurrentPhase != Phase.Burning) return;
            float dt = Time.deltaTime;
            _burnElapsed += dt;

            if (_fireLight != null)
            {
                float flick = 0.8f + 0.14f * Mathf.Sin(_burnElapsed * 21f) + 0.06f * Mathf.Sin(_burnElapsed * 51f);
                _fireLight.intensity = (IsShip ? 480000f : 220000f) * flick;
            }
            if (_beaconLight != null)
            {
                float pulse = Mathf.Sin(_burnElapsed * 10f) > 0f ? 1f : 0.05f;
                _beaconLight.intensity = 220000f * pulse;
            }
            if (_sirenSrc != null)
            {
                float urgency = Mathf.Clamp01(_burnElapsed / Mathf.Max(1f, _warnSeconds));
                _sirenSrc.pitch = Mathf.Lerp(0.95f, 1.28f, urgency);
            }
            if (_fireLoop != null)
                _fireLoop.Tick(LR2FireSounds.FireLoop, IsShip ? 0.9f : 0.72f, 0.95f);

            if (!NetWorld.Shows && !TelemetryMatchReplayer.IsPlaying && _burnElapsed >= _warnSeconds)
            {
                int blastSeed = _burnSeed ^ NetWorld.TankBlastBits;
                Detonate(blastSeed, _lastAttacker, since: 0f, quiet: false);
                if (NetWorld.Decides) NetWorld.GreatTankBlasted(blastSeed, _lastAttacker);
            }
        }

        private void RestoreIntact()
        {
            StopBurnFx();
            CurrentPhase = Phase.Intact;
            _hp = maxHealth;
            _burnElapsed = 0f;
            transform.SetPositionAndRotation(_restPos, _restRot);
            if (_intactObj != null) _intactObj.SetActive(true);
            if (_wreckObj != null) _wreckObj.SetActive(false);
        }

        private static float Hash01(int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 0x9E3779B9u;
                h ^= h >> 16; h *= 0x85EBCA6Bu;
                h ^= h >> 13; h *= 0xC2B2AE35u;
                return ((h ^ (h >> 16)) & 0xFFFFFFu) / 16777216f;
            }
        }

        // ------------------------------------------------------------------------------------------------ Network & Replay

        internal static void NetBurn(int seed, float warnSec, float since, Combatant by)
        {
            if (Active == null) return;
            Active.BeginBurn(seed, warnSec, by, since, quiet: since > warnSec + 1f);     // long over: the blast follows, no siren
        }

        internal static void NetDetonate(int seed, float since, Combatant by)
        {
            if (Active == null) return;
            Active.Detonate(seed, by, since, quiet: since > 2.5f);
        }

        internal static void ReplayPrepare(bool stood)
        {
            var scene = SceneManager.GetActiveScene();
            if (!stood)
            {
                if (Active != null) Destroy(Active.gameObject);
                Active = null;
                s_doneScenes.Add(scene.handle);
                return;
            }
            if (Active == null)
            {
                s_doneScenes.Remove(scene.handle);
                Ensure(scene, force: true);
            }
            if (Active != null) Active.RestoreIntact();
        }

        internal static void ReplaySet(bool burned, int burnSeed, float warnSec, float burnSince, bool blasted, int blastSeed, float blastSince)
        {
            if (Active == null) return;
            if (blasted)
            {
                Active.RestoreIntact();
                Active.Detonate(blastSeed, null, blastSince, quiet: true);
            }
            else if (burned)
            {
                Active.RestoreIntact();
                Active.BeginBurn(burnSeed, warnSec, null, burnSince, quiet: true);
            }
            else
            {
                Active.RestoreIntact();
            }
        }

        internal static void ReplayBurn(int seed, float warnSec)
        {
            if (Active == null) return;
            Active.BeginBurn(seed, warnSec, null, since: 0f, quiet: false);
        }

        internal static void ReplayDetonate(int seed)
        {
            if (Active == null) return;
            Active.Detonate(seed, null, since: 0f, quiet: false);
        }
    }
}
