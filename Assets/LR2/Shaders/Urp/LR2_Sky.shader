// A photographed sky (HDRI cube) as skybox, in real light units, with the clouds of bad weather in front of it.
Shader "LR2/Sky"
{
    Properties
    {
        [NoScaleOffset] _SkyCube("Sky (HDR)", Cube) = "black" {}
        _SkyTurn("", Vector) = (1,0,0,0)
        _SkyTint("", Vector) = (1,1,1,1)
        _CloudShape("", Vector) = (1100,2000,0,0)
        _CloudWind("", Vector) = (0,0,0,0.8)
        _CloudLight("", Vector) = (1,1,0.6,0)
        _CloudSun("", Vector) = (0,0,0,0)
        _CloudToSun("", Vector) = (0,1,0,0)
    }
    SubShader
    {
        PackageRequirements { "com.unity.render-pipelines.universal" : "17.0.0" }
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ PRE_EXPOSE_SKY
            #pragma multi_compile_fragment _ _EXPOSURE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareExposureTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
            #include "Assets/LR2/Shaders/Urp/LR2Sky.hlsl"

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.dir = i.positionOS.xyz;
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
            #if defined(PRE_EXPOSE_SKY)
                float3 light = LR2WholeSky(normalize(i.dir), InterleavedGradientNoise(i.positionCS.xy, int(_LR2CloudExtra.y)), 32.0);
            #else
                float3 light = LR2WholeSky(normalize(i.dir), 0.5, 20.0);
            #endif
            #if defined(PRE_EXPOSE_SKY)
                return float4(min(light * GetPreExposureMultiplier(), HALF_MAX), 1.0);
            #else
                // pictures for the ambient light and the probes: the disc of the sun would not fit into half floats
                return float4(min(light, 60000.0), 1.0);
            #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
