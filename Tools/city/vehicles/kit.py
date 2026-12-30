"""B426 lane C, round 2: a small modelling kit (numpy only) for the vehicles of Manhattan: grids, cuts along distance functions, thinning, flanges, a quick
painter's picture for a look without the game, and the file the game reads (vehicles.bytes, see write()). Metres; x to the nose, y up, z to the left."""
import heapq, struct
import numpy as np


class Mesh:
    """Corners, normals, a second pair of numbers per corner (p), triangles."""
    def __init__(s, v, t, n=None, p=None):
        s.v = np.asarray(v, float).reshape(-1, 3); s.t = np.asarray(t, int).reshape(-1, 3)
        s.p = np.zeros((len(s.v), 2)) if p is None else np.asarray(p, float); s.n = normals(s) if n is None else np.asarray(n, float)

    def copy(s): return Mesh(s.v.copy(), s.t.copy(), s.n.copy(), s.p.copy())

    def moved(s, f):
        """Bent by f (n,3) -> (n,3); the normals follow."""
        a, b = frame(s.n); e = 1e-3; v = f(s.v); u = f(s.v + a * e) - v; w = f(s.v + b * e) - v
        n = np.cross(u, w); return Mesh(v, s.t.copy(), n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12), s.p.copy())

    def mirror(s):
        f = np.array([1, 1, -1]); return Mesh(s.v * f, s.t[:, ::-1], s.n * f, s.p.copy())

    def at(s, x=0, y=0, z=0): return Mesh(s.v + [x, y, z], s.t, s.n, s.p)

    def turned(s, m):
        m = np.asarray(m, float); r = Mesh(s.v @ m.T, s.t, s.n @ m.T, s.p)
        if np.linalg.det(m) < 0: r.t = r.t[:, ::-1]
        return r

    def flipped(s): return Mesh(s.v, s.t[:, ::-1], -s.n, s.p)


def frame(n):
    h = np.where(np.abs(n[:, 1:2]) < 0.9, [[0, 1.0, 0]], [[1.0, 0, 0]]); a = np.cross(h, n); a /= np.maximum(np.linalg.norm(a, axis=1, keepdims=True), 1e-12)
    return a, np.cross(n, a)


def rot(axis, deg):
    a = np.radians(deg); c, s = np.cos(a), np.sin(a)
    return np.array({'x': [[1, 0, 0], [0, c, -s], [0, s, c]], 'y': [[c, 0, s], [0, 1, 0], [-s, 0, c]], 'z': [[c, -s, 0], [s, c, 0], [0, 0, 1]]}[axis])


def join(*ms):
    ms = [m for m in ms if m is not None and len(m.t)]; o = np.cumsum([0] + [len(m.v) for m in ms])
    if not ms: return Mesh(np.zeros((0, 3)), np.zeros((0, 3), int), np.zeros((0, 3)))
    return Mesh(np.vstack([m.v for m in ms]), np.vstack([m.t + o[i] for i, m in enumerate(ms)]), np.vstack([m.n for m in ms]), np.vstack([m.p for m in ms]))


def normals(m):
    f = np.cross(m.v[m.t[:, 1]] - m.v[m.t[:, 0]], m.v[m.t[:, 2]] - m.v[m.t[:, 0]]) if len(m.t) else np.zeros((0, 3))
    n = np.zeros_like(m.v)
    for k in range(3): np.add.at(n, m.t[:, k], f)
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)


def grid(P, closed=False, p=None):
    """Triangles over an array of points (a, b, 3); front where a x b points."""
    a, b = P.shape[:2]; i = np.arange(a * b).reshape(a, b); j = np.arange(b)
    A, B, C, D = i[:-1, :-1], i[1:, :-1], i[1:, 1:], i[:-1, 1:]
    t = np.concatenate([np.stack([A, B, C], -1).reshape(-1, 3), np.stack([A, C, D], -1).reshape(-1, 3)])
    m = Mesh(P.reshape(-1, 3), t, p=None if p is None else p.reshape(-1, 2))
    q = m.v[m.t]; keep = np.linalg.norm(np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0]), axis=1) > 1e-10; m.t = m.t[keep]
    if closed:      # the first and the last row are the same place: one normal
        n = m.n.reshape(a, b, 3); s = n[0] + n[-1]; s /= np.maximum(np.linalg.norm(s, axis=1, keepdims=True), 1e-12); n[0] = n[-1] = s; m.n = n.reshape(-1, 3)
    return m


def weld(m, eps=1e-4):
    k = np.round(m.v / eps).astype(np.int64); _, first, inv = np.unique(k, axis=0, return_index=True, return_inverse=True); inv = inv.reshape(-1)
    n = np.zeros((len(first), 3)); np.add.at(n, inv, m.n); n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)
    t = inv[m.t]; t = t[(t[:, 0] != t[:, 1]) & (t[:, 1] != t[:, 2]) & (t[:, 0] != t[:, 2])]
    return Mesh(m.v[first], t, n, m.p[first])


def tidy(m):
    used = np.unique(m.t); at = np.full(len(m.v), -1); at[used] = np.arange(len(used)); return Mesh(m.v[used], at[m.t], m.n[used], m.p[used])


def cut(m, f):
    """Two meshes: where f(mesh) > 0 and the rest, cut clean along f = 0."""
    d = f(m) if callable(f) else f; d = np.where(np.abs(d) < 1e-6, 1e-6, d)
    v, n, p = [m.v], [m.n], [m.p]; base = len(m.v); made = {}; new = []
    def mid(a, b):
        k = (a, b) if a < b else (b, a)
        if k not in made: made[k] = base + len(new); new.append(k)
        return made[k]
    s = d[m.t] > 0; c = s.sum(1); keep, rest = [m.t[c == 3]], [m.t[c == 0]]; A, B = [], []
    for t, q in zip(m.t[(c == 1) | (c == 2)], s[(c == 1) | (c == 2)]):
        lone = q.sum() == 1; i = int(np.argmax(q == lone)); a, b, e = int(t[i]), int(t[(i + 1) % 3]), int(t[(i + 2) % 3]); x, y = mid(a, b), mid(a, e)
        (A if lone else B).append((a, x, y)); (B if lone else A).extend([(x, b, e), (x, e, y)])
    if new:
        k = np.array(new); w = (d[k[:, 0]] / (d[k[:, 0]] - d[k[:, 1]]))[:, None]
        v.append(m.v[k[:, 0]] * (1 - w) + m.v[k[:, 1]] * w); p.append(m.p[k[:, 0]] * (1 - w) + m.p[k[:, 1]] * w)
        q = m.n[k[:, 0]] * (1 - w) + m.n[k[:, 1]] * w; n.append(q / np.maximum(np.linalg.norm(q, axis=1, keepdims=True), 1e-12))
    if A: keep.append(np.array(A))
    if B: rest.append(np.array(B))
    v, n, p = np.vstack(v), np.vstack(n), np.vstack(p)
    # corners that lie on top of each other after the cut would tear the seams
    return tidy(Mesh(v, np.vstack(keep), n, p)), tidy(Mesh(v, np.vstack(rest), n, p))


def edges(m):
    """The open edges (a, b), in the direction of their triangle."""
    e = np.vstack([m.t[:, [0, 1]], m.t[:, [1, 2]], m.t[:, [2, 0]]]); k = {}
    for a, b in e: k[(a, b)] = True
    return [(a, b) for a, b in k if (b, a) not in k]


def thin(m, target, long=0.12, hold=None, sharp=0.6):
    """Quadric thinning by pulling a corner onto its neighbour: outlines stay, corners on hold(v) stay, no edge grows over `long` (a number or f(place))."""
    m = weld(m, 2e-4); v = m.v; T = [list(t) for t in m.t]; alive = [True] * len(T); of = [set() for _ in v]
    for i, t in enumerate(T):
        for c in t: of[c].add(i)
    a, b, c = v[m.t[:, 0]], v[m.t[:, 1]], v[m.t[:, 2]]; fn = np.cross(b - a, c - a); ar = np.linalg.norm(fn, axis=1); fn /= np.maximum(ar, 1e-14)[:, None]
    q = np.zeros((len(v), 4, 4)); pl = np.concatenate([fn, -(fn * a).sum(1, keepdims=True)], 1); K = pl[:, :, None] * pl[:, None, :] * np.maximum(ar, 1e-7)[:, None, None]
    for k in range(3): np.add.at(q, m.t[:, k], K)
    rim = np.zeros(len(v), bool); link = [set() for _ in v]
    for i, j in edges(m):
        rim[i] = rim[j] = True; link[i].add(j); link[j].add(i); d = v[j] - v[i]; l = np.linalg.norm(d)
        if l < 1e-9: continue
        n = np.cross(d / l, m.n[i]); n /= max(np.linalg.norm(n), 1e-9); g = np.append(n, -n @ v[i]); g = np.outer(g, g) * l * l * 30; q[i] += g; q[j] += g
    stay = np.zeros(len(v), bool) if hold is None else hold(v)
    stay |= np.array([rim[i] and len(link[i]) != 2 for i in range(len(v))])
    lng = long if callable(long) else None; vl = v.tolist(); nl = m.n
    H = np.c_[v, np.ones(len(v))]
    def cost(i, j):
        if stay[i] or rim[i] and j not in link[i]: return None
        d = v[i] - v[j]; l2 = d @ d
        L = lng(v[j]) if lng else long
        if l2 > L * L: return None
        return float(H[j] @ q[i] @ H[j]) + l2 * 1e-7 + (1 - nl[i] @ nl[j]) * l2 * 2e-3
    heap = []; stamp = [0] * len(v)
    for i in range(len(v)):
        for j in {c for t in of[i] for c in T[t]} - {i}:
            k = cost(i, j)
            if k is not None: heap.append((k, i, j, 0, 0))
    heapq.heapify(heap); left = len(T); gone = [False] * len(v)
    while left > target and heap:
        k, i, j, si, sj = heapq.heappop(heap)
        if gone[i] or gone[j] or stamp[i] != si or stamp[j] != sj: continue
        ok = True; ni = {c for t in of[i] for c in T[t]}; nj = {c for t in of[j] for c in T[t]}; share = [t for t in of[i] if j in T[t]]
        if len((ni & nj) - {i, j}) != len(share): continue
        pj = vl[j]
        for t in of[i]:
            if t in share: continue
            x = [vl[c] for c in T[t]]; y = [pj if c == i else vl[c] for c in T[t]]
            def cr(p):
                ux, uy, uz = p[1][0] - p[0][0], p[1][1] - p[0][1], p[1][2] - p[0][2]; wx, wy, wz = p[2][0] - p[0][0], p[2][1] - p[0][1], p[2][2] - p[0][2]
                return uy * wz - uz * wy, uz * wx - ux * wz, ux * wy - uy * wx
            f, g = cr(x), cr(y); dt = f[0] * g[0] + f[1] * g[1] + f[2] * g[2]; ff = f[0] ** 2 + f[1] ** 2 + f[2] ** 2; gg = g[0] ** 2 + g[1] ** 2 + g[2] ** 2
            if gg < 1e-16 or dt < sharp * (ff * gg) ** 0.5: ok = False; break
            # no needles
            e = max(sum((y[a][c] - y[b][c]) ** 2 for c in range(3)) for a, b in ((0, 1), (1, 2), (2, 0)))
            if gg < (0.02 * e) ** 2 and gg < ff: ok = False; break
        if not ok: continue
        for t in share:
            alive[t] = False; left -= 1
            for c in T[t]: of[c].discard(t)
        for t in list(of[i]): T[t][T[t].index(i)] = j; of[j].add(t)
        of[i] = set(); gone[i] = True; q[j] += q[i]
        if rim[i]:
            for o in link[i]:
                link[o].discard(i)
                if o != j: link[o].add(j); link[j].add(o)
        stamp[j] += 1
        ring = {c for t in of[j] for c in T[t]} - {j}
        for o in ring:
            k = cost(j, o)
            if k is not None: heapq.heappush(heap, (k, j, o, stamp[j], stamp[o]))
            k = cost(o, j)
            if k is not None: heapq.heappush(heap, (k, o, j, stamp[o], stamp[j]))
    return tidy(Mesh(v, np.array([t for t, a in zip(T, alive) if a]), m.n, m.p))


def flange(m, deep, pick=None, way=None, taper=0.0):
    """Sheet turned in along the open edges: a band of width `deep` against the normal (or along way)."""
    e = [(a, b) for a, b in edges(m) if pick is None or (pick(m.v[a]) and pick(m.v[b]))]
    if not e: return None
    e = np.array(e); a, b = m.v[e[:, 0]], m.v[e[:, 1]]
    # one direction per corner
    d = np.zeros((len(m.v), 3)); d[:] = -m.n * deep if way is None else np.asarray(way(m.v) if callable(way) else way)
    A, B = a + d[e[:, 0]], b + d[e[:, 1]]; out = np.cross(b - a, d[e[:, 0]]); out = -out / np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-12)
    # smooth along the edge
    nn = np.zeros((len(m.v), 3)); np.add.at(nn, e[:, 0], out); np.add.at(nn, e[:, 1], out); nn /= np.maximum(np.linalg.norm(nn, axis=1, keepdims=True), 1e-12)
    k = len(e); i = np.arange(k); v = np.vstack([a, b, B, A]); n = np.vstack([nn[e[:, 0]], nn[e[:, 1]], nn[e[:, 1]], nn[e[:, 0]]])
    p = np.vstack([m.p[e[:, 0]], m.p[e[:, 1]], m.p[e[:, 1]], m.p[e[:, 0]]])
    t = np.vstack([np.stack([i, i + k, i + 2 * k], 1), np.stack([i, i + 2 * k, i + 3 * k], 1)]); r = Mesh(v, t, n, p)
    return face(r)


def face(m):
    """Turns every triangle to the side of its normals."""
    q = m.v[m.t]; f = np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0]); w = (f * m.n[m.t].sum(1)).sum(1) < 0; m.t = m.t.copy(); m.t[w] = m.t[w][:, ::-1]; return m


def offset(m, d): return Mesh(m.v + m.n * d, m.t, m.n, m.p)


# ---------------------------------------------------------------- bodies

def lathe(profile, sides, arc=None, p=None):
    """Turned about z: profile (radius, z). Sharp corners: give the point twice."""
    pr = np.asarray(profile, float); a = np.linspace(0, 2 * np.pi, sides + 1); P = np.stack([np.outer(np.cos(a), pr[:, 0]), np.outer(np.sin(a), pr[:, 0]), np.tile(pr[:, 1], (sides + 1, 1))], -1)
    l = np.r_[0, np.cumsum(np.linalg.norm(np.diff(pr, axis=0), axis=1))]; uv = np.stack(np.meshgrid(a, l, indexing='ij'), -1)
    parts = []; cutat = [0] + [i for i in range(1, len(pr)) if np.allclose(pr[i], pr[i - 1])] + [len(pr)]
    for x, y in zip(cutat[:-1], cutat[1:]):
        if y - x > 1: parts.append(grid(P[:, x:y], True, uv[:, x:y]))
    return join(*parts)


def tube(path, r, sides=8, closed=False, squash=1.0):
    P = np.asarray(path, float); n = len(P); d = (np.roll(P, -1, 0) - np.roll(P, 1, 0)) if closed else np.gradient(P, axis=0); d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-12)
    up = np.array([0, 1.0, 0]) if abs(d[0][1]) < 0.9 else np.array([1.0, 0, 0]); rings = []; rr = np.broadcast_to(r, (n,)); a = np.linspace(0, 2 * np.pi, sides + 1)
    for i in range(n):
        s = np.cross(d[i], up); s /= np.linalg.norm(s); up = np.cross(s, d[i]); rings.append(P[i] + rr[i] * (np.outer(np.cos(a), s) + squash * np.outer(np.sin(a), up)))
    if closed: rings.append(rings[0])
    l = np.r_[0, np.cumsum(np.linalg.norm(np.diff(np.array([q[0] for q in rings]), axis=0), axis=1))]; R = np.array(rings)
    uv = np.stack(np.meshgrid(l, a * np.mean(rr), indexing='ij'), -1); m = grid(R.transpose(1, 0, 2), True, uv.transpose(1, 0, 2))
    if (m.n * (m.v - np.repeat(P if not closed else np.vstack([P, P[:1]]), 1, 0)[np.tile(np.arange(len(rings)), sides + 1)])).sum() < 0: m = m.flipped()
    if closed: return m
    caps = []
    for e, i in ((0, 0), (1, n - 1)):
        w = -d[i] if e == 0 else d[i]; c = Mesh(np.vstack([P[i], R[i][:-1]]), [[0, k + 1, (k + 1) % sides + 1] for k in range(sides)], np.tile(w, (sides + 1, 1))); caps.append(face(c))
    return join(m, *caps)


def box(c, s, r=0.0, q=None, seg=1):
    """A box with round edges."""
    s = np.asarray(s, float) / 2; r = min(r, s.min() * 0.98); parts = []
    for ax in range(3):
        u, w = (ax + 1) % 3, (ax + 2) % 3
        for e in (-1, 1):
            def line(h):
                if r <= 0: return np.array([-h, h])
                k = np.linspace(-np.pi / 4, 0, seg + 1); return np.r_[-(h - r) + r * np.tan(k), (h - r) - r * np.tan(k[::-1])]
            A, B = np.meshgrid(line(s[u]), line(s[w]), indexing='ij'); P = np.zeros(A.shape + (3,)); P[..., u] = A; P[..., w] = B; P[..., ax] = e * s[ax]
            if r > 0:
                core = np.clip(P, -(s - r), s - r); d = P - core; l = np.linalg.norm(d, axis=-1, keepdims=True); N = d / np.maximum(l, 1e-12); P = core + N * r
                m = grid(P); m.n = N.reshape(-1, 3)
            else: m = grid(P); m.n = np.tile(np.eye(3)[ax] * e, (len(m.v), 1))
            m.p = np.stack([m.v[:, u], m.v[:, w]], 1); parts.append(face(m))
    m = join(*parts); m = m if q is None else m.turned(q); return m.at(*c)


def beam(a, b, w, h, r=0.0):
    a, b = np.asarray(a, float), np.asarray(b, float); d = b - a; l = np.linalg.norm(d); d /= l; up = np.array([0, 1.0, 0]) if abs(d[1]) < 0.95 else np.array([1.0, 0, 0]); s = np.cross(up, d); s /= np.linalg.norm(s); u = np.cross(d, s)
    return box((0, 0, 0), (l, h, w), r).turned(np.stack([d, u, s], 1)).at(*((a + b) / 2))


def loft(sections, caps=True, closed=True):
    """A skin over rings of the same number of points."""
    R = np.asarray(sections, float); R = np.concatenate([R, R[:, :1]], 1) if closed else R; l = np.r_[0, np.cumsum(np.linalg.norm(np.diff(R.mean(1), axis=0), axis=1))]
    s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(R[len(R) // 2], axis=0), axis=1))]; uv = np.stack(np.meshgrid(s, l, indexing='ij'), -1); m = grid(R.transpose(1, 0, 2), closed, uv)
    c = R.mean((0, 1))
    if (m.n * (m.v - c)).sum() < 0: m = m.flipped()
    if not caps: return m
    out = [m]
    for i, o in ((0, 1), (-1, -2)):
        q = R[i][:-1]; k = len(q); w = R[i].mean(0) - R[o].mean(0); w /= max(np.linalg.norm(w), 1e-9); out.append(face(Mesh(np.vstack([q.mean(0), q]), [[0, a + 1, (a + 1) % k + 1] for a in range(k)], np.tile(w, (k + 1, 1)))))
    return join(*out)


def ring(cx, w, h, n=4.0, k=20):
    """A superellipse in y, z at x (points of one section)."""
    a = np.arange(k) * 2 * np.pi / k; c, s = np.cos(a), np.sin(a); f = lambda q: np.sign(q) * np.abs(q) ** (2 / n); return np.stack([np.full(k, cx), f(s) * h, f(c) * w], 1)


# ---------------------------------------------------------------- distance functions (positive inside)

def rrect(u, v, x0, x1, y0, y1, r):
    cx, cy, hx, hy = (x0 + x1) / 2, (y0 + y1) / 2, (x1 - x0) / 2 - r, (y1 - y0) / 2 - r; dx, dy = np.abs(u - cx) - hx, np.abs(v - cy) - hy
    return r - np.hypot(np.maximum(dx, 0), np.maximum(dy, 0)) - np.minimum(np.maximum(dx, dy), 0)


def poly(u, v, pts, r=0.0):
    """Convex polygon, corners rounded by r."""
    P = np.asarray(pts, float); a = 0.5 * np.sum(P[:, 0] * np.roll(P[:, 1], -1) - np.roll(P[:, 0], -1) * P[:, 1]); P = P if a > 0 else P[::-1]; k = len(P); d = []
    for i in range(k):
        e = P[(i + 1) % k] - P[i]; e = e / np.linalg.norm(e); d.append((u - P[i][0]) * -e[1] + (v - P[i][1]) * e[0])
    d = np.stack(d, 0)
    if r <= 0: return d.min(0)
    q = d - r; s = np.sort(q, 0); x, y = np.minimum(s[0], 0), np.minimum(s[1], 0); return np.where(s[1] < 0, r - np.hypot(x, y), d.min(0))


def smooth(xs, ys):
    """A smooth curve through points, without overshoot."""
    from scipy.interpolate import PchipInterpolator
    f = PchipInterpolator(xs, ys, extrapolate=False); lo, hi = ys[0], ys[-1]
    return lambda x: np.where(np.asarray(x) <= xs[0], lo, np.where(np.asarray(x) >= xs[-1], hi, f(np.clip(x, xs[0], xs[-1]))))


# ---------------------------------------------------------------- a look at it, and the file

def show(parts, size=(1500, 760), eye=(4.2, 1.7, 3.4), to=(0, 0.7, 0), fov=42, back=(120, 125, 130)):
    """parts: list of (mesh, colour or (picture, uv)). Painter's order, a sky and a key light."""
    import cv2
    W, H = size[0] * 2, size[1] * 2; eye, to = np.asarray(eye, float), np.asarray(to, float); f = to - eye; f /= np.linalg.norm(f); r = np.cross([0, 1.0, 0], f); r /= np.linalg.norm(r); u = np.cross(f, r); k = W / 2 / np.tan(np.radians(fov) / 2)
    P, C, Z = [], [], []; sun = np.array([0.35, 0.75, 0.55]); sun /= np.linalg.norm(sun)
    for m, c in parts:
        if not len(m.t): continue
        for _ in range(3):       # small pieces, or the order of painting goes wrong
            e = m.v[m.t]; l = np.max([np.linalg.norm(e[:, a] - e[:, b], axis=1) for a, b in ((0, 1), (1, 2), (2, 0))], 0); big = l > 0.09
            if not big.any(): break
            B = m.t[big]; n0 = len(m.v); V = [m.v]; N = [m.n]; Q = [m.p]; ids = []
            for a, b in ((0, 1), (1, 2), (2, 0)): ids.append(n0 + np.arange(len(B))); n0 += len(B); V.append((m.v[B[:, a]] + m.v[B[:, b]]) / 2); N.append(m.n[B[:, a]] + m.n[B[:, b]]); Q.append((m.p[B[:, a]] + m.p[B[:, b]]) / 2)
            if isinstance(c[0], np.ndarray): c = (c[0], np.vstack([c[1]] + [(c[1][B[:, a]] + c[1][B[:, b]]) / 2 for a, b in ((0, 1), (1, 2), (2, 0))]))
            x, y, z = ids; m = Mesh(np.vstack(V), np.vstack([m.t[~big], np.stack([B[:, 0], x, z], 1), np.stack([x, B[:, 1], y], 1), np.stack([z, y, B[:, 2]], 1), np.stack([x, y, z], 1)]), np.vstack(N), np.vstack(Q))
        q = m.v[m.t]; mid = q.mean(1); view = eye - mid; g = np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0]); n = m.n[m.t].mean(1); n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
        on = (g * view).sum(1) > 0; q, mid, view, n = q[on], mid[on], view[on], n[on]; z = (mid - eye) @ f; ok = ((q - eye) @ f).min(1) > 0.05; q, view, n, z = q[ok], view[ok], n[ok], z[ok]
        if isinstance(c[0], np.ndarray):
            img, uv = c; a = uv[m.t][on][ok].mean(1) % 1.0; col = img[np.clip(((1 - a[:, 1]) * img.shape[0]).astype(int), 0, img.shape[0] - 1), np.clip((a[:, 0] * img.shape[1]).astype(int), 0, img.shape[1] - 1)].astype(float)
        else: col = np.tile(np.asarray(c, float), (len(q), 1))
        view = view / np.linalg.norm(view, axis=1, keepdims=True); h = view + sun; h /= np.linalg.norm(h, axis=1, keepdims=True); refl = 2 * (n * view).sum(1, keepdims=True) * n - view
        l = 0.42 + 0.25 * n[:, 1] + 0.75 * np.clip(n @ sun, 0, 1); s = 0.7 * np.clip((n * h).sum(1), 0, 1) ** 50; fr = 0.05 + 0.5 * (1 - np.clip((n * view).sum(1), 0, 1)) ** 4; sky = 90 + 130 * np.clip(refl[:, 1] * 1.5 + 0.2, 0, 1)
        P.append(np.stack([W / 2 + ((q - eye) @ r) / ((q - eye) @ f) * k, H / 2 - ((q - eye) @ u) / ((q - eye) @ f) * k], -1)); C.append(np.clip(col * l[:, None] * (1 - fr[:, None]) + 255 * s[:, None] + (sky * fr)[:, None], 0, 255)); Z.append(z)
    P, C, Z = np.concatenate(P), np.concatenate(C), np.concatenate(Z); im = np.zeros((H, W, 3), np.uint8); im[:] = back
    for i in np.argsort(-Z): cv2.fillConvexPoly(im, np.round(P[i] * 16).astype(np.int32), C[i].tolist(), cv2.LINE_8, 4)
    return cv2.resize(im, size, interpolation=cv2.INTER_AREA)


def write(path, models):
    """'LR2V', int32 parts; each: name and material (byte length, ascii), int32 corners, int32 indices, corners as 3 int16 in 0.2 mm, normals as 3 int16 / 32767,
    uv as 2 float32, then the indices as uint16 (a part has at most 65535 corners)."""
    with open(path, 'wb') as f:
        f.write(b'LR2V' + struct.pack('<i', len(models)))
        for name, mat, m, uv in models:
            assert len(m.v) < 65536, name; assert np.abs(m.v).max() < 6.55, name
            for s in (name, mat): b = s.encode(); f.write(bytes([len(b)]) + b)
            f.write(struct.pack('<ii', len(m.v), m.t.size)); f.write(np.round(m.v * 5000).astype('<i2').tobytes()); f.write(np.round(np.clip(m.n, -1, 1) * 32767).astype('<i2').tobytes()); f.write(np.asarray(uv, '<f4').tobytes()); f.write(m.t.astype('<u2').tobytes())
