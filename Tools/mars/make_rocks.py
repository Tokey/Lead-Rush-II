"""The boulders of the Mars map: py -3 Tools/mars/make_rocks.py <folder with the Poly Haven 2k photographs> [out folder]
Seven shapes in two sorts (sandstone with beds, basalt with curved breaks), each with a dust cap, and the two photographed surfaces.
Every shape stays inside the round body the map had before (hulls.json: 42 points each), so nobody meets a boulder where there was none.
Writes Assets/LR2/Resources/LR2/Mars/rocks.bytes and rock_<sort>_<d|p>.jpg.bytes. Everything is seeded."""
import json, os, struct, sys
from multiprocessing import Pool
import cv2
import numpy as np
from scipy.spatial import ConvexHull
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from rock_mesh import simplify

LODS = (2400, 700, 220, 70, 16)      # triangles
CAPS = (420, 110)                    # of the dust cap, for the first and the second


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
    eq = ConvexHull(hull).equations; n, o = eq[:, :3], -eq[:, 3]
    def reach(nn, oo):
        k = d @ nn.T; return np.where(k > 1e-6, oo / np.maximum(k, 1e-6), 1e9).min(1)
    top = reach(n, o)
    # the broken sides: planes that cut a little into the old body
    cuts = []
    def cut(nn, deep): nn = np.array(nn) / np.linalg.norm(nn); cuts.append((nn, (hull @ nn).max() * (1 - deep)))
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
        marks = np.cumsum(0.07 + rng.random(60) ** 2 * 0.26); marks = marks[marks < 4.2]; back = rng.random(len(marks) + 1) ** 1.5 * 0.085
        b = np.searchsorted(marks, y); gap = np.min(np.abs(y[:, None] - marks[None]), axis=1)
        broken = np.clip(fbm(p * 2.1, 19, 3) * 2.2 + 0.55, 0, 1)
        r = r - side * (back[b] * broken + np.exp(-(gap / 0.014) ** 2) * 0.03 * broken)
    # knocks: bites out of the edges, hollow and with a sharp rim
    edge = np.where((two[:, 1] - two[:, 0] < 0.03) & (d[:, 1] > -0.5))[0]; p = d * r[:, None]
    for i in rng.choice(edge, 130 if sort else 44):
        nn = N[first[i]] + N[np.argsort(far[i])[1]] + rng.normal(size=3) * 0.25; nn /= np.linalg.norm(nn)
        big = 0.06 + R() ** 2 * 0.5; deep = min(0.012 + R() ** 2 * 0.085, big * 0.6); c = p[i] + nn * (big - deep)
        q = d * r[:, None] - c; near = np.linalg.norm(q, axis=1) < big * 1.35
        size = big * (1 + fbm(p[near] * (1.1 / big), 200 + int(i) % 97, 3) * 0.3)
        b = d[near] @ c; disc = b * b - (c @ c) + size ** 2
        r[near] = np.where(disc > 0, np.minimum(r[near], np.maximum(b - np.sqrt(np.maximum(disc, 0)), 0.55 * r[near])), r[near])
    # weather: hollows, then grain
    p = d * r[:, None]
    r -= np.maximum(0, fbm(p * 1.6, 300, 3) - 0.12) * (0.14 if sort == 0 else 0.07)
    r -= np.abs(fbm(p * 7, 310, 3)) * (0.03 if sort else 0.016) + np.maximum(0, fbm(p * 15, 320, 2) - 0.15) * 0.03
    r = np.minimum(r, top * 1.0)
    v = d * r[:, None]
    full = simplify(v, t, LODS)

    # dust: lies where it is level, deeper in hollows, thin to nothing at the edges
    fn = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]); vn = np.zeros_like(v)
    for j in range(3): np.add.at(vn, t[:, j], fn)
    import scipy.sparse as sp
    e = np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]]); A = sp.coo_matrix((np.ones(len(e)), (e[:, 0], e[:, 1])), (len(v),) * 2).tocsr(); A = A + A.T
    W = sp.diags(1 / np.asarray(A.sum(1)).ravel()) @ A
    def soft(x, k):
        for _ in range(k): x = 0.5 * x + 0.5 * (W @ x)
        return x
    sn = soft(vn, 10); sn /= np.linalg.norm(sn, axis=1)[:, None]
    low = soft(v, 60); level = soft(v, 8); hollow = ((low - v) * sn).sum(1)
    thick = (sn[:, 1] - 0.80) * 0.16 + np.clip(hollow, -0.03, 0.05) * 0.9 + fbm(v * 3.5, 400, 4) * 0.022 - 0.004
    thick = np.clip(thick, -0.05, 0.035); thick[sn[:, 1] < 0.45] = -0.05
    cv = np.where((thick > 0)[:, None], 0.35 * v + 0.65 * level, v) + np.array([0, 1, 0]) * thick[:, None]
    ct = t[(thick[t] > -0.004).sum(1) >= 1]
    caps = []
    if len(ct):
        u, inv = np.unique(ct, return_inverse=True); caps = simplify(cv[u], inv.reshape(-1, 3), CAPS, 4.0)
    print(kind, sort, 'r', round(r.min(), 2), round(r.max(), 2), 'of old', round(float((r / top).mean()), 3), 'cap', len(ct), [len(x[1]) for x in full], [len(x[1]) for x in caps], flush=True)
    return full, caps


def pack(stones, path):
    """int16 places (1/12000), uint16 corners. Order: sort, kind, 5 bodies, 2 caps."""
    b = bytearray(struct.pack('<4sii', b'LR2R', len(stones), len(LODS) + len(CAPS)))
    for full, caps in stones:
        for v, t in list(full) + list(caps) + [(np.zeros((0, 3)), np.zeros((0, 3), int))] * (len(CAPS) - len(caps)):
            b += struct.pack('<ii', len(v), len(t)) + np.round(v * 12000).astype('<i2').tobytes() + t.astype('<u2').tobytes()
    open(path, 'wb').write(b); print(path, len(b))


def bubbles(d, n, ao, size):
    """The holes that gas left in the lava: 2 to 14 mm wide (the picture covers 1.5 m), in swarms; the picture still joins at its edges."""
    rng = np.random.default_rng(77); deep = np.zeros((size, size)); a = np.arange(size) / size * 2 * np.pi
    ring = lambda k, s: fbm(np.stack([np.tile(np.cos(a) * k + s, size), np.tile(np.sin(a) * k, size) + np.repeat(np.cos(a) * k, size), np.repeat(np.sin(a) * k, size)], 1), 5 + s, 3).reshape(size, size)
    swarm = ring(1.1, 3)
    for _ in range(5500):
        x, y = rng.integers(0, size, 2)
        if swarm[y, x] + rng.random() * 0.35 < 0.16: continue
        r = 1.1 + rng.random() ** 3.5 * 4.2; sx, an = 1 + rng.random() * 0.7, rng.random() * 3.14; k = int(r * 1.8 + 2)
        g = np.arange(-k, k + 1); X, Y = np.meshgrid(g, g); u = (X * np.cos(an) + Y * np.sin(an)) / sx; v = -X * np.sin(an) + Y * np.cos(an)
        bowl = np.clip(1.15 - (u * u + v * v) / (r * r), 0, 1) ** 0.6 * r
        iy, ix = np.ix_((y + g) % size, (x + g) % size); deep[iy, ix] = np.maximum(deep[iy, ix], bowl)
    gx = (np.roll(deep, -1, 1) - np.roll(deep, 1, 1)) * 0.5; gy = (np.roll(deep, -1, 0) - np.roll(deep, 1, 0)) * 0.5
    n = n.copy(); n[..., 2] = np.clip(n[..., 2] + gx * 90, 0, 255); n[..., 1] = np.clip(n[..., 1] - gy * 90, 0, 255)      # file order b, g, r; y points up
    dark = np.clip(deep / 2.5, 0, 1)
    return d * (1 - 0.28 * dark)[..., None], n, ao * (1 - 0.3 * dark)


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
    out = sys.argv[2] if len(sys.argv) > 2 else root + '/Assets/LR2/Resources/LR2/Mars'; os.makedirs(out, exist_ok=True)
    photo(src, 'rock_face_03', 0, out); photo(src, 'seaside_rock', 1, out)
    H = [np.array(h) for h in json.load(open(os.path.dirname(os.path.abspath(__file__)) + '/hulls.json'))]
    with Pool(5) as pool: stones = pool.map(sculpt, [(k, s, H[k]) for s in (0, 1) for k in range(len(H))], 1)
    pack(stones, out + '/rocks.bytes')
