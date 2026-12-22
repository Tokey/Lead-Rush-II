#!/usr/bin/env python3
"""
B354: turns captured walking, running, stopping and turning into the leg database of the game.

Source: "The 100STYLE Dataset - Ian Mason", CC BY 4.0, https://ianxmason.github.io/100style (Zenodo record 8127870).
The game needs the legs and the hips only, so every frame becomes 24 numbers in the space of the soldier's own ground point:
how fast that point moves and turns, where the hips are, and for each foot the ball of the foot, its turn, the knee and
whether it stands. The chest, the arms and the gun of the soldier never come from here.

  py -3 Tools/anim/build_legs.py --zip 100STYLE.zip --cuts Frame_Cuts.csv --out Assets/LR2/Resources/LR2/lr2_legs.bytes
"""
import argparse, csv, io, re, struct, sys, zipfile
import numpy as np

STAND, CROUCH = 0, 1
# style, group, moves to take
STYLES = [("Neutral", STAND, None), ("Rushed", STAND, None), ("Angry", STAND, ("FR", "SR", "BR", "TR1")), ("BigSteps", STAND, ("FR", "SR", "BR", "TR1")),
          ("Crouched", CROUCH, None), ("OnToesCrouched", CROUCH, ("FW", "BW", "SW", "TR1"))]
MOVES = ["FW", "FR", "BW", "BR", "SW", "SR", "ID", "TR1", "TR2", "TR3"]
RATE_IN, RATE = 60, 30
COLUMNS = 24


# ---------------------------------------------------------------- BVH
def read_bvh(text):
    head, motion = text.split("MOTION", 1)
    names, parents, offsets, channels, stack, cur = [], [], [], [], [], -1
    end = False
    for line in head.splitlines():
        w = line.split()
        if not w: continue
        if w[0] in ("ROOT", "JOINT"):
            names.append(w[1]); parents.append(cur); offsets.append(None); channels.append([]); cur = len(names) - 1
        elif w[0] == "End": end = True
        elif w[0] == "{":
            stack.append(end)
        elif w[0] == "}":
            if not stack.pop(): cur = parents[cur]
            else: end = False
        elif w[0] == "OFFSET":
            if not (stack and stack[-1]): offsets[cur] = [float(x) for x in w[1:4]]
        elif w[0] == "CHANNELS":
            channels[cur] = w[2:]
    lines = motion.strip().splitlines()
    frames = int(lines[0].split()[1]); dt = float(lines[1].split()[2])
    data = np.fromstring(" ".join(lines[2:2 + frames]), sep=" ", dtype=np.float64).reshape(frames, -1)
    return names, parents, np.array(offsets), channels, data, dt


def qaxis(a, deg):
    r = np.radians(deg) * 0.5; q = np.zeros(deg.shape + (4,)); q[..., 0] = np.cos(r); q[..., 1 + a] = np.sin(r); return q


def qmul(a, b):
    w, x, y, z = np.moveaxis(a, -1, 0); W, X, Y, Z = np.moveaxis(b, -1, 0)
    return np.stack([w*W-x*X-y*Y-z*Z, w*X+x*W+y*Z-z*Y, w*Y-x*Z+y*W+z*X, w*Z+x*Y-y*X+z*W], -1)


def qrot(q, v):
    t = 2 * np.cross(q[..., 1:], v); return v + q[..., :1] * t + np.cross(q[..., 1:], t)


def fk(names, parents, offsets, channels, data):
    pos, rot, c = {}, {}, 0
    for i, n in enumerate(names):
        p = np.tile(offsets[i], (len(data), 1)); q = np.zeros((len(data), 4)); q[:, 0] = 1
        for ch in channels[i]:
            v = data[:, c]; c += 1
            if ch.endswith("position"): p[:, "XYZ".index(ch[0])] = v
            else: q = qmul(q, qaxis("XYZ".index(ch[0]), v))
        if parents[i] >= 0:
            pp, pq = pos[names[parents[i]]], rot[names[parents[i]]]
            p = pp + qrot(pq, p); q = qmul(pq, q)
        pos[n], rot[n] = p, q
    return pos, rot


# ---------------------------------------------------------------- helpers
def smooth(x, sigma):
    r = int(sigma * 4) + 1; k = np.exp(-0.5 * (np.arange(-r, r + 1) / sigma) ** 2); k /= k.sum()
    pad = np.concatenate([np.repeat(x[:1], r, 0), x, np.repeat(x[-1:], r, 0)])
    if x.ndim == 1: return np.convolve(pad, k, "valid")
    return np.stack([np.convolve(pad[:, j], k, "valid") for j in range(x.shape[1])], 1)


def wrap(a): return (a + np.pi) % (2 * np.pi) - np.pi


def yaw_of(v): return np.arctan2(v[:, 0], v[:, 2])


def unyaw(v, yaw):
    """v seen from a frame that is turned by yaw about the vertical (Unity's sense: +yaw turns +z toward +x)."""
    c, s = np.cos(yaw), np.sin(yaw); o = v.copy()
    o[:, 0] = c * v[:, 0] - s * v[:, 2]; o[:, 2] = s * v[:, 0] + c * v[:, 2]; return o


def runs_filter(flag, shortest):
    """Drops contacts and gaps that are shorter than a real one."""
    f = flag.copy()
    for value in (False, True):
        i = 0
        while i < len(f):
            j = i
            while j < len(f) and f[j] == f[i]: j += 1
            if f[i] == value and j - i < shortest and i > 0 and j < len(f): f[i:j] = not value
            i = j
    return f


# ---------------------------------------------------------------- one take
def convert(text, start, stop, rest, leg_target):
    names, parents, offsets, channels, data, dt = read_bvh(text)
    if abs(dt * RATE_IN - 1) > 0.05: raise SystemExit(f"unexpected frame time {dt}")
    pos, rot = fk(names, parents, offsets, channels, data[start:stop])
    # BVH is right handed (x to the actor's left when he looks along +z); Unity is left handed: flip x
    for n in pos: pos[n] = pos[n] * np.array([-1.0, 1.0, 1.0])
    leg = np.median(np.linalg.norm(pos["LeftKnee"] - pos["LeftHip"], axis=1) + np.linalg.norm(pos["LeftAnkle"] - pos["LeftKnee"], axis=1))
    k = leg_target / leg
    for n in pos: pos[n] = pos[n] * k

    side = pos["RightHip"] - pos["LeftHip"]; sh = pos["RightShoulder"] - pos["LeftShoulder"]
    across = side / np.linalg.norm(side, axis=1, keepdims=True) + 0.6 * sh / np.linalg.norm(sh, axis=1, keepdims=True)
    fwd = np.stack([-across[:, 2], np.zeros(len(across)), across[:, 0]], 1)      # right x up, left handed
    fwd /= np.linalg.norm(fwd, axis=1, keepdims=True)
    fwd = smooth(fwd, 9); yaw = np.unwrap(yaw_of(fwd))
    root = smooth(pos["Hips"], 7); root[:, 1] = 0

    vel = unyaw(np.gradient(root, axis=0) * RATE_IN, yaw)
    turn = np.gradient(yaw) * RATE_IN
    out = np.zeros((len(yaw), COLUMNS), np.float64)
    out[:, 0], out[:, 1], out[:, 2] = vel[:, 0], vel[:, 2], turn
    hips = unyaw(pos["Hips"] - root, yaw); out[:, 3:6] = hips
    hyaw = wrap(np.unwrap(yaw_of(np.stack([-side[:, 2], side[:, 1] * 0, side[:, 0]], 1))) - yaw)
    out[:, 6] = hyaw
    out[:, 7] = np.arctan2(side[:, 1], np.hypot(side[:, 0], side[:, 2]))          # right hip up

    for f, name in enumerate(("Left", "Right")):
        ankle, toe, knee, hip = pos[name + "Ankle"], pos[name + "Toe"], pos[name + "Knee"], pos[name + "Hip"]
        d = unyaw(toe - ankle, yaw); size = np.linalg.norm(d, axis=1)
        ball = unyaw(toe - root, yaw)
        c = 8 + f * 8
        out[:, c:c + 3] = ball
        # In a run the foot swings past the vertical, where its direction on the ground turns round or is only noise. The frames
        # in which it lies flat decide; a weak pull toward the way it usually stands carries it over the swing.
        flat = np.hypot(d[:, 0], d[:, 2]) / size; w = np.where((d[:, 2] > 0) & (flat > 0.6), flat ** 4, 0.0) / size
        usual = np.array([(d[:, 0] * w).sum(), (d[:, 2] * w).sum()]); usual /= max(1e-9, np.hypot(*usual))
        fx, fz = smooth(d[:, 0] * w, 4) + 0.12 * usual[0], smooth(d[:, 2] * w, 4) + 0.12 * usual[1]; n = np.maximum(1e-9, np.hypot(fx, fz))
        out[:, c + 3] = np.arctan2(fx, fz)
        out[:, c + 4] = np.arctan2(-d[:, 1], d[:, 0] * fx / n + d[:, 2] * fz / n)  # heel up is positive, more than 90 degrees is possible
        # the knee: how far it swings out of the plane straight ahead
        axis = ankle - hip; axis /= np.linalg.norm(axis, axis=1, keepdims=True)
        out_k = knee - hip; out_k -= axis * (out_k * axis).sum(1, keepdims=True)
        # A leg that is nearly straight has no knee direction, only noise: average over neighbours, weighted by the bend.
        o = unyaw(out_k, yaw); w = np.hypot(o[:, 0], o[:, 2]) ** 2 + 1e-5
        sx, sz = smooth(o[:, 0] * w, 4), smooth(np.maximum(o[:, 2], 0) * w, 4)
        out[:, c + 5] = np.clip(np.arctan2(sx, np.maximum(sz, 1e-9)), -0.7, 0.7)
        speed = np.linalg.norm(np.gradient(smooth(toe, 1.0), axis=0) * RATE_IN, axis=1)
        out[:, c + 6] = speed; out[:, c + 7] = toe[:, 1]
    return out, k


def finish(take, floor, pitch0):
    """Ground height, flat foot and contacts, then 30 frames a second."""
    for f in range(2):
        c = 8 + f * 8
        take[:, c + 1] -= floor[f]; take[:, c + 7] -= floor[f]; take[:, c + 4] -= pitch0[f]
        planted = (take[:, c + 6] < 0.45) & (take[:, c + 7] < 0.05)
        planted = runs_filter(planted, 5)
        take[:, c + 6] = planted; take[:, c + 7] = 0
    return take[::RATE_IN // RATE]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--zip"); ap.add_argument("--cuts", required=True); ap.add_argument("--out", required=True)
    ap.add_argument("--leg", type=float, default=0.80, help="thigh + shin of the soldier in metres")
    ap.add_argument("--report", action="store_true")
    a = ap.parse_args()
    cuts = {r["STYLE_NAME"]: r for r in csv.DictReader(open(a.cuts, encoding="utf8"))}
    z = zipfile.ZipFile(a.zip); files = {n.rsplit("/", 1)[-1]: n for n in z.namelist()}
    takes = []
    for style, group, only in STYLES:
        raw = []
        for m in MOVES:
            if m != "ID" and only and m not in only: continue
            f = files.get(f"{style}_{m}.bvh"); s = cuts[style].get(m + "_START", "N/A")
            if not f or s == "N/A": continue
            t, k = convert(z.read(f).decode("ascii", "replace"), int(s), int(cuts[style][m + "_STOP"]), None, a.leg)
            raw.append((m, t))
        idle = next(t for m, t in raw if m == "ID")
        floor = [min(np.percentile(t[:, 9 + 8 * f], 4) for m, t in raw if m in ("FW", "SW", "BW", "ID", "FR")) for f in range(2)]
        pitch0 = [np.median(idle[:, 12 + 8 * f]) for f in range(2)]
        for m, t in raw:
            if m == "ID" and only: continue
            t = finish(t, floor, pitch0); takes.append((style, m, group, t))
            v = np.hypot(t[:, 0], t[:, 1])
            if a.report:
                print(f"{style:18s} {m:4s} {len(t):6d} fr  scale {k:.4f}  speed p10 {np.percentile(v,10):.2f} p50 {np.median(v):.2f} p90 {np.percentile(v,90):.2f} max {v.max():.2f}"
                      f"  turn p95 {np.degrees(np.percentile(abs(t[:,2]),95)):.0f}  hips y {np.median(t[:,4]):.3f}  stand L {t[:,14].mean():.2f} R {t[:,22].mean():.2f}")
    data = np.concatenate([t for *_, t in takes]).astype(np.float32)
    scale = np.maximum(1e-6, np.abs(data).max(0)) / 32000.0
    with open(a.out, "wb") as f:
        f.write(b"LR2L"); f.write(struct.pack("<5i", 1, RATE, COLUMNS, len(takes), len(data))); f.write(scale.astype("<f4").tobytes())
        at = 0
        for style, m, group, t in takes:
            f.write(struct.pack("<4i", at, len(t), group, MOVES.index(m))); at += len(t)
        f.write(np.round(data / scale).astype("<i2").tobytes())
    print(f"{len(takes)} takes, {len(data)} frames ({len(data)/RATE/60:.1f} minutes), {a.out}")


if __name__ == "__main__":
    main()
