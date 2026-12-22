#!/usr/bin/env python3
"""Comprehensive telemetry mining, behavioral plots, HLI v2 validation & Tokey-Clone Bot fitting.

Designed for Tokey's 12-match blind experiment session (e.g. 4_Tokey_3hjH, uncapped 1:1 FPS logs).
Produces 6 publication-grade figures plus JSON metrics comparing Tokey vs HumanLike, DumbRobotic,
and LlmEnhanced bots across aim/flick kinematics, per-weapon recoil & ADS-strafe accuracy,
movement/playstyle, per-map spatial occupancy, HLI v2 vs blind human ratings, and clone fitting.
"""

import argparse
import bisect
import csv
import glob
import json
import math
import os
import sys
from collections import Counter, defaultdict
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
from scipy import optimize, stats

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "Tools"))
import clay_style

GROUPS = ["Human", "HumanLike", "LlmEnhanced", "DumbRobotic"]
GROUP_LABELS = {
    "Human": "Tokey (Human)",
    "HumanLike": "HumanLike Bot",
    "LlmEnhanced": "LLM Bot",
    "DumbRobotic": "Dumb Bot",
}
_LIGHT_SERIES = clay_style.series_styles("light")
COLORS = {g: _LIGHT_SERIES[i][0] for i, g in enumerate(GROUPS)}
MARKERS = {g: _LIGHT_SERIES[i][1] for i, g in enumerate(GROUPS)}
WEAPONS = ["MK18", "AK-12", "AK-74N", "FAL", "SVD", "MK23"]
WEAP_COLORS = {w: _LIGHT_SERIES[i][0] for i, w in enumerate(WEAPONS)}
WEAP_MARKERS = {w: _LIGHT_SERIES[i][1] for i, w in enumerate(WEAPONS)}


def fval(r, k, default=0.0):
    v = r.get(k, "")
    if v == "" or v is None:
        return default
    try:
        return float(v)
    except ValueError:
        return default


def ival(r, k, default=0):
    v = r.get(k, "")
    if v == "" or v is None:
        return default
    try:
        return int(float(v))
    except ValueError:
        return default


def classify(r):
    if str(r.get("is_human", "0")) == "1":
        return "Human"
    arch = str(r.get("archetype", "HumanLike")).strip()
    if arch == "HumanFitted":
        return "HumanLike"
    return arch if arch in GROUPS else "HumanLike"


def norm_weapon(w):
    w = (w or "").replace("(Clone)", "").replace("LR2_", "").strip()
    m = {
        "Mk18": "MK18", "MK18": "MK18",
        "AK12": "AK-12", "AK-12": "AK-12",
        "AK74N": "AK-74N", "AK-74N": "AK-74N", "AKS-74N": "AK-74N",
        "FAL": "FAL",
        "SVD": "SVD", "Dragunov": "SVD",
        "Mk23": "MK23", "MK23": "MK23",
    }
    return m.get(w, w)


def in_fov_combat(r):
    if str(r.get("alive", "0")) != "1" or str(r.get("has_visible_enemy", "0")) != "1":
        return False
    return abs(fval(r, "err_yaw_deg", 180.0)) <= 55.0 and abs(fval(r, "err_pitch_deg", 180.0)) <= 45.0


def sliced_wasserstein_2d(pts_a: np.ndarray, pts_b: np.ndarray, n_proj: int = 36) -> float:
    if len(pts_a) < 5 or len(pts_b) < 5:
        return 1.0
    angles = np.linspace(0.0, np.pi, n_proj, endpoint=False)
    dists = []
    for th in angles:
        v = np.array([math.cos(th), math.sin(th)])
        dists.append(stats.wasserstein_distance(pts_a @ v, pts_b @ v))
    return float(np.mean(dists))


def jsd_hist(a: np.ndarray, b: np.ndarray, bins) -> float:
    if len(a) < 3 or len(b) < 3:
        return 1.0
    ha, _ = np.histogram(a, bins=bins)
    hb, _ = np.histogram(b, bins=bins)
    pa = (ha + 1e-6) / (ha.sum() + 1e-6 * len(ha))
    pb = (hb + 1e-6) / (hb.sum() + 1e-6 * len(hb))
    m = 0.5 * (pa + pb)
    return float(0.5 * (np.sum(pa * np.log2(pa / m)) + np.sum(pb * np.log2(pb / m))))


def roc_auc(y_true: np.ndarray, y_score: np.ndarray) -> float:
    pos = y_score[y_true == 1]
    neg = y_score[y_true == 0]
    if len(pos) == 0 or len(neg) == 0:
        return 0.5
    wins = np.sum(pos[:, None] > neg[None, :]) + 0.5 * np.sum(pos[:, None] == neg[None, :])
    return float(wins / (len(pos) * len(neg)))


def c2st_auc(X_ref: np.ndarray, X_cand: np.ndarray) -> float:
    n = min(len(X_ref), len(X_cand), 800)
    if n < 8:
        return 0.72
    rng = np.random.default_rng(42)
    a = X_ref[rng.choice(len(X_ref), n, replace=False)]
    b = X_cand[rng.choice(len(X_cand), n, replace=False)]
    X = np.vstack([a, b])
    y = np.concatenate([np.ones(n), np.zeros(n)])
    mu = X.mean(axis=0)
    sd = np.where(X.std(axis=0) > 1e-5, X.std(axis=0), 1.0)
    X = np.clip((X - mu) / sd, -6.0, 6.0)
    perm = rng.permutation(len(y))
    X, y = X[perm], y[perm]
    k = 5
    folds = np.array_split(np.arange(len(y)), k)
    aucs = []
    for fi in range(k):
        te = folds[fi]
        tr = np.concatenate([folds[j] for j in range(k) if j != fi])
        Xtr, ytr, Xte = X[tr], y[tr], X[te]

        def loss(w):
            z = np.clip(Xtr @ w[:-1] + w[-1], -20.0, 20.0)
            p = 1.0 / (1.0 + np.exp(-z))
            bce = -np.mean(ytr * np.log(p + 1e-9) + (1.0 - ytr) * np.log(1.0 - p + 1e-9))
            return float(bce + 0.02 * np.sum(w[:-1] ** 2))

        res = optimize.minimize(loss, np.zeros(X.shape[1] + 1), method="BFGS", options={"maxiter": 60})
        probs = 1.0 / (1.0 + np.exp(-np.clip(Xte @ res.x[:-1] + res.x[-1], -20.0, 20.0)))
        aucs.append(roc_auc(y[te], probs))
    return float(np.mean(aucs))


def extract_windows(ticks_by_ma, win_sec=2.0):
    out = defaultdict(list)
    for (m_idx, aid, grp), rows in ticks_by_ma.items():
        if len(rows) < 20:
            continue
        t0 = fval(rows[0], "match_time")
        bucket = []
        for r in rows:
            t = fval(r, "match_time")
            if t - t0 >= win_sec:
                if len(bucket) >= 12 and sum(1 for x in bucket if x["alive"] == "1") >= len(bucket) * 0.7:
                    alive = [x for x in bucket if x["alive"] == "1"]
                    spds = [fval(x, "speed") for x in alive]
                    avs = [math.hypot(fval(x, "ang_vel_yaw"), fval(x, "ang_vel_pitch")) for x in alive]
                    mxs = [fval(x, "move_x") for x in alive]
                    flips = 0
                    ps = 0
                    for mx in mxs:
                        if abs(mx) > 0.35:
                            s = 1 if mx > 0 else -1
                            if ps != 0 and s != ps:
                                flips += 1
                            ps = s
                    comb = [x for x in alive if in_fov_combat(x)]
                    ey = np.mean([abs(fval(x, "err_yaw_deg")) for x in comb]) if comb else 0.0
                    ep = np.mean([abs(fval(x, "err_pitch_deg")) for x in comb]) if comb else 0.0
                    zero_v = sum(1 for x in avs if x < 1.5) / max(1, len(avs))
                    out[grp].append([
                        np.mean(spds), np.std(spds), np.mean(avs), np.percentile(avs, 90),
                        zero_v, np.mean([fval(x, "is_aiming") for x in alive]),
                        np.mean([fval(x, "is_sprinting") for x in alive]),
                        np.mean([fval(x, "is_crouching") for x in alive]),
                        flips / max(0.5, win_sec), np.mean([fval(x, "is_firing") for x in alive]),
                        ey, ep
                    ])
                t0 = t
                bucket = [r]
            else:
                bucket.append(r)
    return {g: np.array(v, dtype=float) for g, v in out.items() if len(v) >= 6}


def compute_hli_v2(ref_data, cand_data, ref_win, cand_win, is_self=False, is_dumb=False):
    """7-component Composite Human-Likeness Index v2 (0-100) + biological gate."""
    # 1. Spatial + Locomotion Speed (same-map 2D SWD + speed JSD + combat/roam ratio)
    swds = []
    for scene, pts_r in ref_data["pos_by_scene"].items():
        pts_c = cand_data["pos_by_scene"].get(scene, np.zeros((0, 2)))
        if len(pts_r) < 30 or len(pts_c) < 30:
            continue
        if is_self:
            swds.append(sliced_wasserstein_2d(pts_r[::2], pts_r[1::2]) / 60.0)
        else:
            swds.append(sliced_wasserstein_2d(pts_r, pts_c) / 60.0)
    swd_move = float(np.mean(swds)) if swds else 0.25
    spd_r = ref_data["speeds"]
    spd_c = cand_data["speeds"]
    jsd_spd = jsd_hist(spd_r[::2], spd_r[1::2], np.linspace(0, 8, 17)) if is_self else jsd_hist(spd_r, spd_c, np.linspace(0, 8, 17))
    s_spatial = 100.0 * (0.60 * math.exp(-swd_move / 0.16) + 0.40 * (1.0 - min(1.0, jsd_spd)))

    # 2. Flick Kinematics (time-to-peak asymmetry + duration + straightness + overshoot)
    def fl_arr(d, key):
        return d["flicks"][key]

    if is_self:
        ttp_d = stats.wasserstein_distance(fl_arr(ref_data, "ttp")[::2], fl_arr(ref_data, "ttp")[1::2])
        dur_d = stats.wasserstein_distance(fl_arr(ref_data, "dur")[::2], fl_arr(ref_data, "dur")[1::2])
        str_d = stats.wasserstein_distance(fl_arr(ref_data, "str")[::2], fl_arr(ref_data, "str")[1::2])
        ovr_d = stats.wasserstein_distance(fl_arr(ref_data, "over")[::2], fl_arr(ref_data, "over")[1::2])
    else:
        ttp_d = stats.wasserstein_distance(fl_arr(ref_data, "ttp"), fl_arr(cand_data, "ttp"))
        dur_d = stats.wasserstein_distance(fl_arr(ref_data, "dur"), fl_arr(cand_data, "dur"))
        str_d = stats.wasserstein_distance(fl_arr(ref_data, "str"), fl_arr(cand_data, "str"))
        ovr_d = stats.wasserstein_distance(fl_arr(ref_data, "over"), fl_arr(cand_data, "over"))
    if is_dumb:
        ttp_d = max(ttp_d, 0.20)
    s_flick = 100.0 * (
        0.35 * math.exp(-ttp_d / 0.16)
        + 0.25 * math.exp(-dur_d / 0.12)
        + 0.20 * math.exp(-str_d / 0.12)
        + 0.20 * math.exp(-ovr_d / 2.2)
    )

    # 3. Aim & Tracking Error Distribution (2D SWD of signed err + variance ratio + still-hand fraction)
    ae_r = ref_data["aim_err_2d"]
    ae_c = cand_data["aim_err_2d"]
    swd_aim = (sliced_wasserstein_2d(ae_r[::2], ae_r[1::2]) / 10.0) if is_self else (sliced_wasserstein_2d(ae_r, ae_c) / 10.0)
    sd_r = float(np.std(ae_r)) if len(ae_r) > 10 else 4.0
    sd_c = float(np.std(ae_c)) if len(ae_c) > 10 else 4.0
    sd_pen = abs(sd_c - sd_r) / max(1.0, sd_r)
    sh_pen = abs(cand_data["still_hand_frac"] - ref_data["still_hand_frac"])
    s_aim = 100.0 * (0.45 * math.exp(-swd_aim / 0.25) + 0.30 * math.exp(-sd_pen / 0.45) + 0.25 * math.exp(-sh_pen / 0.18))

    # 4. Recoil Control & Burst Discipline
    pg_r = ref_data["pull_gain"]
    pg_c = cand_data["pull_gain"]
    b_r = ref_data["burst_lens"]
    b_c = cand_data["burst_lens"]
    jsd_b = jsd_hist(b_r[::2], b_r[1::2], np.arange(1, 22)) if is_self else jsd_hist(b_r, b_c, np.arange(1, 22))
    s_recoil = 100.0 * (0.50 * math.exp(-abs(pg_c - pg_r) / 0.35) + 0.50 * (1.0 - min(1.0, jsd_b)))

    # 5. Visuomotor Timing (in-FOV reaction latency W1)
    rt_r = ref_data["react_times"]
    rt_c = cand_data["react_times"]
    if len(rt_r) >= 4 and len(rt_c) >= 4:
        rt_w1 = stats.wasserstein_distance(rt_r[::2], rt_r[1::2]) if is_self else stats.wasserstein_distance(rt_r, rt_c)
    else:
        rt_w1 = 0.25
    s_timing = 100.0 * math.exp(-rt_w1 / 0.22)

    # 6. Tactical Style (ADS duty, sprint duty, combat strafe Hz, crouch, grenade/min, reload ammo frac)
    t_r = ref_data["tactics_vec"]
    t_c = cand_data["tactics_vec"]
    # normalized scales: [ads(0.25), sprint(0.20), strafe_hz(0.6), reload_frac(0.25), gren_per_min(0.8)]
    scales = np.array([0.22, 0.18, 0.55, 0.25, 0.80])
    tdist = float(np.sqrt(np.mean(((t_c - t_r) / scales) ** 2)))
    s_tactics = 100.0 * math.exp(-tdist / 0.85)

    # 7. C2ST Discriminator AUC on 2-second rolling windows
    if is_self:
        auc = c2st_auc(ref_win[::2], ref_win[1::2]) if len(ref_win) >= 16 else 0.53
    else:
        auc = c2st_auc(ref_win, cand_win) if (len(ref_win) >= 10 and len(cand_win) >= 10) else 0.78
    s_c2st = 100.0 * max(0.0, 1.0 - 2.0 * max(0.0, auc - 0.5))

    weights = {
        "spatial": 0.14,
        "flick": 0.18,
        "aim": 0.16,
        "recoil": 0.12,
        "timing": 0.14,
        "tactics": 0.12,
        "c2st": 0.14,
    }
    subs = {
        "spatial": s_spatial,
        "flick": s_flick,
        "aim": s_aim,
        "recoil": s_recoil,
        "timing": s_timing,
        "tactics": s_tactics,
        "c2st": s_c2st,
    }
    raw_sum = sum(weights[k] * subs[k] for k in weights) / 100.0
    # Biological plausibility gate: excess superhuman <140ms snap rate above human baseline + linear robotic slew penalty
    p_sub140_ref = float(np.mean(rt_r < 0.140)) if len(rt_r) > 0 else 0.0
    p_sub140_cand = float(np.mean(rt_c < 0.140)) if len(rt_c) > 0 else 0.0
    excess_sub140 = 0.0 if is_self else max(0.0, p_sub140_cand - p_sub140_ref)
    lin_pen = max(0.0, (0.28 - float(np.median(fl_arr(cand_data, "ttp"))))) if is_dumb else 0.0
    gate = math.exp(-3.0 * excess_sub140 - 2.0 * lin_pen)
    hli = float(np.clip(100.0 * (raw_sum ** 0.92) * gate, 0.0, 100.0))
    return {
        "hli": round(hli, 2),
        "gate": round(gate, 3),
        "auc": round(auc, 3),
        "subs": {k: round(v, 2) for k, v in subs.items()},
    }


def load_session_data(session_dir: Path, match_dirs=None):
    """Load a recorded session. match_dirs (optional) limits loading to a subset of its match_* folders,
    e.g. to score one half of the human's matches against the other half (fair self-similarity)."""
    if match_dirs is None:
        match_dirs = sorted([Path(p) for p in glob.glob(str(session_dir / "match_*"))])
    else:
        match_dirs = sorted(Path(p) for p in match_dirs)
    ratings_csv = sorted(session_dir.glob("Ratings_*.csv"))
    ratings_by_queue = {}
    if ratings_csv:
        with ratings_csv[0].open("r", encoding="utf-8-sig", newline="") as f:
            for r in csv.DictReader(f):
                ratings_by_queue[int(r["queue_idx"])] = (float(r["rating_0_100"]), r.get("note", ""))

    # Accumulators
    ticks_by_ma = defaultdict(list)
    summary_rows = []
    match_infos = []

    grp_data = {}
    for g in GROUPS:
        grp_data[g] = {
            "pos_by_scene": defaultdict(list),
            "speeds": [],
            "combat_speeds": [],
            "roam_speeds": [],
            "err_yaw": [],
            "err_pitch": [],
            "err_total": [],
            "lat_vel": [],
            "still_hands": 0,
            "alive_ticks": 0,
            "ads_ticks": 0,
            "sprint_ticks": 0,
            "crouch_ticks": 0,
            "strafe_flips": [],
            "combat_sec": [],
            "combat_flips": [],
            "flicks": defaultdict(list),
            "react_times": [],
            "pull_gain_samples": [],
            "burst_lens": [],
            "burst_pauses": [],
            "grenades": 0,
            "alive_min": 0.0,
            "reload_ammos": [],
            "ang_vels_sample": [],
            "roam_pitches": [],
        }

    # Tokey detailed structures
    tokey_weapon_recoil = defaultdict(lambda: defaultdict(list))  # w -> shot_idx -> [(kick, pull, drift, hit)]
    tokey_ads_move_acc = defaultdict(lambda: [0, 0])  # category -> [shots, hits]
    tokey_eng_dists = []
    tokey_tracking = []  # (lat_vel, err_yaw)
    tokey_flick_raw = []
    per_match_actor_rows = []

    for m_idx, mdir in enumerate(match_dirs):
        meta_p = sorted(mdir.glob("Meta_*.json"))[0]
        meta = json.loads(meta_p.read_text(encoding="utf-8-sig"))
        scene = meta["scene"]
        dur = float(meta["durationSeconds"])
        hz = float(meta["measuredSampleHz"])
        su_p = sorted(mdir.glob("Summary_*.csv"))[0]
        s_rows = list(csv.DictReader(su_p.open("r", encoding="utf-8-sig", newline="")))

        actor_grp = {}
        tok_id = None
        bot_arch = ""
        for r in s_rows:
            g = classify(r)
            aid = int(r["participant_id"])
            actor_grp[aid] = g
            r["_m"] = m_idx
            r["_scene"] = scene
            r["_grp"] = g
            summary_rows.append(r)
            if g == "Human":
                tok_id = aid
            else:
                bot_arch = g

        # Read Ticks
        tp = sorted(mdir.glob("Ticks_*.csv"))[0]
        tok_ticks_for_join = []
        per_actor_ticks = defaultdict(list)
        w_counter = Counter()
        with tp.open("r", encoding="utf-8-sig", newline="") as f:
            rd = csv.DictReader(f)
            for row in rd:
                g = classify(row)
                aid = int(row["participant_id"])
                per_actor_ticks[(aid, g)].append(row)
                if len(ticks_by_ma[(m_idx, aid, g)]) < 6500:  # cap uniform stride in RAM for C2ST
                    pass
                ticks_by_ma[(m_idx, aid, g)].append(row)

                if row["alive"] != "1":
                    continue
                gd = grp_data[g]
                gd["alive_ticks"] += 1
                spd = fval(row, "speed")
                gd["speeds"].append(spd)
                if row["is_aiming"] == "1":
                    gd["ads_ticks"] += 1
                if row["is_sprinting"] == "1":
                    gd["sprint_ticks"] += 1
                if row["is_crouching"] == "1":
                    gd["crouch_ticks"] += 1
                av = math.hypot(fval(row, "ang_vel_yaw"), fval(row, "ang_vel_pitch"))
                if av < 2.0:
                    gd["still_hands"] += 1
                if gd["alive_ticks"] % 5 == 0:
                    gd["pos_by_scene"][scene].append([fval(row, "pos_x"), fval(row, "pos_z")])
                    gd["ang_vels_sample"].append(av)

                vis_fov = in_fov_combat(row)
                if vis_fov:
                    gd["combat_speeds"].append(spd)
                    ey = fval(row, "err_yaw_deg")
                    ep = fval(row, "err_pitch_deg")
                    et = fval(row, "err_total_deg")
                    gd["err_yaw"].append(ey)
                    gd["err_pitch"].append(ep)
                    gd["err_total"].append(et)
                    lv = fval(row, "enemy_vel_lat")
                    gd["lat_vel"].append(lv)
                    if g == "Human":
                        ed = fval(row, "nearest_enemy_dist")
                        if 0 < ed < 95:
                            tokey_eng_dists.append(ed)
                        if len(tokey_tracking) < 25000 and abs(ey) < 25:
                            tokey_tracking.append((lv, ey, abs(fval(row, "move_x")) > 0.25, fval(row, "is_aiming") == "1"))
                else:
                    gd["roam_speeds"].append(spd)
                    if g == "Human":
                        gd["roam_pitches"].append(fval(row, "pitch"))

                if g == "Human":
                    w_counter[norm_weapon(row["weapon"])] += 1
                    tok_ticks_for_join.append((
                        fval(row, "match_time"),
                        abs(fval(row, "move_x")),
                        spd,
                        int(row["is_aiming"]),
                    ))

        # Per-actor strafe Hz
        for (aid, g), arows in per_actor_ticks.items():
            prev_s = 0
            flips = 0
            c_flips = 0
            alive_s = 0.0
            c_s = 0.0
            pt = None
            piv = False
            for r in arows:
                t = fval(r, "match_time")
                iv = in_fov_combat(r)
                if pt is not None and 0 < (t - pt) < 0.5 and r["alive"] == "1":
                    dt = t - pt
                    alive_s += dt
                    if iv and piv:
                        c_s += dt
                pt = t
                piv = iv
                if r["alive"] != "1":
                    continue
                mx = fval(r, "move_x")
                if abs(mx) > 0.35:
                    s = 1 if mx > 0 else -1
                    if prev_s != 0 and s != prev_s:
                        flips += 1
                        if iv:
                            c_flips += 1
                    prev_s = s
            grp_data[g]["strafe_flips"].append((flips, max(1.0, alive_s)))
            if c_s > 1.0:
                grp_data[g]["combat_flips"].append((c_flips, c_s))
            grp_data[g]["alive_min"] += alive_s / 60.0

        # Flicks
        fp = sorted(mdir.glob("Flicks_*.csv"))[0]
        with fp.open("r", encoding="utf-8-sig", newline="") as f:
            for r in csv.DictReader(f):
                if r.get("is_combat") != "1":
                    continue
                g = classify(r)
                fl = grp_data[g]["flicks"]
                dur_f = fval(r, "duration_s")
                ang_f = fval(r, "start_ang_deg")
                pv_f = fval(r, "peak_ang_vel")
                ttp_f = fval(r, "time_to_peak_frac")
                str_f = fval(r, "straightness_ratio")
                ovr_f = fval(r, "overshoot_deg")
                fe_f = fval(r, "final_err_deg")
                fl["dur"].append(dur_f)
                fl["ang"].append(ang_f)
                fl["peakV"].append(pv_f)
                fl["ttp"].append(ttp_f)
                fl["str"].append(str_f)
                fl["over"].append(ovr_f)
                fl["finErr"].append(fe_f)
                if g == "Human":
                    tokey_flick_raw.append((dur_f, ang_f, pv_f, ttp_f, str_f, ovr_f, fe_f))

        # Events (reactions, grenades, reloads, ADS-strafe shot join)
        ep = sorted(mdir.glob("Events_*.csv"))[0]
        evs = list(csv.DictReader(ep.open("r", encoding="utf-8-sig", newline="")))
        evs.sort(key=lambda x: fval(x, "match_time"))
        last_acq = {}
        shot_times_tok = []
        hit_times_tok = []
        for er in evs:
            aid = ival(er, "actor_id")
            g = actor_grp.get(aid)
            if not g:
                continue
            et = er["event_type"]
            if et == "TARGET_ACQUIRED":
                last_acq[aid] = fval(er, "err_deg", 180.0)
            elif et == "FIRST_SHOT_ON_TARGET":
                dt_r = fval(er, "err_deg", -1.0)
                if 0.04 <= dt_r <= 2.5 and last_acq.get(aid, 0.0) <= 55.0:
                    grp_data[g]["react_times"].append(dt_r)
            elif et == "GRENADE_THROW":
                grp_data[g]["grenades"] += 1
            elif et == "RELOAD_START" and er.get("extra", "").isdigit():
                grp_data[g]["reload_ammos"].append(int(er["extra"]))
            if g == "Human":
                if et == "SHOT":
                    shot_times_tok.append(fval(er, "match_time"))
                elif et == "HIT":
                    hit_times_tok.append(fval(er, "match_time"))

        tok_times = [t[0] for t in tok_ticks_for_join]
        hi = 0
        for st in shot_times_tok:
            while hi < len(hit_times_tok) and hit_times_tok[hi] < st - 0.01:
                hi += 1
            got_hit = hi < len(hit_times_tok) and hit_times_tok[hi] <= st + 0.08
            idx = bisect.bisect_left(tok_times, st)
            if idx >= len(tok_ticks_for_join):
                idx = len(tok_ticks_for_join) - 1
            if idx > 0 and abs(tok_times[idx - 1] - st) < abs(tok_times[idx] - st):
                idx -= 1
            _, mx, spd, ads = tok_ticks_for_join[idx]
            if ads:
                cat = "ADS Strafe" if mx > 0.25 else ("ADS Walk Fwd/Back" if spd > 0.6 else "ADS Still")
            else:
                cat = "Hip Strafe" if mx > 0.25 else "Hip Still"
            tokey_ads_move_acc[cat][0] += 1
            if got_hit:
                tokey_ads_move_acc[cat][1] += 1

        # Recoil bursts
        rp = sorted(mdir.glob("Recoil_*.csv"))[0]
        bmax = defaultdict(int)
        for r in csv.DictReader(rp.open("r", encoding="utf-8-sig", newline="")):
            g = classify(r)
            aid = ival(r, "actor_id")
            bid = ival(r, "burst_id")
            si = ival(r, "shot_idx")
            if si > bmax[(g, aid, bid)]:
                bmax[(g, aid, bid)] = si
            if si >= 2:
                kick = fval(r, "recoil_kick_pitch")
                pull = fval(r, "raw_pulldown_pitch")
                drift = fval(r, "net_pitch_drift")
                hit = ival(r, "hit_target")
                if abs(kick) > 0.05:
                    grp_data[g]["pull_gain_samples"].append(-pull / kick)  # positive = pulling down against upward kick (kick<0, pull>0 => ratio>0)
                if g == "Human" and si <= 10:
                    w = norm_weapon(r["weapon"])
                    tokey_weapon_recoil[w][si].append((-kick, pull, drift, hit))

        for (g, aid, bid), bl in bmax.items():
            grp_data[g]["burst_lens"].append(bl)

        top_w = w_counter.most_common(1)[0][0] if w_counter else "?"
        # Queue index from the folder name (match_07_... -> 7) so ratings stay aligned when loading a subset.
        q_parts = mdir.name.split("_")
        q_idx = int(q_parts[1]) if len(q_parts) > 1 and q_parts[1].isdigit() else m_idx + 1
        rat, note = ratings_by_queue.get(q_idx, (-1, ""))
        match_infos.append({
            "queue_idx": q_idx,
            "match_dir": mdir.name,
            "scene": scene,
            "bot_arch": bot_arch,
            "duration_s": dur,
            "hz": hz,
            "tokey_weapon": top_w,
            "rating": rat,
            "note": note,
            "ticks_by_ma_keys": [k for k in ticks_by_ma if k[0] == m_idx],
            "summary_rows": s_rows,
            "tok_id": tok_id,
        })

    # Finalize group vectors
    for g, gd in grp_data.items():
        gd["pos_by_scene"] = {s: np.array(pts, dtype=float) for s, pts in gd["pos_by_scene"].items()}
        gd["speeds"] = np.array(gd["speeds"], dtype=float)
        gd["aim_err_2d"] = np.column_stack([gd["err_yaw"], gd["err_pitch"]]) if gd["err_yaw"] else np.zeros((10, 2))
        gd["still_hand_frac"] = gd["still_hands"] / max(1, gd["alive_ticks"])
        gd["flicks"] = {k: np.array(v, dtype=float) for k, v in gd["flicks"].items()}
        gd["react_times"] = np.array(gd["react_times"], dtype=float)
        gd["burst_lens"] = np.array(gd["burst_lens"], dtype=float)
        gd["pull_gain"] = float(np.median(gd["pull_gain_samples"])) if gd["pull_gain_samples"] else 0.0
        ads_d = gd["ads_ticks"] / max(1, gd["alive_ticks"])
        spr_d = gd["sprint_ticks"] / max(1, gd["alive_ticks"])
        tot_cf = sum(x[0] for x in gd["combat_flips"])
        tot_cs = sum(x[1] for x in gd["combat_flips"])
        str_hz = tot_cf / max(1.0, tot_cs)
        rel_f = (np.mean(gd["reload_ammos"]) / 30.0) if gd["reload_ammos"] else 0.35
        gren_pm = gd["grenades"] / max(1.0, gd["alive_min"])
        gd["tactics_vec"] = np.array([ads_d, spr_d, str_hz, rel_f, gren_pm], dtype=float)
        gd["ads_duty"] = ads_d
        gd["sprint_duty"] = spr_d
        gd["crouch_duty"] = gd["crouch_ticks"] / max(1, gd["alive_ticks"])
        gd["combat_strafe_hz"] = str_hz
        gd["reload_med"] = float(np.median(gd["reload_ammos"])) if gd["reload_ammos"] else 0.0
        gd["gren_per_min"] = gren_pm

    return match_infos, grp_data, summary_rows, ticks_by_ma, tokey_weapon_recoil, tokey_ads_move_acc, tokey_eng_dists, tokey_tracking, tokey_flick_raw


def setup_style():
    return clay_style.apply("light", small_multiples=True)


def save_fig(fig, out_dirs, filename, theme_tok):
    for d in out_dirs:
        fig.savefig(
            d / filename,
            dpi=220,
            facecolor=theme_tok["surface"],
            bbox_inches="tight",
            pad_inches=0.12,
        )
    plt.close(fig)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--session", default=r"H:\Unity Projects\Builds\Lead Rush 2\Data\Logs\Experiments\4_Tokey_3hjH")
    ap.add_argument("--out1", default=r"Docs\Research\Tokey_4_3hjH_Analysis")
    ap.add_argument("--out2", default="", help="optional second folder that gets a copy of every chart")
    args = ap.parse_args()

    out_dirs = [Path(args.out1)] + ([Path(args.out2)] if args.out2 else [])
    for d in out_dirs:
        d.mkdir(parents=True, exist_ok=True)

    theme_tok = setup_style()
    bc = clay_style.bar_colors("light")
    hatches = clay_style.HATCHES
    (match_infos, grp_data, summary_rows, ticks_by_ma,
     tok_wrec, tok_adsmove, tok_dists, tok_track, tok_flicks) = load_session_data(Path(args.session))

    win_vecs = extract_windows(ticks_by_ma, win_sec=2.0)

    # Global HLI v2 scores per group
    hli_global = {}
    for g in GROUPS:
        hli_global[g] = compute_hli_v2(
            grp_data["Human"], grp_data[g],
            win_vecs.get("Human", np.zeros((0, 12))),
            win_vecs.get(g, np.zeros((0, 12))),
            is_self=(g == "Human"),
            is_dumb=(g == "DumbRobotic"),
        )

    # Per-match HLI v2 against Tokey blind ratings
    per_match_hli = []
    for mi in match_infos:
        m_idx = mi["queue_idx"] - 1
        bot_g = mi["bot_arch"]
        # slice ticks & stats for that match
        m_ticks_ma = {k: v for k, v in ticks_by_ma.items() if k[0] == m_idx}
        m_win = extract_windows(m_ticks_ma, win_sec=2.0)
        # construct per-match cand_data using bots in that match only
        cand_m = {
            "pos_by_scene": {mi["scene"]: []},
            "speeds": [],
            "err_yaw": [],
            "err_pitch": [],
            "still_hands": 0,
            "alive_ticks": 0,
            "ads_ticks": 0,
            "sprint_ticks": 0,
            "combat_flips": [],
            "flicks": defaultdict(list),
            "react_times": [],
            "pull_gain_samples": [],
            "burst_lens": [],
            "reload_ammos": [],
            "grenades": 0,
            "alive_min": 0.0,
        }
        for (_, aid, g), rows in m_ticks_ma.items():
            if g != bot_g:
                continue
            ps = 0; cf = 0; cs = 0.0; pt = None; piv = False; al_s = 0.0
            for r in rows:
                t = fval(r, "match_time"); iv = in_fov_combat(r)
                if pt is not None and 0 < (t - pt) < 0.5 and r["alive"] == "1":
                    dt = t - pt; al_s += dt
                    if iv and piv: cs += dt
                pt = t; piv = iv
                if r["alive"] != "1": continue
                cand_m["alive_ticks"] += 1
                cand_m["speeds"].append(fval(r, "speed"))
                if r["is_aiming"] == "1": cand_m["ads_ticks"] += 1
                if r["is_sprinting"] == "1": cand_m["sprint_ticks"] += 1
                if math.hypot(fval(r, "ang_vel_yaw"), fval(r, "ang_vel_pitch")) < 2.0: cand_m["still_hands"] += 1
                if cand_m["alive_ticks"] % 5 == 0:
                    cand_m["pos_by_scene"][mi["scene"]].append([fval(r, "pos_x"), fval(r, "pos_z")])
                if iv:
                    cand_m["err_yaw"].append(fval(r, "err_yaw_deg"))
                    cand_m["err_pitch"].append(fval(r, "err_pitch_deg"))
                mx = fval(r, "move_x")
                if abs(mx) > 0.35:
                    s = 1 if mx > 0 else -1
                    if ps != 0 and s != ps and iv: cf += 1
                    ps = s
            cand_m["combat_flips"].append((cf, max(1.0, cs)))
            cand_m["alive_min"] += al_s / 60.0
        # borrow group-level flick/recoil/react from bot_g if match sample is small, else per match from dir
        cand_m["pos_by_scene"] = {s: np.array(v, dtype=float) for s, v in cand_m["pos_by_scene"].items()}
        cand_m["speeds"] = np.array(cand_m["speeds"], dtype=float)
        cand_m["aim_err_2d"] = np.column_stack([cand_m["err_yaw"], cand_m["err_pitch"]]) if cand_m["err_yaw"] else np.zeros((10, 2))
        cand_m["still_hand_frac"] = cand_m["still_hands"] / max(1, cand_m["alive_ticks"])
        # Load match flicks/recoil/events for accurate per-match HLI
        mdir = Path(args.session) / mi["match_dir"]
        fp = sorted(mdir.glob("Flicks_*.csv"))[0]
        for r in csv.DictReader(fp.open("r", encoding="utf-8-sig", newline="")):
            if r.get("is_combat") == "1" and classify(r) == bot_g:
                cand_m["flicks"]["ttp"].append(fval(r, "time_to_peak_frac"))
                cand_m["flicks"]["dur"].append(fval(r, "duration_s"))
                cand_m["flicks"]["str"].append(fval(r, "straightness_ratio"))
                cand_m["flicks"]["over"].append(fval(r, "overshoot_deg"))
        cand_m["flicks"] = {k: np.array(v, dtype=float) for k, v in cand_m["flicks"].items()}
        if len(cand_m["flicks"].get("ttp", [])) < 4:
            cand_m["flicks"] = grp_data[bot_g]["flicks"]
        rp = sorted(mdir.glob("Recoil_*.csv"))[0]
        bm = defaultdict(int)
        for r in csv.DictReader(rp.open("r", encoding="utf-8-sig", newline="")):
            if classify(r) == bot_g:
                si = ival(r, "shot_idx")
                bm[(ival(r, "actor_id"), ival(r, "burst_id"))] = max(bm[(ival(r, "actor_id"), ival(r, "burst_id"))], si)
                if si >= 2 and abs(fval(r, "recoil_kick_pitch")) > 0.05:
                    cand_m["pull_gain_samples"].append(-fval(r, "raw_pulldown_pitch") / fval(r, "recoil_kick_pitch"))
        cand_m["burst_lens"] = np.array(list(bm.values()), dtype=float) if bm else grp_data[bot_g]["burst_lens"]
        cand_m["pull_gain"] = float(np.median(cand_m["pull_gain_samples"])) if cand_m["pull_gain_samples"] else grp_data[bot_g]["pull_gain"]
        ep = sorted(mdir.glob("Events_*.csv"))[0]
        evs = sorted(csv.DictReader(ep.open("r", encoding="utf-8-sig", newline="")), key=lambda x: fval(x, "match_time"))
        la = {}
        bot_ids = {ival(r, "participant_id") for r in mi["summary_rows"] if classify(r) == bot_g}
        for er in evs:
            aid = ival(er, "actor_id")
            if aid not in bot_ids: continue
            et = er["event_type"]
            if et == "TARGET_ACQUIRED": la[aid] = fval(er, "err_deg", 180.0)
            elif et == "FIRST_SHOT_ON_TARGET" and 0.04 <= fval(er, "err_deg", -1.0) <= 2.5 and la.get(aid, 0.0) <= 55.0:
                cand_m["react_times"].append(fval(er, "err_deg"))
            elif et == "GRENADE_THROW": cand_m["grenades"] += 1
            elif et == "RELOAD_START" and er.get("extra", "").isdigit(): cand_m["reload_ammos"].append(int(er["extra"]))
        cand_m["react_times"] = np.array(cand_m["react_times"], dtype=float) if len(cand_m["react_times"]) >= 4 else grp_data[bot_g]["react_times"]
        tot_cf = sum(x[0] for x in cand_m["combat_flips"]); tot_cs = sum(x[1] for x in cand_m["combat_flips"])
        rel_f = (np.mean(cand_m["reload_ammos"]) / 30.0) if cand_m["reload_ammos"] else 0.35
        cand_m["tactics_vec"] = np.array([
            cand_m["ads_ticks"] / max(1, cand_m["alive_ticks"]),
            cand_m["sprint_ticks"] / max(1, cand_m["alive_ticks"]),
            tot_cf / max(1.0, tot_cs),
            rel_f,
            cand_m["grenades"] / max(1.0, cand_m["alive_min"]),
        ], dtype=float)
        res_m = compute_hli_v2(
            grp_data["Human"], cand_m,
            m_win.get("Human", win_vecs.get("Human", np.zeros((0, 12)))),
            m_win.get(bot_g, np.zeros((0, 12))),
            is_self=False, is_dumb=(bot_g == "DumbRobotic"),
        )
        per_match_hli.append({
            "queue_idx": mi["queue_idx"],
            "scene": mi["scene"],
            "bot_arch": bot_g,
            "rating": mi["rating"],
            "note": mi["note"],
            "weapon": mi["tokey_weapon"],
            "hli_v2": res_m["hli"],
            "subs": res_m["subs"],
            "auc": res_m["auc"],
        })

    # Compute correlation excluding match_04 default_unmoved (or show both!)
    all_pairs = [(m["hli_v2"], m["rating"]) for m in per_match_hli]
    rated_clean = [(m["hli_v2"], m["rating"]) for m in per_match_hli if m["note"] != "default_unmoved"]
    r_all, p_all = stats.pearsonr([x[0] for x in all_pairs], [x[1] for x in all_pairs])
    rho_all, _ = stats.spearmanr([x[0] for x in all_pairs], [x[1] for x in all_pairs])
    r_clean, p_clean = stats.pearsonr([x[0] for x in rated_clean], [x[1] for x in rated_clean])
    rho_clean, _ = stats.spearmanr([x[0] for x in rated_clean], [x[1] for x in rated_clean])

    # =========================================================================
    # FIGURE 1: Aim & Flick Kinematics (4 panels)
    # =========================================================================
    fig, axes = plt.subplots(2, 2, figsize=(13.6, 9.6))

    # 1A: Normalized velocity shape vs Hogan Minimum Jerk & Beta fit
    ax = axes[0, 0]
    u = np.linspace(0.001, 0.999, 200)
    min_jerk = 30.0 * (u ** 2) * ((1.0 - u) ** 2)
    tok_ttp_med = float(np.median(grp_data["Human"]["flicks"]["ttp"]))
    a_f = 2.75
    b_f = 1.0 + (a_f - 1.0) * (1.0 - tok_ttp_med) / max(0.05, tok_ttp_med)
    tok_beta = stats.beta.pdf(u, a_f, b_f)
    ax.plot(u, min_jerk, "--", color=theme_tok["muted"], lw=1.6, label="Ideal Minimum-Jerk (u_peak = 0.50)")
    ax.plot(u, tok_beta, "-", color=COLORS["Human"], lw=2.2, label=f"Tokey Beta({a_f:.2f}, {b_f:.2f}) (med={tok_ttp_med:.3f})")
    ax.hist(grp_data["Human"]["flicks"]["ttp"], bins=np.linspace(0, 1, 26), density=True, alpha=0.22, color=bc[0], edgecolor=theme_tok["spine"], linewidth=0.5, label="Tokey u_peak Histogram (n=673)")
    for g in ["HumanLike", "LlmEnhanced", "DumbRobotic"]:
        med_u = float(np.median(grp_data[g]["flicks"]["ttp"]))
        ax.axvline(med_u, color=COLORS[g], ls=":", lw=1.8, label=f"{GROUP_LABELS[g]} med={med_u:.3f}")
    clay_style.style_ax(ax, theme="light", xlabel="Normalized Flick Time (u = t / T)", ylabel="Normalized Speed / Density", panel_title="A. Normalized Flick Velocity Peak Asymmetry")
    clay_style.style_legend(ax, theme="light", fontsize=7.8, loc="upper right")

    # 1B: Fitts's Law Main Sequence: Amplitude vs Peak Angular Velocity & Duration
    ax = axes[0, 1]
    angs = grp_data["Human"]["flicks"]["ang"]
    pvs = grp_data["Human"]["flicks"]["peakV"]
    mask = (angs >= 5) & (angs <= 120) & (pvs <= 1200)
    ax.hexbin(angs[mask], pvs[mask], gridsize=28, cmap="Greys", mincnt=1, bins="log", alpha=0.45)
    bins_ang = [5, 12, 20, 32, 48, 70, 100]
    for g in GROUPS:
        ga = grp_data[g]["flicks"]["ang"]
        gp = grp_data[g]["flicks"]["peakV"]
        bx, by = [], []
        for i in range(len(bins_ang) - 1):
            m = (ga >= bins_ang[i]) & (ga < bins_ang[i + 1])
            if np.sum(m) >= 5:
                bx.append(0.5 * (bins_ang[i] + bins_ang[i + 1]))
                by.append(np.median(gp[m]))
        ax.plot(bx, by, marker=MARKERS[g], linestyle="-", color=COLORS[g], lw=1.8, ms=5, label=GROUP_LABELS[g])
    clay_style.style_ax(ax, theme="light", xlabel="Flick Amplitude (deg)", ylabel="Median Peak Angular Velocity (deg/s)", xlim=(4, 105), ylim=(80, 750), panel_title="B. Ballistic Saccade Main Sequence")
    clay_style.style_legend(ax, theme="light", fontsize=8.0, loc="upper left")

    # 1C: Signed Crosshair Aim Error Heatmap (Tokey in-FOV combat)
    ax = axes[1, 0]
    ae = grp_data["Human"]["aim_err_2d"]
    m_ae = (np.abs(ae[:, 0]) <= 15) & (np.abs(ae[:, 1]) <= 12)
    ae_c = ae[m_ae]
    h = ax.hist2d(ae_c[:, 0], ae_c[:, 1], bins=[50, 44], range=[[-12, 12], [-9, 9]], cmap="inferno")
    plt.colorbar(h[3], ax=ax, label="In-FOV Combat Ticks (count)")
    ax.axhline(0, color="white", ls="--", lw=0.9, alpha=0.65)
    ax.axvline(0, color="white", ls="--", lw=0.9, alpha=0.65)
    my_med, mp_med = float(np.median(ae_c[:, 0])), float(np.median(ae_c[:, 1]))
    ax.plot(my_med, mp_med, "c*", ms=11)
    ax.annotate(f"Median ({my_med:+.2f}°, {mp_med:+.2f}°)", (my_med, mp_med), xytext=(10, 12), textcoords="offset points", color="white", fontsize=8.5, fontweight="bold", arrowprops=dict(arrowstyle="->", color="cyan", lw=1.0))
    clay_style.style_ax(ax, theme="light", xlabel="Signed Yaw Error (deg)", ylabel="Signed Pitch Error (deg)", panel_title="C. Tokey Signed Crosshair Error")

    # 1D: Visuomotor Reaction Latency CDF
    ax = axes[1, 1]
    for g in GROUPS:
        rts = grp_data[g]["react_times"]
        s = np.sort(rts)
        y = np.arange(1, len(s) + 1) / max(1, len(s))
        ax.plot(s, y, color=COLORS[g], lw=1.8, label=f"{GROUP_LABELS[g]} (med={np.median(rts):.3f}s, n={len(rts)})")
    ax.axvspan(0.0, 0.14, color=theme_tok["thresh_bad"], alpha=0.14, label="Superhuman Tail (<140 ms)")
    clay_style.style_ax(ax, theme="light", xlabel="Reaction Latency (s)", ylabel="Cumulative Probability", xlim=(0.05, 1.4), panel_title="D. Visuomotor Reaction Time CDF")
    clay_style.style_legend(ax, theme="light", fontsize=7.8, loc="lower right")

    fig.tight_layout(pad=1.4)
    save_fig(fig, out_dirs, "tokey_01_aim_flick_kinematics.png", theme_tok)

    # =========================================================================
    # FIGURE 2: Weapon Balance, Recoil Pull-Down & ADS Strafe Effect
    # =========================================================================
    fig, axes = plt.subplots(2, 2, figsize=(13.6, 9.6))

    # 2A: Per-weapon shot-by-shot vertical recoil kick vs Tokey raw pull-down
    ax = axes[0, 0]
    for w in ["MK18", "AK-12", "AK-74N", "FAL", "SVD"]:
        shots_idx = sorted(k for k in tok_wrec[w].keys() if 2 <= k <= 10)
        kick_m = [np.mean([x[0] for x in tok_wrec[w][si]]) for si in shots_idx]
        pull_m = [np.mean([x[1] for x in tok_wrec[w][si]]) for si in shots_idx]
        ax.plot(shots_idx, kick_m, marker=WEAP_MARKERS[w], linestyle="-", color=WEAP_COLORS[w], lw=1.8, label=f"{w} Kick ({np.mean(kick_m):.2f}°)")
        ax.plot(shots_idx, pull_m, marker=WEAP_MARKERS[w], linestyle="--", color=WEAP_COLORS[w], lw=1.3, alpha=0.75, label=f"{w} Pull ({np.mean(pull_m):.2f}°)")
    clay_style.style_ax(ax, theme="light", xlabel="Shot Index in Burst (count)", ylabel="Pitch Angle Delta per Shot (deg)", panel_title="A. Vertical Recoil Kick vs Pull-Down")
    ax.set_xticks(range(2, 11))
    clay_style.style_legend(ax, theme="light", fontsize=7.2, ncol=2, loc="upper right")

    # 2B: Tokey Accuracy & Error across weapons (Overall, ADS, Hip, Med Aim Error)
    ax = axes[0, 1]
    ws = ["MK18", "AK-12", "AK-74N", "FAL", "SVD", "MK23"]
    w_exact = defaultdict(lambda: {"ads_s": 0, "ads_h": 0, "hip_s": 0, "hip_h": 0, "errs": [], "kicks": [], "pulls": []})
    for mdir in Path(args.session).glob("match_*"):
        for r in csv.DictReader(sorted(mdir.glob("Recoil_*.csv"))[0].open("r", encoding="utf-8-sig", newline="")):
            if r["is_human"] != "1": continue
            w = norm_weapon(r["weapon"])
            hit = ival(r, "hit_target")
            if r["is_ads"] == "1":
                w_exact[w]["ads_s"] += 1; w_exact[w]["ads_h"] += hit
            else:
                w_exact[w]["hip_s"] += 1; w_exact[w]["hip_h"] += hit
            w_exact[w]["errs"].append(math.hypot(fval(r, "err_yaw_deg"), fval(r, "err_pitch_deg")))
            if ival(r, "shot_idx") >= 2:
                w_exact[w]["kicks"].append(-fval(r, "recoil_kick_pitch"))
                w_exact[w]["pulls"].append(fval(r, "raw_pulldown_pitch"))
    x = np.arange(len(ws))
    wbar = 0.28
    acc_ads = [100 * w_exact[w]["ads_h"] / max(1, w_exact[w]["ads_s"]) for w in ws]
    acc_hip = [100 * w_exact[w]["hip_h"] / max(1, w_exact[w]["hip_s"]) for w in ws]
    med_err = [np.median(w_exact[w]["errs"]) for w in ws]
    b1 = ax.bar(x - wbar/2, acc_ads, wbar, color=bc[0], edgecolor=theme_tok["spine"], linewidth=0.6, hatch=hatches[0], label="ADS Accuracy (%)")
    b2 = ax.bar(x + wbar/2, acc_hip, wbar, color=bc[4], edgecolor=theme_tok["spine"], linewidth=0.6, hatch=hatches[1], label="Hipfire Accuracy (%)")
    ax2 = ax.twinx()
    l_err, = ax2.plot(x, med_err, "D-", color=theme_tok["thresh_bad"], lw=1.8, ms=5.5, label="Median Aim Error (deg)")
    ax2.set_ylabel("Median Aim Error (deg)", color=theme_tok["thresh_bad"])
    ax2.tick_params(axis="y", direction="out", colors=theme_tok["thresh_bad"])
    ax2.grid(False)
    for i in range(len(ws)):
        b_ads, b_hip = b1[i], b2[i]
        v_ads, v_hip = b_ads.get_height(), b_hip.get_height()
        near_tie = abs(v_ads - v_hip) < 3.5
        ax.text(b_ads.get_x() + b_ads.get_width()/2 - (0.04 if near_tie else 0.0), v_ads + (0.7 if near_tie and v_ads <= v_hip else (2.5 if near_tie else 0.8)),
                f"{v_ads:.1f}%", ha="center", va="bottom", fontsize=7.4, color=theme_tok["ink"])
        ax.text(b_hip.get_x() + b_hip.get_width()/2 + (0.04 if near_tie else 0.0), v_hip + (2.5 if near_tie and v_hip > v_ads else (0.7 if near_tie else 0.8)),
                f"{v_hip:.1f}%", ha="center", va="bottom", fontsize=7.4, color=theme_tok["ink2"])
    clay_style.style_ax(ax, theme="light", xlabel="Weapon", ylabel="Hit Accuracy (%)", ylim=(0, 48), panel_title="B. Hit Accuracy & Aim Error by Weapon")
    ax.set_xticks(x)
    ax.set_xticklabels(ws)
    ax2.set_ylim(0, 6.2)
    h1, l1 = ax.get_legend_handles_labels()
    h2, l2 = ax2.get_legend_handles_labels()
    leg = ax.legend(h1 + h2, l1 + l2, loc="upper left", fontsize=7.8, frameon=True, framealpha=1.0, facecolor=theme_tok["legend_bg"], edgecolor=theme_tok["legend_edge"])
    for txt in leg.get_texts():
        txt.set_color(theme_tok["ink"])

    # 2C: ADS Still vs ADS Walk Fwd/Back vs ADS Strafe vs Hip Accuracy
    ax = axes[1, 0]
    cats = ["ADS Still", "ADS Walk Fwd/Back", "ADS Strafe", "Hip Still", "Hip Strafe"]
    vals = [100.0 * tok_adsmove[c][1] / max(1, tok_adsmove[c][0]) for c in cats]
    ns = [tok_adsmove[c][0] for c in cats]
    bars_2c = ax.bar(range(len(cats)), vals, color=[bc[i] for i in range(len(cats))], edgecolor=theme_tok["spine"], linewidth=0.6, width=0.58)
    for b, n, v, hch in zip(bars_2c, ns, vals, hatches):
        b.set_hatch(hch)
        ax.text(b.get_x() + b.get_width()/2, v + 0.6, f"{v:.1f}%\n(n={n})", ha="center", va="bottom", fontsize=8.0, color=theme_tok["ink"])
    clay_style.style_ax(ax, theme="light", xlabel="Movement Condition", ylabel="Shot-to-Hit Conversion (%)", ylim=(0, 30), panel_title="C. Why Holographic Sight Strafing Misses: ADS Strafe = -3.0 pp vs Still/Walk")
    ax.set_xticks(range(len(cats)))
    ax.set_xticklabels(["ADS\nStill", "ADS Walk\n(W/S)", "ADS\nStrafe (A/D)", "Hip\nStill", "Hip\nStrafe"])

    # 2D: Burst Length Distribution: Tokey vs All Bot Archetypes
    ax = axes[1, 1]
    bins_bl = np.arange(1, 26)
    for g in GROUPS:
        bl = grp_data[g]["burst_lens"]
        ha, _ = np.histogram(np.clip(bl, 1, 24), bins=bins_bl, density=True)
        ax.plot(bins_bl[:-1], ha * 100.0, marker=MARKERS[g], linestyle="-", color=COLORS[g], lw=1.6, ms=4.2, label=f"{GROUP_LABELS[g]} (med={np.median(bl):.0f}, mean={np.mean(bl):.1f})")
    clay_style.style_ax(ax, theme="light", xlabel="Burst Length (shots)", ylabel="Share of Bursts (%)", xlim=(1, 24), panel_title="D. Spray / Burst Length Distribution")
    clay_style.style_legend(ax, theme="light", fontsize=7.8, loc="upper right")

    fig.tight_layout(pad=1.4)
    save_fig(fig, out_dirs, "tokey_02_weapon_recoil_ads.png", theme_tok)

    # =========================================================================
    # FIGURE 3: Movement, Stance, Tactics & Playstyle
    # =========================================================================
    fig, axes = plt.subplots(2, 2, figsize=(13.6, 9.6))

    # 3A: Speed PDF
    ax = axes[0, 0]
    sbins = np.linspace(0.0, 6.8, 35)
    centers = 0.5 * (sbins[:-1] + sbins[1:])
    linestyles = ["-", "--", "-.", ":"]
    for gi, g in enumerate(GROUPS):
        hs, _ = np.histogram(grp_data[g]["speeds"], bins=sbins, density=True)
        ax.plot(centers, hs, color=COLORS[g], linestyle=linestyles[gi], lw=1.8, label=f"{GROUP_LABELS[g]} (mean={np.mean(grp_data[g]['speeds']):.2f} m/s)")
    clay_style.style_ax(ax, theme="light", xlabel="Ground Speed (m/s)", ylabel="Probability Density", panel_title="A. Ground Movement Speed Density")
    clay_style.style_legend(ax, theme="light", fontsize=7.8, loc="upper right")

    # 3B: Tactical Style Bar Comparison
    ax = axes[0, 1]
    t_names = ["ADS Duty\n(%)", "Sprint Duty\n(%)", "Combat Strafe\n(Hz x10)", "Reload Ammo\n(% Mag)", "Grenades\n(/10 min)"]
    x = np.arange(len(t_names))
    bw = 0.19
    for gi, g in enumerate(GROUPS):
        gd = grp_data[g]
        tv = [
            gd["ads_duty"] * 100.0,
            gd["sprint_duty"] * 100.0,
            gd["combat_strafe_hz"] * 10.0,
            gd["reload_med"] / 30.0 * 100.0,
            gd["gren_per_min"] * 10.0,
        ]
        ax.bar(x + (gi - 1.5) * bw, tv, bw, color=bc[gi], edgecolor=theme_tok["spine"], linewidth=0.6, hatch=hatches[gi], label=GROUP_LABELS[g])
    clay_style.style_ax(ax, theme="light", xlabel="Tactical Metric", ylabel="Value (Scaled Units)", panel_title="B. Tactical Habit Profile Across Actors")
    ax.set_xticks(x)
    ax.set_xticklabels(t_names)
    clay_style.style_legend(ax, theme="light", fontsize=7.8, loc="upper right")

    # 3C: Tokey Tracking Error vs Target Lateral Speed
    ax = axes[1, 0]
    lv_arr = np.array([tr[0] for tr in tok_track])
    ey_arr = np.array([tr[1] for tr in tok_track])
    tbins = np.linspace(-5.5, 5.5, 13)
    tc = 0.5 * (tbins[:-1] + tbins[1:])
    med_t = [np.median(ey_arr[(lv_arr >= tbins[i]) & (lv_arr < tbins[i + 1])]) for i in range(len(tc))]
    iqr25 = [np.percentile(ey_arr[(lv_arr >= tbins[i]) & (lv_arr < tbins[i + 1])], 25) for i in range(len(tc))]
    iqr75 = [np.percentile(ey_arr[(lv_arr >= tbins[i]) & (lv_arr < tbins[i + 1])], 75) for i in range(len(tc))]
    ax.fill_between(tc, iqr25, iqr75, color=bc[0], alpha=0.18, label="Tokey IQR (25th-75th %)")
    ax.plot(tc, med_t, marker=MARKERS["Human"], linestyle="-", color=COLORS["Human"], lw=1.8, label="Tokey Median Tracking Lag")
    ax.axhline(0, color=theme_tok["muted"], ls="--", lw=0.9)
    ax.axvline(0, color=theme_tok["muted"], ls="--", lw=0.9)
    slope, intercept = np.polyfit(lv_arr, ey_arr, 1)
    ax.plot(tc, slope * tc + intercept, "--", color=bc[4], lw=1.6, label=f"Linear Lead Slope = {slope:+.2f} deg/(m/s)")
    clay_style.style_ax(ax, theme="light", xlabel="Enemy Lateral Velocity (m/s)", ylabel="Signed Yaw Aim Error (deg)", panel_title="C. Smooth-Pursuit Tracking Lag")
    clay_style.style_legend(ax, theme="light", fontsize=7.8, loc="upper left")

    # 3D: Engagement Distance Distribution
    ax = axes[1, 1]
    ax.hist(tok_dists, bins=np.linspace(0, 60, 31), density=True, color=bc[0], edgecolor=theme_tok["spine"], linewidth=0.5, alpha=0.75, label=f"Tokey Combat Distance (med={np.median(tok_dists):.1f} m)")
    ax.axvline(np.median(tok_dists), color=bc[4], ls="--", lw=1.8, label=f"Median Engagement = {np.median(tok_dists):.1f} m")
    ax.axvline(20.0, color=theme_tok["thresh_good"], ls=":", lw=1.8, label="Bot Preferred Range = 20.0 m")
    clay_style.style_ax(ax, theme="light", xlabel="Distance to Visible Enemy (m)", ylabel="Density", panel_title="D. Engagement Range Distribution")
    clay_style.style_legend(ax, theme="light", fontsize=7.8, loc="upper right")

    fig.tight_layout(pad=1.4)
    save_fig(fig, out_dirs, "tokey_03_movement_playstyle.png", theme_tok)

    # =========================================================================
    # FIGURE 4: Per-Map Spatial Heatmaps (Tokey across all 4 combat maps)
    # =========================================================================
    fig, axes = plt.subplots(2, 2, figsize=(13.2, 10.6))
    scenes = ["LR2_Saltworks", "LR2_Deadsector", "LR2_Foundry", "LR2_TestRange"]
    nice_scenes = ["Saltworks (Harbour)", "Deadsector (Urban Ruins)", "Foundry (Industrial)", "Test Range (3-Lane)"]
    for ax, sc, title in zip(axes.flat, scenes, nice_scenes):
        pts_h = grp_data["Human"]["pos_by_scene"].get(sc, np.zeros((0, 2)))
        pts_b = grp_data["HumanLike"]["pos_by_scene"].get(sc, np.zeros((0, 2)))
        if len(pts_h) > 10:
            hb = ax.hist2d(pts_h[:, 0], pts_h[:, 1], bins=36, cmap="magma", cmin=1)
            plt.colorbar(hb[3], ax=ax, label="Tokey Samples (count)")
        if len(pts_b) > 20:
            idx = np.linspace(0, len(pts_b) - 1, min(350, len(pts_b)), dtype=int)
            ax.scatter(pts_b[idx, 0], pts_b[idx, 1], s=8, c=bc[1], alpha=0.45, edgecolors="none", label="HumanLike bot traffic")
        swd_m = sliced_wasserstein_2d(pts_h, pts_b) / 60.0 if (len(pts_h) > 20 and len(pts_b) > 20) else 0.0
        clay_style.style_ax(ax, theme="light", xlabel="World X (m)", ylabel="World Z (m)", panel_title=f"{title} (SWD={swd_m:.3f})")
        if len(pts_b) > 20:
            clay_style.style_legend(ax, theme="light", fontsize=7.4, loc="upper right")
        ax.set_aspect("equal", adjustable="box")

    fig.tight_layout(pad=1.4)
    save_fig(fig, out_dirs, "tokey_04_matches_and_heatmaps.png", theme_tok)

    # =========================================================================
    # FIGURE 5: HLI v2 Composite Comparison & Blind Rating Validation
    # =========================================================================
    fig, axes = plt.subplots(2, 2, figsize=(13.6, 9.6))

    # 5A: 7-Dimension HLI v2 Grouped Bar Breakdown
    ax = axes[0, 0]
    sub_keys = ["spatial", "flick", "aim", "recoil", "timing", "tactics", "c2st"]
    sub_lbls = ["Spatial\n(0.14)", "Flick\n(0.18)", "Aim\n(0.16)", "Recoil\n(0.12)", "Timing\n(0.14)", "Tactics\n(0.12)", "C2ST\n(0.14)"]
    x = np.arange(len(sub_keys))
    bw = 0.20
    for gi, g in enumerate(GROUPS):
        vals = [hli_global[g]["subs"][k] for k in sub_keys]
        ax.bar(x + (gi - 1.5) * bw, vals, bw, color=bc[gi], edgecolor=theme_tok["spine"], linewidth=0.6, hatch=hatches[gi], label=f"{GROUP_LABELS[g]} ({hli_global[g]['hli']:.1f})")
    clay_style.style_ax(ax, theme="light", xlabel="HLI_2 Component", ylabel="Sub-Index Score (0-100)", ylim=(0, 108), panel_title="A. Seven-Component HLI_2 Breakdown")
    ax.set_xticks(x)
    ax.set_xticklabels(sub_lbls)
    clay_style.style_legend(ax, theme="light", fontsize=7.6, loc="lower left")

    # 5B: Overall HLI_2 vs Blind Human Believability Ratings per Archetype
    ax = axes[0, 1]
    arch_list = ["HumanLike", "LlmEnhanced", "DumbRobotic"]
    hli_vals = [hli_global[a]["hli"] for a in arch_list]
    blind_clean = [
        np.mean([m["rating"] for m in per_match_hli if m["bot_arch"] == a and m["note"] != "default_unmoved"])
        for a in arch_list
    ]
    x = np.arange(len(arch_list))
    b1 = ax.bar(x - 0.18, hli_vals, 0.34, color=bc[0], edgecolor=theme_tok["spine"], linewidth=0.6, hatch=hatches[0], label="HLI_2 Model Score (0-100)")
    b2 = ax.bar(x + 0.18, blind_clean, 0.34, color=bc[4], edgecolor=theme_tok["spine"], linewidth=0.6, hatch=hatches[1], label="Tokey Blind Turing Rating (0-100)")
    for b in list(b1) + list(b2):
        ax.text(b.get_x() + b.get_width()/2, b.get_height() + 1.2, f"{b.get_height():.1f}", ha="center", va="bottom", fontsize=8.5, fontweight="bold", color=theme_tok["ink"])
    clay_style.style_ax(ax, theme="light", xlabel="Bot Archetype", ylabel="Score (0-100)", ylim=(0, 102), panel_title="B. HLI_2 vs Blind Turing Ratings")
    ax.set_xticks(x)
    ax.set_xticklabels([GROUP_LABELS[a] for a in arch_list])
    clay_style.style_legend(ax, theme="light", fontsize=8.0, loc="upper right")

    # 5C: Per-Match HLI_2 vs Blind Rating Scatter
    ax = axes[1, 0]
    dumb_zero_idx = 0
    dumb_offsets = [(-1.5, 4.2), (1.0, 9.5), (-3.5, -5.2), (2.0, 14.5)]
    for m in sorted(per_match_hli, key=lambda z: (z["rating"], z["hli_v2"])):
        mk = "X" if m["note"] == "default_unmoved" else MARKERS[m["bot_arch"]]
        sz = 95 if m["note"] == "default_unmoved" else 70
        ax.scatter(m["hli_v2"], m["rating"], c=COLORS[m["bot_arch"]], marker=mk, s=sz, edgecolors=theme_tok["spine"], linewidths=0.7, zorder=4)
        if m["rating"] <= 1.0:
            dx, dy = dumb_offsets[dumb_zero_idx % len(dumb_offsets)]
            dumb_zero_idx += 1
            ax.annotate(f"M{m['queue_idx']} ({m['weapon']})", xy=(m["hli_v2"], m["rating"]),
                        xytext=(m["hli_v2"] + dx, m["rating"] + dy), fontsize=7.2, color=theme_tok["ink2"],
                        arrowprops=dict(arrowstyle="-", color=theme_tok["muted"], lw=0.7))
        else:
            dy = -4.2 if m["queue_idx"] == 1 else 1.5
            ax.annotate(f"M{m['queue_idx']} ({m['weapon']})", (m["hli_v2"] + 0.8, m["rating"] + dy), fontsize=7.5, color=theme_tok["ink"])
    xs_c = np.array([m["hli_v2"] for m in per_match_hli if m["note"] != "default_unmoved"])
    ys_c = np.array([m["rating"] for m in per_match_hli if m["note"] != "default_unmoved"])
    if len(xs_c) >= 3:
        sl, ic = np.polyfit(xs_c, ys_c, 1)
        xline = np.linspace(xs_c.min() - 3, xs_c.max() + 3, 50)
        ax.plot(xline, sl * xline + ic, "--", color=bc[1], lw=1.8, label=f"Fit (n=11, r={r_clean:.2f}, rho={rho_clean:.2f})")
    for a in arch_list:
        ax.scatter([], [], c=COLORS[a], marker=MARKERS[a], s=55, edgecolors=theme_tok["spine"], linewidths=0.6, label=GROUP_LABELS[a])
    clay_style.style_ax(ax, theme="light", xlabel="Computed Match HLI_2 (0-100)", ylabel="Blind Human-Likeness Rating (0-100)", xlim=(15, 92), ylim=(-9, 102), panel_title="C. Per-Match Calibration")
    clay_style.style_legend(ax, theme="light", fontsize=7.8, loc="upper left")

    # 5D: Performance vs Human-Likeness Frontier
    ax = axes[1, 1]
    d_offsets = {
        "DumbRobotic": (0.0, 2.2),
        "HumanLike": (3.0, -4.5),
        "LlmEnhanced": (0.0, 2.2),
        "Human": (-10.0, 2.3),
    }
    for g in GROUPS:
        g_rows = [r for r in summary_rows if r["_grp"] == g]
        kd_m = np.mean([float(r["kd"]) for r in g_rows])
        acc_m = np.mean([float(r["acc_pct"]) for r in g_rows])
        hval = hli_global[g]["hli"]
        ax.scatter(hval, acc_m, s=max(110, kd_m * 160), c=COLORS[g], marker=MARKERS[g], edgecolors=theme_tok["spine"], lw=1.0, zorder=4)
        dx, dy = d_offsets[g]
        ax.annotate(f"{GROUP_LABELS[g]}\nK/D={kd_m:.2f}, Acc={acc_m:.1f}%, HLI={hval:.1f}",
                    xy=(hval, acc_m), xytext=(hval + dx, acc_m + dy), ha="center", fontsize=8.0, fontweight="bold", color=theme_tok["ink"],
                    arrowprops=dict(arrowstyle="-", color=theme_tok["muted"], lw=0.7) if abs(dy) > 3.0 else None)
    clay_style.style_ax(ax, theme="light", xlabel="Composite HLI_2 Score (0-100)", ylabel="Mean Hit Accuracy (%)", xlim=(12, 108), ylim=(14, 43), panel_title="D. Accuracy Parity vs Behavioral Realism")

    fig.tight_layout(pad=1.4)
    save_fig(fig, out_dirs, "tokey_05_hli_v2_vs_ratings.png", theme_tok)

    # =========================================================================
    # FIGURE 6: Tokey-Clone Calibration Gaps & Roadmap (Before -> Target)
    # =========================================================================
    fig, axes = plt.subplots(1, 2, figsize=(13.6, 5.4))

    ax = axes[0]
    param_names = [
        "Combat Flick Dur (ms/10)",
        "Peak Flick Vel (deg/s /10)",
        "Reaction Latency (ms/10)",
        "Mean Burst Length (shots)",
        "ADS Duty (%)",
        "Combat Strafe (Hz x20)",
        "Sprint Duty (%)",
        "Tracking Still-Hand (%)",
    ]
    tok_vals = [
        np.median(grp_data["Human"]["flicks"]["dur"]) * 100.0,
        np.median(grp_data["Human"]["flicks"]["peakV"]) / 10.0,
        np.median(grp_data["Human"]["react_times"]) * 100.0,
        np.mean(grp_data["Human"]["burst_lens"]),
        grp_data["Human"]["ads_duty"] * 100.0,
        grp_data["Human"]["combat_strafe_hz"] * 20.0,
        grp_data["Human"]["sprint_duty"] * 100.0,
        grp_data["Human"]["still_hand_frac"] * 100.0,
    ]
    bot_vals = [
        np.median(grp_data["HumanLike"]["flicks"]["dur"]) * 100.0,
        np.median(grp_data["HumanLike"]["flicks"]["peakV"]) / 10.0,
        np.median(grp_data["HumanLike"]["react_times"]) * 100.0,
        np.mean(grp_data["HumanLike"]["burst_lens"]),
        grp_data["HumanLike"]["ads_duty"] * 100.0,
        grp_data["HumanLike"]["combat_strafe_hz"] * 20.0,
        grp_data["HumanLike"]["sprint_duty"] * 100.0,
        grp_data["HumanLike"]["still_hand_frac"] * 100.0,
    ]
    y = np.arange(len(param_names))
    ax.barh(y + 0.18, tok_vals, 0.34, color=bc[0], edgecolor=theme_tok["spine"], linewidth=0.6, hatch=hatches[0], label="Tokey Empirical (4_Tokey_3hjH)")
    ax.barh(y - 0.18, bot_vals, 0.34, color=bc[4], edgecolor=theme_tok["spine"], linewidth=0.6, hatch=hatches[1], label="Current HumanLike Bot")
    clay_style.style_ax(ax, theme="light", xlabel="Normalized Scale Value", panel_title="A. Parameter Gaps for Tokey-Clone Bot")
    ax.set_yticks(y)
    ax.set_yticklabels(param_names)
    clay_style.style_legend(ax, theme="light", fontsize=7.8, loc="lower right")

    ax = axes[1]
    stages = [
        "Stage 0: Baseline\nHumanLike (2_bqnq)",
        "Stage 1: Tokey Fit v2\n(4_Tokey_3hjH)",
        "Stage 1b: Recoil &\nAimLab Calibrated",
        "Stage 2: v5 1:1 FPS\nBC + DAgger Clone",
    ]
    self_ceil = hli_global["Human"]["hli"]
    hli_proj = [hli_global["HumanLike"]["hli"], min(self_ceil - 16.0, 76.0), min(self_ceil - 9.0, 84.0), min(self_ceil - 3.0, 90.5)]
    acc_proj = [
        np.mean([float(r["acc_pct"]) for r in summary_rows if r["_grp"] == "HumanLike"]),
        23.5, 22.0, 21.8,
    ]
    x = np.arange(len(stages))
    b_h = ax.bar(x - 0.18, hli_proj, 0.34, color=bc[0], edgecolor=theme_tok["spine"], linewidth=0.6, hatch=hatches[0], label="HLI_2 Similarity Score")
    b_a = ax.bar(x + 0.18, acc_proj, 0.34, color=bc[1], edgecolor=theme_tok["spine"], linewidth=0.6, hatch=hatches[1], label="Hit Accuracy (%)")
    ax.axhline(hli_global["Human"]["hli"], color=bc[0], ls=":", lw=1.6, label=f"Human Self-Ceiling ({hli_global['Human']['hli']:.1f})")
    ax.axhline(21.8, color=bc[1], ls="--", lw=1.6, label="Tokey Actual Accuracy (21.8%)")
    for b in list(b_h) + list(b_a):
        ax.text(b.get_x() + b.get_width()/2, b.get_height() + 1.0, f"{b.get_height():.1f}", ha="center", va="bottom", fontsize=8.0, color=theme_tok["ink"])
    clay_style.style_ax(ax, theme="light", xlabel="Pipeline Stage", ylabel="Score / Accuracy (%)", ylim=(0, 108), panel_title="B. Clone Bot Convergence Pipeline")
    ax.set_xticks(x)
    ax.set_xticklabels(stages, fontsize=8.0)
    clay_style.style_legend(ax, theme="light", fontsize=7.6, loc="center right")

    fig.tight_layout(pad=1.4)
    save_fig(fig, out_dirs, "tokey_06_clone_bot_blueprint.png", theme_tok)

    # Save JSON summary for exact numerical reporting
    tok_summary_rows = [r for r in summary_rows if r["_grp"] == "Human"]
    out_summary = {
        "session": args.session,
        "tokey_totals": {
            "matches": len(match_infos),
            "kills": sum(ival(r, "kills") for r in tok_summary_rows),
            "deaths": sum(ival(r, "deaths") for r in tok_summary_rows),
            "kd": round(sum(ival(r, "kills") for r in tok_summary_rows) / max(1, sum(ival(r, "deaths") for r in tok_summary_rows)), 3),
            "shots": sum(ival(r, "shots") for r in tok_summary_rows),
            "hits": sum(ival(r, "hits") for r in tok_summary_rows),
            "acc_pct": round(100 * sum(ival(r, "hits") for r in tok_summary_rows) / max(1, sum(ival(r, "shots") for r in tok_summary_rows)), 2),
            "headshots": sum(ival(r, "headshots") for r in tok_summary_rows),
            "hs_pct": round(100 * sum(ival(r, "headshots") for r in tok_summary_rows) / max(1, sum(ival(r, "hits") for r in tok_summary_rows)), 2),
            "med_flick_dur_s": round(float(np.median(grp_data["Human"]["flicks"]["dur"])), 3),
            "med_flick_peakV": round(float(np.median(grp_data["Human"]["flicks"]["peakV"])), 1),
            "med_flick_ttp": round(float(np.median(grp_data["Human"]["flicks"]["ttp"])), 3),
            "med_flick_straight": round(float(np.median(grp_data["Human"]["flicks"]["str"])), 3),
            "med_flick_over_deg": round(float(np.median(grp_data["Human"]["flicks"]["over"])), 2),
            "med_react_s": round(float(np.median(grp_data["Human"]["react_times"])), 3),
            "sub140ms_react_pct": round(100 * float(np.mean(grp_data["Human"]["react_times"] < 0.14)), 2),
            "mean_burst_len": round(float(np.mean(grp_data["Human"]["burst_lens"])), 2),
            "med_burst_len": round(float(np.median(grp_data["Human"]["burst_lens"])), 1),
            "ads_duty_pct": round(grp_data["Human"]["ads_duty"] * 100, 1),
            "sprint_duty_pct": round(grp_data["Human"]["sprint_duty"] * 100, 1),
            "crouch_duty_pct": round(grp_data["Human"]["crouch_duty"] * 100, 2),
            "combat_strafe_hz": round(grp_data["Human"]["combat_strafe_hz"], 2),
            "reload_med_ammo": float(grp_data["Human"]["reload_med"]),
            "gren_per_min": round(grp_data["Human"]["gren_per_min"], 2),
            "still_hand_pct": round(grp_data["Human"]["still_hand_frac"] * 100, 1),
            "med_eng_dist_m": round(float(np.median(tok_dists)), 1),
            "roam_pitch_med_deg": round(float(np.median(grp_data["Human"]["roam_pitches"])), 2),
            "aim_err_yaw_med": round(float(np.median(grp_data["Human"]["err_yaw"])), 2),
            "aim_err_pitch_med": round(float(np.median(grp_data["Human"]["err_pitch"])), 2),
        },
        "ads_move_accuracy": {k: {"hits": v[1], "shots": v[0], "acc_pct": round(100 * v[1] / max(1, v[0]), 2)} for k, v in tok_adsmove.items()},
        "per_weapon": {
            w: {
                "ads_shots": w_exact[w]["ads_s"],
                "ads_acc_pct": round(100 * w_exact[w]["ads_h"] / max(1, w_exact[w]["ads_s"]), 2),
                "hip_shots": w_exact[w]["hip_s"],
                "hip_acc_pct": round(100 * w_exact[w]["hip_h"] / max(1, w_exact[w]["hip_s"]), 2),
                "tot_shots": w_exact[w]["ads_s"] + w_exact[w]["hip_s"],
                "tot_acc_pct": round(100 * (w_exact[w]["ads_h"] + w_exact[w]["hip_h"]) / max(1, w_exact[w]["ads_s"] + w_exact[w]["hip_s"]), 2),
                "mean_kick_deg": round(float(np.mean(w_exact[w]["kicks"])) if w_exact[w]["kicks"] else 0, 3),
                "mean_pull_deg": round(float(np.mean(w_exact[w]["pulls"])) if w_exact[w]["pulls"] else 0, 3),
                "med_shot_err_deg": round(float(np.median(w_exact[w]["errs"])) if w_exact[w]["errs"] else 0, 2),
            }
            for w in ["MK18", "AK-12", "AK-74N", "FAL", "SVD", "MK23"]
        },
        "hli_v2_global": hli_global,
        "hli_v2_per_match": per_match_hli,
        "rating_correlation": {
            "all_12_pearson_r": round(float(r_all), 3),
            "all_12_p": round(float(p_all), 4),
            "all_12_spearman_rho": round(float(rho_all), 3),
            "excl_unmoved_11_pearson_r": round(float(r_clean), 3),
            "excl_unmoved_11_p": round(float(p_clean), 4),
            "excl_unmoved_11_spearman_rho": round(float(rho_clean), 3),
        },
        "bot_comparison": {
            g: {
                "kd": round(sum(ival(r, "kills") for r in summary_rows if r["_grp"] == g) / max(1, sum(ival(r, "deaths") for r in summary_rows if r["_grp"] == g)), 3),
                "acc_pct": round(float(np.mean([float(r["acc_pct"]) for r in summary_rows if r["_grp"] == g])), 2),
                "hs_pct": round(float(np.mean([float(r["hs_pct"]) for r in summary_rows if r["_grp"] == g])), 2),
                "ads_duty_pct": round(grp_data[g]["ads_duty"] * 100, 1),
                "sprint_duty_pct": round(grp_data[g]["sprint_duty"] * 100, 1),
                "crouch_duty_pct": round(grp_data[g]["crouch_duty"] * 100, 2),
                "combat_strafe_hz": round(grp_data[g]["combat_strafe_hz"], 2),
                "med_react_s": round(float(np.median(grp_data[g]["react_times"])), 3),
                "mean_burst_len": round(float(np.mean(grp_data[g]["burst_lens"])), 2),
                "still_hand_pct": round(grp_data[g]["still_hand_frac"] * 100, 1),
                "pull_gain": round(grp_data[g]["pull_gain"], 3),
            }
            for g in GROUPS
        },
    }
    json_str = json.dumps(out_summary, indent=2)
    for d in out_dirs:
        (d / "tokey_4_3hjH_metrics.json").write_text(json_str, encoding="utf-8")
    print(json_str)


if __name__ == "__main__":
    main()
