"""12-26 (owner: "I want the game to look as photorealistic as possible"): walls and floors of the maps from photographs.

Until now every one of these surfaces was computed from noise (gen_wartorn_textures.py), and it showed: the same black cracks
and blotches on every barrier, wall and floor. Here each surface is put together from photographed CC0 surfaces of Poly Haven
(colour, relief, roughness; see THIRD_PARTY_ASSETS.md) at their real size: plaster over brick where it fell off, worn slabs
with joints, cast concrete with stains. Only WHERE a layer shows is computed. The files keep the names and layout of before:
  T_LR2_Gen2_<name>_BC.jpg   colour          T_LR2_Gen2_<name>_N.jpg   normal, +Y up          T_LR2_Gen2_<name>_Mask.png  HDRP mask

  py -3 Tools/fetch_photo_surfaces.py                 the photographs, to _Local/photo/src (about 1 GB, not in git)
  py -3 Tools/gen_photo_surfaces.py [--only WornBrick,...] [--size 4096] [--preview file.jpg] [--out folder]
Arrays are [y, x] with y up, like the texture's own v.
"""
import argparse, glob, os, sys
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gen_wartorn_textures import Tile, mix, step

SRC = "_Local/photo/src"
OUT = "Assets/LR2/Materials/Environment/Generated"
_cache = {}


def lin(a): return np.where(a <= 0.04045, a / 12.92, ((a + 0.055) / 1.055) ** 2.4).astype(np.float32)
def srgb(a): return np.where(a <= 0.0031308, a * 12.92, 1.055 * np.power(np.maximum(a, 1e-6), 1 / 2.4) - 0.055)
def lum(c): return c @ np.array([0.2126, 0.7152, 0.0722], np.float32)


def raw(asset, kind):
    if (asset, kind) not in _cache:
        f = glob.glob(f"{SRC}/{asset}_{kind}.*")
        if not f: sys.exit(f"{asset}_{kind} is missing: run Tools/fetch_photo_surfaces.py")
        im = np.asarray(Image.open(f[0]))
        full = 65535.0 if im.dtype == np.uint16 or im.dtype == np.int32 else 255.0
        a = im.astype(np.float32) / full
        if a.ndim == 3: a = a[..., :3]
        if kind in ("rough", "ao", "disp", "metal") and a.ndim == 3: a = a[..., 0]
        _cache[asset, kind] = a[::-1]
    return _cache[asset, kind]


class Layer:
    """One photographed surface laid `reps` times across the tile."""
    def __init__(self, t, asset, reps, shift=(0.0, 0.0), tone=None, colour=1.0, relief=1.0, turn=0):
        S = t.S
        def lay(a):
            if turn: a = np.rot90(a, turn)
            n = S // reps
            ch = [a] if a.ndim == 2 else [a[..., i] for i in range(a.shape[2])]
            ch = [np.asarray(Image.fromarray(c).resize((n, n), Image.LANCZOS if n < c.shape[0] else Image.BICUBIC)) for c in map(np.ascontiguousarray, ch)]
            a = ch[0] if a.ndim == 2 else np.stack(ch, -1)
            a = np.tile(a, (reps, reps) + (1,) * (a.ndim - 2))
            a = np.pad(a, [(0, S - a.shape[0]), (0, S - a.shape[1])] + [(0, 0)] * (a.ndim - 2), mode="wrap") if a.shape[0] < S else a
            return np.roll(a, (int(shift[1] * n), int(shift[0] * n)), (0, 1))
        self.c = np.clip(lay(lin(raw(asset, "diff"))), 0, 1)
        if tone is not None: self.c *= tone / max(1e-4, float(lum(self.c).mean()))
        if colour != 1.0: self.c = lum(self.c)[..., None] * (1 - colour) + self.c * colour
        n = raw(asset, "nor") * 2 - 1
        if turn:                                                    # the relief turns with the picture
            for _ in range(turn % 4): n = np.stack([-n[..., 1], n[..., 0], n[..., 2]], -1)
        nz = np.maximum(n[..., 2], 0.15)
        self.gx, self.gy = lay(np.ascontiguousarray(n[..., 0] / nz)) * relief, lay(np.ascontiguousarray(n[..., 1] / nz)) * relief
        self.s, self.ao, self.d = 1 - lay(raw(asset, "rough")), lay(raw(asset, "ao")), lay(raw(asset, "disp"))


KEYS = ("c", "gx", "gy", "s", "ao", "d")


def over(a, b, m):
    """b on a where m is 1."""
    r = Layer.__new__(Layer)
    for k in KEYS: setattr(r, k, mix(getattr(a, k), getattr(b, k), m))
    return r


def by_height(t, m, d_low, d_high, soft=0.12):
    """A blend that follows the relief of both photographs, so the border runs along grains and not along a soft line."""
    return step(0.5 - soft, 0.5 + soft, m + (d_high - d_low) * 0.30)


def finish(t, name, L, out, height=None, metal=0.0):
    """height: added relief in metres (edges of plaster, joints), beside that of the photographs."""
    gx, gy, ao = L.gx, L.gy, L.ao
    if height is not None:
        k = t.px * 0.5
        gx = gx + np.clip((np.roll(height, 1, 1) - np.roll(height, -1, 1)) * k, -1.6, 1.6)
        gy = gy + np.clip((np.roll(height, 1, 0) - np.roll(height, -1, 0)) * k, -1.6, 1.6)
        for r, w in ((0.006, 0.45), (0.025, 0.4)):
            ao = ao * (1 - w * np.clip((t.blur(height, r) - height) / (r * 0.45), 0, 1))
    n = np.stack([gx, gy, np.ones_like(gx)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    b8 = lambda a: (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)[::-1]
    albedo = np.clip(L.c, 0.010, 0.85)
    os.makedirs(out, exist_ok=True)
    Image.fromarray(b8(srgb(albedo))).save(f"{out}/T_LR2_Gen{1 if name in GEN1 else 2}_{name}_BC.jpg", quality=93, subsampling=0)
    Image.fromarray(b8(n * 0.5 + 0.5)).save(f"{out}/T_LR2_Gen{1 if name in GEN1 else 2}_{name}_N.jpg", quality=95, subsampling=0)
    m = np.dstack([b8(np.broadcast_to(np.float32(metal), ao.shape)), b8(np.clip(ao, 0.1, 1)), b8(np.ones_like(ao)), b8(np.clip(L.s, 0.02, 0.85))])
    m = np.asarray(Image.fromarray(m).resize((t.S // 2,) * 2, Image.BOX))
    Image.fromarray(((m.astype(np.int32) + 2) // 4 * 4).clip(0, 255).astype(np.uint8)).save(f"{out}/T_LR2_Gen{1 if name in GEN1 else 2}_{name}_Mask.png", optimize=True)
    sun = np.array([0.55, 0.45, 0.70]) / np.linalg.norm([0.55, 0.45, 0.70])
    lit = np.clip(n @ sun, 0, 1)[..., None] * np.array([1.0, 0.95, 0.86]) * 1.7 + np.clip(ao, 0.1, 1)[..., None] * np.array([0.62, 0.70, 0.82]) * 0.6
    print(f"{name}: {t.S} px, {t.T} m, colour {albedo.mean((0, 1)).round(3)}, smooth {L.s.mean():.2f}", flush=True)
    return b8(srgb(np.clip(albedo * lit, 0, 1)))


def streaks(t, length=0.9, width=0.05, share=0.3):
    """Where water has run down a wall."""
    a = t.noise(width, 0.6, stretch=14) * 0.7 + t.noise(0.5, 1.0, stretch=4) * 0.5
    return step(np.quantile(a, 1 - share), np.quantile(a, 1 - share * 0.15), a)


def bombed(t, asset, reps, big=1.3, **k):
    """The same photograph twice, shifted, taking turns in large patches: the repeat is not seen."""
    a, b = Layer(t, asset, reps, **k), Layer(t, asset, reps, shift=(0.43, 0.31), **k)
    m = t.noise(big, 1.1)
    return over(a, b, by_height(t, m, a.d, b.d, 0.10))


# ---------------------------------------------------------------------------------------------------- surfaces
def worn_concrete(S):
    """Cast barriers and blocks: board marks, grey weather, brown splashes, few hair cracks, aggregate where a corner took knocks."""
    t = Tile(S, 3.6, 7301)
    base = bombed(t, "concrete_wall_007", 2, tone=0.34, colour=0.55)
    grey = Layer(t, "dirty_concrete", 1, tone=0.33, colour=0.6)
    L = over(base, grey, by_height(t, t.noise(1.3, 1.0) * 0.8 - 0.02, base.d, grey.d))
    stone = Layer(t, "concrete_floor_01", 2, tone=0.25, colour=0.7, relief=1.3)
    f = t.noise(0.42, 0.75)
    m = step(np.quantile(f, 0.985), np.quantile(f, 0.991), f + 0.02 * t.noise(0.03, 0.5))
    L = over(L, stone, m)
    d, s = t.cracks(5, 1.1, 0.4, 0.15)
    hair = step(1.0, 0.0, d / (0.0007 + 0.0010 * s)) * (s > 0.05)
    L.c = L.c * (1 - 0.55 * hair)[..., None]
    wet = streaks(t, share=0.35)
    L.c = L.c * (1 - 0.30 * wet * t.noise(0.8, 1.0))[..., None] * (0.90 + 0.2 * t.noise(1.4, 1.2))[..., None]
    return t, L, -0.006 * m - 0.0012 * hair, 0.0


def worn_ground(S):
    """Slabs of a yard: joints every 3 m, wear, dust, oil and old water marks, a few long cracks that start at joints."""
    t = Tile(S, 6.0, 7302)
    a = bombed(t, "garage_floor", 3, big=2.2, tone=0.27, colour=0.45)
    b = bombed(t, "concrete_floor_02", 3, big=1.7, tone=0.245, colour=0.35)
    c = bombed(t, "concrete_floor_01", 3, big=1.9, tone=0.27, colour=0.45, relief=0.8)
    L = over(a, b, by_height(t, t.noise(2.3, 0.9), a.d, b.d))
    f = t.noise(1.4, 0.8)
    L = over(L, c, by_height(t, step(0.68, 0.86, f), L.d, c.d))
    # joints: sawn straight, their edges chipped, filled with grit
    wob = (t.noise(0.05, 0.6) - 0.5) * 0.004 + (t.noise(0.5, 0.8) - 0.5) * 0.004
    j = np.minimum(np.abs((t.x + 0.7) % 3.0 - 1.5), np.abs((t.y + 0.4) % 3.0 - 1.5)) + wob
    chip = step(0.80, 0.97, t.noise(0.10, 0.7)) * 0.020
    joint = step(0.0075, 0.0035, j - chip)
    d, s = t.cracks(7, 2.2, 0.45, 0.12)
    crack = step(1.0, 0.0, (d + (t.noise(0.02, 0.5) - 0.5) * 0.0025) / (0.0012 + 0.0022 * s)) * (s > 0.05)
    grit = Layer(t, "gravel_concrete_03", 3, tone=0.13, colour=0.6)
    L = over(L, grit, np.maximum(joint * 0.85, crack * 0.65))
    dust = step(0.55, 0.95, t.noise(1.8, 0.9)) * 0.35 + step(0.05, 0.0, j) * 0.18
    L.c = mix(L.c, np.array([0.30, 0.275, 0.235], np.float32), dust)
    L.s = L.s * (1 - 0.6 * dust)
    old = t.noise(1.1, 0.8)
    stain = step(0.90, 0.985, old)
    L.c = L.c * (1 - 0.42 * stain)[..., None] * (0.88 + 0.24 * t.noise(3.0, 1.2))[..., None]
    L.s = np.clip(L.s + 0.10 * stain, 0, 1)
    return t, L, -0.006 * joint - 0.0025 * crack, 0.0


def fallen(t, share, wave=1.5, ragged=0.35):
    """Where plaster has come off: a few large ragged places with small ones about them, not an even sprinkle."""
    f = t.noise(wave, 0.95) + ragged * 0.30 * (t.noise(0.20, 1.0) - 0.5) + 0.020 * (t.noise(0.03, 0.8) - 0.5)
    cut = np.quantile(f, 1 - share)
    return f - cut                                                   # > 0 = gone; about 0.01 a centimetre near the rim


def cut_bricks(asset="brick_wall_006", rows=39, ratio=(2.6, 4.1), cross=True):
    """Finds the single stretchers in a photographed wall: the bed joints as paths of least height, the cross joints between them.
    Returns (bed joint paths [rows+1, W], list of (row, x0, x1)), in the pixels of raw()."""
    from scipy.ndimage import gaussian_filter
    def ridge(a, cut=2.5):                                           # the wall bulges and is stained; only the joints count
        a = gaussian_filter(a, 1.5, mode="wrap"); a = a - gaussian_filter(a, a.shape[0] / rows * 0.7, mode="wrap")
        return np.clip(a / a.std(), -cut, 1.0)
    c = lin(raw(asset, "diff")); red = (c[..., 0] - c[..., 2]) / (c.sum(-1) + 0.02)      # mortar is lower and not red
    d = (ridge(raw(asset, "disp")) + ridge(red)) * 0.06
    W = d.shape[1]; step_y = d.shape[0] / rows
    prof = np.array([np.roll(d.mean(1), -o)[(np.arange(rows) * step_y).astype(int)].sum() for o in range(int(step_y))])
    o0, half, paths = int(prof.argmin()), int(step_y * 0.34), []
    for k in range(rows):
        band = np.take(d, np.arange(-half, half + 1) + int(round(o0 + k * step_y)), axis=0, mode="wrap")
        cost, back = band[:, 0].copy(), np.zeros(band.shape, int)
        for i in range(1, W):                                        # the path may climb one pixel per pixel, at a price
            c = np.stack([np.r_[9, cost[:-1]] + 0.02, cost, np.r_[cost[1:], 9] + 0.02])
            back[:, i] = c.argmin(0) - 1; cost = c.min(0) + band[:, i]
        j = int(cost.argmin()); q = np.empty(W)
        for i in range(W - 1, -1, -1): q[i] = j; j = min(max(j + back[j, i], 0), 2 * half)
        paths.append(gaussian_filter(q, 4 if cross else 90) - half + round(o0 + k * step_y))
    paths.append(paths[0] + d.shape[0]); paths = np.array(paths)
    if not cross: return paths, []
    from scipy.ndimage import map_coordinates
    v, found = np.linspace(0.25, 0.75, 9)[:, None], []
    for k in range(rows):
        y = paths[k] * (1 - v) + paths[k + 1] * v
        p = map_coordinates(d, [y, np.broadcast_to(np.arange(W), y.shape)], order=1, mode="grid-wrap").mean(0)
        near = lambda i: slice(max(0, i - int(step_y * 0.6)), i + int(step_y * 0.6))
        cuts = [i for i in range(4, W - 4) if p[i] == p[near(i)].min() and p[i] < p[max(0, i - int(step_y * 0.35)):i + int(step_y * 0.35)].max() - 0.05]
        tall = paths[k + 1] - paths[k]
        found += [(k, a, b) for a, b in zip(cuts, cuts[1:]) if ratio[0] < (b - a) / step_y < ratio[1]
                  and tall[a:b].min() > step_y * 0.78 and tall[a:b].max() < step_y * 1.25]
    return paths, found


def lift(asset, paths, k, x, v, side, tone, colour, relief):
    """The photograph read at column x and height v (0..1) between bed joints k and k+1."""
    from scipy.ndimage import map_coordinates
    W = paths.shape[1]; xi = np.floor(x).astype(int) % W
    y = paths[k, xi] * (1 - v) + paths[k + 1, xi] * v
    at = [y.astype(np.float32), x.astype(np.float32)]
    get = lambda a: map_coordinates(a, at, order=1, mode="grid-wrap").astype(np.float32)
    L = Layer.__new__(Layer)
    c = lin(raw(asset, "diff")); L.c = np.clip(np.stack([get(c[..., i]) for i in range(3)], -1), 0, 1)
    L.c *= tone / float(lum(L.c).mean()); L.c = lum(L.c)[..., None] * (1 - colour) + L.c * colour
    n = raw(asset, "nor") * 2 - 1; nz = np.maximum(n[..., 2], 0.15)
    L.gx, L.gy = get(n[..., 0] / nz) * relief * side, get(n[..., 1] / nz) * relief
    L.s, L.ao, L.d = 1 - get(raw(asset, "rough")), get(raw(asset, "ao")), get(raw(asset, "disp"))
    return L


def boards(t, tone, colour, relief=1.0, asset="weathered_brown_planks", rows=13, real=1.8, PH=0.15, butts=2):
    """Boards along x, PH wide, each a photographed one; where two meet end to end there is a gap. Returns (layer, height of the gaps)."""
    rng = np.random.default_rng(77)
    paths, _ = cut_bricks(asset, rows, cross=False)
    nr = int(round(t.T / PH)); row = np.floor(t.y / PH).astype(int); v = t.y / PH - row
    ends = np.sort((rng.random((nr, max(1, butts))) * 0.28 + np.arange(max(1, butts)) / max(1, butts) + rng.random((nr, 1))) % 1.0, 1) * t.T
    n = (t.x[..., None] >= ends[row]).sum(-1) if butts else np.zeros_like(row)      # which board of the row
    n = np.where(n == max(1, butts), 0, n); who = row * 8 + n
    near = np.min(np.abs((t.x[..., None] - ends[row] + t.T / 2) % t.T - t.T / 2), -1) if butts else np.full_like(t.x, 9.0)
    k = rng.integers(0, rows, nr * 8)[who]; off = (rng.random(nr * 8) * real)[who]; side = np.where(rng.random(nr * 8) < 0.5, -1, 1)[who]
    dx = (t.x - (ends[row, 0] if butts else 0)) % t.T
    x = (off + side * dx) / real * paths.shape[1]
    L = lift(asset, paths, k, x, v, side, tone, colour, relief)
    L.c = L.c * (0.80 + 0.4 * rng.random(nr * 8))[who][..., None]
    gap = step(0.0030, 0.0012, near)
    L.c = L.c * (1 - 0.85 * gap)[..., None]
    for at in (0.022, ):                                             # two nails by every end, one row of rust under them
        for h in (0.25, 0.75):
            d = np.hypot(near - at, (v - h) * PH); nail = step(0.0042, 0.0030, d)
            L.c = mix(L.c, np.array([0.055, 0.040, 0.032], np.float32), nail)
            L.c = L.c * (1 - 0.35 * step(0.012, 0.004, d) * (1 - nail))[..., None]
    return L, -0.004 * gap


def brick_layer(t, tone, colour, relief=1.0, asset="brick_wall_006", rows=39, ratio=(2.6, 4.1), PW=0.24, PH=0.08):
    """Photographed bricks laid one by one on the grid of the game's walls (LR2BrickWork: 0.24 x 0.08 m, every second course half a
    brick on), so the bricks that break out of a wall are the ones seen in it."""
    from scipy.ndimage import map_coordinates
    paths, found = cut_bricks(asset, rows, ratio)
    nr, nc = int(round(t.T / PH)), int(round(t.T / PW))
    row = np.floor(t.y / PH).astype(int); u = (t.x + (row % 2) * PW / 2) / PW
    col = np.floor(u).astype(int); u = u - col; v = t.y / PH - row
    rng = np.random.default_rng(len(found))
    order = np.concatenate([rng.permutation(len(found)) for _ in range(nr * nc // len(found) + 1)])[:nr * nc]
    pick = np.array(found)[order][(row % nr) * nc + (col % nc)]
    k, x0, x1 = pick[..., 0], pick[..., 1], pick[..., 2]
    flip = (rng.random(nr * nc) < 0.5)[(row % nr) * nc + (col % nc)]
    x = x0 + (x1 - x0) * np.where(flip, 1 - u, u)
    L = lift(asset, paths, k, x, v, np.where(flip, -1, 1), tone, colour, relief)
    print(f"  {len(found)} photographed bricks on {nr * nc} places", flush=True)
    return L


def worn_render(S):
    """Painted render (the material gives the colour, so the picture is near neutral): weather, fine cracks, and brick where it fell off."""
    t = Tile(S, 4.8, 7303)
    a = bombed(t, "plastered_wall_03", 1, tone=0.56, colour=0.35)
    b = Layer(t, "grey_plaster_02", 5, tone=0.50, colour=0.35, relief=0.8)
    p = Layer(t, "peeling_painted_wall", 3, tone=0.55, colour=0.0, relief=0.9)
    L = over(a, p, by_height(t, step(0.45, 0.8, t.noise(1.9, 0.9)), a.d, p.d))
    L = over(L, b, by_height(t, step(0.72, 0.95, t.noise(1.2, 0.8)), L.d, b.d))
    f = fallen(t, 0.10, 2.4)
    coat = step(-0.030, -0.018, f)                                   # the paint and finish coat went first: grey base coat shows round the hole
    base = Layer(t, "grey_plaster_02", 5, shift=(0.2, 0.6), tone=0.36, colour=0.6, relief=1.3)
    L = over(L, base, coat)
    brick = brick_layer(t, 0.145, 0.62, 1.1)
    gone = step(-0.0025, 0.0025, f)
    L = over(L, brick, gone)
    dust = gone * step(0.10, 0.0, f) * 0.35                          # mortar dust left on the bricks by the rim
    L.c = mix(L.c, np.array([0.33, 0.30, 0.26], np.float32), dust)
    run = streaks(t, share=0.4) * (1 - gone)
    L.c = L.c * (1 - 0.34 * run * (0.4 + 0.6 * t.noise(1.0, 0.9)))[..., None] * (0.86 + 0.26 * t.noise(2.2, 1.1))[..., None]
    return t, L, -0.004 * coat - 0.016 * gone, 0.0


def worn_brick(S):
    """Bare brickwork as photographed, weather over it, soot and lime in large soft areas, a skin of old plaster in places."""
    t = Tile(S, 3.84, 7304)
    a = brick_layer(t, 0.140, 0.62, 1.15)
    old = Layer(t, "grey_plaster_02", 3, tone=0.33, colour=0.5)
    f = fallen(t, 0.955, 1.6)
    # loose bricks read their mortar and their broken inside from two fixed places of this picture (LR2BrickMesher.MortarAt, RawAt)
    wob = (t.noise(0.12, 0.55) - 0.5) * 0.16 + 0.03
    mortar = np.maximum(np.abs(t.x - 1.67) - 0.215, np.abs(t.y - 1.655) - 0.085)
    skin = np.maximum(step(0.004, -0.004, f - 0.10 * (a.d - 0.5)), step(0.004, -0.004, mortar + wob * 0.6 - 0.045))
    inside = step(0.004, -0.004, np.maximum(np.abs(t.x - 2.662) - 0.09, np.abs(t.y - 3.188) - 0.074) + wob * 0.35 - 0.03)
    core = Layer(t, "rust_coarse_01", 4, tone=0.17, colour=0.0)      # only its grain: burnt clay is rough and even in colour
    core.c = (0.6 + 0.4 * lum(core.c)[..., None] / 0.17) * np.array([0.300, 0.140, 0.095], np.float32); core.s = core.s * 0 + 0.08
    L = over(over(a, core, inside), old, skin)
    L.c = L.c * (0.68 + 0.55 * t.noise(1.1, 1.0))[..., None]
    lime = step(0.80, 0.99, t.noise(0.7, 0.8)) * 0.28 * (1 - skin)
    L.c = mix(L.c, np.array([0.36, 0.34, 0.31], np.float32), lime)
    return t, L, 0.009 * skin - 0.006 * inside, 0.0


def worn_block(S):
    """Concrete blockwork with a thin coat of render that has come off in places."""
    t = Tile(S, 4.8, 7305)
    a = bombed(t, "plastered_wall_03", 1, tone=0.40, colour=0.55)
    g = Layer(t, "grey_plaster_02", 5, tone=0.36, colour=0.55)
    L = over(a, g, by_height(t, step(0.35, 0.75, t.noise(1.5, 0.9)), a.d, g.d))
    block = brick_layer(t, 0.21, 0.45, 1.3, "concrete_block_wall", 8, (1.3, 1.9), 0.40, 0.20)
    f = fallen(t, 0.22, 1.9)
    gone = step(-0.003, 0.003, f)
    L = over(L, block, gone)
    L.c = mix(L.c, np.array([0.31, 0.29, 0.26], np.float32), gone * step(0.09, 0.0, f) * 0.30)
    run = streaks(t, share=0.4)
    L.c = L.c * (1 - 0.32 * run * (0.4 + 0.6 * t.noise(1.0, 0.9)))[..., None] * (0.86 + 0.26 * t.noise(2.2, 1.1))[..., None]
    return t, L, -0.008 * gone, 0.0


def worn_sheet(S):
    """Corrugated sheet: zinc with rust that runs from the laps down."""
    t = Tile(S, 3.6, 7306)
    a = Layer(t, "worn_corrugated_iron", 2, tone=0.27, colour=0.5)
    r = Layer(t, "rusty_metal_05", 3, tone=0.075, colour=0.70, relief=0.5, turn=1)
    r.gx, r.gy, r.d = r.gx + a.gx, r.gy + a.gy, a.d
    r.ao = r.ao * a.ao
    lap = (t.y % 1.8) / 1.8                                          # 1 just under a lap
    f = t.noise(0.5, 0.8, stretch=3) * 0.70 + 0.30 * t.noise(0.06, 0.6, stretch=9) + 0.30 * lap ** 2
    m = step(np.quantile(f, 0.45), np.quantile(f, 0.80), f) * (0.55 + 0.45 * r.d)
    L = over(a, r, m)
    L.c = L.c * (0.80 + 0.4 * t.noise(1.2, 1.0))[..., None]
    L.s = np.clip(L.s * (1 - 0.35 * m), 0, 1)
    edge = step(0.012, 0.0, np.minimum(t.y % 1.8, 1.8 - t.y % 1.8))
    L.c = L.c * (1 - 0.6 * edge)[..., None]
    return t, L, None, np.where(m > 0.5, 0.0, 0.75).astype(np.float32)


def worn_container(S):
    """Painted container side: the paint near neutral, because each container's material gives the colour; rust from scratches and
    seams, dull scrapes where other containers rubbed."""
    t = Tile(S, 3.8, 7307)
    a = Layer(t, "container_side", 2, tone=0.42, colour=0.0, relief=1.15)
    r = Layer(t, "rusty_metal_05", 3, tone=0.075, colour=0.75, relief=0.5, turn=1)
    b = Layer(t, "rust_coarse_01", 2, tone=0.09, colour=0.75, relief=0.6)
    r = over(r, b, step(0.4, 0.6, t.noise(0.9, 0.9)))
    r.gx, r.gy, r.ao, d = r.gx + a.gx, r.gy + a.gy, r.ao * a.ao, r.d
    f = t.noise(1.5, 0.75, stretch=1.2) * 0.78 + 0.13 * t.noise(0.05, 0.6) + 0.12 * t.noise(0.10, 0.7, stretch=5) + 0.10 * (d - 0.5)
    m = step(np.quantile(f, 0.955), np.quantile(f, 0.972), f)
    halo = step(np.quantile(f, 0.84), np.quantile(f, 0.97), f)       # paint round the rust is stained and dull
    run = streaks(t, share=0.35)
    L = over(a, r, m)
    L.c = L.c * (1 - 0.26 * halo * (1 - m))[..., None] * (1 - 0.24 * run)[..., None] * (0.82 + 0.34 * t.noise(1.6, 1.1))[..., None]
    L.c = mix(L.c, L.c * np.array([1.12, 0.92, 0.74], np.float32), halo * (1 - m) * 0.55)
    L.s = np.clip(a.s * (0.75 + 0.3 * t.noise(0.6, 0.9)) * (1 - 0.55 * np.maximum(m, halo * 0.6)), 0.05, 0.6)
    return t, L, -0.0008 * m, 0.0


def worn_asphalt(S):
    """Street: old asphalt with its cracks, bleached and dark patches, dust along them."""
    t = Tile(S, 6.0, 7308)
    a = bombed(t, "asphalt_02", 2, big=2.6, tone=0.105, colour=0.5, relief=1.15)
    b = bombed(t, "worn_asphalt", 3, big=1.6, tone=0.092, colour=0.18)
    L = over(a, b, by_height(t, step(0.50, 0.85, t.noise(2.0, 0.9)), a.d, b.d))
    dust = step(0.55, 0.98, t.noise(1.7, 0.85)) * 0.40
    L.c = mix(L.c, np.array([0.20, 0.185, 0.16], np.float32), dust) * (0.84 + 0.32 * t.noise(2.6, 1.1))[..., None]
    oil = step(0.93, 0.995, t.noise(0.8, 1.0))
    L.c = L.c * (1 - 0.45 * oil)[..., None]
    L.s = np.clip(L.s * (1 - 0.4 * dust) + 0.14 * oil, 0, 1)
    return t, L, None, 0.0


def rust_paint(S):
    """Old plate and beams: rust with the last of the paint."""
    t = Tile(S, 2.4, 7309)
    a = Layer(t, "rusty_metal_05", 2, tone=0.068, colour=0.62, turn=1)
    b = Layer(t, "rust_coarse_01", 1, tone=0.066, colour=0.58)
    c = Layer(t, "rusty_metal_04", 1, tone=0.085, colour=0.65, turn=1)
    L = over(a, b, step(0.35, 0.65, t.noise(0.8, 0.9)))
    L = over(L, c, by_height(t, step(0.80, 1.0, t.noise(1.1, 0.9)), L.d, c.d))
    L.c = L.c * (0.78 + 0.44 * t.noise(1.0, 1.0))[..., None] * (1 - 0.3 * streaks(t))[..., None]
    L.s = np.clip(L.s * 0.8, 0.05, 0.5)
    return t, L, None, 0.0


def rust_plate(S):
    """Tread plate of stairs and decks."""
    t = Tile(S, 1.8, 7310)
    a = Layer(t, "metal_plate", 3, tone=0.085, colour=0.55, relief=1.1)
    r = Layer(t, "rusty_metal_05", 2, tone=0.075, colour=0.65, relief=0.4)
    r.gx, r.gy, r.ao, r.d = r.gx + a.gx, r.gy + a.gy, r.ao * a.ao, a.d
    L = over(a, r, step(0.50, 0.85, t.noise(0.8, 0.8)) * 0.8)
    top = step(0.62, 0.80, a.d) * step(0.35, 0.9, t.noise(0.7, 1.0))   # boots keep the lugs bright
    L.c = mix(L.c, np.array([0.21, 0.195, 0.18], np.float32), top * 0.55)
    mud = step(0.55, 0.95, t.noise(0.5, 0.7)) * step(0.7, 0.45, a.d) * 0.55
    L.c = mix(L.c, np.array([0.17, 0.145, 0.11], np.float32), mud)
    L.s = np.clip(L.s * 0.8 + 0.12 * top - 0.1 * mud, 0.05, 0.5)
    return t, L, None, (top * 0.6).astype(np.float32)


def dirt(S):
    t = Tile(S, 2.0, 7311)
    a = Layer(t, "brown_mud_dry", 1, tone=0.185, colour=0.62)
    L = over(a, Layer(t, "brown_mud_dry", 1, shift=(0.37, 0.58), tone=0.20, colour=0.50, turn=1), step(0.35, 0.65, t.noise(0.7, 0.8)))
    L.s = np.clip(L.s * 0.25, 0, 0.18)
    return t, L, None, 0.0


def floor_planks(S):
    t = Tile(S, 1.2, 7312)
    L, h = boards(t, 0.125, 0.55)
    L.s = L.s * 0.6
    L.c = L.c * (0.82 + 0.34 * t.noise(0.6, 1.0))[..., None]
    return t, L, h, 0.0


def crate_boards(S):
    """Army crate: green paint on boards, rubbed off along the edges and on the high grain."""
    t = Tile(S, 0.6, 7313)
    L, h = boards(t, 0.100, 0.50, relief=1.1, butts=0)
    L.s = L.s * 0.6
    p = Layer(t, "green_metal_rust", 1, tone=0.052, colour=0.62, relief=0.3)
    v = np.abs((t.y / 0.15) % 1 - 0.5) * 2                           # 1 at the edge of a board
    grain = lum(L.c) / lum(L.c).mean()
    f = t.noise(0.35, 0.6, stretch=0.7) * 0.70 + 0.12 * np.clip(grain - 0.6, 0, 1.2) + 0.34 * v ** 8 + 0.10 * t.noise(0.02, 0.5, stretch=0.35)
    m = 1 - step(np.quantile(f, 0.86), np.quantile(f, 0.93), f) * 0.85
    p.gx, p.gy, p.ao, p.d = L.gx * 0.75, L.gy * 0.75, L.ao, L.d
    p.c = p.c * (0.70 + 0.30 * np.clip(grain, 0, 1.6))[..., None] * np.array([1.20, 1.0, 0.74], np.float32)
    p.s = p.s * 0.6
    return t, over(L, p, m), h, 0.0


def painted_metal(S):
    """Painted sheet and pipes, near neutral: the material gives the colour."""
    t = Tile(S, 1.5, 7314)
    a = Layer(t, "green_metal_rust", 1, tone=0.50, colour=0.0)
    r = Layer(t, "rusty_metal_05", 1, tone=0.085, colour=0.75, relief=0.6)
    f = t.noise(0.6, 0.7) * 0.8 + 0.2 * t.noise(0.03, 0.6, stretch=2.5)
    m = step(np.quantile(f, 0.972), np.quantile(f, 0.985), f); halo = step(np.quantile(f, 0.88), np.quantile(f, 0.98), f) * (1 - m)
    L = over(a, r, m)
    L.c = L.c * (1 - 0.25 * streaks(t, width=0.03, share=0.3))[..., None] * (0.86 + 0.26 * t.noise(0.8, 1.0))[..., None]
    L.c = mix(L.c, L.c * np.array([0.95, 0.70, 0.50], np.float32), halo * 0.6)
    L.s = np.clip(L.s * (1 - 0.5 * np.maximum(m, halo * 0.5)), 0.05, 0.6)
    return t, L, -0.0005 * m, 0.0


ALL = dict(WornConcrete=worn_concrete, WornGround=worn_ground, WornRender=worn_render, WornBrick=worn_brick, WornBlock=worn_block, WornSheet=worn_sheet,
           WornContainer=worn_container, WornAsphalt=worn_asphalt, RustPaint=rust_paint, RustPlate=rust_plate, Dirt=dirt, FloorPlanks=floor_planks, CrateBoards=crate_boards, PaintedMetal=painted_metal)
GEN1 = ("FloorPlanks", "CrateBoards", "PaintedMetal")                # these keep the names of the first set
BIG = ("WornConcrete", "WornGround", "WornRender", "WornBrick", "WornBlock", "WornSheet", "WornContainer", "WornAsphalt")

if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--only", default=",".join(ALL)); ap.add_argument("--size", type=int, default=4096)
    ap.add_argument("--out", default=OUT); ap.add_argument("--preview")
    a = ap.parse_args()
    pics = []
    for n in a.only.split(","):
        t, L, h, metal = ALL[n](a.size if n in BIG else a.size // 2)
        pics.append(finish(t, n, L, a.out, h, metal))
        _cache.clear()
    if a.preview:
        w = 900
        o = Image.new("RGB", (w * min(3, len(pics)), w * ((len(pics) + 2) // 3)))
        for i, p in enumerate(pics): o.paste(Image.fromarray(p).resize((w, w), Image.LANCZOS), ((i % 3) * w, (i // 3) * w))
        o.save(a.preview, quality=90)
