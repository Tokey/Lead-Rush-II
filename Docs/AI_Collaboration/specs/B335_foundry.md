# Foundry map redesign plan (B335)

Sources read: `LR2MapBuilder.ExtraMaps.cs` (BuildFoundry, lines 316-516), `LR2MapBuilder.cs` (AddPlayerClipBox, Container, SetupDestructibleProps, AddWarTornWallDetails), `LR2MapBuilder.Practicals.cs` (FoundryLamps), `LR2MapBuilder.Reskin.cs`, `LR2MapBuilder.WarTornMaps.cs`, `DestructibleProp.cs`, `WallBreach.cs`, `LR2MapGameplayFingerprint.cs`. Anything marked (inferred) is my reading, not read from code. I could not run Python (not installed in this shell), so the area figures were computed in PowerShell.

## 1. Current layout

**Play area.** `pMin/pMax = (-28,-28)..(28,28)`, a 56 x 56 m square (3136 m2), seed 7042.

**Boundary.** There are two parts.
- **Visible walls.** `Structures/Boundary` holds four wall boxes: `WallN` (0, 2.55, 28.5) length 57.5, `WallS` (0, 2.55, -28.5), `WallW` (-28.5, 2.55, 0) length 56.5 yaw 90, `WallE` (28.5, 2.55, 0). Each is 5.2 m high and 0.55 m thick. Each carries a warped mesh (`GetWarpedWallMesh`, seeds 301-304) on a kept BoxCollider, plus `AddWarTornWallDetails` (rubble chunks, no rebar).
- **Real enforcement.** `AddPlayerClipBox(pMin, pMax, 11)` builds four straight PlayerClip boxes at x/z = ±28.3 and a ceiling at y = 11.2 (nav-ignored). Bullets and sight lines pass through them. This is the true limit.

**Wall breaches.** `WallBreach` (B324) finds children of `Structures/Boundary` named `Wall*` that have a BoxCollider, and rebuilds them as 5 cm cell walls with 2-4 breaches each (at 1.05-2.5 m height, never passable). It works at runtime on `LR2_Foundry`. Any new edge stretch that should keep breaches and shot holes has to be a box-collider wall named `Wall*` under `Boundary`.

**Ground.**
- Four y=0 slabs 0.5 m thick: `FloorN` (0,-0.25,22) 60x16, `FloorS` (0,-0.25,-22), `FloorW` (-18,-0.25,0) 25x28, `FloorE` (18,-0.25,0).
- A central trench: x ±5.5, z ±14, `TrenchFloor` at y=-1.75 (walking floor -1.5), enclosed by eight retaining boxes (`RetW_N` etc.) and four `Stairs` ramps: `RampTrenchN/S` (z ±9.5 to ±14, 4.6 wide) and `RampTrenchW/E` (x ±2.5 to ±5.5, 3.6 wide).
- Two pipe bridges at z = ±7.5 (y=3.1, x ±6.5) on stanchions at x ±6.2. A steam particle system runs along the trench.

**Buildings and areas.**
- **North Pump Hall.** x -13..13, z 16..25, walls 6.2 m high, roof, bay-door openings (inferred: the Vector4 openings are position/width/sill/height). Inside: two `SM_PipeMadule3` generators at x ±6.5 and a console. Bravo spawns here.
- **South Turbine Shed.** The same, at z -25..-16. Alpha spawns here.
- **East Catwalk** (y=2.95). `CatDeck` x 15.7..19.3, z ±10. `CatDeckOut` x 19.3..23.7, z ±4. Three pillars at z = -8, 0, 8. Stairs `CatStairsN/S` from z ±14.5 up to ±10. Overlook tactical point at (17.5, 3.08, 0) and a flag at (18, 3.04, 0).
- **West Container Maze.** `ContW1` (-16, 0, 6), `ContW2` (-16, 0, -6) yaw 12, `ContW3` (-23, 0, 0) yaw 90, `ContW2_Top` stacked at y=2.59. Containers are 6.06 x 2.59 x 2.44 warped boxes, not destructible. West Turbine Aisle flag at (-16, 0.04, 0).
- **Background** (`_background`, non-playable, x/z outside ±28): silos at (-37,15), (-37,-15), (37,14); a cylinder building (37,-14); cranes at (-20,36) and (20,-36). `LR2Vista` adds a far vista (power line, cooling towers, haze, hills).

**Lanes.**
- **N-S trench lane:** x ≈ 0, z -28..28, through both halls and the trench.
- **West maze lane:** x -28..-8.
- **East catwalk lane:** x 8..28 (ground below and the deck above).
- **Yard crosses** at z ≈ ±10..±14, between the halls and the trench ramps.

**Spawns.**
- Team Alpha: (-3.8,-20.5), (-1.3,-22.5), (1.3,-22.5), (3.8,-20.5).
- Team Bravo: the mirror at z +20.5/+22.5.
- Neutral: (0,18), (0,-18), (19,3.08,0) on the catwalk, (-16,0).
- B46 designed these as "0/16 spawn-to-spawn line of sight".
- Tactical points: Overlook (17.5,3.08,0), Choke (0,-1.45,0), Patrol (0,±18) and (-16,0).
- Ammo crates: (-10.5,-5.5), (10.5,5.5). Grenade station: (-15, 0.01, 3).
- Flags: Trench (0,-1.48,0), North Bay (0,17.5), South Bay (0,-17.5), West Aisle (-16,0), East Overlook (18,3.04,0).

**Cover.**
- 15 `_props` entries placed by hand:
  - 6 `SM_Jersey`: (±8.5, ±4) yaw 90, plus (0,-1.5,±4.5) in the trench.
  - 2 `SM_Barrel_01` in the trench.
  - 2 `SM_Gascylender` at (11.5,9) and (-11.5,-9).
  - `SM_Crate_01` (-12,0), `SM_Woodpallet_1` (12,0), `SM_Cablespool` on the catwalk, `SM_Barrel_02` (-20,12), `SM_Barrel_04` (20,-12).
- Catwalk: `CatCoverCrate`, two `StairPocket` jerseys, `CatwalkOccluderS`, `SM_BigPipe`.
- Four burning barrels (`SpawnBurningBarrel`): (-8.5,11), (8.5,-11), (-13.5,-5.5), (11.5,6.5).
- Plus the gameplay cover points from `GenerateCoverPoints(..., {-1.2, 0.35, 3.3})`.

**Destructible today.** `SetupDestructibleProps` adds `DestructibleProp` to every `_props` child and to `_structures` children whose names contain Glass, Desk, Crate, Barricade, etc. In practice on Foundry:
- The 15 props above, plus `CatCoverCrate`.
- `StairPocket*` (name matches "Jersey"? No; it is "StairPocket", so it is not breakable (inferred)).
- Hit points: 65 for explosive barrels and gas cylinders (blast radius 5.5, damage 90), 85 wood, 75 plastic, 120 metal, 200 concrete (Jersey).
- On death the prop shatters into pooled debris chunks and its colliders turn off.
- Floor-level solid cover gets a carving `NavMeshObstacle`.
- There is no per-chunk or per-segment break. Halls, containers, bridges, retaining walls, ground and the boundary are all indestructible except `WallBreach` holes (shots, grenades and burning drums).

**Debris pool.** `MaxPooledChunks` is 48, or 96 with `LR2BreakHull`.

## 2. Problems

- **Square silhouette.** All four walls are straight and axis-aligned. The PlayerClip box is a perfect 56 m square, with corners right where the yard floodlights stand (±18, ±18).
- **Boxy floor.** The floor is four rectangular slabs, the halls are 26 x 9 m rectangles, and the trench is a rectangle. The 4 m wide strips between the halls' outer walls (z 25) and the north/south walls (z 28.5) are dead alleys, and the catwalk's far end sits 4.3 m from the east wall.
- **Boxy background.** The silos and cranes are placed in a ring just outside the square at ±37 and ±36, so they echo the square.
- **Sight lines to preserve:**
  - the trench N-S axis (x ±2, z ±28);
  - the hall to trench ramp view (z ±14 to ±9.5) used by spawn-to-spawn B46 (spawns must stay at 0 LOS);
  - the catwalk overlook (17.5, 3.08, 0) down to the trench (x 0) and across to the west maze (x -16);
  - the west aisle (x -28..-8, z 0) as a long lane;
  - the pipe bridges at z ±7.5 as overhead cover.

## 3. New organic boundary

**Outline polygon** (x,z, clockwise seen from above, x right, z up). Area 3697 m2, which is +17.9 % over 3136 m2 (my computation).

```
(-17,31) (-6,32.5) (7,32) (19,30) (27,26) (31,18) (33,7) (32,-5) (31.5,-15) (28,-24)
(20,-30.5) (8,-32.5) (-5,-31.5) (-18,-30) (-27,-25) (-32,-16) (-33,-4) (-32,8) (-30,19) (-25,27)
```

Gains: about 4.5-5 m on the west and east, about 3.5-4.5 m on the north and south, and chamfered or rounded corners (the corner points sit about 4-6 m inside the old corners, which stops the square read).

**What forms each stretch** (heights are the visible lip; all are impassable and read as natural limits):

| Stretch (points) | Edge feature | Why it reads as a limit |
|---|---|---|
| N (-17,31) to (19,30) | Collapsed gantry and pipe rack on a slag heap: leaning gantry legs, a snapped pipe run, concrete slabs piled 2-3 m. Wall segments (`WallN1..N3`) remain between the heaps, bending in 3-5 m runs, not one 57 m slab | A heap taller than a jump, with pipes through it |
| NE (19,30) to (31,18) | Flooded settling basin: dark water 0.4 m below floor, sheet-metal lip, rusted fence posts bending in | Water reads as no-go. A PlayerClip strip at the lip stops walking in; a kill volume below catches anything that falls in |
| E (31,18) to (31.5,-15) | Cut slag cliff, 4-5 m high, with the east catwalk's end (x 23.7) now 8 m from the edge. The cliff face is a Blender rock wall; a drainage culvert sits at its base | A vertical rock face needs no wall |
| SE (28,-24) to (20,-30.5) | Fallen crane: `SM_Crane_02` lies across the edge (moved in from (20,-36)), its jib on the ground as a diagonal barrier plus a wreck pile | A wreck is a clear barrier and a landmark |
| S (8,-32.5) to (-18,-30) | Overgrown earth berm with a concrete retaining stub and rubble, 2.5-3 m high, with burnt tank shells behind | Slope plus height reads as a berm |
| SW (-27,-25) to (-32,-16) | Stacked containers, 2-3 high and bent into a curve (warped meshes), some tipped over | The existing container language, now an edge |
| W (-33,-4) to (-32,8) | Bent chain-link fence on posts with `SM_Silo` visible behind, ground dropping into a ditch | A fence reads as a limit, and bends where it crosses the curve |
| NW (-30,19) to (-25,27) | Rubble heap and a collapsed brick corner of the hall yard | Same as N heap |

**Out-of-bounds enforcement.** Replace the four axis-aligned PlayerClip boxes with 20-24 oriented box segments (4-6 m long, 0.6 m thick, 12 m high, layer PlayerClip, nav-ignored where needed) laid along the polygon. Each segment is placed 0.4 m behind the visible lip, so the player bumps against the heap, fence or water rather than empty air. Add the ceiling box over the polygon's bounding box (x -35..35, z -34..34, y=11.2). Bullets and sight lines pass through PlayerClip as before. Add a thin kill volume under the basin water only. No other pits. The wall collider on the visible mesh (heaps, cliff, wrecks) does the real physical job, so the invisible strip only catches the last 40 cm and cannot be felt as an invisible wall.

## 4. Layout changes inside

- **West growth** (x -33..-28): a new rear flank lane behind the container maze, with a gap that lets a bot or player cut round `ContW3`. This gives 1v1 a flanking route that does not pass the trench.
- **East growth** (x 28..33): moves the catwalk end from "wall at 4.3 m" to a 5 m ledge with a drop to the culvert. Add a short access ramp to the catwalk's south end for a second route to the deck, making the deck a contested route.
- **North and south growth** (z 28..32): the dead alley behind each hall becomes a ring route (bay door out the back, along the heap, back into the yard). Open the hall's back wall with a second bay door at x = ±9 (inferred: current halls have bay door openings in WallN/S already; confirm which axis).
- **NE basin:** lower-ground shooting spot (water and a ledge), no spawn.
- **Corners:** the four flood-lit corner spots (±18, ±18) become tight gaps between hall, heap and fence, with the floodlights repositioned on the new heaps.
- **Spawns:** keep team spawns inside the halls (-3.8..3.8, ±20.5..22.5) and the zero spawn-to-spawn line of sight requirement. Move the two neutral spawns at (0, ±18) outward to (0, ±17) so they stay in the yard. Add two neutral spawns in the new west and east flanks (-28,-8) and (27,-9). Keep 6v6 working: 4 team spawns per side plus 4 neutral is enough for 12 (the current spawn list is the same count), so the extras are for 1v1 variety.
- **1v1 and 6v6:** the extra flanks lengthen the average path by about 4-6 m and give two more routes. In 1v1, bots use the existing patrol and cover points. Re-run `GenerateCoverPoints` and add tactical points for the two flank lanes and the basin ledge (Patrol/Overlook).
- **Sight lines to test after the change:** hall to hall (should stay 0 LOS between spawns), catwalk to west container maze, trench axis, new flank lanes (should be about 15-20 m, not a 30 m rifle gallery).

## 5. Destruction modularity

No "big garbage thing" is on Foundry. A search for dumpster/garbage/trash/compactor/skip/scrap/junk/refuse in the Foundry code finds nothing. The only dumpster is the pack's `SM_Trashcan` (`Assets/LeartesStudios/AbandonedFactory/HDRP/Art/Meshes/Trashcan/SM_Trashcan.fbx`, with `M_Trashcan` materials), removed from Saltworks at B215 because its hollow mesh trapped soldiers (the `MoveBlock` PlayerClip workaround exists in `SetupDestructibleProps` for names starting `sm_trashcan`). **Proposal:** put one on Foundry as the big scrap skip/compactor (see tier A below), as the shared design for all maps.

**Tier A: props that break into chunks** (all current `_props`, plus new ones). Keep `DestructibleProp` behaviour (hit points by material, shatter into pooled debris, nav carve opening). New: pre-fractured Blender chunks for the larger ones so they split in 3-6 pieces instead of pooled cubes.
- Props: `SM_Jersey` x6, `SM_Barrel_*`, `SM_Gascylender` (explosive), `SM_Crate_01`, `SM_Woodpallet_1`, `SM_Cablespool`, `CatCoverCrate`, burning barrels.
- **Big scrap skip** (new, replaces the garbage thing): a 3 x 1.6 x 1.4 m open skip filled with junk, near (-24, 0, 11) or on the north heap. Make it a parent `DestructibleSkip` with 3 children: the shell (hit points 300, bullet damage x0.5 to the shell, grenades x1), a sheet-metal lid, and a junk pile (breakable cluster of 6-8 loose pieces, each 40 hit points). Shell breaks into 4 pre-fractured plates (Blender), junk falls and sleeps after 4 s. It keeps a PlayerClip `MoveBlock` the size of its bounds until it breaks (the same trick as `SM_Trashcan`), turned off with the colliders on shatter. Nav: carving obstacle sized to its bounds, removed when destroyed.

**Tier B: cover walls that lose segments.**
- New: low walls and heaps from the edge treatment in section 3. Each is built from 3-5 segment prefabs (1.5 m wide, 0.4 m thick), each a `DestructibleProp` with 200 hit points (concrete). A destroyed segment leaves a 1.5 m gap, never reaching the PlayerClip behind, so out-of-bounds stays enforced.
- Also: retaining walls `RetN_L/R`, `RetS_L/R` (the trench ends) could use the same segment scheme, but they are structural to the trench floor lip; keep them tier C.
- Fences: chain-link panels are 2 m segments, 60 hit points, break to bent wire pieces.
- Bullets: normal damage. Grenades: x2.4 (`info.type == Explosion`).

**Tier C: structure that never falls** (but takes `WallBreach` holes): the two halls (walls, roof), the trench slab and ramps, the catwalk deck and pillars, container shells, cliff and ground. Only bullet holes and blast holes are allowed, as today. The new heap and rock-wall meshes sit behind the PlayerClip strip as non-destructible backdrop.

**Nav consequences.** Tier A and B pieces get carving `NavMeshObstacle` (`carveOnlyStationary`), as `SetupDestructibleProps` does now. The tier C structure and the edge ring stay static in the bake. No runtime rebake.

**RT/perf budget.**
- Objects: about 15 existing props, plus about 30 edge segments, plus 1 skip (about 12 children) is under +60 renderers. RT cost is dominated by lights and triangle count, so make heap meshes with 800-2,000 triangles each, total new geometry under 40,000 triangles.
- Debris: share the existing pool (96 max). Pre-fractured pieces are 3-6 per object; they sleep after 4 s and shrink away after 8-10 s (inferred: `DebrisSlot` has `expireAt` and `shrink`).
- No new lights. Move the four yard floodlights (±18, ±18) to the new heap positions; the tube lamps keep their positions. The hall wall lamps at x = ±28.15 move to the new edge treatments.

## 6. Assets

**Reuse (found in the project):**
- `Assets/LeartesStudios/AbandonedFactory/HDRP/Art/Meshes/` folders: `Rocks`, `Jersry` (`SM_Jersey`), `Barrel`, `plasticBarrel`, `Gascylender`, `WoodenPallet`, `CableSpool`, `Tire`, `Pipe`, `Pipe2`, `Pipe3`, `Pipe_Bridge`, `Silo`, `Railing`, `Grid`, `Wall`, `MetalPlane`, `Trashcan` (`SM_Trashcan`), `ConcreteFloor_Column`, `Ladder`, `fireHydrant`.
- Builder props already in use: `SM_Silo`, `SM_Slio1`, `SM_Slio2`, `SM_CylenderBuilding`, `SM_Crane_01/02`, `SM_BigPipe`, `SM_PipeMadule1/2/3`, `SM_ConcreteColum2`.
- `Assets/ScansFactory/MedievalRuins` (stone ruin pieces) as a possible source for rubble. I did not inspect it; check before using.
- Existing code helpers: `GetRubbleMesh`, `GetWarpedWallMesh`, `GetWarpedContainerMesh`, `Container`, `Stairs`, `Railing`, `AddWarTornWallDetails`, `FittedPackProp`, `SpawnBurningBarrel`.
- Materials in the builder: `_m.concrete`, `_m.corrugated`, `_m.rust`, `_m.wallPlaster`, `_m.darkMetal`, `_m.steelGrate`, `_m.asphalt`, `_m.containers[]`, `_rm.fdFloor`, `_rm.fdTrench`, `_war.floor/sheet/brickDark/block`.

**Make in Blender 5.3.1 (headless Python, export FBX to `Assets/LR2/Models/Foundry/`):**
1. `Foundry_Ground` ground polygon mesh: flat at y=0 inside the polygon with the trench cut out, outer apron sloping to a berm or ditch, about 8,000 triangles, single concrete/dirt material. Replaces the four floor slabs.
2. `Foundry_Heap_A/B/C` slag and rubble heaps (3 variants, 3-5 m wide, 2-3 m high, 800-1,500 triangles each, concrete + rust).
3. `Foundry_RockWall` cliff section (6 m wide, 4-5 m high, 1,500 triangles, tileable on the east edge) plus a culvert opening.
4. `Foundry_BermStub`: earth berm with concrete retaining stub (4 m, 600 triangles).
5. `Foundry_ChainLink` fence panel, 2 m, leaning variant, with a wire texture (alpha-cut), 150 triangles.
6. `Foundry_Skip_Shell` + 4 pre-fractured plates (Blender Cell Fracture or Boolean cuts, one mesh per plate, shared pivot), plus `Foundry_Skip_Junk` (a lumpy 6-8 piece pile, 500 triangles).
7. Pre-fractured chunk sets (3-6 pieces) for `SM_Jersey` and a concrete wall segment (1.5 m).
8. Fallen crane wreck: reuse `SM_Crane_02` laid down with a few bent-pipe pieces; no new model unless the mesh will not lie flat.

## 7. Build steps (each one build plus picture check)

1. **Polygon and clip.** Add a `FoundryOutline` array and a polygon-based `AddPlayerClipPolygon` (oriented segments plus ceiling). Keep the old walls for now. Check: segments in the scene, soldier walks the edge, bullets pass. About 0.5 day.
2. **Ground mesh.** Blender script for `Foundry_Ground`; replace `FloorN/S/W/E` with it; keep the trench slabs. Check: top and eye-level pictures, NavMesh bakes. About 1 day.
3. **Edge treatments, north and south** (heaps, berm, fallen crane), with segment prefabs and the `Wall*` boundary walls kept where `WallBreach` needs them. Check: eye-level pictures along the edge, PlayerClip 0.4 m behind the lip. About 1.5 days.
4. **Edge treatments, east and west** (cliff, culvert, fence, container curve, basin with kill volume). Check: same, plus a swim/fall test in the basin. About 1.5 days.
5. **Inside changes:** the rear flank doors on the halls, the east ramp, move the neutral spawns and floodlights, new tactical points and cover. Check: spawn-to-spawn LOS 0/16 (the B46 test), pictures. About 1 day.
6. **Destruction:** segment prefabs, pre-fractured chunk sets, the scrap skip, `SetupDestructibleProps` updated with the new names, carving obstacles. Check: shoot-through pictures, debris pool count under 96, frame time. About 1.5 days.
7. **Background and vista:** re-place silos and cranes around the new outline so there is no ring; check `LR2Vista` still lines up. About 0.5 day.
8. **Bake and QA:** rebuild the scene, re-bake the NavMesh (`LR2_Foundry_NavMesh.asset`), rerun the fingerprint dump (`LR2MapGameplayFingerprint.DumpBatch`) and compare, re-bake the minimap (`LR2MinimapRebake.RebakeAllBatch` or the build step; the minimap bounds pMin/pMax must change to the polygon's bounding box, x -33..33, z -32.5..32.5), run the QA bot, and measure frame time against the 7.8 ms baseline (1440p DLSS Quality, Foundry). Reset the HLI bench baselines for Foundry (the layout is pinned by the fingerprint). About 1 day.

Total about 8-9 working days.

## 8. Risks and open questions

- **Bench baselines.** The HLI bot benches pin Foundry's layout, so every step from 2 onward invalidates them. Decide whether the HLI v3 scores for Foundry are re-baselined once at the end (recommended) or the work waits for a quiet moment in the HLI queue.
- **Spawn LOS.** The B46 rule (0/16 spawn-to-spawn LOS) was set up for the square layout; the new back doors could break it.
- **`WallBreach`.** It only works on box-collider `Wall*` children of `Structures/Boundary`. Curved or mesh edges lose breaches and shot holes unless built from short box segments. I planned the heaps as non-breachable and kept some `Wall*` boxes; confirm that is acceptable.
- **Minimap and cover points.** `BuildMinimap` and `GenerateCoverPoints` take rectangular `pMin/pMax`. The minimap will need a polygon mask or just a bigger rectangle with dark outside.
- **Hollow props trap players** (B215, `SM_Trashcan`, `SM_PipeMadule1`). The skip needs the `MoveBlock` clip until it breaks, and any new open-top mesh needs the same.
- **RT cost.** Heaps and rock walls add triangles for ray tracing. Budget is under 40,000 new triangles; measure after step 4 and cut variants if the frame time goes up by more than 0.3 ms (my threshold, not a project rule).
- **Questions for the user:**
  1. Is the basin (water with a kill volume) acceptable, or should every edge be solid?
  2. Is +18 % area the right size (the most I'd do is +20 %), or should Foundry stay closer to the same size?
  3. Do you want the scrap skip on Foundry at all, since the user's "big garbage thing" is the Saltworks dumpster?
  4. Should the east catwalk get a second access ramp?
