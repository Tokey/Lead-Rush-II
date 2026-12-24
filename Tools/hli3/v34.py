"""HLI v3.4: v3.3 with the player's next sitting (from 2026-12-24) as the newest one. v3, v3.1, v3.2 and v3.3 stay as they are.

What differs from v3.3 (the same rules, one sitting later):
  R1  segments: the new sitting has weight 2, the evening of 12-22 (weight 2 in v3.3) now 1, the others as before.
  R2  detector: on every map half of the weight of the player's side belongs to the new sitting, half to everything older.
  R3  the control (the player against himself) is built the same way, with the new sitting in the order.
A match of the new sitting is a match of an EXPERIMENTS session, free for all, with a clock of 360 s. Skirmishes, the warm-up and other
queues do not come in. accept_match.py --plan1224 decides by cause, never by score, and the second accepted match on each map is held
out. The held out matches of all sittings are read by no step of this file. Plan: Docs/Research/HLI_v3/NEW_SITTING_PLAN_2026-12-24.md

    py -3 Tools/hli3/v34.py readiness               what is there so far: accepted matches per map and how many are missing (no score)
    py -3 Tools/hli3/v34.py take                    which matches count -> sitting_2026-12-24.json (no score)
    py -3 Tools/hli3/v34.py session                 player and bots of the new matches on v3.3: what the player really met
    py -3 Tools/hli3/v34.py bots                    the v3.3 detector on the bots of the new matches, map by map
    py -3 Tools/hli3/v34.py make                    the calibration of v3.4, once
    py -3 Tools/hli3/v34.py bench <tag> [<tag>..]   v3.3 and v3.4 of benches
    py -3 Tools/hli3/v34.py arms <a>=<t1>+<t2>..    mean of every arm on both

--standin   a test without a new sitting: the evening of 12-22 (its matches and its plan) takes the place of the new one. The reference
            built this way is v3.3 again, so the new column must show the v3.3 numbers and the old column v3.2. Separate files.
"""
from __future__ import annotations

import os
os.environ.setdefault("OMP_NUM_THREADS", "2")

import contextlib
import importlib.util
import io
import json
import pickle
import shutil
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
import v33 as V3  # noqa: E402

STANDIN = "--standin" in sys.argv
PROCESSES = 4
SECONDS = 360.0                                     # clock of a match of the new sitting
MAPS = ("LR2_Saltworks", "LR2_Deadsector", "LR2_Foundry", "LR2_TestRange")
LEAST, GOOD = 2, 3                                  # accepted matches a map: 8 in all, 12 in all

NA = V3.NA                                          # the afternoon of 12-22 (v32's module: nothing is changed on it)
NE = V3.NB                                          # the evening of 12-22 (v33's copy: nothing is changed on it)
_spec = importlib.util.spec_from_file_location("new_sitting_c", Path(__file__).with_name("new_sitting.py"))
NC = importlib.util.module_from_spec(_spec)         # the same steps for the new sitting, with its own names and files
_spec.loader.exec_module(NC)
if STANDIN:
    NC.NAME, NC.FROM, NC.UNTIL, NC.LIST = NE.NAME, NE.FROM, NE.UNTIL, NE.LIST
    NC.OUT = D.ROOT / "Logs" / "HLI3_sitting_1224" / "standin"
    FILE = D.CACHE / "calibration34_standin.pkl"
    OLDER, PREV, VERSION = [NA], "v3.2", "v3.4 stand-in"
else:
    NC.NAME, NC.FROM, NC.UNTIL = "s1224", "2026-12-24T05:00:00", "2026-12-31T00:00:00"
    NC.LIST = D.ROOT / "Docs" / "Research" / "HLI_v3" / "sitting_2026-12-24.json"
    NC.OUT = D.ROOT / "Logs" / "HLI3_sitting_1224"
    NC.PLAN, NC.PLAN_DOC = "1224", "NEW_SITTING_PLAN_2026-12-24.md"
    FILE = D.CACHE / "calibration34.pkl"
    OLDER, PREV, VERSION = [NA, NE], "v3.3", "v3.4"
SITTINGS = [*OLDER, NC]                             # the sittings after 12-10, by date of recording
WEIGHTS = {**{m.NAME: 1.0 for m in OLDER}, NC.NAME: 2.0}
ORDER = ["3hjH", "2aiA", "nda4", *[m.NAME for m in SITTINGS]]
_all_folders = NC._folders


def _fits(folder: Path, meta: dict) -> bool:
    """A match of the new queue by what it is: an EXPERIMENTS session, free for all, 360 s. Everything else is the plan check's work."""
    limit = (meta.get("rules") or {}).get("timeLimitSeconds")
    return (folder.parent.parent.name == "Experiments" and meta.get("mode") == "FreeForAll"
            and limit is not None and abs(float(limit) - SECONDS) <= 1)


def _new_folders():
    for started, folder, meta in _all_folders():
        if _fits(folder, meta):
            yield started, folder, meta
        else:
            print(f"  not of the queue: {folder.parent.parent.name}/{folder.parent.name}/{folder.name} (mode {meta.get('mode')}, "
                  f"clock {(meta.get('rules') or {}).get('timeLimitSeconds')} s)")


if not STANDIN:
    NC._folders = _new_folders


def _take_into(path: Path) -> list:
    """new_sitting's take, written to path. A checker that died is not an answer (new_sitting alone would accept it)."""
    real = NC.LIST
    NC.LIST = path
    try:
        NC.cmd_take(None)
        rows = json.loads(path.read_text(encoding="utf-8"))["matches"]
    finally:
        NC.LIST = real
    dead = [r["folder"] for r in rows if any(str(x).startswith("the checker gave no answer") for x in r["fail"])]
    if dead:
        path.unlink()
        raise SystemExit(f"accept_match.py gave no answer for {dead}: repair it and run again; no list was kept")
    return rows


def take():
    NC.OUT.mkdir(parents=True, exist_ok=True)
    path = NC.OUT / "sitting_standin.json" if STANDIN else NC.LIST
    was = path.read_text(encoding="utf-8") if path.exists() else None
    try:
        _take_into(path)
    except SystemExit:
        if was is not None:
            path.write_text(was, encoding="utf-8", newline="\n")
        raise
    print("list:", path)


def readiness():
    """Reads Meta files and the answers of the plan check. Computes no score and leaves the list file as it is."""
    NC.OUT.mkdir(parents=True, exist_ok=True)
    tmp = NC.OUT / "readiness_list.json"
    tmp.unlink(missing_ok=True)
    if NC.LIST.exists():
        shutil.copyfile(NC.LIST, tmp)               # keeps what a person refused or admitted
    said = io.StringIO()
    with contextlib.redirect_stdout(said):
        rows = _take_into(tmp)
    tmp.unlink()
    print(said.getvalue().rsplit("\n", 2)[0])
    print(f"\n{'map':16s}{'accepted':>9s}{'rejected':>9s}{'held out':>9s}{'to 8':>6s}{'to 12':>6s}")
    total = [0, 0]
    for s in MAPS:
        ok = sum(r["map"] == s and r["accepted"] for r in rows)
        no = sum(r["map"] == s and not r["accepted"] for r in rows)
        held = sum(r["map"] == s and r["held_out"] for r in rows)
        need = max(0, LEAST - ok), max(0, GOOD - ok)
        total = [total[0] + need[0], total[1] + need[1]]
        print(f"{s:16s}{ok:9d}{no:9d}{held:9d}{need[0]:6d}{need[1]:6d}")
    print(f"accepted {sum(r['accepted'] for r in rows)}; missing {total[0]} for the least of 8 (2 a map), {total[1]} for the good amount of 12 (3 a map)")


def _previous():
    """The reference before the new sitting and its newest sitting."""
    if STANDIN:
        return V2.calibration(), NA.NAME
    if not V3.FILE.exists():
        raise SystemExit("v3.3 is missing: run 'v33.py make' first")
    return pickle.load(open(V3.FILE, "rb")), NE.NAME


def _new():
    if not FILE.exists():
        raise SystemExit(f"run 'v34.py make{' --standin' if STANDIN else ''}' first")
    return pickle.load(open(FILE, "rb"))


def session():
    """Every kind of player in the new matches that are not held out, on the reference before them."""
    ms = NC.matches()
    if not ms:
        raise SystemExit("no accepted match of the new sitting outside the held out ones: see 'readiness', then 'take'")
    cal, newest = _previous()
    G = NC._each(ms, V.extract_match)
    if not len(G):
        raise SystemExit("none of the new matches could be read")
    W = NC.windows(ms)
    s = V.segment_scores(cal, G)["HLI_seg_nogate"]
    print(f"segments on {PREV} (100 = like the player):")
    print(s.groupby([G["group"], G["match"]]).mean().round(1).unstack(0).to_string())
    print(s.groupby(G["group"]).agg(["mean", "std", "count"]).round(1).to_string())
    w = W[W["mk18"] >= NC.MK18] if len(W) else W
    if not len(w):
        print("no window with the MK18 in the new matches: no detector")
        return G
    d = V2.detector(cal["Wh"], w, newest=newest)
    print(f"the player's own new windows against the {PREV} reference: AUC", round(d["auc"], 3), "of", len(w), f"windows; himself in {PREV}", round(cal["auc_ref"], 3))
    return G


def bots():
    """The detector on the bots of the new matches, map by map as far as there are matches."""
    cal, newest = _previous()
    for m in NC.matches():
        try:
            df, W = V.load_bench([m])
        except Exception as ex:
            print(m.key, type(ex).__name__, ex)
            continue
        for g in sorted(set(W["group"]) - {"Human"}):
            r = V3.score(cal, df[df["group"] == g], W[W["group"] == g], newest)
            print(m.key, m.scene, g, r, flush=True)


def _sittings():
    return {**V.SITTINGS, **{m.NAME: m.NAME for m in SITTINGS}}


def make():
    src = {m.NAME: m.matches() for m in SITTINGS}
    if not src[NC.NAME]:
        raise SystemExit("the new sitting has no match to use")
    H0, W0 = V.human_data()
    Hs, Ws = [H0], [W0]
    for n, ms in src.items():
        Hs.append(NC.human(NC._each(ms, V.extract_match)))
        w = NC.windows(ms)
        Ws.append(NC.no_gun(w[w["mk18"] >= NC.MK18]))
    H, W = pd.concat(Hs, ignore_index=True), pd.concat(Ws, ignore_index=True)
    was = V.NEW_GUN, V.SITTINGS, D.NEW_GUNPLAY, V.control
    names = [x for n in src for x in (n, n + "_othergun")]
    kept = {n: D.HUMAN_SESSIONS.get(n) for n in names}
    V.NEW_GUN, V.SITTINGS, D.NEW_GUNPLAY = tuple({*V.NEW_GUN, *src}), _sittings(), tuple({*D.NEW_GUNPLAY, *src})
    V.control = lambda Wh: {}                       # fit's own control would be thrown away: it is built below, on all windows
    for n in names:
        D.HUMAN_SESSIONS[n] = {**(kept[n] or {}), "weight": WEIGHTS[n.replace("_othergun", "")]}
    try:
        c = V.fit(H, W)
        c["loo"] = S.human_loo(c["H"], c["fc"], 1.0, nested=True)
    finally:
        V.NEW_GUN, V.SITTINGS, D.NEW_GUNPLAY, V.control = was
        for n in names:
            D.HUMAN_SESSIONS.pop(n, None) if kept[n] is None else D.HUMAN_SESSIONS.__setitem__(n, kept[n])
    P = NC.windows([m for s in V.HUMAN for m in D.discover_human(s)] + [m for ms in src.values() for m in ms])
    P = P[P["mk18"] >= NC.MK18].reset_index(drop=True)
    sit = P["source"].map(_sittings())
    Q = P.assign(source=sit)
    jobs = []
    for s in ORDER:
        rest = [x for x in ORDER if x != s and (sit == x).sum() >= 20]
        if (sit == s).sum() >= 20 and rest:
            jobs += [(s, Q[sit != s].reset_index(drop=True), Q[sit == s].reset_index(drop=True), rest[-1], V.DRAWS, seed) for seed in (0, 1, 2)]
    with ProcessPoolExecutor(PROCESSES) as ex:
        res = list(ex.map(V2._control_job, jobs))
    ctl = {s: float(np.mean([a for n, a in res if n == s])) for s in dict.fromkeys(j[0] for j in jobs)}
    c.update(Wh=P, control=ctl, auc_ref=max(0.5, float(np.mean(list(ctl.values())))), version=VERSION)
    pickle.dump(c, open(FILE, "wb"))
    v = c["loo"].groupby("source")["HLI_seg_nogate"].mean().round(1).to_dict()
    print("windows of the MK18:", P.groupby(["source", "scene"]).size().unstack(fill_value=0).to_string())
    print("each match without itself:", v)
    print("one sitting against the others:", {k: round(x, 3) for k, x in ctl.items()}, "mean", round(c["auc_ref"], 3))
    print("calibration:", FILE)


def _job(j):
    t, old_newest, new_newest = j
    g, w = V2.bench(t)
    old = V2.calibration() if STANDIN else pickle.load(open(V3.FILE, "rb"))
    return t, V3.score(old, g, w, old_newest), V3.score(pickle.load(open(FILE, "rb")), g, w, new_newest)


def bench(tags):
    newest = _previous()[1]
    _new()
    out = {}
    with ProcessPoolExecutor(min(PROCESSES, max(1, len(tags)))) as ex:
        for t, a, b in ex.map(_job, [(t, newest, NC.NAME) for t in tags]):
            out[t] = (a["hli"], b["hli"], b["auc"])
            print(f"{t:10s} {PREV} {a['hli']:6.2f} (AUC {a['auc']})   {VERSION} {b['hli']:6.2f} (segments {b['seg']}, AUC {b['auc']})", flush=True)
    return out


def arms(args):
    A = {a.split("=")[0]: a.split("=")[1].split("+") for a in args}
    r = bench([t for v in A.values() for t in v])
    first = None                                    # name, mean and squared standard error of the first arm
    for a, tags in A.items():
        x = np.array([r[t] for t in tags if t in r])
        sd = x[:, 1].std(ddof=1) if len(x) > 1 else float("nan")
        line = f"{a:8s} n {len(x)}  {PREV} {x[:, 0].mean():6.2f}  {VERSION} {x[:, 1].mean():6.2f} +- {sd:.2f}  AUC {x[:, 2].mean():.3f}"
        if first is None:
            first = a, x[:, 1].mean(), sd ** 2 / len(x)
        else:
            line += f"  minus {first[0]} {x[:, 1].mean() - first[1]:+.2f}, SE of the difference {np.sqrt(first[2] + sd ** 2 / len(x)):.2f}"
        print(line)


if __name__ == "__main__":
    args = [a for a in sys.argv[1:] if a != "--standin"]
    steps = {"readiness": readiness, "take": take, "session": session, "bots": bots, "make": make,
             "bench": lambda: bench(args[1:]), "arms": lambda: arms(args[1:])}
    if not args or args[0] not in steps or (args[0] in ("bench", "arms") and len(args) < 2):
        print(__doc__)
        sys.exit(2)
    steps[args[0]]()
