"""Yaw-speed trace of the tracking run with the highest 4-12 Hz / 0.5-4 Hz band ratio (the E_tremor ingredient). Usage: python Tools/hli3/tremor_trace.py <tag> [<tag> ...]"""
import sys
import numpy as np
sys.path.insert(0, str(__import__("pathlib").Path(__file__).resolve().parents[1]))
from hli3 import data as D, features as F
HZ = int(D.GRID_HZ)
best = None
for tg in sys.argv[1:]:
    for m in D.discover_bench(D.ROOT / "Logs" / f"LR2_HLI3_Tel_{tg}", tg):
        raw = D.load_raw(m); g = D.load_grid(m); at = D.actor_table(raw); fl = raw["flicks"]
        ids = set(at.loc[at["group"] == "HumanFitted", "actor_id"].astype(int))
        for aid, a in g.groupby("actor_id"):
            if int(aid) not in ids: continue
            a = a.reset_index(drop=True)
            track = (a["alive"].to_numpy() > 0.5) & (a["has_visible_enemy"].to_numpy() > 0.5) & (a["target_in_fov"].to_numpy() > 0.5) & (a["err_total_deg"].to_numpy(float) < 45)
            for s, e in F.runs(track, min_len=int(2 * HZ)):
                r = F.band_ratio(a["w_yaw"].to_numpy(float)[s:e])
                if best is None or r > best[0]: best = (r, tg, str(m.scene), int(aid), a.iloc[s:e].copy(), fl[fl["actor_id"].astype(int) == int(aid)])
r, tg, sc, aid, a, fl = best
f0, f1 = fl["start_t"].to_numpy(float), fl["end_t"].to_numpy(float)   # flicks seen in the view's motion; the ticks' is_flicking also holds what a bot only plans
print(f"{tg} {sc} actor {aid} ratio {r:.2f} dur {len(a)/HZ:.2f} s  dist {a['nearest_enemy_dist'].mean():.1f} m  cols: t  w_yaw  err  errYaw  flick fire ads  enemyLat  ownKeyX  speed  tgt")
for i in range(len(a)):
    x = a.iloc[i]
    print(f"{x['t']-a['t'].iloc[0]:5.2f} {x['w_yaw']:7.1f} {x['err_total_deg']:5.1f} {x['err_yaw_deg']:6.1f}  {int(((f0 <= x['t']) & (x['t'] <= f1)).any())} {int(x['is_firing'])} {int(x['is_aiming'])} {x['enemy_vel_lat']:6.1f} {x['raw_wasd_x']:5.1f} {x['speed']:4.1f} {int(x['target_id'])}")
