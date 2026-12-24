// 12-23: the glow in cracks and along edges of what lies in the fire: a skin 2.5 mm over the rubble (LR2BlastSiteMesh.GlowAt). It breathes with
// the wind; rain takes it down to the deepest cracks.
Shader "LR2/SiteEmbers"
{
    Properties { _Amount ("How strong", Range(0, 2)) = 1 }
    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent-20" "IgnoreProjector"="True" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            #include "Assets/LR2/Shaders/LR2_SiteFire.hlsl"
            #include "Assets/LR2/Shaders/LR2_DustFront.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Amount;
            CBUFFER_END

            struct Attributes { float3 at : POSITION; float heat : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 at : TEXCOORD0; float heat : TEXCOORD1; float front : TEXCOORD2; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = TransformObjectToWorld(v.at);
                o.positionCS = TransformWorldToHClip(p);
                o.front = LR2DustFront(GetAbsolutePositionWS(GetCurrentViewPosition()), GetAbsolutePositionWS(p));
                o.at = v.at;
                o.heat = v.heat;
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float t = _LR2FireTime.x;
                float place = SfNoise3(i.at * 2.6 + 11.0), breath = SfNoise3(float3(i.at.xz * 1.4 - _LR2FireWind.xz * t * 0.7, t * 0.45));
                float air = 0.62 + 0.55 * breath * (0.6 + 0.12 * _LR2FireTime.z);
                // rain on them: dimmer, and black spots that come and go where drops hiss
                float open = SfOpen(0.0), wet = _LR2FireWet.y * open;
                float hot = i.heat * (0.55 + 0.9 * place) * air * (1.0 - 0.45 * wet);
                if (wet > 0.001) hot *= 1.0 - wet * 0.6 * smoothstep(0.55, 0.8, SfNoise3(float3(i.at.xz * 8.0, t * 5.0)));
                clip(hot - 0.05);
                // cracks: where two layers of noise cross their middle
                float a = SfNoise3(i.at * 13.0), b = SfNoise3(i.at * 31.0 + 7.0), line_ = abs(a + 0.35 * b - 0.675);
                float crack = 1.0 - smoothstep(0.0, 0.05 + 0.20 * hot, line_);
                float grain = SfNoise3(i.at * 85.0);
                float bed = smoothstep(0.62, 1.05, hot + 0.35 * (b - 0.5));       // the hottest faces glow all over
                float s = saturate(crack * hot * 1.5 + bed * 0.55) * (0.55 + 0.6 * grain);
                return float4(SfGlow(saturate(hot * 1.1 - 0.15) * 0.75) * (s * s * 1.5 * _Amount * i.front * FireGain()), 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
