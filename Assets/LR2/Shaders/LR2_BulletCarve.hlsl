// The tunnels of the last rounds through smoke cards (LR2_SiteSmoke, LR2_ParticleLit), worked out for each pixel. LR2ParticleLightSync sets
// the globals, the newest round first.
#ifndef LR2_BULLET_CARVE_HLSL
#define LR2_BULLET_CARVE_HLSL

#define SMOKE_SHOTS 16                  // LR2ParticleLightSync.MaxSmokeShots
float4 _LR2SmokeShotA[SMOKE_SHOTS]; // xyz = world start, w = tunnel radius (m)
float4 _LR2SmokeShotB[SMOKE_SHOTS]; // xyz = world end, w = openness (0..1)
int _LR2SmokeShotCount;

// For the world position pWS: x = the share of the smoke that is left, y = how much the smoke pushed aside adds to it (1 = nothing).
// noise01 (0..1) makes the edge ragged.
float2 LR2SmokeBulletCarve(float3 pWS, float noise01)
{
    float open = 1.0;
    float rim = 0.0;
    int count = min(_LR2SmokeShotCount, SMOKE_SHOTS);
    [loop] for (int k = 0; k < count && open > 0.02; k++)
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
        // low and wide, far less than was taken out: a rim that adds as much as the hole takes hides the hole
        rim += strength * 0.16 * exp(-(d2 - 2.0) * (d2 - 2.0) * 0.55);
    }
    return float2(saturate(open), 1.0 + min(rim, 0.6));
}

#endif
