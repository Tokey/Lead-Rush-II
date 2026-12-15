// LR2 B234: the aiming mark of a reflex sight (red dot, holographic sight), drawn by formula on the sight's window quad.
// The old mark was a texture on the quad, multiplied by an HDR colour of 4.5: about 34 px across at 1080p with a soft edge,
// a white centre after tone mapping, and a grey haze over the whole quad where the texture was not fully transparent.
// Here the size is set in screen pixels (a share of the screen height), the edge is one pixel of anti-aliasing, and
// everything outside the mark has alpha 0, so the window stays clear.
// The colour is written straight into HDRP's pre-exposed colour buffer, so the mark has the same brightness on screen in
// a dark room and in sunlight, as an auto-brightness sight does.
Shader "LR2/ReflexDot"
{
    Properties
    {
        [HDR] _Color ("Mark colour", Color) = (1.7, 0.06, 0.03, 1)
        _DotRadius ("Dot radius (share of screen height)", Float) = 0.0021
        _MinRadiusPx ("Smallest dot radius (px)", Float) = 1.5
        _RingRadius ("Ring radius (share of screen height, 0 = no ring)", Float) = 0
        _RingWidth ("Ring line width (share of screen height)", Float) = 0.0012
        _Glow ("Soft glow around the dot (0 = none)", Range(0, 1)) = 0
        _CenterUV ("Centre of the window in UV", Vector) = (0.5, 0.5, 0, 0)
        _CenterOS ("Centre of the window in object space", Vector) = (0, 0, 0, 0)
        _NormalOS ("Window normal in object space", Vector) = (0, 0, 1, 0)
        _AxisFade ("Mark fades when the eye is off the sight axis: x = full below (deg), y = gone above (deg)", Vector) = (8, 14, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent+20" "IgnoreProjector"="True" "PreviewType"="Plane" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _DotRadius;
                float _MinRadiusPx;
                float _RingRadius;
                float _RingWidth;
                float _Glow;
                float4 _CenterUV;
                float4 _CenterOS;
                float4 _NormalOS;
                float4 _AxisFade;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float axis : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionRWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(positionRWS);
                o.uv = input.uv;

                // A reflex sight shows its mark only to an eye near the sight axis. Positions are camera-relative in HDRP,
                // so the direction from the eye to the window centre is the centre itself.
                float3 centreRWS = TransformObjectToWorld(_CenterOS.xyz);
                float3 normalWS = normalize(TransformObjectToWorldDir(_NormalOS.xyz));
                float cosAxis = abs(dot(normalize(centreRWS), normalWS));
                float offAxisDeg = degrees(acos(saturate(cosAxis)));
                o.axis = 1.0 - smoothstep(_AxisFade.x, max(_AxisFade.y, _AxisFade.x + 0.01), offAxisDeg);
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                // Distance from the window centre in screen pixels: invert the matrix of UV change per pixel, so the mark is
                // round and of a fixed pixel size however the quad is scaled, stretched or turned.
                float2 d = i.uv - _CenterUV.xy;
                float2 ux = ddx(i.uv);
                float2 uy = ddy(i.uv);
                float det = ux.x * uy.y - uy.x * ux.y;
                if (abs(det) < 1e-14) return float4(0, 0, 0, 0);
                float2 px = float2(uy.y * d.x - uy.x * d.y, ux.x * d.y - ux.y * d.x) / det;
                float dist = length(px);

                float h = _ScreenSize.y;
                float r = max(_DotRadius * h, _MinRadiusPx);
                float a = saturate(r - dist + 0.5);
                if (_RingRadius > 0.0)
                {
                    float halfWidth = 0.5 * max(_RingWidth * h, 1.0);
                    a = max(a, saturate(halfWidth - abs(dist - _RingRadius * h) + 0.5));
                }
                if (_Glow > 0.0)
                    a = max(a, _Glow * exp(-max(dist - r, 0.0) / max(r, 1.0)));

                a *= i.axis * _Color.a;
                return float4(_Color.rgb * a, a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
