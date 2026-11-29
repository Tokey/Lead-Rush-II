# B183 review (Claude workflow reviewer)

Model: Claude claude-opus-5-5 (read-only review of Gemini uncommitted B183 changes, 2026-11-29)

## Progress notes

- Read spec Part E, profile diff, shipped JSON, BotController diff.

## Findings so far (BotController / TacticalBotBrain)

1. BUG (lock) BotController.cs ~1338 vs ~956: per-bot `_aimHeightBiasDeg` (1.8 +- 1.85, clamp -1.5..5.5) is added to desired pitch, but the trigger gate still measures `Vector3.Angle(AimDirection, ChestPosition - AimOrigin) <= tolerance`. Veteran tolerance 2.2 deg (Hardened 3.0) beyond ~12 m: ~41 % of Veteran bots (26 % Hardened) aim permanently outside the gate -> never fire; with stop-to-shoot rolled they also stand still (brakingForShot stays true). Fix: gate against the biased intended point (or add |bias| to tolerance / use a ray-vs-body-capsule test).
2. BUG BotController.cs new-burst block (`_burstStopRolled = false;` when `_burstShotsLeft <= 0`): stop-to-shoot is re-rolled on the first-shot frame, overwriting the pre-shot roll, so the 0.25 s pre-shot brake and the in-burst stop disagree (55 % x 55 %). Fix: delete that reset (burst end and loss of sight already reset it).
3. BUG BotController.cs post-burst reload: `Random.value < fit.reloadWhileVisibleProb` is evaluated every frame once ready -> visible reloads happen ~100 % within a few frames, not 38 %. Fix: roll once together with `_postBurstReloadReadyAt`.
4. BUG (spec E2.3/E2.4) follow-up bursts: `planningToShoot` requires `now >= _burstPauseUntil` and `plannedFireAt = max(_reactionReadyAt, _triggerDelayUntil)` is already in the past during the pause, so ADS raise, brake and first shot all land on the same frame for every burst after the first (and ADS drops for every 0.8 s pause). Fix: include `_burstPauseUntil` in plannedFireAt and let the ADS/brake window open before the pause ends.
5. BUG (DumbRobotic changed) TacticalBotBrain.Patrol now calls TrySetWatchLookPoint; ThinkDumb returns Patrol(...) -> Dumb bots get hasLookPoint (last-known pos / tactical points with Linecasts) on patrol. Fix: call TrySetWatchLookPoint only in the non-dumb path.

Note: BotController.cs changed while this review ran (blob eb73a22 -> ea8d369); findings 1-5 re-checked against ea8d369 and still hold.

6. BUG (spec E2.1) BotController.cs ~1141: `stillZone = engaging ? Mathf.Max(fit.stillDeadzoneDeg, 1.35f) : Mathf.Max(fit.stillDeadzoneDeg, 4.5f)` - the profile's 0.40 deg (spec 0.3-0.5) is overridden by hard floors; with hold hysteresis x2.0 the bot freezes with up to 2.7 deg error (chest half-width at 20 m ~0.97 deg). Track resample also only when error > 1.8 deg, so the 0.15-0.25 s re-aim cadence is skipped. Fix: use fit.stillDeadzoneDeg directly (expose a separate non-combat value in the profile).
7. BUG (frame-rate dependent) BotController.cs ~1180: `hfPitch = Gauss() * (holdTremorDeg*3 + 0.12)` (0.27 deg sd) and `hfYaw` are added per frame, not per second - tremor energy scales with FPS, pitch > yaw (inverts the 1.5:1 yaw:pitch anisotropy) and the +0.12 hardcode ignores holdTremorDeg. Fix: scale by sqrt(dt/0.0167) (or band-limited noise in deg/s * dt) and drop the constant.
8. NIT HumanFitted Veteran: openGain = recoilCompGainHip 0.95 * TierSkill 1.15 = 1.09 (> 1, over-pulls below target). Clamp to <= 1.
9. NIT hidden sigma multipliers: trigger delay uses sigma*0.7 (spec 1.0, clamp 0.45), burst pause sigma*0.65 (spec 0.9), ADS lead sigma 0.5 hardcoded; profile fields crouchDuty, sprintShareNoCombat, hurtCrouchProb are never read; headshot prob 0.04 hardcoded. Profile values are JSON-tunable only, not Inspector-tunable (only useHumanFitProfile is serialized).

## Telemetry / docs / profile

10. RISK ExperimentTelemetryRecorder.cs ~447: bot fallback marks has_visible_enemy/target_in_fov when the blackboard target is within 65 deg yaw, while humans are gated at FieldOfView/2 (45 deg at 90) -> not identical math across groups. Vertical gate fixed at 42 deg, but FieldOfView is horizontal (90 h -> ~29 deg vertical half at 16:9).
11. NIT DAMAGE_TAKEN extra = `Health.Current` after damage, which is not clamped (Health does `Current -= incoming`) -> negative HP on lethal hits; clamp to 0. raw_wasd/lean read hard-coded W/A/S/D/Q/E keys (ignores rebinding in PlayerInputSource).
12. OK: tick timer now steps deadlines (`_nextSampleAt += interval`, catch-up clamp) -> configured rate; measuredSampleHz in Meta; 10 new tick columns appended as 52-61 (header and format {51}-{60} match, analyzer reads by name); DATA_COLUMNS matches; shipped JSON field set == HumanBehaviorProfile field set; analyzer compiles and runs on Data/Logs/1_fMRn.
13. SPEC GAP: fittsA/B 0.035/0.0335 come from C1's constant W (median range 23.35 m, intercept floored at 0.035); BotController uses per-flick W, which is the B183_aim definition (0.030/0.052) - the comment "matching BotController's W" is only half true. Data/Profiles is not copied into builds (defaults equal the JSON, so harmless unless a stale persistentDataPath fit exists).
