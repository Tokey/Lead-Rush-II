#!/usr/bin/env python3
"""B354: knocks in a `-lr2PairParts bump` run.  py -3 Tools/anim/bump_report.py bump.tsv
One line for each walker and case; fails (exit 1) on: a knock too many or missing, footsteps or noise while he stands pressed,
a sprint that knocks no harder than a walk, the own view turned more than 1.5 degrees, the torso not back after 0.8 s, and aimed
rounds that leave the look further after a knock than in the open."""
import csv, sys
import numpy as np

STEP = 1 / 60
NONE = ("open_stop", "stop_short", "open_aim")     # cases without anything to run into


def read(p):
    cases = {}
    for r in csv.DictReader(open(p, encoding="utf8"), delimiter="\t"):
        cases.setdefault((r["who"], r["case"]), []).append(r)
    return {k: {c: np.array([float(x[c]) for x in v]) for c in v[0] if c not in ("who", "case")} for k, v in cases.items()}


data = read(sys.argv[1])
fails, peaks = [], {}
print(f"{'':22s} {'knocks':>6s} {'m/s in':>6s} {'side':>4s} {'torso':>6s} {'view':>6s} {'rest':>6s} {'steps':>5s} {'noise':>5s} {'rounds':>6s} {'off deg':>7s}")
for (who, case), d in data.items():
    name = f"{who} {case}"
    n = int(d["count"].max())
    torso = np.linalg.norm(np.stack([d["tx"], d["ty"], d["tz"]], 1), axis=1)
    view = np.linalg.norm(np.stack([d["viewx"], d["viewy"], d["viewz"]], 1), axis=1)
    quiet = d["rounds"] == 0                                    # the shots move the view on their own
    at = int(np.argmax(d["count"] > 0)) if n else -1
    rest = steps = noise = 0.0
    if n:
        late = np.arange(len(torso))[(np.arange(len(torso)) >= at + round(0.8 / STEP)) & quiet]
        rest = torso[late].max() if len(late) else float("nan")
        after = at + round(0.2 / STEP)
        still = (np.arange(1, len(torso)) > after) & (d["speed"][1:] < 0.3)
        steps = np.diff(d["steps"])[still].sum()
        noise = np.diff(d["noise"])[still].sum()
    peaks[(who, case)] = torso.max()
    seen = view[quiet].max() if quiet.any() else 0.0
    print(f"{name:22s} {n:6d} {d['vn'][-1] if n else 0:6.2f} {int(d['side'][-1]) if n else 0:4d} {torso.max():6.2f} {seen:6.2f} {rest:6.2f} {steps:5.0f} {noise:5.0f} {d['rounds'].max():6.0f} {d['off'].max():7.3f}")
    want = 0 if case in NONE else 1
    if n != want: fails.append(f"{name}: {n} knocks, {want} wanted")
    if n and steps: fails.append(f"{name}: {steps:.0f} footsteps while standing against it")
    if n and noise: fails.append(f"{name}: {noise:.0f} noises while standing against it")
    if who == "own" and seen > 1.5: fails.append(f"{name}: own view turned {seen:.2f} deg")
    if n and rest > 0.1: fails.append(f"{name}: torso still {rest:.2f} deg off 0.8 s after")
    if case.endswith("_aim") and not d["rounds"].max(): fails.append(f"{name}: no round fired")
for who in ("own", "other"):
    for thing in ("wall", "crate", "soldier"):
        walk, run = peaks.get((who, "walk_" + thing)), peaks.get((who, "sprint_" + thing))
        if walk is not None and run is not None and not run > walk:
            fails.append(f"{who} {thing}: the sprint knocks {run:.2f} deg, the walk {walk:.2f}")
    a, b = data.get((who, "open_aim")), data.get((who, "crate_aim"))
    if a is not None and b is not None and b["off"].max() > a["off"].max() + 0.05:
        fails.append(f"{who}: aimed rounds {b['off'].max():.3f} deg off after a knock, {a['off'].max():.3f} in the open")
print("\n".join("FAIL " + f for f in fails) if fails else "PASS")
sys.exit(1 if fails else 0)
