#!/usr/bin/env python3
"""
Turns a captured roll into the roll of the game (Characters/LR2FallData.cs reads it).

Source: CMU Graphics Lab Motion Capture Database, take 127_23 "Run Dive Over Roll Run", BVH conversion of
https://github.com/una-dinosauria/cmu-mocap ("This data is free for use in research and commercial projects worldwide").
"The data used in this project was obtained from mocap.cs.cmu.edu. The database was created with funding from NSF EIA-0196217."

The captured man rolls over his right shoulder; it is mirrored here, so the stored roll goes over the LEFT shoulder.

The retargeting: every captured turn is taken as a turn away from the T-pose and put on the driver skeleton of the soldier
(FPSGenericPlayer, its T-pose is below), with arms and legs first turned so that they point exactly where the captured ones point.
The man's way over the ground is taken out (the game moves the capsule), his way of travel becomes +z, and the pelvis is set in
every frame so that the lowest part of the body touches the ground: in the capture he dives over something, in the game he has
just landed.

  py -3 Tools/anim/build_falls.py --bvh 127_23.bvh --out Assets/LR2/Resources/LR2Falls.bytes [--report]
"""
import argparse, importlib.util, os, struct
import numpy as np

_spec = importlib.util.spec_from_file_location("build_legs", os.path.join(os.path.dirname(os.path.abspath(__file__)), "build_legs.py"))
bl = importlib.util.module_from_spec(_spec); _spec.loader.exec_module(bl)

RATE, SECONDS = 60, 0.75
# roll time -> time in the take (seconds); in between a monotone curve, so the speed of the motion has no corners
WARP_ROLL = (0.0, 0.12, 0.30, 0.55, 0.75)
WARP_TAKE = (0.30, 0.55, 0.96, 1.40, 1.88)
# Height of the floor in the coordinates of the driver's prefab: the ball of the foot stands 3 cm over it.
FLOOR = -0.0676

# The driver in its T-pose (LR2_Soldier_Player.prefab): place (metres) and turn (w, x, y, z) of every bone, facing +z, left at -x.
DRIVER = {
    "Hips": ((0.00489, 0.91466, 0.00308), (1, 0, 0, 0)),
    "Spine": ((0.00489, 0.97289, 0.00430), (1, 0, 0, 0)),
    "Chest": ((0.00489, 1.07629, 0.00430), (1, 0, 0, 0)),
    "UpperChest": ((0.00489, 1.17970, 0.00430), (1, 0, 0, 0)),
    "Neck": ((0.00489, 1.43074, -0.01103), (0.99816, 0.06069, 0, 0)),
    "Head": ((0.00489, 1.55728, 0.00441), (0.70711, 0.70711, 0, 0)),
    "LeftShoulder": ((0.00394, 1.37119, -0.00443), (0.06888, -0.66874, 0.73476, -0.09037)),
    "LeftUpperArm": ((-0.15852, 1.38613, -0.04209), (0.70541, 0.04890, -0.04890, 0.70541)),
    "LeftLowerArm": ((-0.44360, 1.38613, -0.04209), (0.70541, 0.04890, -0.04890, 0.70541)),
    "LeftHand": ((-0.68397, 1.38613, -0.04209), (0.65287, -0.00516, -0.02421, 0.75707)),
    "RightShoulder": ((0.00585, 1.37119, -0.00443), (-0.06888, 0.66875, 0.73475, -0.09037)),
    "RightUpperArm": ((0.16831, 1.38613, -0.04209), (-0.70541, -0.04890, -0.04890, 0.70542)),
    "RightLowerArm": ((0.45339, 1.38613, -0.04209), (0.70542, 0.04891, 0.04890, -0.70541)),
    "RightHand": ((0.69375, 1.38613, -0.04209), (-0.65286, 0.00514, -0.02423, 0.75707)),
    "LeftUpperLeg": ((-0.08121, 0.86120, -0.00839), (0.00159, 1.0, 0, 0)),
    "LeftLowerLeg": ((-0.08121, 0.44786, -0.00708), (-0.03262, 0.99947, 0, 0)),
    "LeftFoot": ((-0.08121, 0.03470, -0.03408), (0.70620, 0.70620, -0.03581, 0.03581)),
    "LeftToes": ((-0.09315, -0.03755, 0.08338), (0.70620, 0.70620, -0.03581, 0.03581)),
    "RightUpperLeg": ((0.09100, 0.86120, -0.00839), (0.00161, 1.0, 0, 0)),
    "RightLowerLeg": ((0.09100, 0.44786, -0.00706), (-0.03265, 0.99947, 0, 0)),
    "RightFoot": ((0.09100, 0.03470, -0.03408), (0.70620, 0.70620, 0.03581, -0.03581)),
    "RightToes": ((0.10294, -0.03755, 0.08338), (0.70620, 0.70620, 0.03581, -0.03581)),
}
TIPS = {"LeftToes": (-0.0075, -0.0168, 0.0638), "RightToes": (0.0075, -0.0168, 0.0638)}     # toes -> their end
# the order of the file and of LR2FallData.Bones: parents first, the hips are number 0
BONES = list(DRIVER)
PARENT = {"Spine": "Hips", "Chest": "Spine", "UpperChest": "Chest", "Neck": "UpperChest", "Head": "Neck"}
for s in ("Left", "Right"):
    PARENT.update({s + "Shoulder": "UpperChest", s + "UpperArm": s + "Shoulder", s + "LowerArm": s + "UpperArm", s + "Hand": s + "LowerArm",
                   s + "UpperLeg": "Hips", s + "LowerLeg": s + "UpperLeg", s + "Foot": s + "LowerLeg", s + "Toes": s + "Foot"})

# driver bone -> (captured joint whose turn it takes, how its direction is matched: (driver child, captured child) or the bone it copies it from)
SOURCE = {"Hips": ("Hips", None), "Spine": ("LowerBack", None), "Chest": ("Spine", None), "UpperChest": ("Spine1", None),
          "Neck": ("Neck1", None), "Head": ("Head", None)}
for s in ("Left", "Right"):
    SOURCE.update({
        s + "Shoulder": (s + "Shoulder", None),
        s + "UpperArm": (s + "Arm", (s + "LowerArm", s + "ForeArm")),
        s + "LowerArm": (s + "ForeArm", (s + "Hand", s + "Hand")),
        s + "Hand": (s + "Hand", s + "LowerArm"),
        s + "UpperLeg": (s + "UpLeg", (s + "LowerLeg", s + "Leg")),
        s + "LowerLeg": (s + "Leg", (s + "Foot", s + "Foot")),
        s + "Foot": (s + "Foot", (s + "Toes", s + "ToeBase")),
        s + "Toes": (s + "ToeBase", s + "Foot"),
    })

# how far a joint keeps from the ground (the flesh and kit around it, metres)
RADIUS = {"Hips": 0.11, "Spine": 0.11, "Chest": 0.12, "UpperChest": 0.12, "Neck": 0.06, "HeadTop": 0.11, "LeftShoulder": 0.05, "RightShoulder": 0.05}
for s in ("Left", "Right"):
    RADIUS.update({s + "UpperArm": 0.06, s + "LowerArm": 0.045, s + "Hand": 0.035, s + "UpperLeg": 0.09, s + "LowerLeg": 0.06,
                   s + "Foot": 0.05, s + "Toes": 0.025, s + "ToeEnd": 0.015})


def qconj(q): return q * np.array([1.0, -1.0, -1.0, -1.0])


def qnorm(q): return q / np.linalg.norm(q, axis=-1, keepdims=True)


def qfromto(a, b):
    a = a / np.linalg.norm(a); b = b / np.linalg.norm(b)
    return qnorm(np.array([1.0 + a @ b, *np.cross(a, b)]))


def flip(q): return q * np.array([1.0, 1.0, -1.0, -1.0])      # the turn seen in a mirror across the middle plane


def partner(n):
    return n.replace("Left", "Right") if n.startswith("Left") else n.replace("Right", "Left") if n.startswith("Right") else n


def continuous(q):
    q = q.copy()
    for i in range(1, len(q)):
        if (q[i] * q[i - 1]).sum() < 0: q[i] = -q[i]
    return q


def monotone(x, y, at):
    """Cubic through the knots that never turns back (Fritsch and Carlson)."""
    x, y = np.asarray(x, float), np.asarray(y, float)
    h = np.diff(x); d = np.diff(y) / h
    m = np.concatenate([[d[0]], (d[:-1] + d[1:]) / 2, [d[-1]]])
    for i in range(len(d)):
        a, b = m[i] / d[i], m[i + 1] / d[i]; r = np.hypot(a, b)
        if r > 3: m[i], m[i + 1] = 3 * a / r * d[i], 3 * b / r * d[i]
    i = np.clip(np.searchsorted(x, at, "right") - 1, 0, len(h) - 1); t = (at - x[i]) / h[i]
    return ((2*t**3 - 3*t**2 + 1) * y[i] + (t**3 - 2*t**2 + t) * h[i] * m[i]
            + (-2*t**3 + 3*t**2) * y[i + 1] + (t**3 - t**2) * h[i] * m[i + 1])


def rest_points():
    p = {n: np.array(v[0]) - [0, FLOOR, 0] for n, v in DRIVER.items()}
    return p


def skeleton(pelvis, delta):
    """Places of all joints from the pelvis and the turns away from the T-pose (arrays of frames)."""
    rest = rest_points(); pos = {"Hips": pelvis}
    for n in BONES[1:]:
        p = PARENT[n]; pos[n] = pos[p] + bl.qrot(delta[p], np.broadcast_to(rest[n] - rest[p], pelvis.shape))
    for s in ("Left", "Right"):
        pos[s + "ToeEnd"] = pos[s + "Toes"] + bl.qrot(delta[s + "Toes"], np.broadcast_to(TIPS[s + "Toes"], pelvis.shape))
    pos["HeadTop"] = pos["Head"] + bl.qrot(delta["Head"], np.broadcast_to([0.0, 0.08, 0.01], pelvis.shape))
    return pos


def lowest(pos):
    """For every frame the height of the lowest flesh over the floor."""
    return np.min([pos[n][:, 1] - r for n, r in RADIUS.items()], axis=0)


def capture(path):
    """The take in the space of the game (left handed): names, places and turns of its joints, and its frame time."""
    names, parents, offsets, channels, data, dt = bl.read_bvh(open(path).read())
    pos, rot = bl.fk(names, parents, offsets, channels, data)
    rest = {}
    for i, n in enumerate(names):
        rest[n] = offsets[i] * [-1, 1, 1] + (rest[names[parents[i]]] if parents[i] >= 0 else 0)
    for n in names:
        pos[n] = pos[n] * np.array([-1.0, 1.0, 1.0]); rot[n] = continuous(flip(rot[n]))
    return pos, rot, rest, dt


def retarget(path):
    """The whole take on the driver, travelling toward +z: pelvis (not yet on the ground) and turns, at the rate of the take."""
    pos, rot, rest, dt = capture(path)
    drv = rest_points()
    leg = lambda p: np.linalg.norm(p["LeftLeg"] - p["LeftUpLeg"]) + np.linalg.norm(p["LeftFoot"] - p["LeftLeg"])
    k = (np.linalg.norm(drv["LeftLowerLeg"] - drv["LeftUpperLeg"]) + np.linalg.norm(drv["LeftFoot"] - drv["LeftLowerLeg"])) / leg(rest)

    a, b = int(WARP_TAKE[0] / dt), int(WARP_TAKE[-1] / dt)
    way = pos["Hips"][b] - pos["Hips"][a]; way[1] = 0; way /= np.linalg.norm(way)
    yaw = -np.arctan2(way[0], way[2])
    turn = np.array([np.cos(yaw / 2), 0, np.sin(yaw / 2), 0])

    delta = {}
    fix = {}
    for n in BONES:
        src, aim = SOURCE[n]
        if isinstance(aim, tuple): fix[n] = qfromto(drv[aim[0]] - drv[n], rest[aim[1]] - rest[src])
        elif aim: fix[n] = fix[aim]
        else: fix[n] = np.array([1.0, 0, 0, 0])
        g = qmul_const(turn, rot[src])
        delta[n] = continuous(qnorm(bl.qmul(g, np.broadcast_to(fix[n], g.shape))))

    mid = (pos["LeftUpLeg"] + pos["RightUpLeg"]) / 2 * k
    mid = bl.qrot(np.broadcast_to(turn, (len(mid), 4)), mid)
    hips = mid - bl.qrot(delta["Hips"], np.broadcast_to((drv["LeftUpperLeg"] + drv["RightUpperLeg"]) / 2 - drv["Hips"], mid.shape))
    return hips, delta, dt


def qmul_const(a, q): return bl.qmul(np.broadcast_to(a, q.shape), q)


def mirrored(pelvis, delta):
    return pelvis * [-1, 1, 1], {n: flip(delta[partner(n)]) for n in BONES}


def resample(x, dt, at):
    i = np.clip((at / dt).astype(int), 0, len(x) - 2); f = (at / dt - i)[:, None]
    return x[i] * (1 - f) + x[i + 1] * f


def yaw_of_hips(q):
    f = bl.qrot(q, np.array([[1.0, 0, 0]]))[0]          # the pelvis' own right: stays level through a roll
    return np.arctan2(-f[2], f[0])


def build(path, mirror=True):
    hips, delta, dt = retarget(path)
    if mirror: hips, delta = mirrored(hips, delta)
    # a little smoothing against the noise of the capture, at its own rate
    delta = {n: qnorm(bl.smooth(delta[n], 2.0)) for n in BONES}
    hips = bl.smooth(hips, 2.0)

    frames = int(round(SECONDS * RATE)) + 1
    roll = np.arange(frames) / RATE
    at = monotone(WARP_ROLL, WARP_TAKE, roll)
    delta = {n: qnorm(resample(delta[n], dt, at)) for n in BONES}
    raw = resample(hips, dt, at)

    # the man comes in and leaves a little turned: in the game both ends look the way he goes
    y0, y1 = yaw_of_hips(delta["Hips"][:1]), yaw_of_hips(delta["Hips"][-1:])
    s = bl_smooth01(roll / SECONDS)
    back = -(y0 * (1 - s) + y1 * s)
    q = np.stack([np.cos(back / 2), back * 0, np.sin(back / 2), back * 0], 1)
    delta = {n: continuous(qnorm(bl.qmul(q, delta[n]))) for n in BONES}

    # the way over the ground is the capsule's; what is left is the sway beside the straight line through start and end
    line = np.linspace(0, 1, frames)[:, None]
    side = raw[:, 0] - (raw[0, 0] + (raw[-1, 0] - raw[0, 0]) * line[:, 0])
    pelvis = np.zeros((frames, 3)); pelvis[:, 0] = np.clip(side, -0.12, 0.12)

    tuck(roll, delta)

    # on the ground: the lowest flesh touches the floor
    need = -lowest(skeleton(pelvis, delta))
    pelvis[:, 1] = np.maximum(bl.smooth(need, 1.5), need - 0.01)
    flat_hands(pelvis, delta)
    return pelvis, delta


# Where the capture dives, a man who has just landed curls up: (roll time it comes in, is full, is full until, is gone)
NECK_TUCK, LEG_TUCK = (0.06, 0.20, 0.36, 0.52), (0.02, 0.17, 0.32, 0.46)
NECK_DOWN, NECK_ASIDE, HEAD_DOWN, HEAD_ASIDE = 30.0, 20.0, 30.0, 18.0     # degrees: chin to the chest, away from the left shoulder
HIP_FOLD, KNEE_AT_LEAST = 25.0, 125.0


def window(t, w): return bl_smooth01((t - w[0]) / (w[1] - w[0])) * (1 - bl_smooth01((t - w[2]) / (w[3] - w[2])))


def turn_in(frame, axis, deg):
    """The turn by deg (an array) about an axis of the frame, as a turn of the world."""
    r = np.radians(deg) / 2
    q = np.stack([np.cos(r)] + [np.sin(r) * a for a in axis], 1)
    return bl.qmul(bl.qmul(frame, q), qconj(frame))


def tuck(t, delta):
    """Head out of the way, so that the shoulder and the back take the ground, and the legs folded instead of flung."""
    for side, w in ((1.0, window(t, NECK_TUCK)),):
        for bones, down, aside in ((("Neck", "Head"), NECK_DOWN, NECK_ASIDE), (("Head",), HEAD_DOWN, HEAD_ASIDE)):
            parent = delta[PARENT[bones[0]]]
            r = bl.qmul(turn_in(parent, (0, 0, 1), -aside * w), turn_in(parent, (1, 0, 0), down * w))
            for n in bones: delta[n] = qnorm(bl.qmul(r, delta[n]))
    w = window(t, LEG_TUCK)
    for s in ("Left", "Right"):
        chain = [s + "UpperLeg", s + "LowerLeg", s + "Foot", s + "Toes"]
        r = turn_in(delta["Hips"], (1, 0, 0), -HIP_FOLD * w)
        for n in chain: delta[n] = qnorm(bl.qmul(r, delta[n]))
        v = bl.qrot(qconj(delta[chain[0]]), bl.qrot(delta[chain[1]], np.broadcast_to(rest_points()[s + "Foot"] - rest_points()[s + "LowerLeg"], (len(t), 3))))
        flex = np.degrees(np.arctan2(-v[:, 2], -v[:, 1]))
        r = turn_in(delta[chain[0]], (1, 0, 0), np.maximum(0, KNEE_AT_LEAST - flex) * w)
        for n in chain[1:]: delta[n] = qnorm(bl.qmul(r, delta[n]))


FINGERS = 0.16                              # wrist to finger tips
WRIST_STEP = 30.0                           # degrees a hand turns in a frame at most


def fingers(side):
    """From the wrist to the finger tips in the T-pose: straight on from the forearm."""
    d = np.array(DRIVER[side + "Hand"][0]) - np.array(DRIVER[side + "LowerArm"][0])
    return d / np.linalg.norm(d) * FINGERS


def flat_hands(pelvis, delta):
    """A hand on the ground lies on it: the capture has no fingers to stop the wrist where they touch."""
    pos = skeleton(pelvis, delta)
    for s in ("Left", "Right"):
        along = bl.qrot(delta[s + "Hand"], np.broadcast_to(fingers(s), pelvis.shape)) / FINGERS
        up = np.clip((0.015 - pos[s + "Hand"][:, 1]) / FINGERS, -1.0, 0.9)         # the least the fingers may point up
        need = np.maximum(0, np.arcsin(up) - np.arcsin(np.clip(along[:, 1], -1, 1)))
        # flat toward where they point already, and forward where they point straight down
        head = bl.smooth(along * [1, 0, 1], 3.0) + [0, 0, 0.35]
        head /= np.linalg.norm(head, axis=1, keepdims=True)
        rise = np.maximum(up, np.minimum(along[:, 1], 0.9))
        to = head * np.sqrt(1 - rise ** 2)[:, None]; to[:, 1] = rise
        weight = bl_smooth01(need / 0.35)
        weight = np.maximum(bl.smooth(weight, 2.0), weight)
        full = np.array([qfromto(a, b) for a, b in zip(along, to)])
        q = qnorm(full * weight[:, None] + np.array([1.0, 0, 0, 0]) * (1 - weight[:, None]))
        hand = continuous(qnorm(bl.qmul(q, delta[s + "Hand"])))
        for order in (range(1, len(hand)), range(len(hand) - 2, -1, -1)):          # no snap of the wrist: at most this a frame
            prev = -1 if order.step > 0 else 1
            for i in order:
                a = angle(hand[i], hand[i + prev])
                if a > WRIST_STEP:
                    near = hand[i] if (hand[i] * hand[i + prev]).sum() >= 0 else -hand[i]
                    hand[i] = qnorm(hand[i + prev] + (near - hand[i + prev]) * (WRIST_STEP / a))
        delta[s + "Hand"] = continuous(hand)


def bl_smooth01(x): x = np.clip(x, 0, 1); return x * x * (3 - 2 * x)


def write(out, pelvis, delta):
    frames = len(pelvis)
    with open(out, "wb") as f:
        f.write(b"LR2F"); f.write(struct.pack("<4if", 1, RATE, frames, len(BONES), SECONDS))
        for n in BONES:                                        # turns of the T-pose, as Unity keeps them: x, y, z, w
            w, x, y, z = qnorm(np.array(DRIVER[n][1], float))
            f.write(struct.pack("<4f", x, y, z, w))
        for i in range(frames):
            f.write(struct.pack("<3f", *pelvis[i]))
            for n in BONES:
                w, x, y, z = delta[n][i]
                f.write(struct.pack("<4f", x, y, z, w))


def angle(a, b): return np.degrees(2 * np.arccos(np.clip(np.abs((a * b).sum(-1)), -1, 1)))


def report(pelvis, delta):
    pos = skeleton(pelvis, delta)
    step = {n: angle(delta[n][1:], delta[n][:-1]) for n in BONES}
    local = {n: angle(bl.qmul(qconj(delta[PARENT[n]]), delta[n])[1:], bl.qmul(qconj(delta[PARENT[n]]), delta[n])[:-1]) for n in BONES[1:]}
    worst = max(BONES, key=lambda n: step[n].max()); wl = max(local, key=lambda n: local[n].max())
    print(f"largest turn in one 60 fps frame: {step[worst].max():.1f} deg ({worst}, frame {step[worst].argmax()}), against the parent {local[wl].max():.1f} deg ({wl})")
    low = lowest(pos)
    joints = min(pos, key=lambda n: pos[n][:, 1].min())
    print(f"floor: flesh from {low.min()*100:.1f} to {low.max()*100:.1f} cm; lowest joint {joints} {pos[joints][:,1].min()*100:.1f} cm")
    print(f"pelvis height start {pelvis[0,1]:.2f} min {pelvis[:,1].min():.2f} end {pelvis[-1,1]:.2f}; head joint start {pos['Head'][0,1]:.2f} min {pos['Head'][:,1].min():.2f} end {pos['Head'][-1,1]:.2f}; largest pelvis step {np.abs(np.diff(pelvis[:,1])).max()*100:.1f} cm")
    for s in ("Left", "Right"):
        # knee: the shin folds backward about the thigh's own right axis; elbow: the angle between the two parts of the arm
        t = bl.qrot(qconj(delta[s + "UpperLeg"]), pos[s + "Foot"] - pos[s + "LowerLeg"])
        flex = np.degrees(np.arctan2(-t[:, 2], -t[:, 1]))
        off = np.degrees(np.arcsin(np.clip(t[:, 0] / np.linalg.norm(t, axis=1), -1, 1)))
        u = pos[s + "LowerArm"] - pos[s + "UpperArm"]; l = pos[s + "Hand"] - pos[s + "LowerArm"]
        e = np.degrees(np.arccos(np.clip((u * l).sum(1) / np.linalg.norm(u, axis=1) / np.linalg.norm(l, axis=1), -1, 1)))
        ub = bl.qrot(qconj(delta[s + "UpperArm"]), l)
        print(f"{s}: knee flex {flex.min():.0f}..{flex.max():.0f} deg, sideways {off.min():.0f}..{off.max():.0f}; elbow {e.min():.0f}..{e.max():.0f} deg, "
              f"forearm in the upper arm's frame forward(z) {ub[:,2].min():.2f}..{ub[:,2].max():.2f} up(y) {ub[:,1].min():.2f}..{ub[:,1].max():.2f}")
    for s in ("Left", "Right"):
        tip = pos[s + "Hand"] + bl.qrot(delta[s + "Hand"], np.broadcast_to(fingers(s), pelvis.shape))
        print(f"{s} finger tips lowest {tip[:, 1].min()*100:.1f} cm")
    for s in ("LeftUpperArm", "RightUpperArm", "UpperChest", "Hips", "HeadTop"):
        touch = np.where(pos[s][:, 1] - RADIUS[s] < 0.04)[0]
        print(f"on the floor: {s:14s} " + (f"{touch[0]/RATE:.2f}..{touch[-1]/RATE:.2f} s ({len(touch)} frames)" if len(touch) else "never"))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--bvh", required=True); ap.add_argument("--out")
    ap.add_argument("--report", action="store_true"); ap.add_argument("--right", action="store_true", help="keep the captured (right) shoulder")
    a = ap.parse_args()
    pelvis, delta = build(a.bvh, not a.right)
    if a.report: report(pelvis, delta)
    if a.out:
        write(a.out, pelvis, delta)
        print(f"{len(pelvis)} frames, {len(BONES)} bones, {os.path.getsize(a.out)} bytes, {a.out}")


if __name__ == "__main__":
    main()
