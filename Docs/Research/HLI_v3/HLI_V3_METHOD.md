# HLI v3: the Human-Likeness Index, rebuilt on the 5_Tokey_2aiA session (Dec 10)

Owner: Claude `claude-opus-5-5` (board row B206). Code: [`Tools/hli3/`](../../../Tools/hli3/), CLI [`Tools/hli3_eval.py`](../../../Tools/hli3_eval.py), bench runner [`Tools/run_hli3_iteration.ps1`](../../../Tools/run_hli3_iteration.ps1). Every measure: [FEATURES.md](FEATURES.md). Every bench: [ITERATIONS.md](ITERATIONS.md).

## In plain words

The HLI answers one question: *if we cut a bot's match into 2-minute pieces and put each piece next to the player's own pieces, does it look like one more piece of the player?* It checks 242 things a person does without thinking: how fast and how often they swing the view while walking around, how long the view rests, how they strafe and sprint, how they flick onto someone, how they pull down against recoil, how long they spray, when they reload, where they fight from. Each measure is compared with how much the player himself varies from match to match. A bot that stays inside the player's own range on a measure loses nothing on it; the further outside, the more it loses. A second judge, a machine-learning classifier, then tries to tell 10-second windows of the bot from windows of the player. If it can, the score drops.

The rule that makes it fair: **the player's own matches must score as human.** Each of his 25 matches is scored against a reference built *without* that match (and the tolerances are re-calibrated without it too). They score 95.6 on average; the bots score 0-31.

## Data

| Session | Matches | Weight | Gunplay | Notes |
|---|---|---|---|---|
| `5_Tokey_2aiA` (Dec 10) | 12 | 1.0 | 12.07 (current) | ~150 Hz telemetry (schema 5). Rating of match 9 (queue 5, dumb bots, Saltworks) corrected 77 -> 0 at the player's request (backup kept). |
| `4_Tokey_3hjH` (Dec 7-9) | 12 | 0.5 | older | |
| `4_Tokey_Rq4f` | 1 | 0.5 | older | |

Gunplay changed between sessions, so the gunplay domains (E tracking, G recoil, H fire discipline, J range bands, L outcomes) use only 2aiA; the other domains pool all three sessions with the weights above.

**Frame-rate fairness.** Human sessions log 142-165 samples/s, the old editor benches ~42/s and player benches 70-147/s. Every log is resampled to one 40 Hz grid before any measure is taken (bin means for positions and errors, unwrapped yaw, summed look/recoil deltas, held states). The first 0.5 s after a respawn and the last 0.1 s before a death are masked. The X domain (the game's own flick detector) is used only when a log was recorded at 100 Hz or more.

**Segments.** A human match is cut into round(T/120 s) equal parts; a bench bot gives one 120 s segment per map. Segments with under 20 s alive are skipped.

## The equation

For measure *f* of a segment with value *x*:

1. **Transform** *T*: logit for shares, log for rates/times/sizes, identity for signed values (biases, slopes).
2. **Reference** from the player's segments: weighted median μ_f and robust spread σ_f = 1.4826 × weighted MAD (floor 0.05).
3. **Tolerance**: σ_eff,f = √((c_f σ_f)² + κ_f²)
   - c_f = clip(q90(|z| of held-out human matches) / 1.645, 1, 4): calibrated so the player's own unseen matches stay inside.
   - κ_f is the between-player allowance by category: biomechanics 0.10 (hands and eyes differ little between people), skill 0.35, context 0.35, style 0.55, rare events 0.90.
4. **z-score** z_f = (T(x) − μ_f) / σ_eff,f.
5. **Similarity** s_f = exp(−½ · max(0, |z_f| − 1)²). Inside one tolerance costs nothing.
6. **Domain score** S_d = (Σ w_f s_f / Σ w_f)^0.8 × J_d^0.2. Category weights w: biomech 1.5, skill 1.0, style 1.0, context 0.7, rare 0.5. J_d = exp(−½ · max(0, (D²_d − q90_d)/q90_d)) is a joint term: the Mahalanobis distance D²_d of the domain's measures together (shrunk correlation), relative to the 90th percentile of held-out human segments. It catches a bot whose measures are each plausible but whose *combination* is not.
7. **Biomechanics gate** G = exp(−0.25 · Σ_biomech max(0, |z_f| − 3)). Physically implausible motion (a pan too fast, a hold too regular) costs extra however good the rest is.
8. **Segment score** HLI_seg = 100 · G · Π_d S_d^(ω_d / Σω). Domain weights ω: A 0.10, B 0.10, C 0.06, D 0.10, E 0.09, F 0.08, G 0.07, H 0.08, I 0.07, J 0.05, K 0.05, L 0.04, M 0.06, X 0.05.
9. **Classifier test (C2ST).** LightGBM (200 trees, 15 leaves, balanced) on 30 window features per 10 s window, grouped cross-validation by match. Human-vs-human control (random halves of the player's matches): AUC 0.429 ± 0.067. C = clip((1 − AUC) / (1 − AUC_ref), 0.02, 1), with AUC_ref = min(0.9, max(0.5, control) + its SD) = 0.567.
10. **Group score** HLI v3 = 100 · (mean HLI_seg / 100)^0.85 · C^0.15.

**PSI (Playstyle Similarity Index)** is the same calculation with κ = 0: no between-player allowance, so it asks "is this *this player*?" rather than "is this *a* human?". It is the score future players' "playstyle profiles" will be checked with.

To reach 90, a bot needs both: segments near 95 and a classifier that cannot do much better than chance (AUC about 0.75 or lower for 10 s windows).

## Does it work?

**Humans score as human** (nested leave-one-match-out, 56 segments, 25 matches):

| | Mean | Median | p10 | Min | Share >= 90 | Share >= 80 | Worst match |
|---|---|---|---|---|---|---|---|
| HLI v3 | 95.6 | 97.1 | 93.1 | 74.6 | 91 % | 98 % | 87.2 |
| PSI (self) | 92.5 | 94.0 | 80.0 | - | - | - | - |

By session: 2aiA 96.4, 3hjH 94.8, Rq4f 96.2. The lowest pieces are 2aiA match 5 (Saltworks, 82.2) and 3hjH match 7 (Deadsector, 74.6).

**Bots score low, in the right order**, and the order matches the player's blind ratings:

| Bots in the player's own matches | 2aiA | 3hjH |
|---|---|---|
| DumbRobotic | 0.0 | 0.0 |
| HumanLike | 20.6 | 6.7 |
| LLM | 14.6 | 3.5 |

Per match, bot HLI (segment part) vs the player's blind rating: Spearman ρ = 0.756, Pearson r = 0.629 (n = 25). The classifier separates every bot type from the player almost perfectly (AUC 0.99-1.0), which is why the group scores sit far below the segment scores.

Old editor benches re-scored with v3 (TOKEY FIT): iter14 47.7 (best), iter29 30.1, HumanLike 10-42. The first player-build bench (v3i01, iter29 profile, ~130 Hz) gives TOKEY FIT 30.5, HumanLike 19.2.

## What gives the bots away (v3i01)

| Measure | Bot | Player | Why |
|---|---|---|---|
| Time the view rests between movements while roaming | 0.23 s | 0.10 s | bots hold still 0.3-0.7 s after every casual turn |
| Angle between look and run direction | 2.8° | 45° | bots look down their path; the player watches angles while moving (strafing) |
| View speed while sprinting | 0.9°/s | 27°/s | bots lock the view when sprinting |
| Corrective movements after a flick | 0.69 | 1.20 | |
| 4-12 Hz tremor while tracking | 0.16 | 0.37 | |
| Flick duration | 0.26 s | 0.20 s | |
| Classifier's top features | hand jitter 4-12 Hz (0.07 vs 0.18), look-move angle (12° vs 49°), sprint view speed (1.3 vs 28°/s), backpedal share, roaming view speed (8 vs 21°/s) | | |

## The player's look-around, measured (for B206)

Stable across all three sessions (2aiA / 3hjH / Rq4f), so it is a trait, not a one-off:

| Measure | 2aiA | 3hjH | Rq4f |
|---|---|---|---|
| Pans per minute of roaming (>= 15°, > 60°/s) | 61 | 59 | 61 |
| Median pan size | 35° | 36° | 31° |
| Median pan peak speed | 295°/s | 272°/s | 226°/s |
| Median view speed while roaming | 21°/s | 21°/s | 21°/s |
| Share of roaming time with the view still (< 5°/s) | 0.33 | 0.31 | 0.33 |
| Look vs run direction, median | 46° | 45° | 43° |
| View speed while sprinting, median | 22°/s | 30°/s | 19°/s |
| Sprint share / median bout | 0.19 / 0.89 s | 0.18 / 0.95 s | 0.18 / 0.93 s |
| Jumps, slides per minute | 0, 0 | 0, 0 | 0, 0 |

**Vertical part of a pan ("dy", user 17:55).** 2222 pans (2aiA + 3hjH) vs iter29 bots: pitch change / yaw change median 0.062 vs 0.034 (p90 0.21 vs 0.13); the pitch change grows like √(pan size) (1.6° on a 20° pan, 4.3° on a 60-120° pan); pans end lower on average (+0.6° to +0.8°, both directions); the path bows by 2.2 % of the pan size (bots 0.8 %); pitch is 24 % of the motion between pans (bots 15 %).

**Bot model (B206, `HumanBehaviorProfile.scanLook`).** When no enemy is in view, TOKEY FIT bots now pan like this: lognormal pan sizes (median 35°) on a minimum-jerk path with peak speed rising with √size (median 295°/s), the vertical part above (Laplace, √size, down bias, bow), an Ornstein-Uhlenbeck drift between pans (sd 20°/s, 0.25 s) with occasional focused holds, a look offset from the run direction kept Laplace-spread (scale 60°, so movement turns into strafing just as it does for the player), about 5 look-behinds a minute, a third of pans to the threat direction (last known enemy, recent noise, the brain's look point) to keep crosshair placement, AR(1) hand jitter, and a narrower (±30°), slower scan while sprinting. Every number is a profile field, so the loop tunes it without a rebuild.

## Limits

- One player. The between-player allowances κ are priors, not measured; they get measured when other people record playstyle profiles.
- 25 matches. Tolerances are calibrated on them; a new session of the same player scores 95.6 on average, with 9 % of 2-minute pieces below 90.
- The classifier sees 10 s windows; with ~150 bot windows per bench its AUC is precise to about ±0.01.
- Bench bots play bots; the player played bots too (blind), so the opponents match, but bench maps run 120 s per map.
