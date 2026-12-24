// 12-23: embers and sparks of the burning rubble and of burning clothes: narrow cards along their path. Where one is follows from the time.
Shader "LR2/SiteSparks"
{
    Properties { _Amount ("How many", Range(0, 2)) = 1 }
    SubShader
    {
        Tags { "RenderPipeline"="HDRenderPipeline" "RenderType"="Transparent" "Queue"="Transparent+30" "IgnoreProjector"="True" }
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
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            #include "Assets/LR2/Shaders/LR2_SiteFire.hlsl"
            #include "Assets/LR2/Shaders/LR2_DustFront.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Amount;
            CBUFFER_END
            float4 _LR2Bones[8];
            float4 _LR2Pop;

            struct Attributes
            {
                float3 at : POSITION;
                float4 corner : TEXCOORD0;  // x, y -1..1, seed, kind: 0 ember that rises, 1 spark of a pop, 2 of clothes
                float4 size : TEXCOORD1;    // width of the place it comes from, life, speed upwards, width of the ember (metres)
                float4 more : TEXCOORD2;    // bone, strength
                float4 rain : TEXCOORD3;    // which fire of its object
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation float2 heat : TEXCOORD1;    // heat, brightness
            };

            // where an ember is at this age, seen from its start
            float3 Path(float kind, float age, float4 r, float speed)
            {
                if (kind > 0.5 && kind < 1.5)
                {
                    // thrown out, falls, slowed by the air
                    float a = r.x * 6.2832, out_ = 0.6 + 2.2 * r.y, up = speed * (0.45 + 0.75 * r.z), drag = (1.0 - exp(-age * 1.6)) / 1.6;
                    return float3(cos(a) * out_ * drag, up * drag - 4.4 * age * age * 0.8, sin(a) * out_ * drag);
                }
                float rise = speed * (0.6 + 0.8 * r.x) * age * (1.0 - 0.10 * age);
                float wave = 0.05 + 0.11 * rise;
                float2 wind = SfDrift(age) * saturate(0.25 + rise * 0.5);
                return float3(wind.x + wave * (sin(age * (2.3 + 2.0 * r.y) + r.z * 6.28) + 0.5 * sin(age * 6.1 + r.w * 6.28)), rise + 0.05 * sin(age * 5.0 + r.y * 6.28),
                              wind.y + wave * (cos(age * (2.1 + 2.0 * r.z) + r.y * 6.28) + 0.5 * sin(age * 5.3 + r.x * 6.28)));
            }

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                float kind = v.corner.w, seed = v.corner.z, life = v.size.y, age, id;
                float3 from = TransformObjectToWorld(v.at);
                float strong = v.more.y * _Amount;
                float wet = _LR2FireWet.y * SfOpen(v.rain.x);      // rain: fewer and duller
                if (kind > 0.5 && kind < 1.5)
                {
                    age = _LR2Pop.w;
                    id = floor(_LR2FireTime.x - max(_LR2Pop.w, 0.0) + 0.5) + seed * 311.0;
                    from = TransformObjectToWorld(_LR2Pop.xyz);
                    strong *= 1.0 - wet;
                    life *= 0.4 + 0.6 * SfHash2(float2(id, 9.0));
                    if (age < 0.0 || age > life) { o.positionCS = float4(2, 2, 2, 1); return o; }
                }
                else
                {
                    float beat = _LR2FireTime.x / life + seed;
                    id = floor(beat) + seed * 977.0;
                    age = frac(beat) * life;
                    if (kind > 1.5) { float4 b = _LR2Bones[(int)v.more.x]; from = GetCameraRelativePositionWS(b.xyz) + v.at; strong *= b.w; }
                    // they come in bursts
                    if (SfHash2(float2(id, 7.0)) > (0.30 + 0.75 * SfNoise1((_LR2FireTime.x - age) * 0.8)) * (1.0 - 0.8 * wet)) strong = 0.0;
                }
                if (strong < 0.02) { o.positionCS = float4(2, 2, 2, 1); return o; }
                float4 r = float4(SfHash2(float2(id, 1.0)), SfHash2(float2(id, 2.0)), SfHash2(float2(id, 3.0)), SfHash2(float2(id, 4.0)));
                from.xz += (r.yz - 0.5) * v.size.x;

                float3 p = from + Path(kind, age, r, v.size.z), before = from + Path(kind, max(age - 0.02, 0.0), r, v.size.z);
                float u = age / life, near = max(length(p), 0.05);
                float3 view = p / near, along = p - before;
                along -= view * dot(along, view);
                float go = length(along);
                along = go > 1e-5 ? along / go : float3(0, 1, 0);
                float3 side = normalize(cross(view, along));
                // never under a pixel, or it would flicker: it gets wider and darker instead
                float px = near * 2.0 / (UNITY_MATRIX_P._m11 * _ScreenSize.y), wide = v.size.w * (0.6 + 0.8 * r.w), least = max(wide, 0.75 * abs(px));
                float dim = wide / least;
                float3 q = p + side * (v.corner.x * least) + along * (v.corner.y * (least + go * (kind > 0.5 && kind < 1.5 ? 0.7 : 0.45)));
                o.positionCS = TransformWorldToHClip(q);
                float front = LR2DustFront(GetAbsolutePositionWS(GetCurrentViewPosition()), GetAbsolutePositionWS(p));
                o.uv = v.corner.xy;
                // it glows up in moving air and goes out
                float heat = (1.0 - u) * (0.75 + 0.45 * SfNoise1(_LR2FireTime.x * 6.0 + seed * 57.0)) * (1.0 - 0.3 * wet);
                o.heat = float2(heat, strong * dim * front * saturate(u * 12.0) * (1.0 - smoothstep(0.55, 1.0, u)) * saturate((near - 0.12) / 0.2));
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float d = dot(i.uv, i.uv), a = saturate(1.0 - d);
                clip(a - 0.01);
                return float4(SfGlow(i.heat.x * 1.1) * (a * a * i.heat.y * (1.2 + 3.0 * i.heat.x) * FireGain()), 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
