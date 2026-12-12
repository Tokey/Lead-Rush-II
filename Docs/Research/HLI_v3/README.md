# HLI v3: how human do the TOKEY FIT bots play?

HLI v3 compares bots with the player's own matches (`5_Tokey_2aiA`, plus `4_Tokey_3hjH` and `3_Tokey_Rq4f`) on 255 measures in 14 domains. It also runs a classifier test: can a model tell 10 s windows of bot play from the player's? The player's own matches score about 96 when each one is held out of the reference. The goal is TOKEY FIT bots at 90 or more.

**Now:** the latest run, `v3i47`, scored **81.83** (80 % interval 70.8-87.9, detector AUC 0.842). The best so far is **87.39** (`v3i27`). The latest per-segment mean is 95.08, so the detector term (0.5 = it cannot tell bots from the player) is what holds the score down.

- [Method, diagnoses per iteration, and is HLI the right measure?](HLI_V3_METHOD.md)
- [Every term of the newest run, evaluated](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/HLI_v3/hli-v3-terms.html) ([source](hli-v3-terms.html))
- [Full iteration table (domains, tells, re-scores)](ITERATIONS.md) · [Gunplay by range](BY_RANGE.md) · [All 255 measures](FEATURES.md) · [2aiA match breakdown](BREAKDOWN_2aiA.md)

| Run | Time | TOKEY FIT HLI v3 | 80 % interval | Segment mean | Detector AUC | What changed |
|---|---|---|---|---|---|---|
| v3i01 | 2026-12-10 17:49 | **30.46** |  | 45.76 | 0.987 | baseline: iter29 profile on player build 12.10.26.1 (first HLI v3 player bench) |
| v3i02 | 2026-12-10 18:02 | **46.75** |  | 65.42 | 0.97 | B206 scan look-around + pan dy (build 12.10.26.2); no jumps/slides; 2aiA gunplay knobs (recoil 0.5, ADS curve, stop-to-shoot 0.35, HS 0.05, burst pause 0.45, range 24, faster flicks, more corrections) |
| v3i03 | 2026-12-10 18:16 | **54.66** |  | 81.81 | 0.976 | scan v2 (build 12.10.26.3): mouse-like discrete moves + rests, world-fixed view, sightline-scored pans (no walls), split swipes, main sequence 22.4*A^0.67; recoil 0.8; tremor 0.035 |
| v3i04 | 2026-12-10 18:36 | **53.32** |  | 77.31 | 0.972 | timed taps/sprays by range (tap 0.114 s, spray 1 s, ~55 ms between taps), aim height by range (0.92 deg from 10 m), ADS midpoint 8.5 m, view-offset prior (diagonal sprint, strafes), corrections 1.0, tremor 0.05, jitter 0.07, recoil 0.95/0.75 (build 12.10.26.4) |
| v3i05 | 2026-12-10 23:20 | **58.82** |  | 81.06 | 0.959 | v3i05: corrections (casual, chained, post-pan), sprint steering as sub-moves, pan landing error, tremor, aim-low base+spread, stop-to-shoot by range, no W while firing past 25 m, ADS min-hold; review fixes r2; f3 features |
| v3i06 | 2026-12-10 23:48 | **68.93** |  | 89.26 | 0.931 | v3i06: view offsets sampled from the player time shares (far look points), shorter sprint rests, key hysteresis, reload top-off 0.45 + post-burst 0.25, recoil pull cap 1.08, hip aim lower, tremor 0.062, tighter tap gaps, second corrections 0.6; review r2 fixes |
| v3i07 | 2026-12-11 00:02 | **63.32** |  | 84.9 | 0.948 | v3i07: offsets sampled also under fresh threats (0.6), pre-distorted offset tables, bigger sprint look movements, less stop-to-shoot (far 0.38), tremor 0.052, more and larger small-flick overshoots, wider time-to-peak mix, more chained corrections |
| v3i08 | 2026-12-11 00:18 | **65.1** | 50.1-73.7 | 88.02 | 0.949 | v3i08: tighter tracking (velocity match 0.80, cap 0.95, lag 0.10 s, re-aim 0.10-0.18 s), earlier and smaller corrections (0.03-0.09 s, 0.5 deg), offsets drawn twice and chosen by sightline and threat, threat sampling 0.25, view pitch trait 7.5 +- 1.2 |
| v3i09 | 2026-12-11 00:51 | **64.8** | 49.4-73.0 | 86.69 | 0.946 | v3i09: casual flicks on the main sequence without the 185/240 cap, post-flick holds x0.3, table offsets held relative to the run direction, sights down 0.35 s and strafe kept 2 s after losing sight, threat sampling 0 and pitch 6 +- 2.9 (v3i06) |
| v3i10 | 2026-12-11 01:10 | **71.51** | 56.7-78.9 | 86.0 | 0.891 | v3i10: ADS only within 12 deg of the target (lead 0.08 s, idle ADS 0.03), empty-magazine reload 0.10-0.32 s after the last shot, bigger and more frequent view moves while sprinting (micro x3.0, rest x0.45), two-part flicks and pans (flickDualProb 0.45) |
| v3i11 | 2026-12-11 01:20 | **72.95** | 53.4-80.3 | 92.2 | 0.916 | v3i11 (profile only, build 12.11.26.3): ADS min-hold 0.45 s, no idle ADS, sprint steer gain 0.7, sprint rest x0.3, fewer walking back-looks (165-180 bin 0.08 -> 0.02) |
| v3i12 | 2026-12-11 01:29 | **71.86** | 55.5-79.2 | 87.6 | 0.899 | v3i12 (profile only, build 12.11.26.3): view pitch 7.0 deg down off combat, strafe kept 3.5 s after losing sight |
| v3i13 | 2026-12-11 01:39 | **72.22** | 56.5-79.7 | 87.55 | 0.895 | v3i13 (profile only, build 12.11.26.3, base v3i11): longer pan dwells (scanHoldProb 0.2), view pitch 7.0 deg down off combat |
| v3i14 | 2026-12-11 01:51 | **74.27** | 58.4-81.3 | 90.59 | 0.896 | v3i14 (build 12.11.26.4, base v3i11): sights kept up across pauses up to 1.2 s within a fight (adsKeepPauseSec) |
| v3i15 | 2026-12-11 02:00 | **71.22** | 56.1-78.6 | 86.23 | 0.896 | v3i15 (profile only, build 12.11.26.4, base v3i14): sights kept up across pauses up to 2.0 s |
| v3i16 | 2026-12-11 14:40 | **63.36** | 48.3-71.5 | 80.25 | 0.925 | v3i14 + post-kill hold fix, route-corner look and threat scan, grenade context (nda4 findings); build 12.11.26.5 (motion scaling, replay fixes) |
| v3i17 | 2026-12-11 14:55 | **77.91** | 66.2-84.5 | 90.9 | 0.853 | v3i16 with the grenade knobs back to default (isolates the M_burst_ads / E_tremor gate hits); build 12.11.26.5 |
| v3i18 | 2026-12-11 17:22 | **72.08** | 58.0-80.4 | 86.29 | 0.882 | v3i17 + the player's pan styles (smooth/corrective/abrupt/snap curves by size, corrective at 0.7 speed, rate noise 0.12, pitch wobble 0.01; build 12.11.26.6 with review fixes) |
| v3i19 | 2026-12-11 17:38 | **73.54** | 58.3-81.0 | 89.82 | 0.893 | v3i17 + sight-raise rhythm: no raise at an unseen target, lower debounce 0.2 s, re-raise gap 0.35 s, aim-error keep 30 deg (build 12.11.26.7) |
| v3i20 | 2026-12-11 17:49 | **74.72** | 57.9-82.1 | 93.22 | 0.904 | v3i19 without the aim-error hysteresis (adsErrKeepDeg 0): sights flicked at ADS speed slowed target switches (F_switch50 0.35 vs 0.10 s) |
| v3i21 | 2026-12-11 18:05 | **80.6** | 69.5-87.0 | 94.06 | 0.848 | v3i20 + movement keys: fight key mix (fwd keep 0.5 hip / 0.2 ADS, back 0.10 mostly S alone) and S filter (S after 0.25 s, 80 % S alone) |
| v3i22 | 2026-12-11 18:18 | **80.77** | 69.9-86.8 | 93.27 | 0.839 | v3i21 + the player's pan curves (panStyleMix 1, no rate noise, no pitch wobble) |
| v3i23 | 2026-12-11 18:39 | **76.41** | 62.6-83.3 | 92.73 | 0.885 | v3i22 + sights down for big/fast turns (adsDropTurnDeg 45, adsTurnRateLimit 150) + smaller pans (scanTurnCost 1.4) |
| v3i24 | 2026-12-11 19:03 | **79.92** | 68.8-86.3 | 91.72 | 0.835 | v3i22 + step pans (scanPanStepProb 0.75, median 36, sigma 0.8) + hunting look-down (engageUnseenPitchFrac 0.4); bench build 12.11.26.10 |
| v3i25 | 2026-12-11 23:27 | **78.72** | 68.4-85.1 | 90.2 | 0.835 | v3i24 + scanPriorUnderThreatProb 0.6, scanInterPanMedianSec 0.62, scanSprintRestScale 0.24 (profile only on bench 12.11.26.10; editor open) |
| v3i26 | 2026-12-12 00:57 | **78.77** | 66.8-85.3 | 92.73 | 0.859 | v3i24 + fire: reloadWhileVisibleProb 0.15, burstPauseSec 0.25, triggerReleaseLagSec 0.26 |
| v3i27 | 2026-12-12 05:23 | **87.39** | 79.2-92.6 | 96.01 | 0.768 | v3i26 + keys (no-forward fire past 20 m, hysteresis 12), tracking (pitch spread, vel match 0.7, shorter still holds), look offsets (sprint diagonal, walk strafe) |
| v3i28 | 2026-12-12 05:33 | **82.96** | 73.4-88.8 | 93.25 | 0.807 | replicate of v3i27 (same profile) |
| v3i29 | 2026-12-12 07:39 | **85.23** | 76.1-90.9 | 95.86 | 0.802 | CONFOUNDED (machine load, 35-70 Hz sampling; see v3i31): v3i27 + lost-sight key mix 0.5, sprint hold 1.5 s (covers Hunt), ADS raise settle 120 dps/0.2 s, far pitch noise 0.05/m from 20 m, roam pans 30 deg sigma 0.65 prior 0.6, roam pitch sd 4.2; build 12.12.26.7 |
| v3i30 | 2026-12-12 07:50 | **76.07** | 64.6-82.6 | 88.81 | 0.857 | CONFOUNDED (machine load, 35-70 Hz sampling; see v3i31): replicate of v3i29 (same profile), build 12.12.26.7 |
| v3i31 | 2026-12-12 08:03 | **81.09** | 71.2-87.1 | 92.41 | 0.825 | rerun of the v3i29 profile on a quiet machine (v3i29/v3i30 ran at 35-70 Hz from outside load), build 12.12.26.7 |
| v3i32 | 2026-12-12 08:20 | **81.58** | 71.5-87.7 | 92.33 | 0.817 | v3i31 + sprint hold off again (-1, v3i27 behaviour) + strip-strafe 0.8 (wf_a1a621c0-aaa: the hold covering Hunt cut exposure, fire and raised w90) |
| v3i33 | 2026-12-12 08:38 | **77.64** | 65.8-84.5 | 91.15 | 0.859 | v3i32 + strip-strafe at the current keep, sprint pan peak 0.70, tremor flattening (near noise 0.7 under 15 m, fast-target vel match +0.2 to 0.93, far tremor x1.6 from 12-30 m); build 12.12.26.8 |
| v3i34 | 2026-12-12 08:48 | **76.74** | 66.2-84.1 | 86.68 | 0.826 | v3i33 without the close-range tremor knobs (they raised the close ratio 0.42 -> 0.78), far tremor x1.6 kept (far ratio now = player), sprint pan peak 0.78; build 12.12.26.8 |
| v3i35 | 2026-12-12 09:08 | **82.65** | 72.1-88.5 | 95.33 | 0.834 | baseline: the shipped v3i27 profile unchanged on bench build 12.12.26.8 (all new knobs at defaults) |
| v3i36 | 2026-12-12 09:17 | **73.7** | 63.3-80.4 | 84.08 | 0.842 | candidate A: v3i27 + lost-sight key mix 0.5 + strafe-instead-of-standing 0.8 at the current keep + far pitch noise 0.05/m; run 1 of 2; build 12.12.26.8 |
| v3i37 | 2026-12-12 09:27 | **80.85** | 69.1-87.3 | 95.52 | 0.858 | candidate A again (replicate of v3i36); build 12.12.26.8 |
| v3i38 | 2026-12-12 13:49 | **86.95** | 79.3-92.1 | 94.37 | 0.753 | candidate B: v3i27 + far fire gate 0.07 m/m past 15 m (no brake) + lost-sight fire 0.5 s (wf_669db6e7-315 fire analyst; review wf_ed28af86-886); build 12.12.26.9 |
| v3i39 | 2026-12-12 13:59 | **78.78** | 67.8-85.6 | 90.8 | 0.841 | candidate B: v3i27 + far fire gate 0.07 m/m past 15 m (no brake) + lost-sight fire 0.5 s (wf_669db6e7-315 fire analyst; review wf_ed28af86-886); build 12.12.26.9 |
| v3i40 | 2026-12-12 14:10 | **74.61** | 62.5-82.0 | 85.35 | 0.843 | candidate C: v3i27 + B fire knobs (far gate 0.07, lost-sight fire 0.5) + A key knobs (lost-sight key mix 0.5, strip-strafe 0.8 at current keep, far pitch noise); build 12.12.26.9 |
| v3i41 | 2026-12-12 14:19 | **81.02** | 71.3-87.0 | 91.78 | 0.819 | candidate C: v3i27 + B fire knobs (far gate 0.07, lost-sight fire 0.5) + A key knobs (lost-sight key mix 0.5, strip-strafe 0.8 at current keep, far pitch noise); build 12.12.26.9 |
| v3i42 | 2026-12-12 14:51 | **82.59** | 72.3-88.7 | 95.1 | 0.832 | candidate D: v3i38 fire gate + sprint-only main sequence K21.5 exp0.65, sprint pan step 30deg s0.7, behind 3/min, peak 1.0 (build 12.12.26.10) |
| v3i43 | 2026-12-12 15:00 | **79.38** | 69.9-85.9 | 89.27 | 0.816 | candidate D: v3i38 fire gate + sprint-only main sequence K21.5 exp0.65, sprint pan step 30deg s0.7, behind 3/min, peak 1.0 (build 12.12.26.10) |
| v3i44 | 2026-12-12 15:30 | **73.92** | 62.1-81.7 | 85.1 | 0.85 | candidate E: B (v3i38) + walking inter-pan gap x1.5, fresh-threat gap x1.3 (profile only, build 12.12.26.10; workflow wf_393d077b-56e) |
| v3i45 | 2026-12-12 15:40 | **80.0** | 70.0-86.5 | 89.37 | 0.807 | candidate E: B (v3i38) + walking inter-pan gap x1.5, fresh-threat gap x1.3 (profile only, build 12.12.26.10; workflow wf_393d077b-56e) |
| v3i46 | 2026-12-12 16:11 | **75.95** | 65.2-83.0 | 86.0 | 0.83 | candidate F: B (v3i38) + scanGapNeedsActualSprint (walker pan pacing unless really sprinting, grace 0.4 s); build 12.12.26.11; workflow wf_696a5056-0b5 |
| v3i47 | 2026-12-12 16:20 | **81.83** | 70.8-87.9 | 95.08 | 0.842 | candidate F: B (v3i38) + scanGapNeedsActualSprint (walker pan pacing unless really sprinting, grace 0.4 s); build 12.12.26.11; workflow wf_696a5056-0b5 |
