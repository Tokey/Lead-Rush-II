#ifndef LR2_KEYWORDS_INCLUDED
#define LR2_KEYWORDS_INCLUDED

// How the lights and the pictures of URP reach our lit shaders. Read with #include_with_pragmas, before every other file.
//
// URP has a keyword for each of its abilities, and every keyword doubles the number of programs a build has to compile: the first build of this
// version wanted 1,440 programs for one pass of one shader. What the pipeline assets of this project fix (LR2UrpSetup) is therefore fixed here too.
// A player and the editor then also run exactly the same programs.

// four cascades for the sun, lamps in clusters with shadows of their own, shadows that get wider with the distance, reflection probes in an atlas,
// light layers, light in physical units
#define _MAIN_LIGHT_SHADOWS_CASCADE 1
#define _ADDITIONAL_LIGHTS 1
#define _CLUSTER_LIGHT_LOOP 1
#define _ADDITIONAL_LIGHT_SHADOWS 1
#define _SHADOWS_SOFT 1
#define _SHADOWS_PCSS 1
#define _REFLECTION_PROBE_BLENDING 1
#define _REFLECTION_PROBE_BOX_PROJECTION 1
#define _REFLECTION_PROBE_ATLAS 1
#define _LIGHT_LAYERS 1
#define _EXPOSURE 1

// What one camera has and the next one has not (a scope, a reflection probe, a player who switches something off) is asked while the program runs.
#pragma dynamic_branch _ _SCREEN_SPACE_OCCLUSION
#pragma dynamic_branch _ _SCREEN_SPACE_REFLECTION
#pragma dynamic_branch _ _SCREEN_SPACE_IRRADIANCE
#pragma dynamic_branch _ _DBUFFER_MRT3
#pragma dynamic_branch _ _FOG_VOLUMETRIC

// URP's files keep the code of the last three only when their names are macros. So the answer is taken first and the macro is set after it.
bool LR2HasBouncedLight() { return _SCREEN_SPACE_IRRADIANCE; }
bool LR2HasDecals()       { return _DBUFFER_MRT3; }
bool LR2HasFog()          { return _FOG_VOLUMETRIC; }
#undef _SCREEN_SPACE_IRRADIANCE
#undef _DBUFFER_MRT3
#undef _FOG_VOLUMETRIC
#define _SCREEN_SPACE_IRRADIANCE 1
#define _DBUFFER_MRT3 1
#define _FOG_VOLUMETRIC 1

#endif
