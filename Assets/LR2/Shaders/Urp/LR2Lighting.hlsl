#ifndef LR2_LIGHTING_INCLUDED
#define LR2_LIGHTING_INCLUDED

// Light on our surfaces in URP. URP's own lit function is a simplified one; the maps, guns and soldiers were made under HDRP and were judged
// by eye there. This file therefore calculates the light the way HDRP's Lit material did: GGX with height-correlated visibility, Disney
// diffuse, the table of the light a rough surface really sends back, energy of several bounces between the bumps, tinted ambient occlusion,
// occlusion of reflections, micro shadows from the occlusion map and a sun with a size. Lamps, shadows, probes, screen reflections and the
// bounced light all come from URP.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/BSDF.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/ImageBasedLighting.hlsl"

// Set once per camera by LR2RenderFeature.
float4 _LR2LightParams;        // x: factor on the ambient light, y: factor on reflections, z: strength of the micro shadows, w: smallest roughness the sun meets
float4 _LR2ContactParams;      // x: 1 when the contact shadow picture is there
// Light of the open sky on a surface, one value for all objects. Unity also keeps one per object, and that one is empty for many of them: sights and
// other parts of a gun then mirrored the whole sky inside a dark hall.
float4 _LR2SkySH[7];
// How much of it counts. x: on solid surfaces of a camera without bounced light, y: on see-through things, z: share that every surface gets
// wherever the bounced light leaves it dark, w: share of the pictures of the surroundings in mirrors of a camera without screen reflections
float4 _LR2PlaceLight;
TEXTURE2D(_LR2_FGD);           // table made by LR2_FGD.shader
TEXTURE2D_X(_LR2ContactShadows);

struct LR2Surface
{
    float3 baseColor;
    float  metallic;
    float3 specularColor;       // used when hasSpecularColor is set
    bool   hasSpecularColor;
    float  smoothness;          // as painted: 0 rough, 1 mirror
    float  ambientOcclusion;    // of the texture
    float  specularOcclusion;
    float3 emissive;            // nits
    float  alpha;
    float  coatMask;
};

struct LR2Bsdf
{
    float3 N, V;
    float3 diffuseColor, f0;
    float  f90;
    float  perceptualRoughness, roughness;
    float  NdotV, clampedNdotV, partLambdaV;
    float3 specularFGD;
    float  diffuseFGD, energy;
    float  coatMask, coatPartLambdaV;
};

struct LR2Light
{
    float3 diffuse;
    float3 specular;
};

void LR2SampleFGD(float NdotV, float perceptualRoughness, float3 f0, float f90, out float3 specularFGD, out float diffuseFGD, out float reflectivity)
{
    // 64 x 64: the square root gives the steep side of the table more room
    float2 uv = float2(sqrt(NdotV), perceptualRoughness) * (63.0 / 64.0) + 0.5 / 64.0;
    float3 fgd = SAMPLE_TEXTURE2D_LOD(_LR2_FGD, sampler_LinearClamp, uv, 0).xyz;
    specularFGD = lerp(fgd.xxx * f90, fgd.yyy, f0);
    diffuseFGD = fgd.z;
    reflectivity = max(fgd.y, 1e-3);
}

LR2Bsdf LR2MakeBsdf(LR2Surface s, float3 N, float3 V)
{
    LR2Bsdf b = (LR2Bsdf)0;
    b.N = N;
    b.V = V;
    b.perceptualRoughness = PerceptualSmoothnessToPerceptualRoughness(s.smoothness);
    b.roughness = ClampRoughnessForAnalyticalLights(PerceptualRoughnessToRoughness(b.perceptualRoughness));
    if (s.hasSpecularColor)
    {
        b.diffuseColor = s.baseColor;
        b.f0 = s.specularColor;
        b.f90 = saturate(50.0 * dot(b.f0, 0.33));
    }
    else
    {
        b.diffuseColor = ComputeDiffuseColor(s.baseColor, s.metallic);
        b.f0 = ComputeFresnel0(s.baseColor, s.metallic, DEFAULT_SPECULAR_VALUE);
        b.f90 = 1.0;
    }
    b.NdotV = dot(N, V);
    b.clampedNdotV = ClampNdotV(b.NdotV);
#if defined(_MATERIAL_FEATURE_CLEAR_COAT)
    b.coatMask = s.coatMask;
    b.f0 = lerp(b.f0, ConvertF0ForAirInterfaceToF0ForClearCoat15(b.f0), b.coatMask);
    // the varnish is smoother than what it covers: the light that comes through it is spread as it enters
    float ieta = lerp(1.0, CLEAR_COAT_IETA, b.coatMask);
    float coatRoughnessScale = Sq(ieta);
    float sigma = RoughnessToVariance(PerceptualRoughnessToRoughness(b.perceptualRoughness));
    b.perceptualRoughness = RoughnessToPerceptualRoughness(VarianceToRoughness(sigma * coatRoughnessScale));
    b.roughness = ClampRoughnessForAnalyticalLights(PerceptualRoughnessToRoughness(b.perceptualRoughness));
    b.coatPartLambdaV = GetSmithJointGGXPartLambdaV(b.clampedNdotV, CLEAR_COAT_ROUGHNESS);
#endif
    float reflectivity;
    LR2SampleFGD(b.clampedNdotV, b.perceptualRoughness, b.f0, b.f90, b.specularFGD, b.diffuseFGD, reflectivity);
    b.energy = 1.0 / reflectivity - 1.0;
    b.partLambdaV = GetSmithJointGGXPartLambdaV(b.clampedNdotV, b.roughness);
    return b;
}

// color: light that arrives, with distance, cone and shadow. The colour of the surface is applied to the diffuse part at the very end.
void LR2AddLight(LR2Bsdf b, float3 L, float3 color, float minRoughness, inout LR2Light sum)
{
    float NdotL = dot(b.N, L);
    if (NdotL <= 0.0 || Max3(color.r, color.g, color.b) <= 0.0) return;
    float LdotV, NdotH, LdotH, invLenLV;
    GetBSDFAngle(b.V, L, NdotL, b.NdotV, LdotV, NdotH, LdotH, invLenLV);
    float3 specular = F_Schlick(b.f0, b.f90, LdotH) * DV_SmithJointGGX(NdotH, NdotL, b.clampedNdotV, max(b.roughness, minRoughness), b.partLambdaV);
    float diffuse = DisneyDiffuse(b.clampedNdotV, NdotL, LdotV, b.perceptualRoughness);
#if defined(_MATERIAL_FEATURE_CLEAR_COAT)
    float coatF = F_Schlick(CLEAR_COAT_F0, LdotH) * b.coatMask;
    specular *= Sq(1.0 - coatF);
    specular += coatF * DV_SmithJointGGX(NdotH, NdotL, b.clampedNdotV, max(CLEAR_COAT_ROUGHNESS, minRoughness), b.coatPartLambdaV);
    diffuse *= lerp(1.0, 1.0 - coatF, b.coatMask);
#endif
    sum.diffuse += color * (diffuse * NdotL);
    sum.specular += color * specular * NdotL;
}

float LR2ContactShadow(InputData inputData)
{
#if defined(_SURFACE_TYPE_TRANSPARENT)
    return 1.0;
#else
    if (_LR2ContactParams.x < 0.5) return 1.0;
    return LOAD_TEXTURE2D_X(_LR2ContactShadows, uint2(inputData.positionCS.xy)).r;
#endif
}

// The photographed sky and the reflection probe of a map know nothing of the roof above a spot. The bounced light does: a surface that gets a
// tenth of the light of the open sky also mirrors a tenth of it. The rest of what it mirrors is the room, and the light that comes from the room
// is known: it is the bounced light itself. What was found on the screen is right as it is.
float3 LR2OpenSky(float3 N) { return max(SampleSH9(_LR2SkySH, N), 0.0); }

float LR2SkyShare(float3 irradiance, float3 N)
{
    return saturate(Luminance(irradiance) / max(Luminance(LR2OpenSky(N)), 1e-4));
}

float3 LR2Mirrored(float3 direction, InputData inputData, float perceptualRoughness, float skyShare, float3 room)
{
    float4 screen = 0.0;
#if !defined(_SCREENSPACEREFLECTIONS_OFF)
    screen = GetScreenSpaceReflection(inputData.normalizedScreenSpaceUV, inputData.positionWS, perceptualRoughness);
    screen.rgb *= GetInvPreExposureMultiplier();
#endif
    float3 around = 0.0;
    if (screen.a < 1.0) around = CalculateIrradianceFromReflectionProbes(direction, inputData.positionWS, perceptualRoughness, inputData.normalizedScreenSpaceUV) * (skyShare * _LR2PlaceLight.w) + room * (1.0 - skyShare);
    return lerp(around, screen.rgb, screen.a);
}

// Everything that reaches the eye from a surface: x nits diffuse, specular apart, because glass keeps its reflections when it is see-through.
LR2Light LR2Shade(InputData inputData, LR2Surface s, bool transparent, bool receiveShadows, out float3 transmitted)
{
    LR2Bsdf b = LR2MakeBsdf(s, inputData.normalWS, inputData.viewDirectionWS);
    LR2Light direct = (LR2Light)0;
    half4 shadowMask = CalculateShadowMask(inputData);
    AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(inputData.normalizedScreenSpaceUV, transparent);
    uint layers = GetMeshRenderingLayer();

    Light sun = GetMainLight(inputData, shadowMask, ao, receiveShadows, transparent);
    if (IsMatchingLightLayer(sun, layers))
    {
        float NdotL = dot(b.N, sun.direction);
        float shadow = sun.shadowAttenuation * sun.distanceAttenuation;
        if (NdotL > 0.0 && shadow > 0.0)
        {
            shadow *= ComputeMicroShadowing(s.ambientOcclusion, NdotL, _LR2LightParams.z);
            if (receiveShadows) shadow = min(shadow, LR2ContactShadow(inputData));
            LR2AddLight(b, sun.direction, sun.color * shadow, _LR2LightParams.w, direct);
        }
    }

#if defined(_ADDITIONAL_LIGHTS)
    uint pixelLightCount = GetAdditionalLightsCount();
    #if USE_CLUSTER_LIGHT_LOOP
    [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
    {
        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, ao, receiveShadows, transparent);
        if (IsMatchingLightLayer(light, layers)) LR2AddLight(b, light.direction, light.color * (light.distanceAttenuation * light.shadowAttenuation), _LR2LightParams.w, direct);
    }
    #endif
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light light = GetAdditionalLight(lightIndex, inputData, shadowMask, ao, receiveShadows, transparent);
        if (IsMatchingLightLayer(light, layers)) LR2AddLight(b, light.direction, light.color * (light.distanceAttenuation * light.shadowAttenuation), 0.0, direct);
    LIGHT_LOOP_END
#endif

    // light from everywhere
    float screenAO = ao.indirectAmbientOcclusion;
    float3 ambientOcclusion = GTAOMultiBounce(min(s.ambientOcclusion, screenAO), b.diffuseColor);
    float specularFromScreen = GetSpecularOcclusionFromAmbientOcclusion(b.clampedNdotV, screenAO, PerceptualRoughnessToRoughness(b.perceptualRoughness));
    float3 reflectionOcclusion = GTAOMultiBounce(min(s.specularOcclusion, specularFromScreen), b.f0);
    float3 ambient = inputData.bakedGI * _LR2LightParams.x * b.diffuseFGD * b.diffuseColor * ambientOcclusion;

    float3 R = reflect(-b.V, b.N);
    float3 dominant = GetSpecularDominantDir(b.N, R, b.perceptualRoughness, b.clampedNdotV);
    float rough = PerceptualRoughnessToRoughness(b.perceptualRoughness);
    dominant = lerp(dominant, R, saturate(smoothstep(0.0, 1.0, rough * rough)));
    float skyShare = LR2SkyShare(inputData.bakedGI, b.N);
    float3 mirrored = b.specularFGD * LR2Mirrored(dominant, inputData, b.perceptualRoughness, skyShare, inputData.bakedGI);
#if defined(_MATERIAL_FEATURE_CLEAR_COAT)
    float coatIblF = F_Schlick(CLEAR_COAT_F0, b.clampedNdotV) * b.coatMask;
    mirrored *= Sq(1.0 - coatIblF);
    mirrored += coatIblF * LR2Mirrored(R, inputData, 0.0, skyShare, inputData.bakedGI);
#endif
    mirrored *= _LR2LightParams.y * reflectionOcclusion;

    LR2Light result;
    result.diffuse = b.diffuseColor * direct.diffuse + ambient + s.emissive;
    result.specular = (direct.specular + mirrored) * (1.0 + b.f0 * b.energy);
    transmitted = 1.0 - b.specularFGD;
    return result;
}

// Fills the parts of InputData that every pass needs in the same way.
void LR2FillInput(float3 positionWS, float4 positionCS, float3 normalWS, float3 vertexNormalWS, bool transparent, out InputData inputData)
{
    inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.positionCS = positionCS;
    inputData.normalWS = normalWS;
    inputData.geometricNormalWS = vertexNormalWS;
    inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(positionWS);
    inputData.shadowCoord = MainLightShadowsAvailable() ? TransformWorldToShadowCoord(positionWS, transparent, vertexNormalWS) : float4(0, 0, 0, 0);
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    inputData.preExposureMultiplier = GetPreExposureMultiplier();
}

void LR2FillAmbient(bool transparent, inout InputData inputData)
{
    float3 sky = LR2OpenSky(inputData.normalWS);
    inputData.shadowMask = half4(1.0, 1.0, 1.0, 1.0);
    if (transparent || !LR2HasBouncedLight())
    {
        inputData.bakedGI = sky * (transparent ? _LR2PlaceLight.y : _LR2PlaceLight.x);
        return;
    }
    GIParams gi = (GIParams)0;
    gi.positionWS = inputData.positionWS;
    gi.normalWS = inputData.normalWS;
    gi.viewDirWS = inputData.viewDirectionWS;
    gi.positionSS = inputData.positionCS.xy;
    gi.isSurfaceTypeTransparent = transparent;
    InitializeBakedGI(gi, inputData.bakedGI, inputData.shadowMask);
    inputData.bakedGI += sky * (_LR2PlaceLight.z * (1.0 - LR2SkyShare(inputData.bakedGI, inputData.normalWS)));
}

#endif
