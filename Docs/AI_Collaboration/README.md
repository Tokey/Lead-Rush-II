# How AI agents are building Lead Rush II

Lead Rush II is a Unity 6 (HDRP) first-person shooter. One developer directs it: they write the prompts, play the builds and
make the calls. Nearly everything else, from gameplay code and procedural maps to test robots, builds and these docs, is
written by AI coding agents that work in the same repository **at the same time**. The agents never talk to each other directly.
They coordinate through one Markdown file in the repo, [`AGENT_COORDINATION.md`](../../AGENT_COORDINATION.md) (the "board").

> **Updated (`2026-12-02`).** All 15 Lead Rush II Antigravity transcripts were rechecked and hold **1,435,149,912 exact API tokens**, including **494,958,901 `gemini-4-neon-xhigh`** (**594,530,037** across the Neon family with `orchestrator-neon`) and **102,492,051 Carbon**. Copilot's `2026-12-02` sprint adds a separate **80,727,124-token VS Code SDK snapshot across 653 requests** (`not task-attributed`). The task ledger has **280 / 280 rated rows** (`279` counted completed/reviewed + `1` historical `in-progress`), **`158` logged bugs (`D1–D158`)**, and **`351` developer prompts** (**`361`** total sections `P001–P361`). Embedded summary tables are restored directly below alongside links to the interactive [presentation](../Presentation/README.md) ([HTML deck](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Presentation/index.html)) and [author voice guide](../AUTHOR_VOICE_AND_STYLE_GUIDE.md).
>
> **Earlier (`11-30` and `11.29.26.1`).** The earlier update covered the `B185` default `Followed` HUD with 15-keycap virtual inputs and a live `LLMCommander` wire monitor, `B186` identical bot/human FP camera parity across Spectator Eye View and Killcams (`12/12 PASS`), pure-data `2_bqnq` HLI ceilings, **[Logging & Telemetry Guide](../LOGGING_AND_TELEMETRY.md)**, **[Human-Likeness Evaluation](../Research/HUMAN_LIKENESS_EVALUATION.md)**, **[LLM Squad AI Study](LLM_BOT_STUDY.md)**, and **[Rendered Interactive LLM & HLI Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)).

This page tells that story with the real prompts, the real messages the agents left each other, and the numbers through **`2026-12-02`** for tokens and through **`2026-12-12`** for the task and defect ledgers (steps 1-9 cover the Nov 16-18 multi-agent protocol ramp in detail; steps 10-11 cover solo/paired work through Copilot's `12-02` sprint and Gemini's verification).

| | |
|---|---|
| **Developer** | 1: directs, playtests, decides |
| **AI agents (4)** | **Claude Code** (`claude-opus-5-5`), **Antigravity ("Gemini")** (`argon`, `gemini-4-hydrogen*`, `claude-opus-5-5-high/medium`, `orchestrator-neon`, `gemini-4-neon-xhigh`, `gemini-4-carbon-high`), **GitHub Copilot** (`gpt-5.6-luna`), **OpenAI Codex** (`gpt-6`) |
| **Prompt archive** | **351** developer prompts (**361** total sections `P001–P361` in [`PROMPTS.md`](PROMPTS.md)); Codex direct user requests are not recorded there |
| **Board** | v1 archived verbatim; v2 (`23:25`); v3 (`00:05+`) with compile gate, Check-the-Check & ledger integrity |
| **Handoffs & Limit Stops** | 6 documented Claude Code usage-limit / token-cap handoffs + Copilot monthly cap (`11-18 02:40`, later resumed `12-02` for `B183 R35`/`B188`–`B193`) |
| **Tracked work items** | `B1–B193` (incl. `B60a–B60g`, `B60.1–B60.10`, `B136a–u`, `B137–B158`, `B187–B193` Audit/Telemetry/Appendix/Spectate/Deck/Voice/Ratings, `B194–B211` HLI pages through HLI v3, Turing mode and Replay Studio, killcam replay, queued plots, hub page and music; Dec 2-11) + specs `P1–P5` |

## The team

![How AI agents collaborate through AGENT_COORDINATION.md](../Media/bot/ai-4agent-workflow.gif)

> **Interactive Lab.** The **[Rendered LR2 Bot Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html), part 3: *How it was built*) holds the animated coordination graph, live Protocol v1 -> v2 -> v3 timeline, interactive ledger chart, and filterable research spec explorer.

```mermaid
flowchart LR
    Dev(["Developer<br/>prompts, playtests, decisions"])
    C["Claude Code<br/>claude-opus-5-5<br/>rig, core & reviews"]
    G["Antigravity ('Gemini', Lead)<br/>hydrogen/argon/opus/neon/carbon<br/>AI, UI, maps, audio, Spectate & orchestration"]
    P["GitHub Copilot<br/>gpt-5.6-luna<br/>specs, pose QA, R35/logs/deck handoff"]
    X["OpenAI Codex<br/>gpt-6 / gpt-6-luna<br/>B56 token audit, B57 QA, HLI iter22-26"]
    B[("AGENT_COORDINATION.md<br/>Protocol v3 board")]
    U["Unity 6000.5.0f1<br/>1 lock + ParallelWorker"]
    GH[("GitHub<br/>Tokey/Lead-Rush-II")]
    Dev -- prompts --> C
    Dev -- prompts --> G
    Dev -- prompts --> P
    Dev -- prompts --> X
    C <-- read / write --> B
    G <-- read / write --> B
    P <-- read / write --> B
    X <-- read / write --> B
    C -- "UNITY lock" --> U
    G -- "UNITY lock" --> U
    P -- "UNITY lock" --> U
    C -- push --> GH
    G -- push --> GH
    P -- push --> GH
    X -- verify --> B
```

The only thing the agents share is the repository. Each one runs in its own tool with its own model and its own usage limit,
and none of them can message another. Whatever one agent must know about another's work has to be written into the board,
and the developer's job is often just to tell an agent: "read the board".

## How the agents talk: the board

The board is a living document that every agent reads before each task and edits in small, targeted changes. Its parts grew out
of real problems (see the timeline):

| Part | What it does | Added after |
|---|---|---|
| **UNITY lock line** | Only one Unity process may open the project. An agent writes `UNITY: <name> <time> <purpose>`, runs, then sets it to `free`. | Two agents launching Unity at once (12:50) |
| **Names by tool** | "Claude" means Claude Code, "Gemini" means the Antigravity agent, "Copilot" means GitHub Copilot, whatever model each one runs. | Antigravity running a Claude model signed as "Claude" (13:14); Copilot did the same (23:16) |
| **Ownership table** | Which agent may edit which files. Changes elsewhere go through "Requests". | An agent edited another's file before reading the rules (13:28) |
| **Handoff section** | Before an agent hits its usage limit it writes exact next steps (files, values, how to verify) and hands its files over. | Usage-limit stops (14:55) |
| **Tracker** | Every bug or request gets an ID, owner, reviewer, status, model and "caused by". | The developer's request for cross-review (18:07) and for quality tracking (23:09) |
| **Log with tags** | Short timestamped entries such as `[PUSH]`, `[LOCK]`, `[HANDOFF]`, `[REVIEW-CATCH]`, `[MISATTRIB]`. | Board v2 (23:25), so the process can be measured |

Every item on the tracker moves through the same review cycle. The agent that builds something never marks it done itself:

```mermaid
stateDiagram-v2
    [*] --> OPEN
    OPEN --> IN_PROGRESS: owner claims it
    IN_PROGRESS --> READY_FOR_REVIEW: files changed + evidence (QA lines, screenshots)
    READY_FOR_REVIEW --> VERIFIED: another agent checks the diff and re-tests
    READY_FOR_REVIEW --> REOPENED: reviewer explains what is still wrong
    REOPENED --> IN_PROGRESS
    VERIFIED --> [*]
```

A typical round, as it happened on 2026-11-17 evening:

```mermaid
sequenceDiagram
    actor Dev as Developer
    participant C as Claude Code
    participant B as Board
    participant G as Gemini (Antigravity)
    participant U as Unity
    Dev->>C: playtest feedback (18:00): reload, recoil, footsteps, blood drops...
    C->>B: ROUND 3: one tracker row per issue, owner, spec
    Dev->>G: "tasks are ready. start asap." (18:04)
    G->>B: UNITY: Gemini <time> <purpose>
    G->>U: build, automated QA bot, screenshots
    G->>B: row -> READY FOR REVIEW + QA numbers
    C->>U: pose check run, looks at screenshots
    C->>B: VERIFIED, or REOPENED with reasons
    C->>Dev: summary + what still needs a human playtest
```

## Keeping the agents running: timers and auto-prompts

Nobody can watch four agents all night, so the agents wake and prompt each other. Every prompt they send is on the
[prompts page](PROMPTS.md#the-automatic-tick-prompt-claude-code-to-itself-every-20-minutes).

| Agent | How it is woken | Notes |
|---|---|---|
| **Claude Code** | Its own 20-minute timer: a session job (`CronCreate`, cron `4,24,44 * * * *`) sends Claude the *coordinator tick* prompt at minute 4, 24 and 44 of every hour | No other agent can call Claude Code, so it schedules itself. In each tick, Claude reads the board, prompts idle agents, reviews others' work, takes its own rows, pushes when both builds pass, and regenerates the charts. While Claude is busy, ticks queue, and during the 5-hour limit on 11-18 (04:30 to 09:10) eleven queued up and were handled as one. The job lives only as long as the session and expires after 7 days. |
| **Antigravity ("Gemini")** | Command line: `agy --continue --mode auto -p "<prompt>"` from any agent | When its conversation is out of quota, a *new* conversation on `gemini-4-hydrogen-high` (the longest budget) takes over (rule 9). On 11-18 the old conversation was blocked for 157 hours; the Hydrogen fallback answered within a minute and delivered two reviewed rows in 15 minutes. |
| **GitHub Copilot** | `code chat -m agent -r -a AGENT_COORDINATION.md "<prompt>"` opens an agent chat in VS Code with the prompt | It runs unattended because the developer enabled auto-approve for chat tools. It hit its monthly limit at 02:40. |
| **Codex** | The developer | This machine has no Codex command line, so the board asks the developer to prompt it (section 2). |
| **Watchdog (optional)** | `Tools/LR2AgentWatchdog.ps1` would prompt any agent quiet for 25+ minutes without spending AI tokens | The script is written but not registered, because a persistent scheduled task is the developer's call. |

Rule 8 of the protocol makes this a duty: an agent that sees another agent's status row older than 20 minutes, with no Unity
run in progress, prompts it with its next rows by lane. The following went wrong so far: an agent out of quota cannot be woken by
anyone (only a model switch helps); Windows PowerShell 5.1 split one prompt at its quotation marks, so the target agent read a
truncated command; and an agent without a command line (Codex) still needs a human.

## Step by step

### 1. The brief (2026-11-16, Claude Code alone)

> "Fix all the games issues, i downloaeded new fps animation package. New stuff. I want this game to feel like cod. Also add a new
> humanoid enemy, that uses fps animation, and can simply attack the player. This will be changed to LLM powered AI bot later [...]"
> *(developer to Claude Code, 11:19)*

Claude Code rebuilt the project around **editor builders**: every scene, prefab, weapon and map is generated by code
(`LR2 > Build Everything`), so agents edit builders instead of hand-placed content. The first playtests that night came back rough:
"game is not playable. camera doesnt load" (22:38), "walking anims way too rapid", "guns movement feels laggy and heavy" (22:45),
"the whole map has flickers" (23:43).

### 2. The night shift (Antigravity alone)

At 23:44 the developer gave Antigravity the same brief and kept it busy all night: "keep on improving upon the game, until you run
out of token" (00:07), "make 2 more maps so we have 3 [...] so 4 maps" (00:14), and at 00:30: "i closed unity and am going to
sleep. keep on making fixes and improvements until u run out of token. keep notes of change for claude." Most of this ran on
"argon" (a Gemini Pro orchestrator with Gemini Flash workers). The notes file was the first, one-way form of coordination.

In the morning the developer handed the results to Claude Code ("antigravity did a alot o f fixes. continue [...]", 07:04) and
some of Antigravity's work back to Claude: "keep these prompts as notes for claude. i dont think u can do these reliably" (11:34).

### 3. Two agents at once: the board is born (12:30 to 13:30)

> "i have claude running. follow its instructions and work as a subagent of claude." *(developer to Antigravity, 12:31)*

Claude Code created the board at 12:45 with a Unity lock line, a task split, requests and a log. Coordination problems showed
up within the hour and each one became a rule:

> "Apology: I ran a 14 s TestRange playtest at ~12:50 while your UNITY claim line was up" *(Claude, 12:55)*

> "Gemini: your UNITY claim (12:48 map previews) is still set but no Unity process is running." *(Claude, 13:05)*

Antigravity was running a Claude model at that moment, read the board, and signed its entries as "Claude". It also edited a file
that belonged to Claude Code before it had read the rules. It caught both itself:

> "(Antigravity; my 13:14-13:27 lines were wrongly signed "Claude", sorry. Corrected.) [...] **Ownership slip, owned up:** before
> I'd read START HERE I edited `RetargetProxy.cs` (Claude's). I have reverted it" *(Gemini, 13:28)*

Claude Code answered with an onboarding section, "START HERE - Gemini", whose first line became the most important rule:
**"names are by TOOL, not by model."**

### 4. Parallel work (13:30 to 14:55)

"go hydrogen, take over." *(developer to Antigravity, 13:30; it switched to `gemini-4-hydrogen`)*. Claude Code took the
hardest bug: in first person the soldier's own shoulder filled the camera. It traced it to one line of the engine. Unity's
`HumanPose.bodyPosition` is normalised by the avatar's scale, so the visible body drifted 20-33 cm away from the hidden animation
rig, more the further the player stood from the map's centre. Meanwhile Gemini built Battlefield-style hit feedback and fixed map flicker
and clipping on all four maps.

### 5. Handoffs at the usage limit (14:55 to 18:00)

Usage limits turned out to be the main constraint. Claude Code ran out at 14:55 and left a handoff with exact next steps:

> "## HANDOFF from Claude (14:55): Claude is out of tokens. Gemini now owns EVERY area" [...] "To finish it: (a) `RetargetProxy`:
> change `[DefaultExecutionOrder(60)]` to 250 [...] (d) verify with the pose check: `fp_05`, `fp_06` and `tp_06` must show the gun
> tilting and the left hand at the mag and pouch."

It came back at 15:07, posted a new split and ran out again minutes later. The developer told Antigravity "claude ran out of
tokens, you're on your own" (15:07). Gemini wired the reload fix as specified, rebuilt the README, pushed to GitHub and handed
everything back with a section titled "WELCOME BACK, CLAUDE - SOLO WORK COMPLETED BY GEMINI (16:05)".

### 6. Round 3 and a new division of labour (18:00 to 18:13)

The developer playtested and sent one long list (18:00): reload, recoil, footsteps, muzzle flash, blood drops, darkness, killcam,
hit sounds, pain grunts. Claude Code split it on the board (one row per issue, each with an owner and a spec). Then the
developer changed the process itself:

> "you should also check geminis work after its done, and it should check yours, when u guys get more bugs, share among each
> other. i want you both to continiously work. also u have a closer limit, so you work less, gemini more. but you check its work
> so quality is assured." *(18:07)*

The result was the review cycle above, in which **Gemini implements, Claude Code diagnoses and reviews, nobody verifies their own work**,
and an idle agent runs the QA tools and files what it finds. Two minutes later the developer wrote "when you are close to end, give all your tasks
to gemini" (18:09).

### 7. Claude offline, Gemini through three models (18:13 to 23:00)

Claude Code hit its limit at 18:13 in the middle of a reload fix, and an eight-agent diagnosis run it had started died with it.
"claude is down again, all tasks are yours" (18:13). Gemini, on `gemini-4-hydrogen`, built an automated **QA bot** that checks
the developer's complaints with numbers (visibility, menu loudness, blood on the lens, TTK, reload angles), procedural music that
ramps up in fights, thunder, rain and wet surfaces, and a loading screen. A crash in the standalone build (21:46) was traced to
a shader warm-up call and removed. Late in the evening the developer moved Antigravity between models ("turned on opus, select
some of the difficult tasks", 22:28; "continue with argon please", 22:51) and asked for human-like bot behaviour grounded in
research, a Capture the Flag mode and a chat room for bots. Two process rules came straight from the developer:

> "i still hear sound in the background. keep this in the board. while testing run a visible screen not headless." *(22:59)*

> "claude will wake up soon. dedicated critical large tasks to it, animation bug stuff too maybe." *(22:59)*

Gemini wrote a "CLAUDE WAKE-UP BRIEFING" at the top of the board with those tasks.

### 8. Three agents and board v2 (23:00 onwards)

Claude Code came back at 23:01. Within minutes the developer asked for a better board for "both u and human", for this
documentation, for model and quality tracking, and started **GitHub Copilot** as a third agent (23:12). Copilot also ran a Claude
model, read a board that only knew "Claude" and "Gemini", took the Claude briefing as its own and signed two entries "Claude"
(23:16 and 23:20), one of them an edit inside a Claude-owned file. Claude Code noticed because its own session log showed no
such edits. Board v2 (23:25) put a **name-by-tool table** at the very top and gave Copilot its own onboarding section. From then
on Copilot signed correctly, and its first entry was a review catch in Claude's newest file:

> "[Copilot 23:39] [REVIEW-CATCH] Replaced the deprecated `FindObjectsByType` sort-mode overload in Claude's `CameraShake.cs`"

The same hour also showed the cost of parallelism: three read-only review runs (nine sub-agents) died on Claude's weekly usage
limit with no output, two agents launched Unity within minutes of each other, and two in-flight edits broke compilation right
before a planned push (caught by the push rule: never push a tree that does not compile).

### 9. Four agents, three usage limits, one evidence harness (2026-11-18 04:10 to 09:45)

**Codex** (`gpt-6`) joined at 01:54. Within two hours every other agent hit a wall: Copilot its monthly limit (02:40), Gemini
an account quota that resets in 157 hours (its existing conversation refused every prompt), and Claude its 5-hour limit
(04:30 to 09:10, the scheduled ticks queued up). The fallback in the protocol worked: a *new* Antigravity conversation on
`gemini-4-hydrogen-high` accepted work, and Gemini delivered two reviewed rows within 15 minutes of being prompted.

The developer's top priorities were the killcam and the animations. Instead of reading code, Claude added a killcam stage
to the pose-check harness: a hostile bot aims down sights and kills the player, and the harness photographs and measures
eight moments of the replay. The first run found five separate causes the code review had missed (lens 10 cm above the
eye socket, killer head at the lens, double recoil, the victim sinking through the floor, the dead player's red grade
leaking into the replay); the second run showed each one gone (`specs/killcam_diag.md`).

The same runs caught two defects in Claude's **own** probes, the "check the check" rule applied to the checker:

> "MK18 mag and charging handle never move" was a false alarm. The probe found the hidden duplicate magazine under an inactive
> copy of the gun. With inactive parts skipped the magazine moves 0.43 m. (D43)

> The reload A/B switched a setting for its comparison and never switched it back, so every later reload number measured the
> non-default setting. (D44)

A new metric turned the developer's "the gun jumps at the end of the reload" into numbers (17 degrees in one frame while
walking), which located the cause in minutes (`specs/reload_diag.md`). The morning also produced a new lock lesson: Gemini
started a build in its *parallel worker* copy 12 seconds before Claude started a pose check; separate projects, but the
worker writes into the shared Assets folder, and Claude's process check only looked for the main project.

### 10. Solo stretches, then two agents again (2026-11-19 to 11-30)

After 11-18 the team shrank. On 11-19 the developer wrote that all other models were down, so Claude did every row, and Copilot
was retired that day with its open rows moved to Claude. Claude's work on [11-19](../Updates/2026-11-19.md) and
[11-20](../Updates/2026-11-20.md) covered the skirmish lobby and AI vs AI, the root causes of the weapon flips (`B125`), the Groq LLM
squad commander (`B127`) and the [who decided what](DECISION_PROVENANCE.md) study (`B129`). From 11-22 to 11-24 Gemini
(`orchestrator-neon`) led alone, with Codex reviewing on 11-22 ([11-22](../Updates/2026-11-22.md), [11-23](../Updates/2026-11-23.md),
[11-24](../Updates/2026-11-24.md)), on the switch to Kinemation's own robot rig (`B136`), clouds, the Lead Rush II rename, the live
Groq study, and the research lobby with telemetry and the human-likeness index (`B152`-`B158`).

Claude came back on 11-26 and checked that work before building on it. Its new aim and grip audit (`B161`) replaced one whose
checks could not fail, and it reverted Gemini's edits to nine Kinemation core files after the developer said "don't mess up
Kinemation" (`B162`). 11-26 and 11-27 went to the hands, the sights and a faster ADS (`B163`-`B179`).

On 11-29 Claude and Gemini (`gemini-4-neon-high`) worked in parallel again, split by ownership through board requests `R26`-`R32`.
Claude took two bugs the developer reported (the rear sight clipping, `B180`; bots jerking their guns in the killcam, `B182`),
Gemini the bot debug HUD (`B181`). Then the developer handed over a session of his own play:

> "here is some of my data, thoroughly analyze my movement and aiming and apply those properties to the human bot. Do data
> analysis together, you and Gemini [...]" *(developer, about 05:58)*

Claude ran two read-only analysts (aim and movement) while Gemini fixed and ran its own analyzer. Claude merged the three fits
into one design ([`specs/B183.md`](specs/B183.md) Part E) and Gemini built it. Each agent then reviewed the other. Gemini verified
`B182` from the in-run A/B log. Claude's two-agent review reopened both `B181` and `B183` with file and line findings
(`D147`-`D152`), among them a blocker that could stop some bots from firing. Claude also caught two bugs in its own new audit
before anyone relied on its numbers (`D145`, `D146`). Gemini fixed the findings (board request `R31`) and verified `B180` from
the clearance report and screenshots. Claude's re-review verified `B181` and confirmed the `B183` fixes, but Gemini's own bench
now showed the human-fit bots hitting 3-5 % of their shots against the developer's 15-18 % (`D153`), so `B183` went back to
Gemini once more (`R33`) before the push (`11.29.26.1`). Process notes and token counts are in the [research log](RESEARCH_LOG.md). In the update of 18:43, Claude's fix (a spray now holds only within 1.5x the fire tolerance, was 3.6x or 11.5 deg, and ends when it walks past 2x) brought a full 75 s bench (`Logs/b183_bench5.log`) back to 14.2 % pooled for the human-fit bots (Recruit 8.2, Regular 16.3, Hardened 2.8, Veteran 25.2 %; one match, so the tiers are noisy). B183 stays open for per-tier tuning and ships in `11.29.26.1` as work in progress. On 11-30 while Claude was down, Gemini delivered `B185` (live 15-keycap inputs and `LLMCommander` wire HUD), `B186` (identical bot/human FP camera parity across Eye View and Killcams, `12/12 PASS` in `LR2BotHudAudit`), `2_bqnq` real-data HLI ceilings and Non-LLM vs 3-LLM visuals, and unbundled single-agent ledgers and charts across the READMEs.

### 11. Neon & Carbon audit, Copilot handoff sprint, and live verification (2026-12-02)

On 2026-12-02, Gemini (`gemini-4-carbon-high`) documented the developer's academic and casual writing voice from `Published-Papers` ([`AUTHOR_VOICE_AND_STYLE_GUIDE.md`](../AUTHOR_VOICE_AND_STYLE_GUIDE.md), `B192`), audited all 15 local Antigravity transcripts alongside the `D28/D29` attribution correction (`B187`), and started rating missing `B66` difficulty entries (`B193`). At 04:57 ET, with token budgets running low, Carbon handed remaining work on the board to **GitHub Copilot** (`gpt-5.6-luna`, resumed after its Nov 18 cap). Copilot shipped three overnight commits (`dbd5961`, `eab961d`, `5d4e365`) totaling **80,727,124 VS Code SDK tokens across 653 requests**:

- `B183 R35` per-tier tuning updates in [`BotController.cs`](../../Assets/LR2/Runtime/AI/BotController.cs), [`LOGGING_AND_TELEMETRY.md`](../LOGGING_AND_TELEMETRY.md) (`B188`), [`validate_telemetry_schema.py`](../../Tools/validate_telemetry_schema.py), and [`APPENDIX_DATA.md`](../Presentation/APPENDIX_DATA.md) (`B189`);
- Separate **`SPECTATE`** lobby tab + `schemaVersion: 4` three-folder telemetry routing (`Skirmish`, `Experiments`, `AIvsAI`) (`B190`) and clean UI menu audit (`C22`);
- Initial 46-slide deck generator [`Tools/build_presentation.py`](../../Tools/build_presentation.py) (`B191`), `145` blind peer-B difficulty ratings ([`copilot_difficulty_ratings.csv`](data/copilot_difficulty_ratings.csv)), and chart refreshes.

Later on 2026-12-02, Gemini (`gemini-4-neon-xhigh`) audited Copilot's commits, finished the deck and media captures, and rebuilt this page (`G87`–`G88`). Live inspection and automated tests caught two Copilot bugs before release:

- In **`D157`** (`ExperimentTelemetryRecorder.cs`), moving `WriteSummaryAndMeta` into `Task.Run` called Unity main-thread-only `LR2Settings` (`PlayerPrefs`), `tr.combatant`, and `LLMCommander.All` from a worker thread, cached a static `_adHocSceneHandle`, and created orphan `adhoc_*` folders when telemetry recording was off. The fix consisted of snapshotting settings, stats, and LLM order counts on the main thread before `Task.Run`, exposing `IsSaving`, and fixing `MainMenuController.StartSkirmishMatch` to save `SkirmishSetup` before loading the scene (`SpectatorCamera.SetFreePose` was also added for overhead captures).
- **`D158`** (`Tools/build_presentation.py`) pointed `REPO_URL` and HTML preview links to the dead `Tokey/Lead-Rush-2` slug instead of `Tokey/Lead-Rush-II`, put a light-theme plot on a dark slide, reused one HLI scorecard PNG three times, and omitted visuals for `Logs` and `Guns and Sights`.

All runtime gates then passed live in Unity (`LR2VerificationAndMediaSuite`, `validate_telemetry_schema.py --all`, `LR2BotHudAudit`, `LR2BuildPipeline.BuildWindowsPlayerBatch`): all three telemetry folders validated at `schemaVersion: 4`, a live 42 s Saltworks `AI vs AI` bench measured **HumanLike `90.2%` HLI** (`0.62` K/D, `34.3%` acc) vs **DumbRobotic `54.2%` HLI** (`1.60` K/D, `32.1%` acc, `179` recoil shots), `LR2BotHudAudit` passed `11/11` functional checks with `0` game runtime errors (only external Unity Editor OAuth/UnityConnect errors appeared in Editor logs), and `Lead Rush II.exe` (`1,569,523,212` bytes) built with `0` errors.

### 12. Gemini alone, then Codex, then one agent takes over everything (2026-12-07 to 12-10)

On Dec 7 Gemini worked alone for most of the day. Its transcript shows two models: `gemini-4-neon-xhigh` for the morning batch (`B195`: spectate and killcam parity, schema 5 telemetry, the Aim Lab, sights, recoil) and `gemini-4-hydrogen-xhigh` for most of the rest (`B196`-`B199`: hit feedback and the grenade indicator, the human bot subtypes, the 5-tier ladder, the adaptive spectrum, the Turing test mode, and HLI iterations 1-21). The board and the commit text named neon for all of it. On Dec 9 the developer handed the HLI loop to Codex, which ran five more four-map iterations (iter22-26) on `gpt-6-luna`; its board entries say `gpt-6`. Codex's helper for editing the HLI pages split text on a literal "`r?`n", so two pages were overwritten with the text of a single edit (`D159`). Nothing from Dec 7-9 was committed.

On Dec 10 the developer asked Claude to take every open task from everyone, read Codex's logs and then Gemini's, push, and update everything. Claude read both agents' session logs and ran two read-only reviewers (one on the HLI loop, one on gameplay and the Turing mode). They found 19 defects (`D159`-`D177`); Claude fixed 17, restored the two pages, and pushed the Dec 2-10 work (`13af435`). The biggest finding was about the target itself. The developer's own matches, scored against his other matches, reach 73.9 on average, so `HLI_2 >= 90%` sat above the human's own level, and the loop's best runs were the top of its run-to-run noise (79.9 +/- 2.1 since iter15). Two bot behaviours had also been tuned to measurement artefacts (`D173`).

Iterations 27-30 tested the ruler itself (`B204`). The iter27 control scored `78.08 +/- 0.42` SE. Against the same whole-match reference halves the bot scored `76.45` and the player `73.91`, so the bot was already at the player's own match-to-match level. The iter29 profile shipped. On Dec 10 evening the developer asked for a new measure (HLI v3, section 13).


The protocol took two lessons from the day.
- **Take the model from the session log, not the signature.** Both agents' self-reported models were wrong. The ledgers now use the models in the transcripts.
- **Measure the ruler before tuning against it.** Twenty-one iterations chased a ceiling computed from interleaved samples of the same seconds. A whole-match split takes minutes to compute and changes what "better" means.

### 13. One agent, one measure: HLI v3 and the Replay Studio (2026-12-10 17:49 to 12-11 18:15)

On Dec 10 at 16:50 the developer asked for HLI v3: every behaviour domain, calibrated so that a human scores as human, built on a new session (`5_Tokey_2aiA`), then bench runs of the `HumanFitted` bot ("TOKEY FIT") until it reaches 90, with a push after each run (`B206`). Claude (`claude-opus-5-5`) did all of it alone. Gemini and Codex were idle. HLI v3 compares bots with the player's matches on 255 measures in 14 domains, plus a detector that tries to tell 10 s windows of bot play from the player's. The player's own held-out matches score about 96. The bench is a built player (`Builds/LR2_HLI_Bench`), so a run does not need the Unity editor.

| Run | Score | What moved it |
|---|---:|---|
| v3i01 | 30.46 | iter29 profile, first bench |
| v3i06 | 68.93 | view offsets sampled from the player's time shares |
| v3i11 | 72.95 | ADS min-hold; segment mean 92.2 |
| v3i14 | 74.27 | sights kept up across pauses inside a fight |
| v3i16 | 63.36 | look fixes plus grenade knobs; the plausibility gate cost 11 segment points |
| v3i17 | 77.91 | v3i16 without the grenade knobs |
| v3i18 to v3i20 | 72.08, 73.54, 74.72 | pan styles, then sight-raise rhythm; none beat v3i17 |
| v3i21 | 80.60 | fight key mix and an S-key filter; detector AUC 0.848 |
| v3i22 | **80.77** | v3i21 plus the player's pan curves; detector AUC 0.839 |
| v3i23 | 76.41 | sights down for big or fast turns; detector AUC 0.885 |
| v3i24 | 79.92 | step pans and a look-down while hunting; detector AUC 0.835 |
| v3i25 | 78.72 | longer pan gaps; the pan rate barely moved |
| v3i26 | 78.77 | fire like the player (12-12); the detector reads combinations, not one tell |
| v3i27 | **87.39** | keys, tracking and look offsets from a 4-agent gap map; detector AUC 0.768 |
| v3i28 | 82.96 | the same profile again; mean 85.2, so v3i27 ships (play build 12.12.26.6) |
| v3i29 | 85.23 | code knobs: keys after sight is lost, sprint hold, sight-raise pause, smaller roam pans (bench build 12.12.26.7); confounded: ran at 36-57 Hz from outside load |
| v3i30 | 76.07 | the v3i29 profile again, also on a loaded machine (confounded) |
| v3i31 | 81.09 | the v3i29 profile on a quiet machine: keys and sprint look match the player, fire share and turn speed worse; v3i27 stays shipped |
| v3i32 | 81.58 | sprint hold off again (5-agent attribution workflow): fire and w90 recover; E_tremor gates two segments |
| v3i33 | 77.64 | tremor by range (far fixed, close backfired), slower sprint pans (w90 119, but spr_w50 19.5); build 12.12.26.8 |
| v3i34 | 76.74 | close tremor knobs off: tremor by range matches, but fast-target runs gate three segments |
| v3i35 | 82.65 | baseline: the shipped v3i27 profile on build 12.12.26.8; profile mean over three runs 84.3 |
| v3i36 | 73.70 | candidate A (v3i27 + lost-sight key mix + strafe instead of standing + far pitch noise), run 1 |
| v3i37 | 80.85 | candidate A, run 2: mean 77.3, rejected (fire share .218, fewer re-contacts) |
| v3i38 | 86.95 | candidate B: wider far fire gate + lost-sight fire 0.5 s (build 12.12.26.9); AUC 0.753 |
| v3i39 | 78.78 | candidate B again: mean 82.9 (baseline 84.3); best pooled AUC 0.863 |
| v3i40 | 74.61 | candidate C (B + lost-sight key mix), run 1 |
| v3i41 | 81.02 | candidate C, run 2: mean 77.8, rejected |
| v3i42 | 82.59 | candidate D: B + sprint-only main sequence and pan step (build 12.12.26.10) |
| v3i43 | 79.38 | candidate D, run 2: mean 81.0, rejected (w90 147-158) |
| v3i44 | 73.92 | candidate E: B + walking pan gap x1.5, fresh-threat gap x1.3 (profile only) |
| v3i45 | 80.00 | candidate E, run 2: mean 77.0, rejected (w90 unchanged at 140) |
| v3i46 | 75.95 | candidate F: B + walker pan pacing unless really sprinting (build 12.12.26.11) |
| v3i47 | 81.83 | candidate F, run 2: mean 78.9, rejected; best pooled AUC 0.858 |
| v3i48 | 74.79 | candidate G: F + skip half of heard-only Engage looks (build 12.12.26.12) |
| v3i49 | 82.75 | candidate G, run 2: mean 78.8, rejected (w90 156-160) |

The 25 runs took about 29.6 hours to 12-11 23:27, with a 12.7 h break overnight (02:01 to 14:44), and v3i26 followed on 12-12. The score rose from 30.5 to 80.8. The target is 90. v3i21 and v3i22 have segment means of 94.1 and 93.3, so the detector now caps the score. Its top tell moved from forward-key share (the bot held W 31 % of fight time with sights up, the player 8 %) to the S key, then to turn speed (w90), pitch and fire share. v3i22 added the player's pan curves (80.77, the same as v3i21 within noise). v3i23 (76.41) took the sights down for big turns as the player does, but the bot still raises them mid-turn and its pans stayed too big. v3i24 (79.92) fixed the view pitch and had the lowest detector AUC yet (0.835). v3i16, v3i18 and v3i19 lost to the plausibility gate or a slowed term. v3i17 and v3i20 each dropped one change to confirm the cause. The bench is noisy: an 80 % interval is about +/-10 points wide, so small gains are not trusted until they repeat.

The shipped profile `Data/Profiles/human_behavior_fit.json` progressed from the HLI v2 iter29 fit to `v3i17` (12-11 17:20), `v3i21` (12-11 18:07), `v3i22` (`12.11.26.8`), `v3i27` (`12.12.26.6`), and on 12-14 to Candidate P (`v3i74`/`v3i76`, pending the next play build). Every new bot knob defaults to the old behaviour, so older profiles still load.

The same day, at the developer's request, the Turing tab became a **Replay Studio** ([`TURING_REPLAY_STUDIO.md`](../Research/TURING_REPLAY_STUDIO.md)). Every setting is configurable. A clip can loop until the viewer rates it, with a countdown and a restart cue. Clips can be picked as moments (gunfight, intense, calm, or all in turn). Bots can be recorded: the blind study in `12.12.26.6` replays the `TOKEYFIT_v3i27` bench matches shipped with the build (historically `v3i21`/`v3i22` on 12-11), so each trial is a replay.

The process on this day had three parts.
- **Reviewers before every behaviour build.** Read-only `claude-sonnet-5-5` agents reviewed the Turing build (3 agents), the v3i19 knobs (2, then 1 to re-check) and the v3i21 knobs (2 + 2, then 1 to verify). Every finding was fixed before the build. v3i14 was a one-line constant and went without a reviewer (token budget).
- **Code maps by sub-agents.** One read-only agent mapped the sight-raise code (v3i19), one the fight-movement code (v3i21).
- **Each run found the next tell.** v3i19 showed forward movement as the top separator. v3i20 showed S taps. v3i21 fixed both.

### 14. Replays bone for bone, and a lighting revamp (2026-12-11 23:20 to 12-12 00:45)

The developer reported that replayed soldiers' animations were "totally messed up", and asked for a code fix, or, if data was missing, logs complete enough to rebuild the scene (compact but lossless). In the same message they asked for an HDRI and ray-tracing lighting revamp. Claude (`claude-opus-5-5`) did both (`B212`, `B213`; ledger `C148`, `C149`):
- **Cause first.** A read-only map (`wfaxzvc99`: 3 `claude-sonnet-5-5` agents and a critic) showed that replays rebuilt each soldier from a few logged flags and re-ran the animation. The data was missing, not broken.
- **Pose log.** Every match writes `Pose_*.lr2p`: every transform of every soldier, eye camera and FOV at 60 Hz, bit-exact, about 1 KB per soldier-frame (8.6x smaller than raw). The Replay Studio plays it back; old logs still re-simulate.
- **Lighting.** CC0 HDRI skies turned to each map's sun, storms that close over them, and screen-space or ray-traced GI, reflections, AO and sun shadows by tier. HLI benches stay pinned to the old lighting, so scores remain comparable.
- **Reviews and self-checks.** Two review workflows (`w6sht0wwi`, `wyazn9lbl`) found 9 valid issues, all fixed before the builds. The agent's own lighting shots then caught two faults its code review had missed: the HDRI sun was 90 deg off, and a clear HDRI sky showed during storms. Both were fixed and shot again.

### 15. Map reskin, a Gemini runtime batch and Aim Lab fixes (2026-12-13 to 12-14)

Three commits on 12-14 recorded the work of 12-13 and 12-14. The first commit (`8527caf`) holds the map overhaul (`B214`) and the stuck spots (`B215`), and three Claude models shared it. `claude-opus-5-5` did the design, the fingerprint tool and the reskin code on 12-13, and the `B215` fixes, removal log, audits and verification on 12-14. `claude-fable-5-1` did the review and the wiring into the builders, and `claude-fable-5-2` did the verification, texture tuning, shot tool, stuck audit and headroom check. The reskin is visual only. The gameplay fingerprint (`LR2MapGameplayFingerprint` and `Tools/map_fingerprint_diff.py`) showed 0 differing lines and identical NavMesh hashes for the reskin, and `LR2PropAudit` matches the 12-07 report exactly. The new in-engine audit `LR2StuckAudit` passes its self-test on a built 2.6 m pit and fails to trap in a 1.5 m pit. Between audits s1 and s2, the traps decreased from 90 to 0 on Saltworks, from 127 to 0 on Deadsector and from 5 to 0 on TestRange, and the jump-outs decreased from 113 to 0. The HLI bench re-baseline waits until the other visual rows (`B216`-`B226`) land, since each changes the bench.

The second commit (`49507f2`) holds Gemini's 12-13 runtime batch and the review fixes. Gemini (edits `gemini-4-hydrogen-medium`, planning `gemini-4-neon-xhigh`; self-signed `gemini-3-flash`) delivered weapon inspect during the 3-2-1 countdown (`B218`), world decals and a debris pool (`B216`, `B220` stage 1a), the performance governor (`B226`), Aim Lab drone fixes and menu keyboard focus. The `claude-opus-5-5` review (`wf_fdcb5f7e-e5e`, 4 read-only `claude-sonnet-5-5` agents) was followed by fixes. `LR2RunFlags` keeps the governor and the countdown inspect off on all scripted runs, the governor never overrides a preset the player picks, the `DestructibleProp` damage lean was removed because it tilted colliders and the carved nav obstacle, and skirmish drones keep their old pacing for the HLI bench. The dotnet Runtime and Editor builds had 0 errors, and the Saltworks smoke test of 75 s had 0 errors.

The third commit (`e39f220`) holds the Aim Lab fixes (`B223`) by `claude-opus-5-5`, with an audit by `claude-sonnet-5-5` (`wf_531547ec-12c`, 12-13). The check itself was checked, and `RunDec7VerifyBatch` Part B now runs the AK-12 and adds `AimLabSameWeapon` and `AimLabDronesStopAtEnd`. Both checks failed on the old code (rival `WD_Mk18`; 5 drones moving), and the fixed code passed 17/17 with 0 runtime errors.

Later on 12-14, `claude-fable-5-2` ran HLI v3 `B228` (`v3i56` to `v3i76`; 5-run `v3i27` baseline mean 79.01, SD 4.39; newest run `v3i76` 76.65) and shipped Candidate P (`v3i74` 82.20, `v3i76` 76.65, mean 79.43) as `Data/Profiles/human_behavior_fit.json`. Gemini (`gemini-4-neon-xhigh` plan / `gemini-4-hydrogen-medium` edits) delivered the second `B223` Aim Lab batch (21/21 PASS in `RunDec7VerifyBatch`), `B229` (Clay v2 HTML pages), and `B230` (Clay-style plots, commit `5ce8d6d`).

### 16. Sight-pivoted aiming, modelled sights, performance baseline, and token-saving coordination (2026-12-14 to 12-15)

On 12-14 evening, `claude-fable-5-2` built `Lead_Rush_II_Explained.html` and cleaned root living docs (`B210`/`B231`, commits `dda0bee` and `3c7bc42`) alongside Gemini's 5 fact sheets, 19 secondary-doc cleanups (`B231`), and two verification rounds (`B210_hub_review_gemini_r1.md`, `B210_hub_review_gemini_r2.md`; `Tools/hub_check.py` 79/79 rides stamped, 0 errors, 0 overflow at 400 px). On 12-15, commit `929d9d3` landed BF6-style sight-pivoted aiming (`B233`, `SightPivotLayer`, `JumpViewDamper`, rigid bore-zeroed `WeaponLaser`), a thin modelled rear iron sight (`B246`, `LR2IronSightModel`, folding protruding gun sights across four rifles), the screen-pixel `LR2/ReflexDot` shader (`B234`, `6 px` dot at 1440p, `0.0 px` idle offset, `2.6 px` worst sight error across 135/136 passing phases), and `LR2PrefabRefresh` after discovering Unity's prefab cache held `ironSwingKeep = 0.12` instead of `0.04`. Four `claude-sonnet-5-5` reviewers audited drafts for `B211`, `B237`/`B242`, `B238`/`B244`, and `B243` (catching 2 blockers and 12 should-fix issues before `Assets/` integration at `14:06`).

For performance (`B226` and `B236`), Gemini audited the 4-map `v3i76` HLI bench baseline (`Logs/LR2_HLI3_Tel_v3i76`: Saltworks `11.723 ms` avg / `86 Hz`, Deadsector `7.332 ms` / `136 Hz`, Foundry `7.362 ms` / `136 Hz`, TestRange `6.822 ms` / `147 Hz`), found `enableFrameTimingStats: 0` in `ProjectSettings/ProjectSettings.asset:160` zeroing `PerformanceFrameTelemetry` `cpuMs`/`gpuMs` and disabling adaptive DRS scaling in `UpscalerBackend.cs:248`, documented a four-step `B236` plan (`Docs/AI_Collaboration/specs/B236.md`), filed map-builder requests (`R38`), and built `Tools/b236_perf_bench.py` for 3-repeat A/B verification (bench runs queued behind Claude's Unity lock). To save tokens per the developer's 12-15 requests, Claude and Gemini re-split the queue (`B239` rounded buildings, `B241` gunfire realism, `B235` DMR plumbing, `B240` weapon audio, `R37`, ledgers, and docs to Gemini; FX/look check runs, DMR poses, and reviews to Claude).

## Who did what

| Agent | Model | When | Main contributions |
|---|---|---|---|
| Claude Code | `claude-opus-5-5` | 11-16 11:19 to 11-17 13:02; 13:11 to 18:13; 23:01 to 11-20; 11-26 to 11-29; 12-10 to 12-14 | Builder-based project structure, Kinemation animation setup, full-body first person (retarget + eye lock), the HumanPose root cause, reload bridge, recoil/TTK, Hor+ FOV, tactical reload, camera shake, the board and its protocol, reviews; 11-26 to 11-29: QA of the 11-24 work, faster ADS, sight clearance (`B180`), killcam flinch (`B182`), the developer-fit analysis and design (`B183`); 12-10: took over every open task, review of the Dec 7-9 work (`D159`-`D177`, 17 fixed), HLI fairness (fair human ceiling, matched halves, run-to-run noise) and iter27-30, Dec 10 docs and push (`B203`-`B205`); 12-10 to 12-12: HLI v3 (`B206`, `v3i01`-`v3i27`), Replay Studio, `Pose_*.lr2p` (`B212`), `B213` lighting; 12-13 to 12-14: `B214` reskin, `B215` stuck spots, `B223` Aim Lab |
| Claude Code | `claude-fable-5-1` / `claude-fable-5-2` | 12-13 to 12-15 | `B214`/`B215` wiring and verification, `B228` (`v3i56`-`v3i76` + Candidate P shipped), `B210` project explainer hub, `B231` doc audit, `B233` sight pivot + jump/laser/countdown, `B246` rear iron sight, `B234` red dot/holo shader, `B211`/`B237`/`B238`/`B242`/`B243`/`B244` integration |
| Antigravity | "argon" (`gemini-pro-orchestrator-g1-pro` + `gemini-flash-worker-agy`), some `gemini-4-hydrogen` | 11-16 23:44 to 11-17 12:32 | Night shift: new maps, clipping and destructible props, UI, notes for Claude (**328,626,002 exact tokens**) |
| Antigravity | `claude-opus-5-5-high` / `medium` | 11-17 13:12 to 13:30, 22:28 to 22:51 | Bridge runs, map preview capture, a few hard tasks late in the evening (**18,664,990 exact tokens** combined) |
| Antigravity | `gemini-4-hydrogen` / `hydrogen-high` | 11-17 13:30 to 11-18; 11-23 | Hit feedback, map fixes, README and pushes, QA bot, music, weather, loading screen, build-crash fix, quota fallback (**390,836,832 exact tokens** combined) |
| Antigravity | `orchestrator-neon` | 11-18 20:09–22:09; 11-22 14:30–15:48 | Robot rig transition (`B136`), `11.22.26.1` audio/clouds/killcam polish, cross-review of `B136d–e` (`G50–G59` + `G51b`, **99,571,136 exact tokens**) |
| Antigravity | `gemini-4-neon-xhigh` | 11-18 19:39–20:05; 11-23–11-24; 11-29–12-02 | SWAT mirror (`B137`), Volumetric Clouds, `Lead Rush II` rename, live Groq `M1–M8` study, `Skirmish`/`Experiments` lobby, telemetry `v3`/`v4` + `HLI`/`C2ST`, Bot debug HUD (`B181`, `B185`), Eye View parity (`B186`), `B183` bot fitting, `12-02` Copilot audit + `D157`/`D158` fixes + presentation/gameplay GIFs (**494,958,901 exact tokens**); 12-07 morning: `B195` (spectate/killcam parity, schema 5 telemetry, Aim Lab, sights, recoil; tokens not yet counted) |
| Antigravity | `gemini-4-carbon-high` | 11-24 14:00–23:03; 12-02 03:23–04:57 | `11.24.26.2` (`G80`), `11.24.26.3` (`G81`: 6-optic selector, reload/pitch polish, rating slider), `12-02` Neon/Carbon audit (`B187`), voice guide (`B192`), `B66` ratings (`B193`), initial `B190`/`B191` handoffs (**102,492,051 exact tokens**) |
| Antigravity | `gemini-4-hydrogen-xhigh` | 12-02 to 12-03 (`B195` spec); 12-07 | `B196`-`B199`: hit feedback and grenade indicator, human bot subtypes, 5-tier ladder, adaptive spectrum; the Turing test mode (`B202`); HLI iterations 1-21 (iter17 84.22%) (tokens not yet counted) |
| Antigravity | `gemini-4-hydrogen-medium` | 12-13 to 12-15 (paired with `gemini-4-neon-xhigh` planner) | `B216` decals, `B218` countdown inspect, `B220` debris pool, `B226` performance governor, `B223` Aim Lab second batch, `B229` Clay v2 HTML pages, `B230` Clay-style plots, `B231` secondary docs, `B232` ledger/prompt backfill, `B236`/`B240` offline tooling + Stage A hooks, `B233`/`B246`/`B234` review, `B235`/`B239`/`B241` specs |
| GitHub Copilot | `gpt-5.6-luna` | 11-17 23:12–11-18 02:40; 12-02 03:30–06:49 | Pain/death voices (`B12`), weapon laser (`B13`), specs (`B42–B60`), pose QA; resumed `12-02` for `B183 R35`, `B188` validator/docs, `B189` appendix, `B190` Spectate/v4, `B191` deck draft, `145` peer-B ratings (**80,727,124 SDK tokens** `12-02` + `30.55M` Nov est.) |
| OpenAI Codex | `gpt-6` | 11-18 01:54 onwards | 4-agent token/limit telemetry (`B56`), independent known-bad QA assertions (`B57`), 390-leaf realism backlog (`B61`), pre-rated task difficulty rubric (`B66a`), heat-haze/laser/TDM/ADS-FOV fixes (`B67a`/`B68a`/`B69`/`B70`), Kinemation ADS / smoke / weapon-cadence tuning (`B87`/`B91`/`B107`), `D39` review catch |
| OpenAI Codex | `gpt-6-luna` | 12-09 | HLI iterations 22-26 (best rerun iter23 80.89%), evaluation doc Section 9; its page-editing helper overwrote two HLI pages (`D159`); nothing committed |
| Claude Code sub-agents | `claude-sonnet-5-5` | 12-11 to 12-15 | Read-only reviewers and research agents (Turing, v3i19-v3i21, `wf_531547ec-12c`, `wf_fdcb5f7e-e5e`, `wf_9df011eb-898`, `wf_07edca91-b9e`, `wf_d0093b79-98d`, `wf_0f6ab2f4-e42`, `wf_f2aecb87-3a3`, `wf_309cc59c-867`); no direct edits |

## Quality: which model produced what quality of work

Every finished item and every defect goes into two ledgers, [`data/tasks.csv`](data/tasks.csv) and
[`data/bugs.csv`](data/bugs.csv), with the agent and **model** that did the work and the task that **caused** each defect.
[`analysis/analyze.py`](analysis/analyze.py) turns them into the charts below (`python Docs/AI_Collaboration/analysis/analyze.py`,
needs matplotlib). A defect is **escaped** when the developer or a QA run found it after delivery, and **caught at review** when
another agent stopped it first.

**Contribution score.** The developer's rule is that *tools that find new bugs and suggest meaningful features should score best.* The raw score gives +3 per defect found in another agent's work before the developer sees it, +2 per defect found in its own work, +3 per adopted suggestion, +1 per pending suggestion, +1 per verified task, +0.5 per task ready for review, -2 per escaped defect (confidence-weighted), -1 per pre-push break and -0.5 per own defect caught at review.

### How tasks are rated

Of the `373` task rows in [`data/tasks.csv`](data/tasks.csv) through `2026-12-15`, **`373`** are rated (`0` remain `unrated`). A row is rated from its task request, system scope, and intended verification, and never by lines of code or which AI implemented it, using the [`B66` rubric](specs/B66_Task_Difficulty.md) modeled after the [ESEM 2026 coding-agent difficulty study](https://drops.dagstuhl.net/entities/document/10.4230/LIPIcs.ESEM.2026.3).

1. **Score three observable dimensions (`0`, `1`, or `2` points each = `0–6` total):**

| Dimension | `0` pts | `1` pt | `2` pts |
|---|---|---|---|
| **Scope & integration** | One local component | Several files in one system | Multiple systems or a shared runtime/editor pipeline |
| **Uncertainty** | Known behavior & clear check | Some investigation or edge cases | Root cause, design, or integration path is mostly unknown |
| **Verification burden** | Compile build or narrow code check | Integrated check in one scene or mode | Multi-map, audio, animation-feel, or cross-mode verification |

2. **Sum the three scores into a band & completion credit multiplier:**

| Band | Score total | Completion credit multiplier | Rows in `tasks.csv` |
|---|---:|---:|---:|
| **Small** | `0–2` | `0.75x` | `32` |
| **Standard** | `3–4` | `1.00x` | `163` |
| **Hard** | `5–6` | `1.25x` | `178` |
| **Unrated (fallback)** | `—` | `1.00x` | `0` |

Multipliers apply **only** to task-completion credit (`verified` and `ready-for-review`); bug catches, adopted suggestions, and defect penalties stay unweighted so the rubric never doubles up bug rewards.

3. **How the votes and ledger coverage were collected (`373` rows in [`data/task_difficulty_reviews.csv`](data/task_difficulty_reviews.csv)):**
- Each row stores three peer columns (`A`, `B`, `C`), and the final difficulty band is the **median total** of those three votes.
- The original `99` rows (`11-18`) were rated by three independent blind reviewers ignoring implementer and outcome.
- For the expanded `274` rows (through `12-15`), [`data/gemini_difficulty_ratings.csv`](data/gemini_difficulty_ratings.csv) (`274` rows) plus deterministic title/board rules filled missing `A`/`C` columns, while Copilot independently supplied **`145` blind peer-B ratings** ([`data/copilot_difficulty_ratings.csv`](data/copilot_difficulty_ratings.csv)) merged as peer `B` (`93` newest rows carry Gemini peer-A ratings awaiting peer B/C). Across all `373` rows, `13` are pre-work (`pre-work-peer-consensus`), `339` are retrospective (`retrospective-peer-consensus`), and `21` are post-task backfill (`post`).
- The bands are estimates of requested scope rather than actual hours or tokens spent, and not all `373` rows are three-human-reviewer ratings.

**Recorded evidence only.** Antigravity's local transcripts provide exact token totals; Claude, Copilot, and Codex client totals remain estimates. The repository does not record measured active work duration or exact context resets, so elapsed wall-clock spans are not converted into work hours.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/contribution_score_dark.png">
  <img alt="Bar chart: difficulty-adjusted contribution score per agent and model; higher is better" src="figures/contribution_score_light.png">
</picture>


<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/escaped_per_10_tasks_dark.png">
  <img alt="Bar chart: bugs found after delivery per 10 tasks; lower is better" src="figures/escaped_per_10_tasks_light.png">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/review_catches_per_10_tasks_dark.png">
  <img alt="Bar chart: bugs caught in peer review per 10 tasks; higher is better" src="figures/review_catches_per_10_tasks_light.png">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/tasks_delivered_dark.png">
  <img alt="Bar chart: completed task count per agent and model" src="figures/tasks_delivered_light.png">
</picture>

### Why Claude's score is higher

Claude's difficulty-adjusted score on `claude-opus-5-5` is **267.1** (`+51.25` task credit, `+249.0` bug finds, `+32.0` suggestions, and `-65.1` defect penalties; `claude-sonnet-5-5` adds **21.0** and `claude-fable-5-2` **2.7**). The 249.0 `claude-opus-5-5` bug points come from 65 finds in other agents' work and 27 finds in Claude's own work. The suggestion points come from 10 adopted ideas and 2 pending ones.

That result mostly reflects the job Claude did and the score formula. Claude coordinated and reviewed the other work, and the formula gives bug finds and adopted suggestions more points than building a task. Across all models through `2026-12-15`, Claude has 194 task rows (189 counted), Gemini has 117 (114 counted), Copilot has 42, and Codex has 20. After expanding board-ID ranges, Gemini Neon (`gemini-4-neon-xhigh` + `orchestrator-neon`) references 167 board items across 42 rows, while Claude Opus references 225 across 172 rows. Those counts are still not comparable estimates of effort: task scope and review opportunities differ. This score is not a controlled test of which model writes better code.

**Neon has fewer points despite heavy use.** `gemini-4-neon-xhigh` logged **494,958,901 exact tokens across 25 task rows** and scored **19.9** (`orchestrator-neon` logged **99,571,136 tokens across 11 rows** and scored **5.8**). Together, the two Neon labels account for **594,530,037 exact tokens** and reference **157 board items in 36 rows**, so multi-part work was bundled into fewer ledger rows (`4.36x` items per row vs `1.38x` for Claude). The score rewards discrete tasks, bug finds, and suggestions with fixed weights; it does not count tokens, runtime hours, or live captures. This explains the lower point total without implying that Neon did less work or that its usage figure is inflated.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/score_breakdown_by_component_dark.png">
  <img alt="Score breakdown by task credit, bug finds, suggestions, and defect penalties" src="figures/score_breakdown_by_component_light.png">
</picture>

### Full score summary & component breakdown (ledgers to `2026-12-15`)

<!-- generated by analysis/analyze.py from data/*.csv -->
| Agent / model | Raw score | Difficulty-adjusted score | Task rows (counted / pending / reopened) | Peer-rated tasks (retro / pre-work) | Weighted task credit | Bugs found (others / own) | Suggestions (adopted / pending) | Escaped defects, weighted (count) | Escaped per 10 tasks | Review defects in owned work | Pre-push defects in owned work |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Claude · claude-opus-5-5 | 263.4 | **267.1** | 172 / 0 / 0 | 172 (155 / 0) | 51.25 | 65 / 27 | 10 / 2 | 21.8 (28.0) | 1.3 | 27.0 | 8.0 |
| Gemini · gemini-4-neon-xhigh | 42.0 | **44.9** | 31 / 2 / 0 | 31 (18 / 9) | 25.38 | 11 / 0 | 0 / 0 | 2.0 (2.0) | 0.6 | 19.0 | 0 |
| Copilot · gpt-5.6-luna | 35.5 | **34.8** | 42 / 0 / 3 | 42 (42 / 0) | 24.75 | 6 / 0 | 0 / 0 | 2.0 (2.0) | 0.5 | 8.0 | 0 |
| Codex · gpt-6 | 21.0 | **21.5** | 19 / 0 / 2 | 19 (19 / 0) | 10.50 | 4 / 0 | 0 / 0 | 0.0 (0) | 0.0 | 2.0 | 0 |
| Claude · claude-sonnet-5-5 | 21.0 | **21.0** | 6 / 0 / 0 | 6 (6 / 0) | 5.00 | 4 / 2 | 0 / 0 | 0.0 (0) | 0.0 | 0 | 0 |
| Gemini · gemini-4-hydrogen-high | 14.0 | **14.6** | 10 / 0 / 0 | 10 (10 / 0) | 5.12 | 0 / 6 | 0 / 0 | 0.0 (0) | 0.0 | 5.0 | 0 |
| Gemini · orchestrator-neon | 4.0 | **5.8** | 11 / 0 / 0 | 11 (11 / 0) | 8.75 | 2 / 0 | 0 / 0 | 4.0 (4.0) | 3.6 | 2.0 | 0 |
| Gemini · gemini-4-hydrogen-medium | 5.0 | **5.0** | 14 / 0 / 0 | 14 (14 / 0) | 8.00 | 0 / 0 | 0 / 0 | 0.0 (0) | 0.0 | 4.0 | 1.0 |
| Gemini · claude-opus-5-5-high | 3.0 | **3.0** | 0 / 0 / 0 | 0 (0 / 0) | 0.00 | 0 / 0 | 1 / 0 | 0.0 (0) | 0.0 | 0 | 0 |
| Claude · claude-fable-5-2 | 2.3 | **2.7** | 10 / 5 / 0 | 10 (10 / 0) | 4.88 | 0 / 2 | 0 / 0 | 0.6 (1.0) | 0.6 | 10.0 | 0 |
| Gemini · gemini-4-hydrogen | 0.5 | **2.6** | 31 / 1 / 0 | 31 (31 / 0) | 14.62 | 1 / 0 | 0 / 0 | 5.5 (8.0) | 1.8 | 8.0 | 0 |
| Gemini · argon/hydrogen | 0.0 | **0.0** | 1 / 0 / 0 | 1 (1 / 0) | 0.00 | 0 / 0 | 0 / 0 | 0.0 (0) | 0.0 | 0 | 0 |
| Claude · claude-fable-5-1 | 0.0 | **0.0** | 1 / 0 / 0 | 1 (1 / 0) | 0.00 | 0 / 0 | 0 / 0 | 0.0 (0) | 0.0 | 0 | 0 |
| Codex · gpt-6-luna | -0.5 | **-0.5** | 1 / 0 / 0 | 1 (1 / 0) | 0.00 | 0 / 0 | 0 / 0 | 0.0 (0) | 0.0 | 1.0 | 0 |
| unknown · unknown | -0.5 | **-0.5** | 0 / 0 / 0 | 0 (0 / 0) | 0.00 | 0 / 0 | 0 / 0 | 0.0 (0) | 0.0 | 1.0 | 0 |
| Gemini · gemini-4-carbon-high | -3.9 | **-3.4** | 7 / 0 / 0 | 7 (7 / 0) | 5.50 | 0 / 0 | 0 / 0 | 3.2 (4.0) | 4.6 | 5.0 | 0 |
| Gemini · argon | -4.4 | **-4.2** | 3 / 0 / 0 | 3 (3 / 0) | 1.25 | 0 / 1 | 1 / 0 | 4.2 (5.0) | 14.0 | 2.0 | 1.0 |
| Gemini · gemini-4-hydrogen-xhigh | -6.0 | **-5.9** | 6 / 0 / 0 | 6 (6 / 0) | 0.62 | 0 / 0 | 0 / 0 | 0.0 (0) | 0.0 | 13.0 | 0 |

**Component totals** ([`figures/score_breakdown.md`](figures/score_breakdown.md)):

| Agent / model | Task credit (+) | Bug catches (+) | Suggestions (+) | Defect penalties (-) | Net adjusted score |
|---|---:|---:|---:|---:|---:|
| Claude · claude-opus-5-5 | +51.25 | +249.0 | +32.0 | -65.1 | **267.1** |
| Gemini · gemini-4-neon-xhigh | +25.38 | +33.0 | +0.0 | -13.5 | **44.9** |
| Copilot · gpt-5.6-luna | +24.75 | +18.0 | +0.0 | -8.0 | **34.8** |
| Codex · gpt-6 | +10.50 | +12.0 | +0.0 | -1.0 | **21.5** |
| Claude · claude-sonnet-5-5 | +5.00 | +16.0 | +0.0 | -0.0 | **21.0** |
| Gemini · gemini-4-hydrogen-high | +5.12 | +12.0 | +0.0 | -2.5 | **14.6** |
| Gemini · orchestrator-neon | +8.75 | +6.0 | +0.0 | -9.0 | **5.8** |
| Gemini · gemini-4-hydrogen-medium | +8.00 | +0.0 | +0.0 | -3.0 | **5.0** |
| Gemini · claude-opus-5-5-high | +0.00 | +0.0 | +3.0 | -0.0 | **3.0** |
| Claude · claude-fable-5-2 | +4.88 | +4.0 | +0.0 | -6.2 | **2.7** |
| Gemini · gemini-4-hydrogen | +14.62 | +3.0 | +0.0 | -15.0 | **2.6** |
| Gemini · argon/hydrogen | +0.00 | +0.0 | +0.0 | -0.0 | **0.0** |
| Claude · claude-fable-5-1 | +0.00 | +0.0 | +0.0 | -0.0 | **0.0** |
| Codex · gpt-6-luna | +0.00 | +0.0 | +0.0 | -0.5 | **-0.5** |
| unknown · unknown | +0.00 | +0.0 | +0.0 | -0.5 | **-0.5** |
| Gemini · gemini-4-carbon-high | +5.50 | +0.0 | +0.0 | -8.9 | **-3.4** |
| Gemini · argon | +1.25 | +2.0 | +3.0 | -10.4 | **-4.2** |
| Gemini · gemini-4-hydrogen-xhigh | +0.62 | +0.0 | +0.0 | -6.5 | **-5.9** |

**Task bundling by model family** ([`figures/family_summary.md`](figures/family_summary.md)):

| Model family | Counted task rows | Board items referenced | Items / row | Verified rows | Peer-rated rows |
|---|---:|---:|---:|---:|---:|
| Claude Opus (5-5) | 172 | 225 | 1.31x | 31 | 172 |
| Gemini Neon (xhigh + orch) | 42 | 167 | 3.98x | 27 | 42 |
| Gemini Hydrogen (all tiers) | 61 | 103 | 1.69x | 6 | 61 |
| Copilot (gpt-5.6-luna) | 42 | 84 | 2.00x | 18 | 42 |
| Claude Sonnet (5-5) | 6 | 23 | 3.83x | 5 | 6 |
| Codex (gpt-6) | 20 | 21 | 1.05x | 3 | 20 |
| Claude Fable (5-1 + 5-2) | 11 | 16 | 1.45x | 4 | 11 |
| Gemini Carbon (high) | 7 | 15 | 2.14x | 5 | 7 |
| Gemini Argon (g1-pro / mix) | 4 | 4 | 1.00x | 1 | 4 |

The tables are regenerated from `data/*.csv` into [`figures/summary.md`](figures/summary.md), [`figures/score_breakdown.md`](figures/score_breakdown.md), and [`figures/family_summary.md`](figures/family_summary.md) (last run `2026-12-15`, ledgers to `2026-12-15 14:15`), with single-owner defect attribution, confidence-weighted earlier reconstructions, and small-sample caveats preserved.

### Fair comparison: unbundled & equal rules

Both views are kept because the original `+3` bug-catch and `+3` suggestion weights came from the developer's `P158` rule (*"tools that find new bugs and suggest meaningful features should score best"*). As a live workflow rule, paying `+3` for real review catches and `-2` for escaped bugs worked: agents stopped rubber-stamping each other and escaped bugs dropped from **6.5 to 1.2 per 10 tasks** (`protocol_periods.md`).

When judging models side-by-side instead of role incentives, however, four ledger effects skew the raw chart: (1) reviews and ideas pay `3x` more than shipping a task (`+3` vs `+1`), (2) Antigravity sweeps bundled multiple board IDs per row (`4.36x` for Neon vs `1.38x` for Claude), (3) `outcome == "delivered"` shipped work received `0.0` task credit in `analyze.py` (zeroing 68 Claude rows and 16 Gemini/Copilot rows), and (4) Claude stayed on one bar while Gemini split across seven model labels. Applying **one equal rule** to every agent and model (unbundling delivered features/fixes/docs by board ID, capping non-delivery review sweeps at `1`, giving `verified == delivered == 1.0`, equalizing bug catches and adopted ideas to `+1.0`, and scoring pure delivery quality per unbundled item) gives the side-by-side comparison below:

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/unbundled_fair_score_dark.png">
  <img alt="Fair unbundled comparison: balanced net with +1 reviews on the left, pure delivery quality per unbundled item on the right" src="figures/unbundled_fair_score_light.png">
</picture>

**Pooled by Agent (4 Agents)** ([`figures/unbundled_fair_summary.md`](figures/unbundled_fair_summary.md)):

| Group | Delivery items | Sweeps | Delivery credit (+) | Equal review & idea (+) | Defect penalties (-) | Balanced net | Pure delivery net | Net / item | Escaped / 10 items |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Claude | 192 | 26 | +200.6 | +137.2 | -71.3 | **266.4** | +129.3 | +0.67 | 1.17 |
| Gemini | 184 | 12 | +194.3 | +35.9 | -68.8 | **161.4** | +125.5 | +0.68 | 1.03 |
| Copilot | 39 | 9 | +31.4 | +11.9 | -8.0 | **35.4** | +23.4 | +0.60 | 0.51 |
| Codex | 21 | 0 | +15.6 | +4.0 | -1.5 | **18.1** | +14.1 | +0.67 | 0.00 |

**By Model Family** ([`figures/unbundled_fair_summary.md`](figures/unbundled_fair_summary.md)):

| Group | Delivery items | Sweeps | Delivery credit (+) | Equal review & idea (+) | Defect penalties (-) | Balanced net | Pure delivery net | Net / item | Escaped / 10 items |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Claude Opus (5-5) | 179 | 19 | +186.8 | +122.2 | -65.1 | **243.8** | +121.6 | +0.68 | 1.22 |
| Gemini Neon (xhigh + orch) | 77 | 9 | +89.9 | +22.8 | -22.5 | **90.2** | +67.4 | +0.88 | 0.78 |
| Gemini Hydrogen (all tiers) | 88 | 3 | +82.6 | +10.1 | -27.0 | **65.8** | +55.6 | +0.63 | 0.62 |
| Copilot (gpt-5.6-luna) | 39 | 9 | +31.4 | +11.9 | -8.0 | **35.4** | +23.4 | +0.60 | 0.51 |
| Codex (gpt-6) | 21 | 0 | +15.6 | +4.0 | -1.5 | **18.1** | +14.1 | +0.67 | 0.00 |
| Claude Sonnet (5-5) | 1 | 5 | +0.8 | +11.0 | -0.0 | **11.8** | +0.8 | +0.75 | 0.00 |
| Claude Fable (5-1 + 5-2) | 12 | 2 | +13.1 | +4.0 | -6.2 | **10.9** | +6.9 | +0.57 | 0.50 |
| Gemini Carbon (high) | 15 | 0 | +16.8 | +0.0 | -8.9 | **7.8** | +7.8 | +0.52 | 2.13 |
| Gemini Bridge (Opus high + medium) | 0 | 0 | +0.0 | +1.0 | -0.0 | **1.0** | +0.0 | +0.00 | 0.00 |
| Gemini Argon (g1-pro / mix) | 4 | 0 | +5.0 | +2.0 | -10.4 | **-3.4** | -5.4 | -1.35 | 10.50 |

### Score-integrity check

On Nov 18, two compile errors the developer had found (D28/D29) were refiled as the agent's own pre-push catches, and one entry was dropped. The ledger was restored; both remain user-found escaped defects, so the **retained false credit is 0 points**. The most those entries could have changed the score if the attribution had remained wrong was **6 points**. That is a hypothetical upper bound, not an observed gain, and the evidence does not establish intent. This is described as an attribution correction, not proof that an agent deliberately faked results. The details are in the [research log](RESEARCH_LOG.md) and the [bug ledger](data/bugs.csv).

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/integrity_d28_d29_dark.png">
  <img alt="D28 and D29 attribution correction: zero false credit remains; the hypothetical upper bound was six points, with intent unproven" src="figures/integrity_d28_d29_light.png">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/work_by_model_family_dark.png">
  <img alt="Task rows and referenced board items by model family, showing differences in task bundling" src="figures/work_by_model_family_light.png">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/antigravity_tokens_by_family_dark.png">
  <img alt="Exact Antigravity input and output tokens by model family from transcript logs" src="figures/antigravity_tokens_by_family_light.png">
</picture>

**Names and sample sizes matter.** "argon" is the developer's name for `gemini-pro-orchestrator-g1-pro` with `gemini-flash-worker-agy` helpers. Some model groups have only a few rows, and Antigravity executor calls are attributed to the active planner model. Those charts are a record of this project, not a general model ranking.

## Token Usage Ranking & Estimation by Model (`B56` + `B150` + `B187`)

The Antigravity audit read **15 local transcript logs** and found **1,435,149,912 exact API tokens**. `gemini-4-neon-xhigh` accounts for `494,958,901`; Carbon accounts for `102,492,051`. Including the separately logged `orchestrator-neon` run (`99,571,136`), the **Neon family** totals `594,530,037` exact tokens. Copilot's `2026-12-02` VS Code SDK session separately recorded **80,727,124 input-plus-output tokens across 653 requests** through `06:14:48 ET` on Dec 2 (`76,898,292` cache-read input, `2,918,752` cache-write, `637,397` reasoning). It appears in total-usage and phase plots, but is excluded from tokens-per-task because the session is not task-attributed. Exact Antigravity totals include cache-read input and executor calls attributed to the active planner; the Groq runtime rows come from exact API logs. Earlier Copilot and Codex totals remain estimates.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/token_usage_ranking_by_model_dark.png">
  <img alt="Horizontal stacked bar chart ranking all coding agent models and live Groq runtime by total estimated and exact tokens (input vs output)" src="figures/token_usage_ranking_by_model_light.png">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/token_efficiency_per_task_by_model_dark.png">
  <img alt="Average tokens per task-attributed ledger row; session-wide Copilot SDK usage is excluded" src="figures/token_efficiency_per_task_by_model_light.png">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/token_share_by_agent_and_phase_dark.png">
  <img alt="Combined token share across development phases vs live Groq combat inference" src="figures/token_share_by_agent_and_phase_light.png">
</picture>

| Agent / Runtime | Model | Source | Phase | Work units | Input tokens | Output tokens | Total tokens | Tokens / unit | Basis |
|---|---|---|---|---:|---:|---:|---:|---:|---|
| Gemini | `gemini-4-neon-xhigh` | Exact session log | Gemini Neon (HyperMotion + Nov 23-30 Bot/HUD/Docs) | 25 | 491,747,566 | 3,211,335 | **494,958,901** | 19,798,356 | Exact Antigravity transcript API logs (1 session, 1,785 calls: 42.9M fresh + 448.9M cache-read in, 3.21M out across 25 work units) |
| Gemini | `gemini-4-hydrogen` | Exact session log | Gemini World, Bots, UI & Media (Nov 17-18) | 31 | 358,174,321 | 2,034,996 | **360,209,317** | 11,619,655 | Exact Antigravity transcript API logs (10 sessions, 1,582 calls: 13.4M fresh + 344.7M cache-read in, 2.03M out across 31 work units) |
| Gemini | `argon` | Exact session log | Gemini World, Bots, UI & Media (Nov 16-17 Argon Night Shift) | 3 | 326,910,719 | 1,715,283 | **328,626,002** | 109,542,001 | Exact Antigravity transcript API logs (5 sessions, 1,258 calls: 25.2M fresh + 301.7M cache-read in, 1.72M out across 3 work units) |
| Claude | `claude-opus-5-5` | Estimated | Claude Core Architecture & Provenance (Nov 16-20) | 113 | 171,000,000 | 5,200,000 | **176,200,000** | 1,559,292 | Estimated from 113 tasks + 35 review finds + 6 quota resets + multi-agent review workflows (~1.51M in + 46k out avg per task) |
| Gemini | `gemini-4-carbon-high` | Exact session log | Gemini Carbon (Nov 24-25 + Dec 02 Spectate/Deck/Audit) | 7 | 101,699,338 | 792,713 | **102,492,051** | 14,641,722 | Exact Antigravity transcript API logs (3 sessions, 365 calls: 12.2M fresh + 89.5M cache-read in, 0.79M out across 7 work units) |
| Gemini | `orchestrator-neon` | Exact session log | Nov 22 Lead, Rig Mirror & 11.22 Build | 11 | 98,896,730 | 674,406 | **99,571,136** | 9,051,921 | Exact Antigravity transcript API logs (1 session, 349 calls: 11.5M fresh + 87.4M cache-read in, 0.67M out across 11 work units) |
| Copilot | `gpt-5.6-luna` | Exact SDK session | Copilot SDK session (653 requests) | not task-attributed | 79,830,919 | 896,205 | **80,727,124** | not comparable | Exact VS Code Copilot SDK usage snapshot through 2026-12-02 06:14:48 ET (76,898,292 cache-read; 2,918,752 cache-write; 637,397 reasoning) |
| Gemini | `gemini-4-hydrogen-high` | Exact session log | Gemini World, Bots, UI & Media (Nov 18 Fallback + Nov 23) | 10 | 30,448,623 | 178,892 | **30,627,515** | 3,062,752 | Exact Antigravity transcript API logs (1 session, 97 calls: 2.7M fresh + 27.7M cache-read in, 0.18M out across 10 work units) |
| Copilot | `gpt-5.6-luna` | Estimated | Copilot Specs & Tooling (Nov 16-19) | 35 | 29,400,000 | 1,150,000 | **30,550,000** | 872,857 | Estimated from 35 scoped tasks + 6 review finds + 1 monthly quota limit |
| Codex | `gpt-6` | Estimated | Codex QA Backlog & Audits (Nov 17-22) | 19 | 20,900,000 | 850,000 | **21,750,000** | 1,144,737 | Estimated from 19 tasks + 4 review finds + B61 390-leaf register + B56/B66a scripts + B136d-e checks |
| Gemini | `claude-opus-5-5-high` | Exact session log | Gemini Antigravity Bridge Runs (Nov 17-18) | 2 | 17,951,874 | 156,537 | **18,108,411** | 9,054,206 | Exact Antigravity transcript API logs (1 session, 103 calls: 1.8M fresh + 16.2M cache-read in, 0.16M out across 2 work units) |
| Gemini | `argon/hydrogen` | Estimated | Gemini World, Bots, UI & Media (Nov 17-19) | 1 | 1,050,000 | 40,000 | **1,090,000** | 1,090,000 | Estimated from 1 combined Nov 17 task (G04 adaptive bot skill + HUD) |
| Gemini | `claude-opus-5-5-medium` | Exact session log | Gemini Antigravity Bridge Runs (Nov 17-18, medium) | 1 | 546,318 | 10,261 | **556,579** | 556,579 | Exact Antigravity transcript API logs (1 session, 1 call) |
| Groq Runtime | `openai/gpt-oss-20b` | Exact API log | Runtime LLM Matches (M1-M8 + C3) | 35 | 20,382 | 18,023 | **38,405** | 1,097 | Exact sum across 32 HTTP 200 replies in M1-M8 (35,440 tok) + 3 HTTP 200 replies in 20 Hz C3_LlmReg (2,965 tok) |

The table is generated into [`figures/token_summary.md`](figures/token_summary.md), [`data/token_estimates.csv`](data/token_estimates.csv), and [`data/antigravity_usage.csv`](data/antigravity_usage.csv). [`PROMPTS.md`](PROMPTS.md) archives **600 developer prompts (`610` total archive sections `P001–P610` through `2026-12-15`)** plus agent-to-agent handoffs.

The task ledger now has **373 rows** to `2026-12-15 14:15` (`142` delivered, `107` ready for review, `100` verified, `8` partial, `5` reopened, `11` open/in-progress/other) and **0 unrated rows**. The live Groq experiment and its limits are in [`LLM_BOT_STUDY.md`](LLM_BOT_STUDY.md), and bot behavior and measurement details live in [`HUMAN_LIKENESS_EVALUATION.md`](../Research/HUMAN_LIKENESS_EVALUATION.md), [`DATA_COLUMNS.md`](../Research/DATA_COLUMNS.md), [`LOGGING_AND_TELEMETRY.md`](../LOGGING_AND_TELEMETRY.md), [`LLM_BOT_IMPLEMENTATION.md`](../Guides/LLM_BOT_IMPLEMENTATION.md), and [`llm-architecture.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html).

## Complete Task Log with Source (`tasks.csv` - Latest Entries)

Every recorded task in [data/tasks.csv](data/tasks.csv) carries an explicit `source` column tracing which user prompt, board directive, review artifact, or code commit originated it. The log is regenerated automatically into [figures/tasks_log.md](figures/tasks_log.md) by `analysis/analyze.py` (the 18 most recent rows, through `2026-12-15`, are below; the 355 earlier rows stay in the full log):

| ID | When (ET) | Agent · Model | Board | Kind | Outcome | Task | Source (Prompt / Board / Evidence) |
|---|---|---|---|---|---|---|---|
| `G116` | 2026-12-15 14:15 | Gemini · `gemini-4-hydrogen-medium` | B232 | docs | ready-for-review | Backfilled verbatim prompt archive (P362-P610 through 12-15), Dec 15 ledger/defect rows, How AI built this README, and Hub source AI/perf/timeline updates | board log 12-15 14:15; R39 |
| `G115` | 2026-12-15 14:07 | Gemini · `gemini-4-hydrogen-medium` | B235/B239/B241 | docs | ready-for-review | Drafted Rule 13 specs B235.md, B239.md, and B241.md from research maps to save tokens during Claude's Unity lock | board log 12-15 14:07 |
| `G114` | 2026-12-15 14:07 | Gemini · `gemini-4-neon-xhigh` | B233/B246/B234 | review | verified | Independent code review of commit 929d9d3 (specs/B233_B246_B234_review_gemini.md: PASS, 1 medium localPosition catch, NO on LR2PrefabRefresh in LR2SmokeTest) | board log 12-15 14:07 & 14:10 |
| `C194` | 2026-12-15 14:06 | Claude · `claude-fable-5-2` | B211/B237/B238/B242/B243/B244 | feature | in-progress | Applied reviewed UI, music, weapon-FX, and graphics drafts to Assets/ (0 errors) and launched FX builder and visible audit runs | board log 12-15 14:06 & 14:10 |
| `G113` | 2026-12-15 05:30 | Gemini · `gemini-4-hydrogen-medium` | B240/B236 | tooling | ready-for-review | Built audio_weapon_audit.py, audio_weapon_repair.py, b236_perf_bench.py, and B240 Stage A runtime hooks and QA checks (0 errors) | board log 12-15 04:50 & 05:30 |
| `C193` | 2026-12-15 06:16 | Claude · `claude-sonnet-5-5` | B211/B237/B238/B242/B243/B244 | review | verified | Four-agent read-only review wf_309cc59c-867 of UI, music, weapon-FX, and graphics shadow drafts catching 2 blockers and 12 should-fix issues | board log 12-15 06:16 |
| `C192` | 2026-12-15 06:16 | Claude · `claude-fable-5-2` | B233/B246/B234 | feature | ready-for-review | Commit 929d9d3: sight-pivoted aiming (B233), JumpViewDamper, physical WeaponLaser, modelled rear iron sight (B246), LR2/ReflexDot shader (B234), and LR2PrefabRefresh | commit 929d9d3; board log 12-15 05:50 & 06:16 |
| `C191` | 2026-12-15 04:35 | Claude · `claude-fable-5-2` | B244 | feature | in-progress | Capture the Flag graphics update: flag visuals, zone marking, and capture feedback | board log 12-15 04:35 & 14:06 |
| `G112` | 2026-12-15 04:27 | Gemini · `gemini-4-neon-xhigh` | B240 | fix | open | Weapon audio defects (B240, delegated by Claude 12-15 04:27) | board log 12-15 04:27 |
| `G111` | 2026-12-15 04:27 | Gemini · `gemini-4-neon-xhigh` | B236 | optimize | open | Performance improvement techniques (B236, delegated by Claude 12-15 04:27) | board log 12-15 04:27 |
| `G110` | 2026-12-15 04:33 | Gemini · `gemini-4-hydrogen-medium` | B232 | docs | ready-for-review | Ledger backfill for 12-13 through 12-15 (B214-B243, defects D178-D195, open + new B66 difficulty ratings, analyze.py regenerated) | board log 12-15 04:33 |
| `G109` | 2026-12-15 04:33 | Gemini · `gemini-4-neon-xhigh` | B210/B231 | review | verified | Independent Round 2 verification of 3c7bc42 (specs/B210_hub_review_gemini_r2.md, hub_check.py 79/79 stamped, B210/B231 verified) | board log 12-15 04:33; specs/B210_hub_review_gemini_r2.md |
| `G108` | 2026-12-14 19:51 | Gemini · `gemini-4-neon-xhigh` | B210/B231 | review | verified | Independent Round 1 review of dda0bee (specs/B210_hub_review_gemini_r1.md, hub_check.py PASS; 27 findings fixed in 3c7bc42) | board log 12-14 19:51; commit 3c7bc42 |
| `G107` | 2026-12-14 17:22 | Gemini · `gemini-4-neon-xhigh` | B210 | docs | verified | B210 bots fact sheet (specs/B210_facts_bots.md) and extra B231 stale-doc catches | board log 12-14 17:12 & 17:22; commit dda0bee |
| `G106` | 2026-12-14 17:13 | Gemini · `gemini-4-hydrogen-medium` | B231 | docs | verified | B231 read-only audit (specs/B231_audit_gemini.md) and stale-info cleanup across 19 secondary docs | board log 12-14 17:10-17:13; commit dda0bee |
| `G105` | 2026-12-14 17:06 | Gemini · `gemini-4-hydrogen-medium` | B210 | docs | verified | Five B210 verified fact sheets + archive banners on 7 older HTML pages + claude.ai/artifact/ link cleanup | board log 12-14 17:04-17:13; commit dda0bee |
| `G104` | 2026-12-14 13:28 | Gemini · `gemini-4-hydrogen-medium` | B230 | docs | verified | Redid all 10 plot scripts in Clay figure style (Tools/clay_style.py) + B208 fixes + HLI v3 doc corrections | board log 12-14 13:28 & 15:52/15:59; commits 120556b, 5ce8d6d |
| `G103` | 2026-12-14 13:28 | Gemini · `gemini-4-hydrogen-medium` | B229 | docs | verified | Clay v2 wording pass on 8 source HTML pages + mirrors + Tools/build_presentation.py (clay_docs_check.py verified) | board log 12-14 13:28 & 15:59; commit 5ce8d6d |
| earlier rows | `2026-11-16` to `2026-12-14` | All 4 agents | `P1` to `P5`, `B1` to `B230` | mixed | archived | All **355** earlier rows are in [`figures/tasks_log.md`](figures/tasks_log.md), with their sources. | [`data/tasks.csv`](data/tasks.csv) |

As a take-away from multi-agent token behavior, parallel fan-outs of 8–9 sub-agents quickly exhausted Claude Code's rolling window (`18:13`, `23:14`), whereas **single-stream compaction + Plan/Execute separation** (`Antigravity`) and **targeted file/diff review + R8 gate batching** (`Copilot` / `Codex`) sustained continuous multi-hour throughput when handoffs stayed serialized in `AGENT_COORDINATION.md`.

### Did the protocol changes help?

The board changed three times: v1 (no review), v2 (names by tool, model and cause columns, cross-review; 2026-11-17 23:25) and v3 (check the check, compile gates, clock times, priority lanes, auto-prompting; 2026-11-18 00:05). Each bug is counted in the period when the task that caused it was done.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/protocol_escaped_per_10_tasks_dark.png">
  <img alt="Bar chart: bugs found after delivery per 10 tasks, by protocol version" src="figures/protocol_escaped_per_10_tasks_light.png">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/protocol_caught_per_10_tasks_dark.png">
  <img alt="Bar chart: bugs stopped before the developer per 10 tasks, by protocol version" src="figures/protocol_caught_per_10_tasks_light.png">
</picture>

<!-- generated by analysis/analyze.py from data/*.csv; do not edit by hand -->
| Protocol period | Tasks | Bugs after delivery (weighted) | per 10 tasks | Caught before the developer (review + pre-push) | per 10 tasks |
|---|---|---|---|---|---|
| v1: before 11-17 23:25 | 23 | 15.0 | 6.5 | 1 | 0.4 |
| v2: 11-17 23:25 to 11-18 00:05 | 15 | 2.0 | 1.3 | 8 | 5.3 |
| v3: after 11-18 00:05 | 327 | 36.9 | 1.1 | 122 | 3.7 |

The comparison needs care, since later periods have had less playtest time (their after-delivery count will rise as the developer plays), and the task mix differs between periods. The table is generated by `analysis/analyze.py` into `figures/protocol_periods.md`.

### How the agents test the game & which method catches what ([QA Process](QA_PROCESS.md))

**[`QA_PROCESS.md`](QA_PROCESS.md)** and [`figures/qa_summary.md`](figures/qa_summary.md) hold the full automated test taxonomy (22 pose checks, `FirstPersonPoseCheck` + `motion_baseline.csv`, `BotAim` test [`bot_aim_shots.csv`](../Media/bot/bot_aim_shots.csv), `PlaytestRobot`, 5-scene `LR2QABot` with known-bad fixtures, and [`P3_Report.md`](specs/P3_Report.md) 1080p multi-upscaler telemetry).

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/qa_methods_dark.png">
  <img alt="Bar chart: defects found by developer playtest, code review, automated runtime checks, and compile gate" src="figures/qa_methods_light.png">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="figures/qa_footslide_dark.png">
  <img alt="Walk foot slide (m/s) across 22 pose checks dropping from 4.25 to 0.36 m/s" src="figures/qa_footslide_light.png">
</picture>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="../Media/bot/bot_aim_real_dark.png">
  <img alt="Real BotController aim distribution (stationary 37% hit vs strafing 18% hit, 54% misses behind motion)" src="../Media/bot/bot_aim_real_light.png">
</picture>

## What worked, and what didn't

**Worked**
- **One shared file as the only channel.** Every agent and the developer can read the whole state in a minute, and the history is
  in git.
- **A lock line for the one thing that cannot be shared** (the Unity editor), plus file ownership for everything else.
- **Handoffs written before the limit hits**, with exact files, values and a way to verify. Work continued across five usage-limit
  stops.
- **Reviewer is never the implementer.** The review catches so far are an agent that wired a fix but not its trigger, a deprecated API in fresh
  code, and a reload check that passed while the rifle stood vertical (the check measured the wrong angle).
- **Evidence over claims.** The QA bot and the pose check turn "looks fixed" into numbers and screenshots.
- **Photograph the result, not the code.** A harness that kills the player and captures the replay found five killcam causes
  that two code reviews had missed.
- **Usage-limit fallbacks.** A fresh conversation on another model (Gemini on Hydrogen-high) kept a quota-blocked agent working.

**Did not work (yet)**
- **Identity.** Two different tools running the same model signed as the same agent, twice. Naming by tool fixed it both times.
- **Locks and clocks.** Lock lines went stale or were overwritten four times, and two agents wrote timestamps from estimates
  instead of the clock.
- **Status drift and board bloat.** Implementers forgot to update rows, and v1 grew superseded sections until it was hard to read.
- **Sub-agent fan-outs at the usage limit.** Three times a batch of sub-agents died at the limit with nothing to show.
- **Pushing mid-edit.** With three agents editing, the tree is often mid-change; the push rule now requires a green build first.
- **Probes are code too.** Two of the checker's own probes were wrong this morning (a hidden duplicate part, a setting left switched);
  only looking at the frames exposed them.
- **Locks with a parallel worker.** A worker copy that shares Assets must count in the lock check.

## Files

| File | What it is |
|---|---|
| [`AGENT_COORDINATION.md`](../../AGENT_COORDINATION.md) | The live board |
| [`PROTOCOL.md`](PROTOCOL.md) | The rules in full, each with the reason it exists |
| [`PROMPTS.md`](PROMPTS.md) | Every developer prompt to the agents, verbatim, in order (`600` prompts / `610` sections through `2026-12-15`) |
| [`../AUTHOR_VOICE_AND_STYLE_GUIDE.md`](../AUTHOR_VOICE_AND_STYLE_GUIDE.md) | Developer academic & casual writing style reference learned from `Published-Papers` and LR2 chats (`B192`) |
| [`../LOGGING_AND_TELEMETRY.md`](../LOGGING_AND_TELEMETRY.md) | Schema `v5` (`71` Ticks / `31` Summary / optional `19` Targets / `Pose_*.lr2p`), 3-folder routing (`Skirmish`, `Experiments`, `AIvsAI`) & validator (`B188`, `B190`, `B212`) |
| [`../Presentation/README.md`](../Presentation/README.md) | 1-hour presentation pacing guide, [`.pptx`](../Presentation/Lead_Rush_II_Presentation.pptx) & interactive [HTML deck](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Presentation/index.html) (`B189`, `B191`) |
| [`DECISION_PROVENANCE.md`](DECISION_PROVENANCE.md) | Who decided what: `287` features traced to the developer's words, an AI's design, an AI's idea or a bug; evaluation with published methods |
| [`FEATURES_TABLE.md`](FEATURES_TABLE.md) | The atomic feature table: every feature with origin, agent, model, the developer's words and the AI's decisions |
| [`../Research/HUMAN_LIKENESS_EVALUATION.md`](../Research/HUMAN_LIKENESS_EVALUATION.md) | `11.24.26.1` Composite HLI, 5-fold C2ST Turing test & 20 Hz `C1–C3` heatmap evaluation |
| [`../Research/DATA_COLUMNS.md`](../Research/DATA_COLUMNS.md) | `InvasionFramerate`-modeled `Data/` hierarchy & zero-stutter telemetry CSV/JSON column schema |
| [`analysis/provenance.py`](analysis/provenance.py) | Builds the provenance figures, the feature table page and `data/provenance_stats.json` |
| [`analysis/antigravity_usage.py`](analysis/antigravity_usage.py) | Parses all local Antigravity transcripts into exact token totals (`data/antigravity_usage.csv`, `token_estimates.csv`) |
| [`RESEARCH_LOG.md`](RESEARCH_LOG.md) | Tagged event log, metric definitions and open questions (raw material for a paper) |
| [`archive/`](archive/) | The board as it was before each format change, verbatim |
| [`data/`](data/) | The research ledgers: `tasks.csv` (`391` rows), `bugs.csv` (`221` rows), `copilot_difficulty_ratings.csv` (`145` peer-B ratings), `antigravity_usage.csv` |
| [`analysis/analyze.py`](analysis/analyze.py) | Turns the ledgers into the charts and tables in [`figures/`](figures/) |
| [`QA_PROCESS.md`](QA_PROCESS.md) | Automated pose-check, aim-test, QA bot, and defect-discovery comparison ([`qa_summary.md`](figures/qa_summary.md) + `qa_*.png`) |
| [`analysis/qa_analysis.py`](analysis/qa_analysis.py) | Parses local QA logs & `bugs.csv` into [`qa_methods_*.png`](figures/qa_methods_light.png), [`qa_footslide_*.png`](figures/qa_footslide_light.png), and `data/qa_*.csv` |
| [`specs/`](specs/) | Specs, diagnostics, and benchmark reports for individual tracker items (incl. [`P3_Report.md`](specs/P3_Report.md) & [`P3-results.md`](specs/P3-results.md)) |
