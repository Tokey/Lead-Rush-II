// Streaks of light beside very bright things, as a cinema lens draws them. After the method of Kino's Streak (Keijiro Takahashi, Unlicense):
// the bright parts of the picture are made half as wide again and again, every row for itself, and added up on the way back.
Shader "Hidden/LR2/Streak"
{
    HLSLINCLUDE
    #pragma target 4.5
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"

    TEXTURE2D(_Source);
    TEXTURE2D(_Second);
    TEXTURE2D(_Motion);
    float4 _Texel;          // xy: size of a pixel of _Source
    float4 _Values;

    struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
    Varyings Vert(uint id : SV_VertexID)
    {
        Varyings o;
        o.positionCS = GetFullScreenTriangleVertexPosition(id);
        o.uv = GetFullScreenTriangleTexCoord(id);
        return o;
    }

    float Brightest(float3 c) { return max(c.r, max(c.g, c.b)); }
    float3 Read(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_Source, sampler_LinearClamp, uv, 0).rgb; }
    ENDHLSL

    SubShader
    {
        PackageRequirements { "com.unity.render-pipelines.universal" : "17.0.0" }
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off

        Pass    // 0: what is brighter than the threshold (_Values.x), at most _Values.y; calmed over a few pictures (_Values.zw: share of the new one)
        {
            Name "Bright"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                // sixteen pixels, single sparkling ones count less
                float3 sum = 0.0;
                float all = 0.0;
                [unroll] for (int k = 0; k < 4; k++)
                {
                    float3 c = max(Read(i.uv + float2((k & 1) ? 1.0 : -1.0, (k & 2) ? 1.0 : -1.0) * _Texel.xy), 0.0);
                    float share = 1.0 / (1.0 + Brightest(c));
                    sum += c * share;
                    all += share;
                }
                float3 light = sum / all;
                float b = Brightest(light);
                light *= max(0.0, b - _Values.x) / max(b, 1e-5);
                light *= min(1.0, _Values.y / max(Brightest(light), 1e-5));
                [branch] if (_Values.z < 1.0)
                {
                    float2 from = i.uv - SAMPLE_TEXTURE2D_LOD(_Motion, sampler_PointClamp, i.uv, 0).xy;
                    if (max(abs(from.x - 0.5), abs(from.y - 0.5)) < 0.5)
                    {
                        float3 old = SAMPLE_TEXTURE2D_LOD(_Second, sampler_LinearClamp, from, 0).rgb;
                        light = lerp(old, light, Brightest(light) > Brightest(old) ? _Values.z : _Values.w);
                    }
                }
                // a broken pixel would stay in the history for ever
                return float4((light.r >= 0.0 && light.r < 1e4 && light.g >= 0.0 && light.g < 1e4 && light.b >= 0.0 && light.b < 1e4) ? light : 0.0, 1.0);
            }
            ENDHLSL
        }

        Pass    // 1: half as wide
        {
            Name "Down"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float x = _Texel.x;
                float3 c = Read(i.uv - float2(5.0 * x, 0.0)) + Read(i.uv + float2(5.0 * x, 0.0));
                c += 2.0 * (Read(i.uv - float2(3.0 * x, 0.0)) + Read(i.uv + float2(3.0 * x, 0.0)));
                c += 3.0 * (Read(i.uv - float2(x, 0.0)) + Read(i.uv + float2(x, 0.0)));
                return float4(c / 12.0, 1.0);
            }
            ENDHLSL
        }

        Pass    // 2: the coarse one (_Source) spread over the fine one (_Second); _Values.x: how far the streaks reach
        {
            Name "Up"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float x = 1.5 * _Texel.x;
                float3 coarse = 0.25 * Read(i.uv - float2(x, 0.0)) + 0.5 * Read(i.uv) + 0.25 * Read(i.uv + float2(x, 0.0));
                float3 fine = SAMPLE_TEXTURE2D_LOD(_Second, sampler_LinearClamp, i.uv, 0).rgb;
                return float4(lerp(fine, coarse, _Values.x), 1.0);
            }
            ENDHLSL
        }
    }
}
