# Third-party assets (not in this public repository)

Lead Rush II uses paid or licensed Unity Asset Store content that cannot be redistributed publicly, so it is
excluded by `.gitignore`. To open the project, import these packages into the listed folders (same names and
paths, so existing GUID references resolve), then run **LR2 > Build Everything** in Unity 7000.0.0b2 (HDRP 17.7).

| Folder | Content |
|---|---|
| `Assets/Kinemation/` | KINEMATION FPS Animation Framework (v4). Includes local LR2 fixes in `KRigComponent`, `FPSBoneController` and `FPSCameraController`. |
| `Assets/KinemationDemo/` | Demo content of the FPS Animation Framework (humanoid player, weapons, animations, SWAT soldier) |
| `Assets/Demo/` | Legacy Kinemation v3 FPS Framework demo (old research scene) |
| `Assets/LeartesStudios/` | Leartes Studios environment packs (Abandoned Factory and others) |
| `Assets/ScansFactory/` | ScansFactory photoscanned forest (curated subset) |
| `Assets/UnityTechnologies/` | Unity HDRI Pack and other Unity Technologies Asset Store packs |
| `Assets/AllSkyFree/` | AllSky Free skyboxes |
| `Assets/Polyart/`, `Assets/Orbs/`, `Assets/Rhinox Studio/` | Asset Store environment and VFX packs |
| `Assets/Heat - Complete Modern UI/` | Heat - Complete Modern UI |
| `Assets/LR2/Audio/`, `Assets/Audio/` | Sound effects from a private local library (not licensed for redistribution) |

The bolt rifle (HARROW LR-8) uses the L115A3 model of the KINEMATION demo content. `Tools/bake_gun_meshes.py` bakes it into
`Assets/StreamingAssets/LR2/Guns/` (not in git). Without that file the rifle has the game's own simpler model, and the public build
leaves the file out.

### Open Font Software (SIL Open Font License 1.1, Included in Repo)

| Folder / Files | Content | License |
|---|---|---|
| `Assets/LR2/UI/Fonts/SairaStencilOne-Regular.ttf` | **Saira Stencil One** (Omnibus-Type, `SairaStencilOne-OFL.txt`): war-torn stencil display headings (`B32`) | SIL OFL 1.1 |
| `Assets/LR2/UI/Fonts/BarlowCondensed-*.ttf` | **Barlow Condensed** (`BarlowCondensed-OFL.txt`): compact HUD & settings typography (`B32`) | SIL OFL 1.1 |

### CC0 sky HDRIs (Public Domain, Included in Repo)

| Files | Content | License |
|---|---|---|
| `Assets/LR2/Resources/HDRI/kloofendal_48d_partly_cloudy_puresky_4k.hdr` | **Kloofendal 48d Partly Cloudy (Pure Sky)**, Greg Zaal and Jarod Guest, Poly Haven: Test Range, Aim Lab (`B213`) | CC0 1.0 |
| `Assets/LR2/Resources/HDRI/autumn_field_puresky_4k.hdr` | **Autumn Field (Pure Sky)**, Poly Haven: Foundry (`B213`) | CC0 1.0 |
| `Assets/LR2/Resources/HDRI/citrus_orchard_road_puresky_4k.hdr` | **Citrus Orchard Road (Pure Sky)**, Poly Haven: Saltworks, main menu (`B213`) | CC0 1.0 |
| `Assets/LR2/Resources/HDRI/overcast_soil_puresky_4k.hdr` | **Overcast Soil (Pure Sky)**, Poly Haven: Deadsector (`B213`) | CC0 1.0 |

| `Assets/LR2/Resources/HDRI/*_8k.hdr` (not in git) | The full versions of the same four photos with their land: **Kloofendal 48d Partly Cloudy**, **Autumn Field**, **Citrus Orchard Road**, **Overcast Soil**, Poly Haven, 8k (`B323`; `Tools/hdri/fetch_land.py`) | CC0 1.0 |

Downloaded unmodified (4k Radiance `.hdr`, MD5-checked against the Poly Haven API) from https://polyhaven.com/hdris. The sun
disc is clamped at import (`LR2HdriImport.cs`), not in the files. `Tools/hdri/hdri_measure.py` reproduces the sun direction and
sky lux values in `LR2SkyCatalog.cs`.

### CC0 instrument samples (Public Domain, Included in Repo)

The music kits `Assets/StreamingAssets/LR2/Score/*.lrk` are made by `Tools/music/` from sample libraries whose license files all are CC0 1.0:
**Versilian Community Sample Library** (VCSL), **VSCO 2 Community Edition**, and the drum, bass, guitar and string libraries
**Big Rusty Drums**, **Frankensnare**, **Growlybass**, **Guitars** and **String Cyborgs** (sfzinstruments). The samples are cut, mixed and processed.

### CC0 3D models (Public Domain, Included in Repo)

25 models of [Poly Haven](https://polyhaven.com/models) stand on the walls, under the roofs and on the racks of the four maps. The site gives all
of its assets under [CC0 1.0](https://polyhaven.com/license). Folder: `Assets/LR2/Props/CC0/<folder>/`.

| Folder | Model | Author | Source | License |
|---|---|---|---|---|
| `aircon` | **Exterior Aircon Unit** | Monsta3D | https://polyhaven.com/a/exterior_aircon_unit | CC0 1.0 |
| `powerbox` | **Power Box 01** | Rico Cilliers (Modeling & Texturing), Yann Kervran (Rigging) | https://polyhaven.com/a/power_box_01 | CC0 1.0 |
| `crane` | **Overhead Crane** | Timothy3D | https://polyhaven.com/a/overhead_crane | CC0 1.0 |
| `shutwin` | **Rollershutter Window 01** | MP | https://polyhaven.com/a/rollershutter_window_01 | CC0 1.0 |
| `shutdoor` | **Rollershutter Door** | MP | https://polyhaven.com/a/rollershutter_door | CC0 1.0 |
| `ladder` | **Modular Fire Escape** | Juniix | https://polyhaven.com/a/modular_fire_escape | CC0 1.0 |
| `valverun` | **Modular Industrial Pipes 01** | Jorge Camacho | https://polyhaven.com/a/modular_industrial_pipes_01 | CC0 1.0 |
| `flood` | **Flood Lights** | James Ray Cock | https://polyhaven.com/a/flood_lights | CC0 1.0 |
| `duct` | **Modular Airduct Circular 01** | Riley Queen | https://polyhaven.com/a/modular_airduct_circular_01 | CC0 1.0 |
| `seclight` | **Security Light** | Maximilian Schuster | https://polyhaven.com/a/security_light | CC0 1.0 |
| `walllamp` | **Industrial Wall Lamp** | Kuutti Siitonen | https://polyhaven.com/a/industrial_wall_lamp | CC0 1.0 |
| `camera` | **Security Camera 01** | Alexander Otterbeck (Modeling & Texturing), Yann Kervran (Rigging) | https://polyhaven.com/a/security_camera_01 | CC0 1.0 |
| `halllamp` | **Hanging Industrial Lamp** | Kuutti Siitonen | https://polyhaven.com/a/hanging_industrial_lamp | CC0 1.0 |
| `tube` | **Mounted Fluorescent Lights** | Ulan Cabanilla | https://polyhaven.com/a/mounted_fluorescent_lights | CC0 1.0 |
| `alarm` | **Fire Alarm** | Slinc | https://polyhaven.com/a/fire_alarm | CC0 1.0 |
| `jerrycan` | **Metal Jerrycan Green** | Ulan Cabanilla | https://polyhaven.com/a/metal_jerrycan_green | CC0 1.0 |
| `gasbottle` | **Propane Tank** | Slinc | https://polyhaven.com/a/propane_tank | CC0 1.0 |
| `toolbox` | **Metal Toolbox** | Mateusz Sadek | https://polyhaven.com/a/metal_toolbox | CC0 1.0 |
| `toolchest` | **Metal Tool Chest** | Yann Kervran (Rigging), John Hutcheson (Modeling & Texturing) | https://polyhaven.com/a/metal_tool_chest | CC0 1.0 |
| `ammobox` | **Ammo Box** | DanKit | https://polyhaven.com/a/ammo_box | CC0 1.0 |
| `cement` | **Cement Bag** | PierreB3D | https://polyhaven.com/a/cement_bag | CC0 1.0 |
| `tyre` | **Old Tyre** | MP | https://polyhaven.com/a/old_tyre | CC0 1.0 |
| `crowbar` | **Crowbar 01** | Alexander Otterbeck | https://polyhaven.com/a/crowbar_01 | CC0 1.0 |
| `sledge` | **Sledgehammer 01** | Dylan Guzman | https://polyhaven.com/a/sledgehammer_01 | CC0 1.0 |
| `vice` | **Bench Vice 01** | Yann Kervran (Rigging), Antanas Kep (Modeling & Texturing) | https://polyhaven.com/a/bench_vice_01 | CC0 1.0 |

Changed from the originals: only the parts that the game needs, fewer triangles and four further levels made in Blender, new origins, the door shutter 15 % less deep; the 1k pictures
(MD5-checked against the Poly Haven API) are packed as colour, normal and HDRP mask. `LR2Cc0Import.cs` makes the meshes and materials from them.

### Poly Haven surfaces (Included in Repo, put together)

Walls, floors, streets, containers, sheets, rust, soil and wood of the maps (`Assets/LR2/Materials/Environment/Generated/*.jpg`) are put together from these photographed surfaces.

| Asset | Name | Author | Source | License |
|---|---|---|---|---|
| `concrete_wall_007` | **Concrete Wall 007** | Dario Barresi (Processing), Rico Cilliers (Tiling), Charlotte Baglioni (Photography) | https://polyhaven.com/a/concrete_wall_007 | CC0 1.0 |
| `dirty_concrete` | **Dirty Concrete** | Rob Tuytel | https://polyhaven.com/a/dirty_concrete | CC0 1.0 |
| `concrete_floor_01` | **Concrete Floor 01** | Rob Tuytel | https://polyhaven.com/a/concrete_floor_01 | CC0 1.0 |
| `garage_floor` | **Garage Floor** | Jenelle van Heerden | https://polyhaven.com/a/garage_floor | CC0 1.0 |
| `concrete_floor_02` | **Concrete Floor 02** | Rob Tuytel | https://polyhaven.com/a/concrete_floor_02 | CC0 1.0 |
| `gravel_concrete_03` | **Gravel Concrete 03** | Charlotte Baglioni | https://polyhaven.com/a/gravel_concrete_03 | CC0 1.0 |
| `plastered_wall_03` | **Plastered Wall 03** | Rob Tuytel | https://polyhaven.com/a/plastered_wall_03 | CC0 1.0 |
| `grey_plaster_02` | **Grey Plaster 02** | Rob Tuytel | https://polyhaven.com/a/grey_plaster_02 | CC0 1.0 |
| `peeling_painted_wall` | **Peeling Painted Wall** | Dimitrios Savva | https://polyhaven.com/a/peeling_painted_wall | CC0 1.0 |
| `brick_wall_006` | **Brick Wall 006** | Jan Burghardt | https://polyhaven.com/a/brick_wall_006 | CC0 1.0 |
| `concrete_block_wall` | **Concrete Block Wall** | Charlotte Baglioni | https://polyhaven.com/a/concrete_block_wall | CC0 1.0 |
| `worn_corrugated_iron` | **Worn Corrugated Iron** | Jenelle van Heerden (Processing), Dimitrios Savva (Photography) | https://polyhaven.com/a/worn_corrugated_iron | CC0 1.0 |
| `rusty_metal_05` | **Rusty Metal 05** | Amal Kumar | https://polyhaven.com/a/rusty_metal_05 | CC0 1.0 |
| `container_side` | **Container Side** | Dimitrios Savva | https://polyhaven.com/a/container_side | CC0 1.0 |
| `rust_coarse_01` | **Rust Coarse 01** | Dimitrios Savva (Photography), Rico Cilliers (Processing) | https://polyhaven.com/a/rust_coarse_01 | CC0 1.0 |
| `rusty_metal_04` | **Rusty Metal 04** | Amal Kumar | https://polyhaven.com/a/rusty_metal_04 | CC0 1.0 |
| `asphalt_02` | **Asphalt 02** | Rob Tuytel | https://polyhaven.com/a/asphalt_02 | CC0 1.0 |
| `worn_asphalt` | **Worn Asphalt** | Amal Kumar | https://polyhaven.com/a/worn_asphalt | CC0 1.0 |
| `weathered_brown_planks` | **Weathered Brown Planks** | Dimitrios Savva (Photography), Rico Cilliers (Processing) | https://polyhaven.com/a/weathered_brown_planks | CC0 1.0 |
| `metal_plate` | **Metal Plate** | Rob Tuytel | https://polyhaven.com/a/metal_plate | CC0 1.0 |
| `brown_mud_dry` | **Brown Mud Dry** | Rob Tuytel | https://polyhaven.com/a/brown_mud_dry | CC0 1.0 |
| `green_metal_rust` | **Green Metal Rust** | Rob Tuytel | https://polyhaven.com/a/green_metal_rust | CC0 1.0 |

Changed from the originals: `Tools/gen_photo_surfaces.py` lays them at their real size, cuts single bricks, blocks and boards onto the grid of the game's walls, blends several of them
by computed masks and changes tone and colour. `Tools/fetch_photo_surfaces.py` fetches the 2k originals (MD5-checked against the Poly Haven API).

### Poly Haven rock surfaces of the Mars map (Included in Repo)

`Assets/LR2/Resources/LR2/Mars/rock_*.jpg.bytes` are made from two photographed surfaces by `Tools/mars/make_rocks.py`; the shapes of the boulders are made by the same program.

| Asset | Used for | Source | License |
|---|---|---|---|
| `rock_face_03` | sandstone | https://polyhaven.com/a/rock_face_03 | CC0 1.0 |
| `seaside_rock` | basalt | https://polyhaven.com/a/seaside_rock | CC0 1.0 |

### CMU motion capture (Included in Repo)

| Files | Content | License |
|---|---|---|
| `Assets/LR2/Resources/LR2Falls.bytes` | CMU Graphics Lab Motion Capture Database, take 127_23 "Run Dive Over Roll Run" (BVH conversion: https://github.com/una-dinosauria/cmu-mocap): the landing roll | Free for use in research and commercial projects worldwide (CMU's terms as quoted by the conversion) |

The data used in this project was obtained from mocap.cs.cmu.edu. The database was created with funding from NSF EIA-0196217.
Changed from the original: cut, retimed, mirrored, retargeted to the soldier's skeleton, head and legs tucked, put on the ground (`Tools/anim/build_falls.py`).

### CC BY 4.0 motion capture (Included in Repo)

| Files | Content | License |
|---|---|---|
| `Assets/LR2/Resources/LR2/lr2_legs.bytes` | **The 100STYLE Dataset - Ian Mason** (https://zenodo.org/records/8127870): leg and pelvis motion of 6 of its 100 styles (`B354`) | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) |

Changed from the original: cut to legs and pelvis, scaled to the soldier, 30 frames a second, foot contacts marked, packed (`Tools/anim/build_legs.py`).

Also excluded: textures and animations that the LR2 builders derive from those packs (uniform dyes, the skull mask,
packed HDRP masks, the baked reload clip). They are regenerated by **LR2 > Build Everything**.

### War look, explosions and storm music (`B420`, 12-28)

- **No new outside textures or models.** The new marks, things, houses, lettering and flashes are drawn or built by the game's own code. Where the new big objects use a photographed rust surface, they read it from the project's own rust paint material, which is made from the Poly Haven surfaces listed above.
- **The fire and smoke sheets** (`Assets/LR2/Resources/LR2/FX/blast_*.bytes`) come from our own simulation. No outside asset is in them.
- **Storm trailer music** (kept in `_Local/`, not in this repository and not in the game): the builder's notes record samples from **Big Rusty Drums**, **VCSL**, **VSCO 2 Community Edition** and **Growlybass**, all CC0 1.0 (the licence file in each library's folder says so). Rain, thunder, heartbeat and riser are synthesised.
- **Open:** the notes do not record the download address of those four libraries. Add them before the music is published.

### Manhattan (`B426`)

- **Building shapes:** NYC 3-D Building Model (CityGML LoD2, survey of 2014), NYC Office of Technology and Innovation, [NYC Open Data](https://data.cityofnewyork.us/d/tnru-abg2). NYC Admin Code 23-502(d) gives the data without licence or restriction on use; the city may ask that source, version and changes are named. Changed: simplified, moved to the map's origin, some buildings left out, moved or given another top. The city in the game is fictional.
- **Surfaces:** CC0 photographs from [Poly Haven](https://polyhaven.com/license) and [ambientCG](https://docs.ambientcg.com/license/). The list of files goes with the textures.
