# Lead Rush II explained: how the page is built

[`Lead_Rush_II_Explained.html`](../../Lead_Rush_II_Explained.html), at the top of the repository, explains the whole project on one page. The same file is published as a Claude artifact, where its guide answers questions with Claude. This folder holds the sources of that page.

The page is generated. Edits go into the sources below, never into the output file.

## What the page contains

| Tab | Content |
|---|---|
| Start | The research loop, the map of the page, the repository guide, the current state |
| The game | Modes, weapons, damage, health and armour, the soldier and its camera, controls |
| Maps, light and sound | The five maps, sky and weather, sound, frame rate |
| How the bots behave | Perception, decisions, aiming, movement, skill levels, the fit to one player |
| Bots with a language model | The three modes, the wire format, limits, measured results |
| Human-Likeness Index | Every step of the formula, every bench run, the gate, the detector, the spread between runs |
| Turing test and replays | The blind viewing test, the replay studio, the lossless pose log |
| What the game records | Every file of a match, column by column, and the checks |
| How the game is tested | Gates, the Unity lock, pose checks, the defect ledger, the protocol periods |
| How AI agents build the game | The board, the rules, prompts, provenance, scores, tokens, energy and water |
| Five weeks, day by day | The timeline and the daily counts of the ledgers |
| Glossary | Every term of the page |

Each interactive figure is a "ride" with a number. A ride is marked as real data, as a rule of the game, or as a toy model, so that a reader can see which numbers are measurements.

## Sources

| Path | Holds |
|---|---|
| `src/shell.html` | The frame of the page: head, top bar, tab strip, the guide panel |
| `src/css/` | Styles (colour tokens for light and dark, components, rides) |
| `src/js/00-core.js` to `40-guide.js` | Core helpers, the ride API, glossary and quiz, routing, the guide |
| `src/tabs/NN-name.html` | The text of one tab. The first line is `<!--tab id="..." nav="..." title="..." kicker="..."-->` |
| `src/tabs/NN-name.js` | The rides of that tab, one `LR.ride('id', function (ctx) { ... })` each |
| `src/hli_rounds.html` | The text of the bench rounds in the HLI tab; `Tools/hli3/rounds.py` puts the stored results in place of its `ROUNDS` markers |
| `src/glossary*.json` | Glossary entries per tab: `{ "key": { "t": term, "d": definition, "more": optional, "tab": section id } }` |
| `src/facts.json` | Hand-checked constants used as `{{p.name}}` |
| `src/hli_pools.json` | Which bench runs belong to one profile (for the spread between runs) |
| `src/digest.md` | The short overview that the guide sends to Claude with every question |

Three macros are available in the tab files. `{{fact}}` inserts a value that the build reads from the repository (for example `{{hli.best.hli}}`, `{{led.tasks.n}}`, `{{build.date}}`). `[[text|key]]` marks a glossary term. `((path|label))` links a file of the repository and fails the build when the file does not exist.

## Build

```powershell
python Tools/build_hub.py            # writes Lead_Rush_II_Explained.html
python Tools/build_hub.py --strict   # also fails on any build problem or style hit
```

The build reads, on every run:

- every HLI v3 bench record in `Docs/Research/HLI_v3/iterations/*.json` and the measure list in `FEATURES.md`,
- the ledgers in `Docs/AI_Collaboration/data/*.csv` and the generated tables in `Docs/AI_Collaboration/figures/*.md`,
- the weapon assets and the shipped bot profile,
- the living documents listed in `KB_DOCS` in `Tools/build_hub.py`, which become the knowledge base of the guide.

A new bench run or a new ledger row therefore appears on the page with the next build. `Tools/hli3/readme_update.py`, which runs after every HLI iteration, calls the build as its last step.

The build reports unknown facts, glossary keys without an entry, links to missing files, and glossary entries whose `tab` is not an id of the page, and sentences that break the writing rules of the project (the `lint` function in `Tools/build_hub.py`).

## Check

```powershell
python Tools/hub_check.py                                  # three passes in headless Chrome or Edge
python Tools/hub_check.py --shots <dir> --zones hli,qa     # also screenshots, 1280 px and 400 px wide
```

The check opens the page three times: as a file at 1280 px, with a mock of the Claude viewer at 1280 px, and as a file at 400 px. In each pass it opens every tab, presses every control of every ride, asks the guide one question, and fails on any script error, on any ride that shows an error, and on any element wider than the 400 px window.

## Publish

The artifact is <https://claude.ai/artifact/D5cnECRLSNRQjwU73dwMu2> ("Lead Rush II explained", private to the developer until shared from claude.ai). Claude Code republishes it after a build with the `publish_files` tool of the artifact server: the output file is sent as `index.html` to the slug `61d2b067-467f-42f6-bf5f-d46493e59f89`, with the live version as the base version. The artifact declares one capability, `sample`, which lets the guide ask Claude.

One file serves both places. Outside a Claude viewer the guide has no chatbot: it searches the page and the documents and shows the closest passages.

## Rules for new content

- A number is written as a `{{fact}}` when the build can read it. A number typed by hand needs its source in the caption or in the "Exact details" box of the section.
- A ride that simulates is marked `data-basis="toy"`, and its caption says so.
- The text follows the writing rules of the project (no second person, no contractions, digits with a space before the unit, "f/s" for frame rate).
- Colours come from the tokens in `src/css/`; series use the fixed palette `--s1` to `--s8` in order.
- Each tab works at 400 px wide without sideways scrolling of the page.

## Review record

The page was reviewed in three rounds before its first publish (coverage, facts, layout), and then by a second agent (Gemini, 12-14), whose 27 findings were checked against the code and fixed as round 4. The notes are in [`../AI_Collaboration/specs/B210_hub_review.md`](../AI_Collaboration/specs/B210_hub_review.md).
