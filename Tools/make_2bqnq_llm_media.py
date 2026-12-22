#!/usr/bin/env python3
"""Generate real 2_bqnq player-vs-all-bots comparisons, 6x6 pairwise C2ST matrix,
2_bqnq live Groq telemetry breakdown, and an animated 3-mode LLM Command & Response GIF.

Outputs:
  - Docs/Media/experiments/bqnq_heatmap_movement_comparison.png
  - Docs/Media/experiments/bqnq_heatmap_aim_and_flicks.png
  - Docs/Media/experiments/bqnq_heatmap_recoil_pulldown.png
  - Docs/Media/experiments/bqnq_human_likeness_scorecard.png
  - Docs/Media/experiments/bqnq_player_vs_all_bots_summary.png
  - Docs/Media/experiments/bqnq_pairwise_divergence_matrix.png
  - Docs/Media/llm/llm_2bqnq_groq_modes_breakdown.png
  - Docs/Media/llm/llm_3modes_commands_response.gif
  - scratch bqnq_embed_data.json (for embedding into Docs/Bot/llm-architecture.html)
"""

import argparse
import glob
import json
import math
import os
import re
import shutil
import sys
from collections import Counter, defaultdict

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import matplotlib.patches as mpatches
import numpy as np
import pandas as pd
from PIL import Image, ImageDraw, ImageFont

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
if REPO not in sys.path:
    sys.path.insert(0, REPO)
from Tools import clay_style  # noqa: E402

BQNQ_DIR = r"H:\Unity Projects\Builds\Lead Rush 2\Data\Logs\2_bqnq"
LLM_LOG_DIR = os.path.expanduser(r"~\AppData\LocalLow\DefaultCompany\Lead Rush II\LLM")
SCRATCH_ANALYZER_DIR = os.path.expanduser("~") + r"\.gemini\antigravity\brain\756ef51c-9cb8-47e2-9c41-ab2dbb5aea2c\scratch\bqnq_full_analysis"
SCRATCH_EMBED_JSON = os.path.expanduser("~") + r"\.gemini\antigravity\brain\756ef51c-9cb8-47e2-9c41-ab2dbb5aea2c\scratch\bqnq_embed_data.json"

EXP_OUT = os.path.join(REPO, "Docs", "Media", "experiments")
LLM_OUT = os.path.join(REPO, "Docs", "Media", "llm")
os.makedirs(EXP_OUT, exist_ok=True)
os.makedirs(LLM_OUT, exist_ok=True)

ORDER6 = ["Human", "HumanLike", "LLM:Commander", "LLM:TacticalMicro", "LLM:AvatarPilot", "DumbRobotic"]
LABELS6 = ["Human\n(Ref)", "HumanLike\n(Rule AI)", "LLM\nCommander", "LLM\nTacticalMicro", "LLM\nAvatarPilot", "DumbRobotic\n(Control)"]
SHORT6 = ["Human (Ref)", "HumanLike", "LLM:Commander", "LLM:TacticalMicro", "LLM:AvatarPilot", "DumbRobotic"]
_CLAY_L = clay_style.theme_tokens("light")
_BARS_L = clay_style.bar_colors("light")
COLORS6 = [_BARS_L[1], _BARS_L[0], _BARS_L[5], _BARS_L[4], _BARS_L[2], _CLAY_L["series"][1][0]]


def roc_auc_score_np(y_true, y_score):
    y_true = np.asarray(y_true, dtype=int)
    y_score = np.asarray(y_score, dtype=float)
    pos = y_score[y_true == 1]
    neg = y_score[y_true == 0]
    if len(pos) == 0 or len(neg) == 0:
        return 0.5
    order = np.argsort(y_score)
    ranks = np.empty_like(order, dtype=float)
    ranks[order] = np.arange(1, len(y_score) + 1)
    _, inv, counts = np.unique(y_score, return_inverse=True, return_counts=True)
    if np.any(counts > 1):
        for vi in np.where(counts > 1)[0]:
            idx = np.where(inv == vi)[0]
            ranks[idx] = ranks[idx].mean()
    sum_pos = ranks[y_true == 1].sum()
    return float((sum_pos - len(pos) * (len(pos) + 1) / 2.0) / (len(pos) * len(neg)))


def c2st_5fold(Xa, Xb, seed=42, lam=1.0):
    X = np.vstack([Xa, Xb])
    y = np.concatenate([np.zeros(len(Xa), dtype=int), np.ones(len(Xb), dtype=int)])
    rng = np.random.default_rng(seed)
    idx0 = np.where(y == 0)[0]
    idx1 = np.where(y == 1)[0]
    rng.shuffle(idx0)
    rng.shuffle(idx1)
    k = 5
    f0 = np.array_split(idx0, k)
    f1 = np.array_split(idx1, k)
    aucs = []
    for f in range(k):
        te = np.concatenate([f0[f], f1[f]])
        tr = np.concatenate([
            np.concatenate([f0[i] for i in range(k) if i != f]),
            np.concatenate([f1[i] for i in range(k) if i != f]),
        ])
        Xtr, ytr, Xte, yte = X[tr], y[tr], X[te], y[te]
        mu = Xtr.mean(axis=0)
        sd = Xtr.std(axis=0) + 1e-8
        Xtr_s = (Xtr - mu) / sd
        Xte_s = (Xte - mu) / sd
        n, d = Xtr_s.shape
        Xb_tr = np.hstack([np.ones((n, 1)), Xtr_s])
        Xb_te = np.hstack([np.ones((len(Xte_s), 1)), Xte_s])
        w = np.zeros(d + 1)
        reg = np.eye(d + 1) * lam
        reg[0, 0] = 1e-6
        for _ in range(25):
            z = np.clip(Xb_tr @ w, -20, 20)
            p = 1.0 / (1.0 + np.exp(-z))
            W = np.clip(p * (1.0 - p), 1e-6, None)
            grad = Xb_tr.T @ (p - ytr) + reg @ w
            H = (Xb_tr.T * W) @ Xb_tr + reg
            step = np.linalg.solve(H, grad)
            w -= step
            if np.linalg.norm(step) < 1e-5:
                break
        aucs.append(roc_auc_score_np(yte, Xb_te @ w))
    return float(np.mean(aucs))


def count_strafe_flips_and_dt(grp):
    t = grp["match_time"].values
    mx = grp["move_x"].values
    dts = np.diff(t)
    dt_sum = float(dts[(dts > 0) & (dts < 0.25)].sum())
    flips = 0
    ls = 0
    for v in mx:
        s = 1 if v > 0.35 else (-1 if v < -0.35 else 0)
        if s != 0:
            if ls != 0 and s != ls:
                flips += 1
            ls = s
    return flips, dt_sum


def load_2bqnq():
    match_dirs = sorted(glob.glob(os.path.join(BQNQ_DIR, "match_*")))
    all_ticks, all_flicks, all_recoil, all_summary = [], [], [], []
    match_metas = []
    for md in match_dirs:
        with open(glob.glob(os.path.join(md, "Meta_*.json"))[0], encoding="utf-8") as f:
            meta = json.load(f)
        m_idx = int(meta["matchIndex"])
        llm_mode = meta.get("llmMode", "Off")
        scene = meta.get("scene", "?")
        match_metas.append(meta)

        def add_cls(df):
            df["m_idx"] = m_idx
            df["scene"] = scene
            df["llm_mode"] = llm_mode
            is_h = df["is_human"].astype(int) == 1
            df["cls4"] = np.where(is_h, "Human", df["archetype"].astype(str))
            df["cls6"] = np.where(
                is_h,
                "Human",
                np.where(
                    df["archetype"].astype(str) == "LlmEnhanced",
                    f"LLM:{llm_mode}",
                    df["archetype"].astype(str),
                ),
            )
            return df

        all_ticks.append(add_cls(pd.read_csv(glob.glob(os.path.join(md, "Ticks_*.csv"))[0])))
        all_flicks.append(add_cls(pd.read_csv(glob.glob(os.path.join(md, "Flicks_*.csv"))[0])))
        all_recoil.append(add_cls(pd.read_csv(glob.glob(os.path.join(md, "Recoil_*.csv"))[0])))
        all_summary.append(add_cls(pd.read_csv(glob.glob(os.path.join(md, "Summary_*.csv"))[0])))

    ratings = pd.read_csv(os.path.join(BQNQ_DIR, "Ratings_2_bqnq.csv"))
    return (
        pd.concat(all_ticks, ignore_index=True),
        pd.concat(all_flicks, ignore_index=True),
        pd.concat(all_recoil, ignore_index=True),
        pd.concat(all_summary, ignore_index=True),
        ratings,
        match_metas,
    )


def compute_metrics_and_pairwise(ticks, flicks, recoil, summary):
    alive = ticks[ticks["alive"] == 1].copy()
    alive["zero_look"] = ((alive["raw_look_dx"].abs() < 1e-4) & (alive["raw_look_dy"].abs() < 1e-4)).astype(float)
    alive["in_fov"] = (
        (alive["has_visible_enemy"] == 1)
        & (alive["err_yaw_deg"].abs() <= 55.0)
        & (alive["err_pitch_deg"].abs() <= 45.0)
    ).astype(float)
    alive["idle"] = (alive["speed"] < 0.3).astype(float)
    alive["near_cover"] = (alive["near_cover_dist"] < 2.5).astype(float)

    stats6 = {}
    for g in ORDER6:
        sub = alive[alive["cls6"] == g]
        ssub = summary[summary["cls6"] == g]
        fire = sub[sub["is_firing"] == 1]
        nf = sub[sub["has_visible_enemy"] == 0]
        flips, tot_dt = 0, 0.0
        for _, grp in sub.groupby(["m_idx", "participant_id"]):
            fl, dt = count_strafe_flips_and_dt(grp)
            flips += fl
            tot_dt += dt
        rsub = recoil[recoil["cls6"] == g]
        bmax = rsub.groupby(["m_idx", "actor_id", "burst_id"])["shot_idx"].max() if len(rsub) else pd.Series(dtype=float)
        rads = rsub[(rsub["is_ads"] == 1) & (rsub["shot_idx"] >= 2)]
        rgain = (
            float(rads["raw_pulldown_pitch"].sum() / (-rads["recoil_kick_pitch"].sum()))
            if len(rads) and abs(rads["recoil_kick_pitch"].sum()) > 1e-6
            else 0.0
        )
        fsub = flicks[(flicks["cls6"] == g) & (flicks["is_combat"] == 1)]
        kills = int(ssub["kills"].sum())
        deaths = int(ssub["deaths"].sum())
        shots = int(ssub["shots"].sum())
        hits = int(ssub["hits"].sum())
        hs = int(ssub["headshots"].sum())
        goals = sub["bot_goal"].value_counts(normalize=True).to_dict() if "bot_goal" in sub.columns else {}
        stats6[g] = {
            "ticks": int(len(sub)),
            "kills": kills,
            "deaths": deaths,
            "kd": round(kills / max(1, deaths), 2),
            "shots": shots,
            "hits": hits,
            "accPct": round(100.0 * hits / max(1, shots), 1),
            "hsPct": round(100.0 * hs / max(1, hits), 1),
            "meanSpeed": round(float(sub["speed"].mean()), 2),
            "fireSpeedMed": round(float(fire["speed"].median()) if len(fire) else 0.0, 2),
            "idlePct": round(float(100.0 * sub["idle"].mean()), 1),
            "crouchPct": round(float(100.0 * sub["is_crouching"].mean()), 1),
            "sprintPct": round(float(100.0 * sub["is_sprinting"].mean()), 1),
            "adsPct": round(float(100.0 * sub["is_aiming"].mean()), 1),
            "zeroLookPct": round(float(100.0 * sub["zero_look"].mean()), 1),
            "strafeHz": round(flips / tot_dt if tot_dt > 0 else 0.0, 2),
            "offPitchSd": round(float(nf["pitch"].std()), 2),
            "burstMean": round(float(bmax.mean()) if len(bmax) else 0.0, 1),
            "burstMed": int(round(float(bmax.median()))) if len(bmax) else 0,
            "adsRecoilGain": round(rgain, 2),
            "flickMedMs": int(round(float(fsub["duration_s"].median()) * 1000.0)) if len(fsub) else 0,
            "flickAmpMed": round(float(fsub["start_ang_deg"].median()), 1) if len(fsub) else 0.0,
            "flickTtp": round(float(fsub["time_to_peak_frac"].mean()), 2) if len(fsub) else 0.0,
            "coverPct": round(float(100.0 * sub["near_cover"].mean()), 1),
            "topGoals": {str(k): round(100.0 * float(v), 1) for k, v in list(goals.items())[:5]},
        }

    feat_names = [
        "mean_speed", "idle_duty", "crouch_duty", "sprint_duty", "ads_duty", "fire_duty",
        "zero_look_duty", "strafe_flip_hz", "mean_ang_vel", "p95_ang_vel", "pitch_std",
        "fire_speed", "cover_duty", "aim_err_med",
    ]
    feat_human_labels = [
        "Move Speed (m/s)", "Idle Share", "Crouch Share", "Sprint Share", "ADS Share", "Firing Share",
        "Still-Hands (Zero Look)", "Strafe Reversal Hz", "Mean Aim Speed", "Peak Aim Speed (p95)",
        "Pitch Variance (deg)", "Speed While Firing (m/s)", "Near Cover Share", "Median Aim Err (deg)",
    ]

    def build_windows(df_a, col):
        X, y = [], []
        for (g, _, _), grp in df_a.groupby([col, "m_idx", "participant_id"]):
            grp = grp.sort_values("match_time")
            t = grp["match_time"].values
            if len(t) < 20:
                continue
            w_idx = np.floor((t - t[0]) / 2.0).astype(int)
            for wi in np.unique(w_idx):
                w = grp[w_idx == wi]
                if len(w) < 25:
                    continue
                fl, dur = count_strafe_flips_and_dt(w)
                if dur < 1.0:
                    continue
                ang = np.sqrt(w["ang_vel_yaw"].values ** 2 + w["ang_vel_pitch"].values ** 2)
                wf = w[w["is_firing"] == 1]
                wfov = w[w["in_fov"] == 1]
                X.append([
                    float(w["speed"].mean()),
                    float(w["idle"].mean()),
                    float(w["is_crouching"].mean()),
                    float(w["is_sprinting"].mean()),
                    float(w["is_aiming"].mean()),
                    float(w["is_firing"].mean()),
                    float(w["zero_look"].mean()),
                    fl / dur,
                    float(ang.mean()),
                    float(np.percentile(ang, 95)),
                    float(w["pitch"].std()),
                    float(wf["speed"].mean()) if len(wf) > 0 else float(w["speed"].mean()),
                    float(w["near_cover"].mean()),
                    float(wfov["err_total_deg"].median()) if len(wfov) > 0 else 15.0,
                ])
                y.append(g)
        return np.array(X), np.array(y)

    X6, y6 = build_windows(alive, "cls6")
    n6 = len(ORDER6)
    auc_mat = np.full((n6, n6), 0.5)
    pair_details = {}

    why_notes = {
        ("Human", "HumanLike"): "You held zero mouse movement on 35.2% of alive ticks, stopped to fire (0.59 vs 1.72 m/s), varied pitch (SD 4.22° vs 1.14°), and sprayed 13.8 rounds — whereas pre-fix HumanLike continuously tracked/wobbled (zero-look 2.8%) and fired 3-shot bursts.",
        ("Human", "LLM:Commander"): "Same motor gaps as HumanLike (zero-look 2.9% vs 35.2%), PLUS Commander's HoldPosition macro directives caused long idle anchors (37.3% idle, up to 16.9s), cutting speed to 1.59 m/s.",
        ("Human", "LLM:TacticalMicro"): "Groq copied TacticalMicro prompt examples literally (crouching 28.2% vs your 0.9%, throwing 21 frags) on top of 2.7% zero-look and 29.7% idle holds.",
        ("Human", "LLM:AvatarPilot"): "Strongest LLM crouch tell: AvatarPilot executed 36 timed 'crouch_peek' action chunks, holding crouch 40.6% of alive ticks vs your 0.9% (Cohen d = +1.41) while still keeping 2.6% zero-look.",
        ("Human", "DumbRobotic"): "Highest separation of all (AUC 0.999, rated 0/100): DumbRobotic never rests its mouse (0.3% zero-look), never crouches/sprints (0%/0.6%), swings wildly in pitch off-combat (SD 8.64°), yet shoots at 41.3% accuracy.",
        ("HumanLike", "LLM:Commander"): "Even though both share the same C# System 1 shooter code, Commander's HoldPosition orders tripled idle time (37.3% vs 11.4%) and lowered average speed from 2.55 to 1.59 m/s.",
        ("HumanLike", "LLM:TacticalMicro"): "Verified directly on the SAME map (Deadsector m01 vs m04, AUC 0.738): Groq's crouch stance overrides spiked crouching 17x (28.2% vs 1.7%) and Hold orders raised idle time (29.7% vs 11.4%).",
        ("HumanLike", "LLM:AvatarPilot"): "Action chunks ('crouch_peek' + 'hold_angle') pushed crouching to 40.6% vs HumanLike 1.7% (d = +1.38) and lowered average move speed (1.97 vs 2.55 m/s).",
        ("HumanLike", "DumbRobotic"): "Clean separation (AUC 0.978): DumbRobotic's off-combat pitch oscillates wildly (SD 8.64° vs 1.14°), uses near-zero ADS (6.6% vs 37.1%), sprints 0.6% vs 15.5%, and halves strafe flips.",
        ("LLM:Commander", "LLM:TacticalMicro"): "Same Groq model (gpt-oss-20b), different prompt schema: TacticalMicro unlocks 'stance:crouch' + 'utility:frag', jumping crouch from 0.6% to 28.2% and firing 21 frag orders.",
        ("LLM:Commander", "LLM:AvatarPilot"): "Widest gap among the 3 LLM modes (AUC 0.890): Commander almost never crouches (0.6%) and anchors cover tightly (72%), while AvatarPilot chains 'sprint_to' + 'crouch_peek' (40.6% crouch, 42% cover).",
        ("LLM:Commander", "DumbRobotic"): "Stark contrast: Commander anchors statically in cover (37.3% idle, 1.59 m/s, 39.1% ADS) while DumbRobotic sprints/runs non-stop across lanes (5.1% idle, 2.95 m/s, 6.6% ADS).",
        ("LLM:TacticalMicro", "LLM:AvatarPilot"): "Closest pair in the entire dataset (AUC 0.649): both receive Groq tactical directives and crouch heavily (28.2% vs 40.6%), differing mainly because AvatarPilot's sprint_to chunks pull bots away from tight cover (42% vs 59%).",
        ("LLM:TacticalMicro", "DumbRobotic"): "Almost completely separable (AUC 0.989): TacticalMicro crouches 28.2%, ADS 42.7%, smooth pitch vs DumbRobotic 0% crouch, 6.6% ADS, pitch SD 8.64°.",
        ("LLM:AvatarPilot", "DumbRobotic"): "Second highest bot-vs-bot separation (AUC 0.992): AvatarPilot's 40.6% timed crouch peeks & 45.3% ADS stand completely opposite DumbRobotic's 0% crouch & robotic hipfire chase.",
    }

    for i in range(n6):
        for j in range(i + 1, n6):
            a, b = ORDER6[i], ORDER6[j]
            Xa, Xb = X6[y6 == a], X6[y6 == b]
            auc = c2st_5fold(Xa, Xb)
            auc_mat[i, j] = auc
            auc_mat[j, i] = auc
            ds = []
            for k, fn in enumerate(feat_human_labels):
                ma, mb = float(Xa[:, k].mean()), float(Xb[:, k].mean())
                sp = math.sqrt(0.5 * (float(Xa[:, k].var()) + float(Xb[:, k].var())) + 1e-9)
                d = (mb - ma) / sp
                ds.append((abs(d), round(d, 2), fn, round(ma, 2), round(mb, 2)))
            ds.sort(reverse=True)
            pair_details[f"{a}|{b}"] = {
                "a": a,
                "b": b,
                "auc": round(auc, 3),
                "nA": int(len(Xa)),
                "nB": int(len(Xb)),
                "drivers": [{"feature": f, "d": d, "aVal": ma, "bVal": mb} for _, d, f, ma, mb in ds[:3]],
                "why": why_notes.get((a, b), ""),
            }

    # Same-map Deadsector check
    ds_a = alive[alive["scene"] == "LR2_Deadsector"]
    Xds, yds = build_windows(ds_a, "cls6")
    deadsector_pairs = []
    for a, b in [("Human", "HumanLike"), ("Human", "LLM:TacticalMicro"), ("HumanLike", "LLM:TacticalMicro")]:
        Xa, Xb = Xds[yds == a], Xds[yds == b]
        auc = c2st_5fold(Xa, Xb)
        ds = []
        for k, fn in enumerate(feat_human_labels):
            ma, mb = float(Xa[:, k].mean()), float(Xb[:, k].mean())
            sp = math.sqrt(0.5 * (float(Xa[:, k].var()) + float(Xb[:, k].var())) + 1e-9)
            d = (mb - ma) / sp
            ds.append((abs(d), round(d, 2), fn, round(ma, 2), round(mb, 2)))
        ds.sort(reverse=True)
        deadsector_pairs.append({
            "a": a,
            "b": b,
            "auc": round(auc, 3),
            "drivers": [{"feature": f, "d": d, "aVal": ma, "bVal": mb} for _, d, f, ma, mb in ds[:3]],
        })

    return stats6, auc_mat, pair_details, deadsector_pairs


def parse_2bqnq_groq_logs():
    specs = [
        ("m02_AvatarPilot", "Match 2 · TestRange · AvatarPilot", "20261129_054415", 65),
        ("m04_TacticalMicro", "Match 4 · Deadsector · TacticalMicro", "20261129_054922", 68),
        ("m05_Commander", "Match 5 · Foundry · Commander", "20261129_055222", 61),
    ]
    out = []
    for key, title, ts, rating in specs:
        files = sorted(glob.glob(os.path.join(LLM_LOG_DIR, f"*{ts}.jsonl")))
        tot = ok = r429 = err_other = issued = rej = ptok = ctok = 0
        lats = []
        orders = Counter()
        stances = Counter()
        peeks = Counter()
        bursts = Counter()
        utils = Counter()
        chunks = Counter()
        models = Counter()
        for fp in files:
            with open(fp, encoding="utf-8", errors="replace") as f:
                for line in f:
                    line = line.strip()
                    if not line:
                        continue
                    d = json.loads(line)
                    tot += 1
                    models[d.get("model", "?")] += 1
                    if d.get("ok"):
                        ok += 1
                        lats.append(float(d.get("seconds", 0)))
                        ptok += int(d.get("promptTokens", 0))
                        ctok += int(d.get("completionTokens", 0))
                        issued += int(d.get("issued", 0))
                        rej += int(d.get("rejected", 0))
                        rep = d.get("reply", "")
                        for m in re.findall(r'"order"\s*:\s*"([^"]+)"', rep):
                            orders[m.lower()] += 1
                        for m in re.findall(r'"stance"\s*:\s*"([^"]+)"', rep):
                            stances[m.lower()] += 1
                        for m in re.findall(r'"peek"\s*:\s*"([^"]+)"', rep):
                            peeks[m.lower()] += 1
                        for m in re.findall(r'"burst"\s*:\s*"([^"]+)"', rep):
                            bursts[m.lower()] += 1
                        for m in re.findall(r'"utility"\s*:\s*"([^"]+)"', rep):
                            utils[m.lower()] += 1
                        for m in re.findall(r'"cmd"\s*:\s*"([^"]+)"', rep):
                            chunks[m.lower()] += 1
                    else:
                        if d.get("status") == 429:
                            r429 += 1
                        else:
                            err_other += 1
        out.append({
            "key": key,
            "title": title,
            "rating": rating,
            "totalCalls": tot,
            "okCalls": ok,
            "http429": r429,
            "otherErr": err_other,
            "okPct": round(100.0 * ok / max(1, tot), 1),
            "avgRttSec": round(sum(lats) / len(lats) if lats else 0.0, 2),
            "issued": issued,
            "rejected": rej,
            "promptTokens": ptok,
            "completionTokens": ctok,
            "models": dict(models),
            "orders": dict(orders),
            "stances": dict(stances),
            "peeks": dict(peeks),
            "bursts": dict(bursts),
            "utils": dict(utils),
            "chunks": dict(chunks),
        })
    return out


def setup_clay_style():
    return clay_style.apply("light")


def plot_summary_6way(stats6):
    t = setup_clay_style()
    fig, axes = plt.subplots(2, 2, figsize=(14.5, 9.2), dpi=150, facecolor=t["surface"])
    fig.subplots_adjust(hspace=0.38, wspace=0.25, top=0.86, bottom=0.10, left=0.07, right=0.97)
    fig.suptitle(
        "Session 2_bqnq: Real Player vs ALL Bot Classes (6-Group Breakdown)",
        fontsize=16, fontweight="bold", y=0.955, color=t["ink"],
    )
    fig.text(
        0.5, 0.915,
        "28,774 Human alive ticks across 5 FFA matches vs HumanLike (m01), DumbRobotic (m03), AvatarPilot (m02), TacticalMicro (m04), Commander (m05)",
        ha="center", fontsize=10.0, color=t["ink2"],
    )

    x = np.arange(len(ORDER6))

    # Panel A: Still-Hands (Zero Look %)
    ax = axes[0, 0]
    vals = [stats6[g]["zeroLookPct"] for g in ORDER6]
    bars = ax.bar(x, vals, color=COLORS6, width=0.62, edgecolor=t["spine"], linewidth=0.6)
    clay_style.style_ax(ax, "light", ylabel="Zero-Look Ticks (%)", ylim=(0, 43),
                      panel_title="A · Still-Hands Tell (% Alive Ticks With Zero Mouse Delta)")
    ax.set_xticks(x)
    ax.set_xticklabels(LABELS6, fontsize=8.5)
    for b, v in zip(bars, vals):
        ax.text(b.get_x() + b.get_width() / 2, v + 0.9, f"{v:.1f}%", ha="center", va="bottom", fontsize=9, fontweight="bold", color=t["ink"])
    ax.annotate("Pre-B183 bots track\nevery frame (10x fewer gaps)", xy=(2.5, 4), xytext=(2.4, 24),
                arrowprops=dict(arrowstyle="->", color=t["ink"], lw=1.2), fontsize=8.5, color=t["ink"],
                bbox=dict(boxstyle="round,pad=0.35", fc=t["legend_bg"], ec=t["legend_edge"]))

    # Panel B: Speed While Firing vs Overall Speed
    ax = axes[0, 1]
    w = 0.36
    v_all = [stats6[g]["meanSpeed"] for g in ORDER6]
    v_fire = [stats6[g]["fireSpeedMed"] for g in ORDER6]
    b1 = ax.bar(x - w / 2, v_all, width=w, color=t["muted"], edgecolor=t["spine"], linewidth=0.6, label="Mean Moving/Alive Speed (m/s)")
    b2 = ax.bar(x + w / 2, v_fire, width=w, color=COLORS6, edgecolor=t["spine"], linewidth=0.6, hatch=clay_style.HATCHES[1], label="Median Speed While Firing (m/s)")
    clay_style.style_ax(ax, "light", ylabel="Speed (m/s)", ylim=(0, 3.6),
                      panel_title="B · Stop-to-Shoot Discipline vs Run-and-Gun Bots")
    ax.set_xticks(x)
    ax.set_xticklabels(LABELS6, fontsize=8.5)
    clay_style.style_legend(ax, "light", loc="upper left", fontsize=8.5)
    for b, v in zip(b2, v_fire):
        ax.text(b.get_x() + b.get_width() / 2, v + 0.08, f"{v:.2f}", ha="center", va="bottom", fontsize=8.5, fontweight="bold", color=t["ink"])

    # Panel C: Crouch Duty vs Idle Duty
    ax = axes[1, 0]
    v_crouch = [stats6[g]["crouchPct"] for g in ORDER6]
    v_idle = [stats6[g]["idlePct"] for g in ORDER6]
    bc = ax.bar(x - w / 2, v_crouch, width=w, color=_BARS_L[4], edgecolor=t["spine"], linewidth=0.6, label="Crouch Duty (%)")
    bi = ax.bar(x + w / 2, v_idle, width=w, color=_BARS_L[5], edgecolor=t["spine"], linewidth=0.6, hatch=clay_style.HATCHES[1], label="Idle <0.3 m/s Duty (%)")
    clay_style.style_ax(ax, "light", ylabel="% of Alive Ticks", ylim=(0, 49),
                      panel_title="C · LLM Stance & Hold Tells (Crouch Spam vs HoldPosition Freeze)")
    ax.set_xticks(x)
    ax.set_xticklabels(LABELS6, fontsize=8.5)
    clay_style.style_legend(ax, "light", loc="upper left", fontsize=8.5)
    for b, v in zip(bc, v_crouch):
        ax.text(b.get_x() + b.get_width() / 2, v + 0.7, f"{v:.1f}%", ha="center", va="bottom", fontsize=8, color=t["ink"])
    for b, v in zip(bi, v_idle):
        ax.text(b.get_x() + b.get_width() / 2, v + 0.7, f"{v:.1f}%", ha="center", va="bottom", fontsize=8, color=t["ink"])

    # Panel D: Mean Burst Length & Off-Combat Pitch SD
    ax = axes[1, 1]
    v_burst = [stats6[g]["burstMean"] for g in ORDER6]
    v_psd = [stats6[g]["offPitchSd"] for g in ORDER6]
    bb = ax.bar(x - w / 2, v_burst, width=w, color=COLORS6, edgecolor=t["spine"], linewidth=0.6, label="Mean Burst Size (shots)")
    bp = ax.bar(x + w / 2, v_psd, width=w, color=_BARS_L[2], edgecolor=t["spine"], linewidth=0.6, hatch=clay_style.HATCHES[1], label="Off-Combat Pitch SD (deg)")
    clay_style.style_ax(ax, "light", ylabel="Shots / Degrees", ylim=(0, 17.2),
                      panel_title="D · Burst Commitment vs Off-Combat Crosshair Rigidity")
    ax.set_xticks(x)
    ax.set_xticklabels(LABELS6, fontsize=8.5)
    clay_style.style_legend(ax, "light", loc="upper right", fontsize=8.5)
    for b, v in zip(bb, v_burst):
        ax.text(b.get_x() + b.get_width() / 2, v + 0.25, f"{v:.1f}", ha="center", va="bottom", fontsize=8.5, fontweight="bold", color=t["ink"])
    for b, v in zip(bp, v_psd):
        ax.text(b.get_x() + b.get_width() / 2, v + 0.25, f"{v:.1f}°", ha="center", va="bottom", fontsize=8, color=t["ink"])

    out_path = os.path.join(EXP_OUT, "bqnq_player_vs_all_bots_summary.png")
    clay_style.save(fig, out_path, theme="light", dpi=150)
    print("Wrote", out_path)


def plot_pairwise_matrix(auc_mat, deadsector_pairs):
    t = setup_clay_style()
    fig = plt.figure(figsize=(14.5, 6.8), dpi=150, facecolor=t["surface"])
    gs = fig.add_gridspec(1, 2, width_ratios=[1.15, 1.0], wspace=0.14, left=0.11, right=0.97, top=0.84, bottom=0.16)
    fig.suptitle(
        "Session 2_bqnq: 6×6 Pairwise C2ST Separability Matrix (How Different Are They & Why?)",
        fontsize=15.0, fontweight="bold", y=0.94, color=t["ink"],
    )
    fig.text(
        0.5, 0.885,
        "5-Fold Logistic C2ST AUC over 2.0 s windows (0.50 = Indistinguishable · 1.00 = Completely Separable)",
        ha="center", fontsize=10, color=t["ink2"],
    )

    ax = fig.add_subplot(gs[0])
    im = ax.imshow(auc_mat, cmap="inferno", vmin=0.50, vmax=1.00)
    clay_style.style_ax(ax, "light")
    ax.set_xticks(np.arange(len(ORDER6)))
    ax.set_yticks(np.arange(len(ORDER6)))
    ax.set_xticklabels(SHORT6, rotation=28, ha="right", fontsize=9)
    ax.set_yticklabels(SHORT6, fontsize=9)
    for i in range(len(ORDER6)):
        for j in range(len(ORDER6)):
            v = auc_mat[i, j]
            txt = "-" if i == j else f"{v:.3f}"
            col = "#111614" if v > 0.84 else "#f3f4f6"
            ax.text(j, i, txt, ha="center", va="center", color=col, fontsize=9.5, fontweight="bold")
    cbar = fig.colorbar(im, ax=ax, fraction=0.042, pad=0.03)
    cbar.set_label("Pairwise 5-Fold C2ST AUC", fontsize=9.5, color=t["ink"])

    ax2 = fig.add_subplot(gs[1])
    ax2.axis("off")
    ds_line = [p for p in deadsector_pairs if p["a"] == "HumanLike" and p["b"] == "LLM:TacticalMicro"]
    ds_auc = ds_line[0]["auc"] if ds_line else 0.738

    lines = [
        ("1 · Human vs EVERY Pre-Fix Bot (AUC 0.997 – 0.999)", _BARS_L[1],
         "• Still-hands: Human held zero look delta on 35.2% of ticks vs 0.3–2.9% for bots.\n"
         "• Pitch variety: Off-combat pitch SD 4.22° vs 1.10–1.69° (Dumb swung 8.64°).\n"
         "• Stop-to-shoot & sprays: Human stopped (0.59 m/s, 13.8-shot sprays) vs 1.54–2.03\n"
         "  m/s & 5-shot bursts across all pre-fix bots."),
        (f"2 · Same-Map Deadsector Check (AUC {ds_auc:.3f})", _BARS_L[5],
         "• Same map (m01 HumanLike vs m04 TacticalMicro on LR2_Deadsector):\n"
         "• Groq stance overrides spiked crouch 1.7% -> 28.2% (d = +0.91) and Hold\n"
         "  orders cut mean move speed 2.55 -> 1.65 m/s."),
        ("3 · Within the 3 LLM Modes (AUC 0.649 – 0.890)", _BARS_L[4],
         "• Commander (0.6% crouch) vs AvatarPilot (40.6% crouch) hits AUC 0.890,\n"
         "  driven directly by 'crouch_peek' action chunks.\n"
         "• Commander freezes on HoldPosition (37.3% idle vs 22.6% in AvatarPilot)."),
        ("4 · DumbRobotic vs Everyone (AUC 0.978 – 0.999, Rating 0)", t["series"][1][0],
         "• Matched K/D (1.10) only by shooting 41.3% accuracy, while 0.0% crouch,\n"
         "  0.6% sprint, 6.6% ADS, and 8.64° off-combat pitch SD exposed it at 0/100."),
    ]
    y_cur = 0.97
    for head, col, body in lines:
        ax2.text(0.01, y_cur, head, fontsize=10.2, fontweight="bold", color=col, va="top", transform=ax2.transAxes)
        y_cur -= 0.052
        ax2.text(0.02, y_cur, body, fontsize=8.3, color=t["ink2"], va="top", linespacing=1.32, transform=ax2.transAxes)
        y_cur -= 0.195

    out_path = os.path.join(EXP_OUT, "bqnq_pairwise_divergence_matrix.png")
    clay_style.save(fig, out_path, theme="light", dpi=150)
    print("Wrote", out_path)


def plot_groq_modes_breakdown(groq_list):
    t = setup_clay_style()
    fig, axes = plt.subplots(1, 3, figsize=(15.4, 5.2), dpi=150, facecolor=t["surface"])
    fig.subplots_adjust(wspace=0.28, top=0.81, bottom=0.20, left=0.06, right=0.98)
    fig.suptitle(
        "Session 2_bqnq: All 192 Live Groq Calls Logged Across the 3 Integration Modes (2026-11-29 05:44–05:55)",
        fontsize=13.5, fontweight="bold", y=0.95, color=t["ink"],
    )

    modes = [
        "Commander\nm05 Foundry\n(Rating 61)",
        "TacticalMicro\nm04 Deadsector\n(Rating 68)",
        "AvatarPilot\nm02 TestRange\n(Rating 65)",
    ]
    gmap = {g["key"]: g for g in groq_list}
    ordered = [gmap["m05_Commander"], gmap["m04_TacticalMicro"], gmap["m02_AvatarPilot"]]

    x = np.arange(3)
    # Panel A: Call Outcomes & RTT
    ax = axes[0]
    ok_v = [g["okCalls"] for g in ordered]
    r429_v = [g["http429"] for g in ordered]
    oth_v = [g["otherErr"] for g in ordered]
    ax.bar(x, ok_v, color=_BARS_L[1], width=0.52, edgecolor=t["spine"], linewidth=0.6, label="Answered OK")
    ax.bar(x, r429_v, bottom=ok_v, color=_BARS_L[4], width=0.52, edgecolor=t["spine"], linewidth=0.6, hatch=clay_style.HATCHES[1], label="HTTP 429 (8k TPM)")
    ax.bar(x, oth_v, bottom=np.array(ok_v) + np.array(r429_v), color=t["series"][1][0], width=0.52, edgecolor=t["spine"], linewidth=0.6, label="Other Fail")
    clay_style.style_ax(ax, "light", ylabel="Requests in ~2.8 min FFA Match", ylim=(0, 96),
                      panel_title="A · Call Reliability & Groq RTT")
    ax.set_xticks(x)
    ax.set_xticklabels(modes, fontsize=8.3)
    clay_style.style_legend(ax, "light", loc="upper center", ncol=3, fontsize=7.0)
    for idx, g in enumerate(ordered):
        ax.text(idx, g["totalCalls"] + 1.8, f"{g['okCalls']}/{g['totalCalls']} OK\n({g['avgRttSec']:.2f}s RTT)", ha="center", va="bottom", fontsize=8.2, fontweight="bold", color=t["ink"])

    # Panel B: Parsed Order Verbs
    ax = axes[1]
    verbs = ["hold", "attack", "flank", "retreat", "move"]
    vcolors = [t["muted"], t["series"][1][0], _BARS_L[5], _BARS_L[0], _BARS_L[1]]
    bottom = np.zeros(3)
    for verb, col in zip(verbs, vcolors):
        vals = np.array([g["orders"].get(verb, 0) for g in ordered], dtype=float)
        ax.bar(x, vals, bottom=bottom, color=col, width=0.52, edgecolor=t["spine"], linewidth=0.6, label=verb)
        bottom += vals
    clay_style.style_ax(ax, "light", ylabel="Parsed Order Directives", ylim=(0, 62),
                      panel_title="B · Orders Parsed From 140-Char Logs")
    ax.set_xticks(x)
    ax.set_xticklabels(modes, fontsize=8.3)
    clay_style.style_legend(ax, "light", loc="upper left", ncol=2, fontsize=8)
    for idx, totv in enumerate(bottom):
        ax.text(idx, totv + 1.2, f"{int(totv)}", ha="center", va="bottom", fontsize=9, fontweight="bold", color=t["ink"])

    # Panel C: Micro Posture / Utility / Action Chunk Counts
    ax = axes[2]
    cats = ["stance=crouch", "utility=frag", "crouch_peek chunk", "sprint_to chunk", "hold_angle chunk"]
    ccols = [t["series"][1][0], _BARS_L[4], _BARS_L[2], _BARS_L[0], _BARS_L[5]]
    bar_w = 0.16
    for ci, (cat, col) in enumerate(zip(cats, ccols)):
        vals = []
        for g in ordered:
            if cat == "stance=crouch":
                vals.append(g["stances"].get("crouch", 0))
            elif cat == "utility=frag":
                vals.append(g["utils"].get("frag", 0))
            elif cat == "crouch_peek chunk":
                vals.append(g["chunks"].get("crouch_peek", 0))
            elif cat == "sprint_to chunk":
                vals.append(g["chunks"].get("sprint_to", 0))
            else:
                vals.append(g["chunks"].get("hold_angle", 0))
        ax.bar(x + (ci - 2) * bar_w, vals, width=bar_w, color=col, edgecolor=t["spine"], linewidth=0.5, label=cat)
    clay_style.style_ax(ax, "light", ylabel="Emitted Directives / Chunks", ylim=(0, 56),
                      panel_title="C · Prompt-Copied Crouch / Frag / Chunks")
    ax.set_xticks(x)
    ax.set_xticklabels(modes, fontsize=8.3)
    clay_style.style_legend(ax, "light", loc="upper left", fontsize=7.6)

    out_path = os.path.join(LLM_OUT, "llm_2bqnq_groq_modes_breakdown.png")
    clay_style.save(fig, out_path, theme="light", dpi=150)
    print("Wrote", out_path)


def _font(size, bold=False, mono=False):
    candidates = []
    if mono:
        candidates = [r"C:\Windows\Fonts\consolab.ttf" if bold else r"C:\Windows\Fonts\consola.ttf", r"C:\Windows\Fonts\lucon.ttf"]
    else:
        candidates = [r"C:\Windows\Fonts\segoeuib.ttf" if bold else r"C:\Windows\Fonts\segoeui.ttf", r"C:\Windows\Fonts\arialbd.ttf" if bold else r"C:\Windows\Fonts\arial.ttf"]
    for p in candidates:
        if os.path.exists(p):
            try:
                return ImageFont.truetype(p, size)
            except Exception:
                pass
    return ImageFont.load_default()


def make_3modes_command_response_gif():
    """Render a crisp 1280x740 54-frame 2x2 animated GIF comparing Non-LLM Rule AI vs
    all 3 Groq LLM integration modes: Sent BuildState -> Received JSON -> 60 Hz Reaction."""
    W, H = 1280, 740
    n_frames = 54
    f_hdr = _font(20, bold=True)
    f_sub = _font(13, bold=False)
    f_title = _font(15, bold=True)
    f_sm = _font(11, bold=False, mono=True)
    f_smb = _font(11, bold=True, mono=True)
    f_xs = _font(10, bold=False, mono=True)

    frames = []
    pad_top = 64
    pw, ph = 616, 324
    gx, gy = 16, 14
    slots = [
        (16, pad_top),
        (16 + pw + gx, pad_top),
        (16, pad_top + ph + gy),
        (16 + pw + gx, pad_top + ph + gy),
    ]

    panels = [
        {
            "name": "0 · NON-LLM (Pure C# Rule AI · Baseline)",
            "badge": "0 ms RTT · No Cloud",
            "accent": (59, 130, 246),
            "top_hdr": "LOCAL INPUTS · BotBlackboard",
            "bot_hdr": "C# WATERFALL · TacticalBotBrain.Think()",
            "top_lines": [
                "hp01: 0.84, ammo01: 0.73",
                "target: E1 (vis=true, dist=16m)",
                "anchorSec: 1.2s (<6s flank threshold)",
                "teamScore / allyLOS: IGNORED",
            ],
            "bot_lines": [
                "Step 1: hp>=0.22 -> NO retreat",
                "Step 2: LLM Directive -> SKIPPED",
                "Step 3: Engage() Stand ADAD + Burst",
                "Diff: 1.7% crouch, 0 frags, late flank",
            ],
            "keys": ["A", "D", "RMB", "LMB"],
        },
        {
            "name": "1 · COMMANDER [Macro] (m05 Foundry · 0.33s RTT)",
            "badge": "8–12 s Loop",
            "accent": (168, 85, 247),
            "top_hdr": "^ SENT TO GROQ · BuildState() JSON",
            "bot_hdr": "v RECV FROM GROQ -> BotDirective",
            "top_lines": [
                '{"map":"Foundry","score":{"us":6,"them":8},',
                ' "squad":[{"id":"A1","hp":92,"doing":"Patrol"}],',
                ' "enemies":[{"id":"E2","x":12,"z":-30,',
                '   "seenAgo":1.4,"by":"A2"}]}',
            ],
            "bot_lines": [
                '{"plan":"Flank E2 side lane",',
                ' "orders":[{"bot":"A1","order":"flank",',
                '   "x":12,"z":-30,"target":"E2"}]}',
                "vs Rule AI: Instant squad-sight flank",
            ],
            "keys": ["W", "A", "D", "Shift", "RMB", "LMB"],
        },
        {
            "name": "2 · TACTICAL MICRO (+Style · m04 · 0.40s RTT)",
            "badge": ">=3.2s Intr.",
            "accent": (236, 72, 153),
            "top_hdr": "^ SENT + NEW-LOS INTERRUPT · BuildState()",
            "bot_hdr": "v RECV FROM GROQ -> Directive + MicroStyle",
            "top_lines": [
                '{"map":"Deadsector","score":{"us":5,"them":7},',
                ' "squad":[{"id":"A1","hp":88,"sees":"E1"}],',
                ' "enemies":[{"id":"E1","x":22,"z":-10,',
                '   "seenAgo":0.0,"by":"A1"}]}',
            ],
            "bot_lines": [
                '{"orders":[{"bot":"A1","order":"attack",',
                ' "stance":"crouch","peek":"jiggle",',
                ' "burst":"burst","utility":"frag"}]}',
                "vs Rule AI: 21 frags + 28.2% crouch",
            ],
            "keys": ["A", "D", "Ctrl", "G", "RMB", "LMB"],
        },
        {
            "name": "3 · AVATAR PILOT [Chunks] (m02 · 0.45s RTT)",
            "badge": "60 Hz Steps",
            "accent": (245, 158, 11),
            "top_hdr": "^ SENT FAST SNAPSHOT (<=5.5s) · BuildState()",
            "bot_hdr": "v RECV CHUNKS -> TryGetActiveMicroStep()",
            "top_lines": [
                '{"map":"TestRange","score":{"us":6,"them":6},',
                ' "squad":[{"id":"A1","hp":96,"doing":"MoveTo"}],',
                ' "enemies":[{"id":"E2","x":24,"z":14,',
                '   "seenAgo":1.1,"by":"A1"}]}',
            ],
            "bot_lines": [
                '{"orders":[{"bot":"A1","order":"flank",',
                ' "actions":[{"cmd":"sprint_to","dur":1.8},',
                '  {"cmd":"crouch_peek","dir":1,"ads":true}]}]}',
                "vs Rule AI: 36 crouch_peek (40.6% crouch)",
            ],
            "keys": ["W", "D", "Shift", "Ctrl", "RMB", "LMB"],
        },
    ]

    for fi in range(n_frames):
        u = fi / float(n_frames)
        im = Image.new("RGB", (W, H), (13, 18, 16))
        dr = ImageDraw.Draw(im)

        dr.text((18, 12), "What Unity Sends Groq, What Comes Back & How Non-LLM Differs (2_bqnq)", font=f_hdr, fill=(242, 246, 242))
        dr.text((18, 39), "Same cover fight: local Blackboard vs Sent BuildState() JSON -> Groq Reply JSON -> 60 Hz arena movement, keycaps & behavioral difference", font=f_sub, fill=(154, 176, 162))

        for mi, mc in enumerate(panels):
            px, py = slots[mi]
            acc = mc["accent"]
            dr.rounded_rectangle([px, py, px + pw, py + ph], radius=9, fill=(21, 28, 25), outline=(48, 62, 54), width=2)
            # Title strip
            dr.rounded_rectangle([px + 8, py + 6, px + pw - 8, py + 36], radius=6, fill=(28, 38, 33))
            dr.text((px + 15, py + 12), mc["name"], font=f_title, fill=acc)
            dr.text((px + pw - 135, py + 14), mc["badge"], font=f_sm, fill=(176, 192, 182))

            lx = px + 10
            lw = 318
            # Top box (Sent / Local)
            ty1 = py + 44
            th1 = 94
            dr.rounded_rectangle([lx, ty1, lx + lw, ty1 + th1], radius=6, fill=(15, 20, 18), outline=(44, 82, 128) if mi > 0 else (46, 110, 74))
            dr.text((lx + 8, ty1 + 5), mc["top_hdr"], font=f_xs, fill=(147, 197, 253) if mi > 0 else (110, 231, 183))
            top_hi = (1 if u < 0.28 else -1) if mi == 0 else (2 if u < 0.28 else -1)
            for li, line in enumerate(mc["top_lines"]):
                ly = ty1 + 21 + li * 16
                if li == top_hi:
                    dr.rectangle([lx + 4, ly - 1, lx + lw - 4, ly + 13], fill=(35, 50, 62))
                dr.text((lx + 8, ly), line, font=f_smb if li == top_hi else f_sm, fill=(255, 240, 195) if li == top_hi else (182, 196, 188))

            # Bot box (Recv / C# decision)
            ty2 = ty1 + th1 + 8
            th2 = 104
            dr.rounded_rectangle([lx, ty2, lx + lw, ty2 + th2], radius=6, fill=(15, 20, 18), outline=(92, 62, 130) if mi > 0 else (46, 110, 74))
            dr.text((lx + 8, ty2 + 5), mc["bot_hdr"], font=f_xs, fill=(216, 180, 254) if mi > 0 else (110, 231, 183))
            bot_hi = -1 if u < 0.28 else (2 if (mi in (0, 2, 3) and u > 0.50) else 1)
            for li, line in enumerate(mc["bot_lines"]):
                ly = ty2 + 22 + li * 18
                is_diff = (li == 3)
                if li == bot_hi and not is_diff:
                    dr.rectangle([lx + 4, ly - 1, lx + lw - 4, ly + 14], fill=(44, 48, 56))
                col = acc if is_diff else ((255, 236, 185) if li == bot_hi else (184, 198, 189))
                dr.text((lx + 8, ly), line, font=f_smb if (li == bot_hi or is_diff) else f_sm, fill=col)

            # Live step bar under left boxes
            dr.rounded_rectangle([lx, ty2 + th2 + 8, lx + lw, py + ph - 10], radius=6, fill=(26, 34, 30))

            # Arena canvas (Right side)
            ax, ay, aw, ah = px + 338, py + 44, 268, 206
            dr.rounded_rectangle([ax, ay, ax + aw, ay + ah], radius=6, fill=(17, 23, 20), outline=(44, 56, 49))
            for gx_i in range(ax + 24, ax + aw - 12, 32):
                dr.line([(gx_i, ay + 4), (gx_i, ay + ah - 4)], fill=(25, 34, 29), width=1)
            for gy_i in range(ay + 24, ay + ah - 8, 32):
                dr.line([(ax + 4, gy_i), (ax + aw - 4, gy_i)], fill=(25, 34, 29), width=1)

            wx1, wy1, wx2, wy2 = ax + 104, ay + 68, ax + 138, ay + 136
            dr.rectangle([wx1, wy1, wx2, wy2], fill=(56, 68, 61), outline=(92, 110, 99), width=2)
            dr.text((wx1 + 3, wy1 + 28), "COVER", font=f_xs, fill=(175, 188, 180))

            ex, ey = ax + 224, ay + 102 + math.sin(u * math.pi * 2) * 10
            dr.ellipse([ex - 9, ey - 9, ex + 9, ey + 9], fill=(239, 68, 68), outline=(254, 202, 202), width=2)
            dr.text((ex - 16, ey - 22), "ENEMY", font=f_xs, fill=(248, 113, 113))

            bx, by = float(ax + 44), float(ay + 124)
            crouch, ads, firing, sprint = False, False, False, False
            frag_pt, frag_blast = None, 0.0
            active_keys = set()
            timeline_txt = ""

            if mi == 0:
                bx = ax + 72 + math.sin(u * 14.0) * 4
                by = ay + 52 + math.sin(u * 11.0) * 26
                ads = True
                firing = (fi % 6) < 4
                active_keys = {"A" if math.cos(u * 11.0) < 0 else "D", "RMB"}
                if firing:
                    active_keys.add("LMB")
                timeline_txt = "0ms Local: Upright ADAD (No crouch/frag)"
            elif mi == 1:
                dr.arc([ax + 30, ay + 16, ax + 200, ay + 148], start=185, end=330, fill=acc, width=2)
                if u < 0.66:
                    k = u / 0.66
                    ang = math.radians(185 + k * 125)
                    bx = ax + 115 + math.cos(ang) * 78
                    by = ay + 102 + math.sin(ang) * 60
                    sprint = k < 0.85
                    active_keys = {"W", "Shift"} if sprint else {"W", "D"}
                    timeline_txt = "^ Sent -> Flank order (standing)"
                else:
                    bx = ax + 186
                    by = ay + 50 + math.sin((u - 0.66) * 18) * 6
                    ads = True
                    firing = (fi % 6) < 4
                    active_keys = {"D", "RMB", "LMB"} if firing else {"A", "RMB"}
                    timeline_txt = "System 1 Engage at flank"
            elif mi == 2:
                crouch = True
                active_keys.add("Ctrl")
                if u < 0.36:
                    bx = ax + 82
                    by = ay + 102 - (u / 0.36) * 24
                    active_keys.update({"A", "G"})
                    timeline_txt = "Intr -> Frag + Crouch stance"
                else:
                    j = math.sin((u - 0.36) * 22.0)
                    bx = ax + 84 + max(0.0, j) * 20
                    by = ay + 52 - max(0.0, j) * 14
                    ads = True
                    firing = j > 0.25 and (fi % 4 < 3)
                    active_keys.update({"D" if j > 0 else "A", "RMB"})
                    if firing:
                        active_keys.add("LMB")
                    timeline_txt = "Jiggle peek + Burst + Crouch"
                if 0.16 <= u <= 0.56:
                    fu = (u - 0.16) / 0.40
                    frag_pt = (ax + 82 + fu * 136, ay + 94 - math.sin(fu * math.pi) * 42)
                elif 0.56 < u <= 0.72:
                    frag_blast = (u - 0.56) / 0.16
            else:
                dr.line([(ax + 42, ay + 136), (ax + 112, ay + 50)], fill=acc, width=2)
                if u < 0.50:
                    k = u / 0.50
                    bx = ax + 42 + k * 70
                    by = ay + 136 - k * 86
                    sprint = True
                    active_keys = {"W", "Shift"}
                    timeline_txt = "CHUNK 1/2: sprint_to(1.8s)"
                else:
                    k = (u - 0.50) / 0.50
                    bx = ax + 112 + k * 44
                    by = ay + 50 - min(1.0, k * 1.5) * 6
                    crouch = True
                    ads = True
                    firing = k > 0.30 and (fi % 5 < 3)
                    active_keys = {"D", "Ctrl", "RMB"}
                    if firing:
                        active_keys.add("LMB")
                    timeline_txt = "CHUNK 2/2: crouch_peek(1.6s, ads)"

            aim_ang = math.atan2(ey - by, ex - bx)
            cone_span = 0.14 if ads else 0.28
            cone_len = 98 if ads else 72
            cone_pts = [(bx, by)]
            for s in range(9):
                ca = aim_ang - cone_span + 2.0 * cone_span * (s / 8.0)
                cone_pts.append((bx + math.cos(ca) * cone_len, by + math.sin(ca) * cone_len))
            dr.polygon(cone_pts, fill=(38, 66, 52) if ads else (46, 58, 72))

            if frag_pt:
                fx, fy = frag_pt
                dr.ellipse([fx - 4, fy - 4, fx + 4, fy + 4], fill=(52, 211, 153), outline=(255, 255, 255))
            if frag_blast > 0:
                rad = 8 + frag_blast * 22
                dr.ellipse([ex - rad, ey - rad, ex + rad, ey + rad], outline=(251, 146, 60), width=3)
            if firing:
                dr.line([(bx + math.cos(aim_ang) * 9, by + math.sin(aim_ang) * 9), (ex - 6, ey)], fill=(250, 204, 21), width=2)

            r_bot = 7 if crouch else 10
            dr.ellipse([bx - r_bot, by - r_bot, bx + r_bot, by + r_bot], fill=(59, 130, 246), outline=(255, 255, 255) if crouch else (191, 219, 254), width=2)
            state_lbl = ("CR " if crouch else "") + ("SPR" if sprint else ("ADS" if ads else "HIP"))
            dr.text((max(ax + 4, bx - 18), by + r_bot + 3), f"A1[{state_lbl}]", font=f_xs, fill=(147, 197, 253))

            # Timeline status & bar inside bottom-left card strip
            dr.text((lx + 10, ty2 + th2 + 16), timeline_txt, font=f_sm, fill=(224, 234, 226))
            bx_bar, by_bar, bw = lx + 10, py + ph - 22, lw - 20
            dr.rounded_rectangle([bx_bar, by_bar, bx_bar + bw, by_bar + 7], radius=3, fill=(16, 22, 19))
            dr.rounded_rectangle([bx_bar, by_bar, bx_bar + max(8, int(bw * u)), by_bar + 7], radius=3, fill=acc)

            # Keycaps under arena canvas (right column)
            ky = ay + ah + 12
            kx = ax
            for kname in mc["keys"]:
                kw = 33 if len(kname) <= 3 else 42
                on = kname in active_keys
                fill_k = acc if on else (30, 38, 34)
                txt_k = (12, 16, 14) if on else (150, 165, 156)
                dr.rounded_rectangle([kx, ky, kx + kw, ky + 23], radius=4, fill=fill_k, outline=(70, 86, 77))
                dr.text((kx + 5, ky + 5), kname, font=f_smb if on else f_xs, fill=txt_k)
                kx += kw + 4
            phase_lbl = "PHASE 1: Input / Sent" if u < 0.28 else ("PHASE 2: Decision / Groq" if u < 0.50 else "PHASE 3: 60Hz Act")
            dr.text((ax, ky + 32), phase_lbl, font=f_xs, fill=acc)

        frames.append(im.convert("P", palette=Image.Palette.ADAPTIVE, colors=220))

    gif_path = os.path.join(LLM_OUT, "llm_3modes_commands_response.gif")
    frames[0].save(gif_path, save_all=True, append_images=frames[1:], duration=75, loop=0, optimize=False)
    print("Wrote", gif_path)


def copy_analyzer_pngs():
    mapping = {
        "heatmap_movement_comparison.png": "bqnq_heatmap_movement_comparison.png",
        "heatmap_aim_and_flicks.png": "bqnq_heatmap_aim_and_flicks.png",
        "heatmap_recoil_pulldown.png": "bqnq_heatmap_recoil_pulldown.png",
        "human_likeness_scorecard.png": "bqnq_human_likeness_scorecard.png",
    }
    for src_name, dst_name in mapping.items():
        shutil.copyfile(os.path.join(SCRATCH_ANALYZER_DIR, src_name), os.path.join(EXP_OUT, dst_name))
        print("Copied", dst_name)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--from-embed-json", action="store_true",
                    help="Regenerate plots from saved bqnq_embed_data.json without raw 2_bqnq CSVs")
    args = ap.parse_args()
    if args.from_embed_json or not os.path.isdir(BQNQ_DIR):
        with open(SCRATCH_EMBED_JSON, encoding="utf-8") as f:
            embed = json.load(f)
        copy_analyzer_pngs()
        plot_summary_6way(embed["stats6"])
        plot_pairwise_matrix(np.asarray(embed["pairwiseMatrix"], dtype=float), embed["deadsectorSameMap"])
        plot_groq_modes_breakdown(embed["groq2bqnq"])
        make_3modes_command_response_gif()
        return
    ticks, flicks, recoil, summary, ratings, match_metas = load_2bqnq()
    stats6, auc_mat, pair_details, deadsector_pairs = compute_metrics_and_pairwise(ticks, flicks, recoil, summary)
    groq_list = parse_2bqnq_groq_logs()

    copy_analyzer_pngs()
    plot_summary_6way(stats6)
    plot_pairwise_matrix(auc_mat, deadsector_pairs)
    plot_groq_modes_breakdown(groq_list)
    make_3modes_command_response_gif()

    with open(os.path.join(SCRATCH_ANALYZER_DIR, "artifact_heatmaps.json"), encoding="utf-8") as f:
        heatmaps = json.load(f)

    embed = {
        "session": "2_bqnq",
        "player": "Tokey",
        "groupsOrder6": ORDER6,
        "stats6": stats6,
        "pairwiseMatrix": [[round(float(x), 3) for x in row] for row in auc_mat],
        "pairDetails": pair_details,
        "deadsectorSameMap": deadsector_pairs,
        "groq2bqnq": groq_list,
        "heatmaps": heatmaps,
        "ratings": ratings.to_dict(orient="records"),
    }
    with open(SCRATCH_EMBED_JSON, "w", encoding="utf-8") as f:
        json.dump(embed, f, indent=2)
    print("Wrote", SCRATCH_EMBED_JSON)


if __name__ == "__main__":
    import sys
    if "--gif-only" in sys.argv:
        make_3modes_command_response_gif()
    else:
        main()
