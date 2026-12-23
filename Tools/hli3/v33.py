"""HLI v3.3: v3.2 with the player's second sitting of 2026-12-22 (evening, 12 matches) as the newest one. v3, v3.1 and v3.2 stay as they are.

What differs from v3.2 (user 12-22: "while evaluating hli, more priority to latest match"):
  R1  segments: the evening sitting has weight 2, the afternoon sitting (weight 2 in v3.2) now 1, the older ones as before.
  R2  detector: on every map half of the weight of the player's side belongs to the evening sitting, half to everything older.
  R3  the control (the player against himself) is built the same way.
Matches come in by the same rule as in the afternoon: accept_match.py decides by cause, never by score, and the second accepted match on
each map is held out. The held out matches of both sittings are read by no step of this file.

    py -3 Tools/hli3/v33.py take                    which matches count -> sitting_2026-12-22b.json (no score)
    py -3 Tools/hli3/v33.py session                 player and bots of the evening's matches on v3.2: what the player really met
    py -3 Tools/hli3/v33.py make                    the calibration of v3.3, once
    py -3 Tools/hli3/v33.py bench <tag> [<tag>..]   v3.2 and v3.3 of benches
    py -3 Tools/hli3/v33.py arms <a>=<t1>+<t2>..    mean of every arm on both
"""
from __future__ import annotations

import os
os.environ.setdefault("OMP_NUM_THREADS", "2")

import importlib.util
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
import v32 as V2  # noqa: E402

_spec = importlib.util.spec_from_file_location("new_sitting_b", Path(__file__).with_name("new_sitting.py"))
NB = importlib.util.module_from_spec(_spec)         # the same steps for the evening, with its own names and files
_spec.loader.exec_module(NB)
NB.NAME, NB.FROM, NB.UNTIL = "s1222b", "2026-12-23T00:30:00", "2026-12-23T06:00:00"
NB.LIST = D.ROOT / "Docs" / "Research" / "HLI_v3" / "sitting_2026-12-22b.json"
NB.OUT = D.ROOT / "Logs" / "HLI3_sitting_1222b"
NA = V2.NS                                          # the afternoon
FILE = D.CACHE / "calibration33.pkl"
WEIGHTS = {NA.NAME: 1.0, NB.NAME: 2.0}
ORDER = ["3hjH", "2aiA", "nda4", NA.NAME, NB.NAME]


def _sittings():
    return {**V.SITTINGS, **{n: n for n in WEIGHTS}}


def session():
    """Every kind of player in the evening's matches that are not held out, on the frozen v3.2."""
    ms = NB.matches()
    cal = V2.calibration()
    G = NB._each(ms, V.extract_match)
    W = NB.windows(ms) if hasattr(NB, "windows") else pd.DataFrame()
    s = V.segment_scores(cal, G)["HLI_seg_nogate"]
    print("segments on v3.2 (100 = like the player):")
    print(s.groupby([G["group"], G["match"]]).mean().round(1).unstack(0).to_string())
    print(s.groupby(G["group"]).agg(["mean", "std", "count"]).round(1).to_string())
    w = W[W["mk18"] >= NB.MK18]
    d = V2.detector(cal["Wh"], w)
    print("the player's own new windows against the v3.2 reference: AUC", round(d["auc"], 3), "of", len(w), "windows; himself in v3.2", round(cal["auc_ref"], 3))
    return G


def bots():
    """The detector on the bots of the evening, map by map as far as there are matches."""
    cal = V2.calibration()
    for m in NB.matches():
        try:
            df, W = V.load_bench([m])
        except Exception as ex:
            print(m.key, type(ex).__name__, ex)
            continue
        for g in sorted(set(W["group"]) - {"Human"}):
            r = V2.score_group(cal, df[df["group"] == g], W[W["group"] == g])
            print(m.folder if hasattr(m, "folder") else m.key, m.scene, g, r, flush=True)


def make():
    src = {NA.NAME: NA.matches(), NB.NAME: NB.matches()}
    H0, W0 = V.human_data()
    Hs, Ws = [H0], [W0]
    for n, ms in src.items():
        Hs.append(NB.human(NB._each(ms, V.extract_match)))
        w = NB.windows(ms)
        Ws.append(NB.no_gun(w[w["mk18"] >= NB.MK18]))
    H, W = pd.concat(Hs, ignore_index=True), pd.concat(Ws, ignore_index=True)
    was = V.NEW_GUN, V.SITTINGS, D.NEW_GUNPLAY
    names = [x for n in src for x in (n, n + "_othergun")]
    kept = {n: D.HUMAN_SESSIONS.get(n) for n in names}
    V.NEW_GUN, V.SITTINGS, D.NEW_GUNPLAY = tuple({*V.NEW_GUN, *src}), _sittings(), tuple({*D.NEW_GUNPLAY, *src})
    for n in names:
        D.HUMAN_SESSIONS[n] = {**(kept[n] or {}), "weight": WEIGHTS[n.replace("_othergun", "")]}
    try:
        c = V.fit(H, W)
        c["loo"] = S.human_loo(c["H"], c["fc"], 1.0, nested=True)
    finally:
        V.NEW_GUN, V.SITTINGS, D.NEW_GUNPLAY = was
        for n in names:
            D.HUMAN_SESSIONS.pop(n, None) if kept[n] is None else D.HUMAN_SESSIONS.__setitem__(n, kept[n])
    P = NB.windows([m for s in V.HUMAN for m in D.discover_human(s)] + src[NA.NAME] + src[NB.NAME])
    P = P[P["mk18"] >= NB.MK18].reset_index(drop=True)
    sit = P["source"].map(_sittings())
    Q = P.assign(source=sit)
    jobs = []
    for s in ORDER:
        rest = [x for x in ORDER if x != s and (sit == x).sum() >= 20]
        if (sit == s).sum() >= 20 and rest:
            jobs += [(s, Q[sit != s].reset_index(drop=True), Q[sit == s].reset_index(drop=True), rest[-1], V.DRAWS, seed) for seed in (0, 1, 2)]
    with ProcessPoolExecutor(6) as ex:
        res = list(ex.map(V2._control_job, jobs))
    ctl = {s: float(np.mean([a for n, a in res if n == s])) for s in dict.fromkeys(j[0] for j in jobs)}
    c.update(Wh=P, control=ctl, auc_ref=max(0.5, float(np.mean(list(ctl.values())))), version="v3.3")
    pickle.dump(c, open(FILE, "wb"))
    v = c["loo"].groupby("source")["HLI_seg_nogate"].mean().round(1).to_dict()
    print("windows of the MK18:", P.groupby(["source", "scene"]).size().unstack(fill_value=0).to_string())
    print("each match without itself:", v)
    print("one sitting against the others:", {k: round(x, 3) for k, x in ctl.items()}, "mean", round(c["auc_ref"], 3))


def score(cal, G, Wg, newest):
    seg = V.segment_scores(cal, G)["HLI_seg_nogate"].to_numpy(float)
    det = V2.detector(cal["Wh"], Wg, newest=newest)
    return {"hli": round(S.group_hli(seg, V.c_of(det["auc"], cal["auc_ref"])), 2), "seg": round(float(seg.mean()), 1), "auc": round(det["auc"], 3)}


def _job(t):
    g, w = V2.bench(t)
    return t, score(V2.calibration(), g, w, NA.NAME), score(pickle.load(open(FILE, "rb")), g, w, NB.NAME)


def bench(tags):
    out = {}
    with ProcessPoolExecutor(min(6, max(1, len(tags)))) as ex:
        for t, a, b in ex.map(_job, tags):
            out[t] = (a["hli"], b["hli"], b["auc"])
            print(f"{t:10s} v3.2 {a['hli']:6.2f} (AUC {a['auc']})   v3.3 {b['hli']:6.2f} (segments {b['seg']}, AUC {b['auc']})", flush=True)
    return out


def arms(args):
    A = {a.split("=")[0]: a.split("=")[1].split("+") for a in args}
    r = bench([t for v in A.values() for t in v])
    for a, tags in A.items():
        x = np.array([r[t] for t in tags if t in r])
        print(f"{a:8s} n {len(x)}  v3.2 {x[:, 0].mean():6.2f}  v3.3 {x[:, 1].mean():6.2f} +- {x[:, 1].std(ddof=1) if len(x) > 1 else float('nan'):.2f}  AUC {x[:, 2].mean():.3f}")


if __name__ == "__main__":
    step, rest = sys.argv[1], sys.argv[2:]
    {"take": lambda: NB.cmd_take(None), "session": session, "bots": bots, "make": make, "bench": lambda: bench(rest), "arms": lambda: arms(rest)}[step]()
