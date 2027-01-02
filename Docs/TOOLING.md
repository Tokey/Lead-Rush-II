# Lead Rush II Tooling

All commands run from the Unity project root unless a command explicitly names a project path.

## Builds and generators

| Tool | Purpose | Command / entry | Output |
|---|---|---|---|
| LR2 build pipeline | Builds all generated LR2 content and scenes | Unity menu `LR2 > Build Everything`; `LR2.EditorTools.LR2BuildPipeline.BuildAllBatch` / `BuildAllAndPlayerBatch` | Generated prefabs, scenes, UI, maps, derived assets & standalone `.exe` |
| LR2 parallel Unity worker | Junctions `Assets`/`Packages`/`ProjectSettings` to `H:\Unity Projects\GitHub Repos\LeadRush 2\_Local\LR2_ParallelWorker` so a second `Unity.exe` builds or tests concurrently | `powershell -ExecutionPolicy Bypass -File Tools\LR2ParallelWorker.ps1` | Non-blocking builds, visible QA, or `-lr2PoseCheck` while main Editor is open |
| LR2 content builder | Builds FX, audio, weapons and soldier content | `LR2ContentBuilder` methods through `LR2BuildPipeline` | Runtime assets under `Assets/LR2` |
| LR2 map builder | Creates the map scenes and map presentation | `LR2MapBuilder` / `LR2BuildPipeline` | Five map scenes plus preview assets |
| LR2 scope & grenade builder | Upgrades PiP optic materials to circular `LR2/PipScope` & binds `AA_LR2_GrenadeThrow` | `LR2ScopeBuilder.UpgradePipScopesAndGrenades` | Circular clipped scope materials + grenade throw clip |
| LR2 prop & spawn audit | Audits thin geometry, squashed pack props (>2.2x), prop overlap, floating props (>8 cm) & spawn capsule clearance | Unity menu `LR2 > Prop Audit` / `LR2.EditorTools.LR2PropAudit.RunBatch` | `Logs/LR2_PropAudit/report.txt` |
| LR2 glass builder | Creates clean, dirty and cracked HDRP glass materials | Unity menu `LR2 > Build Glass Materials` | `M_LR2_Glass_*` materials and mask textures |
| README/media builders | Creates and refreshes in-game screenshots, previews, dual-tab lobby captures & 24-frame combat GIFs (`-lr2GifDir`) | `LR2MapPreviewCapture` (`CaptureLobbyTabsBatch`) and `LR2ReadmeMediaRunner` | `Docs/Media`, `lobby_*_tab.png`, `Temp/GifFrames` / `-lr2GifDir`, and map preview PNGs |
| Offline experiment analyzer | Mines `Data/Logs/<id>_<runId>/`, computes 5-pillar HLI + 5-fold C2ST AUC + Sliced Wasserstein EMDs (same-map normalized, 55° FOV filter, signed recoil lag/gain, `dt` strafe flips, true burst len `max(shot_idx)`), plots 4 heatmaps & fits `human_behavior_fit.json` + `Ratings_*.csv` | `python Tools/analyze_experiment_session.py --session <dir> --out <dir>` | `report.md`, `human_behavior_fit.json`, `artifact_heatmaps.json`, 4 PNGs |
| HLI v2 iteration runner (`B204`) | One iteration: four visible 120 s FFA benches (2 `HumanLike` vs 3 `HumanFitted`, difficulty 3) on Saltworks, Deadsector, Foundry and TestRange, then the evaluator; snapshots the profile and the bot code of the run | `powershell -ExecutionPolicy Bypass -File Tools/run_hli_iteration.ps1 -Tag iterN -IterNumber N [-ProfileJson <candidate.json>]` (from PowerShell, not Git Bash: Bash expands the `*>&1` glob) | `Logs/LR2_HLI_SelfImprove/<tag>_run.txt`, `_eval.txt`, `_four_map_candidate.json`, `_profile.json`, `_code/` |
| HLI v2 evaluator | Scores bench telemetry against `4_Tokey_3hjH` (7 pillars, exponent 0.92, sub-140 ms gate), with a leave-one-match-out jackknife SE, the fair human ceiling (whole-match splits, cached) and the matched-halves bot comparison | `py -3 Tools/eval_hli_v2_sim.py --sim <telemetry dir> [--out-json <file>] [--no-jackknife] [--no-matched]` | Console report, `SUMMARY` line, JSON with `jackknife` and `matched_vs_halves` |
| HLI noise chart | Fitted-bot HLI_2 per iteration against run-to-run noise and the human's own score | `py -3 Tools/plot_hli_noise_ceiling.py` | `Docs/Research/Tokey_4_3hjH_Analysis/04_hli_noise_and_human_ceiling_{light,dark}.png` |
| HLI v3 iteration bench | One iteration in the built player (full frame rate, `-lr2NoCaptures`): four 120 s FFA benches (2 `HumanLike` vs 3 `HumanFitted`, difficulty 3) on Saltworks, Deadsector, Foundry and TestRange, then the v3 evaluator. Uses the bench copy `H:\Unity Projects\GitHub Repos\LeadRush 2\_Local\LR2_HLI_Bench`, so the play build's profile never changes. The bench plays with `-lr2LiveSenses` and `-lr2CoverWear` since 12-22; since 12-24 also with `-lr2BodyAnim`, `-lr2GunAtWall`, `-lr2Bricks`, `-lr2DebrisDamage`, `-lr2BentMetal`, `-lr2LivingFall` and `-lr2WallPaths`. It refuses a copy of the player that does not know them (read from the Meta of the first map); scores from before do not compare | `powershell -ExecutionPolicy Bypass -File Tools/run_hli3_iteration.ps1 -Tag v3iNN [-ProfileJson <candidate.json>] [-Note <text>] [-SkipEval]` | `Logs/LR2_HLI3_Tel_<Tag>/`, `Logs/LR2_HLI_SelfImprove/<Tag>_profile.json`, `_code/`, `_hli3.json` / `.md`. Prints `FRAME RATE WARNING` (also appended to `<Tag>_hli3_eval.txt`) when a map samples below `-MinSampleHz` (default 75; normal is 82-155), since other load on the machine skews the frame-rate-sensitive terms (v3i29/v3i30) |
| HLI v3 evaluator and scoring | 255 measures in 14 domains on 2-minute segments, robust z against the player's sessions (`5_Tokey_2aiA`, `6_Tokey_nda4`, `4_Tokey_3hjH`, `4_Tokey_Rq4f`), a biomechanics gate and a LightGBM detector (C2ST). It prints HLI v3.1 beside v3 (no gate in the headline, `Tools/hli3/v31.py`); the two use different rulers and must not be compared with each other. One run decides nothing: `compare` wants 8 benches per arm run in turns. v3.1 is not a share of being human (bad old bots read about 50 to 60). Study tools: `by_range.py`, `explain_page.py`, `presses.py`, `sufficiency.py` | `py -3 Tools/hli3_eval.py bench --tel <dir> --tag <Tag> [--note <text>] [--rescore]` (code in `Tools/hli3/`) | `Docs/Research/HLI_v3/iterations/<Tag>.json`, `ITERATIONS.md`, `hli-v3-terms.html` |
| HLI v3 and v3.1 written files | `FEATURES.md` (all v3 measures and the 3 of v3.1), `hli-v3-terms.html` (v3 only), `V31_SCORES.md` (every old bench with both), `BY_RANGE.md`; the self test of v3.1 writes nothing | from `Tools/`: `py -3 -m hli3.report`; `py -3 -m hli3.by_range --bench <tags>`. From the root: `py -3 Tools/hli3/explain_page.py`, `py -3 Tools/hli3/v31.py rescore`, `py -3 Tools/hli3/selftest31.py` | `Docs/Research/HLI_v3/` |
| Evaluation of the sitting of 12-22 | The steps fixed in [the plan](Research/HLI_v3/NEW_SITTING_PLAN_2026-12-22.md): which matches count and which are held out, the frozen scores, the shift of every measure, the detector, what only log version 7 can answer (trigger, strafe keys, near misses), the player gun by gun, a new reference under a new name. HLI v3 and v3.1 keep their old matches: a new recording no longer joins HLI v3 by itself. | `py -3 Tools/hli3/new_sitting.py take`, then `score`, `shift`, `detector`, `open`, `only7`, `guns`, `newref`, `last`; `only7 --bench <folder in Logs>` measures a bot bench the same way | `sitting_2026-12-22.json` in `Docs/Research/HLI_v3/`, results in `Logs/HLI3_sitting_1222/` |
| HLI v3 README updater | Regenerates the HLI block in `README.md` and the iteration table in `Docs/Research/HLI_v3/README.md` from `iterations/v3i*.json`. Run after every bench, before the push | `py -3 Tools/hli3/readme_update.py` (repo root) | `README.md` (between the `HLI3` markers), `Docs/Research/HLI_v3/README.md` |
| Clay score of the explainer page (`B425`) | Takes the built page, extracts the prose of each tab in reading order (rules of what is left out are in the file's head) and scores each tab and the whole page with ClayValuator: student, advisor, blend 0.6/0.4. Project Clay is only read; processor only, 4 threads. `--src` scores source files after macro expansion without touching the page | `"H:/Project Clay/Clay/.venv/Scripts/python.exe" Tools/clay_page_score.py [--fresh] [--zone <tab> [--section <id>]] [--src <file> ...] [--text <md> ...] [--components] [--json <f>] [--dump <dir>]` | Table on the console; dev model by default, `--model sealed` only for the closing step |
| Bot debug HUD audit (`B181`) | Exercises `AIBotDebugHUD` (`Off` -> `Followed` -> `All` -> `Eye View` -> `Pause`/`Killcam`) in live AI vs AI `Saltworks` match; asserts zero Off alloc/active pool, nav path match, strict `Blackboard.targetVisible` LOS color parity, < 0.30 ms avg / < 0.45 ms p95 budget & captures 4 PNGs | `LR2.EditorTools.LR2BotHudAudit.RunBatch [-lr2Scene ...]` | `Logs/LR2_BotHudAudit/report.txt`, `b181_01..04.png` |
| Frame time bench (`B236`) | Runs a player build several times on one map with the scripted bench and prints average, worst 1 %, processor and graphics card time; compares two folders | `py -3 Tools/b236_perf_bench.py --run --exe <exe> --out <dir> --scene LR2_Saltworks --seconds 40 --repeats 3 [--quality "High Fidelity"] [--extra="-lr2NoRayTracing"]`, then `--compare <before> <after>` | Table on the console, raw files in `<dir>` |
| Frame profile (`B236`) | Says where the processor time of a frame goes. 1: development build into its own folder. 2: the build records a window of frames and closes; its log also lists the texts that were built again and all particle systems. 3: the editor turns the recording into a table | 1: `LR2BuildPipeline.BuildWindowsPlayerBatch -lr2BuildDev -lr2BuildOut <exe>`. 2: `<exe> -lr2AimBench -lr2BenchScene LR2_Saltworks -lr2ProfileOut <file>.raw [-lr2ProfileAt 25] [-lr2ProfileFrames 300]`. 3: `LR2ProfileReport.RunBatch -lr2ProfileLog <file>.raw -lr2ProfileOut <file>.txt` | Tree and list of the largest own times for the main thread, the render thread and the job threads |

## QA and smoke tests

| Tool | Purpose | Command / entry | Output / acceptance |
|---|---|---|---|
| LR2 QA bot | Runs measurable four-map checks for visibility, glare, SFX, hit feedback, motion and settings | `LR2.EditorTools.LR2QABot.RunBatch` | `Logs/LR2_QABot/qa_<scene>.txt` with PASS/FAIL lines |
| LR2 extra QA checks | Adds reload baseline, tactical ammo/charge, foot planting, hands, trauma and FOV invariants | Called by `LR2QABotRunner` | Extra `CheckExtra` PASS/FAIL lines in QA reports |
| LR2 smoke test | Runs a timed visible or batch play session and records runtime errors | `LR2.EditorTools.LR2SmokeTest.RunBatch` | `Logs/LR2_SmokeTest.txt` plus captured scene state |
| First-person pose check | Samples reload, idle, ADS, gait, hand and rig alignment | `LR2SmokeTest` `-lr2PoseCheck` flags | `Logs/LR2_PoseCheck` reports and screenshots |
| HDRP fidelity screenshot runner | Captures separated lighting, texture and VFX views | `LR2.EditorTools.LR2FidelityScreenshotRunner` when available | PNG captures and scene diagnostics |

## Measuring aim, sight clearance and bot guns (aim-audit)

`LR2AimGripAudit` plays `LR2_TestRange` in the editor, drives the player (and a bot) through scripted phases with every gun and
sight, and writes `Logs/LR2_AimGrip/<tag>/report.txt`, `metrics.csv` and screenshots. Nothing is pushed into place before measuring.

| How | Command |
|---|---|
| Open editor (agent bridge) | Write `aim-audit <tag> [force] [motion] [strafe] [adstime] [clip] [botjerk]` to `Temp/LR2_AgentCommand.txt`. Modes come after the tag; list several to combine them. |
| Batch (visible editor, no `-quit`) | `-executeMethod LR2.EditorTools.LR2AimGripAudit.RunBatch -lr2AimGripTag <tag> -lr2AimGripMode clip+botjerk` (combine modes with `+`). Exits with code 2 if the audit cannot start. |
| Batch after a builder change | `-executeMethod LR2.EditorTools.LR2AimGripAudit.RebuildCharactersThenRunBatch` with the same flags. It rebuilds weapons and soldiers (not maps) and the military visual mirror first, then runs the audit. Exits with code 1 if a rebuild step fails. Use it when a fix lives in the weapon or soldier builders (eye points, flinch strength). |

| Mode | What it measures |
|---|---|
| (none) | Sight vs bullet at 25 m, hand slip between hip and ADS, visible vs robot fingers, thumb position |
| `motion` | Per-frame stance run (walk, sprint, crouch, prone, jump, slide, ADS, fire, reload, deaths, respawns) |
| `strafe` | Tracer and shot-origin lag while strafing |
| `adstime` | ADS in and out timing per gun, standing, out of a sprint and out of a prone crawl (`ads_trace.csv`) |
| `clip` | The closest gun surface inside the view against the camera's near clip plane, every frame, for every gun and sight: standing, strafing, backing up, ADAD and going into ADS, each firing and not firing. Per phase: nearest distance and part, and frames where the near plane cut the gun. The summary lists rest / worst ADS / hip distance per gun and sight (`clip_trace.csv`). Pass: 0 cut frames. |
| `botjerk` | A bot fires, takes hits from the front, and both, at the hip and in ADS. Reports the gun's pitch over the bot's own aim line (what the AI-view killcam shows) and jerks over 5 deg within 0.15 s. Runs once as built and once with the old flinch (28 deg max, 16 deg per 25 damage) for an in-run A/B (`botjerk_trace.csv`). |

The `clip` mode checks three knobs (B180, 11-29), and `aim-audit <tag> clip` should be run again after any of them changes:
- The player camera near plane is 0.015 m (was 0.03), set in `LR2ContentBuilder` and `LR2ContentBuilder.Robot`. A rail under a red dot
  sits 40-45 mm from the eye whatever the eye relief, so the plane must stay well below that.
- `LR2Firearm.adsWalkBobScale` (Inspector, default 0.25) is the share of Kinemation's walk-cycle weapon bob (Additive layer) kept
  while aiming, applied to each gun's runtime copy. A value of 1 is Kinemation's demo value, which pulled the gun 5-10 mm toward the eye per step.
- The eye points are set in `LR2ScopeBuilder` (AK-12 iron z -0.228, AK-74N iron z -0.226, red dot `eyeReliefBehindRear` 0.160).

The 11-29 measurement showed 0 cut frames in all 25 gun/sight sets, with a smallest clearance of 26.4 mm (`Logs/LR2_AimGrip/clip_after_v3`). The bot gun
pitch on frontal hits was 15.7-16.9 deg with the old flinch and is 5.2-5.4 deg now (`Logs/LR2_AimGrip/clip_after`).

## Balance of the regular guns (2027-01-01)

Owner's order: similar time to kill, different recoil, range and rate of fire, MK18 untouched. A soldier has 100 health and 50 armour. The numbers stand in `Assets/LR2/Data/Weapons/WD_*.asset` (pack guns; `LR2ContentBuilder` holds the same numbers and would write them back) and in `LR2RosterGuns.cs` (the six roster guns). Player, bots and the server's check of shots read the same definition.

| Tool or switch | What it does |
|---|---|
| `py -3 -X utf8 Tools/gun_balance.py` | Prints the table and ends with an error when a rule is broken: the MK18's data file or a reload time changed, a long gun outside 240 to 280 ms in its own range or more than 8 % from the MK18 on average, two guns with nearly the same rate, range or recoil, a damage step that hangs on a fraction of a point, or a data file that differs from `LR2ContentBuilder`. `--md` prints the table below |
| `Tools/gun_balance.py --json <file>` and `-lr2GunNumbers <file>` | Lays the numbers over the guns of an older build (research edition, player only). It never changes the MK18 |
| `-lr2GunRange -lr2FixedFeel [-lr2GunKinds 0,1,..,10,23] [-lr2RangeMetres 5,15,25,40] [-lr2RangeHz 120] -lr2OutDir <dir>` | Every gun at the back of a standing soldier until 150 damage are done, then ten aimed rounds that nobody pulls down. Writes `gun_range.csv`, one line for each round |
| `Tools/gun_balance.py --log <csv>` | Compares that file with the table |
| `Tools/gun_balance.py --same <csv> <csv>` | The MK18 of two runs, round by round |
| `Tools/gun_accuracy.py` | Until 2027-01-01 this was `gun_balance.py`: time to kill with the owner's own share of hits, from his match logs |

Cells from 5 to 60 m: hits on the upper chest / milliseconds from the first hit to the kill. The average is weighted by where fights happened in recorded matches and bot matches; in brackets with the owner's own mix of body zones. Climb and drift are degrees a round while aiming, "first" is the factor of the first round.

| Gun | Rounds a minute | Damage | 5 m | 15 m | 25 m | 40 m | 60 m | Average 0 to 50 m | Raise | Climb / drift / first | Recoil in words |
|---|---|---|---|---|---|---|---|---|---|---|---|
| MK18 | 700 | 37.5 to 17.36 m / 33.4 to 35 m / 21.5 | 4 / 257 | 4 / 257 | 5 / 343 | 7 / 514 | 7 / 514 | +0 % (-0 %) | 0.14 s | 0.62 / 0.26 / 1.5 | hard snap, the measure |
| PIKE PDW-9 | 960 | 32.5 to 11 m / 26.3 to 24 m / 19.2 | 5 / 250 | 6 / 312 | 8 / 438 | 8 / 438 | 8 / 438 | +5 % (+2 %) | 0.11 s | 0.36 / 0.38 / 1.1 | light buzz, drifts to the sides |
| BULWARK G-80 | 860 | 31.5 to 24 m / 26 to 40 m / 22 | 5 / 279 | 5 / 279 | 6 / 349 | 6 / 349 | 7 / 419 | -4 % (-6 %) | 0.28 s | 0.42 / 0.17 / 2.2 | first round jumps, then steady |
| AK-12 | 750 | 39 to 14 m / 32.5 to 28 m / 26.3 | 4 / 240 | 5 / 320 | 5 / 320 | 6 / 400 | 6 / 400 | -3 % (-5 %) | 0.15 s | 0.52 / 0.22 / 1.35 | low climb, fast |
| AK-74N | 650 | 40 to 22 m / 32.5 to 48 m / 26.3 | 4 / 277 | 4 / 277 | 5 / 369 | 5 / 369 | 6 / 462 | -1 % (-4 %) | 0.16 s | 0.68 / 0.12 / 1.15 | steady straight climb |
| VESPER BR-7 | 500 | 53 to 20 m / 40 to 45 m / 32.5 | 3 / 240 | 3 / 240 | 4 / 360 | 4 / 360 | 5 / 480 | -7 % (-6 %) | 0.17 s | 0.88 / 0.14 / 1.35 | hard single pushes, straight |
| FAL | 450 | 54 to 28 m / 40 to 58 m / 33 | 3 / 267 | 3 / 267 | 3 / 267 | 4 / 400 | 5 / 533 | -7 % (-8 %) | 0.18 s | 1 / 0.3 / 1.2 | hardest automatic push, slow |
| SVD | 280 | 82 to 60 m / 64 to 95 m / 55 | 2 / 214 | 2 / 214 | 2 / 214 | 2 / 214 | 2 / 214 | -31 % (-23 %) | 0.24 s | 2.6 / 0.85 / 1 | big slow kick |
| HARROW LR-8 | 42 | 142 to 45 m / 141 to 110 m / 125 | 1 / 0 | 1 / 0 | 1 / 0 | 1 / 0 | 1 / 0 | - | 0.34 s | 3.4 / 0.4 / 1 | biggest kick, 1.43 s between rounds |
| GRAVEL 12 | 210 | 18 to 6 m / 13.5 to 13 m / 6.5 | 4 m: 100% / 100% | 6 m: 100% / 100% | 8 m: 0% / 100% | 10 m: 0% / 100% | 13 m: 0% / 99% | share killed by 1 / 2 shells | 0.16 s | 2 / 0.4 / 1 | heavy blow |
| MK23 | 380 | 55 to 13 m / 39 to 24 m / 32.5 | 3 / 316 | 4 / 474 | 5 / 632 | 5 / 632 | 5 / 632 | +47 % (+42 %) | 0.11 s | 1.12 / 0.35 / 1.2 | short hop |
| TALON .44 | 190 | 82 to 16 m / 62 to 30 m / 44 | 2 / 316 | 2 / 316 | 3 / 632 | 4 / 947 | 4 / 947 | +69 % (+60 %) | 0.12 s | 1.8 / 0.35 / 1 | heavy hop |

The SVD, the bolt rifle and the shotgun are judged by the time from raising the gun to the kill. The side arms stay well behind over the whole distance; only in their own range are they within 1.3 times the MK18.

### Measured in the game (2027-01-01, `-lr2GunRange`, standing dummy, back to the gun)

With the recoil of an automated run (no scatter from the gun in the hands, no bullet drop) every gun except the Mk23 needed the table's number of rounds at 5, 15, 25 and 40 m, and the times are the table's plus less than one 120 Hz frame per gap (AK-74N 300 for 277 ms, LMG 300 for 279 ms). The MK18 before and after the change is equal round by round: time, damage, zone and health in all rows, the view within 0.011 degrees.

With the recoil of play and nobody correcting with the mouse (automatic fire held), the first kill at 5 and 15 m keeps the table's count except PIKE (7 for 6). BULWARK after its push was lowered (2027-01-02): 5 rounds at 15 m, 5 to 7 at 25 m over eight runs of one build (6 to 13 in another check of the same build); a climb of 0.34 instead of 0.42 measured no better, so 0.42 stays. At 25 and 40 m most guns, old and new, put rounds over the target. Degrees by which rounds 2 to 5 go over the chest, before and now: AK-12 0.06 and 0.54, LMG 0.21 and 0.96, revolver -0.12 and 0.45, MK18 0.28 and 0.23. A player has to pull the AK-12 and the LMG down more than before.

Climb of the view over 10 rounds without a hand, degrees, before and now:

| MK18 | AK-12 | AK-74N | FAL | SVD | PIKE | LMG | VESPER | MK23 | Revolver (6) | Shotgun (7) | Bolt (5) |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 6.6 / 6.6 | 6.1 / 5.5 | 6.2 / 6.9 | 9.0 / 9.8 | 3.9 / 3.9 | 3.3 / 3.4 | 4.4 / 5.0 | 7.7 / 9.0 | 1.6 / 2.0 | 1.7 / 1.9 | 2.5 / 2.5 | 3.5 / 3.5 |

The Mk23 at its full rate of 380 leaves before it is home from the round before: from the second round it shoots 0.75 degrees high (automated recoil) or 0.6 degrees low (recoil of play), against 0.25 at 300. At 5 to 25 m with the recoil of play it still needs the table's rounds (3, 4, 5).

Not proven: feel, bot matches and play over the network with the new numbers.

## Bot debug HUD (AI vs AI, `B181`)

*[OWNERSHIP] Claude for Gemini, 11-29: this part was written by Claude from Gemini's code and audit report while Gemini was idle.*

`AIBotDebugHUD` shows what a bot sees and thinks. It works while bots are watched, either in AI vs AI or in a skirmish that the player spectates.
It hides while the game is paused, after the match ends and during the killcam.

- **`F3`** cycles **Followed bot** (default in `B185` via `v8.BotDebugHudMode = 1`, with panels for the bot the camera follows that show the goal and reason, aim error,
  senses, threats, timers, goal timeline, bottom-center **15-keycap virtual inputs + `LOOK`/`STILL HANDS` delta**, and right-side **LLM Wire `↑ SENT`/`↓ RECV` JSON + timestamps & call history** or Non-LLM Rule AI summary), **All bots** (paths, view cones, sightlines and a badge over every bot), and **Off**.
- The setting is **SETTINGS > GAMEPLAY > AI DEBUG HUD [F3]** (OFF / FOLLOWED BOT / ALL BOTS). The game saves it (`Followed bot` default in `B185`).
- The flag `-lr2BotDebugHud [0|1|2]` starts with that mode (`0` Off, `1` Followed, `2` All; the flag alone means `1`) and also
  allows the HUD in any match. It lasts for that session only and does not change the saved setting.
- The audit `-executeMethod LR2.EditorTools.LR2BotHudAudit.RunBatch` (or `bot-hud-audit` via `LR2AgentBridge`) plays an AI vs AI match on Saltworks and writes
  `Logs/LR2_BotHudAudit/report.txt` and four screenshots. The `11-30` `B186` run passed **12 of 12** checks (`Failures: 0`): `0` bytes and `0.000 ms` when
  Off (`inVis=False`, `wireVis=False`), virtual inputs + wire panel populated (`keyMask=8`, `sawNonZeroKey=True`, `wireVis=True`), the drawn path matches the bot's NavMesh path (`38` of `38`), the sightline colour matches `targetVisible` (`53` of `53`), `HUD.EyeCamMatchesHumanPipeline` (`pipe=True`, `posErr=0.0000`, `rotErr=0.00`, `fovErr=0.00`, `nearErr=0.0000`, `shake=True`, `headRestored=True`), `0.189 ms` per frame on average (`p95 0.332 ms`), hidden on pause and in the killcam, `0` runtime errors.

Screenshots of each mode are in [Bot explainer, section 4d](LR2_Bot_Explainer.md#4d-ai-vs-ai-live-bot-debug-hud-b181).

## Bot explainer manual and media

- **[Rendered `llm-architecture.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)) is the interactive **LLM Architecture, 3-Mode Command Theater, HLI Calculator & `2_bqnq` Heatmap Lab** (plain-English guide, live animated 3-mode command/response theater, 9 key-pulsing maneuver canvases, step-by-step HLI worked examples, and `2_bqnq` player-vs-all-bots data).
- **[Rendered `llm-bots.standalone.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html), fragment `Docs/Bot/src/llm-bots.html`) is the code-grounded **LLM Bots Wire Audit & `2_bqnq` Summary**.
- **[Rendered `bot-lab.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)) is the interactive manual in three parts: the bot, game modes, and how it was built. Its artifact source is `Docs/Bot/src/bot-lab.html`; `python Tools/make_bot_lab_gifs.py` rebuilds the GitHub copy and the eight scenario GIFs. `Docs/Bot/bot-brain.html` redirects to it (merged 2026-11-18).
- `Tools\make_bot_gifs.py` regenerates the nine looping 1:1 explainer GIFs in
  `Docs\Media\bot\`, including `watch-a-bot-play.gif`, perception, Fitts flick,
  human miss pattern, recoil, adaptive skill, dual pathfinding, CTF/chat, and the
  multi-agent workflow.
- The weapon for a pose run is selected with `-lr2Weapon <id>` (`AK12`, `Mk23`, `AK74N`,
  `Mk18`, or `FAL`). The harness captures hand close-ups plus idle, ADS, gait and
  reload views for the selected weapon.
- The game-mode builder includes Free-for-All CTF (`GameModeType.FreeForAllCaptureTheFlag`);
  `FlagZoneController` tracks each combatant's independent capture progress and
  `MatchManager` awards the capture to that individual.

## Compile and visible Unity checks

- The runtime assembly compiles with
  `dotnet build LR2.Runtime.csproj -nologo -v q`
- The editor assembly compiles with
  `dotnet build LR2.Editor.csproj -nologo -v q`
- The visible QA bot runs when
  Unity is launched with `-executeMethod LR2.EditorTools.LR2QABot.RunBatch` in a
  1120x630 window.
- The visible pose check runs when
  Unity is launched with `LR2SmokeTest.RunBatch -lr2PoseCheck
  -lr2Scene Assets\LR2\Scenes\LR2_TestRange.unity
  -lr2OutDir "<project>\Logs\LR2_PoseCheck" -lr2Duration 52`.

## Agent coordination tools

| Tool | Purpose | Command / file |
|---|---|---|
| Agent board | Single shared state for ownership, tracker status, requests and logs | `AGENT_COORDINATION.md` |
| Agent bridge | Lets an open Unity editor execute agent commands without acquiring a second process | `Temp/LR2_AgentCommand.txt`; results in `Temp/LR2_AgentResult.txt` |
| Agent bridge commands | Refresh, rebuild weapons/characters/maps, build Windows player, HUD audit, play or stop | `refresh`, `build-weapons`, `mk18-barrel`, `rebuild-chars`, `rebuild-all`, `build-player [public|research] [path ending in .exe]`, `bot-hud-audit`, `play <scene> <seconds>`, `stop` |
| Copilot prompt | Continue Copilot in VS Code agent mode | `code chat -m agent -r -a AGENT_COORDINATION.md '<prompt>'` |
| Gemini prompt | Continue or start the Gemini/Antigravity work conversation | `agy --continue --mode auto -p '<prompt>'` or the Hydrogen model command from the board |

## Collaboration research ledgers

- `Docs/AI_Collaboration/data/tasks.csv` holds the delivered work by agent/model.
- `Docs/AI_Collaboration/data/bugs.csv` holds the escaped, reviewed and pre-push defects.
- `Docs/AI_Collaboration/data/token_estimates.csv` holds the estimated coding model + exact Groq runtime API token counts (`B150`).
- `Docs/AI_Collaboration/analysis/analyze.py` computes model/task quality summaries, protocol comparisons, and token usage ranking plots (`token_usage_ranking_by_model`, `token_efficiency_per_task_by_model`, `token_share_by_agent_and_phase`).
- `Docs/AI_Collaboration/analysis/provenance.py` produces the decision provenance (who decided what), the atomic feature table page, figures and the animated chart.
- `Docs/AI_Collaboration/RESEARCH_LOG.md` holds the narrative research and protocol evidence.
- `Docs/Guides/LLM_BOT_IMPLEMENTATION.md` is the C# & Groq Cloud architecture tutorial for `GroqClient.cs` and `LLMCommander.cs`.
- `Docs/LOGGING_AND_TELEMETRY.md` describes the match logs (schema 7): files, clocks, saving, unfinished matches, network matches and checks. `Docs/Research/DATA_COLUMNS.md` holds the meaning of every column, and `Docs/Research/HUMAN_LIKENESS_EVALUATION.md` the HLI formulas and the C1 to C3 heatmap results. The logs lie in `Data/` beside the executable, a layout modeled on `InvasionFramerate` (`SessionState.csv`, `Presets/`, `Profiles/human_behavior_fit.json`, `Logs/`).
- A build goes to the folder given with `-lr2BuildOut "<folder>/Lead Rush II.exe"`, and without it to `_Local/LR2_Build` (public edition `_Local/LR2_BuildPublic`) in the project folder. It is tested there and then copied to the play folder.
- The play build (`12.15.26.4`, 12-15) is in `H:/Unity Projects/Builds/Lead Rush 2`. The build pipeline copies `Data/Logs/BotRecordings` (the recorded `TOKEY FIT` bench matches the Turing study replays, `TOKEYFIT_v3i27`) and `Data/Profiles/human_behavior_fit.json` (`v3i27` in `12.12.26.6`, Candidate P, `v3i74`/`v3i76` mean 79.43, in `12.15.26.1`) next to the exe. Shipping another run requires staging its telemetry folder under `<project>/Data/Logs/BotRecordings/`, deleting the old folder from both places, and rebuilding. When the run needs no new code, copying the profile and the recordings folder into the build's `Data/` does the same without a rebuild. The bench player is in `H:/Unity Projects/GitHub Repos/LeadRush 2/_Local/LR2_HLI_Bench`. Details are in [`TURING_REPLAY_STUDIO.md`](Research/TURING_REPLAY_STUDIO.md).

## Weapon-stability, LLM & Experiment Telemetry switches (`B125`, `B127`, `B151`, `B154`–`B156`)

| Switch | What it does |
|---|---|
| `-lr2AimBench` | AI vs AI bench with the weapon-flip detector: per-frame muzzle vs aim, a 40-frame black box per event, spike counters, `teams.csv` |
| `-lr2Look`, `-lr2WeaponFxV2`, `-lr2RecoilV2` | Turn the colour and light per map, the new weapon effects with bullet holes, and the stronger recoil on in a scripted run. Without them scripted runs keep the state of 12-14, so bench scores stay comparable (`B238`, `B242`, `B254`, `B251`) |
| `-lr2NoGunShape` | Optics as their meshes came: seven-sided ACOG and five-sided screws (else the body is rounded and screws and lugs are round heads, `LR2GunShape`) |
| `-lr2BrightLens` | The front lens of a magnifying scope at the hip as before 12-26 (else darker glass and a weaker coating, `LR2ScopeView`) |
| `-lr2NoGunFinish` | Guns without the run-time finish (`LR2GunFinish`): no cast/anodised grain and uneven sheen on the gun materials, no worn edge strips, no matt window tunnel, screw seats, keys, engraved marks, scratches and dust on the holo, and the pistol sight marks stay diamonds |
| `-lr2NoScopeClean` | The camera behind a scope lens draws its own gun again (front sight post sharp in the picture) |
| `-lr2SolidSight`, `-lr2SightFilm <n>` | Hip glass of the holo and red dot as before 12-26 (strong coating, darkened view), or another strength of the coating (default 0.75; by day a little more purple-blue since 12-26) |
| `-lr2NoGunWet` | Guns in rain darken and shine as before 12-26 (soldiers keep `-lr2NoSoldierWet`) |
| `-lr2GunDump <folder>`, `-lr2GunTry <folder>` | Test aids for gun surfaces: write the gun meshes in gun space, and wear textures baked outside the editor. `py -3 Tools/GunBakePreview/make.py <dump> <out> [guns] [size]` bakes them with the editor baker's own sources |
| `-lr2QaVis` | With `-lr2QaBot`: only the light and readability check, six times over. Every spot gives three pictures: the view, the view without the enemy (`_empty`) and the view with him in magenta (`_mark`). `EnemyReadability` is how much he changes the brightness where he is seen (4x4 cells, min 0.025; fewer than 200 seen pixels reads 0) |
| `-lr2LookShots` | With `-lr2QaBot`: pictures instead of checks. Alone: each view without and with the look, the capture tower in all states. With `-lr2HoleShots`: bullet damage on every surface. With `-lr2WallShots`: the broken walls at eye height. With `-lr2RainShots`: full rain in four directions and from a room, with a count of drops that went through a roof. PNGs go to `<-lr2OutDir>/lookshots` |
| `-lr2AblateLayers Sway,Ads,...` | Sets those Kinemation layer types to weight 0 during the bench, to find which layer turns the weapon |
| `-lr2AdsWallCheck` | First-person check: aiming into a wall head-on, at 45 degrees, into a soldier and dying against a wall (`adswall.csv`) |
| `-lr2FlipGuard` | Turns on the after-animation flip clamp (off by default since the root causes were fixed) |
| `-lr2SharedIkMotions`, `-lr2NoItemReset` | Restore the old behaviour (shared motion assets, no gun-pose reset) for A/B tests |
| `-lr2LlmTeams Alpha,Bravo`, `-lr2LlmMode Commander\|TacticalMicro\|AvatarPilot`, `-lr2LlmModel <name>`, `-lr2LlmInterval <s>`, `-lr2GroqKeyFile <path>` | LLM integration depth & model/interval switches; key reads from `GROQ_API_KEY`, `-lr2GroqKeyFile`, or fallback `groq_api_key.txt` |
| `-lr2BenchArchetypes Alpha=DumbRobotic,Bravo=HumanLike`, `-lr2AlphaDiff 0..3`, `-lr2BravoDiff 0..3` | Assigns per-team `BotArchetype` (`HumanLike`, `DumbRobotic`, `LlmEnhanced`, `HumanFitted`) and difficulty tier during `-lr2AimBench` |
| `-lr2RecordTelemetry` | Writes the match log (schema 7, one row per soldier and rendered frame) also when the setting RECORD TELEMETRY is off. Matches of the Experiments tab are always logged. Files and saving are described in [Logging and telemetry](LOGGING_AND_TELEMETRY.md) |
| `-lr2TelemetryOut <dir>` | With `-lr2AimBench` or `-lr2InputProbe`: switches the match log on and writes it into `<dir>`, the session files into the folder above it, and an unfinished match into `<dir>/match_unfinished`. In a [network match](LOGGING_AND_TELEMETRY.md#network-matches): switches the match log on and writes it into `<dir>/Multiplayer/<session>/` |
| `-lr2InputProbe <s>` | Plays with a simulated mouse and keyboard, so that the `Input`, `Keys` and `Mouse` files can be compared with what was sent. The page [Logging and telemetry](LOGGING_AND_TELEMETRY.md#loader-checks-and-tests) lists its flags |
| `-lr2BotDebugHud [0\|1\|2]` | Session-only override (`BotDebugHudCliOverride`, not saved) for the bot debug HUD: `0` Off, `1` Followed bot (also the flag alone), `2` All bots with overhead badges; `F3` or **SETTINGS > GAMEPLAY > AI DEBUG HUD** still cycle it. See [Bot debug HUD](#bot-debug-hud-ai-vs-ai-b181) |
| `-lr2NoCaptures`, `-lr2QuitOnDone` | HLI v3 bench switches (12-10): skip every screenshot burst (each full-window PNG, about 8 MB, stalls frames while the bots are measured) and quit when the bench ends. Used with `-lr2AimBench` by `Tools/run_hli3_iteration.ps1`. The editor batch build takes `-lr2BuildOut "<folder>/Lead Rush II.exe"` to build into the play folder or the bench copy |
| `-lr2Mute` | Silent run (12-13, user: "when testing in bg no sound"): master volume 0 from startup (`LR2Settings.MuteForRun`). Any `-lr2AimBench` run and every batch-mode run are muted even without it; `Tools/run_hli3_iteration.ps1` passes it. Builds from 12.13.26.1 on |

## Movement, landings, walls, rails and runoff (`B402` to `B409`, 12-24)

The new body poses are on in live play and on a server that waits for its players. Automated runs keep the old body unless they pass `-lr2BodyAnim` (`LR2Anim`). `-lr2NoBodyAnim` turns all of it off. In a network match the host's rules count for the slide, the speed at a block, the hold on stairs, the wall rule and the landings (`LR2MoveRules`).

| Switch | What it does |
|---|---|
| `-lr2NoMoveFlow`, `-lr2NoStairs`, `-lr2NoBumps` | Old way of one part: legs and hips in every direction; feet on the treads; knocks against walls, things and soldiers (with it, no running on the spot). |
| `-lr2NoReadyPose`, `-lr2NoWallBlock` | `NoReadyPose`: the small wall tuck in place of the gun carried across the chest. `NoWallBlock`: a soldier who leans on a wall he faces may fire and aim again. |
| `-lr2ReadyPose pitch,yaw,cant,right,up,ahead` | Other numbers for the usual wall pose without a build: degrees up, to the left, top to the left, then metres. Built: `24,70,0,0.06,-0.04,0.07`. Numbers left off the end keep the built value. |
| `-lr2NoSmoothSlide` | The slide of before. |
| `-lr2SlideIn s` | Seconds of the blend into the slide clip (default 0.24). Smooth slide only. |
| `-lr2SlideFrom s` | Seconds into the slide clip where it starts (default 0.12). Smooth slide only. |
| `-lr2SlideArms w` | How much of the slide clip the arms take in a smooth slide (default 0: the gun is held as in a walk). |
| `-lr2SlideEye m` | Height of the eye in a smooth slide, metres over the feet (default 0.92). |
| `-lr2SlideEyeTau s` | How softly the eye follows its way in a slide (default 0.075 s; larger is softer). |
| `-lr2NoEyeWall` | The eye may go into a wall again. Without the switch it stops 15 cm short and the visible body gives way with it. |
| `-lr2NoFalls` | No poses in the air, no graded landings, no roll. |
| `-lr2NoRailMesh` | The sight rails are plain blocks again. In the editor rebuild it leaves the old blocks. |
| `-lr2NoGunRunoff` | The water and blood beads of before, on the top of the gun. |
| `-lr2KnifeLog` | With `-lr2PairParts state` and a knife case: logs `[LR2] KNIFE` (the way of the stab, wrist, shoulder, bend) and the place of hand and arm on the knife. |

Film parts of the picture run (`-lr2PresentDrive <scene> -lr2PairShots -lr2PairParts <part>`). Reports are run with `py -3 Tools/anim/<name>.py`.

| Part | What it films | Table and report |
|---|---|---|
| `legs` (`-lr2LegsEvery n`) | Starts, stops, side steps, turns, changes of direction. Run with and without `-lr2NoLegs` | `legs.tsv`, `legs_report.py new [old] [--max m/s] [--max-turn deg]` |
| `flow` (`-lr2FlowFps n`, `-lr2FlowEvery n`) | One course through all movements, stairs and a door frame | `flow.tsv`, `flow_report.py flow.tsv` |
| `slide` (with `-lr2BodyAnim`; `-lr2SlideEvery n`) | Slides out of a sprint and a double tap, down a ramp and into a wall | `slide.tsv`, `slide_report.py new/slide.tsv [old/slide.tsv]` (old: `-lr2NoSmoothSlide`) |
| `stairs` (with `-lr2BodyAnim`; `-lr2StairsMax n`, `-lr2StairsEvery n`) | Walks and sprints up and down the map's flights, then onto a low crate | `stairs.tsv`, `stairs_report.py new/stairs.tsv [old/stairs.tsv]` (old: `-lr2NoStairs`) |
| `bump` (with `-lr2BodyAnim -lr2BodyMotion`; `-lr2BumpEvery n`) | Walks and sprints into a wall, a crate, a post and a soldier | `bump.tsv`, `bump_report.py bump.tsv` |
| `falls` (with `-lr2BodyAnim -lr2BodyMotion`; `-lr2FallEvery n`, `-lr2FallFps n`, default 60) | Platforms of 0.3 to 5.2 m, jumps, the roll and its ways out, from the eye and from the side | `falls.tsv`, `falls_info.txt`, `falls_report.py <folder>/falls.tsv` |
| `-lr2FallCases a,b`, `-lr2FallViews side\|own` | With `falls`: only these cases (for example `t5_roll,t3_h520`); only one way of looking | - |
| `wall` (with `-lr2GunAtWall`; see the wall rows below) | The gun at a wall | `wall.tsv`, `wall_report.py <wall.tsv> [--old <run with -lr2NoReadyPose>]` |
| `state` (`-lr2StateCases a,b`, `-lr2StateGuns 0,2`, `-lr2StateEvery n`, `-lr2StateMovie`) | The player's gun, view and body through each change of state | `state.tsv`, `state_summary.tsv`, `state_report.py <new folder> <old folder>` (old: `-lr2NoStateFlow`) |
| `gun` (with `-lr2BodyAnim -lr2BodyMotion`) | Starts, stops, sprints, jumps, reloads and rounds with the same inputs | `gun.tsv`, `rounds.tsv`, `gun_report.py <new folder> <old folder>` |
| `melee` | The knife on F in six cases, from the side | Log lines, `melee_<case>.png` |
| `drops` (`-lr2Weapon mk18` or `ak74`) | Beads on the gun in blood and rain, then 36 pictures `drops_film_<gun>_NN` in heavy rain | Log lines |

`Tools/anim/state_log.py <match folder> [...]` measures the same changes of state in recorded matches. `Tools/anim/build_falls.py` builds the fall and roll data.

## Tuning ADS sway (Kinemation animator layers)

- Since the rig change (`B136`, `2026-11-22`), soldiers run on Kinemation's OG `FPSGenericPlayer` Generic rig (`LR2ContentBuilder.Robot.cs`) with its native `AnimatorProfile` Generic weapon profiles (`LR2ScopeBuilder.UpgradePipScopesAndGrenades` upgrades PiP scope materials to `LR2/PipScope` and binds `AA_LR2_GrenadeThrow`).
Every LR2 rifle (MK18, AK-12, AK-74N, FAL) uses Kinemation's `Assets/KinemationDemo/AnimatorProfiles/AnimatorProfile_Rifle_Humanoid` (or OG Generic profile under `B136`)
and the MK23 uses `AnimatorProfile_Pistol_Humanoid`. A layer is edited by selecting the profile and pressing **Edit Layer** next to that layer, as in Kinemation's videos. All 13 layers are there.

| What to change | Where |
|---|---|
| How much sway is left at full ADS | `SwayLayerSettings` > Curve Blending > `AimingWeight` (Mask) **Clamp Min**: 0 = none, 1 = full; LR2 default 0.22 |
| Weapon lag when turning | `SwayLayerSettings` > Aim Sway Position / Rotation Spring |
| Weapon motion when walking | `SwayLayerSettings` > Move Sway Position / Rotation Spring |
| Idle breathing on top | `AdditiveLayerSettings` |

- The builder writes its sway defaults once and marks the profile with the asset label `LR2SwayTuned`. After that, rebuilds leave
  the Sway layer alone. Removing the label restores the defaults.
- The ADS speed in `AdsLayerSettings` and the wall tuck in ADS (`CollisionLayerSettings`, 12 % at full ADS) are set per weapon at
  run time by `LR2Firearm` (from `WeaponDefinition.adsTime`), so those values are edited in code, not in the profile. The gun and the camera zoom
  both use LR2's fast-start curve (`LR2Firearm.AdsEaseOutCurve`), and Kinemation's aiming motion is replayed at 60 % size so it
  finishes within 1.5x the ADS time (`SoldierController.PlayAimingMotion`). A change is measured with `aim-audit <tag> adstime`.
- The profiles are cloned per weapon when it is equipped. New values take effect when they are changed before pressing Play, or after a weapon switch.
- `Assets/KinemationDemo` is a paid pack and is not in git, so profile edits stay on this machine.

## Graphics pins, lighting shots and replay checks (`B212`, `B213`, 12-12)

The following command-line switches apply to one run only (never saved to PlayerPrefs; `LR2GraphicsCli.cs`):

| Switch | Effect |
|---|---|
| `-lr2Quality <name or index>` | HDRP quality level by name: `Performant`, `Balanced`, `HighFidelity` (spaces optional) |
| `-lr2NoRayTracing` | DXR off whatever the setting says |
| `-lr2Sky Physical\|Hdri` | sky for this run |
| `-lr2LegacyLighting` | the pre-B213 lighting controller (no SSGI, sky untouched) |
| `-lr2LightShots` | with `-lr2AimBench -lr2BenchScene X`: the same views with the physical and the HDRI sky (toward the sun, under the sun, N/E/S/W, plus the player's view) into `<-lr2OutDir>/lightshots` |
| `-lr2NoPoses`, `-lr2PoseHz N` | do not record the pose log, or record it at N samples per second (0 = every rendered frame, at most 240; the default is 60) |
| `-lr2ReplayCheck <logs folder>` | open WATCH MATCH on the first logged match with a pose log, screenshot eye and chase view every 3 s, log the replay path, quit (`<-lr2OutDir>/replaycheck`). The line `tally:` counts every frame: recoils going round, rounds shown, and the recoil left 1.5 s after the last round. With `-lr2ReplayAt t,x,y,z[;...]` instead: a camera of its own beside each place, 16 pictures 1/20 s apart around that match time (the `B212 pose log: rifle in the hands at` lines give them) |
| `-lr2Trailer <shots.json>` | film shots of a logged match for a trailer (`World/LR2TrailerRig.cs`, research edition): the match is replayed in the picture of this build at a fixed step per frame, each shot becomes a video through ffmpeg (HDR10 with `-lr2Hdr 1`) and a sound file. Cameras: `eye` (first person with HUD), `orbit` (round one or two soldiers, picks an angle with free sight), `follow`, `point`, `path`; slow motion with `slowAt`, `slow`, `slowFor`. `"stills": true` takes three pictures per shot. Not a scripted run: every live effect is on. Add `-lr2Mute -lr2BotDebugHud 0 -popupwindow` |
| `-lr2FilmStage <film.json>` | film staged shots on an empty map for a film: real soldiers driven by given inputs, events on cue, film cameras (`World/LR2FilmStage*.cs`, research edition; see "The film stage" below). With `-lr2FilmOnly a,b`, `-lr2FilmStills`, `-lr2FilmPreview`, `-lr2FilmSubframes N` |
| `-lr2TexTry <folder>` | with the film stage: pictures of a folder in place of the textures of the same name (`T_..._BC.jpg`, `_N.jpg`, `_Mask.png`), so a surface can be judged in the game without a build. `tiles.txt` ("texture metres") sets the tile size, `mats.txt` a number, a colour or a whole set ("material @T_LR2_Gen2_Name metres") of a material (`World/LR2TextureTry.cs`, research edition) |
| `-lr2RtTest <words>` | with `-lr2ReplayCheck`: take parts of the scene out of ray tracing to find what breaks the ray traced light (`World/LR2RtTest.cs`). Meshes in ray tracing need normals and tangents as SNorm16 or floats: SNorm8 reads as zero and turns the picture black |
| `-lr2ReplayNoPoses` | replay without the pose log (the old re-simulation), for comparison |
| `-lr2NoPerfGovernor` | disable `LR2PerformanceGovernor` for this run (`B226`) |

The HLI benches pin the old rendering. `run_hli3_iteration.ps1` and `run_hli_iteration.ps1` pass `-lr2NoPoses -lr2Quality Performant -lr2NoRayTracing -lr2LegacyLighting -lr2Sky Physical` (plus `-lr2Mute` in `run_hli3_iteration.ps1`). That is exactly what the benches ran before 12-12, since this machine's saved preset pointed at Performant through the old inverted mapping, and DXR cannot run there. These switches must not change between iterations, or frame-time and bot terms stop being comparable.

Two tools run outside Unity:
- `python -I Tools/lr2p/lr2p_read.py <Pose_X.lr2p> [--ticks Ticks_X.csv] [--json out.json]` decodes a pose log and reports samples, rate, bytes per sample, compression and the root position error against the Ticks CSV. The exit code is 1 when the file is cut short, damaged, or when the Ticks belong to another match (95 % of the root distances must be under 0.05 m).
- `python -I Tools/hdri/hdri_measure.py Assets/LR2/Resources/HDRI/*.hdr` reproduces the sun direction, clamp and sky lux values in `LR2SkyCatalog.cs`.

## Recording human matches for the HLI and the Turing test

The HLI compares bots with the logged matches of a person, and the Turing test replays such a match. A match serves both when it is recorded under these conditions:

| Condition | Reason |
|---|---|
| Research edition | The Public edition updates far bots at a reduced rate while a match is recorded and has no Turing test. |
| The game is started normally, without any `-lr2` flag | The flags of scripted runs switch parts of the live game off and mark the match as scripted, and the HLI leaves scripted matches out. |
| RECORD TELEMETRY is on (row in the AI vs AI section of the lobby, on by default) | Without it, a Skirmish match leaves no log. |
| The pose log is on (setting `RecordPoses`, on by default and without a menu row) | The Turing test draws the recorded poses, and without them it has to simulate the body again from the rows of `Ticks`. |
| Single player, in Skirmish or Experiments | In a network match every PC logs its own half, with the delay of the network in it. The HLI and the Turing test leave these folders out. |
| YOUR WEAPON is MK18, YOUR SCOPE is HOLO (EOTECH) and YOUR MUZZLE is BARE MUZZLE, and the gun stays so for the whole match | In Skirmish and Experiments every bot carries the MK18 with the holographic sight and without a suppressor, so person and bot are compared with the same recoil, rate of fire and zoom. |
| No setting is changed inside a match | The HLI computes its measures over parts of a match of about 120 s, so a sensitivity or a field of view that changes inside a match would mix two conditions in one value. |
| The match is played to its end | A match that is left early is saved as unfinished, which the HLI and the Turing test pass over, and a match left in its first 20 s leaves nothing. |

The lobby starts with the AK-12 and keeps the last choice, so the weapon has to be chosen once. In the Experiments tab, every match has its own rows for the weapon and the scope, and there is a third row, YOUR MUZZLE. A match whose muzzle was never set there takes the YOUR MUZZLE of the lobby at START EXPERIMENT. A suppressor that is fitted to the primary gun or taken off it during a match also changes YOUR MUZZLE: in Skirmish the matches after it keep it, in an experiment the next match starts with its own muzzle again. The pistol does not follow YOUR MUZZLE: it starts every match with its suppressor on, for everybody who carries one.

The HLI takes new matches by itself. It reads `Data/Logs/Skirmish` and `Data/Logs/Experiments` of the play build (`H:/Unity Projects/Builds/Lead Rush 2`) and takes every match from 2026-12-21 on that has schema 7, is finished (`completed: true` and no `.part` file), is not scripted, and holds a person who fired and was alive for at least 120 s. It does not check the gun, the sight, the muzzle, the mode or `saveErrors`, so an Aim Lab match of that length is taken as well. The Turing test proposes the newest finished match in which a person fired and leaves Aim Lab out. Its page lists [further places in which the game treats a person and a bot differently](Research/TURING_REPLAY_STUDIO.md#known-cues-that-give-a-bot-or-the-person-away).

Two commands show whether a recording is usable. The first checks the files of a match, and the second prints which new matches the HLI takes and why it leaves the others out. Both only read the logs.

```powershell
py -3 Tools/validate_telemetry_schema.py "H:/Unity Projects/Builds/Lead Rush 2/Data/Logs/Skirmish/<adhoc folder>"
py -3 -c "import sys; sys.path.insert(0, 'Tools'); from hli3 import data; data.new_human_matches()"
```

## Gun surfaces (`B264`, 12-17)

Each gun has its own texture set, baked from its own mesh by `Assets/LR2/Editor/GunSurface/` (`LR2GunSurface.cs` and the `LR2Surf*.cs` files). The bake runs on the CPU in the editor and needs no other program.

| Step | What it does |
|---|---|
| Join | The two body meshes of a gun (with and without iron sights) share one set. Triangles that lie on each other get the same place in the texture. |
| Lay out | Unity unwraps the surface. `LR2SurfPack` packs the pieces again, tighter (52 to 60 % of the texture is used). |
| Measure | For every texel: the place on the gun, the nearest sharp edge, how enclosed the place is (48 rays), how near the muzzle and the ejection port are. |
| Compose | `LR2SurfLook` paints the finish of the part (paint, blued steel, phosphate, anodized aluminium, bare steel, polymer, wood, bakelite, rubber, brass) and its wear: thin bright edges where hands and gear rub, scratches, nicks, rust, oil, soil in hollows, dust on top, soot at the muzzle, the arc of the selector lever on the AKs. |
| Save | Base colour, mask (metal, occlusion, smoothness) and normal map as PNG. One `M_Surf_<gun>` material. Copies of the meshes with the new texture coordinates. The weapon prefab then points to them. |

Commands (run with the game's Unity version, `-batchmode -projectPath <project> -executeMethod ...`):

| Call | Effect |
|---|---|
| `LR2.EditorTools.LR2GunSurface.BakeBatch` | bakes every gun at 8192 px and exits |
| `-lr2Gun AK12,Mk18` | only these guns |
| `-lr2SurfSize 2048` | a smaller size, for a quick look (a full 8K bake of all guns takes about 25 minutes) |
| `-lr2SurfForce` | bakes again even when nothing changed |
| `-lr2SurfNoApply` | writes the textures only, leaves prefabs and meshes alone |
| `-lr2SurfShots -lr2ShotOut <folder> [-lr2ShotEv 11.3]` | after the bake: ten pictures of each gun in the Test Range (sides, hip, aim, receiver, magazine, close-up) |

A set is kept when its meshes, finishes, size and the baker's `Version` are what they were (`signature.txt` in the set's folder). Raise `Version` in `LR2GunSurface.cs` after a change to the look or the layout.

The soldiers' uniforms (B287) have their own call: `LR2.EditorTools.LR2ContentBuilder.BuildUniformsBatch` draws both uniforms at 8192 px, makes the fabric detail map (`T_FabricDetail.png`) and rewrites the uniform and face mask materials in place, then exits. The soldier prefabs stay as they are. Since `B219` the same call also draws the wear on both uniforms and both face masks (dust, mud, rubbing, grime, sun fading, soot, dried blood; placed from the body mesh drawn into its own texture) and writes a mask map for each (`T_<name>_Mask.png`); the log lists `[LR2] B219` lines with the bake and the mean amounts.

Sizes: a body gets 8192 px unless 4096 px already gives 0.14 mm per texel (the pistol). Attachments get the same fineness (256 to 4096 px), half of it when they sit far in front (suppressors). The textures are flagged for mipmap streaming; `LR2TextureStreaming` (runtime) switches streaming on and sets its budget.

`Assets/LR2/Generated/GunSurface/` is not in git: the textures are large and the meshes derive from a paid pack. The bake rebuilds all of it. Finishes are chosen from the names of the materials a part had before (`FinishOf`), which is why `finishes.txt` in each set remembers them.

Edge wear is uneven on purpose (user 12-17: "the edge lines look too perfect"). `LR2SurfLook.Story` gives each stretch of edge a story: left alone, rubbed shiny, worn to metal in dashes, or knocked about with bites out of the coat. To change the shares, change the three thresholds next to the call (`rubbed`, `through`, `rough`).

Two tools help with the look and with faults:

| Tool | Use |
|---|---|
| `Tools/GunSurfacePreview/` (`dotnet build -c Release`, then `show.py <out.png> <tag>`) | Renders the look code on a flat plate with many edges for four finishes in 3 seconds. It compiles `LR2SurfLook.cs` and `LR2SurfNoise.cs` with stand-ins for `Vector3` and `Mathf`. Tune there, then bake. `edge.exe stats` prints how the story and break-up fields are spread |
| `Tools/mesh_tangents.py <mesh .asset>` | Reads normals and tangents out of a mesh asset saved as text and counts zero, mirrored and opposite ones, per submesh. A zero tangent makes a surface black under ray tracing |

Never use `Vector3.normalized` or `Normalize()` in the baker: both return zero for a vector shorter than 1e-5, and sums or cross products of small triangles (square metres) are shorter. Use `LR2SurfNoise.Unit`.

## Thunderstorm (B281) and gun smoke (B280): flags

| Flag | What it does |
|---|---|
| `-lr2NoStormFx` | No flashes in the clouds, no bolts, no new thunder. The dim storm light stays. |
| `-lr2SoftStorm` (or the stored setting `lr2.softStorm` = 1) | One soft pulse per flash at half strength, fewer flashes. For players who are sensitive to flicker. |
| `-lr2StormSun <n>` | Share of the sun at the full weight of the storm (default 0.06). |
| `-lr2StormEv <n>` | Stops taken off the exposure at full weight (default 1.9). |
| `-lr2StormSkyEv <n>`, `-lr2StormSkyMul <n>` | Sky under the storm: stops off its exposure (default 0) and a factor on the HDRI sky (default 6). |
| `-lr2StormBounce <n>` | Share of the bounced light at full weight (default 0.4). |
| `-lr2StormCloudSun <n>`, `-lr2StormCloudSky <n>` | What the cloud deck takes from the sun and from the sky (defaults 1 and 1). `-lr2StormDeckDensity` (0.25) and `-lr2StormDeckShape` (0) change the deck itself. |
| `-lr2StormGlow <n>`, `-lr2StormBolt <n>`, `-lr2StormLight <n>` | Strength of the cloud flashes, of the drawn bolt and of the bolt's lamp (default 1 each). |
| `-lr2NoGunSmoke` | No gun smoke. |
| `-lr2SmokeAlpha <n>`, `-lr2SmokeSize <n>` | Opacity and size of the gun smoke (default 1 each). |
| `-lr2SmokeSpeed <n>` | Speed of the gun smoke puffs (default 1). |
| `-lr2PairBare` | Picture run (`-lr2PairShots`), part `fire`: takes the suppressor off the gun first, to see the side puffs of a bare muzzle (B280). |
| `-lr2PairBurst <n>` | Picture run, part `fire`: n/3 frames in a row standing still (`idle_000.png`, ...), then n frames while firing (`burst_000.png`, ...; the trigger is let go for the last third), at 60 frames per second of game time. To judge how smoke moves and whether cloth flickers, which one picture cannot show (B280, B287). |
| `-lr2PairParts reload` (with `-lr2HudMotion`) | `B271`: picture run part that fires the magazine dry, reloads, then fires five rounds and reloads again. Each frame, after the HUD has drawn, it logs `[LR2] PAIR HUD <tag> <time> <number shown> <brightness> <y offset px> <reload progress> <magazine>/<reserve>`. The HUD is not in the pictures, so the log is the check. |

`LR2RunFlags.Number(flag, fallback)` reads the number after a flag. In the game, F7 calls the thunderstorm in and sends it away again (not in automated runs).

The picture run takes three storm pictures: `storm_view` (the dim light, with the flashes held off), `storm_flash` (a flash in the clouds, held at its peak) and `storm_strike` (a bolt, held at its peak). Its log says how many flashes and bolts there were and where the bolt landed, and how many smoke particles the gun sent and had in the air.

## Handheld menu camera (`B282`, 12-17)

| Start option | Effect |
|---|---|
| `-lr2NoHandheld` | The menu camera of before (on rails). |
| `-lr2Handheld <n>` | Strength of the handheld motion (default 1.3). |
| `-lr2PairParts film` | In the menu picture run (`-lr2PresentDrive LR2_MainMenu -lr2PairShots`): saves every second frame as `film_###.png` and the camera pose of every frame as `film.tsv`. `-lr2FilmFrames <n>` sets how many pictures. |

## One project (12-17)

There is one Unity project: the repository root, on Unity 7000.0.0b2 with HDRP (beta 1 until 12-27). The copies `_Local/LR2_Unity7` (the user's try of the beta) and `_Local/LR2_Work` (work copy of 12-16 and 12-17) were merged into it and removed. The URP port is the git branch `urp-port`. Experiments go on git branches, not into new folders.

## Lamps and pipe insides (`B284`, `B285`, 12-17)

| Flag or entry | What it does |
|---|---|
| `-lr2NoLamps` | Switches the lamps of `B285` off (the objects under `PracticalLamps`), for a comparison with and without |
| `-lr2Look` | In an automated run the lamps stay off unless this flag is given, so a bot bench run draws what it did before |
| `-lr2Dark 0..1` | Weight of the dark cloud deck of `B286` on any map (Foundry and Deadsector have 1 by themselves; 0 switches it off there). Needs the new look (`-lr2Look` in an automated run) |
| `-lr2DarkAt 0..1` | Pins the place in the match the weather is drawn for: 0 start, 0.5 storm, 1 end. For pictures |
| `-lr2DarkSun`, `-lr2DarkSky`, `-lr2DarkEv`, `-lr2DarkKelvin` | The four numbers of the deck (sun share 0.05, sky share 0.07, exposure stops down 1.55, sun colour 5600 K), for tuning |
| `-lr2SunWarmKelvin`, `-lr2GoldWarm`, `-lr2DarkWarm` | Colour of the sun while the deck is thin (3900 K), and how far the white balance goes to the warm side while it is thin (4) and at full deck (6) |
| `-lr2PairBreak "x,y,z,yaw,pitch"` with `-lr2PairParts break` | Picture run: the lamp nearest to the middle of the view is hit twice (shot out, then shot down), pictures `break_0` to `break_4` |
| `-lr2PairParts dying` with `-lr2DeathVision` | Picture run: the own soldier is killed, pictures `dying_0` to `dying_5` over 2.2 s, with fall, view strength and eye height in the log. Last part of a run |
| `-lr2NoGrenadeCam` | `B332`: no grenade cam in the killcam (a kill by a frag replays in the killer view as before). The log line `[LR2] Grenade cam: ...` gives the throw time and the points of the path; `Frag exploded at ...` gives the blast cost in ms. |
| `-lr2NoKillcamReady` | The copies of the soldiers for the killcam are made in the first frame of the replay, as until 12-25, instead of one by one between death and replay. The old way stops the picture for 60 to 180 ms, the new one starts in 6 to 8 ms. The log line `[LR2] Killcam frames: ...` ends with the numbers: copies made ahead, copies made at the start, longest share of a frame. |
| `-lr2BotKnife <metres>` | Research edition, for checks: bots press F at a visible enemy this near, every 2.5 s, so that the quick knife stands in logs, replays and killcams. With `-lr2PairParts killcam` the soldier of the test kills with the knife from 1.7 m (any number after the switch) and ten pictures show the stab. |
| `-lr2MemCensus` | With `-lr2ExpRun`: after each match the log gets what the game holds in memory, by kind, and which names have grown since the first match on that map (`Core/LR2MemoryCensus.cs`). Run it in a window: `-batchmode` has no ray tracing and no live effects |
| `-lr2MemSizes` | With `-lr2MemCensus`: after each match also `probe_match_<n>.tsv` (every texture, mesh and sound by name with its size worked out from its shape) and `HEAP` lines: process memory and the script heap as it is, after a collection and after an aggressive one. |
| `-lr2NoDlssKeep` | The old way of HDRP: every new camera makes its own DLSS instance, and about 40 MB of the graphics card stay behind for each (`Core/LR2DlssKeeper.cs`, `B413`). Only to compare |
| `-lr2MemKeep`, `-lr2MemLeave`, `-lr2MemStrip` | With `-lr2MemCensus`, to find what piles up from match to match: keep all objects of a kind (`Shader,Mesh`); leave the map in another way (`off`, `destroy`, `empty`); take scripts of the map off by name (`Weather+Detail`, or `=MatchManager+Map` to keep only those) |
| `-lr2RtLeak <ways>` | Research edition, controlled memory tests (`World/LR2RtLeakTest.cs`): meshes, materials or cameras made and destroyed again and again in a match or in the bare map (`mapstaydlss` shows the DLSS growth in a minute). Start without `-lr2ExpRun` for the ways that begin with `map` |
| `-lr2DeathCamOld`, `-lr2DyingTime <s>` | `B272`: the old death camera from outside; extra time before the replay of the kill (0.7 s) |
| `-lr2GpuProbe` (development build) with `-lr2GpuProbeAt <s>`, `-lr2GpuProbeFrames <n>` | `B258`/`B283`: graphics card time of every HDRP pass (`gpu_passes.txt`) and processor time of every main thread marker (`cpu_markers.txt`), from second 14 for 240 frames, in `-lr2OutDir` |
| `-lr2SpikeFrames <n>`, `-lr2SpikeMs <ms>` | `B283`: with `-lr2GpuProbe`, watches `n` frames (default 120) and writes the ten largest markers of every frame whose main thread took longer than `ms` (default 20) to `spikes.txt` |
| `-lr2RtNear <n>`, `-lr2RtCount` | Small things leave the ray traced scene with distance (`Core/LR2RtNear.cs`): crates at 20 times their own length, rubble at 9, ground plants at 8; full trees, buildings and soldiers stay, small fittings of other soldiers' guns and ejected cases are never in it. 0 switches it off, another number scales the distances. `-lr2RtCount` writes after 16 s what is in the scene, by kind (`RTCOUNT`): every part costs a record in each of six passes a frame |
| `-lr2NoRtMerge`, `-lr2RtMergeAt <s>`, `-lr2RtMergeLog` | Still things near each other are baked into one mesh per 25 m cell for ray tracing only (`Core/LR2RtMerge.cs`, B415): the twin is on layer 29, which no camera draws, and its originals are drawn as before but leave the ray traced scene. What breaks, moves, hides or gets a property block leaves its twin, which is baked again without it. `-lr2NoRtMerge` switches it off; `-lr2RtMergeAt` sets the second of the map at which the baking starts (6); `-lr2RtMergeLog` writes 8 s after it what is still one part each and why (`RTMERGE LEFT`). Meshes with Mesh LODs are baked at the finest level and drawn at it while in a twin (`-lr2RtMergeNoLods` leaves them out instead); `-lr2RtMergeShow` draws the twins in place of the originals, to see what was baked |
| `-lr2RtCull frustum\|none\|sphere:M\|solid:DEG`, `-lr2RtShadowCull 0\|1` | `B283`, to measure: which objects HDRP puts into the ray tracing scene (all in the widened view, the default; all; all within `M` metres; only objects that look at least `DEG` degrees wide from the camera), and HDRP's widened shadow culling of lamps for ray tracing. `gpu_passes.txt` counts the objects |
| `-lr2ProbeShot <s,s,...>` | `B283`: pictures `shot_0.png`, `shot_1.png`, ... at those seconds after the match started, in `-lr2OutDir` (for example the bot HUD of a bench run with `-lr2BotDebugHud 1`) |
| `-lr2DlssPreset K\|L\|M\|J\|F\|default` | `B283`: NVIDIA's DLSS model for this run, for all quality modes (also a number, 0 to 13). The pipeline asset in the project does not change. Presets L and M are the second transformer: sharper, slower, meant for RTX 40 and up. |
| `-lr2Streak` / `-lr2NoStreak` | `B278`: the lens streak (after keijiro's Kino) in a scripted run / off in any run. In normal play the setting LENS STREAK on the graphics tab decides (default on). |
| `-lr2StreakOnly` | `B278`: with `-lr2Streak`, the picture shows the streak alone, four times as bright, so its shape and size can be judged without the scene. Never for normal play. |
| `-lr2StreakThreshold <v>` / `-lr2StreakStrength <v>` | `B278`: brightness above which a light gets a streak (default 2.2) and how strong the streak is (default 0.16), for tuning runs. |
| `-lr2StreakAB` | `B278`: picture run: at each picture the clock is stopped and a second copy `<name>_nostreak.png` is saved with the streak off, so the two can be compared frame for frame. |
| `-lr2PairParts flinch` (with `-lr2BodyMotion`) | `B275`: six hits on the own soldier from mirrored sides (shoulders, chest, head), with the shield dropped for each. Logs the view's yaw and pitch peak per hit, a still baseline without a hit, the gun against the view and the health taken. The soldier is healed after. |
| `-lr2PairParts drop` | `B273`: logs `[LR2] PAIR DROP` per gun: muzzle speed, zero distance and the bullet's height against the aim line at 25, 60, 100 and 150 m. |
| `-lr2PairParts track` | `B274`: fires bursts from the hip and aimed with the clock at 144 frames a second, then logs `[LR2] PAIR TRACK`: how many view frames the killcam keeps per second and how far the old 60-a-second replay would have missed the real view and gun (largest and mean angle). |
| `-lr2PairParts killcam` | `B274`: a hostile bot is put 4 to 9 m in front of the player, waits 2.5 s, then kills the player. Pictures `killcam_k0` to `killcam_k5` of the replay, with replay time and whether the fast view track was used in the log. Last part of a run. |
| `-lr2PairParts nadecam` | A hostile bot 4 to 9 m ahead throws a frag at the badly hurt player; pictures `nade_0` to `nade_7` of the grenade cam from 1.6 s before the kill to 0.7 s after it (`[LR2] PAIR NADECAM`). Last part of a run; `-lr2DarkAt 0.5` with `-lr2Look` takes it in the storm. |
| `-lr2PairParts rails` with `-lr2BentMetal` | Picture run on Foundry and Saltworks: a deck rail, a stair rail and the quay rail after 0, 1, 3, 6 and 12 rounds (`rails_deck_03_close` and so on, also `back` and `6m`), then a grenade at 2 m and one near (`rails_blast_`). |
| `-lr2NoViewTrack` | `B274`: the killcam replays the killer's view and gun from the 60-a-second snapshots only, as before the view track. For comparisons. |
| `-lr2StreakAreaCut <0..1>` | `B278`: how much of the mean brightness of a ring around each pixel is taken off before the streak threshold (default 0.9). Keeps streaks on small lights and off large bright areas; 0 is the old behaviour. |
| `-lr2PairParts heat` with `-lr2PairTaps <n>` | `B270`: per gun, aimed single taps (3 frames fire, 21 off; default 10 taps), logging `[LR2] PAIR HEAT <gun> round N: fired, glow, heat waves`. Pictures `heat_barrel` (aimed) and `heat_barrel_hip`. |
| `-lr2PairParts storm` (with `-lr2Look`) | `B281`/`B289`: the storm at full weight, cloud flashes and a bolt; then a ground strike 30 m ahead (`StrikeAt`), pictures `strike_close_0` to `strike_close_2` and the log line `[LR2] PAIR SHOTS strike close:` with distance, clip, pitch, delay, volume, cut-off and the wall echoes. |
| `-lr2PairParts dark` (with `-lr2Look -lr2SoldierRim`) | User 12-22: how far a soldier stands off the background in the dark. In the darkest weather of the map he stands in the shade at 10, 20, 40 and 50 to 70 m (two places each) and once before a wall in the light, in both uniforms; each picture is taken with and without the light of `LR2SoldierRim` in the same frozen moment (`dark_20m_1_allied_with`, `_without`). For each pair the log gives the share of his outline that differs from the background beside it by half or more ("edge"), the RMS and the Weber contrast against what is round him, and how far the rest of the two pictures differs (0 to about 0.1 of 255). `dark.tsv` has all numbers. The weather stays dark for the parts after it, so `dark,killcam` shows the replay in the dark. The numbers are measured by `LR2ContrastProbe`. The part takes three to four minutes, so the run needs `-lr2Duration 600`. |
| `-lr2GunPull <0..2>` | `B290`: size of what the gun does in the hands at a shot (jump back, up, to a side, its turns and the slow push), for every gun. Default 0.8; 1 is the size until 12-18. Seen only: the aim's climb and drift and the bullets do not read it. |
| `-lr2Skew`, `-lr2NoSkew`, `-lr2SkewSize <0..8>` | `B290`: the rolling shutter of the body camera (`LR2ShutterSkew`). On in live play, off in scripted runs unless `-lr2Skew`; `-lr2NoSkew` switches it off everywhere; `-lr2SkewSize 3` draws it three times as large to look at it. |
| `-lr2PairParts skew` (with `-lr2Skew`) | `B290`: pictures `skew_still`, `skew_turn_0` to `skew_turn_2` (turns of 180, -180 and 420 degrees a second) and `skew_shake`, with the log lines `[LR2] PAIR SHOTS skew in a turn of ...` (lean, squash and bend in degrees between the top and the bottom row). |
| `-lr2StartSuppressed`, `-lr2BareMuzzle` | `B291`: live play starts every gun but the pistol with the bare muzzle (flash and side smoke are seen). `-lr2StartSuppressed` gives the old start with the suppressor fitted; `-lr2BareMuzzle` turns the start of live play on in automated runs, which keep the old start otherwise (`HOST A FAIR GAME` and `+ BOT AS A CLIENT` pass it to the programs they start; a server started by hand needs it by hand). |
| `-lr2PistolBare` | User 12-22: the pistol starts with its suppressor on, for everybody who carries it (`LR2Firearm.SidearmStartsSuppressed`). With this flag it starts bare, as until 12-22; an automated run needs `-lr2BareMuzzle` too. |
| `-lr2StormFlashEv <0..5>` | `B289`: stops of exposure a lightning strike close by adds to the whole view at its return stroke. Default 2.6; 0 turns the flash in the view off (the bolt and its light stay). |
| `-lr2GSync 0\|1` | `B388`: pins G-Sync for this run (`LR2GSync`; the switch G-SYNC on the display page, on where the driver offers it). On: no frame generation, no frame warp, no limit; the log says after 8 s what the driver reports. Scripted runs have it off without the flag. |
| `-lr2HitchLog [ms]` | `B290`: logs every frame longer than the given time (default 18 ms) with what happened in it (`[LR2] HITCH frame N: ...`) and a summary every 10 s. Each line also says how long the main thread really worked in that frame, how much of the processor other programs used, how long every step of the frame took (steps from 1 ms), and which listener of a death took more than 0.4 ms. |
| `-lr2JitNames` (with `-lr2HitchLog`) | Names the methods that were compiled in a long frame, the classes with the most first (`LR2JitNames`). It costs time itself: only for finding a cause. |
| `-lr2SpectatorOverMap` | While spectating, the name card, the bench table, the key bar and the bot detail panels are hidden as long as the full map is open. This switch leaves them over the map, as before 12-26. |
| `-lr2QaBot -lr2Scene LR2_Saltworks -lr2QaShort -lr2BodyAnim -lr2GunAtWall -lr2Chat` (with `-lr2OutDir`) | Three short checks and then quits, about half a minute: CHAT TONE pressed round on the GAMEPLAY tab (value, saved value, text, the bots' chat); grenade and knife presses on a server's copy of a soldier, through the server's own command path (in the frame a heavy landing ends, and with a reload, weapon key or trigger pull behind them in the same server frame); and the gun at a close wall, head on, at a slant and crouched (muzzle not through the face, gun not behind the eye), with `wall_*.png`. Known-bad case in the game: add `-lr2OldWallTuck` or leave out `-lr2GunAtWall`, the muzzle then stands about 0.28 m past the wall. The last two also run in the full Saltworks QA run when those switches are given. |
| `-lr2QaBot -lr2Scene LR2_Saltworks -lr2Look -lr2QaFrames` (with `-lr2OutDir`, `-lr2BlastV2 -lr2WeaponFxV2` for the effects of live play) | `B296`/`B254`: frame time of one view for 10 s each: quiet, 260 bullet hits, grenades twice a second with their marks, grenades alone, then facing the nearest wall quiet and with its marks. Writes `FRAMES` lines (median, mean of the slowest 1 %, `marksOn` = marks standing, at most 180) and a picture of each state. Needs the graphics card to itself. |
| `-lr2QaBot -lr2Scene <map> -lr2QaFirsts` (with `-lr2HitchLog 32`; `-lr2QaShots` for pictures) | First use: a grenade, a drum, a grenade at a wall and every gun, each twice. Writes `FIRST` lines with the three slowest frames of each step; the hitch log says what stood in a slow frame. Needs the graphics card to itself. Add `-lr2Breach -lr2ScorchV2` and the other switches of live play, or parts of a blast stay off. `-lr2NoBlastWarm` leaves the making of the blast parts to the first blast. |
| `-lr2OldDrone` (Research) | The seeker drone as the plain ball it was, in place of the built body (`OrbDroneLook`, `OrbDroneShape`). |
| `-lr2NoDecalEdges` | The map's own leak, rust and crack decals keep their masks as shipped; without it copies of those masks get torn borders at map load, so that no patch ends in a straight cut (`LR2Places.DecalEdges`). |
| `-lr2PairParts drone` | Picture run part: the seeker drone at 1.5 m from all sides, at 4 and 12 m, and the range target (`drone_day_*`). |
| `-lr2PoseCheck -lr2AimTest -lr2Scene LR2_Saltworks` | Bot shooting test in a built game (Research): one hostile bot with its full AI fires at the player from 15 m, 12 s standing and 12 s strafing; `report.txt` and `bot_aim_shots.csv` give hits and where the misses passed. Repaired 12-26 (`D76`: it looked for the player at a fixed spot that is built over now, and only ran from the editor). |
| `-lr2SbsPictures` (with `-lr2OutDir`) | Side by side view: saves a picture of the clip, the question, the picked side, the answer and the results as `sbspictures/<pair>_<what>.png`. |
| `-lr2SbsCheck <folder>` (with `-lr2OutDir`, `-lr2Hdr 0` for pictures; `-lr2SbsPairs 1-4`, `-lr2SbsSeconds 15`, `-lr2SbsStart 42`, `-lr2SbsShots 0.3,1`) | Side by side view checked by itself: plays pairs of the recorded matches under the folder in the real view, compares both halves with the log and writes `sbscheck/sbscheck_*.txt`, `.csv` and two pictures of each pair; keyboard and mouse do nothing. `drawn:` lines say whether ray tracing was on, the window, main thread, render thread and graphics card ms of a frame and the graphics memory. `-lr2SbsStart`: every piece begins at this time of its log; `-lr2SbsShots`: more pictures, so many seconds into the clip (below 2). Exit code 0 well, 1 a fault. |
| `-lr2SbsRayTracing` | Side by side view with ray tracing, if the setting has it. Without the switch both halves are drawn without it, from the load of the study until the main menu loads (two ray traced views: 8 frames a second on Saltworks on an RTX 3080, the render thread; without it 50 to 80). The replay in one picture is as before. |
| `-lr2WholeGunDrop` | `B290`: a dead soldier's gun is dropped as a copy of the whole gun with all its scripts, as until 12-22, to compare the cost with the light copy. |
| `-lr2NoFontWarmup` | `B290`: leaves out the drawing of all letters and digits of the three game fonts at the start (about 20 ms, once). Without it the first new letter in a match costs a long frame. |
| `-lr2NoJitWarmup` | `B290`: the scripts are not compiled ahead on a thread of low priority while the start screen and the menu are up (`LR2JitWarmup`). `-lr2HitchLog` shows how long the main thread compiled in each long frame. |
| `py -3 Tools/precompile_player.py <build folder>` | `B290`: compiles the script libraries of a finished build ahead of time with Microsoft's crossgen2 (machine code beside the IL), so that a method costs nothing at its first call. `--check` counts the libraries that hold machine code, `--undo` puts the plain ones back; they are kept beside the build in `<build folder>_plain`. Needs the package of the player's .NET version in `_Local/crossgen2_pkg/pkg.nupkg` (public on NuGet: `microsoft.netcore.app.crossgen2.win-x64`). Tried in the running game 12-26 (a copy of V80, two 30 s matches twice, `-lr2HitchLog 33`): all 247 libraries load, no errors, compiling takes 0.3 s instead of 1.6 s (0.15 s instead of 1.0 s of it in long frames); the number of long frames and the slowest frame did not change beyond the spread between runs. The libraries grow from 48 to 120 MB. Worth a step on a release build; run it on the finished copy, never on hard-linked originals with `--undo`. |
| `-lr2ContactShadows`, `-lr2NoContactShadows` | `B220`: short shadows where things touch the ground, for the sun without ray traced shadows. On in live play from the Balanced quality up; `-lr2ContactShadows` in scripted runs. |
| `-lr2SoldierRim [0..4]`, `-lr2NoSoldierRim` | User 12-22 ("during dark times, the players are hard to see"): in the dark, two weak lights stand behind every other soldier, left and right above his shoulders, in the colour of the sun (`LR2SoldierRim`). They touch nothing but soldiers and are set from the camera's own exposure, so that his edge stands off a dark background and he still looks like a soldier in the shade. By day, and while what is behind him is light, they are off. The scene, bots, hits and the match log do not change. On in live play; automated runs need `-lr2SoldierRim`. A number after it scales the light (default 1); `-lr2NoSoldierRim` switches it off. Meta has the switches `LR2SoldierRim.Enabled` and `LR2SoldierRim.Strength`. |
| `-lr2NoSoldierLook`, `-lr2SoldierTry <folder>` | Soldier look (`LR2SoldierLook`, `LR2SoldierBlood`): uniforms and masks give no light of their own (only a trace on the other soldiers in the darkest weather, `-lr2SoldierFill <value>`, default 0.036), own arms none, the menu hero keeps the skull mask, hit and fallen men carry blood where the round went in (a thin decal on the skin, only on other soldiers' rendering layer 9 once the builder has turned decal layers on; none on the local player) (`-lr2SoldierWoundLog` lists them), and the weave of the uniforms is drawn with larger, stronger squares than the material holds, the men are taken off the default decal layer (ground marks do not print on their boots), and the faces vary (skull print on 40 %, plain balaclava 35 %, wrapped scarf 25 %, by name). `-lr2NoSoldierLook` keeps the old glow and one mask (on the builder it also paints the old pictures). `-lr2SoldierTry` (research) puts the pictures of a folder into the soldiers without a build. The pictures are drawn from the SWAT model by `py -3 Tools/uniforms/gen_uniforms.py --model Assets/KinemationDemo/Meshes/Character/MixamoSwat --out <folder> [--size 4096] [--only body\|head]`; the content builder runs it (8192) and stops with an error if it fails |
| `-lr2SoldierRimAds [1..4]`, `-lr2SightNight [1..4]`, `-lr2SightContrast [0..1]`, `-lr2NoAimExposure`, `-lr2SoldierRimOverSun <n>` | User 12-22 ("keep the soldier already lit. Raise it even higher on ads", "just make the scene a bit brighter through the lens"): in the dark the light on the soldiers is that many times higher while seen through the raised sight (1.25), and the raised glass of a red dot or holographic sight lets through that many times the light (2.2, `LR2SightMirror`); the third is the lid on the soldiers' light as a multiple of the sun (13). 1 switches the first two off. `-lr2SightContrast` is the contrast added to the view through the raised glass (0.25, 0 = off). While aiming the brightness of the rest of the picture is held (`LR2AimExposure`); `-lr2NoAimExposure` lets it change again. By day all of it is off. With `-lr2ScopeView` the picture part `dark` also takes `day_sight_*` and `dark_sight_*`, the view through the raised glass without and with it: by day both must be the same. |
| `-lr2SightGlint`, `-lr2SightFilm <x>` | the glass of the holo sights (`LR2SightMirror`): the first brings back the lit mirror layer, off since 12-25 because at the hip it laid the whole sky over the glass as a white card; the second scales the blue and violet coating (default 0.75) |
| `-lr2CompareAB <parts>` | What single parts of the picture cost, also in a release build. `all`, or a list with commas: `contact`, `haze`, `dustsim`, `site`, `runoff`, `shafts`, `lensrain`, `soldierrim`, `look`, `volumetrics`, `ssr`, `ao`, `gi`, `decals`, `distortion`, `halfsize`, `bloom`, `blur`, `dof`, `shadows`, `detail`. Two more are asked for by name only: `detaillod` (switched off means all detail at its finest level, so its number is what the levels save, below zero) and `stress` (with `-lr2DetailStress`). During a match one part after the other goes away for a third of a second and comes back for as long; every 20 s the log lists how much longer the frame and the graphics card took with it, with the standard error (`COMPARE what each part adds`). `all` needs about four minutes of match for 20 pairs per part. A part that is switched off in the run shows about 0. The contact shadows are on in this run; they need the Balanced quality or higher and no ray traced sun shadows. |
| `-lr2WallPaths`, `-lr2NoWallPaths` | `B329`: bots walk through holes in building walls that are low, wide and high enough for a standing soldier. On in live play; automated runs need `-lr2WallPaths` together with `-lr2Breach -lr2Collapse`. The log names every way (`way through`) and the first 20 bots that used one (`walked through the hole`). |
| `-lr2FloorBrass`, `-lr2NoFloorBrass` | `B290`: fired cases stay on the floor, up to 200 per kind of case, in one mesh per kind (`LR2FloorBrass`). On in live play; automated runs need `-lr2FloorBrass`. |
| `-lr2Litter`, `-lr2NoLitter` | `B290`: loose paper and dry leaves on the ground, up to 210 per map, moved by the wind, by soldiers who run past, by shots close over the ground and by blasts (`LR2Litter`). On in live play; automated runs need `-lr2Litter`. Picture part `litter`. |
| `-lr2LivingFall`, `-lr2NoLivingFall` | `B290`: a dying soldier's limbs keep the speed they had, and the muscles let go over about half a second (`SoldierRagdoll.Fall.cs`). Looks only. On in live play; automated runs need `-lr2LivingFall`. The picture part `fall` (`-lr2PairParts fall`) films five deaths without and with it. |
| `-lr2OldFx`, or one of `-lr2OldHoles`, `-lr2OldBlood`, `-lr2OldBurst`, `-lr2OldDamage`, `-lr2OldFire`, `-lr2OldStepDust`, `-lr2OldRings` | Effects realism pass of 12-26 (`FX/LR2RealFx`), on by default in play; each switch brings back the earlier look for a before and after. Holes: bullet damage of true size. Blood: a short dark burst of fine mist and drops (small for a hit within 1.2 m of the eye), splatter stains, a pool that grows under a body that lies still. Burst: grenade as dirt and dust with a short ragged flash, star mark and grit, fuel fire with hot core and soot. Also hardly any step dust on paving, small faint rain rings (standing water only needs the full build). |
| `-lr2NewGunFx`, or one of `-lr2ShortTracers`, `-lr2NewFlash`, `-lr2NewHitDust`, `-lr2NewBrass` | The gunfire looks of 12-26, off since 12-27 (the owner: "The tracers and stuff was better before"). The normal look is again the long glowing streak of B350 with its thin smoke, also behind the killcam's copper round, with the muzzle flash, hit dust, sparks and brass of before 12-26. Short tracers: by day a dash of a fifth of the length, in the dark at most 5 m, no smoke, a short shimmer behind the killcam's round. Flash: a hot core that lights more in the dark. Hit dust: a denser first puff. Brass: tarnished, thrown harder. |
| `-lr2NoSightTracers` | Own tracers seen down the sight as before V87. Since V87 a round fired down the sight of the eye that looks (the player, or the soldier watched in first person) keeps its near stretch lit for 0.12 s whatever the distance, so a line runs from the bottom of the glass up to the mark (the owner: "make sure tracers are visible from ADS"). At 5 m it was seen for one frame before. Hip fire and everybody else's rounds are unchanged; so are the bullet, its speed and what it hits. |
| `-lr2SparseTracers` | Off unless asked: by day only one round in four of a shooter is drawn bright. |
| `-lr2OldBurst` (round 3, 12-26) | Also: `-lr2OldBurst` gives the grenade's earlier flash light (4.8 million lumen at 0.8 m; now 1.8 million at 2.4 m, so near concrete keeps its grain). |
| `-lr2OldDamage` | Turns off the wall dirt on the damage the maps were built with and on fresh holes (`FX/LR2WallDamageLook`): prebuilt spall patches stay one pale patch instead of five small holes. On by default it also tints the big rebar breaks (`WallBreak`); since 12-26 their picture is large broken pieces with cut bars (`Tools/gen_bullet_holes.py`, needs the full build) and the tint is light. The new picture has no off switch while the game runs; merge the tint together with the textures. |
| `-lr2OldFire` | Drum fire as before: flames drawn over all smoke, tall flame standing on the rim, no rim licks. On by default (12-26, round 3) the drum also has a burnt-open top with glowing embers, a third flame layer, tongues that tear off and thinner smoke that starts above the flame; this switch removes all of these. |
| `-lr2NoRealFall` | Deaths as before 12-26. The realism pass: a rifle round pushes with at most 24 Ns (11 on the head), shared between the spot and the trunk, the knees fold, he goes down back, forward, sideways or turning, no part runs away from the hips and the dropped gun falls beside him (`SoldierRagdoll.Fall.cs`). Blasts throw as before. Looks only. On wherever the living fall is on. |
| `-lr2NoBodyLife` | Turns off the drawn-only life of the other soldiers (`Characters/LR2BodyLife.cs`): low ready and the rifle across the chest at a sprint, straighter knees, breathing, weight shifts, glances, own stance, inertia of the gun, answer to hits, cheek to the sight, throw and knife. Hit boxes, muzzle, eye and aim are the same with and without it. It reads only what a human and a bot share (sights, fire, health, gunfire nearby), holds its pose in the pause and on the frames a far bot is skipped, and poses the man seen through his own eyes unseen for the pose log, so replays do not tell the human from the bots. On in live play and with `-lr2BodyMotion`. |
| `-lr2NoKnifeRecover` | Turns off the drawn-only way back after the quick knife (`LR2BodyLife`): from 0.22 s into the stab the other soldiers are drawn with their rifle in the old hold again (a picture of the rifle until play has it in hand), instead of arms held out empty until the gun is raised. Timing, the gun in play and the own view are unchanged. |
| `-lr2NoViewKeep` | Turns off the hold at the edge of the own view (`LR2BodyLife`): on the way into a slide the drawn arms and rifle are moved back and up as far as they would leave the picture (first person only). Aim, muzzle and timing as play reads them are unchanged; with `-lr2BodyTrace` a line `view_keep` shows the grip before and after. |
| `-lr2NoReloadHold` | Turns off the drawn-only hold of a reload seen from outside (`LR2BodyLife`): the clip has the rifle upright before the face; drawn it is at the chest, about 16 degrees up, turned a little with the magazine toward the face, elbows in, hands and magazine on the gun as before. |
| `-lr2NoKnifeRaise` | Turns off the rifle coming back up in the own view after the quick knife (`LR2BodyLife`, drawn only): from the moment play has the gun again the rifle with both hands on it, as he held it, is drawn rising from under the picture, canted, and goes over into play's own gun in the last 30% of the way to the moment it can fire (`equipTime`); before, nothing was in the picture for about 0.3 s. Own setting: `-lr2NoKnifeRecover` leaves it on, `-lr2NoGestures` turns it off too. `-lr2BodyTrace` writes `view_raise` lines (play's place and the drawn place). |
| `-lr2NoRegrip` | Turns off the support hand settling its grip after a burst of 4 rounds or more (`LR2BodyLife`, drawn only, `B60` 2.5): 0.16 s after the last round the hand lets the handguard go by about 3 cm and takes it again within 0.6 s; never on taps, gone at once while aiming. `-lr2NoGestures` turns it off too. |
| `-lr2NoClimbBody` | Turns off the drawn climb over an edge (`LR2BodyLife`): without it the whole-body jump clip alone. With it the trunk goes over the edge (edges from 0.7 m the left hand plants on it, only when the arm reaches: on the 1.04 m barrier it never does and the hand stays on the rifle), the legs swing past on the gun's side, and the landing ends in a step; in the own view the rifle drops to the right. `-lr2NoGestures` turns it off too. Play's path and time are the game's. |
| `-lr2NoWetCloth` | Turns off wet cloth (`LR2ClothWind`): rain soaks the cloth in about 20 s of full rain, it dries in two or three minutes; wet it is darker (to 60% of its colour), damped more and pushed less. A piece with a roof over its middle takes 15% of it. The player log says `B326 cloth wet 0.xx` at each quarter. |
| `-lr2NoKillGlow` | Turns off the hot barrel's glow on the killcam's copy of the killer's gun. The player log says `killcam barrel glow: N parts` when a replay starts. |
| `-lr2FlatLens` | The lens of a magnifying scope at the hip as it was: one blue-teal disc. Without it (needs a full build, the shader changed) the coating goes from purple through blue to green where the glass is turned away, mirrors a dim patch of sky and is dark toward the rim (`LR2/SightGlass` `_Lens`). The raised sight's picture and the reflex sights are the same either way. Check: ACOG, 1P29 or SVD at the hip, with and without the switch. |
| `-lr2NoLowReady`, `-lr2NoUprightLegs`, `-lr2NoIdleLife`, `-lr2NoHitShow`, `-lr2NoGestures` | One part of the above off. |
| `-lr2BodyTrace <file>` | Check of the above: every 30 frames per soldier the largest difference between what stood at the start of a frame and what the mirror had left (play points; 0 to 0.000001 m), how far the drawn muzzle and head were moved, how far a planted drawn foot left its place, and the cost in microseconds a soldier. |
| `-lr2BodyTraceRaw` (with `-lr2BodyTrace`) | Also one line a soldier and frame with the play points themselves (muzzle, muzzle direction, eye, 11 hit boxes), with the layer on or off, to compare two runs (`Logs/real1/fix_body/rawcmp.py`). |
| `-lr2NoMuzzleDust` | `B290`: leaves out the dust that a shot blows off dry ground or a stone wall close to the muzzle (`LR2WallDust.Muzzle`). It belongs to the weapon effects v2, so scripted runs show it with `-lr2WeaponFxV2`. |
| `-lr2NoScopeGlass` | `B294`: the lens of a magnifying scope does not get its mirroring glass surface at the hip (the look before 12-18). |
| `-lr2PairParts glass` | `B294` picture run: a scope at the hip in three places, looked down on, while it is raised, and raised (`glass_hip_0..2`, `glass_hip_down`, `glass_raising`, `glass_ads`). |
| `-lr2BlastV2`, `-lr2BlastOld` | `B296`: live play draws the new explosions and fire tongues (`LR2Blast`). Automated runs keep the old effect; `-lr2BlastV2` turns the new one on there, `-lr2BlastOld` gives the old one everywhere. |
| `-lr2PairParts blast` (with `-lr2BlastV2`), `-lr2PairParts flame` | `B296` picture run: a grenade blast and a fuel blast 9 m ahead at six moments each (`blast_frag_0..5`, `blast_fuel_0..5`), then a thrown grenade (`blast_0..4`); with `-lr2ScorchV2` also what each blast left once the smoke has gone, from there and from 3.2 m looking down (`blast_frag_mark`, `blast_frag_mark_near`, `blast_fuel_mark`, `blast_fuel_mark_near`, `B327`); `flame`: two fires of the map from about 5 m at three moments (`flame_<n>_a..c`). |
| `-lr2PairParts newlamp` | `B295` picture run: the six lamps with the highest numbers (those `ExtraLamps` placed), each from where it is seen best (`newlamp_0..5`). |
| `-lr2NoKillHole` | `B293` A1: a kill or headshot does not lower the other sounds for a moment. |
| `-lr2NoLampHum` | `B293` B5: lamps make no hum. |
| `-lr2NoSightMirror` | `B297`: the panes of the EOTech and the red dot get no faint mirror. Automated runs have it only with `-lr2ScopeView`. |
| `-lr2Suppressor`, `-lr2BareMuzzle` | `B298`/`B291`: automated runs start every gun suppressed, or as live play does: the primary guns bare, the pistol with its suppressor. |
| `-lr2SupLevel <0.05..1>` | `B298`: loudness of a suppressed rifle as a share of the bare one (default 0.75). |
| `-lr2HandheldRate <0.05..2>` | `B299`: speed of the main menu's handheld camera (default 0.3; 1 = the first version). |
| `-lr2SmokeTint <0.05..1>`, `-lr2SmokeAlpha` | `B301`: how bright and how dense the gun smoke is (1 and 2.2 = before 12-18). |
| `-lr2NoRoar` | `B302`: no long rolling thunder after a close strike. |
| `-lr2Sparks`, `-lr2NoSparks` | `B304`: shorting cables. On in live play; automated runs only with `-lr2Sparks`. |
| `-lr2Shelters`, `-lr2NoShelters` | `B306`: the three rain shelters of the test range. On in live play; automated runs only with `-lr2Shelters`. |
| `-lr2Places`, `-lr2NoPlaces` | Map edges, distance and debris drawn anew at map load, for the eye only (`LR2Places`, started by `LR2CoverWear`): rubble piles, wall crests, land and gutted buildings round the map, swaying trees, ground detail. On in live play; automated runs need `-lr2Places` or `-lr2Look`. |
| `-lr2NoDebris`, `-lr2NoCrests`, `-lr2NoLand`, `-lr2NoScree` | One part off: debris piles in place of the edge pyramids and boulders; broken wall tops; the land, sea, buildings and towers beyond the map; only the stones on the Saltworks slopes. |
| `-lr2NoTreeSway`, `-lr2NoGroundTile`, `-lr2NoGrit`, `-lr2NoLeafFix` | One part off: trees bending in the wind; smaller ground tiles on Saltworks; grit and soil along the foot of large objects; leaf-shaped, leaf-coloured litter and leaf decals. |
| `-lr2NoBanks`, `-lr2NoWild` | One part off: the skin over the Saltworks slopes with the terrain's own leaf litter laid from three sides, soft-edged ground patches (decals) of mud, straw, damp and stony earth, its stones, dry grass and dead bushes, and the finer terrain drawing under it (pixel error 1 instead of 4) (without it the terrain stretches its pictures there, and its floor marks on the slopes stay); tracks, dry grass and low rubble on the land outside the walls. |
| `-lr2NoPaintFix`, `-lr2Graffiti` | Off: the marks set right at map load (crack marks dark, the milky puddle mark, the big flat leaves and the leaf pads of one plant not drawn, matt ground on the fallen part); or only keep the spray marks on walls and crates. |
| `-lr2NoWiredGlass`, `-lr2NoPlantLids` | One part off: the dirty wired glass on the Test Range panes (the same alpha as the plain panes); the bolted panels, hatches, louvre, grit and grime on the flat tops of the generators. |
| `-lr2NoShelterSteel` | The test range shelters as before (square posts, flat roof with a picture of sheets). |
| `-lr2SquareBreaks` | The broken masonry wall tops as before (whole square bricks, steps of whole courses); without it the bricks are broken off aslant along the break, with the core and its stones showing. |
| `-lr2NoHillCover` | The Saltworks hill as before: closer ground tones, no low grass carpet and no ledge rocks on the slopes nobody can reach. |
| `-lr2NoFullHeaps` | The edge rubble heaps as before: a rounder plan and lower crown (a round then stops in clear air somewhat more often) and no rubble bedded into the flanks. |
| `-lr2NoFarFaces` | The far towers and the crane mast get only the faces seen from the middle of the map, as before. |
| `-lr2PlacesRayTest <dir>` | Check, changes nothing: rays at heaps, edge blocks and outer walls, colliders against drawn triangles, `places_rays_<map>.tsv` for each of the four maps, then quits; also names the colliders at Foundry's north catwalk stair. Run with `-lr2QaBot -lr2Scene LR2_TestRange -lr2Look -lr2Detail -lr2Mute` (about 3 minutes). `-lr2PlacesRayWait <s>` wait after load (12); `-lr2PlacesPixels <file>` names the surfaces under given picture points (map x y camera(3) look(3) fov, 1280 x 720). |
| `-lr2PlacesPerf`, `-lr2PlacesDump <dir>` | Checks: frame time with each `LR2Places` part shown alone, written to the log every 90 turns (needs a still camera; a second game on the card adds several ms of noise); a list of every drawn renderer of the map with its material, to `<dir>/dump_<map>.tsv`. |
| `-lr2Levolution`, `-lr2NoLevolution` | One large thing on every map that can come down (`LR2Levolution`). In live play against bots, lightning hits it once in a match, between 50 and 60 % of the time or of the score limit (`LR2LevoStrike`), after 25 to 40 s in which a storm cell comes nearer. Deadsector: a tower crane falls on the north west depot, its counterweight goes through the roof. Saltworks: a quay crane drops its container on the quay and its boom over the container row. Test Range: a water tower falls over the open east side; three grenades at its feet do it too (`LR2BigFall`). Whoever is under a large part dies, flying bricks and lumps hurt (`LR2Fallout`). Foundry has the old brick chimney (`LR2OldStack`): 14.5 m high, on a foot of four breakable walls. The first wound never brings it down (it creaks and sheds dust); when a second blow leaves too little of the foot it cracks and groans for 2.2 s and then falls, one of four ways: along the hall, through the roof and south wall of the north pump hall, across the yard, or to the west edge. Two of its four sections stay as cover. On in live play against bots and in network matches with breaking walls (the server decides, see Multiplayer below); automated runs only with `-lr2Levolution`, and there it falls only with `-lr2Breach -lr2Collapse` too. |
| `-lr2DustSim`, `-lr2NoDustSim` | The dust of broken walls, blasts and fallen towers as a simulation on the graphics card (`LR2DustSim`): up to three clouds of 96 x 48 x 96 cells that roll over the ground, round corners and through the new hole, hide what is behind them for some seconds and thin out within a minute. Bots look through the same dust (`LR2DustSim.Through`). On in live play; automated runs and bot benches need `-lr2DustSim`. The log line `[LR2] dust simulation:` gives memory, the size of the level map and the time on the main thread. |
| `-lr2DustGain <x>` | How much dust comes out of everything (0 to 5, default 1). All other numbers are in `LR2DustPlan` (what comes out of what) and `LR2DustCloud.Tune` (how it behaves). |
| `-lr2PairParts dust` (with `-lr2DustSim -lr2Breach -lr2Collapse -lr2Bricks -lr2Look`) | Picture run part: a brick wall and a plastered wall each take a grenade, pictures from both sides 0.2, 0.6, 1.5, 4, 8, 15, 30 and 60 s after it (`dust_brick_002_a` to `dust_plaster_600_b`, the number is tenths of a second), then a soldier walks through a cloud (`dust_walk_*`) and rounds pass through it (`dust_rounds_*`). The log gives what is seen through the hole at each time. `-lr2DarkAt 0.55` for the dark, `-lr2NoDustSim` for the puffs as they were. |
| `-lr2LingerSmoke`, `-lr2NoLingerSmoke` | Thin smoke and dust that hang for 20 to 60 s over fallen walls, burnt drums, blast marks and wrecked props, and tall columns far outside the map after a large fall (`LR2LingerSmoke`). On in live play; automated runs with `-lr2Look` or `-lr2LingerSmoke`. |
| `-lr2LevoAt <s>` (with `-lr2Levolution`) | The lightning strikes at this second of the match, also in an automated run; the storm cell comes before it as in play (shorter when there is less time). Without this flag no automated run has the strike. |
| `-lr2ForceCuts <a,b,..>` | Test only (`B441`): each next soldier who dies loses the parts of the next mask: 4 left shoulder, 128 left hip, 1024 neck, 2048 waist, 12288 head with helmet. The log says `[LR2] CUT <mask>`. |
| `-lr2OldExecution` | Executions with the still poses of `B442` instead of the motion of `B444`. |
| `-lr2ExecTest` | Test only (`B442`): every 2.5 s one bot stands 1.2 m behind an enemy and presses the knife key. The log says `[LR2] EXECUTION <id> <name>`. |
| `-lr2BotKnife <m>` | Bots use the knife inside this distance. |
| `-lr2NoDismember`, `-lr2NoExecutions`, `-lr2NoSoak` | Switch the feature off for a run; the last one leaves the clothes of torn bodies clean (`B443`). |
| `-lr2PairParts levolution` (with `-lr2Levolution -lr2Breach -lr2Collapse -lr2Look`) | Picture run part. On Deadsector, Saltworks and Test Range, and on Foundry with `-lr2LevoBolt`: the storm cell (`levo_*_warning`), the bolt (`levo_*_bolt`), then the fall at moments of its own; with `-lr2LevoAt <s>` it waits for the strike of the match instead. Then the cover (`levo_cover`), both sides of it (`levo_way_in`, `levo_way_out`) and the ground where it landed (`levo_rubble`). `-lr2DarkAt 0.55` gives the weather that the map has when the strike comes in play; without it the run is in the first minute of a match. On Foundry without that flag: grenades at the chimney's foot until it falls, the fall from two places at the same moments (`levo_a_*`, `levo_b_*`), the way it opened, the lying sections, the smoke 15 and 40 s later, and the three jumps of a replay (`levo_*_jump_*`). `-lr2LevoWay 0` to `3` brings it down that way at once. After a bolt every soft flash of the storm is held at its peak for a picture too (`levo_*_<tenths>f`). The log has the pressure on the foot after each grenade, the slowest frame of the fall, the longest own steps in ms, and how many lamps light the dust. |
| `-lr2BlastSite`, `-lr2NoBlastSite` | The burning rubble of a missile hit (`LR2BlastSite`, plan `LR2BlastSiteShape`). Whether a match has it is decided by `LR2SiteGate`: on in live play, automated runs need `-lr2BlastSite`, a replay shows what its match had. `-lr2NoBlastSite` draws none. `-lr2CompareAB site` measures what it costs. |
| `-lr2NewFire`, `-lr2NoNewFire` | Flames, smoke, embers and sounds of `LR2FireKit` for the burning rubble and the burning barrels, and the small heat of `LR2Burning` (3 health a second in the middle, 1 at the edge, never under 5, no hit). The small heat is on in live play, on a server without a player, and in automated runs given `-lr2NewFire`, `-lr2BlastSite`, `-lr2BurnView` or `-lr2Look`; other automated runs and experiment sessions keep the old 14 a second. The new flames on the burning barrels also need the weapon effects v2: in an automated run add `-lr2WeaponFxV2` (not with `-lr2LegacyLighting`), else the barrels look as before even where the small heat applies. The rubble of a blast site does not need it. `-lr2FlameLight <0..4>` scales how bright flames are drawn (default 1). In the match log a fire is still a `DAMAGE_TAKEN` row without attacker (`type=Environment;gun=Fire`), now once a second instead of four times. |
| `-executeMethod LR2.EditorTools.LR2MapSite.ApplyAll` (or `ApplyFoundry`, `ApplyDeadsector`, `ApplySaltworks`, `ApplyTestRange`) | Adds the blast site part to the maps without building them again; numbers in `Assets/LR2/Editor/LR2MapSitePlans.json`, report in `Logs/LR2_BlastSite/<map>.txt`, exit code 0 when every map passed. Run it again after a map was built again. A run stopped in the middle can leave new asset files behind. |
| `-lr2SiteDry`, `-lr2SitePics <folder>` | With that method: `-lr2SiteDry` does everything but saving; `-lr2SitePics` writes 9 pictures of each opened part (needs a graphics device, no `-nographics`). |
| `-lr2OldEdge` | Plays without the blast site part (old walls, nav mesh, minimap). Automated runs do that anyway unless `-lr2BlastSite`. A replay follows its match (Meta `blastSite`), a network guest follows the host, a Turing test with an old-edge recording uses the old edge, experiment sessions open the part only with `-lr2BlastSite`. |
| `-lr2BurnView`, `-lr2NoBurnView` | What one sees who burns (`LR2BurnFx`): `-lr2BurnView` forces it at full strength for pictures, `-lr2NoBurnView` turns the picture effect off and keeps smoke, sound, sign and damage. |
| `-lr2PairParts site` (with `-lr2BlastSite -lr2Look`) | Picture run part. The burning rubble by day and in the dark: `site_day_20m`, `_08m`, `_03m`, `_flame`, `_low`, `_embers`, `_missile`, `_smoke`, `_barrel`, a film of 16 pictures of the tall flame (`site_film_00` to `site_film_15`), and the view of somebody who burns (`_burn`, `_burn_b`, `_burn_down`, `_burn_after`); the same with `site_dark_`. A map without a site gets one on the open ground for the pictures. |
| `-lr2SiteProbe` (with `-lr2PairParts site`) | Measures the light of the burning rubble by day and in the dark: the same still moment without the fire lamps, without their shadow, at eight times the light and without soot (`SITE PROBE` rows in the log with the exposure and every lamp within 25 m, plus a picture of each), then the frame time with and without the site in 100 pairs. |
| `-lr2StormRain <0..1>` | `B306`: how bright the rain is in a full storm (default 0.35); a flash multiplies it up to 4.2 times. |
| `-lr2LensRain`, `-lr2NoLensRain` | `B306`: drops on the lens like on a windshield (`LR2LensRain`). On in live play since 12-19; automated runs have it with `-lr2LensRain` or `-lr2Look`. |
| `-lr2Puddles`, `-lr2NoPuddles` | `B306`: puddles in the low spots under the open sky, coming with the wetness (`LR2Puddles`). Since hud26 only with `-lr2Puddles`, in live play too, until a picture run has checked them. |
| `-lr2NoSoldierWet` | `B306`: turns off soldier wetness (`LR2SoldierWet`). In rain, a soldier with open sky above (one ray up every 0.4 s) gets darker cloth and a wet sheen within 1.5 s; the cloth stays damp and dries over about 5 minutes under a roof; guns shine wet. On by default in live play, off on bench maps. |
| `-lr2Vista`, `-lr2NoVista` | `B317`: the landscape around a map (`LR2Vista`): hills, mountains, a forest edge, towns, the sea, pylons and cooling towers, built when the map loads, outside the play space, no colliders. Off from hud35 to hud48 (glitches in hud33, fixed in hud36 and hud48), on in hud49, off again since hud50: replaced by the photographed land of `B323`. Only with `-lr2Vista`. On a map with its fog off (Test Range) it adds a thin haze volume of its own. |
| `-lr2LandSky`, `-lr2NoLandSky` | `B323`: the sky photo with its own land at the horizon (Poly Haven full 8k version of the map's sky, `LR2SkyCatalog.landSlug`) instead of the puresky version. On in live play when the files are present (`python -I Tools/hdri/fetch_land.py` downloads them; not in git); scripted runs need `-lr2LandSky`; `-lr2NoLandSky` turns it off. |
| `-lr2Breach`, `-lr2NoBreach`, `-lr2NoShotHoles` | `B324`: breaches in the outer walls of the four outdoor maps, cut at load behind the invisible player wall, and holes after many hits in one place of a wall (`WallBreach`, `CellWall`). On in live play; scripted runs need `-lr2Breach`. `-lr2NoShotHoles` keeps the breaches only. No hole opens while a killcam runs. In a network match the server makes the holes for every PC, and it goes on while somebody watches a killcam (`-lr2NetWalls`, see [Multiplayer](#multiplayer-b320-b322-12-18)). |
| `-lr2HoleShots n`, `-lr2PairParts breach` | `B324` pictures (`LR2PairShots`): `breach` takes one view of each breach from 4 m inside the map; with `-lr2HoleShots n` it fires n rounds at one place beside the first breach and takes two views of the shot hole. In the `at` part it fires n rounds before each picture. |
| `LR2.EditorTools.LR2WallTopExport.ExportBatch` | `B324`: batch method run before each player build. Opens the five map scenes read-only and writes the broken top of every wall box to `Assets/LR2/Resources/LR2WallTops.txt` (the walls are static-batched, so the player cannot read their meshes). Since `B329` (hud65) the top is where vertical lines meet the mesh's highest face, five lines across the thickness every 5 cm; the first version took the highest vertex near each step and gave flat walls with a door or window in the mesh a false jagged top. Also the menu LR2 > Export wall tops (B324). |
| `-lr2Railing`, `-lr2NoRailing` | `B325`: the galvanised railing along the Saltworks quay (`LR2QuayRailing`). On in live play; scripted runs need `-lr2Railing`. |
| `-lr2NoWear` | `B219`, builder only: `BuildUniformsBatch` draws the uniforms and face masks clean, without wear or mask maps (for a before-and-after picture). |
| `-lr2WearDebug <dir>` | `B219`, builder only: writes the bake of the body (height, facing) and the wear amounts of both uniforms as pictures into `<dir>`. |
| `-lr2GrenadeProps` | `B220`: frag grenades damage destructible props in scripted runs too (always on in live play and network matches; off in scripted runs so the bench maps stay the same). |
| `-lr2ScorchV2`, `-lr2ScorchOff` | `B220`, `B327`: what a blast leaves (`LR2BlastScorch`): soot on the floor and the walls near it, after a grenade a pit (decal with a normal map, light on hard floors, dark in soil) and 8 to 11 pieces of the floor thrown up, after a fuel blast a wider charred patch. On in live play; `-lr2ScorchV2` turns it on in scripted runs (with `-lr2BlastV2`), `-lr2ScorchOff` everywhere off. Materials from `LR2ContentBuilder.BuildBlastMarksBatch`. |
| `-lr2BreakSound`, `-lr2NoBreakSound` | `B328`: a pane that breaks plays a recorded glass impact at full volume and a shatter tail made in code (`LR2BreakSounds`). On in live play; `-lr2BreakSound` turns it on in scripted runs, `-lr2NoBreakSound` everywhere off. |
| `-batchmode -executeMethod LR2.EditorTools.LR2ContentBuilder.BuildBlastMarksBatch` | `B327`: builds only the blast mark textures (512 px, the pit's normal map) and the four decal materials into `Assets/LR2/Resources/LR2/FX` and `LR2FxLibrary`; logs `[LR2] B220 blast mark` per material. |
| `-lr2Cloth`, `-lr2NoCloth` | `B326`: cloth in the wind (`LR2ClothWind`, Unity `Cloth`): two flags and six canvas side sheets on the Test Range, three tarps on the quay railing and a flag on Saltworks. The weather's wind with slow turns and gusts pushes them; a piece more than 60 m from the camera sleeps. On in live play; `-lr2Cloth` turns it on in automated runs, `-lr2NoCloth` turns it off everywhere. |
| `-lr2NoGait` | Realism: the drawn view walks on two legs (`BodycamRig`, drawn by `CameraShake`): a dip and settle at each footfall on the beat of the drawn feet and their sound, weight over the standing leg, unequal steps, inertia at start and stop, breathing after a sprint, a short shove and roll from a hit. On the picture only: the camera that aim, shots, bots and the killcam read is as before. Also turns off the carry swing. Live play (`-lr2BodyAnim` in automated runs). |
| `-lr2NoCarrySwing` | Realism: the gun carried in a sprint swings with the arms, dips after each footfall and trails turns (`LR2GunWeight`). Sprint-out timing is unchanged. |
| `-lr2NoFlagWaves` | Realism: flags are a mesh of our own with travelling waves and gusts (hanging when calm, cracking in a storm) and hanging canvas swells and lets go; off: Unity `Cloth` flags under an even push. |
| `-lr2NoBlastFeel` | Realism: every explosion (grenade, drum, fuel) rumbles the view near it (roll, and a little lift from the hip). |
| `-lr2ViewLog <file.tsv>` | Checks: one line a frame for the watched soldier: the camera play reads, the camera drawn, aim origin and direction, speed, footfalls. |
| `-batchmode -executeMethod LR2.EditorTools.LR2ContentBuilder.BuildClothBatch` | `B326`: builds only the four cloth textures (`T_Cloth_*.png`: weave, fading, grime, ragged edge, holes) and their double-sided, alpha-clipped materials (`M_Cloth_RangeFlag`, `M_Cloth_Canvas`, `M_Cloth_Tarp`, `M_Cloth_Sheet`). Also part of the full content build. |
| `-lr2PairParts cloth` (with `-lr2Cloth`) | `B326`: picture run part: stands 6 m from cloth pieces 0, 2 and 4 and takes `cloth_<i>_a`, `_b`, `_c` 0.5 s apart; logs the wind and each piece's state. |
| `-lr2BreakV2`, `-lr2BreakOld` | `B220`: pieces of a broken prop fit its material (`DestructibleProp.SpawnPieces`): wood gives 6 planks and 9 splinters, glass 16 thin shards, a drum 5 pieces of sheet and its crushed hull (`LR2BreakHull`, lies 30 s), plastic 7 light pieces; they shrink away over their last 0.5 s. Wood and metal breaks get their own sound (`LR2BreakSounds`). On in live play; `-lr2BreakV2` turns it on in automated runs, `-lr2BreakOld` keeps the old five chunks everywhere. |
| `-lr2PairParts props` (with `-lr2BreakV2`) | `B220`: picture run part: the prop of each material (wood, glass, metal, plastic) nearest to the open place is broken by a 999 shot from 3 to 5 m; pictures `props_<material>_before`, `_0`, `_1`, `_2` (0.1, 0.6 and 2 s after) and a log line with size, distance, damage taken, hulls left and break sounds. |
| `-lr2RainImpacts`, `-lr2NoRainImpacts` | `B306`: rain splashes where the rain meets the ground (`LR2RainImpacts`, shader `Hidden/LR2/RainImpacts` in Resources): 25,000 still quads in three tiers to 28 m, placed by a hash on a tile that moves with the camera, ground heights from batched rays down (`RaycastCommand`), only where rain reaches the ground. On in live play with the new look; `-lr2RainImpacts` (with `-lr2Look`) turns it on in automated runs, `-lr2NoRainImpacts` off everywhere. |
| `-lr2ImpactPx f`, `-lr2ImpactSize f`, `-lr2ImpactGain f` | `B306`: screen pixels per splash (1600 since hud65; lower is more), size of the splashes (1) and their brightness (1). |
| `-lr2RingPx f`, `-lr2RingGain f` | `B306` (hud65): screen pixels per ring on the film of water (700; lower is more, 0 turns the rings off) and their brightness (1). Rings show on flat hard ground once the wetness passes 0.15, a third as many on soil. |
| `-lr2WetBoost`, `-lr2WetOld`, `-lr2WetNow` | `B306`: the wet film of heavy rain: open ground to 0.65 of its dry colour, smoothness 0.92, a stronger coat; glass and other see-through materials left out. On in live play; `-lr2WetBoost` in automated runs; `-lr2WetOld` keeps the old numbers. `-lr2WetNow` (picture runs) makes the ground as wet as the rain at once. |
| `-lr2PairParts rain` (with `-lr2RainImpacts -lr2WetNow`) | `B306`: picture run part: thunderstorm, `rain_view` from the eye, `rain_ground_0` to `_2` from 0.45 m above the ground three frames apart, `rain_ground_off` without splashes, `rain_down`, `rain_side`; logs rain, wetness, wet materials and the splash cache. Needs a map with a thunderstorm preset (not the Test Range). |
| `-lr2RunOff`, `-lr2NoRunOff`, `-lr2RunOffGain X` | `B306`: water that runs off the map in rain and for about a minute after it (`LR2RunOff`, shader `Hidden/LR2/RunOff`): drops from edges with a ring where they land, and thin rivulets down the faces below. On in live play; `-lr2RunOff` in automated runs. `X` scales the brightness (1). |
| `-lr2RunOffAB` (with `-lr2RunOff`) | `B306`: forces a storm, switches the water on and off every half second and logs both mean frame times every 10 s (`[LR2] B306 run-off cost: ...`). |
| `-lr2PairParts runoff` (with `-lr2RunOff -lr2WetNow`) | `B306`: picture run part: three walls and three edges in light rain and in a storm, each with and without the water. |
| `-lr2SandWear`, `-lr2NoSandWear` | `B220`: sacks lose grain through bullet holes, a small heap grows below, and the stack sags a little (`LR2SandWear`). Look only: health, collider and penetration stay. On in live play. `-lr2PairParts sacks` takes the pictures. |
| `-lr2TriggerFinger`, `-lr2NoTriggerFinger` | `B60e`: the right index finger lies straight along the gun until a round is near, then goes to the trigger and bends with every round (`LR2TriggerFinger`). On in live play. `-lr2PairParts finger` takes pictures of the hand on all six guns. |
| `-lr2ReloadCap`, `-lr2NoReloadCap` | `R37`: the reload sounds of other soldiers fade out between 4 m and 6 m. What bots hear does not change. On in live play. |
| `-lr2Confirm`, `-lr2NoConfirm` | `B224`: Quit, Main Menu and Restart ask first when a match in progress would be lost (`LR2Confirm`). On in live play. |
| `-lr2AutoFocus`, `-lr2NoAutoFocus` | `B224`: every menu screen opens with a focused button for keyboard and gamepad. On in live play. |
| `-lr2MenuProbe` (with `-lr2Confirm -lr2AutoFocus`) | `B224`: Research edition. A keyboard and a gamepad that do not exist go through the main menu, a short match, its pause menu, the end screen and Quit; every step logs `[LR2] MENU PROBE ok` or `FAIL` and stands in `menuprobe.txt` in `-lr2OutDir`. About a minute. |
| `-lr2ExpRun <queue.json>` with `-lr2ExpSeconds 20`, `-lr2ExpFrom 1`, `-lr2ExpCount 999` (the defaults) | `B394`: Research edition. Plays a queue of the EXPERIMENTS tab by itself, to know that it is right before a person spends an hour on it. A bot steers the player's soldier; what each match really runs with (map, mode, clock, limit, respawn, gun, sight and muzzle as picked and as held, opponents, big event, dust, ray tracing) is compared with the queue. One line `[LR2] ExpRun: PASS` or `FAIL` per match and one at the end, which also fails on any error or exception in the log; the exit code is 0 or 1. Seconds 0: every match runs to its own end. The queue in the tab stays as it is. The logs go into the `Data` folder of the copy that runs, so use a copy that nobody plays. Since 12-26 the log also has one line a match with the map, the window size, the median frame time and the mean of the slowest 1 % of the frames. |
| `-lr2Collapse`, `-lr2NoCollapse` | `B329`: building walls (not under `Structures/Boundary`) get shot holes that keep growing and join; what hangs over a hole beyond the span rule (0.9 m a side in masonry, 0.8 m wood, 1.2 m sheet metal) falls as one piece and breaks into rubble; grenades and burning drums open holes (`WallBreach.OnBlast`). In a network match the server decides what falls, for every PC (`-lr2NetWalls`). On in live play; `-lr2Collapse` (with `-lr2Breach`) in automated runs; `-lr2NoCollapse` off. |
| `-lr2BentMetal`, `-lr2NoBentMetal` | Metal railings bend and break where rounds and blasts hit them (`LR2BentMetal`). On in live play, off in network games (also with `-lr2NetWalls`: they stand as built on every PC). Automated runs need `-lr2BentMetal`; the quay railing of Saltworks is there only with `-lr2Railing`. |
| `-lr2NoWallChunks` | `B329` stage 1b: building walls break as one slab with straight sides again, not along their irregular chunks (blocks of about 42 by 32 cm in masonry, boards in wood, sheets in metal), and a chunk at a free edge no longer breaks off under fire. The log line of a fall gives cells, pieces, chunks and its time in ms. |
| `-lr2PairParts collapse` (with `-lr2Breach -lr2Collapse`) | `B329`: picture run part: the building wall nearest the open place that has a clear place in front (room to stand, a line at eye height reaching the wall; both sides, 3.5 to 8 m), rounds at the rim of its hole from there until the part over it falls (`collapse_hits_a`/`_b`/`_c` at 0.2, 0.5, 0.8 m, `collapse_fall_0` to `_4`, `collapse_after`), then a grenade at the next building wall (`collapse_blast_*`); logs rounds, hole size and the fallen piece. |
| `-lr2PairParts lintel`, `-lr2PairParts roof` (with `-lr2Breach -lr2Collapse -lr2Bricks`) | `B329`: picture run parts. `lintel`: the wall over a door or window whose end is blasted away, two of them (`lintel_0_before`, `_end_gone`, `_fall_03` to `_40`). `roof`: a shelter whose walls are blasted away until its roof comes down (`roof_before`, `roof_walls`, `roof_fall_05` to `_60`). |
| `-lr2NoLintels`, `-lr2NoRoofs` | `B329`: walls over doors and windows, or the plank roofs of shelters, stay in the air as before. Both are on in live play; automated runs need `-lr2Collapse`. |
| `-lr2PairParts bigroof` (with `-lr2Breach -lr2Collapse -lr2Bricks -lr2Look`) | `B329`: picture run part for the large roofs. The two that are seen best are blasted along the foot of one long side until panels fall or 40 blasts (`bigroof_N_before`, `_sag`, `_after_04`, `_10`, `_20`, `_50`, `_inside`). The log gives the blasts, the panels gone, the slowest frame and how long the last change of the roof took. |
| `-lr2NoRoofFall` | `B329`: the large roofs of the buildings stay whole whatever stands under them. On in live play; automated runs need `-lr2Collapse`. It gates only the deciding: a client of a network match shows what the server decided. |
| `-lr2Bricks`, `-lr2NoBricks` | Brick walls, bare or plastered, break brick by brick (`WallBreach.Bricks.cs`, `LR2BrickWork`, `LR2BrickFall`): the rim runs along the joints, single bricks, halves, clumps of 2 to 8, crumbs, and pieces of plaster fly out on both sides and stay as a heap. Clumps that reach the ground break there into bricks, halves, and crumbs; a heap slides until its slope is about 30 degrees and grows no higher than 0.6 m over the floor. With `-lr2HitchLog` every step on the main thread is named: `bricks asked`, `ground`, `mesh`, `shape`, `cook asked`, `hands`, `shown`, `let go`, `fly`, `lie`, and `heap mesh`. The cells of a wall and the rows of the log are as before; each row gives the same pieces in the match, in a replay, and after a jump. On in live play; automated runs need `-lr2Bricks` with `-lr2Breach -lr2Collapse`; `-lr2NoBricks` brings the facets and slabs back. Walls that stand askew, are thinner than 15 or thicker than 42 cm, or have no mortar material keep the facets. |
| `-lr2DebrisDamage`, `-lr2NoDebrisDamage` | Falling and thrown masonry hurts soldiers (`LR2BrickFall.DamageOf`): from 8 kg on by mass times speed, which can kill; a single brick over 6 m/s takes 10 to 35; crumbs nothing. At most one hit per soldier in 0.3 s. The cause in the log is `DEBRIS`, the actor is whoever broke the wall. On in live play; automated runs need `-lr2DebrisDamage`; never in a replay or a killcam. In a network match only the server deals it. |
| `-lr2PairParts bricks` (with `-lr2Breach -lr2Collapse -lr2Bricks -lr2Look`) | Picture run part: a bare and a plastered brick wall, each before a grenade and 0.1, 0.4, 1, and 3 s after it from both sides (`bricks_bare_*`, `bricks_coat_*`), its rim, its heap on both sides, and the next wall of that kind after 10, 30, and 60 rifle rounds. With `-lr2NoBricks` in place of `-lr2Bricks` the same pictures of the old look. |
| `-lr2LinearReloadEnd` | `B217`: Kinemation's linear fade at the end of a tactical or interrupted reload instead of the eased stop (for A/B checks with `-lr2PoseCheck`, which writes `reload_end_<kind>.csv`). |
| `-lr2Riser` | `B314`: scripted runs raise the SVD and MK18 red dot too (live play always does; benches keep the old sight height). |
| `-lr2PsoTrace`, `-lr2PsoOut <file>`, `-lr2PsoWarm`, `-lr2NoPso` | `B319`: pipeline state recording and warm-up (`LR2PsoCache`, `GraphicsStateCollection`). Recording works only in a development build (`-lr2BuildDev`); a scripted run with `-lr2PsoTrace` saves to `-lr2PsoOut` (or the temporary cache, never the player's folder). The boot screen (`LR2Boot`, scene `LR2_Boot`) builds the states of `StreamingAssets/LR2_PSO_<api>*.graphicsstate` and the player's own file behind its bar; a file whose name ends with `_medium`, `_high` or `_highrt` only at Balanced or Performant, at High Fidelity, or at High Fidelity with ray tracing. Scripted runs skip the boot screen unless `-lr2PsoWarm`. `-lr2NoPso` turns both off. `Tools/pso_record.sh` records all lists again, `Tools/pso_states.py` counts, compares and merges them. |
| `-lr2NoRiser` | `B314`: leaves the red dot of the SVD and MK18 where the builder put it (live play raises it 16 and 12 mm on a riser, `LR2Firearm.RaiseRedDot`). |
| `-lr2HandShift` | `B321`: scripted runs slide the SVD's support hand 90 mm forward and 8 mm down on the handguard too (live play always does; `LR2Firearm.SupportShift`). |
| `-lr2NoHandShift` | `B321`: leaves every support hand where the animation puts it. |
| `-lr2PairParts zero` | `B314`: picture run part: per sight, one aimed round at the far wall after 1.8 s raised and four quick follow-up rounds; the log gives how far each landed from the mark (cm and degrees). The mark is the wall point the sight line lay on at the end of the frame before the shot (the drawn dot of a reflex sight, the post, or the scope's cross), and the log gives how far the gun's line turned between that frame and the shot (hud59; before, the dot was compared as a point on the glass, where 1 mm of eye movement is half a degree). Since hud60 each line also gives the aim line (the round's line before its spread cone) against the mark and the hit against the aim line, which separates a moved line from spread. `-lr2ZeroSlow` spaces the follow-ups by 40 frames instead of 7; add `-lr2BulletDrop` for the drop of live play. |
| `-lr2ShotSeen`, `-lr2ShotLook` | `B314`: an aimed round leaves along the sight as the player last saw it, turned only by the player's own mouse in the frame of the shot, not by the recoil climb or its recovery in that frame (`SoldierController.UpdateAim`). On in live play; `-lr2ShotSeen` turns it on in automated runs, `-lr2ShotLook` keeps the old way (the whole look change of the frame). |
| `-lr2GunAtWall`, `-lr2OldWallTuck` | User 12-22: at a wall the gun gives way late and little (at most 7 degrees and 3 cm, from about half a metre in front of the camera on, away from a wall at the side), by one rule for every soldier, because replays look through the eyes of bots with the recorded pose (`LR2WallTuck`, `LR2WallLayer`). On in live play and on a server program that waits for its players (it decides their hits with its own bodies); automated runs need `-lr2GunAtWall`. `-lr2OldWallTuck` brings Kinemation's collision layer back (40 to 50 degrees up or left). `-lr2WallTuck n` scales it (default 1, 0 = the gun stays still). |
| `-lr2PairParts wall` (with `-lr2GunAtWall` or `-lr2OldWallTuck`) | The gun at a wall: nearer and nearer, at an angle, aiming, firing, walking and sprinting into it, sliding along it, past posts, and another soldier at the wall from the side. The log gives degrees, centimetres back, the depth of the muzzle in the wall and the hands on the grips for each step, and how far the line of a round is off (must be 0); `wall.tsv` has one row a frame. `-lr2CheckGun n` and `-lr2CheckSlot 1` choose the gun, `-lr2GunEvery n` takes a picture every n frames of the moving steps. |
| `LR2.EditorTools.LR2MapBuilder.FixStairsBatch` | `B315`: gives the built Foundry, Saltworks and Test Range their stair bodies, stringers, posts and rails (`StairDetails`) without building the maps again. Drawn parts only. |
| `Tools/audio_svd_pistol_fix.py <Assets/LR2/Audio/Weapons> <_Local/AudioSources>` | `B316`: SVD shots from the FAL's (7 % lower, more low end, short slap-back), a fuller pistol; writes over the same files, originals kept in `_Local/AudioSources/svd_hud27` and `pistol_original`. |
| `-lr2PairParts pistol` (with `-lr2BareMuzzle` and `-lr2AudioCapture <folder>`) | User 12-22: the pistol with and without its suppressor, in the player's hands and then in the hands of a soldier 6 m ahead: drawn, two rounds, the attachment key, two rounds, the key again, two rounds. For each state the log gives the place of the muzzle, the icon of the ammo block, the speed of the round, how far the shot is heard and the flash, then whether the copy of a network player's pistol takes the muzzle its shots tell, and what Meta says. `audio_events.jsonl` in the folder names every clip that played, with a line `mark` before each pair of rounds. |
| `py -3 Tools/pistol_shot_check.py [--root <checkout with the sounds>] [--wav <folder>]` | User 12-22: with its suppressor the pistol plays the clips the bare one had until then. Its shot without it is made by the game while a map loads (`LR2PistolShot`: the front of the AK-12's shot, the roll of the FAL's, a pressure wave and a push). The script makes the same clips with the numbers of the C# file, mixes the whole shot as the player hears it, outdoors and indoors, and prints levels, spectrum and whether it reads as suppressed, next to the suppressed pistol and the bare rifles. `--wav` writes the shots as sound files. |
| `-lr2PairParts wires` (with `-lr2Sparks`) | `B304`: up to four shorting cables, each from 2 to 3.5 m in front, at rest (`wire_N_rest`) and in a forced short (`wire_N_arc`). |
| `-lr2PairAim` | `B307`: picture run part `fire`: the burst is fired from behind the sight. |
| `-lr2PairLive` | `B308`: picture run part `fire`: the burst runs in real time without pictures (Kinemation needs real time between rounds to take its automatic path); every frame logs `[LR2] PAIR GUN` with the gun's place and turn against the view and Kinemation's output. |
| `-lr2AimBlur n` | `B310`: the most near blur of the depth of field while aiming (default 1.3, 0 = off). Live play only (the component comes with the death view). |
| `-lr2NoRecoilFit` | `B308`: Kinemation's automatic recoil curves are not timed to the gun's rate of fire (the FAL and the AK-74N run away again). |
| `LR2.EditorTools.LR2WeaponFxBuilder.RefreshTracersAndHandling` (with `-quit`) | Writes the tracer material and every gun's numbers (`RecoilKick`, reload cues, hip holds) without building anything else. Used for hud25. |
| `LR2.EditorTools.LR2ContentBuilder.RebuildGrenadeSoundsBatch` | `B302`: imports the grenade sounds, `grenadeBody` and `grenadeEcho` included (private build audio). |
| `python -E -P Tools/audio_svd_web.py _Local/AudioSources/freesound_svd Assets/LR2/Audio/Weapons/SVD` | `B309`: the SVD's open, first and suppressed shots from four CC0 Freesound recordings, with slap-back echoes and two look-ahead limiters; its echo clips 4 dB louder (from `_Local/AudioSources/svd_original`). Then `LR2.EditorTools.LR2BuildPipeline.RebuildWeaponAudioBatch` when a sound folder is new. |
| `python -E -P Tools/audio_grenade_blend.py _Local/AudioSources Assets/LR2/Audio/Common [blast file]` | `B302` hud27: the hud24 grenade (`_Local/AudioSources/grenade_hud24`) with a recorded blast under it, 3.2 s, and the echo 3 dB louder. A blast file as the third argument is used for every take. |
| `-lr2PairAt "x,y,z,yaw,pitch;x,y,z,yaw,pitch"` | Picture run (`-lr2PairShots`): the player is put at each place (feet, degrees) and a picture `at_0`, `at_1`, … is taken. With `-lr2PairParts at` only these |
| `-lr2Detail`, `-lr2NoDetail` | The detail of the maps (`Assets/LR2/Runtime/World/Detail`), made while a map loads. On in live play, off in automated runs without `-lr2Detail`. The match log has its version as `detail` (0: off). The game log gives `[LR2] Detail:` with triangles per level, renderers, draws, casters, MB and ms, for each family. |
| `-lr2DetailOnly a,b` | Only these families of detail (`openings`, `roofs`, `services`, `containers`, `barriers`, `crates`, `machines`, `shelters`, `stairs`, `rails`, `ground`, `models`, `wrecks`: burnt cars, tram, bus, truck and the broken skyline at the edges of the maps). |
| `-lr2DetailLodGroup`, `-lr2DetailLevel n` | Levels of the detail by LODGroup in place of Mesh LOD; one level everywhere (0 is the finest). |
| `-lr2NoBuildLods` (Unity, player build) | Builds the player without the Mesh LOD levels that `LR2BuildLods` normally adds to the models during a build. |
| `-lr2DetailStress n` | n more triangles (300,000 when no number follows) that always stand before the eye at the finest level, for `-lr2CompareAB stress`. |
| `-lr2DetailDump` (with `-lr2OutDir <folder>`) | Writes the things of the map as the detail reads them (`detail_hosts_<Map>.txt`), to compare with the lists for offline work. |
| `-lr2PairParts detail` (with `-lr2Detail`) | Picture run part: for each family and kind of thing on the map one picture from about 2, 8 and 25 m with the detail and one without it at the same moment (`detail_<family>_<kind>_near`, `_near_old`, `_middle`, `_far`), four wide views (`detail_wide_0` to `_3`), then a test that the levels change with the distance: `[LR2] PAIR SHOTS detail levels:` names the level that should be seen and the forced level that the picture looks like. `-lr2PairKind a,b` takes only names with one of these words (`wide` and `levels` too). |
| `-lr2PairEyes "x:y:z:yaw:pitch,..."` with `-lr2PairParts detail -lr2PairKind eyesonly -lr2Detail` | Picture run part: the camera stands at each place (metres, degrees) and takes one picture with the detail and one without it at the same moment (`detail_eye_0`, `detail_eye_0_old`, ...). For big things such as wrecks and towers, which the automatic places do not show whole. |
| `-lr2PairAsk "x:y:z:yaw:pitch,..."` with the same parts | The log names what is drawn along each line of sight, nearest first, with distance and size ("what is this thing in the sky?"). |
| `LR2.EditorTools.LR2MapBuilder.PatchPracticalsBatch` | Adds the pipes' inner faces and the lamps to the four map scenes as they are, without a rebuild. Writes the gameplay fingerprint before and after (`-lr2FingerprintLabel <label>` gives `pre_<label>` and `post_<label>`). Menu: LR2 > Build > Maps: lamps and pipe insides only |
| `LR2.EditorTools.LR2BuildPipeline.RebuildMapsCheckedBatch` | Full rebuild of the maps named after `-lr2Maps`, with the fingerprint before and after. Under Unity 7 a full rebuild moves small things by itself (12-17), so use the patch entry unless the maps are meant to change |
| `LR2.EditorTools.LR2ContentBuilder.RebuildDeathVoiceBatch` | `B288`: imports `Assets/LR2/Audio/Common/deathGrunt/` as PCM and fills `LR2CommonSounds.deathGrunt` (pitch 0.92 to 1.08). Logs `[LR2] B288 death voice:` per clip. The audio is private and git-ignored. |
| `LR2.EditorTools.LR2ContentBuilder.RebuildLightningBatch` | `B289`: imports `Assets/LR2/Audio/Common/lightningClose/` and `lightningFar/` (stereo kept) and fills `lightningClose` and `lightningFar`. Logs `[LR2] B289 lightning:` per clip. |

Compare two fingerprints with `Tools/map_fingerprint_diff.py pre_<label> post_<label>` (labels, not paths). Unity 7 prints some zero angles as `-0.000`: lines that differ only in the sign of a zero are the same.

## Multiplayer (`B320`, `B322`, 12-18)

Run flags of the built game (all in `NetBoot.cs`; a scripted run writes a report to `Logs/LR2_NetTest/` beside the exe). Every PC writes the log of a match into `Data/Logs/Multiplayer/<session>/` beside the exe, see [Network matches](LOGGING_AND_TELEMETRY.md#network-matches):

| Flag | What it does |
|---|---|
| `-lr2NetHost [map]` | Hosts a lobby (map name or index 0 to 4). `-lr2Server` hosts without a local player (dedicated); it waits for its admin unless `-lr2NetAuto` is given. `-lr2ServerOwned` closes 4 s after the last person left (used by HOST A FAIR GAME). |
| `-lr2NetJoin addr[:port]`, `-lr2NetPort n`, `-lr2NetName name` | Joins a game; port (default 27500; a host tries 8 ports from there); the name in the lobby. |
| `-lr2NetBot` | A client played by the AI (a bot as a client). On a host: the AI plays the host's own soldier. |
| `-lr2NetAuto [n]`, `-lr2NetAdminStart n` | Host: starts the match when n clients are in. Client: waits to become the admin of a server without a player with n people in, edits the lobby, adds a bot and starts. |
| `-lr2NetProfile name`, `-lr2NetSet "a=b;c=d"` | Host: the network profile (`Modernshooter`, `Raw`, `Classic`, `Favorthetarget`, ...) and single settings on top (names of `NetSettings` fields). |
| `-lr2NetCond a[,b,...]`, `-lr2NetBots n`, `-lr2NetMode n`, `-lr2NetScore`, `-lr2NetTime`, `-lr2NetCountdown` | Host: the conditions of the clients in the order they join (`100ms`, `Wi-Fi`, `Off`, ...), server bots, mode (0 duel, 1 free for all, 2 team deathmatch), limits. |
| `-lr2NetTest seconds` | Plays that long after the match begins, writes the report, quits. |
| `-lr2NetBotWhy` | Server: every 5 s, one log line per server bot: its goal, and for each person the distance, the angle from its view, line of sight and its detection (`B320` test t24). |
| `-lr2NetStudy rounds[,seconds[,order]]` | Host: a scripted Turing test (order 0 person first, 1 bot first, 2 random); a bot client answers by itself. |
| `-lr2NetFair` | Does what HOST A FAIR GAME does (starts the server program and joins it). |
| `-lr2NetShots folder` | Pictures of every page of the multiplayer screen, of a match and of the order wheel, then quits. |
| `-lr2NetOrder n` | In a scripted test, this PC's soldier gives squad order n (1 rush, 2 flank right, 3 cover me, 4 follow me, 5 hold, 6 flank left) every 10 s (`B322`). |
| `-lr2NetKillShots <folder>` | In a scripted test, saves a picture of each killcam on this PC 1.2 s into it, at most 6 (`B321`). Pass `-lr2Hdr 0` with it (HDR output stops the screen capture). |
| `-lr2NetAssistAi` | Sticky aim also acts on a soldier the AI plays (a check of the code path only). |
| `-lr2UiTour` (with `-lr2OutDir`; `-lr2UiParts menu,net,match,spec,ffa,ctf,duel,range,exp,killcam,botinfo,blind,study,turing,viewer,cost,chatkeys`; `-lr2UiMap n`; `-lr2UiBots n`; `-lr2UiLogs folder`; `-lr2UiAudit`; `-lr2UiAuditFast`) | Walks through every screen and saves a PNG of each to `uitour`, then quits. With `-lr2UiAudit` also `uitour/text.tsv`: for every text the size in units of a 1080 high screen, the contrast in front of a white and of a black scene, cut or not, missing letters, texts it covers. `-lr2UiAuditFast` writes the same table without the contrast (a fraction of a second for each picture): use it for other resolutions and long names. `study` is the side by side view (alone, with `-lr2SbsCheck folder`), `turing` the Turing test from its page to the verdict, `viewer` the replay viewer; the last two take recorded matches from `-lr2UiLogs folder`. `cost` writes to the log how long a frame takes with and without the HUD, and which texts and layouts are built again while nothing happens. `chatkeys` presses the keys of the chat, the pause and the end screen and writes PASS or FAIL lines. `-lr2UiBots` sets the number of bots of `exp` (1 to 20). Give each run two or three parts, about a minute each. |
| `-lr2NetWalls`, `-lr2NoNetWalls` | Host: walls, props, drums, dumpster parts and lamps break in the match, and the server alone says what does (`B329` stage 2, `NetWorld`). On in live play and on a server without a player (`-lr2Server`); a run with `-lr2NetAuto` or `-lr2NetTest` needs `-lr2NetWalls`. With it, every PC of the match also sets up the breaches, worn cover, lamps, shelters and railing of live play. `-lr2NoNetWalls` turns it off everywhere: walls stay whole, and props and lamps break on each PC by its own count of the hits. The choice of the server counts for all. |
| `-lr2NetAnim <folder>` | Both PCs of a scripted match of two players, each with `-lr2NetTest s` (200): first the one who joined, then the host, acts a fixed script (lean, knife, grenade, reloads, slide, crouch, prone, fire, a jump down) in front of the other. Every PC writes one row per soldier and frame (`anim_server.tsv`, `anim_client.tsv`), and the watcher saves five pictures a second. It shows what a copy of a soldier does against the soldier himself (`B421`, `NetAnimTest`). |
| `-lr2OldCopy` | Shows the other soldiers of a network match as before `B421`: no lean, always the short reload, a broken off reload runs on, an automatic rifle keeps recoiling. Only drawn, on the PC that has the switch. |
| `-lr2NetAnimBlocks a,b` | With `-lr2NetAnim`: the longer scripts, by block (`stand`, `crouch`, `prone`, `death`, `sprint`). |
| `-lr2NetAnimPhases n`, `-lr2NetAnimPhase n` | With `-lr2NetAnimBlocks`: how many phases are played (default 2) and the first one (default 0). |
| `-lr2NetKnife` | Research edition, on every PC of a scripted match: every six seconds a soldier is put before a player, whose PC presses F; the logs tell who saw the stab and who died by it. |
| `-lr2NetWeapon n` | A scripted run: this PC asks for gun n (0 MK18, 1 AK-12, 2 AK-74N, 3 FAL, 4 SVD). |
| `-lr2NetLoss n` | Host, with `-lr2NetCond`: n percent of the packets are lost each way. |
| `-lr2NetShotTrace` | Check: both PCs log what becomes of every shot report. |
| `-lr2NetWallCheck` | Host: every 5 s, each PC of the match writes one log line with the number of broken walls and a hash of their standing cells, and one line for each wall that changed. `-lr2NetTest` does the same. |
| `-lr2NetWallShots [n]` | Host of a test with `-lr2NetWalls`: brings n building walls down (4) with rounds and blasts, then breaks 4 props, 8 dumpster parts and 4 lamps. Takes about half a minute; nobody has to stand there. |
| `-lr2Levolution`, `-lr2LevoAt s` in a network match | `B329`: with `-lr2NetWalls` the server decides the one big thing that falls (when, which, which way) and every PC shows it at the same time of the shared clock. Live play and a server without a player have it on; a scripted host (`-lr2NetAuto`, `-lr2NetTest`) needs `-lr2Levolution`, and `-lr2LevoAt` sets the second of the match. `-lr2NoLevolution` on the host turns it off for all. |

`dotnet run --project Tools/nettest` runs the 40 checks of the network core (buffers, cells of broken walls, clock, command queue, conditioner, delay rules, settings) without Unity.

`dotnet run -c Release --project Tools/nettest_shots -- 1000` tests the server's check of the shot reports in whole simulated games over a bad network (the number is games per group, 300 when left out). `dotnet run -c Release --project Tools/nettest_session` runs random Turing tests and plain games of the real session code, with crashes, leaving and joining again (28 s).

`Tools/compare_net_walls.py` tells whether every PC of a match had the same broken walls, props and lamps. It reads the text logs (`-logFile`) of a run with `-lr2NetTest` or `-lr2NetWallCheck`. The exit code is 0 when every client had the map of the server at each check, 1 at a difference or an error of a client, and 2 when there is nothing to compare.

```powershell
py -3 Tools/compare_net_walls.py server.log client.log
```

Two commands look at the logs of network matches without changing them. The first checks one session folder, the second lays the folders of both PCs side by side: bullets, travel time of the reports, and how far the shown soldiers were from their place on the server.

```powershell
py -3 Tools/validate_telemetry_schema.py "Data/Logs/Multiplayer/<session>"
py -3 Tools/join_network_match.py "Data/Logs/Multiplayer/<session>" "<the same session from the other PC>" --out shots.csv
```

**What the files and the lobby do since 12-22.**

- The logs lie in `Data/Logs/Multiplayer/` in place of `NetLogs` in the user profile, one folder per PC and match, with the match log, the network settings and the conditions of the links.
- `study_<time>.csv` names the match of each round (`match_id`) and has three new last columns: `bot_archetype`, `bot_subtype` and `interrupted` (1 when the playtester or the proctor was found missing in that round).
- `NetShots_<tag>.csv` takes the place of `shots_<time>.csv`. Its last column `count` is 1 for a shot, and the number of refused reports of each kind in the closing rows.
- Both PCs need the same build (network protocol 14).
- The server measures the ping of every client itself.
- Bots get neutral names. In a blind lobby the ready column shows only the own row.
- A test waits at the question and in the pause while the playtester or the proctor is missing. Who joins again under the same name gets the old place back.
- The proctor may start the next round by hand without running the lobby.

## Bot chat (12-23)

| Tool or flag | What it does |
| :-- | :-- |
| `dotnet run --project Tools/chattest -- <folder of logs>` | Tests the chat of the bots without Unity: forbidden words, time to type, length, lines a minute, names, doubled lines, CLEAN and OFF, answers to a person. About 7 seconds. Without a folder only the made up matches run. The forbidden words are check sums; a readable list with phrases may lie in `_Local/chat_forbidden.txt` (ignored by git), without it that part is skipped with a message. |
| `Tools/chattest play <Events.csv> [-seed n] [-all] [-clean]` | Plays a recorded match and prints its chat. `made 2` prints made up matches of 12 players, `why 30 <Events.csv> ...` prints 30 random lines, each with what set it off. |
| `-lr2Chat` | The bots write in a scripted run too; without it they are silent there. |
| `[LR2] Chat: seed ...` in the player log | One line at the end of a match with the seed, the number of lines and the minutes. |

What it is built on: [CHAT_BEHAVIOUR.md](Research/CHAT_BEHAVIOUR.md).

## Surfaces from photographs

`py -3 Tools/fetch_photo_surfaces.py` fetches the CC0 photographs (about 1 GB, to `_Local/photo/src`, not in git); `py -3 Tools/gen_photo_surfaces.py [--only WornBrick,...] [--size 4096]
[--out folder] [--preview file.jpg]` puts them together to the walls, floors, streets, containers, sheets, rust, soil and wood of the maps. One process per surface; at 4096 not more than two
or three at once (memory). Bricks lie on the grid of the breakable walls (0.24 x 0.08 m), blocks on 0.40 x 0.20 m, boards are 0.15 m wide: the code that breaks walls counts on it.
Two spots of the brick picture (mortar at 1.67, 1.655 m and broken brick at 2.662, 3.188 m) are read by loose bricks (`LR2BrickMesher`). Tile sizes stand in the `GenMat` lines of `LR2MapBuilder*.cs`.

## The film stage (`-lr2FilmStage`)

Films shots that are written down rather than found in a logged match (that is `-lr2Trailer`). Code: `Runtime/World/LR2FilmStage.cs` (shot
list, clock, launch), `.Cast.cs` (soldiers), `.Cues.cs` (events), `.Camera.cs`, `LR2FilmCapture.cs` (pictures and sound to ffmpeg, shared
with the trailer rig), `Resources/LR2/LR2_FilmShutter.shader` (motion blur). It is not a scripted run, so every live effect is on. No
match telemetry and no saved settings are written.

In a film run the game's own music is off (the edit has its own), actors are hurt only by their `die` cue, the storm throws no bolts of
its own (`weather.quiet`), and `events.json` gives for every cue the frame at which it is seen, not the frame it was started, with the
sound's sample rate and channel count. It also lists every round an actor fires (`round`, with the actor's name), for the cut.
`-lr2FilmEyeLog` writes the eye's position to the log for every frame, to find jumps of the view.

```
LeadRush2.exe -lr2FilmStage <film.json> -lr2FilmOnly <shot> -lr2BotDebugHud 0 -popupwindow
    -lr2FilmStills        three pictures per shot (8/50/92 %, plus stillsAt and every "land" time), 1280x720, add -lr2Mute
    -lr2FilmPreview       960x540 30 fps H.264 with sound, no motion blur
    -lr2Hdr 1             final take in HDR10
    -lr2FilmSubframes N   pictures per film frame (default 8 from the file)
```

Film only when no game is open and no other Unity run is going: the game and `hevc_nvenc` use the graphics card. Several shots in one
launch reload the map between them; until that has been tried, use one launch per shot.

**Out**, in `outDir`: `<shot>.mp4` (picture), `<shot>.f32` (sound), `<shot>.events.json` (the film frame of every event, and a list of
problems such as a wall that did not break); in stills mode `<shot>_<frame>.jpg`. `takes` > 1 adds `_tN`. Exit code 2: bad file or no
such shot; 3: the map never came up.

**The file.** `{outDir, ffmpeg, codec, previewCodec, width, height, fps, subframes, sound, anchors, shots}`. A shot has `name, map, dur,
preroll, handle, seed, takes, stillsAt, anchors, weather, speed, actors, events, camera, hide`. The data classes at the top of the four
files are the reference. Unknown field names are silently dropped by Unity's JSON reader, so run the checker.

* An anchor is a named place and heading on a map; the rest is written relative to it. For actors and camera keys y is height above the
  ground; for look and event points it is height above the anchor.
* Actors: side, gun, stance, `marks` (when to set off or arrive, gait walk/sprint/stop; marks sharing a time make one path) and `actions`
  (fire, aim, reload, jump, vault, slide, melee, throw, hurt, die ...). They walk in straight lines, with no path finding, and cannot be hurt
  but by their own cues. On any action `swift` sets how fast he looks from now on (seconds, 0.14; a flick 0.05) and `lead` how many degrees
  beside the man he looks at his aim stands (first 3, then 0: the sight is pulled onto him).
* Events: weather, storm, bolt, thunder, fall, grenade, blast, wall, prop, fire. `land` is the time the effect should be seen; the stage
  starts it early by its delay (a grenade 2.8 s, a slide 0.81 s ...). A `throw` with `dur` flies that long before it bursts (up to 2.7 s).
* `killcam` plays the game's own replay of a death in the film (`KillcamDirector.Film.cs`), without the words and bars: `at` = the actor who
  dies, set before his `die`; `moment` = seconds through the killer's eyes before the kill; `flight` = the wait after the death, at least 1 s.
  A head shot gets the bullet camera (it starts at `moment` - 0.04 s, the round lands 1.95 s later), a grenade the ride behind it (from
  0.75 s into the replay, which starts 0.6 s before the throw). `events.json` marks `replay eyes`, `bullet`, `hit`, `grenade` and `blast`.
* `speed` keys give slow motion; times are film seconds.
* Camera: `spline` (keys, rest at both ends), `attach` (rides with an actor) or `eyes` (first person); weight from a critically damped
  lag, hand-held from filtered noise, `kicks` for hits. With `eyes`, `handheld` is the wander of the hands in degrees, `kicks` are the
  game's own shake (0 to 1), the recoil lifts the aim, and `wide` widens the view (1.45 for an upright picture).

**Motion blur.** With k sub-frames a film frame is rendered k times over the first half of its time (180 degree shutter) and once more to
close the step; the k pictures are added on the graphics card in linear light, then encoded. It costs k+1 renders per film frame (9 at the
default 8), plus one float target of the frame size. If the shader is missing or unsupported the take has no blur.

## Photographic light, sky and wetness (12-26)

| Flag | What it does |
|---|---|
| `-lr2LightOld` | Puts back all of the 12-26 light, sky and wetness changes, for before and after pictures |
| `-lr2SkyOld` | One sky per map, the soft volumetric deck and the high-cloud layer over it, old fog distance, fast clouds, old sun shafts |
| `-lr2GradeOld` | Old darkness (StormEv 3, DarkEv 2.4), warm shifts, sun colour, tone-curve toe, map contrast and vignette, contact darkening |
| `-lr2LampOld` | Old sodium colours, night gain 1.5, old haze under lamps |
| `-lr2WetWallsOld` | Walls as glossy as floors, a ring billboard on every floor |
| `-lr2RainOld` | Rain as it was: drops at 17 to 22 m/s in long streaks (now 5.5 to 9 m/s, short and thin) |
| `-lr2MapPuddlesOld` | The maps' own puddle decals (pale flat patches); without it they are standing water (`LR2MapPuddles`) |
| `-lr2SkyFull` | The overcast sky cube at 4096 px faces (about 133 MB); without it a 2048 px copy (about 33 MB) |
| `-lr2MapLiftOld` | 12-26: Foundry and Test Range as dark in the storm as before. By default they get exposure, sky light, bounce and a pale sun through the deck back in the dark, Foundry also a thin cool distance haze (`-lr2LiftEv`, `-lr2LiftSky`, `-lr2LiftBounce`, `-lr2LiftSun` <x>, `-lr2LiftHaze <mean free path, m, 0 none>`) |
| `-lr2PoolsOld` | 12-26: the small pools under lamps and fires. By default in the dark lamps burn 2x (`-lr2NightLamps`) and reach 1.35x (`-lr2LampReach <x>`); fire lamps 7x on Foundry and Test Range, 1.8x on the others (`-lr2FirePool <x>` for all), reach 1.7x (Foundry 1.15x; `-lr2FireReach <x>`), 0.55 m higher (on those two with the shadow map drawn again); the lamp glass keeps its level |
| `-lr2DeadOld` | 12-26: Deadsector in the dark as before. By default bounce 1.5x, exposure -0.3 and the black end of the grade raised (offset 0.09 at full dark; `-lr2DeadShadow <x>`, `-lr2LiftEv`, `-lr2LiftBounce`), so that the photographed surfaces do not sink into black. For the shaded walls beside the player Foundry has in the dark: bounce 6.5 (was 3), black end raised by the same 0.09 and exposure 0.6 (was 0.85); as before with `-lr2LiftBounce 3 -lr2FoundryShadow 0 -lr2LiftEv 0.85` |
| `-lr2FireGround 0` | 12-26: a second lamp over every drum fire that looks only down (shadow drawn once, a ring so nothing falls into the drum), for the dry ground round it in the dark: 3.5x the fire lamp on Foundry and Test Range, 2.5x on the others (`-lr2FireGround <x>`); none on wet ground, none by day; 0 turns it off. `-lr2PoolsOld` drops it too |
| `-lr2OldDrum` | 12-26: the drum of a fire keeps its lid (burnt top and embers as before). By default the drawn mesh is opened: inside wall, bed of black coal lumps with the glow between them a hand below the rim. Collider unchanged, so a shot into the mouth still hits where the lid was (sparks above the coals, no visible hole) |
| `-lr2ShooterGlowFloor 0` | 12-26: the muzzle glow on the own gun and hands without a least value. By default at least 12000 cd at the hip (a little over half in the sight), so that it shows under a roof and in the dark; in the sun the measured light decides as before |
| `-lr2GoldExtra <x>`, `-lr2GoldKelvin <K>`, `-lr2GoldHaze <m>` | 12-26: white balance the golden end adds (Foundry 30, Saltworks 10, others 27), colour of its sun (2800), reach of its warm haze (520, 0 none) |
| `-lr2HazeOld` | 12-26: thicker ground haze drawn with half the steps (a diagonal weave showed). `-lr2HazeSteps <n>` sets the steps |
| `-lr2LensRainOld` | 12-26: the many round drops that stay on the lens. By default fewer, smaller, uneven ones that slide off |
| `-lr2BoltOld` | 12-26: the thick smooth bolt and the strike that lit the scene like day. By default a thin crooked bolt, a small iris jump, a light that is cold and from the bolt, full only for the first 45 ms of each stroke, no sky web near by, no lens streaks while it stands |
| `-lr2BoltCueNear` | For pictures: a film's `bolt` cue draws as a strike of the storm's own (ground light, flash in the view) |
| `-lr2LightLog` | Once a second a `[LR2] LIGHT` line: what the weather sets on this map |
| `-lr2GiClamp <x>` | Highest value a ray traced bounce ray may bring back (default 8; 0 leaves HDRP's 100, which left blocky gold blotches near lamps) |
| `-lr2SkyShare 0..1` | Picture runs: holds the sky between the map's photo (0) and the overcast photo (1) |
| `-lr2FogFar <m>` | Distance the sky is fogged as if it were at, in clear weather (90, Saltworks 70) |
| `-lr2StormDeck 0..1` | Share of the soft volumetric deck in the heart of a storm (0) |

## War look, explosions and animation repairs (`B420` to `B422`, 12-28)

In the source, not yet in a full Unity build. "Off" switches are for comparing before and after. Scripted runs keep the new map dressing off unless they pass `-lr2Look` or `-lr2Places`, and the war lights off unless they pass `-lr2Look` or `-lr2WarLights`. More in [the update of 12-29](Updates/2026-12-29.md).

Picture: grade and HDR

| Switch | What it does |
|---|---|
| `-lr2BlandOld` | The flat, pale picture of 12-26 and 12-27 (grade and HDR curve). |
| `-lr2HdrStrength 0..1` | How far bright things climb towards the peak of an HDR display (default 1, 0 off). |
| `-lr2GradeCon <x>` | Contrast of the grade (Research edition only, like the other grade numbers). |
| `-lr2GradeSat <x>` | Saturation of the grade. |
| `-lr2GradeWarm <x>` | White balance temperature of the grade. |
| `-lr2GradeTint <x>` | White balance tint of the grade. |
| `-lr2GradeLift <x>` | How far the black end is raised in the dark. |
| `-lr2GradeToe <x>` | Strength of the toe of the tone curve. |

Explosions, smoke and gunfire

| Switch | What it does |
|---|---|
| `-lr2NoGritBlast` | The blasts as before `B420`. |
| `-lr2NoSimBlast` | The blasts without the simulated fire and smoke sheets. |
| `-lr2SheetDir <folder>` | Reads the sheets and `fire_sheet.bundle` from a folder, for a build that does not have them. |
| `-lr2SimGain <x>` | Brightness of the simulated fire (default 1). |
| `-lr2SimLamp <x>` | Strength of the lamp of a fireball (default 0.35). |
| `-lr2NoSmokeColumns` | The far smoke columns as soft puffs, as before. |
| `-lr2ColumnBlack <x>` | How pale the black columns are (default 1). |
| `-lr2ColumnGrey <x>` | How pale the grey columns are (default 1). |
| `-lr2ColumnGlow <x>` | Fire light on a column from below (default 0.75). |
| `-lr2ColumnSky <x>` | Sky light on a column in the dark (default 3). |
| `-lr2ColumnLog` | One log line for each smoke column. |
| `-lr2NoSlideFoot`, `-lr2NoSlideLead` | Coming up from a slide as before 12-30: the front leg follows the clip; the eye follows the hips. |
| `-lr2NoKnifeRage` | The stab of 12-28 (since 12-30: cocked by the ear, driven deep, twisted, torn out; the contact is at the same time). |
| `-lr2ThinMist` | The small dark blood puff of 12-26 (since 12-30 a red cloud that hangs longer, and one out of the back). |
| `-lr2FatTracers` | The wide tracers of V92 (since 12-30 a tracer never covers more than about 2.5 pixels of 1440 lines). |
| `-lr2NoBigGunFx` | Muzzle flash, tracers, sparks and far hits as before. |
| `-lr2BlastPerf` | Check: logs frame times and particle counts, one line for each 30 frames. |
| `-lr2NoNearBlast` | Blasts close to the player (haze, exposure, brightness and colour of the near smoke) as before. |
| `-lr2PairParts nearblast` (with `-lr2Look -lr2WeaponFxV2 -lr2BlastV2`) | Picture run: blasts 1.8 to 12 m from the eye, a picture every 50 ms, then their frame times. `-lr2NearCases frag2,frag3,wall` picks cases; `-lr2NearStorm` with `-lr2DarkAt 0.5` is the storm. |

Maps, big objects and lights

| Switch | What it does |
|---|---|
| `-lr2NoBigDetail` | The big objects (water tower, cranes, tanks, chimneys, ruins) as before. |
| `-lr2NoWar` | No new marks and litter on floors and walls. |
| `-lr2NoWarGround` | No new floor marks and litter. |
| `-lr2NoWarWalls` | No new wall marks. |
| `-lr2NoWarThings` | No war things on walls, roofs and outside the play area. |
| `-lr2NoPlain` | Containers, barriers, skips, walls and test panes without the new wear and paint. |
| `-lr2NoTown` | The older ruined houses on the horizon. |
| `-lr2NoBake` | Wall and floor marks stay decal projectors instead of being cut into meshes. |
| `-lr2NoSlimMeshes` | The large meshes of the places and the baked marks keep normals and tangents in full numbers on the graphics card (48 bytes a corner and not 36), for comparing. |
| `-lr2NoLetters` | The old single number on every container. |
| `-lr2NoFloorTones` | No new floor tones and no worn lines on the Test Range. |
| `-lr2NoGroundRepair` | The spoil on the Saltworks mounds by slope, and floor slabs and mortar patches with ruled edges, as before. |
| `-lr2NoBankFade` | 12-30: the spoil of the Saltworks mounds with the cut edge of before. Otherwise the drawn terrain (a copy, 2048 dots of layer mix) is painted with the same earth round the skin, thinning out over 0.3 to 1.5 m, with washes of grains over the line. |
| `-lr2BankFadeShow` | For the check: that paint in magenta and the washes in cyan, and every edge square in the log (`RIM x y z awayX awayZ`). |
| `-lr2NoSeaEnd`, `-lr2NoFootings` | Saltworks: the hill at the sea without the cut and the cliff; the background buildings over the slope without footings. |
| `-lr2NoWreckBeds` | The wrecks at the walls without the banks of stones under them. |
| `-lr2NoCrateLabels` | The old plate on the crates in place of the paper freight labels. |
| `-lr2NoRacking`, `-lr2NoPipeRuns`, `-lr2NoSacks` | Racking as plain boards; the Saltworks vent pipe without its elbow; the pallet sacks as boxes. |
| `-lr2NoSoftBeam` | Lamp beams as one flat card each. |
| `-lr2NoWarLights` | None of the new lights and no war sky. |
| `-lr2NoWarSky` | No flares, far shelling, far tracers, skyline glow or low cloud. |
| `-lr2NoPosts` | No new wall lamps, ceiling tubes, embers or puddles (ignored in a network match). |
| `-lr2OldStorm` | Lightning and storm light as before. |
| `-lr2WarLights` | Turns the war lights on in a scripted run. |
| `-lr2WarLog` | Check: logs where the war things stand and which load steps are slow. |
| `-lr2WarPerf` | Check: measures the cost of the war dressing by turning it on and off. |
| `-lr2WarSheet <folder>` | Check: saves the sheet of floor and wall marks as the graphics card holds it. |
| `-lr2WarLightsLog` | Check: logs where each war light stands and the load step times. |
| `-lr2WarLightsCost` | Check: turns the war lights off and on and logs frame times. |
| `-lr2NoFrameCuts` | War things, near houses and heaps as large merged meshes again (not cut by 24 m squares), and the war spot lamps and the flame cards beyond the walls back in the ray traced light. For comparing frame time and pictures. |
| `-lr2QaViews ["name:x,y,z,yaw,pitch;..."]` (with `-lr2QaBot -lr2QaFrames`) | Check: frame time of fixed views in place of the fight phases, so that two builds compare. Soldiers and drones are taken away. Each view settles 4 s and is measured 8 s (`-lr2QaViewSecs 4,8`), with a `FRAMES` line and a picture `view_<name>.png`. Without a list: four views of each map (town, yard, room, big). Fix the sky with `-lr2DarkAt 0` or `0.5`. Give `-lr2OutDir` as a full path. |
| `-lr2LookViews "name:x,y,z,yaw,pitch;..."` (with `-lr2QaBot -lr2LookShots`) | Check: clean pictures from these places (feet, degrees); the player is moved there too. |
| `-lr2ViewsAt "x,y,z,tx,ty,tz;..."`, `-lr2AllOuter` (with `-lr2LookShots -lr2WallShots`) | Check: only these views (eye and target), to compare builds from the same spot; or up to 99 outer views and not 5. |

Animation: stress and repairs

| Switch | What it does |
|---|---|
| `-lr2NoStress` | No stress in the drawn motion. |
| `-lr2Stress` | Turns stress on in a scripted run (live play has it on). |
| `-lr2StressHold 0..1` | Holds the stress at one value, for pictures. |
| `-lr2NoBodyGrit` | Other soldiers keep a calm body posture. |
| `-lr2NoBodyFix` | The repairs of the drawn body of other soldiers off. |
| `-lr2NoSwapKeep` | A crouched body may stand up again during a quick knife or a weapon swap. |
| `-lr2NoReloadHurry` | The first round after a reload with the trigger held leaves off the gun's line, as before. |
| `-lr2NoFastInspectOut` | The old, slow way out of the weapon inspect when the trigger ends it. |
| `-lr2NoWallSnap` | At a wall the gun comes onto its line late, as before. |
| `-lr2NoKnifeDrive` | The knife strike as before. |
| `-lr2NoReloadKeepAim` | R with a full magazine lets the aim dip, as before. |
| `-lr2NoThrowOutOfSprint` | A grenade thrown in a sprint is hidden by the sprint carry, as before. |
| `-lr2NoThrowWeight` | No jab of the gun at the release of a grenade. |
| `-lr2NoFireSpread` | Fired out of the inspect or a slide's start, the drawn gun turns onto its line in one frame, as before (default: over three). |
| `-lr2NoThrowSnapEase` | The wrist of a grenade throw snaps over in three frames, as before. |
| `-lr2NoKnifeSeen` | The quick knife is drawn back out of the picture, as before. |
| `-lr2NoSlideReach` | In a slide the left hand comes off the gun, as before. |
| `-lr2SlideSpine` | Off by default: the trunk of a slide as one even curve. It moves the head and arm hit boxes. |
| `-lr2NoSlideFireTurn` | In a slide the drawn gun does not turn onto the line of sight when the trigger is pulled. |
| `-lr2NoSlideRecoil` | The old smoothing of the gun in a slide, which also removed its recoil. |
| `-lr2NoStairSwing` | The old swing of the feet on stairs: the cap on the drawn feet is off. |
| `-lr2StairSwingBoxes` | Puts the cap on the foot swing into the leg planner too, so the leg hit boxes move with it. |
| `-lr2NoProneKeep` | Prone, a quick knife or a weapon swap stands the body up, as before. |
| `-lr2NoRiseGlide` | Getting up at a wall, the camera leaves the wall in one frame, as before. |
| `-lr2NoStressTune` | The stress curve of round one: a plate hit does not count. |
| `-lr2NoFightAct` | Without the round-two acting: flinch, stagger, heavy gun at a start or stop, the jar on a stop and the jerk at a near round. |
| `-lr2NoShellAhead` | The dropped gun is built in the frame of the death, as before. |
| `-lr2NoDressAhead` | A gun's finish is built at the first change to that gun, as before. |
| `-lr2NoKillcamWarm` | The killcam's copies of the soldiers wake only at the cut. |

Checks for the animations

| Switch | What it does |
|---|---|
| `-lr2PairParts combo` | Picture run: actions started on top of other actions and while firing. |
| `-lr2ComboGun n` | With `combo`: the gun (0 MK18, 1 AK-12, 2 AK-74N, 3 FAL, 4 SVD, 5 MK23). |
| `-lr2ComboSets a,b` | With `combo`: which case sets (`solo`, `pairs`, `fired`, `chains`). |
| `-lr2ComboFilter <text>` | With `combo`: only the cases that match. |
| `-lr2ComboPhases a,b` | With `combo`: at which points of the first action the second one starts. |
| `-lr2ComboChains n`, `-lr2ComboSeed n` | With `combo`: how many random chains, and their seed. |
| `-lr2ComboKeys "<cases>"` | With `combo`: cases written by hand instead of the list. |
| `-lr2ComboFrom n`, `-lr2ComboSeconds s` | With `combo`: start at case n, and stop after s seconds. |
| `-lr2ComboStrips n`, `-lr2ComboFull`, `-lr2ComboFrames` | With `combo`: strips of the worst cases, full pictures, and every frame in the table. |
| `-lr2ComboSide` | With `combo`: also a side view of the gun. |
| `-lr2ComboProbe` | With `combo`: hit boxes, drawn arms and the line of a shot of every frame into `probe.tsv`. |
| `-lr2ComboFilm a-b,c-d` | With `combo`: those frames of every case as pictures, from the eye and from his left side. |
| `-lr2PairParts grit`, `gritfight` | Picture run: films another soldier from the side and from an enemy's eye; `gritfight` films bots fighting. |
| `-lr2GritCases a,b`, `-lr2GritViews a,b` | With `grit`: which actions and which views. |
| `-lr2PairFps n` | The picture runs at another frame rate (default 60). |
| `-lr2HitchDrive` | With `-lr2InputProbe`: swaps, deaths and respawns over and over, with every frame's time. |
| `-lr2HitchShots` | With `-lr2HitchDrive`: pictures of the first replays. |

The network switches of this work (`-lr2NetAnim`, `-lr2NetAnimBlocks`, `-lr2NetShotTrace`, `-lr2OldCopy` and the others) are in the [multiplayer](#multiplayer-b320-b322-12-18) table.

| Tool | What it does |
|---|---|
| `py -3 Tools/blast_sheets_pack.py <sheets> <linear frames> <out> [name...]` | Packs the simulated fire and smoke sheets into the files the game loads (`Resources/LR2/FX/blast_*.bytes`). |
| `py -3 Tools/precompile_player.py <build folder>` | Compiles a finished build's libraries ahead of time (see the `-lr2NoJitWarmup` rows above; `--undo` puts the plain ones back). |

## Latency, HDR and organic motion (`B259` to `B265`)

| Switch | What it does |
|---|---|
| `-lr2Hdr 0\|1` | `B259`: HDR output off or on (scripted runs are in the normal range without it) |
| `-lr2HdrRichColour` | `B418`: the HDR colours from before V84 (rich, orange in a low sun) |
| `-lr2NoKnifeHold` | `B418`: F without the repair of the view jump at the knife draw (every gun) |
| `-lr2ThinMist` | `B428`: blood in the air as before V94 |
| `-lr2NoMagDrop` | `B435`: the used magazine does not fall |
| `-lr2StarFlash` | `B438`: the old muzzle flash with rays |
| `-lr2LongSparks` | `B438`: the old, longer sparks of hits |
| `-lr2NoPropParts`, `-lr2PropParts` | `B439`: small objects break as before, or the new breakage also in scripted runs |
| `-lr2NoGreatBlast`, `-lr2NoGreatTank`, `-lr2NoExtraBarrels`, `-lr2GreatBlast` | `B440`: all of it off, only the great tank off, only the extra barrels off, or on in scripted runs |
| `-lr2BreakShots` (with `-lr2QaBot -lr2Look -lr2LookShots -lr2PropParts -lr2GreatBlast -lr2BlastV2 -lr2ScorchV2 -lr2WeaponFxV2`) | Check: pictures and frame times of one object of every kind being shot, and of the great tank. `-lr2BreakTankOnly`: only the tank. `-lr2BreakOnly locker,barrel`: only objects with these words in their names |
| `-lr2FrameGen 1..4`, `-lr2FrameWarp 0\|1` | `B260`, `B262`: pictures shown per rendered one (1 = off) and frame warp |
| `-lr2Reflex 0\|1\|2` | `B261`: NVIDIA Reflex off, on, on + Boost |
| `-lr2NoOrganic`, `-lr2Organic` | `B265`: organic recoil, sway and motion off everywhere, or on in scripted runs |

## Manhattan (B426)

The map is made by one C# generator (`Runtime/World/City/`). The plan is data written by `py -3 Tools/city/plan_draw.py`.

| Tool or flag | What it does |
|---|---|
| `-lr2City` (built game, scene `LR2_AimLab`) | Builds the city at run time inside the Aim Lab, so that a change of C# can be seen without a Unity build. Logs of such a match carry `LR2_AimLab`. |
| `-lr2CityTex <folder>` | Pictures of the placeholder materials (`<name>_diff.jpg`, `_nor.jpg`, `_arm.jpg`). Used by the trial and by the bake. |
| `-lr2CityShots dusk\|storm\|both`, `-lr2CityShot x,y,z,yaw,pitch,name`, `-lr2CityOnly`, `-lr2CityQuit`, `-lr2CityCheck` | Pictures from fixed cameras; the check writes the ways over the nav mesh and a hash of the colliders. |
| `Unity -batchmode -executeMethod LR2.EditorTools.LR2BuildPipeline.BuildManhattanBatch -lr2CityTex <folder> -quit` (menu **LR2 > Build Manhattan Only**) | Bakes `Assets/LR2/Scenes/LR2_Manhattan.unity` with its nav mesh, minimap and menu picture, and adds it to the build list. Meshes and materials go into `Assets/LR2/Generated/City/` (not in git). The other maps are not touched. Not run yet. |
| `-lr2QaBot -lr2QaFrames -lr2QaViews` | On the city: the four views town, yard, room, big. |
| `-lr2AimBench -lr2BenchScene LR2_Manhattan -lr2CityCheck -lr2CityEventCheck -lr2CityJump` | Bot match on the baked map with the event check. `-lr2Scene` alone stays in the menu, where the city check says OK without testing anything. V97: 1233 colliders, hash 420B0A89. |

A build without the baked scene leaves Manhattan out of the map pickers. Network protocol is 11 since the city was added as map 5.

## Jungle and desert (B431, B432)

Maps 6 and 7. They are not baked: one C# generator each (`Runtime/World/Jungle/`, `Runtime/World/Desert/`) builds the map when the match loads. Their scenes `LR2_Jungle.unity` and `LR2_Desert.unity` are copies of the Aim Lab's scene under the map's name. The map's host puts the Aim Lab's own scenery away and builds in its place. `LR2MapBuilder.EnsureShellMaps` runs in every player build: it copies the Aim Lab again when that was built anew and puts the scenes in the build list. `BuildJungle` and `BuildDesert` (a real bake) exist but were never run.

| Tool or flag | What it does |
|---|---|
| `-lr2Jungle`, `-lr2Desert` (scene `LR2_AimLab`) | The same map inside the Aim Lab's scene, for a build without the new scenes. |
| `-lr2JungleCheck`, `-lr2DesertCheck` | Ways over the nav mesh and sight between the start points, in the log. |
| `-lr2DesertStorm 0..1`, `-lr2DesertStormAt <s>`, `-lr2DesertBoomAt <s>`, `-lr2DesertWeather 0..1` | Sandstorm strength, its start, the fall of the mast, the share of the match the weather shows. |
| `-lr2JungleEventAt 0=20,1=35` | The second at which each of the jungle's events happens. |
| `-lr2MapTrip Jungle,Foundry,Desert [-lr2MapTripSeconds 20]` (Research, `-lr2OutDir`) | From the menu into a bot match on each map and back, by the menu's own way and behind the loading curtain. Pictures of the map picker, the curtain, the match and the menu after it; lines `[LR2] MAP TRIP` with the load times, the sounds that play and what is still in memory that the first menu did not have. |
| `-lr2NetNext <map> [-lr2NetNextAfter 30]` (with `-lr2NetTest`, on every PC) | A network test over two matches: the host takes everybody back to the lobby and starts the second one on that map. |
| `py -3 Tools/compare_map_hash.py host.log client.log` | Did every PC build the same map? Compares the lines `[LR2] MAP HASH` (colliders, drawn meshes, start places, nav mesh). |

The list of these maps is `LR2BuiltMaps.All`. Mars and moon came in the same way. One more map of this kind needs: a line there; its scene, name and description at the end of the lists in `LR2Session` (append only, the index is the map's number in the network); a colour in `MainMenuController.BuildProceduralMapSprite`; a menu picture `Resources/LR2/MapPreviews/Preview_<scene>.png`; and a host that asks `LR2BuiltMaps.Baked(scene)` instead of the scene's name.

Manhattan and every later map are only in the owner's edition: the public build leaves their scenes out (`LR2Session.InPublicEdition`), and a map without its scene is in no picker. Their menu pictures are still in the files of the public build.
| `-lr2MapCost [names]` | With `-lr2QaBot -lr2QaViews` and about 105 s per view (`-lr2QaViewSecs 2,105`): hides one part of the map after the other and logs what each costs (frame, card, triangles, draws). Names limit it to some parts. |
| `-lr2BuildClock` | The time of each step of the map's build, in the log. Judge it with the DLL compiled ahead (without `NOAHEAD=1`) and no other game running. |
| `-lr2NoMapSteps`, `-lr2MapSquare <m>` | The map's squares without their two coarser distance steps; another edge length of a square. |
| `-lr2StreakWide`, `-lr2StreakClear`, `-lr2StreakBright` | Factors on the falling rain of the jungle (width, opacity, brightness). |
| `-lr2DesertFoes`, `-lr2OilGround 0..1` | Soldiers standing still in the oil field (with `-lr2DesertCheck`), and how far the ground there is pale with black spills: for pictures of how well they stand out. |
| `-lr2JungleSun <lux>` | Another sun strength on the jungle map, for finding out what is lit by it. |

**Squares.** `LR2MapCells` takes the small and middle-sized meshes of both maps, sorts them into squares (jungle 24 m, desert 30 m) and merges each square per material. Every square has three distance steps in a `LODGroup`: all of it near, a coarser one from about 35 m, a still coarser one without small parts and without the shadows of leaves from about 65 m. The work runs on other threads. Colliders are separate and do not change. New map code hands its meshes to `c.Cells.Add(...)`.

**Building beside the main thread.** `LR2Later` shapes a large part on another thread and notes what only the main thread may do. `LR2MeshCook` lets physics prepare mesh colliders there; flush it before the first ray. `LR2LatePictures`, `DesertLandMats.FillIn` and `JungleTerrain.Pictures` put painted pictures into their textures at the end of the build. `-lr2BuildClock` names each single thing that holds the main thread for more than 14 ms.

## Mars and moon (B433, B434)

Maps 8 and 9, built when the match loads, like the jungle and the desert (`Runtime/World/Mars/`, `Runtime/World/Moon/`). Their scenes `LR2_Mars.unity` and `LR2_Moon.unity` are copies of the Aim Lab's scene. Network protocol is 14.

- **Menu pictures.** `Resources/LR2/MapPreviews/Preview_LR2_Mars.png` and `Preview_LR2_Moon.png`, 960x540, are stills of the film stage in the game.
- **Blood by the air of the place** (`LR2HitFx.AirOf`, `LR2AirVolume.AirAt`). In a pressurised dome it is as on Earth. On Mars the cloud lives about half as long. In a vacuum no cloud hangs: a short burst, and drops in arcs by the map's gravity. On both maps stains dry dull, in the domes too (`LR2BloodStains.Gloss`).
- **What can break.** On the moon three domes (`-lr2MoonCrackAt <second>` bursts the atrium in a scripted match). On Mars the two parapets of the drill deck and the two of the lab roof; they have a renderer of their own, because `NetWorld` gives a number only to walls that have one. `-lr2NetWallShots <n>` breaks the long ones.
