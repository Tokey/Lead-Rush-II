# B233 / B246 / B234: Independent Code Review of Commit `929d9d3`

**Reviewer:** Gemini (`gemini-4-neon-xhigh` plan / `gemini-4-hydrogen-medium` edits)
**Author:** Claude (`claude-fable-5-2`)
**Scope:** Commit `929d9d3` (`B233` sight-pivoted aiming, `B246` modelled rear iron sight, `B234` red dot shader) across `SightPivotLayer.cs`, `JumpViewDamper.cs`, `WeaponLaser.cs`, `BodycamRig.cs`, `CameraShake.cs`, `SoldierController.cs`, `MatchManager.cs`, `LR2Firearm.cs`, `LR2IronSightModel.cs`, `LR2ScopeBuilder.cs`, `LR2PrefabRefresh.cs`, `LR2BuildPipeline.cs`, `LR2_ReflexDot.shader`, and measured outputs in `Logs/LR2_AimGrip/b233_jump1`, `b233_pivot3`, and `b246_sights4`.

## Direct Answer: `LR2PrefabRefresh` in `LR2SmokeTest`

Do **not** add `LR2PrefabRefresh.ReimportAll()` to `LR2SmokeTest` (the HLI bench). `LR2BuildPipeline.BuildWindowsPlayer()` already refreshes prefabs before cutting a player build, and `LR2ScopeBuilder` and `LR2AimGripAudit` refresh them for sight builds and aim audits. Forcing a prefab re-import at the start of an Editor HLI bench run risks silently altering bot script defaults mid-comparison against the pinned `v3i76` baseline.

## Verified Sound

1. **Quaternion swing-twist decomposition (`SightPivotLayer.cs:238-254`):** Computing `added = relNow * Quaternion.Inverse(link.rotRel)` in Camera-bone space with shortest-arc hemisphere normalization (`added.w < 0f` negated) guarantees positive `twist.w` and isolates roll about the aim axis from pitch and yaw swing before slerping `swing` by `swingKeep` and restoring `link.pivotRel`.
2. **Screen-pixel reticle shader (`LR2_ReflexDot.shader:68-74`):** Inverting the screen-space UV Jacobian (`ddx(i.uv)`, `ddy(i.uv)`) produces a constant pixel-diameter dot (`6 px` at 1440p, `4.5 px` at 1080p) regardless of quad scale or viewing angle, and `_AxisFade` (`8 deg` to `14 deg`) cleanly hides the dot off-axis.
3. **Bot isolation:** `BodycamRig.cs`, `JumpViewDamper.cs` (attached only when `_soldier.IsLocalPlayer` in `GenericBoneMirror.cs:175`), and `LR2Firearm._pivotFeel` (`sightPivot && Owner != null && Owner.IsLocalPlayer`) keep bot aiming, camera position, and bullet origins unchanged.
4. **Countdown inspect timing (`MatchManager.cs:182-219`):** Scaling playback speed up to `1.75x` (or skipping when the countdown window is shorter than `need / 1.75`) and calling `StopIntroInspect(0.12f)` at `GO` prevents the pose from bleeding into live play.
5. **Measured evidence (`b246_sights4` and `b233_jump1`):** Sight centre worst error is `2.6 px` (limit `4 px`), `135` of `136` phases pass, the red dot is `6 px` at 1440p with `0.0 px` idle offset and centre colour `(237, 26, 24)`, and `b233_jump1` shows `0` runtime errors with `WeaponLaser` bend capped at `0.40 deg`.

## Findings (0 Blockers, 1 Medium, 4 Minor)

1. **[Medium] World vs local transform in `BuildModelledRearSight` (`Assets/LR2/Editor/LR2ScopeBuilder.cs:491-492`):** After `root.transform.SetParent(weaponRoot, false)`, the method assigns `root.transform.position` and `root.transform.rotation` in world space instead of `localPosition` and `localRotation`. This works today because `LoadPrefabContents` roots sit at the origin with identity rotation, but it will misplace the rear sight if `attachParent` ever carries an offset or rotation (such as a 180-degree Y wrapper for `SVD` in `B235`). **Fix:** Use `localPosition` and `localRotation`.
2. **[Minor / Invariant] Shared per-key reflex materials (`LR2ScopeBuilder.cs` `ApplyReflexMark`):** `_CenterOS`, `_NormalOS`, and `_CenterUV` are written into shared assets `M_ReflexMark_RedDot.mat` and `M_ReflexMark_HoloSight.mat`. This is safe while all four rifles instantiate the same optic prefab per key, but `B234` Part 2 must use distinct material keys if different reflex housings are mounted per gun.
3. **[Minor] Unchecked normalize in `LR2_ReflexDot.shader:60`:** `normalize(centreRWS)` assumes non-zero distance from the camera. Safe in normal play because the near plane is `30 mm`, and a trivial `centreRWS / max(length(centreRWS), 1e-5)` guard prevents `NaN` if a camera ever overlaps `_CenterOS`.
4. **[Minor] Spectator camera shake gating (`Assets/LR2/Runtime/Weapons/LR2Firearm.cs:470`):** `ShotCameraShake` gates on `owner.IsLocalPlayer` rather than `owner.IsViewedFirstPerson` (unlike `UpdateSightPivot`), so Eye-Cam and Killcam spectators see unscaled Kinemation shot shake while the sight pivot is active.
5. **[Minor] Telemetry and jolt timing edge cases:** `SightPivotApplyJob` (`SightPivotLayer.cs:235,249-250`) skips updating `lastSwingDeg` and `lastTwistDeg` when `swingKeep >= 0.999f`. `CameraShake.AddViewJolt` (`CameraShake.cs:89-96`) scales pitch and yaw at jolt start rather than render time, so a hip landing jolt immediately followed by ADS carries unscaled velocity into ADS.

## Verdict

Code review **PASS** for commit `929d9d3` (no blockers). Rows `B233`, `B246`, and `B234` remain `IN PROGRESS` pending Claude's remaining `B233` `adstime`, `motion`, `clip`, and 5-gun pivot audit runs, the `B234` Part 2 attachments design, and the player-build check for `LR2/ReflexDot`.
