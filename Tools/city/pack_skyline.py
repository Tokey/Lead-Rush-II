"""pack_skyline.py <midtown_east_1km folder> <out folder>: the far city of the map "Manhattan" (B426 lane B).
NYC 3-D Building Model -> skyline.bytes. Undoes the OBJ's negated x, moves the map origin to data (-37,-30), sets every building on y=0,
drops what touches the play area (|x|<62, |z|<66) or lies past 520 m, and moves two very recognisable silhouettes elsewhere without their crowns.
Format: 'LR2S', int32 buildings; each: byte glass, float32 height, uint16 corners, uint16 triangles, uint16 roof triangles (they come first),
corners as 3 int16 in units of 2 cm horizontally and vertically (x and z relative to float32 centre x, z), triangles as 3 uint16."""
import sys, json, struct, os
src, out = sys.argv[1], sys.argv[2]
meta = {b['bin']: b for b in json.load(open(src + '/buildings.json'))}
V, B, cur, mat = [], {}, None, None
for line in open(src + '/midtown_east_buildings.obj'):
    p = line.split()
    if not p: continue
    if p[0] == 'v': V.append((-float(p[1]), float(p[2]), float(p[3])))
    elif p[0] == 'g': cur = p[1][4:]; B.setdefault(cur, {'Roof': [], 'Wall': []})
    elif p[0] == 'usemtl': mat = p[1]
    elif p[0] == 'f': B[cur][mat].append([int(q.split('/')[0]) - 1 for q in p[1:4]])
recs, tris, credits = [], 0, 0
for k, f in sorted(B.items()):
    m = meta.get(k)
    if k == '1000000' or not m or not f['Wall']: continue
    ids = sorted({i for t in f['Roof'] + f['Wall'] for i in t}); at = {i: n for n, i in enumerate(ids)}
    pts = [[V[i][0] + 37, V[i][1], V[i][2] + 30] for i in ids]; base = min(p[1] for p in pts); h = max(p[1] for p in pts) - base
    for p in pts: p[1] -= base
    if h < 9: continue
    lo = [min(p[a] for p in pts) for a in (0, 2)]; hi = [max(p[a] for p in pts) for a in (0, 2)]; cx, cz = (lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2
    famous = abs(m['x'] - 6) < 25 and abs(m['z'] + 71) < 25 and h > 280 or abs(m['x'] + 193) < 40 and h > 215 and 0 < m['z'] < 160
    if famous:                       # another place, and the top is gone
        cut = 0.62 * h; nx, nz = (238, 262) if h > 280 else (-292, -238)
        for p in pts: p[0] += nx - cx; p[2] += nz - cz; p[1] = min(p[1], cut + 6 * ((round(p[0]) * 7 + round(p[2]) * 3) % 5) / 5)
        cx, cz, h = nx, nz, cut
    elif lo[0] < 62 and hi[0] > -62 and lo[1] < 66 and hi[1] > -66: continue
    if (cx * cx + cz * cz) ** .5 > 520 or max(hi[0] - lo[0], hi[1] - lo[1]) > 600: continue
    # undoing the mirror turned every face over
    T = [[at[t[0]], at[t[2]], at[t[1]]] for t in f['Roof'] + f['Wall']]
    year = int(m.get('year') or 1925); glass = 1 if year >= 1958 and h > 45 else 0
    r = struct.pack('<BfffHHH', glass, h, cx, cz, len(pts), len(T), len(f['Roof']))
    q = lambda v: max(-32767, min(32767, round(v * 50)))
    r += b''.join(struct.pack('<3h', q(p[0] - cx), q(p[1]), q(p[2] - cz)) for p in pts) + b''.join(struct.pack('<3H', *t) for t in T)
    recs.append(r); tris += len(T)
os.makedirs(out, exist_ok=True)
open(out + '/skyline.bytes', 'wb').write(b'LR2S' + struct.pack('<i', len(recs)) + b''.join(recs))
open(out + '/CREDITS.txt', 'w').write('Contains NYC Open Data (NYC OTI 3-D Building Model 2014), modified: cut, turned, moved, two buildings changed.\nhttps://data.cityofnewyork.us/d/tnru-abg2\n')
print(len(recs), 'buildings', tris, 'triangles', round(os.path.getsize(out + '/skyline.bytes') / 1e6, 2), 'MB')
