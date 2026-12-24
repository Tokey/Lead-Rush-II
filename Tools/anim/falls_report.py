#!/usr/bin/env python3
"""What a `-lr2PairParts falls` run did (SPEC_FALLS 10).  py -3 Tools/anim/falls_report.py <folder>/falls.tsv
Every case has its limits; exit 1 when one fails or a case is missing. The roll's cases (T5-T10) fail when
falls_info.txt beside the file says the roll data did not load. T9 (eye steps, nothing under
the ground, the look not turned) is checked on every case."""
import csv, os, sys

# case -> (test, grade expected, height)
CASES = {
    "t1_h030": ("T1", "None", 0.3),
    "t2_jump": ("T2", "Soft", None),
    "t2_jump_walk": ("T2", "Soft", None),
    "t3_h160": ("T3", "Soft", 1.6),
    "t3_h230": ("T3", "Soft", 2.3),
    "t3_h245": ("T3", "Heavy", 2.45),
    "t3_h520": ("T3", "Heavy", 5.2),
    "t4_h300": ("T4", "Heavy", 3.0),
    "t11_die_then_jump": ("T11", "Soft", None),
}
# case -> (test, rolls, what is checked besides)
ROLL_CASES = {
    "t5_roll": ("T5", True, "run"),
    "t6_early": ("T6", False, ""),
    "t6_still": ("T6", False, ""),
    "t6_low": ("T6", False, ""),
    "t6_late": ("T6", False, ""),
    "t7_late": ("T7", True, ""),
    "t8_full": ("T8", True, (35.0, 12.0)),
    "t8_reduced": ("T8", True, (12.0, 0.0)),
    "t8_off": ("T8", True, (0.0, 0.0)),
    "t10_sprint": ("T10", True, "sprint"),
    "t10_crouch": ("T10", True, "crouch"),
    "t10_walk": ("T10", True, "walk"),
}


def read(path):
    out = {}
    for row in csv.DictReader(open(path, encoding="utf8"), delimiter="\t"):
        d = out.setdefault(row["case"], [])
        d.append({k: (v if k in ("case", "state", "grade") else float(v)) for k, v in row.items()})
    return out


def check(name, rows, fps):
    """-> (figures, failures)"""
    test, grade, height = CASES[name]
    fail, fig = [], {}
    air = [i for i, r in enumerate(rows) if r["state"] == "InAir"]
    if not air:
        if grade != "None":
            return fig, ["never left the ground"]
        return {"grade": rows[-1]["grade"]}, ([] if rows[-1]["grade"] == "None" else ["grade " + rows[-1]["grade"]])
    down = next((i for i in range(air[0], len(rows)) if rows[i]["state"] != "InAir"), None)
    if down is None:
        return fig, ["never landed"]
    land = rows[down:]
    fig["grade"], fig["drop"] = land[0]["grade"], land[0]["drop"]
    if fig["grade"] != grade:
        fail.append("grade %s, not %s" % (fig["grade"], grade))
    if height is not None and grade != "None" and abs(fig["drop"] - height) > 0.12:
        fail.append("drop %.2f m, platform %.2f" % (fig["drop"], height))

    stand = rows[air[0] - 1]                        # the last frame before he left
    stand_hips = stand["hipsy"] - stand["y"]
    stand_eye = stand["ey"] - stand["y"]
    part = [r for r in land if r["time"] - land[0]["time"] <= 1.0]
    since = [r["time"] - land[0]["time"] for r in part]
    fig["dip"] = stand_hips - min(r["hipsy"] - r["y"] for r in part)
    fig["eye_dip"] = stand_eye - min(r["ey"] - r["y"] for r in part)
    fig["view_pitch"] = max(r["viewpitch"] for r in part)

    # T9: the eye against the feet, frame to frame (3 cm at 144 fps), but for the first 3 frames after touch-down
    limit = 0.03 * 144.0 / fps
    steps = [abs((rows[i]["ey"] - rows[i]["y"]) - (rows[i - 1]["ey"] - rows[i - 1]["y"]))
             for i in range(1, len(rows)) if not down <= i < down + 3]
    fig["eye_step"] = max(steps)
    if fig["eye_step"] > limit:
        fail.append("eye step %.1f cm in a frame (limit %.1f)" % (fig["eye_step"] * 100, limit * 100))
    low = min(min(r["hipsy"], r["heady"], r["footly"], r["footry"]) - r["ground"] for r in land)
    fig["lowest_bone"] = low
    if low < -0.03:
        fail.append("a bone %.0f cm under the ground" % (-low * 100))
    if fig["view_pitch"] > 13:
        fail.append("view pitched %.1f deg" % fig["view_pitch"])
    if any(abs(r["viewpitch"]) > 0.1 or abs(r["bank"]) > 0.1 for r, t in zip(part, since) if t > 0.62):
        fail.append("view not straight again")

    # aim: the look never moves by itself
    if max(abs(r["pitch"] - stand["pitch"]) for r in rows) > 0.01 or max(abs(r["yaw"] - stand["yaw"]) for r in rows) > 0.01:
        fail.append("yaw or pitch of the look moved")

    if test == "T2":
        if not 0.08 <= fig["dip"] <= 0.19:
            fail.append("hips dip %.2f m (0.10-0.17)" % fig["dip"])
        if any(r["usable"] < 0.5 for r in rows):
            fail.append("gun not usable")
        if name == "t2_jump_walk":
            entry = rows[down - 1]["speed"]
            slow = min(r["speed"] for r, t in zip(part, since) if t <= 0.15)
            fig["speed_loss"] = 1 - slow / entry
            if fig["speed_loss"] > 0.03:
                fail.append("speed loss %.0f %%" % (fig["speed_loss"] * 100))
    if grade == "Heavy":
        busy = [t for r, t in zip(part, since) if r["usable"] < 0.5]
        fig["gun_free"] = max(busy) + 1.0 / fps if busy else 0.0
        hard = min(1.0, max(0.0, (fig["drop"] - 2.4) / 2.8))
        want = 0.40 + 0.15 * hard
        if abs(fig["gun_free"] - want) > 0.05:
            fail.append("gun free at %.2f s (%.2f)" % (fig["gun_free"], want))
        near = sum(1 for r in part if r["handy"] - r["ground"] <= 0.05) / fps
        fig["hand_down"] = near
        fig["hand_lowest"] = min(r["handy"] - r["ground"] for r in part)
        if near < 0.12 - 0.5 / fps:
            fail.append("left hand within 5 cm of the ground for %.2f s (0.12), lowest %.0f cm" % (near, fig["hand_lowest"] * 100))
        upright = 0.60 + 0.20 * hard
        late = [r for r, t in zip(part, since) if upright + 0.01 <= t <= upright + 0.1]
        if late:
            fig["left_at_end"] = stand_hips - (late[0]["hipsy"] - late[0]["y"])
            if fig["left_at_end"] > 0.08:
                fail.append("not upright at %.2f s (hips %.2f m low)" % (upright, fig["left_at_end"]))
    if test == "T11":
        if land[-1]["health"] < rows[0]["health"] - 0.5:
            fail.append("fall damage after the new life: %.0f -> %.0f" % (rows[0]["health"], land[-1]["health"]))
    return fig, fail


def common(rows, fps, down):
    """T9 and the aim -> (figures, failures)"""
    fail, fig = [], {}
    stand = rows[0]
    limit = 0.03 * 144.0 / fps
    steps = [abs((rows[i]["ey"] - rows[i]["y"]) - (rows[i - 1]["ey"] - rows[i - 1]["y"]))
             for i in range(1, len(rows)) if not down <= i < down + 3]
    fig["eye_step"] = max(steps)
    if fig["eye_step"] > limit:
        fail.append("eye step %.1f cm in a frame (limit %.1f)" % (fig["eye_step"] * 100, limit * 100))
    fig["lowest_bone"] = min(min(r["hipsy"], r["heady"], r["footly"], r["footry"]) - r["ground"] for r in rows[down:])
    if fig["lowest_bone"] < -0.03:
        fail.append("a bone %.0f cm under the ground" % (-fig["lowest_bone"] * 100))
    if max(abs(r["pitch"] - stand["pitch"]) for r in rows) > 0.01 or max(abs(r["yaw"] - stand["yaw"]) for r in rows) > 0.01:
        fail.append("yaw or pitch of the look moved")
    return fig, fail


def check_roll(name, rows, fps):
    test, rolls, what = ROLL_CASES[name]
    air = [i for i, r in enumerate(rows) if r["state"] == "InAir"]
    if not air:
        return {}, ["never left the ground"]
    down = next((i for i in range(air[0], len(rows)) if rows[i]["state"] != "InAir"), None)
    if down is None:
        return {}, ["never landed"]
    fig, fail = common(rows, fps, down)
    roll = [i for i, r in enumerate(rows) if r["state"] == "Rolling"]
    fig["drop"] = rows[down]["drop"]
    if not rolls:
        if roll:
            fail.append("rolled")
        return fig, fail
    if not roll:
        return fig, fail + ["no roll"]
    first, after = roll[0], roll[-1] + 1
    fig["seconds"] = len(roll) / fps
    if abs(fig["seconds"] - 0.75) > 0.02 + 0.5 / fps:
        fail.append("rolled for %.3f s (0.75)" % fig["seconds"])
    if after >= len(rows):
        return fig, fail + ["the roll never ended"]
    since = lambda i: rows[i]["time"] - rows[first]["time"]
    entry = rows[first - 1]["speed"]
    fig["entry"] = entry
    fig["pitch_peak"] = max(rows[i]["viewpitch"] for i in roll)
    fig["bank_peak"] = max(rows[i]["bank"] for i in roll)
    if max(rows[i]["capsule"] for i in roll) > 1.2:
        fail.append("capsule %.2f m in the roll" % max(rows[i]["capsule"] for i in roll))
    if any(rows[i]["usable"] > 0.5 for i in roll if since(i) < 0.74):
        fail.append("may fire before 0.74 s")
    if what == "run":
        if entry < 5.5:
            fail.append("entry speed %.1f, not 6" % entry)
        fig["speed_kept"] = sum(rows[i]["speed"] for i in roll) / len(roll) / max(entry, 0.1)
        if fig["speed_kept"] < 0.95:
            fail.append("mean speed %.0f %% of the entry" % (fig["speed_kept"] * 100))
        late = [r for r in rows[first:] if r["time"] - rows[first]["time"] > 0.76 + 1.0 / fps]
        if not late or late[0]["usable"] < 0.5:
            fail.append("may not fire after 0.76 s")
    if isinstance(what, tuple):
        pitch, bank = what
        if abs(fig["pitch_peak"] - pitch) > 1:
            fail.append("pitch peak %.1f deg (%.0f)" % (fig["pitch_peak"], pitch))
        if abs(fig["bank_peak"] - bank) > 1:
            fail.append("bank peak %.1f deg (%.0f)" % (fig["bank_peak"], bank))
        fig["pitch_rate"] = max(abs(rows[i]["viewpitch"] - rows[i - 1]["viewpitch"]) * fps for i in roll[1:])
        if fig["pitch_rate"] > 200:
            fail.append("pitch rate %.0f deg/s" % fig["pitch_rate"])
        end = rows[after + 2:]
        if any(abs(r["viewpitch"]) > 0.1 or abs(r["bank"]) > 0.1 for r in end):
            fail.append("view not straight after the roll")
    out = rows[after]
    if what == "sprint" and (out["state"] != "Sprinting" or abs(out["speed"] - 6.0) > 0.2):
        fail.append("out of the roll %s at %.1f m/s, not Sprinting at 6" % (out["state"], out["speed"]))
    if what == "crouch" and not (out["state"] == "Sliding" or out["capsule"] < 1.2):
        fail.append("out of the roll %s, standing, not a slide or a crouch" % out["state"])
    if what == "walk" and (out["state"] not in ("Walking", "Idle") or out["capsule"] < 1.7):
        fail.append("out of the roll %s, capsule %.2f, not walking upright" % (out["state"], out["capsule"]))
    return fig, fail


def show(test, name, fig, bad):
    text = " ".join("%s=%s" % (k, v if isinstance(v, str) else "%.3f" % v) for k, v in fig.items())
    print("%s %-4s %-20s %s" % ("FAIL" if bad else "ok  ", test, name, text))
    for b in bad:
        print("       - " + b)
    return bool(bad)


def main():
    if len(sys.argv) != 2:
        print(__doc__)
        return 2
    path = sys.argv[1]
    data = read(path)
    info_path = os.path.join(os.path.dirname(os.path.abspath(path)), "falls_info.txt")
    info = dict(line.split() for line in open(info_path, encoding="utf8") if line.strip())
    fps, roll = float(info["fps"]), info.get("roll") == "1"
    failed = 0
    if info.get("falls") != "1":
        print("FAIL the run had falls off (needs -lr2BodyAnim, no -lr2NoFalls)")
        failed += 1
    for name, (test, _, _) in CASES.items():
        if name not in data:
            print("FAIL %-4s %-20s case missing" % (test, name))
            failed += 1
            continue
        failed += show(test, name, *check(name, data[name], fps))
    for name, (test, _, _) in ROLL_CASES.items():
        if not roll:
            print("FAIL %-4s %-20s the roll data (LR2Falls) did not load" % (test, name))
            failed += 1
        elif name not in data:
            print("FAIL %-4s %-20s case missing" % (test, name))
            failed += 1
        else:
            failed += show(test, name, *check_roll(name, data[name], fps))
    print("%d failed" % failed)
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
