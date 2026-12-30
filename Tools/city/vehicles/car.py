"""The cab: a long American sedan of about 2010, of no maker. Shape only; what is painted on it is in paint.py."""
import numpy as np
from kit import *

HALF, HALFW, WF, WR, R, SILL = 2.39, 0.945, 1.46, -1.42, 0.335, 0.215
ARCH = R + 0.052
Yc = smooth([-2.33, -2.25, -2.0, -1.55, 1.02, 1.6, 2.0, 2.15, 2.24], [1.012, 1.045, 1.062, 1.06, 0.968, 0.915, 0.862, 0.825, 0.785])
Ye = smooth([-2.33, -2.2, -1.6, -1.0, 0.0, 1.0, 1.6, 2.0, 2.24], [0.975, 0.995, 0.988, 0.965, 0.936, 0.902, 0.856, 0.808, 0.765])
Yroof = smooth([-1.10, -0.9, -0.3, 0.15, 0.45], [1.392, 1.432, 1.468, 1.448, 1.398])
Yrail = smooth([-1.10, -0.8, -0.2, 0.2, 0.45], [1.352, 1.382, 1.398, 1.385, 1.352])
side_o = smooth([0.15, 0.215, 0.27, 0.36, 0.55, 0.69, 0.735, 0.775, 0.86, 0.95, 1.0], [0.09, 0.058, 0.022, 0.012, 0.0, 0.0, 0.004, 0.017, 0.022, 0.036, 0.045])
front_o = smooth([0.15, 0.2, 0.27, 0.38, 0.50, 0.545, 0.575, 0.68, 0.74, 0.79], [0.13, 0.08, 0.022, 0.0, 0.006, 0.02, 0.045, 0.062, 0.095, 0.15])
rear_o = smooth([0.15, 0.24, 0.32, 0.42, 0.55, 0.60, 0.63, 0.85, 0.97, 1.02], [0.14, 0.09, 0.02, 0.0, 0.006, 0.02, 0.045, 0.055, 0.07, 0.10])


def loop(cx, a, b, nf, nr, many, start=0.0):
    """Half outline from the middle of the nose over the left side to the middle of the tail: x, z, outward, way along it."""
    q = np.linspace(0, np.pi, 20001); c, s = np.cos(q), np.sin(q); e = np.where(c > 0, 2 / nf, 2 / nr); x = cx + a * np.sign(c) * np.abs(c) ** e; z = b * np.abs(s) ** e
    z[-1] = 0; l = np.r_[0, np.cumsum(np.hypot(np.diff(x), np.diff(z)))]; at = np.linspace(0, l[-1], many) if np.isscalar(many) else many * l[-1]
    x, z = np.interp(at, l, x), np.interp(at, l, z); tx, tz = np.gradient(x), np.gradient(z); k = np.hypot(tx, tz); o = np.stack([tz / k * -1, tx / k], 1) * -1
    o[0] = (1, 0); o[-1] = (-1, 0); return x, z, o, at


# the outlines of the house at its foot and at the roof: middle, half length, half width, roundness before and behind; edge of the roof round this much
FOOT, HEAD_RAIL, ROOF_IN, SCREEN_X, BACK_X = (-0.27, 1.36, 0.805, 3.0, 3.6), (-0.305, 0.70, 0.615, 3.4, 4.0), 0.075, 0.2, -0.8
NOSE_N, TAIL_N, LIP = 3.3, 4.2, 0.016
CABIN = (-1.62, 1.12); FAN = (0.45, 0.55); DECK_FLAT = (1.95, 2.15, -2.02, -2.24); ROOF_FLAT = (0.02, 0.2, -0.65, -0.85); WFADE = (1.85, 2.24); RFADE = (-1.95, -2.26)
P_MANY = 340


lx, lz, lo, lp = loop(0, HALF, HALFW, NOSE_N, TAIL_N, P_MANY)
LONG = lp[-1]


def again():
    """After a change of the numbers above."""
    global lx, lz, lo, lp, LONG
    lx, lz, lo, lp = loop(0, HALF, HALFW, NOSE_N, TAIL_N, P_MANY); LONG = lp[-1]


def step(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


def side_at(x, y):
    """Half width of the body side at a place (for what is stuck on it)."""
    i = np.argmin(np.abs(lx - x) + (lz < 0.5) * 9); return lz[i] - side_o(y) - 0.0


def lower():
    wf, wr = step(*WFADE, lx), step(*RFADE, lx)
    top = Ye(np.clip(lx, -HALF + 0.08, HALF - 0.19)) - 0.028; bot = SILL - 0.02 * wf + 0.07 * wr
    rows = np.linspace(0, 1, 46); P = np.zeros((P_MANY, len(rows) + 6, 3)); q = np.zeros((P_MANY, len(rows) + 6, 2))
    for i in range(P_MANY):
        y = bot[i] + (top[i] - bot[i]) * rows; o = (1 - wf[i] - wr[i]) * side_o(y) + wf[i] * front_o(y) + wr[i] * rear_o(y)
        # round lip over the wheels
        if wf[i] + wr[i] < 0.9:
            for w in (WF, WR): d = np.hypot(lx[i] - w, y - R) - ARCH; o = o - LIP * np.exp(-np.clip(d, 0, 9) / 0.035) * (d > -0.03) * (1 - wf[i] - wr[i])
        P[i, :len(rows), 0] = lx[i] - lo[i, 0] * o; P[i, :len(rows), 1] = y; P[i, :len(rows), 2] = np.maximum(0, lz[i] - lo[i, 1] * o)
        e = P[i, len(rows) - 1]; r = 0.045
        for k in range(6):
            a = (k + 1) / 6 * np.pi / 2; g = r * (1 - np.cos(a)); P[i, len(rows) + k] = (e[0] - lo[i, 0] * r * np.sin(a) ** 1.0 * (1 - np.cos(a)) ** 0.6, e[1] + 0.028 * np.sin(a), max(0, e[2] - lo[i, 1] * r * (1 - np.cos(a)) ** 0.8))
        q[i, :, 0] = lp[i]; q[i, :, 1] = P[i, :, 1]
    P[0, :, 2] = 0; P[-1, :, 2] = 0
    return P, q


def deck_y(x, z, ex, ez):
    w = np.interp(x, ex[::-1], ez[::-1]); t = np.clip(np.abs(z) / np.maximum(w, 0.02), 0, 1); yc, ye = Yc(x), Ye(x)
    y = yc - (yc - ye) * t ** 3.2
    # the bonnet: two soft folds
    f = step(1.0, 1.25, x) * (1 - step(1.95, 2.2, x)); return y + 0.007 * f * (step(0.60, 0.68, t) * (1 - step(0.72, 0.95, t)) - 0.6 * np.exp(-((t - 0.60) / 0.05) ** 2))


def body():
    """High half: skin (side, nose, tail), deck, house, roof."""
    P, q = lower(); skin = grid(P, p=q); E = P[:, -1]
    ex, ez = E[:, 0], E[:, 2]; order = np.argsort(ex); X, Z = ex[order], ez[order]
    def D(x, z): return deck_y(x, z, X[::-1], Z[::-1])
    fx, rx = ex.max(), ex.min(); cx = np.clip(ex, rx + FAN[0], fx - FAN[1]); rows = np.linspace(0, 1, 44); G = np.zeros((P_MANY, 44, 3))
    for i in range(P_MANY): x = E[i, 0] + (cx[i] - E[i, 0]) * rows; z = E[i, 2] * (1 - rows); g = step(*DECK_FLAT[:2], x) + step(*DECK_FLAT[2:], x); y = D(x, z); y = np.where(rows == 0, E[i, 1], E[i, 1] + (y - E[i, 1]) * (1 - g + g * step(0, 0.3, rows))); G[i] = np.stack([x, y, z], 1)
    deck = grid(G)
    # the house
    u = np.linspace(0, 1, P_MANY); bx, bz, _, bl = loop(*FOOT, P_MANY); a = bl / bl[-1]; tx, tz, to, _ = loop(*HEAD_RAIL, P_MANY)
    ty = Yrail(tx); by = D(bx, bz) - 0.012; v = np.linspace(0, 1, 40); H = np.zeros((P_MANY, 40, 3)); hq = np.zeros((P_MANY, 40, 2))
    for i in range(P_MANY):
        b, t = np.array([bx[i], by[i], bz[i]]), np.array([tx[i], ty[i], tz[i]]); m = (b + t) / 2 + np.array([to[i, 0] * 0.030, 0.03, to[i, 1] * 0.026])
        c = 2 * m - (b + t) / 2; H[i] = np.outer((1 - v) ** 2, b) + np.outer(2 * v * (1 - v), c) + np.outer(v ** 2, t); l = np.linalg.norm(t - b); hq[i, :, 0] = a[i]; hq[i, :, 1] = v * l
    H[0, :, 2] = H[-1, :, 2] = 0; house = grid(H, p=hq)
    # roof: round edge, then a crown
    rxx = tx - to[:, 0] * ROOF_IN; rz = np.maximum(0, tz - to[:, 1] * ROOF_IN); rows = np.linspace(0, 1, 26); cx = np.clip(rxx, rxx.min() + 0.35, rxx.max() - 0.35); K = np.zeros((P_MANY, 31, 3))
    ordr = np.argsort(rxx)
    def Rf(x, z): w = np.interp(x, rxx[ordr], rz[ordr]); t = np.clip(z / np.maximum(w, 0.02), 0, 1); return Yroof(x) - (Yroof(x) - Yrail(x) - 0.024) * t ** 2.6
    for i in range(P_MANY):
        e = np.array([rxx[i], 0, rz[i]]); e[1] = Yrail(rxx[i]) + 0.024; s = H[i, -1]; w = s + (H[i, -1] - H[i, -2]) / np.linalg.norm(H[i, -1] - H[i, -2]) * 0.032
        for k in range(5): g = k / 5; K[i, k] = (1 - g) ** 2 * s + 2 * g * (1 - g) * w + g * g * e
        x = e[0] + (cx[i] - e[0]) * rows; z = e[2] * (1 - rows); top = Yroof(cx[i]) if abs(cx[i] - e[0]) > 0.01 else None; y = Rf(x, z); g = step(*ROOF_FLAT[:2], x) + step(*ROOF_FLAT[2:], x); y = y * (1 - g) + g * (e[1] + (Yroof(x) - e[1]) * step(-0.25, 0.75, rows) * (1 - (z / 0.6) ** 2 * 0.6) - (Yroof(x) - e[1]) * step(-0.25, 0.75, 0) * (1 - (e[2] / 0.6) ** 2 * 0.6) * (1 - rows)); K[i, 5:] = np.stack([x, y, z], 1)
    K[0, :, 2] = K[-1, :, 2] = 0; roof = grid(K)
    return out(skin), out(deck), out(house), out(roof), D


def out(m):
    c = np.array([0, 0.6, 0]); s = (m.n * (m.v - c)).sum(1); return m if s.sum() > 0 else m.flipped()


# ---------------------------------------------------------------- what is cut out of it (positive: gone)

HEAD = [(0.50, 0.592), (1.07, 0.638), (1.17, 0.735), (0.53, 0.708)]
TAIL = [(0.44, 0.745), (1.10, 0.755), (1.16, 0.885), (0.46, 0.905)]
FRONTWIN = [(0.70, 0.962), (0.165, 1.340), (-0.205, 1.360), (-0.205, 0.968)]
REARWIN = [(-0.30, 0.970), (-0.30, 1.360), (-0.80, 1.338), (-1.19, 1.035), (-1.19, 0.990)]
GRILLE, BARS, INTAKE = (-0.45, 0.45, 0.592, 0.700), (0.612, 0.634, 0.656, 0.678), [(-0.6, 0.262), (0.60, 0.262), (0.54, 0.362), (-0.54, 0.362)]
DISHES = ((0.66, 0.655, 0.05), (0.92, 0.682, 0.043)); HOODBOX = (1.075, 2.155, [1.0, 1.6, 2.0, 2.2], [0.775, 0.76, 0.70, 0.60])
SCREEN = [(-0.69, 0.045), (0.69, 0.045), (0.505, 0.775), (-0.505, 0.775)]
BACK = [(-0.68, 0.075), (0.68, 0.075), (0.52, 0.64), (-0.52, 0.64)]
def d_arch(m): return np.maximum(ARCH - np.hypot(m.v[:, 0] - WF, m.v[:, 1] - R), ARCH - np.hypot(m.v[:, 0] - WR, m.v[:, 1] - R))
def d_head(m): return poly(m.p[:, 0], m.p[:, 1], HEAD, 0.022)
def d_grille(m): return rrect(m.p[:, 0], m.p[:, 1], *GRILLE, 0.025)
def d_intake(m): return poly(m.p[:, 0], m.p[:, 1], INTAKE, 0.02)
def d_tail(m): return poly(LONG - m.p[:, 0], m.p[:, 1], TAIL, 0.022)
def d_side(k): return lambda m: np.where((m.p[:, 0] > 0.12) & (m.p[:, 0] < 0.93) & (m.v[:, 2] > HEAD_RAIL[2] * 0.57), poly(m.v[:, 0], m.v[:, 1], k, 0.03), -1.0)
def d_screen(m): return np.where(m.v[:, 0] > SCREEN_X, poly(m.v[:, 2], m.p[:, 1], SCREEN, 0.045), -1.0)
def d_back(m): return np.where(m.v[:, 0] < BACK_X, poly(m.v[:, 2], m.p[:, 1], BACK, 0.045), -1.0)
def d_hood(m):
    x, z = m.v[:, 0], m.v[:, 2]; edge = np.interp(x, *HOODBOX[2:]); return np.minimum(np.minimum(edge - z, x - HOODBOX[0] - 0.06 * (z / 0.75) ** 2 * -1), HOODBOX[1] - 0.11 * (z / 0.7) ** 2 - x)
def d_under(m):      # what lies below the house: nobody sees it
    x, z = m.v[:, 0] - FOOT[0], m.v[:, 2]; e = np.where(x > 0, FOOT[3], FOOT[4]); return 1 - ((np.abs(x) / (FOOT[1] - 0.07)) ** e + (np.abs(z) / (FOOT[2] - 0.06)) ** e)


def both(m): return join(m, m.mirror())


def tunnel(m, mat):
    """The inner side of a skin."""
    return offset(m, -0.03).flipped()


def make(res=1.0, inside=True, rest=None):
    """name -> (mesh, material word). Paint parts carry 'paint'."""
    skin, deck, house, roof, D = body(); parts = {}; panes = {}
    skin, _ = cut(skin, lambda m: -d_arch(m)); skin, head = cut(skin, lambda m: -d_head(m)); skin, grille = cut(skin, lambda m: -d_grille(m)); skin, intake = cut(skin, lambda m: -d_intake(m)); skin, tail = cut(skin, lambda m: -d_tail(m))
    deck, hood = cut(deck, lambda m: -d_hood(m) - 0.0022); hood, _ = cut(hood, lambda m: d_hood(m) - 0.0022); deck, _ = cut(deck, lambda m: -d_under(m))
    house, fw = cut(house, lambda m: -d_side(FRONTWIN)(m)); house, rw = cut(house, lambda m: -d_side(REARWIN)(m)); house, ws = cut(house, lambda m: -d_screen(m)); house, bw = cut(house, lambda m: -d_back(m))
    mid = lambda v: np.abs(v[:, 2]) < 1e-5; seam = lambda v: mid(v)
    T = lambda m, n, l=0.11: thin(m, int(n * res), l if callable(l) else l / min(1, res) ** 0.5)
    skin = T(skin, 4200, lambda p: 0.075 if p[0] > 1.3 else 0.13); deck = T(deck, 700, 0.12); hood = T(hood, 900, 0.085); house = T(house, 1200); roof = T(roof, 620, 0.12)
    grille, intake, head, tail = T(grille, 60), T(intake, 60), T(head, 200), T(tail, 200); fw, rw, ws, bw = T(fw, 90), T(rw, 90), T(ws, 220, 0.12), T(bw, 160, 0.12)
    notmid = lambda a: abs(a[2]) > 1e-4; low = lambda a: a[1] > 0.3 or abs(np.hypot(a[0] - WF, a[1] - R) - ARCH) < 0.02 or abs(np.hypot(a[0] - WR, a[1] - R) - ARCH) < 0.02
    lip = lambda m, d, f=None: flange(m, d, pick=lambda a: notmid(a) and (f is None or f(a)))
    topedge = lambda a: a[1] < Ye(a[0]) - 0.045       # not where skin and deck meet
    parts['paint'] = join(skin, lip(skin, 0.03, topedge), deck, lip(deck, 0.02, lambda a: a[0] > HOODBOX[0] - 0.08 and a[2] < 0.9 and d_hood(Mesh([a], np.zeros((0, 3), int), [[0, 1, 0]]))[0] > -0.007), house, lip(house, 0.028, lambda a: a[1] > D(np.array([a[0]]), np.array([a[2]]))[0] + 0.02 and a[1] < Yrail(a[0]) - 0.012), roof)
    parts['hood'] = join(hood, lip(hood, 0.022), offset(hood, -0.022).flipped())
    # dark pits behind the grille and the air inlet, bars before them
    parts['dark'] = join(offset(grille, -0.05), lip(grille, 0.05).flipped(), offset(intake, -0.06), lip(intake, 0.06).flipped())
    gw = GRILLE[1]; gx = lambda z, y: np.interp(z, lz[:P_MANY // 3], lx[:P_MANY // 3]) - front_o(y) - 0.012; bars = [tube([(gx(z, y), y, z) for z in np.linspace(0, gw, 9)], 0.006, 5, squash=1.6) for y in BARS]; parts['chrome'] = join(*bars)
    # head lamp: bowl, two reflectors, clear cover
    parts['bowl'] = join(offset(head, -0.055), lip(head, 0.055).flipped())
    def dish(k, y, r): c = np.array([lx[k], y, lz[k]]) - np.array([lo[k, 0], 0, lo[k, 1]]) * 0.10 + [0.0, 0, 0]; f = np.array([0.93, 0, 0.36]); f /= np.linalg.norm(f); s = np.cross([0, 1.0, 0], f); return lathe([(0, 0), (r * 0.18, 0.0), (r * 0.6, 0.012), (r * 0.9, 0.035), (r, 0.05), (r, 0.05), (r * 1.09, 0.05)], 20).flipped().turned(np.stack([s, [0, 1.0, 0], f], 1)).at(*c)
    parts['mirror'] = join(*[dish(int(np.argmax(lp > a)), y, q) for a, y, q in DISHES])
    parts['lens'] = offset(head, 0.001); parts['tail'] = join(offset(tail, 0.002), lip(offset(tail, 0.002), 0.01))
    for n, m in (('ws', ws), ('bw', bw), ('fw', fw), ('rw', rw)): panes[n] = m
    # gaskets: a black band round every pane
    parts['rubber'] = join(*[Mesh(m.v, m.t, m.n, m.p) for m in (band(fw, 0.016), band(rw, 0.016), band(ws, 0.02), band(bw, 0.02))])
    if not inside: return parts, panes, D
    if rest: return rest(parts, panes, D, skin, deck, house, roof)
    cab = cut(skin, lambda m: np.minimum(np.minimum(m.v[:, 0] - CABIN[0], CABIN[1] - m.v[:, 0]), m.v[:, 1] - SILL - 0.045))[0]
    # a door card seen from inside: cloth, an arm rest, a pull
    card = T(offset(cab, -0.055), 700, 0.3).flipped(); parts['trim'] = join(card, T(offset(house, -0.026), 700, 0.3).flipped(), T(offset(roof, -0.03), 260, 0.3).flipped())
    k = side_at(0.3, 0.7)
    for x0, x1 in ((-0.12, 0.62), (-1.02, -0.42)): parts['trim'] = join(parts['trim'], box(((x0 + x1) / 2, 0.66, k - 0.085), (x1 - x0, 0.055, 0.075), 0.022), box(((x0 + x1) / 2, 0.40, k - 0.075), (x1 - x0, 0.12, 0.04), 0.018))
    # side members and wells
    parts['under'] = join(*[well(w) for w in (WF, WR)], face(plate([(-2.2, 0.27, 0), (2.1, 0.24, 0), (2.1, 0.24, 0.82), (-2.2, 0.27, 0.82)], (0, -1, 0))), face(plate([(-1.62, 0.29, 0), (1.14, 0.29, 0), (1.14, 0.29, 0.88), (-1.62, 0.29, 0.88)], (0, 1, 0))))
    parts['trim'] = join(parts['trim'], refine(face(plate([(-1.60, 0.985, 0), (-1.12, 0.955, 0), (-1.12, 0.955, 0.76), (-1.60, 0.985, 0.62)], (0, 1, 0))), 0.2), refine(face(plate([(1.10, 0.29, 0), (1.10, 0.95, 0), (1.10, 0.95, 0.76), (1.10, 0.29, 0.86)], (-1, 0, 0))), 0.25))
    return parts, panes, D


def plate(q, n): return Mesh(q, [[0, 1, 2], [0, 2, 3]], np.tile(np.asarray(n, float), (4, 1)))


def well(x):
    a = np.linspace(-0.25, np.pi + 0.25, 15); r = ARCH + 0.02; P = np.stack([np.stack([x + r * np.cos(a), np.maximum(0.23, R + r * np.sin(a)), np.full(15, z)], 1) for z in (0.55, 0.90)]); m = grid(P); c = np.array([x, R, 0.7])
    m = m if (m.n * (c - m.v)).sum() > 0 else m.flipped(); d = np.vstack([[x, R, 0.55], P[0]]); back = Mesh(d, [[0, i, i + 1] for i in range(1, 15)], np.tile([0, 0, 1.0], (16, 1))); return join(m, face(back))


def band(m, w):
    """A strip inside the edge of a pane, lying on it."""
    ed = [(a, b) for a, b in edges(m) if abs(m.v[a][2]) > 1e-4 or abs(m.v[b][2]) > 1e-4]; k = {}; V, N, T = [], [], []
    into = np.zeros_like(m.v)
    for a, b in ed:
        d = m.v[b] - m.v[a]; n = np.cross(m.n[a], d); n /= max(np.linalg.norm(n), 1e-9); into[a] += n; into[b] += n
    into /= np.maximum(np.linalg.norm(into, axis=1, keepdims=True), 1e-9)
    for a, b in ed:
        i = len(V)
        for c in (a, b): V += [m.v[c] + m.n[c] * 0.0015, m.v[c] + into[c] * w - m.n[c] * 0.004]; N += [m.n[c], m.n[c]]
        T += [[i, i + 2, i + 3], [i, i + 3, i + 1]]
    return face(Mesh(V, T, N))


# ---------------------------------------------------------------- wheels, seats, the board

def wheel(r=0.335, wide=0.215, rim=0.225, spokes=9, res=0.68, round_=False):
    """Middle at 0, outer side to +z. tyre, rim (paint of the plan sheet by x, y)."""
    h = wide / 2; n = int(38 * res); t = [(rim * 0.985, h * 0.72), (rim * 1.03, h * 0.86), (rim * 1.10, h * 0.93), (r * 0.80, h * 1.0), (r * 0.90, h * 0.97), (r * 0.965, h * 0.86), (r * 0.985, h * 0.80)]
    prof = [(rim * 0.985, -h * 0.72), (rim * 1.05, -h * 0.9), (r * 0.8, -h), (r * 0.94, -h * 0.9), (r * 0.985, -h * 0.80), (r * 0.985, -h * 0.80)]
    g = [-0.80, -0.52, -0.52, -0.44, -0.44, -0.13, -0.13, -0.05, -0.05, 0.05, 0.05, 0.13, 0.13, 0.44, 0.44, 0.52, 0.52, 0.80]; deep = 0
    tr = []; up = True      # three grooves
    for a, b, d in ((-0.80, -0.50, 0), (-0.50, -0.42, 1), (-0.42, -0.06, 0), (-0.06, 0.02, 1), (0.02, 0.40, 0), (0.40, 0.48, 1), (0.48, 0.80, 0)):
        q = r * (1 - 0.012 * abs((a + b) / 2) ** 2) - (0.008 if d else 0); tr += [(q, a * h), (q, b * h), (q, b * h)]
    tyre = lathe(prof[:-1] + [prof[-1]] + tr[:-1] + [(r * 0.985, h * 0.80)] + t[::-1][1:], n)
    # the cover: a dished plate with slots, and the well of the rim behind it
    k = rim / 0.225; disc = lathe([(a * k, b) for a, b in [(0.0, h * 0.60), (0.028, h * 0.60), (0.036, h * 0.57), (0.05, h * 0.50), (0.075, h * 0.50), (0.12, h * 0.63), (0.17, h * 0.72), (0.195, h * 0.70), (0.205, h * 0.74), (0.217, h * 0.80), (0.224, h * 0.76)]], n).flipped()
    disc = refine(disc, 0.011 * k)
    def slot(m): a = np.arctan2(m.v[:, 1], m.v[:, 0]); q = np.hypot(m.v[:, 0], m.v[:, 1]) / k; s = 2 * np.pi / spokes; w = (a + s / 2) % s - s / 2; return 0.024 - np.hypot(w * q, q - 0.142) if round_ else rrect(w * q, q, -0.024 - (q - 0.14) * 0.16, 0.024 + (q - 0.14) * 0.16, 0.095, 0.182, 0.016)
    disc, _ = cut(disc, lambda m: -slot(m)); disc = thin(disc, int(1500 * res), 0.06); disc = join(disc, flange(disc, 0.012, pick=lambda a: np.hypot(a[0], a[1]) < 0.215 * k))
    barrel = lathe([(rim, h * 0.76), (rim * 0.93, h * 0.5), (rim * 0.90, -h * 0.5), (rim * 0.98, -h * 0.76)], int(28 * res)); drum = lathe([(0.0, h * 0.18), (0.15 * k, h * 0.18), (0.155 * k, h * 0.12), (0.155 * k, -h * 0.5)], int(24 * res)).flipped(); return tyre, disc, join(barrel, drum)


def refine(m, l):
    """Splits long triangles until no edge is over l."""
    for _ in range(6):
        q = m.v[m.t]; e = np.stack([np.linalg.norm(q[:, 1] - q[:, 0], axis=1), np.linalg.norm(q[:, 2] - q[:, 1], axis=1), np.linalg.norm(q[:, 0] - q[:, 2], axis=1)], 1)
        if e.max() < l: break
        m = weld(m, 1e-5); s = {}; V, N, P, T = list(m.v), list(m.n), list(m.p), []
        def mid(a, b):
            k = (min(a, b), max(a, b))
            if k not in s:
                if np.linalg.norm(m.v[a] - m.v[b]) < l: s[k] = -1
                else:
                    x = m.n[a] + m.n[b]; r = (m.v[a] + m.v[b]) / 2; ra = (np.hypot(*m.v[a][:2]) + np.hypot(*m.v[b][:2])) / 2; rr = np.hypot(*r[:2])
                    if rr > 0.02 and abs(np.hypot(*m.v[a][:2]) - np.hypot(*m.v[b][:2])) < 1e-4: r = r * [ra / rr, ra / rr, 1]      # stay on the circle
                    s[k] = len(V); V.append(r); N.append(x / np.linalg.norm(x)); P.append((m.p[a] + m.p[b]) / 2)
            return s[k]
        for a, b, c in m.t:
            x, y, z = mid(a, b), mid(b, c), mid(c, a); w = [i >= 0 for i in (x, y, z)]
            if not any(w): T.append((a, b, c))
            elif all(w): T += [(a, x, z), (x, b, y), (z, y, c), (x, y, z)]
            elif sum(w) == 1: T += [(a, x, c), (x, b, c)] if w[0] else [(a, b, y), (a, y, c)] if w[1] else [(a, b, z), (z, b, c)]
            elif not w[0]: T += [(a, b, y), (a, y, z), (z, y, c)]
            elif not w[1]: T += [(a, x, z), (x, b, c), (x, c, z)]
            else: T += [(b, y, x), (a, x, y), (a, y, c)]
        m = Mesh(V, T, N, P)
    return m


def seat(w, bench=False):
    """Cushion, back with side bolsters, head rest; foot at 0, looks to +x."""
    k = 26; ps = []
    def cushion(L, W, T, at, lean, puff):
        rows = []
        for u in np.linspace(-1, 1, 11):
            r = ring(u * L / 2, W / 2 * (1 - 0.10 * abs(u) ** 5), T / 2 * (1 - 0.35 * abs(u) ** 6), 5, k); z = r[:, 2] / (W / 2); top = r[:, 1] > 0
            r[:, 1] += np.where(top, puff * (np.abs(z) ** 2.5) * (0 if bench else 1) - 0.010 * np.cos(z * np.pi * 5) ** 8, 0); rows.append(r)
        return loft(rows).turned(rot('z', lean)).at(*at)
    ps.append(cushion(0.52, w, 0.15, (0.02, 0.08, 0), 5, 0.035)); ps.append(cushion(0.62, w, 0.13, (-0.32, 0.43, 0), 104, 0.045))
    for z in ([0] if not bench else []): ps += [cushion(0.17, 0.27, 0.10, (-0.425, 0.86, z), 100, 0.0), tube([(-0.40, 0.72, z - 0.06), (-0.415, 0.82, z - 0.06)], 0.006, 6), tube([(-0.40, 0.72, z + 0.06), (-0.415, 0.82, z + 0.06)], 0.006, 6)]
    return join(*ps)


def frame_seat(w, many=6, bends=13):
    """What a fire leaves of it: tubes and springs."""
    h = w / 2; ps = [tube([(-0.24, 0.02, -h), (0.24, 0.05, -h), (0.24, 0.05, h), (-0.24, 0.02, h)], 0.013, 6, True), tube([(-0.24, 0.02, -h), (-0.40, 0.62, -h * 0.94), (-0.42, 0.70, -h * 0.7), (-0.42, 0.70, h * 0.7), (-0.40, 0.62, h * 0.94), (-0.24, 0.02, h)], 0.013, 6)]
    for i in range(many):
        z = -h + w * (i + 0.5) / many; a = np.linspace(0, 1, bends); ps.append(tube(np.stack([-0.24 - 0.17 * a, 0.03 + 0.64 * a, z + 0.022 * np.sin(a * 38)], 1), 0.0035, 4)); ps.append(tube(np.stack([-0.24 + 0.48 * a, 0.035 + 0.02 * a - 0.03 * np.sin(a * np.pi), z + 0.022 * np.sin(a * 38)], 1), 0.0035, 4))
    return join(*ps)


def board(w=0.80):
    """Dashboard: a soft upper lip, a hood over the dials, the middle with its switches, wheel and column. Back edge at x = 0, looks to -x."""
    prof = np.array([(0.10, 0.02), (-0.05, 0.035), (-0.22, 0.01), (-0.285, -0.04), (-0.275, -0.10), (-0.21, -0.14), (-0.205, -0.27), (-0.13, -0.31), (0.10, -0.31)]); s = np.linspace(-w, w, 25); rows = []
    for z in s:
        q = prof.copy(); g = np.exp(-((z - 0.40) / 0.20) ** 4); q[1:4, 1] += 0.045 * g; q[2:4, 0] -= 0.03 * g; c = np.exp(-(z / 0.17) ** 6); q[5:8, 0] -= 0.055 * c; e = 1 - 0.25 * (abs(z) / w) ** 6; rows.append(np.stack([q[:, 0] * e, q[:, 1], np.full(9, z)], 1))
    m = loft(rows); a = np.linspace(0, 2 * np.pi, 29)[:-1]; hub = np.array([-0.40, 0.0, 0.40]); t = rot('z', 24); ringp = np.stack([np.zeros(28), 0.185 * np.sin(a), 0.185 * np.cos(a)], 1) @ t.T + hub
    ps = [m, tube(ringp, 0.0145, 8, True), box((0, 0, 0), (0.05, 0.10, 0.13), 0.02, t).at(*hub), tube([hub, hub + [0.24, -0.10, 0]], 0.03, 10)]
    for g in (0.15, np.pi - 0.15, -np.pi / 2): ps.append(tube([hub, hub + t @ np.array([0, 0.18 * np.sin(g), 0.18 * np.cos(g)])], 0.013, 6))
    return join(*ps)


def engine():
    ps = [box((0, 0, 0), (0.50, 0.30, 0.42), 0.03), box((0, 0.19, 0), (0.46, 0.09, 0.30), 0.03), box((0.33, -0.02, 0), (0.05, 0.34, 0.36), 0.01)]
    for i in range(4): x = -0.17 + i * 0.11; ps.append(tube([(x, 0.18, 0.12), (x, 0.23, 0.22), (x, 0.17, 0.32), (x, -0.05, 0.34)], 0.021, 8)); ps.append(lathe([(0, 0), (0.016, 0), (0.016, 0.03), (0, 0.03)], 8).turned(rot('x', -90)).at(x, 0.235, -0.04))
    for y, z, r in ((0.08, 0.05, 0.055), (-0.10, -0.08, 0.075), (0.10, -0.14, 0.04)): ps.append(lathe([(0, 0), (r * 0.9, 0), (r, 0.004), (r * 0.9, 0.014), (r, 0.024), (0, 0.026)], 16).turned(np.array([[0, 0, 1.0], [0, 1, 0], [-1, 0, 0]])).at(0.36, y, z))
    ps += [lathe([(0, 0), (0.13, 0), (0.14, 0.015), (0.14, 0.075), (0.12, 0.09), (0.03, 0.095), (0.0, 0.095)], 24).turned(rot('x', -90)).at(-0.10, 0.24, 0.0), box((0.14, 0.05, 0.56), (0.25, 0.19, 0.17), 0.012), box((-0.12, 0.05, -0.55), (0.30, 0.20, 0.20), 0.05), lathe([(0, 0), (0.07, 0), (0.07, 0.09), (0.05, 0.12), (0.03, 0.13), (0.03, 0.15), (0, 0.15)], 14).turned(rot('x', -90)).at(0.22, 0.02, -0.58)]
    ps += [tube([(0.30, 0.12, -0.1), (0.42, 0.20, -0.12), (0.56, 0.16, -0.16)], 0.024, 8), tube([(-0.05, 0.28, 0.12), (0.05, 0.30, 0.38), (0.12, 0.16, 0.52)], 0.007, 5), tube([(-0.2, 0.25, 0.1), (-0.3, 0.29, 0.3), (0.0, 0.17, 0.54)], 0.005, 5), box((0.60, -0.05, 0), (0.05, 0.36, 1.12), 0.008)]
    return join(*ps)


def mirror_shell(side=1):
    rows = []
    for u in np.linspace(-1, 1, 11): r = ring(0, 1, 1, 3.4, 18); w = (1 - 0.18 * max(0, u) ** 3) * (1 - 0.62 * abs(u) ** 7); rows.append(np.stack([0.045 * r[:, 2] * w - 0.012 * u, 0.068 * r[:, 1] * w + 0.006 * u, np.full(18, u * 0.105)], 1))
    m = loft(rows); glass, shell = cut(refine(m, 0.02), lambda q: rrect(q.v[:, 2], q.v[:, 1], -0.082, 0.082, -0.052, 0.052, 0.022) * np.where(q.v[:, 0] < -0.012, 1, -1) - np.where(q.v[:, 0] < -0.012, 0, 0.5))
    shell = thin(shell, 420, 0.05); glass = thin(glass, 60); return join(shell, flange(shell, 0.012)), offset(glass, -0.010), join(box((0.012, -0.045, -0.12), (0.06, 0.035, 0.09), 0.012))


def handle(): return join(tube([(-0.085, -0.004, 0.0), (-0.078, 0, 0.026), (-0.05, 0, 0.034), (0.05, 0, 0.034), (0.078, 0, 0.026), (0.085, -0.004, 0.0)], 0.011, 8, squash=0.65))


if __name__ == '__main__':
    import cv2, time
    t = time.time(); parts, panes, D = make(); print('made', round(time.time() - t, 1), {k: len(m.t) for k, m in parts.items()}, {k: len(m.t) for k, m in panes.items()})
    col = dict(paint=(30, 150, 225), hood=(30, 150, 225), dark=(20, 20, 20), chrome=(170, 170, 170), bowl=(60, 60, 60), mirror=(200, 200, 200), tail=(30, 20, 150), rubber=(20, 20, 20), trim=(70, 75, 80), under=(20, 20, 20))
    S = [(both(m), col[k]) for k, m in parts.items() if k != 'lens']; ty, di, ba = wheel()
    for x in (WF, WR):
        for s in (1, -1):
            for m, c in ((ty, (30, 30, 30)), (di, (150, 150, 150)), (ba, (60, 60, 60))): S.append(((m if s > 0 else m.mirror()).at(x, R, s * (HALFW - 0.135)), c))
    S.append((board(0.71).at(0.86, 0.925, 0), (45, 45, 48)))
    for z in (0.42, -0.42): S.append((seat(0.52).at(-0.02, 0.42, z), (60, 50, 45)))
    S.append((seat(1.36, True).at(-0.80, 0.33, 0), (60, 50, 45))); sh, gl, ft = mirror_shell()
    for s in (1, -1): f = (lambda m: m) if s > 0 else (lambda m: m.mirror()); S += [(f(sh.at(0.66, 1.0, 0.99)), col['paint']), (f(gl.at(0.66, 1.0, 0.99)), (190, 190, 190)), (f(ft.at(0.66, 1.0, 0.99)), (25, 25, 25))] + [(f(handle().at(x, 0.815, side_at(x, 0.815))), col['paint']) for x in (-0.05, -0.98)]
    import sys; o = sys.argv[1]
    cv2.imwrite(o + '/clay_a.png', show(S)); cv2.imwrite(o + '/clay_b.png', show(S, eye=(-4.2, 1.9, 3.2))); cv2.imwrite(o + '/clay_c.png', show(S, eye=(0.2, 1.1, 6.5), fov=48)); cv2.imwrite(o + '/clay_d.png', show(S, eye=(3.4, 1.6, -0.6), to=(1, 0.75, 0.2), fov=55))
    print('done', round(time.time() - t, 1))
