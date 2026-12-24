// 12-23: shared by the shaders of the burning rubble (LR2BlastSite) and of burning clothes (LR2BurnFx). Nothing here has a memory: where a
// flame, a puff or a spark is follows from the time, the wind and numbers in the corners of a still mesh, so the processor does nothing in a
// frame and a replay shows the same fire. claude-opus-5-6
#ifndef LR2_SITE_FIRE
#define LR2_SITE_FIRE

float4 _LR2FireTime;        // x = match time in seconds (0 to 1024, then again), y = rain 0..1, z = wind in m/s, w = night 0..1
float4 _LR2FireDrift[16];   // how far the wind has carried what left k * 0.9 seconds ago (x, z), in metres
float4 _LR2FireWind;        // steady direction in xz (the map's wind zone): for patterns that move with the time, which a turning one would fling about
float4 _LR2FireLean;        // where the wind blows now, xz: what leans with it
float4 _LR2FireWet;         // what the rain has done to the fires so far, each 0..1 (LR2FireKit.Soak): x = flames, y = embers, z = steam
float4 _LR2FireRoof[16];    // per fire of one object (property block): x = 1 under a roof

/// 1 = the open sky is over this fire, 0 = a roof.
float SfOpen(float fire) { return 1.0 - _LR2FireRoof[(int)clamp(fire, 0.0, 15.0)].x; }
/// How far the rain has beaten down a flame of this fire, eased at both ends.
float SfWet(float open) { float x = saturate(_LR2FireWet.x * open); return x * x * (3.0 - 2.0 * x); }

float SfHash1(float n) { return frac(sin(n * 127.1 + 11.7) * 43758.5453); }
float SfHash2(float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.y); }
float SfHash3(float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }
float SfNoise1(float x) { float i = floor(x), f = x - i; f = f * f * (3.0 - 2.0 * f); return lerp(SfHash2(float2(i, 3.0)), SfHash2(float2(i + 1.0, 3.0)), f); }
float SfNoise2(float2 p)
{
    float2 i = floor(p), f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(SfHash2(i), SfHash2(i + float2(1, 0)), f.x), lerp(SfHash2(i + float2(0, 1)), SfHash2(i + float2(1, 1)), f.x), f.y);
}
float SfNoise3(float3 p)
{
    float3 i = floor(p), f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(SfHash3(i), SfHash3(i + float3(1, 0, 0)), f.x), lerp(SfHash3(i + float3(0, 1, 0)), SfHash3(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(SfHash3(i + float3(0, 0, 1)), SfHash3(i + float3(1, 0, 1)), f.x), lerp(SfHash3(i + float3(0, 1, 1)), SfHash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

/// How far the wind has carried what is this old (seconds).
float2 SfDrift(float age)
{
    float k = clamp(age / 0.9, 0.0, 14.99);
    int i = (int)k;
    return lerp(_LR2FireDrift[i].xz, _LR2FireDrift[i + 1].xz, k - i);
}

/// How far wind of this many m/s leans a flame of this width: metres sideways for each metre up, at most 0.52 (27 degrees, 30 in a gust). A stronger wind does
/// not lay it flat, it tears at it (the flames shake and break up more, see LR2_SiteFlames).
float SfLean(float wind, float wide) { return 0.52 * (1.0 - exp(-0.57 * wind / sqrt(max(wide, 0.12)))); }

/// The light of glowing soot on the screen. A fire is as bright as white paper in the sun and far brighter than anything in a dark yard, while
/// the eye follows the yard: so its light grows slower than the exposure does, and it neither fades out by day nor burns out at night.
float FireGain() { return clamp(1.45 * pow(max(5000.0 * GetCurrentExposureMultiplier(), 1e-4), 0.20), 1.1, 3.0); }

/// Colour of glowing soot; t = 1 is the middle of an open flame (about 1200 degrees), 0 is dull red.
float3 SfGlow(float t)
{
    t = saturate(t / 1.5);
    return float3(1.0, 0.13 + 0.42 * t + 0.05 * t * t, 0.012 + 0.13 * t * t);
}

float EyeOf(float3 positionRWS) { return -TransformWorldToView(positionRWS).z; }
float SceneEye(float2 px) { return LinearEyeDepth(LoadCameraDepth(uint2(px)), _ZBufferParams); }

#endif
