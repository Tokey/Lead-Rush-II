#ifndef LR2_LIT_META_INCLUDED
#define LR2_LIT_META_INCLUDED

#include "Assets/LR2/Shaders/Urp/LR2LitInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MetaInput.hlsl"

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float4 tangentOS  : TANGENT;
    float2 uv0        : TEXCOORD0;
    float2 uv1        : TEXCOORD1;
    float2 uv2        : TEXCOORD2;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float4 uv         : TEXCOORD1;
    float3 normalWS   : TEXCOORD2;
    float4 tangentWS  : TEXCOORD3;
};

Varyings LR2VertMeta(Attributes input)
{
    Varyings o = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    o.positionCS = UnityMetaVertexPosition(input.positionOS.xyz, input.uv1, input.uv2);
    o.positionWS = TransformObjectToWorld(input.positionOS.xyz);
    o.normalWS = TransformObjectToWorldNormal(input.normalOS);
    o.tangentWS = float4(TransformObjectToWorldDir(input.tangentOS.xyz), input.tangentOS.w * GetOddNegativeScale());
    o.uv = float4(input.uv0, input.uv1);
    return o;
}

float4 LR2FragMeta(Varyings input) : SV_Target
{
    LR2Vertex v;
    v.positionWS = input.positionWS;
    v.normalWS = normalize(input.normalWS + float3(0, 1e-5, 0));
    v.tangentWS = input.tangentWS;
    v.uv0 = input.uv.xy;
    v.uv1 = input.uv.zw;
    v.frontFace = true;
    LR2Painted p = LR2ReadMaterial(v);
    MetaInput meta = (MetaInput)0;
    // a rough metal gives back about half of its colour as if it were matt
    meta.Albedo = p.baseColor * (1.0 - 0.5 * p.metallic * p.smoothness);
    meta.Emission = p.emissive;
    return UnityMetaFragment(meta);
}

#endif
