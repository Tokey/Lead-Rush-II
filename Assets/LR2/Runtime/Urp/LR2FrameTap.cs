using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Somebody who wants a copy of every finished picture of one camera, its motion and the HUD over it (the frame presenter).</summary>
    public abstract class LR2FrameTap
    {
        /// <summary>The one who wants them now, or null.</summary>
        public static LR2FrameTap Current;

        /// <summary>The camera, or null for a pause.</summary>
        public abstract Camera View { get; }

        /// <summary>In front of the post processing. The depth and the motion of the picture are set as global textures.</summary>
        /// <param name="size">Width and height the picture is drawn with before it is enlarged.</param>
        public abstract void Motion(CommandBuffer cmd, VolumeStack stack, Vector2Int size);

        /// <summary>Behind the post processing: the finished picture in linear light (in nits on an HDR display), without the HUD.</summary>
        public abstract void Picture(CommandBuffer cmd, RenderTargetIdentifier picture, RendererList hud);
    }

    internal sealed class LR2TapMotionPass : ScriptableRenderPass
    {
        private static readonly int DepthId = Shader.PropertyToID("_LR2TapDepth"), MotionId = Shader.PropertyToID("_LR2TapMotion");
        private static readonly ProfilingSampler s_sampler = new ProfilingSampler("LR2 Motion for the Presenter");
        private sealed class Data { public LR2FrameTap tap; public TextureHandle depth, motion; public Vector2Int size; public VolumeStack stack; }

        internal LR2TapMotionPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Motion);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            if (!res.cameraDepthTexture.IsValid() || !res.motionVectorColor.IsValid()) return;
            using (var b = graph.AddUnsafePass<Data>("LR2 Motion for the Presenter", out var d, s_sampler))
            {
                d.tap = LR2FrameTap.Current;
                d.depth = res.cameraDepthTexture;
                d.motion = res.motionVectorColor;
                d.size = LR2UrpAccess.Size(frame.Get<UniversalCameraData>());
                d.stack = VolumeManager.instance.stack;
                b.UseTexture(d.depth, AccessFlags.Read);
                b.UseTexture(d.motion, AccessFlags.Read);
                b.AllowGlobalStateModification(true);
                b.AllowPassCulling(false);
                b.SetRenderFunc(static (Data data, UnsafeGraphContext c) =>
                {
                    var cmd = CommandBufferHelpers.GetNativeCommandBuffer(c.cmd);
                    cmd.SetGlobalTexture(DepthId, data.depth);
                    cmd.SetGlobalTexture(MotionId, data.motion);
                    data.tap?.Motion(cmd, data.stack, data.size);
                });
            }
        }
    }

    internal sealed class LR2TapPicturePass : ScriptableRenderPass
    {
        private static readonly ProfilingSampler s_sampler = new ProfilingSampler("LR2 Picture for the Presenter");
        private sealed class Data { public LR2FrameTap tap; public TextureHandle picture; public RendererListHandle hud; }

        internal LR2TapPicturePass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            if (res.isActiveTargetBackBuffer || !res.activeColorTexture.IsValid()) return;
            using (var b = graph.AddUnsafePass<Data>("LR2 Picture for the Presenter", out var d, s_sampler))
            {
                d.tap = LR2FrameTap.Current;
                d.picture = res.activeColorTexture;
                d.hud = graph.CreateUIOverlayRendererList(frame.Get<UniversalCameraData>().camera, UISubset.All);
                b.UseTexture(d.picture, AccessFlags.Read);
                b.UseRendererList(d.hud);
                b.AllowGlobalStateModification(true);
                b.AllowPassCulling(false);
                b.SetRenderFunc(static (Data data, UnsafeGraphContext c) =>
                    data.tap?.Picture(CommandBufferHelpers.GetNativeCommandBuffer(c.cmd), data.picture, data.hud));
            }
        }
    }
}
