# Tokey Playstyle Analysis (`4_Tokey_3hjH`), HLI_2 Formulation & Tokey-Clone Bot Blueprint

The analyzed dataset is `H:\Unity Projects\Builds\Lead Rush 2\Data\Logs\Experiments\4_Tokey_3hjH` (`12` blind Free-For-All matches across `LR2_Saltworks`, `LR2_Deadsector`, `LR2_Foundry`, and `LR2_TestRange`, uncapped 1:1 per-frame sampling at `100.9–162.5 Hz`, `6,248` human shots + `1,356` hits + `673` logged human flicks).  
The machine-readable metrics are in [`tokey_4_3hjH_metrics.json`](tokey_4_3hjH_metrics.json), and the generator script is [`Tools/analyze_tokey_profile.py`](../../../Tools/analyze_tokey_profile.py).

> A correction was made on Dec 10. The `95.53` self-ceiling below splits samples inside the same matches, so both halves share the same seconds of play. Scoring whole matches against the other matches (6 against 6, three splits, both directions) gives the human **73.91** (range 66.12-83.19; 79.18 without the sub-140 ms gate). That value is the ceiling to use; see [Section 10 of the evaluation doc](../HUMAN_LIKENESS_EVALUATION.md#10-dec-10-is-90-a-fair-target-human-ceiling-matched-halves-and-run-to-run-noise).

---

## 1. Executive Summary of Telemetry (`4_Tokey_3hjH`)

| Dimension | Tokey (`Human`) | `HumanLike` Bot | `LlmEnhanced` Bot | `DumbRobotic` Bot | Key Takeaway |
|---|---:|---:|---:|---:|---|
| **Kill / Death Ratio** | **1.456** (`262K / 180D`) | `0.880` | `0.906` | `0.938` | Tokey out-duels every bot class primarily via longer controlled sprays & sprint rotations. |
| **Shot Hit Accuracy (%)** | **21.82%** (`21.70%` pooled) | `34.96%` | `20.16%` | `34.80%` | `HumanLike` & `DumbRobotic` shoot too accurately (`~35%`) despite lower K/D. |
| **Headshot Share (%)** | **5.04%** (`4.65%` pooled) | `6.14%` | `14.38%` | `8.12%` | Combat crosshair settles chest-center (`-0.01 deg yaw, -0.65 deg pitch`). |
| **Flick Kinematics (`med`)** | `0.153 s`, `238.6 deg/s`, `u_peak=0.381` | `0.108 s`, `186.6 deg/s`, `0.407` | `u_peak=0.286` | `u_peak=0.216` (linear) | Right-skewed `Beta(2.75, 3.84)` bell velocity with clear Fitts Main Sequence scaling. |
| **Visuomotor Latency (`med`)** | **0.390 s** | `0.600 s` | `0.370 s` | `0.370 s` | `HumanLike` reacts `210 ms` slower on first acquisition. |
| **Mean Burst Length** | **11.86 shots** (`med 11`) | `4.01 shots` | `5.05 shots` | `6.60 shots` | Tokey commits to full mid-fight sprays (`11–12` rounds), while bots tap `3–5` rounds. |
| **ADS / Sprint / Crouch Duty** | **27.6% / 18.9% / 0.16%** | `23.6% / 5.9% / 0.9%` | `55.2% / 7.0% / 4.24%` | `10.4% / 0.7% / 0.0%` | Explosive rotation sprinting (`18.9%`), near-zero crouch, selective ADS (`27.6%`). |
| **Combat Strafe / Still-Hand** | **0.52 Hz / 34.5%** | `0.84 Hz / 24.4%` | `0.95 Hz / 21.1%` | `0.13 Hz / 43.1%` | Bots jitter `A/D` too rapidly (`0.84–0.95 Hz`) and under-match tracking pauses. |
| **Blind Turing Rating (`0–100`)** | *Human baseline* | **73.8** (`63, 76, 70, 86`) | **79.7** clean (`90, 84, 65`) | **0.0** (`0, 0, 0, 0`) | `DumbRobotic` was identified immediately (`0/100` in all 4 matches). |
| **Composite `HLI_2` Score** | **95.53** (self-ceiling) | **49.49** | **48.62** | **37.54** | The score predicts blind per-match ratings at **`r = 0.926`, `rho = 0.800`** (`n = 11`). |

---

## 2. Aim, Flick Kinematics & Reaction Profile

![Tokey Aim, Flick Kinematics and Error Geometry](tokey_01_aim_flick_kinematics.png)

1. Panel A shows the right-skewed Balabit velocity curve. Across `673` human flicks, normalized peak-velocity time sits at `u_peak = 0.381` (fitting `Beta(2.75, 3.84)`), rising faster and settling over a longer corrective tail than symmetric Flash & Hogan (1985) minimum-jerk (`0.50`). `DumbRobotic` peaks at `u_peak = 0.216` because its constant-speed slew accelerates almost immediately to a flat cap (`370 deg/s`).
2. Panel B shows the visuomotor main sequence. Peak flick speed scales monotonically with amplitude from `~168 deg/s` on `10 deg` micro-flicks up to `>600 deg/s` on `85 deg` turns. Both `HumanLike` and `LlmEnhanced` flatten below `~240 deg/s` above `40 deg` turns.
3. Panel C & Fig 3C show crosshair placement and the smooth-pursuit lead lag. The combat crosshair settles around chest height (`med = (-0.01 deg yaw, -0.65 deg pitch)`) with `34.5%` zero-delta tracking ticks ("still-hand" windows), and trails laterally moving targets at **`-0.76 deg/(m/s)`**.
4. Panel D shows the first-shot reaction time CDF. The overall median latency is **`0.390 s`**, with a `30.81%` tail `<0.140 s` driven by rapid target switches mid-spray.

---

## 3. Weapon-by-Weapon Recoil Control & Why Holo Strafing Missed

![Tokey Per-Weapon Recoil, Spread and ADS Strafe Deficit](tokey_02_weapon_recoil_ads.png)

### A. Per-Weapon Performance & Vertical Kick Audit

| Weapon | Total Shots | Total Acc% | ADS Acc% (`n`) | Hip Acc% (`n`) | Mean Vertical Kick (`shot 2+`) | Mouse Pull-Down | Median Shot Aim Error | Diagnosis & Rebalance Applied |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| **`MK18`** | `3,263` | `20.07%` | `19.55%` (`2,911`) | `24.43%` (`352`) | `0.379 deg` | `0.302 deg` | `1.25 deg` | Solid control, hurt by ACOG backup rear sight bug & ADS strafe sway; iron sight replaced + `0.27/0.46`. |
| **`AK-12`** | `1,066` | `21.20%` | `20.51%` (`1,029`) | `40.54%` (`37`) | `0.520 deg` | `0.415 deg` | `1.21 deg` | Lowest shot error (`1.21 deg`); mild ADS bounce refinement (`0.24/0.46`). |
| **`AK-74N`** | `949` | `19.49%` | `20.21%` (`767`) | `16.48%` (`182`) | `0.658 deg` | `0.555 deg` | `1.64 deg` | Sharper climb than MK18; trimmed (`0.25/0.46`). |
| **`FAL`** | `924` | **`16.34%`** | **`16.21%`** (`734`) | `16.84%` (`190`) | **`0.941 deg`** | `0.727 deg` | **`2.18 deg`** | The FAL is the worst rifle; heavy kick caused under-compensation (`0.214 deg/shot` drift); rebalanced to `0.30/0.48` & `kickback 0.14/0.07`. |
| **`MK23`** | `46` | `17.39%` | **`8.33%`** (`12`) | `20.59%` (`34`) | **`1.263 deg`** | `1.283 deg` | **`4.87 deg`** | The ADS jump is excessive; visual ADS kickback clamped + rebalanced (`0.32/0.48`, `kickback 0.18/0.06`). |

### B. Empirical Proof of the Holographic ADS Strafing Deficit (Panel 2C)

- **`ADS Still`** had a hit rate of `555 / 2,627` = **`21.13%`**.
- **`ADS Walk (W/S)`** had a hit rate of `215 / 989` = **`21.74%`**.
- **`ADS Strafe (A/D)`** had a hit rate of `335 / 1,837` = **`18.24%`** (**`-2.89 pp` vs `ADS Still`, `-3.50 pp` vs `ADS Walk`**).
- **`Hip Still`** had a hit rate of `79 / 329` = **`24.01%`**, and **`Hip Strafe`** had `105 / 466` = **`22.53%`**.

Unclamped/lightly damped `SwayLayerSettings` plus `AdditiveLayerSettings` (`adsWalkBobScale = 0.25f`) shifted the weapon barrel sideways in ADS during `A/D` strafing. Cloning both Kinemation layer profiles per firearm at runtime (`adsSwayScale = 0.05f`, increased move-spring damping, `adsWalkBobScale = 0.08f`) stabilizes AAA ADS alignment without altering core `Assets/Kinemation/...` scripts.

---

## 4. Locomotion, Spatial Flow & Playstyle Fingerprint

![Tokey Locomotion, Strafe Dynamics and Tactical Playstyle](tokey_03_movement_playstyle.png)

![Tokey Per-Map Spatial Occupancy and Flow](tokey_04_matches_and_heatmaps.png)

- Fig 3A shows three-gear locomotion: stillness/jiggle (`~0 m/s`), tactical strafing (`~2.0–3.5 m/s`, `0.52 Hz`), and high-frequency rotation sprinting (`~6.05 m/s`, `18.9%` duty).
- Fig 3B & 3D show the tactical habits: proactive reload near **`~7` rounds remaining** (`~23%` mag), active grenades (`3.6/min`), roam pitch `+4.68 deg`, and median engagement at **`24.2 m`**.
- Fig 4 shows the per-map flow overlap. Normalized 2D SWD across `Saltworks`, `Deadsector`, `Foundry`, and `TestRange` sits at `0.056–0.078`.

---

## 5. Comprehensive Human-Likeness Index v2 (`HLI_2`)

![Comprehensive HLI v2 Decomposition and Blind Validation](tokey_05_hli_v2_vs_ratings.png)

`HLI_2` is grounded in Flash & Hogan (1985), Meyer et al. (1988), Hingston (2009), Devlin et al. (2021), Pearce & Zhu (2022), and Lopez-Paz & Oquab (2017). The index evaluates candidate bot telemetry `Q` against human reference `P`:

```text
HLI_2(Q || P) = 100 * Gate(Q || P) * ( sum_{k=1..7} w_k * (S_k(Q || P) / 100) )^0.92
```

- The weights `w` are Spatial (`0.14`), Flick (`0.18`), Aim (`0.16`), Recoil (`0.12`), Timing (`0.14`), Tactics (`0.12`), and C2ST (`0.14`).
- The biological gate `Gate` is `exp(-3.0 * max(0, p_<140ms(Q) - p_<140ms(P)) - 2.0 * I_linear * max(0, 0.28 - med(ttp_Q)))`.
- The empirical scores and the blind validation are:
  - The `Tokey (Human)` self-ceiling is **`95.53`** (`gate=1.000`, `AUC=0.478`).
  - `HumanLike` scores **`49.49`** (`AUC=0.892`, blind rating mean **`73.8`**).
  - `LlmEnhanced` scores **`48.62`** (`AUC=0.950`, blind clean mean **`79.7`**).
  - `DumbRobotic` scores **`37.54`** (`gate=0.880`, `AUC=0.930`, blind mean **`0.0`**).
  - The correlation with blind ratings is **`r = 0.926` (`p < 0.001`), `rho = 0.800`** (`n = 11` clean; `r = 0.910`, `rho = 0.783` on all 12).

---

## 6. Two-Stage Tokey-Clone Bot Blueprint

![Tokey-Clone Bot Calibration Gaps and Roadmap](tokey_06_clone_bot_blueprint.png)

1. Stage 1 is the parametric fit v2 (`Projected HLI_2: 49.5 -> 76.0`). The fit adopts `Beta(2.75, 3.84)` flick timing (`~600 deg/s` large-turn tail), `0.390 s` reaction latency, `11–12` shot burst depth, weapon-specific recoil pull-down (`0.74–0.80`), `34.5%` still-hand pauses, `24.2 m` preferred range, `0.52 Hz` combat strafe frequency, `18.9%` out-of-combat sprint duty, `~7`-round reload trigger, proactive grenade throwing (`3.6/min`), and realistic `~22%` accuracy calibration.
2. Stage 2 is the v5 1:1 per-frame AimLab + Skirmish BC / DAgger (`Projected HLI_2: 84 -> 90.5`). The stage captures `sampleHz = 0` frame-by-frame `(delta_yaw, delta_pitch, fire, ads, reload)` + 19-column `Targets_*.csv` trajectories inside the new `LR2_AimLab` shootout (no locomotion confounders), trains a lightweight 50 ms causal temporal motor head via Behavioral Cloning + DAgger rollout mixing, and gates checkpoints by `HLI_2 >= 85` and `C2ST AUC <= 0.65`.
