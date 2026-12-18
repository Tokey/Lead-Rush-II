// B254: what makes a bullet hole look like a hole. Tells LR2DecalPasses.hlsl what stands at a point of the wall.
//
// The decal keeps a height field (_HoleHeightMap). The view ray is followed through it, so the pit moves behind its own rim when
// the player walks past, the far wall of the crater shows and the near one hides. The surface that is hit gives the colour, the
// normal, the metal and the smoothness. A second short ray goes to the sun, so the rim throws a shadow into the crater.
// Nothing is added to the mesh: the hole sits on whatever the camera really sees, also where a wall's picture lies a little
// behind its collider.

#ifndef LR2_DECAL_HOLE_INCLUDED
#define LR2_DECAL_HOLE_INCLUDED

#include "Assets/LR2/Shaders/Urp/LR2DecalPasses.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

// Own names for the pictures of the hole, from the time when the render pipeline copied _BaseColorMap and its neighbours elsewhere.
TEXTURE2D(_HoleColorMap);   SAMPLER(sampler_HoleColorMap);
TEXTURE2D(_HoleNormalMap);
TEXTURE2D(_HoleMaskMap);
TEXTURE2D(_HoleHeightMap);  SAMPLER(sampler_HoleHeightMap);

CBUFFER_START(UnityPerMaterial)
float4 _BaseColor;
float4 _HoleHeightMap_TexelSize;
float _MetallicRemapMin;
float _MetallicRemapMax;
float _SmoothnessRemapMin;
float _SmoothnessRemapMax;
float _HoleDepth;      // deepest point, as a share of the decal's width
float _HoleRise;       // highest point above the wall, as a share of the decal's width
float _HoleFade;       // the view ray is followed up to this distance (m)
float _HoleOcclusion;
CBUFFER_END

float4 _LR2SunDir;          // xyz: towards the sun (world), w: 1 outside, less under a roof. Set by LR2ParticleLightSync.

// Height above the wall in uv units of the atlas (negative = into the wall).
float LR2HoleHeight(float2 uv, float uvPerSize, float lod)
{
    float h = SAMPLE_TEXTURE2D_LOD(_HoleHeightMap, sampler_HoleHeightMap, uv, lod).r;
    return lerp(-_HoleDepth, _HoleRise, h) * uvPerSize;
}

void LR2DecalSurface(LR2DecalPoint at, out DecalSurfaceData surfaceData)
{
    surfaceData = (DecalSurfaceData)0;
    float3 V = at.V;
    float fadeFactor = at.fade;
    float2 uvScale = at.uvScale, uvBias = at.uvOffset;
    float2 uv0 = at.uv * uvScale + uvBias;
    float3x3 toWorld = at.toWorld;                                   // columns: u, v, out of the wall

    // Only faces that look the same way as the wall that was hit: without this a large decal also paints the side of a door
    // frame or the ground in front of the wall. The face direction comes from the depth of the nearer neighbours.
    float2 p = at.pixel;
    float d0 = at.deviceDepth;
    float3 w0 = at.positionWS;
    float dl = LoadSceneDepth(p - float2(1, 0)), dr = LoadSceneDepth(p + float2(1, 0));
    float du = LoadSceneDepth(p - float2(0, 1)), dd = LoadSceneDepth(p + float2(0, 1));
    float sx = abs(dr - d0) < abs(dl - d0) ? 1.0 : -1.0, sy = abs(dd - d0) < abs(du - d0) ? 1.0 : -1.0;
    float3 wx = ComputeWorldSpacePosition((p + float2(sx, 0)) * _ScreenSize.zw, sx > 0 ? dr : dl, UNITY_MATRIX_I_VP);
    float3 wy = ComputeWorldSpacePosition((p + float2(0, sy)) * _ScreenSize.zw, sy > 0 ? dd : du, UNITY_MATRIX_I_VP);
    float3 stepX = (wx - w0) * sx, stepY = (wy - w0) * sy;           // world step of one pixel right / down, on this surface
    float3 outward = mul(toWorld, float3(0, 0, 1));
    float3 face = cross(stepX, stepY);
    face *= dot(face, V) < 0 ? -1.0 : 1.0;
    fadeFactor *= smoothstep(0.45, 0.70, dot(normalize(face + outward * 1e-9), outward));

    // Gradients from the same steps: no wrong mip where the decal crosses the edge of something in front of it.
    float3 axisU = mul((float3x3)GetWorldToObjectMatrix(), stepX), axisV = mul((float3x3)GetWorldToObjectMatrix(), stepY);
    float2 gx = axisU.xz * uvScale, gy = axisV.xz * uvScale;
    float texels = max(length(gx), length(gy)) * _HoleHeightMap_TexelSize.z;
    float lod = max(0.0, log2(max(texels, 1e-5)));

    // The view ray through the height field.
    float3 view = mul(V, toWorld);                                   // in the decal's own directions
    view.z = max(view.z, 0.22);                                      // at very flat angles the hole would smear over the wall
    float near = saturate((_HoleFade - at.linearDepth) / (_HoleFade * 0.35));
    float uvPer = uvScale.x;
    float2 lo = uvBias + 0.004, hi = uvBias + uvScale - 0.004;       // stay inside this hit's part of the atlas
    float2 uv = uv0;
    float2 slope = -view.xy / view.z;                                // uv travelled per unit of depth
    float top = _HoleRise * uvPer, bottom = -_HoleDepth * uvPer;

    UNITY_BRANCH
    if (near > 0.0 && fadeFactor > 0.0 && top - bottom > 1e-5)          // a flat mark (soot, mud) has no height field
    {
        // one step for about two texels on the way through, so a far or a frontal hole costs little
        int steps = clamp((int)ceil(length(slope) * (top - bottom) * _HoleHeightMap_TexelSize.z * 0.6 / exp2(lod)), 4, 36);
        // interleaved noise breaks up the last bit of stepping; TAA averages it
        float jitter = InterleavedGradientNoise(p, fmod(_LR2Frame, 8.0));
        float stepZ = (top - bottom) / steps;
        float z = top - stepZ * jitter * 0.5, zLast = top, hLast = bottom;
        [loop] for (int i = 0; i < steps; i++)
        {
            float h = LR2HoleHeight(clamp(uv0 - slope * z, lo, hi), uvPer, lod);
            if (h >= z)
            {
                float a = zLast - hLast, b = h - z;                  // the crossing between the last two steps
                z = lerp(zLast, z, saturate(a / max(a + b, 1e-6)));
                break;
            }
            zLast = z;
            hLast = h;
            z -= stepZ;
        }
        z = clamp(z, bottom, top);
        uv = clamp(uv0 - slope * z * near, lo, hi);
    }

    float4 base = SAMPLE_TEXTURE2D_GRAD(_HoleColorMap, sampler_HoleColorMap, uv, gx, gy) * _BaseColor;
    float4 mask = SAMPLE_TEXTURE2D_GRAD(_HoleMaskMap, sampler_HoleColorMap, uv, gx, gy);
    float alpha = base.a * fadeFactor;

    // The rim's shadow inside the crater.
    float3 sun = mul(_LR2SunDir.xyz, toWorld);
    float shade = 1.0;
    UNITY_BRANCH
    if (near > 0.0 && alpha > 0.02 && sun.z > 0.02 && top - bottom > 1e-5)
    {
        float2 go = sun.xy / max(sun.z, 0.18);
        float h0 = LR2HoleHeight(uv, uvPer, lod);
        float reach = top - h0, block = 0.0;
        [unroll] for (int k = 1; k <= 8; k++)
        {
            float t = reach * (k - 0.5 * InterleavedGradientNoise(p, fmod(_LR2Frame + 3.0, 8.0))) / 8.0;
            block = max(block, (LR2HoleHeight(clamp(uv + go * t, lo, hi), uvPer, lod) - h0 - t) / (0.06 * reach + 0.0012 * uvPer + t * 0.25));
        }
        shade = 1.0 - saturate(block) * lerp(0.5, 0.75, saturate(_LR2SunDir.w)) * near;
    }

    surfaceData.baseColor = float4(base.rgb * shade, alpha);

    surfaceData.metallic = lerp(_MetallicRemapMin, _MetallicRemapMax, mask.r);
    surfaceData.occlusion = lerp(1.0, mask.g, _HoleOcclusion) * lerp(1.0, shade, 0.35);
    surfaceData.smoothness = lerp(_SmoothnessRemapMin, _SmoothnessRemapMax, mask.a);
    surfaceData.MAOSAlpha = alpha;                                   // where the colour covers
    surfaceData.normalWS.xyz = normalize(mul(toWorld, UnpackNormalMapRGorAG(SAMPLE_TEXTURE2D_GRAD(_HoleNormalMap, sampler_HoleColorMap, uv, gx, gy), 1.0)));
    surfaceData.normalWS.w = mask.b * fadeFactor;
}

#endif
