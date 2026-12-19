# Saltworks redesign plan (B335)

Source: `Assets/LR2/Editor/LR2MapBuilder.cs`, plus `.Nature`, `.WarTornMaps` and `.Practicals`. I also read `DestructibleProp.cs`, `WallBreach.cs`, `LR2BreakHull.cs`, `KillZone.cs` and `LR2MapGameplayFingerprint.cs`. Numbers come from the code. "(inferred)" marks anything I did not read directly.

## 1. Current layout

**Play area**
- Constants: `PlayMin/PlayMax = (-27,-23)..(27,23)`, which is 2,484 m². Line 39.
- The real clip rectangle (`BuildBoundary`, lines 1742-1746) is wider: inner faces at x = ±27.7, z = -23.7 and z = +23.2. That is about 55.4 × 46.9 = 2,600 m². I use this as the baseline.
- `PlayMin/PlayMax` is also used by the `Nature` tree placement, `PlaceProjectedDecals`, `GenerateCoverPoints` and `BuildMinimap` (the minimap adds a 3 m margin). All of these assume a rectangle.

**How the edge is made (`BuildBoundary`, lines 1715-1750)**
- Three warped "broken" plaster walls, 6.4 m tall and 0.55 m thick:
  - West: x = -28.3, 52 m long.
  - South: z = -24.3, 57 m long.
  - East: x = 28.3, 37 m long, centred on z = -6, so it covers z = -24.5..12.5.
- An east container wall: 4 columns × 3 high at x = 30.5, z = -18..+7.4 (`EastWall{i}_{lvl}`).
- Four invisible `PlayerClip` boxes (layer 11, 12 m tall) plus a ceiling at y = 12.2 with `NavMeshModifier.ignoreFromBuild`.
- North: no wall. The clip at z = 23.4 sits above a quay slab. The slab is `QuaySlab`, 150 × 0.5 × 4 m at z = 24 (z = 22..26). Then `QuayWall` at z = 26.1, and a water plane at y = -1.3.
- `KillZone` kills anything below y = -15.
- `WallBreach` and `CellWall` (B324/B329) rebuild each `Structures/Boundary/Wall*` box as 5 cm cells at runtime. They cut 2-4 breaches per wall and shot holes after about 15-25 hits, and grenades and burning drums collapse parts. They only cut where `PlayerClip` stands behind the hole. They depend on the walls being named `Wall*` and being box shapes (`IsWallShape`).

**Terrain**
- `BuildTerrain`: 160 × 96 m, origin (-80, -70), so z runs -70..26 and the terrain ends exactly at the quay. Heightmap 257, base y = -3, height 30.
- Ground height comes from `DesignHeight`: Perlin noise ±1.6 m plus these Gaussian shapes:
  - NW berm at (-12.5, 8.5), +3 m.
  - Central hill at (4, 9.5), +2.2 m.
  - East hump at (11, -3), +1.8 m.
  - Drainage ditch at (3, -6.4), -1.5 m.
  - West dip at (-11, -2), -1.2 m.
- Outside the walls the ground rises at 0.25 m per m plus noise (up to 16 m of noise).
- The `FlatZones` list pads the buildings. Four terrain layers: forest floor, mud and old concrete.

**Areas and lanes**

| Area | Extent and height | Features |
|---|---|---|
| Control house | x -4.5..4.5, z -1.5..5.5, h 3.4 | Roof at y = 3.5 with parapet to 4.6. Steel stairs run (5.6,-2.45) → (-1.4,-2.45). Doors west and east at z = 2. Four glass panes. Beacon lamp. |
| Workshop | x -26..-16, z -8..4, h 7 | Upper floor at y = 3.5. East window at (-16.9, 4.05, -2). No west door. |
| Warehouse | x -14..14, z -22..-12, h 7.5 | North openings at x = -7 and x = 5 (4 m wide), a window at x = -0.25, west and east doors at z = -17. 5 racks (A-E, ~42 box parts) and 5 columns. Grenade station at (0, 0.11, -14.5). |
| Loading dock | x ±12, z -12..-9.6, y = 1.2 | Ramps down to x = ±15.6. DropLink at (0, 1.25, -9.8). |
| Container yard | x 11..27 | Stack A (20, -6/-3.5) and stack B (20, 4/6.5), two high, joined by a catwalk at y = 5.13. Stairs to (24.6, 5.18, -7.2). Loose containers C1 (18.4,-12.4), C2 (25.2,1.2), C3 (14.5,1.5). |
| Quay | z 11..26 | Stacks W (-8, 17) and E (6, 17) with a bridge at y = 5.13. West stairs, L1 (-18.5, 11.6), L2 (15, 19.5), L3 (-1, 21.2). Curb at z = 22.9. Nine bollards at x = -24..24, z = 22.4. |
| Mid yard | x -13..13, z -8..12 | 8 blocks (jersey, crate, cable spool), 2 rubble clusters, 2 jersey barriers. Ammo crates at (-9.5,-1.5) and (9.5,3.5). |

- Lanes (the four flag anchors):
  - Centre plaza (0, 8).
  - Warehouse floor (0, -17).
  - West workshop yard (-12.5, 2).
  - East container alley (12.5, 0).
- Drop links: 4 `NavMeshLink`s (house roof ×2, container stack, dock).

**Spawns (16)**
- Alpha ×6, west: (-22,-5), (-19,1.5), (-24,2.5), (-18.5,-6.5), (-24,-12), (-23.5,9).
- Bravo ×6, east: (24,-11), (23,9.5), (25,-3), (16,-17.5), (23.5,4), (17,15).
- Free-for-all ×4: (0,19.5), (±8.5,-16.5), (0,-6).
- 17 tactical points: Overlook at the house roof (0.5, 3.65, 2.5), the workshop window (-17.6, 3.65, -2) and the container stacks (20, 5.2, -4.8 / 5.2). Sniper at the bridge (-1, 5.2, 17).
- Cover point count: not read. It is logged by `GenerateCoverPoints` at build.

**Destructible today**
- `SetupDestructibleProps` adds `DestructibleProp` to every collider-bearing child of `_props`. It also adds it to structure children named Glass, Desk, Lockers, Crate, Goods, Workbench, ToolRack, WindowCover, ACUnit, Vent, ConcreteBlock, Bollard, Barricade or Sandbag. The count is about 85-95 (inferred, from `DressYard`, `BuildMidYard`, racks, bollards and glass). It is rolled by `propDensity`, and the exact count is in the build log.
- Hit points: glass 25, explosive barrel or gas cylinder 65 (blast radius 5.5, damage 90), wood 85, plastic 75, metal 120, concrete and jersey 200.
- Behaviour:
  - The prop darkens at 65% and 30% health.
  - On break it disables its colliders and spawns pooled debris: 5-6 cubes, or with `LR2BreakHull` v2 up to 96 pooled planks, shards and sheet pieces and 4 crushed hulls (30 s, then it shrinks).
  - It switches off nearby `CoverPoint`s.
  - Solid cover gets a carving `NavMeshObstacle` (`carveOnlyStationary`).
- Not destructible: all buildings, `Seg` wall boxes, floors, containers, dock, catwalks, boundary walls (except the runtime `CellWall` holes), terrain and the background.

## 2. Problems

- Four straight clip planes, and a 12 m-tall rectangular ceiling.
- Three straight 6.4 m walls, plus a ruler-straight 4 × 3 container wall at x = 30.5.
- The north is a 150 m-long straight slab and curb that ends in a rectangular terrain edge at z = 26 and a 400 × 150 m flat water plane.
- The east wall stops at z = 12.5, so the NE quarter (z 12..23) is open air closed only by the clip. This is an "invisible wall" case today.
- The terrain is a 160 × 96 rectangle. The tree ring, undergrowth and decals are also drawn from rectangles.
- Edges are all about 2-3 m behind the building footprints. The south wall is only 1.6 m from the warehouse back (z = -22.4 against -24.3). That gives no flank lane and a claustrophobic box.
- Sight lines the new edge must keep:
  - West spawn → workshop windows → mid, along z ≈ 0, about 30 m (x -16..14).
  - Container catwalk (20, 5.2, 0) over the mid and the quay.
  - Bridge (-1, 5.2, 17) down x ≈ 0 to the dock (28 m).
  - Warehouse north doors at x = -7 and x = 5.
  - Roof of the house over the plaza.
  - The long NW-SE diagonal (workshop to container yard), about 50 m.
  - Berms and rubble stay at or below 1.2 m inside the lanes, and only rise above eye height at the very rim.

## 3. New organic boundary

**Outline polygon** (x, z, clockwise seen from above, 24 points). Area is about 3,019 m² (shoelace). That is +16% over the 2,600 m² clip rectangle, or +21% over nominal `PlayMin/PlayMax`. It cuts the old NW, NE and SW corners and pushes out in the middle of the west, east and south sides.

```
 1 (-31, 13)    2 (-29, 21)    3 (-22, 24.5)  4 (-12, 25)    5 (-6, 23.2)   6 (2, 24.8)
 7 (12, 25.2)   8 (20, 24)     9 (26, 21)    10 (31, 15)    11 (32, 6)     12 (31.5, -4)
13 (32.5,-13)  14 (30,-20.5)  15 (26,-25.5)  16 (17,-26.5)  17 (7,-25.2)   18 (-3,-26.6)
19 (-13,-26)   20 (-21,-25)   21 (-28,-19.5) 22 (-31.5,-12) 23 (-32,-3)    24 (-31, 6)
```

**What forms each stretch of edge**

| Points | Edge |
|---|---|
| 2-9 (north) | **Collapsed quay lip.** A broken concrete apron (Blender modules) with rebar, a 2.2 m sheer drop to water at y = -1.3, and chain posts and bollards. A cove at point 5 (-6, 23.2) where the slab has fallen into the water. A half-sunk tug (reuse `SM_Ship_Part_01`) at about (9, -1.3, 27). The terrain is extended north to z ≈ 38 with a carved harbour basin, so the water edge follows the lip. Reads as "the quay ends and you would drown". |
| 9-10 | **Crane footing** and rubble scramble hill, 3-4 m tall, ending in a rock cut. |
| 10-14 (east) | **Toppled container arc.** The existing `EastWall` containers re-placed on an arc (31.5, -20) → (33.5, -12) → (34, -4) → (33, 4). Stacks are 3 high in places, 1-2 high elsewhere, each yawed ±12-20°, with earth berm and rubble in the gaps and the NE end tied to the crane footing. |
| 14-17 (south-east) | **Broken south wall remnants:** 5-7 wall runs of 6-12 m (the `Boundary/Wall*` `CellWall` boxes, kept as box shapes), rubble heaps between them, a concrete culvert mouth at about (7, -25.2). A wreck (truck or crane jib) at point 15 (26, -25.5). |
| 17-21 (south and south-west) | Same wall remnants, with the silos from `BuildBackground` (z -35..-38) visible over the top. A rock and rubble berm 1-3 m tall where the wall is down. |
| 21-24 (west) | Collapsed perimeter wall, an earth bank, rock outcrops (`SM_Rock1-3`) and the tree-line behind. The ground rises 4-5 m over about 7 m, so it reads as a hill. |
| 24-1 and 1-2 (north-west) | A bent chain-link fence leaning outward over a steep brush-covered berm. The ground rises to +4.5 m. |

**Enforcement without an invisible-wall feel**
- Replace the four clip boxes with about 26-30 thin (0.4 m) oriented `BoxCollider`s, one per outline edge. They stand at the visual foot of each feature, never in open air.
- Rule for QA: no more than 4 m of clip may run with nothing visible in front of it. Fill any gap with rubble or a berm. A picture check along the whole edge will confirm this.
- Where the ground rises steeply, the terrain slope itself (≥ about 38°, inferred; check the `CharacterController` slope limit) is the limit, and the clip sits above the slope toe.
- North: the clip sits at the apron lip behind the chain posts and bollards, and a drowning trigger (`KillZone`-style, y < -0.6 beyond the lip) is the backup if a blast knocks someone over. `KillZone` at y = -15 stays.
- A single ceiling box over the bounding box, x -33..33, z -27..27, keeps `ignoreFromBuild`.
- `Nature` placement, decals, `GenerateCoverPoints` and the minimap move to a shared polygon test (`InPlay(Vector2)`) in place of `PlayMin/PlayMax`. The minimap bake masks everything outside the polygon so the map shape reads on the minimap. I did not read `MinimapBake.cs` in detail, so how it masks is inferred.

## 4. Layout changes inside

Everything that exists keeps its coordinates. That includes all 16 spawns, the 17 tactical points, the flag anchors and the ammo and grenade stations. This keeps the sight lines and bench comparisons honest. Changes are additions only.

**New lanes and flanks from the extra space**
- **West back lane** (x -31.5..-26.3, about 5 m wide) behind the workshop. Add a door in the workshop west wall (`WallWest` currently has none) at about z = -2. Alpha gets a flank route to the north yard through the NW dip.
- **East back alley** (x 27..33, about 5-6 m wide) between container C2 and the container arc. Bravo can reach the quay without crossing the mid.
- **Warehouse rear alley**: z -22.4..-25.5, about 3 m wide, joins the west and east back lanes. Add a rear door in the south wall at x = 9.
- **Quay cove**: the quay is widest at x ≈ 12, with the cove at x = -6 splitting the water edge into a west and an east lane.
- Move `L3` (-1, 21.2) to about z = 20.5, because the lip now sits at z ≈ 24 there.
- The bollard rows at x = ±24 fall outside the edge on both sides. Move the bollards onto the new lip.

**Spawns**
- Add 2 spawns per team in the pockets for 6v6: Alpha (-29, 1) and (-29, -6); Bravo (30, 8) and (30, -16).
- The free-for-all spawns stay as they are. 1v1 keeps using the original pair of team-less points ((±8.5, -16.5)) and the quay (0, 19.5).
- Back lanes get low `Patrol` weights (≤ 0.35) so bots do not camp the edges in 1v1.

## 5. Destruction modularity

**Tier A: props that break into chunks.** Existing `DestructibleProp` and `LR2BreakHull`. About 85-95 objects (barrels, pallets, crates, jersey barriers, cable spools, gas cylinders, tyres, cones, desks, lockers, racks' goods, glass, bollards, AC unit and vent). Changes:
- Prefractured chunk meshes from Blender for the larger ones (jersey, container-side props, rack uprights). The intact object stays a single mesh and a single renderer.
- On break, swap in 4-8 pooled pieces. The existing pool caps stand (96 pieces, 4 hulls), debris sleeps after about 6 s and shrinks away at 30 s.
- Keep explosive barrels and the damage stages. Add the new rubble props (see 6) to this tier too.

**Tier B: cover walls and building skins that lose segments.**
- The `Boundary/Wall*` runs keep `CellWall` (B324/B329): 5 cm cells, holes only person-sized and never passable, because the `PlayerClip` strip stays behind them. Keep the names `Wall*` and the box shape.
- Building exterior walls (workshop, warehouse, house) are already `Seg` boxes per opening. Cut them into 2-3 m wall bays up to 2.4 m high. Each bay has 400 HP and is replaced by rubble when it breaks. A grenade breaks one bay only. Above 2.4 m, steel lintels, columns and roof stay up. This is the "never falls" rule.
- The container arc, fences and the apron modules are also Tier B: the lip modules lose 1.5-2 m of concrete (not passable, because the `PlayerClip` strip stays), and chain posts and fence panels fall.
- NavMesh: bays and rubble use carving `NavMeshObstacle` when intact (as `SetupDestructibleProps` does today). A break opens a gap in the nav, with the usual `carveOnlyStationary` behaviour. Rubble heaps left behind are low and walkable.

**Tier C: structure that holds the map up.**
- Buildings' frame, roofs, floors, columns, the catwalks and stairs, container stacks A, B, W and E, and the dock platform and ramps. They never fall (nav and drop links depend on them).
- Container faces can still show dents and decals, plus a blown-open door end on the loose containers C1-C3 (hinged chunk). Open question below.

**Budget**
- ≤ 40 new renderers on the edge. One merged static mesh per edge section (about 8) at ≤ 8k triangles, so the edge costs about 120k triangles in total.
- The ray-tracing cost scales with renderer count, not triangle count. Dynamic debris stays capped at the current 96 + 4. No extra lights.
- The 12 old east-wall containers and 3 old boundary wall boxes are removed. That frees about 15 renderers.

**"The big garbage thing" (dumpster)**
- It is not on Saltworks. B215 removed `SM_Trashcan` here (comment at line 2438): at (-5.2, -1.2) it clipped the control house west wall and trapped players, and the B215 `MoveBlock` workaround remains for the hollow pack props.
- It still exists on Deadsector, at (-10, 0.12, 9) and (10, 0.12, -9) (`ExtraMaps.cs` lines 206-207). I read this as the "big garbage thing" the user means. I would handle it in that map's plan.
- If you want one back on Saltworks, I suggest it as an edge landmark at the new NW stretch, about (-29.5, 14). Design:
  - Four modules: body (steel, 400 HP), two lid halves (flip open at 60% health, then fall off at 30%), 10-14 loose bag chunks inside (small rigid bodies that spill on a hit, pooled) and a low "carcass" mesh left after it breaks.
  - A `MoveBlock` box stays the size of the mesh while intact (as B215 does), and turns off when the body breaks.
  - Standing at least 1 m from walls (the B215 anti-clip clearance), so it cannot clip or trap again.
  - Burnable: the contents can catch fire from a grenade and add a small fire hazard for about 8 s.

## 6. Assets

**Reuse (found in the project)**
- `ScansFactory/MedievalRuins/Common/Meshes`: `SM_Rubble_01_01`, `SM_Rubble_02_01..03`, `SM_GroundStones_01_01/02`, `SM_PathRocky_01_03..05_rocks`. `SM_Rubble_01_01` and `02_01` are already used in `BuildMidYard`.
- `LeartesStudios/AbandonedFactory/HDRP/Art/Meshes/Rocks/SM_Rock1..3`.
- `SM_Trashcan` (`.../Trashcan/SM_Trashcan.fbx`).
- Leartes props already used: `SM_Jersey`, `SM_Barrel_*`, `SM_Boat`, `SM_Ship_Part_01`, `SM_Silo`, `SM_Slio1/2`, `SM_Crane_01/02`, `SM_MainBuilding1..7`.
- `Assets/LR2/Prefabs/Props/LR2_AmmoCrate.prefab` and `LR2_GrenadeStation.prefab` stay.
- Polyart `SM_RockFormation_*` is probably the wrong style for a harbour (inferred).

**Make in Blender 5.3.1 (headless Python, one script per group, for example `Tools/blender/saltworks_edge.py`)**
1. **Edge skirt strips**: a ribbon mesh following the outline for each stretch (N, E, S, W). A noisy displaced profile that rises 1-4.5 m, with vertex colours for blending rubble and dirt. About 6-8k triangles each.
2. **Rubble mounds** (4 variants, 3-6 m, with rebar spikes), about 1.5k triangles each. Plus 2 rock-outcrop slabs (6 m cliff faces).
3. **Quay lip modules** (6 variants, 6 m long): broken concrete apron edge, exposed rebar, a 2.2 m face. Prefractured version with 5-7 chunks for the lip pieces that can break.
4. **Collapsed wall chunk**: a 2 × 1.2 × 0.3 m block wall segment in an intact mesh and a prefractured set of 6-9 pieces, for the wall bays and the boundary runs.
5. **Wall-bay prefracture** for the 2.4 m building bays, same style.
6. **Prop prefractures** for the jersey barrier, pallet stack and rack upright, 4-8 pieces each.
7. **Dumpster set** (body, 2 lids, 3 bag meshes, carcass), only if wanted on Saltworks.
8. **Crashed wreck** (flatbed truck or crane jib) for point 15, about 5k triangles.
9. **Chain-link fence section** (bent) and chain posts.

**Materials**: reuse `_m.concrete`, `_m.wallPlaster`, `_m.rust`, `_m.darkMetal`, `_m.steelGrate` and the war-torn swaps (`_war.block`, `_war.floor`, `_wm.ground`) from `WarTornMaps.cs`. Add terrain layers by reusing the existing forest floor, mud and `T_BrokenAsphalt` set. No new texture sets are needed. Rebar is `_m.rust` or `_m.darkMetal`.

## 7. Build steps (one build + picture check each)

1. **Outline data + polygon helper** (`InPlay`, point-in-polygon, `PlayBounds`). Switch `Nature`, decals, `GenerateCoverPoints` and the minimap to it. Check: build log counts only. Effort 0.5 day.
2. **Terrain extension** (north to z ≈ 38, heightmap res 513, harbour basin, edge hills, outline ground rise). Remove `QuaySlab` and `QuayWall`. Check: top-down picture and a walk along the whole edge. Effort 1 day.
3. **Blender script: edge skirt strips + rubble + rock outcrops** from the polygon. Import, place by `Build`. Check: pictures from player eye height at 8 points. Effort 1.5 days.
4. **New clip colliders** (26-30 boxes), ceiling, drowning trigger. Check: automated walk of the edge and a 4 m-gap audit of the clip. Effort 0.5 day.
5. **Quay lip modules + cove + sunk tug.** Move bollards and `L3`. Check: pictures north-facing from the bridge and from the quay. Effort 1 day.
6. **East container arc and south wall remnants** (keeps `Wall*` names and box shapes for `CellWall`). Check: a `WallBreach` run (breaches still only where `PlayerClip` stands behind). Effort 1 day.
7. **New back lanes**: workshop west door, warehouse rear door, new spawns. Check: NavMesh rebake, stuck audit (`LR2StuckAudit`), picture check of each door. Effort 0.5 day.
8. **Destruction pass 1**: Tier A prefractured props, pooled pieces. Check: shoot tests, perf (pool counts). Effort 1.5 days.
9. **Destruction pass 2**: building wall bays (Tier B), apron chunks, fence panels. Check: grenade into a bay, nav carve, `CellWall` still working. Effort 2 days.
10. **Dumpster set** (if wanted). Check: no trap (`MoveBlock`), burst, carcass. Effort 1 day.
11. **Rebuild and verify**: NavMesh rebake, minimap re-bake (`MinimapBake`), fingerprint baseline (`-lr2FingerprintLabel saltworks_v2`) and a `map_fingerprint_diff.py` run against the old one to confirm only the planned changes moved. Re-record HLI bench baselines (check bench Hz first). Frame time on Saltworks at 1440p DLSS-Q with RT, against the current heavier-than-Foundry number. Effort 1 day.

Total about 11-12 working days.

## 8. Risks and open questions

- **RT cost**: Saltworks is already the heaviest. The budget above (≤ 40 renderers, merged edge meshes) is my estimate (inferred). The first frame-time check after step 3 decides whether the edge needs more merging.
- **HLI bench**: new layout means all Saltworks bench scores restart. I would keep the old layout selectable by flag (`-lr2OldSaltworks`) until the new baseline exists.
- **`WallBreach` / `CellWall`**: relies on `Boundary/Wall*` being box walls with `PlayerClip` behind. A curved edge needs straight box runs. Does the user want curved wall pieces? That would mean extending `CellWall`.
- **Terrain slope as a limit**: the 38° edge slope needs checking against the `CharacterController`/movement slope limit (I did not find it in `Runtime/Characters`).
- **Water**: do you want the drowning trigger real (instant death on contact) or only as a backup?
- **Dumpster**: it is not on Saltworks. Is "the big garbage thing" the Deadsector `SM_Trashcan`, or do you want one back here as a landmark?
- **Containers**: should container faces be breakable (hinged door chunk, 1 m hole under explosives) or stay steel and unbreakable?
- **Building bays**: is a 2.4 m-high destructible band on buildings the right "modularity", or should roofs and upper walls also break?
- **Aim Lab** stays a box range and is out of scope.
