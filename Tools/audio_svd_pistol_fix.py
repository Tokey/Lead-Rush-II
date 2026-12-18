"""SVD shots made from the FAL's, and a fuller pistol shot (user 12-18 06:35 and 06:41).

User 12-18 06:35: "the svd sfx is also bad, needs a fix, not similar to other guns, so find sound that are similar."
User 12-18 06:41: "fix pistol sfx if u havnt..."

The hud27 SVD shots were 2.2 s long with the echo inside them, unlike every other gun (a short crack, the tail a clip of its
own). Here each SVD take is the FAL's take of the same number (the closest gun: a full-power 7.62 battle rifle), 7 % lower
and so a little longer, with more low end, a short slap-back, and a little louder than the FAL. The pistol keeps its own
recordings with more low end and a short slap-back, driven harder, so its first 50 ms and its body come near the rifles'.

Usage: python audio_svd_pistol_fix.py <Assets/LR2/Audio/Weapons> <_Local/AudioSources>
The files are written over in place (same names, so the sound profiles keep their references); the originals are copied
to <_Local/AudioSources>/svd_hud27 and pistol_original first, once.
"""
import sys, os, glob, shutil
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np, soundfile as sf
from audio_svd_web import load, pitch, band, thump, echo, master, rms_db, SR


def backup(src_dir, dst_dir):
    if os.path.isdir(dst_dir):
        return
    os.makedirs(dst_dir)
    for f in glob.glob(os.path.join(src_dir, '*.wav')):
        shutil.copy2(f, dst_dir)


def heavier(y, low, thump_gain, f0, f1, seed):
    y = y / (np.abs(y).max() + 1e-9)
    y = y + band(y, None, 150) * low
    y = y + thump(len(y), f0, f1, 0.14, seed) * thump_gain
    return y


def svd_from_fal(weapons, fal_cat, svd_cat, wet, drive, extra, gain_db=0.0):
    fal = sorted(glob.glob(os.path.join(weapons, 'FAL', fal_cat, '*.wav')))
    svd = sorted(glob.glob(os.path.join(weapons, 'SVD', svd_cat, '*.wav')))
    for i, dst in enumerate(svd):
        y = pitch(load(fal[i % len(fal)]), 0.93)
        y = heavier(y, 0.3, 0.12, 72, 40, i)
        length = len(y) / SR + extra
        out = master(echo(y, wet, 4100 + i, length), drive, length) * 10 ** (gain_db / 20)
        sf.write(dst, out.astype(np.float32), SR, subtype='PCM_24')
        print(f'{svd_cat} {os.path.basename(dst)}: {length:.2f} s, 0-50 ms {rms_db(out, 0, .05):.1f} dB, 50-200 ms {rms_db(out, .05, .2):.1f} dB')


def pistol(weapons, cat, wet, drive, low, gain_db=0.0):
    for i, f in enumerate(sorted(glob.glob(os.path.join(weapons, 'Pistol', cat, '*.wav')))):
        y = heavier(load(f), low, 0.15, 96, 55, 50 + i)
        length = len(y) / SR + 0.3
        out = master(echo(y, wet, 5100 + i, length), drive, length) * 10 ** (gain_db / 20)
        sf.write(f, out.astype(np.float32), SR, subtype='PCM_24')
        print(f'pistol {cat} {os.path.basename(f)}: {length:.2f} s, 0-50 ms {rms_db(out, 0, .05):.1f} dB, 50-200 ms {rms_db(out, .05, .2):.1f} dB')


def main(weapons, sources):
    for cat in ('firePlayer', 'fireFirstShot', 'firePlayerSuppressed'):
        backup(os.path.join(weapons, 'SVD', cat), os.path.join(sources, 'svd_hud27', cat))
        backup(os.path.join(weapons, 'Pistol', cat), os.path.join(sources, 'pistol_original', cat))
    # always from the backups' FAL (the FAL is not changed here) and the pistol originals
    svd_from_fal(weapons, 'firePlayer', 'firePlayer', 0.15, 1.7, 0.45)
    svd_from_fal(weapons, 'fireFirstShot', 'fireFirstShot', 0.15, 1.9, 0.45)
    svd_from_fal(weapons, 'firePlayerSuppressed', 'firePlayerSuppressed', 0.12, 2.0, 0.3, -4.0)
    for cat in ('firePlayer', 'fireFirstShot', 'firePlayerSuppressed'):
        src = os.path.join(sources, 'pistol_original', cat)
        dst = os.path.join(weapons, 'Pistol', cat)
        for f in glob.glob(os.path.join(src, '*.wav')):
            shutil.copy2(f, dst)      # start from the original every time
    pistol(weapons, 'firePlayer', 0.24, 7.6, 0.8)
    pistol(weapons, 'fireFirstShot', 0.24, 7.8, 0.8)
    pistol(weapons, 'firePlayerSuppressed', 0.12, 2.4, 0.9, -4.0)


if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2])
