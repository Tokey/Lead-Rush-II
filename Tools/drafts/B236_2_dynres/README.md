# B236 Step 2: Governor-Managed Dynamic Resolution (STP)

## What Changes
1. **`Assets/LR2/Runtime/Core/UpscalerBackend.cs`**:
   - Adds `IsGovernorScaling`, which is `true` only when `GovernorScale < 0.999f` and no scripted/bench pin flags (`LR2RunFlags.IsAutomatedRun`, `-lr2Quality`, `-lr2LegacyLighting`, `-lr2LightShots`) are active.
   - `ActiveKind` keeps `Native` (`100 %`, player's chosen AA) when `UpscalerMode == Native` and the governor is at Tier 0 (`GovernorScale == 1f`). Only when the governor detects sustained over-budget frame time and steps to Tier 1/2/3 does `ActiveKind` engage `LR2UpscalerKind.STP` (`85%` -> `75%` -> `67%`) and restore `Native` when budget recovers or a study session begins.
   - `ApplyToCamera` explicitly keeps any camera with `cam.targetTexture != null` (PiP magnified scopes) at `allowDynamicResolution = false` (`100 %` native).
   - `ResolveDynamicResolutionPercentage()` returns `GovernorScale * 100f` when governor-managed STP is active under `UpscalerMode == Native`, while preserving the existing `_adaptivePercent * GovernorScale` curve when the player explicitly selects an upscaler in Settings.
2. **`Assets/LR2/Runtime/Core/LR2PerformanceGovernor.cs`**:
   - Enables scaling in `ApplyTier` whenever an upscaler is selected OR `UpscalerBackend.IsModeSupported(LR2UpscalerKind.STP)` is true.
   - Fires `UpscalerBackend.NotifyGovernorScaleChanged()` whenever `GovernorScale` changes so `ViewCameraQuality` updates the active camera immediately.
3. **`Assets/LR2/Runtime/Characters/ViewCameraQuality.cs`**:
   - Listens to `UpscalerBackend.GovernorScaleChanged` and tracks `UpscalerBackend.ActiveKind` so transitions between `Native` and governor-managed `STP` apply cleanly.
   - Replaces per-0.5s `FindObjectsByType<SoldierController>()` with zero-allocation `Combatant.FindLocalPlayer()`, and ignores any `targetTexture != null` camera.

## Expected Gain (ms) & Rationale
- **Expected GPU gain when GPU-bound**: `20%–35%` GPU frame time reduction (`~2.0–4.5 ms` at `1440p`/`4K` or under DXR/Ultra load) when the governor steps to Tier 1 (`85%` -> `72%` pixels) or Tier 2 (`75%` -> `56%` pixels).
- **At rest / within budget**: `0.0 ms` change and **zero** visual change (`Native 100%` and original AA mode preserved until the governor steps down, or unless the player chooses STP/TAAU/FSR1/DLSS/FSR2 in Settings).

## Exact Bench Command (Before and After)
Note: `LR2PerformanceGovernor` is intentionally disabled under `-lr2AimBench` (`LR2RunFlags.IsAutomatedRun`) so pinned HLI benches stay untouched!
To verify the HLI bench pin is untouched (`Performant`, `100%` Native, `82..155 Hz`):
```powershell
py -3 Tools/b236_perf_bench.py --run --out Logs/b236_s2_hli_before --scene LR2_Saltworks --seconds 45 --quality Performant --legacy-lighting --repeats 3
py -3 Tools/b236_perf_bench.py --run --out Logs/b236_s2_hli_after --scene LR2_Saltworks --seconds 45 --quality Performant --legacy-lighting --repeats 3
py -3 Tools/b236_perf_bench.py --compare Logs/b236_s2_hli_before Logs/b236_s2_hli_after
```
To measure STP dynamic resolution in a live GPU-bound playtest or Settings->Upscaler=STP test:
- Run `Lead Rush II.exe` in Skirmish (`Saltworks`, `High` or `Ultra`, `1440p`), either by toggling `Settings -> Graphics -> Upscaler = STP` or under sustained `< 46 fps` load (`Tier 1` after `4 s`), and check `Logs/LR2_P3/LR2_Saltworks_frame_timing.txt` (`upscaler=HDRP STP`, `renderScalePercent`, `avgGpuMs`) plus inspect a 4x/ACOG PiP scope to confirm crisp reticle rendering.

## How to Turn It Off
- In `UpscalerBackend.cs`, revert `IsGovernorScaling` to `false` or revert this draft. Players can also leave `Upscaler = NATIVE` (default, 100% native when within budget) or pass `-lr2NoPerfGovernor`.

## What Could Go Wrong
- Switching `hd.antialiasing` to TAA and enabling `allowDynamicResolution` on Tier 1 transition could cause a single-frame TAA history reset if the player was using SMAA/FXAA/Off.
- If `AssetSupportsDrs` is false on an unsupported graphics API (e.g. D3D11 fallback), `IsModeSupported(LR2UpscalerKind.STP)` returns `false` and the governor falls back to DXR suppression at Tier 1 just as before.
- Scope PiP cameras must never receive `allowDynamicResolution = true`; guarded both in `ViewCameraQuality` and `UpscalerBackend.ApplyToCamera`.
