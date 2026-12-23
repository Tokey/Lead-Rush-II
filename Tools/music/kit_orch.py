"""Tonal sounds of the war machine palette (and the strings of night drive) from recordings: VSCO 2 Community Edition (string sections, contrabass,
horn, trombone, tuba), String Cyborgs (bowed waves), Growlybass. Every note is tuned by measurement, freed of its slow swell, put into one
hall, and held notes get a loop whose seam is a long cross fade between two places that are alike."""
import os
import re

import numpy as np
from scipy.ndimage import gaussian_filter1d
from scipy.signal import fftconvolve

import kit_measure as M
from kit_dsp import *
from kit_drums import start_of
from kit_file import SAMPLES, load, rng_for
from kit_synth import SOFT, LOUD, Cycle, amp, balance, cabinet, dress, evened, gated, growly, hall, partials, tame, tuned

DARK = 24000            # rate of everything that has nothing to say above 10 kHz
_PC = {'C': 0, 'C#': 1, 'D': 2, 'D#': 3, 'E': 4, 'F': 5, 'F#': 6, 'G': 7, 'G#': 8, 'A': 9, 'A#': 10, 'B': 11}
_FOLDERS = dict(cello='Strings/Cello Section/susvib', celloS='Strings/Cello Section/spic', contra='Strings/Solo Contrabass/SusVib',
                contraS='Strings/Solo Contrabass/Spic', viola='Strings/Viola Section/susvib', violaS='Strings/Viola Section/spic',
                violin='Strings/Violin Section/susVib', violinS='Strings/Violin Section/Spic', horn='Brass/F Horn/sus', hornS='Brass/F Horn/stac',
                bone='Brass/Tenor Trombone/sus', boneS='Brass/Tenor Trombone/stac', tuba='Brass/Tuba/sus', tubaS='Brass/Tuba/stac')
_INDEX = {}


def index(key):
    """note -> layer -> recordings, soft to loud."""
    if key not in _INDEX:
        d, out = os.path.join('vsco2ce', *_FOLDERS[key].split('/')), {}
        for f in sorted(os.listdir(os.path.join(SAMPLES, d))):
            m = re.search(r'_([A-G]#?)(-?\d)_v(\d)', f)
            if m:
                out.setdefault(12 * (int(m[2]) + 2) + _PC[m[1]], {}).setdefault(int(m[3]), []).append(os.path.join(d, f))
        _INDEX[key] = out
    return _INDEX[key]


def swell_free(x, sr=SR, tau=0.30, most=9.0, before=0.12):
    """Holds the level of a long note: slow swells go, the bow and the vibrato stay."""
    q, h = (np.atleast_2d(x) ** 2).mean(0), max(1, sr // 800)       # the level needs no more than 800 values a second
    q = np.pad(q, (0, -len(q) % h), mode='edge').reshape(-1, h).mean(1)
    p = np.interp(np.arange(np.shape(x)[-1]), (np.arange(len(q)) + 0.5) * h - 0.5, gaussian_filter1d(q, tau * sr / h / 2, mode='nearest'))
    e = 10 * np.log10(p + 1e-15)
    k = int(before * sr)
    want = np.median(e[k:int(len(e) * 0.8)])
    return x * db(np.clip(want - e, -most, most))


def take(key, note, layer=-1, rr=0, other=0, length=1.0, short=True, thr=None):
    """The recording nearest to a note (other = 1: the next nearest and so on), stereo, in tune, from its real start on."""
    ix = index(key)
    near = sorted(ix, key=lambda n: (abs(n - note), n))
    n = near[min(other, len(near) - 1)]
    layers = [ix[n][v] for v in sorted(ix[n])]
    files = layers[max(-len(layers), min(layer, len(layers) - 1))]
    x = load(files[rr % len(files)], mono=False, length=length * 1.35 + 0.6)
    m = mono(x)
    e = np.sqrt(gaussian_filter1d(m * m, 0.0025 * SR))
    if short:
        i = int(np.argmax(e > e.max() * db(-9 if thr is None else thr)))
    else:
        i = int(np.argmax(e > np.median(e[secs(0.3):]) * db(-10 if thr is None else thr)))
    x = x[:, max(0, i - secs(0.004)):]
    c, _ = M.f0(x, float(mtof(n)), SR, start=0.05 if short else 0.25, length=0.4 if short else 2.0)
    x = repitch(x, note - n - (c / 100 if abs(c) < 45 else 0.0))
    return fade_in(x, 0.0025 if short else 0.012)


def place(x, p, w=0.7):
    """A stereo recording at a place between the speakers: made narrower, then turned."""
    y = width(x, w)
    a = (np.clip(p, -1, 1) + 1) * np.pi / 4
    return np.stack([y[0] * np.cos(a), y[1] * np.sin(a)]) * np.sqrt(2)


def layered(parts, n):
    """[(sound, dB, delay in seconds)], each brought to the same loudness first."""
    out = np.zeros((2, n))
    for x, g, d in parts:
        x = np.atleast_2d(x)
        if x.shape[0] == 1:
            x = np.concatenate([x, x])
        k = secs(d)
        m = min(n - k, x.shape[1])
        out[:, k:k + m] += x[:, :m] * db(g - 16.0 - M.loud(x, win=0.15))
    return out


def seam(x, lead, loop, fade, rate):
    """Loop of about `loop` seconds after `lead` seconds: the end is moved to where the sound is most like the start, then faded into it."""
    s, f, k, w = int(lead * rate), int(fade * rate), int(loop * rate), int(0.10 * rate)
    m = mono(x)
    ref = m[s - f:s]
    seg = m[s + k - f - w:s + k + w]
    c = fftconvolve(seg, ref[::-1], 'valid')
    e = np.concatenate([[0], np.cumsum(seg ** 2)])
    c = c / np.sqrt(np.maximum(e[f:] - e[:-f], 1e-9))
    end = s + k - w + int(np.argmax(c))
    return bake_loop(x, s, end, f), (s, end)


def held_note(x, rate, lead=0.55, loop=3.0, fade=0.45, low=60):
    y = resample(hp(x, low, 2), SR, rate)
    return seam(y, lead, loop, min(fade, lead - 0.01), rate)


def smear(x, n, rng, rate, detail=0.0):
    """The colour of a sound without its time: all its partials with new phases, as one endless piece of n samples (repeats without a joint)."""
    m = resample(mono(x), SR, rate)
    k = 0
    p = np.zeros(n // 2 + 1)
    w = np.hanning(min(n, len(m)))
    for a in range(0, max(1, len(m) - len(w) + 1), max(1, len(w) // 2)):
        p += np.abs(np.fft.rfft(m[a:a + len(w)] * w, n)) ** 2
        k += 1
    s = np.sqrt(p / k) * np.exp(2j * np.pi * rng.random(len(p)))
    s[0] = 0
    y = np.fft.irfft(s, n)
    return y / (np.std(y) + 1e-12)


BIG = None


def orchestra_hall():
    global BIG
    if BIG is None:
        BIG = room_ir(rng_for('warmachine', 'orchestra hall'), (26, 18, 11), 1.9, 0.42, 0.7, 1.0, 0.018)
    return BIG


def in_hall(x, wet=-9.0, low=180):
    return x + conv(hp(x, low, 2), orchestra_hall()) * db(wet)


# ---------------------------------------------------------------- strings
def nd_strings(rng):
    """Night drive: a string machine that remembers a real section: violins and violas under saws, through a slow phaser and a dark room."""
    notes, rate = [55, 59, 62, 66, 69, 72, 76, 79, 83], DARK
    ir = hall('strings', (16, 11, 6), 1.5, 0.35, 0.6, 1.0, 0.012)
    xs, loops = [], []
    n = secs(6.2)
    for m in notes:
        f = float(mtof(m))
        a = swell_free(take('violin', m, length=6, short=False))
        b = swell_free(take('viola', m, length=6, short=False))
        t = np.arange(n * 2) / (SR * 2)
        ens = []
        for side in range(2):
            s = 0
            for d in ((-9, 2, 6), (-6, -2, 9))[side]:
                s = s + saw(f * 2 ** (d / 1200) * drift(n * 2, rng, 5, 1.2, SR * 2), n * 2, rng.random(), SR * 2, 1.0)
            ens.append(lp(resample(s, SR * 2, SR)[:n], 2600, 2))
        ens = np.stack(ens) * np.sin(np.clip(np.arange(n) / SR / 0.06, 0, 1) * np.pi / 2)
        x = layered([(place(a, -0.3), 0, 0), (place(b, 0.35), -1, 0), (ens, -4, 0)], n)
        # phaser: two dips that wander in opposite ways
        w = 0.5 + 0.5 * np.sin(2 * np.pi * (0.21 * np.arange(n) / SR + rng.random()))
        x = eq(x, ('peak', 900, -8, 1.3)) * w + eq(x, ('peak', 1900, -8, 1.3)) * (1 - w)
        x = sat(x, 1.3, 0.08, 'tube', os=2)
        x = x + conv(hp(x, 220, 2), ir) * db(-9)
        y, lo = held_note(x, rate, 0.6, 3.1, 0.55, max(140, f * 0.6))
        xs.append(y)
        loops.append(lo)
    xs = partials(xs, notes, (0, -3, -7, -13, -23, -36), rate, most=6, front=3)
    return dress(notes, evened(xs, rate, win=1.0, low=0.1), rate, loops=loops)


def wm_strings(rng):
    """The full section: violins to the left, violas to the right, celli below them, two takes each, in the hall."""
    notes, rate = [55, 59, 62, 65, 69, 72, 76, 79, 83], DARK
    xs, loops = [], []
    n = secs(6.2)
    for m in notes:
        g = lambda k, o, t=6: swell_free(take(k, m, other=o, length=t, short=False))
        parts = [(place(g('violin', 0), -0.45), 0, 0), (place(g('violin', 1), -0.15), -2, 0.008), (place(g('viola', 0), 0.25), -1, 0.004), (place(g('viola', 1), 0.45), -3, 0.012)]
        if m <= 77:
            parts.append((place(g('cello', 0), 0.5), -4 if m <= 67 else -8, 0.006))
        x = in_hall(compress(layered(parts, n), -20, 2, 0.02, 0.2), -9)
        y, lo = held_note(x, rate, 0.6, 3.1, 0.55, max(140, mtof(m) * 0.6))
        xs.append(y)
        loops.append(lo)
    xs = partials(xs, notes, (0, -1, -4, -10, -19, -31), rate, most=6, front=3)
    return dress(notes, evened(xs, rate, win=1.0, low=0.1), rate, loops=loops)


def thump(rng, f, n, level=1.0):
    """Wood and felt under a short note, so that the ear finds the beat."""
    t = np.arange(n) / SR
    return level * (np.sin(2 * np.pi * (f * t + 0.02 * f * (1 - np.exp(-t / 0.01)))) * np.exp(-t / 0.045) + 0.5 * bp(rng.normal(0, 1, n), 300, 2200) * np.exp(-t / 0.006))


def short_strings(rng, notes, sections, length, tail, target, rate, wet=-15, drive=1.5, rrs=3, thud=-14, cutoff=None, lufs_win=0.12):
    """Short bow strokes of several sections as one: two velocities, round robins from both recorded takes and from the neighbouring note."""
    n, out = secs(length), []
    ir = orchestra_hall().mean(0) * 1.4
    for vi in range(2):
        for rr in range(rrs):
            xs = []
            for m in notes:
                parts = []
                for key, g, lo, hi in sections:
                    if lo <= m <= hi:
                        o, r = ((0, 0), (0, 1), (1, 0), (1, 1))[rr % 4]
                        parts.append((mono(take(key, m, (0, -1)[vi], r, o, length)), g, 0.0 if not parts else rng.uniform(0, 0.004)))
                y = layered(parts, n)[0]
                y = transient(y, (3, 5)[vi], -2)
                k = thump(rng, max(90, min(200, mtof(m))), n)
                y = y + k * db(M.loud(y, win=0.1) - M.loud(k, win=0.1) + thud + (0, 2)[vi])
                y = sat(y, drive * (0.8, 1.2)[vi], 0.1, 'tube', os=2)
                y = compress(y, -14, 2.5, 0.004, 0.08, detector=y / (np.max(np.abs(y)) + 1e-9))
                y = y * gated(n, tail * 0.5, tail)
                y = y + conv(hp(y, 220, 2), ir)[:n] * db(wet)
                y = fade_out(hp(y, max(45, mtof(m) * 0.55), 2), length * 0.25)
                xs.append(resample(y, SR, rate))
            xs = partials(xs, notes, target[vi], rate, most=6, front=0.25)
            xs = [tame(x, rate, 12) for x in tuned(xs, notes, rate)]
            out += dress(notes, evened(xs, rate, win=lufs_win, low=0.2), rate, (SOFT, LOUD)[vi], rr)
    return out


def wm_ostA(rng):
    """The engine of the palette: celli and contrabass, short bow, hard and dry."""
    return short_strings(rng, [36, 40, 43, 47, 50, 53, 57, 60, 64], [('celloS', 0, 0, 80), ('contraS', -4, 0, 52), ('violaS', -5, 53, 90)], 0.62, 0.16,
                         ((0, -2, -5, -11, -20, -32), (0, -1, -3, -8, -15, -25)), DARK)


def wm_ostB(rng):
    """Violas and violins, short bow, above the celli."""
    return short_strings(rng, [52, 55, 59, 62, 65, 69, 72, 76], [('violaS', 0, 0, 90), ('violinS', -1, 55, 90), ('celloS', -5, 0, 60)], 0.50, 0.13,
                         ((0, -2, -7, -15, -26, -40), (0, -1, -4, -10, -20, -33)), DARK, wet=-13, drive=1.3, thud=-20)


def wm_arp(rng):
    """Upper strings, very short, with the tick of a machine: the line that runs on top."""
    notes, rate = [53, 57, 60, 64, 67, 71, 74, 78, 81], DARK
    out = short_strings(rng, notes, [('violinS', 0, 55, 90), ('violaS', -2, 0, 90)], 0.34, 0.07,
                        ((0, -3, -9, -18, -30), (0, -2, -6, -13, -24)), rate, wet=-11, drive=1.2, thud=-24, lufs_win=0.1)
    return out


# ---------------------------------------------------------------- basses
def wm_bassSus(rng):
    """Contrabass and tuba as one deep breath, the bowed wave of a double bass through an amplifier for the edge."""
    notes, rate = [27, 30, 33, 36, 39, 42, 45, 48], DARK
    n = secs(5.6)
    cab = cabinet('bass', rng)
    xs, loops = [], []
    for m in notes:
        f = float(mtof(m))
        a = swell_free(mono(take('contra', m, length=5.5, short=False)))
        b = swell_free(mono(take('tuba', max(m, 34) if m >= 33 else m + 12, layer=0, length=4.2, short=False)))
        b = np.concatenate([b, np.zeros(max(0, n - len(b)))])[:n]
        if np.count_nonzero(b) < n:     # the tuba breathes out earlier: it goes on from its own middle
            k = max(1, np.count_nonzero(b) - secs(0.5))
            seg = b[secs(1.0):k]
            while k < n:
                q = min(len(seg), n - k + secs(0.2))
                u = np.linspace(0, 1, secs(0.2))
                b[k - secs(0.2):k] = b[k - secs(0.2):k] * np.cos(u * np.pi / 2) + seg[:secs(0.2)] * np.sin(u * np.pi / 2)
                e = min(n, k - secs(0.2) + q)
                b[k:e] = seg[secs(0.2):secs(0.2) + e - k]
                k = e
        i = iron(m, n, rng)
        i = amp(i, 5.0, cab, tight=90, mid=2)
        x = layered([(a, 0, 0), (lp(b, 420, 2), -3, 0.0), (i, -7, 0)], n)[0]
        s = sine(np.full(n, f), n, 0.0) * 0.5 * np.sqrt(np.mean(x ** 2))
        x = sat(x + s, 1.6, 0.12, 'tube', os=2)
        x = compress(x, -20, 2.5, 0.01, 0.15)
        x = np.stack([x, x])
        y, lo = held_note(x, rate, 0.6, 2.9, 0.5, 26)
        xs.append(y[0])
        loops.append(lo)
    xs = partials(xs, notes, (0, -2, -6, -12, -19, -27, -38), rate, front=3)
    xs = [periodic_again(x, lo) for x, lo in zip(xs, loops)]
    return dress(notes, evened(xs, rate, win=0.4), rate, loops=loops)


def iron(note, n, rng, kind='_dist'):
    """Ironface: a bowed double bass as an endless wave (the files repeat without a joint)."""
    have = [21, 24, 27, 30, 33, 36, 39, 42, 45, 48, 51, 54, 57, 60, 63, 66]
    k = min(have, key=lambda q: (abs(q - note), q))
    name = {0: 'c', 3: 'eb', 6: 'gb', 9: 'a'}[k % 12] + str(k // 12 - 1)
    x = load(f'stringcyborgs/Samples/ironface/{name}{kind}.wav')
    x = np.tile(x, int(np.ceil(n * 1.3 / len(x))) + 2)
    x = repitch(x[int(rng.integers(0, len(x) // 3)):][:int(n * 1.3)], note - k)[:n]
    return x / (np.std(x) + 1e-9)


def heart_wave(note, n, rng):
    """Blackheart: a bowed cello as an endless wave."""
    have = list(range(36, 85, 3))
    k = min(have, key=lambda q: (abs(q - note), q))
    name = {0: 'C', 3: 'Eb', 6: 'Gb', 9: 'A'}[k % 12] + str(k // 12 - 2)
    x = load(f'stringcyborgs/Samples/blackheart/{name}.wav')
    x = np.tile(x, int(np.ceil(n * 1.3 / len(x))) + 2)
    x = repitch(x[int(rng.integers(0, len(x) // 3)):][:int(n * 1.3)], note - k)[:n]
    return x / (np.std(x) + 1e-9)


def wm_bassPluck(rng):
    """Contrabass and celli, short bow, over a picked bass and a tuned skin: a stroke with weight."""
    notes, rate = [27, 30, 34, 37, 40, 43, 46, 50], DARK
    n, out = secs(0.95), []
    cab = cabinet('bass', rng)
    t = np.arange(n) / SR
    for vi in range(2):
        for rr in range(3):
            xs = []
            for m in notes:
                f = float(mtof(m))
                o, r = ((0, 0), (0, 1), (1, 0))[rr]
                a = mono(take('contraS', m, (0, -1)[vi], r, o, 0.95))
                b = mono(take('celloS', m if m >= 36 else m + 12, (0, -1)[vi], r, o, 0.95))
                near = min((25, 28, 30, 33, 36, 39, 42, 45, 48, 51), key=lambda q: (abs(q - m), q))
                g = amp(repitch(growly(near, ('f', 'ff')[vi], rr + 1), m - near)[:n], (2.0, 4.0)[vi], cab, tight=70, mid=2) * gated(min(n, len(growly(near, 'f', 1))), 0.18, 0.22)[:n]
                y = layered([(a, 0, 0), (b, (-6, -4)[vi], 0.002), (g, (-6, -4)[vi], 0)], n)[0]
                low = np.sin(2 * np.pi * (f * t + 0.012 * f * (1 - np.exp(-t / 0.012)))) * np.exp(-t / 0.33) * np.minimum(1, t / 0.0015)
                y = transient(y, (2, 4)[vi], 0) + low * np.max(np.abs(y)) * 0.45
                y = sat(y, (1.5, 2.3)[vi], 0.15, 'tube', os=2)
                y = compress(y, -12, 3, 0.004, 0.10, detector=y / (np.max(np.abs(y)) + 1e-9))
                y = fade_out(hp(y * gated(n, 0.30, 0.28), 26, 2), 0.2)
                xs.append(resample(y, SR, rate))
            xs = partials(xs, notes, ((0, -3, -8, -15, -23, -33, -45), (0, -1, -4, -9, -16, -24, -35))[vi], rate, front=0.35)
            xs = [tame(x, rate, 11) for x in tuned(xs, notes, rate)]
            out += dress(notes, evened(xs, rate, win=0.15), rate, (SOFT, LOUD)[vi], rr)
    return out


def wm_bassGrit(rng):
    """The bowed wave of a double bass torn by an amplifier, with the stroke of the section on its front; holds."""
    notes, rate = [27, 30, 33, 36, 39, 42, 45, 48], DARK
    n = secs(4.6)
    cab = cabinet('bass', rng, SR, 3.0)
    xs, loops = [], []
    for m in notes:
        f = float(mtof(m))
        i = iron(m, n, rng) + 0.5 * iron(m + 12, n, rng)
        t = np.arange(n) / SR
        w = 0.5 + 0.5 * np.sin(2 * np.pi * (0.33 * t + rng.random()))
        i = eq(i, ('peak', 420, -8, 1.2)) * w + eq(i, ('peak', 1100, -8, 1.2)) * (1 - w)
        i = amp(i, 11.0, cab, tight=120, mid=4) * np.minimum(1, t / 0.0015)
        a = amp(mono(take('contraS', m, -1, 0, 0, 0.9)), 7.0, cab, tight=120, mid=3)
        low = sine(np.full(n, f), n, 0.0) + 0.3 * lp(pulse(np.full(n, f), n, 0.5, 0.0, SR), 160, 2)
        x = layered([(i, 0, 0), (a * gated(len(a), 0.08, 0.12), 1, 0), (low, -1, 0)], n)[0]
        x = x * (1 + 0.4 * np.exp(-t / 0.09))
        x = compress(sat(x, 1.8, 0.1, 'tanh', os=2), -18, 2, 0.005, 0.12)
        y, lo = held_note(np.stack([x, x]), rate, 0.7, 2.2, 0.45, 28)
        xs.append(y[0])
        loops.append(lo)
    xs = partials(xs, notes, (-1, 0, -2, -5, -10, -16, -26), rate, front=2.5)
    return dress(notes, evened(xs, rate, win=0.3), rate, loops=loops)


def wm_sub(rng):
    """The lowest pipe of the palette: a sine that swells instead of striking, with more of its octave and twelfth, as a large drum shell answers a tone."""
    notes, rate, sr = [24, 27, 30, 33, 36, 39, 42], DARK, SR * 2
    out, loops = [], []
    for m in notes:
        c = Cycle(m, 0.3, 1.2, rate)
        x = sine(c.freq(), c.n, 0.0, sr) + 0.17 * sine(c.freq(0, 2), c.n, 0.25, sr) + 0.05 * sine(c.freq(0, 3), c.n, 0.1, sr)
        x = sat(x, 1.5, 0.18, 'tube', os=1) * np.sin(np.clip(c.t / 0.022, 0, 1) * np.pi / 2)
        x, lo = c.cut(lp(x, 700, 2, sr))
        out.append(x)
        loops.append(lo)
    return dress(notes, evened(out, rate, win=0.4, low=0.8), rate, loops=loops)


# ---------------------------------------------------------------- pads
def wm_padDark(rng):
    """Low celli and contrabass without time: the colour of the section with new phases, a bowed iron rim far behind, in the hall."""
    notes, rate = [41, 45, 49, 53, 57, 61, 65], DARK
    rim = load('vcsl/Idiophones/Struck Idiophones/Brake Drum/BrakeDrum1_Bowed_rr2_Mid.wav')
    xs, loops = [], []
    for m in notes:
        n = int(3.4 * rate)
        a, b = int(0.2 * rate), int(0.2 * rate) + n
        src = [swell_free(take('cello', m, other=o, length=7, short=False)) for o in (0, 1)]
        if m <= 57:
            src.append(swell_free(take('contra', m, length=7, short=False)) * 1.2)
        colour = sum(mono(s)[:secs(6)][:min(len(mono(q)) for q in src)] / (np.std(mono(s)) + 1e-9) for s in src)
        y = np.stack([smear(colour, n, rng, rate) for _ in range(2)])
        c = smear(colour, n, rng, rate)
        y = 0.75 * y + 0.9 * c
        # a slow breath over the filter, whole cycles
        p = np.arange(n) / n
        fc = 900 * (mtof(m) / 220) ** 0.3 * 2 ** (0.5 * np.sin(2 * np.pi * (p + rng.random())))
        y = np.concatenate([y, y, y], axis=1)
        y = moving_lp(y, np.tile(fc, 3), 0.1, rate)
        r = smear(lp(hp(rim, 380, 2), 3200, 2), n, rng, rate)
        r = np.tile(r, 3) * db(-27) * np.std(y)
        y = y + np.stack([r, np.roll(r, n // 3)])
        w = conv(hp(y, 160, 2, rate), resample(orchestra_hall(), SR, rate) * 1.4)
        y = (y * 0.8 + w * 0.8)[:, 2 * n - a:]
        y = hp(y, 90, 1, rate)[:, :a + n]
        y = np.concatenate([y, y[:, a:a + 64]], axis=1)
        y = y * np.sin(np.clip(np.arange(y.shape[1]) / (0.12 * rate), 0, 1) * np.pi / 2) ** 2
        xs.append(y)
        loops.append((a, a + n))
    xs = balance(xs, (None, None, 0, -1, -7, -15, -25, -38, None), rate, most=6, each=2, front=3)
    xs = [periodic_again(x, lo) for x, lo in zip(xs, loops)]
    return dress(notes, evened(xs, rate, win=1.0), rate, loops=loops)


def periodic_again(x, lo):
    """After one more filter the first round of a loop is not yet like the second: a short cross fade makes them meet again."""
    a, b = lo
    return bake_loop(x, a, b, min(a - 8, 2400))


def wm_padWarm(rng):
    """Violas and celli with a soft horn inside: half real players, half the colour of them."""
    notes, rate = [49, 53, 57, 61, 65, 69, 73], DARK
    n, xs, loops = secs(5.8), [], []
    for m in notes:
        v = swell_free(take('viola', m, length=5.6, short=False))
        c = swell_free(take('cello', m, length=5.6, short=False))
        h = swell_free(take('horn', min(m, 62), layer=0, length=5.6, short=False)) if m <= 65 else None
        col = np.stack([smear(mono(v) + mono(c)[:v.shape[1]] if c.shape[1] >= v.shape[1] else mono(v), n, rng, SR) for _ in range(2)])
        parts = [(place(v, -0.35), 0, 0), (place(c, 0.35), -1, 0.01), (col, -2, 0)]
        if h is not None:
            parts.append((place(np.pad(h, ((0, 0), (0, max(0, n - h.shape[1])))), 0.05, 0.5), -5, 0.02))
        x = lp(layered(parts, n), 3600, 1)
        x = in_hall(x, -6)
        y, lo = held_note(x, rate, 0.55, 2.9, 0.5, max(120, mtof(m) * 0.55))
        xs.append(y)
        loops.append(lo)
    xs = balance(xs, (None, None, -2, 0, -5, -12, -22, -34, None), rate, most=6, each=2, front=3)
    return dress(notes, evened(xs, rate, win=1.0), rate, loops=loops)


# ---------------------------------------------------------------- brass
def players(key, note, layer, rng, count=2, length=4.0):
    """A small section from single players: neighbouring notes brought to one pitch, each a little off in time and tune."""
    out = []
    for o in range(count):
        x = swell_free(take(key, note, layer, other=o, length=length, short=False, thr=-8), tau=0.25, before=0.10)
        out.append((place(repitch(x, rng.uniform(-4, 4) / 100), (-0.35, 0.3, 0.0)[o], 0.6), -1.5 * o, rng.uniform(0, 0.010) if o else 0.0))
    return out


def wm_brass(rng):
    """Horns, trombones and tuba as one section in the hall: soft and round, or with metal in it."""
    notes, rate = [40, 44, 48, 52, 56, 60, 65], DARK
    out = []
    n = secs(4.4)
    for vi in range(2):
        xs, loops = [], []
        for m in notes:
            parts = [(x, g, d) for x, g, d in players('horn', m, (0, -1)[vi], rng, 2, 3.6)]
            parts += [(x, g + (-3, 0)[vi], d) for x, g, d in players('bone', m, (0, -1)[vi], rng, 2, 3.6)]
            if m <= 53:
                parts += [(x, g - 3, d) for x, g, d in players('tuba', m, (0, -1)[vi], rng, 1, 3.4)]
            short_ = min(p[0].shape[1] for p in parts)
            use = min(n, max(short_, secs(2.6)))
            x = layered(parts, use)
            t = np.arange(use) / SR
            if vi:      # lips and metal: the bend grows with the level, as in a real bell
                x = x / np.max(np.abs(x))
                b = hp(sat(eq(x, ('peak', 1100, 5, 0.7)), 5.0, 0.25, 'tube', os=2), 700, 1)
                x = x + b * db(-7) * (1 + 0.5 * np.exp(-t / 0.10))
                x = x * (1 + 0.45 * np.exp(-t / 0.09))
            x = in_hall(x, (-7, -9)[vi])
            y, lo = held_note(x, rate, 0.5, use / SR - 0.75, 0.42, max(50, mtof(m) * 0.6))
            xs.append(y)
            loops.append(lo)
        xs = partials(xs, notes, ((0, -3, -10, -21, -34, -46), (0, 0, -3, -9, -18, -30))[vi], rate, most=6, front=2.4)
        out += dress(notes, evened(xs, rate, win=0.4, low=0.2), rate, (SOFT, LOUD)[vi], loops=loops)
    return out


def wm_stab(rng):
    """Short chord of the whole band: trombones, horns, low strings and a drum skin, cut off in the hall."""
    notes, rate = [47, 50, 53, 58, 62, 65, 70], DARK
    n, out = secs(0.95), []
    for vi in range(2):
        for rr in range(2):
            xs = []
            for m in notes:
                parts = [(place(take('boneS', m, (0, -1)[vi], rr, 0, 0.9), -0.35, 0.6), 0, 0), (place(take('boneS', m, (0, -1)[vi], rr, 1, 0.9), 0.35, 0.6), -2, 0.003),
                         (place(take('hornS', m, (0, -1)[vi], rr, 0, 0.9), 0.15, 0.6), -2, 0.002), (place(take('celloS', m, (0, -1)[vi], rr, 0, 0.9), 0.4, 0.7), -4, 0)]
                if m <= 62:
                    parts.append((place(take('tubaS', m - 12, 0, rr, 0, 0.9), 0.0, 0.4), -6, 0))
                else:
                    parts.append((place(take('violaS', m, (0, -1)[vi], rr, 0, 0.9), -0.3, 0.7), -5, 0))
                x = layered(parts, n)
                x = x / np.max(np.abs(x))
                if vi:
                    x = x + hp(sat(eq(x, ('peak', 1100, 5, 0.7)), 5.0, 0.25, 'tube', os=2), 700, 1) * db(-8)
                k = thump(rng, 95, n)
                x = x + k * np.sqrt(np.mean(x[:, :secs(0.1)] ** 2)) * (0.5, 0.9)[vi]
                x = x * gated(n, 0.16, (0.13, 0.17)[vi])
                w = conv(hp(x, 200, 2), orchestra_hall()) * gated(n, 0.30, 0.10)
                x = fade_out(hp(x + w * db(-7), 70, 2), 0.2)
                xs.append(resample(x, SR, rate))
            xs = partials(xs, notes, ((0, -1, -6, -14, -26), (0, 1, -2, -8, -17))[vi], rate, most=6, front=0.3)
            xs = [tame(x, rate, 12) for x in tuned(xs, notes, rate)]
            out += dress(notes, evened(xs, rate, win=0.12, low=0.2), rate, (SOFT, LOUD)[vi], rr)
    return out


# ---------------------------------------------------------------- leads
def wm_leadA(rng):
    """A bowed cello through a hot amplifier: the voice of the war palette, late vibrato, hall."""
    notes, rate = [54, 57, 60, 63, 66, 69, 72, 75, 78, 81], DARK
    n = secs(3.6)
    cab = cabinet('guitar', rng)
    xs, loops = [], []
    for m in notes:
        x = heart_wave(m, n + secs(0.2), rng)
        lift = np.clip((np.arange(n) / SR - 0.25) / 0.6, 0, 1)
        t = np.arange(n) / SR
        glide = 80 / 1200 * np.exp(-t / 0.02)
        ph = np.cumsum(2 ** (12 / 1200 * np.sin(2 * np.pi * 5.1 * t) * lift - glide)) - 1
        from scipy.ndimage import map_coordinates
        x = map_coordinates(x, [ph], order=3, mode='nearest')
        a = mono(take('cello', m, length=3.4, short=False)) if m <= 77 else mono(take('viola', m, length=3.4, short=False))
        a = np.pad(swell_free(a), (0, max(0, n - len(a))))[:n]
        d = amp(x, 7.0, cab, tight=160, mid=3) * np.minimum(1, t / 0.004)
        y = layered([(d, 0, 0), (a, -7, 0)], n)
        y = hp(y, max(150, mtof(m) * 0.65), 2)
        y = in_hall(y, -9, 260)
        z, lo = held_note(y, rate, 0.85, 2.2, 0.45, 120)
        xs.append(z)
        loops.append(lo)
    xs = [lp(x, 5000, 1, rate) for x in partials(xs, notes, (0, -1, -4, -10, -20, -33), rate, most=6, front=2.4)]
    return dress(notes, evened(xs, rate, win=0.4, low=0.1), rate, loops=loops)


def wm_leadB(rng):
    """High violins alone, thin and far, a breath of a second octave: grief, not triumph."""
    notes, rate = [54, 57, 60, 64, 67, 71, 74, 78, 82], DARK
    n = secs(5.2)
    xs, loops = [], []
    for m in notes:
        a = swell_free(take('violin', max(m, 55), length=5, short=False, thr=-7)) if m >= 55 else swell_free(take('viola', m, length=5, short=False, thr=-7))
        b = swell_free(take('violin' if m >= 57 else 'viola', m, other=1, length=5, short=False, thr=-7))
        if m == 54:
            a = swell_free(take('viola', m, length=5, short=False, thr=-7))
        s = sine(float(mtof(m)) * drift(n, rng, 4, 1.0), n, 0.0) * np.sin(np.clip(np.arange(n) / SR / 0.05, 0, 1) * np.pi / 2)
        y = layered([(place(a, -0.12, 0.5), 0, 0), (place(b, 0.12, 0.5), -4, 0.006), (np.stack([s, s]), -7, 0)], n)
        y = hp(y, max(170, mtof(m) * 0.65), 2)
        y = in_hall(y, -4, 260)
        z, lo = held_note(y, rate, 0.7, 2.9, 0.5, 140)
        xs.append(z)
        loops.append(lo)
    xs = [lp(x, 5600, 1, rate) for x in partials(xs, notes, (0, -4, -9, -17, -28, -41), rate, most=6, front=3)]
    return dress(notes, evened(xs, rate, win=0.4, low=0.1), rate, loops=loops)


NIGHT = dict(strings=(nd_strings, 'harmony', 'loop', 0.45, -24.0, 1.0, 52, 87))
WAR = dict(
    bassSus=(wm_bassSus, 'bass', 'loop', 0.12, -17.5, 0.4, 24, 51),
    sub=(wm_sub, 'bass', 'loop', 0.14, -22.0, 0.4, 22, 45),
    bassPluck=(wm_bassPluck, 'bass', 'hold', 0.08, -15.5, 0.1, 24, 53),
    bassGrit=(wm_bassGrit, 'bass', 'loop', 0.07, -16.0, 0.3, 24, 51),
    ostA=(wm_ostA, 'harmony', 'hold', 0.10, -20.5, 0.1, 33, 67),
    ostB=(wm_ostB, 'harmony', 'hold', 0.10, -21.0, 0.1, 49, 79),
    arp=(wm_arp, 'harmony', 'hold', 0.10, -24.0, 0.1, 50, 84),
    padDark=(wm_padDark, 'harmony', 'loop', 0.70, -26.0, 1.0, 38, 69),
    padWarm=(wm_padWarm, 'harmony', 'loop', 0.60, -26.0, 1.0, 46, 77),
    strings=(wm_strings, 'harmony', 'loop', 0.45, -23.0, 1.0, 52, 87),
    brass=(wm_brass, 'harmony', 'loop', 0.25, -20.0, 0.4, 37, 69),
    leadA=(wm_leadA, 'lead', 'loop', 0.25, -19.5, 0.4, 51, 85),
    leadB=(wm_leadB, 'lead', 'loop', 0.40, -21.0, 0.4, 51, 86),
    stab=(wm_stab, 'harmony', 'hold', 0.18, -19.5, 0.1, 44, 74),
)
