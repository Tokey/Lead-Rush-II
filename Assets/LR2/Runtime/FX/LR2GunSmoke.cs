using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B280: the smoke of a gun (user 12-17: "Add rapid smoke that disperses out to the sides while a gun fires", "let the gun
    /// smoke a little when it is red"). Owned and driven by <see cref="LR2GunFx"/>. Three parts, all drawn with the lit smoke
    /// of the effects library, all in world space (the smoke stays where it was born when the gun moves on):
    /// <list type="bullet">
    /// <item>side jets: every shot of a gun without a suppressor blows gas out of the muzzle device to the left and right;</item>
    /// <item>port puff: a suppressed gun keeps the gas at the muzzle, a little comes back through the ejection port;</item>
    /// <item>barrel wisp: a few thin threads rise off the metal while it glows (oil burning off a hot barrel).</item>
    /// </list>
    /// The gun had smoke twice before and the user rejected it: slow puffs ("campfire"), a row of round puffs ("smoke signal"),
    /// and too much of it in the view. Hence: jets leave fast and are gone in a quarter of a second; the particles of one shot
    /// are born along the first centimetres of the jet and drawn as streaks; nothing is sent forward or toward the eye; while
    /// the local player aims everything is half as strong. Speeds and sizes are chosen for the picture (spec B280).
    /// No UnityEngine.Random: fixed seeds and a hash of a running number, so no other system sees different random numbers.
    /// </summary>
    public sealed class LR2GunSmoke
    {
        public const string OffFlag = "-lr2NoGunSmoke";
        private const string ObjectName = "Gun Smoke";
        private const int JetsPerSide = 6, SilencedPerSide = 4, PortStreaks = 3, MostShotsPerFrame = 3;
        private const float WispRate = 12f;

        private GameObject _root;
        private ParticleSystem _jets, _wisp;
        private uint _seq = 1u;
        private float _wispDebt;
        private int _jetCount, _wispCount;

        /// <summary>Streaks sent out by shots so far (checks).</summary>
        public int JetsEmitted => _jetCount;
        /// <summary>Threads sent up by the hot barrel so far (checks).</summary>
        public int WispsEmitted => _wispCount;
        /// <summary>Particles in the air right now, both kinds.</summary>
        public int Alive => (_jets != null ? _jets.particleCount : 0) + (_wisp != null ? _wisp.particleCount : 0);
        // tuning from picture runs
        private static float? s_alpha, s_size;
        private static float AlphaGain => s_alpha ??= LR2RunFlags.Number("-lr2SmokeAlpha", 1f);
        private static float SizeGain => s_size ??= LR2RunFlags.Number("-lr2SmokeSize", 1f);

        /// <summary>Null when the lit smoke material is not there or the smoke is switched off.</summary>
        public static LR2GunSmoke Create(LR2FxLibrary lib, int layer)
        {
            if (lib == null || lib.smokeLit == null || !LR2WeaponFxSettings.Enabled || LR2RunFlags.HasFlag(OffFlag)) return null;
            LR2ParticleLightSync.Ensure();
            var s = new LR2GunSmoke();
            // not a child of the gun: a dropped gun is a copy of the live one and would take a copy of the smoke along
            s._root = new GameObject(ObjectName) { layer = layer };
            s._jets = Build(lib, s._root.transform, "Jets", layer, false);
            s._wisp = Build(lib, s._root.transform, "Wisp", layer, true);
            return s;
        }

        private static ParticleSystem Build(LR2FxLibrary lib, Transform parent, string name, int layer, bool wisp)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // AddComponent starts it; the settings need it stopped
            ps.useAutoRandomSeed = false;
            ps.randomSeed = wisp ? 280002u : 280001u;

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;                 // every particle gets its velocity when it is sent out
            main.startRotation = 0f;              // the lit shader must not see a rolled sprite
            main.gravityModifier = 0f;
            main.maxParticles = wisp ? 40 : 120;

            var emission = ps.emission;
            emission.enabled = false;             // sent out by hand only
            var shape = ps.shape;
            shape.enabled = false;

            // The air brakes it: most of the speed is gone early (a jet), or it keeps most of it (rising hot air).
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, wisp ? Curve(1f, 0.55f, 1.2f) : Curve(1f, 0.08f, 3.6f));

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = wisp ? 0.22f : 0.55f;
            noise.frequency = wisp ? 2.6f : 2.2f;
            noise.scrollSpeed = 1.6f;
            noise.damping = true;
            noise.octaveCount = 1;
            noise.quality = ParticleSystemNoiseQuality.Medium;

            // it spreads: a jet widens fast right away, a thread widens slowly
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = wisp
                ? new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 2.5f), new Keyframe(1f, 4.2f, 3.5f, 0f)))
                : new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 14f), new Keyframe(0.3f, 3.8f, 5f, 5f), new Keyframe(1f, 6.2f, 2.2f, 0f)));

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                wisp
                    ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.18f), new GradientAlphaKey(0.5f, 0.6f), new GradientAlphaKey(0f, 1f) }
                    : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.75f, 0.2f), new GradientAlphaKey(0.28f, 0.55f), new GradientAlphaKey(0f, 1f) });
            color.color = g;

            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = Mathf.Max(1, lib.smokeLitTiles.x);
            sheet.numTilesY = Mathf.Max(1, lib.smokeLitTiles.y);
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f);   // one of the puffs of the sheet, for its whole life
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            sheet.cycleCount = 1;

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = lib.smokeLit;
            // streaks while it is fast, round where it has slowed down: never a row of balls
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.lengthScale = wisp ? 2.2f : 1.2f;
            pr.velocityScale = wisp ? 0.05f : 0.022f;
            pr.cameraVelocityScale = 0f;
            pr.maxParticleSize = 0.6f;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            ps.Play();
            return ps;
        }

        /// <summary>Speed share over the life: from <paramref name="start"/> toward <paramref name="end"/>, the faster the higher <paramref name="rate"/>.</summary>
        private static AnimationCurve Curve(float start, float end, float rate)
        {
            var keys = new Keyframe[6];
            for (int i = 0; i < keys.Length; i++)
            {
                float u = i / (keys.Length - 1f), e = Mathf.Exp(-rate * u);
                float slope = -rate * (start - end) * e;
                keys[i] = new Keyframe(u, end + (start - end) * e, slope, slope);
            }
            return new AnimationCurve(keys);
        }

        private float Next()
        {
            uint h = _seq++ * 0x9e3779b9u;
            h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12; h *= 0x297a2d39u; h ^= h >> 15;
            return (h >> 8) * (1f / 16777216f);
        }

        private void Send(ParticleSystem ps, Vector3 at, Vector3 velocity, float life, float size, float alpha)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = at, velocity = velocity, startLifetime = life, startSize = size * SizeGain,
                startColor = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha * AlphaGain)), randomSeed = _seq * 2654435761u, applyShapeToPosition = false,
            };
            ps.Emit(ep, 1);
        }

        /// <summary>Shots fired since the last frame. <paramref name="strength"/> is 1, or less while the local player aims.</summary>
        public void Shots(int shots, Transform muzzle, Transform port, bool suppressed, float strength)
        {
            if (_root == null || muzzle == null || shots <= 0 || strength <= 0.01f) return;
            shots = Mathf.Min(shots, MostShotsPerFrame);
            Vector3 fwd = muzzle.forward, right = muzzle.right, up = muzzle.up;
            for (int n = 0; n < shots; n++)
            {
                if (suppressed)
                {
                    // a silencer lets the gas out slowly at its front: a thinner, slower fan to both sides
                    for (int side = -1; side <= 1; side += 2)
                        for (int i = 0; i < SilencedPerSide; i++)
                        {
                            Vector3 dir = (right * side + up * (0.05f + 0.25f * Next()) + fwd * (0.25f + 0.55f * Next())
                                           + (up * (Next() - 0.5f) + fwd * (Next() - 0.5f)) * 0.25f).normalized;
                            Vector3 at = muzzle.position + dir * (0.05f * Next());
                            Send(_jets, at, dir * Mathf.Lerp(4f, 7f, Next()),
                                Mathf.Lerp(0.14f, 0.28f, Next()), Mathf.Lerp(0.012f, 0.018f, Next()), Mathf.Lerp(0.20f, 0.38f, Next()) * strength);
                            _jetCount++;
                        }
                    if (port == null || port == muzzle) continue;
                    for (int i = 0; i < PortStreaks; i++)
                    {
                        Vector3 dir = (port.right + port.up * (0.15f + 0.5f * Next()) + port.forward * (Next() - 0.6f) * 0.5f).normalized;
                        Send(_jets, port.position + dir * (0.03f * Next()), dir * Mathf.Lerp(3f, 5f, Next()),
                            Mathf.Lerp(0.15f, 0.25f, Next()), Mathf.Lerp(0.010f, 0.016f, Next()), Mathf.Lerp(0.18f, 0.30f, Next()) * strength);
                        _jetCount++;
                    }
                    continue;
                }
                for (int side = -1; side <= 1; side += 2)
                    for (int i = 0; i < JetsPerSide; i++)
                    {
                        // out of the side ports: sideways, a little up and a little forward, in a cone that keeps widening
                        Vector3 dir = (right * side + up * (0.02f + 0.16f * Next()) + fwd * (0.02f + 0.30f * Next())
                                       + (up * (Next() - 0.5f) + fwd * (Next() - 0.5f)) * 0.22f).normalized;
                        // born along the first 7 cm, not all at the port: one frame's gas must not fly as one lump
                        Vector3 at = muzzle.position - fwd * 0.012f + dir * (0.07f * Next());
                        Send(_jets, at, dir * Mathf.Lerp(7f, 11f, Next()),
                            Mathf.Lerp(0.12f, 0.26f, Next()), Mathf.Lerp(0.012f, 0.019f, Next()), Mathf.Lerp(0.28f, 0.50f, Next()) * strength);
                        _jetCount++;
                    }
            }
        }

        /// <summary>The hot barrel. <paramref name="glow"/> is 0..1; the hot part runs <paramref name="length"/> back from the muzzle.</summary>
        public void Tick(float dt, float glow, Transform muzzle, float length, float radius, float strength)
        {
            if (_root == null || muzzle == null) return;
            if (glow <= 0.05f || strength <= 0.01f) { _wispDebt = 0f; return; }
            _wispDebt += WispRate * Mathf.Clamp01((glow - 0.05f) / 0.6f) * dt;
            int n = Mathf.Min((int)_wispDebt, 3);
            _wispDebt -= (int)_wispDebt;
            Vector3 fwd = muzzle.forward;
            for (int i = 0; i < n; i++)
            {
                // off the top of the hot metal, straight up in the world whatever way the gun is held
                Vector3 at = muzzle.position - fwd * (length * (0.08f + 0.84f * Next())) + Vector3.up * Mathf.Min(radius, 0.03f);
                Vector3 v = Vector3.up * Mathf.Lerp(0.5f, 0.9f, Next()) + muzzle.right * ((Next() - 0.5f) * 0.25f) + fwd * ((Next() - 0.5f) * 0.15f);
                Send(_wisp, at, v, Mathf.Lerp(0.35f, 0.6f, Next()), Mathf.Lerp(0.010f, 0.014f, Next()), Mathf.Lerp(0.16f, 0.28f, Next()) * strength);
                _wispCount++;
            }
        }

        /// <summary>New life: what is in the air goes at once.</summary>
        public void Clear()
        {
            _wispDebt = 0f;
            if (_jets != null) _jets.Clear();
            if (_wisp != null) _wisp.Clear();
        }

        public void Destroy()
        {
            if (_root != null) Object.Destroy(_root);
            _root = null; _jets = null; _wisp = null;
        }
    }
}
