// LR2 B136i: the round picture in a magnifying sight.
// Clips square demo Plane corners into a crisp circle, adds subtle optical pincushion warp + eye-relief vignette,
// and composites a sharp reticle scaled accurately by _CrosshairSize.
Shader "LR2/PipScope"
{
    Properties
    {
        _MainTex ("Scope RenderTexture", 2D) = "black" {}
        _CrosshairTex ("Reticle Texture", 2D) = "black" {}
        [HDR] _CrosshairColor ("Reticle Color", Color) = (2.8, 0.14, 0.10, 1)
        _CrosshairSize ("Reticle Scale", Range(0.15, 1.5)) = 0.5
        _LensRadius ("Circular Lens Radius", Range(0.30, 0.50)) = 0.485
        _EdgeSoftness ("Eye-Relief Edge Vignette", Range(0.01, 0.25)) = 0.065
        _Distortion ("Optical Pincushion", Range(-0.25, 0.25)) = 0.07
        _Brightness ("Lens Gain", Range(0.5, 2.0)) = 1.15
        _Tint ("Optical Glass Tint", Color) = (0.95, 0.98, 1.0, 1.0)
        _Live ("Eye in the beam (1 = picture, 0 = dark glass)", Range(0, 1)) = 1
        _Light ("The picture is light, this share of it gets through the glass. 0: it is a finished picture", Float) = 0
        _LR2After ("The crosshair is drawn behind the upscaler (LR2SightMarks)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="AlphaTest" "Queue"="AlphaTest" "IgnoreProjector"="True" }

        HLSLINCLUDE
        #include "Assets/LR2/Shaders/Urp/LR2Fx.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);
        TEXTURE2D(_CrosshairTex);
        SAMPLER(sampler_CrosshairTex);

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            float4 _CrosshairColor;
            float _CrosshairSize;
            float _LensRadius;
            float _EdgeSoftness;
            float _Distortion;
            float _Brightness;
            float4 _Tint;
            float _Live;
            float _LR2After;
            float _Light;
        CBUFFER_END

        struct Attributes
        {
            float3 positionOS : POSITION;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        Varyings Vert(Attributes input)
        {
            Varyings o;
            UNITY_SETUP_INSTANCE_ID(input);
            float3 positionWS = TransformObjectToWorld(input.positionOS);
            o.positionCS = TransformWorldToHClip(positionWS);
            o.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
            return o;
        }

        // How far the lens is open at a point of it: the eye comes into the beam from the middle outward (B258).
        float LensOpen(float rNorm) { return smoothstep(0.0, 1.0, saturate(_Live * 2.2 - rNorm * 1.2)); }

        // How much of the crosshair covers a point of the lens. p is measured from the middle of the lens.
        float Crosshair(float2 p, float vig)
        {
            float2 retUv = 0.5 + p / max(0.08, _CrosshairSize);
            float inRet = step(0.0, retUv.x) * step(retUv.x, 1.0) * step(0.0, retUv.y) * step(retUv.y, 1.0);
            float a = SAMPLE_TEXTURE2D(_CrosshairTex, sampler_CrosshairTex, saturate(retUv)).a;
            return saturate(smoothstep(0.20, 0.70, a) * inRet * vig * _CrosshairColor.a);
        }

        float LensEdge(float r) { return smoothstep(_LensRadius, _LensRadius - max(0.005, _EdgeSoftness), r); }
        ENDHLSL

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            float4 _LR2HdrPicture;   // HDR output (LR2HdrOutput): x = nits of paper white, 0 = normal range

            // With HDR output the pipeline stores the scope's picture as it would send it to the display: PQ code of nits, Rec. 2020 colours.
            float3 ScopePicture(float3 c)
            {
                if (_LR2HdrPicture.x <= 0.0) return c;
                float3 p = pow(saturate(c), 1.0 / 78.84375);
                float3 nits = 10000.0 * pow(max(p - 0.8359375, 0.0) / (18.8515625 - 18.6875 * p), 1.0 / 0.1593017578125);
                float3 rec709 = mul(float3x3(1.6605, -0.5876, -0.0728, -0.1246, 1.1329, -0.0083, -0.0182, -0.1006, 1.1187), nits);
                return max(rec709, 0.0) / _LR2HdrPicture.x;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.uv - 0.5;
                float r = length(p);
                clip(_LensRadius - r);

                float rNorm = saturate(r / max(0.001, _LensRadius));
                float2 warpedUv = 0.5 + p * (1.0 - _Distortion * (rNorm * rNorm));
                // light of the scene in the exposure of the eye: exactly as bright as what stands next to the lens, the sun in it is a sun
                float3 sceneCol = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, saturate(warpedUv)).rgb * _Tint.rgb;
                if (_Light > 0.0) sceneCol *= _Light;
                else sceneCol = ScopePicture(sceneCol / _Tint.rgb) * _Tint.rgb * _Brightness;

                float vig = LensEdge(r);
                sceneCol *= lerp(0.06, 1.0, vig);

                float3 outCol = lerp(sceneCol, _CrosshairColor.rgb, _LR2After > 0.5 ? 0.0 : Crosshair(p, vig));

                // B258: from the hip the eye is outside the beam and sees only the coated glass: nearly black, a little sky along the top.
                // Raising the sight opens the picture from the middle, the way it opens in a real eyepiece.
                float sky = saturate(0.35 + p.y * 1.3 - p.x * 0.35);
                float3 glass = float3(0.55, 0.85, 1.0) * (0.004 + 0.030 * sky * sky) * lerp(0.4, 1.0, vig);
                return float4(lerp(glass, outCol, LensOpen(rNorm)), 1.0);
            }
            ENDHLSL
        }

        // The lens is a solid thing for everything that reads the depth: fog, contact shadows, occlusion.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Off
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            float DepthFrag(Varyings i) : SV_Target { clip(_LensRadius - length(i.uv - 0.5)); return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex NormalVert
            #pragma fragment NormalFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct NormalVaryings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 toEye : TEXCOORD1; };

            NormalVaryings NormalVert(Attributes input)
            {
                NormalVaryings o;
                Varyings v = Vert(input);
                o.positionCS = v.positionCS;
                o.uv = v.uv;
                o.toEye = -LR2FromEye(TransformObjectToWorld(input.positionOS));
                return o;
            }

            void NormalFrag(NormalVaryings i, out float4 outNormal : SV_Target0
            #if defined(_WRITE_RENDERING_LAYERS)
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                clip(_LensRadius - length(i.uv - 0.5));
                outNormal = float4(PackNormalWSToTexture(normalize(i.toEye)), 0.0);
            #if defined(_WRITE_RENDERING_LAYERS)
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        // B267: the crosshair alone at the full resolution of the display, behind the upscaler and the motion blur (LR2SightMarks draws it;
        // the camera never does).
        Pass
        {
            Name "MarkAfter"
            Tags { "LightMode" = "LR2MarkAfter" }
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment AfterFrag
            #pragma multi_compile_instancing

            float4 _LR2MarkSize;

            float4 AfterFrag(Varyings i) : SV_Target
            {
                float2 p = i.uv - 0.5;
                float r = length(p);
                clip(_LensRadius - r);
                float scene = LR2SolidDistanceAt(i.positionCS.xy * _LR2MarkSize.zw);
                clip(scene - i.positionCS.w + 0.004);
                return float4(_CrosshairColor.rgb, Crosshair(p, LensEdge(r)) * LensOpen(saturate(r / max(0.001, _LensRadius))));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
