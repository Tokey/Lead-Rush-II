"""Checks the finished files of a kit (what the game will load): py check_kit.py <kit> [instrument ...] [--png folder] [--brief]

Per instrument: tuning in cents against the root (worst and spread), start of the sound, loudness and how far neighbours and round robins
differ, loop joints, what is left at the end of a one shot, size. A line that needs a look ends with '<--' and the reason.
"""
import os
import sys

import numpy as np
import soundfile as sf

from kit_dsp import mtof, todb
from kit_file import DRUMS, read_kit, sample_path, quiet
import kit_measure as M

SLOW = {'padDark', 'padWarm', 'strings', 'brass', 'riser', 'downlift', 'texture1', 'texture2'}
FX = {'riser', 'downlift', 'impact', 'texture1', 'texture2', 'heartbeat'}


def read(kit, s):
    x, sr = sf.read(sample_path(kit, s['file']), dtype='float64', always_2d=True)
    return (x[:, 0] if x.shape[1] == 1 else x.T), sr


def base(name):
    return name.split('.')[-1]


def check(kit, name, d, png=None, brief=False):
    bad, rows, sizes, mem, total = [], [], 0, 0, 0.0
    for s in d['samples']:
        x, sr = read(kit, s)
        n = x.shape[-1]
        sizes += os.path.getsize(sample_path(kit, s['file']))
        mem += x.size
        total += x.size / sr
        r = dict(s=s, sr=sr, peak=float(todb(np.max(np.abs(x)))), lufs=M.loud(x, sr), n=n)
        r['on'], r['full'] = M.onset(x, sr)
        r['tail'] = M.tail_noise(x, sr)
        if s['loopEnd']:
            r['joint'], r['step'], r['jlev'] = M.joint(x, s['loopStart'], s['loopEnd'], sr)
            r['click'] = r['step'] if r['joint'] > 3 else -99.0
            if s['loopEnd'] > n:
                bad.append(f"{s['file']}: loop ends after the file")
        if base(name) not in DRUMS and base(name) not in FX:
            r['cents'], r['dis'] = M.f0(x, float(mtof(s['root'])), sr)
        rows.append(r)
    col = lambda k: np.array([r[k] for r in rows if k in r], float)
    lu = col('lufs')
    out = f"{name:10s} {len(rows):3d} files {sizes / 1e6:5.2f} MB {total:6.1f} s  gain {todb(d['gain']):6.1f} dB  LUFS {lu.mean():6.1f} ({lu.min():.1f}..{lu.max():.1f})"
    c = col('cents')
    if len(c):
        w = np.nanmax(np.abs(c))
        out += f"  cents worst {w:4.1f} mean {np.nanmean(c):+4.1f}"
        if w > 5 or np.any(np.isnan(c)):
            bad.append('tuning ' + ', '.join(f"{r['s']['file']} {r['cents']:+.0f}" for r in rows if not abs(r['cents']) <= 5)[:300])
    out += f"  start {np.max(col('on')):5.1f} ms"
    if base(name) not in SLOW and np.max(col('on')) > 5:
        bad.append('late start ' + ', '.join(f"{r['s']['file']} {r['on']:.1f}" for r in rows if r['on'] > 5)[:200])
    j = col('click')
    if len(j):
        out += '  joint clean' if j.max() <= -99 else f"  joint {j.max():5.1f} dB"
        out += f", level {np.max(np.abs(col('jlev'))):.1f}"
        if j.max() > -50:
            bad.append('click ' + ', '.join(f"{r['s']['file']} {r['step']:.0f}" for r in rows if r['click'] > -50)[:200])
    elif d['mode'] == 'oneshot':
        t = col('tail')
        out += f"  end {t.max():6.1f} dB"
        if t.max() > -48:
            bad.append(f'end at {t.max():.0f} dB')
    # neighbours: mean of a root against the next root
    near = lambda r: int(round(r['s']['root']))
    roots = sorted({near(r) for r in rows})
    if len(roots) > 1:
        m = [np.mean([r['lufs'] for r in rows if near(r) == q]) for q in roots]
        st = np.max(np.abs(np.diff(m)))
        out += f"  step {st:.1f} dB"
        if st > 2.0:
            bad.append('steps of level: ' + ' '.join(f'{v:.0f}' for v in m))
    if bad:
        out += '  <-- ' + ' | '.join(bad)
    print(out, flush=True)
    return dict(name=name, mb=sizes / 1e6, mem=mem / 1e6, seconds=total, rows=rows, bad=bad)


def sheet(kit, names, k, folder, per=8):
    """Spectrograms of the samples of the instruments, one row each."""
    import matplotlib
    matplotlib.use('Agg')
    import matplotlib.pyplot as plt
    from scipy import signal
    os.makedirs(folder, exist_ok=True)
    fig, ax = plt.subplots(len(names), per, figsize=(per * 2.6, len(names) * 2.1), squeeze=False)
    for i, n in enumerate(names):
        smp = k['instruments'][n]['samples']
        pick = [smp[int(q)] for q in np.unique(np.linspace(0, len(smp) - 1, min(per, len(smp))).astype(int))]
        for j in range(per):
            a = ax[i][j]
            a.tick_params(labelsize=5)
            if j >= len(pick):
                a.axis('off')
                continue
            x, sr = read(kit, pick[j])
            m = M.mono(x)
            nf = 1024 if len(m) / sr < 2 else 2048
            f, t, S = signal.stft(m, sr, nperseg=nf, noverlap=nf * 3 // 4, boundary=None, padded=len(m) < nf)
            L = 20 * np.log10(np.abs(S) + 1e-9)
            a.pcolormesh(t, np.maximum(f, 20), L, vmin=L.max() - 90, vmax=L.max(), cmap='magma', shading='auto')
            a.set_yscale('log')
            a.set_ylim(30, sr / 2)
            a.set_title(pick[j]['file'], fontsize=5)
    fig.tight_layout(pad=0.3)
    p = os.path.join(folder, f'{kit}_{names[0]}.png')
    fig.savefig(p, dpi=80)
    plt.close(fig)
    print('picture', p)


if __name__ == '__main__':
    quiet()
    a = sys.argv[1:]
    png = None
    if '--png' in a:
        i = a.index('--png')
        png = a[i + 1]
        del a[i:i + 2]
    kit = a[0]
    k = read_kit(kit)
    names = a[1:] or list(k['instruments'])
    if png:
        for i in range(0, len(names), 6):
            sheet(kit, names[i:i + 6], k, png)
    else:
        res = [check(kit, n, k['instruments'][n]) for n in names if n in k['instruments']]
        print(f"{kit}: {sum(r['mb'] for r in res):.1f} MB on disk, {sum(r['mem'] for r in res):.2f} million samples, "
              f"{sum(len(r['rows']) for r in res)} files, {sum(1 for r in res if r['bad'])} instruments to look at")
