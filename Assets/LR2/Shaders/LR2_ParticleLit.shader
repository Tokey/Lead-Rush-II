// LR2: lit particle shader for smoke and dust (B242). Same includes and structure as LR2_ParticleUnlit.shader, which is known to
// compile in this HDRP project; no keywords, no shader_feature, so a player build has nothing to strip.
//
// Lighting model ("three-direction light atlas", see LR2FxTextures.SmokeAtlas): the texture's RGB are not colours. R is how much
// light a texel receives from the right of the particle, G from above, B from the front (toward the camera); A is the density.
// For a light direction L in view space the shader weights the three channels by |L.x|, |L.y|, |L.z|; for the negative side
// (light from the left, below, behind) it uses the complement (1.1 - channel), which is dark where the positive side is bright.
// The sun colour, sun direction and ambient come from script as globals (LR2ParticleLightSync). Exposure is HDRP's own
// GetCurrentExposureMultiplier() from ShaderVariables.hlsl (read from the HDRP package in this repo, line 436), so smoke follows
// the eye adaptation like lit materials do. Radiance = albedo * irradiance / pi * exposure.
// Particles must not roll: a rolled billboard would turn the light with it (the builder sets startRotation to 0).
// 12-19: plus the brightest explosion flash (ExplosionFlash: _LR2FlashPos, _LR2FlashColor), as a point light with HDRP's range
// window, through the same light atlas, with a floor of 0.35 so smoke around the flash is lit from inside. Without it a grenade's
// own smoke stayed dark in front of the wall its flash lit.
// 12-23: plus up to eight lamps, fires and flashes near the dust of a large fall (LR2DustLights), only for materials with _LampScale over 0
// (default 0: guns, hits and steam look as before). For each pixel, softened within a metre: dust scatters, there is no hard core.
Shader "LR2/ParticleLit"
{
    Properties
    {
        _MainTex ("Light atlas (RGB = light from right/top/front, A = density)", 2D) = "white" {}
        _Color ("Albedo and opacity", Color) = (0.88,0.88,0.9,1)
        _AlphaScale ("Alpha scale", Range(0, 4)) = 2
        _SunScale ("Sun scale", Range(0, 2)) = 1
        _AmbientScale ("Ambient scale", Range(0, 2)) = 1
        _SoftFade ("Soft particle fade distance (m, 0 = off)", Float) = 0.08
        _NearFade ("Fade towards the eye over this distance from 0.25 m on (0 = off)", Float) = 0
        _LampScale ("Light of the lamps near by (0 = off)", Range(0, 4)) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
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
            #include "Assets/LR2/Shaders/LR2_BulletCarve.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float _AlphaScale;
                float _SunScale;
                float _AmbientScale;
                float _SoftFade;
                float _NearFade;
                float _LampScale;
                float _SrcBlend;
                float _DstBlend;
                float _Cull;
            CBUFFER_END

            // set by LR2ParticleLightSync (globals, outside the per-material buffer)
            float4 _LR2SunDir;     // xyz = unit vector to the sun in world space, w = sun scale for the viewer (1 outdoors, small indoors)
            float4 _LR2SunColor;   // rgb = sun colour * lux
            float4 _LR2Ambient;    // rgb = ambient irradiance in lux
            float4 _LR2FlashPos;   // xyz = world position of the brightest explosion flash, w = its range (0 = none)
            float4 _LR2FlashColor; // rgb = linear colour * candela
            float4 _LR2NearPos[8];   // xyz = world position, w = range; set by LR2DustLights
            float4 _LR2NearColor[8]; // rgb = linear colour * candela
            float4 _LR2NearInfo;     // x = how many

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
                float3 lightVS : TEXCOORD2;
                float4 flash : TEXCOORD3;   // xyz = direction to the flash in view space, w = its irradiance factor (1 / d^2, windowed)
                float3 positionRWS : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionRWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(positionRWS);
                o.positionRWS = positionRWS;
                o.color = input.color;
                o.color.a *= LR2DustFront(GetAbsolutePositionWS(GetCurrentViewPosition()), GetAbsolutePositionWS(positionRWS));     // the simulated dust before it
                o.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.eyeDepth = -TransformWorldToView(positionRWS).z;
                // view space: +x right, +y up, +z toward the viewer (so a sun behind the camera has lightVS.z > 0 = lit from the front)
                o.lightVS = TransformWorldToViewDir(_LR2SunDir.xyz, true);
                o.flash = 0;
                if (_LR2FlashPos.w > 0.0)
                {
                    float3 toFlash = GetCameraRelativePositionWS(_LR2FlashPos.xyz) - positionRWS;
                    float d2 = max(dot(toFlash, toFlash), 0.25);
                    float r2 = _LR2FlashPos.w * _LR2FlashPos.w;
                    float win = saturate(1.0 - (d2 * d2) / (r2 * r2));
                    o.flash = float4(TransformWorldToViewDir(toFlash, true), win * win / d2);
                }
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);

                float3 l = i.lightVS;
                float3 w = abs(l);
                w /= max(w.x + w.y + w.z, 1e-4);
                float3 pos = tex.rgb;
                float3 neg = saturate(1.1 - tex.rgb);
                float3 lit = float3(l.x >= 0.0 ? pos.x : neg.x, l.y >= 0.0 ? pos.y : neg.y, l.z >= 0.0 ? pos.z : neg.z);
                float sunTerm = dot(w, lit);
                // a sun below the horizon must not light smoke from underneath
                float aboveHorizon = saturate(_LR2SunDir.y * 4.0 + 0.5);

                float3 irradiance = _LR2SunColor.rgb * (sunTerm * _SunScale * _LR2SunDir.w * aboveHorizon)
                                  + _LR2Ambient.rgb * (_AmbientScale * (0.55 + 0.45 * tex.g));
                if (i.flash.w > 0.0)
                {
                    float3 lf = i.flash.xyz;
                    float3 wf = abs(lf);
                    wf /= max(wf.x + wf.y + wf.z, 1e-4);
                    float3 litF = float3(lf.x >= 0.0 ? pos.x : neg.x, lf.y >= 0.0 ? pos.y : neg.y, lf.z >= 0.0 ? pos.z : neg.z);
                    irradiance += _LR2FlashColor.rgb * (i.flash.w * (0.35 + 0.65 * dot(wf, litF)));
                }
                if (_LampScale > 0.0 && tex.a * i.color.a > 0.004)
                {
                    int lamps = min((int)(_LR2NearInfo.x + 0.5), 8);
                    [loop] for (int k = 0; k < lamps; k++)
                    {
                        float3 to = GetCameraRelativePositionWS(_LR2NearPos[k].xyz) - i.positionRWS;
                        float d2 = dot(to, to);
                        float r2 = _LR2NearPos[k].w * _LR2NearPos[k].w;
                        float win = saturate(1.0 - (d2 * d2) / max(r2 * r2, 1e-4));
                        if (win <= 0.0) continue;
                        float3 lk = TransformWorldToViewDir(to, true);
                        float3 wk = abs(lk);
                        wk /= max(wk.x + wk.y + wk.z, 1e-4);
                        float3 litK = float3(lk.x >= 0.0 ? pos.x : neg.x, lk.y >= 0.0 ? pos.y : neg.y, lk.z >= 0.0 ? pos.z : neg.z);
                        irradiance += _LR2NearColor[k].rgb * (_LampScale * win * win / (d2 + 1.0) * (0.45 + 0.55 * dot(wk, litK)));
                    }
                }
                float3 albedo = _Color.rgb * i.color.rgb;
                float3 rgb = albedo * irradiance * (1.0 / 3.14159265) * GetCurrentExposureMultiplier();

                float a = saturate(tex.a * i.color.a * _Color.a * _AlphaScale);
                // the tunnels of rounds, for the large soft smoke near the eye (materials with a near fade over 0.5), where there is something to cut
                [branch] if (_LR2SmokeShotCount > 0 && _NearFade > 0.5 && i.eyeDepth > 0.7 && a > 0.004)
                {
                    float3 pw = GetAbsolutePositionWS(i.positionRWS);
                    // a ragged edge that is the same on all the cards of a place, with some of the grain of this one
                    float3 q = pw * 14.0;
                    float ragged = 0.5 + 0.25 * (sin(q.x + 1.8 * sin(q.z * 0.63)) + sin(q.y * 1.17 + 1.8 * sin(q.x * 0.71 + q.z * 0.53)));
                    float2 carve = LR2SmokeBulletCarve(pw, lerp(tex.g, ragged, 0.65));
                    a = saturate(a * carve.x * carve.y);
                }
                if (_SoftFade > 0.0001)
                {
                    float sceneEye = LinearEyeDepth(LoadCameraDepth(uint2(i.positionCS.xy)), _ZBufferParams);
                    a *= saturate((sceneEye - i.eyeDepth) / _SoftFade);
                }
                if (_NearFade > 0.0001) a *= saturate((i.eyeDepth - 0.25) / _NearFade);
                return float4(rgb, a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
