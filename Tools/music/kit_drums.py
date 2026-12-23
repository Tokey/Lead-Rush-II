"""Drums of the two palettes: recorded hits (CC0) with a synthetic body under them, shaped, driven and glued.

Every function returns the list of its samples: (sound, velocity range, round robin). Levels inside an instrument are equal in loudness
(the mixer makes the velocity), softer layers are darker and rounder instead of quieter.
"""
import os

import numpy as np

from kit_dsp import *
from kit_file import Inst, load, rng_for, SAMPLES
import kit_measure as M

BR = 'bigrusty/Samples/'
FS = 'frankensnare/Samples/'
MEM = 'vcsl/Membranophones/Struck Membranophones/'
IDI = 'vcsl/Idiophones/Struck Idiophones/'


# ---------------------------------------------------------------- tools
def start_of(x, thr=-26.0):
    """First sample that reaches thr dB of the peak."""
    a = np.abs(mono(x))
    return int(np.argmax(a > a.max() * db(thr)))


def trim(x, pre=0.0005, thr=-30.0):
    """Cuts everything before the hit, with a fade of a third of a millisecond."""
    i = max(0, start_of(x, thr) - secs(pre))
    return fade_in(x[..., i:], 0.0003)


def at0(x, thr=-26.0):
    return x[..., start_of(x, thr):]


def add(*parts):
    """Sums sounds of different length, mono or stereo: (sound, gain in dB, delay in s)."""
    ps = [p if isinstance(p, tuple) else (p,) for p in parts]
    ps = [(np.asarray(p[0], float), p[1] if len(p) > 1 else 0.0, secs(p[2]) if len(p) > 2 else 0) for p in ps]
    st = any(p[0].ndim == 2 for p in ps)
    n = max(p[0].shape[-1] + p[2] for p in ps)
    y = np.zeros((2, n)) if st else np.zeros(n)
    for x, g, d in ps:
        y[..., d:d + x.shape[-1]] += x * db(g)
    return y


def norm(x, peak=0.0):
    return x * db(peak) / (np.max(np.abs(x)) + 1e-12)


def level(x, lufs=-14.0, win=0.1):
    """Same loudness for every round robin (loudest 100 ms)."""
    return x * db(lufs - M.loud(x, win=win))


def cut(x, length, fade=None):
    n = secs(length)
    y = x[..., :n]
    if y.shape[-1] < n:
        pad = [(0, 0)] * (y.ndim - 1) + [(0, n - y.shape[-1])]
        y = np.pad(y, pad)
    return fade_out(y, fade if fade is not None else length * 0.35)


def body(rng, f0, sweep=((1.6, 0.022), (4.0, 0.004)), hold=0.02, tau=0.08, length=0.5, attack=0.0007, wob=0.01, drive=0.0, h2=0.0):
    """Falling sine under a drum: f0 is where it ends, sweep = (how far above, how fast)."""
    n = secs(length)
    t = times(n)
    j = 1 + wob * rng.normal()
    f = f0 * j * (1 + sum(a * np.exp(-t / s) for a, s in sweep))
    e = np.where(t < hold, 1.0, np.exp(-(t - hold) / (tau * (1 + 3 * wob * rng.normal()))))
    y = sine(f, n) * e
    if h2:
        y = y + h2 * sine(2 * f, n) * e ** 1.5
    y *= 1 - np.exp(-t / attack)
    if drive:
        y = sat(y, drive, 0.12, level=False)
    return dcblock(y, 15)


def crush(x, amount=1.0, rel=0.09, lo=120, hi=9000, drive=3.0):
    """Room microphone the way it is used on hard records: pressed flat, bent, no bottom."""
    y = bp(x, lo, hi, 2)
    y = compress(y / (np.max(np.abs(y)) + 1e-9), -32, 12, 0.0004, rel, 6, 18)
    return sat(y, drive * amount, 0.08, 'tube')


def gate(x, hold, rel, sr=SR):
    t = times(x.shape[-1], sr)
    return x * np.where(t < hold, 1.0, np.exp(-(t - hold) / rel))


def mics(folder, name, rr, which, up_=0.0, thr=-26.0):
    """The microphones of one hit, each cut to its first sound (the far ones come a few ms later: aligned they add up to one attack)."""
    out = []
    for m in which:
        x = load(f'{BR if not folder.startswith(FS) else ""}{folder}/{m}/{name}_rr{rr + 1}.flac')
        x = at0(x, thr)
        out.append(repitch(x, up_) if up_ else x)
    return out


def polar(a, b, n=secs(0.02)):
    """b with the sign that adds to a at the bottom."""
    k = min(n, len(a), len(b))
    return b if np.sum(lp(a[:k], 400) * lp(b[:k], 400)) >= 0 else -b


CENTRES = [35, 85, 177, 354, 707, 1414, 2828, 5657, 11314]


def tone(x, target, most=9.0, times_=2, floor=-70.0, keep=0):
    """Turns the tone of a hit towards a target: energy in the nine octave bands (20 Hz .. 16 kHz) in dB, only the shape counts.
    Smooth minimum phase filter, at most `most` dB up and 2 * most down. keep: the lowest bands that stay as they are."""
    target = np.array(target, float)
    for _ in range(times_):
        b = np.array(M.bands(np.concatenate([np.atleast_2d(x), np.zeros((np.atleast_2d(x).shape[0], 2048))], 1)))
        w = 10 ** (target / 10)
        if keep:
            w[keep:] = 0
        d = target - b
        d = d - np.sum(d * w) / np.sum(w)
        d[:keep] = 0
        d = np.where(b - b.max() < floor, np.minimum(d, 0), d)
        d = np.clip(d, -2 * most, most)
        x = curve_eq(x, [15] + CENTRES + [19000], [d[0]] + list(d) + [d[-1]], 4096)
    return x


# ---------------------------------------------------------------- night drive: a live kit, close and hard, with an electric floor
def nd_kick(rng):
    out = []
    room = mono(room_ir(rng_for('nd', 'kickroom'), (5.5, 4.5, 2.8), 0.22, 0.5, early=1.0, late=0.5))
    for v, vl, vel in ((0, 9, (0, 0.55)), (1, 14, (0.55, 1))):
        for rr in range(4):
            c, sn, oh = mics('kick_24/kick', f'k_vl{vl}', rr, ('kick', 'sn', 'oh'))
            oh = mono(oh)
            low = body(rng, 52.0, ((1.35, 0.024), (4.5, 0.0035)), 0.010, 0.056 if v else 0.052, 0.40, 0.0006, 0.008, 1.8 if v else 1.3)
            real = norm(hp(cut(c, 0.32), 62, 2))
            click = norm(gate(bp(oh, 1300, 8500, 2), 0.004, 0.006)[:secs(0.05)])      # felt on the skin
            skin = norm(gate(bp(sn, 300, 2500, 1), 0.006, 0.012)[:secs(0.08)])
            air = gate(crush(oh, 0.9), 0.05, 0.022)[:secs(0.25)]
            y = add((norm(low), 0.0), (polar(low, real), -3.5 if v else -5), (click, -8 if v else -16), (skin, -9 if v else -14), (norm(air), -14 if v else -20))
            y = sat(y / np.max(np.abs(y)), 2.0 if v else 1.5, 0.06, 'tube')
            y = add(y, (norm(conv(hp(np.pad(y, (0, secs(0.1))), 180), room)), -23))
            y = tone(y, [0, -1, -9, -16, -20, -23, -26, -32, -46] if v else [0, -1, -10, -18, -25, -31, -37, -47, -62], keep=2)
            y = limit(norm(y, 2.5), 0.0, 0.03)
            out.append((level(cut(trim(y), 0.42, 0.2)), vel, rr))
    return out


def nd_kick2(rng):
    """The dirty one: open drum, longer floor, the room pressed until it breathes."""
    out = []
    room = mono(room_ir(rng_for('nd', 'kick2room'), (9, 7, 4), 0.5, 0.45, early=0.9, late=1.0))
    for v, vl, vel in ((0, 4, (0, 0.55)), (1, 6, (0.55, 1))):
        for rr in range(4):
            c, sn, oh = mics('kick_24_nodamp/kick', f'k_nodamp_vl{vl}', rr, ('kick', 'sn', 'oh'))
            oh = mono(oh)
            low = body(rng, 46.5, ((1.6, 0.030), (5.0, 0.004)), 0.016, 0.092, 0.75, 0.0006, 0.008, 1.9 if v else 1.5)
            real = norm(hp(cut(c, 0.6), 60, 2))
            click = norm(gate(bp(oh, 1200, 7000, 2), 0.005, 0.008)[:secs(0.06)])
            air = gate(crush(oh, 1.3, 0.12), 0.11, 0.05)[:secs(0.5)]
            y = add((norm(low), 0.0), (polar(low, real), -4), (click, -9 if v else -16), (norm(air), -7 if v else -13))
            y = sat(y / np.max(np.abs(y)), 3.0 if v else 2.0, 0.1, 'tube')
            y = add(y, (norm(conv(hp(np.pad(y, (0, secs(0.2))), 160), room)), -17))
            y = tone(y, [0, -3, -8, -13, -17, -20, -23, -31, -46] if v else [0, -3, -10, -16, -22, -27, -33, -43, -60], keep=2)
            y = limit(norm(y, 3.0), 0.0, 0.04)
            out.append((level(cut(trim(y), 0.75, 0.35)), vel, rr))
    return out


def snare_hit(folder, name, rr, up_=0.0, btm=-3.0, oh=None):
    """Top and bottom microphone together (the lower one with the sign that adds), and the pair above, crushed or not."""
    t, b, o = mics(folder, name, rr, ('top', 'btm', 'oh'), up_)
    b = polar(t, b)
    return add((t / np.max(np.abs(t)), 0.0), (b / np.max(np.abs(b)), btm)), o


def rattle(rng, tau=0.07, lo=1800, hi=11000, length=0.4, gate_at=None):
    """Snare wires: noise in two bands, the top one dies first."""
    n = secs(length)
    a = bp(noise(n, rng), lo, 5000, 2) * fall(n, tau) + 0.7 * bp(noise(n, rng), 4500, hi, 2) * fall(n, tau * 0.62)
    a *= 1 - fall(n, 0.0009)
    if gate_at:
        a = gate(a, gate_at, 0.012)
    return norm(a)


def nd_snare(rng):
    out = []
    room = mono(room_ir(rng_for('nd', 'snareroom'), (6, 5, 3), 0.32, 0.5, early=1.0, late=0.7))
    for v, (folder, vl, vel) in enumerate((('snare_14/center', 'sn_center_vl6', (0, 0.4)), ('snare_14/center', 'sn_center_vl8', (0.4, 0.75)), ('snare_14/center', 'sn_center_vl10', (0.75, 1)))):
        for rr in range(4):
            h, oh = snare_hit(folder, vl, rr, 3.0, -4.0)
            h = cut(h, 0.4, 0.2)
            if v == 2:
                r, _ = snare_hit('snare_14/rimshot', 'sn_rims_vl6', rr, 1.5, -6.0)
                h = add(h, (cut(r, 0.3, 0.2), -5))
            h = transient(eq(h, ('peak', 420, -4.0, 1.2)), 4 if v else 2, -3)
            low = body(rng, 186.0, ((0.55, 0.008), (1.2, 0.002)), 0.006, 0.042, 0.25, 0.0004, 0.006)
            two = body(rng, 296.0, ((0.35, 0.006),), 0.004, 0.026, 0.2, 0.0004, 0.006)
            z = rattle(rng, (0.045, 0.062, 0.075)[v], length=0.35)
            air = gate(crush(mono(oh), 1.0, 0.1, 180), (0.05, 0.075, 0.095)[v], 0.022)[:secs(0.35)]
            y = add((norm(h), 0), (norm(low), (-8, -6, -5)[v]), (norm(two), -13), (z, (-16, -12, -10)[v]), (norm(air), (-18, -12, -9)[v]))
            y = sat(y / np.max(np.abs(y)), (1.3, 1.9, 2.5)[v], 0.08, 'tube')
            y = add(y, (norm(conv(hp(np.pad(y, (0, secs(0.12))), 250), room)), (-21, -18, -16)[v]))
            y = tone(y, [(-40, -17, 0, -3, -8, -11, -12, -14, -22), (-38, -15, 0, -3, -6, -7, -8, -8, -15), (-36, -14, 0, -3, -5, -6, -6, -6, -13)][v])
            y = transient(y, (2, 3, 4)[v], (-2, -3, -4)[v])
            y = limit(norm(y, 4.0), 0.0, 0.03)
            out.append((level(cut(trim(y), 0.42, 0.16)), vel, rr))
    return out


def nd_snare2(rng):
    """For the big moments: a long, deep drum, hands, a hall that is shut after a quarter of a second."""
    out = []
    hall = room_ir(rng_for('nd', 'snare2hall'), (13, 9, 5.5), 1.5, 0.6, early=0.8, late=1.0, predelay=0.006)
    for v, (vl, vel) in enumerate((('sn_vl4', (0, 0.6)), ('sn_vl6', (0.6, 1)))):
        for rr in range(4):
            h, oh = snare_hit(FS + '14t_basic', vl, rr, 1.0, -3.0)
            g, _ = snare_hit('snare_14/center', 'sn_center_vl10' if v else 'sn_center_vl8', (rr + 2) % 4, 2.0, -4.0)
            cl = trim(mono(load(f'{FS}xtra_claps/clap_stack_rr{rr + 1}.flac')))
            low = body(rng, 158.0, ((0.6, 0.010), (1.2, 0.002)), 0.010, 0.07, 0.4, 0.0004, 0.006)
            h = transient(cut(h, 0.55, 0.3), 3, -2)
            y = add((norm(h), 0), (norm(cut(g, 0.35)), -5), (norm(low), -6), (norm(cut(cl, 0.3)), -11 if v else -17, 0.002), (rattle(rng, 0.09, 1500, 9000), -11 if v else -15),
                    (norm(gate(crush(mono(oh), 1.2, 0.12, 150), 0.13, 0.03)[:secs(0.45)]), -9 if v else -14))
            y = sat(y / np.max(np.abs(y)), 2.8 if v else 1.9, 0.1, 'tube')
            w = conv(hp(lp(np.pad(y, (0, secs(0.7))), 6500, 1), 220), hall)
            w = gate(compress(w / np.max(np.abs(w)), -20, 5, 0.002, 0.15, 6, 6), 0.27 if v else 0.2, 0.045)
            y = add(np.stack([y, y]), (w / np.max(np.abs(w)), -9 if v else -12))
            y = tone(y, (-34, -9, 0, -2, -5, -7, -8, -9, -17) if v else (-34, -9, 0, -3, -7, -10, -12, -14, -24))
            y = limit(norm(y, 4.0), 0.0, 0.05)
            out.append((level(cut(trim(y), 0.95, 0.4)), vel, rr))
    return out


def clap_mix(rng, rr, spread=0.011, lpf=9000):
    """Several people, never quite together: the late ones first in soft, then the hit."""
    a = trim(mono(load(f'{FS}xtra_claps/clap_stack_rr{rr % 5 + 1}.flac')))
    b = trim(mono(load(f'{IDI}Claps/Clap_rr{rr % 6 + 1}.wav')))
    c = trim(mono(load(f'{FS}xtra_claps/clap_person{rr % 3 + 1}_rr{rr % 3 + 1}.flac')))
    d = trim(mono(load(f'{IDI}Claps/Clap_rr{(rr + 3) % 6 + 1}.wav')))
    t = np.sort(rng.uniform(0, spread, 2))
    y = add((norm(cut(c, 0.12)), -9, 0.0), (norm(cut(d, 0.15)), -7, float(t[0])), (norm(cut(a, 0.4)), 0, spread + 0.001), (norm(cut(b, 0.35)), -3, spread + 0.002 + float(t[1]) * 0.3))
    return lp(hp(y, 420, 2), lpf, 1)


def nd_clap(rng):
    out = []
    room = mono(room_ir(rng_for('nd', 'claproom'), (7, 6, 3.2), 0.4, 0.45, early=1.0, late=0.8))
    for v, vel in enumerate(((0, 0.55), (0.55, 1))):
        for rr in range(4):
            y = clap_mix(rng, rr + 2 * v, 0.010 + 0.003 * rng.random())
            y = sat(norm(y), 1.6 + 1.2 * v, 0.05, 'tube')
            y = add(y, (rattle(rng, 0.05, 900, 5000), -15, 0.011), (norm(conv(np.pad(y, (0, secs(0.2))), room)), -11))
            y = tone(y, (-60, -48, -26, -12, -4, 0, -2, -6, -15) if v else (-60, -48, -24, -9, -2, 0, -4, -11, -22))
            y = limit(norm(y, 3), 0, 0.03)
            out.append((level(cut(trim(y), 0.45, 0.2)), vel, rr))
    return out


def tom_hit(size, vl, rr, up_, tau_gate, art='center', tag=''):
    c, o, sn = mics(f'tom_{size}/{art}', f't{size}_{tag}vl{vl}', rr, ('cl', 'oh', 'sn'), up_)
    return c, mono(o), sn


def toms(rng, size, up_, f0, vls, length, target, soft, drive=2.0, art='center', tag='', hall=None, wet=-18, st=False):
    out = []
    for v, vel in enumerate(((0, 0.55), (0.55, 1))):
        for rr in range(4):
            c, oh, sn = tom_hit(size, vls[v], rr, up_, None, art, tag)
            c = norm(cut(c, length, length * 0.5))
            # more floor out of the drum itself (an added sine would beat against its falling pitch)
            low = sat(norm(lp0(c, f0 * 1.5, 2)), 2.2, 0.0)
            air = gate(crush(oh, 1.0, 0.12, 200), 0.09, 0.04)[:secs(length)]
            y = add((c, 0), (norm(low), -6), (norm(gate(bp(oh, 1500, 8000), 0.004, 0.01)[:secs(0.08)]), -11 if v else -18), (norm(air), -12 if v else -17))
            y = sat(y / np.max(np.abs(y)), drive if v else drive * 0.75, 0.08, 'tube')
            y = tone(y, target if v else soft)
            if hall is not None:
                w = conv(hp(np.pad(y, (0, secs(0.4))), 110), hall if st else mono(hall))
                y = add(np.stack([y, y]) if st else y, (w / np.max(np.abs(w)), wet))
            y = transient(y, 2, 0)
            y = limit(norm(y, 3.0), 0.0, 0.04)
            out.append((level(cut(trim(y), length, length * 0.5)), vel, rr))
    return out


def nd_tomL(rng):
    r = room_ir(rng_for('nd', 'tomroom'), (7, 6, 3.2), 0.5, 0.45)
    return toms(rng, 18, 1.0, 68, (6, 8), 0.95, (-4, 0, -4, -11, -16, -19, -21, -27, -42), (-4, 0, -5, -14, -21, -26, -30, -38, -56), hall=r, wet=-17)


def nd_tomM(rng):
    r = room_ir(rng_for('nd', 'tomroom'), (7, 6, 3.2), 0.5, 0.45)
    return toms(rng, 15, 1.0, 98, (5, 7), 0.8, (-18, 0, -3, -9, -14, -17, -19, -25, -40), (-18, 0, -4, -12, -19, -24, -28, -36, -54), hall=r, wet=-17)


def nd_tomH(rng):
    r = room_ir(rng_for('nd', 'tomroom'), (7, 6, 3.2), 0.5, 0.45)
    return toms(rng, 14, 5.0, 132, (4, 6), 0.65, (-30, -7, 0, -6, -11, -14, -16, -22, -37), (-30, -7, 0, -8, -16, -21, -25, -33, -50), hall=r, wet=-17)


def nd_bigdrum(rng):
    """One heavy electric drum: the 22 inch floor tom, a sine floor, a hall that is shut."""
    out = []
    hall = room_ir(rng_for('nd', 'bighall'), (18, 12, 7), 1.9, 0.4, early=0.8, late=1.0, predelay=0.008)
    for v, (vl, vel) in enumerate(((5, (0, 0.6)), (7, (0.6, 1)))):
        for rr in range(4):
            c, oh, sn = tom_hit(22, vl, rr, 0.0, None)
            k, _, ko = mics('kick_24_nodamp/kick', 'k_nodamp_vl6', rr, ('kick', 'sn', 'oh'))
            low = lp(body(rng, 45.0, ((0.9, 0.035), (3.0, 0.005)), 0.03, 0.26, 1.7, 0.0008, 0.006, 2.0), 85, 2)
            c = norm(hp(cut(c, 1.6, 1.0), 72, 4))      # the sine carries the floor, the drum everything above it
            air = gate(crush(oh, 1.2, 0.15, 120), 0.16, 0.06)[:secs(0.9)]
            y = add((norm(low), 0), (polar(low, c), -4), (norm(hp(cut(k, 0.4), 80)), -10), (norm(air), -9 if v else -14), (norm(gate(bp(mono(ko), 1500, 7000), 0.004, 0.01)[:secs(0.08)]), -14 if v else -20))
            y = sat(y / np.max(np.abs(y)), 2.6 if v else 1.8, 0.1, 'tube')
            w = conv(hp(np.pad(y, (0, secs(0.5))), 130, 3), hall)
            w = gate(w, 0.75, 0.16)
            y = add(np.stack([y, y]), (w / np.max(np.abs(w)), -11 if v else -13))
            y = tone(y, (0, -1, -6, -11, -16, -20, -24, -32, -47) if v else (0, -1, -7, -14, -21, -26, -32, -42, -58))
            y = limit(norm(y, 3.0), 0.0, 0.06)
            out.append((level(cut(trim(y), 1.7, 0.9)), vel, rr))
    return out


def metal_ring(rng, base, ratios, taus, length, bright=0.7):
    """Struck steel by its modes: each pair of partials a little apart, so that it beats like a real plate."""
    n = secs(length)
    y = np.zeros(n)
    for k, (r, t) in enumerate(zip(ratios, taus)):
        f = base * r * (1 + 0.002 * rng.normal())
        a = bright ** k * (0.7 + 0.6 * rng.random())
        y += a * (sine(f, n, rng.random()) + 0.6 * sine(f * (1 + rng.uniform(0.0008, 0.004)), n, rng.random())) * fall(n, t * rng.uniform(0.85, 1.15))
    return y * (1 - fall(n, 0.0003))


def metals(rng, layers, length, target, up_=(0.0, 0.0, 0.0, 0.0, 0.0), drive=1.8, room=None, wet=-14, n=5, gate_at=None, atk=0.0):
    """layers: (files, gain, repitch); every round robin takes the next file of each layer and a slightly different size of the piece."""
    out = []
    for rr in range(n):
        parts = []
        for files, g, p in layers:
            x = files(rng, rr) if callable(files) else trim(mono(load(files[rr % len(files)])))
            x = repitch(x, p + up_[rr % len(up_)])
            parts.append((norm(cut(x, min(length, len(x) / SR), min(length, len(x) / SR) * 0.6)), g))
        y = add(*parts)
        y = sat(norm(y), drive, 0.06, 'tube')
        if atk:
            y = transient(y, atk, 0)
        if gate_at:
            y = gate(y, *gate_at)
        if room is not None:
            w = conv(np.pad(y, (0, secs(0.5))), room)
            y = add(np.stack([y, y]) if room.ndim == 2 else y, (w / np.max(np.abs(w)), wet))
        y = tone(y, target, 7)
        y = limit(norm(y, 2.0), 0.0, 0.03)
        out.append((level(cut(trim(y), length, length * 0.6)), (0.0, 1.0), rr))
    return out


def anvil(hits, v=3):
    return [f'{IDI}Anvil/Anvil_Hit{h}_v{v}_rr1_Mid.wav' for h in hits]


def nd_metalA(rng):
    """Short steel: an anvil struck and shut off."""
    r = mono(room_ir(rng_for('nd', 'metalroom'), (7, 5, 3), 0.35, 0.6))
    br = [f'{IDI}Brake Drum/BrakeDrum{a}.wav' for a in ('2_Hammer1_v2_rr1_Mid', '2_Hammer3_v3_rr1_Mid', '1_Hammer_v3_rr1_Mid', '2_Hammer3_v2_rr1_Mid')]
    return metals(rng, [(anvil((1, 2, 3)), 0, -3.0), (br, -4, -2.0)], 0.7, (-60, -50, -28, -12, -4, 0, -3, -8, -17), (0, -0.7, 0.6, 0.3, -0.4), 2.2, r, -13, gate_at=(0.16, 0.09), atk=3)


def nd_metalB(rng):
    """Lower and dirtier: brake drum and a pipe, bent hard."""
    r = mono(room_ir(rng_for('nd', 'metalroom2'), (10, 7, 4), 0.6, 0.5))
    br = [f'{IDI}Brake Drum/BrakeDrum{a}.wav' for a in ('1_Hammer_v3_rr1_Mid', '1_Hammer_v2_rr1_Mid', '2_Susp_v2_rr1_Mid', '1_Susp_v3_rr1_Mid')]
    pipe = lambda q, rr: metal_ring(q, 176, (1, 2.76, 5.40, 8.93, 13.3, 18.6), (0.35, 0.28, 0.2, 0.13, 0.09, 0.06), 1.2)
    return metals(rng, [(br, 0, -7.0), (pipe, -7, 0.0)], 1.0, (-50, -36, -10, -3, 0, -3, -8, -16, -28), (0, -0.6, 0.5, 0.9, -0.3), 3.0, r, -12, gate_at=(0.3, 0.16), atk=2)


# ---------------------------------------------------------------- cymbals and small things
def hats(rng, sets, length, target, soft, fade=None, close=0.0, over=-6.0, up_=0.0, room=None, drive=1.3, die=None):
    """sets: (folder, name, velocity range) from soft to hard; tone goes from soft to target with the velocity."""
    out = []
    for v, (folder, name, vel) in enumerate(sets):
        mix = v / max(1, len(sets) - 1)
        for rr in range(4):
            c, o = mics(folder, name, rr, ('cl', 'oh'), up_, -30)
            y = add((c / np.max(np.abs(c)), close), (mono(o) / np.max(np.abs(o)), over))
            y = hp(cut(y, length, fade or length * 0.6), 260, 3)
            y = sat(norm(y), drive, 0.05, 'tube')
            if die:
                y = gate(y, die[0], die[1] * (0.75 + 0.35 * mix) * (1 + 0.08 * rng.normal()))
            if room is not None:
                y = add(y, (norm(conv(np.pad(y, (0, secs(0.1))), room)), -20))
            y = tone(y, np.array(soft) * (1 - mix) + np.array(target) * mix, 8)
            y = limit(norm(y, 1.5), 0.0, 0.02)
            out.append((level(cut(trim(y, thr=-34), length, fade or length * 0.6), win=0.05), vel, rr))
    return out


def nd_hatC(rng):
    return hats(rng, [('hihat_14/tc', 'ht_tc_vl4', (0, 0.35)), ('hihat_14/tc', 'ht_tc_vl6', (0.35, 0.7)), ('hihat_14/tc', 'ht_tc_vl8', (0.7, 1))], 0.16,
                (-60, -55, -45, -32, -22, -14, -6, 0, -2), (-60, -55, -42, -28, -18, -11, -5, 0, -5), 0.09, up_=0.6)


def nd_hatO(rng):
    return hats(rng, [('hihat_14/ho', 'ht_ho_vl2', (0, 0.5)), ('hihat_14/open', 'ht_open_vl6', (0.5, 1))], 0.62,
                (-60, -55, -45, -30, -19, -11, -5, 0, -3), (-60, -55, -45, -28, -17, -10, -4, 0, -6), 0.42, up_=0.6)


def nd_ride(rng):
    out = []
    for v, (vl, vel) in enumerate(((3, (0, 0.5)), (9, (0.5, 1)))):
        for rr in range(3):
            c, o = mics('ride_22/rd', f'rd_vl{vl}', rr, ('cl', 'oh'), 0.0, -30)
            b = mics('ride_22/bl', 'rd_bl_vl4', rr, ('cl',), 0.0, -30)[0]
            y = add((c / np.max(np.abs(c)), 0), (mono(o) / np.max(np.abs(o)), -4), (norm(cut(b, 1.0)), -15))
            y = hp(cut(y, 1.5, 1.1), 240, 3)
            y = sat(norm(y), 1.4, 0.05, 'tube')
            y = transient(y, 4, -1)
            y = tone(y, (-60, -52, -34, -21, -13, -9, -4, 0, -3) if v else (-60, -52, -34, -19, -11, -7, -3, 0, -6), 8)
            y = limit(norm(y, 1.5), 0.0, 0.04)
            out.append((level(cut(trim(y, thr=-34), 1.5, 1.1), win=0.05), vel, rr))
    return out


def crashes(rng, picks, length, target, up_=0.0, room=None, wet=-16):
    """Overhead pair, wide; picks: list of (folder, name, round robin)."""
    out = []
    for rr, (folder, name, k) in enumerate(picks):
        x = load(f'{BR}{folder}/oh/{name}_rr{k + 1}.flac', mono=False)
        x = trim(x, thr=-34)
        if up_:
            x = repitch(x, up_)
        y = cut(x, length, length * 0.75)
        y = hp(y, 180, 2)
        y = compress(y / np.max(np.abs(y)), -14, 2.0, 0.004, 0.25, 6, 3)
        y = sat(norm(y), 1.5, 0.05, 'tube')
        if room is not None:
            w = conv(y, room)
            y = add(y, (w / np.max(np.abs(w)), wet))
        y = width(tone(y, target, 8), 1.0, 300)
        y = limit(norm(y, 1.5), 0.0, 0.05)
        out.append((level(cut(y, length, length * 0.75), win=0.2), (0.0, 1.0), rr))
    return out


def nd_crash(rng):
    return crashes(rng, [('crash_17/cr', 'cr_vl5', 0), ('crash_sizzle_17/cr', 'crs_vl6', 1), ('crash_17/cr', 'cr_vl5', 2)], 2.6, (-60, -50, -28, -14, -8, -5, -2, 0, -4))


def nd_shaker(rng):
    """Eight strokes, forth and back, close and dark."""
    names = []
    for k in ('Down', 'Up'):
        names += [f'{IDI}Shaker, Small/Mid_ShakerLowFaster_{k}_rr1.wav', f'{IDI}Shaker, Small/Mid_ShakerDouble_{k}_rr1.wav', f'{IDI}Shaker, Small/Mid_ShakerLowFaster_{k}_rr2.wav', f'{IDI}Shaker, Small/Mid_ShakerDouble_{k}_rr2.wav']
    order = [0, 4, 1, 5, 2, 6, 3, 7]
    out = []
    for rr, i in enumerate(order):
        x = mono(load(names[i]))
        e = follow(x, 0.002, 0.03)
        p = int(np.argmax(e))
        a = max(0, p - secs(0.010))                 # a shaker swells into its stroke: 10 ms of it stay, so that it sits on the grid
        x = fade_in(x[a:], 0.006)
        y = hp(cut(x, 0.15, 0.07), 900, 2)
        y = sat(norm(y), 1.5, 0.05, 'tube')
        y = tone(y, (-60, -60, -55, -40, -24, -12, -4, 0, -4), 8)
        out.append((level(cut(norm(y), 0.15, 0.07), win=0.05), (0.0, 1.0), rr))
    return out


def nd_perc1(rng):
    """Dry click with weight: side stick of the snare, drum sticks, bent."""
    out = []
    r = mono(room_ir(rng_for('nd', 'percroom'), (4, 3.5, 2.6), 0.2, 0.5, early=1.0, late=0.5))
    for v, vel in enumerate(((0, 0.55), (0.55, 1))):
        for rr in range(4):
            t, o = mics('snare_14/sidestick', f'sn_ss_vl{(2, 4)[v]}', rr, ('top', 'oh'), 2.0)
            low = body(rng, 212.0, ((0.5, 0.006),), 0.004, 0.022, 0.2, 0.0004, 0.008)
            y = add((norm(cut(t, 0.25)), 0), (norm(low), -7), (norm(cut(mono(o), 0.2)), -12))
            y = sat(norm(y), 1.6 + 1.2 * v, 0.1, 'tube')
            y = add(y, (norm(conv(np.pad(y, (0, secs(0.1))), r)), -14))
            y = transient(y, 3, -3)
            y = tone(y, (-55, -30, -4, -5, -3, 0, -4, -11, -21) if v else (-55, -30, -2, -3, -1, 0, -7, -17, -30))
            y = limit(norm(y, 2), 0, 0.02)
            out.append((level(cut(trim(y), 0.24, 0.12), win=0.05), vel, rr))
    return out


def nd_perc2(rng):
    """Low skin, damped: a frame drum with the hand on it."""
    out = []
    r = mono(room_ir(rng_for('nd', 'percroom'), (4, 3.5, 2.6), 0.2, 0.5, early=1.0, late=0.5))
    for v, vel in enumerate(((0, 0.55), (0.55, 1))):
        for rr in range(4):
            a = trim(mono(load(f'{MEM}Frame Drum/HDrumL_HitMuted_v{2 + v}_rr{rr % 2 + 1}_Sum.wav')))
            b = trim(mono(load(f'{MEM}Frame Drum/HDrumS_HitMuted_v{2 + v}_rr{(rr // 2 + rr) % 2 + 1}_Sum.wav')))
            y = add((norm(cut(repitch(a, 3.0 + 0.3 * (rr // 2)), 0.35)), 0), (norm(cut(repitch(b, 2.0 - 0.4 * (rr // 2)), 0.3)), -4, 0.0008))
            y = sat(norm(y), 1.8 + v, 0.1, 'tube')
            y = add(y, (norm(conv(np.pad(y, (0, secs(0.1))), r)), -15))
            y = tone(y, (-40, -8, 0, -6, -8, -9, -12, -18, -28) if v else (-40, -8, 0, -7, -11, -14, -19, -28, -40))
            y = limit(norm(y, 2), 0, 0.02)
            out.append((level(cut(trim(y), 0.32, 0.18)), vel, rr))
    return out


# ---------------------------------------------------------------- war machine: big skins, steel, a concrete hall
def wm_hall(name='hall', t60=1.5, bright=0.42):
    return room_ir(rng_for('wm', name), (24, 16, 9), t60, bright, early=1.0, late=1.0, predelay=0.010)


def wet_hit(y, hall, wet, extra, send=120, gate_=None):
    """Dry hit in the middle, the hall around it."""
    w = conv(hp(np.pad(y if y.ndim == 1 else y, [(0, 0)] * (y.ndim - 1) + [(0, secs(extra))]), send, 2), hall)
    if gate_:
        w = gate(w, *gate_)
    d = y if y.ndim == 2 else np.stack([y, y])
    return add(d, (w / np.max(np.abs(w)), wet))


def wm_kick(rng):
    out = []
    hall = mono(wm_hall('kick', 0.9, 0.35))
    for v, (vl, bv, vel) in enumerate(((4, 5, (0, 0.55)), (6, 7, (0.55, 1)))):
        for rr in range(4):
            c, sn, oh = mics('kick_24_nodamp/kick', f'k_nodamp_vl{vl}', rr, ('kick', 'sn', 'oh'))
            b = trim(mono(load(f'{MEM}Bass Drum 1/BDrumNew_hit_v{bv}_rr{rr % 2 + 1}_Sum.wav')))
            b = repitch(b, (-1.0, -1.0, 0.0, 0.0)[rr])
            oh = mono(oh)
            low = lp(body(rng, 43.5, ((1.1, 0.034), (4.0, 0.004)), 0.02, 0.115, 0.85, 0.0007, 0.007, 1.8), 120, 2)
            y = add((norm(low), 0), (polar(low, norm(hp(cut(b, 0.8, 0.5), 74, 3))), -4), (norm(hp(cut(c, 0.5), 80, 2)), -6),
                    (norm(gate(bp(oh, 900, 6000), 0.005, 0.01)[:secs(0.08)]), -11 if v else -18), (norm(gate(crush(oh, 1.0, 0.14, 140), 0.12, 0.05)[:secs(0.5)]), -13 if v else -18))
            y = sat(norm(y), 2.2 if v else 1.6, 0.1, 'tube')
            y = add(y, (norm(conv(hp(np.pad(y, (0, secs(0.3))), 140), hall)), -14))
            y = tone(y, (0, -1, -8, -14, -20, -25, -29, -37, -53) if v else (0, -1, -9, -17, -25, -31, -37, -47, -63), keep=2)
            y = limit(norm(y, 2.5), 0.0, 0.05)
            out.append((level(cut(trim(y), 0.85, 0.45)), vel, rr))
    return out


def wm_kick2(rng):
    """A step of the machine: floor tom with mallets, drum, a plate of steel under it."""
    out = []
    hall = mono(wm_hall('kick2', 1.2, 0.4))
    for v, vel in enumerate(((0, 0.55), (0.55, 1))):
        for rr in range(4):
            c, oh, sn = tom_hit(22, (5, 7)[v], rr, 0.0, None, 'mallet', 'm_')
            k, _, ko = mics('kick_24/kick', f'k_vl{(9, 14)[v]}', rr, ('kick', 'sn', 'oh'))
            a = trim(mono(load(f'{IDI}Brake Drum/BrakeDrum{("1_Hammer_v3", "2_Hammer1_v2", "1_Hammer_v2", "2_Hammer3_v3")[rr]}_rr1_Mid.wav')))
            low = lp(body(rng, 47.0, ((0.8, 0.03),), 0.02, 0.13, 0.9, 0.0008, 0.006, 1.8), 85, 2)
            y = add((norm(low), 0), (norm(hp(cut(c, 0.9, 0.6), 72, 4)), -3), (norm(hp(k, 80)[:secs(0.4)]), -7), (norm(cut(repitch(a, -9.0), 0.5, 0.35)), -15 if v else -22),
                    (norm(gate(crush(mono(ko), 1.1, 0.14, 150), 0.1, 0.05)[:secs(0.4)]), -12 if v else -18))
            y = sat(norm(y), 2.6 if v else 1.8, 0.1, 'tube')
            y = add(y, (norm(conv(hp(np.pad(y, (0, secs(0.3))), 140), hall)), -13))
            y = tone(y, (0, -1, -6, -11, -16, -20, -24, -32, -48) if v else (0, -1, -8, -15, -22, -27, -33, -43, -60))
            y = limit(norm(y, 2.5), 0.0, 0.05)
            out.append((level(cut(trim(y), 0.95, 0.5)), vel, rr))
    return out


def wm_snare(rng):
    """Field drum in the hall: deep, wires short."""
    out = []
    hall = wm_hall('snare', 1.1, 0.45)
    for v, (vl, cv, vel) in enumerate((('sn_vl6', 'sn_center_vl3', (0, 0.4)), ('sn_vl9', 'sn_center_vl8', (0.4, 0.75)), ('sn_vl11', 'sn_center_vl10', (0.75, 1)))):
        for rr in range(4):
            h, oh = snare_hit(FS + '16_basic', vl, rr, -1.0, -3.0)
            g, _ = snare_hit('snare_14/center', cv, rr, 0.0, -5.0)
            low = body(rng, 158.0, ((0.5, 0.009), (1.0, 0.002)), 0.008, 0.055, 0.35, 0.0004, 0.006)
            y = add((norm(cut(h, 0.45)), 0), (norm(cut(g, 0.45)), -3), (norm(low), -7), (norm(gate(crush(mono(oh), 0.9, 0.1, 160), 0.08, 0.025)[:secs(0.35)]), (-20, -15, -12)[v]))
            y = transient(eq(y, ('peak', 460, -3.5, 1.1)), 3, -3)
            y = sat(norm(y), (1.3, 1.8, 2.3)[v], 0.08, 'tube')
            y = wet_hit(y, hall, (-15, -14, -13)[v], 0.6, 200, (0.45, 0.13))
            y = tone(y, [(-32, -8, 0, -4, -10, -14, -16, -19, -28), (-32, -8, 0, -3, -7, -10, -11, -13, -21), (-30, -8, 0, -2, -6, -8, -8, -10, -18)][v])
            y = limit(norm(y, 3.0), 0.0, 0.04)
            out.append((level(cut(trim(y), 0.8, 0.45)), vel, rr))
    return out


def wm_snare2(rng):
    """Steel on skin: snare, brake drum, a whip, the room torn."""
    out = []
    hall = wm_hall('snare2', 1.6, 0.5)
    for v, vel in enumerate(((0, 0.6), (0.6, 1))):
        for rr in range(4):
            h, oh = snare_hit('snare_14/center', ('sn_center_vl8', 'sn_center_vl10')[v], rr, -2.0, -3.0)
            g, _ = snare_hit(FS + '14t_basic', ('sn_vl4', 'sn_vl6')[v], rr, 0.0, -4.0)
            a = trim(mono(load(f'{IDI}Brake Drum/BrakeDrum{("1_Hammer_v3", "2_Hammer1_v2", "2_Hammer3_v3", "1_Hammer_v2")[rr]}_rr1_Mid.wav')))
            w = trim(mono(load(f'{IDI}Slapstick/{SLAP[rr % len(SLAP)]}')))
            y = add((norm(cut(h, 0.4)), 0), (norm(cut(g, 0.45)), -4), (norm(cut(repitch(a, -5.0 + 0.5 * rr), 0.45, 0.3)), -9 if v else -13), (norm(cut(w, 0.25)), -9 if v else -15),
                    (norm(gate(crush(mono(oh), 1.3, 0.12, 140), 0.12, 0.03)[:secs(0.4)]), -8 if v else -13))
            y = sat(norm(y), 3.2 if v else 2.1, 0.12, 'tube')
            y = wet_hit(y, hall, -10 if v else -12, 0.8, 200, (0.34, 0.07))
            y = tone(y, (-30, -8, 0, -2, -4, -6, -7, -10, -19) if v else (-30, -8, 0, -3, -7, -10, -12, -16, -26))
            y = limit(norm(y, 4.0), 0.0, 0.05)
            out.append((level(cut(trim(y), 0.95, 0.4)), vel, rr))
    return out


SLAP = sorted(os.listdir(os.path.join(SAMPLES, IDI, 'Slapstick'))) if os.path.isdir(os.path.join(SAMPLES, IDI, 'Slapstick')) else []


def wm_clap(rng):
    """A whip in the hall with hands behind it."""
    out = []
    hall = mono(wm_hall('clap', 1.2, 0.4))
    for v, vel in enumerate(((0, 0.55), (0.55, 1))):
        for rr in range(4):
            w = trim(mono(load(f'{IDI}Slapstick/{SLAP[(rr + v) % len(SLAP)]}')))
            y = add((norm(cut(repitch(w, -4.0 - 0.7 * (rr // 2)), 0.3)), 0, 0.004), (clap_mix(rng, rr + v, 0.004, 5000), -6))
            y = sat(norm(y), 1.6 + v, 0.06, 'tube')
            y = add(y, (norm(conv(np.pad(y, (0, secs(0.4))), hall)), -11))
            y = tone(y, (-50, -34, -12, -6, -2, 0, -4, -10, -21) if v else (-50, -34, -11, -5, -1, 0, -7, -16, -29))
            y = limit(norm(y, 3), 0, 0.03)
            out.append((level(cut(trim(y), 0.6, 0.35)), vel, rr))
    return out


def war_tom(rng, layers, length, f0, target, soft, hall, wet, drive=1.9):
    """layers(rr, v): list of (sound, gain). The hall is baked in, the dry drum stands in the middle."""
    out = []
    for v, vel in enumerate(((0, 0.55), (0.55, 1))):
        for rr in range(4):
            parts = [(norm(cut(x, length * 0.8, length * 0.5)), g, d) for x, g, d in layers(rr, v)]
            y = add(*parts)
            y = add(y, (sat(norm(lp0(y, f0 * 1.5, 2)), 2.0) * np.max(np.abs(y)), -8))
            y = sat(norm(y), drive if v else drive * 0.75, 0.09, 'tube')
            y = wet_hit(y, hall, wet if v else wet - 1, 0.5, 130)
            y = tone(y, target if v else soft)
            y = limit(norm(y, 2.5), 0.0, 0.05)
            out.append((level(cut(trim(y), length, length * 0.55)), vel, rr))
    return out


def vtom(which, v, rr, art='Mallet'):
    h = 'M' if art == 'Mallet' else 'S'
    t = 'TomL' if which == 2 else 'TomH'
    return trim(mono(load(f'{MEM}Tom {which}/{art}/{t}_Hit{h}_v{v}_rr{rr % 2 + 1}_Mid.wav')))


def wm_tomL(rng):
    hall = wm_hall('toms', 1.4, 0.4)
    def lay(rr, v):
        c, oh, sn = tom_hit(18, (5, 7)[v], rr, -1.5, None, 'mallet', 'm_')
        d, oh2, _ = tom_hit(18, (6, 8)[v], (rr + 1) % 4, -1.5, None)
        return [(c, 0, 0), (hp(d, 140), -8, 0.003 + 0.002 * rng.random()), (gate(crush(oh, 1.0, 0.14, 140), 0.1, 0.05), -13, 0)]
    return war_tom(rng, lay, 1.15, 59, (-2, 0, -5, -11, -17, -21, -25, -33, -48), (-2, 0, -7, -15, -23, -29, -35, -45, -62), hall, -12)


def wm_tomM(rng):
    hall = wm_hall('toms', 1.4, 0.4)
    def lay(rr, v):
        c, oh, sn = tom_hit(15, (5, 7)[v], rr, -1.0, None)
        return [(c, 0, 0), (hp(repitch(vtom(2, 3 + v, rr), -1.0), 165, 3), -5, 0.003 + 0.003 * rng.random()), (gate(crush(oh, 1.0, 0.14, 160), 0.09, 0.05), -13, 0)]
    return war_tom(rng, lay, 1.0, 88, (-15, 0, -3, -9, -14, -18, -22, -30, -45), (-15, 0, -5, -13, -21, -26, -32, -42, -58), hall, -12)


def wm_tomH(rng):
    hall = wm_hall('toms', 1.4, 0.4)
    def lay(rr, v):
        c, oh, sn = tom_hit(14, (4, 6)[v], rr, 3.0, None)
        return [(c, 0, 0), (hp(vtom(1, 3 + v, rr), 225, 3), -5, 0.003 + 0.003 * rng.random()), (gate(crush(oh, 1.0, 0.14, 180), 0.08, 0.05), -13, 0)]
    return war_tom(rng, lay, 0.85, 120, (-28, -4, 0, -6, -11, -15, -19, -27, -42), (-28, -4, 0, -9, -17, -23, -29, -39, -55), hall, -12)


def wm_bigdrum(rng):
    """Four players on big skins, never quite together, in a hall of concrete."""
    out = []
    hall = wm_hall('big', 2.1, 0.38)
    for v, vel in enumerate(((0, 0.6), (0.6, 1))):
        for rr in range(4):
            t22, oh22, _ = tom_hit(22, (5, 7)[v], rr, 0.0, None, 'mallet', 'm_')
            t22b, _, _ = tom_hit(22, (5, 7)[v], (rr + 2) % 4, 1.0, None, 'mallet', 'm_')
            t18, oh18, _ = tom_hit(18, (5, 7)[v], (rr + 1) % 4, -2.0, None, 'mallet', 'm_')
            b1 = trim(mono(load(f'{MEM}Bass Drum 1/BDrumNew_hit_v{(5, 7)[v]}_rr{rr % 2 + 1}_Sum.wav')))
            b2 = trim(mono(load(f'{MEM}Bass Drum 2/bassdrum_hit_{("mf1", "mf2", "mf1", "mf2")[rr] if v == 0 else ("ff", "f", "ff", "f")[rr]}.wav')))
            st = trim(mono(load(f'{MEM}Tom {rr % 2 + 1}/Tom{"HL"[rr % 2]}_rimS_v{(2, 4)[v]}_rr{rr // 2 + 1}_Mid.wav')))
            low = lp(body(rng, 44.0, ((0.7, 0.04),), 0.03, 0.24, 1.8, 0.001, 0.005, 1.6), 80, 2)
            j = np.sort(rng.uniform(0.0015, 0.011, 4))
            dry = add((norm(low), 0), (norm(hp(cut(t22, 1.6, 1.1), 64, 3)), -2))
            side = add(pan2(norm(hp(cut(t22b, 1.4, 1.0), 64, 3)), -0.45) * db(-6), (pan2(norm(hp(cut(t18, 1.3, 0.9), 60, 3)), 0.5), -5, float(j[1])), (pan2(norm(cut(b1, 1.4, 1.0)), -0.7), -8, float(j[2])),
                       (pan2(norm(hp(cut(b2, 1.8, 1.4), 70, 2)), 0.25), -9, float(j[3])), (pan2(norm(cut(st, 0.3)), 0.6), -19 if v else -26, float(j[0])))
            y = add(dry, side)
            m, sd = 0.5 * (y[0] + y[1]), 0.5 * (y[0] - y[1])
            m = sat(norm(m), 2.2 if v else 1.6, 0.1, 'tube')
            y = np.stack([m + hp(sd, 90), m - hp(sd, 90)])
            y = wet_hit(y, hall, -10, 0.8, 110)
            y = tone(y, (0, 0, -5, -10, -16, -21, -26, -34, -50) if v else (0, 0, -7, -14, -22, -28, -34, -44, -60))
            y = limit(norm(y, 2.5), 0.0, 0.08)
            out.append((level(cut(trim(y), 2.1, 1.3)), vel, rr))
    return out


def wm_metalA(rng):
    """Anvil in the hall."""
    r = mono(wm_hall('metal', 1.7, 0.6))
    br = [f'{IDI}Brake Drum/BrakeDrum{a}.wav' for a in ('2_Hammer1_v2_rr1_Mid', '2_Hammer3_v3_rr1_Mid', '1_Hammer_v3_rr1_Mid', '2_Hammer3_v2_rr1_Mid')]
    return metals(rng, [(anvil((3, 1, 2)), 0, -5.0), (br, -7, -4.0)], 1.5, (-60, -45, -22, -9, -3, 0, -3, -8, -18), (0, -0.8, 0.6, 0.4, -0.5), 1.8, r, -9, atk=3)


def wm_metalB(rng):
    """A beam of steel dropped far away: low modes, anvil an octave down, long hall."""
    r = mono(wm_hall('metalB', 2.2, 0.45))
    beam = lambda q, rr: metal_ring(q, 92, (1, 2.76, 5.40, 8.93, 13.34, 18.64, 24.8), (0.9, 0.7, 0.5, 0.33, 0.2, 0.13, 0.08), 1.9, 0.8)
    br = [f'{IDI}Brake Drum/BrakeDrum{a}.wav' for a in ('1_Susp_v3_rr1_Mid', '2_Susp_v2_rr1_Mid', '1_Susp_v1_rr1_Mid', '2_Susp_v1_rr1_Mid')]
    return metals(rng, [(br, 0, -9.0), (beam, -6, 0.0), (anvil((2, 3, 1)), -8, -12.0)], 1.9, (-30, -14, -3, 0, -2, -6, -11, -19, -31), (0, -0.7, 0.5, 0.9, -0.4), 2.4, r, -8, atk=2)


def wm_hatC(rng):
    """Torn sheets instead of a hi-hat: three broken cymbals on one stand."""
    return hats(rng, [('stack_3_layer/mid', 'st_mid_vl2', (0, 0.35)), ('stack_3_layer/mid', 'st_mid_vl4', (0.35, 0.7)), ('stack_3_layer/mid', 'st_mid_vl6', (0.7, 1))], 0.18,
                (-60, -52, -38, -24, -14, -8, -3, 0, -5), (-60, -52, -36, -21, -12, -6, -2, 0, -8), 0.1, up_=-1.0, drive=1.9, die=(0.004, 0.036))


def wm_hatO(rng):
    return hats(rng, [('stack_3_layer/mid', 'st_mid_vl4', (0, 0.5)), ('stack_3_layer/mid', 'st_mid_vl6', (0.5, 1))], 0.6,
                (-60, -52, -36, -21, -11, -6, -2, 0, -5), (-60, -52, -34, -19, -9, -5, -1, 0, -8), 0.4, over=-3.0, up_=-2.0, drive=1.9, die=(0.02, 0.15))


def wm_ride(rng):
    out = []
    r = mono(wm_hall('ride', 1.2, 0.5))
    for v, vel in enumerate(((0, 0.5), (0.5, 1))):
        for rr in range(3):
            c, o = mics('ride_22/rd', f'rd_vl{(3, 9)[v]}', rr, ('cl', 'oh'), -3.0, -30)
            b = mics('ride_22/bl', f'rd_bl_vl{(2, 4)[v]}', rr, ('cl',), -3.0, -30)[0]
            y = add((c / np.max(np.abs(c)), 0), (mono(o) / np.max(np.abs(o)), -4), (norm(cut(b, 1.2)), -9))
            y = sat(norm(hp(cut(y, 1.5, 1.1), 200, 3)), 1.7, 0.05, 'tube')
            y = add(y, (norm(conv(y, r)), -17))
            y = tone(transient(y, 4, -1), (-60, -50, -30, -16, -9, -6, -3, 0, -6) if v else (-60, -50, -28, -14, -7, -4, -2, 0, -9), 8)
            y = limit(norm(y, 1.5), 0.0, 0.04)
            out.append((level(cut(trim(y, thr=-34), 1.5, 1.1), win=0.05), vel, rr))
    return out


def wm_crash(rng):
    return crashes(rng, [('china_18/cn', 'cn_vl5', 0), ('crash_sizzle_17/cr', 'crs_vl6', 2), ('china_18/cn', 'cn_vl5', 3)], 2.7, (-55, -42, -22, -11, -6, -3, -1, 0, -6), -2.0, wm_hall('crash', 1.8, 0.55), -14)


def wm_shaker(rng):
    """A big wooden shaker, half a chain: slower grains."""
    names = [f'{IDI}Shaker, Large/LShaker_{k}_Mid.wav' for k in ('Shake1D_rr2', 'Shake1U_rr1', 'Shake1D_rr3', 'Shake1U_rr4', 'Hit_rr1', 'Hit_rr2')]
    out = []
    for rr, n in enumerate(names):
        x = mono(load(n))
        e = follow(x, 0.002, 0.03)
        p = int(np.argmax(e))
        x = fade_in(x[max(0, p - secs(0.010)):], 0.006)
        y = hp(cut(repitch(x, -2.0), 0.2, 0.11), 500, 2)
        y = tone(sat(norm(y), 1.7, 0.05, 'tube'), (-60, -60, -45, -28, -14, -6, -1, 0, -7), 8)
        out.append((level(cut(norm(y), 0.2, 0.11), win=0.05), (0.0, 1.0), rr))
    return out


def wm_perc1(rng):
    """Sticks on the shell."""
    out = []
    r = mono(wm_hall('perc', 0.8, 0.5))
    for v, vel in enumerate(((0, 0.55), (0.55, 1))):
        for rr in range(4):
            a = trim(mono(load(f'{MEM}Tom {rr % 2 + 1}/Tom{"HL"[rr % 2]}_rimS_v{(2, 4)[v]}_rr{rr // 2 + 1}_Mid.wav')))
            k = trim(mono(load(f'{BR}kick_24/rc/oh/k_rc_vl{(3, 5)[v]}_rr{rr + 1}.flac')))
            y = add((norm(cut(a, 0.3)), 0), (norm(cut(k, 0.3)), -4, 0.001))
            y = sat(norm(y), 1.6 + v, 0.08, 'tube')
            y = add(y, (norm(conv(np.pad(y, (0, secs(0.25))), r)), -13))
            y = tone(transient(y, 3, -2), (-55, -34, -10, -4, 0, 0, -4, -10, -21) if v else (-55, -34, -8, -2, 0, -2, -8, -17, -30))
            y = limit(norm(y, 2), 0, 0.02)
            out.append((level(cut(trim(y), 0.4, 0.25), win=0.05), vel, rr))
    return out


def wm_perc2(rng):
    """Frame drums, open."""
    out = []
    r = mono(wm_hall('perc', 1.0, 0.45))
    for v, vel in enumerate(((0, 0.55), (0.55, 1))):
        for rr in range(4):
            a = trim(mono(load(f'{MEM}Frame Drum/HDrumL_Hit_v{2 + v}_rr{rr % 2 + 1}_Sum.wav')))
            b = trim(mono(load(f'{MEM}Frame Drum/HDrumS_Hit_v{2 + v}_rr{(rr // 2 + rr) % 2 + 1}_Sum.wav')))
            y = add((norm(cut(repitch(a, 1.0 + 0.4 * (rr // 2)), 0.5, 0.4)), 0), (norm(cut(repitch(b, -1.0 - 0.4 * (rr // 2)), 0.45, 0.35)), -5, 0.002))
            y = sat(norm(y), 1.7 + v, 0.1, 'tube')
            y = add(y, (norm(conv(hp(np.pad(y, (0, secs(0.25))), 120), r)), -13))
            y = tone(transient(y, 7, -2), (-30, 0, -2, -7, -11, -14, -18, -26, -40) if v else (-30, 0, -4, -10, -15, -20, -26, -36, -50))
            y = limit(norm(y, 2), 0, 0.03)
            out.append((level(cut(trim(y, thr=-20), 0.6, 0.4)), vel, rr))
    return out


# name: (maker, level in the mix, choke group)
NIGHT = dict(
    kick=(nd_kick, -11.0, 0), kick2=(nd_kick2, -11.0, 0), snare=(nd_snare, -12.5, 0), snare2=(nd_snare2, -11.5, 0), clap=(nd_clap, -17.0, 0),
    tomL=(nd_tomL, -14.0, 0), tomM=(nd_tomM, -14.0, 0), tomH=(nd_tomH, -14.5, 0), bigdrum=(nd_bigdrum, -11.5, 0), metalA=(nd_metalA, -19.0, 0),
    metalB=(nd_metalB, -18.0, 0), hatC=(nd_hatC, -21.5, 1), hatO=(nd_hatO, -21.0, 1), ride=(nd_ride, -22.0, 0), shaker=(nd_shaker, -26.0, 0),
    perc1=(nd_perc1, -20.0, 0), perc2=(nd_perc2, -19.0, 0), crash=(nd_crash, -18.5, 0))
WAR = dict(
    kick=(wm_kick, -11.0, 0), kick2=(wm_kick2, -11.0, 0), snare=(wm_snare, -13.0, 0), snare2=(wm_snare2, -12.0, 0), clap=(wm_clap, -17.5, 0),
    tomL=(wm_tomL, -13.0, 0), tomM=(wm_tomM, -13.0, 0), tomH=(wm_tomH, -13.5, 0), bigdrum=(wm_bigdrum, -10.5, 0), metalA=(wm_metalA, -18.5, 0),
    metalB=(wm_metalB, -17.5, 0), hatC=(wm_hatC, -21.5, 1), hatO=(wm_hatO, -21.0, 1), ride=(wm_ride, -22.0, 0), shaker=(wm_shaker, -25.0, 0),
    perc1=(wm_perc1, -20.0, 0), perc2=(wm_perc2, -18.0, 0), crash=(wm_crash, -18.5, 0))
