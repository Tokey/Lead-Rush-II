// LR2 B242: heat shimmer over a hot barrel or a fire. It bends the picture behind it and draws nothing else.
// The old shimmer was an HDRP/Unlit distortion material. Its vector map gave a bend of under 0.01 px (HDRP reads the
// vectors in pixels), so nothing shimmered, and the map's blue channel (0.5 on every pixel) is HDRP's blur amount, so the
// whole quad blurred what was behind it with a hard edge: a grey rectangle (run b242_fx1; user 12-15: "if all heat effects
// look boxy, then heat effects are not needed").
// Here the bend is set as a share of the quad's width on screen, it is zero at every edge of the quad, the blur is zero,
// and pixels with no bend are not drawn at all.
// The pass writes into HDRP's distortion buffer: xy = bend in pixels, z = "this pixel may be bent", w = blur.
Shader "LR2/HeatShimmer"
{
    Properties
    {
        _Strength ("Strength (0 = nothing drawn)", Range(0, 1)) = 0
        _Bend ("Largest bend, as a share of the quad's width on screen", Float) = 0.012
        _MaxBendPx ("Largest bend (px)", Float) = 5
        _Cells ("Waves across the quad", Float) = 4
        _Rise ("How fast the waves rise (quad heights per second)", Float) = 0.9
        _Radial ("Shape: 0 = plume that widens upward, 1 = round blob", Range(0, 1)) = 0
        [Header(Barrel)]
        _WorldField ("1 = one wave pattern in the world, shared by all blobs (a hot barrel)", Range(0, 1)) = 0
        _WorldCells ("World pattern: waves per metre", Float) = 40
        _WorldRise ("World pattern: rise (m/s)", Float) = 0.30
        _WorldBend ("World pattern: largest bend (m, at the distance of the hot air)", Float) = 0.011
        _WorldMaxBend ("World pattern: largest bend, as a share of the picture's height", Float) = 0.014
        [Enum(Bend, 4, BendWithoutTemporalAA, 6)] _StencilBits ("Stencil", Float) = 4
        _SoftFade ("World pattern: fade toward solid things (m)", Float) = 0.03
    }

    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }

        Pass
        {
            // B263: not "DistortionVectors". HDRP's build step (HDRPPreprocessShaders) deletes every program of a pass with that
            // name unless the keyword _SURFACE_TYPE_TRANSPARENT is on. The editor deletes nothing, so the waves were right there,
            // and in the built game the shader was empty: Unity drew its magenta error squares over every fire and hot muzzle.
            // HDRP finds the pass by its LightMode, so the name is free.
            Name "LR2HeatBend"
            Tags { "LightMode" = "DistortionVectors" }

            // StencilUsage.DistortionVectors (1 << 2): HDRP bends only the pixels that carry this bit. With 6 the pixels also
            // carry ExcludeFromTUAndAA (1 << 1): the temporal anti-aliasing and the upscalers then take them as they are. It
            // averages about eight frames, and moving waves came out of that as a smeared, blurry patch (run b242_heat4).
            Stencil
            {
                WriteMask [_StencilBits]
                Ref [_StencilBits]
                Comp Always
                Pass Replace
            }
            Blend One One, One One
            BlendOp Add, Add
            ZTest LEqual
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Strength;
                float _Bend;
                float _MaxBendPx;
                float _Cells;
                float _Rise;
                float _Radial;
                float _WorldField;
                float _WorldCells;
                float _WorldRise;
                float _WorldBend;
                float _WorldMaxBend;
                float _SoftFade;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float fade : TEXCOORD1;
                float2 seed : TEXCOORD2;
                float3 positionRWS : TEXCOORD3;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float VNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float Hash31(int3 c)
            {
                uint h = asuint(c.x) * 73856093u ^ asuint(c.y) * 19349663u ^ asuint(c.z) * 83492791u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFu) / 65535.0;
            }

            float VNoise3(float3 p)
            {
                float3 fl = floor(p);
                int3 i = int3(fl);
                float3 f = p - fl;
                f = f * f * (3.0 - 2.0 * f);
                float a = lerp(lerp(Hash31(i), Hash31(i + int3(1, 0, 0)), f.x), lerp(Hash31(i + int3(0, 1, 0)), Hash31(i + int3(1, 1, 0)), f.x), f.y);
                float b = lerp(lerp(Hash31(i + int3(0, 0, 1)), Hash31(i + int3(1, 0, 1)), f.x), lerp(Hash31(i + int3(0, 1, 1)), Hash31(i + int3(1, 1, 1)), f.x), f.y);
                return lerp(a, b, f.z);
            }

            // Heat waves as one pattern in the world. The blobs of a barrel only carry how hot the air is; where they overlap,
            // their bends point the same way and add up, so no single blob shows.
            float4 WorldWaves(Varyings i, float s)
            {
                float3 p = GetAbsolutePositionWS(i.positionRWS) * _WorldCells;
                float rise = _Time.y * _WorldRise * _WorldCells;
                float3 a = float3(p.x, (p.y - rise) * 0.85, p.z);                        // the waves
                float3 b = float3(p.x * 2.1, (p.y - rise * 1.3) * 1.4, p.z * 2.1);       // small ones that climb through them
                float nx = (VNoise3(a) - 0.5) * 1.6 + (VNoise3(b + 31.7) - 0.5) * 0.6;
                float ny = (VNoise3(a + 57.3) - 0.5) * 0.9 + (VNoise3(b + 91.1) - 0.5) * 0.4;

                s = saturate((s - 0.03) / 0.97);     // no pixel is marked where there is hardly a bend
                clip(s - 0.001);
                // soft where the hot air meets the gun or a wall, and close to the eye
                float eye = i.positionCS.w;
                float behind = LinearEyeDepth(LoadCameraDepth(i.positionCS.xy), _ZBufferParams);
                if (_SoftFade > 0.0) s *= saturate((behind - eye) / _SoftFade);
                s *= saturate((eye - 0.15) / 0.2);

                float pxPerMetre = 1.0 / max(length(ddx(i.positionRWS)), 1e-6);
                float bend = min(_WorldBend * pxPerMetre, _WorldMaxBend * _ScreenSize.y) * s;
                return float4(nx * bend, ny * bend, 1.0, 0.0);
            }

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionRWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(positionRWS);
                o.uv = input.uv;
                o.fade = input.color.a; // a particle system fades each particle with its colour; a plain quad has 1 here

                // The waves stay where they are in the world when the quad moves (hot air is left behind by a moving gun).
                float4x4 m = GetObjectToWorldMatrix();
                float3 originAbs = GetAbsolutePositionWS(float3(m[0].w, m[1].w, m[2].w));
                float width = max(length(float3(m[0].x, m[1].x, m[2].x)), 1e-4);
                float2 seed = float2(originAbs.x + originAbs.z, originAbs.y) * (_Cells / width);
                o.seed = frac(seed / 64.0) * 64.0;
                o.positionRWS = positionRWS;
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv;
                float2 c = uv * 2.0 - 1.0;

                // Zero at every edge of the quad, so the quad is never seen.
                float radial = saturate(1.0 - dot(c, c));
                radial *= radial;
                float halfWidth = lerp(0.3, 1.0, uv.y); // narrow over the heat source, wider as the air rises
                float side = saturate(1.0 - abs(c.x) / halfWidth);
                side = side * side * (3.0 - 2.0 * side);
                float plume = side * smoothstep(0.0, 0.14, uv.y) * (1.0 - smoothstep(0.3, 1.0, uv.y));
                float s = _Strength * i.fade * lerp(plume, radial, _Radial);
                clip(s - 0.002);
                if (_WorldField > 0.5) return WorldWaves(i, s);

                float2 p = float2(uv.x * _Cells, (uv.y * 1.6 - _Time.y * _Rise) * _Cells) + i.seed;
                float nx = (VNoise(p) - 0.5 + 0.5 * (VNoise(p * 2.13 + 7.7) - 0.5)) * 1.333;
                float ny = VNoise(p * 1.31 + 19.4) - 0.5;

                // Pixels across the quad's width: the bend is a share of that, so it is the same share of the plume from near
                // and from far.
                float pxPerU = 1.0 / max(length(float2(ddx(uv.x), ddy(uv.x))), 1e-6);
                float bend = min(_Bend * pxPerU, _MaxBendPx) * s;
                return float4(nx * bend, ny * 0.8 * bend, 1.0, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
