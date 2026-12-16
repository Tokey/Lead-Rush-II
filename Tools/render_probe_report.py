#!/usr/bin/env python3
"""Reads the files of LR2RenderProbes (-lr2FeedProbe, -lr2FlickerProbe) and prints what they say.

    python Tools/render_probe_report.py <output folder> [<output folder> ...]

feed.csv      one row per kill feed line and drawn frame. Reported: the largest step of a line from one frame to the next, the
              number of times a line changed its direction by more than 2 pixels (a jump there and back), and the largest scale.
flicker.csv   the brightness (0 to 255) of 27 x 11 fields for every frame. Reported per place, standing and walking: the share of
              frames with a sudden change. A change is sudden when a field leaves the straight line between the frame before and
              the frame after by more than 3 % of its brightness (and 1.5 steps). A lamp that jumps moves many fields at once, so
              the frames in which a tenth of all fields are sudden are counted too.
"""
import csv, os, statistics, sys


def feed(path):
    rows = list(csv.DictReader(open(path), delimiter=";"))
    lines = {}
    for r in rows:
        lines.setdefault(r["line"], []).append((int(r["frame"]), float(r["x"]), float(r["y"]), float(r["scale"]), float(r["alpha"]), float(r["dt"])))
    step_y = turns = 0
    worst = scale = 0.0
    back = []
    for pts in lines.values():
        pts.sort()
        prev = None
        for a, b in zip(pts, pts[1:]):
            if b[0] != a[0] + 1:
                prev = None
                continue
            dy, dx = b[2] - a[2], b[1] - a[1]
            if a[4] > 0.05 and b[4] > 0.05:
                worst = max(worst, abs(dy))
                if prev is not None and prev * dy < 0 and min(abs(prev), abs(dy)) > 2:
                    turns += 1
                    back.append(min(abs(prev), abs(dy)))
            prev = dy
        scale = max(scale, max(p[3] for p in pts))
    dts = [p[5] for pts in lines.values() for p in pts]
    print(f"  feed: {len(lines)} lines, {len({r['frame'] for r in rows})} frames at {1 / statistics.median(dts):.0f} fps; largest step down or up "
          f"in one frame {worst:.1f} px, jumps there and back {turns} (largest {max(back, default=0):.1f} px), largest scale {scale:.2f}")


def flicker(path):
    data = {}
    head = open(path).readline().strip()
    for line in open(path):
        if line.startswith("#") or not line.strip():
            continue
        p = line.rstrip("\n").split(";")
        data.setdefault((int(p[0]), int(p[1])), []).append((int(p[2]), float(p[3]), [float(v) for v in p[4:]]))
    print("  " + head[2:][:150])
    for (place, mode), fr in sorted(data.items()):
        fr.sort()
        n = len(fr[0][2])
        sudden_fields = frames = wide = 0
        worst = 0.0
        for a, b, c in zip(fr, fr[1:], fr[2:]):
            if not (a[0] + 1 == b[0] == c[0] - 1):
                continue
            frames += 1
            k = 0
            for i in range(n):
                mid = (a[2][i] + c[2][i]) / 2
                d = abs(b[2][i] - mid)
                if d > 1.5 and d > 0.03 * max(mid, 1):
                    k += 1
                    worst = max(worst, d / max(mid, 1))
            sudden_fields += k
            wide += k >= n / 10
        mean = statistics.mean(sum(f[2]) / n for f in fr)
        # slow drift of the whole picture while standing still
        means = [sum(f[2]) / n for f in fr]
        print(f"  place {place} {'walking ' if mode else 'standing'}: {frames} frames, brightness {mean:.0f}, sudden fields per frame "
              f"{sudden_fields / max(frames, 1):.2f} of {n}, frames with a tenth of the picture sudden {wide}, largest {worst * 100:.0f} %, "
              f"picture mean from {min(means):.1f} to {max(means):.1f}")


for folder in sys.argv[1:]:
    print(os.path.basename(os.path.normpath(folder)))
    for name, fn in (("feed.csv", feed), ("flicker.csv", flicker)):
        p = os.path.join(folder, name)
        if os.path.exists(p):
            fn(p)
