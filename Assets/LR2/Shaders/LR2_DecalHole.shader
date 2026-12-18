// B254: a decal with depth, for bullet damage. The surface comes from LR2_DecalHole.hlsl.
Shader "LR2/DecalHole"
{
    Properties
    {
        [MainColor] _BaseColor("Colour", Color) = (1,1,1,1)
        _HoleColorMap("Hole colour, alpha covers the surface", 2D) = "black" {}
        _HoleNormalMap("Hole normals", 2D) = "bump" {}
        _HoleMaskMap("Hole metal, occlusion, normal cover, smoothness", 2D) = "black" {}
        _HoleHeightMap("Height (0 = deepest, 1 = highest)", 2D) = "white" {}
        _HoleDepth("Deepest point / decal width", Float) = 0.05
        _HoleRise("Highest point / decal width", Float) = 0.0
        _HoleFade("View ray up to this distance (m)", Float) = 14
        _HoleOcclusion("Occlusion in the hole", Range(0.0, 1.0)) = 1.0
        _DrawOrder("Draw Order", Int) = 0
        // a stain leaves the relief, the metal and the occlusion of the ground alone: the builder sets the last two to 0 for it
        [HideInInspector] _DecalColorMask0("Writes colour", Int) = 15
        [HideInInspector] _DecalColorMask1("Writes normals", Int) = 15
        [HideInInspector] _DecalColorMask2("Writes metal, occlusion, smoothness", Int) = 15
        _MetallicRemapMin("Metallic Min", Float) = 0.0
        _MetallicRemapMax("Metallic Max", Float) = 1.0
        _SmoothnessRemapMin("Smoothness Min", Float) = 0.0
        _SmoothnessRemapMax("Smoothness Max", Float) = 1.0
    }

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
            ColorMask [_DecalColorMask0]
            ColorMask [_DecalColorMask1] 1
            ColorMask [_DecalColorMask2] 2

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex LR2DecalVert
            #pragma fragment LR2DecalFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _DECAL_LAYERS
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Assets/LR2/Shaders/LR2_DecalHole.hlsl"
            ENDHLSL
        }
    }
    FallBack Off
}
