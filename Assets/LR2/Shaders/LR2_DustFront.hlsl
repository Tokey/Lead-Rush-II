// For the shaders of particles, tracers and flames: how much of them is seen past the dust of destruction in front of them. The dust is in the
// picture already when they are drawn, so what stands behind it or in it must be dimmed by it. Once for each corner of a particle.
#ifndef LR2_DUST_FRONT_HLSL
#define LR2_DUST_FRONT_HLSL
Texture3D<float> _LR2DustDense0, _LR2DustDense1, _LR2DustDense2;
SamplerState sampler_LR2_LinearClamp;
float4 _LR2DustFrontBox[3];   // corner, w = 0: no cloud here, else 1 / size across
float4 _LR2DustFrontFrom[3], _LR2DustFrontTo[3];
float4 _LR2DustFrontInfo;     // x = clouds

float LR2DustAlong(Texture3D<float> dense, int k, float3 eye, float3 way)
{
    float3 inv = 1.0 / float3(abs(way.x) < 1e-5 ? 1e-5 : way.x, abs(way.y) < 1e-5 ? 1e-5 : way.y, abs(way.z) < 1e-5 ? 1e-5 : way.z);
    float3 a = (_LR2DustFrontFrom[k].xyz - eye) * inv, b = (_LR2DustFrontTo[k].xyz - eye) * inv, n0 = min(a, b), n1 = max(a, b);
    float t0 = max(max(n0.x, n0.y), max(n0.z, 0.0)), t1 = min(min(n1.x, n1.y), min(n1.z, 1.0));
    if (t1 <= t0) return 0.0;
    float s = _LR2DustFrontBox[k].w, sum = 0.0;
    for (int i = 0; i < 8; i++)
        sum += dense.SampleLevel(sampler_LR2_LinearClamp, (eye + way * lerp(t0, t1, (i + 0.5) / 8.0) - _LR2DustFrontBox[k].xyz) * float3(s, s * 2.0, s), 0);
    return sum * (t1 - t0) / 8.0 * length(way);
}

// eye and p: world positions
float LR2DustFront(float3 eye, float3 p)
{
    [branch] if (_LR2DustFrontInfo.x < 0.5) return 1.0;
    float deep = 0.0;
    [branch] if (_LR2DustFrontBox[0].w > 0.0) deep += LR2DustAlong(_LR2DustDense0, 0, eye, p - eye);
    [branch] if (_LR2DustFrontBox[1].w > 0.0) deep += LR2DustAlong(_LR2DustDense1, 1, eye, p - eye);
    [branch] if (_LR2DustFrontBox[2].w > 0.0) deep += LR2DustAlong(_LR2DustDense2, 2, eye, p - eye);
    return exp(-deep);
}
#endif
