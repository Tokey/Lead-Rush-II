# gunmesh.py <repo> <gun> <out.bin> : the meshes of a gun prefab as the bake sees them, in gun space, written as one binary
# for the renderer (gun.csproj). Mirrors LR2GunSurface.Bake: a body set (both mesh variants joined) and one set per
# attachment mesh, judged in the space of the first gun that carries it.
import sys, os, re, glob, struct
import numpy as np

GUNS = ['AK12', 'AK74N', 'Mk18', 'FAL', 'SVD', 'Mk23']
KEEP = 255
FMT = {0: '<f4', 1: '<f2', 2: 'u1', 3: 'i1', 4: '<u2', 5: '<i2', 6: 'u1', 7: 'i1', 8: '<u2', 9: '<i2', 10: '<u4', 11: '<i4'}


def see_through(repo, ref, guids):
    """glass, lenses and reticles of the parts that keep their own material: not drawn (ref: a material path, or a guid of a pack)."""
    if ref and '/' not in ref:
        if ('all', repo) not in guids:
            table = {}
            for m in glob.glob(os.path.join(repo, 'Assets', '**', '*.mat.meta'), recursive=True):
                with open(m, encoding='utf-8', errors='replace') as f:
                    g = re.search(r'guid: (\w+)', f.read(400))
                if g:
                    table[g.group(1)] = m[:-5]
            guids[('all', repo)] = table
        ref = guids[('all', repo)].get(ref, '')
    name = os.path.basename(ref).lower()
    return any(w in name for w in ('glass', 'lens', 'reticle', 'window')) or name in ('sight.mat',)


def guid_map(repo):
    out = {}
    for m in glob.glob(os.path.join(repo, 'Assets', 'LR2', '**', '*.meta'), recursive=True):
        with open(m, encoding='utf-8', errors='replace') as f:
            g = re.search(r'guid: (\w+)', f.read(400))
        if g:
            out[g.group(1)] = m[:-5].replace('\\', '/')
    return out


def read_mesh(path):
    s = open(path, encoding='utf-8').read()
    if not s.startswith('%YAML'):
        raise SystemExit(path + ' is not a text mesh')
    name = re.search(r'm_Name: (.*)', s).group(1).strip()
    nv = int(re.search(r'm_VertexCount: (\d+)', s).group(1))
    data = bytes.fromhex(re.search(r'_typelessdata: ([0-9a-f]*)', s).group(1))
    vd = s[s.index('m_VertexData:'):]
    ch = [tuple(map(int, c)) for c in re.findall(r'- stream: (\d+)\s+offset: (\d+)\s+format: (\d+)\s+dimension: (\d+)', vd)]
    stride = {}
    for st, off, fm, dim in ch:
        if dim & 15:
            stride[st] = max(stride.get(st, 0), off + np.dtype(FMT[fm]).itemsize * (dim & 15))
    base, at = {}, 0
    for st in sorted(stride):
        stride[st] = (stride[st] + 3) // 4 * 4
        base[st] = at
        at = (at + stride[st] * nv + 15) // 16 * 16
    raw = np.frombuffer(data, np.uint8)

    def channel(i):
        if i >= len(ch) or not ch[i][3] & 15:
            return None
        st, off, fm, dim = ch[i]
        dim &= 15
        size = np.dtype(FMT[fm]).itemsize * dim
        rows = base[st] + off + stride[st] * np.arange(nv)[:, None] + np.arange(size)[None, :]
        a = np.frombuffer(raw[rows].tobytes(), FMT[fm]).reshape(nv, dim)
        if fm == 2:
            a = a / 255.0
        if fm == 4:
            a = a / 65535.0
        return a

    idx = np.frombuffer(bytes.fromhex(re.search(r'm_IndexBuffer: ([0-9a-f]*)', s).group(1)),
                        '<u2' if int(re.search(r'm_IndexFormat: (\d)', s).group(1)) == 0 else '<u4').astype(np.int64)
    subs = []
    for fb, ic, topo, bv in re.findall(r'firstByte: (\d+)\s+indexCount: (\d+)\s+topology: (\d+)\s+baseVertex: (-?\d+)', s):
        w = 2 if int(re.search(r'm_IndexFormat: (\d)', s).group(1)) == 0 else 4
        a = int(fb) // w
        subs.append(idx[a:a + int(ic)] + int(bv) if topo == '0' else idx[:0])
    # mesh LODs keep the coarser levels behind the full one in the same index list: only level 0 is the gun
    lod = s.split('\n  m_MeshLodInfo:\n    serializedVersion')
    if len(lod) > 1 and int(re.search(r'm_NumLevels: (\d+)', lod[1]).group(1)) > 1:
        full = [re.search(r'm_IndexStart: (\d+)\s+m_IndexCount: (\d+)', b) for b in lod[1].split('m_Levels:')[1:]]
        for k, m0 in enumerate(full[:len(subs)]):
            if m0:
                subs[k] = subs[k][int(m0.group(1)):int(m0.group(1)) + int(m0.group(2))]
    binds = []
    m = re.search(r'm_BindPose:(.*?)\n  m_', s, re.S)
    if m:
        for block in m.group(1).split('- e00:')[1:]:
            v = [float(x) for x in re.findall(r'e\d\d: (\S+)', 'e00:' + block)]
            binds.append(np.array(v[:16]).reshape(4, 4))
    pos, nrm, tan, uv = channel(0), channel(1), channel(2), channel(4)
    w, bi = channel(12), channel(13)
    return dict(name=name, pos=pos.astype(float), nrm=None if nrm is None else nrm.astype(float), tan=tan, uv=uv, w=w, bi=bi, subs=subs, binds=binds)


class Prefab:
    def __init__(self, path):
        s = open(path, encoding='utf-8').read()
        self.docs = {}
        for d in re.split(r'^--- ', s, flags=re.M)[1:]:
            m = re.match(r'!u!(\d+) &(-?\d+)', d)
            self.docs[m.group(2)] = (int(m.group(1)), d)
        self.tr = {k: d for k, (c, d) in self.docs.items() if c == 4}
        self.tr_of_go = {}
        for k, d in self.tr.items():
            go = self.ref(d, 'm_GameObject')
            if go:
                self.tr_of_go[go] = k
        self._world = {}

    def field(self, d, key):
        m = re.search(r'^  %s: (.*)$' % key, d, re.M)
        return m.group(1) if m else None

    def ref(self, d, key):
        v = self.field(d, key)
        m = re.search(r'fileID: (-?\d+)', v) if v else None
        return m.group(1) if m and m.group(1) != '0' else None

    def refs(self, d, key):
        m = re.search(r'^  %s:\n((?:  - .*\n)+)' % key, d, re.M)
        return re.findall(r'fileID: (-?\d+)', m.group(1)) if m else []

    def vec(self, d, key, default):
        v = self.field(d, key)
        return [float(x) for x in re.findall(r'[xyzw]: ([-0-9.eE+]+)', v)] if v else default

    def local(self, t):
        d = self.tr[t]
        p = self.vec(d, 'm_LocalPosition', [0, 0, 0])
        x, y, z, w = self.vec(d, 'm_LocalRotation', [0, 0, 0, 1])
        s = self.vec(d, 'm_LocalScale', [1, 1, 1])
        n = (x * x + y * y + z * z + w * w) ** 0.5
        x, y, z, w = x / n, y / n, z / n, w / n
        m = np.eye(4)
        m[:3, :3] = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                              [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                              [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]) * np.array(s)
        m[:3, 3] = p
        return m

    def world(self, t):
        """transform -> gun root space (the root itself is the gun at the origin)."""
        if t not in self._world:
            f = self.ref(self.tr[t], 'm_Father')
            self._world[t] = np.eye(4) if f is None or f not in self.tr else self.world(f) @ self.local(t)
        return self._world[t]

    def go_info(self, go):
        names, active, t = [], True, self.tr_of_go.get(go)
        while t and t in self.tr:
            gd = self.docs[self.ref(self.tr[t], 'm_GameObject')][1]
            names.append(self.field(gd, 'm_Name'))
            if self.field(gd, 'm_IsActive') != '1':
                active = False
            t = self.ref(self.tr[t], 'm_Father')
        return '/'.join(reversed(names[:-1])), active

    def renderers(self, guids):
        """(object path, active, mesh path, material paths, transform, skinned renderer text or None)"""
        out = []
        by_go = {}
        for k, (c, d) in self.docs.items():
            if c in (23, 33, 137):
                by_go.setdefault(self.ref(d, 'm_GameObject'), {})[c] = d
        for go, comp in by_go.items():
            r = comp.get(137) or comp.get(23)
            m = comp.get(137) or comp.get(33)
            if r is None or m is None or self.field(r, 'm_Enabled') == '0':
                continue
            g = re.search(r'guid: (\w+)', self.field(m, 'm_Mesh') or '')
            mm = re.search(r'm_Materials:\n((?:  - .*\n)+)', r)
            mats = []
            for line in (mm.group(1).splitlines() if mm else []):
                mg = re.search(r'guid: (\w+)', line)
                mats.append(guids.get(mg.group(1), mg.group(1)) if mg else '')
            path, active = self.go_info(go)
            out.append((path, active, guids.get(g.group(1)) if g else None, mats, self.tr_of_go.get(go), comp.get(137)))
        return out


def apply(m, p):
    return p @ m[:3, :3].T + m[:3, 3]


def unit(v):
    n = np.linalg.norm(v, axis=-1, keepdims=True)
    return v / np.where(n > 1e-30, n, 1)


def skin(pre, smr, mesh):
    """per vertex: matrix from mesh space to gun space (the strongest bone, as LR2SurfGeo.SkinToGun), and the moving-part tag."""
    bones = pre.refs(smr, 'm_Bones')
    nv = len(mesh['pos'])
    mats, tags = [], []
    for b, f in enumerate(bones):
        if f not in pre.tr:
            raise SystemExit('a bone of the body is not in the prefab')
        name = pre.field(pre.docs[pre.ref(pre.tr[f], 'm_GameObject')][1], 'm_Name').lower()
        mats.append(pre.world(f) @ (mesh['binds'][b] if b < len(mesh['binds']) else np.eye(4)))
        tags.append(1 if 'safety' in name else 2 if 'mag' in name else 3 if ('charge' in name or 'bolt' in name or 'slider' in name) else 0)
    best = mesh['bi'][np.arange(nv), np.argmax(mesh['w'], axis=1)].astype(int)
    return np.array(mats)[best], np.array(tags, np.uint8)[best]


def read_variant(mesh_path, pre=None, smr=None, static=None):
    mesh = read_mesh(mesh_path)
    nv = len(mesh['pos'])
    if smr is not None:
        M, tags = skin(pre, smr, mesh)
    else:
        M, tags = np.repeat(static[None], nv, 0), np.zeros(nv, np.uint8)
    P = np.einsum('nij,nj->ni', M[:, :3, :3], mesh['pos']) + M[:, :3, 3]
    N = unit(np.einsum('nij,nj->ni', M[:, :3, :3], mesh['nrm']))
    T = np.zeros((nv, 4))
    if mesh['tan'] is not None:
        T[:, :3] = unit(np.einsum('nij,nj->ni', M[:, :3, :3], mesh['tan'][:, :3].astype(float)))
        T[:, 3] = mesh['tan'][:, 3]
    tri = np.concatenate(mesh['subs']).reshape(-1, 3)
    sub = np.concatenate([np.full(len(s) // 3, i) for i, s in enumerate(mesh['subs'])])
    uv = mesh['uv'] if mesh['uv'] is not None else np.zeros((nv, 2))
    return dict(name=mesh['name'], M=M, P=P, p=P[tri], n=N[tri], tan=T[tri], uv=uv[tri].astype(float), sub=sub, tag=tags, vtag=tags[tri[:, 0]])


def notes(folder):
    out = {}
    path = os.path.join(folder, 'finishes.txt')
    if not os.path.exists(path):
        raise SystemExit(path + ' is missing: the gun surfaces were never baked here, so the finishes are unknown.')
    for line in open(path, encoding='utf-8'):
        a = line.strip().split('=')
        if len(a) == 2:
            out[a[0]] = [int(x) for x in a[1].split(',')]
    return out


def join(variants):
    """LR2SurfGeo.Join: a triangle of a later variant that lies on one already there shares it. Returns the soup and, per variant, the soup triangle of each triangle."""
    keys = {}
    soup = []          # (variant, triangle)
    pos = []
    maps = []
    cell = 0.004
    grid = {}

    def insert(k, p):
        lo = np.floor(p.min(0) / cell).astype(int)
        hi = np.floor(p.max(0) / cell).astype(int)
        for x in range(lo[0], hi[0] + 1):
            for y in range(lo[1], hi[1] + 1):
                for z in range(lo[2], hi[2] + 1):
                    grid.setdefault((x, y, z), []).append(k)

    def find(p):
        g = p.mean(0)
        nf = np.cross(p[1] - p[0], p[2] - p[0])
        ln = np.linalg.norm(nf)
        if ln < 1e-13:
            return -1
        nf /= ln
        for t in grid.get(tuple(np.floor(g / cell).astype(int)), []):
            A, B, C = pos[t]
            N = np.cross(B - A, C - A)
            L = np.linalg.norm(N)
            if L < 1e-13:
                continue
            N /= L
            if N @ nf < 0.999 or abs((g - A) @ N) > 2e-5:
                continue
            e1, e2 = B - A, C - A
            d11, d12, d22 = e1 @ e1, e1 @ e2, e2 @ e2
            det = d11 * d22 - d12 * d12
            if abs(det) < 1e-24:
                continue
            ok = True
            for q, lim in ((g, -1e-3), (p[0], -0.02), (p[1], -0.02), (p[2], -0.02)):
                d = q - A
                v = (d22 * (d @ e1) - d12 * (d @ e2)) / det
                w = (d11 * (d @ e2) - d12 * (d @ e1)) / det
                if min(1 - v - w, v, w) < lim:
                    ok = False
                    break
            if ok:
                return t
        return -1

    for vi, v in enumerate(variants):
        m = np.full(len(v['p']), -1)
        for t in range(len(v['p'])):
            if v['finish'][t] == KEEP:
                continue
            p = v['p'][t]
            key = tuple(sorted(tuple(x) for x in np.round(p / 1e-5).astype(np.int64)))
            found = -1
            if vi > 0:
                found = keys.get(key, -1)
                if found < 0:
                    found = find(p)
            if found < 0:
                found = len(soup)
                soup.append((vi, t))
                pos.append(p)
                keys[key] = found
                insert(found, p)
            m[t] = found
        maps.append(m)
    return soup, maps


def marks_of(v):
    """LR2GunSurface.Marks.From: lever arc and magazine rub, from the first mesh of the body."""
    m = dict(lever=0, pivot=np.zeros(3), radius=0, lo=0, hi=0, side=0, mag=0, magtop=0)
    P, tags = v['P'], v['tag']
    if (tags == 2).sum() > 20:
        m['mag'], m['magtop'] = 1, P[tags == 2, 1].max()
    S = P[tags == 1]
    if len(S) < 12 or S[:, 2].max() - S[:, 2].min() < 0.03:
        return m
    lo, hi = S.min(0), S.max(0)
    pivot = S[S[:, 2] < lo[2] + 0.012].mean(0)
    d = S - pivot
    d[:, 0] = 0
    r = np.linalg.norm(d, axis=1)
    tip = S[r.argmax()]
    m['pivot'], m['radius'] = pivot, r.max() - 0.004
    rest = np.arctan2(tip[1] - pivot[1], tip[2] - pivot[2])
    m['lo'], m['hi'] = (rest - 0.36, rest + 0.03) if rest > -0.15 else (rest - 0.03, rest + 0.36)
    m['side'] = np.sign((lo[0] + hi[0]) * 0.5)
    m['lever'] = int(m['radius'] > 0.03)
    return m


def png_size(path):
    with open(path, 'rb') as f:
        h = f.read(24)
    return struct.unpack('>I', h[16:20])[0]


class Out:
    def __init__(self):
        self.b = bytearray()

    def i(self, *v):
        self.b += struct.pack('<%di' % len(v), *[int(x) for x in v])

    def f(self, a):
        self.b += np.asarray(a, '<f4').tobytes()

    def s(self, t):
        t = t.encode()
        self.i(len(t))
        self.b += t


def part_meshes(pre, guids):
    for path, active, mesh, mats, t, smr in pre.renderers(guids):
        if smr is None and mesh and mesh.endswith('.asset') and any('M_Surf_' in m for m in mats):
            yield path, active, mesh, mats, t


def main(repo, gun, out_path):
    repo = os.path.abspath(repo)
    gun = next((g for g in GUNS if g.lower() == gun.lower()), None) or sys.exit('guns: ' + ', '.join(GUNS))
    guids = guid_map(repo)
    prefab = lambda g: Prefab(os.path.join(repo, 'Assets/LR2/Prefabs/Weapons/LR2_%s.prefab' % g))
    pre = prefab(gun)
    gen = os.path.join(repo, 'Assets/LR2/Generated/GunSurface').replace('\\', '/')

    sets, insts, used = [], [], [os.path.join(repo, 'Assets/LR2/Prefabs/Weapons/LR2_%s.prefab' % gun)]

    # ---- body
    body = None
    for path, active, mesh, mats, t, smr in pre.renderers(guids):
        if smr is not None and active and any('M_Surf_' in m for m in mats):
            body = (path, mesh, smr)
    if body is None:
        sys.exit(gun + ': no active body with a baked surface in the prefab')
    path, shown, smr = body
    folder = gen + '/' + gun
    note = notes(folder)
    guns_fa = [d for c, d in pre.docs.values() if c == 114 and 'scopedNoIronsMesh:' in d]
    fa = guns_fa[0] if guns_fa else None
    files = []
    for prop in ('ironSightsMesh', 'scopedNoIronsMesh'):
        g = re.search(r'guid: (\w+)', pre.field(fa, prop) or '') if fa else None
        if g and guids[g.group(1)] not in files:
            files.append(guids[g.group(1)])
    if not files:
        files = [shown]
    variants = []
    for f in files:
        v = read_variant(f, pre, smr)
        v['finish'] = np.array([note[v['name']][s] for s in v['sub']], np.uint8)
        v['file'] = f
        variants.append(v)
        used.append(f)
    soup, maps = join(variants)

    def place(prop):
        k = pre.ref(fa, prop) if fa else None
        if k and k not in pre.tr:
            k = pre.tr_of_go.get(pre.ref(pre.docs[k][1], 'm_GameObject'))
        return pre.world(k)[:3, 3] if k else np.array([0, 0, 9.0])

    size = png_size(folder + '/T_%s_Base.png' % gun)
    sets.append(dict(name=gun, dir=folder, R=size, muzzle=place('muzzle'), port=place('shellEjector'), marks=marks_of(variants[0]),
                     **{k: np.array([variants[vi][k][t] for vi, t in soup]) for k in ('p', 'n', 'uv', 'tan', 'finish')},
                     tag=np.array([variants[vi]['vtag'][t] for vi, t in soup])))
    si = files.index(shown)
    v = variants[si]
    insts.append(dict(name=path, active=1, set=0, rot=np.eye(3), map=maps[si], **{k: v[k] for k in ('p', 'n', 'uv', 'tan')}))

    # ---- attachments
    first = {}
    for g in GUNS:
        p2 = prefab(g)
        for path, active, mesh, mats, t in part_meshes(p2, guids):
            first.setdefault(mesh, (g, p2.world(t)))
    index = {}
    for path, active, mesh, mats, t in part_meshes(pre, guids):
        folder = os.path.dirname(mesh)
        if not folder.startswith(gen + '/Parts/'):
            continue
        sid = os.path.basename(folder)
        here = pre.world(t)
        if mesh not in index:
            fg, bake = first[mesh]
            v = read_variant(mesh, static=bake)
            fin = notes(folder)[v['name']]
            v['finish'] = np.array([fin[s] for s in v['sub']], np.uint8)
            soup, maps = join([v])
            soot = np.array([0, 0, 9.0])
            if 'suppress' in v['name'].lower() or 'silenc' in v['name'].lower():
                lo, hi = v['P'].min(0), v['P'].max(0)
                soot = np.array([(lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, hi[2] + 0.02])
            index[mesh] = (len(sets), maps[0], bake)
            zero = dict(lever=0, pivot=np.zeros(3), radius=0, lo=0, hi=0, side=0, mag=0, magtop=0)
            sets.append(dict(name=sid, dir=folder, R=png_size(folder + '/T_%s_Base.png' % sid), muzzle=soot, port=np.array([0, 0, 9.0]), marks=zero,
                             **{k: np.array([v[k][t2] for _, t2 in soup]) for k in ('p', 'n', 'uv', 'tan', 'finish')},
                             tag=np.zeros(len(soup), np.uint8)))
            used.append(mesh)
        k, m, bake = index[mesh]
        v = read_variant(mesh, static=here)
        # submeshes the engine draws as glass are left out of the picture
        drop = [i for i, f in enumerate(notes(folder)[v['name']]) if f == KEEP and i < len(mats) and see_through(repo, mats[i], guids)]
        keep = ~np.isin(v['sub'], drop)
        v.update({x: v[x][keep] for x in ('p', 'n', 'uv', 'tan')})
        m = m[keep]
        A = here[:3, :3] @ np.linalg.inv(bake[:3, :3])
        rot = unit(A.T).T      # columns made one long: the scale of a mesh is not a turn
        insts.append(dict(name=path, active=int(active), set=k, rot=rot, map=m, **{x: v[x] for x in ('p', 'n', 'uv', 'tan')}))

    o = Out()
    o.i(0x324E5547, len(sets))
    for s in sets:
        o.s(s['name'])
        o.s(s['dir'])
        o.i(s['R'])
        o.f(s['muzzle'])
        o.f(s['port'])
        m = s['marks']
        o.i(m['lever'], m['mag'])
        o.f(np.r_[m['pivot'], m['radius'], m['lo'], m['hi'], m['side'], m['magtop']])
        o.i(len(s['finish']))
        for k in ('p', 'n', 'uv', 'tan'):
            o.f(s[k])
        o.b += s['finish'].astype(np.uint8).tobytes() + s['tag'].astype(np.uint8).tobytes()
    o.i(len(insts))
    for r in insts:
        o.s(r['name'])
        o.i(r['active'], r['set'], len(r['map']))
        o.f(r['rot'])
        o.i(*r['map'])
        for k in ('p', 'n', 'uv', 'tan'):
            o.f(r[k])
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    with open(out_path + '.tmp', 'wb') as f:
        f.write(o.b)
    os.replace(out_path + '.tmp', out_path)

    b = insts[0]['p'].reshape(-1, 3)
    print('%s: %d sets, %d renderers; body %d triangles (joined %d), x %.4f..%.4f y %.4f..%.4f z %.4f..%.4f' %
          (gun, len(sets), len(insts), len(b) // 3, len(sets[0]['finish']), *np.ravel(np.c_[b.min(0), b.max(0)])))
    print('  muzzle', np.round(sets[0]['muzzle'], 4), 'body atlas', sets[0]['R'])
    for r in insts:
        q = r['p'].reshape(-1, 3)
        print('  %-70s %s z %.4f..%.4f y %.4f..%.4f' % (r['name'], 'on ' if r['active'] else 'off', q[:, 2].min(), q[:, 2].max(), q[:, 1].min(), q[:, 1].max()))


if __name__ == '__main__':
    main(*sys.argv[1:4])
