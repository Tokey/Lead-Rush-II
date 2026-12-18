// The material of nearly everything in the game: maps, guns, soldiers. Property names and meaning are those of HDRP/Lit, the light is
// calculated in LR2Lighting.hlsl, everything else comes from URP.
Shader "LR2/Lit"
{
    Properties
    {
        _BaseColor("Colour", Color) = (1,1,1,1)
        _BaseColorMap("Colour Map", 2D) = "white" {}
        [HideInInspector] _BaseColorMap_MipInfo("", Vector) = (0,0,0,0)
        _Metallic("Metallic", Range(0,1)) = 0
        _Smoothness("Smoothness", Range(0,1)) = 0.5
        _MaskMap("Mask Map (metallic, occlusion, detail, smoothness)", 2D) = "white" {}
        _MetallicRemapMin("Metallic Min", Float) = 0
        _MetallicRemapMax("Metallic Max", Float) = 1
        _SmoothnessRemapMin("Smoothness Min", Float) = 0
        _SmoothnessRemapMax("Smoothness Max", Float) = 1
        _AlphaRemapMin("Alpha Min", Float) = 0
        _AlphaRemapMax("Alpha Max", Float) = 1
        _AORemapMin("Occlusion Min", Float) = 0
        _AORemapMax("Occlusion Max", Float) = 1
        _NormalMap("Normal Map", 2D) = "bump" {}
        _NormalScale("Normal Strength", Range(0,8)) = 1
        _DetailMap("Detail Map (colour, normal y, smoothness, normal x)", 2D) = "linearGrey" {}
        _DetailAlbedoScale("Detail Colour", Range(0,2)) = 1
        _DetailNormalScale("Detail Normal", Range(0,2)) = 1
        _DetailSmoothnessScale("Detail Smoothness", Range(0,2)) = 1
        [ToggleUI] _LinkDetailsWithBase("Detail follows the tiling of the base", Float) = 1
        _SpecularColor("Specular Colour", Color) = (1,1,1,1)
        _SpecularColorMap("Specular Colour Map", 2D) = "white" {}
        [ToggleUI] _EnergyConservingSpecularColor("Specular colour darkens the base", Float) = 1
        _CoatMask("Varnish", Range(0,1)) = 0
        _CoatMaskMap("Varnish Map", 2D) = "white" {}
        [HDR] _EmissiveColor("Glow (nits)", Color) = (0,0,0,1)
        _EmissiveColorMap("Glow Map", 2D) = "white" {}
        [HideInInspector] _EmissiveColorLDR("Glow Colour", Color) = (0,0,0,1)
        [HideInInspector] _EmissiveIntensity("Glow Strength", Float) = 1
        [HideInInspector] _EmissiveIntensityUnit("Glow Unit", Float) = 0
        [HideInInspector] _UseEmissiveIntensity("Use Glow Strength", Float) = 0
        [ToggleUI] _AlbedoAffectEmissive("Glow takes the base colour", Float) = 0
        _EmissiveExposureWeight("Glow follows the exposure", Range(0,1)) = 1
        [ToggleUI] _AlphaCutoffEnable("Cut out", Float) = 0
        _AlphaCutoff("Cut off", Range(0,1)) = 0.5
        [Enum(Opaque,0,Transparent,1)] _SurfaceType("Surface", Float) = 0
        [Enum(Alpha,0,Additive,1,Premultiply,4)] _BlendMode("Blend", Float) = 0
        [ToggleUI] _EnableBlendModePreserveSpecularLighting("Reflections stay on clear parts", Float) = 1
        [ToggleUI] _EnableFogOnTransparent("Fog on transparent", Float) = 1
        _TransparentSortPriority("Sort Priority", Float) = 0
        [Enum(None,0,Planar,1,Sphere,2,Thin,3)] _RefractionModel("Refraction", Float) = 0
        _Ior("Index of Refraction", Range(1,2.5)) = 1.5
        _Thickness("Thickness", Range(0,1)) = 1
        _TransmittanceColor("Tint of what is behind", Color) = (1,1,1,1)
        _ATDistance("Tint Distance", Float) = 1
        [ToggleUI] _DoubleSidedEnable("Double sided", Float) = 0
        [Enum(Flip,0,Mirror,1,None,2)] _DoubleSidedNormalMode("Back side normal", Float) = 1
        [HideInInspector] _DoubleSidedConstants("", Vector) = (1,1,-1,0)
        [Enum(UV0,0,UV1,1,Planar,4,Triplanar,5)] _UVBase("Mapping", Float) = 0
        _TexWorldScale("World Scale", Float) = 1
        [ToggleUI] _ObjectSpaceUVMapping("Projection moves with the object", Float) = 0
        [HideInInspector] _UVMappingMask("", Color) = (1,0,0,0)
        [Enum(UV0,0,UV1,1)] _UVDetail("Detail UV", Float) = 0
        [HideInInspector] _UVDetailsMappingMask("", Color) = (1,0,0,0)
        [Enum(UV0,0,UV1,1)] _UVEmissive("Glow UV", Float) = 0
        [HideInInspector] _UVMappingMaskEmissive("", Color) = (1,0,0,0)
        [Enum(Standard,1,Specular Colour,4)] _MaterialID("Material", Float) = 1
        [ToggleUI] _SupportDecals("Decals", Float) = 1
        [ToggleUI] _ReceivesShadows("Receives Shadows", Float) = 1
        [ToggleUI] _ReceivesSSR("Screen Reflections", Float) = 1
        [ToggleUI] _EnableGeometricSpecularAA("Steady highlights on curved edges", Float) = 0
        _SpecularAAScreenSpaceVariance("Highlight Width", Range(0,1)) = 0.1
        _SpecularAAThreshold("Highlight Limit", Range(0,1)) = 0.2
        [HideInInspector] _SrcBlend("", Float) = 1
        [HideInInspector] _DstBlend("", Float) = 0
        [HideInInspector] _AlphaSrcBlend("", Float) = 1
        [HideInInspector] _AlphaDstBlend("", Float) = 0
        [HideInInspector] _ZWrite("", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _CullMode("Cull", Float) = 2
        // names the light baker and a few engine parts look for
        [HideInInspector] _MainTex("", 2D) = "white" {}
        [HideInInspector] _Color("", Color) = (1,1,1,1)
    }

    SubShader
    {
        PackageRequirements { "com.unity.render-pipelines.universal" : "17.0.0" }
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend], [_AlphaSrcBlend] [_AlphaDstBlend]
            ZWrite [_ZWrite]
            Cull [_CullMode]

            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex LR2Vert
            #pragma fragment LR2FragForward
            #pragma shader_feature_local_fragment _NORMALMAP
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local_fragment _DETAIL_MAP
            #pragma shader_feature_local_fragment _MAPPING_TRIPLANAR
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _DOUBLESIDED_ON
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _REFRACTION_THIN
            #pragma shader_feature_local_fragment _EMISSIVE_COLOR_MAP
            #pragma shader_feature_local_fragment _SPECULARCOLORMAP
            #pragma shader_feature_local_fragment _MATERIAL_FEATURE_SPECULAR_COLOR
            #pragma shader_feature_local_fragment _MATERIAL_FEATURE_CLEAR_COAT
            #pragma shader_feature_local_fragment _ENABLE_GEOMETRIC_SPECULAR_AA
            #pragma shader_feature_local_fragment _SCREENSPACEREFLECTIONS_OFF
            #include_with_pragmas "Assets/LR2/Shaders/Urp/LR2Keywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #define LR2_PASS_FORWARD 1
            // the screen reflections belong to what is behind a transparent surface, not to the surface
            #if defined(_SURFACE_TYPE_TRANSPARENT) && !defined(_SCREENSPACEREFLECTIONS_OFF)
                #define _SCREENSPACEREFLECTIONS_OFF 1
            #endif
            #include "Assets/LR2/Shaders/Urp/LR2LitPasses.hlsl"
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
            #pragma target 5.0
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_vertex _ _SHADOW_RECEIVER_NORMAL_BIAS
            #include "Assets/LR2/Shaders/Urp/LR2LitInput.hlsl"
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
            #pragma target 5.0
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "Assets/LR2/Shaders/Urp/LR2LitInput.hlsl"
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
            #pragma target 5.0
            #pragma vertex LR2Vert
            #pragma fragment LR2FragDepthNormals
            #pragma shader_feature_local_fragment _NORMALMAP
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local_fragment _DETAIL_MAP
            #pragma shader_feature_local_fragment _MAPPING_TRIPLANAR
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _DOUBLESIDED_ON
            #pragma shader_feature_local_fragment _ENABLE_GEOMETRIC_SPECULAR_AA
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ _WRITE_SMOOTHNESS
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #define LR2_PASS_DEPTH_NORMALS 1
            #include "Assets/LR2/Shaders/Urp/LR2LitPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG
            Cull [_CullMode]

            HLSLPROGRAM
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include "Assets/LR2/Shaders/Urp/LR2LitInput.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Utils/ObjectMotionVectors.hlsl"
            ENDHLSL
        }

        // colour and glow of the material for the light that bounces off it
        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }
            Cull Off

            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex LR2VertMeta
            #pragma fragment LR2FragMeta
            #pragma shader_feature EDITOR_VISUALIZATION
            #pragma shader_feature_local_fragment _NORMALMAP
            #pragma shader_feature_local_fragment _MASKMAP
            #pragma shader_feature_local_fragment _DETAIL_MAP
            #pragma shader_feature_local_fragment _MAPPING_TRIPLANAR
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _DOUBLESIDED_ON
            #pragma shader_feature_local_fragment _EMISSIVE_COLOR_MAP
            #include "Assets/LR2/Shaders/Urp/LR2LitMeta.hlsl"
            ENDHLSL
        }
    }
    FallBack Off
}
