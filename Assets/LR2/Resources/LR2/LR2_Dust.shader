// The dust and smoke of destruction (12-23), as LR2DustSim draws it: one walk per cloud through the simulated grid (LR2_Dust.hlsl), at half
// size, then back to full size along the edges of things (LR2_DustOver.shader). All positions of the dust are in the world, not relative to the camera.
// Radiance is in the units of LR2_ParticleLit.shader (albedo * irradiance / pi * exposure).
Shader "Hidden/LR2/Dust"
{
    Properties { }

    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 vulkan metal
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
    #include "Assets/LR2/Shaders/LR2_Dust.hlsl"

    TEXTURE2D(_LR2DustHalfDepth);
    TEXTURE2D(_LR2DustHalf);
    TEXTURE2D(_LR2DustHalfWay);        // r = distance times cover, g = cover
    float4 _LR2DustHalfSize;           // width, height of the small picture

    float4 Full(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id, UNITY_RAW_FAR_CLIP_VALUE); }

    float3 Eye() { return GetAbsolutePositionWS(GetCurrentViewPosition()); }

    // the direction through a pixel of the full picture, length 1
    float3 Direction(float2 pixel) { return normalize(ComputeWorldSpacePosition(pixel * _ScreenSize.zw, 0.01, UNITY_MATRIX_I_VP) - GetCurrentViewPosition()); }

    float4 Bright(float4 c) { return float4(min(c.rgb * (INV_PI * GetCurrentExposureMultiplier()), 60000.0), c.a); }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-249" "IgnoreProjector" = "True" }

        // 0: for the camera of a scope, which runs no custom passes: the box of the cloud, full size
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off ZTest Always Cull Front

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            struct Varyings { float4 positionCS : SV_POSITION; float3 positionRWS : TEXCOORD0; };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings o;
                o.positionRWS = GetCameraRelativePositionWS(lerp(_LR2DustFrom.xyz, _LR2DustTo.xyz, positionOS + 0.5));
                o.positionCS = TransformWorldToHClip(o.positionRWS);
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float3 rd = normalize(i.positionRWS - GetCurrentViewPosition());
                float deep = LinearEyeDepth(LoadCameraDepth(uint2(i.positionCS.xy)), _ZBufferParams);
                float frame = _TaaFrameInfo.z > 0.5 ? _TaaFrameInfo.z : (float)(_FrameCount & 1023), mid;
                float4 c = LR2DustMarch(Eye(), rd, deep / max(dot(rd, GetViewForwardDir()), 1e-3), InterleavedGradientNoise(i.positionCS.xy, frame), mid);
                if (c.a <= 0.0) discard;
                return Bright(c);
            }
            ENDHLSL
        }

        // 1: how far away things are, half size: in turn the nearest and the farthest of four, so both sides of an edge are there
        Pass
        {
            Name "Depth"
            Tags { "LightMode" = "LR2DustDepth" }
            ZTest Always ZWrite Off Cull Off Blend Off

            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag

            float Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                uint2 c = uint2(positionCS.xy), p = c * 2, last = uint2(_ScreenSize.xy) - 1;
                float d0 = LoadCameraDepth(min(p, last)), d1 = LoadCameraDepth(min(p + uint2(1, 0), last));
                float d2 = LoadCameraDepth(min(p + uint2(0, 1), last)), d3 = LoadCameraDepth(min(p + uint2(1, 1), last));
                float raw = ((c.x ^ c.y) & 1) ? max(max(d0, d1), max(d2, d3)) : min(min(d0, d1), min(d2, d3));
                return LinearEyeDepth(raw, _ZBufferParams);
            }
            ENDHLSL
        }

        // 2: one cloud, half size, over what is behind it
        Pass
        {
            Name "March"
            Tags { "LightMode" = "LR2DustMarch" }
            ZTest Always ZWrite Off Cull Off
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag

            struct Two { float4 colour : SV_Target0; float4 way : SV_Target1; };

            Two Frag(float4 positionCS : SV_POSITION)
            {
                float deep = LOAD_TEXTURE2D(_LR2DustHalfDepth, uint2(positionCS.xy)).r, mid;
                float3 rd = Direction(positionCS.xy * 2.0);
                Two o;
                o.colour = LR2DustMarch(Eye(), rd, deep / max(dot(rd, GetViewForwardDir()), 1e-3), InterleavedGradientNoise(positionCS.xy, _TaaFrameInfo.z), mid);
                if (o.colour.a <= 0.0) discard;
                o.colour = Bright(o.colour);
                o.way = float4(min(mid, 300.0) * o.colour.a, o.colour.a, 0.0, o.colour.a);
                return o;
            }
            ENDHLSL
        }

        // 3: the shadow of a cloud on the ground and on walls
        Pass
        {
            Name "Shade"
            Tags { "LightMode" = "LR2DustShade" }
            ZTest Always ZWrite Off Cull Off
            Blend DstColor Zero, Zero One

            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag

            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float raw = LoadCameraDepth(uint2(positionCS.xy));
                float3 p = GetAbsolutePositionWS(ComputeWorldSpacePosition(positionCS.xy * _ScreenSize.zw, raw, UNITY_MATRIX_I_VP));
                if (any(p < _LR2DustFrom.xyz) || any(p > _LR2DustTo.xyz)) discard;
                float3 size = 1.0 / (_LR2DustN.xyz * _LR2DustBox.w);
                float4 light = _LR2DustSun.SampleLevel(sampler_LR2_LinearClamp, (p - _LR2DustBox.xyz) * size, 0);
                float through = light.z * light.z;
                through *= through;                                             // exp(-depth)
                // some of what is thrown out of the ray comes down all the same
                through = through * 0.7 + 0.3 * light.z;
                // only the share of the light that is sun, and only where the sun reaches
                float open = saturate(light.x / max(light.z, 1e-3));
                float sun = dot(_LR2DustSunColor.rgb, float3(0.3, 0.5, 0.2)) * saturate(_LR2DustSunWay.y * 1.6), sky = dot(_LR2DustAmbient.rgb, float3(0.3, 0.5, 0.2));
                // it fades in at the rim of the box
                float3 rim = min(p - _LR2DustFrom.xyz, _LR2DustTo.xyz - p);
                float in_ = saturate(min(rim.x, rim.z) / 1.5);
                return lerp(1.0, through, open * in_ * 0.85 * sun / max(sun + sky, 1e-3));
            }
            ENDHLSL
        }

        // 4: where dust hides what is behind it, the picture moves as the dust does and not as the wall behind it: for TAA and DLSS
        Pass
        {
            Name "Motion"
            Tags { "LightMode" = "LR2DustMotion" }
            ZTest Always ZWrite Off Cull Off Blend Off
            ColorMask RG

            HLSLPROGRAM
            #pragma vertex Full
            #pragma fragment Frag

            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                int2 last = int2(_LR2DustHalfSize.xy) - 1;
                float2 way = LOAD_TEXTURE2D(_LR2DustHalfWay, min(int2(positionCS.xy) / 2, last)).rg;
                if (way.g < 0.55) discard;
                float3 p = GetCurrentViewPosition() + Direction(positionCS.xy) * (way.r / way.g);       // relative to the camera
                float4 was = mul(UNITY_MATRIX_PREV_VP, float4(p, 1.0)), is = mul(UNITY_MATRIX_UNJITTERED_VP, float4(p, 1.0));
                float2 move = is.xy / is.w - was.xy / was.w;
                #if UNITY_UV_STARTS_AT_TOP
                move.y = -move.y;
                #endif
                return float4(clamp(move, -0.999, 0.999) * 0.5, 0.0, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
