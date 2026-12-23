// 12-23 (owner: "make fire damage minimal but have a different visual effect for it"): what one sees who stands in a fire. Hot air rises from
// below and bends the picture, the light of flames close to the face comes from the lower edge and the sides, too near to be sharp, and embers
// pass by. The middle of the picture stays clear, nothing is red. Drawn before the post effects, on the light of the scene, so it is right for
// every exposure and on an HDR screen. Drawn by LR2BurnFx only while it burns.
Shader "Hidden/LR2/BurnView"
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
        #include "Assets/LR2/Shaders/LR2_SiteFire.hlsl"
        TEXTURE2D_X(_LR2BurnSource);
        TEXTURE2D(_LR2BurnCopy);
        TEXTURE2D(_LowTex);
        float4 _LR2BurnSize;     // width and height of the picture, 1 / width and 1 / height of the copy
        float4 _LR2Burn;         // strength, height of the picture that is drawn (share), seconds
        float4 Vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id, UNITY_RAW_FAR_CLIP_VALUE); }
        ENDHLSL

        Pass
        {
            Name "Copy"
            ZTest Always ZWrite Off Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target { return LOAD_TEXTURE2D_X(_LR2BurnSource, uint2(positionCS.xy)); }
            ENDHLSL
        }

        Pass
        {
            Name "Heat"
            ZTest Always ZWrite Off Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            // one picture of the low flames, soft as something close to the eye
            float3 Tongue(float2 uv, float n, float blur)
            {
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y > 1.0) return 0.0;
                n = frac(n / 64.0) * 64.0;
                float n0 = floor(n), n1 = n0 > 62.5 ? 0.0 : n0 + 1.0;
                uv = clamp(uv, 0.03, 0.97);
                float2 a = (float2(fmod(n0, 8.0), 7.0 - floor(n0 / 8.0)) + uv) * 0.125, b = (float2(fmod(n1, 8.0), 7.0 - floor(n1 / 8.0)) + uv) * 0.125;
                return lerp(SAMPLE_TEXTURE2D_LOD(_LowTex, s_linear_clamp_sampler, a, blur).rgb, SAMPLE_TEXTURE2D_LOD(_LowTex, s_linear_clamp_sampler, b, blur).rgb, n - n0);
            }

            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float2 px = positionCS.xy, uv = px / _LR2BurnSize.xy;
                // HDRP draws into its own pictures upside down (GetGPUProjectionMatrix(.., true)): row 0 is the lower edge of what one sees
                float high = uv.y, aspect = _LR2BurnSize.x / _LR2BurnSize.y, t = _LR2Burn.z, much = _LR2Burn.x;
                float x = uv.x * aspect, side = min(uv.x, 1.0 - uv.x) * aspect;      // in heights of the picture

                // hot air: long waves that rise, strong at the lower edge, none above the middle except along the sides
                float air = much * (pow(saturate(1.0 - high / 0.62), 1.4) + 0.5 * saturate(1.0 - side / 0.22) * saturate(1.0 - high / 0.9));
                float2 w = float2(x * 9.0, high * 6.0 - t * 1.25);
                float nx = SfNoise2(w) - 0.5 + 0.5 * (SfNoise2(w * float2(2.1, 1.7) + float2(5.0, -t * 0.9)) - 0.5), ny = SfNoise2(w * 1.3 + 19.0) - 0.5;
                float2 bend = float2(nx, ny * 0.6) * (air * 0.0075 * _LR2BurnSize.y);
                float2 from = clamp(px + bend, 0.5, _LR2BurnSize.xy - 0.5) * _LR2BurnSize.zw;
                float3 c = SAMPLE_TEXTURE2D_LOD(_LR2BurnCopy, s_linear_clamp_sampler, from, 0).rgb;

                // light of the flames below: warm air in front of the eye, uneven, slow
                float breathe = 0.75 + 0.35 * SfNoise1(t * 2.1) + 0.15 * SfNoise1(t * 6.3);
                float edge = exp(-high * 11.0) * (0.55 + 0.6 * SfNoise2(float2(x * 2.2, t * 0.8))) + 0.55 * exp(-side * 13.0) * saturate(1.0 - high * 1.5) * (0.3 + SfNoise2(float2(high * 3.0 - t * 0.7, uv.x < 0.5 ? 3.0 : 9.0)));
                float3 add = float3(1.0, 0.36, 0.09) * (edge * breathe * 0.11);

                // tongues that lick at the lower edge, and higher at both sides
                float cover = 0.0;
                [loop] for (int k = 0; k < 5; k++)
                {
                    float s = k * 0.37 + 0.13, own = SfNoise1(t * (0.7 + 0.2 * s) + k * 17.0);
                    float at = k < 3 ? (0.18 + 0.32 * k + 0.05 * sin(t * 0.5 + k)) * aspect : (k == 3 ? 0.01 * aspect : 0.99 * aspect);
                    float wide = k < 3 ? 1.05 : 0.62, tall = (k < 3 ? 0.20 : 0.56) * (0.35 + 0.9 * own);
                    float2 q = float2((x - at) / wide + 0.5 + 0.03 * nx, (high + 0.035) / max(tall, 0.02));
                    if (frac(s * 5.0) < 0.5) q.x = 1.0 - q.x;
                    float3 f = Tongue(q, t * 25.0 + k * 13.0, 1.6) * smoothstep(0.0, 0.16, min(q.x, 1.0 - q.x));
                    add += SfGlow(f.g * 1.04 + f.r * f.r * 0.75 - 0.12) * (f.r * f.r * (k < 3 ? 1.15 : 0.95));
                    cover = max(cover, f.b * 0.5);
                }

                // embers close to the face: soft discs, stretched by their speed
                [loop] for (int e = 0; e < 7; e++)
                {
                    float life = 0.8 + 0.7 * SfHash1(e * 3.1), beat = t / life + SfHash1(e * 7.7), id = floor(beat) + e * 41.0, u = frac(beat);
                    if (SfHash1(id * 1.7) > 0.25 + 0.6 * much) continue;
                    float sx = SfHash1(id) * aspect, sway = 0.05 * sin(u * 7.0 + id);
                    sx = lerp(sx, SfHash1(id + 0.5) < 0.5 ? 0.14 * aspect * SfHash1(id + 3.0) : aspect * (1.0 - 0.14 * SfHash1(id + 3.0)), 0.6);      // seldom in front of the middle
                    float2 at = float2(sx + sway + 0.12 * u * (SfHash1(id + 2.0) - 0.5), -0.03 + u * (0.45 + 0.5 * SfHash1(id + 1.0)));
                    float size = 0.0016 + 0.0042 * SfHash1(id + 4.0) * SfHash1(id + 5.0);
                    float2 d = (float2(x, high) - at) / float2(size, size * 2.2);
                    add += SfGlow(1.0 - 0.8 * u) * (exp(-dot(d, d)) * (1.0 - u) * 2.2);
                }
                float g = FireGain() * much;
                c = c * (1.0 - cover * much) + add * g;
                return float4(c, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
