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
| HLI v3 iteration bench | One iteration in the built player (full frame rate, `-lr2NoCaptures`): four 120 s FFA benches (2 `HumanLike` vs 3 `HumanFitted`, difficulty 3) on Saltworks, Deadsector, Foundry and TestRange, then the v3 evaluator. Uses the bench copy `H:\Unity Projects\GitHub Repos\LeadRush 2\_Local\LR2_HLI_Bench`, so the play build's profile never changes | `powershell -ExecutionPolicy Bypass -File Tools/run_hli3_iteration.ps1 -Tag v3iNN [-ProfileJson <candidate.json>] [-Note <text>] [-SkipEval]` | `Logs/LR2_HLI3_Tel_<Tag>/`, `Logs/LR2_HLI_SelfImprove/<Tag>_profile.json`, `_code/`, `_hli3.json` / `.md`. Prints `FRAME RATE WARNING` (also appended to `<Tag>_hli3_eval.txt`) when a map samples below `-MinSampleHz` (default 75; normal is 82-155), since other load on the machine skews the frame-rate-sensitive terms (v3i29/v3i30) |
| HLI v3 evaluator and scoring | 255 measures in 14 domains on 2-minute segments, robust z against the player's sessions (`5_Tokey_2aiA`, `4_Tokey_3hjH`, `3_Tokey_Rq4f`), a biomechanics gate and a LightGBM detector (C2ST). Study tools: `by_range.py`, `explain_page.py`, `presses.py`, `sufficiency.py` | `py -3 Tools/hli3_eval.py bench --tel <dir> --tag <Tag> [--note <text>] [--rescore]` (code in `Tools/hli3/`) | `Docs/Research/HLI_v3/iterations/<Tag>.json`, `ITERATIONS.md`, `FEATURES.md`, `BY_RANGE.md` |
| HLI v3 README updater | Regenerates the HLI block in `README.md` and the iteration table in `Docs/Research/HLI_v3/README.md` from `iterations/v3i*.json`. Run after every bench, before the push | `python Tools/hli3/readme_update.py` (repo root) | `README.md` (between the `HLI3` markers), `Docs/Research/HLI_v3/README.md` |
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
| Agent bridge commands | Refresh, rebuild weapons/characters/maps, build Windows player, HUD audit, play or stop | `refresh`, `build-weapons`, `rebuild-chars`, `rebuild-all`, `build-player`, `bot-hud-audit`, `play <scene> <seconds>`, `stop` |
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
- `Docs/Research/DATA_COLUMNS.md` & `Docs/Research/HUMAN_LIKENESS_EVALUATION.md` describe the `InvasionFramerate`-modeled `Data/` external telemetry layout (`Data/SessionState.csv`, `Data/Presets/`, `Data/Profiles/human_behavior_fit.json`, `Data/Logs/<id>_<runId>/`), CSV schemas, HLI formulas, and C1–C3 heatmap results.
- The standalone Windows build output path (`11.23.26.1+`) is `H:/Unity Projects/Builds/Lead Rush II/Lead Rush II.exe`.
- The play build (`12.15.26.4`, 12-15) is in `H:/Unity Projects/Builds/Lead Rush 2`. The build pipeline copies `Data/Logs/BotRecordings` (the recorded `TOKEY FIT` bench matches the Turing study replays, `TOKEYFIT_v3i27`) and `Data/Profiles/human_behavior_fit.json` (`v3i27` in `12.12.26.6`, Candidate P, `v3i74`/`v3i76` mean 79.43, in `12.15.26.1`) next to the exe. Shipping another run requires staging its telemetry folder under `<project>/Data/Logs/BotRecordings/`, deleting the old folder from both places, and rebuilding. When the run needs no new code, copying the profile and the recordings folder into the build's `Data/` does the same without a rebuild. The bench player is in `H:/Unity Projects/GitHub Repos/LeadRush 2/_Local/LR2_HLI_Bench`. Details are in [`TURING_REPLAY_STUDIO.md`](Research/TURING_REPLAY_STUDIO.md).

## Weapon-stability, LLM & Experiment Telemetry switches (`B125`, `B127`, `B151`, `B154`–`B156`)

| Switch | What it does |
|---|---|
| `-lr2AimBench` | AI vs AI bench with the weapon-flip detector: per-frame muzzle vs aim, a 40-frame black box per event, spike counters, `teams.csv` |
| `-lr2Look`, `-lr2WeaponFxV2`, `-lr2RecoilV2` | Turn the colour and light per map, the new weapon effects with bullet holes, and the stronger recoil on in a scripted run. Without them scripted runs keep the state of 12-14, so bench scores stay comparable (`B238`, `B242`, `B254`, `B251`) |
| `-lr2LookShots` | With `-lr2QaBot`: pictures instead of checks. Alone: each view without and with the look, the capture tower in all states. With `-lr2HoleShots`: bullet damage on every surface. With `-lr2WallShots`: the broken walls at eye height. With `-lr2RainShots`: full rain in four directions and from a room, with a count of drops that went through a roof. PNGs go to `<-lr2OutDir>/lookshots` |
| `-lr2AblateLayers Sway,Ads,...` | Sets those Kinemation layer types to weight 0 during the bench, to find which layer turns the weapon |
| `-lr2AdsWallCheck` | First-person check: aiming into a wall head-on, at 45 degrees, into a soldier and dying against a wall (`adswall.csv`) |
| `-lr2FlipGuard` | Turns on the after-animation flip clamp (off by default since the root causes were fixed) |
| `-lr2SharedIkMotions`, `-lr2NoItemReset` | Restore the old behaviour (shared motion assets, no gun-pose reset) for A/B tests |
| `-lr2LlmTeams Alpha,Bravo`, `-lr2LlmMode Commander\|TacticalMicro\|AvatarPilot`, `-lr2LlmModel <name>`, `-lr2LlmInterval <s>`, `-lr2GroqKeyFile <path>` | LLM integration depth & model/interval switches; key reads from `GROQ_API_KEY`, `-lr2GroqKeyFile`, or fallback `groq_api_key.txt` |
| `-lr2BenchArchetypes Alpha=DumbRobotic,Bravo=HumanLike`, `-lr2AlphaDiff 0..3`, `-lr2BravoDiff 0..3` | Assigns per-team `BotArchetype` (`HumanLike`, `DumbRobotic`, `LlmEnhanced`, `HumanFitted`) and difficulty tier during `-lr2AimBench` |
| `-lr2RecordTelemetry`, `-lr2TelemetryOut <dir>` | Enables zero-stutter `schemaVersion=5` telemetry at one sample per frame (default) or 60/30/20 Hz (71-column `Ticks_*.csv`, 31-column `Summary_*.csv`, optional 19-column `Targets_*.csv`, `Pose_*.lr2p`, `Meta_*.json` with `operatorName`, `measuredSampleHz`, and `inputSettings`) outside the Experiments tab or redirects output directory |
| `-lr2BotDebugHud [0\|1\|2]` | Session-only override (`BotDebugHudCliOverride`, not saved) for the bot debug HUD: `0` Off, `1` Followed bot (also the flag alone), `2` All bots with overhead badges; `F3` or **SETTINGS > GAMEPLAY > AI DEBUG HUD** still cycle it. See [Bot debug HUD](#bot-debug-hud-ai-vs-ai-b181) |
| `-lr2NoCaptures`, `-lr2QuitOnDone` | HLI v3 bench switches (12-10): skip every screenshot burst (each full-window PNG, about 8 MB, stalls frames while the bots are measured) and quit when the bench ends. Used with `-lr2AimBench` by `Tools/run_hli3_iteration.ps1`. The editor batch build takes `-lr2BuildOut "<folder>/Lead Rush II.exe"` to build into the play folder or the bench copy |
| `-lr2Mute` | Silent run (12-13, user: "when testing in bg no sound"): master volume 0 from startup (`LR2Settings.MuteForRun`). Any `-lr2AimBench` run and every batch-mode run are muted even without it; `Tools/run_hli3_iteration.ps1` passes it. Builds from 12.13.26.1 on |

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
| `-lr2NoPoses`, `-lr2PoseHz N` | do not record the pose log, or record it at N Hz (0 = every frame) |
| `-lr2ReplayCheck <logs folder>` | open WATCH MATCH on the first logged match with a pose log, screenshot eye and chase view every 3 s, log the replay path, quit (`<-lr2OutDir>/replaycheck`) |
| `-lr2ReplayNoPoses` | replay without the pose log (the old re-simulation), for comparison |
| `-lr2NoPerfGovernor` | disable `LR2PerformanceGovernor` for this run (`B226`) |

The HLI benches pin the old rendering. `run_hli3_iteration.ps1` and `run_hli_iteration.ps1` pass `-lr2NoPoses -lr2Quality Performant -lr2NoRayTracing -lr2LegacyLighting -lr2Sky Physical` (plus `-lr2Mute` in `run_hli3_iteration.ps1`). That is exactly what the benches ran before 12-12, since this machine's saved preset pointed at Performant through the old inverted mapping, and DXR cannot run there. These switches must not change between iterations, or frame-time and bot terms stop being comparable.

Two tools run outside Unity:
- `python -I Tools/lr2p/lr2p_read.py <Pose_X.lr2p> [--ticks Ticks_X.csv] [--json out.json]` decodes a pose log and reports samples, rate, bytes per sample, compression and the root position error against the Ticks CSV.
- `python -I Tools/hdri/hdri_measure.py Assets/LR2/Resources/HDRI/*.hdr` reproduces the sun direction, clamp and sky lux values in `LR2SkyCatalog.cs`.
