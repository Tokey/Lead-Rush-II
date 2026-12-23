# Optimization table: what was applied to the things that already exist

Scope: everything already in the build outside the detail families. The detail families have their own levels in `LR2Detail`.
State: compiled against the assemblies of 7000.0.0b1 (C# 9), reducer and index order run offline on the real meshes. Nothing was run in Unity.
Numbers are triangles unless marked. "[off]" = measured offline.

| technique | applied? | where, or why not | what to measure |
|---|---|---|---|
| Mesh LOD, own levels | YES | `LR2BuildLods` / `LR2MapLods`: all own meshes over 256 triangles, up to 5 levels, first change at max(5 m, 1.3 x diagonal), then every doubling. Error is measured against the old mesh, limit one pixel at 1440 lines and 60 degrees; the measured value goes to 1.3 pixels in a few cases [off] | `["lod"]` in the compare run (needs the line below), screenshots at 5, 10, 20, 40 m |
| Mesh LOD generator of Unity | NO | It gives no error in millimetres and does not hold material lines, bones or loose pieces. Our reducer does all three | - |
| LODGroup limits from measured error | YES | `LR2MapLods.Props`: solid pack props. A change comes between one pixel and half a pixel of measured error, at most 3 x later than today. Leaves, grass and trees are left alone (cards: the shape error says nothing) | table in Logs/LR2_Lods/<map>.txt, columns "m to m" |
| LODGroup cross-fade | YES, for those props and the war debris | `fadeMode = CrossFade`, width 0.1, not animated. HDRP assets allow it, quality levels have it on | first-seen hitches (new shader variant), card time in the fade zone |
| Levels inside a one-level LODGroup | YES | `RS_WarDebris_*` cells: up to 3 levels as children `LR2D_L1`, `LR2D_L2`; the end distance (70 m) stays. The small-piece cells end at 26 m, so levels would not pay | same |
| Whole-map layers cut into cells | YES | `RS_DirtDrifts` (4 maps) and `RS_WarDebris` of the test range: 12 m cells, own bounds, own levels. Before, one mesh of up to 70 m was drawn at full detail from everywhere. Drifts use 0.4 pixel because their edge runs out flat | seam between two cells at different levels, renderer count (+10 to 20 per map) |
| Static batching off on Mesh LOD objects | YES, required | flag removed in the processed scene only; the order is before Unity's own batching (`GetPostprocessOrder` -1000 against 0) | draw calls and main thread before and after |
| Compact vertex layout | YES | position float x3, normal SNorm16 x4, tangent SNorm8 x4, UV float x2: 32 bytes instead of 48. UV stays float: half floats are off by a texel on 4K textures | KB column of the table |
| Index and vertex order | YES | `LR2MeshOrder` (Forsyth), each level alone, then vertices in the order of use. Vertices per triangle [off]: broken wall 1.04 to 0.73, drifts 0.90 to 0.71 | - |
| Coplanar triangles removed | YES | level 0 of own meshes may differ by 0.7 mm: broken wall 2,176 to about 1,080 | look at walls from 1 m |
| Small pieces cast no shadow | YES | still objects under 15 cm, all maps | count in the first line of the table |
| Shadow proxy for existing meshes | NO | would add a renderer to every wall and barrier. The shadow pass draws the level the camera picked, so it already follows the distance | shadow time in the compare run; add proxies only if it is still high |
| Guns and attachments | YES, by a separate batch | `LR2CarriedLods.BakeBatch`: 5 levels, half a pixel, level 0 untouched | skinning time: 20 to 34 % more vertices per mesh [off] |
| Soldiers | WRITTEN, needs a decision | `LR2CarriedLods.SoldiersBatch`: copies with levels in GunSurface/Soldier, both soldier prefabs point to them | poses at 6 to 15 m: elbows, knees, neck line |
| Spent cases | NO | 480 triangles, seen flying for about a second. The floor mesh (`LR2FloorBrass`) copies every vertex, so levels would only cost. Better: build the floor mesh from a 120-triangle case | triangles of "[LR2 Floor Brass]" with 200 cases |
| Bevels, trim materials | not here | belongs to the detail families | - |
| Merging per cell | only for the layers above | walls and barriers can break, each needs its renderer | - |
| Decal / floater meshes | NO | nothing in the existing set needs it | - |
| Cached lamp shadows | NO | walls break and props move; needs a refresh rule for each lamp first | shadow atlas time at night |
| Cached sun shadows | NO | the sun moves with the match clock | - |
| GPU Resident Drawer | NO | measured without gain in B333. It would allow cross-fade of Mesh LOD | retest after the shared props are in: 3 + 3 runs |
| GPU occlusion | NO | needs the drawer; slower in B333 | - |
| Baked occlusion | NO | walls open | - |
| RenderMeshIndirect | NO | few repeats among the existing meshes | - |
| Imposters, HLOD | NO | the maps end at about 80 m, the skyline is made of boxes | - |
| Tessellation, parallax | NO | see technique.md | - |
| Meshlets | NO | not in this Unity | - |
| Texture arrays | NO | HDRP/Lit has no array input | - |

## Triangles of own meshes per map [off]
Sum when every mesh is at one level; meshes with fewer levels keep their last. End distances of debris are not counted.

| map | today | level 0 | 1 | 2 | 3 | 4 | average on the map* |
|---|---|---|---|---|---|---|---|
| Foundry | 376,952 | 252,691 | 174,245 | 108,270 | 68,739 | 49,083 | 317,516 to 103,607 (33 %) |
| Deadsector | 518,130 | 358,644 | 237,588 | 145,859 | 89,312 | 63,623 | 419,580 to 140,867 (34 %) |
| Saltworks | 357,438 | 240,309 | 162,236 | 101,819 | 62,718 | 46,472 | 299,922 to 103,476 (35 %) |
| TestRange | 252,733 | 165,259 | 99,594 | 57,526 | 33,612 | 19,697 | 241,465 to 51,350 (21 %) |

*300 random standing points, all directions, no view culling, war debris left out (its distances differ). `lod/share.py`.

## Commands (one after the other, Unity free)
- `-executeMethod LR2.EditorTools.LR2BuildLods.ReportBatch [-lr2Maps foundry]`: opens each map, does what the build does, checks names, places, colliders and materials, saves nothing. Tables in `Logs/LR2_Lods/`. About 15 to 50 s a map.
- `-executeMethod LR2.EditorTools.LR2CarriedLods.TableBatch`: counts only.
- `-executeMethod LR2.EditorTools.LR2CarriedLods.BakeBatch`: guns; after every bake of the gun surfaces.
- `-executeMethod LR2.EditorTools.LR2CarriedLods.SoldiersBatch`: soldiers.
- `-executeMethod LR2.EditorTools.LR2CarriedLods.RemoveBatch`: guns and soldiers back, from `_Local/LodBackup`.
- Build with `-lr2NoBuildLods`: maps as before, for the comparison build.

## Line to add in LR2CompareRun.Parts
`["lod"] = off => LR2LodSwitch.Hidden = off,` and leave "lod" out of "all" like "detaillod": off means everything at its finest level, so the saving shows as a negative cost. It does not bring back static batching; for that compare two builds.
