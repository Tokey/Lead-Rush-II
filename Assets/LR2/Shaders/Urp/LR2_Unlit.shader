// A surface that shows its colour as it is: reticles, screens, lines, glowing parts. Property names are those of HDRP/Unlit. The colour is
// meant as it should look on the screen, the glow (_EmissiveColor) is a real brightness in nits and follows the exposure.
Shader "LR2/Unlit"
{
    Properties
    {
        _UnlitColor("Colour", Color) = (1,1,1,1)
        _UnlitColorMap("Colour Map", 2D) = "white" {}
        [HDR] _EmissiveColor("Glow (nits)", Color) = (0,0,0,1)
        _EmissiveColorMap("Glow Map", 2D) = "white" {}
        [HideInInspector] _EmissiveColorLDR("Glow Colour", Color) = (0,0,0,1)
        [HideInInspector] _EmissiveIntensity("Glow Strength", Float) = 1
        [HideInInspector] _EmissiveIntensityUnit("Glow Unit", Float) = 0
        [HideInInspector] _UseEmissiveIntensity("Use Glow Strength", Float) = 0
        _EmissiveExposureWeight("Glow follows the exposure", Range(0,1)) = 1
        [ToggleUI] _AlphaCutoffEnable("Cut out", Float) = 0
        _AlphaCutoff("Cut off", Range(0,1)) = 0.5
        _AlphaRemapMin("Alpha Min", Float) = 0
        _AlphaRemapMax("Alpha Max", Float) = 1
        [Enum(Opaque,0,Transparent,1)] _SurfaceType("Surface", Float) = 0
        [Enum(Alpha,0,Additive,1,Premultiply,4)] _BlendMode("Blend", Float) = 0
        [ToggleUI] _EnableFogOnTransparent("Fog on transparent", Float) = 1
        _TransparentSortPriority("Sort Priority", Float) = 0
        [ToggleUI] _TransparentZWrite("Transparent writes depth", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTestTransparent("Depth Test", Float) = 4
        [ToggleUI] _DoubleSidedEnable("Double sided", Float) = 0
        [HideInInspector] _SrcBlend("", Float) = 1
        [HideInInspector] _DstBlend("", Float) = 0
        [HideInInspector] _AlphaSrcBlend("", Float) = 1
        [HideInInspector] _AlphaDstBlend("", Float) = 0
        [HideInInspector] _ZWrite("", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode("Cull", Float) = 2
        [HideInInspector] _MainTex("", 2D) = "white" {}
        [HideInInspector] _Color("", Color) = (1,1,1,1)
    }

    SubShader
    {
        PackageRequirements { "com.unity.render-pipelines.universal" : "17.0.0" }
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "UniversalMaterialType" = "Unlit" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend], [_AlphaSrcBlend] [_AlphaDstBlend]
            ZWrite [_ZWrite]
            ZTest [_ZTestTransparent]
            Cull [_CullMode]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            // scripts make such materials while the game runs, so every combination has to be in the built game
            #pragma multi_compile_local_fragment _ _SURFACE_TYPE_TRANSPARENT
            #pragma multi_compile_local _ _ALPHATEST_ON
            #pragma shader_feature_local_fragment _EMISSIVE_COLOR_MAP
            #include_with_pragmas "Assets/LR2/Shaders/Urp/LR2Keywords.hlsl"
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Assets/LR2/Shaders/Urp/LR2UnlitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float4 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = float4(TRANSFORM_TEX(i.uv, _UnlitColorMap), TRANSFORM_TEX(i.uv, _EmissiveColorMap));
                return o;
            }

            void Frag(Varyings i, out float4 outColor : SV_Target0
            #if defined(_WRITE_RENDERING_LAYERS)
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                LODFadeCrossFade(i.positionCS);
                float4 c = SampleBaseMap(i.uv.xy) * _UnlitColor;
                c.a = lerp(_AlphaRemapMin, _AlphaRemapMax, c.a);
            #if defined(_ALPHATEST_ON)
                clip(c.a - _AlphaCutoff);
            #endif
                float3 glow = _EmissiveColor.rgb;
            #if defined(_EMISSIVE_COLOR_MAP)
                glow *= SAMPLE_TEXTURE2D(_EmissiveColorMap, sampler_EmissiveColorMap, i.uv.zw).rgb;
            #endif
                float3 color = c.rgb + glow * lerp(1.0, GetPreExposureMultiplier(), _EmissiveExposureWeight);
                float alpha = 1.0;
            #if defined(_SURFACE_TYPE_TRANSPARENT)
                alpha = c.a;
                if (_BlendMode < 1.5) color *= alpha;
                if (_EnableFogOnTransparent > 0.5 && LR2HasFog()) color = MixVolumetricFog(color, alpha, _BlendMode > 0.5 && _BlendMode < 1.5 ? 2.0 : 1.0, true, i.positionCS);
            #endif
                outColor = float4(min(color, 65000.0), alpha);
            #if defined(_WRITE_RENDERING_LAYERS)
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_CullMode]
            ZClip [_ZClip]

            HLSLPROGRAM
            #define _SHADOW_CASTER_ZCLIP 1
            #pragma target 4.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_vertex _ _SHADOW_RECEIVER_NORMAL_BIAS
            #include "Assets/LR2/Shaders/Urp/LR2UnlitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_CullMode]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Assets/LR2/Shaders/Urp/LR2UnlitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull [_CullMode]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertNormals
            #pragma fragment FragNormals
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Assets/LR2/Shaders/Urp/LR2UnlitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };

            Varyings VertNormals(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = TRANSFORM_TEX(i.uv, _UnlitColorMap);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                return o;
            }

            void FragNormals(Varyings i, out float4 outNormal : SV_Target0
            #if defined(_WRITE_RENDERING_LAYERS)
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                LODFadeCrossFade(i.positionCS);
            #if defined(_ALPHATEST_ON)
                clip(lerp(_AlphaRemapMin, _AlphaRemapMax, SampleBaseMap(i.uv).a * _UnlitColor.a) - _AlphaCutoff);
            #endif
                outNormal = float4(PackNormalWSToTexture(normalize(i.normalWS)), 0.0);
            #if defined(_WRITE_RENDERING_LAYERS)
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG
            Cull [_CullMode]

            HLSLPROGRAM
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include "Assets/LR2/Shaders/Urp/LR2UnlitInput.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Utils/ObjectMotionVectors.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertMeta
            #pragma fragment FragMeta
            #pragma shader_feature EDITOR_VISUALIZATION
            #pragma shader_feature_local_fragment _EMISSIVE_COLOR_MAP
            #include "Assets/LR2/Shaders/Urp/LR2UnlitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MetaInput.hlsl"
            struct Attributes { float4 positionOS : POSITION; float2 uv0 : TEXCOORD0; float2 uv1 : TEXCOORD1; float2 uv2 : TEXCOORD2; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings VertMeta(Attributes i)
            {
                Varyings o;
                o.positionCS = UnityMetaVertexPosition(i.positionOS.xyz, i.uv1, i.uv2);
                o.uv = TRANSFORM_TEX(i.uv0, _EmissiveColorMap);
                return o;
            }
            float4 FragMeta(Varyings i) : SV_Target
            {
                MetaInput meta = (MetaInput)0;
                meta.Emission = _EmissiveColor.rgb;
            #if defined(_EMISSIVE_COLOR_MAP)
                meta.Emission *= SAMPLE_TEXTURE2D(_EmissiveColorMap, sampler_EmissiveColorMap, i.uv).rgb;
            #endif
                return UnityMetaFragment(meta);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
