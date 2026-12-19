// B334 (user 12-19: "Add kino bokeh for DOF instead of our regular dof. Also deathcam blurring lags the gane. Use diff/lower quality
// blur" and "Maybe use bokeh there too"). A disc bokeh depth of field after KinoBokeh by Keijiro Takahashi (MIT licence,
// github.com/keijiro/KinoBokeh): the picture at half size with its circle of confusion, a gather over a disc of rings that keeps
// the background behind sharp things and lets near things spread over them, a small tent filter, and a blend onto the picture.
// HDRP's own depth of field at full size with high quality filtering cost several milliseconds in the death view; this is one
// gather at half size. Manual focus as LR2 used it: a near range (gun and hands while aiming) and a far range (the death view).
// Driven by LR2Bokeh as a custom pass before the post effects.
Shader "Hidden/LR2/Bokeh"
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

        TEXTURE2D_X(_LR2BokehSource);   // camera picture
        TEXTURE2D(_LR2BokehIn);         // half-size buffer
        SAMPLER(sampler_LinearClamp);
        float4 _LR2BokehView;           // camera viewport: width, height, 1 / width, 1 / height
        float4 _LR2BokehHalf;           // half buffer: width, height, 1 / width, 1 / height
        float4 _LR2BokehFar;            // far focus start, end (metres), largest radius (half-size pixels), -
        float4 _LR2BokehNear;           // near focus start, end (metres), largest radius (half-size pixels), sample count
        float4 _LR2BokehKernel[71];     // disc of rings, unit radius (xy)

        float4 Vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id, UNITY_RAW_FAR_CLIP_VALUE); }

        // signed circle of confusion in half-size pixels: + behind (far range), - in front (near range)
        float CoC(float rawDepth)
        {
            float z = LinearEyeDepth(rawDepth, _ZBufferParams);
            float far = _LR2BokehFar.z * saturate((z - _LR2BokehFar.x) / max(1e-4, _LR2BokehFar.y - _LR2BokehFar.x));
            float near = _LR2BokehNear.z * saturate((_LR2BokehNear.y - z) / max(1e-4, _LR2BokehNear.y - _LR2BokehNear.x));
            if (rawDepth <= 1e-7) { far = _LR2BokehFar.z; near = 0; }   // the sky is as far as it gets
            return far - near;
        }
        ENDHLSL

        Pass
        {
            Name "Prefilter"
            ZTest Always ZWrite Off Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                // four camera pixels to one, weighted against bright single pixels (no flicker of tiny highlights)
                uint2 p = (uint2)(positionCS.xy * 2.0);
                uint2 lim = (uint2)_LR2BokehView.xy - 1;
                float3 c0 = LOAD_TEXTURE2D_X(_LR2BokehSource, min(p, lim)).rgb;
                float3 c1 = LOAD_TEXTURE2D_X(_LR2BokehSource, min(p + uint2(1, 0), lim)).rgb;
                float3 c2 = LOAD_TEXTURE2D_X(_LR2BokehSource, min(p + uint2(0, 1), lim)).rgb;
                float3 c3 = LOAD_TEXTURE2D_X(_LR2BokehSource, min(p + uint2(1, 1), lim)).rgb;
                float k0 = CoC(LoadCameraDepth(min(p, lim)));
                float k1 = CoC(LoadCameraDepth(min(p + uint2(1, 0), lim)));
                float k2 = CoC(LoadCameraDepth(min(p + uint2(0, 1), lim)));
                float k3 = CoC(LoadCameraDepth(min(p + uint2(1, 1), lim)));
                float w0 = 1.0 / (Max3(c0.r, c0.g, c0.b) + 1.0);
                float w1 = 1.0 / (Max3(c1.r, c1.g, c1.b) + 1.0);
                float w2 = 1.0 / (Max3(c2.r, c2.g, c2.b) + 1.0);
                float w3 = 1.0 / (Max3(c3.r, c3.g, c3.b) + 1.0);
                float3 c = (c0 * w0 + c1 * w1 + c2 * w2 + c3 * w3) / (w0 + w1 + w2 + w3);
                // the circle of the nearest of the four, so edges of near things do not shrink
                float kMin = min(min(k0, k1), min(k2, k3)), kMax = max(max(k0, k1), max(k2, k3));
                float k = -kMin > kMax ? kMin : kMax;
                return float4(c, k);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Gather"
            ZTest Always ZWrite Off Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float2 uv = positionCS.xy * _LR2BokehHalf.zw;
                float4 s0 = SAMPLE_TEXTURE2D_LOD(_LR2BokehIn, sampler_LinearClamp, uv, 0);
                float maxR = max(_LR2BokehFar.z, _LR2BokehNear.z);
                int count = (int)_LR2BokehNear.w;
                float4 bg = 0, fg = 0;
                const float margin = 2.0;     // half-size pixels
                for (int i = 0; i < count; i++)
                {
                    float2 disp = _LR2BokehKernel[i].xy * maxR;
                    float dist = length(disp);
                    float4 s = SAMPLE_TEXTURE2D_LOD(_LR2BokehIn, sampler_LinearClamp, uv + disp * _LR2BokehHalf.zw, 0);
                    // background: only as far as both this pixel and the sample are out of focus (sharp edges stay sharp)
                    float bgCoC = max(min(s0.a, s.a), 0.0);
                    float bgW = saturate((bgCoC - dist + margin) / margin);
                    // foreground: a near sample spreads over everything behind it
                    float fgW = saturate((-s.a - dist + margin) / margin) * step(1.0, -s.a);
                    bg += float4(s.rgb, 1.0) * bgW;
                    fg += float4(s.rgb, 1.0) * fgW;
                }
                bg.rgb /= bg.a + (bg.a == 0.0);
                fg.rgb /= fg.a + (fg.a == 0.0);
                float bgA = smoothstep(1.0, 2.0, s0.a);
                float fgA = saturate(fg.a * PI / max(1, count));
                return float4(lerp(bg.rgb, fg.rgb, fgA), max(bgA, fgA));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Tent"
            ZTest Always ZWrite Off Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float2 uv = positionCS.xy * _LR2BokehHalf.zw;
                float4 d = _LR2BokehHalf.zwzw * float4(-0.5, -0.5, 0.5, 0.5);
                float4 s = SAMPLE_TEXTURE2D_LOD(_LR2BokehIn, sampler_LinearClamp, uv + d.xy, 0)
                         + SAMPLE_TEXTURE2D_LOD(_LR2BokehIn, sampler_LinearClamp, uv + d.zy, 0)
                         + SAMPLE_TEXTURE2D_LOD(_LR2BokehIn, sampler_LinearClamp, uv + d.xw, 0)
                         + SAMPLE_TEXTURE2D_LOD(_LR2BokehIn, sampler_LinearClamp, uv + d.zw, 0);
                return s * 0.25;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            ZTest Always ZWrite Off Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float2 uv = positionCS.xy * _LR2BokehView.zw;
                float4 dof = SAMPLE_TEXTURE2D_LOD(_LR2BokehIn, sampler_LinearClamp, uv, 0);
                // this pixel's own circle at full size: a sharp pixel keeps its detail, a blurred one takes the bokeh
                float coc = CoC(LoadCameraDepth((uint2)positionCS.xy));
                float own = smoothstep(0.5, 1.5, abs(coc));
                float a = own + dof.a - own * dof.a;
                return float4(dof.rgb, a);
            }
            ENDHLSL
        }
    }
}
