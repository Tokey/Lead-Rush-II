"""Surfaces that the vehicles share, laid out in metres: c_trim (grained plastic under dust), c_cloth (seat covers, worn), c_rubber, c_tyre, c_craze (safety glass
in crumbs), v_det (fine grain over the sheets of the vehicles). py -3 shared.py <folder>"""
import sys
import cv2, numpy as np
from paint import fbm as _f, noise as _n, ramp, Layers, Atlas
OUT = sys.argv[1]; N = 1024


def wrap(f, *a, **k):
    """A picture that repeats: two halves over each other."""
    x = f(N, N, *a, **k); w = 96; t = np.linspace(0, 1, w)[None, :]; t = t * t * (3 - 2 * t)
    y = f(N + w, N + w, *a, **k); z = y[:N, :N].copy(); z[:, :w] = y[:N, N:N + w] * (1 - t) + y[:N, :w] * t; q = y[N:N + w, :N].copy(); q[:, :w] = y[N:N + w, N:N + w] * (1 - t) + y[N:N + w, :w] * t; z[:w] = q * (1 - t.T) + z[:w] * t.T; return z
def fbm(cell, sd, o=5, g=0.5): return wrap(_f, cell, sd, o, g)
def noise(cell, sd): return wrap(_n, cell, sd)


def save(name, L, px): A = Atlas(N, N, px); A.L = L; A.save(f'{OUT}/{name}', True)


def cells(many, sd):
    """Voronoi that repeats: distance to the edge, number of the cell."""
    r = np.random.default_rng(sd); g = int(many ** 0.5); q = (np.stack(np.meshgrid(np.arange(g), np.arange(g), indexing='ij'), -1).reshape(-1, 2) + r.uniform(0.08, 0.92, (g * g, 2))) / g * N; from scipy.spatial import cKDTree
    P = np.vstack([q + [a * N, b * N] for a in (-1, 0, 1) for b in (-1, 0, 1)]); t = cKDTree(P); y, x = np.mgrid[0:N, 0:N]; d, i = t.query(np.stack([y, x], -1).reshape(-1, 2), k=2, workers=4); a, b = P[i[:, 0]], P[i[:, 1]]; m = (a + b) / 2; e = (b - a); e /= np.linalg.norm(e, axis=1, keepdims=True)
    return np.abs(((m - np.stack([y, x], -1).reshape(-1, 2)) * e).sum(1)).reshape(N, N), (i[:, 0] % len(q)).reshape(N, N)


def trim():
    L = Layers(N, N); px = N / 1.0; big, mid, fine = fbm(300, 1), fbm(70, 2), fbm(14, 3); e, _ = cells(90 * 90, 4); grain = ramp(0, 2.2, e); L.c[:] = (47, 46, 45); L.c *= (0.85 + 0.3 * mid)[..., None]; L.rough = 0.52 + 0.1 * grain * fine; L.h = grain * 0.00022
    d = np.clip(ramp(0.32, 0.72, big) * 0.55 + ramp(0.45, 0.75, mid) * 0.25 + 0.1, 0, 0.8) * (0.6 + 0.6 * fine); L.put((112, 101, 86), d * 0.75, 0.88); s = ramp(0.62, 0.70, mid * 0.5 + big * 0.5); L.put((60, 48, 38), s * 0.6, 0.7); save('c_trim', L, px)


def cloth():
    L = Layers(N, N); px = N / 0.5; y, x = np.mgrid[0:N, 0:N].astype(np.float32); w = np.sin(x * 2 * np.pi / 8) * np.sin(y * 2 * np.pi / 8); big, mid, fine = fbm(300, 11), fbm(80, 12), fbm(16, 13); L.c[:] = (58, 60, 66); L.c *= (0.85 + 0.13 * w + 0.3 * (mid - 0.5))[..., None]; L.rough[:] = 0.92; L.h = w * 0.00018 + (fbm(120, 14, 3) - 0.5) * 0.004
    f = ramp(0.40, 0.75, big); L.put((116, 104, 88), f * 0.6 * (0.5 + fine), 0.95); st = ramp(0.60, 0.68, mid * 0.6 + big * 0.4); L.put((44, 32, 25), st * 0.75, 0.8); t = ramp(0.735, 0.75, fbm(120, 15, 6, 0.6) + 0.08 * (mid - 0.5)); L.put((150, 128, 84), t * (0.7 + 0.5 * fine), 0.98); L.h -= t * 0.0015; save('c_cloth', L, px)


def rubber():
    L = Layers(N, N); px = N / 0.6; big, mid, fine = fbm(300, 21), fbm(60, 22), fbm(10, 23); L.c[:] = (30, 29, 28); L.c *= (0.8 + 0.4 * mid)[..., None]; L.rough = 0.62 + 0.12 * fine; L.put((104, 95, 82), np.clip(ramp(0.35, 0.72, big) * 0.6 + 0.12, 0, 1) * (0.35 + 0.75 * fine), 0.92); L.h = (fine - 0.5) * 0.0005; save('c_rubber', L, px)


def tyre():
    """u: a quarter of the way round; v: the way over the tyre in metres (0 inner edge .. about 0.62)."""
    import car; L = Layers(N, N); px = N / 1.0; y, x = np.mgrid[0:N, 0:N].astype(np.float32); l = 1 - (y + 0.5) / N; u = (x + 0.5) / N * 0.526; big, mid, fine = fbm(260, 31), fbm(60, 32), fbm(9, 33); L.c[:] = (36, 35, 34); L.c *= (0.8 + 0.4 * mid)[..., None]; L.rough = 0.70 + 0.12 * fine
    ty = car.wheel()[0]; q = np.hypot(ty.v[:, 0], ty.v[:, 1]) > car.R * 0.982; a, b = ty.p[q, 1].min(), ty.p[q, 1].max(); t = (l - a) / (b - a); on = ramp(-0.01, 0.01, t) * ramp(1.01, 0.99, t)
    per = 0.526 / 22; sh = (u + 0.018 * np.sin(t * 9)) / per % 1; sip = np.exp(-((sh - 0.5) / 0.10) ** 2); shoulder = ramp(0.20, 0.12, t) + ramp(0.80, 0.88, t); cut_ = sip * (0.35 + 0.65 * shoulder) * on; L.h -= cut_ * 0.004; L.c *= (1 - 0.6 * cut_)[..., None]; L.ao *= 1 - 0.7 * cut_
    side = 1 - on; rib = 0.5 + 0.5 * np.sin((l - b) * 2 * np.pi / 0.012); L.h += side * rib * 0.0004 * ramp(0.03, 0.05, np.abs(l - b)); blk = ramp(0.35, 0.65, np.sin(u / 0.526 * 2 * np.pi * 60)) * np.exp(-(((l - b) - 0.055) / 0.008) ** 2); L.h += blk * 0.0008
    L.put((108, 98, 83), np.clip(0.25 + ramp(0.3, 0.7, big) * 0.55, 0, 1) * (0.3 + 0.8 * fine) * (0.65 + 0.35 * side) + cut_ * 0.3, 0.92); save('c_tyre', L, px)


def craze():
    """Crumbs of 5 to 9 mm that still hang together: milky, green in the cracks."""
    px = N / 0.35; L = Layers(N, N); e, i = cells(52 * 52, 41); r = np.random.default_rng(5).random((60 * 60, 3)); big = fbm(260, 42); fine = fbm(20, 43); t = r[i % 3600]
    L.c = (np.array([88, 98, 94]) + (t[..., :1] - 0.5) * 60).astype(np.float32); crack = ramp(2.4, 0.4, e); L.put((186, 198, 190), crack * 0.85, 0.5); L.put((214, 220, 214), ramp(0.86, 0.95, t[..., 1]) * 0.6, 0.3); L.rough = 0.12 + 0.35 * crack + 0.25 * ramp(0.4, 0.7, big)
    y, x = np.mgrid[0:N, 0:N].astype(np.float32); L.h = ((t[..., 0] - 0.5) * (x % 97) + (t[..., 2] - 0.5) * (y % 89)) * 0.0000045 * 3 - crack * 0.0004; L.put((104, 96, 82), ramp(0.35, 0.75, big) * 0.55 * (0.5 + fine), 0.8); L.metal[:] = 0; save('c_craze', L, px)


def det():
    """HDRP detail map: grey tone, bump (y in green, x in alpha), smoothness in blue; 0.5 m."""
    n = 512; global N; keep = N; N = n; a, b, c = fbm(5, 51, 3), fbm(24, 52, 4), fbm(2.2, 53, 1); s = np.zeros((n * 3, n * 3), np.uint8); r = np.random.default_rng(3)
    for _ in range(420):
        x, y, g, l = r.uniform(0, n), r.uniform(0, n), r.normal(0, 0.5) if r.random() < 0.5 else r.uniform(0, 3.14), r.uniform(8, 90)
        for ox in (0, n, 2 * n):
            for oy in (0, n, 2 * n): cv2.line(s, (int((x + ox) * 16), int((y + oy) * 16)), (int((x + ox + l * np.cos(g)) * 16), int((y + oy + l * np.sin(g)) * 16)), int(r.uniform(40, 200)), 1, cv2.LINE_AA, 4)
    s = s[n:2 * n, n:2 * n].astype(np.float32) / 255; h = (a - 0.5) * 0.9 + (c - 0.5) * 0.5 - s * 0.55; gx, gy = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.9, (np.roll(h, 1, 0) - np.roll(h, -1, 0)) * 0.9; q = np.sqrt(1 + gx * gx + gy * gy)
    tone = 0.5 + (a - 0.5) * 0.30 + (b - 0.5) * 0.24 + s * 0.12; sm = 0.5 - (a - 0.5) * 0.4 - (b - 0.5) * 0.3 - s * 0.2; im = np.stack([tone, -gy / q * 0.5 + 0.5, sm, -gx / q * 0.5 + 0.5], -1); im = np.clip(im * 255, 0, 255).astype(np.uint8); cv2.imwrite(f'{OUT}/v_det.png', im[..., [2, 1, 0, 3]]); N = keep


trim(); cloth(); rubber(); tyre(); craze(); det()
