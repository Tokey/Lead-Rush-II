#!/usr/bin/env python3
"""12-22: how the switches from one state to another look in recorded matches, from their pose logs (60 samples a second).

  py -3 Tools/anim/state_log.py <match folder> [...] [--old <match folder> ...] [--bots]

One row for each kind of switch: how often in a minute, and for the 0.4 s after it (median of the windows without a shot of his own
or a hit) the largest change of speed from one sample to the next of the eye in the body, of the gun in the view, of chest and head;
how far the eye goes up or down within 0.27 s and how fast; how far the gun first turns further out before it comes in (after a
respawn; the raise motion itself only comes in, so 0 is right). With --old every number is followed by the one of those matches. --bots: the bots, not the player.
35 minutes of the player from 12-22, before the repair: walk turned round 9 cm and 155 to 187 cm/s, sprint ends eye 225, gun 131 | 380,
head 403, respawn 4 (MK18) to 13 (AK) degrees. What a calm walk shows: eye 154, 5 cm, 55 cm/s, gun 140 | 116, chest 81, head 76.
"""
import argparse, glob, os, sys
import numpy as np
import pandas as pd

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "lr2p"))
import lr2p_read as L

BONES = {"chest": "mixamorig:Spine2", "head": "mixamorig:Head"}
TICKS = ["match_time", "participant_id", "is_human", "alive", "yaw", "pitch", "move_x", "move_y", "is_sprinting", "is_crouching",
         "is_proning", "is_aiming", "ads_eased", "lean", "weapon", "move_state"]


def mul(a, b):
    ax, ay, az, aw = np.moveaxis(a, -1, 0); bx, by, bz, bw = np.moveaxis(b, -1, 0)
    return np.stack([aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx,
                     aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz], -1)


def inv(q): return q * np.array([-1, -1, -1, 1.0])


def rot(q, v):
    u = q[..., :3]; t = 2 * np.cross(u, v)
    return v + q[..., 3:4] * t + np.cross(u, t)


def unit(q): return q / np.maximum(np.linalg.norm(q, axis=-1, keepdims=True), 1e-12)


def vec(q):
    """a turn as a vector in degrees"""
    q = np.where(q[..., 3:4] < 0, -q, q); s = np.linalg.norm(q[..., :3], axis=-1, keepdims=True)
    return np.degrees(np.where(s > 1e-9, q[..., :3] / np.maximum(s, 1e-12) * 2 * np.arctan2(s, q[..., 3:4]), 2 * q[..., :3]))


def look(yaw, pitch):
    y, p = np.radians(yaw) / 2, np.radians(pitch) / 2; z = 0 * y
    return mul(np.stack([z, np.sin(y), z, np.cos(y)], -1), np.stack([np.sin(p), z, z, np.cos(p)], -1))


def seen_from(pos, q, x): return np.concatenate([rot(inv(q), x[:, :3] - pos), unit(mul(inv(q), x[:, 3:7]))], 1)


def poses(actor, version):
    """root, eye, gun, chest and head of a soldier in the world: time and (n, 7) each"""
    out = {k: [] for k in ("t", "root", "eye", "gun", *BONES)}
    for seg, table in sorted(actor["tables"].items()):
        paths, parents = table["paths"], table["parents"]; n = len(paths); last = [p.split("/")[-1] for p in paths]
        guns = [i for i, p in enumerate(paths) if last[i].startswith("LR2_") and last[i].endswith("(Clone)") and "WeaponBone" in p.split("/")[-2:][0]]
        for c in (c for c in actor["chunks"] if c["seg"] == seg):
            raw = L.decode(c, version); done = {}
            with np.errstate(invalid="ignore"): f = raw.view(np.float32).astype(float)      # the words of the flags are no numbers

            def world(i):
                if i not in done:
                    if parents[i] < 0: done[i] = (f[:, 1:4], unit(f[:, 4:8]))
                    else:
                        p, q = world(parents[i]); s = f[:, 17 + 7 * (i - 1):24 + 7 * (i - 1)]
                        done[i] = (p + rot(q, s[:, :3]), unit(mul(q, unit(s[:, 3:7]))))
                return done[i]
            bits = raw[:, 17 + 7 * (n - 1):]; gun = np.full((len(f), 7), np.nan)
            for i in guns:
                on = ((bits[:, i >> 5] >> (i & 31)) & 1).astype(bool)
                if on.any(): gun[on] = np.concatenate(world(i), 1)[on]
            out["t"].append(f[:, 0]); out["root"].append(np.concatenate(world(0), 1)); out["eye"].append(f[:, 8:15]); out["gun"].append(gun)
            for k, name in BONES.items(): out[k].append(np.concatenate(world(last.index(name)), 1) if name in last else np.full((len(f), 7), np.nan))
    order = np.argsort(np.concatenate(out["t"]), kind="stable")
    return {k: np.concatenate(v)[order] for k, v in out.items()}


def switches(g):
    """(time, kind) of one soldier from his ticks"""
    t = g.match_time.values; alive = g.alive.values.astype(bool); found = []

    def edges(v):
        v = np.asarray(v); i = np.where(v[1:] != v[:-1])[0] + 1
        return [(k, v[k]) for k in i if alive[k] and alive[k - 1]]
    for k, on in edges(g.is_sprinting.fillna(0).values): found.append((t[k], "sprint begins" if on else "sprint ends"))
    for k, on in edges(g.is_aiming.fillna(0).values): found.append((t[k], "aim in" if on else "aim out"))
    for k, _ in edges(np.sign(np.round(g.lean.values, 2))): found.append((t[k], "lean"))
    for k, on in edges(g.is_crouching.fillna(0).values): found.append((t[k], "crouch"))
    for k, on in edges(g.is_proning.fillna(0).values): found.append((t[k], "prone"))
    for k, s in edges(g.move_state.values):
        if s == 3: found.append((t[k], "off the ground"))
    for k, _ in edges(pd.factorize(g.weapon)[0]): found.append((t[k], "change of guns"))
    for k in np.where(alive[1:] & ~alive[:-1])[0] + 1: found.append((t[k], "respawn " + str(g.weapon.values[min(k + 6, len(t) - 1)]).replace("LR2_", "").replace("(Clone)", "")))
    move = np.stack([g.move_x.values, g.move_y.values], 1); size = np.linalg.norm(move, axis=1); way = move / np.maximum(size, 1e-6)[:, None]
    still = None; held = None; at = -9.0
    for k in range(1, len(t)):
        if size[k] < 0.01:
            if size[k - 1] >= 0.01: still = t[k]
            continue
        if still is not None and t[k] - still > 0.25 and alive[k]: found += [(still, "walk stops"), (t[k], "walk begins")]
        still = None
        if size[k] < 0.5 or g.move_state.values[k] != 1: held = None; continue
        if held is None: held = (way[k], t[k])
        elif np.dot(held[0], way[k]) < 0.94:
            if np.dot(held[0], way[k]) < -0.86 and t[k] - held[1] > 0.15 and t[k] - at < 0.12:
                low = g.is_crouching.values[k] or g.is_proning.values[k]
                found.append((at, "turned round " + ("crouched" if low else "in the sight" if g.ads_eased.values[k] > 0.7 else "at the hip")))
            held = (way[k], t[k])
        at = t[k]
    return sorted(found)


def match(folder, bots):
    """rows of numbers, one a switch, and the minutes"""
    one = lambda pattern: glob.glob(os.path.join(folder, pattern))[0]
    header, actors, _, _ = L.read(one("Pose_*.lr2p"))
    ticks = pd.read_csv(one("Ticks_*.csv"), usecols=TICKS, low_memory=False); ev = pd.read_csv(one("Events_*.csv"), low_memory=False)
    rows, minutes = [], 0.0
    for who, g in ticks.groupby("participant_id"):
        if bool(g.is_human.iloc[0]) == bots or who not in actors: continue
        g = g.sort_values("match_time"); w = poses(actors[who], header["_version"]); t = w["t"]; minutes += (t[-1] - t[0]) / 60
        i = np.clip(np.searchsorted(g.match_time.values, t - 2e-4), 0, len(g) - 1); yaw, pitch = g.yaw.values[i], g.pitch.values[i]
        body, gaze, root = look(yaw, 0 * yaw), look(yaw, pitch), w["root"][:, :3]
        eye = np.concatenate([seen_from(root, body, w["eye"])[:, :3], seen_from(root, gaze, w["eye"])[:, 3:7]], 1)
        parts = {"eye": eye, "gun": seen_from(w["eye"][:, :3], unit(w["eye"][:, 3:7]), w["gun"]), "chest": seen_from(root, body, w["chest"]), "head": seen_from(root, body, w["head"])}
        dt = np.diff(t, prepend=np.nan); gap = ~((dt > 0) & (dt < 0.045)); step = {}
        for k, x in parts.items():
            v = np.full((len(t), 6), np.nan); v[1:, :3] = (x[1:, :3] - x[:-1, :3]) * 100 / dt[1:, None]; v[1:, 3:] = vec(mul(inv(x[:-1, 3:7]), x[1:, 3:7])) / dt[1:, None]; v[gap] = np.nan
            step[k] = np.full((len(t), 2), np.nan); d = v[1:] - v[:-1]; step[k][1:] = np.stack([np.linalg.norm(d[:, :3], axis=1), np.linalg.norm(d[:, 3:], axis=1)], 1)
        moved = gap | (np.linalg.norm(np.diff(root, axis=0, prepend=root[:1]), axis=1) > 1.0)       # put somewhere else: a respawn
        high = eye[:, 1] * 100; bore = rot(parts["gun"][:, 3:7], np.tile([0, 0, 1.0], (len(t), 1))); turn = np.degrees(np.arctan2(bore[:, 0], bore[:, 2]))
        mine = ev[ev.actor_id == who]; loud = np.sort(np.concatenate([mine[mine.event_type.isin(["SHOT", "GRENADE_THROW", "DAMAGE_TAKEN", "NEAR_MISS"])].match_time.values,
                                                                       ev[(ev.target_id == who) & ev.event_type.isin(["HIT", "DAMAGE_TAKEN", "NEAR_MISS"])].match_time.values]))
        for at, kind in switches(g):
            a, b = np.searchsorted(t, [at - 0.03, at + 0.40])
            if b - a < 12 or moved[a:b].any() and not kind.startswith("respawn"): continue
            if kind.startswith("respawn"): a = max(a, np.searchsorted(t, at - 1e-3))
            k = np.searchsorted(loud, at - 0.15); m = slice(a + 2 if kind.startswith("respawn") else a, b); r = {"kind": kind, "clean": not (k < len(loud) and loud[k] < at + 0.40)}
            with np.errstate(all="ignore"):
                if np.isfinite(step["gun"][m, 0]).sum() < 8: continue
                for p, s in step.items(): r[p + " cm/s"], r[p + " deg/s"] = np.nanmax(s[m], axis=0)
                h = high[a:b]; r["hop cm"] = max(np.ptp(h[q:q + 17]) for q in range(max(1, len(h) - 16))); r["hop cm/s"] = np.nanmax(np.abs(np.diff(h) / dt[a + 1:b]))
                r["swing deg"] = max(0.0, np.nanmax((turn[a:a + 8] - turn[a]) * np.sign(turn[a]))) if kind.startswith("respawn") else np.nan
            rows.append(r)
    return rows, minutes


def table(folders, bots):
    rows, minutes = [], 0.0
    for f in folders: r, m = match(f, bots); rows += r; minutes += m
    r = pd.DataFrame(rows); out = {}
    for kind, g in r.groupby("kind"):
        c = g[g.clean] if g.clean.sum() >= 3 else g
        out[kind] = {"n/min": len(g) / minutes, **{k: c[k].median() for k in SHOWN[1:]}}
    return out, minutes


SHOWN = ["n/min", "eye cm/s", "hop cm", "hop cm/s", "gun cm/s", "gun deg/s", "chest deg/s", "head deg/s", "swing deg"]

if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("matches", nargs="+"); ap.add_argument("--old", nargs="*", default=[]); ap.add_argument("--bots", action="store_true"); a = ap.parse_args()
    new, minutes = table(a.matches, a.bots); old, before = table(a.old, a.bots) if a.old else ({}, 0.0)
    print(f"{'the bots' if a.bots else 'the player'}, {minutes:.1f} minutes" + (f" / before, {before:.1f} minutes" if a.old else ""))
    print(f"{'':28s}" + "".join(f"{c:>14s}" for c in SHOWN))
    for kind in sorted(set(new) | set(old), key=lambda k: -(new.get(k) or old.get(k))["n/min"]):
        cell = lambda d, c: "-" if kind not in d or np.isnan(d[kind][c]) else f"{d[kind][c]:.{2 if c == 'n/min' else 1 if c in ('hop cm', 'swing deg') else 0}f}"
        print(f"{kind:28s}" + "".join(f"{cell(new, c) + ('/' + cell(old, c) if a.old else ''):>14s}" for c in SHOWN))
