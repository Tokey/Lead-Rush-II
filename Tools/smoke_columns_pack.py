"""py -3 Tools/smoke_columns_pack.py <folder of the simulated sheets> <out folder>
The simulated smoke column (column_black: six-way light maps) as ready GPU pictures for LR2SmokeSheet: BC7 (mode 6)
with mips, the sizes in front, the whole gzipped. The same file form and encoder as the blast sheets (LR2BlastSheets).
Maps: 0 light atlas for LR2/ParticleLit (R right - left, G top - bottom, B front - back, each about 0.55; A density, linear),
2 lit from below (grey: what a fire at its foot lights), half size. The mirrored column is made in the game."""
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

def pack(name, out):
    t0 = time.time()
    meta = json.load(open(ROOT + name + '.json'))
    n = meta['frames']
    a = np.clip((load(name + '_a.jpg')[..., 0] - 0.012) / 0.988, 0, 1)
    r = load(name + '_r.jpg') ** 2; s = load(name + '_s.jpg') ** 2
    atlas = np.empty(a.shape + (4,), np.float32)
    atlas[..., 0] = np.clip(0.55 + 0.85 * (r[..., 0] - r[..., 1]), 0, 1)
    atlas[..., 1] = np.clip(0.55 + 0.85 * (r[..., 2] - s[..., 0]), 0, 1)
    atlas[..., 2] = np.clip(0.55 + 0.85 * (s[..., 1] - s[..., 2]), 0, 1)
    atlas[..., 3] = a
    below = s[..., 0] * a
    del r, s
    # empty parts: one value, so they pack to nothing
    atlas[a <= 0.002] = (0.55, 0.55, 0.55, 0)
    count = 6
    maps = [(0, atlas.shape[1], atlas.shape[0], count, mips(atlas, count, False))]
    del atlas
    b = 0.25 * (below[0::2, 0::2] + below[1::2, 0::2] + below[0::2, 1::2] + below[1::2, 1::2])
    x = np.ones(b.shape + (4,), np.float32); x[..., :3] = b[..., None]
    maps.append((2, x.shape[1], x.shape[0], 5, mips(x, 5, False)))
    head = struct.pack('<4s4i4f', b'LR2S', 1, meta['columns'], meta['rows'], n, meta['seconds'], meta['pivotU'], meta['pivotV'], 0)
    head += np.asarray(meta['widthMetres'], '<f4').tobytes() + np.asarray(meta['heightMetres'], '<f4').tobytes() + np.zeros((n, 3), '<f4').tobytes()
    head += struct.pack('<fi', 0, len(maps))
    path = out + '/smoke_' + name + '.bytes'
    with gzip.GzipFile(path, 'wb', compresslevel=9, mtime=0) as z:
        z.write(head)
        for kind, w, h, c, data in maps:
            z.write(struct.pack('<5i', kind, w, h, c, len(data))); z.write(data)
    print(name, len(maps), 'maps', os.path.getsize(path) / 1e6, 'MB', round(time.time() - t0), 's', flush=True)

out = sys.argv[2]
os.makedirs(out, exist_ok=True)
pack('column_black', out)
