# B239 Step 1 Draft: Bevelled Building Boxes & World-Metre Wall Spall

Drafted by Gemini (command-line file-only session) into `Tools/drafts/B239_apply/` for review and application by Claude. Implements plan item 1 of `Docs/AI_Collaboration/specs/B239.md`.

## Files

### New files (`new/`)
- `Assets/LR2/Editor/LR2BevelBox.cs` — verbatim copy of `Tools/drafts/B239_bevel/LR2BevelBox.cs` (C# 9, `netstandard2.1`, namespace `LR2.EditorTools`). Generates unit-space `[-0.5, +0.5]^3` rounded/bevelled box mesh data with anisotropic world-space radius, exact `+-0.5` bounds, continuous inverse-transpose-corrected normals, `0..1` per-face UVs, edge mask in vertex colour R/G/B, and deterministic world-metre corner/edge chips.
- `Assets/LR2/Editor/LR2BevelBoxUnity.cs` — verbatim copy of `Tools/drafts/B239_bevel/LR2BevelBox.Unity.cs` (namespace `LR2.EditorTools`, `LR2BevelBoxUnity.ToMesh` and `GetOrBuild`). Renamed without the middle dot to match `LR2.Editor` naming.

### Edits (`edits.json`)
1. **`Assets/LR2/Editor/LR2MapBuilder.cs`**
   - **Per-scene counters & summary (`ResetBevelStats`, `LogBevelSummary`):** tracks `_bevelledBoxes`, `_bevelAddedTris`, `_sceneBevelKeys`, `_warpedBevelWalls`, `_warpedAddedTris`, and `_sceneWarpedKeys` per scene and logs `[LR2] B239 bevel (<map>): ...` right before each `EditorSceneManager.SaveScene` (Saltworks and MainMenu here; Deadsector, Foundry, TestRange, and AimLab in `ExtraMaps.cs`).
   - **Asset-cached bevel helper (`GetBevelBoxMesh`):** builds a 2-segment bevelled mesh via `LR2BevelBox.MakeKey(size.x, size.y, size.z, radius, 2, chipSeed, chipProbability)` and `LR2BevelBox.BuildFromKey(key)`, and saves/updates it under `Assets/LR2/Meshes/Procedural/{MakeKeyString}.asset` (reusing `_procMeshes` and `AssetDatabase`, matching `GetOrBuildProcMesh`), so scenes reference mesh assets rather than scene-embedded meshes.
   - **`Box(..., bool bevel = true)` & exclusions (`ShouldBevelBox`, `IsBrokenOrWornMap`):** swaps the primitive cube's `MeshFilter.sharedMesh` via `ApplyMeshKeepBoxCollider` (keeping the primitive's `BoxCollider` centre, size, and GameObject name completely untouched) with `radius = Mathf.Min(0.03f, 0.15f * minDim)` and `2` segments. Chips (`chipProbability = 0.15f`, `chipSeed` hashed into `0..3`) are enabled only on Deadsector and Foundry non-floor/non-step/non-deck boxes; Saltworks, TestRange, AimLab, and MainMenu get `0` chips.
   - **Passing wall size into `GetWarpedWallMesh`:** `GetWarpedWallMesh` previously took only `(int variant, bool brokenTop, float breakDepth, float warpAmp)`. Its signature is now `GetWarpedWallMesh(int variant, Vector3 worldSize, bool brokenTop, float breakDepth = 0.22f, float warpAmp = 0.032f, bool allowCornerSpall = false)`. Every call site in `LR2MapBuilder.cs` (`WallWithFloor`, `MidYard` `ConcreteBlock`, `BrokenBoundary`) and `LR2MapBuilder.ExtraMaps.cs` (`RoofWest`/`RoofEast`, `Parapet`, `DeadBoundary`, `SkyTower_*`, `FoundryBoundary`, `TacticalBlock`) already has the exact `Vector3 size` in local scope and passes it directly into `GetWarpedWallMesh` (plus `IsBrokenOrWornMap(root)` for `WallWithFloor` and `true` for Deadsector `RoofWest`/`RoofEast`).
   - **Soft edges & world-metre spall in `GetOrBuildProcMesh` / `GetWarpedWallMesh`:**
     - `GetOrBuildProcMesh` adds a 2-arg overload `(..., Vector3 worldSize, float bevelRadius)` leaving `GetWarpedContainerMesh` and `GetRubbleMesh` untouched. When `bevelRadius > 0`, `AxisStops` inserts 2 bevel rings at `tan(22.5°)` (`0°, 22.5°, 45°, 67.5°, 90°` across every edge), `BevelUnitPoint` rounds the grid onto a world-radius `r = min(0.03 m, 0.15 * minDim)` box before `deform`, and world-space area-weighted normals are welded across coincident edge positions and stored as `normalize(nWorld * worldSize)` with `mesh.bounds = new Bounds(Vector3.zero, Vector3.one)`.
     - `GetWarpedWallMesh` quantises `worldSize` with `LR2BevelBox.QuantizeSize`, clamps the cantilever blast bow to world metres (`<= 2.8 cm` Z, `<= 1.8 cm` X, attenuated to `0` at X ends so wall joints stay sealed), and for `!brokenTop && allowCornerSpall` applies `6–10 cm` world-metre corner spall notches (`dyBot > 0.12 m` footing protection, `~15%` corner frequency `((v * 5 + cornerId) % 7) == 0`, per-axis cap `0.28 * axisSize`). New walls (`allowCornerSpall == false`: Saltworks, TestRange) receive `0` spall chips while keeping the 2-segment soft edge.

2. **`Assets/LR2/Editor/LR2MapBuilder.ExtraMaps.cs`**
   - Calls `ResetBevelStats()` in `BeginExtraMap` and `LogBevelSummary` before saving Deadsector, Foundry, TestRange, and AimLab.
   - Passes `bevel: false` to `Box()` and supplies `worldSize` to `GetWarpedWallMesh` on `RoofWest`/`RoofEast`, `Parapet`, `DeadBoundary`, `SkyTower_*`, `SkyTower_*_Pent`, `FoundryBoundary`, and `TacticalBlock`.

3. **`Assets/LR2/Editor/LR2MapBuilder.Reskin.cs`**
   - In `ReskinDeadsector()`, non-damaged `SkyTower_*` skyline blocks previously replaced `mf.sharedMesh` with `_cubeMesh`. They now swap to `GetBevelBoxMesh(ts, Mathf.Min(0.03f, 0.15f * minD), 0, 0f)` so they keep soft edges after the reskin pass.

## Excluded Callers (and Why)

1. **Minimum side `< 0.12 m`** (in `ShouldBevelBox`): skips thin strips, window panes, metal rack shelves/uprights (`0.08 m`), stair/balcony railings (`0.04–0.05 m`), `Doors` (`0.01 m`), floor/lane markers (`0.008–0.02 m`), `Warehouse/Floor` (`0.10 m`), `ControlHouse/Floor` & `Landing` (`0.10 m`), `ContainerYard/Catwalk` & `Bridge` (`0.10 m`), `AimLab/FiringBenchTop` & `LaneDividerBase` (`0.08 m`), `TestRange/PaneFrame*_Sill` (`0.10 m`), `RoofPanelCollapsed` (`0.06 m`). Bevelling `< 12 cm` parts adds vertices for sub-2 cm edges and risks `LR2PropAudit` thin-geometry noise.
2. **Glass** (`surface == SurfaceType.Glass`, `_m.glass`, or `"Glass"` in material name): `ControlHouse/Glass`, `Deadsector/Glass_*`, `TestRange/TestGlassPanelA/B`, `AimLab/LaneGlassDivider` stay flat crisp glass panes.
3. **Ground or floor plates wider than `20 m`** (`max(size.x, size.z) > 20f && size.y <= 0.6f && (parent.name == "Ground" || name contains "Floor")`): skips `Saltworks/Ground/QuaySlab` (`150 x 0.5 x 4`), `Deadsector/Ground/AsphaltBase` (`130 x 0.5 x 130`), `Deadsector/Ground/Sidewalk*` (`21 x 0.12 x 21`), `Foundry/Ground/FloorN/S/W/E` (`25..60 m`), `Foundry/Ground/TrenchFloor` (`12 x 0.5 x 30`), `TestRange/Ground/Court*` (`20 x 0.5 x 64`), `AimLab/Ground/BayFloor` (`32 x 0.5 x 38`), and `MainMenu/Floor` (`40 x 0.5 x 40`). Foundry's `Ret*` trench retaining walls (`y = 1.496 m`, `max <= 12.1 m`) and Saltworks' `QuayWall` (`y = 2.2 m`) are **not** excluded by this check so their visible walls still get bevelled.
4. **Triggers** (`col != null && col.isTrigger`): explicitly skipped in `ShouldBevelBox`.
5. **Callers that replace the mesh immediately after `Box()`** (`bevel: false` passed explicitly so `Box()` does not generate/cache an unused bevel asset):
   - `AddWarTornWallDetails` (`RubbleChunk` -> `GetRubbleMesh`)
   - `WallWithFloor` (`Seg*` when `wallPlaster`/`concrete`/`corrugated` -> `GetWarpedWallMesh` with soft edges)
   - `Container` (`GetWarpedContainerMesh`)
   - `MidYard` (`ConcreteBlock` -> `GetWarpedWallMesh`)
   - `BrokenBoundary`, `DeadBoundary`, `FoundryBoundary` (`GetWarpedWallMesh`)
   - `Deadsector` `CornerRuins` (`RoofWest`, `RoofEast`, `ParapetN/S/W/E` -> `GetWarpedWallMesh`)
   - `Deadsector` `SkyTower_*` / `_Pent` (`GetWarpedWallMesh`, then 2/3 swapped to `GetBevelBoxMesh` in `ReskinDeadsector`)
   - `TestRange` `TacticalBlock` fallback (`GetWarpedWallMesh`)

## Vertex & Triangle Cost Estimate

Baseline from `Logs/LR2_MapFingerprint/regen0/summary.txt` (colliders) and `Logs/b236_research/buildings_map.md` (`Seg` counts):
- **Per bevelled `Box()` (`segments = 2`)**: `152` verts / `92` tris vs primitive cube `24` verts / `12` tris = **`+128` verts, `+80` tris**.
- **Per `!brokenTop` `GetWarpedWallMesh` (`12x7x2` -> `16x11x6` with bevel rings)**: `814` verts / `1,352` tris vs old `334` verts / `488` tris = **`+480` verts, `+864` tris** (`+1,340` tris vs cube).
- **Per `brokenTop` `GetWarpedWallMesh` (`20x7x4` -> `24x11x8` with bevel rings)**: `1,266` verts / `2,176` tris vs old `626` verts / `992` tris = **`+640` verts, `+1,184` tris** (`+2,164` tris vs cube).

Estimated added geometry per map:
| Scene | Baseline Colliders | `Seg` Slabs | Est. Bevelled `Box()` (incl. collider-less stair steps) | Est. `GetWarpedWallMesh` (`!broken` / `broken`) | Est. Added Verts | Est. Added Tris |
|---|---:|---:|---:|---:|---:|---:|
| `LR2_Saltworks` | 535 | 50 | ~140 (~35 static + ~105 steps) | 50 / 3 | ~43.8 k | ~58.0 k |
| `LR2_Deadsector` | 215 | 82 | ~6 | 84 / 20 | ~53.9 k | ~96.7 k |
| `LR2_Foundry` | 142 | 32 | ~88 (~20 static + ~68 steps) | 32 / 4 | ~29.2 k | ~48.3 k |
| `LR2_TestRange` | 79 | 0 | ~36 (~18 static + ~18 steps) | 0 / 0 | ~4.6 k | ~2.9 k |
| `LR2_AimLab` | 31 | 0 | ~21 | 0 / 0 | ~2.7 k | ~1.7 k |
| **Total (5 scenes)** | **1,002** | **164** | **~291** | **166 / 27** | **~134.2 k** | **~207.6 k** |

## Commands for Claude to Run

1. **Dry-run and apply draft:**
   ```powershell
   python Tools/apply_draft.py Tools/drafts/B239_apply
   python Tools/apply_draft.py Tools/drafts/B239_apply --apply
   ```
2. **Compile check (must be 0 errors, 0 warnings):**
   ```powershell
   dotnet build LR2.Runtime.csproj -nologo -v q
   dotnet build LR2.Editor.csproj -nologo -v q
   ```
3. **Rebuild all maps (with `UNITY:` lock claimed), then capture previews:**
   ```powershell
   Unity -batchmode -projectPath . -executeMethod LR2.EditorTools.LR2BuildPipeline.BuildAllMapsBatch -lr2NoPreviews -quit -logFile Logs/b239_build_maps.log
   Unity -batchmode -projectPath . -executeMethod LR2.EditorTools.LR2BuildPipeline.MapPreviewsBatch -quit -logFile Logs/b239_previews.log
   ```
   Check `Logs/b239_build_maps.log` for the `[LR2] B239 bevel (<map>): ...` summary lines.
4. **Verify zero gameplay/nav diff (`0` differences expected vs `regen0`):**
   ```powershell
   Unity -batchmode -projectPath . -executeMethod LR2.EditorTools.LR2MapGameplayFingerprint.DumpBatch -lr2FingerprintLabel b239_step1 -quit
   python Tools/map_fingerprint_diff.py Logs/LR2_MapFingerprint/regen0 Logs/LR2_MapFingerprint/b239_step1
   ```
5. **Run prop & stuck audits + QA:**
   ```powershell
   Unity -batchmode -projectPath . -executeMethod LR2.EditorTools.LR2PropAudit.RunBatch -quit
   Unity -batchmode -projectPath . -executeMethod LR2.EditorTools.LR2StuckAudit.RunBatch -quit
   ```

## What to Look At in the Game

- **Sun-lit corners and roof/parapet edges (`Saltworks`, `TestRange`, `AimLab`):** every wall edge, ControlHouse parapet, Warehouse column, LoadingDock platform/ramp, stair step, and AimLab rib should catch a crisp ~2–3 cm specular bevel highlight instead of a 1-pixel razor crease.
- **Wall corner joints (`WallWithFloor` `Seg*`):** confirm adjacent X/Z wall corners meet cleanly without gaps (bow attenuated at ends) and without weird corner pinching on window sills/lintels.
- **Deadsector & Foundry wear:** confirm roughly ~15% of corners on Deadsector CornerRuins / Foundry Retaining Walls & IndustrialHalls show subtle `6–10 cm` world-metre chips/spall notches (and **zero** chips on Saltworks ControlHouse/Workshop/Warehouse or TestRange), with smooth shading and intact footprints (`dyBot < 0.12 m` flush on the ground).
- **UVs & triplanar materials:** check `Crate`/`Deck` UV-mapped surfaces (`GenMat(..., false)`) and triplanar walls (`PhotoMat`) for UV continuity across the bevel strips.

## Risks & Notes

- **Static batching:** all `Environment` objects carry `StaticEditorFlags.BatchingStatic` (`MarkStatic`). Quantising `size` (`1 cm` below `1 m`, `5 cm` from `1 m`) and clamping `chipSeed` to `4` variants keeps the number of unique `.asset` meshes bounded so static batching merges shared-material meshes without excessive mesh asset sprawl.
- **Lightmaps / GI / Occlusion:** `LR2MapBuilder` does not bake lightmaps (`ContributeGI` flag only; dynamic sky/sun + `ArenaReflectionProbe`). Bevel meshes preserve `+-0.5` unit bounds so `OccluderStatic`/`OccludeeStatic` culling bounds stay unchanged; `UV0` on `LR2BevelBox` is `0..1` per face (overlapping across faces like Unity's cube, not a lightmap UV1 atlas—relevant only if baked lightmapping is ever enabled later).
- **NavMesh:** `BakeNavMesh` uses `NavMeshCollectGeometry.PhysicsColliders`, and all `BoxCollider` components remain untouched (`size = (1,1,1)` in local space), so `NavMesh` triangulation and `NavMesh.asset` SHA1 hashes should remain identical.
- **`SurfaceDetector` names & `SurfaceIdentifier`:** every `GameObject.name` and `SurfaceIdentifier` is preserved, so `SurfaceDetector.Detect` resolves the exact same impact/footstep surface on every collider.
- **Future step 2 (`Reskin.Pb`):** `Pb.Box` in `LR2MapBuilder.Reskin.cs` still uses `_cubeMesh` for combined trim props (crates, desks, lockers, etc.); leaving `Pb` untouched here avoids bloating combined prop meshes before LOD/step 2.
