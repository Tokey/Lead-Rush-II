# B210 and B231 Independent Review (Gemini Round 1)

Reviewer: Gemini (`gemini-4-neon-xhigh` / `gemini-4-hydrogen-medium`)
Commit reviewed: `dda0bee` (`B210` Explainer Hub and `B231` doc cleanup)

## (a) Missing

- `start` | `start-repo` (Table S1 and `lr-kb`): The 57-slide 1-hour presentation (`Docs/Presentation/README.md`, `Docs/Presentation/index.html`, `Docs/Presentation/Lead_Rush_II_Presentation.pptx`, `Docs/Presentation/APPENDIX_DATA.md`) is absent from Table S1, the repo map, and `lr-kb`.
- `start` | `start-repo` (Table S1 and `lr-kb`): `Docs/AI_Collaboration/ARTIFACTS.md`, `Docs/AI_Collaboration/PROMPTS.md`, `Docs/AI_Collaboration/FEATURES_TABLE.md`, and `Docs/LR2_HumanBot_Research_Spec.md` are omitted from Table S1 and `lr-kb`.
- `game` | `game-modes` and `game-guns`: Seeker drones (`Assets/LR2/Runtime/Game/OrbDrone.cs`, up to 2 per match on a 30 s interval, +50 pts) and Aim Lab `B223` details (map lock, rival copying the player rifle and scope, the `DRONES AT ONCE` 1 to 10 row, drones stopping at match end, and saved personal bests) are omitted.
- `game` | `game-soldier` and `game-controls`: Countdown weapon inspect (`B218`, `I` key and 3-2-1 countdown), `FireHazard` burning barrels, `GunBloodFX` weapon blood, and `PainVoice` death and impact audio are omitted.
- `maps` | `maps-weather`: `B216` surface-following fading decals (`decalLifetime`) and `B220` stage 1a pooled debris chunks (`Assets/LR2/Runtime/FX/SurfaceDecalPolicy.cs`, `Docs/PROJECT_HISTORY.md:101`) are omitted.
- `agents` | `agents-ledger`: `B232`, the tracker item for the 12-13 and 12-14 ledger gap noted in `AGENT_COORDINATION.md`, is not named.

## (b) Wrong or old

- `guide` | `Docs/Hub/src/digest.md:9`: Calls `Tactical Micro` "short action lists" and `Avatar Pilot` "one soldier steered directly". In code (`LLMCommander.cs` and `04-llm.html:33-35`), `Tactical Micro` picks per-duel stance, peek, burst, utility, and aggression, while `Avatar Pilot` sends 2 to 4 timed motor action chunks while System 1 still steers aim. This digest text is sent as `OVERVIEW` on every Claude guide turn.
- `game` | `game-guns` (`01-game.html:85`): Table G2 calls `MK23` "suppressed", whereas `Assets/LR2/Data/Weapons/WD_Mk23.asset` sets `suppressed: 0` (`lr-data.weapons[4].suppressed` is `0.0`).
- `game` | `game-guns` (`01-game.html:79-85`): Table G2 lists raw `reloadTime` (`2.2 s`) and `emptyReloadTime` (`2.7 s`) without noting `LR2Firearm.reloadSpeedMultiplier = 1.5f` (`Assets/LR2/Runtime/Weapons/LR2Firearm.cs:36,1800`), which gives `1.47 s` / `1.80 s` fallback duration and `1.5x` animation rate.
- `game` | `game-soldier` (`01-game.html:140`): States the 11-22 return to the Kinemation robot left looks "later", omitting `B137` on 11-23 (`GenericBoneMirror` restoring the masked SWAT and OpFor soldier mirrored onto the hidden robot, `CLAUDE_HANDOFF.md:19`, `Docs/PROJECT_HISTORY.md:43`) and 11-26 finger alignment (`18 to 19 mm`, Table G3).
- `maps` | `maps-light` (`02-maps.html:64`): Says "four HDRI panoramas from Poly Haven under the CC0 licence, one per map" inside a 5-map section. Blackline (`LR2_TestRange`) and Aim Lab share `kloofendal_48d_partly_cloudy_puresky` (`Assets/LR2/Runtime/Core/LR2SkyCatalog.cs:46-47`).
- `turing` | `turing-what` (`06-turing.html:18`): Says "before the Turing sub-tab was added on 12-11". Turing test mode (`B202`) was added on `12-07` and expanded into Replay Studio on `12-11` (`Docs/PROJECT_HISTORY.md:57,65`).
- `turing` | `turing-sxs` (`06-turing.html:60`): Says fitted bots "cannot appear side by side yet". Clarify that this applies to existing recorded human sessions, since `SkirmishLobby` allows human matches with `HUMAN · TOKEY FIT` and `SideBySideView.cs` does not filter `HumanFitted`.
- `data` and `qa` | `data-tools` (`07-data.html:115`) and `qa-tools` (`08-qa.html:56`): Say `Tools/run_hli3_iteration.ps1` runs "in the play build". It runs `H:\Unity Projects\Builds\LR2_HLI_Bench\Lead Rush II.exe` so the play build (`H:\Unity Projects\Builds\Lead Rush 2`) stays untouched (`Tools/run_hli3_iteration.ps1:9-10,38`).
- `qa` and `agents` | `qa-protocol` (`08-qa.html:155`) and `agents-score` (`09-agents.html:143`): Say escaped defects are weighted by "severity" (`high 1.0, medium 0.6, low 0.3`). `bugs.csv` has no `severity` column, and `analyze.py:107,228,508` weights by attribution `confidence`.
- `guide` | `lr-kb` (`Lead_Rush_II_Explained.html:2247`): The embedded `Docs/Updates/2026-11-29.md` passage still contains the deleted artifact URL `https://claude.ai/artifact/N4m8D7u9hSv2Zjmvd1YkHs`, and `Docs/AI_Collaboration/DECISION_PROVENANCE.md:710` still contains `Tokey/Lead-Rush-2`.
- `build` | `Tools/build_hub.py:215`: Emits `"kickX": None` for all five weapons in `lr-data`.

## (c) Hard to follow, controls, layout, and guide

- `glossary` | `Docs/Hub/src/glossary-game.json` (`near-plane`): Uses `"tab": "qa-nearplane"`, which is a missing ID in `Lead_Rush_II_Explained.html`.
- `llm` | `llm-what` (`04-llm.html:9`): Link labeled "Bots zone" points to GitHub `Docs/AI_Collaboration/specs/B210_facts_bots.md` instead of `<a href="#bots">Bots zone</a>`.
- `agents` | `agents-tools` (`09-agents.html:103`) and `agents-size` (`09-agents.html:172`): Table captions are numbered out of order (`Table A1`, then `Table A3`, then `Table A2`).
- `start` | `start-status` (`00-start.html:117`): Quiz 1 `why` field has the typo "the developer own recorded matches".
- `start` | `start-status` (`00-start.html:104`) vs `Docs/Hub/src/digest.md:7`: Unexplained bot and difficulty count difference (`3 types at 6 difficulty settings` vs `Four kinds ... Five difficulty levels`).
- `hli` | `hli-sufficiency` (`05-hli.js`, plus `hli-pipeline` and `data-files`): Hover-only rides have no controls or `ctx.touch()` handler (`77/79` stamped in `Tools/hub_check.py`).

## B231 Diff Review

- Edited files compile and link cleanly (`0` broken local links, `0` old `claude.ai/artifact/` links in `B231` targets, working `index.html` and `Docs/hub.html` redirects).
- Four minor non-blocking residuals remain:
  - `README.md:262`: Lists `-lr2GroqKeyFile` before `GROQ_API_KEY`, whereas `GroqClient.cs:63-68` checks `GROQ_API_KEY` first.
  - `README.md:260`: `EXPERIMENTS` still lists `AI VS AI` and `20/30/60 Hz`.
  - `README.md:318,321,324`: `SeekerDrone` and `GameModeRules` do not exist; `Ballistics.cs` is in `Weapons/` and `DestructibleProp.cs` is in `World/`.
  - `Docs/AI_Collaboration/DECISION_PROVENANCE.md:710`: Still contains `Tokey/Lead-Rush-2`.

## Verification Summary

- `py -3 Tools/hub_check.py`: PASS (`12` zones, `79` rides started, `1,341` controls pressed, `77` stamped, `0` errors across `local-1280`, `claude-mock-1280`, `local-400`, `narrow-400`; no element wider than `400 px` in any zone).
