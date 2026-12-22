"""Trigger presses: one row per press of the trigger that fired a round.

Two sources. With Keys rows (schema 7, local human only) a press is the real Fire key going down and up, so holds and
click gaps are exact device times. Without them it is a continuous run of is_firing in the ticks (~150 Hz): the trigger
state is OR-ed over the frames between two samples, so a click shorter than one sample still shows, and holds are
accurate to about one sample (7 ms).

Used by features (f2: H_tap_*, J_tap_*) and by_range.py. A tap is a press held < TAP_S.
"""
from __future__ import annotations

import numpy as np
import pandas as pd

TAP_S = 0.25
COLS = ["t0", "hold", "shots", "dist", "ads", "gap", "next_gap"]
PAUSE_S = 0.25   # real time ran this much past match time between two key rows: the match was paused in between


def press_table(a: pd.DataFrame, shots: pd.DataFrame, keys: pd.DataFrame | None = None) -> pd.DataFrame:
    """a: one actor's raw ticks (match_time, alive, is_firing, is_aiming), sorted by time.
    shots: that actor's SHOT events (match_time, dist_m). keys: that actor's Keys rows, if recorded.
    gap = release -> this press within one life (NaN after a respawn); next_gap = the gap of the following press.
    attrs["source"] says which of the two sources was used ("keys" or "frames")."""
    P = press_table_keys(a, shots, keys)
    return press_table_frames(a, shots) if P is None else P


def press_table_frames(a: pd.DataFrame, shots: pd.DataFrame) -> pd.DataFrame:
    """Presses from the trigger state in the ticks."""
    if a is None or len(a) < 2 or "is_firing" not in a.columns:
        return _done([], "frames")
    tt = a["match_time"].to_numpy(float)
    alive = a["alive"].to_numpy() == 1
    f = (a["is_firing"].to_numpy() == 1) & alive
    ads = a["is_aiming"].to_numpy() == 1 if "is_aiming" in a.columns else np.zeros(len(a), bool)
    d = np.diff(np.r_[0, f.astype(np.int8), 0])
    s_idx, e_idx = np.flatnonzero(d == 1), np.flatnonzero(d == -1)
    st, sd = _shot_arrays(shots)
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
    return _done(rows, "frames")


def press_table_keys(a: pd.DataFrame, shots: pd.DataFrame, keys: pd.DataFrame | None) -> pd.DataFrame | None:
    """Presses from the Fire rows of the Keys file, or None when there are none (then use the frames)."""
    if keys is None or not len(keys) or a is None or len(a) < 2 or "action" not in keys.columns:
        return None
    k = keys[keys["action"].astype(str) == "Fire"]
    if not len(k):
        return None
    mt = pd.to_numeric(k["match_time"], errors="coerce").to_numpy(float)
    rt = pd.to_numeric(k["real_time_s"], errors="coerce").to_numpy(float)
    down = pd.to_numeric(k["down"], errors="coerce").to_numpy(float) > 0.5
    control = k["control"].astype(str).to_numpy()
    tt = a["match_time"].to_numpy(float)
    alive = a["alive"].to_numpy() == 1
    firing = a["is_firing"].to_numpy() == 1 if "is_firing" in a.columns else None
    ads = a["is_aiming"].to_numpy() == 1 if "is_aiming" in a.columns else np.zeros(len(a), bool)

    # two controls bound to Fire make one press for as long as either is held
    presses, held, start = [], set(), None
    for i in np.argsort(rt, kind="stable"):
        if not (np.isfinite(mt[i]) and np.isfinite(rt[i])):
            continue
        if down[i]:
            if not held:
                start = (mt[i], rt[i])
            held.add(control[i])
        elif control[i] in held:
            held.discard(control[i])
            if not held:
                presses.append((start, (mt[i], rt[i])))
    if held:   # still held when the match ended
        presses.append((start, (tt[-1], start[1] + max(tt[-1] - start[0], 0.0))))

    st, sd = _shot_arrays(shots)
    life = np.cumsum(np.r_[0, np.diff(alive.astype(np.int8)) == 1])
    spans = []
    for (m0, r0), (m1, r1) in presses:
        i0 = min(int(np.searchsorted(tt, m0 - 1e-4)), len(tt) - 1)
        i1 = min(int(np.searchsorted(tt, m1 - 1e-4)), len(tt) - 1)
        up = np.flatnonzero(alive[i0:i1 + 1])
        if not len(up):
            continue   # pressed and released while dead
        first = i0 + int(up[0])
        if first > i0:   # pressed while dead and held over the respawn: the press starts with the new life
            r0, m0, i0 = r0 + (tt[first] - m0), tt[first], first
        dead = np.flatnonzero(~alive[i0:i1 + 1])
        if len(dead):   # died with the trigger held: the press ends there
            last = i0 + int(dead[0])
            r1, m1, i1 = r1 - max(m1 - tt[last], 0.0), min(m1, tt[last]), last
        spans.append((m0, r0, m1, r1, i0, i1))

    # each shot belongs to the latest press that had started when it left and had not been released long before
    owner = np.full(len(st), -1)
    for j, (m0, _, m1, _, _, _) in enumerate(spans):
        owner[(st >= m0 - 0.03) & (st <= m1 + 0.1)] = j

    rows, prev = [], None
    for j, (m0, r0, m1, r1, i0, i1) in enumerate(spans):
        mine = np.flatnonzero(owner == j)
        # a click on a menu button is also the Fire key: it counts only if the trigger was live in the game
        live = len(mine) > 0 or firing is None or bool(firing[i0:min(i1 + 4, len(tt))].any())
        if not live:
            continue
        hold = _span(m0, r0, m1, r1)
        gap = _span(prev[0], prev[1], m0, r0) if prev is not None and prev[2] == life[i0] else np.nan
        prev = (m1, r1, life[i1])
        if len(mine):
            rows.append((m0, hold, len(mine), float(sd[mine[0]]), bool(ads[i0]), gap))
    return _done(rows, "keys")


def _span(m0: float, r0: float, m1: float, r1: float) -> float:
    """Seconds between two key rows: device time, or match time when a pause sat in between."""
    real, match = r1 - r0, m1 - m0
    return float(max(match if real - match > PAUSE_S else real, 0.0))


def _shot_arrays(shots: pd.DataFrame):
    if shots is None or not len(shots):
        return np.zeros(0), np.zeros(0)
    return shots["match_time"].to_numpy(float), shots["dist_m"].to_numpy(float)


def _done(rows: list, source: str) -> pd.DataFrame:
    P = pd.DataFrame(rows, columns=COLS[:-1])
    P["next_gap"] = P["gap"].shift(-1)
    P.attrs["source"] = source
    return P
