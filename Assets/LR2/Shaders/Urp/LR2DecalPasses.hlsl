#ifndef LR2_DECAL_PASSES_INCLUDED
#define LR2_DECAL_PASSES_INCLUDED

// Decal boxes: finds the surface inside the box from the depth picture and asks LR2DecalSurface() what to put there. The shader that includes
// this file defines LR2DecalSurface before it (see LR2_Decal.shader and LR2_DecalHole.hlsl).

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ExposureFunctions.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Editor/ShaderGraph/Includes/ShaderVariablesDecal.hlsl"
#ifdef _DECAL_LAYERS
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareRenderingLayerTexture.hlsl"
#endif

float _LR2Frame;                // counts pictures, for noise that changes with time. Set by LR2RenderFeature.

struct LR2DecalPoint
{
    float2 pixel;
    float  deviceDepth, linearDepth;
    float3 positionWS;
    float3 V;                   // towards the viewer
    float2 uv;                  // inside the box, 0..1
    float2 uvScale, uvOffset;   // part of the texture this decal shows
    float3x3 toWorld;           // columns: u, v, out of the wall
    float  fade;                // distance and angle
};

struct Attributes { float3 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };

Varyings LR2DecalVert(Attributes input)
{
    Varyings output = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    output.positionCS = TransformObjectToHClip(input.positionOS);
    return output;
}

LR2DecalPoint LR2FindPoint(Varyings input)
{
    LR2DecalPoint p = (LR2DecalPoint)0;
    p.pixel = input.positionCS.xy;
#ifdef _DECAL_LAYERS
    uint surfaceLayers = LoadSceneRenderingLayer(p.pixel);
    uint decalLayers = asuint(UNITY_ACCESS_INSTANCED_PROP(Decal, _DecalLayerMaskFromDecal));
    clip((surfaceLayers & decalLayers) - 0.1);
#endif
    p.deviceDepth = LoadSceneDepth(p.pixel);
    p.positionWS = ComputeWorldSpacePosition(p.pixel * _ScreenSize.zw, p.deviceDepth, UNITY_MATRIX_I_VP);
    p.linearDepth = LinearEyeDepth(p.deviceDepth, _ZBufferParams);
    float3 inBox = TransformWorldToObject(p.positionWS) * float3(1.0, -1.0, 1.0);
    clip(0.5 - Max3(abs(inBox.x), abs(inBox.y), abs(inBox.z)));
    p.uv = inBox.xz + 0.5;
    p.V = GetWorldSpaceNormalizeViewDir(p.positionWS);

    float4x4 m = UNITY_ACCESS_INSTANCED_PROP(Decal, _NormalToWorld);
    p.toWorld = (float3x3)m;
    p.uvScale = float2(m[3][0], m[3][1]);
    p.uvOffset = float2(m[3][2], m[3][3]);
    p.fade = saturate(m[0][3]);
    float2 angleFade = float2(m[1][3], m[2][3]);
    if (angleFade.y < 0.0)
    {
        float facing = dot(normalize(LoadSceneNormals(p.pixel)), float3(m[0].z, m[1].z, m[2].z));
        p.fade *= saturate(angleFade.x + angleFade.y * (facing * (facing - 2.0)));
    }
    return p;
}

void LR2DecalSurface(LR2DecalPoint p, out DecalSurfaceData s);

void LR2DecalFrag(Varyings input, OUTPUT_DBUFFER(outDBuffer))
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    UNITY_SETUP_INSTANCE_ID(input);
    DecalSurfaceData s;
    LR2DecalSurface(LR2FindPoint(input), s);
    ENCODE_INTO_DBUFFER(s, outDBuffer);
}

float4 LR2DecalFragGlow(Varyings input) : SV_Target0
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    UNITY_SETUP_INSTANCE_ID(input);
    DecalSurfaceData s;
    LR2DecalSurface(LR2FindPoint(input), s);
    return float4(min(s.emissive, 65000.0), 1.0);
}

#endif
