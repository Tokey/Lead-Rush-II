"""Event-locked habits: what the player and the TOKEY FIT bots do in the seconds after a game event.

The HLI v3 measures are medians and shares over 120 s, and its valid mask drops the first 0.5 s of every life, so a
habit that lasts one or two seconds after an event (a respawn, the last shot of a burst, the enemy leaving view, a
kill, a grenade decision) does not move them. This tool cuts the 40 Hz grid around those events and prints the
same numbers for the player (the sessions with the current gunplay) and for each bench tag, side by side.

  python Tools/hli3/episodes.py <bench tag> [<bench tag> ...] [--md <file>]

Sections: spawn orientation, sprint after shots, loss of sight (three classes), grenade timing by fight state,
view moves while firing with the sights up, the seconds after a kill, reloading.
Every number is pooled over all events of the group; n is printed so a thin row can be read as such.
"""
from __future__ import annotations

import sys
from collections import defaultdict
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from hli3 import data as D  # noqa: E402

HZ = int(D.GRID_HZ)
NADE_STATES = ["in view, firing (<0.5 s)", "in view, shot 0.5-1.5 s ago", "in view, no shot 1.5 s+", "out of view <1 s",
               "out of view 1-3 s", "out of view 3-7.5 s", "no contact 7.5 s+"]
LOST_CLASSES = ["lost while firing, sights up", "lost while firing, sights down", "lost, not shooting"]
MOVE_BANDS = [(0, 5), (5, 15), (15, 60), (60, 999)]


def _since(flag, t):
    return t - np.maximum.accumulate(np.where(flag, t, -np.inf))


def _first(cond, default=np.nan):
    k = np.flatnonzero(cond)
    return k[0] / HZ if len(k) else default


def collect(matches, group):
    L = defaultdict(list)      # lists of samples
    S = defaultdict(float)     # sums (seconds, counts)
    for m in matches:
        try:
            raw = D.load_raw(m)
            g = D.load_grid(m)
        except Exception as ex:  # a match without telemetry
            print(f"skip {m.key}: {ex}", file=sys.stderr)
            continue
        at = D.actor_table(raw)
        ids = set(at.loc[at["group"] == group, "actor_id"].astype(int))
        ev = raw["events"]
        nades = ev[ev["event_type"] == "GRENADE_THROW"]
        for aid, a in g.groupby("actor_id"):
            if int(aid) not in ids:
                continue
            a = a.reset_index(drop=True)
            n = len(a)
            t = a["t"].to_numpy(np.float64)
            alive = a["alive"].to_numpy() > 0.5
            vis = a["has_visible_enemy"].to_numpy() > 0.5
            fire = a["is_firing"].to_numpy() > 0.5
            ads = a["is_aiming"].to_numpy() > 0.5
            spr = a["is_sprinting"].to_numpy() > 0.5
            rel = a["is_reloading"].to_numpy() > 0.5
            speed = a["speed"].to_numpy(np.float64)
            wy = a["w_yaw"].to_numpy(np.float64)
            aw = np.abs(wy)
            yaw = a["yaw_u"].to_numpy(np.float64)
            kx = a["raw_wasd_x"].to_numpy(np.float64)
            ky = a["raw_wasd_y"].to_numpy(np.float64)
            dist = a["nearest_enemy_dist"].to_numpy(np.float64)
            kills = a["kills"].to_numpy(np.float64)
            fwd = ky > 0.5
            strafe = (np.abs(kx) > 0.5) & (np.abs(ky) < 0.5)
            nokey = (np.abs(kx) < 0.5) & (np.abs(ky) < 0.5)
            kill_now = np.r_[0.0, np.diff(kills)] > 0.5
            s_fire, s_vis, s_kill = _since(fire, t), _since(vis, t), _since(kill_now, t)
            S["alive_s"] += alive.sum() / HZ

            # ---- spawn orientation: no enemy in view and no shot in the first 1.5 s of the life
            for s in np.flatnonzero(alive & ~np.r_[False, alive[:-1]]):
                e = s + int(3.0 * HZ)
                if e >= n or not alive[s:s + int(1.5 * HZ)].all() or vis[s:s + int(1.5 * HZ)].any() or fire[s:s + int(1.5 * HZ)].any():
                    continue
                k0 = s + 3      # the respawn itself moves the view and the body; the first 3 grid frames (0.075 s) are that jump
                L["spawn_turn"].append(_first(aw[k0:e] > 30) + 3 / HZ)
                L["spawn_step"].append(_first(speed[k0:e] > 1.0) + 3 / HZ)
                h = slice(k0, s + int(0.5 * HZ))
                L["spawn_still"].append(np.mean(aw[h] < 5))
                L["spawn_nokey"].append(np.mean(nokey[h]))

            # ---- sprint after shots
            tail = alive & ~fire & (s_fire < 0.4) & ~ads
            S["tail_hip_s"] += tail.sum() / HZ
            S["tail_hip_spr_s"] += (tail & spr).sum() / HZ
            st = np.flatnonzero(spr & ~np.r_[False, spr[:-1]] & alive)
            L["sprint_delay"] += [s_fire[i] for i in st if s_fire[i] < 5]

            # ---- loss of sight (a view of 0.3 s+ ends, no kill just before, the enemy stays away 1 s+, alive 3 s after)
            run = 0
            H3 = int(3 * HZ)
            for i in range(1, n - H3):
                run = run + 1 if vis[i - 1] else 0
                if not (vis[i - 1] and not vis[i] and run >= int(0.3 * HZ)):
                    continue
                if s_kill[i] <= 0.3 or not alive[i:i + H3].all() or vis[i:i + HZ].any():
                    continue
                c = 0 if (s_fire[i - 1] < 0.4 and ads[i - 1]) else (1 if s_fire[i - 1] < 0.4 else 2)
                dy = np.abs(yaw[i:i + H3] - yaw[i - 1])
                L[f"lost{c}_move5"].append(_first(dy > 5, np.inf))
                L[f"lost{c}_yaw05"].append(dy[int(0.5 * HZ)])
                for lab, sl in (("a", slice(i, i + int(0.5 * HZ))), ("b", slice(i + int(0.5 * HZ), i + HZ))):
                    for nm, arr in (("fwd", fwd), ("strafe", strafe), ("nokey", nokey), ("sprint", spr), ("fire", fire)):
                        L[f"lost{c}_{lab}_{nm}"].append(np.mean(arr[sl]))

            # ---- grenades: the fight state a quarter second before the release
            st7 = np.full(n, 6)
            st7[~vis & (s_vis <= 7.5)] = 5
            st7[~vis & (s_vis <= 3)] = 4
            st7[~vis & (s_vis <= 1)] = 3
            st7[vis] = 2
            st7[vis & (s_fire < 1.5)] = 1
            st7[vis & (s_fire < 0.5)] = 0
            for k in range(7):
                S[f"nade_t{k}"] += np.sum(alive & (st7 == k)) / HZ
            prev = None
            for te in np.sort(nades.loc[nades["actor_id"].astype(int) == int(aid), "match_time"].to_numpy(np.float64)):
                i = int(np.clip(np.searchsorted(t, te), 0, n - 1))
                j = max(0, i - int(0.25 * HZ))
                S[f"nade_n{st7[j]}"] += 1
                S["nade_n"] += 1
                L["nade_sprint"].append(float(spr[j]))
                L["nade_still"].append(float(speed[j] < 0.5))
                L["nade_double"].append(float(prev is not None and te - prev < 1.5))
                if vis[j]:
                    L["nade_dist"].append(dist[j])
                prev = te

            # ---- view moves (runs above 15 deg/s) that start while firing with the sights up, to 0.4 s after
            fa = alive & ads & (s_fire < 0.4)
            S["fa_s"] += fa.sum() / HZ
            on = aw > 15
            starts = np.flatnonzero(on & ~np.r_[False, on[:-1]] & fa)
            for i in starts:
                j = i
                while j + 1 < n and on[j + 1] and alive[j + 1]:
                    j += 1
                amp = abs(yaw[j] - yaw[max(i - 1, 0)])
                for b, (lo, hi) in enumerate(MOVE_BANDS):
                    if lo <= amp < hi:
                        S[f"fa_m{b}"] += 1

            # ---- after a kill: no enemy in view 0.2 s later, alive for 2 s
            for i in np.flatnonzero(kill_now):
                e = i + int(2.0 * HZ)
                if e >= n or not alive[i:e].all() or vis[i + int(0.2 * HZ):i + int(1.0 * HZ)].any():
                    continue
                dy = np.abs(yaw[i:e] - yaw[i])
                L["kill_move15"].append(_first(dy > 15, np.inf))
                L["kill_yaw1"].append(dy[HZ])
                sl = slice(i, i + HZ)
                for nm, arr in (("fwd", fwd), ("strafe", strafe), ("nokey", nokey), ("sprint", spr), ("reload", rel), ("ads", ads)):
                    L[f"kill_{nm}"].append(np.mean(arr[sl]))

            # ---- reloading
            r = alive & rel
            S["rel_s"] += r.sum() / HZ
            S["rel_nokey_s"] += (r & nokey).sum() / HZ
            S["rel_still_s"] += (r & (speed < 0.5)).sum() / HZ
            S["rel_spr_s"] += (r & spr).sum() / HZ
            if r.sum() > 20:
                L["rel_w50"].append(np.median(aw[r]))
    return L, S


def _q(v, ps, fmt="{:.2f}", cap=None):
    v = np.asarray(v, dtype=float)
    v = v[~np.isnan(v)]
    if not len(v):
        return "-"
    out = []
    for p in ps:
        x = np.percentile(v, p)       # inf = "did not happen inside the window"
        out.append("never" if not np.isfinite(x) else fmt.format(x))
    return "/".join(out)


def _mean(v, fmt="{:.2f}"):
    v = np.asarray(v, dtype=float)
    v = v[np.isfinite(v)]
    return fmt.format(v.mean()) if len(v) else "-"


def rows(L, S):
    mins = max(S["alive_s"] / 60.0, 1e-9)
    R = []
    add = lambda sec, lab, val: R.append((sec, lab, val))
    add("spawn", "respawns with no enemy in view (n)", f"{len(L['spawn_turn'])}")
    add("spawn", "first view turn over 30 deg/s, s (p25/50/75)", _q(L["spawn_turn"], (25, 50, 75)))
    add("spawn", "first step, s (p25/50/75)", _q(L["spawn_step"], (25, 50, 75)))
    add("spawn", "view still share of the first 0.5 s", _mean(L["spawn_still"]))
    add("spawn", "no key share of the first 0.5 s", _mean(L["spawn_nokey"]))
    add("sprint", "sprint flag in the 0.4 s after a hip burst", f"{S['tail_hip_spr_s'] / max(S['tail_hip_s'], 1e-9):.3f}")
    sd = np.asarray(L["sprint_delay"], dtype=float)
    add("sprint", "sprint starts within 5 s of a shot, per min", f"{len(sd) / mins:.1f}")
    add("sprint", "delay from the last shot to the sprint, s (p10/25/50)", _q(sd, (10, 25, 50)))
    add("sprint", "share of those delays under 0.4 s", f"{np.mean(sd < 0.4):.2f}" if len(sd) else "-")
    for c, name in enumerate(LOST_CLASSES):
        add("lost", f"{name} (n)", f"{len(L[f'lost{c}_move5'])}")
        add("lost", f"{name}: view first moves over 5 deg, s (p25/50/75)", _q(L[f"lost{c}_move5"], (25, 50, 75)))
        add("lost", f"{name}: yaw moved by 0.5 s, deg (p50/75)", _q(L[f"lost{c}_yaw05"], (50, 75), "{:.0f}"))
        for lab, span in (("a", "0-0.5 s"), ("b", "0.5-1 s")):
            add("lost", f"{name}: {span} forward / strafe / no key / sprint / fire",
                " ".join(_mean(L[f"lost{c}_{lab}_{nm}"]) for nm in ("fwd", "strafe", "nokey", "sprint", "fire")))
    add("grenade", "throws per min alive (n)", f"{S['nade_n'] / mins:.2f} ({S['nade_n']:.0f})")
    for k, name in enumerate(NADE_STATES):
        add("grenade", f"throws per min spent: {name}", f"{S[f'nade_n{k}'] / max(S[f'nade_t{k}'] / 60.0, 1e-9):.2f} ({S[f'nade_n{k}']:.0f})")
    add("grenade", "second throw within 1.5 s (share of throws)", _mean(L["nade_double"]))
    add("grenade", "sprinting / standing at the decision", f"{_mean(L['nade_sprint'])} / {_mean(L['nade_still'])}")
    add("grenade", "distance when the enemy is in view, m (p25/50/75)", _q(L["nade_dist"], (25, 50, 75), "{:.0f}"))
    fam = max(S["fa_s"] / 60.0, 1e-9)
    add("fire, sights up", "share of alive time", f"{S['fa_s'] / max(S['alive_s'], 1e-9):.3f}")
    add("fire, sights up", "view moves per min by size: 0-5 / 5-15 / 15-60 / 60+ deg",
        " / ".join(f"{S[f'fa_m{b}'] / fam:.1f}" for b in range(len(MOVE_BANDS))))
    add("after a kill", "kills with no enemy in view after (n)", f"{len(L['kill_move15'])}")
    add("after a kill", "view first moves over 15 deg, s (p25/50/75)", _q(L["kill_move15"], (25, 50, 75)))
    add("after a kill", "yaw moved by 1 s, deg (p50/75)", _q(L["kill_yaw1"], (50, 75), "{:.0f}"))
    add("after a kill", "first second: forward / strafe / no key / sprint / reload / sights up",
        " ".join(_mean(L[f"kill_{nm}"]) for nm in ("fwd", "strafe", "nokey", "sprint", "reload", "ads")))
    rs = max(S["rel_s"], 1e-9)
    add("reload", "share of alive time", f"{S['rel_s'] / max(S['alive_s'], 1e-9):.3f}")
    add("reload", "no key / standing / sprint share", f"{S['rel_nokey_s'] / rs:.2f} / {S['rel_still_s'] / rs:.2f} / {S['rel_spr_s'] / rs:.2f}")
    add("reload", "yaw speed p50, deg/s (mean over actors)", _mean(L["rel_w50"], "{:.1f}"))
    return R


def main(argv):
    tags, md = [], None
    it = iter(argv)
    for x in it:
        if x == "--md":
            md = next(it)
        else:
            tags.append(x)
    if not tags:
        raise SystemExit(__doc__)
    cols = [("player", rows(*collect([m for s in D.NEW_GUNPLAY for m in D.discover_human(s)], "Human")))]
    for tg in tags:
        cols.append((tg, rows(*collect(D.discover_bench(D.ROOT / "Logs" / f"LR2_HLI3_Tel_{tg}", tg), "HumanFitted"))))
    labw = max(len(r[1]) for r in cols[0][1]) + 2
    colw = [max(len(name), max(len(r[2]) for r in rr)) + 2 for name, rr in cols]
    lines = ["".ljust(labw) + "".join(name.rjust(w) for (name, _), w in zip(cols, colw))]
    sec = None
    for i, (s, lab, _) in enumerate(cols[0][1]):
        if s != sec:
            sec = s
            lines.append(f"[{s}]")
        lines.append(("  " + lab).ljust(labw) + "".join(rr[i][2].rjust(w) for (_, rr), w in zip(cols, colw)))
    text = "\n".join(lines)
    print(text)
    if md:
        Path(md).parent.mkdir(parents=True, exist_ok=True)
        Path(md).write_text("```\n" + text + "\n```\n", encoding="utf-8")


if __name__ == "__main__":
    main(sys.argv[1:])
