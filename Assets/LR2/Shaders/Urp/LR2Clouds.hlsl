#ifndef LR2_CLOUDS_INCLUDED
#define LR2_CLOUDS_INCLUDED

// The clouds of bad weather. A layer of air between two heights is walked through step by step; the clouds in it are cut from a small
// repeating noise (LR2_CloudNoise.compute) and lit by the sun through the cloud itself, by the sky above, by the land below and by
// lightning inside. The way of cutting clouds from noise follows A. Schneider's talks on the clouds of Horizon Zero Dawn, the cheap sum
// for light that was scattered many times follows Wrenninge et al., "Oz: the great and volumetric".

#ifndef LR2_BENCH
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"
#endif
TEXTURE3D(_LR2CloudNoise);

struct LR2Clouds
{
    float4 shape;       // x: lower edge (m), y: thickness (m), z: cover 0..1, w: extinction inside a cloud (1/m)
    float4 wind;        // xyz: metres the wind has carried the clouds (y: the fine pattern rises), w: how much the edges are eaten away 0..1
    float2 lean;        // how far the heads are blown ahead of the feet (metres per metre of height)
    float4 light;       // x: share of the sun, y: share of the light of the sky, z: how grey light gets that was scattered many times, w: steps
    float3 sun;         // light of the sun above the clouds (lux, coloured)
    float3 toSun;
    float3 above;       // radiance that reaches the layer from the sky above (nits)
    float3 below;       // and from the land below
    float4 strike;      // xyz: where a lightning glows (m, from the eye), w: its light 0..1
    float rain;         // how thick the curtains of rain below the clouds are (1/m)
    float veil;         // how closed the thin layer far above is 0..1
};

static const float LR2_EarthRadius = 6371000.0;

// metres along a ray (up: its height component) until it is so many metres above the ground
float LR2WayToHeight(float up, float height)
{
    float b = up * LR2_EarthRadius, c = height * (2.0 * LR2_EarthRadius + height);
    return c / (b + sqrt(b * b + c));
}

float LR2HeightAt(float way, float up) { return way * up + way * way * (1.0 - up * up) / (2.0 * LR2_EarthRadius); }

// how the noise is spread: share of the space where it is smaller than x (its middle and its width were measured on the finished texture)
float LR2Spread(float x, float middle, float width) { return 1.0 / (1.0 + exp(-1.7 * (x - middle) / width)); }

float3 LR2Carried(float3 p, LR2Clouds c)     // clouds lean with the wind that blows harder above
{
    return p + float3(c.wind.x, 0.0, c.wind.z) - float3(c.lean.x, 0.0, c.lean.y) * max(p.y - c.shape.x, 0.0);
}

// The weather over the land. x: how far the lower edge hangs up there (share of the layer), y: share of the sky that is closed,
// z: height of the heads, w: how bad the weather is there 0..1
float4 LR2WeatherMap(float3 q, LR2Clouds c, float lod)
{
    float weather = LR2Spread(SAMPLE_TEXTURE3D_LOD(_LR2CloudNoise, sampler_TrilinearRepeat, float3(q.x, 9000.0, q.z) / 31000.0, 0).r, 0.694, 0.099);
    float hang = LR2Spread(SAMPLE_TEXTURE3D_LOD(_LR2CloudNoise, sampler_TrilinearRepeat, float3(q.x, 3100.0, q.z) / 11000.0, max(lod - 1.0, 0.0)).r, 0.694, 0.099);
    float cover = saturate(c.shape.z + (weather - 0.5) * (0.9 * (1.0 - c.shape.z) + 0.30));
    return float4(0.26 * hang, cover, lerp(0.35, 1.0, saturate(cover * 0.45 + weather * 0.65)), weather);
}

// q: carried point (metres), h: its height as share of the layer. x: density 0..1, y: the fine pattern there 0..1
float2 LR2CloudDensity(float3 q, float h, float4 map, LR2Clouds c, float lod, bool fine)
{
    float k = (h - map.x) / (1.0 - map.x);
    float profile = saturate(k / 0.09) * saturate((map.z - k) / (0.55 * map.z));
    if (profile <= 0.0) return float2(0.0, 0.5);
    float4 n = SAMPLE_TEXTURE3D_LOD(_LR2CloudNoise, sampler_TrilinearRepeat, q / 5200.0, lod);
    float cells = n.g * 0.625 + n.b * 0.25 + n.a * 0.125;
    float need = 1.0 - map.y * profile;
    float d = saturate((LR2Spread((n.r + 1.0 - cells) / (2.0 - cells), 0.799, 0.066) - need) / max(1.0 - need, 0.08));
    float bite = 0.5;
    if (d > 0.0 && fine)
    {
        // pulled long by the wind
        float4 m = SAMPLE_TEXTURE3D_LOD(_LR2CloudNoise, sampler_TrilinearRepeat, (q + float3(0.0, c.wind.y, 0.0) + (n.gbr - 0.5) * 260.0) / float3(1150.0, 760.0, 900.0), lod);
        bite = LR2Spread(m.g * 0.625 + m.b * 0.25 + m.a * 0.125, 0.479, 0.081);
        float eat = lerp(1.0 - bite, bite, saturate(k * 4.0)) * c.wind.w * 0.75 * saturate(1.15 - d);     // wisps below, bubbles above
        bite = LR2Spread(m.r, 0.694, 0.099);
        d = saturate((d - eat) / max(1.0 - eat, 0.05)) * (0.40 + 1.2 * bite);
    }
    return float2(d * saturate(0.22 + k * 2.6), bite);
}

float LR2Lobe(float cosine, float g) { float g2 = g * g; return (1.0 - g2) / (12.566371 * pow(max(1.0 + g2 - 2.0 * g * cosine, 1e-4), 1.5)); }

// rgb: light of the clouds towards the eye (nits), a: share of the sky behind that still comes through. jitter: 0..1, another one for every pixel
float4 LR2WalkClouds(float3 dir, LR2Clouds c, float jitter)
{
    float4 result = float4(0.0, 0.0, 0.0, 1.0);
    if (c.shape.z <= 0.001 || dir.y < 0.004) return result;
    float from = LR2WayToHeight(dir.y, c.shape.x), to = LR2WayToHeight(dir.y, c.shape.x + c.shape.y);
    if (from > 70000.0) return result;
    float steps = c.light.w;
    // near the horizon a ray stays in the layer for a very long way: only the first part of it can be seen
    float way = min(to - from, c.shape.y * 5.0);
    float cosine = dot(dir, c.toSun);
    float beam = lerp(LR2Lobe(cosine, 0.80), LR2Lobe(cosine, -0.20), 0.30);      // light that was scattered once
    float glow = lerp(LR2Lobe(cosine, 0.45), 0.0796, 0.45);                      // and a few times
    float3 down = lerp(c.sun, dot(c.sun, float3(0.2126, 0.7152, 0.0722)) * float3(0.93, 0.99, 1.10), c.light.z) * (max(c.toSun.y, 0.05) * 0.3183 * c.light.x);
    float3 above = c.above * c.light.y, below = c.below * c.light.y;
    static const float Reach[5] = { 80.0, 190.0, 420.0, 900.0, 1800.0 };
    float3 light = 0.0;
    float left = 1.0, seenAt = 0.0, seen = 0.0, before = 0.0;

    // curtains of rain under the worst places
    if (c.rain > 0.0)
    {
        float near = 1500.0, reach = min(from, 26000.0) - near;
        if (reach > 0.0)
        {
            float tau = 0.0, at = 0.0;
            [loop] for (float r = 0.0; r < 6.0; r += 1.0)
            {
                float t = near + reach * (r + jitter) / 6.0;
                float3 q = LR2Carried(float3(dir.x * t, c.shape.x, dir.z * t), c);
                q.xz += (c.shape.x - dir.y * t) * 0.35;      // the wind pushes the drops aside while they fall
                float w = LR2Spread(SAMPLE_TEXTURE3D_LOD(_LR2CloudNoise, sampler_TrilinearRepeat, float3(q.x, 9000.0, q.z) / 31000.0, 0).r, 0.694, 0.099);
                float s = SAMPLE_TEXTURE3D_LOD(_LR2CloudNoise, sampler_TrilinearRepeat, float3(q.x, dir.y * t * 0.04, q.z) / 4200.0, 1.0).g;
                float k = saturate((w - 0.45) * 2.2) * saturate((s - 0.30) * 3.0);
                tau += k; at += k * t;
            }
            tau *= c.rain * reach / 6.0;
            float gone = 1.0 - exp(-tau);
            light += (down * 0.10 + above * 0.22) * gone;
            left = 1.0 - gone;
        }
    }
    float dry = left;

    [loop] for (float i = 0.0; i < steps; i += 1.0)
    {
        // short steps where the ray enters the layer, longer ones behind
        float after = pow((i + 1.0) / steps, 1.5) * way, dt = after - before;
        float t = from + before + dt * jitter;
        before = after;
        float3 p = float3(dir.x * t, LR2HeightAt(t, dir.y), dir.z * t);
        float h = (p.y - c.shape.x) / c.shape.y;
        if (h <= 0.0 || h >= 1.0) continue;
        float lod = clamp(log2(max(dt, t * 0.004) / 60.0), 0.0, 4.0);
        float3 q = LR2Carried(p, c);
        float4 map = LR2WeatherMap(q, c, lod);
        float2 d = LR2CloudDensity(q, h, map, c, lod, true);
        if (d.x < 0.002) continue;
        float sigma = d.x * c.shape.w;
        // how much cloud stands between here and the sun
        float depth = 0.0, done = 0.0;
        [loop] for (int s = 0; s < 5; s++)
        {
            float3 o = c.toSun * (0.5 * (done + Reach[s]));
            float hs = h + o.y / c.shape.y;
            if (hs >= 1.0) break;
            depth += LR2CloudDensity(q + o, hs, map, c, max(lod, 0.8 * s), s < 1).x * (Reach[s] - done);
            done = Reach[s];
        }
        depth *= c.shape.w;
        float3 source = c.sun * ((beam * exp(-depth) + glow * 0.5 * exp(-0.25 * depth)) * c.light.x);
        // light scattered so often that it only knows how much cloud lies above: dark under the thick places, pale under the thin ones
        source += (down + above) * (0.80 / (1.0 + 0.14 * depth * (0.55 + 0.9 * d.y)));
        source += below * (0.35 * saturate(1.0 - 1.6 * h));
        if (c.strike.w > 0.0)
        {
            float3 a = (p - c.strike.xyz) * float3(1.0, 1.3, 1.0);
            source += float3(0.62, 0.76, 1.0) * (c.strike.w * 26000.0 * exp(-length(a) / 650.0));
        }
        float through = exp(-sigma * dt);
        float share = left * (1.0 - through);
        light += source * share;
        seenAt += t * share; seen += share;
        left *= through;
        if (left < 0.01 * dry) { left = 0.0; break; }
    }
    result.rgb = light;
    result.a = left;
    if (seen > 0.0)
    {
        // far clouds sink into the haze of the horizon: there the sky behind shows through again
        float haze = exp(-max(seenAt / seen - 5000.0, 0.0) / 24000.0);
        result.rgb *= haze;
        result.a = saturate(1.0 - (1.0 - left) * haze);
    }
    return result;
}

// The thin layer far above: light from the sun comes through it, so the gaps between the dark clouds below are the bright places of the sky.
// rgb: its light (nits), a: share of the sky behind that still comes through
float4 LR2Veil(float3 dir, LR2Clouds c)
{
    if (c.veil <= 0.001 || dir.y < 0.004) return float4(0.0, 0.0, 0.0, 1.0);
    float t = LR2WayToHeight(dir.y, 6800.0);
    float3 q = float3(dir.x * t, 0.0, dir.z * t) + float3(c.wind.x, 0.0, c.wind.z) * 0.45;
    float lod = clamp(log2(t * 0.004 / 120.0), 0.0, 5.0);
    float a = LR2Spread(SAMPLE_TEXTURE3D_LOD(_LR2CloudNoise, sampler_TrilinearRepeat, float3(q.x, 21000.0, q.z) / 47000.0, lod * 0.5).r, 0.694, 0.099);
    float2 w = normalize(c.lean + float2(1e-4, 0.0));
    float2 along = float2(dot(q.xz, w), dot(q.xz, float2(-w.y, w.x)));
    float b = LR2Spread(SAMPLE_TEXTURE3D_LOD(_LR2CloudNoise, sampler_TrilinearRepeat, float3(along.x / 21000.0, 0.37, along.y / 8000.0), lod).r, 0.694, 0.099);
    float thick = saturate(a * 0.65 + b * 0.55 + c.veil * 1.5 - 1.05) * c.veil;
    float tau = thick * 3.2;
    float cosine = dot(dir, c.toSun);
    float ahead = lerp(LR2Lobe(cosine, 0.78), 0.0796, 0.35);
    float3 grey = lerp(c.sun, dot(c.sun, float3(0.2126, 0.7152, 0.0722)) * float3(0.97, 1.0, 1.04), 0.5);
    float3 light = grey * c.light.x * ahead * (1.0 - exp(-tau)) * exp(-0.35 * tau) * 1.2 + c.above * c.light.y * (1.0 - exp(-tau)) * 0.8;
    float haze = exp(-max(t - 14000.0, 0.0) / 60000.0);
    return float4(light * haze, 1.0 - (1.0 - exp(-tau)) * haze);
}

// ---- lightning ----------------------------------------------------------------------------------------------------------------------

float LR2Zag(float x, float seed)      // a line with corners, -1..1
{
    float i = floor(x), f = x - i;
    float a = frac(sin(i * 127.1 + seed * 311.7) * 43758.5453), b = frac(sin((i + 1.0) * 127.1 + seed * 311.7) * 43758.5453);
    return lerp(a, b, f) * 2.0 - 1.0;
}

float LR2BoltAt(float y, float seed) { return LR2Zag(y / 170.0, seed) * 62.0 + LR2Zag(y / 61.0, seed + 3.0) * 21.0 + LR2Zag(y / 23.0, seed + 7.0) * 8.0 + LR2Zag(y / 8.0, seed + 11.0) * 2.5; }

// One stroke between a cloud and the ground, with a few side arms. strike: xyz as above, w light 0..1; pixel: size of a pixel in radians
float3 LR2Bolt(float3 dir, float4 strike, float seed, float lower, float pixel)
{
    if (strike.w <= 0.0) return 0.0;
    float distance = length(strike.xz);
    float2 s = strike.xz / max(distance, 1.0);
    float ahead = dot(dir.xz, s);
    if (ahead <= 0.05) return 0.0;
    float t = distance / ahead, y = dir.y * t, x = dot(dir.xz, float2(s.y, -s.x)) * t;
    if (y < -60.0 || y > lower + 700.0 || abs(x) > 900.0) return 0.0;
    float thick = max(1.1, 0.75 * pixel * t);
    float sum = 0.0;
    float centre = LR2BoltAt(y, seed);
    float off = abs(x - centre) * 0.75;
    sum += exp(-off * off / (thick * thick)) * min(1.0, 2.4 / thick) + 0.0020 * exp(-off / 26.0);
    [loop] for (int k = 0; k < 5; k++)
    {
        float r = frac(sin((k + 1) * 78.233 + seed * 12.9898) * 43758.5453), r2 = frac(r * 91.7 + 0.31);
        float top = lower * (0.30 + 0.70 * r), len = lower * (0.16 + 0.34 * r2);
        float down = (top - y) / len;
        if (down < 0.0 || down > 1.0) continue;
        float side = (r2 > 0.5 ? 1.0 : -1.0) * (0.35 + 0.75 * frac(r * 37.3)) * len;
        float arm = LR2BoltAt(top, seed) + side * down + (LR2BoltAt(y, seed + 17.0 * (k + 1)) - LR2BoltAt(top, seed + 17.0 * (k + 1))) * 0.8;
        float o = abs(x - arm) * 0.7;
        sum += (exp(-o * o / (thick * thick)) * min(1.0, 2.0 / thick) + 0.0008 * exp(-o / 20.0)) * 0.30 * (1.0 - down);
    }
    // the upper end is inside the cloud
    sum *= saturate((lower + 500.0 - y) / 500.0);
    return float3(0.70, 0.80, 1.0) * (sum * strike.w * 2.2e6);
}

#endif
