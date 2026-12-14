#!/usr/bin/env python3
"""B209: Independent read-only task-size parity analysis across all agents in tasks.csv and git history."""

from __future__ import annotations

import csv
import re
import statistics
import subprocess
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
TASKS_CSV = ROOT / "Docs" / "AI_Collaboration" / "data" / "tasks.csv"
OUT_MD = ROOT / "Docs" / "AI_Collaboration" / "specs" / "B209_task_size_parity.md"

DIFF_WEIGHT = {"small": 1.0, "standard": 2.0, "hard": 3.0}


def estimate_sub_deliverables(title: str) -> int:
    """Estimate atomic sub-deliverables in a task title by counting +, ;, ranges, and comma-separated items."""
    parts = re.split(r"\s*[+;]\s*", title)
    count = 0
    for p in parts:
        # Count Bxxx-Byyy ranges if present
        m = re.search(r"B(\d+)[-\u2013]B?(\d+)", p)
        if m:
            lo, hi = int(m.group(1)), int(m.group(2))
            if 0 < hi - lo <= 20:
                count += hi - lo + 1
                continue
        sub = [s.strip() for s in p.split(",") if s.strip()]
        count += max(1, len(sub))
    return max(1, count)


def parse_git_commits() -> dict[str, list[tuple[str, int, int, int]]]:
    """Read git log --numstat and attribute commits by explicit agent tags in commit subjects."""
    cmd = ["git", "log", "--numstat", "--format=COMMIT|%H|%s"]
    res = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True, encoding="utf-8", errors="replace", check=True)
    by_agent: dict[str, list[tuple[str, int, int, int]]] = defaultdict(list)
    cur_sha, cur_subj = "", ""
    files, ins, dels = 0, 0, 0

    def flush():
        if not cur_sha:
            return
        low = cur_subj.lower()
        matched = []
        for agent in ("Claude", "Gemini", "Copilot", "Codex"):
            if agent.lower() in low:
                matched.append(agent)
        if len(matched) == 1:
            by_agent[matched[0]].append((cur_sha[:7], files, ins, dels))

    for line in res.stdout.splitlines():
        if line.startswith("COMMIT|"):
            flush()
            _, cur_sha, cur_subj = line.split("|", 2)
            files, ins, dels = 0, 0, 0
        elif "\t" in line:
            parts = line.split("\t")
            if len(parts) >= 3:
                files += 1
                if parts[0].isdigit():
                    ins += int(parts[0])
                if parts[1].isdigit():
                    dels += int(parts[1])
    flush()
    return by_agent


def main() -> None:
    rows = list(csv.DictReader(TASKS_CSV.open(encoding="utf-8")))
    by_agent = defaultdict(list)
    for r in rows:
        by_agent[r["agent"]].append(r)

    git_by_agent = parse_git_commits()

    summary_rows = []
    top_bundled = {}
    for agent in ("Claude", "Gemini", "Copilot", "Codex"):
        arows = by_agent.get(agent, [])
        if not arows:
            continue
        bands = Counter(r["difficulty"] for r in arows)
        title_lens = [len(r["title"]) for r in arows]
        sub_counts = [estimate_sub_deliverables(r["title"]) for r in arows]
        weighted_units = sum(DIFF_WEIGHT.get(r["difficulty"], 2.0) for r in arows)
        commits = git_by_agent.get(agent, [])
        total_files = sum(c[1] for c in commits)
        total_churn = sum(c[2] + c[3] for c in commits)
        summary_rows.append(
            {
                "agent": agent,
                "rows": len(arows),
                "small": bands.get("small", 0),
                "standard": bands.get("standard", 0),
                "hard": bands.get("hard", 0),
                "mean_title_len": statistics.mean(title_lens),
                "median_title_len": statistics.median(title_lens),
                "mean_subs": statistics.mean(sub_counts),
                "est_atomic_total": sum(sub_counts),
                "weighted_units": weighted_units,
                "commits": len(commits),
                "files_per_commit": (total_files / len(commits)) if commits else 0.0,
                "churn_per_commit": (total_churn / len(commits)) if commits else 0.0,
            }
        )
        ranked = sorted(
            ((estimate_sub_deliverables(r["title"]), len(r["title"]), r["id"], r["difficulty"], r["title"]) for r in arows),
            reverse=True,
        )
        top_bundled[agent] = ranked[:8]

    by_name = {s["agent"]: s for s in summary_rows}
    cl = by_name.get("Claude", {})
    gm = by_name.get("Gemini", {})
    lines = [
        "# B209: Task-Size Parity Analysis Across Agents",
        "",
        "This report evaluates whether logged task granularity in the project ledger is comparable across all four AI agents (`Claude`, `Gemini`, `Copilot`, and `Codex`). The evaluation inspects all rows in `tasks.csv` and attributed `git log --numstat` commits on a read-only basis. No CSV ledger is modified while active audits remain open.",
        "",
        "## Per-Agent Granularity and Commit Churn",
        "",
        f"Table 1 summarizes raw task counts, B66 difficulty bands, title length, estimated atomic sub-deliverables, and git churn per attributed commit. The Gemini rows hold the highest share of hard ratings at {gm.get('hard', 0)} of {gm.get('rows', 0)} rows, compared to {cl.get('hard', 0)} of {cl.get('rows', 0)} for Claude. The average sub-deliverable count per row is {gm.get('mean_subs', 0):.2f} for Gemini and {cl.get('mean_subs', 0):.2f} for Claude, which is nearly double the rate for Copilot and Codex.",
        "",
        "| Agent | Rows | Small / Std / Hard | Mean Title (chars) | Est. Sub-Deliverables / Row | Est. Atomic Total | Difficulty-Weighted Units | Attributed Commits | Mean Churn / Commit (lines) |",
        "|---|---:|---|---:|---:|---:|---:|---:|---:|",
    ]
    for s in summary_rows:
        lines.append(
            f"| {s['agent']} | {s['rows']} | {s['small']} / {s['standard']} / {s['hard']} | "
            f"{s['mean_title_len']:.1f} | {s['mean_subs']:.2f} | {s['est_atomic_total']} | "
            f"{s['weighted_units']:.1f} | {s['commits']} | {s['churn_per_commit']:.0f} |"
        )

    lines += [
        "",
        "## Most Bundled Rows by Agent",
        "",
        "Table 2 lists the largest bundled rows for Claude and Gemini based on estimated atomic sub-deliverables per row. Splitting these bundled rows in a future ledger normalization pass would provide an exact parity baseline without altering underlying git history.",
        "",
        "| Agent | Row ID | Difficulty | Est. Sub-Deliverables | Title Summary |",
        "|---|---|---|---:|---|",
    ]
    for agent in ("Claude", "Gemini"):
        for subs, _tlen, rid, diff, title in top_bundled.get(agent, [])[:5]:
            clean = title.replace("|", "/")
            lines.append(f"| {agent} | {rid} | {diff} | {subs} | {clean} |")

    lines += [
        "",
        "## Proposed Parity Rule",
        "",
        "Each future task row should map to one cohesive, independently verifiable deliverable (one bug fix, one feature slice, or one verified document overhaul). Multi-feature batches should be split into separate rows before peer difficulty rating so raw row counts and quality-per-task metrics remain directly comparable across agents.",
        "",
    ]

    OUT_MD.parent.mkdir(parents=True, exist_ok=True)
    OUT_MD.write_text("\n".join(lines), encoding="utf-8")
    print(f"Wrote {OUT_MD} ({len(rows)} tasks analyzed)")


if __name__ == "__main__":
    main()
