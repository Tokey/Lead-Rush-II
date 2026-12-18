#ifndef LR2_DECAL_INCLUDED
#define LR2_DECAL_INCLUDED

#include "Assets/LR2/Shaders/Urp/LR2DecalPasses.hlsl"

TEXTURE2D(_BaseColorMap);       SAMPLER(sampler_BaseColorMap);
TEXTURE2D(_NormalMap);          SAMPLER(sampler_NormalMap);
TEXTURE2D(_MaskMap);            SAMPLER(sampler_MaskMap);
TEXTURE2D(_EmissiveColorMap);   SAMPLER(sampler_EmissiveColorMap);

CBUFFER_START(UnityPerMaterial)
float4 _BaseColor;
float4 _EmissiveColor;
float _NormalBlendSrc;
float _MaskBlendSrc;
float _EmissiveExposureWeight;
float _MetallicRemapMin;
float _MetallicRemapMax;
float _SmoothnessRemapMin;
float _SmoothnessRemapMax;
float _AORemapMin;
float _AORemapMax;
float _DecalMaskMapBlueScale;
float _Smoothness;
float _Metallic;
float _AO;
float _AffectAO;
float _AffectMetal;
float _AffectSmoothness;
CBUFFER_END

void LR2DecalSurface(LR2DecalPoint p, out DecalSurfaceData s)
{
    s = (DecalSurfaceData)0;
    float2 uv = p.uv * p.uvScale + p.uvOffset;
#if defined(LR2_DECAL_GLOW)
    s.emissive = _EmissiveColor.rgb * p.fade;
    #if defined(_EMISSIVEMAP)
    s.emissive *= SAMPLE_TEXTURE2D(_EmissiveColorMap, sampler_EmissiveColorMap, uv).rgb;
    #endif
    s.emissive *= lerp(1.0, GetPreExposureMultiplier(), _EmissiveExposureWeight);
#else
    float4 base = _BaseColor;
    #if defined(_COLORMAP)
    base *= SAMPLE_TEXTURE2D(_BaseColorMap, sampler_BaseColorMap, uv);
    #endif
    base.a *= p.fade;
    float colorBlend = base.a, maskBlend = _DecalMaskMapBlueScale * p.fade;
    s.baseColor = base;
    #if !defined(_MATERIAL_AFFECTS_ALBEDO)
    s.baseColor.a = 0.0;
    #endif

    s.occlusion = 1.0;
    #if defined(_MATERIAL_AFFECTS_MASKMAP)
        float metallic = _Metallic, occlusion = _AO, smoothness = _Smoothness;
        #if defined(_MASKMAP)
        float4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
        maskBlend *= mask.z;
        metallic = lerp(_MetallicRemapMin, _MetallicRemapMax, mask.x);
        occlusion = lerp(_AORemapMin, _AORemapMax, mask.y);
        smoothness = lerp(_SmoothnessRemapMin, _SmoothnessRemapMax, mask.w);
        #endif
        // the three share one weight: what the decal does not touch becomes plain where it covers the wall
        s.metallic = _AffectMetal > 0.5 ? metallic : 0.0;
        s.occlusion = _AffectAO > 0.5 ? occlusion : 1.0;
        s.smoothness = _AffectSmoothness > 0.5 ? smoothness : 0.2;
        s.MAOSAlpha = _MaskBlendSrc > 0.5 ? maskBlend : colorBlend;
    #endif

    #if defined(_MATERIAL_AFFECTS_NORMAL)
        float3 n = float3(0.0, 0.0, 1.0);
        #if defined(_NORMALMAP)
        n = UnpackNormalMapRGorAG(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv), 1.0);
        #endif
        s.normalWS = float4(normalize(mul(p.toWorld, n)), _NormalBlendSrc > 0.5 ? maskBlend : colorBlend);
    #endif
#endif
}

#endif
