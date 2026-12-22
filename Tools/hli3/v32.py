"""HLI v3.2: v3.1 with the player's sitting of 2026-12-22 in the reference, which counts double (user 12-22: "more priority to latest match").

What differs from v3.1 (v31.py stays as it is and is printed beside this one):
  R1  segments: the reference holds the 37 old matches and the 8 of the new sitting that are not held out; the new ones have weight 2.
  R2  detector: windows of the MK18 only, on both sides (the bots carry nothing else). On every map half of the weight of the player's
      side belongs to the newest sitting and half to all older ones, whatever their numbers of windows are.
  R3  the control (the player against himself) is built the same way: one sitting against the others, the newest of the others with half.
Everything else (120 s segments, 20 windows of the candidate a map, 10 draws, 100 x m^0.85 x C^0.15) is v3.1.

    py -3 Tools/hli3/v32.py make                  the calibration, once (needs new_sitting.py newref --weight 2)
    py -3 Tools/hli3/v32.py bench <tag> [<tag>..] v3.1 and v3.2 of benches in Logs/LR2_HLI3_Tel_<tag>
    py -3 Tools/hli3/v32.py arms <a>=<t1>+<t2>..  mean of every arm, and the pooled detector with its main features
    py -3 Tools/hli3/v32.py moved <a>=<t1>+<t2>.. how far every feature of every arm is from the player (one bench is enough to see a habit move)
"""
from __future__ import annotations

import os
os.environ.setdefault("OMP_NUM_THREADS", "2")

import json
import pickle
import sys
import warnings
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
sys.path.insert(0, str(Path(__file__).resolve().parent))
warnings.filterwarnings("ignore")

from hli3 import data as D, score as S, v31 as V  # noqa: E402
import new_sitting as NS  # noqa: E402

NEWEST = NS.NAME
FILE = D.CACHE / "calibration32_x1.pkl"
META = ("source", "match", "actor_id", "group", "scene", "mk18", "bench")


def _cols(W):
    return [c for c in W.columns if c not in META]


def weighted_auc(h: pd.DataFrame, b: pd.DataFrame, wh: np.ndarray, seed: int, names=False):
    """AUC out of fold (folds by match) of the classifier of score.c2st_auc, with weights on the player's windows."""
    import lightgbm as lgb
    from sklearn.metrics import roc_auc_score
    from sklearn.model_selection import GroupKFold
    cols = _cols(h)
    X = pd.concat([h[cols], b[cols]], ignore_index=True)
    y = np.r_[np.zeros(len(h)), np.ones(len(b))]
    w = np.r_[wh / wh.sum(), np.full(len(b), 1.0 / len(b))] * len(X) / 2.0
    g = np.r_[h["match"].astype(str).to_numpy(object), (b["match"].astype(str) + "_" + b["actor_id"].astype(str)).to_numpy(object)]
    oof = np.full(len(X), np.nan)
    par = dict(n_estimators=200, learning_rate=0.05, num_leaves=15, min_child_samples=20, subsample=0.8, subsample_freq=1,
               colsample_bytree=0.8, reg_lambda=1.0, random_state=seed, verbose=-1)
    gain = np.zeros(len(cols))
    for tr, te in GroupKFold(n_splits=min(5, len(set(g)))).split(X, y, g):
        if len(set(y[tr])) < 2:
            continue
        clf = lgb.LGBMClassifier(**par)
        clf.fit(X.iloc[tr], y[tr], sample_weight=w[tr])
        oof[te] = clf.predict_proba(X.iloc[te])[:, 1]
        gain += clf.booster_.feature_importance("gain")
    ok = np.isfinite(oof)
    auc = float(roc_auc_score(y[ok], oof[ok], sample_weight=w[ok]))
    return (auc, pd.Series(gain / max(1e-9, gain.sum()), index=cols)) if names else auc


def side(W: pd.DataFrame, newest: str, maps, rng) -> tuple[pd.DataFrame, np.ndarray]:
    """The player's windows of one draw: up to 50 of the newest sitting and 50 of the others on each map, each half with weight 0.5."""
    idx, w = [], []
    for s in maps:
        halves = [np.flatnonzero(((W["scene"] == s) & ((W["source"] == newest) == new)).to_numpy()) for new in (True, False)]
        here = [p for p in halves if len(p) >= 8]
        for p in here:
            take = rng.choice(p, size=min(V.N_HUM_MAP // 2 if len(here) == 2 else V.N_HUM_MAP, len(p)), replace=False)
            idx.extend(take)
            w.extend([1.0 / len(here) / len(take)] * len(take))
    o = np.argsort(idx)
    return W.iloc[np.asarray(idx)[o]], np.asarray(w)[o]


def detector(Wh, Wc, newest=NEWEST, draws=V.DRAWS, seed=0, names=False) -> dict:
    maps = sorted(set(Wc["scene"]) & set(Wh["scene"]))
    held = {s: sorted(Wc.loc[Wc["scene"] == s, "match"].unique()) for s in maps}
    rng = np.random.default_rng(seed)
    out, imp = [], 0
    for k in range(draws):
        one = Wc[Wc["match"].isin([held[s][rng.integers(len(held[s]))] for s in maps])]
        b = V._draw(one, {s: V.N_BOT_MAP for s in maps}, rng)
        h, w = side(Wh, newest, maps, rng)
        r = weighted_auc(h, b, w, k, names)
        if names:
            imp = imp + r[1]
            r = r[0]
        out.append(r)
    a = np.array(out)
    return {"auc": float(a.mean()), "auc_sd": float(a.std()), "n_bot": len(b), "n_hum": len(h), **({"names": imp / draws} if names else {})}


def player_windows() -> pd.DataFrame:
    W = NS.windows([m for s in V.HUMAN for m in D.discover_human(s)] + NS.matches())
    return W[W["mk18"] >= NS.MK18].reset_index(drop=True)


ORDER = ["3hjH", "2aiA", "nda4", NEWEST]          # by date of recording


def control(W: pd.DataFrame) -> dict:
    sit = W["source"].map({**V.SITTINGS, NEWEST: NEWEST})
    W = W.assign(source=sit)
    jobs = []
    for s in ORDER:
        rest = [x for x in ORDER if x != s and (sit == x).sum() >= 20]
        if (sit == s).sum() >= 20 and rest:
            jobs += [(s, W[sit != s].reset_index(drop=True), W[sit == s].reset_index(drop=True), rest[-1], V.DRAWS, seed) for seed in (0, 1, 2)]
    with ProcessPoolExecutor(6) as ex:
        res = list(ex.map(_control_job, jobs))
    return {s: float(np.mean([a for n, a in res if n == s])) for s in dict.fromkeys(j[0] for j in jobs)}


def _control_job(j):
    s, others, own, newest, draws, seed = j
    return s, detector(others, own, newest=newest, draws=draws, seed=100 * seed)["auc"]


def make():
    c = pickle.load(open(D.ROOT / "Logs" / "HLI3_sitting_1222" / "calibration32_w2.pkl", "rb"))
    W = player_windows()
    ctl = control(W)
    c.update(Wh=W, control=ctl, auc_ref=max(0.5, float(np.mean(list(ctl.values())))), version="v3.2 x1")
    pickle.dump(c, open(FILE, "wb"))
    print("windows of the MK18:", W.groupby(["source", "scene"]).size().unstack(fill_value=0).to_string())
    print("the player against himself:", {k: round(v, 3) for k, v in ctl.items()}, "mean", round(c["auc_ref"], 3))


def calibration():
    if not FILE.exists():
        raise SystemExit("run 'v32.py make' first")
    return pickle.load(open(FILE, "rb"))


def score_group(cal, G, Wg, draws=V.DRAWS) -> dict:
    seg = V.segment_scores(cal, G)["HLI_seg_nogate"].to_numpy(float)
    det = detector(cal["Wh"], Wg, draws=draws)
    C = V.c_of(det["auc"], cal["auc_ref"])
    return {"hli32": round(S.group_hli(seg, C), 2), "seg_mean": round(float(seg.mean()), 2), "auc": round(det["auc"], 3),
            "auc_sd": round(det["auc_sd"], 3), "auc_ref": round(cal["auc_ref"], 3), "C": round(C, 3)}


def line(r) -> str:
    return (f"HLI v3.2 {r['hli32']:6.2f}  (segments {r['seg_mean']:.1f}, detector AUC {r['auc']} +- {r['auc_sd']} against player {r['auc_ref']}, "
            f"C {r['C']}; the sitting of 12-22 counts half)")


def bench_scores(ms: list, groups=("HumanFitted", "HumanLike")) -> dict:
    cal = calibration()
    df, W = V.load_bench(ms)
    return {g: {**score_group(cal, df[df["group"] == g], W[W["group"] == g]), "calibration32": cal["version"]} for g in groups if (df["group"] == g).any()}


def bench(tag, group="HumanFitted"):
    """Segments and 10 s windows of one bench; both are kept in the cache folder until the telemetry changes."""
    tel = D.ROOT / "Logs" / f"LR2_HLI3_Tel_{tag}"
    kept = D.CACHE / f"bench32_{tag}.pkl"
    newest = max((f.stat().st_mtime for f in tel.rglob("*") if f.is_file()), default=0)
    if kept.exists() and kept.stat().st_mtime > newest:
        df, W = pickle.load(open(kept, "rb"))
    else:
        df, W = V.load_bench(D.discover_bench(tel, tag))
        pickle.dump((df, W), open(kept, "wb"))
    return df[df["group"] == group], W[W["group"] == group]


def _moved_job(t):
    return t, bench(t)[1]


def cmd_moved(args):
    """moved <arm>=<t1>+<t2>.. : every window feature of every arm, as distance from the player (map by map, the newest sitting half) in SD of the player."""
    arms = {a.split("=")[0]: a.split("=")[1].split("+") for a in args}
    with ProcessPoolExecutor(4) as ex:
        W = dict(ex.map(_moved_job, [t for v in arms.values() for t in v]))
    H = calibration()["Wh"]
    cols = _cols(H)
    w = np.zeros(len(H))
    for s in H["scene"].unique():
        halves = [np.flatnonzero(((H["scene"] == s) & ((H["source"] == NEWEST) == new)).to_numpy()) for new in (True, False)]
        halves = [h for h in halves if len(h) >= 8]
        for h in halves:
            w[h] = 1.0 / len(halves) / len(h)
    mean = lambda X, w: (X * w[:, None]).sum(0) / w.sum()
    X = H[cols].to_numpy(float)
    X = np.where(np.isfinite(X), X, np.nanmedian(X, axis=0))
    m = mean(X, w)
    sd = np.sqrt(mean((X - m) ** 2, w))
    out = pd.DataFrame({"player": m, "sd": sd}, index=cols)
    for a, tags in arms.items():
        P = pd.concat([W[t] for t in tags])
        q = P[cols].to_numpy(float)
        q = np.where(np.isfinite(q), q, np.nanmedian(X, axis=0))
        v = np.zeros(len(P))
        for s in P["scene"].unique():
            i = (P["scene"] == s).to_numpy()
            v[i] = 1.0 / i.sum()
        out[a] = (mean(q, v) - m) / sd
        out[a + " sd"] = np.sqrt(mean((q - mean(q, v)) ** 2, v)) / sd           # 1 = spreads as much as the player
    names = list(arms)
    out["far"] = out[names].abs().max(axis=1)
    print(out.sort_values("far", ascending=False).drop(columns="far").round(2).to_string())
    return out


def _bench_job(t):
    """v3.1 and v3.2 of one bench; kept in Logs/LR2_HLI_SelfImprove/<tag>_v32.json until the calibration or the telemetry changes."""
    tel = D.ROOT / "Logs" / f"LR2_HLI3_Tel_{t}"
    key = [FILE.stat().st_mtime_ns, max((f.stat().st_mtime_ns for f in tel.rglob("*") if f.is_file()), default=0)]
    kept = D.ROOT / "Logs" / "LR2_HLI_SelfImprove" / f"{t}_v32.json"
    if kept.exists():
        k = json.loads(kept.read_text(encoding="utf-8"))
        if k.get("key") == key:
            return t, k["v31"], k["v32"]
    done = D.ROOT / "Logs" / "LR2_HLI_SelfImprove" / f"{t}_hli3.json"            # hli3_eval.py has scored it already
    if done.exists() and done.stat().st_mtime_ns > max(key):
        r = json.loads(done.read_text(encoding="utf-8")).get("groups", {}).get("HumanFitted", {})
        if isinstance(r.get("v31"), dict) and isinstance(r.get("v32"), dict) and "hli32" in r["v32"]:
            return t, r["v31"], r["v32"]
    try:
        g, w = bench(t)
        a, b = V.score_group(V.calibration(), g, w), score_group(calibration(), g, w)
    except Exception as ex:
        return t, None, f"{type(ex).__name__}: {ex}"
    a = {k: v for k, v in a.items() if isinstance(v, (int, float, str))}
    kept.write_text(json.dumps({"key": key, "v31": a, "v32": b}, indent=1), encoding="utf-8")
    return t, a, b


def scores(tags) -> dict:
    """Several benches at the same time (four programs; while bench games run they share the two cores kept free for helpers)."""
    out = {}
    with ProcessPoolExecutor(min(4, max(1, len(tags)))) as ex:
        for t, a, b in ex.map(_bench_job, tags):
            if a is None:
                print(f"  ! {t}: {b}", flush=True)
                continue
            out[t] = (a, b)
            print(f"{t:10s} v3.1 {a['hli31']:6.2f}  v3.2 {b['hli32']:6.2f}  segments {b['seg_mean']:.1f}  AUC {a['auc']} / {b['auc']}", flush=True)
    return out


def cmd_bench(tags):
    return scores(tags)


def _pool_job(j):
    """The detector on all benches of one arm together, with the features it looks at."""
    name, tags = j
    det = detector(calibration()["Wh"], pd.concat([bench(t)[1] for t in tags], ignore_index=True), draws=2 * V.DRAWS, names=True)
    return name, det["auc"], [(k, float(v)) for k, v in det["names"].sort_values(ascending=False).head(10).items()]


def cmd_arms(args):
    arms = {a.split("=")[0]: a.split("=")[1].split("+") for a in args}
    one = scores([t for v in arms.values() for t in v])
    jobs = [(n, [t for t in v if t in one]) for n, v in arms.items()]
    with ProcessPoolExecutor(min(4, len(jobs))) as ex:
        for name, auc, looks in ex.map(_pool_job, [j for j in jobs if j[1]]):
            r = np.array([(one[t][0]["hli31"], one[t][1]["hli32"], one[t][1]["seg_mean"], one[t][0]["auc"], one[t][1]["auc"]) for t in arms[name] if t in one], float)
            sd = r.std(axis=0, ddof=1) if len(r) > 1 else np.zeros(r.shape[1])
            print(f"{name:10s} n {len(r)}  v3.1 {r[:,0].mean():.2f} ({sd[0]:.2f})  v3.2 {r[:,1].mean():.2f} ({sd[1]:.2f})  segments {r[:,2].mean():.1f}  "
                  f"AUC {r[:,3].mean():.3f} / {r[:,4].mean():.3f}; pooled {auc:.3f}; looks at " + ", ".join(f"{k} {v:.2f}" for k, v in looks), flush=True)


if __name__ == "__main__":
    cmd, rest = (sys.argv[1] if len(sys.argv) > 1 else ""), sys.argv[2:]
    if cmd == "make":
        make()
    elif cmd == "bench" and rest:
        cmd_bench(rest)
    elif cmd == "arms" and rest:
        cmd_arms(rest)
    elif cmd == "moved" and rest:
        cmd_moved(rest)
    else:
        print(__doc__)
