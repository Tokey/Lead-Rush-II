"""Writes the vehicles for the game: py -3 Tools/city/vehicles/export.py <folder Textures/City> <vehicles.bytes> [cab bus van truck walls]
Parts are named kind/part[/state]; the material word is a sheet of the vehicle (v_cab ...) or a shared one (trim, rubber, dark, glass, craze, cloth, steel)."""
import sys, os
import numpy as np
import car, cab
from kit import *


def flat(m, by=1.0):
    """Metres on the side a corner looks to, one side per triangle."""
    n = np.abs(m.n[m.t].sum(1)); ax = n.argmax(1); V, N, UV, T = [], [], [], []; o = 0
    for k, (a, b) in enumerate(((2, 1), (0, 2), (0, 1))):
        t = m.t[ax == k]
        if not len(t): continue
        u, i = np.unique(t, return_inverse=True); V.append(m.v[u]); N.append(m.n[u]); UV.append(m.v[u][:, [a, b]] / by); T.append(i.reshape(-1, 3) + o); o += len(u)
    return Mesh(np.vstack(V), np.vstack(T), np.vstack(N)), np.vstack(UV)


def round_uv(m): return m, m.p.copy()


def broken(pane, seed, l=0.03):
    """What stays in the frame of a pane that is out: a ragged edge of crazed glass, most of it below; with its thickness."""
    r = np.random.default_rng(seed); f = refine3(pane, l); e = np.array([f.v[a] for a, b in edges(f) if abs(f.v[a][2]) > 1e-4 or abs(f.v[b][2]) > 1e-4]); d = np.array([np.min(np.linalg.norm(e - v, axis=1)) for v in f.v]); g = r.random((40, 40, 40)); lo = f.v[:, 1].min(); hi = f.v[:, 1].max()
    def n(c): i = np.floor(f.v / c).astype(int); return g[i[:, 0] % 40, i[:, 1] % 40, i[:, 2] % 40]
    def sm(c):
        q = f.v / c; i = np.floor(q).astype(int); w = q - i; s = 0
        for a in (0, 1):
            for b in (0, 1):
                for h in (0, 1): s = s + g[(i[:, 0] + a) % 40, (i[:, 1] + b) % 40, (i[:, 2] + h) % 40] * (w[:, 0] if a else 1 - w[:, 0]) * (w[:, 1] if b else 1 - w[:, 1]) * (w[:, 2] if h else 1 - w[:, 2])
        return s
    t = (sm(0.14) - 0.48) * 0.42 + (sm(0.04) - 0.5) * 0.09 + (0.05 if True else 0) * (1 - (f.v[:, 1] - lo) / (hi - lo)); a, _ = cut(f, t - d * 0.9 + 0.004)
    return a


def refine3(m, l):
    s = car.refine; import types
    m = weld(m, 1e-5)
    for _ in range(7):
        q = m.v[m.t]; L = np.stack([np.linalg.norm(q[:, 1] - q[:, 0], axis=1), np.linalg.norm(q[:, 2] - q[:, 1], axis=1), np.linalg.norm(q[:, 0] - q[:, 2], axis=1)], 1)
        if L.max() < l: break
        k = {}; V, N, P, T = list(m.v), list(m.n), list(m.p), []
        def mid(a, b):
            c = (min(a, b), max(a, b))
            if c not in k:
                if np.linalg.norm(m.v[a] - m.v[b]) < l: k[c] = -1
                else: x = m.n[a] + m.n[b]; k[c] = len(V); V.append((m.v[a] + m.v[b]) / 2); N.append(x / np.linalg.norm(x)); P.append((m.p[a] + m.p[b]) / 2)
            return k[c]
        for a, b, c in m.t:
            x, y, z = mid(a, b), mid(b, c), mid(c, a); w = [i >= 0 for i in (x, y, z)]
            if not any(w): T.append((a, b, c))
            elif all(w): T += [(a, x, z), (x, b, y), (z, y, c), (x, y, z)]
            elif sum(w) == 1: T += [(a, x, c), (x, b, c)] if w[0] else [(a, b, y), (a, y, c)] if w[1] else [(a, b, z), (z, b, c)]
            elif not w[0]: T += [(a, b, y), (a, y, z), (z, y, c)]
            elif not w[1]: T += [(a, x, z), (x, b, c), (x, c, z)]
            else: T += [(b, y, x), (a, x, y), (a, y, c)]
        m = Mesh(V, T, N, P)
    return m


def glassparts(kind, name, pane, seed, scale=0.35):
    """The three states of a pane: whole (thin glass, seen through), crazed with a hole, ragged rest."""
    r = np.random.default_rng(seed); o = [(f'{kind}/{name}/whole', 'glass', *flat(offset(pane, -0.006), scale))]
    size = np.ptp(pane.v, 0); big = max(size.max() * (0.5 if size[2] > 1.0 else 1.0), 0.4); f = refine3(pane, max(0.035, big / 15)); c = f.v[r.integers(len(f.v))]; d = np.linalg.norm(f.v - c, axis=1); a = np.arctan2(f.v[:, 1] - c[1], f.v[:, 0] - c[0] + f.v[:, 2] - c[2]); hole = d - 0.05 - 0.07 * np.abs(np.sin(a * 2.3 + seed)) - 0.05 * np.abs(np.sin(a * 5.1 + 2 * seed)); z, _ = cut(f, hole)
    z = thin(z, 110, 0.7, sharp=0.3); e = flange(z, 0.006); z = offset(z, -0.005); both_sides = join(z, offset(z, -0.005).flipped()); o.append((f'{kind}/{name}/crazed', 'craze', *flat(both_sides, scale * 0.65)))
    b = broken(pane, seed + 5, max(0.03, big / 18)); b = thin(b, 120, 0.5, sharp=0.3) if len(b.t) else b
    if len(b.t): e = flange(b, 0.005); g, u = flat(join(offset(b, -0.004), offset(b, -0.009).flipped()), scale * 0.65); o.append((f'{kind}/{name}/out', 'craze', g, u))
    if len(b.t) and e is not None: o.append((f'{kind}/{name}/out_edge', 'edge', *flat(e.moved(lambda v: v), scale)))
    return o


def cab_parts(sheet, A, geo, burn):
    P, G, D = geo; both = car.both; K = 'cabburnt' if burn else 'cab'; o = []
    put = lambda n, mat, m, uv: o.append((f'{K}/{n}', mat, m, uv)); tile_ = lambda n, mat, m, s=1.0: put(n, mat, *flat(m, s)); iron = 'burnt' if burn else None
    put('body', sheet, *cab.charts(both(P['paint']), A)); put('hood', sheet, *cab.charts(both(P['hood']), A))
    tile_('trim', iron or 'trim', both(P['trim'])); tile_('under', 'dark', both(join(P['under'], P['dark']))); tile_('rubber', 'dark' if burn else 'rubber', both(P['rubber']))
    def cell(n, m, u, w): put(n, sheet, m, A.uv(n.split('.')[0], u, w))
    if not burn: b = both(P['chrome']); cell('bare.grille', b, 0.2 + 0.5 * np.abs(b.v[:, 2]), 0.3 + 0 * b.v[:, 1])
    m = both(P['bowl']); cell('bowl', m, m.p[:, 0], m.p[:, 1])
    if not burn:
        m = both(P['mirror']); cell('bare.reflector', m, 0.5 + 0.3 * m.n[:, 0], 0.3 + 0.2 * m.n[:, 1]); m = both(P['tail']); cell('tail', m, car.LONG - m.p[:, 0], m.p[:, 1]); put('lens', 'glass', *flat(both(P['lens']), 0.35))
        # mirrors, handles, the box on the roof, plates
        sh, gl, ft = car.mirror_shell(); at = lambda m: m.at(0.63, 0.985, 0.985); put('mirrors', sheet, *cab.charts(join(at(sh), at(sh).mirror()), A)); m = join(at(gl), at(gl).mirror()); cell('bare.glass', m, 0.5 + m.v[:, 1] - 1, 0.3 + 0 * m.v[:, 0]); tile_('mirrorfeet', 'rubber', join(at(ft), at(ft).mirror()))
        h = join(*[car.handle().at(x, 0.825, car.side_at(x, 0.825)) for x in (-0.13, -0.90)]); put('handles', sheet, *cab.charts(both(h), A))
        lid = loft([ring(0, 0.30 * a, 0.075 * b, 5, 24) * [0, 1, 1] + [x, 0, 0] for x, a, b in ((-0.10, 0.80, 0.55), (-0.095, 0.93, 0.85), (-0.05, 1, 1), (0.05, 1, 1), (0.095, 0.93, 0.85), (0.10, 0.80, 0.55))]).at(-0.02, 1.565, 0); cell('box', lid, 0.5 + lid.v[:, 2], 0.125 + (lid.v[:, 1] - 1.565) + 0 * lid.v[:, 0])
        for s, n in ((1, 'sign.f'), (-1, 'sign.b')): q = plate_(0.44, 0.105, (s * 0.103 - 0.02, 1.565, 0), s); put(n, sheet, q[0], A.uv('sign', q[1][:, 0], q[1][:, 1] * 0.2242))
        tile_('signfoot', 'rubber', join(box((-0.02, 1.485, 0), (0.22, 0.035, 0.52), 0.01)))
        for s, n, x, y in ((1, 'plate.f', 2.405, 0.44), (-1, 'plate.b', -2.352, 0.765)): q = plate_(0.305, 0.152, (x, y, 0), s); put(n, sheet, q[0], A.uv('plate', q[1][:, 0], q[1][:, 1] * 0.493))
        w = [tube([(1.05, 0.965, z), (0.98, 0.985, z + 0.05), (0.80, 1.075, z + 0.42)], 0.006, 5) for z in (-0.52, 0.06)]; tile_('wipers', 'rubber', join(*w))
    # inside
    if burn:
        fr = join(car.frame_seat(0.50).at(-0.02, 0.42, 0.40), car.frame_seat(0.50).at(-0.02, 0.42, -0.40), car.frame_seat(1.30).at(-0.80, 0.36, 0)); tile_('seats', 'burnt', fr); a = np.linspace(0, 2 * np.pi, 25)[:-1]; tile_('wheelrim', 'burnt', tube(np.stack([0.42 + 0.075 * np.sin(a), 0.90 + 0.165 * np.sin(a), 0.40 + 0.185 * np.cos(a)], 1), 0.007, 6, True)); tile_('board', 'burnt', join(box((0.92, 0.86, 0), (0.06, 0.14, 1.40), 0.01), tube([(0.86, 0.84, -0.7), (0.86, 0.80, 0.0), (0.86, 0.84, 0.7)], 0.02, 6), box((0.80, 0.78, 0.40), (0.14, 0.12, 0.30), 0.02)))
    else:
        tile_('board', 'trim', car.board(0.71).at(0.86, 0.925, 0)); tile_('seats', 'cloth', join(car.seat(0.52).at(-0.02, 0.42, 0.42), car.seat(0.52).at(-0.02, 0.42, -0.42), car.seat(1.36, True).at(-0.80, 0.33, 0)), 0.5)
        # the wall between driver and guests
        w = refine3(face(Mesh([(-0.50, 0.72, -0.70), (-0.53, 1.36, -0.52), (-0.53, 1.36, 0.52), (-0.50, 0.72, 0.70)], [[0, 1, 2], [0, 2, 3]], np.tile([1.0, 0, 0], (4, 1)))), 0.4); put('partition', 'glass', *flat(join(w, w.flipped()), 0.35)); tile_('partitionframe', 'rubber', tube([(-0.50, 0.70, -0.70), (-0.53, 1.37, -0.52), (-0.53, 1.37, 0.52), (-0.50, 0.70, 0.70)], 0.013, 6))
    e = car.engine().at(1.58, 0.62, 0); m, u = flat(e); put('engine', sheet, m, A.uv('grease', (u[:, 0] * 1.0) % 1.0, (u[:, 1] * 1.0) % 0.24)); tile_('bay', 'dark', join(refine3(face(Mesh([(1.12, 0.35, -0.74), (2.12, 0.35, -0.62), (2.12, 0.35, 0.62), (1.12, 0.35, 0.74)], [[0, 1, 2], [0, 2, 3]], np.tile([0, 1.0, 0], (4, 1)))), 0.3), *[refine3(face(Mesh([(1.12, 0.35, s * 0.74), (2.12, 0.35, s * 0.62), (2.12, 0.78, s * 0.62), (1.12, 0.86, s * 0.74)], [[0, 1, 2], [0, 2, 3]], np.tile([0, 0, -1.0 * s], (4, 1)))), 0.3) for s in (1, -1)]))
    if not burn:
        for i, (n, full) in enumerate((('ws', 1), ('bw', 1), ('fw', 0), ('rw', 0))):
            if full: o.extend(glassparts(K, n, both(G[n]), 30 + i))
            else: o.extend(glassparts(K, n + 'L', G[n], 30 + i)); o.extend(glassparts(K, n + 'R', G[n].mirror(), 60 + i))
    wheel_parts(o, K, sheet, A, burn); return o


def plate_(w, h, c, s):
    """A picture that looks along s * x; numbers 0..1 so that it reads."""
    z = np.array([-w / 2, w / 2, w / 2, -w / 2]); y = np.array([-h / 2, -h / 2, h / 2, h / 2]); u = np.array([0, 1, 1, 0.0]) if s > 0 else np.array([1, 0, 0, 1.0]); return face(Mesh(np.stack([np.zeros(4), y, z], 1) + c, [[0, 1, 2], [0, 2, 3]], np.tile([s * 1.0, 0, 0], (4, 1)))), np.stack([u, np.array([0, 0, 1, 1.0])], 1)


def wheel_parts(o, K, sheet, A, burn, **kw):
    ty, di, ba = car.wheel(**kw); r = kw.get('r', car.R)
    s = 0.225 / kw.get('rim', 0.225); o.append((f'{K}/wheel.disc', sheet, di, A.uv('wheel', di.v[:, 0] * s, di.v[:, 1] * s))); o.append((f'{K}/wheel.rim', 'burnt' if burn else 'dark', *flat(ba)))
    if not burn: u = ty.p.copy(); u[:, 0] *= r; o.append((f'{K}/wheel.tyre', 'tyre', ty, u * [0.5, 1.0]))
    else:       # bare rim, wires, cinders
        g = np.random.default_rng(4); a = np.linspace(0, 2 * np.pi, 33)[:-1]; w = [tube(np.stack([(q := r * (0.80 + 0.10 * g.random(32))) * np.cos(a), np.maximum(-0.225 + 0.01, q * np.sin(a)), g.uniform(-0.09, 0.09) + 0.02 * g.random(32)], 1), 0.003, 3, True) for _ in range(5)]; o.append((f'{K}/wheel.wires', 'burnt', *flat(join(*w))))


def main():
    tex, out = sys.argv[1], sys.argv[2]; want = sys.argv[3:] or ['cab', 'bus', 'van', 'truck', 'walls']; cache = os.environ.get('LR2_VEH_CACHE', '.'); import pickle
    for k in want:
        o = []
        if k == 'cab':
            geo = car.make()
            for burn in (False, True): A, _ = cab.pictures(tex, burn); o += cab_parts('v_cabburnt' if burn else 'v_cab', A, geo, burn)
        else: mod = __import__(k); o = mod.export_(tex, os.environ.get('LR2_VEH_LOOK') and os.environ['LR2_VEH_LOOK'] + f'/{k}_look.pkl')
        pickle.dump(o, open(f'{cache}/{k}.pkl', 'wb')); print(k, sum(len(p[2].t) for p in o), 'triangles in', len(o), 'parts'); [print('   ', p[0], p[1], len(p[2].t)) for p in o]
    all_ = []
    for k in ('cab', 'bus', 'van', 'truck', 'walls'):
        if os.path.exists(f'{cache}/{k}.pkl'): all_ += pickle.load(open(f'{cache}/{k}.pkl', 'rb'))
    write(out, all_); print(len(all_), 'parts', os.path.getsize(out) // 1024, 'KB')


if __name__ == '__main__': main()
