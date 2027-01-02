using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B296 (user 12-18: "the fire and explosion effect should be changed with something realistic. they dont look real at
    /// all."): what a blast looks like. Until 12-18 a hand grenade was a film fireball: three copies of the particle pack's
    /// explosion on top of each other, a "towering central roaring fireball mushroom", a fiery ring on the ground, a pressure
    /// bubble and a fire that burnt on in the crater. A fragmentation grenade has no fuel to burn: it is high explosive in a
    /// steel body. What one sees is a flash that lasts a frame or two, a grey-brown burst of smoke and dust that leaves at
    /// tens of metres a second and stands still within a tenth of a second, a ring of dust along the ground, dirt and sparks
    /// thrown up, and thin smoke that hangs and drifts for some seconds.
    /// <list type="bullet">
    /// <item><see cref="Frag"/>: that, for grenades.</item>
    /// <item><see cref="Fuel"/>: a gas cylinder or a fuel drum does burn: a ball of flame that rolls up for about a second
    /// and turns into black smoke, with the same dust and sparks.</item>
    /// </list>
    /// One set of particle systems for the whole scene, in world space, every particle sent by hand with its own speed, life,
    /// size and colour (as <see cref="LR2GunSmoke"/> does). The speed of smoke and dust falls like 1 / (1 + K t), the way a
    /// puff slows under drag that grows with the square of its speed; their size follows the distance covered. No
    /// UnityEngine.Random: a hash of a running number. Live play only; automated runs keep the old effect
    /// (<c>-lr2BlastV2</c> turns this on there, <c>-lr2BlastOld</c> gives the old one everywhere).
    /// </summary>
    public static partial class LR2Blast
    {
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2BlastOld") &&
                                                    (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2BlastV2"));
        private static bool? s_enabled;

        // hud18 pictures: with 30 the burst of a grenade flew 5 to 9 m and stood in the sky as single puffs. A puff of a blast
        // has lost nine tenths of its speed after a tenth of a second and stands within 2 m.
        private const float SmokeDrag = 220f, DustDrag = 60f, FireDrag = 10f;

        private static GameObject s_root;
        private static ParticleSystem s_smoke, s_dust, s_clods, s_sparks, s_flash, s_fire, s_soot, s_fragFlash, s_fragFire, s_plume, s_veins, s_heart, s_folds;
        // the brightened copies: made once and kept, a new map uses them again
        private static Material s_flashBright, s_fireBright, s_heartBright;
        private static uint s_seq = 1u;

        /// <summary>Blasts drawn so far and particles in the air (checks).</summary>
        public static int Count { get; private set; }
        public static int Alive => N(s_soot) + N(s_smoke) + N(s_dust) + N(s_clods) + N(s_sparks) + N(s_flash) + N(s_fire) + N(s_fragFlash) + N(s_fragFire) + N(s_plume) + N(s_veins) + N(s_heart) + N(s_folds);
        private static int N(ParticleSystem ps) => ps != null ? ps.particleCount : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_enabled = null; s_root = null; s_seq = 1u; Count = 0;
            s_smoke = s_dust = s_clods = s_sparks = s_flash = s_fire = s_soot = s_fragFlash = s_fragFire = s_plume = s_veins = s_heart = s_folds = null;
            s_flashBright = s_fireBright = s_heartBright = null;
            ResetGrit();
            s_sim = null; s_cards = null;
            ArmWarm();
            if (Enabled && Grit) LR2BlastTex.Begin();       // B420: the pictures are baked from the start of the game on
            if (Enabled && Grit && Sim) LR2BlastSheets.Arm();       // B420: the simulated sheets load with the first scene
        }

        private static bool Ensure()
        {
            if (s_root != null) return true;
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.smokeLit == null) return false;
            LR2ParticleLightSync.Ensure();
            s_root = new GameObject("Blast FX");
            if (LR2RunFlags.HasFlag("-lr2BlastPerf")) s_root.AddComponent<Gauge>();
            s_smoke = Lit(lib, "Smoke", 320, SmokeDrag, 2.2f, 0.9f, 0.05f, false, 2960001u);
            s_dust = Lit(lib, "Dust", 240, DustDrag, 2.6f, 0.7f, 0.01f, false, 2960002u);
            s_soot = Soot(lib, 2960007u);
            s_clods = Lit(lib, "Dirt", 160, 0f, 0f, 0f, 0f, true, 2960003u);
            if (lib.embers != null) s_sparks = Glow(lib.embers, "Sparks", 220, true, 2960004u, Vector2Int.one);
            if (lib.fireGlow != null) s_flash = Glow(lib.fireGlow, "Flash", 40, false, 2960005u, Vector2Int.one);
            if (lib.fire != null) s_fire = Glow(lib.fire, "Flame", 120, false, 2960006u, lib.fireTiles);
            // hud31: the grenade's own flash and flame, brighter than the fuel drums' (their materials are shared)
            if (lib.fireGlow != null) s_fragFlash = Glow(Brighter(ref s_flashBright, lib.fireGlow, 2.4f), "Frag Flash", 60, false, 2960008u, Vector2Int.one);
            // the torn ball is weaker than the old one was: at 1.8 every flame clipped to one yellow and the cloud had no folds
            if (lib.fire != null) s_fragFire = Glow(Brighter(ref s_fireBright, lib.fire, LR2RealFx.Blast ? 1.5f : 1.8f), "Frag Flame", 220, false, 2960009u, lib.fireTiles, true);
            if (LR2RealFx.Blast)
            {
                // earth thrown up: it leaves fast, the air stops it and it sinks back
                s_plume = Lit(lib, "Plume", 220, 9f, 2.4f, 1.1f, -0.55f, false, 2960010u);
                s_veins = Veins(lib, 2960011u);
                // the white-hot heart of the ball: the flame pictures again, much brighter
                // black folds of soot that are there from the first frame, drawn over the flame
                s_folds = Folds(lib, 2960013u);
                if (lib.fire != null) s_heart = Glow(Brighter(ref s_heartBright, lib.fire, 6f), "Frag Heart", 80, false, 2960012u, lib.fireTiles, true);
            }
            return true;
        }

        /// <summary>Checks (pair shots, frozen time): hides or shows the drawn particles of every system whose name holds
        /// <paramref name="part"/> ("" = all of them).</summary>
        public static void DebugHide(string part, bool hide)
        {
            if (part == "Cards") { s_noCards = hide; return; }
            if (s_root == null) return;
            foreach (var r in s_root.GetComponentsInChildren<ParticleSystemRenderer>(true))
                if (part.Length == 0 || r.name.Contains(part)) r.enabled = !hide;
        }

        private static bool s_noCards;

        private static Material Brighter(ref Material kept, Material m, float k)
        {
            if (kept != null) return kept;
            var c = new Material(m) { name = m.name + " (grenade)", hideFlags = HideFlags.DontSave };
            if (c.HasProperty("_Intensity")) c.SetFloat("_Intensity", m.GetFloat("_Intensity") * k);
            return kept = c;
        }

        /// <summary>Lit smoke. <paramref name="clod"/>: small dense bits that fly a curve under gravity and land.</summary>
        private static ParticleSystem Lit(LR2FxLibrary lib, string name, int most, float drag, float grow, float spread, float lift, bool clod, uint seed)
        {
            var ps = New(name, most, seed);
            var main = ps.main;
            main.gravityModifier = clod ? 1f : 0f;
            if (!clod)
            {
                float air = LR2World.AirDensity;
                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, DragCurve(drag * Mathf.Max(0.05f, air)));
                // hot gas keeps rising a little once the burst has stopped (needs air buoyancy)
                var force = ps.forceOverLifetime;
                force.enabled = true;
                force.space = ParticleSystemSimulationSpace.World;
                force.y = new ParticleSystem.MinMaxCurve(lift * 6f * air);
                var noise = ps.noise;
                noise.enabled = true;
                noise.damping = true;
                noise.quality = ParticleSystemNoiseQuality.Medium;
                noise.strength = new ParticleSystem.MinMaxCurve(0.9f * Mathf.Lerp(0.15f, 1f, air), new AnimationCurve(new Keyframe(0f, 0.1f), new Keyframe(0.25f, 0.7f), new Keyframe(1f, 1f)));
                noise.frequency = 0.9f;
                noise.scrollSpeed = 0.7f;
                noise.octaveCount = 2;
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, SwellCurve(drag, grow, spread));
            }
            else
            {
                var col = ps.collision;
                col.enabled = true;
                col.type = ParticleSystemCollisionType.World;
                col.mode = ParticleSystemCollisionMode.Collision3D;
                col.quality = ParticleSystemCollisionQuality.Low;
                col.collidesWith = LR2Layers.EnvironmentMask;
                col.bounce = 0.12f;
                col.dampen = 0.55f;
                col.lifetimeLoss = 0.55f;
                col.radiusScale = 0.5f;
                col.maxCollisionShapes = 64;
            }
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                clod
                    ? new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) }
                    // dense while it flies, thinning as it hangs, gone at the end
                    : new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.015f), new GradientAlphaKey(0.85f, 0.15f), new GradientAlphaKey(0.5f, 0.5f), new GradientAlphaKey(0f, 1f) });
            color.color = g;
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = Mathf.Max(1, lib.smokeLitTiles.x);
            sheet.numTilesY = Mathf.Max(1, lib.smokeLitTiles.y);
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            // one puff of the sheet for the whole life, picked by the frame share (two constants). startFrame picked none but
            // the first frames in the Unity 7 beta (B291, pictures of the muzzle flash 12-18)
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f);
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
            sheet.cycleCount = 1;
            var pr = ps.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = lib.smokeLit;
            pr.renderMode = clod ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (clod) { pr.lengthScale = 1.4f; pr.velocityScale = 0.03f; pr.cameraVelocityScale = 0f; }
            pr.maxParticleSize = clod ? 0.2f : 1.1f;
            pr.sortingFudge = clod ? -1f : 0f;
            ps.Play();
            return ps;
        }

        /// <summary>The smoke that stays: it is sent with the slow steady rise hot smoke ends at (about 1 m/s) and keeps it, so it
        /// makes a column, where the burst of <see cref="Lit"/> is a ball. (hud19 tried a push upward against a drag of the
        /// particle system: the drag did not act as expected and the smoke was 5 m up after 0.8 s.)</summary>
        private static ParticleSystem Soot(LR2FxLibrary lib, uint seed)
        {
            var ps = Lit(lib, "Soot", 120, 0f, 0f, 0f, 0f, true, seed);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.gravityModifier = 0f;
            var col = ps.collision;
            col.enabled = false;
            var noise = ps.noise;
            noise.enabled = true;
            noise.damping = true;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            noise.strength = 0.5f;
            noise.frequency = 0.5f;
            noise.scrollSpeed = 0.4f;
            noise.octaveCount = 2;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 5f), new Keyframe(0.3f, 2.3f, 2.2f, 2.2f), new Keyframe(1f, 3.6f, 1.4f, 0f)));
            var color = ps.colorOverLifetime;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
            color.color = g;
            var pr = ps.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.maxParticleSize = 1.2f;
            pr.sortingFudge = 0f;
            ps.Play();
            return ps;
        }

        /// <summary>Soot rolling inside a fuel fire: small dark puffs drawn over the flame, which show a moment after they are born.</summary>
        private static ParticleSystem Veins(LR2FxLibrary lib, uint seed)
        {
            var ps = Lit(lib, "Veins", 160, 9f, 1.8f, 0.9f, 0.3f, false, seed);
            var color = ps.colorOverLifetime;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0f, 0.08f), new GradientAlphaKey(0.9f, 0.3f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
            color.color = g;
            ps.GetComponent<ParticleSystemRenderer>().sortingFudge = -3f;
            return ps;
        }

        private static ParticleSystem Folds(LR2FxLibrary lib, uint seed)
        {
            var ps = Lit(lib, "Folds", 200, 9f, 1.6f, 0.8f, 0.2f, false, seed);
            var color = ps.colorOverLifetime;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.3f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
            color.color = g;
            var pr = ps.GetComponent<ParticleSystemRenderer>();
            pr.sortingFudge = -3.5f;
            // drawn out along the way they fly: round puffs stood in the fire like black dots
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.lengthScale = 1.9f;
            pr.velocityScale = 0f;
            pr.cameraVelocityScale = 0f;
            return ps;
        }

        /// <summary>Things that give light: sparks (thrown, they fall), the flash (stands where it is), flame (rolls and slows).</summary>
        /// <param name="quick">12-19 (user: "the grenade fx in this build looks odd"): the grenade's flame is gone by 60 % of its life.
        /// Flung wide and 2.4 times the size (hud36), its puffs ended as a thin orange haze several metres across: lost against the sky,
        /// plain against a wall behind it, so for a tenth of a second the blast was a flat orange slab cut off at the wall's edges
        /// (pair shots q116, the same frozen moment without the flames: no slab). Its first tenth of a second is as it was.</param>
        private static ParticleSystem Glow(Material mat, string name, int most, bool sparks, uint seed, Vector2Int tiles, bool quick = false)
        {
            var ps = New(name, most, seed);
            var main = ps.main;
            main.gravityModifier = sparks ? 0.7f : 0f;
            bool flame = tiles.x * tiles.y > 1;
            if (sparks || flame)
            {
                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, DragCurve(sparks ? 2.5f : FireDrag));
            }
            if (flame)
            {
                LR2FxLibrary.ApplyFlipbook(ps, tiles);
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, SwellCurve(FireDrag, 1.5f, 0.4f));
                var force = ps.forceOverLifetime;
                force.enabled = true;
                force.space = ParticleSystemSimulationSpace.World;
                force.y = new ParticleSystem.MinMaxCurve(5f * LR2World.BuoyancyScale);
            }
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var g = new Gradient();
            if (sparks)
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.55f, 0.2f), 0.6f), new GradientColorKey(new Color(0.8f, 0.2f, 0.05f), 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            else if (flame)
                // white-yellow where it is born, orange, then the red of flame that is running out of gas
                g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.8f), 0f), new GradientColorKey(new Color(1f, 0.7f, 0.32f), 0.3f), new GradientColorKey(new Color(0.95f, 0.45f, 0.15f), 0.7f), new GradientColorKey(new Color(0.5f, 0.3f, 0.2f), 1f) },
                    quick ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.05f), new GradientAlphaKey(0.75f, 0.25f), new GradientAlphaKey(0.25f, 0.45f), new GradientAlphaKey(0f, 0.6f) }
                          : new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.06f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            else
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.35f, 0.4f), new GradientAlphaKey(0f, 1f) });
            color.color = g;
            var pr = ps.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = mat;
            pr.renderMode = sparks ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (sparks) { pr.lengthScale = 2f; pr.velocityScale = 0.022f; pr.cameraVelocityScale = 0f; }
            pr.maxParticleSize = sparks ? 0.2f : 1.5f;
            pr.sortingFudge = -2f;   // light is drawn after the smoke around it
            ps.Play();
            return ps;
        }

        private static ParticleSystem New(string name, int most, uint seed)
        {
            var go = new GameObject(name);
            go.transform.SetParent(s_root.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // AddComponent starts it; the settings need it stopped
            ps.useAutoRandomSeed = false;
            ps.randomSeed = seed;
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.startRotation = 0f;
            main.maxParticles = most;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            return ps;
        }

        private static readonly float[] DragKeys = { 0f, 0.002f, 0.005f, 0.01f, 0.025f, 0.05f, 0.1f, 0.2f, 0.35f, 0.6f, 1f };

        /// <summary>Speed share 1 / (1 + k u) over the life u.</summary>
        private static AnimationCurve DragCurve(float k)
        {
            var keys = new Keyframe[DragKeys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                float u = DragKeys[i], d = 1f + k * u;
                float slope = -k / (d * d);
                keys[i] = new Keyframe(u, 1f / d, slope, slope);
            }
            return new AnimationCurve(keys);
        }

        /// <summary>Size over the life: 1 + grow * (distance covered, 0..1) + spread * u.</summary>
        private static AnimationCurve SwellCurve(float k, float grow, float spread)
        {
            float norm = Mathf.Log(1f + k);
            var keys = new Keyframe[DragKeys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                float u = DragKeys[i], d = 1f + k * u;
                float slope = grow * k / (d * norm) + spread;
                keys[i] = new Keyframe(u, 1f + grow * Mathf.Log(d) / norm + spread * u, slope, slope);
            }
            return new AnimationCurve(keys);
        }

        private static float Next()
        {
            uint h = s_seq++ * 0x9e3779b9u;
            h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12; h *= 0x297a2d39u; h ^= h >> 15;
            return (h >> 8) * (1f / 16777216f);
        }

        private static float R(float a, float b) => a + (b - a) * Next();

        /// <summary>A direction in the upper half: <paramref name="lowY"/>..<paramref name="highY"/> is the share that points up before it is made a unit vector.</summary>
        private static Vector3 Dir(float lowY, float highY)
        {
            float a = Next() * Mathf.PI * 2f;
            return new Vector3(Mathf.Cos(a), R(lowY, highY), Mathf.Sin(a)).normalized;
        }

        private static void Send(ParticleSystem ps, Vector3 at, Vector3 velocity, float life, float size, Color color, float turn = 0f)
        {
            if (ps == null) return;
            // B423: the cloud of a blast at the watcher's feet is a little thinner
            if ((s_near > 0f || s_sunny > 0f) && s_show != null && (ps == s_show.Smoke || ps == s_show.Folds || ps == s_show.Veins || ps == s_show.Ring || ps == s_show.Black))
            {
                life *= 1f - 0.3f * s_thin;
                color.a *= 1f - 0.35f * s_thin;
                if (s_sunny > 0f) color = Earth(color);
                if (s_shade > 0f) color = ShadeDust(color);
            }
            float air = LR2World.AirDensity;
            if (air < 0.99f && (ps == s_smoke || ps == s_soot || ps == s_dust || ps == s_plume || ps == s_veins || ps == s_folds
                || (s_show != null && (ps == s_show.Smoke || ps == s_show.Folds || ps == s_show.Veins || ps == s_show.Ring || ps == s_show.Black))))
            {
                float k = Mathf.Sqrt(air);
                life *= Mathf.Lerp(0.24f, 1f, k);
                color.a *= Mathf.Lerp(0.42f, 1f, k);
                velocity *= Mathf.Lerp(1.45f, 1f, air);
            }
            var ep = new ParticleSystem.EmitParams
            {
                position = at, velocity = velocity, startLifetime = life, startSize = size, startColor = color,
                rotation = turn, randomSeed = s_seq * 2654435761u, applyShapeToPosition = false,
            };
            ps.Emit(ep, 1);
        }

        private static Color Grey(float low, float high, float warm, float alpha)
        {
            float v = R(low, high);
            return new Color(v * (1f + warm), v, v * (1f - warm), alpha);
        }

        /// <summary>The ring of dust along the ground, the dirt and the sparks: the part every blast has.</summary>
        private static void Ground(Vector3 pos, float k, int ring, int clods, int sparks, float pale = 1f, float warm = 0.07f)
        {
            for (int i = 0; i < ring; i++)
            {
                float a = (i + Next()) / ring * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), R(0.02f, 0.14f), Mathf.Sin(a)).normalized;
                Send(s_dust, pos + d * (0.3f * k) + Vector3.up * 0.12f, d * (R(16f, 30f) * k), R(1.5f, 2.6f), R(0.6f, 0.9f) * k, Grey(0.42f * pale, 0.56f * pale, warm, R(0.5f, 0.7f)), R(0f, 6.28f));
            }
            for (int i = 0; i < clods; i++)
            {
                Vector3 d = Dir(0.5f, 1.9f);
                Send(s_clods, pos + d * (0.2f * k) + Vector3.up * 0.1f, d * (R(6f, 15f) * Mathf.Sqrt(k)), R(0.8f, 1.6f), R(0.03f, 0.075f), Grey(0.07f, 0.14f, 0.12f, 1f));
            }
            for (int i = 0; i < sparks; i++)
            {
                Vector3 d = Dir(0.05f, 1.6f);
                Send(s_sparks, pos + d * (0.15f * k) + Vector3.up * 0.15f, d * (R(14f, 34f) * Mathf.Sqrt(k)), R(0.18f, 0.6f), R(0.02f, 0.035f), Color.white);
            }
        }

        /// <summary>A fragmentation grenade on or near the ground. False when the effect cannot be made (the caller draws the old one).</summary>
        public static bool Frag(Vector3 pos, bool mark = true)
        {
            if (!Enabled || !Ensure()) return false;
            Count++;
            Vector3 mid = pos + Vector3.up * 0.35f;
            if (Grit)
            {
                GritFrag(pos);
                LR2.World.LR2DustSim.Blast(pos, !mark);
                if (mark || !LR2.World.KillcamDirector.IsPlaying) LR2LingerSmoke.Crater(pos);
                if (mark) LR2BlastScorch.Mark(pos, 2.4f, false);
                return true;
            }
            if (LR2RealFx.Blast && s_plume != null)
            {
                Burst(pos, mid);
                LR2.World.LR2DustSim.Blast(pos, !mark);
                if (mark || !LR2.World.KillcamDirector.IsPlaying) LR2LingerSmoke.Crater(pos);
                if (mark) LR2BlastScorch.Mark(pos, 1.9f, false);
                return true;
            }
            // B302 (user 12-18: "the grenade looks awesome but not intense enough. add some intensity too it"): a bigger, whiter
            // flash, twice the burning charge, a denser burst and a harder ground ring.
            // hud31 (user 12-18 06:26 and 06:27: "the exolosion part of the grenade should be more visible and larger, the hdr flash should also
            // be more intense. .... the smoke after can be a bit larger but the explosion a lot", "like atleast 60% largert explosion
            // more vivid, intense more visible, smoke 30-40% bigger maybe"): flash and flame 1.7 times the size, on their own
            // materials 2.4 and 1.8 times as bright, a slower core of fire that stays a little longer, flame that reaches further;
            // burst and drifting smoke 1.35 times; the light of the grenade twice as bright (LR2Grenade).
            // hud36 (user 12-18 07:12: "make the grenade explosion even bigger"): flame 2.4 times the old size (was 1.7), more of it
            // and flung a third further, smoke 1.6 times (was 1.35), a wider ground ring; the light brighter and wider (LR2Grenade)
            const float Fire = 2.4f, Smoke = 1.6f, Reach = 1.3f;
            var flash = s_fragFlash != null ? s_fragFlash : s_flash;
            var fire = s_fragFire != null ? s_fragFire : s_fire;
            // the flash: there for a few frames
            for (int i = 0; i < 16; i++)
                Send(flash, mid + Dir(0f, 1f) * R(0f, 0.6f), Vector3.zero, R(0.07f, 0.15f), R(3f, 5.2f) * Fire, new Color(1f, 0.93f, 0.8f, 1f));
            if (LR2World.SupportsFireAt(pos))
            {
                // what burns of the charge: a tenth of a second and a bit, flung out
                for (int i = 0; i < 30; i++)
                {
                    Vector3 d = Dir(0.1f, 1.2f);
                    Send(fire, mid + d * 0.3f, d * R(13f, 26f) * Reach, R(0.13f, 0.26f), R(0.75f, 1.25f) * Fire, Color.white, R(0f, 6.28f));
                }
                // the core of the ball: slower, so the eye catches it
                for (int i = 0; i < 12; i++)
                {
                    Vector3 d = Dir(0.1f, 1.2f);
                    Send(fire, mid + d * 0.4f, d * R(3f, 7f) * Reach, R(0.2f, 0.34f), R(1.1f, 1.55f) * Fire, Color.white, R(0f, 6.28f));
                }
            }
            // the burst: dark, fast, and standing within a tenth of a second
            for (int i = 0; i < 48; i++)
            {
                Vector3 d = Dir(0.05f, 1.2f);
                Send(s_smoke, mid + d * R(0.1f, 0.5f), d * R(18f, 50f) * Reach, R(2.2f, 3.8f), R(0.85f, 1.35f) * Smoke, Grey(0.12f, 0.24f, 0.05f, R(0.85f, 1f)), R(0f, 6.28f));
            }
            // what hangs after it and drifts
            for (int i = 0; i < 14; i++)
            {
                Vector3 d = Dir(0.2f, 1.2f);
                Send(s_soot, mid + d * R(0.3f, 2.1f), new Vector3(R(-0.3f, 0.3f), R(0.5f, 1.1f), R(-0.3f, 0.3f)), R(3.6f, 5.6f), R(1.1f, 1.6f) * Smoke, Grey(0.26f, 0.38f, 0.04f, R(0.4f, 0.55f)), R(0f, 6.28f));
            }
            Ground(pos, 2.0f, 40, 42, 54);
            LR2.World.LR2DustSim.Blast(pos, !mark);
            if (mark || !LR2.World.KillcamDirector.IsPlaying) LR2LingerSmoke.Crater(pos);      // the killcam shows a blast again: its crater smokes already
            if (mark) LR2BlastScorch.Mark(pos, 1.9f, false);   // B220: the burn it leaves on the floor and the walls (not again in the killcam)
            return true;
        }

        /// <summary>
        /// The grenade (realism pass 12-26; the owner's words stand: it stays big and strong). For the first few tenths of a
        /// second a ball of fire as wide and as bright as the earlier one, but torn: flames of many sizes and heats, tongues
        /// thrown past the rim, soot and dirt rolling through it, and no smooth disc of light. With it needles of burning
        /// metal, then earth and dust thrown up and out around a dark core, stones, and a brown-grey cloud that hangs and
        /// drifts with the wind. The smoke covers about what the earlier one did: bots see through it, people do not.
        /// </summary>
        private static void Burst(Vector3 pos, Vector3 mid)
        {
            const float Smoke = 1.6f, Fire = 2.4f, Reach = 1.3f;
            var flash = s_fragFlash != null ? s_fragFlash : s_flash;
            var fire = s_fragFire != null ? s_fragFire : s_fire;
            var heart = s_heart != null ? s_heart : fire;
            // the light of the detonation, broken into patches of different size at different places
            for (int i = 0; i < 16; i++)
                Send(flash, mid + Dir(0f, 1.6f) * R(0.2f, 1.9f), Vector3.zero, R(0.035f, 0.09f), R(0.6f, 2.1f), new Color(1f, 0.9f, 0.68f, R(0.55f, 0.95f)));
            // a small white-hot core, seen through the soot
            if (s_heart != null) s_heart.GetComponent<ParticleSystemRenderer>().sortingFudge = -5f;
            for (int i = 0; i < 12; i++)
            {
                Vector3 d = Dir(0.05f, 1.4f);
                Send(heart, mid + d * R(0.05f, 0.5f), d * R(2f, 7f), R(0.09f, 0.18f), R(0.7f, 1.5f), new Color(1f, 0.95f, 0.8f, 1f), R(0f, 6.28f));
            }
            if (LR2World.SupportsFireAt(pos))
            {
                // the ball: from yellow through orange to a deep red, no two flames of one size or heat
                for (int i = 0; i < 34; i++)
                {
                    Vector3 d = Dir(0.05f, 1.3f);
                    float t = Next();
                    Color heat = t < 0.45f ? Color.Lerp(new Color(1f, 0.9f, 0.58f), new Color(1f, 0.52f, 0.17f), t / 0.45f)
                                           : Color.Lerp(new Color(1f, 0.52f, 0.17f), new Color(0.42f, 0.07f, 0.025f), (t - 0.45f) / 0.55f);
                    Send(fire, mid + d * R(0.2f, 0.9f), d * (R(9f, 30f) * Reach), R(0.16f, 0.42f), R(0.35f, 1.2f) * Fire, heat, R(0f, 6.28f));
                }
            }
            // thrown jets in every direction, thinner toward their ends, so the outline is ragged
            for (int i = 0; i < 18; i++)
            {
                float a = (i + Next()) / 18f * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), R(0f, i % 3 == 0 ? 2.6f : 0.9f), Mathf.Sin(a)).normalized;
                float fast = R(32f, 72f);
                bool dark = i % 3 == 1;
                for (int j = 0; j < 6; j++)
                    Send(dark ? s_folds : fire, mid + d * 0.5f, d * (fast * (1f - j * 0.11f)), dark ? R(0.35f, 0.7f) : R(0.14f, 0.3f), (0.2f + j * 0.15f) * R(0.7f, 1.3f) * 1.6f,
                        dark ? Grey(0.015f, 0.05f, 0.2f, 0.9f) : new Color(1f, 0.6f + 0.05f * j, 0.22f + 0.04f * j, 1f), R(0f, 6.28f));
            }
            // black folds of soot over the fire from the first frame, not over its core
            for (int i = 0; i < 30; i++)
            {
                Vector3 d = Dir(-0.1f, 1.5f);
                float t = Next();
                Send(s_folds, mid + d * R(0.7f, 1.6f), d * R(6f, 26f), R(0.3f, 0.9f), 0.3f + 1.4f * t * t, Grey(0.03f, 0.12f, 0.3f, R(0.45f, 0.8f)));
            }
            // needles of hot fragments
            for (int i = 0; i < 44; i++)
            {
                Vector3 d = Dir(0.02f, 1.8f);
                Send(s_sparks, mid + d * 0.2f, d * R(32f, 75f), R(0.04f, 0.1f), R(0.04f, 0.08f), Color.white);
            }
            // soot and dirt that roll over the fire and tear it: they show a tenth of a second after the burst
            for (int i = 0; i < 24; i++)
            {
                Vector3 d = Dir(0.05f, 1.5f);
                Send(s_veins, mid + d * R(0.3f, 1.5f), d * R(5f, 22f), R(0.6f, 1.5f), R(0.8f, 1.6f), Grey(0.02f, 0.06f, 0.18f, R(0.45f, 0.7f)), R(0f, 6.28f));
            }
            // the dark heart of the burst
            for (int i = 0; i < 16; i++)
            {
                Vector3 d = Dir(0.15f, 1.6f);
                Send(s_smoke, mid + d * R(0.1f, 0.5f), d * R(16f, 44f), R(2f, 3.4f), R(0.75f, 1.2f) * Smoke, Grey(0.08f, 0.14f, 0.14f, R(0.75f, 0.9f)), R(0f, 6.28f));
            }
            // around it grey-brown dust, out further
            for (int i = 0; i < 28; i++)
            {
                Vector3 d = Dir(0.05f, 1.1f);
                Send(s_smoke, mid + d * R(0.2f, 0.6f), d * R(30f, 62f), R(2.2f, 3.8f), R(0.75f, 1.2f) * Smoke, Grey(0.21f, 0.33f, 0.16f, R(0.6f, 0.8f)), R(0f, 6.28f));
            }
            // the earth it throws up: spikes of dirt, each a string of puffs along one line, so the cloud has a torn outline
            for (int i = 0; i < 12; i++)
            {
                Vector3 d = Dir(0.6f, 2.4f);
                float fast = R(13f, 25f);
                for (int j = 0; j < 8; j++)
                {
                    float k = 1f - j * 0.105f;
                    Send(s_plume, mid + d * 0.2f, d * (fast * k) + new Vector3(R(-0.5f, 0.5f), R(-0.3f, 0.5f), R(-0.5f, 0.5f)), R(1.1f, 2f),
                        R(0.4f, 0.65f) * (1f + j * 0.12f), Grey(0.11f, 0.17f, 0.24f, R(0.75f, 0.92f)), R(0f, 6.28f));
                }
            }
            // what hangs and drifts for some seconds
            float wind = LR2.World.WeatherSystem.Wind * 1.2f;
            for (int i = 0; i < 14; i++)
            {
                Vector3 d = Dir(0.1f, 1.4f);
                Send(s_soot, mid + d * R(0.4f, 2.4f), new Vector3(wind + R(-0.35f, 0.35f), R(0.3f, 1f), R(-0.35f, 0.35f)), R(3.6f, 5.6f), R(1.05f, 1.6f) * Smoke,
                    Grey(0.24f, 0.36f, 0.12f, R(0.35f, 0.5f)), R(0f, 6.28f));
            }
            Ground(pos, 2.0f, 40, 70, 30, 0.6f, 0.2f);
            // stones and lumps, larger than the grit of the ring
            for (int i = 0; i < 26; i++)
            {
                Vector3 d = Dir(0.6f, 2.4f);
                Send(s_clods, pos + Vector3.up * 0.15f, d * R(7f, 17f), R(1.1f, 2.2f), R(0.07f, 0.15f), Grey(0.09f, 0.18f, 0.14f, 1f));
            }
        }

        /// <summary>How much lighter the smoke of burnt fuel is: 1 in play, more in directed film shots.</summary>
        internal static float Paler = 1f;

        /// <summary>A gas cylinder or a fuel drum. <paramref name="size"/> 1 is a blast of about 3 m across.</summary>
        public static bool Fuel(Vector3 pos, float size)
        {
            if (!Enabled || !Ensure()) return false;
            Count++;
            float k = Mathf.Clamp(size, 0.5f, 2.5f);
            Vector3 mid = pos + Vector3.up * (0.4f * k);
            if (Grit)
            {
                GritFuel(pos, k);
                LR2.World.LR2DustSim.Fuel(pos, k);
                LR2BlastScorch.Mark(pos, 1.8f * k, true);
                LR2LingerSmoke.Burnt(pos, k);
                return true;
            }
            for (int i = 0; i < 4; i++)
                Send(s_flash, mid, Vector3.zero, R(0.06f, 0.12f), R(2.4f, 3.6f) * k, new Color(1f, 0.82f, 0.55f, 1f));
            if (!LR2World.SupportsFireAt(pos))
            {
                Ground(pos, k, 18, 14, 22);
                LR2BlastScorch.Mark(pos, 1.5f * k, true);
                return true;
            }
            // the ball of flame: leaves fast, slows, rolls up
            bool hot = LR2RealFx.Blast && s_veins != null;
            for (int i = 0; i < 24; i++)
            {
                Vector3 d = Dir(0.2f, 1.6f);
                Color tint = Color.white;
                // no two tongues at one heat: from yellow to a deep sooty orange
                if (hot) { float t = Next(); tint = Color.Lerp(new Color(1f, 0.95f, 0.8f), new Color(0.72f, 0.36f, 0.18f), t * t); }
                Send(s_fire, mid + d * (0.25f * k), d * (R(5f, 11f) * k) + Vector3.up * R(1f, 3f), R(0.5f, 1.05f), R(0.75f, 1.25f) * k, tint, R(0f, 6.28f));
            }
            if (hot)
            {
                // the white-yellow heart
                for (int i = 0; i < 10; i++)
                {
                    Vector3 d = Dir(0.2f, 1.6f);
                    Send(s_fragFire != null ? s_fragFire : s_fire, mid + d * (0.15f * k), d * (R(2f, 6f) * k) + Vector3.up * R(1f, 2.5f), R(0.22f, 0.45f), R(0.55f, 0.9f) * k,
                        new Color(1f, 0.94f, 0.72f, 1f), R(0f, 6.28f));
                }
                // black veins of soot that roll through the flame
                for (int i = 0; i < 30; i++)
                {
                    Vector3 d = Dir(0.2f, 1.7f);
                    Send(s_veins, mid + d * (R(0.3f, 0.7f) * k), d * (R(14f, 34f) * k) + Vector3.up * R(0.5f, 2.5f), R(0.8f, 1.6f), R(0.28f, 0.6f) * k,
                        Grey(0.015f, 0.04f, 0.1f, R(0.7f, 0.95f)), R(0f, 6.28f));
                }
            }
            // the black smoke it turns into, born a little later in the life of the flame: it starts thin and inside the ball
            for (int i = 0; i < 14; i++)
            {
                Vector3 d = Dir(0.3f, 1.8f);
                Send(s_smoke, mid + d * (R(0.2f, 0.6f) * k), d * (R(14f, 30f) * k), R(2.6f, 4.6f), R(0.9f, 1.4f) * k, Grey(0.04f * Paler, 0.1f * Paler, 0.03f, R(0.85f, 1f)), R(0f, 6.28f));
            }
            // the column: it comes out of the ball as the flame runs out and rises for seconds
            for (int i = 0; i < 20; i++)
            {
                Vector3 d = Dir(0.4f, 2f);
                Send(s_soot, mid + d * (R(0.3f, 1.5f) * k), new Vector3(R(-0.35f, 0.35f), R(0.8f, 1.7f), R(-0.35f, 0.35f)), R(3.6f, 6.2f), R(1.2f, 1.8f) * k, Grey(0.03f * Paler, 0.09f * Paler, 0.03f, R(0.8f, 1f)), R(0f, 6.28f));
            }
            Ground(pos, k, 18, 14, 22);
            LR2.World.LR2DustSim.Fuel(pos, k);
            LR2BlastScorch.Mark(pos, 1.5f * k, true);
            LR2LingerSmoke.Burnt(pos, k);
            return true;
        }
    }
}
