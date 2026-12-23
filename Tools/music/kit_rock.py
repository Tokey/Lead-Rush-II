"""The rock band: guitars, picked bass and a live kit. Recorded strings and drums (CC0), everything after the string is made here:
a pedal that pushes the middle, two tube stages bent unevenly, a power stage and a loudspeaker in its box (own filters, no recorded cabinet).

A power chord is played by three recorded strings that go through ONE amplifier, because the growl of a chord is what they do to each other there.
Every round robin is another take: another guitar, another recorded stroke, another speaker. The composer plays two of them left and right."""
import os

import numpy as np

import kit_measure as M
from kit_dsp import *
from kit_drums import add, body, crush, cut, gate, level, mics, norm, polar, rattle, snare_hit, start_of, tone, trim
from kit_file import SAMPLES, load, rng_for
from kit_synth import LOUD, R, SOFT, Cycle, balance, dress, evened, gated, growly, held, in_tune, partials, tame, tuned

PC = 'c db d eb e f gb g ab a bb b'.split()
COLOURS = ('black', 'green')
RATE = 32000
LOW = 24000          # what has nothing to say above 9 kHz


# ---------------------------------------------------------------- strings
_have = {}


def strings(colour):
    """Notes that are recorded as long strokes for this guitar."""
    if colour not in _have:
        names = os.listdir(os.path.join(SAMPLES, 'guitars', 'Samples', colour, 'ord'))
        out = set()
        for f in names:
            p = f.split('_')
            if p[0] == 'twang' and p[2] == 'f':
                out.add(PC.index(p[1][:-1]) + 12 * int(p[1][-1]))
        _have[colour] = sorted(out)
    return _have[colour]


def string(colour, note, rr, length):
    """One long picked string, in tune, from its first sample on, [n] at 48 kHz."""
    near = min(strings(colour), key=lambda q: (abs(q - note), q))
    takes = [f for f in (f'guitars/Samples/{colour}/ord/twang_{PC[near % 12]}{near // 12}_f_rr{(rr + k) % 4 + 1}.wav' for k in range(4)) if os.path.exists(os.path.join(SAMPLES, f))]
    x = load(takes[0], length=length + 0.6)
    x = in_tune(x[max(0, start_of(x, -24) - 16):], near, start=0.12, length=0.6)
    if near != note:
        x = repitch(x, note - near)
    n = secs(length)
    x = np.pad(x, (0, max(0, n - len(x))))[:n]
    return x / (np.sqrt(np.mean(x[:secs(0.35)] ** 2)) + 1e-9) * 0.2


def muted(colour, note, rr, length=0.5):
    """One short stroke under the palm."""
    near = max(40, note)
    x = load(f'guitars/Samples/{colour}/stac/staccato_{PC[near % 12]}{near // 12}_rr{rr % 4 + 1}.wav')
    # some takes scratch the string long before they strike it
    x = in_tune(x[max(0, start_of(x, -12) - 20):], near, start=0.04, length=0.3)
    if near != note:
        x = repitch(x, note - near)
    n = secs(length)
    x = np.pad(x, (0, max(0, n - len(x))))[:n]
    return x / (np.max(np.abs(x)) + 1e-9)


def settled(xs, notes, rate, start=0.06, length=0.5):
    """Tuning after the amplifier, also for a recorded stroke that lies further away than `tuned` accepts."""
    out = []
    for x, m in zip(xs, notes):
        c, apart = M.f0(x, float(mtof(m)), rate, start=start, length=length)
        n = x.shape[-1]
        out.append(repitch(x, -c / 100)[..., :n] if 1.0 < abs(c) < 65 and apart < 60 else x)
    return tuned(out, notes, rate)


# ---------------------------------------------------------------- amplifier and loudspeaker
BOX = {
    # tight and forward
    'steel': ((40, 65, 85, 110, 150, 220, 350, 500, 750, 1100, 1600, 2300, 3100, 3900, 4700, 5600, 6800, 8500, 11000, 15000),
              (-26, -12, -4, 2, 2.5, 0.5, -2.5, -3, -1.5, 0, 2, 3, 2.5, 1, -3, -10, -20, -31, -44, -60)),
    # darker, more chest, for the mean maps
    'rust': ((40, 65, 85, 110, 150, 220, 350, 500, 750, 1100, 1600, 2300, 3100, 3900, 4700, 5600, 6800, 8500, 11000, 15000),
             (-24, -9, -2, 3, 3, 1.5, -1, -1.5, 0, 1.5, 2.5, 1.5, 0, -3, -9, -17, -27, -38, -50, -64)),
    # a small open box for clean strings
    'open': ((60, 90, 130, 200, 350, 600, 1000, 1800, 2800, 4000, 5200, 6500, 9000, 13000),
             (-20, -8, -1, 1, 0, -1, 0, 1.5, 2.5, 1.5, -2, -9, -22, -40)),
}


def box(kind, take):
    """Speaker number `take`: the usual curve, small bumps of its own, the sound off the floor a little later."""
    rng = rng_for('box', kind, take)
    f, g = np.array(BOX[kind][0], float), np.array(BOX[kind][1], float)
    ff = 2 ** np.arange(np.log2(40), np.log2(15000), 0.16)
    gg = np.interp(np.log2(ff), np.log2(f), g)
    bump = np.convolve(rng.normal(0, 1, len(ff)), [0.25, 0.5, 0.25], 'same') * 2.0
    bump *= np.clip(np.log2(ff / 180), 0, 1)
    h = minphase_fir(ff, gg + bump, 1024)
    y = np.zeros(1600)
    y[:1024] = h
    for ms, a in ((rng.uniform(0.7, 1.1), -0.16), (rng.uniform(2.2, 3.4), 0.13), (rng.uniform(6, 9), -0.07)):
        k = int(ms * SR / 1000)
        y[k:] += lp(np.pad(h, (0, 576)), 2600, 1)[:1600 - k] * a
    return y


def rig(x, drive, kind, take, tight=150, push=8.5, scoop=-2.5, second=2.2):
    """Pedal, two tube stages, tone controls, power stage, speaker. x about 0.2 rms on the stroke; drive 1 = just at the edge, 12 = full."""
    y = hp(x, tight, 2)                                              # the low end must be thin before the bend, or it turns to mud
    y = eq(y, ('peak', 760, push, 0.5), ('high', 4200, -4, 0.7))
    y = sat(y, drive, 0.22, 'tube', os=8, level=False)
    y = lp(hp(y, 95, 1), 7500, 1)
    y = sat(y, 1.0 + second * min(1.0, drive / 8), -0.12, 'tube', os=8, level=False)
    y = eq(hp(y, 60, 2), ('low', 130, 3.5, 0.7), ('peak', 480, scoop, 0.8), ('peak', 2500, 1.5, 0.8))
    y = sat(y, 1.15, 0.03, 'tanh', os=4, level=False)
    return conv(y, box(kind, take))


def dead(x, tau_ms=6):
    """The noise of the strings before the stroke and after the tail stays out."""
    return fade_in(x, tau_ms / 10000)


# octave bands 31 63 125 250 500 1k 2k 4k 8k
CHORD_TONE = (None, None, 0, 0, -3, -4, -10, -20, None)      # the dip at 2 kHz leaves room for the steps of enemies
MUTE_TONE = (None, None, 1, 0, -4, -6, -12, -22, None)
# the steps of enemies live between 1.5 and 4 kHz: the guitars lean back there
ROOM = (("peak", 2500, -3.0, 0.7),)


# ---------------------------------------------------------------- guitars
def chords(kind, gain=13.0):
    def make(rng):
        """Root, fifth and octave on three strings, let ring."""
        notes, length, out = [37, 40, 43, 46, 49, 52, 55, 58], 2.7, []
        for rr in range(4):
            xs = []
            for m in notes:
                c = COLOURS[rr % 2]
                a, b, d = string(c, m, rr, length), string(c, m + 7, rr + 1, length), string(c, m + 12, rr + 2, length)
                late = sorted(rng.uniform(0.002, 0.012, 2))
                if rr % 2:      # an up stroke meets the thin string first
                    x = add((d, -3.0), (b, -1.0, late[0]), (a, 0.0, late[1]))
                else:
                    x = add((a, 0.0), (b, -1.0, late[0]), (d, -4.0, late[1]))
                x = x[:secs(length)]
                y = rig(x * 0.7, gain * rng.uniform(0.92, 1.08), kind, rr)
                t = np.arange(len(y)) / SR
                y = y * (0.82 + 0.18 * np.exp(-t / 0.25)) * np.exp(-t / 5.5)
                xs.append(resample(fade_out(dead(hp(y, 70, 2)), 0.9), SR, RATE))
            xs = balance(xs, CHORD_TONE, RATE, most=5, each=2.0, front=1.2)
            xs = [eq(x, *ROOM, sr=RATE) for x in xs]
            out += dress(notes, evened(xs, RATE, win=0.4, low=0.3), RATE, rr=rr)
        return out
    return make


def mutes(kind):
    def make(rng):
        """The palm on the strings: soft = one string at the edge of the amplifier, hard = root and fifth, thick and short."""
        notes, out = [37, 40, 43, 46, 49, 52, 56, 60], []
        for vi in range(2):
            for rr in range(5):
                xs = []
                for m in notes:
                    c = COLOURS[(rr + vi) % 2]
                    x = muted(c, m, rr)
                    if vi:
                        x = add(x, (muted(c, m + 7, rr + 1), -5.0, rng.uniform(0.0005, 0.003)))[:len(x)]
                    y = rig(x * (0.35, 0.8)[vi], (3.0, 10.0)[vi] * rng.uniform(0.9, 1.1), kind, rr, tight=95, push=(4, 6.5)[vi])
                    # the thump of the box under the palm
                    y = eq(y, ('peak', 125, (2, 4)[vi], 1.1))
                    y = hp(y, 65, 2) * gated(len(y), (0.05, 0.075)[vi], (0.055, 0.085)[vi] * rng.uniform(0.9, 1.12))
                    xs.append(resample(fade_out(dead(y), 0.15), SR, RATE))
                tg = MUTE_TONE if vi else tuple(None if v is None else v - d for v, d in zip(MUTE_TONE, (0, 0, 0, 0, 2, 4, 7, 10, 0)))
                xs = [tame(eq(x, *ROOM, sr=RATE), RATE, 12) for x in balance(xs, tg, RATE, most=6, each=2.0, front=0.25)]
                out += dress(notes, evened(settled(xs, notes, RATE, 0.02, 0.25), RATE, win=0.1, low=0.3), RATE, (SOFT, LOUD)[vi], rr)
        return out
    return make


def notes_open(kind):
    def make(rng):
        """One open string through the same amplifier, for riffs of single notes."""
        notes, length, out = [37, 40, 43, 46, 49, 52, 55, 58, 62, 66, 70], 2.0, []
        for vi, rrs in ((0, 2), (1, 2)):
            for rr in range(rrs):
                xs = []
                for m in notes:
                    x = string(COLOURS[(rr + vi) % 2], m, rr + vi, length)
                    y = rig(x * 0.8, (2.6, 10.0)[vi] * rng.uniform(0.92, 1.08), kind, rr)
                    t = np.arange(len(y)) / SR
                    y = y * (0.75 + 0.25 * np.exp(-t / 0.2)) * np.exp(-t / 3.5)
                    xs.append(resample(fade_out(dead(hp(y, 70, 2)), 0.6), SR, RATE))
                tg = (None, None, 0, 0, -1, -3, -8, -17, None) if vi else (None, None, 0, 0, -3, -7, -13, -24, None)
                xs = balance(xs, tg, RATE, most=5, each=2.0, front=0.8)
                xs = [eq(x, *ROOM, sr=RATE) for x in xs]
                out += dress(notes, evened(tuned(xs, notes, RATE), RATE, win=0.3, low=0.25), RATE, (SOFT, LOUD)[vi], rr)
        return out
    return make


def shaken(x, cents, hz, begin, full, phase=0.0):
    """Vibrato of the finger: comes late, reads the string through a delay that moves."""
    t = np.arange(len(x)) / SR
    lift = np.clip((t - begin) / (full - begin), 0, 1)
    depth = (2 ** (cents / 1200) - 1) / (2 * np.pi * hz)
    return moved(x, 0.002 + depth * (np.sin(2 * np.pi * hz * t + phase) * lift + 1), SR)


def rb_leadA(rng):
    """The solo guitar: one string far into the amplifier, held by it, the finger shakes it when it stays."""
    notes, length, out = [52, 55, 58, 61, 64, 67, 70, 73, 76, 79, 82], 2.9, []
    for rr in range(2):
        xs = []
        for m in notes:
            x = string(COLOURS[rr], m, rr + 1, length)
            x = compress(x, -24, 4, 0.003, 0.15, makeup=6)
            x = shaken(x, rng.uniform(13, 18), rng.uniform(5.0, 5.6), 0.32, 0.8, rng.random() * 6)
            y = rig(x * 0.9, 14.0, 'rust', 4 + rr, tight=max(120, mtof(m) * 0.6), push=9, scoop=0)
            y = hp(y, max(110, mtof(m) * 0.7), 2)
            t = np.arange(len(y)) / SR
            xs.append(resample(fade_out(dead(y * np.exp(-t / 9.0)), 1.0), SR, LOW))
        xs = [lp(eq(x, ('peak', 1300, 2.0, 0.8), sr=LOW), 5200, 1, LOW) for x in xs]
        out += dress(notes, evened(tuned(xs, notes, LOW), LOW, win=0.4, low=0.1), LOW, rr=rr)
    return out


def rb_leadB(rng):
    """The second guitar: the neck pickup, warm, just before it breaks up. Octaves, answers, hints of the tune."""
    notes, length, out = [47, 51, 55, 59, 63, 67, 71, 75, 79], 2.6, []
    for rr in range(2):
        xs = []
        for m in notes:
            x = string(COLOURS[1 - rr], m, rr, length)
            x = shaken(compress(x, -22, 3, 0.004, 0.12, makeup=4), 8, 4.8, 0.5, 1.1, rng.random() * 6)
            y = rig(x * 0.6, 4.0, 'rust', 6 + rr, tight=max(100, mtof(m) * 0.6), push=5, scoop=0, second=1.0)
            y = lp(hp(y, max(100, mtof(m) * 0.7), 2), 3400, 1)
            xs.append(resample(fade_out(dead(y), 1.0), SR, LOW))
        out += dress(notes, evened(tuned(xs, notes, LOW), LOW, win=0.4, low=0.1), LOW, rr=rr)
    return out


def rb_arp(rng):
    """The clean guitar: two takes of a slow chorus, cold and close; its echo comes from the mixer."""
    notes, length, out = [47, 51, 54, 57, 60, 64, 68, 72, 76], 2.2, []
    for rr in range(2):
        xs = []
        for m in notes:
            x = string('green' if rr == 0 else 'black', m, rr + 2, length)
            y = compress(eq(hp(x, 90, 2), ('high', 2500, 3, 0.7)), -20, 3, 0.006, 0.15, makeup=3)
            y = sat(y, 1.6, 0.1, 'tube', os=4)
            t = np.arange(len(y)) / SR
            w = moved(y, 0.009 + 0.0011 * np.sin(2 * np.pi * 0.55 * t + rr * 2.1), SR) - 0.6 * moved(y, 0.013 + 0.0014 * np.sin(2 * np.pi * 0.41 * t + 1), SR)
            y = conv(y + 0.55 * w, box('open', rr))
            xs.append(resample(fade_out(dead(y), 0.8), SR, RATE))
        out += dress(notes, evened(tuned(xs, notes, RATE), RATE, win=0.3, low=0.15), RATE, rr=rr)
    return out


def rb_strings(rng):
    """A string that the loudspeaker keeps alive: it swells slowly, then the octave and the fifth above it speak in turns. Holds as long as wanted."""
    notes, rate = [55, 59, 63, 67, 71, 75, 79, 83], 24000
    cy = [Cycle(m, 1.6, 2.6, rate) for m in notes]
    out, loops = [], []
    for c in cy:
        v = c.vibrato(9, 5.0, 0.6, 1.5)
        s = saw(c.freq(0, 1, v), c.n, 0.0, R, 0.8)
        s = lp(s, c.f * 2.2, 2, R) * 0.30
        s += sine(c.freq(0, 2, v), c.n, 0.1, R) * (0.10 + 0.07 * c.slow(1, rng.random())) + sine(c.freq(0, 3, v), c.n, 0.3, R) * (0.07 + 0.06 * c.slow(1, rng.random()))
        y = resample(s, R, SR)
        nz = bp(rng.normal(0, 1, len(y)), 700, 3000) * 0.0
        y = rig((y + nz) * np.minimum(1, (np.maximum(c.t[::2], 0) / 0.9)) ** 0.7 * 0.8, 8.0, 'rust', 8, tight=max(140, c.f * 0.6), push=5, scoop=0)
        y = lp(hp(y, c.f * 0.7, 2), 3600, 2)
        z, lo = held(y, c, rate, 0.08)
        out.append(z * np.minimum(1, np.arange(len(z)) / rate / 0.05))
        loops.append(lo)
    return dress(notes, evened(out, rate, win=0.4, low=0.1), rate, loops=loops)


def rb_scrape(rng):
    """The edge of the pick down the wound string."""
    out = []
    for rr in range(4):
        x = load(f'growlybass/scrape/scrape_{rr + 1}_rr{rr % 4 + 1}.wav', length=1.6)
        x = x[max(0, start_of(x, -30) - 40):]
        x = x / (np.max(np.abs(x)) + 1e-9)
        n = min(len(x), secs(1.3))
        y = rig(hp(x[:n], 220, 2) * 0.6, 7.0, 'steel', rr, tight=260, push=3)
        y = fade_out(dead(y), 0.5)
        out.append((level(y, win=0.3), (0.0, 1.0), rr))
    return out


# ---------------------------------------------------------------- bass
BASS_AT = [26, 28, 30, 33, 36, 39, 42, 45, 48]
BASS_RECORDED = (25, 28, 30, 33, 36, 39, 42, 45, 48, 51)


def bass(rng, drive, grain, length, rate, rrs, target, art='ff'):
    """Picked electric bass: the floor stays clean and even, only what lies above it goes into the amplifier."""
    out = []
    for rr in range(rrs):
        xs = []
        for m in BASS_AT:
            near = min(BASS_RECORDED, key=lambda q: (abs(q - m), q))
            x = growly(near, art, rr % 4 + 1)
            x = repitch(x, m - near) if near != m else x
            n = secs(length)
            x = np.pad(x, (0, max(0, n - len(x))))[:n]
            x = x / (np.sqrt(np.mean(x[:secs(0.3)] ** 2)) + 1e-9) * 0.2
            low = compress(lp(x, 190, 2), -22, 5, 0.008, 0.12, makeup=6)
            top = sat(eq(hp(x, 170, 2), ('peak', 900, 5, 0.6)), drive, 0.2, 'tube', os=8, level=False)
            top = sat(hp(top, 150, 1), 1.0 + drive * 0.12, 0.05, 'tanh', os=4, level=False)
            top = conv(top, box('rust', 10 + rr))
            y = low / np.sqrt(np.mean(low[:secs(0.3)] ** 2)) + top / np.sqrt(np.mean(top[:secs(0.3)] ** 2)) * db(grain)
            y = compress(y * 0.12, -20, 3.5, 0.004, 0.10)
            y = hp(y, 32, 2)
            xs.append(resample(fade_out(dead(y), min(0.6, length * 0.3)), SR, rate))
        xs = partials(xs, BASS_AT, target, rate, most=7, front=0.5)
        out += dress(BASS_AT, evened(settled(xs, BASS_AT, rate), rate, win=0.25), rate, rr=rr)
    return out


def rb_bassPluck(rng):
    return bass(rng, 3.0, -7, 1.4, LOW, 3, (-1, 0, -3, -7, -12, -19, -30))


def rb_bassGrit(rng):
    return bass(rng, 9.0, -2, 2.3, LOW, 3, (-1, 0, -2, -4, -7, -13, -25))


def rb_bassSus(rng):
    return bass(rng, 2.0, -10, 2.8, LOW, 1, (0, 0, -5, -11, -18, -27, -38))


# ---------------------------------------------------------------- drums
def rb_kick(rng):
    """A hard beater on a real drum, short and dry, with just enough floor."""
    out = []
    room = mono(room_ir(rng_for('rock', 'kickroom'), (7, 6, 3.2), 0.35, 0.5, early=1.0, late=0.7))
    for v, vl, vel in ((0, 12, (0, 0.55)), (1, 14, (0.55, 1))):
        for rr in range(4):
            c, sn, oh = mics('kick_24/kick', f'k_vl{vl}', rr, ('kick', 'sn', 'oh'))
            oh = mono(oh)
            low = body(rng, 58.0, ((1.1, 0.018), (3.0, 0.003)), 0.010, 0.060, 0.40, 0.0006, 0.008, 1.4)
            real = norm(eq(hp(cut(c, 0.38), 45, 2), ('peak', 340, -5, 1.0)))
            click = norm(gate(bp(oh, 2200, 8000, 2), 0.004, 0.006)[:secs(0.05)])
            skin = norm(gate(bp(sn, 400, 3500, 1), 0.007, 0.012)[:secs(0.08)])
            air = gate(crush(oh, 1.1), 0.07, 0.035)[:secs(0.3)]
            y = add((real, 0.0), (polar(real, norm(low)), -4), (click, -7 if v else -12), (skin, -7 if v else -11), (norm(air), -12 if v else -17))
            y = sat(y / np.max(np.abs(y)), 2.2 if v else 1.6, 0.06, 'tube')
            y = add(y, (norm(conv(hp(np.pad(y, (0, secs(0.15))), 150), room)), -19))
            y = tone(y, [-3, 0, -6, -13, -16, -17, -18, -24, -38] if v else [-3, 0, -7, -14, -20, -23, -27, -36, -52], keep=1)
            y = limit(norm(transient(y, 3, -1), 2.5), 0.0, 0.03)
            out.append((level(cut(trim(y), 0.46, 0.22)), vel, rr))
    return out


def rb_kick2(rng):
    """The open drum in a big room, for the heavy beats."""
    out = []
    room = mono(room_ir(rng_for('rock', 'kick2room'), (11, 8, 4.5), 0.65, 0.45, early=0.9, late=1.0))
    for v, vl, vel in ((0, 4, (0, 0.55)), (1, 6, (0.55, 1))):
        for rr in range(4):
            c, sn, oh = mics('kick_24_nodamp/kick', f'k_nodamp_vl{vl}', rr, ('kick', 'sn', 'oh'))
            oh = mono(oh)
            low = body(rng, 50.0, ((1.3, 0.024), (3.5, 0.0035)), 0.014, 0.085, 0.7, 0.0006, 0.008, 1.6)
            real = norm(eq(hp(cut(c, 0.6), 42, 2), ('peak', 330, -4, 1.0)))
            click = norm(gate(bp(oh, 2000, 7500, 2), 0.005, 0.008)[:secs(0.06)])
            air = gate(crush(oh, 1.3, 0.12), 0.13, 0.06)[:secs(0.5)]
            y = add((real, 0.0), (polar(real, norm(low)), -4), (click, -8 if v else -13), (norm(air), -8 if v else -13))
            y = sat(y / np.max(np.abs(y)), 2.6 if v else 1.9, 0.08, 'tube')
            y = add(y, (norm(conv(hp(np.pad(y, (0, secs(0.25))), 140), room)), -15))
            y = tone(y, [-2, 0, -6, -11, -15, -17, -19, -26, -40] if v else [-2, 0, -7, -13, -19, -23, -28, -38, -54], keep=1)
            y = limit(norm(y, 3.0), 0.0, 0.04)
            out.append((level(cut(trim(y), 0.75, 0.35)), vel, rr))
    return out


def rock_snare(rng, folder, names, rim, up_, tone_hi, room, wet, length, crack):
    out = []
    for v, vel in enumerate(((0, 0.4), (0.4, 0.75), (0.75, 1))):
        for rr in range(4):
            h, oh = snare_hit(folder, names[v], rr, up_, -5.0)
            h = cut(h, 0.45, 0.2)
            if v and rim:
                k, _ = snare_hit(*rim, rr, up_, -7.0)
                h = add(h, (cut(k, 0.35, 0.2), -7 if v == 1 else -2))
            h = transient(h, (2, 4, 5)[v], -1)
            low = body(rng, 198.0, ((0.45, 0.008), (1.0, 0.002)), 0.006, 0.050, 0.25, 0.0004, 0.006)
            z = rattle(rng, (0.05, 0.07, 0.085)[v], length=0.38)
            air = gate(crush(mono(oh), 1.3, 0.12, 180), (0.07, 0.11, 0.14)[v], 0.035)[:secs(0.5)]
            y = add((norm(h), 0), (norm(low), (-10, -8, -7)[v]), (z, (-19, -15, -13)[v]), (norm(air), (-15, -9, -6)[v]))
            y = sat(y / np.max(np.abs(y)), (1.3, 2.0, 2.6)[v], 0.08, 'tube')
            w = norm(conv(hp(np.pad(y, (0, secs(0.25))), 220), room))
            y = add(y, (gate(w, 0.16, 0.05), (wet - 5, wet - 1, wet)[v]))
            y = tone(y, [np.array(tone_hi) - np.array(d) for d in ((0, 0, 0, 0, 3, 5, 6, 8, 9), (0, 0, 0, 0, 1, 1.5, 2, 2, 2.5), (0,) * 9)][v])
            y = transient(y, crack, 0)
            y = limit(norm(y, 4.0), 0.0, 0.03)
            out.append((level(cut(trim(y), length, length * 0.4)), vel, rr))
    return out


def rb_snare(rng):
    """The backbeat: stick and rim together, in a room that is pressed and cut."""
    room = mono(room_ir(rng_for('rock', 'snareroom'), (9, 7, 4), 0.55, 0.55, early=1.0, late=0.9))
    return rock_snare(rng, 'snare_14/center', ('sn_center_vl6', 'sn_center_vl8', 'sn_center_vl10'), ('snare_14/rimshot', 'sn_rims_vl6'), 0.5,
                      (-36, -15, 0, -2, -4, -6, -7.5, -7, -13), room, -10, 0.5, 4)


def rb_snare2(rng):
    """The deeper one, more chest and more room."""
    room = mono(room_ir(rng_for('rock', 'snare2room'), (12, 9, 5), 0.8, 0.5, early=0.9, late=1.0))
    return rock_snare(rng, 'snare_14/center', ('sn_center_vl6', 'sn_center_vl8', 'sn_center_vl10'), ('snare_14/rimshot', 'sn_rims_vl4'), -2.0,
                      (-34, -12, 0, -2, -5, -8, -9.5, -10, -17), room, -8, 0.6, 3)


# name = maker, bus, mode, release, loudness at full velocity in the mix, window for it, lowest and highest good note
BAND = dict(
    gtrMute=(mutes('steel'), 'harmony', 'hold', 0.035, -21.5, 0.1, 36, 64),
    gtrChord=(chords('steel'), 'harmony', 'hold', 0.045, -21.5, 0.4, 36, 63),
    gtrNote=(notes_open('steel'), 'harmony', 'hold', 0.045, -21.5, 0.3, 36, 76),
    leadA=(rb_leadA, 'lead', 'hold', 0.10, -18.5, 0.4, 50, 86),
    leadB=(rb_leadB, 'lead', 'hold', 0.12, -20.5, 0.4, 45, 82),
    arp=(rb_arp, 'harmony', 'hold', 0.25, -23.0, 0.3, 45, 79),
    strings=(rb_strings, 'harmony', 'loop', 0.40, -26.0, 0.4, 53, 86),
    scrape=(rb_scrape, 'harmony', 'oneshot', 0.10, -25.0, 0.3, None, None),
    bassSus=(rb_bassSus, 'bass', 'hold', 0.07, -18.0, 0.3, 25, 50),
    bassPluck=(rb_bassPluck, 'bass', 'hold', 0.05, -17.0, 0.25, 25, 50),
    bassGrit=(rb_bassGrit, 'bass', 'hold', 0.05, -17.0, 0.25, 25, 50),
)
RUST = dict(
    gtrMute=(mutes('rust'), 'harmony', 'hold', 0.035, -21.5, 0.1, 36, 64),
    gtrChord=(chords('rust', 16.0), 'harmony', 'hold', 0.045, -21.5, 0.4, 36, 63),
    gtrNote=(notes_open('rust'), 'harmony', 'hold', 0.045, -21.5, 0.3, 36, 76),
)
# name = maker, loudness, choke group (as in kit_drums)
DRUMS = dict(kick=(rb_kick, -11.5, 0), kick2=(rb_kick2, -11.0, 0), snare=(rb_snare, -11.5, 0), snare2=(rb_snare2, -11.0, 0))
