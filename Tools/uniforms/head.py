"""Faces: knitted balaclavas (plain, or with a dull, cracked skull print) and a wrapped scarf, skin and eyes showing."""
import os
import numpy as np
from scipy import ndimage

import fbx_read
from common import *
from PIL import Image

EYE_Y = 1.65
KNIT = {'Allied': (42, 42, 41), 'Enemy': (60, 50, 43)}
PLAIN = {'Allied': (76, 78, 58), 'Enemy': (118, 98, 74)}
SCARF = {'Allied': ((104, 100, 72), (46, 46, 36)), 'Enemy': ((158, 134, 98), (78, 58, 44))}


def seg(x, y, ax, ay, bx, by):
    """Distance in the face plane to a stroke from a to b."""
    dx, dy = bx - ax, by - ay
    t = np.clip(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy), 0, 1)
    return np.hypot(x - ax - t * dx, y - ay - t * dy)


def paint(model, out, size):
    meshes, _ = fbx_read.meshes(os.path.join(model, 'Swat.fbx'))
    m = meshes['Soldier_head']
    sel = np.where(m.mats == m.mat_names.index('Soldier_head6'))[0]
    P, N, ids = raster(size, m.uv[sel], m.pos[m.tris[sel]], m.nrm[sel], np.arange(len(sel)))
    ids, P, N = dilate(ids, P, N)
    diff = load(os.path.join(model, 'Materials', 'Soldier_head_diffuse.png'), size)
    nsrc = load(os.path.join(model, 'Materials', 'Soldier_head_normal.png'), size)
    x, y, z = P[..., 0], P[..., 1], P[..., 2]
    ax = np.abs(x)

    eyeball = np.zeros(x.shape, bool)
    for side in (-1, 1):
        d = np.sqrt((x - side * 0.030) ** 2 + (y - EYE_Y) ** 2 + (z - 0.055) ** 2)
        eyeball |= d < 0.0185
    # only the eyeballs' own islands (the lids are the same distance away but lie in the face's island)
    v_row = (np.arange(size)[:, None] + 0.5) / size
    eyeball &= np.broadcast_to(v_row < 0.12, x.shape)

    grain = noise(P, 900, 401)
    mottle = fbm(P, 45, 402, 3, 0.6)
    front = smooth(0.02, 0.05, z)

    skin = np.clip(diff * np.array([0.90, 0.82, 0.77], np.float32), 0, 1) * (0.92 + 0.16 * mottle)[..., None]
    # the SWAT picture is pinker than a man's skin in the field: a quarter of the way to its own grey
    skin = mix(skin, (skin @ np.array([0.30, 0.55, 0.15], np.float32))[..., None] * np.array([1.06, 0.98, 0.90], np.float32), 0.28)
    skin = mix(skin, rgb(96, 74, 54), smooth(0.55, 0.8, fbm(P, 38, 403, 3)) * 0.35)        # grime
    # the eyes read large and staring: brow and helmet shade the upper half, the lids' shadow takes the top and bottom of each
    # eyeball, and the white is dimmed toward the grey of the skin
    eyes = mix(diff, (diff @ np.array([0.30, 0.55, 0.15], np.float32))[..., None] * np.array([1.04, 0.97, 0.90], np.float32), 0.4) * 0.56
    lids = np.maximum(smooth(EYE_Y + 0.0005, EYE_Y + 0.0060, y), 0.75 * (1 - smooth(EYE_Y - 0.0085, EYE_Y - 0.0045, y)))
    eyes = eyes * (1 - 0.55 * lids)[..., None]
    brow_shadow = 1 - 0.34 * (1 - smooth(0.6, 1.4, np.hypot((ax - 0.030) / 0.026, (y - EYE_Y - 0.004) / 0.015))) * front

    ribs = 0.5 + 0.5 * np.sin((y + 0.0015 * noise(P, 60, 404) + 0.08 * ax * ax) * 2 * np.pi / 0.0030)
    loops = 0.5 + 0.5 * np.sin(np.arctan2(x, z + 0.04) * 0.095 * 2 * np.pi / 0.0026)
    stitch = ribs * 0.65 + loops * 0.35
    heather = 0.80 + 0.30 * grain + 0.20 * (mottle - 0.5)

    def creases(freq_y, seed):
        q = P + (np.stack([noise(P, 30, seed + i) for i in range(3)], -1) - 0.5) * 0.02
        return 1 - np.abs(noise(q, np.array([freq_y * 0.3, freq_y, freq_y * 0.3], np.float32), seed + 5) * 2 - 1)

    fold = creases(70, 410) ** 3 * (0.35 + 0.65 * (1 - smooth(1.54, 1.60, y)) + 0.5 * (1 - smooth(0.02, 0.045, ax)) * (y < 1.60))
    fold = np.clip(fold, 0, 1)

    # the eye opening of a balaclava: a slot across both eyes, its edge rolled
    q = ((ax / 0.064) ** 4 + (np.abs(y - (EYE_Y + 0.0002) - 0.05 * x * x) / 0.0150) ** 4) ** 0.25
    opening = (1 - smooth(0.96, 1.02, q)) * (z > 0.02)
    hem = np.exp(-((q - 1.13) / 0.11) ** 2) * (z > 0.02)

    def knit(colour):
        c = rgb(*colour) * (heather * (0.93 + 0.12 * stitch) * (1 - 0.28 * fold) * (1 + 0.22 * hem))[..., None]
        return c * (0.75 + 0.25 * smooth(1.02, 1.30, q))[..., None]

    def with_eyes(cover, hole, face):
        c = mix(cover, face * brow_shadow[..., None], hole)
        c[eyeball] = eyes[eyeball]
        return c

    def mask_map(cloth_w, path, extra=0):
        smoothness = 0.40 + (0.07 + extra - 0.40) * cloth_w
        smoothness[eyeball] = 0.82
        occl = 1 - 0.25 * fold * cloth_w
        a = np.stack([np.zeros_like(smoothness), occl, np.zeros_like(smoothness), smoothness], -1)
        Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8), 'RGBA').save(path)

    # ---- the skull: printed on the knit from the cheekbones down, then worn and cracked
    print_w = np.zeros_like(x)
    cheek_w = np.where(y > 1.597, 0.050, 0.047 - (1.597 - y) * 0.55)
    face_plate = (1 - smooth(-0.002, 0.002, ax - cheek_w)) * smooth(1.546, 1.550, y) * (1 - smooth(1.690, 1.694, y))
    print_w = face_plate * (z > 0.0)
    # sockets round the eye slot, the nose, the hollow under the cheekbone
    socket = 1 - smooth(0.92, 1.06, np.hypot((ax - 0.030) / 0.029, (y - 1.650) / 0.023))
    nose_w = np.clip((1.636 - y) * 0.52, 0.0015, 0.0135)
    nose = (1 - smooth(-0.0012, 0.0012, ax - nose_w)) * smooth(1.605, 1.608, y) * (1 - smooth(1.634, 1.637, y))
    nose *= smooth(0.0010, 0.0022, ax + (y < 1.606))
    hollow = 1 - smooth(0.0065, 0.0120, seg(ax, y, 0.062, 1.614, 0.040, 1.594))
    mouth_y = 1.578 + 3.2 * x * x
    mouth = (1 - smooth(-0.001, 0.001, ax - 0.031))
    teeth_band = mouth * (1 - smooth(0.0105, 0.012, np.abs(y - mouth_y)))
    gaps = np.minimum(np.abs(((x / 0.0068) % 1.0) - 0.5) * 2, 1)
    gap_line = smooth(0.70, 0.86, gaps) * teeth_band
    bite = (1 - smooth(0.0008, 0.0020, np.abs(y - mouth_y))) * mouth
    jaw = 1 - smooth(0.0008, 0.0022, np.abs(np.abs(y - mouth_y) - 0.0125))
    dark = np.clip(socket + nose + hollow * 0.9 + gap_line + bite + jaw * mouth * 0.8, 0, 1)
    print_w = print_w * (1 - dark)
    # wear: flakes rubbed off in patches, a web of fine cracks, the weave showing through
    cr = 1 - np.abs(noise(P + (noise(P, 120, 420)[..., None] - 0.5) * 0.008, 95, 421) * 2 - 1)
    cracks = smooth(0.90, 0.965, cr) * smooth(0.35, 0.6, noise(P, 28, 422))
    flake = smooth(0.56, 0.70, fbm(P, 75, 423, 3, 0.65)) * smooth(0.40, 0.62, noise(P, 22, 424))
    rubbed = smooth(0.35, 0.75, fbm(P, 30, 425, 3))
    print_w *= np.clip(1 - cracks * 0.95 - flake * 0.85 - rubbed * 0.34 - (1 - stitch) * 0.10, 0, 1)

    for side, name in (('Allied', 'FaceMask_GhostSkull'), ('Enemy', 'FaceMask_EnemyMarauder')):
        cover = knit(KNIT[side])
        ink = rgb(132, 124, 107) * (0.78 + 0.34 * mottle + 0.06 * stitch - 0.25 * fold)[..., None]
        cover = mix(cover, ink, print_w * 0.93)
        face = mix(skin, rgb(34, 30, 27), np.clip((1 - smooth(0.75, 1.35, np.hypot((ax - 0.030) / 0.027, (y - EYE_Y) / 0.014))) * 0.10 + 0.04, 0, 1))
        save(os.path.join(out, 'T_%s.png' % name), with_eyes(cover, opening, face))
        mask_map(1 - opening, os.path.join(out, 'T_%s_Mask.png' % name), 0.0)

    for side in ('Allied', 'Enemy'):
        cover = knit(PLAIN[side])
        cover = mix(cover, rgb(120, 104, 80) * heather[..., None], smooth(0.55, 0.8, fbm(P, 26, 430, 3)) * 0.25)
        save(os.path.join(out, 'T_Face_%s_Plain.png' % side), with_eyes(cover, opening, skin))
        mask_map(1 - opening, os.path.join(out, 'T_Face_%s_Plain_Mask.png' % side))

    # ---- the scarf: wound round the neck and drawn up over the nose, a woven check, long slanting folds
    top = 1.628 - 0.30 * np.clip(ax - 0.02, 0, 0.08) + 0.004 * (noise(P, 45, 440) - 0.5) * 2
    top = np.where(z > 0.0, top, 1.60)
    scarf = 1 - smooth(-0.0015, 0.0015, y - top)
    around = np.arctan2(x, z + 0.04) * 0.095
    slant = y * 0.92 + around * 0.40
    slant2 = y * 0.90 - around * 0.44
    wob = (noise(P, 25, 441) - 0.5) * 0.016
    s1 = np.abs(((slant + wob) / 0.027) % 1.0 - 0.5) * 2
    s2 = np.abs(((slant2 - wob) / 0.041) % 1.0 - 0.5) * 2
    layer = smooth(0.35, 0.65, noise(P, 17, 442))
    drape = s1 + (s2 - s1) * layer
    band = lambda u, period, w: 1 - smooth(w * 0.7, w, np.abs((u / period) % 1.0 - 0.5) * period)
    u1, v1 = around + wob * 0.6, y + wob * 0.6
    check = np.maximum(band(u1, 0.015, 0.0018), band(v1, 0.015, 0.0018))
    threads = 0.5 + 0.25 * np.sin(u1 * 2 * np.pi / 0.0022) + 0.25 * np.sin(v1 * 2 * np.pi / 0.0022)
    lip = np.exp(-((y - top + 0.004) / 0.0035) ** 2)
    for side in ('Allied', 'Enemy'):
        light, deep = SCARF[side]
        c = mix(np.ones_like(P) * rgb(*light), rgb(*deep), check * 0.48)
        c *= ((0.80 + 0.25 * threads + 0.20 * grain) * (0.50 + 0.64 * drape ** 0.7) * (1 + 0.18 * lip))[..., None]
        bare = skin * (1 - 0.3 * np.exp(-((y - top - 0.004) / 0.004) ** 2))[..., None]
        bare = bare * brow_shadow[..., None]
        col = mix(bare, c, scarf)
        col[eyeball] = eyes[eyeball]
        save(os.path.join(out, 'T_Face_%s_Shemagh.png' % side), col)
        mask_map(scarf, os.path.join(out, 'T_Face_%s_Shemagh_Mask.png' % side))

    # relief: the face's own shape softened under cloth, the rib of the knit and its creases; the scarf's folds
    def blend(cloth_w, keep):
        n = nsrc * 2 - 1
        n[..., :2] *= (1 - (1 - keep) * cloth_w)[..., None]
        return n * 0.5 + 0.5

    h = (1 - opening) * ((stitch - 0.5) * 0.00022 + fold * 0.0022 + (grain - 0.5) * 0.0002) + hem * 0.0016
    h = np.where(eyeball, 0, h)
    save(os.path.join(out, 'T_Face_Normal_Knit.png'), height_to_normal(ndimage.gaussian_filter(h, 0.6), P, ids, blend(1 - opening, 0.45)))
    h = scarf * (drape ** 0.6 * 0.0095 + (threads - 0.5) * 0.00035 + lip * 0.0015)
    h = np.where(eyeball, 0, h)
    save(os.path.join(out, 'T_Face_Normal_Shemagh.png'), height_to_normal(ndimage.gaussian_filter(h, 0.6), P, ids, blend(scarf, 0.3)))
    print('head pictures done')
