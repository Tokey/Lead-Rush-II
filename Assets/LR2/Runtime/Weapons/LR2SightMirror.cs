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
    /// <para>hud26 (user 12-18 05:4x: "the visibilty got poor because of the yello tint. when looking through make the glare very
    /// minimal, have the glare when not ads... also make it look like it has that anti reflective coating bluish tint too"):
    /// the pane's filter is no longer warm. It lets through 96.5, 98 and 100 percent of red, green and blue (a faint cool cast,
    /// as coated glass), at the hip, and half as much of it with the eye behind the sight. The mirror light is blue like an
    /// anti-reflective coating: a fifth at the hip, and almost none when aiming (a two-hundredth). The pane's own sheen fades
    /// the same way. Set per sight with property blocks, so the sight assets need no rebuild.</para>
    /// <para>hud28 (user 12-18 06:00 and 06:02: "the rds, holo glare is still therer on the build, and i dont see blue light filder shine
    /// too", "glare is extreme when there is sunlight and almost nothing can be seen. when looked through it should be more clear
    /// not less. should be more contrasty like real life."): the aimed state came from the distance to <c>Camera.main</c>, which
    /// at the hip was 0.29 to 0.32 m, inside the 0.36 m where the fade began (the hip shine ran at half), and which depends on
    /// which camera carries the tag. It now follows the gun's own aiming (<see cref="LR2Firearm.AdsEased"/>; the distance only
    /// for a pane without a gun). Halfway into the sight the mirror is switched off: a lit pane with smoothness 0.95 turns the
    /// sun into a glare at any share. Aimed, the pane keeps no sheen.</para>
    /// <para>hud29 (user 12-18 06:07: "also uv blue tint"): a blue filter (90, 95, 100 percent). hud30 (user 06:14 and 06:15: "it
    /// should be a lot when not ads, and should decrease to almost 0 when on adsm, when ads it should just havbe a yellow filter,
    /// no glare", "clear yellow/warm filter, glare only when not ads."): a clear warm filter (99, 97.5, 92 percent of red, green
    /// and blue) at the hip and aimed; the blue is in the glare only, which is stronger at the hip and gone 40 percent of the way
    /// into the sight.</para>
    /// Off: <c>-lr2NoSightMirror</c>. Automated runs have it only with <c>-lr2ScopeView</c>, like the scope glass.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LR2SightMirror : MonoBehaviour
    {
        public const string OffFlag = "-lr2NoSightMirror";
        private const string PaneName = "LR2_SightGlass", MirrorName = "Glass Mirror";
        private const float HipFrom = 0.36f, AimedAt = 0.22f;      // metres from the eye to the pane
        private static readonly Color Hip = new Color(0.16f, 0.22f, 0.42f, 1f), Aimed = new Color(0f, 0f, 0f, 1f);
        private const float MirrorOffAt = 0.4f;     // share of the way into the sight where the mirror is switched off
        // the pane (LR2/SightGlass): filter and sheen; alpha = how much of each
        private static readonly Color PaneTint = new Color(0.99f, 0.975f, 0.92f, 1f), PaneSheen = new Color(0.020f, 0.030f, 0.055f, 1f);
        private const float TintAimed = 1f, SheenAimed = 0f;
        private static readonly int SpecId = Shader.PropertyToID("_SpecularColor"), TintId = Shader.PropertyToID("_Tint"), SheenId = Shader.PropertyToID("_Sheen");

        internal static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag(OffFlag) && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2ScopeView"));
        private static bool? s_enabled;
        private static Camera s_eye;
        private static int s_nearFrame = -1;
        /// <summary>Checks: mirrors made, and the distance from the eye to the nearest mirror in the last frame one was seen.</summary>
        public static int Count { get; private set; }
        public static float Nearest { get; private set; } = -1f;

        private Renderer _renderer, _pane;
        private LR2Firearm _gun;
        private MaterialPropertyBlock _block, _paneBlock;
        private float _shown = -1f;
        // B321: a copy of the gun in the killcam has no gun script; the replay gives the aim
        private bool _replay;
        private float _replayAim;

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
                var mirror = go.AddComponent<LR2SightMirror>();
                mirror._renderer = r;
                mirror._gun = gun.GetComponentInParent<LR2Firearm>();
                if (pane.TryGetComponent<Renderer>(out var pr) && pr.sharedMaterial != null && pr.sharedMaterial.HasProperty(TintId)) mirror._pane = pr;
                mirror.Show(0f);
                made++;
            }
            Count += made;
            return made;
        }

        /// <summary>
        /// B321 (user 12-18 07:24: "killcam holo sight glare is still there... all killcam stuff should be identical to player
        /// view"): the killcam copies the killer's gun and strips its scripts, so the copied pane kept the full hip glare while
        /// the killer aimed. The copy now keeps its mirrors; this binds them to the copied renderers, and <see cref="ReplayAim"/>
        /// gives them the replayed aim. Returns the mirrors (none when the copy has none).
        /// </summary>
        public static LR2SightMirror[] TakeOver(GameObject copy)
        {
            if (copy == null) return System.Array.Empty<LR2SightMirror>();
            var list = copy.GetComponentsInChildren<LR2SightMirror>(true);
            foreach (var m in list)
            {
                m._replay = true;
                m._replayAim = 0f;
                m._gun = null;
                m._renderer = m.GetComponent<Renderer>();
                var pane = m.transform.parent;
                m._pane = pane != null && pane.TryGetComponent<Renderer>(out var pr) && pr.sharedMaterial != null && pr.sharedMaterial.HasProperty(TintId) ? pr : null;
                if (m._renderer != null) m.Show(0f);
            }
            return list;
        }

        /// <summary>B321: the aim of the replayed soldier (0 at the hip, 1 through the sight) for the mirrors of its copied gun.</summary>
        public static void ReplayAim(LR2SightMirror[] mirrors, float aimed)
        {
            if (mirrors == null) return;
            foreach (var m in mirrors) if (m != null) m._replayAim = aimed;
        }

        private void LateUpdate()
        {
            if (_renderer == null) return;
            // the mirror itself is switched off while aiming, so whether the sight is in view is read from the pane
            if (_pane != null ? !_pane.isVisible : !_renderer.isVisible) return;
            if (s_eye == null || !s_eye.isActiveAndEnabled) s_eye = Camera.main;
            if (s_eye != null)
            {
                float d = Vector3.Distance(s_eye.transform.position, transform.position);
                if (s_nearFrame != Time.frameCount) { s_nearFrame = Time.frameCount; Nearest = d; }
                else if (d < Nearest) Nearest = d;
            }
            float aimed = _replay ? Mathf.Clamp01(_replayAim) : _gun != null ? Mathf.Clamp01(_gun.AdsEased)
                : s_eye != null ? Mathf.InverseLerp(HipFrom, AimedAt, Vector3.Distance(s_eye.transform.position, transform.position)) : 0f;
            if (Mathf.Abs(aimed - _shown) < 0.01f) return;
            Show(aimed);
        }

        private void Show(float aimed)
        {
            _shown = aimed;
            _block ??= new MaterialPropertyBlock();
            float m = Mathf.Clamp01(aimed / MirrorOffAt);
            _renderer.enabled = m < 0.999f;
            _block.SetColor(SpecId, Color.Lerp(Hip, Aimed, m * m * (3f - 2f * m)));
            _renderer.SetPropertyBlock(_block);
            if (_pane == null) return;
            _paneBlock ??= new MaterialPropertyBlock();
            var t = PaneTint; t.a = Mathf.Lerp(1f, TintAimed, aimed);
            var sh = PaneSheen; sh.a = Mathf.Lerp(1f, SheenAimed, aimed);
            _paneBlock.SetColor(TintId, t);
            _paneBlock.SetColor(SheenId, sh);
            _pane.SetPropertyBlock(_paneBlock);
        }
    }
}
