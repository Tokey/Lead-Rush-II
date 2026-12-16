# B236 Step 3: HDRP Balanced & High Fidelity Asset Tuning

## What Changes
Updates only `Assets/Settings/HDRP Balanced.asset` and `Assets/Settings/HDRP High Fidelity.asset` (`Assets/Settings/HDRP Performant.asset` is left untouched for the pinned HLI bench):
1. **GPU Resident Drawer (`gpuResidentDrawerSettings.mode: 0 -> 1`)**: Enables Instanced Drawing via BatchRendererGroup (keeping `smallMeshScreenPercentage: 0` so no small detail pops out, and keeping `enableOcclusionCullingInCameras: 0` because GPU occlusion culling can hurt open maps like Saltworks and has known 6000.x edge cases).
2. **Mixed Cached Shadows (`allowDirectionalMixedCachedShadows: 0 -> 1`)**: Allows directional lights in Balanced and High Fidelity to use cached static shadow maps alongside dynamic casters when configured.
3. **Volumetric Fog Budget (`Fog_Budget`)**:
   - `HDRP Balanced.asset`: `[0.166, 0.333, 0.666]` -> `[0.125, 0.25, 0.45]`
   - `HDRP High Fidelity.asset`: `[0.25, 0.5, 0.75]` -> `[0.18, 0.36, 0.55]`

## Expected Gain (ms) & Rationale
- **Expected gain**: `0.3 to 1.5 ms` combined on `Balanced` and `High Fidelity` (primarily on `Saltworks` with `433` MeshRenderers and volumetric fog, and more once `B239` bevelled meshes increase static geometry).
- **Why**: GPU Resident Drawer batches static `MeshRenderer` draws into instanced BRG calls on the CPU (`0.3–1.0 ms` CPU draw-submission reduction on Saltworks), while trimmed volumetric fog froxel budgets cut GPU compute/raymarch cost (`0.2–0.5 ms` GPU) without visibly altering fog density.
- `HDRP Performant.asset` is unchanged, so HLI bench runs (`-lr2Quality Performant -lr2LegacyLighting`) keep `0` difference.

## Exact Bench Command (Before and After)
Before applying (`Balanced` on Saltworks):
```powershell
py -3 Tools/b236_perf_bench.py --run --out Logs/b236_s3_bal_before --scene LR2_Saltworks --seconds 45 --quality Balanced --repeats 3
```
After applying (`py -3 Tools/apply_draft.py Tools/drafts/B236_3_hdrp --apply`):
```powershell
py -3 Tools/b236_perf_bench.py --run --out Logs/b236_s3_bal_after --scene LR2_Saltworks --seconds 45 --quality Balanced --repeats 3
py -3 Tools/b236_perf_bench.py --compare Logs/b236_s3_bal_before Logs/b236_s3_bal_after
```
Also test `High Fidelity` (`--quality "High Fidelity"`):
```powershell
py -3 Tools/b236_perf_bench.py --run --out Logs/b236_s3_hf_after --scene LR2_Saltworks --seconds 45 --quality "High Fidelity" --repeats 3
```

## How to Turn It Off
- Revert `Assets/Settings/HDRP Balanced.asset` and `Assets/Settings/HDRP High Fidelity.asset` (restore `mode: 0`, `allowDirectionalMixedCachedShadows: 0`, and original `Fog_Budget` values).

## What Could Go Wrong
- **Player build BRG shader variants**: `ProjectSettings/GraphicsSettings.asset:58` has `m_BrgStripping: 0` (Automatic). In a standalone player build, if Unity strips BRG variants or if static batching (`m_StaticBatching: 1` in `ProjectSettings.asset`) conflicts with custom shaders/material property blocks on specific props, Unity logs warnings or falls back to SRP Batcher. Verify `LR2QABotRunner` and a player smoke test with `Balanced` and `High Fidelity` (0 errors, no missing meshes).
- **Fog banding**: If subtle volumetric fog banding appears in `LR2_Foundry` or `LR2_Saltworks` under Thunderstorm/Fog presets, raise the third `Fog_Budget` tier back toward `0.55` (Balanced) / `0.65` (High Fidelity).
- **Material/Mesh fallback**: Skinned meshes (`SoldierController`), `MaterialPropertyBlock` renderers, and destructible props automatically fall back to standard SRP Batcher rendering when GRD is enabled.
