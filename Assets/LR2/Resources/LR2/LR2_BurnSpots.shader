// 12-23: cloth that smoulders: small glowing spots with a black rim on sleeves, gloves and trousers (LR2BurnFx). A box round a bone; for each
// pixel the depth of the picture says where the cloth is, and the spots lie in the space of the bone, so they move with it.
Shader "LR2/BurnSpots"
{
    Properties { }
    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent-30" "IgnoreProjector"="True" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            #include "Assets/LR2/Shaders/LR2_SiteFire.hlsl"
            #include "Assets/LR2/Shaders/LR2_DustFront.hlsl"

            float4x4 _LR2SpotIn;    // world (absolute) to the box: xyz in metres, y along the bone
            float4x4 _LR2SpotOut;   // the box (-0.5..0.5) to the world
            float4 _LR2Spot;        // strength, seed, radius, length

            // front: how much of it is seen past dust in front of it, one number for the whole box (its corners are not the cloth)
            float4 Vert(float3 at : POSITION, out nointerpolation float front : TEXCOORD0) : SV_POSITION
            {
                front = LR2DustFront(GetAbsolutePositionWS(GetCurrentViewPosition()), mul(_LR2SpotOut, float4(0.0, 0.0, 0.0, 1.0)).xyz);
                return TransformWorldToHClip(GetCameraRelativePositionWS(mul(_LR2SpotOut, float4(at, 1.0)).xyz));
            }

            float4 Frag(float4 positionCS : SV_POSITION, nointerpolation float front : TEXCOORD0) : SV_Target
            {
                float depth = LoadCameraDepth(uint2(positionCS.xy));
                float3 rws = ComputeWorldSpacePosition(positionCS.xy * _ScreenSize.zw, depth, UNITY_MATRIX_I_VP);
                float3 p = mul(_LR2SpotIn, float4(GetAbsolutePositionWS(rws), 1.0)).xyz;
                float r = length(p.xz);
                float inside = (1.0 - smoothstep(0.75, 1.0, r / _LR2Spot.z)) * (1.0 - smoothstep(0.40, 0.5, abs(p.y) / _LR2Spot.w));
                clip(inside - 0.01);
                float t = _LR2FireTime.x;
                float3 q = p * 26.0 + _LR2Spot.y * 37.0;
                float3 c = floor(q), f = q - c;
                float best = 9.0, who = 0.0;
                [loop] for (int k = 0; k < 8; k++)
                {
                    float3 o = c + float3(k & 1, (k >> 1) & 1, k >> 2) - step(f, 0.5);
                    float3 h = float3(SfHash3(o), SfHash3(o + 17.0), SfHash3(o + 31.0));
                    if (h.x > 0.34) continue;
                    float size = 0.10 + 0.30 * h.y, d = length(q - o - 0.25 - 0.5 * h.yzx) + 0.18 * (SfNoise3(q * 3.1) - 0.5);
                    if (d / size < best) { best = d / size; who = h.z; }
                }
                float strong = _LR2Spot.x;
                // each spot has its own time: some are out while others still glow
                float own = saturate(strong * 1.6 - who * 0.6), flick = 0.65 + 0.35 * SfNoise1(t * 3.0 + who * 60.0);
                float ring = saturate(1.0 - abs(best - 0.75) * 2.6), core = saturate(1.0 - best * 1.1), burnt = 1.0 - smoothstep(0.8, 1.35, best);
                float glow = (ring * 0.9 + core * 0.35 * strong) * own * flick * inside * (1.0 - 0.45 * _LR2FireWet.y * SfOpen(0.0));
                return float4(SfGlow(0.25 + 0.5 * own * ring) * (glow * 0.9 * FireGain()), burnt * inside * 0.75 * saturate(strong * 3.0)) * front;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
