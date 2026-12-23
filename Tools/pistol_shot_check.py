"""The shot of the pistol without its suppressor, measured before anybody hears it (user 12-22).

User 12-22 16:09: "the pistol currently without a surpressor, sounds surpressed. change the sound to be not surpressed as surpressor is not
equipped/. .. by default make it equip surpressior and the current sound is great."

The game makes the open .45 by itself while a map loads (Assets/LR2/Runtime/Audio/LR2PistolShot.cs). This script reads the settings out of
that file, makes the same clips out of the same recordings (equal to the C# ones to 2 millionths), lays the parts of a shot over each other
as LR2GunAudio does it for the player's own gun, sends the sum through the game's limiter and prints what comes out, next to the pistol with
its suppressor and the bare rifles. So a changed number in the C# file can be judged without starting the game.

Usage: py -3 Tools/pistol_shot_check.py [--root <checkout with the sounds>] [--wav <folder>]
Needs numpy, scipy, soundfile and the sounds under Assets/LR2/Audio, which are not in the repository. --wav writes the shots as sound files.

Columns: level of the first 5 ms, of 0-50, 50-200 and 200-500 ms (dB under full scale); the loudest 100 ms and the first 400 ms with the
weighting of loudness meters (K); middle of the spectrum in the first 50 ms (Hz); shares of the energy under 150 Hz, from 150 to 2000 Hz and
over it; "reads as": over 0 like a suppressed shot, under 0 like an open one. That last number comes from a linear test on the level of seven
bands in eight time windows, made with 1173 labelled recordings of 61 guns; it is right for 92 % of the shots of a gun it had not heard.
"""
import argparse, json, pathlib, re

import numpy as np
import soundfile as sf
from scipy import signal

SR = 48000
HERE = pathlib.Path(__file__).resolve().parent.parent
CODE = (HERE / 'Assets/LR2/Runtime/Audio/LR2PistolShot.cs').read_text(encoding='utf-8')
BANDS = [(30, 90), (90, 200), (200, 500), (500, 1200), (1200, 3000), (3000, 7000), (7000, 15000)]
WINDOWS = [(0, 3), (3, 8), (8, 16), (16, 30), (30, 60), (60, 120), (120, 220), (220, 400)]
SUPPRESSED = np.array([[.003, -.010, -.005, .005, .003, .010, .015, .004], [.003, .004, -.006, .011, .023, .012, -.022, -.011],
                       [-.008, .003, -.016, -.014, -.030, -.045, -.042, -.031], [-.003, -.001, -.010, -.011, -.023, -.023, -.020, -.001],
                       [-.005, -.006, -.002, .004, .003, .006, .010, .007], [.012, .010, .023, .019, .016, .011, .026, .008],
                       [.028, .019, .028, .030, .007, .023, .032, .028]])
SUPPRESSED_AT = 2.304


# ---------------------------------------------------------------------------------------------- the settings of the C# file
def number(pattern):
    return float(re.search(pattern, CODE).group(1))


def recipe(name):
    text = re.search(r'Recipe ' + name + r' = new Recipe \{([^}]*)\}', CODE).group(1)
    return {k: float(v) for k, v in re.findall(r'(\w+) = ([\d.]+)f', text)}


FIXED = {k: float(v) for k, v in re.findall(r'(\w+) = ([\d.]+)', ' '.join(re.findall(r'const double ([^;]*);', CODE)))}
VARY = [float(v) for v in re.findall(r'(-?[\d.]+)f', re.search(r'float\[\] Vary = \{([^}]*)\}', CODE).group(1))]


# ---------------------------------------------------------------------------------------------- the clip (LR2PistolShot.Make)
def biquad(kind, f, q=0.707, db=0.0):
    w = 2 * np.pi * f / SR
    c, a, g = np.cos(w), np.sin(w) / (2 * q), 10 ** (db / 40)
    if kind == 'high':
        b, d = [(1 + c) / 2, -(1 + c), (1 + c) / 2], [1 + a, -2 * c, 1 - a]
    elif kind == 'low':
        b, d = [(1 - c) / 2, 1 - c, (1 - c) / 2], [1 + a, -2 * c, 1 - a]
    elif kind == 'peak':
        b, d = [1 + a * g, -2 * c, 1 - a * g], [1 + a / g, -2 * c, 1 - a / g]
    else:                                            # high shelf
        k = 2 * np.sqrt(g) * a
        b = [g * (g + 1 + (g - 1) * c + k), -2 * g * (g - 1 + (g + 1) * c), g * (g + 1 + (g - 1) * c - k)]
        d = [g + 1 - (g - 1) * c + k, 2 * (g - 1 - (g + 1) * c), g + 1 - (g - 1) * c - k]
    return np.array(b) / d[0], np.array(d) / d[0]


def through(x, *settings):
    return signal.lfilter(*biquad(*settings), x)


class Recording:
    """One shot as the engine holds it: one channel, full scale, and the sample where it starts (10 % of its peak)."""
    def __init__(self, path):
        x, self.rate = sf.read(path, always_2d=True)
        x = x.mean(1)
        self.d = x / np.abs(x).max()
        self.on = int(np.flatnonzero(np.abs(self.d) >= 0.1)[0])

    def at(self, seconds):
        x = self.on + seconds * self.rate
        i = np.floor(x).astype(int)
        ok = (x >= 0) & (i < len(self.d) - 1)
        i = np.clip(i, 0, len(self.d) - 2)
        f = x - i
        return np.where(ok, self.d[i] * (1 - f) + self.d[i + 1] * f, 0.0)


def wave(x):
    return np.where((x >= 0) & (x < 12), (1 - x) * np.exp(-0.9 * x), 0.0)


def make(r, front, rolls, vary, channels):
    F, n = FIXED, int(r['length'] * SR + 0.5)
    t = np.arange(n) / SR
    out = []
    for c in range(channels):
        f = through(front.at(t * F['Speed'] * (1 + vary) - F['Start']), 'high', F['Cut'])
        f = through(through(f, 'peak', r['bark'], 0.8, r['barkDb']), 'shelf', 3000.0, 0.707, r['hissDb'])
        g = through(through(rolls[c].at(0.010 + t * (1 - vary)), 'high', F['Cut']), 'low', r['rollTop'])
        x = f * np.exp(-np.maximum(0, t - r['hold']) / r['fall']) + g * r['roll'] * np.exp(-t / r['rollFall']) * np.clip((t - 0.012) / 0.020, 0, 1)
        back = F['Start'] + F['Ground'] * (1 + vary)
        x += F['WaveLevel'] * (wave((t - F['Start']) / F['WaveSeconds']) + 0.35 * wave((t - back) / (F['WaveSeconds'] * 1.6)))
        if r['air'] > 0:
            x = through(x, 'low', r['air'])
        u = np.maximum(0, t - F['PushAt'])
        turns = F['PushTo'] * u + (F['PushFrom'] - F['PushTo']) * F['PushDrop'] * (1 - np.exp(-u / F['PushDrop']))
        push = r['push'] * np.sin(2 * np.pi * (1 + 1.6 * vary) * turns) * (1 - np.exp(-u / F['PushRise'])) * np.exp(-u / F['PushFall'])
        out.append(np.tanh(r['press'] * (np.tanh(r['drive'] * x) + push)))
    y = np.stack(out, 1)
    y *= 0.89 / np.abs(y).max() * np.clip((r['length'] - t) / 0.06, 0, 1)[:, None]
    return y if channels == 2 else np.repeat(y, 2, 1)


# ---------------------------------------------------------------------------------------------- the shot in the game
class Sounds:
    """The profiles (WA_*.asset) with their clips, as the importer makes them."""
    def __init__(self, root):
        self.root = root
        self.files, self.kept = {}, {}
        for meta in (root / 'Assets/LR2/Audio/Weapons').rglob('*.wav.meta'):
            self.files[re.search(r'guid: ([0-9a-f]{32})', meta.read_text(encoding='utf-8')).group(1)] = meta.with_suffix('')
        if not self.files:
            raise SystemExit(f'no sounds under {root}/Assets/LR2/Audio/Weapons; give the checkout that has them with --root')
        self.stats = {}
        self._collect(json.loads((root / 'Assets/LR2/Resources/LR2/weapon_audio_stats.json').read_text(encoding='utf-8')))

    def _collect(self, d):
        for k, v in d.items():
            if isinstance(v, dict):
                if 'tailAudibleSeconds' in v:
                    self.stats[k.lower()] = v
                else:
                    self._collect(v)

    def profile(self, name):
        sets, now = {}, None
        for line in (self.root / f'Assets/LR2/Data/Weapons/WA_{name}.asset').read_text(encoding='utf-8').splitlines():
            if m := re.match(r'  (\w+):\s*$', line):
                now = sets.setdefault(m.group(1), dict(clips=[], volume=1.0))
            elif now is not None and (m := re.match(r'    - \{fileID: \d+, guid: ([0-9a-f]+)', line)):
                now['clips'].append(self.files.get(m.group(1)))
            elif now is not None and (m := re.match(r'    volume: (.*)$', line)):
                now['volume'] = float(m.group(1))
        return sets

    def clip(self, path):
        if path not in self.kept:
            x, rate = sf.read(path, always_2d=True)
            g = np.gcd(rate, SR)
            x = signal.resample_poly(x, SR // g, rate // g, axis=0)
            # only the player's own shots and the tails stay stereo; the importer mixes the others to mono and brings them to full scale
            if not path.parent.name.startswith(('firePlayer', 'fireFirstShot', 'fireTail')):
                x = x.mean(1, keepdims=True)
                x = x / np.abs(x).max()
            self.kept[path] = np.repeat(x, 2, 1) if x.shape[1] == 1 else x
        return self.kept[path]

    def audible(self, path):                          # a tail voice is let go when it cannot be heard any more
        s = self.stats.get(path.stem.lower(), {}).get('tailAudibleSeconds', 0)
        return min(1.25, max(0.12, s)) if s > 0.05 else 0.85

    def first_gain(self, first, other):               # LR2GunAudio.ComputeFirstShotGainCompensation
        a, b = self.stats.get(first.stem.lower()), self.stats.get(other.stem.lower())
        d = b['activeRmsDbfs'] - a['activeRmsDbfs'] if a and b else 0
        return 1.0 if d <= 1.2 else min(1.45, 10 ** (d / 20))


def crack():
    """LR2GunAudio.GetTransientCrackClip, with noise of the same kind."""
    n = round(44100 * 0.042)
    w, t = np.random.default_rng(2412).uniform(-1, 1, n), np.arange(n) / 44100
    hiss = w - 0.85 * np.concatenate([[0], w[:-1]])
    punch = np.sin(2 * np.pi * (1950 - 1430 * np.clip(t * 48, 0, 1)) * t) * np.exp(-t * 175) * 0.48
    d = np.tanh((hiss * 0.85 + punch) * 1.4) * np.clip(t / 0.0004, 0, 1) * np.exp(-t * 135) * np.clip((0.042 - t) / 0.006, 0, 1)
    return np.repeat(signal.resample_poly(np.clip(d, -0.88, 0.88), 160, 147)[:, None], 2, 1)


CRACK = crack()


def shot(sounds, p, i, first, indoors, open45=None):
    """PlayFirstPersonShot with the echoes of three walls: (samples, gain, speed, delay in seconds)."""
    pick = lambda s: s['clips'][i % len(s['clips'])]
    tail, tail_speed, slide, mech = p['fireTailInterior' if indoors else 'fireTail'], 1.0, 0.0015, p['fireMech']['volume']
    if open45:
        layers = [(open45['clips'][i % len(open45['clips'])], 1.0, 1.0, 0.001)]
        tail = dict(open45['tails'][indoors], volume=number(r'ak\.fireTailInterior, ([\d.]+)f\)' if indoors else r'ak\.fireTail, ([\d.]+)f\)'))
        tail_speed, slide = number(r'EchoPitch = ([\d.]+)f'), slide + number(r'SlideAt = ([\d.]+)f')
        mech *= number(r'fireMech\.volume \*= ([\d.]+)f')
    else:
        body = p['fireFirstShot'] if first and p['fireFirstShot']['clips'] else p['firePlayer']
        gain = body['volume'] * (sounds.first_gain(pick(body), p['firePlayer']['clips'][0]) if first else 1)
        layers = [(CRACK, 0.52 if first else 0.44, 1.0, 0.0), (sounds.clip(pick(body)), gain, 1.0, 0.001)]
    layers.append((sounds.clip(pick(p['fireMech'])), mech, 1.0, slide))
    space = 1.0 if indoors else 0.65
    layers.append((sounds.clip(pick(tail))[:int(sounds.audible(pick(tail)) * tail_speed * SR)], tail['volume'] * space, tail_speed, 0.0075))
    wall = sounds.clip(tail['clips'][(i + 1) % len(tail['clips'])])
    # an echo clip with "tail" in its name goes through the tail router too (LR2Audio.PlayClipCore)
    routed = space if 'tail' in pick(tail).stem.lower() else 1.0
    for d in ((6, 9, 14) if indoors else (12, 22, 40)):
        layers.append((wall, tail['volume'] * (0.7 - 0.48 * d / 90) * (0.6 if indoors else 1) * routed, tail_speed, d * 2 / 343))
    return layers


def mix(layers, seconds=1.2):
    out = np.zeros((int(seconds * SR), 2))
    for x, gain, speed, delay in layers:
        if speed != 1.0:
            t = np.arange(int(len(x) / speed)) * speed
            i = np.minimum(t.astype(int), len(x) - 2)
            x = x[i] * (1 - (t - i))[:, None] + x[i + 1] * (t - i)[:, None]
        a = int(delay * SR)
        n = min(len(x), len(out) - a)
        out[a:a + n] += x[:n] * gain
    # LR2MasterLimiter
    knee, top, gain = 0.7079458, 0.8912509, 1.0
    for k, peak in enumerate(np.abs(out).max(1)):
        want = 1.0
        if peak > knee:
            want = (knee + (top - knee) * (peak - knee) / (peak - knee + top - knee)) / peak
        gain = want if want < gain else gain * 0.996 + want * 0.004
        out[k] *= gain
    return np.clip(out, -top, top)


# ---------------------------------------------------------------------------------------------- the measures
FILTERS = [signal.butter(3, b, 'bandpass', fs=SR, output='sos') for b in BANDS]


def db(power):
    return 10 * np.log10(power + 1e-12)


def measure(y):
    m = y.mean(1)
    on = int(np.flatnonzero(np.abs(m) >= 0.05 * np.abs(m).max())[0])
    x, ms = m[on:], SR // 1000
    level = [db(np.mean(x[a * ms:b * ms] ** 2)) for a, b in ((0, 5), (0, 50), (50, 200), (200, 500))]
    k = signal.lfilter([1.53512485958697, -2.69169619, 1.19839281], [1, -1.69065929, 0.73248077], y[on:], axis=0)
    k = signal.lfilter([1, -2, 1], [1, -1.99004745, 0.99007225], k, axis=0)
    loud = lambda a, b: db(np.mean(k[a * ms:b * ms] ** 2, 0).sum()) - 0.691
    S, f = np.abs(np.fft.rfft(x[:50 * ms], 8192)) ** 2, np.fft.rfftfreq(8192, 1 / SR)
    S = S * ((f > 20) & (f < 16000))
    share = [S[(f >= a) & (f < b)].sum() / S.sum() for a, b in ((0, 150), (150, 2000), (2000, 16000))]
    z = np.concatenate([m[max(0, on - 24):], np.zeros(SR // 2)])
    M = np.array([[np.mean(b[p * ms:q * ms] ** 2) for p, q in WINDOWS] for b in (signal.sosfilt(s, z) for s in FILTERS)])
    M = np.maximum(10 * np.log10(M + 1e-9) - db(M[:, :5].sum()), -55)
    return level + [max(loud(a, a + 100) for a in range(0, 900, 10)), loud(0, 400), (S * f).sum() / S.sum()] + [100 * s for s in share] + \
        [float((M * SUPPRESSED).sum() + SUPPRESSED_AT)]


def main():
    ap = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    ap.add_argument('--root', type=pathlib.Path, default=HERE)
    ap.add_argument('--wav', type=pathlib.Path)
    args = ap.parse_args()
    sounds = Sounds(args.root)
    ak, fal, pistol = (sounds.profile(n) for n in ('AK12', 'FAL', 'Pistol'))
    fronts, rolls = [Recording(c) for c in ak['fireNpcClose']['clips']], [Recording(c) for c in fal['fireNpcClose']['clips']]
    takes = {k: [make(recipe(k), fronts[i], (rolls[i], rolls[(i + 3) % len(rolls)]), VARY[i], 2 if k == 'Near' else 1) for i in range(6 if k == 'Near' else 4)]
             for k in ('Near', 'Mid', 'Far', 'Distant')}
    open45 = dict(clips=takes['Near'], tails=(ak['fireTail'], ak['fireTailInterior']))
    print(f"{'shot':38s}   5 ms   0-50  50-200 200-500 |  100 ms  400 ms | middle | low  mid  high | reads as")

    def row(name, ys):
        v = np.mean([measure(y) for y in ys], 0)
        print(f'{name:38s} {v[0]:6.1f} {v[1]:6.1f} {v[2]:7.1f} {v[3]:7.1f} | {v[4]:7.1f} {v[5]:7.1f} | {v[6]:5.0f}  | {v[7]:3.0f} {v[8]:4.0f} {v[9]:5.0f} | {v[10]:6.1f}')
        if args.wav:
            args.wav.mkdir(parents=True, exist_ok=True)
            sf.write(args.wav / (re.sub(r'\W+', '_', name).strip('_') + '.wav'), np.concatenate(ys).astype(np.float32), SR, subtype='PCM_16')

    for k, clips in takes.items():
        row(f'open .45, the clip alone: {k.lower()}', [np.concatenate([c, np.zeros((SR, 2))]) for c in clips])
    for indoors in (False, True):
        where = 'indoors' if indoors else 'outdoors'
        row(f'pistol without suppressor, {where}', [mix(shot(sounds, pistol, i, False, indoors, open45)) for i in range(6)])
        for first in (True, False):
            row(f"pistol with suppressor, {where}{', first' if first else ''}", [mix(shot(sounds, pistol, i, first, indoors)) for i in range(6)])
        for gun in ('AK12', 'M4', 'FAL', 'SVD'):
            p = sounds.profile(gun)
            row(f'{gun} bare, {where}', [mix(shot(sounds, p, i, False, indoors)) for i in range(6)])


if __name__ == '__main__':
    main()
