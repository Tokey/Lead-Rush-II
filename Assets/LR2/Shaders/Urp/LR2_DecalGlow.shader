// The same as LR2/Decal for decals that also glow (hot impact marks). A shader of its own, because URP draws every decal twice whose shader
// has the glow pass.
Shader "LR2/Decal Glow"
{
    Properties
    {
        [MainColor] _BaseColor("Colour", Color) = (1,1,1,1)
        [MainTexture] _BaseColorMap("Colour Map", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        _MaskMap("Mask Map", 2D) = "white" {}
        _DecalBlend("Strength", Range(0,1)) = 1
        _NormalBlendSrc("Normal strength from (0 colour, 1 mask)", Float) = 0
        _MaskBlendSrc("Mask strength from (0 colour, 1 mask)", Float) = 1
        _DrawOrder("Draw Order", Int) = 0
        [HDR] _EmissiveColor("Glow (nits)", Color) = (0,0,0,1)
        [HideInInspector] _EmissiveColorLDR("", Color) = (0,0,0,1)
        _EmissiveColorMap("Glow Map", 2D) = "white" {}
        [HideInInspector] _EmissiveIntensityUnit("", Float) = 0
        [HideInInspector] _UseEmissiveIntensity("", Float) = 0
        [HideInInspector] _EmissiveIntensity("", Float) = 1
        _EmissiveExposureWeight("Glow follows the exposure", Range(0,1)) = 1
        _MetallicRemapMin("", Float) = 0
        _MetallicRemapMax("", Float) = 1
        _SmoothnessRemapMin("", Float) = 0
        _SmoothnessRemapMax("", Float) = 1
        _AORemapMin("", Float) = 0
        _AORemapMax("", Float) = 1
        _DecalMaskMapBlueScale("", Range(0,1)) = 1
        _Smoothness("Smoothness", Range(0,1)) = 0.5
        _Metallic("Metallic", Range(0,1)) = 0
        _AO("Occlusion", Range(0,1)) = 1
        [ToggleUI] _AffectAlbedo("Colour", Float) = 1
        [ToggleUI] _AffectNormal("Normal", Float) = 1
        [ToggleUI] _AffectAO("Occlusion", Float) = 0
        [ToggleUI] _AffectMetal("Metal", Float) = 1
        [ToggleUI] _AffectSmoothness("Smoothness", Float) = 1
        [ToggleUI] _AffectEmission("Glow", Float) = 0
    }

    HLSLINCLUDE
    #pragma target 4.5
    #pragma shader_feature_local_fragment _COLORMAP
    #pragma shader_feature_local_fragment _MASKMAP
    #pragma shader_feature_local_fragment _NORMALMAP
    #pragma shader_feature_local_fragment _EMISSIVEMAP
    #pragma shader_feature_local_fragment _MATERIAL_AFFECTS_ALBEDO
    #pragma shader_feature_local_fragment _MATERIAL_AFFECTS_NORMAL
    #pragma shader_feature_local_fragment _MATERIAL_AFFECTS_MASKMAP
    #pragma multi_compile_instancing
    ENDHLSL

    SubShader
    {
        PackageRequirements { "com.unity.render-pipelines.universal" : "17.0.0" }
        Tags { "RenderPipeline" = "UniversalPipeline" "PreviewType" = "Plane" }

        Pass
        {
            Name "DBufferProjector"
            Tags { "LightMode" = "DBufferProjector" }
            Cull Front
            ZTest Greater
            ZWrite Off
            Blend 0 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 1 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            Blend 2 SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex LR2DecalVert
            #pragma fragment LR2DecalFrag
            #pragma multi_compile_fragment _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _DECAL_LAYERS
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Assets/LR2/Shaders/Urp/LR2Decal.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DecalProjectorForwardEmissive"
            Tags { "LightMode" = "DecalProjectorForwardEmissive" }
            Cull Front
            ZTest Greater
            ZWrite Off
            Blend 0 One One

            HLSLPROGRAM
            #pragma vertex LR2DecalVert
            #pragma fragment LR2DecalFragGlow
            #pragma multi_compile_fragment _ _DECAL_LAYERS
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_fragment _ _EXPOSURE
            #define LR2_DECAL_GLOW 1
            #include "Assets/LR2/Shaders/Urp/LR2Decal.hlsl"
            ENDHLSL
        }
    }
    FallBack Off
}
