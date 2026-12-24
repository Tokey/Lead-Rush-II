#!/usr/bin/env python3
"""B354: one flow. The course of a `-lr2PairParts flow` run.  py -3 Tools/anim/flow_report.py flow.tsv [--skip other]
Every change is taken over 1/60 s, so runs at 60 and 144 frames a second are held to the same limits. Fails (exit 1) on a joint
that turns more than 40 degrees, a pelvis that moves more than 6 cm or an eye more than 5 cm besides the capsule, a gun that turns
more than 10 degrees in view, or a weight that goes from nothing to all in under 3 frames of 60."""
import csv, sys
import numpy as np

JOINTS = "Hips LeftUpperLeg RightUpperLeg LeftLowerLeg RightLowerLeg LeftFoot RightFoot Spine Chest UpperChest".split()
LIMITS = (("joint", 40.0, "deg"), ("pelvis", 6.0, "cm"), ("eye", 5.0, "cm"), ("gun", 10.0, "deg"))
SPAN = 1 / 60


def angle(a, b):
    dot = np.clip(np.abs((a * b).sum(-1)), 0, 1)
    return np.degrees(2 * np.arccos(dot))


rows = list(csv.DictReader(open(sys.argv[1], encoding="utf8"), delimiter="\t"))
skip = sys.argv[sys.argv.index("--skip") + 1] if "--skip" in sys.argv else None
fails = []
for who in dict.fromkeys(r["who"] for r in rows):
    if who == skip: continue
    r = [x for x in rows if x["who"] == who]
    leg = [x["leg"] for x in r]
    d = {k: np.array([float(x[k]) for x in r]) for k in r[0] if k not in ("who", "leg")}
    t = d["t"]
    # for every frame the first one that is 1/60 s later
    j = np.searchsorted(t, t + SPAN - 2e-4)
    i = np.arange(len(t))[j < len(t)]
    j = j[j < len(t)]
    at = np.stack([d["x"], d["y"], d["z"]], 1)

    def besides(p):
        rel = np.stack([d[p + "x"], d[p + "y"], d[p + "z"]], 1) - at
        return np.linalg.norm(rel[j] - rel[i], axis=1) * 100

    turns = np.stack([angle(*(np.stack([d[n + a][k] for a in "xyzw"], 1) for k in (i, j))) for n in JOINTS], 1)
    gun = [np.stack([d["gq" + a][k] for a in "xyzw"], 1) for k in (i, j)]
    got = {"joint": turns.max(1), "pelvis": besides("p"), "eye": besides("e"), "gun": angle(*gun)}
    print(f"{who}: {len(t)} frames, {t[-1]:.1f} s, {int(d['knocks'][-1] - d['knocks'][0])} knocks")
    print(f"  {'':8s}" + "".join(f"{n + ' ' + u:>14s}" for n, _, u in LIMITS))
    for name in dict.fromkeys(leg):
        m = np.array([leg[k] == name for k in j])
        if m.any(): print(f"  {name:12s}" + "".join(f"{got[n][m].max():14.1f}" for n, _, _ in LIMITS))
    for n, limit, unit in LIMITS:
        worst = int(np.argmax(got[n]))
        over = int((got[n] > limit).sum())
        where = f"{leg[j[worst]]} t={t[j[worst]]:.2f}" + (f" {JOINTS[int(turns[worst].argmax())]}" if n == "joint" else "")
        line = f"{who} {n}: worst {got[n][worst]:.1f} {unit} ({where}), {over} frames over {limit:g}"
        print("  " + line)
        if over: fails.append(line)
    for w in ("legs", "wall", "ads"):
        v = d[w]
        empty, bad = None, []
        for k in range(len(v)):
            if v[k] < 0.02: empty = k
            elif v[k] > 0.98 and empty is not None:
                if t[k] - t[empty] < 3 * SPAN - 2e-4: bad.append(f"{leg[k]} t={t[k]:.2f}")
                empty = None
        if bad: fails.append(f"{who} weight {w}: nothing to all in under 3 frames: " + ", ".join(bad[:4]))
print("\n".join("FAIL " + f for f in fails) if fails else "PASS")
sys.exit(1 if fails else 0)
