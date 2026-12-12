# Lead Rush II Project History

## Origins: LeadRush HD

Lead Rush II is the Unity 6 HDRP successor/rebuild of the older **LeadRush HD** mother
project. The mother repository is
[Tokey/LeadRushHD](https://github.com/Tokey/LeadRushHD), and the local legacy build is
`H:/Unity Projects/Builds/Lead Rush HDRP/LeadRushHDRP.exe`.

The legacy project established the original arena-shooter direction: first-person combat,
enemy and round management, HUD/minimap concepts, local player/enemy CSV data, and
standalone HDRP build workflows. Lead Rush II deliberately preserves some legacy entry
points in `Assets/` for compatibility while moving active gameplay onto the LR2 runtime.

## Legacy scripts still in the repository root

- `Assets/GameManager.cs`, `Assets/RoundManager.cs`, and
  `Assets/InGameScripts/EnemyManager.cs` belong to the earlier project generation.
- `Assets/PlayerStats.cs`, `Assets/GameUI.cs`, `Assets/LightSwapper.cs`,
  `Assets/SkySwapper.cs`, `Assets/TextureSwapper.cs`, and
  `Assets/EnvironmentPEDisabler.cs` remain from legacy scenes/builds or utility passes.
- Active LR2 work lives under `Assets/LR2/Runtime`, `Assets/LR2/Editor`, and
  `Assets/LR2/Scenes`; derived/generated content should be produced through LR2 builders
  rather than editing generated scenes or prefabs by hand.

## Rebuild timeline

- **2026-11-16:** Lead Rush II rebuild began, with Claude establishing generated maps,
  weapons, soldier rigs, bots and the initial AI workflow.
- **2026-11-17, morning:** HumanPose and shoulder-camera diagnosis, Kinemation
  retargeting, reload motion, recoil/TTK tuning and Hor+ FOV work.
- **2026-11-17, afternoon/evening:** procedural and atmospheric map work, weapon FX,
  menu/HUD work, automated QA, visible pose checks and cross-agent reviews.
- **2026-11-17 late evening:** Copilot joined for laser, audio, bot-AI documentation,
  glass, typography research, QA and world/atmosphere components.
- **2026-11-18:** protocol v3 added clocked work, process locks, measured cross-review
  ledgers and bug-first lane priorities. The rebuild also added Free-for-All Capture
  the Flag (per-combatant capture progress and scoring), the `-lr2Weapon <id>` pose
  check selector for per-gun first-person verification, nine looping 1:1 bot-AI
  explainer GIFs, and the three-tab interactive manual at `Docs/Bot/bot-brain.html`
  (merged the same day into the [Bot Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html); the old page now redirects there).
- **2026-11-19 to 11-22 (`11.22.26.1`):** Unified **Bot Lab** (`Bot/bot-lab.html`), resolved B125 shared `IkMotion` race conditions, added title tiles & `CALLSIGN` (`MainMenuController`), implemented [`DECISION_PROVENANCE.md`](AI_Collaboration/DECISION_PROVENANCE.md), reverted the default character animation driver cleanly onto Kinemation's OG `FPSGenericPlayer` (`B136`), upgraded circular `LR2/PipScope` sights, and rebuilt the audio/music stack across all 4 maps.
- **2026-11-23 (`11.23.26.1`):** Re-enabled visible Mixamo SWAT + Ghost skull mask via `GenericBoneMirror` (`handErr <= 0.004 m`) & `KillcamDirector` execution order 600 parity, added multi-layer HDRP `VolumetricClouds`, completed the **Lead Rush II** global rename (`B148`), shipped 3-mode Groq LLM integration + 8-matchup study ([`LLM_BOT_STUDY.md`](AI_Collaboration/LLM_BOT_STUDY.md), [`LLM_BOT_IMPLEMENTATION.md`](Guides/LLM_BOT_IMPLEMENTATION.md)), and published per-model token rankings (`B150`).
- **2026-11-24 (`11.24.26.1`):** Split Combat Lobby into **SKIRMISH** | **EXPERIMENTS** (moving **AI vs AI** and customizable N-match blocks into Experiments with Blind Mode & presets), added **`InvasionFramerate`-style `Data/` zero-stutter telemetry** + async Saving overlay, implemented & calibrated **`DumbRobotic`** (`24–25` Veteran K/D parity vs `HumanLike`, yet `47.6%` HLI failing the Turing bar), enabled **1v1/FFA `LlmEnhanced` bots**, built offline heatmap/C2ST/equation fitting ([`Tools/analyze_experiment_session.py`](../Tools/analyze_experiment_session.py)) + **`HumanFitted`** clones (`human_behavior_fit.json`), and upgraded [`Docs/Bot/llm-architecture.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html) with 9 live maneuver animations and C1–C3 20 Hz heatmaps ([`HUMAN_LIKENESS_EVALUATION.md`](Research/HUMAN_LIKENESS_EVALUATION.md), [`DATA_COLUMNS.md`](Research/DATA_COLUMNS.md)).
- **2026-11-26 to 11-27 (`11.26.26.1`, `11.26.26.2`, `11.27.26.1`):** Claude checked the 11-24 work in the editor: hands back on
  the gun, iron sights on every gun, Kinemation's core code back to the vendor version plus four documented patches, strafing
  shots and tracers that stay with the gun, and ADS two to three times as fast (`B161`-`B179`). Measurements are in the
  [Weapon IK report](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Animation/weapon-ik-report.standalone.html).
- **2026-11-29 (`11.29.26.1`):** Claude and Gemini worked in parallel again: the rear sight no longer clips (`B180`, near plane
  15 mm), bots no longer jerk their guns in the AI-view killcam (`B182`), an `F3` bot debug HUD for AI vs AI (`B181`), and the
  human bot fitted to one session of the developer's play, with version 3 of the telemetry (`B183`). Details:
  [What's new on 2026-11-29](Updates/2026-11-29.md).
- **2026-11-30 to 12-02:** bot first-person camera parity in spectator eye view, replays and killcams (`B186`), live virtual
  inputs and the LLM wire on the bot HUD (`B185`), a Human-Likeness Index page (`B194`), a verified three-folder schema 4
  telemetry, and the 57-slide presentation.
- **2026-12-07 to 12-10 (`12.07.26.1` to `12.10.26.7`):** Turing test mode in Spectate (blind rating of human playbacks against
  bots), Aim Lab, `HUMAN` bot subtypes (`RESEARCH` / `TOKEY FIT` / `PRO STYLE`), a 5-tier difficulty ladder, adaptive spectrum,
  schema 5 telemetry, the HLI v2 fit (`TOKEY FIT` 79.92 %) and a fair whole-match human ceiling (73.9). On 12-10 **HLI v3**
  replaced it: 242 measures in 14 domains (255 from that night's f3 set) plus a detector, benched in the player build. First run `v3i01` scored 30.5.
  The killcam became a true replay.
- **2026-12-11 (`12.11.26.1` to `12.11.26.10`):** 19 benches, `v3i07` to `v3i25`, took `TOKEY FIT` from 68.9 (`v3i06`, 12-10 23:48) to **80.77**
  (segment mean 93.3, detector AUC 0.839; target 90, the player's held-out matches about 96). New bot knobs, all off by
  default: look-around and grenade data from the nda4 session, the player's pan curves, sight-raise rhythm, and a movement
  key mix with an S filter, sights down for big turns (`v3i23`), step pans and a look-down while hunting (`v3i24`). The Turing tab became a Replay Studio (every setting configurable, clips that loop until rated,
  meaningful moments, recorded bots). The shipped profile moved from HLI v2 iter29 to `v3i17`, `v3i21` and `v3i22`. See
  [HLI v3](Research/HLI_v3/README.md) and [Replay Studio](Research/TURING_REPLAY_STUDIO.md).
- **2026-12-12 (`12.12.26.1` to `12.12.26.5`):** replays looked wrong because they re-simulated animation from a few logged
  flags. Every match now writes a lossless pose log (`Pose_*.lr2p`: every transform of every soldier at 60 Hz, about 1 KB per
  soldier-frame), and the Replay Studio plays it back (`B212`). Lighting revamp (`B213`): CC0 HDRI skies turned to each map's
  sun, storms that close over them, screen-space or ray-traced GI, reflections, AO and sun shadows by tier, and fixed graphics
  presets. HLI benches stay pinned to the old lighting. See [Lighting](LIGHTING.md). HLI: a detector study showed no single tell (all
  19 main window features matched: AUC 0.70); `v3i26` brought the bot's fire share half way to the player's (78.77), and `v3i27` (keys, tracking, look offsets) scored
  **87.39** (segments 96.0, detector AUC 0.768); its replicate `v3i28` scored 82.96, and `v3i27` shipped in play build `12.12.26.6`.
  `v3i29` added code knobs (keys after sight is lost, smaller roam pans, a pause before raising sights). It scored 85.23, but on a loaded machine; clean (`v3i31`) it scored 81.09,
  so `v3i27` stays shipped. The bench script now warns when a map samples below 75 Hz.
  `v3i32` (the sprint hold off again) scored 81.58 with the medians closest to the player so far; gated `E_tremor` segments hold it down. `v3i33` (build `12.12.26.8`) made tremor depend less on range: far fixed, close
  overshot (77.64); `v3i34` (76.74) matched tremor by range, but fast-target runs still gate segments. The v3i27 profile on the new build (`v3i35`) scored 82.65,
  a three-run mean of 84.3 that candidates must beat over two runs. Candidate A (`v3i36`/`v3i37`, 73.70/80.85) did not; nor did B
  (`v3i38`/`v3i39`, a wider far fire gate: 86.95/78.78), though its fire share and pooled AUC improved. Candidates C (`v3i40`/`v3i41`, B + key mix)
  and D (`v3i42`/`v3i43`, B + sprint-only turn speed: 82.59/79.38) and E (`v3i44`/`v3i45`, longer walking pan gaps:
  73.92/80.00) and F (`v3i46`/`v3i47`, walker pan pacing unless really sprinting: 75.95/81.83,
  best pooled AUC) and G (`v3i48`/`v3i49`, skip heard-only Engage looks: 74.79/82.75) were rejected too.

## What LR2 added

LR2 is a Unity 6000.5.0f1 HDRP project organized around generated content and reusable
runtime contracts. It adds humanoid retargeting and full-body first-person/third-person
presentation, procedural reload and recoil, surface-aware impacts, killcams, bot utility &
Groq LLM AI (`Commander` / `TacticalMicro` / `AvatarPilot`), data-driven `HumanFitted` &
robotic control archetypes, map-specific lighting/weather, HDRP glass and environment
realism components, camera shake, persistent settings, automated QA, and `InvasionFramerate`-modeled
`20–60 Hz` experiment telemetry logging.
