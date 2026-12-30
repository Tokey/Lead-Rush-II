"""c_wear_diff.png: what lies on a clean floor or runs down a clean wall in the city: wheel paths, burnt rubber, oil, dried water, rust, soot, dirt along an edge,
chips, cracks. Colour with cover in the alpha. py -3 wear.py <folder Textures/City>"""
import sys
import numpy as np, cv2
from paint import fbm, noise, ramp, tile
S = 2048; C = np.zeros((S, S, 4), np.float32); C[..., :3] = (70, 62, 54); r = np.random.default_rng(426)


def put(x, y, w, h, col, a, seed, top=True):
    u, v = np.meshgrid((np.arange(w) + 0.5) / w, (np.arange(h) + 0.5) / h); e = np.minimum(np.minimum(u, 1 - u) * w, np.minimum(v if top else 1, 1 - v) * h); a = np.clip(a, 0, 1) * ramp(3, 26, e.astype(np.float32)); C[y:y + h, x:x + w, :3] = np.broadcast_to(np.asarray(col, np.float32), (h, w, 3)); C[y:y + h, x:x + w, 3] = a
def field(w, h, s): return fbm(h, w, 130, s), fbm(h, w, 34, s + 1), fbm(h, w, 9, s + 2), np.meshgrid((np.arange(w) + 0.5) / w, (np.arange(h) + 0.5) / h)


# 0 wheel path (1.9 x 4 m)
b, m, f, (u, v) = field(512, 1024, 1); a = 0
for c in (0.13, 0.87): d = np.abs(u - c - 0.03 * (np.sin(v * 5 + 1) * 0.5 + b - 0.5)) / 0.062; tread = 0.62 + 0.38 * ((v * 70 + np.where(u > c, 0.5, 0)) % 1 > 0.4); a = np.maximum(a, ramp(1.15, 0.75, d) * tread * ramp(0.30, 0.62, m * 0.6 + b * 0.4) * (0.45 + 0.5 * f))
put(0, 0, 512, 1024, (np.array([46, 41, 36]) * (0.7 + 0.6 * m[..., None])), a * 0.85, 1)
# 1 burnt rubber: two bending lines, thick where it began
b, m, f, (u, v) = field(512, 1024, 11); a = 0
for c in (0.20, 0.74): x = u - c - 0.16 * v ** 2; k = np.repeat(noise(1, 512, 3.2, 12), 1024, 0); a = np.maximum(a, ramp(0.050, 0.036, np.abs(x)) * ramp(1.0, 0.35, v + 0.25 * (m - 0.5)) * ramp(0.02, 0.07, v) * (0.35 + 0.65 * k) * (0.6 + 0.4 * f))
put(512, 0, 512, 1024, (20, 18, 17), a * 0.88, 2)
# 2, 3 oil: pools that were walked and driven through
for i, (x, y, s) in enumerate(((1024, 0, 21), (1536, 0, 31))):
    b, m, f, (u, v) = field(512, 512, s); d = np.hypot((u - 0.5) * (1.0 + 0.5 * i), v - 0.5) / 0.40 + (b - 0.5) * 1.5 + (m - 0.5) * 0.5; pool = ramp(1.0, 0.86, d); old = ramp(1.28, 0.95, d) * 0.45; soak = ramp(0.25, 0.7, f * 0.45 + b * 0.55); a = np.maximum(pool * (0.34 + 0.46 * soak) * ramp(-0.4, 0.9, 1.1 - d * 0.6), old); wetk = ramp(1.05, 0.70, d)[..., None]; col = np.array([24, 21, 18]) * (0.8 + 0.5 * m[..., None]) * wetk + np.array([58, 47, 36]) * (1 - wetk)
    dr = np.zeros((512, 512), np.uint8)
    for _ in range(90): p = r.normal(0, 0.23, 2) + 0.5; q = min(0.02, 0.0025 + 0.002 * r.pareto(1.8)); cv2.circle(dr, (int(p[0] * 512 * 16), int(p[1] * 512 * 16)), int(q * 512 * 16), 220, -1, cv2.LINE_AA, 4)
    dr = dr / 255.0; col = np.where((dr > 0.3)[..., None] & (d >= 0.93)[..., None], (22, 19, 17), col); put(x, y, 512, 512, col, np.maximum(a, dr * 0.8), s)
# 4 dried water: tide lines, pale silt
b, m, f, (u, v) = field(512, 512, 41); d = np.hypot(u - 0.5, (v - 0.5) * 1.25) / 0.42 + (b - 0.5) * 1.3 + (m - 0.5) * 0.25; line = sum(np.exp(-((d - q + 0.02 * (f - 0.5)) / 0.016) ** 2) * k for q, k in ((0.95, 0.75), (0.80, 0.4), (0.66, 0.5), (0.45, 0.3))); silt = ramp(0.95, 0.2, d) * (0.22 + 0.35 * m); put(1024, 512, 512, 512, np.where((line > 0.25)[..., None], (150, 140, 122), np.array([124, 112, 94]) * (0.75 + 0.5 * f[..., None])), np.maximum(line * 0.7, silt), 4)
# 5 rust that ran out of something
b, m, f, (u, v) = field(512, 512, 51); d = np.hypot(u - 0.5, v - 0.5) / 0.40 + (b - 0.5) * 1.6 + (m - 0.5) * 0.6; put(1536, 512, 512, 512, np.array([104, 58, 30]) * (0.65 + 0.7 * m[..., None]), ramp(1.0, 0.3, d) * (0.30 + 0.6 * f), 5)
# 6 soot of a fire
b, m, f, (u, v) = field(512, 512, 61); d = np.hypot(u - 0.5, v - 0.5) / 0.44 + (b - 0.5) * 1.3 + (m - 0.5) * 0.7; ash = ramp(0.62, 0.74, m * 0.6 + f * 0.4) * ramp(0.7, 0.3, d); put(0, 1024, 512, 512, np.array([24, 21, 19]) + ash[..., None] * (96, 90, 84), ramp(1.0, 0.25, d) * (0.72 + 0.28 * f), 6)
# 7 runs down a wall (its upper side is the top)
b, m, f, (u, v) = field(512, 512, 71); th = np.repeat(noise(1, 512, 6, 72) * 0.6 + noise(1, 512, 30, 73) * 0.4, 512, 0); th = cv2.remap(th.astype(np.float32), (u * 512 + (m - 0.5) * 14).astype(np.float32), (v * 512).astype(np.float32), cv2.INTER_LINEAR); ln = 0.25 + 0.9 * np.repeat(noise(1, 512, 34, 74), 512, 0); put(512, 1024, 512, 512, (36, 33, 29), ramp(0.42, 0.66, th) * ramp(ln, ln * 0.3, v) * 0.50 * (0.6 + 0.6 * m), 7, False)
# 8 chips: stones of the concrete show, shadow in them
b, m, f, (u, v) = field(512, 512, 81); a = np.zeros((512, 512), np.float32); sh = a.copy(); deb = tile('concrete_debris', 512, 512, 512, 0.9, 82).mean(-1)
for _ in range(46):
    p = r.normal(0.5, 0.19, 2); q = 0.006 + 0.008 * r.pareto(1.7); q = min(q, 0.055); an = np.arctan2(v - p[1], u - p[0]); d = np.hypot(u - p[0], v - p[1]) / (q * (1 + 0.28 * np.sin(an * 3 + p[0] * 50) + 0.16 * np.sin(an * 7 + p[1] * 90))) + (f - 0.5) * 0.5; on = ramp(1.0, 0.85, d); a = np.maximum(a, on); sh = np.maximum(sh, on * ramp(-0.2, 0.9, (v - p[1]) / q * -1 + d * 0.3))
put(1024, 1024, 512, 512, np.repeat((deb * (0.98 - 0.62 * sh))[..., None], 3, -1) * (1.04, 1.0, 0.92), a * 0.95, 8)
# 9 dust and grit blown together
b, m, f, (u, v) = field(512, 512, 91); d = np.hypot(u - 0.5, v - 0.5) / 0.45 + (b - 0.5) * 1.5; grit = noise(512, 512, 2.4, 92) > 0.93; put(1536, 1024, 512, 512, np.where(grit[..., None], (92, 84, 74), np.array([132, 120, 100]) * (0.8 + 0.4 * f[..., None])), ramp(1.0, 0.25, d) * (0.30 + 0.5 * m) + grit * ramp(0.95, 0.4, d) * 0.5, 9)
# 10, 11 dirt along an edge (the edge is the top)
for i in (0, 1):
    b, m, f, (u, v) = field(1024, 256, 101 + 10 * i); g = v + 0.55 * (b - 0.5) + 0.35 * (m - 0.5); put(0, 1536 + 256 * i, 1024, 256, np.array([66, 58, 47]) * (0.65 + 0.7 * f[..., None]), ramp(0.75, 0.08, g) * (0.5 + 0.45 * f), 10, False)
# 12 cracks with crumbs
b, m, f, (u, v) = field(1024, 512, 121); ck = np.zeros((512, 1024), np.uint8)
def crack(x, y, a, n, w):
    q = [(x, y)]
    for i in range(n):
        a += r.normal(0, 0.42); q.append((q[-1][0] + 13 * np.cos(a), q[-1][1] + 13 * np.sin(a)))
        if w > 1 and r.random() < 0.10: crack(q[-1][0], q[-1][1], a + r.choice((-1, 1)) * r.uniform(0.6, 1.2), int(n * 0.35), w - 1)
    cv2.polylines(ck, [np.round(np.array(q) * 16).astype(np.int32)], False, 255, w, cv2.LINE_AA, 4)
crack(60, 250, 0.05, 66, 3); crack(420, 60, 1.2, 26, 2); ck = ck / 255.0; soft = cv2.GaussianBlur(ck, (0, 0), 5) * 2.2; put(1024, 1536, 1024, 512, np.where((ck > 0.3)[..., None], (22, 19, 17), (88, 78, 64)), np.maximum(ck * 0.95, np.clip(soft, 0, 1) * 0.5 * m), 12)
out = np.clip(C * [1, 1, 1, 255], 0, 255).astype(np.uint8); cv2.imwrite(sys.argv[1] + '/c_wear_diff.png', out[..., [2, 1, 0, 3]])
if len(sys.argv) > 2: g = np.array([120, 116, 110.0]); cv2.imwrite(sys.argv[2], (C[..., :3] * C[..., 3:] + g * (1 - C[..., 3:])).clip(0, 255).astype(np.uint8)[..., ::-1])
