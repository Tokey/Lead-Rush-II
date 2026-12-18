#ifndef LR2_TERRAIN_PASSES_INCLUDED
#define LR2_TERRAIN_PASSES_INCLUDED

// The ground of Saltworks is a Unity terrain. URP's own terrain code mixes the layers; LR2Lighting.hlsl lights the result, so the ground gets
// the same sun, the same bounced light and the same decals as the walls that stand on it.

#include "Packages/com.unity.render-pipelines.universal/Shaders/Terrain/TerrainLitInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
// URP's terrain code also brings the outputs of a deferred pass, which nothing here uses. With light layers it numbers them by macros inside
// macros, and not every compiler can read that. So these two files are read without the light layers.
#undef _LIGHT_LAYERS
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GBufferCommon.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GBufferFragOutput.hlsl"
#define _LIGHT_LAYERS 1
#include "Packages/com.unity.render-pipelines.universal/Shaders/Terrain/TerrainLitPasses.hlsl"
#include "Assets/LR2/Shaders/Urp/LR2Lighting.hlsl"

void LR2TerrainFragment(Varyings input, out float4 outColor : SV_Target0
#if defined(_WRITE_RENDERING_LAYERS)
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#if defined(_ALPHATEST_ON)
    ClipHoles(input.uvMainAndLM.xy);
#endif
    half4 hasMask = half4(_LayerHasMask0, _LayerHasMask1, _LayerHasMask2, _LayerHasMask3);
    half4 masks[4];
    ComputeMasks(masks, hasMask, input.uvSplat01, input.uvSplat23);
    float2 splatUV = (input.uvMainAndLM.xy * (_Control_TexelSize.zw - 1.0) + 0.5) * _Control_TexelSize.xy;
    half4 share = SAMPLE_TEXTURE2D(_Control, sampler_Control, splatUV);
#if defined(_TERRAIN_BLEND_HEIGHT)
    if (_NumLayersCount <= 4) HeightBasedSplatModify(share, masks);
#endif
    half weight;
    half4 color, layerSmoothness;
    half3 normalTS = half3(0.0, 0.0, 1.0);
    SplatmapMix(input.uvMainAndLM, input.uvSplat01, input.uvSplat23, share, weight, color, layerSmoothness, normalTS);

    half4 layerMetal = half4(_Metallic0, _Metallic1, _Metallic2, _Metallic3);
    half4 layerOcclusion = half4(_MaskMapRemapScale0.g, _MaskMapRemapScale1.g, _MaskMapRemapScale2.g, _MaskMapRemapScale3.g)
                         + half4(_MaskMapRemapOffset0.g, _MaskMapRemapOffset1.g, _MaskMapRemapOffset2.g, _MaskMapRemapOffset3.g);
    half smoothness = dot(share, lerp(layerSmoothness, half4(masks[0].a, masks[1].a, masks[2].a, masks[3].a), hasMask));
    half metallic = dot(share, lerp(layerMetal, half4(masks[0].r, masks[1].r, masks[2].r, masks[3].r), hasMask));
    half occlusion = dot(share, lerp(layerOcclusion, half4(masks[0].g, masks[1].g, masks[2].g, masks[3].g), hasMask));

    InputData place;
    InitializeInputData(input, normalTS, place);
    half3 albedo = color.rgb, normalWS = place.normalWS;
    if (LR2HasDecals())
    {
        ApplyDecalMetallic(input.clipPos, albedo, normalWS, metallic, occlusion, smoothness);
        normalWS = normalize(normalWS);
    }

    InputData inputData;
    LR2FillInput(input.positionWS, input.clipPos, normalWS, place.geometricNormalWS, false, inputData);
    LR2FillAmbient(false, inputData);

    LR2Surface s = (LR2Surface)0;
    s.baseColor = saturate(albedo);
    s.metallic = saturate(metallic);
    s.smoothness = saturate(smoothness);
    s.ambientOcclusion = saturate(occlusion);
    s.specularOcclusion = GetSpecularOcclusionFromAmbientOcclusion(ClampNdotV(dot(normalWS, inputData.viewDirectionWS)), s.ambientOcclusion, PerceptualSmoothnessToRoughness(s.smoothness));
    s.alpha = 1.0;

    float3 transmitted;
    LR2Light light = LR2Shade(inputData, s, false, true, transmitted);
    outColor = float4(min((light.diffuse + light.specular) * inputData.preExposureMultiplier, 65000.0), 1.0);
#if defined(_WRITE_RENDERING_LAYERS)
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
