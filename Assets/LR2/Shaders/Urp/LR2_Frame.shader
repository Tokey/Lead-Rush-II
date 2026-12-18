// Small full-screen steps of LR2RenderFeature.
Shader "Hidden/LR2/Frame"
{
    HLSLINCLUDE
    #pragma target 5.0
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
    Varyings Vert(uint id : SV_VertexID)
    {
        Varyings o;
        o.positionCS = GetFullScreenTriangleVertexPosition(id);
        o.uv = GetFullScreenTriangleTexCoord(id);
        return o;
    }
    ENDHLSL

    SubShader
    {
        PackageRequirements { "com.unity.render-pipelines.universal" : "17.0.0" }
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off

        Pass    // 0: the exposure of this picture, read from what the last one left
        {
            Name "SetExposure"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            StructuredBuffer<float4> _State;
            float2 Frag(Varyings i) : SV_Target { return _State[0].yz; }
            ENDHLSL
        }

        Pass    // 1: after a cut the new exposure is used for this very picture
        {
            Name "ApplyExposure"
            Blend DstColor Zero, Zero One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            StructuredBuffer<float4> _State;
            float4 Frag(Varyings i) : SV_Target { return _State[0].wwww; }
            ENDHLSL
        }
    }
}
