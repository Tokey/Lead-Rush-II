using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>
    /// Draws the streaks of <see cref="Streak"/> into a picture of their own, before the post processing. The last step (LR2_Uber.shader) adds
    /// them to the light, in front of bloom and colour grading.
    /// </summary>
    public sealed class LR2StreakPass : ScriptableRenderPass
    {
        private const int MaxLevels = 12;
        /// <summary>The sun is many thousand times as bright as white. Its streak must not be.</summary>
        private const float Brightest = 60f;
        /// <summary>Seconds until a new light is there, and until an old one has gone.</summary>
        private const float Rise = 0.010f, Fall = 0.035f;

        private static readonly int
            StreakId = Shader.PropertyToID("_LR2Streak"), ParamsId = Shader.PropertyToID("_LR2StreakParams"), SourceId = Shader.PropertyToID("_Source"),
            SecondId = Shader.PropertyToID("_Second"), MotionId = Shader.PropertyToID("_Motion"), TexelId = Shader.PropertyToID("_Texel"), ValuesId = Shader.PropertyToID("_Values");
        private static readonly ProfilingSampler s_step = new ProfilingSampler("LR2 Streaks");
        private static readonly MaterialPropertyBlock s_block = new MaterialPropertyBlock();

        private sealed class StepData
        {
            public Material material;
            public int pass;
            public TextureHandle source, second, motion;
            public Vector4 texel, values;
        }

        /// <summary>What one camera keeps from picture to picture.</summary>
        private sealed class Kept
        {
            public readonly RTHandle[] bright = new RTHandle[2];
            public RTHandle result;
            public int turn, frame = -10;
            public void Release() { bright[0]?.Release(); bright[1]?.Release(); result?.Release(); bright[0] = bright[1] = result = null; }
        }

        private readonly Material _material;
        private readonly Dictionary<Camera, Kept> _kept = new Dictionary<Camera, Kept>();
        private readonly List<Camera> _gone = new List<Camera>();
        private readonly TextureHandle[] _down = new TextureHandle[MaxLevels];
        private readonly int[] _width = new int[MaxLevels];
        private Streak _look;
        private bool _cut;

        internal LR2StreakPass(Material material)
        {
            _material = material;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        }

        /// <summary>No streaks in the picture that is drawn next.</summary>
        internal static void Off() => Shader.SetGlobalVector(ParamsId, Vector4.zero);

        internal bool Setup(Streak look, bool cut)
        {
            _look = look;
            _cut = cut;
            return _material != null && look != null && look.active && look.intensity.value > 0.0005f;
        }

        internal void Dispose()
        {
            foreach (var k in _kept.Values) k.Release();
            _kept.Clear();
        }

        private Kept Of(Camera camera)
        {
            if (_kept.TryGetValue(camera, out var k)) return k;
            _gone.Clear();
            foreach (var p in _kept) if (p.Key == null) _gone.Add(p.Key);
            foreach (var c in _gone) { _kept[c].Release(); _kept.Remove(c); }
            return _kept[camera] = new Kept();
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            var cam = frame.Get<UniversalCameraData>();
            if (res.isActiveTargetBackBuffer || !res.activeColorTexture.IsValid()) return;
            var size = graph.GetTextureDesc(res.activeColorTexture);
            int w = Mathf.Max(8, size.width / 2), h = Mathf.Max(8, size.height / 2);
            var kept = Of(cam.camera);
            var wanted = new RenderTextureDescriptor(w, h, GraphicsFormat.B10G11R11_UFloatPack32, GraphicsFormat.None, 1) { msaaSamples = 1 };
            bool made = RenderingUtils.ReAllocateHandleIfNeeded(ref kept.bright[0], wanted, FilterMode.Bilinear, TextureWrapMode.Clamp, 1, 0f, "_LR2StreakBrightA");
            made |= RenderingUtils.ReAllocateHandleIfNeeded(ref kept.bright[1], wanted, FilterMode.Bilinear, TextureWrapMode.Clamp, 1, 0f, "_LR2StreakBrightB");
            RenderingUtils.ReAllocateHandleIfNeeded(ref kept.result, wanted, FilterMode.Bilinear, TextureWrapMode.Clamp, 1, 0f, "_LR2Streak");
            bool motion = res.motionVectorColor.IsValid();
            bool follows = motion && !made && !_cut && kept.frame == Time.frameCount - 1;
            kept.frame = Time.frameCount;
            kept.turn ^= 1;
            var now = graph.ImportTexture(kept.bright[kept.turn]);
            var old = graph.ImportTexture(kept.bright[kept.turn ^ 1]);
            var result = graph.ImportTexture(kept.result);
            float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            var values = new Vector4(_look.threshold.value, Brightest, follows ? 1f - Mathf.Exp(-dt / Rise) : 1f, 1f - Mathf.Exp(-dt / Fall));
            Step(graph, 0, res.activeColorTexture, size.width, size.height, follows ? old : TextureHandle.nullHandle, follows ? res.motionVectorColor : TextureHandle.nullHandle, now, values);

            // half as wide again and again
            int levels = 1;
            _down[0] = now;
            _width[0] = w;
            while (levels < MaxLevels && _width[levels - 1] > 6)
            {
                _width[levels] = _width[levels - 1] / 2;
                _down[levels] = Picture(graph, _width[levels], h, "_LR2StreakDown");
                Step(graph, 1, _down[levels - 1], _width[levels - 1], h, TextureHandle.nullHandle, TextureHandle.nullHandle, _down[levels], default);
                levels++;
            }
            // and back
            var reach = new Vector4(_look.stretch.value, 0f, 0f, 0f);
            var coarse = _down[levels - 1];
            for (int l = levels - 2; l >= 0; l--)
            {
                var to = l == 0 ? result : Picture(graph, _width[l], h, "_LR2StreakUp");
                Step(graph, 2, coarse, _width[l + 1], h, _down[l], TextureHandle.nullHandle, to, reach);
                coarse = to;
            }
            Shader.SetGlobalTexture(StreakId, kept.result);
            var tint = _look.tint.value.linear * (_look.intensity.value * 5f);
            Shader.SetGlobalVector(ParamsId, new Vector4(tint.r, tint.g, tint.b, 1f));
        }

        private static TextureHandle Picture(RenderGraph graph, int width, int height, string name) =>
            graph.CreateTexture(new TextureDesc(width, height) { format = GraphicsFormat.B10G11R11_UFloatPack32, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = name });

        private void Step(RenderGraph graph, int pass, TextureHandle source, int width, int height, TextureHandle second, TextureHandle motion, TextureHandle to, Vector4 values)
        {
            using (var b = graph.AddRasterRenderPass<StepData>("LR2 Streaks", out var d, s_step))
            {
                d.material = _material;
                d.pass = pass;
                d.source = source;
                d.second = second;
                d.motion = motion;
                d.texel = new Vector4(1f / width, 1f / height, width, height);
                d.values = values;
                b.UseTexture(source);
                if (second.IsValid()) b.UseTexture(second);
                if (motion.IsValid()) b.UseTexture(motion);
                b.SetRenderAttachment(to, 0, AccessFlags.Write);
                b.AllowPassCulling(false);
                b.SetRenderFunc(static (StepData s, RasterGraphContext c) =>
                {
                    s_block.Clear();
                    s_block.SetTexture(SourceId, s.source);
                    if (s.second.IsValid()) s_block.SetTexture(SecondId, s.second);
                    if (s.motion.IsValid()) s_block.SetTexture(MotionId, s.motion);
                    s_block.SetVector(TexelId, s.texel);
                    s_block.SetVector(ValuesId, s.values);
                    c.cmd.DrawProcedural(Matrix4x4.identity, s.material, s.pass, MeshTopology.Triangles, 3, 1, s_block);
                });
            }
        }
    }
}
