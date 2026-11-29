# B183 part A: aiming, developer vs bots

Model: Claude Opus 5.5 (claude-opus-5-5), read-only analysis, 2026-11-29.
Session 2_bqnq (one session, 5 FFA matches of 112-172 s, developer = participant 1, `is_human=1`). Scripts live in the session scratchpad (not in the repo); no raw rows are copied here.

## 0. Data notes

- Groups: Human (developer, 5 matches), HumanLike (m01 Deadsector, 3 bots), DumbRobotic (m03 Saltworks, 3 bots), LlmEnhanced (m02 TestRange AvatarPilot, m04 Deadsector TacticalMicro, m05 Foundry Commander; 3 bots each). No HumanFitted bots ran, so `HumanBehaviorProfile` values were not exercised in this session; HumanLike/LLM bots aim with `BotDifficulty` values.
- Ratings join on `conditionTag` + `label` in Meta (the folder number is play order, the rating's `match_idx` is the label number): m01 HumanLike = 68, m02 LLM = 65, m03 Dumb = 0, m04 LLM = 68, m05 LLM = 61. m05 is on LR2_Foundry, not one of the three maps the brief lists.
- Ticks are not 60 Hz: per-actor `match_time` step median 0.020 s, mean 0.0212 s (about 47 Hz), p99 0.032 s (n = 146k steps). Any "per tick" rate below is converted with the real dt.
- Sign check (alive ticks, all groups): `raw_look_dx` equals the yaw step exactly (slope 1.000), `+dx` = turn right. The pitch step equals `raw_look_dy + recoil_dy` (r = 0.999-1.000) with the SAME sign, and `pitch` grows downward (ExperimentTelemetryRecorder line 425; recoil kicks log negative). So `+raw_look_dy` is a DOWNWARD look step, which contradicts Docs/Research/DATA_COLUMNS.md line 83 ("+dy = upward"); the doc should be fixed. With `err_yaw > 0` = right of the chest and `err_pitch > 0` = above the chest (err is measured to `ChestPosition`, not the head), a step is "toward the target" when `raw_look_dx * err_yaw < 0` and `raw_look_dy * err_pitch > 0`.
- Alive-row counts used below: Human 28.8k, HumanLike 18.9k, Dumb 11.8k, LLM 65.4k ticks.

## 1. Reaction latency to a newly visible enemy

Event: `has_visible_enemy` goes 0 -> 1 after at least 0.5 s unseen, while alive. Latency = time to the first two consecutive ticks whose look step (`raw_look_dx/dy`) is faster than 30 deg/s and points toward the enemy (cosine with `(-err_yaw, +err_pitch)` > 0.5, see the sign note), within 1.5 s. "Clean" onsets also need: start error `err_total_deg` > 5 deg, look speed < 15 deg/s in the 3 ticks before onset (so an already-running turn is not counted as a reaction), and the enemy visible for at least 0.25 s.

| group | onsets (all) | clean | reacted in 1.5 s | median s | p10 / p90 s | lognormal mu / sigma |
|---|---|---|---|---|---|---|
| Human | 137 | 30 | 24 | 0.42 | 0.13 / 0.90 | -1.00 / 0.83 |
| HumanLike | 85 | 36 | 26 | 0.29 | 0.08 / 0.97 | -1.25 / 1.03 |
| LlmEnhanced | 215 | 106 | 74 | 0.28 | 0.05 / 0.93 | -1.38 / 1.17 |
| DumbRobotic | 65 | 26 | 17 | 0.73 | 0.27 / 1.29 | -0.44 / 0.69 |

- Bots react about 0.13-0.15 s faster than the developer at the median; KS tests are not significant at these n (Human vs HumanLike p = 0.57, vs LLM p = 0.13). 27 % of LLM clean reactions start in under 0.12 s, which is faster than a visual reaction can be (Human 17 %, probably moves that happened to point the right way).
- The developer is already moving the mouse when an enemy appears: median look speed in the 3 ticks before onset is 26 deg/s (Human) vs 11 (HumanLike), 7 (LLM), 7 (Dumb). Only 30 of 137 human onsets were "quiet" enough to time cleanly. Bots sit still and then snap; the developer is mid-scan. This is a tell in itself (see section 4).
- `Flicks.reaction_latency_s` on `is_combat=1` flicks is not a clean reaction measure: it is capped at 3.0 s and its median is 0.56-0.59 s for every group except Dumb (0.34 s) (n = 121 Human, 115 HumanLike, 316 LLM, 45 Dumb), so it is time since target acquisition to the flick, not the first movement.
- Fit for the bot: `reactMu = -1.0` (median 0.37 s, close to the current -0.95) but `reactSigma` should be wider than 0.28: the human estimate is 0.83 with n = 24 and detection noise. Suggest 0.45 as a cautious step, and clamp at 0.15 s (no faster), since the sub-0.12 s LLM reactions read as robotic.

## 2. Flick kinematics (Flicks_*.csv, `is_combat = 1`)

W = angular width of a chest, `2*atan(0.34 m / nearest_enemy_dist)` from the tick nearest each flick's `end_t` (median W: Human 2.1 deg, HumanLike 2.5, LLM 2.4, Dumb 3.6). D = `start_ang_deg`. ID = log2(D/W + 1). Sample: combat flicks Human 126, HumanLike 115, LLM 323, Dumb 54 (non-combat looks: 299 / 172 / 413 / 156). Duration is quantised by the ~47 Hz ticks (about 0.02 s steps), so fits are rough.

| measure (combat flicks) | Human | HumanLike | LLM | Dumb |
|---|---|---|---|---|
| amplitude median (deg) | 20.3 | 33.0 | 38.1 | 34.2 |
| duration median (s) | 0.169 | 0.223 | 0.239 | 0.288 |
| Fitts a / b (s, s/bit), r2 | 0.006 / 0.056, 0.42 | -0.036 / 0.082, 0.56 | 0.003 / 0.074, 0.52 | -0.049 / 0.114, 0.37 |
| peak vel = k * A^p (deg/s) | 51 A^0.52 | 57 A^0.41 | 56 A^0.43 | 263 A^0.06 |
| time_to_peak_frac mean (sd) | 0.347 (0.226) | 0.277 (0.151) | 0.293 (0.166) | 0.319 (0.259) |
| moment-matched Beta(a, b) | 1.20, 2.25 | 2.14, 5.59 | 1.90, 4.59 | 0.71, 1.53 |
| straightness median (p10) | 0.875 (0.739) | 0.910 (0.726) | 0.921 (0.731) | 0.571 (0.229) |
| share that halves the error | 0.35 (44) | 0.57 (66) | 0.54 (174) | 0.65 (35) |
| final error / amplitude, error-halving flicks | 0.23 | 0.105 | 0.12 | 0.084 |
| overshoot > 0.5 deg: rate, median size | 0.34, 7.5 deg (31 % of A) | 0.34, 3.0 deg (16 %) | 0.33, 8.7 deg (26 %) | 0.46, 4.9 deg (11 %) |
| corrective follow-up (next flick < 0.25 s, < 50 % amplitude), flicks > 10 deg | 0.13 (n 101) | 0.05 (99) | 0.09 (290) | 0.02 (47) |

Effect sizes, bot minus Human (Cohen d, KS p): time_to_peak_frac HumanLike -0.36 (p 7e-7), LLM -0.29 (p 7e-8); duration +0.51 / +0.56; amplitude +0.39 / +0.50; straightness +0.22 / +0.23 (LLM p 4e-4); Dumb straightness -1.70 (p 5e-11).

Reading:
- Human flicks are smaller (better pre-aim, section 4) and shorter. Movement time at the median ID of about 4 bits is near 0.23 s for all humanlike groups, so the existing profile (0.065 + 0.042 * ID = 0.23 s at ID 4) is close in level; the human slope is shallower than the bots' observed slope.
- The clearest flick tell is the velocity profile: bots peak early and very consistently (Beta about (2, 5)); the developer's peak is later on average and far more variable (Beta about (1.2, 2.3)). The current profile default Beta(2.0, 3.3) is closer to the human than what the HumanLike bots actually show, which suggests the HumanLike path (`HumanProfile(u)`) is more skewed than intended.
- The developer's primary movement lands less accurately (23 % of the distance left over vs 10-12 %) and is followed by a quick correction more often (13 % vs 5 %). Bots land "too well" and then track. To copy: increase the primary-movement endpoint spread (`sigmaAlongFactor` about 0.10-0.12 instead of 0.045, mostly as undershoot) and add a corrective submovement 0.1-0.25 s later.
- Bots also flick more often from far off target (amplitude +60 to +90 %), which is a placement problem, not a motor one.
- Cross-check with Tools/analyze_experiment_session.py: its Fitts fit uses a constant W = 1.5 deg and all flicks (combat and casual mixed), giving a = -0.147, b = 0.088 for the Human here; the negative intercept would be clamped away by its own guard (`0.01 < intercept`), so it silently keeps the defaults. Its overshoot rate counts `overshoot_deg > 1.5` on all flicks, but casual looks always log 0 overshoot, so it is diluted by the casual share (about 70 % of human flicks).

## 3. Tracking

Tracking ticks: alive, `has_visible_enemy = 1`, `err_total_deg < 12`, `is_flicking = 0`. Target bearing = `yaw - err_yaw_deg`. Segments of at least 0.6 s with a moving bearing were resampled to 100 Hz; lag = shift (0-0.4 s) that maximises the correlation of crosshair yaw velocity with target-bearing velocity; gain = slope at that lag.

| group | segments (s) | lag median (IQR) s | velocity corr median | gain median | err_total median at abs(enemy_vel_lat) 0-0.5 / 0.5-1.5 / 1.5-3 / >3 m/s |
|---|---|---|---|---|---|
| Human | 19 (32 s) | 0.21 (0.12-0.25), n 13 | 0.46 | 0.98 | 1.53 / 1.67 / 2.33 / 3.64 (n 1067/1856/1645/275 ticks) |
| HumanLike | 25 (47 s) | 0.16 (0.13-0.20) | 0.93 | 0.88 | 1.95 / 1.76 / 2.24 / 2.77 (746/1116/1317/373) |
| LLM | 45 (72 s) | 0.16 (0.13-0.24) | 0.91 | 0.94 | 1.94 / 1.95 / 2.30 / 2.84 (1904/2339/3428/959) |
| Dumb | 2 (2 s) | too few | - | - | 1.73 / 1.76 / 3.31 / 2.37 |

- Strong tell: bot crosshair velocity copies the target's bearing velocity almost perfectly (r about 0.92); the developer's is r = 0.46. The human tracks in bursts of corrections with noise between them; the bots run a smooth closed-loop spring (`w*w*err - 2*zeta*w*vel` in BotController) with a fixed 0.125 s perceived-velocity filter.
- The human lag is longer (0.21 vs 0.16 s) and the human error grows faster with lateral speed (x2.4 from slowest to fastest bin vs x1.4-1.5 for the bots). Bots are better than the developer at tracking fast strafers and worse at holding a still target.
- Suggested bot change: replace part of the continuous spring with intermittent corrections (a correction every 0.15-0.25 s, each about 0.8-1.0 of the error seen one lag ago), raise the perceived-velocity lag from 0.125 s to about 0.2 s, and make error grow with target angular speed. Target metric: crosshair/target velocity correlation about 0.5, lag about 0.2 s.
- Data problem: `enemy_vel_lat` does not correlate with the change of target bearing in any group (r = 0.01-0.05), so either its sign/frame is not the screen plane or own movement dominates. The error-vs-speed table above uses it only as an unsigned speed.

## 4. Crosshair placement

At every `has_visible_enemy` 0 -> 1 tick while alive (onsets: Human 177, HumanLike 106, LLM 295, Dumb 84). Errors are to the enemy chest; `err_pitch > 0` = above the chest.

| group | err_total median (deg) | share < 5 / < 15 / < 45 deg | err_pitch median (IQR), all onsets | err_pitch mean (sd), onsets with err_total < 20 (n) | distance median (m) |
|---|---|---|---|---|---|
| Human | 20.3 | 0.20 / 0.41 / 0.67 | -1.75 (-4.0..-0.1) | -1.78 (3.70), n 88 | 22.0 |
| HumanLike | 43.0 | 0.07 / 0.26 / 0.53 | +0.79 (0.2..1.6) | +1.48 (2.03), n 33 | 20.4 |
| LLM | 37.4 | 0.11 / 0.29 / 0.55 | +0.80 (-0.1..2.0) | +1.76 (2.23), n 101 | 21.2 |
| Dumb | 32.7 | 0.08 / 0.24 / 0.65 | -1.35 (-7.0..1.3) | -1.04 (4.48), n 31 | 15.3 |

Effect sizes vs Human: log err_total d = +0.45 (HumanLike, KS p 0.001), +0.33 (LLM, p 0.0008); abs err_pitch d = -0.51 (HumanLike, p 4e-9), -0.39 (LLM, p 5e-6). The `TARGET_ACQUIRED` event `err_deg` agrees: median 23.1 deg Human (n 215) vs 38.7 HumanLike (139), 42.5 LLM (377), 33.7 Dumb (102).

Off-combat view pitch (alive, no visible enemy; pitch grows downward):

| group | ticks | pitch median / mean / sd (deg) | p5..p95 | share of ticks with look speed > 5 deg/s | look speed p90 (deg/s) |
|---|---|---|---|---|---|
| Human | 17.4k | 3.2 / 4.2 / 4.2 | 0.0..12.3 | 0.52 | 116 |
| HumanLike | 10.0k | 0.7 / 0.6 / 1.1 | -0.7..2.3 | 0.65 | 179 |
| LLM | 38.9k | 0.7 / 0.7 / 1.4 | -0.8..2.2 | 0.48 | 131 |
| Dumb | 8.1k | 1.7 / 5.4 / 8.6 | 0.4..28.0 | 0.51 | 273 |

Reading:
- The developer pre-aims far better in yaw (enemy appears half as far from the crosshair; 20 % of contacts start within 5 deg vs 7-11 %), which is why his flicks are smaller (section 2). Bots look where they walk; the developer looks where enemies come from.
- In pitch the developer sits slightly low (about 1.5-2 deg under the chest, looks about 3 deg down on average) and his pitch varies (sd 4.2 deg); HumanLike/LLM bots hold an almost fixed pitch (sd 1.1-1.4 deg) that sits about 1 deg above the chest. A near-constant pitch line is an easy tell for an observer and in the data (sd ratio about 3-4x).
- Suggested bot change: off-combat aim at the likely enemy entry point (door, corner, lane end, last-known enemy position) instead of the walk direction; pick an aim height drawn per bot from N(1.5 deg below the expected enemy chest, sd 2 deg), and let pitch wander with terrain/stairs (target off-combat pitch sd about 4 deg, mean 3 deg down).

## 5. Recoil control, bursts, first shot

Recoil_*.csv shots: Human 1853, HumanLike 549, LLM 1676, Dumb 235. `net_pitch_drift = recoil_kick_pitch + raw_pulldown_pitch`; kicks log negative (up), so a positive `raw_pulldown_pitch` opposes the kick. Gain per burst = `-sum(raw_pulldown_pitch) / sum(recoil_kick_pitch)` over shots 2..n, bursts of 3+ shots.

| group | ADS bursts n | gain median (IQR), pooled | net drift per shot (deg) | abs yaw_weave median | hit share | hip bursts n, pooled gain |
|---|---|---|---|---|---|---|
| Human | 115 | 0.86 (0.59-1.07), 0.88 | -0.043 | 0.42 | 0.14 | 10, 1.04 |
| HumanLike | 51 | 0.77 (0.43-1.04), 0.83 | -0.050 | 1.03 | 0.29 | 9, 0.99 |
| LLM | 173 | 0.69 (0.34-1.03), 0.84 | -0.051 | 0.98 | 0.19 | 33, 0.69 |
| Dumb | 15 | 0.95 (0.76-1.05), 0.96 | -0.017 | 0.39 | 0.23 | 20, 1.20 |

Lag (Ticks, firing runs of 8+ ticks plus 0.15 s after, 100 Hz resampled; cross-correlation of kick velocity `-recoil_dy` with pull velocity `raw_look_dy`, lag 0-0.3 s):

| group | runs | lag median (IQR) s | mean cross-corr peak (at lag) |
|---|---|---|---|
| Human | 138 (102 with peak > 0.2) | 0.14 (0.07-0.22) | 0.08 (0.11 s) |
| HumanLike | 86 (83) | 0.13 (0.07-0.18) | 0.47 (0.14 s) |
| LLM | 267 (250) | 0.14 (0.06-0.18) | 0.38 (0.13 s) |
| Dumb | 42 (33) | 0.05 (0.01-0.18) | 0.26 (0.02 s) |

Bursts and pauses (burst = `burst_id`; pauses = gaps of 0.2-3 s between SHOT events of one actor; fire interval 0.090 s for all):

| group | bursts | shots per burst mean / median | single shots | 10+ shots | ADS / hip mean | pause median (IQR) s, n |
|---|---|---|---|---|---|---|
| Human | 134 | 13.8 / 13 | 1 % | 66 % | 14.4 / 9.7 | 0.83 (0.24-2.11), 72 |
| HumanLike | 112 | 4.9 / 3 | 26 % | 12 % | 5.5 / 3.0 | 0.36 (0.28-0.67), 122 |
| LLM | 323 | 5.2 / 4 | 19 % | 15 % | 5.5 / 4.0 | 0.34 (0.27-0.69), 367 |
| Dumb | 44 | 5.3 / 4 | 11 % | 7 % | 7.4 / 3.8 | 0.21 (0.21-0.26), 40 |

First shot after the crosshair reaches the enemy (onset while not firing; "reach" = `err_total_deg` below max(1.5 deg, chest half-width); enemy still visible, within 3 s):

| group | onsets | fired within 3 s | reach -> first shot median (IQR) s, n | fired before reaching | err at first shot median | onset -> shot median s |
|---|---|---|---|---|---|---|
| Human | 144 | 53 % | 0.147 (0.08-0.35), 37 | 39 | 2.29 deg | 0.60 |
| HumanLike | 103 | 46 % | 0.026 (0.00-0.13), 24 | 23 | 1.91 | 0.45 |
| LLM | 274 | 45 % | 0.069 (0.02-0.24), 52 | 72 | 2.03 | 0.50 |
| Dumb | 84 | 44 % | 0.200 (0.16-0.25), 23 | 14 | 1.68 | 0.49 |

Reading:
- Recoil gain is already about right (pooled ADS 0.83-0.84 bots vs 0.88 human; current profile `recoilCompGain` 0.78 is a touch low, 0.86 fits). The lag of the human pull is about 0.14 s, longer than the profile's `recoilLagSec` 0.095.
- How the pull is done differs: bot pull velocity follows each kick (cross-corr 0.38-0.47); the developer's does not (0.08): he pulls down steadily through the spray (open-loop) and fixes the result, rather than answering each shot. Bot change: after `recoilLagSec`, apply a constant downward pull rate of gain x (expected kick per second for this weapon), with slow 1-3 Hz wander, instead of shot-by-shot correction.
- Burst length is the single largest aim-side tell in this session: the developer holds the trigger for about 14 shots (66 % of bursts are 10+), bots fire 3-5 shot taps with short 0.35 s pauses. Pauses between human bursts are longer and much more variable (0.83 s median, IQR 0.24-2.1 s). Fit: `burstMean` about 13 (ADS 14, hip 10), `burstPauseSec` median 0.8 s drawn lognormal (sigma about 0.9). This may partly reflect the developer's habit with the Mk18 in short FFA rounds; one session.
- Bots fire too quickly once on target (HumanLike 0.03 s, LLM 0.07 s) and Dumb uses a near-fixed 0.2 s. The developer waits about 0.15 s (wide spread). Add a lognormal trigger delay after reach (median 0.15 s, sigma about 0.7) and allow pre-firing before arrival at the observed rate (39/144 onsets = 27 % for the human vs 22 % HumanLike, 26 % LLM).
- Bots yaw-weave twice as much per shot in ADS (about 1.0 deg vs 0.42), because their tracking spring keeps chasing while firing; the developer keeps yaw steadier during a spray.
- Cross-check with the analyzer: its `burstMean = mean(shot_idx) * 1.5` gives 14.7 for the human (true mean 13.8) but 8.3 for HumanLike (true 4.9), so the formula only works by luck for long bursts. Its gain uses `abs(raw_pulldown)/abs(kick)` per shot, which counts pulling the wrong way as compensation. Its `burstPauseSec`, `recoilLagSec` and `adsRangeMeters` are constants, not fits. Its reaction fit uses `FIRST_SHOT_ON_TARGET` time (acquire to first shot: median 0.35 s Human, n 122), which is not a reaction latency.

## 6. ADS vs distance, firing while moving (aim side)

P(`is_aiming`) on firing ticks (`is_firing = 1`, alive) by `nearest_enemy_dist`:

| group | firing ticks < 30 m | 0-3 m | 3-6 m | 6-8 m | 8-10 m | 10-12 m | 12-15 m | all ranges >= 10 m |
|---|---|---|---|---|---|---|---|---|
| Human | 6184 | 0.12 (89) | 0.46 (433) | 0.82 (315) | 0.93 (190) | 0.94 (156) | 0.94 (431) | about 0.93 |
| HumanLike | 1712 | 0.00 (16) | 0.00 (130) | 0.24 (104) | 0.69 (55) | 0.99 (225) | 1.00 (532) | 0.96-1.0 |
| LLM | 5271 | 0.10 (203) | 0.30 (694) | 0.58 (544) | 0.74 (403) | 0.99 (333) | 1.00 (613) | 0.86-1.0 |
| Dumb | 564 | 0.00 | 0.00 | 0.00 | 0.00 | 0.05 | 1.00 | - |

- The developer's ADS switch is soft and early: 50 % at about 4.5 m, 80 % by 7 m, then a ceiling of about 94 % (6 % of long-range fire is from the hip). HumanLike bots are a step function at the profile's 9 m (`adsMinDist` default 9) and never hip-fire past 10 m; Dumb steps at 12 m. A logistic with a ceiling fits the human: P(ADS) = 0.94 / (1 + exp(-0.6 * (d - 4.5))).
- Visible-enemy ticks without firing: human ADS share rises slowly with range (0.12 at < 5 m, 0.37-0.53 at 5-30 m, 0.73 beyond 45 m; n = 11.3k ticks), so he raises the sight mainly to shoot.
- Firing while moving: the developer mostly stops to shoot. Firing ticks: median speed 0.59 m/s, 58 % of firing ticks at <= 1 m/s; while an enemy is visible but he is not firing his median speed is 3.3 m/s. Bots keep walking while firing: median 1.72 (HumanLike), 1.66 (LLM), 2.03 (Dumb) m/s, only 20-33 % stopped (n firing ticks 7880 / 1866 / 5856 / 688). Human ADS share while firing is 0.95 stopped vs 0.83 moving; HumanLike shows the reverse (0.67 stopped, 0.90 moving).
- Bot change: on deciding to fire, decelerate to under 1 m/s within about 0.15 s for most bursts (about 60 %), strafe-fire only on the rest; stop sprint/move first and then raise the sight.

## 7. Mouse micro-movement while holding on a target

Hold ticks: alive, enemy visible, `err_total_deg < 5`, `is_flicking = 0` (firing allowed; `raw_look_*` excludes recoil). Ticks: Human 4686, HumanLike 3262, LLM 8762, Dumb 1337. Spectra from hold runs of at least 0.5 s (Human 60 runs / 81 s, HumanLike 41 / 59 s, LLM 117 / 145 s, Dumb 26 / 20 s), look integrated from `raw_look_dx/dy`, resampled to 48 Hz, linearly detrended; Welch PSD of yaw velocity. With ~47 Hz ticks, anything above about 20 Hz is invisible, so true 8-12 Hz tremor is only partly resolved.

| group | ticks with exactly zero look input (hold / all alive) | pitch-only zero | abs yaw vel median, p90 (deg/s) | abs pitch vel median, p90 | detrended yaw / pitch rms (deg) | yaw-vel power < 3 / 3-8 / >= 8 Hz |
|---|---|---|---|---|---|---|
| Human | 0.30 / 0.35 | 0.49 | 2.5, 21.1 | 1.8, 10.1 | 0.84 / 0.39 | 0.44 / 0.34 / 0.22 |
| HumanLike | 0.00 / 0.03 | 0.01 | 8.4, 21.9 | 2.3, 5.8 | 0.94 / 0.24 | 0.89 / 0.10 / 0.01 |
| LLM | 0.00 / 0.03 | 0.00 | 6.5, 21.7 | 2.0, 6.6 | 0.57 / 0.23 | 0.87 / 0.11 / 0.01 |
| Dumb | 0.00 / 0.00 | 0.00 | 2.6, 12.9 | 3.7, 16.6 | 0.26 / 0.26 | 0.44 / 0.24 / 0.32 |

- Strongest single tell in the data: a third of the developer's ticks have no mouse input at all (the hand is still; still runs median 3 ticks = about 60 ms, p90 12 ticks = about 250 ms, n = 1997 runs). Bots are never exactly still, because the tracking spring and the sine "signal-dependent noise" run every frame.
- The human's motion is "stop-go": still periods broken by short, jerky corrections, so his velocity spectrum is broadband (56 % of power above 3 Hz). The HumanLike/LLM bots' motion is smooth and slow (87-89 % below 3 Hz), from the `sin(_sdnPhase * 1.37)` / `cos(* 1.71)` wobble in BotController. Human pitch wander is larger (0.39 vs 0.23 deg rms); yaw wander is similar.
- Bot change: (a) dead zone: when the needed correction is below about 0.3-0.5 deg, output exactly zero look for a lognormal hold (median 60 ms, p90 250 ms); (b) replace the two-sine wobble with sparse correction impulses (Poisson, about 4-6 per second while holding, each 0.2-1 deg, 30-60 ms long) plus a small 8-12 Hz tremor, about 0.05 deg; (c) raise pitch noise to about 0.4 deg rms.

## 8. Tells ranked, and the ratings

Ratings (developer, 0-100): HumanLike 68 (m01), LLM 65 / 68 / 61 (m02 / m04 / m05), Dumb 0 (m03). With one rating per match, the link from any metric to the rating is descriptive only. The Dumb match (0) is the one with the extreme aim tells: flick straightness 0.57 (d = -1.70 vs Human), fixed 0.2 s trigger delay (IQR 0.16-0.25 s), off-combat pitch sd 8.6 deg with large jumps, ADS duty 0.07 (Human 0.20-0.43 per match), slow reactions (0.73 s median). The HumanLike and LLM matches (61-68) share the tells below; none of the per-match LLM metrics orders the three LLM ratings, so the 61-68 spread is probably noise or non-aim behaviour.

The developer's own behaviour shifted with the opponents: against Dumb bots his bursts were 7.5 shots vs 14.5-15.6 in the other four matches, so part of the burst-length difference is context.

| rank | tell (measure, source) | Human | HumanLike / LLM | effect |
|---|---|---|---|---|
| 1 | ticks with exactly zero look input (`raw_look_dx/dy == 0`, alive) | 0.35 | 0.03 / 0.03 | about 10x; near-perfect separator |
| 2 | shots per burst (Recoil `burst_id`) | 13.8 (66 % >= 10) | 4.9 / 5.2 | about 2.7x; pauses 0.83 vs 0.35 s |
| 3 | crosshair/target velocity correlation while tracking | 0.46 | 0.93 / 0.91 | bots far too smooth |
| 4 | off-combat pitch sd (`pitch`, no visible enemy) | 4.2 deg | 1.1 / 1.4 deg | 3-4x |
| 5 | look-velocity power above 3 Hz while holding | 0.56 | 0.11 / 0.13 | about 5x |
| 6 | yaw error at enemy onset (`err_total_deg`) | 20 deg | 43 / 37 deg | d(log) +0.45 / +0.33 |
| 7 | speed while firing (`speed`, `is_firing = 1`) | 0.59 m/s | 1.72 / 1.66 m/s | bots strafe-fire, human stops |
| 8 | reach -> first shot | 0.15 s | 0.03 / 0.07 s | bots fire instantly on arrival |
| 9 | flick time-to-peak (Flicks) | 0.35 (sd 0.23) | 0.28 / 0.29 (sd 0.15-0.17) | d -0.36 / -0.29 |
| 10 | pre-contact look speed (3 ticks before onset) | 26 deg/s | 11 / 7 deg/s | human is mid-scan |
| 11 | ADS step at range (P ADS firing 3-6 m) | 0.46 | 0.00 / 0.30 | bot hard threshold at 9 m |
| 12 | primary flick leftover error / corrective follow-ups | 23 % / 13 % | 10-12 % / 5-9 % | bots land too precisely |

## 9. Fitted values for the bot (HumanBehaviorProfile)

| parameter | current | fitted (developer) | n, source | confidence / note |
|---|---|---|---|---|
| reactMu | -0.95 | -1.00 (median 0.37 s) | 24 clean onsets, Ticks | low n; keep about -1.0 |
| reactSigma | 0.28 | 0.83 measured; use 0.45 | 24, Ticks | measurement noise inflates it; add a 0.15 s floor |
| fittsA / fittsB | 0.065 / 0.042 | 0.006 / 0.056 (all combat, r2 0.42); 0.036 / 0.051 (error-halving) ; use 0.03 / 0.052 | 126 / 44 flicks | MT at 4 bits about 0.23 s either way |
| betaA / betaB | 2.0 / 3.3 | 1.20 / 2.25 | 126 combat flicks, `time_to_peak_frac` | quantised at ~47 Hz |
| overshootRate | 0.16 | 0.34 | 126, `overshoot_deg > 0.5` | size median 31 % of amplitude (bots use 5-14 %) |
| sigmaAlongFactor | 0.045 | about 0.12 (leftover error 23 % of amplitude, median) | 44 error-halving flicks | estimate; needs a signed endpoint log |
| sigmaPerpRatio | 0.44 | not measurable | - | flick endpoint direction not logged |
| recoilLagSec | 0.095 | 0.14 (IQR 0.07-0.22) | 102 firing runs, Ticks | |
| recoilCompGain | 0.78 | 0.88 ADS (hip 1.04, n 10) | 115 ADS bursts, Recoil | |
| adsRangeMeters | 9.0 | 4.5 (logistic midpoint) | 6184 firing ticks | soft switch, see new params |
| burstMean | 4.5 | 13.8 (ADS 14.4, hip 9.7) | 134 bursts | 7.5 vs Dumb bots; context-dependent |
| burstPauseSec | 0.28 | 0.83 median (IQR 0.24-2.1) | 72 pauses | draw lognormal |

New parameters the bot needs (aiming):

| new parameter | value | n, source |
|---|---|---|
| triggerDelayMedianSec / sigma (after crosshair reaches target) | 0.15 s / about 1.0 (IQR 0.08-0.35) | 37 onsets |
| preFireRate (shoot before arrival) | 0.27 | 39 of 144 onsets |
| stillShare / stillRunMedianSec / stillRunP90Sec (zero look input) | 0.35 / 0.06 / 0.25 | 1997 runs, 28.8k ticks |
| holdCorrectionHighFreqShare (look power > 3 Hz) | 0.56 | 60 hold runs |
| holdJitterRmsDeg yaw / pitch | 0.84 / 0.39 | 60 hold runs |
| trackingLagSec / trackingVelCorr target | 0.21 / 0.46 | 13-19 segments |
| correctiveSubmoveRate (after flicks > 10 deg) | 0.13 | 101 flicks |
| preAimErrMedianDeg at contact | 20 (20 % under 5 deg) | 177 onsets |
| aimHeightOffsetDeg (below chest) mean / sd | 1.8 / 3.7 | 88 near onsets |
| offCombatPitchDownDeg mean / sd | 4.2 / 4.2 (median 3.2) | 17.4k ticks |
| preContactScanSpeedDegS (look speed just before contact) | 26 median | 137 onsets |
| adsSlopePerM / adsCeiling | 0.6 / 0.94 | 6184 firing ticks |
| fireStopShare (firing ticks at <= 1 m/s) | 0.58 | 7880 firing ticks |

## 10. What the logs lack

1. True sample rate: ticks run at about 47 Hz, not 60 Hz, which quantises flick durations (0.02 s) and hides tremor above 20 Hz. Log a per-frame combat stream (or 120 Hz+) of raw mouse counts and yaw/pitch for the human and bots while an enemy is visible.
2. Signed flick endpoint: Flicks has only unsigned `final_err_deg` to the nearest enemy. Log the flick's intended target id, end `err_yaw/err_pitch` to that target and the start direction, so along/perpendicular spread (sigmaAlongFactor, sigmaPerpRatio) and undershoot vs overshoot can be fitted.
3. Aim target identity: `err_*` is to the nearest enemy chest, which is often not the enemy being aimed at (this is why 65 % of human combat flicks do not halve the logged error). Add `aim_target_id` and error to that target's chest and head.
4. `enemy_vel_lat` does not correlate with the change in target bearing (r 0.01-0.05). Log the target's angular velocity in the shooter's view (deg/s yaw and pitch) and document the frame.
5. Contact context: log per-enemy first-visible time, whether the enemy appeared on-screen or off-screen (FOV), and whether it was heard first (footsteps, shots). Needed to separate visual reaction from pre-aim and sound cues.
6. Shot linkage: Recoil rows have no `match_time` or `target_id`, and HIT events are not linked to a shot id. Add `shot_id` to SHOT/HIT/Recoil and time to Recoil, so hit rate vs speed/ADS can be computed without time-window guessing.
7. Trigger vs weapon: log trigger down/up separately from `is_firing`, plus mag-empty stops, so a burst that ended by choice is told apart from one that ended because the mag ran out.
8. Human input settings: mouse sensitivity, ADS sensitivity multiplier, FOV in Meta/SessionInfo, so degrees can be converted to mouse counts and the "exactly still" ticks interpreted (165 Hz mouse polling).
9. Bot internals per tick: flick active/goal, reaction-ready time, noise terms, chosen burst length. Observed HumanLike Fitts slope (0.082 s/bit) is about twice the coded 0.042, and the observed velocity skew differs from the coded profile; without internals it is unclear whether the detector or the controller is responsible.
10. Ratings: one 0-100 rating per match cannot link a tell to perception. Add per-opponent "human or bot?" guesses and a one-word reason after each match, and more sessions (this is one session, 5 matches of 2-3 min).
11. Run a HumanFitted match: no `f>0` match ran, so the fitted profile itself was not tested in this session.

## Cross-check notes on Tools/analyze_experiment_session.py

- Reaction: fits `FIRST_SHOT_ON_TARGET` time (acquire to first shot), not first movement.
- Fitts: constant W = 1.5 deg, combat and casual flicks mixed; gives a negative intercept here, which its own guard rejects, so defaults are kept silently.
- Overshoot: casual flicks always log 0, so the rate is diluted.
- Recoil gain: `abs()` on both terms counts wrong-way pulls as compensation.
- Burst: `mean(shot_idx) * 1.5` is not a burst length (gives 8.3 vs true 4.9 for HumanLike).
- Strafe rate: `alive_sec = len(ticks) / 20.0` assumes 20 Hz; at the real ~47 Hz this overstates alive time and so understates `strafeSwitchHz` about 2.4x (outside aiming scope, flagged for part B).
- `recoilLagSec`, `adsRangeMeters`, `burstPauseSec`, `sigma*` are written as constants, not fits.
