"""pack_models.py <city_dl> <texture folder> <models.bytes>
B426 lane B, round 2: CC0 furniture and small things of Poly Haven (https://polyhaven.com/license) for the rooms and the station of Manhattan.
glTF (1k) -> fewer triangles (edges that cost least go first, seams stay whole) -> two sheets goods_* (4 x 2 cells of 1024) and wares_* (4 x 4 of 512) and
one file. File: 'LR2M', int count; per model: name (32 bytes), sheet (int), corners, indices (int), size and middle of its box (6 floats);
corners of 20 bytes: position 3 x int16 of the half box, pad, normal 4 x int8, tangent 4 x int8, uv 2 x uint16; indices uint16. Unity's axes, metres, foot at y 0."""
import sys, os, json, struct, heapq
import numpy as np
from PIL import Image
SRC, TEX, OUT = sys.argv[1:4]
# name, model, sheet, cell, triangles, scale, nodes (part of the name) or None
A, B = 0, 1
LIST = [('desk', 'metal_office_desk', A, 0, 1600, .85), ('sofa', 'sofa_02', A, 1, 1900, 1.08), ('bed', 'vintage_day_bed', A, 2, 1700, 1), ('stove', 'electric_stove', A, 3, 1500, 1),
        ('cupboard', 'painted_wooden_cabinet', A, 4, 1100, .8), ('dresser', 'painted_wooden_cabinet_02', A, 5, 966, .66), ('rack', 'worn_metal_rack', A, 6, 1300, 1), ('carton', 'cardboard_box_01', A, 7, 420, 1),
        ('shelf', 'Shelf_01', B, 0, 182, 1), ('table', 'painted_wooden_table', B, 1, 500, .8), ('chair', 'painted_wooden_chair_02', B, 2, 700, .74), ('plastic', 'plastic_monobloc_chair_01', B, 3, 900, 1),
        ('crate', 'old_military_crate', B, 4, 900, 1), ('open', 'old_military_crate', B, 4, 900, 1), ('ammo', 'ammo_box', B, 5, 500, 1), ('jerrycan', 'metal_jerrycan_green', B, 6, 800, 1), ('tv', 'television_02', B, 7, 700, 1.15),
        ('food', 'long_life_food', B, 8, 1100, 1), ('can', 'can_rusted', B, 9, 220, 1), ('trash', 'trashbag', B, 10, 700, 1.15), ('register', 'CashRegister_01', B, 11, 1500, .8),
        ('stool', 'metal_stool_02', B, 12, 700, 1.05), ('bottle', 'multi_cleaner_5_litre', B, 13, 400, 1), ('suitcase', 'vintage_suitcase', B, 14, 900, .8)]
DT = {5121: np.uint8, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}; NC = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}

def load(d):
    g = json.load(open(d + '/model.gltf')); buf = [open(d + '/' + b['uri'], 'rb').read() for b in g['buffers']]
    def acc(i):
        a = g['accessors'][i]; v = g['bufferViews'][a['bufferView']]; t = DT[a['componentType']]; n = NC[a['type']]; o = v.get('byteOffset', 0) + a.get('byteOffset', 0); s = v.get('byteStride', 0) or n * t().itemsize
        raw = np.frombuffer(buf[v['buffer']], np.uint8, s * (a['count'] - 1) + n * t().itemsize, o); k = np.arange(a['count'])[:, None] * s + np.arange(n * t().itemsize)[None]
        return raw[k].copy().view(t).reshape(a['count'], n)
    P, N, U, F, M = [], [], [], [], []; base = 0
    def mat(n):
        if 'matrix' in n: return np.array(n['matrix'], float).reshape(4, 4).T
        m = np.eye(4); x, y, z, w = n.get('rotation', [0, 0, 0, 1]); s = n.get('scale', [1, 1, 1])
        m[:3, :3] = np.array([[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)], [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)], [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]]) * np.array(s); m[:3, 3] = n.get('translation', [0, 0, 0]); return m
    def walk(i, up):
        nonlocal base
        n = g['nodes'][i]; m = up @ mat(n)
        if 'mesh' in n:
            for p in g['meshes'][n['mesh']]['primitives']:
                a = p['attributes']; v = acc(a['POSITION']).astype(float); P.append(v @ m[:3, :3].T + m[:3, 3]); q = acc(a['NORMAL']).astype(float) @ np.linalg.inv(m[:3, :3]); N.append(q / np.maximum(1e-9, np.linalg.norm(q, axis=1, keepdims=True)))
                U.append(acc(a['TEXCOORD_0']).astype(float)); f = acc(p['indices']).reshape(-1, 3).astype(int) + base; F.append(f if np.linalg.det(m[:3, :3]) > 0 else f[:, ::-1]); M.extend([p.get('material', 0)] * len(f)); base += len(v)
        for c in n.get('children', []): walk(c, m)
    for r in g['scenes'][g.get('scene', 0)]['nodes']: walk(r, np.eye(4))
    return g, np.vstack(P), np.vstack(N), np.vstack(U), np.vstack(F), np.array(M)

def simplify(P, W, F, want):
    """P positions, W wedge -> position, F wedge triangles. Collapses p into q; returns the triangles that are left."""
    T = [list(t) for t in F]; live = [True] * len(T); at = [set() for _ in P]
    Q = np.zeros((len(P), 4, 4))
    def plane(t):
        a, b, c = (P[W[k]] for k in t); n = np.cross(b - a, c - a); l = np.linalg.norm(n); return (n / l if l > 1e-14 else n * 0), l * .5, a
    edges = {}
    for i, t in enumerate(T):
        p = [W[k] for k in t]
        if len(set(p)) < 3: live[i] = False; continue
        n, ar, a = plane(t); v = np.append(n, -n @ a); K = np.outer(v, v) * ar
        for k in p: at[k].add(i); Q[k] += K
        for k in range(3): e = (min(p[k], p[k-2]), max(p[k], p[k-2])); edges.setdefault(e, []).append(i)
    for (a, b), l in edges.items():         # open edges hold their line
        if len(l) != 1: continue
        n, ar, _ = plane(T[l[0]]); d = P[b] - P[a]; m = np.cross(d, n); q = np.linalg.norm(m)
        if q < 1e-12: continue
        m /= q; v = np.append(m, -m @ P[a]); K = np.outer(v, v) * (d @ d) * 4; Q[a] += K; Q[b] += K
    n = sum(live); ver = [0] * len(P); heap = []
    size = np.ptp(P, axis=0).max()
    def cost(p, q): v = np.append(P[q], 1); return v @ (Q[p] + Q[q]) @ v + 1e-9 * size * np.sum((P[p] - P[q]) ** 2)
    def push(p):
        nb = {W[k] for i in at[p] for k in T[i]} - {p}
        for q in nb: heapq.heappush(heap, (cost(p, q), p, q, ver[p], ver[q])); heapq.heappush(heap, (cost(q, p), q, p, ver[q], ver[p]))
    for (a, b) in edges: heapq.heappush(heap, (cost(a, b), a, b, 0, 0)); heapq.heappush(heap, (cost(b, a), b, a, 0, 0))
    while n > want and heap:
        c, p, q, vp, vq = heapq.heappop(heap)
        if ver[p] != vp or ver[q] != vq or not at[p]: continue
        both = [i for i in at[p] if any(W[k] == q for k in T[i])]
        if not both: continue
        to = {}
        for i in both:
            w = next(k for k in T[i] if W[k] == p); to[w] = next(k for k in T[i] if W[k] == q)
        rest = [i for i in at[p] if i not in both]; ok = True
        for i in rest:
            t = T[i]; k = next(j for j in range(3) if W[t[j]] == p)
            if t[k] not in to: ok = False; break
            a, _, _ = plane(t); u = list(t); u[k] = to[t[k]]; b, l, _ = plane(u)
            if l < 1e-13 or a @ b < .3: ok = False; break
        if not ok: continue
        for i in both:
            live[i] = False; n -= 1
            for k in {W[k] for k in T[i]}: at[k].discard(i)
        for i in rest:
            t = T[i]; k = next(j for j in range(3) if W[t[j]] == p); t[k] = to[t[k]]; at[q].add(i)
        at[p] = set(); Q[q] += Q[p]; ver[p] += 1; ver[q] += 1; push(q)
    return np.array([t for t, l in zip(T, live) if l])

SH = [('goods', 4096, 2048, 1024), ('wares', 2048, 2048, 512)]
img = [[Image.new('RGB', (w, h), c) for c in ((90, 84, 76), (128, 128, 255), (255, 200, 0))] for _, w, h, _ in SH]
out = b''
for name, model, sh, cell, want, scale in LIST:
    d = f'{SRC}/r2b_m_{model}'; g, P, N, U, F, M = load(d); mats = g['materials']
    keep = [i for i, m in enumerate(mats) if m.get('alphaMode') != 'BLEND']; f = F[np.isin(M, keep)]
    if model == 'vintage_suitcase': first = min(M); f = F[M == first]         # one of the two
    if model == 'old_military_crate': f = f[(P[f].mean(1)[:, 0] < P[f][..., 0].mean()) == (name == 'crate')]      # two stand side by side
    used = np.unique(f); re = np.full(len(P), -1); re[used] = np.arange(len(used)); P, N, U, f = P[used], N[used], U[used], re[f]
    if model == 'vintage_suitcase': keep = [first]
    lo = P.min(0); hi = P.max(0); P = (P - [(lo[0] + hi[0]) / 2, lo[1], (lo[2] + hi[2]) / 2]) * scale
    P[:, 0] *= -1; N[:, 0] *= -1                                  # to Unity's left hand, corners the other way round
    f = f[:, ::-1]
    key = np.round(np.hstack([P * 20000, U * 8192, N * 20])).astype(np.int64); _, fi, inv = np.unique(key, axis=0, return_index=True, return_inverse=True); inv = inv.ravel(); P, N, U, f = P[fi], N[fi], U[fi], inv[f]
    _, pi, W = np.unique(np.round(P * 20000).astype(np.int64), axis=0, return_index=True, return_inverse=True); W = W.ravel(); was = len(f)
    f = simplify(P[pi], W, f, want) if len(f) > want else f
    used = np.unique(f); re = np.full(len(P), -1); re[used] = np.arange(len(used)); P, N, U, f = P[used], N[used], U[used], re[f]
    U = U - np.floor(U.min(0) + 1e-4)
    if name == 'register': U = U - np.floor(U * .9999)
    if U.max() > 1.02: print('  ! uv over 1', name, U.max(0))
    # tangents, by the picture's own directions
    uv = np.c_[U[:, 0], 1 - U[:, 1]]; e1, e2 = P[f[:, 1]] - P[f[:, 0]], P[f[:, 2]] - P[f[:, 0]]; a, b = uv[f[:, 1]] - uv[f[:, 0]], uv[f[:, 2]] - uv[f[:, 0]]; det = a[:, 0] * b[:, 1] - a[:, 1] * b[:, 0]; sg = np.where(det < 0, -1, 1)[:, None]
    tu = (e1 * b[:, 1:] - e2 * a[:, 1:]) * sg; tv = (e2 * a[:, :1] - e1 * b[:, :1]) * sg; TU = np.zeros_like(P); TV = np.zeros_like(P)
    for k in range(3): np.add.at(TU, f[:, k], tu); np.add.at(TV, f[:, k], tv)
    TU -= N * np.sum(N * TU, 1, keepdims=True); TU /= np.maximum(1e-12, np.linalg.norm(TU, axis=1, keepdims=True)); w = np.where(np.sum(np.cross(N, TU) * TV, 1) < 0, -1, 1)
    # the pictures
    nm, sw, shh, c = SH[sh]; cx, cy = cell % (sw // c) * c, cell // (sw // c) * c
    m = mats[keep[0]]; tex = lambda r: Image.open(f"{d}/{g['images'][g['textures'][r['index']]['source']]['uri']}").convert('RGB').resize((c, c), Image.LANCZOS)
    pb = m['pbrMetallicRoughness']; img[sh][0].paste(tex(pb['baseColorTexture']), (cx, cy)); img[sh][1].paste(tex(m['normalTexture']), (cx, cy)); img[sh][2].paste(tex(pb['metallicRoughnessTexture']), (cx, cy))
    U = np.clip(U, .002, .998); uv = np.c_[(cx + U[:, 0] * c) / sw, 1 - (cy + U[:, 1] * c) / shh]
    lo, hi = P.min(0), P.max(0); mid = (lo + hi) / 2; half = np.maximum(1e-4, (hi - lo) / 2)
    v = np.zeros(len(P), dtype=[('p', '<i2', 4), ('n', 'i1', 4), ('t', 'i1', 4), ('u', '<u2', 2)]); v['p'][:, :3] = np.round((P - mid) / half * 32767); v['n'][:, :3] = np.round(N * 127); v['t'][:, :3] = np.round(TU * 127); v['t'][:, 3] = w * 127; v['u'] = np.round(uv * 65535)
    out += name.encode().ljust(32, b'\0') + struct.pack('<iii6f', sh, len(P), f.size, *half * 2, *mid) + v.tobytes() + f.astype('<u2').tobytes()
    print(f'{name:10s} {was:6d} -> {len(f):5d} triangles, {len(P):5d} corners, {np.round(half * 2, 2)}')
open(OUT, 'wb').write(b'LR2M' + struct.pack('<i', len(LIST)) + out); print(os.path.getsize(OUT) // 1024, 'KB')
for (nm, w, h, c), s in zip(SH, img):
    # chrome and white plastic of the originals glare in a dark room: less metal, never polished; white is what dust makes of it
    q = np.asarray(s[2]).astype(np.float32); q[..., 1] = np.clip(q[..., 1], 105, 255); q[..., 2] *= .35; s[2] = Image.fromarray(q.astype(np.uint8)); q = np.asarray(s[0]).astype(np.float32); l = q.max(2, keepdims=True); q *= np.where(l > 120, (120 + (l - 120) * .55) / np.maximum(l, 1), 1); s[0] = Image.fromarray(q.astype(np.uint8))
    s[0].save(f'{TEX}/{nm}_diff.jpg', quality=88); s[1].save(f'{TEX}/{nm}_nor.jpg', quality=90, subsampling=0); s[2].resize((w // 2, h // 2), Image.LANCZOS).save(f'{TEX}/{nm}_arm.jpg', quality=88)
