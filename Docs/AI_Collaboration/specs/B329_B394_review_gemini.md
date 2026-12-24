# Code review: Claude commits from 2026-12-23 to 2026-12-24 (`347be923..01dc24c7` and working tree `B394`)

Reviewer: Gemini (`gemini-4-neon-xhigh` plan and review, `gemini-helium-high` edits, three read-only audit subagents with direct disk cross-checks of high-priority findings).
Scope: destruction stages 2 to 4 (`B329`), server-authoritative grenades (`B392`), leftovers of the 12-20 review (`B393`), shader PSO lists (`B319`), wrecks and skyline (`B335`), recorded-piece bot (`B389`), `B394` recording queue and `-lr2ExpRun` (`01dc24c7`), and the uncommitted HLI `v3.4` pipeline and plan (`Tools/hli3/v34.py`, `accept_match.py`, `new_sitting.py`, `data.py`, `Docs/Research/HLI_v3/NEW_SITTING_PLAN_2026-12-24.md`).

Status 12-24: review plus the Unity 7 compile fix only. This pass changed three lines to clear the compile error and obsolete HDRP light call (`Assets/LR2/Runtime/FX/LR2FireShow.cs:145`, `Assets/LR2/Editor/LR2MapLods.cs:201`, `Assets/LR2/Runtime/World/LR2RangeShelters.cs:130`). Every other finding below is left for Claude to review and fix.

## Answer (Claude, `claude-opus-5-6`, 12-24)

Every finding was read again in the code by one of seven agents with separate files, and the changes were read by two more. Nearly all findings were right and are fixed.

- **Not taken, because the code does not do it:** `SendAll` for grenades (a client that is still loading drops these messages, and has no soldiers yet), `NetForget` and `s_waiting` (no case in which behaviour changes), the static resets in the destruction files (domain reload is on, and each old value is harmless), the scratch lists in `LR2RoofPanels`, and `pow()` of 0 in the scope shader.
- **Fixed in another way than proposed:** a stalled shader warm-up is given up, not completed, because completing a hung batch would freeze the boot screen. A shelter roof asks a wall's cells whether it stands, because a wall that was hit has no collider of its own.
- **Left:** each of the shipped medium and high shader lists still names `Hidden/InternalErrorShader` with no states in it, which does nothing. Match rules that an interrupted experiment had already overwritten cannot be restored. The owner can reset them on the rules page.
- **First life of the bot (Minor 1):** the fix changes the first seconds of the shipped bot. The HLI score of 89.3 was measured before it.
- **Bench switch (Medium 3):** new benches walk through broken walls, so they do not compare with earlier scores.

## Summary

| Severity | Count | Fixed now | Key themes |
|---|---:|---:|---|
| Blocker / High | 4 | 1 | Unity 7 `ScriptUpdater` compile error, parapets stop collapsing after `CellWall` conversion, `HideFloatingBackdrop` hides all grounded Saltworks backdrop buildings, PSO warm-up runs on the wrong quality asset at boot |
| Medium / Should-Fix | 12 | 0 | Native `GraphicsStateCollection` leaks and quit re-trace, `Hidden/InternalErrorShader` primitive flash and PSO leak, `-lr2WallPaths` missing from HLI bench flags, `ModeRules` and `PlainWorld` leak paths, `LR2ExpRun` verdict and mismatch bugs, client destruction telemetry dropped before `Recording`, late-join `BIG_FALL` side effects, `LR2RangeShelters.Count` leak, skyline slab and Foundry silo geometry bugs, missing `SubsystemRegistration` resets |
| Minor / Edge-Case / Perf | 14 | 0 | First-life `BotController.Fragments` uninitialized state, `LookPlayer.Best` divide-by-zero, `NetGame.Grenades` validation, uncoalesced `RoofGone` replay and rotated-roof AABB math, `LR2RoofBits` edge cases, `HostFair` missing flags, `ExperimentsTabView` title width and font bounds, `LR2ExpRun` and `v34.py` / `accept_match.py` edge cases, `pso_record.sh` log overwrite, scene pop-out before rebuild, minor shader/geometry/doc notes |

## Blocker / High

1. **Compile error from Unity 7 `ScriptUpdater` corruption (`Assets/LR2/Runtime/FX/LR2FireShow.cs:145`; related: `Assets/LR2/Editor/LR2MapLods.cs:201`, `Assets/LR2/Runtime/World/LR2RangeShelters.cs:130`) [FIXED 12-24].**
   Unity 7 HDRP (`Library/PackageCache/com.unity.render-pipelines.high-definition@a441fda0f1e7/Runtime/Deprecated.cs:730`) carries a faulty attribute `[Obsolete("This property has been deprecated. (UnityUpgradable) -> legacyLight.shapeRadius", false)]` where `legacyLight` is an internal property on `HDAdditionalLightData`, not a local variable in caller code. Opening the project triggered `ScriptUpdater` to rewrite `hd.shapeRadius = 0.18f;` to `legacyLight.shapeRadius = 0.18f;`, failing compilation with `CS0103`.
   A full scan of `Library/PackageCache` and `Assets/LR2` found no other `(UnityUpgradable) -> legacyLight` rule or caller. `LR2MapLods.cs:201` (`AreStaticEditorFlagsSet` to `AnyStaticEditorFlagsSet`) is safe because it checks a single flag (`StaticEditorFlags.BatchingStatic`). `LR2RangeShelters.cs:130` was the only remaining obsolete HDRP light call (`hd.lightUnit`, CS0618 warning only).
   Fixed 12-24: `l.shapeRadius = 0.18f;` in `LR2FireShow.cs:145`, kept `AnyStaticEditorFlagsSet` in `LR2MapLods.cs:201`, and changed `hd.lightUnit` to `light.lightUnit` in `LR2RangeShelters.cs:130`. Verified clean Roslyn compile for both `LR2.Runtime` and `LR2.Editor` (`0` errors).

2. **Parapets stop collapsing once converted to `CellWall` (`Assets/LR2/Runtime/World/LR2RoofPanels.cs:287-297, 398-405, 717, 763-782`, `Assets/LR2/Runtime/World/WallBreach.cs:488`).**
   `Parapets(Roof r)` caches raw `BoxCollider` references in `r.parapets`. When any parapet becomes a `CellWall`, `CellWall.Make` sets `box.enabled = false`. In Unity/PhysX, a disabled collider reports empty `bounds` at `(0, 0, 0)` with size `(0, 0, 0)`. `QueueFeet()` filters parapets with `Over(p.bounds) > 0f`, and `Over()` skips every roof where `b.max.y < r.under - 1.6f`, returning `0f`.
   Impact: (a) any parapet damaged before its roof panel collapses never drops and stays floating; (b) multi-wave collapses convert a parapet on wave 1 and leave remaining segments floating on wave 2; (c) lines 398 to 399 (`if (r.released != 0) r.parapetsDue = true;`) become dead code for touched parapets.
   Fix: store `(BoxCollider box, Bounds bounds)` in `r.parapets`, capture `box.bounds` in `Parapets(r)` while enabled, and pass the cached `bounds` to `Over(...)` in `QueueFeet()`.

3. **`HideFloatingBackdrop()` hides all 6 grounded background buildings on `LR2_Saltworks` (`Assets/LR2/Runtime/World/Detail/LR2Detail.Wrecks.cs:26`, `Assets/LR2/Editor/LR2MapBuilder.cs:1770-1786`).**
   Line 26 tests `drawn.Min(r => r.bounds.min.y) < 1.5f` against world `y = 0`. On `LR2_Saltworks`, `BuildBackground()` places `SM_MainBuilding1..7` on the outer hillsides (`y = 6.52` to `11.57 m` in `Assets/LR2/Scenes/LR2_Saltworks.unity`). Every building fails the `1.5f` check and is hidden. Confirmed in `Logs/exprun/q1/player.log` (lines 216, 616, 945):
   `[LR2] Detail: not drawn (hangs in the air, or a label): SM_Silo SM_MainBuilding1 SM_MainBuilding3 SM_MainBuilding5 SM_MainBuilding7 SM_MainBuilding2 SM_MainBuilding4 SM_MainBuilding6`.
   Fix: compare `bounds.min.y` against local terrain or transform height instead of world `y = 1.5f`.

4. **PSO warm-up runs under the wrong quality and HDRP asset at boot (`Assets/LR2/Runtime/UI/LR2Boot.cs:48`, `Assets/LR2/Runtime/Core/LR2PsoCache.cs:96, 156-159`, `Assets/LR2/Runtime/UI/MainMenuController.cs:166`).**
   `LR2Boot.Start()` calls `LR2PsoCache.Begin()` and `Step()` before `LR2Settings.Apply()` runs (currently in `MainMenuController.Start()`). Unity persists the last `QualitySettings.SetQualityLevel()` in `UnityGraphicsQuality`, so `LR2_Boot` can start on `Balanced` while `LR2Settings.GraphicsPreset` is `HighFidelity` with ray tracing. Confirmed in `Logs/exprun/q1/player.log` (lines 47 to 62): boot logs `quality Balanced, DXR off`, `Fits()` loads 847 `_high` and `_highrt` states, `Step()` stamps `s_warm.qualityLevelName = "Balanced"` (silencing the mismatch warning), and `MainMenuController.Start()` then switches to `High Fidelity` with DXR. In addition, `Fresh()` never sets `qualityLevelName`, leaving `"m_QualityLevelName": ""` in all three shipped `.graphicsstate` files.
   Fix: call `LR2Settings.Apply()` in `LR2Boot.Start()` before `LR2PsoCache.Begin()`, and set `qualityLevelName` inside `Fresh()`.

## Medium / Should-Fix

1. **Native `GraphicsStateCollection` leaks, uncompleted stall job, cross-preset `UserPath`, and re-trace on quit (`Assets/LR2/Runtime/Core/LR2PsoCache.cs:40-48, 121-146, 162-166, 210-215`, `Assets/LR2/Runtime/UI/LR2Boot.cs:76-78`).**
   In `Begin()`, each per-file `GraphicsStateCollection c` is never destroyed (`Drop(ref c)`) after `all.Append(c)` or on `!c.LoadFromFile(path)`. `all` leaks if `s_total == 0` or on exception, and `s_trace` is nulled without `Object.Destroy` when `BeginTrace()` returns `false`. `Finish()` never calls `Drop(ref s_warm)`. In `LR2Boot.cs:76-78`, stalling past `StallAfter` (30 s) skips `Finish()` without completing `s_job`, letting warm-up continue while `LR2_MainMenu` swaps HDRP assets. `UserPath` (`LR2_PSO_Direct3D12.graphicsstate`) has no preset/RT suffix, so High+RT states pollute `Balanced` and `Performant` runs. `Save()` is registered on `Application.quitting`, yet its `finally` block allocates a new `GraphicsStateCollection` and restarts `BeginTrace()` during shutdown.
   Fix: `Drop()` every temporary collection and `s_warm`, complete `s_job` on stall, bucket `UserPath` by preset suffix, and skip restarting `BeginTrace()` when quitting.

2. **`Hidden/InternalErrorShader` primitive flash and PSO leak (`Assets/LR2/Runtime/FX/GunBloodFX.cs:1303-1308`, `Assets/StreamingAssets/LR2_PSO_Direct3D12_{medium,high}.graphicsstate`).**
   `GunBloodFX.BuildTexturesAndMaterials()` creates `PrimitiveType.Quad` and `PrimitiveType.Sphere` to copy `sharedMesh` and calls deferred `Destroy()` without `SetActive(false)` (other call sites such as `LR2WallDust.cs:559` and `WallBreach.cs:913` disable first). Both objects stay active at world origin for 1 frame with colliders and HDRP's stripped default material (`Hidden/InternalErrorShader`), triggering `Logs/exprun/q1/player.log` lines 401, 593, 649, and 974 and writing a `Hidden/InternalErrorShader` variant entry into the shipped `medium` and `high` `.graphicsstate` files.
   Fix: call `SetActive(false)` before `Destroy()` (or `DestroyImmediate`), then re-record or clean the shipped lists.

3. **HLI bench vs `plainWorld` parity gap and stale bench guard (`Tools/run_hli3_iteration.ps1:55-62, 150-154`, `Assets/LR2/Runtime/World/WallBreach.Paths.cs:24`).**
   `CellWall.PathsOn` is enabled in live play (including `plainWorld` recordings) and creates `NavMeshLink` passages through breached walls. In automated runs it requires `-lr2WallPaths`. `run_hli3_iteration.ps1` enables `-lr2Breach -lr2Collapse -lr2Bricks -lr2DebrisDamage` but omits `-lr2WallPaths`, so bench bots cannot walk through breached walls like live matches do. Line 151 only checks `BotPerception.LiveSenses == true` (12-22), so an un-refreshed bench copy passes while silently ignoring all six new 12-24 flags (`-lr2BodyAnim`, `-lr2GunAtWall`, `-lr2Bricks`, `-lr2DebrisDamage`, `-lr2BentMetal`, `-lr2LivingFall`).
   Fix: add `-lr2WallPaths` to `$gunplayFlags` and check the 12-24 switches (or build commit stamp) before running benches.

4. **Persistent `PlayerPrefs` `ModeRules` leak on quit, crash, or `LR2ExpRun` timeout (`Assets/LR2/Runtime/Game/ExperimentSession.cs:160, 682, 693`, `Assets/LR2/Runtime/UI/GameMenuController.cs:164`, `Assets/LR2/Runtime/World/LR2ExpRun.cs:74`).**
   `ApplyMatchSpecToRuntime()` persists `scoreLimit = 100`, `timeLimitSeconds = 360`, `respawnDelay = 2`, and `countdownSeconds = 3` into `PlayerPrefs` via `LR2Session.SaveModeRules()`, while keeping the player's originals only in RAM (`s_ownRules`). Unlike `PlayerPicks` (`TuringTestSession.cs:1548-1598`), `s_ownRules` is never persisted. Pause-menu Quit (`GameMenuController.cs:164`), Alt+F4, crashes, or an `LR2ExpRun` start timeout leave the experiment rules permanently written over the player's Skirmish FFA rules.
   Fix: use in-memory temporary rules (as `LR2Session.PrepareMatchWithTemporaryRules` at `MatchSettings.cs:317` does) or persist `s_ownRules` to `PlayerPrefs`.

5. **`PlainWorld` and `IsSessionActive` leak on failed session launch (`Assets/LR2/Runtime/Game/ExperimentSession.cs:485-487`, `Assets/LR2/Runtime/UI/MainMenuController.cs:213, 1344-1354, 1378`).**
   `StartSession()` sets `IsSessionActive = true` before calling `PrepareCurrentAndLaunch(launchScene)`. If `MainMenuController.Play` returns early (`_isLoading` true, scene missing from build settings, or `LoadSceneAsync` returning `null`) or throws, `IsSessionActive` and `PlainWorld` stay `true` in the main menu. Because `BuildSkirmishLobby` skips clearing `SkirmishSetup` when `IsSessionActive` is true, and neither Multiplayer (`NetSession`) nor `ReplayStudio` clears it, `PlainWorld` persists across Settings, Multiplayer, and Replay Studio until a Skirmish or Turing match starts.
   Fix: roll back with `ClearSessionState()` if launch fails, and clear stale session state defensively on menu, net, and replay entry.

6. **`LR2ExpRun` verdict, timeout, bot-label, and loadout checks (`Assets/LR2/Runtime/World/LR2ExpRun.cs:71-74, 91-96, 115-127`).**
   Four defects in `LR2ExpRun.cs`: (a) `_errors` counts `LogType.Error` and `LogType.Exception`, yet lines 91 to 92 (`PASS`/`FAIL` and `Application.Quit`) ignore `_errors > 0`, and `Application.Quit` ignores `_matches == cfg.matches.Count`; (b) line 71 waits for `CurrentQueueIndex == i`, but line 72 only checks `mm == null || mm.State != MatchState.Playing`, so a stalled transition validates the previous match as match `i`; (c) `asked` uses `b.ResolvedArchetype` and `b.humanSubtype` (default `TokeyFit`), causing false `FAIL` on Templates 0 to 3 where `ApplyMatchSpecToRuntime()` fixes `HumanLike` subtype to `Research`, and on Adaptive bots (`"{TierIndex} adaptive"` vs `"5"`); (d) `Check()` compares `LR2Session.Selected*` picks rather than `soldier.ActiveFirearm` (weapon, scope, `IsSuppressed`).

7. **Live client destruction telemetry dropped before `Recording` starts (`Assets/LR2/Runtime/World/NetWorld.cs:474-476, 635-637, 724-764, 804, 883`, `DestructibleProp.cs:209`, `LR2DumpsterPart.cs:87`, `LR2Lamp.cs:383`, `WallBreach.cs:603, 642`, `WallBreach.Collapse.cs:317`, `ExperimentTelemetryRecorder.cs:1571`).**
   When a client receives `WorldState` before `MatchState.Playing` starts recording, `ShowState` sets `s_rowsWait = true`. `ShowGone`, live `RoofGone`, `BIG_STANDS`/`BIG_FALL`, and `WALL_CELLS` buffer during `s_rowsWait`. Live `PropGone`, `PartGone`, `LampGone`, and `Cells`/`Fall` (`LogHole`/`LogCollapse`) call `GameEvents.RaiseWorldLog(...)` directly, which `ExperimentTelemetryRecorder.OnWorldLogged` drops while `!Recording`.
   Fix: route those four emissions through `NetWorld.Row(...)`.

8. **Late-joiner `NetBegin` drops lightning metadata and runs live side effects (`Assets/LR2/Runtime/World/LR2BigFall.cs:331-348, 505-509, 534-538`, `LR2OldStack.Fall.cs:92-110, 293, 323, 369-373`, `LR2BigThing.cs:85-97, 155-177`).**
   Passing `lightning: lightning && !late` drops `;by=lightning` (and `;came=...`) from the late joiner's `BIG_FALL` telemetry row, diverging from the server. Passing `replay: false` while `late == true` (`_quiet == true`) still executes `if (!_replay)` blocks during silent catch-up: `GameEvents.RaiseNoise(..., 60f, ...)`, `BreakUnder` (`ApplyDamage(1e5f)` with jolts and impact FX), and `HitWall` (`CellWall.Strike(..., power: 0f)` unnecessarily converting intact walls).
   Fix: pass `lightning` to `LogFall` separately from visual bolt playback, and gate live side effects on `!_replay && !_quiet`.

9. **Static count leak and per-load material allocation in `LR2RangeShelters` (`Assets/LR2/Runtime/World/LR2RangeShelters.cs:20, 49, 57, 137-141`).**
   `Count` resets only in `SubsystemRegistration`, never in `BuildAll()` / `OnLoaded()`. In `Logs/exprun/q1/player.log`, `LR2_TestRange` logs `3 roofs`, then `6`, `9`, and `12`. Line 137 allocates `new Material(s_post)` per bulb on each load without caching or destroying it.
   Fix: reset `Count = 0` at the start of `BuildAll()` and cache the shared bulb material.

10. **Broken skyline floor slab hangs off absent post (`Assets/LR2/Runtime/World/Detail/DetailWrecks.Sky.cs:84`).**
    Left column segments draw for `k < Column(i)` and stop `0.16` to `1.76 m` below `Column(i) * FloorH`. When `k == high == Column(i) < Column(i + 1)`, line 84 (`if (Column(i) >= k)`) attaches the broken slab to the absent left post `x0` instead of the standing right post `x1`.
    Fix: change `>=` to `>`.

11. **Foundry silo walkway is backface-culled (`Assets/LR2/Runtime/World/Detail/DetailWrecks.Sky.cs:325`, `Assets/LR2/Runtime/World/Detail/DetailWrecks.Places.cs:99`).**
    `Silos()` passes hardcoded `Vector3.forward` to `Lattice(...)` instead of facing the arena center like `Crane()` and `Gantry()`. At `FoundrySky` (`yaw = 62 deg`), local `+z` points away from the map (`dot = -41.2`), backface-culling the single-sided walkway from the arena.
    Fix: compute the facing direction toward the map origin and pass it to `Lattice(...)`.

12. **Missing `SubsystemRegistration` static resets across destruction, net, and fragment code.**
    With Editor Domain Reload disabled, stale state persists across Play sessions in:
    - `Assets/LR2/Runtime/World/WallBreach.Lintels.cs:29-33, 40` (`s_lintels`, `s_goneAnywhere`, `s_goneSeen`, `s_nextLintels`; `s_lintels` also retains destroyed `BoxCollider` refs on scenes where `!WallBreach.Enabled`).
    - `Assets/LR2/Runtime/World/WallBreach.Collapse.cs:50, 103`, `WallBreach.Ahead.cs:146`, `WallBreach.Net.cs:213-214` (`s_workFrame`, `s_skinFrame`, `s_netFrame`, `s_netMs`).
    - `Assets/LR2/Runtime/World/LR2RoofPanels.cs:80` (`s_nextCrumble`).
    - `Assets/LR2/Runtime/World/LR2Levolution.cs:36` (`s_strike`).
    - `Assets/LR2/Runtime/World/NetWorld.cs:89` (`s_logChecks`).
    - `Assets/LR2/Runtime/AI/LookFragments.cs:36-38, 217-218, 411-412` (`_walk`, `_fight`, `_sharedPath`, `_ahead`, `_maps`, `_from`, `Frame`, `_searchedIn`; reset via a helper in `BotController.Fragments.cs` to keep `LookFragments.cs` Unity-free).

## Minor / Edge-Case / Perf

1. **`BotController.Fragments.cs:18, 40-58, 358-360`:** `ResetFragments()` runs only on `OnRespawned`, not initial spawn. On the first life, `_fragWayBest` and `_fragWayBestAt` default to `0f`, so when `Time.time > 3f` and initial path length is `1.0` to `4.0 m`, `FragmentKeys` disables recorded keys for `1 s` on frame 1; `_fragSpawnAt` also stays `0f`.
2. **`LookFragments.cs:747`:** `LookPlayer.Best()` divides by `pool.Length` without guarding an empty class pool.
3. **`NetGame.Grenades.cs:26-35, 63, 76, 79-85`:** `ReadFlight` mutates `_flightSeen` and `_flightNo` before checking `if (!r.Ok) return;`; `NumberGrenade` omits `live[i].NetNumber == 0`; `ServerFlight` and `ServerGrenadeBlast` call `SendAll` instead of filtering `p.loaded`.
4. **`LR2RoofPanels.cs:436` and `NetWorld.cs:875-876`:** `Physics.BakeMesh(mesh.GetEntityId(), false)` runs synchronously per rebuild; late-join `ShowGone()` calls `LR2RoofPanels.Set()` once per `RoofGone` entry instead of coalescing masks per roof first.
5. **`LR2RoofPanels.cs:692, 755`:** `Changed()` and `AnyOn()` use local-axis `r.dx`/`r.dz` in world-space AABBs without rotating by `r.turn` (dormant on the current 4 maps since all large roofs have yaw 0).
6. **`LR2RoofBits.cs:189, 211`:** `group.size / was` lacks a `was > 0f` guard; line 189 skips the dummy bounding triangle if triangle 0 is degenerate (`rest.P.Length < 3`).
7. **`NetSession.Study.cs:178`:** `HostFair` forwards stage 2 breach flags but omits `-lr2NoLintels`, `-lr2NoRoofs`, and `-lr2NoRoofFall`.
8. **`ExperimentsTabView.cs:199-206, 536, 738`:** `_queueTitle` anchor `0.10..0.43` leaves tight room for `"MATCH QUEUE  13"` at `23 pt` bold; `Btn(..., 14, ...)` sets `fontSizeMin = 16 > fontSizeMax = 14` on `worldTog` and `rateTog`.
9. **`LR2ExpRun.cs:40, 59, 109`:** `Application.runInBackground = true` lacks `#if !UNITY_EDITOR`; raw `JsonUtility.FromJson` skips `MarkMissingMuzzle` and `SanitizeDraftArchetypes`; `LR2Session.MapScenes[want.mapIndex]` is unclamped.
10. **`Tools/hli3/v34.py:166-175` and `Tools/hli3/accept_match.py:155-160, 339, 388`:** `v34.py session` crashes if `ms` or MK18 windows are empty; `accept_match.py` computes `is_suppressed` share unweighted without `pd.to_numeric(..., errors="coerce")`, passes silently if `timeLimitSeconds` is missing/`None` in standalone mode, and parses space-separated `--plan 1224` as `--plan` (`1222`).
11. **`Tools/pso_record.sh:24-27`:** `Performant` and `DLSS+HDR` runs reuse `$OUT/${set}_$map`, overwriting `player.log` from earlier runs (states still append).
12. **Scene pop-out before rebuild (`186a43d4`):** `SM_Silo` and `SM_MainBuilding6` stay visible for about `0.7` to `1.3 s` (and under `-lr2NoDetail`) until the `.unity` map scenes are rebuilt.
13. **Minor geometry, shader, and housekeeping items:** `DetailWrecks.Sky.cs:63, 71` (tower visibility evaluated only from `(0, 0, 0)`); `DetailWrecks.Car.cs:184` (rear cant-rail strut reads `a1[4].x` instead of `b1[4].x`) and `295-296` (both `if`/`else` emit the same strut); `LR2BentMetal.cs:393` and `LR2DetailBars.cs:166` (bars hit in the first second stay square); `LR2_PipScope.shader:110-118` (SDR inverse missing `max(c, 0.0)`, HDR `pow()` on `0.0` instead of `PositivePow()`); `LR2ShelterRoofs.cs:142` (`Carried()` checks `part == null` instead of `Stands(part)`); `WallBreach.Net.cs:90-91` (`NetForget()` leaves `_netListed` and `s_changed` entry for one empty flush); `NetWorld.cs:609` (`s_waiting` mixes thing IDs and message sequence numbers); `LR2PairShots.Detail.cs:56, 66` (unchecked 5-float CLI parse).
14. **Docs:** `Docs/TOOLING.md:431` prints `-lr2ExpCount 12` beside defaults while `LR2ExpRun.cs:62` defaults to `999`. `Docs/Research/HLI_v3/NEW_SITTING_PLAN_2026-12-24.md:79` points to gitignored `_Local/hli_sitting_plan/amount/notes.md`.

## Suggestions

1. **Boot PSO clean-up:** call `LR2Settings.Apply()` in `LR2Boot.Start()` before `LR2PsoCache.Begin()`, set `qualityLevelName` in `Fresh()`, bucket `UserPath` per preset/RT suffix, `Drop()` every temporary collection plus `s_warm`, complete `s_job` on stall, skip restarting `BeginTrace()` on `Application.quitting`, and gate `-lr2PsoOut` on `LR2Edition.Research`.
2. **Destruction and netcode clean-up:** coalesce late-join `RoofGone` masks per roof before calling `Set(..., quiet: true)`, route all client destruction telemetry through `NetWorld.Row`, use a `HashSet<int>` or `List<Roof>` in `LR2RoofPanels.DropSagging` (`LR2RoofPanels.cs:486-496`) instead of a 64-bit `ulong` mask, and clear `LR2RoofPanels.Mesh` static scratch lists (`LR2RoofPanels.Mesh.cs:65-68`) on unload.
3. **Experiment state isolation:** apply experiment `ModeRules` in memory via `PrepareMatchWithTemporaryRules` (or persist `s_ownRules`) and add defensive `ClearSessionState()` on failed launch, menu return, net start, and replay entry.
4. **Recording-sitting UX and `v3.4` ergonomics:** keep `"WARM-UP (NOT COUNTED)"` readable in Template 4's blind end bar (`GameMenuController.cs:814`), show `PLAIN WORLD` in `_footerSummary` (`ExperimentsTabView.cs:548`), reset `plainWorld`/`blindCondition` on Clear Queue, skip the discarded `V.control(W)` inside `v34.py:204`, print `diff` and `SE_diff` in `v34.py arms`, note that per-segment weights give 360 s matches `3x` the segments per match of 180 s matches, and copy `look_places.bin` in `LR2BuildPipeline.cs:306` if a future shipped profile sets `fragOpen > 0`.

## Verified Clean

- **`ed96b014` and `db79fe35` (review leftovers):** in-place `*_Inside.asset` rebuild preserves GUIDs (`LR2MapBuilder.Practicals.cs:69-108`); `_playerRecoilData` is safely destroyed (`LR2Firearm.cs:2993`); `-lr2NrToggleAt` is gated on `LR2Edition.Research` (`LR2NeuralRendering.cs:58`); bare `-lr2BuildOut` filenames, `as_uri()` link escaping, `previous_manifest` auth-free retries, and non-retryable HTTP `400/401/404` checks in `publish_release.py` are clean.
- **`929f541a` and `6fb03eb7`:** `LR2CoverWear.cs:221-252` silences empty-material decal warnings; `LR2BentMetalMesh.cs:40-64` saves and restores `hu`/`hv`/`round` in `try/finally`.
- **`NetWorld`, `NetCells`, `NetGame.Grenades`, `LR2RoofPanels`, `LR2BentMetal`:** deterministic ID hashing, `WentWithProp` propagation, 5 s hash verification, compact varint RLE encoding with unit tests, server-authoritative grenade sync with `D407` double-blast prevention, outward normals and `OnDestroy` mesh cleanup on roofs/slabs, and `NetGame.Instance == null` gating on bent metal all checked out cleanly.
- **`01dc24c7` (`B394` wiring) and `v3.4` math:** `LR2ExpRun.Asked` and `ExperimentsTabView` are Research-gated; `PlainWorld` sits outside `LR2DustSim`'s cached `s_enabled ??=` field; `LR2PsoCache.Fits` prewarms both `_high` and `_highrt` when RT is on; UTC string comparisons in `new_sitting.py` match `Meta.startedUtc`; held-out matches are isolated in `readiness`, `take`, and `make`; `v34.py --standin` matches `v33.py` identically on `v12g1_1` (`91.69`, AUC `0.668`) and `v12g1_2` (`86.94`, AUC `0.764`); `NEW_SITTING_PLAN_2026-12-24.md` matches Template 4's exact map sequence and held-out indices (matches 5 to 8) and keeps Clay voice.
