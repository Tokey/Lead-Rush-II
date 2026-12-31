using System.Collections.Generic;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.FX
{
    /// <summary>
    /// B440: Grand physically ordered explosion for the map's great tank or harbour tanker ship:
    /// (1) blinding 0.1 s white flash, (2) fast hot gas dome, (3) 340 m/s hemispherical shock front
    /// with air-bend rim, damp-air condensation (Wilson) shell, and ground dust ring waves,
    /// (4) speed-of-sound crack, roll, and echoes arriving with the front, (5) front rattles/breaks glass,
    /// shakes/breaks lamps, throws small debris, bends plants, and knocks down/stumbles soldiers
    /// (strictly non-lethal beyond 14 m), (6) 60 s rising rolling brown/red/black smoke column,
    /// burning falling debris (capped pool on Debris layer, outside RT), crater/scorch, lingering fires, and ash.
    /// Reuses existing LR2BlastSheets / LR2BlastTex / LR2FxLibrary assets (no new shaders or textures).
    /// Cost after the first second: ~0.6–1.2 ms on an RTX 3080 (6 sheet cards, 1 unshadowed light, 1 ash PS).
    /// Off with <c>-lr2NoGreatBlast</c>.
    /// </summary>
    public sealed class LR2GreatBlast : MonoBehaviour
    {
        public const float SpeedOfSound = 340f;
        public const float LethalRadius = 14f;
        public const float OuterDamageRadius = 28f;
        private const float TotalLife = 64f;
        private const int MaxActive = 2;
        private const int MaxBurningPieces = 24;
        private const int MaxGlassTargets = 40;
        private const int MaxLampTargets = 48;
        private const int MaxDebrisTargets = 48;
        private const int MaxSoldierTargets = 24;
        private const int MaxKillcamLog = 4;

        private static readonly List<LR2GreatBlast> s_active = new List<LR2GreatBlast>(MaxActive);
        private static readonly Collider[] s_overlapCols = new Collider[128];
        private static readonly HashSet<IDamageable> s_damaged = new HashSet<IDamageable>();
        private static readonly float[] s_dustRingRadii = { 6f, 12f, 19f, 28f, 38f, 50f };

        private static Mesh s_domeMesh;
        private static Mesh s_pieceMesh;
        private static Material s_gasDomeMat;
        private static Material s_shockAirMat;
        private static Material s_wilsonMat;
        private static Material s_pieceMat;

        private struct KillcamEntry
        {
            public float time;
            public Vector3 pos;
            public float scale;
            public int seed;
            public bool isShip;
            public bool valid;
        }

        private static readonly KillcamEntry[] s_killcamLog = new KillcamEntry[MaxKillcamLog];
        private static int s_killcamWrite;

        private struct GlassTarget { public DestructibleProp prop; public Vector3 pos; public float dist; public bool done; }
        private struct LampTarget { public LR2Lamp lamp; public float dist; public bool done; }
        private struct DebrisTarget { public Rigidbody rb; public Vector3 pos; public float dist; public bool done; }
        private struct SoldierTarget
        {
            public Combatant c;
            public SoldierMovement mv;
            public LR2BodyMotion body;
            public Vector3 pos;
            public float dist;
            public bool done;
        }

        private struct BurningPiece
        {
            public Transform tf;
            public MeshRenderer mr;
            public Vector3 pos;
            public Vector3 vel;
            public Vector3 rot;
            public Vector3 spin;
            public float size;
            public float born;
            public float life;
            public float nextTrail;
            public int bounces;
            public bool active;
        }

        private Vector3 _pos;
        private float _scale;
        private float _born;
        private float _age;
        private uint _rng;
        private bool _isShip;
        private bool _authoritative;
        private bool _visualOnly;
        private Combatant _attacker;
        private bool _frontHitListener;
        private float _listenerDistAtDet;
        private float _dampness;
        private int _nextDustRing;
        private float _nextBurnTick;
        private float _nextAshEmit;
        private bool _columnLaunched;
        private bool _fallbackColDone;

        private Transform _gasDome;
        private MeshRenderer _gasDomeMr;
        private MaterialPropertyBlock _gasMpb;

        private Transform _airShell;
        private MeshRenderer _airShellMr;
        private MaterialPropertyBlock _airMpb;

        private Transform _wilsonShell;
        private MeshRenderer _wilsonShellMr;
        private MaterialPropertyBlock _wilsonMpb;

        private Light _fireLight;
        private LR2FireSounds.Loop _fireLoop;
        private ParticleSystem _ashPs;
        private ParticleSystem _fallbackColPs;

        private readonly GlassTarget[] _glass = new GlassTarget[MaxGlassTargets];
        private int _glassCount;
        private readonly LampTarget[] _lamps = new LampTarget[MaxLampTargets];
        private int _lampCount;
        private readonly DebrisTarget[] _debris = new DebrisTarget[MaxDebrisTargets];
        private int _debrisCount;
        private readonly SoldierTarget[] _soldiers = new SoldierTarget[MaxSoldierTargets];
        private int _soldierCount;
        private readonly BurningPiece[] _pieces = new BurningPiece[MaxBurningPieces];
        private int _pieceCount;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_active.Clear();
            s_damaged.Clear();
            s_domeMesh = null;
            s_pieceMesh = null;
            s_gasDomeMat = null;
            s_shockAirMat = null;
            s_wilsonMat = null;
            s_pieceMat = null;
            s_killcamWrite = 0;
            for (int i = 0; i < MaxKillcamLog; i++) s_killcamLog[i] = default;
        }

        /// <summary>Destroys all active great blast effects (used on replay seek / teardown).</summary>
        public static void ClearAll()
        {
            for (int i = s_active.Count - 1; i >= 0; i--)
            {
                if (s_active[i] != null) Destroy(s_active[i].gameObject);
            }
            s_active.Clear();
        }

        /// <summary>Records a great blast timestamp for killcam visual/audio replay.</summary>
        public static void RecordForKillcam(Vector3 pos, float scale, int seed, bool isShip)
        {
            s_killcamLog[s_killcamWrite] = new KillcamEntry
            {
                time = Time.time,
                pos = pos,
                scale = scale,
                seed = seed,
                isShip = isShip,
                valid = true
            };
            s_killcamWrite = (s_killcamWrite + 1) % MaxKillcamLog;
        }

        /// <summary>Replays recorded great blasts inside the killcam window (visual/audio only).</summary>
        public static void TryReplayKillcam(float sampleTime, float windowStart, ref int maskPlayed)
        {
            for (int i = 0; i < MaxKillcamLog; i++)
            {
                if (!s_killcamLog[i].valid) continue;
                int bit = 1 << i;
                if ((maskPlayed & bit) != 0) continue;
                float t = s_killcamLog[i].time;
                if (t < windowStart - 0.05f || t > sampleTime) continue;
                maskPlayed |= bit;
                Detonate(s_killcamLog[i].pos, s_killcamLog[i].scale, s_killcamLog[i].seed, null, s_killcamLog[i].isShip, authoritative: false, visualOnly: true);
            }
        }

        /// <summary>Triggers a great explosion at <paramref name="pos"/>.</summary>
        public static void Detonate(Vector3 pos, float scale, int seed, Combatant attacker, bool isShip, bool authoritative, bool visualOnly = false)
        {
            if (!LR2GreatBlastGate.Enabled && !visualOnly) return;
            if (!visualOnly) RecordForKillcam(pos, scale, seed, isShip);

            while (s_active.Count >= MaxActive)
            {
                if (s_active[0] != null) Destroy(s_active[0].gameObject);
                s_active.RemoveAt(0);
            }

            var go = new GameObject("[LR2 GreatBlast]");
            go.transform.position = pos;
            var gb = go.AddComponent<LR2GreatBlast>();
            s_active.Add(gb);
            gb.Begin(pos, Mathf.Clamp(scale, 0.7f, 2.2f), seed, attacker, isShip, authoritative, visualOnly);
        }

        private void OnDestroy()
        {
            s_active.Remove(this);
            if (_fireLoop != null) { _fireLoop.Stop(); _fireLoop = null; }
        }

        private float Next01()
        {
            _rng = _rng * 1664525u + 1013904223u;
            return (_rng >> 8) * (1f / 16777216f);
        }

        private float Range(float a, float b) => a + (b - a) * Next01();

        private void Begin(Vector3 pos, float scale, int seed, Combatant attacker, bool isShip, bool authoritative, bool visualOnly)
        {
            _pos = pos;
            _scale = scale;
            _born = Time.time;
            _age = 0f;
            _rng = (uint)seed;
            if (_rng == 0u) _rng = 0xB44099A1u;
            _isShip = isShip;
            _authoritative = authoritative && !visualOnly && !NetWorld.Shows && !TelemetryMatchReplayer.IsPlaying;
            _visualOnly = visualOnly;
            _attacker = attacker;

            bool hasGraphics = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

            // Measure air dampness for the Wilson condensation shell.
            _dampness = isShip ? 0.78f : 0f;
            var ws = WeatherSystem.Instance;
            if (ws != null)
            {
                _dampness = Mathf.Max(_dampness, ws.EffectiveRain);
                _dampness = Mathf.Max(_dampness, ws.Wetness * 0.85f);
                var kind = ws.ActiveWeatherKind;
                if (kind == WeatherKind.Fog || kind == WeatherKind.Drizzle || kind == WeatherKind.Thunderstorm)
                    _dampness = Mathf.Max(_dampness, 0.72f);
            }

            // (1) Immediate white flash lighting the whole map for ~0.1 s.
            if (hasGraphics)
            {
                LR2GreatBlastAudio.Warm();
                LR2FireSounds.Warm();
                float mainLumens = isShip ? 95000000f : 48000000f;
                ExplosionFlash.SpawnBlast(pos + Vector3.up * 4.5f, mainLumens, 260f, 0.14f, shadows: true);
                ExplosionFlash.Spawn(pos + Vector3.up * 15f, new Color(1f, 0.96f, 0.88f), mainLumens * 0.45f, 340f, 0.10f);
                BuildVisuals();
                LaunchInitialFireball();
                if (!visualOnly)
                {
                    if (isShip)
                    {
                        LR2Fallout.Drop(new LR2Fallout.Blow
                        {
                            at = pos + Vector3.up * 0.5f,
                            along = Vector3.up,
                            push = Vector3.up * 2.5f,
                            kind = LR2Fallout.Kind.Water,
                            power = 1.6f,
                            wide = 14f,
                            seed = seed
                        }, 0f, false, attacker);
                    }
                    else
                    {
                        LR2BlastScorch.Mark(pos, 6.2f * scale, true);
                        PlaceCraterDecals();
                    }
                }
                LaunchBurningPieces();
            }

            // (2) Immediate inner blast damage (hard 14 m lethal cap).
            if (_authoritative)
            {
                ApplyInnerDamage();
                WallBreach.OnBlast(pos, 1.35f, attacker);
            }

            // (3) Speed-of-sound delayed crack, roll, and echoes (arrives with the 340 m/s shock front).
            _listenerDistAtDet = LR2Audio.HasActiveListener ? Vector3.Distance(pos, LR2Audio.ListenerPosition) : 0f;
            LR2GreatBlastAudio.PlayGreatBlast(pos, scale, isShip);

            // (4) Bend foliage outward as the shock front sweeps over it.
            if (!visualOnly) FoliageSway.BlastWave(pos, isShip ? 1.25f : 1.0f);

            // (5) Pre-collect wavefront targets ONCE (zero searches in Update).
            if (!visualOnly) CollectWaveTargets();
        }

        private void ApplyInnerDamage()
        {
            float outerR = OuterDamageRadius * Mathf.Max(1f, _scale * 0.9f);
            int n = Physics.OverlapSphereNonAlloc(_pos, outerR, s_overlapCols, LR2Layers.BulletMask, QueryTriggerInteraction.Ignore);
            s_damaged.Clear();

            Vector3 eyeFrom = _pos + Vector3.up * 1.4f;
            for (int i = 0; i < n; i++)
            {
                var col = s_overlapCols[i];
                if (col == null) continue;
                var hb = col.GetComponent<Hitbox>();
                IDamageable dmg = hb != null && hb.Owner != null ? hb.Owner : col.GetComponentInParent<IDamageable>();
                if (dmg == null || !dmg.CanBeDamaged || !s_damaged.Add(dmg)) continue;

                // Never damage another great tank directly on this pass.
                if (dmg is LR2GreatTank) continue;

                Vector3 targetPos = (hb != null && hb.Combatant != null) ? hb.Combatant.ChestPosition : col.bounds.center;
                float dist = Vector3.Distance(_pos, targetPos);
                if (dist > outerR) continue;

                bool occluded = Physics.Linecast(eyeFrom, targetPos, out var hit, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                                && hit.collider != col
                                && hit.collider.transform.root != col.transform.root;

                Combatant comb = hb != null ? hb.Combatant : col.GetComponentInParent<Combatant>();
                float amount;
                if (comb != null && comb.Health != null)
                {
                    if (dist <= LethalRadius)
                    {
                        float f = 1f - dist / LethalRadius;
                        amount = (185f * _scale) * (0.30f + 0.70f * f);
                        if (occluded) amount *= 0.35f;
                    }
                    else
                    {
                        // STRICT 14 m RULE: nobody dies from the great blast beyond 14 m.
                        if (occluded || dist > OuterDamageRadius) continue;
                        float f = 1f - (dist - LethalRadius) / (OuterDamageRadius - LethalRadius);
                        amount = 32f * Mathf.Clamp01(f);
                        float maxAllowed = Mathf.Max(0f, comb.Health.Current - 1f);
                        if (amount > maxAllowed) amount = maxAllowed;
                        if (amount <= 0.1f) continue;
                    }
                }
                else
                {
                    // Props/crates/barrels within 16 m chain-react!
                    if (dist > 16f * _scale) continue;
                    if (dmg is DestructibleProp dp && dp.surface == SurfaceType.Glass) continue; // handled by shock front
                    float f = 1f - dist / (16f * _scale);
                    amount = 140f * _scale * (0.3f + 0.7f * f);
                    if (occluded) amount *= 0.45f;
                }

                Vector3 away = dist > 0.05f ? (targetPos - _pos) / dist : Vector3.up;
                var info = new DamageInfo
                {
                    amount = amount,
                    type = DamageType.Explosion,
                    zone = HitZone.Generic,
                    attacker = _attacker,
                    source = gameObject,
                    weaponName = _isShip ? "TANKER" : "GREAT_TANK",
                    point = targetPos,
                    normal = -away,
                    direction = away,
                    distance = dist,
                    force = 120f * Mathf.Clamp01(1f - dist / outerR)
                };
                dmg.ApplyDamage(ref info);
            }
        }

        private void CollectWaveTargets()
        {
            // Glass windows up to 44 m (60 m for the tanker ship)
            float glassMax = _isShip ? 62f : 44f;
            float glassMaxSq = glassMax * glassMax;
            int n = Physics.OverlapSphereNonAlloc(_pos, glassMax, s_overlapCols, LR2Layers.EnvironmentMask | (1 << LR2Layers.Default), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n && _glassCount < MaxGlassTargets; i++)
            {
                var col = s_overlapCols[i];
                if (col == null) continue;
                var dp = col.GetComponentInParent<DestructibleProp>();
                if (dp == null || !dp.CanBeDamaged || dp.surface != SurfaceType.Glass) continue;
                Vector3 p = dp.transform.position;
                float dSq = (p - _pos).sqrMagnitude;
                if (dSq > glassMaxSq) continue;
                bool dup = false;
                for (int k = 0; k < _glassCount; k++) { if (_glass[k].prop == dp) { dup = true; break; } }
                if (!dup) _glass[_glassCount++] = new GlassTarget { prop = dp, pos = p, dist = Mathf.Sqrt(dSq) };
            }

            // Lamps up to 55 m (75 m for the tanker ship)
            float lampMax = _isShip ? 75f : 55f;
            var allLamps = LR2Lamp.Lamps;
            for (int i = 0; i < allLamps.Count && _lampCount < MaxLampTargets; i++)
            {
                var l = allLamps[i];
                if (l == null || l.Fallen) continue;
                float d = Vector3.Distance(_pos, l.Place);
                if (d <= lampMax) _lamps[_lampCount++] = new LampTarget { lamp = l, dist = d };
            }

            // Loose debris rigidbodies up to 34 m
            float debMax = _isShip ? 44f : 34f;
            int dn = Physics.OverlapSphereNonAlloc(_pos, debMax, s_overlapCols, 1 << LR2Layers.Debris, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < dn && _debrisCount < MaxDebrisTargets; i++)
            {
                var col = s_overlapCols[i];
                if (col == null) continue;
                var rb = col.attachedRigidbody;
                if (rb == null || rb.isKinematic) continue;
                bool dup = false;
                for (int k = 0; k < _debrisCount; k++) { if (_debris[k].rb == rb) { dup = true; break; } }
                if (!dup) _debris[_debrisCount++] = new DebrisTarget { rb = rb, pos = rb.position, dist = Vector3.Distance(_pos, rb.position) };
            }

            // Live soldiers up to 65 m
            float solMax = _isShip ? 80f : 65f;
            var allC = Combatant.All;
            for (int i = 0; i < allC.Count && _soldierCount < MaxSoldierTargets; i++)
            {
                var c = allC[i];
                if (c == null || c.Health == null || !c.Health.IsAlive) continue;
                Vector3 p = c.transform.position;
                float d = Vector3.Distance(_pos, p);
                if (d <= solMax)
                {
                    _soldiers[_soldierCount++] = new SoldierTarget
                    {
                        c = c,
                        mv = c.GetComponent<SoldierMovement>(),
                        body = c.GetComponent<LR2BodyMotion>(),
                        pos = p,
                        dist = d
                    };
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ visual setup

        private void BuildVisuals()
        {
            EnsureSharedAssets();
            _gasMpb = new MaterialPropertyBlock();
            _airMpb = new MaterialPropertyBlock();
            _wilsonMpb = new MaterialPropertyBlock();

            if (s_domeMesh != null)
            {
                if (s_gasDomeMat != null)
                {
                    var g = MakeMeshObj("GasDome", s_domeMesh, s_gasDomeMat, out _gasDomeMr);
                    _gasDome = g.transform;
                }
                if (s_shockAirMat != null)
                {
                    var g = MakeMeshObj("ShockAirShell", s_domeMesh, s_shockAirMat, out _airShellMr);
                    _airShell = g.transform;
                }
                if (_dampness > 0.25f && s_wilsonMat != null)
                {
                    var g = MakeMeshObj("WilsonShell", s_domeMesh, s_wilsonMat, out _wilsonShellMr);
                    _wilsonShell = g.transform;
                }
            }

            // Single pooled unshadowed fire light for the crater / burning wreckage
            var lg = new GameObject("GreatBlastFireLight") { layer = LR2Layers.Debris };
            lg.transform.SetParent(transform, false);
            lg.transform.localPosition = Vector3.up * (2.6f * _scale);
            _fireLight = lg.AddComponent<Light>();
            _fireLight.type = LightType.Point;
            _fireLight.shadows = LightShadows.None;
            _fireLight.lightUnit = LightUnit.Lumen;
            _fireLight.range = 38f * _scale;
            _fireLight.color = new Color(1f, 0.48f, 0.16f);
            _fireLight.intensity = 320000f * _scale;
            if (!lg.TryGetComponent<HDAdditionalLightData>(out _)) lg.AddComponent<HDAdditionalLightData>();
            LR2DustLights.Own(_fireLight);

            _fireLoop = new LR2FireSounds.Loop(transform, Vector3.up * 1.5f, 12f, 95f, 1f);

            BuildAshSystem();
        }

        private GameObject MakeMeshObj(string name, Mesh mesh, Material mat, out MeshRenderer mr)
        {
            var go = new GameObject(name) { layer = LR2Layers.Debris };
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.zero;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            return go;
        }

        private void BuildAshSystem()
        {
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.smokeLit == null) return;
            var go = new GameObject("GreatBlastAsh") { layer = LR2Layers.Debris };
            go.transform.SetParent(transform, false);
            _ashPs = go.AddComponent<ParticleSystem>();
            _ashPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _ashPs.useAutoRandomSeed = false;
            _ashPs.randomSeed = 44077u;
            var main = _ashPs.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 56;
            main.gravityModifier = 0.03f;
            var em = _ashPs.emission;
            em.enabled = false;
            var col = _ashPs.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.12f), new GradientAlphaKey(0.6f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = lib.smokeLit;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            pr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            LR2FxLibrary.ApplyFlipbook(_ashPs, lib.smokeLitTiles, 1f);
            _ashPs.Play();
        }

        private void LaunchInitialFireball()
        {
            float wind = 0.8f + WeatherSystem.Wind * 2.4f;
            float big = _scale * 1.45f;
            bool ok = LR2Blast.EmitGreatCard(0, _pos + Vector3.up * 0.5f, 0f, 4.8f * big, 0.85f, wind, 1.35f, Vector3.up * 6f, 0.35f, new Color(0.08f, 0.05f, 0.035f), 2.5f);
            for (int i = 0; i < 4; i++)
            {
                float a = (i + Next01() * 0.6f) * (Mathf.PI * 0.5f);
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                ok |= LR2Blast.EmitGreatCard((i & 1) == 0 ? 1 : 2, _pos + d * (1.4f * big), 0.04f + i * 0.04f,
                    Range(2.4f, 3.6f) * big, Range(3.8f, 6.2f), wind, 1.15f,
                    d * Range(7f, 14f) * _scale + Vector3.up * Range(4f, 9f), 0.65f,
                    new Color(0.11f, 0.07f, 0.048f), Range(1.2f, 2.2f));
            }
            if (!ok) { BuildFallbackColumn(); return; }
            // the fireball is there: the bare half ball and the shells with a pattern on them stay away. Damp air condenses in soft puffs instead
            foreach (var t in new[] { _gasDome, _airShell, _wilsonShell }) if (t != null) Destroy(t.gameObject);
            _gasDome = _airShell = _wilsonShell = null;
            int puffs = _dampness > 0.25f ? 90 : 0;
            for (int i = 0; i < puffs; i++)
            {
                float up = (i + 0.5f) / puffs, a = i * 2.39996f, flat = Mathf.Sqrt(1f - up * up);
                Vector3 d = new Vector3(Mathf.Cos(a) * flat, up * 0.8f, Mathf.Sin(a) * flat);
                LR2Blast.EmitGreatDust(_pos + d * (9f * big), d * Range(30f, 40f), Range(0.55f, 0.9f), Range(5f, 8f) * big, new Color(0.92f, 0.94f, 0.96f, 0.09f * _dampness), false);
            }
        }

        private void LaunchSmokeColumn()
        {
            _columnLaunched = true;
            float wind = 0.85f + WeatherSystem.Wind * 2.2f;
            float s = _scale * (_isShip ? 1.35f : 1.0f);
            // Stem + rolling mushroom head (brown, red, black smoke) — 6 existing LR2/FireSheet cards, 60 s lifetime.
            bool ok = LR2Blast.EmitGreatCard(3, _pos + Vector3.up * 0.8f, 0f, 12f * s, 60f, wind, 180000f * s, Vector3.zero, 1f, new Color(0.07f, 0.055f, 0.045f), 0.5f);
            if (ok)
            {
                for (int i = 0; i < 3; i++)
                {
                    float a = i * (Mathf.PI * 2f / 3f) + Next01() * 0.6f;
                    Vector3 side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    // Rolling cap billowing high with warm reddish-brown soot albedo
                    Color capCol = i == 0 ? new Color(0.14f, 0.075f, 0.048f) : i == 1 ? new Color(0.09f, 0.068f, 0.052f) : new Color(0.055f, 0.048f, 0.044f);
                    LR2Blast.EmitGreatCard((i & 1) == 0 ? 1 : 2, _pos + Vector3.up * (4f * s) + side * (2.5f * s), 0.2f * i,
                        6.5f * s, 58f, wind * 0.7f, i == 0 ? 0.55f : 0.28f,
                        side * (3.2f * s) + Vector3.up * (10f * s), 4.5f, capCol, 0.12f, 1.35f, 0.92f);
                }
                // Two lingering base pool fires
                LR2Blast.EmitGreatCard(4, _pos + new Vector3(-2.1f * _scale, 0.1f, 0.9f * _scale), 0f, 4.2f * _scale, 38f, 0f, 1f, Vector3.zero, 1f, Color.white, 0f);
                LR2Blast.EmitGreatCard(4, _pos + new Vector3(2.2f * _scale, 0.1f, -1.3f * _scale), 0f, 3.6f * _scale, 34f, 0f, 1f, Vector3.zero, 1f, Color.white, 0f);
            }
            else if (!_fallbackColDone)
            {
                BuildFallbackColumn();
            }
        }

        private void BuildFallbackColumn()
        {
            if (_fallbackColDone) return;
            _fallbackColDone = true;
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.smokeLit == null) return;
            var go = new GameObject("FallbackColumn") { layer = LR2Layers.Debris };
            go.transform.SetParent(transform, false);
            _fallbackColPs = go.AddComponent<ParticleSystem>();
            var main = _fallbackColPs.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(18f, 28f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(5.5f * _scale, 11f * _scale);
            main.startColor = new Color(0.14f, 0.095f, 0.07f, 0.72f);
            main.maxParticles = 40;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = _fallbackColPs.emission;
            em.rateOverTime = 2.2f;
            var sh = _fallbackColPs.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = 2.5f * _scale;
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            LR2FxLibrary.ApplyFlipbook(_fallbackColPs, lib.smokeLitTiles, 1f);
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = lib.smokeLit;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
        }

        private void PlaceCraterDecals()
        {
            var lib = LR2FxLibrary.Instance;
            if (lib == null) return;
            if (!Physics.Raycast(_pos + Vector3.up * 2f, Vector3.down, out var hit, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return;
            if (hit.normal.y < 0.6f) return;

            Material scorch = lib.fuelScorch != null ? lib.fuelScorch : lib.blastScorch;
            if (scorch != null)
            {
                var go = new GameObject("GreatCraterScorch") { layer = LR2Layers.Debris };
                go.SetActive(false);
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(hit.point + hit.normal * 0.08f, Quaternion.LookRotation(-hit.normal, Vector3.forward));
                var dp = go.AddComponent<DecalProjector>();
                dp.material = scorch;
                dp.pivot = Vector3.zero;
                float d = 14f * _scale;
                dp.size = new Vector3(d, d, 0.5f);
                dp.drawDistance = 180f;
                dp.fadeFactor = 0.95f;
                go.SetActive(true);
            }
            if (lib.blastCrater != null)
            {
                var go = new GameObject("GreatCraterPit") { layer = LR2Layers.Debris };
                go.SetActive(false);
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(hit.point + hit.normal * 0.09f, Quaternion.LookRotation(-hit.normal, Vector3.right));
                var dp = go.AddComponent<DecalProjector>();
                dp.material = lib.blastCrater;
                dp.pivot = Vector3.zero;
                float d = 7.5f * _scale;
                dp.size = new Vector3(d, d, 0.5f);
                dp.drawDistance = 160f;
                dp.fadeFactor = 1f;
                go.SetActive(true);
            }
        }

        private void LaunchBurningPieces()
        {
            EnsureSharedAssets();
            if (s_pieceMesh == null || s_pieceMat == null) return;
            int count = _isShip ? 24 : 18;
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("BurningPiece") { layer = LR2Layers.Debris };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = s_pieceMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = s_pieceMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;

                float a = (i + Next01() * 0.7f) / count * Mathf.PI * 2f;
                float speed = Range(12f, 29f) * Mathf.Sqrt(_scale);
                float up = Range(11f, 26f) * Mathf.Sqrt(_scale);
                float size = Range(0.18f, 0.48f);
                _pieces[_pieceCount++] = new BurningPiece
                {
                    tf = go.transform,
                    mr = mr,
                    pos = _pos + Vector3.up * (1.8f * _scale),
                    vel = new Vector3(Mathf.Cos(a) * speed, up, Mathf.Sin(a) * speed),
                    rot = new Vector3(Range(0f, 360f), Range(0f, 360f), Range(0f, 360f)),
                    spin = new Vector3(Range(-360f, 360f), Range(-360f, 360f), Range(-360f, 360f)),
                    size = size,
                    born = _born,
                    life = Range(8f, 12.5f),
                    nextTrail = _born + Range(0f, 0.08f),
                    active = true
                };
                go.transform.localScale = Vector3.one * size;
            }
        }

        // ------------------------------------------------------------------------------------------------ Update

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            _age = Time.time - _born;
            if (_age >= TotalLife)
            {
                Destroy(gameObject);
                return;
            }

            float frontR = _age * SpeedOfSound;

            // (1) Hot gas dome (0..0.90 s)
            if (_gasDome != null)
            {
                if (_age < 0.90f)
                {
                    float u = _age / 0.90f;
                    float r = Mathf.Lerp(1.5f, 12.5f * _scale, 1f - Mathf.Pow(1f - u, 2.6f));
                    _gasDome.localScale = new Vector3(r, r * 0.88f, r);
                    float a = (1f - u) * (1f - u);
                    Color c = Color.Lerp(new Color(1f, 0.96f, 0.84f, a), new Color(0.95f, 0.34f, 0.06f, a * 0.6f), u);
                    _gasMpb.SetColor(ColorId, c);
                    _gasMpb.SetFloat(IntensityId, Mathf.Lerp(18f, 2f, u));
                    _gasDomeMr.SetPropertyBlock(_gasMpb);
                }
                else if (_gasDome.gameObject.activeSelf)
                {
                    _gasDome.gameObject.SetActive(false);
                }
            }

            // (2) Shock front air-bend hemisphere (0..0.65 s, moving at 340 m/s)
            if (_airShell != null)
            {
                if (_age < 0.65f)
                {
                    float r = Mathf.Max(0.5f, frontR);
                    _airShell.localScale = new Vector3(r, r * 0.82f, r);
                    float fade = Mathf.Clamp01(1f - _age / 0.65f) / (1f + r * 0.025f);
                    _airMpb.SetColor(ColorId, new Color(0.88f, 0.85f, 0.80f, fade * 0.22f));
                    _airShellMr.SetPropertyBlock(_airMpb);
                }
                else if (_airShell.gameObject.activeSelf)
                {
                    _airShell.gameObject.SetActive(false);
                }
            }

            // (3) Damp-air condensation (Wilson) cloud shell (0.06..0.98 s)
            if (_wilsonShell != null)
            {
                if (_age >= 0.06f && _age < 0.98f)
                {
                    if (!_wilsonShell.gameObject.activeSelf) _wilsonShell.gameObject.SetActive(true);
                    float u = (_age - 0.06f) / 0.92f;
                    float r = Mathf.Lerp(4f * _scale, 30f * _scale, 1f - Mathf.Pow(1f - u, 2.2f));
                    _wilsonShell.localScale = new Vector3(r, r * 0.78f, r);
                    float alpha = Mathf.Sin(u * Mathf.PI) * _dampness * 0.42f;
                    _wilsonMpb.SetColor(ColorId, new Color(0.95f, 0.96f, 0.98f, alpha));
                    _wilsonShellMr.SetPropertyBlock(_wilsonMpb);
                }
                else if (_wilsonShell.gameObject.activeSelf)
                {
                    _wilsonShell.gameObject.SetActive(false);
                }
            }

            // (4) Ground dust ring waves thrown up along the shock front
            while (_nextDustRing < s_dustRingRadii.Length && frontR >= s_dustRingRadii[_nextDustRing])
            {
                EmitDustRing(s_dustRingRadii[_nextDustRing]);
                _nextDustRing++;
            }

            // (5) Listener arrival trigger (sound/muffle/duck/rumble arrive WITH the shock front)
            if (!_frontHitListener && frontR >= _listenerDistAtDet)
            {
                _frontHitListener = true;
                LR2GreatBlastAudio.OnFrontArrivedAtListener(_pos, _listenerDistAtDet, _scale);
            }

            // (6) Sweep pre-collected targets reached by frontR
            if (!_visualOnly && _age < 1.0f) SweepTargets(frontR);

            // (7) Launch 60 s rising smoke column at t = 0.4 s
            if (!_columnLaunched && _age >= 0.4f) LaunchSmokeColumn();

            // (8) Burning pieces with trails
            UpdateBurningPieces(dt);

            // (9) Crater fire light, sound loop, gentle burn damage, and falling ash
            if (_fireLight != null)
            {
                if (_age < 40f)
                {
                    float u = _age / 40f;
                    float flick = 0.80f + 0.14f * Mathf.Sin(_age * 19f) + 0.06f * Mathf.Sin(_age * 43f);
                    _fireLight.intensity = 320000f * _scale * (1f - u) * flick;
                }
                else if (_fireLight.enabled)
                {
                    _fireLight.enabled = false;
                }
            }

            if (_fireLoop != null && _age < 40f)
            {
                float vol = Mathf.Clamp01(1f - _age / 40f) * (_isShip ? 0.9f : 0.72f);
                _fireLoop.Tick(LR2FireSounds.FireLoop, vol, 0.85f);
            }

            if (_authoritative && _age > 1.2f && _age < 38f && Time.time >= _nextBurnTick)
            {
                _nextBurnTick = Time.time + 0.35f;
                float rSq = (5.5f * _scale) * (5.5f * _scale);
                var allC = Combatant.All;
                for (int i = 0; i < allC.Count; i++)
                {
                    var c = allC[i];
                    if (c == null || c.Health == null || !c.Health.IsAlive) continue;
                    Vector3 cp = c.transform.position;
                    if (Mathf.Abs(cp.y - _pos.y) > 2.5f) continue;
                    float dx = cp.x - _pos.x, dz = cp.z - _pos.z;
                    if (dx * dx + dz * dz <= rSq) c.Health.Burn(6f * 0.35f, 1f);
                }
            }

            if (_ashPs != null && _age > 3.5f && _age < 45f && Time.time >= _nextAshEmit)
            {
                _nextAshEmit = Time.time + 0.18f;
                var cam = LR2Math.CachedMainCamera();
                Vector3 center = cam != null ? cam.transform.position : _pos;
                var ep = new ParticleSystem.EmitParams
                {
                    position = center + new Vector3(Range(-14f, 14f), Range(4f, 12f), Range(-14f, 14f)),
                    velocity = new Vector3(0.4f + WeatherSystem.Wind * 1.4f, Range(-0.9f, -0.45f), Range(-0.4f, 0.4f)),
                    startLifetime = Range(6f, 10f),
                    startSize = Range(0.025f, 0.055f),
                    startColor = new Color(0.16f, 0.14f, 0.13f, 0.65f),
                    rotation = Range(0f, 6.28f),
                    applyShapeToPosition = false
                };
                _ashPs.Emit(ep, 1);
            }
        }

        private void EmitDustRing(float radius)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            const int count = 24;
            float alpha = Mathf.Lerp(0.68f, 0.24f, radius / 55f);
            float sz = Mathf.Lerp(0.95f, 2.2f, radius / 55f) * Mathf.Sqrt(_scale);
            for (int i = 0; i < count; i++)
            {
                float a = (i + Next01() * 0.6f) / count * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 p = _pos + dir * radius + Vector3.up * 0.35f;
                float g = Range(0.28f, 0.44f);
                LR2Blast.EmitGreatDust(p, dir * Range(10f, 24f) + Vector3.up * Range(0.8f, 2.8f), Range(1.2f, 2.4f), sz, _isShip ? new Color(0.62f + g * 0.4f, 0.66f + g * 0.4f, 0.70f + g * 0.4f, alpha * 0.6f) : new Color(g * 1.16f, g, g * 0.82f, alpha), ring: !_isShip);      // over water: spray
            }
        }

        private void SweepTargets(float frontR)
        {
            // Glass windows
            float glassBreak = _isShip ? 32f : 22f;
            for (int i = 0; i < _glassCount; i++)
            {
                if (_glass[i].done || _glass[i].dist > frontR) continue;
                _glass[i].done = true;
                var dp = _glass[i].prop;
                if (dp == null || !dp.CanBeDamaged) continue;
                if (_authoritative && _glass[i].dist <= glassBreak)
                {
                    Vector3 away = (_glass[i].pos - _pos).normalized;
                    var info = new DamageInfo
                    {
                        amount = 100f,
                        type = DamageType.Explosion,
                        attacker = _attacker,
                        source = gameObject,
                        weaponName = "SHOCKWAVE",
                        point = _glass[i].pos,
                        normal = -away,
                        direction = away,
                        distance = _glass[i].dist
                    };
                    dp.ApplyDamage(ref info);
                }
                else
                {
                    LR2BreakSounds.Play(SurfaceType.Glass, _glass[i].pos, Vector3.one * 0.4f);
                }
            }

            // Lamps
            float lampShake = _isShip ? 75f : 55f;
            float lampBreak = _isShip ? 26f : 18f;
            for (int i = 0; i < _lampCount; i++)
            {
                if (_lamps[i].done || _lamps[i].dist > frontR) continue;
                _lamps[i].done = true;
                if (_lamps[i].lamp != null)
                    _lamps[i].lamp.ShockWave(_pos, _lamps[i].dist, lampShake, lampBreak, _authoritative, _attacker);
            }

            // Loose debris props
            float debMax = _isShip ? 44f : 34f;
            for (int i = 0; i < _debrisCount; i++)
            {
                if (_debris[i].done || _debris[i].dist > frontR) continue;
                _debris[i].done = true;
                var rb = _debris[i].rb;
                if (rb == null || rb.isKinematic) continue;
                Vector3 away = _debris[i].dist > 0.1f ? (_debris[i].pos - _pos) / _debris[i].dist : Vector3.up;
                float k = 1f - Mathf.Clamp01(_debris[i].dist / debMax);
                Vector3 v = (away + Vector3.up * 0.45f).normalized * (16f * k);
                rb.AddForce(v, ForceMode.VelocityChange);
            }

            // Surviving soldiers: knockdown close, stumble farther
            float knockR = _isShip ? 32f : 18f;
            float stumbleR = _isShip ? 65f : 38f;
            for (int i = 0; i < _soldierCount; i++)
            {
                if (_soldiers[i].done || _soldiers[i].dist > frontR) continue;
                _soldiers[i].done = true;
                var s = _soldiers[i];
                if (s.c == null || s.c.Health == null || !s.c.Health.IsAlive || s.dist > stumbleR) continue;
                bool occluded = Physics.Linecast(_pos + Vector3.up * 1.4f, s.pos + Vector3.up * 1.2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                bool knockdown = !occluded && s.dist <= knockR;
                float strength = Mathf.Clamp01(1f - s.dist / stumbleR) * (occluded ? 0.5f : 1.0f);
                Vector3 away = s.dist > 0.1f ? (s.pos - _pos) / s.dist : Vector3.forward;
                if (s.mv != null) s.mv.ApplyBlastKnock(away, knockdown, strength * (knockdown ? 1.1f : 0.85f));
                if (s.body != null) s.body.BlastShove(away, knockdown, strength);
            }
        }

        private void UpdateBurningPieces(float dt)
        {
            float now = Time.time;
            for (int i = 0; i < _pieceCount; i++)
            {
                ref var p = ref _pieces[i];
                if (!p.active || p.tf == null) continue;
                float age = now - p.born;
                if (age >= p.life)
                {
                    p.active = false;
                    p.tf.gameObject.SetActive(false);
                    continue;
                }
                if (p.vel.sqrMagnitude > 0.04f)
                {
                    p.vel.y -= 9.81f * dt;
                    Vector3 step = p.vel * dt;
                    float len = step.magnitude;
                    if (len > 1e-4f && Physics.Raycast(p.pos, step / len, out var hit, len + p.size * 0.5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    {
                        p.pos = hit.point + hit.normal * (p.size * 0.4f);
                        float into = Vector3.Dot(p.vel, hit.normal);
                        p.vel = (p.vel - hit.normal * into) * 0.5f - hit.normal * (into * 0.25f);
                        p.spin *= 0.55f;
                        p.bounces++;
                        if (hit.normal.y > 0.6f && (p.vel.sqrMagnitude < 2f || p.bounces >= 3)) p.vel = Vector3.zero;
                    }
                    else
                    {
                        p.pos += step;
                    }
                    p.rot += p.spin * dt;
                    p.tf.SetPositionAndRotation(p.pos, Quaternion.Euler(p.rot));
                }
                float left = p.life - age;
                if (left < 1.0f) p.tf.localScale = Vector3.one * (p.size * Mathf.Max(0.02f, left));

                if (now >= p.nextTrail && age < 6.5f)
                {
                    p.nextTrail = now + (p.bounces == 0 ? 0.09f : 0.26f);
                    LR2Blast.EmitGreatDust(p.pos, Vector3.up * 0.8f, 1.1f, p.size * 2.2f, new Color(0.12f, 0.09f, 0.075f, 0.45f), ring: false);
                    if (p.bounces < 2)
                        LR2Blast.EmitGreatSpark(p.pos, Vector3.up * 0.4f, 0.16f, 0.06f, new Color(1f, 0.55f, 0.2f, 1f));
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ shared procedural meshes & materials

        private static void EnsureSharedAssets()
        {
            if (s_domeMesh == null) s_domeMesh = BuildHemisphere(24, 10);
            if (s_pieceMesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tmp.SetActive(false);
                s_pieceMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }

            var lib = LR2FxLibrary.Instance;
            var particleUnlit = Shader.Find("LR2/ParticleUnlit");

            if (s_gasDomeMat == null && lib != null && lib.fireGlow != null)
            {
                s_gasDomeMat = new Material(lib.fireGlow) { name = "M_LR2_GreatGasDome", hideFlags = HideFlags.DontSave };
                s_gasDomeMat.SetFloat(IntensityId, 12f);
                s_gasDomeMat.renderQueue = (int)RenderQueue.Transparent + 18;
            }
            if (s_shockAirMat == null && particleUnlit != null)
            {
                s_shockAirMat = new Material(particleUnlit) { name = "M_LR2_GreatShockAir", hideFlags = HideFlags.DontSave };
                if (lib != null && lib.mist != null) s_shockAirMat.mainTexture = lib.mist.mainTexture;
                s_shockAirMat.SetColor(ColorId, new Color(0.88f, 0.85f, 0.80f, 0.18f));
                s_shockAirMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                s_shockAirMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                s_shockAirMat.renderQueue = (int)RenderQueue.Transparent + 22;
            }
            if (s_wilsonMat == null && particleUnlit != null)
            {
                s_wilsonMat = new Material(particleUnlit) { name = "M_LR2_GreatWilson", hideFlags = HideFlags.DontSave };
                if (lib != null && lib.smokeLit != null) s_wilsonMat.mainTexture = lib.smokeLit.mainTexture;
                s_wilsonMat.SetColor(ColorId, new Color(0.95f, 0.96f, 0.98f, 0.35f));
                s_wilsonMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                s_wilsonMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                s_wilsonMat.renderQueue = (int)RenderQueue.Transparent + 20;
            }
            if (s_pieceMat == null)
            {
                var lit = Shader.Find("HDRP/Lit");
                if (lit != null)
                {
                    s_pieceMat = new Material(lit) { name = "M_LR2_GreatBurningPiece", hideFlags = HideFlags.DontSave };
                    s_pieceMat.SetColor("_BaseColor", new Color(0.11f, 0.08f, 0.06f, 1f));
                    s_pieceMat.SetFloat("_Smoothness", 0.18f);
                    s_pieceMat.SetFloat("_Metallic", 0.45f);
                    if (s_pieceMat.HasProperty("_EmissiveColor"))
                        s_pieceMat.SetColor("_EmissiveColor", new Color(2.4f, 0.65f, 0.12f));
                }
            }
        }

        private static Mesh BuildHemisphere(int segs, int rings)
        {
            var verts = new List<Vector3>((segs + 1) * (rings + 1));
            var norms = new List<Vector3>((segs + 1) * (rings + 1));
            var uvs = new List<Vector2>((segs + 1) * (rings + 1));
            var tris = new List<int>(segs * rings * 6);

            for (int r = 0; r <= rings; r++)
            {
                float v = r / (float)rings;
                float phi = v * (Mathf.PI * 0.5f);
                float y = Mathf.Sin(phi);
                float rad = Mathf.Cos(phi);
                for (int s = 0; s <= segs; s++)
                {
                    float u = s / (float)segs;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 n = new Vector3(Mathf.Cos(theta) * rad, y, Mathf.Sin(theta) * rad);
                    verts.Add(n);
                    norms.Add(n);
                    uvs.Add(new Vector2(u, v));
                }
            }
            int row = segs + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int a = r * row + s;
                    int b = a + 1;
                    int c = a + row;
                    int d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }
            var mesh = new Mesh { name = "LR2_GreatBlast_Dome", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
