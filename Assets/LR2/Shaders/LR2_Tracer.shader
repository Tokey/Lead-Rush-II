// B273: the burning rounds of LR2TracerFx. Every ribbon has its middle line in the mesh; the width is given here, across the line
// of sight, so that it faces every camera. The hot part is never thinner than _MinPixels: below that it loses light, not width, so
// a far round stays one fine line and does not break into dots.
// B350 (user 12-20: "How can the tracers be more like bf6? And be more realistic?"): three kinds of ribbon in the same mesh, told
// apart by burn.w: 0 a round in flight (a whole streak, white hot at the head; it tears only near the end of its tail), 1 a crumb, a
// ricochet or the flash of a hit (lumpy, as before), 2 the thin smoke a burning round leaves behind. Smoke is lit like the dust
// (LR2/ParticleLit: sun, sky and HDRP's exposure) and blended over the scene; light is added. One blend does both: premultiplied
// colour over the scene, with alpha 0 for light. _Boost is set by script from the light around the player: in a storm or at night
// the same round glows up to twice as bright against the dark, as the eye sees it.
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
        _Boost ("Light in the dark (set by script, 1 in daylight)", Float) = 1
        _SmokeAlbedo ("Colour of the smoke", Color) = (0.62, 0.61, 0.6, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent+100" "IgnoreProjector"="True" }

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

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            #include "Assets/LR2/Shaders/LR2_DustFront.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _NearFade;
                float4 _SmokeAlbedo;
                float _Core;
                float _Halo;
                float _HaloSize;
                float _MinPixels;
                float _FarLight;
                float _SoftFade;
                float _Boost;
            CBUFFER_END

            // set by LR2ParticleLightSync (globals, as in LR2/ParticleLit)
            float4 _LR2SunDir;
            float4 _LR2SunColor;
            float4 _LR2Ambient;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 along : NORMAL;
                float4 tint : COLOR;
                float4 shape : TEXCOORD0;   // metres along the path, side, half width, cap
                float4 burn : TEXCOORD1;    // heat (smoke: age in s), seed, torn, kind
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 tint : COLOR;
                float4 shape : TEXCOORD0;   // metres, side, cap, eye depth
                float4 burn : TEXCOORD1;
                float3 toEye : TEXCOORD2;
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

                bool smoke = v.burn.w > 1.5;
                float pixel = 2.0 * depth / (_ScreenSize.y * abs(UNITY_MATRIX_P._m11));
                float width = max(v.shape.z, pixel * (smoke ? 1.0 : _MinPixels));
                float light = pow(saturate(v.shape.z / width), smoke ? 1.0 : _FarLight);
                p += (side * v.shape.y + along * v.shape.w) * (width * (smoke ? 1.0 : _HaloSize));

                o.positionCS = TransformWorldToHClip(p);
                o.tint = float4(v.tint.rgb, v.tint.a * light * smoothstep(_NearFade.x, _NearFade.y, depth));
                o.tint.a *= LR2DustFront(GetAbsolutePositionWS(GetCurrentViewPosition()), GetAbsolutePositionWS(p));     // the simulated dust before it
                o.shape = float4(v.shape.x, v.shape.y, v.shape.w, depth);
                o.burn = v.burn;
                o.toEye = toEye;
                return o;
            }

            float Hash(float n) { return frac(sin(n * 12.9898 + 4.1414) * 43758.5453); }
            float Lump(float x)
            {
                float i = floor(x), f = x - i;
                f = f * f * (3.0 - 2.0 * f);
                return lerp(Hash(i), Hash(i + 1.0), f);
            }

            float SoftEdge(Varyings i)
            {
                float behind = LinearEyeDepth(LoadCameraDepth(uint2(i.positionCS.xy)), _ZBufferParams) - i.shape.w;
                return saturate(behind / max(_SoftFade, 1e-3) + 0.25);
            }

            float4 Smoke(Varyings i)
            {
                float metres = i.shape.x, age = i.burn.x, seed = i.burn.y;
                float r = length(float2(i.shape.z, i.shape.y));
                float profile = exp(-r * r * 2.6) * saturate((1.0 - r) * 4.0);
                // it comes apart in wisps as it spreads, and the wisps move
                float n = Lump(metres * 1.35 + seed * 13.1 - age * 0.9) * 0.6 + Lump(metres * 4.7 - seed * 7.7 + age * 2.3) * 0.4;
                float wisps = saturate(0.25 + 1.25 * n - age * 0.3);
                float a = saturate(i.tint.a * profile * wisps * SoftEdge(i));

                // lit like the dust: the sky all round and the sun, much more when the eye looks toward it (light through smoke)
                float3 toSun = _LR2SunDir.xyz;
                float through = pow(saturate(dot(-normalize(i.toEye), toSun)), 5.0);
                float above = saturate(toSun.y * 4.0 + 0.5);
                // a floor of a few lux: before the sync has run once the globals are 0, and the smoke must not turn black
                float3 irradiance = _LR2SunColor.rgb * (_LR2SunDir.w * above * (0.3 + 1.6 * through)) + max(_LR2Ambient.rgb, 3.0);
                float3 rgb = _SmokeAlbedo.rgb * i.tint.rgb * irradiance * (1.0 / 3.14159265) * GetCurrentExposureMultiplier();
                return float4(rgb * a, a);
            }

            float4 Frag(Varyings i) : SV_Target
            {
                if (i.burn.w > 1.5) return Smoke(i);

                bool flight = i.burn.w < 0.5;
                float metres = i.shape.x, seed = i.burn.y;
                // the compound burns in lumps, large ones and small ones, and they stay where they were burnt; a round in flight is
                // one even streak with a little flicker, a crumb or a ricochet is all lumps
                float big = Lump(metres * 0.62 + seed * 31.7);
                float small = Lump(metres * 2.9 - seed * 17.3);
                float lump = big * 0.6 + small * 0.4;
                float uneven = flight ? 0.3 : 1.0;

                float r = length(float2(i.shape.z, i.shape.y)) * _HaloSize;             // in half widths of the hot part
                float fat = lerp(1.0 - 0.28 * uneven, 1.0 + 0.18 * uneven, lump);
                float heat = saturate(i.burn.x * lerp(1.0 - 0.38 * uneven, 1.0 + 0.22 * uneven, lump));
                float torn = smoothstep(i.burn.z - 0.22, i.burn.z + 0.22, small * 0.55 + big * 0.45 + 0.02);

                float core = exp(-(r * r) / (fat * fat) * 1.15);
                float edge = saturate(1.0 - r / _HaloSize);
                float halo = (exp(-r * 0.75) * 0.8 + exp(-r * 0.32) * 0.2) * edge * edge;

                float3 hot = lerp(i.tint.rgb, float3(1.0, 0.93, 0.80), saturate(heat * 1.25 - 0.12));
                float3 c = hot * (core * _Core * heat * heat * lerp(1.0 - 0.45 * uneven, 1.0 + 0.35 * uneven, lump))
                         + i.tint.rgb * (halo * _Halo * heat * lerp(1.0 - 0.3 * uneven, 1.0 + 0.2 * uneven, big));
                c *= i.tint.a * torn * _Boost * SoftEdge(i);
                return float4(c, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
