"""Files of the instrument kits: folders, reading of samples, FLAC and Ogg writing, kit.json.

The loose kits lie outside of the Unity project (`<repo>/_Local/AudioSources/score_kits/Score/<kit>/`): kit.json and FLAC files without loss.
The console renderer packs them for the game (`render pack`, one .lrk file per kit in Assets/StreamingAssets/LR2/Score)."""
import contextlib
import json
import os
import subprocess
import sys
import time
import zlib

import numpy as np
import soundfile as sf

from kit_dsp import SR, resample, todb, db

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
NAMES = ('kick kick2 snare snare2 clap tomL tomM tomH bigdrum metalA metalB hatC hatO ride shaker perc1 perc2 crash bassSus bassPluck '
         'bassGrit ostA ostB arp padDark padWarm strings brass leadA leadB stab riser downlift impact sub texture1 texture2 heartbeat gtrMute gtrChord gtrNote scrape').split()
DRUMS = set(NAMES[:18])


def _samples_folder():
    e = os.environ.get('LR2_MUSIC_SAMPLES')
    if e:
        return e
    for p in (os.path.join(REPO, '_Local', 'AudioSources', 'music_samples'), os.path.join(os.path.dirname(REPO), 'AudioSources', 'music_samples')):
        if os.path.isdir(p):
            return p
    return os.path.join(REPO, '_Local', 'AudioSources', 'music_samples')


SAMPLES = _samples_folder()
BUILD = os.path.join(SAMPLES, '_build')
OUT = os.environ.get('LR2_SCORE_KITS') or os.path.join(os.path.dirname(SAMPLES), 'score_kits', 'Score')
EXT = '.flac'


def quiet():
    """Idle priority: a game may be running."""
    if sys.platform == 'win32':
        import ctypes
        k = ctypes.windll.kernel32
        k.GetCurrentProcess.restype = ctypes.c_void_p
        k.SetPriorityClass.argtypes = [ctypes.c_void_p, ctypes.c_uint]
        k.SetPriorityClass(k.GetCurrentProcess(), 0x40)


def rng_for(*key):
    return np.random.default_rng(zlib.crc32('/'.join(str(k) for k in key).encode()))


def load(path, mono=True, start=0.0, length=None):
    """Reads a sample of the library folder (path relative to it) at 48 kHz: [n] or [2, n]."""
    p = path if os.path.isabs(path) else os.path.join(SAMPLES, path)
    info = sf.info(p)
    a = int(start * info.samplerate)
    b = -1 if length is None else int(length * info.samplerate)
    x, sr = sf.read(p, frames=b, start=a, dtype='float64', always_2d=True)
    x = x.T
    x = resample(x, sr, SR)
    if mono:
        return x.mean(0)
    return x if x.shape[0] == 2 else (np.stack([x[0], x[0]]) if x.shape[0] == 1 else x[:2])


def write_ogg(path, x, rate=SR, q=6.0):
    x = np.asarray(x, np.float32)
    ch = 1 if x.ndim == 1 else x.shape[0]
    raw = (x if ch == 1 else x.T).astype('<f4').tobytes()
    os.makedirs(os.path.dirname(path), exist_ok=True)
    cmd = ['ffmpeg', '-v', 'error', '-y', '-f', 'f32le', '-ar', str(rate), '-ac', str(ch), '-i', 'pipe:0',
           '-map_metadata', '-1', '-fflags', '+bitexact', '-flags:a', '+bitexact', '-c:a', 'libvorbis', '-q:a', str(q), path]
    subprocess.run(cmd, input=raw, check=True)


def write_sound(path, x, rate=SR, q=6.0):
    """FLAC with 24 bit, or Ogg, by the name of the file."""
    if path.endswith('.ogg'):
        return write_ogg(path, x, rate, q)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    x = np.asarray(x, float)
    sf.write(path, x if x.ndim == 1 else x.T, rate, format='FLAC', subtype='PCM_24')


class Inst:
    """One instrument while it is made. Samples of one instrument share one scale factor, so their balance stays as built."""

    def __init__(self, kit, name, bus, mode='oneshot', choke=0, release=None, low=None, high=None, q=6.0, prefix=None):
        self.kit, self.name, self.bus, self.mode, self.choke = kit, name, bus, mode, choke
        self.release, self.low, self.high, self.q = release, low, high, q
        self.items = []

    def add(self, x, root=60, lo=None, hi=None, vel=(0.0, 1.0), rr=0, loop=None, rate=SR, tune=0.0):
        """tune: semitones the sound lies above its root; goes into kit.json as a root with decimals."""
        x = np.asarray(x, float)
        assert np.all(np.isfinite(x)), (self.name, root)
        self.items.append(dict(x=x, root=root, lo=lo, hi=hi, vel=vel, rr=rr, loop=loop, rate=rate, tune=tune))

    def spread(self):
        """Key ranges from the roots: each sample reaches half way to its neighbours."""
        roots = sorted({i['root'] for i in self.items})
        for i in self.items:
            k = roots.index(i['root'])
            if i['lo'] is None:
                i['lo'] = (0 if k == 0 else int(np.floor((roots[k - 1] + roots[k]) / 2)) + 1)
            if i['hi'] is None:
                i['hi'] = (127 if k == len(roots) - 1 else int(np.floor((roots[k] + roots[k + 1]) / 2)))
            if self.low is not None and k == 0:
                i['lo'] = min(i['lo'], int(self.low))
        if self.low is None:
            self.low = roots[0] - 2
        if self.high is None:
            self.high = roots[-1] + 3

    def finish(self, gain_db=0.0, peak=-1.0, note='', lufs=None, win=0.1):
        """Writes the files and the entry of the instrument. gain_db: level of the scaled files in the mix; or lufs: how loud the
        instrument is in the mix at full velocity (mean over its samples of the loudest `win` seconds), which gives the gain."""
        drums = all(i['root'] == 60 and i['lo'] is None for i in self.items) and self.low is None
        if drums:
            for i in self.items:
                i['lo'], i['hi'] = 0, 127
        else:
            self.spread()
        top = max(float(np.max(np.abs(i['x']))) for i in self.items)
        scale = db(peak) / top
        if lufs is not None:
            from kit_measure import loud
            gain_db = lufs - float(np.mean([loud(i['x'] * scale, i['rate'], win) for i in self.items]))
        folder = os.path.join(OUT, self.kit)
        out, secs_all, used = [], 0.0, set()
        for i in self.items:
            f = f"{self.name}_{'' if drums else str(int(i['root'])) + '_'}{int(round(i['vel'][1] * 100))}_{i['rr'] + 1}{EXT}"
            assert f not in used, f
            used.add(f)
            write_sound(os.path.join(folder, f), i['x'] * scale, i['rate'], self.q)
            e = dict(file=f, root=i['root'] if not i['tune'] else round(i['root'] + i['tune'], 3), lo=i['lo'], hi=i['hi'], vel=[round(float(v), 3) for v in i['vel']], rr=i['rr'],
                     loopStart=int(i['loop'][0]) if i['loop'] else 0, loopEnd=int(i['loop'][1]) if i['loop'] else 0)
            out.append(e)
            secs_all = max(secs_all, i['x'].shape[-1] / i['rate'])
        d = dict(bus=self.bus, mode=self.mode, choke=self.choke, gain=round(float(db(gain_db)), 4))
        if self.release is not None:
            d['release'] = self.release
        if not drums:
            d['low'], d['high'] = int(self.low), int(self.high)
        d['seconds'] = round(secs_all, 3)
        d['samples'] = out
        frag = os.path.join(BUILD, self.kit)
        os.makedirs(frag, exist_ok=True)
        with open(os.path.join(frag, self.name + '.json'), 'w', encoding='utf-8') as fh:
            json.dump(dict(entry=d, note=note), fh)
        pack(self.kit)
        print(f"{self.kit}/{self.name}: {len(out)} samples, {sum(i['x'].size / i['rate'] for i in self.items):.1f} s of sound, {note}", flush=True)


@contextlib.contextmanager
def lock(name):
    p = os.path.join(BUILD, name + '.lock')
    os.makedirs(BUILD, exist_ok=True)
    for _ in range(600):
        try:
            fd = os.open(p, os.O_CREAT | os.O_EXCL)
            os.close(fd)
            break
        except FileExistsError:
            try:
                if time.time() - os.path.getmtime(p) > 60:
                    os.remove(p)
                    continue
            except OSError:
                pass
            time.sleep(0.1)
    try:
        yield
    finally:
        with contextlib.suppress(OSError):
            os.remove(p)


def dump_kit(path, name, instruments, master=0.0):
    """master: dB for the whole kit, makes a match about -17 LUFS."""
    lines = ['{"kit":' + json.dumps(name) + ',"rate":48000,' + (f'"master":{master:g},' if master else '') + '"instruments":{']
    names = list(instruments)
    for k, n in enumerate(names):
        d = dict(instruments[n])
        smp = d.pop('samples')
        head = json.dumps(d, separators=(',', ':'))[:-1]
        body = ',\n'.join('  ' + json.dumps(s, separators=(',', ':')) for s in smp)
        lines.append(f'"{n}":{head},"samples":[\n{body}]}}' + (',' if k < len(names) - 1 else ''))
    lines.append('}}')
    with open(path + '.tmp', 'w', encoding='utf-8', newline='\n') as fh:
        fh.write('\n'.join(lines) + '\n')
    os.replace(path + '.tmp', path)


def pack(kit):
    """kit.json from the parts, in the order of the names; samples nobody uses any more are deleted."""
    with lock(kit):
        frag = os.path.join(BUILD, kit)
        inst = {}
        have = {f[:-5] for f in os.listdir(frag) if f.endswith('.json')} if os.path.isdir(frag) else set()
        for n in [n for n in NAMES if n in have] + sorted(have - set(NAMES)):
            with open(os.path.join(frag, n + '.json'), encoding='utf-8') as fh:
                inst[n] = json.load(fh)['entry']
        folder = os.path.join(OUT, kit)
        os.makedirs(folder, exist_ok=True)
        dump_kit(os.path.join(folder, 'kit.json'), kit, inst)
        used = {s['file'] for d in inst.values() for s in d['samples']}
        done = {n for n in inst}
        for f in os.listdir(folder):
            if f.endswith(('.ogg', '.flac')) and f not in used and f.split('_')[0] in done:
                os.remove(os.path.join(folder, f))


def read_kit(kit):
    with open(os.path.join(OUT, kit, 'kit.json'), encoding='utf-8') as fh:
        return json.load(fh)


def sample_path(kit, file):
    return os.path.join(OUT, *file.split('/')) if '/' in file else os.path.join(OUT, kit, file)
