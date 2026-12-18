#ifndef LR2_LIT_INPUT_INCLUDED
#define LR2_LIT_INPUT_INCLUDED

// What an LR2/Lit material stores and how its textures become a surface. Names and meaning are those of HDRP/Lit, so every material of the
// project keeps its values.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/NormalSurfaceGradient.hlsl"

TEXTURE2D(_BaseColorMap);       SAMPLER(sampler_BaseColorMap);
TEXTURE2D(_MaskMap);            SAMPLER(sampler_MaskMap);
TEXTURE2D(_NormalMap);          SAMPLER(sampler_NormalMap);
TEXTURE2D(_DetailMap);          SAMPLER(sampler_DetailMap);
TEXTURE2D(_EmissiveColorMap);
TEXTURE2D(_SpecularColorMap);
TEXTURE2D(_CoatMaskMap);

// Unity refuses a sampler whose own texture the program does not read, and the pass that only writes normals reads no colour
#if defined(LR2_PASS_DEPTH_NORMALS)
    #define LR2_MASK_SAMPLER sampler_MaskMap
#else
    #define LR2_MASK_SAMPLER sampler_BaseColorMap
#endif

CBUFFER_START(UnityPerMaterial)
float4 _BaseColorMap_ST;
float4 _DetailMap_ST;
float4 _EmissiveColorMap_ST;
float4 _BaseColor;
float4 _SpecularColor;
float4 _EmissiveColor;
float4 _UVMappingMask;
float4 _UVDetailsMappingMask;
float4 _UVMappingMaskEmissive;
float4 _DoubleSidedConstants;
float4 _TransmittanceColor;
float _Metallic;
float _Smoothness;
float _MetallicRemapMin;
float _MetallicRemapMax;
float _SmoothnessRemapMin;
float _SmoothnessRemapMax;
float _AORemapMin;
float _AORemapMax;
float _AlphaRemapMin;
float _AlphaRemapMax;
float _NormalScale;
float _DetailAlbedoScale;
float _DetailNormalScale;
float _DetailSmoothnessScale;
float _LinkDetailsWithBase;
float _TexWorldScale;
float _ObjectSpaceUVMapping;
float _EnergyConservingSpecularColor;
float _AlbedoAffectEmissive;
float _EmissiveExposureWeight;
float _AlphaCutoff;
float _CoatMask;
float _BlendMode;
float _EnableBlendModePreserveSpecularLighting;
float _EnableFogOnTransparent;
float _ReceivesShadows;
float _SpecularAAScreenSpaceVariance;
float _SpecularAAThreshold;
CBUFFER_END

// names URP's depth, shadow and motion passes use
#define _BaseMap_ST _BaseColorMap_ST
#define _Cutoff _AlphaCutoff
half4 SampleBaseMap(float2 uv) { return SAMPLE_TEXTURE2D(_BaseColorMap, sampler_BaseColorMap, uv); }

struct LR2Mapping
{
    float2 uv;                  // plain mapping
    float2 uvZY, uvXZ, uvXY;    // projection along the three axes
    float3 weights;
    float3 normalWS, tangentWS, bitangentWS;
};

float4 LR2Sample(TEXTURE2D_PARAM(tex, samp), LR2Mapping m)
{
#if defined(_MAPPING_TRIPLANAR)
    float4 v = 0;
    if (m.weights.x > 0.0) v += m.weights.x * SAMPLE_TEXTURE2D(tex, samp, m.uvZY);
    if (m.weights.y > 0.0) v += m.weights.y * SAMPLE_TEXTURE2D(tex, samp, m.uvXZ);
    if (m.weights.z > 0.0) v += m.weights.z * SAMPLE_TEXTURE2D(tex, samp, m.uvXY);
    return v;
#else
    return SAMPLE_TEXTURE2D(tex, samp, m.uv);
#endif
}

// Normals as slopes: slopes of several maps and of the three projections can be added up.
float3 LR2SampleSlope(TEXTURE2D_PARAM(tex, samp), LR2Mapping m, float scale, bool detail)
{
#if defined(_MAPPING_TRIPLANAR)
    float2 x = 0, y = 0, z = 0;
    if (m.weights.x > 0.0) { float4 t = SAMPLE_TEXTURE2D(tex, samp, m.uvZY); x = m.weights.x * (detail ? UnpackDerivativeNormalAG(t, scale) : UnpackDerivativeNormalRGorAG(t, scale)); }
    if (m.weights.y > 0.0) { float4 t = SAMPLE_TEXTURE2D(tex, samp, m.uvXZ); y = m.weights.y * (detail ? UnpackDerivativeNormalAG(t, scale) : UnpackDerivativeNormalRGorAG(t, scale)); }
    if (m.weights.z > 0.0) { float4 t = SAMPLE_TEXTURE2D(tex, samp, m.uvXY); z = m.weights.z * (detail ? UnpackDerivativeNormalAG(t, scale) : UnpackDerivativeNormalRGorAG(t, scale)); }
    return SurfaceGradientFromVolumeGradient(m.normalWS, float3(z.x + y.x, z.y + x.y, x.x + y.y));
#else
    float4 t = SAMPLE_TEXTURE2D(tex, samp, m.uv);
    return SurfaceGradientFromTBN(detail ? UnpackDerivativeNormalAG(t, scale) : UnpackDerivativeNormalRGorAG(t, scale), m.tangentWS, m.bitangentWS);
#endif
}

struct LR2Vertex
{
    float3 positionWS;
    float3 normalWS;            // of the mesh, turned towards the viewer for double sided surfaces
    float4 tangentWS;
    float2 uv0, uv1;
    bool frontFace;
};

void LR2MakeMappings(LR2Vertex v, out LR2Mapping base, out LR2Mapping detail)
{
    base = (LR2Mapping)0;
    base.normalWS = v.normalWS;
    base.tangentWS = v.tangentWS.xyz;
    base.bitangentWS = cross(v.normalWS, v.tangentWS.xyz) * v.tangentWS.w;
    float2 uv = _UVMappingMask.x * v.uv0 + _UVMappingMask.y * v.uv1;
    float2 uvDetail = _UVDetailsMappingMask.x * v.uv0 + _UVDetailsMappingMask.y * v.uv1;
    detail = base;
    base.uv = uv * _BaseColorMap_ST.xy + _BaseColorMap_ST.zw;
    detail.uv = uvDetail * _DetailMap_ST.xy + _DetailMap_ST.zw;
    if (_LinkDetailsWithBase > 0.0) detail.uv = detail.uv * _BaseColorMap_ST.xy + _BaseColorMap_ST.zw;
#if defined(_MAPPING_TRIPLANAR)
    float3 p = GetAbsolutePositionWS(v.positionWS) * _TexWorldScale;
    float3 n = v.normalWS;
    if (_ObjectSpaceUVMapping > 0.0) { p = TransformWorldToObject(v.positionWS); n = TransformWorldToObjectNormal(n); }
    base.weights = detail.weights = ComputeTriplanarWeights(n);
    base.uvZY = p.zy * _BaseColorMap_ST.xy + _BaseColorMap_ST.zw;
    base.uvXZ = p.xz * _BaseColorMap_ST.xy + _BaseColorMap_ST.zw;
    base.uvXY = p.xy * _BaseColorMap_ST.xy + _BaseColorMap_ST.zw;
    detail.uvZY = p.zy * _DetailMap_ST.xy + _DetailMap_ST.zw;
    detail.uvXZ = p.xz * _DetailMap_ST.xy + _DetailMap_ST.zw;
    detail.uvXY = p.xy * _DetailMap_ST.xy + _DetailMap_ST.zw;
    if (_LinkDetailsWithBase > 0.0)
    {
        detail.uvZY = detail.uvZY * _BaseColorMap_ST.xy + _BaseColorMap_ST.zw;
        detail.uvXZ = detail.uvXZ * _BaseColorMap_ST.xy + _BaseColorMap_ST.zw;
        detail.uvXY = detail.uvXY * _BaseColorMap_ST.xy + _BaseColorMap_ST.zw;
    }
#endif
}

// The surface at one point. normalWS: with the bumps of the normal maps.
struct LR2Painted
{
    float3 baseColor;
    float3 specularColor;
    float3 emissive;
    float3 normalWS;
    float alpha, metallic, smoothness, ambientOcclusion, coatMask;
};

LR2Painted LR2ReadMaterial(LR2Vertex v)
{
    LR2Mapping base, detail;
    LR2MakeMappings(v, base, detail);
    LR2Painted p = (LR2Painted)0;

    float4 color = LR2Sample(TEXTURE2D_ARGS(_BaseColorMap, sampler_BaseColorMap), base) * _BaseColor;
    p.baseColor = color.rgb;
    p.alpha = lerp(_AlphaRemapMin, _AlphaRemapMax, color.a);

#if defined(_MASKMAP)
    float4 mask = LR2Sample(TEXTURE2D_ARGS(_MaskMap, LR2_MASK_SAMPLER), base);
    p.metallic = lerp(_MetallicRemapMin, _MetallicRemapMax, mask.r);
    p.ambientOcclusion = lerp(_AORemapMin, _AORemapMax, mask.g);
    p.smoothness = lerp(_SmoothnessRemapMin, _SmoothnessRemapMax, mask.a);
    float detailMask = mask.b;
#else
    p.metallic = _Metallic;
    p.ambientOcclusion = 1.0;
    p.smoothness = _Smoothness;
    float detailMask = 1.0;
#endif

    float3 slope = 0;
#if defined(_NORMALMAP)
    slope = LR2SampleSlope(TEXTURE2D_ARGS(_NormalMap, sampler_NormalMap), base, _NormalScale, false);
#endif
#if defined(_DETAIL_MAP)
    float2 rb = LR2Sample(TEXTURE2D_ARGS(_DetailMap, sampler_DetailMap), detail).rb * 2.0 - 1.0;
    float speed = saturate(abs(rb.x) * _DetailAlbedoScale);
    float3 overlay = lerp(sqrt(p.baseColor), rb.x < 0.0 ? 0.0 : 1.0, speed * speed);
    p.baseColor = lerp(p.baseColor, saturate(overlay * overlay), detailMask);
    float smoothOverlay = lerp(p.smoothness, rb.y < 0.0 ? 0.0 : 1.0, saturate(abs(rb.y) * _DetailSmoothnessScale));
    p.smoothness = lerp(p.smoothness, saturate(smoothOverlay), detailMask);
    slope += LR2SampleSlope(TEXTURE2D_ARGS(_DetailMap, sampler_DetailMap), detail, _DetailNormalScale, true) * detailMask;
#endif
#if defined(_DOUBLESIDED_ON)
    slope *= v.frontFace ? 1.0 : _DoubleSidedConstants.x;
#endif
    p.normalWS = SurfaceGradientResolveNormal(v.normalWS, slope);

    p.specularColor = _SpecularColor.rgb;
#if defined(_SPECULARCOLORMAP)
    p.specularColor *= LR2Sample(TEXTURE2D_ARGS(_SpecularColorMap, sampler_BaseColorMap), base).rgb;
#endif
#if defined(_MATERIAL_FEATURE_SPECULAR_COLOR)
    if (_EnergyConservingSpecularColor > 0.0) p.baseColor *= 1.0 - Max3(p.specularColor.r, p.specularColor.g, p.specularColor.b);
#endif
#if defined(_MATERIAL_FEATURE_CLEAR_COAT)
    p.coatMask = _CoatMask * LR2Sample(TEXTURE2D_ARGS(_CoatMaskMap, sampler_BaseColorMap), base).r;
#endif
#if defined(_ENABLE_GEOMETRIC_SPECULAR_AA) && defined(SHADER_STAGE_FRAGMENT)
    p.smoothness = GeometricNormalFiltering(p.smoothness, v.normalWS, _SpecularAAScreenSpaceVariance, _SpecularAAThreshold);
#endif

    p.emissive = _EmissiveColor.rgb * lerp(1.0, p.baseColor, _AlbedoAffectEmissive);
#if defined(_EMISSIVE_COLOR_MAP)
    float2 uvE = (_UVMappingMaskEmissive.x * v.uv0 + _UVMappingMaskEmissive.y * v.uv1) * _EmissiveColorMap_ST.xy + _EmissiveColorMap_ST.zw;
    p.emissive *= SAMPLE_TEXTURE2D(_EmissiveColorMap, sampler_BaseColorMap, uvE).rgb;
#endif
    return p;
}

#endif
