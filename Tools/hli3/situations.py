"""Situation breakdown: where does a bot still differ from the player, and in which game situation?

The HLI score and its detector say THAT bot windows differ from the player's. This tool says WHERE: it cuts every
actor's timeline (40 Hz grid) into game situations (just spawned, roaming at a sprint / walk / standing, enemy in
view but not shooting, shooting from the hip / with sights up, reloading, just lost sight of the enemy, just got a
kill, just got hit by an unseen enemy) and measures the same small set of look, movement and key habits inside
each one. One value per (match, actor, situation, measure); the player's match-to-match spread is the yardstick.

  python Tools/hli3/situations.py <bench tag> [<bench tag> ...] [--top 40] [--md <file>] [--min-share 0.02]

For each (situation, measure) it prints the player's mean and SD over matches, the bots' mean over (map, bot), the
separation AUC (0.5 = same, 1.0 or 0.0 = every bot value above / below every player value) per bench tag, and the
share of alive time the situation takes. A gap counts as confirmed only when every tag separates the same way.
Human reference: the sessions played with the current gunplay (data.NEW_GUNPLAY).
"""
from __future__ import annotations

import sys
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from hli3 import data as D  # noqa: E402

HZ = D.GRID_HZ
MIN_FRAMES = int(2.0 * HZ)          # a situation needs 2 s in a match to give a value
SPAWN_S, LOST_S, POSTKILL_S, HURT_S, FIRE_TAIL_S = 1.5, 3.0, 2.0, 1.5, 0.4

SITUATIONS = ["spawn", "roam_sprint", "roam_walk", "roam_still", "see_hold", "fire_hip", "fire_ads", "reload",
              "lost", "postkill", "hurt_unseen"]

LABEL = {
    "spawn": "first 1.5 s after a respawn, no enemy in view",
    "roam_sprint": "no enemy, sprinting",
    "roam_walk": "no enemy, moving without sprint",
    "roam_still": "no enemy, standing",
    "see_hold": "enemy in view, not shooting",
    "fire_hip": "shooting (to 0.4 s after), sights down",
    "fire_ads": "shooting (to 0.4 s after), sights up",
    "reload": "reloading",
    "lost": "first 3 s after losing sight of an enemy",
    "postkill": "first 2 s after a kill, no enemy in view",
    "hurt_unseen": "hit within 1.5 s, attacker not in view",
}


def _since(flag: np.ndarray, t: np.ndarray) -> np.ndarray:
    """Seconds since `flag` was last true (inf before the first time)."""
    last = np.maximum.accumulate(np.where(flag, t, -np.inf))
    return t - last


def label_situations(g: pd.DataFrame) -> np.ndarray:
    """One situation name per grid frame of one actor ('' = dead)."""
    n = len(g)
    t = g["t"].to_numpy(np.float64)
    alive = g["alive"].to_numpy() > 0.5
    vis = g["has_visible_enemy"].to_numpy() > 0.5
    fire = g["is_firing"].to_numpy() > 0.5
    ads = g["is_aiming"].to_numpy() > 0.5
    rel = g["is_reloading"].to_numpy() > 0.5
    spr = g["is_sprinting"].to_numpy() > 0.5
    speed = g["speed"].to_numpy(np.float64)
    kills = g["kills"].to_numpy(np.float64)
    hit_age = g["incoming_hit_age_s"].to_numpy(np.float64) if "incoming_hit_age_s" in g else np.full(n, np.inf)

    since_spawn = _since(alive & ~np.r_[False, alive[:-1]], t)
    since_lost = _since(~vis & np.r_[False, vis[:-1]] & alive, t)
    since_kill = _since(np.r_[0.0, np.diff(kills)] > 0.5, t)
    since_fire = _since(fire, t)
    firing = since_fire < FIRE_TAIL_S

    s = np.full(n, "roam_walk", dtype=object)
    s[speed < 0.5] = "roam_still"
    s[spr & (speed >= 0.5)] = "roam_sprint"
    s[(hit_age >= 0) & (hit_age < HURT_S) & ~vis] = "hurt_unseen"
    s[(since_kill < POSTKILL_S) & ~vis] = "postkill"
    s[(since_lost < LOST_S) & ~vis] = "lost"
    s[vis] = "see_hold"
    s[rel] = "reload"
    s[firing & ~ads] = "fire_hip"
    s[firing & ads] = "fire_ads"
    s[(since_spawn < SPAWN_S) & ~vis & ~firing] = "spawn"
    s[~alive] = ""
    return s


def _runs(on: np.ndarray, idx: np.ndarray) -> list[tuple[int, int]]:
    """Runs of consecutive true frames; a jump in the frame index (the situation was left) also ends a run."""
    out, a = [], None
    for i in range(len(on)):
        brk = i > 0 and idx[i] != idx[i - 1] + 1
        if a is not None and (brk or not on[i]):
            out.append((a, i - 1))
            a = None
        if on[i] and a is None:
            a = i
    if a is not None:
        out.append((a, len(on) - 1))
    return out


def measure(f: pd.DataFrame, idx: np.ndarray) -> dict:
    """Habits inside one situation of one actor in one match. `idx` = the frames' positions in the actor's timeline."""
    aw = np.abs(f["w_yaw"].to_numpy(np.float64))
    w = f["w"].to_numpy(np.float64)
    wp = np.abs(f["w_pitch"].to_numpy(np.float64))
    yaw = f["yaw_u"].to_numpy(np.float64)
    pitch = f["pitch"].to_numpy(np.float64)
    speed = f["speed"].to_numpy(np.float64)
    kx = f["raw_wasd_x"].to_numpy(np.float64)
    ky = f["raw_wasd_y"].to_numpy(np.float64)
    m = {
        "view still (<5 deg/s)": np.mean(w < 5),
        "view slow (5-40 deg/s)": np.mean((aw >= 5) & (aw < 40)),
        "view fast (>120 deg/s)": np.mean(aw >= 120),
        "yaw speed p50": np.median(aw),
        "yaw speed p90": np.percentile(aw, 90),
        "pitch speed mean": np.mean(wp),
        "pitch mean": np.mean(pitch),
        "pitch SD": np.std(pitch),
        "move speed": np.mean(speed),
        "standing": np.mean(speed < 0.5),
        "key forward": np.mean(ky > 0.5),
        "key back": np.mean(ky < -0.5),
        "key strafe only": np.mean((np.abs(kx) > 0.5) & (np.abs(ky) < 0.5)),
        "key none": np.mean((np.abs(kx) < 0.5) & (np.abs(ky) < 0.5)),
        "sprint": np.mean(f["is_sprinting"].to_numpy() > 0.5),
        "sights up": np.mean(f["is_aiming"].to_numpy() > 0.5),
        "crouch": np.mean(f["is_crouching"].to_numpy() > 0.5),
        "lean": np.mean(np.abs(f["lean"].to_numpy(np.float64)) > 0.3) if "lean" in f else np.nan,
    }
    mv = speed > 1.5
    if mv.sum() >= 20:
        run_yaw = np.degrees(np.arctan2(f["vel_x"].to_numpy(np.float64)[mv], f["vel_z"].to_numpy(np.float64)[mv]))
        off = np.abs((yaw[mv] - run_yaw + 180.0) % 360.0 - 180.0)
        m["view off run dir p50"] = np.median(off)
        m["view within 15 deg of run dir"] = np.mean(off < 15)
        m["view over 60 deg off run dir"] = np.mean(off > 60)
    if "err_total_deg" in f:
        e = f["err_total_deg"].to_numpy(np.float64)
        e = e[np.isfinite(e) & (f["has_visible_enemy"].to_numpy() > 0.5)]
        if len(e) >= 20:
            m["aim error p50"] = np.median(e)
            m["aim error p90"] = np.percentile(e, 90)
    # discrete view movements ("pans"): runs above 15 deg/s
    pr = _runs(aw > 15, idx)
    dur = len(f) / HZ
    m["pans per s"] = len(pr) / dur
    if len(pr) >= 4:
        amp = np.array([abs(yaw[b] - yaw[max(a - 1, 0)]) for a, b in pr])
        pd_ = np.array([(b - a + 1) / HZ for a, b in pr])
        m["pan size p50"] = np.median(amp)
        m["pan size p90"] = np.percentile(amp, 90)
        m["pan duration p50"] = np.median(pd_)
        m["pans over 60 deg share"] = np.mean(amp > 60)
    # rests between movements: runs below 5 deg/s
    rr = _runs(w < 5, idx)
    if len(rr) >= 4:
        m["rest duration p50"] = np.median([(b - a + 1) / HZ for a, b in rr])
    # how long a visit to this situation lasts
    ep = _runs(np.ones(len(f), bool), idx)
    m["visit length p50 (s)"] = np.median([(b - a + 1) / HZ for a, b in ep])
    return m


def collect(matches, group: str) -> pd.DataFrame:
    rows = []
    for m in matches:
        try:
            raw = D.load_raw(m)
            g = D.load_grid(m)
        except Exception as ex:  # a match without telemetry
            print(f"skip {m.key}: {ex}", file=sys.stderr)
            continue
        at = D.actor_table(raw)
        ids = set(at.loc[at["group"] == group, "actor_id"].astype(int))
        for aid, ga in g.groupby("actor_id", sort=True):
            if int(aid) not in ids:
                continue
            ga = ga.reset_index(drop=True)
            sit = label_situations(ga)
            n_alive = int((sit != "").sum())
            if n_alive < 20 * HZ:
                continue
            for s in SITUATIONS:
                idx = np.flatnonzero(sit == s)
                rec = {"unit": f"{m.key}/{aid}", "scene": m.scene, "situation": s, "measure": "share of alive time",
                       "value": len(idx) / n_alive}
                rows.append(rec)
                if len(idx) < MIN_FRAMES:
                    continue
                visits = 1 + int(np.sum(np.diff(idx) > 1))
                rows.append({**rec, "measure": "visits per min", "value": visits / (n_alive / HZ / 60.0)})
                for k, v in measure(ga.iloc[idx], idx).items():
                    if v == v:
                        rows.append({**rec, "measure": k, "value": float(v)})
    return pd.DataFrame(rows)


def auc(a: np.ndarray, b: np.ndarray) -> float:
    """P(bot value > player value) + half the ties."""
    if not len(a) or not len(b):
        return float("nan")
    d = b[:, None] - a[None, :]
    return float((np.sum(d > 0) + 0.5 * np.sum(d == 0)) / d.size)


def main(argv):
    tags, top, md, min_share = [], 40, None, 0.02
    it = iter(argv)
    for a in it:
        if a == "--top":
            top = int(next(it))
        elif a == "--md":
            md = next(it)
        elif a == "--min-share":
            min_share = float(next(it))
        else:
            tags.append(a)
    if not tags:
        raise SystemExit(__doc__)
    hm = [m for s in D.NEW_GUNPLAY for m in D.discover_human(s)]
    H = collect(hm, "Human")
    B = {t: collect(D.discover_bench(D.ROOT / "Logs" / f"LR2_HLI3_Tel_{t}", t), "HumanFitted") for t in tags}
    out = []
    hs = H[H.measure == "share of alive time"].groupby("situation")["value"].mean()
    for (s, k), hv in H.groupby(["situation", "measure"]):
        h = hv["value"].to_numpy()
        if len(h) < 5:
            continue
        rec = {"situation": s, "measure": k, "player": h.mean(), "player SD": h.std(ddof=1), "n player": len(h),
               "player share": hs.get(s, 0.0)}
        aucs, bots, ns = [], [], []
        for t in tags:
            b = B[t]
            b = b[(b.situation == s) & (b.measure == k)]["value"].to_numpy() if len(b) else np.array([])
            if len(b) < 5:
                aucs.append(np.nan)
                continue
            aucs.append(auc(h, b))
            bots.append(b.mean())
            ns.append(len(b))
        if not bots or not all(x == x for x in aucs):
            continue
        rec["bot"] = float(np.mean(bots))
        rec["n bot"] = int(np.mean(ns))
        rec["z"] = (rec["bot"] - rec["player"]) / max(rec["player SD"], 1e-9)
        for t, a in zip(tags, aucs):
            rec[f"AUC {t}"] = a
        sep = [abs(a - 0.5) * 2 for a in aucs]
        same_side = all(a > 0.5 for a in aucs) or all(a < 0.5 for a in aucs)
        rec["separation"] = min(sep) if same_side else 0.0
        bs = np.mean([B[t][(B[t].situation == s) & (B[t].measure == "share of alive time")]["value"].mean() for t in tags])
        rec["bot share"] = bs
        out.append(rec)
    R = pd.DataFrame(out)
    R = R[(R["player share"] >= min_share) | (R["bot share"] >= min_share)]
    R = R.sort_values(["separation", "player share"], ascending=False)

    lines = []
    lines.append("Situation shares of alive time (player / bots):")
    for s in SITUATIONS:
        r = R[(R.situation == s) & (R.measure == "share of alive time")]
        if len(r):
            r = r.iloc[0]
            lines.append(f"  {s:12s} {r['player']*100:5.1f} % / {r['bot']*100:5.1f} %   {LABEL[s]}")
    lines.append("")
    lines.append(f"Largest confirmed gaps (separation = 2*|AUC-0.5|, the smaller of {len(tags)} bench run(s); 1.00 = no overlap):")
    lines.append(f"{'situation':12s} {'measure':30s} {'player':>9s} {'(SD)':>8s} {'bots':>9s} {'z':>6s} {'sep':>5s}  share p/b %")
    for _, r in R[R.measure != "share of alive time"].head(top).iterrows():
        lines.append(f"{r['situation']:12s} {r['measure'][:30]:30s} {r['player']:9.3f} {r['player SD']:8.3f} {r['bot']:9.3f} "
                     f"{r['z']:+6.1f} {r['separation']:5.2f}  {r['player share']*100:4.1f}/{r['bot share']*100:4.1f}")
    text = "\n".join(lines)
    print(text)
    if md:
        Path(md).parent.mkdir(parents=True, exist_ok=True)
        R.to_csv(Path(md).with_suffix(".csv"), index=False)
        Path(md).write_text("```\n" + text + "\n```\n", encoding="utf-8")


if __name__ == "__main__":
    main(sys.argv[1:])
