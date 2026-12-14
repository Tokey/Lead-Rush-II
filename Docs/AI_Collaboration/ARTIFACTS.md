# LR2 artifacts: sources, mirrors, and how to work on them

Claude publishes these pages as private claude.ai artifacts for the developer. Other agents (Gemini, Codex) cannot open
claude.ai links, so every artifact has its source and a standalone copy in this repo. Edits go in the source; Claude republishes
it to claude.ai and rebuilds the mirror. An agent that changes a source while Claude is away notes it on the board, and Claude syncs it.

| Artifact | claude.ai (developer only) | Source (edit this) | Standalone mirror (repo) | Live Rendered Webpage (anyone can open) |
|---|---|---|---|---|
| Human-Likeness Index (HLI): full `HLI(Q ∥ P)` math from `analyze_experiment_session.py`, decay curves, `2_bqnq` & `B183` worked walkthroughs, 10-input simulator, six v1 code defects, and the 5-phase v2 roadmap | None (GitHub Pages / repo native) | `Docs/Research/human-likeness-index.html` (self-contained single HTML) | `Docs/Research/human-likeness-index.html` | **[Open HLI Deep Dive Page](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/human-likeness-index.html)** |
| LR2 Bot Lab: how a bot notices, decides, moves, aims, holds its gun; damage and gun specs; measured presets; how the agents built it | `N4m8D7u9hSv2Zjmvd1YkHs` (v14, 11-29: new section 13.1 'Playing like the developer' (B183) and the 11-29 news; the 11-24 "unreviewed edits" were a line-ending conversion plus the Lead Rush II rename. Republished as a new artifact because updating the old one needed a full read of its 300 KB page; the old `Mj3oVBaf6NpdgRJSsxicPo` stays on v13. For the LLM bots use LR2 LLM Bots below) | `Docs/Bot/src/bot-lab.html` | `Docs/Bot/bot-lab.html` | **[Open LR2 Bot Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)** |
| LR2 LLM Architecture, 3-Mode Command Theater, HLI Explainer & `2_bqnq` Lab: dual-brain loop, live JSON commands & animated bot responses for all 3 LLM modes, step-by-step HLI worked examples + calculator, and player (`2_bqnq`) vs all bots `6×6` C2ST audit | Conversation artifact `LR2_LLM_Architecture.html` (updated 11-30 with `2_bqnq` player vs all bots, 3-mode theater, and HLI worked examples) | `Docs/Bot/llm-architecture.html` (self-contained single HTML) | `Docs/Bot/llm-architecture.html` | **[Open LLM & `2_bqnq` Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)** |
| LR2 Weapon IK: today's robot-driver pipeline, the 11-27 ADS-speed timings and respawn/prone fixes, and the 11-26 measurements (sight lock removed, hands, scope-in-eye, strafing shots, stance run), plus the B125 record | `A9w3NHWzNKcb5VJghzQhrg` (v11, 11-27) | `Docs/Animation/weapon-ik-report.html` | `Docs/Animation/weapon-ik-report.standalone.html` | **[Open Weapon IK Report](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Animation/weapon-ik-report.standalone.html)** |
| LR2 LLM Bots: how the Groq squad commander works (read from the code), measured request failure rates across 11-23 / 11-24 / 11-29 (`2_bqnq` 73.4% OK), 3-mode divergence, and HLI scoring | `HhDwuywk5baY69hsUqXs9P` (v1, 11-26; source updated 11-30 with `2_bqnq`) | `Docs/Bot/src/llm-bots.html` | `Docs/Bot/llm-bots.standalone.html` | **[Open LR2 LLM Bots Audit](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html)** |
| LR2 Bot Brain (merged into the Bot Lab on 11-18) | `NrTa76HJCAAFzydVUuD2Zo` | redirect only | `Docs/Bot/bot-lab.html` (`bot-brain.html` redirects) | **[Open Hub](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/index.html)** |

## Rules for the sources

- A source is a page fragment with no `<!doctype>`, `<html>`, `<head>` or `<body>`; claude.ai wraps it at publish time. It starts
  with `<title>`, then `<style>`, then the content.
- Colours are CSS tokens on `:root`, redefined under `@media (prefers-color-scheme: dark)` (guarded by
  `:root:not([data-theme="light"])`) and again under `:root[data-theme="dark"]`. Components use no literal colours.
- Scripts come only from cdnjs, jsDelivr or unpkg, pinned to an exact version; fonts come only from Google Fonts. Everything else is inline.
- Each page works at 400 px wide with no sideways page scroll.
- Numbers must match the game. The truth lives in `Assets/LR2/Runtime/AI/*.cs`, the presets in
  `LR2ContentBuilder.cs` (`Diff("Recruit", ...)`), weapons in `Assets/LR2/Data/Weapons/WD_*.asset`, bench results in
  `Logs/LR2_*/bench.csv`. Each number is given with its origin next to it.

## Rebuild the mirrors

- The Bot Lab mirror is rebuilt with `python Tools/make_bot_lab_gifs.py` (it rebuilds `Docs/Bot/bot-lab.html` and the GIFs; `build_standalone()` alone
  rebuilds just the page).
- For the Weapon IK report, the standalone copy is the source wrapped in a document skeleton (see the comment at its top).

## Test before handing back

Headless Chrome catches script errors and NaN/undefined text without anyone opening the page:

1. Copy the source to a scratch folder; prepend a script that records `error` and `unhandledrejection` events, and append
   one that clicks every button, steps every range input to min/mid/max, toggles every checkbox and select, then writes the
   recorded errors and any visible `NaN`, `undefined` or `Infinity` text into a `<pre id="__report">`.
2. `chrome.exe --headless=new --disable-gpu --virtual-time-budget=180000 --dump-dom file:///<copy>` and read `__report`.
3. For layout, screenshot isolated sections (`--screenshot`, `--window-size=1280,1800` and `400,1800`, light and dark via
   `document.documentElement.setAttribute('data-theme','dark')`) and look at them.

Bot Lab v13 passed step 1 with zero errors (11-20 02:3x).
