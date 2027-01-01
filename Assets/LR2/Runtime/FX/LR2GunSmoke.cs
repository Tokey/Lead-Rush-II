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
    /// Version 2 (12-17, user: "the dispersing smoke seems like ciggerate smokes, doesnt have the kinamatics"): version 1 sent specks of
    /// 1.5 cm drawn as long streaks, so held fire left one thin steady thread beside the muzzle. Now every shot blows a puff out of
    /// each side. It leaves at 11 to 16 m/s and loses most of that speed in its first hundredths of a second, as a puff of gas
    /// does in still air: its speed falls like 1 / (1 + K t), the way it does under drag that grows with the square of the
    /// speed. It swells while it moves (its size follows the distance it has covered), keeps swelling slowly once it stops,
    /// rolls (turbulence that grows over its life) and thins out within a third of a second. A softer and wider shell goes with it,
    /// and two thin fast streaks mark the first instant. Every puff starts with part of the gun's own motion, and every shot is a
    /// little different in strength. The first pictures of version 2 showed a fog of about half a metre beside the muzzle, so the
    /// puffs swell to four times their size instead of seven, live 0.24 to 0.45 s and one puff of the shell less goes out.
    /// </summary>
    public sealed class LR2GunSmoke
    {
        public const string OffFlag = "-lr2NoGunSmoke";
        private const string ObjectName = "Gun Smoke";
        // per side and shot: the dense core of the puff, its softer shell, the thin streaks of the first instant
        private const int CorePerSide = 2, ShellPerSide = 2, ShardsPerSide = 2;
        private const int SilencedPerSide = 2, PortPuffs = 2, MostShotsPerFrame = 3;
        private const float WispRate = 12f;
        private const float PuffDrag = 40f, ShardDrag = 6f;   // K of the speed 1 / (1 + K u) over the life u
        private const float Carry = 0.6f;                      // share of the gun's own speed a puff starts with
        // B301 (user 12-18 03:15: "the gun smoke and muzzle smoke is too white and maybe too opace"): the gas of smokeless powder is a
        // thin grey haze with a little blue in it, not white steam. The puffs keep their motion; they take up half the light they
        // did and are a little under half as dense. -lr2SmokeTint and -lr2SmokeAlpha tune both in picture runs (1 and 2.2 = before).
        private const float Grey = 0.5f, Thin = 0.45f;
        private static float? s_tint;
        private static float TintGain => s_tint ??= Mathf.Clamp(LR2RunFlags.Number("-lr2SmokeTint", Grey), 0.05f, 1f);

        private enum Kind { Puff, Shard, Wisp }

        private GameObject _root;
        private ParticleSystem _puffs, _shards, _wisp;
        private uint _seq = 1u;
        private float _wispDebt;
        private int _jetCount, _wispCount;
        private Vector3 _lastMuzzle, _muzzleVelocity;
        private bool _hasLastMuzzle;

        /// <summary>Particles sent out by shots so far (checks).</summary>
        public int JetsEmitted => _jetCount;
        /// <summary>Threads sent up by the hot barrel so far (checks).</summary>
        public int WispsEmitted => _wispCount;
        /// <summary>Particles in the air right now, all kinds.</summary>
        public int Alive => Count(_puffs) + Count(_shards) + Count(_wisp);
        private static int Count(ParticleSystem ps) => ps != null ? ps.particleCount : 0;
        // tuning from picture runs
        private static float? s_alpha, s_size, s_speed;
        private static float AlphaGain => s_alpha ??= LR2RunFlags.Number("-lr2SmokeAlpha", 1f);
        private static float SizeGain => s_size ??= LR2RunFlags.Number("-lr2SmokeSize", 1f);
        private static float SpeedGain => s_speed ??= LR2RunFlags.Number("-lr2SmokeSpeed", 1f);

        /// <summary>Null when the lit smoke material is not there or the smoke is switched off.</summary>
        public static LR2GunSmoke Create(LR2FxLibrary lib, int layer)
        {
            if (lib == null || lib.smokeLit == null || !LR2WeaponFxSettings.Enabled || LR2RunFlags.HasFlag(OffFlag)) return null;
            LR2ParticleLightSync.Ensure();
            var s = new LR2GunSmoke();
            // not a child of the gun: a dropped gun is a copy of the live one and would take a copy of the smoke along
            s._root = new GameObject(ObjectName) { layer = layer };
            s._puffs = Build(lib, s._root.transform, "Puffs", layer, Kind.Puff);
            s._shards = Build(lib, s._root.transform, "Streaks", layer, Kind.Shard);
            s._wisp = Build(lib, s._root.transform, "Wisp", layer, Kind.Wisp);
            return s;
        }

        private static ParticleSystem Build(LR2FxLibrary lib, Transform parent, string name, int layer, Kind kind)
        {
            bool wisp = kind == Kind.Wisp, puff = kind == Kind.Puff;
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // AddComponent starts it; the settings need it stopped
            ps.useAutoRandomSeed = false;
            ps.randomSeed = wisp ? 280002u : puff ? 280001u : 280003u;

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;                 // every particle gets its velocity when it is sent out
            main.startRotation = 0f;              // the lit shader must not see a rolled sprite
            main.gravityModifier = 0f;
            main.maxParticles = wisp ? 40 : puff ? 220 : 90;

            var emission = ps.emission;
            emission.enabled = false;             // sent out by hand only
            var shape = ps.shape;
            shape.enabled = false;

            // The air brakes it. A puff: most of the speed is gone in the first hundredths of a second, then it hangs.
            // A streak keeps more of its speed over its short life. Rising hot air keeps most of it.
            float air = LR2World.AirDensity;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, wisp ? Curve(1f, 0.55f, 1.2f) : DragCurve((puff ? PuffDrag : ShardDrag) * Mathf.Max(0.05f, air)));

            // turbulence: a puff starts as a clean jet and rolls more the slower it gets
            var noise = ps.noise;
            noise.enabled = true;
            noise.damping = true;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            if (puff)
            {
                noise.strength = new ParticleSystem.MinMaxCurve(1.1f, new AnimationCurve(
                    new Keyframe(0f, 0.12f), new Keyframe(0.3f, 0.75f), new Keyframe(1f, 1f)));
                noise.frequency = 3.2f;
                noise.scrollSpeed = 1.8f;
                noise.octaveCount = 2;
                noise.octaveMultiplier = 0.5f;
                noise.octaveScale = 2f;
                noise.sizeAmount = 0.2f;          // the puff breathes a little as it rolls
            }
            else
            {
                noise.strength = wisp ? 0.22f : 0.15f;
                noise.frequency = wisp ? 2.6f : 2.2f;
                noise.scrollSpeed = 1.6f;
                noise.octaveCount = 1;
            }

            // it spreads: a puff grows with the distance it has covered, so fast at first, then slowly on; a thread widens slowly
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, wisp
                ? new AnimationCurve(new Keyframe(0f, 1f, 0f, 2.5f), new Keyframe(1f, 4.2f, 3.5f, 0f))
                : puff ? SwellCurve(PuffDrag, 2.6f, 0.5f)
                : new AnimationCurve(new Keyframe(0f, 1f, 0f, 3f), new Keyframe(1f, 2.6f, 1f, 0f)));

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                wisp
                    ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.18f), new GradientAlphaKey(0.5f, 0.6f), new GradientAlphaKey(0f, 1f) }
                    : puff
                        // dense at birth, half gone when it hangs, nothing left at the end
                        ? new[] { new GradientAlphaKey(0.6f, 0f), new GradientAlphaKey(1f, 0.03f), new GradientAlphaKey(0.6f, 0.14f), new GradientAlphaKey(0.2f, 0.4f), new GradientAlphaKey(0f, 0.9f) }
                        : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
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
            // A puff is drawn a little longer along its flight while it is fast and round once it hangs. A streak stays a streak.
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.lengthScale = wisp ? 2.2f : puff ? 1f : 1.5f;
            pr.velocityScale = wisp ? 0.05f : puff ? 0.006f : 0.012f;
            pr.cameraVelocityScale = 0f;
            pr.maxParticleSize = puff ? 0.18f : 0.6f;   // a puff right in front of the eye never fills the screen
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

        private static readonly float[] DragKeys = { 0f, 0.01f, 0.025f, 0.05f, 0.1f, 0.2f, 0.35f, 0.6f, 1f };

        /// <summary>Speed share 1 / (1 + k u) over the life u: the way a puff slows under drag that grows with the square of its speed.</summary>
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

        /// <summary>Size over the life: 1 + grow * (distance covered, 0..1) + spread * u. The distance under that drag is ln(1 + k u) / k.</summary>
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

        private float Next()
        {
            uint h = _seq++ * 0x9e3779b9u;
            h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12; h *= 0x297a2d39u; h ^= h >> 15;
            return (h >> 8) * (1f / 16777216f);
        }

        private void Send(ParticleSystem ps, Vector3 at, Vector3 velocity, float life, float size, float alpha)
        {
            float air = LR2World.AirDensity;
            if (air < 0.99f)
            {
                float k = Mathf.Sqrt(air);
                life *= Mathf.Lerp(0.28f, 1f, k);
                alpha *= Mathf.Lerp(0.38f, 1f, k);
                velocity *= Mathf.Lerp(1.55f, 1f, air);
            }
            var ep = new ParticleSystem.EmitParams
            {
                position = at, velocity = velocity, startLifetime = life, startSize = size * SizeGain,
                startColor = new Color(TintGain * 0.97f, TintGain * 0.985f, TintGain, Mathf.Clamp01(alpha * Thin * AlphaGain)), randomSeed = _seq * 2654435761u, applyShapeToPosition = false,
            };
            ps.Emit(ep, 1);
            _jetCount++;
        }

        /// <summary>A direction out of a port: mostly <paramref name="outward"/>, some up and forward, with a scatter.</summary>
        private Vector3 Out(Vector3 outward, Vector3 up, Vector3 fwd, float upShare, float fwdShare, float scatter)
        {
            return (outward + up * upShare + fwd * fwdShare + (up * (Next() - 0.5f) + fwd * (Next() - 0.5f)) * scatter).normalized;
        }

        /// <summary>Shots fired since the last frame. <paramref name="strength"/> is 1, or less while the local player aims.</summary>
        public void Shots(int shots, Transform muzzle, Transform port, bool suppressed, float strength)
        {
            if (_root == null || muzzle == null || shots <= 0 || strength <= 0.01f) return;
            shots = Mathf.Min(shots, MostShotsPerFrame);
            Vector3 fwd = muzzle.forward, right = muzzle.right, up = muzzle.up;
            Vector3 carry = _muzzleVelocity * Carry;   // the gas leaves with the gun's own speed, then the air takes it
            float speedGain = SpeedGain;
            for (int n = 0; n < shots; n++)
            {
                float shot = Mathf.Lerp(0.75f, 1.15f, Next());   // no two shots blow the same
                if (suppressed)
                {
                    // a silencer lets the gas out slowly at its front: a smaller, slower puff to each side
                    // B291 (user 12-18: "with slight smoke dispersion too"): until 12-18 it left at 4 to 6.5 m/s, 3 to 4 cm wide and
                    // at most 0.22 dense, and no picture showed it; now a little faster, wider and denser (to 0.4)
                    for (int side = -1; side <= 1; side += 2)
                        for (int i = 0; i < SilencedPerSide; i++)
                        {
                            Vector3 dir = Out(right * side, up, fwd, 0.05f + 0.25f * Next(), 0.3f + 0.5f * Next(), 0.3f);
                            Send(_puffs, muzzle.position + dir * (0.02f * Next()), dir * (Mathf.Lerp(5f, 8f, Next()) * shot * speedGain) + carry,
                                Mathf.Lerp(0.35f, 0.5f, Next()), Mathf.Lerp(0.04f, 0.055f, Next()), Mathf.Lerp(0.28f, 0.4f, Next()) * shot * strength);
                        }
                    if (port == null || port == muzzle) continue;
                    // and some of it comes back through the action
                    for (int i = 0; i < PortPuffs; i++)
                    {
                        Vector3 dir = Out(port.right, port.up, port.forward, 0.2f + 0.5f * Next(), -0.1f, 0.4f);
                        Send(_puffs, port.position + dir * (0.015f * Next()), dir * (Mathf.Lerp(2.5f, 4f, Next()) * speedGain) + carry,
                            Mathf.Lerp(0.35f, 0.5f, Next()), Mathf.Lerp(0.025f, 0.035f, Next()), Mathf.Lerp(0.14f, 0.22f, Next()) * strength);
                    }
                    continue;
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 port0 = muzzle.position - fwd * 0.012f;
                    // the core: out of the side ports, sideways, a little up and forward
                    for (int i = 0; i < CorePerSide; i++)
                    {
                        Vector3 dir = Out(right * side, up, fwd, 0.04f + 0.14f * Next(), 0.03f + 0.22f * Next(), 0.16f);
                        Send(_puffs, port0 + dir * (0.015f + 0.03f * Next()), dir * (Mathf.Lerp(11f, 16f, Next()) * shot * speedGain) + carry,
                            Mathf.Lerp(0.24f, 0.36f, Next()), Mathf.Lerp(0.04f, 0.055f, Next()), Mathf.Lerp(0.26f, 0.36f, Next()) * shot * strength);
                    }
                    // the shell: softer, wider, slower
                    for (int i = 0; i < ShellPerSide; i++)
                    {
                        Vector3 dir = Out(right * side, up, fwd, -0.05f + 0.4f * Next(), -0.05f + 0.5f * Next(), 0.35f);
                        Send(_puffs, port0 + dir * (0.01f + 0.03f * Next()), dir * (Mathf.Lerp(6f, 10f, Next()) * shot * speedGain) + carry,
                            Mathf.Lerp(0.3f, 0.45f, Next()), Mathf.Lerp(0.03f, 0.045f, Next()), Mathf.Lerp(0.12f, 0.2f, Next()) * shot * strength);
                    }
                    // the first instant: two thin fast streaks
                    for (int i = 0; i < ShardsPerSide; i++)
                    {
                        Vector3 dir = Out(right * side, up, fwd, 0.02f + 0.12f * Next(), 0.02f + 0.2f * Next(), 0.12f);
                        Send(_shards, port0 + dir * (0.02f * Next()), dir * (Mathf.Lerp(16f, 22f, Next()) * speedGain) + carry,
                            Mathf.Lerp(0.06f, 0.1f, Next()), Mathf.Lerp(0.008f, 0.012f, Next()), Mathf.Lerp(0.35f, 0.5f, Next()) * shot * strength);
                    }
                }
            }
        }

        /// <summary>The hot barrel. <paramref name="glow"/> is 0..1; the hot part runs <paramref name="length"/> back from the muzzle.
        /// Also follows the gun's speed for the next shots (called every frame, after <see cref="Shots"/>).</summary>
        public void Tick(float dt, float glow, Transform muzzle, float length, float radius, float strength)
        {
            if (_root == null || muzzle == null) return;
            Vector3 tip = muzzle.position;
            if (_hasLastMuzzle && dt > 1e-4f)
            {
                Vector3 v = (tip - _lastMuzzle) / dt;
                if (v.sqrMagnitude > 36f) v = Vector3.zero;   // a respawn, a camera cut or a teleport, not a motion
                _muzzleVelocity = Vector3.Lerp(_muzzleVelocity, v, 1f - Mathf.Exp(-20f * dt));
            }
            _lastMuzzle = tip;
            _hasLastMuzzle = true;
            if (glow <= 0.05f || strength <= 0.01f || LR2World.AirDensity < 0.05f) { _wispDebt = 0f; return; }
            _wispDebt += WispRate * Mathf.Clamp01((glow - 0.05f) / 0.6f) * dt;
            int n = Mathf.Min((int)_wispDebt, 3);
            _wispDebt -= (int)_wispDebt;
            Vector3 fwd = muzzle.forward;
            for (int i = 0; i < n; i++)
            {
                // off the top of the hot metal, straight up in the world whatever way the gun is held
                Vector3 at = tip - fwd * (length * (0.08f + 0.84f * Next())) + Vector3.up * Mathf.Min(radius, 0.03f);
                Vector3 v = Vector3.up * Mathf.Lerp(0.5f, 0.9f, Next()) + muzzle.right * ((Next() - 0.5f) * 0.25f) + fwd * ((Next() - 0.5f) * 0.15f);
                Send(_wisp, at, v, Mathf.Lerp(0.35f, 0.6f, Next()), Mathf.Lerp(0.010f, 0.014f, Next()), Mathf.Lerp(0.16f, 0.28f, Next()) * strength);
                _jetCount--;   // Send counts shot particles; this one is a thread
                _wispCount++;
            }
        }

        /// <summary>New life: what is in the air goes at once.</summary>
        public void Clear()
        {
            _wispDebt = 0f;
            _hasLastMuzzle = false;
            _muzzleVelocity = Vector3.zero;
            if (_puffs != null) _puffs.Clear();
            if (_shards != null) _shards.Clear();
            if (_wisp != null) _wisp.Clear();
        }

        public void Destroy()
        {
            if (_root != null) Object.Destroy(_root);
            _root = null; _puffs = null; _shards = null; _wisp = null;
        }
    }
}
