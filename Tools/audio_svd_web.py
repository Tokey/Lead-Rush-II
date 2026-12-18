"""B309: the SVD's own shots from public-domain (CC0) recordings on Freesound.

User 12-18 05:42: "the SVD sounds awful. specially the silenced one." / "get new SVD sound from the web".
Before: the open shot (svd_plr) was clipped flat (first 50 ms only 2.6 dB under the peak), 2.8 s long and two thirds
below 200 Hz; the suppressed shot was the FAL's thin suppressed clip, with that open shot under it.

Sources (CC0, the HQ previews of the Freesound pages, kept in _Local/AudioSources/freesound_svd, not in git):
  182790  qubodup, "Sniper Fire": sniper rifle shots from a US government video (tags include dragunov)
  163460  LeMudCrab, "Sniper Shot": a high-powered rifle, one shot
  182815  qubodup, "Silenced Sniper Rifle": suppressed sniper shots from a US government video
  737570  areniporgen, "MacMillan Tac-50A1-R2 Suppressed": real, close, outdoors

User 12-18 05:5x: "svd shouould be more echo y .. ... have both be louder": every shot carries slap-backs off the
buildings (both sides, each later one duller), the clips run 2.2 s (suppressed 1.6 s), the drive is higher, and the
SVD's own echo clips (fireTail, from _Local/AudioSources/svd_original/fireTail) are 4 dB louder.

Writes firePlayer, fireFirstShot, firePlayerSuppressed and fireTail (6 takes each, 48 kHz stereo 16 bit) under
Assets/LR2/Audio/Weapons/SVD. Peaks are held at -1 dB by a smooth look-ahead limiter, not by clipping.

  python -E -P Tools/audio_svd_web.py <source dir> <SVD audio dir>
"""
import sys, os
import numpy as np, soundfile as sf
from scipy.signal import resample_poly, butter, sosfilt
from scipy.ndimage import maximum_filter1d

SR = 48000

def load(path):
    x, sr = sf.read(path, always_2d=True)
    if x.shape[1] == 1: x = np.repeat(x, 2, 1)
    if sr != SR: x = resample_poly(x, SR, sr, axis=0)
    return x

def cut(x, start, length, pre=0.003, fade_from=None):
    a = max(0, int((start - pre) * SR)); y = x[a:a + int(length * SR)].copy()
    n = len(y); fi = int(0.002 * SR); y[:fi] *= np.linspace(0, 1, fi)[:, None]
    f0 = int((fade_from if fade_from is not None else length * 0.6) * SR)
    if f0 < n: y[f0:] *= (np.cos(np.linspace(0, np.pi, n - f0)) * 0.5 + 0.5)[:, None] ** 1.5
    return y

def pitch(y, r):
    # r > 1 = higher and shorter (a smaller rifle than the .50); rational resample
    p, q = int(round(1000 / r)), 1000
    return resample_poly(y, p, q, axis=0)

def band(y, lo=None, hi=None, order=2):
    if lo and hi: sos = butter(order, [lo, hi], 'bandpass', fs=SR, output='sos')
    elif lo: sos = butter(order, lo, 'highpass', fs=SR, output='sos')
    else: sos = butter(order, hi, 'lowpass', fs=SR, output='sos')
    return sosfilt(sos, y, axis=0)

def thump(n, f0=78, f1=44, dur=0.16, seed=0):
    t = np.arange(n) / SR; f = f1 + (f0 - f1) * np.exp(-t / 0.035)
    s = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t / (dur / 3))
    s[:int(0.0015 * SR)] *= np.linspace(0, 1, int(0.0015 * SR))
    return np.repeat(s[:, None], 2, 1)

def echo(y, wet, seed, length):
    """Slap-backs of the first 0.15 s of the shot off walls left and right; later ones duller. Returns y padded to length."""
    rng = np.random.default_rng(seed); n = int(length * SR)
    out = np.zeros((n, 2)); out[:min(n, len(y))] = y[:n]
    src = y[:int(0.15 * SR)].mean(1)
    taps = [(0.085, 0.55, 6500), (0.16, 0.46, 5000), (0.27, 0.38, 3800), (0.42, 0.30, 2800), (0.63, 0.23, 2000), (0.92, 0.16, 1400), (1.30, 0.11, 1000)]
    for t, g, hz in taps:
        smear = rng.standard_normal(int(0.025 * SR)) * np.exp(-np.arange(int(0.025 * SR)) / (0.006 * SR))
        e = np.convolve(band(src, None, hz), smear)[:int(0.4 * SR)]
        e /= np.abs(e).max() + 1e-9
        for ch, side in ((0, 1.0), (1, -1.0)):
            d = int(t * (1 + side * rng.uniform(0.03, 0.08)) * SR)
            if d >= n: continue
            seg = e[:n - d] * g * wet * (1.0 if side * rng.uniform(-1, 1) > -0.3 else 0.7)
            out[d:d + len(seg), ch] += seg
    f0 = int(length * 0.62 * SR); out[f0:] *= (np.cos(np.linspace(0, np.pi, n - f0)) * 0.5 + 0.5)[:, None] ** 1.5
    return out

def limit(y, ceiling=0.891, look=0.0015, release=0.035):
    a = np.abs(y).max(1); w = int(look * SR) * 2 + 1
    need = np.minimum(1.0, ceiling / np.maximum(maximum_filter1d(a, w), 1e-9))
    g = np.empty_like(need); cur = 1.0; rel = np.exp(-1 / (release * SR))
    for i in range(len(need)):
        cur = need[i] if need[i] < cur else need[i] + (cur - need[i]) * rel
        g[i] = cur
    out = y * g[:, None]
    return np.clip(out, -ceiling, ceiling)

def master(y, drive, length):
    y = y[:int(length * SR)]
    y = y / (np.abs(y).max() + 1e-9) * drive
    # two stages: a fast one (5 ms) takes the spike of the crack alone, so the body after it is not held down with it
    return limit(limit(y, ceiling=1.6, release=0.005))

def rms_db(y, a, b): s = y[int(a * SR):int(b * SR)].mean(1); return 20 * np.log10(np.sqrt((s ** 2).mean()) + 1e-9)

def main(src, out):
    fire = load(os.path.join(src, '182790_71257.mp3'))
    close = load(os.path.join(src, '163460_2263027.mp3'))
    supsn = load(os.path.join(src, '182815_71257.mp3'))
    tac = load(os.path.join(src, '737570_15072041.mp3'))
    # takes of the open shot: (source, onset s, length, fade from); the 2nd and 3rd stop before the next shot
    takes = [(fire, 0.420, 1.60, 0.9), (fire, 3.850, 1.60, 0.9), (fire, 2.160, 0.70, 0.42),
             (fire, 2.875, 0.95, 0.55), (close, 0.035, 0.62, 0.40), (fire, 0.420, 1.60, 0.9)]
    rates = [1.0, 0.985, 1.01, 0.995, 0.96, 1.025]
    os.makedirs(os.path.join(out, 'firePlayer'), exist_ok=True)
    os.makedirs(os.path.join(out, 'fireFirstShot'), exist_ok=True)
    os.makedirs(os.path.join(out, 'firePlayerSuppressed'), exist_ok=True)
    os.makedirs(os.path.join(out, 'fireTail'), exist_ok=True)
    report = []
    for i, ((s, on, ln, ff), r) in enumerate(zip(takes, rates), 1):
        y = pitch(cut(s, on, ln, fade_from=ff), r)
        y = y / (np.abs(y).max() + 1e-9)
        # weight from the shooter's place: the recordings are from a few metres away; a low thump of the 7.62x54R and a
        # little more of the 120-400 Hz body, under the recorded crack
        body = band(y, 120, 400) * 0.55
        th = thump(len(y), 80 - i * 2, 44, 0.17) * 0.42
        mix = echo(y + body + th, 0.85, 309 + i, 2.2)
        for name, drive, extra in (('firePlayer', 7.5, 1.0), ('fireFirstShot', 8.0, 1.0)):
            z = master(mix * extra, drive, 2.2)
            sf.write(os.path.join(out, name, f'svd_{"plr" if name == "firePlayer" else "first"}_{i:02d}.wav'), z, SR, subtype='PCM_16')
            report.append(f'{name} {i}: {len(z)/SR:.2f}s 0-50ms {rms_db(z,0,.05):.1f} 50-200 {rms_db(z,.05,.2):.1f} 0.2-0.6 {rms_db(z,.2,.6):.1f}')
    # suppressed: the suppressed sniper rifle's shot (a tight pop with its crack: 7.62x54R stays supersonic, a suppressor
    # takes the blast, not the crack) over the first 0.3 s of the Tac-50's suppressed report, raised (a smaller bore) for
    # weight. The Tac-50 recording rolls on at -12 dB for two seconds outdoors: cut, the game adds its own echo.
    cracks = [(supsn, 1.015), (supsn, 3.020), (supsn, 1.015), (supsn, 3.020), (supsn, 1.015), (supsn, 3.020)]
    tac_rates = [1.10, 1.14, 1.07, 1.12, 1.16, 1.09]
    for i, ((cs, con), tr) in enumerate(zip(cracks, tac_rates), 1):
        c = cut(cs, con, 0.62, pre=0.002, fade_from=0.25); c /= np.abs(c).max() + 1e-9
        b = pitch(cut(tac, 0.015, 0.34, fade_from=0.10), tr); b /= np.abs(b).max() + 1e-9
        th = thump(len(c), 66, 40, 0.10) * 0.30
        mix = c + th
        mix[:len(b)] += b * (0.50 + 0.06 * (i % 3))
        z = master(echo(mix, 0.6, 409 + i, 1.6), 6.0, 1.6)
        sf.write(os.path.join(out, 'firePlayerSuppressed', f'svd_sup_plr_{i:02d}.wav'), z, SR, subtype='PCM_16')
        report.append(f'sup {i}: {len(z)/SR:.2f}s 0-50ms {rms_db(z,0,.05):.1f} 50-200 {rms_db(z,.05,.2):.1f} 0.2-0.6 {rms_db(z,.2,.6):.1f}')
    tails = os.path.join(os.path.dirname(os.path.dirname(src.rstrip('/\\'))), 'AudioSources', 'svd_original', 'fireTail')
    tails = tails if os.path.isdir(tails) else os.path.join(src, '..', 'svd_original', 'fireTail')
    for f in sorted(os.listdir(tails)) if os.path.isdir(tails) else []:
        if not f.endswith('.wav'): continue
        x, sr = sf.read(os.path.join(tails, f), always_2d=True)
        z = limit(x * 10 ** (4 / 20))
        sf.write(os.path.join(out, 'fireTail', f), z, sr, subtype='PCM_16')
        report.append(f'tail {f}: {len(z)/sr:.2f}s peak {20*np.log10(np.abs(z).max()):.1f} 0-0.5 {rms_db(z,0,.5):.1f}')
    print('\n'.join(report))

if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2])
