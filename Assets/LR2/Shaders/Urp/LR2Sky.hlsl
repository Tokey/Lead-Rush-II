#ifndef LR2_SKY_INCLUDED
#define LR2_SKY_INCLUDED

// The photographed sky. The properties of the material are the sky as the ambient light knows it: URP looks at them to find out when that light
// has to be renewed. The visible sky has numbers of its own (globals), so a flash of lightning is seen without lighting every room.
#include "Assets/LR2/Shaders/Urp/LR2Clouds.hlsl"

TEXTURECUBE(_SkyCube);          SAMPLER(sampler_SkyCube);

CBUFFER_START(UnityPerMaterial)
float4 _SkyTurn;                // x: cosine, y: sine of the turn around the vertical axis
float4 _SkyTint;                // rgb: numbers of the picture to nits
float4 _CloudShape;             // lower edge (m), thickness (m), cover, extinction (1/m)
float4 _CloudWind;              // metres the wind has carried them, w: how much the edges are eaten away
float4 _CloudLight;             // share of the sun, share of the sky, how grey, direction of the wind (radians)
float4 _CloudSun;               // light of the sun (lux), w: how closed the thin layer far above is
float4 _CloudToSun;             // direction to the sun, w: curtains of rain (1/m)
CBUFFER_END

// the same at this moment
float4 _LR2SkyTint, _LR2CloudShape, _LR2CloudWind, _LR2CloudLight, _LR2CloudSun, _LR2CloudToSun;
float4 _LR2CloudStrike;         // where the lightning glows (metres from the eye), w: its light 0..1
float4 _LR2CloudExtra;          // x: shape of the stroke, y: number of the picture for the noise (0 = it stands still), z: size of a pixel (radians)

float3 LR2TurnSky(float3 d, float2 turn)
{
    return float3(turn.x * d.x - turn.y * d.z, d.y, turn.y * d.x + turn.x * d.z);
}

// light of the sky from one direction in nits
float3 LR2SkyLight(float3 dir, float lod)
{
#if defined(PRE_EXPOSE_SKY)
    float3 tint = _LR2SkyTint.rgb;
#else
    float3 tint = _SkyTint.rgb;
#endif
    return SAMPLE_TEXTURECUBE_LOD(_SkyCube, sampler_SkyCube, LR2TurnSky(dir, _SkyTurn.xy), lod).rgb * tint;
}

// the same with the clouds of bad weather in front of it
float3 LR2WholeSky(float3 dir, float jitter, float steps)
{
    float3 sky = LR2SkyLight(dir, 0);
#if defined(PRE_EXPOSE_SKY)
    float4 shape = _LR2CloudShape, wind = _LR2CloudWind, light = _LR2CloudLight, sun = _LR2CloudSun, toSun = _LR2CloudToSun;
#else
    float4 shape = _CloudShape, wind = _CloudWind, light = _CloudLight, sun = _CloudSun, toSun = _CloudToSun;
#endif
    [branch] if (shape.z > 0.001 && shape.w > 0.0)
    {
        LR2Clouds c;
        c.shape = shape;
        c.wind = wind;
        c.lean = float2(cos(light.w), sin(light.w)) * 0.35;
        c.light = float4(light.xyz, steps);
        c.sun = sun.rgb;
        c.veil = sun.w;
        c.toSun = toSun.xyz;
        c.rain = toSun.w;
        // what reaches the clouds from the sky above (the coarsest picture of it), and from the land that sun and sky light below
        c.above = LR2SkyLight(float3(0.0, 1.0, 0.0), 12.0);
        c.below = (c.above * PI + c.sun * max(c.toSun.y, 0.0)) * (0.18 / PI);
        c.strike = 0.0;
        float4 veil = LR2Veil(dir, c);
        sky = veil.rgb + sky * veil.a;
    #if defined(PRE_EXPOSE_SKY)
        c.strike = _LR2CloudStrike;
        sky += LR2Bolt(dir, c.strike, _LR2CloudExtra.x, c.shape.x, _LR2CloudExtra.z);
    #endif
        float4 clouds = LR2WalkClouds(dir, c, jitter);
        sky = clouds.rgb + sky * clouds.a;
    }
    return sky;
}

#endif
