using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>
    /// Hot air over barrels: the shimmer materials (light mode "LR2HeatBend") draw how far they bend the light into a picture of their own. The
    /// last step of the post processing (LR2_Uber.shader) reads the finished picture through it, so smoothing and upscaling cannot smear it.
    /// </summary>
    public sealed class LR2HeatPass : ScriptableRenderPass
    {
        private static readonly int BendId = Shader.PropertyToID("_LR2Bend"), ScaleId = Shader.PropertyToID("_LR2BendScale");
        private static readonly ShaderTagId s_tag = new ShaderTagId("LR2HeatBend");
        private static readonly ProfilingSampler s_draw = new ProfilingSampler("LR2 Hot Air");

        private sealed class DrawData { public RendererListHandle list; }

        private static int s_lastWanted = -1000;

        /// <summary>Has any shimmer reported itself lately? Without one the step is left out.</summary>
        internal static bool Wanted => Time.frameCount - s_lastWanted <= 2;

        /// <summary>A shimmer that can be seen calls this in every frame.</summary>
        public static void Want() => s_lastWanted = Time.frameCount;

        /// <summary>No hot air in the picture that is drawn next.</summary>
        internal static void Off() => Shader.SetGlobalVector(ScaleId, Vector4.zero);

        private RTHandle _bend;

        internal LR2HeatPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        internal void Dispose() { _bend?.Release(); _bend = null; }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            var cam = frame.Get<UniversalCameraData>();
            if (res.isActiveTargetBackBuffer || !res.activeDepthTexture.IsValid()) return;
            var data = frame.Get<UniversalRenderingData>();
            var size = graph.GetTextureDesc(res.activeDepthTexture);
            var wanted = new RenderTextureDescriptor(size.width, size.height, GraphicsFormat.R16G16_SFloat, GraphicsFormat.None, 1) { msaaSamples = 1 };
            RenderingUtils.ReAllocateHandleIfNeeded(ref _bend, wanted, FilterMode.Bilinear, TextureWrapMode.Clamp, 1, 0f, "_LR2Bend");
            var bend = graph.ImportTexture(_bend, new ImportResourceParams { clearOnFirstUse = true, clearColor = Color.clear });
            using (var b = graph.AddRasterRenderPass<DrawData>("LR2 Hot Air", out var d, s_draw))
            {
                var sorting = new SortingSettings(cam.camera) { criteria = SortingCriteria.CommonTransparent };
                var drawing = new DrawingSettings(s_tag, sorting) { perObjectData = PerObjectData.None, enableInstancing = true };
                var filtering = new FilteringSettings(RenderQueueRange.all, cam.camera.cullingMask);
                d.list = graph.CreateRendererList(new RendererListParams(data.cullResults, drawing, filtering));
                b.UseRendererList(d.list);
                b.SetRenderAttachment(bend, 0, AccessFlags.Write);
                b.SetRenderAttachmentDepth(res.activeDepthTexture, AccessFlags.Read);
                b.UseAllGlobalTextures(true);
                b.AllowPassCulling(false);
                b.SetRenderFunc(static (DrawData dd, RasterGraphContext c) => c.cmd.DrawRendererList(dd.list));
            }
            Shader.SetGlobalTexture(BendId, _bend);
            Shader.SetGlobalVector(ScaleId, new Vector4(1f / Mathf.Max(1, size.width), 1f / Mathf.Max(1, size.height), 0f, 0f));
        }
    }
}
