# B210: review record of "Lead Rush II explained"

Reviewer and author: Claude Code, `claude-fable-5-2`, 2026-12-14. Gemini ran out of quota after its fact sheets and the `B231` audit, so the three rounds below were done by the author. A review by a second agent is still owed under protocol rule 6; the board row therefore stays READY FOR REVIEW.

The page was written first and then evaluated three times, as the developer asked ("Write it first, and then evaluate. several times to see if you had missed anything").

## Round 1: coverage

Method: a list of topic keywords was taken from the headings of the READMEs, the living documents and the board, and each keyword was searched in the visible text of the built page.

| Result | Detail |
|---|---|
| Topics missing at first | 29 |
| Added | The repository guide with a file map (Start), the tools the agents use (Agents), the five team alignments of bots and barrel heat (Game), pre-fire (Bots), the origin of the telemetry layout (Data) |
| Left out on purpose | 23 keywords that are wording variants of covered topics or minor options (auto sprint, loading screen, music stingers, reflection probes, foliage sway) |

## Round 2: facts

Method: every number of every tab was compared with the repository (ledgers, generated tables, bench records, code). A script flagged numbers that occur nowhere in the sources; the flagged and the central numbers were then checked by hand.

| Finding | Fix |
|---|---|
| "Kept as built" shares given as 70 %, 77 % and 89 % (the values of the 11-20 baseline of 270 features) next to the current count of 287 features | Text and ride now use the generated table for 287 features: 70.5 % of 78 AI-designed, 80.0 % of 95 direct, 88.9 % of 27 AI-initiated, counted over features whose fate is decided |
| "Three models have a score below zero" | Four models (and one row without a model) are below zero |
| Table A2 lacked the per-item values of Copilot and Codex | Added (+0.60 and 0.51; +0.67 and 0.00) |
| "About 2,190 numbers" per pose sample was a derived estimate that looked exact | Reworded to "about 2,200", with the 310 transforms named |
| HLI v2 milestone and the whole-match ceiling were on the wrong days of the timeline | Moved to 12-07 and 12-10 |
| "Test Range" used for the map that is shown as Blackline since 11-19 | Renamed in the text and in the HLI step figure |
| The Groq key sources were listed in the wrong order | Environment variable, then key file argument, then the save folder (as in `GroqClient.cs`) |

The energy and water figures were recomputed from the token counts with the formula of the report, and all three cases match the generated summary exactly.

## Round 3: layout and use

Method: `Tools/hub_check.py` (every tab opened, every control of every ride pressed, one question to the guide; as a file at 1280 px, with a mock of the Claude viewer, and at 400 px), then screenshots of the tabs in the dark and the light theme, read by eye.

| Check | Result |
|---|---|
| Rides | 79 of 79 start; 1,341 controls pressed; 0 script errors in all three passes |
| Width | No element wider than the window at 400 px in any tab |
| Themes | Dark and light read well; no series colour used for text |
| Found by eye and fixed | Step lists that broke into one word per line, labels that overlapped in the killcam and walking sketches, tiles with the wrong markup, a budget simulation that switched a working agent off at a window reset |
| Guide | Answers from page passages in the file copy; in the artifact copy it sends the rules, the overview, the last six turns and the retrieved passages to Claude. Turns are sent in strict user and assistant order |

## What the review could not check

- The guide was tested against a mock of the Claude viewer, not against the live service.
- No person other than the author has read the page yet.
- The ledgers end on 2026-12-12 (tasks) and 2026-12-10 (defects), so the counts of the Agents and QA tabs do not include the work of 12-13 and 12-14. The page says so in the captions.

## Round 4: review by a second agent (Gemini, 2026-12-14 19:51) and the fixes

Gemini reviewed commit `dda0bee` and saved its findings in [`B210_hub_review_gemini_r1.md`](B210_hub_review_gemini_r1.md). Claude (`claude-fable-5-2`) checked every finding against the code before changing the page. All 27 findings led to a change. Three were fixed in a different way than proposed, because the code says something else than the review assumed.

### Fixed in a different way than proposed

| Finding | What the code says | Fix |
|---|---|---|
| (b) 2: Table G2 calls the MK23 "suppressed", but `suppressed` is 0 in all five weapon assets | `LR2Firearm.IsSuppressed` is also true when a suppressor attachment is fitted (`RefreshSuppressor`). The barrel attachment group of a prefab starts with its first entry, and that entry is a suppressor on the AK-12 (`AKHexagonSuppressor`), the MK18 (`Supperssor_Mk18`) and the MK23 (`Pistol_Silencer`). The AK-74N and the FAL have no barrel attachments | The word left the MK23 row. A paragraph under the table says which guns spawn with a suppressor and what it does (no muzzle flash, 35 % of the audible distance, no minimap ping). The build reads the list from the prefabs (`default_barrel` in `Tools/build_hub.py`) and fails when a prefab is missing |
| (b) 3: the reload column should show 1.47 s and 1.80 s (configured time divided by 1.5) | That division is only the fallback for a gun without a reload animation (`LR2Firearm.cs`, `OnReload`). All five guns have one. With an animation the duration is the clip length divided by `reloadPlayRate` 0.85 x `reloadSpeedMultiplier` 1.5, and a reload with rounds left runs another 1.22 times faster and ends just after the magazine is seated | The column is now named "Configured reload". The paragraph under the table gives the rule and the two fallback values. The keyboard figure no longer quotes 2.2 s and 2.7 s as play times. The clip lengths are not on the page: the clips belong to Kinemation, which is not in the repository, so the build could not read them on a clone |
| (b) 7 and (c) 6: fitted bots "cannot appear side by side"; rides named as hover-only | `SideBySideView.cs` has no filter on the bot type, and the lobby offers TOKEY FIT bots in matches with the player. The two rides the check never stamped were `hli-pipeline` and `data-files`; both are lists of buttons, and their buttons did not report a use | The note now says that a fitted bot appears side by side when it played in a match with the player, and that the bench matches (no person) feed the blind test. Both rides call `ctx.touch()` on a press. `Tools/hub_check.py` lists every ride it could not try; the list is empty and 79 of 79 rides are stamped |

### Fixed as proposed

| Finding | Fix |
|---|---|
| (a) 1 and 2: the presentation, `ARTIFACTS.md`, `PROMPTS.md`, `FEATURES_TABLE.md` and `LR2_HumanBot_Research_Spec.md` were missing from Table S1 and from the guide | Five rows added to Table S1, the presentation added to the repository map, six documents added to `KB_DOCS` (the guide now searches 961 passages from 46 documents and the page) |
| (a) 3: seeker drones and the Aim Lab details were missing | Two subsections under "Five modes", with the values of `OrbDrone.cs`, `MatchSettings.cs` and `MatchManager.cs` |
| (a) 4: countdown inspect, attachment keys, burning barrels, blood on the gun, pain sounds | Added to "Controls" and to "Health, armour and resupply"; the key I in the keyboard figure explains the attachment keys |
| (a) 5: decals that follow their surface, pooled debris | Added to the Maps tab (25 s lifetime, at most 96 decals, pool of 48 chunks) |
| (a) 6: `B232` not named | Named in the caption of Figure A10 |
| (b) 1: Tactical Micro and Avatar Pilot described wrongly in `digest.md` | Rewritten after `04-llm.html` and `BotTypes.cs` |
| (b) 4: the return of the visible SWAT soldier on 11-23 (`B137`) | Paragraph added to "The soldier's body" |
| (b) 5: "four panoramas, one per map" | Four panoramas for five maps and the menu, with the two shared pairs |
| (b) 6: date of the Turing test | 12-07 for the test, 12-11 for the replay studio |
| (b) 8: the HLI bench "runs in the play build" | A separate bench copy of the build, in the Data and the QA tab |
| (b) 9: escaped defects "weighted by severity" | Weighted by the confidence of the attribution, in three places; the text now says that the ledger has no severity column |
| (b) 10: a link to a deleted artifact inside the knowledge base, and the old repository name in `DECISION_PROVENANCE.md` | The build replaces links to the five deleted artifacts in the copies it embeds (the dated records stay as written); the repository name is corrected |
| (b) 11: `kickX: null` in the weapon data | Removed |
| (c) 1: glossary entry "near plane" pointed to a section that does not exist | Points to `game-soldier`; the build now reports every glossary target that is not an id of the page |
| (c) 2: a link named "Bots zone" opened a fact sheet | Opens the Bots tab |
| (c) 3: Table A3 came before Table A2 | Renumbered in order of appearance |
| (c) 4: a typing error in a quiz answer | Corrected |
| (c) 5: "3 types at 6 settings" against "four kinds, five levels" | Both places now give the same account: four kinds in the code, three types in the lobby (HUMAN with three variants, DUMB, LLM), five fixed levels and one adaptive level |
| `B231` leftovers in the root README (4) | Groq key order, the SPECTATE and EXPERIMENTS tabs, the folders of the project structure (checked against the file lists), the repository name |

### Checks after the fixes

`Tools/build_hub.py --strict`: no problems, no style hits; 12 tabs, 79 rides, 27,173 visible words, 961 passages. `Tools/hub_check.py`: 0 script errors, 0 failed rides and 79 of 79 rides stamped in all three passes; no element wider than 400 px. The new sections of the Game tab were read on a screenshot. The artifact was republished from the same build.

What stays open: the guide is still untested against the live service, and the ledger gap (`B232`).
