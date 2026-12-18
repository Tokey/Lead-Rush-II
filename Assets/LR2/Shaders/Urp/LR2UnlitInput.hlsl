#ifndef LR2_UNLIT_INPUT_INCLUDED
#define LR2_UNLIT_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"

TEXTURE2D(_UnlitColorMap);      SAMPLER(sampler_UnlitColorMap);
TEXTURE2D(_EmissiveColorMap);   SAMPLER(sampler_EmissiveColorMap);

CBUFFER_START(UnityPerMaterial)
float4 _UnlitColorMap_ST;
float4 _EmissiveColorMap_ST;
float4 _UnlitColor;
float4 _EmissiveColor;
float _EmissiveExposureWeight;
float _AlphaCutoff;
float _AlphaRemapMin;
float _AlphaRemapMax;
float _BlendMode;
float _EnableFogOnTransparent;
CBUFFER_END

#define _BaseMap_ST _UnlitColorMap_ST
#define _BaseColor _UnlitColor
#define _Cutoff _AlphaCutoff
half4 SampleBaseMap(float2 uv) { return SAMPLE_TEXTURE2D(_UnlitColorMap, sampler_UnlitColorMap, uv); }

#endif
