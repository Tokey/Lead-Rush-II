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

- On 2026-11-16 the Lead Rush II rebuild began, with Claude establishing generated maps,
  weapons, soldier rigs, bots and the initial AI workflow.
- The morning of 2026-11-17 covered HumanPose and shoulder-camera diagnosis, Kinemation
  retargeting, reload motion, recoil/TTK tuning and Hor+ FOV work.
- The afternoon and evening of 2026-11-17 covered procedural and atmospheric map work, weapon FX,
  menu/HUD work, automated QA, visible pose checks and cross-agent reviews.
- Late in the evening of 2026-11-17, Copilot joined for laser, audio, bot-AI documentation,
  glass, typography research, QA and world/atmosphere components.
- On 2026-11-18, protocol v3 added clocked work, process locks, measured cross-review
  ledgers and bug-first lane priorities. The rebuild also added Free-for-All Capture
  the Flag (per-combatant capture progress and scoring), the `-lr2Weapon <id>` pose
  check selector for per-gun first-person verification, nine looping 1:1 bot-AI
  explainer GIFs, and the three-tab interactive manual at `Docs/Bot/bot-brain.html`
  (merged the same day into the [Bot Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html); the old page now redirects there).
- From 2026-11-19 to 11-22 (`11.22.26.1`), the work unified the **Bot Lab** (`Bot/bot-lab.html`), resolved the B125 shared `IkMotion` race conditions, added title tiles and `CALLSIGN` (`MainMenuController`), implemented [`DECISION_PROVENANCE.md`](AI_Collaboration/DECISION_PROVENANCE.md), reverted the default character animation driver cleanly onto Kinemation's OG `FPSGenericPlayer` (`B136`), upgraded the circular `LR2/PipScope` sights, and rebuilt the audio/music stack across all 4 maps.
- On 2026-11-23 (`11.23.26.1`), the visible Mixamo SWAT and Ghost skull mask were re-enabled via `GenericBoneMirror` (`handErr <= 0.004 m`) and `KillcamDirector` execution order 600 parity. The same build added multi-layer HDRP `VolumetricClouds`, completed the **Lead Rush II** global rename (`B148`), shipped the 3-mode Groq LLM integration with an 8-matchup study ([`LLM_BOT_STUDY.md`](AI_Collaboration/LLM_BOT_STUDY.md), [`LLM_BOT_IMPLEMENTATION.md`](Guides/LLM_BOT_IMPLEMENTATION.md)), and published per-model token rankings (`B150`).
- On 2026-11-24 (`11.24.26.1`), the Combat Lobby was split into **SKIRMISH** | **EXPERIMENTS** (moving **AI vs AI** and customizable N-match blocks into Experiments with Blind Mode and presets). The same build added **`InvasionFramerate`-style `Data/` zero-stutter telemetry** with an async Saving overlay, implemented and calibrated **`DumbRobotic`** (`24–25` Veteran K/D parity vs `HumanLike`, yet `47.6%` HLI failing the Turing bar), enabled **1v1/FFA `LlmEnhanced` bots**, built offline heatmap/C2ST/equation fitting ([`Tools/analyze_experiment_session.py`](../Tools/analyze_experiment_session.py)) with **`HumanFitted`** clones (`human_behavior_fit.json`), and upgraded [`Docs/Bot/llm-architecture.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html) with 9 live maneuver animations and C1–C3 20 Hz heatmaps ([`HUMAN_LIKENESS_EVALUATION.md`](Research/HUMAN_LIKENESS_EVALUATION.md), [`DATA_COLUMNS.md`](Research/DATA_COLUMNS.md)).
- From 2026-11-26 to 11-27 (`11.26.26.1`, `11.26.26.2`, `11.27.26.1`), Claude checked the 11-24 work in the editor. The check put
  the hands back on the gun and iron sights on every gun, returned Kinemation's core code to the vendor version plus four
  documented patches, kept strafing shots and tracers with the gun, and made ADS two to three times as fast (`B161`-`B179`).
  Measurements are in the
  [Weapon IK report](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Animation/weapon-ik-report.standalone.html).
- On 2026-11-29 (`11.29.26.1`), Claude and Gemini worked in parallel again. The rear sight no longer clips (`B180`, near plane
  15 mm), bots no longer jerk their guns in the AI-view killcam (`B182`), AI vs AI has an `F3` bot debug HUD (`B181`), and the
  human bot is fitted to one session of the developer's play, with version 3 of the telemetry (`B183`). The details are in
  [the update notes of 2026-11-29](Updates/2026-11-29.md).
- From 2026-11-30 to 12-02, the work covered bot first-person camera parity in spectator eye view, replays and killcams
  (`B186`), live virtual inputs and the LLM wire on the bot HUD (`B185`), a Human-Likeness Index page (`B194`), a verified
  three-folder schema 4 telemetry, and the 57-slide presentation.
- From 2026-12-07 to 12-10 (`12.07.26.1` to `12.10.26.7`), the builds added a Turing test mode in Spectate (blind rating of
  human playbacks against bots), Aim Lab, `HUMAN` bot subtypes (`RESEARCH` / `TOKEY FIT` / `PRO STYLE`), a 5-tier difficulty
  ladder, an adaptive spectrum, schema 5 telemetry, the HLI v2 fit (`TOKEY FIT` 79.92 %) and a fair whole-match human ceiling
  (73.9). On 12-10 **HLI v3** replaced it with 242 measures in 14 domains (255 from that night's f3 set) plus a detector,
  benched in the player build. The first run, `v3i01`, scored 30.5. The killcam became a true replay.
- On 2026-12-11 (`12.11.26.1` to `12.11.26.10`), 19 benches, `v3i07` to `v3i25`, took `TOKEY FIT` from 68.9 (`v3i06`, 12-10 23:48) to **80.77**
  (segment mean 93.3, detector AUC 0.839; target 90, the player's held-out matches about 96). The new bot knobs are all off by
  default. They cover look-around and grenade data from the nda4 session, the player's pan curves, sight-raise rhythm, a movement
  key mix with an S filter, sights down for big turns (`v3i23`), and step pans with a look-down while hunting (`v3i24`). The Turing tab became a Replay Studio (every setting configurable, clips that loop until rated,
  meaningful moments, recorded bots). The shipped profile moved from HLI v2 iter29 to `v3i17`, `v3i21` and `v3i22`. The methods are in
  [HLI v3](Research/HLI_v3/README.md) and [Replay Studio](Research/TURING_REPLAY_STUDIO.md).
- On 2026-12-12 (`12.12.26.1` to `12.12.26.5`), replays looked wrong because they re-simulated animation from a few logged
  flags. Every match now writes a lossless pose log (`Pose_*.lr2p`: every transform of every soldier at 60 Hz, about 1 KB per
  soldier-frame), and the Replay Studio plays it back (`B212`). Lighting revamp (`B213`): CC0 HDRI skies turned to each map's
  sun, storms that close over them, screen-space or ray-traced GI, reflections, AO and sun shadows by tier, and fixed graphics
  presets. HLI benches stay pinned to the old lighting, as described in [Lighting](LIGHTING.md). For HLI, a detector study showed no single tell (all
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
- On 2026-12-14, three commits recorded the map, runtime and Aim Lab work. Commit `8527caf` holds the map overhaul (`B214`) and
  the stuck spots (`B215`). `B214` is a visual-only reskin: generated tileable textures and procedural props replace the
  pirate-style barrels, crates, lanterns, wooden cranes and beige boxes (`LR2MapBuilder.Reskin.cs`). The gameplay fingerprint
  (`LR2MapGameplayFingerprint` and `Tools/map_fingerprint_diff.py`) showed 0 differing lines and identical NavMesh hashes for
  the reskin, and `LR2PropAudit` matches the 12-07 report exactly (no new clipping, floating props or blocked spawns). The
  maps build with `-lr2NoPreviews` and the previews run in a second process, because the single process ran out of memory.
  `B215` added the in-engine audit `LR2StuckAudit` (capsule-fit grid, walk/drop/mantle reachability from the spawns, and
  traps defined as reachable places with no way back). The builders now place a `PlayerClip` block the size of the mesh in
  the hollow pack props (dumpster, pipe frame) on Deadsector and Saltworks, the Saltworks dumpster that crossed the control
  house door is gone, the TestRange south-east corner pocket has a `PlayerClip` filler, and getting up from prone or crouch
  checks headroom (`SoldierMovement`). Between audits s1 and s2, the traps decreased from 90 to 0 on Saltworks, from 127 to 0
  on Deadsector and from 5 to 0 on TestRange, and the jump-outs decreased from 113 to 0. The smoke test (Saltworks, 75 s,
  graphics) reported 0 errors. The models were claude-opus-5-5 (design, fingerprint tool and reskin code on 12-13; `B215`
  fixes, removal log, audits and verification on 12-14), claude-fable-5-1 (review, wiring into the builders) and
  claude-fable-5-2 (verification, texture tuning, shot tool, stuck audit, headroom check).
  Commit `49507f2` holds the Gemini 12-13 runtime batch with its review fixes. Gemini (edits gemini-4-hydrogen-medium,
  planning gemini-4-neon-xhigh; self-signed gemini-3-flash) added weapon inspect during the 3-2-1 countdown (`B218`), world
  decals that follow their surface and fade out after `decalLifetime` (`B216`), pooled debris chunks (`B220` stage 1a), the
  `LR2PerformanceGovernor` (`B226`: resolution scale, DXR off, preset step-down under load), Aim Lab drone fixes and menu
  keyboard focus. The claude-opus-5-5 review (`wf_fdcb5f7e-e5e`, 4 read-only claude-sonnet-5-5 agents) added `LR2RunFlags`,
  one list of scripted-run flags on which the governor and the countdown inspect are off. The governor never overrides a
  preset the player picks, the `DestructibleProp` damage lean was removed, the decal depth changed from 0.24 to 0.16, Enter
  no longer double-fires with a selected button, and skirmish drones keep their old pacing for the HLI bench. The dotnet
  Runtime and Editor builds had 0 errors, and the Saltworks smoke test of 75 s had 0 errors.
  Commit `e39f220` holds the Aim Lab fixes (`B223`). The map is locked to the range in Aim Lab, the rival bots receive the
  player's chosen rifle and scope (previously the MK18 with the default scope), the lobby shows and adds 1 rival (2 when
  watching), a `DRONES AT ONCE` row from 1 to 10 replaces the drone ON/OFF row in Aim Lab, a tie is a draw with no sudden
  death, and the drones are disabled at `EndMatch`. `RunDec7VerifyBatch` Part B now runs the AK-12 and adds the checks
  `AimLabSameWeapon` and `AimLabDronesStopAtEnd`. Both checks failed on the old code (rival `WD_Mk18`; 5 drones moving), and
  the fixed code passed 17/17 with 0 runtime errors. The model was claude-opus-5-5 (fixes, checks, runs), with an audit by
  claude-sonnet-5-5 (`wf_531547ec-12c`, 12-13).
  Later on 12-14, `B228` ran HLI v3 iterations `v3i56` through `v3i76` on `claude-fable-5-2`: a 5-run `v3i27` baseline averaged 79.01 (SD 4.39), Candidate P (`v3i74` 82.20, `v3i76` 76.65, mean 79.43) shipped as `Data/Profiles/human_behavior_fit.json`, Gemini's second `B223` Aim Lab batch passed 21/21 checks in `RunDec7VerifyBatch`, and Gemini delivered `B229` (Clay v2 HTML pages) and `B230` (Clay-style plots, commit `5ce8d6d`).

- On 2026-12-15 the user asked for a different feel of the guns, the maps, the sound and the screen (65 messages that day). The work
  is in the commits of that evening and in play build `12.15.26.4`.
  - Guns: the gun turns around its sight while aiming (`B233`), new rear sights (`B246`), a small red dot and a holographic ring
    of real size with a tinted lens (`B234`), stronger recoil (`B251`), moving bolts, modelled cases and a damped charm (`B249`),
    reload sounds and magazines in step with the hands (`B248`), the SVD as the fifth rifle (`B235`), heat glow on the metal
    itself after 20 rounds with heat waves above it and no smoke (`B242`), a different muzzle flash for every shot (`B237`).
  - Maps: rounded edges (`B239`), colour and light per map (`B238`), war-torn walls, surfaces and rubble on all five maps
    (`B253`, `B255`), and bullet holes with depth (`B254`). The gameplay fingerprint showed 0 differing lines after every map build.
  - Screen: weapon and grenade icons (`B247`), HUD parts that react to the player (`B243`), and a capture tower in place of the
    flag (`B252`, `B244`).
  - Sound: 416 repaired weapon clips and echoes that survive held fire (`B240`), a loudness budget and room acoustics (`B241`),
    and music that follows the fight (`B211`). A check of the logs in the evening showed that the variation of the music had
    been switched off in every match by its own self check; that is fixed.
  - Performance (`B236`): steps 1, 2, 4 and 5 of the plan, then a recorded profile that named the real cost. The rain tested
    5,200 drops against the map in every frame (5.8 ms); each drop now sends one ray at its birth. Saltworks went from 65 to
    79 frames per second at Balanced. The governor switches ray tracing off first and leaves it off.
  The models were claude-fable-5-2 until about 15:30 and claude-opus-5-5 after it, and Gemini (gemini-4-hydrogen-medium for
  edits, gemini-4-neon-xhigh for plans) until 18:28. Every scripted bench run keeps the old look, effects and recoil, so the
  HLI scores before and after this day can be compared.

- On 2026-12-28 and 12-29 the user asked for a harsher, war-torn picture with more contrast, colour, light and stronger HDR, and for
  an audit of the animations with more intensity in them (`B420` to `B422`). Several agents built parts side by side, and the parts
  were merged on the `real-view` branch. It holds the new grade and HDR curve, simulated fire and smoke, dressed maps, new lights,
  and two rounds of animation repairs. It was built as V90 and then V91. V91 waits for the user's verdict and is not released; the
  trailer is not filmed. On 32 fixed views V91 costs 1.31 ms a frame more than V89 (median, worst 1.78) and takes more memory.
  Details: [update of 12-29](Updates/2026-12-29.md).
- **Manhattan begun (`B426`, 12-29).** A sixth scene and fifth fighting map, a war-torn midtown of the near future: a plan drawn by
  a script, real building shapes from NYC open data, one generator for a run-time trial and the editor bake. In work, not released.
- On 2026-12-30 a round of repairs followed (`B423`): near grenades, ground edges, the sea end of Saltworks, lamp beams, memory,
  the hitch at match start and the last jumps in the knife and throw animations. It was built as V92 and put into the play folder.
  V93 followed the same day after the owner saw the trailer (`B427`): thin tracers, the slide and the knife stab.
  Details: [update of 12-30](Updates/2026-12-30.md).

## What LR2 added

LR2 is a Unity 6000.5.0f1 HDRP project organized around generated content and reusable
runtime contracts. It adds humanoid retargeting and full-body first-person/third-person
presentation, procedural reload and recoil, surface-aware impacts, killcams, bot utility and
Groq LLM AI (`Commander` / `TacticalMicro` / `AvatarPilot`), data-driven `HumanFitted` and
robotic control archetypes, map-specific lighting/weather, HDRP glass and environment
realism components, camera shake, persistent settings, automated QA, and `InvasionFramerate`-modeled
experiment telemetry logging at one sample per frame or a fixed `20–60 Hz`.
