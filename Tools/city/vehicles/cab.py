"""Pictures and parts of the cab: painted and burnt. py -3 cab.py <folder of the pictures> [folder for a look]"""
import sys
import numpy as np, cv2
import car, paint
from kit import *
from paint import View, Atlas, Rnd
PX = 410; X0, X1, Y0, Y1 = -2.49, 2.49, 0.17, 1.45


def curve(f, a, b, n=30): t = np.linspace(a, b, n); return np.stack([t, f(t)], 1)
def outline(pts, r=0.03, n=5):
    """A polygon with round corners, as the cut makes it."""
    P = np.asarray(pts, float); o = []
    for i in range(len(P)):
        a, b, c = P[i - 1], P[i], P[(i + 1) % len(P)]; u, w = (a - b) / np.linalg.norm(a - b), (c - b) / np.linalg.norm(c - b); h = np.arccos(np.clip(u @ w, -1, 1)) / 2; d = r / np.tan(h)
        for t in np.linspace(0, 1, n): o.append((1 - t) ** 2 * (b + u * d) + 2 * t * (1 - t) * b + t * t * (b + w * d))
    return np.array(o)


def circle(x, y, r, a=0, b=2 * np.pi, n=60): t = np.linspace(a, b, n); return np.stack([x + r * np.cos(t), y + r * np.sin(t)], 1)


def side(seed, sgn):
    v = View(X0, X1, Y0, Y1, PX, seed); v.flip = sgn > 0; v.wheels = (car.WF, car.WR); R = v.R; belt = lambda x: car.Ye(x) + 0.0; W = car.ARCH
    fd = np.array([(0.845, 0.25), (0.905, 0.40), (0.925, 0.62), (0.90, 0.80), (0.845, 0.925)]); bp = np.array([(-0.245, 0.245), (-0.255, 0.60), (-0.250, 0.95)])
    rd = np.array([(-1.155, 0.955), (-1.115, 0.86), (-1.055, 0.74), (-1.02, 0.60), (-0.965, 0.46), (-0.93, 0.36), (-0.925, 0.25)])
    v.gaps = [fd, np.vstack([bp, [(-0.252, 1.375)]]), rd, np.array([(0.845, 0.258), (-0.925, 0.258)]), np.array([(2.02, 0.20), (1.93, 0.40), (1.965, 0.575), (2.4, 0.585)]), np.array([(-1.86, 0.20), (-1.90, 0.42), (-1.93, 0.62), (-2.45, 0.62)]),
              outline([(-1.62, 0.79), (-1.78, 0.79), (-1.78, 0.90), (-1.62, 0.90)], 0.02) if sgn > 0 else np.array([(-9, 0), (-9, 1)]), np.array([(0.90, 0.80), (1.02, 0.86), (1.12, 0.90)])]
    v.open = [outline(car.FRONTWIN), outline(car.REARWIN), circle(car.WF, car.R, W), circle(car.WR, car.R, W)]; v.sills = [np.array([(0.68, 0.958), (-0.2, 0.964)]), np.array([(-0.3, 0.966), (-1.19, 0.985)]), np.array([(0.88, 0.500), (-0.95, 0.500)])]
    v.strips = [(np.array([(0.90, 0.515), (-0.235, 0.515)]), 0.045, (24, 23, 22), 0.55), (np.array([(-0.262, 0.515), (-0.96, 0.515)]), 0.045, (24, 23, 22), 0.55)]
    # a band of checks along the doors, the number, the words
    k = np.zeros((v.h, v.w), np.uint8); q = 0.032
    for i in range(int(1.80 / q)):
        for j in range(2):
            if (i + j) % 2 == 0: u = 0.88 - i * q; cv2.fillPoly(k, [v.pts([(u, 0.735 - j * q), (u - q, 0.735 - j * q), (u - q, 0.735 - (j + 1) * q), (u, 0.735 - (j + 1) * q)])], 255, cv2.LINE_AA, 4)
    v.words = [(k, (18, 17, 16), 0.0)]; t = np.zeros((v.h, v.w), np.uint8); t = v.text(t, 'TAXI', 0.36, 0.60, 0.105, 'BarlowCondensed-SemiBold'); t = v.text(t, '4K27', -0.60, 0.605, 0.085, 'BarlowCondensed-SemiBold'); t = v.text(t, '4K27', -1.72, 0.86 if sgn < 0 else 0.72, 0.05, 'BarlowCondensed-SemiBold')
    v.words.append((t, (20, 19, 18), 0.05)); v.dents = [(R(-2.2, 2.2), R(0.35, 0.8), R(0.10, 0.26), R(0.006, 0.016)) for _ in range(9)]; v.scrapes = 9
    for _ in range(6): u, w = R(-2.1, 2.1), R(0.35, 0.9); v.shots += [(u + R(-0.22, 0.22), w + R(-0.14, 0.14)) for _ in range(int(R(2, 7)))]
    return v


def top(seed):
    v = View(X0, X1, -0.97, 0.97, PX, seed); v.top = True; R = v.R; z = np.linspace(-1, 1, 41)
    for s in (-1, 1): v.gaps.append(np.stack([(xs := np.linspace(1.1, 2.15, 20)), s * np.interp(xs, [1.0, 1.6, 2.0, 2.2], [0.775, 0.76, 0.70, 0.60])], 1)); v.gaps.append(np.array([(-1.62, s * 0.70), (-2.28, s * 0.735)])); v.gaps.append(np.array([(-0.95, s * 0.605), (0.30, s * 0.605)]))
    v.gaps += [np.stack([2.155 - 0.11 * (z * 0.62 / 0.7) ** 2, z * 0.62], 1), np.stack([1.075 - 0.06 * (z * 0.775 / 0.75) ** 2, z * 0.775], 1), np.stack([np.full(41, -1.68), z * 0.70], 1)]
    v.dents = [(R(-2.2, 2.2), R(-0.7, 0.7), R(0.12, 0.3), R(0.006, 0.018)) for _ in range(9)]; v.scrapes = 5
    for _ in range(5): u, w = R(1.1, 2.1) if R.chance(0.6) else R(-2.1, 0.4), R(-0.6, 0.6); v.shots += [(u + R(-0.2, 0.2), w + R(-0.2, 0.2)) for _ in range(int(R(2, 6)))]
    return v


def end(seed, nose):
    v = View(-1.0, 1.0, Y0, Y1, PX, seed); v.flip = not nose; R = v.R; v.rust_low = 0.24
    if nose: v.gaps = [np.array([(-0.95, 0.578), (-0.5, 0.572), (0.5, 0.572), (0.95, 0.578)]), np.array([(-0.62, 0.735), (0, 0.752), (0.62, 0.735)])]; v.open = [outline([(-0.45, 0.592), (0.45, 0.592), (0.45, 0.70), (-0.45, 0.70)], 0.025), outline([(-0.6, 0.262), (0.6, 0.262), (0.54, 0.362), (-0.54, 0.362)], 0.02)]; v.sills = [np.array([(-0.9, 0.575), (0.9, 0.575)])]
    else:
        v.gaps = [np.array([(-0.95, 0.62), (0.95, 0.62)]), np.array([(-0.735, 0.97), (-0.70, 0.70), (-0.60, 0.635)]), np.array([(0.735, 0.97), (0.70, 0.70), (0.60, 0.635)]), outline([(-0.30, 0.67), (0.30, 0.67), (0.28, 0.86), (-0.28, 0.86)], 0.02)]; v.sills = [np.array([(-0.7, 0.95), (0.7, 0.95)])]
        t = v.text(np.zeros((v.h, v.w), np.uint8), '4K27', 0.50, 0.80, 0.05, 'BarlowCondensed-SemiBold'); v.words = [(t, (20, 19, 18), 0.05)]
    v.strips = [(np.array([(-0.86, 0.44), (0.86, 0.44)]), 0.05, (24, 23, 22), 0.55)]; v.dents = [(R(-0.8, 0.8), R(0.35, 0.8), R(0.10, 0.25), R(0.008, 0.02)) for _ in range(5)]; v.scrapes = 9
    for _ in range(3): u, w = R(-0.7, 0.7), R(0.3, 0.9); v.shots += [(u + R(-0.2, 0.2), w + R(-0.14, 0.14)) for _ in range(int(R(2, 5)))]
    return v


def cells(A, y, burn, seed, sign=('TAXI', '4K27'), wheel=None, row=None):
    """Small pictures: cover of the wheel, bowl and glass of the lamps, plates, the box on the roof, bare and greasy metal."""
    H = 409; row = row or dict(bowl=(0, y + H + 121), tail=(340, y + H + 121), bare=(680, y + H + 121), grease=(810, y + H + 121), plate=(1120, y + H + 121), sign=(1280, y + H + 121), box=(1640, y + 410)); wheel = wheel or (1640, y); from paint import Layers, fbm, ramp, noise, tile, rust_photo
    def cell(name, x, y, w, h, u0, u1, v0, v1, f, px=None):
        v = View.__new__(View); v.u0, v.v1, v.w, v.h, v.seed, v.top = u0, v1, w, h, seed + x, True; v.px = w / (u1 - u0); r, c = np.mgrid[0:h, 0:w].astype(np.float32); v.U, v.V = u0 + (c + 0.5) / v.px, v1 - (r + 0.5) / v.px; L = Layers(h, w); f(v, L); A.put(name, x, y, v, L)
    def dirt(v, L, k=0.5, col=(104, 94, 80)):
        q = fbm(v.h, v.w, v.w / 4, v.seed + 1); g = noise(v.h, v.w, 5, v.seed + 2); L.put(col, np.clip(ramp(0.35, 0.75, q) * k + 0.18 * g * k, 0, 0.9), 0.8); L.metal *= 1 - np.clip(q * k, 0, 1)
    def hub(v, L):
        r = np.hypot(v.U, v.V); a = np.arctan2(v.V, v.U); f = fbm(v.h, v.w, 40, v.seed); L.c[:] = (150, 150, 148); L.rough[:] = 0.42; L.metal[:] = 0.75
        if burn: L.c = rust_photo(v, v.seed) * 0.9; L.rough[:] = 0.9; L.metal[:] = 0; L.put((40, 36, 33), ramp(0.45, 0.6, f) * 0.8); return
        L.put((74, 58, 44), np.clip(ramp(0.10, 0.24, r) * 0.35 + ramp(0.4, 0.7, f) * 0.55, 0, 0.85), 0.85, 0.0); s = ramp(0.70, 0.74, f * 0.5 + noise(v.h, v.w, 6, v.seed + 5) * 0.5 + 0.12 * ramp(0.19, 0.22, r)); L.put((96, 56, 34), s, 0.9, 0.0); sc = np.exp(-((r - 0.214) / 0.004) ** 2) * ramp(0.4, 0.6, noise(v.h, v.w, 14, v.seed + 6)); L.put((170, 168, 160), sc, 0.4, 0.9)
        L.ao *= 1 - 0.6 * np.exp(-((r - 0.088) / 0.01) ** 2) - 0.5 * np.exp(-((r - 0.19) / 0.012) ** 2)
        for i in range(5): b = i * 2 * np.pi / 5 + 0.3; d = np.hypot(v.U - 0.057 * np.cos(b), v.V - 0.057 * np.sin(b)); L.put((52, 46, 40), ramp(0.011, 0.008, d), 0.7); L.h += 0.003 * ramp(0.010, 0.007, d)
    cell('wheel', *wheel, 400, 400, -0.235, 0.235, -0.235, 0.235, hub)
    def bowl(v, L): L.c[:] = (88, 88, 88) if not burn else (52, 42, 36); L.metal[:] = 0.8 if not burn else 0; L.rough[:] = 0.35 if not burn else 0.95; L.c *= (0.7 + 0.5 * ((v.U * 90) % 1 > 0.5))[..., None]; amber = ramp(1.0, 1.02, v.U); L.put((150, 74, 20), amber * (0.8 if not burn else 0), 0.3, 0.2); dirt(v, L, 0.55 if not burn else 0.9)
    def tail(v, L):
        L.c[:] = (124, 12, 10); L.rough[:] = 0.16; white = ramp(0.62, 0.624, v.U) * ramp(0.80, 0.796, v.U) * ramp(0.822, 0.818, v.V); L.put((176, 170, 160), white, 0.16); am = ramp(0.86, 0.864, v.U); L.put((168, 70, 16), am * ramp(0.822, 0.826, v.V), 0.16); rib = 0.5 + 0.5 * np.sin(v.V * 2 * np.pi / 0.009); L.c *= (0.72 + 0.34 * rib)[..., None]; L.h += rib * 0.0006
        for c in (0.62, 0.80, 0.862): L.put((30, 6, 6), np.exp(-((v.U - c) / 0.002) ** 2), 0.4)
        if burn: L.c[:] = (40, 30, 26); L.rough[:] = 0.95
        dirt(v, L, 0.5)
    cell('bowl', *row['bowl'], 330, 74, 0.40, 1.24, 0.565, 0.753, bowl); cell('tail', *row['tail'], 330, 74, 0.38, 1.22, 0.735, 0.923, tail)
    def bare(v, L): L.c[:] = (150, 149, 146); L.metal[:] = 0.9; L.rough[:] = 0.30 + 0.2 * noise(v.h, v.w, 8, v.seed); dirt(v, L, 0.6)
    def grease(v, L): L.c = tile('rusty_metal_04', v.h, v.w, 300, 0.8, v.seed) * 0.42; L.rough[:] = 0.62; L.put((20, 18, 17), ramp(0.35, 0.65, fbm(v.h, v.w, 40, v.seed)) * 0.75, 0.5)
    cell('bare', *row['bare'], 120, 74, 0, 1, 0, 0.6, bare if not burn else grease); cell('grease', *row['grease'], 300, 74, 0, 1, 0, 0.24, grease)
    def words(t, back, ink, hi=0.8, font='BarlowCondensed-SemiBold'):
        def f(v, L):
            L.c[:] = back; L.rough[:] = 0.38; k = v.text(np.zeros((v.h, v.w), np.uint8), t, v.u0 + v.w / v.px / 2, v.v1 - v.h / v.px / 2, v.h / v.px * hi / 1.0, font); L.put(ink, k.astype(np.float32) / 255 * 0.92); e = np.minimum(np.minimum(v.U - v.u0, v.u0 + v.w / v.px - v.U), np.minimum(v.v1 - v.V, v.V - v.v1 + v.h / v.px)); L.h -= 0.002 * np.exp(-(e / 0.006) ** 2)
            if burn: L.c *= 0.25; L.rough[:] = 0.9
            dirt(v, L, 0.62)
        return f
    cell('plate', *row['plate'], 150, 74, 0, 1, 0, 0.493, words('7VC 4416', (208, 206, 196), (30, 44, 84), 0.52, 'Rajdhani-Bold')); cell('sign', *row['sign'], 330, 74, 0, 1, 0, 0.2242, words(sign[0], (246, 224, 160), (30, 26, 20), 0.66)); cell('box', *row['box'], 400, 100, 0, 1, 0, 0.25, words('', (240, 226, 188), (30, 26, 20)))


def pictures(out, burn):
    A = Atlas(2048, 2568, PX); f = (lambda v: paint.burnt(v)) if burn else (lambda v: paint.worn(v, (224, 150, 18)))
    L, R, T, N, B = side(11 + burn, 1), side(12 + burn, -1), top(13 + burn), end(14 + burn, True), end(15 + burn, False)
    if not burn:
        for q in (T, L, R, N): q.scorch = -0.4
        T.fire = [(2.05, 0.30, 0.50), (1.75, 0.05, 0.42), (2.2, -0.5, 0.3)]; L.fire = [(2.25, 0.86, 0.38)]; R.fire = [(2.35, 0.85, 0.26)]; N.fire = [(0.40, 0.80, 0.34), (-0.1, 0.85, 0.26)]
    y = 0
    for n, v in (('L', L), ('R', R)): A.put(n, 0, y, v, f(v)); y += v.h
    A.put('T', 0, y, T, f(T)); y += T.h; A.put('N', 0, y, N, f(N)); A.put('B', N.w, y, B, f(B)); cells(A, y, burn, 40); im = A.save(out + ('/v_cabburnt' if burn else '/v_cab'), fine=not burn); return A, im


def charts(m, A):
    """Body parts onto the flat views: every triangle to the one it faces; corners between two are doubled."""
    n = m.n[m.t].sum(1); a = np.abs(n) * [1.0, 1.0, 1.06]; ax = a.argmax(1); which = np.where(ax == 2, np.where(n[:, 2] > 0, 0, 1), np.where(ax == 1, 2, np.where(n[:, 0] > 0, 3, 4))); V, N, UV, T = [], [], [], []; o = 0
    for k, name in enumerate('LRTNB'):
        t = m.t[which == k]
        if not len(t): continue
        u, t2 = np.unique(t, return_inverse=True); v = m.v[u]; q = {'L': (v[:, 0], v[:, 1]), 'R': (v[:, 0], v[:, 1]), 'T': (v[:, 0], v[:, 2]), 'N': (v[:, 2], v[:, 1]), 'B': (v[:, 2], v[:, 1])}[name]
        V.append(v); N.append(m.n[u]); UV.append(A.uv(name, *q)); T.append(t2.reshape(-1, 3) + o); o += len(u)
    return Mesh(np.vstack(V), np.vstack(T), np.vstack(N)), np.vstack(UV)


if __name__ == '__main__':
    out = sys.argv[1]; look = sys.argv[2]; import time; t = time.time(); A, im = pictures(out, False); print('painted', time.time() - t); cv2.imwrite(look + '/cab_sheet.jpg', im[..., ::-1])
    P, G, D = car.make(); S = []
    for k in ('paint', 'hood'): m, uv = charts(both_ := car.both(P[k]), A); S.append((m, (im[..., ::-1], uv)))
    S += [(car.both(P[k]), (25, 25, 25)) for k in ('trim', 'dark', 'rubber', 'under')]
    a = show(S); b = show(S, eye=(0.4, 1.6, 3.4), to=(0.4, 0.7, 0), fov=55); cv2.imwrite(look + '/cab_look.jpg', np.vstack([a, b]))
