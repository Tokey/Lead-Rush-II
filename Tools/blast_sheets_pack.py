"""py -3 Tools/blast_sheets_pack.py <folder of the simulated sheets> <folder of the solver's linear frames> <out folder> [name...]
The simulated fire and smoke sheets as ready GPU pictures for LR2BlastSheets and the shader LR2/FireSheet: BC7 (mode 6)
with mips, sizes and lamps in front, the whole gzipped. No decoding in the game but a gunzip on another thread.
Maps: 0 light from the right, top, front (roots, as the sheets hold them) and density; 1 emission (sRGB, share of
emissionScale); 2 light from the left, below, behind (roots), half size; 3 motion of the gas (u, v), quarter size.
The black column is packed once: the blasts and the far smoke columns (LR2SmokeColumns) read the same file."""
import sys, os, json, gzip, struct, time
import numpy as np
from PIL import Image
Image.MAX_IMAGE_PIXELS = None
ROOT = sys.argv[1].rstrip('/') + '/'
W4 = np.array([0,4,9,13,17,21,26,30,34,38,43,47,51,55,60,64], np.float32)

def bc7(img):
    """img: h x w x 4 uint8, first row = v 0. Returns bytes."""
    h, w, _ = img.shape
    blocks = img.reshape(h//4, 4, w//4, 4, 4).transpose(0, 2, 1, 3, 4).reshape(-1, 16, 4)
    out = np.empty((len(blocks), 2), np.uint64)
    for a in range(0, len(blocks), 65536):
        out[a:a+65536] = encode(blocks[a:a+65536].astype(np.float32))
    return out.astype('<u8').tobytes()

def quant(e):
    best = None
    for p in (0, 1):
        v = np.clip(np.round((e - p) / 2), 0, 127)
        err = ((v * 2 + p - e) ** 2).sum(1)
        if best is None: best, be, bp = v, err, np.zeros(len(e), np.uint64)
        else:
            m = err < be; best = np.where(m[:, None], v, best); bp[m] = p; be = np.minimum(be, err)
    return best.astype(np.uint64), bp

def encode(P):
    n = len(P)
    mean = P.mean(1)
    D = P - mean[:, None]
    cov = np.einsum('nki,nkj->nij', D, D)
    axis = P.max(1) - P.min(1) + 1e-3
    for _ in range(4):
        axis = np.einsum('nij,nj->ni', cov, axis) + 1e-6
        axis /= np.linalg.norm(axis, axis=1, keepdims=True) + 1e-12
    t = np.einsum('nki,ni->nk', D, axis)
    e0 = mean + axis * t.min(1)[:, None]; e1 = mean + axis * t.max(1)[:, None]
    for _ in range(2):   # indices, then the best ends for them
        d = e1 - e0
        u = np.clip(np.einsum('nki,ni->nk', P - e0[:, None], d) / ((d * d).sum(1)[:, None] + 1e-6), 0, 1)
        u = np.round(u * 15) / 15
        a, b = 1 - u, u
        aa = (a * a).sum(1); bb = (b * b).sum(1); ab = (a * b).sum(1)
        ax = np.einsum('nk,nki->ni', a, P); bx = np.einsum('nk,nki->ni', b, P)
        det = aa * bb - ab * ab
        ok = det > 1e-4
        det = np.where(ok, det, 1)
        f0 = (ax * bb[:, None] - bx * ab[:, None]) / det[:, None]
        f1 = (bx * aa[:, None] - ax * ab[:, None]) / det[:, None]
        e0 = np.where(ok[:, None], np.clip(f0, 0, 255), e0); e1 = np.where(ok[:, None], np.clip(f1, 0, 255), e1)
    q0, p0 = quant(e0); q1, p1 = quant(e1)
    v0 = (q0 * 2 + p0[:, None]).astype(np.float32); v1 = (q1 * 2 + p1[:, None]).astype(np.float32)
    d = v1 - v0
    u = np.clip(np.einsum('nki,ni->nk', P - v0[:, None], d) / ((d * d).sum(1)[:, None] + 1e-6), 0, 1)
    idx = np.abs(u[:, :, None] * 64 - W4[None, None]).argmin(2).astype(np.uint64)
    swap = idx[:, 0] >= 8
    idx[swap] = 15 - idx[swap]
    q0, q1 = np.where(swap[:, None], q1, q0), np.where(swap[:, None], q0, q1)
    p0, p1 = np.where(swap, p1, p0), np.where(swap, p0, p1)
    lo = np.full(n, 64, np.uint64)
    bit = 7
    for c in range(4):
        for q in (q0, q1):
            lo |= q[:, c] << np.uint64(bit); bit += 7
    lo |= p0 << np.uint64(63)
    hi = p1.copy()
    hi |= idx[:, 0] << np.uint64(1)
    for k in range(1, 16): hi |= idx[:, k] << np.uint64(4 * k)
    return np.stack([lo, hi], 1)

def srgb(x): return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(np.maximum(x, 0.0031308), 1 / 2.4) - 0.055)

def load(name): return np.asarray(Image.open(ROOT + name).convert('RGB'), np.float32)[::-1] / 255

def blur(x):
    """a small gauss (1 4 6 4 1 twice each way), no more than the blocks need"""
    for axis in (0, 1):
        for step in (1, 2):
            x = (6 * x + 4 * (np.roll(x, step, axis) + np.roll(x, -step, axis)) + np.roll(x, 2 * step, axis) + np.roll(x, -2 * step, axis)) / 16
    return x

def mips(x, count, gamma):
    """x: float h x w x 4 (linear values); the list of BC7 levels."""
    out = []
    for i in range(count):
        y = x
        if gamma: y = np.concatenate([srgb(x[..., :3]), x[..., 3:]], 2)
        out.append(bc7(np.clip(y * 255 + 0.5, 0, 255).astype(np.uint8)))
        if i + 1 < count:
            h, w, c = x.shape
            x = x.reshape(h // 2, 2, w // 2, 2, c).mean((1, 3), dtype=np.float32)
    return b''.join(out)

RAW = sys.argv[2].rstrip('/') + '/'
RAWS = {'fuel_a': 'fire_a', 'fuel_b': 'fire_b', 'burst': 'burst', 'pool_fire': 'pool'}

def raw_emission(name, meta, like):
    """the linear frames of the solver, if they are still there: the JPG of the sheets has blocks that the game's gain shows"""
    d = RAW + RAWS.get(name, '-')
    if not os.path.exists(d + '/000.npz'): return None
    cols, th, tw = meta['columns'], meta['tileHeight'], meta['tileWidth']
    sheet = np.zeros(like + (3,), np.float32)
    for i in range(meta['frames']):
        em = np.load(d + '/%03d.npz' % i)['em'].astype(np.float32)
        x, y = i % cols * tw, i // cols * th
        sheet[y:y + th, x:x + tw] = np.clip(em / meta['emissionScale'], 0, 1)
    # the faintest glow goes: added over a blue sky it reads as magenta, and close up its steps show as squares
    t = np.clip((sheet[..., 0] - 0.0008) / 0.0052, 0, 1)
    sheet *= (t * t * (3 - 2 * t))[..., None]
    return sheet[::-1]

def half(x):
    h, w, c = x.shape
    return x.reshape(h // 2, 2, w // 2, 2, c).mean((1, 3), dtype=np.float32)

def far(a, cell=32):
    """True where no density is within a cell of 32 px: there the light maps hold one value and pack to nothing."""
    h, w = a.shape
    there = a.reshape(h // cell, cell, w // cell, cell).max((1, 3)) > 0.002
    near = there.copy()
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            near |= np.roll(np.roll(there, dy, 0), dx, 1)
    return ~np.kron(near, np.ones((cell, cell), bool))

def pack(name, out):
    t0 = time.time()
    meta = json.load(open(ROOT + name + '.json'))
    n = meta['frames']
    am = load(name + '_a.jpg')
    a = np.clip((am[..., 0] - 0.012) / 0.988, 0, 1)
    empty = a <= 0.002
    maps = []
    count = 6
    lit = os.path.exists(ROOT + name + '_r.jpg')
    plus = np.zeros(a.shape + (4,), np.float32); plus[..., 3] = a
    if lit:
        r = load(name + '_r.jpg'); s = load(name + '_s.jpg')
        plus[..., 0] = r[..., 0]; plus[..., 1] = r[..., 2]; plus[..., 2] = s[..., 1]
        minus = np.ones(a.shape + (4,), np.float32)
        minus[..., 0] = r[..., 1]; minus[..., 1] = s[..., 0]; minus[..., 2] = s[..., 2]
        del r, s
        minus[far(a), :3] = 0.5
        small = half(minus)
        del minus
        maps.append((2, small.shape[1], small.shape[0], count - 1, mips(small, count - 1, False)))
        del small
    # the light maps are dilated past the edge (no rim can come): kept near the smoke, one value far from it
    plus[..., 3][empty] = 0
    gone = far(a)
    plus[gone, :3] = 0.5
    maps.insert(0, (0, plus.shape[1], plus.shape[0], count, mips(plus, count, False)))
    del plus
    move = np.ones(a.shape + (4,), np.float32); move[..., 0] = am[..., 1]; move[..., 1] = am[..., 2]; move[..., 2] = 0.5
    move[gone, 0] = 0.5; move[gone, 1] = 0.5
    move = half(half(move))
    maps.append((3, move.shape[1], move.shape[0], count - 2, mips(move, count - 2, False)))
    del move, am
    if os.path.exists(ROOT + name + '_e.jpg'):
        e = raw_emission(name, meta, a.shape)
        if e is not None:
            # the border of each tile empty, as the sheets have it
            th, tw = meta['tileHeight'], meta['tileWidth']
            y = np.minimum(np.arange(th), np.arange(th)[::-1]); x = np.minimum(np.arange(tw), np.arange(tw)[::-1])
            edge = (np.clip((y - 2) / 8, 0, 1)[:, None] * np.clip((x - 2) / 8, 0, 1)[None, :]).astype(np.float32)
            e *= np.tile(edge, (meta['rows'], meta['columns']))[..., None]
            print(name, 'from the raw frames')
        else:
            e = load(name + '_e.jpg')
            # the dim parts carry the blocks of the JPG, which the fourth power makes large: smoothed where it is dim
            soft = blur(e)
            keep = np.clip((soft.max(2) - 0.2) / 0.35, 0, 1)[..., None]
            e = soft + (e - soft) * keep
            e = (np.maximum(e - 0.04, 0) / 0.96) ** 4
            del soft, keep
        # the dimmest glow was pure red: a camera sees fire in soot as a dull orange
        e[..., 1] = np.maximum(e[..., 1], 0.17 * e[..., 0])
        e[..., 2] = np.maximum(e[..., 2], 0.012 * e[..., 0])
        x = np.zeros(a.shape + (4,), np.float32); x[..., :3] = e
        maps.append((1, x.shape[1], x.shape[0], count, mips(x, count, True)))
        del x, e
    glow = np.zeros((n, 3), np.float32)
    if 'glowR' in meta:
        glow = np.stack([meta['glowR'], meta['glowG'], meta['glowB']], 1).astype(np.float32)
    head = struct.pack('<4s4i5f', b'LR2S', 2, meta['columns'], meta['rows'], n, meta['seconds'], meta['pivotU'], meta['pivotV'], meta.get('emissionScale', 0), meta.get('motionScale', 0))
    head += np.asarray(meta['widthMetres'], '<f4').tobytes() + np.asarray(meta['heightMetres'], '<f4').tobytes() + glow.astype('<f4').tobytes()
    head += struct.pack('<fi', meta.get('glowPeak', 0), len(maps))
    path = out + '/blast_' + name + '.bytes'
    with gzip.GzipFile(path, 'wb', compresslevel=9, mtime=0) as z:
        z.write(head)
        for kind, w, h, c, data in maps:
            z.write(struct.pack('<5i', kind, w, h, c, len(data))); z.write(data)
    print(name, len(maps), 'maps', os.path.getsize(path) / 1e6, 'MB', 'motion', meta.get('motionScale'), 'scale', meta.get('emissionScale'), round(time.time() - t0), 's', flush=True)

out = sys.argv[3]
for name in sys.argv[4:] or ['fuel_a', 'fuel_b', 'burst', 'column_black', 'pool_fire']:
    pack(name, out)
