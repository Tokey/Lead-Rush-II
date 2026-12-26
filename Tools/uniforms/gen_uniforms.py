"""The soldiers' pictures, drawn from the SWAT model itself: camouflage at true scale, gear, gloves, boots, goggles, masks.

    py -3 Tools/uniforms/gen_uniforms.py --model <MixamoSwat folder> --out <folder> [--size 4096] [--only body|head]

Every texel knows where it lies on the standing body (bind pose, metres), so a blotch is as large on the sleeve as on the
trousers, runs on across a UV seam, and dirt sits at the knees and elbows of the body rather than of the picture.
The SWAT pictures give the folds, seams and straps; the colour is new. Pictures are named after the material they go to,
so the game's builder and the film loader (-lr2SoldierTry) take them by name. Needs numpy, scipy, Pillow.
"""
import argparse
import os
import sys
import numpy as np
from scipy import ndimage

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import fbx_read
from common import *
from PIL import Image
import head

# parts of the SWAT body, told apart by where they sit on it (see parts())
CLOTH, GEAR, GLOVE, BOOT, SOLE, KNEE, LENS, FRAME, METAL = range(9)


def components(m, sel):
    """Connected pieces of one mesh's triangles (shared vertex with the same UV)."""
    par = {}

    def find(a):
        while par.setdefault(a, a) != a:
            par[a] = par[par[a]]
            a = par[a]
        return a

    keys = [[(int(m.tris[t, j]), round(float(m.uv[t, j, 0]), 4), round(float(m.uv[t, j, 1]), 4)) for j in range(3)] for t in sel]
    for k in keys:
        for o in k[1:]:
            par[find(o)] = find(k[0])
    out = {}
    for t, k in zip(sel, keys):
        out.setdefault(find(k[0]), []).append(t)
    return sorted(out.values(), key=len, reverse=True)


def parts(meshes):
    """Triangles of the body material with a part number per connected piece and what kind of thing the piece is."""
    uv, pos, nrm, tid, kinds = [], [], [], [], []
    for name in ('Soldier_head', 'Soldier_body'):
        m = meshes[name]
        body = m.mat_names.index('Soldier_body1')
        for c in components(m, np.where(m.mats == body)[0]):
            p = m.pos[m.tris[c]].reshape(-1, 3)
            lo, hi = p.min(0), p.max(0)
            cen = (lo + hi) / 2
            kind = GEAR
            u = (m.uv[c].mean(1) % 1).mean(0)
            if name == 'Soldier_head':
                if lo[1] > 1.69 and lo[2] > 0.035 and hi[0] - lo[0] > 0.15:
                    kind = LENS if (u[0] > 0.3 and u[0] < 0.45) else FRAME
                elif abs(u[0] - 0.29) < 0.03 and u[1] < 0.77 and len(c) > 60:
                    kind = FRAME        # the goggle strap round the helmet
            else:
                if abs(cen[0]) > 0.72 and hi[0] - lo[0] > 0.2:
                    kind = GLOVE
                elif hi[1] < 0.03 and len(c) > 100:
                    kind = SOLE
                elif hi[1] < 0.26 and abs(cen[0]) > 0.07:
                    kind = BOOT
                elif 0.40 < lo[1] and hi[1] < 0.58 and lo[2] > 0.0:
                    kind = KNEE
                elif 0.05 < u[0] < 0.19 and 0.38 < u[1] < 0.47:
                    kind = METAL        # the pistol in its holster
            for t in c:
                uv.append(m.uv[t])
                pos.append(m.pos[m.tris[t]])
                nrm.append(m.nrm[t])
                tid.append(len(kinds))
            kinds.append(kind)
    return np.array(uv), np.array(pos), np.array(nrm), np.array(tid), np.array(kinds)


FACTIONS = {
    # sRGB cloth colours armies wear: a temperate woodland-olive print and an arid tan print; their gear to match
    'Uniform_Allied_NavyBlue': dict(
        base=((116, 110, 78), (94, 98, 66)), dark=(60, 68, 44), brown=(86, 66, 46), pale=(150, 142, 108), ink=(48, 46, 34),
        gear=(84, 86, 66), web=(58, 60, 46), glove=(64, 62, 52), palm=(112, 96, 72), boot=(92, 72, 52), knee=(68, 68, 54), seed=11),
    'Uniform_Enemy_DesertCrimson': dict(
        base=((160, 140, 108), (148, 132, 100)), dark=(134, 118, 86), brown=(122, 96, 70), pale=(182, 168, 138), ink=(102, 82, 60),
        gear=(112, 90, 64), web=(88, 70, 50), glove=(96, 78, 56), palm=(132, 112, 84), boot=(134, 108, 76), knee=(110, 92, 68), seed=47),
}


class Body:
    def __init__(self, model, size):
        meshes, self.bones = fbx_read.meshes(os.path.join(model, 'Swat.fbx'))
        uv, pos, nrm, tid, kinds = parts(meshes)
        work = min(2048, size)
        self.size, self.work = size, work
        P, N, ids = raster(work, uv, pos, nrm, tid)
        self.drawn = ids >= 0
        self.ids, self.P, self.N = dilate(ids, ids, P, N)[1:]
        self.kind = kinds[self.ids]
        diff = load(os.path.join(model, 'Materials', 'Soldier_Body_diffuse.png'), work)
        self.lum = diff @ np.array([0.3, 0.59, 0.11], np.float32)
        # the SWAT picture's blue is its cloth: everything else on a cloth piece is a strap or a buckle
        warm = diff[..., 2] - diff[..., 0]
        self.blue = smooth(0.02, 0.07, warm)
        cloth_piece = ndimage.mean(self.blue * self.drawn, self.ids, np.arange(len(kinds))) / np.maximum(
            ndimage.mean(self.drawn.astype(float), self.ids, np.arange(len(kinds))), 1e-3)
        kinds = np.where((cloth_piece > 0.35) & (kinds == GEAR), CLOTH, kinds)
        self.kind = kinds[self.ids]
        self.blue = np.where(self.kind == CLOTH, self.blue, 0)
        self.wipe_lettering()
        self.normal_src = load(os.path.join(model, 'Materials', 'Soldier_Body_normal.png'), work)

    def wipe_lettering(self):
        """The police lettering on the back and the chest placard become plain loop fabric."""
        n = self.work
        for u0, u1, v0, v1 in ((0.747, 0.801, 0.612, 0.784), (0.482, 0.530, 0.654, 0.718)):
            y0, y1, x0, x1 = int((1 - v1) * n), int((1 - v0) * n), int(u0 * n), int(u1 * n)
            box = self.lum[y0:y1, x0:x1]
            box[:] = np.median(box) * (0.95 + 0.1 * noise(self.P[y0:y1, x0:x1], 700, 5))

    def relative_light(self, sel):
        """The SWAT picture's own painted folds, seams and pockets as a factor round 1, judged piece by piece."""
        n = int(self.ids.max()) + 1
        idx = np.arange(n)
        med = np.array(ndimage.median(self.lum, np.where(sel, self.ids, -1), idx), np.float32)
        med = np.nan_to_num(med, nan=0.2)
        return np.clip((self.lum + 0.01) / (med[self.ids] + 0.01), 0.25, 2.6)

    # ---------- the print ----------
    def camo_fields(self, seed):
        """Smooth fields of the print at the working size; they are cut at the full size, so every edge is sharp."""
        P = self.P * np.array([1.0, 1.55, 1.0], np.float32)     # printed patterns run sideways
        warp = np.stack([noise(P, 34, seed + i) - 0.5 for i in (1, 2, 3)], -1) * 0.034
        fine = np.stack([noise(P, 110, seed + i) - 0.5 for i in (4, 5, 6)], -1) * 0.008
        Q = P + warp + fine
        return dict(
            under=noise(Q, 7, seed + 10) * 0.75 + noise(Q, 19, seed + 11) * 0.25,
            dark=fbm(Q, 17, seed + 20, 3, 0.55),
            brown=fbm(Q, 22, seed + 30, 3, 0.55),
            pale=fbm(Q, 44, seed + 40, 2, 0.6),
            ink=fbm(Q, 68, seed + 50, 2, 0.6),
        )

    def camo(self, col, fields, size):
        """The printed cloth at the output size: (indices of the cloth texels, their colours)."""
        at = np.flatnonzero(resize(np.where(self.kind == CLOTH, self.blue, 0).astype(np.float32), size) > 0)
        f = {k: resize(v, size).reshape(-1)[at] for k, v in fields.items()}
        # threads take the ink unevenly: a jitter of a millimetre or two on every edge
        P = resize(self.P, size).reshape(-1, 3)[at]
        weave = (noise(P, 420, col['seed'] + 60) - 0.5) * 0.035
        weave += (noise(P, 1100, col['seed'] + 61) - 0.5) * 0.025

        def cut(name, share, soft=0.004):
            t = np.quantile(f[name][::31], 1 - share)
            return smooth(t - soft, t + soft, f[name] + weave)

        under = smooth(-0.07, 0.07, f['under'] - np.median(f['under'][::31]))
        out = mix(np.ones((len(at), 1), np.float32) * rgb(*col['base'][0]), rgb(*col['base'][1]), under)
        del under
        for name, share in (('dark', 0.24), ('brown', 0.17), ('pale', 0.09), ('ink', 0.055)):
            out += (rgb(*col[name]) - out) * cut(name, share)[:, None]
        return at, out

    # ---------- wear ----------
    def near(self, centre, radius, mirror=True):
        p = self.P.copy()
        if mirror:
            p[..., 0] = np.abs(p[..., 0])
        d = np.linalg.norm(p - np.array(centre, np.float32), axis=-1)
        return 1 - smooth(radius * 0.35, radius, d)

    def dirt_fields(self):
        P = self.P
        y = P[..., 1]
        ax = np.abs(P[..., 0])
        patch = smooth(0.34, 0.72, fbm(P, 9, 101, 3, 0.6))
        fine = fbm(P, 60, 102, 3, 0.6)
        knees = self.near((0.096, 0.50, 0.07), 0.15)
        elbows = self.near((0.46, 1.43, -0.09), 0.11)
        cuffs = smooth(0.66, 0.72, ax) * (y > 1.3) + (1 - smooth(0.2, 0.32, y)) * (y > 0.17)
        ground = np.exp(-np.maximum(y, 0) / 0.33)
        seat = self.near((0.08, 0.90, -0.14), 0.16)
        dust = np.clip((knees * 0.85 + elbows * 0.65 + cuffs * 0.55 + ground * 0.6 + seat * 0.35) * (0.45 + 0.75 * patch)
                       + patch * 0.10, 0, 1) * (0.55 + 0.9 * fine)
        grime = np.clip((knees * 0.5 + elbows * 0.5 + cuffs * 0.55 + self.near((0.07, 1.46, 0.0), 0.11) * 0.5)
                        * smooth(0.35, 0.75, fbm(P, 24, 103, 3)), 0, 1)
        return np.clip(dust, 0, 1), grime

    def blood_field(self):
        """A few dried spatters: drops thick at their middle, a smear where a hand wiped."""
        P = self.P
        out = np.zeros(P.shape[:2], np.float32)
        for centre, r, amount in (((0.11, 0.66, 0.09), 0.065, 0.8), ((-0.52, 1.43, -0.03), 0.05, 0.6)):
            m = 1 - smooth(r * 0.3, r, np.linalg.norm(P - np.array(centre, np.float32), axis=-1))
            drops = smooth(0.66, 0.74, noise(P, 150, 201)) * 0.9 + smooth(0.62, 0.72, noise(P, 62, 202))
            soak = smooth(0.52, 0.70, fbm(P, 30, 203, 3)) * smooth(0.45, 0.9, m)
            out = np.maximum(out, np.clip(drops * smooth(0.0, 0.35, m) + soak, 0, 1) * amount)
        return out

    # ---------- relief ----------
    def relief(self):
        """Heights in metres added to the model's own normal picture: folds at the joints, glove and boot build."""
        P, N = self.P, self.N
        h = np.zeros(P.shape[:2], np.float32)
        cloth = (self.kind == CLOTH).astype(np.float32) * self.blue
        ax = np.abs(P[..., 0])
        arm = (ax > 0.2) & (P[..., 1] > 1.3)

        def ridges(axis_freq, seed):
            # long across the limb, short along it: the folds of a bent sleeve or trouser leg
            f = np.where(arm[..., None], np.array([axis_freq, axis_freq * 0.28, axis_freq * 0.28], np.float32),
                         np.array([axis_freq * 0.28, axis_freq, axis_freq * 0.28], np.float32))
            q = P + (np.stack([noise(P, 14, seed + i) for i in range(3)], -1) - 0.5) * 0.035
            v = noise(q * f, 1.0, seed + 9)
            return 1 - np.abs(v * 2 - 1)

        joints = (self.near((0.46, 1.446, -0.055), 0.14) + self.near((0.096, 0.50, -0.02), 0.19) * 0.9
                  + self.near((0.70, 1.446, -0.055), 0.09) * 0.8 + self.near((0.096, 0.21, -0.02), 0.13)
                  + self.near((0.09, 0.90, 0.02), 0.17) * 0.8 + self.near((0.19, 1.40, -0.05), 0.12) * 0.8)
        joints = np.clip(joints, 0, 1)
        h += cloth * (ridges(34, 301) ** 2) * 0.0075 * joints
        h += cloth * (ridges(15, 311) ** 2) * 0.0035 * (0.35 + 0.65 * joints)
        h += cloth * (noise(P, 85, 321) - 0.5) * 0.0009

        # webbing and Cordura: a coarse grain
        gear = ((self.kind == GEAR) | (self.kind == KNEE)).astype(np.float32)
        h += gear * ((noise(P, 620, 331) - 0.5) * 0.00045 + (noise(P, 55, 332) - 0.5) * 0.0012)
        g = self.glove_masks()
        gl = (self.kind == GLOVE).astype(np.float32)
        h += gl * (g['pad'] * 0.0024 + g['seam'] * g['dash'] * 0.0006 - g['seam'] * 0.0007 - g['crease'] * 0.0010 + g['cuff'] * 0.0012
                   + g['rib'] * g['cuff'] * 0.0006 + g['strap'] * 0.0010 + (noise(P, 700, 341) - 0.5) * 0.00025)
        boot = (self.kind == BOOT).astype(np.float32)
        b = self.boot_masks()
        h += boot * (b['welt'] * 0.0022 - b['stitch'] * 0.0006 + b['toe'] * 0.0010 + (noise(P, 420, 351) - 0.5) * 0.0004)
        h += (self.kind == SOLE) * smooth(0.45, 0.55, noise(P, 75, 361)) * 0.0022
        return ndimage.gaussian_filter(h, 0.7)

    def glove_masks(self):
        if hasattr(self, '_glove'):
            return self._glove
        P = self.P.copy()
        side = np.sign(P[..., 0])
        P[..., 0] = np.abs(P[..., 0])
        x, y, z = P[..., 0], P[..., 1], P[..., 2]
        ny = self.N[..., 1]
        bone = lambda n: np.abs(self.bones.get('RightHand' + n, np.zeros(3))).astype(np.float32) * np.array([1, 1, 1], np.float32)
        back = smooth(-0.05, 0.25, ny)
        pad = np.zeros_like(x)
        crease = np.zeros_like(x)
        for finger in ('Index', 'Middle', 'Ring', 'Pinky'):
            k = self.bones['RightHand%s1' % finger]
            d = np.sqrt(((x - abs(k[0]) - 0.004) / 0.014) ** 2 + ((z - k[2]) / 0.0105) ** 2)
            pad = np.maximum(pad, 1 - smooth(0.75, 1.0, d))
            for j in (2, 3):
                jx = abs(self.bones['RightHand%s%d' % (finger, j)][0])
                zk = self.bones['RightHand%s%d' % (finger, j)][2]
                crease = np.maximum(crease, (1 - smooth(0.0008, 0.003, np.abs(x - jx))) * (1 - smooth(0.010, 0.013, np.abs(z - zk))))
        pad *= back
        # seams: where the back panel meets the palm, round the knuckle guard, and across the back of the hand
        seam = 1 - smooth(0.05, 0.16, np.abs(ny + 0.05))
        d_pad = ndimage.binary_dilation(pad > 0.5, iterations=4) ^ ndimage.binary_dilation(pad > 0.5, iterations=2)
        seam = np.maximum(seam, ndimage.gaussian_filter(d_pad.astype(np.float32), 0.8))
        seam = np.maximum(seam, (1 - smooth(0.0008, 0.0024, np.abs(x - 0.792 - (z + 0.055) * 0.25))) * back)
        cuff = 1 - smooth(0.752, 0.758, x)
        rib = 0.5 + 0.5 * np.sin(z * 1900 + y * 1900)
        strap = (1 - smooth(0.008, 0.010, np.abs(x - 0.742)))
        seam = np.maximum(seam, 1 - smooth(0.0007, 0.002, np.abs(np.abs(x - 0.742) - 0.0075)))
        dash = smooth(0.25, 0.6, np.abs(np.sin((x + z + y) * 1300)))
        self._glove = dict(back=back, pad=pad, crease=crease, seam=seam, cuff=cuff, rib=rib, strap=strap, dash=dash,
                           tip=smooth(0.915, 0.95, x))
        return self._glove

    def boot_masks(self):
        P = self.P
        y, z = P[..., 1], P[..., 2]
        toe = smooth(0.105, 0.112, z) * (1 - smooth(0.075, 0.09, y))
        heel = (1 - smooth(-0.062, -0.055, z)) * (1 - smooth(0.085, 0.10, y))
        welt = 1 - smooth(0.004, 0.007, np.abs(y - 0.033))
        line = np.maximum(1 - smooth(0.0007, 0.002, np.abs(z - 0.102)) * 1.0, 0)
        line = line * (y < 0.09) + (1 - smooth(0.0007, 0.002, np.abs(y - 0.043)))
        line = np.maximum(line, (1 - smooth(0.0007, 0.002, np.abs(y - 0.17))))
        return dict(toe=toe, heel=heel, welt=welt, stitch=np.clip(line, 0, 1) * smooth(0.2, 0.6, np.abs(np.sin((P[..., 0] + z) * 1100))))

    # ---------- the pictures ----------
    def paint(self, name, col, out):
        S = self.size
        seed = col['seed']
        P = self.P
        kind = self.kind
        fields = self.camo_fields(seed)
        cloth = self.camo(col, fields, S)

        # ---- everything but the print, at the working size ----
        light = self.relative_light(self.drawn)
        img = np.zeros(P.shape, np.float32)
        rough = np.zeros(P.shape[:2], np.float32) + 0.16        # smoothness
        metal = np.zeros(P.shape[:2], np.float32)
        detail = np.zeros(P.shape[:2], np.float32)
        ao = np.ones(P.shape[:2], np.float32)
        grain = noise(P, 800, seed + 70)
        mottle = fbm(P, 22, seed + 71, 3, 0.6)

        def put(sel, colour, shade=1.0):
            img[sel] = (colour * np.asarray(shade, np.float32)[..., None])[sel] if np.ndim(shade) else (colour * shade)[sel]

        ones = np.ones_like(img)
        # gear: Cordura of one colour, the SWAT picture's pockets, loops and buckles showing as light and shade
        g = mix(ones * rgb(*col['gear']), rgb(*col['web']), smooth(0.45, 0.6, fbm(P, 6, seed + 72, 2)))
        gshade = np.clip(light, 0.45, 1.9) ** 0.75 * (0.86 + 0.28 * grain) * (0.85 + 0.30 * mottle)
        rubbed = smooth(1.35, 2.1, light) * smooth(0.4, 0.7, fbm(P, 45, seed + 73, 3))
        g = mix(g * gshade[..., None], rgb(*col['gear']) * 1.55, rubbed * 0.7)
        put(kind == GEAR, g)
        detail[kind == GEAR] = 1
        rough[kind == GEAR] = 0.2

        # gloves: nylon back, suede palm and fingertips, hard knuckle guard, stitched seams, ribbed cuff and strap
        m = self.glove_masks()
        gl = mix(ones * rgb(*col['palm']), rgb(*col['glove']), m['back'])
        gl = mix(gl, rgb(*col['palm']) * 1.05, m['tip'] * 0.8)
        gl = mix(gl, rgb(*col['glove']) * 0.62, m['pad'])
        gl = mix(gl, rgb(*col['glove']) * 0.75, m['cuff'] * (0.55 + 0.45 * m['rib']))
        gl = mix(gl, rgb(*col['web']) * 1.05, m['strap'])
        gl = mix(gl, rgb(*col['glove']) * 0.45, m['crease'] * 0.6)
        gl = mix(gl, rgb(*col['glove']) * 0.45, m['seam'] * 0.8)
        gl = mix(gl, rgb(*col['palm']) * 1.45, m['seam'] * m['dash'] * 0.85)      # the thread shows, close to the eye
        gl *= (np.clip(light, 0.6, 1.5) ** 0.35 * (0.84 + 0.32 * mottle) * (0.9 + 0.2 * grain))[..., None]
        put(kind == GLOVE, gl)
        rough[kind == GLOVE] = (0.14 + m['pad'] * 0.28 + (m['back'] - 0.5) * 0.08 + (mottle - 0.5) * 0.12)[kind == GLOVE]

        # boots: oiled suede leather, darker scuffed toe and heel, a stitched welt, a near black sole
        b = self.boot_masks()
        bt = ones * rgb(*col['boot']) * (0.72 + 0.56 * fbm(P, 55, seed + 71, 3))[..., None]      # suede darkens in patches with use
        bt *= (np.clip(light, 0.45, 1.8) ** 0.55 * (0.72 + 0.56 * mottle) * (0.9 + 0.2 * grain))[..., None]
        bt = mix(bt, rgb(*col['boot']) * 0.6, np.maximum(b['toe'], b['heel']))
        bt = mix(bt, rgb(34, 29, 24), b['welt'])
        bt = mix(bt, rgb(*col['boot']) * 0.45, b['stitch'])
        put(kind == BOOT, bt)
        # the toe hardly smoother than the rest: in shade a smooth toe mirrors the blue sky and reads as a grey, unpainted patch
        rough[kind == BOOT] = (0.20 + b['toe'] * 0.02 + (mottle - 0.5) * 0.16)[kind == BOOT]
        put(kind == SOLE, ones * rgb(28, 25, 22) * (0.8 + 0.4 * grain)[..., None])
        rough[kind == SOLE] = 0.12

        # knee pads: a hard shell scuffed pale where it meets the ground
        scuff = smooth(0.48, 0.72, fbm(P * np.array([1, 2.6, 1], np.float32), 38, seed + 74, 3)) * smooth(0.02, 0.06, P[..., 2])
        kn = mix(ones * rgb(*col['knee']) * np.clip(light, 0.6, 1.6)[..., None] ** 0.6, rgb(150, 138, 116), scuff * 0.55)
        put(kind == KNEE, kn)
        rough[kind == KNEE] = 0.3

        # goggles: a dark mirrored lens that takes the sky, in a matte rubber frame
        # smoked, barely tinted and filmed with dust: a clean blue mirror read as a toy
        put(kind == LENS, ones * rgb(66, 66, 68) * (0.92 + 0.16 * mottle)[..., None])
        rough[kind == LENS] = (0.87 - smooth(0.45, 0.8, fbm(P, 90, seed + 75, 3)) * 0.3)[kind == LENS]
        metal[kind == LENS] = 0.7
        put(kind == FRAME, ones * rgb(44, 44, 40) * (np.clip(light, 0.6, 1.6) ** 0.5 * (0.85 + 0.3 * grain))[..., None])
        rough[kind == FRAME] = 0.3
        put(kind == METAL, ones * rgb(52, 52, 54) * np.clip(light, 0.4, 2.2)[..., None])
        rough[kind == METAL] = 0.45
        metal[kind == METAL] = 0.6

        # ---- the cloth: print under the SWAT picture's folds and seams; its straps stay webbing ----
        fold = np.clip(self.relative_light(self.drawn & (self.blue > 0.6)), 0.55, 1.55) ** 0.55
        cloth_w = np.where(kind == CLOTH, self.blue, 0)
        strap = ones * rgb(*col['web']) * (np.clip(light * 2.2, 0.6, 1.5) * (0.85 + 0.3 * grain))[..., None]
        put(kind == CLOTH, strap)
        rough[kind == CLOTH] = 0.15
        detail[kind == CLOTH] = 1

        # ---- wear ----
        dust, grime = self.dirt_fields()
        blood = self.blood_field()
        big = lambda a, order=1: resize(a, S, order)
        cw = big(cloth_w)
        out_img = big(img)
        at, printed = cloth
        printed = printed * big(fold * (0.93 + 0.14 * mottle)).reshape(-1)[at][:, None]
        flat = out_img.reshape(-1, 3)
        flat[at] += (printed - flat[at]) * cw.reshape(-1)[at][:, None]
        del printed
        hard = big(((kind == LENS) | (kind == METAL)).astype(np.float32))
        dcol = rgb(142, 122, 94) if 'Enemy' not in name else rgb(172, 152, 122)
        fleck = noise(resize(P, S), 260, seed + 80)
        # less on the boots, or the dust paints them one pale clay colour, sole and leather alike
        boots = big(((kind == BOOT) | (kind == SOLE)).astype(np.float32))
        d = big(dust) * (0.75 + 0.5 * fleck) * (1 - hard * 0.75) * (1 - boots * 0.45)
        shade = big(np.clip(light, 0.6, 1.4) ** 0.4)
        out_img = mix(out_img, dcol * shade[..., None], np.clip(d * 0.55, 0, 0.6))
        gr = big(grime) * (1 - hard)
        out_img *= (1 - gr * 0.24)[..., None]
        bl = big(blood) * (1 - hard)
        out_img = mix(out_img, rgb(70, 26, 18), bl * 0.82)
        rough_big = big(rough)
        rough_big = rough_big * (1 - d * 0.5) + 0.05 * d * 0.5 + bl * 0.18 + gr * 0.08
        # occlusion in the cloth's folds and between pouches
        ao = np.clip(0.55 + 0.45 * np.minimum(light, 1.0), 0.55, 1)
        save(os.path.join(out, 'T_%s.png' % name), out_img)
        mask = np.stack([big(metal), big(ao), big(detail * (1 - (kind == GEAR) * 0.3)), rough_big], -1)
        ms = min(S, 2048)
        mask = np.stack([resize(mask[..., i], ms) for i in range(4)], -1)
        Image.fromarray((np.clip(mask, 0, 1) * 255 + 0.5).astype(np.uint8), 'RGBA').save(os.path.join(out, 'T_%s_Mask.png' % name))
        # what a soldier sends back: the brightest tenth of the uniform's linear albedo, for the light builder
        sel = big(self.drawn.astype(np.float32), 0) > 0.5
        lin = (out_img[sel][::11] ** 2.2) @ np.array([0.2126, 0.7152, 0.0722], np.float32)
        print('%s: linear albedo median %.3f, 90th %.3f' % (name, np.median(lin), np.quantile(lin, 0.9)))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--model', required=True, help='Assets/KinemationDemo/Meshes/Character/MixamoSwat')
    ap.add_argument('--out', required=True)
    ap.add_argument('--size', type=int, default=4096)
    ap.add_argument('--only', default='')
    a = ap.parse_args()
    os.makedirs(a.out, exist_ok=True)
    if a.only in ('', 'body'):
        body = Body(a.model, a.size)
        for name, col in FACTIONS.items():
            body.paint(name, col, a.out)
        normal = height_to_normal(body.relief(), body.P, body.ids, body.normal_src)
        save(os.path.join(a.out, 'T_Uniform_Normal.png'), resize(normal, min(a.size, 4096)))
    if a.only in ('', 'head'):
        head.paint(a.model, a.out, min(a.size, 2048))


if __name__ == '__main__':
    main()
