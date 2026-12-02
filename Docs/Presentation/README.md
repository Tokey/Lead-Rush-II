# Lead Rush II — One-Hour Presentation Guide

This folder holds the clean white **55-slide** one-hour presentation covering why **Lead Rush II** exists, all game features in one place, how four coding agents built it (with token totals and score audits), how the AIs tested an FPS automatically without eyes, how the three kinds of bots work and behave, and how match logging and spectating tie the loop together.

- **PowerPoint deck (white layout + speaker notes + embedded animations & YouTube players):** [`Lead_Rush_II_Presentation.pptx`](Lead_Rush_II_Presentation.pptx) (built via [`Tools/build_presentation.py`](../../Tools/build_presentation.py))
- **Interactive web deck (keyboard + speaker notes + grid overview):** [`index.html`](index.html) ([rendered via htmlpreview](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Presentation/index.html))
- **Code-grounded appendix numbers:** [`APPENDIX_DATA.md`](APPENDIX_DATA.md)

## How to Present (`index.html` vs `.pptx`)

- **Browser (`index.html`):** Works offline or via `htmlpreview.github.io`. Use `ArrowRight` / `ArrowLeft` / `Space` to step through slides, `N` to toggle speaker notes across all slides, `O` to toggle the overview grid (click any card to jump straight to that slide), and `Home` / `End` to jump to the start or links slide.
- **PowerPoint (`Lead_Rush_II_Presentation.pptx`):** Open in Presenter View so speaker notes sit on your screen while the full-screen `16:9` white slides play embedded `.gif` combat/HUD/bot loops and native embedded Slide 2 YouTube videos cleanly.

## 60-Minute Pacing Plan

| Block | Slides | Target time | Focus & talking points |
|---|---:|---:|---|
| **1. Intro, Earlier Games & Game Features** | `01–06` | `0:00 – 0:08` (`8 min`) | White split cover (`Lead Rush II` + main menu hero + 3 stat cards), Slide 2 embedded *Lead Rush* & *Framerate User Study* YouTube videos plus *Lead Rush HDRP* (zero links on Slide 2), Slide 3 embedded 5m 50s Dec 2 live gameplay video, sprint/gunfight/reload/killcam clips, and Slide 6 all-in-one game features grid (`4` maps, `5` guns & `6` sights, modes/lobby, `3` bot types, combat & logs). |
| **2. How the AIs Built It & Token Usage** | `07–16` | `0:08 – 0:18` (`10 min`) | Divider, agent workflow (`239/287` my goals, `191/287` AI design choices), Dec 2 totals (`351` prompts / `280` task rows / `158` bugs / `1.44B` exact Antigravity tokens / `80.7M` Copilot SDK snapshot), both token slides (`Token Usage by Model` + `Tokens: Building vs Playing`), role-weighted contribution score (`Claude 195.9` vs Gemini's 7 split model bars totaling `+55.1` task credit / `+38.3` net + `Neon 4.36x` bundling + `Carbon G81`), and the `D28/D29` ledger fix. |
| **3. How the AIs Tested the Game (`QA_PROCESS.md`)** | `17–21` | `0:18 – 0:26` (`8 min`) | Divider, 3-layer testing stack (`Compile & Build`, `Pose & Aim Audits` across `22` runs / `724` screenshots / `25` gun+sight sets, and `5-Scene QA Bot` passing `91` checks + `5` deliberately broken checks), updated `158`-bug timeline (`60` found playing / `98` AI), real bugs caught by automated QA (killcam `10 cm` eye fix, foot slide `4.25 -> 0.36 m/s`, `0/25` sight clip), and real bot aim vs testing faulty checks (`5` caught bugs in the checks themselves). |
| **4. The Bots: 3 Types First, Then Plots & Views** | `22–35` | `0:26 – 0:42` (`16 min`) | Divider, **Slide 23 (`Three Kinds of Bots`)** introducing Dumb Bot (`#DC2626`), Human Bot (`#2563EB`), and LLM Bot (`#B45309`) side-by-side before plots, why matching K/D hides fake play (`2_bqnq` still hands & slowing down to shoot), 4 stages of human-bot tuning (`B53` -> `B118` -> `B152` -> `B183` data fit), Dec 2 Human vs Dumb First-Person View, identical Eye View camera (`B186`), `F3` Bot Debug HUD (`15` keycaps + cloud wire log), and 8 tactical bot move clips. |
| **5. The LLM Bot (`Groq gpt-oss-20b`)** | `36–39` | `0:42 – 0:48` (`6 min`) | Divider, async cloud orders paired with 60 FPS local aiming, `Commander` / `TacticalMicro` / `AvatarPilot` request/reply loop, and separating HTTP `400`/`429` API errors from bot strategy decisions. |
| **6. Menus, 3-Folder Match Logs & Spectating** | `40–46` | `0:48 – 0:55` (`7 min`) | Divider, `Experiments` & `Skirmish` lobby tabs, clean 3-folder Version 4 logging (`Skirmish`, `Experiments`, `AIvsAI`, automated schema check PASS), dedicated `Spectate` tab, live Dec 2 Saltworks **AI vs AI** Chase HUD + All-Bots overhead debug (`HumanLike 90.2%` vs `DumbRobotic 54.2%`), and full iteration loop. |
| **7. Q&A Backup & Links** | `47–55` | `0:55 – 1:00` (`5 min` + Q&A) | Divider, `6x6` bot separation matrix, 4-stage milestone recap, `C2_DumbVet` K/D vs human score (`0.96` vs `1.04` K/D, `47.6%` vs `93.0%` score), 3 LLM mode comparison, historical `M1–M8` vs `2_bqnq` Groq logs, `55`-bug `Which QA Method Finds What` chart, and Slide `55` 16-card clickable links grid. |

## Live Match Video Capture (Slide 3)

Every prototype, live match video, QA frame, bot first-person comparison, and AI vs AI chase visual in the deck uses local captures or native Slide 2 YouTube embeds. **Slide 3 (`Lead Rush II: Live Gameplay`)** embeds the full `5m 50s` December 2 gameplay capture directly ([`gameplay_live_match.mp4`](../Media/presentation/gameplay_live_match.mp4) with [`gameplay_live_match_poster.jpg`](../Media/presentation/gameplay_live_match_poster.jpg)) with playback controls in both PowerPoint and HTML alongside a bottom link to `https://www.youtube.com/watch?v=L2CwgJmReIo`.
