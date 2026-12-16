"""Compare per-shot weapon/sight variety and rest stability between two CSV logs."""

import argparse
import csv
import os
import sys

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np

CHANNELS = [("angle_x", "deg"), ("angle_y", "deg"), ("back_mm", "mm"), ("turn_x", "deg"), ("turn_y", "deg"), ("turn_z", "deg")]
COLS = ["time", "shot", "ads", "angle_x", "angle_y", "back_mm", "turn_x", "turn_y", "turn_z", "body_x", "body_y", "view_yaw", "view_pitch"]
DT, MAX_WIN, MIN_WIN = 0.002, 0.12, 0.05


def load_csv(path):
    if not os.path.isfile(path):
        raise FileNotFoundError(f"Missing file: {path}")
    with open(path, newline="", encoding="utf-8") as f:
        reader = csv.DictReader(f)
        if not reader.fieldnames:
            raise ValueError(f"Empty CSV header: {path}")
        missing = [c for c in COLS if c not in reader.fieldnames]
        if missing:
            raise ValueError(f"{path} missing columns: {', '.join(missing)}")
        cols = {c: [] for c in COLS}
        for row in reader:
            for c in COLS:
                cols[c].append(float(row[c]))
    if len(cols["time"]) < 2:
        raise ValueError(f"Empty or insufficient data in {path}")
    return {c: np.asarray(v, dtype=float) for c, v in cols.items()}


def deg_to_px(deg, fov, lines):
    return np.tan(np.deg2rad(deg)) * lines / (2.0 * np.tan(np.deg2rad(fov / 2.0)))


def mag_stats(x, y, mask, fov, lines):
    if not np.any(mask):
        return (np.nan, np.nan, np.nan, np.nan)
    deg = np.hypot(x[mask], y[mask])
    px = deg_to_px(deg, fov, lines)
    return float(np.sqrt(np.mean(deg ** 2))), float(np.max(np.abs(deg))), float(np.sqrt(np.mean(px ** 2))), float(np.max(np.abs(px)))


def analyze(path, fov, lines):
    d = load_csv(path)
    t = d["time"]
    shot_idx = np.flatnonzero(d["shot"] > 0.5)
    if len(shot_idx) < 3:
        raise ValueError(f"{path} has fewer than 3 shots ({len(shot_idx)})")

    grid = np.arange(0.0, MAX_WIN + 1e-9, DT)
    windows, valid_lens = {c: [] for c, _ in CHANNELS}, []
    for k, i in enumerate(shot_idx):
        t0 = t[i]
        t_next = t[shot_idx[k + 1]] if k + 1 < len(shot_idx) else t[-1]
        dur = min(t_next - t0, MAX_WIN)
        if dur < MIN_WIN:
            continue
        n_pts = int(np.floor(dur / DT + 1e-9)) + 1
        valid_lens.append(n_pts)
        b = max(0, i - 1)
        sl = slice(i, min(len(t), np.searchsorted(t, t0 + dur, side="right") + 1))
        t_target = t0 + grid[:n_pts]
        for c, _ in CHANNELS:
            vals = np.full(len(grid), np.nan)
            vals[:n_pts] = np.interp(t_target, t[sl], d[c][sl] - d[c][b])
            windows[c].append(vals)

    if len(valid_lens) < 3:
        raise ValueError(f"{path} has fewer than 3 valid shots >= {MIN_WIN}s ({len(valid_lens)})")

    windows = {c: np.vstack(v) for c, v in windows.items()}
    min_pts = min(valid_lens)
    peaks, stacked = {}, []
    for c, _ in CHANNELS:
        arr = windows[c]
        p = np.nanmax(np.abs(arr), axis=1)
        mp = float(np.mean(p))
        peaks[c] = (mp, float(np.std(p, ddof=1) / mp) if mp > 0 else np.nan)
        sub = arr[:, :min_pts]
        rms = float(np.sqrt(np.mean(sub ** 2)))
        stacked.append(sub / rms if rms > 0 else sub)

    corr = np.corrcoef(np.hstack(stacked))
    pair_corrs = corr[np.triu_indices(len(corr), k=1)]
    dpitch, dyaw = np.diff(d["view_pitch"][shot_idx]), np.diff(d["view_yaw"][shot_idx])

    shot_t = t[shot_idx]
    prev_idx = np.searchsorted(shot_t, t, side="right") - 1
    no_shot = (prev_idx < 0) | ((t - shot_t[np.maximum(0, prev_idx)]) > 1.0)
    m_hi, m_lo = no_shot & (d["ads"] > 0.98), no_shot & (d["ads"] < 0.02)
    pair_hi = m_hi[1:] & m_hi[:-1]
    body_step = float(np.max(np.hypot(deg_to_px(np.diff(d["body_x"])[pair_hi], fov, lines),
                                      deg_to_px(np.diff(d["body_y"])[pair_hi], fov, lines)))) if np.any(pair_hi) else np.nan

    return {
        "name": os.path.basename(path),
        "n_shots": len(shot_idx),
        "med_shot_dt": float(np.median(np.diff(shot_t))),
        "med_frame_dt": float(np.median(np.diff(t))),
        "peaks": peaks,
        "corr_mean": float(np.nanmean(pair_corrs)),
        "corr_p05": float(np.nanpercentile(pair_corrs, 5)),
        "corr_p95": float(np.nanpercentile(pair_corrs, 95)),
        "corr_neigh": float(np.nanmean(np.diag(corr, k=1))),
        "pitch": (float(np.mean(dpitch)), float(np.std(dpitch, ddof=1))),
        "yaw": (float(np.mean(dyaw)), float(np.std(dyaw, ddof=1))),
        "hi_ang": mag_stats(d["angle_x"], d["angle_y"], m_hi, fov, lines),
        "hi_body": mag_stats(d["body_x"], d["body_y"], m_hi, fov, lines),
        "hi_step": body_step,
        "lo_ang": mag_stats(d["angle_x"], d["angle_y"], m_lo, fov, lines),
        "grid_ms": grid * 1000.0,
        "windows": windows,
        "min_pts": min_pts,
    }


def print_table(a, b):
    rows = [
        ("Shots", f"{a['n_shots']}", f"{b['n_shots']}"),
        ("Median shot interval (s)", f"{a['med_shot_dt']:.4f}", f"{b['med_shot_dt']:.4f}"),
        ("Median frame time (s)", f"{a['med_frame_dt']:.5f}", f"{b['med_frame_dt']:.5f}"),
    ]
    for c, u in CHANNELS:
        rows.append((f"{c} peak mean ({u})", f"{a['peaks'][c][0]:.4f}", f"{b['peaks'][c][0]:.4f}"))
        rows.append((f"{c} peak CV", f"{a['peaks'][c][1]:.4f}", f"{b['peaks'][c][1]:.4f}"))
    rows.extend([
        ("Pair corr mean", f"{a['corr_mean']:.4f}", f"{b['corr_mean']:.4f}"),
        ("Pair corr p05 / p95", f"{a['corr_p05']:.4f} / {a['corr_p95']:.4f}", f"{b['corr_p05']:.4f} / {b['corr_p95']:.4f}"),
        ("Neighbour corr mean", f"{a['corr_neigh']:.4f}", f"{b['corr_neigh']:.4f}"),
        ("Climb pitch mean/std (deg)", f"{a['pitch'][0]:.4f} / {a['pitch'][1]:.4f}", f"{b['pitch'][0]:.4f} / {b['pitch'][1]:.4f}"),
        ("Climb yaw mean/std (deg)", f"{a['yaw'][0]:.4f} / {a['yaw'][1]:.4f}", f"{b['yaw'][0]:.4f} / {b['yaw'][1]:.4f}"),
        ("Rest ADS>.98 angle RMS/max (deg)", f"{a['hi_ang'][0]:.4f} / {a['hi_ang'][1]:.4f}", f"{b['hi_ang'][0]:.4f} / {b['hi_ang'][1]:.4f}"),
        ("Rest ADS>.98 angle RMS/max (px)", f"{a['hi_ang'][2]:.2f} / {a['hi_ang'][3]:.2f}", f"{b['hi_ang'][2]:.2f} / {b['hi_ang'][3]:.2f}"),
        ("Rest ADS>.98 body RMS/max (deg)", f"{a['hi_body'][0]:.4f} / {a['hi_body'][1]:.4f}", f"{b['hi_body'][0]:.4f} / {b['hi_body'][1]:.4f}"),
        ("Rest ADS>.98 body RMS/max (px)", f"{a['hi_body'][2]:.2f} / {a['hi_body'][3]:.2f}", f"{b['hi_body'][2]:.2f} / {b['hi_body'][3]:.2f}"),
        ("Rest ADS>.98 body step max (px)", f"{a['hi_step']:.2f}", f"{b['hi_step']:.2f}"),
        ("Rest ADS<.02 angle RMS/max (deg)", f"{a['lo_ang'][0]:.4f} / {a['lo_ang'][1]:.4f}", f"{b['lo_ang'][0]:.4f} / {b['lo_ang'][1]:.4f}"),
        ("Rest ADS<.02 angle RMS/max (px)", f"{a['lo_ang'][2]:.2f} / {a['lo_ang'][3]:.2f}", f"{b['lo_ang'][2]:.2f} / {b['lo_ang'][3]:.2f}"),
    ])
    w0 = max(len(r[0]) for r in rows)
    w1 = max(len(a["name"]), *(len(r[1]) for r in rows))
    w2 = max(len(b["name"]), *(len(r[2]) for r in rows))
    print(f"{'Metric':<{w0}}  {a['name']:>{w1}}  {b['name']:>{w2}}")
    print(f"{'-' * w0}  {'-' * w1}  {'-' * w2}")
    for m, va, vb in rows:
        print(f"{m:<{w0}}  {va:>{w1}}  {vb:>{w2}}")


def plot_comparison(a, b, out_path):
    fig, axes = plt.subplots(2, 6, figsize=(22.0, 7.5), dpi=100, sharex=True)
    datasets = [("before: " + a["name"], a), ("after: " + b["name"], b)]
    for col, (ch, unit) in enumerate(CHANNELS):
        ymin = min(float(np.nanmin(a["windows"][ch])), float(np.nanmin(b["windows"][ch])))
        ymax = max(float(np.nanmax(a["windows"][ch])), float(np.nanmax(b["windows"][ch])))
        pad = 0.05 * (ymax - ymin) if ymax > ymin else 0.1
        for row, (label, d) in enumerate(datasets):
            ax = axes[row, col]
            arr, t_ms, mp = d["windows"][ch], d["grid_ms"], d["min_pts"]
            for s in arr:
                ax.plot(t_ms, s, color="C0", alpha=0.25, linewidth=0.8)
            ax.plot(t_ms[:mp], np.mean(arr[:, :mp], axis=0), color="black", linewidth=1.6)
            ax.set_ylim(ymin - pad, ymax + pad)
            if row == 0:
                ax.set_title(f"{ch} ({unit})", fontsize=10)
            if col == 0:
                ax.set_ylabel(label, fontsize=9)
            if row == 1:
                ax.set_xlabel("time (ms)", fontsize=9)
    fig.tight_layout()
    if os.path.dirname(os.path.abspath(out_path)):
        os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    fig.savefig(out_path, dpi=100)
    plt.close(fig)

def main():
    p = argparse.ArgumentParser(description="Compare shot variety before and after a change.")
    p.add_argument("before", help="Before CSV path")
    p.add_argument("after", help="After CSV path")
    p.add_argument("--out", required=True, help="Output PNG path")
    p.add_argument("--fov", type=float, default=45.0, help="Vertical FOV in degrees")
    p.add_argument("--lines", type=float, default=1440.0, help="Vertical screen resolution")
    args = p.parse_args()
    try:
        res_a, res_b = analyze(args.before, args.fov, args.lines), analyze(args.after, args.fov, args.lines)
    except (OSError, ValueError) as exc:
        print(f"Error: {exc}", file=sys.stderr)
        sys.exit(1)
    print_table(res_a, res_b)
    plot_comparison(res_a, res_b, args.out)


if __name__ == "__main__":
    main()
