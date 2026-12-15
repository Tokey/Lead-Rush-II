# Presentation appendix - data reference

This appendix holds the code and evidence references for the one-hour presentation. The historical metrics below are reported with their source study and should not be mixed across builds or protocols.

## Human-bot development stages

| Stage | What changed | Evidence / interpretation |
|---|---|---|
| **v1 - baseline** | Initial rule-driven bot baseline, before human-motion fitting and standardized telemetry. | This stage is a historical baseline and not a directly comparable HLI/accuracy result, and the retained study documents begin with later measured stages. |
| **B53 - empirical aim pattern** | Added human-derived miss shape and aim components: target-velocity lag, anisotropic flick errors, and late-spray weave, alongside the bot-brain/pathfinding documentation. | [`AGENT_COORDINATION.md` B53](../../AGENT_COORDINATION.md) records the verified implementation and review. The later [`BotController.cs`](../../Assets/LR2/Runtime/AI/BotController.cs) retains the aim/track system. |
| **B118 - real mouse kinematics** | Reworked bot looking/turning to follow measured human mouse movement while preserving the requested accuracy and K/D guardrail. | [`AGENT_COORDINATION.md` B118](../../AGENT_COORDINATION.md); [`BotController.cs`](../../Assets/LR2/Runtime/AI/BotController.cs) labels the B118 aiming path. |
| **B152–B157 - measure, compare, fit** | Added a five-pillar Human-Likeness Index (HLI), dual `SKIRMISH`/`EXPERIMENTS` workflow, `DumbRobotic` control, in-memory telemetry and offline analyzer, then a data-loaded `HumanFitted` archetype. | [`HUMAN_LIKENESS_EVALUATION.md`](../Research/HUMAN_LIKENESS_EVALUATION.md), [`DATA_COLUMNS.md`](../Research/DATA_COLUMNS.md), and board rows B152–B157. |
| **B183 - fit to developer play** | Used session `2_bqnq` (five FFA matches) to fit `HumanBehaviorProfile` and compare `HumanLike`, `HumanFitted`, LLM, and robotic behaviors. B183 R35 preserves fitted timing/recoil values and corrects tier precision; verified live (`12-02`) in a 42 s Saltworks AI vs AI bench (`HumanLike` 90.2% HLI, 0.62 K/D, 34.3% acc vs `DumbRobotic` 54.2% HLI, 1.60 K/D, 32.1% acc, 179 `Recoil` rows, 0 game errors). | [`B183.md`](../AI_Collaboration/specs/B183.md) and [`HUMAN_LIKENESS_EVALUATION.md`](../Research/HUMAN_LIKENESS_EVALUATION.md). Historical B183 R33/R34 benches are kept distinct from current R35 measurements. |
| **B186 - first-person parity** | Brought the bot's live camera, spectator Eye View, replay, and killcam onto the human camera pipeline without changing bot ballistics. | [`AGENT_COORDINATION.md` B186](../../AGENT_COORDINATION.md) and the implementation summary in [`LR2_Bot_Explainer.md`](../LR2_Bot_Explainer.md). This stage is a viewing/measurement milestone and not a new aim fit. |
| **B206 - HLI v3 and TOKEY FIT** | Replaced the five-pillar HLI with HLI v3: 255 measures in 14 domains from the developer's own matches, plus a detector that tries to tell 10 s windows of bot play from the player's. 76 bench runs of the `HumanFitted` bot (`v3i01` to `v3i76`, `12-10` to `12-14`) reached a newest run `v3i76` of 76.65 and shipped Candidate P (`v3i74` 82.20, `v3i76` 76.65, mean 79.43; 5-run `v3i27` baseline mean 79.01, SD 4.39; single-run peak `v3i27` **87.39**; same-profile runs average about 80). The target is 90. The developer's own held-out matches score about 96. | [`HLI_v3/README.md`](../Research/HLI_v3/README.md) (every run) and [`HLI_V3_METHOD.md`](../Research/HLI_v3/HLI_V3_METHOD.md) (method, diagnoses). The scores are not comparable with the HLI v2 numbers above, and the bench noise is about +/-10 points (80 % interval). |

## K/D parity is not human likeness

The calibration study matched `DumbRobotic` to the `HumanLike` Veteran K/D range but did not make its behavior human-like.

| Comparison | Measured result | Source |
|---|---|---|
| Veteran K/D calibration | `DumbRobotic` 24 kills / 25 deaths (`0.96`); `HumanLike` 25 / 24 (`1.04`) in `C2_DumbVet`. | [`HUMAN_LIKENESS_EVALUATION.md`](../Research/HUMAN_LIKENESS_EVALUATION.md), B152–B156 results. |
| HLI / classifier | `DumbRobotic` 47.6% HLI, C2ST AUC 0.797; the same study reports `HumanLike` 93.0% HLI, AUC 0.402. | [`HUMAN_LIKENESS_EVALUATION.md`](../Research/HUMAN_LIKENESS_EVALUATION.md). |
| Visible movement tells | `DumbRobotic` had 0.0% crouch and sprint and 13.6 strafe flips. `HumanLike` had 1.7% crouch, 8.6% sprint and 26.6 flips in that study. | The same study table holds these values, which are study-specific and not universal runtime constants. |

## LLM study snapshots

### Legacy M1–M8 benchmarks

These are eight sequential 75-second 4v4 Saltworks runs from build `11.23.26.1`. They are historical and not an equal-tier controlled comparison, since M2 paired Regular+LLM against Recruit rules, the build lacked `reasoning_effort: low`, and free-tier failures were common.

| Match | Mode | Alpha K–D | Bravo K–D | HTTP OK / requests | HTTP 429 | Mean RTT | Total tokens |
|---|---|---:|---:|---:|---:|---:|---:|
| M1 | Commander | 22–20 | 20–22 | 4 / 9 | - | 905 ms | 4,422 |
| M2 | Commander | 20–11 | 11–20 | 7 / 9 | - | 967 ms | 7,993 |
| M3 | Commander | 16–15 | 14–16 | 4 / 9 | - | 945 ms | 4,454 |
| M4 | Commander | 18–16 | 16–18 | 6 / 9 | - | 823 ms | 6,711 |
| M5 | Commander | 15–18 | 18–15 | 4 / 9 | - | 830 ms | 4,101 |
| M6 | Commander (CTF) | 35–17 | 26–20 | 4 / 9 | - | 928 ms | 4,666 |
| M7 | TacticalMicro | 14–21 | 21–14 | 2 / 20 | 6 | 710 ms | 1,746 |
| M8 | AvatarPilot | 19–18 | 18–19 | 1 / 18 | 8 | 940 ms | 1,347 |
| **Total** | - | **159–136** | **144–144** | **32 / 92** | **14 reported (M7–M8 only)** | **~894 ms** | **35,440** |

The source and the caveats are in [`LLM_BOT_STUDY.md`](../AI_Collaboration/LLM_BOT_STUDY.md), in the M1–M8 table and Finding 2. The per-match HTTP 429 counts for M1–M6 are not broken out there, while Finding 2 reports 6 for M7 and 8 for M8. The status/scoreboard totals include objective and hazard effects, so they are not a controlled aim-only result.

### `2_bqnq` live Groq wire telemetry

The November 29 study combined five sequential player matches with nine local JSONL files containing 192 requests and 95,125 total tokens. The per-mode numbers below are from those logs, and the prefix-parsed order counts are explicitly truncated in the source study and are not exact full replies.

| Mode / match | OK / total | HTTP 429 | Mean RTT | Prompt + completion tokens | Issued / rejected orders |
|---|---:|---:|---:|---:|---:|
| Commander / m05 | 48 / 60 | 12 | 0.33 s | 22,843 + 2,982 = 25,825 | 25 / 8 |
| TacticalMicro / m04 | 46 / 66 | 20 | 0.40 s | 27,993 + 4,006 = 31,999 | 25 / 12 |
| AvatarPilot / m02 | 47 / 66 | 16 (+3 errors) | 0.45 s | 30,810 + 6,491 = 37,301 | 42 / 4 |
| **Total** | **141 / 192** | **48 (+3 errors)** | - | **95,125** | **92 / 24** |

The source is [`LLM_BOT_STUDY.md`](../AI_Collaboration/LLM_BOT_STUDY.md), section 2B. `2_bqnq` is a separate, later study from M1–M8, and the two request totals should not be combined.

## Five guns and six sight options

The gun values are from [`LR2ContentBuilder.cs`](../../Assets/LR2/Editor/LR2ContentBuilder.cs), where `BuildWeapon` writes the definitions. The damage columns are base body damage steps (near / middle / far), and the builder sets their distance cutoffs from each gun's effective range.

| Gun | Class | RPM | Magazine | Effective range | Base body damage (near / mid / far) |
|---|---|---:|---:|---:|---:|
| MK18 | Assault rifle | 700 | 30 | 28 m | 37.5 / 33.4 / 21.5 |
| MK23 | Pistol | 300 | 12 | 18 m | 37.5 / 33.4 / 21.5 |
| AK-12 | Assault rifle | 600 | 30 | 32 m | 37.5 / 30 / 25 |
| AK-74N | Assault rifle | 550 | 30 | 32 m | 37.5 / 30 / 25 |
| FAL | Assault rifle | 500 | 20 | 45 m | 48 / 42 / 37.5 |

The six options are iron sights plus five templates in [`LR2ScopeBuilder.cs`](../../Assets/LR2/Editor/LR2ScopeBuilder.cs). The scope FOV and sensitivity values are multipliers, and a lower FOV means more zoom. PiP indicates a picture-in-picture scope camera. The four rifle iron-sight eye heights are per-weapon, while the MK23 has no rifle scope configuration in this builder.

| Sight option | FOV multiplier | Sensitivity multiplier | Eye relief behind rear | PiP | Iron-sight eye height (rifles) |
|---|---:|---:|---:|---|---|
| Iron sights | 1.00 | 1.00 | - | No | MK18 70 mm; AK-12 57 mm; AK-74N 52 mm; FAL 48 mm |
| HoloSight | 0.72 | 0.80 | 145 mm | No | - |
| RedDot | 0.82 | 0.88 | 160 mm | No | - |
| Trijicon | 0.50 | 0.50 | 85 mm | Yes | - |
| 1P29 | 0.50 | 0.50 | 115 mm | Yes | - |
| SniperScope | 0.30 | 0.30 | 120 mm | Yes | - |

All optic multipliers and relief distances come from `OpticSpecs` in [`LR2ScopeBuilder.cs`](../../Assets/LR2/Editor/LR2ScopeBuilder.cs), and the iron-sight heights come from `WeaponSpecs` in the same file.
