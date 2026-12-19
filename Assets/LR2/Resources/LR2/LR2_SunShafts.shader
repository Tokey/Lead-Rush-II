// B334 (user 12-19: "Godrays must exist without RT."): screen-space sun shafts, the classic effect of the old Unity image effects
// (SunShafts), as an HDRP custom pass before the post effects, so the shafts go through bloom, exposure and tone mapping like any
// light. Pass 0 keeps the sky around the sun (anything with depth in front of it blocks it), at a quarter of the picture; pass 1
// smears that toward the sun twice; pass 2 adds it to the picture. Works with and without ray tracing. Driven by LR2SunShafts.
Shader "Hidden/LR2/SunShafts"
{
    Properties { }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        HLSLINCLUDE
        #pragma target 4.5
        #pragma only_renderers d3d11
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
        #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

        TEXTURE2D_X(_LR2ShaftSource);       // the camera picture (HDR, exposed)
        TEXTURE2D(_LR2ShaftIn);             // the small buffer read by the blur and the composite
        SAMPLER(sampler_LinearClamp);
        float4 _LR2ShaftView;               // camera viewport: width, height, 1 / width, 1 / height
        float4 _LR2ShaftTarget;             // small buffer: width, height, 1 / width, 1 / height
        float4 _LR2ShaftSun;                // sun in 0..1 of the picture (y up), aspect, flip y (1 or 0)
        float4 _LR2ShaftParams;             // radius of the sky window, brightness clamp, blur length, decay
        float4 _LR2ShaftTint;               // rgb tint x intensity

        float4 Vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id, UNITY_RAW_FAR_CLIP_VALUE); }

        // 0..1 with +y up, from a pixel position of a target of the given size
        float2 UvUp(float2 positionCS, float4 size)
        {
            float2 uv = positionCS * size.zw;
            if (_LR2ShaftSun.w > 0.5) uv.y = 1.0 - uv.y;
            return uv;
        }
        // back to a pixel position of the camera picture
        uint2 ViewPixel(float2 uvUp)
        {
            float2 uv = uvUp;
            if (_LR2ShaftSun.w > 0.5) uv.y = 1.0 - uv.y;
            return (uint2)clamp(uv * _LR2ShaftView.xy, 0, _LR2ShaftView.xy - 1);
        }
        float2 SampleUv(float2 uvUp)
        {
            float2 uv = uvUp;
            if (_LR2ShaftSun.w > 0.5) uv.y = 1.0 - uv.y;
            return uv;
        }
        ENDHLSL

        Pass
        {
            Name "Mask"
            ZTest Always ZWrite Off Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float2 uv = UvUp(positionCS.xy, _LR2ShaftTarget);
                // the darkest of four depth samples: thin railings and wires still block the light
                float3 acc = 0;
                float sky = 1;
                [unroll] for (int k = 0; k < 4; k++)
                {
                    float2 o = float2((k & 1) ? 0.25 : -0.25, (k & 2) ? 0.25 : -0.25) * _LR2ShaftTarget.zw;
                    uint2 px = ViewPixel(uv + o);
                    float depth = LoadCameraDepth(px);
                    float s = depth <= 1e-7 ? 1.0 : 0.0;
                    sky = min(sky, s);
                    acc += LOAD_TEXTURE2D_X(_LR2ShaftSource, px).rgb;
                }
                float3 c = min(acc * 0.25, _LR2ShaftParams.y);
                float2 d = (uv - _LR2ShaftSun.xy) * float2(_LR2ShaftSun.z, 1.0);
                float window = saturate(1.0 - length(d) / _LR2ShaftParams.x);
                return float4(c * sky * window * window, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Blur"
            ZTest Always ZWrite Off Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float2 uv = UvUp(positionCS.xy, _LR2ShaftTarget);
                float2 step = (_LR2ShaftSun.xy - uv) * (_LR2ShaftParams.z / 16.0);
                float3 acc = 0;
                float w = 1.0, sum = 0.0;
                [unroll] for (int i = 0; i < 16; i++)
                {
                    acc += SAMPLE_TEXTURE2D_LOD(_LR2ShaftIn, sampler_LinearClamp, SampleUv(uv + step * i), 0).rgb * w;
                    sum += w;
                    w *= _LR2ShaftParams.w;
                }
                return float4(acc / sum, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            ZTest Always ZWrite Off Cull Off
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float2 uv = UvUp(positionCS.xy, _LR2ShaftView);
                float3 s = SAMPLE_TEXTURE2D_LOD(_LR2ShaftIn, sampler_LinearClamp, SampleUv(uv), 0).rgb;
                return float4(s * _LR2ShaftTint.rgb, 0.0);
            }
            ENDHLSL
        }
    }
}
