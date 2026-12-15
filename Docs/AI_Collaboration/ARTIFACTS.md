# LR2 artifacts: the one current page and the archived pages

Since 2026-12-14 the project has one claude.ai artifact, **Lead Rush II explained**. It is the same file as [`Lead_Rush_II_Explained.html`](../../Lead_Rush_II_Explained.html) at the top of the repository. Other agents (Gemini, Codex, Copilot) cannot open claude.ai links, so they read the file in the repository.

| Page | claude.ai | Source (edit this) | Output in the repository | Rendered page (anyone can open) |
|---|---|---|---|---|
| **Lead Rush II explained**: twelve tabs, 79 interactive figures, a guide that answers questions | <https://claude.ai/artifact/D5cnECRLSNRQjwU73dwMu2> (private to the developer until shared from claude.ai; slug `61d2b067-467f-42f6-bf5f-d46493e59f89`; capability `sample`) | [`Docs/Hub/src/`](../Hub/README.md), built by `Tools/build_hub.py` | `Lead_Rush_II_Explained.html` | **[Open the page](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Lead_Rush_II_Explained.html)** |

The page is rebuilt from the repository and checked with `Tools/hub_check.py`; the steps are in [`Docs/Hub/README.md`](../Hub/README.md). Claude Code republishes the artifact after a build.

## Archived pages

The older interactive pages stay in the repository as dated records. Each opens with an "Archived page" banner that names its date, and its numbers are as of that date. Their five claude.ai artifacts were deleted on 2026-12-14 at the request of the developer (`HhDwuywk5baY69hsUqXs9P` LR2 LLM Bots, `A9w3NHWzNKcb5VJghzQhrg` LR2 Weapon IK, `N4m8D7u9hSv2Zjmvd1YkHs` and `Mj3oVBaf6NpdgRJSsxicPo` LR2 Bot Lab, `NrTa76HJCAAFzydVUuD2Zo` LR2 Bot Brain), so links to them in dated records no longer open.

| Archived page | State | Source | Standalone copy | Rendered page |
|---|---|---|---|---|
| Human-Likeness Index (HLI v1 and v2 math, worked examples, code audit) | record of 12-02 | `Docs/Research/human-likeness-index.html` | the same file | [open](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/human-likeness-index.html) |
| HLI v2 explainer (bot modes, Turing test) | record of 12-10 | `Docs/Research/hli-v2-explainer.html` | the same file | [open](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/hli-v2-explainer.html) |
| LR2 Bot Lab (eight scenarios, presets, the 11-29 fit) | record of 11-29 | `Docs/Bot/src/bot-lab.html` | `Docs/Bot/bot-lab.html` | [open](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html) |
| LLM architecture and `2_bqnq` lab | record of 11-30 | `Docs/Bot/llm-architecture.html` | the same file | [open](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html) |
| LR2 LLM Bots audit | record of 11-30 | `Docs/Bot/src/llm-bots.html` | `Docs/Bot/llm-bots.standalone.html` | [open](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html) |
| LR2 Weapon IK report | record of 11-29 | `Docs/Animation/weapon-ik-report.html` | `Docs/Animation/weapon-ik-report.standalone.html` | [open](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Animation/weapon-ik-report.standalone.html) |
| Older hub pages (`index.html`, `Docs/hub.html`, `Docs/Bot/bot-brain.html`) | redirects | - | - | forward to the current page or to the Bot Lab |

The sections below apply to the archived pages, for the case that one of them is corrected.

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
