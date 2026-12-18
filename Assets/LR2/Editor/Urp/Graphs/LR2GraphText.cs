using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LR2.EditorTools
{
    /// <summary>
    /// The text side of <see cref="LR2GraphPort"/>: takes the URP shader that Shader Graph wrote and gives it our light (LR2GraphForwardPass.hlsl)
    /// and the names HDRP's materials use for their settings. Knows nothing of Unity, so it can be tried without it.
    /// </summary>
    public static class LR2GraphText
    {
        /// <summary>The settings the HDRP graph had.</summary>
        public sealed class Look
        {
            public bool transparent, alphaTest, crossFade, zWrite, preserveSpecular = true, screenReflections = true, occlusionOfReflections, specularAA, fog = true, translucent;
            public int blendMode, doubleSided, transparentCull = 2, opaqueCull = 2, sortPriority, drawOrder;
            public bool decalColor = true, decalNormal = true, decalMetal, decalOcclusion, decalSmoothness;
        }

        private static readonly string[] LitPasses = { "ForwardLit", "ShadowCaster", "MotionVectors", "DepthOnly", "DepthNormals", "Meta" };
        private static readonly string[] UnlitPasses = { "Universal Forward", "Unlit", "ShadowCaster", "MotionVectors", "DepthOnly", "DepthNormalsOnly", "DepthNormals" };
        private static readonly string[] DecalPasses = { "DBufferProjector" };

        // the same switches as LR2/Lit, so both kinds of material need the same programs
        private const string ForwardKeywords = @"#pragma shader_feature_local _ALPHATEST_ON
#pragma shader_feature_local _DOUBLESIDED_ON
#pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
#pragma shader_feature_local_fragment _SCREENSPACEREFLECTIONS_OFF
#include_with_pragmas ""Assets/LR2/Shaders/Urp/LR2Keywords.hlsl""
// the screen reflections belong to what is behind a transparent surface, not to the surface
#if defined(_SURFACE_TYPE_TRANSPARENT) && !defined(_SCREENSPACEREFLECTIONS_OFF)
    #define _SCREENSPACEREFLECTIONS_OFF 1
#endif
";

        public static string Convert(string raw, string name, Look look, bool decal, bool unlit, string source)
        {
            string text = raw.Replace("\r\n", "\n");
            text = new Regex("^\\s*Shader\\s+\"[^\"]*\"").Replace(text, $"// Written by LR2GraphPort from {source}. Do not edit: LR2 > Rendering > Port the Material Packs writes it again.\nShader \"{name}\"", 1);

            var keep = new HashSet<string>(decal ? DecalPasses : unlit ? UnlitPasses : LitPasses);
            int kept = 0;
            text = Regex.Replace(text, @"^[ \t]*Pass[ \t]*\n[ \t]*\{.*?ENDHLSL[ \t]*\n\s*\}[ \t]*\n", m =>
            {
                string pass = Regex.Match(m.Value, "Name\\s+\"([^\"]+)\"").Groups[1].Value;
                if (!keep.Contains(pass)) return "";
                kept++;
                return decal ? m.Value : Pass(m.Value, pass, look);
            }, RegexOptions.Singleline | RegexOptions.Multiline);
            if (kept == 0) throw new InvalidOperationException("no pass was kept in " + name);

            text = Regex.Replace(text, @"^[ \t]*CustomEditor(ForRenderPipeline)?\s.*\n", "", RegexOptions.Multiline);
            text = Regex.Replace(text, @"^[ \t]*FallBack\s.*\n", "FallBack Off\n", RegexOptions.Multiline);
            text = Regex.Replace(text, "^[ \\t]*\"ShaderGraph(Shader|TargetId)\"\\s*=.*\\n", "", RegexOptions.Multiline);
            if (!decal) text = AddProperties(text, look);
            // Shader Graph indents nothing: many empty lines in a row help nobody
            text = Regex.Replace(text, @"[ \t]+\n", "\n");
            return Regex.Replace(text, @"\n{3,}", "\n\n");
        }

        private static string Pass(string pass, string name, Look look)
        {
            pass = pass.Replace("[_Cull]", "[_CullMode]").Replace("[_SrcBlendAlpha]", "[_AlphaSrcBlend]").Replace("[_DstBlendAlpha]", "[_AlphaDstBlend]").Replace("ZTest [_ZTest]", "ZTest LEqual");
            pass = Regex.Replace(pass, @"^[ \t]*AlphaToMask\s.*\n", "", RegexOptions.Multiline);
            // the batcher of the pipeline draws these objects, never instancing
            pass = Regex.Replace(pass, @"^[ \t]*#pragma (multi_compile_instancing|instancing_options renderinglayer)[ \t]*\n", "", RegexOptions.Multiline);
            pass = pass.Replace("CBUFFER_START(UnityPerMaterial)\n", "CBUFFER_START(UnityPerMaterial)\nfloat4 _DoubleSidedConstants;\nfloat _BlendMode;\nfloat _EnableFogOnTransparent;\nfloat _EnableBlendModePreserveSpecularLighting;\nfloat _ReceivesShadows;\n");
            if (name == "ForwardLit")
            {
                string switches = ForwardKeywords.Replace("\r\n", "\n");
                if (look.occlusionOfReflections) switches += "#define LR2_SPECULAR_FROM_AO 1\n";
                if (look.translucent) switches += "#define LR2_TRANSLUCENT 1\n";
                pass = Between(pass, "// Keywords\n", "// GraphKeywords", switches);
                pass = pass.Replace("Packages/com.unity.render-pipelines.universal/Editor/ShaderGraph/Includes/PBRForwardPass.hlsl", "Assets/LR2/Shaders/Urp/LR2GraphForwardPass.hlsl");
            }
            else if (name == "DepthNormals")
            {
                pass = pass.Replace("// Keywords\n", "// Keywords\n#pragma shader_feature_local_fragment _DOUBLESIDED_ON\n");
                pass = pass.Replace("Packages/com.unity.render-pipelines.universal/Editor/ShaderGraph/Includes/DepthNormalsOnlyPass.hlsl", "Assets/LR2/Shaders/Urp/LR2GraphNormalsPass.hlsl");
            }
            return pass;
        }

        private static string Between(string text, string from, string to, string now)
        {
            int a = text.IndexOf(from, StringComparison.Ordinal);
            int b = a < 0 ? -1 : text.IndexOf(to, a, StringComparison.Ordinal);
            if (b < 0) throw new InvalidOperationException("the written shader has no part between " + from.Trim() + " and " + to);
            a += from.Length;
            return text.Substring(0, a) + now + text.Substring(b);
        }

        private static string AddProperties(string text, Look look)
        {
            int open = text.IndexOf('{', text.IndexOf("Properties", StringComparison.Ordinal)), depth = 0, close = -1;
            for (int i = open; i < text.Length; i++)
            {
                if (text[i] == '{') depth++;
                else if (text[i] == '}' && --depth == 0) { close = i; break; }
            }
            if (close < 0) throw new InvalidOperationException("the written shader has no property block");
            string have = text.Substring(open, close - open);
            var more = new StringBuilder();
            void Number(string n, float v) { if (!Regex.IsMatch(have, "\\b" + n + "\\s*\\(")) more.Append("[HideInInspector]").Append(n).Append("(\"").Append(n).Append("\", Float) = ").Append(v.ToString(CultureInfo.InvariantCulture)).Append('\n'); }
            Number("_SurfaceType", look.transparent ? 1 : 0);
            Number("_BlendMode", look.blendMode);
            Number("_AlphaCutoffEnable", look.alphaTest ? 1 : 0);
            Number("_DoubleSidedEnable", look.doubleSided != 0 ? 1 : 0);
            // HDRP counts here: 0 off, 1 on (normal unchanged), 2 flipped, 3 mirrored; in a material: 0 flip, 1 mirror, 2 none
            Number("_DoubleSidedNormalMode", look.doubleSided == 2 ? 0 : look.doubleSided == 3 ? 1 : 2);
            if (!Regex.IsMatch(have, "\\b_DoubleSidedConstants\\s*\\(")) more.Append("[HideInInspector]_DoubleSidedConstants(\"_DoubleSidedConstants\", Vector) = (1, 1, -1, 0)\n");
            Number("_CullMode", 2);
            Number("_OpaqueCullMode", look.opaqueCull);
            Number("_TransparentCullMode", look.transparentCull);
            Number("_SrcBlend", 1);
            Number("_DstBlend", 0);
            Number("_AlphaSrcBlend", 1);
            Number("_AlphaDstBlend", 0);
            Number("_ZWrite", look.transparent ? 0 : 1);
            Number("_TransparentZWrite", look.zWrite ? 1 : 0);
            Number("_TransparentSortPriority", look.sortPriority);
            Number("_ReceivesSSR", look.screenReflections ? 1 : 0);
            Number("_ReceivesShadows", 1);
            Number("_EnableFogOnTransparent", look.fog ? 1 : 0);
            Number("_EnableBlendModePreserveSpecularLighting", look.preserveSpecular ? 1 : 0);
            return text.Substring(0, close) + more + text.Substring(close);
        }
    }
}
