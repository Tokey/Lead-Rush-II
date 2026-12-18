using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Rendering
{
    public enum EmissiveIntensityUnit { Nits = 0, EV100 = 1 }

    /// <summary>
    /// Brings keywords, blending and draw order of a material of ours in line with its values. Has to run after a script or a builder has
    /// changed textures, surface type, cut-out or glow of a material.
    /// </summary>
    public static class LR2Material
    {
        public const string LitShader = "LR2/Lit", UnlitShader = "LR2/Unlit", DecalShader = "LR2/Decal", GlowDecalShader = "LR2/Decal Glow", PackShaders = "LR2/Pack/";

        private static readonly int
            SurfaceType = Shader.PropertyToID("_SurfaceType"), BlendMode = Shader.PropertyToID("_BlendMode"), SortPriority = Shader.PropertyToID("_TransparentSortPriority"),
            AlphaCutoffEnable = Shader.PropertyToID("_AlphaCutoffEnable"), AlphaCutoff = Shader.PropertyToID("_AlphaCutoff"),
            DoubleSidedEnable = Shader.PropertyToID("_DoubleSidedEnable"), DoubleSidedNormalMode = Shader.PropertyToID("_DoubleSidedNormalMode"), DoubleSidedConstants = Shader.PropertyToID("_DoubleSidedConstants"),
            CullModeId = Shader.PropertyToID("_CullMode"), OpaqueCullMode = Shader.PropertyToID("_OpaqueCullMode"), TransparentCullMode = Shader.PropertyToID("_TransparentCullMode"),
            SrcBlend = Shader.PropertyToID("_SrcBlend"), DstBlend = Shader.PropertyToID("_DstBlend"), AlphaSrcBlend = Shader.PropertyToID("_AlphaSrcBlend"), AlphaDstBlend = Shader.PropertyToID("_AlphaDstBlend"),
            ZWrite = Shader.PropertyToID("_ZWrite"), TransparentZWrite = Shader.PropertyToID("_TransparentZWrite"), ZTestTransparent = Shader.PropertyToID("_ZTestTransparent"),
            NormalMap = Shader.PropertyToID("_NormalMap"), MaskMap = Shader.PropertyToID("_MaskMap"), DetailMap = Shader.PropertyToID("_DetailMap"), BaseColorMap = Shader.PropertyToID("_BaseColorMap"),
            SpecularColorMap = Shader.PropertyToID("_SpecularColorMap"), EmissiveColorMap = Shader.PropertyToID("_EmissiveColorMap"), CoatMask = Shader.PropertyToID("_CoatMask"), MaterialID = Shader.PropertyToID("_MaterialID"),
            UVBase = Shader.PropertyToID("_UVBase"), UVDetail = Shader.PropertyToID("_UVDetail"), UVEmissive = Shader.PropertyToID("_UVEmissive"),
            UVMappingMask = Shader.PropertyToID("_UVMappingMask"), UVDetailsMappingMask = Shader.PropertyToID("_UVDetailsMappingMask"), UVMappingMaskEmissive = Shader.PropertyToID("_UVMappingMaskEmissive"),
            RefractionModel = Shader.PropertyToID("_RefractionModel"), GeometricSpecularAA = Shader.PropertyToID("_EnableGeometricSpecularAA"), ReceivesSSR = Shader.PropertyToID("_ReceivesSSR"),
            UseEmissiveIntensity = Shader.PropertyToID("_UseEmissiveIntensity"), EmissiveIntensity = Shader.PropertyToID("_EmissiveIntensity"), IntensityUnit = Shader.PropertyToID("_EmissiveIntensityUnit"),
            EmissiveColor = Shader.PropertyToID("_EmissiveColor"), EmissiveColorLDR = Shader.PropertyToID("_EmissiveColorLDR"),
            AffectAlbedo = Shader.PropertyToID("_AffectAlbedo"), AffectNormal = Shader.PropertyToID("_AffectNormal"), AffectAO = Shader.PropertyToID("_AffectAO"), AffectMetal = Shader.PropertyToID("_AffectMetal"),
            AffectSmoothness = Shader.PropertyToID("_AffectSmoothness"), AffectEmission = Shader.PropertyToID("_AffectEmission");

        /// <summary>False when the material does not use a shader of ours.</summary>
        public static bool ValidateMaterial(Material m)
        {
            if (m == null || m.shader == null) return false;
            switch (m.shader.name)
            {
                case LitShader: ValidateLit(m); return true;
                case UnlitShader: ValidateUnlit(m); return true;
                case DecalShader:
                case GlowDecalShader: ValidateDecal(m); return true;
                default:
                    if (!m.shader.name.StartsWith(PackShaders, System.StringComparison.Ordinal)) return false;
                    ValidatePack(m);
                    return true;
            }
        }

        public static void SetSurfaceType(Material m, bool transparent) { m.SetFloat(SurfaceType, transparent ? 1f : 0f); ValidateMaterial(m); }
        public static void SetAlphaClipping(Material m, bool on) { m.SetFloat(AlphaCutoffEnable, on ? 1f : 0f); ValidateMaterial(m); }
        public static void SetAlphaCutoff(Material m, float cutoff) => m.SetFloat(AlphaCutoff, cutoff);

        public static void SetUseEmissiveIntensity(Material m, bool on)
        {
            m.SetFloat(UseEmissiveIntensity, on ? 1f : 0f);
            if (on) ApplyGlow(m);
        }

        public static void SetEmissiveColor(Material m, Color color)
        {
            if (m.GetFloat(UseEmissiveIntensity) > 0f) { m.SetColor(EmissiveColorLDR, color); ApplyGlow(m); }
            else m.SetColor(EmissiveColor, color);
        }

        public static void SetEmissiveIntensity(Material m, float intensity, EmissiveIntensityUnit unit)
        {
            // EV at ISO 100 to nits with the meter constant 12.5
            if (unit == EmissiveIntensityUnit.EV100) intensity = Mathf.Pow(2f, intensity - 3f);
            m.SetFloat(EmissiveIntensity, intensity);
            m.SetFloat(IntensityUnit, (float)unit);
            if (m.GetFloat(UseEmissiveIntensity) > 0f) ApplyGlow(m);
        }

        private static void ApplyGlow(Material m) => m.SetColor(EmissiveColor, m.GetColor(EmissiveColorLDR).linear * m.GetFloat(EmissiveIntensity));

        private static bool On(Material m, int id) => m.HasFloat(id) && m.GetFloat(id) > 0.5f;
        private static bool Has(Material m, int id) => m.HasTexture(id) && m.GetTexture(id) != null;
        private static int Int(Material m, int id, int other = 0) => m.HasFloat(id) ? Mathf.RoundToInt(m.GetFloat(id)) : other;
        private static void Key(Material m, string key, bool on) { if (on) m.EnableKeyword(key); else m.DisableKeyword(key); }
        private static Color Mask(int uv) => new Color(uv == 0 || uv > 3 ? 1f : 0f, uv == 1 ? 1f : 0f, uv == 2 ? 1f : 0f, uv == 3 ? 1f : 0f);

        private static void ValidateLit(Material m)
        {
            Key(m, "_NORMALMAP", Has(m, NormalMap));
            Key(m, "_MASKMAP", Has(m, MaskMap));
            Key(m, "_DETAIL_MAP", Has(m, DetailMap));
            Key(m, "_SPECULARCOLORMAP", Has(m, SpecularColorMap));
            Key(m, "_MATERIAL_FEATURE_SPECULAR_COLOR", Int(m, MaterialID, 1) == 4);
            Key(m, "_MATERIAL_FEATURE_CLEAR_COAT", m.GetFloat(CoatMask) > 0f);
            Key(m, "_ENABLE_GEOMETRIC_SPECULAR_AA", On(m, GeometricSpecularAA));
            Key(m, "_SCREENSPACEREFLECTIONS_OFF", !On(m, ReceivesSSR));
            int uv = Int(m, UVBase);
            Key(m, "_MAPPING_TRIPLANAR", uv == 5);
            m.SetColor(UVMappingMask, Mask(uv));
            m.SetColor(UVDetailsMappingMask, Mask(Int(m, UVDetail)));
            int uvGlow = Int(m, UVEmissive);
            m.SetColor(UVMappingMaskEmissive, Mask(uvGlow == 6 ? uv : uvGlow));
            BackSide(m);
            bool transparent = Surface(m);
            Key(m, "_REFRACTION_THIN", transparent && Int(m, RefractionModel) == 3);
            Glow(m);
        }

        // a shader ported from a graph of the building or ruins pack: the graph paints, the settings are HDRP's
        private static void ValidatePack(Material m)
        {
            if (!m.HasFloat(SurfaceType)) { m.enableInstancing = true; return; }      // a decal
            BackSide(m);
            Key(m, "_SCREENSPACEREFLECTIONS_OFF", !On(m, ReceivesSSR));
            Surface(m);
        }

        private static void BackSide(Material m)
        {
            int back = Int(m, DoubleSidedNormalMode, 1);
            m.SetVector(DoubleSidedConstants, back == 0 ? new Vector4(-1f, -1f, -1f, 0f) : back == 1 ? new Vector4(1f, 1f, -1f, 0f) : new Vector4(1f, 1f, 1f, 0f));
        }

        private static void ValidateUnlit(Material m)
        {
            bool transparent = Surface(m);
            if (!transparent) m.SetFloat(ZTestTransparent, (float)CompareFunction.LessEqual);
            else if (!m.HasFloat(ZTestTransparent) || m.GetFloat(ZTestTransparent) < 1f) m.SetFloat(ZTestTransparent, (float)CompareFunction.LessEqual);
            Glow(m);
        }

        // surface type, cut-out, sides, blending and draw order: the same for both
        private static bool Surface(Material m)
        {
            bool transparent = On(m, SurfaceType), cut = On(m, AlphaCutoffEnable), twoSided = On(m, DoubleSidedEnable);
            Key(m, "_SURFACE_TYPE_TRANSPARENT", transparent);
            Key(m, "_ALPHATEST_ON", cut);
            Key(m, "_DOUBLESIDED_ON", twoSided);
            m.doubleSidedGI = twoSided;
            int cull = Int(m, transparent ? TransparentCullMode : OpaqueCullMode, (int)CullMode.Back);
            m.SetFloat(CullModeId, twoSided ? (float)CullMode.Off : cull == 0 ? (float)CullMode.Back : cull);
            m.SetOverrideTag("RenderType", transparent ? "Transparent" : cut ? "TransparentCutout" : "Opaque");
            if (!transparent)
            {
                Blend(m, UnityEngine.Rendering.BlendMode.One, UnityEngine.Rendering.BlendMode.Zero);
                m.SetFloat(ZWrite, 1f);
                m.renderQueue = cut ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
                return false;
            }
            // additive: what is behind stays, everything else is laid over it
            Blend(m, UnityEngine.Rendering.BlendMode.One, Int(m, BlendMode) == 1 ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat(ZWrite, On(m, TransparentZWrite) ? 1f : 0f);
            int priority = Int(m, SortPriority);
            // a builder may have chosen a place of its own in the order of the see-through things
            if (priority != 0 || m.renderQueue <= 2500 || m.renderQueue >= 4000) m.renderQueue = (int)RenderQueue.Transparent + Mathf.Clamp(priority, -100, 100);
            return true;
        }

        private static void Blend(Material m, UnityEngine.Rendering.BlendMode src, UnityEngine.Rendering.BlendMode dst)
        {
            m.SetFloat(SrcBlend, (float)src);
            m.SetFloat(DstBlend, (float)dst);
            m.SetFloat(AlphaSrcBlend, (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat(AlphaDstBlend, (float)dst);
        }

        private static void Glow(Material m)
        {
            Key(m, "_EMISSIVE_COLOR_MAP", Has(m, EmissiveColorMap));
            // tells the light that bounces whether this surface is a lamp
            m.globalIlluminationFlags = m.GetColor(EmissiveColor).maxColorComponent > 0f ? MaterialGlobalIlluminationFlags.RealtimeEmissive : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }

        private static void ValidateDecal(Material m)
        {
            bool glow = On(m, AffectEmission) && m.GetColor(EmissiveColor).maxColorComponent > 0f;
            string want = glow ? GlowDecalShader : DecalShader;
            if (m.shader.name != want)
            {
                var s = Shader.Find(want);
                if (s != null) m.shader = s;
            }
            Key(m, "_COLORMAP", Has(m, BaseColorMap));
            Key(m, "_NORMALMAP", Has(m, NormalMap));
            Key(m, "_MASKMAP", Has(m, MaskMap));
            Key(m, "_EMISSIVEMAP", Has(m, EmissiveColorMap));
            Key(m, "_MATERIAL_AFFECTS_ALBEDO", On(m, AffectAlbedo));
            Key(m, "_MATERIAL_AFFECTS_NORMAL", On(m, AffectNormal));
            Key(m, "_MATERIAL_AFFECTS_MASKMAP", On(m, AffectAO) || On(m, AffectMetal) || On(m, AffectSmoothness));
            // URP draws decals one by one when their material is not instanced
            m.enableInstancing = true;
        }
    }
}
