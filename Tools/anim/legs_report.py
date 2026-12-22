#!/usr/bin/env python3
"""B354: what the feet and joints did in a `-lr2PairParts legs` run.  py -3 Tools/anim/legs_report.py new/legs.tsv [old/legs.tsv] [--max 0.8]
B60f: with --max the run fails (exit 1) when a standing foot of the first file slides faster than that, in m/s, in any move."""
import csv, sys
import numpy as np


def read(p):
    r = list(csv.DictReader(open(p, encoding="utf8"), delimiter="\t"))
    names = [x["move"] for x in r]
    return names, {k: np.array([float(x[k]) for x in r]) for k in r[0] if k != "move"}


def report(p):
    names, d = read(p); out = {}
    order = list(dict.fromkeys(names)); names = np.array(names)
    low = {s: np.percentile(d[s + "y"] - d["y"], 3) for s in "lr"}
    for m in order:
        i = np.where(names == m)[0]
        jump = np.hypot(np.diff(d["x"][i]), np.diff(d["z"][i])) < 0.4            # not the frame of a teleport
        slide = 0.0; planted = 0; worst = 0.0
        for s in "lr":
            v = np.hypot(np.diff(d[s + "x"][i]), np.diff(d[s + "z"][i])); h = d[s + "y"][i] - d["y"][i] - low[s]
            # the swinging foot passes only two centimetres over the ground, so "down" has to be lower than that
            on = (h[1:] < 0.015) & (h[:-1] < 0.015) & jump
            slide += v[on].sum(); planted += on.sum()
        way = np.hypot(np.diff(d["x"][i]), np.diff(d["z"][i]))[jump].sum()
        turn = []
        for j in range(7):
            q = np.stack([d[f"j{j}{a}"][i] for a in "xyzw"], 1); dot = np.clip(np.abs((q[1:] * q[:-1]).sum(1)), 0, 1)
            turn.append(np.degrees(2 * np.arccos(dot))[jump])
        t = np.stack(turn, 1); a = np.abs(np.diff(t, axis=0))
        out[m] = dict(way=way, slide=slide * 100, speed=slide / max(1, planted) * 60, planted=planted / 2 / len(i), jump=t.max(), which=int(np.unravel_index(t.argmax(), t.shape)[1]), at=int(t.max(1).argmax()), jerk=np.percentile(a.max(1), 99) if len(a) else 0)
    return order, out, d


args = sys.argv[1:]; limit = None
if "--max" in args:
    i = args.index("--max"); limit = float(args[i + 1]); del args[i:i + 2]
order, new, d = report(args[0])
old = report(args[1])[1] if len(args) > 1 else None
print(f"{'':18s} {'way m':>6s} {'slide cm':>9s} {'m/s while down':>14s} {'down':>5s} {'fastest joint deg/frame':>24s} {'jerk p99':>9s}")
for m in order:
    for tag, r in (("new", new), ("old", old)):
        if r is None or m not in r: continue
        x = r[m]
        print(f"{m if tag=='new' else '   before':18s} {x['way']:6.2f} {x['slide']:9.1f} {x['speed']:14.2f} {x['planted']:5.2f} {x['jump']:24.1f} {x['jerk']:9.1f}   {'thighL thighR shinL shinR footL footR hips'.split()[x['which']]} frame {x['at']}")
if limit is not None:
    # a move in which no foot was ever down has nothing to measure, so it cannot pass
    bad = [f"{m} {new[m]['speed']:.2f}" if new[m]["planted"] else f"{m} no foot down" for m in order if not new[m]["planted"] or new[m]["speed"] > limit]
    print(f"FAIL foot slide above {limit} m/s: " + ", ".join(bad) if bad else f"PASS foot slide at most {limit} m/s")
    sys.exit(1 if bad else 0)
