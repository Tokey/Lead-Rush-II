// B337 (user 12-19: "Now work on simulating the non dlss graphics to match the dlss5 graphics. Do whatevers needed to be done to all
// textures lights filter and whatnot"). What DLSS 5 changed in matched frame pairs (Foundry, RTX 3080), as one cheap pass after
// the post effects (SDR), in display (sRGB) values:
//  - soldiers and the gun in hand (a mask drawn before the post effects by LR2NeuralLook): darker from the midtones up, about
//    13/255 on the light uniform, blue a little more than red, so they read as solid against the walls;
//  - everything: the colour table fitted to the pairs (17^3 offsets): a hair of toe lift, softer top, more colour in the
//    shadows, a little less blue.
// 12-19 (user: "the game looks softer for some reason"): the same pass sharpens the upscaled picture first (FSR 1's RCAS, see
// Sharpen below), since DLSS draws 50-67% of the pixels and adds no sharpening of its own.
Shader "Hidden/LR2/NeuralLook"
{
    Properties { }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }

        HLSLINCLUDE
        #pragma target 4.5
        #pragma only_renderers d3d11
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

        TEXTURE2D_X(_LR2NlSource);          // copy of the camera picture
        TEXTURE2D_X(_LR2NlMask);            // soldiers and gun: 1, else 0 (render size: sampled with a scale)
        TEXTURE3D(_LR2NlLut);               // 17^3 offsets, sRGB space
        SAMPLER(sampler_LinearClamp);
        float4 _LR2NlSubject;               // darkening at full mask (sRGB units), unused, mask uv per screen pixel (x, y)
        float4 _LR2NlRect;                  // camera pixelRect (xMin, yMin, width, height) for split-screen panes
        float4 _LR2NlGrade;                 // table strength, table size, test marker (-lr2NeuralFlip), unused
        float4 _LR2NlSharpen;               // sharpening 0..1, unused, last pixel (x, y) of the copy

        float3 Tap(int2 p)
        {
            p = clamp(p, int2(0, 0), int2(_LR2NlSharpen.zw));
            return LinearToSRGB(saturate(LOAD_TEXTURE2D_X(_LR2NlSource, p).rgb));
        }

        // RCAS from AMD FidelityFX FSR 1 (MIT): a five-tap cross whose negative lobe is limited so that no pixel leaves the range
        // of its neighbours (no halos, no ringing), and weakened on a lone bright or dark pixel so grain and sparkle stay calm.
        float3 Sharpen(int2 p, float3 e)
        {
            float3 b = Tap(p + int2(0, -1)), d = Tap(p + int2(-1, 0)), f = Tap(p + int2(1, 0)), h = Tap(p + int2(0, 1));
            float3 mn4 = min(min(b, d), min(f, h));
            float3 mx4 = max(max(b, d), max(f, h));
            float3 hitMin = min(mn4, e) / max(4.0 * mx4, 1e-4);
            float3 hitMax = (1.0 - max(mx4, e)) / min(4.0 * mn4 - 4.0, -1e-4);
            float3 lobeRGB = max(-hitMin, hitMax);
            float lobe = max(-0.1875, min(max(lobeRGB.r, max(lobeRGB.g, lobeRGB.b)), 0.0)) * _LR2NlSharpen.x;
            float bL = b.g + 0.5 * (b.r + b.b), dL = d.g + 0.5 * (d.r + d.b), eL = e.g + 0.5 * (e.r + e.b);
            float fL = f.g + 0.5 * (f.r + f.b), hL = h.g + 0.5 * (h.r + h.b);
            float range = max(max(max(bL, dL), max(eL, fL)), hL) - min(min(min(bL, dL), min(eL, fL)), hL);
            float nz = saturate(abs(0.25 * (bL + dL + fL + hL) - eL) / max(range, 1e-4));
            lobe *= 1.0 - 0.5 * nz;
            return saturate((lobe * (b + d + f + h) + e) / (4.0 * lobe + 1.0));
        }

        float4 Vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id, UNITY_RAW_FAR_CLIP_VALUE); }
        ENDHLSL

        Pass
        {
            Name "Grade"
            ZTest Always ZWrite Off Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                uint2 px = (uint2)positionCS.xy;
                float4 c = LOAD_TEXTURE2D_X(_LR2NlSource, px);
                float3 s = LinearToSRGB(saturate(c.rgb));
                if (_LR2NlSharpen.x > 0.0) s = Sharpen(int2(px), s);
                if (_LR2NlSubject.x > 0.0)
                {
                    float m = SAMPLE_TEXTURE2D_X_LOD(_LR2NlMask, sampler_LinearClamp, (positionCS.xy - _LR2NlRect.xy) * _LR2NlSubject.zw, 0).r;
                    float v = (s.r + s.g + s.b) * (1.0 / 3.0);
                    s = saturate(s - _LR2NlSubject.x * m * smoothstep(0.2, 0.6, v) * float3(0.89, 1.03, 1.08));
                }
                float n = _LR2NlGrade.y;
                float3 uvw = s * ((n - 1.0) / n) + 0.5 / n;
                float3 off = SAMPLE_TEXTURE3D_LOD(_LR2NlLut, sampler_LinearClamp, uvw, 0).rgb;
                s = saturate(s + off * _LR2NlGrade.x);
                float3 outc = SRGBToLinear(s);
                // values above 1 (none in SDR, kept for safety) pass through unchanged
                c.rgb = any(c.rgb > 1.0) ? c.rgb : outc;
                if (_LR2NlGrade.z > 0.0 && px.x < 4 && px.y < 4) c.rgb = float3(1, 0, 1);
                return c;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
