using System.Collections.Generic;
using LR2.Characters;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.FX
{
    /// <summary>
    /// 12-19 (user: "in bf6, when gun is fired, due to the muzzle flash the player glows orange... take a look and try to implement
    /// something similar for us too. non rt."): every shot of the soldier whose eyes the camera uses lights that soldier's own gun,
    /// gloves and sleeves orange for a few frames. One point light just behind the muzzle, no shadows, no fog, that touches only the
    /// shooter: it lights its own rendering layer (<see cref="ShooterBit"/>), which the shooter's renderers are given, so walls and
    /// other soldiers keep only the gun's ordinary flash light (MuzzleFlash). That ordinary light (a few thousand lumens) shows at
    /// night and indoors but is lost in the sun; this one is set from the light around the player (sun, its share under a roof, sky:
    /// <see cref="LR2ParticleLightSync.SceneLux"/>), so the glow reads at noon as well as at night. It peaks on the shot and is gone in
    /// about 60 ms: automatic fire flickers, a single shot blinks. A suppressed shot glows a tenth as much, its first round a third.
    /// <c>-lr2NoShooterGlow</c> turns it off; <c>-lr2ShooterGlow X</c> scales it (default 1); <c>-lr2ShooterGlowFloor 0</c> drops the
    /// least value of 12-26.
    /// </summary>
    public sealed class LR2ShooterGlow : MonoBehaviour
    {
        /// <summary>"Light Layer 5": the shooter's own renderers (6 is the neural look's soldiers, 7 the gun's colour pickup).</summary>
        public const uint ShooterBit = 1u << 5;

        // the light on the gloves, as a share of the light already falling on the player: at the hip, and in the sight (the flash
        // is smaller there and the player is looking through it)
        private const float Hip = 1.6f, Ads = 0.8f;
        // the light stands where the flash is, a hand ahead of the muzzle (at 4 cm from the barrel the review found the front of the gun
        // would burn white: 1 / d^2), and is set for the support hand, about 0.8 m behind it
        private const float Ahead = 0.25f, Above = 0.05f, HandDistance = 0.8f;
        private const float Range = 1.8f, Decay = 0.06f, MaxCandela = 60000f;
        private static readonly Color Colour = new Color(1f, 0.5f, 0.17f);   // powder flash: orange, a little yellow at the core

        public static bool Enabled =>
            !LR2RunFlags.HasFlag("-lr2NoShooterGlow")
            && ((!LR2RunFlags.HasFlag("-lr2AimBench") && !LR2GraphicsCli.LegacyLighting)
                || LR2RunFlags.HasFlag("-lr2Look")
                || LR2RunFlags.HasFlag("-lr2ShooterGlow"));
        private static float s_scale = -1f, s_floor = -1f;
        // 12-26: under a roof and in the dark the light measured round the player (a tenth of the open sky indoors) is far less than
        // what the picture is exposed for, and the glow could not be seen at all on pair pictures (some 200 to 700 cd). The least
        // it now is, at the hip; in the sight a little over half. In the sun the measured light is far above it.
        private const float FloorCandela = 12000f, FloorAds = 0.55f;
        private static LR2ShooterGlow s_instance;

        private Light _light;
        private Transform _muzzle, _owner;
        private float _peak, _at;
        private readonly HashSet<Renderer> _dressed = new HashSet<Renderer>();
        private readonly List<Renderer> _found = new List<Renderer>(64);

        /// <summary>Pulses lit so far (checks).</summary>
        public static int Pulses { get; private set; }
        /// <summary>Candela of the last pulse at its peak (checks).</summary>
        public static float LastPeak { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_instance = null; s_scale = -1f; s_floor = -1f; Pulses = 0; LastPeak = 0f; }

        /// <summary>One shot of <paramref name="owner"/>, who is seen from their own eyes. <paramref name="share"/>: 1 for an open
        /// muzzle, less for a suppressed one; <paramref name="ads"/> 0 at the hip to 1 in the sight.</summary>
        public static void Shot(SoldierController owner, Transform muzzle, Transform item, float share, float ads)
        {
            if (!Enabled || owner == null || muzzle == null || share <= 0f) return;
            if (s_scale < 0f) s_scale = Mathf.Max(0f, LR2RunFlags.Number("-lr2ShooterGlow", 1f));
            if (s_scale <= 0f) return;
            if (s_instance == null)
            {
                var go = new GameObject("[LR2 Shooter Glow]");
                DontDestroyOnLoad(go);
                s_instance = go.AddComponent<LR2ShooterGlow>();
            }
            s_instance.Pulse(owner, muzzle, item, share, ads);
        }

        private void Awake()
        {
            _light = gameObject.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.range = Range;
            _light.shadows = LightShadows.None;
            _light.lightUnit = LightUnit.Candela;
            _light.color = Colour;
            _light.intensity = 0f;
            _light.enabled = false;
            var data = gameObject.AddComponent<HDAdditionalLightData>();
            data.affectsVolumetric = false;
            data.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)ShooterBit;
        }

        private void Pulse(SoldierController owner, Transform muzzle, Transform item, float share, float ads)
        {
            if (owner.transform != _owner) { _owner = owner.transform; _dressed.Clear(); Dress(_owner); }
            // the gun every shot: a suppressor, sight or copy added since the last one gets the layer too (review 12-19)
            if (item != null) Dress(item);
            float vary = Random.Range(0.8f, 1f);     // one draw, as before: the random stream is play's too
            float lux = LR2ParticleLightSync.SceneLux * Mathf.Lerp(Hip, Ads, Mathf.Clamp01(ads)) * share * s_scale * vary;
            if (s_floor < 0f) s_floor = Mathf.Max(0f, LR2RunFlags.Number("-lr2ShooterGlowFloor", FloorCandela));
            float floor = s_floor * Mathf.Lerp(1f, FloorAds, Mathf.Clamp01(ads)) * share * s_scale * vary;
            _peak = Mathf.Min(Mathf.Max(lux * HandDistance * HandDistance, floor), MaxCandela);
            _at = Time.time;
            _muzzle = muzzle;
            Place();
            _light.intensity = _peak;
            _light.enabled = _peak > 1f;
            Pulses++;
            LastPeak = _peak;
        }

        private void LateUpdate()
        {
            if (!_light.enabled) return;
            float t = (Time.time - _at) / Decay;
            if (t >= 1f || _muzzle == null) { _light.enabled = false; return; }
            float k = 1f - t;
            _light.intensity = _peak * k * k;
            Place();
        }

        // ahead of the muzzle, a little above the barrel: the front and top of the gun and the backs of the gloves catch it
        private void Place() => transform.position = _muzzle.position + _muzzle.forward * Ahead + Vector3.up * Above;

        /// <summary>Gives every renderer of <paramref name="root"/> the shooter's light layer (kept for good: another soldier's renderers
        /// on it would only be lit when that soldier is seen from their own eyes and fires).</summary>
        private void Dress(Transform root)
        {
            if (_dressed.Count > 1024) _dressed.Clear();   // guns long gone fill it over a match; dressing one again does no harm
            root.GetComponentsInChildren(true, _found);
            foreach (var r in _found)
            {
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer || !_dressed.Add(r)) continue;
                r.renderingLayerMask |= ShooterBit;
            }
        }
    }
}
