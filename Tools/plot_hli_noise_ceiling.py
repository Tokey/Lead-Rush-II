"""Plot HumanFitted HLI_2 per iteration against run-to-run noise and the human's own (fair) score.

Reads the iteration results in Logs/LR2_HLI_SelfImprove (iterN.json or iterN_four_map_candidate.json) and the
fair human ceiling cache written by eval_hli_v2_sim.py (fair_human_ceiling.json), and writes a light and a dark PNG:
    Docs/Research/Tokey_4_3hjH_Analysis/04_hli_noise_and_human_ceiling_{light,dark}.png

Usage: py -3 Tools/plot_hli_noise_ceiling.py [--first 15] [--noise-last 27] [--dec10-first 27]
"""
import argparse
import json
import re
import sys
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
import numpy as np  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))
from Tools import clay_style  # noqa: E402

HLI_DIR = ROOT / "Logs" / "LR2_HLI_SelfImprove"
OUT_DIR = ROOT / "Docs" / "Research" / "Tokey_4_3hjH_Analysis"


def load_runs(first):
    runs = {}
    for p in HLI_DIR.glob("iter*.json"):
        m = re.fullmatch(r"iter(\d+)(_four_map_candidate)?\.json", p.name)
        if not m or int(m.group(1)) < first:
            continue
        d = json.loads(p.read_text(encoding="utf-8"))
        g = d.get("groups", {}).get("HumanFitted", {})
        h = g.get("hli_v2", {}).get("hli")
        if h is None:
            continue
        n = int(m.group(1))
        # A four-map candidate file wins over an older single file with the same number.
        if n not in runs or m.group(2):
            runs[n] = float(h)
    return dict(sorted(runs.items()))


def plot(runs, ceiling, noise_last, dec10_first, mode, out):
    t = clay_style.apply(mode)
    fig, ax = plt.subplots(figsize=(9.6, 5.4), dpi=170, facecolor=t["surface"])

    xs = np.array(list(runs.keys()))
    ys = np.array(list(runs.values()))
    x0, x1 = xs.min() - 0.6, xs.max() + 0.6

    # Human's own score: 6 whole-match splits of the reference session (range wash + mean hairline).
    ax.axhspan(ceiling["min"], ceiling["max"], color=t["band"], alpha=0.55, lw=0, zorder=0)
    ax.axhline(ceiling["mean"], color=t["ink2"], lw=1.0, zorder=1)

    # Run-to-run spread of the earlier runs (mean +/- SD), as a wash of the series hue.
    base = np.array([v for k, v in runs.items() if k <= noise_last])
    mu, sd = float(base.mean()), float(base.std(ddof=1))
    ax.axhspan(mu - sd, mu + sd, xmin=0, xmax=1, color=t["perf"], alpha=0.10, lw=0, zorder=0)

    # Target, the one dashed line (a threshold, not a grid line).
    ax.axhline(90.0, color=t["thresh_good"], lw=1.1, ls=(0, (4, 3)), zorder=1)

    old = xs < dec10_first
    ax.plot(xs, ys, color=t["spine"], lw=1.0, zorder=2, solid_capstyle="round")
    ax.scatter(xs[old], ys[old], s=56, marker="o", color=t["perf"], edgecolors=t["surface"], linewidths=1.5, zorder=3,
               label=f"Dec 7-9 runs (iter{xs[old].min()}-{xs[old].max()})")
    if (~old).any():
        ax.scatter(xs[~old], ys[~old], s=68, marker="D", color=t["series"][4][0], edgecolors=t["surface"], linewidths=1.5,
                   zorder=4, label=f"Dec 10 runs (iter{xs[~old].min()}-{xs[~old].max()})")

    # Selective direct labels: the top of the spread and every Dec 10 run.
    top = int(xs[np.argmax(ys)])
    ax.annotate(f"{runs[top]:.1f}  iter{top}, top of the spread", (top, runs[top]), xytext=(8, 4),
                textcoords="offset points", color=t["ink"], fontsize=9, va="bottom")
    for x, y in zip(xs[~old], ys[~old]):
        ax.annotate(f"{y:.1f}", (x, y), xytext=(0, 9), textcoords="offset points", ha="center", color=t["ink"],
                    fontsize=9, fontweight="bold")

    ax.text(x0 + 0.15, 90.0 + 0.35, "90% target", color=t["thresh_good"], fontsize=9, va="bottom")
    # The band label sits over runs that stay inside the band, clear of the iter17-20 peaks.
    label_x = xs.min() + 0.55 * (noise_last - xs.min())
    ax.text(label_x, mu + sd + 0.3, f"iter{xs.min()}-{noise_last}: {mu:.1f} ± {sd:.1f} (mean ± SD)",
            color=t["ink2"], fontsize=9, va="bottom")
    ax.text(x0 + 0.15, ceiling["mean"] - 0.35,
            f"Human scored against his other matches: {ceiling['mean']:.1f} (range {ceiling['min']:.0f}-{ceiling['max']:.0f})",
            color=t["ink2"], fontsize=9, va="top")

    clay_style.style_ax(
        ax, mode,
        xlabel="Iteration",
        ylabel="HLI_2 (%)",
        xlim=(x0, x1),
        ylim=(60, 93),
    )
    ax.set_xticks(xs)
    ax.set_xticklabels([str(int(v)) for v in xs])
    ax.set_yticks(range(60, 95, 5))

    clay_style.style_legend(ax, mode, loc="lower right", fontsize=9)

    fig.text(0.065, 0.955, "Fitted bot HLI_2 per run, against run-to-run noise and the human's own score",
             color=t["ink"], fontsize=12.5, fontweight="bold", ha="left")
    fig.text(0.065, 0.915,
             "HumanFitted (TOKEY FIT) vs 4_Tokey_3hjH, four 120 s FFA maps per run. A run 2 points higher is not yet a better bot.",
             color=t["ink2"], fontsize=9.5, ha="left")
    fig.text(0.065, 0.045,
             "Grey band: the human's 12 matches split 6 against 6 three ways, each way in both directions (6 scores).",
             color=t["ink2"], fontsize=8, ha="left")
    fig.text(0.065, 0.015,
             "iter27-28: current code + v17 fit. iter29: honest large-flick overshoot. iter30: also no 22-58 ms unprimed reactions.",
             color=t["ink2"], fontsize=8, ha="left")
    fig.subplots_adjust(left=0.065, right=0.98, top=0.86, bottom=0.17)
    clay_style.save(fig, out, theme=mode, pad_inches=0.12)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--first", type=int, default=15)
    ap.add_argument("--noise-last", type=int, default=27)
    ap.add_argument("--dec10-first", type=int, default=27)
    args = ap.parse_args()
    runs = load_runs(args.first)
    ceiling = json.loads((HLI_DIR / "fair_human_ceiling.json").read_text(encoding="utf-8"))
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    for mode in ("light", "dark"):
        out = OUT_DIR / f"04_hli_noise_and_human_ceiling_{mode}.png"
        plot(runs, ceiling, args.noise_last, args.dec10_first, mode, out)
        print("wrote", out.relative_to(ROOT))
    print("runs:", ", ".join(f"{k}={v:.2f}" for k, v in runs.items()))


if __name__ == "__main__":
    main()
