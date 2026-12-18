using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Rendering.Universal.ShaderGraph;
using UnityEditor.ShaderGraph;
using UnityEditor.ShaderGraph.Internal;
using UnityEditor.ShaderGraph.Serialization;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// B279: the paid building and ruins packs bring their materials as shader graphs for HDRP. This class lets Shader Graph write the same graph
    /// for URP and hands the result to <see cref="LR2GraphText"/>, which puts our light and HDRP's property names into it. The graphs themselves
    /// stay as they are. Compiled into URP's editor assembly, because Shader Graph opens its inner parts only to the pipelines.
    /// </summary>
    public static class LR2GraphPort
    {
        [Serializable] private class SystemData { public int m_SurfaceType, m_BlendMode, m_DoubleSidedMode, m_TransparentCullMode = 2, m_OpaqueCullMode = 2, m_SortPriority; public bool m_AlphaTest, m_SupportLodCrossFade, m_ZWrite, m_TransparentDepthPrepass; }
        [Serializable] private class LightingData { public bool m_BlendPreserveSpecular = true, m_ReceiveSSR = true, m_SpecularAA; public int m_SpecularOcclusionMode; }
        [Serializable] private class BuiltinData { public bool m_TransparencyFog = true; }
        [Serializable] private class HDLitData { public int m_MaterialType; }
        [Serializable] private class DecalData { public bool m_AffectsMetal, m_AffectsAO, m_AffectsSmoothness, m_AffectsAlbedo = true, m_AffectsNormal = true, m_AffectsEmission; public int m_DrawOrder; }

        /// <summary>True when the graph was made for HDRP.</summary>
        public static bool IsHdrpGraph(string path) => File.Exists(path) && File.ReadAllText(path).Contains("UnityEditor.Rendering.HighDefinition.ShaderGraph.HDTarget");

        public struct Result
        {
            public string text, raw;
            public bool decal;
            public List<KeyValuePair<string, Texture>> textures;
        }

        /// <summary>The graph as a URP shader called <paramref name="shaderName"/>.</summary>
        public static Result Port(string path, string shaderName)
        {
            string json = File.ReadAllText(path);
            var look = new LR2GraphText.Look();
            bool decal = false, unlit = false;
            foreach (string part in json.Split(new[] { "\n\n", "\r\n\r\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!part.Contains("UnityEditor.Rendering.HighDefinition.ShaderGraph.")) continue;
                if (part.Contains(".SystemData\""))
                {
                    var d = JsonUtility.FromJson<SystemData>(part);
                    look.transparent = d.m_SurfaceType == 1; look.blendMode = d.m_BlendMode; look.alphaTest = d.m_AlphaTest;
                    look.doubleSided = d.m_DoubleSidedMode; look.transparentCull = d.m_TransparentCullMode; look.opaqueCull = d.m_OpaqueCullMode;
                    look.sortPriority = d.m_SortPriority; look.crossFade = d.m_SupportLodCrossFade; look.zWrite = d.m_ZWrite;
                }
                else if (part.Contains(".LightingData\""))
                {
                    var d = JsonUtility.FromJson<LightingData>(part);
                    look.preserveSpecular = d.m_BlendPreserveSpecular; look.screenReflections = d.m_ReceiveSSR; look.occlusionOfReflections = d.m_SpecularOcclusionMode == 1; look.specularAA = d.m_SpecularAA;
                }
                else if (part.Contains(".BuiltinData\"")) look.fog = JsonUtility.FromJson<BuiltinData>(part).m_TransparencyFog;
                else if (part.Contains(".HDLitData\"")) look.translucent = JsonUtility.FromJson<HDLitData>(part).m_MaterialType == 5;
                else if (part.Contains(".DecalData\""))
                {
                    var d = JsonUtility.FromJson<DecalData>(part);
                    look.decalColor = d.m_AffectsAlbedo; look.decalNormal = d.m_AffectsNormal; look.decalMetal = d.m_AffectsMetal;
                    look.decalOcclusion = d.m_AffectsAO; look.decalSmoothness = d.m_AffectsSmoothness; look.drawOrder = d.m_DrawOrder;
                }
                else if (part.Contains(".DecalSubTarget\"")) decal = true;
                else if (part.Contains(".HDUnlitSubTarget\"")) unlit = true;
            }

            var graph = new GraphData { messageManager = new UnityEditor.Graphing.Util.MessageManager(), assetGuid = AssetDatabase.AssetPathToGUID(path) };
            MultiJson.Deserialize(graph, json);
            graph.OnEnable();
            graph.ValidateGraph();
            foreach (var t in graph.activeTargets.ToArray()) graph.SetTargetInactive(t, true);

            var target = new UniversalTarget();
            if (!target.TrySetActiveSubTarget(decal ? typeof(UniversalDecalSubTarget) : unlit ? typeof(UniversalUnlitSubTarget) : typeof(UniversalLitSubTarget)))
                throw new InvalidOperationException("[LR2] GRAPH PORT: URP has no such kind of shader: " + path);
            if (decal) SetDecal(target, look);
            else
            {
                target.allowMaterialOverride = true;
                target.surfaceType = look.transparent ? SurfaceType.Transparent : SurfaceType.Opaque;
                target.alphaMode = look.blendMode == 1 ? AlphaMode.Additive : look.blendMode == 4 ? AlphaMode.Premultiply : AlphaMode.Alpha;
                target.alphaClip = look.alphaTest;
                target.renderFace = look.doubleSided != 0 ? RenderFace.Both : RenderFace.Front;
                target.supportsLodCrossFade = true;
            }
            // HDRP and URP use two objects with the same name for these two
            foreach (var block in graph.GetNodes<BlockNode>())
            {
                if (block.descriptor == null) continue;
                if (block.descriptor.name == "NormalAlpha") block.descriptor = UniversalBlockFields.SurfaceDescription.NormalAlpha;
                else if (block.descriptor.name == "MAOSAlpha") block.descriptor = UniversalBlockFields.SurfaceDescription.MAOSAlpha;
            }
            graph.SetTargetActive(target, true);
            graph.SortAndUpdateActiveTargets();
            graph.UpdateActiveBlocks(graph.GetActiveBlocksForAllActiveTargets());

            var generator = new Generator(graph, null, GenerationMode.ForReals, Path.GetFileNameWithoutExtension(path), new Target[] { target }, new AssetCollection());
            string raw = generator.generatedShader;
            if (string.IsNullOrEmpty(raw)) throw new InvalidOperationException("[LR2] GRAPH PORT: Shader Graph wrote nothing for " + path);
            var result = new Result { raw = raw, decal = decal, textures = new List<KeyValuePair<string, Texture>>() };
            foreach (var t in generator.configuredTextures)
            {
                var texture = EditorUtility.EntityIdToObject(t.textureId) as Texture;
                if (texture != null) result.textures.Add(new KeyValuePair<string, Texture>(t.name, texture));
            }
            result.text = LR2GraphText.Convert(raw, shaderName, look, decal, unlit, AssetDatabase.GetAssetPath(AssetDatabase.LoadMainAssetAtPath(path)));
            return result;
        }

        // the settings of a decal lie in a private class
        private static void SetDecal(UniversalTarget target, LR2GraphText.Look look)
        {
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var sub = target.activeSubTarget;
            var data = sub.GetType().GetProperty("decalData", Any).GetValue(sub);
            void Set(string field, object value) => data.GetType().GetField(field, Any).SetValue(data, value);
            Set("affectsAlbedo", look.decalColor);
            Set("affectsNormal", look.decalNormal);
            Set("affectsNormalBlend", true);
            Set("affectsMAOS", look.decalMetal || look.decalOcclusion || look.decalSmoothness);
            Set("affectsEmission", false);
            Set("angleFade", true);
        }
    }
}
