"""B253/B255: worn, broken surfaces for the maps, computed from noise (no photo, no pack texture is used).

User 12-15: "the proving grounds map has way too many sharp edges, make them broken, wartorn, also the textures should have
cracks, dirt, rust, wartorn, used feel. redo the textures/bricks/grounds that are not."

Every set tiles in both directions and is written as three PNG files, the same layout as the map builder's own generated sets:
  T_LR2_Gen2_<name>_BC.png    colour (the line paint has its holes in alpha)
  T_LR2_Gen2_<name>_N.png     normal map from the height field, +Y up (Unity)
  T_LR2_Gen2_<name>_Mask.png  HDRP mask: R metallic, G ambient occlusion, B detail mask, A smoothness

Usage: gen_wartorn_textures.py [--out <folder>] [--only Render,Brick,Sheet,Concrete,Block,Ground,RustPlate,RustPaint,LinePaint,Dirt,StainSoot,StainSoil,StainOil] [--preview <file.jpg>]
Arrays are indexed [y, x] with y up, like the texture's own v; they are turned over when they are saved.
"""
import argparse, os
import numpy as np
from PIL import Image
from scipy.ndimage import distance_transform_edt, gaussian_filter, map_coordinates
from scipy.spatial import cKDTree
from scipy.special import ndtr

OUT = "Assets/LR2/Materials/Environment/Generated"


# ------------------------------------------------------------------------------------------------ tools
class Tile:
    def __init__(self, size, metres, seed):
        self.S, self.T, self.rng, self.px = size, metres, np.random.default_rng(seed), size / metres
        a = (np.arange(size) + 0.5) / size * metres
        self.x, self.y = np.meshgrid(a, a)
        fx = np.fft.fftfreq(size, 1.0 / size)[None, :]
        fy = np.fft.fftfreq(size, 1.0 / size)[:, None]
        self.fx, self.fy = np.abs(fx), np.abs(fy)

    def noise(self, wave, rough=1.0, stretch=1.0, uniform=True):
        """Tileable noise. wave = largest feature (m), rough = how fast small features fade (0.6 rough, 1.6 smooth),
        stretch > 1 draws it out along y. Returns 0..1 with an even spread (so a threshold is an area share)."""
        f = np.sqrt(self.fx ** 2 + (self.fy * stretch) ** 2)
        f0 = max(1.0, self.T / wave)
        amp = np.where(f < 0.5, 0.0, 1.0 / np.maximum(f, f0) ** (1.0 + rough)) * np.minimum(1.0, (f / f0) ** 2)
        spec = np.fft.fft2(self.rng.standard_normal((self.S, self.S))) * amp
        n = np.real(np.fft.ifft2(spec))
        n = (n - n.mean()) / n.std()
        return ndtr(n).astype(np.float32) if uniform else n.astype(np.float32)

    def blur(self, a, metres):
        return gaussian_filter(a, metres * self.px, mode="wrap")

    def warp(self, a, amount, wave):
        dx = (self.noise(wave, 1.0) - 0.5) * 2 * amount * self.px
        dy = (self.noise(wave, 1.0) - 0.5) * 2 * amount * self.px
        j, i = np.mgrid[0:self.S, 0:self.S].astype(np.float32)
        return map_coordinates(a, [j + dy, i + dx], order=1, mode="grid-wrap").astype(np.float32)

    def cells(self, size, jitter=1.0, warp=0.0):
        """Voronoi cells about `size` across. Returns (distance to the cell border in m, cell number, distance to the seed)."""
        n = max(2, int(round(self.T / size)))
        g = (np.arange(n) + 0.5) / n
        px, py = np.meshgrid(g, g)
        pts = np.stack([px.ravel(), py.ravel()], 1) + (self.rng.random((n * n, 2)) - 0.5) * jitter / n
        pts = np.mod(pts, 1.0)
        qx, qy = self.x / self.T, self.y / self.T
        if warp > 0:
            qx = qx + (self.noise(size * 1.5, 0.8) - 0.5) * warp / self.T
            qy = qy + (self.noise(size * 1.5, 0.8) - 0.5) * warp / self.T
        tree = cKDTree(pts, boxsize=1.0)
        d, k = tree.query(np.mod(np.stack([qx.ravel(), qy.ravel()], 1), 1.0 - 1e-9), k=2, workers=-1)
        d = d * self.T
        shape = (self.S, self.S)
        return ((d[:, 1] - d[:, 0]) * 0.5).reshape(shape).astype(np.float32), k[:, 0].reshape(shape), d[:, 0].reshape(shape).astype(np.float32)

    def dist(self, mask):
        """Distance in m to the nearest set pixel, across the tile's borders."""
        p = min(self.S // 4, 256)
        d = distance_transform_edt(~np.pad(mask, p, mode="wrap"))
        return (d[p:-p, p:-p] / self.px).astype(np.float32)

    def cracks(self, count, length, turn=0.5, branch=0.25, heading=None, spread=3.14):
        """Cracks that wander, fork and run out. Returns (distance to the crack line, its strength 1 at the start .. 0 at the end)."""
        mask = np.zeros((self.S, self.S), bool)
        strength = np.zeros((self.S, self.S), np.float32)
        step = 1.0 / self.px
        todo = []
        for _ in range(count):
            h = (heading if heading is not None else 0.0) + self.rng.uniform(-spread, spread)
            todo.append((self.rng.random() * self.T, self.rng.random() * self.T, h, length * self.rng.uniform(0.4, 1.3), 1.0, 0))
        while todo:
            x, y, h, left, s, depth = todo.pop()
            total, base, kink = left, h, 0.0
            while left > 0:
                if self.rng.random() < 0.035:
                    kink = self.rng.normal(0, turn)          # concrete cracks run straight between grains, then turn sharply
                h = base + kink + self.rng.normal(0, 0.10)
                base += self.rng.normal(0, 0.012)
                x, y = x + np.cos(h) * step, y + np.sin(h) * step
                i, j = int(x * self.px) % self.S, int(y * self.px) % self.S
                w = s * min(1.0, left / total * 1.6)
                mask[j, i] = True
                strength[j, i] = max(strength[j, i], w)
                left -= step
                if depth < 2 and self.rng.random() < branch * step / 0.30:
                    todo.append((x, y, h + self.rng.choice([-1, 1]) * self.rng.uniform(0.8, 1.6), left * self.rng.uniform(0.2, 0.6), w * 0.6, depth + 1))
        p = min(self.S // 4, 256)
        d, (a, b) = distance_transform_edt(~np.pad(mask, p, mode="wrap"), return_indices=True)
        s = np.pad(strength, p, mode="wrap")[a, b]
        return (d[p:-p, p:-p] / self.px).astype(np.float32), s[p:-p, p:-p]

    def craters(self, count, rmin, rmax, cluster=0.0):
        """Round hits. Returns a list of (dx, dy wrapped distance field r/R, R) drawn into (depth 0..1, ring 0..1)."""
        depth = np.zeros((self.S, self.S), np.float32)
        ring = np.zeros_like(depth)
        edge = self.noise(0.03, 0.8)
        centre = self.rng.random(2) * self.T
        for _ in range(count):
            if cluster > 0 and self.rng.random() < cluster:
                c = centre + self.rng.normal(0, 0.28, 2)
            else:
                c = centre = self.rng.random(2) * self.T
            r = rmin * (rmax / rmin) ** (self.rng.random() ** 1.8)
            m = int(r * 3.2 * self.px) + 2
            ci, cj = int(c[0] * self.px), int(c[1] * self.px)
            jj, ii = np.mgrid[-m:m + 1, -m:m + 1]
            J, I = (cj + jj) % self.S, (ci + ii) % self.S
            d = np.hypot(jj, ii) / self.px / r
            ang = np.arctan2(jj, ii)
            lobes = 1 + 0.22 * np.sin(ang * 3 + self.rng.random() * 6.3) + 0.14 * np.sin(ang * 5 + self.rng.random() * 6.3)
            d = d / lobes * (0.75 + 0.5 * edge[J, I])
            hole = np.clip(1 - d, 0, 1) ** 0.6
            depth[J, I] = np.maximum(depth[J, I], hole)
            ring[J, I] = np.maximum(ring[J, I], np.clip(1 - (d - 0.9) / 1.2, 0, 1) * (d > 0.9))
        return depth, ring


def mix(a, b, t):
    t = np.clip(t, 0, 1)
    return a + (b - a) * (t[..., None] if np.ndim(a) == 3 or np.ndim(b) == 3 or np.ndim(a) == 1 else t)


def step(lo, hi, x):
    t = np.clip((x - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


def rgb(*c):
    return np.array(c, np.float32)


def flat(t, c):
    return np.broadcast_to(rgb(*c), (t.S, t.S, 3)).copy()


def gravel(t, size, seed_tone=0.16):
    """Broken stones: height (m), colour factor per stone."""
    d, k, _ = t.cells(size, 1.0, size * 0.5)
    n = k.max() + 1
    tone = t.rng.normal(1.0, seed_tone, n).astype(np.float32)[k]
    tall = t.rng.random(n).astype(np.float32)[k]
    tilt_x, tilt_y = (t.rng.normal(0, 0.18, n).astype(np.float32)[k] for _ in range(2))
    h = np.minimum(d, size * 0.22) * (0.7 + 0.6 * tall) + (tilt_x * np.sin(t.x / size) + tilt_y * np.cos(t.y / size)) * size * 0.1
    return h, tone, d


def finish(t, name, albedo, height, smooth, metal, out, detail=None, alpha=None, cavity=0.045, ao_strength=1.0):
    """Occlusion from the height field, normals, and the three files."""
    ao = np.ones_like(height)
    for r, w in ((cavity * 0.25, 0.5), (cavity, 0.6), (cavity * 3, 0.35)):
        ao -= w * np.clip((t.blur(height, r) - height) / (r * 0.35), 0, 1) * ao_strength
    ao = np.clip(ao, 0.12, 1)
    k = t.px * 0.5
    dx = (np.roll(height, 1, 1) - np.roll(height, -1, 1)) * k
    dy = (np.roll(height, 1, 0) - np.roll(height, -1, 0)) * k
    n = np.stack([dx, dy, np.ones_like(dx)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    albedo = np.clip(albedo * (0.55 + 0.45 * ao)[..., None], 0.012, 0.9)
    lin = lambda a: np.where(a <= 0.0031308, a * 12.92, 1.055 * np.power(np.maximum(a, 1e-6), 1 / 2.4) - 0.055)
    b8 = lambda a: (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)[::-1]
    bc = b8(lin(albedo))
    if alpha is not None:
        bc = np.dstack([bc, b8(alpha)])
    det = np.ones_like(ao) if detail is None else detail
    mask = np.dstack([b8(metal), b8(ao), b8(det), b8(smooth)])
    os.makedirs(out, exist_ok=True)
    # The files are in git: fewer levels per channel make them about half as large, and the block compression in the engine is
    # coarser than this anyway. The mask has no detail that needs the full size.
    few = lambda a, q: ((a.astype(np.int32) + q // 2) // q * q).clip(0, 255).astype(np.uint8)
    bc[..., :3] = few(bc[..., :3], 3)
    nrm = few(b8(n * 0.5 + 0.5), 5)
    nrm[..., 2] = 255                                                     # rebuilt from the other two by the engine
    small = Image.fromarray(mask).resize((t.S // 2, t.S // 2), Image.BOX)
    Image.fromarray(bc).save(f"{out}/T_LR2_Gen2_{name}_BC.png", optimize=True)
    Image.fromarray(nrm).save(f"{out}/T_LR2_Gen2_{name}_N.png", optimize=True)
    Image.fromarray(few(np.asarray(small), 6)).save(f"{out}/T_LR2_Gen2_{name}_Mask.png", optimize=True)
    # a quick look in low sun, twice in each direction would show a seam
    sun = np.array([0.55, 0.45, 0.70]) / np.linalg.norm([0.55, 0.45, 0.70])
    lit = np.clip(n @ sun, 0, 1)[..., None] * rgb(1.0, 0.95, 0.86) * 1.15 + ao[..., None] * rgb(0.62, 0.70, 0.82) * 0.45
    pic = b8(lin(np.clip(albedo * lit, 0, 1)))
    if alpha is not None:
        pic = (pic * (np.clip(alpha, 0, 1)[::-1, :, None] > 0.5)).astype(np.uint8)
    print(f"{name}: {t.S} px, {t.T} m, colour {albedo.mean((0, 1)).round(3)}, height {height.min() * 1000:.0f} to {height.max() * 1000:.0f} mm")
    return pic


# ------------------------------------------------------------------------------------------------ surfaces
def concrete_skin(t, tone=(0.36, 0.35, 0.325)):
    """Old cast concrete: cloudy, speckled, with pores. Returns colour, height, smoothness."""
    c = flat(t, tone)
    cloud, mid, fine = t.noise(1.1, 0.9), t.noise(0.22, 0.6), t.noise(0.012, 0.3)
    c *= (0.80 + 0.26 * cloud + 0.16 * mid + 0.16 * fine)[..., None]
    c = mix(c, c * rgb(1.06, 1.0, 0.88), t.noise(0.7, 1.0))
    pores = step(0.965, 0.99, t.noise(0.016, 0.9))
    h = (t.noise(0.35, 1.2) - 0.5) * 0.003 + (fine - 0.5) * 0.0006 - pores * 0.003
    c *= (1 - 0.35 * pores)[..., None]
    return c, h, 0.10 + 0.10 * mid


def exposed(t, size=0.022):
    """What is under the skin: stones in sand and cement."""
    gh, tone, d = gravel(t, size)
    sand = t.noise(0.01, 0.2)
    c = flat(t, (0.40, 0.365, 0.31)) * (0.78 + 0.35 * sand)[..., None]
    stone = step(0.0015, 0.004, d) * (tone > 0.95)
    c = mix(c, flat(t, (0.34, 0.325, 0.30)) * tone[..., None], stone * 0.85)
    return c, gh * 0.8 + (sand - 0.5) * 0.0015


def rust_colour(t, a, b):
    c = mix(flat(t, (0.115, 0.048, 0.024)), flat(t, (0.235, 0.098, 0.036)), step(0.35, 1.0, a))
    return mix(c, flat(t, (0.055, 0.032, 0.024)), step(0.60, 0.98, b))


def concrete(out, S=2048):
    t = Tile(S, 3.6, 5301)
    c, h, sm = concrete_skin(t)
    metal = np.zeros_like(h)
    # shutter boards: a seam every 1.2 m up and every 1.8 m along, with a lip and a dark leak line
    for coord, gap in ((t.y, 1.2), (t.x, 1.8)):
        d = np.abs((coord + (t.noise(0.5, 1.0) - 0.5) * 0.006 + gap / 2) % gap - gap / 2)
        seam = np.exp(-(d / 0.004) ** 2)
        h -= seam * 0.004
        h += np.where((coord % (2 * gap)) < gap, 0.0012, 0) * 1.0
        c *= (1 - 0.42 * np.exp(-(d / 0.018) ** 2) * (0.4 + 0.6 * t.noise(0.12, 0.8)))[..., None]
    # tie holes in rows, each with a rust run below it
    rust = np.zeros_like(h)
    streak = t.noise(0.05, 0.5, stretch=14)
    for hx in (0.45, 1.35, 2.25, 3.15):
        for hy in (0.6, 1.8, 3.0):
            dx = np.abs((t.x - hx + t.T / 2) % t.T - t.T / 2)
            dy = (t.y - hy + t.T / 2) % t.T - t.T / 2
            r = np.hypot(dx, dy)
            hole = step(0.017, 0.012, r)
            h -= hole * 0.022
            c *= (1 - 0.75 * hole)[..., None]
            run = np.clip(t.rng.uniform(-0.25, 0.95), 0, 1)
            width = 0.018 + 0.05 * np.clip(-dy, 0, 2)
            rust += run * np.exp(-(dx / width) ** 2) * (dy < 0.012) * np.exp(np.minimum(dy, 0) / 0.42) * (0.25 + 0.9 * streak)
    rust = np.clip(rust, 0, 1)
    # water and soot down the face
    grime = step(0.52, 0.95, t.noise(0.16, 0.5, stretch=9)) * (0.35 + 0.65 * t.noise(0.9, 1.0))
    c = mix(c, c * rgb(0.50, 0.49, 0.47), grime * 0.95)
    c = mix(c, c * rgb(1.15, 0.62, 0.34), rust * 0.85)
    # skin broken off: stones and, where it is deep, the reinforcement
    field = t.warp(t.noise(0.8, 1.15), 0.03, 0.06)
    spall = step(0.875, 0.888, field)
    deep = np.clip((field - 0.875) / 0.125, 0, 1) ** 0.6
    ec, eh = exposed(t)
    hit, ring = t.craters(46, 0.012, 0.055, cluster=0.75)
    broken = np.maximum(spall, step(0.05, 0.2, hit))
    c = mix(c, ec * (0.72 + 0.35 * t.noise(0.3, 0.8))[..., None], broken)
    c = mix(c, c * 1.28, ring * (1 - broken) * 0.55)
    h = h * (1 - broken) + broken * (eh * 1.0 - 0.006) - spall * deep * 0.026 - hit * 0.016
    bar_h = np.full_like(h, -1.0)
    for pos, horizontal in ((0.50, True), (1.55, True), (2.62, True), (0.85, False), (2.05, False), (3.05, False)):
        a, b = (t.y, t.x) if horizontal else (t.x, t.y)
        d = np.abs(a - pos)
        prof = np.sqrt(np.clip(1 - (d / 0.008) ** 2, 0, 1)) * 0.008
        ribs = 0.0012 * (np.sin(b / 0.011 * 2 * np.pi + (a - pos) * 420) > 0.3)
        bar_h = np.maximum(bar_h, np.where(d < 0.008, -0.026 + prof + ribs, -1.0))
    bar = (bar_h > h) & (spall > 0.5) & (deep > 0.28)
    rc = rust_colour(t, t.noise(0.05, 0.5), t.noise(0.1, 0.5))
    c = np.where(bar[..., None], rc * 1.15, c)
    h = np.where(bar, bar_h, h)
    near_bar = t.blur(bar.astype(np.float32), 0.02)
    c = mix(c, c * rgb(1.1, 0.66, 0.42), np.clip(near_bar * 2.2, 0, 0.8) * (~bar))
    metal = np.where(bar, 0.25, metal)
    # cracks: a few that open several millimetres, many hairlines; dirt sits beside them
    d, s = t.cracks(7, 2.2, 0.45, 0.35)
    wide = 0.0012 + 0.0042 * s
    crack = step(wide, wide * 0.45, d) * (1 - broken * 0.7)
    dh, sh = t.cracks(22, 0.9, 0.6, 0.5)
    hair = step(0.0016, 0.0006, dh) * (0.35 + 0.65 * sh) * (1 - broken)
    c *= (1 - 0.82 * crack)[..., None] * (1 - 0.55 * hair)[..., None]
    c *= (1 - 0.30 * np.exp(-d / 0.022) * s)[..., None]
    h -= crack * 0.010 + hair * 0.002
    h += np.where((d < 0.05), (t.noise(0.4, 1.0) - 0.5) * 0.003 * s, 0)
    c = mix(c, flat(t, (0.30, 0.255, 0.19)), step(0.70, 1.0, t.noise(0.5, 0.6)) * 0.30)      # dust
    return t, finish(t, "WornConcrete", c, h, np.clip(sm - 0.06 * broken + 0.05 * grime, 0.04, 0.4), metal, out)


def block(out, S=2048):
    """Hollow concrete blocks, 40 x 20 cm, under what is left of a coat of render."""
    t = Tile(S, 4.8, 5302)
    bw, bh, joint = 0.4, 0.2, 0.011
    wob = (t.noise(0.4, 0.9) - 0.5) * 0.006
    row = np.floor((t.y + wob) / bh).astype(int)
    ox = (row % 2) * bw * 0.5
    col = np.floor((t.x + ox + wob) / bw).astype(int)
    nrow, ncol = int(round(t.T / bh)), int(round(t.T / bw))
    ident = (row % nrow) * ncol + (col % ncol)
    lx, ly = (t.x + ox + wob) - (col + 0.5) * bw, (t.y + wob) - (row + 0.5) * bh
    r1 = t.rng.random(nrow * ncol).astype(np.float32)
    r2 = t.rng.random(nrow * ncol).astype(np.float32)
    r3 = t.rng.normal(0, 1, nrow * ncol).astype(np.float32)
    # distance from the block's edge, with corners and edges knocked off
    chip = t.warp(t.noise(0.07, 0.6), 0.01, 0.03)
    ex, ey = bw / 2 - joint / 2 - np.abs(lx), bh / 2 - joint / 2 - np.abs(ly)
    edge = np.minimum(ex, ey)
    corner = np.hypot(np.clip(0.07 - ex, 0, 1), np.clip(0.07 - ey, 0, 1))
    worn = step(0.62, 0.98, chip) * 0.028 + step(0.055, 0.1, corner) * (r2[ident] > 0.45) * chip * 0.05
    edge = edge - worn
    face = step(-0.001, 0.004, edge)
    c, h, sm = concrete_skin(t, (0.345, 0.34, 0.325))
    c *= (0.80 + 0.36 * r1[ident])[..., None]
    c = mix(c, c * rgb(1.10, 0.98, 0.80), (r2[ident] > 0.82) * 0.8)
    coarse = t.noise(0.014, 0.35)
    h = h + (coarse - 0.5) * 0.0026 + r3[ident] * 0.0012 + (lx * r3[(ident * 7 + 3) % (nrow * ncol)] + ly * r3[(ident * 5 + 1) % (nrow * ncol)]) * 0.006
    c *= (0.86 + 0.28 * coarse)[..., None]
    h += np.minimum(np.clip(edge, 0, 1), 0.006) * 0.5
    # mortar, washed out in places
    mortar = flat(t, (0.375, 0.355, 0.315)) * (0.72 + 0.5 * t.noise(0.02, 0.4))[..., None]
    gone = step(0.55, 0.85, t.noise(0.35, 0.8))
    mh = -0.004 - 0.016 * gone + (t.noise(0.012, 0.4) - 0.5) * 0.003
    c = mix(mortar * (1 - 0.35 * gone)[..., None], c, face)
    h = mh * (1 - face) + h * face
    # blocks whose face has been shot away: the hollow cores show as two dark pockets
    dead = (r1[(ident * 11 + 5) % (nrow * ncol)] > 0.955)
    jag = t.noise(0.05, 0.6)
    core = step(0.062, 0.050, np.abs(np.abs(lx) - 0.095) + (jag - 0.5) * 0.03) * step(0.066, 0.054, np.abs(ly) + (jag - 0.5) * 0.03)
    ec, eh = exposed(t, 0.016)
    part = dead * step(-0.16, -0.09, lx * np.where(r2[ident] > 0.5, 1, -1) + (jag - 0.5) * 0.10)
    c = mix(c, ec * 0.82, part * face)
    h = h - part * face * (0.010 + 0.016 * jag) + part * face * eh * 0.8
    c = mix(c, ec * 0.16, part * core)
    h = h - part * core * 0.055
    # bullet marks and larger hits in the block
    hit, ring = t.craters(70, 0.012, 0.085, cluster=0.8)
    hm = step(0.05, 0.22, hit)
    # render: about a third of the wall still has it, thickest away from its broken edge
    lay = t.warp(0.70 * t.noise(1.5, 1.7) + 0.30 * t.noise(0.35, 1.3), 0.035, 0.09)
    lay = lay - 0.40 * hit
    cut = np.quantile(lay, 0.63)
    coat = step(cut, cut + 0.006, lay)
    dedge = t.dist(coat < 0.5)
    rc, rh, _ = concrete_skin(t, (0.47, 0.455, 0.40))
    rc = mix(rc, flat(t, (0.40, 0.43, 0.38)) * (0.8 + 0.35 * t.noise(0.3, 0.7))[..., None], step(0.42, 0.56, t.noise(0.9, 0.8)) * 0.75)   # faded paint
    rc = mix(rc * 1.18, rc, step(0.0, 0.012, dedge))                                                                                      # fresh broken edge
    rd, rs = t.cracks(26, 0.9, 0.7, 0.8)
    rcrack = step(0.0022, 0.0008, rd) * (0.4 + 0.6 * rs)
    rc *= (1 - 0.7 * rcrack)[..., None]
    rh = rh * 0.6 + 0.013 * step(0, 0.006, dedge) - rcrack * 0.003 + 0.004 * step(0.10, 0.0, dedge) * t.noise(0.2, 0.8)
    c = mix(c, ec * 0.95, hm * (1 - coat))
    h = h - hit * 0.020 * (1 - coat * 0.5)
    c = mix(c, rc, coat)
    h = np.where(coat > 0.02, h * (1 - coat) + rh * coat, h)
    c = mix(c, c * 1.25, ring * 0.45 * (1 - hm))
    # a crack that climbs along the joints like stairs
    stair = np.zeros((t.S, t.S), bool)
    for _ in range(4):
        x, y, way = t.rng.integers(ncol) * bw, t.rng.integers(nrow) * bh, t.rng.choice([-1, 1])
        for _ in range(int(t.rng.integers(7, 14))):
            n = int(bh * t.px)
            jj = (int(y * t.px) + np.arange(n)) % t.S
            shift = ((int(round(y / bh)) % 2) * 0.5) * bw
            ii = np.full(n, int((x - shift) * t.px))
            stair[jj, ii % t.S] = True
            y += bh
            m = int(bw * 0.5 * t.px)
            ii = int((x - shift) * t.px) + way * np.arange(m)
            stair[int(y * t.px) % t.S, ii % t.S] = True
            x += way * bw * 0.5 + (bw * 0.5 if (int(round(y / bh)) % 2) else -bw * 0.5) * 0 + 0.0
    sd = t.warp(t.dist(stair), 0.006, 0.03)
    sc = step(0.0075, 0.0025, sd) * (0.45 + 0.55 * t.noise(0.5, 0.8))
    c *= (1 - 0.85 * sc)[..., None]
    h -= sc * 0.018
    # dirt: dark runs from the top, dust low in every joint
    runs = step(0.50, 0.96, t.noise(0.14, 0.5, stretch=10)) * (0.3 + 0.7 * t.noise(1.2, 1.0))
    c = mix(c, c * rgb(0.46, 0.45, 0.43), runs * 0.95)
    c = mix(c, c * rgb(0.92, 0.70, 0.50), step(0.80, 1.0, t.noise(0.10, 0.5, stretch=12)) * 0.45)      # rust water
    c = mix(c, flat(t, (0.29, 0.25, 0.19)), (1 - face) * (1 - coat) * 0.30)
    return t, finish(t, "WornBlock", c, h, np.clip(sm * 0.8 + 0.04 * coat, 0.04, 0.3), np.zeros_like(h), out, cavity=0.05)


def ground(out, S=2048):
    """A concrete apron in 3 m slabs that has been driven on and shelled: open joints, broken corners, potholes, dirt."""
    t = Tile(S, 6.0, 5303)
    c, h, sm = concrete_skin(t, (0.315, 0.305, 0.285))
    slab = (np.floor(t.x / 3.0).astype(int) % 2) * 2 + np.floor(t.y / 3.0).astype(int) % 2
    c *= np.array([1.0, 0.88, 0.93, 1.07], np.float32)[slab][..., None]
    wob = (t.noise(0.35, 0.8) - 0.5) * 0.022
    dx = np.abs((t.x + wob + 1.5) % 3.0 - 1.5)
    dy = np.abs((t.y + wob + 1.5) % 3.0 - 1.5)
    dj = np.minimum(dx, dy)
    rag = t.noise(0.10, 0.6)
    jw = 0.006 + 0.030 * step(0.68, 0.97, rag) + 0.10 * step(0.80, 1.0, rag) * step(0.45, 0.10, np.maximum(dx, dy))
    joint = step(jw + 0.004, jw, dj)
    # old tar in some joints, then long cracks and patches of crazed concrete
    d, s = t.cracks(9, 3.4, 0.4, 0.40)
    wide = 0.0025 + 0.0085 * s
    crack = step(wide, wide * 0.5, d)
    dv, kv, _ = t.cells(0.27, 1.0, 0.16)
    zone = t.warp(t.noise(1.5, 0.9), 0.08, 0.2)
    craze = step(0.0085, 0.0035, dv) * step(0.62, 0.72, zone)
    sink = t.rng.random(kv.max() + 1).astype(np.float32)[kv] * step(0.62, 0.72, zone)
    h -= sink * 0.011
    c *= (1 - 0.26 * sink)[..., None]
    dh, sh = t.cracks(30, 0.9, 0.5, 0.5)
    hair = step(0.0026, 0.0012, dh) * (0.3 + 0.7 * sh)
    # potholes down to the broken stone
    hole_f = 0.75 * zone + 0.25 * t.noise(0.22, 0.6)
    cut = np.quantile(hole_f, 0.945)
    hole = step(cut, cut + 0.010, hole_f)
    deep = np.clip((hole_f - cut) / 0.05, 0, 1)
    hit, ring = t.craters(26, 0.02, 0.16, cluster=0.5)
    hm = step(0.04, 0.2, hit)
    broken = np.clip(np.maximum.reduce([hole, hm, joint * step(0.02, 0.05, jw)]), 0, 1)
    gh, tone, gd = gravel(t, 0.045, 0.22)
    fine_h, fine_tone, _ = gravel(t, 0.016, 0.2)
    soil = flat(t, (0.215, 0.175, 0.125)) * (0.75 + 0.5 * t.noise(0.03, 0.4))[..., None]
    stones = mix(soil, flat(t, (0.33, 0.315, 0.29)) * tone[..., None], step(0.002, 0.008, gd) * (tone > 0.9))
    stones = mix(stones, stones * fine_tone[..., None], 0.6)
    c = mix(c, stones, broken)
    h = h * (1 - broken) + broken * (gh * 0.9 + fine_h * 0.5 - 0.010) - hole * deep * 0.030 - hit * 0.030
    c = mix(c, c * 1.22, ring * (1 - broken) * 0.5)
    edge_light = np.clip(t.blur(broken, 0.012) * 3, 0, 1) * (1 - broken)
    c = mix(c, c * 1.15, edge_light * 0.8)
    for m, depth, dark in ((joint, 0.014, 0.72), (crack, 0.014, 0.80), (craze, 0.009, 0.70), (hair, 0.003, 0.45)):
        m = m * (1 - broken * 0.8)
        c *= (1 - dark * m)[..., None]
        h -= m * depth
    # oil, soot, tyre marks
    oil = step(0.90, 0.985, t.warp(t.noise(0.55, 1.1), 0.02, 0.05))
    c = mix(c, c * rgb(0.34, 0.33, 0.33), oil * (1 - broken) * 0.8)
    sm = sm + oil * 0.22 * (1 - broken)
    tyre = np.zeros_like(h)
    for cx, sway, w in ((1.05, 0.25, 0.11), (2.65, 0.25, 0.11), (4.4, -0.35, 0.10), (5.55, -0.35, 0.10)):
        track = np.abs((t.x - cx - sway * np.sin(t.y / t.T * 2 * np.pi) + t.T / 2) % t.T - t.T / 2)
        tread = 0.55 + 0.45 * (np.sin(t.y / 0.032 * 2 * np.pi + np.sign(track - 0.05) * 1.2) > -0.2)
        tyre = np.maximum(tyre, step(w, w - 0.03, track) * tread)
    c = mix(c, c * rgb(0.52, 0.52, 0.53), tyre * step(0.45, 0.85, t.noise(0.7, 0.8)) * (1 - broken) * 0.7)
    # blown dirt: lies in the low places and in drifts
    drift = step(0.50, 0.95, 0.72 * t.noise(1.3, 0.9) + 0.28 * t.noise(0.08, 0.5))
    low = np.clip((t.blur(h, 0.05) - h) / 0.006, 0, 1)
    dirt = np.clip(drift * 0.85 + low * 0.45 + np.exp(-dj / 0.05) * 0.35 * t.noise(0.4, 0.8), 0, 0.92)
    c = mix(c, flat(t, (0.275, 0.232, 0.168)) * (0.78 + 0.4 * t.noise(0.02, 0.3))[..., None], dirt * 0.78)
    h += dirt * 0.0025 + step(0.93, 0.985, t.noise(0.02, 0.5)) * 0.004 * drift       # grit
    sm = np.clip(sm * (1 - 0.6 * dirt) - 0.05 * broken, 0.03, 0.45)
    return t, finish(t, "WornGround", c, h, sm, np.zeros_like(h), out, cavity=0.06)


def flaked(t, paint, share, wave=0.35):
    """Paint over rusted steel. Returns colour, height, smoothness, metal and where the paint still is."""
    a, b = t.noise(0.06, 0.5), t.noise(0.18, 0.6)
    c = rust_colour(t, a, b) * (0.8 + 0.45 * t.noise(0.008, 0.2))[..., None]
    h = (t.noise(0.02, 0.5) - 0.5) * 0.0016 + (a - 0.5) * 0.001
    f = t.warp(0.5 * t.noise(wave, 1.1) + 0.28 * t.noise(wave * 0.6, 0.8, stretch=4) + 0.22 * t.noise(0.05, 0.6), 0.006, 0.02)
    cut = np.quantile(f, 1 - share)
    on = step(cut, cut + 0.012, f)
    near = np.clip((f - cut) / 0.10, 0, 1)
    p = flat(t, paint) * (0.82 + 0.30 * t.noise(0.25, 0.8) + 0.06 * t.noise(0.01, 0.3))[..., None]
    p = mix(p * rgb(1.25, 0.80, 0.55), p, step(0.0, 0.6, near))                                   # rust creeps under the edge
    run = step(0.55, 0.97, t.noise(0.05, 0.5, stretch=14)) * (0.3 + 0.7 * t.noise(0.5, 0.9))
    p = mix(p, flat(t, (0.26, 0.11, 0.045)), run * 0.75)
    c = mix(c, p, on)
    h += on * 0.0012 + step(0.35, 0.0, near) * on * 0.0007                                        # the edge curls up
    metal = np.clip(0.35 * (1 - on), 0, 1)
    sm = 0.14 + 0.06 * a + on * (0.20 - 0.14 * run)
    return c, h, sm, metal, on


def rust_film(t, c, sm, metal, on, strength=0.6):
    """Rust dust and pin holes over what is left of the paint. Without it, paint and rust are two flat tones, and a large
    plate looks like the skin of a giraffe from afar."""
    film = np.clip(0.30 + 0.55 * t.noise(0.30, 0.9) + 0.25 * t.noise(0.03, 0.4), 0, 1) * strength
    c = mix(c, flat(t, (0.150, 0.082, 0.045)) * (0.75 + 0.5 * t.noise(0.012, 0.3))[..., None], film * on)
    pin = step(0.80, 0.90, 0.6 * t.noise(0.016, 0.4) + 0.4 * t.noise(0.22, 0.8)) * on
    c = mix(c, flat(t, (0.135, 0.056, 0.027)), pin * 0.9)
    grime = step(0.40, 1.0, t.noise(0.7, 0.8))                                                  # one large tone over both
    c = c * (1.12 - 0.42 * grime)[..., None]
    sm = np.clip(sm - 0.10 * film * on - 0.06 * pin, 0.04, 1)
    return c, sm, metal * (1 - 0.5 * grime)


def rust_paint(out, S=1024):
    t = Tile(S, 2.4, 5304)
    c, h, sm, metal, on = flaked(t, (0.125, 0.135, 0.118), 0.58)
    scr, s = t.cracks(30, 0.35, 0.15, 0.0, heading=0.2, spread=0.7)
    line = step(0.0012, 0.0004, scr) * on
    c = mix(c, flat(t, (0.40, 0.39, 0.37)), line * 0.8)
    metal = np.maximum(metal, line * 0.9)
    c = mix(c, flat(t, (0.25, 0.21, 0.155)), step(0.62, 1.0, t.noise(0.5, 0.7)) * 0.35)
    c, sm, metal = rust_film(t, c, sm, metal, on, 0.55)
    return t, finish(t, "RustPaint", c, h, sm, metal, out, cavity=0.02)


def rust_plate(out, S=1024):
    """Tread plate: raised bars at right angles to each other, bright where boots and wheels run, rust between."""
    t = Tile(S, 1.8, 5305)
    c, h, sm, metal, on = flaked(t, (0.120, 0.115, 0.105), 0.34, 0.22)
    pitch = t.T / 40
    ci, cj = np.floor(t.x / pitch).astype(int), np.floor(t.y / pitch).astype(int)
    lx, ly = t.x - (ci + 0.5) * pitch, t.y - (cj + 0.5) * pitch
    sgn = np.where((ci + cj) % 2 == 0, 1.0, -1.0)
    u, v = (lx + sgn * ly) * np.sqrt(0.5), (lx - sgn * ly) * np.sqrt(0.5)
    r = np.hypot(np.clip(np.abs(u) - 0.0125, 0, 1), v) / 0.0052
    lug = np.sqrt(np.clip(1 - r * r, 0, 1))
    h += lug * 0.0022
    c, sm, metal = rust_film(t, c, sm, metal, on, 0.75)
    use = step(0.45, 0.95, t.noise(0.8, 0.9))
    bright = step(0.60, 0.98, lug) * (0.12 + 0.60 * use)                                        # only the tops of the bars
    c = mix(c, flat(t, (0.30, 0.285, 0.26)) * (0.8 + 0.3 * t.noise(0.02, 0.5))[..., None], bright * 0.8)
    metal = np.maximum(metal, bright * 0.75)
    sm = np.clip(sm + bright * 0.18, 0, 0.42)
    dirt = np.clip(step(0.45, 0.95, t.noise(0.4, 0.7)) * (1 - lug) * 0.8, 0, 1)
    c = mix(c, flat(t, (0.235, 0.195, 0.14)) * (0.8 + 0.4 * t.noise(0.01, 0.3))[..., None], dirt)
    metal *= 1 - dirt * 0.9
    sm = np.clip(sm - dirt * 0.12, 0.04, 1)
    return t, finish(t, "RustPlate", c, h, sm, metal, out, cavity=0.012)


def line_paint(out, S=1024):
    """White road paint that has been walked and driven off; the holes are in alpha."""
    t = Tile(S, 1.5, 5306)
    c = flat(t, (0.60, 0.59, 0.55)) * (0.80 + 0.22 * t.noise(0.2, 0.7) + 0.10 * t.noise(0.01, 0.3))[..., None]
    c = mix(c, flat(t, (0.29, 0.25, 0.19)), step(0.45, 1.0, t.noise(0.3, 0.6)) * 0.55)
    d, s = t.cracks(26, 0.5, 0.7, 0.8)
    f = t.warp(0.55 * t.noise(0.35, 0.8) + 0.45 * t.noise(0.04, 0.4), 0.006, 0.02)
    a = step(0.30, 0.36, f) * step(0.0012, 0.003, d)
    h = a * 0.001 + (t.noise(0.01, 0.4) - 0.5) * 0.0006
    return t, finish(t, "LinePaint", c, h, np.full_like(h, 0.2), np.zeros_like(h), out, alpha=a, cavity=0.02)


def dirt(out, S=1024):
    """Blown soil with grit and small stones, for the drifts along the foot of the walls."""
    t = Tile(S, 2.0, 5307)
    c = flat(t, (0.245, 0.203, 0.148)) * (0.70 + 0.35 * t.noise(0.5, 0.8) + 0.25 * t.noise(0.015, 0.4))[..., None]
    c = mix(c, flat(t, (0.31, 0.285, 0.24)), step(0.5, 0.95, t.noise(0.25, 0.7)) * 0.5)
    h = t.noise(0.35, 0.8) * 0.018 + t.noise(0.03, 0.6) * 0.006
    for size, share in ((0.050, 0.10), (0.022, 0.22), (0.010, 0.35)):
        gh, tone, gd = gravel(t, size, 0.24)
        on = step(0.14 * size, 0.30 * size, gd) * (tone > np.quantile(tone, 1 - share))
        c = mix(c, flat(t, (0.40, 0.385, 0.355)) * tone[..., None], on * 0.9)
        h += on * gh * 0.9
    return t, finish(t, "Dirt", c, h, np.full_like(h, 0.07), np.zeros_like(h), out, cavity=0.02)


def stain(out, name, colour, alpha):
    """A mark for a decal: only a colour map, the alpha says how much of it covers the surface."""
    lin = np.where(colour <= 0.0031308, colour * 12.92, 1.055 * np.power(np.maximum(colour, 1e-6), 1 / 2.4) - 0.055)
    pic = (np.clip(np.dstack([lin, alpha]), 0, 1) * 255 + 0.5).astype(np.uint8)[::-1]
    pic[..., :3] = pic[..., :3] // 3 * 3
    os.makedirs(out, exist_ok=True)
    Image.fromarray(pic).save(f"{out}/T_LR2_Gen2_{name}_BC.png", optimize=True)
    print(f"{name}: covers {alpha.mean():.2f} of its square")
    a = alpha[::-1, :, None]
    return (pic[..., :3] * a + 150 * (1 - a)).astype(np.uint8)


def polar(t):
    """Distance from the middle (1 = edge of the square) and a field that streams outward from it."""
    x, y = t.x / t.T * 2 - 1, t.y / t.T * 2 - 1
    r, a = np.hypot(x, y), np.arctan2(y, x)
    rays = np.zeros_like(r)
    for k, w in ((7, 0.30), (13, 0.26), (23, 0.22), (41, 0.22)):
        rays += w * (0.5 + 0.5 * np.sin(a * k + t.rng.random() * 6.3 + 1.6 * np.sin(a * 3 + t.rng.random() * 6.3)))
    return r, rays


def soot(out, S=1024):
    """Where something went off: a black core with grey streaks blown outward."""
    t = Tile(S, 2.4, 5308)
    r, rays = polar(t)
    n, fine = t.noise(0.35, 0.8), t.noise(0.03, 0.5)
    reach = 0.36 + 0.50 * rays * (0.6 + 0.8 * n)
    a = step(1.0, 0.0, r / np.maximum(reach, 0.1)) * 0.92
    a = np.maximum(a, 0.5 * step(0.95, 0.2, r) * step(0.45, 0.9, n))
    a *= (0.62 + 0.38 * step(0.2, 0.7, fine)) * step(1.0, 0.86, r)
    c = flat(t, (0.022, 0.020, 0.019)) * (0.7 + 0.8 * fine)[..., None]
    c = mix(c, flat(t, (0.16, 0.145, 0.125)), step(0.15, 0.42, r) * step(0.5, 0.9, t.noise(0.12, 0.6)) * 0.5)    # ash
    return t, stain(out, "StainSoot", c, np.clip(a, 0, 1))


def soil(out, S=1024):
    """Dried mud and blown soil: cloudy edges, thin in places, grit on top."""
    t = Tile(S, 3.0, 5309)
    r, _ = polar(t)
    n, mid, fine = t.warp(t.noise(0.9, 0.9), 0.10, 0.3), t.noise(0.16, 0.6), t.noise(0.018, 0.4)
    body = n * 0.62 + mid * 0.25 + fine * 0.13
    a = step(0.40, 0.72, body + 0.30 * (1 - r) - 0.14) * (0.50 + 0.50 * fine) * step(1.0, 0.62, r)
    c = flat(t, (0.155, 0.122, 0.082)) * (0.72 + 0.36 * mid + 0.30 * fine)[..., None]
    grit = step(0.90, 0.97, t.noise(0.012, 0.3))
    c = mix(c, flat(t, (0.30, 0.275, 0.23)), grit * 0.8)
    return t, stain(out, "StainSoil", c, np.clip(a * 0.94, 0, 1))


def oil_rust(out, S=1024):
    """Old oil with a rust-brown rim where water stood."""
    t = Tile(S, 1.8, 5310)
    r, _ = polar(t)
    n, mid, fine = t.warp(t.noise(0.6, 0.9), 0.08, 0.2), t.noise(0.10, 0.6), t.noise(0.014, 0.4)
    f = n * 0.72 + mid * 0.28 + 0.42 * (1 - r) - 0.21
    core, rim = step(0.60, 0.70, f), step(0.47, 0.58, f) * step(0.74, 0.60, f)
    drops = step(0.955, 0.975, t.noise(0.05, 0.9)) * step(0.95, 0.5, r)
    a = np.maximum.reduce([core * 0.86, rim * 0.62, drops * 0.8]) * (0.75 + 0.25 * fine) * step(1.0, 0.80, r)
    c = mix(flat(t, (0.150, 0.078, 0.036)), flat(t, (0.028, 0.025, 0.023)), np.maximum(core, drops)) * (0.75 + 0.5 * mid)[..., None]
    return t, stain(out, "StainOil", c, np.clip(a, 0, 1))


def brickwork(t, broken=0.07, tone=((0.300, 0.128, 0.082), (0.215, 0.098, 0.070)), dirt_in_joints=0.35):
    """Old brickwork: colour, height (m), where a brick face is (0 = joint). Corners knocked off, some faces gone, joints washed out."""
    bw, bh, joint = 0.24, 0.08, 0.011
    wob = (t.noise(0.4, 0.9) - 0.5) * 0.005
    row = np.floor((t.y + wob) / bh).astype(int)
    ox = (row % 2) * bw * 0.5
    col = np.floor((t.x + ox + wob) / bw).astype(int)
    nrow, ncol = max(1, int(round(t.T / bh))), max(1, int(round(t.T / bw)))
    ident = (row % nrow) * ncol + (col % ncol)
    lx, ly = (t.x + ox + wob) - (col + 0.5) * bw, (t.y + wob) - (row + 0.5) * bh
    n = nrow * ncol
    r1, r2, r3 = (t.rng.random(n).astype(np.float32)[ident] for _ in range(3))
    tx, ty, tz = (t.rng.normal(0, 1, n).astype(np.float32)[ident] for _ in range(3))
    chip, fine = t.warp(t.noise(0.05, 0.6), 0.008, 0.02), t.noise(0.012, 0.35)
    ex, ey = bw / 2 - joint / 2 - np.abs(lx), bh / 2 - joint / 2 - np.abs(ly)
    edge = np.minimum(ex, ey) - step(0.62, 0.98, chip) * 0.016 - step(0.045, 0.075, np.hypot(np.clip(0.05 - ex, 0, 1), np.clip(0.04 - ey, 0, 1))) * (r2 > 0.4) * 0.02
    face = step(-0.001, 0.0035, edge)
    c = mix(flat(t, tone[0]), flat(t, tone[1]), r1) * (0.74 + 0.40 * fine + 0.24 * (t.noise(0.10, 0.6) - 0.3))[..., None]
    c = mix(c, c * rgb(0.42, 0.40, 0.42), (r3 > 0.90) * 0.85)                                      # over-burnt bricks
    c = mix(c, c * rgb(1.35, 1.20, 1.05), (r3 < 0.08) * 0.8)
    h = np.minimum(np.clip(edge, 0, 1), 0.004) * 0.6 + tz * 0.0011 + (lx * tx + ly * ty * 2) * 0.010 + (fine - 0.5) * 0.0020
    gone = (r2 < broken)                                                                             # the face of the brick has come off
    jag = t.noise(0.03, 0.5)
    part = gone * step(-0.10, -0.03, lx * np.where(r1 > 0.5, 1, -1) + (jag - 0.5) * 0.10)
    c = mix(c, c * rgb(1.32, 1.16, 1.02) * (0.65 + 0.6 * jag)[..., None], part)
    h = h - part * (0.010 + 0.020 * jag)
    m = flat(t, (0.335, 0.315, 0.275)) * (0.66 + 0.55 * t.noise(0.015, 0.4))[..., None]
    washed = step(0.55, 0.85, t.noise(0.35, 0.8))
    mh = -0.0035 - 0.013 * washed + (fine - 0.5) * 0.003
    m = mix(m, flat(t, (0.20, 0.165, 0.12)), dirt_in_joints * washed)
    return mix(m * (1 - 0.35 * washed)[..., None], c, face), mh * (1 - face) + h * face, face


def run_marks(t, c, dark=0.9, rust=0.4):
    """Water and soot that ran down the wall."""
    runs = step(0.50, 0.96, t.noise(0.14, 0.5, stretch=10)) * (0.3 + 0.7 * t.noise(1.2, 1.0))
    c = mix(c, c * rgb(0.46, 0.45, 0.43), runs * dark)
    return mix(c, c * rgb(0.92, 0.70, 0.50), step(0.80, 1.0, t.noise(0.10, 0.5, stretch=12)) * rust)


def worn_render(out, S=2048):
    """Rendered house wall that was shelled: the coat has come off in plates and shows the bricks, the rest is cracked and stained.
    The coat is light and nearly without colour, so one set serves buildings of different paint."""
    t = Tile(S, 4.8, 5311)
    bc, bh, face = brickwork(t, 0.10)
    hit, ring = t.craters(46, 0.014, 0.075, cluster=0.75)
    # few large breaks, not many of one size: from far away an even pattern of dark patches reads as camouflage
    lay = t.warp(0.74 * t.noise(2.6, 1.6) + 0.26 * t.noise(0.45, 1.3), 0.050, 0.12) - 0.20 * hit
    cut = np.quantile(lay, 0.15)
    coat = step(cut, cut + 0.005, lay)                                                               # the top coat
    deep = np.quantile(lay, 0.065) + 0.030 * (t.noise(0.09, 0.7) - 0.5)
    base = step(deep, deep + 0.005, lay)                                                             # the rougher coat under it stays longer: a grey rim, brick only in the middle
    dedge = t.dist(coat < 0.5)
    rc, rh, _ = concrete_skin(t, (0.58, 0.555, 0.50))
    rc = mix(rc, flat(t, (0.63, 0.605, 0.545)) * (0.82 + 0.30 * t.noise(0.3, 0.7))[..., None], step(0.35, 0.55, t.noise(0.9, 0.9)) * 0.8)
    rc = mix(rc * 1.12, rc, step(0.0, 0.014, dedge))
    d, s = t.cracks(34, 1.1, 0.75, 0.9)
    crack = step(0.0024, 0.0008, d) * (0.4 + 0.6 * s)
    blister = step(0.10, 0.0, dedge) * step(0.4, 0.8, t.noise(0.2, 0.8))                              # the coat lifts before it falls
    rc = rc * (1 - 0.72 * crack)[..., None] * (1 - 0.16 * blister)[..., None]
    rh = rh * 0.5 + 0.017 * step(0, 0.004, dedge) - crack * 0.003 + 0.005 * blister
    uc = flat(t, (0.405, 0.385, 0.345)) * (0.74 + 0.48 * t.noise(0.02, 0.4))[..., None]
    bc = mix(bc, flat(t, (0.40, 0.37, 0.32)), 0.16 + 0.30 * step(0.35, 0.8, t.noise(0.12, 0.7)))          # lime dust and rests of the coat on the bricks
    uh = 0.008 + (t.noise(0.014, 0.4) - 0.5) * 0.004
    c, h = mix(bc, uc, base), bh * (1 - base) + uh * base
    c, h = mix(c, rc, coat), h * (1 - coat) + rh * coat
    ec, eh = exposed(t, 0.014)
    hm = step(0.10, 0.30, hit) * coat
    c, h = mix(c, uc * 1.15, hm), h - hm * 0.009
    c = mix(c, c * 1.18, ring * 0.4 * (1 - hm))
    c = run_marks(t, c, 0.80, 0.30)
    c = mix(c, c * rgb(0.80, 0.74, 0.64), step(0.4, 1.0, t.noise(0.7, 0.8)) * 0.5)
    return t, finish(t, "WornRender", c, h, np.clip(0.07 + 0.08 * coat * t.noise(0.2, 0.7), 0.04, 0.3), np.zeros_like(h), out, cavity=0.045)


def worn_brick(out, S=2048):
    """A brick yard wall after years of fighting: broken faces, hits, soot, salt, patches of other mortar."""
    t = Tile(S, 3.84, 5312)
    c, h, face = brickwork(t, 0.16)
    hit, ring = t.craters(70, 0.014, 0.11, cluster=0.8)
    hm = step(0.05, 0.25, hit)
    ec, eh = exposed(t, 0.010)
    raw = flat(t, (0.40, 0.185, 0.12)) * (0.6 + 0.7 * t.noise(0.012, 0.4))[..., None]
    c, h = mix(c, mix(raw, ec, 0.25), hm), h - hit * 0.030
    d, s = t.cracks(12, 1.5, 0.9, 0.7, heading=np.pi / 2, spread=0.7)
    line = step(0.0055, 0.0018, t.warp(d, 0.004, 0.03)) * (0.4 + 0.6 * s)
    c, h = c * (1 - 0.85 * line)[..., None], h - line * 0.014
    salt = step(0.66, 0.98, t.warp(t.noise(0.8, 0.8), 0.03, 0.1)) * (0.4 + 0.6 * t.noise(0.03, 0.5))
    c = mix(c, flat(t, (0.52, 0.49, 0.45)), salt * 0.45)
    smear = step(0.86, 0.91, t.warp(t.noise(0.9, 1.2), 0.03, 0.08))                                   # someone patched it
    mc = flat(t, (0.36, 0.345, 0.315)) * (0.75 + 0.45 * t.noise(0.03, 0.5))[..., None]
    c, h = mix(c, mc, smear * 0.92 * (1 - hm)), h * (1 - 0.8 * smear) + 0.004 * smear + (t.noise(0.05, 0.6) - 0.5) * 0.004 * smear
    c = run_marks(t, c, 0.95, 0.15)
    c = mix(c, c * 0.42, step(0.62, 1.0, t.noise(1.4, 0.9)) * 0.75)                                   # soot
    return t, finish(t, "WornBrick", c, h, np.full_like(h, 0.08), np.zeros_like(h), out, cavity=0.04)


def worn_sheet(out, S=2048):
    """Corrugated steel sheets on a hall: flaking paint, rust from the laps and screws down, dents, bare patches."""
    t = Tile(S, 3.6, 5313)
    pitch, wide, tall = 0.09, 0.90, 1.8
    dent = t.warp(t.noise(0.7, 1.4), 0.05, 0.2)
    bend = (dent - 0.5) * 0.007 + (t.noise(1.8, 1.6) - 0.5) * 0.012                                     # ribs that are not straight any more
    u = t.x + bend
    phase = np.abs(((u / pitch) % 1.0) * 2 - 1)                                                        # 0 rib, 1 valley
    rib = step(0.72, 0.28, phase)
    colm = np.floor(u / wide).astype(int) % int(round(t.T / wide))
    lap = np.minimum((u / wide) % 1.0, 1 - (u / wide) % 1.0) * wide                                    # distance to a sheet's side
    rowy = (t.y / tall) % 1.0 * tall                                                                   # height above the sheet's lower edge
    ident = colm + (np.floor(t.y / tall).astype(int) % int(round(t.T / tall))) * 7
    tone = t.rng.random(64).astype(np.float32)[ident]
    c, h0, sm, metal, on = flaked(t, (0.215, 0.222, 0.205), 0.80, 1.3)
    c = c * (0.80 + 0.36 * tone)[..., None]
    # rust starts where water stands: at the laps, under the screws, in the valleys
    low = step(0.45, 0.0, rowy) * (0.35 + 0.65 * t.noise(0.16, 0.6, stretch=5))
    side = step(0.07, 0.0, lap) * (0.3 + 0.7 * t.noise(0.3, 0.7))
    streak = step(0.55, 0.95, t.noise(0.07, 0.5, stretch=14)) * (0.35 + 0.65 * t.noise(0.8, 0.9))
    rc = rust_colour(t, t.noise(0.05, 0.5), t.noise(0.2, 0.6)) * (0.75 + 0.5 * t.noise(0.01, 0.3))[..., None]
    k = np.clip(np.maximum.reduce([low * 0.85, side * 0.8, streak * 0.75]) * (0.75 + 0.5 * step(0.3, 0.8, phase)), 0, 1)
    c = mix(c, rc, k)
    metal, sm = metal * (1 - k), sm * (1 - 0.6 * k) + 0.02
    h = rib * 0.020 + h0 + step(0.004, 0.0, rowy) * 0.004 + (dent - 0.5) * 0.022
    # screws in the valleys, two rows per sheet
    sx = ((u / (pitch * 2)) % 1.0 - 0.5) * pitch * 2 - pitch * 0.5
    for at in (0.10, 0.98):
        r = np.hypot(sx, rowy - at)
        head = step(0.0085, 0.0065, r)
        tail = step(0.012, 0.002, np.abs(sx)) * step(0.30, 0.0, at - rowy) * (rowy < at)
        c = mix(c, rc * 0.8, tail * 0.75)
        c = mix(c, flat(t, (0.30, 0.27, 0.24)) * (0.6 + 0.6 * tone)[..., None], head)
        h += head * 0.005
    # holes from fragments: dark, with a bright bent edge and rust below
    hit, ring = t.craters(60, 0.006, 0.030, cluster=0.85)
    hole = step(0.30, 0.42, hit)
    c = mix(c, flat(t, (0.33, 0.30, 0.27)), ring * 0.55 * (1 - hole))
    c = mix(c, flat(t, (0.012, 0.011, 0.010)), hole)
    h += ring * 0.003 * (1 - hole) - hole * 0.012
    c = mix(c, c * rgb(0.40, 0.38, 0.37), step(0.60, 1.0, t.noise(1.3, 0.9)) * 0.7)                     # smoke
    c = mix(c, flat(t, (0.21, 0.175, 0.125)), step(0.55, 1.0, t.noise(0.4, 0.7)) * step(0.4, 1.0, phase) * 0.45)
    return t, finish(t, "WornSheet", c, h, np.clip(sm, 0.04, 0.45) * (1 - hole), np.clip(metal, 0, 1) * (1 - hole), out, cavity=0.03)


SETS = {"Render": worn_render, "Brick": worn_brick, "Sheet": worn_sheet, "StainSoot": soot, "StainSoil": soil, "StainOil": oil_rust, "Concrete": concrete, "Block": block, "Ground": ground, "RustPlate": rust_plate, "RustPaint": rust_paint, "LinePaint": line_paint, "Dirt": dirt}

if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=OUT)
    ap.add_argument("--only", default=",".join(SETS))
    ap.add_argument("--preview")
    args = ap.parse_args()
    pics = []
    for name in args.only.split(","):
        t, pic = SETS[name](args.out)
        pics.append(pic)
        if args.preview:
            Image.fromarray(pic).save(args.preview.replace(".jpg", f"_{name}.jpg"), quality=90)
