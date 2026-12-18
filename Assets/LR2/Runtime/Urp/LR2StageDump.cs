using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace LR2.Rendering
{
    /// <summary>
    /// For looking for faults: <c>-lr2UrpStages &lt;folder&gt;</c> saves, for every picture that a check takes, what the frame looked like after each
    /// of its parts, as the raw numbers of the graphics card, plus the textures the parts worked with and the values and switches all
    /// shaders see. <c>-lr2UrpStagesOf outside_view,spawn_0</c> limits it to some pictures.
    /// </summary>
    internal sealed class LR2StageDump : ScriptableRenderPass
    {
        private static readonly string s_folder = Folder(Argument("-lr2UrpStages"));
        private static readonly string[] s_of = Argument("-lr2UrpStagesOf")?.Split(',');

        private static string Picture => LR2.World.LR2PairShots.Taking;

        internal static bool Wanted => s_folder != null && Picture != null && (s_of == null || Array.IndexOf(s_of, Picture) >= 0);

        private sealed class Data { public TextureHandle texture; public string file; }

        private readonly string _name;

        private LR2StageDump(string name, RenderPassEvent when) { _name = name; renderPassEvent = when; }

        internal static readonly LR2StageDump[] All = s_folder == null ? Array.Empty<LR2StageDump>() : new[]
        {
            new LR2StageDump("0_prepass", RenderPassEvent.AfterRenderingPrePasses), new LR2StageDump("1_opaque", RenderPassEvent.AfterRenderingOpaques),
            new LR2StageDump("2_sky", RenderPassEvent.AfterRenderingSkybox), new LR2StageDump("3_fog", RenderPassEvent.BeforeRenderingTransparents),
            new LR2StageDump("4_clear", RenderPassEvent.AfterRenderingTransparents), new LR2StageDump("5_before_post", RenderPassEvent.BeforeRenderingPostProcessing),
            new LR2StageDump("6_after_post", RenderPassEvent.AfterRenderingPostProcessing),
        };

        private static string Folder(string path)
        {
            if (path != null) Directory.CreateDirectory(path);
            return path;
        }

        private static string Argument(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var r = frame.Get<UniversalResourceData>();
            if (_name == "0_prepass")
            {
                Depth(graph, r.activeDepthTexture, "0_depth");
                Save(graph, r.cameraNormalsTexture, "0_normals");
                Save(graph, LR2UrpAccess.Exposure(r), "0_exposure");
                return;
            }
            if (!r.isActiveTargetBackBuffer) Save(graph, r.activeColorTexture, _name);
            if (_name != "5_before_post") return;
            Depth(graph, r.activeDepthTexture, "5_depth");
            Depth(graph, r.cameraDepthTexture, "5_depth_texture");
            Save(graph, LR2UrpAccess.Exposure(r), "5_exposure");
            Save(graph, r.ssaoTexture, "5_occlusion");
            Save(graph, r.motionVectorColor, "5_motion");
            Save(graph, LR2UrpAccess.Reflections(r), "5_reflections");
            Save(graph, LR2UrpAccess.BouncedLight(r), "5_bounced");
            Save(graph, LR2UrpAccess.FogColumns(frame), "5_fog_columns");
            Depth(graph, r.mainShadowsTexture, "5_sun_shadows");
            var d = r.dBuffer;
            for (int i = 0; d != null && i < d.Length; i++) Save(graph, d[i], "5_decals_" + i);
        }

        // a depth buffer cannot be read back directly
        private static void Depth(RenderGraph graph, TextureHandle t, string name)
        {
            if (!t.IsValid()) return;
            var size = graph.GetTextureDesc(t);
            if (size.width < 8) { Save(graph, t, name); return; }
            var copy = graph.CreateTexture(new TextureDesc(size.width, size.height) { format = GraphicsFormat.R32_SFloat, name = "LR2 " + name });
            graph.AddBlitPass(t, copy, Vector2.one, Vector2.zero, passName: "LR2 Copy " + name);
            Save(graph, copy, name);
        }

        private static void Save(RenderGraph graph, TextureHandle t, string name)
        {
            if (!t.IsValid()) return;
            using (var b = graph.AddUnsafePass<Data>("LR2 Save " + name, out var d))
            {
                d.texture = t;
                d.file = Path.Combine(s_folder, Picture + "." + name);
                b.UseTexture(t, AccessFlags.Read);
                b.AllowPassCulling(false);
                b.SetRenderFunc(static (Data data, UnsafeGraphContext c) =>
                {
                    RenderTexture rt = data.texture;
                    string file = data.file;
                    if (rt == null) { File.WriteAllText(file + ".txt", "no texture"); return; }
                    string head = $"{rt.width} {rt.height} {Mathf.Max(1, rt.volumeDepth)} {rt.graphicsFormat} {rt.dimension}";
                    CommandBufferHelpers.GetNativeCommandBuffer(c.cmd).RequestAsyncReadback(rt, 0, q => Write(file, head, q));
                });
            }
        }

        private static void Write(string file, string head, AsyncGPUReadbackRequest q)
        {
            if (q.hasError) { File.WriteAllText(file + ".txt", "could not be read: " + head); return; }
            using (var s = File.Create(file + ".raw"))
                for (int i = 0; i < q.layerCount; i++) s.Write(q.GetData<byte>(i).ToArray());
            File.WriteAllText(file + ".txt", head);
        }

        /// <summary>The numbers and switches every shader sees, at the end of the camera.</summary>
        internal static void Values(Camera camera)
        {
            AsyncGPUReadback.WaitAllRequests();
            var t = new StringBuilder();
            foreach (string n in new[] { "_MainLightColor", "_MainLightPosition", "_MainLightShadowParams", "_MainLightOcclusionProbes", "_MainLightLayerMask", "_AdditionalLightsCount", "_LR2SkyTint", "_LR2LightParams", "_LR2ContactParams", "_LR2ToneCurve",
                                         "_ScreenParams", "_ScaledScreenParams", "_ZBufferParams", "_ProjectionParams", "_AmbientOcclusionParam", "_GlossyEnvironmentColor", "_GlossyEnvironmentCubeMap_HDR", "_FPParams0", "_FPParams1", "_FPParams2", "unity_FogColor", "_WorldSpaceCameraPos", "_FogColumnGridSize" })
                t.Append(n).Append(' ').Append(Shader.GetGlobalVector(n).ToString("0.######")).Append('\n');
            foreach (string n in new[] { "_ExposureMultiplierTexture", "_GlossyEnvironmentCubeMap", "_LR2_FGD", "_ScreenSpaceOcclusionTexture", "_CameraDepthTexture", "_FogColumns", "_MainLightShadowmapTexture", "_LR2ContactShadows" })
                t.Append(n).Append(' ').Append(Shader.GetGlobalTexture(n)).Append('\n');
            t.Append("switches: ").Append(string.Join(" ", Shader.enabledGlobalKeywords.Select(k => k.name))).Append('\n');
            t.Append("camera: ").Append(camera.name).Append(' ').Append(camera.transform.position).Append(" near ").Append(camera.nearClipPlane).Append(" far ").Append(camera.farClipPlane).Append(" mask ").Append(camera.cullingMask).Append(" hdr ").Append(camera.allowHDR).Append('\n');
            File.WriteAllText(Path.Combine(s_folder, Picture + ".values.txt"), t.ToString());
        }
    }
}
