"""Tonal sounds of the night drive palette: own synthesis (unison, drift, ladder filter with drive, amplifier and cabinet, rooms), partly
over recorded electric bass and muted guitar. A maker gets a random generator and returns a list of dicts for Inst.add:
x, root, vel, rr, loop, rate. Held sounds repeat without a joint: everything in them (beating, drift, vibrato, filter) returns after one loop."""
import numpy as np

import kit_measure as M
from kit_dsp import *
from kit_file import load
from kit_drums import start_of

R = SR * 2                      # rate inside
SOFT, LOUD = (0.0, 0.55), (0.55, 1.0)


# ---------------------------------------------------------------- time line of a held sound
class Cycle:
    """`lead` seconds, then a loop of about `loop` seconds that holds whole cycles of everything, then a little more. skip: seconds at the
    front that are only there to let rooms and filters fill, cut off at the end."""

    def __init__(self, note, lead, loop, rate, skip=0.0):
        f = float(mtof(note))
        self.note, self.f, self.rate = note, f, rate
        self.k = max(2, int(round(f * loop)))
        self.n_out = 2 * int(round(self.k * rate / f / 2))
        self.a_out = 2 * int(round((lead + skip) * rate / 2))
        self.skip = 2 * int(round(skip * rate / 2))
        q = R / rate
        self.N, self.A = int(self.n_out * q), int(self.a_out * q)
        self.n = self.A + self.N + int(0.06 * R)
        self.idx = (np.arange(self.n) - self.A) % self.N
        self.t = np.arange(self.n) / R - self.skip * q / R          # 0 = start of the file
        self.loop_at = (self.a_out - self.skip) / rate
        self.T = self.n_out / rate

    def detune(self, cents):
        """Whole beats per loop nearest to a detune in cents (never 0)."""
        j = self.f * (2 ** (cents / 1200) - 1) * self.T
        return int(np.sign(cents) * max(1, round(abs(j)))) if cents else 0

    def wander(self, rng, cents, rate=0.6):
        c = drift(self.N, rng, cents, rate, R, periodic=True)
        return (c / c.mean())[self.idx]

    def vibrato(self, cents, hz, begin=0.25, full=0.9, phase=0.0):
        m = max(1, round(hz * self.T))
        i = np.arange(self.N) / self.N
        c = 2 ** (cents / 1200 * np.sin(2 * np.pi * (m * i + phase)))
        lift = np.clip((self.t - begin) / max(full - begin, 1e-3), 0, 1)
        lift = lift * lift * (3 - 2 * lift)
        lift[self.t >= self.loop_at - 1e-9] = 1
        w = 2 ** (cents / 1200 * np.sin(2 * np.pi * (m * self.idx / self.N + phase)) * lift)
        return w / c.mean()

    def freq(self, j=0, mult=1.0, *curves):
        f = np.full(self.n, (self.k * mult + j) / self.N * R)
        for c in curves:
            f = f * c
        return f

    def slow(self, cycles=1, phase=0.0):
        return np.sin(2 * np.pi * (cycles * self.idx / self.N + phase))

    def strike(self, tau, delay=0.0):
        """1 at the start, falls, exactly 0 when the loop starts."""
        t = np.maximum(self.t - delay, 0)
        e = np.exp(-t / tau)
        end = max(self.loop_at - delay, 1e-3)
        w = np.clip(1.0 - t / end, 0, 1)
        return e * np.minimum(1.0, w * 4) ** 2 * (self.t >= 0)

    def cut(self, x, sr=R):
        """To the rate of the file, without the skipped part; returns sound and loop."""
        y = resample(x, sr, self.rate)[..., self.skip:self.a_out + self.n_out + 64]
        a = self.a_out - self.skip
        return y, (a, a + self.n_out)


def stack(rows):
    n = max(r.shape[-1] for r in rows)
    out = np.zeros((len(rows), n))
    for i, r in enumerate(rows):
        out[i, :r.shape[-1]] = r
        out[i, r.shape[-1]:] = 0.0
    return out


def fill(rows, n):
    """Curves of different length as one block, the last value goes on."""
    return np.stack([np.concatenate([r, np.full(n - len(r), r[-1])]) if len(r) < n else r[:n] for r in rows])


# ---------------------------------------------------------------- amplifier
CABS = {
    'bass': ((30, 45, 70, 110, 200, 400, 700, 1200, 2000, 3000, 4200, 6000, 9000, 16000), (-12, -4, 0, 1, 0, -2, -1, 1, 0, -2, -10, -20, -32, -48)),
    'guitar': ((50, 80, 120, 200, 350, 600, 1000, 1700, 2600, 3600, 4600, 5600, 7500, 12000), (-22, -9, -1, 1, -1, -3, -2, 0, 1, 0, -5, -13, -26, -46)),
    'dark': ((50, 80, 120, 200, 350, 600, 1000, 1700, 2400, 3300, 4500, 7000, 12000), (-20, -8, -1, 1, 1, 0, 0, -1, -4, -9, -18, -30, -48)),
}


def cabinet(kind, rng, sr=SR, rough=2.2):
    """Loudspeaker in its box as a filter: the usual curve plus the small bumps every real one has."""
    f, g = np.array(CABS[kind][0], float), np.array(CABS[kind][1], float)
    ff = 2 ** np.arange(np.log2(40), np.log2(14000), 0.2)
    gg = np.interp(np.log2(ff), np.log2(f), g)
    bump = np.convolve(rng.normal(0, 1, len(ff)), [0.25, 0.5, 0.25], 'same') * rough
    bump *= np.clip((np.log2(ff) - np.log2(150)) / 1.0, 0, 1)
    return minphase_fir(ff, gg + bump, 1024 * sr // SR, sr)


def amp(x, gain, cab, sr=SR, tight=110, mid=3.0, bias=0.3, second=0.35):
    """Two stages of a tube amplifier and a cabinet."""
    y = hp(x, tight, 1, sr)
    y = eq(y, ('peak', 850, mid, 0.6), sr=sr)
    y = y / (np.max(np.abs(y)) + 1e-9)
    y = sat(y, gain, bias, 'tube', os=2, level=False)
    y = lp(hp(y, 70, 1, sr), 7000, 1, sr)
    y = sat(y, 1.0 + gain * second, 0.05, 'tanh', os=2, level=False)
    return conv(y, cab)


# ---------------------------------------------------------------- balance
def octaves(x, sr):
    m = np.atleast_2d(x)
    s = sum(np.abs(np.fft.rfft(c)) ** 2 for c in m) / m.shape[1]
    f = np.fft.rfftfreq(m.shape[1], 1 / sr)
    return np.array([10 * np.log10(np.sum(s[(f >= a) & (f < b)]) + 1e-15) if a < sr * 0.45 else np.nan for a, b in M.BANDS])


def balance(xs, target, sr=SR, most=7.0, each=3.0, down=None, front=0.8):
    """Turns the sounds of one instrument to a wanted balance of the nine octave bands (dB, None = leave alone): one curve for all of them
    (up to `most` dB, `down` dB when it has to go down) and a small one for each (up to `each` dB)."""
    mid = [float(np.sqrt(a * b)) for a, b in M.BANDS]
    use = [i for i, t in enumerate(target) if t is not None and mid[i] < sr * 0.45]
    tg = np.array([target[i] for i in use], float)
    k = int(front * sr)

    def off(x):
        b = octaves(x[..., :k], sr)[use]
        ok = b > np.nanmax(b) - 60
        d = tg - b
        return np.where(ok, d - np.nanmean(d[ok]), np.nan)

    def apply(x, g):
        g = np.nan_to_num(g)
        f = [mid[i] for i in use]
        return conv(x, minphase_fir([f[0] * 0.5] + f + [f[-1] * 2], [g[0]] + list(g) + [g[-1]], 1024 * max(1, sr // SR), sr))

    lo = -(down if down is not None else most)
    for _ in range(2):
        g = np.nanmean([off(x) for x in xs], 0)
        xs = [apply(x, np.clip(g, lo, most)) for x in xs]
    if each:
        xs = [apply(x, np.clip(off(x), -each, each)) for x in xs]
    return xs


def partials(xs, notes, target, sr=SR, most=9.0, front=0.8):
    """The same for deep notes, counted from the note itself: target = level (dB) of the fundamental, of partials 2 to 3, 3 to 6, 6 to 11, 11 to 23 ...
    So every note of a bass has the same build, wherever it lies."""
    out = []
    for x, m in zip(xs, notes):
        f = float(mtof(m))
        edges = [0.7 * f] + [f * 1.4142 * 2 ** i for i in range(len(target))]
        mid = [f] + [f * 2.05 * 2 ** i for i in range(len(target) - 1)]
        for _ in range(2):
            y = np.atleast_2d(x[..., :int(front * sr)])
            s = sum(np.abs(np.fft.rfft(c)) ** 2 for c in y)
            fr = np.fft.rfftfreq(y.shape[1], 1 / sr)
            b = np.array([10 * np.log10(np.sum(s[(fr >= a) & (fr < c)]) + 1e-15) if a < sr * 0.45 else np.nan for a, c in zip(edges[:-1], edges[1:])])
            use = ~np.isnan(b)
            d = np.array(target, float)[use] - b[use]
            w = np.array([1.0, 1.0, 1.0] + [0.7] * 9)[:len(d)]
            g = np.clip(d - np.sum(d * w) / np.sum(w), -most, most)
            fm = [m_ for m_, u in zip(mid, use) if u]
            x = conv(x, minphase_fir([f * 0.4] + fm + [fm[-1] * 2], [g[0] - 3] + list(g) + [g[-1]], 6144, sr))
        out.append(x)
    return out


def evened(xs, sr=SR, lufs=-16.0, win=0.25, low=0.35):
    """Same loudness for every note: mostly the ear's measure, partly the plain level (`low`), so that deep notes do not get lifted too far."""
    out = []
    for x in xs:
        k = M.loud(x, sr, win)
        y = np.atleast_2d(x)
        p = np.cumsum(np.concatenate([[0], (y ** 2).mean(0)]))
        w = min(int(win * sr), y.shape[1])
        r = 10 * np.log10(np.max(p[w:] - p[:-w]) / w + 1e-15) + 3.0
        out.append(x * db(lufs - (k * (1 - low) + r * low)))
    return out


def dress(notes, xs, rate, vel=(0.0, 1.0), rr=0, loops=None):
    return [dict(x=x, root=n, vel=vel, rr=rr, loop=None if loops is None else loops[i], rate=rate) for i, (n, x) in enumerate(zip(notes, xs))]


def in_tune(x, note, sr=SR, start=0.08, length=0.45, most=60):
    """Pitch of a recorded note to its name by measurement."""
    c, _ = M.f0(x, float(mtof(note)), sr, start=start, length=length)
    return x if not abs(c) <= most else repitch(x, -c / 100)


def tuned(xs, notes, sr=SR):
    """Last touch for plucked sounds: a closing filter and a bent wave pull the pitch by a few cents; measured as check_kit.py does and turned back."""
    out = []
    for x, m in zip(xs, notes):
        c, _ = M.f0(x, float(mtof(m)), sr)
        n = x.shape[-1]
        if 1.0 < abs(c) < 30:
            x = repitch(x, -c / 100)[..., :n]
        out.append(x)
    return out


def tame(x, sr=SR, crest=13.0, win=0.1):
    """Holds the peaks of a pluck at most `crest` dB over its loudness."""
    return limit(x, M.loud(x, sr, win) + crest, 0.03, 0.001, sr)


def gated(n, hold, tau, sr=SR):
    t = np.arange(n) / sr
    return np.where(t < hold, 1.0, np.exp(-(t - hold) / tau))


# ---------------------------------------------------------------- night drive: bass
def growly(note, art, rr):
    """Picked electric bass, from its first sample on, in tune."""
    pc = 'c db d eb e f gb g ab a bb b'.split()[note % 12]
    f = f"growlybass/{'staccato' if art == 'staccato' else 'sustain'}/{pc}{note // 12}_{art}_rr{rr}.wav"
    x = load(f, length=2.2)
    x = x[max(0, start_of(x) - 12):]
    return in_tune(x, note, start=0.1, length=0.6)


def nd_bassSus(rng):
    """Held bass: three saws and a pulse through the ladder, a clean middle at the bottom, a bent band on top that keeps moving."""
    notes, rate = [26, 29, 32, 35, 38, 41, 44, 47, 50], 24000
    cy = [Cycle(n, 0.6, 3.0, rate) for n in notes]
    raw, fc = [], []
    for c in cy:
        j = c.detune(9)
        side = saw(c.freq(j, 1, c.wander(rng, 2.5)), c.n, rng.random(), R, 1.0) + saw(c.freq(-j, 1, c.wander(rng, 2.5)), c.n, rng.random(), R, 1.0)
        mid = saw(c.freq(), c.n, 0.0, R, 1.0) + 0.6 * pulse(c.freq(), c.n, 0.5 + 0.16 * c.slow(1, rng.random()), 0.25, R)
        raw.append(mid * 0.42 + hp(side, c.f * 1.7, 2, R) * 0.34)
        fc.append(330 * (c.f / 55) ** 0.45 * (1 + 3.2 * c.strike(0.09)) * 2 ** (0.42 * c.slow(1, rng.random()) + 0.18 * c.slow(3, rng.random())))
    n = max(c.n for c in cy)
    y = ladder(stack(raw), fill(fc, n), 0.28, R, 1.9)
    cab = cabinet('bass', rng, R)
    out, loops = [], []
    for i, c in enumerate(cy):
        z = y[i, :c.n]
        z = sat(z, 2.2, 0.15, 'tube', os=1)
        g = hp(raw[i], 220, 2, R) * 0.4 + hp(z, 160, 2, R) * 1.6
        g = conv(sat(g, 5.0, 0.2, 'hard', os=1), cab)
        g = eq(g, ('peak', 900 , 3, 0.8), ('peak', 3000, -4, 0.7), sr=R)
        rz, rg = np.sqrt(np.mean(z ** 2)), np.sqrt(np.mean(g ** 2))
        low = sine(c.freq(), c.n, 0.0, R) * rz * 0.25
        z = z + g * (rz / rg) * 0.42 + low
        z = z * np.minimum(1, c.t / 0.002)
        z, lo = c.cut(hp(z, 24, 1, R))
        out.append(z)
        loops.append(lo)
    out = partials(out, notes, (0, -3, -6, -10, -15, -21, -31, -44), rate, front=3)
    return dress(notes, evened(out, rate, win=0.4), rate, loops=loops)


def nd_sub(rng):
    """The floor under everything: a sine with a trace of its next partials, so that small speakers show where it is."""
    notes, rate = [24, 27, 30, 33, 36, 39, 42], 24000
    out, loops = [], []
    for m in notes:
        c = Cycle(m, 0.3, 1.2, rate)
        x = sine(c.freq(), c.n, 0.0, R) + 0.10 * sine(c.freq(0, 2), c.n, 0.0, R)
        x = sat(x, 1.25, 0.12, 'tanh', os=1)
        x = x * (1 + 0.5 * c.strike(0.05)) * np.sin(np.clip(c.t / 0.006, 0, 1) * np.pi / 2)
        x, lo = c.cut(lp(x, 900, 2, R))
        out.append(x)
        loops.append(lo)
    return dress(notes, evened(out, rate, win=0.4, low=0.8), rate, loops=loops)


def nd_bassPluck(rng):
    """The driving bass: ladder pluck from the synthesiser with a picked electric bass through a hot amplifier around it."""
    notes, rate = [25, 28, 30, 33, 36, 39, 42, 45, 48, 51], 24000
    n = secs(1.15, R)
    t = np.arange(n) / R
    jobs, raw, fc = [], [], []
    for m in notes:
        f = float(mtof(m))
        for vi, v in enumerate((SOFT, LOUD)):
            for rr in range(3):
                d = [drift(n, rng, 2.0, 0.8, R) for _ in range(3)]
                s = 0.55 * saw(f * d[0], n, 0.0, R, 1.2) + 0.4 * saw(f * 2 ** (6 / 1200) * d[1], n, rng.random() * 0.3, R, 1.2)
                s += 0.35 * pulse(f * d[2], n, 0.36 + 0.06 * rng.random(), 0.1, R)
                raw.append(s * 0.55)
                top = (900, 2300)[vi] * (f / 65) ** 0.35 * rng.uniform(0.92, 1.08)
                e = np.exp(-t / (0.055, 0.085)[vi])
                fc.append(150 * (f / 65) ** 0.55 + top * e + (60, 130)[vi] * np.exp(-t / 0.5))
                jobs.append((m, vi, v, rr))
    y = ladder(np.stack(raw), np.stack(fc), 0.34, R, 2.0)
    cab = cabinet('bass', rng)
    res = {}
    for k, (m, vi, v, rr) in enumerate(jobs):
        f = float(mtof(m))
        a = np.exp(-t / (0.42 * (65 / f) ** 0.25)) * np.minimum(1, t / 0.0012)
        z = sat(y[k] * a, 1.8, 0.12, 'tube', os=1)
        z = z + sine(np.full(n, f), n, 0.0, R) * a * 0.4 * np.sqrt(np.mean(z[:R // 4] ** 2))
        z = resample(z, R, SR)
        # the played bass: its body is cut away, what stays is pick, string and growl
        g = growly(m, ('f', 'ff')[vi], rr + 1)
        g = np.pad(g, (0, max(0, len(z) - len(g))))[:len(z)]
        g = amp(hp(g, max(140, f * 1.6), 2), (3.0, 7.0)[vi], cab, tight=150, mid=4)
        g = compress(g, -14, 3, 0.002, 0.09)
        g = g * gated(len(g), 0.10, (0.16, 0.24)[vi])
        k1, k2 = M.loud(z, win=0.12), M.loud(g, win=0.12)
        z = z + g * db(k1 - k2 - (4.0, 1.5)[vi])
        z = fade_out(z, 0.2)
        res.setdefault((vi, rr), []).append(resample(z, SR, rate))
    out = []
    for (vi, rr), xs in res.items():
        xs = partials(xs, notes, ((0, -4, -8, -14, -21, -29, -39, -50), (0, -2, -5, -9, -14, -20, -29, -40))[vi], rate, front=0.35)
        out += dress(notes, evened(xs, rate, win=0.15), rate, (SOFT, LOUD)[vi], rr)
    return out


def nd_bassGrit(rng):
    """The bass that shows its teeth: thick saws bent hard, formant like movement, played bass on the attack, holds as long as wanted."""
    notes, rate = [26, 29, 32, 35, 38, 41, 44, 47, 50], 24000
    out = []
    cab = cabinet('bass', rng, R, 3.0)
    for rr in range(2):
        cy = [Cycle(m, 0.8, 2.0, rate) for m in notes]
        raw, fc = [], []
        for c in cy:
            j = c.detune(15)
            s = saw(c.freq(), c.n, 0.0, R, 0.8) + 0.8 * saw(c.freq(j, 1, c.wander(rng, 3)), c.n, rng.random(), R) + 0.8 * saw(c.freq(-j, 1, c.wander(rng, 3)), c.n, rng.random(), R)
            s = s * 0.5 + 0.35 * pulse(c.freq(0, 2), c.n, 0.3, 0.1, R)
            raw.append(sat(s * 0.6, 2.5, 0.2, 'hard', os=1))
            m = 0.55 * c.slow(1, rng.random()) + 0.25 * c.slow(3, rng.random())
            fc.append(620 * (c.f / 55) ** 0.4 * (1 + 2.6 * c.strike(0.10)) * 2 ** m)
        n = max(c.n for c in cy)
        y = ladder(stack(raw), fill(fc, n), 0.5, R, 2.2)
        xs, loops = [], []
        for i, c in enumerate(cy):
            z = sat(eq(y[i, :c.n], ('peak', 700, 5, 0.9), sr=R), 3.4, 0.25, 'fuzz', os=1)
            # two dips that wander: the throat of the sound
            w = 0.5 + 0.5 * c.slow(1, rng.random())
            z = eq(z, ('peak', 430, -7, 1.4), sr=R) * w + eq(z, ('peak', 1250, -8, 1.2), sr=R) * (1 - w)
            z = conv(z, cab)
            z = hp(z, 95, 2, R)
            rz = np.sqrt(np.mean(z ** 2))
            low = lp(pulse(c.freq(), c.n, 0.5, 0.0, R), 130, 2, R) * 0.5 + sine(c.freq(), c.n, 0.0, R)
            low *= rz * 1.25 / np.sqrt(np.mean(low ** 2))
            z = (z + low) * np.minimum(1, c.t / 0.0015) * (1 + 0.35 * c.strike(0.12))
            z, lo = c.cut(hp(z, 26, 1, R))
            xs.append(z)
            loops.append(lo)
        # the string on the attack
        for i, m in enumerate(notes):
            near = min((25, 28, 30, 33, 36, 39, 42, 45, 48, 51), key=lambda q: (abs(q - m), q))
            g = repitch(growly(near, 'ff', rr + 1), m - near)
            g = amp(hp(g, 200, 2)[:secs(0.7)], 12.0, cabinet('bass', rng, SR, 3.0), tight=180, mid=5)
            g = resample(fade_out(g * gated(len(g), 0.06, 0.13), 0.1), SR, rate)
            k = min(len(g), loops[i][0])
            xs[i][:k] += g[:k] * db(M.loud(xs[i], rate, 0.1) - M.loud(g, rate, 0.1) - 3.0)
        xs = partials(xs, notes, (-1, 0, -2, -5, -9, -14, -23, -34), rate, front=2.8)
        out += dress(notes, evened(xs, rate, win=0.3), rate, rr=rr, loops=loops)
    return out


# ---------------------------------------------------------------- night drive: sequences
SMALL = None


def small_room(rng=None):
    """One short dark room for all sequences of the palette."""
    global SMALL
    if SMALL is None:
        from kit_file import rng_for
        SMALL = room_ir(rng_for('nightdrive', 'small room'), (6.2, 4.6, 2.9), 0.32, 0.35)
    return SMALL


def pluck_bank(rng, notes, length, voices, cut, amp_tau, res, drive, rrs=3):
    """Plucks through the ladder, all notes at once. voices(note freq, layer) -> source, cut(freq, layer, t) -> cutoff."""
    n = secs(length, R)
    t = np.arange(n) / R
    jobs, raw, fc = [], [], []
    for m in notes:
        f = float(mtof(m))
        for vi in range(2):
            for rr in range(rrs):
                raw.append(voices(f, vi, n, t))
                fc.append(cut(f, vi, t) * rng.uniform(0.93, 1.07))
                jobs.append((m, vi, rr))
    y = ladder(np.stack(raw), np.stack(fc), res, R, drive)
    res_ = {}
    for k, (m, vi, rr) in enumerate(jobs):
        f = float(mtof(m))
        a = np.exp(-t / (amp_tau[vi] * (220 / f) ** 0.25)) * np.minimum(1, t / 0.001)
        res_[(m, vi, rr)] = y[k] * a
    return res_


def nd_ostA(rng):
    """The sequence: two saws and a low pulse, short, dry, bent a little; its filter opens with the velocity."""
    notes, rate = [38, 42, 46, 50, 54, 58, 62, 66], 32000

    def voices(f, vi, n, t):
        d = [drift(n, rng, 3.0, 1.0, R) for _ in range(3)]
        c = rng.uniform(2.5, 4.5) / 1200
        s = saw(f * 2 ** -c * d[0], n, rng.random(), R, 1.0) + 0.85 * saw(f * 2 ** c * d[1], n, rng.random(), R, 1.0)
        low = pulse(f * d[2], n, 0.42, rng.random(), R) * 0.26 + (pulse(f * 0.5 * d[2], n, 0.42, rng.random(), R) * 0.10 if f > 180 else 0)
        return 0.33 * s + low + rng.normal(0, 0.004, n)

    def cut(f, vi, t):
        return 230 * (f / 146) ** 0.6 + (1500, 3900)[vi] * (f / 146) ** 0.3 * np.exp(-t / (0.045, 0.062)[vi]) + (120, 260)[vi] * np.exp(-t / 0.25)

    y = pluck_bank(rng, notes, 0.72, voices, cut, (0.17, 0.21), 0.42, 1.8)
    cab, ir, out = cabinet('dark', rng), small_room(), []
    for vi in range(2):
        for rr in range(3):
            xs = []
            for m in notes:
                z = resample(sat(y[(m, vi, rr)], (1.5, 2.4)[vi], 0.12, 'tube', os=1), R, SR)
                b = amp(z, (4, 9)[vi], cab, tight=200, mid=4) * gated(len(z), 0.09, 0.09)
                z = z + b * db(M.loud(z, win=0.1) - M.loud(b, win=0.1) - (12, 7)[vi])
                w = conv(hp(z, 200, 2), ir.mean(0) * 1.4)
                z = z + w * db(-17)
                xs.append(resample(fade_out(hp(z, 70, 2), 0.16), SR, rate))
            xs = partials(xs, notes, ((0, -4, -9, -16, -25, -36, -48), (0, -2, -5, -10, -16, -24, -35))[vi], rate, most=7, front=0.25)
            out += dress(notes, evened(tuned(xs, notes, rate), rate, win=0.12, low=0.2), rate, (SOFT, LOUD)[vi], rr)
    return out


def guitar(colour, note, rr):
    pc = 'c db d eb e f gb g ab a bb b'.split()[note % 12]
    x = load(f'guitars/Samples/{colour}/stac/staccato_{pc}{note // 12}_rr{rr}.wav')
    i = start_of(x, -22)
    return in_tune(x[max(0, i - 20):], note, start=0.05, length=0.3)


def nd_ostB(rng):
    """Muted electric guitar as a machine: short dead notes through an amplifier near the edge, a dark cabinet and the small room."""
    notes, rate = [48, 52, 56, 60, 64, 68, 72, 76], 32000
    cab, cab2, ir, out = cabinet('guitar', rng), cabinet('dark', rng), small_room(), []
    for vi in range(2):
        for rr in range(4):
            xs = []
            for m in notes:
                x = guitar(('green', 'black')[vi], m, rr + 1)[:secs(0.5)]
                x = np.pad(x, (0, secs(0.5) - len(x)))
                y = amp(x, (3.5, 10.0)[vi], cab, tight=130, mid=2) + 0.7 * amp(x, (2, 5)[vi], cab2, tight=90, mid=0)
                y = compress(y, -12, 3, 0.004, 0.06)
                y = hp(transient(y, 1, -3), max(100, mtof(m) * 0.55), 2) * gated(len(y), 0.07, (0.075, 0.095)[vi])
                w = conv(hp(y, 250, 2), ir.mean(0) * 1.4)
                y = y + w * db(-13)
                xs.append(resample(fade_out(hp(y, 100, 2), 0.12), SR, rate))
            tg = ((None, None, 0, 0, -4, -10, -18, -30, None), (None, None, 0, -1, -3, -6, -11, -21, None))[vi]
            xs = [tame(x, rate, 13) for x in balance(xs, tg, rate, most=6, each=2.5, front=0.25)]
            out += dress(notes, evened(tuned(xs, notes, rate), rate, win=0.1, low=0.15), rate, (SOFT, LOUD)[vi], rr)
    return out


def nd_arp(rng):
    """Quick upper line: two pulses with a moving width, soft and dark, never the naked wave."""
    notes, rate = [53, 57, 61, 65, 69, 73, 77, 81], 32000

    def voices(f, vi, n, t):
        w = 0.30 + 0.12 * np.sin(2 * np.pi * (rng.uniform(0.6, 1.4) * t + rng.random()))
        s = pulse(f * 2 ** (3.5 / 1200) * drift(n, rng, 3, 1, R), n, w, rng.random(), R) + 0.9 * saw(f * 2 ** (-rng.uniform(2.5, 5) / 1200) * drift(n, rng, 3, 1, R), n, rng.random(), R, 1.5)
        return 0.36 * s

    def cut(f, vi, t):
        return 700 * (f / 330) ** 0.7 + (1500, 3300)[vi] * (f / 330) ** 0.35 * np.exp(-t / (0.05, 0.07)[vi])

    y = pluck_bank(rng, notes, 0.62, voices, cut, (0.12, 0.15), 0.3, 1.4)
    ir, out = small_room(), []
    for vi in range(2):
        for rr in range(3):
            xs = []
            for m in notes:
                z = resample(sat(y[(m, vi, rr)], 1.5, 0.1, 'tube', os=1), R, SR)
                # tape echo colour: a second, darker copy 11 ms later makes it one instrument in a place instead of a chip
                e = lp(np.concatenate([np.zeros(secs(0.011)), z])[:len(z)], 1600, 1) * 0.35
                z = z + e + conv(hp(z, 250, 2), ir.mean(0) * 1.4) * db(-12)
                xs.append(resample(fade_out(hp(z, 150, 2), 0.14), SR, rate))
            xs = partials(xs, notes, ((0, -6, -13, -22, -34), (0, -4, -9, -16, -26))[vi], rate, most=8, front=0.25)
            out += dress(notes, evened(tuned(xs, notes, rate), rate, win=0.1, low=0.1), rate, (SOFT, LOUD)[vi], rr)
    return out


# ---------------------------------------------------------------- night drive: chords and leads
def hall(name, size, t60, bright, early=1.0, late=1.0, predelay=0.0):
    from kit_file import rng_for
    return room_ir(rng_for('nightdrive', name), size, t60, bright, early, late, predelay)


def held(xs, c, rate, fade=0.12):
    """Cuts a stereo sound of a Cycle that went through a room: the last bit of the loop runs into what came before it."""
    y, (a, b) = c.cut(xs, SR)
    y = bake_loop(y, a, b, min(int(fade * rate), a - 8))
    return y, (a, b)


def nd_padDark(rng):
    """Low chord bed: six saws, three to each side, behind a filter that breathes, far back in a dark hall."""
    notes, rate = [41, 45, 49, 53, 57, 61, 65], 24000
    ir = hall('dark hall', (19, 13, 7), 2.2, 0.22, 0.6, 1.0, 0.02)
    out, loops = [], []
    for m in notes:
        c = Cycle(m, 0.25, 4.6, rate, skip=2.4)
        p0, q0 = rng.random(), rng.random()
        ch = []
        w = 0.5 + 0.2 * c.slow(2, rng.random())
        center = 0.7 * pulse(c.freq(), c.n, w, rng.random(), R)
        for side, det in enumerate(((-12, -3, 7), (-7, 3, 12))):
            s = center * 1.5 + hp(sum(saw(c.freq(c.detune(d), 1, c.wander(rng, 3)), c.n, rng.random(), R, 1.2) for d in det), c.f * 1.6, 1, R)
            nz = lp(noise_periodic(c.N, rng, -3, R)[c.idx], 5000, 1, R)
            fc = 560 * (c.f / 220) ** 0.35 * 2 ** (0.55 * c.slow(1, p0 + 0.12 * side) + 0.25 * c.slow(3, q0 + 0.2 * side))
            y = moving_lp(resample(s * 0.2 + nz * 0.022, R, SR), fc[::2], 0.25, SR)
            ch.append(sat(y, 1.6, 0.1, 'tube', os=2))
        y = hp(np.stack(ch), 120, 2)
        w = conv(hp(y, 180, 2), ir)
        y = y * 0.75 + w * 0.75
        y, lo = held(y * np.sin(np.clip(c.t[::2] / 0.12, 0, 1) * np.pi / 2) ** 2, c, rate)
        out.append(y)
        loops.append(lo)
    out = balance(out, (None, None, 0, -1, -7, -16, -26, -40, None), rate, most=6, each=2, front=4)
    return dress(notes, evened(out, rate, win=1.0), rate, loops=loops)


def nd_padWarm(rng):
    """Upper chord bed: pulses with a moving width and a saw, bucket brigade chorus, open but soft."""
    notes, rate = [49, 53, 57, 61, 65, 69, 73], 24000
    ir = hall('warm hall', (14, 10, 6), 1.7, 0.4, 0.7, 1.0, 0.012)
    out, loops = [], []
    for m in notes:
        c = Cycle(m, 0.25, 4.4, rate, skip=2.0)
        s = 0.8 * pulse(c.freq(0, 1, c.wander(rng, 3)), c.n, 0.5 + 0.22 * c.slow(3, rng.random()), rng.random(), R)
        s += hp(0.9 * saw(c.freq(c.detune(6), 1, c.wander(rng, 3)), c.n, rng.random(), R, 1.0) + 0.8 * saw(c.freq(c.detune(-7), 1, c.wander(rng, 3)), c.n, rng.random(), R, 1.0), c.f * 2.3, 2, R)
        fc = 1500 * (c.f / 330) ** 0.4 * 2 ** (0.45 * c.slow(1, rng.random()) + 0.2 * c.slow(4, rng.random()))
        y = moving_lp(resample(s * 0.25, R, SR), fc[::2], 0.2, SR)
        y = sat(y, 1.4, 0.12, 'tube', os=2)
        t2 = c.slow(2)[::2]
        t4 = c.slow(4, 0.25)[::2]
        low = lp(y, max(420, c.f * 1.5), 1)
        hi_ = y - low
        l = low + hi_ * 0.6 + 0.6 * moved(hi_, 0.0062 + 0.0017 * t2 + 0.0004 * t4)
        r = low + hi_ * 0.6 + 0.6 * moved(hi_, 0.0067 - 0.0017 * t2 + 0.0004 * t4)
        y = hp(np.stack([l, r]), 160, 2)
        y = y + conv(hp(y, 250, 2), ir) * 0.55
        y, lo = held(y * np.sin(np.clip(c.t[::2] / 0.10, 0, 1) * np.pi / 2) ** 2, c, rate)
        out.append(y)
        loops.append(lo)
    out = balance(out, (None, None, -3, 0, -3, -10, -19, -31, None), rate, most=6, each=2, front=4)
    return dress(notes, evened(out, rate, win=1.0), rate, loops=loops)


def nd_brass(rng):
    """Analogue brass: three saws to a side through a ladder that opens like a breath; the loud layer barks."""
    notes, rate = [40, 45, 50, 55, 60, 65], 24000
    ir = hall('brass room', (11, 8, 5), 0.85, 0.4, 0.9, 1.0, 0.006)
    out = []
    for vi in range(2):
        cy = [Cycle(m, 0.95, 2.0, rate) for m in notes]
        raw, fc = [], []
        for c in cy:
            up_ = np.clip(c.t / (0.11, 0.055)[vi], 0, 1)
            env = up_ ** 1.5 * (1 + (0.25, 0.75)[vi] * c.strike(0.16))
            scoop = 2 ** (-(35, 55)[vi] / 1200 * np.exp(-c.t / 0.035) * (c.t < c.loop_at))
            mid = saw(c.freq(0, 1, scoop), c.n, rng.random(), R, 1.4)
            p = rng.random()
            for side, d in enumerate((-8, 8)):
                pair = 0.32 * saw(c.freq(c.detune(d), 1, c.wander(rng, 3), scoop), c.n, rng.random(), R, 1.4)
                pair += 0.20 * saw(c.freq(c.detune(-d / 2), 1, c.wander(rng, 3), scoop), c.n, rng.random(), R, 1.4)
                raw.append(0.36 * mid + hp(pair, c.f * 1.8, 1, R))
                fc.append((180 + (620, 1750)[vi] * env) * (c.f / 165) ** 0.45 * 2 ** (0.18 * c.slow(1, p + 0.1 * side)))
        n = max(c.n for c in cy)
        y = ladder(stack(raw), fill(fc, n), 0.16, R, (1.5, 2.6)[vi])
        xs, loops = [], []
        for i, c in enumerate(cy):
            z = y[2 * i:2 * i + 2, :c.n] * np.sin(np.clip(c.t / (0.05, 0.018)[vi], 0, 1) * np.pi / 2)
            z = resample(sat(z, (1.6, 2.6)[vi], 0.18, 'tube', os=1), R, SR)
            z = eq(z, ('peak', 480, 2.5, 0.9), ('peak', 1250, 2.5, 0.9), ('peak', 3200, -4, 0.8))
            z = hp(z, 65, 2)
            z = width(z, 0.8, 180)
            z = z + conv(hp(z, 160, 2), ir) * db(-10)
            z, lo = held(z, c, rate, 0.08)
            xs.append(z)
            loops.append(lo)
        xs = partials(xs, notes, ((0, -2, -6, -13, -23, -35, -46), (0, 0, -2, -6, -13, -23, -35))[vi], rate, most=6, front=2.5)
        out += dress(notes, evened(xs, rate, win=0.4, low=0.2), rate, (SOFT, LOUD)[vi], loops=loops)
    return out


def nd_leadA(rng):
    """The voice of the fight: two saws and a pulse into a hot amplifier, vibrato that comes late, some hall."""
    notes, rate = [54, 58, 62, 66, 70, 74, 78, 82], 32000
    ir = hall('lead hall', (13, 9, 6), 1.05, 0.35, 0.3, 1.0, 0.018)
    cab = cabinet('guitar', rng)
    cy = [Cycle(m, 1.15, 1.6, rate) for m in notes]
    raw, fc = [], []
    for c in cy:
        v = c.vibrato(13, 5.3, 0.22, 0.75)
        sc = 2 ** (-70 / 1200 * np.exp(-c.t / 0.018) * (c.t < c.loop_at))
        s = saw(c.freq(c.detune(4), 1, v, sc), c.n, rng.random(), R, 0.6) + saw(c.freq(-c.detune(4), 1, v, sc), c.n, rng.random(), R, 0.6)
        s += 0.7 * pulse(c.freq(0, 1, v, sc), c.n, 0.38 + 0.08 * c.slow(1), rng.random(), R)
        raw.append(s * 0.3)
        fc.append(2300 * (c.f / 440) ** 0.35 * (1 + 0.9 * c.strike(0.12)) * 2 ** (0.2 * c.slow(1, rng.random())))
    n = max(c.n for c in cy)
    y = ladder(stack(raw), fill(fc, n), 0.25, R, 1.8)
    out, loops = [], []
    for i, c in enumerate(cy):
        z = resample(y[i, :c.n], R, SR)
        nz = bp(rng.normal(0, 1, len(z)), 900, 3800) * np.exp(-c.t[::2] / 0.006) * (c.t[::2] < 0.1) * 0.10
        z = amp(z + nz, 9.0, cab, tight=150, mid=4, second=0.45) + 0.0
        z = z * np.minimum(1, c.t[::2] / 0.002)
        z = hp(z, max(170, c.f * 0.7), 2)
        z = np.stack([z, z]) + conv(hp(z, 300, 2), ir) * db(-9)
        z, lo = held(z, c, rate, 0.08)
        out.append(z)
        loops.append(lo)
    out = [lp(x, 5200, 1, rate) for x in partials(out, notes, (0, -1, -5, -11, -20, -33), rate, most=6, front=2.4)]
    return dress(notes, evened(out, rate, win=0.4, low=0.1), rate, loops=loops)


def nd_leadB(rng):
    """The lonely voice: a hollow wave with a throat and a little breath, slow vibrato, deep in the hall."""
    notes, rate = [54, 58, 62, 66, 70, 74, 78, 82], 24000
    ir = hall('lonely hall', (17, 12, 7), 1.7, 0.33, 0.15, 1.0, 0.03)
    out, loops = [], []
    for m in notes:
        c = Cycle(m, 1.6, 1.8, rate)
        v = c.vibrato(7, 4.6, 0.3, 1.1)
        s = 0.9 * pulse(c.freq(0, 1, v), c.n, 0.47, 0.0, R) + 0.35 * hp(pulse(c.freq(c.detune(5), 1, v), c.n, 0.44, rng.random(), R), c.f * 2, 1, R)
        s += 0.3 * sine(c.freq(0, 1, v), c.n, 0.0, R)
        y = resample(s * 0.3, R, SR)
        t = c.t[::2]
        br = bp(noise_periodic(c.N // 2, rng, -3)[(np.arange(len(y)) - c.A // 2) % (c.N // 2)], 700, 5200, 1) * (0.018 + 0.05 * np.exp(-t / 0.05))
        fc = 1500 * (c.f / 440) ** 0.5 * (1 + 0.5 * c.strike(0.2)[::2]) * 2 ** (0.25 * c.slow(1, rng.random())[::2])
        y = moving_lp(y + br, fc, 0.2, SR, poles=2)
        y = eq(y, ('peak', 520, 4, 1.6), ('peak', 1150, 5, 1.8), ('peak', 2700, 2, 1.5))
        y = sat(y, 1.7, 0.1, 'tube', os=2) * np.sin(np.clip(t / 0.012, 0, 1) * np.pi / 2)
        y = hp(y, max(160, c.f * 0.7), 2)
        z = np.stack([y, y]) + conv(hp(y, 260, 2), ir) * db(-7)
        z, lo = held(z, c, rate, 0.08)
        out.append(z)
        loops.append(lo)
    out = [lp(x, 5200, 1, rate) for x in partials(out, notes, (0, -8, -11, -20, -30, -42), rate, most=6, front=3)]
    return dress(notes, evened(out, rate, win=0.4, low=0.1), rate, loops=loops)


def nd_stab(rng):
    """Chord stab: a wall of saws that snaps shut, in a hall that is cut off."""
    notes, rate = [47, 51, 55, 59, 63, 67, 71], 24000
    ir = hall('stab hall', (15, 11, 7), 1.5, 0.45, 0.6, 1.0, 0.004)
    n = secs(0.95, R)
    t = np.arange(n) / R
    jobs, raw, fc = [], [], []
    for m in notes:
        f = float(mtof(m))
        for vi in range(2):
            for rr in range(2):
                q = rng.uniform(0.94, 1.06)
                for side in range(2):
                    s = 0
                    for d, o, a in ((-9, 1, 1.0), (0, 1, 1.0), (9, 1, 1.0), (-6, 2, 0.45), (6, 2, 0.45)):
                        s = s + a * saw(f * o * 2 ** ((d + rng.uniform(-1.5, 1.5)) / 1200) * drift(n, rng, 2, 1, R), n, rng.random(), R, 1.0)
                    raw.append(s * 0.16)
                    fc.append(q * ((260 + (1700, 4600)[vi] * np.exp(-t / (0.075, 0.10)[vi])) * (f / 220) ** 0.35 + 200 * np.exp(-t / 0.4)))
                jobs.append((m, vi, rr))
    y = ladder(np.stack(raw), np.stack(fc), 0.3, R, 2.0)
    res = {}
    for k, (m, vi, rr) in enumerate(jobs):
        z = y[2 * k:2 * k + 2] * np.exp(-t / 0.26) * np.minimum(1, t / 0.0012)
        z = resample(sat(z, (1.7, 2.8)[vi], 0.15, 'tube', os=1), R, SR)
        z = width(hp(z, 110, 2), 0.85, 200)
        w = conv(hp(z, 220, 2), ir) * gated(z.shape[1], 0.24, 0.07)
        res[(m, vi, rr)] = resample(fade_out(z + w * db(-7), 0.15), SR, rate)
    out = []
    for vi in range(2):
        for rr in range(2):
            xs = [res[(m, vi, rr)] for m in notes]
            xs = partials(xs, notes, ((0, -1, -6, -14, -24, -36), (0, 1, -2, -8, -16, -26))[vi], rate, most=6, front=0.3)
            out += dress(notes, evened(tuned(xs, notes, rate), rate, win=0.12, low=0.2), rate, (SOFT, LOUD)[vi], rr)
    return out


# name = maker, bus, mode, release, loudness at full velocity in the mix, window for it, lowest and highest good note
NIGHT = dict(
    bassSus=(nd_bassSus, 'bass', 'loop', 0.09, -17.5, 0.4, 24, 53),
    bassPluck=(nd_bassPluck, 'bass', 'hold', 0.06, -15.5, 0.1, 24, 54),
    bassGrit=(nd_bassGrit, 'bass', 'loop', 0.06, -16.0, 0.3, 24, 53),
    sub=(nd_sub, 'bass', 'loop', 0.10, -22.0, 0.4, 22, 45),
    ostA=(nd_ostA, 'harmony', 'hold', 0.08, -21.0, 0.1, 35, 69),
    ostB=(nd_ostB, 'harmony', 'hold', 0.08, -21.0, 0.1, 45, 79),
    arp=(nd_arp, 'harmony', 'hold', 0.10, -24.0, 0.1, 50, 84),
    padDark=(nd_padDark, 'harmony', 'loop', 0.60, -26.0, 1.0, 38, 69),
    padWarm=(nd_padWarm, 'harmony', 'loop', 0.60, -26.0, 1.0, 46, 77),
    brass=(nd_brass, 'harmony', 'loop', 0.22, -20.0, 0.4, 37, 70),
    leadA=(nd_leadA, 'lead', 'loop', 0.22, -19.5, 0.4, 51, 86),
    leadB=(nd_leadB, 'lead', 'loop', 0.35, -21.0, 0.4, 51, 86),
    stab=(nd_stab, 'harmony', 'hold', 0.16, -20.0, 0.1, 44, 75),
)
