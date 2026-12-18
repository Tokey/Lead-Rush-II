// Lead Rush II (B260, B262): the passes that hand a rendered picture to the native presenter (Tools/NativePresent).
// Pass 0: what moves where, without the turn of the camera (the presenter turns the picture itself, to the newest mouse position).
// Pass 1: the own gun and arms in the same picture. Pass 2: the finished picture without the HUD, encoded for the display.
// Pass 3: the own gun and arms as a mask in the alpha channel of that picture.
Shader "Hidden/LR2/Present"
{
    Properties { }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #pragma target 4.5
        #pragma only_renderers d3d11
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        float4 _LR2PrevToCur0, _LR2PrevToCur1, _LR2PrevToCur2;  // uv of the last picture -> uv in the direction the camera looks now
        float4 _LR2Size;     // size of the target, 1 / size
        float4 _LR2Scene;    // size the picture was drawn with before it was enlarged, 1 / size
        float4 _LR2Lens;     // lens distortion: theta, sigma, 1 / scale, sign (0 = none)
        float4 _LR2AuxSize;  // size of _LR2Aux
        float _LR2Hdr;       // 1 = the picture holds nits (Rec. 2020) and is stored as PQ
        TEXTURE2D(_LR2Source);
        TEXTURE2D(_LR2Aux);
        TEXTURE2D(_LR2TapDepth);   // both as they were in front of the post processing
        TEXTURE2D(_LR2TapMotion);
        float4x4 _LR2SteadyVP;     // view and projection without the shift of the smoothing
        float DepthAt(int2 px) { return LOAD_TEXTURE2D(_LR2TapDepth, px).r; }

        struct FullVaryings { float4 positionCS : SV_POSITION; };
        FullVaryings FullVert(uint id : SV_VertexID)
        {
            FullVaryings o;
            o.positionCS = GetFullScreenTriangleVertexPosition(id, UNITY_RAW_FAR_CLIP_VALUE);
            return o;
        }

        // The same two functions as in LR2PresentWarp.hlsl
        float2 ToScene(float2 uv)
        {
            if (_LR2Lens.w == 0.0) return uv;
            uv = (uv - 0.5) * _LR2Lens.z;
            float r = max(length(uv), 1e-5);
            float k = _LR2Lens.w > 0.0 ? tan(r * _LR2Lens.x) / (r * _LR2Lens.y) : _LR2Lens.x * atan(r * _LR2Lens.y) / r;
            return uv * k + 0.5;
        }
        float2 ToScreen(float2 uv)
        {
            if (_LR2Lens.w == 0.0) return uv;
            uv -= 0.5;
            float r = max(length(uv), 1e-5);
            float k = _LR2Lens.w > 0.0 ? atan(r * _LR2Lens.y) / (_LR2Lens.x * r) : tan(r / _LR2Lens.x) / (_LR2Lens.y * r);
            return uv * k / _LR2Lens.z + 0.5;
        }
        ENDHLSL

        Pass
        {
            Name "Motion"
            ZTest Always ZWrite Off Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex FullVert
            #pragma fragment Frag
            float4 Frag(FullVaryings i) : SV_Target
            {
                int2 last = int2(_LR2Scene.xy) - 1;
                int2 px = clamp(int2(i.positionCS.xy * _LR2Size.zw * _LR2Scene.xy), 0, last);
                // the motion of an edge belongs to what is in front: take the nearest surface of a small cross
                int2 at = px;
                float depth = DepthAt(px);
                const int2 step[4] = { int2(1, 0), int2(-1, 0), int2(0, 1), int2(0, -1) };
                for (int n = 0; n < 4; n++)
                {
                    int2 q = clamp(px + step[n], 0, last);
                    float d = DepthAt(q);
                    if (d > depth) { depth = d; at = q; }
                }
                float near = depth > 0.0 ? 1.0 / LinearEyeDepth(depth, _ZBufferParams) : 0.0;
                float2 m = LOAD_TEXTURE2D(_LR2TapMotion, at).xy;
                float2 here = (at + 0.5) * _LR2Scene.zw;
                float3 was = float3(here - m.xy, 1.0);
                float3 p = float3(dot(_LR2PrevToCur0.xyz, was), dot(_LR2PrevToCur1.xyz, was), dot(_LR2PrevToCur2.xyz, was));
                return float4(here - p.xy / max(p.z, 1e-4), near, 0.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "GunMotion"
            ZTest Always ZWrite Off Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            struct Attributes { float3 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float eye : TEXCOORD0; };
            Varyings Vert(Attributes a)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(a);
                o.positionCS = TransformWorldToHClip(TransformObjectToWorld(a.positionOS));
                o.eye = o.positionCS.w;
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                int2 px = clamp(int2(i.positionCS.xy * _LR2Size.zw * _LR2Scene.xy), 0, int2(_LR2Scene.xy) - 1);
                float depth = DepthAt(px);
                float scene = depth > 0.0 ? LinearEyeDepth(depth, _ZBufferParams) : 1e6;
                clip(scene * 1.03 + 0.01 - i.eye);    // something of the world is in front of it
                return float4(LOAD_TEXTURE2D(_LR2TapMotion, px).xy, 1.0 / max(i.eye, 0.01), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Encode"
            ZTest Always ZWrite Off Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex FullVert
            #pragma fragment Frag
            float3 Srgb(float3 c) { c = saturate(c); return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(c, 1.0 / 2.4) - 0.055; }
            float3 NitsToPq(float3 n)
            {
                float3 y = pow(saturate(n / 10000.0), 2610.0 / 16384.0);
                return pow((3424.0 / 4096.0 + 2413.0 / 4096.0 * 32.0 * y) / (1.0 + 2392.0 / 4096.0 * 32.0 * y), 2523.0 / 4096.0 * 128.0);
            }
            float4 Frag(FullVaryings i) : SV_Target
            {
                float3 c = max(LOAD_TEXTURE2D(_LR2Source, uint2(i.positionCS.xy)).rgb, 0.0);
                return float4(_LR2Hdr > 0.5 ? NitsToPq(c) : Srgb(c), 0.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "GunMask"
            ZTest Always ZWrite Off Cull Off Blend Off ColorMask A
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            struct Attributes { float3 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings Vert(Attributes a)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(a);
                float4 p = mul(_LR2SteadyVP, float4(TransformObjectToWorld(a.positionOS), 1.0));
                if (p.w > 0.001) p.xy = (ToScreen(p.xy / p.w * 0.5 + 0.5) * 2.0 - 1.0) * p.w;
                o.positionCS = p;
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                // only where pass 1 found the gun in front of the world (its picture has half the size: look one pixel around)
                int2 a = int2(ToScene(i.positionCS.xy * _LR2Size.zw) * _LR2AuxSize.xy), last = int2(_LR2AuxSize.xy) - 1;
                float seen = LOAD_TEXTURE2D(_LR2Aux, clamp(a, 0, last)).w
                    + LOAD_TEXTURE2D(_LR2Aux, clamp(a + int2(1, 0), 0, last)).w + LOAD_TEXTURE2D(_LR2Aux, clamp(a - int2(1, 0), 0, last)).w
                    + LOAD_TEXTURE2D(_LR2Aux, clamp(a + int2(0, 1), 0, last)).w + LOAD_TEXTURE2D(_LR2Aux, clamp(a - int2(0, 1), 0, last)).w;
                clip(seen - 0.5);
                return 1.0;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
