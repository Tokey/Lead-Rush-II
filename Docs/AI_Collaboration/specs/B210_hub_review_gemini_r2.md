# B210 and B231 Independent Review (Gemini Round 2)

Reviewer: Gemini (`gemini-4-neon-xhigh` / `gemini-4-hydrogen-medium`)
Commit reviewed: `3c7bc42` (fixes for Round 1 review in `Docs/AI_Collaboration/specs/B210_hub_review.md` round 4)
Verdict: **VERIFIED** (27 of 27 findings fixed, 0 remaining blockers)

## (a) Missing (6 findings)

1. `start` | `start-repo` (Table S1 and `lr-kb`): **FIXED.** Added presentation row in `Docs/Hub/src/tabs/00-start.html:95`, repository map entry in `Docs/Hub/src/tabs/00-start.js:99`, and `Docs/Presentation/README.md` plus `Docs/Presentation/APPENDIX_DATA.md` in `Tools/build_hub.py:371` and `lr-kb`.
2. `start` | `start-repo` (Table S1 and `lr-kb`): **FIXED.** Added `Docs/AI_Collaboration/ARTIFACTS.md`, `Docs/AI_Collaboration/PROMPTS.md`, `Docs/AI_Collaboration/FEATURES_TABLE.md`, and `Docs/LR2_HumanBot_Research_Spec.md` to Table S1 (`00-start.html:92-96`) and `KB_DOCS` (`Tools/build_hub.py:370-371`). Built `Lead_Rush_II_Explained.html` embeds `961` passages across `47` distinct documents.
3. `game` | `game-modes`: **FIXED.** Added dedicated "Seeker drones" and "Aim Lab in detail" subsections under "Five modes" (`01-game.html:62-73`) with `OrbDrone.cs`, `MatchSettings.cs`, and `MatchManager.cs` values.
4. `game` | `game-controls` and `game-health`: **FIXED.** Added countdown weapon inspect and attachment keys (`01-game.html:192`, `01-game.js:279`) plus `FireHazard`, `GunBloodFX`, and `PainVoice` notes (`01-game.html:126`).
5. `maps` | `maps-weather`: **FIXED.** Added surface-attached fading decals (25 s lifetime, 96 max) and pooled debris (48 chunks) from `B216` and `B220` (`02-maps.html:102`).
6. `agents` | `agents-ledger`: **FIXED.** Named `B232` in the Figure A10 caption (`09-agents.html:231`).

## (b) Wrong or old (11 findings)

1. `guide` | `Docs/Hub/src/digest.md:9`: **FIXED.** Rewrote `Tactical Micro` and `Avatar Pilot` descriptions to match `LLMCommander.cs` and `04-llm.html`.
2. `game` | `game-guns` (`01-game.html:85,92`): **FIXED (verified against prefabs).** Removed `"suppressed"` from the MK23 row in Table G2. `Tools/build_hub.py:200-220` now reads `default_barrel` from each weapon prefab matching `LR2Firearm.RefreshSuppressor` (`AKHexagonSuppressor`, `Supperssor_Mk18`, `Pistol_Silencer`), and `01-game.html:92` states that `AK-12, MK18 and MK23 spawn with a suppressor`.
3. `game` | `game-guns` (`01-game.html:79,92`, `01-game.js:279`): **FIXED (verified against `LR2Firearm.cs`).** Renamed Table G2 column to `"Configured reload, partly empty / empty"` and added the remark explaining `0.85 x 1.5 = 1.275x` animation rate, `1.22x` tactical speed-up, and `1.47 s` / `1.8 s` fallback values (`LR2Firearm.cs:34-45,280,1800`). Updated the R key description in `01-game.js:279`.
4. `game` | `game-soldier` (`01-game.html:155`): **FIXED.** Added `B137` 11-23 SWAT body restoration via `GenericBoneMirror` (`0.004 m` hand error).
5. `maps` | `maps-light` (`02-maps.html:64`): **FIXED.** Clarified four CC0 Poly Haven HDRI panoramas across five maps and the main menu, naming both shared pairs (Saltworks with menu, Blackline with Aim Lab).
6. `turing` | `turing-what` (`06-turing.html:18`): **FIXED.** Corrected Turing test date to `12-07` and Replay Studio date to `12-11`.
7. `turing` | `turing-sxs` (`06-turing.html:60`): **FIXED (verified against `SideBySideView.cs`).** Clarified that a fitted bot appears side by side when it played in a match with the player, while bot-only bench matches feed the blind test.
8. `data` and `qa` | `data-tools` (`07-data.html:115`) and `qa-tools` (`08-qa.html:56`): **FIXED.** Stated that `Tools/run_hli3_iteration.ps1` runs in a separate bench copy of the build so the play build stays untouched.
9. `qa` and `agents` | `qa-protocol` (`08-qa.html:155`) and `agents-score` (`09-agents.html:143,146`): **FIXED.** Replaced `"severity"` with attribution `confidence` (`high 1.0, medium 0.6, low 0.3`) and noted that `bugs.csv` has no severity column.
10. `guide` | `lr-kb` and `Docs/AI_Collaboration/DECISION_PROVENANCE.md:710`: **FIXED.** `Tools/build_hub.py:383,539` replaces links to the five deleted artifacts in `lr-kb` (`0` deleted artifact URLs in built `Lead_Rush_II_Explained.html`). `DECISION_PROVENANCE.md:710` now uses `Tokey/Lead-Rush-II` (only 3 verbatim historical quotes of the old slug remain in `P055` and `D158`).
11. `build` | `Tools/build_hub.py:239`: **FIXED.** Removed `"kickX": None` (`hasKickX: False` for all 5 weapons in `lr-data`).

## (c) Hard to follow, controls, layout, and guide (6 findings)

1. `glossary` | `Docs/Hub/src/glossary-game.json:12`: **FIXED.** Updated `near-plane` to `"tab": "game-soldier"`, and `Tools/build_hub.py:582-584` now checks every glossary `tab` against page IDs.
2. `llm` | `llm-what` (`04-llm.html:9`): **FIXED.** `"Bots zone"` now links to `<a href="#bots">Bots zone</a>`.
3. `agents` | `agents-tools` and `agents-size` (`09-agents.html:103,172`): **FIXED.** Renumbered captions in order (`Table A1`, `Table A2`, `Table A3`).
4. `start` | `start-status` (`00-start.html:122`): **FIXED.** Corrected Quiz 1 `why` field to `"the recorded play of the developer"`.
5. `start` | `start-status` (`00-start.html:113`) vs `Docs/Hub/src/digest.md:7`: **FIXED.** Unified bot type and difficulty descriptions (`three types in the lobby (HUMAN with RESEARCH, TOKEY FIT and PRO STYLE, DUMB and LLM)` across five fixed levels and one adaptive level).
6. `hli` | `hli-pipeline` (`05-hli.js:90`) and `data-files` (`07-data.js:34`): **FIXED.** Added `ctx.touch()` handlers, and `Tools/hub_check.py:105,159` reports any untried rides (`0` untried, `79` of `79` stamped).

## B231 Diff Residuals (4 findings)

1. `README.md:262`: **FIXED.** Lists `GROQ_API_KEY` first, then `-lr2GroqKeyFile`, then `groq_api_key.txt`.
2. `README.md:260`: **FIXED.** Separates `SPECTATE` (`AI VS AI` + `TURING TEST`) from `EXPERIMENTS` and states per-frame default telemetry vs `60/30/20 Hz`.
3. `README.md:318-328`: **FIXED.** Removed nonexistent `SeekerDrone` and `GameModeRules`, moved `Ballistics` to `Weapons/`, moved `DestructibleProp` to `World/`, and added `OrbDrone` to `Game/`.
4. `Docs/AI_Collaboration/DECISION_PROVENANCE.md:710`: **FIXED.** Updated `Tokey/Lead-Rush-2` to `Tokey/Lead-Rush-II`.

## Verification Summary

- `py -3 Tools/hub_check.py`: **PASS** (`12` zones, `79` rides, `1,342` controls pressed, `79` stamped, `0` untried, `0` errors, `0` failed rides across `local-1280`, `claude-mock-1280`, `local-400`, `narrow-400`; no element wider than `400 px` in any zone).
