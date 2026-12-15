# B210 Fact Sheet: LLM Bots and Groq Integration

## Architecture and Modes
- Integration modes (`LlmIntegrationMode`): `Off` (0), `Commander` (1, macro destination and intent), `TacticalMicro` (2, per-duel stance/peek/burst/utility), and `AvatarPilot` (3, 2 to 4 timed motor action chunks) (`Assets/LR2/Runtime/AI/LLM/LLMCommander.cs:16,19`, `Docs/AI_Collaboration/LLM_BOT_STUDY.md:58-63`).
- Dual-system split: System 2 (`LLMCommander` + `GroqClient`) polls Groq asynchronously while System 1 (`TacticalBotBrain` + `BotController`) runs locally at 60 Hz without blocking (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:30-31`).
- Default model fallback chain: `openai/gpt-oss-20b`, `llama-3.1-8b-instant`, `llama-3.3-70b-versatile`; `AvatarPilot` uses `FastPilotModels` (`llama-3.1-8b-instant`, `openai/gpt-oss-20b`, `llama-3.3-70b-versatile`) (`Assets/LR2/Runtime/AI/LLM/LLMCommander.cs:28-30,78-85`).
- Command-line overrides: `-lr2LlmTeams`, `-lr2LlmMode`, `-lr2LlmModel`, and `-lr2LlmInterval` (clamped 3 to 60 s; `TacticalMicro` caps at 8 s, `AvatarPilot` caps at 5.5 s) (`Assets/LR2/Runtime/AI/LLM/LLMCommander.cs:21,88-96`).
- Directive lifetime: issued orders remain valid for `Interval * 1.6f` (`Assets/LR2/Runtime/AI/LLM/LLMCommander.cs:649`).
- Fair-play fog of war: `BuildState()` serializes map, mode, score, bounds, squad HP/armor/ammo/action, and only enemies actively seen or spotted within the last 20 s (`seenAgo`, `by`) (`Assets/LR2/Runtime/AI/LLM/LLMCommander.cs:496,521,603`, `Docs/AI_Collaboration/LLM_BOT_STUDY.md:30,66`).
- Groq client transport: posts to `https://api.groq.com/openai/v1/chat/completions`, enforces `MinGapSeconds = 2.5 s` between requests, backs off on HTTP 429 honoring `Retry-After`, and reads the key from `GROQ_API_KEY`, `-lr2GroqKeyFile`, or `<persistentDataPath>/groq_api_key.txt` (`Assets/LR2/Runtime/AI/LLM/GroqClient.cs:17-24,42,59-69`).

## `2_bqnq` 6-Group Study (2026-11-29)
- Session scope: 5 sequential Free-For-All matches at 50.0 Hz (`28,774` alive human ticks over `606.3 s`) paired with 9 local Groq JSONL logs (`192` API requests, `95,125` total tokens) (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:75`).
- Human baseline (`5 maps`): K/D 1.57 (58/37), accuracy 17.8% (1.2% HS), speed 2.41 m/s (0.59 m/s firing), zero-look 35.2%, crouch 0.9%, idle 21.0%, mean burst 13.8 shots (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:81`).
- `HumanLike` (`m01`, Deadsector, pre-B183): blind rating 68, K/D 0.97 (32/33), accuracy 24.8%, crouch 1.7%, idle 11.4%, 13f AUC vs Human 0.997, HLI 60.8% (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:82,113`).
- `LLM:Commander` (`m05`, Foundry): blind rating 61, K/D 0.81 (25/31), 48/60 HTTP OK (80.0%, 12 HTTP 429), avg RTT 0.33 s, 25,825 tokens, 25 issued orders (8 rejected), crouch 0.6%, idle 37.3%, 13f AUC vs Human 0.997 (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:83,94`).
- `LLM:TacticalMicro` (`m04`, Deadsector): blind rating 68, K/D 0.73 (22/30), 46/66 HTTP OK (69.7%, 20 HTTP 429), avg RTT 0.40 s, 31,999 tokens, 25 issued orders (12 rejected), crouch 28.2%, idle 29.7%, 13f AUC vs Human 0.998 (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:84,95`).
- `LLM:AvatarPilot` (`m02`, TestRange): blind rating 65, K/D 0.72 (23/32), 47/66 HTTP OK (71.2%, 16 HTTP 429, 3 errors), avg RTT 0.45 s, 37,301 tokens, 42 issued orders (4 rejected), crouch 40.6%, idle 22.6%, 13f AUC vs Human 0.998 (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:85,96`).
- `DumbRobotic` (`m03`, Saltworks): blind rating 0, K/D 1.10 (23/21), accuracy 41.3%, zero-look 0.3%, crouch 0.0%, idle 5.1%, off-combat pitch SD 8.64 deg, 13f AUC vs Human 0.999, HLI 46.7% (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:86,113`).
- Composite HLI on `2_bqnq`: Human 96.4%, HumanLike 60.8%, LlmEnhanced 54.9%, DumbRobotic 46.7% (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:113`).

## Legacy M1 to M8 Saltworks Benchmarks and Caveats
- Benchmark setup: 8 sequential 75 s 4v4 matches on `LR2_Saltworks` (`build 11.23.26.1`), 4 Alpha (LLM) vs 4 Bravo (Rules), all routed to `openai/gpt-oss-20b` (`8,000 TPM` free-tier cap) (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:121`).
- Aggregate M1 to M8 totals: 159 Alpha kills / 136 deaths vs 144 Bravo kills / 144 deaths, 32/92 HTTP OK, 82 issued orders (7 rejected), 35,440 total tokens (18,679 in + 16,761 out), ~894 ms mean RTT (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:133`).
- Mode collapse in M7/M8: `TacticalMicro` (`M7`) hit 2/20 HTTP OK (14-21 loss) and `AvatarPilot` (`M8`) hit 1/18 HTTP OK (19-18) due to reasoning-token JSON truncation (39 HTTP 400s across M1-M8) and 8,000 TPM rate limits (HTTP 429) (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:131-132,155-157`).
- C1 to C3 Saltworks 20 Hz calibration (`11.24.26.1`): `HumanLike` (`n=12`, 16,140 ticks) scored 93.0% HLI (C2ST AUC 0.402, K/D 1.02); `LlmEnhanced` (`C3_LlmReg` Commander, `n=4`, 5,420 ticks, 21-16 win, K/D 1.31, 73.0% near cover) scored 65.1% HLI (AUC 0.647, unverified attribution because telemetry did not log answer status per window); `DumbRobotic` (`n=8`, 10,720 ticks) scored 47.6% HLI (AUC 0.797) (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:7,196-206`).
- What does not work and caveats (`B168`): reasoning-token starvation (39 HTTP 400 JSON truncations in M1-M8 before `reasoning_effort:"low"`), free-tier 8,000 TPM HTTP 429 bursts under reactive interrupts (43% of 176 calls on 11-24), passive `hold` verb bias (39% `hold` vs 24% `attack` in M1-M8; 37.3% idle in `m05`), prompt-driven over-crouching (28.2% to 40.6% vs human 0.9%), stale-target rejections after 0.33 to 0.97 s RTT (`attack without a known enemy`), `M2` mixed skill tiers invalidating the "Commander 5-1" headline, `reply` logs clipped at 140 chars before `B168`, and `B168` fixes (scene-change `Busy` reset, low reasoning effort, full 4,000-char reply logging) still awaiting a live equal-tier rerun (`Docs/AI_Collaboration/LLM_BOT_STUDY.md:3-9,94-96,154-163`, `Assets/LR2/Runtime/AI/LLM/GroqClient.cs:144`, `Assets/LR2/Runtime/AI/LLM/LLMCommander.cs:884`).

## Terms
- System 2 (`LLMCommander`): Asynchronous cloud LLM planner that turns fog-of-war team state into tactical JSON directives every few seconds.
- System 1 (`TacticalBotBrain` / `BotController`): Local 60 Hz C# controller that executes movement, aiming, recoil, and cover without waiting on network replies.
- `C2ST`: Classifier Two-Sample Test measuring how accurately a 5-fold classifier distinguishes 2.0 s telemetry windows from two agents.
- `TPM`: Tokens-per-minute free-tier rate limit enforced by Groq per model (`8,000 TPM` on `openai/gpt-oss-20b` in M1-M8).
