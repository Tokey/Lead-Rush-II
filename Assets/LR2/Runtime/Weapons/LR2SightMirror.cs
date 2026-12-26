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
    /// <para>12-22 19:22 (user: "Is there any way to improve light while looked through the ads and holo? Like night driving glass. We
    /// already have yellow tone, just make the scene a bit brighter through the lens"; before: "make sure the bright version doesn't get
    /// ruined"): in the dark the raised glass lets through <see cref="NightGain"/> times the light, in the same warm tone. The filter
    /// multiplies the picture before the tone curve, so more than 1 is possible. It comes with the night (<see cref="LR2.World.WeatherSystem.Night"/>
    /// 0.25 to 0.8, as the light on the soldiers) and with the sight; by day and at the hip it is exactly 1. "Or maybe soldiers
    /// more env less" (19:24): so the glass itself gives only a little, and the light on the soldiers rises while it is raised
    /// (<see cref="Raised"/>, read by <see cref="LR2.World.LR2SoldierRim"/>).</para>
    /// <para>12-22 20:30 (user: "the rds and holo, when not ads, insted of making them look yello, make them look purple/blusih
    /// iridecent optics type, and when looked through, keep current", "instead of making the entire game brighter, when ads, just make
    /// the ads sight bright, keep rest as is"): the warm filter is there with the sight raised only. At the hip the glass is a coated
    /// optic: a clear, faintly cool filter, a thin film that shines blue, violet and pink (<c>_Film</c> in the shader), and a mirror
    /// light whose colour follows the angle it is seen at. In the dark the raised glass makes up for the brightness the picture no
    /// longer gains (<see cref="LR2.World.LR2AimExposure"/>).</para>
    /// <para>12-22 21:00 (user, with a picture of a coated scope lens: "the optics should look like this. the glare. current glare looks
    /// cheap"; "increase the contrast of the view too. lil bit"): the glare is worked out in the pane's shader now, as a bulged lens
    /// with two coated faces in a tube; the lit mirror only keeps the glints of the sun and the lamps. The raised glass adds a
    /// little contrast. The scope lens gets the same coating at the hip (<see cref="LR2ScopeView"/>).</para>
    /// Off: <c>-lr2NoSightMirror</c>. Automated runs have it only with <c>-lr2ScopeView</c>, like the scope glass.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LR2SightMirror : MonoBehaviour
    {
        public const string OffFlag = "-lr2NoSightMirror";
        private const string PaneName = "LR2_SightGlass", MirrorName = "Glass Mirror";
        private const float HipFrom = 0.36f, AimedAt = 0.22f;      // metres from the eye to the pane
        private static readonly Color HipFront = new Color(0.02f, 0.04f, 0.13f, 1f), HipSlant = new Color(0.07f, 0.03f, 0.14f, 1f), Aimed = new Color(0f, 0f, 0f, 1f);
        private const float MirrorOffAt = 0.4f;     // share of the way into the sight where the mirror is switched off
        // the pane (LR2/SightGlass): filter and sheen; alpha = how much of each
        private static readonly Color PaneTint = new Color(0.99f, 0.975f, 0.92f, 1f), PaneSheen = new Color(0.020f, 0.030f, 0.055f, 1f);
        private const float TintAimed = 1f, SheenAimed = 0f;
        /// <summary>How much brighter the scene is through the raised glass in full darkness (<c>-lr2SightNight</c>, 1 = off).</summary>
        private static readonly float NightGain = Mathf.Clamp(LR2RunFlags.Number("-lr2SightNight", 2.2f), 1f, 4f);
        /// <summary>How far the player looks through a see-through sight now: 0 at the hip or with another sight, 1 with the glass before the eye.</summary>
        public static float Raised => !Plain && Time.frameCount - s_raisedFrame <= 1 ? s_raised : 0f;
        /// <summary>The glass as it was before 12-22 (test pictures without and with).</summary>
        public static bool Plain;
        private static float s_raised, s_glassHalf;
        private static Vector3 s_glassAt;
        /// <summary>Is <paramref name="place"/> seen through the raised glass? 1 inside its opening, 0 a little outside.</summary>
        public static float Through(Vector3 eye, Vector3 place)
        {
            if (Raised <= 0f) return 0f;
            Vector3 glass = s_glassAt - eye;
            float half = Mathf.Atan2(s_glassHalf, Mathf.Max(glass.magnitude, 0.05f)) * Mathf.Rad2Deg;
            return Mathf.InverseLerp(half * 1.15f, half * 0.9f, Vector3.Angle(glass, place - eye));
        }
        private static int s_raisedFrame = -10;
        private static readonly int SpecId = Shader.PropertyToID("_SpecularColor"), TintId = Shader.PropertyToID("_Tint"), SheenId = Shader.PropertyToID("_Sheen"), FilmId = Shader.PropertyToID("_Film");
        private static readonly int CoatId = Shader.PropertyToID("_Coat"), ContrastId = Shader.PropertyToID("_Contrast"), RoundId = Shader.PropertyToID("_Round");
        // 12-26, realism: the window of a sight is one thin pane, not a lens down a tube. It mirrors less than half of what a scope
        // does and darkens what is behind it only a little, so the place shows through the purple and blue. -lr2SolidSight: as before.
        // The sunlit place washed that out, so by day it mirrors and tints a little more; in the dark it is as it was.
        private static readonly bool s_solid = LR2RunFlags.HasFlag("-lr2SolidSight");
        private static readonly float FilmDay = LR2RunFlags.Number("-lr2SightFilm", s_solid ? 1f : 0.75f), FilmNight = (s_solid ? 0.8f : 0.64f) * FilmDay;    // times what the coated lens mirrors; that light fits the place by itself
        private static readonly float HipCoat = s_solid ? 1f : 0.2f;
        private static readonly Color HipFilter = s_solid ? new Color(0.86f, 0.86f, 1f, 1f) : new Color(0.90f, 0.89f, 1f, 1f);
        /// <summary>Contrast added to the view through the raised glass (<c>-lr2SightContrast</c>, 0 = off).</summary>
        private static readonly float Contrast = Mathf.Clamp01(LR2RunFlags.Number("-lr2SightContrast", 0.25f));
        private float _round = 2f;

        // 12-25: off. Seen from the hip it laid a few per cent of the whole sky over the glass, plain and white: before a dark place that hid
        // the coating ("make them look purple/blusih iridecent optics type"). The coated lens in the pane's shader is the look; -lr2SightGlint gives it back.
        private static readonly bool s_noGlint = !LR2RunFlags.HasFlag("-lr2SightGlint");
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
        private float _shown = -1f, _shownDark = -1f, _slant;
        // B321: a copy of the gun in the killcam has no gun script; the replay gives the aim
        private bool _replay;
        private float _replayAim;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; s_eye = null; s_nearFrame = -1; Count = 0; Nearest = -1f; Plain = false; s_raised = 0f; s_raisedFrame = -10; }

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
                mirror._round = Shape(mesh.sharedMesh);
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
                if (m.TryGetComponent<MeshFilter>(out var mf)) m._round = Shape(mf.sharedMesh);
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
            if (s_eye != null && aimed > 0.01f && (s_eye.transform.position - transform.position).sqrMagnitude < 0.36f * 0.36f) 
            {
                s_raised = aimed;
                s_raisedFrame = Time.frameCount;
                var box = (_pane != null ? _pane : _renderer).bounds;
                s_glassAt = box.center;
                s_glassHalf = Mathf.Max(box.extents.x, box.extents.y, box.extents.z);
            }
            // the colour of the coating follows the angle it is seen at (0 straight, 1 from 60 degrees on)
            float slant = s_eye != null && aimed < 0.99f ? Mathf.InverseLerp(1f, 0.5f, Mathf.Abs(Vector3.Dot((s_eye.transform.position - transform.position).normalized, transform.forward))) : 0f;
            if (Mathf.Abs(slant - _slant) > 0.03f) { _slant = slant; _shown = -1f; }
            if (Mathf.Abs(aimed - _shown) < 0.01f && Mathf.Abs(Dark - _shownDark) < 0.01f) return;
            Show(aimed);
        }

        /// <summary>2 for a round opening (red dot), 5 for the window of a holographic sight: from how much wider than high it is.</summary>
        private static float Shape(Mesh pane)
        {
            Vector3 s = pane != null ? pane.bounds.size : Vector3.one;
            return Mathf.Lerp(2f, 5f, Mathf.InverseLerp(1.08f, 1.25f, Mathf.Max(s.x, s.y) / Mathf.Max(Mathf.Min(s.x, s.y), 1e-5f)));
        }

        /// <summary>0 by day, 1 in full darkness.</summary>
        private static float Dark => Plain || LR2.World.WeatherSystem.Instance == null ? 0f
            : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.8f, LR2.World.WeatherSystem.Night));

        private void Show(float aimed)
        {
            _shown = aimed;
            _shownDark = Dark;
            _block ??= new MaterialPropertyBlock();
            float m = Mathf.Clamp01(aimed / MirrorOffAt);
            _renderer.enabled = m < 0.999f && !s_noGlint;
            _block.SetColor(SpecId, Color.Lerp(Color.Lerp(HipFront, HipSlant, _slant), Aimed, m * m * (3f - 2f * m)));
            _renderer.SetPropertyBlock(_block);
            if (_pane == null) return;
            _paneBlock ??= new MaterialPropertyBlock();
            var t = Color.Lerp(HipFilter, PaneTint, aimed); t.a = Mathf.Lerp(1f, TintAimed, aimed);
            float gain = Mathf.Lerp(1f, NightGain, aimed * _shownDark);
            if (gain > 1.001f) { float a = t.a; t = (t.linear * gain).gamma; t.a = a; }
            var sh = PaneSheen; sh.a = Mathf.Lerp(1f, SheenAimed, aimed);
            _paneBlock.SetColor(TintId, t);
            _paneBlock.SetColor(SheenId, sh);
            _paneBlock.SetFloat(FilmId, Plain ? 0f : Mathf.Lerp(FilmDay, FilmNight, _shownDark) * (1f - m) * (1f - m));
            _paneBlock.SetFloat(CoatId, Plain ? 0f : HipCoat * (1f - m) * (1f - m));
            _paneBlock.SetFloat(ContrastId, Plain ? 0f : Contrast * aimed);
            _paneBlock.SetFloat(RoundId, _round);
            _pane.SetPropertyBlock(_paneBlock);
        }
    }
}
