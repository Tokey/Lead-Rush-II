"""make_textures.py <folder with the CC0 downloads b_ph_*, b_ac_*> <out folder>
Lane B of B426: every picture of the city. CC0 photographs (Poly Haven, ambientCG) are resized or joined; the window, dirt, shop and far
sheets are drawn here. Layout of a set: <name>_diff.jpg colour, _nor.jpg OpenGL normal, _arm.jpg occlusion/roughness/metal; _emi.jpg light;
dirt_det.png is HDRP's detail map (R albedo overlay, G normal y, B smoothness, A normal x). The numbers of the cells are used by CityKit.cs."""
import sys, os, glob
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from scipy import ndimage as nd
SRC, OUT = sys.argv[1], sys.argv[2]
ONLY = sys.argv[3].split(',') if len(sys.argv) > 3 else None
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(426)

def want(n): return ONLY is None or n in ONLY
def noise(h, w, scale, oct=4, seed=0, ax=(1, 1)):
    """tileable noise 0..1; scale = blobs across; ax stretches"""
    r = np.random.default_rng(seed * 7919 + h + w)
    fy = np.fft.fftfreq(h)[:, None] * h * ax[0]; fx = np.fft.rfftfreq(w)[None, :] * w * ax[1]
    f = np.sqrt(fx * fx + fy * fy); f[0, 0] = 1
    amp = 1 / (1 + (f / scale) ** 2) ** (0.55 + 0.9 / oct); amp[f < scale * 0.35] *= 0.2; amp[0, 0] = 0
    n = np.fft.irfft2(np.fft.rfft2(r.standard_normal((h, w))) * amp, s=(h, w))
    lo, hi = np.percentile(n, 1), np.percentile(n, 99)
    return np.clip((n - lo) / (hi - lo), 0, 1)
def save(a, name, q=88):
    a = np.clip(a, 0, 255).astype(np.uint8)
    Image.fromarray(a).save(f'{OUT}/{name}.jpg', quality=q, subsampling=0 if '_nor' in name else 2)
def img(p, n=None):
    i = Image.open(p).convert('RGB')
    if n and i.width != n: i = i.resize((n, n), Image.LANCZOS)
    return np.asarray(i).astype(np.float32)
def normal(h, k):
    """height 0..1 -> OpenGL normal, k = steepness"""
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * k; dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * k
    n = np.dstack([-dx, dy, np.ones_like(h)]); n /= np.linalg.norm(n, axis=2, keepdims=True)
    return n * 127.5 + 127.5
def blendn(a, b):
    x = a / 127.5 - 1; y = b / 127.5 - 1
    n = np.dstack([x[..., 0] + y[..., 0], x[..., 1] + y[..., 1], x[..., 2] * y[..., 2]]); n /= np.linalg.norm(n, axis=2, keepdims=True)
    return n * 127.5 + 127.5
def ph(a, n): d = f'{SRC}/b_ph_{a}'; return img(d + '/diff.jpg', n), img(d + '/nor.jpg', n), img(d + '/arm.jpg', n)
def ac(a, n):
    d = glob.glob(f'{SRC}/b_ac_{a}/*_Color.jpg')[0][:-len('Color.jpg')]
    r = img(d + 'Roughness.jpg', n)[..., :1]; o = img(d + 'AmbientOcclusion.jpg', n)[..., :1] if os.path.exists(d + 'AmbientOcclusion.jpg') else np.full_like(r, 255)
    return img(d + 'Color.jpg', n), img(d + 'NormalGL.jpg', n), np.dstack([o, r, np.zeros_like(r)])
def put(name, s): save(s[0], name + '_diff'); save(s[1], name + '_nor', 90); save(s[2], name + '_arm')

# ------------------------------------------------------------------ photographs as they are
for name, how, n in [('brick', ('ph', 'red_brick'), 2048), ('brickdark', ('ph', 'brick_wall_10'), 1024), ('brickbuff', ('ac', 'Bricks105'), 2048),
                     ('concrete', ('ph', 'concrete_wall_007'), 1024), ('stucco', ('ph', 'plastered_wall'), 1024), ('asphalt', ('ph', 'asphalt_02'), 2048),
                     ('sidewalk', ('ph', 'concrete_pavement_02'), 1024), ('rust', ('ph', 'rust_coarse_01'), 1024),
                     ('tin', ('ph', 'corrugated_iron'), 1024), ('shutter', ('ph', 'painted_metal_shutter'), 1024), ('wood', ('ph', 'wood_floor_worn'), 1024),
                     ('planks', ('ph', 'weathered_planks'), 1024), ('rubble', ('ph', 'rubble'), 1024), ('gravel', ('ac', 'Gravel040'), 1024),
                     ('plaster', ('ph', 'beige_wall_002'), 1024), ('floor', ('ph', 'concrete_floor_worn_001'), 1024), ('peel', ('ph', 'cracked_concrete_wall'), 1024)]:
    if want(name): put(name, (ph if how[0] == 'ph' else ac)(how[1], n))

if want('paint'):                      # painted steel without its green, so that any colour can be laid on it
    c, nr, arm = ph('green_metal_rust', 1024); g = c.mean(2, keepdims=True); g = (g - g.mean()) * 1.3 + 128; w = noise(1024, 1024, 7, 6, 51); chip = (w > 0.86)[..., None]
    c = np.where(chip, np.array([92, 66, 50.]) * (0.6 + 0.6 * w[..., None]), g * np.array([1.0, 0.99, 0.97])); arm = arm.copy(); arm[..., 1] = np.where(chip[..., 0], 225, np.clip(arm[..., 1] * 0.7 + 60, 0, 255)); arm[..., 2] = 0
    put('paint', (c, blendn(nr, normal(nd.gaussian_filter(1.0 - chip[..., 0], 0.8), 1.2)), arm))
# ------------------------------------------------------------------ limestone: ashlar blocks 1.2 x 0.6 m, sheet 2.4 m
def joints(h, w, rows, cols, width, soft, bond=True):
    y, x = np.mgrid[0:h, 0:w].astype(np.float32); rh, cw = h / rows, w / cols
    r = np.floor(y / rh); xs = x + (r % 2) * cw / 2 * bond
    dy = np.minimum(y % rh, rh - y % rh); dx = np.minimum(xs % cw, cw - xs % cw)
    d = np.minimum(dx, dy); idx = (r * 131 + np.floor((xs % w) / cw)).astype(int)
    return np.clip((d - width) / soft, 0, 1), idx
if want('limestone'):
    n = 1024; c, nr, arm = ac('Concrete048', n); b, idx = joints(n, n, 4, 2, 2.0, 3.0)
    tone = np.random.default_rng(3).normal(1, 0.045, 2000)[idx % 2000][..., None]; m = noise(n, n, 6, 4, 5)[..., None]; pit = noise(n, n, 90, 3, 6)
    base = c * 0.35 + c.mean((0, 1)) * 0.65
    base = base * tone * (0.9 + 0.2 * m) * (0.55 + 0.45 * b[..., None]) * (1 - 0.25 * (pit > 0.93)[..., None])
    put('limestone', (base, blendn(nr, normal(b * 0.9 + noise(n, n, 60, 3, 9) * 0.05 - 0.12 * (pit > 0.93), 2.2)), np.dstack([255 * (0.6 + 0.4 * b), 200 - 25 * m[..., 0], 0 * b])))
# ------------------------------------------------------------------ station tiles 15 x 7.5 cm, sheet 1.2 m
if want('tile'):
    n = 1024; b, idx = joints(n, n, 16, 8, 1.6, 2.0); R = np.random.default_rng(11)
    tone = R.normal(1, 0.035, 999)[idx % 999]; gone = R.random(999)[(idx * 17) % 999] < 0.012; m = noise(n, n, 4, 5, 12); g = noise(n, n, 18, 4, 13)
    face = np.dstack([224 * tone, 219 * tone, 203 * tone]) * (0.82 + 0.18 * m[..., None]); grout = np.array([92, 84, 72.]) * (0.6 + 0.6 * g[..., None])
    hole = (gone & (b > 0.5))[..., None]
    col = np.where(hole, np.array([120, 112, 100.]) * (0.7 + 0.5 * g[..., None]), face * b[..., None] + grout * (1 - b[..., None])); col *= (0.72 + 0.28 * np.clip(g * 1.8, 0, 1))[..., None]
    put('tile', (col, normal(np.where(hole[..., 0], 0.1 + 0.2 * g, b), 1.6), np.dstack([255 * (0.7 + 0.3 * b), np.where(hole[..., 0], 220, 40 + 150 * (1 - b) + 60 * (1 - np.clip(g * 1.8, 0, 1))), 0 * b])))

def overlay(r, scale):
    """r = 0.5 plus or minus what is wanted: below, the wall keeps 1 - 2 (0.5 - r) of its light; HDRP's detail map answers with a square, so it is undone here"""
    m = np.clip(1 - 2 * (0.5 - r), 0.05, 1); lo = np.sqrt(1 - np.sqrt(m)); hi = np.sqrt(np.clip((r - 0.5) * 0.7, 0, 1))
    return np.clip(np.where(r < 0.5, 0.5 - lo / (2 * scale), 0.5 + hi / (2 * scale)), 0, 1)
# ------------------------------------------------------------------ dirt: 8 x 8 cells, each one bay by one storey
if want('dirt'):
    C = 256; N = 8 * C; R = np.full((N, N), 0.5); S = np.full((N, N), 0.5); H = np.zeros((N, N))
    yy, xx = np.mgrid[0:C, 0:C] / C; v = 1 - yy; u = xx
    edge = np.clip(np.minimum(u, 1 - u) / 0.10, 0, 1)
    def cell(i, r, s=None, h=None):
        a, b = i // 8 * C, i % 8 * C; R[a:a+C, b:b+C] = np.clip(r, 0.02, 0.98); S[a:a+C, b:b+C] = np.clip(0.5 if s is None else s, 0, 1)
        if h is not None: H[a:a+C, b:b+C] = h
    for i in range(56):
        f = noise(C, C, 3, 5, 100 + i); fine = noise(C, C, 24, 3, 200 + i); col = noise(C, C, 30, 3, 300 + i, (9, 1)); rr = np.random.default_rng(i)
        r = 0.5 + (f - 0.5) * 0.10 + (fine - 0.5) * 0.05; s = None; h = None
        if i < 8: r = r - 0.03
        elif i < 32:
            k = 0.16 + 0.10 * rr.random() + (0.16 if i >= 24 else 0); w = 0.5
            zone = np.clip((0.29 - v) / 0.03, 0, 1) * np.exp(-(0.29 - v) / 0.16) * np.clip((0.30 - abs(u - w)) / 0.06, 0, 1)
            ends = np.exp(-((abs(u - w) - 0.24) / 0.03) ** 2) * np.clip((0.29 - v) / 0.02, 0, 1) * np.exp(-(0.29 - v) / 0.22)
            lint = np.exp(-np.clip(v - 0.80, 0, 1) / 0.04) * (v > 0.79) * 0.4
            r = r - k * (zone * (0.4 + 1.1 * col) + 0.8 * ends * (0.5 + col) + lint * 0.6) - (0.07 if i >= 24 else 0.0) * (0.6 + 0.8 * f)
            r -= 0.05 * np.clip(col - 0.7, 0, 1) * 4 * edge
        elif i < 38:                                   # soot over a burnt window: tongue from the head upwards
            wob = (noise(C, C, 5, 4, 400 + i) - 0.5) * 0.22
            up = np.clip((v - 0.74) / 0.08, 0, 1); wide = 0.27 + 0.16 * np.clip(v - 0.76, 0, 1) / 0.24 + wob
            t = up * np.clip((wide - abs(u - 0.5)) / 0.13, 0, 1); side = np.clip((0.36 + wob - abs(u - 0.5)) / 0.12, 0, 1) * np.clip((v - 0.25) / 0.45, 0, 1) * 0.5
            r = r - 0.46 * np.maximum(t, side) * (0.8 + 0.3 * f); s = 0.5 - 0.3 * t
        elif i < 42:                                   # and the storey over it: soot from the foot, thinning
            wob = (noise(C, C, 4, 4, 500 + i) - 0.5) * 0.3
            t = np.clip((0.40 + wob * 0.6 - abs(u - 0.5)) / 0.15, 0, 1) * np.clip(1.0 - v * (1.0 if i < 40 else 1.5) + wob, 0, 1) ** 1.2
            r = r - 0.42 * t
        elif i < 48:                                   # rounds and splinters
            h = np.zeros((C, C)); r = r - 0.04
            for _ in range(10 + 5 * (i - 42)):
                cx, cy, q = rr.random() * 0.84 + 0.08, rr.random() * 0.9 + 0.05, 0.008 + 0.03 * rr.random() ** 3; q *= 1.2
                d = np.hypot((u - cx), (v - cy) * 1.2) / q + (fine - 0.5) * 0.8; hole = np.clip(1.4 - d, 0, 1)
                r = r + 0.20 * np.clip(1.5 - abs(d - 1.0) * 2, 0, 1) - 0.25 * np.clip(1 - d * 1.6, 0, 1); h = np.minimum(h, -hole)
        else:                                          # by the ground: splashed foot
            r = r - (0.30 * np.exp(-v / 0.10) + 0.12 * np.exp(-v / 0.3)) * (0.6 + 0.8 * f) - 0.10 * np.clip(col - 0.6, 0, 1) * 2
        r = 0.5 + (r - 0.5) * (0.35 + 0.65 * edge) if not 32 <= i < 38 else r
        cell(i, r, s, h)
    for i, t in enumerate([0.5, 0.38, 0.26, 0.58, 0.06, 0.45, 0.30, 0.55]):
        f = noise(C, C, 3, 5, 600 + i); col = noise(C, C, 24, 3, 700 + i, (7, 1))
        r = t + (f - 0.5) * 0.10 + (0.06 * (0.5 - col) if i else 0)
        if i == 0: r[-24:, :24] = 0.5
        cell(56 + i, r)
    nm = normal(H, 5.0)
    Image.fromarray(np.clip(np.dstack([overlay(R, 2.0) * 255, nm[..., 1], S * 255, nm[..., 0]]), 0, 255).astype(np.uint8)).save(f'{OUT}/dirt_det.png', optimize=True)
    # for the scaled walls: large stains that repeat after about 8 m
    n = 512; f = noise(n, n, 3, 6, 801); col = noise(n, n, 20, 4, 802, (8, 1)); sp = noise(n, n, 40, 3, 803)
    r = 0.47 + (f - 0.5) * 0.30 - 0.16 * np.clip(col - 0.62, 0, 1) * 2.4 - 0.12 * (sp > 0.95); flat = np.full((n, n), 128.)
    Image.fromarray(np.clip(np.dstack([overlay(r, 1.3) * 255, flat, 128 - 40 * (0.5 - f), flat]), 0, 255).astype(np.uint8)).save(f'{OUT}/stain_det.png', optimize=True)

# ------------------------------------------------------------------ windows: 8 x 4 cells 256 x 512
def room(w, h, R, kind='office', glow=0.0):
    """what one sees behind the glass, very dark by day"""
    y, x = np.mgrid[0:h, 0:w]; y = y / h; x = x / w
    b = 9 + 10 * np.clip(1 - y * 1.6, 0, 1) + 5 * noise(h, w, 3, 3, R.integers(1e6))
    c = np.dstack([b * 1.05, b, b * 0.92])
    if kind == 'office':
        for k in range(3): yy = 0.05 + 0.07 * k * (1 + k * 0.3); c[(y > yy) & (y < yy + 0.012) & (abs(x - 0.5) < 0.42 - 0.1 * k)] += 12
    for _ in range(3):
        a, q, t = R.random() * 0.8, 0.1 + R.random() * 0.25, 0.55 + 0.3 * R.random(); c[(x > a) & (x < a + q) & (y > t)] *= 0.45 + 0.9 * R.random()
    return c
if want('window'):
    W, HH = 256, 512; A = np.zeros((4 * HH, 8 * W, 3)); RO = np.zeros((4 * HH, 8 * W)); HT = np.zeros_like(RO); E = np.zeros_like(A); AO = np.full_like(RO, 255.)
    wood = ph('weathered_planks', 1024)[0]; y, x = np.mgrid[0:HH, 0:W].astype(float)
    def shards(R, x0, y0, x1, y1, left):
        """1 where the glass is gone; long pieces stay at the edges"""
        gone = np.zeros((HH, W), bool); cx, cy = (x0 + x1) / 2 + R.normal(0, 14), (y0 + y1) / 2 + R.normal(0, 20); m = 26
        an = np.sort(R.random(m) * 2 * np.pi); rad = 1 - left * R.random(m) ** 1.6; pts = []
        for t, r in zip(an, rad):
            dx, dy = np.cos(t), np.sin(t); q = min(((x1 if dx > 0 else x0) - cx) / dx if abs(dx) > 1e-3 else 1e9, ((y1 if dy > 0 else y0) - cy) / dy if abs(dy) > 1e-3 else 1e9)
            pts.append((cx + dx * q * r, cy + dy * q * r))
        i = Image.new('L', (W, HH)); ImageDraw.Draw(i).polygon(pts, fill=255); gone[:] = np.asarray(i) > 128; return gone
    for i in range(32):
        R = np.random.default_rng(900 + i); row, k = i // 8, i % 8; modern = row == 3 or i >= 20 and row == 2
        lit = row == 2; c = room(W, HH, R); r = np.full((HH, W), 10.); h = np.zeros((HH, W)); e = np.zeros((HH, W, 3)); ao = np.full((HH, W), 255.)
        behind = np.zeros((HH, W), bool)
        shade = {0: 0, 1: 0.22, 2: 0.5, 3: 1, 4: 0.72, 5: 0.0, 6: 0.3, 7: 0.42}[k] if row == 0 else ({0: .3, 1: 0, 2: 0, 3: 0, 4: .5, 5: .2, 6: 0, 7: 0}[k] if row == 1 else (.35 if k in (0, 4) else .0))
        if row == 3: shade = {0: 0, 1: .4, 2: 0, 3: 0, 4: .75, 5: 0, 6: 1, 7: 0}[k]
        tint = np.array([[150, 143, 128], [126, 118, 102], [168, 163, 152]][R.integers(3)], float) * 0.62
        if shade > 0:
            sh = y < HH * (0.04 + 0.92 * shade) + (x - W / 2) * R.normal(0, 0.05); slat = 0.82 + 0.18 * np.cos(y * 2 * np.pi / 9) if k in (2, 4) or modern else np.ones_like(y)
            c = np.where(sh[..., None], tint * slat[..., None] * (0.86 + 0.14 * noise(HH, W, 3, 3, i)[..., None]), c); behind |= sh
        if (row, k) in ((0, 5), (1, 4), (2, 1), (2, 2)):
            fold = 0.7 + 0.3 * np.cos(x * 0.42 + 2 * np.sin(x * 0.09)); cu = abs(x - W / 2) > W * (0.20 + 0.05 * np.sin(y / 90)); c = np.where(cu[..., None], tint * fold[..., None], c); behind |= cu
        if lit:
            wcol = np.array([[255, 176, 92], [255, 158, 70], [255, 196, 120], [255, 120, 60], [255, 214, 160], [240, 220, 190], [255, 200, 140], [255, 60, 36]][k], float)
            lamp = 0.35 + 0.65 * np.exp(-np.hypot((x / W - 0.3 - 0.4 * R.random()), (y / HH - 0.25) * 1.5) / 0.45); furn = np.where(c.sum(2) < 14, 0.25, 1.0)
            if modern: lamp = 0.45 + 0.55 * np.exp(-y / HH / 0.5)
            e = wcol * (lamp * furn * np.where(behind, 0.55, 1.0) * (0.8 + 0.2 * noise(HH, W, 5, 3, 77 + i)))[..., None]; c = c * 0.5 + wcol * 0.12
        # dust on the pane, and rain runs
        d = noise(HH, W, 4, 5, 40 + i) ** 1.5 * 0.5 + 0.35 * noise(HH, W, 40, 3, 60 + i, (10, 1)) ** 2 + 0.35 * np.exp(-(np.minimum(x, W - x)) / 14)
        d *= 0.55 if row in (0, 2) else 0.9; c = c * (1 - 0.35 * d[..., None]) + np.array([92, 86, 76.]) * 0.35 * d[..., None]; r += 13 * d          # never rough: under a limit the traced reflections stop and a spot would show
        h += (noise(HH, W, 2, 2, 20 + i) - 0.5) * 2.4               # old glass is never flat
        fr = 14 if not modern else 7; sash = [(fr, fr, W - fr, HH // 2 - 6), (fr + 5, HH // 2 + 8, W - fr - 5, HH - fr - 6)] if not modern else [(fr, fr, W - fr, HH - fr)]
        gone = np.zeros((HH, W), bool); board = np.zeros((HH, W), bool)
        if row == 1:
            if k in (0, 2, 6, 7): gone |= shards(R, *sash[1], 0.5 if k < 6 else 0.2)
            if k in (1, 2, 6, 7): gone |= shards(R, *sash[0], 0.55 if k < 6 else 0.2)
        if row == 3 and k in (3, 7): gone |= shards(R, *sash[0], 0.4 if k == 3 else 0.15)
        c[gone] = c[gone] * 0.55; r[gone] = 235; ao[gone] = 120
        rim = nd.binary_dilation(gone, iterations=2) & ~gone; c[rim] = [120, 128, 124]; r[rim] = 60
        if row in (1, 3) and (row, k) in ((1, 3), (3, 5)):          # plywood
            o = R.integers(0, 400); board[:] = (y > 10) & (y < HH - 6); w2 = np.rot90(wood[o:o + W, :HH])[:HH, :W]; c = np.where(board[..., None], w2 * 0.55 + np.array([116, 92, 62.]) * 0.35, c); r[board] = 210; h[board] += 3
            for q in (0.33, 0.66) if row == 1 else (0.5,): l = abs(y / HH - q) < 0.006; c[l] *= 0.35
        if (row, k) in ((0, 3), (1, 0), (1, 5), (3, 2)):             # tape against splinters
            for (a, b0, a1, b1) in sash:
                for s in (1, -1):
                    t = abs((x - (a + a1) / 2) / (a1 - a) * s - (y - (b0 + b1) / 2) / (b1 - b0)) < 0.030; t &= (x > a) & (x < a1) & (y > b0) & (y < b1) & ~gone; c[t] = np.array([172, 158, 124.]) * 0.8; r[t] = 150
        if row == 3 and k == 6: c = c * 0.7                          # blinds down, dirty
        if (row, k) == (1, 7) or (row, k) == (1, 6) or (row, k) == (3, 7): c *= 0.35; r = np.maximum(r, 150)
        # frame
        f = np.ones((HH, W), bool)
        for (a, b0, a1, b1) in sash: f &= ~((x >= a) & (x < a1) & (y >= b0) & (y < b1))
        if not modern and k % 3 == 1: f |= (abs(x - W / 2) < 3) & (y < HH / 2)
        f &= ~board; fc = np.array([[58, 56, 52], [112, 106, 94], [44, 50, 46], [84, 64, 48]][R.integers(4)] if not modern else [40, 38, 36], float)
        if row == 1 and k >= 6: fc = np.array([24, 21, 19.])
        c = np.where(f[..., None], fc * (0.75 + 0.35 * noise(HH, W, 12, 4, i)[..., None]), c); r[f] = 130 if not modern else 90; e[f] = 0
        ht = np.where(f, 9.0, 0.0); ht = nd.gaussian_filter(ht, 1.0); h = np.where(f, 0, h) + ht; ao = np.minimum(ao, 255 - 90 * np.clip(nd.gaussian_filter(f.astype(float), 9) * 1.4 * (~f), 0, 1))
        if (row, k) in ((0, 6), (1, 1), (0, 1)):                    # air conditioner in the lower sash
            q = (abs(x - W / 2) < 84) & (y > HH - 130) & (y < HH - 12); g = 0.75 + 0.25 * np.sign(np.sin(y * 0.9)); inside = (abs(x - W / 2) < 74) & (y > HH - 118) & (y < HH - 24)
            c[q] = np.array([128, 122, 108.]); c[inside] = (np.array([96, 92, 82.]) * g[..., None])[inside]; c[q] *= (0.6 + 0.4 * noise(HH, W, 5, 4, 5))[q][:, None]; r[q] = 170; h[q] = 14; h[inside] = (12 + g * 2)[inside]
        a0, b0 = row * HH, k * W; A[a0:a0+HH, b0:b0+W] = c; RO[a0:a0+HH, b0:b0+W] = r; HT[a0:a0+HH, b0:b0+W] = h; E[a0:a0+HH, b0:b0+W] = e; AO[a0:a0+HH, b0:b0+W] = ao
    save(A, 'window_diff', 90); save(normal(HT, 0.22), 'window_nor', 90); save(np.dstack([AO, RO, 0 * RO]), 'window_arm'); save(np.asarray(Image.fromarray(np.clip(E, 0, 255).astype(np.uint8)).resize((1024, 1024))), 'window_emi')

# ------------------------------------------------------------------ far sheets: 12 bays x 12 storeys (36 x 43 m), windows from the sheet above
def cellof(n):
    a = np.asarray(Image.open(f'{OUT}/window_diff.jpg')).astype(float); r = np.asarray(Image.open(f'{OUT}/window_arm.jpg')).astype(float)[..., 1]; e = np.asarray(Image.open(f'{OUT}/window_emi.jpg').resize((2048, 2048))).astype(float)
    y, x = n // 8 * 512, n % 8 * 256; s = np.s_[y:y+512, x:x+256]; return a[s], r[s], e[s]
for name, kind in (('farmasonry', 0), ('farglass', 1)):
    if not want(name): continue
    n = 2048 if kind == 0 else 1024; bays = 12; st = 12; R = np.random.default_rng(5 + kind); bw = n / bays; sh = n / st
    A = np.zeros((n, n, 3)); RO = np.full((n, n), 205.); HT = np.zeros((n, n)); E = np.zeros((n, n, 3)); AO = np.full((n, n), 255.)
    wall = np.array([134, 122, 104.]) if kind == 0 else np.array([40, 38, 36.]); A[:] = wall * (0.8 + 0.4 * noise(n, n, 5, 5, 31)[..., None]) * (0.93 + 0.14 * noise(n, n, 200, 3, 32)[..., None])
    HT[:] = 6
    for j in range(st):
        burnt = j in (4,) ; dark = R.random() < 0.3
        for i in range(bays):
            for q in range(2 if kind == 0 else 1):
                w, h = (0.33, 0.50) if kind == 0 else (0.94, 0.70); x0 = int((i + (0.11 + 0.45 * q if kind == 0 else 0.03)) * bw); y0 = int((j + 0.24) * sh); x1, y1 = int(x0 + w * bw), int(y0 + h * sh)
                p = R.random(); base = 0 if kind == 0 else 24
                c = (R.integers(16, 20) if kind == 0 else R.integers(20, 23)) if p < 0.05 else (R.choice([8, 9, 10, 11, 13, 14]) if kind == 0 else R.choice([27, 28, 28, 30, 31, 29])) if p < 0.25 else int(R.choice([0, 1, 2, 4, 5, 6, 7, 0, 2] if kind == 0 else [24, 24, 24, 25, 28, 25]))
                if burnt and i < 8: c = 14 if kind == 0 else 31
                a, r, e = cellof(int(c)); sz = (x1 - x0, y1 - y0); f = lambda t: np.asarray(Image.fromarray(np.clip(t, 0, 255).astype(np.uint8)).resize(sz, Image.LANCZOS)).astype(float)
                s = np.s_[y0:y1, x0:x1]; A[s] = f(a); RO[s] = f(r); E[s] = f(e); HT[s] = 0
                top = np.s_[y0:y0 + max(2, int(0.05 * sh)), x0:x1]; A[top] *= 0.35; AO[top] = 90
                sill = np.s_[y1:y1 + max(1, int(0.03 * sh)), max(0, x0 - 2):x1 + 2]; A[sill] = wall * 1.25; run = np.s_[y1 + int(0.03 * sh):min(n, y1 + int(0.24 * sh)), x0:x1]; A[run] *= np.linspace(0.72, 1, A[run].shape[0])[:, None, None]
        if burnt:
            y0 = int((j - 0.8) * sh); y1 = int((j + 0.3) * sh); x1 = int(8 * bw); t = np.linspace(0, 1, y1 - y0)[:, None] * np.ones((1, x1)) * (0.4 + 0.6 * noise(n, n, 10, 3, 8)[y0:y1, :x1]); t *= np.clip(np.minimum(np.arange(x1), x1 - np.arange(x1)) / bw, 0, 1); A[y0:y1, :x1] *= (1 - 0.85 * t)[..., None]
        if kind == 0 and j % 6 == 0: s = np.s_[int(j * sh):int((j + 0.06) * sh)]; A[s] = wall * 1.2; HT[s] = 9
    if kind == 1:
        for i in range(bays): s = np.s_[:, int(i * bw):int(i * bw) + 3]; A[s] = [70, 66, 60]; HT[s] = 9; RO[s] = 110
    save(A, name + '_diff'); save(normal(nd.gaussian_filter(HT, 0.7), 0.25), name + '_nor', 90); save(np.dstack([AO, RO, 0 * RO]), name + '_arm'); save(np.asarray(Image.fromarray(np.clip(E, 0, 255).astype(np.uint8)).resize((1024, 1024) if kind == 0 else (512, 512))), name + '_emi')

# ------------------------------------------------------------------ shops: sign bands (left half, 12 rows of 1024 x 170), fronts (right half, 4 x 4 of 256 x 512)
if want('shop'):
    n = 2048; A = np.zeros((n, n, 3)); RO = np.full((n, n), 150.); HT = np.zeros((n, n))
    words = ['DELI  GROCERY', 'PHARMACY', 'HARDWARE & PAINT', 'NOODLE HOUSE', 'SHOE REPAIR', 'COFFEE SHOP', 'LAUNDROMAT', 'PAWN  LOANS  GOLD', 'STATIONERY', 'CORNER DINER', 'LOCKSMITH  KEYS', 'TO LET']
    cols = [((44, 58, 48), (206, 198, 172)), ((70, 26, 24), (214, 204, 184)), ((38, 42, 52), (212, 186, 120)), ((122, 30, 22), (222, 190, 110)), ((176, 166, 142), (56, 44, 36)), ((52, 38, 30), (218, 196, 150)), ((150, 160, 158), (40, 58, 74)), ((30, 28, 26), (206, 164, 60)), ((64, 72, 62), (210, 206, 190)), ((104, 38, 28), (232, 218, 188)), ((168, 150, 96), (40, 32, 26)), ((190, 184, 168), (130, 36, 26))]
    fonts = ['georgiab.ttf', 'arialbd.ttf', 'impact.ttf', 'timesbd.ttf', 'framd.ttf', 'georgiaz.ttf']
    for k, (w, (bg, fg)) in enumerate(zip(words, cols)):
        im = Image.new('RGB', (1024, 170), bg); d = ImageDraw.Draw(im); ft = ImageFont.truetype('C:/Windows/Fonts/' + fonts[k % len(fonts)], 96); b = d.textbbox((0, 0), w, font=ft)
        d.text(((1024 - b[2] - b[0]) / 2, (170 - b[3] - b[1]) / 2), w, font=ft, fill=fg); d.rectangle((6, 6, 1017, 163), outline=tuple(int(q * 0.6 + 30) for q in fg), width=4)
        a = np.asarray(im).astype(float); f = noise(170, 1024, 6, 5, 50 + k); wear = noise(170, 1024, 60, 4, 70 + k); a = a * (0.55 + 0.45 * f[..., None]); m = (wear > 0.80 + 0.1 * f)[..., None]; a = np.where(m, np.array([88, 74, 60.]) * (0.5 + f[..., None] * 0.6), a)
        a *= (1 - 0.35 * noise(170, 1024, 50, 3, 90 + k, (12, 1)) ** 2)[..., None]; A[k * 170:k * 170 + 170, :1024] = a; HT[k * 170:k * 170 + 170, :1024] = -1.0 * m[..., 0]
    shut = ph('painted_metal_shutter', 1024); wood = ph('weathered_planks', 1024)[0]
    y, x = np.mgrid[0:512, 0:256].astype(float)
    for i in range(16):
        R = np.random.default_rng(40 + i); k = i % 4; row = i // 4; r = np.full((512, 256), 160.); h = np.zeros((512, 256))
        if row == 0:                                                  # shutters, sprayed on
            o = 200 * k; c = shut[0][:512, o:o + 256] * [0.8, 0.62, 0.9, 0.7][k]; h = shut[1][:512, o:o + 256, 1] / 60.
            im = Image.new('L', (256, 512)); d = ImageDraw.Draw(im); ft = ImageFont.truetype('C:/Windows/Fonts/segoescb.ttf', 50 + 4 * k); d.text((10, 170 + 40 * (k % 2)), ['NO\nWATER', 'KEEP\nOUT', 'we are\nhere', '3 IN\nSIDE'][k], font=ft, fill=255)
            t = np.asarray(im.rotate(6 - 4 * k).filter(ImageFilter.GaussianBlur(2.2))).astype(float)[..., None] / 255; c = c * (1 - t * 0.8) + np.array([[160, 40, 30], [40, 36, 34], [190, 180, 160], [30, 60, 90]][k], float) * t * 0.8; r[:] = 140
        elif row == 1:                                                # plywood over the shop window
            o = 100 * k; c = np.rot90(wood[o:o + 256, :512])[:512, :256] * 0.6 + np.array([128, 102, 70.]) * 0.35; r[:] = 215
            for q in (0.5,): c[abs(y / 512 - q) < 0.005] *= 0.3
            c[abs(x - 128) < 1.5] *= 0.4; im = Image.new('L', (256, 512)); d = ImageDraw.Draw(im); d.text((14, 200), ['OPEN', 'CLOSED', 'PEOPLE\nLIVE HERE', 'NO FOOD'][k], font=ImageFont.truetype('C:/Windows/Fonts/segoescb.ttf', 52), fill=255); t = np.asarray(im.rotate(3).filter(ImageFilter.GaussianBlur(1.4))).astype(float)[..., None] / 255; c = c * (1 - t * 0.85) + np.array([40, 34, 30.]) * t * 0.85
        elif row == 2:                                                # shop glass, whole, cracked, papered
            c = room(256, 512, R, 'shop'); r[:] = 14; h = (noise(512, 256, 2, 2, 5 + i) - 0.5) * 2
            if k == 1: p = noise(512, 256, 3, 2, 9) > 0.35; c[p] = (np.array([132, 124, 106.]) * (0.7 + 0.4 * noise(512, 256, 8, 4, 19)[..., None]))[p]
            if k >= 2:
                cx, cy = 90 + 60 * (k - 2), 260
                for a in R.random(15) * 6.28: rr = np.hypot(x - cx, y - cy); an = np.abs(np.angle(np.exp(1j * (np.arctan2(y - cy, x - cx) - a - 0.12 * np.sin(rr / 23))))); l = (an * rr < 0.9) & (rr < 90 + 200 * R.random()); c[l] = 150; r[l] = 120
            f = (x < 8) | (x > 247) | (y < 8) | (y > 500); c[f] = 46; r[f] = 110; h[f] = 9
        else:                                                         # doors
            c = np.ones((512, 256, 3)) * np.array([[56, 48, 42], [52, 62, 56], [84, 38, 30], [92, 90, 84]][k], float) * (0.7 + 0.4 * noise(512, 256, 8, 4, 60 + k)[..., None]); r[:] = 135; h[:] = 6
            pane = (x > 44) & (x < 212) & (y > 60) & (y < 300 if k < 2 else y < 60); c[pane] = room(256, 512, R, 'shop')[pane]; r[pane] = 16; h[pane] = 0
            low = (x > 44) & (x < 212) & (y > 330) & (y < 470); h[low] = 3; bar = (abs(x - 226) < 5) & (y > 230) & (y < 330); c[bar] = [130, 110, 70]; r[bar] = 80
        a0, b0 = row * 512, 1024 + k * 256; d = noise(512, 256, 5, 5, 300 + i); c = c * (0.7 + 0.3 * d[..., None]) * (1 - 0.35 * np.exp(-(511 - y) / 40))[..., None]; A[a0:a0+512, b0:b0+256] = c; RO[a0:a0+512, b0:b0+256] = r + 40 * (1 - d); HT[a0:a0+512, b0:b0+256] = h
    save(A, 'shop_diff', 90); save(normal(HT, 0.25), 'shop_nor', 90); save(np.dstack([np.full((n, n), 255.), RO, 0 * RO]), 'shop_arm')
tot = sum(os.path.getsize(f) for f in glob.glob(OUT + '/*')); print(len(glob.glob(OUT + '/*')), 'files', round(tot / 1e6, 1), 'MB')
