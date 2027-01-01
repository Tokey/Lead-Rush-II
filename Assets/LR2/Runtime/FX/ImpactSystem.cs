using System.Collections.Generic;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.FX
{
    /// <summary>Bullet impacts, bullet-hole decals (HDRP DecalProjector ring buffer), blood and footsteps.</summary>
    public static class ImpactSystem
    {
        private struct DecalSlot
        {
            public DecalProjector projector;
            public Transform target;
            public bool hadTarget;
            public Vector3 localPos;
            public Quaternion localRot;
            public Vector3 lastTargetPos;
            public Quaternion lastTargetRot;
            public float spawnTime;
            public float lifetime;
            public bool active;
            // B254
            public byte kind;        // 0 flat decal, 1 hole, 2 broken patch
            public byte hits;
            public float baseSize;
        }

        private sealed class DecalUpdater : MonoBehaviour
        {
            private void LateUpdate() => TickDecals();
        }

        private static readonly List<DecalSlot> Slots = new List<DecalSlot>(128);
        private static int _nextDecal;
        private static Transform _decalRoot;
        private static float _lastImpactSoundTime;
        private static string _lastBurst = "none";
        // the marks draw from their own sequence: play code shares UnityEngine.Random
        private static System.Random _marks = new System.Random(4153);
        private static float Mark(float a, float b) => a + (b - a) * (float)_marks.NextDouble();
        private static int MarkPick(int n) => _marks.Next(n);

        /// <summary>B350 check: the last burst and how many marks are on the walls.</summary>
        public static string DescribeHits()
        {
            int on = 0;
            for (int i = 0; i < Slots.Count; i++) if (Slots[i].active) on++;
            return $"burst {_lastBurst}, marks {on}/{Slots.Count}, {LR2HitFx.Describe()}";
        }

        /// <summary>Marks whose projector stands on now (the frame time check writes it down).</summary>
        public static int MarksShown
        {
            get { int n = 0; foreach (var s in Slots) if (s.projector != null && s.projector.isActiveAndEnabled) n++; return n; }
        }

        public static void SpawnBulletImpact(
            Vector3 point, Vector3 normal, Vector3 direction, SurfaceType surface, bool exitHole,
            Transform hitTarget = null, bool spawnDecal = true, Transform struck = null)
        {
            if (surface == SurfaceType.Metal && !exitHole) LR2.World.MapAmbientFx.Instance?.OnMetalHit(point, normal); // B112 pipe steam
            var lib = SurfaceLibrary.Instance;
            if (lib == null) return;
            if (LR2RealFx.Blood) LR2BloodStains.Watch();     // listening before the first man falls
            LR2BlastScorch.Prewarm();
            if (spawnDecal && LR2.World.LR2BentMetal.Marks(struck)) spawnDecal = false;       // a railing has the hole in its metal
            var fx = lib.Get(surface);
            var rot = Quaternion.LookRotation(normal.sqrMagnitude > 0.01f ? normal : -direction);

            // B254: in play the damage has depth and throws pieces; scripted runs keep the flat hole and the old effect
            bool deep = LR2WeaponFxSettings.Enabled;
            var burst = deep && fx.impactPrefabV2 != null ? fx.impactPrefabV2 : fx.impactPrefab;
            // B350: the hits v3 keep their dust and pieces longer and are changed on the copy just taken from the pool
            bool v3 = deep && LR2HitFx.Enabled;
            var spawned = burst != null ? LR2Pool.Spawn(burst, point + normal * 0.01f, rot, v3 ? LR2HitFx.Lifetime : 2.5f) : null;
            if (v3) LR2HitFx.OnImpact(spawned, point, normal, direction, surface, exitHole, struck != null ? struck : hitTarget);
            _lastBurst = burst != null ? burst.name : "none";
            if (spawnDecal && deep && fx.holeMaterial != null && SurfaceDecalPolicy.ShouldProject(surface))
                PlaceHole(fx, surface, point, normal, exitHole, lib, hitTarget);
            else if (spawnDecal && fx.decalMaterial != null && SurfaceDecalPolicy.ShouldProject(surface))
                PlaceDecal(fx.decalMaterial, point, normal, Mark(fx.decalSize.x, fx.decalSize.y) * (exitHole ? 1.3f : 1f), SurfaceDecalPolicy.Depth(surface), lib, hitTarget);

            // Avoid machine-gun audio spam: at most ~30 impact sounds per second.
            if (Time.time - _lastImpactSoundTime > 0.033f)
            {
                _lastImpactSoundTime = Time.time;
                LR2Audio.PlayAt(fx.impactSound, point, exitHole ? 0.6f : 1f);
            }
        }

        // for the cost check of the picture runs
        internal static int BloodCalls;
        internal static double BloodMs;

        public static void SpawnBlood(Vector3 point, Vector3 normal, Vector3 direction, bool headshot)
        {
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            ThrowBlood(point, normal, direction, headshot);
            BloodCalls++;
            BloodMs += (System.Diagnostics.Stopwatch.GetTimestamp() - began) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        private static void ThrowBlood(Vector3 point, Vector3 normal, Vector3 direction, bool headshot)
        {
            var lib = SurfaceLibrary.Instance;
            if (lib == null) return;
            bool lowBlood = LR2Dismember.ReducedBlood;
            var prefab = headshot && lib.bloodHeadshotPrefab != null ? lib.bloodHeadshotPrefab : lib.bloodPrefab;
            if (prefab != null)
            {
                Vector3 spawnPos = point + (normal.sqrMagnitude > 0.01f ? normal : -direction) * 0.05f;
                if (LR2HitFx.Plumes)
                {
                    float near = LR2ParticleLightSync.HasView ? (LR2ParticleLightSync.ViewNear(point) - point).magnitude : 5f;
                    bool close = near < 1.2f;       // in front only the small thin copy, or the burst covers the lens
                    if (close && Time.time - _lastCloseBlood > 0.12f)
                    {
                        _lastCloseBlood = Time.time;
                        SpawnBloodClose(spawnPos, -direction, headshot ? 1f : 0.8f);
                    }
                    // the cloud on the far side; not for a hit on the one who looks
                    if (near > 0.75f) LR2HitFx.PlumeHit(point, direction.normalized, headshot, !close);
                }
                else if (lowBlood)
                {
                    var puff = LR2Pool.Spawn(prefab, spawnPos, Quaternion.LookRotation(-direction), 1.2f);
                    if (puff != null) puff.transform.localScale = Vector3.one * 0.45f;
                }
                else
                {
                    // within arm's reach (the knife, a gun at the chest) the burst of a far hit covers the whole man: the close one is drawn instead
                    bool close = LR2HitFx.Enabled && LR2RealFx.Blood && LR2ParticleLightSync.HasView
                        && (LR2ParticleLightSync.ViewNear(point) - point).sqrMagnitude < 1.2f * 1.2f && Time.time - _lastCloseBlood > 0.12f;
                    if (close)
                    {
                        _lastCloseBlood = Time.time;
                        SpawnBloodClose(spawnPos, -direction, headshot ? 1f : 0.8f);
                    }
                    else
                    {
                        var spawned = LR2Pool.Spawn(prefab, spawnPos, Quaternion.LookRotation(-direction), 2.2f);
                        if (spawned != null) spawned.transform.localScale = Vector3.one;
                        if (LR2HitFx.Enabled)
                        {
                            LR2HitFx.OnBlood(spawned);     // B350: lit mist, drops that land
                            if (spawned != null && LR2RealFx.Blood && LR2RealFx.Mist)
                            {
                                Vector3 size = Vector3.one * LR2HitFx.MistSize(point);
                                spawned.transform.localScale = size * 0.9f;        // small in front: a burst must not cover the man he aims at
                                // most of it leaves with the round, out of the back
                                var behind = LR2Pool.Spawn(prefab, point + direction * 0.30f, Quaternion.LookRotation(direction), 2.2f);
                                LR2HitFx.OnBlood(behind);
                                if (behind != null) behind.transform.localScale = size * 1.35f;
                            }
                        }
                    }
                }
            }
            var set = headshot && lib.headshotImpact.IsValid ? lib.headshotImpact : lib.fleshImpact;
            LR2Audio.PlayAt(set, point, 1.35f);

            if (lowBlood) return;
            if (LR2RealFx.Blood) LR2BloodStains.Watch();

            // Blood spatter on the wall behind the victim.
            if (lib.bloodDecal != null && Physics.Raycast(point, direction, out var wall, 2.5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                float size = Mark(0.45f, 0.85f);
                var splat = LR2RealFx.Blood ? LR2BloodStains.Splat(lib.bloodDecal) : null;
                if (splat == null) PlaceDecal(lib.bloodDecal, wall.point, wall.normal, size, 0.16f, lib, wall.transform);
                else PlaceDecal(splat, wall.point, wall.normal, Mathf.Lerp(0.34f, 0.62f, Mathf.InverseLerp(0.45f, 0.85f, size)), 0.16f, lib, wall.transform,
                    tile: _splatTile++ & 3);
            }
        }

        /// <summary>B441: one arterial pulse out of a severed stump, routed through the pooled blood system.</summary>
        public static void SpawnBloodPulse(Vector3 point, Vector3 direction, float strength)
        {
            if (LR2Dismember.ReducedBlood) return;
            var lib = SurfaceLibrary.Instance;
            if (lib == null || lib.bloodPrefab == null) return;
            Vector3 dir = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.up;
            if (LR2HitFx.Plumes) { LR2HitFx.PlumeStump(point, dir, strength); return; }
            var spawned = LR2Pool.Spawn(lib.bloodPrefab, point, Quaternion.LookRotation(dir), 2.2f);
            if (spawned == null) return;
            // thinner than a hit's: several of these and of the hit's own cloud lie over each other and closed into one flat blob
            if (LR2HitFx.Enabled) LR2HitFx.OnBlood(spawned, 0.5f);
            float scale = Mathf.Clamp(strength, 0.2f, 1.25f) * LR2HitFx.MistSize(point) * 0.9f;
            spawned.transform.localScale = Vector3.one * scale;
        }

        /// <summary>B441: small blood trail or smear decal dropped by a flying/rolling severed limb.</summary>
        public static void SpawnBloodDropDecal(Vector3 point, Vector3 normal, float size, Transform hitTarget = null)
        {
            if (LR2Dismember.ReducedBlood) return;
            var lib = SurfaceLibrary.Instance;
            if (lib == null || lib.bloodDecal == null) return;
            var splat = LR2RealFx.Blood ? LR2BloodStains.Splat(lib.bloodDecal) : null;
            PlaceDecal(splat != null ? splat : lib.bloodDecal, point, normal, Mathf.Clamp(size, 0.10f, 1.3f), 0.16f, lib, hitTarget,
                tile: splat != null ? (_splatTile++ & 3) : -1);
        }

        private static ParticleSystem _jets;
        private static ParticleSystemRenderer[] _jetRenderers;
        internal static string JetsState() => _jets == null ? "no jets" : $"{_jets.particleCount} drops, playing {_jets.isPlaying}, active {_jets.gameObject.activeInHierarchy}, {_jets.GetComponent<ParticleSystemRenderer>().sharedMaterial?.name}, on {_jets.GetComponent<ParticleSystemRenderer>().enabled}";

        /// <summary>12-31 (owner: "Needs more gore/blood after dismemberment"): drops of a cut artery, <paramref name="count"/> now, along
        /// <paramref name="direction"/>. One system in world space for all wounds, made of the drops of the normal hit.</summary>
        public static void EmitBloodJet(Vector3 point, Vector3 direction, float speed, int count)
        {
            if (LR2Dismember.ReducedBlood || count <= 0) return;
            if (_jets == null)
            {
                var lib = SurfaceLibrary.Instance;
                if (lib == null || lib.bloodPrefab == null) return;
                ParticleSystem drops = null;
                foreach (var ps in lib.bloodPrefab.GetComponentsInChildren<ParticleSystem>(true)) if (ps.name == "Drops") drops = ps;
                if (drops == null) return;
                var root = Object.Instantiate(lib.bloodPrefab, Vector3.zero, Quaternion.identity);     // the whole burst, so that the drops get their lit look
                if (LR2HitFx.Enabled) LR2HitFx.OnBlood(root);
                foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true)) if (ps.name == "Drops") drops = ps;
                drops.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                drops.transform.SetParent(null, false);
                drops.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                drops.transform.localScale = Vector3.one;
                drops.name = "[LR2 blood jets]";
                Object.Destroy(root);
                var main = drops.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 4000;
                main.loop = true;
                main.playOnAwake = false;
                main.stopAction = ParticleSystemStopAction.None;
                main.gravityModifier = 1f;
                var emission = drops.emission;
                emission.enabled = false;
                var streak = drops.GetComponent<ParticleSystemRenderer>();
                streak.velocityScale = 0.014f;
                streak.lengthScale = 1.2f;
                _jets = drops;
                drops.gameObject.SetActive(true);
                drops.Play();
            }
            if (!_jets.isPlaying) _jets.Play();
            if (_jetRenderers == null || _jetRenderers[0] == null) _jetRenderers = new[] { _jets.GetComponent<ParticleSystemRenderer>() };
            LR2HitFx.LightJets(_jetRenderers, point);
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                p.position = point + Random.insideUnitSphere * 0.018f;
                p.velocity = direction * (speed * Random.Range(0.7f, 1.12f)) + Random.insideUnitSphere * (0.10f + speed * 0.13f);
                p.startSize = Random.Range(0.008f, 0.030f);
                p.startLifetime = Random.Range(0.7f, 1.2f) * LR2HitFx.DropTime;
                p.startColor = Color.Lerp(LR2HitFx.CoreLight, LR2HitFx.CoreDeep, Random.value);
                _jets.Emit(p, 1);
            }
        }

        private static int _splatTile;
        private static float _lastCloseBlood = -1f;

        /// <summary>A hit seen from under a metre away (the killcam behind the round): the puffs of the normal burst cover each other there and
        /// read as a flat red disc, so this copy has small thin ones and many more drops. Not pooled: a replay has one or two.</summary>
        public static void SpawnBloodClose(Vector3 point, Vector3 direction, float amount)
        {
            if (LR2Dismember.ReducedBlood) amount *= 0.25f;
            var lib = SurfaceLibrary.Instance;
            if (lib == null || lib.bloodPrefab == null) return;
            var burst = Object.Instantiate(lib.bloodPrefab, point, Quaternion.LookRotation(direction));
            if (LR2HitFx.Enabled) LR2HitFx.OnBlood(burst);
            foreach (var ps in burst.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                var emission = ps.emission;
                var shape = ps.shape;
                if (ps.name == "Drops")
                {
                    int n = Mathf.RoundToInt(70 * amount);
                    main.maxParticles = n;
                    emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)n) });
                    main.startSize = new ParticleSystem.MinMaxCurve(0.003f, 0.013f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 5f);
                    main.startColor = new ParticleSystem.MinMaxGradient(LR2HitFx.CoreLight, LR2HitFx.CoreDeep);
                    shape.angle = 34f;
                    var streak = ps.GetComponent<ParticleSystemRenderer>();     // short: long ones stand round the head like drawn lines
                    streak.velocityScale = 0.008f;
                    streak.lengthScale = 1f;
                    continue;
                }
                bool mist = ps.name == "Mist";
                bool seen = mist && LR2RealFx.Blood && LR2RealFx.Mist && !LR2Dismember.ReducedBlood;
                int puffs = Mathf.RoundToInt((mist ? 9 : 8) * amount);
                main.maxParticles = Mathf.Max(1, puffs);
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)puffs) });
                main.startSize = seen ? new ParticleSystem.MinMaxCurve(0.09f, 0.22f) : mist ? new ParticleSystem.MinMaxCurve(0.05f, 0.13f) : new ParticleSystem.MinMaxCurve(0.025f, 0.07f);
                main.startSpeed = mist ? new ParticleSystem.MinMaxCurve(0.3f, 1.6f) : new ParticleSystem.MinMaxCurve(1.5f, 4.5f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.34f, 0.019f, 0.014f, mist ? 0.5f : 0.85f), new Color(0.19f, 0.010f, 0.007f, mist ? 0.34f : 0.6f));
                // the new wine red, but thin: nine dense puffs this near the lens close into a flat disc
                if (seen) main.startColor = new ParticleSystem.MinMaxGradient(LR2HitFx.Thinned(LR2HitFx.MistLight, 0.46f), LR2HitFx.Thinned(LR2HitFx.MistDeep, 0.30f));
                shape.angle = mist ? 26f : 18f;
            }
            Object.Destroy(burst, 2.5f);
        }

        public static void PlayFootstep(Vector3 position, SurfaceType surface, float intensity, bool localPlayer)
        {
            var lib = SurfaceLibrary.Instance;
            if (lib == null) return;
            if (LR2RealFx.Blood) { LR2BloodStains.Watch(); LR2HitFx.WarmBlood(); LR2HitFx.WarmPlume(); }
            LR2BlastScorch.Prewarm();
            var fx = lib.Get(surface);
            var set = fx.footstepSound.IsValid ? fx.footstepSound : lib.fallback.footstepSound;
            float vol = Mathf.Clamp01(intensity) * (localPlayer ? lib.localFootstepVolume : 1f);
            if (localPlayer)
            {
                bool ownSuit = !LR2World.Breathable;
                if (ownSuit) LR2Audio.BeginSuitOwn();
                try { LR2Audio.PlayAt(set, position, vol); }
                finally { if (ownSuit) LR2Audio.EndSuitOwn(); }
            }
            else LR2Audio.PlayFootstepOther(set, position, vol);   // B292
            FootstepParticles(position, surface, intensity);
        }

        // ------------------------------------------------------------------ B97 footstep dust and splashes
        // User 11-19 00:27: "add more particles, like footstep dust, or splash while raining".
        private static ParticleSystem _footDust;
        private static ParticleSystem.EmitParams _dustEmit;

        private static void FootstepParticles(Vector3 position, SurfaceType surface, float intensity)
        {
            if (!LR2Math.NearestEye(position, out Vector3 eye) || (position - eye).sqrMagnitude > 35f * 35f) return;
            var weather = LR2.World.WeatherSystem.Instance;
            if (weather != null && weather.Wetness > 0.25f && !LR2Audio.IsIndoors(position + Vector3.up * 0.4f))
            {
                weather.EmitFootSplash(position, intensity);
                return;
            }
            if (surface != SurfaceType.Dirt && surface != SurfaceType.Concrete && surface != SurfaceType.Default) return;
            if (_footDust == null) _footDust = CreateFootDust();
            if (_footDust == null) return;
            float air = LR2World.AirDensity;
            Color c = surface == SurfaceType.Dirt ? new Color(0.47f, 0.40f, 0.31f, 0.42f) : new Color(0.56f, 0.54f, 0.5f, 0.3f);
            // paving holds hardly any loose dust: a little when running, nothing to see at a walk (the draws stay as they were)
            if (LR2RealFx.Steps && surface != SurfaceType.Dirt) c.a = intensity > 0.85f ? 0.09f : 0f;
            int n = intensity > 0.85f ? 3 : 2;
            float arcUpMin = air < 0.2f ? 0.45f : 0.1f;
            float arcUpMax = air < 0.2f ? 1.05f : 0.32f;
            for (int i = 0; i < n; i++)
            {
                _dustEmit.position = position + new Vector3(Random.Range(-0.12f, 0.12f), 0.05f, Random.Range(-0.12f, 0.12f));
                _dustEmit.velocity = new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(arcUpMin, arcUpMax), Random.Range(-0.35f, 0.35f)) * (0.6f + intensity);
                _dustEmit.startSize = Random.Range(0.16f, 0.32f) * (0.7f + 0.5f * intensity);
                _dustEmit.startLifetime = Random.Range(0.7f, 1.2f);
                _dustEmit.startColor = c;
                _dustEmit.rotation = Random.Range(0f, 360f);
                _footDust.Emit(_dustEmit, 1);
            }
        }

        private static ParticleSystem CreateFootDust()
        {
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.smoke == null) return null;
            var go = new GameObject("[LR2 Foot Dust]");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 320;
            main.gravityModifier = LR2World.DustGravityModifier(-0.01f);
            var em = ps.emission;
            em.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.8f)));
            var lv = ps.limitVelocityOverLifetime;
            lv.enabled = LR2World.AirDensity > 0.005f;
            lv.drag = 2.5f * LR2World.AirDensity;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            LR2FxLibrary.ApplyFlipbook(ps, lib.smokeTiles);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = lib.smoke;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        // ------------------------------------------------------------------ B254 damage with depth

        private const float CloseHits = 0.15f;      // m between hits that weaken the same spot
        private const int HitsToBreak = 4;          // so many holes there plus one more hit, and the face breaks off
        private const float MaxSpallGrowth = 1.4f;
        private const float TrueCloseHits = 0.09f, TrueSpall = 0.46f;     // with the true sizes: a tighter group, a patch of about 30 cm

        private static void PlaceHole(SurfaceFx fx, SurfaceType surface, Vector3 point, Vector3 normal, bool exitHole, SurfaceLibrary lib, Transform hitTarget)
        {
            LR2ParticleLightSync.Ensure();                                // the hole shader reads the sun's direction from it
            // with the true sizes several hits stay several small holes; one patch over them read as a pale lump
            if (!LR2RealFx.Holes && lib.spallMaterial != null && (surface == SurfaceType.Concrete || surface == SurfaceType.Default) && BreakFace(point, normal, lib, hitTarget)) return;
            Vector2 range = LR2RealFx.Holes ? TrueSize(surface, fx.holeSize) : fx.holeSize;
            float size = Mark(range.x, range.y) * (exitHole ? 1.35f : 1f);
            if (surface == SurfaceType.Glass)
            {
                CrackGlass(point, normal, size, lib, hitTarget);
                return;
            }
            float roll = fx.holeKeepsGrain ? (Mark(0f, 1f) < 0.5f ? 0f : 180f) + Mark(-4f, 4f) : Mark(0f, 360f);
            PlaceDecal(LR2RealFx.Holes && (surface == SurfaceType.Concrete || surface == SurfaceType.Default) ? LR2WallDamageLook.Fresh(fx.holeMaterial) : fx.holeMaterial, point, normal, size, SurfaceDecalPolicy.Depth(surface), lib, hitTarget, 1, roll);
        }

        /// <summary>Width of the decal of one hit (m). The pictures hold a hole of 1 to 2 cm in a crater of 5 to 10 cm at these
        /// widths (the library's are three times as large: each hit read as a 30 cm rosette).</summary>
        private static Vector2 TrueSize(SurfaceType s, Vector2 library)
        {
            switch (s)
            {
                case SurfaceType.Concrete:
                case SurfaceType.Default: return new Vector2(0.15f, 0.20f);
                case SurfaceType.Metal: return new Vector2(0.09f, 0.11f);
                case SurfaceType.Plastic: return new Vector2(0.07f, 0.09f);
                case SurfaceType.Wood: return new Vector2(0.12f, 0.15f);
                case SurfaceType.Dirt: return new Vector2(0.18f, 0.24f);
                case SurfaceType.Glass: return new Vector2(0.24f, 0.34f);
                default: return library * 0.4f;
            }
        }

        // Cracked glass: decals are drawn into solid surfaces only, so the cracks are quads a few millimetres in front of the pane.
        private struct GlassCrack { public GameObject go; public Transform target; public float until; }
        private const int MaxCracks = 24;
        private static readonly List<GlassCrack> Cracks = new List<GlassCrack>(MaxCracks);
        private static int _nextCrack;
        private static readonly Mesh[] CrackMeshes = new Mesh[4];

        private static void CrackGlass(Vector3 point, Vector3 normal, float size, SurfaceLibrary lib, Transform target)
        {
            if (lib.glassCrackMaterial == null || normal.sqrMagnitude < 0.01f) return;
            EnsureDecalRoot();
            GlassCrack c;
            int slot;
            if (Cracks.Count < MaxCracks)
            {
                c = default;
                slot = Cracks.Count;
                Cracks.Add(c);
            }
            else
            {
                slot = _nextCrack = (_nextCrack + 1) % MaxCracks;
                c = Cracks[slot];
            }
            if (c.go == null)
            {
                c.go = new GameObject("GlassCrack");
                c.go.transform.SetParent(_decalRoot, false);
                c.go.AddComponent<MeshFilter>();
                var r = c.go.AddComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            c.go.GetComponent<MeshFilter>().sharedMesh = CrackMesh(MarkPick(4));
            c.go.GetComponent<MeshRenderer>().sharedMaterial = lib.glassCrackMaterial;
            c.go.transform.SetPositionAndRotation(point + normal * 0.003f,
                Quaternion.LookRotation(normal, Mathf.Abs(normal.y) > 0.9f ? Vector3.forward : Vector3.up) * Quaternion.Euler(0f, 0f, Mark(0f, 360f)));
            c.go.transform.localScale = Vector3.one * size;
            c.go.SetActive(true);
            c.target = target;
            c.until = Time.time + lib.holeLifetime;
            Cracks[slot] = c;
        }

        /// <summary>A quad that looks along +z, with one of the four pictures of the atlas.</summary>
        private static Mesh CrackMesh(int k)
        {
            if (CrackMeshes[k] != null) return CrackMeshes[k];
            float u = (k & 1) * 0.5f, v = (k >> 1) * 0.5f;
            var m = new Mesh { name = "GlassCrack" + k, hideFlags = HideFlags.HideAndDontSave };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) };
            m.uv = new[] { new Vector2(u, v), new Vector2(u + 0.5f, v), new Vector2(u + 0.5f, v + 0.5f), new Vector2(u, v + 0.5f) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateNormals();
            m.RecalculateTangents();
            return CrackMeshes[k] = m;
        }

        private static void TickCracks(float now)
        {
            for (int i = 0; i < Cracks.Count; i++)
            {
                var c = Cracks[i];
                if (c.go == null || !c.go.activeSelf) continue;
                if (now > c.until || c.target == null || !c.target.gameObject.activeInHierarchy) c.go.SetActive(false);
            }
        }

        /// <summary>Several hits close together break the face of a concrete wall: the single holes become one big broken patch,
        /// which grows a little with every further hit. Returns true when the hit is drawn by the patch.</summary>
        private static bool BreakFace(Vector3 point, Vector3 normal, SurfaceLibrary lib, Transform hitTarget)
        {
            int near = 0;
            Vector3 sum = point;
            for (int i = 0; i < Slots.Count; i++)
            {
                var slot = Slots[i];
                if (!slot.active || slot.kind == 0 || slot.projector == null) continue;
                var t = slot.projector.transform;
                if (Vector3.Dot(t.forward, normal) > -0.95f) continue;
                float d = Vector3.Distance(t.position, point);
                if (slot.kind == 2)
                {
                    float crater = slot.projector.size.x * 0.23f;         // the broken part is about half as wide as the picture
                    if (d > crater * 0.8f) continue;                      // at its edge: a hole of its own
                    slot.hits = (byte)Mathf.Min(250, slot.hits + 1);
                    slot.spawnTime = Time.time;
                    slot.projector.fadeFactor = 1f;
                    float size = Mathf.Min(slot.baseSize * MaxSpallGrowth, slot.projector.size.x * 1.03f);
                    slot.projector.size = new Vector3(size, size, slot.projector.size.z);
                    Slots[i] = slot;
                    return true;
                }
                if (d > (LR2RealFx.Holes ? TrueCloseHits : CloseHits)) continue;
                near++;
                sum += t.position;
            }
            if (near < HitsToBreak) return false;
            for (int i = 0; i < Slots.Count; i++)
            {
                var slot = Slots[i];
                if (!slot.active || slot.kind != 1 || slot.projector == null) continue;
                var t = slot.projector.transform;
                if (Vector3.Dot(t.forward, normal) > -0.95f || Vector3.Distance(t.position, point) > (LR2RealFx.Holes ? TrueCloseHits : CloseHits)) continue;
                Release(ref slot);
                Slots[i] = slot;
            }
            Vector3 middle = sum / (near + 1);
            middle -= normal * Vector3.Dot(middle - point, normal);       // on the wall, at the depth of the last hit
            PlaceDecal(lib.spallMaterial, middle, normal, (LR2RealFx.Holes ? TrueSpall : lib.spallSize) * Mark(0.85f, 1.1f), 0.18f, lib, hitTarget, 2, Mark(0f, 360f));
            return true;
        }

        private static void Release(ref DecalSlot slot)
        {
            if (slot.projector != null) slot.projector.gameObject.SetActive(false);
            slot.active = false;
            slot.target = null;
            slot.hadTarget = false;
        }

        private static void EnsureDecalRoot()
        {
            if (_decalRoot != null) return;
            var rootGo = new GameObject("[LR2 Decals]");
            rootGo.AddComponent<DecalUpdater>();
            _decalRoot = rootGo.transform;
            Slots.Clear();
            _nextDecal = 0;
            Cracks.Clear();
            _nextCrack = 0;
        }

        /// <summary>
        /// A projector that is still off. Everything is set while it is off and it is switched on once (B236): an active projector
        /// without a material logs a warning with its stack trace, and it registers again for every value that changes.
        /// </summary>
        private static DecalProjector NewProjector()
        {
            var go = new GameObject("Decal");
            go.SetActive(false);
            go.transform.SetParent(_decalRoot, false);
            return go.AddComponent<DecalProjector>();
        }

        private static void PlaceDecal(Material material, Vector3 point, Vector3 normal, float size, float depth, SurfaceLibrary lib, Transform hitTarget = null,
            byte kind = 0, float roll = -1f, int tile = -1)
        {
            EnsureDecalRoot();
            if (hitTarget == null && normal.sqrMagnitude > 0.01f &&
                Physics.Raycast(point + normal * 0.08f, -normal, out var surfaceHit, 0.22f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                hitTarget = surfaceHit.transform;
            }

            DecalProjector projector;
            int slotIndex;
            if (Slots.Count < (LR2WeaponFxSettings.Enabled ? Mathf.Max(lib.maxDecals, lib.maxHoles) : lib.maxDecals))
            {
                projector = NewProjector();
                Slots.Add(default);
                slotIndex = Slots.Count - 1;
                _nextDecal = slotIndex;
            }
            else
            {
                _nextDecal = (_nextDecal + 1) % Slots.Count;
                slotIndex = _nextDecal;
                projector = Slots[slotIndex].projector;
                if (projector == null) projector = NewProjector();
            }
            projector.gameObject.SetActive(false);

            Vector3 worldPos = point + normal * 0.02f;
            Quaternion worldRot = Quaternion.LookRotation(-normal, Mathf.Abs(normal.y) > 0.9f ? Vector3.forward : Vector3.up) *
                                  Quaternion.Euler(0f, 0f, kind == 0 ? Mark(0f, 360f) : roll);
            var t = projector.transform;
            t.SetPositionAndRotation(worldPos, worldRot);

            projector.material = material;
            // The picture of a round thing (a pipe in a box collider) lies behind the point of the hit, so a hole reaches further in.
            // Its shader leaves out faces that look another way; a flat decal has no such check and stays shallow.
            projector.size = new Vector3(size, size, kind == 0 ? depth : 0.40f);
            projector.pivot = new Vector3(0f, 0f, kind == 0 ? 0f : 0.14f);
            projector.drawDistance = 60f;
            projector.fadeScale = 0.9f;
            // Only takes effect if decal layers are turned on in the HDRP asset (they are off; see SurfaceDecalPolicy.Depth).
            projector.startAngleFade = 55f;
            projector.endAngleFade = 82f;
            projector.fadeFactor = 1f;
            if (tile >= 0)
            {
                projector.uvScale = new Vector2(0.5f, 0.5f);
                projector.uvBias = new Vector2((tile & 1) * 0.5f, (tile >> 1) * 0.5f);
            }
            else if (kind == 0)
            {
                projector.uvScale = Vector2.one;
                projector.uvBias = Vector2.zero;
            }
            else
            {
                int hit = MarkPick(4);                                     // one of the four hits of the atlas
                projector.uvScale = new Vector2(0.5f, 0.5f);
                projector.uvBias = new Vector2((hit & 1) * 0.5f, (hit >> 1) * 0.5f);
            }
            projector.gameObject.SetActive(true);

            var slot = new DecalSlot
            {
                projector = projector,
                target = hitTarget,
                hadTarget = hitTarget != null,
                localPos = hitTarget != null ? hitTarget.InverseTransformPoint(worldPos) : Vector3.zero,
                localRot = hitTarget != null ? Quaternion.Inverse(hitTarget.rotation) * worldRot : Quaternion.identity,
                lastTargetPos = hitTarget != null ? hitTarget.position : Vector3.zero,
                lastTargetRot = hitTarget != null ? hitTarget.rotation : Quaternion.identity,
                spawnTime = Time.time,
                lifetime = kind == 0 ? lib.decalLifetime : lib.holeLifetime,
                active = true,
                kind = kind,
                hits = 1,
                baseSize = size
            };
            Slots[slotIndex] = slot;
        }

        /// <summary>A replay goes to another moment: the marks of what it showed until now go away.</summary>
        public static void ClearMarks()
        {
            for (int i = 0; i < Slots.Count; i++)
            {
                var slot = Slots[i];
                if (!slot.active) continue;
                Release(ref slot);
                Slots[i] = slot;
            }
            foreach (var c in Cracks) if (c.go != null) c.go.SetActive(false);
            LR2BloodStains.ClearPools();
        }

        /// <summary>B324: a wall opened under these marks: the bullet-hole decals within <paramref name="radius"/> go away.</summary>
        public static int ClearDecalsNear(Vector3 point, float radius) => ClearDecalsNear(point, radius, Vector3.zero, 0f);

        /// <summary>
        /// With a plane normal: the distance is measured in the plane, and marks up to <paramref name="halfDepth"/> in front of or
        /// behind it count too (both faces of a wall, B324 review).
        /// </summary>
        public static int ClearDecalsNear(Vector3 point, float radius, Vector3 planeNormal, float halfDepth)
        {
            int n = 0;
            float r2 = radius * radius;
            bool plane = planeNormal.sqrMagnitude > 0.5f;
            for (int i = 0; i < Slots.Count; i++)
            {
                var slot = Slots[i];
                if (!slot.active || slot.projector == null) continue;
                Vector3 d = slot.projector.transform.position - point;
                if (plane)
                {
                    float along = Vector3.Dot(d, planeNormal);
                    if (Mathf.Abs(along) > halfDepth) continue;
                    d -= planeNormal * along;
                }
                if (d.sqrMagnitude > r2) continue;
                slot.projector.gameObject.SetActive(false);
                slot.active = false;
                slot.target = null;
                slot.hadTarget = false;
                Slots[i] = slot;
                n++;
            }
            return n;
        }

        private static void TickDecals()
        {
            float now = Time.time;
            if (Cracks.Count > 0) TickCracks(now);
            for (int i = 0; i < Slots.Count; i++)
            {
                var slot = Slots[i];
                if (!slot.active) continue;
                if (slot.projector == null)
                {
                    slot.active = false;
                    slot.target = null;
                    slot.hadTarget = false;
                    Slots[i] = slot;
                    continue;
                }

                if (slot.hadTarget)
                {
                    if (slot.target == null || !slot.target.gameObject.activeInHierarchy)
                    {
                        slot.projector.gameObject.SetActive(false);
                        slot.active = false;
                        slot.target = null;
                        slot.hadTarget = false;
                        Slots[i] = slot;
                        continue;
                    }

                    Vector3 targetPos = slot.target.position;
                    Quaternion targetRot = slot.target.rotation;
                    if (targetPos != slot.lastTargetPos || targetRot != slot.lastTargetRot)
                    {
                        slot.projector.transform.SetPositionAndRotation(
                            slot.target.TransformPoint(slot.localPos),
                            targetRot * slot.localRot);
                        slot.lastTargetPos = targetPos;
                        slot.lastTargetRot = targetRot;
                        Slots[i] = slot;
                    }
                }

                if (slot.lifetime > 0f)
                {
                    float age = now - slot.spawnTime;
                    if (age >= slot.lifetime)
                    {
                        slot.projector.gameObject.SetActive(false);
                        slot.active = false;
                        slot.target = null;
                        slot.hadTarget = false;
                        Slots[i] = slot;
                    }
                    else if (age >= slot.lifetime - 2f)
                    {
                        slot.projector.fadeFactor = Mathf.Clamp01((slot.lifetime - age) / 2f);
                    }
                }
            }
        }

        /// <summary>B216/B220: hides and recycles decals bound to or intersecting a shattering prop.</summary>
        public static void ClearDecalsUnder(Transform root, Bounds worldBounds)
        {
            worldBounds.Expand(0.36f);
            for (int i = 0; i < Cracks.Count; i++)
            {
                var c = Cracks[i];
                if (c.go != null && c.go.activeSelf && (worldBounds.Contains(c.go.transform.position) || (root != null && c.target != null && c.target.IsChildOf(root)))) c.go.SetActive(false);
            }
            for (int i = 0; i < Slots.Count; i++)
            {
                var slot = Slots[i];
                if (!slot.active || slot.projector == null) continue;
                bool matchTarget = root != null && slot.target != null && (slot.target == root || slot.target.IsChildOf(root));
                if (!matchTarget && !worldBounds.Contains(slot.projector.transform.position)) continue;

                slot.projector.gameObject.SetActive(false);
                slot.active = false;
                slot.target = null;
                slot.hadTarget = false;
                Slots[i] = slot;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Slots.Clear();
            _nextDecal = 0;
            Cracks.Clear();
            _nextCrack = 0;
            _decalRoot = null;
            _lastImpactSoundTime = 0f;
            _footDust = null;
            _marks = new System.Random(4153);
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= LR2WallDamageLook.OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += LR2WallDamageLook.OnSceneLoaded;
        }
    }
}
