# Lead Rush II — One-Hour Presentation Guide

This folder holds the finished **49-slide** one-hour presentation covering why **Lead Rush II** exists, how four coding agents built it alongside one developer, how human-likeness and LLM squad control work, and how the telemetry/spectate pipeline logs everything cleanly.

- **PowerPoint deck (with speaker notes + embedded animations):** [`Lead_Rush_II_Presentation.pptx`](Lead_Rush_II_Presentation.pptx) (rebuilt via [`Tools/build_presentation.py`](../../Tools/build_presentation.py))
- **Interactive web deck (keyboard + speaker notes + grid overview):** [`index.html`](index.html) ([rendered via htmlpreview](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Presentation/index.html))
- **Code-grounded appendix numbers:** [`APPENDIX_DATA.md`](APPENDIX_DATA.md)

## How to Present (`index.html` vs `.pptx`)

- **Browser (`index.html`):** Works offline or via `htmlpreview.github.io`. Use `ArrowRight` / `ArrowLeft` / `Space` to step through slides, `N` to toggle speaker notes across all slides, `O` to toggle the overview grid (click any thumbnail card to jump straight to that slide), and `Home` / `End` to jump to the start or links slide.
- **PowerPoint (`Lead_Rush_II_Presentation.pptx`):** Open in Presenter View so the conversational speaker notes and slide numbers sit on your laptop screen while the full-screen `16:9` canvas plays embedded `.gif` combat/HUD/bot loops cleanly.

## 60-Minute Pacing Plan

| Block | Slides | Target time | Focus & talking points |
|---|---:|---:|---|
| **1. Intro, Earlier Games & Live Gameplay** | `01–06` | `0:00 – 0:08` (`8 min`) | Why I built Lead Rush II to test human-like bots, `@Tokey35` prototypes (*Last Stand*, *Invasion*, *Lead Rush*, Framerate User Study, *Lead Rush HDRP*), Pre-Alpha 1 & Dec 2 combat/sprint/gunfight/reload/killcam clips, and what's inside the project. |
| **2. Multi-Agent Engineering (`AGENT_COORDINATION.md`)** | `07–15` | `0:08 – 0:20` (`12 min`) | Divider, how I set goals while agents handled architecture (`239/287` developer goal, `191/287` AI design), Dec 2 totals (`351` prompts / `280` task rows / `158` bugs / `1.44B` exact Antigravity tokens / `80.7M` Copilot SDK snapshot), role-weighted contribution score (`Claude 195.9` vs bundled `Neon 4.36x`), and the `D28/D29` attribution correction. |
| **3. Human Bot Stages, Eye View & HUD** | `16–28` | `0:20 – 0:36` (`16 min`) | Divider, why K/D parity hides robotic behavior (`2_bqnq` still-hands & stop-to-shoot tells), 4-stage bot humanization (`B53` -> `B118` -> `B152–157` -> `B183` data fit), Dec 2 side-by-side **Human Bot vs Dumb Bot FP Eye View**, `B186` first-person camera/recoil/shake parity, live `Followed` HUD (`15` keycaps + `LLM` wire, `0 B` when Off), and 8 tactical bot behavior clips. |
| **4. LLM Squad Control (`Groq gpt-oss-20b`)** | `29–32` | `0:36 – 0:44` (`8 min`) | Divider, async high-level order loop vs 60 Hz motor execution, `Commander` / `TacticalMicro` / `AvatarPilot` (`BuildState()` payloads), and separating HTTP `400`/`429` API failures from tactical decisions. |
| **5. Menus, Schema v4 Telemetry & Spectate/AI vs AI** | `33–39` | `0:44 – 0:54` (`10 min`) | Divider, `Experiments` vs `Skirmish` tabs, 3-folder `schemaVersion: 4` logging (`68` Ticks / `31` Summary cols, `D157` snapshot fix, `validate_telemetry_schema.py --all PASS`), dedicated `Spectate` lobby tab (`C22` clean), live Dec 2 Saltworks **AI vs AI** Chase HUD + All-Bots overhead debug (`HumanLike 90.2%` HLI vs `DumbRobotic 54.2%`), and iteration loop. |
| **6. Q&A Buffer & Appendix** | `40–49` | `0:54 – 1:00` (`6 min` + Q&A) | Keep `40–48` ready for questions on the `6x6` C2ST matrix, `B183 R35` verified numbers, `C2_DumbVet` K/D vs HLI (`0.96` vs `1.04` K/D, `47.6%` vs `93.0%` HLI), `M1–M8` vs `2_bqnq` Groq logs, 5 guns / 6 sight specs, method guardrails, and Slide `49` QR/link directory. |

## Optional Uncut Human Video Placeholder (Slide 3)

Every prototype, gameplay clip, bot FP Eye View comparison, and AI vs AI chase visual in the deck is already populated with real local captures or verified `@Tokey35` YouTube links. Only **one optional placeholder** remains on **Slide 3 (`Lead Rush II: Gameplay`)** (`Watch Pre-Alpha 1 (17.11.26) on YouTube • [VIDEO PLACEHOLDER: Uncut Live Match]`):

- Right now it embeds `Docs/Media/gameplay_combat.gif` and links directly to your live `@Tokey35` Pre-Alpha 1 upload (`https://www.youtube.com/watch?v=L2CwgJmReIo`).
- If you record and upload a longer uncut 1–2 minute human-played Skirmish match on a newer build (`12-02` player in `H:\Unity Projects\Builds\Lead Rush II\Lead Rush II.exe`), replace `LR2_PRE_ALPHA_URL` or `video_link_url` and swap `gameplay_combat.gif` in [`Tools/build_presentation.py`](../../Tools/build_presentation.py), then re-run `python Tools/build_presentation.py`.
