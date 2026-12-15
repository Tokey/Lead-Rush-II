# LR2 Bot Brain: Complete Technical & Empirical Field Manual

This repository page mirrors and expands the interactive **[Rendered LR2 Bot Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html) · [Lead Rush II explained](../Lead_Rush_II_Explained.html)), which since 2026-11-18 also holds everything from the former Bot Brain page, plus the interactive **[Rendered LLM Architecture & `2_bqnq` Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)). All companion 1:1 canvas GIFs below are deterministically rendered by `python Tools/make_bot_gifs.py`.

---

## Live Field Demo · Watch a Bot Play

![Watch a bot play](Media/bot/watch-a-bot-play.gif)

The demo shows a top-down arena (`32×18 m`) paired with the live 12-second **Detection / Goal / Aim Error** timeline strip. The bot (blue) patrols weighted tactical waypoints, redirects to investigate gunshots, fills its continuous visibility meter, executes a Fitts-law minimum-jerk flick, fires controlled bursts, flanks an anchored camper, and hunts `targetLastKnown` while corner-slicing.

---

## Bot Lab scenarios

Each GIF is captured from the interactive **[Rendered LR2 Bot Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html) · [Lead Rush II explained](../Lead_Rush_II_Explained.html)),
which runs a compact copy of the bot brain: detection meter, the goal ladder every 0.25 s, reaction time, Fitts flicks with a
minimum-jerk path, 125 ms lag on the player's velocity, bursts and recoil heat. The player (orange) follows a script, while the bot (blue) does
not. The GIFs are regenerated with `python Tools/make_bot_lab_gifs.py` (headless Edge renders the page itself, so the GIFs match the artifact).

| Spot and duel | Counter-strafe |
|---|---|
| ![Spot and duel](Media/bot/lab-1-spot-and-duel.gif) | ![Counter-strafe](Media/bot/lab-2-counter-strafe.gif) |
| The player walks into view. The detection meter fills (0.9 + 9/distance per second, faster when the player moves), followed by a human reaction time and then bursts with a settling aim error. | The player strafes left and right. The bot reads the player's sideways speed 125 ms late, so its misses land behind the player after each direction change. |

| Break line of sight | Flank a camper |
|---|---|
| ![Break line of sight](Media/bot/lab-3-break-line-of-sight.gif) | ![Flank a camper](Media/bot/lab-4-flank-a-camper.gif) |
| The player fires and hides behind a wall. The bot hunts the player's last known position, finds it empty, and checks where the shots came from; the player gets the first shot. | The player holds an angle. After 6 s with the player anchored in place, the bot passes its flank roll, leaves the lane and comes in from the side that the player is not watching. |

| Retreat and heal | Armour break and resupply |
|---|---|
| ![Retreat and heal](Media/bot/lab-5-retreat-and-heal.gif) | ![Armour break and resupply](Media/bot/lab-6-armour-break-and-resupply.gif) |
| Below 38 % health under fire the bot breaks off to cover, waits out the 4 s regen delay, heals past 85 % and hunts the player again. | The bot's armour breaks and the player leaves. Hunting outranks resupply, so the bot checks the player's last position first, then walks to the nearest ready ammo station (+50 armour, +120 rounds; the station goes dark for 20 s). |

| Investigate a shot | Contest the flag |
|---|---|
| ![Investigate a shot](Media/bot/lab-7-investigate-a-shot.gif) | ![Contest the flag](Media/bot/lab-8-contest-the-flag.gif) |
| The player fires out of sight 29 m away. The bot sprints to an imprecise estimate of the position (noises over 20 m away are sprinted to) and spots the player on the way. | In Capture the Flag, the player starts capturing. Stopping a capture outranks everything but survival and orders, so the bot drops its patrol and sprints to contest. |

## 0. Six-Component Pipeline & Four Bot Archetypes (`Assets/LR2/Runtime/AI/`)

The lobby offers four selectable bot archetypes (`BotArchetype`, `11.24.26.1`):
- `HumanLike` has full procedural biomechanical aim (Fitts + Balabit + `125 ms` ESTA lag + Perlin tremor) paired with tactical cover/flanking.
- `DumbRobotic` (`B154`) is a K/D-calibrated mechanical control bot (linear slew, fixed reaction lag, isotropic cone, zero crouch/sprint/ADAD) used to show why scoreboard parity alone fails the Human-Likeness Index (`47.6%` HLI vs `HumanLike` `93.0%`).
- `LlmEnhanced` uses Groq Cloud `Commander`, `TacticalMicro`, or `AvatarPilot` (works across 1v1 Duel, FFA, and team squads).
- `HumanFitted` (`B157`) loads participant-fitted constants from `Data/Profiles/human_behavior_fit.json` (`HumanBehaviorProfile.cs`) and scales the fitted timers across `Recruit` (`0.72×`), `Regular` (`0.90×`), `Hardened` (`1.00×`), and `Veteran` (`1.15×`).

| Component | Rate | Source File | Responsibility |
|---|---|---|---|
| **1. `BotPerception`** | `10 Hz` (`0.10 s`) | [`BotPerception.cs`](../Assets/LR2/Runtime/AI/BotPerception.cs) | Dual-ray head+chest LOS check, `±100°` (`200°` arc) close-range `<6 m` check, continuous detection meter (`1.00` spot threshold), hearing noise & squad callouts |
| **2. `BotBlackboard`** | Every frame | [`BotTypes.cs`](../Assets/LR2/Runtime/AI/BotTypes.cs) | Single state frame (`health01`, `ammo01`, `underFire`, `targetLastKnown`, `TimeSinceSeen`) + flat `ToJson(goal)` `Snapshot` for external LLMs |
| **3. `TacticalBotBrain`** | `~4 Hz` (`0.25 s`) | [`TacticalBotBrain.cs`](../Assets/LR2/Runtime/AI/TacticalBotBrain.cs) | **Layer 1** evaluates the exact 10-step priority waterfall & scores `CoverPoint`, `TryPickFlank`, `PickPatrol`, `FlagZone` 8-slot positions |
| **4. `BotController`** | Every frame | [`BotController.cs`](../Assets/LR2/Runtime/AI/BotController.cs) | **Layer 2** drives a decoupled `NavMeshAgent` (`updatePosition=false`), corner slicing (`corners[1]` `±28°`), ADAD strafe blend, Fitts flicks & ESTA/CSKnow empirical miss pattern |
| **5. `AdaptiveDifficultyTracker`** | Event + `0.75 s` | [`AdaptiveDifficultyTracker.cs`](../Assets/LR2/Runtime/AI/AdaptiveDifficultyTracker.cs) | Measures `PlayerAccuracy01 = hits / max(8, shots)`, headshots, crouch rate & rush tendency; scales `Skill01 ∈ [0.12, 0.96]` and anti-camp timer (`4.0–7.2 s`) |
| **6. `IBotDirectiveProvider` & `TacticalChatSystem`** | `1.5 s` poll / `[T]` chat | [`TacticalChatSystem.cs`](../Assets/LR2/Runtime/UI/TacticalChatSystem.cs) | External commander orders + player keyword parsing (`flank`, `hold`, `push`, `flag`) -> `BotDirective` |

---

## 1. Perception: Dual-Ray Vision & Detection Meter

![Perception detection meter](Media/bot/perception-meter.gif)

`BotPerception` samples vision every `0.1 s` against `HeadPosition` OR `ChestPosition` using `LR2Layers.VisionMask`. Within `6 m`, targets inside **±100° half-angle** (`200°` total peripheral awareness arc) register even outside the main cone:

`fillRate = detectionSpeed * (0.9 + 9.0 / max(distance, 1.5))` (detection speed per preset since D61: Recruit 0.85,
Regular 1.15, Hardened 1.55, Veteran 2.2; see section 4b)

The fill rate is multiplied by `1.35` if the target moves at `> 2 m/s`, by `2.2` for `1 s` after the target fires a shot, by `1.4` inside the `±12°` foveal center, and by `0.7` if the target is crouched. When the target is occluded, the meter drains at `0.5 / s`, and memory forgets after `12 s`. Initial reaction latency scales from `0.76×` (pre-aimed foveal contact) to `1.58×` (`115°` peripheral ambush).

---

## 2. Decision Tree (`TacticalBotBrain.cs`)

`TacticalBotBrain.Think()` evaluates goals in exact source order (~4 Hz):

```mermaid
flowchart TD
    A[BotBlackboard snapshot] --> B{Health < 38% and under fire?}
    B -->|yes| R[1. Retreat to cover within 22 m]
    B -->|no| C{Active BotDirective?}
    C -->|yes| O[2. HoldPosition / MoveTo / Attack / Flank / Retreat / FollowLeader]
    C -->|no| V{Target visible or seen < 0.7 s?}
    V -->|yes| V1{Reloading & cover < 10 m?}
    V1 -->|yes| TC[3a. TakeCover]
    V1 -->|no| V2{Target anchored > 4.0-7.2 s & flank roll?}
    V2 -->|yes| FL[3b. 90-deg Flank]
    V2 -->|no| EN[3c. Engage / ADAD Strafe]
    V -->|no| AF{now < _flankUntil?}
    AF -->|yes| FL2[4. Continue active Flank]
    AF -->|no| H{Seen < 10 s ago?}
    H -->|yes| HU[5. Hunt targetLastKnown + Corner Slice]
    H -->|no| FC{Hostile capturing flag<br/>& zone <= 45 m?}
    FC -->|yes| UC[2.5 Urgent Flag Contest<br/>Sprint to core!]
    FC -->|no| N{Heard noise < 8 s?}
    N -->|yes| IN[6. Investigate noisePosition]
    N -->|no| CTF{FlagZoneController active?}
    CTF -->|yes| FZ[6.5 Role-Adaptive Flag AI<br/>Core 2.25x / Breach / Crossfire]
    CTF -->|no| SL{Squad leader alive?}
    SL -->|yes| FO[7. FollowLeader ±75 deg rear guard]
    SL -->|no| P[8. PickPatrol weighted ~18 m]
```

*(Note, the source priority was verified: **Step 2.5 Urgent Flag Contest** interrupts non-critical roaming when a hostile team is actively capturing within `45 m`, while **Step 6 Investigate noise** is checked before **Step 6.5 Role-Adaptive Flag AI** (`TacticalBotBrain.ObjectiveFlag`). Inside the zone, `Engage()` clamps combat strafes so that bots do not drift out of the capture ring.)*

---

## 3. Dual-Layer Pathfinding & Navigation

![Dual-layer pathfinding](Media/bot/dual-pathfinding.gif)

1. Layer 1 (`TacticalBotBrain` @ 4 Hz) computes spatial utility.
   - `PickCover` casts `Physics.Linecast` from `threatEye (+1.5 m)` to crouch (`0.9 m`) or standing (`1.5 m`) cover height and maximizes `-dist - 30 * (distToThreat < 6 m) + rng * 3`.
   - `TryPickFlank` scores `TacticalPoint` nodes `6–30 m` from the threat by `-|angle(-toTarget, fromTarget) - 90°| + weight * 10 + rng * 15`.
   - `PickPatrol` scores unvisited waypoints by `weight * 20 + min(60, sinceVisit) * 0.5 - |dist - 18 m| * 0.3 + rng * 12`.
2. Layer 2 (`BotController` @ every frame) drives a decoupled `NavMeshAgent`.
   - The layer runs `NavMeshAgent` with `updatePosition = false`, `updateRotation = false`, and `0.6 s` / `1 m` destination repath hysteresis.
   - The layer extracts `Agent.steeringTarget`, slices corners by orienting gaze toward `Agent.path.corners[1]` with `±28°` periodic tactical glances, blends combat ADAD strafing (`0.65 * route + 0.85 * right * strafeDir`), completes `OffMeshLinks`, and executes a `1.1 s` jump mantle / `2.4 s` `ResetPath()` stuck recovery.

---

## 4. Ballistic Flicks, Empirical Human Miss Pattern (B53) & Recoil

![Fitts minimum-jerk flick](Media/bot/fitts-minimum-jerk.gif)

![Empirical human miss pattern (ESTA, CSKnow, Aim Lab)](Media/bot/human-miss-pattern.gif)

The aim model is grounded in ESTA (Xenopoulos & Silva 2022), CSKnow (Durst et al. 2022/2024), Aim Lab (Listman et al. 2021), Meyer et al. (1988), Harris & Wolpert (1998), and van Beers et al. (2004):
- Fitts + minimum-jerk flicks (`> 10.5°`) have the duration `MT = clamp((65 ms + 42 ms · log2(1 + D/W)) · skillScale, 85 ms, 380 ms)` and are exited when `u ≥ 1 || angularDist < 2.2°` with a `110–165 ms` post-flick visual refractory period.
- The flick covariance is anisotropic (`σ∥ / σ⊥ ≈ 2.27`). Longitudinal scatter along the flick axis dominates orthogonal deviation and carries a calm **`-7.5%` primary undershoot bias** that shifts toward `+3.5%` overshoot under high combat stress (`muAlong = Lerp(-0.075, +0.035, stress) * D`).
- Wrist yaw and the vertical arm have a `1.55 : 1` asymmetry. Perlin tremor and Signal-Dependent Noise apply `1.15×` horizontal scaling vs. `0.74×` vertical scaling.
- The visuomotor target-velocity lag is `125 ms` (`_perceivedTargetVel`). Target velocity passes through a `dt / (0.125 + dt)` low-pass filter before the `0.055 s` lead is computed, and the filter creates trailing-edge misses during counter-strafes (`ADAD`) as in human play.
- Recoil compensation is delayed and a late spray has a horizontal weave, as shown below.

![Recoil pull-down](Media/bot/recoil-pulldown.gif)

Pull-down starts after `65–135 ms`, fatigues with `sprayHeat` (`0.19/shot` hip, `0.13/shot` ADS), and adds bimanual horizontal oscillation when `sprayHeat > 0.25`. Trigger tolerance scales with target solid angle as `max(fireTolerance, atan2(0.45, dist))`, with full-auto at `< 13 m` and bursts at `≥ 13 m`.

---

## 4b. Harder, more aggressive bots (D61, 2026-11-18)

The developer reported that "even the veteran bot seems too easy ... it rarely wins against me", and that it "sometimes looks up instead
of searching me". The report had three measured causes and led to three changes.

**1. Detection took about a second.** Every preset used `detectionSpeed = 1`, so at 20 m the meter needed
`1 / (0.9 + 9/20) = 0.74 s` before the bot started its reaction time. A good player fires in 0.3 to 0.5 s. Detection
speed is now part of each preset:

| Preset | Detection speed | Meter at 20 m | Reaction (s) | Initial / settled error | Composure | Aggression |
|---|---|---|---|---|---|---|
| Recruit | 0.85 | 0.87 s | 0.55 to 0.80 | 7.0° / 1.6° | 0.00 | 0.35 |
| Regular | 1.15 | 0.64 s | 0.32 to 0.50 | 4.6° / 0.85° | 0.25 | 0.58 |
| Hardened | 1.55 | 0.48 s | 0.22 to 0.34 | 3.2° / 0.48° | 0.50 | 0.74 |
| Veteran | 2.20 | 0.34 s | 0.15 to 0.23 | 2.1° / 0.26° | 0.72 | 0.88 |

(Before the change, Veteran had detection 1.0, reaction 0.17 to 0.27 s, errors 2.4° / 0.32°, and aggression 0.82.)

**2. Aim error accumulated in a fight.** In addition to the settled error, a bot under fire added `1.15°` (stress), up to `2°`
for a strafing target and `0.45°` while moving itself. The sum was about 5° of extra error, 1.7 m at 20 m, at the moment when the player was
shooting back. The new **composure** value (0 to 1) scales those terms down:
`stress × 1.15 × (1 − composure)`, `lateral × 0.25 × (1 − 0.6 composure)`, `0.45 × (1 − 0.5 composure)`, and the flick
endpoint scatter uses `stress × (1 − composure)`. A Veteran (0.72) keeps most of its accuracy under pressure, while a Recruit
(0) still loses accuracy.

**3. Pressing an advantage.** Bots with aggression of 0.68 or more (Hardened, Veteran) now push the target instead of
trading from range when the target is **reloading**, **below 45 % health**, or clearly weaker than the bot (bot health
more than 35 points above the target's). They sprint to the target's last known position when it is out of sight and
more than 9 m away (`TacticalBotBrain.TargetIsVulnerable`).

**Searching looked at the sky.** Gunshot noises are reported at the muzzle (about 1.45 m) and bullet impacts wherever
they hit a wall. The brain then looks 1.4 m above that point, so a bot hunting a gunshot looked at a point about 2.9 m
high and, once it reached the spot, straight up. Noise positions are now snapped to the floor below them
(`BotPerception.GroundPoint`), and a search look point within 3 m of the bot becomes a horizon scan that sweeps ±75°
around the spot every 1.1 to 2.1 s. Further away, search gaze is limited to about 10° up and 22° down
(`BotController.UpdateAim`).

The **[Rendered LR2 Bot Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)) simulation uses the same presets, detection speeds and composure terms.

---

## 4c. Data-Driven Human Behaviors (`2_bqnq` Fit, `B183`)

*[OWNERSHIP] Claude for Gemini, 11-29. The status note below and the HUD controls in 4d were corrected by Claude from the board and the code while Gemini was idle.*

> The status at 11-29 (board row `B183`) is as follows. Gemini fixed all of Claude's review findings, including the blocker that stopped some bots from firing. Claude's re-review then found a new problem in Gemini's own bench: the human-fit bots hit only 3-5 % of their shots (bench 3: Hardened 5.1 %, Regular 5.4 %, Veteran 10.9 %), down from 21-28 % before the fixes, while the developer hits 15-18 %. The likely cause is the mid-spray hold, which keeps firing up to 2.3 times the aim tolerance through 14-round sprays (ledger `D153`). Gemini is fixing it (board request `R33`). The behaviours below are what the bots do now. In an update at 18:43, Claude's fix (a spray now holds only within 1.5x the fire tolerance, was 3.6x or 11.5 deg, and ends when it walks past 2x) brought a full 75 s bench (`Logs/b183_bench5.log`) back to 14.2 % pooled for the human-fit bots (Recruit 8.2, Regular 16.3, Hardened 2.8, Veteran 25.2 %; one match, so the tiers are noisy). B183 stays open for per-tier tuning and ships in `11.29.26.1` as work in progress.

The developer's play, measured in one session of 5 FFA matches (`2_bqnq`), differed from the bots in five ways ([`specs/B183_aim.md`](AI_Collaboration/specs/B183_aim.md), [`specs/B183_move.md`](AI_Collaboration/specs/B183_move.md)): his hands stay still in 35 % of alive ticks (bots 3 %), he stops to shoot (median speed at the shot 0.57 m/s, `HumanLike` 1.72 m/s), he raises the sight about 0.15 s before the first shot (bots about 0.8 s), he sprays about 14 shots (bots about 5) and his tracking lags the target (r 0.46, bots about 0.92). The new behaviours copy these.

`HumanLike` and `HumanFitted` are no longer tuned purely by hand or from literature constants alone. Both archetypes now default to empirical movement and aiming behavior fitted from the developer's telemetry (`2_bqnq`) via [`HumanBehaviorProfile.cs`](../Assets/LR2/Runtime/AI/HumanBehaviorProfile.cs) and [`Data/Profiles/human_behavior_fit.json`](../Data/Profiles/human_behavior_fit.json), with an optional Inspector override (`useInspectorFitOverride` / `inspectorFitProfile`) in [`BotController.cs`](../Assets/LR2/Runtime/AI/BotController.cs). `DumbRobotic` remains unchanged as the calibration control baseline. The full mathematical evaluation metrics are in [`Research/HUMAN_LIKENESS_EVALUATION.md`](Research/HUMAN_LIKENESS_EVALUATION.md).

- The still-hands deadzone has hysteresis. When angular correction falls below `stillDeadzoneDeg` (`0.50°` in combat, `offCombatDeadzoneDeg = 4.5°` out of combat), look output is zero for a log-normal hold (`0.06 s` combat / `0.35 s` off-combat median) instead of a continuous micro-correction on every frame.
- Intermittent human tracking and broadband micro-tremor replace the smooth continuous dual-sine wobble with a `200 ms` delayed target-velocity estimate refreshed every `0.15–0.25 s`, `5 Hz` Poisson corrective impulses, and frame-rate-independent `sqrt(dt / 0.0166667)` `1.5:1` yaw:pitch broadband tremor.
- Bots brake to shoot and raise the sight shortly before the shot. In ~`55%` of bursts, bots release locomotion keys ~`0.25 s` before firing (slowing average firing speed to ~`1.17 m/s` vs mechanical strafe-spraying), enter ADS via a soft distance logistic centered at `5.5 m` with ~`0.15 s` log-normal lead (`adsLeadSigma = 0.50`) rather than holding ADS half a second early, and keep short inter-burst ADS retention between follow-up sprays.
- Bursts are committed, with pauses and post-burst reload discipline. ADS bursts target a mean of `13.8` rounds (`9.7` hip, `7.0` close rush) separated by log-normal `0.80 s` pauses and a `0.15 s` reaction floor plus `0.15 s` median trigger hesitation (`preFireRate = 0.27`). When ammo drops below `reloadAmmoFrac` (`0.45`), bots pause briefly (`0.10–0.40 s`) and roll `reloadWhileVisibleProb` (`0.38`) once per burst rather than attempting a reload every frame.
- The fit also covers tactile hit response, torso placement and keyboard quantization. Incoming fire flips strafe direction with `hurtStrafeFlipProb = 0.73` without artificial hurt-crouching (`hurtCrouchProb = 0.0`) or back-pedal stalls; `AppliedAimHeightBiasDeg` clamps individual vertical chest offsets (`aimHeightOffsetDeg = 1.8° ± 3.7°`) safely onto the torso envelope and synchronizes both `UpdateAim` and trigger firing checks while occasionally mixing headshots (`headshotProb = 0.04`). Off-combat bots scan tactical `Watch` points (`Patrol` `allowWatch`, disabled on `DumbRobotic`), pitch slightly downward (`3.5° ± 4.0°`), quantize movement to keyboard 8-way steps (`{0, ±0.71, ±1}`), use non-combat sprints (`sprintShareNoCombat = 0.19`), jumps/slides, and report explicit `"Resupply (low ammo / armour broken)"` state strings.

**HLI v3 layers (12-10 to 12-14, runs `v3i06`-`v3i76`).** `Data/Profiles/human_behavior_fit.json` in the repository is now Candidate P (`v3i74` **82.20** and `v3i76` **76.65**, mean 79.43: `v3i27` plus spawn pause, grenade timing by state, and pursuit-aware flick trigger; the 5-run `v3i27` baseline mean is 79.01, SD 4.39, and runs of one profile average about 80, with `v3i27` reaching a single-run peak of 87.39 / 82.96). Play build `12.12.26.6` still ships `v3i27` pending the next play build. Every layer below is a `HumanBehaviorProfile` knob that defaults to the old behaviour, so older profiles and `DumbRobotic` are unchanged. The method and per-run results are in [`Research/HLI_v3/HLI_V3_METHOD.md`](Research/HLI_v3/HLI_V3_METHOD.md).

| Layer (run) | What the bot does | Knobs |
|---|---|---|
| Look-around and grenades (`v3i16`/`v3i17`) | Holds the view after a kill until a new enemy is in view; looks along the route corner instead of into walls; the threat scan needs `4 m` of sight. The grenade knobs (follow-ups, more hidden throws, stop to throw) tripped the plausibility gate and stay at their defaults. | `postKillHoldFix`, `occludedLookToRoute`, `threatViaRouteCorner`, `scanMinThreatSightM` |
| Pan styles (`v3i18`) | Four pan styles taken from 3211 of the player's pans (smooth, corrective, abrupt, snap), each with its own speed curve and a share by pan size, plus speed noise inside a pan and a little pitch wobble. The speed noise and wobble tripped the tremor gate in `v3i18`; the shipped fit (`v3i22`) uses the style curves alone (`panStyleMix` 1, noise and wobble 0). | `panStyleMix`, `panCorrectiveSpeed`, `panRateNoise`, `panRateNoiseTauSec`, `panPitchWobbleFrac` |
| Sight-raise rhythm (`v3i19`) | The bot raised its sights 30 times per `120 s`, the player 18; the extras were `0.12 s` blips at cover edges. Now it does not raise on an unseen target and debounces lowering and re-raising. A live burst, forced ADS and peek/ambush micro-steps are exempt. | `adsNoRaiseUnseen`, `adsLowerDebounceSec`, `adsReRaiseGapSec`, `adsErrKeepDeg` (not in the shipped fit: it slowed target switches) |
| Movement keys (`v3i21`) | In a visible fight each plain A/D strafe segment keeps the path's forward push with the player's odds (the threshold follows the sights) or backs off with S when there is room behind. Skipped while sprinting, beyond effective range and while braking for a shot. At the key snap, S goes down only after it has been wanted for a while, and most S presses are S alone. Deliberate back-offs, Retreat and Flank are exempt. | `fightFwdKeepProb`, `fightFwdKeepProbAds`, `fightBackProb`, `fightBackSideProb`, `fightStripStrafeProb`, `backKeyMinSec`, `backKeyAloneProb` |
| Sights down for big turns (`v3i23`) | With the sights up, a turn with more than `45 deg` still to go, or faster than `150 deg/s`, takes them down, as the player does (they keep the sights up through `8 %` of such turns, the bot kept them up through `79 %`). Firing at a visible enemy is exempt. `v3i23` scored 76.41; not in the shipped fit. | `adsDropTurnDeg`, `adsTurnRateLimit` |
| Step pans (`v3i24`) | A look-around pan steps from where the bot looks now, by a size drawn from the player's pan sizes (median `36 deg`), toward the more open side and the more common view offset. Before, each pan jumped to a fresh offset drawn from the player's offset shares, which made pans too big (`44` vs `36 deg`). A quarter of pans still draw fresh offsets. In `v3i24` it shrank pans only where the scan runs (`49` to `44 deg`); while hunting an unseen enemy the view follows the brain's look points instead. | `scanPanStepProb`, `scanPanStepMedianDeg`, `scanPanStepSigma`, `scanPanStepPriorWeight` |
| Hunting look-down (`v3i24`) | While hunting an enemy that is out of view, part of the off-combat look-down also applies (grenade throws excluded). The bot had looked level at the last known spot: walking pitch `1.6-2.0` vs the player's `3.7-5.0 deg` within `3 s` of a sighting. `v3i24` brought it to `3.7` (player `5.0`) and took pitch out of the detector's top features. | `engageUnseenPitchFrac` |
| After sight is lost; roam pans; sight raises (`v3i29`/`v3i31`, bench only: forward share and sprint look now match the player, but fire share and turn speed got worse, 81.09) | For a moment after losing sight of the enemy, the bot keeps the fight's key mix (strafe with the player's forward odds) instead of walking straight at the last seen spot, and does not sprint for `1.5 s` after the loss (the player sprints in 20 % of that time, the bot did in 38 %). The brain switches from Engage to Hunt `0.7 s` after a loss, so the key mix covers only that first `0.7 s`; the sprint hold also covers Hunt. Roam pans step by a median `30 deg` instead of `36`, with a wider pitch spread. In a fast turn the bot waits `0.2 s` before raising its sights (a raise for a shot it is about to fire is never held back). Aim pitch gets noisier beyond `20 m`. | `fightKeyMixLostSight`, `fightFwdKeepProbLost`, `sprintLostSightHoldSec`, `adsRaiseSettleRateDps`, `adsRaiseSettleSec`, `trackPitchFarGainDegPerM`, `trackNoiseFarStartM`, `trackNoiseFarGainDegPerM`, `hipFireTrackNoiseScale`, `scanPanStepMedianDeg`, `scanPitchSdDeg`, `scanSprintJitterScale`, `scanWalkJitterScale`, `scanSteerStepMinDeg`/`MaxDeg`, `scanSprintPanStepProb`, `panCorrectiveBoost` |
| Tremor by range; strafe instead of standing; sprint pan speed (`v3i33`, bench only) | The bot's aim tremor (4-12 Hz against 0.5-4 Hz power while tracking) depended on range: high on close targets (re-aim noise steps), near zero on far ones (it held still), while the player's is the same everywhere. Hold tremor and impulses can now grow with a far target in view; close-range re-aim noise and fast-target velocity matching can be scaled. A fight strafe segment that is stripped of W under the sights-up threshold can strafe instead of standing still. Sprint look-around peak speed is a profile value (was fixed at 0.85). | `holdTremorFarMult`, `holdTremorFarStartM`, `holdTremorFarFullM`, `trackNearNoiseScale`, `trackNearNoiseM`, `trackVelMatchFastGain`, `trackVelMatchFastMax`, `fightStripStrafeAtCurrentKeep`, `scanSprintPeakScale` |
| Far fire gate; lost-sight fire (`v3i38`, bench only) | At 25 m and beyond with the sights up the player fires with the crosshair 2-4 deg off, the bot only within 1.1-1.8 deg (its on-target gate is a fixed 0.8 m). The gate can widen with range; a burst only the wider gate starts does not stop the bot to shoot. A burst can keep firing at the last seen spot longer after sight is lost (was a fixed 0.24 s). | `fireGateFarGainMPerM`, `fireGateFarStartM`, `lostSightFireSec` |
| Sprint turn speed (`v3i42`, bench only, rejected) | While sprinting the player sweeps faster than the bot. A separate peak-speed curve and pan size can apply only while sprinting. In the bench the median matched, but the fastest turns got faster too, so the knobs stay off. | `scanSprintMainSeqK`, `scanSprintMainSeqExp`, `scanSprintPanStepMedianDeg`, `scanSprintPanStepSigma` |
| Pan pacing only when really sprinting (`v3i46`, bench only) | A bot that only means to sprint used to look around at sprint pace while walking. With this on, it paces pans like a walker unless it is actually sprinting. | `scanGapNeedsActualSprint`, `scanSprintGraceSec` |
| Skip heard-only looks (`v3i48`, bench only, rejected) | When the bot only heard about an enemy (or a teammate reported it) and has not seen it for 1.5 s, it can skip a share of its looks toward the last known spot and look along its path instead. In the bench the path looks turned more, so it stays off. | `engageHeardLookSkipFrac`, `engageHeardLookOwnSeenSec` |

The detector term now caps the score. Its top features were forward movement (in fights with sights up the player holds W `8 %` of the time, the bot held it `31 %`) and S taps (the bot tapped S briefly in `86 %` of `10 s` windows, the player `52 %`). The movement-key layer targets both and lifted `v3i20` (74.72) to `v3i21` (80.60). Adding the pan curves gave `v3i22` (80.77). The detector now leans on turn speed: the bot turns faster at the top end, most of all with sights up (`99th` percentile `201` vs `70 deg/s`).

The bots also feed the Turing study: recorded TOKEY FIT matches from the bench ship with play build `12.12.26.6` (`Data/Logs/BotRecordings/TOKEYFIT_v3i27`, while `Data/Profiles/human_behavior_fit.json` in the repository moved to Candidate P on 12-14) and are replayed as the bot side of blind trials. See [`Research/TURING_REPLAY_STUDIO.md`](Research/TURING_REPLAY_STUDIO.md).

---

## 4d. AI vs AI Live Bot Debug HUD (`B181`)

[`AIBotDebugHUD.cs`](../Assets/LR2/Runtime/UI/AIBotDebugHUD.cs) draws a read-only overlay of what each bot sees, thinks, presses, and exchanges with Groq, live in **AI vs AI** matches (or a spectated skirmish) and in audits. It does not change bot behaviour. The HUD was initially verified in `B181` (11-29), expanded in **`B185` (11-30)**, and paired with **`B186` (11-30)** first-person Eye View & Killcam human-camera parity. The run instructions and the audit are in [Tooling](TOOLING.md#bot-debug-hud-ai-vs-ai-b181).

- The HUD has three display modes and a zero-cost off path (`Followed` is the default in `B185`). **`F3`** cycles **`Off`** -> **`Followed`** -> **`All`**; the mode is also set in **SETTINGS > GAMEPLAY > `AI DEBUG HUD [F3]`** (stored in `v8.BotDebugHudMode` defaulting to **`Followed`**) or with the session-only flag `-lr2BotDebugHud [0|1|2]`, where the flag alone means `1`. In `Off` mode (or human non-spectating matches), the HUD disables its canvases, input bar, wire panel, and pools (`0 B` GC allocs, `0.000 ms` measured overhead in `LR2BotHudAudit`).
- The world-space visualization (`LR2/ParticleUnlit`, `Followed` & `All`) draws alpha-blended through-wall (`_ZTest = Always`) LOS rays (green when `Blackboard.targetVisible`, yellow/orange on memory), aim-error sight lines, `-d` incoming-hit arrows, live NavMesh corners (zero-alloc path cache with immediate `destChanged` refresh for the followed bot), and peripheral/foveal FOV cones, plus nested overhead badges (`BotBadgesCanvas` at 15 Hz) and Eye View threat diamonds that omit near-clip self-origin ribbons.
- The `Followed` mode adds spectator telemetry, virtual inputs and the live LLM wire in three panels.
  - The left-side Thinking Panel shows target identity, Archetype/Difficulty, Goal & LLM/squad orders, planned action, aim/recoil offset, senses, alive `THREATS`, live countdown timers, hit direction `hit(-x,-z)`, and match-relative Goal Timeline.
  - The bottom-center Virtual Inputs Panel (`B185`) shows the real-time 15-keycap state (`W A S D | Q E | SHF CTR X SPC SLD | R G | RMB LMB`) plus a `LOOK dY / dP` vs `STILL HANDS` readout driven directly by `SoldierController`/`BotController` read-only inputs with dirty-bit image updates.
  - The right-side LLM Wire Monitor (`B185`) is backed by `LLMCommander`'s 6-slot `LlmExchangeEntry` ring buffer and displays the poll countdown, HTTP status & RTT, interrupt reason (`irq_new_los`, `irq_ally_down`, `irq_low_hp`), exact **`↑ SENT` (`BuildState()`)** and **`↓ RECV`** JSON previews with match-relative timestamps (`mm:ss.t`), and recent call log (or a compact `NON-LLM RULE AI · LlmMode = Off` card for rule bots).
- The bot and human first-person cameras are identical (`B186`). Pressing **`V`** into **Eye View** (as well as **Killcam** and replays) now runs the bot's live `ViewCamera` through the full human camera pipeline (`FPSCameraController`, weapon recoil/kickback, `CameraShake` trauma/jolts, `BodycamRig`, vertical FOV/ADS zoom, `0.015 m` near clip, `ShadowsOnly` head hide, and PiP scopes) with zero bot-ballistics drift. The parity was verified in [`LR2BotHudAudit.cs`](../Assets/LR2/Editor/LR2BotHudAudit.cs) at **`12/12 PASS`** (`Failures = 0`, `EyeCamMatchesHumanPipeline pipe=True posErr=0.0000 rotErr=0.00 fovErr=0.00 nearErr=0.0000 shake=True headRestored=True`, `avg = 0.189 ms`, `p95 = 0.332 ms`, `PathMatchesWalk 38/38`, `LosColorMatchesTargetVisible 53/53`, `RuntimeErrors = 0`).

| `Off` Mode (`0 B`, `0.000 ms`) | `Followed` Mode (Panels + Through-Wall Rays) |
|---|---|
| ![AI vs AI Bot HUD Off](Media/bot_hud_off.png) | ![AI vs AI Bot HUD Followed](Media/bot_hud_followed.png) |

| `All` Mode (Arena-Wide Paths, Cones & Badges) | `Eye` View (Human `ViewCamera` Pipeline + Threat Diamonds) |
|---|---|
| ![AI vs AI Bot HUD All](Media/bot_hud_all.png) | ![AI vs AI Bot HUD Eye View](Media/bot_hud_eye.png) |

---

## 5. Adaptive Difficulty & Game Modes + CTF Zones + Tactical Chat

![Adaptive skill](Media/bot/adaptive-skill.gif)

![Rotating CTF flag zone and live tactical chat](Media/bot/ctf-and-chat.gif)

- The game modes (`MatchSettings.cs` / `MatchManager.cs`) are **1v1 Duel**, **Free-For-All**, **Team Deathmatch**, **Unified Rotating Capture the Flag (`B51`)**, and **Aim Lab**, with a configurable **Bot Team Mode (`BotTeamMode`)** in Settings, Deploy, and Mode Rules (**Squads**, **Free-For-All**, **All Bots Same Team**, or **All Bots Player Team**). Bots receive **32 randomized funny gamertags** via Fisher-Yates shuffle (`B62`). The scoring is `+100` per kill, `+50` per headshot, `+25` per assist, and `+300` score points (`+3` match score) per flag capture. Live AI vs AI spectating (`LIVE SPECTATE`) and `TURING TEST` live under the **`SPECTATE`** tab, while multi-match queues run under **`EXPERIMENTS`** as described in **[Human-Likeness Evaluation & 20 Hz Heatmaps](Research/HUMAN_LIKENESS_EVALUATION.md)** and **[Telemetry Columns](Research/DATA_COLUMNS.md)**.
- The flag-playing bot AI (`FlagZoneController.cs` & `TacticalBotBrain.cs`, `B63`) works on a rotating zone. The zone rotates after capture or a `55 s` idle timeout. Inside the `2.6 m` core, capture speed runs at **`2.25×`** and decays smoothly out to **`0.28×`** at `11.5 m` (`Lerp(2.25, 0.28, t^0.65)`). Bots use `CountZoneOccupants` and `IsHostileCapturingOrContesting` for three tactical behaviors:
  1. In Step 2.5 Urgent Flag Contest, when a hostile team is actively capturing or contesting within `45 m`, bots sprint straight into the `2.6 m` core to halt progress.
  2. In Step 6.5 Role-Adaptive Flag AI (`ObjectiveFlag`), bots split roles between **Contested Breach** (tight core push when contested/enemy-owned), **Core `2.25×` Anchor** (deterministic 8-slot golden ring inside `2.45 m` when ≤1 ally is on point), and **Perimeter Crossfire Overwatch** (`6.0 m–8.5 m` outer ring when 2+ allies already anchor the core).
  3. With the in-zone `Engage()` clamp, combat strafe targets during gunfights inside the zone are clamped inside the `11.5 m` radius so that bots never walk off the capture point mid-duel.
- For the task source audit, the full prompt/board origin for every task is tracked in [Docs/AI_Collaboration/figures/tasks_log.md](AI_Collaboration/figures/tasks_log.md).
- The tactical bot chat (`TacticalChatSystem.cs`) queues kill roasts, headshot reactions, bot-vs-bot banter, and `FLAG HQ` sector alerts with `1.0–2.4 s` human typing latency, and parses `[T]` player keywords (`flank`, `hold`, `push`, `flag`) directly into `BotDirective` orders.

---

## 6. How AI Agents Build Lead Rush II (`AGENT_COORDINATION.md`)

![How Claude, Gemini, Copilot, and Codex collaborate through AGENT_COORDINATION.md](Media/bot/ai-4agent-workflow.gif)

The full documented multi-agent engineering story, model quality ledger charts, and research spec index are in [`Docs/AI_Collaboration/README.md`](AI_Collaboration/README.md) and, in interactive form, in part 3 of **[Rendered LR2 Bot Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)).

---

## Primary References

- Fitts, P. M. (1954). *J. Experimental Psychology* 47(6). · MacKenzie, I. S. (1992). *HCI* 7(1).
- Flash, T. & Hogan, N. (1985). *J. Neuroscience* 5(7). · Meyer, D. E. et al. (1988). *Psychol. Rev.* 95(3).
- Harris, C. M. & Wolpert, D. M. (1998). *Nature* 394. · van Beers, R. J. et al. (2004). *J. Neurophysiol.* 91(2).
- Xenopoulos, P. & Silva, C. (2022). *ESTA: An Esports Trajectory and Action Dataset*, arXiv:2209.09861.
- Durst, D. B. et al. (2022/2024). *CSKnow: Learning Human-Like Movement and Aiming from Match Telemetry*.
- Listman, J. B. et al. (2021). *PLOS ONE* 16(12): high-volume Aim Lab motor kinematics.
- Schrum, J., Karpov, I. V. & Miikkulainen, R. (2012). *Believable Bots*, Springer.
