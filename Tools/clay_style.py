"""Portable Project Clay (LexiClay / clayplot) matplotlib styling for Lead Rush II.

Encodes the student (default, light) and dark-pair look from H:/Project Clay:
  - DejaVu Sans typography (base 12 pt, labels 13 pt, ticks/legend 11 pt)
  - Full 4-sided box frame (0.8 pt), outward ticks on bottom and left only
  - Zero grid lines (axes.grid = False)
  - No internal plot title on single-panel figures (caption carries the title)
  - Distinct color + marker/hatch per series; capped error bars (capsize 3)
"""
from __future__ import annotations

import matplotlib as mpl
import matplotlib.pyplot as plt

HATCHES = ["", "////", "\\\\\\\\", "....", "xxxx", "++++"]

LIGHT = {
    "surface": "#ffffff",
    "panel": "#ffffff",
    "ink": "#000000",
    "ink2": "#222222",
    "muted": "#555555",
    "spine": "#000000",
    "perf": "blue",
    "qoe": "green",
    "derived": "black",
    "thresh_bad": "#c62828",
    "thresh_good": "#2e7d32",
    "bars": ["#2f3e7a", "#5cb85c", "#9aa6c9", "#a8dca8", "#d95f02", "#7570b3"],
    "series": [
        ("black", "o"),
        ("firebrick", "s"),
        ("blue", "D"),
        ("green", "^"),
        ("darkorange", "v"),
        ("purple", "P"),
    ],
    "legend_bg": "#ffffff",
    "legend_edge": "0.8",
    "band": "#e9ecef",
}

DARK = {
    "surface": "#161616",
    "panel": "#161616",
    "ink": "#e8e8e8",
    "ink2": "#c8c8c8",
    "muted": "#9a9a9a",
    "spine": "#d4d4d4",
    "perf": "#5b8def",
    "qoe": "#5dd37e",
    "derived": "#e8e8e8",
    "thresh_bad": "#ff6b6b",
    "thresh_good": "#5dd37e",
    "bars": ["#5b8def", "#5dd37e", "#9eb9f5", "#9be8b0", "#f4a261", "#c084fc"],
    "series": [
        ("#e8e8e8", "o"),
        ("#f07167", "s"),
        ("#5b8def", "D"),
        ("#5dd37e", "^"),
        ("#f4a261", "v"),
        ("#c084fc", "P"),
    ],
    "legend_bg": "#1e1e1e",
    "legend_edge": "#444444",
    "band": "#262626",
}


def theme_tokens(theme: str = "light") -> dict:
    return DARK if str(theme).lower() == "dark" else LIGHT


def apply(theme: str = "light", small_multiples: bool = False):
    """Apply Project Clay student rcParams for light (default) or dark theme."""
    t = theme_tokens(theme)
    mpl.rcParams.update(mpl.rcParamsDefault)
    rc = {
        "font.family": "DejaVu Sans",
        "font.size": 10 if small_multiples else 12,
        "axes.labelsize": 11 if small_multiples else 13,
        "xtick.labelsize": 9 if small_multiples else 11,
        "ytick.labelsize": 9 if small_multiples else 11,
        "legend.fontsize": 9.5 if small_multiples else 11,
        "axes.titlesize": 10 if small_multiples else 11,
        "figure.facecolor": t["surface"],
        "axes.facecolor": t["panel"],
        "axes.edgecolor": t["spine"],
        "axes.labelcolor": t["ink"],
        "text.color": t["ink"],
        "xtick.color": t["ink"],
        "ytick.color": t["ink"],
        "axes.spines.top": True,
        "axes.spines.right": True,
        "axes.spines.left": True,
        "axes.spines.bottom": True,
        "axes.linewidth": 0.8,
        "axes.grid": False,
        "xtick.direction": "out",
        "ytick.direction": "out",
        "xtick.top": False,
        "ytick.right": False,
        "lines.linewidth": 1.5,
        "lines.markersize": 5,
        "errorbar.capsize": 3,
        "legend.frameon": True,
        "legend.framealpha": 1.0,
        "legend.facecolor": t["legend_bg"],
        "legend.edgecolor": t["legend_edge"],
        "legend.fancybox": True,
        "figure.figsize": (6.4, 4.0),
        "figure.dpi": 110,
        "savefig.dpi": 220,
        "savefig.bbox": "tight",
        "savefig.facecolor": t["surface"],
        "pdf.fonttype": 42,
        "ps.fonttype": 42,
    }
    mpl.rcParams.update(rc)
    return t


def style_ax(
    ax,
    theme: str = "light",
    xlabel: str | None = None,
    ylabel: str | None = None,
    xlim=None,
    ylim=None,
    panel_title: str | None = None,
):
    """Apply full 4-sided box, zero grid, outward ticks, and optional labels/limits."""
    t = theme_tokens(theme)
    ax.set_facecolor(t["panel"])
    ax.grid(False)
    for side in ("top", "right", "left", "bottom"):
        ax.spines[side].set_visible(True)
        ax.spines[side].set_color(t["spine"])
        ax.spines[side].set_linewidth(0.8)
    ax.tick_params(
        axis="both",
        which="both",
        direction="out",
        top=False,
        right=False,
        colors=t["ink"],
        length=4,
        width=0.8,
    )
    if xlabel is not None:
        ax.set_xlabel(xlabel, color=t["ink"])
    if ylabel is not None:
        ax.set_ylabel(ylabel, color=t["ink"])
    if xlim is not None:
        ax.set_xlim(*xlim)
    if ylim is not None:
        ax.set_ylim(*ylim)
    if panel_title is not None:
        ax.set_title(panel_title, color=t["ink"], pad=6)
    return ax


def style_legend(ax, theme: str = "light", loc: str = "best", **kwargs):
    t = theme_tokens(theme)
    leg = ax.legend(
        loc=loc,
        frameon=True,
        framealpha=1.0,
        facecolor=t["legend_bg"],
        edgecolor=t["legend_edge"],
        fancybox=True,
        **kwargs,
    )
    if leg is not None:
        for txt in leg.get_texts():
            txt.set_color(t["ink"])
    return leg


def bar_colors(theme: str = "light") -> list[str]:
    return list(theme_tokens(theme)["bars"])


def series_styles(theme: str = "light") -> list[tuple[str, str]]:
    return list(theme_tokens(theme)["series"])


def save(fig, path, theme: str = "light", dpi: int = 220, pad_inches: float = 0.12):
    t = theme_tokens(theme)
    fig.savefig(
        path,
        dpi=dpi,
        facecolor=t["surface"],
        bbox_inches="tight",
        pad_inches=pad_inches,
    )
    plt.close(fig)
