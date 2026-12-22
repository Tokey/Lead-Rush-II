#!/usr/bin/env python3
"""HLI v3 command line.

  py -3 Tools/hli3_eval.py calibrate                 humans only: tolerance calibration, human recall (nested LOMO),
                                                     classifier control AUC -> Logs/HLI3_cache/calibration_*.pkl
  py -3 Tools/hli3_eval.py bench --tel <dir> --tag <tag> [--note "..."]
                                                     score a bot bench: HLI v3 and PSI per bot type, top tells,
                                                     appended to Logs/LR2_HLI_SelfImprove/hli3_history.json
  py -3 Tools/hli3_eval.py sessions                  score the bots in the human sessions vs the blind ratings
  py -3 Tools/hli3_eval.py history                   re-score every old editor bench (iter1..29) on the v3 ruler
  py -3 Tools/hli3_eval.py compare --a <tags> --b <tags> [--a2 <tags> --b2 <tags>]
                                                     may profile B replace A? (hli3/decide.py; one bench never decides)

HLI v3.1 (hli3/v31.py) is the repaired headline printed beside it; HLI v3 is computed and reported as before.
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
# Frozen on 12-22: new recordings used to join by themselves ("new1221"), which would have moved HLI v3 and taken in the matches that are
# held out. They are evaluated by hli3/new_sitting.py and get a version of their own.
HUMAN_SOURCES = ("2aiA", "3hjH", "Rq4f", "nda4")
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
    files = hashlib.sha1("|".join(sorted(m.tag for m in hm)).encode()).hexdigest()[:6]   # changed logs, new key
    key = f"{_hash(H)}-{files}_{F.FEATURE_VERSION}"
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
        t["human_value"] = S.ref_median(H, t["feature"], cal["ref1"].spec)
        t["loss"] = round(t["loss"], 4)
    psi_tells = S.top_tells(cal["ref0"], sc0, G, n=n_tells)
    for t in psi_tells:
        t["human_value"] = S.ref_median(H, t["feature"], cal["ref0"].spec)
        t["loss"] = round(t["loss"], 4)
    explain = explain_terms(cal, sc1, G, auc, C, hli)
    ci = hli_interval(sc1["HLI_seg"].to_numpy(float), auc, cal, n_bot=len(G), n_hum=int(cal["Wh"]["match"].nunique()))
    return {"hli": round(hli, 2), "hli_ci80": ci["ci80"], "auc_se": ci["auc_se"], "hli_seg_mean": round(float(sc1["HLI_seg"].mean()), 2),
            "hli_seg_p10": round(float(np.percentile(sc1["HLI_seg"], 10)), 2), "psi": round(psi, 2),
            "psi_seg_mean": round(float(sc0["HLI_seg"].mean()), 2), "c2st_auc": None if not np.isfinite(auc) else round(auc, 3),
            "C": round(C, 3), "gate": round(float(sc1["gate"].mean()), 3), "n_segments": int(len(G)),
            "kd": round(float(G["L_kd"].mean()), 3), "acc": round(float(np.nanmean(G["L_acc"])), 3),
            "domains": doms, "tells": tells, "psi_tells": psi_tells, "detector_top": imp, "explain": explain}


def hli_interval(seg: np.ndarray, auc: float, cal, n_bot: int, n_hum: int, B: int = 2000, seed: int = 7) -> dict:
    """Approximate 80 % interval of a bench's HLI: bot segments bootstrapped, and the detector AUC drawn from a normal
    with the Hanley-McNeil SE at the cluster level (one observation per bot segment and per human match, which is
    conservative: windows inside a match are not independent)."""
    seg = seg[np.isfinite(seg)]
    if seg.size < 3:
        return {"ci80": None, "auc_se": None}
    rng = np.random.default_rng(seed)
    m = rng.choice(seg, size=(B, seg.size), replace=True).mean(axis=1)
    se = None
    if np.isfinite(auc):
        A = float(np.clip(auc, 0.501, 0.999))
        q1, q2 = A / (2 - A), 2 * A * A / (1 + A)
        se = float(np.sqrt(max(0.0, A * (1 - A) + (n_bot - 1) * (q1 - A * A) + (n_hum - 1) * (q2 - A * A)) / max(1, n_bot * n_hum)))
        a = np.clip(rng.normal(A, se, B), 0.0, 1.0)
        c = np.array([S.detector_factor(x, cal["auc_ctrl"], cal["auc_ctrl_sd"]) for x in a])
    else:
        c = np.ones(B)
    h = np.array([S.group_hli(np.array([mm]), cc) for mm, cc in zip(m, c)])
    return {"ci80": [round(float(np.percentile(h, 10)), 1), round(float(np.percentile(h, 90)), 1)],
            "auc_se": None if se is None else round(se, 3)}


def explain_terms(cal, sc1: pd.DataFrame, G: pd.DataFrame, auc: float, C: float, hli: float) -> dict:
    """Every term of HLI v3 as evaluated for one bot group, next to the same terms for the player's own matches
    (each scored without itself), for the per-term page (Tools/hli3/explain_page.py)."""
    loo = cal["loo1"]
    ref = cal["ref1"]
    seg = sc1["HLI_seg"].to_numpy(float)
    m = float(np.nanmean(seg)) / 100.0
    auc_ref = min(0.9, max(0.5, cal["auc_ctrl"]) + max(0.0, cal["auc_ctrl_sd"]))
    doms = []
    for d, om in S.DOMAIN_WEIGHTS.items():
        if f"S_{d}" not in sc1.columns:
            continue
        sd = sc1[f"S_{d}"].to_numpy(float)
        row = {"domain": d, "name": F.DOMAIN_NAMES.get(d, d), "omega": om, "S": round(float(np.nanmean(sd)), 4),
               "S_human": round(float(np.nanmean(loo[f"S_{d}"])), 4) if f"S_{d}" in loo.columns else None,
               "log_loss": round(float(-om * np.nanmean(np.log(np.clip(sd, 1e-6, 1)))), 5),
               "n_features": int((ref.spec["domain"] == d).sum())}
        if f"J_{d}" in sc1.columns:
            row["J"] = round(float(np.nanmean(sc1[f"J_{d}"])), 4)
            row["J_human"] = round(float(np.nanmean(loo[f"J_{d}"])), 4) if f"J_{d}" in loo.columns else None
        doms.append(row)
    feats = []
    H = cal["H"]
    for c in [c for c in sc1.columns if c.startswith("z_")]:
        f = c[2:]
        z = sc1[c].to_numpy(float)
        if not np.isfinite(z).any():
            continue
        sp = ref.spec.loc[f]
        sim = float(np.nanmean(np.exp(-0.5 * np.clip(np.abs(z) - S.TAU, 0, None) ** 2)))
        feats.append({"feature": f, "domain": f[0], "category": sp["category"], "kappa": float(sp["kappa"]),
                      "weight": float(sp["weight"]), "transform": sp["transform"],
                      "scale_c": round(float(cal["cal1"].scale.get(f, 1.0)), 3),
                      "z_median": round(float(np.nanmedian(z)), 3), "similarity": round(sim, 4),
                      "loss": round((1 - sim) * float(sp["weight"]) * S.DOMAIN_WEIGHTS.get(f[0], 0), 5),
                      "bot": float(np.nanmedian(G[f])) if f in G.columns else None,
                      "human": S.ref_median(H, f, ref.spec) if f in H.columns else None})
    bio = [f["feature"] for f in feats if f["category"] == "biomech"]
    over = sorted(((f["feature"], f["z_median"]) for f in feats if f["category"] == "biomech" and abs(f["z_median"]) > S.GATE_Z),
                  key=lambda t: -abs(t[1]))
    return {
        "constants": {"tau": S.TAU, "beta_joint": S.BETA_JOINT, "omega_c2st": S.OMEGA_C2ST, "gate_z": S.GATE_Z,
                      "gate_k": S.GATE_K, "kappa": S.KAPPA, "cat_weight": S.CAT_WEIGHT},
        "final": {"seg_mean": round(m * 100, 3), "seg_term": round(m ** (1 - S.OMEGA_C2ST), 4), "auc": None if not np.isfinite(auc) else round(float(auc), 4),
                  "auc_ctrl": round(float(cal["auc_ctrl"]), 4), "auc_ctrl_sd": round(float(cal["auc_ctrl_sd"]), 4),
                  "auc_ref": round(auc_ref, 4), "C": round(float(C), 4), "C_term": round(float(C) ** S.OMEGA_C2ST, 4), "hli": round(float(hli), 3)},
        "segments": {"n": int(len(seg)), "hli_seg": [round(float(x), 2) for x in seg],
                     "human_hli_seg": [round(float(x), 2) for x in loo["HLI_seg"].to_numpy(float)],
                     "gate_mean": round(float(np.nanmean(sc1["gate"])), 4), "gate_lt1_share": round(float(np.mean(sc1["gate"] < 0.999)), 3),
                     "gate_human_mean": round(float(np.nanmean(loo["gate"])), 4), "gate_over": over[:12], "n_biomech": len(bio)},
        "domains": doms,
        "features": sorted(feats, key=lambda r: -r["loss"]),
    }


def print_group(name, r, show_tells=True):
    ci = r.get("hli_ci80")
    print(f"  {LABEL.get(name, name):10s} HLI v3 {r['hli']:6.2f}{f' [80 % {ci[0]}-{ci[1]}]' if ci else ''}  (segments {r['hli_seg_mean']:.1f}, p10 {r['hli_seg_p10']:.1f}, "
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
    schemas, gates = sorted({m.schema for m in ms}), sorted({m.gate for m in ms})
    print(f"  telemetry schema {schemas}, visibility {gates}")
    if "live_fov" in gates:
        print("  ! schema 6 maps: visibility used the live camera field of view, so the in-view features do not compare "
              "with the player's and the score is not comparable with other runs. Record the bench again.")
    res = {}
    for g in BOT_GROUPS:
        G = df[df["group"] == g]
        if len(G) == 0:
            continue
        res[g] = score_group(cal, G, W[W["group"] == g])
        print_group(g, res[g], show_tells=(g == "HumanFitted"))
    entry = {"tag": a.tag, "time": dt.datetime.now().isoformat(timespec="seconds"), "note": a.note, "tel": str(a.tel),
             "hz": hz, "maps": [m.scene for m in ms], "feature_version": F.FEATURE_VERSION, "calibration": cal["key"],
             "schema": schemas, "fov_gate": gates, "groups": res}
    if a.rescore:   # an older run scored again with the current features: kept apart from the run's own record
        entry["rescored_from"] = a.tag
        (HLI_DIR / f"{a.tag}_hli3_{F.FEATURE_VERSION}.json").write_text(json.dumps(entry, indent=1), encoding="utf-8")
    else:
        append_history(entry)
        (HLI_DIR / f"{a.tag}_hli3.json").write_text(json.dumps(entry, indent=1), encoding="utf-8")
    publish_iteration(entry, rescore=a.rescore)
    try:   # HLI v3.1 beside it; it must never cost the v3 result, which is already written
        from hli3 import v31
        for g, r31 in v31.bench_scores(ms).items():
            print(f"  {LABEL.get(g, g):10s} {v31.line(r31)}")
            if g in res:
                res[g]["v31"] = r31
        from hli3 import v32
        if v32.FILE.exists():      # v3.1 with the player's sitting of 12-22, which counts double
            for g, r32 in v32.bench_scores(ms).items():
                print(f"  {LABEL.get(g, g):10s} {v32.line(r32)}")
                if g in res:
                    res[g]["v32"] = r32
        (HLI_DIR / (f"{a.tag}_hli3_{F.FEATURE_VERSION}.json" if a.rescore else f"{a.tag}_hli3.json")).write_text(
            json.dumps(entry, indent=1), encoding="utf-8")
        out = DOC_DIR / "iterations" / (f"rescore_{F.FEATURE_VERSION}" if a.rescore else "") / f"{a.tag}.json"
        out.write_text(json.dumps(entry, indent=1), encoding="utf-8")
        if not a.rescore:
            append_history(entry)
        print("  one bench decides nothing: see the compare command (8 benches per arm, then run the winner again)")
    except Exception as ex:
        print(f"HLI v3.1 not computed: {type(ex).__name__}: {ex}")
    if not a.rescore and "HumanFitted" in res:
        try:   # the per-term page always shows the newest run
            from hli3 import explain_page
            print("per-term page:", explain_page.write(entry))
        except Exception as ex:  # the page must never cost a bench result
            print("per-term page not written:", ex)
    best = res.get("HumanFitted", {}).get("hli")
    print(f"RESULT {a.tag}: TOKEY FIT HLI v3 = {best}  (target 90)")


DOC_DIR = D.ROOT / "Docs" / "Research" / "HLI_v3"


def publish_iteration(entry: dict, rescore: bool = False):
    """Tracked copy of every bench (Logs/ is git-ignored): Docs/Research/HLI_v3/iterations/<tag>.json (+ the profile the
    runner snapshotted) and a regenerated ITERATIONS.md table, so each pushed iteration carries its numbers. A re-score
    (an older run scored again after a feature-version change) goes to iterations/rescore_<version>/<tag>.json and its
    own table, so the run's original record stays as it was."""
    it = DOC_DIR / "iterations"
    it.mkdir(parents=True, exist_ok=True)
    if rescore:
        rd = it / f"rescore_{entry.get('feature_version', F.FEATURE_VERSION)}"
        rd.mkdir(parents=True, exist_ok=True)
        (rd / f"{entry['tag']}.json").write_text(json.dumps(entry, indent=1), encoding="utf-8")
    else:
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
                     f"{np.mean([h or 0 for h in e.get('hz', [0])]):.0f} | {e.get('feature_version', 'f1')} | **{fit.get('hli', float('nan'))}**{f" ({fit['hli_ci80'][0]}-{fit['hli_ci80'][1]})" if fit.get('hli_ci80') else ''} | "
                     f"{fit.get('hli_seg_mean', '')} | {fit.get('c2st_auc', '')} | {fit.get('psi', '')} | {hl.get('hli', '')} | "
                     f"{fit.get('kd', '')} | {doms} | {tells} | {e.get('note', '').replace('|', '/')} |"))
    rows.sort()
    # the player's own score per session, from the calibration in use (was a fixed sentence that went stale)
    try:
        _rs = json.loads((HLI_DIR / "hli3_calibration.json").read_text(encoding="utf-8"))["human_recall_hli"]["by_session"]
        _by_session = ", ".join(f"{v:.1f} ({k})" for k, v in _rs.items())
    except (OSError, KeyError, ValueError):
        _by_session = "about 95 in each session"
    md = ["# HLI v3 bench iterations (TOKEY FIT bots vs the player's own matches)", "",
          "Generated by `Tools/hli3_eval.py bench` after every run of `Tools/run_hli3_iteration.ps1` (player build, 4 maps x 120 s, "
          "2 HumanLike + 3 TOKEY FIT bots, FFA). HLI v3 = 100 x (mean segment score / 100)^0.85 x C^0.15, where C comes from "
          "the classifier test (AUC 0.5 = cannot tell bots from the player). Target: 90. In brackets (from v3i08): an approximate "
          "80 % interval (bot segments bootstrapped, detector AUC with a cluster-level SE, conservative), about +-10 points for "
          "one 4-map bench, so differences under ~5 points between two runs are not evidence on their own. The player's own matches score "
          f"{_by_session}, each scored against a reference built without it. Method: "
          "[HLI_V3_METHOD.md](HLI_V3_METHOD.md). Every term of the newest run, evaluated: "
          "[hli-v3-terms.html](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/HLI_v3/hli-v3-terms.html) "
          "([source](hli-v3-terms.html)).", "",
          "**No single run here decides anything** (runs of one profile differ by about 4.5 points on HLI v3 "
          "and 1.4 on v3.1). Profile B replaces A only "
          "with 8 benches per arm run in turns, a higher HLI v3.1 mean at p < 0.05, and the same again on new runs "
          "(`py -3 Tools/hli3_eval.py compare`). HLI v3.1 of the runs up to v3i76: [V31_SCORES.md](V31_SCORES.md); "
          "a later run has it in iterations/<tag>.json. HLI v3 and v3.1 use different rulers and must not be compared "
          "with each other. v3.1 is not a share of being human: bad old bots read about 50 to 60 on it.", "",
          "| Tag | Time | Hz | Features | TOKEY FIT HLI v3 | Segment mean | Classifier AUC | PSI | HumanLike HLI v3 | K/D | Domains (0-1) | Top tells | Change |",
          "|---|---|---|---|---|---|---|---|---|---|---|---|---|"]
    md += [r for _, r in rows]
    for rd in sorted(it.glob("rescore_*")):
        ver = rd.name.replace("rescore_", "")
        md += ["", f"## Every run re-scored with feature version {ver}", "",
               f"Same telemetry, scored again after the measures changed to {ver} (see HLI_V3_METHOD.md), so runs before "
               "and after the change compare fairly. The table above keeps each run's own score.", "",
               "| Tag | TOKEY FIT HLI v3 | Segment mean | Classifier AUC | PSI | HumanLike HLI v3 | Domains (0-1) | Top tells |",
               "|---|---|---|---|---|---|---|---|"]
        for f in sorted(rd.glob("*.json")):
            e = json.loads(f.read_text(encoding="utf-8"))
            g = e.get("groups", {})
            fit, hl = g.get("HumanFitted", {}), g.get("HumanLike", {})
            doms = " ".join(f"{k}{v:.2f}" for k, v in fit.get("domains", {}).items())
            tells = ", ".join(t["feature"] for t in fit.get("tells", [])[:4])
            md.append(f"| {e['tag']} | **{fit.get('hli', float('nan'))}** | {fit.get('hli_seg_mean', '')} | {fit.get('c2st_auc', '')} | "
                      f"{fit.get('psi', '')} | {hl.get('hli', '')} | {doms} | {tells} |")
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


def v31_calibration(tag: str) -> str:
    """The calibration behind v31_value(tag)."""
    f = DOC_DIR / "iterations" / f"{tag}.json"
    if f.exists():
        r = json.loads(f.read_text(encoding="utf-8")).get("groups", {}).get("HumanFitted", {}).get("v31")
        if r:
            return r.get("calibration31", "not stored")
    t = DOC_DIR / "v31_scores.json"
    return json.loads(t.read_text(encoding="utf-8"))["calibration31"] if t.exists() else "not stored"


def v31_value(tag: str):
    """HLI v3.1 of a bench: from its own record, else from the table of old benches."""
    f = DOC_DIR / "iterations" / f"{tag}.json"
    if f.exists():
        r = json.loads(f.read_text(encoding="utf-8")).get("groups", {}).get("HumanFitted", {}).get("v31")
        if r:
            return r["hli31"]
    t = DOC_DIR / "v31_scores.json"
    r = json.loads(t.read_text(encoding="utf-8"))["benches"].get(tag) if t.exists() else None
    return r["v31"]["hli31"] if r and r["v31"] else float("nan")


def v32_value(tag: str):
    """HLI v3.2 of a bench, from its own record."""
    f = DOC_DIR / "iterations" / f"{tag}.json"
    r = json.loads(f.read_text(encoding="utf-8")).get("groups", {}).get("HumanFitted", {}).get("v32") if f.exists() else None
    return r["hli32"] if r else float("nan")


def cmd_compare(a):
    from hli3 import decide
    value, name31 = (v32_value, "v3.2") if a.v32 else (v31_value, "v3.1")
    tags = [t for name in ("a", "b", "a2", "b2") for t in getattr(a, name).split(",") if t]
    twice = sorted({t for t in tags if tags.count(t) > 1})
    if twice:     # a bench counts once; the confirmation needs new runs
        raise SystemExit(f"tags listed more than once: {', '.join(twice)}")
    missing = [t for t in tags if not np.isfinite(value(t))]
    if missing:
        raise SystemExit(f"no HLI {name31} for: {', '.join(missing)}")
    cals = [] if a.v32 else sorted({v31_calibration(t) for t in tags})
    if len(cals) > 1:
        raise SystemExit(f"the benches were scored on different v3.1 calibrations: {', '.join(cals)}")
    arm = lambda tags: [value(t) for t in tags.split(",") if t]
    for name in ("a", "b", "a2", "b2"):
        v = [x for x in arm(getattr(a, name)) if np.isfinite(x)]
        if v:
            print(f"  {name:3s} n={len(v):2d} HLI {name31} mean {np.mean(v):.2f} SD {np.std(v, ddof=1) if len(v) > 1 else 0:.2f}")
    print(decide.decide(arm(a.a), arm(a.b), arm(a.a2), arm(a.b2)))


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    c = sub.add_parser("calibrate")
    c.add_argument("--force", action="store_true")
    b = sub.add_parser("bench")
    b.add_argument("--tel", required=True)
    b.add_argument("--tag", required=True)
    b.add_argument("--note", default="")
    b.add_argument("--rescore", action="store_true", help="score an older run again with the current features (kept apart)")
    sub.add_parser("sessions")
    h = sub.add_parser("history")
    h.add_argument("--no-c2st", action="store_true")
    k = sub.add_parser("compare")
    k.add_argument("--a", required=True, help="bench tags of the present profile, comma separated")
    k.add_argument("--b", required=True, help="bench tags of the new profile")
    k.add_argument("--a2", default="", help="confirmation runs of the present profile")
    k.add_argument("--b2", default="", help="confirmation runs of the new profile")
    k.add_argument("--v32", action="store_true", help="compare HLI v3.2 instead of v3.1")
    a = ap.parse_args()
    {"compare": cmd_compare, "calibrate": cmd_calibrate, "bench": cmd_bench, "sessions": cmd_sessions, "history": cmd_history}[a.cmd](a)


if __name__ == "__main__":
    main()
