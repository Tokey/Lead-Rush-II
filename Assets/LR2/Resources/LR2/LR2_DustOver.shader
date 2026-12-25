// The last step of the dust of destruction (12-23): the small picture of LR2_Dust.shader laid over the scene. Not in the custom pass that makes
// it: HDRP draws its volumetric clouds over the sky right after that pass, so a storm covered all dust that had the sky behind it, and buildings
// stood in it like cut out. As the first of the things before refraction it comes after the clouds and is in the picture that glass and heat shimmer show.
Shader "Hidden/LR2/DustOver"
{
    Properties { }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-350" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            ZTest Always ZWrite Off Cull Off
            Blend One OneMinusSrcAlpha, Zero One

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 vulkan metal
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            TEXTURE2D(_LR2DustHalfDepth);
            TEXTURE2D(_LR2DustHalf);
            float4 _LR2DustHalfSize;           // width, height of the small picture
            float4 _LR2DustOver;               // eye and zoom of the camera the small picture belongs to; zoom 0: there is none

            // the triangle over the whole picture, for that camera alone (a scope, a map picture or a probe has no small picture of its own)
            float4 Vert(float3 positionOS : POSITION) : SV_POSITION
            {
                float3 off = GetAbsolutePositionWS(GetCurrentViewPosition()) - _LR2DustOver.xyz;
                bool mine = _LR2DustOver.w > 0.0 && dot(off, off) < 1e-4 && abs(abs(UNITY_MATRIX_P._m11) - _LR2DustOver.w) < 1e-3;
                return mine ? float4(positionOS.xy, UNITY_RAW_FAR_CLIP_VALUE, 1.0) : float4(0.0, 0.0, 0.0, 0.0);
            }

            // of the four small pixels round a large one those count that lie as far away as it does
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float deep = LinearEyeDepth(LoadCameraDepth(uint2(positionCS.xy)), _ZBufferParams);
                float2 at = positionCS.xy * 0.5 - 0.5, base = floor(at), f = at - base;
                int2 last = int2(_LR2DustHalfSize.xy) - 1;
                float4 sum = 0.0;
                float weight = 0.0;
                // the march takes its steps in a pattern of 4 by 4 small pixels. It was left to the temporal smoothing to even it out, but moving
                // dust is new in every frame: thin dust before a wall showed as a grid of dots (12-24). So it is evened out here, over sixteen
                const int from = -1, count = 16, across = 4;
                [loop] for (int k = 0; k < count; k++)
                {
                    int2 o = int2((uint)k % (uint)across, (uint)k / (uint)across) + from;
                    int2 c = clamp(int2(base) + o, int2(0, 0), last);
                    float2 near = saturate(1.0 - abs(float2(o) - f) / 2.0);
                    float away = abs(LOAD_TEXTURE2D(_LR2DustHalfDepth, c).r - deep) / deep;
                    float w = (near.x * near.y + 0.002) / (0.02 + away);
                    sum += LOAD_TEXTURE2D(_LR2DustHalf, c) * w;
                    weight += w;
                }
                sum /= weight;
                if (sum.a < 0.002) discard;
                return sum;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
