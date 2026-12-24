#!/usr/bin/env python3
"""py -3 gun.py GUN[,GUN..] --out DIR [options]   pictures of the real guns with the real wear code, without Unity (USAGE.md)."""
import argparse, glob, hashlib, os, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.dont_write_bytecode = True
sys.path.insert(0, HERE)
import gunmesh


def find_repo():
    for start in (os.environ.get('LR2_REPO') or HERE, HERE, os.getcwd()):
        d = start
        while True:
            if os.path.isdir(os.path.join(d, 'Assets', 'LR2', 'Editor', 'GunSurface')) and os.path.isdir(os.path.join(d, 'Assets', 'LR2', 'Prefabs')):
                return d
            if os.path.dirname(d) == d:
                break
            d = os.path.dirname(d)
    return None


def digest(*paths, extra=''):
    h = hashlib.sha1(extra.encode())
    for p in paths:
        with open(p, 'rb') as f:
            h.update(f.read())
    return h.hexdigest()[:12]


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('guns', help='Mk18,AK12,AK74N,FAL,SVD,Mk23 or all')
    ap.add_argument('--out', required=True, help='folder for pictures, build and cache')
    ap.add_argument('--repo', default=None)
    ap.add_argument('--look', help='LR2SurfLook.cs under test (default: the repo file)')
    ap.add_argument('--noise', help='LR2SurfNoise.cs (default: the one beside --look, else the repo file)')
    ap.add_argument('--fill', help='replacement for Fill.cs (port of LR2GunSurface.Fill)')
    ap.add_argument('--bake', help='replacement for LR2SurfBake.cs')
    ap.add_argument('--views', default='right,left,hip,aim,receiver,front,macro,holo', help='names, or all')
    ap.add_argument('--cam', help='own view ex,ey,ez:lx,ly,lz:fov[:name] in gun space, metres')
    ap.add_argument('--env', default='field', choices=['field', 'studio', 'overcast', 'dusk'])
    ap.add_argument('--exposure', default='1.0')
    ap.add_argument('--scale', default='1', help='picture size factor, 0.5 = 960x540')
    ap.add_argument('--spp', default='4')
    ap.add_argument('--crop', help='x,y,w,h in pixels of the scaled picture')
    ap.add_argument('--hide', default='Suppressor,Supperssor')
    ap.add_argument('--show', default='', help='parts of renderer names that the prefab keeps off, e.g. ACOG,GripMount')
    ap.add_argument('--baked', action='store_true', help="the game's own baked textures instead of the sources: the check")
    ap.add_argument('--debug', choices=['albedo', 'metal', 'smooth', 'normal', 'mask'])
    ap.add_argument('--suffix', default='')
    ap.add_argument('--threads', default='10')
    ap.add_argument('--cache', help='folder for converted meshes, shape rays and geometry buffers (default: OUT/cache)')
    ap.add_argument('--sheet', action='store_true', help='also a contact sheet of what was rendered')
    a = ap.parse_args()

    repo = os.path.abspath(a.repo or find_repo() or sys.exit('give --repo (or set LR2_REPO)'))
    out = os.path.abspath(a.out)
    if out.lower().startswith(repo.lower() + os.sep):
        sys.exit('--out must be outside the repo (Unity compiles what lies in it)')
    cache = os.path.abspath(a.cache) if a.cache else os.path.join(out, 'cache')
    os.makedirs(cache, exist_ok=True)
    surf = os.path.join(repo, 'Assets', 'LR2', 'Editor', 'GunSurface')
    look = os.path.abspath(a.look) if a.look else os.path.join(surf, 'LR2SurfLook.cs')
    beside = os.path.join(os.path.dirname(look), 'LR2SurfNoise.cs')
    noise = os.path.abspath(a.noise) if a.noise else beside if os.path.exists(beside) else os.path.join(surf, 'LR2SurfNoise.cs')
    fill = os.path.abspath(a.fill) if a.fill else os.path.join(HERE, 'Fill.cs')
    bake = os.path.abspath(a.bake) if a.bake else os.path.join(surf, 'LR2SurfBake.cs')
    env = dict(os.environ, DOTNET_PROCESSOR_COUNT=a.threads, DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_NOLOGO='1')

    # build, only when a source changed
    sources = [look, noise, bake, fill] + [os.path.join(HERE, n) for n in ('Stubs.cs', 'Scene.cs', 'Render.cs', 'Program.cs', 'gun.csproj')]
    stamp = digest(*sources, extra='|'.join(sources))
    build = os.path.join(out, 'build')
    exe = os.path.join(build, 'bin', 'gun.dll')
    mark = os.path.join(build, 'stamp.txt')
    if not (os.path.exists(exe) and os.path.exists(mark) and open(mark).read() == stamp):
        cmd = ['dotnet', 'build', os.path.join(HERE, 'gun.csproj'), '-c', 'Release', '-v', 'q', '-o', os.path.join(build, 'bin'),
               '-p:BaseIntermediateOutputPath=' + os.path.join(build, 'obj') + os.sep,
               '-p:RepoRoot=' + repo, '-p:LookSource=' + look, '-p:NoiseSource=' + noise, '-p:BakeSource=' + bake, '-p:FillSource=' + fill]
        r = subprocess.run(cmd, capture_output=True, text=True, errors='replace', env=env)
        if r.returncode:
            sys.exit(r.stdout + r.stderr)
        open(mark, 'w').write(stamp)
    print('look: ' + look)

    guns = gunmesh.GUNS if a.guns == 'all' else a.guns.split(',')
    for name in guns:
        gun = next((g for g in gunmesh.GUNS if g.lower() == name.lower()), None) or sys.exit('no gun ' + name)
        # the converted mesh, again when a prefab, mesh or note changed
        inputs = glob.glob(os.path.join(repo, 'Assets/LR2/Prefabs/Weapons/*.prefab')) + glob.glob(os.path.join(repo, 'Assets/LR2/Generated/GunSurface/**/*.asset'), recursive=True) \
            + glob.glob(os.path.join(repo, 'Assets/LR2/Generated/GunSurface/**/finishes.txt'), recursive=True)
        key = hashlib.sha1(('|'.join('%s %d %d' % (p, os.path.getmtime(p), os.path.getsize(p)) for p in sorted(inputs))
                            + digest(os.path.join(HERE, 'gunmesh.py'))).encode()).hexdigest()[:12]
        mesh = os.path.join(cache, '%s_%s.gun' % (gun, key))
        if not os.path.exists(mesh):
            gunmesh.main(repo, gun, mesh)
        if a.baked:
            unpack(mesh, cache)
        # what the shape rays depend on: the mesh and the baker
        shape = digest(bake, mesh)
        args = ['dotnet', exe, '--gun', gun, '--mesh', mesh, '--out', out, '--cache', cache, '--stamp', shape, '--views', a.views, '--env', a.env,
                '--exposure', a.exposure, '--scale', a.scale, '--spp', a.spp, '--hide', a.hide or ',', '--show', a.show or ',',
                '--baked', '1' if a.baked else '0', '--suffix', a.suffix or ('_baked' if a.baked else '')]
        for k in ('cam', 'crop', 'debug'):
            if getattr(a, k):
                args += ['--' + k, getattr(a, k)]
        sys.stdout.flush()
        if subprocess.run(args, env=env).returncode:
            sys.exit(1)
    if a.sheet:
        import sheet
        suffix = a.suffix or ('_baked' if a.baked else '')
        for name in guns:
            gun = next(g for g in gunmesh.GUNS if g.lower() == name.lower())
            files = [os.path.join(out, '%s_%s%s.png' % (gun, v, suffix)) for v in (a.views.split(',') if a.views != 'all' else
                     ['right', 'left', 'hip', 'aim', 'receiver', 'receiver_left', 'front', 'mag', 'macro', 'top', 'holo', 'holo_macro'])]
            sheet.make(os.path.join(out, 'sheet_%s%s.png' % (gun, suffix)), [f for f in files if os.path.exists(f)], 2, 960)


def unpack(mesh, cache):
    """the baked PNG textures of every set of the gun as raw bytes, bottom row first"""
    import struct
    from PIL import Image
    Image.MAX_IMAGE_PIXELS = None
    b = open(mesh, 'rb').read()
    n = struct.unpack_from('<i', b, 4)[0]
    at = 8

    def text():
        nonlocal at
        ln = struct.unpack_from('<i', b, at)[0]
        t = b[at + 4:at + 4 + ln].decode()
        at += 4 + ln
        return t

    for _ in range(n):
        name, folder = text(), text()
        at += 4 + 24 + 8 + 32
        nt = struct.unpack_from('<i', b, at)[0]
        at += 4 + nt * (9 + 9 + 6 + 12) * 4 + nt * 2
        for kind, mode in (('Base', 'RGB'), ('Mask', 'RGBA'), ('Normal', 'RGB')):
            src = os.path.join(folder, 'T_%s_%s.png' % (name, kind))
            dst = os.path.join(cache, 'baked_%s_%s.raw' % (name, kind))
            if os.path.exists(dst) and os.path.getmtime(dst) >= os.path.getmtime(src):
                continue
            im = Image.open(src).convert(mode).transpose(Image.FLIP_TOP_BOTTOM)
            with open(dst, 'wb') as f:
                f.write(im.tobytes())


if __name__ == '__main__':
    main()
