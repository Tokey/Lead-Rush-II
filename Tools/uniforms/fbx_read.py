"""Just enough of the binary FBX format to get a skinned soldier's triangles, UVs, bind pose and bone places."""
import struct
import zlib
import numpy as np


def _prop(f, d, p):
    t = d[p:p + 1]
    p += 1
    if t in b'YCBIFDL':
        fmt = {b'Y': '<h', b'C': '<b', b'B': '<b', b'I': '<i', b'F': '<f', b'D': '<d', b'L': '<q'}[t]
        return struct.unpack_from(fmt, d, p)[0], p + struct.calcsize(fmt)
    if t in b'fdlibc':
        n, enc, size = struct.unpack_from('<III', d, p)
        p += 12
        raw = d[p:p + size]
        if enc:
            raw = zlib.decompress(raw)
        dt = {b'f': '<f4', b'd': '<f8', b'l': '<i8', b'i': '<i4', b'b': '<i1', b'c': '<u1'}[t]
        return np.frombuffer(raw, dt, n), p + size
    if t in b'SR':
        n = struct.unpack_from('<I', d, p)[0]
        return d[p + 4:p + 4 + n], p + 4 + n
    raise ValueError(t)


class Node:
    def __init__(self, name, props):
        self.name, self.props, self.kids = name, props, []

    def all(self, name):
        return [k for k in self.kids if k.name == name]

    def one(self, name):
        for k in self.kids:
            if k.name == name:
                return k
        return None


def _node(f, d, p, wide):
    fmt = '<QQQB' if wide else '<IIIB'
    end, count, _, nlen = struct.unpack_from(fmt, d, p)
    p += struct.calcsize(fmt)
    if end == 0:
        return None, p
    name = d[p:p + nlen].decode('latin1')
    p += nlen
    props = []
    for _ in range(count):
        v, p = _prop(f, d, p)
        props.append(v)
    n = Node(name, props)
    while p < end:
        k, p = _node(f, d, p, wide)
        if k is None:
            break
        n.kids.append(k)
    return n, end


def read(path):
    d = open(path, 'rb').read()
    version = struct.unpack_from('<I', d, 23)[0]
    p, root = 27, Node('root', [])
    while p < len(d):
        n, p = _node(path, d, p, version >= 7500)
        if n is None:
            break
        root.kids.append(n)
    return root


def _name(v):
    return v.split(b'\x00\x01')[0].decode('latin1')


class Mesh:
    pass


def meshes(path):
    """Skinned meshes by model name: tris (n,3 vertex ids), pos (v,3, metres, y up), uv (n,3,2), nrm (n,3,3),
    mats (n) and mat_names; and bones: name -> bind place in the same space."""
    root = read(path)
    objs = root.one('Objects')
    by_id = {o.props[0]: o for o in objs.kids}
    parents = {}
    for c in root.one('Connections').kids:
        parents.setdefault(c.props[1], []).append(c.props[2])
    kids = {}
    for c, ps in parents.items():
        for p in ps:
            kids.setdefault(p, []).append(c)

    scale = 1.0
    gs = root.one('GlobalSettings').one('Properties70')
    for pr in gs.all('P'):
        if pr.props[0] == b'UnitScaleFactor':
            scale = pr.props[4] * 0.01

    bones = {}
    for o in objs.all('Deformer'):
        link = o.one('TransformLink')
        if link is None:
            continue
        for k in kids.get(o.props[0], []):
            m = by_id.get(k)
            if m is not None and m.name == 'Model':
                bones[_name(m.props[1]).split(':')[-1]] = np.array(link.one('TransformLink') if False else link.props[0]).reshape(4, 4)[3, :3] * scale

    out = {}
    for g in objs.all('Geometry'):
        if g.one('PolygonVertexIndex') is None:
            continue
        model = next((by_id[p] for p in parents.get(g.props[0], []) if p in by_id and by_id[p].name == 'Model'), None)
        if model is None:
            continue
        v = np.array(g.one('Vertices').props[0]).reshape(-1, 3) * scale
        pvi = np.array(g.one('PolygonVertexIndex').props[0])
        uvl = g.one('LayerElementUV')
        uvs = np.array(uvl.one('UV').props[0]).reshape(-1, 2)
        uvi = np.array(uvl.one('UVIndex').props[0]) if uvl.one('UVIndex') is not None else np.arange(len(pvi))
        nl = g.one('LayerElementNormal')
        nr = np.array(nl.one('Normals').props[0]).reshape(-1, 3)
        by_vertex = nl.one('MappingInformationType').props[0] in (b'ByVertice', b'ByVertex')
        nidx = np.array(nl.one('NormalsIndex').props[0]) if nl.one('NormalsIndex') is not None else None
        ml = g.one('LayerElementMaterial')
        mm = np.array(ml.one('Materials').props[0])
        tris, tuv, tn, tm = [], [], [], []
        start, poly = 0, 0
        for i, ix in enumerate(pvi):
            if ix >= 0:
                continue
            corners = list(range(start, i + 1))
            vid = [int(pvi[c]) if pvi[c] >= 0 else int(~pvi[c]) for c in corners]
            for t in range(1, len(corners) - 1):
                trip = (0, t, t + 1)
                tris.append([vid[j] for j in trip])
                tuv.append([uvs[uvi[corners[j]]] for j in trip])
                ni = [vid[j] if by_vertex else corners[j] for j in trip]
                if nidx is not None:
                    ni = [nidx[k] for k in ni]
                tn.append([nr[k] for k in ni])
                tm.append(mm[poly] if len(mm) > 1 else mm[0])
            start, poly = i + 1, poly + 1
        m = Mesh()
        m.tris = np.array(tris)
        m.uv = np.array(tuv)
        m.pos = v
        m.nrm = np.array(tn)
        m.mats = np.array(tm)
        m.mat_names = [_name(by_id[k].props[1]) for k in kids.get(model.props[0], []) if k in by_id and by_id[k].name == 'Material']
        out[_name(model.props[1])] = m
    return out, bones
