// B306 (user 12-18: "maybe have water flowing"): water running off the map, placed by LR2RunOff. One still mesh of quads:
// type 0 a drop at an edge (a bead gathers, then falls as a short streak), type 1 the ring where it lands, type 2 a piece of a
// rivulet down a face (a faint dark wet thread with bright beads running down it). Everything moves here from the time; the
// processor only sets _LR2RunOff. Premultiplied blending: the alpha darkens what is behind, the colour adds the light.
// Brightness follows the rain splashes (LR2_RainImpacts.shader): the weather's own brightness of the rain.
Shader "Hidden/LR2/RunOff"
{
    Properties { }

    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            // thin moving shapes: kept out of the temporal smoothing, as the rain splashes are
            Stencil { WriteMask 2 Ref 2 Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            float4 _LR2RunOff;     // x time, y how much runs, z brightness of the rain, w gain

            struct Attributes
            {
                float3 positionOS : POSITION;   // world place (the object stays at the origin)
                float4 uv0 : TEXCOORD0;         // x side -1/1, y 0 top 1 bottom, z phase, w speed
                float4 uv1 : TEXCOORD1;         // x type, y rank, z ground height or rivulet length, w metres down the rivulet
                float4 uv2 : TEXCOORD2;         // rivulet: xyz face normal, w half width
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 q : TEXCOORD0;                  // drop and ring: metres; rivulet: side -1..1, metres down
                float4 a : TEXCOORD1;                  // x type, y size, z length, w life
                float4 b : TEXCOORD2;                  // x alpha, w facing
                nointerpolation float2 seed : TEXCOORD3;   // phase, speed: the hash below would turn the smallest difference into noise
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.positionCS = float4(0.0, 0.0, -2.0, 1.0);          // off: no pixels
                if (v.uv1.y >= _LR2RunOff.y) return o;
                float here = saturate((_LR2RunOff.y - v.uv1.y) * 8.0);     // comes and goes softly
                float type = v.uv1.x, t = _LR2RunOff.x;
                float3 cam = _WorldSpaceCameraPos;
                float3 p = v.positionOS;
                float d = length(p - cam);
                float px = 2.0 * d / (_ScreenSize.y * abs(UNITY_MATRIX_P[1][1]));

                if (type > 1.5)
                {
                    // the two ends of a piece are apart: an end may only be thrown away well past where both ends are unseen,
                    // or the piece is stretched across the screen
                    if (d > 24.0) return o;
                    float seenFrom = saturate((22.0 - d) / 8.0);
                    float facing = dot(v.uv2.xyz, (cam - p) / max(d, 1e-3));
                    o.positionCS = TransformWorldToHClip(GetCameraRelativePositionWS(p));
                    o.q = float2(v.uv0.x, v.uv1.w);
                    o.a = float4(type, v.uv2.w, v.uv1.z, 0.0);
                    o.b = float4(seenFrom * here * smoothstep(0.04, 0.3, facing), 0.0, 0.0, saturate(facing));
                    o.seed = v.uv0.zw;
                    return o;
                }

                float fade = saturate((32.0 - d) / 10.0) * smoothstep(0.4, 0.9, d);
                if (fade <= 0.0) return o;
                float height = max(p.y - v.uv1.z, 0.1);
                float fall = sqrt(height / 4.905);
                float hang = lerp(0.2, 1.3, v.uv0.w);
                float period = fall + hang;
                float tau = frac(t / period + v.uv0.z) * period;
                float2 to = p.xz - cam.xz;
                float2 side = dot(to, to) > 1e-6 ? normalize(float2(-to.y, to.x)) : float2(1.0, 0.0);

                if (type < 0.5)
                {
                    float s = max(tau - hang, 0.0);
                    float y = p.y - 4.905 * s * s;
                    float grow = saturate(tau / hang);
                    float r = 0.0042 * (s > 0.0 ? 1.0 : 0.35 + 0.65 * grow);
                    float len = max(r * 1.6, 9.81 * s * 0.018);       // what the eye sees in a sixtieth of a second
                    float hw = max(r, 0.8 * px);
                    float qx = v.uv0.x * hw, qy = lerp(len + hw, -hw, v.uv0.y);
                    o.positionCS = TransformWorldToHClip(GetCameraRelativePositionWS(float3(p.x + side.x * qx, y + qy, p.z + side.y * qx)));
                    o.q = float2(qx, qy);
                    o.a = float4(0.0, hw, len, 0.0);
                    o.b = float4(fade * here * (s > 0.0 ? 1.0 : grow) * sqrt(r / hw), 0.0, 0.0, 0.0);
                    return o;
                }

                // the ring of the drop that landed at the end of the last cycle
                float life = tau / 0.32;
                if (life >= 1.0 || d > 16.0) return o;
                float R = 0.085 * sqrt(life) + 0.006;
                float ex = R * 1.2;
                float rx = v.uv0.x * ex, rz = (v.uv0.y * 2.0 - 1.0) * ex;
                o.positionCS = TransformWorldToHClip(GetCameraRelativePositionWS(float3(p.x + rx, v.uv1.z, p.z + rz)));
                o.q = float2(rx, rz);
                o.a = float4(1.0, R, 0.0, life);
                o.b = float4(fade * here * saturate((16.0 - d) / 4.0), 0.0, 0.0, 0.0);
                return o;
            }

            float Hash(float n) { return frac(sin(n * 12.9898) * 43758.5453); }

            float4 Frag(Varyings i) : SV_Target
            {
                float light = 0.0, dark = 0.0;
                if (i.a.x > 1.5)
                {
                    // only on a face that is really there: a collision box can stand where nothing is seen (the open legs of a
                    // crane), and a hole can be shot into the wall
                    float behind = LinearEyeDepth(LoadCameraDepth(uint2(i.positionCS.xy)), _ZBufferParams) - LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                    clip(0.05 / max(i.b.w, 0.15) - behind);
                    float s = i.q.y, len = i.a.z, phase = i.seed.x * 40.0;
                    // the thread wanders a little on its way down
                    float mid = 0.34 * sin(s * 7.3 + phase) + 0.18 * sin(s * 19.0 + phase * 2.3);
                    float u = (i.q.x - mid) / 0.34;
                    float soft = max(fwidth(i.q.x) / 0.34, 0.05);
                    float body = 1.0 - smoothstep(1.0 - soft, 1.0 + soft, abs(u));
                    // beads: each cell of the running coordinate holds one head with a short tail above it
                    float run = lerp(0.18, 0.55, i.seed.y);
                    float c = (s - _LR2RunOff.x * run + 0.025 * sin(s * 11.0 + phase)) / 0.34 + phase;
                    float cell = floor(c), f = c - cell;
                    float at = 0.25 + 0.6 * Hash(cell + phase);
                    float g = f - at;
                    float head = exp(-g * g / (g > 0.0 ? 0.0009 : 0.014)) * step(0.25, Hash(cell * 1.7 + phase));
                    float w = 1.0 + 0.9 * head;
                    float um = u / w;
                    float bead = head * (1.0 - smoothstep(1.0 - soft, 1.0 + soft, abs(um)));
                    // a rounded surface catches the sky on one side; more at a flat angle
                    float e = (um + 0.35) * 3.2;
                    float glint = exp(-e * e);
                    float graze = 1.0 - i.b.w;
                    float ends = smoothstep(0.0, 0.1, s) * smoothstep(0.0, 0.45, len - s);
                    light = (bead * (0.07 + 0.5 * glint) + body * (0.018 + 0.09 * glint) * (1.0 + 2.0 * graze * graze)) * ends;
                    dark = max(body * 0.16, bead * 0.1) * ends;
                }
                else if (i.a.x > 0.5)
                {
                    float dist = length(i.q);
                    float w = max(0.004, 0.8 * fwidth(dist));
                    float e = (dist - i.a.y) / w;
                    float k = 1.0 - i.a.w;
                    light = exp(-e * e) * k * k * 0.32 * sqrt(0.004 / w);
                }
                else
                {
                    float hw = i.a.y, len = i.a.z;
                    float2 q = i.q;
                    float along = clamp(q.y, 0.0, len);
                    float dist = length(float2(q.x, q.y - along));
                    float cover = 1.0 - smoothstep(hw * 0.35, hw, dist);
                    float tail = 1.0 - 0.75 * saturate(along / max(len, 1e-4));    // bright at the head, faint up the tail
                    light = cover * tail * 0.62;
                    dark = cover * 0.08;
                }
                light *= i.b.x * _LR2RunOff.w;
                dark *= i.b.x;
                clip(max(light, dark) - 0.003);
                return float4(float3(0.90, 0.92, 0.94) * (light * _LR2RunOff.z), saturate(dark));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
