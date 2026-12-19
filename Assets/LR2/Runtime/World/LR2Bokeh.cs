using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B334 (user 12-19: "Add kino bokeh for DOF instead of our regular dof. Also deathcam blurring lags the gane. Use diff/lower quality
    /// blur" and "Maybe use bokeh there too"). Disc bokeh depth of field after KinoBokeh (Keijiro Takahashi, MIT): one gather over a
    /// disc of rings at half size, instead of HDRP's depth of field at full size with high quality filtering (several milliseconds in
    /// the death view). Same manual focus as before: <see cref="Set"/> takes the far range (death view) and the near range (gun and
    /// hands while aiming) with their largest blur in the old units (HDRP's "max radius", 0-16). <c>-lr2HdrpDof</c> keeps HDRP's own.
    /// </summary>
    public sealed class LR2Bokeh : MonoBehaviour
    {
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag("-lr2HdrpDof") && SystemInfo.supportsComputeShaders && Shader.Find("Hidden/LR2/Bokeh") != null;
        private static bool? s_enabled;
        public static LR2Bokeh Instance { get; private set; }

        private Material _material;
        private CustomPassVolume _volume;
        private float _farStart, _farEnd = 1f, _farBlur, _nearStart, _nearEnd = 1f, _nearBlur;
        private static readonly Vector4[][] Kernels = { Disc(2), Disc(3), Disc(4) };   // 22, 43, 71 samples

        private static readonly int IdSource = Shader.PropertyToID("_LR2BokehSource"), IdIn = Shader.PropertyToID("_LR2BokehIn"),
            IdView = Shader.PropertyToID("_LR2BokehView"), IdHalf = Shader.PropertyToID("_LR2BokehHalf"),
            IdFar = Shader.PropertyToID("_LR2BokehFar"), IdNear = Shader.PropertyToID("_LR2BokehNear"),
            IdKernel = Shader.PropertyToID("_LR2BokehKernel"), IdA = Shader.PropertyToID("_LR2BokehA"), IdB = Shader.PropertyToID("_LR2BokehB");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; Instance = null; }

        public static LR2Bokeh Ensure()
        {
            if (Instance != null || !Enabled) return Instance;
            var go = new GameObject("[LR2 Bokeh]") { hideFlags = HideFlags.DontSave };
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<LR2Bokeh>();
            Instance._material = new Material(Shader.Find("Hidden/LR2/Bokeh")) { hideFlags = HideFlags.HideAndDontSave };
            Debug.Log("[LR2] Bokeh depth of field: on (HDRP depth of field no longer used for the death and aim blur)");
            return Instance;
        }

        /// <summary>Far range: from <paramref name="farStart"/> to <paramref name="farEnd"/> metres the blur grows to <paramref name="farBlur"/>;
        /// near range: nearer than <paramref name="nearEnd"/> it grows to <paramref name="nearBlur"/> at <paramref name="nearStart"/>.
        /// Blur in HDRP's old units (0-16). Both zero: off.</summary>
        public static void Set(float farStart, float farEnd, float farBlur, float nearStart, float nearEnd, float nearBlur)
        {
            var b = Ensure();
            if (b == null) return;
            b._farStart = farStart; b._farEnd = Mathf.Max(farStart + 1e-3f, farEnd); b._farBlur = Mathf.Max(0f, farBlur);
            b._nearStart = nearStart; b._nearEnd = Mathf.Max(nearStart + 1e-3f, nearEnd); b._nearBlur = Mathf.Max(0f, nearBlur);
        }

        public static bool Active => Instance != null && (Instance._farBlur > 0.01f || Instance._nearBlur > 0.01f);

        private sealed class Pass : CustomPass
        {
            protected override void Execute(CustomPassContext ctx) { if (Instance != null) Instance.Draw(ctx); }
        }

        private void Awake()
        {
            _volume = gameObject.AddComponent<CustomPassVolume>();
            _volume.isGlobal = true;
            _volume.injectionPoint = CustomPassInjectionPoint.BeforePostProcess;
            _volume.priority = -10f;    // after the sun shafts (priority 0): the blur takes them in too
            _volume.customPasses.Add(new Pass { name = "LR2 bokeh", targetColorBuffer = CustomPass.TargetBuffer.None,
                targetDepthBuffer = CustomPass.TargetBuffer.None, clearFlags = ClearFlag.None });
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_material != null) Destroy(_material);
        }

        /// <summary>Rings of 7, 14, 21, 28 points around a centre, unit radius (KinoBokeh's layout).</summary>
        private static Vector4[] Disc(int rings)
        {
            var k = new Vector4[71];
            int n = 0;
            k[n++] = Vector4.zero;
            for (int r = 1; r <= rings; r++)
            {
                int count = 7 * r;
                float radius = (float)r / rings;
                for (int j = 0; j < count; j++)
                {
                    float a = Mathf.PI * 2f * j / count + r * 0.35f;
                    k[n++] = new Vector4(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f, 0f);
                }
            }
            for (; n < 71; n++) k[n] = Vector4.zero;
            return k;
        }

        private void Draw(CustomPassContext ctx)
        {
            if (_material == null || !Active) return;
            var cam = ctx.hdCamera.camera;
            if (cam == null || cam.cameraType != CameraType.Game) return;
            if (!ctx.hdCamera.frameSettings.IsEnabled(FrameSettingsField.DepthOfField)) return;   // scopes switch depth of field off

            Vector2Int view = ctx.cameraColorBuffer.rtHandleProperties.currentViewportSize;
            int vw = Mathf.Max(16, view.x), vh = Mathf.Max(16, view.y);
            int hw = Mathf.Max(8, (vw + 1) / 2), hh = Mathf.Max(8, (vh + 1) / 2);
            // old units: 16 was a strong death blur. Here 16 is 16/360 of the picture height as a radius on the half-size buffer.
            float scale = hh / 360f;
            float farR = Mathf.Min(40f, _farBlur * scale), nearR = Mathf.Min(40f, _nearBlur * scale);
            float maxR = Mathf.Max(farR, nearR);
            int ring = maxR > 11f ? 2 : maxR > 5f ? 1 : 0;
            int samples = ring == 2 ? 71 : ring == 1 ? 43 : 22;

            var cmd = ctx.cmd;
            var fmt = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat;
            cmd.GetTemporaryRT(IdA, hw, hh, 0, FilterMode.Bilinear, fmt);
            cmd.GetTemporaryRT(IdB, hw, hh, 0, FilterMode.Bilinear, fmt);
            cmd.SetGlobalVector(IdView, new Vector4(vw, vh, 1f / vw, 1f / vh));
            cmd.SetGlobalVector(IdHalf, new Vector4(hw, hh, 1f / hw, 1f / hh));
            cmd.SetGlobalVector(IdFar, new Vector4(_farStart, _farEnd, farR, 0f));
            cmd.SetGlobalVector(IdNear, new Vector4(_nearStart, _nearEnd, nearR, samples));
            cmd.SetGlobalVectorArray(IdKernel, Kernels[ring]);
            cmd.SetGlobalTexture(IdSource, ctx.cameraColorBuffer);

            cmd.SetRenderTarget(IdA);
            cmd.DrawProcedural(Matrix4x4.identity, _material, 0, MeshTopology.Triangles, 3);    // prefilter
            cmd.SetGlobalTexture(IdIn, IdA);
            cmd.SetRenderTarget(IdB);
            cmd.DrawProcedural(Matrix4x4.identity, _material, 1, MeshTopology.Triangles, 3);    // gather
            cmd.SetGlobalTexture(IdIn, IdB);
            cmd.SetRenderTarget(IdA);
            cmd.DrawProcedural(Matrix4x4.identity, _material, 2, MeshTopology.Triangles, 3);    // tent
            cmd.SetGlobalTexture(IdIn, IdA);
            CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer, ClearFlag.None);
            cmd.DrawProcedural(Matrix4x4.identity, _material, 3, MeshTopology.Triangles, 3);    // composite
            cmd.ReleaseTemporaryRT(IdA);
            cmd.ReleaseTemporaryRT(IdB);
        }
    }
}
