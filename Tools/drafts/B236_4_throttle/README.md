# B236 Step 4: Distant Off-Screen Bot Perception, Think & Pose Throttling

## What Changes
1. **`Assets/LR2/Runtime/AI/BotController.cs`**:
   - Adds `IsDistantOffscreenThrottled` (cached once per frame per bot, with a shared once-per-frame viewer camera lookup).
   - Strictly returns `false` (no throttling) during:
     - Automated / bench runs (`LR2RunFlags.IsAutomatedRun`, `-lr2Quality`, `-lr2LegacyLighting`, `-lr2LightShots`)
     - `MatchManager.IsAimLabActive`
     - `TuringTestRunner.IsSessionActive`
     - `ReplayStudio.IsActive` / `TelemetryMatchReplayer.IsPlaying`
     - `ExperimentSessionRunner.IsSessionActive`
     - `KillcamDirector.IsPlaying`
     - Local player, Spectator Eye-viewed bots, dead bots, freshly spawned bots (`< 1.0 s`), or bots with `targetVisible` / `underFire` / `recentlyDamaged`.
   - Returns `true` only when the bot is `> 30 m` from the active camera, outside its forward ~75° cone (`dot < 0.25`), and none of its visual renderers are visible.
   - Doubles `thinkInterval` (`0.25 s -> 0.50 s`) while throttled (still waking immediately on target acquisition or resupply abort).
2. **`Assets/LR2/Runtime/AI/BotPerception.cs`**:
   - Scales vision raycast interval from `0.10 s` (or `0.05 s`) to `0.25 s` while `IsDistantOffscreenThrottled` is true (keeping `UpdateVision(interval)` integration consistent, clamping `_nextVision` immediately upon un-throttling, and resetting `_nextVision = 0f` in `OnDamaged`).
3. **`Assets/LR2/Runtime/Characters/GenericBoneMirror.cs` & `RetargetProxy.cs`**:
   - Staggers bone-mirroring, palm/finger alignment, and two-bone arm/leg IK updates to 1 out of every 3 frames (`(Time.frameCount + _throttleSlot) % 3 == 0`) for distant off-screen bots, and switches `RetargetProxy.visual.cullingMode` to `CullUpdateTransforms` while throttled.

## Expected Gain (ms) & Rationale
- **Expected CPU gain**: `0.2 to 0.5+ ms` in 8-bot Skirmishes on larger maps (`Saltworks`, `Deadsector`) when several bots are `> 30 m` behind/outside the camera.
- **Why**: `GenericBoneMirror.LateUpdate` copies ~50–60 bone transforms, runs 4x two-bone IK solves, and aligns ~28 finger bones per bot per frame; skipping 2 of every 3 frames plus reducing `Physics.Linecast` vision checks and `Brain.Think()` cadence for unseen distant bots directly trims main-thread CPU work.
- **HLI bench**: `0` change (gated off by `LR2RunFlags.IsAutomatedRun`, `-lr2Quality`, `-lr2LegacyLighting`, and `ExperimentSessionRunner.IsSessionActive`).

## Exact Bench Command (Before and After)
Verify HLI bench is 100% untouched (must stay within noise and `82..155 Hz`):
```powershell
py -3 Tools/b236_perf_bench.py --run --out Logs/b236_s4_hli_before --scene LR2_Saltworks --seconds 45 --quality Performant --legacy-lighting --repeats 3
py -3 Tools/b236_perf_bench.py --run --out Logs/b236_s4_hli_after --scene LR2_Saltworks --seconds 45 --quality Performant --legacy-lighting --repeats 3
py -3 Tools/b236_perf_bench.py --compare Logs/b236_s4_hli_before Logs/b236_s4_hli_after
```
Verify live throttling in a non-automated 8-bot Skirmish (`Saltworks`, `Balanced`) + run `LR2QABotRunner` across all scenes with `0` errors.

## How to Turn It Off
- Make `EvaluateDistantOffscreenThrottle` return `false` in `BotController.cs`, or revert this draft.

## What Could Go Wrong
- If a distant off-screen bot (`> 30 m` behind the player) is shot by *another* bot while in a skipped `GenericBoneMirror` frame, its visual hitboxes are up to 2 frames behind its locomotion position; `OnDamaged` and `recentlyDamaged` immediately restore 1:1 updates, and the `driver` `CharacterController` / `EyePoint` always remain updated every frame.
- If a bot spawns or teleports into view, `SpawnTime < 1.0f` and `dot >= 0.25f` / `r.isVisible` restore full-rate animation on the very first frame it enters view.
