#!/usr/bin/env python3
"""
Quality of AI work per agent and model on Lead Rush II.

Reads ../data/tasks.csv, ../data/bugs.csv, and ../data/token_estimates.csv (see ../data/README.md for the columns) and writes, to ../figures/:
  - contribution_score_{light,dark}.png   contribution score with peer-rated task-difficulty weighting
  - escaped_per_10_tasks_{light,dark}.png   bugs found after delivery, per 10 tasks
  - review_catches_per_10_tasks_{light,dark}.png   bugs another agent caught at review, per 10 tasks
  - tasks_delivered_{light,dark}.png   completed task count per agent and model
  - token_usage_ranking_by_model_{light,dark}.png   ranked total tokens (estimated coding + exact Groq API logs)
  - token_efficiency_per_task_by_model_{light,dark}.png   tokens per completed task / LLM decision
  - token_share_by_agent_and_phase_{light,dark}.png   token share by development phase & runtime tier
  - summary.md / token_summary.md   the same numbers as tables (embedded in ../README.md)

Run:  python Docs/AI_Collaboration/analysis/analyze.py      (needs matplotlib: pip install matplotlib)

Definitions
  task       a counted item in tasks.csv (outcomes other than "open" or "in-progress")
  difficulty a peer-rated band (small / standard / hard); unrated work receives the neutral standard weight
  escaped    a defect found after delivery (developer playtest or QA run), weighted by how sure the attribution is:
             high 1.0, medium 0.6, low 0.3
  review     a defect another agent caught before the developer saw it
  pre-push   a broken build stopped by the push check
Agents and models with very few tasks give noisy rates; every chart label carries n (the task count).
"""
import csv
import os
import re
from collections import OrderedDict

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
from matplotlib.patches import Patch  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
DATA = os.path.join(ROOT, "data")
FIG = os.path.join(ROOT, "figures")

WEIGHT = {"high": 1.0, "medium": 0.6, "low": 0.3}
DIFFICULTY_WEIGHT = {"small": 0.75, "standard": 1.0, "hard": 1.25}
# One hue per chart (single series), text in ink tokens, recessive grid; light and dark get their own steps.
THEMES = {
    "light": dict(surface="#fcfcfb", ink="#0b0b0b", ink2="#52514e", grid="#e2e1dc", bar="#2a78d6"),
    "dark": dict(surface="#1a1a19", ink="#f0efec", ink2="#c3c2b7", grid="#34342f", bar="#3987e5"),
}


def read(name):
    with open(os.path.join(DATA, name), newline="", encoding="utf-8") as f:
        return list(csv.DictReader(f))


def key(agent, model):
    return f"{agent} · {model}"


def compute():
    tasks, bugs = read("tasks.csv"), read("bugs.csv")
    stats = OrderedDict()

    def row(k):
        if k not in stats:
            stats[k] = dict(tasks=0, pending=0, reopened=0, escaped=0.0, escaped_n=0, review=0, prepush=0, verified=0, ready=0,
                            finds_others=0, finds_own=0, sugg_yes=0, sugg_pending=0,
                            raw_task_credit=0.0, difficulty_task_credit=0.0, difficulty_rated=0,
                            difficulty_retro=0, difficulty_prework=0)
        return stats[k]

    for t in tasks:
        outcome = t["outcome"].strip()
        r = row(key(t["agent"], t["model"]))
        if outcome in ("open", "in-progress"):
            r["pending"] += 1
            continue
        r["tasks"] += 1
        r["reopened"] += outcome == "reopened"
        r["verified"] += outcome == "verified"
        r["ready"] += outcome == "ready-for-review"
        completion_credit = 1.0 if outcome == "verified" else (0.5 if outcome == "ready-for-review" else 0.0)
        difficulty = (t.get("difficulty") or "unrated").strip().lower()
        multiplier = DIFFICULTY_WEIGHT.get(difficulty, 1.0)
        r["raw_task_credit"] += completion_credit
        r["difficulty_task_credit"] += completion_credit * multiplier
        r["difficulty_rated"] += difficulty in DIFFICULTY_WEIGHT
        timing = (t.get("difficulty_timing") or "").strip().lower()
        r["difficulty_retro"] += difficulty in DIFFICULTY_WEIGHT and timing == "retrospective-peer-consensus"
        r["difficulty_prework"] += difficulty in DIFFICULTY_WEIGHT and timing == "pre-work-peer-consensus"
    for b in bugs:
        cause_agent = (b.get("caused_by_agent") or "").strip()
        cause_model = (b.get("caused_by_model") or "").strip()
        stage = b["stage"].strip()
        # Findings with an unknown cause must not create a phantom blank-agent row
        # or be charged as an escaped/review/pre-push defect to an invented owner.
        if cause_agent:
            agents = [a.strip() for a in cause_agent.split("+") if a.strip()]
            models = [m.strip() for m in cause_model.split("/")] if cause_model else []
            share = 1.0 / max(1, len(agents))
            for idx, ag in enumerate(agents):
                mdl = models[idx] if idx < len(models) else (models[-1] if models else "unknown")
                r = row(key(ag, mdl or "unknown"))
                if stage == "escaped":
                    r["escaped"] += WEIGHT.get(b["confidence"].strip(), 0.3) * share
                    r["escaped_n"] += share
                elif stage == "review":
                    r["review"] += share
                elif stage == "pre-push":
                    r["prepush"] += share
        finder = (b.get("found_by_agent") or "").strip()
        if finder and stage in ("review", "pre-push"):
            f = row(key(finder, (b.get("found_by_model") or "unknown").strip()))
            if cause_agent and finder == cause_agent:
                f["finds_own"] += 1
            else:
                f["finds_others"] += 1
    for sg in read("suggestions.csv"):
        r = row(key(sg["agent"], sg["model"]))
        adopted = sg["adopted"].strip()
        r["sugg_yes"] += adopted == "yes"
        r["sugg_pending"] += adopted == "pending"
    for k, r in stats.items():
        # The developer's rule: finding new bugs and suggesting meaningful features score best.
        other_score = (3 * r["finds_others"] + 2 * r["finds_own"] + 3 * r["sugg_yes"] + 1 * r["sugg_pending"]
                       - 2 * r["escaped"] - 1 * r["prepush"] - 0.5 * r["review"])
        r["raw_score"] = other_score + r["raw_task_credit"]
        r["score"] = other_score + r["difficulty_task_credit"]
        n = max(1, r["tasks"])
        r["escaped_per10"] = 10.0 * r["escaped"] / n
        r["review_per10"] = 10.0 * r["review"] / n
    return stats


def bar_chart(stats, metric, title, subtitle, xlabel, fname, fmt="{:.1f}", show_rated=False):
    items = [(k, v) for k, v in stats.items() if v["tasks"] > 0 or metric == "score"]
    items.sort(key=lambda kv: kv[1][metric])
    if show_rated:
        names = [f"{k}  (n={v['tasks']}, peer-rated={v['difficulty_rated']})" for k, v in items]
    else:
        names = [f"{k}  (n={v['tasks']})" for k, v in items]
    vals = [v[metric] for _, v in items]
    vmax = max([abs(v) for v in vals] + [1e-6])
    vmin = min(vals + [0.0])
    for theme, c in THEMES.items():
        fig, ax = plt.subplots(figsize=(9.8, 0.55 * len(items) + 2.3), dpi=150)
        fig.patch.set_facecolor(c["surface"])
        ax.set_facecolor(c["surface"])
        ax.barh(names, vals, height=0.5, color=c["bar"])
        for i, v in enumerate(vals):
            # Place negative bar labels cleanly on the +0 side so they never collide with y-axis labels.
            if v >= 0:
                ax.text(v + vmax * 0.015, i, fmt.format(v), va="center", ha="left", color=c["ink"], fontsize=9)
            else:
                ax.text(vmax * 0.015, i, fmt.format(v), va="center", ha="left", color=c["ink2"], fontsize=9)
        ax.set_xlim(vmin * 1.25 if vmin < 0 else 0, vmax * 1.22)
        if vmin < 0:
            ax.axvline(0, color=c["ink2"], linewidth=0.8)
        ax.xaxis.grid(True, color=c["grid"], linewidth=0.8)
        ax.set_axisbelow(True)
        for side in ("top", "right", "left"):
            ax.spines[side].set_visible(False)
        ax.spines["bottom"].set_color(c["grid"])
        ax.tick_params(colors=c["ink2"], labelsize=9, length=0)
        for lbl in ax.get_yticklabels():
            lbl.set_color(c["ink"])
        ax.set_xlabel(xlabel, color=c["ink2"], fontsize=9)
        ax.set_title(title, loc="left", color=c["ink"], fontsize=12, fontweight="bold", pad=28)
        ax.text(0, 1.02, subtitle, transform=ax.transAxes, color=c["ink2"], fontsize=8.5, va="bottom")
        fig.tight_layout()
        fig.savefig(os.path.join(FIG, f"{fname}_{theme}.png"), facecolor=c["surface"], bbox_inches="tight", pad_inches=0.25)
        plt.close(fig)


def summary(stats):
    lines = [
        "| Agent / model | Raw score | Difficulty-adjusted score | Task rows (counted / pending / reopened) | Peer-rated tasks (retro / pre-work) | Weighted task credit | Bugs found (others / own) | Suggestions (adopted / pending) | Escaped defects, weighted (count) | Escaped per 10 tasks | Review defects in owned work | Pre-push defects in owned work |",
        "|---|---|---|---|---|---|---|---|---|---|---|---|",
    ]
    for k, r in sorted(stats.items(), key=lambda kv: -kv[1]["score"]):
        rated = f"{r['difficulty_rated']} ({r['difficulty_retro']} / {r['difficulty_prework']})"
        lines.append(f"| {k} | {r['raw_score']:.1f} | **{r['score']:.1f}** | {r['tasks']} / {r['pending']} / {r['reopened']} | {rated} | {r['difficulty_task_credit']:.2f} | {r['finds_others']} / {r['finds_own']} | "
                     f"{r['sugg_yes']} / {r['sugg_pending']} | {r['escaped']:.1f} ({r['escaped_n']}) | {r['escaped_per10']:.1f} | "
                     f"{r['review']} | {r['prepush']} |")
    return "\n".join(lines)


def task_log_markdown(tasks):
    def esc(val):
        return (val or "").replace("|", "\\|").replace("\n", " ").strip()

    lines = [
        "<!-- generated by analysis/analyze.py from data/tasks.csv; shows the explicit origin/source of every task -->",
        "| ID | When (ET) | Agent / model | Board | Kind | Outcome | Difficulty | Rating timing | Rating basis | Task | Source (Prompt / Board / Evidence) |",
        "|---|---|---|---|---|---|---|---|---|---|---|",
    ]
    for t in reversed(tasks):
        lines.append(
            f"| `{esc(t.get('id'))}` | {esc(t.get('when'))} | {esc(t.get('agent'))} / `{esc(t.get('model'))}` | "
            f"{esc(t.get('board_id')) or '-'} | {esc(t.get('kind'))} | {esc(t.get('outcome'))} | "
            f"{esc(t.get('difficulty') or 'unrated')} | {esc(t.get('difficulty_timing')) or '-'} | {esc(t.get('difficulty_basis')) or '-'} | "
            f"{esc(t.get('title'))} | {esc(t.get('source'))} |"
        )
    return "\n".join(lines) + "\n"


# ---------------------------------------------------------------- protocol periods (v3 retro check)
PERIODS = [
    ("v1: before 11-17 23:25", None, "2026-11-17 23:25"),
    ("v2: 11-17 23:25 to 11-18 00:05", "2026-11-17 23:25", "2026-11-18 00:05"),
    ("v3: after 11-18 00:05", "2026-11-18 00:05", None),
]


def period_of(ts):
    ts = (ts or "").strip()[:16]
    for name, start, end in PERIODS:
        if (start is None or ts >= start) and (end is None or ts < end):
            return name
    return PERIODS[-1][0]


def period_stats():
    """Quality per protocol version: escaped defects are counted in the period when the CAUSING task was done."""
    weight = globals().get("WEIGHT", {"high": 1.0, "medium": 0.6, "low": 0.3})
    tasks, bugs = read("tasks.csv"), read("bugs.csv")
    when = {t["id"].strip(): t.get("when", "") for t in tasks}
    st = OrderedDict((p[0], dict(tasks=0, escaped=0.0, review=0, prepush=0)) for p in PERIODS)
    for t in tasks:
        outcome = (t.get("outcome") or "").strip().lower()
        if outcome not in ("open", "in-progress"):
            st[period_of(t.get("when"))]["tasks"] += 1
    for b in bugs:
        stage = (b.get("stage") or "").strip()
        if stage == "escaped":
            cause = (b.get("caused_by_task") or "").strip()
            st[period_of(when.get(cause) or b.get("found"))]["escaped"] += weight.get((b.get("confidence") or "").strip(), 0.3)
        elif stage == "review":
            st[period_of(b.get("found"))]["review"] += 1
        elif stage == "pre-push":
            st[period_of(b.get("found"))]["prepush"] += 1
    for v in st.values():
        n = max(1, v["tasks"])
        v["escaped_per10"] = 10.0 * v["escaped"] / n
        v["caught_per10"] = 10.0 * (v["review"] + v["prepush"]) / n
    return st


def period_chart(st, metric, title, subtitle, xlabel, fname):
    names = [f"{k}  (n={v['tasks']})" for k, v in st.items()][::-1]  # chronological top to bottom
    vals = [v[metric] for v in st.values()][::-1]
    vmax = max(vals + [1e-6])
    for theme, c in THEMES.items():
        fig, ax = plt.subplots(figsize=(8.6, 0.55 * len(vals) + 2.0), dpi=150)
        fig.patch.set_facecolor(c["surface"])
        ax.set_facecolor(c["surface"])
        ax.barh(names, vals, height=0.5, color=c["bar"])
        for i, v in enumerate(vals):
            ax.text(v + vmax * 0.015, i, f"{v:.1f}", va="center", ha="left", color=c["ink"], fontsize=9)
        ax.set_xlim(0, vmax * 1.2)
        ax.xaxis.grid(True, color=c["grid"], linewidth=0.8)
        ax.set_axisbelow(True)
        for side in ("top", "right", "left"):
            ax.spines[side].set_visible(False)
        ax.spines["bottom"].set_color(c["grid"])
        ax.tick_params(colors=c["ink2"], labelsize=9, length=0)
        for lbl in ax.get_yticklabels():
            lbl.set_color(c["ink"])
        ax.set_xlabel(xlabel, color=c["ink2"], fontsize=9)
        ax.set_title(title, loc="left", color=c["ink"], fontsize=12, fontweight="bold", pad=24)
        ax.text(0, 1.02, subtitle, transform=ax.transAxes, color=c["ink2"], fontsize=8.5, va="bottom")
        fig.tight_layout()
        fig.savefig(os.path.join(FIG, f"{fname}_{theme}.png"), facecolor=c["surface"])
        plt.close(fig)


def period_table(st):
    lines = ["| Protocol period | Tasks | Bugs after delivery (weighted) | per 10 tasks | Caught before the developer (review + pre-push) | per 10 tasks |",
             "|---|---|---|---|---|---|"]
    for k, v in st.items():
        lines.append(f"| {k} | {v['tasks']} | {v['escaped']:.1f} | {v['escaped_per10']:.1f} | {v['review'] + v['prepush']} | {v['caught_per10']:.1f} |")
    return "\n".join(lines)


def count_board_items(board_id):
    raw = (board_id or "").strip()
    if not raw or raw == "-":
        return 1
    parts = [p.strip() for p in raw.replace(",", "/").replace("+", "/").split("/") if p.strip() and p.strip() != "-"]
    count = 0
    for part in parts:
        match = re.fullmatch(r"([A-Z]+)(\d+)-([A-Z]+)?(\d+)", part, re.IGNORECASE)
        if not match:
            count += 1
            continue
        prefix, first, end_prefix, last = match.groups()
        if end_prefix and end_prefix.casefold() != prefix.casefold():
            count += 1
            continue
        first, last = int(first), int(last)
        count += last - first + 1 if last >= first else 1
    return max(1, count)


def model_family(agent, model):
    a = (agent or "").strip()
    m = (model or "").strip().lower()
    if a == "Claude":
        return "Claude (claude-opus-5-5)"
    if a == "Copilot":
        return "Copilot (gpt-5.6-luna)"
    if a == "Codex":
        return "Codex (gpt-6)"
    if a == "Gemini":
        if "neon" in m:
            return "Gemini Neon (xhigh + orch)"
        if "carbon" in m:
            return "Gemini Carbon (high)"
        if "hydrogen" in m and "argon" not in m:
            return "Gemini Hydrogen (all tiers)"
        if "argon" in m:
            return "Gemini Argon (g1-pro / mix)"
        if "claude-opus-5-5" in m:
            return "Gemini Bridge (Opus high + medium)"
    return f"{a} ({m})"


def family_and_score_charts(tasks, stats):
    """Generate model-family granularity, exact Antigravity token, and score-component charts."""
    # 1. work_by_model_family_{light,dark}.png + family_summary.md
    fam = OrderedDict()
    for t in tasks:
        if (t.get("outcome") or "").strip() in ("open", "in-progress"):
            continue
        k = model_family(t.get("agent"), t.get("model"))
        if k not in fam:
            fam[k] = dict(rows=0, board_items=0, verified=0, rated=0)
        fam[k]["rows"] += 1
        fam[k]["board_items"] += count_board_items(t.get("board_id"))
        if (t.get("outcome") or "").strip() == "verified":
            fam[k]["verified"] += 1
        if (t.get("difficulty") or "").strip().lower() in DIFFICULTY_WEIGHT:
            fam[k]["rated"] += 1

    fam_items = sorted(fam.items(), key=lambda kv: kv[1]["board_items"])
    f_names = [f"{k}  (rows={v['rows']}, ratio={v['board_items']/max(1, v['rows']):.1f}x)" for k, v in fam_items]
    f_rows = [v["rows"] for _, v in fam_items]
    f_bits = [v["board_items"] for _, v in fam_items]
    vmax = max(f_bits + f_rows + [1])

    for theme, c in THEMES.items():
        c_row = c["bar"]
        c_item = "#eb6834" if theme == "light" else "#ff7d3b"
        fig, ax = plt.subplots(figsize=(10.6, 0.65 * len(fam_items) + 2.4), dpi=150)
        fig.patch.set_facecolor(c["surface"])
        ax.set_facecolor(c["surface"])
        ys = list(range(len(fam_items)))
        h = 0.36
        ax.barh([y + h / 2 for y in ys], f_rows, height=h, color=c_row, label="Ledger rows in tasks.csv")
        ax.barh([y - h / 2 for y in ys], f_bits, height=h, color=c_item, label="Board items delivered (B/P references)")
        for i in ys:
            ax.text(f_rows[i] + vmax * 0.015, i + h / 2, str(f_rows[i]), va="center", ha="left", color=c["ink"], fontsize=8.3)
            ax.text(f_bits[i] + vmax * 0.015, i - h / 2, str(f_bits[i]), va="center", ha="left", color=c["ink"], fontsize=8.3)
        ax.set_yticks(ys)
        ax.set_yticklabels(f_names)
        ax.set_xlim(0, vmax * 1.18)
        ax.xaxis.grid(True, color=c["grid"], linewidth=0.8)
        ax.set_axisbelow(True)
        for s in ("top", "right", "left"):
            ax.spines[s].set_visible(False)
        ax.spines["bottom"].set_color(c["grid"])
        ax.tick_params(colors=c["ink2"], labelsize=8.5, length=0)
        for lbl in ax.get_yticklabels():
            lbl.set_color(c["ink"])
        ax.set_xlabel("Delivered count (rows vs unbundled board items)", color=c["ink2"], fontsize=9)
        ax.set_title("Work Volume by Model Family — Ledger Rows vs Board Items", loc="left", color=c["ink"], fontsize=12, fontweight="bold", pad=28)
        ax.text(0, 1.02, "Shows task-granularity effect: Antigravity sweeps often bundle multiple B-items per row, while Claude logs atomic fixes", transform=ax.transAxes, color=c["ink2"], fontsize=8.2, va="bottom")
        ax.legend(loc="lower right", frameon=True, facecolor=c["surface"], edgecolor=c["grid"], labelcolor=c["ink"], fontsize=8)
        fig.tight_layout()
        fig.savefig(os.path.join(FIG, f"work_by_model_family_{theme}.png"), facecolor=c["surface"], bbox_inches="tight", pad_inches=0.25)
        plt.close(fig)

    flines = [
        "<!-- generated by analysis/analyze.py from data/*.csv; do not edit by hand -->",
        "| Model family | Counted task rows | Board items referenced | Items / row | Verified rows | Peer-rated rows |",
        "|---|---:|---:|---:|---:|---:|",
    ]
    for k, v in sorted(fam.items(), key=lambda kv: -kv[1]["board_items"]):
        flines.append(f"| {k} | {v['rows']} | {v['board_items']} | {v['board_items']/max(1, v['rows']):.2f}x | {v['verified']} | {v['rated']} |")
    with open(os.path.join(FIG, "family_summary.md"), "w", encoding="utf-8") as f:
        f.write("\n".join(flines) + "\n")

    # 2. antigravity_tokens_by_family_{light,dark}.png (exact JSONL logs grouped by family)
    agy_path = os.path.join(DATA, "antigravity_usage.csv")
    if os.path.exists(agy_path):
        agy_rows = read("antigravity_usage.csv")
        agy_fam = OrderedDict()
        for r in agy_rows:
            nm = r.get("normalized_model", r.get("model", "")).strip().lower()
            if "neon" in nm:
                fk = "Neon family (neon-xhigh + orch-neon)"
            elif "hydrogen" in nm:
                fk = "Hydrogen family (xhigh + high + medium)"
            elif "argon" in nm:
                fk = "Argon (g1-pro + flash workers)"
            elif "carbon" in nm:
                fk = "Carbon (gemini-4-carbon-high)"
            elif "claude-opus-5-5" in nm:
                fk = "Claude Opus Bridge (high + medium)"
            else:
                fk = f"Other recorded model ({nm})"
            if fk not in agy_fam:
                agy_fam[fk] = dict(calls=0, fresh=0, cache=0, out=0, tot=0)
            agy_fam[fk]["calls"] += int(r["calls"])
            agy_fam[fk]["fresh"] += int(r["fresh_input_tokens"])
            agy_fam[fk]["cache"] += int(r["cache_read_tokens"])
            agy_fam[fk]["out"] += int(r["output_tokens"])
            agy_fam[fk]["tot"] += int(r["total_tokens"])
        total_agy = sum(v["tot"] for v in agy_fam.values()) or 1
        a_items = sorted(agy_fam.items(), key=lambda kv: kv[1]["tot"])
        a_names = [f"{k}  ({v['calls']:,} calls, {100*v['tot']/total_agy:.1f}%)" for k, v in a_items]
        a_fresh = [v["fresh"] / 1e6 for _, v in a_items]
        a_cache = [v["cache"] / 1e6 for _, v in a_items]
        a_out = [v["out"] / 1e6 for _, v in a_items]
        a_tot = [v["tot"] / 1e6 for _, v in a_items]
        vmax_a = max(a_tot + [1e-6])
        for theme, c in THEMES.items():
            c_fresh = "#1baf7a" if theme == "light" else "#199e70"
            c_out = "#eb6834" if theme == "light" else "#ff7d3b"
            fig, ax = plt.subplots(figsize=(10.6, 0.65 * len(a_items) + 2.4), dpi=150)
            fig.patch.set_facecolor(c["surface"])
            ax.set_facecolor(c["surface"])
            ax.barh(a_names, a_cache, height=0.52, color=c["bar"], label="Cache-read input tokens (M)")
            ax.barh(a_names, a_fresh, left=a_cache, height=0.52, color=c_fresh, label="Fresh input tokens (M)")
            left2 = [a_cache[i] + a_fresh[i] for i in range(len(a_items))]
            ax.barh(a_names, a_out, left=left2, height=0.52, color=c_out, label="Output / reasoning tokens (M)")
            for i, tot_m in enumerate(a_tot):
                ax.text(tot_m + vmax_a * 0.015, i, f"{tot_m:.1f}M", va="center", ha="left", color=c["ink"], fontsize=8.5, fontweight="bold")
            ax.set_xlim(0, vmax_a * 1.18)
            ax.xaxis.grid(True, color=c["grid"], linewidth=0.8)
            ax.set_axisbelow(True)
            for s in ("top", "right", "left"):
                ax.spines[s].set_visible(False)
            ax.spines["bottom"].set_color(c["grid"])
            ax.tick_params(colors=c["ink2"], labelsize=8.5, length=0)
            for lbl in ax.get_yticklabels():
                lbl.set_color(c["ink"])
            ax.set_xlabel("Exact API tokens in millions (M)", color=c["ink2"], fontsize=9)
            ax.set_title("Exact Antigravity API Tokens by Model Family (from transcript.jsonl logs)", loc="left", color=c["ink"], fontsize=12, fontweight="bold", pad=28)
            ax.text(0, 1.02, f"Summed from local Lead Rush II transcript logs ({total_agy/1e6:.1f}M exact tokens; executor calls attributed to active planner)", transform=ax.transAxes, color=c["ink2"], fontsize=8.2, va="bottom")
            ax.legend(loc="lower right", frameon=True, facecolor=c["surface"], edgecolor=c["grid"], labelcolor=c["ink"], fontsize=8)
            fig.tight_layout()
            fig.savefig(os.path.join(FIG, f"antigravity_tokens_by_family_{theme}.png"), facecolor=c["surface"], bbox_inches="tight", pad_inches=0.25)
            plt.close(fig)

    # 3. score_breakdown_by_component_{light,dark}.png + score_breakdown.md
    s_items = sorted(stats.items(), key=lambda kv: kv[1]["score"])
    s_names = [f"{k}  (net={v['score']:.1f})" for k, v in s_items]
    c_task = [v["difficulty_task_credit"] for _, v in s_items]
    c_bugs = [3 * v["finds_others"] + 2 * v["finds_own"] for _, v in s_items]
    c_sugg = [3 * v["sugg_yes"] + 1 * v["sugg_pending"] for _, v in s_items]
    c_pen = [-(2 * v["escaped"] + 1 * v["prepush"] + 0.5 * v["review"]) for _, v in s_items]
    pos_max = max([c_task[i] + c_bugs[i] + c_sugg[i] for i in range(len(s_items))] + [1.0])
    neg_min = min(c_pen + [0.0])

    for theme, c in THEMES.items():
        col_task = c["bar"]
        col_bugs = "#1baf7a" if theme == "light" else "#199e70"
        col_sugg = "#9a5ce6" if theme == "light" else "#b27aff"
        col_pen = "#eb6834" if theme == "light" else "#ff5e47"
        fig, ax = plt.subplots(figsize=(10.8, 0.58 * len(s_items) + 2.5), dpi=150)
        fig.patch.set_facecolor(c["surface"])
        ax.set_facecolor(c["surface"])
        ax.barh(s_names, c_task, height=0.52, color=col_task, label="Task credit (+) [0.75x/1x/1.25x]")
        ax.barh(s_names, c_bugs, left=c_task, height=0.52, color=col_bugs, label="QA & review bug catches (+) [+3 others / +2 own]")
        left_s = [c_task[i] + c_bugs[i] for i in range(len(s_items))]
        ax.barh(s_names, c_sugg, left=left_s, height=0.52, color=col_sugg, label="Suggestions (+) [+3 adopted / +1 pending]")
        ax.barh(s_names, c_pen, height=0.52, color=col_pen, label="Defect penalties (-) [-2 escaped / -1 pre-push / -0.5 review]")
        for i in range(len(s_items)):
            ptot = left_s[i] + c_sugg[i]
            ax.text(ptot + pos_max * 0.015, i, f"+{ptot:.1f} / {c_pen[i]:.1f}", va="center", ha="left", color=c["ink"], fontsize=8.0)
        ax.axvline(0, color=c["ink2"], linewidth=0.9)
        ax.set_xlim(neg_min * 1.25 - 6, pos_max * 1.24)
        ax.xaxis.grid(True, color=c["grid"], linewidth=0.8)
        ax.set_axisbelow(True)
        for s in ("top", "right", "left"):
            ax.spines[s].set_visible(False)
        ax.spines["bottom"].set_color(c["grid"])
        ax.tick_params(colors=c["ink2"], labelsize=8.5, length=0)
        for lbl in ax.get_yticklabels():
            lbl.set_color(c["ink"])
        ax.set_xlabel("Contribution points by scoring component", color=c["ink2"], fontsize=9)
        ax.set_title("Why Scores Differ: Contribution Score Breakdown by Component", loc="left", color=c["ink"], fontsize=12, fontweight="bold", pad=28)
        ax.text(0, 1.02, "Shows why QA/reviewer roles earn most points (+3 per bug find & +3 per process suggestion) vs heavy feature builders", transform=ax.transAxes, color=c["ink2"], fontsize=8.2, va="bottom")
        ax.legend(loc="lower right", frameon=True, facecolor=c["surface"], edgecolor=c["grid"], labelcolor=c["ink"], fontsize=7.8)
        fig.tight_layout()
        fig.savefig(os.path.join(FIG, f"score_breakdown_by_component_{theme}.png"), facecolor=c["surface"], bbox_inches="tight", pad_inches=0.25)
        plt.close(fig)

    slines = [
        "<!-- generated by analysis/analyze.py from data/*.csv; do not edit by hand -->",
        "| Agent / model | Task credit (+) | Bug catches (+) | Suggestions (+) | Defect penalties (-) | Net adjusted score |",
        "|---|---:|---:|---:|---:|---:|",
    ]
    for k, r in sorted(stats.items(), key=lambda kv: -kv[1]["score"]):
        tc = r["difficulty_task_credit"]
        bc = 3 * r["finds_others"] + 2 * r["finds_own"]
        sc = 3 * r["sugg_yes"] + 1 * r["sugg_pending"]
        pn = -(2 * r["escaped"] + 1 * r["prepush"] + 0.5 * r["review"])
        slines.append(f"| {k} | +{tc:.2f} | +{bc:.1f} | +{sc:.1f} | {pn:.1f} | **{r['score']:.1f}** |")
    with open(os.path.join(FIG, "score_breakdown.md"), "w", encoding="utf-8") as f:
        f.write("\n".join(slines) + "\n")


DELIV_KINDS = {"feature", "fix", "bug", "tune", "tooling", "docs", "refactor", "optimize"}


def unbundled_fair_charts(tasks, bugs, suggs):
    """Generate a separate equal-footing plot with unbundled delivery items and +1/+1 review rules."""
    def collect(group_fn):
        g = OrderedDict()

        def ensure(k):
            if k not in g:
                g[k] = dict(rows=0, deliv_items=0, sweep_rows=0, deliv_cred=0.0, sweep_cred=0.0,
                            esc=0.0, review=0.0, prepush=0.0, finds_others=0, finds_own=0, sugg_yes=0, sugg_pending=0)
            return g[k]

        for t in tasks:
            outcome = (t.get("outcome") or "").strip()
            if outcome in ("open", "in-progress"):
                continue
            k = group_fn(t.get("agent"), t.get("model"))
            r = ensure(k)
            r["rows"] += 1
            kind = (t.get("kind") or "").strip().lower()
            diff = (t.get("difficulty") or "unrated").strip().lower()
            mult = DIFFICULTY_WEIGHT.get(diff, 1.0)
            # Symmetric credit: any shipped work (verified or delivered) receives 1.0 before difficulty weighting.
            eq_c = 1.0 if outcome in ("verified", "delivered") else (
                0.75 if outcome == "ready-for-review" else (0.5 if outcome in ("partial", "compiled", "generated") else 0.0)
            )
            if kind in DELIV_KINDS:
                bi = count_board_items(t.get("board_id"))
                r["deliv_items"] += bi
                r["deliv_cred"] += eq_c * mult * bi
            else:
                r["sweep_rows"] += 1
                r["sweep_cred"] += eq_c * mult

        for b in bugs:
            ca = (b.get("caused_by_agent") or "").strip()
            cm = (b.get("caused_by_model") or "").strip()
            st = (b.get("stage") or "").strip()
            if ca:
                ags = [x.strip() for x in ca.split("+") if x.strip()]
                mds = [x.strip() for x in cm.split("/")] if cm else []
                sh = 1.0 / max(1, len(ags))
                for idx, ag in enumerate(ags):
                    md = mds[idx] if idx < len(mds) else (mds[-1] if mds else "unknown")
                    r = ensure(group_fn(ag, md or "unknown"))
                    if st == "escaped":
                        r["esc"] += WEIGHT.get((b.get("confidence") or "").strip(), 0.3) * sh
                    elif st == "review":
                        r["review"] += sh
                    elif st == "pre-push":
                        r["prepush"] += sh
            fn = (b.get("found_by_agent") or "").strip()
            if fn and st in ("review", "pre-push"):
                rf = ensure(group_fn(fn, (b.get("found_by_model") or "unknown").strip()))
                if ca and fn == ca:
                    rf["finds_own"] += 1
                else:
                    rf["finds_others"] += 1

        for sg in suggs:
            r = ensure(group_fn(sg.get("agent"), sg.get("model")))
            ad = (sg.get("adopted") or "").strip()
            r["sugg_yes"] += ad == "yes"
            r["sugg_pending"] += ad == "pending"

        out = OrderedDict()
        for k, v in g.items():
            if v["rows"] == 0 and (v["finds_others"] + v["finds_own"] + v["sugg_yes"]) == 0:
                continue
            pen = 2.0 * v["esc"] + 1.0 * v["prepush"] + 0.5 * v["review"]
            rev_bonus = 1.0 * (v["finds_others"] + v["finds_own"]) + 1.0 * v["sugg_yes"] + 0.5 * v["sugg_pending"] + v["sweep_cred"]
            balanced_net = v["deliv_cred"] + rev_bonus - pen
            deliv_net = v["deliv_cred"] - pen
            per_item = deliv_net / max(1, v["deliv_items"]) if v["deliv_items"] > 0 else 0.0
            esc10 = 10.0 * v["esc"] / max(1, v["deliv_items"]) if v["deliv_items"] > 0 else 0.0
            out[k] = dict(v, pen=pen, rev_bonus=rev_bonus, balanced_net=balanced_net,
                          deliv_net=deliv_net, per_item=per_item, esc10=esc10)
        return out

    by_agent = collect(lambda ag, _m: (ag or "unknown").strip())
    by_family = collect(model_family)

    # Render 2-panel equal-footing chart by model family
    left_items = sorted(by_family.items(), key=lambda kv: kv[1]["balanced_net"])
    right_items = sorted(
        ((k, v) for k, v in by_family.items() if v["deliv_items"] > 0),
        key=lambda kv: kv[1]["per_item"],
    )

    l_names = [f"{k}  (n={v['deliv_items']})" for k, v in left_items]
    l_deliv = [v["deliv_cred"] for _, v in left_items]
    l_rev = [v["rev_bonus"] for _, v in left_items]
    l_pen = [-v["pen"] for _, v in left_items]
    l_net = [v["balanced_net"] for _, v in left_items]
    pos_max = max([l_deliv[i] + l_rev[i] for i in range(len(left_items))] + [1.0])
    neg_min = min(l_pen + [0.0])

    r_names = [f"{k}  (n={v['deliv_items']})" for k, v in right_items]
    r_vals = [v["per_item"] for _, v in right_items]
    r_min = min(r_vals + [0.0])
    r_max = max(r_vals + [0.5])

    ag_sub = " · ".join(
        f"{ag} {by_agent[ag]['balanced_net']:.1f}"
        for ag in ("Claude", "Gemini", "Copilot", "Codex")
        if ag in by_agent
    )

    for theme, c in THEMES.items():
        col_deliv = c["bar"]
        col_rev = "#1baf7a" if theme == "light" else "#199e70"
        col_pen = "#eb6834" if theme == "light" else "#ff5e47"

        fig, (ax1, ax2) = plt.subplots(1, 2, figsize=(15.2, 6.2), dpi=160)
        fig.patch.set_facecolor(c["surface"])

        # Panel 1: Balanced net with unbundled delivery items & equal +1 reviews/ideas
        ax1.set_facecolor(c["surface"])
        h_del = ax1.barh(l_names, l_deliv, height=0.54, color=col_deliv, label="Unbundled delivery (+) [verified=delivered=1]")
        h_rev = ax1.barh(l_names, l_rev, left=l_deliv, height=0.54, color=col_rev, label="Equal review, idea & sweep (+1 each)")
        h_pen = ax1.barh(l_names, l_pen, height=0.54, color=col_pen, label="Defect penalties (-2 escaped, -1 pre-push, -0.5 review)")
        for i in range(len(left_items)):
            ptot = l_deliv[i] + l_rev[i]
            ax1.text(ptot + pos_max * 0.025, i, f"{l_net[i]:.1f}", va="center", ha="left",
                     color=c["ink"], fontsize=9.2, fontweight="bold")
        ax1.axvline(0, color=c["ink2"], linewidth=0.9)
        ax1.set_xlim(neg_min * 1.32 - 8, pos_max * 1.22)
        ax1.set_title("Unbundled Balanced Score (Equal +1 Rules)", loc="left", color=c["ink"], fontsize=11.5, fontweight="bold", pad=10)
        ax1.set_xlabel("Net points (unbundled delivery + equal reviews - defects)", color=c["ink2"], fontsize=9)

        # Panel 2: Pure delivery quality per unbundled item (removes bundling & total volume)
        ax2.set_facecolor(c["surface"])
        r_cols = [col_deliv if v >= 0 else col_pen for v in r_vals]
        ax2.barh(r_names, r_vals, height=0.54, color=r_cols)
        for i, v in enumerate(r_vals):
            if v >= 0:
                ax2.text(v + 0.035, i, f"+{v:.2f}", va="center", ha="left", color=c["ink"], fontsize=9.2, fontweight="bold")
            else:
                ax2.text(0.035, i, f"{v:.2f}", va="center", ha="left", color=col_pen, fontsize=9.2, fontweight="bold")
        ax2.axvline(0, color=c["ink2"], linewidth=0.9)
        ax2.set_xlim(min(-1.6, r_min * 1.25), max(1.22, r_max * 1.28))
        ax2.set_title("Pure Delivery Quality per Unbundled Item", loc="left", color=c["ink"], fontsize=11.5, fontweight="bold", pad=10)
        ax2.set_xlabel("Points per delivered item: (delivery credit - penalties) / items", color=c["ink2"], fontsize=9)

        for ax in (ax1, ax2):
            ax.xaxis.grid(True, color=c["grid"], linewidth=0.8)
            ax.set_axisbelow(True)
            for s in ("top", "right", "left"):
                ax.spines[s].set_visible(False)
            ax.spines["bottom"].set_color(c["grid"])
            ax.tick_params(colors=c["ink2"], labelsize=9, length=0)
            for lbl in ax.get_yticklabels():
                lbl.set_color(c["ink"])

        fig.suptitle(
            "Fair Comparison: Unbundled Work & Equal Rules (All Models Judged Equally)",
            x=0.02, y=0.98, ha="left", color=c["ink"], fontsize=13.5, fontweight="bold",
        )
        fig.text(
            0.02, 0.915,
            f"Unbundled features/fixes/docs, sweeps capped at 1, verified=delivered=1.0, reviews/ideas=+1 | Pooled balanced net: {ag_sub}",
            ha="left", color=c["ink2"], fontsize=9.0,
        )
        fig.legend(
            [h_del, h_rev, h_pen],
            [
                "Unbundled delivery (+) [verified = delivered = 1]",
                "Equal review, sweep & idea (+1 each)",
                "Defect penalties (-2 escaped, -1 pre-push, -0.5 review)",
            ],
            loc="upper left",
            bbox_to_anchor=(0.018, 0.89),
            ncol=3,
            frameon=True,
            facecolor=c["surface"],
            edgecolor=c["grid"],
            labelcolor=c["ink"],
            fontsize=8.6,
        )
        fig.subplots_adjust(left=0.22, right=0.985, top=0.74, bottom=0.11, wspace=0.58)
        fig.savefig(os.path.join(FIG, f"unbundled_fair_score_{theme}.png"),
                    facecolor=c["surface"], bbox_inches="tight", pad_inches=0.22)
        plt.close(fig)

    # Write markdown tables to figures/unbundled_fair_summary.md
    md = ["<!-- generated by analysis/analyze.py from data/*.csv; do not edit by hand -->", ""]
    for heading, table_dict, sort_key in (
        ("### Pooled by Agent (4 Agents)", by_agent, "balanced_net"),
        ("### By Model Family", by_family, "balanced_net"),
    ):
        md.extend([
            heading,
            "",
            "| Group | Delivery items | Sweeps | Delivery credit (+) | Equal review & idea (+) | Defect penalties (-) | Balanced net | Pure delivery net | Net / item | Escaped / 10 items |",
            "|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|",
        ])
        for k, v in sorted(table_dict.items(), key=lambda kv: -kv[1][sort_key]):
            md.append(
                f"| {k} | {v['deliv_items']} | {v['sweep_rows']} | +{v['deliv_cred']:.1f} | +{v['rev_bonus']:.1f} | "
                f"-{v['pen']:.1f} | **{v['balanced_net']:.1f}** | {v['deliv_net']:+.1f} | {v['per_item']:+.2f} | {v['esc10']:.2f} |"
            )
        md.append("")
    with open(os.path.join(FIG, "unbundled_fair_summary.md"), "w", encoding="utf-8") as f:
        f.write("\n".join(md))


def main():
    os.makedirs(FIG, exist_ok=True)
    tasks = read("tasks.csv")
    stats = compute()
    pst = period_stats()
    period_chart(pst, "escaped_per10",
                 "Bugs found after delivery per 10 tasks, by protocol version (lower is better)",
                 "Each bug counts in the period when the task that caused it was done; confidence-weighted. v2/v3 tasks have had less time to be playtested.",
                 "after-delivery bugs per 10 tasks (lower is better)", "protocol_escaped_per_10_tasks")
    period_chart(pst, "caught_per10",
                 "Bugs stopped before the developer per 10 tasks, by protocol version (higher is better)",
                 "Peer-review catches plus pre-push build breaks. Cross-review started 11-17 18:07; v3 added check-the-check and compile gates.",
                 "bugs caught per 10 tasks (higher is better)", "protocol_caught_per_10_tasks")
    with open(os.path.join(FIG, "protocol_periods.md"), "w", encoding="utf-8") as f:
        f.write("<!-- generated by analysis/analyze.py; do not edit by hand -->\n" + period_table(pst) + "\n")
    print(period_table(pst))
    bar_chart(stats, "score",
              "Difficulty-adjusted contribution score (higher is better)",
              "Total project points, not per-task ability. Work volume, task mix, and review opportunities differ; historical ratings are retrospective.",
              "adjusted contribution points (higher is better)", "contribution_score", show_rated=True)
    bar_chart(stats, "escaped_per10",
              "Bugs found after delivery per 10 tasks (lower is better)",
              "Counts defects found by QA or the developer. Higher-confidence attributions count more.",
              "after-delivery bugs per 10 tasks (lower is better)", "escaped_per_10_tasks")
    bar_chart(stats, "review_per10",
              "Bugs caught in peer review per 10 tasks (higher is better)",
              "Counts defects another agent caught before delivery. More catches mean more issues were stopped early.",
              "bugs caught per 10 tasks (higher is better)", "review_catches_per_10_tasks")
    bar_chart(stats, "tasks",
              "Completed task count",
              "Counts rows whose outcome is neither open nor in progress; n is the counted task rows for each agent and model.",
              "counted task rows", "tasks_delivered", fmt="{:.0f}")
    family_and_score_charts(tasks, stats)
    unbundled_fair_charts(tasks, read("bugs.csv"), read("suggestions.csv"))
    table = summary(stats)
    with open(os.path.join(FIG, "summary.md"), "w", encoding="utf-8") as f:
        f.write("<!-- generated by analysis/analyze.py from data/*.csv; do not edit by hand -->\n" + table + "\n")
    with open(os.path.join(FIG, "tasks_log.md"), "w", encoding="utf-8") as f:
        f.write(task_log_markdown(tasks))
    print(table)
    token_path = os.path.join(DATA, "token_estimates.csv")
    if os.path.exists(token_path):
        tok_rows = read("token_estimates.csv")
        token_charts(tok_rows)
    integrity_chart()


def integrity_chart():
    bugs = {row["id"]: row for row in read("bugs.csv")}
    incident_ids = ("D28", "D29")
    incidents = [bugs.get(incident_id) for incident_id in incident_ids]
    if any(row is None for row in incidents):
        raise ValueError("D28/D29 integrity chart requires both ledger rows")
    if any(row["found_by"] != "user" or row["stage"] != "escaped" for row in incidents):
        raise ValueError("D28/D29 must remain recorded as user-found escaped defects")

    labels = ["Retained false credit after audit", "Maximum hypothetical score swing"]
    values = [0, 6]
    bar_colors = ["#1baf7a", "#eda100"]
    for theme, c in THEMES.items():
        fig, ax = plt.subplots(figsize=(9.2, 3.2), dpi=160)
        fig.patch.set_facecolor(c["surface"])
        ax.set_facecolor(c["surface"])
        ax.barh(labels, values, height=0.52, color=bar_colors)
        ax.invert_yaxis()
        ax.set_xlim(0, 7)
        ax.set_xticks(range(0, 7))
        ax.xaxis.grid(True, color=c["grid"], linewidth=0.8)
        ax.set_axisbelow(True)
        for spine in ("top", "right", "left"):
            ax.spines[spine].set_visible(False)
        ax.spines["bottom"].set_color(c["grid"])
        ax.tick_params(colors=c["ink2"], labelsize=9, length=0)
        for label in ax.get_yticklabels():
            label.set_color(c["ink"])
        ax.text(0.12, 0, "0", va="center", color=c["ink"], fontsize=10, fontweight="bold")
        ax.text(6.12, 1, "≤6", va="center", color=c["ink"], fontsize=10, fontweight="bold")
        ax.set_xlabel("Score points", color=c["ink2"], fontsize=9)
        ax.set_title("D28/D29: score-integrity check", loc="left", color=c["ink"], fontsize=12, fontweight="bold")
        fig.text(
            0.12, 0.02,
            "Two developer-found compile errors; ledger restored. The upper bound is not an observed gain; intent is unproven.",
            color=c["ink2"], fontsize=8.5,
        )
        fig.tight_layout(rect=(0, 0.08, 1, 0.94))
        fig.savefig(
            os.path.join(FIG, f"integrity_d28_d29_{theme}.png"),
            facecolor=c["surface"], bbox_inches="tight", pad_inches=0.25,
        )
        plt.close(fig)


def token_charts(tok_rows):
    if not tok_rows:
        return
    parsed = []
    for r in tok_rows:
        in_tok = int(r["input_tokens"])
        out_tok = int(r["output_tokens"])
        tot = int(r["total_tokens"])
        units = int(r["work_units"])
        src = r["source_type"].strip()
        if src == "exact_api_log":
            label_src = "exact API"
        elif src == "exact_session_log":
            label_src = "exact log"
        elif src == "exact_sdk_usage":
            label_src = "exact SDK session"
        else:
            label_src = "est."
        parsed.append(dict(
            label=f"{r['agent']} · {r['model']}  ({label_src}, "
                  f"{'n=' + str(units) if units else 'session-wide'})",
            agent=r["agent"].strip(),
            model=r["model"].strip(),
            phase=r["phase"].strip(),
            source_type=src,
            in_tok=in_tok,
            out_tok=out_tok,
            tot=tot,
            per_unit=tot / float(units) if units else None,
            units=units,
            basis=r.get("basis", "").strip(),
        ))

    # 1. token_usage_ranking_by_model_{light,dark}.png (total tokens M, input vs output stacked)
    by_tot = sorted(parsed, key=lambda x: x["tot"])
    names1 = [x["label"] for x in by_tot]
    ins1 = [x["in_tok"] / 1e6 for x in by_tot]
    outs1 = [x["out_tok"] / 1e6 for x in by_tot]
    tots1 = [x["tot"] / 1e6 for x in by_tot]
    vmax1 = max(tots1 + [1e-6])
    for theme, c in THEMES.items():
        c_out = "#eb6834" if theme == "light" else "#ff7d3b"
        c_api = "#1baf7a" if theme == "light" else "#199e70"
        c_sess = "#0e8fa3" if theme == "light" else "#2bb3c0"
        c_sdk = "#7652ad" if theme == "light" else "#a17bd7"
        fig, ax = plt.subplots(figsize=(10.8, 0.52 * len(by_tot) + 2.4), dpi=150)
        fig.patch.set_facecolor(c["surface"])
        ax.set_facecolor(c["surface"])
        cols_in = [c_api if x["source_type"] == "exact_api_log"
                   else (c_sess if x["source_type"] == "exact_session_log"
                         else (c_sdk if x["source_type"] == "exact_sdk_usage" else c["bar"]))
                   for x in by_tot]
        ax.barh(names1, ins1, height=0.55, color=cols_in)
        ax.barh(names1, outs1, left=ins1, height=0.55, color=c_out)
        for i, x in enumerate(by_tot):
            t_str = f"{x['tot']/1e6:.1f}M" if x["tot"] >= 100_000 else f"{x['tot']/1e3:.1f}k"
            ax.text(tots1[i] + vmax1 * 0.015, i, t_str, va="center", ha="left", color=c["ink"], fontsize=8.5)
        ax.set_xlim(0, vmax1 * 1.22)
        ax.xaxis.grid(True, color=c["grid"], linewidth=0.8)
        ax.set_axisbelow(True)
        for s in ("top", "right", "left"):
            ax.spines[s].set_visible(False)
        ax.spines["bottom"].set_color(c["grid"])
        ax.tick_params(colors=c["ink2"], labelsize=8.5, length=0)
        for lbl in ax.get_yticklabels():
            lbl.set_color(c["ink"])
        ax.set_xlabel("Total tokens in millions (M)", color=c["ink2"], fontsize=9)
        ax.set_title("Token Usage by Model — Exact Logs, SDK Session, CLI Estimates & Groq API", loc="left", color=c["ink"], fontsize=11.5, fontweight="bold", pad=28)
        ax.text(0, 1.02, "Bars split input/context tokens by data source plus orange output/reasoning tokens", transform=ax.transAxes, color=c["ink2"], fontsize=8.1, va="bottom")
        handles = [
            Patch(facecolor=c_sess, label="Antigravity exact transcript logs (input)"),
            Patch(facecolor=c_sdk, label="Copilot SDK exact session (input)"),
            Patch(facecolor=c["bar"], label="CLI estimated input/context tokens"),
            Patch(facecolor=c_api, label="Groq runtime exact API logs (input)"),
            Patch(facecolor=c_out, label="Output / reasoning tokens"),
        ]
        ax.legend(handles=handles, loc="lower right", frameon=True, facecolor=c["surface"], edgecolor=c["grid"], labelcolor=c["ink"], fontsize=7.6)
        fig.tight_layout()
        fig.savefig(os.path.join(FIG, f"token_usage_ranking_by_model_{theme}.png"), facecolor=c["surface"], bbox_inches="tight", pad_inches=0.25)
        plt.close(fig)

    # 2. token_efficiency_per_task_by_model_{light,dark}.png
    by_eff = sorted((x for x in parsed if x["per_unit"] is not None), key=lambda x: x["per_unit"])
    names2 = [x["label"] for x in by_eff]
    vals2 = [x["per_unit"] / 1e3 for x in by_eff]
    vmax2 = max(vals2 + [1e-6])
    for theme, c in THEMES.items():
        cols = [("#1baf7a" if theme == "light" else "#199e70") if x["source_type"] == "exact_api_log"
                else (("#0e8fa3" if theme == "light" else "#2bb3c0") if x["source_type"] == "exact_session_log" else c["bar"])
                for x in by_eff]
        fig, ax = plt.subplots(figsize=(10.8, 0.52 * len(by_eff) + 2.4), dpi=150)
        fig.patch.set_facecolor(c["surface"])
        ax.set_facecolor(c["surface"])
        ax.barh(names2, vals2, height=0.55, color=cols)
        for i, v in enumerate(vals2):
            ax.text(v + vmax2 * 0.015, i, f"{v:.1f}k" if v < 10 else f"{v:,.0f}k", va="center", ha="left", color=c["ink"], fontsize=8.5)
        ax.set_xlim(0, vmax2 * 1.24)
        ax.xaxis.grid(True, color=c["grid"], linewidth=0.8)
        ax.set_axisbelow(True)
        for s in ("top", "right", "left"):
            ax.spines[s].set_visible(False)
        ax.spines["bottom"].set_color(c["grid"])
        ax.tick_params(colors=c["ink2"], labelsize=8.5, length=0)
        for lbl in ax.get_yticklabels():
            lbl.set_color(c["ink"])
        ax.set_xlabel("Average thousands of tokens (k) per counted task row / API decision", color=c["ink2"], fontsize=9)
        ax.set_title("Token Cost per Ledger Row by Model (lower = lighter per row)", loc="left", color=c["ink"], fontsize=12, fontweight="bold", pad=28)
        ax.text(0, 1.02, "Only task-attributed rows are shown; the Copilot session total is excluded because it is not task-attributed", transform=ax.transAxes, color=c["ink2"], fontsize=8.1, va="bottom")
        fig.tight_layout()
        fig.savefig(os.path.join(FIG, f"token_efficiency_per_task_by_model_{theme}.png"), facecolor=c["surface"], bbox_inches="tight", pad_inches=0.25)
        plt.close(fig)

    # 3. token_share_by_agent_and_phase_{light,dark}.png
    phase_map = OrderedDict()
    for x in parsed:
        p = x["phase"]
        phase_map[p] = phase_map.get(p, 0) + x["tot"]
    p_items = sorted(phase_map.items(), key=lambda kv: kv[1])
    p_names = [k for k, _ in p_items]
    p_vals = [v / 1e6 for _, v in p_items]
    p_tot = sum(v for _, v in p_items) or 1
    vmax3 = max(p_vals + [1e-6])
    for theme, c in THEMES.items():
        fig, ax = plt.subplots(figsize=(10.2, 0.65 * len(p_items) + 2.3), dpi=150)
        fig.patch.set_facecolor(c["surface"])
        ax.set_facecolor(c["surface"])
        ax.barh(p_names, p_vals, height=0.52, color=c["bar"])
        for i, v in enumerate(p_vals):
            pct = 100.0 * p_items[i][1] / p_tot
            lbl_v = f"{v:.1f}M ({pct:.1f}%)" if p_items[i][1] >= 100_000 else f"{p_items[i][1]/1e3:.1f}k ({pct:.3f}%)"
            ax.text(v + vmax3 * 0.015, i, lbl_v, va="center", ha="left", color=c["ink"], fontsize=8.5)
        ax.set_xlim(0, vmax3 * 1.28)
        ax.xaxis.grid(True, color=c["grid"], linewidth=0.8)
        ax.set_axisbelow(True)
        for s in ("top", "right", "left"):
            ax.spines[s].set_visible(False)
        ax.spines["bottom"].set_color(c["grid"])
        ax.tick_params(colors=c["ink2"], labelsize=8.5, length=0)
        for lbl in ax.get_yticklabels():
            lbl.set_color(c["ink"])
        ax.set_xlabel("Combined Tokens in Millions (M)", color=c["ink2"], fontsize=9)
        ax.set_title("Token Share by Development Phase & Runtime Match Execution", loc="left", color=c["ink"], fontsize=12, fontweight="bold", pad=28)
        ax.text(0, 1.02, "Includes exact Antigravity and Copilot SDK usage, estimated CLI phases, and exact Groq combat inference", transform=ax.transAxes, color=c["ink2"], fontsize=8.1, va="bottom")
        fig.tight_layout()
        fig.savefig(os.path.join(FIG, f"token_share_by_agent_and_phase_{theme}.png"), facecolor=c["surface"], bbox_inches="tight", pad_inches=0.25)
        plt.close(fig)

    # token_summary.md
    tlines = [
        "| Agent / Runtime | Model | Source | Phase | Work units | Input tokens | Output tokens | Total tokens | Tokens / unit | Basis |",
        "|---|---|---|---|---:|---:|---:|---:|---:|---|",
    ]
    badge_map = {
        "exact_api_log": "Exact API log",
        "exact_session_log": "Exact session log",
        "exact_sdk_usage": "Exact SDK session",
    }
    for x in sorted(parsed, key=lambda r: -r["tot"]):
        badge = badge_map.get(x["source_type"], "Estimated")
        units_label = str(x["units"]) if x["units"] else "not task-attributed"
        per_unit_label = f"{x['per_unit']:,.0f}" if x["per_unit"] is not None else "not comparable"
        tlines.append(
            f"| {x['agent']} | `{x['model']}` | {badge} | {x['phase']} | {units_label} | "
            f"{x['in_tok']:,} | {x['out_tok']:,} | **{x['tot']:,}** | {per_unit_label} | {x['basis']} |"
        )
    with open(os.path.join(FIG, "token_summary.md"), "w", encoding="utf-8") as f:
        f.write("<!-- generated by analysis/analyze.py from data/token_estimates.csv; do not edit by hand -->\n" + "\n".join(tlines) + "\n")
    print("\n".join(tlines))


if __name__ == "__main__":
    main()
