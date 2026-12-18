#ifndef LR2_LIT_PASSES_INCLUDED
#define LR2_LIT_PASSES_INCLUDED

#include "Assets/LR2/Shaders/Urp/LR2LitInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
#if defined(LR2_PASS_FORWARD)
    #include "Assets/LR2/Shaders/Urp/LR2Lighting.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"
#else
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
#endif

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float4 tangentOS  : TANGENT;
    float2 uv0        : TEXCOORD0;
    float2 uv1        : TEXCOORD1;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float4 uv         : TEXCOORD1;
    float3 normalWS   : TEXCOORD2;
    float4 tangentWS  : TEXCOORD3;
    UNITY_VERTEX_INPUT_INSTANCE_ID
    UNITY_VERTEX_OUTPUT_STEREO
};

Varyings LR2Vert(Attributes input)
{
    Varyings output = (Varyings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_TRANSFER_INSTANCE_ID(input, output);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
    output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
    output.positionCS = TransformWorldToHClip(output.positionWS);
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
    output.tangentWS = float4(TransformObjectToWorldDir(input.tangentOS.xyz), input.tangentOS.w * GetOddNegativeScale());
    output.uv = float4(input.uv0, input.uv1);
    return output;
}

LR2Vertex LR2Unpack(Varyings input, bool frontFace)
{
    LR2Vertex v;
    v.positionWS = input.positionWS;
    v.normalWS = normalize(input.normalWS);
    v.tangentWS = float4(input.tangentWS.xyz, input.tangentWS.w);
    v.uv0 = input.uv.xy;
    v.uv1 = input.uv.zw;
    v.frontFace = frontFace;
#if defined(_DOUBLESIDED_ON)
    v.normalWS *= frontFace ? 1.0 : _DoubleSidedConstants.z;
#endif
    return v;
}

#if defined(LR2_PASS_DEPTH_NORMALS)

void LR2FragDepthNormals(Varyings input, bool frontFace : SV_IsFrontFace, out float4 outNormal : SV_Target0
#if defined(_WRITE_RENDERING_LAYERS)
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    LODFadeCrossFade(input.positionCS);
    LR2Painted p = LR2ReadMaterial(LR2Unpack(input, frontFace));
#if defined(_ALPHATEST_ON)
    clip(p.alpha - _AlphaCutoff);
#endif
    outNormal = float4(PackNormalWSToTexture(p.normalWS), 0.0);
#if defined(_WRITE_SMOOTHNESS)
    outNormal.a = p.smoothness;
#endif
#if defined(_WRITE_RENDERING_LAYERS)
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#elif defined(LR2_PASS_FORWARD)

void LR2FragForward(Varyings input, bool frontFace : SV_IsFrontFace, out float4 outColor : SV_Target0
#if defined(_WRITE_RENDERING_LAYERS)
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
    LODFadeCrossFade(input.positionCS);
#if defined(_SURFACE_TYPE_TRANSPARENT)
    const bool transparent = true;
#else
    const bool transparent = false;
#endif
    LR2Vertex v = LR2Unpack(input, frontFace);
    LR2Painted p = LR2ReadMaterial(v);
#if defined(_ALPHATEST_ON)
    clip(p.alpha - _AlphaCutoff);
#endif

    if (!transparent && LR2HasDecals())
    {
        half3 albedo = p.baseColor, n = p.normalWS;
        half metallic = p.metallic, occlusion = p.ambientOcclusion, smoothness = p.smoothness;
        ApplyDecalMetallic(input.positionCS, albedo, n, metallic, occlusion, smoothness);
        p.baseColor = albedo; p.normalWS = normalize(n); p.metallic = metallic; p.ambientOcclusion = occlusion; p.smoothness = smoothness;
    }

    InputData inputData;
    LR2FillInput(input.positionWS, input.positionCS, p.normalWS, v.normalWS, transparent, inputData);
    LR2FillAmbient(transparent, inputData);

    LR2Surface s = (LR2Surface)0;
    s.baseColor = p.baseColor;
    s.metallic = p.metallic;
    s.specularColor = p.specularColor;
#if defined(_MATERIAL_FEATURE_SPECULAR_COLOR)
    s.hasSpecularColor = true;
#endif
    s.smoothness = p.smoothness;
    s.ambientOcclusion = p.ambientOcclusion;
#if defined(_MASKMAP)
    s.specularOcclusion = GetSpecularOcclusionFromAmbientOcclusion(ClampNdotV(dot(p.normalWS, inputData.viewDirectionWS)), p.ambientOcclusion, PerceptualSmoothnessToRoughness(p.smoothness));
#else
    s.specularOcclusion = 1.0;
#endif
    s.coatMask = p.coatMask;
    s.alpha = p.alpha;

    float3 transmitted;
    LR2Light light = LR2Shade(inputData, s, transparent, _ReceivesShadows > 0.5, transmitted);

    float exposure = inputData.preExposureMultiplier;
    // a weight below 1 lets a lamp or a screen keep its brightness in the picture, however the eye is adapted
    light.diffuse = light.diffuse * exposure + p.emissive * lerp(1.0, exposure, _EmissiveExposureWeight);
    light.specular *= exposure;

    float3 color;
    float alpha = 1.0;
#if defined(_SURFACE_TYPE_TRANSPARENT)
    #if defined(_REFRACTION_THIN)
        // a pane: what is behind it stays as bright as the pane does not reflect or cover it
        float clear = 1.0 - p.alpha;
        color = light.diffuse * p.alpha + light.specular;
        alpha = 1.0 - clear * dot(transmitted * _TransmittanceColor.rgb, 1.0 / 3.0);
    #else
        float keep = _EnableBlendModePreserveSpecularLighting > 0.5 ? 1.0 : p.alpha;
        color = (_BlendMode < 1.5 ? light.diffuse * p.alpha : light.diffuse) + light.specular * keep;
        alpha = p.alpha;
    #endif
    if (_EnableFogOnTransparent > 0.5 && LR2HasFog()) color = MixVolumetricFog(color, alpha, _BlendMode > 0.5 && _BlendMode < 1.5 ? 2.0 : 1.0, true, input.positionCS);
#else
    color = light.diffuse + light.specular;
#endif
    outColor = float4(min(color, 65000.0), alpha);
#if defined(_WRITE_RENDERING_LAYERS)
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}

#endif
#endif
