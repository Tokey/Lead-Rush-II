"""Measures the sounds of a kit: pitch, start, level, noise floor, loop joints, spectrum. Nobody listens here, so everything is checked by number and picture."""
import numpy as np
from scipy import signal

from kit_dsp import SR, hp, lp, mtof, todb, mono


def f0(x, guess, sr=SR, span=70.0, harm=12, start=None, length=None):
    """Pitch near `guess` Hz: every partial says where the fundamental should be, the loud ones count more. Returns cents off guess and how
    far the partials disagree (cents)."""
    x = mono(np.asarray(x, float))
    n = len(x)
    a = int((start if start is not None else min(0.08, n / sr * 0.15)) * sr)
    b = min(n, a + int((length or 2.5) * sr))
    y = x[a:b]
    if len(y) < 256:
        return np.nan, np.nan
    w = signal.windows.blackmanharris(len(y))
    m = max(int(2 ** np.ceil(np.log2(len(y)) + 2)), 2 ** 18)
    s = np.abs(np.fft.rfft(y * w, m))
    df = sr / m
    res = 4.0 * sr / len(y)
    cents, weight = [], []
    for k in range(1, harm + 1):
        f = guess * k
        if f > sr * 0.42:
            break
        half = max(f * (2 ** (span / 1200) - 1), res * 0.75)
        if half > guess * 0.45:
            half = guess * 0.45
        i0, i1 = int((f - half) / df), int((f + half) / df) + 1
        i0 = max(i0, 1)
        seg = s[i0:i1]
        if len(seg) < 3:
            continue
        j = int(np.argmax(seg))
        if j in (0, len(seg) - 1):
            continue
        l, c, r = np.log(seg[j - 1:j + 2] + 1e-20)
        d = 0.5 * (l - r) / (l - 2 * c + r)
        fp = (i0 + j + d) * df
        cents.append(1200 * np.log2(fp / f))
        weight.append(seg[j] * k ** 0.5)
    if not cents:
        return np.nan, np.nan
    cents, weight = np.array(cents), np.array(weight)
    keep = weight > weight.max() * 0.02
    cents, weight = cents[keep], weight[keep]
    o = np.argsort(cents)
    cw = np.cumsum(weight[o]) / weight.sum()
    med = float(cents[o][np.searchsorted(cw, 0.5)])
    near = np.abs(cents - med) < 25
    c = float(np.sum(cents[near] * weight[near]) / np.sum(weight[near]))
    return c, float(np.sqrt(np.average((cents - c) ** 2, weights=weight)))


def detect(x, sr=SR, lo=30.0, hi=2000.0, start=None, length=0.6):
    """Pitch of an unknown sound by autocorrelation (Hz, clarity 0..1)."""
    x = mono(np.asarray(x, float))
    a = int((start if start is not None else min(0.1, len(x) / sr * 0.2)) * sr)
    y = x[a:a + int(length * sr)]
    y = hp(y - y.mean(), max(20.0, lo * 0.7), 2, sr)
    n = len(y)
    m = 2 ** int(np.ceil(np.log2(2 * n)))
    s = np.fft.rfft(y, m)
    r = np.fft.irfft(np.abs(s) ** 2, m)[:n]
    e = np.cumsum(y[::-1] ** 2)[::-1]
    lag = np.arange(n)
    norm = np.sqrt(np.maximum(e[0] - np.concatenate([[0], np.cumsum(y[::-1] ** 2)[:-1]]), 1e-12) * np.maximum(e, 1e-12))
    r = r / np.maximum(norm, 1e-12)
    i0, i1 = int(sr / hi), min(int(sr / lo), n - 2)
    seg = r[i0:i1]
    if len(seg) < 3:
        return np.nan, 0.0
    top = seg.max()
    pk, _ = signal.find_peaks(seg, height=top * 0.93)
    j = int(pk[0]) if len(pk) else int(np.argmax(seg))
    k = i0 + j
    if 0 < k < n - 1:
        l, c, rr = r[k - 1], r[k], r[k + 1]
        if l < c > rr:
            k = k + 0.5 * (l - rr) / (l - 2 * c + rr)
    return sr / k, float(top)


def onset(x, sr=SR, thr=-20.0):
    """ms until the sound is at -20 dB of its loudest ms, and until -3 dB of it (within the first part)."""
    a = np.abs(x if x.ndim == 1 else np.abs(x).max(0))
    k = max(1, int(sr * 0.001))
    e = np.sqrt(np.convolve(a * a, np.ones(k) / k, 'same'))
    p = e.max()
    i = int(np.argmax(e > p * 10 ** (thr / 20)))
    j = int(np.argmax(e > p * 10 ** (-3 / 20)))
    return i / sr * 1000, j / sr * 1000


def _kw(sr):
    # K weighting of BS.1770 for any rate
    f0_, g, q = 1681.974450955533, 3.999843853973347, 0.7071752369554196
    k = np.tan(np.pi * f0_ / sr)
    vh = 10 ** (g / 20)
    vb = vh ** 0.4996667741545416
    a0 = 1 + k / q + k * k
    s1 = [(vh + vb * k / q + k * k) / a0, 2 * (k * k - vh) / a0, (vh - vb * k / q + k * k) / a0, 1, 2 * (k * k - 1) / a0, (1 - k / q + k * k) / a0]
    f0_, q = 38.13547087602444, 0.5003270373238773
    k = np.tan(np.pi * f0_ / sr)
    a0 = 1 + k / q + k * k
    s2 = [1, -2, 1, 1, 2 * (k * k - 1) / a0, (1 - k / q + k * k) / a0]
    return np.array([s1, s2])


def loud(x, sr=SR, win=0.4, how='max'):
    """Loudness (LUFS) of the loudest window, or of all of it. A mono sound counts as if it came from both speakers."""
    y = np.atleast_2d(np.asarray(x, float))
    if y.shape[0] == 1:
        y = np.concatenate([y, y])
    y = signal.sosfilt(_kw(sr), y)
    p = (y ** 2).sum(0)
    n = int(win * sr)
    if how == 'all':
        return -0.691 + 10 * np.log10(p.mean() + 1e-15)
    if len(p) <= n:
        return -0.691 + 10 * np.log10(p.sum() / n + 1e-15)
    c = np.concatenate([[0], np.cumsum(p)])
    m = (c[n:] - c[:-n]) / n
    return -0.691 + 10 * np.log10(m.max() + 1e-15)


def joint(x, start, end, sr=SR):
    """The joint of a loop. Returns how much rougher it is than the roughest moments of the sound around it (dB, third difference), how far the
    last samples of the loop are from those before its start, which they have to stand for (dB against the sound; for a loop from the very
    start: the size of the step itself), and the change of level over the joint (dB). A click needs the first over 3 and the second over -50."""
    m = mono(x)
    n = min(4096, end - start)
    a = m[max(0, end - n):end]
    b = m[start:start + n]
    d = np.abs(np.diff(np.concatenate([a, b]), 3)) / 8
    k = len(a) - 1
    at = d[max(0, k - 3):k + 3].max()
    rms = np.sqrt(np.mean(m[start:end] ** 2)) + 1e-12
    ref = np.quantile(d, 0.995) + 1e-12
    lev = todb(np.sqrt(np.mean(b ** 2)) + 1e-12) - todb(np.sqrt(np.mean(a ** 2)) + 1e-12)
    far = at if start < 12 else np.max(np.abs(m[end - 8:end] - m[start - 8:start]))
    return float(todb(at / ref)), float(todb(far / rms)), float(lev)


BANDS = [(20, 60), (60, 120), (120, 250), (250, 500), (500, 1000), (1000, 2000), (2000, 4000), (4000, 8000), (8000, 16000)]


def bands(x, sr=SR):
    """Energy in each octave band in dB, whole sound (no window: a click at the very start counts in full)."""
    m = np.atleast_2d(x)
    s = 0
    for c in m:
        s = s + np.abs(np.fft.rfft(c)) ** 2
    f = np.fft.rfftfreq(m.shape[1], 1 / sr)
    return [10 * np.log10(np.sum(s[(f >= a) & (f < b)]) / m.shape[1] / sr * 2 + 1e-15) if b <= sr * 0.5 + 8000 else np.nan for a, b in BANDS]


def slope(x, sr=SR, lo=60, hi=10000):
    """dB per octave of the power spectrum density."""
    s = 0
    for c in np.atleast_2d(x):
        f, p = signal.welch(c, sr, nperseg=16384)
        s = s + p
    pts_f = 2 ** np.arange(np.log2(lo), np.log2(hi), 1 / 3)
    lev = [10 * np.log10(np.mean(s[(f >= a * 2 ** (-1 / 6)) & (f < a * 2 ** (1 / 6) + 3)]) + 1e-18) for a in pts_f]
    return float(np.polyfit(np.log2(pts_f), lev, 1)[0])


def tail_noise(x, sr=SR):
    """Level of the last 30 ms against the peak: the end of a one shot should be far down."""
    m = np.abs(x) if x.ndim == 1 else np.abs(x).max(0)
    k = int(0.03 * sr)
    e = np.sqrt(np.mean(m[-k - 64:-64] ** 2)) if len(m) > k + 64 else m[-1]
    return float(todb(e / (m.max() + 1e-12)))


def crest(x):
    x = np.asarray(x, float)
    return float(todb(np.max(np.abs(x))) - 10 * np.log10(np.mean(x ** 2) + 1e-15))
