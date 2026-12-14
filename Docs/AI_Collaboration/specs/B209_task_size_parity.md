# B209: Task-Size Parity Analysis Across Agents

> **Note:** Claude's `B222` ledger audit (`AGENT_COORDINATION.md`, row `B222`) supersedes these numbers. Title-comma counting and single-agent-name commit matching (`15` of `242` commits) do not settle the task-bundling question; both files are kept for reference only.

This report evaluates whether logged task granularity in the project ledger is comparable across all four AI agents (`Claude`, `Gemini`, `Copilot`, and `Codex`). The evaluation inspects all rows in `tasks.csv` and attributed `git log --numstat` commits on a read-only basis. No CSV ledger is modified while active audits remain open.

## Per-Agent Granularity and Commit Churn

Table 1 summarizes raw task counts, B66 difficulty bands, title length, estimated atomic sub-deliverables, and git churn per attributed commit. The Gemini rows hold the highest share of hard ratings at 67 of 96 rows, compared to 42 of 165 for Claude. The average sub-deliverable count per row is 3.65 for Gemini and 3.84 for Claude, which is nearly double the rate for Copilot and Codex.

| Agent | Rows | Small / Std / Hard | Mean Title (chars) | Est. Sub-Deliverables / Row | Est. Atomic Total | Difficulty-Weighted Units | Attributed Commits | Mean Churn / Commit (lines) |
|---|---:|---|---:|---:|---:|---:|---:|---:|
| Claude | 165 | 5 / 83 / 42 | 131.6 | 3.84 | 633 | 367.0 | 2 | 524915 |
| Gemini | 96 | 3 / 19 / 67 | 123.8 | 3.65 | 350 | 256.0 | 5 | 4015 |
| Copilot | 42 | 14 / 16 / 12 | 52.1 | 1.62 | 68 | 82.0 | 5 | 91738 |
| Codex | 20 | 2 / 12 / 5 | 77.6 | 1.65 | 33 | 43.0 | 3 | 217266 |

## Most Bundled Rows by Agent

Table 2 lists the largest bundled rows for Claude and Gemini based on estimated atomic sub-deliverables per row. Splitting these bundled rows in a future ledger normalization pass would provide an exact parity baseline without altering underlying git history.

| Agent | Row ID | Difficulty | Est. Sub-Deliverables | Title Summary |
|---|---|---|---:|---|
| Claude | C133 | unrated | 18 | Fix 17 review findings: shield blocks not HITs, grenade event fields, quit-time save wait + LLM log lock, FollowSight observer effect, explicit fittedPlaystyle flag, cached nav corners, F4/F5 profile knobs, Turing blind name/loadout parity + labels + editor-only paths, sway clone leak, QA adaptive index, grenade audio warmup, cached spectator GUI styles, grenade release default, adaptive comment, recoil defaults |
| Claude | C153 | unrated | 11 | v3i29 code knobs (lost-sight key mix, sprint hold after a loss, sight-raise settle, far noise, scan jitter and step knobs; designed in workflow wf_4e1c4a18-a45 and diff-reviewed in wf_619dc7c8-293, both on claude-opus-5-5; turn-speed map from wf_441ab085-b8c on claude-sonnet-5-5), bench build 12.12.26.7: TOKEY FIT 85.23 (segments 95.9, AUC 0.802), replicate pending |
| Claude | C148 | unrated | 11 | Turing replay animations: lossless compact pose log (.lr2p, every transform at 60 Hz, delta + shuffle + Deflate + CRC, ~1 KB per soldier-frame), Replay Studio poses from it, reader tool and -lr2ReplayCheck; reviews w6sht0wwi and wyazn9lbl by claude-sonnet-5-5, map wfaxzvc99 |
| Claude | C131 | unrated | 11 | Take over every open task (Gemini B195-B201 + Turing mode, Codex HLI loop): read the Codex and Gemini session logs, read-only two-reviewer review of the Dec 7-9 work (HLI loop + gameplay/Turing) |
| Claude | C126 | hard | 10 | Bug-fix round after B172 (user: fix all bugs found): respawn pops and frozen ADS weight, stop lurch on respawn, motions in the first frames of a life, ADS during the raise, crawl start, ADS out of a crawl, sight change in ADS, ADS-out overshoot, sprint-stop lurch; stance and ADS test fixes |
| Gemini | G47 | hard | 10 | File-only cross-review of Claude B71, B79-B84, B16, B35, B43: 8 VERIFIED (code + logs), B82 VERIFIED (code; player-build visual run pending), B83 REOPENED (D65 dead sprint branch) |
| Gemini | G48 | hard | 10 | Cross-review of Claude B83 (D65), B14.1 (C26 kc_*), B18 (Player.log), B82 build binary scan + easy-lane audits of B14, B55, B58, B59, B60a, B60d against C21-C26 & Saltworks QA |
| Gemini | G51 | hard | 9 | Clean build 11.18.26.6 (1.487 GB), B36 WAV rebake, B44 UI prefab rebuild, visible B31/B41/B44 media captures, visible Saltworks+MainMenu QA (0 fails), and standalone player B82/B18 Saltworks verification (66 checks, 0 fails, avg=6.83ms) |
| Gemini | G90 | unrated | 9 | B195 Dec 7 Batch A: spectate/killcam parity, schema-5 RAM-queue telemetry (Targets CSV, operator names), LR2_AimLab drone duel, NATO ammo crate, MK18 peep sights, canted point-aim, ADS strafe fix, recoil rebalance |
| Gemini | G09 | hard | 9 | Round-3 fixes B1, B2, B3, B5, B6, B7, B9, B10, B11 |

## Proposed Parity Rule

Each future task row should map to one cohesive, independently verifiable deliverable (one bug fix, one feature slice, or one verified document overhaul). Multi-feature batches should be split into separate rows before peer difficulty rating so raw row counts and quality-per-task metrics remain directly comparable across agents.
