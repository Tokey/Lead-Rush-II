"""What the HLI v3 detector reads: per window feature, how well it alone separates bot windows from the player's
(single-feature AUC), and how far the detector's AUC falls if the bot matched the player on a feature group
(rank-preserving quantile mapping of the bot's values onto the player's; 3 seeds).

    cd Tools && python hli3/detector_study.py v3i22,v3i24,v3i25
"""
import sys
import numpy as np
import pandas as pd

sys.path.insert(0, '.')
import hli3_eval as E                      # noqa: E402
from hli3 import score as S, data as D     # noqa: E402
from sklearn.metrics import roc_auc_score  # noqa: E402

GROUPS = {
    'turn speed (w90 w99 jerk90 hi_band)': ['w90', 'w99', 'jerk90', 'hi_band'],
    'fire + ammo': ['fire', 'ammo_mean'],
    'aim error (err50 trk_still)': ['err50', 'trk_still'],
    'pitch': ['pitch_mean', 'pitch_sd'],
    'keys (fwd key_W key_AD key_none)': ['fwd', 'key_W', 'key_AD', 'key_none'],
    'look vs move, sprint/roam turn (look_move spr_w50 roam_w50)': ['look_move', 'spr_w50', 'roam_w50'],
}


def qmap(b, h):
    out = b.copy()
    fb = np.isfinite(b)
    hh = np.sort(h[np.isfinite(h)])
    r = pd.Series(b[fb]).rank(pct=True).to_numpy()
    out[fb] = np.quantile(hh, np.clip(r - 0.5 / len(r), 0, 1))
    return out


def main():
    cal = E.get_calibration(verbose=False)
    Wh = cal['Wh']
    cols = E.wcols(Wh)
    parts = []
    for t in sys.argv[1].split(','):
        W = E.windows_for(D.discover_bench(D.ROOT / 'Logs' / f'LR2_HLI3_Tel_{t}', t))
        W = W[W['group'] == 'HumanFitted'].copy()
        W['match'] = W['match'] + '_' + W['actor_id'].astype(str)
        parts.append(W)
    Wb = pd.concat(parts, ignore_index=True)
    gb = Wb['match']

    def auc(Wx):
        return float(np.mean([S.c2st_auc(Wh[cols], Wx[cols], Wh['match'], gb, seed=s) for s in range(3)]))

    def abl(fs):
        Wq = Wb.copy()
        for c in fs:
            Wq[c] = qmap(Wb[c].to_numpy(float), Wh[c].to_numpy(float))
        return auc(Wq)

    base = auc(Wb)
    print(f'player windows {len(Wh)}, bot windows {len(Wb)}, detector AUC {base:.3f}')
    rows = []
    for c in cols:
        h = Wh[c].to_numpy(float); b = Wb[c].to_numpy(float)
        h, b = h[np.isfinite(h)], b[np.isfinite(b)]
        if len(h) < 10 or len(b) < 10:
            continue
        a = roc_auc_score(np.r_[np.zeros(len(h)), np.ones(len(b))], np.r_[h, b])
        rows.append((c, a, np.median(h), np.median(b)))
    rows.sort(key=lambda r: -abs(r[1] - 0.5))
    print('feature      single AUC   player     bot')
    for c, a, h, b in rows:
        print(f'{c:12s} {a:9.3f} {h:9.3f} {b:9.3f}')
    print('\nmatched one group at a time:')
    for k, v in GROUPS.items():
        print(f'  {k:62s} {abl(v):.3f}')
    print('matched cumulatively:')
    acc = []
    for k, v in GROUPS.items():
        acc += v
        print(f'  + {k:60s} {abl(acc):.3f}')
    allf = sum(GROUPS.values(), [])
    print('all but one group:')
    for k, v in GROUPS.items():
        print(f'  without {k:54s} {abl([c for c in allf if c not in v]):.3f}')


if __name__ == '__main__':
    main()
