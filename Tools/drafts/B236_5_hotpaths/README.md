# B236 Step 5: Safe Runtime Hotpath Optimizations (Zero Behavior / Visual Change)

## What Changes
All edits are strictly outside Claude's active file list and outside Drafts 1–4, and introduce zero changes to gameplay, bot logic, telemetry output, or visuals:

1. **`Assets/LR2/Runtime/Core/LR2Math.cs` (`CachedMainCamera`) + callers (`WeaponLaser.cs`, `Tracer.cs`, `SoldierVisuals.cs`, `FoliageSway.cs`, `LightFlicker.cs`, `WeatherSystem.cs`, `HitFeedbackHUD.cs`)**:
   - Adds a per-`Time.frameCount` cached `Camera.main` helper (`LR2Math.CachedMainCamera()`) with `SubsystemRegistration` reset, replacing 15–35+ `FindGameObjectWithTag("MainCamera")` lookups per frame across active tracers, lasers, friendly markers, foliage, lights, weather, and hit feedback.
2. **`Assets/LR2/Runtime/UI/HitFeedbackHUD.cs`**:
   - Adds `_settled` idle sleep in `Update()`: once hitmarker, kill skull, armor break, zone label, world pip, and damage popups finish fading to alpha `0`, `Update()` returns immediately on idle frames instead of running 300+ lines of math and dirtying Canvas UI elements every frame.
   - Shares one lazy `CachedMainCamera()` lookup only while world pip or damage popups are active.
3. **`Assets/LR2/Runtime/World/WeatherSystem.cs`**:
   - Caches `_rainLowPass` (`AudioLowPassFilter`) once in `CreateRainAudio()` and caches `_cachedLocalCombatant` / `_cachedLocalSoldier` in `ActiveViewCamera()`.
   - Resolves `ActiveViewCamera()` once per `Update()`, skips the 5-ray `LR2Audio.IsIndoors(...)` hemisphere probe when rain is off/silent, and throttles indoor raycasts during rain to `0.15 s` or `0.4 m` camera movement.
   - Removes redundant overwritten writes to `sun.intensity` and `_fog`.
4. **`Assets/LR2/Runtime/Weapons/WeaponLaser.cs`**:
   - Skips raycasting when `owner.IsDead`, throttles `SyncLaserColor()` (`Combatant.FindLocalPlayer()`) to `2 Hz` once initialized, and guards `_beam`/`_dotRenderer`/`_spill` `.enabled` writes with `!=` checks.
5. **`Assets/LR2/Runtime/Characters/SoldierVisuals.cs`, `World/LightFlicker.cs`, `Audio/LR2AudioEnvironment.cs`, `Game/AmmoCrate.cs`, `UI/CombatPostFX.cs`**:
   - `SoldierVisuals`: reuses `Combatant.FindLocalPlayer()` once per `LateUpdate`, guards `_markerRenderer.enabled`.
   - `LightFlicker`: staggers flickering to 1/4 rate when `> 50 m` from the camera (well past practical point-light fade distance).
   - `LR2AudioEnvironment`: skips rewriting `AudioSource.volume` when unchanged.
   - `AmmoCrate`: caches `_cachedLpSoldier` and guards `indicator`/`indicatorRenderer` `.enabled` writes.
   - `CombatPostFX`: syncs `MotionBlur`/`FilmGrain` on `LR2Settings.Changed` instead of every frame, and skips writing HDRP `VolumeParameter` overrides when `(vig, ab, sat, contrast)` are unchanged.
6. **Zero-Alloc `IReadOnlyList` Indexing & Component Caching (`Combatant.cs`, `OrbDrone.cs`, `TacticalBotBrain.cs`, `AdaptiveDifficultyTracker.cs`, `CameraShake.cs`, `SpectatorCamera.cs`)**:
   - Replaces `foreach` loops over `IReadOnlyList<T>` (`Combatant.All`, `TacticalPoint.All`, `SpawnPoint.All`, `CoverPoint.All`, `mm.Participants`) with indexed `for` loops to eliminate heap-boxed `List<T>.Enumerator` allocations.
   - Replaces `FindObjectsByType<SoldierController>()` in `CameraShake.FindLocal()` with `Combatant.FindLocalPlayer()` + cached component, and caches `SpectatorCamera` target `SoldierController`/`BotController` plus `OnGUI()` scratch collections.
7. **`Assets/LR2/Runtime/UI/TuringTestHUD.cs`**:
   - Caches title, meta strings, and integer seconds for the timer and watched readout so TMP `.text` is only rebuilt/assigned when the displayed value changes.

## Expected Gain (ms) & Rationale
- **Expected CPU gain**: `0.25 to 0.7 ms` per frame (plus lower GC allocation / reduced Gen0 spikes during firefights, idle play, and spectating).
- **Why**: Eliminates 5 `Physics.Raycast` calls per frame in dry weather (`WeatherSystem.IsIndoors`), eliminates idle UI Canvas dirtying in `HitFeedbackHUD`, removes dozens of `Camera.main` tag searches and `GetComponent` calls per frame, and removes boxed `IReadOnlyList` enumerator allocations in AI brain / drone / tracker ticks.

## Exact Bench Command (Before and After)
Before applying:
```powershell
py -3 Tools/b236_perf_bench.py --run --out Logs/b236_s5_before --scene LR2_Saltworks --seconds 45 --quality Balanced --repeats 3
```
After applying (`py -3 Tools/apply_draft.py Tools/drafts/B236_5_hotpaths --apply`):
```powershell
py -3 Tools/b236_perf_bench.py --run --out Logs/b236_s5_after --scene LR2_Saltworks --seconds 45 --quality Balanced --repeats 3
py -3 Tools/b236_perf_bench.py --compare Logs/b236_s5_before Logs/b236_s5_after
```
Also verify HLI bench (`-lr2LegacyLighting`, `Performant`) and `LR2QABotRunner` across all scenes (`0` errors, `82..155 Hz`).

## How to Turn It Off
- Revert the edits from `Tools/drafts/B236_5_hotpaths/edits.json` (no new files or settings toggles were added; compiles directly with existing `LR2.Runtime.csproj`).

## What Could Go Wrong
- `HitFeedbackHUD._settled`: if a caller externally modifies `_hitTime` / `_killTime` without calling `TriggerFeedback` / `SetAlpha` (no external caller does; all fields are `private`), `Update()` would stay settled until the next hit.
- `WeatherSystem`: caching `_cameraIndoors` at `0.15 s` / `0.4 m` means stepping through a doorway during heavy rain has at most a `0.15 s` (`9`-frame) transition lag for indoor audio LPF / near-rain cutoff (smoothed over `1/3 s` lerp anyway).
- `AdaptiveDifficultyTracker._botCache` / `SpectatorCamera._botLookup`: dictionaries clear on `SubsystemRegistration` / scene change (`SpectatorCamera` is per-scene); dead/destroyed combatants return `null` on Unity's `== null` check.
