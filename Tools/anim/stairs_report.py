#!/usr/bin/env python3
"""B354 follow-on: what a `-lr2PairParts stairs` run did.  py -3 Tools/anim/stairs_report.py new/stairs.tsv [old/stairs.tsv]
Limits are checked on the first file (exit 1 when one fails); the second (a `-lr2NoStairs` run) is only printed beside it.
"planted" are frames in which LR2Legs has the foot nailed; the ball of the foot (toe bone) is compared with the tread under it.

Three things were corrected on 12-24, after the first real film, each because it measured the wrong thing:
- The toe bone's height over the ground was taken from the soldier's root, which stands 2 cm above the floor (the capsule's skin). Every
  foot read 2 cm high, so a foot 1 cm off its tread failed and one 4 cm inside a tread read 2 cm. It is now taken from the floor.
- The eye was compared with the line of the steps' noses. The capsule does not walk that line: the ramp's box runs past both ends, so
  it begins to climb about 0.27 m before the first nose and rides 10 cm over the top one. There a sprinting soldier's ordinary climb
  (6.8 cm a frame on 34 degrees) counted as a jump of the eye. On a flight the check is now what the camera and the body add to the
  capsule's own move in a frame; the capsule's sharpest change of climbing speed (movement, decided by the server, not by the legs or
  the camera) is printed beside it, and the old figure too. On a kerb the check is still the eye itself.
- One low point of the eye for each planted foot (+-1) cannot hold on a flight: at 3.5 m/s and more over 26 cm treads the feet need
  5 to 7 steps a second to stay on treads, and the camera keeps the beat of the movement's footsteps (a camera that shook 6 times a
  second would be worse). The check is now that the eye does not dip more often than the feet come down."""
import csv, sys
import numpy as np


def read(p):
    r = list(csv.DictReader(open(p, encoding="utf8"), delimiter="\t"))
    out = {}
    for c in dict.fromkeys(x["case"] for x in r):
        rows = [x for x in r if x["case"] == c]
        d = {k: np.array([float(x[k]) for x in rows]) for k in rows[0] if k not in ("case", "state")}
        d["state"] = [x["state"] for x in rows]
        out[c] = d
    return out


def figures(d, kerb):
    s = d["slope"][0]
    feet = np.stack([d[k] for k in "xyz"], 1)
    along = (d["x"] - d["bx"]) * d["dx"] + (d["z"] - d["bz"]) * d["dz"]
    on = np.ones(len(along), bool) if kerb else (along > 0) & (along < d["run"])
    line = d["by"] if kerb else d["by"] + np.clip(along / np.maximum(d["run"], 1e-3), 0, 1) * d["rise"]
    eye = d["ey"] - (np.zeros(len(along)) if kerb else line)      # besides the straight line along the flight
    nose = np.abs(np.diff(eye))[on[1:]] if on[1:].any() else np.zeros(1)
    ends = np.ones(len(along), bool) if kerb else (along > -0.5) & (along < d["run"] + 0.3)
    own = d["ey"] if kerb else d["ey"] - d["y"]
    step = np.abs(np.diff(own))[ends[1:]] if ends[1:].any() else np.zeros(1)
    corner = np.abs(np.diff(d["y"], 2))[ends[2:]] if ends[2:].any() else np.zeros(1)
    # the height of the toe bone over the floor when he stands, from the first frames (he starts before one end of the flight)
    floor = d["by"][:5] + (0.0 if kerb else np.where(along[:5] > 0, d["rise"][:5], 0.0))
    sole = min(np.median(d["ly"][:5] - floor), np.median(d["ry"][:5] - floor))
    near = []; deep = []; plants = 0
    for foot, top, nail in (("ly", "ltop", "nailedL"), ("ry", "rtop", "nailedR")):
        h = d[foot] - sole - d[top]
        ok = on & np.isfinite(h)
        near += list(np.abs(h[ok & (d[nail] > 0.5)]))
        deep += list(-h[ok])
        plants += int(((np.diff(d[nail]) > 0.5) & on[1:]).sum())
    lows = 0
    y = eye[on]
    if len(y) > 4:
        # low points of the eye: a local minimum that is at least 5 mm under the peaks round it
        lows = sum(1 for i in range(2, len(y) - 2) if y[i] == y[i - 2:i + 3].min() and y[max(0, i - 12):i + 13].max() - y[i] > 0.005)
    return dict(
        slope=s, air=sum(x == "InAir" for x in d["state"]), landed=int(d["landed"].max()),
        near=(100.0 * np.mean(np.array(near) < 0.03)) if near else float("nan"),
        deep=max(deep) * 100 if deep else 0.0, plants=plants, lows=lows, eye=step.max() * 100, nose=nose.max() * 100, corner=corner.max() * 100, end=feet[-1, 1] - d["by"][-1],
        down=100.0 * np.mean((d["nailedL"][on] > 0.5) | (d["nailedR"][on] > 0.5)) if on.any() else 0.0)


def main():
    new = read(sys.argv[1])
    old = read(sys.argv[2]) if len(sys.argv) > 2 else {}
    fails = [] if any(not n.startswith("kerb") for n in new) else ["no flight was walked (no ramps found in the map?)"]
    for name, d in new.items():
        kerb = name.startswith("kerb")
        f = figures(d, kerb)
        for label, g in (("new", f), ("old", figures(old[name], kerb) if name in old else None)):
            if g is None:
                continue
            print(f"{name:34s} {label}: {g['slope']:.0f} deg, {g['air']} frames in the air, {g['landed']} landings, planted within 3 cm "
                  f"{g['near']:.0f} %, deepest {g['deep']:.1f} cm, {g['plants']} plants, a foot down {g['down']:.0f} %, {g['lows']} eye lows, eye step {g['eye']:.1f} cm (against the noses' line {g['nose']:.1f}, capsule corner {g['corner']:.1f})")
        if "_down_" in name and (f["air"] or f["landed"]):
            fails.append(f"{name}: {f['air']} frames in the air, {f['landed']} landings")
        if not kerb:
            if f["near"] < 90: fails.append(f"{name}: planted feet within 3 cm in {f['near']:.0f} % (90)")
            if f["deep"] > 4: fails.append(f"{name}: a foot {f['deep']:.1f} cm inside a tread (4)")
            if f["lows"] > f["plants"] + 1: fails.append(f"{name}: {f['lows']} eye lows for {f['plants']} plants (no more lows than plants)")
        if f["eye"] > 3: fails.append(f"{name}: eye steps {f['eye']:.1f} cm in a frame (3)")
    for x in fails:
        print("FAIL", x)
    sys.exit(1 if fails else 0)


main()
