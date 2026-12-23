// LR2: minimal HDRP-compatible unlit particle shader (vertex color aware, additive or alpha blended).
// Built-in particle shaders render pink under HDRP; this keeps muzzle flashes, sparks, dust, blood and tracers working.
Shader "LR2/ParticleUnlit"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [HDR] _Color ("Tint", Color) = (1,1,1,1)
        _Intensity ("Intensity", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
        [Toggle] _PremultiplyAlpha ("Premultiply alpha into color (for additive)", Float) = 0
        _SoftFade ("Soft particle fade distance (m, 0 = off)", Float) = 0
        [Toggle] _LuminanceToAlpha ("Use texture luminance as alpha", Float) = 0
        _LuminanceAlphaScale ("Luminance alpha scale", Range(0, 1)) = 1
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
        _Cover ("Flames: how much they hide what is behind them (0 = light only; needs Blend One OneMinusSrcAlpha)", Range(0, 8)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            ZTest [_ZTest]
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            #include "Assets/LR2/Shaders/LR2_DustFront.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float _Intensity;
                float _SrcBlend;
                float _DstBlend;
                float _Cull;
                float _PremultiplyAlpha;
                float _SoftFade;
                float _LuminanceToAlpha;
                float _LuminanceAlphaScale;
                float _Cover;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float eyeDepth : TEXCOORD1;
                float front : TEXCOORD2;     // what the simulated dust before it lets through
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionRWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(positionRWS);
                o.color = input.color;
                o.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.eyeDepth = -TransformWorldToView(positionRWS).z;
                o.front = LR2DustFront(GetAbsolutePositionWS(GetCurrentViewPosition()), GetAbsolutePositionWS(positionRWS));
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                float4 c = tex * i.color * _Color;
                if (_LuminanceToAlpha > 0.5)
                {
                    // Particle Pack flipbooks are RGB on black. Their alpha can import as fully opaque, so shape the
                    // smoke from RGB luminance directly and preserve particle/material tint alpha.
                    float luma = dot(tex.rgb, float3(0.2126, 0.7152, 0.0722));
                    // Claude B87 (user 11-19 05:2x "fix the fire"): smoothstep(0.015, 0.38) saturated at 0.38, so each puff's core drew
                    // at full tint opacity (the flat dark blob in C29). Density now rises gradually with luminance.
                    c.a = saturate(pow(luma, 1.25) * 1.5) * i.color.a * _Color.a * _LuminanceAlphaScale;
                }
                c.rgb *= _Intensity;
                if (_PremultiplyAlpha > 0.5) c.rgb *= c.a;
                if (_Cover > 0.0)
                {
                    // B263: light alone turned the thin tips of a flame pink in front of the blue sky. A flame also hides part of
                    // what is behind it: colour = the light it sends, alpha = the share of the background that is left out.
                    float dense = max(tex.r, max(tex.g, tex.b)) * tex.a * i.color.a * _Color.a;
                    c = float4(c.rgb * c.a, 1.0 - exp(-dense * _Cover));
                }
                // B87 soft particles: fade where the quad meets geometry (no hard line where flames cut into a barrel)
                if (_SoftFade > 0.0001)
                {
                    float sceneEye = LinearEyeDepth(LoadCameraDepth(uint2(i.positionCS.xy)), _ZBufferParams);
                    float fade = saturate((sceneEye - i.eyeDepth) / _SoftFade);
                    if (_DstBlend == 1.0 || _Cover > 0.0) c.rgb *= fade;
                    c.a *= fade;
                }
                if (_DstBlend == 1.0 || _Cover > 0.0 || _PremultiplyAlpha > 0.5) c.rgb *= i.front;
                c.a *= i.front;
                return c;
            }
            ENDHLSL
        }

        // B262: where the own laser and muzzle flash are, for the presenter's frame warp (LR2FramePresenter draws this pass for the own gun's
        // renderers; HDRP never does). They go with the gun when the finished picture is turned to the newest mouse position.
        Pass
        {
            Name "DotMask"
            Tags { "LightMode" = "LR2DotMask" }
            Blend Off
            ColorMask A
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float _Intensity;
                float _SrcBlend;
                float _DstBlend;
                float _Cull;
                float _PremultiplyAlpha;
                float _SoftFade;
                float _LuminanceToAlpha;
                float _LuminanceAlphaScale;
                float _Cover;
            CBUFFER_END

            float4 _LR2Lens;      // HDRP's lens distortion, as in LR2_Present.shader
            float4 _LR2Size;      // size of the target, 1 / size
            float4 _LR2AuxSize;
            TEXTURE2D(_LR2Aux);   // z = 1 / distance of what is drawn there

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float eyeDepth : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                float4 p = mul(UNITY_MATRIX_UNJITTERED_VP, float4(TransformObjectToWorld(input.positionOS), 1.0));
                o.eyeDepth = p.w;
                if (_LR2Lens.w != 0.0 && p.w > 0.001)
                {
                    float2 uv = p.xy / p.w * 0.5;
                    float r = max(length(uv), 1e-5);
                    float k = _LR2Lens.w > 0.0 ? atan(r * _LR2Lens.y) / (_LR2Lens.x * r) : tan(r / _LR2Lens.x) / (_LR2Lens.y * r);
                    p.xy = uv * k / _LR2Lens.z * 2.0 * p.w;
                }
                o.positionCS = p;
                o.color = input.color;
                o.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                float light = max(tex.r, max(tex.g, tex.b)) * tex.a * i.color.a * _Color.a;
                clip(light - 0.12);
                int2 a = clamp(int2(i.positionCS.xy * _LR2Size.zw * _LR2AuxSize.xy), 0, int2(_LR2AuxSize.xy) - 1);
                float near = LOAD_TEXTURE2D(_LR2Aux, a).z;
                clip(1.02 - i.eyeDepth * near);      // something is in front of it
                return 2.0 / 3.0;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
