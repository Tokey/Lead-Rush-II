"""A delivery van of about 2008, 4.56 m, of no maker, painted and out of a fire."""
import numpy as np
from kit import *
from coach import *
from cab import outline, circle

R = 0.34; WH = ((1.46, R), (-1.40, R)); ARCH = R + 0.055
B = Body([(0.24, 2.18), (0.31, 2.25), (0.45, 2.28), (0.62, 2.272), (0.80, 2.245), (0.95, 2.185), (1.03, 2.08), (1.10, 1.94), (1.20, 1.72), (1.28, 1.60), (1.50, 1.42), (1.90, 1.13), (2.09, 0.98)], [(0.24, -2.20), (0.32, -2.27), (0.5, -2.28), (0.62, -2.262), (1.2, -2.262), (2.09, -2.20)],
         [(0.24, 0.90), (0.31, 0.945), (0.45, 0.968), (0.62, 0.972), (0.80, 0.965), (0.95, 0.968), (1.14, 0.975), (1.22, 0.958), (2.09, 0.872)], 4.6, 15, 2.09, 0.12, 0.05, WH, ARCH, many=320, rows=84, lip=0.02)
SCREEN = [(-0.3, 1.325), (0.765, 1.315), (0.665, 2.02), (-0.3, 2.05)]; HEADL = [(0.56, 0.775), (0.955, 0.80), (0.955, 1.01), (0.86, 1.02), (0.60, 0.90)]; GRILLE = (-0.2, 0.47, 0.80, 0.915, 0.03); INTAKE = (-0.2, 0.62, 0.40, 0.55, 0.03)
DOOR = [(0.54, 1.265), (1.24, 1.265), (0.80, 1.965), (0.54, 1.975)]; REAR = (0.085, 0.715, 1.27, 1.90, 0.05); TAILL = (0.835, 1.2, 0.92, 1.42, 0.02)


def side(seed, sgn, px):
    v = View(-2.31, 2.31, 0.20, 2.30, px, seed); v.flip = sgn > 0; v.wheels = (1.46, -1.40); r = v.R; v.rust_low = 0.40
    v.open = [outline(DOOR), circle(1.46, R, ARCH), circle(-1.40, R, ARCH)]
    v.gaps = [np.array([(1.40, 0.30), (1.44, 0.72), (1.40, 1.10), (1.34, 1.245)]), np.array([(0.44, 0.30), (0.44, 2.05)]), np.array([(1.40, 0.31), (0.44, 0.31)]), np.array([(2.3, 0.66), (1.90, 0.655), (1.86, 0.24)]), np.array([(-2.3, 0.62), (-1.86, 0.62), (-1.83, 0.24)]), np.array([(-2.17, 0.62), (-2.13, 2.06)]), np.array([(-2.1, 2.075), (0.8, 2.075)])]
    if sgn < 0: v.gaps += [np.array([(0.42, 0.33), (-0.86, 0.33), (-0.92, 0.75), (-0.86, 2.05)]), np.array([(-0.86, 1.10), (-2.10, 1.10)]), np.array([(-0.86, 1.125), (-2.10, 1.125)])]
    else: v.gaps += [outline([(-1.70, 0.86), (-1.52, 0.86), (-1.52, 1.04), (-1.70, 1.04)], 0.02)]
    v.sills = [np.array([(0.5, 1.262), (1.26, 1.262)]), np.array([(-2.1, 2.07), (0.8, 2.07)]), np.array([(-2.1, 1.215), (0.4, 1.215)])]; v.strips = [(np.array([(-0.93, 0.60), (0.40, 0.60)]), 0.06, (28, 27, 26), 0.6), (np.array([(0.48, 0.60), (1.00, 0.60)]), 0.06, (28, 27, 26), 0.6), (np.array([(-2.2, 0.60), (-1.86, 0.60)]), 0.06, (28, 27, 26), 0.6)]
    v.bolts = [(x, y) for x in np.arange(-2.05, 0.4, 0.16) for y in (2.045,)]; t = v.text(np.zeros((v.h, v.w), np.uint8), 'HALE & SONS', -0.86, 1.62, 0.21, 'BarlowCondensed-SemiBold'); t = v.text(t, 'PLUMBING  HEATING  BOILERS', -0.86, 1.40, 0.095, 'BarlowCondensed-SemiBold'); v.words = [(t, (30, 58, 92), 0.10)]
    v.dents = [(r(-2.1, 2.1), r(0.4, 1.9), r(0.12, 0.34), r(0.008, 0.02)) for _ in range(11)]; v.scrapes = 13
    for _ in range(6): u, q = r(-2, 1.9), r(0.45, 1.9); v.shots += [(u + r(-0.3, 0.3), q + r(-0.2, 0.2)) for _ in range(int(r(3, 9)))]
    return v


def top(seed, px):
    v = View(-2.31, 2.31, -0.99, 0.99, px, seed); v.top = True; r = v.R; z = np.linspace(-1, 1, 31); v.gaps = [np.stack([2.06 - 0.12 * z ** 4, z * 0.72], 1), np.array([(1.62, 0.80), (1.98, 0.735)]), np.array([(1.62, -0.80), (1.98, -0.735)]), np.stack([1.66 - 0.10 * z ** 2, z * 0.80], 1)] + [np.array([(-2.1, s * 0.74), (0.75, s * 0.74)]) for s in (-1, 1)]
    v.dents = [(r(-2, 0.8), r(-0.7, 0.7), r(0.15, 0.35), r(0.008, 0.025)) for _ in range(6)] + [(1.85, 0.3, 0.25, 0.02)]; v.scrapes = 4
    for _ in range(4): u, q = r(-2, 2), r(-0.7, 0.7); v.shots += [(u + r(-0.3, 0.3), q + r(-0.2, 0.2)) for _ in range(int(r(2, 7)))]
    return v


def end(seed, nose, px):
    v = View(-1.0, 1.0, 0.20, 2.30, px, seed); v.flip = not nose; r = v.R; v.rust_low = 0.40; two = lambda q: [np.asarray(q), np.asarray(q) * [-1, 1]]; ol = lambda a, b, c, d, e: outline([(a, c), (b, c), (b, d), (a, d)], e)
    if nose: v.open = [outline([(-0.765, 1.315), (0.765, 1.315), (0.665, 2.02), (-0.665, 2.02)], 0.04), ol(-0.47, 0.47, 0.80, 0.915, 0.03), ol(-0.62, 0.62, 0.40, 0.55, 0.03)] + two(outline(HEADL, 0.03)); v.gaps = [np.array([(-0.95, 0.665), (0.95, 0.665)]), np.array([(-0.60, 0.94), (0, 0.965), (0.60, 0.94)])]; v.sills = [np.array([(-0.75, 1.30), (0.75, 1.30)])]
    else:
        v.open = [q for q in two(ol(REAR[0], REAR[1], REAR[2], REAR[3], 0.05))]; v.gaps = [np.array([(0, 0.62), (0, 2.08)]), np.array([(-0.95, 0.62), (0.95, 0.62)]), np.array([(-0.80, 0.62), (-0.80, 2.05)]), np.array([(0.80, 0.62), (0.80, 2.05)]), ol(-0.24, 0.24, 0.72, 0.90, 0.02)]; v.sills = [np.array([(-0.72, 1.27), (0.72, 1.27)]), np.array([(-0.8, 2.06), (0.8, 2.06)])]
        t = v.text(np.zeros((v.h, v.w), np.uint8), 'HALE & SONS', 0.0, 1.10, 0.10, 'BarlowCondensed-SemiBold'); v.words = [(t, (30, 58, 92), 0.10)]
    v.strips = [(np.array([(-0.9, 0.52), (0.9, 0.52)]), 0.06, (28, 27, 26), 0.6)] if nose else []; v.dents = [(r(-0.8, 0.8), r(0.4, 1.1), r(0.1, 0.28), r(0.01, 0.025)) for _ in range(5)]; v.scrapes = 7
    for _ in range(3): u, q = r(-0.7, 0.7), r(0.5, 1.9); v.shots += [(u + r(-0.3, 0.3), q + r(-0.2, 0.2)) for _ in range(int(r(2, 6)))]
    return v


def geometry():
    H = B.half(); H, C = carve(H, dict(arch=B.wheelhouse(), ws=B.nose(pg(SCREEN, 0.045)), head=B.nose(pg(HEADL, 0.03)), grille=B.nose(rr(*GRILLE)), intake=B.nose(rr(*INTAKE)), win=B.side(pg(DOOR, 0.035)), bw=B.tail(rr(*REAR)), tail=lambda m: np.minimum(np.minimum(m.v[:, 2] - TAILL[0], -2.13 - m.v[:, 0]), rrect(m.v[:, 1], m.v[:, 1] * 0, TAILL[2], TAILL[3], -1, 1, 0.0))))
    S = thin(H, 6200, 0.22); return S, thin(H, 1500, 0.4), {k: thin(q, dict(ws=140, win=60).get(k, 90), 0.3) for k, q in C.items() if k != 'arch'}


def parts(A, geo, burn):
    S, In, C = geo; k = Kit('vanburnt' if burn else 'van', 'v_vanburnt' if burn else 'v_van', A, burn); both = car.both
    k.body('body', both(join(S, lip(S, 0.032)))); k.tile('lining', 'trim', both(join(offset(In, -0.034).flipped())))
    k.tile('rubber', 'rubber', both(join(*[car.band(C[n], 0.022) for n in ('ws', 'win', 'bw')]))); k.tile('pits', 'dark', both(join(*[join(offset(C[n], -0.05), lip(C[n], 0.05).flipped()) for n in ('grille', 'intake')])))
    k.tile('bars', 'rubber', both(join(*[tube([(B.front(z, y) - 0.006, y, z) for z in np.linspace(0, 0.47, 7)], 0.0075, 5, squash=1.7) for y in (0.823, 0.846, 0.869, 0.892)], *[tube([(B.front(z, y) - 0.010, y, z) for z in np.linspace(0, 0.6, 7)], 0.009, 5) for y in (0.44, 0.475, 0.51)])))
    k.lamp('bowl', both(join(offset(C['head'], -0.055), lip(C['head'], 0.055).flipped())))
    if not burn:
        k.metal('reflect', both(join(*[dish((B.front(z, y) - 0.085, y, z), (1, 0, 0.35), q) for z, y, q in ((0.70, 0.865, 0.052), (0.83, 0.905, 0.045))]))); k.tile('lens', 'glass', both(offset(C['head'], 0.001)), 0.35)
        k.lamp('tail', both(join(offset(C['tail'], 0.004), lip(offset(C['tail'], 0.004), 0.014))), True)
        sh, gl, ft = car.mirror_shell(); big = np.diag([1.15, 1.55, 1.1]); at = lambda m: m.turned(big).at(1.20, 1.36, 1.075); k.tile('mirrors', 'rubber', both(join(at(sh), at(ft).at(0, -0.02, 0.02)))); k.metal('glass', both(at(gl)))
        k.tile('handles', 'rubber', join(*[fold_(car.handle().at(x, y, B.at(x, y) + 0.001), s) for x, y, s in ((0.60, 1.08, 1), (0.60, 1.08, -1), (0.33, 1.08, -1))], box((-2.278, 1.02, 0.13), (0.03, 0.05, 0.16), 0.012)))
        for sg, n, x, y in ((1, 'plate.f', 2.292, 0.60), (-1, 'plate.b', -2.272, 0.81)): k.picture(n, 0.305, 0.152, (x, y, 0), sg, 'plate', 0.493)
        k.tile('wipers', 'rubber', join(*[tube([(1.60, 1.30, z), (1.56, 1.335, z + 0.06), (1.33, 1.60, z + 0.42)], 0.0065, 5) for z in (-0.56, 0.10)]))
    sk = S; f = rows_of(sk, 0.27, 0.60, lambda v: -1.90 - v[:, 0]); f = offset(f, 0.035); k.tile('bumper', 'rubber', both(join(f, flange(f, 0.05, pick=mid))))
    k.tile('hinges', 'rubber', both(join(*[tube([(-2.215, y - 0.04, B.back(0.86, y) * 0 + 0.885), (-2.215, y + 0.04, 0.885)], 0.014, 8) for y in (0.75, 1.52, 1.85)])))
    fl = sheet_([(-2.2, 0.40, -0.93), (1.35, 0.40, -0.93), (1.35, 0.40, 0.93), (-2.2, 0.40, 0.93)], (0, 1, 0), 0.6); fire = sheet_([(1.36, 0.40, -0.9), (1.36, 0.40, 0.9), (1.36, 1.27, 0.9), (1.36, 1.27, -0.9)], (-1, 0, 0), 0.5); shelf = sheet_([(1.36, 1.275, -0.84), (1.48, 1.275, -0.62), (1.48, 1.275, 0.62), (1.36, 1.275, 0.84)], (0, 1, 0), 0.5)
    k.tile('floor', 'rubber', join(fl, offset(fl, -0.08).flipped(), fire, shelf)); w = lambda x: car.well(x) ; hold = car.ARCH, car.R; car.ARCH, car.R = ARCH, R; wl = join(w(1.46), w(-1.40)); car.ARCH, car.R = hold; k.tile('under', 'dark', both(wl))
    wall = sheet_([(0.42, 0.40, -0.93), (0.42, 0.40, 0.93), (0.42, 2.14, 0.84), (0.42, 2.14, -0.84)], (1, 0, 0), 0.6); ribs = [box((0.43, y, 0), (0.02, 0.05, 1.70), 0.006) for y in (0.8, 1.2, 1.6)] + [box((x, y, 0), (0.025, 0.03, 1.80), 0) for x, y in ((-1.9, 2.10), (-1.2, 2.12), (-0.5, 2.12))] ; k.tile('wall', 'trim', join(wall, offset(wall, -0.02).flipped(), *ribs))
    if burn: k.tile('seats', 'burnt', join(*[car.frame_seat(0.48).at(0.80, 0.78, z) for z in (0.45, -0.45)])); k.tile('board', 'burnt', join(box((1.42, 1.16, 0), (0.06, 0.16, 1.55), 0.01), tube([(1.36, 1.10, -0.75), (1.36, 1.05, 0), (1.36, 1.10, 0.75)], 0.02, 6)))
    else:
        k.tile('board', 'trim', car.board(0.83).turned(np.diag([1.0, 1.25, 1])).at(1.36, 1.24, 0)); k.tile('seats', 'cloth', join(*[car.seat(0.50).at(0.80, 0.80, z) for z in (0.45, -0.45)]), 0.5); k.tile('racks', 'dark', join(*[box((-1.2, y, 0.62), (1.9, 0.025, 0.42), 0) for y in (0.95, 1.4, 1.8)], *[beam((x, 0.42, 0.44), (x, 1.95, 0.44), 0.03, 0.03) for x in (-2.1, -1.2, -0.28)]))
    for i, (n, q) in enumerate((('ws', both(C['ws'])), ('winL', C['win']), ('winR', C['win'].mirror()), ('bwL', C['bw']), ('bwR', C['bw'].mirror()))): k.pane(n, q, 230 + i)
    export.wheel_parts(k.o, k.K, k.sheet, A, burn, r=R, wide=0.215, rim=0.212, spokes=6, round_=True); return k.o


def fold_(m, s): return m if s > 0 else m.mirror()


def export_(tex, look_=None):
    geo = geometry(); o = []; sheets = {}
    for burn in (False, True):
        px = 300 if burn else 400; v = dict(L=side(211 + burn, 1, px), R=side(221 + burn, -1, px), T=top(231 + burn, px), N=end(241 + burn, True, px), B=end(251 + burn, False, px))
        if not burn: v['N'].fire = [(-0.5, 0.95, 0.45)]; v['T'].fire = [(1.95, -0.45, 0.42)]; v['R'].fire = [(2.1, 0.85, 0.36)]
        n = 'v_vanburnt' if burn else 'v_van'; A, im = sheet(tex, n, v, (200, 198, 190), burn, 1616 if burn else 2024, px, 260, ('VAN', '')); sheets[n] = im; o += parts(A, geo, burn)
    if look_: import pickle; pickle.dump((o, sheets), open(look_, 'wb'))
    return o


import car, export
