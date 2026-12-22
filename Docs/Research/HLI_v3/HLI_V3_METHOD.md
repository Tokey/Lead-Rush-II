# HLI v3: the Human-Likeness Index, rebuilt on the 5_Tokey_2aiA session (Dec 10)

The owner is Claude `claude-opus-5-5` (board row B206). The code is in [`Tools/hli3/`](../../../Tools/hli3/), with the CLI [`Tools/hli3_eval.py`](../../../Tools/hli3_eval.py) and the bench runner [`Tools/run_hli3_iteration.ps1`](../../../Tools/run_hli3_iteration.ps1). Every measure is listed in [FEATURES.md](FEATURES.md) and every bench in [ITERATIONS.md](ITERATIONS.md).

## In plain words

The HLI answers one question: whether a bot's match, cut into 2-minute pieces with each piece placed next to the player's own pieces, looks like one more piece of the player. It checks 255 things a person does without thinking: how fast and how often they swing the view while walking around, how long the view rests, how they strafe and sprint, how they flick onto someone, how they pull down against recoil, how long they spray, when they reload, where they fight from. Each measure is compared with how much the player himself varies from match to match. A bot that stays inside the player's own range on a measure loses nothing on it; the further outside, the more it loses. A second judge, a machine-learning classifier, then tries to tell 10 s windows of the bot from windows of the player. If it can, the score drops.

The rule that makes it fair is that the player's own matches must score as human. Each match is scored against a reference built without that match (and the tolerances are re-calibrated without it too). On the current 4-session calibration (`7f868fda2d_f3`, 37 matches, 80 segments), held-out human segment recall averages 95.44 (earlier 25-match `26e85c7966_f3` calibration: 96.1 with f3 features, 95.6 with f1); the bots in rated matches score 0 to 31.

## Data

| Session | Matches | Weight | Gunplay | Notes |
|---|---|---|---|---|
| `5_Tokey_2aiA` (Dec 10) | 12 | 1.0 | 12.07 (current) | ~150 Hz telemetry (schema 5). Rating of match 9 (queue 5, dumb bots, Saltworks) corrected 77 -> 0 at the player's request (backup kept). |
| `6_Tokey_nda4` (Dec 11) | 12 | 1.0 | current | ~150 Hz telemetry (schema 5). Added after the initial 25-match calibration. |
| `4_Tokey_3hjH` (Dec 7-9) | 12 | 0.5 | older | |
| `4_Tokey_Rq4f` | 1 | 0.5 | older | |

Gunplay changed between sessions, so the gunplay domains (E tracking, G recoil, H fire discipline, J range bands, L outcomes) use `5_Tokey_2aiA` and `6_Tokey_nda4`; the other domains pool all four sessions with the weights above.

**Frame-rate fairness.** Human sessions log 142-165 samples/s, the old editor benches about 42/s and player benches 70-147/s. Every log is resampled to one 40 Hz grid before any measure is taken (bin means for positions and errors, unwrapped yaw, summed look/recoil deltas, held states). The first 0.5 s after a respawn and the last 0.1 s before a death are masked. The X domain (the game's own flick detector) is used only when a log was recorded at 100 Hz or more.

**Presses since f5 (12-22).** Tap and hold times come from the trigger state in the Ticks for person and bots alike. The exact times of keyboard and mouse are kept beside them as `keys_*` columns and score nothing.

**Segments.** A human match is cut into round(T/120 s) equal parts; a bench bot gives one 120 s segment per map. Segments with under 20 s alive are skipped.

## The equation

For measure *f* of a segment with value *x*:

1. **Transform** *T*: logit for shares, log for rates/times/sizes, identity for signed values (biases, slopes).
2. **Reference** from the player's segments: weighted median μ_f and robust spread σ_f = max(1.4826 × weighted MAD, floor, tie spread). The floor is 0.05 for log and logit measures, and 5 % of max(|median|, p90 - p10) for identity measures; tie spread is 0.5 × (p90 - p10) / 2.563.
3. **Tolerance**: σ_eff,f = √((c_f σ_f)² + κ_f²)
   - c_f = clip(q90(|z| of held-out human matches) / 1.645, 1, 4), fitted on z values that already contain κ_f and then applied to σ_f.
   - κ_f is the between-player allowance by category: biomechanics 0.10 (hands and eyes differ little between people), skill 0.35, context 0.35, style 0.55, rare events 0.90 (for identity measures, κ_f = category_value × σ_f × 2).
4. **z-score** z_f = (T(x) − μ_f) / σ_eff,f.
5. **Similarity** s_f = exp(−½ · max(0, |z_f| − 1)²). Inside one tolerance costs nothing.
6. **Domain score** S_d = (Σ w_f s_f / Σ w_f)^0.8 × J_d^0.2. Category weights w: biomech 1.5, skill 1.0, style 1.0, context 0.7, rare 0.5. J_d = exp(−½ · max(0, (D²_d − q90_d)/q90_d)) is a joint term: the Mahalanobis distance D²_d of the domain's measures together (shrunk correlation), relative to the 90th percentile of held-out human segments. It catches a bot whose measures are each plausible but whose combination is not.
7. **Biomechanics gate** G = exp(−0.25 · Σ_biomech max(0, |z_f| − 3)). Physically implausible motion (a pan too fast, a hold too regular) costs extra however good the rest is.
8. **Segment score** HLI_seg = 100 · G · Π_d S_d^(ω_d / Σω). Domain weights ω: A 0.10, B 0.10, C 0.06, D 0.10, E 0.09, F 0.08, G 0.07, H 0.08, I 0.07, J 0.05, K 0.05, L 0.04, M 0.06, X 0.05.
9. **Classifier test (C2ST).** LightGBM (200 trees, 15 leaves, balanced) on 30 window features per 10 s window, with GroupKFold grouped by match for human windows and by match plus actor for bot windows. Human-vs-human control (random halves of the player's matches): AUC 0.472 ± 0.048 on the current 37-match calibration `7f868fda2d_f3` (earlier 25-match calibration: 0.429 ± 0.067). C = clip((1 − AUC) / (1 − AUC_ref), 0.02, 1), with AUC_ref = min(0.9, max(0.5, control) + its SD) = 0.548 (earlier calibration: 0.567).
10. **Group score** HLI v3 = 100 · (mean HLI_seg / 100)^0.85 · C^0.15.

**PSI (Playstyle Similarity Index)** is the same calculation with κ = 0: no between-player allowance, so it asks whether a segment is this player, while the HLI asks whether it is a human. It is the score against which the "playstyle profiles" of future players are checked.

To reach 90, a bot needs both: segments near 95 and a classifier that cannot do much better than chance (AUC about 0.75 or lower for 10 s windows).

## Does it work?

**Humans score as human** (nested leave-one-match-out; current calibration `7f868fda2d_f3`: 37 matches, 80 segments; earlier `26e85c7966_f3`: 25 matches, 56 segments):

| | Mean | Median | p10 | Min | Share >= 90 | Share >= 80 | Worst match |
|---|---|---|---|---|---|---|---|
| HLI v3 (`7f868fda2d_f3`, 37 matches) | 95.44 | 97.46 | 91.53 | 39.52 | 92.5 % | 97.5 % | 67.46 |
| PSI (self, `7f868fda2d_f3`, 37 matches) | 92.74 | 95.92 | 86.94 | 37.58 | 83.8 % | 93.8 % | 64.68 |
| HLI v3 (f3, s3, 25 matches) | 96.1 | 97.4 | 93.6 | 75.4 | 91 % | 98 % | 87.9 |
| HLI v3 (f1, first build, 25 matches) | 95.6 | 97.1 | 93.1 | 74.6 | 91 % | 98 % | 87.2 |
| PSI (self, f3, 25 matches) | 93.1 | 96.2 | 80.4 | 68.7 | 82 % | 89 % | 82.1 |
| PSI (self, f1, 25 matches) | 92.5 | 94.0 | 80.0 | - | - | - | - |

On the current 37-match calibration, per-session segment recall means are 97.18 for 2aiA, 94.82 for 3hjH, 94.01 for Rq4f, and 94.44 for nda4 (earlier 25-match f3: 96.9 for 2aiA, 95.2 for 3hjH, 96.4 for Rq4f). The lowest pieces in the 25-match set are 2aiA match 5 (Saltworks, 82.2) and 3hjH match 7 (Deadsector, 74.6).

**Bots score low, in the right order**, and the order matches the player's blind ratings:

| Bots in the player's own matches | 2aiA | 3hjH |
|---|---|---|
| DumbRobotic | 0.0 | 0.0 |
| HumanLike | 20.6 | 6.7 |
| LLM | 14.6 | 3.5 |

Per match, the bot HLI (segment part) correlates with the player's blind rating at Spearman ρ = 0.758 across all 37 matches on the current calibration (p < 0.001; earlier 25-match calibration: ρ = 0.756, Pearson r = 0.629), carried primarily by separating DumbRobotic (rated ~0) from HumanLike and LLM bots. The classifier separates every bot type from the player almost perfectly (AUC 0.99-1.0), so the group scores sit far below the segment scores.

The old editor benches, re-scored with v3, give TOKEY FIT 47.7 for iter14 (the best) and 30.1 for iter29, and HumanLike 10-42. The first player-build bench (v3i01, iter29 profile, about 130 Hz) gives TOKEY FIT 30.5, HumanLike 19.2.

## What gives the bots away (v3i01)

| Measure | Bot | Player | Why |
|---|---|---|---|
| Time the view rests between movements while roaming | 0.23 s | 0.10 s | bots hold still 0.3-0.7 s after every casual turn |
| Angle between look and run direction | 2.8° | 45° | bots look down their path; the player watches angles while moving (strafing) |
| View speed while sprinting | 0.9°/s | 27°/s | bots lock the view when sprinting |
| Corrective movements after a flick | 0.69 | 1.20 | |
| 4-12 Hz tremor while tracking | 0.16 | 0.37 | |
| Flick duration | 0.26 s | 0.20 s | |
| Classifier's top features | hand jitter 4-12 Hz (0.07 versus 0.18), look-move angle (12° versus 49°), sprint view speed (1.3 versus 28°/s), backpedal share, roaming view speed (8 versus 21°/s) | | |

## The player's look-around, measured (for B206)

The measures are stable across all three sessions (2aiA / 3hjH / Rq4f), so they describe a trait and not a single session:

| Measure | 2aiA | 3hjH | Rq4f |
|---|---|---|---|
| Pans per minute of roaming (>= 15°, > 60°/s) | 61 | 59 | 61 |
| Median pan size | 35° | 36° | 31° |
| Median pan peak speed | 295°/s | 272°/s | 226°/s |
| Median view speed while roaming | 21°/s | 21°/s | 21°/s |
| Share of roaming time with the view still (< 5°/s) | 0.33 | 0.31 | 0.33 |
| Look versus run direction, median | 46° | 45° | 43° |
| View speed while sprinting, median | 22°/s | 30°/s | 19°/s |
| Sprint share / median bout | 0.19 / 0.89 s | 0.18 / 0.95 s | 0.18 / 0.93 s |
| Jumps, slides per minute | 0, 0 | 0, 0 | 0, 0 |

**Vertical part of a pan ("dy", user 17:55).** The comparison uses 2222 pans (2aiA + 3hjH) against the iter29 bots. The median ratio of pitch change to yaw change is 0.062 versus 0.034 (p90 0.21 versus 0.13). The pitch change grows like √(pan size) (1.6° on a 20° pan, 4.3° on a 60-120° pan). Pans end lower on average (+0.6° to +0.8°, both directions). The path bows by 2.2 % of the pan size (bots 0.8 %), and pitch is 24 % of the motion between pans (bots 15 %).

**Between pans (scan v2 input).** The player's roaming view motion is a stream of discrete hand movements: about 114 small corrections a minute (median 2.7°, p90 10.6°, about 0.1 s, peak about 40°/s) and about 64 pans a minute (median 36°), separated by rests of median 0.075 s (p90 0.33 s; 37 % of roaming time). One main sequence covers both: peak speed ≈ 22.4 × size^0.67 °/s. While roaming, their crosshair rests on something closer than 1.5 m only 5.9 % of the time (median sightline 8.8 m).

**Bot model (B206, `HumanBehaviorProfile.scanLook`).**
- Version v1 (v3i02, 46.8) used pans with lognormal sizes, an Ornstein-Uhlenbeck drift between pans and a look offset that followed the run direction. The player watched it and saw two problems the numbers had missed. The bots "randomly look and aim at walls", because the offsets ignored geometry. The bots also look "like playing on a controller": a smooth constant-rate drift, with a view that rotates along with the path, is what a thumbstick does.
- In version v2 (from v3i03 on), the view moves only in discrete movements (pans and corrections, minimum-jerk with a random time-warp, peaks on the player's main sequence) separated by lognormal rests, and stays fixed in the world in between, as with a mouse. Each pan target is chosen by ray-casting 16 directions plus the threat direction and straight ahead. Each is scored by ln(1 + sightline), minus the offset from the run direction / 60°, minus 0.6 × turn / 90°, minus 4 for a wall under 2 m, plus 1.2 for the threat direction, and then softmax-sampled. Corrections re-aim at the chosen point, so they also follow parallax while moving. Turns over 100° are two swipes with a 80-150 ms mouse lift. About 5 look-behinds a minute. Pans carry the measured dy (Laplace ∝ √size, down bias, 2.2 % bow). The sprint scan stays within ±30° of the run direction. Every number is a profile field, so the loop tunes it without a rebuild.

## Gunplay and movement by range (user 18:20 and 18:30, for v3i04)

The user made two observations while watching the v3i03 bench. First, "the bot is shooting a bit below where I shoot". Second, "look at my tap firing by distance, how long I hold it down". Both were checked on 2aiA (12 matches, 150 Hz). The aim-height check was repeated by an independent 2-agent cross-check (a code audit and a separate data loader), which agreed.

**Aim height.** The table gives the crosshair height against the target's chest centre at the first shot of each press, and the hit height above the victim's feet:

| Range | Player: crosshair versus chest | Player: hit height | Player: leg hits | v3i01 bots: hit height | v3i02 bots: hit height (leg hits) |
|---|---|---|---|---|---|
| 0-8 m | +0.01 m | 1.13 m | 10 % | 1.04 m | 1.02 m |
| 8-15 m | -0.04 m | 1.12 m | 18 % | 1.09 m | 0.87 m (43 %) |
| 15-25 m | -0.18 m | 1.02 m | 31 % | 1.09 m | 0.94 m (41 %) |
| 25-40 m | -0.32 m | 0.91 m | 40 % | 1.11 m | 0.79 m (53 %) |
| 40+ m | -0.65 m | 1.01 m | - | 1.17 m | 0.89 m |

The player's crosshair is on the chest up close and drifts lower with range, by about 0.016 m per metre past about 10 m. Later shots of a spray stay at the same height, so the player pulls down against the full recoil. The old bot rule was a per-bot bias, 2.35° low with an sd of 3° between bots, applied at every range at full size in hip fire. From v3i02 its ADS share was 0.5, and those bots hit 0.1-0.25 m lower than the player at 8-40 m. A third of them were aiming at the legs. The code audit found no difference in the bullet path itself: the bullet origin, spread and recoil are the same for bots and the player.
In the model (`aimLow*`), the aim sits aimLowFarDeg × max(0, 1 − aimLowDistM / d) below the chest, with 0.92° and 10 m (0.12° at 11.5 m, 0.46° at 20 m, 0.63° at 32 m, 0.74° at 50 m), plus a fresh Gaussian of 0.35° per target.

**Trigger presses.** Every press of the fire button was timed from the trigger state (1089 presses that fired):

| Range | Presses | Taps (held < 0.25 s) | Median hold | Rounds per press | Sprays of 8+ | Next click after a tap | ADS |
|---|---|---|---|---|---|---|---|
| 0-8 m | 108 | 19 % | 0.86 s | 9.6 | 57 % | 60 ms | 22 % |
| 8-15 m | 163 | 35 % | 0.65 s | 7.7 | 44 % | 76 ms | 74 % |
| 15-25 m | 210 | 35 % | 0.70 s | 8.9 | 48 % | 54 ms | 89 % |
| 25-40 m | 387 | 64 % | 0.13 s | 5.4 | 23 % | 56 ms | 98 % |
| 40+ m | 221 | 84 % | 0.12 s | 2.9 | 8 % | 58 ms | 97 % |

The player has two press types:
- A tap is held for a steady time of about 0.114 s (p5 83 ms, p25 105 ms, p75 124 ms, p95 170 ms), which gives 1-2 rounds.
- A spray is held for about 1 s (geometric mean 0.75-1.1 s, log-sd 0.5-0.8).

Taps come in strings: after a tap the next click follows within 0.4 s 55-77 % of the time, with a median gap of 49 ms (p25 41 ms, p90 112 ms). A string is about 2.8 taps long on average. The gun's fire-rate cap still applies to each new press, so tapping never out-shoots full auto. What it buys is a fresh, small first kick each time.

The tap share follows a logistic in range: 0 + 1 / (1 + exp(−(d − 24.5) / 14)). The v3i02 bots held about 0.5 s at every range (taps 1-10 %) and waited 0.2-0.9 s between bursts. Their single-shot bursts (9.5 % versus the player's 0) were isolated taps after long pauses.
In the model (`pressModel`), each press is a tap or a spray drawn from that logistic. The hold is lognormal (0.114 s, sd 0.20, or 1.0 s, sd 0.60) and ends on time; the gun's rate decides the rounds. The next press follows after 55 ms (sd 0.7) after a tap, or 0.10 s (sd 1.1) after a spray. A press does not re-roll ADS, stop-to-shoot or the trigger delay. The trigger-release lag (0.16 s) now applies only when something cuts a press short.

**ADS by range.** The table gives the share of presses fired aiming down sights:

| Range | 0-3 m | 3-5 | 5-7 | 7-9 | 9-12 | 12-15 | 15-20 | 20-30 | 30+ |
|---|---|---|---|---|---|---|---|---|---|
| ADS | 6 % | 15 % | 19 % | 55 % | 77 % | 78 % | 83 % | 95 % | 98 % |

The fitted logistic has a ceiling of 0.97, a slope of 0.275 per metre and a midpoint of 8.5 m. The bots' midpoint was 4 m, so they aimed down sights about twice as often as the player at 0-8 m.

**Movement keys and where the view points.** The angle between the run direction and the view, and the keys held, were measured while moving at more than 1.5 m/s with no enemy in view.

| | Player sprinting | Player walking | v3i03 bot sprinting | v3i03 bot walking |
|---|---|---|---|---|
| Share of moving time | 37 % | 63 % | 41 % | 59 % |
| Median look-vs-run angle | 36° | 74° | 3° | 12° |
| W only | 41 % | 19 % | 72 % | 53 % |
| W+A or W+D (diagonal) | 59 % | 26 % | 28 % | 19 % |
| A or D only (strafe) | - | 39 % | - | 15 % |
| S (backing up) | - | 10 % | - | ~3 % |

Sprinting only needs forward input above 0.35, so W+A sprinting is allowed. The player sprints on the diagonal more than half the time, and when walking they strafe or back up half the time. The view therefore sits at multiples of 45° from the run direction: in 15° bins, sprint 0.38 / 0.08 / 0.19 / 0.34 for 0-60°, and walk peaks at 0°, 45°, 90° and 180°.
In the model (`scanOffsetPrior*`), the pan score's linear offset penalty is replaced by 0.6 × ln(the player's time share of that offset bin), with separate sprint and walk tables. The sprint cap goes from 30° to 60°, and backing up no longer forces a pan back to the front.

All of these tables are regenerated for the player and any bench by `Tools/hli3/by_range.py` into [BY_RANGE.md](BY_RANGE.md) (`cd Tools && py -3 -m hli3.by_range --bench v3i03 v3i04`). On v3i03 it confirms the user's observation. At the first shot of a burst the bots' crosshair sat 0.27, 0.44 and 0.78 m below the chest at 8-15, 15-25 and 25-40 m; the player's sat 0.04, 0.18 and 0.32 m below. Their leg hits were 39-52 %, and after a tap they waited about 0.4 s where the player waits about 50 ms.

## Why the TOKEY FIT bots are not at 90, and is the HLI the right measure? (user 12-10 ~19:00)

**Every term, evaluated.** The page [`hli-v3-terms.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/HLI_v3/hli-v3-terms.html) ([source](hli-v3-terms.html)) shows each term of the equation for the newest bench next to the same term for the player's own held-out matches: the final line, the detector term, the segment term with its gate, every domain, and all 255 feature similarities. Every bench now rewrites it (`Tools/hli3_eval.py bench`; by hand: `cd Tools && py -3 -m hli3.explain_page --tag <tag>`).

**Why not 90 (v3i04 under f2 features: 53.3).**

| Term | Bots | Player's own matches | What it does to the score |
|---|---|---|---|
| Mean segment score | 77.2 | 95.5 | (0.772)^0.85 = 0.803 |
| Detector AUC (10 s windows) | 0.972 | control 0.429 ± 0.067 (37-match: 0.472 ± 0.048) | C = 0.065, C^0.15 = 0.664 |
| HLI v3 | **53.3** | | 100 × 0.803 × 0.664 |

The detector term is the bigger brake. With segments as good as the player's own, a C of 0.065 still caps the score at about 64. A classifier that tells a bot's 10 s window from the player's 97 % of the time is the measurable form of "it does not feel human". To reach 90 its AUC has to fall to about 0.72. In v3i04 it leans on how far the view points away from the movement direction (bots 23° versus 49°), how fast pans are for their size, short S taps (4 % of frames versus 0), high-frequency aim jitter (0.09 versus 0.18), view spread while sprinting (10° versus 28°), view pitch, and forward-key share (0.60 versus 0.39). In the segment term, the largest losses are D (aim sub-movements: bots make one correction where the player makes two, 21 % of the loss), M (ADS around bursts, 16 %) and A (look-around, 12 %). The biomechanics gate cuts 92 % of bot segments (mean 0.82 versus 0.99), mostly through the number of corrective sub-movements.

**The right measure.** The HLI is mostly the right measure, with three limits.

- *It never calls the player a bot.* Held-out segment recall averages 95.44 across 37 matches on the current calibration (95.5 on the 25-match f2/f1 set).
- *It agrees with the player's blind ratings.* Across 37 matches, bot segment HLI against the player's blind rating gives Spearman ρ = 0.758 (earlier 25-match set: ρ = 0.756), driven by separating DumbRobotic from the other bot types.
- *Every complaint from watching so far became a measure that was off, and fixing it moved the score.* "Looks at walls" became the look-around measures A and C; "shoots below me" became J_aimv and E_bias_pitch; tap firing became H_tap and J_tap. "Does not feel human" while watching is the same thing the detector sees.
- *Limit 1 is one player.* The between-player allowances κ are priors. A bot can be human but unlike this player and still lose points; PSI is the "is it Tokey" score, HLI the "is it a human" score, and the gap between them is measured only with more players.
- *Limit 2 is that not everything it scores is visible to a spectator.* Key timing at the 0.1 s level counts as much as where the view goes. A spectator-visible sub-score (view motion, movement path, ADS and firing rhythm, reactions) is planned, to report next to the HLI.
- *Limit 3 is that decisions are only partly covered.* Where a bot goes, when it pushes and how it reacts to sound (domains C, I, K) carry less weight than aim and look motion. A bot can match the motion statistics and still make odd choices.
- *A blind watch test is the planned check.* Short spectator clips of bots and of the player are shuffled and rated human or bot by people who did not play. The HLI should predict those ratings, per clip.

**Measurement fixes found while building the page (f3 features, s3 reference, 12-10 23:10).**

1. The player column on the page and in the tells now shows the value the reference is centred on: 2aiA only for the gunplay domains, as the score itself uses. Before, it pooled all three sessions there.
2. *Zero-inflated measures.* For about a dozen measures the player usually does the thing 0 times per segment: crouch toggles, weapon switches, jumps, single-shot bursts, death while sprinting, taps at 0-15 m. Their median-based spread (MAD) was 0 and fell to the floor (0.05 on the logit scale). The calibration's widening caps at 4×, so one event in a bot segment still read as 5-6 σ: J_tap_cqb scored z = +6.5 for bots tapping at 0-8 m 31 % of the time against a player median of 0 (player p75 15 %). The spread now has a lower bound of half the 10-90 % range in SD units. For bell-shaped measures that is about half the MAD and never binds.
3. Tap shares per range band come from 4-20 presses. A raw 0 sat at the logit clip (0.01), so the share is now the usual smoothed proportion (k + 0.5) / (n + 1).

## What still gives v3i05 away, measured (12-10 23:30, for v3i06)

Roaming is defined as moving faster than 1.5 m/s with no enemy in view, not firing and not in ADS (40 Hz grid; the scripts are in the session scratchpad, and the numbers are recorded here).

**Where the view points relative to the run direction** (share of time per 15° bin):

| | 0-15 | 15-30 | 30-45 | 45-60 | 60-75 | 75-90 | 90-105 | 105-120 | 120-180 | median |
|---|---|---|---|---|---|---|---|---|---|---|
| Player, sprinting | 40 % | 8 % | 18 % | 32 % | 1 % | 0 | 0 | 0 | 0 | 32° |
| Bots v3i05, sprinting | 61 % | 8 % | 19 % | 11 % | 1 % | 0 | 0 | 0 | 0 | 4° |
| Player, walking | 19 % | 4 % | 12 % | 16 % | 4 % | 12 % | 19 % | 1 % | 13 % | 56° |
| Bots v3i05, walking | 44 % | 7 % | 12 % | 5 % | 4 % | 12 % | 3 % | 2 % | 12 % | 27° |

The 45-60° sprint bin is W+A / W+D: a diagonal key moves the body 45° off the view. The player sprints diagonally 56 % of the time (bots 38 %) and walks sideways (A/D, view 60-120° off the path) 32 % of walking time (bots 16 %). The bots' pan choice did use the player's time shares as a prior, but long sightlines along the path won the score, so offsets near 0 were held far longer than the player holds them.

**Key runs.** The player holds a key combination for about 0.3 s while sprinting (median 0.29-0.32 s, p90 0.8-1.1 s) and 0.15-0.37 s while walking. Bot runs were half that: the path wobbles around the 22.5° quantization boundary and the keys chatter.

**View speed while sprinting** (share of time). The view is still (< 5°/s) for 36 % of the player's sprinting time versus 47 % of the bots'. It moves at 30-150°/s for 34 % versus 19 % of that time, and the median is 20.5 versus 6.4°/s. The player's run direction itself turns at 41°/s median while sprinting (they steer with the mouse); the bots' navmesh path turns at 14°/s.

**Reloads.** The player reloads with a median of 6 rounds left (p75 13); 36 % of reloads are on an empty magazine and 18 % with more than half left, and the mean magazine is 20.0. The bots reload with a median of 12 rounds left, 13 % on an empty magazine and 33 % with more than half left, at a mean magazine of 24.4. The cause is a tactical top-off whenever the enemy was gone and the magazine was under 72 %, plus a 54 % post-burst threshold.

**Tracking height** (median crosshair versus chest while tracking, degrees, + = above):

| | 0-8 m | 8-15 | 15-25 | 25-40 | 40+ |
|---|---|---|---|---|---|
| Player, ADS, firing | -0.19 | -0.13 | -0.44 | -0.59 | -0.71 |
| Bots, ADS, firing | +0.42 | +0.37 | +0.25 | -0.28 | -0.26 |
| Player, hip, not firing | -0.02 | -1.44 | -1.45 | -1.48 | -1.62 |
| Bots, hip, not firing | +0.12 | -0.34 | -0.42 | -0.88 | -1.14 |

First shots match (see the range table above), so the bots rise during sprays: their recoil pull was capped at 0.96 of the kick in code, while the player pulls slightly more than the kick. In hip fire the player also holds the crosshair about 1° lower than the bots.

**v3i06 changes** (knobs off by default):
- view offsets sampled straight from the player's time shares, with far look points so side offsets are not re-picked sooner (`scanOffsetPriorSample`);
- shorter rests while sprinting (`scanSprintRestScale`);
- key hysteresis (`keyHysteresisDeg`);
- a top-off threshold (`reloadTopOffFrac`) and a lower post-burst one;
- a recoil-pull cap above 1 (`recoilCompMax`);
- lower hip-fire tracking (`aimLowHipExtraDeg`);
- less tremor (v3i05 overshot: 0.56 versus 0.38);
- tighter gaps between taps (v3i05 85 ms and varied versus the player's 50 ms, which raised shot-timing irregularity H_isi_cv 0.11 versus 0.04).

## What gives v3i08 away, measured (12-11 00:40, for v3i09)

v3i06 to v3i08 scored 68.9, 63.3 and 65.1, all inside one bench's ±10-point interval. Every run kept the per-segment mean near 88 while the detector still told bot windows from the player's with AUC 0.93-0.95. The detector term is what holds the score down. To reach 90, the detector's AUC has to fall to about 0.71 with the segment mean near 95.

**What the detector uses** (v3i08, 10 s windows; univariate AUC, then the AUC with that feature removed):

| Window feature | Player median | Bot median | Univariate AUC | AUC without it |
|---|---|---|---|---|
| w90 (90th-percentile view speed) | 116°/s | 176°/s | 0.76 | 0.915 |
| spr_w50 (view speed while sprinting) | 27.9°/s | 12.6°/s | 0.75 | 0.927 |
| look_move (view versus run direction) | 49° | 40° | 0.73 | 0.950 |
| key_W (W alone) | 16 % | 29 % | 0.73 | 0.948 |
| fwd | 39 % | 50 % | 0.68 | 0.951 |
| hi_band | 0.175 | 0.125 | 0.65 | 0.949 |
| key_AD | 55 % | 46 % | 0.64 | 0.949 |
| ads | 29 % | 36 % | 0.58 | 0.942 |

Even with the ten strongest features removed, the AUC is still 0.85: the detector adds up many small differences. Four causes explain most of them.

1. **A speed plateau on look-around flicks.** A casual flick was capped at 185°/s, or 240°/s above 92°. While walking, the bots spent 15.6 % of the time at 150-250°/s (player 5.9 %), with peaks in exactly those bins. That alone lifts w90.
2. **The state after losing sight.** Of the bots' "roaming" walk time, 63 % is the Engage goal with the target out of sight, about 19 % of all alive time. In that state the bot does not scan; it keeps flicking toward the last known position, and is mid-flick 60 % of the time. In the 1.5 s after losing sight:

   | | W alone | W+A/D | A/D alone | S | ADS | view versus run direction (median) |
   |---|---|---|---|---|---|---|
   | Player | 22 % | 31 % | 27 % | 8 % | 8 % | 45° |
   | Bots v3i08 | 41 % | 27 % | 13 % | 11 % | 24 % | 31° |

   The player strafes and watches the angle, and lowers the sights; the bot walks straight at the last known position with the sights up.
3. **Wide view offsets held too briefly.** Offsets drawn from the table were held on a world point, and the bot panned again once that point drifted 15°. A point off to the side drifts fastest while moving, so the widest offsets were dropped first. Sprinting, the 45-60° bin got 14.5 % against the player's 34 %.
4. **Dead-still after flicks.** After a flick that lands within 4.5°, the bot held the view perfectly still for 0.28-0.78 s. It did correct, but its speed trace showed no small sub-movements: 0.94 per flick against the player's 1.23.

**Crosshair placement got worse.** When an enemy first comes into view, the player's crosshair is a median 16° away (35 % within 10°). For the bots it was 31° in v3i06 and 42° in v3i08. Two later changes caused this: table offsets used under a fresh threat (v3i07/v3i08) and a lower view pitch (7.5°).

**v3i09 changes** (knobs off by default):
- casual flicks on the player's main sequence, without the cap (`casualFlickMainSeq`);
- shorter post-flick holds (`postFlickStillScale` 0.3);
- table offsets held relative to the run direction (`scanPriorBodyRelative`);
- sights down 0.35 s after losing sight (`adsHoldLostSightSec`);
- the combat strafe kept for 2 s after losing sight (`lostSightStrafeSec`);
- the threat and pitch settings back to v3i06 values (`scanPriorUnderThreatProb` 0, pitch 6° ± 2.9°).

## What gives v3i09 away, measured (12-11 01:00, for v3i10)

v3i09 scored 64.8 (80 % interval 49.4-73.0); the detector AUC stayed at 0.946. The changes were:
- The top view speed fell from 176 to 155°/s.
- Walking view offsets now follow the player's table: 45-60° holds 22 % of walking time against the player's 17 %.
- Tracking tremor matches (0.38 versus 0.38).
- The error when an enemy first comes into view is back to 31° (v3i08: 42°).

The sights did not come down after losing sight, because they were not being held up in the first place: most of the bots' ADS time was never tied to shooting.

**Sights.** One episode is one raise of the sights:

| | Raises with no shot | Raise to first shot (median) | Last shot to lowering | ADS with an enemy in view but not firing |
|---|---|---|---|---|
| Player | 4 % | 0.06 s | 0 s | 20 % |
| Bots v3i09 | 38 % | 0.23 s | 0 s | 41 % |

The player raises the sights only to shoot. The bots raised them 0.15 s before the planned shot, even in the middle of the flick to a target, and on idle rolls.

**Reload timing.** On an empty magazine the bots reloaded in the next frame, 0.05 s after the last shot. The player takes a median of 0.19 s.

**The shape of a flick.** The player's flicks usually show several speed peaks; the bots' mostly show one smooth peak:

| Flick size | Player: 2+ peaks | Bots: 2+ peaks | Player: mean peaks | Bots: mean peaks |
|---|---|---|---|---|
| 5-15° | 22 % | 9 % | 1.22 | 1.09 |
| 15-40° | 48 % | 20 % | 1.68 | 1.27 |
| 40-90° | 59 % | 24 % | 2.20 | 1.35 |
| 90°+ | 73 % | 54 % | 2.69 | 1.91 |

A human flick is several overlapping sub-movements. The single smooth bell explains why the roaming 4-12 Hz share is 0.08 against the player's 0.18, and why the bots' spectrum falls off faster (slope -3.08 versus -2.85). In a 40 Hz simulation, two overlapping sub-movements show as two peaks 80-90 % of the time.

**v3i10 changes** (knobs off by default):
- sights only within 12° of the target, with a shorter lead and almost no idle raises (`adsMaxAimErrDeg`);
- a 0.10-0.32 s pause before an empty-magazine reload (`emptyReloadDelayMin/Max`);
- two-part flicks and pans (`flickDualProb` 0.45, scaled with size);
- bigger and more frequent small view moves while sprinting (micro ×3.0, rest ×0.45; sprint view speed 13.6 versus 27.9°/s).

## Where the player looks, grenades and crouching: session nda4 (12-11 14:00, for v3i16)

The user recorded a new session (`6_Tokey_nda4`, 12 matches in cache) and said: after a won fight the bot sometimes pans into a wall;
"i look where i might find an enemy, never at walls"; the killcam enemy "crouches a lot"; "my grenades are more thoughtful".
The measures below come from the scratchpad scripts `lookwhere.py`, `stance_nade.py` and `nade2.py`, at 10 Hz over alive ticks, where roaming means no
visible enemy and not firing:

| Measure | Player nda4 | Player 2aiA | HumanLike (play build) | TOKEY FIT v3i14 |
|---|---|---|---|---|
| view to the nearest hidden enemy, median | 50° | 46° | 60° | 60° |
| view to the closest-bearing enemy, median | 19° | 18° | 26° | 26° |
| error when an enemy comes into view, median | **14°** | **14°** | 27° | **33°** |
| roam pan speed peaks, median | 127 °/s | 136 °/s | 184 °/s | 157 °/s |
| crosshair ray under 1.5 m, 0.6-3 s after a kill | 7.0 % | 8.5 % | 8.0 % | 5.7 % |
| view to the nearest enemy, 0.6-3 s after a kill | 52° | 52° | 77° | 65° |
| crouches per minute | 0.6 | 0.1 | **6.2** | 0.3 |
| kills with a crouch in the 3 s before | 2.9 % | 0 % | **29 %** | 1.6 % |
| grenade throws per minute | 5.9 | 6.3 | 0 | 4.6 |
| enemy in view at the throw | **38 %** | **38 %** | | **58 %** |
| speed at the throw (median) | 0.4 m/s | 0.7 m/s | | 3.4 m/s |
| shortest quarter of gaps between throws | **0.8 s** | **0.8 s** | | **6.8 s** |
| nearest enemy at the throw, p75 | 32.7 m | 30.8 m | | 23.7 m |
| kills per throw | 0.14 | 0.10 | | 0.15 |

The findings are listed below.
- The player does not pan faster than the bot (the bot's pan peaks are higher). The difference is where the view points: the player's
  view is on the route an enemy would come along. When an enemy appears they are 14° off it; the bot 33°.
- After a kill the bot is not looking at walls more than the player (5.7 versus 7-8.5 %), but it looks less toward the next enemy
  (65 versus 52°). The wall pans the user saw come from the hold being cancelled by a remembered / heard target and the look point
  then aimed straight through geometry at its last known spot.
- The killcam crouching is the play-build HumanLike archetype (ResearchBaseline, crouchDuty 0.06): a crouch roll every
  1.5 s. The fitted bot does not show it.
- The player throws grenades at enemies that just went behind cover, stands still to throw, and often throws two in a row.
  Blast damage was not logged at all (HIT rows carried the gun's name), so damage per throw cannot be compared yet.

v3i16 decisions (all behind HumanBehaviorProfile knobs that default to the old behaviour):
- With `postKillHoldFix` and `postKillHoldNoTargetMin/Max` 0.8-1.3 s, only a new enemy in view ends the post-kill hold.
- `occludedLookToRoute` turns an off-combat look point behind a wall into the last corner of the NavMesh route toward it that
  the bot can see (nudged 0.6 m toward the next corner), which is the edge the enemy would come round.
- With `threatViaRouteCorner` and `scanMinThreatSightM` 4 m, the scan's threat direction uses that corner too and is dropped when it
  faces a wall.
- The grenade knobs are `grenadeVisibleThrowScale` 0.6, `grenadeHiddenThrowScale` 1.5, `grenadeMaxDistM` 36, `grenadeFollowupProb` 0.3
  (second frag 0.6-1.1 s later), `grenadeStopSec` 0.5.
- ResearchBaseline and ProStyle `crouchDuty` goes from 0.06 / 0.04 to 0.006 (this change is not a knob; it answers the user's direct complaint).
- Logging (12.11.26.5) adds SHOT end points, HIT rows of blast damage tagged `FragGrenade` / `blast`, a `GRENADE_EXPLODE` event and
  the throw velocity vector. `K_nade_dmg_per` ignores the blast rows until human logs with the tag exist.

### v3i16 result (12-11 14:40): 63.36, below v3i14

v3i16 is v3i14 plus the look fixes and the grenade changes above. TOKEY FIT scores 63.36 (80 % 48.3-71.5), with a segment mean of 80.2 and a detector AUC of 0.925.
The new calibration (with nda4) scores v3i14 72.68.

- The look fixes worked. The time to the next target after a kill, `F_switch50`, fell from 0.26 s to 0.11 s for the bot (player 0.10), and its z from +2.01 to +0.21.
- The drop is the plausibility gate, not a broad decline. Half the segments hit it, against a quarter in v3i14. Two terms tripped it:

| Segment | HLI | Gate | Terms over z 3 |
|---|---|---|---|
| Saltworks 1 | 60.1 | 0.64 | `E_tremor` +4.2, `M_burst_ads` +3.6 |
| Deadsector 1 | 53.9 | 0.56 | `E_tremor` +4.2, `M_burst_ads` +4.1 |
| Deadsector 2, 3 | 75-78 | 0.79-0.83 | `M_burst_ads` +3.8-3.9 |
| Foundry 2 | 31.4 | 0.34 | `E_tremor` +6.0, `M_burst_ads` +4.4 |

`M_burst_ads` is the burstiness of ADS raises: the player raises sights at regular gaps (-0.26), the bot in clusters (+0.05).
It has been the top tell since v3i03.

The grenade changes add clustered throws: follow-ups 0.6-1.1 s later, and 1.5x more throws at hidden enemies.
Each throw lowers and re-raises the sights, so they are the first suspect. v3i17 tests this with v3i16 and every grenade knob at its default.

### v3i17 result (12-11 14:55): 77.91, new best

v3i17 is v3i16 with every grenade knob back at its default, so it carries the look fixes alone.

| | v3i14 (old best) | v3i16 | v3i17 |
|---|---|---|---|
| TOKEY FIT HLI v3 | 72.68* | 63.36 | **77.91** (80 % 66.2-84.5) |
| Segment mean | 91.6 | 80.2 | 90.9 |
| Detector AUC | 0.912 | 0.925 | **0.853** |
| `F_switch50` z | +2.01 | +0.21 | (no longer a top tell) |
| `M_burst_ads` z | +2.15 | +2.97 | +2.53 |

\* rescored under the calibration with nda4.

- The grenade changes caused v3i16's gate hits. Follow-up throws and more throws at hidden enemies cluster the bot's sight raises, and that is what `M_burst_ads` and `E_tremor` measure.
- The grenade knobs stay in the code at their defaults. A later try can change one knob at a time.
- The look fixes stay on.
- The detector now separates bot from player less well than in any earlier run (AUC 0.853).
- `M_burst_ads` is still the top tell. `D_subs_mean` (corrections within a flick) is second: bot 0.95 versus player 1.23. The pan study below targets it.

## Pan shape: how smoothly or abruptly the player pans (12-11, for v3i18)

On 12-11 the user said: "the pan looks too perfect and smooth ... can you divide up my panning? how smoothly or abruptly i do it? then apply that curve here".

The data are 3211 roaming pans from the player's four sessions against 1133 TOKEY FIT pans (v3i14 + v3i16 benches), on the 40 Hz grid.
- A pan is the A-domain definition: no enemy visible, not firing, w > 60 deg/s, at least 15 deg.
- Each pan is extended to 10 % of its peak at both ends.

The basics match:

| p50 | Player | Bot |
|---|---|---|
| Peak speed | 300 deg/s | 343 deg/s |
| Amplitude | 47 deg | 52 deg |
| Duration | 0.33 s | 0.33 s |

The shape does not:

| | Player | Bot |
|---|---|---|
| Corrective pans (2+ speed peaks) | **22 %** (10 % under 30 deg, 25 % above) | 13 % at every size |
| Mean speed curve, plateau | 0.71 of the peak (flatter) | 0.79 (clean bell) |
| Speed noise inside a pan, p10 / p50 CV | 0.16 / 0.25 | 0.11 / 0.22 |
| Pitch wobble (pitch speed / yaw speed) | 0.089 | 0.063 |
| Start / stop time (10-90 %), p90 | 0.29 / 0.33 s | 0.21 / 0.26 s |

The player's pans fall into four styles. These are their shares by pan size:

| Style | Rule | < 30 deg | 30-90 deg | > 90 deg |
|---|---|---|---|---|
| Smooth | one speed peak | 0.63 | 0.49 | 0.64 |
| Corrective | 2+ peaks; first burst weaker (0.64 of peak), long second part | 0.10 | 0.25 | 0.25 |
| Abrupt | start or stop within 0.05 s, or > 20 000 deg/s² | 0.23 | 0.09 | 0.05 |
| Snap | under 0.25 s and over 400 deg/s | 0.04 | 0.16 | 0.06 |

**v3i18 applies this.** `panStyleMix 1` gives each roaming pan one of the four styles, drawn from these shares, with the player's median speed curve for that style. These are the 11-point curves in `BotController.PanStyleSpeed`.
- The duration comes from the curve's peak-to-mean ratio, so the drawn peak speed is kept.
- Corrective pans peak at 0.7 of it (`panCorrectiveSpeed`), as the player's do: 206 versus about 300 deg/s.
- `panRateNoise 0.12` makes the pan's clock run at an AR(1)-jittered rate (tau 50 ms). That adds speed noise but still lands on target.
- `panPitchWobbleFrac 0.01` adds a sine of 0.8-2 cycles to the pitch during the pan, zero at both ends.
- With `panStyleMix 0` (the default) the old minimum-jerk path is unchanged.

The scripts and per-pan tables are `pan_shape.py`, `human_pans.csv` and `bot_pans.csv`. They are in the session scratchpad, not the repo; the numbers above are the record.

A read-only review (claude-sonnet-5-5) before the build changed four things:
- Styled pans are not time-warped again by the old random skew. The player's curves already hold their own timing, and the skew moved the peak speed 20-40 % off the drawn one.
- After a corrective-style pan, the old post-pan correction is not rolled, so the second sub-movement is not counted twice.
- The pitch wobble is clamped to the pitch limits (-30 to 40 deg).
- The style roll is scaled by the row sum; the 30-90 deg row is rounded to 0.99.

Two effects are left as they are:
- A styled pan never takes the old dual-sub-movement shape. At `panStyleMix 1` the corrective style (22 %) replaces it.
- The second swipe of a split pan rolls its style from its own size, which leans slightly toward the small-pan shares.

### v3i18 result (12-11 17:22): 72.08, below v3i17

v3i18 is v3i17 plus the pan styles (build 12.11.26.6). The TOKEY FIT HLI v3 is 72.08 (80 % interval 58.0-80.4), with segments at 86.3 and a detector AUC of 0.882. v3i17 (77.91) stays best.

The pan styles had the intended effect. Most look-around terms moved toward the player:

| Term | v3i17 bot | v3i18 bot | Player |
|---|---|---|---|
| Pan peak speed p50 (deg/s) | 335 | 318 | 283 |
| Pan duration p50 (s) | 0.213 | 0.200 | 0.200 |
| Turn speed p90 (deg/s) | 216 | 200 | 168 |
| Look-while-moving p50 (deg/s) | 37.0 | 41.6 | 45.0 |
| Sprint turn speed p90 (deg/s) | 170 | 142 | 145 |

The plausibility gate removed the gain. `E_tremor` (4-12 Hz over 0.5-4 Hz yaw-speed power while tracking) went over z 3 in 5 of 12 segments (+6.9, +4.5, +3.2, +3.0, -3.5); v3i17 had none. The worst segment fell to 29.6.

"Tracking" uses the telemetry's view check: an enemy in view, crosshair within 45 deg. It includes moments when the bot has not noticed that enemy yet and is still panning. There, the jittered pan clock (`panRateNoise`) and the sharper style curves put power in the tremor band.

**Decision.**
- v3i19 is v3i17 plus the sights fix below, for a clean read on the top tell.
- v3i20 is the winner plus the style curves only (`panRateNoise 0`, `panPitchWobbleFrac 0`).

## Sight raises: what gives the bot away (12-11 17:30, for v3i19)

`M_burst_ads` has been a top-two tell since v3i03, with z +2.53 in v3i17 and +2.34 in v3i18. The player's raises come at regular gaps (burstiness -0.26), the bot's at random (0.00). Measured on the player's 80 segments against v3i17's 12 TOKEY FIT segments:

| Per 120 s segment | Player | Bot |
|---|---|---|
| Sight raises | 18 | 30 |
| Gap between raises p10 / p50 | 1.85 / 6.04 s | 0.48 / 2.35 s |
| Re-raised within 0.3 s of lowering | 3 % | 27 % |
| Raised with no enemy in view | 13 % | 41 % |
| Raised with no shot within 1 s | 5 % | 34 % |
| Hold p50 | 1.22 s | 0.71 s |

Inside fights (3+ shots less than 2.5 s apart) they already match:

| | Player | Bot |
|---|---|---|
| Raises per fight | 1.26 | 1.36 |
| Fights mixing hip and sights | 23 % | 17 % |
| Lowered after losing sight, p50 | 0.50 s | 0.49 s |

The extra raises are outside fights. They have the same shape: the sights drop for about 0.12 s and come straight back. Most happen while the target slips behind cover. The bot's own vision (a 110 deg cone, LOS to head or chest) flickers "visible" there, while the telemetry's stricter check already says out of view.

- Of the bot's no-enemy-in-view raises, 60 % have the crosshair more than 60 deg off the nearest enemy and 67 % have no line of sight at all.
- Almost none come while reloading, firing or after a kill; 47 % are re-raises within 0.3 s.
- The player's no-enemy-in-view raises are recent (last seen 0.36 s before), and 72 % lead to a shot.

A read-only code map (one claude-sonnet-5-5 agent) found where the blips come from:
- the 12 deg aim-error gate has no hysteresis and is used both to raise and to keep;
- not-visible counts as 180 deg off;
- `holdAdsBriefLoss` can start a raise at a target out of sight;
- the 0.35 s lost-sight cut and min-hold expire between flickers.

**v3i19 knobs** (all default off):

| Knob | v3i19 | Does |
|---|---|---|
| `adsNoRaiseUnseen` | true | No raise starts while the target is out of sight; sights already up may stay. |
| `adsLowerDebounceSec` | 0.2 | Sights come down only after the bot has wanted them down for 0.2 s, so a blip is not a lower. Not during reloads, slides, Retreat or Flank, and not once the target is lost (the 0.35 s lost-sight cut decides; that already matches the player's 0.5 s). |
| `adsReRaiseGapSec` | 0.35 | After the bot itself lowers the sights, no new raise for a lognormal gap (median 0.35 s, clamped 0.08-1.5 s). A reload, sprint or slide taking them down does not count. |
| `adsErrKeepDeg` | 30 | Sights already up tolerate 30 deg of aim error before the gate drops them (raises still need 12). |

Three cases are exempt from the two raise blocks: a live burst (firing or shots left, so a burst never goes to the hip with ADS burst sizes), forced ADS, and peek or ambush micro-steps that raise on purpose. The min-hold cannot re-raise past them.

The review before the build (2 claude-sonnet-5-5 agents) found four problems in the first version, all fixed:
- the min-hold re-raised past the gates;
- the refractory sent whole bursts to the hip with ADS-sized bursts;
- the debounce delayed sprint starts after a target was lost;
- peek steps lost their pre-raise.

A second check (1 agent, claude-sonnet-5-5) confirmed the fixes, and that the old path is unchanged with the knobs off. It left two small notes:
- A weapon switch can also start the re-raise gap.
- A reload requested later in the same frame can keep the sights up for one frame.

The build is 12.11.26.7.

The scripts are `ads_rhythm.py`, `ads_fight.py`, `ads_vis.py`, `ads_unseen.py` and `ads_blip.py`. They are in the session scratchpad, not the repo; the numbers above are the record.

### v3i19 result (12-11 17:38): 73.54, below v3i17

v3i19 is v3i17 plus the sight-raise knobs (build 12.11.26.7). The TOKEY FIT HLI v3 is 73.54 (80 % interval 58.3-81.0), with segments at 89.8 and a detector AUC of 0.893.

The sights fix worked:
- `M_burst_ads` z went from +2.53 to +1.28 (bot -0.129, player -0.263); it is no longer a top tell.
- The M domain rose from 0.87 to 0.94.
- The close-range ADS share moved toward the player (from 0.59 to 0.76, player 0.83).

It broke target switching. `F_switch50` went from 0.09 to 0.35 s (player 0.10, z +3.05), and acquisition error rose. The cause is `adsErrKeepDeg 30`: sights kept up through a flick to the next target, and the bot turns at 0.6x speed when aimed.

`E_tremor` again went over z 3, both ways (-5.5, +4.4, -3.2), in 3 segments, without the pan styles. It is a noisy term per segment; v3i17 having none was partly luck.

v3i20 is v3i19 with `adsErrKeepDeg 0`.

### v3i20 result (12-11 17:49): 74.72, below v3i17

v3i20 is v3i19 without `adsErrKeepDeg` (the sights drop at the old 12 deg aim error again).

| | v3i17 | v3i19 | v3i20 |
|---|---|---|---|
| HLI v3 | **77.91** | 73.54 | 74.72 |
| 80 % interval | 66.2-84.5 | 58.3-81.0 | 57.9-82.1 |
| Segment mean | 90.9 | 89.8 | **93.2** (best so far) |
| Detector AUC | 0.853 | 0.893 | 0.904 |

- Dropping `adsErrKeepDeg` fixed the weapon-switch term it had broken in v3i19, and the segment mean is the best of any run. Only 3 of 12 segments have a gate hit: E_tremor -4.2, D_subs_mean -3.2, D_over_rate -3.4.
- The detector holds the score down. At AUC 0.904, C is 0.213 and even perfect segments would give about 83.
- The detector now leans on `back` and `fwd` (weights 0.14 and 0.13), then `key_S` and `look_move`.

**Decision.** The segments are good enough. From here every iteration targets the detector's features, starting with the movement keys (below). v3i21 builds on v3i20 (best segments). The v3i17 profile stays the shipped one until a run beats 77.91.

## The detector caps the score: movement keys in fights (12-11 17:45)

The detector factor C limits HLI v3 whatever the segment scores are. At AUC 0.85-0.89, even perfect segments give about 83-85; 90 needs AUC around 0.75 or lower.

Single-feature AUCs of the window classifier's inputs (player 672 windows, v3i19 100):

| Feature | Player p50 | Bot p50 | AUC |
|---|---|---|---|
| `fwd` (forward move input) | 0.38 | 0.54 | 0.73 |
| `key_W` (W only) | 0.17 | 0.27 | 0.70 |
| `look_move` (move direction versus view) | 50 deg (p75 89) | 44 deg (p75 47) | 0.69 |
| `fire` share | 0.29 | 0.22 | 0.68 |
| `w90` | 114 deg/s | 146 deg/s | 0.67 |
| `ammo_mean` | 20.5 | 23.4 | 0.65 |

The movement keys explain the first three. The table gives the share of time:

| | Player W / W+AD / AD only / S / none | Bot W / W+AD / AD only / S / none |
|---|---|---|
| Fighting, sights up | 0.06 / 0.02 / 0.47 / 0.08 / 0.37 | 0.15 / 0.16 / 0.36 / 0.01 / 0.31 |
| Fighting, any | 0.10 / 0.10 / 0.47 / 0.08 / 0.25 | 0.18 / 0.19 / 0.34 / 0.03 / 0.26 |
| Roaming | 0.20 / 0.20 / 0.34 / 0.09 / 0.17 | 0.23 / 0.24 / 0.22 / 0.12 / 0.19 |
| Sprinting | 0.46 / 0.54 / 0 / 0 / 0 | 0.58 / 0.41 / 0 / 0 / 0 |

With sights up the player almost never pushes forward (8 % versus the bot's 31 %). They strafe on pure A/D (moving at 90 deg to the view, hence `look_move` p75 89 deg), stand, or back off with S. The bot walks toward or around its target with W held while strafing, which is diagonal (45 deg).

The fight key mix is the next big change, after v3i20.

**S (back) is a tell on its own (v3i20, `s_where.py`).**

| | Player | Bot v3i20 |
|---|---|---|
| 10 s windows with any S | 52 % | 86 % |
| S share per window, p50 / p90 | 0.018 / 0.236 | 0.043 / 0.161 |
| Fighting: S alone / S+A-D | 0.068 / 0.013 | 0.018 / 0.024 |
| Sights up: S alone / S+A-D | 0.069 / 0.009 | 0.003 / 0.006 |
| Roaming: S alone / S+A-D | 0.068 / 0.018 | 0.036 / 0.097 |
| S press length p50 / p90, fighting | 0.47 / 1.86 s | 0.12 / 0.54 s |
| S press length p50 / p90, roaming | 0.38 / 1.23 s | 0.23 / 0.59 s |

- The player backs off on purpose: long presses of S alone, in about half the windows.
- The bot taps S briefly in almost every window, mostly as S+A or S+D while roaming. These taps happen when the path runs behind and to the side of where it is looking, and the 8-way key snap turns that into a back diagonal.
- Adding S in fights alone would thus make the `back` feature worse. The short taps have to go as well.

Why the bot holds W in fights (code map, 1 agent, claude-sonnet-5-5):

1. In Engage, the destination is the target's last known spot whenever the target is hidden, beyond 1.15 x the desired range, or the bot is pressing.
2. The strafe blend keeps that path move under the strafe: `worldMove * 0.60 + right * strafeDir * 1.00`.
3. The 8-way key snap in GetInput turns "path plus strafe" into W+A or W+D, and "path, no strafe" into W.
4. Only the fall-back-to-reload step and the low-aggression back-off ever press S.

### v3i21 knobs: the movement keys (12-11 18:10, Claude claude-opus-5-5)

All off by default. With them off, the old behaviour and its random-number order are unchanged (checked by two reviewers).

**Fight key mix.** It shapes the plain A/D strafe in a visible Engage fight, not directed peeks.

| Knob | Default | What it does |
|---|---|---|
| `fightFwdKeepProb` | 1 | Each strafe segment draws one number. If it is at or above this threshold, the path's forward push is removed (A/D only or standing). |
| `fightFwdKeepProbAds` | -1 (= the above) | The threshold while the sights are up. The draw is per segment, and the threshold follows the sights, so W is let go as they come up. |
| `fightBackProb` | 0 | Chance a segment backs off instead. Only when nothing is within 1.5 m behind (wall, clip or navmesh edge). |
| `fightBackSideProb` | 0.5 | Chance a back-off also presses A or D. Otherwise it is S alone. |
| `fightStripStrafeProb` | 0 | Chance that a stripped segment that would have been W alone strafes instead of standing. |

The mix runs after the strafe blend and the micro-steps, so neither can add W back. It is skipped in three cases:
- while sprinting, so a visible dash keeps its W;
- beyond the gun's effective range, where the bot must close in;
- while braking for a shot.

A hit ends a back-off (the bot dodges sideways). A wall that comes within range during a back-off turns the rest of the segment into A/D only.

**S filter at the key snap.** It skips deliberate back-offs (the fight back-off, fall-back-to-reload) and the Retreat and Flank goals.

| Knob | Default | What it does |
|---|---|---|
| `backKeyMinSec` | 0 | S goes down only after the move has wanted it this long. Until then the S is dropped, leaving A/D or nothing. A break shorter than 0.1 s does not restart the wait. |
| `backKeyAloneProb` | 0 | Per S press: hold S alone instead of S+A or S+D. Only when there is room straight behind. |

**Reviews** (claude-sonnet-5-5):

| Round | Agents | Findings (all fixed) |
|---|---|---|
| `wo2x2espr` | 2 | Stale draws reused in peeks; W flicker; S jitter at walls; no dodge when hit; no closing at range |
| `w5f4tgbos` | 2 | S alone into walls; S press restarted by one-frame breaks; a blocked back-off restored W; stale S timer in aim lab; off-navmesh probe |

The second round also traced the telemetry path. `input.move` after the key snap is what `ExperimentTelemetryRecorder` logs as `raw_wasd` and `move`, so the filtered keys are what the detector sees.

v3i21 values (on v3i20), from the player's numbers:

| Knob | Value | Player's number |
|---|---|---|
| `fightFwdKeepProb` | 0.5 | W share in fights: 20 % |
| `fightFwdKeepProbAds` | 0.2 | W share with sights up: 8 % |
| `fightBackProb` | 0.10 | S in fights: 8 % |
| `fightBackSideProb` | 0.15 | S+A/D is about 16 % of their S |
| `fightStripStrafeProb` | 0.5 | - |
| `backKeyMinSec` | 0.25 | - |
| `backKeyAloneProb` | 0.8 | - |


### v3i21 result (12-11 18:05): 80.60, new best

| | v3i17 | v3i20 | v3i21 |
|---|---|---|---|
| HLI v3 | 77.91 | 74.72 | **80.60** |
| 80 % interval | 66.2-84.5 | 57.9-82.1 | 69.5-87.0 |
| Segment mean | 90.9 | 93.2 | **94.1** |
| Detector AUC | 0.853 | 0.904 | **0.848** |

The movement keys moved toward the player's.

| Fighting (share of time) | W | W+A/D | A/D only | S | none |
|---|---|---|---|---|---|
| Player | 0.10 | 0.10 | 0.47 | 0.08 | 0.25 |
| Bot v3i20 | 0.18 | 0.19 | 0.34 | 0.03 | 0.26 |
| Bot v3i21 | 0.12 | 0.17 | 0.37 | 0.05 | 0.28 |

- With sights up the bot now holds W 10 % (alone) and 14 % (with A/D), against 15 % and 16 % before; the player holds it 6 % and 2 %.
- Windows with any S fell from 86 % to 61 % (player 52 %).
- S presses in fights are now mostly S alone (0.035 versus 0.012 S+A/D). They are still short: p50 0.16 s against the player's 0.47 s. The 0.25 s wait drops the short taps, but what is left is the tail of a longer wish.
- `back` and `key_S` left the detector's top five. It now uses `w90` 0.09, `fwd` 0.07, `pitch_mean` 0.07, `ammo_mean` 0.07 and `trk_still` 0.07.
- The gate hit 3 of 12 segments (M_burst_ads +3.5 and +3.2, A_hi_band -3.9). All other segments score 94-99.

Single-feature AUCs after v3i21 (player p50 versus bot p50):

| Feature | Player | Bot | AUC |
|---|---|---|---|
| `w90` (90th percentile turn speed) | 114 deg/s | 153 deg/s | 0.67 |
| `fwd` | 0.38 | 0.51 | 0.66 |
| `hi_band` (high-frequency share of the aim) | 0.179 | 0.136 | 0.64 |
| `err50` | 4.5 deg | 2.7 deg | 0.62 |
| `fire` share | 0.29 | 0.24 | 0.62 |
| `look_move` | 50 deg (p75 89) | 45 deg (p75 57) | 0.61 |
| `ammo_mean` | 20.5 | 22.7 | 0.61 |
| `spr_w50` (turn speed while sprinting) | 27 deg/s | 19 deg/s | 0.60 |

**Shipped.** `Data/Profiles/human_behavior_fit.json` is now v3i21, and the play build is rebuilt with it (12.11.26.8). The Turing study's recorded TOKEY FIT bots are now the v3i21 bench matches (`TOKEYFIT_v3i21`, which replaces `TOKEYFIT_v3i17`).

**Next (v3i22).** The bot turns faster at the top end (`w90`, `w99`, `jerk90`) but with less high-frequency jitter (`hi_band`), and it pans less while sprinting. The prepared pan-curve candidate (the player's pan styles without rate noise or pitch wobble) goes on v3i21 first. Its v3i18 run moved the pan peak from 335 to 318 deg/s (player 283), but the tremor gate fired in 5 of 12 segments (styled pans while an unnoticed enemy was in view count as tracking). This candidate drops the rate noise and the pitch wobble, to test whether the pan curves alone keep the gain without that cost.


### v3i22 result (12-11 18:18): 80.77, best by a hair

v3i22 is v3i21 plus the player's pan curves: `panStyleMix` 1, with no speed noise and no pitch wobble.

| | v3i21 | v3i22 |
|---|---|---|
| HLI v3 | 80.60 | **80.77** |
| 80 % interval | 69.5-87.0 | 69.9-86.8 |
| Segment mean | 94.1 | 93.3 |
| Detector AUC | 0.848 | **0.839** |

- The two are the same within noise. The pan curves cost no gate hits of their own: the three gated segments are E_tremor -4.0 and M_burst_ads +3.6 / +3.1, the same two terms as in earlier runs.
- `fwd` has left the detector's top five. It now uses `w90` 0.09, `pitch_mean` 0.07, `fire` 0.06, `spd90` 0.06, `vis` 0.05.
- **Shipped.** v3i22 is the best number and carries the pan feel the user asked for, so `Data/Profiles/human_behavior_fit.json` is v3i22. The play build 12.11.26.8 has the same code, so its profile and its recorded TOKEY FIT bots (`TOKEYFIT_v3i22`) were swapped in place without a rebuild.

**Turn speed: what `w90` sees** (`w90_ctx.py`, turn speed in deg/s):

| | Player p90 | Bot p90 | Player p99 | Bot p99 | Player share > 150 | Bot share > 150 |
|---|---|---|---|---|---|---|
| Fighting | 75 | 96 | 316 | 356 | 3.9 % | 5.8 % |
| Fighting, sights up | 22 | 36 | 70 | **201** | 0.2 % | 1.8 % |
| Roaming | 186 | 238 | 582 | 566 | 12.8 % | 16.2 % |
| Sprinting | 146 | 172 | 431 | 439 | 9.5 % | 12.2 % |

- The bot turns faster at the top end everywhere.
- The gap is widest with the sights up. The player almost never turns faster than 150 deg/s while aiming down sights (99th percentile 70 deg/s); the bot does nine times as often.
- Its aim is also smoother: the high-frequency share `hi_band` is lower when roaming (0.12 versus 0.16) and much lower when sprinting (0.08 versus 0.16).

**Next (v3i23).** The turning study below covers it.

## Turning: what makes the bot's turn speed high (12-11 18:25, for v3i23)

Two questions were measured on v3i22 (`turn_study.py`, `roam_pans.py`).

**1. Whether the bot's pans are faster than the player's at the same size.** They are not. The table gives the peak speed by pan size (roaming, p50, deg/s):

| Pan size | Player | Bot | Bot / player |
|---|---|---|---|
| 15-30 deg | 199 | 204 | 1.02 |
| 30-60 deg | 340 | 317 | 0.93 |
| 60-90 deg | 490 | 464 | 0.95 |
| 90-150 deg | 631 | 549 | 0.87 |

Scaling the pan speed (`scanMainSeqK`) would be the wrong fix. The bot's pans are bigger:

| Roaming | Player | Bot |
|---|---|---|
| Pans per minute | 61 | 65 |
| Pan size p25 / p50 / p75 / p90 | 23 / 36 / 62 / 92 deg | 27 / 44 / 72 / 98 deg |
| Degrees panned per minute | 2853 | 3482 (+22 %) |
| Share of roaming time in a pan | 0.20 | 0.24 |

Peak speed grows with size, so bigger pans lift `w90`. The scan draws each pan's end point from the player's view-offset shares around the path. Two draws that land on opposite sides make a big pan. `scanTurnCost` (1.0 in the fit) charges for the turn when it picks between candidates.

**2. What the bot's fast turns are with the sights up.**

| Sights up | Player | Bot |
|---|---|---|
| Frames turning > 150 deg/s | 153 | 294 (in about a sixth of the time) |
| ... with an enemy in view | 78 % | 49 % |
| ... aim error over 45 deg | 11 % | 38 % |
| ... within 0.3 s of a raise | 16 % | 35 % |
| Turns over 45 deg still sights up at their peak | **8 %** | **79 %** |

The player drops the sights for a big turn. Their fast sights-up moments are tracking: following an enemy in view, often while firing. The bot keeps its sights up through big turns (post-kill hold, brief-loss hold, the lowering debounce and the min-hold all keep them up) and raises them mid-turn.

### v3i23 knobs: sights down for big turns (12-11 18:25, Claude claude-opus-5-5)

Both are off by default. Both are skipped with forced ADS, during a micro ADS peek, and while tracking a visible enemy (firing, or less than 10 deg to go).

| Knob | Default | What it does |
|---|---|---|
| `adsDropTurnDeg` | 0 | With the sights up, a turn with more than this still to go (yaw) takes them down. It also cancels the min-hold. |
| `adsTurnRateLimit` | 0 | While the view turns faster than this (deg/s), the sights come down and no raise starts. |

v3i23 is v3i22 plus `adsDropTurnDeg` 45, `adsTurnRateLimit` 150 and `scanTurnCost` 1.4 (from 1.0, for smaller pans). All three aim at the turn-speed features (`w90`, `w99`).

**Review** (`w65sdkn5d`, 2 agents, claude-sonnet-5-5). It found three bugs, all fixed before the build:

| Bug | Effect | Fix |
|---|---|---|
| In scan mode the "turn still to go" was the offset to the path, not the pan in progress | A bot looking around while standing still dropped its sights | Use the yaw left in the pan in progress, 0 at rest |
| The size gate acted only with the sights up | Sights flapped up and down mid-turn, and could rise with 40 deg still to turn | The gate also blocks raises; a 0.15 s latch stops the flapping |
| A live burst counted as tracking | A flick to the next target mid-burst stayed sights-up | Tracking is only a visible enemy within 10 deg |

The review also corrected the expectation. The bot's turn speed does not depend on its sights, except a 0.6x factor on casual and scan flicks with the sights up. As a result, the sights-down rule moves fast moments out of sights-up time, but it does not slow the bot's turning, and a big casual turn from the hip can even run faster.

Fast sights-up frames are only about 0.4 % of all frames, while `w90` counts all of them, so the pan-size change (`scanTurnCost`) is the main lever on `w90`. The sights rule fixes a visible tell (79 % versus 8 % of big sights-up turns keep the sights up). The verify pass (`wuqqmqwl3`, 1 agent) confirmed the fixes and found three remaining points:

- **Mid-spray drop.** The tracking exemption (within 10 deg) would drop the sights mid-spray on a close, strafing enemy. The player keeps the sights up through 10-45 deg of lag: 46 % of their fast sights-up frames. This was fixed before the bench: firing at a visible enemy with less than `adsDropTurnDeg` to go also counts as tracking. Bench build 12.11.26.9 was rebuilt with the fix.
- **Raise after a turn.** A turn-drop counts as a chosen lower, so the v3i19 re-raise gap delays the next raise after the turn. This is kept, because the player raises once the turn is done, and a live burst skips the gap.
- **Post-kill hold.** A big turn after a kill now ends the post-kill sights hold. This is kept, since the player does the same.

The scripts are `windows_cmp.py`, `strafe_keys.py`, `s_where.py`, `w90_ctx.py`, `turn_study.py`, `roam_pans.py`, `w_shape.py`, `pan_sim.py`, `pitch_ctx.py`, `pitch_since.py`, `pan_state.py`, `pan_state2.py`, `fire_ctx.py` and `gates.py` (session scratchpad).

### v3i23 result (12-11 18:40): 76.41, below v3i22

| | v3i22 | v3i23 |
|---|---|---|
| HLI v3 | **80.77** | 76.41 |
| 80 % interval | 69.9-86.8 | 62.6-83.3 |
| Segment mean | 93.3 | 92.7 |
| Detector AUC | **0.839** | 0.885 |

**The sights rule did its job** (`turn_study.py`):

| Sights up | Player | v3i22 | v3i23 |
|---|---|---|---|
| Turns over 45 deg still sights up at their peak | 8 % | 79 % | **0 %** |
| Turn speed p99 (deg/s) | 70 | 201 | 148 |
| Fast frames (> 150 deg/s) with an enemy in view | 78 % | 49 % | 100 % |
| Fast frames within 0.3 s of a raise | 16 % | 35 % | **88 %** |

- Big turns now happen from the hip, as the player does them. The fast sights-up frames that remain are almost all the first moments of a raise: the sights come up while the view is still catching the target. The player raises after the view has settled.
- **`scanTurnCost` 1.4 changed nothing.** Pan size p50 was 45 deg (v3i22 44, player 36) and the bot panned 3707 deg/min (v3i22 3482, player 2853). The turn cost only picks between a few candidate end points, and the candidates are already far apart.
- The detector's top five are `w90` (bot 144, player 114), `ammo_mean` (23.1 versus 20.5), `trk_still` (0.21 versus 0.18), `roam_w50` (16.8 versus 21.0) and `err50` (3.3 versus 4.5).
- The gate hits are M_burst_ads +3.6 and E_tremor +3.2 / +3.3 / +3.8.
- v3i22 stays best and shipped. The run is within the noise of v3i22 on the segments, but the detector found it easier (AUC 0.885).

**What the two runs say together.** The bot's turn-speed profile has the wrong shape, not only the wrong top end. Its median roaming turn speed is lower than the player's (`roam_w50` 16.8 versus 21.0, sprinting 19.7 versus 27.3) while its 90th percentile is higher. The bot holds the view still between pans and then makes big, fast pans. The player keeps the view moving at a moderate speed and makes smaller pans. Fixing only the top (smaller pans) or only the bottom (drift) would leave the other half as a tell.

## Pan size and view pitch (12-11 18:49, for v3i24)

**Where the turn-speed gap is** (`w_shape.py`, share of time in each speed band, deg/s, pooled over all frames):

| Roaming on foot | 0-3 | 3-10 | 10-20 | 20-40 | 40-80 | 80-150 | 150-300 | > 300 |
|---|---|---|---|---|---|---|---|---|
| Player | 27.5 | 12.4 | 10.4 | 13.0 | 13.7 | 10.3 | 7.5 | 5.3 |
| Bot v3i22 | 30.1 | 12.7 | 9.5 | 10.9 | 11.1 | 9.5 | 8.9 | 7.2 |
| Bot v3i23 | 29.5 | 12.6 | 7.5 | 11.0 | 12.7 | 9.5 | 9.8 | 7.5 |

- The bot has too little time at 20-80 deg/s and too much above 150. Its calm stretches between pans look like the player's (median 0.23 s for both, same speeds inside), so slow drift is not what is missing.
- Sprinting and tracking are close to the player's; the gap is in roaming on foot.

**Why the pans are big.** The scan picks each pan's end by drawing a fresh offset from the player's time-share table (where they look relative to the run direction). The walking table is lumpy: 13 % within 15 deg of the path, 30 % at 30-60 deg and 35 % at 75-105 deg, on either side. Independent draws keep the right time shares, but a pan often jumps from one lump to another, or across the path to the other side. An offline model of the choice (`pan_sim.py`, the shipped table and settings) plans pans with a median of 51 deg (mean 63). `scanTurnCost` 1.4 brings that only to 46. The player's measured pans fit a lognormal with median 36 deg and sigma 0.73 (p25 23, p75 62, p90 92). The player moves to a direction **near** where they look now.

**The change (v3i24): step pans.** With probability `scanPanStepProb` a pan steps from the current view by a size drawn from the player's lognormal, to the side that is more open and lands on a more common offset (score: openness + `scanPanStepPriorWeight` x ln(time share)). The rest are the old independent draws, which keep the far offsets and the look behind reachable. The model's results:

| Rule | Planned pan p25 / p50 / p75 / p90 (deg) | Mean | Offset shares versus the player's (distance, 0 = same) |
|---|---|---|---|
| Now (independent draws) | 31 / 51 / 88 / 125 | 63 | 0.044 |
| `scanTurnCost` 1.4 (v3i23) | 28 / 46 / 76 / 106 | 56 | 0.054 |
| Steps only | 21 / 35 / 54 / 84 | 43 | 0.127 (loses the look behind) |
| **75 % steps, 25 % draws** | 22 / 38 / 63 / 100 | 49 | 0.098 |

| Knob | Default | v3i24 |
|---|---|---|
| `scanPanStepProb` | 0 (old) | 0.75 |
| `scanPanStepMedianDeg` | 36 | 36 |
| `scanPanStepSigma` | 0.8 | 0.8 |
| `scanPanStepPriorWeight` | 1 | 1 |
| `engageUnseenPitchFrac` (see below) | 0 (old) | 0.4 |

The expected effects are smaller roaming pans, about a quarter fewer degrees panned a minute, and a lower `w90`. The offset shares move a little toward the path (in the model the 0-15 deg share rises from 14 % to 17 %), so `A_yaw_cover10` (z +1.66 now) may rise.

**View pitch: why the look-down setting did not move it** (`pitch_ctx.py`, `pitch_since.py`; pitch in deg, + = down). The detector's `pitch_mean` (player 3.56, bot 2.71) and `A_pitch50` (4.30 versus 2.08) say the bot looks too level. Raising `offCombatPitchDownDeg` from 6 to 7 (v3i12, v3i13) did not help. Walking, with no enemy in view:

| Since an enemy was last in view | Player share of walking time | Player pitch p50 | Bot share | Bot pitch p50 |
|---|---|---|---|---|
| 0-1 s | 40 % | 3.7 | 47 % | 1.6 |
| 1-3 s | 45 % | 5.0 | 38 % | 2.0 |
| 3-6 s | 12 % | 5.9 | 12 % | 3.9 |
| 6-15 s | 3 % | 13.9 | 4 % | 5.2 |

Most walking happens soon after a sighting. Then the bot's goal is still Engage, so it looks level at the last known spot, and the look-down offset (applied only off combat) never runs. With the new knob `engageUnseenPitchFrac` (default 0), that share of the off-combat look-down (per-bot bias plus wander) also applies while the bot hunts an enemy out of view. v3i24 uses 0.4, about +2.4 deg.

**v3i24 = v3i22 + step pans + `engageUnseenPitchFrac` 0.4.** The v3i23 sights rule stays off. The two changes touch different features (turn speed, pitch), so the run's feature tables show which one moved what.

**Review** (`wi0za6inj`, 2 agents, claude-sonnet-5-5; correctness and in-game behaviour) found no bugs. Both agents found that a boxed-in step pan fell back to a full-size fresh draw; it now sets the walls flag first, so the fallback halves its offset as before. Two notes are kept: step pans start from the landed view (a pan starts only at rest), and in sprint the 60 deg limit trims outward steps, so sprint pan sizes need a check after the run.

The pitch change had its own review (`wm8jqifhc`, 1 agent, claude-sonnet-5-5). Nothing later in the aim code overwrites the pitch in this state, and the jump when the enemy reappears is at most about 2.4 deg, well under the 22 deg casual-flick threshold. One risk was fixed before the build: a grenade throw aims at an arc above the last known spot, and the look-down would have dropped it 0.8-1.2 m at 20-28 m. Throws are now excluded.

### v3i24 result (12-11 19:03): 79.92, level with v3i22

| | v3i22 | v3i24 |
|---|---|---|
| HLI v3 | **80.77** | 79.92 |
| 80 % interval | 69.9-86.8 | 68.8-86.3 |
| Segment mean | 93.3 | 91.7 |
| Detector AUC | 0.839 | **0.835** (lowest yet) |

**The look-down worked.** Walking pitch p50 within 1-3 s of a sighting went from 2.0 to 3.7 deg (player 5.0); within 1 s from 1.6 to 2.4 (player 3.7). `A_pitch50` moved from z -1.28 to -0.50, and `pitch_mean` left the detector's top features. `A_yaw_cover10` also improved (z +1.66 to +1.05).

**The step pans barely moved the pans** (`pan_state.py`, roaming pans by state):

| Roaming | Player | v3i22 | v3i24 |
|---|---|---|---|
| Walking, enemy seen < 3 s ago: share of roam time | 52 % | 52 % | 48 % |
| ... pans a minute, size p50 / p90 (deg) | 58, 36 / 94 | 61, 46 / 99 | 65, 44 / 108 |
| Walking, enemy seen >= 3 s ago: pans a minute, size p50 / p90 | 62, 37 / 99 | 73, 49 / 101 | 74, 44 / 104 |
| Sprinting: pans a minute, size p50 / p90 | 59, 30 / 70 | 58, 38 / 74 | 60, 36 / 72 |

- Where the scan runs (walking long after a sighting) the median pan fell from 49 to 44 deg. Most walking time, though, comes within 3 s of a sighting. There the bot's goal is still Engage, the scan does not run, and its view follows the brain's look points, so the step pans never act there.
- `w90` stayed at 154 (player 114).
- Two segments hit the gate: E_tremor +4.6 (Saltworks) and A_psd_slope -4.4 (TestRange). This cost the segment mean 1.6 points. Both are single-segment outliers; the median z of both terms is near 0.
- The detector's top features are `w90`, `ammo_mean` (22.6 versus 20.5), `trk_still` (0.22 versus 0.18), `hi_band` (0.13 versus 0.18), `spr_w50` (21 versus 27).
- v3i22 stays shipped. The look-down is kept for the next runs: it fixed a measured tell and cost nothing.


## Hunting after a sighting: where the extra pans are (12-11 19:08, for v3i25)

**Code map** (workflow `wp5iqzx9l`, 1 agent, claude-sonnet-5-5, read-only). The brain keeps the goal Engage only while the enemy is in view or lost less than 0.7 s ago (plus up to one 0.25 s think). After that the goal is Hunt, which is not "engaging", so the look-around scan runs. In that first second the view jumps from the enemy to the route in one casual flick, and steps under 22 deg go through the stiff combat spring. From then on the scan runs. With an enemy seen less than 3 s ago it is under a "fresh threat", and with `scanPriorUnderThreatProb` 0 every pan used the threat-weighted choice among candidates spread around the route direction. The step pans never ran there.

**Pans by state** (`pan_state2.py`, walking; pans a minute, size p50 / p90 in deg, degrees a minute):

| Walking | Share of roam time (player / bot) | Player | Bot v3i24 |
|---|---|---|---|
| < 1 s after a sighting | 25 % / 25 % | 69, 36 / 86, 3178 | 55, 38 / 93, 2722 |
| **1-3 s after** | 28 % / 23 % | **49, 37 / 103, 2480** | **76, 46 / 114, 4662** |
| >= 3 s after | 14 % / 17 % | 62, 37 / 99, 3029 | 74, 44 / 104, 4010 |
| Sprinting | 34 % / 36 % | 59, 30 / 70, 2304 | 60, 36 / 72, 2461 |

- The excess is in the scan, not in the first second. In the 1-3 s after losing an enemy the bot turns almost twice as many degrees a minute as the player.
- The player watches where the enemy went and pans less there (49 a minute) than later (62). The bot pans at one rate (76, 74). Its gap between pans is a lognormal with median `scanInterPanMedianSec` 0.5 s, about 67 pans a minute plus re-pans.

**v3i25 = v3i24 + three scan settings, profile only** (bench build 12.11.26.10; the developer had the editor open, so no build):

| Knob | v3i24 | v3i25 | Why |
|---|---|---|---|
| `scanPriorUnderThreatProb` | 0 | 0.6 | Step pans also under a fresh threat |
| `scanInterPanMedianSec` | 0.5 | 0.62 | 74 to about 62 pans a minute walking |
| `scanSprintRestScale` | 0.30 | 0.24 | Keeps the sprint gap the same (0.62 x 0.24 = 0.5 x 0.30); it also shortens sprint rests from 24 to 20 ms, which is negligible |

**Written, compiled, not yet built** (for the next build): a walking-only gap scale `scanWalkInterPanScale` and a fresh-threat gap scale `scanThreatInterPanScale` (player: 49 pans a minute 1-3 s after a sighting, 62 later), and the threat bearing as a step-pan candidate under a fresh threat. Without that candidate, a step pan reaches where the enemy went only if a step happens to land within 25 deg of it. That is why v3i25 uses 0.6 rather than 0.7. The two-agent review (`wgum41d03`) failed on the session's 5-hour usage limit (resets 22:10 ET). The owner reviewed the change inline: buffers (8 step candidates + 1 threat = 9), threat yaw guarded by `hasThreat`, default 1 leaves the old behaviour, refactor identical. The inline review found one problem, `scanSprintRestScale` also scaling sprint rests, which led to the walking-only knob. The agent review runs before that build.

**Firing, for a later run** (`fire_ctx.py`). The detector's `ammo_mean` (bot 22.6 versus 20.5 rounds) is not a weapon difference: both use the same rifle (31 rounds). The bot fires less:

| | Player | Bot v3i24 |
|---|---|---|
| Firing, share of alive time | 29.6 % | 23.7 % |
| ... with an enemy in view | 51 % | 42 % |
| ... in the first second after losing it | 27 % | 22 % |
| Rounds a minute | 181 | 170 |
| Bursts a minute | 38.5 | 33.1 |
| Burst length p50 / p90 (s) | 0.12 / 1.50 | 0.15 / 1.10 |
| Sights up while firing | 79 % | 70 % |

The player taps more and holds longer sprays. More firing would also lower the magazine and raise the reload rate (`K_reload_rate` 6.4 versus 4.8 a minute).

### v3i25 result (12-11 23:27): 78.72, below v3i24

| | v3i24 | v3i25 |
|---|---|---|
| HLI v3 | 79.92 | 78.72 |
| Segment mean | 91.7 | 90.2 |
| Detector AUC | 0.835 | 0.835 |

| Walking pans (a minute, size p50) | Player | v3i24 | v3i25 |
|---|---|---|---|
| 1-3 s after a sighting | 49, 37 | 76, 46 | 72, 48 |
| >= 3 s after | 62, 37 | 74, 44 | 70, 52 |

- The longer gap between pans barely lowered the rate (5 %). The scan's timer is not what sets the pan rate in these states; the re-pan triggers (the look direction drifting more than 15 deg from the view, or the offset passing its limit as the route turns) must be. The next step is to count which trigger starts each pan before changing more settings.
- Pans did not become smaller (the >= 3 s sample is small, 1.4 minutes).
- Three segments hit the gate: E_tremor +4.3 and +4.1 (Foundry) and A_dwell90 +4.0 (TestRange).
- The detector's top features are `err50` (bot 3.2 versus 4.5), `ammo_mean`, `w90` 151, `trk_still`, `spr_w50`.
- v3i22 stays shipped; v3i24 stays the base for the next runs.

## What the detector reads, and the trigger (12-12 00:50, for v3i26)

The detector term caps the score: with segments near 93, HLI 90 needs a detector AUC near 0.65-0.70, and it has been 0.835-0.885 since v3i21. `Tools/hli3/detector_study.py` asks what it reads. It pools the TOKEY FIT windows of v3i22, v3i24 and v3i25 (305 windows against the player's 672; pooled AUC 0.903). It then maps the bot's values of a feature group onto the player's distribution (rank-preserving, so each window keeps its order) and re-runs the detector.

| Matched to the player | Detector AUC |
|---|---|
| nothing | 0.903 |
| any one feature | 0.889-0.914 (no single tell) |
| turn speed (w90, w99, jerk90, hi_band) | 0.878 |
| fire share + magazine level | 0.877 |
| aim error (err50, trk_still) | 0.889 |
| all 19 features in six groups | **0.697** |
| all but fire + magazine | 0.811 |
| all but turn speed | 0.782 |
| all but aim error | 0.765 |

No single feature gives the bot away. The detector reads combinations, so getting under 0.70 takes several domains at once. The two biggest are fire with the magazine level, and the look direction against movement with turn speed.

**The trigger** (`Tools/hli3/fire_study.py`, v3i22 + v3i25 against the player's 37 lives):

| | Player | Bot |
|---|---|---|
| Fire share (enemy in view / not) | 0.51 / 0.11 | 0.42-0.44 / 0.08 |
| Mean magazine | 20.1 | 22.1 |
| Rounds left at reload (p50), empty reloads | 9, 28 % | 8, 20-23 % |
| Fire rate on target (< 2 deg / 2-4 deg) | 0.83 / 0.61 | 0.71 / 0.45 |
| Fire rate 15-60 deg off the target | 0.26-0.27 | 0.10-0.11 |
| Fire 0.25-0.5 s / 0.5-1 s after losing sight | 0.29 / 0.08 | 0.15 / 0.01 |
| On target, reloading | 3.9 % | 8.2 % |
| On target, in a gap of 0.2-0.6 s / > 0.6 s | 2.0 % / 12.2 % | 4.2 % / 17.5 % |
| Long presses (p90) | 1.0 s | 0.72 s |

The bot reloads at the same point as the player. It fires less: it reloads mid-fight (after a press with under a quarter of the magazine left it reloads in view 42 % of the time), pauses longer when a spray walks off the target, and lets go sooner when the target leaves view or the crosshair.

**v3i26 = v3i24 + three fire settings, profile only** (bench build `12.12.26.5`, which has the same bot code as v3i25's plus the gated threat candidate, off here):

| Knob | v3i24 | v3i26 | Aimed at |
|---|---|---|---|
| `reloadWhileVisibleProb` | 0.42 | 0.15 | on-target reloads 8.2 % versus 3.9 %, empty reloads 20 % versus 28 % |
| `burstPauseSec` | 0.45 | 0.25 | pause after a spray walks off the target (on-target 0.2-0.6 s gaps 4.2 % versus 2.0 %) |
| `triggerReleaseLagSec` | 0.16 | 0.26 | spray tails after losing sight (0.15 versus 0.29 at 0.25-0.5 s) and off-target fire |

### v3i26 result (12-12 00:57): 78.77, the same plateau

| | v3i24 | v3i26 |
|---|---|---|
| HLI v3 | 79.92 | 78.77 (80 % interval 66.8-85.3) |
| Segment mean | 91.7 | 92.7 (p10 79.8) |
| Detector AUC | 0.835 | 0.859 |

| Trigger | Player | v3i24 | v3i26 |
|---|---|---|---|
| Fire share, enemy in view | 0.511 | 0.417 | 0.454 |
| On target: firing / reloading | 0.76 / 0.039 | 0.59 / 0.085 | 0.66 / 0.078 |
| Fire 0.25-0.5 s after losing sight | 0.285 | 0.20 | 0.27 |
| Long presses (p90) | 1.0 s | 0.73 s | 0.82 s |

- Fire moved about half way to the player and dropped out of the detector's top five. The segment mean rose a point, with no gate hits.
- On-target reloading barely changed (8.5 % to 7.8 %). This suggests most of it is not the mid-fight reload roll. It is reloads that were already running when the enemy came into view.
- The detector AUC moved up by 0.024, within the run-to-run spread (v3i22 0.839, v3i24 0.835, v3i25 0.835).
- In the detector study on v3i24 + v3i26 (pooled AUC 0.877), the AUC with every group matched is 0.740. Leaving out the keys group then keeps it at 0.859: the bot moves forward more (`fwd` 0.48 versus 0.38, plain W 0.22 versus 0.165). The other gaps are fast, smooth turns (`w90` 152 versus 114 deg/s, `hi_band` 0.13 versus 0.18), little looking around while sprinting (`spr_w50` 21.8 versus 27.3) and tight, still tracking (`err50` 3.1 versus 4.5 deg). Those are the targets for v3i27.
- v3i22 stays shipped. v3i26 becomes the base, since its fire is closer to the player's at the same score.

## Keys, tracking and look offsets by game state (12-12 01:10, for v3i27)

A workflow (`wf_441ab085-b8c`, 4 read-only `claude-sonnet-5-5` agents and a critic) mapped the remaining detector gaps in code and in the v3i24 + v3i26 bench data. The turn-speed agent and the critic hit the 5-hour usage limit, so the owner checked the critic's part inline: every knob below was found at the cited line, with the claimed effect.

**Keys** (forward share 0.48 versus 0.38). The gap is not in sprinting or roaming. It sits in two states:

| Forward share | Player | Bot |
|---|---|---|
| Firing at 20-30 m / 30-40 m | 0.08 / 0.04 | 0.30 / 0.35 |
| 0-0.5 s / 0.5-1 s / 1-2 s after losing sight | 0.34 / 0.47 / 0.55 | 0.56 / 0.66 / 0.66 |
| Walking, no enemy | 0.38 (1.97 m/s) | 0.48 (2.50 m/s) |

The fight key mix only runs when the enemy is in view and within `effectiveRange` (30 m), and the far-fire strip only starts at `noForwardFireBeyondM` 35 m. As a result, at 20-35 m the bot walks at the target while it shoots. After sight is lost, the strafe branch keeps the forward push for the 2 s of `lostSightStrafeSec`. Sprint is also blocked for only 0.75 s after sight is lost (hard-coded), so the bot sprints at 1-2 s 0.38 of the time versus the player's 0.20.

**Tracking** (median error 3.1 versus 4.5 deg, still share 0.22 versus 0.18):
- Yaw noise has a range-independent floor, so far aim is too tight: at 40 m+ the error is 2.3 deg versus the player's 7.0.
- Pitch spread is 20-45 % too low.
- Moving targets are led too well (`trackingVelMatch`): 3.5 versus 5.5 deg error.
- In-zone holds (`stillDeadzoneDeg`, `stillHoldMedianSec`) add still frames.

**Looking while moving** (sprint view speed 21.8 versus 27.3, look-vs-move 45 versus 50 deg):
- The bot's sprint view moves in events: a pan flips the keys, then the view holds. The player's view moves all the time.
- The bot's key runs are half as long (0.12 versus 0.23 s).
- Step pans pull the realised sprint offsets to 0-15 deg: 51 % versus the 32 % asked for.
- The always-on jitter keeps the bot from being truly still between moves: 17 % of sprint frames under 2 deg/s versus 27 %.

**v3i27 = v3i26 + ten profile settings** (moderate versions of the agents' proposals; `holdTremorDeg` left alone because `E_tremor` has crossed the gate in both directions):

| Knob | v3i26 | v3i27 | Aimed at |
|---|---|---|---|
| `noForwardFireBeyondM` | 35 | 20 | walking at the target while firing at 20-35 m |
| `keyHysteresisDeg` | 8 | 12 | key runs 0.12 versus 0.23 s |
| `aimLowSdM`, `aimLowSdDeg` | 0.12, 0.30 | 0.20, 0.38 | pitch spread |
| `trackingVelMatch`, `trackingVelMatchMax` | 0.80, 0.95 | 0.70, 0.85 | moving-target lead |
| `stillDeadzoneDeg`, `stillHoldMedianSec` | 1.38, 0.28 | 1.2, 0.24 | still share while tracking |
| `scanOffsetPriorSprint` | 0-15 deg 0.32, 45-60 deg 0.40 | 0.24, 0.51 | sprint diagonals |
| `scanOffsetPriorWalk` | 30-60 deg 0.30, 75-105 deg 0.35 | 0.24, 0.44 | walking strafe versus diagonal |

**Queued for the next build** (each a new knob whose default keeps the old behaviour; review before building):
- `fightKeyMixLostSight` applies the fight key mix to the lost-sight strafe as well.
- `sprintLostSightHoldSec` sets the 0.75 s sprint block after sight is lost.
- `trackNoiseFarGainDegPerM`, `trackNoiseFarStartM` and `trackPitchFarGainDegPerM` add noise that grows with range past 20 m.
- `hipFireTrackNoiseScale` scales hip-fire tracking at range, where the error is 1.7 versus 3.0-3.4.
- `scanSprintJitterScale` gives still sprint rests without touching tracking tremor.
- `scanSteerStepMinDeg` and `scanSteerStepMaxDeg` give fewer, larger sprint steering moves (303 versus 215 a minute).
- `scanSprintPanStepProb` gives fewer step pans while sprinting, so offsets follow the prior.

Turn speed (`w90`, `hi_band`) is still unmapped and gets its own agent after the usage limit resets.

### v3i27 result (12-12 05:23): 87.39, a new best, to be replicated

| | v3i26 | v3i27 | Player |
|---|---|---|---|
| HLI v3 | 78.77 | **87.39** (80 % interval 79.2-92.6) | about 96 |
| Segment mean (p10) | 92.7 (79.8) | 96.0 (92.3) | |
| Detector AUC | 0.859 | 0.768 | |
| Window medians: fwd / key_W / key_AD | 0.468 / 0.209 / 0.546 | 0.464 / 0.223 / 0.496 | 0.380 / 0.165 / 0.564 |
| err50 / trk_still / pitch_sd | 2.97 / 0.206 / 3.26 | 3.07 / 0.198 / 2.80 | 4.48 / 0.183 / 3.65 |
| spr_w50 / w90 / hi_band | 22.3 / 152 / 0.141 | 19.5 / 138 / 0.122 | 27.3 / 114 / 0.179 |
| fire | 0.249 | 0.281 | 0.292 |

- This run has the best segment mean so far (96.0, p10 92.3) and the lowest detector AUC (0.768), with no gate hits.
- The window medians do not all agree. `w90`, fire and the tracking still share moved toward the player. Forward share did not move. `pitch_sd`, `spr_w50` and `key_AD` moved away.
- Part of the 8.6-point gain may therefore be bench luck. The score sits inside v3i26's 80 % interval as well.
- **v3i28 re-runs the v3i27 profile unchanged** before it is shipped.
- The detector's top features are `pitch_sd`, `hi_band`, `spr_w50`, `ammo_mean` and `w90`.

### v3i28 (12-12 05:33): the v3i27 profile again, 82.96; v3i27 ships

| | v3i27 | v3i28 (same profile) | Mean |
|---|---|---|---|
| HLI v3 | 87.39 | 82.96 (80 % interval 73.4-88.8) | 85.2 |
| Segment mean (p10) | 96.0 (92.3) | 93.2 (87.2) | 94.6 |
| Detector AUC | 0.768 | 0.807 | 0.79 |

- Both runs beat every earlier profile (v3i22 80.77, v3i26 78.77). The gain is real, at about 85 rather than 87. Two runs of one profile differ by 4.4 points, inside the bench interval.
- The detector reads different things in each run: v3i28's top features are `spr_w50`, `trk_still`, `key_S` (bot 0.015 versus 0), `w90` and `ammo_mean`.
- **Shipped.** `Data/Profiles/human_behavior_fit.json` is v3i27. The recorded TOKEY FIT bots for the Turing study are now the v3i27 bench matches (`Data/Logs/BotRecordings/TOKEYFIT_v3i27`, replacing `TOKEYFIT_v3i22`). The play build is rebuilt as `12.12.26.6`. v3i27 uses the v3i24 step-pan knobs, which the old play build `12.11.26.8` did not have.

### Turn speed: where the fast frames are (12-12 07:10, turn-speed map)

Workflow `wf_441ab085-b8c` was resumed after the usage-limit reset. The turn-speed map ran then, on the v3i24 + v3i26 benches against the player's 37 lives, at the 40 Hz grid. The critic returned an empty plan, so patch design was rerun as `wf_4e1c4a18-a45`.

The bot turns faster than 100 deg/s in 15.8 % of frames versus the player's 12.6 %. That is about 12 deg/s of `w90` per percentage point. The extra 3.2 points are:

| Where | Player | Bot |
|---|---|---|
| Roaming on foot (pans) | 6.00 % | 7.14 % |
| Roaming sprint | 2.90 % | 3.56 % |
| Enemy in view, crosshair within 45 deg | 3.28 % | 3.98 % |
| Sights up, no enemy | 0.03 % | 0.36 % |

- **Pans are too many and too big, not too fast.** Peak speed and duration at each pan size match the player (0.87-1.05x). Roaming pans run at 24 versus 20 a minute, with size p50 49 versus 44 deg and 1414 versus 1093 yaw deg a minute. In the 1-3 s after a sighting the bot turns 4111 deg a minute versus 2246, with 19 versus 8 pans over 80 deg. Neither the v3i25 gap change nor step pans fixed that.
- **Fast turns with the sights up** run at 32.4 versus 3.8 frames a minute (8.5x). Of these, 42 % come within 0.3 s of a raise. The v3i23 drop rule exempts a visible target, so a raise during a flick onto a new target still happens.
- **`hi_band` is low because the pan band is strong, not because jitter is missing.** Power at 4-12 Hz equals the player's; at 0.5-4 Hz it is 1.3-1.5x the player's. The texture also differs:
  - between moves the player's mouse is exactly still (29 % of walking and 51 % of sprinting frames at zero speed, versus the bot's 17 % and 3 %), while the bot keeps a constant rest tremor;
  - the player's pans and flicks are more often two-part (multi-peak 21 % / 27 % versus 13 % / 16 %).
- Four causes are ruled out: pan peak speed, fight flick rate and size, look-behind rate (10.2 versus 10.6 a minute) and pan reversals.

### v3i29 knobs: keys after sight is lost, fewer roam pans, a pause before raising sights (12-12 07:25, Claude claude-opus-5-5)

Designed in workflow `wf_4e1c4a18-a45` (designers and adversarial verifiers on the session model, claude-opus-5-5). The diff was then reviewed in `wf_619dc7c8-293` (the same model). Every new knob's default keeps the old behaviour and the old random draw order.

| Knob | v3i29 | Gap it targets |
|---|---|---|
| `fightKeyMixLostSight`, `fightFwdKeepProbLost` | true, 0.5 | forward share 0-2 s after sight is lost (bot .56-.66, player .34-.55) |
| `sprintLostSightHoldSec` | 1.5 | sprint 1-2 s after a loss (bot .38, player .20) |
| `adsRaiseSettleRateDps`, `adsRaiseSettleSec` | 120, 0.20 | fast turns with the sights up (8.5x the player) |
| `trackPitchFarGainDegPerM`, `trackNoiseFarStartM` | 0.05, 20 | aim error beyond 40 m (bot 2.3, player 7.0 deg) |
| `scanPanStepMedianDeg`, `scanPanStepSigma`, `scanPanStepPriorWeight` | 30, 0.65, 0.6 (was 36, 0.8, 1.0) | roam pans too many and too big |
| `scanPitchSdDeg` | 4.2 (was 3.0) | roam pitch spread (bot 3.2-4.2, player 7.3) |

The new knobs left at their defaults for v3i30 are `scanSprintJitterScale`, `scanWalkJitterScale`, `scanSteerStepMinDeg`/`MaxDeg`, `scanSprintPanStepProb`, `panCorrectiveBoost`, `trackNoiseFarGainDegPerM` (yaw), `hipFireTrackNoiseScale`.

The review findings and the changes that followed were:
- **The brain leaves Engage 0.7 s after sight is lost** (`TacticalBotBrain`, Hunt takes over). The sprint hold was written for Engage only, so it did nothing past 0.7 s. After the fix, when `sprintLostSightHoldSec` is set, the hold also covers Hunt. The old `lostSightStrafeSec` 2.0 is in effect capped at 0.7 s for the same reason.
- **The lost-sight key mix also stops at 0.7 s** for the same reason. Left as is for v3i29; if the 1-2 s forward share does not move, v3i30 extends it.
- **The settle pause blocked a raise for an imminent shot.** After the fix, a raise inside the pre-fire window is never held back.

The ship rule, set before the run, is to replicate once and to ship only if the two-run mean beats 85.2 and the AUC is 0.80 or lower. The window-median targets are `fwd` 0.43 or lower, `key_AD` 0.52 or higher, `w90` 125-130, `hi_band` 0.13 or higher, `pitch_sd` 3.2-3.4, and no new gate hits.

### v3i29 result (12-12 07:39): 85.23, level with the v3i27/v3i28 mean (confounded, see v3i31)

This run sampled at 36-57 Hz because of outside load, so its numbers are not comparable; see the v3i30/v3i31 section below.

| | v3i27 | v3i28 | v3i29 | Player |
|---|---|---|---|---|
| HLI v3 | 87.39 | 82.96 | **85.23** (80 % interval 76.1-90.9) | about 96 |
| Segment mean (p10) | 96.0 (92.3) | 93.2 (87.2) | 95.9 (93.5) | |
| Detector AUC | 0.768 | 0.807 | 0.802 | |
| fwd / key_W / key_AD / key_S | 0.464 / 0.222 / 0.496 / 0.016 | 0.438 / 0.212 / 0.548 / 0.015 | 0.341 / 0.165 / 0.592 / 0.031 | 0.380 / 0.165 / 0.564 / 0 |
| err50 / trk_still / pitch_sd / pitch_mean | 3.07 / 0.198 / 2.80 / 3.01 | 3.13 / 0.202 / 3.11 / 2.94 | 3.04 / 0.189 / 3.14 / 3.41 | 4.48 / 0.183 / 3.65 / 3.56 |
| spr_w50 / roam_w50 / w90 / w99 / hi_band | 19.5 / 20.6 / 138 / 441 / 0.122 | 23.2 / 19.7 / 138 / 423 / 0.142 | 25.5 / 20.6 / 142 / 455 / 0.135 | 27.3 / 21.0 / 114 / 395 / 0.179 |
| fire / ammo_mean / look_move | 0.281 / 21.4 / 45.5 | 0.260 / 22.4 / 45.5 | 0.260 / 21.6 / 58.8 | 0.292 / 20.5 / 49.9 |

- The key knobs worked: forward share 0.46 to 0.34 (now slightly under the player's 0.38), W share equals the player's, A/D share above it. However, S presses doubled (0.031 versus the player's 0): the lost-sight key mix backs off with S.
- `look_move` (the angle between where the bot looks and where it walks) overshot: 58.8 versus 49.9, from 45.5.
- `spr_w50`, `pitch_sd` and `pitch_mean` moved toward the player. `w90` and `w99` did not: roam pans are a little smaller, but the fast frames come from elsewhere.
- Segment mean 95.9 with the best p10 yet (93.5), no gate hits. The detector now leads with fire share, ammo, aim error, pitch spread and `w90`.
- Per the ship rule, **v3i30 re-runs this profile unchanged**. v3i29 ships only if the two-run mean beats 85.2 with AUC 0.80 or lower.

### v3i30 and v3i31 (12-12 08:03): v3i29 and v3i30 ran on a loaded machine; clean, the v3i29 profile scores 81.09

- **v3i30**, the same profile as v3i29, scored 76.07 (segments 88.8, AUC 0.857).
- Both runs sampled at 35-70 Hz instead of the usual 82-155 Hz. Saltworks frames averaged 27.8 ms versus 11.3 ms in v3i28. A 60 s probe on the same build right after ran Saltworks at 11.4 ms. The build is fine, and something else on the machine was loading it from 07:29 to 07:50.
  - It was not the saved settings: the graphics prefs were unchanged, and the bench pins quality and lighting.
  - It was not the GPU: in the probe, GPU use was 35-40 %.
  - The source was not identified.
- The turn-speed and timing terms depend on frame rate, so **v3i29 and v3i30 are not comparable** with other runs. Their rows are marked CONFOUNDED in `ITERATIONS.md`.
- **v3i31** re-ran the same profile on a quiet machine (85-155 Hz) and scored 81.09 (80 % interval 71.2-87.1), with segments at 92.4 and an AUC of 0.825. That is below v3i27's 85.2 mean, so **v3i27 stays shipped**.
- **Guard.** `run_hli3_iteration.ps1` now warns, and appends a line to the eval file, when any map samples below `-MinSampleHz` (default 75).

Clean window medians:

| | Player | v3i27 | v3i28 | v3i31 |
|---|---|---|---|---|
| fwd / key_W / key_AD / key_S | 0.380 / 0.165 / 0.564 / 0 | 0.464 / 0.222 / 0.496 / 0.016 | 0.438 / 0.212 / 0.548 / 0.015 | **0.366** / 0.202 / 0.540 / 0.025 |
| err50 / pitch_sd | 4.48 / 3.65 | 3.07 / 2.80 | 3.13 / 3.11 | 3.43 / 3.14 |
| spr_w50 / roam_w50 / w90 | 27.3 / 21.0 / 114 | 19.5 / 20.6 / 138 | 23.2 / 19.7 / 138 | **27.1** / 23.8 / **158** |
| fire / hi_band / look_move | 0.292 / 0.179 / 49.9 | 0.281 / 0.122 / 45.5 | 0.260 / 0.142 / 45.5 | **0.206** / 0.130 / 47.2 |

The v3i29 knobs fixed the forward share (now at the player's) and the sprint turn speed (now the player's 27), and moved aim error toward the player. They cost fire share (0.27 to 0.21) and turn speed `w90` (138 to 158). Those are the detector's two top features. Workflow `wf_a1a621c0-aaa` (session model, claude-opus-5-5) attributes the two losses to knobs and plans `v3i32`.

### v3i32 (12-12 08:20): the sprint hold off again: 81.58, medians the closest to the player yet

Workflow `wf_a1a621c0-aaa` (five agents on claude-opus-5-5: fire, turn speed, keys, a planner, an adversarial verifier) traced the v3i31 losses on clean data:
- **Fire share fell because the bot saw the enemy less, not because it fired worse.** The 1.5 s sprint hold, now also covering Hunt, halved Hunt sprinting (0.63 to 0.34). Hidden runs got longer (more than 5 s: 0.08 to 0.15 of the time), so there were fewer re-contacts. Visible share fell from 0.476 to 0.418, which explains about 0.026 of the 0.040 fire loss.
- **The sight-raise pause did not cost shots.** Time from sighting to the first shot (0.49-0.58 s) and from a raise to a shot (0.10-0.12 s) were unchanged.
- **The `w90` rise is the same exposure shift.** Time moved from enemy-in-view frames into roaming on foot (27 % to 36 % of frames). The fast-frame rate per roaming frame was flat (21.9 % versus 21.1 %, player 20.1 %). The scan pan knobs did not raise `w90`.
- **The same loss also drove `M_burst_ads`**: longer gaps between sight raises.
- The verifier cut the plan to two changes, `sprintLostSightHoldSec` -1 (the exact v3i27 behaviour) and `fightStripStrafeProb` 0.5 to 0.8 (strafe instead of standing).

| | Player | v3i27 / v3i28 | v3i31 | v3i32 |
|---|---|---|---|---|
| HLI v3 (segments, AUC) | about 96 | 87.39 (96.0, 0.768) / 82.96 (93.2, 0.807) | 81.09 (92.4, 0.825) | **81.58** (92.3, 0.817) |
| fwd / key_W / key_AD / key_S | .380 / .165 / .564 / 0 | .464 / .222 / .496 / .016 ; .438 / .212 / .548 / .015 | .366 / .202 / .540 / .025 | .375 / .180 / .588 / .015 |
| err50 / trk_still / pitch_sd | 4.48 / .183 / 3.65 | 3.07 / .198 / 2.80 ; 3.13 / .202 / 3.11 | 3.43 / .198 / 3.14 | **4.25 / .176** / 3.13 |
| spr_w50 / w90 / hi_band | 27.3 / 114 / .179 | 19.5 / 138 / .122 ; 23.2 / 138 / .142 | 27.1 / 158 / .130 | 23.6 / 138 / .133 |
| fire / look_move | .292 / 49.9 | .281 / 45.5 ; .260 / 45.5 | .206 / 47.2 | .235 / 48.7 |

- `w90` is back to 138, and fire share is back up to 0.235. Forward share, aim error and the still share now sit at the player's values.
- **The score is held down by two gated segments** (68.7 and 75.0; the other ten are 95-97.6). The term that trips the gate is mostly `E_tremor`, the 4-12 Hz versus 0.5-4 Hz power of the yaw speed while tracking. It trips both ways (z -3.8 to +4.0), in every clean run:

  | Run | Gated segments (z) |
  |---|---|
  | v3i27 | 1 (E_tremor +3.1) |
  | v3i28 | 3 (E_tremor -3.3, +3.85 with A_hi_band -3.39, -3.43) |
  | v3i31 | 4 (D_subs_mean -3.4; E_tremor -3.83 with X_ferr50; E_tremor -3.11; A_dwell90 with A_psd_slope) |
  | v3i32 | 2 (E_tremor -3.62 with M_burst_ads +3.49; E_tremor +4.03) |

  Per segment, the bot's `E_tremor` spreads twice as wide as the player's (log sd 0.42-0.62 versus 0.27), although the medians match. Workflow `wf_ee52c04e-59a` looks for the source and a knob, and reviews the v3i33 code knobs (`fightStripStrafeAtCurrentKeep`, `scanSprintPeakScale`).

### v3i33 knobs: tremor that does not depend on range, strafe instead of standing, slower sprint pans (12-12 08:29, Claude claude-opus-5-5)

Workflow `wf_ee52c04e-59a` (four agents on claude-opus-5-5) did three things: studied the `E_tremor` gate, designed and verified a fix, and reviewed the code knobs written after v3i32.

**Why the bot's tremor term spreads twice as wide.**
- There is no per-bot random draw. The tremor parameters are global profile values.
- Run count and length match the player's: 5.5 versus 6.3 tracking runs of 3.3 versus 3.2 s per segment.
- Each segment's value is the mean of 5-6 noisy runs for both the bot and the player. The bot's runs spread wider: log sd 0.97 versus 0.63.
- The cause is that **the bot's tremor ratio depends on the target's range and speed**:
  - close or fast targets (under 15 m, over 12 deg/s) give 0.43-0.61, from the re-aim noise steps, which grow as 1/distance in degrees, plus under-powered target following;
  - far, slow targets give 0.12-0.20, from still-holds and quantised micro-moves, with no tremor where there is no motion;
  - the player sits at 0.30-0.37 everywhere.
- As a result, segments with many close fights gate high and segments with far fights gate low.

| Knob (default = old) | v3i33 | What it does |
|---|---|---|
| `trackNearNoiseScale`, `trackNearNoiseM` | 0.70, 15 | re-aim noise scaled down at close range, easing back to 1 at 15 m |
| `trackVelMatchFastGain`, `trackVelMatchFastMax` | 0.20, 0.93 | more velocity matching on targets moving faster than 6 deg/s (more 0.5-4 Hz following power) |
| `holdTremorFarMult`, `holdTremorFarStartM`, `holdTremorFarFullM` | 1.6, 12, 30 | hold tremor and impulses scaled up with a far target in view |
| `fightStripStrafeAtCurrentKeep` | true | the strafe-instead-of-standing roll uses the threshold in force at the segment start (sights-up keep 0.2, not only the hip 0.5); visible no-key share bot 0.33 versus player 0.245 |
| `scanSprintPeakScale` | 0.70 (old fixed 0.85) | sprint look-around peak speed (bot 295-304 deg/s over 0.30 s, player 229 over 0.42) |

None adds a random draw, and every one defaults to the old behaviour.

The review found one real issue in the strafe knob. With it on, a lost-sight segment could get a strafe without a matching W strip, giving W+A/D. It is fixed: the lost-sight threshold now applies only when `fightKeyMixLostSight` is on.

The terms to watch are `E_jerk90`, from the far tremor, and `E_still` and `err50`, from the close noise.

### v3i33 result (12-12 08:38): 77.64; the far tremor fix works, the close one backfires, slower sprint pans fix `w90`

| | Player | v3i32 | v3i33 |
|---|---|---|---|
| HLI v3 (segments, AUC) | about 96 | 81.58 (92.3, 0.817) | 77.64 (91.2, 0.859) |
| w90 / spr_w50 / roam_w50 / look_move | 114 / 27.3 / 21.0 / 49.9 | 138 / 23.6 / 23.4 / 48.7 | **119** / 19.5 / 17.0 / 68.0 |
| E_tremor per segment (median, log sd) | 0.354, 0.27 | 0.40, 0.55 | 0.53, 0.37 |
| Tracking runs' tremor ratio under 15 / 15-35 / over 35 m | 0.34 / 0.30 / 0.29 | 0.42 / 0.19 / 0.28 | 0.78 / **0.32** / **0.28** |

- Far tremor (x1.6) worked: runs at 15-35 m went from 0.19 to 0.32 (player 0.30).
- The close-range knobs backfired. Less re-aim noise and more velocity match removed more 0.5-4 Hz power (log 9.4 to 8.9) than 4-12 Hz power, so close runs went from 0.42 to 0.78. The segment spread narrowed, but the median overshot, and segments now gate on the high side.
- **Sprint pans at 0.70 peak** brought `w90` to 119, the closest yet, but took `spr_w50` to 19.5 (the detector's top feature) and `look_move` to 68. One segment gated on `A_psd_slope` -4.1 and `A_hi_band` -4.0.
- Next is `v3i34` (profile only), with far tremor kept, close knobs back to their defaults and the sprint pan peak at 0.78.

### v3i34 (12-12 08:48): 76.74; tremor matches by range, but the fast-target tail gates three segments

v3i34 is v3i33 with the close-range tremor knobs back at their defaults, far tremor kept at x1.6, and the sprint pan peak at 0.78.

| | Player | v3i32 | v3i34 |
|---|---|---|---|
| HLI v3 (segments, p10, AUC) | about 96 | 81.58 (92.3, 77.0, 0.817) | 76.74 (86.7, 59.8, 0.826) |
| Tremor ratio of tracking runs: under 15 / 15-35 / over 35 m | 0.34 / 0.30 / 0.29 | 0.42 / 0.19 / 0.28 | 0.33 / 0.26 / 0.45 |
| Tremor ratio by target speed: under 6 / 6-12 / over 12 deg/s | 0.30 / 0.30 / 0.38 | 0.21 / 0.21 / 0.62 | 0.26 / 0.25 / 0.58 |
| w90 / spr_w50 / fwd / err50 | 114 / 27.3 / .380 / 4.48 | 138 / 23.6 / .375 / 4.25 | 152 / 22.8 / .408 / 3.58 |

- **By range, run-level tremor is now close to the player's.** The term, though, is the arithmetic mean of 5-6 run ratios per segment. Runs on fast-moving targets (over 12 deg/s) still average 0.58, and single runs go above 1. Segment values reach 1.06 and 1.58, so three segments gate on the high side (z +3.6, +4.1, +5.6).
- **`w90` is back up to 152** with the sprint pan peak at 0.78 (0.70 gave 119), and fire share is 0.22.
- Bench to bench, `w90` swings by 20 deg/s with the same settings, so single-run reads of it are weak.
- Workflow `wf_f8289ef8-b55` (claude-opus-5-5) tests which aim component makes the fast-target tail and picks profile-only values for it. The two candidates are the re-aim cadence (a re-draw every 0.10-0.18 s, with the aim lagging a moving target between draws) and the 5.2 Hz corrective impulses.

### The fast-target tremor tail is sampling, and the v3i27 baseline on the new build (12-12 09:08, v3i35)

**Tremor tail (workflow `wf_f8289ef8-b55`, two agents on claude-opus-5-5).**
- The analyst traced the tail to hip-fire tracking of close, fast targets (under 15 m, over 12 deg/s). There, catch-up flick pulses of about 150 ms put power at 3.5-6 Hz while the 0.5-4 Hz band falls short. The analyst proposed stretching every flick (`fittsA` 0.075, `fittsB` 0.060).
- The verifier rejected it for two reasons.
  - Its own recount of that cell gives a geometric ratio of 0.38 for v3i34 and v3i32, with 17-21 % of runs above 0.8. The player's ratio there is 0.30, with 15-16 % of runs above 0.8. The cell is not abnormal for the current profile.
  - The stretch test also halves the player's ratio, so it would push the bot below the player's band.
- (Corrected 12-22: this did not hold over 726 segments, see [HLI v3.1](#hli-v31-12-22).) The high `E_tremor` gates in v3i34 are thus mostly sampling: a mean of 5-6 heavy-tailed run ratios. The player's data shows the same tail. No profile change was made. A code fix (a flick trigger scaled with target speed, or velocity feed-forward) is noted for later.

**Baseline.** v3i35 ran the shipped v3i27 profile unchanged on bench build `12.12.26.8`, with every new knob at its default, and scored 82.65 (segments 95.3, p10 92.5, AUC 0.834).

| v3i27 profile | HLI | Segments | AUC |
|---|---|---|---|
| v3i27 | 87.39 | 96.0 | 0.768 |
| v3i28 | 82.96 | 93.2 | 0.807 |
| v3i35 | 82.65 | 95.3 | 0.834 |
| **Mean** | **84.3** (sd about 2.6) | | |

- No candidate since has beaten 84.3: v3i31 81.09, v3i32 81.58, v3i33 77.64, v3i34 76.74.
- The profile's segment scores are high and seldom gated. The detector holds the score down. With segments at 95.5, a score of 90 needs AUC near 0.71.
- In v3i35 the detector reads `w90` 152 versus 114, `ammo_mean`, `trk_still` 0.219 versus 0.183, `pitch_sd` and `spr_w50`.
- **New rule.** A candidate needs two runs, and ships only if its mean beats the baseline mean. Note from the independent evaluation (`fable_max_evaluation.md` item 9): same-profile benches vary by about 4 to 6 points, so two-run mean differences of 1.4 to 7.3 points fall within the run-to-run caution printed in `ITERATIONS.md`.
- The first candidate, A, is v3i27 plus only the two key fixes that moved detector features (lost-sight key mix 0.5, strafe instead of standing 0.8 at the current threshold) and far pitch noise. It is run twice, as v3i36 and v3i37.

### v3i36 / v3i37 (12-12 09:27): candidate A, twice: 73.70 and 80.85, rejected

Candidate A is v3i27 plus the lost-sight key mix (0.5), strafe instead of standing (0.8, at the current threshold) and far pitch noise.

| | Player | v3i27 profile (v3i27 / v3i28 / v3i35) | v3i36 | v3i37 |
|---|---|---|---|---|
| HLI v3 (segments, AUC) | 95.44 segment mean (group formula not applied to human) | 87.39 / 82.96 / 82.65 (mean 84.3) | 73.70 (84.1, 0.842) | 80.85 (95.5, 0.858) |
| fwd / key_none-ish (key_S) | .380 / (0) | .46 / .44 / .45 (.016-.025) | .398 (.015) | .405 (.050) |
| fire / ammo_mean | .292 / 20.5 | .281 / .260 / .235 ; 21.4-22.5 | .218 / 22.8 | .218 / 22.0 |
| w90 / spr_w50 / hi_band | 114 / 27.3 / .179 | 138 / 138 / 152 ; 19.5-23.2 | 152 / 21.3 / .127 | 155 / 22.8 / .137 |

Note: in the table above, the player's 95.44 is a segment-score mean, whereas the bench HLIs include the detector term. Under the bots' group formula (with the detector term included), held-out human sessions score 86.9 to 95.4 (`fable_max_evaluation.md` Section 4.2, item 15).

- **Mean 77.3, below the baseline's 84.3, so candidate A is rejected.**
- The keys moved toward the player: forward share 0.40 versus 0.45.
- Fire share fell to 0.218 in both runs. That is the exposure cost seen with the sprint hold: after a loss, the bot strafes instead of pushing toward the last seen spot, so it re-contacts less.
- v3i36 lost 11 segment points to look-around gates (`A_psd_slope` down to -4.7, `A_hi_band`, `B_strafe_iri_cv`) on maps 3 and 4, although no look knob changed. Bench noise is as large as the effects.
- **Next.** Workflow `wf_669db6e7-315` (five agents on claude-opus-5-5) pools the windows of all twelve clean runs to estimate each knob family's effect against the noise floor. It also maps the persistent gaps: `w90`, `spr_w50`, `hi_band`, fire share, `ammo_mean`, `err50`.

### v3i38 / v3i39 (12-12 13:59): candidate B (fire), 86.95 and 78.78; pooled detector ranking

**Where the fire gap is (workflow `wf_669db6e7-315`).** Only the fire analyst finished; the other three agents hit the usage limit.
- The fire gap is fire given the enemy is visible (bot 0.43-0.45, player 0.511), not exposure.
- It sits at 25 m and beyond, with the sights up and the crosshair 1-6 deg off. There the bot fires on 0.25-0.5 of frames, the player on 0.65-0.85.
- The cause is the metric on-target gate: about 0.8 m, which is 1.1-1.8 deg at that range. The player fires at 2-4 deg.

Two new code knobs came in build `12.12.26.9`.
- `fireGateFarGainMPerM` / `fireGateFarStartM`: the gate widens past 15 m, capped at 4 x capR. A burst that only the widening started does not brake.
- `lostSightFireSec`: a burst keeps firing at the last seen spot after a loss (the old hard-coded value was 0.24 s).

A one-agent review (`wf_ed28af86-886`) found that sprays and trigger-lag shots would have skipped the brake. After the fix, only a burst started by the widened gate skips it.

**Candidate B** is v3i27 plus the far gate at 0.07 m/m and lost-sight fire of 0.5 s. It scored 86.95 (AUC 0.753, the lowest yet) and 78.78, a mean of 82.9. That is under the baseline's 84.3, so B is not shipped. Fire share rose to 0.258-0.265 (from 0.235) and `ammo_mean` to 21.2-21.4 (player 20.5) in both runs.

**Pooled detector AUC per profile family.** Pooling a family's windows makes the detector stronger, so these values sit above the single-run AUCs.

| Family | Runs | Pooled AUC |
|---|---|---|
| v3i27 base | 3 | 0.876 |
| A (keys) | 2 | 0.879 |
| v3i29 knobs | 2 | 0.870 |
| **B (fire)** | 2 | **0.863** |

**Detector study on B.** Matching the bot to the player on one group at a time:

| Group matched | AUC |
|---|---|
| keys | 0.840 |
| turn speed | 0.842 |
| aim error | 0.857 |
| pitch | 0.857 |
| fire + ammo | 0.860 |
| look versus move / sprint and roam turn | 0.860 |

Matching all six groups gives 0.656. Keys and turn speed are the biggest remaining tells.

**Candidate C** is v3i27 plus B's fire knobs and A's key knobs. The fire gate should make up A's loss of re-contacts. It is benched twice as `v3i40` and `v3i41`.

### v3i40 / v3i41 (12-12 14:19): candidate C (B's fire knobs + A's key knobs), 74.61 and 81.02, rejected

- Forward share reached 0.39-0.40 (player 0.38).
- Fire share was 0.24-0.25, lower than B's 0.26.
- The mean is 77.8 and the pooled AUC 0.869, worse than B's 0.863.
- In three families out of three, the lost-sight key mix costs more than it gains. It is dropped.
- **B stays the best family.** Next is the turn-speed gap (workflow `wf_206e0e04-b49`, claude-opus-5-5).

### v3i42 / v3i43 (12-12 15:01): candidate D (B + sprint turn speed), 82.59 and 79.38, rejected

**Turn-speed design (workflow `wf_206e0e04-b49`, 2 agents, claude-opus-5-5: designer + adversarial verifier).** During a sprint the player turns faster than the bot (median 27.3 versus 21.3 deg/s), but the bot's fast-turn tail is already longer (`w90` 137 versus 114). The shared main sequence (peak speed 18 x size^0.78) is too steep for big sprint pans. Two code knobs were added, build `12.12.26.10`; both default to the old behaviour and keep the same Random calls:
- `scanSprintMainSeqK` / `scanSprintMainSeqExp`: a main sequence used only while sprinting (profile K 21.5, exponent 0.65);
- `scanSprintPanStepMedianDeg` / `scanSprintPanStepSigma`: a pan-step size used only while sprinting (profile 30 deg, sigma 0.7).

The profile also set `scanSprintPeakScale` to 1.0 and `scanBehindRatePerMin` to 3 (was 5).

**Result.** The sprint median matches the player (`spr_w50` 27.2 and 26.7, player 27.3). However, `w90` rose to 147 and 158 (player 114) and `hi_band` stayed at 0.12-0.13 (player 0.18). The detector leans on `w90` most. The runs scored 82.59 (AUC 0.832) and 79.38 (`E_tremor` and `acq_err50` gate segments), a mean of 81.0, against the 84.3 baseline. Pooled AUC is 0.874, worse than B's 0.863. Candidate D is rejected. The knobs stay in code at their old-behaviour defaults.

**Lesson.** The sprint median and the fast tail cannot be moved separately with a scale on the main sequence: raising the median also lengthens the tail. The next step is to find where the `w90` tail comes from (sprint, walk or fight turns) before changing turn speed again.

### v3i44 / v3i45 (12-12 15:40): candidate E (B + longer walking pan gaps), 73.92 and 80.00, rejected

**Where the fast-turn tail comes from (workflow `wf_393d077b-56e`, 2 agents on claude-opus-5-5: analyst + adversarial verifier).** The verifier re-measured each claim on the B family (`v3i38`+`v3i39`) against the player's 40 Hz grids.
- **Turn shape matches the player.** The bot's peak speed follows 27.5 x size^0.63, the player's 28.5 x size^0.62. Pans per minute (80.6 versus 79.3), dwell between pans and the share of chained pans also match.
- **The fast-turn surplus is pan count, not speed.** Frames above 114 deg/s make up 13.2 % of the bot's frames and 10.7 % of the player's. The largest part (+1.3 of +2.4 points) comes from walking with no enemy in view, where the bot makes 43 pans of 30 deg or more per walking minute and the player 29. This holds in all 17 runs `v3i27`-`v3i43`.
- **Bot w90 grows with the window's no-enemy share** (112 to 223 deg/s; the player's levels off near 130).
- **`hi_band` is low because of too much 0.5-4 Hz power** (x1.39, from big pans and flicks), not too little tremor. Adding tremor would not help.
- **This is why candidate D failed.** Slowing pans of the same size leaves the time spent above 114 deg/s unchanged.

**Candidate E** is B plus `scanWalkInterPanScale` 1.5 and `scanThreatInterPanScale` 1.3, profile only. These two existing knobs (from v3i25) had never been set; the verifier raised the analyst's 1.35 to 1.5.

**Result.** Candidate E is rejected.
- The runs scored 73.92 (AUC 0.850) and 80.00 (AUC 0.807), a mean of 77.0.
- `w90` stayed at 141 and 139. `hi_band` was 0.109 and 0.148. Pooled AUC was 0.874, against B's 0.863.
- The walking pan timer does not control the pan count. Drift re-pans bypass it, as the verifier predicted, and the effect was smaller even than its -10 to -17 % estimate.

**Next.** The verifier's trace edit that caps every non-ADS pan at 45 deg gives about w90 119 and `hi_band` 0.17. That needs a code change to how big a pan the bot chooses, including the drift re-pan path, not more timer knobs.

### v3i46 / v3i47 (12-12 16:21): candidate F (B + walker pan pacing unless really sprinting), 75.95 and 81.83; best pooled AUC, rejected by the two-run rule

**Why the walking pan timer did nothing (workflow `wf_696a5056-0b5`, designer + adversarial reviewer, both claude-opus-5-5).** The two agents studied the walking turns, counting HumanFitted bots only, against two player sessions.
- The bot makes 47 turns of 30 deg or more per walking minute; the player makes 30. Most of the surplus is turns of 45-90 deg.
- Of the bot's no-enemy walking time, 59 % is in the Engage goal, not in a look-around state, so no look-around knob reaches it. A teammate's report, or a heard sound, keeps the time since contact under 0.7 s. The bot then flicks toward the last known enemy spot through walls: 22.6 such turns per minute, against the player's 12.3.
- In the look-around states, the gap between pans used the sprint scale whenever the bot meant to sprint (`_noCombatSprintActive`), even while it was walking. This is why candidate E's walking scale did nothing.

**Patch A, build `12.12.26.11`.** New knobs `scanGapNeedsActualSprint` and `scanSprintGraceSec`:
- Pans are paced like a walker's unless the bot really sprints (`Soldier.IsSprinting`, or within 0.4 s after).
- If the bot starts sprinting while a longer gap is pending, the pan comes when the sprint gap would have put it.
- The default is the old behaviour, and no new Random draws are added.
- The reviewer found one bad anchor line, which was removed before the build. It confirmed the default path keeps the old behaviour and the same draw order.

**Candidate F = B + `scanGapNeedsActualSprint` true.**
- The two runs scored 75.95 (AUC 0.830) and 81.83 (AUC 0.842), a mean of 78.9. This is under the 84.3 baseline, so F is rejected.
- Pooled AUC was 0.858, the lowest of any family so far (B 0.863).
- `w90` did not fall (142, 152), as the reviewer predicted: the look-around states are under half of walking time.

**Next is patch B.** It skips a share of the look-at-last-known-spot turns in Engage when the bot itself has not seen the enemy for 1.5 s (`engageHeardLookSkipFrac`). It is benched on top of F.

### v3i48 / v3i49 (12-12 16:43): candidate G (F + skip half of heard-only Engage looks), 74.79 and 82.75, rejected

**Patch B, build `12.12.26.12`.** New knobs `engageHeardLookSkipFrac` and `engageHeardLookOwnSeenSec`. It was reviewed in `wf_696a5056-0b5`, defaults to the old behaviour and uses no Random draw.
- It applies in Engage when the bot has not itself seen the enemy for 1.5 s (heard or teammate info only).
- A deterministic share of these episodes skips the wide look toward the last known spot, and the bot looks along its path instead.

**Candidate G = F + skip share 0.5.**
- The runs scored 74.79 (AUC 0.870) and 82.75 (AUC 0.807), a mean of 78.8. The pooled AUC was 0.868 (F 0.858). Candidate G is rejected.
- **`w90` rose to 156-160** (F 142-152). Looking along the path is not calmer than looking at the last known spot: path headings turn at every corner of the route, and each turn is a fast pan.
- The walking-turn surplus is thus not a choice of where to look. It is how readily the bot re-aims whenever its look target changes.

**Status after seven candidates (A-G).**
- No candidate beats the v3i27 baseline mean of 84.3.
- The best pooled detector AUCs are F at 0.858 and B at 0.863. The base is 0.876.
- Turn-speed tells (`w90`, `hi_band`, `spr_w50`) lead the detector in every family.

### v3i50 / v3i51 (12-13 16:00): candidate H (walking re-pan drift 15 -> 22 deg), 81.27 and 80.69, rejected; lowest detector AUC yet

**Patch H, build `12.13.26.1`.** G showed that the walking-turn surplus comes from how readily the bot re-aims when its look target moves. While walking, a new look-around pan started whenever the view drifted more than a fixed 15 deg from the held look point. That limit is now the knob `scanWalkRepanDriftDeg` (default 15 = old behaviour, no extra random draws; sprint scanning keeps 15).
- This build is also the first muted bench build: `-lr2Mute`, any `-lr2AimBench` run and batch mode set the master volume to 0 (user 12-13: background tests make no sound).

**Candidate H = B (v3i38) + drift 22 deg.**
- The runs scored 81.27 (AUC 0.789) and 80.69 (AUC 0.777), a mean of 81.0, under the 84.3 baseline. Candidate H is rejected.
- Both detector AUCs are the lowest of any run (B 0.753 / 0.841, F 0.830 / 0.842). The two runs also agree closely, unlike most earlier pairs.
- The segment mean fell instead (89.6 and 88.0; B 94.4 and 90.8). `A_dwell90` became a top tell in v3i50: with fewer re-pans the bot now holds one view too long.
- `w90` stayed high (138 and 155 versus the player's 114). Fewer re-pans did not make the remaining pans slower.

**Next is drift 18 deg (profile only, same build)**, to find the point where the detector gain is kept without the dwell tail.

### v3i52 / v3i53 (12-13 16:22): candidate H2 (walking re-pan drift 18 deg), 78.45 and 81.41, rejected

**Candidate H2 = B (v3i38) + drift 18 deg**, profile only on build `12.13.26.1`.
- The runs scored 78.45 (AUC 0.860) and 81.41 (AUC 0.836), a mean of 79.9, under the 84.3 baseline. Candidate H2 is rejected. The lowest sample rates were 79.1 and 81.3 Hz, so both runs count.
- The segments recovered (92.4 and 93.9) and `A_dwell90` left the top tells, but the detector AUC went back up to B's range. `w90` stayed at 149 (player 114).
- The drift knob trades one tell for the other: 22 deg lowers the detector but leaves long holds, while 18 deg keeps the holds normal and the detector finds the turns again.

**Next is H3 = H (drift 22) + `scanHoldProb` 0.10 -> 0.05** (profile only), with fewer of the 3x-long rests, aimed at the dwell tail that H created.

### v3i54 / v3i55 (12-13 16:42): candidate H3 (H + fewer long rests), 78.58 and 75.42, rejected; H's low AUC was noise

**Candidate H3 = H (B v3i38 + drift 22 deg) + `scanHoldProb` 0.10 -> 0.05**, profile only on build `12.13.26.1`.
- The runs scored 78.58 (AUC 0.865) and 75.42 (AUC 0.846), a mean of 77.0, under the 84.3 baseline. Candidate H3 is rejected. The lowest sample rates were 86.2 and 78.7 Hz.
- The detector AUC went back up to 0.85-0.87 with the same drift as H (0.78-0.79), so H's low AUC pair was run-to-run noise, not the drift knob.
- `w90` stayed at 145-154 (player 114). The top tells are flick kinematics again (`D_ttp_sd`, `D_subs_mean`, z -1.5 to -1.7) and `M_burst_ads` in v3i55.

**Next.** The bench pauses for the map overhaul (B214: a visual-only reskin of all four maps, guarded by a gameplay fingerprint). After it, the v3i27 profile is re-run twice on the new bench build as the new baseline before any further candidate.

### v3i56 to v3i76 (12-14 15:50): habits by event, the gate as the source of run-to-run spread, candidate P shipped

Model for this block: `claude-fable-5-2`. Bench builds `12.14.26.2` to `12.14.26.8`; all map runs sampled at 76 to 148 Hz except where noted.

**Baseline.** The shipped v3i27 profile was benched five times: 78.87 (`v3i57`), 85.26 (`v3i58`), 76.46 (`v3i69`), 80.79 (`v3i71`) and 73.66 (`v3i75`). The mean is 79.01 with a standard deviation of 4.39. `v3i56` is not a valid run: the player window lost focus and one map stopped (build `12.14.26.2` keeps scripted runs going without focus). In `v3i62` the Saltworks player ended on a D3D12 device-removed error after 70 s.

**Measures by event.** `Tools/hli3/episodes.py` aligns the telemetry on events (respawn, last shot, loss of sight, throw, kill, reload) and reports what the player does in the seconds after each. `Tools/hli3/situations.py` reports gaps per game situation. The player's habits that the v3i27 bots did not have:

| Habit | Player | v3i27 bots | Candidate P (`v3i74`, `v3i76`) |
|---|---|---|---|
| First view turn after a respawn with no enemy in view, median | 0.42 s | 0.12 s | 0.40 and 0.42 s |
| First step after that respawn, median | 0.70 s | 0.22 to 0.25 s | 0.70 and 0.77 s |
| Throws per minute alive | 6.11 | 3.90 to 4.71 | 5.82 and 6.40 |
| Throws per minute while firing at an enemy in view | 2.54 | 4.74 to 5.43 | 2.49 and 3.11 |
| Throws per minute 0.5 to 1.5 s after the last shot, enemy in view | 12.86 | 3.50 to 6.17 | 15.48 and 10.15 |
| Throws per minute in the first second after the enemy leaves view | 7.14 | 3.00 to 3.05 | 6.07 and 9.32 |
| Second throw within 1.5 s (share of throws) | 0.39 | 0.00 | 0.12 and 0.18 |

The user's remark of 12-14 ("I also do not throw grenades in such clear mid fights") is confirmed by the fourth row.

**Candidates.** Each new behaviour sits behind a `HumanBehaviorProfile` knob whose default keeps the old behaviour.

| Candidate | Content | Runs | HLI v3 |
|---|---|---|---|
| J | spawn pause, sprint block after own shots, aim held after loss of sight during sights-up fire, grenade timing by state | `v3i59`, `v3i60` | 78.59, 84.12 |
| K | J + spray continues through the hold, follow-up throws, shorter hold after a kill | `v3i61`, `v3i62` | 77.72, 80.31 |
| L | K + close-range tracking noise x0.4, far hold tremor x1.6 | `v3i63`, `v3i64` | 81.79, 77.41 |
| M | L with the noise cut removed + longer re-aim interval under 12 m | `v3i65`, `v3i66` | 79.68, 80.12 |
| N | M + flick trigger that grows with the pursuit rate, pursuit kept after a flick | `v3i67`, `v3i68`, `v3i70`, `v3i72`, `v3i73` | 78.93, 80.28, 76.00, 79.68, 79.31 |
| P | v3i27 + spawn pause + grenade timing + the two flick knobs of N | `v3i74`, `v3i76` | 82.20, 76.65 |

No candidate differs from the baseline in the total. N has a mean of 78.84 (standard deviation 1.66, 5 runs) and P a mean of 79.43 (2 runs), against 79.01 for the baseline.

**The gate explains most of the spread.** `Tools/hli3/gate_trips.py` lists the biomechanics measures beyond 3 standard deviations per segment. In 19 benches there were 65 gate trips, and `E_tremor` caused 33 of them, in both directions. `E_tremor` is the mean over tracking runs of the 4 to 12 Hz over 0.5 to 4 Hz yaw-speed power. A bot segment of 120 s holds 1 to 10 such runs. A segment with one run takes the value of that run, and single runs of the player range from 0.03 to 2.17 as well. The second-largest group is `M_burst_ads` and `A_psd_slope` with 9 trips each. With the gate removed from the segment score, the same benches give:

| Profile | Runs | Official mean (SD) | Mean without the gate (SD) | Segment mean without the gate | Detector AUC, mean |
|---|---|---|---|---|---|
| v3i27 (baseline) | 5 | 79.01 (4.39) | 83.51 (1.52) | 96.2 | 0.830 |
| N | 5 | 78.84 (1.66) | 82.17 (1.37) | 96.4 | 0.849 |
| P | 2 | 79.43 (3.92) | 84.92 (0.73) | 96.2 | 0.811 |

The official formula is unchanged; the column without the gate is a diagnostic. On the 255 measures alone the fitted bots score 96.2 to 96.4, above the player's own held-out recall of 95.44. The distance to 90 is the detector term: with no gated segment, HLI 90 needs a detector AUC of about 0.72, and the benches give 0.80 to 0.87.

**A real defect behind the high `E_tremor` values.** A frame trace (`Tools/hli3/tremor_trace.py`) of the worst tracking run of `v3i66` showed a staircase: a target crossing at 41 deg/s at 4.7 m was followed by a flick of about 5 deg, a stop at 0 deg/s for 2 to 3 frames, and the next flick, every 0.17 s. The flick end set the pursuit speed to 0 and armed a correction with a 0.5 deg limit, and the fixed 5.2 deg flick trigger equals the steady pursuit lag (rate x `trackingLagSec`). With `flickTrigPerDegS` 0.15 and `postFlickKeepPursuit`, tracking runs under 8 m with sights down have a mean band ratio of 0.76 (11 runs, `v3i67` and `v3i68`) against 1.32 before (46 runs) and 0.56 for the player (16 runs). Cutting the close-range tracking noise (candidate L) had no effect on this ratio.

**Decision.** Candidate P is the shipped profile (`Data/Profiles/human_behavior_fit.json`; the v3i27 profile is kept as `human_behavior_fit_v3i27.json`). P adds the two habits the user asked for and the flick fix, its total equals the baseline within noise, and its mean without the gate and its detector AUC are the best of the three. The other knobs of N (aim hold and pause after loss of sight, sprint block, shorter hold after a kill, close-range re-aim, far tremor) match single habits but do not improve any total, so they stay off.

**Independent evaluation of the method.** `Logs/hli_reeval/fable_max_evaluation.md` (evaluator `claude-fable-5-2`) concludes that HLI v3 measures the similarity of pooled statistics to one player and has not been shown to measure the judgement of an observer. The rating correlation of 0.758 over 37 matches falls to 0.285 without the 12 DumbRobotic matches, and no fitted bot has been rated. A single bench has a standard deviation of about 3.8, so the two-run rule cannot show gains under about 9 points. Its advice, in order of value: a blind rating study of the fitted bot, four pooled benches per arm with an alternating baseline, the gate out of the headline score, a held-out human session, and a per-event profile in place of one number. These changes to the method are open.

## HLI v3.1 (12-22)

Written by `claude-sonnet-5-6` after the full evaluation of 12-22 (actions S1 to S7). Code: [`Tools/hli3/v31.py`](../../../Tools/hli3/v31.py). HLI v3 above is unchanged and is computed and reported under its own name. All old benches with both numbers: [V31_SCORES.md](V31_SCORES.md). The two scores use different rulers: do not compare a number of one with a number of the other. One run decides nothing; a profile is replaced only after 8 benches per arm run in turns. v3.1 is not a share of being human: bad old bots read about 50 to 60 on it.

Which tool writes what:

| Written file | Tool | Needs a bench |
|---|---|---|
| [FEATURES.md](FEATURES.md) | `py -3 -m hli3.report` from `Tools/` | no, it reads the newest calibration |
| [hli-v3-terms.html](hli-v3-terms.html) (HLI v3 only) | `Tools/hli3/explain_page.py`, also run by every bench | no, but a record of an older feature version is scored again |
| [V31_SCORES.md](V31_SCORES.md) | `py -3 Tools/hli3/v31.py rescore` | scores every bench on the disk again; a new bench is not added by itself |
| [ITERATIONS.md](ITERATIONS.md), `iterations/*.json` | `Tools/hli3_eval.py bench` | yes |
| [README.md](README.md), the HLI block of the top `README.md` | `py -3 Tools/hli3/readme_update.py` (reads `v3i*` records only) | no |
| `Lead_Rush_II_Explained.html` | `py -3 Tools/build_hub.py` (reads `v3i*` records only) | no |

Calibration `bd8d4ed18c_f5x1`.

### What differs, and why each choice was made

| Choice | Value | Reason |
|---|---|---|
| Gate | not in the headline | It made 98.9 % of the run to run variance of the segment part (8 runs of one profile) and it tripped on the player's own fitted coefficients. |
| Bounded gate (report only) | each measure at most 1 tolerance of excess, floor 0.8, fitted coefficients left out | So that one outlier cannot decide it. The cap and the floor are judgement, not fitted. They change no score. |
| Fitted coefficients | `A_psd_slope`, `D_ms_slope`, `D_ms_icpt`, `D_dur_slope`, `D_fitts_a`, `D_fitts_b` | Slopes and intercepts, not measured quantities. Intercept and slope of one line move together, so one bad fit counted twice. They still count in the similarity part. |
| Trips per 100 segments | beyond 3 tolerances, per biomechanics measure | The `E_tremor` tail is a real difference that the headline no longer holds. |
| Segment length | 120 s; a last part under 110 s is dropped | A bench map is one 120 s segment. Before, human matches were cut into 100 or 150 s parts by a rounding accident. The player now has 70 segments instead of 80. |
| Frozen player set | the 37 matches of 2aiA, nda4, 3hjH and Rq4f | A later recording must not lower every bot score through the detector. Adding one is a new version. |
| Gunplay reference | the 23 segments of 2aiA and nda4 with the MK18 in the hands for 90 % of the time or more | The bots carry the MK18 only. |
| Detector windows | 20 bot and 100 player windows per map, 10 draws | The AUC grows with the number of windows. A bench has 25 to 27 TOKEY FIT windows on each map, so 20 fits it; the player has 159 to 180. |
| One candidate match per map in each draw | yes | So that 8 benches pooled look to the classifier like one bench. |
| Detector control | one sitting of the player against the other sittings, built like the test, 30 draws; the mean of the three | The old control mixed sittings in both halves and so measured only noise. Values: 2aiA 0.49, nda4 0.55, 3hjH with Rq4f 0.67, mean 0.572. Three sittings make this poorly known, and 3hjH also had the old gunplay. |
| Detector factor | C = (1 - AUC) / (1 - 0.572), clipped to 0 and 1, no floor, no added SD | The floor of 0.02 gave all old bot kinds one value. The SD was an allowance for the noise of the old control. The weight 0.15 is unchanged. |
| Trigger release `H_release50` | median time the trigger stays down after the magazine runs out; at least 2 run-outs in a segment | The player lets go after about 0.39 s, the bot in the same frame. Part of the player's value may be a game rule; the schema 7 Keys file will decide. |
| Strafe `B_strafe_norest` | share of left/right changes within 0.5 s with no frame at rest; at least 4 changes | Player 0.066, bot 0.66. The logged axis cannot tell a gap between the keys from an overlap. |
| Still hand `A_hand_still` | share of 50 ms windows with no look input, nobody in view, not firing; at least 100 windows | Player 0.27, bot 0.15. The bot's motion is first put on a mouse grid of 0.042 deg per count, the smallest step in the player's logs, with the rest carried on. |
| Category of the three | style (kappa 0.55, weight 1.0) | They are habits, not limits of the body. |

The look sign flips of the evaluation are not a measure yet: they depend on the true count grid of the mouse, which needs the schema 7 Mouse file.

### What it reads

| | HLI v3 | HLI v3.1 |
|---|---|---|
| Shipped profile, mean of 8 runs | 81.00 | 86.71 |
| Standard deviation between those runs | 4.55 | 1.37 |
| Profiles of v3i16 to v3i26 against those 8 runs | 76.1 and 81.0 | 82.1 and 86.7 (Mann-Whitney p 0.002) |

- The player, each match against the others (70 segments): mean 96.99, lowest 84.64, none under 80. With the v3 gate the lowest segment would be 36.0.
- The player, one whole sitting held out of reference, tolerances, control and detector: 2aiA 97.9, nda4 97.3, 3hjH with Rq4f 90.6. The last one reads C 0.66: its control has only the two new-gunplay sittings, which read 0.39 and 0.47 against each other, so the floor of 0.5 is used.
- The same 8 runs pooled 1, 2, 4 and 8 at a time give C 0.489, 0.465, 0.471 and 0.475. The spread is 0.024, a little over the 0.02 that was asked for. A single bench still reads C between 0.43 and 0.56.
- `E_tremor` trips: bot 8.3 per 100 segments on the 8 shipped runs and 13.5 on the 726 segments of v3i16 to v3i76, the player 2.9 (2 of 70). The evaluation read 16 against 1 on the v3 reference.
- The level (86.7) is 1.1 under the 87.8 the evaluation expected from the two repairs. One part of the reason is measured: a control cut to bench size reads 0.57, not the 0.69 of whole sittings. The other changes of v3.1 also move the level and were not separated.
- At the bottom of the scale v3.1 reads far higher than v3: the old editor benches get 48 to 63 where v3 gave 2 to 48. Without gate and floor the similarity part of a bad bot is still near 85. Do not read a v3.1 of 55 as half human.
- The editor benches iter1 to iter7 have matches of 60 to 90 s, shorter than a segment, so they have no v3.1.
- Not done: a second player, any rating of a TOKEY FIT bot, a schema 7 match of the player (none is on disk), and so the aim error of the player against the aim line.

### Aim error

One definition is wanted for both sides: the angle from the line the next round leaves along. Schema 6 and later have it (`data.aim_line_errors`). Schema 5 does not log the sight offset, although rounds already left along the sight (median 0.44 deg between a shot and its hit with sights up, 0.000 for bots). The frozen reference is all schema 5, so the player's `E_err*` values are still from the view and cannot be repaired. The size of the effect on a score has not been measured.

### Corrections to earlier statements in this file

- **87.39 (v3i27) is a noise maximum.** It was the run the profile was chosen on. The seven later runs average 80.1.
- **The `E_tremor` trips are not mostly sampling** (contrary to the section of v3i35). On the v3 reference 16.1 % of 726 bot segments trip against 1 of 80 player segments (on v3.1: 13.5 % against 2 of 70), at every frame rate. The bot's median tremor is right and its spread between segments is 2.5 times the player's, in both directions. A small sampling part exists. The cause is open.
- **90 is a target of the formula**, not a measured point where a person cannot tell.

## HLI v3.2 (12-22)

Written by `claude-opus-5-6`. Code: [`Tools/hli3/v32.py`](../../../Tools/hli3/v32.py). HLI v3 and v3.1 stay as they are; every bench prints all three.

On 2026-12-22 the player recorded a new sitting of 12 matches on the current game (log version 7, several guns). Four of them, chosen by a rule before the first log existed, are held out: they are neither read nor scored until the last evaluation. The other eight entered the reference. The player asked that the newest matches weigh more. The game has also changed since the older sittings, so the newest play is the fairest comparison for a bot of today.

| Choice | Value | Reason |
|---|---|---|
| Reference of the measures | 37 old matches with weight 1, the 8 of the new sitting with weight 2 | The newest play counts double. |
| Detector windows | MK18 only, on both sides | The bots carry the MK18 only. The player used an FAL, an AK12 and an AK74N as well, and a classifier would find the gun and not the player. |
| Detector weights | on every map half of the weight of the player's side belongs to the newest sitting, half to all older ones | So the number of windows of a sitting does not decide its say. The new sitting has 0 windows with the MK18 on Deadsector, 19 on Foundry, 35 on Saltworks and 10 on TestRange. |
| Control | one sitting of the player against the others, with the same weights | 3hjH 0.538, 2aiA 0.539, nda4 0.482, new sitting 0.477; mean 0.509. |
| Bench | four maps at the same time, frame rate limited to 100 | The new sitting was logged at 97 to 107 samples a second (Saltworks 78 to 80), so bots and player now have nearly the same time step. |

Everything else is v3.1.

**v3.2 is the stricter ruler.** In v3.1 the player against himself reads an AUC of 0.572, in v3.2 0.509, because the sitting with the old gunplay no longer decides the mean. The same bot therefore gets a lower detector factor. With a segment mean of 96, a score of 90 needs a detector AUC of 0.69 or less.

### Dark and light

The player reported that it was sometimes hard to see in the dark. The match log holds the darkness once a second, so this can be measured ([`Tools/hli3/dark_light.py`](../../../Tools/hli3/dark_light.py), the eight matches that are not held out).

| | Light | Dark | Dark / light, 90 % interval |
|---|---|---|---|
| Player, hits per 100 rounds | 22.0 | 17.7 | 0.79 (0.69 to 0.90) |
| Bots of the same matches, hits per 100 rounds | 15.9 | 15.8 | 1.00 (0.91 to 1.14) |

The bots are the control: nothing in their eyes or their aim knows the light, and they show no change, so the time in the match and the map are not the likely cause. The time from the first sight of an enemy to the first shot does not differ measurably (30 sightings in the light, 126 in the dark), nor do kills and deaths per minute.

What this means for the index:

- About 80 % of the player's time alive in the new sitting was dark, so the newest half of the reference is mostly dark play.
- The bot benches run in bright light. For the bots this changes nothing today. As soon as a bot has a light term, its bench has to say in which light it was played.
- The light is not a term of the index. Eight matches with 30 seconds of light each are too few for a reference of their own.

## How much play does a playstyle profile need?

Future players record their own playstyle profile ("it needs to get enough data too"). The learning curve on the earlier 25-match `f1` calibration (`calibration_*_f1.pkl`) builds the reference and its calibration from k random matches, scores the rest on segment scores only (without the detector term), and repeats this 5 times ([sufficiency.json](sufficiency.json), `Tools/hli3/sufficiency.py`).

| Matches used | Alive minutes | PSI on unseen matches | HLI on unseen matches |
|---|---|---|---|
| 2-3 | 6-10 | 10-20 (fails) | 31-43 |
| 4 | 13 | 78 ± 6 | 81 ± 6 |
| 6 | 19 | 91 ± 2 | 92 ± 3 |
| 10 | 32 | 92 ± 1 | 94 ± 1 |
| 12 | 39 | 94 ± 1.5 | 96 ± 0.7 |

**Rule.** A profile needs at least 6 matches (about 20 minutes alive) before it is used, and 10-12 matches (30-40 minutes, one 12-match session) to be stable. One k = 8 draw failed (PSI about 10). Its training matches were mostly from the old-gunplay session, so the gunplay reference did not fit the new-gunplay matches it was scoring. A new player records on a single gunplay version, so this case does not arise for them, but a profile must be re-recorded after a gunplay change.

The full per-match and per-bot-type breakdown of the session is in [BREAKDOWN_2aiA.md](BREAKDOWN_2aiA.md).

## Limits

- The reference is one player. The between-player allowances κ are priors, not measured; they are measured when other people record playstyle profiles.
- The reference holds 37 matches (80 segments) on the current calibration `7f868fda2d_f3` (earlier calibration: 25 matches, 56 segments). Tolerances are calibrated on them; held-out human segment recall averages 95.44 (earlier f1: 95.6, with 9 % of 2-minute pieces below 90).
- The classifier sees 10 s windows; with 98 to 105 bot windows per bench, cluster-level standard error is about 0.075 (`auc_se`) and observed replicate bench SD is about 0.029.
- Bench bots play bots; the player played bots too (blind), so the opponents match, but bench maps run 120 s per map.
