# mesh_tangents.py <mesh .asset saved as text> : normals and tangents of a Unity mesh, read with the layout its m_Channels give.
# Counts zero, mirrored and opposite tangents, per submesh. A zero tangent makes a surface black under ray tracing (D222, 12-17).
import sys, re, struct, math
s = open(sys.argv[1], encoding='utf-8').read()
n = int(re.search(r'm_VertexCount: (\d+)', s).group(1))
hx = re.search(r'_typelessdata: ([0-9a-f]*)', s).group(1)
data = bytes.fromhex(hx)
idx = bytes.fromhex(re.search(r'm_IndexBuffer: ([0-9a-f]*)', s).group(1))
fmt = int(re.search(r'm_IndexFormat: (\d)', s).group(1))
print('vertices', n, 'bytes', len(data), 'index format', fmt, 'indices', len(idx) // (2 if fmt == 0 else 4))
# the layout of stream 0 from m_Channels (position, normal, tangent, colour, uv0-7, weights, indices)
size = {0: 4, 1: 2, 2: 1, 3: 1, 4: 2, 5: 2, 6: 1, 7: 1, 8: 2, 9: 2, 10: 4, 11: 4}
ch = [(int(a), int(b), int(c), int(d)) for a, b, c, d in re.findall(r'- stream: (\d+)\s+offset: (\d+)\s+format: (\d+)\s+dimension: (\d+)', s)]
st = 0
for (stream, off, cf, dim) in ch:
    if stream == 0 and (dim & 15) > 0: st = max(st, off + size[cf] * (dim & 15))
st = (st + 3) // 4 * 4
no, to = ch[1][1], ch[2][1]
if (ch[2][3] & 15) != 4 or ch[2][0] != 0 or ch[2][2] != 0 or ch[1][2] != 0: raise SystemExit('tangent or normal not 32 bit floats in stream 0: %s' % (ch[:3],))
print('stream 0 stride', st, 'normal at', no, 'tangent at', to)
P = []; N = []; T = []
for i in range(n):
    P.append(struct.unpack_from('<3f', data, i * st)); N.append(struct.unpack_from('<3f', data, i * st + no)); T.append(struct.unpack_from('<4f', data, i * st + to))
def ln(a): return math.sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2])
bad = lambda a: any(math.isnan(x) or math.isinf(x) for x in a)
nl = [ln(a) for a in N]; tl = [ln(a) for a in T]
print('normal length min %.4f max %.4f, zero %d, nan %d' % (min(nl), max(nl), sum(1 for x in nl if x < 1e-6), sum(1 for a in N if bad(a))))
print('tangent length min %.4f max %.4f, zero %d, nan %d' % (min(tl), max(tl), sum(1 for x in tl if x < 1e-6), sum(1 for a in T if bad(a))))
ws = {}
for a in T: ws[round(a[3], 3)] = ws.get(round(a[3], 3), 0) + 1
print('w values', dict(sorted(ws.items())[:8]))
par = sum(1 for i in range(n) if nl[i] > 0 and tl[i] > 0 and abs(sum(N[i][k] * T[i][k] for k in range(3))) / (nl[i] * tl[i]) > 0.99)
print('tangent parallel to normal:', par)
ix = struct.unpack('<%d%s' % (len(idx) // (2 if fmt == 0 else 4), 'H' if fmt == 0 else 'I'), idx)
opp = mixw = degen = 0; worst = 1.0
for t in range(0, len(ix) - 2, 3):
    a, b, c = ix[t], ix[t + 1], ix[t + 2]
    if max(a, b, c) >= n: continue
    for (i, j) in ((a, b), (b, c), (c, a)):
        d = sum(T[i][k] * T[j][k] for k in range(3))
        worst = min(worst, d)
    d3 = [sum(T[i][k] * T[j][k] for k in range(3)) for (i, j) in ((a, b), (b, c), (c, a))]
    if min(d3) < -0.5: opp += 1
    if len({T[a][3], T[b][3], T[c][3]}) > 1: mixw += 1
    # can the interpolated tangent or normal pass through zero inside the triangle
    sx = [sum(T[i][k] for i in (a, b, c)) for k in range(3)]
print('triangles', len(ix) // 3, 'with opposite tangents', opp, 'mixed w', mixw, 'worst tangent dot %.3f' % worst)
used = set(ix)
zero = {i for i in range(n) if tl[i] < 1e-6}
print('zero tangent vertices used by triangles:', len(zero & used), 'of', len(zero), '; unused vertices', n - len(used))
zt = sum(1 for t in range(0, len(ix) - 2, 3) if any(ix[t + k] in zero for k in range(3)))
print('triangles touching a zero tangent:', zt)
subs = re.findall(r'firstByte: (\d+)\s+indexCount: (\d+)', s)
for k, (fb, ic) in enumerate(subs):
    fb = int(fb) // (2 if fmt == 0 else 4); ic = int(ic)
    z = sum(1 for t in range(fb, fb + ic - 2, 3) if any(ix[t + q] in zero for q in range(3)))
    print(' submesh', k, 'triangles', ic // 3, 'with zero tangent', z)
