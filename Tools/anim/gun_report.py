"""B354: compares two runs of -lr2PairParts gun: gun_report.py <new folder> <old folder>
Rounds, aim times and sprint to fire must be the same; the gun itself may move differently at the hip."""
import csv, sys
import numpy as np

STEP = 1000 / 60.0


def load(folder, name):
    return list(csv.DictReader(open(f"{folder}/{name}", encoding="utf8"), delimiter="\t"))


def vec(rows, *names): return np.array([[float(r[n]) for n in names] for r in rows])


def turn(q): return np.degrees(2 * np.arccos(np.clip(np.abs((q[1:] * q[:-1]).sum(1)), 0, 1)))


new, old = load(sys.argv[1], "gun.tsv"), load(sys.argv[2], "gun.tsv")
rn, ro = load(sys.argv[1], "rounds.tsv"), load(sys.argv[2], "rounds.tsv")
bad = []
print(f"frames {len(new)} / {len(old)}, rounds {len(rn)} / {len(ro)}")
same = len(rn) == len(ro) and all((a["move"], a["frame"]) == (b["move"], b["frame"]) for a, b in zip(rn, ro))
if not same: bad.append("the rounds do not leave in the same frames")
else:
    d1, d2 = vec(rn, "dx", "dy", "dz"), vec(ro, "dx", "dy", "dz")
    ang = np.degrees(np.linalg.norm(d1 - d2, axis=1)); off = 1000 * np.linalg.norm(vec(rn, "ox", "oy", "oz") - vec(ro, "ox", "oy", "oz"), axis=1)
    ads = vec(rn, "ads")[:, 0]
    for m in dict.fromkeys(r["move"] for r in rn):
        i = [k for k, r in enumerate(rn) if r["move"] == m]
        print(f"  {m:24s} {len(i):3d} rounds, sight {ads[i].min():.2f} to {ads[i].max():.2f}: direction off {ang[i].max():.5f} deg, origin off {off[i].max():.2f} mm")
    if ang.max() > 0.003: bad.append(f"round direction differs by {ang.max():.4f} deg")
for name in ("ads", "blend", "ammo", "reloading", "sprinting", "speed"):
    d = np.abs(vec(new, name) - vec(old, name)).max()
    print(f"  {name:10s} largest difference {d:.4f}")
    if d > 0.002: bad.append(f"{name} differs by {d:.3f}")
print("move                     gun moves, cm and deg against the old run | fastest frame new / old: cm, deg")
for m in dict.fromkeys(r["move"] for r in new):
    i = [k for k, r in enumerate(new) if r["move"] == m]
    a, b = [new[k] for k in i], [old[k] for k in i]
    ga, gb, qa, qb = vec(a, "gx", "gy", "gz"), vec(b, "gx", "gy", "gz"), vec(a, "qx", "qy", "qz", "qw"), vec(b, "qx", "qy", "qz", "qw")
    apart = np.degrees(2 * np.arccos(np.clip(np.abs((qa * qb).sum(1)), 0, 1)))
    va, vb = 100 * np.linalg.norm(np.diff(ga, axis=0), axis=1).max(), 100 * np.linalg.norm(np.diff(gb, axis=0), axis=1).max()
    print(f"{m:24s} {100 * np.linalg.norm(ga - gb, axis=1).max():5.2f} cm {apart.max():5.2f} deg | {va:5.2f} / {vb:5.2f} cm  {turn(qa).max():5.2f} / {turn(qb).max():5.2f} deg")
print("RESULT: " + ("the same rounds and times" if not bad else "; ".join(bad)))
