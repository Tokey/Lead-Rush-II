// The two halves of LR2_GroundHaze.shader: FOG_PICTURE = the walk through the layer, FOG_AIR = the air on the map of the floor.
#ifndef LR2_GROUND_HAZE_HLSL
#define LR2_GROUND_HAZE_HLSL

#define FOG_CELLS 320.0
#define FOG_LINES 48
#define FOG_LAMPS 36
#define FOG_SMOKES 24
#define FOG_ROUNDS 24              // LR2GroundHaze.MaxRounds
#define FOG_NEAR 8                 // tunnels one line of sight takes: the first of the list that it meets, so the newest
#define FOG_BLASTS 4               // LR2GroundHaze.MaxBlasts

// ------------------------------------------------------------------------------------------------ the picture
#ifdef FOG_PICTURE
#define SHADOW_USE_DEPTH_BIAS 0
#define SHADOW_AUTO_FLIP_NORMAL 0
#define PUNCTUAL_SHADOW_ULTRA_LOW
#define DIRECTIONAL_SHADOW_ULTRA_LOW
#define AREA_SHADOW_LOW
#define LIGHTLOOP_DISABLE_TILE_AND_CLUSTER
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Lighting/LightLoop/HDShadow.hlsl"

TEXTURE2D(_LR2FogGround);      // r = height of the floor, g = how high something solid stands on it, b = how much fog lies here, a = open sky above
TEXTURE2D(_LR2FogFill);        // r = more or less fog than always, g = whirled up
TEXTURE2D(_LR2FogShift);       // xy, zw = how far the wisps were carried, twice
TEXTURE2D(_LR2FogSmoke);       // rgb = colour * amount, a = amount
TEXTURE2D(_LR2FogLight);       // rgb = light of the lamps
TEXTURE2D(_LR2FogLightFrom);   // xyz = where it comes from (shorter = from all sides)
TEXTURE2D(_LR2FogCrest);        // r = the highest floor within four metres, 32 x 32 cells
TEXTURE3D(_LR2FogNoise);       // r = soft clumps, g = billows; repeats
float4 _LR2SunDir, _LR2SunColor, _LR2Ambient;
float4 _LR2FogMap;             // xy = world xz of the map's corner, z = 1 / its size
float4 _LR2FogSlab;            // x = lowest floor, y = highest floor with fog, z = height of the layer, w = height with smoke in it
float4 _LR2FogLook;            // x = density (1/m), y = most it may hide at the floor, z = the same for what stands above it, w = steps
float4 _LR2FogColor;           // rgb = albedo, a = 1 when there is smoke
float4 _LR2FogDrift;           // xy = how far the wind has carried everything (m), z = how far the pattern has changed, w = share of the second shift
float4 _LR2FogFade;            // x = gone from here on (m), y = 1 / length of the fade
float4 _LR2FogRoundA[FOG_ROUNDS];   // xyz = where the round came into the layer, w = radius of its tunnel now
float4 _LR2FogRoundB[FOG_ROUNDS];   // xyz = where it left, w = how open it is
int _LR2FogRounds;
float4 _LR2FogBlast[FOG_BLASTS];    // xyz = blast center, w = radius (m)
float4 _LR2FogBlastInfo[FOG_BLASTS];// x = openness, y = rim strength
int _LR2FogBlasts;

// against the light the layer is far brighter than with the light in the back; a narrow glow right round it
float Phase(float c)
{
    float f = saturate(c * 0.5 + 0.5);
    f *= f; f *= f;                       // ^4
    float g = f * f; g *= g;              // ^16
    return 0.55 + 1.35 * f + 1.5 * g;
}

// the wisps: q in metres on the floor, h above it
float2 Wisps(float2 q, float h, float lod)
{
    return SAMPLE_TEXTURE3D_LOD(_LR2FogNoise, s_trilinear_repeat_sampler, float3(q.x * 0.163, h * 0.21 - _LR2FogDrift.z * 0.055, q.y * 0.163), lod).rg;
}

// HDRP's shadow map of the sun, one filtered read (relative position; data = first slice of the sun). Not GetDirectionalShadowAttenuation:
// its context cannot be handed round in a real loop. Without a map here (too far away) the open sky decides.
float SunLit(float3 rws, int data, float3 toSun, float sky)
{
    [loop] for (uint i = 0; i < _CascadeShadowCount; i++)
    {
        float4 ball = _HDDirectionalShadowData[0].sphereCascades[i];
        float3 o = rws - ball.xyz;
        if (dot(o, o) > ball.w) continue;
        HDShadowData sd = _HDShadowDatas[data + (int)i];
        float3 tc = EvalShadow_GetTexcoordsAtlas(sd, _CascadeShadowAtlasSize.zw, rws + sd.cacheTranslationDelta.xyz + toSun * (sd.worldTexelSize * 1.5), false);
        return SAMPLE_TEXTURE2D_SHADOW(_ShadowmapCascadeAtlas, s_linear_clamp_compare_sampler, tc).x;
    }
    return sky;
}

// light and cover along one line of sight; solid = where it ends (m), frame = turns the pattern the steps begin with
float4 March(float3 rd, float solid, float2 pixel, float frame, int steps)
{
    float3 eye = GetAbsolutePositionWS(GetCurrentViewPosition());
    // the part of the line over the map and between the lowest floor and the highest top
    float side = 1.0 / _LR2FogMap.z;
    float3 lo = float3(_LR2FogMap.x, _LR2FogSlab.x - 0.05, _LR2FogMap.y), hi = float3(_LR2FogMap.x + side, _LR2FogSlab.y + _LR2FogSlab.w, _LR2FogMap.y + side);
    float3 inv = 1.0 / float3(abs(rd.x) < 1e-5 ? 1e-5 : rd.x, abs(rd.y) < 1e-5 ? 1e-5 : rd.y, abs(rd.z) < 1e-5 ? 1e-5 : rd.z);
    float3 a = (lo - eye) * inv, b = (hi - eye) * inv, n0 = min(a, b), n1 = max(a, b);
    float t0 = max(max(n0.x, n0.y), max(n0.z, 0.3)), t1 = min(min(n1.x, n1.y), min(n1.z, min(solid, _LR2FogFade.x)));
    if (t1 <= t0) return float4(0, 0, 0, 0);
    // the floor under the line: with one height the walk is only as long as the layer is deep
    float top = _LR2FogSlab.y;
    [branch] if (_LR2FogSlab.y - _LR2FogSlab.x > 0.1)
    {
        // eight points, never more than 7.5 m apart: with four metres round each no dock or stair in between is missed
        top = -1e9;
        for (int f = 0; f < 8; f++)
        {
            float2 at = eye.xz + rd.xz * lerp(t0, t1, f / 7.0);
            top = max(top, SAMPLE_TEXTURE2D_LOD(_LR2FogCrest, s_point_clamp_sampler, (at - _LR2FogMap.xy) * _LR2FogMap.z, 0).r);
        }
    }
    float cut = (min(top + 0.05, _LR2FogSlab.y) + _LR2FogSlab.w - eye.y) * inv.y;
    if (rd.y < 0.0) t0 = max(t0, cut); else t1 = min(t1, cut);
    if (t1 <= t0) return float4(0, 0, 0, 0);

    // whatever stands higher than the knee stays clear: only the floor and the legs may drown
    float3 end = eye + rd * solid;
    float endFloor = SAMPLE_TEXTURE2D_LOD(_LR2FogGround, s_linear_clamp_sampler, (end.xz - _LR2FogMap.xy) * _LR2FogMap.z, 0).r;
    float most = lerp(_LR2FogLook.y, _LR2FogLook.z, smoothstep(0.35, 0.85, end.y - endFloor));

    int sunShadow = _DirectionalShadowIndex >= 0 ? _DirectionalLightDatas[_DirectionalShadowIndex].shadowIndex : -1;
    float3 toSun = _LR2SunDir.xyz;
    float3 sun = _LR2SunColor.rgb * (saturate(toSun.y * 4.0 + 0.5) * Phase(dot(rd, toSun)));
    bool sunOn = dot(sun, float3(1, 1, 1)) > 0.0;

    // the tunnels of rounds and the clearings of blasts that this line of sight comes near; also right when it looks straight down a tunnel
    int hitR[FOG_NEAR];
    int hitRC = 0;
    [branch] if (_LR2FogRounds > 0)
    {
        int rCount = min(_LR2FogRounds, FOG_ROUNDS);
        [loop] for (int rk = 0; rk < rCount && hitRC < FOG_NEAR; rk++)
        {
            float3 ra = _LR2FogRoundA[rk].xyz, rb = _LR2FogRoundB[rk].xyz;
            float3 seg = rb - ra;
            float segL2 = dot(seg, seg);
            float c1 = dot(rd, seg);
            float denom = segL2 - c1 * c1;
            float tr, ts;
            if (denom > 1e-4 * segL2)
            {
                float3 r0 = eye - ra;
                float b1 = dot(rd, r0), e1 = dot(seg, r0);
                ts = saturate((e1 - c1 * b1) / denom);
                tr = clamp(ts * c1 - b1, t0, t1);
                ts = saturate(dot((eye + rd * tr) - ra, seg) / max(segL2, 1e-5));
                tr = clamp(dot((ra + seg * ts) - eye, rd), t0, t1);
            }
            else
            {
                float tA = clamp(dot(ra - eye, rd), t0, t1);
                float tB = clamp(dot(rb - eye, rd), t0, t1);
                tr = 0.5 * (tA + tB);
                ts = saturate(dot((eye + rd * tr) - ra, seg) / max(segL2, 1e-5));
                tr = clamp(dot((ra + seg * ts) - eye, rd), t0, t1);
            }
            float3 dp = (eye + rd * tr) - (ra + seg * ts);
            float rMax = _LR2FogRoundA[rk].w * 2.8;
            if (dot(dp, dp) <= rMax * rMax) hitR[hitRC++] = rk;
        }
    }
    int hitB[FOG_BLASTS];
    int hitBC = 0;
    [branch] if (_LR2FogBlasts > 0)
    {
        int bCount = min(_LR2FogBlasts, FOG_BLASTS);
        [loop] for (int bk = 0; bk < bCount; bk++)
        {
            float3 bc = _LR2FogBlast[bk].xyz;
            float tb = clamp(dot(bc - eye, rd), t0, t1);
            float3 dp = (eye + rd * tb) - bc;
            float bMax = _LR2FogBlast[bk].w * 2.0;
            if (dot(dp, dp) <= bMax * bMax) hitB[hitBC++] = bk;
        }
    }

    float dt = (t1 - t0) / steps;
    float jitter = InterleavedGradientNoise(pixel, frame);
    float T = 1.0, thick = 0.0;
    float3 light = 0.0;
    [loop] for (int s = 0; s < steps; s++)
    {
        float t = t0 + (s + jitter) * dt;
        float3 p = eye + rd * t;
        float2 uv = (p.xz - _LR2FogMap.xy) * _LR2FogMap.z;
        float4 ground = SAMPLE_TEXTURE2D_LOD(_LR2FogGround, s_linear_clamp_sampler, uv, 0);
        float h = max(p.y - ground.r, 0.0);
        float4 smoke = 0.0;
        if (_LR2FogColor.a > 0.5) smoke = SAMPLE_TEXTURE2D_LOD(_LR2FogSmoke, s_linear_clamp_sampler, uv, 0);
        if (ground.b + smoke.a < 0.01) continue;

        float2 fill = SAMPLE_TEXTURE2D_LOD(_LR2FogFill, s_linear_clamp_sampler, uv, 0).rg;
        // banks of several metres that drift with the wind; turned against the wisps, so nothing lines up
        float2 q = p.xz - _LR2FogDrift.xy;
        float2 turned = float2(q.x * 0.799 + q.y * 0.602, q.y * 0.799 - q.x * 0.602);
        float2 big = SAMPLE_TEXTURE3D_LOD(_LR2FogNoise, s_trilinear_repeat_sampler, float3(turned.x * 0.0331, _LR2FogDrift.z * 0.013, turned.y * 0.0331), 0).rg;
        float amount = ground.b * (1.0 + fill.r) * (0.30 + 1.05 * smoothstep(0.30, 0.66, big.r));
        float tall = _LR2FogSlab.z * (0.45 + 0.55 * big.r + 0.25 * big.g) * (1.0 + 0.55 * fill.g);
        float up = h / tall;
        float smokeTall = 0.45 + 1.75 * saturate(smoke.a);
        float smokeUp = h / smokeTall;
        if ((up > 1.15 || amount < 0.01) && (smokeUp > 1.1 || smoke.a < 0.005)) continue;

        // the wisps go where the air went
        float4 shift = SAMPLE_TEXTURE2D_LOD(_LR2FogShift, s_linear_clamp_sampler, uv, 0);
        float lod = max(0.0, log2(t * 0.03));
        float2 bend = (big.gr - 0.5) * 2.6;
        float2 w = Wisps(q - shift.xy + bend, h, lod);
        float2 apart = shift.xy - shift.zw;
        if (dot(apart, apart) > 0.0004) w = lerp(w, Wisps(q - shift.zw + bend, h, lod), _LR2FogDrift.w);
        float n = w.r * 0.62 + w.g * 0.38;
        // near the eye also the fine threads (farther away they are smaller than a pixel and the walk would step over them)
        float fine = saturate(1.6 - t * 0.11);
        // where the air carried them they change over to the other shift unseen
        fine *= lerp(1.0, saturate(abs(2.0 * _LR2FogDrift.w - 1.0) * 1.6), saturate(dot(apart, apart) * 30.0));
        [branch] if (fine > 0.0)
        {
            float2 v = Wisps((q - lerp(shift.xy, shift.zw, step(0.5, _LR2FogDrift.w))) * 3.3 + w * 1.7, h * 2.6, 0.0);
            n = saturate(n + (v.r * 0.45 + v.g * 0.55 - 0.5) * 0.62 * fine);
        }

        // like a cloud: the noise cuts the layer open, a little at the floor and a lot at the top
        float d = saturate(amount * smoothstep(1.15, 0.05, up) - (1.0 - n) * lerp(0.72, 0.98, saturate(up))) * lerp(1.7, 0.9, saturate(up));
        float low = saturate(1.0 - up);
        d = (d + 0.07 * amount * low * low) * _LR2FogLook.x;                         // and a thin even veil that ties the wisps together
        float ds = saturate(min(smoke.a, 1.0) * 1.35 * smoothstep(1.1, 0.1, smokeUp) - (1.0 - n) * lerp(0.95, 1.25, saturate(smokeUp))) * (1.1 + 0.6 * smoke.a);
        // the tunnels of the last rounds and the clearings of blasts, in the fog and in the smoke: ragged, with a low rim of what was pushed aside
        [branch] if (hitRC > 0 || hitBC > 0)
        {
            float open = 1.0, rim = 0.0;
            [loop] for (int k = 0; k < hitRC; k++)
            {
                int idx = hitR[k];
                float3 ab = _LR2FogRoundB[idx].xyz - _LR2FogRoundA[idx].xyz, ap = p - _LR2FogRoundA[idx].xyz;
                float3 o = ap - ab * saturate(dot(ap, ab) / max(dot(ab, ab), 1e-4));
                float r = _LR2FogRoundA[idx].w * (0.55 + 0.9 * n);
                float x = dot(o, o) / max(r * r, 1e-5);
                float st = _LR2FogRoundB[idx].w;
                open *= 1.0 - st * exp(-x * x * 0.80);
                rim += st * 0.16 * exp(-(x - 2.0) * (x - 2.0) * 0.55);          // low and wide: no bright ring
            }
            [loop] for (int kb = 0; kb < hitBC; kb++)
            {
                int idx = hitB[kb];
                float3 o = p - _LR2FogBlast[idx].xyz;
                float rb = _LR2FogBlast[idx].w * (0.72 + 0.56 * n);
                float x = dot(o, o) / max(rb * rb, 1e-5);
                float4 bi = _LR2FogBlastInfo[idx];
                open *= 1.0 - bi.x * exp(-x * x * 0.85);
                rim += bi.y * 0.20 * exp(-(x - 1.70) * (x - 1.70) * 1.15);
            }
            float rimScale = 1.0 + min(rim, 0.8);
            d *= rimScale * open;
            ds *= rimScale * open;
        }
        float dim = saturate((t - 0.3) * 0.9) * saturate((_LR2FogFade.x - t) * _LR2FogFade.y);   // nothing right in front of the eye
        d *= dim; ds *= dim;
        float all = d + ds;
        if (all < 0.0005) continue;
        float3 albedo = (_LR2FogColor.rgb * d + smoke.rgb / max(smoke.a, 1e-4) * ds) / all;

        float3 E = _LR2Ambient.rgb * (ground.a * 0.75 + 0.25);
        [branch] if (sunOn) E += sun * (sunShadow >= 0 ? SunLit(GetCameraRelativePositionWS(p), sunShadow, toSun, ground.a) : ground.a);
        float3 lamp = SAMPLE_TEXTURE2D_LOD(_LR2FogLight, s_linear_clamp_sampler, uv, 0).rgb;
        float3 from = SAMPLE_TEXTURE2D_LOD(_LR2FogLightFrom, s_linear_clamp_sampler, uv, 0).xyz;
        float clear = length(from);
        E += lamp * lerp(0.95, Phase(dot(rd, from) / max(clear, 1e-3)), saturate(clear));

        float keep = exp(-all * dt);
        light += (T * (1.0 - keep)) * (E * albedo);
        T *= keep;
        thick = max(thick, smoke.a * saturate(ds / all));
        if (T < 0.03) break;
    }
    float cover = 1.0 - T;
    most = lerp(most, 0.62, smoothstep(0.25, 0.95, thick));                      // the smoke of a wall may hide more
    float soft = cover > 1e-4 ? most * (1.0 - exp(-cover / most)) / cover : 1.0;  // never a wall of fog
    float3 rgb = light * (soft * GetCurrentExposureMultiplier() * INV_PI);
    // right beside a strong lamp it glows, but never burns out to white
    float peak = max(rgb.r, max(rgb.g, rgb.b));
    rgb *= 0.24 / (0.24 + peak);
    return float4(rgb, cover * soft);
}
#endif

// ------------------------------------------------------------------------------------------------ the air
#ifdef FOG_AIR
Texture2D<float4> _LR2FogGround;
SamplerState sampler_LinearClamp;
float4 _LR2FogMap;             // xy = corner, z = 1 / size, w = size of a cell (m)
float4 _LR2FogStep;            // x = seconds, y = keep the first shift, z = keep the second shift, w = lines
float4 _LR2FogWind;            // xy = wind (m/s)
float4 _LR2FogLine[FOG_LINES];     // x0 z0 x1 z1
float4 _LR2FogPush[FOG_LINES];     // radius, speed along the line, speed to its left, speed outwards at the radius
float4 _LR2FogGive[FOG_LINES];     // share of the air it takes along, share of the fog torn away, share piled up beside it, whirled up

float4 Full(uint id : SV_VertexID) : SV_POSITION
{
    return float4(id == 1 ? 3.0 : -1.0, id == 2 ? 3.0 : -1.0, 0.0, 1.0);
}

bool Solid(int2 c) { return _LR2FogGround.Load(int3(c, 0)).g > 0.2; }
float2 World(float2 cell) { return _LR2FogMap.xy + cell * _LR2FogMap.w; }

// nearest point of line k: x = distance, yz = way from the line to p, w = length of the line
float4 Beside(int k, float2 p, out float2 dir)
{
    float2 a = _LR2FogLine[k].xy, ab = _LR2FogLine[k].zw - a;
    float l2 = dot(ab, ab), len = sqrt(l2);
    dir = l2 > 1e-6 ? ab / len : float2(0, 0);
    float2 o = p - a - ab * (l2 > 1e-6 ? saturate(dot(p - a, ab) / l2) : 0.0);
    float d = length(o);
    return float4(d, d > 1e-3 ? o / d : float2(0, 0), len);
}

// sharp transport (Catmull-Rom in nine reads): with plain reads a torn lane would blur away within a second
float4 Sharp(Texture2D<float4> tex, float2 uv)
{
    float2 at = uv * FOG_CELLS, c = floor(at - 0.5) + 0.5, f = at - c;
    float2 w0 = f * (-0.5 + f * (1.0 - 0.5 * f)), w1 = 1.0 + f * f * (-2.5 + 1.5 * f);
    float2 w2 = f * (0.5 + f * (2.0 - 1.5 * f)), w3 = f * f * (-0.5 + 0.5 * f);
    float2 w12 = w1 + w2, t0 = (c - 1.0) / FOG_CELLS, t3 = (c + 2.0) / FOG_CELLS, t12 = (c + w2 / w12) / FOG_CELLS;
    float4 r = tex.SampleLevel(sampler_LinearClamp, float2(t12.x, t12.y), 0) * (w12.x * w12.y);
    r += tex.SampleLevel(sampler_LinearClamp, float2(t0.x, t12.y), 0) * (w0.x * w12.y);
    r += tex.SampleLevel(sampler_LinearClamp, float2(t3.x, t12.y), 0) * (w3.x * w12.y);
    r += tex.SampleLevel(sampler_LinearClamp, float2(t12.x, t0.y), 0) * (w12.x * w0.y);
    r += tex.SampleLevel(sampler_LinearClamp, float2(t12.x, t3.y), 0) * (w12.x * w3.y);
    r += tex.SampleLevel(sampler_LinearClamp, float2(t0.x, t0.y), 0) * (w0.x * w0.y);
    r += tex.SampleLevel(sampler_LinearClamp, float2(t3.x, t0.y), 0) * (w3.x * w0.y);
    r += tex.SampleLevel(sampler_LinearClamp, float2(t0.x, t3.y), 0) * (w0.x * w3.y);
    r += tex.SampleLevel(sampler_LinearClamp, float2(t3.x, t3.y), 0) * (w3.x * w3.y);
    return r;
}
#endif

#endif
