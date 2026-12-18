using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>
    /// What our pictures need and URP does not have: measured exposure, contact shadows, the photographed sky, the bending of hot air, and the
    /// bridge from our volume components to URP's. Has to be the first feature of every renderer.
    /// </summary>
    [DisallowMultipleRendererFeature("LR2")]
    public sealed class LR2RenderFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader m_Frame, m_Table, m_Sky, m_SkyFilter, m_Streak;
        [SerializeField] private ComputeShader m_Exposure, m_Contact, m_CloudNoise;

        private static readonly int
            LightParams = Shader.PropertyToID("_LR2LightParams"), ContactParams = Shader.PropertyToID("_LR2ContactParams"), Table = Shader.PropertyToID("_LR2_FGD"),
            FrameId = Shader.PropertyToID("_LR2Frame"), SteadyVP = Shader.PropertyToID("_LR2SteadyVP"), RawLight = Shader.PropertyToID("_LR2RawLight"),
            SkySH = Shader.PropertyToID("_LR2SkySH"), PlaceLight = Shader.PropertyToID("_LR2PlaceLight");

        /// <summary>
        /// Share of the open sky that walls in a yard get (measured: half of what a place without any wall around it gets), for cameras whose
        /// picture has no bounced light.
        /// </summary>
        private const float WithoutBounces = 0.48f;
        /// <summary>The old renderer's rays counted the sky at the first wall they met, roof or not. A little of that keeps dark halls readable,
        /// and the eye then does not open so far that everything outside a door turns white.</summary>
        private const float Fill = 0.06f;
        /// <summary>Sky and probe in the mirrors of a camera that cannot look for the ground in front of a wall on its screen.</summary>
        private const float WithoutScreen = 0.55f;
        /// <summary>How far the eye opens behind a lens, in EV: half of the light stays in the glass, the rest keeps the black tube readable.</summary>
        private const float LensLift = 1.15f;

        /// <summary>Names of our steps, as a profiler shows them.</summary>
        public static readonly string[] PassNames = { "LR2 Set Exposure", "LR2 Measure Light", "LR2 Apply Exposure", "LR2 Contact Shadows", "LR2 Hot Air", "LR2 Streaks", "LR2 Sight Marks", "LR2 Motion for the Presenter", "LR2 Picture for the Presenter" };

        private static LR2RenderFeature s_current;

        private Material _frame, _tableMaterial, _streakMaterial;
        private RenderTexture _table;
        private LR2SkyRenderer _sky;
        private LR2ExposurePass _setExposure;
        private LR2MeasurePass _measure;
        private LR2ContactPass _contact;
        private LR2HeatPass _heat;
        private LR2StreakPass _streaks;
        private LR2MarkPass _marks;
        private LR2TapMotionPass _tapMotion;
        private LR2TapPicturePass _tapPicture;

        // values of the camera that is being drawn
        private LR2VolumeBridge.Eye _eye;
        private LR2Eye _eyeState;
        private CameraFeature _off;
        private bool _cut, _follows;

        public override void Create()
        {
            CoreUtils.Destroy(_frame);
            CoreUtils.Destroy(_tableMaterial);
            CoreUtils.Destroy(_streakMaterial);
            _frame = CoreUtils.CreateEngineMaterial(m_Frame);
            _tableMaterial = CoreUtils.CreateEngineMaterial(m_Table);
            _streakMaterial = CoreUtils.CreateEngineMaterial(m_Streak);
            _sky?.Dispose();
            _sky = new LR2SkyRenderer(m_Sky, m_SkyFilter, m_CloudNoise);
            _setExposure = new LR2ExposurePass(_frame);
            _measure = new LR2MeasurePass(_frame, m_Exposure);
            _contact = new LR2ContactPass(m_Contact);
            _heat?.Dispose();
            _heat = new LR2HeatPass();
            _streaks?.Dispose();
            _streaks = new LR2StreakPass(_streakMaterial);
            _marks?.Dispose();
            _marks = new LR2MarkPass();
            _tapMotion = new LR2TapMotionPass();
            _tapPicture = new LR2TapPicturePass();
            s_current = this;
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        protected override void Dispose(bool disposing)
        {
            if (s_current == this)
            {
                RenderPipelineManager.beginCameraRendering -= Begin;
                RenderPipelineManager.endCameraRendering -= End;
                s_current = null;
            }
            _sky?.Dispose();
            _sky = null;
            _heat?.Dispose();
            _marks?.Dispose();
            _streaks?.Dispose();
            CoreUtils.Destroy(_frame);
            CoreUtils.Destroy(_tableMaterial);
            CoreUtils.Destroy(_streakMaterial);
            if (_table != null) { _table.Release(); CoreUtils.Destroy(_table); _table = null; }
        }

        // ---- around every camera -------------------------------------------------------------------------------------------------------

        private static void Begin(ScriptableRenderContext context, Camera camera)
        {
            LR2LightFade.Begin(camera);
            var asset = UniversalRenderPipeline.asset;
            if (asset != null) LR2Upscaling.Select(camera, asset);
        }

        private static void End(ScriptableRenderContext context, Camera camera)
        {
            LR2LightFade.End();
            if (s_current == null) return;
            if (LR2RenderLog.On && camera.cameraType != CameraType.Preview) LR2RenderLog.Tell(camera, s_current._eyeState, s_current._eye, s_current._sky?.Material);
            if (LR2StageDump.Wanted && camera.cameraType == CameraType.Game) LR2StageDump.Values(camera);
            s_current._sky?.Restore();
        }

        public override void OnCameraPreCull(ScriptableRenderer renderer, in CameraData cameraData)
        {
            var camera = cameraData.camera;
            var stack = VolumeManager.instance.stack;
            if (stack == null || camera == null || _sky == null) return;
            LR2UrpAccess.KeepRange(cameraData);
            LR2CameraData own = null;
            if (camera.cameraType == CameraType.Game) camera.TryGetComponent(out own);
            _off = own != null ? own.Off : CameraFeature.None;

            _eye = LR2VolumeBridge.Apply(stack, camera, _off);
            if (own != null && own.Leads) _eye.compensation += LensLift;
            _follows = false;
            _cut = false;
            _eyeState = null;
            if (_eye.measured)
            {
                // the lens of a scope has the brightness of the eye behind it, as soon as that one has seen something; the eye adapts to the lens
                if (own != null && own.ExposureFrom != null && LR2Eye.TryGet(own.ExposureFrom, out _eyeState)) _follows = !own.Leads;
                else
                {
                    _eyeState = LR2Eye.Of(camera, _eye.start);
                    _cut = _eyeState.Fresh || !_eye.adapt || !Application.isPlaying || (own != null && own.Cut);
                    if (!_cut && own != null && Time.frameCount <= own.LedUntil) _follows = true;
                }
                if (own != null) own.Cut = false;
            }

            bool smooths = camera.TryGetComponent<UniversalAdditionalCameraData>(out var u) && u.antialiasing == AntialiasingMode.TemporalAntiAliasing;
            if (camera.cameraType != CameraType.Preview && _sky.Update(stack, camera, (_off & CameraFeature.Clouds) != 0, smooths)) _sky.Apply();
            MakeTable();
            SetGlobals(stack, camera);
            SetSky(stack, camera, own);
            Shader.SetGlobalFloat(RawLight, own != null && own.RawLight ? 1f : 0f);
            // until their passes have run this picture has none of them
            Shader.SetGlobalVector(ContactParams, Vector4.zero);
            LR2HeatPass.Off();
            LR2StreakPass.Off();
            LR2MarkPass.Off();
        }

        private void MakeTable()
        {
            if (_table != null && _table.IsCreated()) { Shader.SetGlobalTexture(Table, _table); return; }
            if (_table == null) _table = new RenderTexture(64, 64, 0, GraphicsFormat.R16G16B16A16_SFloat) { name = "LR2 light table", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            _table.Create();
            var cmd = new CommandBuffer { name = "LR2 light table" };
            cmd.SetRenderTarget(_table);
            cmd.DrawProcedural(Matrix4x4.identity, _tableMaterial, 0, MeshTopology.Triangles, 3, 1);
            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Release();
            Shader.SetGlobalTexture(Table, _table);
        }

        private static readonly Vector4[] s_sh = new Vector4[7];

        private void SetSky(VolumeStack stack, Camera camera, LR2CameraData own)
        {
            var sh = new SHCoefficients(RenderSettings.ambientProbe);
            s_sh[0] = sh.SHAr; s_sh[1] = sh.SHAg; s_sh[2] = sh.SHAb; s_sh[3] = sh.SHBr; s_sh[4] = sh.SHBg; s_sh[5] = sh.SHBb; s_sh[6] = sh.SHC;
            Shader.SetGlobalVectorArray(SkySH, s_sh);
            bool lens = own != null && own.RawLight;
            float place = lens ? LR2SkyView.TargetLight(camera) : LR2SkyView.FogLight(camera);
            var mirrors = stack.GetComponent<ScreenSpaceReflection>();
            bool screen = mirrors != null && mirrors.enabled.value && (_off & CameraFeature.Reflections) == 0;
            bool probe = camera.cameraType == CameraType.Reflection;
            Shader.SetGlobalVector(PlaceLight, new Vector4(probe ? 1f : WithoutBounces * place, place, probe ? 0f : Fill, screen || probe ? 1f : WithoutScreen));
        }

        private static float s_sunSize = -1f, s_sunRoughness;

        private static void SetGlobals(VolumeStack stack, Camera camera)
        {
            var indirect = stack.GetComponent<IndirectLightingController>();
            var micro = stack.GetComponent<MicroShadowing>();
            float ambient = indirect != null ? indirect.indirectDiffuseLightingMultiplier.value : 1f;
            float mirrored = indirect != null ? indirect.reflectionLightingMultiplier.value * indirect.reflectionProbeIntensityMultiplier.value : 1f;
            float size = 0.5f;
            var sun = RenderSettings.sun;
            if (sun != null && sun.TryGetComponent<LR2LightData>(out var d)) size = d.angularDiameter;
            if (!Mathf.Approximately(size, s_sunSize))
            {
                // the reflection of a sun with a size is never smaller than the sun itself
                s_sunSize = size;
                float x = 1.15f * (0.0315f * size + 0.4f);
                float maxSmoothness = Mathf.Clamp01(1.35f / (1f + x * x) - 0.11f);
                s_sunRoughness = (1f - maxSmoothness) * (1f - maxSmoothness);
            }
            Shader.SetGlobalVector(LightParams, new Vector4(ambient, mirrored, micro != null && micro.enable.value ? micro.opacity.value : 0f, s_sunRoughness));
            Shader.SetGlobalFloat(FrameId, Time.frameCount % 1024);
            Shader.SetGlobalMatrix(SteadyVP, GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var camera = renderingData.cameraData.camera;
            if (camera == null) return;
            if (_eye.measured && _eyeState != null)
            {
                _setExposure.Setup(_eyeState);
                renderer.EnqueuePass(_setExposure);
                if (!_follows)
                {
                    _measure.Setup(_eyeState, _eye, _cut);
                    renderer.EnqueuePass(_measure);
                }
            }
            bool picture = camera.cameraType == CameraType.Game || camera.cameraType == CameraType.SceneView;
            if (!picture) return;
            if (LR2StageDump.Wanted) foreach (var p in LR2StageDump.All) renderer.EnqueuePass(p);
            var contact = VolumeManager.instance.stack.GetComponent<ContactShadows>();
            if (contact != null && contact.enable.value && contact.length.value > 0f && contact.opacity.value > 0f && (_off & CameraFeature.ContactShadows) == 0 && m_Contact != null)
            {
                _contact.Setup(contact);
                renderer.EnqueuePass(_contact);
            }
            if ((_off & CameraFeature.HeatDistortion) == 0 && LR2HeatPass.Wanted) renderer.EnqueuePass(_heat);
            if ((_off & CameraFeature.Streaks) == 0 && camera.cameraType == CameraType.Game && _streaks.Setup(VolumeManager.instance.stack.GetComponent<Streak>(), _cut)) renderer.EnqueuePass(_streaks);
            if ((_off & CameraFeature.OwnPasses) != 0) return;
            if (LR2.Core.LR2SightMarks.WantedBy(camera)) renderer.EnqueuePass(_marks);
            if (LR2FrameTap.Current != null && LR2FrameTap.Current.View == camera)
            {
                renderer.EnqueuePass(_tapMotion);
                renderer.EnqueuePass(_tapPicture);
            }
        }
    }
}
