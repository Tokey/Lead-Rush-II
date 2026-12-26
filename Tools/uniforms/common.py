"""UV rasteriser, 3D noise and the small maths the soldier picture tools share."""
import numpy as np
from scipy import ndimage
from PIL import Image


_LATTICE = np.random.default_rng(20261226).random(1 << 21).astype(np.float32)     # 128 cubed, repeats


def noise(p, freq, seed):
    """Value noise 0..1 at points p (..., 3) in metres, freq cycles a metre (a number or one per axis)."""
    q = np.multiply(p, np.asarray(freq, np.float32), dtype=np.float32)
    f = np.floor(q)
    t = q - f
    t *= t * (3 - 2 * t)
    i = f.astype(np.int32)
    del q, f
    i += np.array([seed * 37 % 128, seed * 59 % 128, seed * 83 % 128], np.int32)
    x0, y0, z0 = i[..., 0] & 127, (i[..., 1] & 127) << 7, (i[..., 2] & 127) << 14
    x1, y1, z1 = (i[..., 0] + 1) & 127, ((i[..., 1] + 1) & 127) << 7, ((i[..., 2] + 1) & 127) << 14
    tx, ty, tz = t[..., 0], t[..., 1], t[..., 2]

    def line(o):
        a = _LATTICE.take(x0 | o)
        a += (_LATTICE.take(x1 | o) - a) * tx
        return a

    near = line(y0 | z0)
    near += (line(y1 | z0) - near) * ty
    far = line(y0 | z1)
    far += (line(y1 | z1) - far) * ty
    near += (far - near) * tz
    return near


def fbm(p, freq, seed, octaves=3, gain=0.5):
    s, a, total, f = 0, 1.0, 0.0, np.asarray(freq, np.float32)
    for o in range(octaves):
        s = s + a * noise(p, f, seed + o * 17)
        total += a
        a *= gain
        f = f * 2.13
    return s / total


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def mix(a, b, t):
    """Lerp of colour arrays (..., 3) by a weight (...)."""
    return a + (np.asarray(b, np.float32) - a) * np.asarray(t, np.float32)[..., None]


def rgb(r, g, b):
    return np.array([r, g, b], np.float32) / 255.0


def raster(size, tri_uv, tri_pos, tri_nrm, tri_id):
    """Draw triangles into the UV square. Returns pos, nrm (size,size,3), ids (size,size, -1 empty); row 0 is v = 1."""
    pos = np.zeros((size, size, 3), np.float32)
    nrm = np.zeros((size, size, 3), np.float32)
    ids = np.full((size, size), -1, np.int32)
    for k in range(len(tri_uv)):
        uv = tri_uv[k] - np.floor(tri_uv[k].mean(0))
        xy = np.stack([uv[:, 0] * size - 0.5, (1 - uv[:, 1]) * size - 0.5], 1)
        x0, y0 = np.maximum(np.floor(xy.min(0)).astype(int), 0)
        x1, y1 = np.minimum(np.ceil(xy.max(0)).astype(int), size - 1)
        if x1 < x0 or y1 < y0:
            continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1), np.arange(y0, y1 + 1))
        a, b, c = xy
        den = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
        if abs(den) < 1e-9:
            continue
        w0 = ((b[1] - c[1]) * (gx - c[0]) + (c[0] - b[0]) * (gy - c[1])) / den
        w1 = ((c[1] - a[1]) * (gx - c[0]) + (a[0] - c[0]) * (gy - c[1])) / den
        w2 = 1 - w0 - w1
        inside = (w0 >= -0.02) & (w1 >= -0.02) & (w2 >= -0.02)
        if not inside.any():
            continue
        w = np.stack([w0[inside], w1[inside], w2[inside]], 1)
        yy, xx = gy[inside], gx[inside]
        pos[yy, xx] = w @ tri_pos[k]
        n = w @ tri_nrm[k]
        nrm[yy, xx] = n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-6)
        ids[yy, xx] = tri_id[k]
    return pos, nrm, ids


def dilate(ids, *maps):
    """Every empty texel takes the nearest drawn one, so island edges never sample nothing."""
    idx = ndimage.distance_transform_edt(ids < 0, return_distances=False, return_indices=True)
    return [m[tuple(idx)] for m in (ids,) + maps]


def resize(a, size, order=1):
    """Bilinear (order 1) resize of an (h,w) or (h,w,c) float array, texel centres aligned."""
    if a.shape[0] == size:
        return a
    if a.ndim == 3:
        return np.stack([resize(a[..., i], size, order) for i in range(a.shape[2])], 2)
    mode = Image.BILINEAR if order == 1 else Image.NEAREST
    if order == 0:
        ix = ((np.arange(size) + 0.5) * a.shape[0] / size).astype(int)
        return a[ix][:, ix]
    return np.asarray(Image.fromarray(a.astype(np.float32), 'F').resize((size, size), mode), np.float32)


def load(path, size=None):
    im = Image.open(path).convert('RGB')
    if size:
        im = im.resize((size, size), Image.BICUBIC)
    return np.asarray(im, np.float32) / 255.0


def save(path, a):
    Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)).save(path, compress_level=4)


def metres_per_texel(pos, ids):
    """Metres along the surface for one texel to the right and one texel up (medians fill the seams)."""
    out = []
    for axis in (1, 0):
        d = np.linalg.norm(np.roll(pos, -1, axis) - np.roll(pos, 1, axis), axis=2) / 2
        same = (np.roll(ids, -1, axis) == ids) & (np.roll(ids, 1, axis) == ids)
        med = np.median(d[same & (ids >= 0)])
        d = np.where(same & (d < med * 4) & (d > med / 4), d, med)
        out.append(ndimage.uniform_filter(d, 5))
    return out


def height_to_normal(height, pos, ids, base=None):
    """Tangent-space normal (0..1 picture) of a height field in metres, added on top of a base normal picture."""
    mu, mv = metres_per_texel(pos, ids)
    du = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) / (2 * mu)
    dv = (np.roll(height, 1, 0) - np.roll(height, -1, 0)) / (2 * mv)
    for axis, d in ((1, du), (0, dv)):
        d[(np.roll(ids, -1, axis) != ids) | (np.roll(ids, 1, axis) != ids)] = 0
    n = np.zeros(height.shape + (3,), np.float32)
    if base is None:
        n[..., 2] = 1
    else:
        n[:] = base * 2 - 1
    z = np.maximum(n[..., 2], 0.2)
    n[..., 0] = n[..., 0] / z - np.clip(du, -1.2, 1.2)
    n[..., 1] = n[..., 1] / z - np.clip(dv, -1.2, 1.2)
    n[..., 2] = 1
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    return n * 0.5 + 0.5
