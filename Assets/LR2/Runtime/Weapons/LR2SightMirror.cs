using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// B297 (user 12-18, on the picture of the scope glass of B294: "do this but transparent do the holo... oo, but that should
    /// be seethrougj"): the window of a see-through sight (holographic sight, red dot) mirrors the place the way the scope lens
    /// does, and stays clear. The sight builder cuts a pane to the opening of every such sight (<c>LR2_SightGlass</c>, B234: a
    /// mild tint). This adds a second surface on that pane: HDRP Lit glass that is transparent and keeps its mirror light (a
    /// pane that lets everything through and adds what it mirrors: the sky, the reflection probes of the place, and the glints
    /// of the sun, the lamps and the muzzle flash).
    /// <para>How much it mirrors follows the distance of the eye. At the hip (the eye 40 cm and more from the pane) about a
    /// fifth of the light, with a little violet, as the scope lens. With the eye behind the sight the share falls to a thirtieth:
    /// a veil of mirrored sky over the target would be wrong for aiming.</para>
    /// HDRP traces reflection rays for surfaces that are not see-through only, so this pane is not ray traced; the scope lens is.
    /// Off: <c>-lr2NoSightMirror</c>. Automated runs have it only with <c>-lr2ScopeView</c>, like the scope glass.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LR2SightMirror : MonoBehaviour
    {
        public const string OffFlag = "-lr2NoSightMirror";
        private const string PaneName = "LR2_SightGlass", MirrorName = "Glass Mirror";
        private const float HipFrom = 0.36f, AimedAt = 0.22f;      // metres from the eye to the pane
        private static readonly Color Hip = new Color(0.22f, 0.19f, 0.25f, 1f), Aimed = new Color(0.035f, 0.035f, 0.04f, 1f);
        private static readonly int SpecId = Shader.PropertyToID("_SpecularColor");

        internal static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag(OffFlag) && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2ScopeView"));
        private static bool? s_enabled;
        private static Camera s_eye;
        private static int s_nearFrame = -1;
        /// <summary>Checks: mirrors made, and the distance from the eye to the nearest mirror in the last frame one was seen.</summary>
        public static int Count { get; private set; }
        public static float Nearest { get; private set; } = -1f;

        private Renderer _renderer;
        private MaterialPropertyBlock _block;
        private float _shown = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; s_eye = null; s_nearFrame = -1; Count = 0; Nearest = -1f; }

        /// <summary>Gives every sight pane under <paramref name="gun"/> its mirror, once. Returns how many were added.</summary>
        public static int Attach(Transform gun)
        {
            if (gun == null || !Enabled) return 0;
            var lib = LR2.FX.LR2FxLibrary.Instance;
            if (lib == null || lib.sightMirror == null) return 0;
            // hud23: the pane must not write depth, or the tracers, flashes and drops behind the window vanish (see the builder)
            if (lib.sightMirror.GetShaderPassEnabled("TransparentDepthPrepass")) lib.sightMirror.SetShaderPassEnabled("TransparentDepthPrepass", false);
            int made = 0;
            foreach (var pane in gun.GetComponentsInChildren<Transform>(true))
            {
                if (pane.name != PaneName || pane.Find(MirrorName) != null) continue;
                if (!pane.TryGetComponent<MeshFilter>(out var mesh) || mesh.sharedMesh == null) continue;
                var go = new GameObject(MirrorName) { layer = pane.gameObject.layer };
                go.transform.SetParent(pane, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = lib.sightMirror;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                if (pane.TryGetComponent<Renderer>(out var paneRenderer)) r.renderingLayerMask = paneRenderer.renderingLayerMask;
                go.AddComponent<LR2SightMirror>()._renderer = r;
                made++;
            }
            Count += made;
            return made;
        }

        private void LateUpdate()
        {
            if (_renderer == null || !_renderer.isVisible) return;
            if (s_eye == null || !s_eye.isActiveAndEnabled) s_eye = Camera.main;
            if (s_eye == null) return;
            float d = Vector3.Distance(s_eye.transform.position, transform.position);
            if (s_nearFrame != Time.frameCount) { s_nearFrame = Time.frameCount; Nearest = d; }
            else if (d < Nearest) Nearest = d;
            float aimed = Mathf.InverseLerp(HipFrom, AimedAt, d);
            if (Mathf.Abs(aimed - _shown) < 0.01f) return;
            _shown = aimed;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(SpecId, Color.Lerp(Hip, Aimed, aimed));
            _renderer.SetPropertyBlock(_block);
        }
    }
}
