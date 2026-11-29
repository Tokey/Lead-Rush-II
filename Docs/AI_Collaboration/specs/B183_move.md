# B183 part B: movement, developer vs bots

Model: Claude Opus 5.5 (claude-opus-5-5), read-only analysis subagent, 2026-11-29.
Data: session 2, run bqnq (5 FFA matches, about 2.5 min each). Scripts are in the scratchpad (`b183/mv/s1.py` to `s8.py`), not in the repo. No raw rows are copied here.

## 0. Data notes and caveats

- **Ticks are about 50 Hz, not 60.** The median `match_time` step per participant is 0.020 s (5th to 95th percentile 0.018 to 0.028). All per-second rates below use 50 Hz.
- **Groups (alive=1 tick rows):** Human n=28,774 (1 player, all 5 matches, 9.6 alive-min). HumanLike n=18,883 (3 bots, m01 Deadsector, 6.3 alive-min). LlmEnhanced n=65,355 (3 bots x 3 matches: m02 TestRange, m04 Deadsector, m05 Foundry, 21.8 alive-min). DumbRobotic n=11,842 (3 bots, m03 Saltworks, 3.9 alive-min). There are no HumanFitted bots in this session (f0 in every match).
- **Ratings map by `queue_idx`, not by the label.** The label "MATCH 0N" is a blind shuffle. queue 1 = m01 HumanLike 68, m02 LLM 65, m03 Dumb 0, m04 LLM 68, m05 LLM 61. `Meta.scene` for m05 is LR2_Foundry, not Saltworks.
- **`lean` is always 0**, so lean is not logged or never used. `FIRST_SHOT_ON_TARGET.dist_m` is always 0. There is no `RELOAD_END` or `DEATH` event. Only the Mk18 was used in practice (99.5% of ticks).
- **Map confound:** each bot type played different maps (except HumanLike and LLM m04, both on Deadsector). Every result below is one session from one player. Treat effect sizes as directional.

## 1. Speed and state time shares

Speed (`speed`, alive, moving >0.3 m/s): the Human median is 3.34 m/s, and 75% of moving time sits at the 3.5 cap (full walk) or the 5.9 to 6.1 sprint band. LlmEnhanced median is 2.03 (crouch-walk and partial input), HumanLike 2.75, and DumbRobotic a constant 3.50.

Human `move_x` is digital (0 42%, -1 22%, +/-0.71 23%, +1 12%). Bot `move_x` is continuous (mostly near 0 or +/-0.85). That is an input-quantization tell.

Time share in % (`is_*` columns, idle = `speed`<0.3, slide = `is_crouching` and `speed`>4.5). "C" = `has_visible_enemy`=1.

| group | combat | n ticks | idle | sprint | crouch | ADS | firing | reloading | slide |
|---|---|---|---|---|---|---|---|---|---|
| Human | no | 17,425 | 19.8 | 19.0 | 1.0 | 23.0 | 18.9 | 14.1 | 0.2 |
| Human | C | 11,349 | 22.7 | 9.8 | 0.8 | 46.8 | 40.5 | 12.7 | 0.2 |
| HumanLike | no | 10,045 | 14.9 | 18.7 | 0.6 | 25.0 | 1.6 | 1.8 | 0 |
| HumanLike | C | 8,838 | 7.4 | 11.8 | 3.0 | 50.9 | 19.3 | 2.5 | 0 |
| LlmEnhanced | no | 38,929 | 35.5 | 7.9 | 26.3 | 40.0 | 4.2 | 2.3 | 0.2 |
| LlmEnhanced | C | 26,426 | 21.4 | 7.9 | 19.4 | 46.0 | 16.0 | 2.5 | 0.3 |
| DumbRobotic | no | 8,101 | 4.5 | 0.6 | 0 | 0 | 0.1 | 0.4 | 0 |
| DumbRobotic | C | 3,741 | 6.4 | 0.6 | 0 | 20.9 | 18.1 | 0 | 0 |

- Prone is 0 for everyone.
- **Human crouch is 0.9% of alive time,** all of it in m04 (3.8%). Most of it is slides: the median speed while crouched and moving is 3.1 m/s, against 1.2 for HumanLike and 1.95 for LLM. There are 7 bouts (0.73/min, median 0.88 s).
- **LLM bots crouch 23.6%,** in 129 bouts (5.9/min, median 1.06 s, max 15 s).
- **Jumps** (rising edge of `vel_y`>3): Human 2.6/alive-min (n=25, 36% with a visible enemy), HumanLike 1.75 (n=11), LLM 1.0 (n=22), Dumb 2.8 (n=11, probably Saltworks terrain).
- **Bouts.** Sprint: Human 8.8/min, median 0.81 s; HumanLike 10.8/min, median 0.68 s; LLM 6.0/min, median 0.64 s. ADS: Human 13.7/min, median 1.30 s; LLM 11.1/min, median 1.78 s, 90th percentile 5.2 s.
- The Human fires on 19% of ticks with no visible enemy, against 2 to 4% for bots. These are prefires or sprays at enemies outside the `has_visible_enemy` cone. About a third of the Human's burst starts have `has_visible_enemy`=0.

## 2. Strafing (ADAD) and shooting while moving

Strafe state = sign of `move_x` with a 0.3 deadzone. A reversal is L to R or R to L with less than 0.5 s of neutral in between.

| group | ADAD reversals/s in combat (n) | median gap between reversals, s (IQR) | strafe key held in combat | forward key held in combat | median strafe hold, s (n) | L/0/R state changes/s in combat |
|---|---|---|---|---|---|---|
| Human | 0.48 (108) | 0.72 (0.40-1.14) | 58% | 34% | 0.40 (197) | 1.59 |
| HumanLike | 0.48 (84) | 0.96 (0.57-1.43) | 59% | 70% | 0.48 (159) | 1.17 |
| LlmEnhanced | 0.32 (169) | 0.71 (0.47-1.32) | 53% | 55% | 0.44 (418) | 1.00 |
| DumbRobotic | 0.15 (11) | n/a | 18% | 81% | 0.15 (58) | 1.26 (jitter) |

Shots (`SHOT` events joined to the nearest tick; burst = a gap of more than 0.35 s between shots):

| group | shots n | median speed at shot (m/s) | stopped (<0.3) | moving >1 m/s | ADS at shot | bursts n | median shots/burst (`Recoil`) |
|---|---|---|---|---|---|---|---|
| Human | 1,853 | 0.57 | 42% | 42% | 94% | 134 | 13 (mean 13.8) |
| HumanLike | 549 | 1.72 | 7% | 82% | 85% | 117 | 3 (mean 4.9) |
| LlmEnhanced | 1,676 | 1.66 | 22% | 66% | 82% | 328 | 4 (mean 5.2) |
| DumbRobotic | 235 | 2.03 | 15% | 72% | 58% | 44 | 4 (mean 5.3) |

Median speed around a burst start, from -0.5 s to +0.3 s:

- Human: 3.38, 3.21, 2.83, 2.14, **1.79** (shot), 1.24, 0.63. The Human walks in at full speed, releases the key, and stops while spraying.
- HumanLike: 2.03 down to 1.79, flat.
- LLM: about 1.7 throughout.

The speed drops by more than 1 m/s in the 0.2 s before the first shot in 51% of Human bursts, against 11% for HumanLike and 9% for LLM. The Human's speed-at-shot Cohen's d against HumanLike is -0.73, against LLM -0.43, and against Dumb -0.69. In the 0.3 s before a burst, the Human released the strafe key in 30% of bursts (HumanLike 14%, LLM 10%) and tapped the opposite key in 11% (HumanLike 18%, LLM 13%). A true counter-strafe tap is rare. Mostly the player lets go of the key.

## 3. Peeks, exposure and reacting to damage

A visibility episode is a run of `has_visible_enemy`=1 lasting at least 0.1 s.

| group | episodes n | median exposure s (p90) | per alive-min | re-peek within 2 s | firing inside episode | mean speed inside episode |
|---|---|---|---|---|---|---|
| Human | 161 | 0.84 (3.5) | 16.8 | 53% | 36% | 2.40 |
| HumanLike | 97 | 1.16 (4.6) | 15.4 | 42% | 17% | 2.43 |
| LlmEnhanced | 282 | 1.18 (4.6) | 12.9 | 48% | 15% | 2.05 |
| DumbRobotic | 83 | 0.70 (1.7) | 21.0 | 46% | 15% | 2.75 |

Reaction to the first incoming `HIT` (the first hit after at least 1.5 s with none), measured 0.1 to 1.0 s afterwards:

| group | n | crouch | back-pedal ticks (`move_y`<-0.3) | new strafe direction | ADS dropped | fires within 1 s | median time to next own shot |
|---|---|---|---|---|---|---|---|
| Human | 33 | 0% | 7% | 73% | 30% | 85% | 0.06 s |
| HumanLike | 25 | 16% | 11% | 60% | 16% | 80% | 0.28 s |
| LlmEnhanced | 72 | 14% | 8% | 60% | 22% | 81% | 0.13 s |
| DumbRobotic | 9 | 0% | 15% | 44% | 11% | 67% | 0.18 s |

Low HP (`hp`<50) with an enemy visible:

| group | n ticks | back-pedal | firing | idle | sprint |
|---|---|---|---|---|---|
| Human | 1,076 | 1% | 55% | 9% | 0% |
| HumanLike | 843 | 25% | 14% | 13% | 4% |
| LlmEnhanced | 2,711 | 20% | 16% | 18% | 0% |

When hurt, the Human keeps shooting and changes strafe direction. He never crouches and does not back-pedal. The bots crouch or retreat.

## 4. Paths, idle, coverage, cover, distances, reloads

**Tortuosity** (path length over net displacement in 5 s windows with more than 3 m of path):

| group | windows n | median | IQR |
|---|---|---|---|
| Human | 79 | 1.46 | 1.20-2.24 |
| HumanLike | 43 | 1.24 | 1.06-1.44 |
| LlmEnhanced | 127 | 1.20 | 1.04-1.49 |
| DumbRobotic | 28 | 1.31 | n/a |

Bots walk straighter lines than the Human.

**Idle bouts** (`speed`<0.3, at least 0.2 s):

| group | bouts n | median s | p90 s | max s |
|---|---|---|---|---|
| Human | 127 | 0.64 | 1.73 | 3.0 |
| HumanLike | 30 | 0.37 | 3.4 | 6.9 |
| LlmEnhanced | 114 | 1.90 | 7.1 | 16.9 |
| DumbRobotic | 25 | 0.26 | n/a | 0.96 |

Long LLM freezes come from the `HoldPosition` goal and order (72% idle while in that goal, n=16,115).

**Coverage** (2 m cells visited per alive-min): about the same as the Human on m01 and m05. On m02 the LLM bots covered more (58 vs 44). On m04 they covered much less (46 vs 86). DumbRobotic covered 93 vs the Human's 68. There is no consistent tell here.

**Near cover** (`near_cover_dist`<2.5 m): Human 63% out of combat and 49% in combat. Bots: 59-67% out of combat and 52-54% in combat (Dumb 67%). The Human leaves cover slightly more during fights. The difference is small.

**Engagement distance** (`nearest_enemy_dist` at burst start; `KILL.dist_m`):

| group | burst-start median m (IQR, n) | kill median m (n) | `TARGET_ACQUIRED` median m |
|---|---|---|---|
| Human | 20.0 (12.9-25.7, 134) | 21.1 (55) | 22.0 |
| HumanLike | 13.3 (10.6-18.7, 117) | 14.2 (31) | 21.0 |
| LlmEnhanced | 15.8 (8.4-21.2, 328) | 12.9 (70) | 21.4 |
| DumbRobotic | 11.0 (5.8-16.2, 44) | 8.6 (22) | 15.0 |

Per match, the Human's burst-start median is 19-25 m on every map except Saltworks (10.8, the same as Dumb's 11.0). Bots acquire targets at the same range as the Human but then close in before shooting.

**ADS and range.** A logistic fit of `is_aiming` against distance at burst start puts the 50% point at 6.7 m for the Human (slope 0.47/m, n=134), 5.9 m for HumanLike, 3.2 m for LLM, and a hard step at 12.0 m for Dumb (that 12 m step is the code's threshold). The Human aims down sights at 26% of shots at 0-5 m, 77% at 5-9 m, and 96% or more beyond 9 m.

The bigger tell is when ADS starts. **`ADS_IN` comes a median 0.15 s before the Human's burst** (IQR 0.08-0.22, n=117). For HumanLike it is 0.86 s and for LLM 0.82 s. With an enemy visible and not firing, the Human is in ADS on 18% of ticks; HumanLike 43%, LLM 40%.

**Reloads** (`RELOAD_START`, with the tick 60 ms earlier):

| group | n | per alive-min | median ammo_mag (of 31) | empty | median s since own last shot | enemy visible |
|---|---|---|---|---|---|---|
| Human | 66 | 6.9 | 6.5 (voluntary median 12, n=42) | 36% | 0.17 | 38% |
| HumanLike | 8 | 1.3 | 3.5 | 0% | 1.36 | 62% |
| LlmEnhanced | 30 | 1.4 | 9 | 0% | 1.51 | 37% |
| DumbRobotic | 1 | 0.25 | 9 | 0 | 1.52 | 0 |

- Of the Human's voluntary reloads, 64% happened with 10 or more rounds left. The ammo_mag quartiles over all Human reloads are 0, 6.5 and 14; the 90th percentile is 17.5.
- **Everyone keeps moving while reloading:** Human median 3.35 m/s with 85% of reload ticks above 1 m/s; HumanLike 3.48; LLM 2.0. Nobody sprints while reloading (0% in all groups).
- The Human reloads straight after a spray, about 0.2 s after the last shot. Bots wait about 1.5 s, which is the `TimeSinceSeen>1.5` gate in BotController.

## 5. Bot goals and orders vs what the Human does

`bot_goal` time share (alive):

| goal | HumanLike | LlmEnhanced | DumbRobotic |
|---|---|---|---|
| Engage | 34% | 24% | 12% |
| Investigate | 27% | 10% | - |
| Patrol | 28% | 12% | 48% |
| HoldPosition | - | 25% | - |
| Hunt | 6% | 4% | 37% |
| MoveTo | - | 10% | - |
| Flank | - | 9% | - |
| Retreat | 3% | 4% | - |

LLM `bot_order`: none 48%, HoldPosition 31%, MoveTo 12%, Flank 9%, Retreat 1%. How each LLM order plays out (n ticks):

| LLM order | idle | crouch | mean speed | n |
|---|---|---|---|---|
| HoldPosition | 63% | 26% | 0.67 m/s | 19,985 |
| MoveTo | 31% | 69% | n/a | 7,860 |
| Flank | n/a | 63% | 1.8 m/s | 5,853 |

MoveTo and Flank are mostly done crouched. Investigate is 28-39% idle.

The Human has no goal label, so compare by situation instead:

- **No enemy visible:** the Human is idle 20% of ticks, sprints 20%, and walks at full speed the rest. That is closest to HumanLike Patrol/Investigate and unlike LLM HoldPosition (63-72% idle) or MoveTo (crouched).
- **Enemy visible:** idle 23% (short stops to shoot), firing 40%, forward key held only 34%. Bots in Engage push forward (forward key held 55-70%) and close to 13-16 m.

Per-match bot tells against ratings (bots only):

| match | idle | crouch | sprint | mean speed | speed at shot | rating |
|---|---|---|---|---|---|---|
| m01 HumanLike | 11% | 2% | 16% | 2.55 | n/a | 68 |
| m02 LLM | 23% | 41% | 11% | 1.97 | n/a | 65 |
| m03 Dumb | 5% | 0 | 0.6% | 2.95 | 2.03 | 0 |
| m04 LLM | 30% | 28% | 6% | 1.65 | n/a | 68 |
| m05 LLM | 37% | 0.6% | 7% | 1.59 | n/a | 61 |

- The lowest LLM rating (m05) has the most idle time (37%, idle bouts up to 16.9 s) and the slowest movement, even though it barely crouched. This is only 3 points, so it is a hint that long freezes hurt the rating more than crouching does, not evidence.
- The 0 rating goes with DumbRobotic: almost no strafing (82% of combat ticks with no strafe key), 0.6% sprint, a constant 3.5 m/s walk, and ADS switched exactly at 12 m.

## 6. Cross-check against Tools/analyze_experiment_session.py

1. **strafeSwitchHz is wrong in two ways.**
   - It assumes 20 Hz ticks (`len/20.0`); the logs are about 50 Hz.
   - It only counts a flip when two consecutive ticks have opposite signs above 0.35. Human keyboard input passes through 0, so almost nothing counts: 17 flips, giving 0.012 Hz, which the clip turns into 0.35.
   - It also runs over all alive time with actors and matches concatenated.
2. **crouchDuty** averages all ticks including dead ones (Human 0.0072 against 0.0087 alive-only). That is a minor error.
3. **burstMean = mean(shot_idx) x 1.5** gives 14.7 for the Human against a real per-burst mean of 13.8 (median 13). For bots it gives 7.5-8.3 against a real 4.9-5.3, so it is biased upward wherever bursts are short. `shot_idx` starts at 1.
4. **adsRangeMeters, preferredRangeMeters, burstPauseSec and reloadAmmoFrac are hard-coded constants,** not fitted values.
5. **preferredRangeMeters and crouchDuty are not read anywhere in Assets/LR2/Runtime.** Fitting them changes nothing until BotController uses them.

## 7. Fitted movement parameters (Human, this session)

| param | current | fitted | source / n |
|---|---|---|---|
| strafeSwitchHz | 1.25 | 2.4 decision/s (with a 58% chance of picking a direction) | 1.59 debounced L/0/R changes per combat-second; combat state share 0 / L / R = 42 / 36 / 23%; strafe hold median 0.40 s, n=197 |
| crouchDuty | 0.16 | 0.01 | `is_crouching` alive, n=28,774; almost all slides |
| adsRangeMeters | 9.0 | 6.7 | logistic fit on burst starts, n=134 |
| preferredRangeMeters | 18 | 20 | burst-start median 20.0 (n=134), kills 21.1 (n=55) |
| reloadAmmoFrac | 0.35 | 0.45 (range 0.39-0.56) | voluntary reload ammo median 12/31, 75th percentile 14, 90th 17.5 (n=42) |
| burstMean (cross-check for part A) | 4.5 | 13.8 shots (median 13) | `Recoil` bursts n=134 |

New parameters the movement model would need, all from the Human data:

| new param | value | source |
|---|---|---|
| stopToShootProb | 0.5 | share of bursts with a >1 m/s speed drop in the 0.2 s before the shot |
| keyReleaseLeadSec | 0.2-0.3 | Human speed starts falling about 0.3 s before the shot |
| adsLeadSec | lognormal, median 0.15 (IQR 0.08-0.22) | `ADS_IN` before burst |
| adsHoldIdleProb | 0.18 | ADS while visible and not firing |
| postBurstReloadDelaySec | median 0.17 (IQR 0.10-0.40) | time since own last shot at reload start |
| reloadWhileVisibleProb | 0.38 | enemy visible at reload start |
| idleBoutSec | lognormal, median 0.64, p90 1.7, cap about 3 | idle bouts n=127 |
| walkSpeedFrac | 1.0 | Human walks at full input almost all the time |
| sprintShareNoCombat | 0.19 | sprint ticks out of combat, n=17,425 |
| inputQuantize | move axes in {0, +/-0.71, +/-1} | Human `move_x` values |
| slideRatePerMin | about 0.6 | rising edges of crouch with speed >4.5 |
| jumpRatePerMin | about 2.6, 36% in fights | rising edges of `vel_y`>3, n=25 |
| hurtCrouchProb | 0 | crouch after first incoming hit, n=33 |
| hurtStrafeFlipProb | 0.73 | new strafe direction after first incoming hit, n=33 |
| lowHpBackpedalShare | about 0.01 | back-pedal ticks at hp<50 with an enemy visible |
| forwardHeldInCombat | 0.34 | forward key held during combat |
| exposureMedianSec | 0.84 | visibility episodes, n=161 |
| repeekWithin2s | 0.53 | visibility episodes, n=161 |

## 8. Recommended bot changes, gameplay ideas, missing logs

**Bot changes, in priority order:**

1. **Stop to shoot.** In about half of bursts, release the move input 0.2-0.3 s before the first shot and let speed decay to below 1 m/s during the spray. Resume the strafe after the burst.
2. **ADS just in time.** Go into ADS about 0.15 s before firing; do not hold ADS when merely seeing an enemy (18%). Gate ADS by distance, with a 50% point at 6.7 m.
3. **Cap idle bouts at about 3 s** (lognormal, median 0.64 s). HoldPosition should become small shuffles and re-peeks rather than standing still.
4. **Drop crouch to about 1%** and use it only as a sprint-slide. Do not crouch during MoveTo or Flank, and never crouch when hit.
5. **Reload right after a spray** (0.1-0.4 s after the last shot) if the mag is below about 45%, even with an enemy visible 38% of the time. Keep walking at full speed while reloading.
6. **Hold range at about 20 m.** Stop pushing forward in Engage (forward key 34% vs bots 55-70%).
7. **Low HP: keep firing and flip strafe direction instead of back-pedalling.**
8. **Move like a keyboard:** quantize move input to {0, +/-0.71, +/-1} at full walk speed, sprint about 19% of non-combat time, and add some path wiggle (tortuosity 1.46 vs 1.2).
9. **DumbRobotic** is the control condition. Leave it as it is.

**Gameplay ideas:**

- Since the developer stops to shoot, movement inaccuracy (the spread penalty for firing while moving) probably matters for feel. Check the Mk18 moving-spread value.
- Reloads are frequent (6.9/min), so a faster tactical-reload animation or a reload cancel could pay off.
- Engagements at about 20 m mean sightlines of 15-30 m deserve attention in map design.

**Missing data:**

- `lean` is always 0.
- `FIRST_SHOT_ON_TARGET.dist_m` is always 0.
- There is no `RELOAD_END`, `DEATH` or reload-cancel event.
- There is no grounded / jump / slide flag; `vel_y` is a terrain-confounded proxy.
- There is no damage-taken direction or attacker id in Ticks.
- There is no raw key state (W/A/S/D) separate from `move_x` after smoothing.
- `Meta.sampleHz` says 60, but the real rate is about 50.
- `has_visible_enemy` misses targets the Human sprays at: a third of his bursts start with it at 0.
- There is no `bot_peek_style` or target id column.
