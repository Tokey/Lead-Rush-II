"""The exam before the fitted bot g1 (plays recorded pieces of the player's look and keys) replaces b0h in the game.

Question: g1 is above b0h on HLI v3.3. Its pieces come from matches that are also in the reference of v3.3. Is it still harder to tell
from the player when the player's side is made only of the matches that were held out, which no reference, no piece and no setting has seen?

Written 2026-12-23 before any held out match was read for it (model claude-opus-5-6). The rule, fixed in advance:
  - Player, "held": all held out matches of both sittings of 12-22, 10 s windows with the MK18 in the hands for 90 % of the time or more.
    Player, "used": the matches of the same two sittings that are not held out, same rule. Only maps that both sides have.
    Both sides give the same number of windows per map to every classifier.
  - Bots: the two decision sets, 16 benches of b0h and 16 of g1 (v11 and v12). One value per bench: AUC of the detector of v3.1
    (bench windows against the player's windows, folds by match, 10 draws, the same draws for both bots). Lower = harder to tell apart.
  - PASS when, on "held", the mean AUC of g1 is lower than that of b0h with a two-sided permutation test over benches p < 0.05,
    and the gain (b0h minus g1) on "held" is at least half of the gain on "used". Otherwise g1 does not come into the game.
  - Reported beside it, without a vote: the player's held out windows against his used ones.
Repaired after an independent review, before the run: (1) the folds are made for player and bots apart and then joined, so that no fold
has one side only (c2st_auc skips such folds without a word); (2) every listed match must be read, or the exam stops; (3) the pieces hold
nothing of the evening and no held out match, so "used" is mostly unseen by the pieces too: the first half of the rule is the real test.
The verdict holds for the two files whose md5 is written into the result, and for no others.

What it cannot show: the held out matches are of the same day and the same person as the used ones.

    py -3 Tools/hli3/held_exam.py dry      the same steps with the evening's used matches in the place of the held out ones
    py -3 Tools/hli3/held_exam.py exam     once; refuses to run again
"""
from __future__ import annotations

import os
os.environ.setdefault("OMP_NUM_THREADS", "1")

import hashlib
import json
import sys
from concurrent.futures import ProcessPoolExecutor
from datetime import datetime
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
sys.path.insert(0, str(Path(__file__).resolve().parent))

import v33                                          # noqa: E402  (brings both sittings: NA afternoon, NB evening)
from hli3 import v31 as V                           # noqa: E402
import v32 as V2                                    # noqa: E402
import decide                                       # noqa: E402

ARMS = {a: [f"v{r}{a}_{i}" for r in (11, 12) for i in range(1, 9)] for a in ("b0h", "g1")}
ROOT = Path(__file__).resolve().parents[2]
FILES = {"pieces": ROOT / "_Local/LR2_HLI_Bench2/Data/Profiles/look_fragments.bin", "g1": ROOT / "Logs/LR2_HLI_SelfImprove/v12g1_8_profile.json",
         "b0h": ROOT / "Logs/LR2_HLI_SelfImprove/v12b0h_8_profile.json"}
OUT = Path(__file__).resolve().parents[2] / "Docs" / "Research" / "HLI_v3" / "held_exam.json"


def player(nb, held):
    ms = nb.matches(held=held)
    w = nb.windows(ms)
    if set(w["match"]) != {m.key for m in ms}:
        raise SystemExit(f"{nb.NAME} held={held}: {len(ms)} matches listed, read {sorted(set(w['match']))}")
    print(f"{nb.NAME} held={held}: {len(ms)} matches read", flush=True)
    w = w[w["mk18"] >= nb.MK18]
    return nb.no_gun(w).assign(match=lambda d: nb.NAME + "_" + d["match"].astype(str))


def _folds(groups, k, rng):
    """Groups to k folds, the largest first, each to the smallest fold so far."""
    n = {g: int((groups == g).sum()) for g in dict.fromkeys(groups)}
    size, out = np.zeros(k), {}
    for g in sorted(n, key=lambda g: (-n[g], g)):
        f = int(np.argmin(size + rng.random(k) * 1e-6))
        out[g], size[f] = f, size[f] + n[g]
    return np.array([out[g] for g in groups])


def auc(Xa, Xb, ga, gb, seed):
    """As c2st_auc (same LightGBM settings, folds by group), with both sides in every fold. Side a is 0, side b is 1."""
    import lightgbm as lgb
    from sklearn.metrics import roc_auc_score
    ga, gb = np.asarray(ga, dtype=object), np.asarray(gb, dtype=object)
    k, rng = min(5, len(set(ga)), len(set(gb))), np.random.default_rng(seed)
    X, y = np.vstack([Xa.to_numpy(float), Xb.to_numpy(float)]), np.r_[np.zeros(len(Xa)), np.ones(len(Xb))]
    f, p = np.r_[_folds(ga, k, rng), _folds(gb, k, rng)], np.full(len(y), np.nan)
    for i in range(k):
        m = lgb.LGBMClassifier(n_estimators=200, learning_rate=0.05, num_leaves=15, min_child_samples=20, subsample=0.8, subsample_freq=1,
                               colsample_bytree=0.8, reg_lambda=1.0, random_state=seed, verbose=-1, class_weight="balanced", n_jobs=1)
        p[f == i] = m.fit(X[f != i], y[f != i]).predict_proba(X[f == i])[:, 1]
    if k < 2 or not np.isfinite(p).all():
        raise RuntimeError("a window without a prediction")
    return float(roc_auc_score(y, p))


def _auc(j):
    """AUC of one bench against one side of the player, with n[map] windows of the player per map."""
    side, tag, Wh, Wc, n = j
    cols = [c for c in Wh.columns if c not in ("source", "match", "actor_id", "group", "scene")]
    rng, out = np.random.default_rng(7), []
    for k in range(V.DRAWS):
        h, b = V._draw(Wh, n, rng), V._draw(Wc, {s: V.N_BOT_MAP for s in n}, rng)
        out.append(auc(h[cols], b[cols], h["match"], b["match"] + "_" + b["actor_id"].astype(str), k))
    return side, tag, float(np.mean(out))


def run(held, used, dry):
    maps = sorted(set(held["scene"]) & set(used["scene"]))
    n = {s: int(min((held["scene"] == s).sum(), (used["scene"] == s).sum(), V.N_HUM_MAP)) for s in maps}
    print("windows of the player per map and side:", n, "| matches held", held["match"].nunique(), "used", used["match"].nunique(), flush=True)
    sides = {"held": held[held["scene"].isin(maps)].reset_index(drop=True), "used": used[used["scene"].isin(maps)].reset_index(drop=True)}
    jobs = []
    for tags in ARMS.values():
        for t in tags:
            w = V2.bench(t)[1]
            w = w[w["scene"].isin(maps)].reset_index(drop=True)
            if w["scene"].nunique() != len(maps):
                raise SystemExit(f"{t} lacks a map")
            jobs += [(s, t, x, w, n) for s, x in sides.items()]
    with ProcessPoolExecutor(8) as ex:
        got = {(s, t): a for s, t, a in ex.map(_auc, jobs)}
    res = {"written": datetime.now().isoformat(timespec="minutes"), "dry": dry, "windows_per_map": n,
           "md5": {k: hashlib.md5(f.read_bytes()).hexdigest() for k, f in FILES.items()}}
    for s in sides:
        a = {arm: [round(got[s, t], 4) for t in tags] for arm, tags in ARMS.items()}
        res[s] = {"b0h": a["b0h"], "g1": a["g1"], "b0h_mean": round(float(np.mean(a["b0h"])), 4), "g1_mean": round(float(np.mean(a["g1"])), 4),
                  "gain": round(float(np.mean(a["b0h"]) - np.mean(a["g1"])), 4), "p": round(decide.permutation_p(a["b0h"], a["g1"]), 4)}
        print(s, {k: v for k, v in res[s].items() if k not in ARMS}, flush=True)
    cols = [c for c in held.columns if c not in ("source", "match", "actor_id", "group", "scene")]
    rng, me = np.random.default_rng(7), []
    for k in range(V.DRAWS):
        h, u = V._draw(sides["held"], n, rng), V._draw(sides["used"], n, rng)
        me.append(auc(h[cols], u[cols], h["match"], u["match"], k))
    res["player_held_against_used"] = round(float(np.mean(me)), 4)
    h, u = res["held"], res["used"]
    res["pass"] = bool(h["gain"] > 0 and h["p"] < 0.05 and h["gain"] >= 0.5 * u["gain"])
    print("player held against used", res["player_held_against_used"], "| PASS" if res["pass"] else "| NOT PASSED", flush=True)
    return res


if __name__ == "__main__":
    import pandas as pd
    NA, NB = v33.NA, v33.NB
    step = sys.argv[1] if len(sys.argv) > 1 else ""
    if step == "dry":
        run(player(NB, False), player(NA, False), True)
    elif step == "exam":
        if OUT.exists():
            raise SystemExit("the exam was run already: " + str(OUT))
        both = lambda held: pd.concat([player(NA, held), player(NB, held)], ignore_index=True)
        OUT.write_text(json.dumps(run(both(True), both(False), False), indent=1) + "\n", encoding="utf-8", newline="\n")
    else:
        print(__doc__)
