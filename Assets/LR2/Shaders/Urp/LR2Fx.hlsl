#ifndef LR2_FX_INCLUDED
#define LR2_FX_INCLUDED

// What the effect shaders of the game need from the render pipeline. Positions are plain world positions.
// An effect whose light is a real brightness (nits) multiplies it with GetPreExposureMultiplier() and has "#pragma multi_compile _ _EXPOSURE";
// one that does not shows the same on the screen in a dark room and in sunlight.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareExposureTexture.hlsl"

// Distance along the view of the solid surface at a pixel of the picture that is being drawn.
float LR2SolidDistance(float4 positionCS) { return LinearEyeDepth(LoadSceneDepth(uint2(positionCS.xy)), _ZBufferParams); }

// The same for a place in a picture of another size (behind the upscaler, for the frame presenter). uv: 0..1, the origin is the one of the pixels.
float LR2SolidDistanceAt(float2 uv) { return LinearEyeDepth(SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_PointClamp, uv, 0).r, _ZBufferParams); }

// From the eye to a point.
float3 LR2FromEye(float3 positionWS) { return positionWS - GetCameraPositionWS(); }

// View and projection without the shift of the temporal anti-aliasing (LR2RenderFeature), for what is drawn on the finished picture.
float4x4 _LR2SteadyVP;

#endif
