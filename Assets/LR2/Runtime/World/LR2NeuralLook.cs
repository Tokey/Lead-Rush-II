using System.Collections.Generic;
using LR2.Characters;
using LR2.Core;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B337 (user 12-19: "Now work on simulating the non dlss graphics to match the dlss5 graphics. Do whatevers needed to be done to
    /// all textures lights filter and whatnot"). The cheap part of what DLSS 5 did to Lead Rush, measured on 40 matched frame pairs
    /// (Foundry, RTX 3080; the add-on's own before/after captures):
    /// <list type="bullet">
    /// <item>Most of the change sat on people: soldiers and arms came out darker and denser while plain walls barely moved. On the
    /// exactly matched menu frame (12-19 v5) the light uniform dropped 12-15/255 in display values from the midtones up (8 at 0.4),
    /// blue a little more than red. The mask: every soldier's renderers get rendering layer bit 6 (the held gun has bit 7 from
    /// LR2GunLightPickup), drawn before the post effects with HDRP's Unlit shader against the camera depth, so only what is seen
    /// counts; after the post effects that darkening is applied where the mask is set. (v4 did it as a contrast curve on the
    /// scene-linear picture and lifted the soldiers instead.)</item>
    /// <item>The rest of the global change is a colour table (17^3, fitted to the pairs: toe lift, softer top, more colour in the
    /// shadows, a little less blue), in the same after pass, SDR only.</item>
    /// </list>
    /// These two reproduce about a sixth of the per-pixel change; the remainder is DLSS 5 re-lighting each material, which needs its
    /// network. Cost: one depth-tested draw of the soldiers into an R8 mask and two full-screen passes (well under 1 ms).
    /// <c>-lr2NoNeuralLook</c> turns it off; <c>-lr2NeuralLook X</c> scales both parts, <c>-lr2NeuralSubject X</c> and
    /// <c>-lr2NeuralGrade X</c> each one. Test hook <c>-lr2NeuralFreeze</c>: once the match plays,
    /// the game repeatedly pauses (time scale 0) for 4.4 s, the look off for the first half and on for the second, then plays 5 s;
    /// while on it marks a 4x4 corner magenta. The DLSS 5 add-on captures about once a second, so each pause yields the very same
    /// frame with and without the look, both also through DLSS 5 (two runs never show the same view: the bots play differently).
    /// </summary>
    public sealed class LR2NeuralLook : MonoBehaviour
    {
        public const uint SubjectBit = 1u << 6, GunBit = 1u << 7;
        private const float SubjectDarken = 0.05f;     // display (sRGB 0-1) units at full mask, from the midtones up

        public static LR2NeuralLook Instance { get; private set; }
        /// <summary>B337: the look is drawn. The player can switch it off in the settings; scripted runs do not read that.</summary>
        public static bool Enabled => Allowed && (LR2RunFlags.IsAutomatedRun || LR2Settings.DeepLook);
        private static bool Allowed =>
            !LR2RunFlags.HasFlag("-lr2NoNeuralLook")
            && !LR2GraphicsCli.LegacyLighting
            && (!LR2RunFlags.HasFlag("-lr2AimBench") || LR2RunFlags.HasFlag("-lr2Look") || LR2RunFlags.HasFlag("-lr2NeuralLook"));

        private static readonly int IdSource = Shader.PropertyToID("_LR2NlSource"), IdMask = Shader.PropertyToID("_LR2NlMask"),
            IdLut = Shader.PropertyToID("_LR2NlLut"), IdSubject = Shader.PropertyToID("_LR2NlSubject"), IdGrade = Shader.PropertyToID("_LR2NlGrade"),
            IdSharpen = Shader.PropertyToID("_LR2NlSharpen");
        private static float s_sharpenPin = float.NaN, s_sharpen, s_sharpenAt = -1f;

        private Material _material, _maskMat;
        private int _maskPass = -1;
        private Texture3D _lut;
        private int _lutSize;
        private float _subject, _grade;
        private readonly HashSet<Renderer> _tagged = new HashSet<Renderer>();
        private float _nextTag;
        private RTHandle _mask;            // this frame's soldier mask (render size), or null
        private Vector2 _maskScale;
        private int _maskFrame = -1;
        private bool _test, _testOff;
        private bool Active => !_testOff;
        /// <summary>The setting: off leaves only the sharpening after the upscaler.</summary>
        private bool _look = true;
        private void ReadSetting() => _look = Enabled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instance = null; s_sharpenPin = float.NaN; s_sharpenAt = -1f; }

        /// <summary>
        /// 12-19 (user: "the game looks softer for some reason", 3440x1440 with DLSS Balanced, the governor had stepped it to
        /// Performance: 1720x720 drawn). DLSS adds no sharpening of its own any more, so the upscaled picture gets FSR 1's RCAS
        /// in this pass: more the fewer pixels are drawn (0.45 at Quality, 0.5 Balanced, 0.55 Performance). Only after DLSS or
        /// STP (TAA and FSR 1 sharpen already). <c>-lr2Sharpen X</c> pins it (0-1), <c>-lr2NoSharpen</c> turns it off; scripted
        /// runs keep their pictures as they were unless <c>-lr2Look</c> or <c>-lr2Sharpen</c>.
        /// </summary>
        public static float SharpenAmount()
        {
            if (float.IsNaN(s_sharpenPin))
                s_sharpenPin = LR2RunFlags.HasFlag("-lr2NoSharpen") ? 0f : LR2RunFlags.Number("-lr2Sharpen", -1f);
            if (s_sharpenPin >= 0f) return Mathf.Clamp01(s_sharpenPin);
            if (Time.unscaledTime < s_sharpenAt) return s_sharpen;
            s_sharpenAt = Time.unscaledTime + 0.5f;
            s_sharpen = 0f;
            if (LR2RunFlags.IsAutomatedRun && !LR2RunFlags.HasFlag("-lr2Look")) return s_sharpen;
            var kind = UpscalerBackend.ActiveKind;
            if (kind != LR2UpscalerKind.DLSS && kind != LR2UpscalerKind.STP) return s_sharpen;
            float drawn = Mathf.Clamp(UpscalerBackend.CurrentScalePercent / 100f, 0.33f, 1f);
            return s_sharpen = Mathf.Clamp(0.25f + (1f - drawn) * 0.6f, 0.25f, 0.6f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null || !Allowed) return;
            var shader = Shader.Find("Hidden/LR2/NeuralLook");
            if (shader == null) { Debug.Log("[LR2] Neural look: shader missing, off"); return; }
            var go = new GameObject("[LR2 Neural Look]") { hideFlags = HideFlags.DontSave };
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<LR2NeuralLook>();
            Instance._material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        // The targets come from HDRP's RTHandle system, which is ready only once a pass is set up (allocated at boot they came out
        // 1x1 and HDRP complained that its system started after textures existed: a black picture, 12-19 v3).
        private sealed class BeforePass : CustomPass
        {
            public RTHandle mask;
            protected override void Setup(ScriptableRenderContext renderContext, CommandBuffer cmd)
            {
                mask = RTHandles.Alloc(Vector2.one, TextureXR.slices, dimension: TextureXR.dimension, colorFormat: GraphicsFormat.R8_UNorm,
                    useDynamicScale: true, name: "LR2 Neural Look Mask");
            }
            protected override void Execute(CustomPassContext ctx) { if (Instance != null) Instance.DrawMask(ctx, mask); }
            protected override void Cleanup() { mask?.Release(); mask = null; if (Instance != null) Instance._mask = null; }
        }

        // After post-processing an upscaler (DLSS) has already made the colour buffer full display size while RTHandle scaling
        // still follows the render size, so an RTHandle copy and the default viewport covered only the render-size corner:
        // the picture came out squeezed into the bottom-left 70% with black around it (12-19 v4). This pass keeps a plain
        // texture of the colour buffer's own size, copies 1:1 and draws over the camera's whole picture. That picture starts at the
        // corner (0, 0) of the buffer for every camera: HDRP puts it into the camera's part of the screen in its last blit. Drawn at
        // the camera's place on the screen, the right half of a split screen got none of this.
        private sealed class AfterPass : CustomPass
        {
            public RenderTexture copy;
            protected override void Execute(CustomPassContext ctx) { if (Instance != null) Instance.DrawGrade(ctx, ref copy); }
            protected override void Cleanup() { if (copy != null) { copy.Release(); Object.Destroy(copy); copy = null; } }
        }

        private void Awake()
        {
            float all = LR2RunFlags.Number("-lr2NeuralLook", 1f);
            _subject = Mathf.Max(0f, LR2RunFlags.Number("-lr2NeuralSubject", 1f) * all);
            _grade = Mathf.Max(0f, LR2RunFlags.Number("-lr2NeuralGrade", 1f) * all);
            _test = LR2RunFlags.HasFlag("-lr2NeuralFreeze");
            if (_test) StartCoroutine(FreezeTest());
            ReadSetting();
            LR2Settings.Changed += ReadSetting;
            LoadLut();
            var unlit = Shader.Find("HDRP/Unlit");
            if (unlit != null)
            {
                _maskMat = new Material(unlit) { hideFlags = HideFlags.HideAndDontSave };
                // the Unlit output is multiplied by the exposure (as small as 1e-5 in daylight): a huge colour saturates the R8 mask
                _maskMat.SetColor("_UnlitColor", new Color(1e7f, 1e7f, 1e7f, 1f));
                _maskPass = _maskMat.FindPass("ForwardOnly");
            }

            var before = gameObject.AddComponent<CustomPassVolume>();
            before.isGlobal = true;
            before.injectionPoint = CustomPassInjectionPoint.BeforePostProcess;
            before.priority = -20;
            before.customPasses.Add(new BeforePass { name = "LR2 Neural Look Mask" });
            var after = gameObject.AddComponent<CustomPassVolume>();
            after.isGlobal = true;
            after.injectionPoint = CustomPassInjectionPoint.AfterPostProcess;
            after.customPasses.Add(new AfterPass { name = "LR2 Neural Look Grade" });
            Debug.Log($"[LR2] Neural look: on (subject {_subject:0.##}{(_maskPass < 0 ? " - no Unlit mask shader, subject off" : "")}, grade {_grade:0.##}{(_lut == null ? " - table missing" : "")})");
        }

        private System.Collections.IEnumerator FreezeTest()
        {
            float give = Time.realtimeSinceStartup + 120f;
            while (Time.realtimeSinceStartup < give)
            {
                var mm = LR2.Game.MatchManager.Instance;
                if (mm != null && mm.State == LR2.Core.MatchState.Playing
                    && !UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.Contains("Menu")) break;
                yield return null;
            }
            yield return new WaitForSecondsRealtime(6f);
            for (int i = 0; ; i++)
            {
                Time.timeScale = 0f;
                _testOff = true;
                Debug.Log($"[LR2] Neural look freeze {i}: off");
                yield return new WaitForSecondsRealtime(2.2f);
                _testOff = false;
                Debug.Log($"[LR2] Neural look freeze {i}: on");
                yield return new WaitForSecondsRealtime(2.2f);
                Time.timeScale = 1f;
                yield return new WaitForSecondsRealtime(5f);
            }
        }

        private void LoadLut()
        {
            var ta = Resources.Load<TextAsset>("LR2/LR2_NeuralLookLut17");
            if (ta == null) return;
            var bytes = ta.bytes;
            int texels = bytes.Length / 16;
            int n = Mathf.RoundToInt(Mathf.Pow(texels, 1f / 3f));
            if (n * n * n != texels) return;
            var data = new float[texels * 4];
            System.Buffer.BlockCopy(bytes, 0, data, 0, texels * 16);
            _lut = new Texture3D(n, n, n, TextureFormat.RGBAFloat, false)
            {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave, name = "LR2 Neural Look Table"
            };
            _lut.SetPixelData(data, 0);
            _lut.Apply(false, true);
            _lutSize = n;
        }

        private void OnDestroy()
        {
            LR2Settings.Changed -= ReadSetting;
            if (_material != null) Destroy(_material);
            if (_maskMat != null) Destroy(_maskMat);
            if (_lut != null) Destroy(_lut);
        }

        // ------------------------------------------------------------------ soldiers into the mask

        private void Update()
        {
            if (Time.unscaledTime < _nextTag) return;
            _nextTag = Time.unscaledTime + 1f;
            _tagged.RemoveWhere(r => r == null);
            foreach (var sv in FindObjectsByType<SoldierVisuals>())
            {
                if (sv == null) continue;
                foreach (var r in sv.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer || !_tagged.Add(r)) continue;
                    r.renderingLayerMask |= SubjectBit;
                }
            }
        }

        private static bool Skip(CustomPassContext ctx)
        {
            var cam = ctx.hdCamera.camera;
            return cam.cameraType != CameraType.Game || cam.targetTexture != null;     // scopes, captures, menus' preview cameras
        }

        private void DrawMask(CustomPassContext ctx, RTHandle mask)
        {
            if (!_look || _subject <= 0f || _maskPass < 0 || mask == null || mask.rt == null || !Active || Skip(ctx)) return;
            var cmd = ctx.cmd;
            CoreUtils.SetRenderTarget(cmd, mask, ctx.cameraDepthBuffer, ClearFlag.Color, Color.clear);
            var state = new RenderStateBlock(RenderStateMask.Depth) { depthState = new DepthState(false, CompareFunction.LessEqual) };
            CustomPassUtils.DrawRenderers(ctx, ~0, CustomPass.RenderQueueType.AllOpaque, _maskMat, _maskPass, state,
                renderingLayerMask: SubjectBit | GunBit);
            _mask = mask;
            // the pipeline's own number: DLSS draws less by shrinking the texture itself (hardware scaling), and rt.width keeps the full size,
            // so width drawn over rt.width shrank it a second time: the darkening missed the soldiers and stood in the sky as faint copies of them, 1.5 times as large (12-24)
            _maskScale = mask.rtHandleProperties.rtHandleScale;
            _maskFrame = Time.frameCount;
        }

        private void DrawGrade(CustomPassContext ctx, ref RenderTexture copy)
        {
            float sharp = SharpenAmount();
            if ((!_look || (_grade <= 0f || _lut == null) && _subject <= 0f) && sharp <= 0f || !Active || Skip(ctx)) return;
            if (HDROutputSettings.main != null && HDROutputSettings.main.active) return;     // the table was fitted on SDR pictures
            var src = ctx.cameraColorBuffer != null ? ctx.cameraColorBuffer.rt : null;
            if (src == null) return;
            if (copy == null || copy.width != src.width || copy.height != src.height || copy.graphicsFormat != src.graphicsFormat
                || copy.dimension != src.dimension || copy.volumeDepth != src.volumeDepth)
            {
                if (copy != null) { copy.Release(); Destroy(copy); }
                var d = new RenderTextureDescriptor(src.width, src.height, src.graphicsFormat, GraphicsFormat.None)
                    { dimension = src.dimension, volumeDepth = src.volumeDepth, msaaSamples = 1 };
                copy = new RenderTexture(d) { name = "LR2 Neural Look After" };
                copy.Create();
            }
            var cmd = ctx.cmd;
            cmd.CopyTexture(ctx.cameraColorBuffer, copy);
            cmd.SetGlobalTexture(IdSource, copy);
            bool haveMask = _mask != null && _maskFrame == Time.frameCount;
            cmd.SetGlobalTexture(IdMask, haveMask ? (RenderTargetIdentifier)_mask : TextureXR.GetBlackTexture());
            int w = Mathf.Max(1, ctx.hdCamera.camera.pixelWidth), h = Mathf.Max(1, ctx.hdCamera.camera.pixelHeight);
            cmd.SetGlobalVector(IdSubject, new Vector4(haveMask ? SubjectDarken * _subject : 0f, 0f, _maskScale.x / w, _maskScale.y / h));
            cmd.SetGlobalTexture(IdLut, _lut != null ? _lut : CoreUtils.blackVolumeTexture);
            cmd.SetGlobalVector(IdGrade, new Vector4(_look && _lut != null ? _grade : 0f, Mathf.Max(2, _lutSize), _test ? 1f : 0f, 0f));
            cmd.SetGlobalVector(IdSharpen, new Vector4(sharp, 0f, Mathf.Min(src.width, w) - 1, Mathf.Min(src.height, h) - 1));
            CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer, ClearFlag.None);
            cmd.SetViewport(new Rect(0f, 0f, w, h));
            cmd.DrawProcedural(Matrix4x4.identity, _material, 0, MeshTopology.Triangles, 3);
        }
    }
}
