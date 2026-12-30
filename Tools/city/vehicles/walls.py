"""Concrete that months of fighting went through (T-walls, road barriers, sides of planters) and sandbags: shapes with pieces broken out, each face with a
picture of its own. Kinds: twall/0..3 (1.476 x 3.0), jersey/0..2 (1.97 x 1.1), slab/0..1 (2.0 x 1.1 x 0.12), bag/0..5 (about 0.56 x 0.17 x 0.38), spill."""
import numpy as np, cv2
import paint, car, export
from kit import *
from paint import View, Atlas, Layers, ramp, mix, fbm, noise, tile, down

PX = 300; GREY = np.array([1.0, 0.985, 0.95], np.float32)
WALL = [(0.0, 0.30), (0.20, 0.30), (0.50, 0.19), (2.965, 0.12), (3.0, 0.088)]; ROAD = [(0.0, 0.30), (0.08, 0.30), (0.34, 0.17), (1.06, 0.095), (1.10, 0.072)]; SLAB = [(0.0, 0.06), (1.08, 0.06), (1.10, 0.045)]


def thick(prof, y): return np.interp(y, [a for a, _ in prof], [b for _, b in prof])


class Bites:
    """Balls taken out of a body: middle, radius, the way the broken stone went in."""
    def __init__(s, seed): s.r = np.random.default_rng(seed); s.b = []; s.seed = seed
    def add(s, c, r, way): w = np.asarray(way, float); s.b.append((np.asarray(c, float), r, w / np.linalg.norm(w)))
    def rough(s, p): return np.sin(p[:, 0] * 31 + s.seed) * np.sin(p[:, 1] * 37 + 1.3 * s.seed) * 0.5 + np.sin(p[:, 0] * 71 + p[:, 1] * 53) * np.sin(p[:, 2] * 61 + p[:, 1] * 83) * 0.35
    def deep(s, p):
        """How far each place moves, and where to."""
        L = np.zeros(len(p)); W = np.zeros((len(p), 3)); n = s.rough(p)
        for c, r, w in s.b:
            q = p - c; rr = r * (1 + 0.20 * n); b = q @ w; d2 = (q ** 2).sum(1) - b ** 2; h = rr ** 2 - d2; l = np.where(h > 0, np.sqrt(np.maximum(h, 0)) - b, 0); k = (l > L) & (h > 0) & (np.abs(b) < rr * 1.5); L[k] = l[k]; W[k] = w
        return L, W


def bitten(prof, long, seed, big=1, top=3, corner=3, edge_r=(0.03, 0.085)):
    B = Bites(seed); r = B.r; H = prof[-1][0]; at = lambda y: float(thick(prof, y))
    for s in (1, -1):
        for _ in range(top): x = r.uniform(-long / 2, long / 2); q = r.uniform(*edge_r); B.add((x, H - 0.01, s * at(H)), q, (0, -0.6, -0.8 * s))
        for _ in range(corner): e = r.choice((-1, 1)); y = r.uniform(0.1, H); B.add((e * long / 2, y, s * at(y)), r.uniform(*edge_r), (-0.75 * e, 0, -0.65 * s))
    s = 1
    for _ in range(big): y = r.uniform(0.32 * H, 0.78 * H); q = r.uniform(0.17, 0.27); s = -s; B.add((r.uniform(-0.3, 0.3) * long, y, s * (at(y) + q * 0.72)), q, (0, 0, -s))
    if r.random() < 0.6: e = r.choice((-1, 1)); B.add((e * long / 2, H, 0), r.uniform(0.13, 0.22), (-0.6 * e, -0.8, 0))
    return B


def crease(m, deg=38):
    """Edges sharper than this get corners of their own."""
    q = m.v[m.t]; f = np.cross(q[:, 1] - q[:, 0], q[:, 2] - q[:, 0]); ar = np.linalg.norm(f, axis=1, keepdims=True); u = f / np.maximum(ar, 1e-12); c = np.cos(np.radians(deg)); of = [[] for _ in m.v]
    for i, t in enumerate(m.t):
        for k in range(3): of[t[k]].append((i, k))
    V, N, T = [], [], np.zeros_like(m.t)
    for j, fs in enumerate(of):
        left = list(fs)
        while left:
            grp = [left.pop(0)]; grow = True
            while grow:
                grow = False
                for g in list(left):
                    if any(u[g[0]] @ u[h[0]] > c for h in grp): grp.append(g); left.remove(g); grow = True
            n = sum(f[g[0]] for g in grp); l = np.linalg.norm(n); n = n / l if l > 1e-12 else np.array([0, 1.0, 0])
            for i, k in grp: T[i, k] = len(V)
            V.append(m.v[j]); N.append(n)
    return Mesh(V, T, N)


def block(prof, long, B, step_, target):
    """The body: two faces, the top, two ends; broken; thinned."""
    ys = [a for a, _ in prof]; y = np.unique(np.concatenate([np.linspace(a, b, max(2, int((b - a) / step_) + 1)) for a, b in zip(ys[:-1], ys[1:])])); x = np.linspace(-long / 2, long / 2, int(long / step_) + 1); z = thick(prof, y); ps = []
    for s in (1, -1): X, Y = np.meshgrid(x, y, indexing='ij'); m = grid(np.stack([X, Y, np.tile(s * z, (len(x), 1))], -1)); ps.append(m if m.n[:, 2].sum() * s > 0 else m.flipped())
    w = np.linspace(-1, 1, 5); X, W = np.meshgrid(x, w, indexing='ij'); m = grid(np.stack([X, np.full_like(X, ys[-1]), W * z[-1]], -1)); ps.append(m if m.n[:, 1].sum() > 0 else m.flipped())
    for e in (1, -1): Y, W = np.meshgrid(y, w, indexing='ij'); m = grid(np.stack([np.full_like(Y, e * long / 2), Y, W * z[:, None]], -1)); ps.append(m if m.n[:, 0].sum() * e > 0 else m.flipped())
    m = weld(join(*ps), 1e-4); L, W = B.deep(m.v); m.v = m.v + W * L[:, None]; m = Mesh(m.v, m.t); m = thin(m, target, 0.6, sharp=0.35); return crease(m)


def paint_face(v, prof, side, B, seed, posters=1, tag=False, soot=0.5, stripes=False):
    H, W, px = v.h, v.w, v.px; m = lambda a: a * px; L = Layers(H, W); R = v.R; big, mid, fine = fbm(H, W, m(0.8), seed), fbm(H, W, m(0.18), seed + 1), fbm(H, W, m(0.035), seed + 2); g = np.random.default_rng(seed + 9)
    a = tile('concrete_slab_wall', H, W, px, 2.3, seed + 3); c = tile('concrete_wall_008', H, W, px, 2.7, seed + 4); c = c.mean(-1, keepdims=True) * np.array([1.05, 1.0, 0.93]) * 1.06; k = ramp(0.3, 0.7, big); L.c = (a * k[..., None] + c * (1 - k[..., None])) * (0.80 + 0.26 * mid[..., None]) * GREY; L.rough[:] = 0.82; L.h += (fine - 0.5) * 0.0012
    top_ = prof[-1][0]; long = W / px
    # air holes of the casting, joints of the boards
    holes = (noise(H, W, 2.6, seed + 5) > 0.955) & (mid > 0.5); L.c *= 1 - 0.45 * holes[..., None]; L.h -= holes * 0.0015
    for q in np.arange(0.62, top_ - 0.2, 0.61): L.h += 0.0015 * np.exp(-((v.V - q - 0.004 * (mid - 0.5)) / 0.004) ** 2); L.c *= (1 - 0.13 * np.exp(-((v.V - q) / 0.005) ** 2))[..., None]
    # water: dark threads from the top, lime where they dry, rust below the eyes
    th = np.repeat(noise(1, W, m(0.02), seed + 6) * 0.6 + noise(1, W, m(0.10), seed + 7) * 0.4, H, 0); wob = cv2.remap(th, *(lambda y, x: (x + (noise(H, W, m(0.25), seed + 8) - 0.5) * m(0.03), y))(*np.mgrid[0:H, 0:W].astype(np.float32)), cv2.INTER_LINEAR); fall = np.clip((top_ - v.V) / top_, 0, 1)
    reach = 0.18 + 1.0 * np.repeat(noise(1, W, m(0.14), seed + 10), H, 0); run = ramp(0.46, 0.92, wob) * ramp(reach, reach * 0.25, fall) * (0.35 + 0.65 * ramp(0.35, 0.65, big)) * (0.55 + 0.9 * (fbm(H, W, m(0.10), seed + 14, 6, 0.65) - 0.1)); run = cv2.GaussianBlur(run, (0, 0), m(0.006)); L.put((62, 58, 51), np.clip(run, 0, 1) * 0.62, 0.72); lime = ramp(0.58, 0.85, 1 - wob) * ramp(0.35, 0.65, big) * ramp(0.95, 0.3, fall) * (0.4 + 0.6 * fine); L.put((176, 172, 160), lime * 0.22)
    if top_ > 2:
        for e in (-0.37, 0.37): d = np.exp(-((v.U - e - 0.02 * (mid - 0.5)) / 0.018) ** 2) * ramp(0.65, 0.0, fall); L.put((104, 58, 30), d * 0.75 * (0.5 + fine), 0.8)
    # grime below, dust on what leans back
    low = ramp(0.75, 0.05, v.V + 0.35 * (mid - 0.5)); L.put(np.array([72, 64, 52]) * (0.8 + 0.4 * fine[..., None]), low * 0.62, 0.92); L.put((60, 66, 42), low * ramp(0.55, 0.75, fbm(H, W, m(0.12), seed + 11)) * 0.35); foot = ramp(0.52, 0.44, v.V) * ramp(0.16, 0.24, v.V); L.put((126, 114, 95), foot * 0.5 * (0.5 + mid), 0.95)
    # rubbed and struck by wheels and hooks
    sc = np.zeros((H, W), np.uint8)
    for _ in range(int(26 * long)):
        x, y, q, t = g.uniform(v.u0, v.u0 + long), g.uniform(min(0.1, top_ - 0.5), top_), g.uniform(0.05, 0.5), g.normal(0, 0.25) if g.random() < 0.6 else g.uniform(0, 3.1); cv2.polylines(sc, [v.pts([[x, y], [x + q * np.cos(t), y + q * np.sin(t)]])], False, int(g.uniform(30, 190)), int(g.integers(1, 3)), cv2.LINE_AA, 4)
    L.put((176, 172, 162), sc.astype(np.float32) / 255 * ramp(0.35, 0.65, mid) * 0.6)
    # a patch somebody painted over, a tag under it
    if tag:
        t = np.zeros((H, W), np.uint8); x, y = g.uniform(-0.12, 0.12), g.uniform(1.0, 1.6) * top_ / 3 + 0.2
        for i in range(5):      # letters of nobody: a few strokes each, written fast
            for _ in range(int(g.integers(1, 3))):
                k = int(g.integers(3, 6)); q = np.stack([x - 0.46 + 0.20 * i + g.uniform(-0.02, 0.20, k), y + g.uniform(-0.15, 0.17, k)], 1); s = np.linspace(0, k - 1, 48); q = np.stack([np.interp(s, range(k), q[:, 0]), np.interp(s, range(k), q[:, 1])], 1); q = np.stack([np.convolve(np.pad(q[:, j], 5, 'edge'), np.ones(11) / 11, 'valid') for j in (0, 1)], 1); cv2.polylines(t, [v.pts(q)], False, int(g.uniform(150, 255)), int(m(0.018)), cv2.LINE_AA, 4)
        t = cv2.GaussianBlur(t.astype(np.float32) / 255, (0, 0), m(0.006)); L.put(((28, 30, 34), (112, 30, 24), (30, 58, 84))[seed % 3], np.clip(t * 1.1, 0, 0.85) * (0.6 + 0.4 * mid), 0.6)
        b = rrect(v.U, v.V, x - 0.38, x + 0.44, y - 0.25, y + 0.07, 0.02) + 0.05 * (mid - 0.5) + 0.02 * (fine - 0.5); L.put((132, 131, 126), ramp(0, 0.01, b) * 0.90 * (0.80 + 0.2 * mid), 0.7)
    # papers, most of them torn off, in layers
    for i in range(posters):
        w, h = (0.42, 0.60) if g.random() < 0.6 else (0.30, 0.42); x, y = g.uniform(-long / 2 + w / 2, long / 2 - w / 2), g.uniform(0.45, 0.62) * top_
        for l in range(int(g.integers(1, 4))):
            cx, cy, t = x + g.uniform(-0.05, 0.05), y + g.uniform(-0.05, 0.05), g.normal(0, 0.03); du, dv = v.U - cx, v.V - cy; a_, b_ = du * np.cos(t) + dv * np.sin(t), -du * np.sin(t) + dv * np.cos(t); e = np.minimum(w / 2 - np.abs(a_), h / 2 - np.abs(b_)); tear = fbm(H, W, m(0.16), seed + 20 + 7 * i + l, 6, 0.6); on = ramp(0, 0.003, e) * ramp(0.02 + 0.10 * l, 0.03 + 0.10 * l, tear - 0.40 + np.clip(e, 0, 0.06) * 1.2)
            col = np.array(((196, 188, 166), (182, 176, 160), (170, 134, 62), (150, 70, 52))[g.integers(4)], np.float32); pic = np.tile(col, (H, W, 1)) * (0.86 + 0.2 * mid[..., None]); head = (b_ > h * 0.24) & (b_ < h * 0.40) & (np.abs(a_) < w * 0.42); pic = np.where(head[..., None], np.array((130, 34, 26) if col[0] > 175 else (26, 24, 22), np.float32), pic); lines = (np.abs(b_ * 38 % 1 - 0.5) < 0.16) & (b_ < h * 0.18) & (b_ > -h * 0.40) & (np.abs(a_) < w * 0.40) & (noise(H, W, m(0.03), seed + 40 + l) > 0.3); pic = np.where(lines[..., None], pic * 0.45, pic); pic = pic * (0.86 + 0.14 * np.cos(np.abs(a_) / w * 40)[..., None] * (fine[..., None] - 0.3))
            L.put(pic, on * 0.96, 0.78); L.h += on * 0.0010 + on * (noise(H, W, m(0.05), seed + 50) - 0.5) * 0.002; L.ao *= 1 - 0.25 * np.exp(-(np.clip(-e, 0, 9) / 0.006) ** 2) * (e < 0) * (tear > 0.45); wet = down((on > 0.5) * ramp(0.6, 0.8, wob), 1 - 1 / m(0.12)) * (on < 0.5); L.put((98, 88, 70), wet * 0.4)
        L.put((86, 74, 56), ramp(0, 0.05, np.minimum(w / 2 - np.abs(v.U - x), h / 2 - np.abs(v.V - y))) * 0.18)
    if stripes:
        b = ((v.U + v.V) / 0.17 % 2 < 1); z = rrect(v.U, v.V, -long / 2 + 0.12, long / 2 - 0.12, 0.56, 0.88, 0.005); wear = ramp(0.60, 0.44, fine * 0.5 + mid * 0.5) * 0.9; L.put(np.where(b[..., None], np.array([150, 34, 26]), np.array([196, 190, 176])), ramp(0, 0.004, z) * wear, 0.5)
    # soot of a fire at its foot or a blast beside it
    if soot > 0: x, y = g.uniform(-long / 2, long / 2), g.uniform(0.0, 0.5); d = np.hypot((v.U - x) / 0.75, (v.V - y) / (1.5 * top_ / 3)) + 0.55 * (big - 0.5) + 0.3 * (mid - 0.5); L.put((30, 27, 25), ramp(1.0, 0.25, d) * soot, 0.95)
    # cracks
    ck = np.zeros((H, W), np.uint8)
    for _ in range(4):
        x, y, a = g.uniform(v.u0, v.u0 + long), g.choice((top_, g.uniform(min(0.3, top_ - 0.5), top_))), g.uniform(-2.4, -0.8); q = [(x, y)]
        for _ in range(int(g.integers(8, 34))): a += g.normal(0, 0.38); q.append((q[-1][0] + 0.035 * np.cos(a), q[-1][1] + 0.035 * np.sin(a)))
        cv2.polylines(ck, [v.pts(q)], False, 255, 1, cv2.LINE_AA, 4)
    ck = ck.astype(np.float32) / 255; L.put((34, 31, 28), ck * 0.8); L.h -= ck * 0.002; L.put((104, 92, 74), cv2.GaussianBlur(ck, (0, 0), m(0.012)) * 0.7)
    # strikes of bullets and splinters: a pit with a ragged edge, pale dust round it, stones in it
    deb = tile('concrete_debris', H, W, px, 1.6, seed + 12); deb = deb.mean(-1, keepdims=True) * np.array([1.06, 1.0, 0.92]); inside = np.zeros((H, W), np.float32); dep = np.zeros((H, W), np.float32); halo = np.zeros((H, W), np.float32)
    for _ in range(max(2, int(2.6 * long * top_ / 3 + 1))):
        cx, cy = g.uniform(v.u0, v.u0 + long), g.uniform(min(0.5, top_ - 0.5), top_)
        for _ in range(int(g.integers(3, 13))):
            x, y, r = cx + g.normal(0, 0.17), cy + g.normal(0, 0.12), g.choice((0.012, 0.018, 0.026, 0.042), p=(0.4, 0.35, 0.18, 0.07)) * g.uniform(0.8, 1.3); y0, y1, x0, x1 = [int(q) for q in ((v.v1 - y - 3.2 * r) * px, (v.v1 - y + 3.2 * r) * px + 2, (x - v.u0 - 3.2 * r) * px, (x - v.u0 + 3.2 * r) * px + 2)]; sl = (slice(max(0, y0), max(1, y1)), slice(max(0, x0), max(1, x1)))
            if v.U[sl].size == 0: continue
            an = np.arctan2(v.V[sl] - y, v.U[sl] - x); d = np.hypot(v.U[sl] - x, v.V[sl] - y) / (r * (1 + 0.22 * np.sin(an * 3 + x * 90) + 0.14 * np.sin(an * 7 + y * 70))) + (fine[sl] - 0.5) * 0.5; inside[sl] = np.maximum(inside[sl], ramp(1.0, 0.9, d)); dep[sl] = np.minimum(dep[sl], -0.45 * r * np.clip(1 - d ** 2, 0, 1)); halo[sl] = np.maximum(halo[sl], ramp(2.6, 1.0, d) * 0.6)
    # what broke out for good
    p = np.stack([v.U, v.V, side * thick(prof, v.V)], -1).reshape(-1, 3); l, _ = B.deep(p); l = l.reshape(H, W); gone = ramp(0.0, 0.006, l); near = cv2.GaussianBlur(gone, (0, 0), m(0.03)); L.put((170, 164, 152), np.clip(halo + near * (1 - gone), 0, 1) * 0.42 * (0.6 + 0.8 * fine))
    br = np.maximum(inside, gone); L.put(deb * (0.92 + 0.35 * (mid[..., None] - 0.3)), br * 0.95, 0.95); L.h += dep + br * (fbm(H, W, m(0.03), seed + 13) - 0.5) * 0.006; L.ao *= 1 - 0.35 * br * ramp(0.6, 0.35, fine); L.put((74, 62, 48), gone * low * 0.5); return L


def bag_shape(seed):
    """A filled sack on its side: a pillow that sagged over what lies below, both ends sewn flat, folds running in from the seams."""
    r = np.random.default_rng(seed); NU, NV = 44, 36; u = np.linspace(-1, 1, NU); a = np.linspace(0, 2 * np.pi, NV + 1); X, Y = 0.285, 0.092; P = np.zeros((NU, NV + 1, 3)); ph = r.uniform(0, 6.28, 9); lop = r.uniform(-0.12, 0.12)
    for i, q in enumerate(u):
        e = np.clip(1 - np.abs(q) ** 3.6, 0, 1) ** 0.62; w = 0.172 * (0.86 + 0.14 * e) * (1 + 0.05 * np.sin(q * 3 + ph[0])); h = Y * e * (1 + lop * q) + 0.004; c, s = np.cos(a), np.sin(a); z = w * np.sign(c) * np.abs(c) ** 0.72; y = h * np.sign(s) * np.abs(s) ** 0.78; y = np.where(y < 0, y * 0.86, y)
        near = 1 - e; fold = 0.010 * near * np.sin(z * 95 + ph[1] + 2 * q) + 0.0050 * np.sin(z * 40 + q * 7 + ph[2]) * e + 0.004 * np.sin(q * 17 + z * 22 + ph[3]) * e; y = y + fold * np.sign(s) * np.abs(s) ** 0.5 + 0.006 * np.sin(q * 2.2 + ph[4]); y -= 0.020 * q ** 2 + 0.05 * z ** 2 / 0.1 * 0.3; P[i] = np.stack([np.full(NV + 1, q * X * (1 + 0.012 * np.sin(z * 30 + ph[5]))), y, z], 1)
    P[:, -1] = P[:, 0]; L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P[NU // 2], axis=0), axis=1))]; uv = np.stack([np.repeat((u[:, None] + 1) / 2, NV + 1, 1), np.repeat((L / L[-1])[None], NU, 0)], -1); m = grid(P, p=uv); m = m if (m.n * m.v).sum() > 0 else m.flipped(); n = m.n.reshape(NU, NV + 1, 3); q = n[:, 0] + n[:, -1]; q /= np.linalg.norm(q, axis=1, keepdims=True); n[:, 0] = n[:, -1] = q; m.n = n.reshape(-1, 3); return m


def strip_thin(m, target):
    """thin() welds the seam of the picture: keep both sides of it apart by a shift that is taken back."""
    s = m.p[:, 1] > 0.999; q = m.copy(); q.v = q.v + np.outer(s, [0, 0, 0.0006]); t = thin(q, target, 0.2, sharp=0.35); b = t.p[:, 1] > 0.999; t.v = t.v - np.outer(b, [0, 0, 0.0006]); return t


def paint_bag(w, h, px, seed, torn):
    v = View(0, w / px, 0, h / px, px, seed); v.w, v.h = w, h; H, W = v.h, v.w; r, c = np.mgrid[0:H, 0:W].astype(np.float32); v.U, v.V = (c + 0.5) / px, h / px - (r + 0.5) / px; m = lambda a: a * px; L = Layers(H, W); big, mid, fine = fbm(H, W, m(0.3), seed), fbm(H, W, m(0.07), seed + 1), fbm(H, W, m(0.015), seed + 2); hes = tile('hessian_230', H, W, px, 0.27, seed); lum = hes.mean(-1) / 110
    tone = np.array(((158, 136, 102), (146, 128, 98), (134, 122, 92), (150, 140, 118))[seed % 4], np.float32); L.c = hes * 0.45 + tone * (0.35 + 0.42 * lum[..., None]); L.c *= (0.72 + 0.45 * big)[..., None]; L.rough[:] = 0.93; L.h += (lum - 0.9) * 0.0011; ln = W / px; gi = H / px; y = v.V / gi
    # upper side: bleached, dusty; below: dark, damp
    up = 0.5 + 0.5 * np.sin(y * 2 * np.pi); L.c *= (0.66 + 0.42 * up)[..., None]; L.put((164, 154, 134), up ** 2 * ramp(0.4, 0.7, mid) * 0.45); L.put((58, 48, 36), ramp(0.52, 0.72, big * 0.6 + mid * 0.4) * 0.55, 0.85); L.put((40, 36, 32), ramp(0.60, 0.74, fbm(H, W, m(0.12), seed + 3)) * 0.45); L.put((92, 78, 58), ramp(0.55, 0.7, fine) * 0.25)
    # hem and stitches at both ends, the mark of a store
    for e in (0.035, ln - 0.035): d = np.abs(v.U - e); L.h += 0.0025 * ramp(0.010, 0.004, d); L.c *= (1 - 0.35 * np.exp(-((d - 0.011) / 0.003) ** 2))[..., None]; st = ramp(0.0022, 0.0010, np.abs(d - 0.004)) * ((v.V * 70) % 1 < 0.6); L.put((196, 186, 160), st * 0.8); L.h += st * 0.001
    if seed % 3 == 0: k = np.zeros((H, W), np.uint8); k = v.text(k, 'SAND 40 LB', ln / 2, gi * 0.25, 0.05, 'BarlowCondensed-SemiBold').astype(np.float32) / 255; L.put((44, 48, 40), k * ramp(0.65, 0.4, fine * 0.5 + mid * 0.5) * (0.5 + 0.5 * (lum > 0.8)) * 0.8)
    # folds, pulled threads, holes
    fold = np.abs(np.sin(v.V * 2 * np.pi / 0.055 + 5 * (mid - 0.5) + 3 * big)); edge = np.exp(-np.minimum(v.U, ln - v.U) / 0.07); L.h += fold * edge * 0.006 + (mid - 0.5) * 0.010; L.ao *= 1 - 0.45 * edge * (1 - fold) ** 2
    g = np.random.default_rng(seed + 5)
    if torn:
        x, q = ln * 0.55, gi * 0.12; a = np.arctan2(v.V - q, v.U - x); d = np.hypot((v.U - x) / 0.11, (v.V - q) / 0.035) + (fine - 0.5) * 0.7 + 0.2 * np.sin(a * 9); o = ramp(1.0, 0.92, d); L.put(tile('dense_sand', H, W, px, 0.5, seed) * 0.95, o, 0.95); L.h -= o * 0.006; L.ao *= 1 - 0.6 * np.exp(-((d - 0.98) / 0.07) ** 2); L.put((176, 158, 122), np.exp(-((d - 1.08) / 0.08) ** 2) * (noise(H, W, 2.5, seed + 8) > 0.5) * 0.7)
    for _ in range(5): x, q = g.uniform(0.06, ln - 0.06), g.uniform(0, gi); d = np.hypot(v.U - x, v.V - q) / g.uniform(0.005, 0.011) + (fine - 0.5); L.put((34, 28, 22), ramp(1.0, 0.7, d)); L.put((182, 164, 126), np.exp(-((d - 1.4) / 0.3) ** 2) * 0.5)
    return v, L


def spill(seed):
    """Sand that ran out: a flat fan against the foot of the wall (it lies at z = 0 and runs to +z)."""
    r = np.random.default_rng(seed); n, k = 26, 18; a = np.linspace(-1.45, 1.45, n); P = np.zeros((k, n, 3)); reach = 0.62 * (0.75 + 0.35 * np.sin(a * 2.3 + 1) * np.sin(a * 5 + seed) * 0.6 + 0.25 * np.cos(a)); t = np.linspace(0, 1, k)
    for i, q in enumerate(t): d = q * reach; P[i] = np.stack([d * np.sin(a) * 1.35, 0.135 * (1 - q) ** 1.6 * (1 + 0.12 * np.sin(a * 7 + q * 9)) - 0.006 * (q > 0.97), d * np.cos(a)], 1)
    m = grid(P); m = m if m.n[:, 1].sum() > 0 else m.flipped(); return thin(m, 330, 0.3)


def export_(tex, look_=None):
    A = Atlas(2048, 2464, PX); o = []; S = 'v_wall'; W4, H4 = 1.476, 3.0; TW = View(-W4 / 2, W4 / 2, -0.30, 0.30, PX, 5); EN = View(-0.31, 0.31, 0, 3.0, PX, 6); none = Bites(1); flat_ = [(0, 0.3), (3.0, 0.3)]
    for v in (TW, EN): v.R = paint.Rnd(3)
    A.put('E', 1776, 0, EN, paint_face(EN, flat_, 1, none, 90, 0, soot=0.2)); LT = paint_face(TW, [(-0.3, 0.3), (0.3, 0.3)], 1, none, 91, 0, soot=0); LT.put((104, 96, 82), 0.55 * ramp(0.3, 0.7, fbm(TW.h, TW.w, 60, 7)), 0.95); A.put('T', 1200, 2130, TW, LT)
    def face_uv(m, F, K, T='T', E='E'):
        n = m.n[m.t].sum(1); a = np.abs(n); ax = a.argmax(1); which = np.where(ax == 2, np.where(n[:, 2] > 0, 0, 1), np.where(ax == 1, 2, 3)); V, N, UV, Tr = [], [], [], []; at = 0
        for k, name in enumerate((F, K, T, E)):
            t = m.t[which == k]
            if not len(t): continue
            u, i = np.unique(t, return_inverse=True); q = m.v[u]; V.append(q); N.append(m.n[u]); Tr.append(i.reshape(-1, 3) + at); at += len(u); UV.append(A.uv(name, q[:, 2], q[:, 1]) if k == 3 else A.uv(name, np.clip(q[:, 0], -W4 / 2, W4 / 2) if k == 2 else q[:, 0], q[:, 2] if k == 2 else q[:, 1]))
        return Mesh(np.vstack(V), np.vstack(Tr), np.vstack(N)), np.vstack(UV)
    def bars(B, prof, i, kind):
        ps = []
        for c, r, w in B.b:
            if abs(w[2]) < 0.99: continue
            s = -np.sign(w[2]); z = s * (thick(prof, c[1]) - 0.020)
            for d in (-0.11, 0.03, 0.15): ps.append(tube([(c[0] + d, c[1] - r * 0.75, z), (c[0] + d + 0.006, c[1], z + s * 0.006), (c[0] + d - 0.004, c[1] + r * 0.75, z)], 0.0075, 5))
            ps.append(tube([(c[0] - r * 0.75, c[1] + 0.04, z - s * 0.012), (c[0] + r * 0.75, c[1] + 0.03, z - s * 0.012)], 0.006, 5))
        if ps: o.append((f'{kind}/{i}.bars', 'burnt', *export.flat(join(*ps))))
    for i in range(4):
        B = bitten(WALL, W4, 21 + i, big=(1, 0, 2, 1)[i]); 
        for j, s in enumerate((1, -1)): v = View(-W4 / 2, W4 / 2, 0, H4, PX, 400 + 10 * i + j); v.flip = s > 0; A.put(f'W{i}{j}', i * 444, j * 900, v, paint_face(v, WALL, s, B, 400 + 10 * i + j, posters=(1, 0, 2, 0, 0, 1, 1, 0)[2 * i + j], tag=(i, j) == (1, 0), soot=(0.0, 0.8, 0.35, 0.6)[(i + 2 * j) % 4]))
        o.append((f'twall/{i}', S, *face_uv(block(WALL, W4, B, 0.05, 620), f'W{i}0', f'W{i}1'))); bars(B, WALL, i, 'twall')
    for i in range(3):
        B = bitten(ROAD, 1.97, 51 + i, big=(0, 1, 0)[i], top=4, corner=2, edge_r=(0.03, 0.11)); v = View(-0.985, 0.985, 0, 1.1, PX, 500 + i); A.put(f'J{i}', i * 591, 1800, v, paint_face(v, ROAD, 1, B, 500 + i, posters=0, tag=i == 2, soot=(0.3, 0.8, 0)[i], stripes=i == 0)); o.append((f'jersey/{i}', S, *face_uv(block(ROAD, 1.97, B, 0.05, 480), f'J{i}', f'J{i}'))); bars(B, ROAD, i, 'jersey')
    for i in range(2):
        B = bitten(SLAB, 2.0, 71 + i, big=0, top=4, corner=3, edge_r=(0.03, 0.09)); v = View(-1.0, 1.0, 0, 1.1, PX, 520 + i); A.put(f'S{i}', i * 600, 2130, v, paint_face(v, SLAB, 1, B, 520 + i, posters=1 - i, tag=i == 1, soot=0.6 * i)); o.append((f'slab/{i}', S, *face_uv(block(SLAB, 2.0, B, 0.055, 420), f'S{i}', f'S{i}')))
    im = A.save(f'{tex}/v_wall')
    # sacks: 6 pictures of 512 x 680 (0.60 m x 0.80 m round it), the sand below
    G = Atlas(1536, 2048, 850)
    for i in range(6):
        v, L = paint_bag(512, 680, 850, 600 + i, i == 5); G.put(f'B{i}', (i % 3) * 512, (i // 3) * 680, v, L); m = strip_thin(bag_shape(600 + i), 230); lx, ly = 512 / 850, 680 / 850; o.append((f'bag/{i}', 'v_bag', m, G.uv(f'B{i}', m.p[:, 0] * lx, m.p[:, 1] * ly)))
    v = View(-0.9035, 0.9035, 0, 0.8, 850, 7); v = View.__new__(View); v.w, v.h, v.px, v.u0, v.v1, v.seed, v.top = 1536, 688, 850, 0.0, 688 / 850, 7, True; L = Layers(688, 1536); L.c = tile('dense_sand', 688, 1536, 850, 0.9, 3) * (0.82 + 0.3 * fbm(688, 1536, 200, 4)[..., None]); L.rough[:] = 0.96; L.h = (L.c.mean(-1) - 110) * 0.00004 + (fbm(688, 1536, 60, 5) - 0.5) * 0.006; L.put((92, 84, 70), ramp(0.5, 0.7, fbm(688, 1536, 90, 9)) * 0.35); G.put('sand', 0, 1360, v, L)
    for i in range(2): m = spill(3 + i); o.append((f'spill/{i}', 'v_bag', m, G.uv('sand', 0.9 + m.v[:, 0], 0.05 + m.v[:, 2])))
    im2 = G.save(f'{tex}/v_bag')
    if look_:
        cv2.imwrite(look_.replace('.pkl', '_a.jpg'), im[..., ::-1]); cv2.imwrite(look_.replace('.pkl', '_b.jpg'), im2[..., ::-1]); pic = dict(v_wall=im[..., ::-1], v_bag=im2[..., ::-1]); P = []
        for n, mat, m, uv in o:
            k, i = n.split('/'); i = int(i[0]); at = dict(twall=(-3 + 1.5 * i, 0, 0), jersey=(-2.2 + 2.0 * i, 0, 1.6), slab=(2.5 + 2.1 * i, 0, 1.6), bag=(-2.5 + 0.62 * i, 0.1, 2.8), spill=(1.8 + 1.5 * i, 0, 2.7))[k]; P.append((m.at(*at), (pic[mat], np.asarray(uv)) if mat in pic else (50, 60, 80)))
        cv2.imwrite(look_.replace('.pkl', '.png'), np.vstack([show(P, eye=(0.8, 1.8, 7), to=(0.4, 1.1, 0), fov=60, size=(1600, 900)), show(P, eye=(-1.0, 1.1, 4.4), to=(-0.9, 0.1, 2.6), fov=50, size=(1600, 800))]))
    return o
