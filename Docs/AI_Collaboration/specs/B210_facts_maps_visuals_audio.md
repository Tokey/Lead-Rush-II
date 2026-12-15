# B210 Fact Sheet: Maps, Visuals, and Audio

## Maps and Playable Bounds
- Playable map count: 5 scenes (Saltworks, Deadsector, Foundry, TestRange, AimLab) (`Assets/LR2/Editor/LR2MapBuilder.cs:65`, `Assets/LR2/Editor/LR2MapBuilder.ExtraMaps.cs:24,306,506,690`).
- Saltworks playable bounds: 54 m x 46 m (`x` in `[-27, 27]`, `z` in `[-23, 23]`), with ControlHouse, Workshop, Warehouse, LoadingDock, ContainerYard, Quay, and MidYard (`Assets/LR2/Editor/LR2MapBuilder.cs:39,80-87`).
- Saltworks terrain size: 160 m x 96 m surrounding terrain with seed 1717 (`Assets/LR2/Editor/LR2MapBuilder.cs:1102`, `Assets/LR2/Data/Map/SaltworksConfig.asset:16`).
- Deadsector playable bounds: 56 m x 56 m (`x` in `[-28, 28]`, `z` in `[-28, 28]`), urban intersection on a 130 m x 130 m asphalt base with 4 corner sidewalks and seed 4021 (`Assets/LR2/Editor/LR2MapBuilder.ExtraMaps.cs:26-38`).
- Foundry playable bounds: 56 m x 56 m (`x` in `[-28, 28]`, `z` in `[-28, 28]`), industrial complex with a central sunken pipe trench (`x` in `[-5.5, 5.5]`, `z` in `[-14, 14]`, floor `y = -1.5 m`) and seed 7042 (`Assets/LR2/Editor/LR2MapBuilder.ExtraMaps.cs:308-318`).
- TestRange playable bounds: 60 m x 60 m (`x` in `[-30, 30]`, `z` in `[-30, 30]`), flat 3-court training bay with yardage lines at -20, -10, 0, +10, and +20 m and seed 1001 (`Assets/LR2/Editor/LR2MapBuilder.ExtraMaps.cs:508-523`).
- AimLab playable bounds: 32 m x 38 m (`x` in `[-16, 16]`, `z` in `[-12, 26]`), procedural studio grid shooting bay with seed 2026 (`Assets/LR2/Editor/LR2MapBuilder.ExtraMaps.cs:692-700`).
- B214 visual-only reskin: `ReskinMap` runs after `GenerateCoverPoints` and before `BuildMinimap`, swapping pirate-pack props for industrial drums and procedural steel/brick/concrete textures while preserving colliders, NavMesh, spawns, cover points, and `_rnd` draws (`Assets/LR2/Editor/LR2MapBuilder.Reskin.cs:13-25,47-59`).

## Lighting, Sky, and Graphics Presets
- Saltworks lighting: sun elevation 14 deg, azimuth 250 deg, intensity 14,000 lux, color temperature 3900 K (`Assets/LR2/Data/Map/SaltworksConfig.asset:27-30`).
- Deadsector lighting: sun elevation 25 deg, azimuth 225 deg, intensity 20,000 lux, color temperature 4300 K (`Assets/LR2/Editor/LR2MapBuilder.ExtraMaps.cs:278`).
- Foundry lighting: sun elevation 34 deg, azimuth 245 deg, intensity 24,000 lux, color temperature 4300 K (`Assets/LR2/Editor/LR2MapBuilder.ExtraMaps.cs:478`).
- TestRange lighting: sun elevation 46 deg, azimuth 215 deg, intensity 28,000 lux, color temperature 6200 K (`Assets/LR2/Editor/LR2MapBuilder.ExtraMaps.cs:662`).
- AimLab lighting: sun elevation 52 deg, azimuth 25 deg, intensity 32,000 lux, color temperature 6200 K (`Assets/LR2/Editor/LR2MapBuilder.ExtraMaps.cs:769`).
- B213 HDRI sky catalog: 4 CC0 4K Poly Haven HDRIs mapped per scene (`citrus_orchard_road_puresky` for Saltworks and MainMenu, `overcast_soil_puresky` for Deadsector, `autumn_field_puresky` for Foundry, `kloofendal_48d_partly_cloudy_puresky` for TestRange and AimLab) (`Assets/LR2/Runtime/Core/LR2SkyCatalog.cs:28-50`).
- Sky mode switch: `LR2Settings.SkyMode` 0 uses the built physical sky with volumetric clouds, and `SkyMode` 1 swaps to the clamped CC0 HDRI rotated to the directional light azimuth (`Assets/LR2/Runtime/Core/LR2RayTracingController.cs:14-16,105`).
- Quality preset contract: `Low` maps to `Performant`, `Medium` maps to `Balanced`, `High` maps to `High Fidelity`, and `Ultra` maps to `High Fidelity` with ray tracing enabled (`Assets/LR2/Runtime/Core/GraphicsPresetContract.cs:12,18-24`).
- Global illumination and clouds per tier: DXR uses ray-traced GI/SSR/AO plus ray-traced sun shadows on `High Fidelity` (Direct3D 12, RTX/RX 6000+), non-DXR falls back to SSGI on `Balanced` and `High Fidelity`, and volumetric clouds use 32/4, 48/5, or 64/6 primary/light steps (`Assets/LR2/Runtime/Core/LR2RayTracingController.cs:17-22,131-160`).
- Upscaler backends: 6 modes (`Native`, `STP`, `TAAU`, `FSR1`, `DLSS`, `FSR2`), with `DefaultQualityScalePercent = 77%` and adaptive range 68% to 85% targeting 13.5 ms GPU budget (`Assets/LR2/Runtime/Core/UpscalerBackend.cs:8-29`).
- B226 runtime performance governor: monitors unscaled frame time against target FPS (1.30x/1.50x/1.75x thresholds over 4.0/4.5/5.0 s; 0.82x recovery over 8.0 s) across 3 tiers (dynamic render scale 0.85/0.75/0.67 when an upscaler is active, runtime DXR suppression at tier 2 or tier 1 without upscaler, and 1-step quality drop at tier 3) (`Assets/LR2/Runtime/Core/LR2PerformanceGovernor.cs:166-235`).
- Governor safety exclusions: disabled automatically during scripted runs, `-lr2LegacyLighting`, `-lr2LightShots`, `-lr2Quality`, and `-lr2NoPerfGovernor`, and holds at full quality during Experiment, Turing Test, and Replay Studio sessions (`Assets/LR2/Runtime/Core/LR2PerformanceGovernor.cs:66-78,131-136`).

## Weather, Destruction, and Decals
- Dynamic weather cycle: 5 presets (`DuskClear`, `Overcast`, `Drizzle`, `Thunderstorm`, `Fog`) with hold time 70 to 150 s, transition time 30 s, max rain rate 5,000 particles/s, and lightning illuminance 9,000 lux (`Assets/LR2/Runtime/World/WeatherSystem.cs:12,51-61,71-72`).
- Destructible props: default `maxHealth = 90`, explosions deal 2.4x incoming damage, damage stages trigger at <= 65% (0.80 tint) and <= 30% (0.62 tint) without leaning the collider/NavMesh transform, and explosive props detonate with `blastRadius = 5.5 m` and `blastDamage = 85` (`Assets/LR2/Runtime/World/DestructibleProp.cs:19,24-25,72,87-97`).
- Impact decal policy: projects on all `SurfaceType` values except `Water` and `Fabric`, using depth 0.06 m on `Glass` and 0.16 m on all other surfaces to prevent wall bleed-through (`Assets/LR2/Runtime/FX/SurfaceDecalPolicy.cs:9-12,30-32`).

## Audio and Adaptive Music
- Pooled 3D audio engine: up to 72 voices (`MaxVoices = 72`), speed of sound 343 m/s, occlusion volume 0.45 and low-pass cutoffs 1100 Hz (full) / 3200 Hz (partial), air absorption distance 160 m down to 3800 Hz, and HDR duck recovery 1.6/s (`Assets/LR2/Runtime/Audio/LR2Audio.cs:14-29`).
- Weapon tail router: limits environmental weapon tails to at most 4 overlapping tails (`maxOverlappingTails = 4`) with 0.045 s minimum gap, at 1.0 indoor gain and 0.65 outdoor gain (`Assets/LR2/Runtime/Audio/WeaponSoundTailRouter.cs:8-11,16`).
- Adaptive music director: uses `Music_Menu` in menus and per-map 3-stem loops (`Calm`, `Tension`, `Combat`) plus `Overdrive`, winning/losing momentum stems, drumroll/brass surge cues, and winning/losing outcome stingers, with headroom ceilings from 0.14 (calm) to 0.56 (outcome) (`Assets/LR2/Runtime/Audio/LR2MusicDirector.cs:12-28,69-77`).

## Terms
- `B213` lighting revamp: Lighting architecture pass adding CC0 HDRI sky matching, SSGI fallback for non-DXR GPUs, and ray-traced sun shadows while keeping `-lr2LegacyLighting` for the HLI bench.
- `B214` reskin: Visual-only prop and material replacement pass that swaps pirate-pack assets for industrial props without altering any collider, NavMesh, spawn, or cover point.
- `LR2PerformanceGovernor`: Automatic runtime frame-time governor (`B226`) that temporarily steps down upscaler render scale, DXR, and quality level without modifying saved PlayerPrefs.
- `WeaponSoundTailRouter`: Allocation-free limiter that caps overlapping environmental gunshot reverb tails and scales indoor versus outdoor tail gain.
