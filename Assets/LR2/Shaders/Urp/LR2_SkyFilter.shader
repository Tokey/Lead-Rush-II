// Makes the picture of the sky that shiny and rough surfaces mirror: one face of the cube per draw, blurrier with every smaller size.
Shader "Hidden/LR2/SkyFilter"
{
    HLSLINCLUDE
    #pragma target 5.0
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/ImageBasedLighting.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/API/D3D11.hlsl"

    float4 _Face;               // x: face 0..5, y: pixels of one side, z: size of the source, w: size level that is made

    float4 Vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id); }

    float3 Direction(float4 positionCS)
    {
        float2 p = positionCS.xy / _Face.y * 2.0 - 1.0;
        int f = int(_Face.x + 0.5);
        float3 d = f == 0 ? float3(1.0, -p.y, -p.x) : f == 1 ? float3(-1.0, -p.y, p.x) : f == 2 ? float3(p.x, 1.0, p.y)
                 : f == 3 ? float3(p.x, -1.0, -p.y) : f == 4 ? float3(p.x, -p.y, 1.0) : float3(-p.x, -p.y, -1.0);
        return normalize(d);
    }
    ENDHLSL

    SubShader
    {
        ZWrite Off ZTest Always Cull Off

        Pass    // 0: the sky itself
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Assets/LR2/Shaders/Urp/LR2Sky.hlsl"
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target { return float4(min(LR2WholeSky(Direction(positionCS), 0.5, 20.0), 60000.0), 1.0); }
            ENDHLSL
        }

        Pass    // 1: one blurred level
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            TEXTURECUBE(_Sharp); SAMPLER(sampler_Sharp); TEXTURE2D(_NoTable);
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float3 N = Direction(positionCS);
                float rough = PerceptualRoughnessToRoughness(MipmapLevelToPerceptualRoughness(_Face.w));
                float invOmegaP = 6.0 * _Face.z * _Face.z / (4.0 * PI);
                return IntegrateLD(TEXTURECUBE_ARGS(_Sharp, sampler_Sharp), _NoTable, N, N, max(rough, 1e-3), 0, invOmegaP, 144, true, false);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
