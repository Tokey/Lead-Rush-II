"""Quadric edge collapse in plain Python: simplify(v, t, targets) gives one (v, t, map) for every wanted triangle count."""
import heapq, math
# While more than LOOSE triangles remain, no collapse may make a splinter or a face that looks away from the fine shape there: such single
# triangles caught the sun as razor-edged pale wedges.
LOOSE = 300
import numpy as np


def simplify(v, t, targets, border=40.0):
    V = [tuple(map(float, p)) for p in v]
    T = [tuple(map(int, f)) for f in t]
    alive = [True] * len(T)
    near = [set() for _ in V]
    for i, f in enumerate(T):
        for a in f: near[a].add(i)
    Q = [[0.0] * 10 for _ in V]

    def plane(q, n, d, w):
        a, b, c = n
        for k, x in enumerate((a * a, a * b, a * c, a * d, b * b, b * c, b * d, c * c, c * d, d * d)): q[k] += x * w

    def normal(p, q, r):
        ux, uy, uz = q[0] - p[0], q[1] - p[1], q[2] - p[2]; wx, wy, wz = r[0] - p[0], r[1] - p[1], r[2] - p[2]
        return uy * wz - uz * wy, uz * wx - ux * wz, ux * wy - uy * wx

    look = [[0.0] * 3 for _ in V]     # which way the fine shape faces at each corner, as long as its area
    edges = {}
    for f in T:
        p, q, r = V[f[0]], V[f[1]], V[f[2]]
        n = normal(p, q, r); l = math.sqrt(n[0] ** 2 + n[1] ** 2 + n[2] ** 2) or 1e-12
        n = (n[0] / l, n[1] / l, n[2] / l); d = -(n[0] * p[0] + n[1] * p[1] + n[2] * p[2])
        for a in f:
            plane(Q[a], n, d, l)
            for k in range(3): look[a][k] += n[k] * l
        for a, b in ((f[0], f[1]), (f[1], f[2]), (f[2], f[0])):
            edges.setdefault((min(a, b), max(a, b)), []).append(n)
    for (a, b), ns in edges.items():     # an open border keeps its line
        if len(ns) > 1: continue
        p, q = V[a], V[b]; e = (q[0] - p[0], q[1] - p[1], q[2] - p[2]); n = ns[0]
        m = (e[1] * n[2] - e[2] * n[1], e[2] * n[0] - e[0] * n[2], e[0] * n[1] - e[1] * n[0])
        l = math.sqrt(m[0] ** 2 + m[1] ** 2 + m[2] ** 2) or 1e-12; m = (m[0] / l, m[1] / l, m[2] / l)
        d = -(m[0] * p[0] + m[1] * p[1] + m[2] * p[2])
        for x in (a, b): plane(Q[x], m, d, border * l * l)
    stamp = [0] * len(V)

    def shape(p, q, r):     # 1 for even sides, 0 for a splinter
        n = normal(p, q, r); e = sum((x - y) ** 2 for u, w in ((p, q), (q, r), (r, p)) for x, y in zip(u, w))
        return 3.464 * math.sqrt(n[0] ** 2 + n[1] ** 2 + n[2] ** 2) / max(e, 1e-18)

    def best(a, b):
        q = [x + y for x, y in zip(Q[a], Q[b])]
        a11, a12, a13, b1, a22, a23, b2, a33, b3, c = q
        det = a11 * (a22 * a33 - a23 * a23) - a12 * (a12 * a33 - a23 * a13) + a13 * (a12 * a23 - a22 * a13)
        tr = a11 + a22 + a33
        pa, pb = V[a], V[b]; mid = ((pa[0] + pb[0]) / 2, (pa[1] + pb[1]) / 2, (pa[2] + pb[2]) / 2)
        if abs(det) > 1e-4 * tr ** 3:
            x = -(b1 * (a22 * a33 - a23 * a23) - a12 * (b2 * a33 - a23 * b3) + a13 * (b2 * a23 - a22 * b3)) / det
            y = -(a11 * (b2 * a33 - a23 * b3) - b1 * (a12 * a33 - a23 * a13) + a13 * (a12 * b3 - b2 * a13)) / det
            z = -(a11 * (a22 * b3 - b2 * a23) - a12 * (a12 * b3 - b2 * a13) + b1 * (a12 * a23 - a22 * a13)) / det
            l2 = (pa[0] - pb[0]) ** 2 + (pa[1] - pb[1]) ** 2 + (pa[2] - pb[2]) ** 2
            pts = [(x, y, z)] if (x - mid[0]) ** 2 + (y - mid[1]) ** 2 + (z - mid[2]) ** 2 < l2 else [pa, pb, mid]
        else: pts = [pa, pb, mid]
        out = None
        for p in pts:
            x, y, z = p
            e = a11 * x * x + 2 * a12 * x * y + 2 * a13 * x * z + 2 * b1 * x + a22 * y * y + 2 * a23 * y * z + 2 * b2 * y + a33 * z * z + 2 * b3 * z + c
            if out is None or e < out[0]: out = (e, p)
        l2 = (pa[0] - pb[0]) ** 2 + (pa[1] - pb[1]) ** 2 + (pa[2] - pb[2]) ** 2
        return max(out[0], 0.0) + 1e-9 * l2, out[1]

    heap = []
    for a, b in edges: e, p = best(a, b); heap.append((e, a, b, 0, 0, p))
    heapq.heapify(heap)
    count, out, strict = len(T), [], 1.0      # how hard the two rules for splinters are
    targets = sorted(targets, reverse=True)

    def keep():
        used = sorted({a for i, f in enumerate(T) if alive[i] for a in f}); at = {a: i for i, a in enumerate(used)}
        out.append((np.array([V[a] for a in used]), np.array([[at[a] for a in f] for i, f in enumerate(T) if alive[i]])))

    while targets and (heap or strict):
        if count <= targets[0]:
            keep(); targets.pop(0); continue
        if strict and (count <= LOOSE or not heap):       # what was refused before may be needed now
            strict = strict * 0.6 if count > LOOSE and strict > 0.2 else 0.0; heap = []
            for a, b in {(min(x, y), max(x, y)) for i, f in enumerate(T) if alive[i] for x, y in ((f[0], f[1]), (f[1], f[2]), (f[2], f[0]))}:
                e, p = best(a, b); heap.append((e, a, b, stamp[a], stamp[b], p))
            heapq.heapify(heap); continue
        e, a, b, sa, sb, p = heapq.heappop(heap)
        if stamp[a] != sa or stamp[b] != sb: continue
        both = near[a] & near[b]
        ring = lambda x: {y for i in near[x] for y in T[i]}
        if len((ring(a) & ring(b)) - {a, b}) > len(both): continue     # would pinch the surface
        ok = True; face = [x + y for x, y in zip(look[a], look[b])]; fl = math.sqrt(sum(x * x for x in face)) or 1e-12
        for x in (a, b):
            for i in near[x] - both:
                f = T[i]; old = normal(V[f[0]], V[f[1]], V[f[2]]); g = [p if y == x else V[y] for y in f]; new = normal(*g)
                dot = sum(u * w for u, w in zip(old, new))
                if dot <= 0.2 * math.sqrt(sum(u * u for u in old) * sum(u * u for u in new)) : ok = False; break
                if strict:
                    nl = math.sqrt(sum(u * u for u in new)) or 1e-12; k = shape(*g)
                    if (k < 0.22 * strict and k < shape(V[f[0]], V[f[1]], V[f[2]])) or sum(u * w for u, w in zip(face, new)) < 0.45 * strict * fl * nl: ok = False; break
            if not ok: break
        if not ok: continue
        V[a] = p; look[a] = face; Q[a] = [x + y for x, y in zip(Q[a], Q[b])]
        for i in both:
            alive[i] = False; count -= 1
            for y in T[i]: near[y].discard(i)
        for i in list(near[b]): T[i] = tuple(a if y == b else y for y in T[i]); near[a].add(i)
        near[b].clear(); stamp[b] += 1; stamp[a] += 1
        for y in ring(a) - {a}:
            lo, hi = min(a, y), max(a, y); e, p = best(lo, hi); heapq.heappush(heap, (e, lo, hi, stamp[lo], stamp[hi], p))
    while targets: keep(); targets.pop(0)
    return out
