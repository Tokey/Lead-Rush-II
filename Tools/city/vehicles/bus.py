"""The city bus, 9.86 m, of no maker, whole and out of a fire. Doors on the right (z < 0)."""
import numpy as np
from kit import *
from coach import *
from cab import outline, circle

HALF, W, R = 4.93, 1.28, 0.47; WH = ((2.95, R), (-2.65, R)); ARCH = R + 0.075
B = Body([(0.30, 4.80), (0.36, 4.86), (0.60, 4.90), (1.05, 4.90), (1.5, 4.86), (2.3, 4.76), (2.70, 4.68)], [(0.30, -4.80), (0.40, -4.86), (0.8, -4.90), (2.0, -4.90), (2.70, -4.82)],
         [(0.30, 1.22), (0.36, 1.262), (0.5, 1.275), (1.2, 1.28), (1.6, 1.272), (2.70, 1.225)], 13, 17, 2.70, 0.20, 0.055, WH, ARCH, many=360, rows=60)
Y0, Y1 = 1.27, 2.33
LW = [(-4.62, -4.0), (-3.9, -2.75), (-2.65, -1.5), (-1.4, -0.25), (-0.15, 1.0), (1.1, 2.25), (2.35, 3.45), (3.57, 4.42)]
RW = [(-4.62, -4.0), (-3.9, -2.75), (-2.65, -1.5), (-1.4, -0.84), (0.74, 1.58), (1.68, 2.52), (2.62, 3.60)]
DOORS = [(3.74, 4.60), (-0.72, 0.62)]; DY = (0.38, 2.36)
SCREEN = [(0.022, 1.10), (1.09, 1.12), (1.05, 2.28), (0.022, 2.30)]; REAR = (-0.2, 0.92, 1.52, 2.24, 0.07); SIGN = (-0.2, 0.86, 2.41, 2.67, 0.03); HEADL = (0.62, 1.10, 0.76, 0.96, 0.05); TAILL = (0.96, 1.14, 0.80, 1.34, 0.03); VENT = (-0.2, 0.74, 0.74, 1.24, 0.03)


def side(seed, sgn, px):
    v = View(-4.95, 4.95, 0.28, 2.99, px, seed); v.flip = sgn > 0; v.wheels = (2.95, -2.65); v.R = v.R; r = v.R; v.rust_low = 0.42; wins = LW if sgn > 0 else RW
    v.open = [outline([(a, Y0), (b, Y0), (b, Y1), (a, Y1)], 0.06) for a, b in wins] + [circle(x, y, ARCH) for x, y in WH] + ([outline([(a, DY[0]), (b, DY[0]), (b, DY[1]), (a, DY[1])], 0.05) for a, b in DOORS] if sgn < 0 else [])
    v.gaps = [np.array([(x, 0.32), (x, 1.22)]) for x in (-4.45, -3.9, -3.33, -2.0, -1.45, 1.05, 2.27, 3.62)] + [np.array([(-4.9, 1.215), (4.9, 1.215)]), np.array([(-4.9, 2.40), (4.9, 2.40)]), np.array([(-4.9, 0.74), (4.9, 0.74)])] + [np.array([(x, 2.40), (x, 2.68)]) for x in (-3.3, -1.45, 0.4, 2.2, 3.9)]
    if sgn > 0: v.gaps += [outline([(-4.40, 0.80), (-3.40, 0.80), (-3.40, 1.16), (-4.40, 1.16)], 0.02), outline([(1.15, 0.80), (1.55, 0.80), (1.55, 1.12), (1.15, 1.12)], 0.02)]
    v.sills = [np.array([(a, Y0), (b, Y0)]) for a, b in wins] + [np.array([(-4.8, 2.68), (4.8, 2.68)])]; v.strips = [(np.array([(-4.8, 0.70), (4.8, 0.70)]), 0.05, (22, 21, 21), 0.6)]
    v.bolts = [(x, y) for x in np.arange(-4.8, 4.8, 0.14) for y in (1.235, 0.76)]
    k = np.zeros((v.h, v.w), np.uint8); cv2 = __import__('cv2'); cv2.fillPoly(k, [v.pts([(-4.95, 0.80), (4.95, 0.80), (4.95, 1.02), (1.2, 1.02), (0.2, 1.13), (-4.95, 1.13)])], 255, cv2.LINE_AA, 4); k2 = np.zeros((v.h, v.w), np.uint8); cv2.fillPoly(k2, [v.pts([(-4.95, 1.145), (0.22, 1.145), (1.2, 1.04), (4.95, 1.04), (4.95, 1.06), (1.2, 1.06), (0.22, 1.165), (-4.95, 1.165)])], 255, cv2.LINE_AA, 4)
    t = v.text(np.zeros((v.h, v.w), np.uint8), '4416', 2.95, 1.14, 0.09, 'BarlowCondensed-SemiBold'); t = v.text(t, '4416', -4.35, 2.54, 0.13, 'BarlowCondensed-SemiBold'); w = v.text(np.zeros((v.h, v.w), np.uint8), 'CITY TRANSIT', -1.7 if sgn > 0 else -1.75, 0.965, 0.17, 'BarlowCondensed-SemiBold'); w = v.text(w, 'CROSSTOWN LOCAL', 1.6, 2.54, 0.11, 'BarlowCondensed-SemiBold')
    v.words = [(k, (26, 52, 92), 0.05), (k2, (176, 116, 26), 0.05), (t, (30, 34, 44), 0.05), (w * (v.V < 1.2), (206, 204, 196), 0.12), (w * (v.V > 1.2), (30, 34, 44), 0.08)]
    v.dents = [(r(-4.6, 4.6), r(0.4, 1.15), r(0.14, 0.42), r(0.008, 0.022)) for _ in range(16)]; v.scrapes = 22
    for _ in range(11): u, q = r(-4.5, 4.5), r(0.45, 2.5); v.shots += [(u + r(-0.4, 0.4), q + r(-0.2, 0.2)) for _ in range(int(r(3, 10)))]
    return v


def top(seed, px):
    v = View(-4.95, 4.95, -1.29, 1.29, px, seed); v.top = True; r = v.R; v.gaps = [np.array([(x, -1.2), (x, 1.2)]) for x in (-3.3, -1.45, 0.4, 2.2, 3.9)] + [outline([(0.9, -0.3), (1.6, -0.3), (1.6, 0.3), (0.9, 0.3)], 0.05), np.array([(-4.8, 1.02), (4.8, 1.02)]), np.array([(-4.8, -1.02), (4.8, -1.02)])]
    v.bolts = [(x + d, z) for x in (-3.3, -1.45, 0.4, 2.2, 3.9) for d in (-0.025, 0.025) for z in np.arange(-1.0, 1.01, 0.12)]; v.dents = [(r(-4.6, 4.6), r(-1, 1), r(0.2, 0.5), r(0.01, 0.03)) for _ in range(10)]; v.scrapes = 6
    for _ in range(6): u, q = r(-4.5, 4.5), r(-1, 1); v.shots += [(u + r(-0.4, 0.4), q + r(-0.3, 0.3)) for _ in range(int(r(2, 7)))]
    return v


def end(seed, nose, px):
    v = View(-1.30, 1.30, 0.28, 2.99, px, seed); v.flip = not nose; r = v.R; two = lambda q: [np.asarray(q), np.asarray(q) * [-1, 1]]; v.rust_low = 0.42; ol = lambda c: outline([(c[0], c[2]), (c[1], c[2]), (c[1], c[3]), (c[0], c[3])], c[4])
    if nose: v.open = two(outline(SCREEN, 0.04)) + two(ol(HEADL)) + [ol((-0.86, 0.86, 2.41, 2.67, 0.03))]; v.gaps = [np.array([(-1.25, 0.70), (1.25, 0.70)]), np.array([(-1.2, 1.06), (1.2, 1.06)])]
    else: v.open = [ol((-0.92, 0.92, 1.52, 2.24, 0.07)), ol((-0.74, 0.74, 0.74, 1.24, 0.03))] + two(ol(TAILL)); v.gaps = [ol((-0.90, 0.90, 0.68, 1.40, 0.03)), np.array([(-1.25, 2.40), (1.25, 2.40)])]
    v.sills = [np.array([(-1.05, 1.10), (1.05, 1.10)]), np.array([(-1.1, 2.68), (1.1, 2.68)])] if nose else [np.array([(-0.9, 1.52), (0.9, 1.52)]), np.array([(-1.1, 2.68), (1.1, 2.68)])]
    k = np.zeros((v.h, v.w), np.uint8); cv2 = __import__('cv2')
    if nose: cv2.fillPoly(k, [v.pts([(-1.3, 0.80), (1.3, 0.80), (1.3, 1.02), (-1.3, 1.02)])], 255, cv2.LINE_AA, 4)
    t = v.text(np.zeros((v.h, v.w), np.uint8), '4416', 0.0 if nose else 0.70, 0.91 if nose else 1.46 - 0.02, 0.10 if nose else 0.07, 'BarlowCondensed-SemiBold'); v.words = [(k, (26, 52, 92), 0.05), (t, (206, 204, 196) if nose else (30, 34, 44), 0.05)]
    v.dents = [(r(-1.1, 1.1), r(0.5, 1.4), r(0.12, 0.35), r(0.01, 0.025)) for _ in range(5)]; v.scrapes = 7
    for _ in range(3): u, q = r(-1, 1), r(0.5, 1.4); v.shots += [(u + r(-0.3, 0.3), q + r(-0.2, 0.2)) for _ in range(int(r(3, 8)))]
    return v


def leaf(w, h):
    """One leaf of a door, middle at 0, seen from +z: frame, glass."""
    b = 0.035; fr = [box((s * (w / 2 - b / 2), 0, 0), (b, h, 0.032), 0.006) for s in (-1, 1)] + [box((0, y, 0), (w - 2 * b + 0.01, t, 0.032), 0.006) for y, t in ((-h / 2 + 0.09, 0.18), (h / 2 - 0.05, 0.10), (-0.18, 0.05))] + [tube([(-w * 0.28, -0.12, -0.02), (-w * 0.28, -0.10, -0.07), (-w * 0.28, 0.45, -0.07), (-w * 0.28, 0.47, -0.02)], 0.012, 6)]
    x = w / 2 - b; g = join(*[face(quad([(-x, a, 0), (x, a, 0), (x, c, 0), (-x, c, 0)], (0, 0, 1))) for a, c in ((-h / 2 + 0.18, -0.205), (-0.155, h / 2 - 0.10))]); return join(*fr), g


def geometry():
    H = B.half(); common = dict(arch=B.wheelhouse(), ws=B.nose(pg(SCREEN)), sign=B.nose(rr(*SIGN)), head=B.nose(rr(*HEADL)), bw=B.tail(rr(*REAR)), tail=B.tail(rr(*TAILL)), vent=B.tail(rr(*VENT))); H, C = carve(H, common); S = {}
    for s, wins in ((1, LW), (-1, RW)):
        c = {f'w{i}': B.side(rr(a, b, Y0, Y1, 0.06)) for i, (a, b) in enumerate(wins)}
        if s < 0: c.update({f'd{i}': B.side(rr(a, b, DY[0], DY[1], 0.05)) for i, (a, b) in enumerate(DOORS)})
        m, p = carve(H, c); S[s] = (thin(m, 5200, 0.30), thin(m, 1700, 0.5), {k: thin(q, 30, 0.6) for k, q in p.items()})
    return S, {k: thin(q, 60 if k != 'ws' else 90, 0.4) for k, q in C.items() if k != 'arch'}


def fold(m, s): return m if s > 0 else m.mirror()


def parts(A, geo, burn):
    S, C = geo; k = Kit('busburnt' if burn else 'bus', 'v_busburnt' if burn else 'v_bus', A, burn); both = car.both
    k.body('body', join(*[fold(join(S[s][0], lip(S[s][0], 0.045)), s) for s in (1, -1)])); k.tile('lining', 'trim', join(*[fold(offset(S[s][1], -0.045).flipped(), s) for s in (1, -1)]))
    gask = [car.band(C[n], 0.028) for n in ('ws', 'bw')]; k.tile('rubber', 'rubber', join(both(join(*gask)), *[fold(car.band(q, 0.026), s) for s in (1, -1) for n, q in S[s][2].items() if n[0] == 'w']))
    # openings of the front and the back
    k.tile('pits', 'dark', both(join(offset(C['sign'], -0.05), lip(C['sign'], 0.05).flipped(), offset(C['vent'], -0.07), lip(C['vent'], 0.07).flipped(), *[car.well(0) for _ in ()])))
    k.tile('slats', 'rubber', both(join(*[box((B.back(0.3, y) + 0.006, y, 0.36), (0.045, 0.012, 0.76), 0, rot('z', 32)) for y in np.arange(0.78, 1.23, 0.045)])))
    if not burn: k.picture('sign.f', 1.66, 0.24, (B.front(0.3, 2.54) - 0.030, 2.54, 0), 1, 'sign', 0.2242)
    k.lamp('bowl', both(join(offset(C['head'], -0.06), lip(C['head'], 0.06).flipped())))
    if not burn:
        k.metal('reflect', both(join(*[dish((B.front(z, 0.86) - 0.055, 0.86, z), (1, 0, 0.12), 0.062) for z in (0.75, 0.94)]))); k.tile('lens', 'glass', both(offset(C['head'], 0.001)), 0.35)
        k.lamp('tail', both(join(offset(C['tail'], -0.012), *[disc((B.back(1.05, y) - 0.004, y, 1.05), (-1, 0, 0), 0.066) for y in (0.90, 1.07, 1.24)])), True)
    # bumpers laid over the skin
    sk = S[1][0]; f = rows_of(sk, 0.33, 0.66, lambda v: v[:, 0] - 4.25); b = rows_of(sk, 0.33, 0.66, lambda v: -4.45 - v[:, 0]); bump = [join(offset(q, 0.05), flange(offset(q, 0.05), 0.06, pick=mid)) for q in (f, b)]; k.tile('bumpers', 'rubber', both(join(*bump)))
    if not burn: k.tile('rail', 'rubber', both(join(*[box(((a + c) / 2, 0.70, W + 0.008), (c - a, 0.055, 0.03), 0.010) for a, c in ((-4.3, -3.28), (-2.02, 2.33), (3.58, 4.2))])))
    # doors: the one before stands folded open, the one behind is shut, a leaf hangs
    fr, gl, panes = [], [], {}
    for i, (a, b) in enumerate(DOORS):
        w = (b - a) / 2 - 0.012; z = -B.at((a + b) / 2, 1.0) + 0.045
        for j, (x, turn) in enumerate(((a, 68), (b, -68)) if i == 0 else ((a, 4), (b, -31))):
            m, g = leaf(w, DY[1] - DY[0] - 0.03); s = 1 if j == 0 else -1; t = rot('y', 180 + turn); hinge = lambda q: q.at(-s * w / 2, 0, 0).turned(t).at(x + s * 0.01, (DY[0] + DY[1]) / 2, z); fr.append(hinge(m)); panes[f'l{i}{j}'] = hinge(g)
    k.tile('doors', 'rubber', join(*fr[:3] if burn else fr))
    # mirrors on arms
    for s, n in ((1, 'L'), (-1, 'R')):
        if burn and s < 0: continue
        arm = tube([(4.62, 2.62, 1.12), (4.86, 2.66, 1.20), (5.02, 2.60, 1.26), (5.04, 2.46, 1.27), (5.04, 2.28, 1.27)], 0.017, 7); sh = box((5.035, 2.08, 1.27), (0.075, 0.40, 0.19), 0.032, seg=3); k.tile('mirror' + n, 'rubber', fold(join(arm, sh), s))
        if not burn: k.metal('glass' + n, fold(face(quad([(4.996, 1.905, 1.19), (4.996, 1.905, 1.35), (4.996, 2.255, 1.35), (4.996, 2.255, 1.19)], (-1, 0, 0))), s))
    if not burn: k.tile('wipers', 'rubber', join(*[join(tube([(B.front(0.5, 1.02) + 0.012, 1.04, z), (B.front(0.5, 1.3) + 0.035, 1.35, z + 0.28), (B.front(0.5, 1.7) + 0.025, 1.72, z + 0.44)], 0.008, 5), tube([(B.front(0.5, 1.4) + 0.012, 1.42, z + 0.42), (B.front(0.5, 2.0) + 0.014, 2.05, z + 0.46)], 0.007, 5)) for z in (-0.95, 0.12)]))
    # on the roof: the cooler with two fans
    rows = [ring(x, 0.85 * a, 0.095 * b, 6, 28) + [0, 3.0, 0] for x, a, b in ((-3.85, 0.86, 0.35), (-3.80, 0.95, 0.8), (-3.65, 1, 1), (-1.95, 1, 1), (-1.78, 0.95, 0.8), (-1.72, 0.86, 0.35))]
    k.body('cooler', loft(rows)); k.tile('fans', 'dark', join(*[lathe([(0.0, 0.0), (0.26, 0.0), (0.27, 0.02), (0.29, 0.02), (0.29, -0.02)], 24).turned(rot('x', -90)).at(x, 3.092, 0) for x in (-3.2, -2.35)])); k.metal('fanrings', join(*[tube([(x + q * np.cos(a), 3.118, q * np.sin(a)) for a in np.linspace(0, 2 * np.pi, 25)[:-1]], 0.004, 4, True) for x in (-3.2, -2.35) for q in (0.09, 0.17, 0.25)]))
    # inside
    fl = sheet_([(-4.78, 0.46, -1.2), (4.7, 0.46, -1.2), (4.7, 0.46, 1.2), (-4.78, 0.46, 1.2)], (0, 1, 0), 0.7); k.tile('floor', 'rubber', join(fl, offset(fl, -0.06).flipped())); hw = [box((x, 1.035, s * 0.97), (1.16, 0.03, 0.50), 0.01) for x, _ in WH for s in (1, -1)] + [box((x, 0.75, s * 0.725), (1.16, 0.58, 0.02), 0) for x, _ in WH for s in (1, -1)]; k.tile('houses', 'trim', join(*hw))
    under = join(*[loft([ring(z, ARCH + 0.02, ARCH + 0.02, 2, 22) * [1, 1, 1] for z in (0.72, 1.25)], caps=False).flipped().turned(np.array([[0, 0, 1.0], [0, 1, 0], [-1.0, 0, 0]])).at(x, R, 0) for x, _ in WH]); k.tile('under', 'dark', both(under))
    st, po = [], []
    for i in range(8):
        for s in (1, -1):
            x = -4.15 + i * 0.92
            if s < 0 and any(a - 0.35 < x < b + 0.45 for a, b in DOORS) or s > 0 and x > 3.0: continue
            up = 1.13 if any(abs(x - w) < 0.72 for w, _ in WH) else 0.88; st += [(car.frame_seat(0.40, 3, 7) if burn else light_seat(0.42)).at(x, up, s * z) for z in (0.55, 0.98)]
            if not burn: st.append(tube([(x, 0.47, s * 0.60), (x, up - 0.03, s * 0.66)], 0.022, 5))
            if i % 2 == 0: po.append(tube([(x + 0.30, 0.47, s * 0.34), (x + 0.30, 2.80, s * 0.34)], 0.017, 8))
    for s in (1, -1): po.append(tube([(-4.4, 2.10, s * 0.36), (-4.35, 2.16, s * 0.36), (2.9, 2.16, s * 0.36), (2.95, 2.10, s * 0.36)], 0.015, 7))
    po += [tube([(x, 0.47, -0.90), (x, 2.75, -0.90)], 0.017, 8) for x in (-0.80, 0.70, 3.62)]
    k.tile('seats', 'cloth', join(*st), 0.5); (k.tile if burn else (lambda n, m_, q: k.metal(n, q)))('poles', 'burnt', join(*po))
    # the driver's place
    a = np.linspace(0, 2 * np.pi, 29)[:-1]; t = rot('z', 62); hub = np.array([4.18, 1.22, 0.72]); w = tube(np.stack([0 * a, 0.235 * np.sin(a), 0.235 * np.cos(a)], 1) @ t.T + hub, 0.013, 7, True)
    k.tile('wheelrim', 'rubber', join(w, tube([hub, hub + [0.10, -0.40, 0]], 0.035, 8), *[tube([hub, hub + t @ np.array([0, 0.22 * np.sin(g), 0.22 * np.cos(g)])], 0.012, 6) for g in (0.3, 2.84, -1.57)]))
    k.tile('dash', 'trim', join(box((4.50, 1.00, 0.70), (0.42, 0.24, 1.0), 0.06), box((4.60, 0.72, 0), (0.32, 0.52, 2.26), 0.04), box((3.36, 1.05, 0.72), (0.05, 1.2, 1.05), 0.015)))
    if not burn: k.tile('driverseat', 'cloth', car.seat(0.50).at(3.70, 0.98, 0.72), 0.5); k.tile('farebox', 'dark', box((4.25, 0.95, -0.30), (0.24, 0.98, 0.24), 0.02))
    # glass
    for i, (n, q) in enumerate((('wsL', C['ws']), ('wsR', C['ws'].mirror()), ('bw', both(C['bw'])))): k.pane(n, q, 30 + i)
    for s, n in ((1, 'L'), (-1, 'R')):
        for i, (w, q) in enumerate(S[s][2].items()):
            if w[0] == 'w': k.pane(w + n, fold(q, s), 40 + i + (20 if s < 0 else 0))
    for i, (n, q) in enumerate(panes.items()): k.pane(n, q, 80 + i)
    export.wheel_parts(k.o, k.K, k.sheet, A, burn, r=R, wide=0.28, rim=0.292, spokes=8, round_=True, res=1.0); return k.o


def export_(tex, look_=None):
    geo = geometry(); o = []; sheets = {}
    for burn in (False, True):
        px = 204 if burn else 306; v = dict(L=side(111 + burn, 1, px), R=side(121 + burn, -1, px), T=top(131 + burn, px), N=end(141 + burn, True, px), B=end(151 + burn, False, px))
        if not burn: v['L'].fire = [(-4.3, 1.1, 0.8)]; v['B'].fire = [(0.7, 1.1, 0.7), (0.0, 1.35, 0.5)]; v['T'].fire = [(-4.7, 0.5, 0.8)]
        n = 'v_busburnt' if burn else 'v_bus'; A, im = sheet(tex, n, v, (196, 194, 186), burn, 2048 if burn else 3072, px, 160, ('42  CROSSTOWN', ''), beside=True); sheets[n] = im; o += parts(A, geo, burn)
    if look_: import pickle; pickle.dump((o, sheets), open(look_, 'wb'))
    return o


import car, export

