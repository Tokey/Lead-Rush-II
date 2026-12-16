# LR2BevelBox - bevelled box mesh data generator (B236 option 1)

Files (this folder): `LR2BevelBox.cs` (generator, harness-compiled, no engine objects), `LR2BevelBox.Unity.cs` (thin Mesh wrapper, NOT compiled by the harness), `harness/` (net10.0 console, references UnityEngine.CoreModule.dll; its math types work outside the engine), `harness_output.txt` (full PASS/FAIL log), two OBJ files (world space, scaled).

## Public API (namespace LR2.EditorTools)
- `LR2BevelBox.Build(sx, sy, sz, radius, segments, chipSeed, chipProbability)` -> `LR2BevelMeshData` (vertices, normals, uv, colors32, triangles, worldSize, radiusUsed, segments).
- `LR2BevelBox.ClampRadius(sx,sy,sz,r)` -> r clamped to 0.45 * smallest dimension (min 1e-5).
- `LR2BevelBox.QuantizeMm(v)` / `QuantizeSize(v)` -> size quantised to 1 cm below 1 m, 5 cm from 1 m (millimetres / metres, at least 10 mm); relative error <= 5 % for sizes >= 10 cm.
- `LR2BevelBox.BuildFromKey(key)` -> mesh data, a pure function of the key (what the wrapper uses).
- `LR2BevelBox.MakeKey(...)` -> `LR2BevelKey` struct (IEquatable, usable as Dictionary key); `MakeKeyString(...)` -> "SM_LR2_Bevel_{mmx}_{mmy}_{mmz}_r{mm}_n{n}_c{seed}_p{prob%}".
- Wrapper: `LR2BevelBoxUnity.ToMesh(data,name)`, `GetOrBuild(cache,size,r,n,seed,prob)` (builds with BuildFromKey).

## Design and numbers
- Geometry is a true rounded box of the WORLD size, divided per axis by the size: anisotropic in unit space, round and r metres wide in the world. Bounds are exactly +-0.5 (face vertices are set to exactly +-0.5 and clamped).
- Topology: 8 corner patches (triangular lattice, n segments per side, directions normalize(sin(90*i/n), sin(90*j/n), sin(90*k/n)), uniform angle on every arc), 12 strips (n quads wide, one quad long, from patch to patch), 6 flat faces (one quad each). Closed, Euler characteristic 2.
- Normals: world normal = lattice direction (exact axis on flat faces); stored = normalize(S * n_world), so Unity's inverse transpose gives n_world back. Strips and patches share lattice vertices with the faces, so the normal field is continuous: no seam.
- Vertex duplication (and why): a vertex is duplicated per (UV owner face, patch flag). UV owner: the face whose axis dominates the triangle; each triangle uses its owner's 0..1 projection of the unit-cube position (u,v oriented like Unity's cube seen from outside), so bevel UVs continue the face they border and nothing smears across a corner. The patch flag duplicates the patch vertices so the corner mask G can be 1 in the patch and 0 on strips/faces. Duplicates have identical position and normal (bitwise), so there is no visible crack.
- Vertex count: n=1: 72, n=2: 152, n>=2: V = 4n^2 + 44n + 48 (exact for n=2..8; n=3: 216, n=4: 288). Triangles = 12 + 24n + 8n^2 (n=2: 92). (Welded positions are only 24 / 48 / 80 for n=1 / 2 / 3.) For n=2: 152 vertices, inside the asked 100..220.
- Colours: R = edge mask = atan2(2nd largest, largest dir component)/45deg (0 on faces, 1 on the strip centre line; n=3 has no vertex on the centre line, max 0.67; n=1 chamfer has no centre vertex so R ramps 0 -> 1 across the strip); G = 255 on corner-patch vertices, 0 elsewhere; B = unit y + 0.5 (0 bottom, 1 top, follows chips); A = 255.
- Winding: decided once from the un-chipped geometry (normal must point away from the box centre), cross(b-a, c-a) points outward = Unity front face.
- Determinism: integer hash (murmur-style finaliser), no System.Random.
- Cache key: size quantised to 1 cm (<1 m) / 5 cm (>=1 m), radius to 1 mm after clamping, segments, chip seed and probability in 1% steps (at least 1% if chips requested; seed/prob forced to 0 when chipProbability <= 0).

## Chips (simplified, see limits)
Each of corners 1..6 chips with probability p: its patch is translated rigidly inward by 4..10 cm WORLD (capped to 0.35 * smallest dimension, shift capped to 0.3 * inner half-size per axis, axes thinner than 2 cm inner half-size are not shifted) along the corner diagonal. Each strip end (24) chips with probability p: the patch is translated along the edge diagonal (two axes), so the dent tapers along the strip. +-2.5 % r hash jitter per vertex. Corners 0 and 7 are never chipped so the mesh keeps touching all six planes. Chipped vertices get normals = area-weighted average of their final triangles; vertices that stay on their face plane keep the exact axis normal.

## Run
`cd harness && dotnet run -- ..` (writes harness_output.txt and the two OBJ files into the folder given as argument). Exit code 0 if all pass.
Verifier harness: `cd harness2 && dotnet run -- ..` (writes harness2_output.txt = failures only plus the summary; set VERBOSE=1 to print every PASS). `wrappercheck/` is a compile-only project (netstandard2.1, LangVersion 9, real UnityEngine.CoreModule.dll) that compiles LR2BevelBox.cs together with LR2BevelBox.Unity.cs: `cd wrappercheck && dotnet build`.

## Results (from harness_output.txt)
72 cases (6 sizes x r 0.025/0.06 x n 1,2,3 x chips off/on) x 10 checks + 3 key/determinism checks: **SUMMARY pass=795 fail=0** (ten checks: arrays, bounds == unit cube < 1e-6, vertices inside, closed + consistent winding via welded positions (Euler = 2), triangles face away from centre (chips: cos > -0.35), min area >= 1e-10, stored normals unit, normals within a limit of adjacent triangles, exact axis normals on flat face vertices, bevel width == r within 2% for all 6 axis pairs, uv in 0..1 + alpha 255).
Normal-angle limits used: n=1 55 deg, n=2 36 deg, n=3 35 deg, chips 90 deg. These are the geometric minima of the topology, not slack: a one-segment chamfer has face normals 45 deg (strip) / 54.7 deg (corner) away from the facet; n=2 corner centre facet is 35.26 deg from its vertices.

## Known limits
- 35 deg normal rule cannot hold for n=1 (54.7) and is 35.3 for n=2.
- Chip notches are rigid dents of a corner patch (taper along the strip), not irregular mid-edge bites: a clean notch in the middle of an edge would need extra vertices on the neighbouring face edges (T-junctions otherwise). Chips visibly move a face corner out of its plane (face quad becomes two slightly tilted triangles).
- Mesh is built for the quantised size when using GetOrBuild; the bevel on the real scaled box is wider/narrower by the relative quantisation error (<= 5 % for sizes >= 10 cm, e.g. 4 % for a 0.12 m wall). Build() called directly with the exact size is exact.
- UV: bevel UVs reach 0 and 1 at the silhouette, the flat part covers [r/size, 1-r/size].
- Unity wrapper and the 5-line math check were run on the real UnityEngine.CoreModule.dll in the console; the wrapper itself was never compiled.

## Verification (independent verifier, second harness `harness2/Tests2.cs`)
Result on the final code: harness 1 `SUMMARY pass=795 fail=0`; harness 2 `SUMMARY2 pass=11468 fail=0` (680 mesh cases = 200 random from an integer hash (sizes 2 cm..12 m log-uniform per axis, r 0..25 cm, n 1..4, chips on in half) + 480 limit cases (8 sizes incl. 2 cm sheets, 1 mm slab, 50 x 50 x 0.3, 0.25 x 3 x 10; r in 0, 1e-4, 0.03, 0.2, 5, -1; n in 1, 2, 3, 4, 8; chips off/on), up to 18 checks each, plus vertex/triangle count formulas n=1..8, n=0/99 clamping, key tests, determinism). The wrapper compiles against the real CoreModule (netstandard2.1, C# 9, 0 warnings, 0 errors); it was not run (needs the engine).
The same 680 cases on the ORIGINAL code are kept in `orig/harness2_baseline_on_original_code.txt` (1331 failures, all in the defects below).

Checks that found nothing wrong (honest list): bounds exactly +-0.5 as floats (not just 1e-6), all vertices finite, no unused vertices, closed 2-manifold with consistent winding (welded bitwise), Euler 2, every triangle clockwise-from-outside (cross(b-a,c-a) points outward = Unity front face; the brief's "counter-clockwise" remark is the right-handed view of the same thing), no zero-area triangles even at r = 1e-5, every vertex exactly r (world metres) from the inner box, stored normals = analytic rounded-box normal after Unity's inverse transpose (checked at (0.25,3,10), error < 0.05 deg; the test fails if normals are stored unscaled), bevel exactly r wide on all six axis pairs, shading normals continuous: for every shared edge, interpolated normals sampled from both triangles at 5 positions agree < 0.1 deg, radius clamp 0.45 * min side (r=0, r<0, r=5, 2 cm sheets), chips keep topology, stay inside the cube, only move vertices inward, never invert a triangle against the un-chipped surface, determinism, vertex counts.

### Defects found and fixed
1. UVs mirrored on all six faces (680 / 680 cases, found with a uv-winding test and a dP/du x dP/dv test). Unity is left-handed, seen from outside screen-right = cross(up, view); the maps for +-x and +-z were reversed and +-y had v mirrored. Fixed in FaceUV: +x u=+z, -x u=-z, +z u=-x, -z u=+x (v=+y), +y u=+x v=+z, -y u=-x v=+z. Assumes Unity's primitive cube is not mirrored from outside (true to my knowledge, cannot be checked without the engine; a one-line swap if wrong).
2. Cache key too coarse: 5 cm grid gave up to 17.9 % relative size error (0.1 m part -> 0.10 or 0.15), i.e. a bevel up to 20 % wider/narrower and normals off on thin walls. Now 1 cm below 1 m, 5 cm above (<= 5 % for sizes >= 10 cm), key stores millimetres.
3. GetOrBuild built with the raw radius, chip probability and the key only partly describing the mesh (two inputs with the same key could build different meshes, cache returns whichever came first). New `BuildFromKey` makes the mesh a pure function of the key (test: 3000 random inputs, all key collisions give identical meshes). A tiny chip probability (0.004) rounded to 0 % but kept a seed (key differed from "no chips", build differed from the key): now at least 1 %.
4. Stacked chips exceeded the documented 4..10 cm: a corner chip plus two edge chips on the same patch moved it up to 0.26 m on a 1 m box. Total move per patch now capped at the chip depth limit (<= 10 cm + 2.5 % r jitter).
5. NaN / negative inputs: `ClampRadius` and the size guards let NaN through (NaN mesh). Now `!(x >= min)` guards.
6. Test harness 1 had no UV orientation check, so defect 1 passed 795 checks; its key test was adapted to the new quantisation.

### Still open (cosmetic / by design)
- Chips with n=1 (single chamfer facet) or a notch deeper than the bevel is wide (r 2.5 cm, chip 4..10 cm): a few chipped-vertex shading normals are > 90 deg from one adjacent facet (max 3.8 % of triangle corners, test limit 5 %), and some triangles tilt up to ~84 deg against the un-chipped surface (none inverted). Looks like a hard notch; no cracks.
- Chip is a taper dent of a rigid patch, not a mid-edge bite (as documented). A chipped face corner leaves its plane (two tilted triangles).
- UV: the Unity cube's texture covers the whole face; here the flat part covers [r/size, 1-r/size] (slight squeeze), the UV is discontinuous along each strip centre line (owner switches), irrelevant for triplanar materials.
- n=1 colours/normals: chamfer is smooth-shaded (face normals blended across the strip), not a hard chamfer.
- Duplicated-identical vertices exist only for perfectly symmetric sizes (cubes), 4 of 216 at n=3: harmless.
- Wrapper not run in the engine; RecalculateTangents is called after the normals are set and does not touch them.