"""The evaluation of the player's sitting of 2026-12-22 against HLI v3, step by step as fixed in
Docs/Research/HLI_v3/NEW_SITTING_PLAN_2026-12-22.md. Nothing here changes HLI v3 or v3.1: both references are read frozen.

    py -3 Tools/hli3/new_sitting.py take       which matches count and which are held out -> sitting_2026-12-22.json (no score is computed)
    py -3 Tools/hli3/new_sitting.py score      the matches that are not held out, on the frozen references of v3 and v3.1
    py -3 Tools/hli3/new_sitting.py shift      every measure, new against old, in tolerances: MK18 only and all guns
    py -3 Tools/hli3/new_sitting.py detector   can a classifier tell this sitting from the three old ones?
    py -3 Tools/hli3/new_sitting.py open       what only this log can answer: aim line, trigger release, strafe keys, mouse counts, respawn
    py -3 Tools/hli3/new_sitting.py only7      four things schema 7 can time: recoil answer, sight to shot, crosshair on body to shot, near misses; player and bots
    py -3 Tools/hli3/new_sitting.py guns       the player gun by gun
    py -3 Tools/hli3/new_sitting.py newref     a reference with this sitting in it, under a new name (v3.2), and the shipped benches on it
    py -3 Tools/hli3/new_sitting.py last       the held out matches, once, on the frozen references and on v3.2

--bench <folder in Logs>   with only7: the same measures of a bench (schema 7)
--standin nda4   uses an old session in place of the new one, to test this script. Its numbers mean nothing: that session is in the
                 references already.
"""
from __future__ import annotations

import os
os.environ.setdefault("OMP_NUM_THREADS", "2")

import argparse
import datetime as dt
import json
import pickle
import subprocess
import sys
import warnings
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
warnings.filterwarnings("ignore")

from hli3 import data as D, features as F, presses as PR, score as S, v31 as V  # noqa: E402
import telemetry_schema as TS  # noqa: E402

NAME = "s1222"
FROM = "2026-12-22T20:14:00"                       # UTC: the plan was written then; nothing older belongs to this sitting
UNTIL = "2026-12-24T00:00:00"
LIST = D.ROOT / "Docs" / "Research" / "HLI_v3" / "sitting_2026-12-22.json"
OUT = D.ROOT / "Logs" / "HLI3_sitting_1222"
FROZEN_V3 = D.CACHE / "calibration_b8ea45c903-46b6df_f5.pkl"
WEIGHT = 2.0                                       # of this sitting in v3.2 (user 12-22 16:11: "more priority to latest match"); the 12-07 and 12-10 sittings have 1, the oldest 0.5
MK18 = 0.9                                         # share of the time a segment or window must hold the MK18
STANDIN = None
BENCH = None
PLAN = "1222"                                      # the recording plan accept_match.py checks (v34.py sets "1224" on its own copy)
PLAN_DOC = "NEW_SITTING_PLAN_2026-12-22.md"


# ---------------------------------------------------------------------------------------------------- which matches

def _folders():
    for root in (D.BUILD_LOGS, D.BUILD_LOGS.parent / "Skirmish"):
        for meta in sorted(root.glob("*/match_*/Meta_*.json")) if root.is_dir() else []:
            m = json.loads(meta.read_text(encoding="utf-8-sig"))
            if FROM <= str(m.get("startedUtc") or "")[:19] < UNTIL:
                yield str(m["startedUtc"]), meta.parent, m


def cmd_take(a):
    rows = []
    for started, folder, meta in sorted(_folders(), key=lambda r: r[0]):
        p = subprocess.run([sys.executable, "-X", "utf8", str(Path(__file__).with_name("accept_match.py")), str(folder), "--plan" if PLAN == "1222" else "--plan" + PLAN, "--json"],
                           capture_output=True, text=True, encoding="utf-8")
        try:
            r = json.loads(p.stdout)
        except ValueError:
            r = {"fail": ["the checker gave no answer: " + p.stderr[-200:]], "warn": []}
        st = r.get("stats") or {}
        rows.append({"folder": f"{folder.parent.name}/{folder.name}", "root": folder.parent.parent.name, "started": started[:19],
                     "map": meta.get("scene"), "verdict": {0: "accept", 1: "review", 2: "reject"}.get(p.returncode, "reject"),
                     "fail": r.get("fail", []), "warn": r.get("warn", []), "gun": st.get("weapon_main"), "gun_share": st.get("weapon_main_share"),
                     "hz": st.get("hz"), "turn_p99": st.get("turn_p99"), "kills": st.get("kills"), "deaths": st.get("deaths"),
                     "accuracy": st.get("acc"), "accepted": p.returncode in (0, 1), "held_out": False})
    # a match under review is taken unless a person writes its number into "refused" by cause, never by score
    old = json.loads(LIST.read_text(encoding="utf-8")) if LIST.exists() else {}
    refused, admitted = old.get("refused", {}), old.get("admitted", {})
    for r in rows:
        if r["folder"] in refused:
            r["accepted"] = False
        if r["folder"] in admitted:              # refused by a rule of the plan only; taken by a person, with the cause written down
            r["accepted"] = True
    for scene in sorted({r["map"] for r in rows}):
        mine = [r for r in rows if r["map"] == scene and r["accepted"]]
        if len(mine) >= 2:
            mine[1]["held_out"] = True
    LIST.write_text(json.dumps({"written": dt.datetime.now().strftime("%Y-%m-%d %H:%M"), "rule": "the second accepted match on each map, in the order "
                                f"of recording, is held out ({PLAN_DOC})", "refused": refused, "admitted": admitted, "matches": rows}, indent=1) + "\n",
                    encoding="utf-8", newline="\n")
    for i, r in enumerate(rows, 1):
        print(f"{i:2d} {r['map']:15s} {r['verdict']:6s} {'HELD OUT' if r['held_out'] else 'used' if r['accepted'] else 'left out':8s} {str(r['gun']):22s} "
              f"{r['gun_share']}  {r['hz']} Hz  turn {r['turn_p99']}  {'; '.join(r['fail'] + r['warn'])[:150]}")
    print(f"{sum(r['accepted'] for r in rows)} accepted, {sum(r['held_out'] for r in rows)} held out")


def matches(held: bool = False) -> list:
    if STANDIN:
        ms = D.discover_human(STANDIN)
        second = {}
        for m in ms:
            second.setdefault(m.scene, []).append(m)
        out = {v[1].key for v in second.values() if len(v) >= 2}
        return [m for m in ms if (m.key in out) == held]
    if not LIST.exists():
        raise SystemExit("run 'take' first")
    D.HUMAN_SESSIONS.setdefault(NAME, {"weight": 1.0, "gunplay": "v12.22"})
    out = []
    for i, r in enumerate(json.loads(LIST.read_text(encoding="utf-8"))["matches"], 1):
        if r["accepted"] and r["held_out"] == held:
            folder = D.BUILD_LOGS.parent / r["root"] / r["folder"]
            out.append(D.make_match(NAME, "human_session", i, TS.find_meta(folder), None, folder.name))
    return out


def _each(ms, fn):
    parts = []
    for m in ms:
        try:
            df = fn(m)
        except Exception as ex:                    # named, never dropped without a word
            print(f"  ! {m.key} {m.scene}: {type(ex).__name__}: {ex}", flush=True)
            continue
        if len(df):
            parts.append(df)
    return pd.concat(parts, ignore_index=True) if parts else pd.DataFrame()


def human(df):
    return df[df["group"] == "Human"].reset_index(drop=True) if len(df) else df


def frozen():
    return pickle.load(open(FROZEN_V3, "rb")), V.calibration()


# ---------------------------------------------------------------------------------------------------- guns of windows

def window_guns(m) -> pd.DataFrame:
    """Share of the MK18 in every 10 s window, in the order of score.window_features."""
    p = D._cache_dir(m) / "window_guns.parquet"
    if p.exists():
        return pd.read_parquet(p)
    names = D.load_raw(m)["codes"].get("weapon", [])
    is18 = np.array(["mk18" in str(n).lower() for n in names] + [False])
    rows, n = [], int(S.WINDOW_S * F.HZ)
    for aid, a in D.load_grid(m).groupby("actor_id"):
        idx, t = np.flatnonzero(a["valid"].to_numpy()), a["t"].to_numpy()
        gun = is18[a["weapon_code"].to_numpy().astype(int)]
        for k in range(0, idx.size - n + 1, n):
            sl = idx[k:k + n]
            if t[sl[-1]] - t[sl[0]] > 2.5 * S.WINDOW_S:
                continue
            rows.append((int(aid), float(gun[sl].mean())))
    out = pd.DataFrame(rows, columns=["actor_id", "mk18"])
    out.to_parquet(p, index=False)
    return out


def windows(ms) -> pd.DataFrame:
    def one(m):
        w = V.windows(m).reset_index(drop=True)
        g = window_guns(m)
        g = g[g["actor_id"].isin(set(w["actor_id"]))].reset_index(drop=True)
        if len(g) != len(w) or (g["actor_id"].to_numpy() != w["actor_id"].to_numpy()).any():
            raise ValueError(f"{len(w)} windows but {len(g)} gun shares")
        return w.assign(mk18=g["mk18"].to_numpy())
    return human(_each(ms, one))


def no_gun(W):
    return W.drop(columns=["mk18"])


# ---------------------------------------------------------------------------------------------------- steps

def _table(rows, cols):
    print(pd.DataFrame(rows, columns=cols).to_string(index=False))


def score_matches(ms, label):
    c3, c31 = frozen()
    A = human(_each(ms, F.load_features))
    B = human(_each(ms, V.extract_match))
    if not len(A):
        raise SystemExit("no match could be read")
    A["v3"] = S.score_segments(c3["ref1"], A, c3["cal1"].q90)["HLI_seg"].to_numpy()
    sb = V.segment_scores(c31, B)
    B["v31"], B["v31_worst"] = sb["HLI_seg_nogate"].to_numpy(), sb[[c for c in sb if c.startswith("S_")]].idxmin(axis=1).to_numpy()
    rows = []
    for m in ms:
        a, b = A[A["match"] == m.key], B[B["match"] == m.key]
        rows.append((m.key, m.scene, round(a["v3"].mean(), 1), round(b["v31"].mean(), 1), round(float(b["mk18_share"].mean()), 2) if len(b) else None,
                     b["v31_worst"].mode().iloc[0] if len(b) else None))
    _table(rows, ["match", "map", "v3", "v3.1 parts", "MK18", "lowest domain"])
    old3, old31 = c3["loo1"].groupby("match")["HLI_seg"].mean(), c31["loo"].groupby("match")["HLI_seg_nogate"].mean()
    mk = B["mk18_share"] >= MK18
    res = {"label": label, "matches": len(ms), "v3_mean": round(float(A.groupby("match")["v3"].mean().mean()), 2),
           "v3_old_loo_mean": round(float(old3.mean()), 2), "v3_old_match_sd": round(float(old3.std()), 2),
           "v31_parts_mean": round(float(B.groupby("match")["v31"].mean().mean()), 2), "v31_old_loo_mean": round(float(old31.mean()), 2),
           "v31_old_match_sd": round(float(old31.std()), 2),
           "v31_parts_mk18": round(float(B.loc[mk, "v31"].mean()), 2) if mk.any() else None, "mk18_segments": int(mk.sum()), "segments": len(B)}
    print(json.dumps(res, indent=1))
    if res["v3_mean"] < 88:
        print("UNDER 88: something else than the player changed. Find it before anything joins a reference.")
    keep(f"score_{label}", {**res, "table": rows})
    return A, B


def cmd_score(a):
    score_matches(matches(), "used")


def cmd_shift(a):
    _, c31 = frozen()
    ref = c31["ref"]
    new = human(_each(matches(), V.extract_match))
    # old matches scored without themselves: the honest spread of one match of his
    oz = c31["loo"]
    old_raw = c31["H"]
    out = []
    zn = ref.z(new)
    mk = (new["mk18_share"] >= MK18).to_numpy()
    for f in ref.spec.index:
        if f not in zn or "z_" + f not in oz:
            continue
        o = oz.groupby("match")["z_" + f].median().dropna()
        row = {"measure": f, "domain": f[0], "gunplay": bool(ref.spec.at[f, "gunplay"]), "old": float(old_raw[f].median()) if f in old_raw else np.nan}
        for k, sel in (("mk18", mk), ("all", np.ones(len(new), bool)), ("other", ~mk)):
            z = zn.loc[sel, f].groupby(new.loc[sel, "match"]).median().dropna()
            row[k + "_n"], row[k] = len(z), float(new.loc[sel, f].median()) if sel.any() else np.nan
            row[k + "_shift"] = float(z.mean() - o.mean()) if len(z) and len(o) else np.nan
            row[k + "_t"] = float((z.mean() - o.mean()) / (o.std() * np.sqrt(1 / len(z) + 1 / len(o)))) if len(z) and len(o) > 2 and o.std() > 0 else np.nan
        out.append(row)
    T = pd.DataFrame(out)
    OUT.mkdir(parents=True, exist_ok=True)
    T.to_csv(OUT / "shift.csv", index=False)
    show = ["measure", "gunplay", "old", "mk18", "mk18_n", "mk18_shift", "mk18_t", "all", "all_n", "all_shift", "all_t"]
    big = T[((T["all_shift"].abs() > 1) & (T["all_t"].abs() > 3)) | ((T["mk18_shift"].abs() > 1) & (T["mk18_t"].abs() > 3))]
    print(f"{len(T)} measures; moved by more than one tolerance and 3 standard errors: {len(big)}  (about {0.0027 * len(T):.1f} by chance at 3 standard errors)")
    print(big.reindex(big["all_shift"].abs().sort_values(ascending=False).index)[show].round(3).to_string(index=False))
    print("mean size of the shift by domain, in tolerances:")
    print(T.assign(a=T["all_shift"].abs(), m=T["mk18_shift"].abs()).groupby("domain")[["m", "a"]].mean().round(2).rename(columns={"m": "MK18", "a": "all"}).to_string())
    keep("shift", {"measures": len(T), "moved": big["measure"].tolist()})


def cmd_detector(a):
    _, c31 = frozen()
    old_ms = [m for s in V.HUMAN if s != STANDIN for m in D.discover_human(s)]
    Wo, Wn = windows(old_ms), windows(matches())
    cols = [c for c in Wo.columns if c not in ("source", "match", "actor_id", "group", "scene", "mk18")]
    res = {}
    for name, o, n in (("MK18 windows", Wo[Wo["mk18"] >= MK18], Wn[Wn["mk18"] >= MK18]), ("all guns", Wo, Wn)):
        if n["match"].nunique() < 2 or o["match"].nunique() < 2 or len(n) < 20:
            print(f"{name}: too few windows ({len(o)} old, {len(n)} new)")
            continue
        o, n = o.reset_index(drop=True), n.reset_index(drop=True)
        v3 = S.c2st_auc(o[cols], n[cols], o["match"], n["match"], seed=0)
        v31 = V.detector(no_gun(o), no_gun(n), draws=3 * V.DRAWS)
        res[name] = {"old_windows": len(o), "new_windows": len(n), "as_v3": round(float(v3), 3), "as_v31": round(v31["auc"], 3), "sd": round(v31["auc_sd"], 3)}
        print(name, json.dumps(res[name]))
    print("old sittings against each other, as v3.1:", {k: round(v, 3) for k, v in c31["control"].items()})
    keep("detector", res)


def _keys(raw, aid):
    k = D.actor_keys(raw, aid)
    if k is None:
        return None
    k = k.copy()
    for c in ("match_time", "real_time_s", "down"):
        k[c] = pd.to_numeric(k[c], errors="coerce")
    return k.sort_values("real_time_s", kind="stable")


def quant(x, q=(10, 25, 50, 75, 90)):
    x = np.asarray([v for v in x if np.isfinite(v)], float)
    return {"n": len(x), **({f"p{p}": round(float(np.percentile(x, p)), 3) for p in q} if len(x) else {})}


def strafe_key_gaps(k: pd.DataFrame) -> list[float]:
    """Seconds from letting go of one strafe key to pressing the other: above 0 a gap, below 0 both were down. One value for each change of side."""
    out, down, up = [], {}, {}
    for act, t, d in zip(k["action"], k["real_time_s"], k["down"]):
        if act not in ("MoveLeft", "MoveRight"):
            continue
        other = "MoveRight" if act == "MoveLeft" else "MoveLeft"
        if d > 0.5:
            down[act] = t
            if other in up and other not in down and t - up[other] <= 0.5:
                out.append(t - up[other])
            up.pop(other, None)
        elif act in down:
            started = down.pop(act)
            up[act] = t
            if other in down and down[other] > started:         # the other key went down while this one was held
                out.append(down[other] - t)
                up.pop(act)
    return out


def cmd_open(a):
    rel_frame, rel_key, gaps, dead_h, dead_b, aim = [], [], [], [], [], []
    grid, reports = {}, []
    for m in matches():
        raw = D.load_raw(m)
        aid = D.local_human(raw)
        tk = raw["ticks"]
        t = tk[tk["participant_id"] == aid].sort_values("match_time", kind="stable")
        tt, alive = t["match_time"].to_numpy(float), (t["alive"].to_numpy() == 1).astype(np.int8)
        outs = V.release_times(tt, t["is_firing"].to_numpy(), t["ammo_mag"].to_numpy(), alive)
        rel_frame += [d for _, d in outs]
        k = _keys(raw, aid)
        if k is not None:
            fire = k[k["action"] == "Fire"]
            ft, fd = fire["match_time"].to_numpy(float), fire["down"].to_numpy(float) > 0.5
            for t0, _ in outs:
                i = np.searchsorted(ft, t0, side="right")
                if i > 0 and i < len(ft) and fd[i - 1] and not fd[i]:
                    rel_key.append(ft[i] - t0)
            gaps += strafe_key_gaps(k)
        ev = raw["events"]
        for who in ev.loc[ev["event_type"] == "RESPAWN", "actor_id"].unique():
            e = ev[(ev["actor_id"] == who) & ev["event_type"].isin(["DEATH", "RESPAWN"])].sort_values("match_time")
            ty, et = e["event_type"].to_numpy(), pd.to_numeric(e["match_time"]).to_numpy(float)
            w = [et[i + 1] - et[i] for i in range(len(e) - 1) if ty[i] == "DEATH" and ty[i + 1] == "RESPAWN"]
            (dead_h if int(who) == aid else dead_b).extend(w)
        if "sight_off_yaw_deg" in t.columns:
            s = t[(t["has_visible_enemy"] == 1) & (t["target_id"] != 0) & (t["is_aiming"] == 1) & (t["alive"] == 1)]
            oy, op = s["sight_off_yaw_deg"].fillna(0).to_numpy(float), s["sight_off_pitch_deg"].fillna(0).to_numpy(float)
            ey, ep = s["err_yaw_deg"].to_numpy(float), s["err_pitch_deg"].to_numpy(float)          # the loader made them against the line of the round
            aim.append(pd.DataFrame({"line": np.hypot(ey, ep), "view": np.hypot(ey - oy, ep + op), "off": np.hypot(oy, op)}))
        f = list(m.path.glob("Input_*.csv"))
        if f:
            c = pd.read_csv(f[0], usecols=["look_deg_per_count", "mouse_dx_counts", "mouse_dy_counts"], encoding="utf-8-sig")
            moved = (c["mouse_dx_counts"] != 0) | (c["mouse_dy_counts"] != 0)
            for v, n in c.loc[moved, "look_deg_per_count"].round(4).value_counts().items():
                grid[v] = grid.get(v, 0) + int(n)
        f = list(m.path.glob("Mouse_*.csv"))
        if f:
            c = pd.read_csv(f[0], usecols=["real_time_s", "dx_counts", "dy_counts"], encoding="utf-8-sig")
            reports.append((len(c), float(np.median(np.diff(c["real_time_s"].to_numpy()))) * 1000, float((c[["dx_counts", "dy_counts"]].abs().max(axis=1) <= 1).mean())))
    g = np.array(gaps, float)
    A = pd.concat(aim) if aim else pd.DataFrame()
    n = max(1, sum(grid.values()))
    res = {"trigger held after the last round, s, from the frames": quant(rel_frame), "the same from the Fire key": quant(rel_key),
           "strafe change, s from key up to other key down (below 0: both down)": quant(g),
           "share of strafe changes with both keys down": round(float((g < 0).mean()), 3) if len(g) else None,
           "aim error with sights up, enemy in view, deg": {c: quant(A[c]) for c in A.columns},
           "degrees for one mouse count, share of moving frames": {str(k): round(v / n, 3) for k, v in sorted(grid.items(), key=lambda x: -x[1])[:6]},
           "mouse reports: number, median ms between, share of one count or less": [(a_, round(b_, 2), round(c_, 3)) for a_, b_, c_ in reports],
           "death to respawn, s, the player": quant(dead_h), "death to respawn, s, bots": quant(dead_b)}
    print(json.dumps(res, indent=1))
    keep("open", res)


def _rises(on, quiet, alive, life):
    """Indices at which a state begins after at least `quiet` samples without it, in one life."""
    out, last = [], -10 ** 9
    idx = np.flatnonzero(on)
    for i in idx:
        if i - last > quiet and i >= quiet and alive[i - quiet:i + 1].all() and life[i - quiet] == life[i]:
            out.append(i)
        last = i
    return out


def _first_shot(i, t, fire, alive, limit):
    """Seconds from sample i to the first sample with the trigger down, or nan when none comes or he dies."""
    e = np.searchsorted(t, t[i] + limit)
    for k in range(i, min(e, len(t))):
        if not alive[k]:
            return np.nan
        if fire[k]:
            return t[k] - t[i]
    return np.nan


def cmd_only7(a):
    who = {}
    for m in D.discover_bench(D.ROOT / "Logs" / BENCH, BENCH) if BENCH else matches():
        raw = D.load_raw(m)
        at = D.actor_table(raw).set_index("actor_id")
        tk, rc, ev = raw["ticks"], raw["recoil"], raw["events"]
        if "on_screen_mask" not in tk.columns:
            continue
        for aid, s in tk.groupby("participant_id"):
            L = who.setdefault(at.loc[aid, "group"], {k: [] for k in ("yaw", "pitch", "seen", "seen_fired", "on", "on_fired", "miss", "miss_base")})
            s = s.sort_values("match_time", kind="stable")
            t = s["match_time"].to_numpy(float)
            hz = 1.0 / float(np.median(np.diff(t)))
            alive, fire = s["alive"].to_numpy() == 1, s["is_firing"].to_numpy() == 1
            life = np.cumsum(np.r_[0, np.diff(alive.astype(np.int8)) != 0])
            # 1 the answer to the kick, in the window after rounds 2 to 10 of a burst; quick turns to another target left out
            r = rc[(rc["actor_id"] == aid) & (pd.to_numeric(rc["shot_idx"], errors="coerce").between(2, 10))]
            if len(r):
                v = r[["post_kick_yaw", "post_look_yaw", "post_kick_pitch", "post_pulldown_pitch"]].apply(pd.to_numeric, errors="coerce").dropna().to_numpy(float)
                v = v[np.abs(v[:, 1]) < 3]
                L["yaw"].append(v[:, :2])
                L["pitch"].append(v[:, 2:])
            # 2 somebody comes on the screen with a free line to the chest, after 0.5 s without: until the trigger goes down
            seen = s["on_screen_mask"].to_numpy(np.int64) & s["chest_los_mask"].to_numpy(np.int64)
            busy = np.convolve(fire, np.ones(int(0.3 * hz)), "full")[:len(fire)] > 0
            for bit in range(16):
                b = (seen >> bit) & 1
                if bit + 1 != aid and b.any():
                    for i in _rises(b == 1, int(0.5 * hz), alive, life):
                        if not busy[i] and s["on_screen_mask"].iat[i] and (seen[max(0, i - int(0.5 * hz)):i] == 0).all():      # nobody else was there
                            L["seen"].append(_first_shot(i, t, fire, alive, 2.0))
            # 3 the crosshair comes onto a body, trigger up for 0.3 s: until the trigger goes down
            for i in _rises(s["crosshair_target_id"].to_numpy() > 0, int(0.3 * hz), alive, life):
                if not busy[i]:
                    L["on"].append(_first_shot(i, t, fire, alive, 1.0))
            # 4 a round passes him, the first in 2 s, nobody in view: how far he turns from 0.1 to 0.7 s after, and in the same time before
            n = np.sort(pd.to_numeric(ev.loc[(ev["event_type"] == "NEAR_MISS") & (ev["actor_id"].astype(int) == aid), "match_time"]).to_numpy(float))
            yaw = np.degrees(np.unwrap(np.radians(s["yaw"].to_numpy(float))))
            vis = s["has_visible_enemy"].to_numpy() == 1
            for x in n[np.r_[True, np.diff(n) > 2.0]] if len(n) else []:
                i, j, k = np.searchsorted(t, [x + 0.1, x + 0.7, x - 0.6])
                h = min(np.searchsorted(t, x), len(t) - 1)
                if j < len(t) and k > 0 and alive[k:j].all() and not vis[k:h + 1].any():
                    L["miss"].append(np.ptp(yaw[i:j]))
                    L["miss_base"].append(np.ptp(yaw[k:h + 1]))
    res = {}
    for g, L in who.items():
        o = {}
        for k in ("yaw", "pitch"):
            v = np.concatenate(L[k]) if L[k] else np.zeros((0, 2))
            if len(v) > 50:
                sl, ic = np.polyfit(v[:, 0], v[:, 1], 1)
                o[f"answer to a {'sideways' if k == 'yaw' else 'upward'} kick, slope"] = [round(float(sl), 3), f"r {np.corrcoef(v.T)[0, 1]:.2f}", len(v)]
        for k, name in (("seen", "on screen to trigger, s"), ("on", "crosshair on a body to trigger, s")):
            v = np.array(L[k], float)
            o[name] = {**quant(v), "of": len(v), "fired": round(float(np.isfinite(v).mean()), 3) if len(v) else None}
        o["turn after a near miss, deg"], o["turn before it, deg"] = quant(L["miss"]), quant(L["miss_base"])
        res[g] = o
    print(json.dumps(res, indent=1))
    keep("only7" + (f"_{BENCH}" if BENCH else ""), res)


def cmd_guns(a):
    rows = []
    for m in matches():
        raw = D.load_raw(m)
        aid = D.local_human(raw)
        tk = raw["ticks"]
        t = tk[tk["participant_id"] == aid].sort_values("match_time", kind="stable")
        names = np.array(raw["codes"].get("weapon", []) + [""])
        gun = names[t["weapon_code"].to_numpy().astype(int)]
        tt = t["match_time"].to_numpy(float)
        step = np.clip(np.diff(tt, prepend=tt[0]), 0, 0.5) * (t["alive"].to_numpy() == 1)
        ev = raw["events"]
        sh = ev[(ev["event_type"] == "SHOT") & (ev["actor_id"] == aid)].copy()
        for c in ("match_time", "dist_m", "err_deg"):
            sh[c] = pd.to_numeric(sh[c], errors="coerce")
        P = PR.press_table_frames(t, sh.sort_values("match_time"))
        pg = gun[np.clip(np.searchsorted(tt, P["t0"].to_numpy(float)), 0, len(tt) - 1)]
        rc = raw["recoil"]
        rc = rc[rc["actor_id"] == aid]
        at_shot = gun[np.clip(np.searchsorted(tt, pd.to_numeric(rc["match_time"]).to_numpy(float)), 0, len(tt) - 1)]
        for g in np.unique(gun[step > 0]):
            r = rc[at_shot == g]
            s = step * (gun == g)
            idx = pd.to_numeric(r["shot_idx"], errors="coerce")
            mid = r[(idx >= 3) & (idx <= 10)]
            rows.append({"gun": str(g).replace("LR2_", "").replace("(Clone)", ""), "match": m.key, "seconds": s.sum(), "shots": len(r),
                         "hits": int((pd.to_numeric(r["hit_target"], errors="coerce") == 1).sum()), "ads_s": (s * (t["is_aiming"].to_numpy() == 1)).sum(),
                         "holds": P["hold"].to_numpy(float)[pg == g], "n": P["shots"].to_numpy(float)[pg == g],
                         "dist": pd.to_numeric(r["dist_m"], errors="coerce").to_numpy(float),
                         "kick": pd.to_numeric(mid["recoil_kick_pitch"], errors="coerce").sum(), "pull": pd.to_numeric(mid["raw_pulldown_pitch"], errors="coerce").sum()})
    T = []
    for g, r in pd.DataFrame(rows).groupby("gun"):
        if r["shots"].sum() < 30:
            continue
        h, n, d = (np.concatenate(r[c].tolist()) for c in ("holds", "n", "dist"))
        d = d[np.isfinite(d) & (d > 0)]
        T.append({"gun": g, "matches": r["match"].nunique(), "min": r["seconds"].sum() / 60, "shots": int(r["shots"].sum()), "hit share": r["hits"].sum() / r["shots"].sum(),
                  "shots/min": r["shots"].sum() / (r["seconds"].sum() / 60), "sights up": r["ads_s"].sum() / r["seconds"].sum(), "tap share": float((h < PR.TAP_S).mean()) if len(h) else np.nan,
                  "hold p50": np.median(h) if len(h) else np.nan, "hold p90": np.percentile(h, 90) if len(h) else np.nan, "rounds/press": n.mean() if len(n) else np.nan,
                  "range p50": np.median(d) if len(d) else np.nan, "pull/kick": -r["pull"].sum() / r["kick"].sum() if r["kick"].sum() else np.nan})
    T = pd.DataFrame(T).sort_values("shots", ascending=False)
    print(T.round(3).to_string(index=False))
    keep("guns", T.round(4).to_dict("records"))


# ---------------------------------------------------------------------------------------------------- the reference with this sitting

def new_reference(ms) -> dict:
    """As v3.1, with the matches of this sitting that are not held out. Windows with another gun stay out of the detector."""
    src = STANDIN or NAME
    H0, W0 = V.human_data()
    if STANDIN:
        H0, W0 = H0[H0["source"] != STANDIN], W0[W0["source"] != STANDIN]
    H = pd.concat([H0, human(_each(ms, V.extract_match))], ignore_index=True)
    w = windows(ms)
    W = pd.concat([W0, no_gun(w[w["mk18"] >= MK18])], ignore_index=True)
    was = V.NEW_GUN, V.SITTINGS, D.NEW_GUNPLAY
    V.NEW_GUN, V.SITTINGS, D.NEW_GUNPLAY = tuple({*V.NEW_GUN, src}), {**V.SITTINGS, src: src}, tuple({*D.NEW_GUNPLAY, src})
    names = (src, src + "_othergun")
    kept = {n: D.HUMAN_SESSIONS.get(n) for n in names}
    for n in names:
        D.HUMAN_SESSIONS[n] = {**(kept[n] or {}), "weight": WEIGHT}
    try:
        out = V.fit(H, W)
        out["loo"] = S.human_loo(out["H"], out["fc"], 1.0, nested=True)
    finally:
        V.NEW_GUN, V.SITTINGS, D.NEW_GUNPLAY = was
        for n in names:
            if kept[n] is None:
                D.HUMAN_SESSIONS.pop(n, None)
            else:
                D.HUMAN_SESSIONS[n] = kept[n]
    out["weight"] = WEIGHT
    out["key"] = "v3.2_" + "_".join(sorted(m.tag for m in ms))[:60]
    return out


def reference_file():
    return OUT / f"calibration32{'_standin' if STANDIN else ''}_w{WEIGHT:g}.pkl"


def cmd_newref(a):
    ms = matches()
    print(f"v3.2: the 37 old matches and {len(ms)} of this sitting, which count {WEIGHT:g} times", flush=True)
    c32, (_, c31) = new_reference(ms), frozen()
    OUT.mkdir(parents=True, exist_ok=True)
    pickle.dump(c32, open(reference_file(), "wb"))
    v = c32["loo"].groupby("source")["HLI_seg_nogate"].mean().round(2).to_dict()
    print("the player, each match without itself:", round(float(c32["loo"]["HLI_seg_nogate"].mean()), 2), v)
    print("one sitting against the others:", {k: round(x, 3) for k, x in c32["control"].items()}, "mean", round(c32["auc_ref"], 3), "(v3.1:", round(c31["auc_ref"], 3), ")")
    rows = []
    for tag in V.SHIPPED_RUNS:
        df, W = V.load_bench(D.discover_bench(D.ROOT / "Logs" / f"LR2_HLI3_Tel_{tag}", tag))
        g, w = df[df["group"] == "HumanFitted"], W[W["group"] == "HumanFitted"]
        x, y = V.score_group(c31, g, w), V.score_group(c32, g, w)
        rows.append((tag, x["hli31"], y["hli31"], x["seg_mean"], y["seg_mean"], x["auc"], y["auc"]))
        print("  ", rows[-1], flush=True)
    T = pd.DataFrame(rows, columns=["bench", "v3.1", "v3.2", "parts 3.1", "parts 3.2", "AUC 3.1", "AUC 3.2"])
    print(T.drop(columns="bench").agg(["mean", "std"]).round(3).to_string())
    keep(f"newref_w{WEIGHT:g}", {"weight": WEIGHT, "loo": v, "control": c32["control"], "auc_ref": c32["auc_ref"], "benches": rows})


def cmd_last(a):
    ms = matches(held=True)
    if not ms:
        raise SystemExit("no match is held out")
    mark = OUT / "last_was_run.txt"
    if mark.exists() and not STANDIN:
        raise SystemExit("the held out matches were scored already: " + mark.read_text())
    _, B = score_matches(ms, "held_out")
    if reference_file().exists():
        c32 = pickle.load(open(reference_file(), "rb"))
        s = V.segment_scores(c32, B)["HLI_seg_nogate"]
        print("on v3.2:", s.groupby(B["match"]).mean().round(1).to_dict(), "mean", round(float(s.mean()), 2),
              "| the used matches without themselves:", round(float(c32["loo"].loc[c32["loo"]["source"] == (STANDIN or NAME), "HLI_seg_nogate"].mean()), 2))
        w = windows(ms)
        for name, x in (("MK18 windows", w[w["mk18"] >= MK18]), ("all guns", w)):
            if len(x) >= 20:
                d = V.detector(c32["Wh"], no_gun(x), draws=3 * V.DRAWS)
                print(f"held out against the reference, {name}: AUC {d['auc']:.3f} +- {d['auc_sd']:.3f}, C {V.c_of(d['auc'], c32['auc_ref']):.3f}")
    if not STANDIN:
        mark.write_text(dt.datetime.now().strftime("%Y-%m-%d %H:%M"))


def keep(name, obj):
    OUT.mkdir(parents=True, exist_ok=True)
    (OUT / f"{name}{'_standin' if STANDIN else ''}.json").write_text(json.dumps(obj, indent=1, default=str), encoding="utf-8", newline="\n")


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("step", choices=["take", "score", "shift", "detector", "open", "only7", "guns", "newref", "last"])
    ap.add_argument("--standin")
    ap.add_argument("--bench")
    ap.add_argument("--weight", type=float, default=WEIGHT, help="of this sitting in the new reference")
    args = ap.parse_args()
    STANDIN, BENCH, WEIGHT = args.standin, args.bench, args.weight
    globals()["cmd_" + args.step](args)
