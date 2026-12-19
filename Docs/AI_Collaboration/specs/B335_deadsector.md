# Deadsector redesign plan (B335)

Facts below come from `LR2MapBuilder.ExtraMaps.cs` (`BuildDeadsector`, lines 24-311), `LR2MapBuilder.cs`, `DestructibleProp.cs` and `WallBreach.cs`. Anything marked (inferred) I did not verify in code. No WarTorn partial adds layout here. `WarTornMaps` only re-skins materials (`WornSurfaces`, `case "Deadsector"`).

## 1. Current layout

**Play area.** `pMin=(-28,-28)`, `pMax=(28,28)`, so 56 x 56 m, 3136 m².
- The ground is a 130 x 130 m asphalt slab (`AsphaltBase`) centred on 0,0. It runs far past the walls.
- Four 21 x 21 m sidewalks sit at (+-17.5, +-17.5). The cross road between them is x in [-7,7] and z in [-7,7].

**Boundary, three layers:**
- **Visible walls.** `DeadBoundary` WallN/S at z=+-28.5 (57.5 m long) and WallW/E at x=+-28.5 (56.5 m). Each is 4.9 m tall and 0.55 m thick, with a warped mesh, rebar and rubble.
- **Invisible blockers.** `AddPlayerClipBox(pMin,pMax,10)` makes four box colliders on layer PlayerClip, 10 m tall, at 0.3 m outside the rectangle. A roof clip sits at y=10.2 with `NavMeshModifier.ignoreFromBuild`.
- **Skyline.** 8 `SkyTower_*` warped boxes at |x| or |z| of about 40-41 and 12-16 m tall, each with a "Pent" wing. These are in `_background` and have no collider. Also `SM_Crane_01` (-35,36), `SM_Crane_02` (36,-35), and `SM_MainBuilding4/6/8` at (-44,0), (44,0), (0,44).

**Buildings** (4 corner ruins from `CornerRuins`, each 13 x 12 m, wall height 4.0 m, thickness 0.28):

| Building | Footprint x | Footprint z | Roof |
|---|---|---|---|
| TransitDepot_NW | -24..-11 | 11..23 | broken |
| Pharmacy_NE | 11..24 | 11..23 | whole |
| Apartment_SW | -24..-11 | -23..-11 | whole |
| Garage_SE | 11..24 | -23..-11 | broken |

- Each has 2.4 m doorways and 1.8 m windows.
- Each holds a Desk, Crate, Chair and Lockers, an `Emergency_*` light and an `OpeningBounce_*` light, and a 1.74 x 1.45 m glass pane.
- Each has 4 jagged parapets (0.95 m tall).

**Lanes (inferred from the geometry):**
- Main street, N-S and E-W, 14 m wide, crossing at the Central Intersection (0,0).
- Four corner plazas / sidewalks around the building fronts.
- Rear alleys between each building and the wall, about 4.5 m wide. For example the SW alley is x in [-28,-24], z in [-23,-11].

**Flag anchors.** Central Intersection (0,0), NW Plaza (-15.5,15.5), NE Court (15.5,15.5), SW Alley (-15.5,-15.5), SE Crossing (15.5,-15.5).

**Spawns:**
- Alpha, behind SW: (-25.8,-15.5), (-15.5,-25.8), (-20,-17.5), (-25.5,-11.8).
- Bravo, behind NE: (25.8,15.5), (15.5,25.8), (20,17.5), (25.5,11.8).
- Neutral: (0,+-24), (+-24,0).
- B46 intent: zero spawn-to-spawn line of sight.
- 7 tactical points: 4 Patrol at (+-17.5,+-17), Choke at (0,0), (-8,0), (8,0).
- Ammo crates at (-5.5,-2.5) and (5.5,2.5). Grenade station at (13.5,-13.5).

**Cover counts.**
- 12 SM_Jersey (8 in an array, 2 `StreetCover`, 2 central ring at (+-4.5,0)).
- 2 containers, `CheckpointContA` (-2.5,2.5) and `CheckpointContB` (3.2,-3.5).
- 12 barrels (6 pairs of SM_Barrel_01/02), plus 4 burning SM_Barrel_04.
- 6 crates and 6 pallets.
- 2 gas cylinders, 2 cable spools, 2 tires, 2 hydrants, 2 cones.
- 2 trash dumpsters, SM_Trashcan (-10,0.12,9) and SM_Trashcan_1 (10,0.12,-9).
- 4 rubble heaps (`SM_Rubble_01_01`, `SM_Rubble_02_01..03`) at (-4.5,14), (4.5,-14), (-19,-4.5), (19,4.5).
- 16 interior props (Desk, Crate, Chair, Lockers in each of the 4 buildings).

**What is destructible today:**
- **`DestructibleProp`.** Added by `SetupDestructibleProps`. Every `_props` child with a collider, plus structure children named Glass, Desk, Lockers, Crate and so on.
  - HP by name: glass 25, explosive barrel or gas cylinder 65 (blast radius 5.5, 90 damage), wood 85, plastic/trash/tire/cone 75, metal 120, anything else 200 (concrete: Jersey, rubble, containers (inferred)).
  - It shatters into pooled debris, 96 cubes at most. `SpawnPieces` only handles wood, glass, metal and plastic. Concrete falls back to 5 plain cubes.
  - Solid cover gets a carving `NavMeshObstacle` with `carveOnlyStationary`.
- **`CellWall` / `WallBreach` (B329).** At runtime a thin upright box becomes a cell wall with progressive holes, then collapse (`IsWallShape`: thickness 0.02-0.65 m, length at least 0.8, height at least 0.8).
  - The B329 log says Deadsector has 1406 cells in 11 pieces of 29 chunks. A grenade or a burning drum opens a hole (`OnBlast`).
  - The map-edge walls are excluded: "a building's wall (not the map's edge)".
- Roofs, parapets, sidewalks, the ground and the skyline are static.

## 2. Problems

- The play area is a ruler-straight square. The four walls are 57 m straight lines with a rectangular PlayerClip behind them.
- The walls are visibly tall flat boards (4.9 m), and the corners at (+-28.5,+-28.5) are right angles.
- All four buildings are the same 13 x 12 box and sit on an exact 4-way mirror. The sidewalks are four identical 21 m squares.
- The skyline towers are tidy boxes on an exact ring at |40|. The city beyond the wall is a straight edge, not a city.
- All lane markings are on a regular 6 m grid.
- The edge is invisible-wall only in effect: players hit the PlayerClip at a point that coincides with a flat wall, so it reads as a box.

**Sight lines to keep:**
- The two long axes through the centre (z=0 and x=0). The Choke tiles at (+-8,0) cover them.
- The diagonals through the centre between the buildings, which the 4 flag anchors depend on.
- Spawn pockets hidden behind SW and NE (B46: zero spawn LOS). The building walls and the 4.5 m alley bend the lines.
- The 56 m street lines are long. Extending the arms makes them about 66 m, so each arm needs a mid-arm blocker.

## 3. New organic boundary

Target is +10-20 %. The polygon below is clockwise (x right, z up), 36 points, area 3618 m² (+15.4 %).

```
(-8.5,32) (-3,33.5) (4,33) (8.5,32)
(14,30) (20.5,28.5) (26,25.5) (28.5,21.5)
(30,15) (32,8.5) (33.5,3) (33,-4)
(32,-8.5) (30,-15) (28.5,-21.5) (25.5,-26)
(20,-28.5) (13.5,-30) (8.5,-32) (3,-33)
(-4,-33.5) (-8.5,-32) (-14,-30) (-20.5,-28.5)
(-26,-25.5) (-29,-20) (-30,-13.5) (-32,-8.5)
(-33.5,-3) (-33,4) (-32,8.5) (-30,14)
(-29,20.5) (-26,25.5) (-20.5,28.5) (-14,30)
```

Bounding box about [-33.5, 33.5]. The four road arms reach about 33 m (previously 28). The diagonal corners are cut back and rounded.

When committing, make it point-symmetric: (x,z) maps to (-x,-z). Alpha and Bravo spawns are a 180-degree pair and fairness depends on it. The listed numbers are within 1 m of that.

I checked that all existing spawns sit inside it. The nearest is Alpha (-25.8,-15.5), about 3.5 m inside the edge near x=-29.3.

**What forms each stretch of edge.** Each one is solid, readable geometry that stops a player by physics. The invisible clip then only backs it up.

| Stretch | Edge feature | Why it reads as a limit |
|---|---|---|
| N arm end, (-8.5,32)..(8.5,32) | Overturned bus and two burnt cars across the street, a collapsed shop awning behind | A road blocked by wrecks. |
| NE and NW shoulders | Rubble berm of fallen facade, 2.5-3.5 m high, with rebar | Fallen building fronts leave sloped piles too high to climb. |
| E arm end | Section of collapsed overpass: a concrete slab angled down, rebar and a pillar | A road cut off by a bridge that fell. |
| SE and SW shoulders | Bent chain-link fence on leaning posts and an irregular line of Jersey barriers, with a sandbag emplacement | A bent fence is a natural military closure. |
| S arm end | Crater with a rim of broken asphalt; inside it a shallow, dark puddle (static decal) | A hole in the road. |
| W arm end | Burnt tram and wrecked cars nose to tail | Another jammed road. |
| Rear alleys (SW, NE) | Facade remnants and walls with real wall pieces (reuse `CornerRuins` wall style) | The alley dead-ends into the neighbouring ruin. |

**Out-of-bounds enforcement without an invisible-wall feel:**
- Replace the 4-box `AddPlayerClipBox` with a polygon strip: one box per outline segment (about 36), 0.4 m thick, 10 m tall, layer PlayerClip.
- Place each strip inside the berm or wreck body, 0.3-0.5 m behind its visible face. A player stops against real geometry. The clip only catches a jump or a grenade-thrown corpse.
- Keep the roof clip.
- Mark the strips with `NavMeshModifier ignoreFromBuild` so the bake is clean.
- Anything the player could climb gets a clip behind it, because bullets and sight pass through PlayerClip and the wreck is a decoy.
- Where the edge is open, such as a doorway in a fence, add a low full-height back wall of rubble (non-destructible, Tier C) behind it so there is no visible gap beyond the clip.
- No kill volume is needed. The ground is already a 130 m slab.

## 4. Layout changes inside

- **Keep exactly** the 4 corner buildings, the cross road, the five flag anchors, the 8 team spawns and the central ring.
- **The arms grow** about 5 m each. The street axes become about 66 m long.
  - Each arm end becomes a "gate plaza" with 2-3 wrecks and a Jersey chicane about 24-26 m from the centre.
  - That breaks the long sight line into ~26 m pieces and adds the cover the bot cover-point generator needs.
- **Neutral spawns** (0,+-24), (+-24,0) move outward 4 m to (0,+-28.5), (+-28.5,0), next to the gate cover. Check them against edge pieces.
- **New flank.** The rear alleys are about 5-6 m wide (previously 4.5). Put an open breach in each alley's outer end, so players can run the ring (alley to gate plaza to alley) instead of dead-ending.
  - Cover points on both sides of each alley mouth.
- **New lanes** from the rounded corners: a diagonal service lane at each shoulder between the building rear and the edge berm.
- **Keep the spawn rules.** After moving things, re-run a spawn-LOS check (B46: zero spawn-to-spawn sight lines) for all 8 team spawns.
- **1v1.** Uses the SW and NE pairs only. The bigger arms add distance between the pockets, about 52 m. Check in a bot match that this still makes a fight in under 20 s.
- **6v6.** The extra cover at the gates gives 12 players more places to be, so the middle crossing does not clog.
- **Lights and FX.** `DeadsectorEmbers` and `DeadsectorAsh` volumes grow from 40x40 and 42x42 to 50x50. Keep the 4 burning barrels, and add at most 4 shadowless fire/lamp lights at the gates (under the RT light budget).

## 5. Destruction modularity

**Tier A: props that break into chunks** (existing `DestructibleProp`, upgraded)
- Jersey x12, cones x2, hydrants x2, cable spools x2, tires x2, crates x6 plus 4 interior, pallets x6, barrels x12 plus 4 burning, gas cylinders x2, interior furniture x12, trash dumpsters x2, glass x4.
- Concrete is today the weakest case (5 plain cubes). Add a `SurfaceType.Concrete` branch to `SpawnPieces`: 6-9 pre-fractured chunks from a Blender chunk set, with size scaled to the prop (a Jersey block gives 0.3-0.5 m pieces).
- A Jersey takes 200 HP, so about 3 grenades or 20 bullets. At 60 % damage show a crack stage (the existing three damage stages).
- Explosives keep their chain reaction: 65 HP, blast 5.5 m. Barrels near the edge must not chain into the wall.
- Debris stays in the shared pool of 96. Lifetime 4-10 s, shrinking over the last 0.5 s. A prop that sits in the NavMesh carves (already done), and when it shatters it opens the nav again.

**Tier B: cover walls that lose segments** (CellWall behaviour)
- Parapets x16 and the 16 building-wall runs already use `CellWall`.
- New edge pieces made as wall segments: the shoulder berm walls and the alley end walls.
  - Use `CellWall` for thin walls (it already does irregular chunk shapes, 29 chunks per piece).
  - For thick berms use pre-fractured Blender slabs, each 3-6 modules that individually take damage and drop.
- Bullets open holes. Grenades and burning drums call `WallBreach.OnBlast`.
- NavMesh: the walls are baked static. After a collapse the opening is walkable only through carved gaps, which is already how B329 works (inferred).
- Cost: B329 reports 25-57 ms to fracture a fall. Keep one fall at a time per piece and spread it over frames (B329 open item).

**Tier C: structure that holds the building up and never falls**
- Floors, roof slabs (except the 2 broken roofs, which are static), the ground, the sidewalk slabs, the edge berm core, the clip strips, the skyline and the back walls behind the edge.
- Reason: if a player or bot could remove the edge, the map would open to the void. Tier C also keeps the NavMesh rebake stable and RT cheap.
- Edge pieces facing the map may lose their decorative outer chunks (rebar bits, small rubble) but a solid core stays.

**The big garbage thing = the dumpster.** The prefab is `SM_Trashcan` (Leartes AbandonedFactory). Its Saltworks twin is described in the B215 code comment as a hollow 2.7 x 4.2 m dumpster. I did not measure the mesh, so (inferred) the two on Deadsector, `SM_Trashcan` (-10,0.12,9) and `SM_Trashcan_1` (10,0.12,-9), are the same size.

Today it:
- takes the "plastic" branch because its name contains "trash": 75 HP;
- gets a `MoveBlock` PlayerClip box of its full bounds, because the open mesh traps bodies;
- shatters into 7 light plastic pieces of 6-20 cm, so a 2.7 x 4.2 m body vanishes into confetti.

Modular design:
- **Parts (Blender, one shared set):**
  - 1 body shell split into 6 panels: 4 sides, a floor and a back plate.
  - 2 lids as hinged flaps, each its own piece.
  - A trash pile of 3-4 bag clumps inside, filling the volume (this also removes the trap and the need for `MoveBlock`).
  - Frame rails.
- **Build as a prefab** `PF_Dumpster_Modular`. The root has a new `ModularDestructible` component. Each panel has a box collider, its own HP (40-60, metal surface) and a `SurfaceIdentifier` so bullets get metal feedback.
- **Damage stages:**
  1. Bullets dent and darken a panel (existing tint stage).
  2. A panel at 0 HP pops out (6-8 physics frames, then a pooled piece) and opens a 1 m gap in the cover.
  3. The lid flaps unhinge when hit 3 times or by a blast.
  4. Bag clumps spill out as 8-12 soft chunks (plastic-bag material), fall, sleep after 3 s and shrink away in 8 s.
  5. When 4 or more panels are gone, the remaining frame collapses (all remaining panels become debris, max 12 chunks at once).
- **Grenade** inside the hole: `LR2Grenade` area damage should hit every panel in radius with falloff (the chain-reaction code in `DestructibleProp.TriggerExplosion` is the pattern). A grenade thrown close to the dumpster takes it out in one blast.
- **NavMesh:** replace the single carving obstacle with one box obstacle per panel plus one for the pile. When a panel goes, its obstacle is disabled so bots may path through the gap. The bake holds the dumpster out of the mesh (`ignoreFromBuild`, as now).
- **Perf:** at most 12 chunks per dumpster, drawn from the pool (raise the pool cap from 96 to about 120 only if both dumpsters can go at once). Panels become static meshes again once they sleep.

**RT / performance budget:**
- Everything the player sees as the edge should be few, large meshes: 36 berm modules x about 400-800 triangles each, merged into about 6-8 meshes per arm.
- No new real-time shadow lights.
- Debris in the pool: no RT contribution (inferred; exclude the Debris layer from ray tracing if it is not already; check).
- Skyline: replace the 8 boxes with about 14 silhouette pieces of 1.5-3k triangles, without colliders.
- Fractured chunk meshes are shared (one mesh per variant), so pooling costs memory only.

## 6. Assets

**Reuse (found in the project):**
- `SM_Jersey`, `SM_Trashcan` / `_1` / `_2`, `SM_Barrel_01/02/04`, `SM_Crate_01`, `SM_Woodpallet_1`, `SM_Gascylender`, `SM_Cablespool`, `SM_Tire`, `SM_Firehydrant`, `SM_Conebarrier` (Leartes AbandonedFactory).
- `SM_Rubble_01_01`, `SM_Rubble_02_01..03` (ScansFactory MedievalRuins, loaded with `LoadRuins`).
- `SM_ConcreteColumn` / `_1` for pillars. `SM_Crane_01/02` and `SM_MainBuilding4/6/8` for the skyline.
- `GetWarpedWallMesh` / `GetJointWallMesh` / `AddWarTornWallDetails` in the builder, for wall segments and rebar.
- `CellWall` / `WallBreach`, the debris pool, `LR2BreakHull`.
- No vehicle prefab exists in the project (I searched for car, bus, truck, van and wreck).

**Make in Blender (headless, 5.3.1):**
1. **Berm modules.** 3 lengths (4, 6, 9 m), noise-displaced slabs and chunks with rebar stubs, bottom flat. 400-800 tris each, one 2K atlas. Coloured by the existing `_war.*` materials.
2. **Concrete chunk set.** 8 irregular convex chunks (20-60 tris, 0.15-0.5 m) for Jersey, rubble and wall breaks.
3. **Overturned bus.** About 1.8k tris, 11 x 2.5 x 3 m on its side, with 4 panels that can be shot out (Tier B).
4. **Wrecked cars.** 3 variants, about 1k tris each, burnt (dark material).
5. **Bent chain-link fence run.** 4 m modules on leaning posts, alpha-cut mesh, thin collider. Cheap to ray-trace (use an opaque low-poly stand-in for RT).
6. **Collapsed overpass slab.** One piece 12 m x 8 m x 0.6 m at 12 degrees tilt, with rebar and a broken pillar.
7. **Burnt tram.** One piece, 14 m, 2.5k tris.
8. **Dumpster set**: the panels, lids, frame and bag clumps from section 5.
9. **Skyline silhouettes.** 14 pieces, no collider.
10. **Crater rim.** One ring piece of broken asphalt, 12 m across.

**Materials:** `_war.renderGrey`, `renderWhite`, `renderOchre`, `brick`, `floor`, `_wm.ground` and `_wm.concrete` (the WarTorn set, already applied by `WornSurfaces`). New: burnt metal, rust, fence wire, black bag plastic. Keep to 2-3 new materials in total.

## 7. Build steps (each ends in a build and a picture check)

1. **Freeze the baseline.** Save a copy `LR2_Deadsector_Legacy` as a bench-only scene and record fingerprint and bench scores. About 0.5 h. Check: fingerprint matches before.
2. **Outline as data.** Add the polygon and an `InPlay(x,z)` helper to the builder. Make `AddPlayerClipBox`, `PlaceMapDecals`, `GenerateCoverPoints`, `BuildMinimap` and `EliminateSceneClipping` use it instead of `pMin`/`pMax` (inferred: they take the rectangle today). About 3 h. Check: build, top-down picture with the outline drawn.
3. **Polygon clip strip + temporary box berm.** About 2 h. Check: walk the whole edge in a scripted pass; no escape, no snag.
4. **Blender batch 1:** berm modules, chunk set, crater rim. About 4 h. Check: a picture sheet per piece and triangle counts.
5. **Edge dressing, N and S arms** (bus, cars, crater). About 4 h. Check: pictures from the centre and from the spawns.
6. **Edge dressing, E and W arms and the four shoulders** (overpass, tram, fence, sandbags). About 4 h. Check: pictures per stretch.
7. **Skyline swap** to the 14 silhouettes, remove the 8 boxes. About 2 h. Check: skyline pictures; frame time.
8. **Layout changes:** gate chicanes, alley breaches, neutral spawn moves, lamps and FX volumes. About 3 h. Check: spawn LOS (B46), flag anchors still reachable, pictures.
9. **NavMesh rebake and bot QA:** `LR2_Deadsector_NavMesh.asset`, stuck audit (`LR2StuckAudit`), a bot match. About 2 h. Check: no new trap places, bots use the gates.
10. **Destruction tier A:** concrete branch in `SpawnPieces`, then the modular dumpster prefab (blender batch 2). About 6 h. Check: shoot-test pictures, pool count.
11. **Destruction tier B:** the edge walls as `CellWall` and berm module HP. About 4 h. Check: grenade and bullet tests; make sure Tier C cores hold.
12. **Minimap re-bake** with the outline as a floor plan (B331 stage 3). About 1.5 h. Check: the minimap picture.
13. **Fingerprint and bench baselines:** rerun, store the new baselines, and note the legacy scene stays for comparison. About 2 h. Check the bench Hz first (82-155) before trusting any score.
14. **Frame time:** compare with the step 1 numbers at 1440p DLSS-Q; budget +0.3 ms. About 1 h.

Total about 40 h of work; steps 4-6 and 10 are the long ones.

## 8. Risks and open questions

- **Bench baselines.** Any change to the layout invalidates the HLI pinned scores for Deadsector. Decision for the user: keep a frozen legacy scene for benches, or re-baseline and lose the comparison?
- **RT cost.** The bent fence, the wrecks and the skyline could cost RT time. Plan a fallback (no fence, simpler wreck).
- **B329 fall cost.** The 25-57 ms frame at a wall collapse is still open and would also hit the edge pieces; fix it first or keep edge pieces Tier C.
- **The dumpster size.** I inferred it from the Saltworks comment; the real mesh must be measured in step 10. I also have not confirmed which of `SM_Trashcan` and `SM_Trashcan_1` is the large one on Deadsector.
- **Does a berm feel natural?** A 3 m rubble pile is climbable by jump chains; each needs a clip strip and a jump test.
- **Edge destruction.** Should shoulders ever open (a secret route)? My plan says no: the core is Tier C.
- **Seeded randomness.** The builder uses seed 4021 and `R()`; adding or removing calls changes later random picks (warp seeds), which can shift other walls. Add new pieces after all existing calls.
- **Spawn symmetry.** The edge must stay point-symmetric or one team will have a worse spawn.
- **Open question: do you want 12 or fewer extra gates?** The plan gives 4; a fifth route (diagonal) would add area beyond +15 %.
