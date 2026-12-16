using System;
using System.Collections.Generic;
using Demo.Scripts.Runtime.AttachmentSystem;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.Weapons
{
    /// <summary>
    /// B258: the camera behind the lens of a magnifying scope. It draws the scene a second time. That costs the processor about as much as the
    /// whole normal picture, and the camera used to run for as long as the gun was out, so a player who picked the ACOG played at half the
    /// frame rate even without aiming.
    /// <list type="bullet">
    /// <item>It now runs from the moment the player raises the sight until the gun is back at the hip. A real eyepiece shows nothing from
    /// there either: the eye is outside the beam, and one sees the dark coated glass. The shader shows that (<c>_Live</c>).</item>
    /// <item>Its effects are cut to the ones that can be seen in the lens. Bloom, grain, flares, blur and the rest run on the main picture
    /// anyway, and the lens is part of that. DLSS for the lens was tried and brought nothing: two views keep the processor busy for longer
    /// than the card needs for the lens.</item>
    /// <item>Its brightness starts settled: the camera's history is dropped when it wakes up, and HDRP then measures the scene at once
    /// instead of creeping there.</item>
    /// </list>
    /// Scripted runs (the bench) keep the camera as it was.
    /// </summary>
    internal sealed class LR2ScopeView
    {
        // run by the main camera over the whole picture, or not visible in a lens of a few hundred pixels
        internal static readonly FrameSettingsField[] NotSeen =
        {
            FrameSettingsField.CustomPass, FrameSettingsField.CustomPostProcess, FrameSettingsField.Distortion, FrameSettingsField.RoughDistortion,
            FrameSettingsField.DepthOfField, FrameSettingsField.MotionBlur, FrameSettingsField.PaniniProjection, FrameSettingsField.Bloom,
            FrameSettingsField.LensFlareScreenSpace, FrameSettingsField.LensFlareDataDriven, FrameSettingsField.LensDistortion,
            FrameSettingsField.ChromaticAberration, FrameSettingsField.Vignette, FrameSettingsField.FilmGrain, FrameSettingsField.ContactShadows,
            FrameSettingsField.SubsurfaceScattering, FrameSettingsField.Transmission, FrameSettingsField.AfterPostprocess, FrameSettingsField.Water,
            // hard to see through a lens and dear: the light of the sun and the bounce light stay ray traced, so the picture fits what the bare eye sees
            FrameSettingsField.Volumetrics, FrameSettingsField.SSAO, FrameSettingsField.SSR, FrameSettingsField.TransparentSSR,
        };

        private static readonly int LiveId = Shader.PropertyToID("_Live");

        /// <summary>False in scripted runs: there the camera runs as it always did.</summary>
        internal static bool Enabled => s_enabled ??= !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2ScopeView");
        private static bool? s_enabled;

        internal readonly Camera Camera;
        private readonly HDAdditionalCameraData _hd;
        private readonly Renderer _lens;
        private MaterialPropertyBlock _block;
        private int _drawn;
        private float _live = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; }

        internal LR2ScopeView(Camera camera)
        {
            Camera = camera;
            camera.TryGetComponent(out _hd);
            var scope = camera.GetComponentInParent<ScopeAttachment>(true);
            if (scope != null) _lens = Lens(scope.transform);
            if (Enabled) Lighten(_hd, NotSeen);
        }

        private static Renderer Lens(Transform scope)
        {
            foreach (var r in scope.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.shader != null && m.shader.name == "LR2/PipScope") return r;
            return null;
        }

        /// <summary>Switches the named features off for this camera; everything else stays as the quality level has it.</summary>
        internal static void Lighten(HDAdditionalCameraData hd, IEnumerable<FrameSettingsField> off)
        {
            if (hd == null) return;
            hd.renderingPathCustomFrameSettingsOverrideMask = default;
            hd.customRenderingSettings = true;
            foreach (var f in off)
            {
                hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
                hd.renderingPathCustomFrameSettings.SetEnabled(f, false);
            }
        }

        /// <param name="looked">This is the sight of the gun the player holds.</param>
        /// <param name="aiming">The player is raising the sight or looking through it.</param>
        /// <param name="raised">0 at the hip, 1 with the sight in front of the eye.</param>
        internal void Tick(bool looked, bool aiming, float raised)
        {
            if (Camera == null) return;
            bool on = looked && (!Enabled || aiming || raised > 0.02f);
            if (Camera.enabled != on)
            {
                Camera.enabled = on;
                _drawn = 0;
                if (on && Enabled) HDCamera.GetOrCreate(Camera).Reset();
            }
            else if (on) _drawn++;
            if (!Enabled || _lens == null) return;
            // the picture is right from the third frame on; the eye meets the beam in the second half of the movement
            float live = on && _drawn >= 3 ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.7f, raised)) : 0f;
            if (Mathf.Abs(live - _live) < 0.002f) return;
            _live = live;
            _block ??= new MaterialPropertyBlock();
            _lens.GetPropertyBlock(_block);
            _block.SetFloat(LiveId, live);
            _lens.SetPropertyBlock(_block);
        }
    }
}
