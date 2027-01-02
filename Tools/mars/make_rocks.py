"""The boulders of the Mars map: py -3 Tools/mars/make_rocks.py <folder with the Poly Haven 2k photographs> [out folder]
Seven shapes in two sorts (sandstone with beds, basalt with curved breaks), each with a dust cap, and the two photographed surfaces.
Every shape stays inside the round body the map had before (hulls.json: 42 points each), so nobody meets a boulder where there was none.
Writes Assets/LR2/Resources/LR2/Mars/rocks.bytes, rock_dust.jpg.bytes (the dust from above) and rock_<sort>_<d|p>.jpg.bytes (left out with --shapes). Everything is seeded."""
import json, os, struct, sys
from multiprocessing import Pool
import cv2
import numpy as np
import scipy.sparse as sp
from scipy.interpolate import LinearNDInterpolator
from scipy.spatial import ConvexHull, cKDTree
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from rock_mesh import simplify

LODS = (2400, 700, 220, 70, 16)      # triangles
CAPS = (0, 2)                        # the bodies that carry a sheet of dust: the same triangles, lifted by its depth
CELL, WIDE = 160, 1.7                # the picture of the dust from above: points and width for one stone


def ico(level):
    g = (1 + 5 ** 0.5) / 2
    v = np.array([(-1, g, 0), (1, g, 0), (-1, -g, 0), (1, -g, 0), (0, -1, g), (0, 1, g), (0, -1, -g), (0, 1, -g), (g, 0, -1), (g, 0, 1), (-g, 0, -1), (-g, 0, 1)], float)
    t = np.array([0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8, 3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1]).reshape(-1, 3)
    v /= np.linalg.norm(v, axis=1)[:, None]
    for _ in range(level):
        e = np.sort(np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]]), axis=1)
        u, inv = np.unique(e, axis=0, return_inverse=True)
        inv = inv.reshape(-1); m = v[u].sum(1); m /= np.linalg.norm(m, axis=1)[:, None]
        n = len(t); ab, bc, ca = (inv[:n] + len(v), inv[n:2 * n] + len(v), inv[2 * n:] + len(v))
        v = np.concatenate([v, m])
        t = np.concatenate([np.stack(x, 1) for x in ((t[:, 0], ab, ca), (t[:, 1], bc, ab), (t[:, 2], ca, bc), (ab, bc, ca))])
    return v, t


def noise(p, seed):
    """Gradient noise, about -1 to 1."""
    i = np.floor(p).astype(np.int64); f = p - i; w = f * f * f * (f * (f * 6 - 15) + 10); out = np.zeros(len(p))
    for c in range(8):
        o = np.array([c & 1, c >> 1 & 1, c >> 2 & 1]); k = i + o
        h = (k[:, 0] * 374761393 + k[:, 1] * 668265263 + k[:, 2] * 2147483647 + seed * 1442695041) & 0xffffffff
        h = ((h ^ (h >> 13)) * 1274126177) & 0xffffffff; h ^= h >> 16
        z = (h & 0xffff) / 32767.5 - 1; a = (h >> 16) / 65536 * 2 * np.pi; r = np.sqrt(np.maximum(0, 1 - z * z))
        g = np.stack([r * np.cos(a), r * np.sin(a), z], 1)
        out += (g * (f - o)).sum(1) * np.prod(np.where(o == 1, w, 1 - w), axis=1)
    return out * 1.5


def fbm(p, seed, n=4, gain=0.5):
    s, a, t = 0, 1, 0
    for i in range(n): s = s + noise(p * 2 ** i, seed + i * 31) * a; t += a; a *= gain
    return s / t


def sculpt(job):
    kind, sort, hull = job
    rng = np.random.default_rng(4330 + kind * 17 + sort * 1009); R = rng.random
    d, t = ico(6)
    # No egg: the body is the old one together with its own outline from above let down into the ground, so it stands upright below its widest
    # place and nobody who walks meets more of it. The breaks go down the same way; pushed out afterwards it had shelves like planks.
    hull = np.concatenate([hull, hull[hull[:, 1] < 0.5] * [0.95, 0, 0.95] + [0, -0.9, 0]])
    eq = ConvexHull(hull).equations; n, o = eq[:, :3], -eq[:, 3]
    def reach(nn, oo):
        k = d @ nn.T; return np.where(k > 1e-6, oo / np.maximum(k, 1e-6), 1e9).min(1)
    top = reach(n, o)
    # the broken sides: planes that cut a little into the old body
    cuts = []
    def cut(nn, deep): nn = np.array(nn, float); nn[1] = max(nn[1], 0.04 * np.hypot(nn[0], nn[2])); nn /= np.linalg.norm(nn); cuts.append((nn, (hull @ nn).max() * (1 - deep)))
    yaw = R() * 6.28
    if sort == 0:        # sandstone: a bed on top, upright joints, a few odd breaks
        bed = np.array([R() * 0.3 - 0.15, 1, R() * 0.3 - 0.15]); bed /= np.linalg.norm(bed)
        cut(bed, 0.12 + R() * 0.1); cut([R() - 0.5, 0.9, R() - 0.5], 0.1)
        for i in range(6):
            a = yaw + i * 1.047 + R() * 0.55 - 0.27; cut([np.cos(a), R() * 0.5 - 0.12, np.sin(a)], 0.08 + R() * 0.17)
        for i in range(5): cut(rng.normal(size=3) * [1, 0.7, 1] + [0, 0.3, 0], 0.07 + R() * 0.14)
    else:                # basalt: many flat breaks, sharp against each other
        bed = np.array([0, 1, 0.0])
        for i in range(7):
            a = yaw + i * 0.9 + R() * 0.7; cut([np.cos(a), R() * 1.1 - 0.3, np.sin(a)], 0.08 + R() * 0.2)
        for i in range(6): cut(rng.normal(size=3) + [0, 0.45, 0], 0.06 + R() * 0.2)
    N = np.array([c[0] for c in cuts]); O = np.array([c[1] for c in cuts])
    base = np.minimum(top, reach(N, O)); p = d * base[:, None]
    # every break has its own unevenness: where two meet, the edge runs crooked and stays sharp
    k = d @ N.T; far = np.full((len(d), len(N)), 1e9)
    amp = 0.03 if sort == 0 else 0.034
    for i in range(len(N)):
        m = k[:, i] > 0.05
        q = p[m] + i * 7.3
        uneven = fbm(q * 1.7, 50 + i, 3) * amp * 1.6 + np.abs(fbm(q * 4.5, 90 + i, 3)) * amp - amp * 0.6
        if sort == 1: uneven += np.sin((q @ (N[(i + 3) % len(N)])) * 26 + fbm(q * 2, 7, 2) * 5) * 0.0035     # the ripple of a shell-like break
        far[m, i] = (O[i] + uneven) / k[m, i]
    r = np.minimum(far.min(1), top)
    first = far.argmin(1); two = np.sort(far, axis=1)[:, :2]
    if sort == 0:        # beds: some harder, some worn back, a dark gap between
        p = d * r[:, None]; side = 1 - np.clip((np.abs((d @ bed)) - 0.55) / 0.3, 0, 1)
        y = p @ bed + fbm(p * 1.3, 11, 3) * 0.07 + 2
        marks = np.cumsum(0.13 + rng.random(60) ** 2 * 0.26); marks = marks[marks < 4.2]; back = rng.random(len(marks) + 1) ** 1.5 * 0.07
        b = np.searchsorted(marks, y); gap = np.min(np.abs(y[:, None] - marks[None]), axis=1)
        broken = np.clip(fbm(p * 2.1, 19, 3) * 2.2 + 0.55, 0, 1)
        # from one bed to the next within 9 cm: a step between two single points came out as a row of teeth
        o_ = np.argmin(np.abs(y[:, None] - marks[None]), axis=1); k_ = np.clip((y - marks[o_]) / 0.09 + 0.5, 0, 1); k_ = k_ * k_ * (3 - 2 * k_)
        worn = np.where(gap < 0.045, back[o_] * (1 - k_) + back[o_ + 1] * k_, back[b])
        r = r - side * (worn * broken + np.exp(-(gap / 0.045) ** 2) * 0.03 * broken)
    # knocks: bites out of the edges, hollow and with a sharp rim
    edge = np.where((two[:, 1] - two[:, 0] < 0.03) & (d[:, 1] > -0.5))[0]; p = d * r[:, None]
    for i in rng.choice(edge, 90 if sort else 22):
        nn = N[first[i]] + N[np.argsort(far[i])[1]] + rng.normal(size=3) * 0.25; nn /= np.linalg.norm(nn)
        big = (0.11 if sort else 0.17) + R() ** 2 * 0.5; deep = min(0.012 + R() ** 2 * 0.085, big * 0.6); c = p[i] + nn * (big - deep)
        q = d * r[:, None] - c; near = np.linalg.norm(q, axis=1) < big * 1.35
        size = big * (1 + fbm(p[near] * (1.1 / big), 200 + int(i) % 97, 3) * 0.3)
        b = d[near] @ c; disc = b * b - (c @ c) + size ** 2
        r[near] = np.where(disc > 0, np.minimum(r[near], np.maximum(b - np.sqrt(np.maximum(disc, 0)), 0.55 * r[near])), r[near])
    # weather: hollows, then grain
    p = d * r[:, None]
    r -= np.maximum(0, fbm(p * 1.6, 300, 3) - 0.12) * (0.1 if sort == 0 else 0.07)
    r -= np.abs(fbm(p * 4, 310, 2)) * (0.03 if sort else 0.022)        # finer than this is the picture's work: on 10 cm triangles it looked like crumpled paper
    r = np.minimum(r, top * 1.0)
    e = np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]]); A = sp.coo_matrix((np.ones(len(e)), (e[:, 0], e[:, 1])), (len(d),) * 2).tocsr(); A = A + A.T
    W = sp.diags(1 / np.asarray(A.sum(1)).ravel()) @ A
    for _ in range(3): r = np.minimum(0.55 * r + 0.45 * (W @ r), top)       # what is narrower than the points lie apart is only teeth
    for _ in range(3 if sort else 14): r = np.minimum(r + 0.6 * np.maximum(0, W @ r - r), top)       # narrow folds fill up, the broken edges stay: folds were what looked like crumpled paper
    v = d * r[:, None]
    full = simplify(v, t, LODS)

    # dust: lies where it is level, deeper in hollows, thin to nothing at the edges
    fn = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]); vn = np.zeros_like(v)
    for j in range(3): np.add.at(vn, t[:, j], fn)
    def soft(x, k):
        for _ in range(k): x = 0.5 * x + 0.5 * (W @ x)
        return x
    sn = soft(vn, 10); sn /= np.linalg.norm(sn, axis=1)[:, None]
    low = soft(v, 60); level = soft(v, 8); hollow = ((low - v) * sn).sum(1)
    thick = (sn[:, 1] - 0.76) * 0.16 + np.clip(hollow, -0.03, 0.05) * 0.9 + fbm(v * 3.5, 400, 4) * 0.022 - 0.001
    thick = np.clip(thick, -0.05, 0.035); thick[sn[:, 1] < 0.45] = -0.05
    steep = soft(vn, 6); steep = steep[:, 1] / np.linalg.norm(steep, axis=1)
    thick = np.maximum(thick - np.clip((0.83 - steep) / 0.16, 0, 1) * 0.06, -0.05)
    # seen from above: where it lies, without crumbs and threads, and how far every point is from its edge
    top_ = sn[:, 1] > 0; g = (np.arange(CELL) + 0.5) / CELL * WIDE - WIDE / 2; X, Z = np.meshgrid(g, g)
    depth = LinearNDInterpolator(v[top_][:, [0, 2]], thick[top_], -0.05)(X, Z)
    assert depth[[0, -1]].max() <= 0 and depth[:, [0, -1]].max() <= 0        # all of it lies within the field
    bv, bt = full[0]; f_ = np.cross(bv[bt[:, 1]] - bv[bt[:, 0]], bv[bt[:, 2]] - bv[bt[:, 0]]); up_ = f_[:, 1] / np.maximum(np.linalg.norm(f_, axis=1), 1e-12)
    steep_ = np.zeros((CELL, CELL), np.uint8); flat2 = np.round(((bv[:, [0, 2]] + WIDE / 2) / WIDE * CELL - 0.5) * 16).astype(np.int32)
    for k_ in np.where((up_ < 0.76) & (bv[bt][:, :, 1].mean(1) > 0))[0]: cv2.fillPoly(steep_, [flat2[bt[k_]]], 1, shift=4); cv2.polylines(steep_, [flat2[bt[k_]]], True, 1, 1, shift=4)
    steep_ = cv2.dilate(steep_, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (7, 7)))      # the picture lies on from above: on a steep face it came out as drips. Its loose edge needs 3 cm
    on = cv2.morphologyEx(((depth > 0) & (steep_ == 0)).astype(np.uint8), cv2.MORPH_OPEN, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5)))
    for on_ in (0, 1):       # crumbs away, then pin holes shut
        m, lab, st, _ = cv2.connectedComponentsWithStats((on == 1 - on_).astype(np.uint8), connectivity=4)
        for i in range(1, m):
            if st[i, cv2.CC_STAT_AREA] * (WIDE / CELL) ** 2 < (0.035 if on_ == 0 else 0.006) and not (on_ and steep_[lab == i].any()): on[lab == i] = on_
    far_ = (cv2.distanceTransform(on, cv2.DIST_L2, 5) - cv2.distanceTransform(1 - on, cv2.DIST_L2, 5)) * WIDE / CELL
    cover = np.clip(0.5 + far_ / 0.24, 0, 1)
    tree = cKDTree(v / np.linalg.norm(v, axis=1)[:, None]); caps = []
    for level_ in CAPS:
        bv, bt = full[level_]; near_ = tree.query(bv / np.linalg.norm(bv, axis=1)[:, None])[1]
        pts = np.stack([bv[bt] @ [1, 0, 0], bv[bt] @ [0, 0, 1]], 2); w = np.array([(1, 0, 0), (0, 1, 0), (0, 0, 1), (.5, .5, 0), (0, .5, .5), (.5, 0, .5), (.33, .33, .34)])
        at = np.clip(((np.einsum('kc,tcj->tkj', w, pts) + WIDE / 2) / WIDE * CELL).astype(int), 0, CELL - 1)
        ct = bt[(cover[at[..., 1], at[..., 0]].max(1) > 0.3) & (sn[near_][bt][:, :, 1].min(1) > 0.1)]
        if not len(ct): caps.append((np.zeros((0, 3)), np.zeros((0, 3), int))); continue
        q_ = np.clip(((bv[:, [0, 2]] + WIDE / 2) / WIDE * CELL).astype(int), 0, CELL - 1)
        cv_ = bv + sn[near_] * 0.0025 + np.array([0, 1, 0]) * (np.clip(thick[near_], 0, 0.02) * np.clip((cover[q_[:, 1], q_[:, 0]] - 0.74) / 0.26, 0, 1))[:, None]      # nothing anywhere near its ragged edge, or one looks under it
        u, inv = np.unique(ct, return_inverse=True); caps.append((cv_[u], inv.reshape(-1, 3)))
    print(kind, sort, 'r', round(r.min(), 2), round(r.max(), 2), 'of old', round(float((r / top).mean()), 3), 'dust', round(float(on.mean()) * WIDE ** 2, 2), [len(x[1]) for x in full], [len(x[1]) for x in caps], flush=True)
    return full, caps, cover


def pack(stones, path):
    """int16 places (1/12000), uint16 corners. Order: sort, kind, 5 bodies, 2 caps."""
    b = bytearray(struct.pack('<4sii', b'LR2R', len(stones), len(LODS) + len(CAPS)))
    for full, caps, _ in stones:
        for v, t in list(full) + list(caps):
            b += struct.pack('<ii', len(v), len(t)) + np.round(v * 12000).astype('<i2').tobytes() + t.astype('<u2').tobytes()
    open(path, 'wb').write(b); print(path, len(b))


def bubbles(d, n, ao, size):
    """The holes that gas left in the lava: few wide ones (to 4 cm), many small, in swarms, run into each other and out of round. Real hollows:
    the wall toward the light is dark, the one across and the worn lip are lit. The picture covers 1.5 m and still joins at its edges."""
    rng = np.random.default_rng(77); h = np.zeros((size, size)); lip = np.zeros((size, size)); a = np.arange(size) / size * 2 * np.pi
    ring = lambda k, s, o=3: fbm(np.stack([np.tile(np.cos(a) * k + s, size), np.tile(np.sin(a) * k, size) + np.repeat(np.cos(a) * k, size), np.repeat(np.sin(a) * k, size)], 1), 5 + s, o).reshape(size, size)
    swarm = ring(1.1, 3); wx, wy = ring(14, 21) * 7, ring(14, 47) * 7
    sizes = np.sort(np.minimum(1.5 * (1 - rng.random(2600)) ** (-1 / 1.9), 14))[::-1]
    for r in sizes:
        x, y = rng.integers(0, size, 2)
        if swarm[y, x] + rng.random() * 0.35 < 0.2: continue
        sx, an = 1 + rng.random() ** 2 * 1.1, rng.random() * 3.14; k = int(r * 2.6 + 8); g = np.arange(-k, k + 1); X, Y = np.meshgrid(g, g); ix_ = np.ix_((y + g) % size, (x + g) % size)
        q = min(1, r / 6); X = X + (wx[ix_] - wx[y, x]) * q; Y = Y + (wy[ix_] - wy[y, x]) * q
        u = (X * np.cos(an) + Y * np.sin(an)) / sx; v = -X * np.sin(an) + Y * np.cos(an); e = np.sqrt(u * u + v * v) / r
        deep = r * (0.5 if r < 5 else 0.5 - 0.018 * (r - 5)) * (0.7 + rng.random() * 0.4)
        bowl = -deep * np.clip(1 - e ** 2.6, 0, 1); rim = np.exp(-((e - 1.12) / 0.2) ** 2)
        h[ix_] = np.minimum(h[ix_], bowl); lip[ix_] = np.maximum(lip[ix_], rim * min(r * 0.16, 1.0))
    lip *= np.clip(1 + h / 1.0, 0, 1); h = cv2.GaussianBlur(np.pad(h + lip, 8, mode='wrap'), (0, 0), 0.7)[8:-8, 8:-8]
    gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5; gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5
    nx, ny = n[..., 2] / 127.5 - 1, n[..., 1] / 127.5 - 1; nz = np.sqrt(np.clip(1 - nx * nx - ny * ny, 0.05, 1)); inside = np.clip(-h / 1.5, 0, 1)
    sx_, sy_ = nx / nz * (1 - 0.6 * inside) - gx, ny / nz * (1 - 0.6 * inside) + gy; l = np.sqrt(sx_ ** 2 + sy_ ** 2 + 1)       # file order b, g, r; y points up
    n = n.copy(); n[..., 2] = (sx_ / l + 1) * 127.5; n[..., 1] = (sy_ / l + 1) * 127.5
    dark = np.clip(-h / 5, 0, 1); edge = np.clip(lip * 1.6, 0, 1) * (h > -0.4)
    return d * (1 - 0.2 * dark + 0.16 * edge)[..., None], n, ao * (1 - 0.18 * dark)


def photo(src, name, sort, out, size=1024):
    rd = lambda k, e='jpg', f=cv2.IMREAD_COLOR: cv2.resize(cv2.imread(f'{src}/{name}_{k}.{e}', f), (size, size), interpolation=cv2.INTER_AREA)
    d = rd('diff').astype(float); n = rd('nor', 'png').astype(float); ao = rd('ao', 'jpg', 0).astype(float); ro = rd('rough', 'jpg', 0).astype(float)
    # even out the large light and dark, so that the picture does not repeat as blotches; mean to one grey, the map tints it
    wide = cv2.GaussianBlur(np.tile(d, (3, 3, 1)), (0, 0), size / 7)[size:2 * size, size:2 * size]
    d = d * (1 - 0.6 + 0.6 * wide.mean((0, 1)) / wide); d *= 176 / d.mean((0, 1))
    grey = d.mean(2, keepdims=True); d = grey + (d - grey) * 0.7; d = 176 + (d - 176) * (1.12 if sort else 1.05)
    if sort: d, n, ao = bubbles(d, n, ao, size)
    cv2.imwrite(f'{out}/_.jpg', np.clip(d, 0, 255), [cv2.IMWRITE_JPEG_QUALITY, 90]); os.replace(f'{out}/_.jpg', f'{out}/rock_{sort}_d.jpg.bytes')
    p = np.stack([ao, n[..., 1], n[..., 2]], 2)     # file order b, g, r = light in the hollows, y, x
    cv2.imwrite(f'{out}/_.jpg', p, [cv2.IMWRITE_JPEG_QUALITY, 92, cv2.IMWRITE_JPEG_SAMPLING_FACTOR, cv2.IMWRITE_JPEG_SAMPLING_FACTOR_444]); os.replace(f'{out}/_.jpg', f'{out}/rock_{sort}_p.jpg.bytes')
    print(name, 'rough', ro.mean().round(), ro.std().round(1), 'ao', ao.mean().round(), [os.path.getsize(f'{out}/rock_{sort}_{k}.jpg.bytes') for k in 'dp'])


if __name__ == '__main__':
    src = sys.argv[1]; root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    out = sys.argv[2] if len(sys.argv) > 2 and sys.argv[2][0] != '-' else root + '/Assets/LR2/Resources/LR2/Mars'; os.makedirs(out, exist_ok=True)
    if '--shapes' not in sys.argv: photo(src, 'rock_face_03', 0, out); photo(src, 'seaside_rock', 1, out)
    H = [np.array(h) for h in json.load(open(os.path.dirname(os.path.abspath(__file__)) + '/hulls.json'))]
    with Pool(5) as pool: stones = pool.map(sculpt, [(k, s, H[k]) for s in (0, 1) for k in range(len(H))], 1)
    pack(stones, out + '/rocks.bytes')
    sheet = np.zeros((4 * CELL, 4 * CELL), np.uint8)        # four to a row, the first row at the bottom as the game reads it
    for i, s in enumerate(stones): sheet[i // 4 * CELL:(i // 4 + 1) * CELL, i % 4 * CELL:(i % 4 + 1) * CELL] = np.round(s[2] * 255)
    cv2.imwrite(out + '/_.jpg', sheet[::-1], [cv2.IMWRITE_JPEG_QUALITY, 92]); os.replace(out + '/_.jpg', out + '/rock_dust.jpg.bytes')
