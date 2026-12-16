# B236 Step 1: Frame Timing Stats & CPU/GPU Telemetry Split

## What Changes
1. **`ProjectSettings/ProjectSettings.asset`**: Sets `enableFrameTimingStats: 1` (was `0`), enabling Unity's `FrameTimingManager` at runtime so `FrameTimingManager.IsFeatureEnabled()` returns `true` in `PerformanceFrameTelemetry.cs` and `UpscalerBackend.cs`.
2. **`Assets/LR2/Runtime/World/ExperimentTelemetryRecorder.cs`**:
   - On the main thread in `BeginSave()` (before `Task.Run`), snapshots `PerformanceFrameTelemetry.TryGetSummary(...)` for `avgCpuMs`, `avgGpuMs`, and `p99GpuMs`.
   - Writes `avgCpuMs`, `avgGpuMs`, and `p99GpuMs` into `frameDelivery` in `Meta_*.json`.
3. **`Tools/b236_perf_bench.py`**: Reads `avgCpuMs`, `avgGpuMs`, and `p99GpuMs` from `Meta_*.json` `frameDelivery` as fallback when `*_frame_timing.txt` is absent or unmatched (still preferring `*_frame_timing.txt` when present).

## Expected Gain (ms) & Rationale
- **Frame time gain**: ~`0.0 ms` (measurement infrastructure step; negligible overhead from `FrameTimingManager.CaptureFrameTimings()` once per frame).
- **Why**: Previously `enableFrameTimingStats: 0` left `avgCpuMs` and `avgGpuMs` at `0.00` in telemetry and silently disabled `UpscalerBackend`'s GPU-budget adaptive feedback loop (`UpscalerBackend.cs:248`). Enabling it separates CPU-bound vs GPU-bound maps (`Saltworks` vs `Deadsector`/`Foundry`) and unlocks Step 2's GPU-budget scaling.

## Exact Bench Command (Before and After)
Before applying (baseline):
```powershell
py -3 Tools/b236_perf_bench.py --run --out Logs/b236_s1_before --scene LR2_Saltworks --seconds 45 --quality Balanced --repeats 3
```
After applying (`py -3 Tools/apply_draft.py Tools/drafts/B236_1_timing --apply`, rebuild player or run bench):
```powershell
py -3 Tools/b236_perf_bench.py --run --out Logs/b236_s1_after --scene LR2_Saltworks --seconds 45 --quality Balanced --repeats 3
py -3 Tools/b236_perf_bench.py --compare Logs/b236_s1_before Logs/b236_s1_after
```
Also verify HLI bench pin compatibility (`-lr2LegacyLighting`, `Performant` at `82..155 Hz`):
```powershell
py -3 Tools/b236_perf_bench.py --run --out Logs/b236_s1_hli --scene LR2_Saltworks --seconds 45 --quality Performant --legacy-lighting --repeats 1
```

## How to Turn It Off
- Revert `enableFrameTimingStats: 0` in `ProjectSettings/ProjectSettings.asset`, or revert the draft commits. `ExperimentTelemetryRecorder.cs` gracefully emits `0.000` if `FrameTimingManager.IsFeatureEnabled()` is false or `PerformanceFrameTelemetry` is absent.

## What Could Go Wrong
- On some headless/software-rendered or batchmode runs (`-nographics`), `FrameTimingManager` may still report `0.0` for `gpuFrameTime`; `PerformanceFrameTelemetry` already guards `cpuMs > 0.01f` and `gpuMs > 0.01f` before averaging.
- Player build required for `ProjectSettings.asset` change to take effect in `Lead Rush II.exe` (editor play mode reads `ProjectSettings.asset` immediately after reimport).
- `Tools/validate_telemetry_schema.py` should be re-run on a sample match folder to confirm `Meta_*.json` remains valid.
