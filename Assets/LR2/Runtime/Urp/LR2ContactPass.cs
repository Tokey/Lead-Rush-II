using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Short shadows of small things, found in the depth picture.</summary>
    internal sealed class LR2ContactPass : ScriptableRenderPass
    {
        private static readonly int
            DepthId = Shader.PropertyToID("_Depth"), ResultId = Shader.PropertyToID("_Result"), ViewProjId = Shader.PropertyToID("_ViewProj"), InvViewProjId = Shader.PropertyToID("_InvViewProj"),
            ProjZId = Shader.PropertyToID("_ProjZ"), SizeId = Shader.PropertyToID("_Size"), EyeId = Shader.PropertyToID("_Eye"), ViewId = Shader.PropertyToID("_View"), SunId = Shader.PropertyToID("_Sun"),
            ParamsId = Shader.PropertyToID("_Params"), FadeId = Shader.PropertyToID("_Fade"), ContactParams = Shader.PropertyToID("_LR2ContactParams"), ContactShadowsId = Shader.PropertyToID("_LR2ContactShadows");
        private static readonly ProfilingSampler s_sampler = new ProfilingSampler("LR2 Contact Shadows");

        private sealed class Data
        {
            public ComputeShader shader;
            public TextureHandle depth, result;
            public Matrix4x4 viewProj, invViewProj;
            public Vector4 projZ, size, eye, view, sun, values, fade;
        }

        private readonly ComputeShader _shader;
        private ContactShadows _values;

        internal LR2ContactPass(ComputeShader s)
        {
            _shader = s;
            renderPassEvent = RenderPassEvent.AfterRenderingPrePasses;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        internal void Setup(ContactShadows values) => _values = values;

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            var cam = frame.Get<UniversalCameraData>();
            var lights = frame.Get<UniversalLightData>();
            if (lights.mainLightIndex < 0 || !res.cameraDepthTexture.IsValid()) return;
            var sun = lights.visibleLights[lights.mainLightIndex];
            if (sun.lightType != LightType.Directional) return;

            Vector2Int pixels = LR2UrpAccess.Size(cam);
            var desc = new TextureDesc(pixels.x, pixels.y)
            {
                name = "_LR2ContactShadows", format = GraphicsFormat.R8_UNorm, enableRandomWrite = true, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            var result = graph.CreateTexture(desc);
            using (var b = graph.AddComputePass<Data>("LR2 Contact Shadows", out var d, s_sampler))
            {
                Matrix4x4 view = cam.GetViewMatrix(), proj = LR2UrpAccess.Projection(cam, true, true);
                d.shader = _shader;
                d.depth = res.cameraDepthTexture;
                d.result = result;
                d.viewProj = proj * view;
                d.invViewProj = d.viewProj.inverse;
                // the camera looks along -z: one metre forward
                d.projZ = -proj.GetColumn(2);
                d.size = new Vector4(pixels.x, pixels.y, 1f / pixels.x, 1f / pixels.y);
                bool smooths = cam.antialiasing == AntialiasingMode.TemporalAntiAliasing;
                Vector3 eye = cam.camera.transform.position, forward = cam.camera.transform.forward, toSun = -(Vector3)sun.localToWorldMatrix.GetColumn(2);
                d.eye = new Vector4(eye.x, eye.y, eye.z, smooths ? Time.frameCount % 8 : 0f);
                d.view = forward;
                d.sun = new Vector4(toSun.x, toSun.y, toSun.z, _values.length.value);
                d.values = new Vector4(_values.thicknessScale.value * 10f, _values.rayBias.value * 0.01f, _values.distanceScaleFactor.value, Mathf.Clamp(_values.sampleCount, 4, 64));
                float end = _values.maxDistance.value, fade = Mathf.Clamp(_values.fadeDistance.value, 1e-6f, Mathf.Max(1e-6f, end));
                d.fade = new Vector4(end, 1f / fade, _values.opacity.value, 0f);
                b.UseTexture(d.depth, AccessFlags.Read);
                b.UseTexture(result, AccessFlags.WriteAll);
                b.SetGlobalTextureAfterPass(result, ContactShadowsId);
                b.AllowGlobalStateModification(true);
                b.AllowPassCulling(false);
                b.SetRenderFunc(static (Data data, ComputeGraphContext c) =>
                {
                    var cmd = c.cmd;
                    cmd.SetComputeMatrixParam(data.shader, ViewProjId, data.viewProj);
                    cmd.SetComputeMatrixParam(data.shader, InvViewProjId, data.invViewProj);
                    cmd.SetComputeVectorParam(data.shader, ProjZId, data.projZ);
                    cmd.SetComputeVectorParam(data.shader, SizeId, data.size);
                    cmd.SetComputeVectorParam(data.shader, EyeId, data.eye);
                    cmd.SetComputeVectorParam(data.shader, ViewId, data.view);
                    cmd.SetComputeVectorParam(data.shader, SunId, data.sun);
                    cmd.SetComputeVectorParam(data.shader, ParamsId, data.values);
                    cmd.SetComputeVectorParam(data.shader, FadeId, data.fade);
                    cmd.SetComputeTextureParam(data.shader, 0, DepthId, data.depth);
                    cmd.SetComputeTextureParam(data.shader, 0, ResultId, data.result);
                    cmd.DispatchCompute(data.shader, 0, ((int)data.size.x + 7) / 8, ((int)data.size.y + 7) / 8, 1);
                    cmd.SetGlobalVector(ContactParams, new Vector4(1f, 0f, 0f, 0f));
                });
            }
        }
    }
}
