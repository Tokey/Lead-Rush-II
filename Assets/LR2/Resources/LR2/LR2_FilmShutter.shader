// Lead Rush II, film stage and trailer capture: motion blur of a filmed frame. Pass 0 adds one rendered picture (decoded to linear
// light: PQ in HDR, else the sRGB texture does it) with weight _Weight; pass 1 encodes the sum back. Used with Graphics.Blit.
Shader "Hidden/LR2/FilmShutter"
{
    Properties { _MainTex ("", 2D) = "black" {} }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex;
    float _Weight, _PQ;

    static const float m1 = 0.1593017578125, m2 = 78.84375, c1 = 0.8359375, c2 = 18.8515625, c3 = 18.6875;

    float3 FromPQ(float3 v)
    {
        float3 p = pow(saturate(v), 1.0 / m2);
        return pow(max(p - c1, 0.0) / (c2 - c3 * p), 1.0 / m1);
    }

    float3 ToPQ(float3 v)
    {
        float3 p = pow(saturate(v), m1);
        return pow((c1 + c2 * p) / (1.0 + c3 * p), m2);
    }

    float4 Add(v2f_img i) : SV_Target
    {
        float3 c = tex2D(_MainTex, i.uv).rgb;
        if (_PQ > 0.5) c = FromPQ(c);
        return float4(c * _Weight, _Weight);
    }

    float4 Out(v2f_img i) : SV_Target
    {
        float3 c = tex2D(_MainTex, i.uv).rgb;
        if (_PQ > 0.5) c = ToPQ(c);
        return float4(c, 1.0);
    }
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            Blend One One
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Add
            ENDCG
        }
        Pass
        {
            Blend Off
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Out
            ENDCG
        }
    }
}
