"""Where the bot's trigger time differs from the player's: fire share in and out of view, fire rate by aim error,
by time since the enemy appeared and since it was lost, what fills on-target time without fire, press holds and gaps,
and the magazine level at reload.

    cd Tools && python hli3/fire_study.py v3i22,v3i25
"""
import sys
import numpy as np
import pandas as pd

sys.path.insert(0, '.')
import hli3_eval as E               # noqa: E402
from hli3 import data as D          # noqa: E402
from hli3 import presses as PR       # noqa: E402

HZ = 40
ERR_BINS = [0, 2, 4, 8, 15, 30, 60, 180]


def actors(matches, group):
    out = []
    for m in matches:
        g = D.load_grid(m)
        at = D.actor_table(D.load_raw(m)).set_index('actor_id')
        for aid, a in g.groupby('actor_id'):
            if aid in at.index and at.loc[aid, 'group'] == group:
                a = a[a['valid'] == 1].reset_index(drop=True)
                if len(a) >= 600:
                    out.append(a)
    return out


def key_holds(matches):
    """Trigger hold times of the recording player from the Fire key itself (schema 7). Empty for older matches. About him
    alone: bots have no keys, what compares with theirs is the hold on the common grid in study()."""
    holds = []
    for m in matches:
        raw = D.load_raw(m)
        aid = D.local_human(raw)
        keys = D.actor_keys(raw, aid) if aid is not None else None
        if keys is None:
            continue
        t, ev = raw['ticks'], raw['events']
        P = PR.press_table_keys(t[t.participant_id == aid].sort_values('match_time'),
                                ev[(ev.event_type == 'SHOT') & (ev.actor_id == aid)].sort_values('match_time'), keys)
        if P is not None:
            holds += P.hold.tolist()
    return np.asarray(holds, float)


def warn_gate(tag, matches):
    """Schema 6 saw with the live camera field of view (it narrows when aiming), so in-view numbers do not compare."""
    n = sum(m.gate == 'live_fov' for m in matches)
    if n:
        print(f'  ! {tag}: {n} of {len(matches)} matches are schema 6; in view / out of view is not comparable')


def runs(mask):
    d = np.diff(np.r_[0, mask.astype(int), 0])
    return np.flatnonzero(d == 1), np.flatnonzero(d == -1)


def study(name, A):
    frames = []
    on_cats = dict(firing=0, reloading=0, empty=0, gap_lt_0_2=0, gap_0_2_0_6=0, gap_gt_0_6=0)
    n_on = 0
    holds, gaps, pre = [], [], []
    for a in A:
        vis = a.has_visible_enemy.to_numpy() == 1
        fire = a.is_firing.to_numpy() == 1
        err = a.err_total_deg.to_numpy(float)
        rel = a.is_reloading.to_numpy() == 1
        am = a.ammo_mag.to_numpy(float)
        t = a.t.to_numpy()
        ts = np.full(len(a), np.nan); tl = np.full(len(a), np.nan)
        on_at = off_at = -1e9
        for i in range(len(a)):
            if vis[i] and (i == 0 or not vis[i - 1]):
                on_at = t[i]
            if not vis[i] and i > 0 and vis[i - 1]:
                off_at = t[i]
            ts[i], tl[i] = t[i] - on_at, t[i] - off_at
        frames.append(pd.DataFrame(dict(vis=vis, fire=fire, err=err, ts=ts, tl=tl, ammo=am)))
        s, e = runs(fire)
        holds += list((e - s) / HZ)
        gs, ge = e[:-1], s[1:]
        gl = (ge - gs) / HZ
        gaps += list(gl[gl < 3])
        glen = np.full(len(a), np.inf)
        for x, y, ln in zip(gs, ge, gl):
            glen[x:y] = ln
        on = vis & (err < 4)
        n_on += on.sum()
        on_cats['firing'] += (on & fire).sum()
        nf = on & ~fire
        on_cats['reloading'] += (nf & rel).sum()
        nf = nf & ~rel
        on_cats['empty'] += (nf & (am <= 0)).sum()
        nf = nf & (am > 0)
        on_cats['gap_lt_0_2'] += (nf & (glen < 0.2)).sum()
        on_cats['gap_0_2_0_6'] += (nf & (glen >= 0.2) & (glen < 0.6)).sum()
        on_cats['gap_gt_0_6'] += (nf & (glen >= 0.6)).sum()
        up = np.flatnonzero(np.diff(am) >= 5)
        pre += list(am[up])
    X = pd.concat(frames, ignore_index=True)
    v, nv = X[X.vis], X[~X.vis]
    pre = np.array(pre)
    print(f'{name}: {len(A)} lives, fire {X.fire.mean():.3f} (in view {v.fire.mean():.3f}, out of view {nv.fire.mean():.3f}), '
          f'mean magazine {X.ammo.mean():.1f}, reload at p25/50/75 {np.percentile(pre, [25, 50, 75]).round(0)}, '
          f'empty {np.mean(pre <= 0):.2f}')
    print('  fire rate by aim error', ERR_BINS, v.groupby(pd.cut(v.err, ERR_BINS), observed=False).fire.mean().round(3).tolist())
    print('  fire rate by time since seen (0, .25, .5, 1, 2, 4 s):',
          v.groupby(pd.cut(v.ts, [0, .25, .5, 1, 2, 4, 1e9]), observed=False).fire.mean().round(3).tolist())
    print('  fire rate by time since lost (0, .25, .5, 1, 2, 5 s):',
          nv.groupby(pd.cut(nv.tl, [0, .25, .5, 1, 2, 5, 1e9]), observed=False).fire.mean().round(3).tolist())
    print('  on target (< 4 deg) time:', {k: round(x / max(1, n_on), 3) for k, x in on_cats.items()})
    print(f'  press hold p25/50/75/90 {np.percentile(holds, [25, 50, 75, 90]).round(2)}, '
          f'gap p25/50/75/90 {np.percentile(gaps, [25, 50, 75, 90]).round(2)}')


def main():
    humans = E.human_matches()
    study('player', actors(humans, 'Human'))
    holds = key_holds(humans)
    if len(holds):
        print(f'  press hold from the Fire key, {len(holds)} presses: p25/50/75/90 '
              f'{np.percentile(holds, [25, 50, 75, 90]).round(3)}')
    for t in sys.argv[1].split(','):
        matches = D.discover_bench(D.ROOT / 'Logs' / f'LR2_HLI3_Tel_{t}', t)
        warn_gate(t, matches)
        study(t, actors(matches, 'HumanFitted'))


if __name__ == '__main__':
    main()
