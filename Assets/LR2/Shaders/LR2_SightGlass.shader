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
// 12-22 21:00 (user, with a picture of the front lens of a real scope: "the optics should look like this. the glare. current glare
// looks cheap.. you need to do some shared stuff i think. its not just reflection..."): a flat pane with one colour over it looks
// like foil. The glass is now worked out as a lens in a tube (_Coat, _Film; at the hip only):
//   - it is bulged, so it mirrors a wide, bent picture of the place: the sky above a horizon, the place itself (the blurred
//     picture behind the glass, turned round) below it;
//   - the coating colours that mirror light and nothing else; its colour runs from teal over blue to violet with the angle at
//     every point of the bulge, not only with the angle of the whole pane;
//   - the back of the lens mirrors a second time, upside down, fainter and greener, and moves against the first;
//   - the light the coating mirrors is missing behind the glass, and the wall of the tube shades the side turned away;
//   - two thin rings, the ground edge of the glass and the holder behind it, catch the light on a part of their way.
// "while making it bringhter on ads, increase the contrast of the view too. lil bit.. so tthat its apparent that we are looking
// through the sight": _Contrast (raised only) lets through a little more of the bright parts of the view and less of the dark.
// 12-26: on the round lens of a magnifying scope this read as an even blue-teal disc: one film thickness seen almost straight
// on gives one colour. _Lens (the scopes' lens only, LR2ScopeView) replaces the two thin films by the look of a real coated
// objective: purple in the middle turning green as the surface turns away, a dim patch of the real sky where the bulge mirrors
// it, and dark toward the rim. It is scaled by _Film and _Coat like the rest, which are 0 while the sight is raised.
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
        _Film ("How much the coated lens mirrors (0 = none)", Range(0, 2)) = 0
        _Coat ("Lens in a tube: missing light and shade behind the glass (0 = none)", Range(0, 1)) = 0
        _Contrast ("Contrast added to the view through the glass (0 = none)", Range(0, 1)) = 0
        _Lens ("Coated scope lens: purple to green, sky, dark rim (0 = the reflex sights' look)", Range(0, 1)) = 0
        _Round ("Shape of the opening: 2 = round, 6 = nearly a rectangle", Range(2, 8)) = 2
    }

    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent+18" "IgnoreProjector"="True" "PreviewType"="Plane" }

        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_instancing

        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            float4 _Sheen;
            float _EdgeDark;
            float _EdgeWidth;
            float _Film;
            float _Coat;
            float _Contrast;
            float _Round;
            float _Lens;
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

        // 0 in the middle of the opening, 1 at its rim. p = -1..1 across the opening.
        float Way(float2 p)
        {
            float e = max(_Round, 2.0);
            p = abs(p) + 1e-4;
            return pow(pow(p.x, e) + pow(p.y, e), 1.0 / e);
        }

        // The slant of the view along the two axes of the pane: a thing a depth d behind the glass is seen shifted by d times this.
        float2 Shift(float3 v, float3 n, out float3 t, out float3 b)
        {
            t = TransformObjectToWorldDir(float3(1.0, 0.0, 0.0));
            b = TransformObjectToWorldDir(float3(0.0, 1.0, 0.0));
            return float2(dot(v, t), dot(v, b)) / max(abs(dot(v, n)), 0.35);
        }

        // Average brightness of the picture, for what has to fit the light of the place.
        float SceneLight()
        {
            return Luminance(SampleCameraColor(float2(0.5, 0.5), 7.0));
        }

        // What the bent glass mirrors toward r. The sky is held to a few times the light of the picture: under a roof it is not there.
        float3 Mirrored(float3 r, float2 screen, float2 p, float light)
        {
            float3 sky = SampleSkyTexture(r, 2.5, 0).rgb * GetCurrentExposureMultiplier();
            sky *= min(1.0, 1.9 * light / max(Luminance(sky), 1e-5));
            float3 place = SampleCameraColor(saturate(float2(1.0 - screen.x, screen.y) - 0.22 * p), 4.0);
            return lerp(place, max(sky, place), smoothstep(-0.05, 0.16, r.y));
        }

        // The colour a multi-coated objective mirrors: violet seen straight, over blue to a dull teal as the glass turns away.
        float3 LensCoating(float turned)
        {
            float3 purple = float3(0.50, 0.17, 0.62), blue = float3(0.17, 0.20, 0.60), green = float3(0.10, 0.34, 0.44);
            return turned < 0.5 ? lerp(purple, blue, smoothstep(0.0, 0.5, turned)) : lerp(blue, green, smoothstep(0.5, 1.0, turned));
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
                float2 p = i.uv * 2.0 - 1.0;
                if (_Coat > 0.001)
                {
                    float3 tx, ty;
                    float2 shift = Shift(v, normalize(i.normalWS), tx, ty);
                    float tube = smoothstep(1.02, 0.70, Way(p - 0.30 * shift));
                    t *= lerp(1.0, float3(0.50, 0.46, 0.54) * lerp(0.22, 1.0, tube), _Coat);
                    t *= 1.0 - 0.65 * _Lens * _Coat * smoothstep(0.45, 1.0, Way(p));
                }
                if (_Contrast > 0.001)
                {
                    float here = Luminance(SampleCameraColor(i.positionCS.xy * _ScreenSize.zw, 0.0));
                    float middle = 0.6 * SceneLight();
                    if (middle > 1e-5) t *= clamp(pow(max(here, 1e-5) / middle, _Contrast), 1.0 - 0.9 * _Contrast, 1.0 + 1.4 * _Contrast);
                }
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
                if (_Film > 0.001)
                {
                    float2 p = i.uv * 2.0 - 1.0;
                    float2 screen = i.positionCS.xy * _ScreenSize.zw;
                    float3 tx, ty;
                    float2 shift = Shift(v, n, tx, ty);
                    float light = SceneLight();
                    float uneven = Smudge(i.uv * 0.6) - 0.5;

                    // front of the lens, bulged toward the eye
                    float3 nf = normalize(n + 0.42 * (tx * p.x + ty * p.y));
                    float cf = saturate(dot(v, nf));
                    float3 coat = ThinFilm(338.0 - 10.0 * p.y + 10.0 * uneven, sqrt(1.0 - (1.0 - cf * cf) * 0.52)); // 1 / 1.38 squared, magnesium fluoride
                    coat *= coat / max(max(coat.r, max(coat.g, coat.b)), 1e-3);     // several layers, as real coatings have: purer colours
                    float grazing = pow(1.0 - cf, 4.0);
                    float3 glass = Mirrored(reflect(-v, nf), screen, p, light) * (coat * 0.54 + grazing);

                    // back of the lens: hollow as seen from here, so its picture is upside down; it lies deeper and is cut off by the holder
                    float2 q = p - 0.22 * shift;
                    float way = Way(q);
                    float3 nb = normalize(n - 0.75 * (tx * q.x + ty * q.y));
                    float cb = saturate(dot(v, nb));
                    float3 back = ThinFilm(384.0 + 12.0 * uneven, sqrt(1.0 - (1.0 - cb * cb) * 0.52));
                    back *= back / max(max(back.r, max(back.g, back.b)), 1e-3);
                    float held = smoothstep(0.86, 0.80, way);
                    glass += Mirrored(reflect(-v, nb), screen, -q, light) * back * (0.30 * held);

                    // the rings: fine lines, lit on the side of the light from above and, faintly, on the far side
                    float2 d = normalize(p + 1e-4);
                    float lit = pow(saturate(dot(d, normalize(float2(-0.55, 0.83)))), 3.0) + 0.35 * pow(saturate(dot(d, normalize(float2(0.7, -0.7)))), 6.0);
                    float edge = Way(p - 0.03 * shift);
                    float fine = max(fwidth(edge), 0.008), fineBack = max(fwidth(way), 0.006);
                    float ring = exp(-pow((edge - 0.945) / (1.6 * fine), 2.0));
                    float ringBack = exp(-pow((way - 0.80) / (1.3 * fineBack), 2.0));
                    if (_Lens > 0.001)
                    {
                        // how far the bulge is turned here: its own curve, the slant of the whole lens, and a little of its unevenness
                        float turned = saturate((1.0 - cf) * 10.0 + (1.0 - abs(nv)) * 1.4 + 0.10 * p.y + 0.10 * uneven - 0.04);
                        float3 tone = LensCoating(turned);
                        float3 up = reflect(-v, nf);
                        float3 above = SampleSkyTexture(up, 1.0, 0).rgb * GetCurrentExposureMultiplier();
                        above *= min(1.0, 1.9 * light / max(Luminance(above), 1e-5));   // under a roof the sky is not there
                        float3 lens = Mirrored(up, screen, p, light) * (tone * 0.46 + grazing);
                        lens += above * smoothstep(0.02, 0.45, up.y) * lerp(tone, 1.0, 0.15) * 0.27;
                        lens += Mirrored(reflect(-v, nb), screen, -q, light) * LensCoating(saturate(1.0 - turned)) * (0.15 * held);
                        lens += light * tone * 0.10;                                    // never quite black, also in a storm
                        lens *= 1.0 - 0.70 * smoothstep(0.48, 1.0, Way(p));
                        glass = lerp(glass, lens, _Lens);
                    }
                    glass += light * (ring * lit * float3(0.85, 0.95, 1.10) + ringBack * (0.12 + 0.55 * lit) * (0.35 + back));

                    sheen += glass * (_Film * (0.92 + 0.16 * Smudge(i.uv)));
                }
                return float4(sheen, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
