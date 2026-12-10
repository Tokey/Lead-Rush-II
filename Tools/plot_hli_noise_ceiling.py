"""Plot HumanFitted HLI_2 per iteration against run-to-run noise and the human's own (fair) score.

Reads the iteration results in Logs/LR2_HLI_SelfImprove (iterN.json or iterN_four_map_candidate.json) and the
fair human ceiling cache written by eval_hli_v2_sim.py (fair_human_ceiling.json), and writes a light and a dark PNG:
    Docs/Research/Tokey_4_3hjH_Analysis/04_hli_noise_and_human_ceiling_{light,dark}.png

Usage: py -3 Tools/plot_hli_noise_ceiling.py [--first 15] [--noise-last 27] [--dec10-first 27]
"""
import argparse
import json
import re
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
import numpy as np  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
HLI_DIR = ROOT / "Logs" / "LR2_HLI_SelfImprove"
OUT_DIR = ROOT / "Docs" / "Research" / "Tokey_4_3hjH_Analysis"

# Reference palette (dataviz skill): categorical slots 1-2, chrome and ink, per mode. Validated with
# validate_palette.js: light "#257de0,#f47230" passes (orange is below 3:1, so its points carry direct labels),
# dark "#338ced,#e76624" passes.
THEMES = {
    "light": dict(surface="#ffffff", ink="#191919", ink2="#666666", grid="#e7e7e7", base="#c2c2c2",
                  s1="#257de0", s2="#f47230", human="#191919", human_alpha=0.06, band_alpha=0.10),
    "dark": dict(surface="#191919", ink="#efefef", ink2="#9c9c9c", grid="#303030", base="#474747",
                 s1="#338ced", s2="#e76624", human="#efefef", human_alpha=0.07, band_alpha=0.14),
}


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
    t = THEMES[mode]
    plt.rcParams.update({"font.family": ["Segoe UI", "DejaVu Sans"], "font.size": 10})
    fig, ax = plt.subplots(figsize=(9.6, 5.4), dpi=170)
    fig.patch.set_facecolor(t["surface"])
    ax.set_facecolor(t["surface"])

    xs = np.array(list(runs.keys()))
    ys = np.array(list(runs.values()))
    x0, x1 = xs.min() - 0.6, xs.max() + 0.6

    # Human's own score: 6 whole-match splits of the reference session (range wash + mean hairline).
    ax.axhspan(ceiling["min"], ceiling["max"], color=t["human"], alpha=t["human_alpha"], lw=0, zorder=0)
    ax.axhline(ceiling["mean"], color=t["ink2"], lw=1.0, zorder=1)

    # Run-to-run spread of the earlier runs (mean +/- SD), as a wash of the series hue.
    base = np.array([v for k, v in runs.items() if k <= noise_last])
    mu, sd = float(base.mean()), float(base.std(ddof=1))
    ax.axhspan(mu - sd, mu + sd, xmin=0, xmax=1, color=t["s1"], alpha=t["band_alpha"], lw=0, zorder=0)

    # Target, the one dashed line (a threshold, not a grid line).
    ax.axhline(90.0, color=t["ink2"], lw=1.0, ls=(0, (4, 3)), zorder=1)

    old = xs < dec10_first
    ax.plot(xs, ys, color=t["base"], lw=1.0, zorder=2, solid_capstyle="round")
    ax.scatter(xs[old], ys[old], s=64, color=t["s1"], edgecolors=t["surface"], linewidths=2, zorder=3,
               label=f"Dec 7-9 runs (iter{xs[old].min()}-{xs[old].max()})")
    if (~old).any():
        ax.scatter(xs[~old], ys[~old], s=78, marker="D", color=t["s2"], edgecolors=t["surface"], linewidths=2,
                   zorder=4, label=f"Dec 10 runs (iter{xs[~old].min()}-{xs[~old].max()})")

    # Selective direct labels: the top of the spread and every Dec 10 run.
    top = int(xs[np.argmax(ys)])
    ax.annotate(f"{runs[top]:.1f}  iter{top}, top of the spread", (top, runs[top]), xytext=(8, 4),
                textcoords="offset points", color=t["ink"], fontsize=9, va="bottom")
    for x, y in zip(xs[~old], ys[~old]):
        ax.annotate(f"{y:.1f}", (x, y), xytext=(0, 9), textcoords="offset points", ha="center", color=t["ink"],
                    fontsize=9, fontweight="bold")

    ax.text(x0 + 0.15, 90.0 + 0.35, "90% target", color=t["ink2"], fontsize=9, va="bottom")
    # The band label sits over runs that stay inside the band, clear of the iter17-20 peaks.
    label_x = xs.min() + 0.55 * (noise_last - xs.min())
    ax.text(label_x, mu + sd + 0.3, f"iter{xs.min()}-{noise_last}: {mu:.1f} ± {sd:.1f} (mean ± SD)",
            color=t["ink2"], fontsize=9, va="bottom")
    ax.text(x0 + 0.15, ceiling["mean"] - 0.35,
            f"Human scored against his other matches: {ceiling['mean']:.1f} (range {ceiling['min']:.0f}-{ceiling['max']:.0f})",
            color=t["ink2"], fontsize=9, va="top")

    ax.set_xlim(x0, x1)
    ax.set_ylim(60, 93)
    ax.set_xticks(xs)
    ax.set_xticklabels([str(int(v)) for v in xs])
    ax.set_yticks(range(60, 95, 5))
    ax.set_xlabel("Iteration", color=t["ink2"])
    ax.set_ylabel("HLI_2 (%)", color=t["ink2"])
    ax.tick_params(colors=t["ink2"], length=0)
    ax.grid(axis="y", color=t["grid"], lw=0.8)
    ax.set_axisbelow(True)
    for side in ("top", "right", "left"):
        ax.spines[side].set_visible(False)
    ax.spines["bottom"].set_color(t["base"])

    leg = ax.legend(loc="lower right", frameon=False, fontsize=9)
    for txt in leg.get_texts():
        txt.set_color(t["ink2"])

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
    fig.savefig(out, facecolor=t["surface"])
    plt.close(fig)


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
