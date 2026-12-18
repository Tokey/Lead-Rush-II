using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>Writes the exposure the eye has reached over the fixed one URP has just set.</summary>
    internal sealed class LR2ExposurePass : ScriptableRenderPass
    {
        private static readonly int StateId = Shader.PropertyToID("_State"), ExposureId = Shader.PropertyToID("_ExposureMultiplierTexture");
        private static readonly ProfilingSampler s_sampler = new ProfilingSampler("LR2 Set Exposure");
        private sealed class Data { public Material material; public MaterialPropertyBlock block; public BufferHandle state; }

        private readonly Material _material;
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private LR2Eye _eye;

        internal LR2ExposurePass(Material m) { _material = m; renderPassEvent = RenderPassEvent.BeforeRendering; }
        internal void Setup(LR2Eye eye) => _eye = eye;

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var exposure = LR2UrpAccess.Exposure(frame.Get<UniversalResourceData>());
            if (!exposure.IsValid()) return;
            using (var b = graph.AddRasterRenderPass<Data>("LR2 Set Exposure", out var d, s_sampler))
            {
                d.material = _material;
                d.block = _block;
                d.state = graph.ImportBuffer(_eye.State);
                b.UseBuffer(d.state, AccessFlags.Read);
                b.SetRenderAttachment(exposure, 0, AccessFlags.WriteAll);
                b.AllowPassCulling(false);
                b.SetRenderFunc(static (Data data, RasterGraphContext c) =>
                {
                    data.block.SetBuffer(StateId, data.state);
                    c.cmd.DrawProcedural(Matrix4x4.identity, data.material, 0, MeshTopology.Triangles, 3, 1, data.block);
                });
                // the graph leaves URP's own step out, because nothing of what it writes is left, and with it the line that tells the shaders
                b.SetGlobalTextureAfterPass(exposure, ExposureId);
            }
        }
    }

    /// <summary>Measures the finished light of the picture and lets the eye adapt. After a cut the new exposure goes onto this very picture.</summary>
    internal sealed class LR2MeasurePass : ScriptableRenderPass
    {
        private static readonly int
            StateId = Shader.PropertyToID("_State"), BinsId = Shader.PropertyToID("_Bins"), SourceId = Shader.PropertyToID("_Source"), SizeId = Shader.PropertyToID("_Size"),
            RangeId = Shader.PropertyToID("_Range"), EyeId = Shader.PropertyToID("_Eye"), CutId = Shader.PropertyToID("_Cut");
        private static readonly ProfilingSampler s_measure = new ProfilingSampler("LR2 Measure Light"), s_apply = new ProfilingSampler("LR2 Apply Exposure");

        private sealed class Data
        {
            public ComputeShader shader;
            public TextureHandle source;
            public BufferHandle state, bins;
            public Vector4 size, range, eye, cut;
            public Material material;
            public MaterialPropertyBlock block;
        }

        private readonly Material _material;
        private readonly ComputeShader _shader;
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private LR2Eye _eye;
        private LR2VolumeBridge.Eye _values;
        private bool _cut;

        internal LR2MeasurePass(Material m, ComputeShader s) { _material = m; _shader = s; renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing; }
        internal void Setup(LR2Eye eye, in LR2VolumeBridge.Eye values, bool cut) { _eye = eye; _values = values; _cut = cut; }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            var cam = frame.Get<UniversalCameraData>();
            if (_shader == null || !LR2UrpAccess.Exposure(res).IsValid() || res.isActiveTargetBackBuffer) return;
            var source = res.activeColorTexture;
            var state = graph.ImportBuffer(_eye.State);
            double now = Time.timeAsDouble;
            float passed = _cut ? 0f : Mathf.Clamp((float)(now - _eye.LastTime), 1e-4f, 0.25f);
            _eye.LastTime = now;
            _eye.Fresh = false;
            using (var b = graph.AddComputePass<Data>("LR2 Measure Light", out var d, s_measure))
            {
                float span = Mathf.Max(0.01f, _values.max - _values.min);
                d.shader = _shader;
                d.source = source;
                d.state = state;
                d.bins = graph.ImportBuffer(_eye.Bins);
                d.size = new Vector4(LR2UrpAccess.Size(cam).x, LR2UrpAccess.Size(cam).y, 0f, 0f);
                d.range = new Vector4(1f / span, -_values.min / span, _values.min, _values.max);
                d.eye = new Vector4(_values.compensation, passed, _values.toBright, _values.toDark);
                d.cut = new Vector4(_values.share.x, _values.share.y, 0f, 0f);
                b.UseTexture(source, AccessFlags.Read);
                b.UseBuffer(state, AccessFlags.ReadWrite);
                b.UseBuffer(d.bins, AccessFlags.ReadWrite);
                b.AllowPassCulling(false);
                b.SetRenderFunc(static (Data data, ComputeGraphContext c) =>
                {
                    var cmd = c.cmd;
                    cmd.SetComputeVectorParam(data.shader, SizeId, data.size);
                    cmd.SetComputeVectorParam(data.shader, RangeId, data.range);
                    cmd.SetComputeVectorParam(data.shader, EyeId, data.eye);
                    cmd.SetComputeVectorParam(data.shader, CutId, data.cut);
                    cmd.SetComputeTextureParam(data.shader, 0, SourceId, data.source);
                    cmd.SetComputeBufferParam(data.shader, 0, BinsId, data.bins);
                    cmd.SetComputeBufferParam(data.shader, 0, StateId, data.state);
                    cmd.DispatchCompute(data.shader, 0, ((int)data.size.x / 2 + 15) / 16, ((int)data.size.y / 2 + 15) / 16, 1);
                    cmd.SetComputeBufferParam(data.shader, 1, BinsId, data.bins);
                    cmd.SetComputeBufferParam(data.shader, 1, StateId, data.state);
                    cmd.DispatchCompute(data.shader, 1, 1, 1, 1);
                });
            }
            if (!_cut) return;
            using (var b = graph.AddRasterRenderPass<Data>("LR2 Apply Exposure", out var d, s_apply))
            {
                d.material = _material;
                d.block = _block;
                d.state = state;
                b.UseBuffer(state, AccessFlags.Read);
                b.SetRenderAttachment(source, 0, AccessFlags.ReadWrite);
                b.SetRenderFunc(static (Data data, RasterGraphContext c) =>
                {
                    data.block.SetBuffer(StateId, data.state);
                    c.cmd.DrawProcedural(Matrix4x4.identity, data.material, 1, MeshTopology.Triangles, 3, 1, data.block);
                });
            }
        }
    }
}
