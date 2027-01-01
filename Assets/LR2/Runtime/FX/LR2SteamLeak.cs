using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B248: steam that leaves a leaking pipe under pressure (user 12-15: "smoke coming off the pipes are static"). The pack's
    /// prefab for standing leaks is saved at 1 % simulation speed, so it stood in the air like a photograph. The first version of
    /// this leak blew at 4 to 7 m/s into a cloud that rose for two seconds, which read as a campfire (user 12-15: "they need more
    /// velocity"). Steam under pressure leaves the hole far faster than it can rise, so now a thin jet leaves at about 26 m/s,
    /// drawn as streaks at the hole, and slows down over about three metres while it widens; the mist around it is torn along
    /// and is gone within a second. Nothing rises in a column. The pressure flutters, wanders, and now and then spits.
    /// Uses the gas puffs of the weapon effects (LR2/ParticleLit: lit by the sun and the sky, so it does not glow at night).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LR2SteamLeak : MonoBehaviour
    {
        private const float JetRate = 520f, MistRate = 70f;
        private const float JetSpeed = 26f, MistSpeed = 11f;   // m/s at pressure 1
        /// <summary>How far the jet reaches at pressure 1 in free air (m).</summary>
        public const float FullReach = 3.3f;
        private const float Step = 1f / 20f;         // the pressure is set 20 times per second

        private ParticleSystem _jet, _cloud;
        private float _throw = 1f;      // 1 = free air; less when a wall stands in the way
        private System.Random _rng;
        private float _phase, _nextStep, _burstAt, _burstEnd, _burst;

        /// <summary>0..about 1.6: pressure at the hole right now (checks).</summary>
        public float Pressure { get; private set; }

        /// <summary>Builds a leak at <paramref name="point"/> that blows along <paramref name="direction"/>. Null without the lit smoke.</summary>
        /// <param name="free">How far the air is free in front of the hole (m): the jet is slowed so that it does not pass through a wall.</param>
        public static LR2SteamLeak Create(LR2FxLibrary lib, Transform parent, Vector3 point, Vector3 direction, int seed, float free = FullReach)
        {
            if (lib == null || lib.smokeLit == null || !LR2WeaponFxSettings.Enabled) return null;
            LR2ParticleLightSync.Ensure();
            var go = new GameObject("SteamLeak");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(point, Quaternion.LookRotation(direction.normalized));
            var leak = go.AddComponent<LR2SteamLeak>();
            leak._rng = new System.Random(seed);
            leak._throw = Mathf.Clamp(free / FullReach, 0.3f, 1f);
            leak._phase = (float)leak._rng.NextDouble() * 50f;
            leak._jet = leak.Build(lib, "Jet", 0f);
            leak._cloud = leak.Build(lib, "Mist", 1f);
            leak._burstAt = Time.time + 2f + (float)leak._rng.NextDouble() * 5f;
            leak.Apply(0.8f);
            leak._jet.Play();
            leak._cloud.Play();
            return leak;
        }

        /// <param name="cloud">0 = the jet at the hole, 1 = the mist it tears along.</param>
        private ParticleSystem Build(LR2FxLibrary lib, string name, float cloud)
        {
            bool isCloud = cloud > 0.5f;
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, isCloud ? 0.25f : 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // AddComponent starts it; settings below need it stopped

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = isCloud ? new ParticleSystem.MinMaxCurve(0.55f, 1.0f) : new ParticleSystem.MinMaxCurve(0.32f, 0.50f);
            main.startSize = isCloud ? new ParticleSystem.MinMaxCurve(0.12f, 0.21f) : new ParticleSystem.MinMaxCurve(0.04f, 0.075f);
            main.startRotation = 0f;                                          // the lit shader must not see a rolled sprite
            // thick and thin puffs mixed: an even stream would look still, however fast it moves
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, isCloud ? 0.08f : 0.14f), new Color(1f, 1f, 1f, isCloud ? 0.22f : 0.34f));
            main.gravityModifier = isCloud ? -0.05f * LR2.Core.LR2World.BuoyancyScale : 0f;
            main.maxParticles = isCloud ? 130 : 420;

            var shape = ps.shape;
            shape.enabled = true;
            // Born anywhere along the first stretch, not all at the hole: what one frame sends out would otherwise fly as one lump,
            // and at 26 m/s and 60 frames a second the lumps were 0.4 m apart (run b252_smoke1: a row of cotton balls).
            shape.shapeType = ParticleSystemShapeType.ConeVolume;
            shape.length = isCloud ? 0.35f : 0.75f * _throw;
            shape.angle = isCloud ? 13f : 6f;
            shape.radius = isCloud ? 0.03f : 0.005f;

            // The air brakes it: the speed falls to a tenth over the life, most of it early. Written as a curve because the drag
            // of the limit module depends on the particle's size and hardly works on puffs this small.
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, Braking());

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = isCloud ? 1.1f : 0.5f;                            // turbulence at the edge of a fast jet
            noise.frequency = isCloud ? 1.3f : 2.2f;
            noise.scrollSpeed = 1.5f;
            noise.damping = true;
            noise.octaveCount = isCloud ? 2 : 1;
            noise.quality = ParticleSystemNoiseQuality.Medium;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = isCloud
                ? new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 5f), new Keyframe(0.35f, 2.3f, 2.2f, 1.6f), new Keyframe(1f, 3.4f, 1.2f, 0f)))
                : new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 12f), new Keyframe(0.35f, 4.2f, 5f, 5f), new Keyframe(1f, 7f, 3f, 0f)));

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                isCloud
                    ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.45f, 0.5f), new GradientAlphaKey(0f, 1f) }
                    : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.2f), new GradientAlphaKey(0.35f, 0.55f), new GradientAlphaKey(0f, 1f) });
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

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = lib.smokeLit;
            if (isCloud)
            {
                pr.renderMode = ParticleSystemRenderMode.Billboard;
                pr.alignment = ParticleSystemRenderSpace.View;
            }
            else
            {
                // streaks where it is fast, round puffs where it has slowed down. The sprite turns with the jet here, so the
                // light on it is a little off, which does not show on steam this thin.
                pr.renderMode = ParticleSystemRenderMode.Stretch;
                pr.lengthScale = 1.15f;
                pr.velocityScale = 0.013f;
                pr.cameraVelocityScale = 0f;
            }
            pr.maxParticleSize = 2f;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            return ps;
        }

        private static AnimationCurve Braking()
        {
            var keys = new Keyframe[6];
            for (int i = 0; i < keys.Length; i++)
            {
                float u = i / (keys.Length - 1f), v = 0.07f + 0.93f * Mathf.Exp(-3.4f * u);
                float slope = -3.4f * 0.93f * Mathf.Exp(-3.4f * u);
                keys[i] = new Keyframe(u, v, slope, slope);
            }
            return new AnimationCurve(keys);
        }

        private void Update()
        {
            if (_jet == null || Time.time < _nextStep) return;
            _nextStep = Time.time + Step;
            float t = Time.time;
            if (t >= _burstAt)
            {
                _burst = 0.45f + (float)_rng.NextDouble() * 0.45f;
                _burstEnd = t + 0.5f + (float)_rng.NextDouble() * 0.8f;
                _burstAt = _burstEnd + 3.5f + (float)_rng.NextDouble() * 7f;
            }
            if (t >= _burstEnd) _burst = Mathf.MoveTowards(_burst, 0f, Step * 1.4f);
            float calm = 0.55f + 0.40f * Mathf.PerlinNoise(_phase + t * 0.45f, _phase);
            float flutter = 0.55f * (Mathf.PerlinNoise(_phase, t * 9f) - 0.5f);   // it sputters: lumps of thick and thin steam fly past
            Apply(calm + flutter + _burst);
        }

        private void Apply(float pressure)
        {
            pressure = Mathf.Max(0.25f, pressure);
            Pressure = pressure;
            var em = _jet.emission;
            em.rateOverTime = JetRate * pressure;
            var main = _jet.main;
            float push = _throw * (0.62f + 0.38f * pressure);
            main.startSpeed = new ParticleSystem.MinMaxCurve(JetSpeed * 0.6f * push, JetSpeed * 1.15f * push);
            em = _cloud.emission;
            em.rateOverTime = MistRate * pressure;
            main = _cloud.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(MistSpeed * 0.65f * push, MistSpeed * 1.35f * push);
        }
    }
}
