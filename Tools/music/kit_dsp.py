"""Signal processing for make_kit.py (the instrument kits of the live score).

Everything works on numpy arrays of float64 with time along the last axis (mono: [n], stereo: [2, n]) at 48 kHz unless a
rate is given. No other package than numpy and scipy, so that the kits can be built again on any machine.
"""
import numpy as np
from scipy import signal
from scipy.fft import rfft, irfft, rfftfreq, next_fast_len

SR = 48000


# ---------------------------------------------------------------- units
def db(v):
    return 10.0 ** (np.asarray(v, float) / 20.0)


def todb(v):
    return 20.0 * np.log10(np.maximum(np.abs(v), 1e-12))


def mtof(m):
    return 440.0 * 2.0 ** ((np.asarray(m, float) - 69.0) / 12.0)


def ftom(f):
    return 69.0 + 12.0 * np.log2(np.asarray(f, float) / 440.0)


def secs(s, sr=SR):
    return int(round(s * sr))


def times(n, sr=SR):
    return np.arange(n) / sr


# ---------------------------------------------------------------- filters that stand still
def lp(x, fc, order=2, sr=SR):
    return signal.sosfilt(signal.butter(order, min(fc, sr * 0.49), 'low', fs=sr, output='sos'), x)


def hp(x, fc, order=2, sr=SR):
    return signal.sosfilt(signal.butter(order, fc, 'high', fs=sr, output='sos'), x)


def bp(x, lo, hi, order=2, sr=SR):
    return hp(lp(x, hi, order, sr), lo, order, sr)


def lp0(x, fc, order=2, sr=SR):
    """Low pass without phase shift."""
    return signal.sosfiltfilt(signal.butter(order, min(fc, sr * 0.49), 'low', fs=sr, output='sos'), x)


def hp0(x, fc, order=2, sr=SR):
    return signal.sosfiltfilt(signal.butter(order, fc, 'high', fs=sr, output='sos'), x)


def _rbj(kind, f, gain=0.0, q=0.707, sr=SR):
    a = 10.0 ** (gain / 40.0)
    w = 2.0 * np.pi * min(f, sr * 0.49) / sr
    c, s = np.cos(w), np.sin(w)
    al = s / (2.0 * q)
    if kind == 'peak':
        b = [1 + al * a, -2 * c, 1 - al * a]
        d = [1 + al / a, -2 * c, 1 - al / a]
    elif kind == 'low':
        r = 2 * np.sqrt(a) * al
        b = [a * ((a + 1) - (a - 1) * c + r), 2 * a * ((a - 1) - (a + 1) * c), a * ((a + 1) - (a - 1) * c - r)]
        d = [(a + 1) + (a - 1) * c + r, -2 * ((a - 1) + (a + 1) * c), (a + 1) + (a - 1) * c - r]
    elif kind == 'high':
        r = 2 * np.sqrt(a) * al
        b = [a * ((a + 1) + (a - 1) * c + r), -2 * a * ((a - 1) + (a + 1) * c), a * ((a + 1) + (a - 1) * c - r)]
        d = [(a + 1) - (a - 1) * c + r, 2 * ((a - 1) - (a + 1) * c), (a + 1) - (a - 1) * c - r]
    elif kind == 'band':
        b = [al, 0, -al]
        d = [1 + al, -2 * c, 1 - al]
    elif kind == 'notch':
        b = [1, -2 * c, 1]
        d = [1 + al, -2 * c, 1 - al]
    elif kind == 'reslp':
        b = [(1 - c) / 2, 1 - c, (1 - c) / 2]
        d = [1 + al, -2 * c, 1 - al]
    elif kind == 'reshp':
        b = [(1 + c) / 2, -(1 + c), (1 + c) / 2]
        d = [1 + al, -2 * c, 1 - al]
    else:
        raise ValueError(kind)
    b, d = np.array(b, float), np.array(d, float)
    return np.concatenate([b / d[0], d / d[0]])[None, :]


def eq(x, *bands, sr=SR):
    """bands: (kind, frequency, gain in dB, q) with kind peak, low, high, band, notch, reslp, reshp."""
    for b in bands:
        kind, f = b[0], b[1]
        gain = b[2] if len(b) > 2 else 0.0
        q = b[3] if len(b) > 3 else 0.707
        x = signal.sosfilt(_rbj(kind, f, gain, q, sr), x)
    return x


def minphase_fir(freqs, gains_db, n=2048, sr=SR):
    """Minimum phase filter with the wanted curve (points joined on a log axis)."""
    m = 8 * n
    f = rfftfreq(m, 1 / sr)
    lf = np.log2(np.maximum(f, 5.0))
    g = np.interp(lf, np.log2(np.asarray(freqs, float)), np.asarray(gains_db, float))
    mag = np.log(10.0 ** (g / 20.0))
    cep = irfft(mag, m)
    w = np.zeros(m)
    w[0] = 1
    w[1:m // 2] = 2
    w[m // 2] = 1
    h = irfft(np.exp(rfft(cep * w)), m)[:n]
    fade = np.ones(n)
    fade[n // 2:] = np.cos(np.linspace(0, np.pi / 2, n - n // 2)) ** 2
    return h * fade


def conv(x, h, tail=False):
    """FFT convolution along the last axis; h may be [n] or [2, n]."""
    x = np.asarray(x, float)
    h = np.asarray(h, float)
    n = x.shape[-1] + h.shape[-1] - 1
    m = next_fast_len(n, True)
    y = irfft(rfft(x, m) * rfft(h, m), m)[..., :n]
    return y if tail else y[..., :x.shape[-1]]


def curve_eq(x, freqs, gains_db, n=2048, sr=SR):
    return conv(x, minphase_fir(freqs, gains_db, n, sr))


# ---------------------------------------------------------------- rates
def up(x, k):
    return signal.resample_poly(x, k, 1, axis=-1) if k > 1 else x


def down(x, k):
    return signal.resample_poly(x, 1, k, axis=-1) if k > 1 else x


def resample(x, a, b):
    """From rate a to rate b."""
    if a == b:
        return x
    g = np.gcd(int(a), int(b))
    return signal.resample_poly(x, int(b) // g, int(a) // g, axis=-1, window=('kaiser', 9.0))


def repitch(x, semitones):
    """Plays x faster or slower (sinc interpolation through a rational ratio)."""
    if abs(semitones) < 1e-4:
        return x
    r = 2.0 ** (semitones / 12.0)
    from fractions import Fraction
    f = Fraction(1.0 / r).limit_denominator(1200)
    return signal.resample_poly(x, f.numerator, f.denominator, axis=-1, window=('kaiser', 9.0))


# ---------------------------------------------------------------- oscillators
def _blep(t, dt):
    out = np.zeros_like(t)
    a = t < dt
    u = t[a] / dt[a]
    out[a] = u + u - u * u - 1.0
    b = t > 1.0 - dt
    u = (t[b] - 1.0) / dt[b]
    out[b] = u * u + u + u + 1.0
    return out


def saw(freq, n, phase=0.0, sr=SR * 4, curve=0.0):
    """Band limited falling saw, freq a number or a curve. curve > 0 bends the ramp like the capacitor of an analogue oscillator."""
    f = np.broadcast_to(np.asarray(freq, float), (n,))
    dt = f / sr
    ph = (phase + np.cumsum(dt) - dt[0]) % 1.0
    s = 1.0 - 2.0 * ph
    if curve > 0:
        e = (np.exp(-curve * ph) - np.exp(-curve)) / (1.0 - np.exp(-curve))
        s = 2.0 * e - 1.0
    return s + _blep(ph, dt)


def pulse(freq, n, width=0.5, phase=0.0, sr=SR * 4):
    f = np.broadcast_to(np.asarray(freq, float), (n,))
    w = np.broadcast_to(np.asarray(width, float), (n,))
    dt = f / sr
    ph = (phase + np.cumsum(dt) - dt[0]) % 1.0
    p2 = (ph + 1.0 - w) % 1.0
    s = np.where(ph < w, 1.0, -1.0) + _blep(ph, dt) - _blep(p2, dt)
    return s - (2.0 * w - 1.0)


def sine(freq, n, phase=0.0, sr=SR):
    f = np.broadcast_to(np.asarray(freq, float), (n,))
    ph = phase + (np.cumsum(f) - f[0]) / sr
    return np.sin(2.0 * np.pi * ph)


def drift(n, rng, cents=3.0, rate=0.7, sr=SR, periodic=False):
    """Slow random walk of the pitch of an analogue oscillator, as a frequency factor. periodic: first and last value meet."""
    k = max(8, int(n / sr * rate * 4) + 5)
    pts = rng.normal(0, 1, k)
    if periodic:
        pts = np.concatenate([pts, pts[:3]])
        xs = np.arange(len(pts)) / k
        from scipy.interpolate import CubicSpline
        p2 = pts.copy()
        p2 = np.concatenate([pts[:k], pts[:1]])
        cs = CubicSpline(np.arange(k + 1) / k, p2, bc_type='periodic')
        y = cs(np.arange(n) / n)
        y -= y.mean()
    else:
        from scipy.interpolate import CubicSpline
        cs = CubicSpline(np.linspace(0, 1, k), pts)
        y = cs(np.arange(n) / n)
    y = y / (np.std(y) + 1e-9)
    return 2.0 ** (cents * 0.5 * y / 1200.0)


def noise(n, rng, tilt_db=0.0, sr=SR):
    """Gaussian noise with a slope in dB per octave (0 white, -3 pink, -6 brown)."""
    m = next_fast_len(n, True)
    x = rng.normal(0, 1, m)
    if tilt_db:
        s = rfft(x)
        f = np.maximum(rfftfreq(m, 1 / sr), 10.0)
        s *= (f / 1000.0) ** (tilt_db / 6.0206)
        x = irfft(s, m)
    x = x[:n]
    return x / (np.std(x) + 1e-12)


def noise_periodic(n, rng, tilt_db=0.0, sr=SR):
    """Noise that repeats without a joint after n samples (n of any size)."""
    x = rng.normal(0, 1, n)
    s = np.fft.rfft(x)
    f = np.maximum(np.fft.rfftfreq(n, 1 / sr), 10.0)
    s *= (f / 1000.0) ** (tilt_db / 6.0206)
    x = np.fft.irfft(s, n)
    return x / (np.std(x) + 1e-12)


# ---------------------------------------------------------------- filters that move; x is [voices, n], one step per sample for all voices
def ladder(x, fc, res=0.3, sr=SR, drive=1.0, poles=4):
    """Transistor ladder low pass, solved without delay in the feedback, every stage bends (tanh). fc: Hz, a number, [n] or [voices, n].
    res 0..1 (1 starts to sing). Run it at 96 kHz or more. poles 2 or 4 (where the output is taken)."""
    x = np.atleast_2d(np.asarray(x, float)) * drive
    v, n = x.shape
    f = np.tan(np.pi * np.minimum(np.asarray(fc, float), sr * 0.45) / sr)
    f = np.broadcast_to(f, (v, n)).T.copy()
    r = 4.0 * np.broadcast_to(np.asarray(res, float), (v,)).copy()
    xt = x.T
    out = np.empty((n, v))
    s0 = np.zeros(v); s1 = np.zeros(v); s2 = np.zeros(v); s3 = np.zeros(v)
    zi = np.zeros(v)
    tanh = np.tanh

    def shape(a):
        # tanh(a) / a without a division by nothing, good to 1e-4 up to |a| = 3, then flat
        q = a * a
        return ((q + 105.0) * q + 945.0) / ((15.0 * q + 420.0) * q + 945.0)

    for i in range(n):
        g = f[i]
        xi = xt[i]
        ih = 0.5 * (xi + zi)
        zi = xi
        # clamp to where the fraction above is a good tanh
        t0 = shape(np.clip(ih - r * s3, -4.0, 4.0))
        t1 = shape(np.clip(s0, -4.0, 4.0))
        t2 = shape(np.clip(s1, -4.0, 4.0))
        t3 = shape(np.clip(s2, -4.0, 4.0))
        t4 = shape(np.clip(s3, -4.0, 4.0))
        g0 = 1.0 / (1.0 + g * t1)
        g1 = 1.0 / (1.0 + g * t2)
        g2 = 1.0 / (1.0 + g * t3)
        g3 = 1.0 / (1.0 + g * t4)
        f3 = g * t3 * g3
        f2 = g * t2 * g2 * f3
        f1 = g * t1 * g1 * f2
        f0 = g * t0 * g0 * f1
        y3 = (g3 * s3 + f3 * g2 * s2 + f2 * g1 * s1 + f1 * g0 * s0 + f0 * xi) / (1.0 + r * f0)
        xx = t0 * (xi - r * y3)
        y0 = t1 * g0 * (s0 + g * xx)
        y1 = t2 * g1 * (s1 + g * y0)
        y2 = t3 * g2 * (s2 + g * y1)
        s0 = s0 + 2.0 * g * (xx - y0)
        s1 = s1 + 2.0 * g * (y0 - y1)
        s2 = s2 + 2.0 * g * (y1 - y2)
        s3 = s3 + 2.0 * g * (y2 - t4 * y3)
        out[i] = y3 if poles == 4 else s1
    return out.T


def svf(x, fc, q=0.8, sr=SR, kind='lp'):
    """Clean 12 dB state variable filter with a moving cutoff. x [voices, n]."""
    x = np.atleast_2d(np.asarray(x, float))
    v, n = x.shape
    g = np.tan(np.pi * np.minimum(np.asarray(fc, float), sr * 0.45) / sr)
    g = np.broadcast_to(g, (v, n)).T.copy()
    k = 1.0 / np.broadcast_to(np.asarray(q, float), (v, n)).T.copy()
    a1 = 1.0 / (1.0 + g * (g + k))
    a2 = g * a1
    a3 = g * a2
    xt = x.T
    s1 = np.zeros(v); s2 = np.zeros(v)
    out = np.empty((n, v))
    for i in range(n):
        v3 = xt[i] - s2
        v1 = a1[i] * s1 + a2[i] * v3
        v2 = s2 + a2[i] * s1 + a3[i] * v3
        s1 = 2.0 * v1 - s1
        s2 = 2.0 * v2 - s2
        if kind == 'lp':
            out[i] = v2
        elif kind == 'bp':
            out[i] = v1 * k[i]
        else:
            out[i] = xt[i] - k[i] * v1 - v2
    return out.T


def moving_lp(x, fc, res=0.0, sr=SR, steps=5, poles=4):
    """Clean low pass with a slowly moving cutoff, drawn from a row of filters that stand still, cross faded: quick, for pads. x [n] or [2, n], fc [n]."""
    fc = np.asarray(fc, float)
    lo, hi = fc.min(), fc.max() * 1.0001
    k = max(2, int(np.ceil(np.log2(hi / lo) * steps)) + 1)
    pos = np.log(fc / lo) / np.log(hi / lo) * (k - 1)
    y = np.zeros_like(np.asarray(x, float))
    qs = ((0.541, 1.307) if poles == 4 else (0.707,))
    for i in range(k):
        w = np.clip(1.0 - np.abs(pos - i), 0, 1)
        if w.max() <= 0:
            continue
        c = lo * (hi / lo) ** (i / (k - 1))
        z = x
        for j, q in enumerate(qs):
            z = signal.sosfilt(_rbj('reslp', c, 0, q * (1 + 1.5 * res * (j == len(qs) - 1)), sr), z)
        y = y + z * w
    return y


def moved(x, delay, sr=SR):
    """x read through a delay (seconds) that moves: chorus, ensemble, tape."""
    from scipy.ndimage import map_coordinates
    n = x.shape[-1]
    at = np.arange(n) - np.asarray(delay, float) * sr
    return map_coordinates(np.asarray(x, float), [at], order=3, mode='constant', cval=0.0)


# ---------------------------------------------------------------- level over time
def adsr(n, a, d, s, r=0.0, hold=0.0, sr=SR, curve=3.0):
    """Attack, hold, exponential fall to s; r = fade at the very end."""
    t = np.arange(n) / sr
    e = np.ones(n)
    if a > 0:
        k = t < a
        e[k] = (1 - np.exp(-curve * t[k] / a)) / (1 - np.exp(-curve))
    k = t >= a + hold
    e[k] = s + (1 - s) * np.exp(-(t[k] - a - hold) / max(d, 1e-4))
    if r > 0:
        m = min(n, secs(r, sr))
        e[-m:] *= np.cos(np.linspace(0, np.pi / 2, m)) ** 2
    return e


def fall(n, tau, sr=SR, delay=0.0):
    t = np.arange(n) / sr - delay
    return np.where(t >= 0, np.exp(-np.maximum(t, 0) / tau), 0.0)


def fade_out(x, s, sr=SR, power=2.0):
    m = min(x.shape[-1], secs(s, sr))
    x = np.array(x, float)
    x[..., -m:] *= np.cos(np.linspace(0, np.pi / 2, m)) ** power
    return x


def fade_in(x, s, sr=SR):
    m = min(x.shape[-1], secs(s, sr))
    x = np.array(x, float)
    x[..., :m] *= np.sin(np.linspace(0, np.pi / 2, m)) ** 2
    return x


def follow(x, att, rel, sr=SR, hop=16):
    """Envelope follower (peak, one value per hop, then drawn out to every sample). x [n] or [2, n] (linked)."""
    a = np.abs(x)
    if a.ndim > 1:
        a = a.max(0)
    n = len(a)
    k = (n + hop - 1) // hop
    p = np.zeros(k * hop)
    p[:n] = a
    p = p.reshape(k, hop).max(1)
    ca = np.exp(-hop / (sr * max(att, 1e-5)))
    cr = np.exp(-hop / (sr * max(rel, 1e-5)))
    e = np.empty(k)
    s = 0.0
    for i, v in enumerate(p.tolist()):
        c = ca if v > s else cr
        s = v + (s - v) * c
        e[i] = s
    return np.interp(np.arange(n), np.arange(k) * hop + hop * 0.5, e)


def compress(x, thr=-18.0, ratio=4.0, att=0.005, rel=0.08, knee=6.0, makeup=0.0, mix=1.0, look=0.0, sr=SR, detector=None):
    e = todb(follow(x if detector is None else detector, att, rel, sr) + 1e-9)
    o = e - thr
    g = np.where(o <= -knee / 2, 0.0, np.where(o >= knee / 2, o * (1 / ratio - 1), (1 / ratio - 1) * (o + knee / 2) ** 2 / (2 * knee)))
    if look > 0:
        k = secs(look, sr)
        g = np.concatenate([g[k:], np.full(k, g[-1])])
    y = x * db(g + makeup)
    return y if mix >= 1 else x * (1 - mix) + y * mix


def transient(x, attack=0.0, sustain=0.0, sr=SR, fast=0.0008, slow=0.025, rel=0.08):
    """Shapes the hit against its tail, both in dB (at the most)."""
    f = follow(x, fast, rel, sr, 8)
    s = follow(x, slow, rel, sr, 8)
    d = todb(f + 1e-6) - todb(s + 1e-6)
    a = np.clip(d / 12.0, 0, 1)
    t = np.clip(1.0 - d / 6.0, 0, 1)
    g = attack * a + sustain * t
    k = np.ones(48) / 48
    g = np.convolve(g, k, 'same')
    return x * db(g)


def limit(x, ceiling=-1.0, rel=0.05, look=0.0015, sr=SR):
    c = db(ceiling)
    a = np.abs(x)
    if a.ndim > 1:
        a = a.max(0)
    k = max(1, secs(look, sr))
    from scipy.ndimage import maximum_filter1d
    p = maximum_filter1d(a, 2 * k + 1)
    need = np.minimum(1.0, c / np.maximum(p, 1e-9))
    # slow way back, then smoothed over the look ahead
    inv = 1.0 / need
    env = follow(inv - 1.0, 1e-5, rel, sr, 8) + 1.0
    g = np.minimum(need, 1.0 / env)
    w = np.hanning(2 * k + 1)
    g = np.convolve(np.pad(g, k, mode='edge'), w / w.sum(), 'valid')
    return np.clip(x * g, -c, c)


# ---------------------------------------------------------------- bending
def sat(x, drive=2.0, bias=0.0, kind='tanh', os=4, level=True):
    """Wave shaper with oversampling. drive: gain before the bend; level: brings the loudness back to that of x."""
    y = up(x, os) * drive
    if kind == 'tanh':
        z = np.tanh(y + bias) - np.tanh(bias)
    elif kind == 'tube':      # soft below, harder above: even harmonics
        a = y + bias
        z = np.where(a > 0, 1 - np.exp(-a), -1.3 * (1 - np.exp(a / 1.3)))
        b0 = (1 - np.exp(-bias)) if bias > 0 else -1.3 * (1 - np.exp(bias / 1.3))
        z = z - b0
    elif kind == 'hard':      # diode clipper, edges a little round
        a = y + bias
        z = a / (1 + np.abs(a) ** 6) ** (1 / 6) - bias / (1 + abs(bias) ** 6) ** (1 / 6)
    elif kind == 'fuzz':      # fold a little, then clip
        a = y + bias
        z = np.sin(np.clip(a, -np.pi * 0.62, np.pi * 0.62)) - np.sin(np.clip(bias, -1.9, 1.9))
    else:
        raise ValueError(kind)
    z = down(z, os)[..., :x.shape[-1]]
    if level:
        z = z * (np.sqrt(np.mean(x ** 2) + 1e-20) / np.sqrt(np.mean(z ** 2) + 1e-20))
    return z


def tape(x, drive=1.4, sr=SR):
    """Tape: highs pressed harder than lows, soft bend, a small bump at the bottom, silk off the top."""
    y = eq(x, ('high', 4000, 5.0, 0.6), sr=sr)
    y = sat(y, drive, 0.04)
    y = eq(y, ('high', 4000, -5.0, 0.6), ('peak', 70, 1.2, 0.8), sr=sr)
    return lp(y, 17500, 1, sr)


def dcblock(x, fc=18.0, sr=SR):
    return hp(x, fc, 2, sr)


# ---------------------------------------------------------------- rooms
def room_ir(rng, size=(8.0, 6.0, 3.2), t60=0.5, bright=0.5, early=1.0, late=1.0, predelay=0.0, length=None, spread=1.0, sr=SR, src=None, mic=None):
    """Stereo room [2, n]: image sources up to third order for the early part, then noise that dies faster at the top.
    bright 0..1: how long the treble lives. The direct sound is not in it."""
    size = np.array(size, float)
    src = np.array(src if src is not None else size * [0.37, 0.41, 0.35], float)
    mid = np.array(mic if mic is not None else size * [0.62, 0.58, 0.5], float)
    n = secs(length or t60 * 1.3 + 0.03, sr)
    out = np.zeros((2, n))
    c = 343.0
    refl = 10 ** (-3 * (np.prod(size) / (2 * (size[0] * size[1] + size[1] * size[2] + size[0] * size[2])) * 4) / (c * max(t60, 0.05)))
    refl = np.sqrt(np.clip(refl, 0.05, 0.95)) * 0.96
    direct = np.linalg.norm(src - mid)
    for ch, off in enumerate((-0.35 * spread, 0.35 * spread)):
        m = mid + np.array([off, 0.08 * np.sign(off), 0.0])
        R = range(-3, 4)
        for ix in R:
            for iy in R:
                for iz in R:
                    order = abs(ix) + abs(iy) + abs(iz)
                    if order == 0 or order > 4:
                        continue
                    p = np.array([ix * size[0] + (src[0] if ix % 2 == 0 else size[0] - src[0]),
                                  iy * size[1] + (src[1] if iy % 2 == 0 else size[1] - src[1]),
                                  iz * size[2] + (src[2] if iz % 2 == 0 else size[2] - src[2])])
                    d = np.linalg.norm(p - m)
                    tt = (d - direct) / c + predelay
                    i = tt * sr
                    j = int(i)
                    if j < 1 or j >= n - 2:
                        continue
                    a = refl ** order * direct / d * (1 if (ix + iy + iz) % 2 == 0 else -1)
                    fr = i - j
                    out[ch, j] += a * (1 - fr)
                    out[ch, j + 1] += a * fr
    fc = 2500 + 9000 * bright
    out = lp(out, fc, 1, sr) * early
    # late part: bands of noise, each with its own time to die
    t = np.arange(n) / sr
    mix = secs(min(0.05, 0.0025 * np.prod(size) ** 0.5) + predelay, sr)
    tail = np.zeros((2, n))
    edges = [0, 180, 500, 1400, 3500, 7500, 20000]
    lives = np.array([1.15, 1.1, 1.0, 0.55 + 0.45 * bright, 0.3 + 0.55 * bright, 0.16 + 0.5 * bright])
    lev = np.array([0.9, 1.0, 1.0, 0.85, 0.6 + 0.3 * bright, 0.35 + 0.45 * bright])
    for k in range(6):
        z = rng.normal(0, 1, (2, n))
        if edges[k] > 0:
            z = hp(z, edges[k], 2, sr)
        if edges[k + 1] < 19000:
            z = lp(z, edges[k + 1], 2, sr)
        tail += z * lev[k] * 10 ** (-3 * t / (t60 * lives[k]))
    ramp = np.clip((t - predelay) / max(mix / sr - predelay, 1e-3), 0, 1) ** 1.5
    tail *= ramp
    ee = np.sqrt(np.sum(out ** 2) / 2) + 1e-9
    te = np.sqrt(np.sum(tail ** 2) / 2) + 1e-9
    y = out / ee * early + tail / te * late
    y = hp(y, 60, 1, sr)
    y = fade_out(y, min(0.05, n / sr * 0.2), sr)
    return y / np.sqrt(np.sum(y ** 2) / 2)


def room(x, ir, wet=0.2, dry=1.0, tail=0.3, sr=SR, pre_hp=0.0, pre_lp=0.0):
    """Adds a room to a mono or stereo sound; the result is stereo and longer by tail seconds. wet = level against the dry sound."""
    x = np.asarray(x, float)
    st = x if x.ndim == 2 else np.stack([x, x])
    n = st.shape[-1] + secs(tail, sr)
    d = np.zeros((2, n))
    d[:, :st.shape[-1]] = st
    s = d
    if pre_hp:
        s = hp(s, pre_hp, 2, sr)
    if pre_lp:
        s = lp(s, pre_lp, 2, sr)
    w = conv(s, ir, True)[..., :n]
    return d * dry + w * wet


# ---------------------------------------------------------------- stereo
def pan2(x, p):
    a = (np.clip(p, -1, 1) + 1) * np.pi / 4
    return np.stack([x * np.cos(a), x * np.sin(a)]) * np.sqrt(2) * 0.7071


def width(x, w, low=0.0, sr=SR):
    """Side level; below low Hz everything goes to the middle."""
    m = 0.5 * (x[0] + x[1])
    s = 0.5 * (x[0] - x[1]) * w
    if low:
        s = hp(s, low, 2, sr)
    return np.stack([m + s, m - s])


def mono(x):
    return x if x.ndim == 1 else x.mean(0)


# ---------------------------------------------------------------- loops
def bake_loop(x, start, end, fade):
    """Makes [start, end) loop without a joint: the last `fade` samples before end run into those before start. Level is held by
    measuring how alike the two parts are. Returns the sound cut a little after end (a few samples for the interpolation)."""
    x = np.array(x, float)
    f = int(min(fade, start, end - start))
    a = x[..., end - f:end]
    b = x[..., start - f:start]
    rho = float(np.clip(np.sum(a * b) / (np.sqrt(np.sum(a * a) * np.sum(b * b)) + 1e-12), 0, 1))
    u = np.linspace(0, 1, f, endpoint=False)
    c, s = np.cos(u * np.pi / 2), np.sin(u * np.pi / 2)
    norm = 1.0 / np.sqrt(c * c + s * s + 2 * rho * c * s)
    x[..., end - f:end] = (a * c + b * s) * norm
    k = min(64, x.shape[-1] - start)
    y = np.concatenate([x[..., :end], x[..., start:start + k]], axis=-1)
    return y


def best_loop(x, lo, hi, minlen, sr=SR, hop=240, win=4096):
    """Looks for two places that are alike (for recorded sounds): returns start, end in samples."""
    m = mono(x)
    lo, hi = int(lo), int(hi)
    best = (-2, lo, hi)
    ends = range(hi - win, max(lo + minlen, hi - win - sr), -hop)
    for e in ends:
        a = m[e:e + win]
        na = np.sqrt(np.sum(a * a)) + 1e-9
        seg = m[lo:e - minlen + win]
        if len(seg) < win + 1:
            continue
        c = signal.fftconvolve(seg, a[::-1], 'valid')
        cs = np.concatenate([[0], np.cumsum(seg * seg)])
        nb = np.sqrt(np.maximum(cs[win:] - cs[:-win], 1e-12))
        r = c / (na * nb)
        i = int(np.argmax(r))
        if r[i] > best[0]:
            best = (float(r[i]), lo + i, e)
    return best[1], best[2], best[0]
