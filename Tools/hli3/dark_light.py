"""The player in the dark against the player in the light, inside the matches of the sitting of 2026-12-22 (user 12-22: "in dark i had difficulty
seeing sometimes ... Can you see any perf difference for me, dark vs light?"). The bots of the same matches are the control: their eyes know no light.

    py -3 -X utf8 Tools/hli3/dark_light.py            the 8 matches of the afternoon that are not held out
    py -3 -X utf8 Tools/hli3/dark_light.py evening    the matches of the evening (soldiers easier to see in the dark since 8de0288e)

Darkness: the value WeatherSystem.Night (0 day, 1 deepest night), written once a second in the WORLD rows of the match log.
Every difference is computed inside a match and then averaged, so maps, guns and bot kinds do not mix with the light; the error comes from
drawing the matches again (2000 times).
"""
from __future__ import annotations

import json
import sys
import warnings
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
import pandas as pd

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
sys.path.insert(0, str(Path(__file__).resolve().parent))
warnings.filterwarnings("ignore")

from hli3 import data as D  # noqa: E402
if "evening" in sys.argv or __import__("os").environ.get("LR2_DARK_SITTING") == "evening":
    __import__("os").environ["LR2_DARK_SITTING"] = "evening"      # the worker processes read it
    from v33 import NB as NS  # noqa: E402
else:
    import new_sitting as NS  # noqa: E402

LIGHT, DARK = 0.45, 0.85          # below / above: the two groups; between them dusk, not used (Saltworks never gets darker than 0.6: its dusk counts as dark there)
OUT = NS.OUT


def night_of(ev):
    w = ev[ev["event_type"] == "WORLD"]
    v = pd.to_numeric(w["extra"].astype(str).str.extract(r"night=([-\d.]+)")[0]).to_numpy(float)
    return pd.to_numeric(w["match_time"]).to_numpy(float), v


def one(k):
    m = NS.matches()[k]
    raw = D.load_raw(m)
    at = D.actor_table(raw).set_index("actor_id")
    tk, ev = raw["ticks"], raw["events"].copy()
    for c in ("match_time", "actor_id", "target_id", "dist_m", "damage"):
        ev[c] = pd.to_numeric(ev[c], errors="coerce")
    wt, wv = night_of(ev)
    top = wv.max()
    dark_at = min(DARK, 0.95 * top)
    night = lambda t: np.interp(t, wt, wv)
    kind = lambda n: np.where(n < min(LIGHT, 0.7 * top), "light", np.where(n >= dark_at, "dark", "dusk"))
    rows, alive_s = [], []
    for aid, s in tk.groupby("participant_id"):
        aid = int(aid)
        who = "player" if at.loc[aid, "group"] == "Human" else "bots"
        s = s.sort_values("match_time", kind="stable")
        t = s["match_time"].to_numpy(float)
        dt = float(np.median(np.diff(t)))
        alive, fire = s["alive"].to_numpy() == 1, s["is_firing"].to_numpy() == 1
        life = np.cumsum(np.r_[0, np.diff(alive.astype(np.int8)) != 0])
        kd = kind(night(t))
        for g in ("light", "dark"):
            sel = (kd == g) & alive
            alive_s.append((who, aid, g, float(sel.sum() * dt), float(s["speed"].to_numpy(float)[sel].mean()) if sel.any() and "speed" in s else np.nan,
                            float((s["is_sprinting"].to_numpy()[sel] == 1).mean()) if sel.any() else np.nan))
        seen = s["on_screen_mask"].to_numpy(np.int64) & s["chest_los_mask"].to_numpy(np.int64)
        cross = s["crosshair_target_id"].to_numpy(float)
        busy = np.convolve(fire, np.ones(int(0.3 / dt)), "full")[:len(fire)] > 0
        q = int(0.5 / dt)
        ex, ey, ez = (s[c].to_numpy(float) for c in ("pos_x", "pos_y", "pos_z"))
        for bit in range(16):
            b = (seen >> bit) & 1
            if bit + 1 == aid or not b.any():
                continue
            o = tk[tk["participant_id"] == bit + 1].sort_values("match_time", kind="stable")
            ot = o["match_time"].to_numpy(float)
            ox, oz = np.interp(t, ot, o["pos_x"].to_numpy(float)), np.interp(t, ot, o["pos_z"].to_numpy(float))
            for i in NS._rises(b == 1, q, alive, life):
                if busy[i] or (seen[max(0, i - q):i] != 0).any():
                    continue
                e = min(np.searchsorted(t, t[i] + 3.0), len(t) - 1)
                vis = b[i:e] == 1
                stay = float(np.argmin(vis) if not vis.all() else len(vis)) * dt                # how long he stays in view
                dead = np.flatnonzero(~alive[i:e])
                f = np.flatnonzero(fire[i:e])
                c = np.flatnonzero(cross[i:e] == bit + 1)
                rows.append({"who": who, "aid": aid, "what": "sight", "kd": str(kd[i]), "dist": float(np.hypot(ox[i] - ex[i], oz[i] - ez[i])), "stay": stay,
                             "shot": f[0] * dt if len(f) and (not len(dead) or f[0] < dead[0]) else np.nan,
                             "cross": c[0] * dt if len(c) else np.nan, "life_left": (dead[0] * dt) if len(dead) else 3.0})
    h = {i: ("player" if at.loc[i, "group"] == "Human" else "bots") for i in at.index}
    ev["who"], ev["whom"], ev["kd"] = ev["actor_id"].map(h), ev["target_id"].map(h), kind(night(ev["match_time"].to_numpy(float)))
    for ty, name in (("SHOT", "shot"), ("HIT", "hit"), ("KILL", "kill"), ("DEATH", "death"), ("DAMAGE_TAKEN", "hurt")):
        x = ev[(ev["event_type"] == ty) & ev["who"].notna()]
        rows += [{"who": a, "aid": int(b), "what": name, "kd": c, "dist": d, "dmg": g, "whom": w, "aim": e} for a, b, c, d, g, w, e in
                 zip(x["who"], x["actor_id"], x["kd"], x["dist_m"], x["damage"], x["whom"], pd.to_numeric(x["err_deg"], errors="coerce"))]
    return m.key, m.scene[4:], pd.DataFrame(rows).assign(match=m.key), pd.DataFrame(alive_s, columns=["who", "aid", "kd", "s", "speed", "sprint"]).assign(match=m.key)


def measures(R, A) -> dict:
    """All measures of one group (player or bots) in one light of one match."""
    s = float(A["s"].sum())
    o = {"alive, s": s}
    if s < 15:
        return o
    v = R[R["what"] == "sight"]
    long = v[v["stay"] >= 0.6]
    o["enemies that stay in view 0.6 s or more"] = len(long)
    if len(long) >= 5:
        o["of these: fired within 1.5 s"] = float((long["shot"] <= 1.5).mean())
        o["of these: crosshair on him within 1.5 s"] = float((long["cross"] <= 1.5).mean())
        o["sight to first shot, s, median"] = float(long["shot"].median())
        o["sight to crosshair on him, s, median"] = float(long["cross"].median())
        far = long[long["dist"] >= 15]
        if len(far) >= 5:
            o["fired within 1.5 s, 15 m and more"] = float((far["shot"] <= 1.5).mean())
        near = long[long["dist"] < 15]
        if len(near) >= 5:
            o["fired within 1.5 s, under 15 m"] = float((near["shot"] <= 1.5).mean())
    n, h = (R["what"] == "shot").sum(), (R["what"] == "hit").sum()
    if n >= 30:
        o["hits per 100 rounds"] = 100.0 * h / n
    o["rounds a minute"] = 60.0 * n / s
    o["kills a minute"] = 60.0 * (R["what"] == "kill").sum() / s
    o["deaths a minute"] = 60.0 * (R["what"] == "death").sum() / s
    hit = R[R["what"] == "hit"]
    o["range of his hits, m, median"] = float(hit["dist"].median()) if len(hit) >= 5 else np.nan
    o["speed, m/s"] = float((A["speed"] * A["s"]).sum() / s)
    o["sprint, share"] = float((A["sprint"] * A["s"]).sum() / s)
    return o


def main():
    k = range(len(NS.matches()))
    with ProcessPoolExecutor(3) as ex:
        parts = list(ex.map(one, k))
    R, A = pd.concat([p[2] for p in parts]), pd.concat([p[3] for p in parts])
    names = {p[0]: p[1] for p in parts}
    res = {}
    rng = np.random.default_rng(0)
    for who in ("player", "bots"):
        per = {}
        for mk in names:
            for g in ("light", "dark"):
                r, a = R[(R["match"] == mk) & (R["who"] == who) & (R["kd"] == g)], A[(A["match"] == mk) & (A["who"] == who) & (A["kd"] == g)]
                per[(mk, g)] = measures(r, a)
        keys = [x for x in dict.fromkeys(q for d in per.values() for q in d)]
        out = {}
        for q in keys:
            pair = [(per[(mk, "light")].get(q, np.nan), per[(mk, "dark")].get(q, np.nan), mk) for mk in names]
            pair = [(a, b, mk) for a, b, mk in pair if np.isfinite(a) and np.isfinite(b)]
            if len(pair) < 3:
                continue
            a, b = np.array([p[0] for p in pair]), np.array([p[1] for p in pair])
            i = rng.integers(0, len(a), (2000, len(a)))
            d = (b[i] - a[i]).mean(axis=1)
            out[q] = {"light": round(float(a.mean()), 3), "dark": round(float(b.mean()), 3), "change": round(float((b - a).mean()), 3),
                      "90 % of the changes between": [round(float(np.percentile(d, 5)), 3), round(float(np.percentile(d, 95)), 3)], "matches": len(pair),
                      "matches where dark is higher": int((b > a).sum())}
        res[who] = out
    for who, out in res.items():
        print(f"\n== {who}")
        print(pd.DataFrame([{"measure": q, **{k: (str(v) if isinstance(v, list) else v) for k, v in r.items()}} for q, r in out.items()]).to_string(index=False))
    # both measured against each other: how much more the dark changes the player than the bots
    print("\nall sightings pooled (matches with both lights):")
    v = R[(R["what"] == "sight") & (R["stay"] >= 0.6) & (R["kd"] != "dusk")]
    v = v.assign(fired=v["shot"] <= 1.5, range=pd.cut(v["dist"], [0, 10, 20, 35, 200], labels=["0-10 m", "10-20", "20-35", "35+"]))
    print(v.groupby(["who", "range", "kd"], observed=True).agg(n=("fired", "size"), fired=("fired", "mean"), shot_p50=("shot", "median"), cross_p50=("cross", "median")).round(3).unstack("kd").to_string())
    OUT.mkdir(parents=True, exist_ok=True)
    R.to_parquet(OUT / "dark_light_rows.parquet", index=False)
    (OUT / "dark_light.json").write_text(json.dumps(res, indent=1), encoding="utf-8")


if __name__ == "__main__":
    main()
