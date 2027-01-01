"""Bakes the bolt rifle's licensed mesh (Assets/KinemationDemo, not in the repository) into the loose files the game reads:
   py -3 -I Tools/bake_gun_meshes.py [project root with the asset] [project root to write into]
Writes Assets/StreamingAssets/LR2/Guns/l115.bytes (git ignores it). The asset's colour map is flat: it only says which
faces are stock and which are steel, so each triangle gets that as its surface (0 steel, 1 stock, 2 cartridge). Run once on a machine
that has the asset, before a build. Without the files the rifle is drawn with the game's own simpler model."""
import os, struct, sys, zlib
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = sys.argv[1] if len(sys.argv) > 1 else HERE
DST = sys.argv[2] if len(sys.argv) > 2 else HERE
ASSET = SRC + '/Assets/KinemationDemo/Meshes/Weapons/L115A3'
OUT = DST + '/Assets/StreamingAssets/LR2/Guns'


def parse(path):
    """Binary FBX to nested (name, properties, children)."""
    d = open(path, 'rb').read()
    wide = struct.unpack_from('<I', d, 23)[0] >= 7500

    def node(o):
        if wide: end, n, _ = struct.unpack_from('<QQQ', d, o); o += 24
        else: end, n, _ = struct.unpack_from('<III', d, o); o += 12
        ln = d[o]; o += 1
        name = d[o:o + ln].decode(); o += ln
        if end == 0: return None, o
        props = []
        for _ in range(n):
            t = chr(d[o]); o += 1
            if t in 'YCIFDL':
                f = {'Y': '<h', 'C': '<?', 'I': '<i', 'F': '<f', 'D': '<d', 'L': '<q'}[t]
                props.append(struct.unpack_from(f, d, o)[0]); o += struct.calcsize(f)
            elif t in 'SR':
                n2 = struct.unpack_from('<I', d, o)[0]; o += 4
                v = d[o:o + n2]; o += n2
                props.append(v.decode('utf-8', 'replace') if t == 'S' else v)
            else:
                _, enc, cl = struct.unpack_from('<III', d, o); o += 12
                raw = d[o:o + cl]; o += cl
                if enc: raw = zlib.decompress(raw)
                props.append(np.frombuffer(raw, dtype={'f': '<f4', 'd': '<f8', 'l': '<i8', 'i': '<i4', 'b': 'u1'}[t]))
        kids = []
        while o < end:
            k, o = node(o)
            if k is None: break
            kids.append(k)
        return (name, props, kids), end

    o, top = 27, []
    while o < len(d):
        k, o = node(o)
        if k is None: break
        top.append(k)
    return {k[0]: k for k in top}


def child(n, name):
    return next((k for k in n[2] if k[0] == name), None)


def main():
    T = parse(ASSET + '/L115A3.FBX')
    objs = {k[1][0]: k for k in T['Objects'][2]}
    conns = [k[1] for k in T['Connections'][2]]
    label = lambda i: objs[i][1][1].split('\0')[0]
    geo = next(o for o in objs.values() if o[0] == 'Geometry' and o[1][2] == 'Mesh')
    V = child(geo, 'Vertices')[1][0].reshape(-1, 3)
    bone_of = np.array(['Root'] * len(V), dtype=object)
    for i, o in objs.items():
        if o[0] != 'Deformer' or o[1][2] != 'Cluster' or child(o, 'Indexes') is None: continue
        bone = next(label(c[1]) for c in conns if c[0] == 'OO' and c[2] == i and c[1] in objs)
        bone_of[child(o, 'Indexes')[1][0]] = bone
    part_of_bone = {'Mag': 'mag', 'Ammo': 'mag', 'Charger': 'bolt', 'Handle': 'bolt', 'Trigger': 'trigger'}

    idx = child(geo, 'PolygonVertexIndex')[1][0]

    def layer(tag, values, index, width):
        e = child(geo, tag)
        by_vertex = child(e, 'MappingInformationType')[1][0] != 'ByPolygonVertex'
        a = child(e, values)[1][0].reshape(-1, width)
        ind = child(e, index)
        ind = ind[1][0] if ind is not None and child(e, 'ReferenceInformationType')[1][0] == 'IndexToDirect' else None
        return lambda pv, v: a[(ind[v if by_vertex else pv]) if ind is not None else (v if by_vertex else pv)]

    normal = layer('LayerElementNormal', 'Normals', 'NormalsIndex', 3)
    uv = layer('LayerElementUV', 'UV', 'UVIndex', 2)
    mats = child(child(geo, 'LayerElementMaterial'), 'Materials')[1][0]
    paint = np.asarray(Image.open(ASSET + '/Materials/L115A3_color.TGA').convert('RGB'), float)

    # FBX (Z up, barrel along -Y, centimetres) to the gun's frame (metres, +X right, +Y up, +Z muzzle), origin at the trigger
    trigger = np.array((0.0, 7.48, -5.02))
    turn = np.array(((-1, 0, 0), (0, 0, 1), (0, -1, 0)), float)
    parts = {}
    poly, pi = [], 0
    for pv, v in enumerate(idx):
        last = v < 0
        poly.append((pv, int(-v - 1 if last else v)))
        if not last: continue
        part = part_of_bone.get(bone_of[poly[0][1]], 'body')
        if len(mats) > 1 and int(mats[pi]) == 1:
            m = 2
        else:
            u, w = np.mean([uv(c_pv, c_v) for c_pv, c_v in poly], axis=0) % 1.0
            px = paint[min(int((1 - w) * paint.shape[0]), paint.shape[0] - 1), min(int(u * paint.shape[1]), paint.shape[1] - 1)]
            m = 1 if px[0] > px[2] * 1.5 and px[0] > 70 else 0
        for a in range(1, len(poly) - 1):
            for c_pv, c_v in (poly[0], poly[a + 1], poly[a]):          # turned round: the mapping mirrors
                p = turn @ (V[c_v] - trigger) * 0.01
                n = turn @ normal(c_pv, c_v)
                n = n / (np.linalg.norm(n) + 1e-12)
                parts.setdefault(part, {}).setdefault(m, []).append((*p, *n))
        poly, pi = [], pi + 1

    os.makedirs(OUT, exist_ok=True)
    with open(OUT + '/l115.bytes', 'wb') as f:
        text = lambda s: f.write(struct.pack('<B', len(s)) + s.encode())
        f.write(b'LR2M' + struct.pack('<i', len(parts)))
        for name, subs in parts.items():
            text(name)
            all_ = np.round(np.array([c for m in sorted(subs) for c in subs[m]], np.float32), 6)
            unique, back = np.unique(all_, axis=0, return_inverse=True)
            f.write(struct.pack('<i', len(unique)) + unique.astype('<f4').tobytes())
            f.write(struct.pack('<i', len(subs)))
            o = 0
            for m in sorted(subs):
                n = len(subs[m])
                f.write(struct.pack('<ii', m, n) + back.reshape(-1)[o:o + n].astype('<i4').tobytes())
                o += n
            print(name, 'vertices', len(unique), 'triangles', len(all_) // 3, 'box', np.round(all_[:, :3].min(0), 3), np.round(all_[:, :3].max(0), 3))


if __name__ == '__main__':
    main()
