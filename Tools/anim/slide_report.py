#!/usr/bin/env python3
"""B354 follow-on: what a `-lr2PairParts slide` run did.  py -3 Tools/anim/slide_report.py new/slide.tsv [old/slide.tsv]
The limits of the smooth slide are checked on the first file (exit 1 when one fails). With a second file (the same run with
`-lr2NoSmoothSlide`) its figures are printed beside them; no limits there."""
import csv, sys
import numpy as np

DT = 1.0 / 60.0


def read(p):
    r = list(csv.DictReader(open(p, encoding="utf8"), delimiter="\t"))
    cases = list(dict.fromkeys(x["case"] for x in r))
    out = {}
    for c in cases:
        rows = [x for x in r if x["case"] == c]
        d = {k: np.array([float(x[k]) for x in rows]) for k in rows[0] if k not in ("case", "state")}
        d["state"] = [x["state"] for x in rows]
        out[c] = d
    return out


def figures(d):
    on = np.where(d["sliding"] > 0.5)[0]
    if len(on) < 3:
        return None
    a, b = on[0], on[-1]
    i = np.arange(max(1, a - 1), min(len(d["speed"]), b + 16))      # the entry, the slide and a quarter of a second after it
    cap = np.stack([d[k] for k in "xyz"], 1)
    eye = np.stack([d["e" + k] for k in "xyz"], 1) - cap
    q = np.stack([d["q" + k] for k in "xyzw"], 1)
    turn = np.degrees(2 * np.arccos(np.clip(np.abs((q[i] * q[i - 1]).sum(1)), 0, 1)))
    up = np.diff(eye[i, 1])
    sign = np.sign(up[np.abs(up) > 0.002])
    brake = -(np.diff(d["speed"]) / DT)
    t = (np.arange(len(brake)) - a) * DT
    mid = brake[(t >= 0.2) & (t <= 0.7) & (np.arange(len(brake)) < b)]
    return dict(
        jump=np.abs(np.diff(d["speed"]))[i - 1].max(),
        entry=d["speed"][max(0, a - 1)], peak=d["speed"][on].max(), low=d["speed"][i].min(), exit=d["speed"][b],
        brake=(mid.min(), mid.max()) if len(mid) else (0.0, 0.0),
        dist=np.hypot(*(cap[b] - cap[max(0, a - 1)])[[0, 2]]), time=len(on) * DT,
        eye=np.linalg.norm(np.diff(eye[i], axis=0), axis=1).max() * 100, turns=int((np.diff(sign) != 0).sum()),
        gun=turn.max() * 0.010 / DT, roll=np.abs(d["roll"][on]).max(), after=d["state"][min(len(d["state"]) - 1, b + 6)])


def main():
    new = read(sys.argv[1])
    old = read(sys.argv[2]) if len(sys.argv) > 2 else {}
    fails = [f"{n}: no rows" for n in ("sprint", "double_tap", "to_walk", "to_crouch", "down_ramp", "into_wall") if n not in new]
    for name, d in new.items():
        f = figures(d)
        if f is None:
            fails.append(f"{name}: no slide")
            continue
        for label, g in (("new", f), ("old", figures(old[name]) if name in old else None)):
            if g is None:
                continue
            print(f"{name:11s} {label}: {g['entry']:.2f} -> peak {g['peak']:.2f}, ends at {g['exit']:.2f}, lowest {g['low']:.2f} m/s; "
                  f"largest step {g['jump']:.2f}; brake {g['brake'][0]:.1f} to {g['brake'][1]:.1f}; {g['dist']:.2f} m in {g['time']:.2f} s; "
                  f"eye {g['eye']:.1f} cm/frame, {g['turns']} turns up/down; gun {g['gun']:.1f} deg/10 ms; roll {g['roll']:.1f}; then {g['after']}")
        flat = name in ("sprint", "double_tap", "to_walk", "to_crouch")
        limit = 0.55 if name == "double_tap" else 0.25
        if flat:
            if f["jump"] > limit: fails.append(f"{name}: speed steps {f['jump']:.2f} m/s (limit {limit})")
            if f["brake"][0] < 5.9 or f["brake"][1] > 6.9: fails.append(f"{name}: brake {f['brake'][0]:.1f}..{f['brake'][1]:.1f} m/s2 (6.4 +-0.5)")
            if f["low"] < 2.0 and f["entry"] >= 2.0: fails.append(f"{name}: speed down to {f['low']:.2f} m/s")
            if abs(f["time"] - 0.81) > 0.03: fails.append(f"{name}: {f['time']:.2f} s long (0.81 +-0.03)")
        if name in ("sprint", "to_walk", "to_crouch") and abs(f["dist"] - 4.25) > 0.15:
            fails.append(f"{name}: {f['dist']:.2f} m (4.25 +-0.15)")
        if name in ("sprint", "double_tap") and f["after"] != "Sprinting":
            fails.append(f"{name}: {f['after']} after the slide, not Sprinting")
        if name != "into_wall":
            if f["eye"] > 4.0: fails.append(f"{name}: eye moves {f['eye']:.1f} cm in a frame (limit 4)")
            if f["turns"] > 2: fails.append(f"{name}: eye changes its way up/down {f['turns']} times (limit 2)")
            if f["gun"] > 8.0: fails.append(f"{name}: gun turns {f['gun']:.1f} deg in 10 ms (limit 8)")
    for x in fails:
        print("FAIL", x)
    sys.exit(1 if fails else 0)


main()
