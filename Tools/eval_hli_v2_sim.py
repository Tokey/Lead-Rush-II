#!/usr/bin/env python3
"""Evaluate simulated bot telemetry against Tokey's 4_Tokey_3hjH human reference
using the exact unchanged HLI v2 metric from Tools/analyze_tokey_profile.py.

Reports side-by-side Old Bot (HumanLike) vs New Bot (HumanFitted) HLI_2 scores,
all 7 sub-scores, raw kinematic/tactical gaps, and the top C2ST separating window
features for recursive self-improvement until HumanFitted HLI_2 >= 90.0.
"""

import argparse
import csv
import json
import math
import sys
from collections import defaultdict
from pathlib import Path

import numpy as np
from scipy import stats

SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))
import analyze_tokey_profile as atp  # noqa: E402

WINDOW_FEATURE_NAMES = [
    "move_speed",
    "move_speed_std",
    "ang_vel_mean",
    "ang_vel_p90",
    "still_hand_frac",
    "ads_duty",
    "sprint_duty",
    "crouch_duty",
    "strafe_hz",
    "fire_duty",
    "combat_err_yaw",
    "combat_err_pitch",
]


def find_match_dirs(sim_root: Path):
    metas = sorted(sim_root.rglob("Meta_*.json"))
    dirs = []
    seen = set()
    for m in metas:
        d = m.parent
        if d not in seen:
            seen.add(d)
            dirs.append(d)
    return dirs


def load_sim_groups(sim_root: Path, match_dirs=None):
    if match_dirs is None:
        match_dirs = find_match_dirs(sim_root)
    if not match_dirs:
        raise FileNotFoundError(f"No Meta_*.json found under {sim_root}")

    ticks_by_ma = defaultdict(list)
    summary_rows = []
    grp_data = {}

    def ensure_grp(g):
        if g not in grp_data:
            grp_data[g] = {
                "pos_by_scene": defaultdict(list),
                "speeds": [],
                "err_yaw": [],
                "err_pitch": [],
                "still_hands": 0,
                "alive_ticks": 0,
                "ads_ticks": 0,
                "sprint_ticks": 0,
                "crouch_ticks": 0,
                "strafe_flips": [],
                "combat_flips": [],
                "flicks": defaultdict(list),
                "react_times": [],
                "pull_gain_samples": [],
                "burst_lens": [],
                "grenades": 0,
                "alive_min": 0.0,
                "reload_ammos": [],
            }
        return grp_data[g]

    for m_idx, mdir in enumerate(match_dirs):
        meta_p = sorted(mdir.glob("Meta_*.json"))[0]
        meta = json.loads(meta_p.read_text(encoding="utf-8-sig"))
        scene = meta["scene"]
        su_p = sorted(mdir.glob("Summary_*.csv"))[0]
        s_rows = list(csv.DictReader(su_p.open("r", encoding="utf-8-sig", newline="")))

        actor_grp = {}
        for r in s_rows:
            if str(r.get("is_human", "0")) == "1":
                g = "Human"
            else:
                g = str(r.get("archetype", "HumanLike")).strip() or "HumanLike"
            aid = int(r["participant_id"])
            actor_grp[aid] = g
            r["_m"] = m_idx
            r["_scene"] = scene
            r["_grp"] = g
            summary_rows.append(r)
            ensure_grp(g)

        tp = sorted(mdir.glob("Ticks_*.csv"))[0]
        per_actor_ticks = defaultdict(list)
        with tp.open("r", encoding="utf-8-sig", newline="") as f:
            for row in csv.DictReader(f):
                aid = int(row["participant_id"])
                g = actor_grp.get(aid) or (
                    "Human" if str(row.get("is_human", "0")) == "1" else str(row.get("archetype", "HumanLike")).strip()
                )
                per_actor_ticks[(aid, g)].append(row)
                ticks_by_ma[(m_idx, aid, g)].append(row)
                if row["alive"] != "1":
                    continue
                gd = ensure_grp(g)
                gd["alive_ticks"] += 1
                gd["speeds"].append(atp.fval(row, "speed"))
                if row["is_aiming"] == "1":
                    gd["ads_ticks"] += 1
                if row["is_sprinting"] == "1":
                    gd["sprint_ticks"] += 1
                if row["is_crouching"] == "1":
                    gd["crouch_ticks"] += 1
                av = math.hypot(atp.fval(row, "ang_vel_yaw"), atp.fval(row, "ang_vel_pitch"))
                if av < 2.0:
                    gd["still_hands"] += 1
                if gd["alive_ticks"] % 5 == 0:
                    gd["pos_by_scene"][scene].append([atp.fval(row, "pos_x"), atp.fval(row, "pos_z")])
                if atp.in_fov_combat(row):
                    gd["err_yaw"].append(atp.fval(row, "err_yaw_deg"))
                    gd["err_pitch"].append(atp.fval(row, "err_pitch_deg"))

        for (aid, g), arows in per_actor_ticks.items():
            prev_s = 0
            flips = 0
            c_flips = 0
            alive_s = 0.0
            c_s = 0.0
            pt = None
            piv = False
            for r in arows:
                t = atp.fval(r, "match_time")
                iv = atp.in_fov_combat(r)
                if pt is not None and 0 < (t - pt) < 0.5 and r["alive"] == "1":
                    dt = t - pt
                    alive_s += dt
                    if iv and piv:
                        c_s += dt
                pt = t
                piv = iv
                if r["alive"] != "1":
                    continue
                mx = atp.fval(r, "move_x")
                if abs(mx) > 0.35:
                    s = 1 if mx > 0 else -1
                    if prev_s != 0 and s != prev_s:
                        flips += 1
                        if iv:
                            c_flips += 1
                    prev_s = s
            gd = ensure_grp(g)
            gd["strafe_flips"].append((flips, max(1.0, alive_s)))
            if c_s > 1.0:
                gd["combat_flips"].append((c_flips, c_s))
            gd["alive_min"] += alive_s / 60.0

        fp = sorted(mdir.glob("Flicks_*.csv"))[0]
        with fp.open("r", encoding="utf-8-sig", newline="") as f:
            for r in csv.DictReader(f):
                if r.get("is_combat") != "1":
                    continue
                aid = atp.ival(r, "actor_id")
                g = actor_grp.get(aid) or str(r.get("archetype", "HumanLike")).strip()
                fl = ensure_grp(g)["flicks"]
                fl["dur"].append(atp.fval(r, "duration_s"))
                fl["ang"].append(atp.fval(r, "start_ang_deg"))
                fl["peakV"].append(atp.fval(r, "peak_ang_vel"))
                fl["ttp"].append(atp.fval(r, "time_to_peak_frac"))
                fl["str"].append(atp.fval(r, "straightness_ratio"))
                fl["over"].append(atp.fval(r, "overshoot_deg"))
                fl["finErr"].append(atp.fval(r, "final_err_deg"))

        ep = sorted(mdir.glob("Events_*.csv"))[0]
        evs = sorted(csv.DictReader(ep.open("r", encoding="utf-8-sig", newline="")), key=lambda x: atp.fval(x, "match_time"))
        last_acq = {}
        for er in evs:
            aid = atp.ival(er, "actor_id")
            g = actor_grp.get(aid)
            if not g:
                continue
            gd = ensure_grp(g)
            et = er["event_type"]
            if et == "TARGET_ACQUIRED":
                last_acq[aid] = atp.fval(er, "err_deg", 180.0)
            elif et == "FIRST_SHOT_ON_TARGET":
                dt_r = atp.fval(er, "err_deg", -1.0)
                if 0.04 <= dt_r <= 2.5 and last_acq.get(aid, 0.0) <= 55.0:
                    gd["react_times"].append(dt_r)
            elif et == "GRENADE_THROW":
                gd["grenades"] += 1
            elif et == "RELOAD_START" and er.get("extra", "").isdigit():
                gd["reload_ammos"].append(int(er["extra"]))

        rp = sorted(mdir.glob("Recoil_*.csv"))[0]
        bmax = defaultdict(int)
        for r in csv.DictReader(rp.open("r", encoding="utf-8-sig", newline="")):
            aid = atp.ival(r, "actor_id")
            g = actor_grp.get(aid) or str(r.get("archetype", "HumanLike")).strip()
            bid = atp.ival(r, "burst_id")
            si = atp.ival(r, "shot_idx")
            if si > bmax[(g, aid, bid)]:
                bmax[(g, aid, bid)] = si
            if si >= 2:
                kick = atp.fval(r, "recoil_kick_pitch")
                pull = atp.fval(r, "raw_pulldown_pitch")
                if abs(kick) > 0.05:
                    ensure_grp(g)["pull_gain_samples"].append(-pull / kick)
        for (g, aid, bid), bl in bmax.items():
            ensure_grp(g)["burst_lens"].append(bl)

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

    return grp_data, summary_rows, ticks_by_ma


def summarize_metrics(gd, s_rows, group_name):
    rows = [r for r in s_rows if r["_grp"] == group_name]
    # Schema 5 Summary writes shots/hits; older logs wrote shots_fired/shots_hit.
    shots = sum(atp.ival(r, "shots") if "shots" in r else atp.ival(r, "shots_fired") for r in rows)
    hits = sum(atp.ival(r, "hits") if "hits" in r else atp.ival(r, "shots_hit") for r in rows)
    kills = sum(atp.ival(r, "kills") for r in rows)
    deaths = sum(atp.ival(r, "deaths") for r in rows)
    fl = gd["flicks"]
    rt = gd["react_times"]
    return {
        "n_actors": len(rows),
        "kills": kills,
        "deaths": deaths,
        "kd": round(kills / max(1, deaths), 2),
        "acc_pct": round(100.0 * hits / max(1, shots), 2),
        "still_hand_pct": round(100.0 * gd["still_hand_frac"], 2),
        "ads_duty_pct": round(100.0 * gd["ads_duty"], 2),
        "sprint_duty_pct": round(100.0 * gd["sprint_duty"], 2),
        "crouch_duty_pct": round(100.0 * gd["crouch_duty"], 3),
        "combat_strafe_hz": round(gd["combat_strafe_hz"], 3),
        "reload_med_ammo": round(gd["reload_med"], 1),
        "gren_per_min": round(gd["gren_per_min"], 2),
        "flick_n": int(len(fl.get("ttp", []))),
        "med_flick_ttp": round(float(np.median(fl["ttp"])), 3) if len(fl.get("ttp", [])) else 0.0,
        "med_flick_dur_s": round(float(np.median(fl["dur"])), 3) if len(fl.get("dur", [])) else 0.0,
        "med_flick_str": round(float(np.median(fl["str"])), 3) if len(fl.get("str", [])) else 0.0,
        "med_flick_over_deg": round(float(np.median(fl["over"])), 2) if len(fl.get("over", [])) else 0.0,
        "med_react_s": round(float(np.median(rt)), 3) if len(rt) else 0.0,
        "sub140_react_pct": round(100.0 * float(np.mean(rt < 0.140)), 2) if len(rt) else 0.0,
        "mean_burst": round(float(np.mean(gd["burst_lens"])), 2) if len(gd["burst_lens"]) else 0.0,
        "pull_gain": round(gd["pull_gain"], 3),
        "aim_err_sd": round(float(np.std(gd["aim_err_2d"])), 2) if len(gd["aim_err_2d"]) else 0.0,
        "mean_speed": round(float(np.mean(gd["speeds"])), 2) if len(gd["speeds"]) else 0.0,
    }


def top_c2st_separators(ref_win, cand_win):
    if len(ref_win) < 5 or len(cand_win) < 5:
        return []
    out = []
    for idx, name in enumerate(WINDOW_FEATURE_NAMES):
        rm = float(np.mean(ref_win[:, idx]))
        rs = float(np.std(ref_win[:, idx]))
        cm = float(np.mean(cand_win[:, idx]))
        z = abs(cm - rm) / max(1e-4, rs)
        out.append({"feature": name, "ref_mean": round(rm, 3), "cand_mean": round(cm, 3), "z_gap": round(z, 2)})
    out.sort(key=lambda x: x["z_gap"], reverse=True)
    return out[:6]


def mean_sample_hz(match_dirs):
    """Mean measuredSampleHz over Meta_*.json files (the recorder logs one tick per rendered frame)."""
    hz = []
    for d in match_dirs:
        for m in sorted(Path(d).glob("Meta_*.json")):
            try:
                hz.append(float(json.loads(m.read_text(encoding="utf-8-sig")).get("measuredSampleHz", 0.0)))
            except (ValueError, OSError):
                pass
    hz = [h for h in hz if h > 0]
    return round(float(np.mean(hz)), 1) if hz else 0.0


def ceiling_splits(ref_root: Path):
    """Whole-match splits of the reference session: label -> (reference dirs, candidate dirs).

    even/odd, first/last half and a scene-balanced split, each in both directions, so every half is the
    reference exactly once. Shared by the fair human ceiling and the matched bot comparison.
    """
    dirs = sorted(Path(p) for p in ref_root.glob("match_*") if p.is_dir())
    if len(dirs) < 4:
        return {}

    def scene_of(d):
        meta = sorted(Path(d).glob("Meta_*.json"))
        return json.loads(meta[0].read_text(encoding="utf-8-sig")).get("scene", "?") if meta else "?"

    by_scene = defaultdict(list)
    for d in dirs:
        by_scene[scene_of(d)].append(d)
    sa, sb = [], []
    for sc in sorted(by_scene):
        for k, d in enumerate(by_scene[sc]):
            (sa if k % 2 == 0 else sb).append(d)
    half = len(dirs) // 2
    base = {
        "even_vs_odd": (dirs[0::2], dirs[1::2]),
        "first_vs_last": (dirs[:half], dirs[half:]),
        "scene_balanced": (sa, sb),
    }
    out = {}
    for name, (a, b) in base.items():
        out[name] = (a, b)
        out[name + "_rev"] = (b, a)
    return out


def matched_vs_halves(ref_root: Path, ceiling, sim_grp, sim_win_map, groups):
    """Score each bot group against the SAME 6-match reference halves the fair ceiling uses, paired per split.

    The headline compares a bot (scored against all 12 reference matches) with the human (6 matches against
    the other 6), and HLI_2 grows with the amount of data on both sides, so that ratio is not like for like.
    Here both sides use the same reference half. The bot still has fewer candidate matches (4 maps against 6),
    and fewer matches score lower, so this comparison leans against the bot.
    """
    splits = ceiling_splits(ref_root)
    if not splits or not ceiling or "splits" not in ceiling:
        return {}
    res = {g: {} for g in groups}
    for label, (ref_dirs, _cand_dirs) in splits.items():
        if label not in ceiling["splits"]:
            continue
        _infos, grp, _s, ticks, *_ = atp.load_session_data(ref_root, match_dirs=ref_dirs)
        win = atp.extract_windows(ticks, win_sec=2.0).get("Human", np.zeros((0, 12)))
        for g in groups:
            r = atp.compute_hli_v2(grp["Human"], sim_grp[g], win, sim_win_map.get(g, np.zeros((0, 12))),
                                   is_self=False, is_dumb=(g == "DumbRobotic"))
            h = ceiling["splits"][label]
            res[g][label] = {"bot": r["hli"], "bot_gate": r["gate"], "bot_subs": r["subs"],
                             "human": h["hli"], "human_gate": h["gate"]}
        del grp, ticks, win
    out = {}
    for g, per in res.items():
        if not per:
            continue
        b = np.array([v["bot"] for v in per.values()], dtype=float)
        h = np.array([v["human"] for v in per.values()], dtype=float)
        hu = np.array([v["human"] / max(1e-6, v["human_gate"]) for v in per.values()], dtype=float)
        d = b - h
        out[g] = {
            "bot_mean": round(float(b.mean()), 2),
            "human_mean": round(float(h.mean()), 2),
            "human_ungated_mean": round(float(hu.mean()), 2),
            "paired_diff_mean": round(float(d.mean()), 2),
            "paired_diff_sd": round(float(d.std(ddof=1)), 2) if len(d) > 1 else 0.0,
            "bot_over_human_pct": round(100.0 * float(b.mean()) / max(1e-6, float(h.mean())), 1),
            "bot_over_human_ungated_pct": round(100.0 * float(b.mean()) / max(1e-6, float(hu.mean())), 1),
            "splits": per,
        }
    return out


def fair_human_ceiling(ref_root: Path, cache_path: Path):
    """HLI_2 of the human against the human, split by WHOLE matches (not interleaved samples).

    compute_hli_v2(is_self=True) splits time-ordered samples [::2]/[1::2], so both halves come from the same
    seconds of the same matches and it scores ~95.5. A bot is compared with different matches, so the fair
    ceiling scores one set of the human's matches against the rest: even/odd, first/last half and a
    scene-balanced split, both directions (the score is not symmetric). Cached per reference folder.
    """
    if cache_path.exists():
        cached = json.loads(cache_path.read_text(encoding="utf-8"))
        if cached.get("ref") == str(ref_root) and cached.get("splits"):
            if "mean_ungated" not in cached:
                cached["mean_ungated"] = round(float(np.mean(
                    [v["hli"] / max(1e-6, v["gate"]) for v in cached["splits"].values()])), 2)
                cache_path.write_text(json.dumps(cached, indent=2), encoding="utf-8")
            return cached
    splits = ceiling_splits(ref_root)
    if not splits:
        return {}
    dirs = sorted(Path(p) for p in ref_root.glob("match_*") if p.is_dir())
    cache = {}

    def load(sub):
        key = tuple(str(d) for d in sub)
        if key not in cache:
            infos, grp, _s, ticks, *_ = atp.load_session_data(ref_root, match_dirs=sub)
            win = atp.extract_windows(ticks, win_sec=2.0)
            cache[key] = (infos, grp["Human"], win.get("Human", np.zeros((0, 12))))
        return cache[key]

    out = {"ref": str(ref_root), "n_matches": len(dirs), "splits": {}}
    for label, (x, y) in splits.items():
        _, gx, wx = load(x)   # x = reference half
        _, gy, wy = load(y)   # y = candidate half
        r = atp.compute_hli_v2(gx, gy, wx, wy, is_self=False, is_dumb=False)
        out["splits"][label] = r
    vals = [v["hli"] for v in out["splits"].values()]
    out["mean"] = round(float(np.mean(vals)), 2)
    out["sd"] = round(float(np.std(vals, ddof=1)), 2)
    out["min"] = round(float(np.min(vals)), 2)
    out["max"] = round(float(np.max(vals)), 2)
    out["subs_mean"] = {
        k: round(float(np.mean([v["subs"][k] for v in out["splits"].values()])), 2)
        for k in next(iter(out["splits"].values()))["subs"]
    }
    # The sub-140 ms gate fires on the human's own match-to-match spread (one half reacts faster than the other);
    # bots almost never trip it, so report the human score without the gate as well.
    out["mean_ungated"] = round(float(np.mean([v["hli"] / max(1e-6, v["gate"]) for v in out["splits"].values()])), 2)
    cache_path.parent.mkdir(parents=True, exist_ok=True)
    cache_path.write_text(json.dumps(out, indent=2), encoding="utf-8")
    return out


def jackknife_over_matches(sim_root: Path, match_dirs, ref_human, ref_win, groups):
    """Leave-one-match-out jackknife SE of HLI_2 and each pillar (noise of a single benchmark run)."""
    n = len(match_dirs)
    if n < 3:
        return {}
    loo = defaultdict(list)
    for k in range(n):
        keep = [d for i, d in enumerate(match_dirs) if i != k]
        grp, _s, ticks = load_sim_groups(sim_root, match_dirs=keep)
        win = atp.extract_windows(ticks, win_sec=2.0)
        for g in groups:
            if g not in grp:
                continue
            r = atp.compute_hli_v2(ref_human, grp[g], ref_win, win.get(g, np.zeros((0, 12))),
                                   is_self=False, is_dumb=(g == "DumbRobotic"))
            loo[g].append(r)
    out = {}
    for g, rs in loo.items():
        if len(rs) < 3:
            continue
        m = len(rs)

        def se(vals):
            vals = np.array(vals, dtype=float)
            return float(math.sqrt((m - 1) / m * np.sum((vals - vals.mean()) ** 2)))

        out[g] = {
            "hli_se": round(se([r["hli"] for r in rs]), 2),
            "subs_se": {k: round(se([r["subs"][k] for r in rs]), 2) for k in rs[0]["subs"]},
            "loo_hli": [r["hli"] for r in rs],
        }
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--ref", default=r"H:\Unity Projects\Builds\Lead Rush 2\Data\Logs\Experiments\4_Tokey_3hjH")
    ap.add_argument("--sim", required=True)
    ap.add_argument("--iter", type=int, default=0)
    ap.add_argument("--history", default=r"Logs\LR2_HLI_SelfImprove\history.json")
    ap.add_argument("--out-json", default="")
    ap.add_argument("--ceiling-cache", default=r"Logs\LR2_HLI_SelfImprove\fair_human_ceiling.json")
    ap.add_argument("--no-jackknife", action="store_true")
    ap.add_argument("--no-matched", action="store_true",
                    help="skip scoring the bots against the same 6-match reference halves as the human ceiling")
    args = ap.parse_args()

    print(f"Loading Tokey reference from {args.ref} ...")
    _, ref_grp, ref_sum, ref_ticks, *_ = atp.load_session_data(Path(args.ref))
    ref_win_map = atp.extract_windows(ref_ticks, win_sec=2.0)
    ref_win = ref_win_map["Human"]
    ref_summary = summarize_metrics(ref_grp["Human"], ref_sum, "Human")

    print(f"Loading simulation telemetry from {args.sim} ...")
    sim_dirs = find_match_dirs(Path(args.sim))
    sim_grp, sim_sum, sim_ticks = load_sim_groups(Path(args.sim), match_dirs=sim_dirs)
    sim_win_map = atp.extract_windows(sim_ticks, win_sec=2.0)

    ref_dirs = sorted(p for p in Path(args.ref).glob("match_*") if p.is_dir())
    results = {"iter": args.iter, "sim": str(args.sim), "tokey_ref": ref_summary, "groups": {},
               "sample_hz": {"ref": mean_sample_hz(ref_dirs), "sim": mean_sample_hz(sim_dirs)},
               "n_sim_matches": len(sim_dirs)}
    print("\n================ HLI v2 EVALUATION vs 4_Tokey_3hjH ================")
    for g in sorted(sim_grp.keys()):
        if g == "Human":
            continue
        gd = sim_grp[g]
        cw = sim_win_map.get(g, np.zeros((0, 12)))
        hli = atp.compute_hli_v2(
            ref_grp["Human"],
            gd,
            ref_win,
            cw,
            is_self=False,
            is_dumb=(g == "DumbRobotic"),
        )
        m_stats = summarize_metrics(gd, sim_sum, g)
        seps = top_c2st_separators(ref_win, cw)
        results["groups"][g] = {"hli_v2": hli, "metrics": m_stats, "top_c2st_gaps": seps}

        print(f"\n--- Group: {g} ---")
        print(f"HLI_2 = {hli['hli']:.2f}%  (gate={hli['gate']:.3f}, C2ST AUC={hli['auc']:.3f})")
        print(
            "  Sub-scores: "
            + ", ".join(f"{k}={v:.1f}" for k, v in hli["subs"].items())
        )
        print(
            f"  Combat: K={m_stats['kills']} D={m_stats['deaths']} K/D={m_stats['kd']} Acc={m_stats['acc_pct']}% | "
            f"Burst={m_stats['mean_burst']} (ref {ref_summary['mean_burst']}) PullGain={m_stats['pull_gain']} (ref {ref_summary['pull_gain']})"
        )
        print(
            f"  Kinematics: Still={m_stats['still_hand_pct']}% (ref {ref_summary['still_hand_pct']}%) | "
            f"Flick ttp={m_stats['med_flick_ttp']} (ref {ref_summary['med_flick_ttp']}) dur={m_stats['med_flick_dur_s']} (ref {ref_summary['med_flick_dur_s']}) "
            f"str={m_stats['med_flick_str']} over={m_stats['med_flick_over_deg']} | "
            f"React={m_stats['med_react_s']}s <140ms={m_stats['sub140_react_pct']}%"
        )
        print(
            f"  Tactics: ADS={m_stats['ads_duty_pct']}% (ref {ref_summary['ads_duty_pct']}%) | "
            f"Sprint={m_stats['sprint_duty_pct']}% (ref {ref_summary['sprint_duty_pct']}%) | "
            f"StrafeHz={m_stats['combat_strafe_hz']} (ref {ref_summary['combat_strafe_hz']}) | "
            f"Rel={m_stats['reload_med_ammo']} (ref {ref_summary['reload_med_ammo']}) | "
            f"Gren/m={m_stats['gren_per_min']} (ref {ref_summary['gren_per_min']})"
        )
        if seps:
            print("  Top C2ST 2s-window gaps:")
            for sp in seps:
                print(f"    {sp['feature']:<18s}: cand={sp['cand_mean']:<7} ref={sp['ref_mean']:<7} |z|={sp['z_gap']}")

    if not args.no_jackknife:
        print("\nLeave-one-match-out jackknife (noise of this run) ...")
        jk = jackknife_over_matches(Path(args.sim), sim_dirs, ref_grp["Human"], ref_win,
                                    [g for g in sim_grp if g != "Human"])
        for g, j in jk.items():
            results["groups"][g]["jackknife"] = j
            print(f"  {g}: HLI_2 SE = {j['hli_se']:.2f} pp | pillar SE: "
                  + ", ".join(f"{k}={v:.1f}" for k, v in j["subs_se"].items()))

    print("\nFair human ceiling (the human's matches scored against his other matches) ...")
    ceiling = fair_human_ceiling(Path(args.ref), Path(args.ceiling_cache)) if args.ceiling_cache else {}
    if ceiling:
        results["fair_human_ceiling"] = {k: ceiling[k] for k in ("mean", "sd", "min", "max", "mean_ungated", "subs_mean", "n_matches")}
        print(f"  human vs human HLI_2: mean {ceiling['mean']:.2f} (SD {ceiling['sd']:.2f}, range {ceiling['min']:.2f}-{ceiling['max']:.2f}; "
              f"{ceiling['mean_ungated']:.2f} without the sub-140 ms gate) over {len(ceiling['splits'])} whole-match splits | pillar means: "
              + ", ".join(f"{k}={v:.1f}" for k, v in ceiling["subs_mean"].items()))
        if not args.no_matched:
            print("  matched comparison: bots scored against the same 6-match reference halves ...")
            matched = matched_vs_halves(Path(args.ref), ceiling, sim_grp, sim_win_map,
                                        [g for g in sim_grp if g != "Human"])
            for g, m in matched.items():
                results["groups"][g]["matched_vs_halves"] = m
                print(f"    {g}: bot {m['bot_mean']:.2f} vs human {m['human_mean']:.2f} on the same halves "
                      f"(paired diff {m['paired_diff_mean']:+.2f}, SD {m['paired_diff_sd']:.2f}); "
                      f"bot / human = {m['bot_over_human_pct']:.1f}% ({m['bot_over_human_ungated_pct']:.1f}% against the ungated human)")
    print(f"  tick rate: reference {results['sample_hz']['ref']} Hz, simulation {results['sample_hz']['sim']} Hz "
          "(flick and still-hand features depend on it)")

    if args.history:
        hp = Path(args.history)
        hp.parent.mkdir(parents=True, exist_ok=True)
        hist = json.loads(hp.read_text(encoding="utf-8")) if hp.exists() else []
        hist.append(results)
        hp.write_text(json.dumps(hist, indent=2), encoding="utf-8")

    if args.out_json:
        op = Path(args.out_json)
        op.parent.mkdir(parents=True, exist_ok=True)
        op.write_text(json.dumps(results, indent=2), encoding="utf-8")

    fit = results["groups"].get("HumanFitted", {})
    fit_hli = fit.get("hli_v2", {}).get("hli", 0.0)
    se_txt = f" +/- {fit['jackknife']['hli_se']:.2f} SE" if "jackknife" in fit else ""
    ceil_txt = ""
    if ceiling:
        ceil_txt = (f" | fair human ceiling {ceiling['mean']:.2f} (range {ceiling['min']:.2f}-{ceiling['max']:.2f}); "
                    f"bot / human = {100.0 * fit_hli / max(1e-6, ceiling['mean']):.1f}%")
    if "matched_vs_halves" in fit:
        m = fit["matched_vs_halves"]
        ceil_txt += f" | matched halves: bot {m['bot_mean']:.2f} vs human {m['human_mean']:.2f} = {m['bot_over_human_pct']:.1f}%"
    print(f"\nSUMMARY HumanFitted HLI_2 = {fit_hli:.2f}%{se_txt}{ceil_txt}")


if __name__ == "__main__":
    main()
