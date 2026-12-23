// Lead Rush II - anti-aliasing for the view camera (B43, user 2026-11-17: "enable TAA? edges are sharp").
// TAA was already on, but the builder set taaSharpenStrength 0.65, which brings crisp, stair-stepped edges back. This applies
// the LR2Settings.AntiAliasing mode with softer TAA values to the local player's camera and the menu camera.

using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.Characters
{
    public sealed class ViewCameraQuality : MonoBehaviour
    {
        [Header("TAA (used when Anti-Aliasing = TAA)")]
        [Tooltip("Post-TAA sharpening. 0.65 (the old value) looked aliased; 0.25-0.35 keeps texture detail without stair-steps.")]
        [Range(0f, 1f)] public float taaSharpen = 0.3f;
        [Tooltip("Sharpening of the history buffer.")]
        [Range(0f, 1f)] public float taaHistorySharpening = 0.15f;
        [Tooltip("Higher = less shimmer on thin and specular edges.")]
        [Range(0f, 1f)] public float taaAntiFlicker = 0.7f;
        [Tooltip("Higher = smoother (more history), lower = less ghosting.")]
        [Range(0.6f, 0.95f)] public float taaBaseBlend = 0.9f;

        private Camera _applied, _appliedMain, _appliedRight;
        private int _appliedMode = -1;
        private int _appliedUpscaler = -1;
        private int _appliedActiveKind = -1;
        private int _appliedScaleStep = -1;
        private float _nextCheck;

        private void OnEnable()
        {
            LR2Settings.Changed += Invalidate;
            UpscalerBackend.GovernorScaleChanged += Invalidate;
        }

        private void OnDisable()
        {
            LR2Settings.Changed -= Invalidate;
            UpscalerBackend.GovernorScaleChanged -= Invalidate;
        }

        private void Invalidate() { _nextCheck = 0f; _appliedMode = -1; _appliedUpscaler = -1; _appliedActiveKind = -1; _appliedScaleStep = -1; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindAnyObjectByType<ViewCameraQuality>() != null) return;
            var go = new GameObject("LR2_ViewCameraQuality");
            DontDestroyOnLoad(go);
            go.AddComponent<ViewCameraQuality>();
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.5f;

            int mode = LR2Settings.AntiAliasing;
            int upscaler = (int)UpscalerBackend.RequestedKind;   // command-line pin, bench pin and Auto are settled there
            int activeKind = (int)UpscalerBackend.ActiveKind;
            int scaleStep = (int)UpscalerBackend.EffectiveQuality;
            var local = Combatant.FindLocalPlayer();
            var sc = local != null ? local.GetComponent<SoldierController>() : null;
            Camera view = sc != null && sc.ViewCamera != null && sc.ViewCamera.targetTexture == null ? sc.ViewCamera : null;
            Camera main = Camera.main;
            if (main != null && main.targetTexture != null) main = null;
            Camera right = LR2.Game.SideBySideView.RightCamera;     // until 12-22 only the left half got the player's setting
            if (view == _applied && main == _appliedMain && right == _appliedRight && mode == _appliedMode && upscaler == _appliedUpscaler && activeKind == _appliedActiveKind && scaleStep == _appliedScaleStep) return;

            if (view != null) Apply(view, mode, upscaler);
            if (main != null && main != view) Apply(main, mode, upscaler);
            if (right != null) Apply(right, mode, upscaler);
            _applied = view;
            _appliedMain = main;
            _appliedRight = right;
            _appliedMode = mode;
            _appliedUpscaler = upscaler;
            _appliedActiveKind = activeKind;
            _appliedScaleStep = scaleStep;
        }

        private void Apply(Camera cam, int mode, int upscaler)
        {
            UpscalerBackend.ApplyToCamera(cam, mode, upscaler, taaSharpen, taaHistorySharpening, taaAntiFlicker, taaBaseBlend);
        }
    }
}
