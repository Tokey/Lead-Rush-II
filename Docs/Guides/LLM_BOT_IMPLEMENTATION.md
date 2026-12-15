# How the LLM Bot Was Implemented: Lead Rush II Architecture Guide

> The interactive rendered companions (for viewing in a browser) are **[Live LLM Architecture, 3-Mode Command Theater, HLI Calculator & `2_bqnq` Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)) · **[Live LR2 LLM Bots Audit](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html)). The full empirical comparison is in [`LLM_BOT_STUDY.md`](../AI_Collaboration/LLM_BOT_STUDY.md).

This tutorial describes every C# layer that connects the Groq Chat Completions API to the Lead Rush II utility AI, combat micro-behaviors, 60 Hz locomotion/aim controller, Settings UI, and repeatable Windows benchmark harness.

```mermaid
flowchart TB
    subgraph UI["Settings & Launch Overrides"]
        S["LR2Settings (LR2.v1.LlmMode / Teams / Interval / Model)"]
        UI["SettingsPanel + LR2UIBuilder (Tab 0: GAMEPLAY)"]
        CLI["CLI Flags (-lr2LlmMode, -lr2LlmTeams, -lr2LlmInterval)"]
        S --> CFG
        UI --> S
        CLI --> CFG["LLMCommanderConfig"]
    end

    subgraph System2["System 2 - Asynchronous Groq Loop (3-60 s + Interrupts)"]
        HOST["LLMCommanderHost (RuntimeInitializeOnLoadMethod)"]
        CMD["LLMCommander.Loop() + BuildState()"]
        GC["GroqClient.Chat() (UnityWebRequest + Key Fallback)"]
        JSON["Order / Micro / Action-Chunk Parser"]
        HOST --> CMD --> GC --> JSON
    end

    subgraph System1["System 1 - 60 Hz Deterministic Engine"]
        BR["TacticalBotBrain.Think() (Step 3 Directive & Interrupts)"]
        BC["BotController (NavMeshAgent + TryGetActiveMicroStep)"]
        KIN["Kinemation FPSAnimator + GenericBoneMirror"]
        JSON -->|"BotDirective + microQueue"| BR --> BC --> KIN
        BC -.->|"BotBlackboard snapshots"| CMD
    end
```

### What Unity Sends to Groq, What Comes Back & How Non-LLM Differs (`2_bqnq`)

![Non-LLM Rule AI vs 3-Mode LLM Groq Commands and Bot Responses Animation](../Media/llm/llm_3modes_commands_response.gif)

- For `↑ SENT` (`LLMCommander.BuildState()`), every call sends a compact fair-play snapshot (`~450–680` tokens): `{"map":"Deadsector","score":{"us":5,"bestEnemy":7,"limit":30},"timeLeft":48,"squad":[{"id":"A1","x":4,"z":-6,"hp":88,"ammo":73,"doing":"Engage","sees":"E1"}],"enemies":[{"id":"E1","x":22,"z":-10,"seenAgo":0.0,"by":"A1"},{"id":"E2","x":12,"z":-30,"seenAgo":1.4,"by":"A2"}]}`.
- Mode 0 · Non-LLM (`LlmIntegrationMode.Off`) diverges because it never calls Groq (`0 ms` local `BotBlackboard`). `TacticalBotBrain.Think()` skips Step 2 directives completely, only flanks after a local `>= 6 s` anchor stall, ignores ally-only callouts/team score, and fights mostly upright (`1.7%` crouch, `0` prompt frags in `m01`).
1. In **`1 · Commander [Macro]`**, `↓ RECV` returns only macro navigation intent (`{"plan":"Flank E2","orders":[{"bot":"A1","order":"flank","x":12,"z":-30,"target":"E2"}]}`). The intent triggers immediate squad-sight flanks while aiming, stance (`0.6%` crouch in `m05`), peeks, and bursts stay 100% local C#.
2. In **`2 · Tactical Micro`**, `↑ SENT` fires early on new-LOS / ally-death / low-HP interrupts (`>= 3.2 s`), and `↓ RECV` adds per-duel combat styling (`"stance":"crouch","peek":"jiggle","burst":"burst","utility":"frag"`), which triggered `21` frags and `28.2%` crouch in `m04`.
3. In **`3 · Avatar Pilot [Chunks]`**, `↓ RECV` adds timed `actions` arrays (`sprint_to` → `crouch_peek` / `hold_angle`), sequenced frame-by-frame via `TryGetActiveMicroStep()` while `BotController` continues continuous aim tracking and recoil control (`40.6%` crouch in `m02`).

---

## 1. Key Security & Non-Blocking Transport (`GroqClient.cs`)

`Assets/LR2/Runtime/AI/LLM/GroqClient.cs` handles key resolution, rate-limit backoff, and HTTP transport using Unity's `UnityWebRequest`:

1. The key lookup covers several locations (`GroqClient.LoadKey`).
   - The client never hardcodes or logs keys, and the key file is excluded from git via `.gitignore`.
   - The resolution order is:
     1. `GROQ_API_KEY` process environment variable
     2. `-lr2GroqKeyFile <path>` CLI argument
     3. `Application.persistentDataPath/groq_api_key.txt` (plus `groq_api_key..txt` and sibling `LeadRush 2` / `Lead Rush II` folder fallbacks so existing user keys keep working across the Lead Rush II rename)
2. A global guard limits concurrency and rate (`CanSendNow`).
   - The guard serializes requests (`Busy` flag) with `MinGapSeconds` (`2.5f` s minimum spacing) so that multi-team LLM matches never fire simultaneous bursts.
   - The guard parses HTTP `429` `retry-after` headers into `_blockedUntil` (`Mathf.Clamp(ra, 2f, 120f)`), and backs off `6f` s on `5xx` or transport failures.
3. The request is structured JSON (`GroqClient.Chat`).
   - The client posts to `https://api.groq.com/openai/v1/chat/completions` with `response_format: {"type":"json_object"}` (when `jsonMode == true`), `max_tokens: 700`, `temperature: 0.4`, and `req.timeout = 15`.
   - The client captures exact server telemetry on every call (`status`, `seconds`, `promptTokens`, `completionTokens`, `x-ratelimit-remaining-requests`, `x-ratelimit-remaining-tokens`, and `modelRejected` on HTTP 400/404 model rejections).

---

## 2. Three Selectable LLM Integration Depths (`BotTypes.cs`, `LLMCommander.cs`, `LR2Settings.cs`)

Lead Rush II does not force one fixed prompt cadence and exposes four modes (`LlmIntegrationMode`: `Off = 0`, `Commander = 1`, `TacticalMicro = 2`, `AvatarPilot = 3`):

| Mode | C# Enum | Typical Cadence | Model Chain Priority | What the LLM Controls | What System 1 Controls (60 Hz) |
|---|---|---|---|---|---|
| **0 · Off** | `LlmIntegrationMode.Off` | - | - | None (pure C# utility rules + Fitts/Balabit human motor kinematics) | Everything |
| **1 · Commander** | `LlmIntegrationMode.Commander` | `6–20 s` (default `8 s` CLI and UI; discrete UI options `5, 8, 12, 18 s`) | `DefaultModels` (`openai/gpt-oss-20b` → `llama-3.1-8b-instant` → `llama-3.3-70b-versatile`) | Squad `plan` + macro `order` (`hold`, `move`, `attack`, `flank`, `retreat`, `regroup`, `free`) + `(x, z)` + `target` | Stance, peek style, burst fire, frag/reload utility, strafing, aiming, cover |
| **2 · Tactical Micro** | `LlmIntegrationMode.TacticalMicro` | `<= 8 s` + reactive interrupts (`>= 3.2 s` cooldown) | `DefaultModels` | Macro orders **plus** per-bot combat posture: `stance` (`stand\|crouch\|prone`), `peek` (`hold\|jiggle\|wideswing`), `burst` (`tap\|burst\|fullauto`), `utility` (`frag\|reload\|holdfire`), `aggression` (`-1..+1`) | Pathing, reactive emergency overrides, continuous ADS/aim tracking, shooting |
| **3 · Avatar Pilot** | `LlmIntegrationMode.AvatarPilot` | `<= 5.5 s` + reactive interrupts (`>= 3.2 s` cooldown) | `FastPilotModels` (`llama-3.1-8b-instant` first for sub-250 ms RTT) | Macro orders + micro posture **plus** 2–4 timed 60 Hz motor **Action Chunks** (`sprint_to`, `strafe_fire`, `crouch_peek`, `hold_angle`, `throw_frag`, `fallback_reload`, `prone_ambush`) with `dir`, `dur` (`0.5–4.5 s`), and `ads` | Real-time execution of active chunk + continuous Fitts/minimum-jerk aiming & recoil pull-down |

### Fair-Play State Serialization (`LLMCommander.BuildState`)
`BuildState()` builds a compact JSON snapshot (~450–680 prompt tokens) containing:
- Map name, mode, team score vs highest enemy score, match time remaining, NavMesh triangulation bounds, and active CTF `flagZone` `(x, z)` when playing Objective modes.
- Per-ally snapshot (`id`, `x`, `z`, `hp`, `armor`, `ammo` %, current `doing` goal, active `order`, visible target + distance; human players carry `"player":true` and are ignored as order targets).
- The fair-play enemy fog-of-war, in which enemies are included only if at least one ally currently sees them (`bb.targetVisible`) or saw them within `20 s` (`bb.TimeSinceSeen < 20f`). The snapshot records their last-known `(x, z)`, `seenAgo`, and spotter `by` ID. No omniscient wallhack coordinates are ever sent.

### Reactive Event Interrupts (`LLMCommander.CheckReactiveInterrupt`)
In `TacticalMicro` and `AvatarPilot` modes, the polling loop does not stay idle until the fixed interval timer expires. The loop checks every `0.25 s` (after a `3.2 s` minimum cooldown and `GroqClient.CanSendNow` check) and wakes early if:
1. An ally was eliminated since the last prompt (`alive < _lastAliveAllies`), OR
2. New hostile line-of-sight contacts appeared (`vis > _lastVisibleContacts`), OR
3. Any squadmate dropped into critical danger under fire (`health01 < 0.35f && underFire`).

---

## 3. Bridging Orders into Utility AI & 60 Hz Motor Execution (`TacticalBotBrain.cs` & `BotController.cs`)

### Directive Data Contract (`BotTypes.cs`)
Every parsed order populates a `BotDirective` struct containing:
- `order` (`BotOrder`), `position`, `target`, `duration` (`Interval * 1.6f`), `rationale`
- Micro overrides (`BotStanceOrder`, `BotPeekStyle`, `BotBurstStyle`, `BotUtilityAction`, `aggression`)
- `microQueue` (`BotMicroAction[]` of up to 4 sequenced chunks, each with `BotMicroActionKind`, `targetPos`, `strafeDir`, `duration`, `ads`, stepped via `BotController`'s `_microIdx`, `_microStepUntil`, and `_microStepActionFired`).

### Utility Precedence & Interrupt Safety (`TacticalBotBrain.Think`)
Bots never freeze waiting on HTTP responses:
1. Survival (critical HP flee / medical retreat) still outranks stale macro move orders.
2. In the urgent CTF contest (`Step 2.5`), an uncontested enemy flag capture inside 35 m takes priority.
3. The LLM directive stage (`Step 3` in `TacticalBotBrain.Think`) follows.
   - When `bb.hasDirective && now < bb.directiveUntil && bb.directive.order != BotOrder.FreeRoam`, `Think()` propagates the LLM's `stance`, `peek`, `burst`, `utility`, and `aggression` onto `BotIntent`, advances timed `microQueue` movement when active, or yields smoothly into live `Engage()` if a close threat `< 14 m` opens fire.
4. On emergency expiry, when `Time.time >= bb.directiveUntil` (if Groq stalls or drops), bots revert to pure `TacticalBotBrain` C# utility rules on the next tick.

### Action-Chunk Motor Step (`BotController.TryGetActiveMicroStep`)
Inside `BotController.Update()`, before building the per-frame `SoldierInput`:
- **`BotController.ApplyMovement` & combat firing control** translate `BotIntent` LLM posture fields into physical locomotion & weapon flags:
  - `BotStanceOrder` forces crouch/prone states without overriding emergency obstacle hops.
  - `BotPeekStyle` overrides combat strafe reversal cadence (`Jiggle` reverses briskly, `WideSwing` commits longer lateral pushes, `HoldAngle` locks steady aim).
  - `BotBurstStyle` adjusts burst length & trigger reset cadence (`Tap` controlled shots at range, `Burst`, `FullAuto` close suppression).
  - `BotUtilityAction` triggers one-shot `ThrowFrag`, `SafeReload`, or stealth `HoldFire` trigger discipline.
- **`TryGetActiveMicroStep(now, out step)`** sequences steps from `Blackboard.directive.microQueue` at full frame rate (`SprintTo`, `StrafeFire`, `CrouchPeek`, `HoldAngle`, `ThrowFrag`, `FallBackReload`, `ProneAmbush`) while `BotController`'s human Fitts/Balabit minimum-jerk aiming (`HumanPause` / saccades) and Harris-Wolpert noise model continue handling physical mouse deltas, recoil pull-down, and lagged velocity lead at 60+ Hz.

---

## 4. In-Game Settings & Headless/Windowed Bench Automation

### Player-Facing Settings (`LR2Settings.cs`, `SettingsPanel.cs`, `LR2UIBuilder.cs`)
Under **SETTINGS → GAMEPLAY**, players can configure LLM squads live without CLI flags:
- **LLM INTEGRATION** offers `OFF` / `COMMANDER [MACRO]` / `TACTICAL MICRO` / `AVATAR PILOT [CHUNKS]`.
- **LLM TEAMS** offers `NONE` / `ALPHA [BLUE]` / `BRAVO [RED]` / `BOTH [ALPHA+BRAVO]`.
- **LLM TICK INTERVAL** is a 4-step selector (`5 s`, `8 s`, `12 s`, `18 s`; default `8 s`).
- A Live Key & Architecture Hint label confirms the active mode, tick budget, and Groq key readiness.

### Automated AI-vs-AI Bench & Telemetry CLI (`MediaDirector.cs`)
Matchups are benchmarked reproducibly (`Docs/AI_Collaboration/LLM_BOT_STUDY.md`, `Docs/Research/HUMAN_LIKENESS_EVALUATION.md`) by launching the standalone executable with:

```powershell
"H:\Unity Projects\Builds\Lead Rush II\Lead Rush II.exe" `
  -screen-fullscreen 0 -screen-width 1120 -screen-height 630 `
  -lr2AimBench -lr2BenchSeconds 75 -lr2BenchMode TDM `
  -lr2BenchArchetypes Alpha=LlmEnhanced,Bravo=HumanLike `
  -lr2LlmTeams Alpha -lr2LlmMode Commander `
  -lr2AlphaDiff 1 -lr2BravoDiff 1 `
  -lr2TelemetryOut "Logs\LR2_Experiments\cal_session\match_03_llm_reg" -lr2QuitOnDone `
  -lr2OutDir "Logs\LR2_Experiments\cal_llm_reg"
```

- Four bot archetypes are selectable (`BotArchetype`, `B154`/`B157`):
  - `HumanLike` has procedural Fitts's Law + Balabit `Beta(2.0, 3.3)` kinematics + ESTA `125 ms` velocity lag + tactical cover/flanks.
  - `DumbRobotic` is a skill-calibrated linear-slew mechanical baseline (matches `HumanLike` K/D while stripping human movement/flick cues).
  - `LlmEnhanced` uses Groq Cloud planning (now also active in 1v1 Duel & FFA via per-bot/team `ExperimentModeOverride` in `LLMCommander.cs`).
  - `HumanFitted` is a data-driven clone that loads `Data/Profiles/human_behavior_fit.json` via `HumanBehaviorProfileLoader` and scales timers across tiers. Since 12-14 the shipped repository profile is HLI v3 **candidate P** (`v3i27` + spawn pause + grenade timing by fight state + pursuit-aware flick trigger; `v3i74` 82.18, newest run `v3i76` 76.65; `v3i27` kept as `human_behavior_fit_v3i27.json`; single-profile runs average about 80 against a target of 90), with pan-style, sight-raise, movement-key, and situation knobs that all default to the old behaviour. See [`LR2_Bot_Explainer.md`](../LR2_Bot_Explainer.md) section 4c.
- `-lr2AlphaDiff` / `-lr2BravoDiff` take `0` (`Recruit`), `1` (`Regular`), `2` (`Hardened`), `3` (`Veteran`), `4` (`God`), `5` (`Adaptive`), or `mixed` (1 of each of the first 4 tiers per 4-bot team).
- Outputs are written to `-lr2OutDir` (`teams.csv`, `bots.csv`, `bench.csv`, `llm_<Team>_<timestamp>.jsonl`) and `-lr2TelemetryOut` (`Ticks_*.csv`, `Events_*.csv`, `Flicks_*.csv`, `Recoil_*.csv`, optional `Targets_*.csv`, `Summary_*.csv`, `Meta_*.json`, `Pose_*.lr2p` unless `-lr2NoPoses`, and optional `LlmCalls_*.jsonl`).
- The AI vs AI Bot Debug HUD (`B181`) is available while spectating an AI vs AI match (or after a launch with `-lr2BotDebugHud 1|2`). **`F3`** (or **SETTINGS → GAMEPLAY → AI DEBUG HUD**) toggles `Off` → `Followed` → `All`. The panel prints the active LLM controller's `LLM:` integration mode, model name, and poll countdown (`NextCallTimeLeft`), active `ORDER:` directive + countdown, `MICRO:` action step, aim/recoil state, known `THREATS`, Countdown `TIMERS`, and the match-relative `GOAL TIMELINE`, alongside 3D NavMesh paths, ground vision cones, through-wall LOS/memory rays, aim-error segments, and overhead badges for secondary bots.
