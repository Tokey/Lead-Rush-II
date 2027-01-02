# Lead Rush II

> **Start here: the whole project on one page.** **[Lead Rush II explained](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Lead_Rush_II_Explained.html)** covers everything in this repository in twelve tabs with 79 interactive figures: the game, the maps, the bots, the LLM bots, the Human-Likeness Index, the Turing test, the recorded data, QA, how the AI agents build the game, a day-by-day timeline and a glossary.
>
> - **Claude artifact, with a guide that answers questions about the project:** <https://claude.ai/artifact/D5cnECRLSNRQjwU73dwMu2>
> - **One HTML file:** [`Lead_Rush_II_Explained.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Lead_Rush_II_Explained.html) ([file in the repository](Lead_Rush_II_Explained.html)). It opens from disk without a server, and its guide searches the page and the project documents.
> - Both are the same page. It is rebuilt from the repository with `python Tools/build_hub.py`, so its numbers follow the ledgers and the HLI bench records ([how the page is built and checked](Docs/Hub/README.md)).

Lead Rush II is a tactical first-person shooter built in **Unity 7 beta (`7000.0.0b2`) HDRP** ([github.com/Tokey/Lead-Rush-II](https://github.com/Tokey/Lead-Rush-II)).

**Lead Rush II** pairs full-body procedural first-person weapon and locomotion animation (`FPSGenericPlayer` + `GenericBoneMirror`) with multi-layer volumetric clouds and HDRP lighting, utility-driven and Groq LLM tactical bots, custom per-mode match rules, persistent camera/audio settings and synchronized first-person killcam replays. The public release has four combat maps, and the source has more (see [Maps](#maps)).

![Lead Rush II - Main Menu and Tactical Recon](Docs/Media/main_menu_hero.png)

## Download and play

1. Download **[LR2Launcher.exe](https://github.com/Tokey/Lead-Rush-II/releases/latest/download/LR2Launcher.exe)** (from the [latest release](https://github.com/Tokey/Lead-Rush-II/releases/latest)).
2. Put it in an empty folder and run it. It installs the game (about 4.1 GB) into a `Lead Rush II` folder next to itself and checks every file.
3. Press **PLAY**. Each later start checks for a new release and downloads only the files that changed.

This is the **public edition**: skirmish against bots, spectating, and LAN or direct-IP multiplayer on the four maps. The research parts (the Experiments and Turing test tabs) and the LLM bots are left out. Match logs are still written to the game's `Data/Logs` folder. Windows 10 or 11, 64-bit. The launcher is not signed, so Windows SmartScreen may ask you to confirm the first time ("More info", then "Run anyway"). The launcher's code is in [`Tools/LR2Launcher`](Tools/LR2Launcher).

<!-- HLI3:BEGIN -->
**Human-likeness (HLI v3.3, against the newest matches of the player, updated after every round):** the fitted bot in the game, `g1`, which plays from short recorded pieces of the player's own mouse and keys, scores **89.3** (mean of 21 benches, 85.2 to 92.4, detector AUC 0.717). The bot before it, `b0h`, has 82.4. On matches of the player that were held out until the end, the detector reads 0.64 for the new bot and 0.86 for the old one (0.5 is guessing). The player's own matches score 97.6 on the same ruler, the old hand-written bot 39.5, and the deliberately robotic one 0.0. The best other form so far, `g3`, reads 89.4 on 7 benches, which is not a real difference (p = 0.64). The target is 90. Each stretch of play alone already scores 96.9 (the player 97.2); what is missing is the detector, which would have to fall to about 0.70. All rounds: **[ROUNDS.md](Docs/Research/HLI_v3/ROUNDS.md)**.

On the older ruler, HLI v3, the last run of the series that ended on 12-14, `v3i76`, scored **76.65** (80 % interval 66.7-83.9, detector AUC 0.807). The best single run is **87.39** (`v3i27`), the highest of many runs and so a noise maximum. The target is 90. Runs of the same profile differ by about 4 points (standard deviation), so a single run is not the level of a profile. The player's own held-out segments score 95.4 on average. A repaired second score, HLI v3.1, reads 86.7 on 8 runs of the shipped profile (standard deviation 1.4). HLI v3, v3.1, v3.2 and v3.3 use different rulers and must not be compared with each other. One run decides nothing: a profile is replaced only after 8 benches per arm run in turns. HLI v3.1 is not a share of being human: bad old bots read about 50 to 60 on it. See the **[HLI v3 hub](Docs/Research/HLI_v3/README.md)** · **[Every term, evaluated](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/HLI_v3/hli-v3-terms.html)** · [Method](Docs/Research/HLI_v3/HLI_V3_METHOD.md).
<!-- HLI3:END -->

**Newest (`2027-01-02`, V106): new maps, more guns and new reloads** (`B429` to `B434`, `B447` to `B453`), not released:
- **Four new maps** are in the menu: jungle, desert, Mars and a moon colony. Mars and the moon have their own gravity and air, and soldiers there wear pressure suits.
- **More guns.** Six more regular guns can be picked. Five special guns (laser, gatling, rail rifle, drum launcher, arc gun) lie in weapon cases on the maps; a lobby setting can also offer them in the loadout or switch them off.
- **Balance.** The MK18 is unchanged. The other regular guns each have their own rate of fire, range and recoil, with a time to kill that is meant to be similar. People have not yet tried these numbers enough to judge them.
- **Reloads and hands.** Every gun's reload was redrawn and takes the same time as before. Fingers now bend one by one.
- **Blood and knife.** Hits leave blood in the clothes, and healing leaves dried stains. Knife executions have motion, and torn wounds soak the clothes.
- Storms on Foundry and Deadsector are easier to see through, and the menu has new map pictures. Details and open points: [update of 01-02](Docs/Updates/2027-01-02.md).

**`2026-12-31`: dismemberment, knife executions and a first phone version** (`B441` to `B446`), not released:
- Blasts and heavy rifles can take limbs off a killed soldier, with much more blood. The wounds are torn and uneven, and the uniform on the body and on every piece turns dirty and soaked with blood. A knife strike from behind, or at an enemy who does not notice you, plays an execution of about two seconds: the man is grabbed, dragged off his heels, stabbed and thrown down. Both can be switched off. Details and open points: [update of 12-31](Docs/Updates/2026-12-31.md).

**`2026-12-30`: repairs on the war-torn look** (`B423`), built as V92, not released:
- After the owner saw the trailer, V93 followed the same day (`B427`): thin tracers, a slide without the odd leg, and a harder knife stab. V94 made the blood mist easier to see. V95 added used magazines that fall to the floor and a muzzle flash of burning gas (`B428`, `B435`, `B438`). V96 lets small objects break by what they are and gives each map one great explosion (`B436`, `B439`, `B440`). V97 adds the new map Manhattan (`B426`).
- Grenades close to the player throw up a full cloud of earth, mounds run out into the floor, the Saltworks hill ends in a cliff at the sea, and lamp beams are soft. The quick knife and the grenade throw move without jumps.
- The longest frame at the start of a match on Saltworks fell from 663 ms to about 270 ms. A frame in the Saltworks storm costs 16.6 ms, against 15.6 ms in V91. Details and open points: [update of 12-30](Docs/Updates/2026-12-30.md).

**`2026-12-29`: a war-torn look and harder animations** (`B420` to `B422`), built as V91, waiting for the owner's verdict, not released:
- **Look.** More contrast and colour than before, and HDR highlights that reach much higher. The maps carry marks, litter, war things, worn paint, ruined houses on the horizon and many more lamps, fires and lightning.
- **Explosions.** Fire and smoke now come from our own 3D simulation. Muzzle flashes, tracers and hits are larger.
- **Animations.** A first round of repairs: the knife, reloads, slides, stairs, what other players see in network matches, and two sources of stutter. Soldiers move as if under stress.
- Damage and bot code were not changed. Hit boxes follow the drawn body, so in a few actions they are in other places than before.
- V91 costs about 1.3 ms a frame more than V89 (median of 32 fixed views at 3440x1440, worst 1.8 ms) and takes about 1.1 to 1.4 GB more process memory. Details and open points: [update of 12-29](Docs/Updates/2026-12-29.md).

**In the source since `2026-12-26`, not in a release yet: a pass over everything that did not look or move like the real thing** (`B414`):
- **Places.** Rubble piles are built from broken concrete, brick and slabs instead of boxes and boulders. Walls end in broken tops, the maps have land and gutted buildings around them, and trees bend in the wind.
- **Light and weather.** Grey weather has a photographed overcast sky. In a storm at Foundry and the Test Range one side of a thing is lit and the other is not, lamps and fires light the ground around them, and a match ends in warm evening light.
- **Guns and soldiers.** Metal and polymer have grain, edges are worn, and the holographic sight carries screws, keys and markings. Uniforms show their weave and do not glow in the dark. Wounds show where the round went in.
- **Effects.** A grenade throws up dirt, dust and soot. Bullet holes have their true size, and tracers are short.
- **Motion.** Soldiers carry the rifle low when nothing is near, react to hits, and collapse when they die. The player's view moves with each step.
- **After that, the rest of the board** (`B417`):
  - Broken wall tops are broken bricks and stones, big hits in concrete show a real hole with cut steel bars, and burning drums are open with black coals inside.
  - The rifle is back in view right after a knife stab. The body leans and lifts its knees over an edge, and hanging cloth gets dark and heavy in the rain.
  - Scopes have dark violet and blue glass at the hip. The killcam shows the killer's barrel glowing.
  - In network matches the server no longer refuses a grenade or knife press in the frame in which a hard landing ends.
  - Ray tracing costs less (`B415`): still things near each other count as one.
- Hit boxes, damage, weapon timing and what the bots see are the same as before.

**Newest (`2026-12-26`, public release Alpha 1.11):**
- **Graphics memory no longer grows with every match** (`B413`). With DLSS on, each match left about 40 MB behind on the card. The next match now takes over what the last one used, and 22 matches in a row stay level at about 3.4 GB on Foundry.
- **A quicker killcam** (`B411`). It used to begin with a stop of 60 to 180 ms. It starts in 6 to 8 ms now.
- **Clear sight glass.** The holographic sights showed a white patch of sky at the hip. The glass is clear now.
- Alpha 1.11 and Alpha 1.10 can play in the same network match.

**Alpha 1.10 (`2026-12-25`):**
- **Longer MK18 barrel.** The barrel is 14.5 cm longer, and the flash hider and suppressor moved forward with it. It glows orange and red after held fire, and it stays red to the muzzle, because at the hip only the front of the barrel shows.
- **A more open MK18** (`B397`). The hand guard has long slots, so the hot barrel shows inside it, and the suppressor carries its brake at the front in the same worn steel.
- **Wear from rough use** (`B398`). In the developer's words, "it should be due to rough use, not cheapness." The flaking paint is gone from all six guns. Hands, slings and knocks have rubbed the edges to dull metal unevenly, with dents, scratches and dirt in the corners.
- **Fires feel the rain** (`B399`). Flames get lower and tear, steam rises, embers dim, and most small fires go out. They come back as it dries.
- **Smoke, dust and ground fog react to bullets and blasts.** A round tears a ragged tunnel more than a metre wide that closes from the rim inward in under 3 s. A blast clears a space in clouds and ground fog. The killcam shows the same holes. Bots see through dust as they did before.
- **Smoother flames, and smoke that wanders.** The flames now move between the pictures of their film, so they change in every frame at 60 fps. Each smoke column drifts with a wind that turns slowly, up to 47 degrees to each side, so smoke no longer leans one way everywhere.
- **A quick knife on F** (`B401`). In the developer's words, "F to melee. Add it." The gun goes down, one stab, and the gun comes back, also out of a sprint and during a reload.
- **Movement that flows** (`B402`, `B404`). Legs and hips follow every direction, a stop ends in a step, feet stand on the treads of stairs, and running into a wall or a soldier knocks the body.
- **Steps onto edges.** A kerb, a crate or the foot of a concrete block used to lift a soldier by up to 42 cm in one frame. Now the hips follow within 0.3 s and the foot behind stays on the lower ground. A soldier who runs into another one no longer climbs onto that soldier's back.
- **A smoother slide** (`B405`). The view goes down and up on one curve, the gun stays in front, and the hop at the start is gone.
- **The gun at a wall, and the eye** (`B403`, `B409`). Near a wall the gun is carried across the chest, muzzle up and in view. A soldier who leans on a wall cannot fire. The view no longer goes into a wall.
- **Landings and a roll** (`B406`). A pose in the air, landings by the height of the fall, and a roll from 1.8 m when you press crouch just before landing. ROLL VIEW and AUTO ROLL are in the settings.
- **Sight rails with real grooves** (`B407`). The flat blocks under the sights of the AK-74N, FAL, SVD and MK18 are now rails with slots, clamps and bolts.
- **Water and blood that move** (`B408`). Drops run along the gun, hang on its edges and fall off.
- **Destruction in network matches** (`B329`). Walls, props, lamps and the big event break in the same places on every PC. The server decides what breaks, and a player who joins later gets the map as it is. In tests with two and three copies on one PC, all copies had the same map at every check (every 5 s). Metal rails do not bend in network matches.
- **Grenades in network matches** (`B392`). In a test, 19 of 79 grenades went off more than 2 m apart on two PCs, up to 29 m. Now the server says where a grenade is and where it goes off: 64 of 64 were in the same place.
- **Roofs and the wall over a door come down** (`B329`). A piece of wall over a door or a window falls when the wall at one end is gone. Ten large roofs are cut into panels: when about four metres of wall under one are gone, it sags, lets go and breaks on the floor. The plank roofs of the shelters fall with their walls. People and bots under them get hurt. Both PCs of a network match need this version.
- **Shaders are built before play** (`B319`). The loading bar now builds about 780 recorded shader states, so the first grenade or the first rain does not make the driver stop for one.
- **Wrecks and a skyline** (`B335`). Wrecked cars, a bus, a tram and a truck stand outside the play areas, with chimneys and silos farther away. Broken towers stand behind Deadsector.
- **No more ghosts in the sky.** With DLSS on, a faint copy of every soldier stood in the sky, 1.5 times as large. It came with the picture look of `2026-12-19` and shows only on screens without HDR.
- **A better sky.** Thick clouds have edges and dark undersides. Before, they were soft yellow blobs, because a sunlit field in the sky photograph lit them from below and their fine noise was switched off. The thin high clouds have a new map without the vertical cut that stood in one direction of the compass.
- **Smaller repairs.** Spray-paint tags from an asset pack lay flat on the street as violet stains, 39 of them on four maps; they are on walls only now. A round rail stays round when it is hit. The word "Silo", a label from an asset pack, no longer stands on three maps.

**Earlier (`2026-12-23`, public release Alpha 1.9):**
- **Bots that move like the player** (`B389`). TOKEY FIT moves the mouse and presses the keys in short recorded pieces of the player's own play. Its human-likeness score went from 82.4 to 89.3. The pieces come with the game (3 MB of view movements and key presses, no names). They are not in this repository, so a build from source has the older bot.

**Earlier (`2026-12-23`, public release Alpha 1.8):**
- **Buildings and props with real detail** (`B381`). In the developer's words, "All the 3d models in the build, needs much more 3d detail." Walls, roofs, doors, windows, containers, sheds, racks and rails now carry modelled parts: frames, bolts, hinges, pipes, gutters, boards and wires, plus 25 free models from Poly Haven. The parts hang on the wall behind them, so a part falls when its piece of wall is shot away, and a hole in boards is a hole you can see through.
- **Levels of detail** (`B382`). Every new part has simpler versions for longer distances and disappears when it is too small to see. In a test on the developer's PC, the detail cost less than 0.1 ms per frame.
- **Dust that is simulated** (`B383`), "Fill it with heavy and realistic dust/smoke simulation." The dust of explosions and falling walls flows around walls, through doors and through fresh holes, then settles. It costs about 0.3 ms per frame. Bullet hits stay thin so that aiming stays clear.
- **A burning crater on every map** (`B384`). Each map has a missile crater with rubble, small fires and smoke. Fire now does little damage and shows it with its own effect.
- **Ray traced light no longer goes black.** Ray tracing in Unity read the compressed directions of the new meshes as zero, which left black patches in the picture. The meshes now store them in a format it reads.
- **A trailer camera** films logged matches again from any side, in HDR and with sound (`-lr2Trailer`, research edition only).

**Earlier (`2026-12-22` to `12-23`, first public in Alpha 1.8):**
- **A storm that brings a structure down on every map** (12-23, `B376`). In the developer's words, "Have levolution events in all the maps." At 50 to 60 % of a match, lightning strikes a tall structure and it falls. Cables tear, fires start, water runs out of a broken tower, and dust rolls through the streets. Whoever stands under it dies, and flying pieces do damage. What fell stays there as new cover.
- **Brick walls break brick by brick** (`B377`), "Break it like real bricks too". The rim of a hole follows the joints. Single bricks, halves and clumps fly out on both sides and stay as low heaps. Metal rails dent, bend and break where they are hit (`B378`).
- **Finer hits and tracers** (`B387`). The pieces and the dust of a hit are about half as large and clear in about a second, and the streak of a bullet is thinner, "so aiming feels sharp".
- **Adaptive matches that stay close** (`B385`). Adaptive bots now follow the score instead of single fights. They aim to keep your share of it between about 42 and 54 %, up and down through the match: fewer of them hunt you while you are behind, and they push while you lead. Damage and health never change. Recruit and Regular are easier in matches without an adaptive bot. Experiments, Turing tests and network matches keep the old bots.
- **G-Sync** (`B388`). A switch on the display page lets the display follow the game: no frame limit, no V-sync, and no tearing below the refresh rate. Frame generation and frame warp are off while it is on. A fault that could hold the game at 44 frames a second on such a display is repaired.
- **Interface and chat** (`B374`, `B375`, `B379`, `B380`). The Turing test has new buttons and a clearer page, the map shows grenades and ammunition, and the bots talk in the chat like a competitive lobby, with the worst words masked. CHAT TONE in the settings can make them clean or silent.
- **A new way to move** (`B354`). In the developer's words, "Can you make ours an complex animation system with multiple different really well blended flowy animation". The legs of every soldier now come from 42.6 minutes of motion capture (the 100STYLE dataset, credit below). Several times a second the game looks for the moment in that recording that fits the feet and the way ahead best, and blends to it. A foot that stands stays where it is: while down it moved at 1.4 to 13 m/s before and at 0.02 to 0.8 m/s now, by direction. Stops and turns on the spot are real steps. The gun has weight: it lags on a start, swings past on a stop and dips on a landing. In a sprint you see your own gun, carried across the chest. Aim time, the time from sprint to fire, recoil and where the rounds go did not change (checked in 1,654 frames of the same scripted run with and without it). It costs about 0.2 ms a frame with 12 soldiers ([details](Docs/AI_Collaboration/specs/B354.md)).
- **Walls break along what they are made of** (`B352`). "Add more dust particles while breaking make the breakage more jaggy realistic." A hole now takes half bricks, parts of blocks, plates of concrete or long splinters of boards instead of small squares. The smooth face ends before the hole, the inside is rough, and falling pieces fit the gap that they left. Dust comes out along the break and rolls out where pieces land, in the colour of the wall ([details](Docs/AI_Collaboration/specs/B352.md)).
- **Low haze that shows in the light** (`B353`). Thin dust or steam lies knee-high on parts of each map, most of all under lamps, near fires and under leaking pipes. Soldiers push a lane through it, and shots and blasts drive it away for a few seconds. Bots do not see it ([details](Docs/AI_Collaboration/specs/B353.md)).
- **Rain runs off the map** (`B306`). Drops gather at the edges of roofs, walls and containers, fall and leave a ring where they land. Thin rivulets run down the walls below. It starts with the rain, stops about a minute after it, and costs a few tenths of a millisecond in a full storm.
- **Hands, sacks and menus** (`B60e`, `B220`, `B224`). The index finger lies along the gun until a shot is near and moves to the trigger for it. Salt runs out of a sack through a bullet hole. Quit, Main Menu and Restart ask before a match is lost, and every menu can be used with the keyboard or a gamepad from the first press.
- **Match log schema 7.** The log now also holds every mouse report and key press of the player, and matches that were left early are kept. In a multiplayer match, every PC writes a log of its own into `Data/Logs/Multiplayer`. See the [logging guide](Docs/LOGGING_AND_TELEMETRY.md).
- **Fixes in multiplayer, replays and the Turing test.** The findings of two code reviews are fixed. A two-PC test now goes on after a player loses the connection or restarts the game. In 1,000 random tests with crashes, 786 went wrong before and none now (`Tools/nettest_session`).

The leg motion uses "The 100STYLE Dataset - Ian Mason", licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/), changed for this game. All credits are in [`THIRD_PARTY_ASSETS.md`](THIRD_PARTY_ASSETS.md).

**Earlier (`2026-12-21`, public release Alpha 1.6):**
- **Telemetry schema v6 and HLI data readiness.** Match logs now capture `91` tick columns (split pattern recoil, view kick, and flinch deltas, body/sight offsets, eased ADS, spread, FOV, magazine cap, suppressor, fire mode, reload kind, grenades left, overlay mask) and `30` recoil columns with RPM-bounded post-shot windowing so shot `1` and burst-end shots record cleanly without automatic recovery bleed. Voluntary flicks use raw look velocity, aim error uses the drawn sight ray, pause guards stop duplicate timestamps, `Meta_*.json` adds build/Unity/graphics/gunplay metadata, and `PoseRecorder` filters transient FX droplets to prevent hierarchy churn. Existing schema 2 to 5 logs remain fully compatible with `Tools/validate_telemetry_schema.py` (with `--check-poses`) and `Tools/hli3/features.py`.
- **Turing Test, Replay Studio, Side-by-Side, and two-PC study fixes.** Fixed SVD ACOG optic mapping, Hor+ FOV parity in `PoseReplayDriver`, per-lens PiP scope `RenderTexture` isolation, right-pane `LR2NeuralLook` mask alignment, `LR2LensRain` swap-remove indexing, multi-window `LR2CollimatedMark` / `LR2SightMarks`, mid-clip optic changes and grenade refill in replay, keybind/UI lifecycle guards, and per-recipient wire scrubbing of round order and `pilot` flags for blind two-PC playtesters (plus a proctor bot archetype selector and disconnect soft-lock guard). Replaced stale `TOKEYFIT_v3i27` with fresh `12-21` `TOKEYFIT_1221_v6` recordings (`LR2_Saltworks` and `LR2_Deadsector`, schema v6 with full `Pose_*.lr2p` logs).

**Earlier (`2026-12-21`, public release Alpha 1.5):**
- **Torn-cable shorts and ground-resting hit pieces** (`B351`, `B350` fix). The crack is about a third as loud and fades out by 18 m. A short throws a shower of larger sparks that fall off the bare end, and glowing molten drops land on the floor and cool before they go out. Pieces knocked out of a surface by bullets bounce and rest on the ground instead of sinking through it.
- **Faster building wall collapses** (`B329`). Building wall collapses pre-warm crumble audio and rebar assets at scene load, use fast runtime `MeshCollider` cooking and analytical tangents, reuse mesh buffers, and spread falling pieces across frames (4 ms budget, at most 3 pieces per frame, rebar stubs on their own frame). On Deadsector standalone, frame 0 dropped from 25 ms to 5.1 ms (rebuild 0.4 ms, later batches 1.0 to 1.2 ms); on Saltworks standalone, frame 0 dropped from 57 ms to 18.5 ms including a one-off grouping pause (spawn 3.5 ms, rebuild 0.6 ms, later batches 1.5 to 3.3 ms).
- **Full-map QA fixes** (`B331` stage 4). `Minimap.FullMap` and Saltworks QA checks pass with 0 failures and 0 runtime errors.

**Earlier (`2026-12-20`, public release Alpha 1.4):**
- **Tracers and hits as the big shooters show them** (`B350`). In the developer's words, "How can the tracers be more like bf6? And be more realistic? Also more hit particles". Pictures before the change showed thin red dashes that broke apart and nearly vanished in a storm, and hits whose dust was a few centimetres across, invisible at 22 m. Every bullet of everyone is a tracer (the developer: "All bullets should be tracers"). A round in flight is now one solid streak with a white-hot head, a third wider, and it glows up to 2.2 times brighter when the light around the player is low. It leaves a faint smoke line that spreads and drifts with the wind for a second or so. Every hit throws lit dust puffs in the colour of the surface that swell past a metre and hang for 2 to 3 s, dirt throws a column of earth, pieces and sparks bounce on the ground, steel throws more sparks, and stone and steel flash where the round strikes. Far hits are drawn larger (1.6 times at 22 m, 2.4 times at 40 m) so a miss still shows where it went. A body hit is a dark mist lit by the sun instead of bright red paint.
- **Rain and blood the player sees on the gun and sleeves** (`B269`, `B306`). In the developer's words, "the blood and water droplet on top of the gun should be more on the visible surface ... make sure its seen by the player". In the hip view the sight hides the rail ahead of it, and the receiver top behind it is 7 to 20 cm from the eye. The game lists every part of the gun's top and of the arms that the eye really sees, and puts drops only there. Blood starts wet red and dries brown in about 25 s. Rain beads take the colour of the metal under them, so they read as water and not as black dots. Sprinting, stopping and firing push them along the gun, and they leave small beads behind. Wet patches on the sleeves keep the cloth's own camo colour, only darker.
- **Weather and light** (`B343`-`B346`, `B348`, `B349`). Storms go very dark, so lamps, fires and muzzle flashes stand out; clear weather has a bright golden sun; Proving Grounds has weather. Lamps are sodium and amber and throw their fixture's light pattern (cage bars, wall-lamp hoods, tube bands), flickering lamps go fully out, open wires drop sparks, and glow sticks and dropped torches light the dark corners. Ray tracing is off by default and film grain is gone.
- **Torn cables that short** (`B351`, released with Alpha 1.5). In the developer's words, "The wire spark sfx too loud and visual effects are too less . Make sparks fall off." The crack is about a third as loud and fades out by 18 m. A short now throws a shower of larger sparks that fall off the bare end, and glowing molten drops land on the floor and cool before they go out. The pieces a bullet knocks out of a surface now land and lie on the ground; in Alpha 1.4 most of them sank through it (`B350` fix).
- **War-torn wooden cover** (`B347`): permanent bullet-hole clusters, bites out of the edges, knocked-out boards, bursts and soot. **Cloth in the wind** on Foundry and Deadsector (`B326`): torn canvas off the shelter roofs and tarps lashed to fences. **No team-colour marks on soldiers** (`B334`): teams are told apart by uniform and HUD markers. **Full map on M** (`B331`).

**Earlier (`2026-12-19`):**
- **A public edition and a launcher that keeps it up to date** (`B338`, `B340`). The public edition leaves out the research parts and the LLM bots and keeps the match logs. `LR2Launcher.exe` installs it from this repository's releases, checks every file by SHA-256, resumes broken downloads, downloads only the changed parts on an update, and updates itself. See [Download and play](#download-and-play).
- **Map edges that are not boxes** (`B335`, `B341`). In the developer's words, "all the map bounds are square and boxy. Redesign all maps to have organic actual area". Each map's play area is now an uneven outline with bulges and bays (measured so nothing is cut off and every spawn keeps its distance from the edge), lined with ruined walls, rubble banks, container wrecks, Jersey barriers and fences. The maps grew by 18 to 27 percent.
- **Breakable cover everywhere** (`B339`). In the developer's words, "Test range feels too empty, add stuff. Make sure there are stuffs to get under cover in each map, destroyable ofc". 197 new breakable pieces over the four maps (booths, wooden screens, crate stacks, skips, Jersey barriers and roofed shelters). On every map less than 1 percent of the ground is more than 5 m from cover, and 1 to 6 percent is more than 5 m from breakable cover.

**Earlier (`2026-12-18`):**
- **Multiplayer, with every latency compensation technique as a switch** (`B320`). The MULTIPLAYER tile hosts or joins a lobby of up to 12 players (direct address or the local network list; HOST A FAIR GAME runs the server as a second program so the host has no head start). Our own netcode on LiteNetLib: self-prediction with correction, interpolation and extrapolation of other players, time warp with its conditions (cap, share, ping window, cover veto, knife strikes), local lag, incoming and outgoing delay, adaptive time delay, latency exposure and concealment, bullet magnetism, sticky aim and attribute scaling; 89 settings on the NETWORK SETTINGS page, seven profiles, changeable during a match (F8). Each player can get a network condition (delay, jitter, loss, bursts, reordering, spikes) on the host. Bots run on the server or as separate client programs. The Turing test runs between two PCs (playtester and proctor; in a bot round a bot plays the proctor's soldier) and writes one row per answer. Scripted runs on one PC passed (agreement of client and server on 90 to 100 % of rewound bullets, prediction error 0.1 to 2 cm); two real PCs are not tested yet. Spec: [`specs/B320.md`](Docs/AI_Collaboration/specs/B320.md); the explained page has a new Multiplayer zone.
- **Order wheel on V** (`B322`). Hold `V`, point and let go: RUSH, FLANK LEFT / RIGHT, COVER ME, FOLLOW ME or HOLD for the bots of the team; people on the team see the call. Works in a network match through the server. Changing the sight moved from `V` to `N`.
- **Killcam sights as in the live view** (`B321`). The killcam's copies of the guns keep the sight glass, which follows the killer's recorded aim: a faint mirror at the hip, a clear window when aimed (the glare stayed before). A magnified scope shows its picture, and parts that cast no shadow live cast none in the replay. Checked on network clients too. The SVD's support hand holds the handguard 90 mm further forward, so its thumb no longer stands in the iron sight's ring.
- **A boot screen with a real progress bar and shaders built before play** (`B319`). The window used to show nothing of the game until the whole menu had loaded. A tiny first scene now shows the loading curtain at once and loads the menu behind it. The game had no shader warm-up at all; it can now build recorded pipeline states behind the bar (Unity records them only in development builds, so the recording run is still to do).
- **Real land at the horizon, from photographs** (`B323`). In the developer's words, "The bg looks like a joke. This has to look real damn. This looks like a cartoon." The landscape of `B317` was drawn from flat-coloured shapes and flat shapes with smooth outlines read as a cartoon. The skies of the four maps were already photographs (Poly Haven, CC0) with the ground painted out; the sky now uses the full 8k version of the same photo, so the real fields, tree lines, hills and town of the photo show above and between the walls. Same sky and sun (measured: within 1.6 degrees and 0.3 percent), so the light is unchanged. The drawn landscape is off again. The 8k files are not in git: `Tools/hdri/fetch_land.py` downloads them.
- **Breaches in the outer walls, holes from repeated shots** (`B324`). In the developer's words, "Break some of the walls a bit more ( maybe holes and stuff) but dont make it jumpable. So the bg is seen more." Every outer wall of 8 m or more has 2 to 4 breaches. None starts lower than 1.05 m above the floor, and each is cut only where the invisible player wall covers the whole hole, so the land behind is seen and no soldier gets out. Masonry breaks along its blocks, with rusted steel bars bowed through the hole. A spot hit again and again within 15 cm also opens: 18 hits on a 30 cm concrete wall, a hole of 12 cm that widens to at most 40 cm, at least 0.65 m from the next hole. Shot holes are off in network matches. Scripted runs have neither unless `-lr2Breach` is given, and `-lr2NoBreach` turns both off.
- **A railing before the water in Saltworks** (`B325`). In the developer's words, "Put railings before the water in saltworks". A galvanised pipe railing runs along the quay behind the curb: hand rail at 1.10 m, knee rail at 0.55 m, posts at most 1.5 m apart, as EN ISO 14122-3 asks for industrial guard rails. Bullets strike it as metal. `-lr2NoRailing` removes it.
- **The tactical reload ends smoothly** (`B217`). In the developer's words, "there are animation jank, specaillt tactical reload, is it possible to blend it without ruining kinamation?" Per-frame curves of the gun against the camera showed the cause: Kinemation fades a stopped clip by the clip's own clock while the clip plays on, so at the cut the gun turned on toward the bolt at up to about 500 degrees per second and stopped dead. The clip is now held at the cut and its time stepped so that Kinemation's own fade follows a smoothstep over 0.24 s, the same time and shape as the fade of gun and hands; the gun's animator and bolt hold still until then and the camera's reload motion settles with them. Peak speed after the cut fell from 464 to 297 degrees per second on the AK-74N and from 493 to 261 on the MK18 while walking. Kinemation's code is unchanged.
- **Bots spot a player who stays still** (`B320`). A bot's detection meter fills over several looks, as designed, but a record that only sight had filled was deleted in the tick it was made, so the standard and dumb bots reacted to a player mostly after a shot or a hit, and the human-like bots only within 24 degrees of their view. In a network test 1 server bot never fired at 2 idle people in 90 s; with the fix it killed them 6 times. In network matches a bot that has met no one for 20 s now also searches the spawn areas of the other side. Scripted single-player runs keep the old rule, so the bench maps give the same results.
- **Grenades break props** (`B220`). Crates, barrels, sandbags and lamps took no damage from a frag grenade. They now break within about 7.7 m in the open, a wall between them shields them, and a red barrel that breaks can set off another one close to it.
- **Worn uniforms and face masks** (`B219`). In the developer's words, "the player mask, and the body, texture etc, needs to have a wartorn vibe, add dirt and stuff." The builder draws the soldier's body mesh into its own texture once, so every texel knows its height above the boot sole, which way it faces and how far it sits from the knees, elbows and wrists. Mud splash falls off over about 0.13 m above the sole, fine dust reaches higher and settles on the faces that look up, the knees, elbows and seat are rubbed lighter where the body bears weight, the folds hold grime, and a few groups of dried blood drops sit on a thigh, a forearm and the chest, stretched by the angle at which they landed and run down under gravity. A mask map makes the dust matte and the blood a little glossy. The skull masks have chipped paint on the brow and cheekbones and dirt around the mouth. The team colours stay readable: the patches take less wear and every layer has a ceiling.
- **A grenade leaves a pit, soot and flying pieces** (`B327`, with `B220`). In the developer's words, "The grenade should throw up some debris and put a suitable hole in the ground". Under the blast a decal with a normal map draws a shallow pit (broken concrete, about 0.5 m across, on hard floors; turned earth, about 0.9 m, in soil), soot with the streaks of the burst and the pocks of its fragments lies over it, smaller soot marks go on the walls it reached, and 8 to 11 pieces of the floor fly up and fall back. A fuel drum leaves a wider charred patch. Drawn only: cover, paths and the NavMesh do not change. Live play only. Spec [`B327`](Docs/AI_Collaboration/specs/B327.md).
- **Glass breaks with a sound** (`B328`). In the developer's words, "Glass breaking sound needs to be added in saltworks and proving ground". A breaking pane played only its bullet impact at 0.6 of its volume, and the 33 ms gate for impact sounds often took even that. Now a recorded glass impact gives the crack and a tail made in code gives about 55 ringing shards over 1.2 s; a big pane is louder and lower. Live play only. Spec [`B328`](Docs/AI_Collaboration/specs/B328.md).
- **Grenade killcam** (`B332`). A kill by a frag replays from just before the throw; then the camera follows the grenade through its real flight, slows down for the last half second, shows the blast again and turns to the victim, like the headshot bullet cam. Spec [`B332`](Docs/AI_Collaboration/specs/B332.md).
- **Building walls get holes, then come down** (`B329`, stage 1). In the developer's words, "Like firstly it will create holes, then start collapsing. Just like real life". On the walls of buildings (not the outer walls) a shot hole keeps growing with every hit at its edge and holes join. A cell of wall stands if the wall under it reaches the ground; what hangs over a hole holds while it is within 0.9 m of standing wall (0.8 m in wood, 1.2 m in sheet metal), and then the part over the hole falls as one piece with the hole's own ragged outline, tips, and breaks into rubble with dust and a crumbling sound. Grenades and burning drums open holes too. About two magazines at one place bring down the wall over the hole. Since 12-18 the wall breaks along irregular chunks (blocks laid like a bond, boards in wood, sheets in metal): what falls leaves in several pieces that break into their chunks where they land, the edge that stays is ragged with teeth and bent rebar, and a chunk at the edge of a hole breaks off where it is shot (about 10 rounds in concrete). Single player for now; network, floors and roofs come next. Spec [`B329`](Docs/AI_Collaboration/specs/B329.md).
- **Rain splashes on the ground** (`B306`). In the developer's words, "The rain droplets need to react like this with the ground", with a photo of heavy rain on paving. About one splash per 2,500 screen pixels at every distance: small jets with a bead on top, crowns with spikes and beads, and thrown droplets, drawn from lines and dots in a shader (nothing blurry), only where rain reaches the ground (not under roofs, not on steep faces). Open ground in heavy rain is darker and glossier, and glass no longer darkens in the rain. Live play only. Spec [`B306`](Docs/AI_Collaboration/specs/B306.md).
- **Red dot follow-up rounds land on the dot** (`B314`). Rounds after the first left along the line of the frame of the shot, while the recoil had already moved the drawn mark; on the SVD they landed 9 to 22 cm low at 55 m. Now the round leaves along the sight as the player last saw it; every round of both guns lands within about 4 cm at 54.7 m. Spec [`B314`](Docs/AI_Collaboration/specs/B314.md).
- **Things break the way their material does** (`B220`). Crates split into planks and splinters, panes into shards, lockers and drums into bent sheet; a burst drum leaves its torn hull, and a shot one dents and tips over. Spec [`B220`](Docs/AI_Collaboration/specs/B220.md).
- **Cloth moves in the wind** (`B326`). In the developer's words, "I need cloth wind simulation." Two flags and canvas side sheets on the Test Range shelters, and tarps on the quay railing and a flag on Saltworks, are Unity cloth: pinned at the hoist or the top edge, pushed by the weather's wind with slow turns and gusts, so a calm day stirs them and a storm makes them snap. A piece more than 60 m away sleeps. Live play only. Spec [`B326`](Docs/AI_Collaboration/specs/B326.md).
- **Smaller fixes:** stairs in Saltworks flickered because filler blocks shared planes with the steps (`B315`); the hit shake did not play in live play (`B318`); gunfire of the menu's soldiers was heard while a map loaded; the grenade blast is bigger again (`B302`).
- **A hit shakes the screen, it does not throw the aim** (`B318`). In the developer's words, "the flinching messes with the aim". The aim punch of a hit was added to the look and never came back, so every hit left the aim 1 to 3 degrees off. For the player it is now a tenth of that, the push on the body and gun a third, and the camera shakes a third more with more roll (the camera turns, the gun does not, so the round still goes to the sight). Bots and test runs keep their measured flinch.
- **Red dot raised on the SVD and MK18** (`B314`). Pictures showed the thumb filling half of the SVD's red-dot window and a quarter of the MK18's; the sight now stands on a riser, 16 and 12 mm. A new scripted check fires one aimed round per sight at a wall 58 m away: every round landed within 2 cm of the mark on the SVD, MK18 and AK-12, also with bullet drop.
- **Stairs** (`B315`). Under the Foundry's trench ramps the eye saw the sky under the map. Low flights now have a solid body under the steps, high ones stringers and railed ones posts every 1.1 m with a top and a middle rail (the old rails were two bars in the air).
- **The SVD sounds like a rifle of the family, the pistol has a body** (`B316`). The SVD's shots are now the FAL's, lower and heavier, with a short slap-back; the pistol's own shots got more low end and body. Suppressed ones sit with the other suppressed guns.
- **A landscape around the maps** (`B317`). In the developer's words, "add some landssape too all the maps ... so that the maps feel more real... like a place". After research on what suits each map: the sea, a headland with a lighthouse and a port town at Saltworks; a power line to two cooling towers, a town and hills at the Foundry; more of the broken city at Deadsector; a forest edge and mountains around the Test Range. Tall things far away, because the maps' haze hides anything low beyond a few hundred metres.
- **Sight glass that can be seen through** (`B297`). According to the developer, the glass of the EOTech and the red dot washed the view out, worst in sunlight. The pane is lit glass, and at a smoothness of 0.95 it turned the sun into a glare; the "aimed" state also came from a camera distance that was never reached at the hip. Now the gun's own aiming blend drives it: at the hip the glass shows a blue, coated reflection; 40 % of the way into the sight the reflection is switched off; aimed, only a clear warm filter is left, which takes light away and adds no veil.
- **The SVD's own sound, from public-domain recordings** (`B309`). Its shot was clipped flat (2.6 dB from average to peak in the first 50 ms) and its suppressed shot was the FAL's. New open, first and suppressed shots are made from four CC0 Freesound recordings (sniper rifles, a suppressed sniper rifle, a suppressed Tac-50), with slap-back echoes off the buildings and a look-ahead limiter in place of clipping (`Tools/audio_svd_web.py`). **The grenade** keeps the sound the developer liked and gets a recorded blast under it, 3 s long, with a louder echo (`Tools/audio_grenade_blend.py`).
- **A bigger grenade blast** (`B302`, hud31). The fire and the flash are 1.7 times as large and brighter, on copies of the fire materials with a higher intensity, with a slower fireball core the eye can catch. The smoke is 1.35 times as large, and the light of the blast is twice as bright and reaches 65 m. Fuel drums keep their look.
- **Less sideways recoil** (`B308`): the sideways drift of the AKs and the MK18 is now 0.42 of the climb (it had reached 0.53 after the climb was lowered). **A little depth of field while aiming** (`B310`): the sight housing and the gun go soft, the target and the mark stay sharp.
- **Headshot and kill sounds as loud as the shots** (`B313`). The clips were as hot as a shot, but one voice stops at volume 1 while a shot is several voices; a confirm above 1 now plays a second, aligned copy, and the layers of a headshot and a kill are 1.8 times as loud.
- **Two bugs** (`B311`, `B312`): the laser lagged a frame in the killcam (it was drawn before the killcam posed the gun); and a grenade lying near another blast was launched at about 1300 m/s, because the blast gave every body the same impulse whatever its mass. Light bodies now get at most 18 m/s.
- **FAL and AK-74N recoil no longer runs away** (`B308`). Held on automatic, both guns climbed and swung further with every round until the gun "broke" in the hands. Kinemation's automatic recoil carries the gun's rest point from round to round by the value its curve has one round later. The curves of the pack are back at zero after 0.100 s, which is the gap between rounds at 600 a minute; the FAL (500) and the AK-74N (550) read a value below zero, so the rest point moved away from the target a little more each round. Each gun's curves are now timed to its own rate of fire. Logged in real time over a magazine: the barrel was up to 75 degrees (FAL) and 32 degrees (AK-74N) off the view before the fix, about 2 degrees after, like the AK-12. The automated picture runs never showed it, because they are too slow for Kinemation to take its automatic path; a new real-time check (`-lr2PairLive`) does. Every gun also kicks 4 to 8 % less, the MK18 least.
- **Two bugs the developer found by playing and what caused them** (`B300`, `B307`). The death blackout was gone, and the tracers of the own gun were missing at close range. Both showed only in the live game, never in the automated picture runs. The blackout: the cloud animation read `Volume.profile` of every volume, which makes a copy in Unity, so the death view wrote to a profile that nobody drew. The tracers: the new reflecting glass of the sights wrote depth (HDRP does that for a transparent material that receives screen space reflections), and everything drawn behind the window was dropped. A line in the player's log at every death, added for this search, showed the first cause; the developer's own description ("visible when shot at the sky ... but not visible in short dis specially while ads") showed the second.
- **Tracers that can be seen from behind the sight** (`B307`). A close shot of the player now takes 70 to 85 ms to the target instead of one frame, lights sooner after the muzzle and is drawn half as wide again. Where and when the bullet hits is unchanged.
- **Sights with glass** (`B294`, `B297`). The ACOG lens mirrors the place while the gun is at the hip, ray traced. The panes of the EOTech and the red dot stay see-through and add a faint reflection.
- **Suppressor as an add-on** (`B298`), for every gun, with its own sound: still loud, only different. Guns without one are far louder than before (`B302`).
- **Storm sound** (`B302`, `B305`): thunder as loud as a grenade and a long roar after a close strike. The strike itself is now a crack cut from recorded close thunder (snap, tearing, body, the same an octave lower) instead of an electrical sizzle, which the developer said "sounds like electrical issue not thunder". **Grenade**: the earlier recorded blast, 4 dB louder, with an 8 s echo made from the same recording.
- **Maps that feel alive** (`B304`): 14 more lamps per map, many of them broken (stutter, buzz, dying) and cables that short out with flashes and sparks. The test range has a thunderstorm of its own and three shelters (`B306`).
- **Dying** (`B303`): the picture turns black and white when the body has hit the ground, and the blur comes with it.
- **Lightning that hits the ground** (`B289`). During the storm a bolt comes down every 7 to 18 s, often within 50 m. It is drawn as a web: forks low on the channel and arms that spread across the cloud deck in the direction of the bolt. Where it lands there is a blinding flash, sparks and thrown grit. The thunder arrives at the speed of sound, sounds quieter and duller with distance and comes back off up to three walls.
- **A voice when the player dies** (`B288`). Every death has a groan in one of six tone versions, at a pitch of its own each time. The sound files belong to the play build only and are not in this repository.
- **Research plans** written for the developer: a more realistic picture and livelier gunplay at almost no frame cost (`B290`) and hit, headshot and kill sounds that give more of a rush (`B293`).
- **Rain** (`B306`): thinner, fainter streaks that light up with every flash and a map that stays wet for minutes after the rain. Drops on the lens like on a windshield (on since `12-19`), water that runs off edges and down walls, wet guns and sleeves and standing water in the maps' puddle spots followed later (`B306`, `B414`).
- **Killcam from every frame** (`B274`). The killer's view and gun are recorded every frame (144 a second in the test; the old recorder kept 77).
- **Flinch from where the hit lands** (`B275`): a shoulder hit turns the view about 3 degrees toward that side, a head hit lifts it about 5 degrees. **Slight bullet drop** (`B273`), measured per gun.
- **A reactive HUD** (`B271`): the ammo count no longer counts up after a reload, shows the reload in its numbers and answers each shot. **Lens streak** (`B278`) after keijiro's Kino, on small lights only.
- **What the AI did today:** Claude did all of it (Gemini is off). The developer sent 106 messages on 12-18 (85 since 03:00); they became 24 new board items (`B297` to `B320`) on top of `B288` to `B296` from the night. Sixteen player builds (hud20 to hud35) were made since 03:00 and went into the play folder, except hud28 (replaced by hud29 before the game closed), each after a compile check and, where a picture or a log can show it, a scripted run. Small read-only review runs by Sonnet agents checked the changes; one confirmed a wrong roof slope, which was fixed. Models: `claude-fable-5-2` (01:22 to 03:25 and 04:45 to 05:28), `claude-opus-5-5` (03:25 to 04:45 and 05:28 to 07:21), `claude-fable-5-2` again from 07:21 for the multiplayer work, `claude-sonnet-5-5` for the read-only reviews. Every developer message is in [`PROMPTS.md`](Docs/AI_Collaboration/PROMPTS.md), every item in the board and in [`tasks.csv`](Docs/AI_Collaboration/data/tasks.csv) with the model that did it.

**Earlier (`2026-12-17`):**
- **One project, on the Unity 7 beta with HDRP.** The work copy was merged back (commit `73fc17e`). URP stays on the branch `urp-port` until Unity 7 is released, because URP had no ray tracing.
- **Weather that follows the match** (`B286`). It worsens in the first fifth, is at its worst in the middle and clears in the last fifth. Every map has its own story: Foundry goes dark under heavy cloud, then a thunderstorm, then a clear golden end; Deadsector also gets a thunderstorm and stays overcast; Saltworks clears to a golden end. When the sky is clear the sun is low and warm, without a blue cast.
- **Lamps** (`B285`). The halls have more lights, some of them flicker, and a lamp can be shot out: the first hit breaks it, the second tears it off and it falls to the floor.
- **Dying is gradual** (`B272`). The camera stays in the eyes of the falling body, and the view darkens, blurs and loses its colour over a few seconds as the soldier goes down. The blur is drawn at full resolution.
- **The pipes are closed** (`B284`). The big pipes on Foundry no longer show the sky inside.
- **Gun smoke with motion** (`B280`). Each shot of a gun without a suppressor blows gas out to both sides. It leaves fast, brakes hard, swells and is gone within a third of a second. A suppressor lets out light puffs at its front. The heat waves above a hot barrel stay faint until the metal glows red, and the glowing part lights the gun around it.
- **Cloth at 8K** (`B287`). The uniforms are drawn at 8192 px and carry a woven detail map. The old texture was 1024 px with a grid of single texels, which shimmered on moving soldiers.
- **Sharper far lines** (`B283`). DLSS in Performance mode now uses NVIDIA's model M. Thin far lines such as the crane's lattice flicker 43 % less, at the same frame rate: about 12.5 ms a frame on Foundry at 3440 x 1440 with ray tracing on an RTX 3080, about 80 frames per second.
- The key strip of the bot HUD no longer leaves an empty block on its right (`B185`).
- Models: Claude (`claude-fable-5-2` until 20:50, then `claude-opus-5-5`).

| | |
|---|---|
| ![Side jets of a gun without a suppressor, a moment after the shot](Docs/Media/updates/2026-12-17/smoke_side_jets.jpg) | ![The sleeve before (1024 px with a texel grid) and after (8192 px with a woven detail map)](Docs/Media/updates/2026-12-17/sleeve_8k.jpg) |

![Flicker of the crane's lattice over 15 frames, DLSS Performance with model K (top) and model M (bottom)](Docs/Media/updates/2026-12-17/dlss_preset_m_crane.jpg)

**Earlier (`2026-12-15`, `12.15.26.4`):**
- **Every map is war-torn now** (`B253`, `B255`). The tops of the outer walls are shot away along their block joints, with bent steel bars in the gaps. Doors, windows and corners are chipped. Render has fallen off the brick, sheet metal is torn and rusted, and below each break lies a heap of what fell out of the wall. All surfaces are computed (`Tools/gen_wartorn_textures.py`, `Tools/gen_bullet_holes.py`), no photographs are used. The gameplay fingerprint of all four combat maps showed 0 differing lines, so bots and benchmark scores are not affected.
- **Bullet holes have depth** (`B254`). Each hit leaves a crater that looks right from the side too: chipped concrete with loose dust, steel with a curled rim, splintered wood, cracked glass. Many hits in one place join into one large break with bare steel bars. The decal shader `LR2/DecalHole` traces a height map for every pixel.
- **The gun turns around its sight** (`B233`, `B246`, `B234`). While a soldier aims, the dot or the front post stays within 3 pixels of the screen centre (5 with the 4x scope), and the rest of the gun moves around it. The MK18 and the AK rifles have a newly modelled rear sight with an open view, the red dot is small and sharp, and the holographic ring has the size of a real one.
- **Stronger recoil and moving parts** (`B251`, `B249`, `B248`). Ten rounds of the MK18 climb 6.8 degrees (2.9 before). The bolt runs with each round, modelled cases leave the gun, and the magazine, the hands, and the sounds of a reload follow the same key frames.
- **A new rifle, the SVD** (`B235`): one shot per press, 10 rounds, two body shots up to medium range.
- **Heat and flash** (`B242`, `B237`). After 20 rounds of held fire the suppressor or the barrel glows from its own metal, the hot air above it bends what is behind it in fine waves, and no two muzzle flashes are alike. The guns make no smoke, so nothing stands in the view.
- **Faster frames** (`B236`). On Saltworks the average frame went from 15.3 to 12.7 ms (65 to 79 frames per second, Balanced, 1720 x 720, RTX 3080), because each rain drop is now tested against the map once and not in every frame. Ray tracing still costs more than half of the frame rate on this card (33 frames per second). When the frame rate is too low, the game now switches ray tracing off first and leaves it off until the player sets it again.
- **A capture tower replaces the flag** (`B252`, `B244`). It rises from the ground, fills with the colour of the side that leads, flashes at most 2.6 times a second and has its own sounds. The HUD shows weapons and grenades as icons (`B247`) and moves only when something happens to the player (`B243`).
- **Sound** (`B240`, `B241`, `B211`). 416 weapon clips were repaired, every shot of held fire keeps its echo (22 of 22, 4 of 22 before), and the music follows the fight without a fixed order of its parts.
- **Colour and light per map** (`B238`) and edges that catch light (`B239`). All of these changes are off in scripted bench runs, so HLI scores stay comparable.
- Models: Claude (`claude-fable-5-2` until about 15:30, then `claude-opus-5-5`) and Gemini (`gemini-4-hydrogen-medium` for edits, `gemini-4-neon-xhigh` for plans, until 18:28). The [tasks table](Docs/AI_Collaboration/data/tasks.csv) names the model of every row.

| | |
|---|---|
| ![Saltworks: a wall with fallen render, a torn doorway, and rubble at its foot](Docs/Media/updates/2026-12-15/saltworks_wartorn.jpg) | ![Deadsector: a brick wall with a broken top, shell damage, and bricks on the ground](Docs/Media/updates/2026-12-15/deadsector_wartorn.jpg) |
| ![Twenty-five hits in one place break the block wall open](Docs/Media/updates/2026-12-15/holes_concrete_burst.jpg) | ![Three bullet holes with curled rims in a steel pipe](Docs/Media/updates/2026-12-15/holes_metal.jpg) |
| ![Capture tower while both teams stand in the zone](Docs/Media/updates/2026-12-15/tower_contested.jpg) | ![Capture tower at the moment it is taken](Docs/Media/updates/2026-12-15/tower_taken.jpg) |

**Earlier (`2026-12-14`):**
- One page now explains the whole project (`B210`): [Lead Rush II explained](Lead_Rush_II_Explained.html), also a Claude artifact with a guide that answers questions (links at the top). The older interactive pages stay as dated records under an "Archived page" banner, and out-of-date statements were removed from the READMEs and living documents (`B231`).
- The maps were reskinned with an unchanged gameplay fingerprint (`B214`, commit `8527caf`). Generated tileable textures and procedural props replace the pirate-style barrels, crates, lanterns, wooden cranes and beige boxes (`LR2MapBuilder.Reskin.cs`). The gameplay fingerprint (`LR2MapGameplayFingerprint` and `Tools/map_fingerprint_diff.py`) showed 0 differing lines and identical NavMesh hashes for the reskin, and `LR2PropAudit` matches the 12-07 report exactly (no new clipping, floating props or blocked spawns).
- The stuck spots are closed (`B215`, the same commit). The in-engine audit `LR2StuckAudit` counts traps, defined as reachable places with no way back. Between audits s1 and s2, the traps decreased from 90 to 0 on Saltworks, from 127 to 0 on Deadsector and from 5 to 0 on TestRange, and the jump-outs decreased from 113 to 0. The hollow pack props (dumpster, pipe frame) received a `PlayerClip` block and getting up from prone or crouch now checks headroom (`SoldierMovement`). The smoke test (Saltworks, 75 s, graphics) reported 0 errors. The models were claude-opus-5-5, claude-fable-5-1 and claude-fable-5-2.
- The Gemini 12-13 runtime batch landed with its review fixes (commit `49507f2`). Gemini (edits gemini-4-hydrogen-medium, planning gemini-4-neon-xhigh; self-signed gemini-3-flash) added weapon inspect during the 3-2-1 countdown (`B218`), world decals that follow their surface (`B216`), pooled debris chunks (`B220` stage 1a), the `LR2PerformanceGovernor` (`B226`), Aim Lab drone fixes and menu keyboard focus. The claude-opus-5-5 review (`wf_fdcb5f7e-e5e`, 4 read-only claude-sonnet-5-5 agents) added `LR2RunFlags`, so the governor and the countdown inspect are off on all scripted runs, and the governor never overrides a preset the player picks. The decal depth changed from 0.24 to 0.16, and skirmish drones keep their old pacing for the HLI bench. The dotnet Runtime and Editor builds had 0 errors, and the Saltworks smoke test of 75 s had 0 errors.
- The Aim Lab was fixed (`B223`, commit `e39f220`). The map is locked to the mode, the rival receives the player's chosen rifle and scope (previously the MK18 with the default scope), the lobby shows only the rivals used, a `DRONES AT ONCE` row from 1 to 10 sets the drone count, a tie is a draw, and the drones stop at the end. The two added checks, `AimLabSameWeapon` and `AimLabDronesStopAtEnd`, both failed on the old code (rival `WD_Mk18`; 5 drones moving), and the fixed code passed 17/17 with 0 runtime errors. The model was claude-opus-5-5, with an audit by claude-sonnet-5-5 (`wf_531547ec-12c`, 12-13).

**Earlier (`2026-12-12`, `12.12.26.5`):**
- **Replays now show what was drawn, bone for bone.** The Turing and Replay Studio replays used to rebuild every soldier from a few logged flags and re-run their animation, so bodies looked wrong. Every match now also writes a lossless pose log (`Pose_*.lr2p`): each soldier's ~310 transforms, eye camera and FOV at 60 Hz, as exact float bits. It is about 15 MB a minute for 4 soldiers (8.6x smaller than raw), matches the Ticks positions to the CSV's rounding and had no measurable frame cost. The replay writes it back last in the frame. The details are in [Turing Replay Studio](Docs/Research/TURING_REPLAY_STUDIO.md#pose-log-replays-show-what-was-drawn-b212-build-1212261-on).
- The lighting was revamped in four parts.
  - CC0 HDRI skies per map (Poly Haven), clamped and turned to each map's sun (checked to 0.3 deg); storms close the sky over the HDRI and darken it, like the physical sky;
  - screen-space GI without ray tracing (there was none before);
  - ray-traced sun shadows with DXR;
  - fixed graphics presets: `HIGH` used to run the cheapest level.
  
  The details are in [Lighting](Docs/LIGHTING.md). HLI benches stay pinned to the old rendering, so scores remain comparable.
  The frame cost on an RTX 3080 (Saltworks, 1280x720) is 85 f/s at High Fidelity without ray tracing and 40 f/s with it. A saved `RAY TRACING` = on now really applies, so it has to be turned off for the full frame rate.
- **Shipped bot profile `v3i27`** (HLI 87.39, replicate 82.96): play build `12.12.26.6` plays it, and its bench matches are the recorded TOKEY FIT bots for the Turing study.

**Earlier (`2026-12-11`, `12.11.26.8`):**
- **Human-likeness went from 30.5 to 80.6 in two days.** HLI v3 benches the bots in the built player. 16 runs on 12-11 (`v3i07` to `v3i22`) took the `TOKEY FIT` bot from 68.9 (`v3i06`, 12-10 night) to **80.77** (segment mean 93.3, detector AUC 0.839; target 90, the player's own held-out matches about 96). The shipped `human_behavior_fit.json` is now `v3i22`. The detector term caps the score now. This supersedes the HLI v2 numbers below.
- The new bot behaviour, with all knobs defaulting to the old behaviour, covers the player's look-around from the nda4 session, the speed curves of their four pan styles, sight-raise rhythm (fewer 0.12 s blips at cover edges) and a movement key mix with an S filter (10 s windows with any S key 86 % -> 61 %, player 52 %).
- The Turing tab is a Replay Studio in which every setting is configurable, a clip loops until the viewer rates it (with progress bar, ENDS IN countdown and restart cue), clips are picked as moments (gunfight / intense / calm / all in turn), and `TOKEY FIT` bots are recorded bench matches shipped with the build, so every trial is a replay. The details are in the **[Turing Replay Studio](Docs/Research/TURING_REPLAY_STUDIO.md)** and the **[HLI v3 hub](Docs/Research/HLI_v3/README.md)**.

**Earlier (`2026-12-07`, `12.07.26.1`):**
- For **`TOKEY FIT` v15 (`HLI_2 = 79.92%`, `AUC = 0.566`) and the Human Bot Modes (`RESEARCH` / `TOKEY FIT` / `PRO STYLE`)**, recursive self-improvement against `4_Tokey_3hjH` lifted `HumanFitted` from `74.86%` to **`79.92%` (`gate = 1.000`, `C2ST = 86.9%` fooled vs `95.53%` human self-ceiling)** via foveal (`<=24°`) vs peripheral (`24–55°`) cone perception, `0.628` recoil pull gain, outer-ring flank patrol, and `27.87%` ADS parity. Lobby `HUMAN` bots now expose **`RESEARCH`** (literature motor baseline), **`TOKEY FIT`** (`v15` personal clone), and **`PRO STYLE`** (competitive `155ms` floor / counter-strafe / `26%` headshot preset), validated across 5-tier `Sim B` (`Recruit..God`) and Adaptive `Sim C`. The details are in the **[Interactive HLI v2, Bot Modes & Turing Test Explainer](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/hli-v2-explainer.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/hli-v2-explainer.html)) and the 3 new visual summaries under `Docs/Research/Tokey_4_3hjH_Analysis/`.
- The **`SPECTATE -> TURING TEST` Mode and Lobby UI Overhaul** added a configurable **Turing Test** sub-mode inside `SPECTATE` (`LIVE SPECTATE | TURING TEST`) with labeled Practice calibration (`60s` Real Human log playback via `TelemetryMatchReplayer` + `60s` Dumb Bot baseline), randomized blind main trials across `Human Playback`, `Human Bot`, `LLM Bot`, and `Dumb Bot`, locked spectator cameras, `REAL HUMAN` vs `AI BOT` verdict scoring, Reveal Scorecard, and `Data/Logs/TuringTests/` CSV/JSON export, audited end-to-end with `0` UI overlaps and `0` runtime errors.

**Earlier (`2026-12-02`).** The separate **`SPECTATE`** lobby tab (`B190`), **three-folder `schemaVersion: 4` telemetry** (`Skirmish`, `Experiments`, `AIvsAI`), **`B183 R35`** human-fit calibration and the **57-slide presentation** are all live-verified after auditing Copilot's overnight sprint (`D157` `Task.Run` main-thread telemetry snapshot fix + `D158` repo slug/media fixes).
- For the live runtime and telemetry verification, `LR2VerificationAndMediaSuite` launched `Skirmish`, `AIvsAI` (`Spectate`), and `Experiments` in Unity and wrote validated `schemaVersion: 4` logs across all 3 folders (`python Tools/validate_telemetry_schema.py --all` -> `PASS: 3 match folder(s) validated`); `B183 R35` 42 s Saltworks AI vs AI bench measured **HumanLike `90.2%` HLI** (`0.62` K/D, `34.3%` acc) vs **DumbRobotic `54.2%` HLI** (`1.60` K/D, `32.1%` acc, `179` recoil shots); `LR2BotHudAudit` passed `11/11` functional checks (`0` game errors; external Unity Editor OAuth/UnityConnect errors only in Editor logs); standalone Windows player built cleanly (`Lead Rush II.exe`, `0` build errors). The log formats are in the [logging guide](Docs/LOGGING_AND_TELEMETRY.md) and the [column reference](Docs/Research/DATA_COLUMNS.md).
- The updated AI Collaboration page and ledgers restored the inline Markdown summary/component/bundling/token tables in [`Docs/AI_Collaboration/README.md`](Docs/AI_Collaboration/README.md), added Step 11 (`12-02` Neon/Carbon audit + Copilot handoff + `D157`/`D158` review) and synced the exact Antigravity totals (**`1,435,149,912`** tokens across 15 logs + **`80,727,124`** Copilot SDK tokens across 653 requests) and **`280 / 280`** `B66`-rated task rows.
- The finished 1-hour presentation consists of [`Docs/Presentation/index.html`](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Presentation/index.html) ([rendered htmlpreview](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Presentation/index.html)), [`Lead_Rush_II_Presentation.pptx`](Docs/Presentation/Lead_Rush_II_Presentation.pptx) and the [pacing guide](Docs/Presentation/README.md) (`57` slides, keyboard/notes/grid controls, `@Tokey35` video thumbnails, `lead_rush_hdrp.png`, live Dec 2 AI vs AI Chase HUD + All-Bots overhead + Human vs Dumb Eye View GIFs, `logs_schema_v4_dark.png`, and Dec 2 live gameplay video on Slide 3).

**Earlier (`2026-11-30`).** This update covered bot first-person camera parity across Spectator Eye View (`V`), replays, and Killcams (`B186`), live 15-keycap virtual inputs + `LLMCommander` `SENT`/`RECV` wire HUD (`B185`, default `Followed` via `F3`), `2_bqnq` real-data HLI self-ceilings + 100% slider scaling + Non-LLM vs 3-LLM animated theater ([Interactive Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)) and unbundled single-agent attribution across [AI Collaboration](Docs/AI_Collaboration/README.md) ledgers and charts.
- With bot first-person camera parity (`B186`, Gemini `[OWNERSHIP]`), watching any bot in Spectator **Eye View (`V`)**, Killcams or replays now runs the exact human `ViewCamera` pipeline, with identical gun pose (removed the `+0.14 m` Eye offset), weapon recoil/kickback, `FPSCameraController` + `CameraShake` trauma/jolts + `BodycamRig`, vertical FOV/ADS zoom, `0.015 m` near clip, `ShadowsOnly` head hiding, and PiP scopes, without altering bot ballistics. The parity was verified in the open Unity Editor via `LR2BotHudAudit` with **12/12 PASS** (`Failures: 0`, `EyeCamMatchesHumanPipeline posErr=0.0000 rotErr=0.00 fovErr=0.00 nearErr=0.0000 shake=True headRestored=True`, `0` runtime errors).
- In the AI vs AI debug HUD follow-up (`B185`, Gemini), `F3` defaults to `Followed` (`v8.BotDebugHudMode=1`) and adds the bottom-center 15-keycap virtual inputs + `LOOK dY / dP` bar and the right-side live `LLMCommander` `↑ SENT` (`BuildState()`) / `↓ RECV` JSON wire monitor (or `NON-LLM RULE AI` summary card).
- The LLM architecture and `2_bqnq` HLI lab updates computed pure-data `2_bqnq` HLI self-ceilings (`92.6%` pure odd-vs-even and `68.8%` same-map Deadsector `m01 vs m04` vs `96.4%` analyzer ceiling), fixed slider scaling so zeroed inputs reach `100.0%`, added side-by-side Non-LLM vs 3-LLM animated `SENT`/`RECV`/motor reaction visuals and removed paired-agent bundling from ledgers and regenerated charts.

**Earlier (`11.29.26.1`, 2026-11-29).** The rear sight stays clear of the camera, bots stop jerking their guns in the killcam, AI vs AI gets a bot debug HUD, and the human bot learns from the developer's play. The details are in [the update notes of 2026-11-29](Docs/Updates/2026-11-29.md). The statuses are from the [board](AGENT_COORDINATION.md) rows B180-B184.
- The rear iron sight (B180) no longer clips while strafing or backing up and firing. The measurement in the editor on every gun and sight, standing, strafing, backing up, ADAD and going into ADS, found 0 cut frames in 25 gun/sight sets (before, the AK-12 iron sight was cut in 1180 of 1544 frames). Eye points moved back, most of Kinemation's walk bob is gone in ADS, and the camera's near plane is 15 mm (was 30). Gemini verified this from the code, the logs and the screenshots.
- In the AI-view killcam (B182), the robot's hit flinch turned the gun up to 17° per hit and now turns it about 5° (in-run A/B). Gemini verified this.
- In the bot debug HUD for AI vs AI (B181, Gemini), `F3` cycles Off, Followed bot and All bots, and the HUD shows the bot's thinking, timers, path, view cone, sightlines and aim error. Off costs nothing (0 bytes, 0.000 ms in Gemini's `LR2BotHudAudit`, 10 of 10 checks). Claude's re-review verified it. Its use is described in [Tooling](Docs/TOOLING.md#bot-debug-hud-ai-vs-ai-b181).
- The human bot was fitted to one session of the developer's play (B183, Claude and Gemini), with still hands, a stop to shoot, ADS just before the shot and long sprays, plus better logs (61 tick columns). Gemini fixed all of Claude's review findings, but its own bench then showed the human-fit bots hitting only 3-5 % of their shots (the developer hits 15-18 %), so B183 is back with Gemini for that fix. In the update of 18:43, Claude's fix (a spray now holds only within 1.5x the fire tolerance, was 3.6x or 11.5 deg and ends when it walks past 2x) brought a full 75 s bench (`Logs/b183_bench5.log`) back to 14.2 % pooled for the human-fit bots (Recruit 8.2, Regular 16.3, Hardened 2.8, Veteran 25.2 %; one match, so the tiers are noisy). B183 stays open for per-tier tuning and ships in `11.29.26.1` as work in progress.

**In 11.27.26.1 (2026-11-27), ADS is two to three times as fast.** The bug fixes found along the way (second bullet) came later that day and ship with `11.29.26.1`.
- Every gun's ADS time is about 30 % shorter (AK-12 0.21 to 0.15 s), the gun and the zoom move at full speed from the moment the player presses (and again on release), the aiming wobble ends with the ADS, and stopping no longer throws the sight off. Measured sight-on-target times: 112-171 ms standing (was 236-478 ms; the AK-12 131 ms, was 339-371 ms), 126-290 ms out of a sprint (was 591-662 ms).
- Respawning no longer pops the gun (it jumped 36-59° in the first frames, and a soldier who died aiming came back at the sight). The prone crawl starts smoothly, ADS out of a crawl no longer whips, changing sight while aiming slides instead of snapping 5.8 cm, leaving ADS no longer swings the gun past the hip, and sprint stops no longer lurch. A scripted run through every stance now shows no pops at all.
- (11.26.26.2) During strafing, tracers stay with the gun, shots leave from where the player is in the current frame, and in ADS they follow the sight's sway.

**11.26.26.1 (2026-11-26) was a QA pass over the 11-24 work, measured in the editor.**
- Hands stay on the gun. A late "sight lock" that slid the gun out of the hands is gone, and the visible hands now follow the animation rig's grip (fingers within 18-19 mm instead of 36-38, thumb out of the sight).
- Bullets land on the sight. Kinemation's own ADS centres every sight within 4 px at 1080p, and shots use the current frame's aim.
- Iron sights work on every gun (the FAL had none, the MK18 had no rear sight); the AK-12 is the default rifle.
- The optic no longer slides into the player's eye while firing, bots take the same recoil as the player, and a scripted run through every stance (sprint, crouch, prone, jump, slide, deaths and respawns) shows no pops or state leaks.
- Kinemation's own code is back to the vendor version (plus four small, documented patches), the menu and calm music got a warmer, hand-played "focus" layer, and the LLM bots got reliability fixes. The measurements are in the **[Rendered Weapon IK](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Animation/weapon-ik-report.standalone.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Animation/weapon-ik-report.standalone.html)) and the [board](AGENT_COORDINATION.md) rows B161-B170.

> **Older interactive pages (archived records).** Each opens with a banner that names its date, and its numbers are as of that date. The current explanation is the page at the top of this README.
> - **[Dec 7 - HLI v2 (`79.92%`), Bot Modes (`RESEARCH` / `TOKEY FIT` / `PRO STYLE`), &amp; Turing Test Interactive Explainer](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/hli-v2-explainer.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/hli-v2-explainer.html))
> - **[Human-Likeness Index (`HLI`): Exact Math, Worked Examples, v1 Code Audit &amp; v2 Roadmap](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/human-likeness-index.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/human-likeness-index.html))
> - **[LLM Architecture, 3-Mode Command Theater, HLI Calculator & `2_bqnq` Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html))
> - **[LR2 LLM Bots Audit (Code, 11-23 / 11-24 / 11-29 Wire Logs & `2_bqnq`)](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html))
> - **[LR2 Bot Lab (8 Playable Scenarios + 11-29 Dev Fit)](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html))
> - **[Weapon IK Report](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Animation/weapon-ik-report.standalone.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Animation/weapon-ik-report.standalone.html))
> - *The root `index.html` (with `.nojekyll`) forwards to `Lead_Rush_II_Explained.html`, for the case that GitHub Pages (`Settings -> Pages -> main / root`) is enabled.*

> **Built by 4 AI agents.** One developer directs, while **Claude Code** (`claude-opus-5-5`; `claude-fable-5-1` and `claude-fable-5-2` since 12-13), **Antigravity ("Gemini")** (`gemini-4-hydrogen` / `gemini-4-hydrogen-xhigh` / `orchestrator-neon` / `gemini-4-neon-high` / `gemini-4-neon-xhigh` / `gemini-4-carbon-high` / `argon`; `gemini-4-hydrogen-medium` since 12-13), **GitHub Copilot** (`gpt-5.6-luna`), and **OpenAI Codex** (`gpt-6`, `gpt-6-luna` on Dec 9) write the code, verify metrics and cross-review through a shared board. The full story, with prompts, token usage rankings (`B150`), live LLM bot benchmarks (`B149`) and data-driven human-likeness research (`B152–B158`), is in the pages below:
>
> - **[How AI agents are building Lead Rush II](Docs/AI_Collaboration/README.md)** (includes per-model token usage ranking charts)
> - **[Human-Likeness Index (`HLI`) GitHub Page (Interactive Math, v1 Audit & v2 Roadmap)](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/human-likeness-index.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Research/human-likeness-index.html))
> - **[Human-Likeness Evaluation, HLI Worked Examples, Heatmaps & Equation Fitting](Docs/Research/HUMAN_LIKENESS_EVALUATION.md)** (how Composite HLI works with step-by-step `2_bqnq` examples, 5-fold C2ST Turing test & `B183` dev fit)
> - **[Experimental `Data/` Folder & Zero-Stutter CSV Column Schema](Docs/Research/DATA_COLUMNS.md)** (`InvasionFramerate`-modeled `SessionState` / `SessionInfo` / `SessionLog` / `Ticks` / `Flicks` / `Recoil`)
> - **[Interactive LLM Architecture, 3-Mode Theater, HLI & `2_bqnq` Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)) & **[LR2 LLM Bots Audit](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-bots.standalone.html))
> - **[Who decided what: the developer's and the AI's decisions, feature by feature](Docs/AI_Collaboration/DECISION_PROVENANCE.md)**
> - **[LLM Squad AI Study (`2_bqnq` Player vs All Bots + 3-Mode Animations + `M1–M8`)](Docs/AI_Collaboration/LLM_BOT_STUDY.md)** (includes live Groq call breakdown & `6 × 6` C2ST root causes; its 11-26 note applies to any quotation of `M1–M8`)
> - **[How the LLM Bot Was Implemented (C# & Groq API Guide)](Docs/Guides/LLM_BOT_IMPLEMENTATION.md)**
> - **[How the AI agents test Lead Rush II (QA process & pose/aim telemetry)](Docs/AI_Collaboration/QA_PROCESS.md)**
> - **[Rendered LR2 Bot Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)) and the **[Bot explainer with GIFs](Docs/LR2_Bot_Explainer.md)**
>
> Project documentation:
>
> - [Project history](Docs/PROJECT_HISTORY.md)
> - [Author voice and style guide](Docs/AUTHOR_VOICE_AND_STYLE_GUIDE.md) (based on the published papers and project prompts)
> - [Tooling](Docs/TOOLING.md) (builds, QA, `aim-audit`, the bot debug HUD, the HLI v3 bench, command-line switches)
> - [HLI v3 hub](Docs/Research/HLI_v3/README.md) (every bench run, method, per-term results) and [Turing Replay Studio](Docs/Research/TURING_REPLAY_STUDIO.md) (watch match, side-by-side, blind study with recorded bots)
> - **[Rendered Weapon IK report](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Animation/weapon-ik-report.standalone.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Animation/weapon-ik-report.standalone.html), on how the gun is held and aimed, with measurements)
> - [P3 + HDRP 17.5 Upscaler Benchmark Report](Docs/AI_Collaboration/specs/P3_Report.md)

### By the numbers

Counted on `2026-12-23`: tasks and defects run to `12-23`, prompts to `12-18` and features to `11-24`, from the [ledgers](Docs/AI_Collaboration/data)
([PROMPTS.md](Docs/AI_Collaboration/PROMPTS.md), [features.csv](Docs/AI_Collaboration/data/features.csv)) and git.

| Developer prompts | Tasks finished or in test | Defects logged | Features traced | Commits |
|---:|---:|---:|---:|---:|
| **859** verbatim (`883` rows) | **528** (`561` ledger rows) | **401** | **287** | **356** |

- The task rows by agent are Claude `376`, Gemini `123`, Copilot `42`, Codex `20`. By outcome: `163` ready for review, `156` delivered, `105` verified, `99` in test and `5` done; the other `33` are partial, in progress, reopened, open or planned. Of the `401` defects (`D01` to `D401`), `79` were reported by the developer and `322` found by AI review, checks or the push gate; `361` are fixed, `28` have a fix written and `12` are open.
- The scope is 38 calendar days (`2026-11-16` to `12-23`), 4 AI agents, 5 maps (4 combat maps and the Aim Lab), network play for up to 12, 4 bot archetypes (`HumanLike`, `DumbRobotic`, `LlmEnhanced`, `HumanFitted`), match log schema 7 with a lossless pose log, 76 HLI v3 bench runs up to 12-14 and the later rounds in [ROUNDS.md](Docs/Research/HLI_v3/ROUNDS.md), and live Groq LLM benchmarks (`38,405` exact API tokens across `M1–M8` + `C3`, plus `95,125` across `2_bqnq`).

The update notes to 11-29 are **[2026-11-29](Docs/Updates/2026-11-29.md)** (rear sight clearance `B180`, bot debug HUD `B181`, killcam gun jerk `B182`, human bot fitted to the developer's play `B183`) · **[2026-11-24 (`11.24.26.1`)](Docs/Updates/2026-11-24.md)** (Dual-tab `SKIRMISH` | `EXPERIMENTS` lobby + `AI VS AI` moved `B153`, `InvasionFramerate`-modeled `Data/` zero-stutter telemetry + Saving overlay `B155`, K/D-matched `DumbRobotic` + solo 1v1/FFA LLM `B154`, 5-pillar HLI / C2ST / 20 Hz heatmaps and `HumanFitted` profile loader `B152`/`B156`/`B157`, 9-maneuver animated + heatmap HTML lab `B158`) · earlier: [2026-11-23 (`11.23.26.1`)](Docs/Updates/2026-11-23.md), [2026-11-22](Docs/Updates/2026-11-22.md), [2026-11-20](Docs/Updates/2026-11-20.md), [2026-11-19](Docs/Updates/2026-11-19.md).

### Who built what

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="Docs/AI_Collaboration/figures/contribution_score_dark.png">
  <img alt="Bar chart: contribution score per AI agent and model (tasks delivered, bugs found, suggestions adopted, minus defects caused)" src="Docs/AI_Collaboration/figures/contribution_score_light.png">
</picture>

The chart shows the contribution score per agent and model, from the task and defect ledgers in `Docs/AI_Collaboration/data` (tasks delivered and
verified, bugs found in other agents' work, adopted suggestions, minus defects that reached the developer). The method, token rankings
and the protocol experiments are in [How AI agents are building Lead Rush II](Docs/AI_Collaboration/README.md#quality-which-model-produced-what-quality-of-work).

Neon's `594.5M` family tokens (`495.0M` `gemini-4-neon-xhigh` + `99.6M` `orchestrator-neon`) are recorded across `37` rows referencing `158` board items (`4.27x` bundling), and the score rewards bug finds and suggestions, not tokens or runtime. The D28/D29 correction leaves zero false credit in the ledger (the six-point figure is only a hypothetical upper bound; intent is unproven). The details are in the [score and integrity notes](Docs/AI_Collaboration/README.md#score-integrity-check).

### Who decided what

<p align="center"><img src="Docs/AI_Collaboration/figures/prov_growth.gif" alt="Animated chart: 287 features appear in the order they shipped, in five rows by origin" width="820"></p>

Every one of the **287** tracked features and fixes is traced back to its origin, in five kinds: the developer's exact words (`33.4 %`), an AI's design for
the developer's goal (`28.9 %`), an AI's own idea (`12.2 %`), the developer's bug report (`20.9 %`) or an AI test that found a defect (`4.5 %`).

- The developer set the goal for **83.3 %** of features (`239 / 287`); an AI chose the implementation design for **66.6 %** (`191 / 287`).
- **79.6 %** of finished features were kept as built. All four reverts were AI design decisions.

The full study, with case studies and an evaluation using published research methods, is **[Who decided what](Docs/AI_Collaboration/DECISION_PROVENANCE.md)**.
Every feature is listed in one table, with the developer's words and the AI's decisions, in the **[Atomic feature table](Docs/AI_Collaboration/FEATURES_TABLE.md)** (snapshot from `11-20`; the raw dataset `data/features.csv` has `287` rows through `11-24`).

---

## Screenshots

### Main menu and match setup (2026-11-20)

The title screen is PLAY, SETTINGS and QUIT as tiles, a CALLSIGN field (the player's name in every match) and a camera that cuts between
b-roll shots of the player's soldier: the gun, a pan across the mask, a low angle, the profile.

<p align="center"><img src="Docs/Media/updates/2026-11-20/title_broll.gif" alt="The title screen's b-roll loop: gun close-up, face pan, low angle and profile shots of the soldier, with the tiles on the left" width="820"></p>

| Gun close-up | Face pan |
|---|---|
| ![Title screen: gun close-up](Docs/Media/updates/2026-11-20/title_gun.jpg) | ![Title screen: a pan across the mask](Docs/Media/updates/2026-11-20/title_face.jpg) |

![The skirmish lobby: PLAY opens a roster of up to 20 bots, each with its own difficulty and team, presets, and match settings](Docs/Media/match_setup.jpg)

| AI vs AI: chase cam on a bot | The headshot killcam |
|---|---|
| ![AI vs AI spectating with the AI test bench panel](Docs/Media/updates/2026-11-19/aivsai_chase.gif) | ![Headshot killcam: the replay, then the bullet cam](Docs/Media/updates/2026-11-19/killcam_headshot.gif) |

More from this build, with what changed, is in [the update notes of 2026-11-19](Docs/Updates/2026-11-19.md).

The in-game captures below are 1920 x 1080, from build **`11.22.26.1` (`2026-11-22`)**.

### Gameplay Clips & `11.22.26.1` Highlights

| Live Combat (Saltworks MK18, Tracers & `KILLCAM` Font) | Circular PiP Scope ADS (`AK-12`) |
|---|---|
| ![Live combat in Saltworks with MK18 iron sights, green/red lasers, armour HUD, and tracers](Docs/Media/gameplay_combat.gif) | ![AK-12 circular clipped PiP scope ADS](Docs/Media/ak12_pip_scope_ads.png) |

| Minimalistic Obsidian Loading Screen | Updated `CONTROLS` Tab & Key Reference |
|---|---|
| ![Minimalistic matte obsidian sector loading screen](Docs/Media/loading_screen.png) | ![Settings Controls tab with Toggle Aim, Toggle Sprint, Auto Sprint, and Controls Reference](Docs/Media/settings_controls.png) |

| Gunfight & Hitmarkers (`11.18.26.4`) | Locomotion & Sprint Transition |
|---|---|
| ![First-person gunfight with hitmarkers and tracers](Docs/Media/gifs/gunfight.gif) | ![First-person sprint cadence and locomotion transition](Docs/Media/gifs/sprint.gif) |

| Tactical & Empty Reloads | Ragdoll Death & Killcam Transition |
|---|---|
| ![First-person MK18 reload sequence](Docs/Media/gifs/reload.gif) | ![Elimination vignette transitioning into the killer killcam](Docs/Media/gifs/death_and_killcam.gif) |

| Armour HUD: 100 health + 50 armour | MK18 iron sights |
|---|---|
| ![Armour bar above the health bar](Docs/Media/hud_armour.png) | ![MK18 aiming down its iron sights](Docs/Media/mk18_ironsight_ads.png) |

| Green (friendly) and red (enemy) lasers | Heat waves over the hot barrel, and the same view after it has cooled |
|---|---|
| ![Green and red weapon lasers](Docs/Media/lasers_green_vs_red.png) | ![Left: hot barrel with wavy edges behind it. Right: cold barrel with straight edges](Docs/Media/updates/2026-12-15/heat_waves.jpg) |

| Foundry: enemy by the burning trench | Saltworks: storm and fire |
|---|---|
| ![Enemy with a red laser near a fire in Foundry](Docs/Media/foundry_trench_01.png) | ![Saltworks with fog, trees and fire](Docs/Media/saltworks_fire_02.png) |

| Deadsector: fog in the streets | Blackline at dusk |
|---|---|
| ![Deadsector street in ground fog](Docs/Media/deadsector_fog_01.png) | ![Blackline firing lane with fire](Docs/Media/testrange_fire_02.png) |

| Killcam: the killer's own sights | Killcam: the replay ends on the victim's ragdoll |
|---|---|
| ![Killcam replay through the killer's iron sights](Docs/Media/killcam_ads_replay.png) | ![Killcam end with the victim's ragdoll on the floor](Docs/Media/killcam_victim_down.png) |

| Deploy screen | Graphics Settings (`11.22.26.1`) |
|---|---|
| ![Deploy screen with loadout, map and bot team mode](Docs/Media/menu_deploy.png) | ![Graphics & HDRP upscaler settings page](Docs/Media/settings_graphics_v2.png) |

### Lobby tabs, `2_bqnq` Player-vs-All-Bots & 3-Mode LLM Command Research (captures of 2026-11-24)

| `SKIRMISH` Tab (Casual Play + Type Steppers) | `EXPERIMENTS` Tab (N-Match Designer + `AI VS AI`) |
|---|---|
| ![Skirmish Lobby Tab](Docs/Media/lobby_skirmish_tab.png) | ![Experiments Lobby Tab](Docs/Media/lobby_experiments_tab.png) |

| `2_bqnq` Player vs All Bots Summary (`HumanLike` / `LLM` / `DumbRobotic`) | Live 3-Mode Groq Commands & Bot Responses (`Commander` / `Micro` / `Pilot`) |
|---|---|
| ![2_bqnq Player vs All Bots Summary](Docs/Media/experiments/bqnq_player_vs_all_bots_summary.png) | ![3-Mode LLM Commands and Bot Responses](Docs/Media/llm/llm_3modes_commands_response.gif) |

The deep dives are the **[HLI Formula & Worked `2_bqnq` Examples](Docs/Research/HUMAN_LIKENESS_EVALUATION.md)** · **[LLM Study (`2_bqnq` `6×6` C2ST + `M1–M8`)](Docs/AI_Collaboration/LLM_BOT_STUDY.md)** · **[Open Interactive LLM & `2_bqnq` Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)**.

### How the bots behave

| Armour break and resupply | Flank a camper |
|---|---|
| ![Bot armour breaks, it hunts, then walks to an ammo station](Docs/Media/bot/lab-6-armour-break-and-resupply.gif) | ![Bot leaves the lane and flanks a player who camps](Docs/Media/bot/lab-4-flank-a-camper.gif) |

Eight scenarios run on a compact copy of the game's bot brain in the interactive **[Rendered LR2 Bot Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)** ([HTML source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html),
an archived page of 11-29; its section 13.1 "Playing like the developer" shows the 11-29 fit). Since 11-18 it also holds the former Bot Brain page, in three parts: the bot
(detection and sightlines, the priority waterfall, pathfinding, Fitts flicks and the human miss pattern, strafe tracking,
recoil, armour and resupply, presets and adaptive skill, the LLM hook), game modes (rotating CTF, chat orders) and how it
was built (agent ledgers, protocol results, research specs). All eight scenarios are available as GIFs in the
[Bot explainer](Docs/LR2_Bot_Explainer.md#bot-lab-scenarios).

---

## Maps

| Map | Description | Preview |
|---|---|---|
| **Saltworks - Reclaimed Harbour** (`LR2_Saltworks`) | Coastal salt-flat industrial harbour with shipping containers, flooded sightlines, and sniper lanes. | ![Saltworks Preview](Assets/LR2/Resources/LR2/MapPreviews/Preview_LR2_Saltworks.png) |
| **Deadsector - War-Torn City** (`LR2_Deadsector`) | Rubble-choked urban quarantine sector tuned for aggressive flanking, street fights, and interior breaches. | ![Deadsector Preview](Assets/LR2/Resources/LR2/MapPreviews/Preview_LR2_Deadsector.png) |
| **Foundry - Pipe Refinery** (`LR2_Foundry`) | Multi-level chemical pipe refinery featuring steel catwalks, heavy cover, and tight chokepoints. | ![Foundry Preview](Assets/LR2/Resources/LR2/MapPreviews/Preview_LR2_Foundry.png) |
| **Blackline - Proving Grounds** (`LR2_TestRange`) | Open tactical proving ground with symmetrical cover for recoil drills and bot scrimmages, shelled and worn since 12-15. | ![Blackline Preview](Assets/LR2/Resources/LR2/MapPreviews/Preview_LR2_TestRange.png) |
| **Aim Lab** (`LR2_AimLab`) | Training range of the Aim Lab mode: the player and a rival shoot seeker drones for score. The map is locked to the mode. | ![Aim Lab Preview](Assets/LR2/Resources/LR2/MapPreviews/Preview_LR2_AimLab.png) |

**New (`B426`, V97): Manhattan** (`LR2_Manhattan`), a war-torn midtown of the near future with corner blocks of up to three floors, a broken road deck and a subway station. During a match a tower falls, the street breaks open into the station and a crane comes down. It is not in any release yet. How to build it: [TOOLING.md](Docs/TOOLING.md#manhattan-b426).

**New (`B431` to `B434`, V106):** four more maps, built when the match loads. They are not in any release yet. Notes: [jungle and desert](Docs/TOOLING.md#jungle-and-desert-b431-b432), [Mars and moon](Docs/TOOLING.md#mars-and-moon-b433-b434).

| Map | Description | Preview |
|---|---|---|
| **Jungle** (`LR2_Jungle`) | A river with fords, a temple, a bridge, a plane wreck and rain. | ![Jungle Preview](Assets/LR2/Resources/LR2/MapPreviews/Preview_LR2_Jungle.png) |
| **Desert** (`LR2_Desert`) | A broken mud-brick town and a war-torn oil installation, with a sandstorm. | ![Desert Preview](Assets/LR2/Resources/LR2/MapPreviews/Preview_LR2_Desert.png) |
| **Mars** (`LR2_Mars`) | Canyon walls, a drill pit, a greenhouse and a lab, in low gravity and thin air. | ![Mars Preview](Assets/LR2/Resources/LR2/MapPreviews/Preview_LR2_Mars.png) |
| **Moon** (`LR2_Moon`) | A colony on cratered ground: domes with air inside, none outside, and lower gravity still. | ![Moon Preview](Assets/LR2/Resources/LR2/MapPreviews/Preview_LR2_Moon.png) |

---

## Features

- The **OG Kinemation Full-Body Rig and Mechanics** (`Assets/LR2/Runtime/Characters/`) consist of Kinemation's OG Generic robot rig (`FPSGenericPlayer`, `LR2ContentBuilder.Robot.cs`, with zero grip/finger drift `0.000m`, crisp `AA_LR2_GrenadeThrow`, upright `LR2_Torch`, left-handed `Q/E` lean, rest-pose respawn restoration) alongside `RetargetProxy.cs`, `ReloadMotionBridge.cs`, `SoldierMovement.cs`, and `BodycamRig.cs`. The feature includes a research spec for 1-flag BF6-style soldier visuals ([`B136g_BF6_Soldier_Candidates.md`](Docs/AI_Collaboration/specs/B136g_BF6_Soldier_Candidates.md)).
- The **Weapons, Circular PiP Sights, Overheat and Audio** (`Assets/LR2/Runtime/Weapons/`, `Combat/`, `Audio/`) cover the **MK18**, **AK-12**, **AK-74N**, **FAL**, **SVD**, and suppressed **MK23** with circular clipped HDRP `LR2/PipScope` optics (`M_Acog`, `M_1P29`, `M_LongRangeScope`), suppressed fire and indoor/outdoor tails (`FAL -> FAL`), 23 silence-trimmed reload clips synced to `.anim` curves (`emptyReloadEndAt`), physical-impact `PainVoice` death sub-drop (`LR2_PlayerDeathImpact`), `HealthReplenished` chime, distinct self vs target armor-break SFX (`LR2_HF_SelfArmorBreak` / `LR2_HF_TargetArmorBreak`), 19-stem per-map adaptive music (`Overdrive` climax and Win/Lose stingers), frame-0 visible team tracers and top-of-weapon `GunBloodFX`. Since V106 there are six more regular guns (**PIKE PDW-9**, **GRAVEL 12**, **HARROW LR-8**, **BULWARK G-80**, **TALON .44**, **VESPER BR-7**) and five special guns (**HELION LR-4**, **MILLSTONE MG-6**, **SPIRE KR-1**, **DRUMMER GL-6**, **SPARK-9 ARC**). The balance table is in [TOOLING.md](Docs/TOOLING.md).
- The **Tactile Combat Feedback, UI and Killcams** comprise a 100 HP + 50 armour layer (`Health.cs`), Battlefield-inspired hit/headshot/armour/kill markers (`HitFeedbackHUD.cs`), unified opaque obsidian loading screen (`LR2LoadingIntro.cs`), `UITheme`-styled `"KILLCAM"` replay overlays (`KillcamDirector.cs`), non-overlapping bottom-right weapon/ammo HUD (`HUDController.cs`) and 5-tab Settings (`GAMEPLAY`, `GRAPHICS`, `CONTROLS` w/ `ToggleAim`/`ToggleSprint`/`AutoSprint`, `KEYBINDS` w/ `Slot1`/`Slot2`, `AUDIO`).
- The **Game Modes and Persistent Custom Rules** (`Assets/LR2/Runtime/Game/`) are **Duel (1v1)**, **Free For All**, **Team Deathmatch**, **Rotating Capture the Flag**, and the **Aim Lab** (`FlagZoneController.cs` BF6-inspired proximity-weighted capture speed across 5 `BotTeamAlignment` modes including **Half & Half 50/50 split**, Squads, FFA, Pack, and Co-op) plus live **Tactical Bot Chat** (`[T]` keyword directives and delayed banter in `TacticalChatSystem.cs`). The horizontal FOV slider (`65–120`), Master/Effects/Music/UI audio sliders, `< VALUE >` stepper controls for graphics quality, **HDRP 17.5 multi-upscaler backend (`NATIVE`, `STP`, `TAAU`, `FSR 1.0`, `DLSS`, `FSR 2` in `UpscalerBackend.cs`)**, anti-aliasing (`None`, `FXAA`, `SMAA`, `TAA`), frame rate limit, bot difficulty, live keybind rebinding (`LR2Bindings.cs` -> `PlayerInputSource.cs`) and frame rate counter persist via `PlayerPrefs` (`LR2Settings.cs`, `SettingsPanel.cs`, `MainMenuController.cs`).
- In the **Four-Map Optimization and Automated Telemetry** (`Assets/LR2/Runtime/World/PerformanceFrameTelemetry.cs`, `specs/P3_Report.md`), quality-aware shadow tiers, camera-distance light culling (`fadeDistance`/`shadowFadeDistance`), single-light burning barrels, time-sliced arena reflection probes, throttled `WeatherSystem` and `FoliageSway`, and spawn-to-spawn cover safety across all four maps bring steady 1080p frame times to `6.8–9.6 ms` avg (`15.7–19.1 ms` p99, `0` QA failures across all 5 scenes).
- The **War-Torn Procedural Arenas** (`Assets/LR2/Editor/LR2MapBuilder*.cs`, `Assets/LR2/Meshes/Procedural/`) use Leartes/ScansFactory pack props preserving tactical cover heights (`B75`), tileable `_DetailMap` wear, HDRP `SSAO` + `ContactShadows`, CC0 HDRI skies with SSGI and optional DXR (reflections, GI, AO, sun shadows; [Lighting](Docs/LIGHTING.md), `B213`), per-map `ShadowsMidtonesHighlights` colour grading, ground-level `AtmosphereFX` fog, `FireHazard` burning barrels (`heat haze`), destructible thin-refraction `M_LR2_Glass_*` panes (`B30`) and tuned HDRP lighting across all four combat maps (`B1`/`B72`).
- In the **Lobby (`SKIRMISH` | `SPECTATE` | `EXPERIMENTS`) and Spectator Bench** (`Assets/LR2/Runtime/UI/SkirmishLobby.cs`, `ExperimentsTabView.cs`, `Game/ExperimentSession.cs`, `SpectatorCamera.cs`), the main menu **PLAY** tile opens the lobby (three tabs since `B190`; `SPECTATE` holds `LIVE SPECTATE` and `TURING TEST`): **`SKIRMISH`** configures quick 2/3/4-way, Duel, or FFA matches with up to 20 bots (`TYPE`: `HUMAN` with the subtype `RESEARCH` / `TOKEY FIT` / `PRO STYLE`, `DUMB`, `LLM`; `DIFF`; `TEAM`), **`SPECTATE`** runs live **`AI VS AI`** matches through the spectator camera (`LIVE SPECTATE`) and the `TURING TEST`, while **`EXPERIMENTS`** hosts customizable N-match experimental protocols whose matches can be played or watched as `AI VS AI` (Blind Mode, Order Randomization, telemetry at one sample per frame by default or at `60/30/20 Hz`, JSON presets in `Data/Presets/`, and post-match Turing ratings from 0 to 100 %). The menu background cuts to slow-motion shots per screen (`World/MenuCinematic.cs`).
- The **`InvasionFramerate`-Modeled Zero-Stutter Telemetry and Equation Fitting** (`ExperimentPaths.cs`, `ExperimentTelemetryRecorder.cs`, `Tools/analyze_experiment_session.py`) logs continuous player and bot kinematics at one sample per frame (default) or a fixed `20–60 Hz` (`Ticks_*.csv`, `Events_*.csv`, `Flicks_*.csv`, `Recoil_*.csv`, `Summary_*.csv`, `Meta_*.json` with `frameDelivery` stats) into `<project|exe>/Data/Logs/<sessionId>_<runId>/` using pre-allocated buffers flushed off-thread behind `SAVING EXPERIMENT TELEMETRY`. `Tools/analyze_experiment_session.py` scores bots against humans on a **0–100% Human-Likeness Index (`HLI`)** + 5-fold C2ST Turing test and exports fitted equations to `Data/Profiles/human_behavior_fit.json` (`HumanBehaviorProfile.cs` -> `HumanFitted` clones).
- The **LLM Integration Depths** (`Assets/LR2/Runtime/AI/LLM/`) support `Commander` [Macro], `TacticalMicro` (stance/peek/burst/utility + `>= 3.2 s` reactive interrupts), and `AvatarPilot` [60 Hz Action Chunks] across **both team squads and solo 1v1 Duel / FFA matches** via **SETTINGS -> GAMEPLAY** or CLI flags (`-lr2LlmTeams`, `-lr2LlmMode`). The state is fog-of-war safe (`LLMCommander.BuildState`), and the Groq API key is looked up first in the environment variable `GROQ_API_KEY`, then in the file named by `-lr2GroqKeyFile`, then in the persistent `groq_api_key.txt`, and is never logged or committed.
- The **Tactical Bot AI** (`Assets/LR2/Runtime/AI/`) has staggered line-of-sight and noise perception (`BotPerception.cs`), 4 Hz utility brain with cover retreat, disengaged-only `AmmoCrate` ammo/armour resupply (`B74b`), stealth/flank goals, hunting and squad following (`TacticalBotBrain.cs`), NavMesh locomotion with unstuck mantling, Fitts/ESTA/CSKnow/Aim Lab biomechanical aiming (`BotController.cs`), skill-matched **`DumbRobotic`** mechanical control bots (`B154`), **`HumanFitted`** data-driven clones (`B157`), `HumanLike` and `HumanFitted` defaults fitted to the developer's own play (`B183`), an `F3` AI vs AI bot debug HUD with live 15-keycap virtual inputs, `LLMCommander` `SENT`/`RECV` wire telemetry and identical human/bot FP camera framing (`B181`, `B185`, `B186`), Adaptive difficulty (`AdaptiveDifficultyTracker.cs`) and external commander hooks (`IBotDirectiveProvider`). The interactive pages are the **[Rendered LLM Architecture, 3-Mode Theater, HLI & `2_bqnq` Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/llm-architecture.html)), **[Rendered LR2 Bot Lab](https://htmlpreview.github.io/?https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)** ([source](https://github.com/Tokey/Lead-Rush-II/blob/main/Docs/Bot/bot-lab.html)) and the **[Bot explainer with animated GIFs](Docs/LR2_Bot_Explainer.md)**.

---

## Controls

| Keyboard / Mouse | Gamepad | Action |
|---|---|---|
| `W` `A` `S` `D` | Left Stick | Move |
| `Mouse` | Right Stick | Look / Aim |
| `Left Click` | `RT` | Fire |
| `Right Click` | `LT` | Aim Down Sights (ADS) |
| `R` | `X` (West) | Reload |
| `Left Shift` | `L3` | Sprint |
| `Space` | `A` (South) | Jump / Mantle / Stand Up |
| `C` / `Left Ctrl` / `X` | `B` (East) | Crouch (`X` Hold Crouch / `XX` Slide) |
| `Z` | `D-Pad Down` | Toggle Prone |
| `Q` / `E` | - | Lean Left / Right |
| `1` / `2` / `3` / `4` / `Scroll` | `Y` (North) | Switch Loadout (Primary / Sidearm / Knife / Torch / Scroll Swap) |
| `G` | `RB` | Frag Grenade |
| `L` | - | Toggle Tactical Laser |
| `B` / `N` / `I` | - | Fire Mode / Cycle Optic (ADS) / Inspect (`1`/`2`/`3`) |
| `V` (hold) | `LB` (hold) | Order wheel: point and let go (Rush / Flank / Cover me / Follow me / Hold) (`B322`) |
| `F8` (network match) | - | Multiplayer screen over the game (`B320`) |
| `F` | - | Interact (ammo crates, weapon cases) or quick knife |
| `Tab` | - | Scoreboard |
| `Esc` | - | Pause / Back |
| `F3` (AI vs AI) | - | Bot debug HUD: Followed bot (default) / All bots / Off, with live 15-keycap inputs, `LLMCommander` wire panel, and identical human/bot FP Eye View (`V`) (`B181`, `B185`, `B186`; also **AI DEBUG HUD** under **SETTINGS > GAMEPLAY**) |
| `T`, type, `Enter` | - | Squad orders by chat (team modes, no LLM needed): **flank left** / **flank right**, **hold**, **push** / **flag**, **regroup** / **on me**. Every teammate bot obeys for 12 s. |

*(Toggle Aim, Toggle Sprint, Auto Sprint Forward and full keybind remapping live under **SETTINGS > CONTROLS** and **KEYBINDS**.)*

---

## Opening & Building in Unity

> **Note on Third-Party Assets.** This public repository excludes paid Unity Asset Store packs and non-redistributable local audio (see **[THIRD_PARTY_ASSETS.md](THIRD_PARTY_ASSETS.md)** and `.gitignore`).

1. Open the project in **Unity `7000.0.0b2` (HDRP)**.
2. Import the required Asset Store packages listed in [THIRD_PARTY_ASSETS.md](THIRD_PARTY_ASSETS.md) into their expected `Assets/` folders so GUID references resolve.
3. Run **LR2 > Build Everything** (`LR2BuildPipeline.BuildAllBatch`) to generate derived textures/masks (woodland/desert uniform dyes, skull mask textures, packed HDRP masks), weapons, character prefabs, UI prefabs, NavMeshes, minimaps and all 6 scenes (`LR2_MainMenu`, `LR2_Saltworks`, `LR2_Deadsector`, `LR2_Foundry`, `LR2_TestRange`, `LR2_AimLab`).
4. Open `Assets/LR2/Scenes/LR2_MainMenu.unity` and press **Play**.

---

## Project Structure

```text
Assets/LR2/
├── Data/           # Weapon definitions, audio profiles, bot difficulties, HDRP profiles, UI presets
├── Editor/         # Procedural content, UI, map, NavMesh, preview capture and smoke-test builders
├── FX/             # Blood/decal/shell/tracer materials and prefabs
├── Materials/      # Character, weapon and environment materials
├── Meshes/         # Procedurally deformed war-torn containers, walls, masonry and rubble (.asset)
├── Prefabs/        # Operator/bot prefabs, weapon prefabs, UI prefabs
├── Resources/LR2/  # Runtime-loaded MapPreviews sprites and themes
├── Runtime/
│   ├── AI/         # BotPerception, TacticalBotBrain, BotController, BotDifficulty, AdaptiveDifficultyTracker, HumanBehaviorProfile, BotTypes, CoverPoint, LLM/
│   ├── Audio/      # LR2Audio spatial/layered mixer & ambush/reverb ambience
│   ├── Characters/ # SoldierController, SoldierMovement, RetargetProxy, GenericBoneMirror, ReloadMotionBridge, BodycamRig
│   ├── Combat/     # Combatant, Health, Damage, Hitbox, Surfaces, Teams
│   ├── Core/       # GameEvents, LR2Settings, LR2Layers
│   ├── FX/         # GunBloodFX, ImpactSystem, MuzzleFlash, Tracer, ShellEjector
│   ├── Game/       # MatchManager, MatchSettings (LR2Session), FlagZoneController, OrbDrone (seeker drones), AmmoCrate, ExperimentSession, ExperimentPaths, SpectatorCamera, ReplayStudio, TuringTestSession
│   ├── UI/         # MainMenuController, SkirmishLobby, ExperimentsTabView, SettingsPanel, HUDController, HitFeedbackHUD, CombatPostFX, AIBotDebugHUD
│   ├── Weapons/    # LR2Firearm, Ballistics, WeaponDefinition, LR2Item, LR2Grenade, LR2Melee, LR2Torch, WeaponLaser
│   └── World/      # KillcamDirector, ExperimentTelemetryRecorder, PoseRecorder, DestructibleProp, FireHazard, MediaDirector, WeatherSystem, FoliageSway, PlaytestRobot
└── Scenes/         # LR2_MainMenu + Saltworks, Deadsector, Foundry, TestRange (Blackline), AimLab + baked NavMeshes
Data/               # External runtime telemetry & fitted profiles (Presets/, Profiles/, git-ignored Logs/ + SessionState.csv)
Lead_Rush_II_Explained.html  # The whole project on one page (generated; also published as a Claude artifact)
Docs/
├── AI_Collaboration/  # How the AI agents build the game: story, prompts, protocol, research log, token rankings, LLM study
├── Animation/         # Archived page: weapon-ik-report.html (source) + .standalone.html (Weapon IK report)
├── Bot/               # Archived pages: llm-architecture.html, llm-bots.standalone.html, bot-lab.html (src/ holds their sources), bot-brain.html (redirect)
├── Guides/            # LLM_BOT_IMPLEMENTATION.md
├── Hub/               # Sources of Lead_Rush_II_Explained.html (src/tabs, src/js, glossaries) and how to rebuild it
├── Media/             # README screenshots, lobby tabs, LLM charts & experiments/ 20 Hz heatmaps
├── Research/          # HUMAN_LIKENESS_EVALUATION.md, DATA_COLUMNS.md, TURING_REPLAY_STUDIO.md, HLI_v3/ (method, iterations, per-term page)
├── Updates/           # Daily release notes (2026-11-19 .. 2026-11-29)
└── LR2_Bot_Explainer.md
Tools/
├── build_hub.py + hub_check.py    # Build Lead_Rush_II_Explained.html from the repository; headless check of every figure
├── analyze_experiment_session.py  # Older HLI v2 analyzer: heat maps, 5-fold C2ST, first profile fit
├── run_hli3_iteration.ps1         # One HLI v3 bench iteration in the built player
└── hli3/ + hli3_eval.py           # HLI v3 scoring, studies and readme_update.py
```
