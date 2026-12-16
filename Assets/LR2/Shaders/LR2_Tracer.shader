// B273: the burning rounds of LR2TracerFx. Every ribbon has its middle line in the mesh; the width is given here, across the line
// of sight, so that it faces every camera. The hot part is never thinner than _MinPixels: below that it loses light, not width, so
// a far round stays one fine line and does not break into dots.
Shader "LR2/Tracer"
{
    Properties
    {
        _Core ("Light of the hot part (1 = white)", Float) = 46
        _Halo ("Light of the glow around it", Float) = 3.4
        _HaloSize ("Reach of the glow, in half widths of the hot part", Range(2, 12)) = 7
        _MinPixels ("Thinnest half width of the hot part (pixels of the rendered picture)", Range(0.3, 3)) = 0.85
        _FarLight ("How much light a round keeps when it gets thinner than that (0 = all, 1 = as much as it covers)", Range(0, 1)) = 0.45
        _SoftFade ("Fades where it meets a surface (m)", Float) = 0.12
        _NearFade ("Nothing in front of the eye: fades in between these distances (m)", Vector) = (0.55, 2.6, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent+100" "IgnoreProjector"="True" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _NearFade;
                float _Core;
                float _Halo;
                float _HaloSize;
                float _MinPixels;
                float _FarLight;
                float _SoftFade;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 along : NORMAL;
                float4 tint : COLOR;
                float4 shape : TEXCOORD0;   // metres along the path, side, half width, cap
                float4 burn : TEXCOORD1;    // heat, seed, torn
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 tint : COLOR;
                float4 shape : TEXCOORD0;   // metres, side, cap, eye depth
                float4 burn : TEXCOORD1;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS);    // relative to the camera
                float depth = max(1e-3, -TransformWorldToView(p).z);
                float3 toEye = -normalize(p);
                // the direction of flight as the eye sees it; a round that comes straight at the eye has none, and any will do
                float3 flat = v.along - toEye * dot(v.along, toEye);
                float seen = length(flat);
                float3 right = normalize(cross(toEye, float3(0.31, 0.95, 0.07)));
                float3 along = seen > 1e-4 ? flat / seen : right;
                float3 side = cross(toEye, along);

                float pixel = 2.0 * depth / (_ScreenSize.y * abs(UNITY_MATRIX_P._m11));
                float width = max(v.shape.z, pixel * _MinPixels);
                float light = pow(saturate(v.shape.z / width), _FarLight);
                p += (side * v.shape.y + along * v.shape.w) * (width * _HaloSize);

                o.positionCS = TransformWorldToHClip(p);
                o.tint = float4(v.tint.rgb, v.tint.a * light * smoothstep(_NearFade.x, _NearFade.y, depth));
                o.shape = float4(v.shape.x, v.shape.y, v.shape.w, depth);
                o.burn = v.burn;
                return o;
            }

            float Hash(float n) { return frac(sin(n * 12.9898 + 4.1414) * 43758.5453); }
            float Lump(float x)
            {
                float i = floor(x), f = x - i;
                f = f * f * (3.0 - 2.0 * f);
                return lerp(Hash(i), Hash(i + 1.0), f);
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float metres = i.shape.x, seed = i.burn.y;
                // the compound burns in lumps, large ones and small ones, and they stay where they were burnt
                float big = Lump(metres * 0.62 + seed * 31.7);
                float small = Lump(metres * 2.9 - seed * 17.3);
                float lump = big * 0.6 + small * 0.4;

                float r = length(float2(i.shape.z, i.shape.y)) * _HaloSize;             // in half widths of the hot part
                float fat = lerp(0.72, 1.18, lump);
                float heat = saturate(i.burn.x * lerp(0.62, 1.22, lump));
                float torn = smoothstep(i.burn.z - 0.22, i.burn.z + 0.22, small * 0.55 + big * 0.45 + 0.02);

                float core = exp(-(r * r) / (fat * fat) * 1.15);
                float edge = saturate(1.0 - r / _HaloSize);
                float halo = (exp(-r * 0.75) * 0.8 + exp(-r * 0.32) * 0.2) * edge * edge;

                float3 hot = lerp(i.tint.rgb, float3(1.0, 0.93, 0.80), saturate(heat * 1.25 - 0.12));
                float3 c = hot * (core * _Core * heat * heat * lerp(0.55, 1.35, lump))
                         + i.tint.rgb * (halo * _Halo * heat * lerp(0.7, 1.2, big));
                c *= i.tint.a * torn;

                float behind = LinearEyeDepth(LoadCameraDepth(uint2(i.positionCS.xy)), _ZBufferParams) - i.shape.w;
                c *= saturate(behind / max(_SoftFade, 1e-3) + 0.25);
                return float4(c, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
