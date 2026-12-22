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
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int GlassUnderId = Shader.PropertyToID("_GlassUnder"), CutoffId = Shader.PropertyToID("_AlphaCutoff");
        private static readonly int LensRadiusId = Shader.PropertyToID("_LensRadius");
        /// <summary>B294: no lit glass behind the lenses; the lens shows its own dark glass as before.</summary>
        public const string NoGlassFlag = "-lr2NoScopeGlass";

        /// <summary>False in scripted runs: there the camera runs as it always did.</summary>
        internal static bool Enabled => s_enabled ??= !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2ScopeView");
        private static bool? s_enabled;

        internal readonly Camera Camera;
        private readonly HDAdditionalCameraData _hd;
        private readonly Renderer _lens;
        private readonly Renderer _glass;
        private readonly bool _ofCopy;          // the killcam's copy of a gun
        private RenderTexture _ownPicture;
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
            if (Enabled && _lens != null && !LR2RunFlags.HasFlag(NoGlassFlag)) _glass = Glass(_lens, camera.transform);
        }

        private LR2ScopeView(Camera camera, Renderer lens)
        {
            Camera = camera;
            _ofCopy = true;
            camera.TryGetComponent(out _hd);
            _lens = lens;
            if (_lens != null)
            {
                var copied = _lens.transform.Find("Lens Glass");
                if (copied != null && copied.TryGetComponent<Renderer>(out var glass)) _glass = glass;
                else if (!LR2RunFlags.HasFlag(NoGlassFlag)) _glass = Glass(_lens, camera.transform);
            }
        }

        /// <summary>
        /// The scopes of one kind share one picture, which is enough while one player looks through one scope. In the side-by-side view of
        /// the Turing test two can be open at once: there each open scope gets a picture of its own, made when it opens for the first time
        /// and given back with the gun (<see cref="Release"/>). It must not belong to a component on the gun: a dying soldier's gun is copied
        /// for the drop, and the copy took the living gun's picture with it when it was stripped (12-21).
        /// </summary>
        private void OwnPicture()
        {
            if (_ownPicture != null || _ofCopy || Camera.targetTexture == null) return;
            if (LR2.Game.SideBySideView.Instance == null && LR2.Game.ReplayStudio.Mode != LR2.Game.ReplayStudioMode.SideBySide) return;
            var shared = Camera.targetTexture;
            _ownPicture = new RenderTexture(shared.descriptor) { name = shared.name + " (own)", hideFlags = HideFlags.HideAndDontSave };
            Camera.targetTexture = _ownPicture;
            if (_lens == null) return;
            _block ??= new MaterialPropertyBlock();
            _lens.GetPropertyBlock(_block);
            _block.SetTexture(MainTexId, _ownPicture);
            _lens.SetPropertyBlock(_block);
        }

        /// <summary>The gun goes away.</summary>
        internal void Release()
        {
            if (_ownPicture == null) return;
            if (Camera != null) { Camera.enabled = false; Camera.targetTexture = null; }
            _ownPicture.Release();
            UnityEngine.Object.Destroy(_ownPicture);
            _ownPicture = null;
        }

        /// <summary>
        /// B321: the scope cameras of the killcam's copy of a gun, so the replay shows the picture in the scope as the killer saw
        /// it. The copy has no attachment scripts: the lens is the nearest LR2/PipScope renderer above the camera, and the glass
        /// made for the original gun is reused. None when the scope view is off (scripted runs).
        /// </summary>
        internal static LR2ScopeView[] ForCopy(GameObject copy)
        {
            if (copy == null || !Enabled) return Array.Empty<LR2ScopeView>();
            var views = new List<LR2ScopeView>();
            foreach (var cam in copy.GetComponentsInChildren<Camera>(true))
            {
                if (cam == null || cam.targetTexture == null) continue;
                cam.enabled = false;
                Renderer lens = null;
                for (var up = cam.transform.parent; up != null && lens == null; up = up.parent)
                {
                    lens = Lens(up);
                    if (up == copy.transform) break;
                }
                views.Add(new LR2ScopeView(cam, lens));
            }
            return views.ToArray();
        }

        /// <summary>
        /// B294 (user 12-18: "when not ads, make the acog sight reflect stuff. like glass", "faint realistic reflection.",
        /// "raytraced."): a lit glass on the plane of the lens, a third of a millimetre behind it as seen from the eye. The lens
        /// itself draws nothing while the eye is outside the beam, so the glass shows there with the reflections HDRP gives every
        /// lit surface; where the picture opens, the lens is drawn in front of it. Left out of the ray tracing scene (it is the
        /// surface that reflects, nothing has to be reflected in it twice). Null when the library has no glass material.
        /// </summary>
        private static Renderer Glass(Renderer lens, Transform away)
        {
            var lib = LR2.FX.LR2FxLibrary.Instance;
            if (lib == null || lib.scopeGlass == null) return null;
            if (!lens.TryGetComponent<MeshFilter>(out var mesh) || mesh.sharedMesh == null) return null;
            var go = new GameObject("Lens Glass");
            go.layer = lens.gameObject.layer;
            go.transform.SetParent(lens.transform, false);
            go.transform.position = lens.transform.position + away.forward * 0.0003f;
            go.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = lib.scopeGlass;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.renderingLayerMask = lens.renderingLayerMask;
            r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            float radius = 0.482f;
            foreach (var m in lens.sharedMaterials)
                if (m != null && m.HasProperty(LensRadiusId)) { radius = m.GetFloat(LensRadiusId); break; }
            var block = new MaterialPropertyBlock();
            block.SetFloat(CutoffId, 1f - radius / 0.75f);   // the alpha of the glass texture is 1 - r / 0.75 (LR2FxTextures.ScopeGlass)
            r.SetPropertyBlock(block);
            return r;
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
                if (on) OwnPicture();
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
            _block.SetFloat(GlassUnderId, _glass != null ? 1f : 0f);
            _lens.SetPropertyBlock(_block);
            if (_glass != null && _glass.enabled != live < 0.995f) _glass.enabled = live < 0.995f;
        }
    }
}
