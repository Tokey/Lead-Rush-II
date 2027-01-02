using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// B350 (user 12-20: "How can the tracers be more like bf6? And be more realistic? Also more hit particles, realism and like bf6
    /// too"). The hits of the weapon effects v2 (B254, built by LR2BulletHoleBuilder), changed on each pooled copy the first time it
    /// is used, the way the big shooters show a hit:
    /// <list type="bullet">
    /// <item>A far hit is drawn larger: as it is at 8 m, twice as big at 34 m, at most 2.3 times. A miss at range still shows where
    /// it went.</item>
    /// <item>Broken pieces and sparks strike the ground and bounce instead of falling through it, then lie a moment before they go.
    /// Steel throws more sparks, and they live longer.</item>
    /// <item>Concrete, dirt and wood leave a cloud of dust that hangs for two to four seconds and drifts with the wind. q147 pictures:
    /// the B254 dust was a few centimetres across and as pale as the ground, so at 6 m a hit showed little more than its hole and at
    /// 22 m nothing after the first frame. Now every hit throws its own puffs (<see cref="Puffs"/>): a dense burst a quarter to half
    /// a metre across that swells to well over a metre, in the colour of the surface and lit by the sun and the sky, plus a column
    /// of earth thrown up from dirt. Exit holes throw less.</item>
    /// <item>Stone and steel flash where the round strikes (drawn by the tracers, <see cref="LR2TracerFx.HitFlash"/>).</item>
    /// <item>A body hit: the mist was flat red paint that glowed in the dark (an unlit material); it is now lit by the sun and the
    /// sky like the dust, darker and thinner, and the drops fall and stop on the ground.</item>
    /// </list>
    /// Scripted runs keep the B254 hits unless <c>-lr2HitsV3</c> is set; <c>-lr2OldHits</c> turns this off in play.
    /// </summary>
    public static partial class LR2HitFx
    {
        // B387 (user 12-23: "the hit particle have way too much after effect, they look cool, just make them finer (thinner) ... so
        // aiming feels sharp"): the same spray with as many pieces, each of them finer, and the dust thin and gone in about a second.
        private const float FinePiece = 0.62f, FineSpark = 0.6f, FineDust = 0.42f, FineMist = 0.42f;

        private static int _on = -1;
        private static readonly HashSet<GameObject> Ready = new HashSet<GameObject>();
        private static readonly List<ParticleSystem> Systems = new List<ParticleSystem>(12);
        // the "Cloud" child of each prepared copy, found once (a name read allocates)
        private static readonly Dictionary<GameObject, ParticleSystem> CloudOf = new Dictionary<GameObject, ParticleSystem>();
        private static readonly Dictionary<GameObject, ParticleSystem> JetOf = new Dictionary<GameObject, ParticleSystem>();
        // B351: the bouncing systems of each prepared copy, so a far hit can skip their collision
        private static readonly Dictionary<GameObject, List<ParticleSystem>> BouncersOf = new Dictionary<GameObject, List<ParticleSystem>>();
        /// <summary>Hits nearer than this have pieces that bounce; farther, the pieces are a pixel and fly without collision.</summary>
        public const float BounceRange = 35f;
        private static float _windSet = -1f;
        private static int _prepared, _hits, _puffs;
        private static ParticleSystem _cloud, _column;
        private static ParticleSystem.EmitParams _emit;
        private static float _lastScale = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _on = -1; Ready.Clear(); CloudOf.Clear(); JetOf.Clear(); BouncersOf.Clear(); BloodOf.Clear(); Lit.Clear(); s_jetLitTime = -10f; _prepared = _hits = _puffs = 0; _lastScale = 1f; _cloud = _column = null; _windSet = -1f; }

        public static bool Enabled
        {
            get
            {
                if (_on < 0)
                    _on = LR2WeaponFxSettings.Enabled && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2HitsV3"))
                          && !LR2RunFlags.HasFlag("-lr2OldHits") ? 1 : 0;
                return _on == 1;
            }
        }

        /// <summary>How long a hit stays in the pool before it is put away (its dust and pieces must be gone by then).</summary>
        public const float Lifetime = 2.6f;

        public static string Describe() => Enabled
            ? System.FormattableString.Invariant($"hits v3: {_hits} hits, {_prepared} copies changed, last size {_lastScale:0.00}, puffs {_puffs} ({(_cloud != null ? _cloud.particleCount : 0)} + {(_column != null ? _column.particleCount : 0)} in the air)")
            : "hits v3 off";

        /// <summary>B424: the hit goes through a thin sheet or a board (set round the call). No cloud of dust there: a small wisp of the
        /// thing's own colour that is gone in a third of a second, sparks off steel and flecks or splinters.</summary>
        internal static bool ThinSheet;

        private static void Wisp(GameObject burst, Vector3 point, Vector3 normal, SurfaceType surface, bool exitHole, float distance)
        {
            burst.transform.localScale = Vector3.one * (exitHole ? 0.6f : 0.4f);
            burst.GetComponentsInChildren(true, Systems);
            foreach (var ps in Systems)
                if (ps.gameObject.name == "Cloud" || ps.gameObject.name == "Jet") ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (surface == SurfaceType.Metal && !exitHole && distance < 120f)
            {
                LR2TracerFx.HitFlash(point + normal * 0.02f, 0.6f, 0.5f);
                if (LR2RealFx.Big) LR2TracerFx.HitSparks(point, normal, -normal, true);
            }
            if (distance > 90f) return;
            DustWorld();
            if (_cloud == null) _cloud = MakeDust("[LR2 Hit Dust]", -0.015f, 3.2f, 480);
            if (_cloud == null) return;
            Color c = surface == SurfaceType.Wood ? new Color(0.36f, 0.26f, 0.16f) : new Color(0.27f, 0.24f, 0.20f);
            for (int i = exitHole ? 3 : 1; i > 0; i--)
            {
                _emit.position = point + normal * 0.03f;
                _emit.velocity = (normal + Random.insideUnitSphere * 0.5f).normalized * Random.Range(0.3f, exitHole ? 1.4f : 0.7f);
                _emit.startSize = Random.Range(0.022f, 0.038f);      // the cloud system lets it grow four times
                _emit.startLifetime = Random.Range(0.2f, 0.32f);
                _emit.startColor = new Color(c.r, c.g, c.b, exitHole ? 0.6f : 0.4f);
                _emit.rotation = 0f;
                _cloud.Emit(_emit, 1);
                _puffs++;
            }
        }

        /// <summary>Called by <see cref="ImpactSystem"/> right after the burst was taken from the pool.</summary>
        public static void OnImpact(GameObject burst, Vector3 point, Vector3 normal, Vector3 direction, SurfaceType surface, bool exitHole, Transform struck = null)
        {
            if (burst == null) return;
            _hits++;
            Prepare(burst, surface);
            Vector3 eye = LR2ParticleLightSync.HasView ? LR2ParticleLightSync.ViewNear(point) : point;
            float distance = Vector3.Distance(eye, point);
            // q148: at 22 m the dust at 1.55 times still read faintly; now 1.6 times there, 2.4 at 40 m and beyond
            // B387: up to 1.6 times (was 2.5): a far hit must not cover the one who is aimed at
            // B420: at 30 m a hit must still read; near ones stay as fine as before
            float scale = LR2RealFx.Big ? Mathf.Clamp(1f + (distance - 10f) / 26f, 1f, 2.1f) : Mathf.Clamp(1f + (distance - 10f) / 45f, 1f, 1.6f);
            burst.transform.localScale = Vector3.one * scale;
            _lastScale = scale;
            if (BouncersOf.TryGetValue(burst, out var bouncers))
            {
                bool near = distance < BounceRange;
                foreach (var b in bouncers)
                {
                    if (b == null) continue;
                    var c = b.collision;
                    if (c.enabled != near) c.enabled = near;
                }
            }

            // the dust drifts with the wind (scaled by air density; falls in clean arcs in vacuum)
            float air = LR2World.AirDensity;
            Vector3 wind = new Vector3(LR2.World.WeatherSystem.Wind * 1.4f * air, 0.12f * air, 0f);
            if (CloudOf.TryGetValue(burst, out var ps) && ps != null)
            {
                var pm = ps.main;
                pm.gravityModifier = LR2World.DustGravityModifier(0f);
                var force = ps.forceOverLifetime;
                force.enabled = air > 0.005f;
                force.space = ParticleSystemSimulationSpace.World;
                force.x = new ParticleSystem.MinMaxCurve(wind.x * 0.6f, wind.x * 1.1f);
                force.y = new ParticleSystem.MinMaxCurve(wind.y * 0.5f, wind.y * 1.4f);
                force.z = new ParticleSystem.MinMaxCurve(-0.08f * air, 0.08f * air);
            }

            if (ThinSheet) { Wisp(burst, point, normal, surface, exitHole, distance); return; }
            Color dust = LR2WallDust.HitDust(struck, surface, point, DustOf(surface));
            Tint(burst, surface, dust);
            Puffs(point, normal, direction, surface, exitHole, scale, distance, dust);
            if (exitHole) return;
            // a round strikes stone or steel: a flash for a frame or two, larger when far so it reads
            bool steel = surface == SurfaceType.Metal;
            bool stone = surface == SurfaceType.Concrete || surface == SurfaceType.Default;
            if ((steel || stone) && distance < 120f)
                LR2TracerFx.HitFlash(point + normal * 0.03f, steel ? 1f : 0.55f, 0.65f * Mathf.Lerp(1f, LR2RealFx.Big ? 3f : 1.6f, Mathf.InverseLerp(8f, 50f, distance)));
            if ((steel || stone) && LR2RealFx.Big) LR2TracerFx.HitSparks(point, normal, direction, steel);
        }

        /// <summary>The colours of blood in the air: the thin haze and the thick core.</summary>
        internal static readonly Color MistLight = new Color(0.42f, 0.034f, 0.046f, 0.74f), MistDeep = new Color(0.30f, 0.020f, 0.032f, 0.58f),
            CoreLight = new Color(0.34f, 0.022f, 0.026f, 1f), CoreDeep = new Color(0.20f, 0.010f, 0.016f, 0.9f);

        internal static Color Thinned(Color c, float alpha) { c.a = alpha; return c; }

        /// <summary>A far hit throws a larger cloud, so that it is still seen: 1 to 5 m, 1.6 at 14 m, 2.4 from 45 m.</summary>
        public static float MistSize(Vector3 at)
        {
            if (!LR2RealFx.Blood || !LR2RealFx.Mist || !LR2ParticleLightSync.HasView) return 1f;
            float far = Vector3.Distance(LR2ParticleLightSync.ViewNear(at), at);
            return 1f + 0.6f * Mathf.InverseLerp(5f, 14f, far) + 0.8f * Mathf.InverseLerp(14f, 45f, far);
        }

        /// <summary>Called by <see cref="ImpactSystem.SpawnBlood"/> right after the burst was taken from the pool.</summary>
        public static void OnBlood(GameObject burst, float thickness = 1f)
        {
            if (burst == null) return;
            _hits++;
            var lib = LR2FxLibrary.Instance;
            var lit = lib != null ? lib.smokeLit : null;
            if (lit == null) return;                // not marked: tried again on the next hit (review)
            if (Ready.Count > 400) Forget();
            if (!Ready.Add(burst))
            {
                if (OwnBlood && BloodOf.TryGetValue(burst, out var again)) SetLight(again, burst.transform.position, thickness);     // the light where it is now
                return;
            }
            _prepared++;
            burst.GetComponentsInChildren(true, Systems);
            foreach (var ps in Systems)
            {
                string name = ps.gameObject.name;
                var main = ps.main;
                if (name == "Mist" || name == "Spray")
                {
                    ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = OwnBlood ? BloodMaterial(lit, false) : lit;
                    LR2FxLibrary.ApplyFlipbook(ps, lib.smokeLitTiles);
                    bool mist = name == "Mist";
                    // q148: lit, the mist read near black at 7 m in daylight; a little lighter
                    bool real = LR2RealFx.Blood;
                    main.startColor = real
                        // a dark, thin red haze for an instant: blood in the air is nearly black in the shade. 12-26 (trailer
                        // pictures): the lit smoke material draws twice the opacity, so 45 puffs closed into one flat bright red disc
                        ? new ParticleSystem.MinMaxGradient(new Color(0.30f, 0.015f, 0.011f, mist ? 0.46f : 0.80f), new Color(0.18f, 0.008f, 0.006f, mist ? 0.30f : 0.55f))
                        : new ParticleSystem.MinMaxGradient(new Color(0.58f, 0.05f, 0.04f, mist ? 0.36f : 0.6f), new Color(0.36f, 0.025f, 0.02f, mist ? 0.26f : 0.44f));
                    // a lit particle must not roll: the light would turn with it
                    main.startRotation = 0f;
                    bool seen = real && OwnBlood;
                    if (seen)
                        // 12-31: dark wine red, a thin wider haze round a denser core; its light is that of its place (LightAt)
                        main.startColor = mist ? new ParticleSystem.MinMaxGradient(MistLight, MistDeep) : new ParticleSystem.MinMaxGradient(CoreLight, CoreDeep);
                    main.startSize = Times(main.startSize, real ? FineMist * (seen ? mist ? 1.45f : 0.8f : mist ? 0.85f : 0.55f) : FineMist);
                    main.startLifetime = Times(main.startLifetime, seen ? mist ? 1.6f : 0.9f : real ? 0.5f : 0.7f);
                    if (real) MoreOf(ps, seen ? mist ? 0.6f : 1.3f : mist ? 0.7f : 1.2f);
                    if (seen) main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    var spin = ps.rotationOverLifetime;
                    spin.enabled = false;
                    // B430: with no air nothing hangs: the spray is gone in a moment (the drops fly on in clean arcs)
                    if (LR2World.AirDensity < 0.05f && LR2.World.LR2AirVolume.AirAt(burst.transform.position) < 0.05f)      // in a dome with air as on Earth
                    {
                        main.startLifetime = Times(main.startLifetime, 0.22f);
                        main.startSize = Times(main.startSize, mist ? 0.30f : 0.42f);
                        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.42f, 0.016f, 0.012f, mist ? 0.16f : 0.30f), new Color(0.24f, 0.009f, 0.007f, mist ? 0.10f : 0.20f));
                        MoreOf(ps, 0.30f);
                    }
                }
                else if (name == "Drops")
                {
                    Bounce(ps, 0.04f, 0.92f, 0.5f);
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f * DropTime, 1.2f * DropTime);
                    main.startSize = Times(main.startSize, LR2RealFx.Blood ? 0.5f : 0.75f);
                    if (LR2RealFx.Blood)
                    {
                        // many small drops, each on its own arc
                        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.32f, 0.012f, 0.009f, 1f), new Color(0.14f, 0.005f, 0.004f, 1f));
                        // drops, not drawn lines round the wound
                        if (ps.TryGetComponent(out ParticleSystemRenderer streak) && streak.renderMode == ParticleSystemRenderMode.Stretch)
                        {
                            streak.velocityScale = 0.012f;
                            streak.lengthScale = 1f;
                        }
                        main.startSpeed = Times(main.startSpeed, 0.85f);
                        MoreOf(ps, 2.2f);
                    }
                    if (OwnBlood && ps.TryGetComponent(out ParticleSystemRenderer round))
                    {
                        round.sharedMaterial = BloodMaterial(lit, true);
                        main.startColor = new ParticleSystem.MinMaxGradient(CoreLight, CoreDeep);
                        var sheet = ps.textureSheetAnimation;
                        sheet.enabled = false;
                    }
                }
            }
            if (OwnBlood)
            {
                var own = burst.GetComponentsInChildren<ParticleSystemRenderer>(true);
                BloodOf[burst] = own;
                SetLight(own, burst.transform.position, thickness);
            }
        }

        // ------------------------------------------------------------------ the dust of a hit

        /// <summary>Albedo and opacity of the dust each surface throws; alpha 0: none.</summary>
        private static Color DustOf(SurfaceType s)
        {
            switch (s)
            {
                case SurfaceType.Dirt: return new Color(0.56f, 0.46f, 0.34f, 0.85f);
                case SurfaceType.Wood: return new Color(0.74f, 0.64f, 0.50f, 0.55f);
                case SurfaceType.Metal: return new Color(0.62f, 0.62f, 0.62f, 0.3f);
                case SurfaceType.Glass: return new Color(0.86f, 0.88f, 0.9f, 0.3f);
                case SurfaceType.Plastic: return new Color(0.7f, 0.7f, 0.7f, 0.35f);
                case SurfaceType.Concrete:
                case SurfaceType.Default: return new Color(0.68f, 0.65f, 0.60f, 0.7f);
                default: return new Color(0f, 0f, 0f, 0f);
            }
        }

        /// <summary>The jet and the cloud of the burst itself take the colour of what was struck (the prefabs have one for all stone).</summary>
        private static void Tint(GameObject burst, SurfaceType surface, Color dust)
        {
            if (surface != SurfaceType.Concrete && surface != SurfaceType.Default) return;
            if (JetOf.TryGetValue(burst, out var jet) && jet != null)
            {
                var m = jet.main;
                m.startColor = new Color(dust.r * 1.04f, dust.g * 1.04f, dust.b * 1.04f, 0.36f);
            }
            if (CloudOf.TryGetValue(burst, out var cloud) && cloud != null)
            {
                var m = cloud.main;
                m.startColor = new Color(dust.r, dust.g, dust.b, 0.15f);
            }
        }

        private static void Puffs(Vector3 point, Vector3 normal, Vector3 direction, SurfaceType surface, bool exitHole, float scale, float distance, Color dust)
        {
            if (dust.a <= 0f || distance > 140f) return;
            DustWorld();
            if (_cloud == null) _cloud = MakeDust("[LR2 Hit Dust]", -0.015f, 3.2f, 480);
            if (_cloud == null) return;
            bool dirt = surface == SurfaceType.Dirt;
            if (dirt && _column == null) _column = MakeDust("[LR2 Hit Earth]", 0.55f, 1.2f, 320);

            Vector3 n = normal.sqrMagnitude > 0.01f ? normal.normalized : -direction;
            // the dust leaves the hole along the face and back toward the shooter, as the round tore it out
            Vector3 back = Vector3.Reflect(direction, n);
            float air = LR2World.AirDensity;
            float drift = LR2.World.WeatherSystem.Wind * 1.1f * air;
            if (Mathf.Abs(drift - _windSet) > 0.05f)
            {
                // the whole cloud drifts with the same wind; set only when it changed, so a gust does not jerk the old puffs
                var wind = _cloud.forceOverLifetime;
                wind.x = new ParticleSystem.MinMaxCurve(drift);
                var cm = _cloud.main;
                cm.gravityModifier = LR2World.DustGravityModifier(-0.015f);
                var clv = _cloud.limitVelocityOverLifetime;
                clv.enabled = air > 0.005f;
                clv.drag = 3.2f * air;
                _windSet = drift;
            }
            // far away a little denser, so it reads against ground of nearly its own colour
            float thick = Mathf.Lerp(1f, 1.25f, Mathf.InverseLerp(10f, 40f, distance));
            int count = exitHole ? 2 : Random.Range(3, 6);
            // a long burst into one place: the dust that hangs there already is enough, or the wall is not seen
            if (_cloud.particleCount > 24) count = Mathf.Max(1, count / 2);
            // B420: farther off more and larger puffs, or nothing is seen of the hit
            float reads = LR2RealFx.Big ? Mathf.InverseLerp(12f, 30f, distance) : 0f;
            if (reads > 0.5f) count += 3;
            for (int i = 0; i < count; i++)
            {
                Vector3 v = (n * Random.Range(0.6f, 1.2f) + back * Random.Range(0.2f, 0.7f) + Random.insideUnitSphere * 0.45f).normalized;
                _emit.position = point + n * 0.06f + Random.insideUnitSphere * 0.04f * scale;
                _emit.velocity = v * Random.Range(1.2f, 4.2f) * (i == 0 ? 1.6f : 1f);
                _emit.startSize = Random.Range(0.22f, 0.42f) * Mathf.Lerp(FineDust, 0.8f, reads) * scale * (exitHole ? 0.7f : 1f) * (i == 0 ? (LR2RealFx.HitDust ? 2.3f : 1.3f) : (LR2RealFx.HitDust ? 1.25f : 1f));
                _emit.startLifetime = Random.Range(0.55f, 1.15f);
                float shade = Random.Range(0.88f, 1.06f);
                float body = Random.Range(0.5f, 0.72f);
                if (LR2RealFx.HitDust) body *= 1.7f;       // the puff has to read at 10 m; it stays as short lived
                _emit.startColor = new Color(dust.r * shade, dust.g * shade, dust.b * shade, Mathf.Min(1f, dust.a * thick * body));
                _emit.rotation = 0f;
                _cloud.Emit(_emit, 1);
                _puffs++;
            }
            if (dirt && _column != null && !exitHole)
            {
                var earth = new Color(0.42f, 0.34f, 0.25f, 0.95f);
                for (int i = Random.Range(6, 10); i > 0; i--)
                {
                    Vector3 v = (n + Random.insideUnitSphere * 0.28f).normalized;
                    _emit.position = point + n * 0.04f + Random.insideUnitSphere * 0.03f * scale;
                    _emit.velocity = v * Random.Range(3.5f, 8f);
                    _emit.startSize = Random.Range(0.045f, 0.10f) * scale;
                    _emit.startLifetime = Random.Range(0.45f, 0.9f);
                    _emit.startColor = earth * Random.Range(0.85f, 1.1f);
                    _emit.rotation = 0f;
                    _column.Emit(_emit, 1);
                    _puffs++;
                }
            }
        }

        /// <summary>One world-space system for the dust of every hit: lit like the smoke of the guns (LR2/ParticleLit, which must not
        /// roll), a fixed picture of the sheet per puff, swelling as it slows and thins out.</summary>
        private static float s_dustAir = -1f;

        // the two dust clouds live across scenes: in another world's air they get that world's drag and weight
        private static void DustWorld()
        {
            float air = LR2World.AirDensity;
            if (air == s_dustAir) return;
            s_dustAir = air;
            _windSet = -1f;
            InAir(_cloud, -0.015f, 3.2f);
            InAir(_column, 0.55f, 1.2f);
        }

        private static void InAir(ParticleSystem ps, float gravity, float drag)
        {
            if (ps == null) return;
            ps.Clear();
            var main = ps.main;
            main.gravityModifier = LR2World.DustGravityModifier(gravity);
            var lv = ps.limitVelocityOverLifetime;
            lv.enabled = LR2World.AirDensity > 0.005f;
            lv.drag = drag * LR2World.AirDensity;
        }

        private static ParticleSystem MakeDust(string name, float gravity, float drag, int max)
        {
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.smokeLit == null) return null;
            // one kept from before a reset of the statics (it lives across scenes): use it again
            var kept = GameObject.Find(name);
            if (kept != null && kept.TryGetComponent(out ParticleSystem old)) { InAir(old, gravity, drag); return old; }
            var go = new GameObject(name);
            Object.DontDestroyOnLoad(go);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.gravityModifier = LR2World.DustGravityModifier(gravity);
            main.startRotation = 0f;
            var em = ps.emission;
            em.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.03f),
                    new GradientAlphaKey(LR2RealFx.HitDust ? 0.7f : 0.55f, 0.3f), new GradientAlphaKey(LR2RealFx.HitDust ? 0.3f : 0.22f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 12f), new Keyframe(0.1f, 2.1f, 5f, 2f), new Keyframe(1f, 4.2f, 1.4f, 0f)));
            var lv = ps.limitVelocityOverLifetime;
            lv.enabled = LR2World.AirDensity > 0.005f;
            lv.drag = drag * LR2World.AirDensity;
            var force = ps.forceOverLifetime;
            force.enabled = true;
            force.space = ParticleSystemSimulationSpace.World;
            force.x = new ParticleSystem.MinMaxCurve(0f);
            force.y = new ParticleSystem.MinMaxCurve(0f);
            force.z = new ParticleSystem.MinMaxCurve(0f);
            var sheet = ps.textureSheetAnimation;
            var tiles = lib.smokeLitTiles;
            if (tiles.x * tiles.y > 1)
            {
                sheet.enabled = true;
                sheet.mode = ParticleSystemAnimationMode.Grid;
                sheet.numTilesX = tiles.x;
                sheet.numTilesY = tiles.y;
                sheet.animation = ParticleSystemAnimationType.WholeSheet;
                // Unity 7 beta: a range in startFrame only ever gives the first pictures; a constant range over the life gives all
                sheet.startFrame = new ParticleSystem.MinMaxCurve(0f);
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = lib.smokeLit;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 0.6f;     // a puff right in front of the eye never covers more than this share of the screen
            return ps;
        }

        private static bool IsPiece(string name)
        {
            switch (name)
            {
                case "Chips": case "Lumps": case "Grit": case "Splinters": case "Bits": case "Clods": case "Flakes": case "Shards": return true;
                default: return false;
            }
        }

        /// <summary>Once per pooled copy: the changes stay with it for every later hit.</summary>
        private static void Prepare(GameObject burst, SurfaceType surface)
        {
            if (Ready.Count > 400) Forget();
            if (!Ready.Add(burst)) return;
            _prepared++;
            bool steel = surface == SurfaceType.Metal;
            burst.GetComponentsInChildren(true, Systems);
            foreach (var ps in Systems)
            {
                var main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                string name = ps.gameObject.name;
                if (name == "Sparks")
                {
                    Bounce(ps, 0.42f, 0.3f, 0.4f);
                    Keep(burst, ps);
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, steel ? 0.7f : 0.38f);
                    main.gravityModifier = 1.35f;
                    main.startSize = Times(main.startSize, FineSpark);
                    main.maxParticles = 64;
                    if (steel) MoreOf(ps, 1.7f);
                    if (LR2RealFx.ShortSparks && ps.TryGetComponent(out ParticleSystemRenderer line) && line.renderMode == ParticleSystemRenderMode.Stretch)
                    {
                        line.velocityScale = Mathf.Min(line.velocityScale, 0.006f);
                        line.lengthScale = Mathf.Min(line.lengthScale, 1.4f);
                    }
                    // wide off the face: a narrow fan back along the line of fire made an arrow head of the tracer's end
                    var fan = ps.shape;
                    if (LR2RealFx.Tracers && fan.enabled) fan.angle = 82f;
                    // off stone only short dull sparks: long bright ones from the point of the hit were the barbs
                    if (LR2RealFx.Tracers && !steel)
                    {
                        main.startSpeed = Times(main.startSpeed, 0.4f);
                        main.startSize = Times(main.startSize, 0.65f);
                    }
                }
                else if (IsPiece(name))
                {
                    // splinters and clods are light and dull; stone chips bounce a little more
                    bool stone = name == "Chips" || name == "Lumps" || name == "Grit" || name == "Shards";
                    Bounce(ps, stone ? 0.34f : 0.2f, stone ? 0.42f : 0.55f, 0.55f);
                    Keep(burst, ps);
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.8f);
                    // q147 made them a third larger; B387: finer again, the fine grit in greater number
                    main.startSize = Times(main.startSize, LR2RealFx.HitDust ? FinePiece * 1.2f : FinePiece);
                    if (name == "Grit" || name == "Bits") MoreOf(ps, 1.6f);
                }
                else if (name == "Cloud")
                {
                    CloudOf[burst] = ps;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.3f);
                    main.startSize = Times(main.startSize, 0.6f);
                    main.gravityModifier = 0f;
                    main.maxParticles = 24;
                    var size = ps.sizeOverLifetime;
                    size.enabled = true;
                    // grows fast while it is thrown, then slowly as it hangs
                    size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 9f), new Keyframe(0.12f, 2.2f, 3f, 1.5f),
                        new Keyframe(1f, 4f, 0.9f, 0f)));
                    var col = ps.colorOverLifetime;
                    col.enabled = true;
                    var g = new Gradient();
                    g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                        new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.04f), new GradientAlphaKey(0.62f, 0.3f), new GradientAlphaKey(0.3f, 0.65f), new GradientAlphaKey(0f, 1f) });
                    col.color = g;
                }
                else if (name == "Jet")
                {
                    JetOf[burst] = ps;
                    // the fast jet thins out sooner than the cloud, but not in a blink
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.65f);
                    main.startSize = Times(main.startSize, 0.6f);
                }
            }
        }

        private static void Forget()
        {
            Ready.RemoveWhere(g => g == null);      // copies of a map that was left
            var gone = new List<GameObject>();
            foreach (var kv in CloudOf) if (kv.Key == null) gone.Add(kv.Key);
            foreach (var g in gone) { CloudOf.Remove(g); JetOf.Remove(g); }
            gone.Clear();
            foreach (var kv in BouncersOf) if (kv.Key == null) gone.Add(kv.Key);
            foreach (var g in gone) BouncersOf.Remove(g);
            gone.Clear();
            foreach (var kv in BloodOf) if (kv.Key == null) gone.Add(kv.Key);
            foreach (var g in gone) BloodOf.Remove(g);
        }

        private static void Keep(GameObject burst, ParticleSystem ps)
        {
            if (!BouncersOf.TryGetValue(burst, out var list)) BouncersOf[burst] = list = new List<ParticleSystem>(4);
            list.Add(ps);
        }

        private static ParticleSystem.MinMaxCurve Times(ParticleSystem.MinMaxCurve c, float k)
        {
            switch (c.mode)
            {
                case ParticleSystemCurveMode.Constant: c.constant *= k; break;
                case ParticleSystemCurveMode.TwoConstants: c.constantMin *= k; c.constantMax *= k; break;
                default: c.curveMultiplier *= k; break;
            }
            return c;
        }

        private static void Bounce(ParticleSystem ps, float bounce, float dampen, float radius)
        {
            var c = ps.collision;
            c.enabled = true;
            c.type = ParticleSystemCollisionType.World;
            c.mode = ParticleSystemCollisionMode.Collision3D;
            // B351 (q153): at Medium (a coarse cache) 15 of 15 to 18 of 21 pieces near a hit on the ground went through it; High
            // casts a ray for each particle. Far hits turn the collision off (BounceRange), so the rays stay near the player.
            c.quality = ParticleSystemCollisionQuality.High;
            c.collidesWith = LR2Layers.EnvironmentMask;
            c.enableDynamicColliders = false;
            c.bounce = new ParticleSystem.MinMaxCurve(bounce * 0.7f, bounce * 1.3f);
            c.dampen = new ParticleSystem.MinMaxCurve(dampen * 0.8f, dampen * 1.2f);
            c.lifetimeLoss = 0f;
            c.radiusScale = radius;
            c.maxCollisionShapes = 32;
            c.sendCollisionMessages = false;
        }

        private static void MoreOf(ParticleSystem ps, float k)
        {
            var em = ps.emission;
            if (em.burstCount == 0) return;
            var b = em.GetBurst(0);
            // 12-31: for a burst of one number Unity gives minCount 0, so these bursts have between no and k times as many pieces. The blood
            // no longer comes this way (LR2HitFx.Plume); the wall hits keep the look that was judged
            short lo = (short)Mathf.RoundToInt(b.minCount * k), hi = (short)Mathf.RoundToInt(b.maxCount * k);
            b.count = new ParticleSystem.MinMaxCurve(lo, hi);
            em.SetBurst(0, b);
            var main = ps.main;
            main.maxParticles = Mathf.Max(main.maxParticles, hi + 4);
        }
    }
}
