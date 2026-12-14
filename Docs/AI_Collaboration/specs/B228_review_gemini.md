# B228 Read-Only Review (Gemini)

- **Reviewer:** `gemini-4-neon-xhigh` (plan) / `gemini-4-hydrogen-medium` (review & write-up)
- **Date:** 2026-12-14
- **Scope (`git diff HEAD`):**
  - `Assets/LR2/Runtime/AI/BotController.cs`
  - `Assets/LR2/Runtime/AI/HumanBehaviorProfile.cs`
  - `Assets/LR2/Runtime/AI/TacticalBotBrain.cs`
  - `Assets/LR2/Runtime/Core/LR2RunFlags.cs`
  - `Assets/LR2/Runtime/UI/AIBotDebugHUD.cs`

---

## Summary

- **Default-path & `-lr2AimBench` check: PASS.** With all new `HumanBehaviorProfile` knobs at defaults (`spawnLookDelayMean = 0`, `sprintAfterShotMaxSec = 0`, `lostSightAdsHoldMedianSec = 0`, `lostSightSettleProb = 0`, `grenade*Scale = 1`), zero new `Random` / `Gauss()` draws execute and all branches evaluate identically to `HEAD`. `LR2RunFlags.KeepScriptedRunsAlive` is `#if !UNITY_EDITOR` guarded, runs at `BeforeSceneLoad`, matches `-lr2AimBench`, and leaves human play and `ProjectSettings.asset` untouched. `_lastShotFiredAt` is initialized and respawn-reset to `-999f` (`BotController.cs:285, 802`).
- **Actionable findings:** 3 High, 2 Medium, 1 Low. The two spawn-hold issues (`F1`, `F2`) and the Candidate J lost-sight fire truncation (`F3`) directly affect `v3i59`/`v3i60` and any spawn-orientation candidate built on top of them.

---

## Findings

### [F1 — HIGH] Spawn look hold fights `ScanLookStep` every frame, drains RNG, leaves `_yawVel`/`_pitchVel` dirty, and adds `+0.05..0.40 s` extra turn delay
- **Files & lines:** `Assets/LR2/Runtime/AI/BotController.cs:1668-1670`, `1906-1912`, `2168`, `2512-2530`.
- **What breaks:**
  1. Line `1670` sets `_scanActive = false; _scanMoving = false; _scanSplitPending = false;` whenever `spawnLookHold == true`, yet line `1906` still runs `if (scanMode) ScanLookStep(...)`. Every frame during the hold (~50 frames at 120 f/s), `ScanLookStep` re-enters `if (!_scanActive)` (`2512-2530`), burning 3-4 `Random` calls per frame (~150-200 wasted RNG draws per respawn) and writing AR(1) jitter velocities into `_yawVel`/`_pitchVel` (`1910-1911`) before line `2168` zeroes `yawStepDeg`/`pitchStepDeg`.
  2. On the frame `spawnLookHold` expires (`now >= _spawnLookHoldUntil`), `_scanActive` was freshly reset on the prior frame with `_scanNextPanAt = now + Random.Range(0.05f, 0.40f)` and `_scanRestUntil = now + Random.Range(0.03f, 0.15f)` (`2521-2522`). That adds an unintended `+0.05..0.40 s` (mean `+0.225 s`) delay after the hold ends, pushing the first orienting pan to `~0.65 s` instead of `0.43 s`.
- **How to see it:** Log `Time.time` at `OnRespawned` vs first `StartScanMove(..., isPan: true)` with `spawnLookDelayMean = 0.43f`, or inspect first-turn-after-respawn timestamps in `v3i59`/`v3i60`.
- **Fix:** Change line `1906` to `if (scanMode && !spawnLookHold)`, add `else if (spawnLookHold) { yawStepDeg = 0f; pitchStepDeg = 0f; _yawVel = 0f; _pitchVel = 0f; }` (removing the late zero at line `2168`), and when entering `ScanLookStep` right after `spawnLookHold` ends, set `_scanNextPanAt = now` (or `now + 0.02f`) so the orienting turn starts at the hold's end.

### [F2 — HIGH] Spawn look & move holds survive being shot from behind (`bb.underFire` / `bb.recentlyDamaged`) and can re-activate after a brief threat
- **Files & lines:** `Assets/LR2/Runtime/AI/BotController.cs:1098-1111`, `1653-1670`.
- **What breaks:**
  1. If a bot is shot from behind right after respawning (`bb.recentlyDamaged == true` or `bb.underFire == true`, `!bb.targetVisible`), `TacticalBotBrain` selects `TakeCover` / `Retreat` / `Investigate` (not `BotGoal.Engage`), so `engaging == false` and `!bb.targetVisible == true` -> `scanMode` stays `true`. Both `spawnLookHold` (`1668`) and `_spawnThreatFree` (`1669`, gating `1101`) remain `true`, freezing aim and movement (`input.move = 0; input.sprint = false`) while taking fire from behind.
  2. When a threat does break `scanMode` (e.g., an enemy peeks briefly at `t = 0.1 s`), `_spawnLookHoldUntil` and `_spawnMoveHoldUntil` are never cleared to `0f`. If the enemy ducks back behind cover before `_spawnMoveHoldUntil`, `scanMode` flips back to `true` and the spawn hold re-engages mid-life.
- **How to see it:** Spawn a bot facing away from an enemy with `spawnLookDelayMean = 0.43f, spawnMoveAfterLookMean = 0.27f` and shoot it in the back at `t = 0.1 s`: aim stays locked and `input.move == (0, 0)` until `0.70 s`.
- **Fix:** Compute `bool threatFree = scanMode && !bb.underFire && !bb.recentlyDamaged;` and whenever `!threatFree`, clear `_spawnLookHoldUntil = _spawnMoveHoldUntil = 0f;` permanently for that life.

### [F3 — HIGH] Candidate J `_lostFireUntil` is silently truncated by `fit.lostSightFireSec` (`0.24 s`) and `pressModel`'s `_pressReleaseAt`
- **Files & lines:** `Assets/LR2/Runtime/AI/BotController.cs:1260-1266`, `2862-2874`, `3002-3009`.
- **What breaks:** `BeginLostSightSettle` triggers when `Soldier.IsAiming && now - _lastShotFiredAt < 0.4f` and sets `_lostFireUntil = now + Clamp(hold * lostSightAdsFireFrac, 0.24f, 1.3f)` (`~0.63 s` median in `v3i59`/`v3i60`). However, lines `3002-3003` still require both `_burstShotsLeft > 0` and `(now - _lastShotFiredAt) < fit.lostSightFireSec` (`0.24 s` in `v3i59_profile.json`). As a result:
  1. If sight is lost `0.24-0.40 s` after the last shot (between taps or pauses), line `3003` fails immediately and `_lostFireUntil` never fires.
  2. With `pressModel = true`, once `_pressReleaseAt` expires (`~0.114 s` for a tap or at the end of a spray), line `2867` sets `_burstShotsLeft = 0` and sets `_burstPauseUntil`, cutting off the lost-sight burst before `_lostFireUntil` expires.
- **How to see it:** Compare `is_firing` share in `0.25-0.75 s` after ADS sight loss in `v3i59`/`v3i60` `Ticks_*.csv` across tap/burst vs mid-spray transitions.
- **Fix:** In `BeginLostSightSettle`, if `now < _lostFireUntil` and `_pressReleaseAt > 0f`, extend `_pressReleaseAt = Mathf.Max(_pressReleaseAt, _lostFireUntil)`; in lines `3002-3007`, allow `now < _lostFireUntil` to bypass `(now - _lastShotFiredAt) < fit.lostSightFireSec` and keep `_burstShotsLeft > 0` while ammo remains.

### [F4 — MEDIUM] Lost-sight settle persists after third-party target death, does not cancel an active flick, and drops ADS at `adsHoldLostSightSec` (`0.35 s`) mid-hold
- **Files & lines:** `Assets/LR2/Runtime/AI/BotController.cs:1030-1036`, `1254-1272`, `1545-1556`, `1913`, `3119`, `3375`; `Assets/LR2/Runtime/AI/TacticalBotBrain.cs:272`.
- **What breaks:**
  1. `BeginLostSightSettle` checks `target.IsAlive` only on the frame sight is lost and does not store `_lostTarget`. If another bot kills that target `0.2 s` later, `OnCombatantKilled` does not fire for this bot, so `_lostViewHoldUntil` (up to `2.2 s`) and `_lostNoFwdUntil` (up to `3.4 s`) continue holding the empty spot and blocking forward/sprint; if `Perception` swaps `bb.target` to another unseen enemy, `TacticalBotBrain.cs:272` keeps `Engage` active using the stale timer.
  2. If `_flickActive == true` when sight is lost, line `1913` (`else if (_flickActive)`) runs before the hold/spring path, so the view keeps turning away from `_lostViewHoldDir` until the flick finishes.
  3. In `UpdateCombatInputs` (`3119`, `3375`), `adsHoldLostSightSec = 0.35 s` drops `wantAds` once firing stops past `0.35 s`, even while `_lostViewHoldUntil` (`~0.90 s` median) is still holding the angle, leaving the bot holding the corner from the hip.
- **Fix:** Store `_lostTarget` and clear `_lostViewHoldUntil = _lostNoFwdUntil = _lostFireUntil = 0f` whenever `_lostTarget == null || !_lostTarget.IsAlive || (bb.target != null && bb.target != _lostTarget)`; clear `_flickActive = false` when entering `_lostViewHoldUntil`; include `now < _lostViewHoldUntil` in `holdAdsBriefLoss` and line `3377`.

### [F5 — LOW] Minor spawn & HUD notes
- **`BotController.cs:758-765`:** `OnRespawned` fires on death/respawn (`MatchManager.cs:743`), not initial match spawn (consistent with comment, worth noting if life 1 is included in spawn timing stats). Also, if a non-`scanLook` or non-`fittedPlaystyle` profile sets `spawnLookDelayMean > 0f`, lines `761-762` still consume 2 `Gauss()` draws even though `spawnLookHold` never activates.
- **`AIBotDebugHUD.cs:1085, 1115`:** Group centering math (`-(MouseWidgetGap + MouseWidgetWidth) * 0.5f` for the key strip center; `(_inputsPanelWidth - MouseWidgetGap - MouseWidgetWidth) * 0.5f + MouseWidgetGap` for the mouse widget left edge) is exact when `showMouseWidget == true`. Minor note: `_inputsPanelRt.anchoredPosition` only reads `showMouseWidget` once in `BuildInputsPanel()`; toggling `showMouseWidget` at runtime would leave the key strip offset `-100 px`.
