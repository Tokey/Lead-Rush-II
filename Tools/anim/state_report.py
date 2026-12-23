"""12-22: compares two runs of -lr2PairParts state: state_report.py <new folder> <old folder, run with -lr2NoStateFlow>
What a player can do must be the same (way walked, first moment a round is possible, sight up, first round, guns changed).
What he sees must be calmer: the largest change of speed inside one frame, the same measure as in the pose logs of the matches."""
import csv, sys

SAME = {"fall_frames": 1, "way_m": 0.02, "shoot_s": 0.002, "aimed_s": 0.002, "round_s": 0.002, "swap_s": 0.002}
SEEN = ["eye_cm_s", "eye_hop_cm", "eye_lift_cm_s", "gun_cm_s", "gun_deg_s", "hand_cm_s", "hand_deg_s", "hips_cm_s", "chest_deg_s", "head_deg_s", "swing_deg",
        "left_100ms_deg", "left_167ms_deg", "left_167ms_cm", "there_s", "air_frames", "swap_seen_pct"]
# largest change of speed of a soldier who walks on calmly (95th percentile of the owner's own matches, 12-22): below it nothing is seen
CALM = {"eye_cm_s": 154, "eye_hop_cm": 6.6, "eye_lift_cm_s": 78, "gun_cm_s": 140, "gun_deg_s": 116, "hand_cm_s": 64, "hand_deg_s": 197, "hips_cm_s": 116, "chest_deg_s": 81, "head_deg_s": 76}


def load(folder):
    rows = csv.DictReader(open(f"{folder}/state_summary.tsv", encoding="utf8"), delimiter="\t", quoting=csv.QUOTE_NONE)
    return {(r["gun"], r["case"]): r for r in rows if r.get("way_m") is not None}


new, old = load(sys.argv[1]), load(sys.argv[2])
bad = []
print("new / old; * = more than a third above the old run and above a calm walk")
print(f"{'':26s}" + " ".join(f"{c.replace('_deg', '_dg')[:13]:>13s}" for c in SEEN))
for key in old:
    if key not in new:
        bad.append(f"{' '.join(key)}: missing in the new run")
        continue
    a, b = new[key], old[key]
    cells = []
    for c in SEEN:
        x, y = float(a[c]), float(b[c])
        worse = c in CALM and x > CALM[c] and x > 1.33 * y
        if worse: bad.append(f"{' '.join(key)}: {c} {x:g}, before {y:g}")
        cells.append(f"{x:g}/{y:g}{'*' if worse else ''}")
    print(f"{key[0]:12s} {key[1]:13s}" + " ".join(f"{c:>13s}" for c in cells))
    for c, most in SAME.items():
        if abs(float(a[c]) - float(b[c])) > most: bad.append(f"{' '.join(key)}: {c} is {a[c]}, before {b[c]}: this must not change")
    if a["motions"] != b["motions"]: print(f"{'':26s}motions: {a['motions']}   before: {b['motions']}")
print("RESULT: " + ("nothing got worse, the times and the way are the same" if not bad else "\n        ".join([f"{len(bad)} to look at:"] + bad)))
