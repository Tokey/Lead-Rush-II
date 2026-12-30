"""room_textures.py <city_dl> <texture folder> [names]
B426 lane B, round 2: surfaces of the rooms and of the station, joined from CC0 photographs of Poly Haven (r2b_t_*, b_ph_*). paper: printed wallpaper torn
down to plaster; plaster: paint and plaster broken down to brick; ceil: plaster ceiling with holes to the laths; check, lino, platform, linen, wood as
photographed; flute: the ribbed steel of a subway car; substuff: sheet with mosaics, signs, posters, turnstile fronts (names are invented)."""
import sys, os
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from scipy import ndimage as nd
SRC, OUT = sys.argv[1:3]; ONLY = sys.argv[3].split(',') if len(sys.argv) > 3 else None
def want(n): return ONLY is None or n in ONLY
def noise(h, w, scale, oct=4, seed=0, ax=(1, 1)):
    r = np.random.default_rng(seed * 7919 + h + w); fy = np.fft.fftfreq(h)[:, None] * h * ax[0]; fx = np.fft.rfftfreq(w)[None, :] * w * ax[1]
    f = np.sqrt(fx * fx + fy * fy); f[0, 0] = 1; amp = 1 / (1 + (f / scale) ** 2) ** (0.55 + 0.9 / oct); amp[f < scale * 0.35] *= 0.2; amp[0, 0] = 0
    n = np.fft.irfft2(np.fft.rfft2(r.standard_normal((h, w))) * amp, s=(h, w)); lo, hi = np.percentile(n, 1), np.percentile(n, 99); return np.clip((n - lo) / (hi - lo), 0, 1)
def img(p, n): i = Image.open(p).convert('RGB'); return np.asarray(i.resize((n, n), Image.LANCZOS) if i.width != n else i).astype(np.float32)
def ph(a, n, k=1):
    d = f'{SRC}/r2b_t_{a}' if os.path.isdir(f'{SRC}/r2b_t_{a}') else f'{SRC}/b_ph_{a}'; return [np.tile(img(f'{d}/{t}.jpg', n // k), (k, k, 1)) for t in ('diff', 'nor', 'arm')]
def normal(h, k):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * k; dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * k; n = np.dstack([-dx, dy, np.ones_like(h)]); return n / np.linalg.norm(n, axis=2, keepdims=True) * 127.5 + 127.5
def add(a, b):
    x = a / 127.5 - 1; y = b / 127.5 - 1; n = np.dstack([x[..., 0] + y[..., 0], x[..., 1] + y[..., 1], np.maximum(.05, x[..., 2] * y[..., 2])]); return n / np.linalg.norm(n, axis=2, keepdims=True) * 127.5 + 127.5
def put(name, c, n, arm, half=True):
    f = lambda a: Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))
    f(c).save(f'{OUT}/{name}_diff.jpg', quality=90); f(n).save(f'{OUT}/{name}_nor.jpg', quality=90, subsampling=0); i = f(arm); (i.resize((i.width // 2, i.height // 2), Image.LANCZOS) if half else i).save(f'{OUT}/{name}_arm.jpg', quality=88); print(name)
def lay(top, under, m, deep, rim):
    """top where m is 0, under where it is 1: a lighter torn edge, shadow of the thickness"""
    M = m[..., None]; s = nd.gaussian_filter(m, 1.0, mode='wrap'); wide = nd.gaussian_filter(m, 7, mode='wrap'); edge = np.clip(nd.gaussian_filter(m, 2.2, mode='wrap') * 2.6, 0, 1) * (1 - m); sh = np.clip((1 - np.roll(wide, (-5, -3), (0, 1))) * 1.5, 0, 1) * m
    c = top[0] * (1 - M) + under[0] * M; c = c * (1 - edge[..., None]) + np.array(rim) * edge[..., None]; c = c * (1 - .55 * sh[..., None] ** 1.5)
    n = add(top[1] * (1 - M) + under[1] * M, normal(-s, deep)); a = top[2] * (1 - M) + under[2] * M; a[..., 0] *= 1 - .4 * sh; a[..., 1] = np.maximum(a[..., 1], 235 * edge); return [c, n, a]
def soft(h, w, scale, seed, ax=(1, 1), rough=.10):      # large shapes with a slightly frayed edge
    r = np.random.default_rng(seed * 131 + 7); fy = np.fft.fftfreq(h)[:, None] * h * ax[0]; fx = np.fft.rfftfreq(w)[None, :] * w * ax[1]; f = np.sqrt(fx * fx + fy * fy)
    a = np.fft.irfft2(np.fft.rfft2(r.standard_normal((h, w))) * (1 / (1 + (f / scale) ** 2) ** 1.25) * (f > scale * .3), s=(h, w)); return a / a.std() + rough * (noise(h, w, scale * 14, 3, seed + 1) - .5) * 4
def blobs(n, scale, share, seed, ax=(1, 1), rough=.10): a = soft(n, n, scale, seed, ax, rough); return (a > np.quantile(a, 1 - share)).astype(np.float32)

n = 2048
if want('plaster') or want('paper') or want('ceil'):
    pl = ph('white_plaster_02', n, 2); g = noise(n, n, 5, 5, 3)[..., None]; base = pl[0].mean((0, 1)); pl[0] = (pl[0] * .8 + base * .2) * (.86 + .2 * g)
    dm = ph('damaged_plaster', 1536); D = [np.tile(a, (2, 2, 1))[:n, :n] for a in dm]
if want('plaster'):       # 2.46 m
    old = [a.copy() for a in pl]; chip = blobs(n, 5, .045, 21); fine = blobs(n, 34, .003, 22); y, x = np.mgrid[0:n, 0:n]
    off = np.minimum(np.minimum(x, n - x), np.minimum(y, n - y)) > 40; b = blobs(n, 2.8, .045, 24) * off
    raw = ph('worn_plaster_wall', n); raw[0] = raw[0] * .5 + raw[0].mean((0, 1)) * .5 * np.array([1.0, .98, .95]); raw[1] = raw[1] * .5 + pl[1] * .5
    paint = [np.dstack([pl[0].mean(2)] * 3) * np.array([1.02, 1.0, .93]), pl[1], pl[2]]; paint[2][..., 1] *= .75
    a = lay(paint, raw, np.maximum(chip, fine), 1.5, (196, 190, 176)); a = lay(a, D, b, 5.0, (176, 168, 152)); put('plaster', *a)
if want('paper'):         # 2.4 m
    w = ph('decrepit_wallpaper', n); g = w[0].mean(2, keepdims=True); g = g / g.mean(); y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    # stripes with a sprig between them, printed by roller, 8 across
    P = n / 8; u = (x % P) / P - .5; v = ((y + (np.floor(x / P) % 2) * P * .6) % (P * 1.2)) / (P * 1.2) - .5; line = (abs(abs(u) - .47) < .012) | (abs(abs(u) - .42) < .005)
    r = np.hypot(u, v * 1.2); an = np.arctan2(v * 1.2, u); flower = (r < .085 + .035 * np.cos(an * 5)) & (r > .018); stem = (abs(u - .05 * np.sin(v * 14)) < .009) & (abs(v) < .42)
    leaf = np.zeros_like(line)
    for k, vy in enumerate((-.32, -.2, .19, .31)): s = 1 if k % 2 else -1; dx, dy = u - s * .075, (v - vy) * 1.2; leaf |= (((dx * .8 + dy * .6 * s) / .075) ** 2 + ((-dx * .6 * s + dy * .8) / .026) ** 2) < 1
    ink = nd.gaussian_filter((line * .8 + stem * .7 + leaf * .85 + flower * 1.0).clip(0, 1), .8); ink *= .65 + .35 * noise(n, n, 60, 3, 41)
    col = np.array([186, 176, 150.]) * (1 - ink[..., None]) + np.array([112, 104, 78.]) * ink[..., None]; f = (flower * ink)[..., None]; col = col * (1 - f) + np.array([146, 92, 74.]) * f
    stain = noise(n, n, 5, 5, 43); run = noise(n, n, 18, 4, 44, (9, 1)); col = col * (.55 + .45 * g) * (1 - .30 * np.clip(run - .62, 0, 1)[..., None] * 2) * (1 - np.array([.10, .16, .30]) * np.clip(stain - .55, 0, 1)[..., None] * 2)
    seam = np.minimum(x % (n / 4), n / 4 - x % (n / 4)); col *= (1 - .35 * np.exp(-seam / 1.6))[..., None]; top = [col, w[1] * .7 + 127.5 * .3 * np.array([1, 1, 2.]), w[2]]
    # torn: long tongues downwards, some follow a seam of the paper
    t = soft(n, n, 3.2, 45, (1.5, .75), .16) + .9 * np.exp(-seam / 60); m = np.maximum((t > np.quantile(t, .945)), blobs(n, 24, .002, 46, (1.4, .5))).astype(np.float32); t2 = soft(n, n, 4, 47) - 9 * (nd.gaussian_filter(m, 14, mode='wrap') < .93); deep = (t2 > np.quantile(t2, .972)).astype(np.float32) * m
    y0 = np.minimum(np.minimum(x, n - x), np.minimum(y, n - y)) > 40; un = [pl[0] * np.array([.94, .90, .82]) * (1 - .25 * noise(n, n, 30, 4, 48)[..., None]), pl[1], pl[2]]; a = lay(top, un, m, 2.2, (214, 206, 188)); a = lay(a, D, deep * y0, 4.5, (170, 160, 142)); put('paper', *a)
if want('ceil'):          # 3 m
    y, x = np.mgrid[0:n, 0:n].astype(np.float32); W = ph('weathered_planks', 1024)[0]; k = n / 68; r = np.floor(y / k).astype(int); q = (y % k) / k; gap = (q < .20)
    row = np.random.default_rng(5).integers(0, 1024, 200)[r % 68]; lath = W[(x.astype(int) // 2 + row) % 1024, ((q * k).astype(int) + row * 3) % 1024] * np.array([.62, .52, .42]); lath *= (.6 + .4 * np.random.default_rng(6).random(200)[r % 68])[..., None]
    lath[gap] = [9, 8, 7]; key = gap & (noise(n, n, 60, 3, 61) > .72); lath[key] = [104, 98, 88]; nl = normal(nd.gaussian_filter((~gap).astype(np.float32), 1), 5); al = np.dstack([np.where(gap, 40, 230), np.full((n, n), 225.), np.zeros((n, n))])
    c = ph('ceiling_interior', n); c[0] = c[0].mean((0, 1)) * .3 + c[0] * .7; c[0] = c[0] / c[0].mean() * 178 * (.9 + .15 * noise(n, n, 6, 5, 62))[..., None] * np.array([1.0, .97, .90])
    st = noise(n, n, 3, 5, 63); ring = np.exp(-((st - .68) / .02) ** 2) * .5 + np.clip(st - .68, 0, 1) * 1.0; c[0] = c[0] * (1 - ring[..., None] * np.array([.35, .5, .75])); cr = abs(noise(n, n, 4, 6, 64) - .5) < .0035; c[0][cr] *= .45
    t = soft(n, n, 2.6, 65, rough=.07); b = (t > np.quantile(t, .985)).astype(np.float32); b2 = (t + .25 * soft(n, n, 14, 66) > np.quantile(t, .95)).astype(np.float32); b2 = np.maximum(b, b2); a = lay(c, [pl[0] * .72, pl[1], pl[2]], b2.astype(np.float32), 2.5, (188, 180, 164)); a = lay(a, [lath, nl, al], b, 6, (150, 142, 126)); put('ceil', *a)
for name, a, k in (('check', 'floor_tiles_06', 1024), ('lino', 'old_linoleum_flooring_01', 1024), ('platform', 'concrete_floor_damaged_01', 2048), ('wood', 'wood_floor_worn', 2048), ('wtile', 'long_white_tiles', 1024)):
    if want(name): t = ph(a, k); put(name, *t)
if want('linen'):
    k = 1024; t = ph('rough_linen', k, 2); t[0] = np.dstack([t[0].mean(2)] * 3); w = np.abs(noise(k, k, 5, 4, 71, (1, .5)) - .5) * 2; h = nd.gaussian_filter(w ** .6, 2, mode='wrap'); t[0] = t[0] * (.62 + .45 * h)[..., None]; t[1] = t[1] * .45 + 127.5 * .55 * np.array([1, 1, 2.]); put('linen', t[0], add(t[1], normal(nd.gaussian_filter(h, 5, mode='wrap'), 12)), t[2])
if want('gloss'):         # 2 m: oil paint on boards and iron, handled, dusty, chipped at a few places
    k = 1024; y, x = np.mgrid[0:k, 0:k]; g = noise(k, k, 4, 5, 101); br = noise(k, k, 120, 3, 102, (6, .5)); run = np.clip(noise(k, k, 16, 4, 103, (6, .6)) - .68, 0, 1) * 1.1; c = np.full((k, k, 3), 168.) * (.86 + .12 * g + .06 * br)[..., None]; c *= 1 - run[..., None] * np.array([.35, .45, .60])
    ch = blobs(k, 26, .006, 104, rough=.2); e = np.clip(nd.gaussian_filter(ch, 1.3, mode='wrap') * 2.4, 0, 1) * (1 - ch); c = c * (1 - ch[..., None]) + np.array([86, 66, 52.]) * ch[..., None]; c = c * (1 - .5 * e[..., None]) + 205 * .5 * e[..., None]; h = br * .10 - ch * .7 + nd.gaussian_filter(noise(k, k, 9, 3, 105), 5, mode='wrap') * 1.2
    put('gloss', c, normal(h, 1.6), np.dstack([np.full((k, k), 245.), 105 + 70 * g + 60 * run + 90 * ch, np.zeros((k, k))]))
if want('steel'):         # 2 m: brushed sheet, dull, streaked by water, dented and scratched
    k = 1024; g = noise(k, k, 3, 5, 111); br = noise(k, k, 200, 3, 112, (1, .012)); run = np.clip(noise(k, k, 20, 4, 113, (8, .6)) - .62, 0, 1) * .55; sc = Image.new('L', (k, k)); d = ImageDraw.Draw(sc); r = np.random.default_rng(114)
    for _ in range(70): a = r.uniform(0, k, 2); v = r.normal(0, 1, 2) * r.uniform(10, 90); d.line((*a, *(a + v)), fill=int(r.uniform(60, 220)))
    sc = np.asarray(sc) / 255.; c = np.array([170, 171, 167.]) * (.78 + .16 * br + .14 * g)[..., None]; c *= 1 - run[..., None] * np.array([.45, .52, .62]); c += 40 * sc[..., None]; dent = nd.gaussian_filter(np.maximum(soft(k, k, 7, 115), 1.1), 9, mode='wrap')
    put('steel', c, normal(dent * .5 + br * .05 - sc * .3, 1.0), np.dstack([np.full((k, k), 245.), 82 + 46 * br + 50 * g + 90 * run, np.clip(190 - 170 * run, 0, 255)]))
if want('flute'):         # 0.32 m: eight ribs, brushed and dirty
    k = 512; y, x = np.mgrid[0:k, 0:k] / k; h = np.clip(np.abs(((y * 8) % 1) - .5) * 5 - .6, 0, 1); d = noise(k, k, 4, 5, 81); br = noise(k, k, 90, 3, 82, (1, .02)); c = np.dstack([176 * np.ones((k, k)), 178 * np.ones((k, k)), 174 * np.ones((k, k))]) * (.72 + .18 * br + .22 * d)[..., None] * (.62 + .38 * h)[..., None]
    put('flute', c, normal(nd.gaussian_filter(h, 2, mode='wrap'), 9), np.dstack([160 + 95 * h, 70 + 70 * d + 30 * br, np.full((k, k), 150.)]), False)
if want('substuff'):
    W, H = 2048, 1024; A = np.zeros((H, W, 3)); R = np.full((H, W), 120.); Hh = np.zeros((H, W)); F = 'C:/Windows/Fonts/'; OF = 'Assets/LR2/UI/Fonts/BarlowCondensed-SemiBold.ttf'; OF = OF if os.path.exists(OF) else '../../' + OF
    font = lambda s: ImageFont.truetype(OF, s)
    def mosaic(w, h, q, draw, seed):   # a picture in small stones
        i = Image.new('RGB', (w // q, h // q)); draw(ImageDraw.Draw(i), w // q, h // q); a = np.asarray(i.resize((w, h), Image.NEAREST)).astype(float); rr = np.random.default_rng(seed); t = rr.normal(1, .11, (h // q + 1, w // q + 1)); gone = rr.random((h // q + 1, w // q + 1)) < .025
        yy, xx = np.mgrid[0:h, 0:w]; a *= t[yy // q, xx // q][..., None]; g = gone[yy // q, xx // q]; a[g] = [104, 98, 88]; j = (yy % q == 0) | (xx % q == 0); a[j] = a[j] * .35 + np.array([70, 64, 56]) * .5; return a, np.where(j | g, 0., 1.)
    def tablet(txt, w, h, q, fg, seed):
        def dr(d, a, b):
            d.rectangle((0, 0, a, b), fill=(28, 62, 72)); d.rectangle((3, 3, a - 4, b - 4), outline=(176, 142, 74), width=2); d.rectangle((7, 7, a - 8, b - 8), outline=(120, 58, 40)); s = b - 22
            while font(s).getlength(txt) > a - 34: s -= 1
            d.fontmode = '1'; bb = d.textbbox((0, 0), txt, font=font(s)); d.text(((a - bb[2] - bb[0]) / 2, (b - bb[3] - bb[1]) / 2), txt, font=font(s), fill=fg)
        return mosaic(w, h, q, dr, seed)
    def set_(x, y, a, h=None, r=120.): s = np.s_[y:y + a.shape[0], x:x + a.shape[1]]; A[s] = a; R[s] = r; Hh[s] = 0 if h is None else h
    set_(0, 0, *tablet('CUTTER  ST', 1024, 256, 4, (222, 214, 192), 1)); set_(1024, 0, *tablet('ALDER  AV', 1024, 256, 4, (222, 214, 192), 2))
    def band(d, a, b):
        d.rectangle((0, 0, a, b), fill=(196, 186, 160))
        for k in range(0, a, 16): d.rectangle((k, 2, k + 15, b - 3), fill=(28, 62, 72)); d.polygon([(k + 8, 3), (k + 13, b // 2), (k + 8, b - 4), (k + 3, b // 2)], fill=(176, 142, 74)); d.rectangle((k + 7, b // 2 - 1, k + 8, b // 2), fill=(120, 58, 40))
    set_(0, 256, *mosaic(1024, 64, 4, band, 3))
    def sign(w, h, f, bg=(24, 24, 24), seed=4, wear=.80):
        i = Image.new('RGB', (w, h), bg); f(ImageDraw.Draw(i), w, h); a = np.asarray(i).astype(float); m = soft(h, w, 14, seed); m = (m - m.min()) / np.ptp(m); d = noise(h, w, 5, 5, seed + 50); a = a * (.6 + .4 * d)[..., None]; k = m > wear; a[k] = [92, 58, 38]; e = nd.binary_dilation(k, iterations=2) & ~k; a[e] = a[e] * .5 + 60; return a, 1. - k
    def black(d, w, h, l1, l2, boxes):
        d.rectangle((0, 8, w, 14), fill=(210, 206, 196)); x = 24
        for c, t in boxes: d.rectangle((x, 44, x + 104, 148), fill=c); bb = d.textbbox((0, 0), t, font=font(96)); d.text((x + 52 - (bb[0] + bb[2]) / 2, 96 - (bb[1] + bb[3]) / 2), t, font=font(96), fill=(236, 232, 222)); x += 120
        d.text((x + 10, 34), l1, font=font(74), fill=(228, 224, 214)); d.text((x + 10, 116), l2, font=font(44), fill=(190, 186, 176))
    set_(1024, 256, *sign(1024, 192, lambda d, w, h: black(d, w, h, 'Uptown  and  Heights', 'last train 01:40  service suspended', [((34, 92, 120), 'H'), ((150, 88, 30), 'K')]), seed=5)); set_(1024, 448, *sign(1024, 192, lambda d, w, h: black(d, w, h, 'Downtown  and  Ferry', 'use rear stairs in an emergency', [((112, 40, 44), 'V')]), seed=6))
    def ex(d, w, h): d.text((26, 18), 'EXIT', font=font(120), fill=(240, 232, 220)); d.text((250, 24), 'Alder Av', font=font(62), fill=(240, 232, 220)); d.text((250, 88), 'Cutter St', font=font(62), fill=(240, 232, 220))
    set_(0, 320, *sign(512, 192, ex, (128, 30, 26), 7)); set_(512, 320, *sign(512, 192, lambda d, w, h: (d.text((20, 10), 'STATION AGENT', font=font(78), fill=(222, 216, 200)), d.text((20, 100), 'CLOSED  UNTIL  FURTHER  NOTICE', font=font(39), fill=(222, 216, 200))), (30, 48, 60), 8))
    def poster(x, y, w, h, f, bg, seed, torn=.30):
        a, k = sign(w, h, f, bg, seed, 2); m = soft(h, w, 2.4, seed + 9); t = m > np.quantile(m, 1 - torn); a[t] = np.array([150, 142, 126]) * (.6 + .4 * noise(h, w, 20, 4, seed + 11))[t][:, None]; e = nd.binary_dilation(t, iterations=2) & ~t; a[e] = [206, 200, 186]; set_(x, y, a, 1. - t, 170.)
    def m1(d, w, h):
        d.rectangle((0, 0, w, 54), fill=(28, 28, 28)); d.text((12, 6), 'Lines of the City', font=font(38), fill=(230, 226, 216)); rr = np.random.default_rng(3); d.polygon([(70, 70), (150, 60), (170, 380), (120, 440), (84, 330)], fill=(212, 206, 186)); d.polygon([(190, 80), (300, 70), (310, 400), (200, 430)], fill=(206, 200, 180))
        for c in ((34, 92, 120), (150, 88, 30), (112, 40, 44), (60, 100, 60), (90, 90, 90)):
            p = [(int(60 + 60 * k / 1.5 + rr.integers(-16, 16)), int(80 + 72 * k)) for k in range(6)] if rr.random() > .4 else [(int(90 + rr.integers(-10, 60)), int(70 + 75 * k)) for k in range(6)]; d.line(p, fill=c, width=7)
            for q in p: d.ellipse((q[0] - 4, q[1] - 4, q[0] + 4, q[1] + 4), fill=(240, 236, 226))
    poster(0, 512, 320, 480, m1, (150, 176, 184), 10, .08)
    poster(320, 512, 320, 480, lambda d, w, h: (d.ellipse((60, 90, 260, 290), fill=(214, 170, 80)), d.rectangle((0, 300, w, 330), fill=(60, 40, 34)), d.text((24, 340), 'COFFEE', font=font(100), fill=(238, 226, 200)), d.text((28, 434), 'as it was', font=font(38), fill=(238, 226, 200))), (118, 44, 34), 11, .24)
    poster(640, 512, 320, 480, lambda d, w, h: (d.text((20, 20), 'DO YOU', font=font(88), fill=(30, 40, 50)), d.text((20, 105), 'KNOW', font=font(118), fill=(30, 40, 50)), d.text((20, 225), 'YOUR SHELTER?', font=font(56), fill=(150, 40, 30)), d.rectangle((20, 310, 300, 316), fill=(30, 40, 50)), *[d.rectangle((20, 336 + 22 * k, 290 - 40 * (k % 3), 344 + 22 * k), fill=(90, 90, 86)) for k in range(6)]), (196, 188, 160), 12, .14)
    def tur(d, w, h): d.rectangle((8, 8, w - 9, h - 9), outline=(90, 92, 92), width=3); d.rectangle((40, 30, w - 41, 84), fill=(16, 18, 18)); d.text((52, 38), 'NO SERVICE', font=font(24), fill=(196, 90, 30)); d.rectangle((60, 110, w - 61, 124), fill=(10, 10, 10)); d.text((58, 130), 'swipe here', font=font(26), fill=(30, 30, 30)); d.ellipse((66, 190, 126, 250), fill=(130, 30, 26))
    set_(960, 640, *sign(192, 352, tur, (150, 152, 150), 13, .9))
    set_(1152, 640, *sign(448, 128, lambda d, w, h: d.text((14, 6), 'NOT IN SERVICE', font=font(72), fill=(214, 120, 40)), (10, 10, 10), 14, 2)); set_(1600, 640, *sign(448, 128, lambda d, w, h: (d.rectangle((16, 16, 110, 110), fill=(34, 92, 60)), d.rectangle((54, 28, 72, 98), fill=(226, 222, 206)), d.rectangle((28, 54, 98, 72), fill=(226, 222, 206)), d.text((130, 14), 'AID POST', font=font(84), fill=(34, 92, 60))), (206, 200, 180), 15))
    set_(1152, 768, *sign(224, 112, lambda d, w, h: d.text((30, 0), '4718', font=font(98), fill=(20, 30, 60)), (168, 170, 166), 16)); set_(1376, 768, *sign(672, 112, lambda d, w, h: d.text((16, 10), 'STAND CLEAR OF THE EDGE', font=font(66), fill=(24, 24, 22)), (190, 146, 34), 17, .8))
    set_(1152, 880, *sign(896, 112, lambda d, w, h: [d.polygon([(k * 64, 0), (k * 64 + 32, 0), (k * 64 - 32, h), (k * 64 - 64, h)], fill=(22, 22, 20)) for k in range(0, 16)], (190, 146, 34), 18, .8))
    put('substuff', A, normal(nd.gaussian_filter(Hh, .8), 1.4), np.dstack([np.full((H, W), 255.), R + 60 * noise(H, W, 8, 5, 90), np.zeros((H, W))]))
