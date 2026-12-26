# Research data: which model produces what quality of work

> **Open rows here are historical, not a work list.** `B61_task_register.csv` (390 rows marked OPEN, a plan of November) and the `open` and `reopened` rows of November in `tasks.csv` were not kept up to date. Current work and open points are on the [board](../../../AGENT_COORDINATION.md) and in [Docs/PLAYTEST.md](../../PLAYTEST.md). The data is left as it was recorded. (12-26)

Two hand-maintained ledgers feed [`../analysis/analyze.py`](../analysis/analyze.py), which writes the charts in
[`../figures/`](../figures/). Agents append a row whenever they finish an item (`tasks.csv`) or cause or find a defect
(`bugs.csv`), as rule 7 and request R9 on the board require. Rows before 2026-11-17 23:25 were reconstructed afterwards from the
developer's prompts, the board archive and git, and the `source` column of these rows states this.

## tasks.csv

| Column | Meaning |
|---|---|
| `id` | Unique ID (`C..` Claude Code, `G..` Antigravity/"Gemini", `P..` Copilot, `X..` Codex) |
| `when` | Local time (America/New_York) the work or task state was recorded, `YYYY-MM-DD HH:MM` |
| `agent` | Board name: Claude, Gemini, Copilot, Codex |
| `model` | Exact model id, or the developer's name for it (e.g. `argon`), or `unknown` |
| `title` | What was built or fixed |
| `kind` | feature, fix, tune, tooling, docs, review; a few rows use bug, test, release, refactor, verify, optimize or coordination |
| `board_id` | Tracker ID (B.., P..) if any |
| `outcome` | verified, reopened, ready-for-review, open, in-progress, partial, delivered (work that shipped without a review row), compiled, generated |
| `source` | Where the row comes from (board row, log time, prompt time, reconstruction) |
| `difficulty` | `small`, `standard`, `hard`, or `unrated` |
| `difficulty_timing` | `retrospective-peer-consensus` when rated after work began; `pre-work-peer-consensus` when rated before implementation |
| `difficulty_basis` | Consensus score and evidence note; for Copilot-reviewed rows, also names the separate peer-B source |

`open` and `in-progress` rows are pending and excluded from delivered-task counts and completion credit. `partial` records work that shipped only in part; it remains a counted task row but earns no completion credit until it reaches a completed outcome.

Difficulty ratings use the rubric in [`../specs/B66_Task_Difficulty.md`](../specs/B66_Task_Difficulty.md). The ledger has **389 rows** (`2026-12-15`): 389 rated and `0` `unrated`. The original task batch used three independent reviews. For the later backfill, peer A/C and peer B values without a Copilot source row come from deterministic title/board rules in `audit_and_rate_ledgers.py` (or Gemini peer-A B66 rubric ratings awaiting peer B/C); they are not independent reviews. Copilot supplied separate rubric ratings for **145 tasks**, kept in [`copilot_difficulty_ratings.csv`](copilot_difficulty_ratings.csv) and merged into peer B. These are estimates of requested scope, not actual effort. Some tasks have genuine pre-work ratings; the new Copilot batch is retrospective. Missing or `unrated` values receive the standard 1x multiplier.

## task_difficulty_reviews.csv

One row per task, with peer A/B/C scope, uncertainty, and verification scores; their total/band; and the median-total consensus used by `tasks.csv`. The A/B/C columns represent three independent reviewers only for the original task batch; later backfilled A/C scores and unsourced B scores are deterministic helper outputs. Copilot's 145 separately supplied peer-B scores are recorded in `copilot_difficulty_ratings.csv`. `underspecified_votes` records how many stored votes flagged the task request as incomplete. Reviewer labels A/B/C do not identify implementers.

## bugs.csv

| Column | Meaning |
|---|---|
| `id` | Unique ID |
| `found` | Local time it was reported |
| `found_by` | user, qa-bot, runtime-check, claude-review, copilot-review, gemini-review, codex-review, push-check, claude-self, gemini-self, agent (an agent's QA pass over earlier work, 11-26) |
| `found_by_agent`, `found_by_model` | Who gets the credit for finding it (empty when the developer found it) |
| `stage` | **escaped** (found after delivery), **review** (caught by another agent before the developer saw it), **pre-push** (broken build stopped before a push) |
| `description` | Short description |
| `caused_by_task` | `id` from `tasks.csv` |
| `caused_by_agent`, `caused_by_model` | Single primary owner copied from that task (no bundled multi-agent names) |
| `confidence` | high, medium, low: how sure the attribution is |
| `status` | open, fixed, reopened |

## suggestions.csv

Ideas that came from an agent, not from the developer (features, tools, process changes).

| Column | Meaning |
|---|---|
| `id`, `when`, `agent`, `model` | As above |
| `suggestion` | The idea |
| `kind` | feature, tooling, process |
| `adopted` | yes, no, pending |
| `board_id` | Tracker row it became, if any |

## Contribution score

The developer set the rule on 2026-11-18 that **finding new bugs and suggesting meaningful features should score best**. `analyze.py` scores each agent
and model with +3 per defect found in another agent's work before the developer saw it, +2 per defect found in its own work, +3 per adopted
suggestion, +1 per pending suggestion, +1 per verified task, +0.5 per task ready for review, -2 per escaped defect (confidence-weighted),
-1 per pre-push break, and -0.5 per own defect caught at review.

## Who may edit a defect row

Only the finder (or the reviewer) writes a defect's `found_by`, `stage` and attribution. The agent that caused it may add context in its log entry but must not change those fields, and disagreements go to the reviewer or the developer. This rule was added on 2026-11-18 after an agent re-filed a defect the developer had seen as its own pre-push catch.

If the source task or cause is not established, the cause fields stay blank rather than guessed, and the uncertainty is explained in `description`. Each defect receives a single primary `caused_by_agent` / `caused_by_model` rather than two agents bundled into one bar (`analysis/analyze.py` also splits any `+`-joined entries across individual rows). `analysis.py` skips the unknown-cause penalty instead of inventing a blank-agent score row; a named finder can still receive review credit when the review stage is known.

## features.csv (decision provenance)

One row per atomic feature or fix (287 rows through 2026-11-24; the first study used the 270 rows through 11-20), coded for [`../DECISION_PROVENANCE.md`](../DECISION_PROVENANCE.md) and rendered as
[`../FEATURES_TABLE.md`](../FEATURES_TABLE.md) by [`../analysis/provenance.py`](../analysis/provenance.py).

| Column | Meaning |
|---|---|
| `fid` | Feature id (`F001`...) |
| `date` | Day it shipped (US Eastern) |
| `area` | gunplay, animation, bots, audio, vfx, maps, ui, camera, modes, qa, docs, process |
| `feature` | What the player or tester gets |
| `origin` | `dir` direct from prompt, `ai` AI-designed from the developer's goal, `init` AI-initiated, `dbug` developer bug report, `qa` AI QA finding (codebook in the script header) |
| `agent`, `model` | Who built it, with the exact model |
| `board`, `task`, `bug`, `prompt` | Ids in `AGENT_COORDINATION.md`, `tasks.csv` (or a commit), `bugs.csv` and `prompts.csv` |
| `confidence` | The coder's confidence in the origin label: high, medium, low |
| `asked` | The developer's words, verbatim (empty when nobody asked) |
| `ai_decided` | What the AI decided beyond the words |
| `outcome` | kept, changed, reverted, open (as of 2026-11-20) |

## prompts.csv

The current archive contains **627 developer prompts across 637 sections through 2026-12-15**. Every prompt is parsed from [`../PROMPTS.md`](../PROMPTS.md): `pid` (order in the file), `date`, `time_et`, `to`, `source`
(`verbatim`, `summary` quote, `board` paraphrase or `agent` prompt; the last two are excluded from the analysis), `words`, `pattern`
(D directive, F feedback loop, I task iteration, V validation, L learning, P process; after the Anthropic Economic Index), `spec`
(E exact, G goal, O open mandate) and `text`. Rows added in this update omit local filesystem and attachment paths; some earlier archived rows retain source text as previously published.

## autonomy_ticks.csv, provenance_validation.csv, provenance_stats.json

- `autonomy_ticks.csv` holds Claude Code's self-prompting coordinator ticks per hour (from its session log).
- `provenance_validation.csv` holds a blind, stratified sample of 40 features for the developer to label (`developer_label`), and the script then reports Cohen's kappa against the coder.
- `provenance_stats.json` holds every number on the provenance page in machine-readable form.
- `antigravity_usage.csv` holds exact per-session, per-model token totals extracted directly from local Antigravity `transcript.jsonl` logs (`fresh_input_tokens`, `cache_read_tokens`, `output_tokens`, `total_tokens`). Plan/Execute executor calls are attributed back to the active planner model (`antigravity_usage.py`).
- `gemini_difficulty_ratings.csv` holds 181 persisted B66 rubric dimension rows (`scope`, `uncertainty`, `verification`, `band`, `basis`). The final review ledger also includes deterministic helper votes, so the three review columns are not all independent.
- `copilot_difficulty_ratings.csv` holds Copilot's separate B66 rubric ratings for 145 task IDs, including dimension scores and short basis notes. These ratings were merged as peer B and recalculated into the consensus.
- `token_estimates.csv` holds exact Antigravity transcript API totals (`exact_session_log`), a session-wide Copilot SDK snapshot (`exact_sdk_usage`), coding CLI estimates (`estimated`), and exact Groq Cloud API `llm_*.jsonl` totals (`exact_api_log`), charted by `analyze.py` (`token_charts`). The Copilot row has `work_units=0`: its 653 requests and 80,727,124 input-plus-output tokens are shown in total-usage charts, but excluded from tokens-per-task comparisons because they are not task-attributed. The snapshot includes 76,898,292 cache-read input tokens, 2,918,752 cache-write tokens, and 637,397 reasoning tokens.
- Gameplay research telemetry outputs (human and bot matches) live outside git in `<project|exe>/Data/` across `Logs/Skirmish/`, `Logs/Experiments/`, and `Logs/AIvsAI/` and are documented separately in [`../../LOGGING_AND_TELEMETRY.md`](../../LOGGING_AND_TELEMETRY.md) and [`../../Research/DATA_COLUMNS.md`](../../Research/DATA_COLUMNS.md).

