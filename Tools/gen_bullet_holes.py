"""B254/B255: bullet damage with a real shape and large damage for the walls of the maps, computed from noise (no photo, no pack texture is used).

User 12-15: "need much more prominent bullet holes.... that looks like actual damage. deformity and stuff".

Every set is an atlas of 2x2 different hits. The game's hole shader (LR2/DecalHole) reads four files:
  T_LR2_Hole_<name>_BC.png    colour, alpha = how much of it covers the surface
  T_LR2_Hole_<name>_N.png     normal map from the height field, +Y up (Unity)
  T_LR2_Hole_<name>_Mask.png  R metallic, G ambient occlusion, B where the normal replaces the surface's own, A smoothness
  T_LR2_Hole_<name>_H.png     height, 0 = LOW mm below the surface, 255 = HIGH mm above it (the table SETS below; the
                              builder LR2BulletHoleBuilder.cs has the same numbers)

Usage: gen_bullet_holes.py [--out <folder>] [--only Concrete,Spall,Metal,Wood,Dirt,Glass,WallRender,WallBreak,WallBrick,WallBurst,WallSheet] [--preview <file.jpg>]
Arrays are indexed [y, x] with y up, like the texture's own v; they are turned over when they are saved.
"""
import argparse, os
import numpy as np
from PIL import Image
from scipy.ndimage import distance_transform_edt, gaussian_filter
from gen_wartorn_textures import Tile, mix, step, flat, rgb, exposed, gravel, brickwork, rust_colour

OUT = "Assets/LR2/FX/Textures/Holes"
PX = 512                                                                  # one hit; the atlas is 2 x 2 of them


class Hit(Tile):
    """One hit in the middle of its square."""
    def __init__(self, metres, seed, px=PX):
        super().__init__(px, metres, seed)
        self.X, self.Y = self.x - metres / 2, self.y - metres / 2
        self.r, self.a = np.hypot(self.X, self.Y), np.arctan2(self.Y, self.X)
        self.q = self.r / (metres / 2)                                     # 1 = edge of the square

    def off(self, x, y):
        """Moves the middle of the hit."""
        self.X, self.Y = self.x - self.T / 2 - x, self.y - self.T / 2 - y
        self.r, self.a = np.hypot(self.X, self.Y), np.arctan2(self.Y, self.X)
        return self

    def lobes(self, parts):
        """A wavy circle: 1 + sum of w * sin(k * angle + random phase)."""
        out = np.ones_like(self.r)
        for k, w in parts:
            out += w * np.sin(self.a * k + self.rng.random() * 6.283)
        return out

    def rays(self):
        out = np.zeros_like(self.r)
        for k, w in ((5, 0.26), (9, 0.26), (17, 0.24), (31, 0.24)):
            out += w * (0.5 + 0.5 * np.sin(self.a * k + self.rng.random() * 6.283 + 1.4 * np.sin(self.a * 2 + self.rng.random() * 6.283)))
        return out

    def cell_mean(self, field, k):
        n = k.max() + 1
        return (np.bincount(k.ravel(), field.ravel(), n) / np.maximum(np.bincount(k.ravel(), minlength=n), 1)).astype(np.float32)[k]

    def inside(self, mask):
        """Distance in m from the edge, inward."""
        return (distance_transform_edt(mask) / self.px).astype(np.float32)

    def runs(self, lines):
        """Draws polylines [(x, y, strength), ...]. Returns (distance to the nearest line in m, its strength there)."""
        mask = np.zeros((self.S, self.S), bool)
        power = np.zeros((self.S, self.S), np.float32)
        for line in lines:
            for (x0, y0, s0), (x1, y1, s1) in zip(line, line[1:]):
                n = max(2, int(np.hypot(x1 - x0, y1 - y0) * self.px * 2))
                t = np.linspace(0, 1, n)
                i = ((x0 + (x1 - x0) * t + self.T / 2) * self.px).astype(int)
                j = ((y0 + (y1 - y0) * t + self.T / 2) * self.px).astype(int)
                ok = (i >= 0) & (j >= 0) & (i < self.S) & (j < self.S)
                mask[j[ok], i[ok]] = True
                power[j[ok], i[ok]] = np.maximum(power[j[ok], i[ok]], (s0 + (s1 - s0) * t)[ok])
        if not mask.any():
            return np.full_like(power, 1.0), power
        d, (a, b) = distance_transform_edt(~mask, return_indices=True)
        return (d / self.px).astype(np.float32), power[a, b]

    def cracks_out(self, count, start, short, long, turn=0.45, fork=0.5):
        """Cracks that run outward from the crater: straight stretches with sudden turns, forks, getting thinner."""
        lines, base = [], self.rng.random() * 6.283
        for c in range(count):
            ang = base + (c + self.rng.uniform(-0.35, 0.35)) * 6.283 / count
            todo = [(np.cos(ang) * start * 0.8, np.sin(ang) * start * 0.8, ang, self.rng.uniform(short, long), self.rng.uniform(0.6, 1.0), 0)]
            while todo:
                x, y, h, left, s, depth = todo.pop()
                total, line = left, [(x, y, s)]
                while left > 0:
                    d = min(left, self.rng.uniform(0.05, 0.14) * long)
                    h += self.rng.normal(0, turn)
                    out = np.arctan2(y, x)
                    h += 0.5 * np.arctan2(np.sin(out - h), np.cos(out - h))     # pulled back to "away from the hit"
                    x, y, left = x + np.cos(h) * d, y + np.sin(h) * d, left - d
                    line.append((x, y, s * max(0.05, left / total)))
                    if depth < 2 and self.rng.random() < fork * d / long * 2:
                        todo.append((x, y, h + self.rng.choice([-1, 1]) * self.rng.uniform(0.5, 1.0), left * self.rng.uniform(0.4, 0.8), s * 0.7, depth + 1))
                lines.append(line)
        return self.runs(lines)


def fade_out(h, a, start=0.80):
    return a * step(1.0, start, h.q) * (np.maximum(np.abs(h.X), np.abs(h.Y)) < h.T / 2 - 4 / h.px)


# ------------------------------------------------------------------------------------------------ the hits
def concrete(seed, metres=0.34, radius=0.056, deep=0.017, pit_r=0.013, pits=1, cracks=(5, 0.045, 0.085), bar=False, stones=0.012):
    """A cone of broken concrete: stepped chips along the rim, stones in it, a dark pit where the bullet stopped, cracks, dust."""
    h = Hit(metres, seed)
    rim = radius * h.lobes(((2, 0.10), (3, 0.14), (5, 0.10), (8, 0.06))) * (0.80 + 0.40 * h.noise(radius * 0.9, 0.7))
    f = h.r / rim
    _, k, _ = h.cells(radius * 0.22, 1.0, radius * 0.12)
    _, big, _ = h.cells(radius * 0.50, 1.0, radius * 0.22)
    fc = 0.55 * h.cell_mean(f, k) + 0.45 * h.cell_mean(f, big)
    hole = fc < 1.0
    flake = ~hole & (fc < 1.34) & (h.rng.random(k.max() + 1)[k] < 0.36)     # thin chips that came off around it
    din = h.inside(hole)
    edge = step(0, radius * 0.07, din)
    bowl = np.clip(1 - f, 0, 1) ** 0.85
    depth = edge * deep * 0.24 + bowl * deep * 0.74
    depth = mix(depth, h.cell_mean(depth, k), 0.45 * hole)                   # broken in steps, not a smooth bowl
    tilt = (h.rng.normal(0, 1, k.max() + 1)[k] * h.X + h.rng.normal(0, 1, k.max() + 1)[k] * h.Y)
    tilt = tilt - h.cell_mean(tilt, k)
    depth += edge * tilt * 0.24
    ex, gh, = exposed(h, stones)
    depth -= edge * np.clip(gh, -0.004, 0.006) * 0.55
    where = np.zeros_like(h.r)
    for p in range(pits):                                                     # where the bullets stopped
        at = h.rng.uniform(0.15, 0.62) * radius if pits > 1 else 0.0
        th = h.rng.random() * 6.283
        d = np.hypot(h.X - np.cos(th) * at, h.Y - np.sin(th) * at) / (pit_r * (0.85 + 0.3 * h.noise(pit_r * 1.5, 0.6)) * h.rng.uniform(0.85, 1.15))
        where = np.maximum(where, step(1.25, 0.45, d))
    depth += where * deep * (0.45 if pits == 1 else 0.30)
    depth = np.maximum(depth, 0) * hole + flake * (0.0016 + 0.0010 * h.noise(0.01, 0.5))
    steel = np.zeros_like(h.r)
    if bar:                                                                   # a reinforcing bar shows at the bottom
        th = h.rng.uniform(-0.25, 0.25) + (np.pi / 2 if h.rng.random() < 0.5 else 0)
        across = -h.X * np.sin(th) + h.Y * np.cos(th) + h.rng.uniform(-0.3, 0.3) * radius
        along = h.X * np.cos(th) + h.Y * np.sin(th)
        top = deep * 0.66 - np.sqrt(np.clip(0.008 ** 2 - across ** 2, 0, None)) - 0.0012 * (np.abs(np.sin(along * 370)) > 0.75)
        on = (np.abs(across) < 0.0079) & (top < depth)
        steel = on.astype(np.float32)
        depth = np.where(on, top, depth)
    cd, cs = h.cracks_out(cracks[0], radius * 0.9, cracks[1], cracks[2])
    line = step(1.0, 0.45, cd / np.maximum(0.00035 + 0.0013 * cs, 1e-6)) * (cs > 0.04)
    line = np.where(hole, 0, line)
    height = -depth - line * 0.004 * cs + np.where(hole | flake, 0, 0) * 0.0

    fresh = ex * rgb(1.36, 1.34, 1.30)                                        # freshly broken: lighter than the old skin
    fresh = mix(fresh, flat(h, (0.56, 0.535, 0.49)), step(radius * 0.13, 0.0, din) * 0.50 * hole)      # crushed white rim
    lead = step(1.0, 0.25, h.r / (pit_r * 3.1)) * (0.35 + 0.65 * h.noise(0.012, 0.5)) if pits == 1 else where * 0.8
    fresh = mix(fresh, flat(h, (0.085, 0.083, 0.085)), np.clip(lead, 0, 1) * 0.72)
    fresh *= ((1 - 0.88 * where) * (1 - 0.55 * step(0.15, 0.9, bowl)))[..., None]
    fresh = mix(fresh, flat(h, (0.15, 0.072, 0.036)) * (0.6 + 0.8 * h.noise(0.008, 0.5))[..., None], steel)
    dust = step(0.98, 0.18, h.q / (0.50 + 0.55 * h.rays())) * (0.42 + 0.58 * h.noise(0.03, 0.6)) * 0.24
    specks = step(0.985, 0.995, h.noise(0.0055, 0.3)) * step(0.80, 0.30, h.q) * 0.7
    colour = flat(h, (0.47, 0.445, 0.40)) * (0.86 + 0.28 * h.noise(0.02, 0.5))[..., None]
    alpha = np.maximum(dust, specks)
    colour = mix(colour, flat(h, (0.055, 0.052, 0.048)), line * 0.95)
    alpha = np.maximum(alpha, line * np.clip(0.35 + cs, 0, 0.95))
    colour = mix(colour, ex * rgb(1.45, 1.43, 1.40), flake)
    colour = mix(colour, fresh, hole)
    solid = np.clip(gaussian_filter((hole | flake).astype(np.float32), 0.7) * 1.15, 0, 1)
    alpha = np.maximum(alpha, solid)
    return h, colour, alpha, height, 0.06 + 0.22 * steel, steel * 0.6, np.maximum(solid, line)


def spall(seed):
    """Many hits in one place: the face of the wall is gone, stones and sometimes the steel bar show."""
    return concrete(seed, metres=0.66, radius=0.150, deep=0.036, pit_r=0.019, pits=5, cracks=(9, 0.06, 0.14), bar=seed % 2 == 0, stones=0.019)


def metal(seed, metres=0.17):
    """Sheet steel: a round hole with a torn, turned-up lip, the sheet pushed in around it, the paint burst off."""
    h = Hit(metres, seed)
    R = 0.0058 * h.lobes(((2, 0.07), (3, 0.08), (7, 0.05)))
    tears = h.rng.integers(4, 7)
    phase = h.rng.random() * 6.283
    tear = np.abs(np.sin((h.a + 0.25 * np.sin(h.a * 2 + phase)) * tears / 2 + phase)) ** 0.5    # 0 in the gaps between the petals
    lip_r = R * (1.45 + 0.35 * tear)
    lip = np.exp(-((h.r - lip_r) / (0.0021 + 0.0012 * tear)) ** 2) * (0.25 + 0.85 * tear) * 0.0036
    through = step(1.12, 0.92, h.r / R)
    bowl = -0.0062 * np.exp(-(h.r / 0.023) ** 2)
    wave = (h.noise(0.05, 1.2) - 0.5) * 0.0016 * step(0.075, 0.02, h.r)
    _, k, _ = h.cells(0.0046, 1.0, 0.003)
    flake_r = 0.0215 * h.lobes(((2, 0.16), (3, 0.14), (5, 0.14), (9, 0.10))) * (0.65 + 0.75 * h.noise(0.018, 0.6))
    f = h.cell_mean(h.r / flake_r, k)
    bare = (f < 1) | ((f < 1.6) & (h.rng.random(k.max() + 1)[k] < 0.16))
    bare |= h.r < 0.0105
    din = h.inside(bare)
    streak = h.noise(0.004, 0.4)
    ring = 0.5 + 0.5 * np.sin(h.a * 90 + 6 * h.noise(0.01, 0.6))
    cd, cs = h.cracks_out(7, 0.012, 0.012, 0.040, turn=0.12, fork=0.0)        # scratches from fragments
    scratch = step(1.0, 0.3, cd / np.maximum(0.0002 + 0.0007 * cs, 1e-6)) * (cs > 0.1) * ~bare
    height = bowl + wave + lip - bare * 0.00035 - through * 0.016 - scratch * 0.0003
    steel = flat(h, (0.50, 0.49, 0.475)) * (0.62 + 0.40 * streak + 0.22 * ring * step(0.026, 0.008, h.r))[..., None]
    steel = mix(steel, flat(h, (0.80, 0.78, 0.75)), np.clip(lip / 0.0030, 0, 1) * 0.75)                  # bright torn edge
    steel = mix(steel, flat(h, (0.20, 0.12, 0.085)), step(0.0016, 0.0002, din) * 0.75)                    # burnt paint edge
    burn = step(0.066, 0.016, h.r * (0.75 + 0.5 * h.rays())) * (0.45 + 0.55 * h.noise(0.012, 0.5))
    colour = flat(h, (0.045, 0.042, 0.040)) * (0.7 + 0.6 * h.noise(0.01, 0.5))[..., None]
    alpha = burn * 0.60
    colour = mix(colour, flat(h, (0.50, 0.49, 0.475)), scratch)
    alpha = np.maximum(alpha, scratch * 0.9)
    colour = mix(colour, steel, bare)
    solid = np.clip(gaussian_filter(bare.astype(np.float32), 0.6) * 1.1, 0, 1)
    alpha = np.maximum(alpha, solid)
    colour = mix(colour, flat(h, (0.010, 0.010, 0.011)), through)
    metal_ = np.maximum(bare * (1 - step(0.0016, 0.0002, din) * 0.7), scratch) * (1 - through)
    smooth = np.where(bare, 0.46 + 0.20 * streak, 0.16) * (1 - through)
    cover = np.maximum(step(0.044, 0.020, h.r), solid)
    return h, colour, alpha, height, smooth, metal_, cover


def wood(seed, metres=0.26):
    """Splinters along the grain (the x direction): strips torn out to both sides, pale raw wood, a dark hole."""
    h = Hit(metres, seed)
    y = h.Y + 0.004 * (h.noise(0.09, 1.0, 1.0) - 0.5)
    half = 0.0215 * h.rng.uniform(0.85, 1.2)
    reach = np.zeros_like(h.r)
    deep = np.zeros_like(h.r)
    at = -half * 1.25
    edges = []
    while at < half * 1.25:                                                   # strips of 1.5 to 4 mm
        w = h.rng.uniform(0.0015, 0.0042)
        on = (y >= at) & (y < at + w)
        mid = (at + w / 2) / half
        size = max(0.0, 1 - mid * mid) ** 0.6
        right, left = (0.060 * size * h.rng.uniform(0.25, 1.15) for _ in range(2))
        reach = np.where(on, np.where(h.X > 0, right, left), reach)
        deep = np.where(on, h.rng.uniform(0.0028, 0.0078) * (0.35 + 0.65 * size), deep)
        edges.append(at)
        at += w
    run = np.abs(h.X) / np.maximum(reach, 1e-4)
    ragged = run + 0.18 * (h.noise(0.022, 0.3, 0.12) - 0.5)
    torn = (ragged < 1) | (h.r < 0.0085 * h.lobes(((3, 0.12), (5, 0.10))))
    grain = h.noise(0.040, 0.3, 0.035)                                        # long streaks along x
    grain2 = h.noise(0.090, 0.6, 0.08)
    d = deep * np.clip(1 - run, 0, 1) ** 0.45 + (grain - 0.5) * 0.0012
    up = np.exp(-((ragged - 1.10) / 0.13) ** 2) * (np.abs(h.Y) < half * 1.1) * (reach > 0.008) * 0.0030 * step(0.35, 0.75, grain2)    # lifted ends
    R = 0.0052 * h.lobes(((2, 0.10), (3, 0.10), (6, 0.08)))
    through = step(1.15, 0.85, h.r / R)
    height = np.where(torn, -np.maximum(d, 0.0004), up) - through * 0.020
    raw = mix(flat(h, (0.50, 0.335, 0.185)), flat(h, (0.70, 0.53, 0.33)), grain) * (0.82 + 0.30 * grain2)[..., None]
    raw = mix(raw, flat(h, (0.20, 0.115, 0.060)), step(0.0035, 0.0075, d) * 0.55)
    raw = mix(raw, flat(h, (0.035, 0.028, 0.022)), step(2.1, 1.0, h.r / R) * 0.85)
    raw = mix(raw, flat(h, (0.010, 0.009, 0.008)), through)
    lifted = np.clip(up / 0.0014, 0, 1) * ~torn
    cd, cs = h.runs([[(sx * 0.02, yy, 0.9), (sx * 0.06, yy + h.rng.uniform(-0.002, 0.002), 0.6), (sx * h.rng.uniform(0.066, 0.100), yy + h.rng.uniform(-0.003, 0.003), 0.05)]
                     for sx in (-1, 1) for yy in h.rng.uniform(-half, half, 2)])        # splits along the grain
    split = step(1.0, 0.4, cd / np.maximum(0.0002 + 0.0007 * cs, 1e-6)) * ~torn
    height -= split * 0.003
    soot = step(0.050, 0.010, h.r * (0.8 + 0.4 * h.rays())) * 0.34 * h.noise(0.012, 0.5)
    colour = flat(h, (0.05, 0.042, 0.034))
    alpha = np.maximum(soot, split * 0.92)
    colour = mix(colour, raw, np.maximum(torn, lifted))
    solid = np.clip(gaussian_filter(torn.astype(np.float32), 0.6) * 1.1, 0, 1)
    alpha = np.maximum.reduce([alpha, solid, lifted * 0.9])
    return h, colour, alpha, height, np.full_like(h.r, 0.10), np.zeros_like(h.r), np.maximum.reduce([solid, split, np.clip(up / 0.0008, 0, 1)])


def dirt(seed, metres=0.46):
    """Soil thrown out: a soft crater, darker and wetter inside, a raised rim, crumbs around it."""
    h = Hit(metres, seed)
    R = 0.062 * h.lobes(((2, 0.10), (3, 0.12), (5, 0.08))) * (0.82 + 0.36 * h.noise(0.05, 0.7))
    f = h.r / R
    gh, tone, _ = gravel(h, 0.009, 0.22)
    clod = np.clip(gh, 0, None)
    thrown = step(2.9, 1.0, f / (0.55 + 0.75 * h.rays()))
    lumps = step(0.62, 0.80, h.noise(0.016, 0.5) * 0.72 + 0.28 * thrown) * thrown * step(0.9, 1.1, f)
    height = -0.027 * np.clip(1 - f, 0, 1) ** 0.75 + 0.0105 * np.exp(-((f - 1.12) / 0.26) ** 2) * (0.5 + h.noise(0.03, 0.6))
    height += clod * 1.3 * step(1.7, 0.4, f) + lumps * 0.0055 * (0.5 + h.noise(0.008, 0.4))
    fine = h.noise(0.006, 0.3)
    wet = flat(h, (0.078, 0.057, 0.038)) * (0.70 + 0.55 * fine)[..., None] * tone[..., None]
    dry = flat(h, (0.225, 0.178, 0.122)) * (0.70 + 0.55 * fine)[..., None]
    colour = mix(wet, dry, step(0.75, 1.5, f + 0.5 * (h.noise(0.03, 0.6) - 0.5)))
    colour = mix(colour, flat(h, (0.030, 0.023, 0.016)), step(0.42, 0.0, f) * 0.75)
    alpha = np.maximum.reduce([step(1.75, 1.15, f + 0.45 * (h.noise(0.018, 0.5) - 0.5)), lumps, thrown * 0.35 * h.noise(0.02, 0.5)])
    return h, colour, alpha, height, np.full_like(h.r, 0.06), np.zeros_like(h.r), np.maximum(step(1.75, 1.15, f), lumps)


def glass(seed, metres=0.32):
    """A web: straight cracks outward, pieces of rings between them, crushed white glass around the hole."""
    h = Hit(metres, seed)
    n = int(h.rng.integers(12, 17))
    ang = np.sort((np.arange(n) + h.rng.uniform(-0.32, 0.32, n)) * 6.283 / n)
    long = h.rng.uniform(0.07, 0.150, n)
    lines = []
    for a, l in zip(ang, long):
        bend = h.rng.normal(0, 0.05)
        lines.append([(np.cos(a) * 0.004, np.sin(a) * 0.004, 1.0), (np.cos(a + bend) * l * 0.5, np.sin(a + bend) * l * 0.5, 0.8), (np.cos(a) * l, np.sin(a) * l, 0.12)])
    for ring in (0.017, 0.034, 0.060, 0.088):
        for i in range(n):
            j = (i + 1) % n
            if h.rng.random() < (0.95 if ring < 0.02 else 0.72 if ring < 0.05 else 0.42) and min(long[i], long[j]) > ring:
                r0, r1 = ring * h.rng.uniform(0.88, 1.12, 2)
                lines.append([(np.cos(ang[i]) * r0, np.sin(ang[i]) * r0, 0.8), (np.cos(ang[j]) * r1, np.sin(ang[j]) * r1, 0.7)])
    cd, cs = h.runs(lines)
    line = step(1.0, 0.35, cd / np.maximum(0.0003 + 0.0008 * cs, 1e-6))
    crushed = step(0.0215, 0.009, h.r * h.lobes(((3, 0.18), (5, 0.16), (9, 0.12)))) * (0.45 + 0.55 * h.noise(0.0035, 0.2))
    through = step(1.1, 0.85, h.r / (0.0052 * h.lobes(((3, 0.12), (5, 0.1)))))
    frost = step(0.060, 0.014, h.r) * 0.22 * h.noise(0.01, 0.4)
    alpha = np.maximum.reduce([line * (0.35 + 0.6 * cs), crushed * 0.95, through, frost])
    colour = flat(h, (0.70, 0.745, 0.75)) * (0.75 + 0.4 * h.noise(0.003, 0.2))[..., None]
    colour = mix(colour, flat(h, (0.012, 0.013, 0.014)), through)
    height = -line * 0.0012 * cs - crushed * 0.0030 * h.noise(0.004, 0.2) - through * 0.009
    return h, colour, alpha, height, 0.35 * np.ones_like(h.r), np.zeros_like(h.r), np.maximum.reduce([line, crushed, through])


# ------------------------------------------------------------------------------------------------ B255: damage for the maps' walls
def blast_area(h, radius, wave, seeds=0, ragged=0.55):
    """0 in the middle .. 1 at the rim, for a torn area with a few smaller ones around it."""
    f = h.r / (radius * h.lobes(((2, 0.20), (3, 0.16), (5, 0.10))))
    for _ in range(seeds):
        a, d = h.rng.random() * 6.283, radius * h.rng.uniform(1.15, 1.75)
        f = np.minimum(f, np.hypot(h.X - np.cos(a) * d, h.Y - np.sin(a) * d) / (radius * h.rng.uniform(0.10, 0.32)))
    return h.warp(f * (1 - ragged / 2 + ragged * h.noise(wave, 0.9)), wave * 0.10, wave * 0.2)


def small_hits(h, count, reach, rmin, rmax, line=None):
    """Bullet craters: (depth 0..1, distance as a share of the radius, radius). line = (angle, bend, length) sets them in a row."""
    f, big = np.full_like(h.r, 9.0), np.zeros_like(h.r)
    edge = h.noise(0.03, 0.7)
    for i in range(count):
        if line is None:
            a, d = h.rng.random() * 6.283, reach * np.sqrt(h.rng.random())
            x, y = np.cos(a) * d, np.sin(a) * d
        else:
            u = (i + h.rng.uniform(-0.3, 0.3)) / max(1, count - 1) - 0.5
            x = np.cos(line[0]) * u * line[2] + h.rng.normal(0, 0.022)
            y = np.sin(line[0]) * u * line[2] + line[1] * (u * u - 0.1) + h.rng.normal(0, 0.028)
        r = rmin * (rmax / rmin) ** h.rng.random()
        a = np.arctan2(h.Y - y, h.X - x)
        wob = 1 + 0.16 * np.sin(a * 3 + h.rng.random() * 6.3) + 0.12 * np.sin(a * 5 + h.rng.random() * 6.3)
        d = np.hypot(h.X - x, h.Y - y) / (r * wob * (0.72 + 0.56 * edge))
        big = np.where(d < f, r, big)
        f = np.minimum(f, d)
    return np.clip(1 - f, 0, 1), f, big


def wall_render(seed, metres=2.4):
    """A hit on a rendered house wall: the coat has come off around it, bricks show, some are broken out, cracks run away from it."""
    h = Hit(metres, seed, 1024)
    f = blast_area(h, 0.60, 0.45, 6)
    off = f < 1                                                              # the top coat is gone
    bare = blast_area(h, 0.47, 0.30, 2) + 0.06 < 1                           # and the rough coat under it
    bare &= off
    din, dun = h.inside(off), h.inside(bare)
    bc, bh, face = brickwork(h, 0.22)
    deep = np.clip(1 - h.r / (0.26 * h.lobes(((2, 0.2), (3, 0.2), (5, 0.12)))) * (0.6 + 0.8 * h.noise(0.16, 0.6)), 0, 1)   # bricks knocked out in the middle
    _, k, _ = h.cells(0.05, 1.0, 0.02)
    core = h.cell_mean(deep, k)
    ex, gh = exposed(h, 0.016)
    raw = mix(flat(h, (0.33, 0.145, 0.092)) * (0.45 + 0.95 * h.noise(0.012, 0.4))[..., None], ex, 0.30)
    inner = step(0.06, 0.20, core)
    bc, bh = mix(bc, raw * (1 - 0.55 * step(0.2, 0.9, core))[..., None], inner), bh - inner * (0.016 + 0.052 * core) + inner * np.clip(gh, -0.006, 0.008) * 0.7
    uc = flat(h, (0.35, 0.33, 0.29)) * (0.68 + 0.55 * h.noise(0.02, 0.4))[..., None]
    uh = -0.010 + (h.noise(0.014, 0.4) - 0.5) * 0.005
    d, r_, big = small_hits(h, 11, 1.02, 0.018, 0.045)
    cd, cs = h.cracks_out(8, 0.50, 0.25, 0.60, turn=0.5, fork=0.7)
    line = step(1.0, 0.4, cd / np.maximum(0.0007 + 0.0024 * cs, 1e-6)) * (cs > 0.04) * ~off
    colour, height = mix(uc, bc, bare), np.where(bare, np.minimum(-0.020 + bh, 0), uh)
    colour = colour * (1 - 0.35 * step(0.02, 0.0, din))[..., None]
    hm = step(0.02, 0.14, d)
    colour = np.where((hm * ~off)[..., None] > 0.5, uc * 1.2 * (1 - 0.6 * step(0.5, 0.9, d))[..., None], colour)
    height = np.where(off, height, -hm * (0.006 + 0.016 * d) - line * 0.005)
    colour = mix(colour, flat(h, (0.60, 0.575, 0.52)), step(0.011, 0.002, din) * off * 0.8)          # the broken edge of the coat is clean
    lift = np.exp(-(h.dist(off) / 0.030) ** 2) * ~off * step(0.45, 0.75, h.noise(0.25, 0.8)) * 0.0035
    height += lift
    soot = step(1.05, 0.25, h.q / (0.45 + 0.6 * h.rays())) * (0.35 + 0.65 * h.noise(0.12, 0.6)) * 0.42
    marks = flat(h, (0.085, 0.078, 0.070))
    colour = np.where((off | (hm > 0.5))[..., None], colour * (1 - 0.35 * soot)[..., None], mix(marks, flat(h, (0.03, 0.028, 0.025)), line))
    solid = np.clip(gaussian_filter((off | (hm > 0.4)).astype(np.float32), 0.8) * 1.15, 0, 1)
    alpha = np.maximum.reduce([solid, line * 0.95, soot * 0.8])
    return h, colour, alpha, height, np.full_like(h.r, 0.07), np.zeros_like(h.r), np.maximum.reduce([solid, line, np.clip(lift / 0.0015, 0, 1)])


def wall_break(seed, metres=2.2):
    """A shell hit on cast concrete: one ragged bowl broken off in large flat pieces, a clean lip round it, two or three cut and
    bent bars at the bottom, cracks. (12-26: the fine noise and the ruled steel net before read as flat speckle on the wall.)"""
    h = Hit(metres, seed, 1024)
    lob = h.lobes(((2, 0.16), (3, 0.14), (5, 0.09), (9, 0.04)))
    f = h.r / (0.44 * lob) + (h.noise(0.12, 0.6) - 0.5) * 0.30
    _, k, _ = h.cells(0.17, 0.9, 0.028)                                      # the pieces that came away
    _, fine, _ = h.cells(0.050, 0.9, 0.016)
    hole = 0.45 * h.cell_mean(f, k) + 0.25 * h.cell_mean(f, fine) + 0.30 * f < 1
    din = h.inside(hole)
    bowl = np.clip(1 - f, 0, 1) ** 0.6
    soft = h.noise(0.10, 0.6)                                                # a clean step in places, crumbled in others
    lip = step(0, 0.010 + 0.035 * soft, din)                                 # the wall's skin ends in a step
    depth = lip * 0.018 + step(0.01, 0.19, din) * bowl * 0.062
    for cells_, tilt_, lift_ in ((k, 0.13, 0.006), (fine, 0.05, 0.0015)):     # each piece broke on its own plane
        n = cells_.max() + 1
        tx, ty, tz = h.rng.normal(0, 1, n), h.rng.normal(0, 1, n), h.rng.normal(0, 1, n)
        plane = tx[cells_] * h.X + ty[cells_] * h.Y
        depth += lip * ((plane - h.cell_mean(plane, cells_)) * tilt_ + tz[cells_] * lift_)
    ex, gh = exposed(h, 0.028)
    depth -= np.clip(gh, -0.004, 0.005) * 0.35
    depth = np.maximum(depth, 0.012 * lip + 0.002) * hole
    body = flat(h, (0.40, 0.38, 0.345)) * (0.88 + 0.24 * h.noise(0.09, 0.5))[..., None]
    tone = 0.90 + 0.20 * h.rng.random(k.max() + 1)[k]
    colour = mix(body * tone[..., None], ex * 1.15, 0.20)
    colour = colour * (1 - 0.58 * step(0.10, 0.9, bowl))[..., None]
    colour = mix(colour, flat(h, (0.56, 0.535, 0.49)), step(0.022, 0.004, din) * step(0.45, 0.75, soft) * 0.32)    # fresh edge, only here and there
    steel = np.zeros_like(h.r)
    lean = h.rng.uniform(-0.35, 0.35) + (np.pi / 2 if h.rng.random() < 0.5 else 0)
    bars = [(lean, h.rng.uniform(-0.17, -0.05)), (lean + h.rng.uniform(-0.12, 0.12), h.rng.uniform(0.07, 0.19))]
    if h.rng.random() < 0.6:
        bars.append((lean + np.pi / 2 + h.rng.uniform(-0.3, 0.3), h.rng.uniform(-0.12, 0.12)))
    for n, (th, off) in enumerate(bars):
        u = -h.X * np.sin(th) + h.Y * np.cos(th)
        v = h.X * np.cos(th) + h.Y * np.sin(th)
        bend = h.rng.uniform(-0.07, 0.07)
        line = off + bend * np.exp(-((v - h.rng.uniform(-0.1, 0.1)) / 0.15) ** 2)
        gap = np.abs(v - h.rng.uniform(-0.2, 0.2)) < (h.rng.uniform(0.05, 0.13) if h.rng.random() < 0.55 else 0)    # cut through
        across = u - line
        bow = 0.022 * np.exp(-((v / 0.22) ** 2)) * h.rng.uniform(-0.6, 1.0)
        top = 0.040 + 0.006 * n + bow - np.sqrt(np.clip(0.0095 ** 2 - across ** 2, 0, None)) - 0.0016 * (np.abs(np.sin(v * 330)) > 0.75)
        on = (np.abs(across) < 0.0094) & (top < depth) & ~gap
        steel = np.where(on, 1.0, steel)
        depth = np.where(on, top, depth)
    rust = rust_colour(h, h.noise(0.05, 0.5), h.noise(0.2, 0.6)) * 0.8
    colour = mix(colour, rust, steel)
    run = step(0.6, 0.95, h.noise(0.05, 0.5, stretch=12)) * hole * step(0.1, -0.5, h.Y)
    colour = mix(colour, colour * rgb(0.85, 0.55, 0.36), run * 0.5)
    cd, cs = h.cracks_out(6, 0.42, 0.22, 0.55, turn=0.5, fork=0.6)
    line = step(1.0, 0.4, cd / np.maximum(0.0012 + 0.0044 * cs, 1e-6)) * (cs > 0.04) * ~hole
    d, _, _ = small_hits(h, 3, 0.85, 0.025, 0.045)
    hm = step(0.02, 0.14, d) * ~hole
    height = -depth - line * 0.008 * cs - hm * (0.006 + 0.022 * d)
    soot = step(1.05, 0.35, h.q / (0.45 + 0.6 * h.rays())) * (0.35 + 0.65 * h.noise(0.14, 0.6)) * 0.32
    out = mix(flat(h, (0.075, 0.068, 0.060)), flat(h, (0.022, 0.021, 0.020)), line)
    out = mix(out, ex * 1.1 * (1 - 0.6 * d)[..., None], hm)
    colour = np.where(hole[..., None], colour, out)
    solid = np.clip(gaussian_filter(np.maximum(hole.astype(np.float32), hm), 0.8) * 1.15, 0, 1)
    alpha = np.maximum.reduce([solid, line * 0.96, soot * 0.85])
    return h, colour, alpha, height, 0.06 + 0.12 * steel, steel * 0.35, np.maximum(solid, line)


def wall_brick(seed, metres=2.1):
    """Bricks knocked out of a brick wall, one by one, with the second row of bricks behind them and broken ones at the rim."""
    h = Hit(metres, seed, 1024)
    bw, bh = 0.24, 0.08
    f = blast_area(h, 0.52, 0.45, 5, 0.75)
    wob = [(h.noise(0.09, 0.5) - 0.5) * 0.030 for _ in range(2)]                                        # bricks do not break off in straight lines
    row = np.clip(np.floor((h.y + wob[0]) / bh).astype(int), 0, None)
    col = np.clip(np.floor((h.x + wob[1] + (row % 2) * bw * 0.5) / bw).astype(int), 0, None)
    k = row * (int(metres / bw) + 3) + col
    fb, rnd = h.cell_mean(f, k), h.rng.random(k.max() + 1)[k]
    gone, deeper = fb < 1, fb < 0.46
    broken = ~gone & (fb < 1.45) & (rnd < 0.55)                                                        # only a part of the brick is left
    jag = h.warp(h.noise(0.10, 0.6), 0.01, 0.03)
    broken &= jag > 0.42
    _, kk, _ = h.cells(0.022, 1.0, 0.012)
    broken = h.cell_mean(broken.astype(np.float32), kk) > 0.5
    broken &= ~gone
    c1, h1, _ = brickwork(h, 0.06)
    shift = int(0.06 * h.px)
    c2, h2 = np.roll(c1, (int(0.08 * h.px), shift), (0, 1)), np.roll(h1, (int(0.08 * h.px), shift), (0, 1))
    raw = flat(h, (0.345, 0.150, 0.094)) * (0.40 + 1.0 * h.noise(0.012, 0.4))[..., None]
    mortar = flat(h, (0.36, 0.335, 0.29)) * (0.6 + 0.6 * h.noise(0.015, 0.4))[..., None]
    lumps = step(0.62, 0.80, h.noise(0.09, 1.1))                                                      # mortar that stayed on
    _, rk, _ = h.cells(0.034, 1.0, 0.018)
    rough = h.cell_mean(h.noise(0.06, 0.5), rk)
    colour = c1.copy()
    height = np.zeros_like(h.r)
    colour = np.where(broken[..., None], raw, colour)
    height = np.where(broken, -0.014 - 0.030 * rough, height)
    c2 = mix(c2 * 0.80, mortar * 0.9, lumps * 0.7)
    colour = np.where(gone[..., None], c2, colour)
    height = np.where(gone, -0.060 + h2 * 0.8 + lumps * (0.006 + 0.008 * h.noise(0.04, 0.8)), height)
    colour = np.where(deeper[..., None], raw * 0.42, colour)
    height = np.where(deeper, -0.100 - 0.020 * rough, height)
    any_ = gone | broken
    din = h.inside(any_)
    colour = colour * (1 - 0.35 * step(0.03, 0.0, din) * any_)[..., None]
    dust = step(0.35, 0.75, h.noise(0.12, 0.6)) * gone * 0.35
    colour = mix(colour, mortar, dust)
    cd, cs = h.cracks_out(7, 0.48, 0.25, 0.55, turn=0.9, fork=0.5)
    line = step(1.0, 0.4, cd / np.maximum(0.0010 + 0.0036 * cs, 1e-6)) * (cs > 0.04) * ~any_
    d, _, _ = small_hits(h, 12, 0.98, 0.016, 0.045)
    hm = step(0.02, 0.14, d) * ~any_
    height = np.where(any_, height, -line * 0.008 * cs - hm * (0.004 + 0.018 * d))
    soot = step(1.1, 0.20, h.q / (0.45 + 0.6 * h.rays())) * (0.35 + 0.65 * h.noise(0.14, 0.6)) * 0.62
    out = mix(flat(h, (0.055, 0.050, 0.046)), flat(h, (0.020, 0.019, 0.018)), line)
    out = mix(out, raw * 1.15 * (1 - 0.6 * d)[..., None], hm)
    colour = np.where(any_[..., None], colour * (1 - 0.30 * soot)[..., None], out)
    solid = np.clip(gaussian_filter(np.maximum(any_.astype(np.float32), hm), 0.8) * 1.15, 0, 1)
    alpha = np.maximum.reduce([solid, line * 0.96, soot * 0.85])
    return h, colour, alpha, height, np.full_like(h.r, 0.06), np.zeros_like(h.r), np.maximum(solid, line)


def wall_burst(seed, metres=1.6):
    """A long burst across a wall: a row of craters, some run into each other, chips and dust between them."""
    h = Hit(metres, seed, 1024)
    tilt = h.rng.uniform(-0.45, 0.45)
    d, f, big = small_hits(h, int(h.rng.integers(11, 16)), 0, 0.028, 0.062, (tilt, h.rng.uniform(-0.35, 0.35), 1.28))
    d2, f2, big2 = small_hits(h, 7, 0.62, 0.016, 0.034)
    big = np.where(f2 < f, big2, big)
    f, d = np.minimum(f, f2), np.maximum(d, d2)
    _, k, _ = h.cells(0.014, 1.0, 0.007)
    fc = 0.6 * h.cell_mean(f, k) + 0.4 * f
    hole = fc < 1
    din = h.inside(hole)
    flake = ~hole & (fc < 1.5) & (h.rng.random(k.max() + 1)[k] < 0.22)
    ex, gh = exposed(h, 0.012)
    pit = step(0.62, 0.86, d)
    tilt_ = h.rng.normal(0, 1, k.max() + 1)[k] * h.X + h.rng.normal(0, 1, k.max() + 1)[k] * h.Y
    tilt_ = tilt_ - h.cell_mean(tilt_, k)
    depth = hole * (0.004 * step(0, 0.006, din) + d ** 0.85 * big * 0.36 + pit * 0.006 + step(0, 0.006, din) * (tilt_ * 0.22 - np.clip(gh, -0.004, 0.005) * 0.6))
    depth = np.maximum(depth, 0) + flake * 0.002
    cd, cs = h.cracks_out(6, 0.05, 0.12, 0.40, turn=0.6, fork=0.6)
    line = step(1.0, 0.4, cd / np.maximum(0.0005 + 0.0018 * cs, 1e-6)) * (cs > 0.04) * ~hole
    fresh = ex * 1.34 * (1 - 0.55 * step(0.2, 0.9, d))[..., None] * (1 - 0.85 * pit)[..., None]
    fresh = mix(fresh, flat(h, (0.55, 0.525, 0.48)), step(0.007, 0.0, din) * 0.5 * hole)
    halo = step(3.2, 0.9, f * (0.75 + 0.5 * h.noise(0.04, 0.6))) * (0.4 + 0.6 * h.noise(0.03, 0.5)) * 0.30
    colour = flat(h, (0.42, 0.40, 0.36)) * (0.8 + 0.4 * h.noise(0.02, 0.5))[..., None]
    colour = mix(colour, flat(h, (0.04, 0.037, 0.034)), line)
    colour = mix(colour, ex * 1.3, flake)
    colour = mix(colour, fresh, hole)
    solid = np.clip(gaussian_filter((hole | flake).astype(np.float32), 0.7) * 1.15, 0, 1)
    alpha = np.maximum.reduce([solid, halo, line * 0.95])
    return h, colour, alpha, -depth - line * 0.004, np.full_like(h.r, 0.07), np.zeros_like(h.r), np.maximum(solid, line)


def wall_sheet(seed, metres=1.8):
    """Fragments through sheet steel: torn holes with bent lips, one long tear, the sheet pushed in, rust bleeding down from all of it."""
    h = Hit(metres, seed, 1024)
    dent = np.exp(-(h.r / (0.42 * h.lobes(((2, 0.2), (3, 0.15))))) ** 2)
    height = -0.034 * dent + (h.noise(0.35, 1.3) - 0.5) * 0.010 * step(0.95, 0.4, h.q)
    d, f, big = small_hits(h, int(h.rng.integers(16, 26)), 0.68, 0.008, 0.052)
    through = step(1.06, 0.94, f)
    lip = np.exp(-((f - 1.22) / 0.20) ** 2) * np.clip(big / 0.03, 0.25, 1.3) * (0.35 + 0.85 * h.noise(0.018, 0.5))
    # the tear: a long gap with its edge rolled back
    th = h.rng.uniform(0.9, 2.2)
    u, v = h.X * np.cos(th) + h.Y * np.sin(th), -h.X * np.sin(th) + h.Y * np.cos(th)
    u, v = u - h.rng.uniform(-0.12, 0.12), v - h.rng.uniform(-0.12, 0.12)
    half = h.rng.uniform(0.22, 0.34)
    w = 0.050 * np.clip(1 - (u / half) ** 2, 0, 1) ** 0.8 * (0.5 + 1.0 * h.noise(0.09, 0.6))
    gap = step(0.004, -0.003, np.abs(v + 0.02 * np.sin(u * 9)) - w) * (np.abs(u) < half)
    roll = np.exp(-((np.abs(v + 0.02 * np.sin(u * 9)) - w - 0.012) / 0.011) ** 2) * step(1.05, 0.85, np.abs(u) / half)
    through, lip = np.maximum(through, gap), np.maximum(lip, roll * 1.3)
    height = height + lip * 0.009 - through * 0.045
    body = np.maximum(through, 0)
    dark = h.dist(body > 0.5)
    halo = step(0.060, 0.004, dark * (0.6 + 0.8 * h.noise(0.05, 0.6)))
    # rust runs down from every hole: the field is dragged downward
    src, run = (body > 0.5).astype(np.float32) + 0.6 * step(0.5, 1.0, lip), np.zeros_like(h.r)
    streak = h.noise(0.018, 0.5, stretch=16)
    for s in range(1, 9):
        o = int(s * 0.045 * h.px)
        run = np.maximum(run, np.roll(gaussian_filter(src, 0.004 * h.px), -o, 0) * (1 - s / 9.5) * (streak > 0.12 + 0.08 * s))
    run = gaussian_filter(run, (0.014 * h.px, 0.002 * h.px)) * (0.5 + 0.5 * streak)
    scorch = step(0.95, 0.15, h.q / (0.45 + 0.6 * h.rays())) * (0.4 + 0.6 * h.noise(0.1, 0.6)) * 0.50
    rust = rust_colour(h, h.noise(0.05, 0.5), h.noise(0.2, 0.6)) * (0.8 + 0.45 * h.noise(0.008, 0.3))[..., None]
    colour = mix(flat(h, (0.030, 0.027, 0.025)), rust, np.clip(np.maximum(halo, run * 1.3) * 1.2, 0, 1))
    bright = np.clip(lip - 0.45, 0, 1) * 1.6
    colour = mix(colour, flat(h, (0.44, 0.42, 0.39)) * (0.6 + 0.6 * h.noise(0.006, 0.3))[..., None], np.clip(bright, 0, 1) * (1 - through))
    colour = mix(colour, flat(h, (0.008, 0.008, 0.009)), through)
    alpha = np.maximum.reduce([through, np.clip(lip * 1.4, 0, 1), halo * 0.85, np.clip(run * 1.15, 0, 0.85), scorch])
    metal_ = np.clip(bright, 0, 1) * 0.8 * (1 - through)
    cover = np.maximum.reduce([through, np.clip(lip * 1.6, 0, 1), dent * 0.55])
    return h, colour, alpha, height, 0.10 + 0.35 * np.clip(bright, 0, 1), metal_, cover


# name: maker, seeds of the four hits, height range in mm (below, above the surface)
SETS = {
    "Concrete": (concrete, (2541, 2542, 2543, 2544), 26, 2),
    "Spall": (spall, (2552, 2553, 2554, 2555), 50, 3),
    "Metal": (metal, (2561, 2562, 2563, 2564), 20, 5),
    "Wood": (wood, (2571, 2572, 2573, 2574), 26, 4),
    "Dirt": (dirt, (2581, 2582, 2583, 2584), 28, 20),
    "Glass": (glass, (2591, 2592, 2593, 2594), 12, 2),
    "WallRender": (wall_render, (2601, 2602, 2603, 2604), 90, 5),
    "WallBreak": (wall_break, (2611, 2612, 2613, 2614), 100, 4),
    "WallBrick": (wall_brick, (2641, 2642, 2643, 2644), 122, 4),
    "WallBurst": (wall_burst, (2621, 2622, 2623, 2624), 40, 3),
    "WallSheet": (wall_sheet, (2631, 2632, 2633, 2634), 70, 14),
}


def srgb(a):
    return np.where(a <= 0.0031308, a * 12.92, 1.055 * np.power(np.maximum(a, 1e-6), 1 / 2.4) - 0.055)


def make(name, out):
    maker, seeds, low, high = SETS[name]
    PX = 1024 if name.startswith("Wall") else 512
    n = PX * 2
    bc, nr, mk, ht = np.zeros((n, n, 4), np.uint8), np.zeros((n, n, 3), np.uint8), np.zeros((n, n, 4), np.uint8), np.zeros((n, n), np.uint8)
    looks, b8 = [], lambda a: (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)
    span = [0, 0]
    for i, seed in enumerate(seeds):
        h, colour, alpha, height, smooth, metallic, cover = maker(seed)
        height = height.astype(np.float32)
        span = [min(span[0], height.min()), max(span[1], height.max())]
        height = np.clip(height, -low / 1000, high / 1000)
        alpha, cover = fade_out(h, alpha), fade_out(h, cover)
        height = height * step(1.0, 0.88, h.q)
        ao = np.ones_like(height)
        for r, w in (((0.0025, 0.45), (0.008, 0.55), (0.022, 0.40)) if PX == 512 else ((0.005, 0.40), (0.018, 0.50), (0.060, 0.40))):
            ao -= w * np.clip((gaussian_filter(height, r * h.px) - height) / (r * 0.42), 0, 1)
        ao = np.clip(ao, 0.06, 1)
        k = h.px * 0.5
        dx, dy = (np.roll(height, 1, 1) - np.roll(height, -1, 1)) * k, (np.roll(height, 1, 0) - np.roll(height, -1, 0)) * k
        nv = np.stack([dx, dy, np.ones_like(dx)], -1)
        nv /= np.linalg.norm(nv, axis=-1, keepdims=True)
        colour = np.clip(colour * (0.40 + 0.60 * ao)[..., None], 0.006, 0.9)
        oy, ox = (i // 2) * PX, (i % 2) * PX                                  # y up: hit 0 is at uv (0, 0)
        bc[oy:oy + PX, ox:ox + PX] = np.dstack([b8(srgb(colour)) // 2 * 2, b8(alpha)])
        nr[oy:oy + PX, ox:ox + PX] = b8(nv * 0.5 + 0.5)
        mk[oy:oy + PX, ox:ox + PX] = np.dstack([b8(metallic * np.ones_like(ao)), b8(ao), b8(cover), b8(smooth * np.ones_like(ao))]) // 4 * 4
        ht[oy:oy + PX, ox:ox + PX] = b8((height + low / 1000) / ((low + high) / 1000))
        if i < 2:                                                             # a look at it on a plain wall in side light
            wall = {"Metal": (0.17, 0.21, 0.19), "Wood": (0.20, 0.125, 0.07), "Dirt": (0.17, 0.14, 0.10), "Glass": (0.10, 0.12, 0.13), "WallRender": (0.50, 0.47, 0.41), "WallSheet": (0.15, 0.15, 0.14), "WallBrick": (0.25, 0.12, 0.08)}.get(name, (0.29, 0.28, 0.26))
            c = flat(h, wall) * (0.9 + 0.2 * h.noise(0.05, 0.6))[..., None]
            c = mix(c, colour, alpha)
            m = nv * np.array([1, 1, 1]) * cover[..., None] + np.array([0, 0, 1]) * (1 - cover[..., None])
            m /= np.linalg.norm(m, axis=-1, keepdims=True)
            sun = np.array([-0.50, 0.62, 0.60]) / np.linalg.norm([-0.50, 0.62, 0.60])
            shade = np.ones_like(ao)
            for s in range(1, 40):                                            # its own shadow
                o = s * 1.0
                jj, ii = np.mgrid[0:PX, 0:PX]
                j2, i2 = np.clip(jj + (o * sun[1] / 0.8).round().astype(int), 0, PX - 1), np.clip(ii + int(round(o * sun[0] / 0.8)), 0, PX - 1)
                shade = np.minimum(shade, 1 - np.clip((height[j2, i2] - height - o / 0.8 / h.px * sun[2]) / 0.0012, 0, 1))
            lit = (np.clip(m @ sun, 0, 1) * shade)[..., None] * rgb(1.0, 0.95, 0.86) * 1.5 + (ao * cover + 1 - cover)[..., None] * rgb(0.62, 0.70, 0.82) * 0.5
            looks.append(b8(srgb(np.clip(c * lit, 0, 1)))[::-1])
    os.makedirs(out, exist_ok=True)
    nr[..., 2] = 255
    Image.fromarray(bc[::-1]).save(f"{out}/T_LR2_Hole_{name}_BC.png", optimize=True)
    Image.fromarray(nr[::-1]).save(f"{out}/T_LR2_Hole_{name}_N.png", optimize=True)
    Image.fromarray(mk[::-1]).resize((n // 2, n // 2), Image.BOX).save(f"{out}/T_LR2_Hole_{name}_Mask.png", optimize=True)
    if PX == 1024:                                                            # large files: fewer levels, the height at half size
        bc[..., :3], nr[..., :2] = bc[..., :3] // 4 * 4, nr[..., :2] // 5 * 5
        Image.fromarray(bc[::-1]).save(f"{out}/T_LR2_Hole_{name}_BC.png", optimize=True)
        Image.fromarray(nr[::-1]).save(f"{out}/T_LR2_Hole_{name}_N.png", optimize=True)
        ht = np.asarray(Image.fromarray(ht).resize((n // 2, n // 2), Image.BOX))
    Image.fromarray(ht[::-1]).save(f"{out}/T_LR2_Hole_{name}_H.png", optimize=True)
    size = sum(os.path.getsize(f"{out}/T_LR2_Hole_{name}_{s}.png") for s in ("BC", "N", "Mask", "H")) / 1e6
    print(f"{name}: {h.T} m, heights {span[0] * 1000:.1f} to {span[1] * 1000:.1f} mm (kept {-low} to {high}), {size:.1f} MB")
    return np.hstack(looks)


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=OUT)
    ap.add_argument("--only", default=",".join(SETS))
    ap.add_argument("--preview")
    args = ap.parse_args()
    pics = [make(name, args.out) for name in args.only.split(",")]
    if args.preview:
        rows = [np.hstack(pics[i:i + 2]) for i in range(0, len(pics) - 1, 2)] if len(pics) > 1 else pics
        Image.fromarray(np.vstack(rows)).save(args.preview, quality=92)
