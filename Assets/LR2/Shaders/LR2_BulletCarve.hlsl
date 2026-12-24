// CS2-style analytic bullet tunnels for smoke columns and lingering smoke cards (fed by LR2ParticleLightSync).
#ifndef LR2_BULLET_CARVE_HLSL
#define LR2_BULLET_CARVE_HLSL

#define SMOKE_SHOTS 16
float4 _LR2SmokeShotA[SMOKE_SHOTS]; // xyz = world start, w = tunnel radius (m)
float4 _LR2SmokeShotB[SMOKE_SHOTS]; // xyz = world end, w = openness (0..1)
int _LR2SmokeShotCount;

// Returns float2(openMul, rimScale) for world position pWS and organic noise01 in [0..1].
float2 LR2SmokeBulletCarve(float3 pWS, float noise01)
{
    [branch] if (_LR2SmokeShotCount <= 0) return float2(1.0, 1.0);
    float open = 1.0;
    float rim = 0.0;
    int count = min(_LR2SmokeShotCount, SMOKE_SHOTS);
    [loop] for (int k = 0; k < count; k++)
    {
        float3 a = _LR2SmokeShotA[k].xyz;
        float3 ab = _LR2SmokeShotB[k].xyz - a;
        float3 ap = pWS - a;
        float3 o = ap - ab * saturate(dot(ap, ab) / max(dot(ab, ab), 1e-4));
        float r = _LR2SmokeShotA[k].w * (0.60 + 0.80 * noise01);
        float d2 = dot(o, o) / max(r * r, 1e-5);
        if (d2 > 5.5) continue;
        float strength = _LR2SmokeShotB[k].w;
        open *= 1.0 - strength * exp(-d2 * d2 * 0.82);
        rim += strength * 1.05 * exp(-(d2 - 1.85) * (d2 - 1.85) * 1.1);
    }
    return float2(saturate(open), 1.0 + min(rim, 1.55));
}

#endif
