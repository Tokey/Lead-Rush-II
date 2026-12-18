#ifndef LR2_GRAPH_NORMALS_INCLUDED
#define LR2_GRAPH_NORMALS_INCLUDED

// Depth and normals of the ported shader graphs. URP's own version of this pass does not turn the normal on the back of leaves and cloth.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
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
    , out float4 outNormal : SV_Target0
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
#if defined(_ALPHATEST_ON)
    clip(d.Alpha - d.AlphaClipThreshold);
#endif
    float3 meshNormal;
    outNormal = float4(PackNormalWSToTexture(LR2GraphNormal(v, d, isFrontFace, meshNormal)), 0.0);
#if defined(_WRITE_SMOOTHNESS) && !defined(_SCREENSPACEREFLECTIONS_OFF)
    outNormal.a = saturate(d.Smoothness);
#endif
#if defined(_WRITE_RENDERING_LAYERS)
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
