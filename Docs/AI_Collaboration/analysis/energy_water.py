#!/usr/bin/env python3
"""
Electricity and water footprint estimate for Lead Rush II AI development (B208).

Reads ../data/token_estimates.csv and ../data/antigravity_usage.csv (read-only) and writes:
  - ../figures/energy_water_per_model_{light,dark}.png
  - ../figures/energy_water_breakdown_{light,dark}.png
  - ../figures/energy_water_summary.md

Methodology:
  Separates token usage into fresh input prefill, KV-cache read, and output decode,
  applies model-class multipliers and published Low / Central / High per-token IT energy
  coefficients, datacenter PUE, and Scope-1 (on-site cooling) + Scope-2 (grid electricity)
  water usage effectiveness (WUE) factors.
"""
import csv
import os
import re
import sys
from collections import defaultdict

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
import numpy as np  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
REPO_ROOT = os.path.dirname(os.path.dirname(ROOT))
if REPO_ROOT not in sys.path:
    sys.path.insert(0, REPO_ROOT)
from Tools import clay_style  # noqa: E402

DATA = os.path.join(ROOT, "data")
FIG = os.path.join(ROOT, "figures")

# Published parameter scenarios (Low / Central / High)
# IT energy (Wh per 1,000 tokens, base frontier class), PUE, and WUE (L / kWh)
SCENARIOS = {
    "low": dict(
        wh_out_1k=0.40,
        wh_in_fresh_1k=0.06,
        wh_in_cache_1k=0.008,
        pue=1.09,
        wue_direct=0.30,
        wue_indirect=1.50,
    ),
    "central": dict(
        wh_out_1k=1.00,
        wh_in_fresh_1k=0.15,
        wh_in_cache_1k=0.020,
        pue=1.15,
        wue_direct=1.10,
        wue_indirect=3.10,
    ),
    "high": dict(
        wh_out_1k=2.50,
        wh_in_fresh_1k=0.35,
        wh_in_cache_1k=0.050,
        pue=1.25,
        wue_direct=1.80,
        wue_indirect=4.50,
    ),
}

MODEL_CLASS_MULT = {
    "claude-opus-5-5": 1.00,
    "claude-opus-5-5-high": 1.00,
    "claude-opus-5-5-medium": 0.90,
    "gemini-4-neon-xhigh": 1.00,
    "gemini-4-carbon-high": 1.00,
    "gemini-4-hydrogen-high": 1.00,
    "gpt-6": 1.00,
    "gpt-5.6-luna": 1.00,
    "gemini-4-hydrogen": 0.75,
    "orchestrator-neon": 0.75,
    "argon": 0.75,
    "argon/hydrogen": 0.75,
    "openai/gpt-oss-20b": 0.15,
}


def read_csv(name):
    with open(os.path.join(DATA, name), newline="", encoding="utf-8") as f:
        return list(csv.DictReader(f))


def load_ag_splits():
    splits = defaultdict(lambda: [0, 0, 0])  # fresh, cache, total_in
    for r in read_csv("antigravity_usage.csv"):
        m = r["normalized_model"].strip()
        splits[m][0] += int(r["fresh_input_tokens"])
        splits[m][1] += int(r["cache_read_tokens"])
        splits[m][2] += int(r["input_tokens"])
    return splits


def resolve_token_splits(rows, ag_splits):
    # Compute empirical cache-read share across exact coding-agent logs
    exact_fresh = 0
    exact_cache = 0
    parsed = []

    for r in rows:
        agent = r["agent"].strip()
        model = r["model"].strip()
        source_type = r["source_type"].strip()
        in_tok = int(r["input_tokens"])
        out_tok = int(r["output_tokens"])
        tot_tok = int(r["total_tokens"])
        basis = r.get("basis", "")

        if source_type == "exact_session_log" and model in ag_splits and ag_splits[model][2] == in_tok:
            fresh_in, cache_in, _ = ag_splits[model]
            exact_fresh += fresh_in
            exact_cache += cache_in
            split_kind = "exact_log"
        elif source_type == "exact_sdk_usage":
            m_cache = re.search(r"([\d,]+)\s+cache-read", basis)
            cache_in = int(m_cache.group(1).replace(",", "")) if m_cache else int(round(in_tok * 0.90))
            fresh_in = max(0, in_tok - cache_in)
            exact_fresh += fresh_in
            exact_cache += cache_in
            split_kind = "exact_log"
        elif source_type == "exact_api_log":
            fresh_in = in_tok
            cache_in = 0
            split_kind = "exact_no_cache"
        else:
            fresh_in = None
            cache_in = None
            split_kind = "estimated"

        parsed.append(dict(
            agent=agent,
            model=model,
            source_type=source_type,
            phase=r["phase"].strip(),
            work_units=int(r["work_units"]),
            input_tokens=in_tok,
            fresh_input_tokens=fresh_in,
            cache_read_tokens=cache_in,
            output_tokens=out_tok,
            total_tokens=tot_tok,
            split_kind=split_kind,
        ))

    empirical_cache_share = exact_cache / max(1, exact_fresh + exact_cache)
    for item in parsed:
        if item["fresh_input_tokens"] is None:
            cache_in = int(round(item["input_tokens"] * empirical_cache_share))
            item["cache_read_tokens"] = cache_in
            item["fresh_input_tokens"] = item["input_tokens"] - cache_in

    return parsed, empirical_cache_share


def compute_row_footprint(row):
    mult = MODEL_CLASS_MULT.get(row["model"], 1.0)
    out = {}
    for scen, p in SCENARIOS.items():
        wh_decode = (row["output_tokens"] / 1000.0) * p["wh_out_1k"] * mult
        wh_prefill = (row["fresh_input_tokens"] / 1000.0) * p["wh_in_fresh_1k"] * mult
        wh_cache = (row["cache_read_tokens"] / 1000.0) * p["wh_in_cache_1k"] * mult
        wh_it = wh_decode + wh_prefill + wh_cache
        wh_total = wh_it * p["pue"]
        wh_pue = wh_total - wh_it
        kwh_total = wh_total / 1000.0

        water_direct_l = kwh_total * p["wue_direct"]
        water_indirect_l = kwh_total * p["wue_indirect"]
        water_total_l = water_direct_l + water_indirect_l

        wh_it_nocache = wh_decode + wh_prefill
        kwh_nocache = (wh_it_nocache * p["pue"]) / 1000.0
        water_direct_nocache = kwh_nocache * p["wue_direct"]
        water_total_nocache = kwh_nocache * (p["wue_direct"] + p["wue_indirect"])

        out[scen] = dict(
            kwh_decode=wh_decode / 1000.0,
            kwh_prefill=wh_prefill / 1000.0,
            kwh_cache=wh_cache / 1000.0,
            kwh_pue=wh_pue / 1000.0,
            kwh_it=wh_it / 1000.0,
            kwh_total=kwh_total,
            water_direct_l=water_direct_l,
            water_indirect_l=water_indirect_l,
            water_total_l=water_total_l,
            kwh_nocache=kwh_nocache,
            water_direct_nocache=water_direct_nocache,
            water_total_nocache=water_total_nocache,
        )
    return out


def aggregate_models(rows):
    grouped = {}
    for r in rows:
        is_est = r["split_kind"] == "estimated"
        label = f"{r['agent']} · {r['model']}" + ("*" if is_est else "")
        if label not in grouped:
            grouped[label] = dict(
                label=label,
                agent=r["agent"],
                model=r["model"],
                estimated=is_est,
                fresh_in=0,
                cache_in=0,
                out=0,
                total_tok=0,
                scenarios={s: defaultdict(float) for s in SCENARIOS},
            )
        g = grouped[label]
        g["fresh_in"] += r["fresh_input_tokens"]
        g["cache_in"] += r["cache_read_tokens"]
        g["out"] += r["output_tokens"]
        g["total_tok"] += r["total_tokens"]
        fp = compute_row_footprint(r)
        for s, vals in fp.items():
            for k, v in vals.items():
                g["scenarios"][s][k] += v

    items = list(grouped.values())
    items.sort(key=lambda x: x["scenarios"]["central"]["kwh_total"], reverse=True)
    return items


def compute_totals(items):
    totals = {s: defaultdict(float) for s in SCENARIOS}
    tok_totals = dict(fresh_in=0, cache_in=0, out=0, total_tok=0)
    for it in items:
        tok_totals["fresh_in"] += it["fresh_in"]
        tok_totals["cache_in"] += it["cache_in"]
        tok_totals["out"] += it["out"]
        tok_totals["total_tok"] += it["total_tok"]
        for s, d in it["scenarios"].items():
            for k, v in d.items():
                totals[s][k] += v
    return totals, tok_totals


def plot_per_model(items, totals, theme_name):
    t = clay_style.apply(theme_name)
    bars_pal = clay_style.bar_colors(theme_name)
    ordered = list(reversed(items))
    labels = [it["label"] for it in ordered]
    y = np.arange(len(ordered))

    e_low = np.array([it["scenarios"]["low"]["kwh_total"] for it in ordered])
    e_cen = np.array([it["scenarios"]["central"]["kwh_total"] for it in ordered])
    e_high = np.array([it["scenarios"]["high"]["kwh_total"] for it in ordered])

    w_dir_cen = np.array([it["scenarios"]["central"]["water_direct_l"] for it in ordered])
    w_ind_cen = np.array([it["scenarios"]["central"]["water_indirect_l"] for it in ordered])
    w_tot_low = np.array([it["scenarios"]["low"]["water_total_l"] for it in ordered])
    w_tot_cen = np.array([it["scenarios"]["central"]["water_total_l"] for it in ordered])
    w_tot_high = np.array([it["scenarios"]["high"]["water_total_l"] for it in ordered])

    fig, (ax1, ax2) = plt.subplots(1, 2, figsize=(15.5, 7.0), sharey=True)

    # Panel 1: Electricity
    ax1.barh(y, e_cen, height=0.62, color=bars_pal[0], edgecolor=t["spine"], linewidth=0.6, label="Central Estimate")
    ax1.errorbar(
        e_cen, y,
        xerr=[np.maximum(0.0, e_cen - e_low), np.maximum(0.0, e_high - e_cen)],
        fmt="none", ecolor=t["ink"], elinewidth=1.3, capsize=3,
        label="Low–High Range",
    )
    e_max = float(np.max(e_high))
    for i, (c, lo, hi) in enumerate(zip(e_cen, e_low, e_high)):
        if c >= 0.05:
            txt = f"{c:.2f} kWh [{lo:.2f}–{hi:.2f}]"
        else:
            txt = f"{c * 1000:.1f} Wh"
        ax1.text(hi + e_max * 0.015, i, txt, va="center", ha="left", fontsize=8.5, color=t["ink"])

    ax1.set_yticks(y)
    ax1.set_yticklabels(labels)
    clay_style.style_ax(
        ax1, theme_name,
        xlabel="Electricity (kWh)",
        xlim=(0, e_max * 1.32),
        panel_title="Electricity Use per Model",
    )
    clay_style.style_legend(ax1, theme_name, loc="lower right", fontsize=9)

    # Panel 2: Water
    ax2.barh(y, w_dir_cen, height=0.62, color=bars_pal[1], hatch=clay_style.HATCHES[0],
             edgecolor=t["spine"], linewidth=0.6, label="Direct Cooling (Scope 1)")
    ax2.barh(y, w_ind_cen, left=w_dir_cen, height=0.62, color=bars_pal[0], hatch=clay_style.HATCHES[1],
             edgecolor=t["spine"], linewidth=0.6, label="Indirect Grid (Scope 2)")
    ax2.errorbar(
        w_tot_cen, y,
        xerr=[np.maximum(0.0, w_tot_cen - w_tot_low), np.maximum(0.0, w_tot_high - w_tot_cen)],
        fmt="none", ecolor=t["ink"], elinewidth=1.3, capsize=3,
        label="Total Low–High Range",
    )
    w_max = float(np.max(w_tot_high))
    for i, (d, tot, hi) in enumerate(zip(w_dir_cen, w_tot_cen, w_tot_high)):
        if tot >= 0.5:
            txt = f"{tot:.1f} L ({d:.1f} L direct)"
        else:
            txt = f"{tot * 1000:.0f} mL"
        ax2.text(hi + w_max * 0.015, i, txt, va="center", ha="left", fontsize=8.5, color=t["ink"])

    clay_style.style_ax(
        ax2, theme_name,
        xlabel="Water Footprint (L)",
        xlim=(0, w_max * 1.35),
        panel_title="Water Consumption per Model",
    )
    clay_style.style_legend(ax2, theme_name, loc="lower right", fontsize=9)

    fig.tight_layout()
    out_path = os.path.join(FIG, f"energy_water_per_model_{theme_name}.png")
    clay_style.save(fig, out_path, theme=theme_name)


def plot_breakdown(totals, theme_name):
    t = clay_style.apply(theme_name)
    bars_pal = clay_style.bar_colors(theme_name)
    fig, (ax1, ax2) = plt.subplots(1, 2, figsize=(14.5, 5.4))

    # Left panel: Stacked Electricity breakdown across Low / Central / High
    scen_keys = ["low", "central", "high"]
    scen_labels = ["Low\n(Efficient / Low PUE)", "Central\n(Baseline)", "High\n(Conservative / High PUE)"]
    x = np.arange(len(scen_keys))

    dec = np.array([totals[s]["kwh_decode"] for s in scen_keys])
    pre = np.array([totals[s]["kwh_prefill"] for s in scen_keys])
    cac = np.array([totals[s]["kwh_cache"] for s in scen_keys])
    pue = np.array([totals[s]["kwh_pue"] for s in scen_keys])
    tot = dec + pre + cac + pue

    w = 0.52
    ax1.bar(x, dec, width=w, color=bars_pal[4], hatch=clay_style.HATCHES[0], edgecolor=t["spine"], linewidth=0.6, label="Output Decode")
    ax1.bar(x, pre, width=w, bottom=dec, color=bars_pal[0], hatch=clay_style.HATCHES[1], edgecolor=t["spine"], linewidth=0.6, label="Fresh Input Prefill")
    ax1.bar(x, cac, width=w, bottom=dec + pre, color=bars_pal[1], hatch=clay_style.HATCHES[2], edgecolor=t["spine"], linewidth=0.6, label="KV-Cache Read")
    ax1.bar(x, pue, width=w, bottom=dec + pre + cac, color=bars_pal[2], hatch=clay_style.HATCHES[3], edgecolor=t["spine"], linewidth=0.6, label="Datacenter PUE Overhead")

    y_max = float(np.max(tot))
    for i, val in enumerate(tot):
        ax1.text(i, val + y_max * 0.02, f"{val:.2f} kWh", ha="center", va="bottom", fontsize=10, fontweight="bold", color=t["ink"])

    ax1.set_xticks(x)
    ax1.set_xticklabels(scen_labels)
    clay_style.style_ax(
        ax1, theme_name,
        xlabel="Scenario",
        ylabel="Whole-Project Electricity (kWh)",
        ylim=(0, y_max * 1.22),
        panel_title="Electricity by Operation",
    )
    clay_style.style_legend(ax1, theme_name, loc="upper left", fontsize=9)

    # Right panel: Everyday equivalents (Central + Low-High brackets)
    eq_labels = [
        "10-min Shower (~65 L)\n[Total Direct+Grid Water]",
        "10-min Shower (~65 L)\n[Direct Cooling Water Only]",
        "75 kWh EV Battery Charge\n[Total Electricity]",
        "Avg US Home Day (29 kWh)\n[Total Electricity]",
    ]
    eq_cen = np.array([
        totals["central"]["water_total_l"] / 65.0,
        totals["central"]["water_direct_l"] / 65.0,
        totals["central"]["kwh_total"] / 75.0,
        totals["central"]["kwh_total"] / 29.0,
    ])
    eq_low = np.array([
        totals["low"]["water_total_l"] / 65.0,
        totals["low"]["water_direct_l"] / 65.0,
        totals["low"]["kwh_total"] / 75.0,
        totals["low"]["kwh_total"] / 29.0,
    ])
    eq_high = np.array([
        totals["high"]["water_total_l"] / 65.0,
        totals["high"]["water_direct_l"] / 65.0,
        totals["high"]["kwh_total"] / 75.0,
        totals["high"]["kwh_total"] / 29.0,
    ])
    eq_colors = [bars_pal[0], bars_pal[1], bars_pal[2], bars_pal[4]]
    ey = np.arange(len(eq_labels))

    ax2.barh(ey, eq_cen, height=0.55, color=eq_colors, edgecolor=t["spine"], linewidth=0.6)
    ax2.errorbar(
        eq_cen, ey,
        xerr=[np.maximum(0.0, eq_cen - eq_low), np.maximum(0.0, eq_high - eq_cen)],
        fmt="none", ecolor=t["ink"], elinewidth=1.4, capsize=3,
    )
    eq_max = float(np.max(eq_high))
    for i, (c, lo, hi) in enumerate(zip(eq_cen, eq_low, eq_high)):
        ax2.text(hi + eq_max * 0.02, i, f"{c:.2f}x [{lo:.2f}–{hi:.2f}]", va="center", ha="left", fontsize=9, color=t["ink"])

    ax2.set_yticks(ey)
    ax2.set_yticklabels(eq_labels)
    tok_b = totals.get("_total_tok_b", 1.75)
    clay_style.style_ax(
        ax2, theme_name,
        xlabel="Equivalent Count (count)",
        xlim=(0, eq_max * 1.35),
        panel_title=f"Everyday Equivalents ({tok_b:.2f}B Tokens)",
    )

    fig.tight_layout()
    out_path = os.path.join(FIG, f"energy_water_breakdown_{theme_name}.png")
    clay_style.save(fig, out_path, theme=theme_name)


def write_summary_md(items, totals, tok_totals, empirical_cache_share):
    lines = [
        "# AI Electricity & Water Footprint Summary (B208)",
        "",
        "<!-- generated by analysis/energy_water.py from data/token_estimates.csv & data/antigravity_usage.csv -->",
        "",
        f"- **Data coverage:** `data/token_estimates.csv` through **2026-12-02** (**{tok_totals['total_tok']:,} total tokens**: {tok_totals['fresh_in']:,} fresh input + {tok_totals['cache_in']:,} KV-cache read + {tok_totals['out']:,} output). Dec 7–13 sessions are not yet tallied in `token_estimates.csv`.",
        f"- **Empirical coding-agent cache-read share:** **{empirical_cache_share * 100:.1f}%** of input tokens across exact Antigravity & Copilot SDK logs (applied to the 4 estimated coding-agent rows).",
        f"- **Whole-project electricity (IT × PUE):** **{totals['central']['kwh_total']:.2f} kWh** (range **{totals['low']['kwh_total']:.2f} – {totals['high']['kwh_total']:.2f} kWh**; ~{totals['central']['kwh_total']/29.0:.2f} avg US home-days).",
        f"- **Whole-project water (Scope 1 Direct cooling):** **{totals['central']['water_direct_l']:.1f} L** (range **{totals['low']['water_direct_l']:.1f} – {totals['high']['water_direct_l']:.1f} L**).",
        f"- **Whole-project water (Scope 1 + Scope 2 Grid):** **{totals['central']['water_total_l']:.1f} L** (range **{totals['low']['water_total_l']:.1f} – {totals['high']['water_total_l']:.1f} L**; ~{totals['central']['water_total_l']/65.0:.2f} × 10-min showers).",
        "",
        "## Per-Model Estimates (Sorted by Central Electricity)",
        "",
        "| Agent · Model | Fresh In | Cache-Read In | Output | Central kWh [Low–High] | Direct Water L [Low–High] | Total Water L [Low–High] |",
        "|---|---:|---:|---:|---:|---:|---:|",
    ]

    for it in items:
        c = it["scenarios"]["central"]
        lo = it["scenarios"]["low"]
        hi = it["scenarios"]["high"]
        lines.append(
            f"| {it['label']} | {it['fresh_in']:,} | {it['cache_in']:,} | {it['out']:,} | "
            f"**{c['kwh_total']:.2f}** [{lo['kwh_total']:.2f}–{hi['kwh_total']:.2f}] | "
            f"{c['water_direct_l']:.1f} [{lo['water_direct_l']:.1f}–{hi['water_direct_l']:.1f}] | "
            f"**{c['water_total_l']:.1f}** [{lo['water_total_l']:.1f}–{hi['water_total_l']:.1f}] |"
        )

    lines.extend([
        f"| **TOTAL (All Models)** | **{tok_totals['fresh_in']:,}** | **{tok_totals['cache_in']:,}** | **{tok_totals['out']:,}** | "
        f"**{totals['central']['kwh_total']:.2f}** [{totals['low']['kwh_total']:.2f}–{totals['high']['kwh_total']:.2f}] | "
        f"**{totals['central']['water_direct_l']:.1f}** [{totals['low']['water_direct_l']:.1f}–{totals['high']['water_direct_l']:.1f}] | "
        f"**{totals['central']['water_total_l']:.1f}** [{totals['low']['water_total_l']:.1f}–{totals['high']['water_total_l']:.1f}] |",
        "",
        "## Sensitivity Case: Zero KV-Cache Read Energy (`wh_in_cache_1k = 0`)",
        "",
        f"- **Electricity (IT x PUE, zero cache-read term):** **{totals['central']['kwh_nocache']:.2f} kWh** "
        f"(range **{totals['low']['kwh_nocache']:.2f} to {totals['high']['kwh_nocache']:.2f} kWh**; "
        f"delta vs baseline central: **{totals['central']['kwh_nocache'] - totals['central']['kwh_total']:+.2f} kWh**, "
        f"{((totals['central']['kwh_nocache'] / max(1e-9, totals['central']['kwh_total'])) - 1.0) * 100:.1f} %).",
        f"- **Water (Scope 1 Direct cooling, zero cache-read term):** **{totals['central']['water_direct_nocache']:.1f} L** "
        f"(range **{totals['low']['water_direct_nocache']:.1f} to {totals['high']['water_direct_nocache']:.1f} L**).",
        f"- **Water (Scope 1 + Scope 2 Grid, zero cache-read term):** **{totals['central']['water_total_nocache']:.1f} L** "
        f"(range **{totals['low']['water_total_nocache']:.1f} to {totals['high']['water_total_nocache']:.1f} L**).",
        "",
        "## Methodology & Parameter Bounds",
        "",
        "| Parameter | Low | Central | High | Reference Basis / Assumption |",
        "|---|---:|---:|---:|---|",
        "| Output decode IT energy (`Wh / 1k tok`, 1.0x class) | 0.40 | 1.00 | 2.50 | Epoch AI (2025); Jegham et al. (2025, arXiv:2505.09598); Elsworth et al. (2025, arXiv:2508.15734) |",
        "| Fresh input prefill IT energy (`Wh / 1k tok`, 1.0x class) | 0.06 | 0.15 | 0.35 | Modeled assumption: prefill compute vs KV-bound decode scaling (6.7 to 7.1x cheaper per token than decode) |",
        "| KV-cache read IT energy (`Wh / 1k tok`, 1.0x class) | 0.008 | 0.020 | 0.050 | Modeled assumption: memory-bandwidth read cost of cached context (7.0 to 7.5x cheaper than fresh prefill) |",
        "| Model-class energy multipliers | 0.15 | 0.75-0.90 | 1.00 | Modeled assumption relative to 1.00x frontier class (0.90x medium, 0.75x small/fast, 0.15x 20B) |",
        "| Datacenter PUE | 1.09 | 1.15 | 1.25 | Google Environmental Report (2024, 1.09 fleet); Microsoft / AWS sustainability reports (2024-2025); conservative high assumption (1.25) |",
        "| Direct cooling WUE (`L / kWh`, Scope 1) | 0.30 | 1.10 | 1.80 | Li et al. (2023, arXiv:2304.03271); Elsworth et al. (2025, arXiv:2508.15734) |",
        "| Indirect grid WUE (`L / kWh`, Scope 2) | 1.50 | 3.10 | 4.50 | Li et al. (2023, arXiv:2304.03271) US grid electricity water intensity range |",
        "",
        "*`*` indicates rows whose token counts in `token_estimates.csv` are estimates rather than direct API/SDK transcript logs.*",
    ])

    out_md = os.path.join(FIG, "energy_water_summary.md")
    with open(out_md, "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")


def main():
    os.makedirs(FIG, exist_ok=True)
    rows = read_csv("token_estimates.csv")
    ag_splits = load_ag_splits()
    parsed, empirical_cache_share = resolve_token_splits(rows, ag_splits)
    items = aggregate_models(parsed)
    totals, tok_totals = compute_totals(items)
    totals["_total_tok_b"] = tok_totals["total_tok"] / 1e9

    for theme in ("light", "dark"):
        plot_per_model(items, totals, theme)
        plot_breakdown(totals, theme)

    write_summary_md(items, totals, tok_totals, empirical_cache_share)

    print(
        f"B208 OK | tokens={tok_totals['total_tok']:,} | cache_share={empirical_cache_share*100:.2f}% | "
        f"kWh={totals['central']['kwh_total']:.2f} [{totals['low']['kwh_total']:.2f}-{totals['high']['kwh_total']:.2f}] | "
        f"Direct_L={totals['central']['water_direct_l']:.1f} [{totals['low']['water_direct_l']:.1f}-{totals['high']['water_direct_l']:.1f}] | "
        f"Total_L={totals['central']['water_total_l']:.1f} [{totals['low']['water_total_l']:.1f}-{totals['high']['water_total_l']:.1f}]"
    )


if __name__ == "__main__":
    main()
