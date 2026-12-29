# Lighting, sky and ray tracing (B213, 12-12)

This page applies from build `12.12.26.2` on (storm sky and the lighting-shot storm pass from `12.12.26.5`). The code is `LR2RayTracingController.cs` (applies everything at runtime and on every scene load), `LR2SkyCatalog.cs` (the HDRIs and which map uses which), `LR2GraphicsCli.cs` (command-line pins) and `LR2HdriImport.cs` (editor import). The map scenes were not rebuilt: the sky switch happens at runtime on the maps' existing volumes.

## What was wrong

- The graphics presets were inverted. The preset index was used as the quality-level index, and level 0 is High Fidelity. So `LOW` ran High Fidelity and `HIGH`/`ULTRA` ran Performant. This machine had `HIGH` saved, so the game (and every HLI bench) has been running on Performant.
- No HDRI was used anywhere. `ApplyHdriSky` in the map builder ignored its HDRI path and always built the physical sky. The project had no CC0 HDRI.
- No global illumination existed without DXR. GI was only switched on together with ray tracing, so non-RTX players got none.
- Ray tracing stopped at reflections, GI and AO. There were no ray-traced shadows, and High Fidelity did not support screen-space shadows, which they need.

## What it does now

The presets map by level name: `LOW` = Performant, `MEDIUM` = Balanced, `HIGH` = High Fidelity, `ULTRA` = High Fidelity with ray tracing switched on. Saves keep the label the player saw (new key `v13.GraphicsPreset`, migrated from the old `Quality`).

The sky setting (`SKY: PHYSICAL | HDRI`, default HDRI) selects the sky. Each combat map gets a CC0 Poly Haven sky (4k Radiance, [credits](../THIRD_PARTY_ASSETS.md)):

| Map | HDRI | Map sun | HDRI sun |
|---|---|---:|---:|
| Saltworks, main menu | Citrus Orchard Road (pure sky) | 14 deg (`SaltworksConfig.asset`; `LR2SkyCatalog` comment notes 21 deg), low and warm | diffuse, 30 deg |
| Deadsector | Overcast Soil (pure sky) | 25 deg, rain | none (overcast) |
| Foundry | Autumn Field (pure sky) | 34 deg | 29 deg |
| Test Range, Aim Lab | Kloofendal 48d Partly Cloudy (pure sky) | 46 / 52 deg | 48 deg |

- The sun disc is clamped. Two HDRIs have a sun disc up to 150,000 times the sky. The import clamps it at 8x the 99.9th percentile of the sky, so the HDRI does not light the scene a second time next to the directional light. The files themselves are unmodified.
- The sky is turned to the map's sun. The sky is rotated so its sun sits on the directional light's azimuth. The importer puts +Z at the image centre. The first measurement assumed +X at the centre; the Foundry check showed the HDRI sun exactly 90 deg off, and the catalog now uses the right convention.
- The brightness comes from the light. Sky lux = the HDRI's own sky-to-sun ratio (0.22 to 0.6) x the map's storm-free horizontal sun lux. It becomes the HDRISky multiplier through the sky lux the file gives at multiplier 1. HDRP only measures that in the editor inspector, so it is precomputed (`Tools/hdri/hdri_measure.py`). `v13.SkyBrightness` scales it.
- The HDRI has its own clouds, so in fair weather the volumetric clouds are off and the 2D cloud layer is at opacity 0 under it. As a storm builds, both come back (`SkyCloudMotion`: the volumetric deck ramps in, the cloud layer goes to 0.85 opacity) and the HDRI dims with the rain, to 25 % in a full thunderstorm. That way rain never falls from a clear blue sky. This matters at every match start: `MatchManager` opens each match (outside Aim Lab) with a 38 s thunder shower.

Global illumination (`GLOBAL ILLUMINATION`, default on) is ray traced with DXR. Without DXR it is screen-space (SSGI) on High Fidelity (medium) and Balanced (low). Performant has no SSGI.

Ray tracing (`RAY TRACING (DXR)`, needs an RTX/RX 6000+ GPU, Direct3D 12 and High Fidelity) covers reflections, GI and AO as before, plus ray-traced sun shadows (`RT SUN SHADOWS (DXR)`, default on). SSR, GI and AO quality and the volumetric cloud steps follow the level (Performant 32/4, Balanced 48/5, High Fidelity 64/6).

## Checking it

```text
"Lead Rush II.exe" -lr2AimBench -lr2BenchScene LR2_Foundry -lr2BenchSeconds 50 -lr2Quality HighFidelity -lr2LightShots -lr2OutDir <out> -lr2QuitOnDone
```

This command saves the same views with both skies, namely toward the sun, under the sun, N/E/S/W and the player's view, first in forced clear weather (the match-start shower is ended), then under a forced thunderstorm (`*_storm_undersun`, `*_storm_N`). Under a roof the shot camera stands on top of it. The shots go to `<out>/lightshots`, with the applied state logged. The check on 12-12 covered all four maps (RTX 3080, 1280x720, High Fidelity, DXR on):
- On Test Range, the HDRI sky and fill light look right, and shadows are unchanged.
- In the Saltworks and Deadsector indoor spawns, the HDRI gives a neutral, slightly cool fill instead of the physical sky's strong sepia.
- The Foundry check found the 90 deg sun offset and the clear-sky-in-a-storm mismatch. The offset was fixed in `12.12.26.2` and the storm sky in `12.12.26.5`.

A second check ran on 12-12 00:30-00:40 on `12.12.26.3` to `12.12.26.5`:
- For sun alignment (Test Range, camera aimed along the light), the HDRI sun sits 3 px (0.3 deg) from the centre in azimuth and 22 px (1.8 deg) high, which is the HDRI's own sun elevation against the light's.
- On Foundry and Deadsector with forced clear weather, the autumn sky is clear with its sun over the light; Deadsector's overcast HDRI is grey.
- On Foundry, Saltworks and Deadsector with a forced thunderstorm, the HDRI sky goes dark and the clouds close over it, which gives the same mood as the physical storm (cooler, where the physical one is sepia). The runs logged 0 exceptions.

## Frame cost (12-12, play build `12.12.26.6`)

The measurements used 30 s Saltworks matches with 4 bots on an RTX 3080 at 1280x720 windowed, with frame times from the Ticks log:

| Setting | Average frame | p95 | f/s |
|---|---|---|---|
| High Fidelity, DXR off (screen-space GI) | 11.7 ms | 15 ms | 85 |
| Balanced | 11.6 ms | 15 ms | 86 |
| High Fidelity, DXR on (ray-traced GI, reflections, AO, sun shadows) | 25.2 ms | 31 ms | 40 |

Ray tracing costs about 13.5 ms a frame on this card. Before B213 the `HIGH` preset silently ran the cheapest level, so a saved `RAY TRACING` = on did nothing. From `12.12.26.2` on it applies. Turning `RAY TRACING (DXR)` off in Settings gives the full frame rate.

## The HLI bench is pinned to the old rendering

`run_hli3_iteration.ps1` passes `-lr2Quality Performant -lr2NoRayTracing -lr2LegacyLighting -lr2Sky Physical -lr2NoPoses`. That is exactly what the benches ran before. The pin must stay fixed between iterations so the frame-time and bot terms stay comparable. All switches are listed in [TOOLING.md](TOOLING.md#graphics-pins-lighting-shots-and-replay-checks-b212-b213-12-12).

## War look, stronger HDR and new lights (B420, 12-28)

This is in the source on the `real-view` branch. It is not in a full Unity build yet. Frame cost has not been measured reliably. The builders' pictures are normal-range (SDR) stills. Their notes say they did not check the gunfire or the new lamps on an HDR screen.

Why the picture was pale: the grade of 12-26 had low contrast, a weak toe and raised shadows. The HDR curve of the V84 build also cut bright lights down. Both are changed.

- **Grade** (`LR2LookDirector.cs`). Deeper blacks and more contrast, set per map. The white balance is set so that grey concrete looks grey and rust, brick, paint, fire and low sun keep their own colours. Under dark clouds no blue cast is added. `-lr2BlandOld` shows the old picture.
- **HDR** (`LR2HdrOutput.cs`). Dark and middle tones stay readable. Above them the curve climbs faster, so lamps, flames and lit cloud reach the peak of the display. Only sunlit surfaces are held back. `-lr2HdrStrength 0` turns the climb off.
- **War lights** (`World/LR2WarLights*.cs`). Work lamps, floodlights, strings of bulbs, beacons, headlights, fires behind walls, flares and searchlights. Then wall lamps and ceiling tubes all over the walkable ground, floor embers and puddles under lamps. A small pool of real lights goes to the nearest ones. A lamp whose wall is broken goes out. Rounds pass through the new fixtures, so they cannot be shot out. `-lr2NoWarLights`, `-lr2NoPosts`, `-lr2NoWarSky`.
- **Storm.** Lightning comes more often, in several strokes with dark between them, each from another place, so shadows jump. Clouds are lit from inside. The storm is very slightly darker, and Saltworks gets some exposure back. `-lr2OldStorm` shows the old storm.
- **Fire and smoke.** The new shader `LR2_FireSheet.shader` lights the simulated fire and smoke from the sun, the sky, two fire lamps and lightning. The far smoke columns use the same sheet.

Still weak: corners far from every lamp are nearly black in a storm, mostly in Saltworks and inside Deadsector. The new wall lamps cast no shadows, so some light can show on the far side of a thin wall.

All switches are in [TOOLING.md](TOOLING.md#war-look-explosions-and-animation-repairs-b420-to-b422-12-28).
