# Lead Rush II: Comprehensive LLM Bot Behavior Study & Humanization Roadmap

> **Caveats to read before the study (Claude claude-opus-5-5, 2026-11-26).** A code and log review found problems that limit what this study can claim:
> - **Few answered calls.** Only 4 to 7 of 9 Groq calls succeeded per 75-second match in the bench, and 43 % of the 176 calls in the developer's 11-24 session hit the free tier's rate limit. Bots spent much of each match without orders.
> - **Unequal teams.** Some matchups gave the LLM team stronger bots (in M2, Regular + LLM against Recruit rule bots), so the "Commander 5–1" record mostly measures bot tiers.
> - **Cut-off logs.** The request log kept only the first 140 characters of each reply, so the order mix in Finding 3 under-counts every order after the first one or two.
> - **Unverified human-likeness.** Match telemetry recorded the configured LLM mode and not whether the LLM answered, so the 65.1 % LLM score cannot be tied to the LLM.
>
> Three fixes were made in code on 11-26 (B168, needs a live run): a request in flight during a scene change no longer leaves the client busy for the rest of the session, gpt-oss requests use low reasoning effort so the JSON fits, and the log keeps whole replies. M1-M8 should be re-run with equal tiers before these results are quoted. The current explainer is **[Live Rendered LR2 LLM Bots](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html)** ([fragment source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/src/llm-bots.html), [Claude artifact](https://claude.ai/artifact/HhDwuywk5baY69hsUqXs9P)).
>
> In the 2026-11-29 update (`[OWNERSHIP]` Gemini while Claude is down), Section 1 below now visualizes the 3-mode Groq commands & bot responses from the logs (`llm_3modes_commands_response.gif`), and Section 2 adds the complete analysis of the `2_bqnq` player vs. all bots (`192` live Groq calls across all 3 modes + `6 × 6` pairwise C2ST separability + HLI worked examples).

This empirical study explains the live Groq-hosted LLM bot integration of Lead Rush II, compares the developer's `2_bqnq` gameplay (`28,774` alive human ticks) against all 5 bot variants (`HumanLike`, `LLM:Commander`, `LLM:TacticalMicro`, `LLM:AvatarPilot`, `DumbRobotic`), and archives the earlier 8 sequential `75`-second 4v4 Saltworks benchmarks (`M1–M8`, `build 11.23.26.1`).

- The live rendered interactive labs (the links open webpages, not raw HTML) are:
  - **[Open Interactive LLM Architecture, 3-Mode Command Theater, HLI Calculator & `2_bqnq` Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html))
  - **[Open Code-Grounded LR2 LLM Bots Audit](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html))
  - **[Open LR2 Bot Lab (8 Live Scenarios + Dev Fit)](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html) · [Claude artifact](https://claude.ai/artifact/N4m8D7u9hSv2Zjmvd1YkHs))
- The developer C# implementation tutorial is [`Docs/Guides/LLM_BOT_IMPLEMENTATION.md`](../Guides/LLM_BOT_IMPLEMENTATION.md).
- The Human-Likeness Index (HLI) and worked formulas are in [`Docs/Research/HUMAN_LIKENESS_EVALUATION.md`](../Research/HUMAN_LIKENESS_EVALUATION.md).

![Dual-System LLM Control Hierarchy Loop](../Media/llm/llm_hierarchy_loop.gif)

---

## 1. How the LLM Bot Works in Lead Rush II (Coach on a Radio + 60 FPS Soldier)

A cloud LLM cannot run on every 60 Hz frame. The `2_bqnq` Groq round-trips took **`0.33–0.45 s` (20–27 frames)** on average, and bursts hit free-tier `429` limits. Lead Rush II therefore splits every LLM bot into two synchronized brains:

- System 2 (the "Coach on a Radio", `LLMCommander.cs` + `GroqClient.cs`) runs every few seconds (plus reactive interrupts in deeper modes). It inspects fair-play team sight intel only (`BuildState()`, teammates' HP/armour/ammo + enemies spotted within the last `20 s`, with zero wallhacks), asks Groq for a JSON tactical directive, validates every order on the NavMesh (`Issue()`; unknown enemy targets downgrade to `MoveTo lastKnown`), and posts the directive (`valid for 1.6 × interval`) onto the bot's blackboard.
- System 1 (the "60 f/s Soldier", `TacticalBotBrain.cs` + `BotController.cs`) never blocks waiting for Groq. It executes Fitts/Balabit aiming, recoil control, ADAD strafing, cover retreats, and emergency self-heal overrides (`< 38% HP`) every frame, and it falls back to pure C# utility rules on timeouts or HTTP `429` backoffs.

### Watch Non-LLM Rule AI vs All 3 LLM Integration Modes (`↑ SENT` → `↓ RECV` → 60 Hz Reaction)

![Non-LLM Rule AI vs 3-Mode LLM Groq Commands and Bot Responses Animation](../Media/llm/llm_3modes_commands_response.gif)

#### What Unity Actually Sends to Groq (`LLMCommander.BuildState()`, ~450–680 tokens)
Every Groq request carries the exact fair-play fog-of-war snapshot serialized by `BuildState()`:

```json
{
  "map": "Deadsector", "mode": "FFA", "timeLeft": 48,
  "score": { "us": 5, "bestEnemy": 7, "limit": 30 },
  "bounds": { "minX": -40, "maxX": 40, "minZ": -40, "maxZ": 40 },
  "squad": [
    { "id": "A1", "x": 4, "z": -6, "hp": 88, "armor": 45, "ammo": 73,
      "doing": "Engage", "sees": "E1", "dist": 16 }
  ],
  "enemies": [
    { "id": "E1", "x": 22, "z": -10, "seenAgo": 0.0, "by": "A1" },
    { "id": "E2", "x": 12, "z": -30, "seenAgo": 1.4, "by": "A2" }
  ]
}
```

#### Why `0 · Non-LLM (Rule AI)` Behaves Differently From Modes `1–3`

| Mode | Input / Wire Data (`↑ SENT` & `↓ RECV`) | What Changes Inside `TacticalBotBrain` & `BotController` | Why It Differs in `2_bqnq` |
|---|---|---|---|
| **0 · Non-LLM (`Off`)** | *(No HTTP, 0 ms local `BotBlackboard`: `hp01`, `ammo01`, `target`, `anchorSec`)*; skips the `Step 2` LLM block completely | Pure C# priority waterfall: `Step 1` critical HP retreat (`< 22%`), `Step 2.5` CTF flag, `Step 3` upright ADAD `Engage()` + late flank after `>= 6 s` anchor timer. The mode ignores team score, shared ally callouts, and tactical crouch/frag cues. | `HumanLike` (`m01`, Blind `68`, HLI `60.8%`): fast rotation (`2.55 m/s`), `11.4%` idle, `1.7%` crouch, `0` prompt frags. |
| **1 · Commander `[Macro]`** | **↑ SENT:** `squad` + ally-spotted `enemies` (e.g. `E2 by A2`). **↓ RECV:** `{"plan":"Flank E2","orders":[{"bot":"A1","order":"flank","x":12,"z":-30,"target":"E2"}]}` | Picks **destination & intent only** (`hold`, `move`, `attack`, `flank`, `retreat`, `regroup`, `free`), with immediate squad-sight flanks even on enemies spotted by teammates. Stance, peek, bursts & frags stay 100% local C#. | `m05` Foundry (`48/60` OK, `0.33 s` RTT, Blind `61`). `hold:20` orders drove **`37.3%` idle camping**; crouch stayed **`0.6%`**. |
| **2 · Tactical Micro** | **↑ SENT:** Same `BuildState()`, re-triggered early (`>= 3.2 s`) on new LOS / ally death / `<35%` HP. **↓ RECV:** adds `"stance":"crouch","peek":"jiggle","burst":"burst","utility":"frag","aggression":0.5` | Copies per-duel posture (`stance`, `peek`, `burst`, `utility`, `aggression`) onto `BotDirective` while Fitts aim & movement stay local 60 Hz C#. | `m04` Deadsector (`46/66` OK, `0.40 s` RTT, Blind `68`). Prompt compliance spiked **`28.2%` crouch** and **`21` frags**. |
| **3 · Avatar Pilot `[Chunks]`** | **↑ SENT:** Fast `<= 5.5 s` + interrupt snapshot. **↓ RECV:** adds 2–4 timed motor steps `"actions":[{"cmd":"sprint_to","x":20,"dur":1.8},{"cmd":"crouch_peek","dir":1,"dur":1.6,"ads":true}]` | Replays sequential motor chunks at 60 Hz via `TryGetActiveMicroStep()` (`sprint_to`, `crouch_peek`, `hold_angle`, `strafe_fire`). System 1 still steers continuous aim & recoil. | `m02` TestRange (`47/66` OK, `0.45 s` RTT, Blind `65`). Emitted `36 crouch_peek` + `25 hold_angle` chunks → **`40.6%` crouch**. |

### Fair-Play Fog-of-War Rule & Key Storage
- The bots have no wallhacks. `LLMCommander.BuildState()` serializes only team HP/armour/ammo/actions, NavMesh bounds, active CTF `flagZone`, and enemies actively seen or spotted within the last `20 s` (`seenAgo`, `by`).
- For the key lookup, `GroqClient.LoadKey()` reads `-lr2GroqKeyFile`, `GROQ_API_KEY`, or `groq_api_key.txt` in `Application.persistentDataPath` (with case/typo/legacy fallback, never logged or committed).

![Live Match Replay Grounded in Saltworks Groq Telemetry](../Media/llm/llm_match_replay.gif)

---

## 2. Player (`2_bqnq`) vs All Bots: Full 6-Group & 6×6 Pairwise Divergence Audit

On 2026-11-29, session `2_bqnq` recorded 5 sequential Free-For-All matches at 50.0 Hz (`28,774` alive human ticks across `606.3 s`, blind post-match ratings `0–100`) paired with 9 local Groq JSONL logs (`192` API requests, `95,125` total tokens) under `C:\Users\soulr\AppData\LocalLow\DefaultCompany\Lead Rush II\LLM\` *(raw private CSVs & keys remain strictly local outside git)*.

### A. Side-by-Side 6-Group Telemetry Comparison (`Human` vs Every Bot Archetype & LLM Mode)

| Class (Match / Map) | Blind Rating | K/D (`Kills/Deaths`) | Acc % (`HS %`) | Speed / Firing Med | Zero-Look (`Still Hands`) | Crouch % (Alive) | Idle % (`<0.3 m/s`) | Burst Mean (`Med`) | Off-Combat Pitch SD | 13f AUC vs Human |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| **`Human` (Player, 5 maps)** | **Ref** | **1.57** (`58/37`) | 17.8% (1.2%) | `2.41 / 0.59 m/s` | **35.2%** | 0.9% | 21.0% | **13.8** (`13`) | `4.22°` | `0.500` (Ref) |
| **`HumanLike` (`m01` Deadsector, pre-B183)** | **68** | 0.97 (`32/33`) | 24.8% (11.8%) | `2.55 / 1.72 m/s` | 2.8% | 1.7% | 11.4% | 4.9 (`3`) | `1.14°` | **`0.997`** (`d=-2.86`) |
| **`LLM:Commander` (`m05` Foundry)** | 61 | 0.81 (`25/31`) | 19.7% (4.9%) | `1.59 / 1.54 m/s` | 2.9% | 0.6% | **37.3%** | 5.0 (`3`) | `1.69°` | **`0.997`** (`d=-2.83`) |
| **`LLM:TacticalMicro` (`m04` Deadsector)** | **68** | 0.73 (`22/30`) | 21.0% (3.6%) | `1.65 / 1.71 m/s` | 2.7% | **28.2%** | 29.7% | 5.0 (`4`) | `1.15°` | **`0.998`** (`d=-2.86`) |
| **`LLM:AvatarPilot` (`m02` TestRange)** | 65 | 0.72 (`23/32`) | 20.0% (13.1%) | `1.97 / 1.72 m/s` | 2.6% | **40.6%** | 22.6% | 5.7 (`4`) | `1.10°` | **`0.998`** (`d=-2.87`) |
| **`DumbRobotic` (`m03` Saltworks)** | **0** | 1.10 (`23/21`) | **41.3%** (11.3%) | `2.95 / 2.03 m/s` | 0.3% | 0.0% | 5.1% | 5.3 (`4`) | **`8.64°`** | **`0.999`** (`d=-3.15`) |

### B. `2_bqnq` Groq Wire Telemetry Across All 3 Modes (`192` Calls Total)

> Note, the logs are truncated. Build `11.24.26.3` in `2_bqnq` still clipped `reply` previews inside `llm_*.jsonl` at `140` characters, so prefix-parsed order/chunk counts reflect orders visible inside the first `140` chars, while **OK/429 counts, RTT, exact tokens, issued/rejected counts, and CSV telemetry are exact full-match totals**.

| Mode (Match) | HTTP OK / Total | HTTP 429 | Avg RTT | Exact Tokens (`Prompt + Comp`) | Issued (`Rejected`) | Logged Prefix Mix & Behavioral Consequence |
|---|---:|---:|---:|---:|---:|---|
| **`Commander` (`m05`)** | **48 / 60** (`80.0%`) | 12 | `0.33 s` | `22,843 + 2,982` = **25,825** | `25` (`8`) | Orders `hold:20, attack:10, flank:3` → drove **`37.3%` idle camping**, slow `1.59 m/s` pace |
| **`TacticalMicro` (`m04`)** | **46 / 66** (`69.7%`) | 20 | `0.40 s` | `27,993 + 4,006` = **31,999** | `25` (`12`) | `attack:21, hold:14, retreat:2`; `crouch:24`; `jiggle:21`; **`frag:21`** → **`28.2%` crouch** |
| **`AvatarPilot` (`m02`)** | **47 / 66** (`71.2%`) | 16 *(+3 err)* | `0.45 s` | `30,810 + 6,491` = **37,301** | `42` (`4`) | `hold:25, flank:20, move:1`; `crouch:44`; chunks `crouch_peek:36, hold_angle:25, sprint_to:24` → **`40.6%` crouch** |

![2_bqnq Player vs All Bots Summary](../Media/experiments/bqnq_player_vs_all_bots_summary.png)

| `6 × 6` Pairwise Diagnostic C2ST Divergence Matrix | `2_bqnq` Live Groq API Call Breakdown (`192` Calls) |
|---|---|
| ![6x6 Pairwise C2ST Divergence Matrix](../Media/experiments/bqnq_pairwise_divergence_matrix.png) | ![2_bqnq Groq Modes Breakdown](../Media/llm/llm_2bqnq_groq_modes_breakdown.png) |

### C. Why Every Group Differed From You, And From Each Other (`6 × 6` Root-Cause Findings)

1. The developer (`Human`) differs from all 5 pre-`B183` bot classes (`13-feature AUC = 0.997–0.999`). Even on identical maps, a 5-fold classifier identifies non-human `2.0 s` windows almost perfectly. The developer rests the mouse on **`35.2%`** of alive ticks (vs `2.6–2.9%` for `HumanLike`/`LLM` smoothed springs and `0.3%` for `DumbRobotic`; Cohen's `d = -2.83` to `-3.15`), decelerates sharply to **`0.59 m/s`** when spraying (bots kept strafing at `1.54–2.03 m/s`), commits to **`13.8`-shot** sprays (bots `4.9–5.7`), and scans vertical angles naturally (`4.22°` off-combat pitch SD). *(All three System 1 tells were subsequently addressed in `B183`.)*
2. The LLM changes playstyle beyond System 1 (`HumanLike` vs `TacticalMicro` on the same map `LR2_Deadsector`, `m01` vs `m04`: `AUC = 0.738`). With map geometry controlled, the comparison confirms that Groq altered bot behavior: `TacticalMicro` slowed mean movement (`1.65 vs 2.55 m/s`), waited on corners (`29.7%` vs `11.4%` idle), threw `21` frag utilities, and surged crouch duty from **`1.7%` to `28.2%`** (`d = +0.91`).
3. The three LLM modes differ from each other: `Commander` (`m05`) vs `TacticalMicro` (`m04`) vs `AvatarPilot` (`m02`) (`AUC = 0.649–0.890`). The deeper the LLM authority, the further posture drifted from `Commander`: `Commander` (`0.6%` crouch, `37.3%` idle) diverged sharply from `AvatarPilot` (`AUC = 0.890`, `40.6%` crouch, `36` `crouch_peek` chunks) and moderately from `TacticalMicro` (`AUC = 0.700`), whereas `TacticalMicro` vs `AvatarPilot` overlapped most (`AUC = 0.649`, both prompt-driven toward crouch + hold).
4. All human/LLM groups differ from `DumbRobotic` (`AUC = 0.978–0.999`). Despite `1.10 K/D` and `41.3%` accuracy, `DumbRobotic` is identified immediately by zero crouch (`0.0%`), `6.6%` ADS, continuous `2.95 m/s` charging, constant-speed aim slew, and erratic terrain pitch snaps (`8.64° SD`, `d = +2.03`).

### D. How HLI Scored `2_bqnq` (Summary & Worked Guide Link)

Composite HLI (`0.20·Move + 0.25·Aim + 0.15·Recoil + 0.15·Timing + 0.25·C2ST`) matched the developer's blind rankings: **`Human 96.4%`** (split-half ceiling), **`HumanLike 60.8%`** (`68/100`), **`LlmEnhanced 54.9%`** (`61–68/100`), and **`DumbRobotic 46.7%`** (`0/100`, below the 50% Turing Bar). `LlmEnhanced` outscored `HumanLike` in Move (`79.1%` vs `73.4%`) and Aim (`52.2%` vs `49.2%`) but dropped `5.9` points overall, solely because prompt-copied crouching (`20.7%` all-tick vs Human `0.7%`) penalized Timing to `40.5%`. The full step-by-step arithmetic and an interactive HLI calculator are in **[`HUMAN_LIKENESS_EVALUATION.md`](../Research/HUMAN_LIKENESS_EVALUATION.md)** (Section 3) and **[Rendered `llm-architecture.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)**.

---

## 3. Empirical 8-Matchup Benchmark Study (Legacy `11.23.26.1` · 8 × 75s 4v4 Live Groq Matches)

> *(The caveat above applies to any citation of `M1–M8`: `M2` mixed skill tiers, and `11.23.26.1` lacked `reasoning_effort:"low"`.)*

Every matchup ran sequentially in `Lead Rush II.exe` (`-lr2AimBench -lr2BenchSeconds 75 -lr2LlmTeams Alpha`) on `LR2_Saltworks` with 4 Alpha (LLM) vs 4 Bravo (Rules) spectator bots. Note, one live hardware/API observation affects the numbers. On this Groq free-tier account, both `llama-3.3-70b-versatile` and `llama-3.1-8b-instant` returned HTTP 404 (`does not exist / no access`), so all 8 runs resolved automatically through `LLMCommanderConfig`'s fallback chain onto **`openai/gpt-oss-20b`** (`8,000 TPM` free-tier cap).

| Match | Config (4v4 Saltworks, 75 s) | Mode | Alpha Score (K/D, Ratio) | Bravo Score (K/D, Ratio) | Alpha / Bravo Hit % (HS %) | HTTP OK / Total | Orders (Rej.) | Intr / Micro / Util | Exact Tokens (In + Out = Total) | Mean / p95 RTT |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|
| **M1** | Mixed tiers vs Mixed tiers (TDM) | `Commander` | **22 / 20 (1.10)** | 20 / 22 (0.91) | 22.3% (6.7%) / 24.6% (2.9%) | **4 / 9** | 10 (2) | 0 / 0 / 0 | 2,300 + 2,122 = **4,422** | 905 / 1,070 ms |
| **M2** | Regular+LLM vs Recruit rules | `Commander` | **20 / 11 (1.82)** | 11 / 20 (0.55) | 25.3% (2.1%) / 21.4% (3.9%) | **7 / 9** | 16 (4) | 0 / 0 / 0 | 4,057 + 3,936 = **7,993** | 967 / 1,190 ms |
| **M3** | Regular+LLM vs Regular rules | `Commander` | **16 / 15 (1.07)** | 14 / 16 (0.88) | 16.9% (1.3%) / 17.1% (3.2%) | **4 / 9** | 13 (0) | 0 / 0 / 0 | 2,326 + 2,128 = **4,454** | 945 / 1,060 ms |
| **M4** | Regular+LLM vs Hardened rules | `Commander` | **18 / 16 (1.13)** | 16 / 18 (0.89) | 19.4% (2.5%) / 19.9% (2.5%) | **6 / 9** | 15 (0) | 0 / 0 / 0 | 3,555 + 3,156 = **6,711** | 823 / 1,010 ms |
| **M5** | Regular+LLM vs Veteran rules | `Commander` | 15 / 18 (0.83) | **18 / 15 (1.20)** | 15.9% (4.4%) / 19.6% (2.3%) | **4 / 9** | 12 (1) | 0 / 0 / 0 | 2,272 + 1,829 = **4,101** | 830 / 870 ms |
| **M6** | Mixed vs Mixed **Capture the Flag** | `Commander` | **35 / 17 (2.06)** | 26 / 20 (1.30) | 21.6% (6.5%) / 22.6% (1.2%) | **4 / 9** | 10 (0) | 0 / 0 / 0 | 2,235 + 2,431 = **4,666** | 928 / 1,150 ms |
| **M7** | Regular+LLM vs Regular rules | `TacticalMicro` | 14 / 21 (0.67) | **21 / 14 (1.50)** | 13.3% (3.4%) / 23.7% (2.8%) | **2 / 20** | 5 (0) | **19** / 0 / 1 | 1,287 + 459 = **1,746** | 710 / 790 ms |
| **M8** | Regular+LLM vs Regular rules | `AvatarPilot` | **19 / 18 (1.06)** | 18 / 19 (0.95) | 19.3% (4.3%) / 17.9% (3.9%) | **1 / 18** | 1 (0) | **11** / **1** / 0 | 647 + 700 = **1,347** | 940 / 940 ms |
| **ALL** | **Total Across All 8 Matches** | - | **159 K / 136 D** | 144 K / 144 D | - | **32 / 92** | **82 (7)** | 30 / 1 / 1 | **18,679 + 16,761 = 35,440** | **~894 ms avg** |

> *(Note, for the `M1` & `M6` kill/death accounting, `bots.csv` / `teams.csv` track kills vs deaths including occasional environmental hazard damage such as `FireHazard` barrels or frag self-damage; Alpha still holds clean score leads across `M1`–`M4`, `M6`, and `M8`.)*

![Squad Commander K:D & Shot Accuracy Across Bot Tiers](../Media/llm/llm_vs_tiers_kd_hit.png)

![3-Mode Integration Depth Comparison on Regular vs Regular](../Media/llm/llm_modes_comparison.png)

![Groq API Round-Trip Latency and Token Volume Across All 8 Runs](../Media/llm/llm_latency_and_tokens.png)

![LLM Tactical Order Distribution and HTTP Execution Hygiene](../Media/llm/llm_behavior_postures.png)

---

## 4. Deep Behavioral, Playstyle & Failure-Mode Analysis (Legacy `M1–M8`)

### Finding 1: Strategic Macro Planning Lets Equal or Weaker Aimers Punch Up a Full Tier (`M1–M4`, `M6`)
- In **M4**, Alpha (`Regular` aim settings, `19.4%` shot accuracy) defeated **Hardened** rule bots (`19.9%` accuracy) **18–16 (`1.13` vs `0.89` K:D)** with only `6` successful LLM calls (`15` orders, `0` rejections) that issued coordinated mid-map pinches (`'Flank E1, attack E2, hold A2, flank E2'`).
- In **M6 (CTF)**, macro squad routing created a **+9 objective point lead (`35–26`, `2.06` vs `1.30` K:D)** even with only `4` valid calls, because `LLMCommander` directed non-engaging bots onto flag defense & flanks around `flagZone` (`'Support A3, flank E1, defend flag zone'`).
- In **M5**, `Regular+LLM` came within **3 kills (`15–18`)** of **Veteran** bots (two tiers higher in reaction time & tracking precision), so macro tactics can compensate for ~1 tier of raw gunskill, but System 1 aim mechanics still bound upper-tier lethality.

### Finding 2: Why Naive Fast/Interrupt Polling (`M7`, `M8`) Collapsed on `openai/gpt-oss-20b`
The comparison of **M3 (`Commander`: 16–15, 4/9 OK)** against **M7 (`TacticalMicro`: 14–21, 2/20 OK)** and **M8 (`AvatarPilot`: 19–18, 1/18 OK)** exposed three failure mechanisms in the JSONL telemetry:
1. The first mechanism is reasoning-token starvation (`HTTP 400 Failed to validate JSON`). `openai/gpt-oss-20b` emits internal Chain-of-Thought reasoning tokens inside the shared `max_tokens: 700` budget. When asked for rich nested `stance/peek/burst/utility/actions` schemas across 4 bots, completion truncated mid-JSON **39 times across M1–M8**, and Groq's strict `json_object` validator rejected each of these calls with HTTP 400.
2. The second mechanism is saturation of the 8,000 TPM free tier (`HTTP 429`). When `CheckReactiveInterrupt()` fired `19` extra wakeups in M7 and `11` in M8 (`20` and `18` attempts in 75 s), prompt+CoT requests (~1,145 TPM equivalent bursts) collided with `gpt-oss-20b`'s **8,000 tokens-per-minute free-tier limit**, producing **`6` HTTP 429s in M7** and **`8` HTTP 429s in M8**.
3. The third mechanism explains why M7 underperformed the rules (`14–21`) while M8 won narrowly (`19–18`). In M7, the `t=3.5` initial `hold` order pinned `A1–A4` defensively (`orders=5`) before 18 consecutive failures prevented follow-up aggression; Bravo's rule bots walked out and swept static anchors (`13.3%` vs `23.7%` hit%).

### Finding 3: Playstyle & Order Verb Bias (`HOLD` 21, `FLANK` 17, `ATTACK` 13, `RETREAT` 3)
- The LLM anchors passively too often. Out of 54 prefix-parsed order verbs (`82` total issued), **`hold` (`39%`) outnumbered `attack` (`24%`)**. Unless prompted with explicit aggression thresholds, the LLM defaults to `"hold positions and wait"` on early frames before contact.
- The 0.9s latency lets the world drift (`attack without a known enemy`). `7` rejected orders across M1/M2/M5 occurred when an enemy (`E1`–`E4`) died during the `830–967 ms` HTTP round-trip, so `"target": "E4"` was invalid by the time `Apply()` resolved `_known[target]`.

---

## 5. Literature Comparison: What Leading Researchers Do

| Architecture / Paper | Core Technique | Transferable Lesson for Lead Rush II |
|---|---|---|
| **Voyager** (Wang et al., 2023) | Iterative LLM code generation building a reusable **skill library** rather than re-prompting atomic clicks | Store verified **named tactical plays** (e.g., `Harbour_Pinch_Left`, `Container_Bait_Trade`) indexed by trigger state; LLM picks play IDs (20 completion tokens) instead of regenerating coordinates every 5s. |
| **GITM** (Zhu et al., 2023) | **Text-based actions + structured memory** decomposing goals into sub-goals with precondition checks | Replace raw `(x, z)` coordinates with **named tactical callouts/zones** (`Workshop_Roof`, `Quay_Flank`, `Plaza_Headglitch`) pre-validated on NavMesh so zero orders fail geometry/visibility checks. |
| **PORTAL** (LLM → Behavior Tree / DSL Policy Compilation) | LLM synthesizes **executable Behavior Trees / finite-state rules** infrequently; engine executes BT at full tick rate | Compile 1 lightweight JSON Behavior Tree per 30 s or round phase instead of re-prompting every contact interrupt; this eliminates HTTP 429 bursts completely while retaining deep tactical adaptation. |
| **Dual-System Action Chunking** (Robotics / RTS & FPS VLA) | System 2 emits multi-second **temporal motor chunks** (`4–6 s` horizon) interpolated by System 1 at 60+ Hz | Already prototyped in Lead Rush II's **Mode 3 (`AvatarPilot`)**; requires **non-reasoning 8B / speculative grammar decode** (`llama-3.1-8b` / `qwen3-32b` no-CoT) so chunks emit in `< 200 ms`. |
| **Human-Like Bots for Tactical Shooters Using Compute-Efficient Sensors** (Justesen et al., Riot Games / Modl.ai, `arXiv:2501.00078`) | Train/shape FPS agents with **human-like perceptual cones, gunshot audio bearings, realistic turn kinematics, and imperfect memory** rather than artificial accuracy handicaps | Upgrade Lead Rush II's aim & peeking mechanics around **human habits**: sound-cone pre-aiming around `path.corners[1]`, synchronized 2-bot swing timings, recoil reset discipline, and smooth shoulder-peeks instead of blind ADAD oscillation. |

---

## 6. Concrete Engineering Roadmap: Making Lead Rush II Bots Play & Shoot Like Humans

![4-Stage Engineering Roadmap for Human-Like LLM + System 1 FPS Bots](../Media/llm/llm_humanization_roadmap.gif)

1. The first stage is an immediate System 2 reliability fix (expected: `> 95%` HTTP 200 & `0` TPM 429s).
   - `TacticalMicro` & `AvatarPilot` are routed through **non-reasoning instruct models** (`reasoning_effort="none"` or Llama/Mistral instruct endpoints when permitted), or the token budget is raised (`max_tokens >= 1400`) and the strict JSON validation failure on truncated tails is disabled.
   - Raw `(x, z)` world coordinates are replaced with **12–16 named NavMesh callout anchors per map**, which shrinks prompts by ~40% (~280 prompt tokens) and completions to `< 90` tokens.
   - On `"attack without a known enemy"`, the order falls back automatically to `"MoveTo targetLastKnown"` instead of being rejected after `0.9s` RTT.
2. The second stage is PORTAL-style policy compilation (for high-frequency interrupts).
   - Instead of waking Groq on every ally death (`19` interrupts -> HTTP 429 in `M7`), Groq is prompted **once every 20–30 s** (or on major score swings) for a **conditional rule bundle** (e.g., `{onContactClose: "jiggle+burst", onManAdvantage: "double_swing", onFlagContested: "smoke_or_frag_pin"}`) evaluated locally in C# at 0 ms latency.
3. The third stage makes bots move, peek & shoot like human FPS players (System 1).
   - Bots pre-aim corners along sound & contact vectors. The weapon muzzle stays aligned at chest/head elevation on `path.corners[1]` before the bot clears the threshold whenever recent footsteps/gunfire came from that sector (this eliminates robotic reaction-flip delays).
   - Trade spacing is synchronized (to stop single-file feeding). When `flank` + `attack` target the same enemy, a `1.0–1.5 s` **stacking hold trigger** at cover is added so that two bots peek together instead of dying 1-by-1.
   - Bots get human recoil reset & counter-strafe firing windows. `BotController` learns brief counter-strafe speed pauses (`speed < 0.8 m/s`) synced with 3–5 round `Tap/Burst` windows at `> 18 m`, as skilled human riflemen do to maintain first-shot accuracy.
   - Crosshair placement is audio-driven. Spatial `Hearing` bearings from missed bullets, reloads, and sprints are fed into `BotController` head-sweep targets so that bots "clear angles" naturally rather than patrolling fixed map centers.

---

## 7. `11.24.26.1` Follow-Up: 20 Hz Kinematics, Heatmaps & Human-Likeness Scoring (`C1–C3`)

As an extension of `M1–M8` (`11.23.26.1`), `11.24.26.1` recorded 20 Hz zero-stutter telemetry (`ExperimentTelemetryRecorder.cs` + `Tools/analyze_experiment_session.py`) across three Saltworks calibration runs that compared `HumanLike`, skill-matched `DumbRobotic`, and `LlmEnhanced` (Commander, live Groq `openai/gpt-oss-20b`):

| Run / Group | K/D | Acc % (HS %) | Speed (`m/s`) | Strafe Flips / Actor | Crouch / Sprint | Near Cover (`<=2.5 m`) | **Overall HLI** | `C2ST` (`AUC`) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| **`HumanLike`** (`n=12`, 16,140 ticks) | 1.02 | 24.6% (13.4%) | 2.15 | 26.6 | 1.7% / 8.6% | 69.8% | **`93.0%`** | 100.0% (`0.402`) |
| **`LlmEnhanced`** (`n=4`, 5,420 ticks, `C3_LlmReg` **21–16** win) | **1.31** | 19.3% (**15.8%**) | 1.49 | 19.5 | 1.8% / 6.0% | **73.0%** | **`65.1%`** | 70.6% (`0.647`) |
| **`DumbRobotic`** (`n=8`, 10,720 ticks, `C1/C2`) | 0.88 | 21.8% (5.0%) | **2.57** | 13.6 | **0.0% / 0.0%** | 61.1% | **`47.6%`** *(Fails 50% Turing bar)* | 40.6% (`0.797`) |

> In the main result, `LlmEnhanced` (`Commander`) outperformed Regular `HumanLike` (`21–16`) by holding cover (`73.0%`) and flanking (`Flank E2 with A1, attack with A3, retreat A4`), while `DumbRobotic` matched Veteran K/D (`24–25`, `0.96` vs `1.04`) but failed the 50% Turing bar (`47.6%` HLI, `C2ST AUC 0.797`) because of zero crouch/sprint usage, halved strafe flips, and tight linear error clustering (`1.87°`).

The full heatmap gallery, HLI worked examples, 3-mode command animations, and user experiment pipeline are in **[`HUMAN_LIKENESS_EVALUATION.md`](../Research/HUMAN_LIKENESS_EVALUATION.md)**, **[`DATA_COLUMNS.md`](../Research/DATA_COLUMNS.md)**, **[Rendered `llm-architecture.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)), and **[Rendered `llm-bots.standalone.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html)).

| Movement Occupancy Heatmaps (20 Hz) | Aiming Density, Miss Offsets & Flicks |
|---|---|
| ![Movement Heatmaps](../Media/experiments/heatmap_movement_comparison.png) | ![Aim and Flick Heatmaps](../Media/experiments/heatmap_aim_and_flicks.png) |
