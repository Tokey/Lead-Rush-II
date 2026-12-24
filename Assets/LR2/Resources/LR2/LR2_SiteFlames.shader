// 12-23: flames of the burning rubble, of the burning barrels and of clothes (LR2FlameCards). Every flame is a card that turns about the
// vertical and plays 64 pictures of an own simulation of burning gas (fuel, heat, soot; Docs/TOOLING.md). The pictures hold three things, not a
// colour: R = root of the light, G = heat / 2, B = how much the soot hides what is behind it. The colour comes from the heat (black body), so
// the core is pale yellow, the edges are orange and the last tips are red. Between two pictures the gas moves along (second book), so about 30
// pictures a second look like a film. That holds only while _Moves fits the books: too long a way and every picture jumps ahead and back. The
// numbers are the ones that bring one picture closest to the next (the shapes move slower than the gas the second book was made from). Leans
// with the wind (30 degrees at most, then it shakes instead), blue only at the foot where fuel burns.
// Rain (LR2FireKit.Soak, only under the open sky): the low flames go out one after another, the tall ones stand at about half, flicker
// harder, turn redder and break up.
// Round 2: waves that rise through the picture, so no flame shows the same shape again.
Shader "LR2/SiteFlames"
{
    Properties
    {
        _BigTex ("Tall fire: light, heat, cover", 2D) = "black" {}
        _BigMove ("Its motion", 2D) = "gray" {}
        _LowTex ("Low flames: light, heat, cover", 2D) = "black" {}
        _LowMove ("Their motion", 2D) = "gray" {}
        _Moves ("Motion 1 = share of the card a picture (tall xy, low zw)", Vector) = (0.035, 0.070, 0.015, 0.060)
        _Light ("Brightness", Range(0, 4)) = 1
        _Amount ("How strong it burns", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent+20" "IgnoreProjector"="True" }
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
            #include "Assets/LR2/Shaders/LR2_SiteFire.hlsl"
            #include "Assets/LR2/Shaders/LR2_DustFront.hlsl"

            TEXTURE2D(_BigTex); TEXTURE2D(_BigMove); TEXTURE2D(_LowTex); TEXTURE2D(_LowMove);
            SAMPLER(sampler_BigTex); SAMPLER(sampler_BigMove);

            CBUFFER_START(UnityPerMaterial)
                float4 _Moves;
                float _Light;
                float _Amount;
            CBUFFER_END
            float4 _LR2Bones[8];    // burning clothes: xyz = where (world), w = how strong
            float4 _LR2Pop;         // a pop in the fire: xyz = where (object space), w = seconds since then, under 0 = none

            struct Attributes
            {
                float3 at : POSITION;       // the foot of the flame
                float4 corner : TEXCOORD0;  // x -1..1, y 0..1, seed, kind: 0 low flames in a row, 1 tall fire, 2 burning fuel, 3 clothes
                float4 size : TEXCOORD1;    // width and height of the card in metres, picture it starts with, strength
                float4 more : TEXCOORD2;    // direction of the row (x, z), bone, how much of the wind it gets
                float4 rain : TEXCOORD3;    // which fire of its object, 1 = never goes out, the rain it goes out at (low flames)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float4 book : TEXCOORD1;    // picture, how far to the next, kind, strength
                float front : TEXCOORD3;                    // how much of it is seen past dust in front of it
                float3 eye : TEXCOORD2;                     // depth, depth over which it ends softly at things, seed
                nointerpolation float3 wave : TEXCOORD4;    // how far the waves have risen, how strong they are, height / width of the card
                nointerpolation float wet : TEXCOORD5;      // how far the rain has beaten this flame down
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                float seed = v.corner.z, kind = v.corner.w, t = _LR2FireTime.x, much = _Amount * v.size.w;
                float open = SfOpen(v.rain.x), soak = _LR2FireWet.x * open, wet = SfWet(open);
                float3 foot = TransformObjectToWorld(v.at);
                if (kind > 2.5) { float4 b = _LR2Bones[(int)v.more.z]; foot = GetCameraRelativePositionWS(b.xyz) + v.at; much *= b.w; }

                // each flame has its own slow life: it swells, sinks and now and then goes out in a gap
                float life = SfNoise1(t * (0.30 + 0.22 * seed) + seed * 371.0), fast = SfNoise1(t * 1.7 + seed * 91.0);
                float s = kind > 0.5 && kind < 2.5 ? 0.82 + 0.26 * life + 0.08 * fast : 0.42 + 0.95 * life + 0.15 * fast;
                if (kind < 0.5) s *= smoothstep(0.10, 0.34, life);
                if (_LR2Pop.w >= 0.0 && _LR2Pop.w < 0.7 && kind < 2.5)
                {
                    float d = distance(v.at.xz, _LR2Pop.xz);
                    s *= 1.0 + 0.9 * exp(-_LR2Pop.w * 6.0) * saturate(1.0 - d / 0.7) * (1.0 - wet);      // a jet of gas
                }
                if (kind < 0.5)
                {
                    // each low flame goes out at its own time, and stutters before it does
                    float alive = saturate((v.rain.z - soak - 0.22 * soak * (SfNoise1(t * 3.1 + seed * 173.0) - 0.5)) / 0.14 + 0.5);
                    if (v.rain.y > 0.5) { alive = 1.0; s = max(s, 0.9 * wet); }    // of a fire that hurts: it stays to be seen
                    s *= alive * (1.0 - 0.45 * wet);
                }
                else s *= 1.0 - (kind < 1.5 ? 0.52 : kind < 2.5 ? 0.46 : 0.55) * wet;
                s *= 1.0 + wet * (0.75 * SfNoise1(t * 6.5 + seed * 313.0) - 0.42);      // it flickers harder
                s *= much;
                float wide = v.size.x * (0.80 + 0.20 * s) * (1.0 - 0.12 * wet), high = v.size.y * s;
                if (s < 0.03) { o.positionCS = float4(2, 2, 2, 1); return o; }

                float3 view = normalize(foot + float3(0, high * 0.4, 0));      // from the eye to it (camera relative)
                float3 right = normalize(cross(float3(0, 1, 0), view) + float3(1e-4, 0, 0));
                // from above the card lies back, so it does not become a line
                float3 up = normalize(float3(0, 1, 0) - view * (view.y * 0.65));
                float mirror = 1.0;
                if (kind < 0.5)
                {
                    float along = dot(float2(right.x, right.z), v.more.xy);
                    mirror = along < 0.0 ? -1.0 : 1.0;
                    wide *= lerp(0.42, 1.0, abs(along));
                }
                else mirror = frac(seed * 7.13) < 0.5 ? -1.0 : 1.0;

                // no more of the card than flames ever reach in the pictures: empty pixels cost as much as bright ones
                float x = v.corner.x * (kind > 0.5 && kind < 2.5 ? lerp(0.60, 0.97, saturate(v.corner.y * 2.2 - 0.25)) : 0.86), y = v.corner.y, rise = y * high;
                float lean = SfLean(_LR2FireTime.z * v.more.w, v.size.x * 0.45) * (0.78 + 0.34 * fast);
                float3 p = foot + right * (x * wide * 0.5) + up * (rise * (1.0 - 0.22 * lean * lean));
                p.xz += _LR2FireLean.xz * (lean * rise * smoothstep(0.0, 1.0, y * 1.6 + 0.15));
                p -= view * min(0.06, wide * 0.05);        // a little towards the eye, out of what burns

                float picture = frac((t * 30.0 * (0.90 + 0.22 * frac(seed * 3.7)) * (kind < 0.5 || kind > 2.5 ? 1.15 : 1.0) + v.size.z) / 64.0) * 64.0;
                o.book = float4(floor(picture), frac(picture), kind, saturate(s * 1.6) * (1.0 - 0.15 * wet));
                o.wet = wet;
                o.uv = float2(0.5 + 0.5 * x * mirror, y);
                o.positionCS = TransformWorldToHClip(p);
                o.front = LR2DustFront(GetAbsolutePositionWS(GetCurrentViewPosition()), GetAbsolutePositionWS(p));
                o.eye = float3(EyeOf(p), kind > 0.5 && kind < 1.5 ? 0.24 : kind > 2.5 ? 0.04 : 0.14, seed * 31.0);
                o.wave = float3(t * (2.3 + 2.1 / max(v.size.y, 0.4)) + seed * 57.0, ((kind > 2.5 ? 0.45 : 0.65) + 0.18 * min(_LR2FireTime.z * v.more.w, 6.0)) * (1.0 + 1.1 * wet), v.size.y / v.size.x);
                return o;
            }

            float2 Cell(float2 uv, float n)
            {
                uv = clamp(uv, 0.004, 0.996);
                float c = fmod(n, 8.0), r = floor(n / 8.0);
                return (float2(c, 7.0 - r) + uv) * 0.125;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float n0 = i.book.x, n1 = n0 > 62.5 ? 0.0 : n0 + 1.0, f = i.book.y;     // f drives the way and the blend alike: an even pace
                bool tall = i.book.z > 0.5 && i.book.z < 2.5;
                float2 dx = ddx(i.uv) * 0.125, dy = ddy(i.uv) * 0.125, at = i.uv;
                // waves that rise with the gas, small at the foot: every flame bends in its own way, and wind makes it shake
                float2 w = float2(SfNoise2(float2(at.x * 2.2 + i.eye.z, (at.y - i.wave.x * 0.5) * 2.6 * i.wave.z)), SfNoise2(float2(at.x * 6.0 + i.eye.z * 3.0, (at.y - i.wave.x * 0.62) * 6.5 * i.wave.z))) - 0.5;
                i.uv = saturate(at + float2(w.x * 0.15 + w.y * 0.06, w.y * 0.05) * (i.wave.y * smoothstep(0.02, 0.45, at.y)));
                float3 a, b;
                if (tall)
                {
                    float2 ma = (SAMPLE_TEXTURE2D_LOD(_BigMove, sampler_BigMove, Cell(i.uv, n0), 0).rg * 2.0 - 1.0) * _Moves.xy;
                    float2 mb = (SAMPLE_TEXTURE2D_LOD(_BigMove, sampler_BigMove, Cell(i.uv, n1), 0).rg * 2.0 - 1.0) * _Moves.xy;
                    a = SAMPLE_TEXTURE2D_GRAD(_BigTex, sampler_BigTex, Cell(i.uv - ma * f, n0), dx, dy).rgb;
                    b = SAMPLE_TEXTURE2D_GRAD(_BigTex, sampler_BigTex, Cell(i.uv + mb * (1.0 - f), n1), dx, dy).rgb;
                }
                else
                {
                    float2 ma = (SAMPLE_TEXTURE2D_LOD(_LowMove, sampler_BigMove, Cell(i.uv, n0), 0).rg * 2.0 - 1.0) * _Moves.zw;
                    float2 mb = (SAMPLE_TEXTURE2D_LOD(_LowMove, sampler_BigMove, Cell(i.uv, n1), 0).rg * 2.0 - 1.0) * _Moves.zw;
                    a = SAMPLE_TEXTURE2D_GRAD(_LowTex, sampler_BigTex, Cell(i.uv - ma * f, n0), dx, dy).rgb;
                    b = SAMPLE_TEXTURE2D_GRAD(_LowTex, sampler_BigTex, Cell(i.uv + mb * (1.0 - f), n1), dx, dy).rgb;
                }
                // the two lights are mixed, not their roots, so the flame does not get darker between two pictures
                float light = lerp(a.r * a.r, b.r * b.r, f) * (tall ? 0.62 : 1.0), heat = lerp(a.g, b.g, f) * 2.0, cover = lerp(a.b, b.b, f);
                clip(light + cover - 0.004);
                // the foot fades in along a ragged line: fire comes out of the things, it does not stand on a straight edge
                float ragged = (0.6 * SfNoise1(at.x * 7.0 + i.eye.z) + 0.4 * SfNoise1(at.x * 19.0 + i.eye.z * 3.0)) * (tall ? 0.09 : 0.26);
                float foot = smoothstep(0.0, 1.0, (at.y - ragged) * (tall ? 12.0 : 7.0) + 0.05);
                float soft = saturate((SceneEye(i.positionCS.xy) - i.eye.x) / i.eye.y) * saturate((i.eye.x - 0.12) / 0.25) * i.book.w * foot;
                if (tall) soft *= smoothstep(0.015, 0.10, min(at.x, 1.0 - at.x));     // some pictures of the tall fire reach the side of the card
                // in the rain the flame is torn: holes that rise with the gas
                [branch] if (i.wet > 0.001)
                {
                    float gap = SfNoise2(float2(at.x * 4.5 + i.eye.z * 7.0, (at.y - i.wave.x * 0.55) * 4.5 * i.wave.z));
                    soft *= lerp(1.0, smoothstep(0.24, 0.62, gap), i.wet * smoothstep(0.06, 0.45, at.y));
                }
                // thick hot gas is pale yellow, thin edges and cooling tips are orange to red
                light *= 0.72 + 0.4 * w.y + 0.56 * SfNoise2(float2(at.x * 15.0 + w.x * 5.0 + i.eye.z, (at.y - i.wave.x * 0.7) * 7.0 * i.wave.z));      // fine threads, sharper than the picture
                float3 c = SfGlow(heat * 0.52 + light * 0.75 - 0.12 - 0.4 * i.wet) * (light * (1.5 + 2.1 * light) * (light / (light + 0.05)));
                c *= lerp(float3(1.0, 1.0, 1.0), float3(0.92, 0.72, 0.55), i.wet);      // cooler: red
                // burning fuel is blue at the foot, before there is soot
                if (i.book.z > 1.5 && i.book.z < 2.5)
                {
                    float blue = 1.0 - smoothstep(0.02, 0.13, i.uv.y);
                    c = lerp(c, float3(0.02, 0.14, 0.62) * sqrt(light) * 0.30, blue * 0.92);
                }
                return float4(c * (FireGain() * _Light * soft), cover * soft) * i.front;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
