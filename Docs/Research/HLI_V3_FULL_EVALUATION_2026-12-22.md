# HLI v3 of LeadRush 2: full evaluation

Date 2026-12-22. Model for every part: claude-fable-5-2. Five area notes (metric, human_ref, bots, new_log, turing) and two refutation passes (check1, check2) are behind this report. All work was read only. No game, bench or GPU job was started.

Finding numbers such as "bots F5" point to the sections of the note files in this folder. The two check files use the numbering of the area summaries, which differs in places; where it matters the topic is named in words.

## 1. Short answer

1. **The shipped TOKEY FIT profile scores about 80 by the shipped formula.** Eight runs of the same profile give 81.0 with a spread (SD) of 4.6. Without the first run, which was the run it was chosen on, the mean is 80.1.
2. **That number is not sure to better than about 8 points either way, and most of the doubt is the yardstick.** The same bots read between 72 and 88 under choices that are all defensible (section 3).
3. **About 9 of the 12 points missing to 90 come from two parts of the score, not from measured bot faults.** The gate costs about 5 points. The detector's human control costs about 4.5 points.
4. **No profile change in 61 benches is shown to have moved the similarity part of the score.** Only the detector moved (AUC 0.869 before the shipped profile, 0.820 after, p 0.002). In v3i68 to v3i76 one thing is proven to have improved: the grenade rate.
5. **The score is not validated by any human judgement.** Its agreement with the player's ratings (rho 0.76) is the contrast "Dumb bot or not". No TOKEY FIT bot has ever been rated by anybody.
6. **The bot faults that passed the check are concrete and visible:** short sprays, sprint in short hops, late recoil pull, reloads too rare, strafe keys swapped in one frame, a hand that is never still while roaming, and a tremor that varies 2.5 times as much between segments as the player's.
7. **Order of work:** repair the gate and the detector first, then re-baseline with 8 benches, then fix trigger and sprint, then the rest. Tuning against the present total cannot be checked: two points need about 50 benches per arm.

## 2. The data, and what one human limits

| Item | Size |
|---|---|
| Human reference | 80 segments, 37 matches, 116 alive minutes, 3 full sittings (2aiA, nda4, 3hjH) plus 1 match (Rq4f) |
| Human players | 1 (Tokey), one PC, one mouse setting |
| Detector windows, human | 672 windows of 10 s |
| Benches, whole history | 61 (v3i16 to v3i76), 726 fitted segments, about 50 different profiles |
| Benches, same shipped profile | 8 benches, 96 segments, 32 matches |
| Benches, last nine | v3i68 to v3i76, 108 fitted segments, 926 windows |
| Ratings | 37 live matches, 1 rater, who is the player and the developer |
| Schema 7 human recordings | none yet (only a scripted input probe) |

What one human limits:

- Every "human" range is one person's match-to-match spread. Nothing says how a second person would score. He could score well under 90.
- The between-player allowance in the score (the prior) is assumed, not measured.
- The only rater knows the bots and his own matches. His ratings measure recognition, not a blind judgement.
- Three sittings make every "another day" number poorly known. One of the three (3hjH) also differs by a change of the gunplay, so "another day" and "another game version" cannot be separated.

## 3. How human are the bots now, and how sure is the number

### 3.1 The level

| Reading of the same TOKEY FIT bots | HLI | Sample | Source |
|---|---|---|---|
| Shipped profile, 8 runs, as published | 81.0, SD 4.55, range 73.7 to 87.4 | 8 benches, 96 segments | metric F2, check1 V1 |
| Same, without the run it was selected on | 80.1 | 7 benches | check1 V1, check2 C19 |
| Last nine benches, re-scored on the present calibration | 78.3 | 108 segments | bots F1, check2 C15 |
| Same, no gate trips | 83.1 | 108 segments | check2 C15 |
| Same, detector control taken as "one sitting against the others" (0.69) | 82.8 | 108 segments, 3 sittings | check2 C15 |
| Same, both repairs | 87.8 | 108 segments | check2 C15 |
| Same, detector trained on all nine benches (AUC 0.907) | 72.1 | 926 windows | check2 C15 |
| Shipped profile at the detector's data limit (AUC 0.91 or more) | about 73 | 822 windows | check1 V4 |

The human on the same ruler:

| Human test | HLI | Sample |
|---|---|---|
| Each match against his other matches | 95.7, SD 5.9 per match | 37 matches |
| Bench-sized groups of his held-out matches | 96.2, SD 2.0, lowest 91.4 | 30 draws of 4 matches |
| A whole sitting held out | 95.3, 90.2, 86.1 | 3 sittings |

So by the shipped formula the bot stands at about 80 where the player's own other day stands at 86 to 95.

### 3.2 Where the uncertainty comes from

| Source | Size | Evidence |
|---|---|---|
| Run to run, one bench | SD 3.61 (95 % interval 2.7 to 5.4) | 17 replicate pairs |
| Of that, the gate | 98.9 % of the variance of the segment part | 8 benches; without gate SD 0.44 |
| Choice of the 37 reference matches | SD 2.0; the published level lies 2.3 above the bootstrap mean | 25 draws |
| A 12-match reference alone | 88.2 +- 3.1 on the segment mean; three real sittings differ by 5 to 8 | 8 draws, 3 sittings |
| Amount of bot data in the detector | AUC 0.82, 0.87, 0.90, 0.91 for 4, 8, 16, 32 bot matches: minus 7 to 8 points for the same bot | 822 windows |
| Detector control | 0.55 in the tool; 0.61, 0.69, 0.79 for a real sitting | 3 sittings |
| Selection of the shipped run | first run 87.4, later runs 80.1 | 8 runs |
| Build | all benches ran on the 12-14 build; the game changed since | bots F12, not re-checked |

Three consequences that passed the check:

- **One bench cannot show a change under about 7 to 9 points.** With 80 % power, 4 benches per arm resolve 7.1 points, 6 resolve 5.8, 12 resolve 4.1. Two points need about 50 per arm.
- **Without the gate the totals have SD 1.4.** Then about 8 benches per arm resolve 2 points.
- **Scores are comparable only at one calibration, one bench size and one map mix.** Every new human match added to the reference lowers all bot scores through the detector, with no change in the bots.

### 3.3 The other bot kinds

| Kind | Segment mean | Without gate | Player's own rating, 0 to 100 | Sample |
|---|---|---|---|---|
| Dumb | 0.0 | 58.8 | 1.5 | 100 segments, 12 matches |
| LLM | 14.3 | 77.1 | 71.6 | 116 segments, 13 matches |
| HumanLike | 23.2 | 79.7 | 87.9 | 104 segments, 12 matches |
| TOKEY FIT, benches | 89.9 | 96.4 | none | 108 segments |

The order Dumb, LLM, HumanLike, TOKEY FIT holds in every sitting and every score variant. The level does not match the ratings: bots the player rated 88 score 23.

## 4. What the score measures well and badly

### 4.1 Well

- **Coarse ranking of bot kinds.** Every variant separates them (HumanLike 24 to 82 against 92 to 96 for the fitted bot).
- **Which measure differs.** Eight measures have the same sign in 9 of 9 benches (flick shape, first-sight aim error, spray length, reload rate). The per-feature table is the most useful output of the tool.
- **Behaviour, not frame rate.** Two benches at 35 to 70 Hz against the same profile at 85 to 155 Hz: a classifier between them gives AUC 0.51 and 0.45. E_tremor against frame rate over 726 segments: rho -0.04.
- **Bench and live play look alike to the detector.** HumanLike in live matches against HumanLike in benches gives AUC 0.54 once `crouch` is left out. This covers HumanLike only; TOKEY FIT has no live matches on these builds.
- **An unseen map costs the human 0 to 4 points** (96.3, 96.2, 92.1, 91.7). The session weights 1 and 0.5 are harmless (90.0 against 89.9).

### 4.2 Badly

1. **The gate is a cliff.**
   - It makes 98.9 % of the run-to-run variance of the segment part and costs the bot about 5 points.
   - On the bot side 70 % of the excess is one measure, E_tremor.
   - On the human side it trips on fitted coefficients. One real human segment scores 31.8 because D_fitts_a and D_fitts_b, intercept and slope of one fit, are counted as two faults.
   - It also makes the dependence on the reference: without the gate the bot scores 95.1 to 96.6 on all 27 references tried.
2. **The gate still holds a real signal.** E_tremor trips in 16.1 % of 726 bot segments against 1 of 80 human segments. At 12 segments per bench this reads as noise; pooled it is the one segment-level statistic with a large, stable difference. It should be reported as a rate, not multiplied into the headline.
3. **The similarity part is near its ceiling.** Without the gate the bot is 0.65 points under the human (96.26 against 96.91). 83 % of all feature values of both sides lie in the dead zone. The gap is real (p 0.0003 with 96 against 80 segments) but far too small for one bench.
4. **The detector is not a property of the bot.**
   - Its AUC grows with the number of bot windows. All 32 matches with one eighth of the windows give 0.819, the same as 4 whole matches. So it is the window count.
   - Its null is biased: bench-sized groups of held-out human matches read 0.39, and the clip at 0.5 hides this.
   - Its control mixes sittings and maps in both halves. A real new sitting reads 0.61 to 0.79.
   - It reads the map: the player on Saltworks against the player elsewhere gives 0.856, more than one bench against the player (0.84).
   - The floor of 0.02 puts all old bot kinds at the same factor 0.556.
5. **The detector is the only part that moved in 61 iterations,** and it is 66 % of the bot's loss at bench size (gate 19 %, similarity 15 %).
6. **The score has no outside anchor.**
   - Rating against score: rho 0.76 with all 37 matches, 0.28 without the Dumb matches (p 0.17).
   - Bot kind alone explains 87 % of the ratings; adding HLI gives 87 %.
   - Centred within sitting and bot kind: rho -0.37 to -0.40. Without the gate: +0.03.
   - So "HLI 90" is a target of this formula. It does not mean "a person cannot tell".
7. **Reference details that move numbers.**
   - Segment cut: 7 full-length matches got 2 segments of 150 s and 6 got 3 of 100 s, by a rounding accident. Segment length moves the human's own score (rho +0.42; 94.3 against 96.1).
   - Gun: the gunplay reference is 12 MK18 matches and 12 other-gun matches; the bots carry MK18 only. This moves tap share, kick and reload rate.
   - Map: one median over four maps. Saltworks reads about 1.5 points lower for bot and human alike.
   - Aim error: in schema 5 the human's aim error with sights up is measured against the view, while his rounds left along the sight (median offset 0.44 deg, a floor). The bot, with offset 0, was fitted to those values. Size of the effect not measured.

## 5. Bot faults that passed the check

Player values are from 2aiA and nda4 unless said. "MK18 only" means the player's 12 MK18 matches, so the gun is held equal.

| Fault | Player | TOKEY FIT | Sample | How sure |
|---|---|---|---|---|
| Spray length, median | 1.16 s | 0.81 s (ratio 0.70 to 0.74 under three definitions) | MK18 only; 36 bot map runs | sure |
| Rounds per string of 5 or more | 14.5 | 10 | MK18 only | sure |
| Sprint length, median | 0.83 s | 0.48 s | 37 matches; 108 series, from events | sure |
| Sprints under 0.3 s | 15 % | 38 % | same | sure |
| Sprint ends in a shot within 0.25 s | 26 % | 6.4 % | same | sure |
| Sprints per alive minute | 11.2 | 18.7 | same | sure |
| Recoil pull begins | round 3 to 4 | round 6 | MK18 only, about 390 and 1500 shots per round | sure |
| Pitch error of round 1 | -0.41 deg, then drifts lower | -0.92 deg, then exactly 0.00 from round 5 | same | sure |
| Reloads per minute | 6.7 (MK18) | 4.5 | 12 matches; 108 series | sure |
| Left-right key change with no frame at rest | 6.5 % (123 of 1,898) | 61.8 % | 24 matches; 24 actors | sure |
| Still hand while roaming (50 ms windows with no look input) | 0.26 to 0.28 | 0.11 to 0.17 | same | sure |
| Trigger release after the last round | median 418 ms | 8 ms | 202 and 67 run-outs | sure of the numbers; cause open |
| E_tremor spread between segments (SD of log) | 0.27 | 0.67 | 80 and 108 segments | sure; cause open |
| E_tremor trips per 100 segments | 1.25 | 16.1 | 80 and 726 segments | sure |
| Aim error when an enemy first appears | 16.4 deg | 30.7 deg | 9 of 9 benches same sign | sure of the sign |
| Flick shape too uniform (D_ttp_sd) | 0.197 | 0.164, z -2.1 to -4.0 | 9 of 9 benches | sure of the sign |
| Mean view pitch persists inside a match | lag correlation 0.55 | about 0; spread 0.39 of his | 672 and 926 windows | sure |
| Sprint share by map | 0.12 (TestRange) to 0.33 (Saltworks) | 0.17 to 0.26 | same | sure |
| Tap share per match | 0.06 to 0.78 | 0.34 to 0.66 | 12 MK18 matches; 36 | sure |

Notes to the table:

- **Tremor.** The bot's tremor level is right (medians 0.355 and 0.391). Its spread is 2.5 times his, and the trips go both ways (7 % above +3, 7 % below -3). A change that only raises or lowers tremor cannot fix it. Nobody has looked at the raw tracking runs yet, so "bot jitter" against "estimator tail" is open. A small sampling part exists (rho -0.21 with alive time).
- **Trigger release.** The player's values bunch at 418 to 544 ms. That fits a game rule that drops the fire bit during the reload as well as a finger. The schema 7 Keys file decides.
- **Strafe.** The logged value is the combined axis. Whether the player has a gap between the keys or an overlap cannot be told in schema 5.
- **Pattern behind several rows.** The player varies by map and by match; the bot is always in between. This is what the data ask for instead of "slow states" (section 9).
- **A tension between two proposed fixes.** The bots note proposes hand noise that never stops, also while roaming. The player's hand rests in 27 % of the 50 ms windows while roaming, and the bot's already rests too rarely. A noise fix must keep real rest and should be put on the mouse's count grid. This is my reading of the two notes; it was not tested.

The cause of each fault in the code (bots F13) was read, not measured, and was not re-checked. Three mechanisms have a measurement behind them: the per-frame rebuild of `fire`, the fire gate that opens while the pitch is still closing from below, and the key-mix gate that cuts sprints at path corners.

## 6. What the new recordings must bring

### 6.1 What they are needed for

1. **A fourth sitting.** The honest detector control (one sitting against the others) rests on three values, 0.61, 0.69 and 0.79.
2. **Human values in schema 7.** No real schema 7 human match exists. Open until then:
   - the aim error against the aim line and against the view, from the same match;
   - trigger release after the last round, from the Keys file;
   - gap or overlap in the strafe keys, from the Keys file;
   - the true count grid of the mouse, from the Mouse file, for the look sign flips;
   - human values for the schema 7 only measures (sideways recoil answer, on screen to first shot, crosshair on body to shot, near-miss reaction).
3. **An MK18-only gunplay reference.** 12 old MK18 matches plus the new ones.
4. **A clean hold-out.** Four matches, one per map, named before recording.

### 6.2 Settings

- Plain launch, no -lr2 flag. Sensitivity 1, ADS 0.75, FOV 90. Toggle aim, auto sprint and frame generation off.
- The same window shape as before (aspect 2.39). The "enemy in view" gate is 53.34 deg there; 16:9 gives 45.0 deg.
- At least 90 Hz. The 12-18 matches on the Unity 7 build ran at 53 to 92 Hz.
- Free for all, 4 opponents, 4 maps x 3 matches, 300 s, MK18 with holographic sight for the whole match.

### 6.3 Checks on the first match, before the other eleven

- **Peak turn speed and frame rate.** Expected 389 to 590 deg/s (median 466) at 4 opponents. If it is near 300, the 12-18 drop came from the build or the frame rate, and the new matches cannot join the old reference at all.
- Schema 7, row counts equal to Meta, Keys and Mouse files present, window aspect in Meta.
- Time from DEATH to RESPAWN for the player and for the bots.

### 6.4 Rules

- **Do not replace the reference.** Twelve matches alone move a bot score by 3 to 5 points (1 SD).
- **Repair the detector first.** Otherwise the added human windows lower every bot score.
- **Fix the segment cut first** (fixed parts, the same for bench and reference).
- **Two aims need two sets.** The reference needs the old settings. The study plan asks for RESPAWN 8.0 s, which nearly doubles the player's dead time and changes the pace. Record the reference set first. Do not mix a changed respawn rule into the reference.
- The 13 Skirmish matches of 12-18 stay out of the reference. This is right under every explanation of their low scores (48 to 57 on the old reference).
- A hold-out from the same sitting can only show a break. A real last test needs a second new sitting on another day.

## 7. Ranked list of changes

No gain quoted below is measured. Gains for the score repairs follow from re-scoring cached data. Gains for the bot changes are estimates of the bots note, and each is under what the present bench can resolve. For that reason the test of each bot change is its own measure, not the total.

### 7.1 Score

| Id | Change | Expected effect | Effort | Risk | Test |
|---|---|---|---|---|---|
| S1 | Gate out of the headline. Bound the excess per measure. Take fitted coefficients out of the gate (D_fitts_a/b, D_ms_slope, D_ms_icpt, D_dur_slope, A_psd_slope); count one fit once. Report trips per 100 segments beside the score. | Bench SD of totals 3.6 to about 1.4. Bot level +5 by formula. Human outlier 31.8 gone. Reference effect at 12 matches 3.1 to 0.4. | 1 day, score.py only | The headline jumps with no change in the bots: say so, re-score the history. | Re-score the 61 cached benches: SD of the 8 same-profile runs under 1.5; no human segment under 80; trip rate 16 against 1 per 100 still printed. |
| S2 | Detector at fixed window counts on both sides, averaged over draws; frozen human window set; same map mix; control built like the test (one sitting out, or bench-sized held-out groups); AUC printed with its SD; no floor at 0.02. | C no longer depends on bench length or on later recordings. Level by formula +4.5 from the control, minus up to 7 if the count is set high. | 2 days, score.py and hli3_eval.py | The control is poorly known with 3 sittings. | Same bots at 1, 2, 4, 8 benches give C within 0.02; held-out human groups read C near 1. |
| S3 | Decision rule: no decision on one bench; arms alternate; at least 8 benches per arm after S1; a chosen profile is run again before it ships; decide on the detector and on per-feature gaps. | Ends shipping on noise maxima (87.4 then 80.1). | bench time only | More bench hours per decision. | Base arm against itself gives no "win" in 20 tries of the rule. |
| S4 | Reference hygiene: fixed segment cut; MK18-only gunplay reference or bots that draw the player's guns; re-score all old benches on every new calibration. | Removes a length bias of up to 1.8 points and the gun mix in tap, kick and reload measures. | 1 day | Old published numbers change. | Reference segments all one length; tap share by gun no longer in the gap table. |
| S5 | One aim-error definition for both sides and both schemas; correct the sentence in data.py that says the round left along the view until schema 5. | Stops the human's sight offset (0.44 deg floor) from sitting in the bot's aim target. Size unknown. | 1 day after the first schema 7 match | None for the score. | First schema 7 human match scored both ways; table of shifts per measure. |
| S6 | New measures on both sides: trigger release after the last round; strafe change with no rest; still hand while roaming. Look sign flips wait. | Three measures with little or no overlap between player and bot; direct tuning targets. | 2 days, features.py | Trigger release may be a game rule; raw input needs the count grid on the bot side. | Values on the first schema 7 match equal the schema 5 values of section 5. |
| S7 | Documents: "best single run 87.39" is a noise maximum; the method page calls the E_tremor trips sampling; "90" is a formula target; the Studio page says TOKEY FIT exists only in bench logs. | Readers stop taking 87 or 90 at face value. | 2 hours | None. | Read-through. |
| S8 | Bench hygiene: fixed seeds, build stamp written by the running player, benches on the present game. | Makes a later result provable. | 1 day | Basis (weak provenance) was not re-checked. | Two runs with one seed give equal totals. |

### 7.2 Bots

Do these after S1 to S3 and a new baseline. Each test is the measure itself, with the gun held equal.

| Id | Change | Expected effect | Effort | Risk | Test |
|---|---|---|---|---|---|
| B1 | Keep the planned trigger press: latch it, end it only on empty magazine, death or a drawn early release. | Spray median 0.81 to about 1.16 s, p90 1.53 to about 2.6 s. Estimate +0.5 to +1 HLI. Large for the ear. | 1 day, BotController.cs UpdateCombatInputs | Fire into walls; magazines run dry sooner. | Shot strings of 5 or more: 0.96 to 1.30 s, 10 to 14.5 rounds, MK18 only, from SHOT events. |
| B2 | Sprint with a drawn minimum length, through path corners, until the first shot. | Median 0.48 to 0.83 s; under 0.3 s 38 to 15 %; ends in a shot 6 to 26 %. Estimate +0.5 HLI. Removes a visible stutter. | 1 day, BotController.cs sprint block | No clip for diagonal sprint; more deaths while sprinting. | The four sprint rows of section 5, from events. |
| B3 | Recoil: no press while the pitch still closes from below; pull from round 2 to 3; allow a small error after round 5. | Pull begins at round 3 to 4; first-round pitch error near -0.4 deg. Estimate +0.3 to +0.5. | 2 days | More hits, on top of the closed hit-box slit. | Pull per round and pitch error per round, MK18 only. |
| B4 | Reload like the player: a draw after a fight by magazine fill. | 4.5 to about 6.7 a minute. Estimate +0.4. | half a day | Caught while reloading. | Reloads per alive minute from events. |
| B5 | Tremor: first look at the raw tracking runs (tremor_trace.py), then one continuous, band-limited hand noise on the count grid that keeps real rest. | Spread of log E_tremor 0.67 to about 0.3; trips 16 to under 3 per 100. Up to +3 on the present formula, about 0 after S1. | 3 days | Tight tolerances; may worsen the still-hand measure; hit rate moves. | Spread between segments; trips per 100; still hand while roaming at 0.26 to 0.28. |
| B6 | Strafe change with a short rest of the axis (about 46 ms), after the Keys file shows gap or overlap. Trigger held after the last round, after the Keys file shows it is the finger. | Swap share 62 to about 6 %; release 8 ms to some hundred ms. A candidate for the detector's key tell; untested. | 1 day | Wrong model if he overlaps the keys. | Both measures of S6. |
| B7 | Play by map and by match: sprint share and key mix that depend on the map as strongly as his; a slow component of view pitch; a tap or spray lean per match. | The only checked route to the detector besides B6. Size unknown, may be 0. | 1 week | Fits 4 maps with 9 matches each; medians of other measures move. | Share of window variance between maps 0.03-0.09 to 0.12-0.30; pitch lag correlation to about 0.5; pooled AUC at fixed windows. |
| B8 | Flick variety: continuous spread of time to peak; small corrections in place of the frozen dwell. | D_ttp_sd, D_subs_mean, D_over_rate toward 0. Estimate +0.5. | 3 days | Gate; time-to-peak measures also move a little with the log's time precision (not re-checked). | The three D rows on 8 benches. |
| B9 | Look where enemies come from while roaming, with no use of true positions. | First-sight aim error 30.7 to about 18 deg. Estimate +0.3. Strong for a watcher. | 1 week | Looks all-knowing if positions leak. | E_acq_err50; reaction times unchanged. |
| B10 | Re-fit hit and aim numbers after the hit-box fix, on schema 7 recordings, shot line to sight line. Mark hit, damage and K/D measures of old benches as not comparable. | Prevents a silent rise of bot hits. Size unknown. | 2 days after the recordings | Basis (slit, drawn sight) was not re-checked; only the 0.44 deg offset was. | Hit rate by height of the shot line, first schema 7 match. |

The grenade rate (4.3 to 6.3 a minute, player 6.4) is the one proven gain of the last nine benches. Grenades are limited per life since B331, so it is untested in the present game. It needs one bench there.

### 7.3 Study

| Id | Change | Expected effect | Effort | Risk | Test |
|---|---|---|---|---|---|
| T1 | Clips of 10 to 15 s with the watched soldier alive throughout and not within 2 s of a respawn. | Removes a perfect label: bots are dead 2.00 s (n 2817), the player 4.20 s median (n 589), one overlap in 589. | picker change | Few clean clips: about 20 pairs of 15 s in today's material. | No clip holds a death. |
| T2 | Measure the respawn rule in one test match before relying on RESPAWN 8.0 s. | Tells whether the label can be closed without code. | 1 match | It changes the pace; never mix into the reference. | DEATH to RESPAWN equal for player and bots. |
| T3 | Player and bot from the same match and build, both with MK18 and holographic sight. | Removes gun, build and render path as labels. | recording rule | None. | Inventory of the clips. |
| T4 | Ratings files with rater, match folder, soldier id, clip start and length, build; no slider that starts at 50. | Makes a rating joinable to the score of the clip. | 1 day, TuringTestSession.cs, ReplayStudio.cs | Code reading not re-checked. | A rating row can be joined to its HLI window by script. |
| T5 | Outside raters, 12 or more; the owner rates too and is analysed apart. | First blind numbers that are not the player's own. | people | One rater with 20 pairs has power 0.25 at a true accuracy of 0.65. | Catch trials with Dumb bots above 80 %. |
| T6 | Rate the fitted bot at all. The two-PC live test exists and was never run with a person. | First judgement of TOKEY FIT by anybody. | one evening, a second person | Respawn label remains there too. | A study_*.csv with rounds. |
| T7 | A second and a third human player, 5 matches each, on the same build. | The only way to learn whether HLI scores other people as human, and to measure the prior. | two guests | None. | Their matches scored on the reference. |
| T8 | For a validation of HLI: at least 6 bot versions spread over HLI 0 to 85. | Inside 70 to 85 nothing is detectable (power 0.07 to 0.18, assumed spreads). | recordings | Power figures are orders of magnitude only. | Rank test over versions. |

## 8. What to run first once the new matches are there

In this order. Steps 1 to 6 are light and read only.

1. **Each match, as soon as it is written:** `py -3 human_ref/accept_match.py <folder> --plan` (in this folder; about 1 s). REJECT means play that map again. REVIEW means write the cause down before any score is seen. The script is a smoke test; its ranges come from the old matches.
2. **First match only:** frame rate, peak turn speed (389 to 590 expected), schema and row counts, window aspect, DEATH to RESPAWN times. Stop and report if the turn speed is near 300.
3. **All twelve, untouched, on the shipped reference.** Expected mean about 95.7; a mean of 4 matches has SD 2.8; a mean under 88 is a break. Score the aim error both ways (view and aim line) and take presses from frames on both sides.
4. **Shift per measure, new against old, in tolerances.** Repair or switch any measure that moved for a logging reason before the matches join.
5. **Detector, new sitting against the three old ones.** Expected 0.61 to 0.79. This value joins the control.
6. **Human values of the open measures:** trigger release after the last round from the Keys file; gap or overlap of the strafe keys; the mouse's count grid; then the schema 7 only measures.
7. **Then the new reference:** 37 old plus 8 new (2 per map), 4 held out, all weights 1, fixed segment cut, MK18-only gunplay part, with S1 and S2 in the score. Re-score all cached benches on it.
8. **A new baseline:** 8 benches of the shipped profile on the present build, with the reference's map mix. This is the number every later change is compared with.

## 9. What did not pass the check

1. **"Tune on the score with the prior off and no gate."** Not shown. Over 61 benches no variant of the segment part varies more than between 8 runs of one profile (SD 0.71 against 0.67; 0.51 against 0.44).
2. **"The gate is noise."** Half right. It is noise at 12 segments and a real difference at 726.
3. **"The similarity part has stopped measuring."** Too strong. The gap of 0.65 is significant with about 100 segments.
4. **"The bot has no slow states; add states of 20 to 60 s."** Wrong reading. With each match's mean removed the player is as memoryless as the bot (sprint 0.03, fire -0.05). The persistence is by map and match. The ammo value (0.47) is the gun mix. Only view pitch persists.
5. **"The bot taps too much close up."** Mostly the gun mix. With MK18 only the gap under 15 m is 4 points, inside the noise. Beyond 15 m it stands (+10 to +13).
6. **"Single taps are the largest gap (H_b1, z +4.1)."** It is 3.8 % against 1.2 %, inflated by the logit floor.
7. **"The bot's kick is smaller."** The kick is identical for MK18 on both sides.
8. **"Six benches per arm see 2 points."** They resolve 5.8 points at 80 % power.
9. **"Two sittings of the player cannot be told apart (0.497)."** True for one pair. Against 3hjH: 0.76 to 0.77.
10. **"The bot's windows are 0.54 to 0.79 times as varied."** Selective. The median over 30 measures is 0.89; 9 are under 0.8.
11. **"The number of opponents changes his hand."** Cause not shown. Head count, build, frame rate, match length and order are one bundle, and there is no dose-response inside the reference (rho -0.02).
12. **"RESPAWN 8.0 s closes the respawn label."** Not shown; no test match. The constants give 4.9 and 7.0 s, the old matches measured 4.2 and 6.3 s. (The 12-18 matches measured 4.91 and 7.01 s, so the constants may fit the newer build. This is my reading of the turing note, not a new measurement.)
13. **"TOKEY FIT flips the yaw sign 3 times as often."** With a sensor that emits whole counts it is 1.4 to 2.0 times, and the ranges overlap at the 0.07 deg grid.
14. **"Trigger on empty: a factor of 70."** 75 % of that time is while the reload already runs. Outside the reload the factor is 18. The measure was redefined (section 5).
15. **"He lifts one finger 30 to 87 ms before the other goes down."** Not shown. Gap and overlap read alike in the logged axis.
16. **"The acceptance script passes all old matches."** Circular; its ranges come from those matches.
17. **"One rater with 20 pairs has power 0.44."** Exact value 0.25.
18. **"The ratings validate HLI inside HumanLike (+0.59)."** A sitting effect.
19. **"Shipped profile 87.4" or "81".** The 87.4 is the run it was chosen on. Later runs give 80.1.
20. **Every gain figure of the ten bot changes.** None is measured.

## 10. Not re-checked

These stand as the area wrote them. Treat them as leads.

- **metric:** the injection table (F4: reactions, recoil, overshoot, low-pass) and the feature audit (F7: 32 pairs above 0.9, 17 near-constant measures, about 22 independent dimensions).
- **new_log:** all schema 7 test-log items (reader, time precision, press source, file consistency, pose file, hits, recoil parts, near misses) and the empty `shown_fps` and `render_latency_ms` columns.
- **bots:** bench provenance (F12), the drawn-sight and hit-box slit readings (F7, F11), the code-path table (F13), the bench conditions (F14).
- **human_ref:** the inventory (F1, F2), the 12-18 breakdown (F5), the larger bootstrap sizes (F13), order effects (F14).
- **turing:** quality of the 37 ratings, the study tools' columns, clip and pair supply, the list of source labels beyond respawn, the multi-rater power figures (assumed spreads).

## 11. Files

- Area notes: `session notes: metric.md`, `human_ref.md`, `bots.md`, `new_log.md`, `turing.md`
- Checks: `session notes: check1.md`, `check2.md`
- Scripts and tables: the folder of the same name beside each note.
- Notes of this report: `session notes: report_notes.md`
- Machine-readable actions: `session notes: actions.json`
