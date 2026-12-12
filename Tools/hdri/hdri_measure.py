"""B213: measure the sky HDRIs that LR2SkyCatalog.cs describes.

Usage:  python -I Tools/hdri/hdri_measure.py Assets/LR2/Resources/HDRI/*.hdr

For each lat-long Radiance (.hdr, RLE) file prints:
  sunAzimuth   atan2(z, x) in degrees of the brightest region in the imported cube: the lat-long importer puts +Z at
               the image centre (atan2(z, x) = (0.5 - u) * 360 + 90; v = polar angle / pi from the top row),
               verified 12-12 with -lr2LightShots
  sunElevation degrees above the horizon
  clamp        8 x the 99.9th percentile of upper-hemisphere luminance, applied only when a sun disc
               exceeds it (the import caps texels above it, LR2HdriImport.cs)
  skyLuxAtUnit horizontal illuminance of the clamped upper hemisphere at HDRISky multiplier 1
  ratio        clamped sky lux / (raw - clamped) lux = diffuse sky per lux of horizontal sun
Needs numpy. The files are CC0 from Poly Haven (polyhaven.com), see THIRD_PARTY_ASSETS.md.
"""
import sys, math
import numpy as np


def read_hdr(path):
    data = open(path, 'rb').read()
    i = 0
    while True:
        j = data.index(b'\n', i)
        line = data[i:j]
        i = j + 1
        if line.startswith(b'-Y') or line.startswith(b'+Y'):
            break
    parts = line.split()
    H, W = int(parts[1]), int(parts[3])
    img = np.zeros((H, W, 4), np.uint8)
    pos = i
    for y in range(H):
        hdr = data[pos:pos + 4]
        pos += 4
        if not (hdr[0] == 2 and hdr[1] == 2):
            raise ValueError('only new-style RLE .hdr files are supported')
        for c in range(4):
            x = 0
            row = img[y, :, c]
            while x < W:
                n = data[pos]
                pos += 1
                if n > 128:
                    n -= 128
                    row[x:x + n] = data[pos]
                    pos += 1
                else:
                    row[x:x + n] = np.frombuffer(data, np.uint8, n, pos)
                    pos += n
                x += n
    e = img[:, :, 3].astype(np.int32)
    scale = np.where(e > 0, np.ldexp(1.0, e - 136), 0.0)
    return img[:, :, :3].astype(np.float64) * scale[:, :, None]


def measure(path):
    rgb = read_hdr(path)
    H, W, _ = rgb.shape
    lum = 0.2126 * rgb[:, :, 0] + 0.7152 * rgb[:, :, 1] + 0.0722 * rgb[:, :, 2]
    # sun: luminance-weighted centre of the top 0.005 % texels (circular mean in u)
    thr = np.percentile(lum, 99.995)
    ys, xs = np.nonzero(lum >= thr)
    w = lum[ys, xs]
    ang = (xs + 0.5) / W * 2 * math.pi
    u = (math.atan2(np.sum(w * np.sin(ang)), np.sum(w * np.cos(ang))) % (2 * math.pi)) / (2 * math.pi)
    v = float(np.sum(w * (ys + 0.5)) / np.sum(w)) / H
    th = (np.arange(H) + 0.5) / H * math.pi
    dw = (math.pi / H) * (2 * math.pi / W) * np.sin(th)
    up = th < math.pi / 2
    cap = 8 * float(np.percentile(lum[up], 99.9))
    has_disc = lum.max() > cap
    clamped = np.minimum(lum, cap) if has_disc else lum
    e_raw = float(np.sum((lum * (np.cos(th) * dw)[:, None])[up]))
    e_sky = float(np.sum((clamped * (np.cos(th) * dw)[:, None])[up]))
    return dict(sunAzimuth=round((math.degrees((0.5 - u) * 2 * math.pi) + 90 + 180) % 360 - 180, 2), sunElevation=round(90 - v * 180, 1),
                clamp=round(cap, 3) if has_disc else 0.0, skyLuxAtUnit=round(e_sky, 3),
                ratio=round(e_sky / (e_raw - e_sky), 2) if has_disc and e_raw > e_sky else None,
                brightest=round(float(lum.max()), 1))


if __name__ == '__main__':
    for p in sys.argv[1:]:
        print(p, measure(p), flush=True)
