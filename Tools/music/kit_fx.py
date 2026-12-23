"""Sweeps, impacts, the heart and the air of the places. Nothing here has a key: the composer plays them all on note 60 whatever the chord is.

The textures are endless by construction: everything in them (noise, slow breath, single far sounds, the hall) is computed on a circle of n samples,
so the end is the start. They stay out of 1.5 to 5 kHz, where the steps and the guns are."""
import numpy as np
from scipy.fft import irfft, rfft

import kit_measure as M
from kit_dsp import *
from kit_file import load, rng_for
from kit_orch import DARK, orchestra_hall, smear

ID = 'vcsl/Idiophones/Struck Idiophones/'
MEM = 'vcsl/Membranophones/Struck Membranophones/'
OCEAN = 'vcsl/Membranophones/Other Membranophones/Ocean Drum/OceanDrum_Sus_%d_Mid.wav'


def unit(x):
    return x / (np.sqrt(np.mean(np.square(x))) + 1e-12)


def peak1(x):
    return x / (np.max(np.abs(x)) + 1e-12)


def two(x):
    return x if np.ndim(x) == 2 else np.stack([x, x])


def mix(n, *parts):
    """(sound, dB, start in seconds) into a stereo piece of n samples."""
    out = np.zeros((2, n))
    for x, g, at in parts:
        x, k = two(x), secs(at)
        m = min(n - k, x.shape[1])
        out[:, k:k + m] += x[:, :m] * db(g)
    return out


# ---------------------------------------------------------------- sounds on a circle
def ring_eq(x, pts, rate=DARK):
    """Filter on a circle: points (Hz, dB), straight lines on a log axis, no phase shift."""
    n = x.shape[-1]
    f = np.maximum(np.arange(n // 2 + 1) * rate / n, 1.0)
    g = np.interp(np.log2(f), np.log2([p[0] for p in pts]), [p[1] for p in pts])
    return irfft(rfft(x, axis=-1) * db(g), n, axis=-1)


def ring_hall(x, wet_db, rate=DARK):
    """The orchestra hall, its tail wrapped around."""
    n = x.shape[-1]
    h = resample(orchestra_hall(), SR, rate)
    k = int(np.ceil(h.shape[1] / n)) * n
    h = np.pad(h, ((0, 0), (0, k - h.shape[1]))).reshape(2, -1, n).sum(1)
    w = irfft(rfft(two(x), axis=-1) * rfft(h, axis=-1), n, axis=-1)
    return two(x) + w * db(wet_db)


def breath(n, rng, waves=(1, 2, 3, 5), depth_db=6.0):
    """Slow curve in dB that meets itself: a few whole waves with random phases."""
    p = np.arange(n) / n
    s = sum(np.sin(2 * np.pi * (w * p + rng.random())) / np.sqrt(w) for w in waves)
    return depth_db * s / np.max(np.abs(s))


def ring_noise(n, rng, tilt, pts):
    return np.stack([unit(ring_eq(noise_periodic(n, rng, tilt, DARK), pts)) for _ in range(2)])


def gusts(n, rng, lo, hi, tilt=-3.0, bw=0.5, waves=(1, 2, 3, 5)):
    """Wind: noise through a soft band whose middle wanders with its strength (the harder it blows, the higher it sings)."""
    c = breath(n, rng, waves, 1.0) * 0.5 + 0.5
    out = np.zeros((2, n))
    mids = np.geomspace(lo, hi, 7)
    pos = c * 6
    for i, f in enumerate(mids):
        w = np.clip(1 - np.abs(pos - i), 0, 1)
        if w.max() > 0:
            z = np.stack([noise_periodic(n, rng, tilt, DARK) for _ in range(2)])
            z = ring_eq(z, [(f * 2 ** (-4 * bw), -48), (f * 2 ** (-bw), -9), (f, 0), (f * 2 ** bw, -9), (f * 2 ** (4 * bw), -48)])
            out += unit(z) * np.sqrt(w)
    return unit(out * db(9 * (c - 1)))


def far(n, rng, sounds, count, low, high, wet=2.0):
    """Single sounds far away, at uneven times, wrapped around the circle, in the hall: more hall than sound."""
    out = np.zeros((2, n))
    at = (np.arange(count) + rng.uniform(0.1, 0.9, count)) / count * n
    for i, a in enumerate(at):
        x = sounds[int(rng.integers(0, len(sounds)))]
        x = repitch(x, rng.uniform(-5, 2))
        x = resample(fade_out(fade_in(peak1(x), 0.004), 0.3), SR, DARK)[:n]
        y = np.zeros(n)
        y[:len(x)] = x
        out += pan2(np.roll(y, int(a)), rng.uniform(-0.8, 0.8)) * rng.uniform(0.4, 1.0)
    out = ring_eq(out, [(low / 4, -40), (low, 0), (high, 0), (high * 4, -40)])
    return unit(ring_hall(out, wet))


SHAPE = [(20, -40), (45, -8), (90, 0), (900, 0), (1600, -4), (3000, -8), (5500, -5), (9000, -10), (12000, -20)]


def endless(parts, rr, shape=SHAPE):
    """[(piece on the circle, dB)] -> one round robin of a texture."""
    x = sum(unit(two(p)) * db(g) for p, g in parts)
    x = ring_eq(x, shape)
    p = np.max(np.abs(x))
    x = np.tanh(x / p * 1.3) / 1.3 if p > 0 else x          # memoryless: stays on the circle
    m = x.mean(0)
    s = (x[0] - x[1]) / 2
    s = ring_eq(s, [(60, -40), (150, -12), (300, 0), (12000, 0)])
    x = unit(np.stack([m + s, m - s]))
    n = x.shape[1]
    return dict(x=np.concatenate([x, x[:, :64]], axis=1), root=60, vel=(0.0, 1.0), rr=rr, loop=(0, n), rate=DARK)


def rounds(fn, seconds, count=2):
    def make(rng):
        return [endless(fn(int(seconds * DARK) + 1201 * i, rng), i) for i in range(count)]
    return make


def untone(x, most=11.0):
    """Presses every partial that stands more than `most` dB over its surroundings (a third of an octave): iron, but no note against the music."""
    n = len(x)
    s = rfft(x)
    p = 10 * np.log10(np.abs(s) ** 2 + 1e-20)
    c = np.concatenate([[0], np.cumsum(p)])
    k = np.arange(len(p))
    a, b = (k * 2 ** (-1 / 6)).astype(int), np.minimum((k * 2 ** (1 / 6)).astype(int) + 2, len(p))
    q = (c[b] - c[a]) / (b - a)            # mean of the decibels: one loud tone does not lift it
    over = np.maximum(p - q - most, 0)
    from scipy.ndimage import maximum_filter1d, uniform_filter1d
    w = max(3, int(4 * n / SR))
    return irfft(s * db(-uniform_filter1d(maximum_filter1d(over, w), w)), n)


def metal(*names):
    return [untone(mono(load(ID + f))) for f in names]


def bowed():
    """Bowed iron, played much lower than it was: as recorded it whistles at 1 kHz like a tone of the music."""
    return [lp(repitch(x, -p), 1300, 2) for x, p in zip(metal('Brake Drum/BrakeDrum1_Bowed_rr2_Mid.wav', 'Brake Drum/BrakeDrum2_Bowed_rr1_Mid.wav'), (14, 11))]


# ---------------------------------------------------------------- textures of the palettes
def hum(n, rng, f, parts, wobble=1.5):
    """A transformer behind a wall: whole cycles on the circle, a little noise around every line so that it is no tone of the music."""
    k = int(round(f * n / DARK))
    p = np.arange(n) / n
    s = 0
    for h, g in parts:
        line = unit(ring_eq(noise_periodic(n, rng, 0, DARK), [(f * h * 0.80, -60), (f * h * 0.93, -6), (f * h, 0), (f * h * 1.07, -6), (f * h * 1.25, -60)]))
        s = s + db(g) * (0.12 * np.sqrt(2) * np.sin(2 * np.pi * (k * h * p + rng.random())) + line) * db(breath(n, rng, (1, 2, 3), wobble))
    return unit(s)


def nd_texture1(n, rng):
    """Night drive: a road at night from inside, tyres and air."""
    road = ring_noise(n, rng, -4.5, [(30, -20), (70, 0), (260, 0), (700, -10), (2500, -26), (8000, -34)])
    air = gusts(n, rng, 300, 900)
    return [(road * db(breath(n, rng, (1, 2, 3), 2.0)), 0), (air, -7), (ring_noise(n, rng, 0, [(3000, -40), (6500, -3), (10000, -8)]), -27)]


def nd_texture2(n, rng):
    """Night drive: power lines, two bands that beat against each other and a far iron sound."""
    return [(hum(n, rng, 103, ((1, -3), (2, 0), (3, -7), (5, -10), (7, -15)), 4.0), 0), (gusts(n, rng, 500, 1300, 0, 0.35), -6), (far(n, rng, bowed(), 3, 260, 1400), -8)]


def wm_texture1(n, rng):
    """War machine: the inside of a hall full of engines, felt more than heard."""
    deep = ring_noise(n, rng, -4.5, [(28, -14), (50, 0), (140, 0), (400, -12), (1500, -24), (9000, -40)])
    p = np.arange(n) / n
    turn = 1 + 0.35 * np.sin(2 * np.pi * int(round(6.3 * n / DARK)) * p) * db(breath(n, rng, (1, 2, 3), 4.0) - 4)
    rim = np.stack([smear(hp(bowed()[0], 200, 2), n, rng, DARK) for _ in range(2)])
    return [(deep * turn, 0), (rim * db(breath(n, rng, (1, 2, 3), 5.0)), -16)]


def wm_texture2(n, rng):
    """War machine: strained iron and air."""
    m = metal('Gong 1/gong_scrape_mf.wav', 'Suspended Cymbal 2/susCymb2_bowed_2.wav', 'Suspended Cymbal 1/susCymb1_bow_7.wav') + bowed()
    return [(far(n, rng, m, 5, 180, 1500), 0), (gusts(n, rng, 220, 700), -4)]


# ---------------------------------------------------------------- textures of the maps
def surf(n, rng, waves=2):
    """The sea against the wall: each wave runs up, breaks and draws back."""
    base = np.stack([smear(load(OCEAN % (1 + int(rng.integers(0, 3)))), n, rng, DARK) for _ in range(2)])
    low = ring_noise(n, rng, -5, [(35, -12), (70, 0), (300, 0), (1200, -18), (9000, -40)])
    out = np.zeros((2, n))
    for i in range(waves):
        q = ((np.arange(n) / n - (i + rng.uniform(-0.12, 0.12)) / waves) % 1.0) * waves
        e = np.where(q < 0.38, (q / 0.38) ** 2.2, np.exp(-(q - 0.38) / 0.24)) * np.clip((1 - q) / 0.15, 0, 1)
        side = rng.uniform(0.7, 1.0, 2)
        d = np.sqrt(ndroll(e, int(0.10 * DARK)))
        out += (unit(low) * np.sqrt(e) + unit(ring_eq(base, [(150, -26), (400, 0), (900, -1), (1500, -9), (4500, -15), (9000, -15)])) * 0.5 * d) * side[:, None]
    return unit(out + 0.12 * unit(low))


def ndroll(e, k):
    return np.roll(e, k)


def saltworks1(n, rng):
    return [(surf(n, rng), 0), (gusts(n, rng, 250, 700), -9)]


def saltworks2(n, rng):
    """Wind in ropes and rails of the plant, now and then a rope against a mast."""
    ropes = metal('Brake Drum/BrakeDrum1_Susp_v1_rr1_Mid.wav', 'Brake Drum/BrakeDrum2_Susp_v1_rr1_Mid.wav')
    return [(gusts(n, rng, 420, 1300, 0, 0.16, (1, 2, 5, 7)), 0), (gusts(n, rng, 180, 460, -3, 0.4), 0), (far(n, rng, ropes, 4, 300, 1700), -9)]


def deadsector1(n, rng):
    """Wind through empty streets, the hum of a line that still has power."""
    return [(gusts(n, rng, 130, 480, -4, 0.6), 0), (hum(n, rng, 61, ((1, 0), (2, -2), (3, -9), (4, -12)), 3.0), -8), (gusts(n, rng, 600, 1500, 0, 0.25, (2, 3, 5)), -13)]


def deadsector2(n, rng):
    """Loose sheets and hinges, blocks away."""
    m = bowed() + metal('Suspended Cymbal 1/susCymb1_scrape_1.wav', 'Gong 1/gong_scrape_mf.wav', 'Suspended Cymbal 2/susCymb2_bowed_4.wav')
    return [(far(n, rng, m, 4, 160, 1200, 4.0), 0), (gusts(n, rng, 200, 800, -3, 0.4), -3)]


def foundry1(n, rng):
    """The furnace: a roar that burns unevenly."""
    roar = ring_noise(n, rng, -4, [(30, -14), (55, 0), (220, 0), (700, -10), (2000, -24), (9000, -40)])
    flick = 1 + 0.5 * unit(ring_eq(noise_periodic(n, rng, 0, DARK), [(1.0, -30), (3, 0), (11, 0), (24, -40)]))
    return [(roar * np.clip(flick, 0.05, None), 0), (gusts(n, rng, 350, 1000, -2, 0.6, (2, 3, 5, 7)), -9)]


def foundry2(n, rng):
    """Iron worked at the other end of the hall, and steam let off."""
    m = metal('Anvil/Anvil_Hit1_v1_rr1_Mid.wav', 'Anvil/Anvil_Hit3_v1_rr1_Mid.wav', 'Brake Drum/BrakeDrum1_YarnM_v2_rr1_Mid.wav', 'Brake Drum/BrakeDrum2_Hammer3_v1_rr1_Mid.wav')
    m = [repitch(x, -7) for x in m]
    steam = ring_noise(n, rng, 0, [(300, -40), (900, -8), (1500, -6), (3000, -12), (6500, 0), (10000, -6)])
    q = (np.arange(n) / n + rng.random()) % 1.0
    puff = np.clip(q / 0.02, 0, 1) * np.exp(-q / 0.10) + 0.8 * (np.clip(((q - 0.55) % 1.0) / 0.03, 0, 1) * np.exp(-((q - 0.55) % 1.0) / 0.07))
    return [(far(n, rng, m, 6, 140, 1300, 3.0), 0), (steam * puff, -11), (gusts(n, rng, 150, 420, -4, 0.6), -5)]


def testrange1(n, rng):
    """Open ground: light wind, a generator behind the huts."""
    return [(gusts(n, rng, 180, 620, -3, 0.7, (1, 2, 3, 5, 7)), 0), (hum(n, rng, 87, ((1, -2), (2, 0), (3, -4), (4, -9), (6, -14)), 1.5), -10)]


def testrange2(n, rng):
    """Dry air over the wire, a target plate that still rings."""
    m = [repitch(x, -4) for x in metal('Brake Drum/BrakeDrum2_Susp_v2_rr1_Mid.wav', 'Anvil/Anvil_Hit2_v1_rr1_Mid.wav')]
    return [(gusts(n, rng, 500, 1500, 0, 0.3, (1, 3, 5, 7)), 0), (far(n, rng, m, 3, 250, 1500), -6), (gusts(n, rng, 160, 400), -2)]


def menu1(n, rng):
    """A large dark room: gongs without their stroke."""
    g = [smear(untone(mono(load(ID + f'Gong 1/{f}.wav'))), n, rng, DARK) for f in ('gong_f', 'gong_2_f')]
    g = np.stack([g[0] + 0.6 * g[1], 0.6 * g[0] + np.roll(g[1], n // 3)])
    return [(ring_eq(g, [(40, -20), (80, 0), (500, -3), (1500, -18), (9000, -50)]) * db(breath(n, rng, (1, 2), 5.0)), -3), (gusts(n, rng, 110, 330, -4, 0.7, (1, 2, 3)), 0)]


def menu2(n, rng):
    m = metal('Suspended Cymbal 1/susCymb1_bow_13.wav', 'Suspended Cymbal 1/susCymb1_bow_20.wav', 'Suspended Cymbal 2/susCymb2_bowed_6.wav')
    return [(far(n, rng, m, 4, 300, 1900, 5.0), 0), (gusts(n, rng, 240, 700, -2, 0.4), -2)]


# ---------------------------------------------------------------- sweeps
RISE = 4.0      # seconds; the composer lays the end on the bar line


def rise_env(n, power):
    u = np.arange(n) / n
    return u ** power * np.clip((n - np.arange(n)) / secs(0.035), 0, 1)


def swept(rng, n, f0_, f1, res, curve=1.0, os_=2):
    """Noise through a filter that moves from f0_ to f1."""
    u = np.linspace(0, 1, n) ** curve
    fc = f0_ * (f1 / f0_) ** u
    return np.stack([svf(noise(n, rng, -1.5)[None], fc, res, SR, 'lp')[0] for _ in range(2)])


def backwards(path, n, low, high):
    """A recorded cymbal or drum played backwards, its stroke at the end."""
    x = two(load(path, mono=False))
    i = int(np.argmax(np.abs(x).max(0)))
    x = x[:, i:i + n][:, ::-1]
    x = np.pad(x, ((0, 0), (n - x.shape[1], 0)))
    return peak1(bp(x, low, high, 2))


def nd_riser(rng):
    out = []
    n = secs(RISE)
    t = np.arange(n) / SR
    for rr in range(2):
        a = peak1(hp(swept(rng, n, 140, (4200, 3000)[rr], 1.6, 1.3), 90, 2) * rise_env(n, 1.7))
        # two saws a dirty interval apart that climb without a key, torn by a drive
        f = 46 * 2 ** (1.6 * (t / RISE) ** 1.6)
        s = saw(np.repeat(f, 2), n * 2, 0.1, SR * 2, 0.5) + saw(np.repeat(f * 1.0595, 2), n * 2, 0.6, SR * 2, 0.5)
        s = lp(resample(s, SR * 2, SR)[:n], 1100, 2)
        s = peak1(sat(s, 3.0, 0.1, 'tube', os=2) * rise_env(n, 2.2))
        c = backwards(ID + f'Clash Cymbals 1/cymbal_crash1_{("ff2", "ff3")[rr]}.wav', n, 300, 7000) * rise_env(n, 1.0)
        x = mix(n, (a, 0, 0), (s, -7, 0), (c, -5, 0))
        out.append(dict(x=fade_in(hp(x, 60, 2), 0.05), root=60, vel=(0.0, 1.0), rr=rr, rate=SR))
    return out


def wm_riser(rng):
    out = []
    n = secs(RISE)
    for rr in range(2):
        p = ID + ('Suspended Cymbal 2/susCymb2_cresc_4s.wav', 'Suspended Cymbal 1/susCymb1_cresc_4s.wav')[rr]
        c = two(load(p, mono=False))
        e = follow(mono(c), 0.02, 0.1)
        i = int(np.argmax(e))
        c = c[:, max(0, i - n):i]
        c = np.pad(c, ((0, 0), (n - c.shape[1], 0)))
        c = peak1(lp(hp(c, 160, 2), 7500, 1) * rise_env(n, 0.8))
        b = bowed()[rr]
        b = np.tile(b, int(np.ceil(n / len(b))) + 1)[:n]
        b = peak1(lp(b, 2200, 2) * rise_env(n, 2.0))
        # a drum roll that comes from far away
        roll = np.zeros(n)
        d = [peak1(mono(load(MEM + f'Frame Drum/HDrumL_Hit_v{v}_rr{r}_Sum.wav')))[:secs(0.5)] for v in (2, 3) for r in (1, 2)]
        at = 0.6
        while at < RISE - 0.05:
            u = at / RISE
            x = d[int(rng.integers(0, 4))] * (0.05 + u ** 2.4) * rng.uniform(0.85, 1.1)
            k = secs(at)
            m = min(n - k, len(x))
            roll[k:k + m] += x[:m]
            at += 0.082 * rng.uniform(0.94, 1.06)
        w = np.stack([roll, roll]) + conv(np.stack([roll, roll]), orchestra_hall()) * db(-4)
        w = peak1(w * np.clip((n - np.arange(n)) / secs(0.035), 0, 1))
        x = mix(n, (c, 0, 0), (two(b), -8, 0), (w, -2, 0))
        out.append(dict(x=fade_in(hp(x, 45, 2), 0.05), root=60, vel=(0.0, 1.0), rr=rr, rate=SR))
    return out


def downlift(war):
    def make(rng):
        out = []
        n = secs(3.4)
        t = np.arange(n) / SR
        for rr in range(2):
            a = swept(rng, n, (2600, 1900)[rr], 90, 1.2, 0.6) * np.exp(-t / 0.9) * np.clip(t / 0.02, 0, 1)
            f = 30 + (64, 56)[rr] * np.exp(-t / 0.8)
            s = sat(sine(f, n), 2.0, 0.15, 'tube', os=2) * np.exp(-t / 1.0) * np.clip(t / 0.03, 0, 1)
            if war:
                g = two(load(ID + f'Gong 1/{("gong_mf", "gong_f")[rr]}.wav', mono=False))[:, :n]
                g = np.pad(g, ((0, 0), (0, n - g.shape[1])))
                g = lp(repitch(g, -5)[:, :n], 1400, 2)
                g = g * np.exp(-np.arange(g.shape[1]) / SR / 1.3)
            else:
                g = two(load(ID + 'Clash Cymbals 1/cymbal_crash1_mf1.wav', mono=False))
                g = lp(repitch(g, -9)[:, :n], 1700, 2) * np.exp(-np.arange(min(n, repitch(g, -9).shape[1])) / SR / 0.9)
            x = mix(n, (peak1(a), 0, 0), (peak1(s), -3, 0), (peak1(g), (-7, -2)[war], 0))
            x = x + conv(hp(x, 200, 2), orchestra_hall()) * db(-7)
            out.append(dict(x=fade_out(hp(x, 28, 2), 0.9), root=60, vel=(0.0, 1.0), rr=rr, rate=DARK * 2))
        return out
    return make


def impact(war):
    """One heavy stroke with a long floor: skin, iron, air. Not a cannon of a trailer."""
    def make(rng):
        out = []
        n = secs(3.2)
        t = np.arange(n) / SR
        drums = [MEM + f'Frame Drum/HDrumL_Hit_v{v}_rr{r}_Sum.wav' for v, r in ((3, 1), (3, 2))]
        for rr in range(2):
            d = peak1(repitch(mono(load(drums[rr])), -7))[:n] if war else peak1(repitch(mono(load(drums[rr])), -3))[:n]
            f = 38 + (52, 46)[rr] * np.exp(-t / 0.05)
            s = sat(sine(f, n), 2.2, 0.1, 'tube', os=2) * np.exp(-t / (0.75, 0.6)[war]) * np.clip(t / 0.001, 0, 1)
            g = two(load(ID + ('Gong 1/gong_fff.wav', 'Gong 1/gong_f.wav')[rr], mono=False))[:, :n]
            g = lp(repitch(g, -3 - rr)[:, :n], (900, 1700)[war], 2)
            g = g * np.exp(-np.arange(g.shape[1]) / SR / 1.1)
            c = mono(load(ID + ('Anvil/Anvil_Hit3_v3_rr1_Mid.wav', 'Brake Drum/BrakeDrum2_Hammer3_v3_rr1_Mid.wav')[rr] if war else ID + f'Clash Cymbals 1/cymbal_crash1_short{rr + 1}.wav'))
            c = lp(repitch(c, (-9, -14)[war])[:n], 3000, 1)
            c = c[max(0, int(np.argmax(np.abs(c))) - secs(0.002)):]
            c = c * np.exp(-np.arange(len(c)) / SR / 0.35)
            d = d[max(0, int(np.argmax(np.abs(d) > 0.3)) - secs(0.002)):]
            x = mix(n, (d, 0, 0), (peak1(s), -4, 0), (peak1(g), (-13, -8)[war], 0), (peak1(c), (-15, -12)[war], 0))
            x = sat(peak1(x), 2.0, 0.08, 'tube', os=2)
            x = x + conv(hp(x, 150, 2), orchestra_hall()) * db((-8, -5)[war])
            x = limit(peak1(fade_out(hp(x, 27, 2), 1.2)) * db(4), -1.0, 0.08)
            out.append(dict(x=x, root=60, vel=(0.0, 1.0), rr=rr, rate=SR))
        return out
    return make


def heartbeat(war):
    """Two strokes of a felt drum under water, as the ear hears its own blood; a little over the lowest octave so that a headset shows it."""
    def make(rng):
        out = []
        n = secs(0.62)
        for rr in range(3):
            y = np.zeros(n)
            for at, g, f in ((0.0, 1.0, 52 + 1.5 * war), (0.215 + 0.006 * rr, 0.66, 60 + 1.5 * war)):
                m = n - secs(at)
                t = np.arange(m) / SR
                b = np.sin(2 * np.pi * (f * t + 0.35 * (1 - np.exp(-t / 0.02)))) * np.exp(-t / 0.075) * np.sin(np.clip(t / 0.008, 0, 1) * np.pi / 2)
                k = lp(noise(m, rng, -3), 170, 3) * np.exp(-t / 0.03)
                y[secs(at):] += g * rng.uniform(0.94, 1.0) * (b + 0.5 * k / (np.max(np.abs(k)) + 1e-9))
            y = sat(peak1(y), 2.2, 0.2, 'tube', os=2)
            out.append(dict(x=fade_out(lp(hp(y, 34, 2), 420, 2), 0.12), root=60, vel=(0.0, 1.0), rr=rr, rate=DARK))
        return out
    return make


# name: (maker, bus, mode, release, level, window, low, high)
def _table(war, t1, t2):
    r = {False: nd_riser, True: wm_riser}[bool(war)]
    return dict(
        riser=(r, 'fx', 'oneshot', None, -22.0, 0.4, None, None),
        downlift=(downlift(war), 'fx', 'oneshot', None, -21.0, 0.4, None, None),
        impact=(impact(war), 'fx', 'oneshot', None, -16.5, 0.4, None, None),
        texture1=(rounds(t1, 7.0), 'fx', 'loop', 1.2, -26.0, 3.0, None, None),
        texture2=(rounds(t2, 8.0), 'fx', 'loop', 1.2, -27.0, 3.0, None, None),
        heartbeat=(heartbeat(war), 'fx', 'oneshot', None, -21.0, 0.4, None, None))


def _pair(t1, t2):
    return dict(texture1=(rounds(t1, 7.0), 'fx', 'loop', 1.2, -26.0, 3.0, None, None), texture2=(rounds(t2, 8.0), 'fx', 'loop', 1.2, -27.0, 3.0, None, None))


NIGHT = _table(0, nd_texture1, nd_texture2)
WAR = _table(1, wm_texture1, wm_texture2)
MAPS = dict(Saltworks=_pair(saltworks1, saltworks2), Deadsector=_pair(deadsector1, deadsector2), Foundry=_pair(foundry1, foundry2),
            TestRange=_pair(testrange1, testrange2), Menu=_pair(menu1, menu2))
