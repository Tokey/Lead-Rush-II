#!/usr/bin/env python3
"""HLI v3 command line.

  py -3 Tools/hli3_eval.py calibrate                 humans only: tolerance calibration, human recall (nested LOMO),
                                                     classifier control AUC -> Logs/HLI3_cache/calibration_*.pkl
  py -3 Tools/hli3_eval.py bench --tel <dir> --tag <tag> [--note "..."]
                                                     score a bot bench: HLI v3 and PSI per bot type, top tells,
                                                     appended to Logs/LR2_HLI_SelfImprove/hli3_history.json
  py -3 Tools/hli3_eval.py sessions                  score the bots in the human sessions vs the blind ratings
  py -3 Tools/hli3_eval.py history                   re-score every old editor bench (iter1..29) on the v3 ruler

HLI v3 = "could this be a human?" (between-player prior on, any human).
PSI    = Playstyle Similarity Index: "is this the same player?" (prior off, Tokey's own spread only).
"""

from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import json
import pickle
import sys
import warnings
from pathlib import Path

import numpy as np
import pandas as pd

warnings.filterwarnings("ignore")
sys.path.insert(0, str(Path(__file__).resolve().parent))
from hli3 import data as D  # noqa: E402
from hli3 import features as F  # noqa: E402
from hli3 import score as S  # noqa: E402

HLI_DIR = D.ROOT / "Logs" / "LR2_HLI_SelfImprove"
HISTORY = HLI_DIR / "hli3_history.json"
HUMAN_SOURCES = ("2aiA", "3hjH", "Rq4f")
BOT_GROUPS = ("HumanFitted", "HumanLike", "LlmEnhanced", "DumbRobotic")
LABEL = {"HumanFitted": "TOKEY FIT", "HumanLike": "HumanLike", "LlmEnhanced": "LLM", "DumbRobotic": "Dumb", "Human": "Human"}


def human_matches():
    out = []
    for s in HUMAN_SOURCES:
        out.extend(D.discover_human(s))
    return out


def human_table():
    hm = human_matches()
    df = F.extract(hm, verbose=False)
    return hm, df


def _hash(df: pd.DataFrame) -> str:
    return hashlib.sha1(pd.util.hash_pandas_object(df[["match", "seg", "alive_s"]], index=False).values.tobytes()
                        ).hexdigest()[:10]


def windows_for(matches) -> pd.DataFrame:
    parts = [S.match_windows(m) for m in matches]
    parts = [p for p in parts if len(p)]
    return pd.concat(parts, ignore_index=True) if parts else pd.DataFrame()


WCOLS = None


def wcols(W):
    return [c for c in W.columns if c not in ("source", "match", "actor_id", "group")]


# ---------------------------------------------------------------------------------------------------- calibration

def get_calibration(force=False, verbose=True):
    hm, df = human_table()
    fc = F.feature_columns(df)
    H = df[df["group"] == "Human"].copy()
    key = _hash(H) + "_" + F.FEATURE_VERSION
    p = D.CACHE / f"calibration_{key}.pkl"
    if p.exists() and not force:
        return pickle.load(open(p, "rb"))
    if verbose:
        print(f"calibrating on {len(H)} human segments / {H['match'].nunique()} matches ({key}) ...", flush=True)
    cal1 = S.calibrate(H, fc, 1.0)
    cal0 = S.calibrate(H, fc, 0.0)
    loo1 = S.human_loo(H, fc, 1.0, nested=True)
    loo0 = S.human_loo(H, fc, 0.0, nested=True)
    W = windows_for(hm)
    Wh = W[W["group"] == "Human"]
    auc_ctrl, auc_ctrl_sd = S.c2st_control(Wh[wcols(Wh) + ["match"]], n_rep=8)
    out = {"key": key, "fc": fc, "H": H, "cal1": cal1, "cal0": cal0, "loo1": loo1, "loo0": loo0,
           "auc_ctrl": auc_ctrl, "auc_ctrl_sd": auc_ctrl_sd, "Wh": Wh,
           "ref1": S.fit_calibrated(H, fc, cal1), "ref0": S.fit_calibrated(H, fc, cal0)}
    pickle.dump(out, open(p, "wb"))
    return out


def recall_summary(loo: pd.DataFrame) -> dict:
    v = loo["HLI_seg"].to_numpy()
    pm = loo.groupby("match")["HLI_seg"].mean()
    return {"segments": int(len(v)), "matches": int(len(pm)), "mean": round(float(v.mean()), 2),
            "median": round(float(np.median(v)), 2), "p10": round(float(np.percentile(v, 10)), 2),
            "min": round(float(v.min()), 2), "share_ge90": round(float((v >= 90).mean()), 3),
            "share_ge80": round(float((v >= 80).mean()), 3), "match_min": round(float(pm.min()), 2),
            "match_mean": round(float(pm.mean()), 2),
            "by_session": {k: round(float(x), 2) for k, x in loo.groupby("source")["HLI_seg"].mean().items()}}


def cmd_calibrate(a):
    cal = get_calibration(force=a.force)
    r1, r0 = recall_summary(cal["loo1"]), recall_summary(cal["loo0"])
    print("HLI v3 human recall (nested leave-one-match-out):", json.dumps(r1))
    print("PSI (Tokey) self-recall (nested leave-one-match-out):", json.dumps(r0))
    print(f"classifier control AUC (human vs human): {cal['auc_ctrl']:.3f} +- {cal['auc_ctrl_sd']:.3f}")
    HLI_DIR.mkdir(parents=True, exist_ok=True)
    (HLI_DIR / "hli3_calibration.json").write_text(json.dumps({
        "key": cal["key"], "feature_version": F.FEATURE_VERSION, "n_features": len(cal["fc"]),
        "human_recall_hli": r1, "human_recall_psi": r0, "auc_ctrl": cal["auc_ctrl"], "auc_ctrl_sd": cal["auc_ctrl_sd"],
        "scale_gt_1_5": {k: round(float(v), 2) for k, v in cal["cal1"].scale[cal["cal1"].scale > 1.5].items()},
        "joint_q90": cal["cal1"].q90}, indent=1), encoding="utf-8")


# ---------------------------------------------------------------------------------------------------- scoring a set of bots

def score_group(cal, G: pd.DataFrame, Wg: pd.DataFrame, n_tells=10, c2st=True) -> dict:
    sc1 = S.score_segments(cal["ref1"], G, cal["cal1"].q90)
    sc0 = S.score_segments(cal["ref0"], G, cal["cal0"].q90)
    auc = np.nan
    imp = []
    if c2st and len(Wg) >= 20:
        Wh = cal["Wh"]
        cols = wcols(Wh)
        auc, clf, X, y = S.c2st_auc(Wh[cols], Wg[cols], Wh["match"], Wg["match"] + "_" + Wg["actor_id"].astype(str),
                                    return_model=True)
        gain = clf.booster_.feature_importance("gain")
        order = np.argsort(-gain)[:8]
        tot = gain.sum() or 1.0
        imp = [{"window_feature": cols[i], "gain_share": round(float(gain[i] / tot), 3),
                "human_median": round(float(np.nanmedian(Wh[cols[i]])), 3),
                "bot_median": round(float(np.nanmedian(Wg[cols[i]])), 3)} for i in order]
    C = S.detector_factor(auc, cal["auc_ctrl"], cal["auc_ctrl_sd"])
    hli = S.group_hli(sc1["HLI_seg"].to_numpy(), C)
    psi = S.group_hli(sc0["HLI_seg"].to_numpy(), C)
    doms = {c[2:]: round(float(sc1[c].mean()), 3) for c in sc1.columns if c.startswith("S_")}
    tells = S.top_tells(cal["ref1"], sc1, G, n=n_tells)
    H = cal["H"]
    for t in tells:
        t["human_value"] = float(np.nanmedian(H[t["feature"]]))
        t["loss"] = round(t["loss"], 4)
    psi_tells = S.top_tells(cal["ref0"], sc0, G, n=n_tells)
    for t in psi_tells:
        t["human_value"] = float(np.nanmedian(H[t["feature"]]))
        t["loss"] = round(t["loss"], 4)
    return {"hli": round(hli, 2), "hli_seg_mean": round(float(sc1["HLI_seg"].mean()), 2),
            "hli_seg_p10": round(float(np.percentile(sc1["HLI_seg"], 10)), 2), "psi": round(psi, 2),
            "psi_seg_mean": round(float(sc0["HLI_seg"].mean()), 2), "c2st_auc": None if not np.isfinite(auc) else round(auc, 3),
            "C": round(C, 3), "gate": round(float(sc1["gate"].mean()), 3), "n_segments": int(len(G)),
            "kd": round(float(G["L_kd"].mean()), 3), "acc": round(float(np.nanmean(G["L_acc"])), 3),
            "domains": doms, "tells": tells, "psi_tells": psi_tells, "detector_top": imp}


def print_group(name, r, show_tells=True):
    print(f"  {LABEL.get(name, name):10s} HLI v3 {r['hli']:6.2f}  (segments {r['hli_seg_mean']:.1f}, p10 {r['hli_seg_p10']:.1f}, "
          f"detector AUC {r['c2st_auc']} -> C {r['C']})  PSI {r['psi']:.2f}  K/D {r['kd']:.2f}  n={r['n_segments']}")
    print("     domains: " + " ".join(f"{k}:{v:.2f}" for k, v in r["domains"].items()))
    if show_tells:
        for t in r["tells"][:8]:
            print(f"     tell {t['feature']:20s} bot {t['bot_value']:9.3f}  human {t['human_value']:9.3f}  z {t['z_median']:+.2f}  "
                  f"sim {t['similarity']:.2f}  ({t['domain']})")
        if r["detector_top"]:
            print("     detector uses: " + ", ".join(f"{d['window_feature']} {d['gain_share']:.2f} (bot {d['bot_median']} vs human {d['human_median']})"
                                            for d in r["detector_top"][:5]))


def append_history(entry: dict):
    HLI_DIR.mkdir(parents=True, exist_ok=True)
    hist = json.loads(HISTORY.read_text(encoding="utf-8")) if HISTORY.exists() else []
    hist = [h for h in hist if h.get("tag") != entry["tag"]]
    hist.append(entry)
    HISTORY.write_text(json.dumps(hist, indent=1), encoding="utf-8")


def cmd_bench(a):
    cal = get_calibration()
    ms = D.discover_bench(Path(a.tel), a.tag)
    if not ms:
        raise SystemExit(f"no telemetry under {a.tel}")
    df = F.extract(ms, verbose=False)
    W = windows_for(ms)
    hz = [m.meta.get("measuredSampleHz") for m in ms]
    print(f"HLI v3 bench {a.tag}: {len(ms)} maps, {len(df)} segments, sample rate {np.round(hz, 1).tolist()} Hz, "
          f"human recall {recall_summary(cal['loo1'])['mean']:.1f}")
    res = {}
    for g in BOT_GROUPS:
        G = df[df["group"] == g]
        if len(G) == 0:
            continue
        res[g] = score_group(cal, G, W[W["group"] == g])
        print_group(g, res[g], show_tells=(g == "HumanFitted"))
    entry = {"tag": a.tag, "time": dt.datetime.now().isoformat(timespec="seconds"), "note": a.note, "tel": str(a.tel),
             "hz": hz, "maps": [m.scene for m in ms], "feature_version": F.FEATURE_VERSION, "calibration": cal["key"],
             "groups": res}
    append_history(entry)
    (HLI_DIR / f"{a.tag}_hli3.json").write_text(json.dumps(entry, indent=1), encoding="utf-8")
    publish_iteration(entry)
    best = res.get("HumanFitted", {}).get("hli")
    print(f"RESULT {a.tag}: TOKEY FIT HLI v3 = {best}  (target 90)")


DOC_DIR = D.ROOT / "Docs" / "Research" / "HLI_v3"


def publish_iteration(entry: dict):
    """Tracked copy of every bench (Logs/ is git-ignored): Docs/Research/HLI_v3/iterations/<tag>.json (+ the profile the
    runner snapshotted) and a regenerated ITERATIONS.md table, so each pushed iteration carries its numbers."""
    it = DOC_DIR / "iterations"
    it.mkdir(parents=True, exist_ok=True)
    (it / f"{entry['tag']}.json").write_text(json.dumps(entry, indent=1), encoding="utf-8")
    prof = HLI_DIR / f"{entry['tag']}_profile.json"
    if prof.exists():
        (it / f"{entry['tag']}_profile.json").write_text(prof.read_text(encoding="utf-8"), encoding="utf-8")
    rows = []
    for f in sorted(it.glob("*.json")):
        if f.name.endswith("_profile.json"):
            continue
        e = json.loads(f.read_text(encoding="utf-8"))
        g = e.get("groups", {})
        fit, hl = g.get("HumanFitted", {}), g.get("HumanLike", {})
        doms = " ".join(f"{k}{v:.2f}" for k, v in fit.get("domains", {}).items())
        tells = ", ".join(t["feature"] for t in fit.get("tells", [])[:4])
        rows.append((e.get("time", ""), f"| {e['tag']} | {e.get('time', '')[:16].replace('T', ' ')} | "
                     f"{np.mean([h or 0 for h in e.get('hz', [0])]):.0f} | **{fit.get('hli', float('nan'))}** | "
                     f"{fit.get('hli_seg_mean', '')} | {fit.get('c2st_auc', '')} | {fit.get('psi', '')} | {hl.get('hli', '')} | "
                     f"{fit.get('kd', '')} | {doms} | {tells} | {e.get('note', '').replace('|', '/')} |"))
    rows.sort()
    md = ["# HLI v3 bench iterations (TOKEY FIT bots vs the player's own matches)", "",
          "Generated by `Tools/hli3_eval.py bench` after every run of `Tools/run_hli3_iteration.ps1` (player build, 4 maps x 120 s, "
          "2 HumanLike + 3 TOKEY FIT bots, FFA). HLI v3 = 100 x (mean segment score / 100)^0.85 x C^0.15, where C comes from "
          "the classifier test (AUC 0.5 = can't tell bots from the player). Target: 90. The player's own matches score "
          "96.4 (2aiA) and 94.8 (3hjH), each scored against a reference built without it. Method: "
          "[HUMAN_LIKENESS_EVALUATION.md](../HUMAN_LIKENESS_EVALUATION.md#hli-v3).", "",
          "| Tag | Time | Hz | TOKEY FIT HLI v3 | Segment mean | Classifier AUC | PSI | HumanLike HLI v3 | K/D | Domains (0-1) | Top tells | Change |",
          "|---|---|---|---|---|---|---|---|---|---|---|---|"]
    md += [r for _, r in rows]
    (DOC_DIR / "ITERATIONS.md").write_text("\n".join(md) + "\n", encoding="utf-8")


def cmd_sessions(a):
    from scipy import stats
    cal = get_calibration()
    hm, df = human_table()
    W = windows_for(hm)
    rows = []
    print("Bots in the human sessions (reference = all human matches; classifier per bot type and session):")
    for (src, g), G in df[df["group"] != "Human"].groupby(["source", "group"]):
        r = score_group(cal, G, W[(W["source"] == src) & (W["group"] == g)], c2st=True)
        print_group(f"{src}:{g}", r, show_tells=False)
        rows.append({"source": src, "group": g, **{k: r[k] for k in ("hli", "hli_seg_mean", "psi", "c2st_auc", "C", "kd")}})
    # per match (no classifier: one match is too small for it)
    sc = S.score_segments(cal["ref1"], df[df["group"] != "Human"], cal["cal1"].q90)
    B = df[df["group"] != "Human"].assign(HLI_seg=sc["HLI_seg"].values)
    pm = B.groupby("match").agg(hli=("HLI_seg", "mean"), rating=("rating", "first"), group=("group", "first"),
                                source=("source", "first")).dropna()
    r, rho = stats.pearsonr(pm["hli"], pm["rating"])[0], stats.spearmanr(pm["hli"], pm["rating"])[0]
    print(f"per-match bot HLI (segment part) vs blind rating: n={len(pm)} Pearson r={r:.3f} Spearman rho={rho:.3f}")
    out = {"groups": rows, "per_match": pm.reset_index().to_dict("records"), "pearson": r, "spearman": rho}
    (HLI_DIR / "hli3_sessions.json").write_text(json.dumps(out, indent=1, default=float), encoding="utf-8")


def cmd_history(a):
    cal = get_calibration()
    rows = []
    for d in sorted((D.ROOT / "Logs").glob("LR2_OldVsNew_Tel_iter*"), key=lambda p: int(p.name.split("iter")[1])):
        ms = D.discover_bench(d)
        df = F.extract(ms, verbose=False)
        W = windows_for(ms)
        row = {"tag": d.name.replace("LR2_OldVsNew_Tel_", ""), "hz": float(np.mean([m.meta.get("measuredSampleHz") or 0 for m in ms]))}
        for g in ("HumanFitted", "HumanLike"):
            G = df[df["group"] == g]
            if len(G):
                r = score_group(cal, G, W[W["group"] == g], n_tells=3, c2st=not a.no_c2st)
                row[g] = {k: r[k] for k in ("hli", "hli_seg_mean", "psi", "c2st_auc", "C", "kd")}
        rows.append(row)
        f_ = row.get("HumanFitted", {})
        l_ = row.get("HumanLike", {})
        print(f"  {row['tag']:7s} {row['hz']:5.1f} Hz  TOKEY FIT {f_.get('hli', float('nan')):6.2f} (PSI {f_.get('psi', float('nan')):6.2f}, AUC {f_.get('c2st_auc')})"
              f"   HumanLike {l_.get('hli', float('nan')):6.2f}", flush=True)
    (HLI_DIR / "hli3_rescored_editor_benches.json").write_text(json.dumps(rows, indent=1), encoding="utf-8")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    c = sub.add_parser("calibrate")
    c.add_argument("--force", action="store_true")
    b = sub.add_parser("bench")
    b.add_argument("--tel", required=True)
    b.add_argument("--tag", required=True)
    b.add_argument("--note", default="")
    sub.add_parser("sessions")
    h = sub.add_parser("history")
    h.add_argument("--no-c2st", action="store_true")
    a = ap.parse_args()
    {"calibrate": cmd_calibrate, "bench": cmd_bench, "sessions": cmd_sessions, "history": cmd_history}[a.cmd](a)


if __name__ == "__main__":
    main()
