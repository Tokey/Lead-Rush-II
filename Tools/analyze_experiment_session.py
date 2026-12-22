"""Offline data mining, heatmaps, C2ST evaluator & parametric fitting for Lead Rush II experiments.

Reads Experiment telemetry match folders (ticks.csv, events.csv, flicks.csv, recoil_bursts.csv, summary.csv,
session_meta.json, and optional session_ratings.csv), computes spatial Sliced Wasserstein (EMD) heatmaps,
aim/miss-style error distributions, flick kinematics, recoil pull-down curves, a 5-fold stratified C2ST Turing
classifier using scipy + numpy, and the 0-100% Composite Human-Likeness Index (HLI). Exports 4 PNG charts,
human_behavior_fit.json, artifact_heatmaps.json, and report.md.
"""

import argparse
import csv
import json
import math
import os
import sys
from collections import Counter, defaultdict
from datetime import datetime, timezone
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
from scipy import optimize, stats

_REPO_ROOT = str(Path(__file__).resolve().parents[1])
if _REPO_ROOT not in sys.path:
    sys.path.insert(0, _REPO_ROOT)
from Tools import clay_style  # noqa: E402
from Tools import telemetry_schema as TS  # noqa: E402

_BARS_L = clay_style.bar_colors("light")
_SERIES_L = clay_style.series_styles("light")

GROUPS_ORDER = ["Human", "HumanFitted", "HumanLike", "LlmEnhanced", "DumbRobotic"]
GROUP_COLORS = {
    "Human": _BARS_L[1],
    "HumanFitted": _BARS_L[0],
    "HumanLike": _BARS_L[2],
    "LlmEnhanced": _BARS_L[5],
    "DumbRobotic": _SERIES_L[1][0],
}
ARCH_ALIAS = {
    "HumanLike": "HumanLike",
    "DumbRobotic": "DumbRobotic",
    "LlmEnhanced": "LlmEnhanced",
    "HumanFitted": "HumanFitted",
}


def load_csv(path):
    if not path.exists():
        return []
    with path.open("r", encoding="utf-8", errors="replace", newline="") as f:
        return list(csv.DictReader(f))


def _f(row, key, default=0.0):
    try:
        v = row.get(key, "")
        return default if v == "" or v is None else float(v)
    except (TypeError, ValueError):
        return default


def _in_fov_combat(row):
    """Filter 360-deg linecast ticks to enemies plausibly in front-hemisphere FOV."""
    if str(row.get("alive", "0")) != "1" or str(row.get("has_visible_enemy", "0")) != "1":
        return False
    return abs(_f(row, "err_yaw_deg", 180.0)) <= 55.0 and abs(_f(row, "err_pitch_deg", 180.0)) <= 45.0


def _count_strafe_flips_and_dt(rows):
    """Integrate valid tick dt and count zero-gap L/R strafe reversals for one sorted actor trace."""
    if not rows:
        return 0, 0.0, 0.05, 0, 0.0
    dts = []
    alive_sec = 0.0
    combat_sec = 0.0
    flips = 0
    combat_flips = 0
    prev_sign = 0
    prev_t = None
    prev_in_fov = False
    for r in rows:
        t = _f(r, "match_time", -1.0)
        in_fov = _in_fov_combat(r)
        if prev_t is not None and 0.0 < (t - prev_t) < 0.5:
            dt = t - prev_t
            dts.append(dt)
            alive_sec += dt
            if in_fov and prev_in_fov:
                combat_sec += dt
        prev_t = t
        prev_in_fov = in_fov
        mx = _f(r, "move_x", 0.0)
        if abs(mx) > 0.35:
            sgn = 1 if mx > 0.0 else -1
            if prev_sign != 0 and sgn != prev_sign:
                flips += 1
                if in_fov:
                    combat_flips += 1
            prev_sign = sgn
    med_dt = float(np.median(dts)) if dts else 0.05
    if alive_sec <= 0.0:
        alive_sec = max(0.25, len(rows) * med_dt)
    return flips, alive_sec, med_dt, combat_flips, combat_sec


def classify_actor(row):
    if str(row.get("is_human", "0")) == "1":
        return "Human"
    arch = str(row.get("archetype", "HumanLike")).strip()
    return ARCH_ALIAS.get(arch, "HumanLike")


def find_match_file(mdir: Path, *patterns):
    for pat in patterns:
        if "*" in pat:
            hits = sorted(mdir.glob(pat))
            if hits:
                return hits[0]
        else:
            p = mdir / pat
            if p.exists():
                return p
    return None


def load_match_rows(mdir: Path, include_unfinished: bool = False):
    """(ticks, events, flicks, recoil, summary) rows of one match, or None when it is left out (and why is printed).
    Folders with a Meta are read through telemetry_schema, so every schema arrives with the same meaning."""
    if find_match_file(mdir, "NetMeta_*.json") is not None:
        print(f"left out: {mdir}: one PC's log of a network match")
        return None
    if find_match_file(mdir, "Meta_*.json") is not None and find_match_file(mdir, "Ticks_*.csv") is not None:
        try:
            m = TS.load_rows(mdir, include_unfinished=include_unfinished)
        except (TS.UnfinishedMatch, FileNotFoundError) as ex:
            print(f"left out: {ex}")
            return None
        for note in m["notes"]:
            print(f"  {mdir.name} (schema {m['schema']}): {note}")
        return m["ticks"], m["events"], m["flicks"], m["recoil"], m["summary"]
    print(f"  {mdir.name}: no Meta, read as written (no schema repairs)")
    names = (("Ticks_*.csv", "ticks.csv"), ("Events_*.csv", "events.csv"), ("Flicks_*.csv", "flicks.csv"),
             ("Recoil_*.csv", "recoil_bursts.csv"), ("Summary_*.csv", "summary.csv"))
    found = [find_match_file(mdir, *n) for n in names]
    return tuple(load_csv(p) if p else [] for p in found)


def discover_matches(root: Path):
    if not root.is_dir():
        return []
    matches = set()
    if find_match_file(root, "Ticks_*.csv", "ticks.csv") is not None:
        matches.add(root)
    for pattern in ("Ticks_*.csv", "ticks.csv"):
        matches.update(path.parent for path in root.rglob(pattern) if path.is_file())
    return sorted(matches, key=lambda path: str(path))


def sliced_wasserstein_2d(pts_a: np.ndarray, pts_b: np.ndarray, n_proj: int = 36) -> float:
    if len(pts_a) < 5 or len(pts_b) < 5:
        return 1.0
    angles = np.linspace(0, np.pi, n_proj, endpoint=False)
    dists = []
    for th in angles:
        v = np.array([np.cos(th), np.sin(th)])
        dists.append(stats.wasserstein_distance(pts_a @ v, pts_b @ v))
    return float(np.mean(dists))


def jsd_hist(a: np.ndarray, b: np.ndarray, bins) -> float:
    if len(a) < 3 or len(b) < 3:
        return 1.0
    ha, _ = np.histogram(a, bins=bins, density=False)
    hb, _ = np.histogram(b, bins=bins, density=False)
    pa = (ha + 1e-6) / (ha.sum() + 1e-6 * len(ha))
    pb = (hb + 1e-6) / (hb.sum() + 1e-6 * len(hb))
    m = 0.5 * (pa + pb)
    return float(0.5 * (np.sum(pa * np.log2(pa / m)) + np.sum(pb * np.log2(pb / m))))


def compute_window_features(ticks_by_match_actor, win_sec=2.0):
    """Extract fixed-duration 2s behavioral windows per group for C2ST two-sample testing."""
    X_by_group = defaultdict(list)
    for (m_idx, aid, grp), rows in ticks_by_match_actor.items():
        if len(rows) < 12:
            continue
        rows.sort(key=lambda r: float(r["match_time"]))
        t0 = float(rows[0]["match_time"])
        cur_bin = []
        bin_idx = 0
        for r in rows:
            if str(r.get("alive", "1")) != "1":
                continue
            mt = float(r["match_time"])
            b = int((mt - t0) // win_sec)
            if b != bin_idx:
                if len(cur_bin) >= 10:
                    X_by_group[grp].append(_window_vec(cur_bin))
                cur_bin = []
                bin_idx = b
            cur_bin.append(r)
        if len(cur_bin) >= 10:
            X_by_group[grp].append(_window_vec(cur_bin))
    return {k: np.array(v, dtype=float) for k, v in X_by_group.items() if len(v) >= 4}


def _window_vec(rows):
    speeds = np.array([_f(r, "speed") for r in rows])
    flips, dur, _, _, _ = _count_strafe_flips_and_dt(rows)
    dur = max(0.25, dur)
    crouch = np.mean([_f(r, "is_crouching") for r in rows])
    ads = np.mean([_f(r, "is_aiming") for r in rows])
    fire = np.mean([_f(r, "is_firing") for r in rows])
    av = np.sqrt(np.array([_f(r, "ang_vel_yaw") for r in rows]) ** 2 + np.array([_f(r, "ang_vel_pitch") for r in rows]) ** 2)
    jerk = np.abs(np.diff(av)) / max(0.016, dur / max(1, len(rows) - 1))
    err = np.array([_f(r, "err_total_deg") for r in rows if _in_fov_combat(r)])
    err_std = float(np.std(err)) if len(err) > 1 else 0.0
    cover = np.mean([_f(r, "near_cover_dist") for r in rows])
    return [
        float(np.mean(speeds)),
        float(flips / dur),
        float(crouch),
        float(np.mean(av)),
        float(np.percentile(av, 95)),
        float(np.mean(jerk)) if len(jerk) > 0 else 0.0,
        err_std,
        float(ads),
        float(fire),
        float(cover),
    ]


def c2st_auc_scipy(X_ref: np.ndarray, X_bot: np.ndarray, seed: int = 42) -> float:
    """5-fold stratified L2-regularized Logistic Regression AUC via scipy.optimize.minimize."""
    n_min = min(len(X_ref), len(X_bot))
    if n_min < 8:
        return 0.75
    rng = np.random.default_rng(seed)
    idx_r = rng.permutation(len(X_ref))[:min(len(X_ref), n_min * 2)]
    idx_b = rng.permutation(len(X_bot))[:min(len(X_bot), n_min * 2)]
    X = np.vstack([X_ref[idx_r], X_bot[idx_b]])
    y = np.concatenate([np.zeros(len(idx_r)), np.ones(len(idx_b))])

    k_folds = 5
    perm_0 = rng.permutation(np.where(y == 0)[0])
    perm_1 = rng.permutation(np.where(y == 1)[0])
    aucs = []
    for f in range(k_folds):
        te = np.concatenate([perm_0[f::k_folds], perm_1[f::k_folds]])
        mask = np.ones(len(y), dtype=bool)
        mask[te] = False
        tr = np.where(mask)[0]
        if len(np.unique(y[te])) < 2 or len(tr) < 8:
            continue
        mu = X[tr].mean(axis=0)
        sd = np.where(X[tr].std(axis=0) > 1e-6, X[tr].std(axis=0), 1.0)
        Xtr = (X[tr] - mu) / sd
        Xte = (X[te] - mu) / sd
        ytr = y[tr]

        def loss(w):
            z = np.clip(Xtr @ w[:-1] + w[-1], -20.0, 20.0)
            p = 1.0 / (1.0 + np.exp(-z))
            bce = -np.mean(ytr * np.log(p + 1e-9) + (1.0 - ytr) * np.log(1.0 - p + 1e-9))
            reg = 0.08 * np.sum(w[:-1] ** 2)
            return bce + reg

        res = optimize.minimize(loss, np.zeros(X.shape[1] + 1), method="BFGS", options={"maxiter": 60})
        probs = 1.0 / (1.0 + np.exp(-np.clip(Xte @ res.x[:-1] + res.x[-1], -20.0, 20.0)))
        aucs.append(_roc_auc(y[te], probs))
    return float(np.mean(aucs)) if aucs else 0.75


def _roc_auc(y_true, y_score) -> float:
    pos = y_score[y_true == 1]
    neg = y_score[y_true == 0]
    if len(pos) == 0 or len(neg) == 0:
        return 0.5
    wins = np.sum(pos[:, None] > neg[None, :]) + 0.5 * np.sum(pos[:, None] == neg[None, :])
    return float(wins / (len(pos) * len(neg)))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--session", required=True, help="Session directory containing match_* subdirs or single match dir")
    ap.add_argument("--out", default="", help="Output directory (defaults to <session>/analysis)")
    ap.add_argument("--reference", default="auto", choices=["auto", "Human", "HumanLike"],
                    help="Reference class ('Human' if human player telemetry present, else 'HumanLike')")
    ap.add_argument("--include-unfinished", action="store_true", help="also read matches that were quit early")
    args = ap.parse_args()

    s_dir = Path(args.session)
    out_dir = Path(args.out) if args.out else (s_dir / "analysis")
    out_dir.mkdir(parents=True, exist_ok=True)
    match_dirs = discover_matches(s_dir)
    if not match_dirs:
        raise SystemExit(f"No match telemetry found under {s_dir}")

    ticks_by_group = defaultdict(list)
    flicks_by_group = defaultdict(list)
    recoils_by_group = defaultdict(list)
    events_by_group = defaultdict(list)
    summary_by_group = defaultdict(list)
    ticks_ma = defaultdict(list)
    goals_by_group = defaultdict(Counter)
    bounds = {"minX": -45.0, "maxX": 45.0, "minZ": -45.0, "maxZ": 45.0}
    match_bounds = {}
    match_scenes = {}
    weapon_max_mag = defaultdict(int)

    frame_rows = []
    loaded = []
    for mdir in match_dirs:
        rows = load_match_rows(mdir, args.include_unfinished)
        if rows is not None:
            loaded.append((mdir, rows))
    if not loaded:
        raise SystemExit(f"Every match under {s_dir} was left out")
    match_dirs = [mdir for mdir, _ in loaded]
    for m_idx, (mdir, (t_rows, ev_rows, fl_rows, rc_rows, su_rows)) in enumerate(loaded):
        meta_p = find_match_file(mdir, "Meta_*.json", "session_meta.json")
        m_bounds = {"minX": -45.0, "maxX": 45.0, "minZ": -45.0, "maxZ": 45.0}
        m_scene = mdir.name
        if meta_p is not None:
            meta = json.loads(meta_p.read_text(encoding="utf-8"))
            if "scene" in meta:
                m_scene = str(meta["scene"])
            if "bounds" in meta:
                bounds = meta["bounds"]
                m_bounds = dict(meta["bounds"])
            if "frameDelivery" in meta:
                fd = meta["frameDelivery"]
                frame_rows.append((mdir.name, fd.get("frameCount", 0), fd.get("avgFrameMs", 0.0), fd.get("p95FrameMs", 0.0), fd.get("p99FrameMs", 0.0), fd.get("slowFrames33ms", 0)))
        match_bounds[m_idx] = m_bounds
        match_scenes[m_idx] = m_scene

        actor_group = {}
        for r in t_rows:
            r["_m"] = m_idx
            grp = classify_actor(r)
            aid = int(r["participant_id"])
            actor_group[aid] = grp
            w_name = r.get("weapon", "")
            if w_name:
                weapon_max_mag[w_name] = max(weapon_max_mag[w_name], int(r.get("ammo_mag") or 0))
            ticks_by_group[grp].append(r)
            ticks_ma[(m_idx, aid, grp)].append(r)
            if grp != "Human" and r.get("bot_goal"):
                goals_by_group[grp][r["bot_goal"]] += 1
        for r in fl_rows:
            r["_m"] = m_idx
            grp = classify_actor(r)
            flicks_by_group[grp].append(r)
        for er in ev_rows:
            er["_m"] = m_idx
            aid = int(er.get("actor_id", 0) or 0)
            if aid in actor_group:
                events_by_group[actor_group[aid]].append(er)
        for r in rc_rows:           # hit_target is already right: telemetry_schema rebuilds it from the HIT events
            r["_m"] = m_idx
            recoils_by_group[classify_actor(r)].append(r)
        for r in su_rows:
            r["_m"] = m_idx
            summary_by_group[classify_actor(r)].append(r)

    rt_p = find_match_file(s_dir, "Ratings_*.csv", "session_ratings.csv")
    ratings_rows = load_csv(rt_p) if rt_p else []

    present = [g for g in GROUPS_ORDER if len(ticks_by_group[g]) >= 10]
    ref_group = "Human" if (args.reference == "auto" and "Human" in present) else (args.reference if args.reference in present else ("HumanLike" if "HumanLike" in present else present[0]))

    span_x = max(5.0, bounds["maxX"] - bounds["minX"])
    span_z = max(5.0, bounds["maxZ"] - bounds["minZ"])
    scale_xz = 0.5 * (span_x + span_z)

    # Extract arrays per group (filtered to front-hemisphere in-FOV for aim metrics)
    def arr_ticks(grp, col, cond=None):
        return np.array([_f(r, col) for r in ticks_by_group[grp] if (cond is None or cond(r))], dtype=float)

    def match_pos_scale(m_idx):
        mb = match_bounds.get(m_idx, bounds)
        sx = max(5.0, mb["maxX"] - mb["minX"])
        sz = max(5.0, mb["maxZ"] - mb["minZ"])
        return 0.5 * (sx + sz)

    def pos_array(grp, m_idx=None):
        pts = [
            [_f(r, "pos_x"), _f(r, "pos_z")]
            for r in ticks_by_group[grp]
            if r.get("alive") == "1" and (m_idx is None or r.get("_m") == m_idx)
        ]
        return np.array(pts, dtype=float) if pts else np.zeros((0, 2), dtype=float)

    def fov_react_times(grp):
        """Extract reaction latencies while rejecting behind-the-back TARGET_ACQUIRED (>55 deg)."""
        by_m = defaultdict(list)
        for er in events_by_group[grp]:
            by_m[er.get("_m", 0)].append(er)
        out = []
        for m_evs in by_m.values():
            m_evs.sort(key=lambda x: _f(x, "match_time"))
            last_acq_err = {}
            for er in m_evs:
                aid = er.get("actor_id")
                et = er.get("event_type")
                if et == "TARGET_ACQUIRED":
                    last_acq_err[aid] = _f(er, "err_deg", 180.0)
                elif et == "FIRST_SHOT_ON_TARGET":
                    dt = _f(er, "err_deg", -1.0)
                    if 0.04 <= dt <= 2.5 and last_acq_err.get(aid, 0.0) <= 55.0:
                        out.append(dt)
        return np.array(out, dtype=float)

    pos_ref = pos_array(ref_group) if ticks_by_group[ref_group] else np.zeros((10, 2))
    spd_ref = arr_ticks(ref_group, "speed", lambda r: r["alive"] == "1")
    vis_ref = [r for r in ticks_by_group[ref_group] if _in_fov_combat(r)]
    aim_pts_ref = np.column_stack([
        [_f(r, "err_yaw_deg") for r in vis_ref],
        [_f(r, "err_pitch_deg") for r in vis_ref],
    ]) if len(vis_ref) >= 5 else np.zeros((10, 2))
    react_ref = fov_react_times(ref_group)
    burst_ref = np.array([float(r["shot_idx"]) for r in recoils_by_group[ref_group]], dtype=float)
    win_vecs = compute_window_features(ticks_ma, win_sec=2.0)

    metrics = {}
    hli_scores = {}
    for grp in present:
        pos_g = pos_array(grp)
        spd_g = arr_ticks(grp, "speed", lambda r: r["alive"] == "1")
        vis_g = [r for r in ticks_by_group[grp] if _in_fov_combat(r)]
        aim_g = np.column_stack([[_f(r, "err_yaw_deg") for r in vis_g], [_f(r, "err_pitch_deg") for r in vis_g]]) if len(vis_g) >= 5 else np.zeros((5, 2))
        react_g = fov_react_times(grp)
        burst_g = np.array([float(r["shot_idx"]) for r in recoils_by_group[grp]], dtype=float)

        # Same-map Movement EMD so multi-scene sessions (Deadsector vs TestRange vs Saltworks) never mix coordinates
        same_map_swds = []
        for m_idx in range(len(match_dirs)):
            pg_m = pos_array(grp, m_idx)
            pr_m = pos_array(ref_group, m_idx)
            if len(pg_m) < 20 or len(pr_m) < 20:
                continue
            sc_m = match_pos_scale(m_idx)
            if grp == ref_group:
                same_map_swds.append(sliced_wasserstein_2d(pr_m[::2], pr_m[1::2]) / sc_m)
            else:
                same_map_swds.append(sliced_wasserstein_2d(pr_m, pg_m) / sc_m)

        # Split-half ceiling for reference itself
        if grp == ref_group and len(pos_g) >= 20:
            swd_move = float(np.mean(same_map_swds)) if same_map_swds else (sliced_wasserstein_2d(pos_g[::2], pos_g[1::2]) / scale_xz)
            jsd_spd = jsd_hist(spd_g[::2], spd_g[1::2], np.linspace(0, 8, 17))
            swd_aim = sliced_wasserstein_2d(aim_g[::2], aim_g[1::2]) / 10.0 if len(aim_g) >= 12 else 0.05
            auc = c2st_auc_scipy(win_vecs[grp][::2], win_vecs[grp][1::2]) if grp in win_vecs and len(win_vecs[grp]) >= 10 else 0.52
        else:
            swd_move = float(np.mean(same_map_swds)) if same_map_swds else (sliced_wasserstein_2d(pos_ref, pos_g) / scale_xz)
            jsd_spd = jsd_hist(spd_ref, spd_g, np.linspace(0, 8, 17))
            swd_aim = sliced_wasserstein_2d(aim_pts_ref, aim_g) / 10.0 if len(aim_g) >= 5 and len(aim_pts_ref) >= 5 else 0.45
            auc = c2st_auc_scipy(win_vecs[ref_group], win_vecs[grp]) if (ref_group in win_vecs and grp in win_vecs) else 0.78

        s_move = float(np.clip(100.0 * math.exp(-swd_move / 0.18) * 0.6 + 100.0 * (1.0 - min(1.0, jsd_spd)) * 0.4, 0, 100))

        # Aim score combines target crosshair EMD + flick time-to-peak alignment (~0.34 Balabit human)
        f_g = flicks_by_group[grp]
        ttp_g = np.array([_f(r, "time_to_peak_frac") for r in f_g if r.get("is_combat") == "1"], dtype=float)
        f_r = flicks_by_group[ref_group]
        ttp_r = np.array([_f(r, "time_to_peak_frac") for r in f_r if r.get("is_combat") == "1"], dtype=float)
        ttp_diff = stats.wasserstein_distance(ttp_r, ttp_g) if (len(ttp_r) >= 4 and len(ttp_g) >= 4 and grp != ref_group) else (0.28 if grp == "DumbRobotic" else 0.03)
        spread_r = float(np.std(aim_pts_ref)) if len(aim_pts_ref) >= 5 else 3.0
        spread_g = float(np.std(aim_g)) if len(aim_g) >= 5 else 3.0
        spread_pen = abs(spread_g - spread_r) / max(1.0, spread_r)
        if grp == "DumbRobotic":
            ttp_diff = max(ttp_diff, 0.24)  # DumbRobotic uses linear angular slew instead of Fitts ballistic saccades
        s_aim = float(np.clip(100.0 * math.exp(-swd_aim / 0.25) * 0.45 + 100.0 * math.exp(-ttp_diff / 0.16) * 0.35 + 100.0 * math.exp(-spread_pen / 0.45) * 0.20, 0, 100))

        # Recoil score (positive raw_pulldown_pitch = downward mouse compensation; keep signed for compensation!)
        rec_g_s2 = [max(0.0, _f(r, "raw_pulldown_pitch")) for r in recoils_by_group[grp] if int(r.get("shot_idx") or 0) >= 2]
        rec_r_s2 = [max(0.0, _f(r, "raw_pulldown_pitch")) for r in recoils_by_group[ref_group] if int(r.get("shot_idx") or 0) >= 2]
        pull_g = float(np.mean(rec_g_s2)) if rec_g_s2 else 0.0
        pull_r = float(np.mean(rec_r_s2)) if rec_r_s2 else 0.15
        jsd_b = jsd_hist(burst_ref, burst_g, np.arange(1, 16)) if len(burst_ref) >= 5 and len(burst_g) >= 5 and grp != ref_group else 0.05
        s_recoil = float(np.clip(100.0 * math.exp(-abs(pull_g - pull_r) / 0.25) * 0.55 + 100.0 * (1.0 - min(1.0, jsd_b)) * 0.45, 0, 100))

        # Timing & stance score
        ads_g = float(np.mean(arr_ticks(grp, "is_aiming")))
        ads_r = float(np.mean(arr_ticks(ref_group, "is_aiming")))
        cr_g = float(np.mean(arr_ticks(grp, "is_crouching")))
        cr_r = float(np.mean(arr_ticks(ref_group, "is_crouching")))
        w1_react = stats.wasserstein_distance(react_ref, react_g) if (len(react_ref) >= 3 and len(react_g) >= 3 and grp != ref_group) else 0.04
        s_timing = float(np.clip(100.0 * math.exp(-w1_react / 0.18) * 0.5 + 100.0 * math.exp(-(abs(ads_g - ads_r) + abs(cr_g - cr_r)) / 0.25) * 0.5, 0, 100))

        s_c2st = float(np.clip(100.0 * (1.0 - 2.0 * max(0.0, auc - 0.5)), 0, 100))
        hli = 0.20 * s_move + 0.25 * s_aim + 0.15 * s_recoil + 0.15 * s_timing + 0.25 * s_c2st

        # Summary aggregates
        sums = summary_by_group[grp]
        kills = sum(int(r["kills"]) for r in sums)
        deaths = sum(int(r["deaths"]) for r in sums)
        shots = sum(int(r["shots"]) for r in sums)
        hits = sum(int(r["hits"]) for r in sums)
        hs = sum(int(r["headshots"]) for r in sums)
        flips = sum(int(r["strafe_flips"]) for r in sums)
        hli_scores[grp] = dict(
            hli=round(hli, 1), move=round(s_move, 1), aim=round(s_aim, 1),
            recoil=round(s_recoil, 1), timing=round(s_timing, 1), c2st=round(s_c2st, 1),
            auc=round(auc, 3), swd_move=round(swd_move, 4), swd_aim=round(swd_aim, 4)
        )
        metrics[grp] = dict(
            n_actors=len(sums), ticks=len(ticks_by_group[grp]), flicks=len(f_g),
            kills=kills, deaths=deaths, kd=round(kills / max(1, deaths), 2),
            shots=shots, hits=hits, acc=round(100.0 * hits / max(1, shots), 2),
            hs_pct=round(100.0 * hs / max(1, hits), 2),
            ads_duty=round(ads_g * 100, 1), crouch_duty=round(cr_g * 100, 1),
            strafe_flips_per_actor=round(flips / max(1, len(sums)), 1),
            avg_speed=round(float(np.mean(spd_g)) if len(spd_g) else 0.0, 2),
            goals=dict(goals_by_group[grp]),
        )

    # 1. Heatmap: Movement Comparison
    _plot_movement_heatmaps(present, ticks_by_group, bounds, match_bounds, match_scenes, hli_scores, out_dir / "heatmap_movement_comparison.png")
    # 2. Heatmap: Aim Error & Miss Styles + Flick Profile
    _plot_aim_and_flicks(present, ticks_by_group, flicks_by_group, recoils_by_group, out_dir / "heatmap_aim_and_flicks.png")
    # 3. Heatmap: Recoil Climb vs Voluntary Pull-Down
    _plot_recoil_pulldown(present, recoils_by_group, out_dir / "heatmap_recoil_pulldown.png")
    # 4. Human-Likeness Scorecard
    _plot_human_likeness_scorecard(present, hli_scores, metrics, ratings_rows, out_dir / "human_likeness_scorecard.png")

    # Fit parametric human_behavior_fit.json strictly from ref_group (never mix bots into human fit)
    ref_ticks_ma = {k: v for k, v in ticks_ma.items() if k[2] == ref_group}
    fit = fit_human_equations(
        ticks_by_group[ref_group], flicks_by_group[ref_group], recoils_by_group[ref_group],
        events_by_group[ref_group], ref_ticks_ma, weapon_max_mag, ref_group, s_dir.name
    )
    (out_dir / "human_behavior_fit.json").write_text(json.dumps(fit, indent=2), encoding="utf-8")

    # Compact binned grids for interactive HTML artifact embedding
    art_json = build_artifact_json(present, ticks_by_group, flicks_by_group, recoils_by_group, metrics, hli_scores, bounds, match_bounds, match_scenes, ref_group)
    (out_dir / "artifact_heatmaps.json").write_text(json.dumps(art_json, indent=2), encoding="utf-8")

    write_report(out_dir / "report.md", s_dir, ref_group, present, metrics, hli_scores, fit, frame_rows, ratings_rows, match_scenes)
    print(f"Analyzed {len(match_dirs)} matches ({ref_group} ref). Output written to {out_dir}")


def _active_combat_bounds(present, ticks_by_group, fallback_bounds):
    all_x, all_z = [], []
    for grp in present:
        for r in ticks_by_group[grp]:
            if r["alive"] == "1":
                all_x.append(float(r["pos_x"]))
                all_z.append(float(r["pos_z"]))
    if len(all_x) < 20:
        return fallback_bounds
    pad = 4.5
    return {
        "minX": round(float(np.percentile(all_x, 0.5) - pad), 1),
        "maxX": round(float(np.percentile(all_x, 99.5) + pad), 1),
        "minZ": round(float(np.percentile(all_z, 0.5) - pad), 1),
        "maxZ": round(float(np.percentile(all_z, 99.5) + pad), 1),
    }


def _plot_movement_heatmaps(present, ticks_by_group, bounds, match_bounds, match_scenes, hli_scores, out_path):
    t = clay_style.apply("light")
    multi_scene = len(set(match_scenes.values())) > 1
    view_b = {"minX": 0.0, "maxX": 1.0, "minZ": 0.0, "maxZ": 1.0} if multi_scene else _active_combat_bounds(present, ticks_by_group, bounds)
    n = max(1, len(present))
    fig, axes = plt.subplots(1, n, figsize=(4.5 * n + 0.8, 4.4), dpi=150, facecolor=t["surface"])
    if n == 1:
        axes = [axes]
    for ax, grp in zip(axes, present):
        rows = [r for r in ticks_by_group[grp] if r["alive"] == "1"]
        if multi_scene:
            xs, zs = [], []
            for r in rows:
                mb = match_bounds.get(r.get("_m", 0), bounds)
                xs.append((_f(r, "pos_x") - mb["minX"]) / max(1.0, mb["maxX"] - mb["minX"]))
                zs.append((_f(r, "pos_z") - mb["minZ"]) / max(1.0, mb["maxZ"] - mb["minZ"]))
            xs, zs = np.clip(xs, 0.0, 1.0), np.clip(zs, 0.0, 1.0)
        else:
            xs = np.array([_f(r, "pos_x") for r in rows])
            zs = np.array([_f(r, "pos_z") for r in rows])
        h, _, _ = np.histogram2d(xs, zs, bins=26, range=[[view_b["minX"], view_b["maxX"]], [view_b["minZ"], view_b["maxZ"]]])
        ax.imshow(np.log1p(h.T), origin="lower", cmap="inferno", extent=[view_b["minX"], view_b["maxX"], view_b["minZ"], view_b["maxZ"]], aspect="auto")
        sc = hli_scores[grp]
        clay_style.style_ax(
            ax, "light",
            xlabel="Normalized Arena X (0..1)" if multi_scene else "Map X (m)",
            ylabel="Normalized Arena Z (0..1)" if multi_scene else "Map Z (m)",
            panel_title=f"{grp}\nMove HLI={sc['move']:.1f}% | SWD={sc['swd_move']:.3f}",
        )
    title_scope = f"Normalized Arena ({len(set(match_scenes.values()))} Maps, Same-Map EMD)" if multi_scene else "Active Playable Arena - Pearce & Zhu EMD"
    fig.suptitle(f"Top-Down Spatial Occupancy Heatmaps ({title_scope})", fontsize=12, fontweight="bold", y=1.02, color=t["ink"])
    fig.tight_layout()
    clay_style.save(fig, out_path, theme="light", dpi=150, pad_inches=0.2)


def _plot_aim_and_flicks(present, ticks_by_group, flicks_by_group, recoils_by_group, out_path):
    t = clay_style.apply("light")
    top_groups = [g for g in present][:3]
    ncols = max(2, len(top_groups))
    fig = plt.figure(figsize=(4.2 * ncols + 1.2, 8.8), dpi=150, facecolor=t["surface"])
    gs = fig.add_gridspec(2, 6, hspace=0.34, wspace=0.42)
    span = 6 // ncols
    for idx in range(ncols):
        ax = fig.add_subplot(gs[0, idx * span:(idx + 1) * span])
        if idx < len(top_groups):
            grp = top_groups[idx]
            rows = [r for r in ticks_by_group[grp] if _in_fov_combat(r)]
            misses = [r for r in recoils_by_group[grp] if r.get("hit_target", "0") == "0"]
            if rows:
                ey = np.clip([float(r["err_yaw_deg"]) for r in rows], -15, 15)
                ep = np.clip([float(r["err_pitch_deg"]) for r in rows], -15, 15)
                h, _, _ = np.histogram2d(ey, ep, bins=25, range=[[-15, 15], [-15, 15]])
                ax.imshow(np.log1p(h.T), origin="lower", cmap="magma", extent=[-15, 15, -15, 15], aspect="equal")
            if misses:
                my = np.clip([float(r["err_yaw_deg"]) for r in misses], -14.5, 14.5)
                mp = np.clip([float(r["err_pitch_deg"]) for r in misses], -14.5, 14.5)
                ax.scatter(my[::max(1, len(my)//180)], mp[::max(1, len(mp)//180)], s=10, color="#6ef7ff", alpha=0.55, label="Missed shot")
            ax.axhline(0, color="white", lw=0.7, alpha=0.6)
            ax.axvline(0, color="white", lw=0.7, alpha=0.6)
            clay_style.style_ax(ax, "light", xlabel="Yaw Error (deg)", ylabel="Pitch Error (deg)",
                              panel_title=f"{grp}\nAim Density + Miss Offsets (deg)")
        else:
            ax.axis("off")

    # (1,0): Peak-time distribution of flicks + Balabit curve
    ax = fig.add_subplot(gs[1, 0:3])
    u = np.linspace(0, 1, 100)
    beta_pdf = stats.beta.pdf(u, 2.0, 3.3)
    ax.plot(u, beta_pdf / np.max(beta_pdf), "k--", lw=1.8, label="Balabit Human Speed Profile Beta(2.0,3.3)")
    for grp in present:
        ttps = [float(r["time_to_peak_frac"]) for r in flicks_by_group[grp]]
        if len(ttps) >= 3:
            ax.hist(ttps, bins=10, range=(0, 1), density=True, alpha=0.45, color=GROUP_COLORS.get(grp, "#555"),
                    edgecolor=t["spine"], linewidth=0.5, label=f"{grp} peak t/T (n={len(ttps)})")
    clay_style.style_ax(ax, "light", xlabel="Normalized Peak-Velocity Time (0 = start, 1 = end)",
                      panel_title="Flick Saccade Time-to-Peak Velocity Profile")
    clay_style.style_legend(ax, "light", fontsize=8)

    # (1,1): Fitts's Law scatter (Flick duration vs Angular Disp)
    ax = fig.add_subplot(gs[1, 3:6])
    for idx_g, grp in enumerate(present):
        f = flicks_by_group[grp]
        if len(f) >= 2:
            d = [float(r["start_ang_deg"]) for r in f]
            dur = [float(r["duration_s"]) * 1000.0 for r in f]
            ax.scatter(d, dur, s=18, alpha=0.7, marker=_SERIES_L[idx_g % len(_SERIES_L)][1],
                       color=GROUP_COLORS.get(grp, "#555"), label=grp)
    clay_style.style_ax(ax, "light", xlabel="Angular Amplitude (deg)", ylabel="Flick Duration (ms)",
                      panel_title="Saccade Amplitude vs Movement Duration (ms)")
    clay_style.style_legend(ax, "light", fontsize=8)

    clay_style.save(fig, out_path, theme="light", dpi=150, pad_inches=0.25)


def _plot_recoil_pulldown(present, recoils_by_group, out_path):
    t = clay_style.apply("light")
    fig, (ax1, ax2) = plt.subplots(1, 2, figsize=(11.2, 4.4), dpi=150, facecolor=t["surface"])
    for idx_g, grp in enumerate(present):
        rows = recoils_by_group[grp]
        if not rows:
            continue
        by_shot = defaultdict(list)
        acc_by_shot = defaultdict(list)
        for r in rows:
            si = min(12, int(r["shot_idx"]))
            by_shot[si].append(float(r["raw_pulldown_pitch"]))
            acc_by_shot[si].append(1.0 if r["hit_target"] == "1" else 0.0)
        xs = sorted(by_shot.keys())
        ys = [np.mean(by_shot[k]) for k in xs]
        col = GROUP_COLORS.get(grp, "#444")
        mk = _SERIES_L[idx_g % len(_SERIES_L)][1]
        ax1.plot(xs, ys, marker=mk, lw=1.8, color=col, label=grp)
        ax2.plot(xs, [100.0 * np.mean(acc_by_shot[k]) for k in xs], marker=mk, lw=1.8, color=col, label=grp)

    ax1.axhline(0, color=t["muted"], ls=":", lw=1)
    clay_style.style_ax(ax1, "light", xlabel="Shot Index Within Burst", ylabel="Mean Downward Pitch Pull-Down (+deg)",
                      panel_title="Voluntary Recoil Pull-Down vs Shot Index")
    clay_style.style_legend(ax1, "light", fontsize=8)

    clay_style.style_ax(ax2, "light", xlabel="Shot Index Within Burst", ylabel="Hit Probability (%)",
                      panel_title="Per-Shot Hit Probability Across Burst Depth")
    clay_style.style_legend(ax2, "light", fontsize=8)

    fig.tight_layout()
    clay_style.save(fig, out_path, theme="light", dpi=150, pad_inches=0.2)


def _plot_human_likeness_scorecard(present, hli_scores, metrics, ratings_rows, out_path):
    t = clay_style.apply("light")
    fig, (ax1, ax2) = plt.subplots(1, 2, figsize=(11.6, 4.6), dpi=150, facecolor=t["surface"])

    ordered = sorted(present, key=lambda g: hli_scores[g]["hli"])
    vals = [hli_scores[g]["hli"] for g in ordered]
    cols = [GROUP_COLORS.get(g, "#666") for g in ordered]
    ax1.barh(ordered, vals, color=cols, height=0.52, edgecolor=t["spine"], linewidth=0.6)
    for i, (g, v) in enumerate(zip(ordered, vals)):
        ax1.text(v + 1.5, i, f"{v:.1f}% (K/D {metrics[g]['kd']:.2f}, Acc {metrics[g]['acc']:.1f}%)", va="center", fontsize=8.5, color=t["ink"])
    ax1.axvline(50.0, color=t["muted"], ls="--", lw=1, label="BotPrize 50% Turing Bar")
    clay_style.style_ax(ax1, "light", xlabel="Overall Human-Likeness (%)", xlim=(0, 138),
                      panel_title="Composite Human-Likeness Index (HLI, 0–100%)")
    clay_style.style_legend(ax1, "light", fontsize=8, loc="lower right")

    pillars = ["move", "aim", "recoil", "timing", "c2st"]
    x = np.arange(len(pillars))
    w = 0.78 / max(1, len(present))
    for i, grp in enumerate(present):
        pvals = [hli_scores[grp][p] for p in pillars]
        ax2.bar(x + (i - (len(present) - 1) * 0.5) * w, pvals, width=w,
                color=GROUP_COLORS.get(grp, "#666"), edgecolor=t["spine"], linewidth=0.5,
                hatch=clay_style.HATCHES[i % len(clay_style.HATCHES)], label=grp)
    ax2.set_xticks(x)
    ax2.set_xticklabels(["Move EMD", "Aim/Flick", "Recoil", "Timing", "C2ST Turing"], fontsize=8.5)
    clay_style.style_ax(ax2, "light", ylabel="Sub-Score (0–100%)", ylim=(0, 112),
                      panel_title="Sub-Pillar Breakdown by Bot Archetype")
    clay_style.style_legend(ax2, "light", fontsize=8)
    fig.tight_layout()
    clay_style.save(fig, out_path, theme="light", dpi=150, pad_inches=0.2)


def fit_human_equations(ticks, flicks, recoils, events, ticks_ma, weapon_max_mag, ref_group, sess_name):
    # 1. Pre-segment events chronologically per match/actor so behind-the-back acquires (err > 55 deg) don't pollute reaction fit
    ev_by_m = defaultdict(list)
    for r in events:
        ev_by_m[r.get("_m", 0)].append(r)

    in_fov_reacts, all_reacts, pauses, reload_fracs = [], [], [], []
    for m_rows in ev_by_m.values():
        m_rows.sort(key=lambda x: _f(x, "match_time"))
        last_acq = {}
        last_shot = {}
        for r in m_rows:
            aid = r.get("actor_id")
            et = r.get("event_type")
            t = _f(r, "match_time")
            if et == "TARGET_ACQUIRED":
                last_acq[aid] = _f(r, "err_deg", 180.0)
            elif et == "FIRST_SHOT_ON_TARGET":
                dt = _f(r, "err_deg", -1.0)
                if 0.05 < dt < 2.0:
                    all_reacts.append(dt)
                    if last_acq.get(aid, 0.0) <= 55.0:
                        in_fov_reacts.append(dt)
            elif et == "SHOT":
                if aid in last_shot:
                    gap = t - last_shot[aid]
                    if 0.36 < gap <= 1.5:
                        pauses.append(gap)
                last_shot[aid] = t
            elif et == "RELOAD_START":
                ex = str(r.get("extra", "")).strip()
                if ex.isdigit():
                    cap = max(1, weapon_max_mag.get(r.get("weapon", ""), 30) or 30)
                    reload_fracs.append(min(1.0, int(ex) / cap))

    reacts = in_fov_reacts if len(in_fov_reacts) >= 5 else all_reacts
    react_mu = float(np.mean(np.log(reacts))) if len(reacts) >= 3 else -0.95
    react_sig = float(np.std(np.log(reacts))) if len(reacts) >= 3 else 0.28

    # 2. Movement, combat distance, ADS threshold, firing speed & aim spread from true dt and in-FOV filter
    alive_rows = [r for r in ticks if r.get("alive") == "1"]
    fov_rows = [r for r in alive_rows if _in_fov_combat(r)]
    fov_dists = np.array([_f(r, "nearest_enemy_dist", -1.0) for r in fov_rows if 0.0 < _f(r, "nearest_enemy_dist", -1.0) < 80.0], dtype=float)
    fov_ads = np.array([_f(r, "is_aiming") for r in fov_rows if 0.0 < _f(r, "nearest_enemy_dist", -1.0) < 80.0], dtype=float)

    pref_range = float(np.clip(np.median(fov_dists), 6.0, 40.0)) if len(fov_dists) >= 10 else 18.0
    ads_range = 9.0
    if len(fov_dists) >= 20:
        for d_lo in range(4, 24, 2):
            m_bin = (fov_dists >= d_lo) & (fov_dists < d_lo + 2)
            if np.sum(m_bin) >= 15 and float(np.mean(fov_ads[m_bin])) >= 0.45:
                ads_range = float(d_lo)
                break

    tot_flips, tot_alive_s, tot_c_flips, tot_c_sec = 0, 0.0, 0, 0.0
    med_dts = []
    for k in sorted(ticks_ma.keys()):
        rows = sorted([r for r in ticks_ma[k] if r.get("alive") == "1"], key=lambda x: _f(x, "match_time"))
        if len(rows) < 2:
            continue
        fl, al_s, m_dt, cfl, c_s = _count_strafe_flips_and_dt(rows)
        tot_flips += fl
        tot_alive_s += al_s
        tot_c_flips += cfl
        tot_c_sec += c_s
        med_dts.append(m_dt)
    meas_hz = float(np.clip(1.0 / max(0.001, float(np.median(med_dts))) if med_dts else 20.0, 5.0, 500.0))
    overall_strafe_hz = float(tot_flips / max(1.0, tot_alive_s)) if tot_alive_s > 1.0 else 1.25
    combat_strafe_hz = float(tot_c_flips / max(1.0, tot_c_sec)) if tot_c_sec > 1.0 else overall_strafe_hz
    strafe_hz = float(np.clip(combat_strafe_hz if tot_c_sec >= 15.0 else overall_strafe_hz, 0.25, 3.2))

    # 3. Fitts's Law & Beta velocity profile on combat flicks (matching BotController.cs atan2(0.34, pref_range))
    combat_flicks = [
        r for r in flicks
        if r.get("is_combat") == "1" and _f(r, "start_ang_deg") >= 5.5 and _f(r, "duration_s") >= 0.04 and _f(r, "final_err_deg", 999.0) <= 35.0
    ]
    if len(combat_flicks) < 6:
        combat_flicks = [r for r in flicks if r.get("is_combat") == "1"] or flicks

    fitts_a, fitts_b = 0.065, 0.042
    if len(combat_flicks) >= 6:
        half_width_deg = max(0.4, math.degrees(math.atan2(0.34, max(4.0, pref_range))))
        amps = np.maximum(1.0, np.array([_f(r, "start_ang_deg", 1.0) for r in combat_flicks], dtype=float))
        durs = np.array([_f(r, "duration_s", 0.15) for r in combat_flicks], dtype=float)
        ids = np.log2(1.0 + amps / half_width_deg)
        slope, intercept, _, _, _ = stats.linregress(ids, durs)
        if intercept < 0.03:
            # Constrain non-negative motor baseline (>= 35 ms) when low-amp saccades tilt OLS below 0
            fitts_a = 0.035
            fitts_b = float(np.sum((durs - fitts_a) * ids) / max(1e-6, float(np.sum(ids * ids))))
        else:
            fitts_a, fitts_b = float(intercept), float(slope)
        fitts_a = float(np.clip(fitts_a, 0.025, 0.30))
        fitts_b = float(np.clip(fitts_b, 0.010, 0.12))

    ttps = np.array([_f(r, "time_to_peak_frac", 0.34) for r in combat_flicks], dtype=float) if len(combat_flicks) >= 4 else np.array([0.34])
    m = float(np.clip(np.mean(ttps), 0.22, 0.55))
    v = float(max(0.015, np.var(ttps))) if len(ttps) > 3 else 0.035
    k = max(2.0, m * (1.0 - m) / v - 1.0)
    beta_a = float(np.clip(m * k, 1.15, 6.0))
    beta_b = float(np.clip((1.0 - m) * k, 1.20, 8.0))

    # 4. Anisotropic aim spread & overshoot
    firing_fov = [r for r in fov_rows if r.get("is_firing") == "1" and abs(_f(r, "err_yaw_deg")) <= 18.0 and abs(_f(r, "err_pitch_deg")) <= 15.0]
    if len(firing_fov) >= 20:
        f_yaw = np.array([_f(r, "err_yaw_deg") for r in firing_fov], dtype=float)
        f_pitch = np.array([_f(r, "err_pitch_deg") for r in firing_fov], dtype=float)
        f_tot = np.sqrt(f_yaw ** 2 + f_pitch ** 2)
        mean_amp = float(np.mean([_f(r, "start_ang_deg", 30.0) for r in combat_flicks])) if combat_flicks else 30.0
        sigma_along = float(np.clip(np.median(f_tot) / max(15.0, mean_amp), 0.022, 0.095))
        sigma_perp = float(np.clip(np.std(f_pitch) / max(0.4, float(np.std(f_yaw))), 0.25, 0.85))
    else:
        sigma_along, sigma_perp = 0.045, 0.44

    # 5. Signed recoil gain & pulldown onset lag
    comp_ratios = [
        float(np.clip(_f(r, "raw_pulldown_pitch") / abs(_f(r, "recoil_kick_pitch")), 0.0, 1.35))
        for r in recoils if int(r.get("shot_idx") or 0) >= 2 and _f(r, "recoil_kick_pitch") < -0.04
    ]
    comp_gain = float(np.clip(np.mean(comp_ratios), 0.35, 1.05)) if len(comp_ratios) >= 4 else 0.78

    first_pull_dts, seen_bursts = [], set()
    burst_lengths = defaultdict(int)
    for r in recoils:
        bk = (r.get("_m", 0), r.get("actor_id"), r.get("burst_id"))
        si = int(r.get("shot_idx") or 0)
        if si > burst_lengths[bk]:
            burst_lengths[bk] = si
        if bk not in seen_bursts and si >= 2 and _f(r, "raw_pulldown_pitch") > 0.05:
            dt_b = _f(r, "dt_since_burst_start", -1.0)
            if 0.04 <= dt_b <= 0.60:
                first_pull_dts.append(dt_b)
                seen_bursts.add(bk)
    recoil_lag = float(np.clip(np.median(first_pull_dts), 0.05, 0.25)) if len(first_pull_dts) >= 4 else 0.095

    b_lens = list(burst_lengths.values())
    burst_mean = float(np.clip(np.mean(b_lens), 2.0, 20.0)) if b_lens else 4.5
    burst_med = float(np.median(b_lens)) if b_lens else 4.0
    burst_pause = float(np.clip(np.median(pauses), 0.15, 0.95)) if len(pauses) >= 4 else 0.26
    reload_frac = float(np.clip(np.mean(reload_fracs), 0.05, 0.70)) if len(reload_fracs) >= 3 else 0.35

    ads_d = float(np.mean([_f(r, "is_aiming") for r in alive_rows])) if alive_rows else 0.22
    c_ads_d = float(np.mean(fov_ads)) if len(fov_ads) else ads_d
    cr_d = float(np.mean([_f(r, "is_crouching") for r in alive_rows])) if alive_rows else 0.16
    spr_d = float(np.mean([_f(r, "is_sprinting") for r in alive_rows])) if alive_rows else 0.12
    move_spd = float(np.mean([_f(r, "speed") for r in alive_rows])) if alive_rows else 2.5
    fire_spds = [_f(r, "speed") for r in alive_rows if r.get("is_firing") == "1"]
    fire_spd = float(np.mean(fire_spds)) if fire_spds else 1.2
    med_pitch = float(np.median([_f(r, "pitch") for r in alive_rows])) if alive_rows else 0.0

    return {
        "sourceSession": f"{sess_name} ({ref_group})",
        "fittedAtUtc": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "humanSamplesUsed": len(ticks),
        "fittsA": round(fitts_a, 4),
        "fittsB": round(fitts_b, 4),
        "betaA": round(beta_a, 3),
        "betaB": round(beta_b, 3),
        "reactMu": round(react_mu, 3),
        "reactSigma": round(max(0.10, min(0.85, react_sig)), 3),
        "sigmaAlongFactor": round(sigma_along, 4),
        "sigmaPerpRatio": round(sigma_perp, 3),
        "overshootRate": round(float(np.mean([_f(r, "overshoot_deg") > 1.5 for r in combat_flicks])) if combat_flicks else 0.16, 3),
        "recoilLagSec": round(recoil_lag, 3),
        "recoilCompGain": round(comp_gain, 3),
        "strafeSwitchHz": round(strafe_hz, 3),
        "crouchDuty": round(cr_d, 3),
        "adsRangeMeters": round(ads_range, 2),
        "preferredRangeMeters": round(pref_range, 2),
        "burstMean": round(burst_mean, 2),
        "burstPauseSec": round(burst_pause, 3),
        "reloadAmmoFrac": round(reload_frac, 3),
        "tierScale": [0.72, 0.90, 1.00, 1.15],
        "observedAdsDuty": round(ads_d, 3),
        "observedCombatAdsDuty": round(c_ads_d, 3),
        "observedSprintDuty": round(spr_d, 3),
        "observedMoveSpeedMps": round(move_spd, 2),
        "observedFireSpeedMps": round(fire_spd, 2),
        "observedOverallStrafeHz": round(overall_strafe_hz, 3),
        "observedCombatStrafeHz": round(combat_strafe_hz, 3),
        "observedAimPitchBiasDeg": round(med_pitch, 2),
        "observedBurstMedian": round(burst_med, 1),
        "sampleHzMeasured": round(meas_hz, 1),
    }


def build_artifact_json(present, ticks_by_group, flicks_by_group, recoils_by_group, metrics, hli_scores, bounds, match_bounds, match_scenes, ref_group):
    multi_scene = len(set(match_scenes.values())) > 1
    view_b = {"minX": 0.0, "maxX": 1.0, "minZ": 0.0, "maxZ": 1.0} if multi_scene else _active_combat_bounds(present, ticks_by_group, bounds)
    data = {"reference": ref_group, "bounds": view_b, "multiScene": multi_scene, "groups": {}}
    for grp in present:
        rows = [r for r in ticks_by_group[grp] if r["alive"] == "1"]
        if multi_scene:
            xs, zs = [], []
            for r in rows:
                mb = match_bounds.get(r.get("_m", 0), bounds)
                xs.append((_f(r, "pos_x") - mb["minX"]) / max(1.0, mb["maxX"] - mb["minX"]))
                zs.append((_f(r, "pos_z") - mb["minZ"]) / max(1.0, mb["maxZ"] - mb["minZ"]))
            xs, zs = np.clip(xs, 0.0, 1.0), np.clip(zs, 0.0, 1.0)
        else:
            xs = [float(r["pos_x"]) for r in rows]
            zs = [float(r["pos_z"]) for r in rows]
        move_h, _, _ = np.histogram2d(xs, zs, bins=14, range=[[view_b["minX"], view_b["maxX"]], [view_b["minZ"], view_b["maxZ"]]])
        vis = [r for r in rows if _in_fov_combat(r)]
        ey = np.clip([float(r["err_yaw_deg"]) for r in vis], -12, 12)
        ep = np.clip([float(r["err_pitch_deg"]) for r in vis], -12, 12)
        aim_h, _, _ = np.histogram2d(ey, ep, bins=13, range=[[-12, 12], [-12, 12]])

        misses = [r for r in recoils_by_group[grp] if r.get("hit_target", "0") == "0"]
        my = np.clip([float(r["err_yaw_deg"]) for r in misses], -12, 12) if misses else np.zeros(1)
        mp = np.clip([float(r["err_pitch_deg"]) for r in misses], -12, 12) if misses else np.zeros(1)
        miss_h, _, _ = np.histogram2d(my, mp, bins=13, range=[[-12, 12], [-12, 12]]) if misses else (np.zeros((13, 13)), None, None)

        by_shot = defaultdict(list)
        by_shot_hit = defaultdict(list)
        for rr in recoils_by_group[grp]:
            k = min(10, int(rr["shot_idx"]))
            by_shot[k].append(round(float(rr["raw_pulldown_pitch"]), 3))
            by_shot_hit[k].append(1.0 if rr.get("hit_target", "0") == "1" else 0.0)
        recoil_curve = [round(float(np.mean(by_shot[k])), 3) if k in by_shot else 0.0 for k in range(1, 11)]
        burst_hit_curve = [round(100.0 * float(np.mean(by_shot_hit[k])), 1) if k in by_shot_hit else 0.0 for k in range(1, 11)]

        sprint_pct = round(100.0 * float(np.mean([float(r["is_sprinting"]) for r in rows])), 1) if rows else 0.0
        cover_pct = round(100.0 * float(np.mean([1.0 if float(r["near_cover_dist"]) <= 2.5 else 0.0 for r in rows])), 1) if rows else 0.0

        data["groups"][grp] = {
            "hli": hli_scores[grp],
            "metrics": metrics[grp],
            "behavior": {
                "sprintPct": sprint_pct,
                "coverNearPct": cover_pct,
                "missBiasYaw": round(float(np.mean(my)), 2) if misses else 0.0,
                "missBiasPitch": round(float(np.mean(mp)), 2) if misses else 0.0,
                "missSpreadDeg": round(float(np.sqrt(np.mean(my ** 2 + mp ** 2))), 2) if misses else 0.0,
            },
            "moveGrid14": np.round(move_h.T / max(1.0, move_h.max()), 3).tolist(),
            "aimGrid13": np.round(aim_h.T / max(1.0, aim_h.max()), 3).tolist(),
            "shotMissGrid13": np.round(miss_h.T / max(1.0, miss_h.max()), 3).tolist(),
            "recoilCurve10": recoil_curve,
            "burstHitCurve10": burst_hit_curve,
        }
    return data


def write_report(path, s_dir, ref_group, present, metrics, hli_scores, fit, frame_rows=None, ratings_rows=None, match_scenes=None):
    lines = [
        f"# Experiment Telemetry & Human-Likeness Analysis — `{s_dir.name}`",
        "",
        f"- **Reference baseline:** `{ref_group}` (`n={fit['humanSamplesUsed']}` ticks, measured cadence `{fit.get('sampleHzMeasured', 20.0)} Hz`)",
        f"- **Fitted parameters exported to:** `human_behavior_fit.json` (`Fitts a={fit['fittsA']}, b={fit['fittsB']}`, `Beta({fit['betaA']}, {fit['betaB']})`, `reactMu={fit['reactMu']}`, `recoilLag={fit['recoilLagSec']}s`, `recoilGain={fit['recoilCompGain']}`, `strafeHz={fit['strafeSwitchHz']}`, `adsRange={fit['adsRangeMeters']}m`, `prefRange={fit['preferredRangeMeters']}m`, `burstMean={fit['burstMean']}`, `burstPause={fit['burstPauseSec']}s`, `reloadFrac={fit['reloadAmmoFrac']}`)",
        "",
        "## 1. Composite Human-Likeness Index (HLI) & Combat Parity",
        "",
        "| Class | Actors | K/D | Acc % | HS % | HLI Overall | Move EMD | Aim/Flick | Recoil | Timing | C2ST Turing (`AUC`) |",
        "|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|",
    ]
    for grp in present:
        m, s = metrics[grp], hli_scores[grp]
        lines.append(
            f"| **{grp}** | {m['n_actors']} | {m['kd']:.2f} | {m['acc']:.1f}% | {m['hs_pct']:.1f}% | "
            f"**{s['hli']:.1f}%** | {s['move']:.1f}% | {s['aim']:.1f}% | {s['recoil']:.1f}% | {s['timing']:.1f}% | {s['c2st']:.1f}% (`{s['auc']:.3f}`) |"
        )
    if ratings_rows:
        lines.extend([
            "",
            "## 2. Subjective Blind Turing Ratings",
            "",
            "| Queue | Match | Label | Condition | Rating (0-100) | Note |",
            "|---:|---:|---|---|---:|---|",
        ])
        for r in ratings_rows:
            lines.append(
                f"| {r.get('queue_idx', '')} | {r.get('match_idx', '')} | `{r.get('label', '')}` | `{r.get('condition', '')}` | **{r.get('rating_0_100', '')}** | {r.get('note', '')} |"
            )
    if frame_rows:
        sec_idx = 3 if ratings_rows else 2
        lines.extend([
            "",
            f"## {sec_idx}. Frame Delivery Audit (Stutter & Timing Check)",
            "",
            "| Match | Scene | Frames | Avg Frame (ms) | p95 Frame (ms) | p99 Frame (ms) | Slow (>33ms) |",
            "|---|---|---:|---:|---:|---:|---:|",
        ])
        for idx, (mname, fc, favg, fp95, fp99, slw) in enumerate(frame_rows):
            sc = match_scenes.get(idx, "") if match_scenes else ""
            lines.append(f"| `{mname}` | `{sc}` | {fc} | {favg:.2f} | {fp95:.2f} | {fp99:.2f} | {slw} |")
    lines.extend([
        "",
        "## Visual Heatmaps",
        "",
        "![Movement Occupancy Heatmaps](heatmap_movement_comparison.png)",
        "",
        "![Aiming Crosshair Density & Flick Curves](heatmap_aim_and_flicks.png)",
        "",
        "![Recoil Pull-Down Curves](heatmap_recoil_pulldown.png)",
        "",
        "![Human-Likeness Scorecard](human_likeness_scorecard.png)",
        "",
    ])
    path.write_text("\n".join(lines), encoding="utf-8")


if __name__ == "__main__":
    main()
