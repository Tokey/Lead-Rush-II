"""One skin from the sill over the roof for high bodies (bus, van, cab of a truck): an outline seen from above for every height. What they share besides."""
import numpy as np
import car, cab, paint, export
from kit import *
from paint import View, Atlas, Layers


class Body:
    """nose, tail, wide: lists of (height, metres); nf, nr roundness before and behind; edge: height where the roof begins, r its round edge, crown above it."""
    def __init__(s, nose, tail, wide, nf, nr, edge, r, crown, wheels, arch, cx=0.0, many=300, rows=64, lip=0.012):
        s.f, s.b, s.w = [smooth([a for a, _ in q], [b for _, b in q]) for q in (nose, tail, wide)]; s.nf, s.nr, s.edge, s.r, s.crown, s.wheels, s.arch, s.cx, s.many, s.rows, s.lip = nf, nr, edge, r, crown, wheels, arch, cx, many, rows, lip; s.low = nose[0][0]

    def ring(s, y, inset=0.0):
        f, b, w = float(s.f(y)) - inset - s.cx, s.cx - float(s.b(y)) - inset, float(s.w(y)) - inset; q = np.linspace(0, np.pi, 12001); c, n = np.cos(q), np.sin(q)
        x = np.where(c > 0, f, b) * np.sign(c) * np.abs(c) ** np.where(c > 0, 2 / s.nf, 2 / s.nr); z = w * np.abs(n) ** np.where(c > 0, 2 / s.nf, 2 / s.nr); z[-1] = 0
        l = np.r_[0, np.cumsum(np.hypot(np.diff(x), np.diff(z)))]; at = np.linspace(0, l[-1], s.many); return np.interp(at, l, x) + s.cx, np.interp(at, l, z)

    def half(s):
        """The left half: skin and roof in one."""
        t = np.linspace(s.low, s.edge, 2000); g = np.r_[0, np.cumsum(np.hypot(np.diff(t), np.diff(s.f(t))) * 0.6 + np.diff(t) * 0.4)]; ys = np.interp(np.linspace(0, g[-1], s.rows), g, t); R = []
        for y in ys:
            x, z = s.ring(y)
            for w, h in s.wheels: d = np.hypot(x - w, y - h) - s.arch; z = z + s.lip * np.exp(-np.clip(d, 0, 9) / 0.05) * (d > -0.03) * (z > 0.8 * z.max())
            R.append(np.stack([x, np.full(s.many, y), z], 1))
        for a in np.linspace(0, np.pi / 2, 7)[1:]: x, z = s.ring(s.edge, s.r * (1 - np.cos(a))); R.append(np.stack([x, np.full(s.many, s.edge + s.r * np.sin(a)), z], 1))
        x, z = x, z; c = np.clip(x, x.min() + 0.5, x.max() - 0.5)
        for t in np.linspace(0, 1, 16)[1:]: R.append(np.stack([x + (c - x) * t, np.full(s.many, s.edge + s.r + s.crown * (1 - (1 - t) ** 2)), z * (1 - t)], 1))
        P = np.array(R).transpose(1, 0, 2); P[0, :, 2] = P[-1, :, 2] = 0; m = grid(P); c = np.array([s.cx, 1.2, 0]); return m if (m.n * (m.v - c)).sum() > 0 else m.flipped()

    # where something is cut out (positive inside): on the side by x, y; on the nose and tail by z, y
    def side(s, f): return lambda m: np.where((m.v[:, 2] > 0.80 * s.w(m.v[:, 1])) & (m.v[:, 1] < s.edge + 0.02), f(m.v[:, 0], m.v[:, 1]), -1.0)
    def nose(s, f): return lambda m: np.where((m.v[:, 0] > s.f(np.minimum(m.v[:, 1], s.edge)) - 0.75) & (m.v[:, 1] < s.edge + 0.02) & (m.v[:, 0] > s.cx), f(m.v[:, 2], m.v[:, 1]), -1.0)
    def tail(s, f): return lambda m: np.where((m.v[:, 0] < s.b(np.minimum(m.v[:, 1], s.edge)) + 0.55) & (m.v[:, 1] < s.edge + 0.02) & (m.v[:, 0] < s.cx), f(m.v[:, 2], m.v[:, 1]), -1.0)
    def wheelhouse(s): return lambda m: np.max([s.arch - np.hypot(m.v[:, 0] - w, m.v[:, 1] - h) for w, h in s.wheels], 0)
    def at(s, x, y): X, Z = s.ring(y); i = np.argmin(np.abs(X - x) + (Z < 0.5 * Z.max()) * 9); return Z[i]
    def front(s, z, y): X, Z = s.ring(y); k = X > s.cx; return np.interp(z, Z[k], X[k])
    def back(s, z, y): X, Z = s.ring(y); k = X <= s.cx; return np.interp(z, Z[k][::-1], X[k][::-1])


rr = lambda x0, x1, y0, y1, r=0.05: (lambda u, v: rrect(u, v, x0, x1, y0, y1, r))
pg = lambda pts, r=0.04: (lambda u, v: poly(u, v, pts, r))
mid = lambda a: abs(a[2]) > 1e-4


def carve(m, cuts):
    """cuts: name -> function; returns the rest and the pieces."""
    o = {}
    for n, f in cuts.items(): m, o[n] = cut(m, lambda q, f=f: -f(q))
    return m, o


def lip(m, d, f=None): return flange(m, d, pick=lambda a: mid(a) and (f is None or f(a)))


def rows_of(m, y0, y1, x=None):
    """A band of the skin between two heights (for a bumper laid over it)."""
    f = lambda q: np.minimum(np.minimum(q.v[:, 1] - y0, y1 - q.v[:, 1]), 9 if x is None else x(q.v)); return cut(m, f)[0]


def dish(c, f, r):
    f = np.asarray(f, float); f /= np.linalg.norm(f); s = np.cross([0, 1.0, 0], f); s /= np.linalg.norm(s); return lathe([(0, 0), (r * 0.18, 0.0), (r * 0.6, 0.012), (r * 0.9, 0.035), (r, 0.05), (r, 0.05), (r * 1.09, 0.05)], 18).flipped().turned(np.stack([s, np.cross(f, s), f], 1)).at(*c)


def disc(c, f, r, deep=0.03, n=16):
    f = np.asarray(f, float); s = np.cross([0, 1.0, 0], f); s /= np.linalg.norm(s); return lathe([(r, -deep), (r, 0), (r, 0), (r * 0.9, deep * 0.35), (r * 0.5, deep * 0.6), (0, deep * 0.7)], n).turned(np.stack([s, np.cross(f, s), f], 1)).at(*c)


def quad(q, n): return Mesh(q, [[0, 1, 2], [0, 2, 3]], np.tile(np.asarray(n, float), (4, 1)))
def floor_(x0, x1, y, z, wheels, arch, inner, l=0.7):
    """A floor that leaves the wheels free: whole in the middle, at the sides only between the wheel houses."""
    at = [x0] + [q for w in sorted(w for w, _ in wheels) for q in (w - arch, w + arch)] + [x1]; f = lambda a, b, c, d: sheet_([(a, y, c), (b, y, c), (b, y, d), (a, y, d)], (0, 1, 0), l)
    return join(f(x0, x1, -inner, inner), *[f(a, b, c, d) for a, b in zip(at[::2], at[1::2]) if b - a > 0.02 for c, d in ((inner, z), (-z, -inner))])
def sheet_(q, n, l=0.3): return export.refine3(face(quad(q, n)), l)


def light_seat(w):
    ps = []
    for L, T, at, lean in ((0.42, 0.075, (0.02, 0.0, 0), 4), (0.62, 0.065, (-0.25, 0.32, 0), 102)):
        ps.append(loft([ring(u * L / 2, w / 2 * (1 - 0.10 * abs(u) ** 4), T / 2 * (1 - 0.3 * abs(u) ** 4), 4.5, 14) * [1, 1, 1] + np.array([0, 0, 0]) for u in (-1, -0.86, 0, 0.86, 1)]).turned(rot('z', lean)).at(*at))
    ps.append(tube([(-0.20, 0.0, -w * 0.42), (-0.33, 0.66, -w * 0.42), (-0.335, 0.70, -w * 0.3), (-0.335, 0.70, w * 0.3), (-0.33, 0.66, w * 0.42), (-0.20, 0.0, w * 0.42)], 0.013, 6)); return join(*ps)


def strip(x, y, col=True): return dict(bowl=(x, y), tail=(x, y + 80), bare=(x, y + 160), plate=(x + 130, y + 160), grease=(x, y + 240), sign=(x, y + 320), box=(x, y + 400))


def sheet(out, name, views, colour, burn, W, px, seed, sign, plate='7VC 4416', gloss=0.26, beside=False):
    """views: L R T N B. Paints them, lays them out, adds the small cells."""
    y = sum(views[k].h for k in 'LRT'); x = views['N'].w + views['B'].w; H = y + max(views['N'].h, 504 if beside else 912); H = (H + 15) // 16 * 16; A = Atlas(W, H, px); at = 0
    f = (lambda v: paint.burnt(v, colour)) if burn else (lambda v: paint.worn(v, colour, gloss=gloss))
    for k in 'LRT': A.put(k, 0, at, views[k], f(views[k])); at += views[k].h
    A.put('N', 0, y, views['N'], f(views['N'])); A.put('B', views['N'].w, y, views['B'], f(views['B']))
    cab.cells(A, y, burn, seed, sign, wheel=(x + 2, y), row=strip(x + 406, y) if beside else strip(x + 2, y + 408)); im = A.save(f'{out}/{name}', fine=not burn); print(name, W, H); return A, im


class Kit:
    """Collects the parts of one kind."""
    def __init__(s, kind, sheet, A, burn): s.K, s.sheet, s.A, s.burn, s.o = kind, sheet, A, burn, []
    def body(s, n, m): s.o.append((f'{s.K}/{n}', s.sheet, *cab.charts(m, s.A)))
    def tile(s, n, mat, m, by=1.0): s.o.append((f'{s.K}/{n}', 'burnt' if s.burn and mat not in ('dark', 'glass') else mat, *export.flat(m, by)))
    def cell(s, n, m, u, w): s.o.append((f'{s.K}/{n}', s.sheet, m, s.A.uv(n.split('.')[0], u, w)))
    def lamp(s, n, m, back=False):
        """The bowl or the lens of a lamp: over the whole cell."""
        q = m.v; lo, hi = q.min(0), q.max(0); a, b, c, d = (0.62, 1.20, 0.74, 0.92) if back else (0.42, 1.10, 0.57, 0.75); z = np.abs(q[:, 2]); z0, z1 = z.min(), z.max(); s.cell(n, m, a + (z - z0) / max(z1 - z0, 1e-6) * (b - a), c + (q[:, 1] - lo[1]) / max(hi[1] - lo[1], 1e-6) * (d - c))
    def metal(s, n, m): s.cell('bare.' + n, m, 0.5 + 0.4 * np.sin(m.v[:, 0] * 3 + m.v[:, 2] * 5), 0.3 + 0.25 * np.sin(m.v[:, 1] * 7))
    def pane(s, n, m, seed):
        if not s.burn: s.o.extend(export.glassparts(s.K, n, m, seed))
    def picture(s, n, w, h, c, sgn, cell, high): q = export.plate_(w, h, c, sgn); s.o.append((f'{s.K}/{n}', s.sheet, q[0], s.A.uv(cell, q[1][:, 0], q[1][:, 1] * high)))


def look(parts, sheets, file, eyes):
    """A picture without the game."""
    import cv2
    col = dict(trim=(95, 100, 105), rubber=(28, 28, 28), dark=(14, 14, 14), cloth=(70, 58, 50), tyre=(34, 34, 34), burnt=(48, 62, 80), edge=(190, 200, 190)); S = []
    for n, mat, m, uv in parts:
        if mat in ('glass', 'craze', 'edge') or 'wheel.' in n: continue
        S.append((m, (sheets[mat][..., ::-1], np.asarray(uv)) if mat in sheets else col.get(mat, (60, 60, 60))))
    kind = parts[0][0].split('/')[0]; base = kind.replace('burnt', '')
    w = {'bus': ((2.95, 1.08), (-2.65, 1.06), 0.47), 'van': ((1.46, 0.84), (-1.40, 0.84), 0.34), 'truck': ((2.1, 0.94), (-1.75, 0.88), 0.40)}[base]
    for n, mat, m, uv in parts:
        if 'wheel.' not in n: continue
        for x, z in w[:2]:
            for sg in (1, -1): q = (m if sg > 0 else m.turned(rot('y', 180))).at(x, w[2], sg * z); S.append((q, (sheets[mat][..., ::-1], np.asarray(uv)) if mat in sheets else col.get(mat, (60, 60, 60))))
    cv2.imwrite(file, np.vstack([show(S, size=(1500, 720), **e) for e in eyes]))
