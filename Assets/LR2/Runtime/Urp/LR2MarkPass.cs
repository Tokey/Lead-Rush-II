using LR2.Core;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>
    /// The marks of reflex sights at the full resolution of the display, see <see cref="LR2SightMarks"/>. They go into a picture of their own,
    /// which the last step of the post processing lays over the enlarged one in front of the tone curve.
    /// </summary>
    internal sealed class LR2MarkPass : ScriptableRenderPass
    {
        private static readonly int MarksId = Shader.PropertyToID("_LR2Marks"), ParamsId = Shader.PropertyToID("_LR2MarkParams"), SizeId = Shader.PropertyToID("_LR2MarkSize");
        private static readonly ProfilingSampler s_sampler = new ProfilingSampler("LR2 Sight Marks");

        private sealed class Data { }

        internal static void Off() => Shader.SetGlobalVector(ParamsId, Vector4.zero);

        private RTHandle _marks;

        internal LR2MarkPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        internal void Dispose() { _marks?.Release(); _marks = null; }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            var cam = frame.Get<UniversalCameraData>();
            if (res.isActiveTargetBackBuffer || !res.cameraDepthTexture.IsValid()) return;
            int w = cam.camera.pixelWidth, h = cam.camera.pixelHeight;
            var wanted = new RenderTextureDescriptor(w, h, GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.None, 1) { msaaSamples = 1 };
            RenderingUtils.ReAllocateHandleIfNeeded(ref _marks, wanted, FilterMode.Bilinear, TextureWrapMode.Clamp, 1, 0f, "_LR2Marks");
            var marks = graph.ImportTexture(_marks, new ImportResourceParams { clearOnFirstUse = true, clearColor = Color.clear });
            Shader.SetGlobalVector(SizeId, new Vector4(w, h, 1f / w, 1f / h));
            using (var b = graph.AddRasterRenderPass<Data>("LR2 Sight Marks", out _, s_sampler))
            {
                b.SetRenderAttachment(marks, 0, AccessFlags.Write);
                b.UseTexture(res.cameraDepthTexture, AccessFlags.Read);
                b.UseAllGlobalTextures(true);
                b.AllowPassCulling(false);
                b.SetRenderFunc(static (Data _, RasterGraphContext c) => LR2SightMarks.Draw(c.cmd));
            }
            Shader.SetGlobalTexture(MarksId, _marks);
            Shader.SetGlobalVector(ParamsId, new Vector4(1f, 0f, 0f, 0f));
        }
    }
}
