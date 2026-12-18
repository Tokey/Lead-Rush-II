// Table of how much light a rough surface sends back, by viewing angle and roughness (the same table HDRP uses): x with the rim weight of
// the Fresnel term, y without, z for the matt part (Disney diffuse). Drawn once into a 64 x 64 texture by LR2RenderFeature.
Shader "Hidden/LR2/FGD"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "FGD"
            ZTest Always Cull Off ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #define PREFER_HALF 0
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/ImageBasedLighting.hlsl"

            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(uint vertexID : SV_VertexID)
            {
                Varyings o;
                o.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
                o.uv = GetFullScreenTriangleTexCoord(vertexID);
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float2 c = RemapHalfTexelCoordTo01(i.uv, 64);
                float4 fgd = IntegrateGGXAndDisneyDiffuseFGD(c.x * c.x, PerceptualRoughnessToRoughness(c.y));
                return float4(fgd.xy, fgd.z + 0.5, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
