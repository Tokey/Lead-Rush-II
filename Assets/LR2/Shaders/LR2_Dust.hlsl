// The picture of the dust of destruction (LR2DustSim, LR2_DustSim.compute): one walk along a line of sight through one cloud.
// Used by LR2_Dust.shader, and outside the game by the offline pictures. Needs no include of HDRP.
#ifndef LR2_DUST_HLSL
#define LR2_DUST_HLSL

SamplerState sampler_LR2_LinearClamp;
SamplerState sampler_LR2_LinearRepeat;

#define DUST_ROUNDS 24             // LR2DustSim.MaxDustRounds
#define DUST_NEAR 8                // tunnels one line of sight takes: the first of the list that it meets, so the newest
#define DUST_BLASTS 4              // LR2DustSim.MaxDustBlasts

Texture3D<float> _LR2DustFine;     // dust, 1/m
Texture3D<float> _LR2DustCoarse;   // the same on cells twice as large
Texture3D<float4> _LR2DustSun;     // x: exp(-0.25 depth) toward the sun, 0 in the shade of walls; y: sky; z: the first without the walls
Texture3D<float4> _LR2DustLamp;    // irradiance of lamps, fires and flashes
Texture3D<float4> _LR2DustTint;    // colour
Texture3D<float4> _LR2DustShiftA, _LR2DustShiftB;
Texture3D<float2> _LR2DustNoise;   // r soft clumps, g billows; repeats
float4 _LR2DustBox;                // corner, coarse cell (m)
float4 _LR2DustN;                  // coarse cells, w = most steps
float4 _LR2DustFrom, _LR2DustTo;   // corners of the part that holds dust (world)
float4 _LR2DustLook;               // x = lamps are on, y = share of the second shift, z = dust as thick as this is the body of the cloud (1/m), thinner its skin, w = angle of one pixel (rad)
float4 _LR2DustSunColor;           // lux
float4 _LR2DustSunWay;             // to the sun
float4 _LR2DustAmbient;            // lux
float4 _LR2DustRoundA[DUST_ROUNDS];     // xyz = segment start, w = radius (m)
float4 _LR2DustRoundB[DUST_ROUNDS];     // xyz = segment end, w = openness (0..1)
int _LR2DustRounds;
float4 _LR2DustBlast[DUST_BLASTS];      // xyz = center, w = radius (m)
float4 _LR2DustBlastInfo[DUST_BLASTS];  // x = openness, y = rim strength
int _LR2DustBlasts;

float LR2DustHG(float c, float g)
{
    float k = 1.0 + g * g - 2.0 * g * c;
    return (1.0 - g * g) / (k * sqrt(k));          // 1 for even scattering
}

// light in rgb (irradiance times albedo; the caller brings exposure and 1/pi), cover in a. mid = distance of what one sees
float4 LR2DustMarch(float3 eye, float3 rd, float solid, float jitter, out float mid)
{
    mid = 0.0;
    float3 inv = 1.0 / float3(abs(rd.x) < 1e-5 ? 1e-5 : rd.x, abs(rd.y) < 1e-5 ? 1e-5 : rd.y, abs(rd.z) < 1e-5 ? 1e-5 : rd.z);
    float3 a = (_LR2DustFrom.xyz - eye) * inv, b = (_LR2DustTo.xyz - eye) * inv, n0 = min(a, b), n1 = max(a, b);
    float t = max(max(n0.x, n0.y), max(n0.z, 0.12)), end = min(min(n1.x, n1.y), min(n1.z, solid));
    if (end <= t) return 0.0;

    float h = _LR2DustBox.w, fine = h * 0.5;
    float3 size = 1.0 / (_LR2DustN.xyz * h);
    float c = dot(rd, _LR2DustSunWay.xyz);
    // grains of some hundredths of a millimetre throw light forward; what went from grain to grain a few times goes everywhere
    float p1 = 0.80 * LR2DustHG(c, 0.62) + 0.20 * LR2DustHG(c, -0.25), p2 = LR2DustHG(c, 0.32), p3 = LR2DustHG(c, 0.10);
    float3 toSun = _LR2DustSunWay.xyz * fine;

    // the tunnels of rounds and the clearings of blasts that this line of sight comes near; also right when it looks straight down a tunnel
    int hitR[DUST_NEAR];
    int hitRC = 0;
    [branch] if (_LR2DustRounds > 0)
    {
        int rCount = min(_LR2DustRounds, DUST_ROUNDS);
        [loop] for (int rk = 0; rk < rCount && hitRC < DUST_NEAR; rk++)
        {
            float3 ra = _LR2DustRoundA[rk].xyz, rb = _LR2DustRoundB[rk].xyz;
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
                tr = clamp(ts * c1 - b1, t, end);
                ts = saturate(dot((eye + rd * tr) - ra, seg) / max(segL2, 1e-5));
                tr = clamp(dot((ra + seg * ts) - eye, rd), t, end);
            }
            else
            {
                float tA = clamp(dot(ra - eye, rd), t, end);
                float tB = clamp(dot(rb - eye, rd), t, end);
                tr = 0.5 * (tA + tB);
                ts = saturate(dot((eye + rd * tr) - ra, seg) / max(segL2, 1e-5));
                tr = clamp(dot((ra + seg * ts) - eye, rd), t, end);
            }
            float3 dp = (eye + rd * tr) - (ra + seg * ts);
            float rMax = _LR2DustRoundA[rk].w * 2.8;
            if (dot(dp, dp) <= rMax * rMax) hitR[hitRC++] = rk;
        }
    }
    int hitB[DUST_BLASTS];
    int hitBC = 0;
    [branch] if (_LR2DustBlasts > 0)
    {
        int bCount = min(_LR2DustBlasts, DUST_BLASTS);
        [loop] for (int bk = 0; bk < bCount; bk++)
        {
            float3 bc = _LR2DustBlast[bk].xyz;
            float tb = clamp(dot(bc - eye, rd), t, end);
            float3 dp = (eye + rd * tb) - bc;
            float bMax = _LR2DustBlast[bk].w * 2.0;
            if (dot(dp, dp) <= bMax * bMax) hitB[hitBC++] = bk;
        }
    }

    float T = 1.0, sunSum = 0.0, seen = 0.0;
    float3 light = 0.0;
    int most = (int)_LR2DustN.w;
    // no step longer than needed to get through with the steps there are, none shorter than the grid has detail
    float base = max(fine * 0.9, (end - t) / (most * 1.6)), ds = base;
    t += jitter * base;
    float wall = 0.0;
    [loop] for (int i = 0; i < most && t < end; i++)
    {
        float3 p = eye + rd * t, uv = (p - _LR2DustBox.xyz) * size;
        float d = _LR2DustCoarse.SampleLevel(sampler_LR2_LinearClamp, uv, 0);
        if (d < 0.0015)
        {
            // clear air: longer steps until there is something again
            ds = min(ds * 1.35, h * 2.2);
            t += ds;
            continue;
        }
        if (ds > base * 1.5) { t -= ds * 0.6; ds = base; if (t > 0.2) { p = eye + rd * t; uv = (p - _LR2DustBox.xyz) * size; } }
        ds = max(base, t * _LR2DustLook.w * 2.0) * (1.0 + 1.2 * (1.0 - T));

        // threads finer than the grid; they go where the air went. Two sets take turns, each starts anew while only the other is seen
        float crease = 1.0;
        float n = 0.5;
        float near = saturate(1.35 - t * 0.055 / max(fine, 0.1) * 0.1);
        [branch] if (near > 0.01)
        {
            bool second = frac(i * 0.618 + jitter) < _LR2DustLook.y;
            float3 s = second ? _LR2DustShiftB.SampleLevel(sampler_LR2_LinearClamp, uv, 0).xyz : _LR2DustShiftA.SampleLevel(sampler_LR2_LinearClamp, uv, 0).xyz;
            float3 q = (p - s) * (0.1 / fine);
            float2 v = _LR2DustNoise.SampleLevel(sampler_LR2_LinearRepeat, q * 0.29 + (second ? 0.37 : 0.0), 0);
            float2 w = _LR2DustNoise.SampleLevel(sampler_LR2_LinearRepeat, q * 0.93 + v.r * 0.12, 0);
            n = v.g * 0.46 + w.g * 0.34 + v.r * 0.20;
            // folds: the place that is asked is pushed about by the threads, so thick dust has lobes as well
            uv += (float3(v.r, w.g, v.g) - 0.5) * (float3(5.0, 3.6, 5.0) * fine * near) * size;
            d = _LR2DustFine.SampleLevel(sampler_LR2_LinearClamp, uv, 0);
            // the body stays, its skin is cut into lobes with a clear edge, and what is thin all over into threads
            float body = d / _LR2DustLook.z, cut = saturate(1.12 - n * 1.15) * near;
            d *= smoothstep(cut * 0.95, cut * 0.95 + 0.38, body) * lerp(1.0, 0.45 + 1.1 * n, near);
            crease = lerp(1.0, saturate(0.35 + 1.05 * n), near * 0.8);      // less light gets down between two lobes
        }
        else
        {
            d = _LR2DustFine.SampleLevel(sampler_LR2_LinearClamp, uv, 0);
            [branch] if (hitRC > 0 || hitBC > 0) n = _LR2DustNoise.SampleLevel(sampler_LR2_LinearRepeat, p * 0.42, 0).g;
        }
        float open = 1.0;
        [branch] if (hitRC > 0 || hitBC > 0)
        {
            float rim = 0.0;
            [loop] for (int k = 0; k < hitRC; k++)
            {
                int idx = hitR[k];
                float3 ra = _LR2DustRoundA[idx].xyz, ab = _LR2DustRoundB[idx].xyz - ra, ap = p - ra;
                float3 o = ap - ab * saturate(dot(ap, ab) / max(dot(ab, ab), 1e-4));
                float r = _LR2DustRoundA[idx].w * (0.58 + 0.84 * n);
                float d2 = dot(o, o) / max(r * r, 1e-5);
                float st = _LR2DustRoundB[idx].w;
                open *= 1.0 - st * exp(-d2 * d2 * 0.80);
                // what was pushed aside: low and wide, far less than was taken out: a strong rim would hide the hole
                rim += st * 0.16 * exp(-(d2 - 2.0) * (d2 - 2.0) * 0.55);
            }
            [loop] for (int kb = 0; kb < hitBC; kb++)
            {
                int idx = hitB[kb];
                float3 o = p - _LR2DustBlast[idx].xyz;
                float rb = _LR2DustBlast[idx].w * (0.72 + 0.56 * n);
                float d2 = dot(o, o) / max(rb * rb, 1e-5);
                float4 bi = _LR2DustBlastInfo[idx];
                open *= 1.0 - bi.x * exp(-d2 * d2 * 0.85);
                rim += bi.y * 0.20 * exp(-(d2 - 1.70) * (d2 - 1.70) * 1.15);
            }
            rim = min(rim, 0.8);
            d *= (1.0 + rim) * open;
            crease = min(1.42, crease * (1.0 + 0.25 * rim));
        }
        d *= saturate((t - 0.12) * 1.4);
        if (d > 0.002)
        {
            float step_ = min(ds, end - t);
            float2 sky = _LR2DustSun.SampleLevel(sampler_LR2_LinearClamp, uv, 0).xy;
            float lit = 0.0;
            [branch] if (sky.x > 0.004 && T > 0.03)
            {
                // the first bit of the way to the sun on the fine grid: this is what shows every fold
                float l = (_LR2DustFine.SampleLevel(sampler_LR2_LinearClamp, uv + toSun * 0.9 * size, 0) * 0.9 + _LR2DustFine.SampleLevel(sampler_LR2_LinearClamp, uv + toSun * 2.2 * size, 0) * 1.4) * fine;
                l *= lerp(0.28, 1.0, open);
                float x = sky.x * exp(-0.25 * l);
                float x2 = x * x;
                lit = p1 * x2 * x2 * 0.34 + p2 * pow(x, 1.7) * 0.36 + p3 * pow(x, 0.62) * 0.26;
            }
            float keep = exp(-d * step_);
            float w0 = T * (1.0 - keep);
            sunSum += w0 * lit * crease;
            float3 E = _LR2DustAmbient.rgb * (sky.y * crease);
            [branch] if (_LR2DustLook.x > 0.5) E += _LR2DustLamp.SampleLevel(sampler_LR2_LinearClamp, uv, 0).rgb;
            light += w0 * E;
            seen += w0 * t;
            T *= keep;
            if (T < 0.015) { T = 0.0; break; }
        }
        t += ds;
    }
    float cover = 1.0 - T;
    if (cover < 0.002) return 0.0;
    mid = seen / max(cover, 1e-4);
    float4 tint = _LR2DustTint.SampleLevel(sampler_LR2_LinearClamp, (eye + rd * mid - _LR2DustBox.xyz) * size, 0);
    return float4((light + _LR2DustSunColor.rgb * sunSum) * tint.rgb, cover);
}
#endif
