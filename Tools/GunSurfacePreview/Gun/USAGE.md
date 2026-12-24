# gun.py: pictures of the real guns with the real wear code, without Unity

Needs: py -3 (numpy, PIL), dotnet 10. No graphics card. At most 10 threads (--threads).
The baked folder Assets/LR2/Generated/GunSurface must exist (meshes, finishes.txt; the PNGs only for --baked).

Tool: `repo/Tools/GunSurfacePreview/Gun/` (after install: `Tools/GunSurfacePreview/Gun/`). It never writes into the repo;
`--out` inside the repo is refused. When it runs from outside the repo, start it from the repo folder, give `--repo`, or set `LR2_REPO`.

## Commands (Git Bash)

    export PYTHONIOENCODING=utf-8
    REPO="h:/Unity Projects/GitHub Repos/LeadRush 2"
    T=C:/Users/soulr/AppData/Local/Temp/claude/s/350168873825/scratchpad/guns
    G=$T/tool/repo/Tools/GunSurfacePreview/Gun

    # today's look
    py -3 $G/gun.py Mk18,AK12 --repo "$REPO" --out $T/tool/today --sheet
    # a variant (copy LR2SurfLook.cs into your folder and edit the copy)
    py -3 $G/gun.py Mk18,AK12 --repo "$REPO" --out $T/designA/out --look $T/designA/LR2SurfLook.cs --sheet
    py -3 $G/gun.py Mk18,AK12 --repo "$REPO" --out $T/designB/out --look $T/designB/LR2SurfLook.cs --sheet
    # A left, B right, same file names
    py -3 $G/sheet.py $T/ab.png --pairs $T/designA/out $T/designB/out
    # one gun, two close views, half size (fastest loop)
    py -3 $G/gun.py Mk18 --repo "$REPO" --out $T/designA/out --look $T/designA/LR2SurfLook.cs --views receiver,holo_macro --scale 0.5
    # the check: the game's own baked textures through the same renderer
    py -3 $G/gun.py Mk18 --repo "$REPO" --out $T/tool/check --baked

## Options
- guns: Mk18, AK12, AK74N, FAL, SVD, Mk23, or all.
- `--views`: right,left,hip,aim,receiver,receiver_left,front,mag,macro,top,holo,holo_macro, or all.
  Cameras as in LR2GunSurfaceShots; holo and holo_macro look at the holographic sight housing.
- `--cam ex,ey,ez:lx,ly,lz:fov:name` own view in gun space, metres (Mk18 bore y=0.010, muzzle z=0.517).
- `--crop x,y,w,h` part of the picture; `--scale 0.5`; `--spp 9` smoother edges (square numbers).
- `--env field` (default, fitted to the engine's pictures), `studio` (soft boxes, shows wear in shade), `overcast`, `dusk`.
- `--exposure 1.6` brighter. Keep the same value for both variants.
- `--debug albedo|metal|smooth|normal|mask`.
- `--hide` (default: suppressors), `--hide ,` shows all the prefab shows; `--show ACOG,GripMount` adds parts the prefab keeps off.
- `--cache DIR` share converted meshes, shape rays and geometry buffers (default OUT/cache). It grows fast
  (up to 100 MB per 1080p view): delete it any time.
- Variant files: `--look`, `--noise` (default: LR2SurfNoise.cs beside --look if there, else the repo's), `--fill`, `--bake`.

## Times (measured, 16-thread machine, 10 used)
- First run per gun and out folder: build + 45 to 60 s of shape rays (pistol 17 s). Cached after that.
- Mk18, all 12 views at 1920x1080 with shape cached: 37 s. Two views after a look change: about 5 s.

## What is exact and what is not
- Exact: each sample shows the texel the bake would make (same atlas, texel size, edges, shape rays, finishes, marks).
  Against the game's baked textures, the mean difference on the gun is 0.6 to 1.6 of 255 (6 guns, 3 views, 12-24).
- `Fill.cs` is a hand port of `LR2GunSurface.Fill` and `Marks.At`. If someone changes those (bevel width, soot, arc),
  change Fill.cs too. New fields in `LR2SurfLook.In` are zero until Fill.cs sets them.
- `Marks.From` and the soot points are in gunmesh.py. Changes to finishes (`FinishOf`) need a bake: the tool reads finishes.txt.
- Not the engine: no screen-space occlusion, reflection probes, bloom, TAA, mip maps or HDRP's specular anti-aliasing
  (distant glints look a little sharper). Sky, ground and clouds are stand-ins. Shadow side is slightly bluer.
- Glass, reticles and stickers are not textured: glass is left out, other kept parts are flat dark.
