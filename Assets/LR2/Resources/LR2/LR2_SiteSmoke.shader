// 12-23: the black smoke of the burning rubble, thin smoke of burning clothes, steam when rain falls into the fire. Each puff is a card that
// plays 64 pictures of an own simulation of a rolling cloud (R, G, B = light from the right, from above, from the front, A = density, as
// LR2/ParticleLit). The oldest puff is drawn first: slot k always holds the puffs of one age, so nothing has to be sorted. Lit by the sun,
// the sky and, from below, by the fire itself.
// Round 2 (12-23): the column was a row of balls, because a round card of half a metre left the fire every 1.6 m. Now each card is a piece of the
// way the smoke has gone: as long as the way to its neighbours, turned along it, and torn by one pattern that belongs to the moment the smoke left the
// fire, so it runs on from card to card.
// Rain (LR2FireKit.Soak): steam (kind 2) puffs off hot things at the first drops and goes on as uneven pale wisps; the black column turns
// grey-white, thicker and lower. Under a roof hardly any of this.
Shader "LR2/SiteSmoke"
{
    Properties
    {
        _PuffTex ("Rolling cloud", 2D) = "black" {}
        _Amount ("How much", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent+10" "IgnoreProjector"="True" }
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
            #include "Assets/LR2/Shaders/LR2_BulletCarve.hlsl"

            TEXTURE2D(_PuffTex); SAMPLER(sampler_PuffTex);
            CBUFFER_START(UnityPerMaterial)
                float _Amount;
            CBUFFER_END
            float4 _LR2Bones[8];
            float4 _LR2SunDir, _LR2SunColor, _LR2Ambient;       // LR2ParticleLightSync
            float4 _LR2FlashPos, _LR2FlashColor;
            float4 _LR2FireLamp;        // x = candela of the fire now, y = of the first moment of a pop

            struct Attributes
            {
                float3 at : POSITION;       // where the smoke leaves the fire
                float4 corner : TEXCOORD0;  // x, y -1..1, slot, slots
                float4 size : TEXCOORD1;    // radius at first in metres, life in seconds, speed at first in m/s, density
                float4 more : TEXCOORD2;    // seed, kind: 0 the column, 1 clothes, 2 steam; bone; height of the source of light above it
                float4 rain : TEXCOORD3;    // which fire of its object
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float4 book : TEXCOORD1;    // picture, next, density, kind
                nointerpolation float3 sun : TEXCOORD2;
                nointerpolation float4 fire : TEXCOORD3;    // direction to the fire in view space, light that arrives
                nointerpolation float4 flash : TEXCOORD4;
                float3 eye : TEXCOORD5;                     // depth, how much of it is seen past dust in front of it, how pale the rain makes it
                nointerpolation float4 more : TEXCOORD6;    // mirror, radius, length of the card / its width, seed
                nointerpolation float4 way : TEXCOORD7;     // when this smoke left the fire, seconds of the way in half a card, age, share of its life
                float3 posWS : TEXCOORD8;
            };

            /// Where smoke of this age is. It hangs on the age and on the moment the smoke left the fire, never on the card, so the way has no jumps.
            float3 Place(float3 from, float age, float4 size, float seed, float kind)
            {
                float life = size.y, slow = life * 0.75;
                bool clothes = kind > 0.5 && kind < 1.5;
                float rise = clothes ? size.z * slow * (1.0 - exp(-age / slow)) : size.z * age / (1.0 + age / (0.9 * life));
                // each column has its own pace and reach, so that no two make the same shape
                float k = SfHash1(seed * 131.7), m = SfHash1(seed * 73.1);
                // the wind is a slow lean: nothing at the fire, more higher up, a few degrees off for each column
                float turn = (k - 0.5) * 0.35, ca = cos(turn), sa = sin(turn);
                float2 drift = SfDrift(age);
                float2 wind = float2(drift.x * ca - drift.y * sa, drift.x * sa + drift.y * ca) * smoothstep(0.35, 4.8, rise) * (clothes ? 0.5 : 0.75);
                // the gas carries its bends up with it (born) and they change a little on the way (age): wide wanders and smaller eddies on them.
                // Both are slow against the time between two cards (under a second), else the cards jump past each other.
                float born = _LR2FireTime.x - age;
                float2 wander = float2(SfNoise1(born * (0.24 + 0.14 * k) + age * 0.05 + seed * 91.0), SfNoise1(born * (0.22 + 0.14 * m) + age * 0.04 + seed * 57.0 + 300.0)) - 0.5;
                float2 eddy = float2(SfNoise1(born * (0.50 + 0.20 * m) + age * 0.06 + seed * 43.0 + 110.0), SfNoise1(born * (0.46 + 0.20 * k) + age * 0.05 + seed * 79.0 + 520.0)) - 0.5;
                // wanders widen with the height; eddies are felt low down and grow slower (thin smoke of clothes: hardly any)
                float2 spread = wander * ((0.55 + 0.30 * m) * rise) + eddy * ((0.9 + 0.5 * k) * sqrt(rise) * smoothstep(0.0, 1.5, rise) * (clothes ? 0.25 : 1.0));
                return from + float3(wind.x + spread.x, rise, wind.y + spread.y);
            }

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                float n = v.corner.w, life = v.size.y, kind = v.more.y, beat = _LR2FireTime.x * n / life, f = frac(beat);
                float slot = n - 1.0 - v.corner.z;                      // the oldest first
                bool column = kind < 0.5 || kind > 1.5;
                // the cards of a column lie closer together at the fire, where it bends most
                float part = (slot + f) / n, age = life * (column ? part * sqrt(part) : part), u = age / life;
                float id = floor(beat) - slot + v.more.x * 977.0;       // which puff it is, the same all its life
                float r1 = SfHash2(float2(id, 1.0)), r2 = SfHash2(float2(id, 2.0)), r3 = SfHash2(float2(id, 3.0)), r4 = SfHash2(float2(id, 4.0));

                float3 from = TransformObjectToWorld(v.at);
                float dense = v.size.w * _Amount;
                float open = SfOpen(v.rain.x), wet = SfWet(open), steam = _LR2FireWet.z * lerp(0.18, 1.0, open);
                float4 size = v.size;
                if (kind < 0.5) size.z *= 1.0 - 0.38 * wet;      // a beaten fire throws its smoke less high
                if (kind > 0.5 && kind < 1.5) { float4 b = _LR2Bones[(int)v.more.z]; from = GetCameraRelativePositionWS(b.xyz) + v.at; dense *= b.w; }
                if (kind > 1.5)
                {
                    // the first drops on hot things: thick puffs (embers not yet cold), then less. Never a row: most puffs are nearly
                    // nothing and each leaves from its own spot
                    float burst = saturate(_LR2FireWet.z - _LR2FireWet.x) * open * saturate(_LR2FireTime.y * 2.5);
                    dense *= (steam * 0.75 + burst * 1.6) * (0.12 + 2.0 * smoothstep(0.3, 0.9, r1));
                    from.xz += (float2(r2, r3) - 0.5) * (2.2 * v.size.x);
                }
                if (kind < 0.5) dense *= 1.0 + 0.35 * steam;
                else if (kind < 1.5) dense *= 1.0 + 0.6 * steam;
                // fire breathes: some puffs are thick and black, some are nearly nothing
                if (kind < 0.5) dense *= 0.80 + 0.35 * r4;

                // hot air is fast at first and slows down as it mixes with the air around it
                // the column leaves the tip of the flame, and the flame leans (more.w: 0.45 of its height under the start)
                if (kind < 0.5 && v.more.w < 0.0) from.xz += _LR2FireDrift[1].xz / max(length(_LR2FireDrift[1].xz), 1e-4) * (SfLean(_LR2FireTime.z, v.size.x * 2.0) * -1.6 * v.more.w);
                float step = life / n * (column ? 1.5 * sqrt(max(part, 0.25 / n)) : 1.0), before = min(step * 0.5, age);
                float3 p = Place(from, age, size, v.more.x, kind), next = Place(from, age + step * 0.5, size, v.more.x, kind), last = Place(from, age - before, size, v.more.x, kind);
                float3 gone = p - from;
                float radius = v.size.x * (column ? 1.0 : 0.8 + 0.4 * r3) + (kind < 0.5 ? 0.18 : 0.22) * gone.y + length(gone.xz) * 0.045;
                // bulges and necks that rise with the gas: the column breaks up in its own way
                if (column) radius *= lerp(0.62, 1.0, saturate(age / 1.1)) * (0.78 + 0.44 * SfNoise1((_LR2FireTime.x - age) * 0.55 + v.more.x * 131.0));

                if (kind < 0.5) radius *= 1.0 + 0.18 * wet;
                float thin = kind < 0.5 ? pow(saturate(v.size.x / radius * 1.9), 0.75) : saturate(v.size.x * 1.6 / radius);
                dense *= thin * (column ? 1.0 : smoothstep(0.0, 0.12, u)) * (1.0 - smoothstep(0.45, 1.0, u));
                if (kind > 1.5) dense /= 1.0 + 1.1 * dense;      // steam is never solid: a full card shows its torn holes as hard black specks
                if (dense < 0.004) { o.positionCS = float4(2, 2, 2, 1); return o; }

                float3 view = normalize(p), right = normalize(cross(float3(0, 1, 0), view) + float3(1e-4, 0, 0)), up = cross(view, right);
                float half_ = radius, secs = 0.0;
                if (column)
                {
                    float3 way = next - last;
                    way -= view * dot(way, view);
                    float far = length(way);
                    up = normalize(way + up * (0.3 * radius));
                    right = cross(up, view);
                    half_ = radius * 0.6 + far * 1.15;
                    secs = min(half_ * (step * 0.5 + before) / max(far, 1e-3), 4.0 * step);
                }
                float3 q = p + right * (v.corner.x * radius) + up * (v.corner.y * half_);
                o.way = float4(_LR2FireTime.x - age, secs, age, u);
                o.positionCS = TransformWorldToHClip(q);
                o.posWS = GetAbsolutePositionWS(q);
                o.eye = float3(EyeOf(q), LR2DustFront(GetAbsolutePositionWS(GetCurrentViewPosition()), o.posWS), steam);
                o.uv = v.corner.xy * 0.5 + 0.5;
                // the cloud turns once over in its life; a mirrored card is lit from the mirrored side (Frag)
                float picture = min(u * (kind < 0.5 ? 1.15 : 0.9) * 62.0 + r4 * 8.0, 62.9);
                o.book = float4(floor(picture), frac(picture), dense, kind);
                o.more = float4(r2 < 0.5 ? -1.0 : 1.0, radius, half_ / radius, v.more.x * 61.0);
                // light in the frame of the card, which is turned
                float3x3 card = float3x3(right, up, -view);
                o.sun = mul(card, _LR2SunDir.xyz);
                if (_LR2FireLamp.x > 0.0)
                {
                    float3 to = from + float3(0, v.more.w, 0) - p;
                    float d2 = dot(to, to);
                    o.fire = float4(mul(card, normalize(to + float3(0, -0.02, 0))), _LR2FireLamp.x / (d2 + 1.2 + radius * radius * 0.4));
                }
                if (_LR2FlashPos.w > 0.0)
                {
                    float3 to = GetCameraRelativePositionWS(_LR2FlashPos.xyz) - p;
                    float d2 = max(dot(to, to), 0.25), w2 = _LR2FlashPos.w * _LR2FlashPos.w, win = saturate(1.0 - d2 * d2 / (w2 * w2));
                    o.flash = float4(mul(card, normalize(to)), win * win / d2);
                }
                return o;
            }

            float2 Cell(float2 uv, float n)
            {
                uv = clamp(uv, 0.006, 0.994);
                float c = fmod(n, 8.0), r = floor(n / 8.0);
                return (float2(c, 7.0 - r) + uv) * 0.125;
            }

            /// Share of the light from this side that the cloud sends to the eye.
            float From(float3 l, float3 pos)
            {
                float3 w = abs(l);
                w /= max(w.x + w.y + w.z, 1e-4);
                float3 neg = saturate(1.1 - pos);
                return dot(w, float3(l.x >= 0.0 ? pos.x : neg.x, l.y >= 0.0 ? pos.y : neg.y, l.z >= 0.0 ? pos.z : neg.z));
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv, q = i.uv * 2.0 - 1.0;
                float shape = 1.0, folds = 1.0;
                float n = 0.5;
                if (i.book.w < 0.5 || i.book.w > 1.5)
                {
                    // seconds since the smoke here left the fire: the same number in both cards that overlap here
                    float off = q.y * i.way.y, age = i.way.z + off, born = i.way.x - off;
                    // fast thin smoke at the fire is torn finer than the slow wide cloud above
                    float young = 1.0 - smoothstep(0.4, 3.2, age);
                    n = 0.92 * (SfNoise2(float2(q.x * 1.5 + i.more.w, born * 1.4)) * (0.70 - 0.70 * young)
                            + SfNoise2(float2(q.x * 2.4 + age * 0.3 + i.more.w * 3.0, born * 4.1)) * (0.26 + 0.34 * young)
                            + SfNoise2(float2(q.x * 5.5 - age * 0.5 + i.more.w * 5.0, born * 9.7)) * (0.04 + 0.36 * young)) + 0.16 * (SfNoise2(float2(q.x * 11.0 + age * 0.8 + i.more.w, born * 15.0)) - 0.25);      // the last: fine fuzz at the edges
                    // the edge is torn, holes open with age, the ends of the card run out into the neighbours
                    float body = smoothstep(0.0, 0.40, 1.0 - abs(q.x) - 0.95 * (n - 0.22)), holes = lerp(1.0, smoothstep(0.24, 0.58, n), saturate(0.35 + 1.1 * i.way.w) * (i.book.w > 1.5 ? 0.55 : 1.0));
                    folds = 0.35 + 1.3 * n;
                    float end = 1.0 - q.y * q.y;
                    shape = body * holes * end * end * smoothstep(0.0, 0.45, age);
                    // the middle of the rolling cloud, for its light and its folds
                    uv = 0.5 + q * float2(0.42, 0.42 * min(i.more.z, 1.15));
                }
                if (i.more.x < 0.0) uv.x = 1.0 - uv.x;
                float2 dx = ddx(uv) * 0.125, dy = ddy(uv) * 0.125;
                float4 tex = lerp(SAMPLE_TEXTURE2D_GRAD(_PuffTex, sampler_PuffTex, Cell(uv, i.book.x), dx, dy),
                                  SAMPLE_TEXTURE2D_GRAD(_PuffTex, sampler_PuffTex, Cell(uv, i.book.x + 1.0), dx, dy), i.book.y);      // even pace: no motion book here
                float a = i.book.w > 0.5 && i.book.w < 1.5 ? saturate(tex.a * i.book.z) : 1.0 - exp(-3.0 * tex.a * i.book.z * shape);
                a *= saturate((SceneEye(i.positionCS.xy) - i.eye.x) / (0.35 * i.more.y + 0.02)) * saturate((i.eye.x - 0.2) / (0.25 + 0.3 * i.more.y));
                [branch] if (_LR2SmokeShotCount > 0 && a > 0.004)
                {
                    float2 carve = LR2SmokeBulletCarve(i.posWS, saturate(n));
                    a = saturate(a * carve.x * carve.y);
                    folds *= lerp(1.0, 1.40, saturate(carve.y - 1.0));
                }
                clip(a - 0.004);
                if (i.more.x < 0.0) tex.r = saturate(1.1 - tex.r);

                float over = saturate(_LR2SunDir.y * 4.0 + 0.5);
                float3 light = _LR2SunColor.rgb * (From(i.sun, tex.rgb) * _LR2SunDir.w * over) + _LR2Ambient.rgb * (0.55 + 0.45 * tex.g);
                light += float3(1.0, 0.42, 0.13) * (i.fire.w * (0.22 + 0.78 * From(i.fire.xyz, tex.rgb)));
                if (i.flash.w > 0.0) light += _LR2FlashColor.rgb * (i.flash.w * (0.35 + 0.65 * From(i.flash.xyz, tex.rgb)));
                float3 albedo = i.book.w < 0.5 ? lerp(float3(0.026, 0.024, 0.023), float3(0.075, 0.073, 0.071), saturate(i.more.y / 3.6)) : i.book.w < 1.5 ? float3(0.38, 0.38, 0.39) : float3(0.42, 0.43, 0.45);
                // steam in the black smoke: grey-white while it rains
                if (i.book.w < 0.5) albedo = lerp(albedo, float3(0.24, 0.245, 0.255), 0.9 * i.eye.z);
                else if (i.book.w < 1.5) albedo = lerp(albedo, float3(0.46, 0.47, 0.49), i.eye.z);
                float3 c = albedo * light * (GetCurrentExposureMultiplier() / 3.14159265);
                return float4(c * (a * folds), a) * i.eye.y;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
