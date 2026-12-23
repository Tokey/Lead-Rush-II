// LR2 B234: the glass of a reflex sight (red dot, holographic sight). It is drawn on a pane that LR2ScopeBuilder cuts to
// the outline of the sight's opening, so it fills the opening exactly (user 12-15: "it should perfectly cover the entire
// opening. not a boxy bg": the first version drew the tint on the small square that carries the aiming mark).
// Two passes, both drawn by HDRP's transparent pass, "ForwardOnly" before "Forward" (the order of the names in
// HDRenderPipeline.m_TransparentNoBackfaceNames):
//   1. the tint: what is behind the pane is multiplied by it. A filter, so it works the same in a dark room and in
//      sunlight. A little more of it at a slant, toward the top of the pane and at the rim.
//   2. the reflection: a little light added, next to none when the pane is looked through straight (aiming) and more at
//      a slant (gun at the hip), brighter where the mirrored direction points at the sky.
// 12-22 (user: "the rds and holo, when not ads, insted of making them look yello, make them look purple/blusih iridecent optics
// type"): _Film is the coating of real optics, a film some 100 nm thin. Light mirrored at its front and at its back adds up or
// cancels by its wavelength and by the length of the way through the film, so the glass shines blue to violet and turns to
// pink where it is seen at a slant. LR2SightMirror gives it at the hip and takes it away while the sight is raised.
// Mesh: uv = position in the opening (0..1 across its width and height), uv2.x = 1 at the middle of the opening and 0 at
// its rim.
Shader "LR2/SightGlass"
{
    Properties
    {
        _Tint ("Share of each colour let through; alpha = how much of the tint (0 = clear)", Color) = (0.985, 0.97, 0.9, 1)
        [HDR] _Sheen ("Colour of the reflection; alpha = how much (0 = none)", Color) = (0.03, 0.034, 0.04, 1)
        _EdgeDark ("Darker toward the rim (0 = even)", Range(0, 1)) = 0.12
        _EdgeWidth ("Width of the darker rim, as a share of the way to the middle", Range(0.02, 1)) = 0.16
        _Film ("Light of the thin coating, blue to violet to pink (0 = none)", Range(0, 0.5)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent+18" "IgnoreProjector"="True" "PreviewType"="Plane" }

        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_instancing

        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
        #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            float4 _Sheen;
            float _EdgeDark;
            float _EdgeWidth;
            float _Film;
        CBUFFER_END

        struct Attributes
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            float2 uv2 : TEXCOORD1;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float inward : TEXCOORD1;
            float3 positionRWS : TEXCOORD2;
            float3 normalWS : TEXCOORD3;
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

        // Soft, large smudges, fixed to the pane. 0..1.
        float Smudge(float2 uv)
        {
            return VNoise(uv * 4.0 + 3.7) * 0.6 + VNoise(uv * 9.0 + 1.3) * 0.4;
        }

        // What a thin film mirrors of each colour. nd = thickness times refractive index in nanometres, c = cosine inside the film.
        float3 ThinFilm(float nd, float c)
        {
            float3 way = 12.566371 * nd * c / float3(650.0, 532.0, 450.0);
            return 0.5 - 0.5 * cos(way);
        }

        Varyings Vert(Attributes input)
        {
            Varyings o;
            UNITY_SETUP_INSTANCE_ID(input);
            float3 positionRWS = TransformObjectToWorld(input.positionOS);
            o.positionCS = TransformWorldToHClip(positionRWS);
            o.positionRWS = positionRWS;
            o.normalWS = TransformObjectToWorldNormal(input.normalOS);
            o.uv = input.uv;
            o.inward = input.uv2.x;
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "Tint"
            Tags { "LightMode" = "ForwardOnly" }
            Blend DstColor Zero, Zero One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragTint

            float4 FragTint(Varyings i) : SV_Target
            {
                float3 v = normalize(-i.positionRWS); // positions are camera-relative in HDRP
                float cosView = abs(dot(v, normalize(i.normalWS)));
                float amount = _Tint.a * (0.9 + 0.2 * saturate(i.uv.y)) * (0.9 + 0.2 * Smudge(i.uv)) / max(cosView, 0.35);
                float3 t = pow(max(_Tint.rgb, 1e-3), amount);
                float rim = 1.0 - saturate(i.inward / max(_EdgeWidth, 1e-3));
                t *= 1.0 - _EdgeDark * rim * rim;
                return float4(t, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Sheen"
            Tags { "LightMode" = "Forward" }
            Blend One One, Zero One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragSheen

            float4 FragSheen(Varyings i) : SV_Target
            {
                float3 v = normalize(-i.positionRWS);
                float3 n = normalize(i.normalWS);
                float nv = dot(v, n);
                n = nv < 0.0 ? -n : n;
                // What the glass mirrors: the sky when the mirrored direction points up, the darker ground when it points down.
                float3 r = reflect(-v, n);
                float sky = saturate(r.y * 0.5 + 0.5);
                // Next to no reflection when looked through straight, much more at a slant.
                float slant = 1.0 - abs(nv);
                float amount = 0.08 + 1.92 * slant * slant * slant;
                float3 sheen = _Sheen.rgb * (_Sheen.a * lerp(0.35, 1.0, sky) * amount * (0.7 + 0.6 * Smudge(i.uv)));
                // the coating: thicker toward the bottom of the pane, uneven by a few nanometres; the eye sees the change as the gun moves
                float inside = sqrt(1.0 - (1.0 - nv * nv) * 0.52);      // 1 / 1.38 squared, magnesium fluoride
                float nd = 312.0 - 28.0 * (i.uv.y - 0.5) + 14.0 * (i.uv.x - 0.5) + 10.0 * (Smudge(i.uv * 0.6) - 0.5);
                float3 film = ThinFilm(nd, inside);     // 275 nm of way: purple, 290: violet, 305: blue
                film *= film / max(max(film.r, max(film.g, film.b)), 1e-3);     // several layers, as real coatings have: purer colours, less veil
                float rim = 1.0 - saturate(i.inward / 0.5);
                sheen += film * (_Film * lerp(0.45, 1.0, sky) * (0.30 + 1.6 * slant) * (1.0 + 0.6 * rim * rim));
                return float4(sheen, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
