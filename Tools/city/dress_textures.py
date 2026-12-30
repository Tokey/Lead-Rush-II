"""B426 lane C: the pictures of the war dressing (vehicle paint, burnt metal, sandbags, signs, screens, road paint, stencils).

  py -3 Tools/city/dress_textures.py <folder with the c_ph_* downloads> <output folder> [cs file]

Photographs: Poly Haven rust_coarse_01, rusty_metal_04, hessian_230, concrete_debris, rubble (CC0, polyhaven.com/license). All else is drawn here
from numbers and the game's own fonts (SIL Open Font Licence). Names of streets, lines, offices and slogans are invented. Writes <name>_diff.jpg,
_nor.jpg (OpenGL), _arm.jpg (occlusion, roughness, metal), the sheets c_signs, c_screens, c_marks, and the places on the sheets as C#.
"""
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
FONTS = os.path.join(HERE, "..", "..", "Assets", "LR2", "UI", "Fonts")
if not os.path.isdir(FONTS):
    FONTS = "H:/Unity Projects/GitHub Repos/LeadRush 2/Assets/LR2/UI/Fonts"
SRC, OUT = sys.argv[1], sys.argv[2]
N = 1024


def font(size, kind="BarlowCondensed-SemiBold"):
    return ImageFont.truetype(os.path.join(FONTS, kind + ".ttf"), size)


def noise(n, cells, seed):
    """Smooth noise 0..1 that repeats."""
    r = np.random.default_rng(seed).random((cells, cells))
    x = np.arange(n) * cells / n
    i = x.astype(int); f = x - i; f = f * f * (3 - 2 * f); j = (i + 1) % cells
    a = r[i][:, i] * (1 - f) + r[i][:, j] * f
    b = r[j][:, i] * (1 - f) + r[j][:, j] * f
    return a * (1 - f[:, None]) + b * f[:, None]


def fbm(n, cells, seed, octaves=5, gain=0.5):
    s = np.zeros((n, n)); w = 1.0; t = 0
    for o in range(octaves):
        if cells << o > n: break
        s += w * noise(n, cells << o, seed + 31 * o); t += w; w *= gain
    return s / t


def ramp(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def mix(a, b, k):
    return a * (1 - k[..., None]) + np.asarray(b, float) * k[..., None]


def photo(name, kind):
    return np.asarray(Image.open(os.path.join(SRC, "c_ph_" + name, f"{name}_{kind}.jpg")).convert("RGB").resize((N, N)), float)


def normal_of(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength
    dy = (np.roll(h, 1, 0) - np.roll(h, -1, 0)) * strength      # rows run down, OpenGL green runs up
    n = np.stack([-dx, -dy, np.ones_like(h)], -1)
    return n / np.linalg.norm(n, axis=-1, keepdims=True)


def save(name, col, nor, occ, rough, metal):
    f = lambda a: np.clip(a, 0, 255).astype(np.uint8)
    Image.fromarray(f(col)).save(os.path.join(OUT, name + "_diff.jpg"), quality=91)
    Image.fromarray(f((nor * 0.5 + 0.5) * 255)).save(os.path.join(OUT, name + "_nor.jpg"), quality=92)
    Image.fromarray(f(np.stack([occ, rough, metal], -1) * 255)).save(os.path.join(OUT, name + "_arm.jpg"), quality=91)


def scratches(seed, many, long=(20, 160), width=1):
    """Thin lines, 0..1, repeating at the edges."""
    r = np.random.default_rng(seed)
    im = Image.new("L", (N * 2, N * 2), 0); d = ImageDraw.Draw(im)
    for _ in range(many):
        x, y = r.integers(0, N, 2); a = r.normal(0, 0.35) if r.random() < 0.7 else r.random() * 3.14
        l = r.uniform(*long); v = int(r.uniform(90, 255))
        for ox in (0, N):
            for oy in (0, N):
                d.line([(x + ox, y + oy), (x + ox + np.cos(a) * l, y + oy + np.sin(a) * l)], fill=v, width=width)
    a = np.asarray(im, float) / 255
    return np.maximum(np.maximum(a[:N, :N], a[N:, N:]), np.maximum(a[:N, N:], a[N:, :N]))


def paint(name, colour, seed):
    """Car paint after months in the street: a film of grey dust and soot, stone chips down to primer and rust, long scrapes."""
    big, mid, fine = fbm(N, 3, seed), fbm(N, 9, seed + 1), fbm(N, 40, seed + 2)
    col = np.ones((N, N, 3)) * np.asarray(colour, float)
    col *= (0.93 + 0.14 * mid)[..., None]
    rough = 0.30 + 0.10 * fine
    # dust film, streaked downwards
    streak = noise(N, 64, seed + 3)
    streak = np.asarray(Image.fromarray((streak * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1)).resize((N, N // 16)).resize((N, N)), float) / 255
    film = np.clip(0.18 + 0.55 * ramp(0.42, 0.75, big * 0.55 + mid * 0.3 + streak * 0.25), 0, 0.75)
    col = mix(col, (112, 103, 92), film * 0.62)
    rough += film * 0.42
    soot = ramp(0.52, 0.85, fbm(N, 4, seed + 7, 6, 0.62))
    col = mix(col, (44, 40, 36), soot * 0.8); rough += soot * 0.25
    # chips
    chipn = fbm(N, 22, seed + 11, 4, 0.62) + 0.10 * (fbm(N, 5, seed + 12) - 0.5)
    prim, rust = ramp(0.735, 0.745, chipn), ramp(0.765, 0.785, chipn)
    s = scratches(seed + 13, 190) * ramp(0.4, 0.6, fbm(N, 6, seed + 14))
    prim = np.maximum(prim, ramp(0.35, 0.8, s))
    rustcol = photo("rust_coarse_01", "diff") * 0.95
    col = mix(col, (150, 147, 140), prim * 0.85)
    col = col * (1 - rust[..., None]) + rustcol * rust[..., None]
    halo = ramp(0.70, 0.76, chipn) * (1 - rust)      # rust water stains the paint round a chip
    col = mix(col, (120, 74, 42), halo * 0.22)
    rough = np.clip(rough + prim * 0.2 + rust * 0.5, 0.2, 0.96)
    h = -0.6 * prim - 0.4 * rust + rust * fine * 0.6
    dent = fbm(N, 5, seed + 20, 3)
    nor = normal_of(h * 1.0 + dent * 9.0, 0.55)
    save(name, col, nor, 1 - 0.3 * rust, rough, prim * 0.25 * (1 - rust))


def burnt():
    """Sheet metal out of a fire: rust the colour of clay, soot, and grey ash where it was hottest."""
    a, b = photo("rust_coarse_01", "diff"), photo("rusty_metal_04", "diff")
    g = b.mean(-1, keepdims=True)
    big, mid = fbm(N, 3, 71), fbm(N, 11, 72)
    a = a * 0.62 + a.mean(-1, keepdims=True) * 0.38
    col = a * np.array([1.12, 1.0, 0.90]) * (0.72 + 0.5 * mid[..., None])
    flake = ramp(0.45, 0.6, mid * 0.6 + g[..., 0] / 255 * 0.55)
    col = mix(col, (150, 128, 108), flake * 0.38)
    soot = ramp(0.46, 0.62, big * 0.7 + mid * 0.3)
    col = mix(col, (30, 26, 24), soot * 0.86)
    ash = ramp(0.50, 0.80, fbm(N, 5, 75, 7, 0.68)) * (1 - soot * 0.7)
    col = mix(col, (168, 160, 150), ash * 0.55)
    n1 = photo("rust_coarse_01", "nor") / 127.5 - 1
    n2 = normal_of(fbm(N, 6, 77, 4) * 14 + flake * 0.9, 0.5)
    n = np.stack([n1[..., 0] + n2[..., 0], n1[..., 1] + n2[..., 1], n1[..., 2] * n2[..., 2]], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    save("c_burnt", col, n, np.ones((N, N)) * 0.95, np.clip(0.86 - soot * 0.12 + ash * 0.08, 0, 1), 0.12 * (1 - soot) * (1 - ash))


def copied(name, src, tint, level=1.0, rough_add=0.0):
    c = photo(src, "diff"); c = c * np.asarray(tint, float) * level
    dirt = fbm(N, 4, 91 + len(name))
    c = c * (0.78 + 0.44 * dirt)[..., None]
    arm = photo(src, "arm") / 255
    save(name, c, photo(src, "nor") / 127.5 - 1, arm[..., 0], np.clip(arm[..., 1] + rough_add, 0, 1), arm[..., 2] * 0)


# ---------------------------------------------------------------------------------------------------------------- sheets
class Sheet:
    def __init__(self, w, h, back):
        self.im = Image.new("RGBA", (w, h), back); self.d = ImageDraw.Draw(self.im); self.x = self.y = self.row = 0; self.places = {}

    def cell(self, name, w, h):
        pad = 6
        if self.x + w + pad > self.im.width: self.x = 0; self.y += self.row + pad; self.row = 0
        if self.y + h > self.im.height: raise SystemExit("sheet full at " + name)
        at = (self.x, self.y); self.x += w + pad; self.row = max(self.row, h)
        W, H = self.im.size
        self.places[name] = ((at[0] + 0.5) / W, 1 - (at[1] + h - 0.5) / H, (w - 1) / W, (h - 1) / H)
        return at

    def put(self, name, tile):
        x, y = self.cell(name, *tile.size); self.im.paste(tile, (x, y))


def text(d, box, s, colour, kind="BarlowCondensed-SemiBold", fill=0.86, spacing=1.0):
    """The words as large as the box allows, in its middle. Lines are cut at |."""
    x0, y0, x1, y1 = box; lines = s.split("|"); size = 400
    while size > 6:
        f = font(size, kind); w = max(d.textlength(l, font=f) for l in lines); hh = f.getbbox("H"); lh = (hh[3] - hh[1]) * 1.32 * spacing
        if w <= (x1 - x0) * fill and lh * len(lines) <= (y1 - y0) * fill * 1.12: break
        size = int(size * 0.94)
    top = (y0 + y1) / 2 - lh * len(lines) / 2
    for i, l in enumerate(lines):
        d.text(((x0 + x1) / 2 - d.textlength(l, font=f) / 2, top + lh * (i + 0.12) - hh[1]), l, font=f, fill=colour)


def grime(tile, seed, amount=0.5, edge=True):
    w, h = tile.size; n = max(w, h); a = np.asarray(tile.convert("RGB"), float)
    m = 256 if n <= 512 else 512
    big = np.asarray(Image.fromarray((fbm(m, 3, seed) * 255).astype(np.uint8)).resize((n, n), Image.BICUBIC), float)[:h, :w] / 255
    fine = np.asarray(Image.fromarray((fbm(m, 24, seed + 1) * 255).astype(np.uint8)).resize((n, n), Image.BICUBIC), float)[:h, :w] / 255
    k = ramp(0.42, 0.72, big) * amount
    a = mix(a, (74, 66, 56), k * 0.7); a *= (0.86 + 0.24 * fine)[..., None]
    chip = ramp(0.70, 0.72, fine * 0.75 + big * 0.3) * min(1.0, amount * 1.6)
    a = mix(a, (92, 58, 40), chip * 0.85)
    if edge:
        yy, xx = np.mgrid[0:h, 0:w]; e = np.minimum(np.minimum(xx, w - 1 - xx), np.minimum(yy, h - 1 - yy)) / (0.06 * min(w, h) + 1)
        a *= (0.72 + 0.28 * np.clip(e, 0, 1))[..., None]
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)).convert("RGBA")


def plate(w, h, back, words=None, ink=(240, 240, 235), border=None, seed=1, amount=0.45, kind="BarlowCondensed-SemiBold", fill=0.86):
    t = Image.new("RGBA", (w, h), back); d = ImageDraw.Draw(t)
    if border: d.rectangle([3, 3, w - 4, h - 4], outline=border, width=max(2, h // 40))
    if words: text(d, (0, 0, w, h), words, ink, kind, fill)
    return grime(t, seed, amount)


def emblem(d, cx, cy, r, ink, back):
    """Sign of the invented office: an open ring round a level bar."""
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=ink); q = r * 0.72
    d.ellipse([cx - q, cy - q, cx + q, cy + q], fill=back)
    d.polygon([(cx - r * 0.18, cy - r * 1.05), (cx + r * 0.18, cy - r * 1.05), (cx, cy - r * 0.2)], fill=back)
    d.rectangle([cx - r * 0.5, cy - r * 0.12, cx + r * 0.5, cy + r * 0.12], fill=ink)


def stripes(w, h, a, b, step, seed, slant=1.0):
    yy, xx = np.mgrid[0:h, 0:w]; k = (((xx + slant * yy) // step) % 2).astype(bool)
    t = np.where(k[..., None], np.asarray(a), np.asarray(b)).astype(np.uint8)
    return grime(Image.fromarray(t).convert("RGBA"), seed, 0.6, False)


def signs():
    s = Sheet(2048, 3072, (40, 40, 40, 255)); G = (18, 78, 52)
    s.put("AlderAv", plate(420, 96, G, "Alder Av", seed=2, border=(225, 228, 222)))
    s.put("CutterSt", plate(420, 96, G, "Cutter St", seed=3, border=(225, 228, 222)))
    t = Image.new("RGBA", (420, 130), (14, 14, 14)); d = ImageDraw.Draw(t)
    d.polygon([(20, 52), (290, 52), (290, 22), (398, 65), (290, 108), (290, 78), (20, 78)], fill=(236, 236, 230)); f = font(27)
    d.text((92, 48), "ONE WAY", font=f, fill=(14, 14, 14)); s.put("OneWay", grime(t, 5, 0.45))
    s.put("Taxi", plate(300, 90, (250, 226, 160), "TAXI", (30, 26, 20), seed=6, amount=0.3))
    s.put("PlateA", plate(200, 100, (216, 190, 96), "K38 2TN", (24, 34, 60), seed=7, kind="Rajdhani-Bold"))
    s.put("PlateB", plate(200, 100, (208, 208, 200), "7VC 4416", (30, 44, 84), seed=8, kind="Rajdhani-Bold"))
    # subway: invented lines
    t = Image.new("RGBA", (900, 220), (16, 16, 17)); d = ImageDraw.Draw(t); d.rectangle([0, 14, 900, 20], fill=(225, 225, 220))
    d.text((34, 50), "Cutter St", font=font(108), fill=(240, 240, 235))
    for i, (l, c) in enumerate((("H", (188, 96, 32)), ("K", (44, 110, 70)), ("8", (126, 44, 40)))):
        x = 560 + i * 108; d.rounded_rectangle([x, 62, x + 88, 150], 16, fill=c); w = d.textlength(l, font=font(82)); d.text((x + 44 - w / 2, 54), l, font=font(82), fill=(245, 245, 240))
    d.text((38, 166), "Uptown side only.  No service during curfew.", font=font(34, "BarlowCondensed-Medium"), fill=(205, 205, 198)); s.put("Subway", grime(t, 9, 0.35))
    s.put("SubwayWall", plate(520, 130, (28, 30, 30), "CUTTER STREET", (232, 228, 214), (150, 128, 70), 10, 0.5))
    s.put("SubwayOut", plate(430, 90, (120, 26, 22), "EXIT  Alder Av", (240, 236, 226), None, 11))
    # headlamp, tail lamp, grille, vents
    t = Image.new("RGBA", (240, 130), (30, 30, 32)); d = ImageDraw.Draw(t)
    for x in (62, 170): d.ellipse([x - 48, 14, x + 48, 116], fill=(118, 122, 126)); d.ellipse([x - 36, 26, x + 36, 104], fill=(182, 188, 192)); d.ellipse([x - 14, 48, x + 10, 74], fill=(232, 236, 238))
    for x in range(0, 240, 9): d.line([(x, 0), (x, 130)], fill=(60, 62, 64))
    s.put("HeadLamp", grime(t, 12, 0.35))
    t = Image.new("RGBA", (200, 130), (110, 14, 12)); d = ImageDraw.Draw(t); d.rectangle([0, 82, 200, 104], fill=(190, 178, 170)); d.rectangle([140, 0, 200, 60], fill=(176, 84, 22))
    for y in range(0, 130, 7): d.line([(0, y), (200, y)], fill=(70, 8, 8))
    s.put("TailLamp", grime(t, 13, 0.35))
    t = Image.new("RGBA", (360, 130), (12, 12, 13)); d = ImageDraw.Draw(t)
    for y in range(6, 130, 16): d.rectangle([4, y, 356, y + 6], fill=(74, 76, 78)); d.line([(4, y), (356, y)], fill=(140, 142, 144))
    s.put("Grille", grime(t, 14, 0.4))
    t = Image.new("RGBA", (260, 260), (64, 68, 62)); d = ImageDraw.Draw(t)
    for y in range(10, 256, 20): d.rectangle([12, y, 248, y + 12], fill=(14, 14, 13)); d.rectangle([12, y, 248, y + 4], fill=(96, 100, 92))
    s.put("Vent", grime(t, 15, 0.6))
    # generator panel
    t = Image.new("RGBA", (260, 260), (70, 74, 66)); d = ImageDraw.Draw(t)
    for i in range(3): d.ellipse([20 + i * 78, 20, 84 + i * 78, 84], fill=(16, 16, 16), outline=(150, 150, 140), width=4); d.line([(52 + i * 78, 52), (70 + i * 78, 34)], fill=(230, 90, 40), width=3)
    for i in range(4): d.rectangle([24 + i * 56, 112, 60 + i * 56, 148], fill=((160, 30, 24), (36, 120, 50), (180, 140, 30), (40, 40, 40))[i])
    d.rectangle([20, 172, 240, 240], fill=(214, 180, 50)); text(d, (20, 172, 240, 240), "DANGER 480 V", (20, 18, 14)); s.put("Panel", grime(t, 16, 0.5))
    s.put("Hazard", stripes(400, 128, (206, 158, 30), (24, 23, 21), 48, 17)); s.put("RoadWork", stripes(400, 128, (206, 86, 26), (216, 210, 200), 56, 18))
    s.put("RedWhite", stripes(400, 128, (160, 30, 24), (214, 208, 200), 56, 19))
    t = Image.new("RGBA", (256, 400)); d = ImageDraw.Draw(t)
    for i in range(5): d.rectangle([0, i * 80, 256, i * 80 + 80], fill=(206, 92, 34) if i % 2 == 0 else (212, 206, 196))
    s.put("Steam", grime(t, 20, 0.65, False))
    # boards of the office
    def board(name, words, back, ink, w=512, h=340, seed=30, sub="CIVIC CONTINUITY"):
        t = Image.new("RGBA", (w, h), back); d = ImageDraw.Draw(t); emblem(d, 46, h - 40, 26, ink, back)
        d.text((86, h - 58), sub, font=font(34), fill=ink); d.line([(18, h - 82), (w - 18, h - 82)], fill=ink, width=3)
        text(d, (10, 4, w - 10, h - 88), words, ink, fill=0.9); s.put(name, grime(t, seed, 0.5))
    board("Curfew", "CURFEW|21:00 TO 05:00", (214, 204, 180), (30, 28, 26), seed=31)
    board("Check", "STOP|SCAN HAND|WAIT FOR GREEN", (176, 38, 26), (240, 232, 214), seed=32)
    board("Ration", "WATER AND BREAD|LINE STARTS HERE", (32, 60, 66), (232, 226, 206), seed=33)
    board("NoEntry", "SECTOR 7 SEALED|NO ENTRY", (222, 168, 40), (22, 20, 18), seed=34)
    board("Quiet", "HOLD THE LINE|OF QUIET", (120, 30, 24), (236, 222, 196), 380, 520, 35)
    board("Care", "CURFEW|IS|CARE", (196, 176, 130), (28, 36, 40), 380, 520, 36)
    board("Evac", "EVACUATION BUS|ALDER AV 06:30", (30, 34, 40), (238, 190, 70), 512, 300, 37)
    s.put("BusSign", plate(620, 100, (10, 10, 10), "OUT OF SERVICE", (236, 150, 40), None, 38, 0.2, "Rajdhani-Bold"))
    s.put("BusSide", plate(700, 200, (150, 42, 30), "MIDNIGHT NOODLES|OPEN LATE ON 9TH", (240, 220, 170), None, 39, 0.6))
    s.put("Sector7", plate(330, 200, (186, 180, 166), "S-07", (26, 24, 22), None, 40, 0.5, "SairaStencilOne-Regular"))
    # paper: newspaper page, form, cardboard, plywood of the shed
    t = Image.new("RGBA", (300, 400), (196, 188, 168)); d = ImageDraw.Draw(t); d.text((16, 8), "THE EVENING LEDGER", font=font(34), fill=(30, 28, 26))
    r = np.random.default_rng(4); d.text((16, 52), "CITY HOLDS ITS BREATH", font=font(29), fill=(40, 38, 36)); d.rectangle([16, 96, 150, 196], fill=(112, 108, 100))
    for c in range(3):
        for y in range(96 if c else 204, 392, 7):
            if r.random() < 0.94: d.line([(16 + c * 92 if c < 2 else 200, y), (16 + c * 92 + 78 if c < 2 else 284, y)], fill=(104, 98, 90), width=2)
    s.put("News", grime(t, 41, 0.4))
    t = Image.new("RGBA", (260, 340), (212, 208, 196)); d = ImageDraw.Draw(t); emblem(d, 34, 34, 20, (60, 58, 54), (212, 208, 196)); d.text((64, 18), "FORM 11-C  PERMIT", font=font(28), fill=(50, 48, 46))
    for y in range(76, 330, 15): d.line([(18, y), (18 + int(r.uniform(120, 225)), y)], fill=(120, 116, 108), width=3)
    s.put("Form", grime(t, 42, 0.35))
    s.put("Card", grime(Image.new("RGBA", (256, 256), (142, 108, 72)), 43, 0.6)); s.put("Ply", grime(Image.new("RGBA", (400, 256), (52, 78, 66)), 44, 0.8, False))
    # single colours with a grain of their own
    for i, (nm, c) in enumerate((("BrickRed", (128, 66, 48)), ("BrickOld", (96, 56, 44)), ("BrickBlack", (48, 38, 34)), ("Stone", (140, 134, 122)), ("StoneDark", (84, 80, 74)), ("BagBlack", (22, 22, 24)), ("Tarp", (44, 66, 84)),
                                 ("Olive", (66, 68, 48)), ("ClothRed", (96, 38, 34)), ("ClothBlue", (46, 54, 72)), ("ClothGrey", (108, 104, 98)), ("White", (196, 192, 182)), ("Orange", (190, 78, 26)), ("GlassGreen", (96, 122, 108)),
                                 ("Wood", (120, 92, 62)), ("WoodDark", (66, 52, 40)), ("Brass", (176, 134, 58)), ("Black", (16, 16, 16)), ("Seat", (38, 36, 36)), ("Green", (30, 58, 44)), ("Red", (126, 24, 20)), ("Silver", (128, 130, 130)))):
        s.put(nm, grime(Image.new("RGBA", (128, 128), c), 50 + i, 0.5, False))
    s.im.convert("RGB").save(os.path.join(OUT, "c_signs_diff.jpg"), quality=93)
    return s.places


def screens():
    """What the big display walls show; drawn unlit, so black is off. Rows of dead modules, stuck colours, torn lines."""
    s = Sheet(2048, 2048, (0, 0, 0, 255))
    def one(name, w, h, back, ink, words, seed, sub, dead=0.12):
        t = Image.new("RGBA", (w, h), back); d = ImageDraw.Draw(t)
        yy = np.linspace(0, 1, h)[:, None, None]; a = np.asarray(t.convert("RGB"), float) * (0.62 + 0.5 * yy); t = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)).convert("RGBA"); d = ImageDraw.Draw(t)
        text(d, (0, h * 0.10, w, h * 0.74), words, ink, fill=0.88); emblem(d, w * 0.12, h * 0.86, h * 0.065, ink, back)
        d.text((w * 0.12 + h * 0.1, h * 0.81), sub, font=font(int(h * 0.09)), fill=ink)
        a = np.asarray(t.convert("RGB"), float); r = np.random.default_rng(seed)
        for _ in range(9):      # torn lines
            y = r.integers(0, h - 12); k = r.integers(3, 12); a[y:y + k] = np.roll(a[y:y + k], r.integers(-w // 5, w // 5), 1)
        m = 32
        lit = np.ones((h // m + 1, w // m + 1))
        n = fbm(64, 4, seed + 3)[:lit.shape[0], :lit.shape[1]]
        lit[n > np.quantile(n, 1 - dead)] = 0
        for _ in range(int(lit.size * 0.03)): lit[r.integers(0, lit.shape[0]), r.integers(0, lit.shape[1])] = 0.25
        for _ in range(3): lit[:, r.integers(0, lit.shape[1])] *= 0.4
        k = np.kron(lit, np.ones((m, m)))[:h, :w]
        a *= k[..., None]
        for _ in range(7):      # stuck modules
            y, x = r.integers(0, lit.shape[0] - 1) * m, r.integers(0, lit.shape[1] - 1) * m
            a[y:y + m, x:x + m] = ((230, 60, 30), (240, 200, 120), (60, 50, 45))[r.integers(0, 3)]
        g = (np.indices((h, w)) % 4 == 0).any(0); a[g] *= 0.55                           # the grid of the lamps
        g = (np.indices((h, w)) % m == 0).any(0); a[g] *= 0.3
        s.put(name, Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)).convert("RGBA"))
    one("ScreenQuiet", 1000, 640, (112, 22, 12), (255, 226, 180), "HOLD THE LINE|OF QUIET", 3, "CIVIC CONTINUITY", 0.16)
    one("ScreenCare", 1000, 640, (206, 148, 74), (30, 20, 14), "CURFEW|IS CARE", 8, "CIVIC CONTINUITY", 0.2)
    one("ScreenWarn", 1000, 420, (20, 12, 8), (255, 122, 24), "STORM WARNING|STAY INSIDE", 12, "SECTOR 7", 0.3)
    one("ScreenTall", 500, 900, (30, 40, 40), (240, 232, 210), "YOUR|NAME|IS ON|FILE", 17, "CONTINUITY", 0.25)
    one("ScreenDead", 500, 900, (60, 16, 8), (255, 160, 80), "NO|SIGNAL", 21, "LINE 4", 0.62)
    s.im.convert("RGB").save(os.path.join(OUT, "c_screens_diff.jpg"), quality=92)
    return s.places


def marks():
    """Road paint and stencils with their own alpha, worn through; laid on roads and walls as decals."""
    s = Sheet(2048, 3072, (0, 0, 0, 0)); r = np.random.default_rng(9)
    def worn(name, mask, colour, seed, much=0.5, soft=0.05):
        h, w = mask.shape; n = 1024
        big = np.asarray(Image.fromarray((fbm(512, 5, seed) * 255).astype(np.uint8)).resize((n, n), Image.BICUBIC), float)[:h, :w] / 255
        fine = np.asarray(Image.fromarray((fbm(512, 48, seed + 5, 4, 0.7) * 255).astype(np.uint8)).resize((n, n), Image.BICUBIC), float)[:h, :w] / 255
        k = ramp(-soft, soft, big * 0.5 + fine * 0.5 - (0.30 + 0.24 * much)) ; a = mask * np.clip(0.12 + k, 0, 1)
        c = np.ones((h, w, 3)) * np.asarray(colour, float) * (0.72 + 0.4 * fine)[..., None]
        s.put(name, Image.fromarray(np.dstack([np.clip(c, 0, 255), np.clip(a * 255, 0, 255)]).astype(np.uint8), "RGBA"))
    white, yellow = (196, 192, 182), (196, 146, 40)
    edge = np.zeros((900, 60)); edge[:, 12:48] = 1
    worn("LineWhite", edge, white, 1, 0.55); worn("LineYellow", edge, yellow, 2, 0.5); worn("Bar", np.pad(np.ones((880, 120)), 10), white, 3, 0.55)
    def words(name, w, h, t, colour, seed, much=0.4, kind="BarlowCondensed-SemiBold", ring=False):
        im = Image.new("L", (w, h), 0); d = ImageDraw.Draw(im); text(d, (0, 0, w, h), t, 255, kind, 0.92)
        worn(name, np.asarray(im, float) / 255, colour, seed, much)
    words("Only", 360, 420, "ONLY", white, 4); words("Bus", 360, 420, "BUS", white, 5)
    im = Image.new("L", (240, 700), 0); d = ImageDraw.Draw(im); d.polygon([(120, 10), (225, 230), (150, 210), (150, 690), (90, 690), (90, 210), (15, 230)], fill=255); worn("Arrow", np.asarray(im, float) / 255, white, 6)
    st = "SairaStencilOne-Regular"; ink = (28, 26, 24); red = (134, 32, 22)
    for i, t in enumerate(("S-07", "04", "11", "C-12")): words("Num" + str(i), 420, 230, t, ink, 20 + i, 0.25, st)
    words("Keep", 520, 230, "KEEP|CLEAR", red, 26, 0.3, st); words("Halt", 520, 230, "HALT", red, 27, 0.25, st); words("Sealed", 520, 230, "SEALED", ink, 28, 0.3, st)
    for i, (t, c) in enumerate((("WE ARE STILL HERE", (188, 182, 168)), ("NO QUIET", (150, 34, 24)), ("GO HOME DRONE", (30, 28, 26)), ("LUZ Y AGUA", (178, 116, 30)))):
        im = Image.new("L", (640, 200), 0); d = ImageDraw.Draw(im); text(d, (0, 0, 640, 200), t, 255, "Rajdhani-Bold", 0.9)
        im = im.rotate(r.uniform(-4, 4), Image.BICUBIC).filter(ImageFilter.GaussianBlur(3)); a = np.asarray(im, float) / 255; a = np.clip(a * 1.25, 0, 1)
        for _ in range(6):
            y, x = np.nonzero(a > 0.9); q = r.integers(0, len(x)); l = r.integers(20, 80); a[y[q]:y[q] + l, x[q]:x[q] + 3] = np.maximum(a[y[q]:y[q] + l, x[q]:x[q] + 3], 0.75)
        worn("Spray" + str(i), a, c, 40 + i, -0.1)
    im = Image.new("L", (300, 300), 0); d = ImageDraw.Draw(im); emblem(d, 150, 150, 135, 255, 0); worn("Ring", np.asarray(im, float) / 255, ink, 60, 0.3)
    # tarred joints and patches of the street
    j = np.zeros((900, 90)); x = 45 + 12 * np.cumsum(r.normal(0, 0.18, 900)); x = np.clip(x, 12, 78)
    for y in range(900): j[y, int(x[y]) - int(4 + 3 * abs(np.sin(y / 60))):int(x[y]) + int(4 + 3 * abs(np.cos(y / 47)))] = 1
    worn("Tar", j, (20, 19, 18), 61, 0.0); worn("Patch", np.pad(np.ones((400, 280)), 8), (34, 33, 32), 62, -0.2)
    # long soot tongue over an opening or beside a wreck
    yy, xx = np.mgrid[0:600, 0:400] / np.array([600, 400])[:, None, None]; n = np.asarray(Image.fromarray((fbm(512, 5, 70) * 255).astype(np.uint8)).resize((600, 600)), float)[:, :400] / 255
    a = ramp(0.0, 0.5, (0.36 + 0.12 * yy) - np.abs(xx - 0.5) + (n - 0.5) * 0.5) * ramp(0.0, 0.75, yy + (n - 0.5) * 0.6) * ramp(1.0, 0.94, yy)
    s.put("Soot", Image.fromarray(np.dstack([np.ones((600, 400, 3)) * 14, a * 240]).astype(np.uint8), "RGBA"))
    a = np.asarray(s.im).copy()
    for i in range(3):      # the colour runs on under the clear part, so no dark rim is drawn
        c = a[..., i]; blur = np.asarray(Image.fromarray(np.where(a[..., 3] > 0, c, 0).astype(np.uint8)).filter(ImageFilter.BoxBlur(9)), float); w = np.asarray(Image.fromarray(np.where(a[..., 3] > 0, 255, 0).astype(np.uint8)).filter(ImageFilter.BoxBlur(9)), float) / 255
        a[..., i] = np.where(a[..., 3] > 0, c, np.clip(blur / np.maximum(w, 0.02), 0, 255))
    Image.fromarray(a, "RGBA").save(os.path.join(OUT, "c_marks_diff.png"), optimize=True)
    return s.places


def main():
    os.makedirs(OUT, exist_ok=True)
    paint("c_cab", (232, 158, 20), 100); paint("c_paint", (198, 197, 192), 200); burnt()
    copied("c_burlap", "hessian_230", (0.86, 0.84, 0.80), 0.80, 0.05); copied("c_rubble", "concrete_debris", (1.0, 0.96, 0.90), 0.92, 0.05)
    sheets = {"Sign": signs(), "Screen": screens(), "Mark": marks()}
    lines = ["// Written by Tools/city/dress_textures.py. Do not edit: change the script and run it.", "using UnityEngine;", "", "namespace LR2.World.City", "{",
             "    /// <summary>Places on the three sheets of the dressing (c_signs, c_screens, c_marks): u, v, width, height.</summary>", "    internal static class DressSheet", "    {"]
    for k, places in sheets.items():
        lines.append(f"        public static class {k}"); lines.append("        {")
        for n, p in places.items():
            n = n[len(k):] if n.startswith(k) and k == "Screen" else n
            lines.append(f"            public static readonly Rect {n} = new Rect({p[0]:.5f}f, {p[1]:.5f}f, {p[2]:.5f}f, {p[3]:.5f}f);")
        lines.append("        }")
    lines += ["    }", "}", ""]
    if len(sys.argv) > 3: open(sys.argv[3], "w", newline="\n").write("\n".join(lines))
    print("written", sum(os.path.getsize(os.path.join(OUT, f)) for f in os.listdir(OUT) if f.startswith("c_")) // 1024, "KB")


main()
