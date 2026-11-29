# B181 review (Claude workflow reviewer)

Reviewer: Claude (`claude-opus-5-5`), read-only workflow review, 2026-11-29.
Scope: AIBotDebugHUD.cs, LR2BotHudAudit.cs, B181 parts of BotController / BotPerception / TacticalBotBrain / LLMCommander /
SpectatorCamera / LR2Settings / SettingsPanel / LR2UIBuilder (uncommitted working tree).

## Findings (appended as verified)

### F1 (bug) Per-frame NavMeshPath allocations: `Agent.path` getter allocates
`AIBotDebugHUD.cs:324-326` and `:463-465`: `bot.Agent.hasPath && bot.Agent.path != null` then `bot.Agent.path.GetCornersNonAlloc(...)`.
`NavMeshAgent.path` builds a new `NavMeshPath` (managed object + native buffer + finalizer) on every get, so this is 2 allocations per
bot per frame (about 24/frame with 12 bots in ALL mode). `GetCornersNonAlloc` saves nothing here. Violates "no per-frame GC" and eats
into the 0.3 ms budget. Fix: read `Agent.path` once per bot into a local, drop the `!= null` (it is never null), and throttle it:
cache corners per bot at about 5 Hz (or when `pathEndPosition` changes) and set corner 0 to `Agent.nextPosition` each frame.

### F2 (bug) Not free when off: per-frame string concat + PlayerPrefs read in every gameplay scene
`AIBotDebugHUD.cs:189` reads `LR2Settings.BotDebugHudMode` every LateUpdate, which is `PlayerPrefs.GetInt(Prefix + k, d)`
(`LR2Settings.cs:108`), so a new string plus a native PlayerPrefs lookup every frame. The HUD is spawned into every non-menu scene
(`TryCreate`), so normal player matches pay it too. `:180` also calls `FindAnyObjectByType<GameMenuController>()` every frame while no menu
exists. When on, `ApplyDockPosition` reads `LR2Settings.MinimapBottom` (same concat) every frame. Fix: keep a static cached mode
updated from the setter or `LR2Settings.Changed`; check `allowed` first and return before touching settings; look up the menu once
(or on a throttle).

### F3 (bug) Per-frame GC from enum ToString / boxing / Substring (badges every frame, panel at 15 Hz)
`DrawBotBadge` (`AIBotDebugHUD.cs:504-506`) runs every frame for every other bot in ALL mode and calls `bot.CurrentGoalName`
(`BotController.cs:46`: `_intent.goal.ToString()`, allocates under Mono/IL2CPP) and `dName.Substring(0, 17)` for long names, then
`txt.SetText` rebuilds every badge mesh every frame. The panel (`RefreshPanelText`) appends enums through `StringBuilder.Append(object)`
(boxing + ToString): `bb.directive.order` (:550), `llm.Mode` (:560), `bot.ActiveMicroAction` (:567), `intent.peekStyle/burstStyle`
(:576), `h.goal` x8 (:655), plus `CurrentView.ToString().ToUpperInvariant()` (:530), `c.Team.ToString().ToUpperInvariant()` (:540),
`diffFull.Substring(0,3).ToUpperInvariant()` (:536). Spec: "no per-frame GC (cached strings or a StringBuilder)". Fix: static
`string[]` name tables indexed by `(int)enum` (built once, upper-cased), cache the badge name per bot, and refresh badge text at the
panel rate (15 Hz) while only moving the RectTransform every frame.

### F4 (bug) Damage-direction arrow points away from the shooter
`AIBotDebugHUD.cs:411-416`: `DrawSegment(chest, chest + d * 1.4f, ...)` with `d = bb.lastDamageDirection`. That value is
`DamageInfo.direction`, documented as the "travel direction of the bullet" (`Damage.cs:39`, set to `aimDir` in `LR2Firearm.cs:1177`), so
the red arrow points from the bot toward where the bullet went, i.e. away from the attacker. Fix: draw `chest - d * 1.4f` (toward the
source), or draw the segment from `chest - d * 1.4f` to `chest` like a damage indicator. Same sign issue for the panel `hit(x,z)` text.

### F5 (bug, test) LR2BotHudAudit LOS and off-cost checks are tautological
`LR2BotHudAudit.cs:241-249` compares `hud.LastFollowedTargetLosColor` with `hud.LastFollowedTargetVisible`, but the HUD derives both
from the same `tr.visible` (`AIBotDebugHUD.cs:355-367`), so the check passes by construction and never compares against
`Blackboard.targetVisible`, which is what the spec's acceptance line asks. Also `LastFollowedHasTargetThreat` is set for the first threat
even when it is not `bb.target` (`:363`), so the sample can be a non-target. `HUD.OffZeroCost` (:192) reads `LastFrameCostMs`, which the
HUD sets to 0 when off (`:193`), so it cannot detect the F2 cost; and `LastFrameCostMs` excludes LineRenderer/TMP/canvas rebuild work,
which runs later in the frame. Fix: in the audit sample `hud.LastFollowedBot.Blackboard.targetVisible` and the target's colour directly
(expose a `LastFollowedTargetIsBbTarget` flag and only count those samples); for off-cost use `Profiler`/`GC.GetAllocatedBytesForCurrentThread`
deltas around a few frames, or at least check that no line or badge GameObject is active.

### F6 (risk) `-lr2BotDebugHud` writes the saved setting and re-applies it on every scene
`AIBotDebugHUD.cs:173-178`: `_cliInitApplied` is an instance field and a new HUD is created per scene, so the CLI mode overwrites the
player's F3/settings choice at every match load, and `LR2Settings.BotDebugHudMode = cliMode` persists through `PlayerPrefs.SetInt`.
One dev/QA run with the flag leaves the HUD on by default for later normal AI vs AI sessions (spec: "Off by default"). Fix: hold the
CLI value in a static session override (applied once per process, not saved), and have the getter prefer it over the saved value.

### F7 (risk) Overlay material is additive and depth-tested
`MakeOverlayMat` (`AIBotDebugHUD.cs:806-807`) sets `_SrcBlend = SrcAlpha, _DstBlend = One` (additive), while the spec plan says
alpha-blended. Additive lines at `_Intensity = 3` wash toward white on bright sky/concrete, which weakens the green/amber/red LOS
coding. `LR2/ParticleUnlit` also has `ZTest LEqual` with no `_ZTest` property, so the amber line and last-known diamond for an enemy
behind a wall are hidden by that wall, which is the main case they exist for. Fix: `_DstBlend = OneMinusSrcAlpha`, intensity about 1;
for occlusion add a `_ZTest` property (default LEqual) to the shader and set it to Always for the HUD material. The build-safety part is
fine: the shader comes from the Resources `LR2FxLibrary` material and has no keywords.

### F8 (nit) Aim cross is clamped to 45 m
`AIBotDebugHUD.cs:376-389`: `rayLen = Mathf.Clamp(bb.targetDistance, 2f, 45f)` and the cross is drawn at `AimOrigin + aimDir * rayLen`.
Past 45 m the cross sits short of the target, so the yellow "error" segment shows mostly distance, not aim error. `targetDistance` is
also measured from the bot's feet to the target's feet. Fix: `rayLen = Vector3.Distance(soldier.AimOrigin, truePt)` when the target is
visible.

### F9 (nit) Stale reason for the Resupply goal
`BotController.cs:537-539`: `TryApplyDisengagedResupplyGoal` can switch the goal to `Resupply` after `Think`, but `CurrentReason` and the
recorded timeline reason still come from the brain ("Patrol", "Follow squad leader"). Fix: when the goal is `Resupply`, return a
"Resupply (low ammo / armour broken)" reason.

### F10 (nit) Timeline timestamps and threat list
Timeline uses raw `Time.time` (`AIBotDebugHUD.cs:646-654`), which counts from app start (menu time included), not match time. Show
"N.N s ago" or subtract the match start time. `_threatScratch` is only refilled when the followed bot is alive (`:313-350`), so while it
is dead the THREATS list shows the old snapshot; `THREATS (N)` also counts dead combatants that the loop then skips.

### F11 (risk) Badges dirty the whole panel canvas every frame
Badges are children of the same Canvas as the thinking panel (`AcquireBadge`, `:847`); moving their anchors and calling `SetText` every
frame forces a full canvas rebuild every frame, which `LastFrameCostMs` does not measure. Fix: put the badges under their own nested
Canvas, so the panel only rebuilds at 15 Hz.

## Verified OK
- Read-only: all new getters on BotController / TacticalBotBrain / BotPerception / LLMCommander / SpectatorCamera are pure.
  `TryPeekMicroStep` copies `TryGetActiveMicroStep` without advancing `_microIdx`. `RecordGoalTransition` and the `_debug*` writes consume
  no random numbers and change no timers. `CopyThreatsNonAlloc` uses the struct dictionary enumerator.
- LOS colour: the followed bot's target record is `Perception.BestThreat`, and `bb.targetVisible = best.visible` is set in the same
  `GetInput`, so `tr.visible == bb.targetVisible` for the target in LateUpdate. Red (engaging) replaces green when `allowFire`, as the spec says.
- Hidden during the killcam, pause and match end; F3 is only read when allowed and not paused; off by default; wired into both UI prefabs.
- Goal ring buffer index maths is correct; the history and debug fields reset in `OnRespawned`; the HUD object, materials and mesh are
  destroyed with the scene.
- `SettingsPanel.OnSettingsChanged -> UpdateLabels` only writes label text, so there is no Changed feedback loop.

## Out of scope (pre-existing, found while checking the data source)
- `BotPerception.Tick` (`BotPerception.cs:131`) removes any record with `now - LastInfoTime > MemorySeconds && !visible`. A record
  created by `UpdateVision` while detection is still building has `lastSeenTime = lastHeardTime = -999`, so it is removed in the same Tick.
  Detection cannot build up across vision ticks unless something else (noise, near miss, damage, team share) has set `lastHeardTime`.
  Worth its own bug row; the HUD's detection % column will show it.
