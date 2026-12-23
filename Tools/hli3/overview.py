"""The numbers of the overview on the HLI page: where the fitted bot stands on the newest ruler (HLI v3.3), beside the RESEARCH bots, the
DUMB bots and the player. Written once per round, so that the overview cannot fall behind the rounds.

    py -3 Tools/hli3/overview.py            score the benches of all stored rounds that are not in the file yet -> overview.json
    py -3 Tools/hli3/overview.py --again    score everything again (after a new calibration)

Reads the stored rounds (rounds/*.json) and the bench logs. No match of the player is scored here: the player's own level comes from the
calibration, and the ratings are the ones of the matches that are not held out.
"""
from __future__ import annotations

import os
os.environ.setdefault("OMP_NUM_THREADS", "2")

import json
import pickle
import sys
from concurrent.futures import ProcessPoolExecutor
from datetime import datetime
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
sys.path.insert(0, str(Path(__file__).resolve().parent))

import rounds  # noqa: E402

OUT = rounds.DIR.parent / "overview.json"
SHIPPED = "g1"                                      # the arm in the research build of the owner since 12-23: Data/Profiles/human_behavior_fit_pieces.json + look_fragments.bin
PUBLIC = "b0h"                                      # the arm in the public edition: Data/Profiles/human_behavior_fit.json
DUMB = ["dumb3"]                                    # the bench of the DUMB settings that are in the game
FORMS = {"c2k": 2}                                  # arms whose benches come from more than one form of the profile
OMEGA = 0.15                                        # weight of the detector in the score
# How human the bots felt to the player, 0 to 100, one number per match. The labels of these matches did not name the kind of bot.
# Left out: the matches that are held out for the last test, a rating that was never moved from its start value, and the LLM matches
# (their label names them). Source: Ratings_8_Tokey_iKCo.csv, evening of 2026-12-22.
RATINGS = {"fit": [100, 95], "pro": [100], "research": [99], "dumb": [0]}


def _cal():
    import v33
    return pickle.load(open(v33.FILE, "rb"))


def _job(j):
    import v32
    import v33
    tag, group = j
    g, w = v32.bench(tag, group)
    return j, (v33.score(_cal(), g, w, v33.NB.NAME) if len(g) else None)


def _mean(rows):
    x = np.array([r["hli"] for r in rows], float)
    return {"n": len(x), "hli": round(float(x.mean()), 1), "sd": round(float(x.std(ddof=1)), 1) if len(x) > 1 else None,
            "lo": round(float(x.min()), 1), "hi": round(float(x.max()), 1),
            "seg": round(float(np.mean([r["seg"] for r in rows])), 1), "auc": round(float(np.mean([r["auc"] for r in rows])), 3)}


def main():
    old = json.loads(OUT.read_text(encoding="utf-8")) if OUT.exists() and "--again" not in sys.argv else {}
    cal, R = _cal(), rounds.stored()
    arms = {}
    for r in R:                                     # one profile can play in several rounds: its benches are pooled
        for a in r["arms"]:
            x = arms.setdefault(a["arm"], {"arm": a["arm"], "what": a["what"], "tags": [], "round": r["name"]})
            x["tags"] += [t for t in a["benches"] if t not in x["tags"]]
            x["round"] = r["name"]
    have = old.get("benches", {}) if old.get("calibration") == cal["version"] else {}
    jobs = [(t, "HumanFitted") for a in arms.values() for t in a["tags"]]
    jobs += [(t, "HumanLike") for t in arms[SHIPPED]["tags"]] + [(t, "DumbRobotic") for t in DUMB]
    new = [j for j in jobs if f"{j[0]}/{j[1]}" not in have]
    with ProcessPoolExecutor(3) as ex:
        for (t, g), s in ex.map(_job, new):
            have[f"{t}/{g}"] = s
            print(t, g, s, flush=True)
    pool = lambda tags, g: _mean([have[f"{t}/{g}"] for t in tags if have.get(f"{t}/{g}")])
    seg = float(cal["loo"]["HLI_seg_nogate"].mean())
    ship = pool(arms[SHIPPED]["tags"], "HumanFitted")
    top = 100 * (ship["seg"] / 100) ** (1 - OMEGA)  # the score if the detector had to guess
    own = lambda a: [have[f"{t}/HumanFitted"]["hli"] for t in a["tags"]]
    rival = max((a for a in arms.values() if a["arm"] != SHIPPED and len(a["tags"]) >= 4), key=lambda a: np.mean(own(a)))
    from scipy.stats import mannwhitneyu
    p = float(mannwhitneyu(own(arms[SHIPPED]), own(rival), alternative="two-sided", method="exact").pvalue)
    before = pool(arms["b0"]["tags"], "HumanFitted")
    it = [json.loads((rounds.DIR.parent / "iterations" / f"{t}.json").read_text(encoding="utf-8"))["groups"]["HumanFitted"] for t in arms[SHIPPED]["tags"]]
    versions = {"v3": round(float(np.mean([g["hli"] for g in it])), 1), "v31": round(float(np.mean([g["v31"]["hli31"] for g in it])), 1),
                "v32": round(float(np.mean([g["v32"]["hli32"] for g in it])), 1), "v33": ship["hli"]}
    # the detector AUC that a score of 90 needs with the segments of the shipped bot
    need = 1 - (1 - cal["auc_ref"]) * (0.90 / (ship["seg"] / 100) ** (1 - OMEGA)) ** (1 / OMEGA)
    ex = json.loads((rounds.DIR.parent / "held_exam.json").read_text(encoding="utf-8"))
    out = {
        "written": datetime.now().isoformat(timespec="minutes"), "calibration": cal["version"], "target": 90,
        "player": {"seg": round(seg, 1), "hli": round(100 * (seg / 100) ** (1 - OMEGA), 1), "auc": round(cal["auc_ref"], 2), "segments": int(len(cal["loo"]))},
        "shipped": {"arm": SHIPPED, "tags": arms[SHIPPED]["tags"], "scores": [have[f"{t}/HumanFitted"]["hli"] for t in arms[SHIPPED]["tags"]], **ship},
        "public": {"arm": PUBLIC, **pool(arms[PUBLIC]["tags"], "HumanFitted")}, "exam": {k: {a: round(ex[k][f"{a}_mean"], 2) for a in ("b0h", "g1")} for k in ("held", "used")},
        "need_auc": round(need, 2), "gap": round(90 - ship["hli"], 1), "detector_costs": round(top - ship["hli"]), "versions": versions,
        "before": before, "rival": {"arm": rival["arm"], **pool(rival["tags"], "HumanFitted"), "p": round(p, 2)}, "others": len(arms) - 1 + sum(n - 1 for a, n in FORMS.items() if a in arms),
        "single_top": round(max(own(a)[0] for a in arms.values() if len(a["tags"]) == 1), 1),
        "research": pool(arms[SHIPPED]["tags"], "HumanLike"), "dumb": pool(DUMB, "DumbRobotic"),
        "rounds": len(R), "round": R[-1]["name"], "round_time": R[-1]["time"], "benches_of_rounds": sum(len(a["tags"]) for a in arms.values()),
        "arms": [{k: v for k, v in {**a, **pool(a["tags"], "HumanFitted")}.items() if k != "tags"} for a in arms.values()],
        "ratings": {k: " and ".join(map(str, v)) for k, v in RATINGS.items()}, "benches": have,
    }
    OUT.write_text(json.dumps(out, indent=1, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
    print({k: out[k] for k in ("player", "shipped", "need_auc", "gap", "detector_costs", "versions", "before", "rival", "others", "research", "dumb", "rounds", "benches_of_rounds")})


if __name__ == "__main__":
    main()
