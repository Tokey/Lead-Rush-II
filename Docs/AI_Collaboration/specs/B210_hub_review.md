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
