// B306 (user 12-18: "the on screen droplets should look real like water falling on windshield instead of whats currently there"):
// water on the lens of the body camera. Pass 0 copies the finished picture; pass 1 draws every drop as a small lens that shows
// the picture behind it upside down and smaller, with a dark rim and a glint. Drawn by LR2LensRain after the post effects and
// before the HUD, so the drops lie on the picture as on a glass. Unity keeps its pictures with the bottom line first: +y is up.
Shader "Hidden/LR2/LensRain"
{
    Properties { }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        HLSLINCLUDE
        #pragma target 4.5
        #pragma only_renderers d3d11
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
        #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

        struct Drop { float4 place; float4 look; };   // x, y (0..1, y up), radius (share of the height), stretch | alpha, seed, tear, bead
        StructuredBuffer<Drop> _LR2Drops;
        TEXTURE2D_X(_LR2RainSource);
        TEXTURE2D(_LR2RainCopy);
        float4 _LR2RainSize;     // width, height, 1 / width, 1 / height of the picture
        ENDHLSL

        Pass
        {
            Name "Copy"
            ZTest Always ZWrite Off Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id, UNITY_RAW_FAR_CLIP_VALUE); }
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target { return LOAD_TEXTURE2D_X(_LR2RainSource, uint2(positionCS.xy)); }
            ENDHLSL
        }

        Pass
        {
            Name "Drops"
            ZTest Always ZWrite Off Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 local : TEXCOORD0;                   // -1..1 across the drop, +y up
                nointerpolation float4 place : TEXCOORD1;   // centre in pixels, radius in pixels (x, y)
                nointerpolation float4 look : TEXCOORD2;
            };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o;
                Drop d = _LR2Drops[id / 6];
                uint c = id % 6;
                uint v = c < 3 ? c : (c == 3 ? 2 : (c == 4 ? 1 : 3));
                float2 corner = float2((v & 1) ? 1.0 : -1.0, (v & 2) ? 1.0 : -1.0);
                float2 radius = float2(d.place.z * _LR2RainSize.y, d.place.z * _LR2RainSize.y * d.place.w);    // pixels
                float2 centre = d.place.xy * _LR2RainSize.xy;
                float2 px = centre + corner * radius * 1.06;
                // the bottom line of the picture is the first line of the target
                o.positionCS = float4(px.x * _LR2RainSize.z * 2.0 - 1.0, 1.0 - px.y * _LR2RainSize.w * 2.0, UNITY_RAW_FAR_CLIP_VALUE, 1.0);
                o.local = corner * 1.06;
                o.place = float4(centre, radius);
                o.look = d.look;
                return o;
            }

            float3 Behind(float2 px)
            {
                px = clamp(px, 0.5, _LR2RainSize.xy - 1.5);
                return LOAD_TEXTURE2D(_LR2RainCopy, uint2(px)).rgb;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.local;
                float seed = i.look.y, tear = i.look.z;
                // a drop that runs is narrow at the top; one that hangs sags a little
                float narrow = 1.0 + (tear * 0.9 + 0.12) * saturate(p.y);
                float2 q = float2(p.x * narrow, p.y);
                float angle = atan2(q.y, q.x);
                float wobble = 1.0 + 0.07 * sin(angle * 3.0 + seed * 6.283) + 0.045 * sin(angle * 5.0 + seed * 17.0);
                float d = length(q) * wobble;
                clip(1.0 - d);

                // the dome of the drop: flat in the middle, steep at the rim. It shows the picture behind it upside down and
                // from a wider angle, the more so toward the rim.
                float bend = 1.0 + 1.5 * d * d;
                float2 from = i.place.xy - p * i.place.zw * bend;
                float soft = 1.0 + i.place.z * 0.10;        // a drop this close to the lens is never sharp
                float3 c = Behind(from) * 0.4
                         + (Behind(from + float2(soft, 0.0)) + Behind(from - float2(soft, 0.0))
                          + Behind(from + float2(0.0, soft)) + Behind(from - float2(0.0, soft))) * 0.15;

                float rim = smoothstep(0.55, 1.0, d);
                c *= lerp(1.0, 0.42, rim * rim);                                  // the rim sends its light elsewhere
                c *= 1.0 + 0.30 * saturate(-p.y) * (1.0 - rim);                    // the light of the sky gathers at the bottom
                float2 g = (p - float2(-0.32, 0.40)) * float2(1.0, 1.6);
                c *= 1.0 + 1.6 * exp(-dot(g, g) * 26.0);                            // the glint of the sky near the top
                float alpha = i.look.x * smoothstep(1.0, 0.86, d);
                return float4(c, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
