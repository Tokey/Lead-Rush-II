#ifndef LR2_GRAPH_FORWARD_INCLUDED
#define LR2_GRAPH_FORWARD_INCLUDED

// The lit pass of the ported shader graphs of the building and ruins packs (LR2GraphPort): the graph paints the surface, LR2Lighting.hlsl
// lights it, exactly as it does for LR2/Lit.
//   LR2_SPECULAR_FROM_AO   the graph wanted its occlusion to dim reflections as well
//   LR2_TRANSLUCENT        thin leaves: light on the back shines through

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#include "Assets/LR2/Shaders/Urp/LR2Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#include "Assets/LR2/Shaders/Urp/LR2GraphNormal.hlsl"

PackedVaryings vert(Attributes input)
{
    Varyings output = BuildVaryings(input);
    return PackVaryings(output);
}

void frag(PackedVaryings packedInput
#if !defined(VARYINGS_NEED_CULLFACE)
    , bool isFrontFace : SV_IsFrontFace
#endif
    , out float4 outColor : SV_Target0
#if defined(_WRITE_RENDERING_LAYERS)
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    Varyings v = UnpackVaryings(packedInput);
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
#if defined(VARYINGS_NEED_CULLFACE) && defined(SHADER_STAGE_FRAGMENT)
    bool isFrontFace = IS_FRONT_VFACE(v.cullFace, true, false);
#elif defined(VARYINGS_NEED_CULLFACE)
    bool isFrontFace = true;    // the other stages read this file too, without a side to look at
#endif
    LODFadeCrossFade(v.positionCS);
    SurfaceDescription d = BuildSurfaceDescription(v);

    float alpha = 1.0;
#if defined(_ALPHATEST_ON)
    alpha = d.Alpha;
    clip(alpha - d.AlphaClipThreshold);
#endif
#if defined(_SURFACE_TYPE_TRANSPARENT)
    alpha = saturate(d.Alpha);
    const bool transparent = true;
#else
    alpha = 1.0;
    const bool transparent = false;
#endif

    LR2Surface s = (LR2Surface)0;
    s.baseColor = saturate(d.BaseColor);
    s.metallic = saturate(d.Metallic);
    s.smoothness = saturate(d.Smoothness);
    s.ambientOcclusion = saturate(d.Occlusion);
    s.specularOcclusion = 1.0;
    s.alpha = alpha;
    float3 meshNormal;
    float3 normalWS = LR2GraphNormal(v, d, isFrontFace, meshNormal);

    if (!transparent && LR2HasDecals())
    {
        half3 albedo = s.baseColor, n = normalWS;
        half metallic = s.metallic, occlusion = s.ambientOcclusion, smoothness = s.smoothness;
        ApplyDecalMetallic(v.positionCS, albedo, n, metallic, occlusion, smoothness);
        s.baseColor = albedo; normalWS = normalize(n); s.metallic = metallic; s.ambientOcclusion = occlusion; s.smoothness = smoothness;
    }

    InputData inputData;
    LR2FillInput(v.positionWS, v.positionCS, normalWS, meshNormal, transparent, inputData);
    LR2FillAmbient(transparent, inputData);
#if defined(LR2_SPECULAR_FROM_AO)
    s.specularOcclusion = GetSpecularOcclusionFromAmbientOcclusion(ClampNdotV(dot(normalWS, inputData.viewDirectionWS)), s.ambientOcclusion, PerceptualSmoothnessToRoughness(s.smoothness));
#endif

    float3 transmitted;
    LR2Light light = LR2Shade(inputData, s, transparent, _ReceivesShadows > 0.5, transmitted);
    float exposure = inputData.preExposureMultiplier;
    light.diffuse = (light.diffuse + d.Emission) * exposure;
    light.specular *= exposure;

    float3 color;
#if defined(_SURFACE_TYPE_TRANSPARENT)
    float keep = _EnableBlendModePreserveSpecularLighting > 0.5 ? 1.0 : alpha;
    color = (_BlendMode < 1.5 ? light.diffuse * alpha : light.diffuse) + light.specular * keep;
    if (_EnableFogOnTransparent > 0.5 && LR2HasFog()) color = MixVolumetricFog(color, alpha, _BlendMode > 0.5 && _BlendMode < 1.5 ? 2.0 : 1.0, true, v.positionCS);
#else
    color = light.diffuse + light.specular;
#endif
    outColor = float4(min(color, 65000.0), alpha);
#if defined(_WRITE_RENDERING_LAYERS)
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
