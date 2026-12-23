using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B242: heat waves over a hot barrel. The user, 12-15 about 22:10, on the gun smoke: "its so intense and so much that its
    /// blocking the view" and "from the barrel do heatwaves, not smoke". The gun makes no smoke any more; the hot part of the
    /// barrel (or the suppressor) stirs the air above it, and what is seen through that air wobbles.
    /// <para>The hot air is a group of soft round blobs that leave the metal along its hot length and rise. They only say where
    /// the hot air is and how hot. The waves themselves are one pattern in the world (LR2/HeatShimmer with _WorldField 1), so
    /// blobs that overlap add up to one body of hot air and no single blob, and no quad edge, can be seen.</para>
    /// Nothing is drawn while the gun is cold, and nothing in the sight of the local player: the waves bend the finished
    /// picture, so they would bend the aiming mark too.
    /// </summary>
    public sealed class LR2BarrelShimmer
    {
        public const string ObjectName = "Barrel Heat Shimmer";

        private static readonly int StrengthId = Shader.PropertyToID("_Strength");
        private const float StartHeat = 0.22f;       // 5 rounds in a row
        private const float FullHeat = 0.64f;        // 15 rounds in a row
        private const float BlobsPerSecond = 40f;
        private const float MaxDistance = 25f;       // farther away the waves are smaller than a pixel
        private const float BlownAwaySpeed = 4.5f;   // a barrel that moves this fast through the air carries no hot air with it
        // 12-17 (user: "heatwaves should be super mild, without red."): before the barrel glows the waves show at this share only;
        // they come up to full strength together with the red glow
        private const float MildShare = 0.18f;

        private static Material _shared;

        private readonly ParticleSystem _ps;
        private readonly ParticleSystemRenderer _renderer;
        private readonly Transform _muzzle;
        private readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        private ParticleSystem.EmitParams _emit;
        private Vector3 _lastPos;
        private Vector3 _velocity;
        private float _accumulator;
        private float _strength = -1f;
        private bool _hasLastPos;

        /// <summary>0..1: how hot the air over the barrel is drawn in this frame (0 = nothing on screen).</summary>
        public float Level { get; private set; }
        public int Blobs => _ps != null ? _ps.particleCount : 0;

        /// <summary>Null when the shimmer shader is not in the build: then the gun has no heat waves at all.</summary>
        public static LR2BarrelShimmer Create(Transform muzzle, uint renderingLayers)
        {
            if (_shared == null)
            {
                _shared = HeatHazeEmitter.NewMaterial("LR2 Barrel Heat Shimmer");
                if (_shared == null) return null;
                // All values of the barrel are set here: the library's material is the one of the fires, and a saved material keeps
                // the numbers it was saved with (in run b242_heat6 that was a first, far too weak bend).
                _shared.SetFloat("_WorldField", 1f);
                // B265 (user 12-16: "make the heat wave much stroger and a bit bigger for all guns. it looks great"): 2.2 times the
                // bend (0.0075 before), waves a fifth longer, and the plume about a third wider and higher.
                _shared.SetFloat("_WorldCells", 46f);     // waves per metre
                _shared.SetFloat("_WorldRise", 0.34f);    // m/s
                _shared.SetFloat("_WorldBend", 0.0165f);  // m at the distance of the barrel
                _shared.SetFloat("_WorldMaxBend", 0.028f);
                _shared.SetFloat("_SoftFade", 0.03f);     // m
                _shared.SetFloat("_Radial", 1f);
                _shared.SetFloat("_StencilBits", 6f);   // bent pixels stay out of the temporal anti-aliasing, which smears them
            }
            return new LR2BarrelShimmer(muzzle, renderingLayers);
        }

        private LR2BarrelShimmer(Transform muzzle, uint renderingLayers)
        {
            _muzzle = muzzle;
            var go = new GameObject(ObjectName) { layer = muzzle.gameObject.layer };
            go.transform.SetParent(muzzle, false);
            _ps = go.AddComponent<ParticleSystem>();
            _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // AddComponent starts it

            var main = _ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.maxParticles = 64;
            var em = _ps.emission;
            em.rateOverTime = 0f;                    // every blob is placed by Tick
            var shape = _ps.shape;
            shape.enabled = false;

            var size = _ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.55f, 0f, 1.2f), new Keyframe(1f, 1.5f, 0.6f, 0f)));
            var color = _ps.colorOverLifetime;
            color.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.22f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
            color.color = g;

            _renderer = go.GetComponent<ParticleSystemRenderer>();
            _renderer.sharedMaterial = _shared;
            _renderer.renderMode = ParticleSystemRenderMode.Billboard;
            _renderer.alignment = ParticleSystemRenderSpace.View;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.renderingLayerMask = renderingLayers;
        }

        /// <param name="heat">The gun's heat, 0..1.</param>
        /// <param name="length">Length of the hot metal behind the muzzle, metres.</param>
        /// <param name="radius">Radius of the hot metal, metres.</param>
        /// <param name="ads">0..1 for the local player's sight, 0 for everybody else.</param>
        /// <param name="glow">The red glow of the barrel, 0..1 (<see cref="LR2GunFx.GlowLevel"/>): full waves only with the glow.</param>
        public void Tick(float dt, float heat, float length, float radius, float ads, float glow)
        {
            if (_ps == null || dt <= 0f) return;
            Vector3 tip = _muzzle.position;
            Vector3 v = _hasLastPos ? (tip - _lastPos) / dt : Vector3.zero;
            if (v.sqrMagnitude > 900f) v = Vector3.zero;     // respawn or a camera cut
            _velocity = Vector3.Lerp(_velocity, v, 1f - Mathf.Exp(-14f * dt));
            _lastPos = tip;
            _hasLastPos = true;

            float t = Mathf.Clamp01((heat - StartHeat) / (FullHeat - StartHeat));
            float level = t * t * (3f - 2f * t) * Mathf.Lerp(MildShare, 1f, Mathf.Clamp01(glow / 0.12f));
            if (level > 0f && LR2ParticleLightSync.HasView &&
                (LR2ParticleLightSync.ViewNear(tip) - tip).sqrMagnitude > MaxDistance * MaxDistance) level = 0f;
            Level = level * Mathf.Clamp01(1f - 1.8f * ads);

            if (level <= 0f)
            {
                _accumulator = 0f;
                if (_ps.isPlaying && _ps.particleCount == 0) _ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            if (!_ps.isPlaying) _ps.Play();

            // Going into the sight fades the air that is already there too, not only what still leaves the barrel.
            float strength = Mathf.Clamp01(1f - 1.8f * ads);
            if (!Mathf.Approximately(strength, _strength))
            {
                _strength = strength;
                _mpb.SetFloat(StrengthId, strength);
                _renderer.SetPropertyBlock(_mpb);
            }
            _renderer.enabled = strength > 0.001f;

            float still = 1f - Mathf.Clamp01(_velocity.magnitude / BlownAwaySpeed);
            _accumulator = Mathf.Min(_accumulator + BlobsPerSecond * dt, 6f);
            Vector3 back = -_muzzle.forward;
            Vector3 drift = _velocity * 0.35f;               // part of the air comes along with the gun
            while (_accumulator >= 1f)
            {
                _accumulator -= 1f;
                float along = Random.value;
                along *= along;                              // hottest at the muzzle end
                Vector2 side = Random.insideUnitCircle * 0.05f;
                _emit.position = tip + back * (along * length) + Vector3.up * radius;
                _emit.velocity = drift + new Vector3(side.x, Random.Range(0.25f, 0.39f), side.y);
                _emit.startLifetime = Random.Range(0.34f, 0.54f);
                _emit.startSize = Random.Range(0.075f, 0.115f) + radius;
                _emit.startColor = new Color(1f, 1f, 1f, Mathf.Clamp01(level * still * 0.55f));
                _ps.Emit(_emit, 1);
            }
        }

        public void Clear()
        {
            if (_ps != null) _ps.Clear(true);
            _accumulator = 0f;
            _hasLastPos = false;
            _velocity = Vector3.zero;
            Level = 0f;
        }
    }
}
