// The pressure wave of a grenade: a thin ball of squeezed air that bends the picture behind it and draws nothing else.
// It is drawn on a sphere. A line of sight runs longest through the thin shell just inside its rim, so the bend is a ring there, and it is zero
// at the edge of the ball and where the ball meets a wall or the ground: no line of the mesh can be seen.
// LR2HeatPass draws it into the picture of bends (see LR2_HeatShimmer.shader).
Shader "LR2/BlastWave"
{
    Properties
    {
        _Strength ("Strength", Range(0, 1)) = 0
        _Bend ("Largest bend, as a share of the ball's radius on screen", Float) = 0.07
        _SoftFade ("Fade toward solid things (m)", Float) = 0.6
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "LR2HeatBend"
            Tags { "LightMode" = "LR2HeatBend" }
            Blend One One, One One
            ZTest LEqual
            ZWrite Off
            Cull Back       // from inside there is no rim to see

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Assets/LR2/Shaders/Urp/LR2Fx.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Strength;
                float _Bend;
                float _SoftFade;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                nointerpolation float4 ball : TEXCOORD1;    // middle and radius
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                float4x4 m = GetObjectToWorldMatrix();
                o.ball = float4(m[0].w, m[1].w, m[2].w, 0.5 * length(float3(m[0].x, m[1].x, m[2].x)));
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float3 eye = GetCameraPositionWS();
                float3 dir = normalize(i.positionWS - eye), to = i.ball.xyz - eye;
                float along = dot(to, dir);
                float3 nearest = eye + dir * along - i.ball.xyz;      // where the line of sight passes the middle of the ball
                float r = length(nearest) / max(i.ball.w, 1e-3);
                float shell = smoothstep(0.58, 0.90, r) * (1.0 - smoothstep(0.92, 0.985, r));
                float behind = LR2SolidDistance(i.positionCS), here = i.positionCS.w;
                float s = _Strength * shell * saturate((behind - here) / max(_SoftFade, 1e-3)) * saturate((here - 0.3) / 0.7);
                clip(s - 0.002);
                float2 outward = mul((float3x3)GetWorldToViewMatrix(), nearest).xy;
                outward /= max(length(outward), 1e-4);
                float radius = i.ball.w / max(along, 0.1) * abs(UNITY_MATRIX_P._m11) * 0.5 * _ScreenSize.y;     // pixels
                return float4(-outward * min(_Bend * radius, 0.035 * _ScreenSize.y) * s, 1.0, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
