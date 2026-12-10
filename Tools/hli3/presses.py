"""Trigger presses from the raw ticks (~150 Hz): one row per continuous run of the trigger state that fired a round.

Used by features (f2: H_tap_*, J_tap_*) and by_range.py. A tap is a press held < TAP_S. The trigger state is OR-ed over the
frames between two samples, so a click shorter than one sample still shows; holds are accurate to about one sample (7 ms).
"""
from __future__ import annotations

import numpy as np
import pandas as pd

TAP_S = 0.25
COLS = ["t0", "hold", "shots", "dist", "ads", "gap", "next_gap"]


def press_table(a: pd.DataFrame, shots: pd.DataFrame) -> pd.DataFrame:
    """a: one actor's raw ticks (match_time, alive, is_firing, is_aiming), sorted by time.
    shots: that actor's SHOT events (match_time, dist_m). gap = release -> this press within one life (NaN after a
    respawn); next_gap = the gap of the following press."""
    if a is None or len(a) < 2 or "is_firing" not in a.columns:
        return pd.DataFrame(columns=COLS)
    tt = a["match_time"].to_numpy(float)
    alive = a["alive"].to_numpy() == 1
    f = (a["is_firing"].to_numpy() == 1) & alive
    ads = a["is_aiming"].to_numpy() == 1 if "is_aiming" in a.columns else np.zeros(len(a), bool)
    d = np.diff(np.r_[0, f.astype(np.int8), 0])
    s_idx, e_idx = np.flatnonzero(d == 1), np.flatnonzero(d == -1)
    st = shots["match_time"].to_numpy(float) if len(shots) else np.zeros(0)
    sd = shots["dist_m"].to_numpy(float) if len(shots) else np.zeros(0)
    life = np.cumsum(np.r_[0, np.diff(alive.astype(np.int8)) == 1])
    rows, prev_end, prev_life = [], -1e9, -1
    for s, e in zip(s_idx, e_idx):
        t0, t1 = tt[s], tt[min(e, len(tt) - 1)]
        k = (st >= t0 - 0.03) & (st <= t1 + 0.01)
        n = int(k.sum())
        gap = t0 - prev_end if life[s] == prev_life else np.nan
        prev_end, prev_life = t1, life[s]
        if n:
            rows.append((t0, t1 - t0, n, float(sd[k][0]), bool(ads[s]), gap))
    P = pd.DataFrame(rows, columns=COLS[:-1])
    P["next_gap"] = P["gap"].shift(-1)
    return P
