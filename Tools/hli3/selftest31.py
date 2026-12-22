"""Small self test of the new parts of HLI v3.1. `py -3 Tools/hli3/selftest31.py` (made-up data, no game files needed);
add `--data` for the decision rule on the cached benches of the shipped profile (needs v31_scores.json)."""
from __future__ import annotations

import json
import sys
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from hli3 import decide as DE, v31 as V  # noqa: E402

FAILED = []


def check(name, ok, got=""):
    print(("ok    " if ok else "FAIL  ") + name + (f"  ({got})" if got != "" else ""))
    if not ok:
        FAILED.append(name)


def main():
    check("120 s bench map is one segment", V.segments(120.01) == [(0.0, 120.0)])
    check("300 s match is two segments of 120 s", V.segments(300.0) == [(0.0, 120.0), (120.0, 240.0)])

    t = np.arange(10) * 0.1
    r = V.release_times(t, np.array([1, 1, 1, 1, 1, 1, 0, 0, 0, 0]), np.array([2, 1, 0, 0, 0, 0, 0, 30, 30, 30]),
                        np.ones(10))
    check("trigger release 0.4 s after the run-out", len(r) == 1 and abs(r[0][1] - 0.4) < 1e-9, r)

    x = np.array([-1, -1, 1, 1, 0, -1, -1, 0, 0, 1], float)
    s = V.strafe_changes(np.arange(10) * 0.02, x, np.ones(10, int))
    check("strafe changes: one with no rest, two with rest", [n for _, n in s] == [True, False, False], s)

    d = np.full(1000, 0.0042)
    g = V.on_count_grid(d)
    check("count grid keeps the motion and rests between counts", abs(g.sum() * V.GRID_DEG - d.sum()) <= V.GRID_DEG + 1e-9
          and 0.85 < np.mean(g == 0) < 0.95, round(float(np.mean(g == 0)), 3))

    t = np.arange(400) * 0.01
    h = V.hand_windows(t, np.where(t < 2.0, 0.1, 0.0), np.zeros(400), np.zeros(400, bool))
    check("still hand: half of the 50 ms windows", len(h) == 80 and abs(np.mean([v for _, v in h]) - 0.5) < 0.02)

    Z = pd.DataFrame({"z_E_tremor": [9.0, 0.0], "z_D_fitts_a": [9.0, 9.0], "z_D_pv50": [0.0, 3.5]})
    g = V.bounded_gate(Z)
    check("gate: one measure at most 1, floor 0.8, fitted coefficients do not count",
          np.allclose(g, [0.8, np.exp(-0.125)]), [round(float(v), 4) for v in g])

    check("detector term has no floor and no bonus", V.c_of(1.0, 0.7) == 0.0 and V.c_of(0.5, 0.7) == 1.0
          and abs(V.c_of(0.85, 0.7) - 0.5) < 1e-9)

    check("rule: 7 benches decide nothing", DE.screen([80] * 7, [90] * 7)["verdict"] == "too few")
    check("rule: one good set is not enough", DE.decide([80] * 8, [90] * 8).startswith("run B again"))
    check("rule: good twice ships", DE.decide([80] * 8, [90] * 8, [80] * 8, [90] * 8).startswith("ship B"))
    rng = np.random.default_rng(1)
    wins = sum(DE.decide(*(rng.normal(80, 4, 8) for _ in range(4))).startswith("ship") for _ in range(200))
    check("rule: two equal arms, made-up noise, 200 tries", wins <= 2, f"{wins} wrong wins")

    if "--data" in sys.argv:
        d = json.loads(V.SCORES_JSON.read_text(encoding="utf-8"))["benches"]
        base = np.array([d[t]["v31"]["hli31"] for t in V.SHIPPED_RUNS])
        rng = np.random.default_rng(2)
        first = ship = 0
        for _ in range(20):
            arms = [rng.choice(base, 8, replace=True) for _ in range(4)]
            first += DE.screen(arms[0], arms[1])["verdict"] == "B higher"
            ship += DE.decide(*arms).startswith("ship")
        check("rule: shipped profile against itself (8 cached runs redrawn), 20 tries", ship == 0,
              f"{ship} wins, {first} would have passed one set alone")

    print("FAILED: " + ", ".join(FAILED) if FAILED else "all passed")
    sys.exit(1 if FAILED else 0)


if __name__ == "__main__":
    main()
