"""A box truck of 6 m, of no maker: cab, frame, box. The guard's one (olive) carries bars before its nose."""
import numpy as np
from kit import *
from coach import *
from cab import outline, circle

R = 0.40; WH = ((2.1, R),); ARCH = R + 0.07; BW = 1.13; X0, X1, B0, B1 = -2.93, 1.05, 0.84, 2.84
B = Body([(0.50, 2.90), (0.58, 2.96), (0.72, 2.985), (0.82, 2.975), (1.10, 2.955), (1.24, 2.90), (1.33, 2.78), (1.42, 2.66), (1.52, 2.57), (1.90, 2.38), (2.30, 2.16)], [(0.50, 1.20), (0.6, 1.18), (2.30, 1.18)], [(0.50, 0.94), (0.58, 0.99), (0.72, 1.01), (1.05, 1.03), (1.36, 1.015), (1.44, 0.995), (2.30, 0.885)], 4.8, 16, 2.30, 0.12, 0.04, WH, ARCH, cx=1.75, many=260, rows=70, lip=0.02)
SCREEN = [(-0.3, 1.50), (0.80, 1.49), (0.70, 2.21), (-0.3, 2.24)]; HEADL = (0.62, 0.90, 0.90, 1.09, 0.035); GRILLE = (-0.2, 0.52, 0.86, 1.13, 0.03); INTAKE = (-0.2, 0.60, 0.60, 0.70, 0.02); DOOR = [(1.40, 1.44), (2.31, 1.44), (1.99, 2.16), (1.40, 2.17)]


def side(seed, sgn, px):
    v = View(-2.98, 3.02, 0.44, 2.90, px, seed); v.flip = sgn > 0; v.wheels = (2.1, -1.75); r = v.R; v.rust_low = 0.62
    v.open = [outline(DOOR), circle(2.1, R, ARCH), np.array([(X0, B0), (X1, B0), (X1, B1), (X0, B1)])]; v.gaps = [np.array([(1.32, 0.60), (1.32, 2.24)]), np.array([(1.32, 0.60), (1.62, 0.60)]), np.array([(2.42, 0.95), (2.46, 1.20), (2.42, 1.44)]), np.array([(3.0, 0.82), (2.55, 0.80)])] + [np.array([(x, B0 + 0.10), (x, B1 - 0.10)]) for x in np.arange(X0 + 0.51, X1 - 0.2, 0.49)] + [np.array([(X0, B0 + 0.10), (X1, B0 + 0.10)]), np.array([(X0, B1 - 0.10), (X1, B1 - 0.10)])]
    v.sills = [np.array([(1.35, 1.437), (2.33, 1.437)]), np.array([(X0, B1 - 0.09), (X1, B1 - 0.09)]), np.array([(1.2, 1.36), (2.9, 1.36)])]; v.bolts = [(x + d, y) for x in np.arange(X0 + 0.51, X1 - 0.2, 0.49) for d in (-0.02, 0.02) for y in np.arange(B0 + 0.14, B1 - 0.12, 0.075)] + [(x, y) for x in np.arange(X0 + 0.04, X1, 0.075) for y in (B0 + 0.03, B0 + 0.075, B1 - 0.03, B1 - 0.075)]
    m = np.zeros((v.h, v.w), np.uint8); t = v.text(m, 'CITY RELIEF', -0.94, 2.10, 0.42, 'BarlowCondensed-SemiBold'); t = v.text(t, 'WATER  BREAD  BLANKETS', -0.94, 1.66, 0.17, 'BarlowCondensed-SemiBold'); n = v.text(m, 'UNIT 11', 1.86, 1.20, 0.075, 'BarlowCondensed-SemiBold'); st = ((v.V > 1.36) & (v.V < 1.44) & (v.U < X1 - 0.12) & (v.U > X0 + 0.12)).astype(np.uint8) * 255
    v.words = [(t, (150, 34, 26), 0.12), (n, (36, 38, 42), 0.05), (st, (150, 34, 26), 0.12)]; v.dents = [(r(-2.7, 0.8), r(0.95, 2.7), r(0.14, 0.4), r(0.01, 0.028)) for _ in range(11)] + [(r(1.4, 2.6), r(0.7, 1.3), r(0.1, 0.25), r(0.008, 0.02)) for _ in range(5)]; v.scrapes = 16
    for _ in range(9): u, q = r(-2.7, 2.6), r(0.95, 2.7); v.shots += [(u + r(-0.35, 0.35), q + r(-0.25, 0.25)) for _ in range(int(r(3, 10)))]
    return v


def top(seed, px):
    v = View(-2.98, 3.02, -1.16, 1.16, px, seed); v.top = True; r = v.R; v.gaps = [np.array([(x, -1.1), (x, 1.1)]) for x in np.arange(X0 + 0.51, X1 - 0.2, 0.98)] + [np.array([(X0, s * 1.05), (X1, s * 1.05)]) for s in (1, -1)]
    v.dents = [(r(-2.7, 0.8), r(-0.9, 0.9), r(0.2, 0.5), r(0.01, 0.035)) for _ in range(8)]; v.scrapes = 5
    for _ in range(4): u, q = r(-2.7, 2.4), r(-0.8, 0.8); v.shots += [(u + r(-0.3, 0.3), q + r(-0.3, 0.3)) for _ in range(int(r(2, 7)))]
    return v


def end(seed, nose, px):
    v = View(-1.16, 1.16, 0.44, 2.90, px, seed); v.flip = not nose; r = v.R; v.rust_low = 0.62; two = lambda q: [np.asarray(q), np.asarray(q) * [-1, 1]]; ol = lambda a, b, c, d, e: outline([(a, c), (b, c), (b, d), (a, d)], e)
    if nose: v.open = [outline([(-0.80, 1.49), (0.80, 1.49), (0.70, 2.21), (-0.70, 2.21)], 0.04), ol(-0.52, 0.52, 0.86, 1.13, 0.03)] + two(ol(0.62, 0.90, 0.90, 1.09, 0.035)); v.gaps = [np.array([(-1, 0.82), (1, 0.82)]), np.array([(-0.88, 1.17), (0, 1.19), (0.88, 1.17)]), np.array([(-0.9, 1.40), (0.9, 1.40)])]; v.sills = [np.array([(-0.8, 1.47), (0.8, 1.47)])]
    else: v.gaps = [np.array([(-1.0, y), (1.0, y)]) for y in np.arange(1.02, 2.70, 0.205)] + two(np.array([(1.02, 0.86), (1.02, 2.82)])); v.sills = [np.array([(-1, y), (1, y)]) for y in np.arange(1.02, 2.70, 0.41)]
    v.dents = [(r(-0.8, 0.8), r(0.7, 2.4), r(0.15, 0.4), r(0.01, 0.03)) for _ in range(6)]; v.scrapes = 9
    for _ in range(4): u, q = r(-0.8, 0.8), r(0.7, 2.5); v.shots += [(u + r(-0.3, 0.3), q + r(-0.2, 0.2)) for _ in range(int(r(2, 8)))]
    return v


def dent(v):
    """The walls of the box: blown out a little between the posts, and hit twice."""
    v = v.copy(); a = np.exp(-((v[:, 0] + 1.3) ** 2 + (v[:, 1] - 1.7) ** 2) / 0.35) * (v[:, 2] > 0) + 0.7 * np.exp(-((v[:, 0] - 0.2) ** 2 + (v[:, 1] - 1.2) ** 2) / 0.22) * (v[:, 2] < 0); k = np.abs(v[:, 2]) > 1.05; v[:, 2] -= np.sign(v[:, 2]) * k * (0.17 * a + 0.006 * (np.cos((v[:, 0] - X0 - 0.02) / 0.49 * 2 * np.pi) - 1)); return v


def geometry():
    H = B.half(); H, C = carve(H, dict(arch=B.wheelhouse(), ws=B.nose(pg(SCREEN, 0.045)), head=B.nose(rr(*HEADL)), grille=B.nose(rr(*GRILLE)), intake=B.nose(rr(*INTAKE)), win=B.side(pg(DOOR, 0.035)))); return thin(H, 4200, 0.25), thin(H, 1100, 0.4), {k: thin(q, 110 if k == 'ws' else 60, 0.3) for k, q in C.items() if k != 'arch'}


def parts(A, geo):
    S, In, C = geo; k = Kit('truck', 'v_truck', A, False); both = car.both; xs, ys = np.linspace(X0, X1, 27), np.linspace(B0, B1, 14)
    g = lambda P: P; wall = np.stack(np.meshgrid(xs, ys, indexing='ij') + [np.full((27, 14), BW)], -1) if False else np.stack([*np.meshgrid(xs, ys, indexing='ij'), np.full((27, 14), BW)], -1); L = face_to(grid(wall), (0, 0, 1)); walls = join(L, L.mirror()); inner = offset(walls, -0.03).flipped()
    zs = np.linspace(-BW, BW, 12); roof = face_to(grid(np.stack([*(q := np.meshgrid(xs[::2], zs, indexing='ij'))[:1], B1 + 0.025 * np.cos(q[1] / BW * np.pi / 2), q[1]], -1)), (0, 1, 0)); front = face_to(grid(np.stack([np.full((12, 8), X1), *np.meshgrid(ys[[0, 2, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13]], np.linspace(-BW, BW, 8), indexing='ij')], -1)), (1, 0, 0))
    k.body('body', join(both(join(S, lip(S, 0.032))), walls.moved(dent), roof, front)); k.tile('lining', 'trim', join(both(offset(In, -0.034).flipped()), inner.moved(dent), offset(roof, -0.03).flipped()))
    # posts, rails, corner irons
    ir = [box(((X0 + X1) / 2, y, s * (BW + 0.004)), (X1 - X0 + 0.03, h, 0.045), 0.012) for y, h in ((B0 + 0.015, 0.10), (B1 - 0.02, 0.09)) for s in (1, -1)] + [box((x, (B0 + B1) / 2, s * (BW + 0.002)), (0.055, B1 - B0, 0.05), 0.014) for x in (X0 + 0.02, X1 - 0.01) for s in (1, -1)] + [box((X0 - 0.005, y, 0), (0.07, 0.09, 2 * BW), 0.012) for y in (B0 - 0.01, B1 - 0.04)]
    k.metal('irons', join(*ir)); rib = [box((x, (B0 + B1) / 2, s * (BW + 0.006)), (0.05, B1 - B0 - 0.2, 0.02), 0) for x in np.arange(X0 + 0.51, X1 - 0.2, 0.49) for s in (1, -1)]; k.body('ribs', join(*[refine_y(q).moved(dent) for q in rib]))
    # the roller door: slats, stuck a little open at one side
    y = np.linspace(B0 + 0.22, B1 - 0.06, 74); pr = -0.016 * np.abs(np.sin((y - B0) / 0.205 * np.pi)) ** 0.5; D = np.stack([np.repeat((X0 - 0.012 + pr)[:, None], 9, 1), np.repeat(y[:, None], 9, 1), np.repeat(np.linspace(-1.03, 1.03, 9)[None], 74, 0)], -1); D[..., 1] += 0.05 * (D[..., 2] / 1.03) * (1 - (y[:, None] - B0) / 2); D[..., 0] += 0.05 * np.exp(-((D[..., 1] - 1.4) ** 2 + (D[..., 2] - 0.3) ** 2) / 0.12)
    dr = face_to(grid(D), (-1, 0, 0)); k.body('door', join(dr, box((X0 - 0.03, B0 + 0.23, 0), (0.05, 0.07, 2.04), 0.012, rot('x', 2.8)))); k.tile('doorback', 'dark', join(offset(dr, -0.01).flipped(), face(quad([(X0, B0 + 0.01, -BW), (X1, B0 + 0.01, -BW), (X1, B0 + 0.01, BW), (X0, B0 + 0.01, BW)], (0, 1, 0))), face(quad([(X0, B0 - 0.03, -BW), (X1, B0 - 0.03, -BW), (X1, B0 - 0.03, BW), (X0, B0 - 0.03, BW)], (0, -1, 0)))))
    # frame, tanks, axles, flaps, steps, bumpers
    fr = [box((-0.2, 0.66, z), (5.4, 0.20, 0.07), 0.01) for z in (-0.42, 0.42)] + [box((x, 0.66, 0), (0.08, 0.14, 0.84), 0.01) for x in (-2.7, -1.2, 0.2, 1.5)] + [box((x, 0.79, 0), (0.07, 0.09, 2.2), 0.01) for x in np.arange(X0 + 0.15, X1, 0.62)] + [tube([(x, R, -0.9), (x, R, 0.9)], 0.055, 8) for x in (2.1, -1.75)] + [box((x, 0.50, z), (1.1, 0.05, 0.07), 0.01) for x in (2.1, -1.75) for z in (0.48, -0.48)]
    k.tile('frame', 'dark', join(*fr)); tk = lathe([(0, -0.47), (0.19, -0.47), (0.21, -0.45), (0.21, -0.45), (0.21, 0.45), (0.21, 0.45), (0.19, 0.47), (0, 0.47)], 20).turned(np.array([[0, 0, 1.0], [0, 1, 0], [-1.0, 0, 0]])); k.metal('tank', join(tk.at(0.22, 0.56, 0.84), tk.turned(np.diag([0.7, 1, 1])).at(0.05, 0.56, -0.84)))
    st = [tube([(0.22 + d, 0.56 + 0.217 * np.sin(a), s * 0.84 + 0.217 * np.cos(a)) for a in np.linspace(0, 6.283, 17)[:-1]], 0.012, 4, True) for d in (-0.25, 0.25) for s in (1, -1)]; flap = [box((-2.32, 0.38, s * 0.90), (0.012, 0.52, 0.40), 0, rot('z', 4)) for s in (1, -1)]; steps = [box((1.52, y, s * z), (0.46, 0.035, 0.20), 0.008) for y, z in ((0.42, 0.95), (0.62, 0.93)) for s in (1, -1)]
    k.tile('rubbers', 'rubber', join(*st, *flap, *steps, both(join(*[car.band(C[n], 0.022) for n in ('ws', 'win')])), both(join(*[tube([(-1.75 + 0.50 * np.cos(a), R + 0.50 * np.sin(a), z) for a in np.linspace(0.35, 2.8, 12)], 0.012, 4) for z in (0.72, 1.08)]))))
    w = np.linspace(0.30, 2.84, 13); fender = np.stack([np.stack([-1.75 + 0.50 * np.cos(w), R + 0.50 * np.sin(w), np.full(13, z)], 1) for z in (0.72, 1.08)]); f = grid(fender); f = f if f.n[:, 1].sum() > 0 else f.flipped(); k.tile('fenders', 'trim', both(join(f, offset(f, -0.006).flipped())))
    bump = [box((X0 - 0.05, 0.54, 0), (0.10, 0.12, 2.1), 0.02)] + [box((X0 + 0.02, 0.66, z), (0.06, 0.22, 0.06), 0.01) for z in (-0.6, 0.6)]; k.metal('underride', join(*bump)); sk = rows_of(S, 0.53, 0.80, lambda v: v[:, 0] - 2.42); sk = offset(sk, 0.055); k.tile('bumper', 'rubber', both(join(sk, flange(sk, 0.07, pick=mid))))
    pits = both(join(*[join(offset(C[n], -0.05), lip(C[n], 0.05).flipped()) for n in ('grille',)])); hold = car.ARCH, car.R; car.ARCH, car.R = ARCH, R; wl = both(car.well(2.1)); car.ARCH, car.R = hold; k.tile('pits', 'dark', join(pits, wl))
    k.metal('grille.', both(join(*[tube([(B.front(z, y) - 0.008, y, z) for z in np.linspace(0, 0.52, 6)], 0.011, 6, squash=1.5) for y in (0.90, 0.95, 1.0, 1.05, 1.10)])))
    k.lamp('bowl', both(join(offset(C['head'], -0.06), lip(C['head'], 0.06).flipped()))); k.metal('reflect', both(dish((B.front(0.76, 0.995) - 0.06, 0.995, 0.76), (1, 0, 0.1), 0.072))); k.tile('lens', 'glass', both(offset(C['head'], 0.001)), 0.35)
    k.lamp('tail', both(join(box((X0 - 0.11, 0.54, 0.86), (0.03, 0.085, 0.24), 0.012), *[disc((X0 - 0.045, 2.74, z), (-1, 0, 0), 0.03, 0.02, 10) for z in (0.25, 0.9)])), True)
    k.tile('mirrors', 'rubber', both(join(tube([(2.34, 2.10, 0.92), (2.44, 2.16, 1.14), (2.46, 2.10, 1.21), (2.46, 1.52, 1.21), (2.44, 1.47, 1.14), (2.42, 1.44, 1.01)], 0.013, 6), box((2.46, 1.84, 1.22), (0.065, 0.40, 0.19), 0.028, seg=3), box((2.46, 1.55, 1.22), (0.06, 0.13, 0.17), 0.028)))); k.metal('mglass', both(join(*[face(quad([(2.426, a, 1.14), (2.426, a, 1.30), (2.426, b, 1.30), (2.426, b, 1.14)], (-1, 0, 0))) for a, b in ((1.665, 2.015), (1.505, 1.595))])))
    k.tile('small', 'rubber', join(*[fold_(car.handle().at(1.46, 1.27, B.at(1.46, 1.27) + 0.001), s) for s in (1, -1)], *[tube([(2.72, 1.43, z), (2.67, 1.47, z + 0.05), (2.44, 1.80, z + 0.42)], 0.0065, 5) for z in (-0.60, 0.10)], both(tube([(1.28, 1.3, 1.03), (1.24, 1.34, 1.07), (1.24, 2.0, 1.02), (1.27, 2.05, 0.95)], 0.012, 6))))
    for sg, n, x, y in ((1, 'plate.f', 3.045, 0.68), (-1, 'plate.b', X0 - 0.105, 0.54)): k.picture(n, 0.305, 0.152, (x, y, 0), sg, 'plate', 0.493)
    k.body('air', loft([ring(x, 0.42 * a, 0.12 * b, 4, 20) + [0, 2.50, 0] for x, a, b in ((1.42, 0.85, 0.5), (1.46, 0.97, 0.9), (1.75, 1, 1), (2.0, 0.9, 0.6), (2.06, 0.75, 0.3))]))
    fl = sheet_([(1.2, 0.62, -0.95), (2.6, 0.62, -0.95), (2.6, 0.62, 0.95), (1.2, 0.62, 0.95)], (0, 1, 0), 0.6); fire = sheet_([(2.44, 0.62, -0.9), (2.44, 0.62, 0.9), (2.44, 1.42, 0.9), (2.44, 1.42, -0.9)], (-1, 0, 0), 0.6); k.tile('floor', 'rubber', join(fl, offset(fl, -0.05).flipped(), fire)); k.tile('board', 'trim', car.board(0.84).turned(np.diag([1.0, 1.2, 1])).at(2.44, 1.41, 0)); k.tile('seats', 'cloth', join(car.seat(0.50).at(1.82, 0.98, 0.48), car.seat(0.88, True).at(1.80, 0.98, -0.32)), 0.5)
    g = [tube([(3.04, 0.55, z), (3.10, 0.80, z), (3.10, 1.18, z), (2.98, 1.44, z)], 0.028, 8) for z in (-0.80, -0.30, 0.30, 0.80)] + [tube([(3.07, y, -0.92), (3.12, y, -0.8), (3.12, y, 0.8), (3.07, y, 0.92)], 0.026, 8) for y in (0.82, 1.17)] + [box((3.08, 0.60, 0), (0.05, 0.22, 2.0), 0.012)]; k.body('guard', join(*g))
    for i, (n, q) in enumerate((('ws', both(C['ws'])), ('winL', C['win']), ('winR', C['win'].mirror()))): k.pane(n, q, 330 + i)
    export.wheel_parts(k.o, k.K, k.sheet, A, False, r=R, wide=0.25, rim=0.245, spokes=8, round_=True); return k.o


def fold_(m, s): return m if s > 0 else m.mirror()
def face_to(m, w):
    m = m if (m.n @ np.asarray(w, float)).sum() > 0 else m.flipped(); return m
def refine_y(m): return export.refine3(m, 0.45)


def export_(tex, look_=None):
    px = 336; v = dict(L=side(311, 1, px), R=side(321, -1, px), T=top(331, px), N=end(341, True, px), B=end(351, False, px)); v['N'].fire = [(-0.55, 1.15, 0.5)]; v['R'].fire = [(2.6, 1.1, 0.5), (-2.6, 1.2, 0.5)]
    A, im = sheet(tex, 'v_truck', v, (200, 198, 188), False, 2024, px, 360, ('TRUCK', '')); o = parts(A, geometry())
    if look_: import pickle; pickle.dump((o, dict(v_truck=im)), open(look_, 'wb'))
    return o


import car, export
