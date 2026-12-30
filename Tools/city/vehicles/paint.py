"""What months in a street under fire do to a vehicle, painted in metres onto flat views of it (left, right, top, nose, tail): gaps between panels, dust, rain runs,
chips, scrapes, dents, bullet holes, rust, burnt zones. Photographs under it: Poly Haven rust_coarse_01, rusty_metal_04, rusty_metal_02, green_metal_rust (CC0)."""
import os
import cv2, numpy as np

DL = os.environ.get('LR2_CITY_DL', 'H:/Unity Projects/GitHub Repos/LeadRush 2/_Local/city_dl')
_ph = {}
def photo(name, kind='diff'):
    if (name, kind) not in _ph:
        for d in ('c_ph_', 'b_ph_', 'r2c_tex/'):
            f = f'{DL}/{d}{name}/{name}_{kind}.jpg'
            if os.path.exists(f): _ph[(name, kind)] = cv2.imread(f)[..., ::-1].astype(np.float32); break
        else: raise SystemExit('no picture ' + name)
    return _ph[(name, kind)]


def ramp(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def mix(a, b, k): return a + (np.asarray(b, np.float32) - a) * k[..., None]


class Rnd:
    def __init__(s, seed): s.r = np.random.default_rng(seed)
    def __call__(s, a, b): return s.r.uniform(a, b)
    def chance(s, p): return s.r.random() < p


def noise(h, w, cell, seed):
    """Smooth noise 0..1, one cell = `cell` pixels."""
    r = np.random.default_rng(seed).random((int(h / cell) + 4, int(w / cell) + 4)).astype(np.float32)
    y, x = np.mgrid[0:h, 0:w].astype(np.float32); return cv2.remap(r, x / cell + 1, y / cell + 1, cv2.INTER_CUBIC, borderMode=cv2.BORDER_REFLECT)
def fbm(h, w, cell, seed, octaves=5, gain=0.5):
    s = np.zeros((h, w), np.float32); k, t = 1.0, 0
    for o in range(octaves):
        if cell < 1.5: break
        s += k * noise(h, w, cell, seed + 37 * o); t += k; k *= gain; cell /= 2
    return np.clip(s / t, 0, 1)
def tile(name, h, w, px_m, metres, seed, kind='diff'):
    im = photo(name, kind); n = im.shape[0]; r = np.random.default_rng(seed); y, x = np.mgrid[0:h, 0:w].astype(np.float32); s = n / (px_m * metres)
    return cv2.remap(im, (x * s + r.random() * n) % n, (y * s + r.random() * n) % n, cv2.INTER_LINEAR if s < 1.2 else cv2.INTER_LINEAR, borderMode=cv2.BORDER_WRAP)


class View:
    """One flat view: u to the right, v up, metres; row 0 is the top. lines: gaps between panels; open: outlines of what is cut out; sills: edges water runs from."""
    def __init__(s, u0, u1, v0, v1, px, seed):
        s.u0, s.v1, s.px = u0, v1, px; s.w, s.h = int(round((u1 - u0) * px)), int(round((v1 - v0) * px)); s.seed = seed; s.R = Rnd(seed)
        r, c = np.mgrid[0:s.h, 0:s.w].astype(np.float32); s.U, s.V = u0 + (c + 0.5) / px, v1 - (r + 0.5) / px
        s.gaps, s.open, s.sills, s.strips, s.words, s.bolts = [], [], [], [], [], []; s.fire = []; s.many_shots = 0; s.dents = []; s.scrapes = 0; s.top = False; s.keep = None; s.rust_low = 0.32; s.shots = []

    def pts(s, q, k=16): q = np.asarray(q, float); return np.round(np.stack([(q[:, 0] - s.u0) * s.px, (s.v1 - q[:, 1]) * s.px], 1) * k).astype(np.int32)
    def line(s, polys, wide=1, closed=False):
        m = np.zeros((s.h, s.w), np.uint8)
        for q in polys: cv2.polylines(m, [s.pts(q)], closed, 255, wide, cv2.LINE_AA, 4)
        return m
    def dist(s, polys, closed=False):
        """Metres to the nearest of these lines."""
        if not polys: return np.full((s.h, s.w), 9, np.float32)
        m = np.full((s.h * 2, s.w * 2), 255, np.uint8)
        for q in polys: cv2.polylines(m, [s.pts(q, 32)], closed, 0, 1, cv2.LINE_8, 4)
        return cv2.resize(cv2.distanceTransform(m, cv2.DIST_L2, 5), (s.w, s.h), interpolation=cv2.INTER_AREA) / (2 * s.px)
    def text(s, layer, words, u, v, high, font, turn=0):
        from PIL import Image, ImageDraw, ImageFont
        f = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'Assets', 'LR2', 'UI', 'Fonts', font + '.ttf'); f = f if os.path.exists(f) else f'H:/Unity Projects/GitHub Repos/LeadRush 2/Assets/LR2/UI/Fonts/{font}.ttf'
        flip = getattr(s, 'flip', False)        # the left side and the tail are seen from the other side: right is where the numbers fall
        if flip: layer = layer[:, ::-1].copy(); u = 2 * s.u0 + s.w / s.px - u
        f = ImageFont.truetype(f, int(high * s.px * 1.35)); im = Image.fromarray(layer); d = ImageDraw.Draw(im); b = d.textbbox((0, 0), words, font=f)
        d.text(((u - s.u0) * s.px - (b[0] + b[2]) / 2, (s.v1 - v) * s.px - (b[1] + b[3]) / 2), words, font=f, fill=255); r = np.asarray(im).copy(); return r[:, ::-1].copy() if flip else r


def down(src, keep):
    """What runs down from src (rows go down), losing itself."""
    o = src.copy()
    for i in range(1, len(o)): o[i] = np.maximum(o[i - 1] * keep, o[i])
    return o


class Layers:
    def __init__(s, h, w): s.c = np.zeros((h, w, 3), np.float32); s.rough = np.full((h, w), 0.5, np.float32); s.metal = np.zeros((h, w), np.float32); s.h = np.zeros((h, w), np.float32); s.ao = np.ones((h, w), np.float32)
    def put(s, col, k, rough=None, metal=None):
        s.c = mix(s.c, col, k)
        if rough is not None: s.rough += (rough - s.rough) * k
        if metal is not None: s.metal += (metal - s.metal) * k


def splash(v, many, sd):
    """Drops of mud: many small, few large, thick below and round the wheels, drawn out by the way they flew."""
    r = np.random.default_rng(sd); o = np.zeros((v.h, v.w), np.uint8); wheels = getattr(v, 'wheels', ()); u1 = v.u0 + v.w / v.px
    for _ in range(many):
        if len(wheels) and r.random() < 0.6: x = wheels[r.integers(len(wheels))] + r.normal(-0.12, 0.30); y = 0.2 + abs(r.normal(0, 0.20)); a = r.normal(1.2, 0.5)
        else: x = r.uniform(v.u0, u1); y = 0.17 + r.exponential(0.16); a = r.uniform(0, 3.14)
        q = min(0.007, 0.0007 + 0.0011 * r.pareto(2.0)); c = v.pts([[x, y]])[0]; cv2.ellipse(o, (int(c[0]), int(c[1])), (max(8, int(q * v.px * 16 * r.uniform(1, 2.2))), max(8, int(q * v.px * 16))), np.degrees(a), 0, 360, int(r.uniform(110, 255)), -1, cv2.LINE_AA, 4)
    return o.astype(np.float32) / 255


def rust_photo(v, sd):
    a = tile('rust_coarse_01', v.h, v.w, v.px, 0.9, sd); b = tile('rusty_metal_04', v.h, v.w, v.px, 1.3, sd + 1); k = ramp(0.35, 0.65, fbm(v.h, v.w, 0.35 * v.px, sd + 2)); r = a * (1 - k[..., None]) * 0.92 + b * k[..., None] * 0.80
    g = r.mean(-1, keepdims=True); return (r * 0.80 + g * 0.20) * np.array([1.10, 1.0, 0.86], np.float32)


def worn(v, colour, state='war', gloss=0.24):
    """Painted metal. v carries the lines; returns Layers."""
    H, W, px, sd, R = v.h, v.w, v.px, v.seed, v.R; L = Layers(H, W); m = lambda metres: metres * px
    big, mid, fine, tiny = fbm(H, W, m(0.9), sd), fbm(H, W, m(0.22), sd + 1), fbm(H, W, m(0.05), sd + 2), np.random.default_rng(sd).random((H, W)).astype(np.float32)
    colour = np.asarray(colour, np.float32); L.c[:] = colour; L.rough[:] = gloss + 0.06 * (fine - 0.5)
    # sun and age: paler, chalky, more so on top
    age = np.clip(0.15 + 0.5 * big + (0.25 if v.top else 0), 0, 1); L.c = mix(L.c, colour * 0.72 + 0.28 * np.array([205, 196, 176]), age * 0.55); L.c *= (0.94 + 0.12 * mid)[..., None]; L.rough += age * 0.13
    gap, op, sill = v.dist(v.gaps), v.dist(v.open, True), v.dist(v.sills); edge = np.minimum(gap, op)
    # words and stripes, under the dirt
    for mask, col, wear in v.words: L.put(col, mask.astype(np.float32) / 255 * (0.55 + 0.45 * ramp(0.62 - wear, 0.40, fine * 0.5 + mid * 0.5)), 0.34)
    # dents: broad shallow ones, sharp in the middle of a hit
    dent = np.zeros((H, W), np.float32); scuff = np.zeros((H, W), np.float32)
    for u, w, r, deep in v.dents:
        a = R(0, 3.14); e = R(0.45, 1.0); du, dv = v.U - u, v.V - w; x, y = du * np.cos(a) + dv * np.sin(a), (-du * np.sin(a) + dv * np.cos(a)) / e; d = np.hypot(x, y) / r * (1 + 0.5 * (mid - 0.5)); s = np.clip(1 - d, 0, 1); dent -= deep * s * s * (3 - 2 * s) ; dent += deep * 0.16 * np.exp(-((d - 1.05) / 0.16) ** 2)
        c = np.abs(y + 0.15 * r * np.sin(x / r * 2 + a)) / r; dent -= deep * 0.35 * np.exp(-(c / 0.07) ** 2) * np.clip(1.1 - np.abs(x) / r, 0, 1); scuff = np.maximum(scuff, ramp(0.9, 0.2, d) * ramp(0.45, 0.62, fine * 0.6 + noise(H, W, m(0.012), sd + 9) * 0.4))
    L.h += dent + (fbm(H, W, m(0.35), sd + 5, 2) - 0.5) * 0.0022
    # scrapes: bundles of lines along the body
    sc = np.zeros((H, W), np.uint8); deep = np.zeros((H, W), np.uint8)
    for _ in range(v.scrapes):
        u, w, l, a = R(v.u0, v.u0 + W / px), R(v.v1 - H / px, v.v1), R(0.15, 1.1), R(-0.09, 0.09)
        for _ in range(int(R(4, 26))):
            o = R(-0.035, 0.035); x0 = u + R(0, 0.35) * l; x1 = x0 + l * R(0.2, 0.9); q = np.array([[x0, w + o], [x1, w + o + a * (x1 - x0)]]); cv2.polylines(sc, [v.pts(q)], False, int(R(90, 255)), 1, cv2.LINE_AA, 4)
            if R.chance(0.22): cv2.polylines(deep, [v.pts(q)], False, int(R(120, 255)), 1 if R.chance(0.7) else 2, cv2.LINE_AA, 4)
    for _ in range(int(W * H / px / px * 26)):       # single fine ones everywhere
        u, w, a, l = R(v.u0, v.u0 + W / px), R(v.v1 - H / px, v.v1), R(0, 6.28) if R.chance(0.4) else R(-0.3, 0.3), R(0.02, 0.22); cv2.polylines(sc, [v.pts([[u, w], [u + l * np.cos(a), w + l * np.sin(a)]])], False, int(R(30, 130)), 1, cv2.LINE_AA, 4)
    sc, deep = sc.astype(np.float32) / 255, deep.astype(np.float32) / 255
    L.put(colour * 0.45 + 95, sc * 0.55, 0.5); L.put((128, 124, 116), np.maximum(deep, scuff * 0.75), 0.55, 0.1); L.h -= deep * 0.0006
    # chips and what the rust makes of them: most at edges, low down and round the wheels
    low = ramp(v.rust_low + 0.16, v.rust_low - 0.08, v.V + 0.10 * (mid - 0.5)) if not v.top else np.zeros((H, W), np.float32)
    patchy = ramp(0.45, 0.72, fbm(H, W, m(0.3), sd + 13)); near = np.exp(-np.maximum(edge, 0) / 0.016) * (0.10 + 0.62 * patchy) + np.exp(-op / 0.04) * 0.42 * patchy + low * (0.35 + 0.5 * patchy) + (0.08 if v.top else 0) + 0.16 * patchy
    n = fine * 0.42 + noise(H, W, m(0.013), sd + 11) * 0.33 + mid * 0.25; t = n + near * 0.34 + (big - 0.5) * 0.12; chip = ramp(0.735, 0.75, t); bare = ramp(0.775, 0.80, t); blist = ramp(0.69, 0.735, t) * (1 - chip)
    rp = rust_photo(v, sd + 20); L.put((150, 143, 130), chip * 0.9, 0.6); L.put(rp * 0.95, bare, 0.88, 0.0); L.h += blist * 0.0007 - chip * 0.0005 + bare * (fine - 0.5) * 0.0012
    # bullet holes: hole, bright dish, paint burst off, a dent, rust below
    hole, dish, burst, drips = (np.zeros((H, W), np.uint8) for _ in range(4)); dn = np.zeros((H, W), np.float32)
    for u, w in v.shots:
        r = R(0.0045, 0.0062); a = R(0, 6.28); c = v.pts([[u, w]])[0]; big_ = R.chance(0.12)
        if big_: r *= R(1.6, 2.4)
        cv2.ellipse(hole, tuple(int(x) for x in c), (int(r * px * 16 * R(0.95, 1.5)), int(r * px * 16)), np.degrees(a), 0, 360, 255, -1, cv2.LINE_AA, 4)
        cv2.circle(dish, tuple(int(x) for x in c), int(r * 1.75 * px * 16), int(R(170, 255)), -1, cv2.LINE_AA, 4); k = 11; q = np.array([[u + np.cos(g) * r * R(1.9, 3.9), w + np.sin(g) * r * R(1.9, 3.9)] for g in np.arange(k) * 6.283 / k]); cv2.fillPoly(burst, [v.pts(q)], 255, cv2.LINE_AA, 4)
        d2 = ((v.U - u) ** 2 + (v.V - w) ** 2); s = slice(max(0, int((v.v1 - w - 0.12) * px)), max(1, int((v.v1 - w + 0.12) * px))); s2 = slice(max(0, int((u - v.u0 - 0.12) * px)), max(1, int((u - v.u0 + 0.12) * px))); dn[s, s2] -= 0.004 * np.exp(-d2[s, s2] / 0.022 ** 2)
        if R.chance(0.6): cv2.circle(drips, tuple(int(x) for x in c), int(r * px * 16), int(R(110, 255)), -1, cv2.LINE_AA, 4)
    hole, dish, burst, drips = [x.astype(np.float32) / 255 for x in (hole, dish, burst, drips)]
    L.put((134, 130, 122), burst * 0.92, 0.55, 0.0); L.put((168, 166, 160), dish, 0.36, 0.95); L.h += dn - burst * 0.0004
    # rust water and rain: they run from holes, chips, gaps and sills
    if not v.top:
        thread = noise(1, W, m(0.007), sd + 31); thread = np.repeat(thread, H, 0); wob = cv2.remap(thread, *(lambda y, x: (x + 3.0 * (noise(H, W, m(0.12), sd + 32) - 0.5) * 2, y))(*np.mgrid[0:H, 0:W].astype(np.float32)), cv2.INTER_LINEAR)
        rr = down(np.maximum(drips, bare * 0.8) * 1.0, 1 - 1 / m(0.10)); L.put((104, 62, 34), np.clip(cv2.GaussianBlur(rr, (3, 3), 0) * 0.62 * (0.5 + wob), 0, 0.75), 0.62)
        src = np.maximum(np.exp(-sill / 0.004), 0.5 * np.exp(-gap / 0.003)) * ramp(0.52, 0.80, wob); run = down(src * (0.25 + 0.9 * ramp(0.35, 0.7, big)), 1 - 1 / m(0.20)); L.put((74, 66, 55), run * 0.5, 0.5)
        wash = down(np.exp(-sill / 0.004) * ramp(0.50, 0.25, wob), 1 - 1 / m(0.35))
    else: wash = np.zeros((H, W), np.float32)
    # dust: thick on top and low, spotted by drops, washed where water runs
    drop = ramp(0.60, 0.72, noise(H, W, m(0.009), sd + 41) * 0.6 + noise(H, W, m(0.02), sd + 42) * 0.4)
    if v.top: dust = 0.30 + 0.42 * ramp(0.3, 0.75, big * 0.5 + mid * 0.5); dust = dust * (0.72 + 0.35 * drop) + 0.35 * np.exp(-edge / 0.02)
    else: dust = 0.14 + 0.30 * ramp(0.35, 0.75, big * 0.5 + mid * 0.5) + 0.62 * ramp(0.72, 0.18, v.V + 0.25 * (mid - 0.5)) + 0.22 * np.exp(-gap / 0.012) + 0.25 * np.exp(-op / 0.03)
    dust = np.clip(dust * (1 - 0.65 * wash) * (0.8 + 0.4 * fine), 0, 0.86); L.put(np.array([116, 105, 89]) * (0.9 + 0.2 * fine[..., None]), dust * 0.78); L.rough += (0.80 - L.rough) * np.clip(dust * 1.25, 0, 0.95); L.metal *= 1 - dust * 0.7
    if not v.top:       # mud thrown up by the wheels
        sp = splash(v, int(9000 * W * H / px / px / 6), sd + 51); L.put((82, 71, 57), sp * 0.8, 0.9); L.h += sp * 0.0005; film = ramp(0.55, 0.16, v.V + 0.22 * (mid - 0.5) + 0.12 * (fine - 0.5)); L.put(np.array([92, 82, 68]) * (0.85 + 0.3 * fine[..., None]), film * 0.72, 0.88)
    # fire: the paint browns, blisters, turns to soot, then to bare rusting steel with ash
    burn = np.zeros((H, W), np.float32)
    for u, w, r in v.fire: burn = np.maximum(burn, 1.25 - np.hypot(v.U - u, (v.V - w) * (1.0 if v.top else 0.85)) / r)
    if v.fire:
        q = burn + (big - 0.5) * 1.0 + (mid - 0.5) * 0.9 + (fine - 0.5) * 0.35; brown, black, steel = ramp(0.10, 0.36, q), ramp(0.30, 0.48, q), ramp(0.62, 0.72, q)
        L.put(np.array([92, 62, 30]), brown * 0.72, 0.6); bl = ramp(0.45, 0.65, noise(H, W, m(0.016), sd + 61)) * brown * (1 - steel); L.h += bl * 0.0014; L.put((26, 23, 21), black * (0.72 + 0.28 * mid), 0.88, 0.0)
        L.put(rp * np.array([1.06, 0.96, 0.9]), steel * (0.7 + 0.3 * ramp(0.3, 0.6, fine)), 0.86, 0.0); L.put((150, 142, 132), steel * ramp(0.60, 0.80, mid * 0.6 + noise(H, W, m(0.03), sd + 62) * 0.4) * 0.8, 0.95); L.h += steel * (fine - 0.5) * 0.0018
    finish(v, L, gap, op, hole); return L


def finish(v, L, gap, op, hole):
    px = v.px
    for q, w, col, ro in v.strips: d = v.dist([q]); k = ramp(w / 2 + 0.6 / px, w / 2 - 0.6 / px, d); L.put(col, k * 0.93, ro, 0.0); L.h += k * 0.004 * ramp(w / 2, w / 2 - 0.006, d)
    # the gap: 4 mm, dark, with rolled edges
    g = ramp(0.0034, 0.0014, gap); L.h -= 0.0045 * np.exp(-(gap / 0.0036) ** 2); L.put((9, 8, 8), g * 0.96, 0.9, 0.0); L.ao *= 1 - 0.55 * np.exp(-gap / 0.006)
    L.ao *= 1 - 0.35 * np.exp(-op / 0.012); L.put((8, 7, 7), hole, 0.95, 0.0); L.ao *= 1 - 0.8 * hole
    for u, w in v.bolts: d = np.hypot(v.U - u, v.V - w); L.h += 0.002 * ramp(0.008, 0.005, d); L.ao *= 1 - 0.5 * np.exp(-((d - 0.009) / 0.003) ** 2)


def burnt(v, paint=(150, 120, 60)):
    """Out of a fire: steel the colour of clay, soot, ash, here and there a crust of what was paint."""
    H, W, px, sd = v.h, v.w, v.px, v.seed; L = Layers(H, W); m = lambda x: x * px; big, mid, fine = fbm(H, W, m(0.8), sd), fbm(H, W, m(0.18), sd + 1), fbm(H, W, m(0.04), sd + 2)
    rp = rust_photo(v, sd + 3); gap, op, sill = v.dist(v.gaps), v.dist(v.open, True), v.dist(v.sills)
    L.c = rp * np.array([1.05, 0.98, 0.92], np.float32) * (0.70 + 0.55 * mid[..., None]); L.rough[:] = 0.86
    pale = ramp(0.52, 0.72, big * 0.4 + fbm(H, W, m(0.13), sd + 4) * 0.6); L.put(np.array([164, 118, 84]) * (0.8 + 0.4 * fine[..., None]), pale * 0.55)
    dark = ramp(0.50, 0.66, fbm(H, W, m(0.5), sd + 5) * 0.65 + fine * 0.35 + (0.10 * ramp(0.7, 0.2, v.V) if not v.top else 0)); L.put((36, 31, 28), dark * 0.85, 0.9)
    ash = ramp(0.55, 0.78, fbm(H, W, m(0.3), sd + 6, 6, 0.65) + (0.06 if v.top else 0)); L.put(np.array([158, 150, 140]) * (0.85 + 0.3 * fine[..., None]), ash * 0.62 * (1 - dark * 0.5), 0.95)
    # what is left of the paint: broad patches, eaten away into ever finer crumbs at their borders (an even, single size of spots looks like camouflage)
    crumb = fbm(H, W, m(0.09), sd + 8, 7, 0.68); grain = rp.mean(-1) / 255; grain = (grain - cv2.GaussianBlur(grain, (0, 0), m(0.02))) * 1.6
    t = fbm(H, W, m(0.45), sd + 7) * 0.62 + crumb * 0.38 + grain * 0.5 + (0.08 * ramp(0.6, 0.2, v.V) if not v.top else -0.04); crust = ramp(0.585, 0.605, t); rim = ramp(0.565, 0.59, t) * (1 - crust)
    L.put(np.asarray(paint, float) * (0.34 + 0.42 * mid + 0.22 * fine)[..., None], crust * (0.55 + 0.35 * fine), 0.8); L.put((54, 34, 24), rim * 0.55); L.h += crust * 0.0009
    flake = ramp(0.56, 0.60, fbm(H, W, m(0.07), sd + 9, 7, 0.66) * 0.75 + mid * 0.25 + grain * 0.4); L.h += flake * 0.0006 + (fine - 0.5) * 0.0022 + (fbm(H, W, m(0.28), sd + 10, 3) - 0.5) * 0.012; L.put(rp * 0.55, flake * 0.45)
    if not v.top: L.put((88, 44, 22), down(np.exp(-sill / 0.004) * ramp(0.5, 0.8, np.repeat(noise(1, W, m(0.008), sd + 11), H, 0)), 1 - 1 / m(0.3)) * 0.6)
    hole = np.zeros((H, W), np.uint8)
    for u, w in v.shots: c = v.pts([[u, w]])[0]; cv2.ellipse(hole, tuple(int(x) for x in c), (int(0.0062 * px * 16), int(0.0052 * px * 16)), 0, 0, 360, 255, -1, cv2.LINE_AA, 4)
    keep = v.strips; v.strips = []; finish(v, L, gap, op, hole.astype(np.float32) / 255); v.strips = keep; return L


class Atlas:
    def __init__(s, w, h, px): s.w, s.h, s.px = w, h, px; s.L = Layers(h, w); s.L.c[:] = 40; s.at = {}
    def put(s, name, x, y, v, L):
        assert x + v.w <= s.w and y + v.h <= s.h, (name, x + v.w, y + v.h)
        for a in ('c', 'rough', 'metal', 'h', 'ao'): getattr(s.L, a)[y:y + v.h, x:x + v.w] = getattr(L, a)
        s.at[name] = (x, y, v)
    def uv(s, name, u, w): x, y, v = s.at[name]; return np.stack([(x + np.clip((u - v.u0) * v.px, 0.7, v.w - 0.7)) / s.w, 1 - (y + np.clip((v.v1 - w) * v.px, 0.7, v.h - 0.7)) / s.h], 1)
    def save(s, path, small=True, fine=True):
        L = s.L; h = L.h * s.px; g = lambda a, ax: (np.roll(a, -1, ax) - np.roll(a, 1, ax)) / 2; n = np.stack([-g(h, 1), g(h, 0), np.ones_like(h)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
        w = lambda f, a, q: cv2.imwrite(f, np.clip(a, 0, 255).astype(np.uint8)[..., ::-1], [cv2.IMWRITE_JPEG_QUALITY, q]); w(path + '_diff.jpg', L.c, 90); nn = (n * 0.5 + 0.5) * 255; w(path + '_nor.jpg', nn if fine else cv2.resize(nn, (s.w // 2, s.h // 2), interpolation=cv2.INTER_AREA), 90)
        arm = np.stack([L.ao, L.rough, L.metal], -1) * 255; w(path + '_arm.jpg', cv2.resize(arm, (s.w // 2, s.h // 2), interpolation=cv2.INTER_AREA) if small else arm, 88); return np.clip(L.c, 0, 255).astype(np.uint8)
