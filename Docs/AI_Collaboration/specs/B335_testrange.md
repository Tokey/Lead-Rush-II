# Test Range ("BLACKLINE - PROVING GROUNDS", scene LR2_TestRange) - organic redesign plan

Sources read: `LR2MapBuilder.ExtraMaps.cs` (BuildTestRange, lines 521-705), `LR2MapBuilder.cs` (AddPlayerClipBox 2237, SetupDestructibleProps 2885, BakeNavMesh 3062), `LR2MapBuilder.WarTorn.cs` (WearTestRange), `DestructibleProp.cs`, `WallBreach.cs`, `LR2RangeShelters.cs`, `LR2ClothWind.cs`, `LR2Vista.cs`, `WeatherSystem.cs` (arc at line 155). Items marked (inferred) are not in the code.

Judgement: this is the bench and practice map (`LR2QABotRunner` line 1648 keeps the x=0 shooting lane for QA sight lines, and the fingerprint pins it). It gets a **full organic shell** (edge, floor outline, background framing) and a **destruction pass**. It does **not** get an interior re-layout. All 17 centre-lane blocks, the west deck, the east shatter yard, the spawns and the flags keep their exact coordinates. The extra space is apron and flank, not new combat geometry. That keeps the bench baselines diffable (shell changes only) and keeps QA valid.

## 1. Current layout (from code)

- **Play area:** `pMin(-30,-30)` to `pMax(30,30)`, 60 x 60 = 3600 m2. Floor is three boxes `CourtWest/Center/East`, each 20 x 0.5 x 64, centred x = -20/0/20, z = 0. So the floor spans x -30..30, z -32..32 and is flat at y = 0. Range lines at z = -20, -10, 0, 10, 20 are non-colliding.
- **Boundary:** four wall boxes in `Structures/Boundary`: WallN/S at z = ±30.25 (61 x 4.5 x 0.5), WallW/E at x = ±30.25 (0.5 x 4.5 x 60). `AddPlayerClipBox(pMin,pMax,10)` adds four PlayerClip strips (0.4 m thick, 10 m high) at ±30.3 and a 10.2 m ceiling slab (no NavMesh). `ClipCornerSE` (2.2 x 4 x 2.2) at (28.9, 2, -28.9) fills a pocket left by SM_MainBuilding2.
- **Background:** corner towers `SM_Silo` (-33,33), `SM_Slio1` (33,33), `SM_CylenderBuilding` (-33,-33), `SM_MainBuilding2` (33,-33), all at scale 1.15. Cranes at (-24,38) and (24,-38). `LR2Vista` adds a tree line (180-260 m), hills (450-750 m) and mountains (3-4 km, pulled in to 940 m).
- **Centre lane (x = 0 axis kept clear):** 17 blocks.
  - 7 low (1.08 m): (0,0), (±5.5,±6.5) x4, (-2.8,8.2), (2.8,-8.2).
  - 10 tall (columns at 2.3 / 1.95 / 2.15 m): (±4.5,±15.5) x4, (-2.4,-18.5), (2.4,18.5), (±14.5,±19.8) x4.
  - Prefabs are `SM_Jersey`, `SM_Cablespool` (every 3rd) and `SM_ConcreteColumn`. Fallback is a warped box (`GetWarpedWallMesh`).
- **West elevation lane:** deck 6 x 12 at y = 1.52, centred (-18,0). Supports 5.4 x 1.44 x 11.4. Ramps N/S (`Stairs`) from z = ±10.5 to ±6, parapet at x = -15.2. Mantle crate box (-12.5,0), pallet (-12.5,1.9), `SM_BigPipe` x2 at (-26.5,±8), cones, extinguisher, grass at x = ±28.4.
- **East shatter yard (x 14-23):**
  - Glass panels A/B at (16,4) and (16,-4), each 3.2 x 2.2 with a frame.
  - Jerseys at (15.5,±11), crates (18.5,±7.5).
  - Explosives in a row along z = 0: `SM_Barrel_01` (14,0), `SM_Gascylender` (18,0), and `SM_Barrel_02` (22,0), which is a plain metal drum, not explosive (the name has no "barrel_01").
  - Tires (23,±8). Grenade station (17,2.5).
- **Spawn baffles:** at z = ±21.5, 0.5 thick, 2.4 high. Centre 9.4 wide, west and east 10.6 wide at x = ±14.2. That is 6 boxes, leaving 4.2 m walkways at x = ±(4.7..8.9).
- **Spawns:** Alpha at (0,-25.5), (±16,-24.5); Bravo at (0,25.5), (±16,24.5); free spawns (±24,0). Ammo crates (±8.5,0). Tactical points: overlook on the deck, choke (0,0), patrol (17,0), (0,±14). Flag anchors: centre, west deck, east yard, N/S courts at z = ±14.5.
- **Shelters (B306, runtime only, `LR2RangeShelters`):** 3 roofs, not in the scene file, so not in the fingerprint and not in automated runs.
  - S spawn roof at (0,-26.6), 13 x 6.6 m, 3.1 to 3.6 m high.
  - N spawn roof at (0,26.6), same size.
  - E lean-to at (27.2,0), 9 x 5.6, 2.9 to 3.5 m high.
  - Each has 6-8 thin posts with carving NavMeshObstacles and a lamp. `LR2ClothWind` hangs canvas on the same coordinates.
- **Storm arc (B306):** `WeatherSystem` scene entry `LR2_TestRange`: Drizzle, then Thunderstorm, then Drizzle, then DuskClear, with `goldEnd`. It does not depend on map shape.
- **Destructible today (`SetupDestructibleProps`):**
  - Every collider prop under `Props` and every `Structures` child whose name contains Glass, Crate, Bollard and similar gets a `DestructibleProp`.
  - HP by name: glass 25, explosive barrel/gas 65 (blast 5.5 m, 90 damage), wood and crate 85, plastic/cone/tire 75, metal/spool/pipe 120, anything else (Jersey, columns) concrete 200. Explosion damage counts x2.4.
  - Hit effects: three damage stages (tint at 65% and 30% HP) and a 9 cm jolt. On break the collider is turned off and the object is deactivated, which removes its carving NavMeshObstacle and opens the path. Nearby CoverPoints within 2.1 m are disabled.
  - Debris: pooled, 96 pieces maximum, with piece shapes by material (planks, shards, sheet, crushed drum hull via `LR2BreakHull`, 4 hulls max, 30 s).
  - **Not destructible:** the 4 range walls, 6 baffles, deck, deck support, parapet and floor. The walls get B324 `WallBreach` runtime breaches and 5 cm cell shot holes (max 40 cm, never passable), live play only.
  - The map file has no cover count in code. Cover points are generated on a 2.2 m grid at sample heights 0.4 and 1.85, so the count is a build-log number.
- **The big garbage thing:** **not on this map.** There is no dumpster/skip/compactor/junk pile in `BuildTestRange`. The only `SM_Trashcan` dumpsters are on Deadsector (`ExtraMaps.cs` lines 206-207), with a note about Saltworks at `LR2MapBuilder.cs` 2438. Give it to whichever agent has those maps. Section 5 gives a reusable design that also works here if a junk pile is added to the SW wreck yard.

## 2. Problems

- The floor is a rectangle and the walls are a closed box with 90-degree corners. The 4.5 m walls are the only edge, so the skyline (towers, cranes) is only seen over a wall top.
- The corner towers at (±33,±33) sit exactly on the box diagonals, which is square and symmetric. Everything is mirrored N-S and E-W.
- WearTestRange scatters grit only within ±29.8 and keys on `Wall*` names (and `WallBreach` also keys on `Wall*` plus box shape).
- Lanes are clean parallel strips, with no slope, kerb or level change except the 1.6 m deck.
- Sight lines to preserve: (a) x = 0 from z = -25.5 to 25.5, which `LR2QABotRunner` allows at most 1 exposed pair on; (b) spawn-to-spawn blocked by the baffles on every other line; (c) deck-to-yard view across x -15 to 14 with the glass in it; (d) the four 4.2 m baffle walkways.

## 3. New organic boundary

**Outline polygon, clockwise seen from above (x, z).** 20 points, roughly 4170 m2 (about +16 %; area estimated by scaling a shoelace result of 4529 m2 for the first draft, inferred), bounding box ±35 m:

`(-13,33.5) (0,35) (13,33.5) (24,30) (31.5,23) (34.5,11.5) (35,0) (34,-11.5) (30.5,-23) (23,-30.5) (11.5,-34) (0,-35) (-11.5,-34) (-23,-30.5) (-30.5,-23) (-34,-11.5) (-35,0) (-33.5,11.5) (-30.5,23) (-24,30)`

Check: all spawns, shelters (S roof z -29.9..-23.3, E roof x 24.4..30) and the deck stay inside with at least 4 m of free floor to the edge. Jitter the points +-0.8 m in the build (seeded) so no two edge points read as a circle. Keep the corner towers; the new corners at (±31,±27) drop the towers beyond the edge, so they read as ruins behind it.

**What forms each stretch, and why it is a natural limit:**

| Stretch | Edge | Why it reads as a limit |
|---|---|---|
| N (Bravo), x -13..13 | Range backstop: earth berm 2.5-3.2 m high with a shot-up concrete retaining wall segment; shelter roof back rests on it | A real range backstop |
| NE, (24,30)-(34.5,11.5) | Collapsed corner wall and rubble slope, rebar sticking out, the old tower base visible behind | Ruins; steep rubble |
| E, z -11.5..11.5 | Cut earth bank, retaining wall, rock outcrop; lean-to roof is built into it | Cliff cut |
| SE | Drainage ditch with standing storm water 2 m wide, fence along the far lip | Water and a drop |
| S (Alpha) | Mirror of N but not identical: sandbag/HESCO line bending and an earth berm | Backstop |
| SW | Wreck line: tilted containers (`SM_LR2_Container_Warp0-3`) and a pipe stack (`SM_BigPipe`) | Blocked by large objects |
| W | Chain-link fence that bends, sags and has holes, backed by an overgrown bank | A fence that bends |
| NW | Concrete wall segment broken in a long step, then rubble | Collapsed wall |

**Enforcement without invisible-wall feel:**

1. The visible edge is made of physical geometry that blocks first: berm and bank slopes steeper than the nav agent's 46 degrees (`ConfigureNavAgent`), and dense rubble or wrecks at the toe. A player pushes against something solid.
2. A PlayerClip strip follows the polygon as thin boxes (one per segment, about 20) 0.8-1.0 m **inside the berm or rubble body**, so the player is stopped by what looks like the slope. Keep the 10.2 m ceiling slab, rebuilt for the larger area.
3. A kill volume 3 m outside the polygon as a last resort (check how existing `KillZone` serialised values are used in the fingerprint; inferred).
4. Keep `LR2StuckAudit` in mind: no ledge pockets between clip and wall (as with `ClipCornerSE`).

## 4. Layout inside

- **Unchanged:** every lane, block, the deck, the yard, the baffles and all spawns.
- **Apron that grows:** about 2-5 m of new floor on every side of the old 60 x 60 square. It is not combat space, but it lets walkable edge detail exist:
  - **West:** a 5 m wide fenced strip behind the deck (x -35..-30) with the two big pipes in it. It is a short flank for the west deck: bots may use it, with a single 2.4 m entrance at z = ±6 that is easy to cover from the deck.
  - **East:** drainage ditch edge. The new floor between x = 30 and the bank is a shallow, wet strip with the lean-to roof's edge.
  - **North and south:** the backstop berms push 4-5 m back from where walls were. The space between the baffle line (z = ±21.5) and the berm grows from 8.8 m to about 12 m, which gives the spawn shelters room and removes the cramped spawn feel.
- **Two new low flank routes, about 1 m wide, behind rubble on the NE and SW diagonals**, each with a 0.6 m step so crouch-cover works. They reconnect with the lane at z = ±14. Both are outside the x = 0 sight line. Keep this to 2 routes so the 1v1 bench does not get new camps.
- **Spawns:** keep the 6 team spawns and 2 free spawns where they are. Optionally add 2 more spawns per team at (±8,±26.5) for 12-player (6v6) matches (today there are only 3 per side). They must pass the existing spawn-LOS rule (0 exposed spawn-to-spawn pairs, the center-lane exception allows 1).
- **1v1:** unchanged sight lines. **6v6:** 6 + 6 spawn slots need the 2 extra spawns per side; the added apron prevents stacking at the baffles.

## 5. Destruction modularity

**Tier A, props that break into chunks.** Use `DestructibleProp` unchanged (it already handles material-specific pieces, damage stages, pooling, NavMesh uncarving):
- 5 crates and pallets, 2 glass panes (extend to pre-fractured pane with 14-16 shards; 16 pieces already via `SpawnPieces`), 3 explosive barrels/cylinder (blast 5.5 m / 90), 2 tires, 2 cones, spools (metal 120), 2 trash-bin-class plastic.
- **New for the Jersey blocks (7 low) and columns (10 tall), the big concrete cover:** a pre-fractured variant. Today they shatter into 5 cubes of 200 HP concrete.
  - Blender builds `SM_LR2_Jersey_Frac` with 4 chunks (two ends, middle, kerb) and `SM_LR2_Column_Frac` with 5 stacked drum chunks plus a cap, with simplified convex colliders on each chunk.
  - Staged break: HP 200, first stage removes the upper half and leaves a 0.9 m stump (still crouch cover), second stage clears it. This needs a small `StagedDestructible` component and swapping the carved NavMeshObstacle from the full size to the stump size at stage 1.
  - Cover points: disable the high-cover points and keep low ones at the stump.
- Source damage: bullets (chip, 3 tints), grenades (x2.4), barrel blasts (radius 5.5, chain reaction).

**Tier B, cover walls that lose segments.**
- **Spawn baffles (west and east, 4 boxes):** replace each box with 1.5 m wide segment prefabs x 2.4 m high x 0.5 m (14 segments total; 7 per side, with 10.6 m / 1.5 m rounded up). Each segment is 400 HP concrete, so bullets only chip (decals) and a grenade or two removes it. Under each segment keeps a 0.35 m rebar-stub footing, which is not walkable.
- **Centre baffle segments (2 x 9.4 m, 6 each):** this one is **Tier C-light**: segments chip and crack but cannot be removed from the lower 1.4 m, so spawn-to-spawn sight on x = 0 stays blocked. Without this rule the QA rule of at most 1 exposed pair breaks.
- **Deck parapet:** 4 segments (0.45 x 0.9 x 5.2 split), 300 HP.
- **Boundary walls:** the `WallBreach` CellWall system (5 cm cells) already makes shot holes. Reuse it on the new wall-like stretches (N retaining wall, NW broken wall, E retaining wall). Walls the player can get behind (rubble) are static.

**Tier C, never falls (holds the shape):** floor, ramps and deck support, the berms/banks/rock outcrops, the shelter roofs and posts (runtime, so not destructible; if the user wants roofs to be hit by grenades, make the posts carving pieces that can break), PlayerClip, glass frames (not covered by the break name list, so they stay).

**NavMesh:** all Tier A/B pieces keep the existing carving NavMeshObstacle (`carveOnlyStationary`), with `NavMeshModifier.ignoreFromBuild`, so destruction opens paths at runtime and the baked mesh is built without them. Berms, banks, floor, deck stay static in the bake. Chunks and debris use layer Debris (not in the nav bake mask, which is Default, Obstacle, PlayerClip).

**Perf and ray-tracing budget:**
- Today's debris pool is capped at 96. Keep it. Chunks per object: at most 6, shard glass at 16 (existing).
- Chunks go to sleep after 4 s, shrink and disappear after 12-30 s (existing hull is 30 s with 1.5 s shrink). Never more than 4 hulls.
- Static shell budget: berms and banks as one merged mesh per stretch (8 meshes, at most 6k triangles each), rocks at most 12 instances (`SM_Rock1-3`), rubble as 6 merged piles (use `SM_LR2_Rubble0-2` and `SM_Rubble_01_01`), and 0 new lights (the existing lamps and 4 bounce lights stay). Render and collision of chunks are set in the prefab so they are one mesh per chunk.
- Pre-fractured Jersey/column variants only exist in the scene as intact meshes (1 renderer, 1 collider each); chunks are instantiated from the pool on break, not placed in the scene. So the RT cost of the scene does not increase from the pre-fracturing.

## 6. Assets

**Reuse (found in project):** `SM_Jersey`, `SM_ConcreteColumn`, `SM_Cablespool`, `SM_Crate_01/02`, `SM_Barrel_01/02`, `SM_Gascylender`, `SM_Tire`, `SM_Conebarrier`, `SM_BigPipe`, `SM_Woodpallet_2`, `SM_Grass1/2` (Leartes AbandonedFactory pack); `SM_Rock1/2/3` (`LeartesStudios/AbandonedFactory/.../Rocks`); `SM_LR2_Container_Warp0-3` and `SM_LR2_Rubble0-2` (`Assets/LR2/Meshes/Procedural`); `SM_Debris_01-09`, `SM_Rubble_01_01` (ScansFactory MedievalRuins), `SM_RockFormation_01_C/04_A/04_B` (Polyart); towers and cranes already used in the background.

**Make in Blender 5.3.1 (headless Python):**
1. `SM_LR2_TR_Berm_A-D`: 4 berm profile strips, 6 m long, 2.5-3.2 m high, noisy crest, 48-60 degree face, tileable ends, about 800 triangles each (so 8 stretches use 2 per stretch plus 4 variants).
2. `SM_LR2_TR_Bank_A-C`: cut earth bank with a retaining wall base, 6 m long.
3. `SM_LR2_TR_Rubble_Slope_A-C`: 5 m rubble slope with rebar, for NE/NW/SE.
4. `SM_LR2_TR_Fence_Bent_A-C`: chain-link fence 4 m sections, bent and sagging, with holes, as an alpha-card cluster (not geometry) to keep triangles low.
5. `SM_LR2_Jersey_Frac` (4 chunks) and `SM_LR2_Column_Frac` (5 chunks + cap), each with convex collider chunks and an intact-shell variant for the scene.
6. `SM_LR2_Baffle_Seg` (1.5 x 2.4 x 0.5), with a 3-stage crack texture variant, plus 2 chunk shapes for its debris.
7. `SM_LR2_TR_Ditch_Water` (a 12 m trough mesh) for the SE ditch.

**Materials:** reuse `_wm.ground`, `_wm.concrete`, `_wm.block`, `_wm.plate`, `_wm.dirt` (War-torn set in `LR2MapBuilder.WarTorn.cs`); new: berm earth (reuse the dirt look plus a rain-wet variant from `WeatherSystem`), standing water (the B306 puddle material), rusty chain-link alpha. All must go through the wet-surface swap so rain works on them.

## 7. Build steps (each one build + picture check)

1. **Outline and floor (about 4 h):** replace the 3 floor boxes with one extruded polygon mesh and a MeshCollider (Default layer, surface Concrete); same for the outer apron. Remove the four walls. Picture: top-down and a player-eye view from each spawn. Check: no floor gaps (`LR2StuckAudit`).
2. **PlayerClip polygon (about 2 h):** ~20 thin boxes plus ceiling. `LR2StuckAudit` (traps/jump-outs), `LR2PropAudit` (blocked spawns, 0/8 baseline).
3. **Edge geometry, N and S (about 5 h):** Blender berms and retaining walls, place, merge. Pictures from the x = 0 line looking N and S.
4. **Edge geometry, E, SE, W, SW, NE, NW (about 8 h):** Blender assets 2-4, 7. Pictures in clear weather and in the storm (rain, wet surfaces, puddle look).
5. **Background and war wear update (about 3 h):** move the towers and cranes to read as ruins behind the new edge, update `WearTestRange` grit to the polygon (reject points outside), drop the `Wall*` name dependency, or add `WallBreach`-compatible names for the 3 wall-like stretches.
6. **Shelters and cloth (about 2 h):** the runtime shelters, `LR2ClothWind` and the lamp coordinates are hard-coded (z ±26.6, x 27.2). Check they still sit against the new berms, otherwise change their back edge, and check wet-surface rain (`ShelterOf`).
7. **Bake and gates (about 3 h):** NavMesh rebake, cover-point regenerate, `GenerateCoverPoints(-35..35)`, minimap rebake (see risks), spawn-LOS check via `LR2QABotRunner`, then new fingerprint baseline (`LR2MapGameplayFingerprint.DumpBatch`, `Tools/map_fingerprint_diff.py`: expect only shell changes in the diff, none in the 17 blocks, deck or yard).
8. **Destruction tier A (about 6 h):** `SM_LR2_Jersey_Frac`, `SM_LR2_Column_Frac`, `StagedDestructible`, stump NavMesh swap. Test: shoot, grenade, barrel chain. Check bots re-path. Frame time (7.8 ms Foundry baseline; check the Test Range number before and after).
9. **Destruction tier B (about 5 h):** baffle segments (west/east removable, centre capped), parapet, `WallBreach` on the new wall stretches. Check the centre baffle rule against the QA spawn-LOS, then bot QA (the bench) and a full re-bench to set new HLI baselines for the TestRange scene.
10. **Optional spawns +2 per team and 2 flank routes (about 3 h):** re-run LOS, 6v6 bot match, 1v1.

Total: roughly 40 h of build and checking work, mostly steps 3, 4 and 8.

## 8. Risks and open questions

- **Bench:** the TestRange HLI baseline and NavMesh checksum change. If the user wants bench continuity, ask whether to freeze a "classic" TestRange scene copy for the HLI bench (the plan assumes the old numbers are retired and rebuilt).
- **Hard-coded coordinates** exist in `LR2RangeShelters`, `LR2ClothWind`, `LR2QABotRunner`, `WearTestRange`, `PlaceMapDecals(pMin,pMax,130)` and the minimap. Not all of them were opened (the `LR2RainImpacts` and minimap bake handling of non-rectangular maps were not read, inferred). `BuildMinimap` takes a rectangle; the floor plan outside the polygon may need masking.
- **Invisible-wall risk** if the PlayerClip is not inside the berm body. Needs a picture check from the walkable side.
- **Centre-lane QA rule:** exposed pairs at most 1 on this map. Any removable baffle in the middle breaks it; the plan keeps the centre baffle capped.
- **Destroyed cover and bots:** destroyed Tier A/B pieces open new sight lines in a bench map and make it less reproducible. Ask whether destruction should be **off in automated bench runs** (suggested: yes, via a `-lr2Destruct` flag like `-lr2Breach`).
- **RT cost** of the shell: unknown until measured (berm meshes should be fine; the standing water and alpha fence are the risks). Fallback: drop the fence cards to a static low-poly mesh and the water to a flat decal-like mesh.
- **Question to the user:** should the Test Range stay a clean "practice" place (tidy, symmetric) with only a more natural edge, or become a battle-torn place like the others? The plan assumes the first for the interior and the second for the edge.
- **Garbage thing:** not on this map (see section 1). If the user means the Deadsector or Saltworks dumpster (`SM_Trashcan`, a hollow mesh with a PlayerClip `MoveBlock`), its modular design is: a lid chunk plus 2 side panels plus a body shell, a first stage that removes the lid and one side (bullets), a second stage that crushes it to a low (0.7 m) heap pile at 1/3 of its height (grenade), and a final scatter of 12 small trash pieces (pooled). It keeps its `MoveBlock` until the second stage so that nobody falls inside.
