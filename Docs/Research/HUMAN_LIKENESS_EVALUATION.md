# Lead Rush II: Empirical Human-Likeness Evaluation, Heatmaps & Data-Driven Bot Fitting (`11.24.26.1`, `2_bqnq` fit 11-29)

The project goal is to build autonomous FPS opponents that are indistinguishable from real human players in movement, aiming kinematics, miss geometry, recoil compensation, combat timing, and tactical adaptation. The evaluation is mathematical and uses telemetry heatmaps, two-sample classifiers, and blinded human Turing tests rather than K/D parity alone.

- The lobby dual-tab system is implemented in [`SkirmishLobby.cs`](../../Assets/LR2/Runtime/UI/SkirmishLobby.cs) and [`ExperimentsTabView.cs`](../../Assets/LR2/Runtime/UI/ExperimentsTabView.cs).
- The telemetry schema and the `Data/` layout are described in [`DATA_COLUMNS.md`](DATA_COLUMNS.md).
- The offline analyzer and curve fitter is [`Tools/analyze_experiment_session.py`](../../Tools/analyze_experiment_session.py).
- The data-driven bot profile loader is [`HumanBehaviorProfile.cs`](../../Assets/LR2/Runtime/AI/HumanBehaviorProfile.cs).
- HLI v3 (current) has every term evaluated for the newest bench in **[Open rendered `hli-v3-terms.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/HLI_v3/hli-v3-terms.html)** ([HTML source](HLI_v3/hli-v3-terms.html)) · method [`HLI_V3_METHOD.md`](HLI_v3/HLI_V3_METHOD.md) · runs [`ITERATIONS.md`](HLI_v3/ITERATIONS.md)
- The dedicated interactive HLI GitHub page (formula, decay curves, 10-input simulator, v1 code audit, and v2 roadmap) is **[Open Live Rendered `human-likeness-index.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/human-likeness-index.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/human-likeness-index.html))
- The interactive visualization lab (live 3-mode animations, HLI worked examples and calculator, and the `2_bqnq` matrix) is **[Open Live Rendered `llm-architecture.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)) · **[Live Rendered `llm-bots.standalone.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html))

---

## 1. Dual-Tab Combat Lobby & Experimental Session Designer (`B153`)

The Combat Lobby separates casual matches from controlled experiments:
- The `SKIRMISH` tab provides quick 2-Team, 4-Way, Duel, and FFA matches with customizable bot slots (`TYPE`: `HUMAN` / `DUMB` / `LLM` / `FITTED`, `DIFF`: `RECRUIT`–`ADAPTIVE`, `TEAM`). The tab has no spectator toggle (moved out to Experiments).
- The `EXPERIMENTS` tab (incl. the `AI VS AI` spectator mode) builds customizable N-match experimental queues (e.g., an 8-match `4 Human-Like vs. 4 LLM` block, a `6-match 1v1 Blind Turing Test`, or `4-match AI vs AI Bench`). The tab toggles Blind Mode (hiding bot archetypes/difficulty labels in scoreboard & HUD) and Randomize Match Order, sets `20 / 30 / 60 Hz` telemetry sampling, saves and loads shareable JSON presets in `Data/Presets/`, and records post-match 0–100% Human-Likeness Turing ratings (`Ratings_*.csv`).

| `SKIRMISH` Tab (Casual Play + Type Steppers) | `EXPERIMENTS` Tab (N-Match Session Designer + `AI VS AI`) |
|---|---|
| ![Lead Rush II Skirmish Tab](../Media/lobby_skirmish_tab.png) | ![Lead Rush II Experiments Tab](../Media/lobby_experiments_tab.png) |

---

## 2. Literature Grounding & Four Competing Bot Archetypes (`B152`, `B154`, `B157`)

Matching K/D ratio (`~1.0`) and shot accuracy (`~22%`) does not produce human-like bots. A mechanical bot with fixed reaction lag and constant angular slew can achieve identical scoreboard statistics while appearing artificial to an observer immediately. Lead Rush II is guided by five primary benchmarks: 2K BotPrize / $\text{UT}^2$ (Hingston 2009; Schrum et al. 2012), Pearce & Zhu (2022) CS:GO Spatial EMD Heatmaps, Devlin et al. (2021) Microsoft Navigation Turing Test, Balabit / ESTA / CSKnow / Aim Lab mouse dynamics, and Lopez-Paz & Oquab (2017) C2ST. Based on these benchmarks, Lead Rush II compares four distinct archetypes:

| Archetype | Motor & Aim Model | Movement & Tactical Model | Experimental Purpose |
|---|---|---|---|
| **`HumanLike`** | Fitts's Law (`0.065 + 0.042·ID`) + Balabit `Beta(2.0, 3.3)` flicks, wrist bow, `125 ms` velocity lag, `1.55:1` Perlin tremor, `65–135 ms` recoil reaction delay | ADAD reversals, crouch/jiggle peeks, slide breaks, cover retreat on reload, flank/resupply | Procedural literature-grounded baseline |
| **`DumbRobotic`** (`B154`) | Linear constant-speed angular slew (`145–260 °/s`, no Fitts/Beta curve), fixed reaction delay (`0.24–0.50 s`), isotropic error cone (`1.95–3.45°`), zero recoil pull-down delay | Direct NavMesh pursuit, stops dead in combat (`0%` crouch, `0%` sprint, no corner slice/peek) | **Skill-matched robotic control** that tests whether HLI detects mechanical bots even at ~1:1 K/D |
| **`LlmEnhanced`** | Inherits active team/solo System 1 kinematics (now also supported in **1v1 Duel & FFA**, in addition to 4v4 squads) | Groq Cloud async planning (`Commander`, `TacticalMicro`, `AvatarPilot` action chunks) | Evaluates macro strategy vs. latency & human movement |
| **`HumanFitted`** (`B157`) | Loads fitted participant constants from `Data/Profiles/human_behavior_fit.json` (`fittsA/B`, `betaA/B`, `reactMu/Sigma`, `recoilCompGain`) | Uses fitted `strafeSwitchHz`, `crouchDuty`, `burstMean`, scaled `0.72× / 0.90× / 1.00× / 1.15×` by tier | Target **data-driven clone of the developer's play** trained on user CSVs |

---

## 3. Composite Human-Likeness Index (`HLI`, 0–100%): How It Works With Worked `2_bqnq` Examples

### Why K/D & Accuracy Alone Lie
In `2_bqnq`, the negative-control bot `DumbRobotic` achieved a higher kill-death ratio (`1.10 K/D`) and higher shot accuracy (`41.3%`) than `HumanLike` (`0.97 K/D`, `24.8%` acc) and every `LLM` variant (`0.72–0.81 K/D`). However, the developer rated `DumbRobotic` `0/100` in blind tests while rating `HumanLike` `68/100`. Scoreboard K/D only measures outcomes and does not measure how a player moves, aims, compensates recoil, or pauses between bursts.

[`Tools/analyze_experiment_session.py`](../../Tools/analyze_experiment_session.py) evaluates any candidate bot distribution $Q$ against a reference class $P$ (`Human` player telemetry when present; split-half `HumanLike` during headless AI-vs-AI calibration) across five weighted pillars, benchmarked against the 2K BotPrize 50% Turing Bar:

$$\text{HLI}(Q \parallel P) = 0.20\,S_{\text{move}} + 0.25\,S_{\text{aim}} + 0.15\,S_{\text{recoil}} + 0.15\,S_{\text{timing}} + 0.25\,S_{\text{C2ST}}$$

### Plain-English Guide + Exact Code Equations (`analyze_experiment_session.py`)

| Pillar (Weight) | Plain-English Intuition | Exact Code Equation & Inputs |
|---|---|---|
| **$S_{\text{move}}$ (`20%`)** | *"Did the bot walk the same lanes at similar speed?"* The player's arena coordinates can be pictured as a pile of sand: **SWD** (Sliced Wasserstein over `36` compass slices) measures the minimum normalized effort to reshape the bot's spatial pile into the player's pile; **JSD** measures mismatch across 16 speed bins (`0–8 m/s`). | $60\,e^{-\text{SWD}_{\text{move}} / 0.18} + 40\,(1 - \min(1, \text{JSD}_{\text{spd}}))$ *(SWD computed per same map & normalized by arena span)* |
| **$S_{\text{aim}}$ (`25%`)** | *"Does the bot's crosshair scatter and flick speed curve look human?"* Checks 2D front-FOV aim error cloud `(err_yaw_deg, err_pitch_deg)` (`|yaw|<=55°`, `|pitch|<=45°`), flick asymmetry (`time_to_peak_frac`; humans peak fast around `~0.34`, Balabit), and spread width ($\sigma_{\text{ref}} = 11.79^\circ$). `DumbRobotic` linear slew floors `dTTP >= 0.24`. | $45\,e^{-\text{SWD}_{\text{aim}} / 0.25} + 35\,e^{-\Delta\text{TTP} / 0.16} + 20\,e^{-\text{SpreadPen} / 0.45}$ where $\text{SWD}_{\text{aim}} = \text{SWD}_{2\text{D}} / 10^\circ$, $\text{SpreadPen} = |\sigma_Q - \sigma_P| / \max(1, \sigma_P)$ |
| **$S_{\text{recoil}}$ (`15%`)** | *"Does it pull down smoothly on shots 2+ and hold similar spray lengths?"* Compares downward pitch pull-down `raw_pulldown_pitch` (`Human = 0.3419°/shot`) and shot-index depth histogram (`1..15`). | $55\,e^{-|\text{pull}_Q - \text{pull}_P| / 0.25} + 45\,(1 - \min(1, \text{JSD}_{\text{burst}}))$ |
| **$S_{\text{timing}}$ (`15%`)** | *"Does it react on a human curve and match ADS/crouch habits?"* Compares reaction time $W_1$ (`TARGET_ACQUIRED -> FIRST_SHOT_ON_TARGET`, `0.04–2.5 s`) plus total-tick ADS & crouch duty fractions (`Human`: `25.5%` ADS, `0.7%` crouch across all ticks; alive-only is `32.4% / 0.9%`). | $50\,e^{-W_1(\text{react}) / 0.18} + 50\,e^{-(|\text{ADS}_Q - \text{ADS}_P| + |\text{Crouch}_Q - \text{Crouch}_P|) / 0.25}$ |
| **$S_{\text{C2ST}}$ (`25%`)** | *"Can a 5-fold machine-learning referee tell 2-second clips apart?"* Trains an L2 Logistic Regression classifier over **10 kinematics** (`mean_speed, strafe_flip_hz, crouch_duty, mean_ang_vel, p95_ang_vel, ang_jerk, aim_err_std, ads_duty, fire_duty, dist_to_cover`). Coin-flip `AUC = 0.50` = `100%` fooled; `0.75` = `50%`; `1.00` = `0%`. | $100 \cdot \max(0,\, 1 - 2\max(0,\, \text{AUC}_{5\text{fold}} - 0.50))$ |

### Worked Numerical Examples From Your Real `2_bqnq` Telemetry (`--reference Human`)

The exact measured distributions from all 5 matches of `2_bqnq`, entered into the formulas above, give the values in the table below.

| Class (Blind Rating) | Move (`×0.20`) | Aim & Flick (`×0.25`) | Recoil (`×0.15`) | Timing (`×0.15`) | C2ST `10f` (`×0.25`) | **Final HLI** |
|---|---:|---:|---:|---:|---:|---:|
| **`Human`** *(Split-half odd vs even ticks)* | `SWD 0.0002`, `JSD 0.0001` → **`99.9%`** (`+19.99`) | `SWD 0.0059`, `dTTP 0.030`, `Pen 0.0` (`11.79°`) → **`93.0%`** (`+23.24`) | `0.3419°`, `JSD 0.050` → **`97.8%`** (`+14.66`) | `W1 0.040`, `25.5% / 0.7%` → **`90.0%`** (`+13.51`) | `AUC 0.446` (`n=334`) → **`100.0%`** (`+25.00`) | **`96.4%`** *(Noise ceiling)* |
| **`HumanLike`** *(Blind `68/100`)* | `SWD 0.0841`, `JSD 0.1044` → **`73.4%`** (`+14.68`) | `SWD 0.2516`, `dTTP 0.1089`, `Pen 0.1277` (`13.29°`) → **`49.2%`** (`+12.31`) | `0.3409°`, `JSD 0.0638` → **`96.9%`** (`+14.54`) | `W1 0.1184`, `32.0% / 1.5%` → **`63.3%`** (`+9.50`) | `AUC 0.805` (`n=232`) → **`39.0%`** (`+9.75`) | **`60.8%`** *(PASS ≥ 50%)* |
| **`LlmEnhanced`** *(Blind `61–68/100`)* | `SWD 0.0601`, `JSD 0.0968` → **`79.1%`** (`+15.82`) | `SWD 0.2373`, `dTTP 0.0896`, `Pen 0.1363` (`13.39°`) → **`52.2%`** (`+13.05`) | `0.3648°`, `JSD 0.0634` → **`92.3%`** (`+13.85`) | `W1 0.1147`, `37.3% / 20.7%` → **`40.5%`** (`+6.08`) | `AUC 0.878` (`n=741`) → **`24.5%`** (`+6.13`) | **`54.9%`** *(PASS ≥ 50%)* |
| **`DumbRobotic`** *(Blind `0/100`, **`1.10 K/D`**)* | `SWD 0.0462`, `JSD 0.2192` → **`77.6%`** (`+15.52`) | `SWD 0.2678`, `dTTP 0.2400`, `Pen 0.1981` (`14.12°`) → **`36.1%`** (`+9.03`) | `0.7303°`, `JSD 0.1151` → **`51.5%`** (`+7.73`) | `W1 0.1318`, `5.8% / 0.0%` → **`46.2%`** (`+6.93`) | `AUC 0.850` (`n=166`) → **`30.0%`** (`+7.50`) | **`46.7%`** *(FAIL < 50%)* |

The step-by-step worked trace below covers two contrasting examples.
1. `DumbRobotic` failed (`46.7%` despite `1.10 K/D` & `41.3%` accuracy) for the following reasons:
   - $S_{\text{move}} = 60\,e^{-0.0462/0.18} + 40(1-0.2192) = 46.42 + 31.23 = \mathbf{77.6\%} \times 0.20 = \mathbf{15.52\text{ pts}}$.
   - $S_{\text{aim}} = 45\,e^{-0.2678/0.25} + 35\,e^{-0.24/0.16} + 20\,e^{-0.1981/0.45} = 15.41 + 7.81 + 12.88 = \mathbf{36.1\%} \times 0.25 = \mathbf{9.03\text{ pts}}$ (constant-speed slew triggered the `dTTP >= 0.24` non-saccadic floor).
   - $S_{\text{recoil}} = 55\,e^{-|0.7303 - 0.3419|/0.25} + 45(1-0.1151) = 11.64 + 39.82 = \mathbf{51.5\%} \times 0.15 = \mathbf{7.73\text{ pts}}$ (instant mechanical pitch snap).
   - $S_{\text{timing}} = 50\,e^{-0.1318/0.18} + 50\,e^{-(|0.0582-0.2550|+|0.0-0.0072|)/0.25} = 24.04 + 22.21 = \mathbf{46.2\%} \times 0.15 = \mathbf{6.93\text{ pts}}$ (hip-fires everywhere: `5.8%` ADS vs `25.5%`, `0.0%` crouch).
   - $S_{\text{C2ST}} = 100(1 - 2(0.850 - 0.500)) = \mathbf{30.0\%} \times 0.25 = \mathbf{7.50\text{ pts}}$.
   - The sum is $15.52 + 9.03 + 7.73 + 6.93 + 7.50 = \mathbf{46.7\%}$, so the index fails the bot, in agreement with the developer's `0/100` blind rating.
2. `LlmEnhanced` (`54.9%`) scored below `HumanLike` (`60.8%`) for the following reason:
   - `LlmEnhanced` scored higher than `HumanLike` on Movement (`79.1%` vs `73.4%`) and Aim (`52.2%` vs `49.2%`). However, Groq copied prompt examples (`"stance":"crouch"`, `crouch_peek`) verbatim, and the copies inflated total crouch duty to `20.7%` (vs the developer's `0.7%`) and early ADS to `37.3%` (vs `25.5%`). That single gap (`|0.373-0.255| + |0.207-0.007| = 0.317`) cut Timing to $50\,e^{-0.1147/0.18} + 50\,e^{-0.317/0.25} = 26.44 + 14.07 = \mathbf{40.5\%}$ (vs `HumanLike`'s `63.3%`) and gave the 10-feature C2ST classifier a tell that is simple to detect (`AUC 0.878` vs `0.805`).

> The real-data human ceilings for `2_bqnq` (in answer to the developer's question of whether 96.4% is the real ceiling) are as follows:
> - The split-half score is `96.4%` and not `100.0%` for a specific reason. The comparison of the developer's odd ticks vs even ticks inside `Tools/analyze_experiment_session.py` measures true zero-difference on Movement (`99.9%`, `SWD=0.0002, JSD=0.0001`) and 10-feature C2ST (`100.0%`, `AUC=0.446`). The analyzer also adds three fixed human self-jitter constants (`ΔTTP = 0.030`, `JSD_burst = 0.050`, `W1_react = 0.040`) that account for the `-3.6%` gap below `100%`. (In the HTML interactive calculator, dragging all 5 sliders to zero also clears those secondary terms so **Live HLI = `100.0%`**.)
> - The pure-data odd-vs-even comparison (zero constants) computes all 10 terms directly from half-tick differences in `2_bqnq` and gives **`92.6%`** (`Move 99.9%`, `Aim 91.4%`, `Recoil 91.7%`, `Timing 73.1%`, `C2ST 100.0%`), because half-sampling splits continuous reaction bursts across `126` odd/even flick pairs.
> - The true same-map match-vs-match self comparison (`You m01 Deadsector` vs `You m04 Deadsector`) sets the developer's own gameplay in match 1 against match 4 on the same map and yields **`68.8%`** (`Move 75.8%`, `Aim 56.2%`, `Recoil 89.8%`, `Timing 52.7%`, `C2ST 72.9%` / `AUC 0.635`). Human match-to-match variance bounds realistic same-session parity around **`68–93%`** rather than `100%`.
>
> Note, the 10-feature HLI C2ST differs from the 13-feature diagnostic C2ST. Standard HLI above uses the 10 general kinematics (`AUC 0.805–0.878`) so the index reflects broad movement/aim/recoil/timing parity. When Section 6 & `LLM_BOT_STUDY.md` add the three newly discovered `B183` tells (`zero_look_frac`, `idle_frac`, `off_combat_pitch_std`), the 13-feature Diagnostic Pairwise C2ST separates the developer's pre-`B183` opponents cleanly at **`AUC 0.997–0.999`**. All four worked examples and a live HLI calculator are interactive in **[Rendered `llm-architecture.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)**.

---

## 4. Empirical Calibration & 20 Hz Heatmap Study (`cal_session`, C1–C3)

Before the player-vs-bot experiments, the three active archetypes were tuned and verified in `Lead Rush II.exe`. The calibration used `-lr2AimBench -lr2BenchSeconds 75` on `LR2_Saltworks` at 20 Hz and logged `32,280` ticks, `724` flicks, and per-shot recoil bursts across 3 calibration matches:

### A. Match Scoreboards & `InvasionFramerate`-Style Frame Delivery Audit

| Run | Matchup (`75 s`, `LR2_Saltworks`) | Alpha Score & Acc | Bravo Score & Acc | Logged Frames | Avg / p95 / p99 Frame Time | Slow Frames (`> 33 ms`) |
|---|---|---:|---:|---:|---:|---:|
| **`C1_DumbReg`** | Alpha `DumbRobotic` Reg vs Bravo `HumanLike` Reg | `20K / 25D` (`0.80` K/D, `21.8%` acc, `0%` crouch, `0%` sprint) | `25K / 20D` (`1.25` K/D, `29.9%` acc) | `6,414` | `11.70 / 14.09 / 17.69 ms` | `18` (`0.28%`) |
| **`C2_DumbVet`** | Alpha `DumbRobotic` Vet vs Bravo `HumanLike` Vet | `24K / 25D` (`0.96` K/D, `21.8%` acc, `0%` crouch, `0%` sprint) | `25K / 24D` (`1.04` K/D, `28.1%` acc) | `6,378` | `11.76 / 14.00 / 18.83 ms` | `18` (`0.28%`) |
| **`C3_LlmReg`** | Alpha `LlmEnhanced` Commander Reg (live Groq `gpt-oss-20b`) vs Bravo `HumanLike` Reg | **`21K / 16D`** (`1.31` K/D, `19.27%` acc, `15.79%` HS; `3/8` Groq OK, `11` orders, `0` rej.) | `16K / 21D` (`0.76` K/D, `16.8%` acc) | `6,822` | `11.00 / 13.17 / 17.75 ms` | `17` (`0.25%`) |

> The audit confirmed zero mid-match disk stutter. Across `19,614` rendered gameplay frames, average frame time held at **`11.00–11.76 ms` (`~85–91 FPS`)**, `p99 <= 18.83 ms`, and CSV serialization ran exclusively off-thread behind the post-match overlay.

### B. Measured HLI & Behavioral Profiles (`cal_session`)

| Archetype | Actors | Ticks (`20 Hz`) | K/D | Acc % | HS % | Speed (`m/s`) | Strafe Flips / Actor | ADS / Crouch / Sprint | Near Cover (`<=2.5 m`) | **Overall HLI** | `Move` | `Aim` | `Recoil` | `Timing` | `C2ST` (`AUC`) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **`HumanLike`** | 12 | 16,140 | 1.02 | 24.6% | 13.4% | 2.15 | 26.6 | 44.6% / 1.7% / 8.6% | 69.8% | **`93.0%`** | 97.7% | 81.1% | 97.8% | 90.0% | 100.0% (`0.402`) |
| **`LlmEnhanced`** | 4 | 5,420 | **1.31** | 19.3% | **15.8%** | 1.49 | 19.5 | 41.1% / 1.8% / 6.0% | **73.0%** | **`65.1%`** | 68.3% | 35.6% | 89.2% | 76.9% | 70.6% (`0.647`) |
| **`DumbRobotic`** | 8 | 10,720 | 0.88 | 21.8% | 5.0% | **2.57** | 13.6 | 21.2% / **0.0%** / **0.0%** | 61.1% | **`47.6%`** *(Fails 50% Turing bar)* | 68.5% | 36.6% | 55.9% | 41.6% | 40.6% (`0.797`) |

The measured heatmaps give two diagnostic results.
1. `DumbRobotic` reaches K/D parity (`24–25`) but fails the Turing bar (`47.6%` HLI, `C2ST AUC 0.797`). Even after matching Regular/Veteran kill-death counts, `DumbRobotic` exposes its robotic signature immediately: `0.0%` crouch, `0.0%` sprint, half as many strafe reversals (`13.6` vs `26.6`), tight isotropic bullet clustering (`1.87°` miss spread vs `3.78–3.89°`), no Fitts/Beta saccade skew, and flat timing.
2. `LlmEnhanced` trades movement tempo for objective positioning (`65.1%` HLI, `1.31` K/D). `LlmEnhanced` held cover more persistently (`73.0%` near cover vs `69.8%`), slowed average rotation speed (`1.49 m/s` vs `2.15 m/s`) while anchoring flanked angles (`'Flank E2 with A1, attack with A3, retreat A4'`), and out-fragged equally aimed `HumanLike` opponents **`21–16`** while raising headshot conversion (`15.8%`).

### C. Generated 20 Hz Visual Heatmaps (`Docs/Media/experiments/`)

![Top-Down Movement Occupancy Heatmaps: HumanLike vs LlmEnhanced vs DumbRobotic](../Media/experiments/heatmap_movement_comparison.png)

![Aiming Crosshair Density, Miss Scatter Offsets & Flick Velocity Profiles](../Media/experiments/heatmap_aim_and_flicks.png)

![Voluntary Downward Recoil Pull-Down vs Per-Shot Hit Probability Across Burst Depth](../Media/experiments/heatmap_recoil_pulldown.png)

![Composite Human-Likeness Index Scorecard & Sub-Pillar Breakdown](../Media/experiments/human_likeness_scorecard.png)

---

## 5. How to Run Your Own Human-vs-Bot Experiment & Fit `"HumanFitted"` Clones

1. The session is set up in `Lead Rush II` -> `PLAY` -> `EXPERIMENTS` tab.
   - The preset **`8-MATCH: 4 HUMAN vs 4 LLM`** (or **`6-MATCH: 1V1 TURING BLIND`**) is selected, or every match slot is customized freely (mode, map, bot types, tiers, LLM depth, `20/30/60 Hz`).
   - **BLIND** and **RATE** are enabled when subjective `0–100%` believability scores are needed without the archetype that spawned being visible.
2. The session is played through.
   - At the end of every match, the full-screen `SAVING EXPERIMENT TELEMETRY` overlay writes CSV/JSON files off-thread into `<exe dir>/Data/Logs/<sessionId>_<runId>/` (`<project>/Data/Logs/` in Editor).
3. The analyzer mines the data, renders the personal heatmaps, and fits the player's equations:
   ```powershell
   python Tools/analyze_experiment_session.py `
     --session "Data/Logs/1_Ab21" `
     --out "Data/Logs/1_Ab21/analysis" `
     --reference Human
   ```
   The fitted parameter vector is then copied (or pointed) into `Data/Profiles/human_behavior_fit.json`:
   ```powershell
   Copy-Item "Data/Logs/1_Ab21/analysis/human_behavior_fit.json" "Data/Profiles/human_behavior_fit.json" -Force
   ```
   *(The current `cal_session` baseline fit is already generated in `Logs/LR2_Experiments/cal_session/analysis/human_behavior_fit.json` with `fittsA=0.065`, `fittsB=0.042`, `betaA=1.4`, `betaB=4.349`, `reactMu=-0.783`, `recoilLagSec=0.095`, `recoilCompGain=0.594`, `strafeSwitchHz=1.537`, `burstMean=6.77`.)*
4. `FITTED` (`HumanFitted`) opponents are spawned.
   - **`FITTED`** is selected in any Skirmish or Experiment slot. `HumanBehaviorProfileLoader` automatically loads `Data/Profiles/human_behavior_fit.json` and scales the player's personal timers across `Recruit` (`0.72×`), `Regular` (`0.90×`), `Hardened` (`1.00×`), and `Veteran` (`1.15×`). *(Note, `11.24.26.2` temporarily removed `FITTED` from active lobby pickers prior to data collection; in `B183`, the `2_bqnq` empirical fit shipped in [`Data/Profiles/human_behavior_fit.json`](../../Data/Profiles/human_behavior_fit.json) is directly the default profile for both `HumanLike` and `HumanFitted` while keeping `DumbRobotic` untouched.)*

---

## 6. Real-Developer Empirical Study (`2_bqnq`, `B183`) & Post-Fit Verification (`11.29.26`)

*[OWNERSHIP] Claude for Gemini, 11-29. Claude added the tells summary and the accuracy status below while Gemini was idle; values were checked against [`specs/B183.md`](../AI_Collaboration/specs/B183.md) Parts C1 and E1 and `HumanBehaviorProfile.cs`.*

User data were collected in `2_bqnq` (`5` Free-For-All matches on `LR2_Deadsector` ×2, `LR2_TestRange`, `LR2_Saltworks`, and `LR2_Foundry`; `36,525` total / `28,774` alive human ticks at `50.0 Hz` measured across `606.3 s` alive; raw participant logs remain local outside git). Both the analyzer and the telemetry pipeline were then audited before `HumanLike` was fitted to the developer's play.

### A. Analyzer & Telemetry Upgrades (`Tools/analyze_experiment_session.py` + `ExperimentTelemetryRecorder.cs`)
- The offline analyzer was fixed (`C1`). Hardcoded `20 Hz` tick-rate assumptions and adjacent-sign diffs were replaced with real inter-tick `dt` integration and zero-gap sign-crossing reversal tracking (`_count_strafe_flips_and_dt`). Multi-map Movement EMD (`swd_move`) was switched to per-match bounds normalization, and a front-hemisphere FOV combat filter was added (`|err_yaw| <= 55°`, `|err_pitch| <= 45°`). Placeholder fit outputs were replaced with measured `fittsA/B`, `sigmaAlongFactor`, `sigmaPerpRatio`, signed `recoilCompGain` (`clip(raw_pulldown_pitch / |recoil_kick_pitch|, 0, 1.35)`), true burst depth (`max(shot_idx)` per `(match, actor, burst_id)`), `burstPauseSec`, `adsRangeMeters`, `preferredRangeMeters`, and `reloadAmmoFrac`. The analyzer also shows `Ratings_*.csv` directly in `report.md`.
- The schema v3 telemetry (`DATA_COLUMNS.md`) upgraded `Ticks_*.csv` backwards-compatibly from `51` to `61` columns (`has_los_360`, `visible_enemy_count`, `target_id`, `target_in_fov`, `is_grounded`, `is_sliding`, `raw_wasd_x/y`, `incoming_hit_rel_yaw`, `incoming_hit_age_s`). The upgrade fixed `_nextSampleAt += _sampleInterval` deadline stepping (`Meta_*.json` reports `measuredSampleHz` + `inputSettings`), unified player/bot FOV visibility checks, clamped non-negative `DAMAGE_TAKEN` HP (`min=0.0`), and added `DAMAGE_TAKEN`, `DEATH`, `RELOAD_END`, `RELOAD_CANCEL`, `WEAPON_SWITCH`, `JUMP`, and `SLIDE_IN` discrete events.

### Tells: where the developer differed from the bots

The tells were measured on `2_bqnq` by Claude's two read-only analysts ([`specs/B183_aim.md`](../AI_Collaboration/specs/B183_aim.md), [`specs/B183_move.md`](../AI_Collaboration/specs/B183_move.md)). The fit in B below targets these tells.

| Tell | Developer | Bots before `B183` | Source |
|---|---|---|---|
| Still hands: alive ticks with no look input | 35 % | 3 % (`HumanLike`, LLM) | `B183_aim.md`, hold table |
| Tracking: crosshair speed vs target bearing speed, correlation r | 0.46 | about 0.92 | `B183_aim.md`, tracking table |
| Median speed at the shot | 0.57 m/s (42 % of shots stopped) | 1.72 m/s (`HumanLike`) | `B183_move.md`, shots table |
| ADS raised before the first shot (median) | 0.15 s | 0.86 s (`HumanLike`), 0.82 s (LLM) | `B183_move.md`, ADS section |
| Shots per burst, pause between bursts | 13.8, 0.83 s | 4.9, 0.36 s (`HumanLike`) | `B183_aim.md`, burst table |

The link to the ratings is weak. The data are one session, five matches, and one rating per match, so the ratings rank bot types and not single tells (Part E of the spec).

### B. `2_bqnq` HLI Ranking vs. Blind Ratings, 6-Group Player Comparison & Merged `B183` Fit

Across all 5 matches in `2_bqnq`, the fixed analyzer aligned the HLI score ordering with blinded `0–100` user ratings (`Human` `96.4%`, **`HumanLike` `60.8%`** [`rating 68`], `LlmEnhanced` `54.9%` [`ratings 61–68`], **`DumbRobotic` `46.7%`** [`rating 0`]). The split of `LlmEnhanced` into its 3 individual matches (`Commander` `m05`, `TacticalMicro` `m04`, `AvatarPilot` `m02`) shows both the shared pre-`B183` System 1 gap (`0.997–0.999` 13-feature AUC against `Human`) and how each LLM integration mode altered combat behavior (`0.700–0.890` between modes; full breakdown + animated 3-mode comparison in [`LLM_BOT_STUDY.md`](../AI_Collaboration/LLM_BOT_STUDY.md) Section 2):

| Class (Match / Map) | Blind Rating | K/D (K/D raw) | Acc % (HS %) | Alive Speed / Fire Med | Zero Look % | Crouch % (Alive) | Idle % (<0.3 m/s) | Burst Mean | Off-Combat Pitch SD | 13f AUC vs Human |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **`Human` (Player, 5 maps)** | Ref | **1.57** (`58/37`) | 17.8% (1.2%) | `2.41 / 0.59 m/s` | **35.2%** | 0.9% | 21.0% | **13.8** | `4.22°` | `0.500` (Ref) |
| **`HumanLike` (`m01` Deadsector)** | **68** | 0.97 (`32/33`) | 24.8% (11.8%) | `2.55 / 1.72 m/s` | 2.8% | 1.7% | 11.4% | 4.9 | `1.14°` | **`0.997`** (`d=-2.86`) |
| **`LLM:Commander` (`m05` Foundry)** | 61 | 0.81 (`25/31`) | 19.7% (4.9%) | `1.59 / 1.54 m/s` | 2.9% | 0.6% | **37.3%** | 5.0 | `1.69°` | **`0.997`** (`d=-2.83`) |
| **`LLM:TacticalMicro` (`m04` Deadsector)** | **68** | 0.73 (`22/30`) | 21.0% (3.6%) | `1.65 / 1.71 m/s` | 2.7% | **28.2%** | 29.7% | 5.0 | `1.15°` | **`0.998`** (`d=-2.86`) |
| **`LLM:AvatarPilot` (`m02` TestRange)** | 65 | 0.72 (`23/32`) | 20.0% (13.1%) | `1.97 / 1.72 m/s` | 2.6% | **40.6%** | 22.6% | 5.7 | `1.10°` | **`0.998`** (`d=-2.87`) |
| **`DumbRobotic` (`m03` Saltworks)** | **0** | 1.10 (`23/21`) | **41.3%** (11.3%) | `2.95 / 2.03 m/s` | 0.3% | 0.0% | 5.1% | 5.3 | **`8.64°`** | **`0.999`** (`d=-3.15`) |

| `2_bqnq` Player vs All Bots Summary | `6 × 6` Pairwise C2ST Divergence Matrix |
|---|---|
| ![2_bqnq Player vs All Bots Summary](../Media/experiments/bqnq_player_vs_all_bots_summary.png) | ![6x6 Pairwise C2ST Matrix](../Media/experiments/bqnq_pairwise_divergence_matrix.png) |

| `2_bqnq` Movement Heatmaps | `2_bqnq` Aim & Flick Heatmaps | `2_bqnq` Recoil Pull-Down | `2_bqnq` HLI Scorecard |
|---|---|---|---|
| ![2_bqnq Movement Heatmaps](../Media/experiments/bqnq_heatmap_movement_comparison.png) | ![2_bqnq Aim and Flicks](../Media/experiments/bqnq_heatmap_aim_and_flicks.png) | ![2_bqnq Recoil](../Media/experiments/bqnq_heatmap_recoil_pulldown.png) | ![2_bqnq HLI Scorecard](../Media/experiments/bqnq_human_likeness_scorecard.png) |

The main `HumanLike` vs. `2_bqnq` human defaults were merged into `HumanBehaviorProfile.cs` and [`Data/Profiles/human_behavior_fit.json`](../../Data/Profiles/human_behavior_fit.json):

| Parameter Group | Merged `B183` Default (`HumanLike` & `HumanFitted`) | Source Basis (`2_bqnq` Summary) |
|---|---|---|
| **Reaction & Trigger Delay** | `reactMu = -1.00`, `reactSigma = 0.45`, `reactionFloorSec = 0.15 s`; `triggerDelayMedianSec = 0.15 s` (`sigma = 1.00`, `preFireRate = 0.27`) | Look-onset latency floor & trigger hesitation after target entry (`78` in-FOV acquires) |
| **Fitts / Balabit & Endpoint Scatter** | `fittsA = 0.035`, `fittsB = 0.0335`; `betaA = 1.25`, `betaB = 2.40`; `overshootRate = 0.38`, `correctiveSubmoveRate = 0.13`; `sigmaAlongFactor = 0.10`, `sigmaPerpRatio = 0.424` | Clean combat flicks (`n=74`, `W = 2·atan2(0.34, d)`), `time_to_peak_frac ~ 0.34`, firing spread (`n=3,532`) |
| **Still-Hands & Intermittent Tracking** | `stillDeadzoneDeg = 0.50°` (`stillHoldMedianSec = 0.06 s`, `sigma = 0.90`), `offCombatDeadzoneDeg = 4.5°` (`0.35 s`); `trackingLagSec = 0.20 s`, `re-aim = 0.15–0.25 s`, `holdImpulseRateHz = 5.0 Hz`, `holdTremorDeg = 0.05°` | Developer held `~35%` zero-look ticks (old bots `~3%`) & tracked with ~`200 ms` re-aim cadence |
| **Recoil & Burst Cadence** | `recoilLagSec = 0.16 s`, `recoilCompGain = 0.85` ADS / `0.95` hip; `burstMean = 13.8` ADS / `9.7` hip / `7.0` close, `burstPauseSec = 0.80 s` (`sigma = 0.90`); `reloadAmmoFrac = 0.45` (`reloadWhileVisibleProb = 0.38`) | Sum-ratio pull-down (`n=115` ADS bursts), `max(shot_idx)` (`n=134` bursts, `1,853` shots), voluntary reloads (`n=66`) |
| **ADS, Movement & Hit Response** | Soft ADS `P(ADS\|fire) = 0.94 / (1 + exp(-0.6·(d - 5.5)))`, `adsLeadMedianSec = 0.15 s`, `adsHoldIdleProb = 0.18`; `stopToShootProb = 0.55` (`keyReleaseLeadSec = 0.25 s`); `strafeSwitchHz = 0.52`, `crouchDuty = 0.01`, `hurtStrafeFlipProb = 0.73`, `hurtCrouchProb = 0.0`, `sprintShareNoCombat = 0.19`, `preferredRangeMeters = 20.0 m` | In-FOV distance bins (`n=8,246`), firing slowdown (`0.97 m/s` vs `2.41 m/s` move), quantized WASD, zero-gap ADAD (`n=28,774`) |

### C. Post-Fix Verification (`B183` 3×120 s Validation Benches, `LR2_Saltworks`)

> The status at 11-30 (board row `B183`, ledger `G74`) is `READY FOR REVIEW`. After the `D153` accuracy regression was resolved (Claude's `11.29.26.1` mid-spray hold narrowing `3.6x -> 1.5x` and `EndBurstEarly`) and Gemini's `R33`/`R34` fixes in `BotController.cs` (stop-to-shoot brake & hurt-strafe unfreeze, `flickShot` current-aim check, implicit Euler spring, velocity-extrapolated intermittent tracking, moderate CQB scatter clamp `6.2/3.6`, `fitTol <= 10.0`, `burstPause` `0.50/0.28`, tightened match-start `_aimHeightBiasDeg` `0.45 ± 0.30` / `0.08 m` clamp, and monotonic per-tier `REC/REG/HRD/VET` scatter/capsule tuning) were applied, three consecutive 120 s visible `LR2_Saltworks` benches passed all `12–25%` tier accuracy, team-parity, zero-error, recoil, and HLI separation gates with `DumbRobotic` untouched.

| Bench Run | Bravo Archetype | `REC` (`hits/shots`) | `REG` (`hits/shots`) | `HRD` (`hits/shots`) | `VET` (`hits/shots`) | Team Score (`Alpha–Bravo`) | Bravo ADS Recoil `comp_ratio` | `zero_look` (Bravo vs Dumb) | HLI / C2ST AUC (Bravo vs Dumb) | Runtime Errors & Flip Audit |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| `LR2_B183_bench35` | `HumanLike` | `19.5%` (`25/128`) | `16.9%` (`36/213`) | `20.2%` (`34/168`) | `24.9%` (`46/185`) | `32 – 28` | `+0.749` (`n=623`) | `15.9%` vs `0.6%` | **`91.1%`** (`0.526`) vs `59.0%` (`0.768`) | `0` err; `spikes1f=0`, `sustainedJumps=0`, `relinks=0`, `maxCalibDrift=0.0deg`, `adsJitter=0` |
| `LR2_B183_bench36` | `HumanLike` | `23.3%` (`34/146`) | `21.2%` (`33/156`) | `18.8%` (`33/176`) | `22.1%` (`33/149`) | `31 – 27` | `+0.767` (`n=553`) | `16.1%` vs `0.7%` | **`92.9%`** (`0.453`) vs `59.4%` (`0.765`) | `0` err; `spikes1f=0`, `sustainedJumps=0`, `relinks=0`, `maxCalibDrift=0.0deg`, `adsJitter=1` |
| `LR2_B183_bench37` | `HumanFitted` | `14.4%` (`25/174`) | `22.9%` (`52/227`) | `20.4%` (`46/226`) | `14.1%` (`36/256`) | `30 – 30` | `+0.810` (`n=827`) | `11.2%` vs `0.9%` | **`92.7%`** (`0.522`) vs `56.9%` (`0.824`) | `0` err; `spikes1f=0`, `sustainedJumps=0`, `relinks=0`, `maxCalibDrift=0.0deg`, `adsJitter=7/9632` (`0.073%`, max `16deg` during `p99=96.8ms` hitches) |

---

## 7. Known HLI v1 Limitations & Roadmap to HLI v2

An audit of [`Tools/analyze_experiment_session.py`](../../Tools/analyze_experiment_session.py) lines `132–485` identifies six flaws in HLI v1 and sets the upgrade plan for HLI v2 (full interactive breakdown and curves on **[`human-likeness-index.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/human-likeness-index.html)**):

1. The class name is hardcoded (`L459, L463–464`). The rule `if grp == "DumbRobotic": ttp_diff = max(ttp_diff, 0.24)` reads the bot's label rather than testing flick velocity linearity purely from kinematics.
2. The self-jitter constants are hardcoded (`L459, L472, L480`). Split-half self checks insert fixed constants (`dTTP=0.03`, `jsd_b=0.05`, `W1=0.04`), and the result is `96.4%` instead of the empirical odd-vs-even (`92.6%`) and match-to-match (`68.8%`) human ceilings.
3. Dead ticks are counted inside `S_timing` (`L476–479`). `ADS` (`25.5%` all-tick vs `32.4%` alive) and `crouch` omit an `alive == "1"` gate, so timing parity is confounded with survival rate.
4. Bursts are double-counted quadratically (`L414, L425, L472`). `JSD_burst` histograms every shot's `shot_idx` rather than unique burst `max(shot_idx)` (which `fit_human_equations` at `L838` already computes properly).
5. C2ST has temporal leakage and a linear limit (`L190, L206–244`). Random window-level 5-fold permutation leaks adjacent `2 s` fight windows across train/test splits; linear L2 Logistic Regression misses conditional tells (`zero_look_frac`, `speed_while_firing`, `ads_lead_sec`); `err_std = 0.0` conflates non-combat windows with zero error; and `n_min < 8` silently returns `0.75`.
6. Aim spread is scalar and maps are pooled (`L460–462, L429`). Scalar `np.std(aim)` loses the `1.55:1` horizontal/vertical ellipse, and only `SWD_move` stratifies per map.

The HLI v2 roadmap has five phases (`human-likeness-index.html#sec-roadmap`):
- P0 fixes the v1 ruler. The phase removes class-name rules & jitter constants, filters `S_timing` by `alive == 1`, scores unique burst lengths, uses 2D `(yaw, pitch)` covariance distance, switches C2ST to **GroupKFold by `(match, life)`**, and attaches block-bootstrap **95% CIs** plus ceiling-normalized ratios.
- P1 upgrades C2ST. The phase includes the `B183` tells + combat mask in a combined **GBDT + 1D-CNN/GRU** sequence judge with top-3 SHAP/permutation diagnostics.
- P2 adds a multi-player reference pool. The phase replaces `n = 1` (`2_bqnq`) with `N >= 25` human players bucketed by skill and stratified by map and weapon.
- P3 learns the weights. The phase fits weights and decay scales to `N >= 30` blind human Turing sessions (`Ratings_*.csv`) via cross-validated Spearman/ordinal regression.
- P4 adds contextual `S_tactics` & anti-Goodhart checks. The phase uses schema v4 signals (`incoming_hit_rel_yaw`, `near_cover_dist`, `has_los_360`, `RELOAD_START`) to measure hit-turn & reload-in-cover context, backed by unseen-map evaluation and periodic blind ratings.

---

## 8. Dec 7 Archive: Recursive HLI v2 Fitting (`iter15 = 79.92%`), Bot Modes & Blind Turing Mode

> The interactive companion is **[`hli-v2-explainer.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/hli-v2-explainer.html)**, a dual **Grade-6 / Exact Math** interactive guide with live animated demos of HLI v2 scoring, the foveal/peripheral cone breakthrough, minimum-jerk flicks, recoil lag, all 6 bot modes, and 5-tier scaling.

### A. Recursive Self-Improvement Results (`4_Tokey_3hjH`, immutable `compute_hli_v2`)

> A note from Dec 10 applies here. The `95.53%` split-half ceiling quoted in this archive compares interleaved samples of the same matches. The fair ceiling, whole matches against the other matches, is `73.91%`; see [Section 10](#10-dec-10-is-90-a-fair-target-human-ceiling-matched-halves-and-run-to-run-noise).

With [`Tools/analyze_tokey_profile.py`](../../Tools/analyze_tokey_profile.py) and [`Tools/eval_hli_v2_sim.py`](../../Tools/eval_hli_v2_sim.py) across 4 combat maps (`Saltworks`, `Foundry`, `Deadsector`, `TestRange`), recursive iteration raised **`HumanFitted` (`TOKEY FIT`)** from **`74.86%`** (`iter9`) to **`79.92%` at `iter15`** (the Dec 7 then-current peak; `gate = 1.000`, **2s C2ST fooled `86.9%` / `AUC = 0.566`** vs Tokey's own split-half ceiling `95.53%`):
- The `BotPerception` foveal/peripheral cone split was the `iter15` breakthrough. Center foveal vision (`<= 24°` acquires rapidly at `rate = 20/s`) paired with a distance- and speed-weighted peripheral ramp (`24–55°`) eliminated robotic off-angle snaps and improved `C2ST` to `86.9%` (`recoil = 96.7%`, `pullGain = 0.628` vs ref `0.620`; `timing = 83.7%`, `<140 ms = 29.32%` vs `30.81%`; `spatial = 80.1%`; `ADS = 27.87%` vs `27.58%`).
- The score is `79.92%` and not yet `85–90%+` because of the reference data. The single `4_Tokey_3hjH` session (`12` matches skewed toward `TestRange`) bounds cross-map sprint variance (`18.89%` vs `12.18%`) and flick duration (`0.153s` vs `0.126s`); broader multi-map human logs should narrow the remaining gap.
- The 5-tier ladder (`Sim B`, `LR2_Saltworks`) and Adaptive (`Sim C`) were verified. `TOKEY FIT` scaled monotonically across Recruit..God (`14.9% -> 14.5% -> 15.3% -> 18.6% -> 22.5%` acc) against `DumbRobotic` (`16.7% -> 16.9% -> 34.9% -> 33.3% -> 35.8%`, K/D `0.50..1.88`), while Adaptive (`d=5`) dynamically tracked Veteran rivals (`FIT·ADP` modulated to difficulty `2`: `12.5%` acc, `0.76 K/D`).

| HLI v2 Journey (Iter 1–16) | Bot Modes & 5-Tier Ladder | Grade-6 Kinematics Breakdown |
|---|---|---|
| ![HLI v2 Journey](Tokey_4_3hjH_Analysis/01_hli_v2_improvement_journey.png) | ![Bot Modes and Tiers](Tokey_4_3hjH_Analysis/02_bot_modes_and_5tier_ladder.png) | ![Kinematics Breakdown](Tokey_4_3hjH_Analysis/03_human_vs_bot_kinematics_grade6.png) |

### B. Complete Bot Modes & Subtypes Reference (`SkirmishLobby` & `HumanBehaviorProfile.cs`)

| Lobby Selection | Runtime Archetype / Subtype | Purpose & Key Characteristics |
|---|---|---|
| **`HUMAN · RESEARCH`** | `BotArchetype.HumanLike` / `HumanBotSubtype.Research` | Scientific literature baseline (Fitts's Law, Hogan minimum-jerk flicks, `180–250 ms` reaction floor, Perlin tremor) with zero individual-player overfitting. This subtype is the unbiased control (`55.45%` vs Tokey's personal habits). |
| HUMAN TOKEY FIT | BotArchetype.HumanFitted / HumanBotSubtype.TokeyFit | The active repository profile (`Data/Profiles/human_behavior_fit.json`) is HLI v3 Candidate P (`v3i74` 82.20, `v3i76` 76.65, mean 79.43; 5-run `v3i27` baseline mean 79.01, SD 4.39; single-run peak `v3i27` 87.39; same-profile runs average about 80). Play build `12.12.26.6` ships `TOKEYFIT_v3i27`. (Historically in HLI v2 Dec 9, Iter17 peaked at 84.22% and Iter23 scored 80.89%.) |
| **`HUMAN · PRO STYLE`** | `BotArchetype.HumanFitted` / `HumanBotSubtype.ProAggressive` | Competitive esports human preset (`fittsA=0.056`, `fittsB=0.036`, `reactMu=-1.28`, `155 ms` reaction floor, `0.90` ADS recoil pull, `68%` counter-strafe stop-to-shoot, `26%` headshot bias, `4.5` frags/min). |
| **`LLM`** | `BotArchetype.LlmEnhanced` | Asynchronous Groq Language Model brain (`COMMANDER`, `MICRO`, or `PILOT`) layered over shared 60 Hz human motor kinematics. |
| **`DUMB`** | `BotArchetype.DumbRobotic` | Legacy mechanical linear-slew control baseline with non-saccadic turns. An observer identifies it as synthetic even at high K/D. |
| **`SPECTATE -> TURING TEST`** | `TuringTestRunner` + `TelemetryMatchReplayer` + `TuringTestHUD` | The blind evaluation suite has optional `60s` labeled Human Log Playback + `60s` labeled Dumb Bot practice, followed by randomized blind clips (`Human Playback`, `Human Bot`, `LLM Bot`, `Dumb Bot`), camera locks, `REAL HUMAN` vs `AI BOT` verdicts (`0–100%` + confidence + cues), Final Reveal Scorecard, and `Data/Logs/TuringTests/` CSV/JSON export. |

## 9. Dec 9 Follow-up: Iter17 Peak and Four-Map Reruns

The HLI v2 archive's highest result was **Iter17 at 84.22%** (`AUC = 0.574`, gate `1.000`). Its profile was preserved as [`human_behavior_fit_v17_best84_22.json`](../../Data/Profiles/human_behavior_fit_v17_best84_22.json) and was the selected active fit on Dec 9 before HLI v3 replaced it on Dec 10. The historical Iter17 gameplay code was not snapshotted, so this profile did not by itself reproduce the full Iter17 run under later code.

To continue the loop, Iter22-26 each used four visible 120-second AI-vs-AI benches on Saltworks, Deadsector, Foundry, and TestRange. Each combined HLI result includes 12 fitted actors. All Iter24-26 matches reported zero runtime exceptions; raw telemetry and Unity logs remain under ignored `Logs/` output.

| Iteration | HLI_2 | AUC | Flick | Aim | Tactics | C2ST | Experiment |
|---:|---:|---:|---:|---:|---:|---:|---|
| 17 | **84.22%** | 0.574 | 74.96 | 80.73 | 86.61 | 85.25 | Highest recorded run; saved v17 fit |
| 20 | 82.99% | 0.559 | 72.56 | 86.14 | 74.11 | 88.25 | Previous high before Gemini's Iter21 |
| 21 | 80.36% | 0.565 | 63.93 | 77.83 | 81.18 | 87.02 | Four-map baseline |
| 22 | 79.39% | 0.573 | 71.06 | 74.73 | 55.68 | 85.32 | Reduced small-angle overshoot |
| 23 | **80.89%** | 0.620 | 70.65 | 82.80 | 73.40 | 76.03 | Best controlled rerun; restored v17 fit with distance-bucketed overshoot chance |
| 24 | 76.93% | 0.605 | 68.44 | 75.69 | 52.07 | 79.05 | Larger midrange overshoot and ADS/reload tuning; rejected |
| 25 | 79.07% | 0.570 | 73.50 | 69.50 | 60.40 | 86.00 | Lower grenade rate; rejected |
| 26 | 79.90% | 0.562 | 68.40 | 76.70 | 64.70 | 87.60 | Lower reload threshold and grenade rate; rejected |

On Dec 9, the active profile was temporarily restored to the saved Iter17 fit; among Dec 9 reruns, Iter23 was the best result (80.89%) while Iter24-26 improved individual pillars without raising the combined score. HLI v3 (Section 11) replaced HLI v2 on Dec 10.

The exact biological gate in `compute_hli_v2` is `exp(-3 * max(0, p_sub140_candidate - p_sub140_reference) - 2 * lin_pen)`. `lin_pen` is only nonzero for the DumbRobotic linear-flick penalty. It is not a fixed `0.08 - f_sub140` threshold.

<a id="hli-v3"></a>
## 11. Dec 10: HLI v3, every behaviour domain, calibrated on the player's own matches

The new session `5_Tokey_2aiA` (12 blind matches, current gunplay, ~150 Hz) is now the main reference, with `3hjH` and `Rq4f` at half weight (gunplay measures use 2aiA only). HLI v3 scores **255 measures in 14 domains** (look-around, movement, positioning, flicks, tracking, timing, recoil, fire discipline, engagements, range bands, tactics, outcomes, rhythm, high-rate flicks) on 2-minute segments, after resampling every log to 40 Hz so frame rate cannot decide the score. Tolerances are calibrated so the player's **own** unseen matches score as human: **95.6** on average (2aiA 96.4, 3hjH 94.8), while bots in their matches score 0-21 and the per-match bot score follows their blind ratings (Spearman 0.76). A LightGBM classifier on 10 s windows is the second judge.

- The method, equation and validation are in [HLI_v3/HLI_V3_METHOD.md](HLI_v3/HLI_V3_METHOD.md).
- All 255 measures with meanings and the player's values are in [HLI_v3/FEATURES.md](HLI_v3/FEATURES.md).
- Every bench iteration (pushed after each run) is in [HLI_v3/ITERATIONS.md](HLI_v3/ITERATIONS.md).

**How to read these numbers (12-22).** The shipped profile stands near 80 on HLI v3, not at 87.39: that run was the one it was chosen on, and its seven later runs average 80.1. Runs of one profile differ by about 4.5 points. The `E_tremor` gate trips are not sampling noise: on the v3 reference 16 % of 726 bot segments trip against 1 of 80 player segments. The target of 90 belongs to the formula; it is not a point at which a person cannot tell, and no TOKEY FIT bot has been rated. TOKEY FIT bots do exist in live matches with the player since 12-18 (15 Skirmish matches, an older fit than the present one). A repaired headline, HLI v3.1, is now printed beside v3 (shipped profile 86.7, standard deviation 1.4): [method](HLI_v3/HLI_V3_METHOD.md#hli-v31-12-22), [every bench](HLI_v3/V31_SCORES.md). The two scores use different rulers and must not be compared with each other. One run decides nothing; a profile is replaced only after 8 benches per arm run in turns. HLI v3.1 is not a share of being human: bad old bots read about 50 to 60 on it.

**Status at 12-14.** Runs `v3i01` through `v3i76` have now completed: the newest run `v3i76` scored **76.65**, and the shipped repository profile `Data/Profiles/human_behavior_fit.json` is Candidate P (`v3i74` **82.20**, `v3i76` **76.65**, mean **79.43**: `v3i27` plus spawn pause, grenade timing by state, and pursuit-aware flick trigger; 5-run `v3i27` baseline mean **79.01**, SD 4.39; same-profile runs average about 80). Play build `12.12.26.6` still ships `TOKEYFIT_v3i27` pending the next play build. Earlier `12-12 07:40` runs (`v3i29`-`v3i49`): `v3i29` (code knobs: keys after sight is lost, smaller roam pans, a pause before raising sights) scored 85.23 and its replicate `v3i30` 76.07, but both ran on a loaded machine (35-70 Hz sampling). Re-run clean as `v3i31`, the profile scores **81.09** (segments 92.4, AUC 0.825), below v3i27. `v3i32` (sprint hold off again, strafe instead of standing) scores **81.58**: forward share, aim error and still share match the player and `w90` is back to 138, but two segments are gated, mostly by `E_tremor`. `v3i33` (build `12.12.26.8`: tremor by range, strafe at the current threshold, slower sprint pans) scores 77.64: `w90` 119 and far tremor fixed, but close tremor and sprint look overshoot. `v3i34` (close knobs off) scores 76.74: tremor by range matches, but fast-target runs gate three segments high. The shipped v3i27 profile re-run on the new build (`v3i35`) scores 82.65. Candidate A (v3i27 + lost-sight key mix + strafe instead of standing + far pitch noise) scored 73.70 and 80.85 (`v3i36`/`v3i37`), mean 77.3: rejected. Candidate B (build `12.12.26.9`, wider far fire gate and longer lost-sight fire) scored 86.95 and 78.78 (mean 82.9), with the best pooled detector AUC of any family (0.863). Before that, at 05:23, the TOKEY FIT bots (`HumanFitted`) score **87.39** on `v3i27` (segment mean 96.0, detector AUC 0.768); its replicate `v3i28` scored 82.96 (mean 85.2). Before it the best was **80.77** on `v3i22` (segment mean 93.3, detector AUC 0.839); `v3i23` scored 76.41, `v3i24` 79.92, `v3i25` 78.72, `v3i26` 78.77, `v3i27` 87.39, `v3i28` 82.96, `v3i29` 85.23 (confounded), `v3i30` 76.07 (confounded), `v3i31` 81.09, `v3i32` 81.58, `v3i33` 77.64, `v3i34` 76.74, `v3i35` 82.65 (v3i27 baseline), `v3i36` 73.70, `v3i37` 80.85, `v3i38` 86.95, `v3i39` 78.78, `v3i40` 74.61, `v3i41` 81.02, `v3i42` 82.59, `v3i43` 79.38, `v3i44` 73.92, `v3i45` 80.00, `v3i46` 75.95, `v3i47` 81.83, `v3i48` 74.79 and `v3i49` 82.75. The target is 90; the player's own held-out matches score about 96. The score went 30.5 (`v3i01`) to 46.8 (`v3i02`, 12-10 18:02), then `v3i06` 68.9 (12-10 23:48) and on 12-11 `v3i11` 73.0, `v3i14` 74.3, `v3i17` 77.9, `v3i21` 80.6 and `v3i22` 80.8. The 242 measures became 255 as the measure set grew, so older numbers in this file that cite 242 refer to the first calibration.

| Run | TOKEY FIT | What changed |
|---|---|---|
| `v3i17` | 77.91 | Look-around fixes (post-kill hold, route-corner look, threat scan needs sight), without `v3i16`'s grenade knobs; detector AUC 0.853 |
| `v3i18` | 72.08 | The player's pan styles; `E_tremor` went over z 3 in 5 of 12 segments |
| `v3i19` | 73.54 | Sight-raise rhythm knobs; AUC 0.893 |
| `v3i20` | 74.72 | `v3i19` without the aim-error hysteresis; best segment mean (93.2) but AUC 0.904 |
| `v3i21` | 80.60 | Movement keys: fight key mix and S filter; AUC 0.848 |
| `v3i22` | **80.77** | `v3i21` plus the player's pan curves (no speed noise or wobble); AUC 0.839 |
| `v3i23` | 76.41 | Sights down for big or fast turns (big sights-up turns 79 % to 0 %, player 8 %); smaller-pan setting had no effect; AUC 0.885 |
| `v3i24` | 79.92 | Step pans (from the current view, player's pan sizes) and a look-down while hunting an unseen enemy; pitch fixed, AUC 0.835 (lowest yet) |
| `v3i25` | 78.72 | Step pans under a fresh threat and a longer pan gap; the pan rate barely moved |
| `v3i26` | 78.77 | Fire like the player (fewer reloads in view, shorter pause after a spray walks off, longer trigger release); fire share in view 0.42 to 0.45 (player 0.51), AUC 0.859 |
| `v3i27` | **87.39** | Keys (no forward walking while firing past 20 m, longer key runs), tracking (pitch spread, less lead on moving targets, shorter still holds), look offsets (sprint diagonals, walking strafe); segments 96.0, AUC 0.768; replicate pending |
| `v3i28` | 82.96 | The same profile as `v3i27` (replicate): segments 93.2, AUC 0.807; mean of the two 85.2, so `v3i27` ships |
| `v3i29` | 85.23 | Code knobs on build `12.12.26.7`: keys after sight is lost (forward share 0.46 to 0.34, W share equals the player's), sprint hold after a loss, a pause before raising sights in a fast turn, far pitch noise, smaller roam pans, wider roam pitch; segments 95.9 (p10 93.5), AUC 0.802; ran at 36-57 Hz from outside load, so confounded |
| `v3i30` | 76.07 | The v3i29 profile again; also on a loaded machine (35-128 Hz), confounded |
| `v3i31` | 81.09 | The v3i29 profile on a quiet machine: forward share 0.37 and sprint turn speed 27 match the player, but fire share 0.21 vs 0.29 and `w90` 158 vs 114; segments 92.4, AUC 0.825 |
| `v3i32` | 81.58 | v3i31 with the sprint hold off again (it had cut re-contacts) and strafe-instead-of-standing 0.8: fire 0.235, `w90` 138, fwd 0.375, err50 4.25; two segments gated, mostly `E_tremor` (bot spread per segment twice the player's) |
| `v3i33` | 77.64 | Build `12.12.26.8`: far tremor x1.6 (far runs now 0.32 vs player 0.30), close-range noise 0.7 and fast-target velocity match (backfired: close runs 0.78 vs 0.34), strafe at the current threshold, sprint pans at 0.70 peak (`w90` 119, but `spr_w50` 19.5 and `look_move` 68) |
| `v3i34` | 76.74 | v3i33 with the close tremor knobs off and sprint pan peak 0.78: tremor by range now matches (0.33 / 0.26 / 0.45 vs 0.34 / 0.30 / 0.29), but runs on fast targets (0.58 vs 0.38) push three segments over the `E_tremor` gate |
| `v3i35` | 82.65 | Baseline: the shipped v3i27 profile on build `12.12.26.8` (new knobs at defaults); segments 95.3, AUC 0.834; three-run mean of the profile 84.3 |
| `v3i36` / `v3i37` | 73.70 / 80.85 | Candidate A (v3i27 + lost-sight key mix + strafe instead of standing + far pitch noise): forward share .40, but fire share .218 (fewer re-contacts); mean 77.3, rejected |
| `v3i38` / `v3i39` | 86.95 / 78.78 | Candidate B, build `12.12.26.9`: far fire gate widened (0.07 m per m past 15 m) and lost-sight fire 0.5 s; fire share .26, AUC 0.753 in run 1; mean 82.9, under the 84.3 baseline |
| `v3i40` / `v3i41` | 74.61 / 81.02 | Candidate C (B + the lost-sight key mix): forward share .39-.40 but fire share down again; mean 77.8, pooled AUC 0.869; rejected |
| `v3i42` / `v3i43` | 82.59 / 79.38 | Candidate D (B + sprint-only turn speed, build `12.12.26.10`): sprint median now matches (27.2 vs 27.3), but `w90` rose to 147-158 (player 114); mean 81.0, pooled AUC 0.874; rejected |
| `v3i44` / `v3i45` | 73.92 / 80.00 | Candidate E (B + walking pan gap x1.5, fresh-threat gap x1.3; profile only): the fast-turn tail comes from the number of walking pans (43 vs 29 per minute), but the timer does not change it, and `w90` stayed at 140; mean 77.0; rejected |
| `v3i46` / `v3i47` | 75.95 / 81.83 | Candidate F (B + walker pan pacing unless really sprinting, build `12.12.26.11`): best pooled AUC yet (0.858), but mean 78.9 and `w90` unchanged; the main source is Engage flicks toward heard or reported enemies; rejected |
| `v3i48` / `v3i49` | 74.79 / 82.75 | Candidate G (F + skip half of heard-only Engage looks, build `12.12.26.12`): looking along the path instead turned more (`w90` 156-160); mean 78.8; rejected |

The segment terms are now near the player's level, so the **detector term caps the score**. Its top tells were forward movement in fights (the player holds W `8 %` of the time with sights up, the bot held it `31 %`) and short S taps (`86 %` of `10 s` windows for the bot, `52 %` for the player; `v3i21` brought the bot to `61 %`). After `v3i22` the detector leans on turn speed (`w90`: bot 151 vs player 114 deg/s), pitch and fire share. `v3i23` showed the turn-speed shape is wrong at both ends: the bot's median roaming turn speed is lower than the player's (16.8 vs 21.0 deg/s) while its 90th percentile is higher. In the repository, `Data/Profiles/human_behavior_fit.json` moved from `v3i22` to `v3i27` (shipped in play build `12.12.26.6` as `TOKEYFIT_v3i27`) and on 12-14 to Candidate P (`v3i74`/`v3i76`, mean 79.43, pending the next play build) for the Turing study ([`TURING_REPLAY_STUDIO.md`](TURING_REPLAY_STUDIO.md)). The layer-by-layer bot behaviour is described in [`../LR2_Bot_Explainer.md`](../LR2_Bot_Explainer.md).
