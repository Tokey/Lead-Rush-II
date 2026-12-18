// B278: the lens streak of LR2LensStreak. After Kino's Streak (keijiro, Unlicense, github.com/keijiro/Kino): prefilter with a
// threshold, shrink in width only, widen again keeping a share of each narrower level, add to the picture.
// Our changes: the brightness that feeds a streak is limited (_Ceiling), the threshold is soft (no hard edge where a light
// crosses it), and the streak keeps the colour of its light with a slight cool shift instead of Kino's strong blue.
Shader "Hidden/LR2/LensStreak"
{
    HLSLINCLUDE

    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

    struct Attributes
    {
        uint vertexID : SV_VertexID;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };

    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float2 texcoord   : TEXCOORD0;
        UNITY_VERTEX_OUTPUT_STEREO
    };

    Varyings Vertex(Attributes input)
    {
        Varyings output;
        UNITY_SETUP_INSTANCE_ID(input);
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
        output.positionCS = GetFullScreenTriangleVertexPosition(input.vertexID);
        output.texcoord = GetFullScreenTriangleTexCoord(input.vertexID);
        return output;
    }

    TEXTURE2D_X(_SourceTexture);
    TEXTURE2D(_InputTexture);
    TEXTURE2D(_HighTexture);
    float4 _InputTexture_TexelSize;

    float _Threshold;
    float _Stretch;
    float _Intensity;
    float _Ceiling;
    float3 _Color;
    float4 _SrcSize;    // the source picture's own viewport (w, h, 1/w, 1/h): after DLSS it is larger than _ScreenSize, which still holds the render size
    float _OnlyStreak;  // check (-lr2StreakOnly): the streak alone, four times brighter, on black
    float _Ring;        // radius in source pixels of the ring a light must stand out from
    float _AreaCut;     // share of the ring's brightness taken off (0 = Kino's plain threshold)

    // B278 (pictures of build hud5, 12-18): a wide bright area (the sky in a lightning flash, the glow around a lamp) streaks into a
    // flat band, not a line. Only what stands out from the ring around it may streak: a top hat on the brightness.
    float RingBrightness(int2 ss)
    {
        int r = (int)_Ring;
        int2 hi = int2(_SrcSize.xy) - 1;
        int2 o[8] = { int2(r, 0), int2(-r, 0), int2(0, r), int2(0, -r), int2(r, r), int2(-r, r), int2(r, -r), int2(-r, -r) };
        float m = 0;
        [unroll] for (int i = 0; i < 8; i++)
        {
            float3 s = LOAD_TEXTURE2D_X(_SourceTexture, clamp(ss + o[i], int2(0, 0), hi)).rgb;
            m += max(s.r, max(s.g, s.b));
        }
        return m * 0.125;
    }

    // keep what is brighter than the threshold (soft knee of half the threshold), two rows into one
    float4 FragmentPrefilter(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        uint2 ss = uint2(input.texcoord.x * _SrcSize.x, max(input.texcoord.y * _SrcSize.y - 0.5, 0));
        uint2 top = uint2(ss.x, min(ss.y + 1, (uint)_SrcSize.y - 1));
        float3 c = (LOAD_TEXTURE2D_X(_SourceTexture, ss).rgb + LOAD_TEXTURE2D_X(_SourceTexture, top).rgb) * 0.5;
        c = max(c, 0);
        float br = max(c.r, max(c.g, c.b));
        float hot = max(br - _AreaCut * RingBrightness(int2(ss)), 0);
        float knee = _Threshold * 0.5;
        float soft = clamp(hot - _Threshold + knee, 0, 2 * knee);
        soft = soft * soft / (4 * knee + 1e-5);
        float w = max(soft, hot - _Threshold) / max(br, 1e-5);
        c *= w;
        float m = max(c.r, max(c.g, c.b));
        c *= min(1, _Ceiling / max(m, 1e-5));       // a flash in the face does not wipe the view
        return float4(c, 1);
    }

    float4 FragmentDownsample(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        float2 uv = input.texcoord;
        const float dx = _InputTexture_TexelSize.x;
        float3 c0 = SAMPLE_TEXTURE2D(_InputTexture, s_linear_clamp_sampler, float2(uv.x - dx * 5, uv.y)).rgb;
        float3 c1 = SAMPLE_TEXTURE2D(_InputTexture, s_linear_clamp_sampler, float2(uv.x - dx * 3, uv.y)).rgb;
        float3 c2 = SAMPLE_TEXTURE2D(_InputTexture, s_linear_clamp_sampler, float2(uv.x - dx * 1, uv.y)).rgb;
        float3 c3 = SAMPLE_TEXTURE2D(_InputTexture, s_linear_clamp_sampler, float2(uv.x + dx * 1, uv.y)).rgb;
        float3 c4 = SAMPLE_TEXTURE2D(_InputTexture, s_linear_clamp_sampler, float2(uv.x + dx * 3, uv.y)).rgb;
        float3 c5 = SAMPLE_TEXTURE2D(_InputTexture, s_linear_clamp_sampler, float2(uv.x + dx * 5, uv.y)).rgb;
        return float4((c0 + c1 * 2 + c2 * 3 + c3 * 3 + c4 * 2 + c5) / 12, 1);
    }

    float4 FragmentUpsample(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        float2 uv = input.texcoord;
        const float dx = _InputTexture_TexelSize.x * 1.5;
        float3 c0 = SAMPLE_TEXTURE2D(_InputTexture, s_linear_clamp_sampler, float2(uv.x - dx, uv.y)).rgb;
        float3 c1 = SAMPLE_TEXTURE2D(_InputTexture, s_linear_clamp_sampler, uv).rgb;
        float3 c2 = SAMPLE_TEXTURE2D(_InputTexture, s_linear_clamp_sampler, float2(uv.x + dx, uv.y)).rgb;
        float3 c3 = SAMPLE_TEXTURE2D(_HighTexture, s_linear_clamp_sampler, uv).rgb;
        return float4(lerp(c3, c0 / 4 + c1 / 2 + c2 / 4, _Stretch), 1);
    }

    float4 FragmentComposition(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        float2 uv = input.texcoord;
        uint2 ss = uint2(uv * _SrcSize.xy);
        const float dx = _InputTexture_TexelSize.x * 1.5;
        float3 c0 = SAMPLE_TEXTURE2D(_InputTexture, s_linear_clamp_sampler, float2(uv.x - dx, uv.y)).rgb;
        float3 c1 = SAMPLE_TEXTURE2D(_InputTexture, s_linear_clamp_sampler, uv).rgb;
        float3 c2 = SAMPLE_TEXTURE2D(_InputTexture, s_linear_clamp_sampler, float2(uv.x + dx, uv.y)).rgb;
        float4 src = LOAD_TEXTURE2D_X(_SourceTexture, ss);
        float3 streak = (c0 / 4 + c1 / 2 + c2 / 4) * _Color * _Intensity * 5;
        if (_OnlyStreak > 0.5) return float4(streak * 4, src.a);
        return float4(src.rgb + streak, src.a);
    }

    ENDHLSL

    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment FragmentPrefilter
        ENDHLSL }
        Pass { HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment FragmentDownsample
        ENDHLSL }
        Pass { HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment FragmentUpsample
        ENDHLSL }
        Pass { HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment FragmentComposition
        ENDHLSL }
    }
    Fallback Off
}
