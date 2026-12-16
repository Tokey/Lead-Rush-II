// B254: HDRP's DecalProperties.hlsl with the height field of a bullet hole (see LR2_DecalHole.hlsl). Same include guard on purpose.
#ifndef UNITY_DECALPROPERTIES_INCLUDED
#define UNITY_DECALPROPERTIES_INCLUDED

TEXTURE2D(_BaseColorMap);
SAMPLER(sampler_BaseColorMap);
TEXTURE2D(_NormalMap);
SAMPLER(sampler_NormalMap);
TEXTURE2D(_MaskMap);
SAMPLER(sampler_MaskMap);
TEXTURE2D(_EmissiveColorMap);
SAMPLER(sampler_EmissiveColorMap);
// Own names on purpose: HDRP copies _BaseColorMap, _NormalMap and _MaskMap of every decal into one shared texture for glass and
// ray tracing. That texture has no room for these sets, and a decal that does not fit is drawn there as a flat rectangle.
TEXTURE2D(_HoleColorMap);
SAMPLER(sampler_HoleColorMap);
TEXTURE2D(_HoleNormalMap);
TEXTURE2D(_HoleMaskMap);
TEXTURE2D(_HoleHeightMap);
SAMPLER(sampler_HoleHeightMap);

CBUFFER_START(UnityPerMaterial)

float _NormalBlendSrc;
float _MaskBlendSrc;
float _DecalBlend;
float4 _BaseColor;
float3 _EmissiveColor;
float _EmissiveExposureWeight;
int   _DecalMeshBiasType;
float _DecalMeshDepthBias;
float _DecalMeshViewBias;
float _MetallicRemapMin;
float _MetallicRemapMax;
float _SmoothnessRemapMin;
float _SmoothnessRemapMax;
float _AORemapMin;
float _AORemapMax;
float _DecalMaskMapBlueScale;

float _Smoothness;
float _AO;
float _Metallic;

float4 _HoleHeightMap_TexelSize;
float _HoleDepth;      // deepest point, as a share of the decal's width
float _HoleRise;       // highest point above the wall, as a share of the decal's width
float _HoleFade;       // the view ray is followed up to this distance (m)
float _HoleOcclusion;

CBUFFER_END

// Following three variables are feeded by the C++ Editor for Scene selection
#ifdef SCENEPICKINGPASS
float4 _SelectionID;
#endif

#endif
