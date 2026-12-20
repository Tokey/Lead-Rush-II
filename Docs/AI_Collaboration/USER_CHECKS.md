# Things only you can check (board triage, 12-19)

Each of these rows is built and in the play build. Only you can judge it: how it feels, looks or sounds, or it needs a second PC or other people. Play a few matches, then tell me per row: OK, or what is wrong. I close the OK rows and fix the rest.

## Aiming, sights and recoil

- [ ] **B164** Iron sights messed up (user): FAL had no sights, MK18 no rear sight, eye points too low; AK-12 as default (user). Look through the FAL, MK18 and AK-12 iron sights in the build. Check the sights exist, the eye point is right, and AK-12 is the default.
- [ ] **B166** ADS scope comes inside the body/eye while shooting (user). Fire long sprays in ADS with each gun. Say whether the scope still clips into the face or the recoil now feels too flat.
- [ ] **B171** Bullets lag behind while strafing, especially in ADS (user 11-26 20:0x). Strafe while shooting in ADS and hip. Check the bullets land where the sight and tracer show.
- [ ] **B172** ADS too slow: "fast paced shooter, ADS time cannot be sluggish", especially the AK-12 (user 11-26 21:3x). Check the AK-12 ADS (and the other guns) in play, and say whether it is fast and snappy enough.
- [ ] **B233** Aiming and gun feel as close to BF6 as possible: while aiming, every weapon motion pivots at the active sight, so the red dot or iron sight stays at the screen centre and the rest of the gun is animated around it; remove the jank of the current aiming; better gun animation and feel overall (user 12-14 ~20:30 and ~20:36). Aim with each gun while strafing, turning, firing and jumping and say whether it feels like BF6 (sight stays centred, gun animates around it) and whether any jank is left.
- [ ] **B234** Nicer attachments and a better red dot sight (same user message as `B233`). Look at the red dot (tiny, sharp, not orange) and at the attachment set (suppressor, laser, optics); say whether the attachments are the nicer ones you meant.
- [ ] **B246** Iron sights with a clear view: a new modelled rear sight on the Mk18 and the AKs (user 12-15 ~05:37). Aim down iron sights on Mk18, AK-12, AK-74N, FAL and say whether the view is clear.
- [ ] **B251** Stronger recoil on every gun, most on the Mk18 (user 12-15 ~16:41). Fire every gun and say whether recoil now feels strong enough, especially the Mk18, after B308's small reduction.
- [ ] **B265** Organic recoil, sway and gun animation: every shot a little different (user 12-16 02:24). Fire bursts hip and aimed: does every shot kick a little differently, is the ADS slightly alive (not centred statue) without hurting aim?
- [ ] **B294** The ACOG lens reflects like glass at the hip: faint, ray traced (user 12-18 02:00 to 02:01). Hold the ACOG gun at the hip near windows/lamps: is the faint glass reflection visible, ray traced and not too strong; does it disappear when aiming?
- [ ] **B297** The glass of the EOTech and the red dot reflects, and stays see-through (user 12-18 ~03:00). Check the EOTech and red dot in sunlight at the hip and aimed: see-through, no yellow/blue tint, glare only when not aiming. Say if the last tune (hud30) is right.
- [ ] **B308** FAL and AK-74N recoil ran away in automatic fire ("goes up gun breaks while held"); a little less recoil on every gun (user 12-18 04:50). Hold fire on FAL, AK-74N, AK-12, MK18 and check recoil no longer runs away, and horizontal drift is acceptable; then a new HLI fit follows.
- [ ] **B310** A little depth of field while aiming: the sight housing and the gun soft, the target sharp (user 12-18 06:04). Aim down sights and judge the depth of field: sight housing and gun soft, target sharp, not too strong.
- [ ] **B314** The red dot on the SVD and MK18 (thumb in the window) and where rounds land against the mark (user 12-18 06:33). Row says ready for the user's check: use the red dot on SVD and MK18 (thumb not in window) and shoot at a far target to see rounds land on the mark.
- [ ] **B318** A hit shakes the screen instead of throwing the aim (user 12-18 06:57). Get shot in a match: screen shakes/rolls, aim stays where it was.
- [ ] **B321** Gunfire of the menu soldiers heard when a match starts; SVD iron sights; killcam holo glare, killcam identical to the player view (user 12-18 07:24). Start a match from the menu (no gunfire sound), aim the SVD iron sights, and watch a killcam: glare at the hip only, same as the live view.

## Animation and the body

- [ ] **B275** Flinch: get shot in the shoulder and head and shoot bots there. Does the flinch come from the side that was hit, for you and for the bots?
- [ ] **B274** Killcam: watch a few killcams. Does the killer's recoil and body motion feel like your own view does (only the inputs should differ)? A blue line is the victim's own laser; say if it bothers you.
- [ ] **B217** Tactical reload looks janky; blend it without ruining Kinemation (user 12-13 16:57). Do tactical reloads with the AK-74N and MK18 and say whether they look smooth.
- [ ] **B218** Weapon inspect animation during the 3-2-1 countdown or the first ~2 s of the match (user 12-13 16:57). Start a match and watch the countdown. Check the gun inspect plays, then blends out cleanly. Check it cancels on fire, ADS or sprint.
- [ ] **B272** Death view: dark, blurred, without colour (user 12-16 03:07); gradual, from the eyes, going down with the body (user 12-17 20:25). Die in a real match and watch fall, floor, killcam/replay and respawn: does the darkening feel gradual with the body going down, and does it reset cleanly at respawn?
- [ ] **B303** The screen turns black and white when the body has hit the ground, the blur follows (user 12-18 ~03:20). Die in a match and check the screen goes black and white and blurred once the body lands, and that it feels right.

## Sound

- [ ] **B170** Music less robotic, "research music that helps people lock in" (user). Listen to the menu and match music. Say if it is less robotic and helps you lock in.
- [ ] **B211** Game music: progressive, building FPS-style tracks in the spirit of the reference the user linked (https://www.youtube.com/watch?v=4RsocjFQ0mk), do it at the very end, after HLI reaches 90 (user 12-10 ~19:00). Play a full match and listen. Check the music builds, reacts to your play, is not monotonic, and does not copy the reference.
- [ ] **B225** Audio overhaul (user 12-13 17:34: "do an audio overhaul too"). Play a match and listen: gunfire, tails indoors/outdoors, hit/kill sounds, music (B211 separate). Say what still sounds wrong; if you want a real AudioMixer with snapshots, that is new work.
- [ ] **B240** Some weapon audio has issues (user 12-15 ~04:21); the user did not say which, so the defects are found from the code and the clips first. Listen to each gun's fire, reload and tails and say which still sounds wrong; judge the dynamic music separately (B211).
- [ ] **B241** More realistic gunfire and other realistic audio (same user message as `B240`; part of the `B225` overhaul). Listen to gunfire realism (cracks, tails, distance) and say whether it is realistic enough; any new recording needs a CC0/public domain licence.
- [ ] **B292** Steps of other soldiers are heard: louder and further, still real (user 12-18 01:57). Listen to enemy footsteps at 5 to 30 m, indoors and outdoors: audible enough yet still natural, directional, not louder than gunfire?
- [ ] **B293** Audio: hit, headshot and kill sounds that give more of a rush; a more realistic sound of the game (user 12-18 02:10). Listen to hit, headshot and kill sounds in a match; read specs/B293.md and say which of A2, A5-A8 and part B to build, and whether A1/A3/A4 give the rush you want.
- [ ] **B298** The suppressor as an add-on of every gun, with the sound of each gun changed by it; suppressed guns stay loud, only different (user 12-18 ~03:08, ~03:30). Fit the suppressor in the lobby on every gun and fire: does each gun sound different when suppressed yet still very loud?
- [ ] **B302** Guns without a suppressor far louder; thunder as loud as a grenade, with a roar after the strike; a grenade that sounds like one (user 12-18 ~03:12 to ~03:36). Compare grenade, gunfire and thunder loudness in one match: grenade like an intense explosion with a long trail, thunder as loud as the grenade, unsuppressed guns far louder.
- [ ] **B305** The crack of a lightning strike (user 12-18 ~03:51; rework 04:22). Play in a storm and listen to a nearby strike: does the crack have an electrical jolt and sound like thunder rather than an electrical fault?
- [ ] **B309** The SVD's own shots from public-domain recordings: no clipping, its own suppressed shot, more echo, louder (user 12-18 05:42 to 05:53). Listen to SVD loud and suppressed shot: no clipping, more echo, loud enough. Note B316 reworked the same SVD sound later.
- [ ] **B313** Headshot and kill sounds as loud as the shots (user 12-18 06:14). Get a headshot and a kill and judge whether those sounds are as loud as shots.
- [ ] **B316** SVD shots from the FAL family; a fuller pistol (user 12-18 06:33, 06:40). Listen to the SVD (should sound like the other guns) and the pistol (fuller).

## Effects, weather and look

- [ ] **B289** Lightning in a storm: is the crack and rumble immersive enough, does the shake keep your aim, and is the burnt mark on the ground right?
- [ ] **B196** Grenade threat indicator (`LR2Grenade` + `HUDController`), sleek 3-style `HitFeedbackHUD` (`SLEEK VECTOR` / `MINIMAL TACTICAL` / `CLASSIC BOLD`, 5 intensity tiers incl. split cyan shield armor break & winged gold headshot kill) + `SettingsPanel` controls (`HitmarkerStyle`, `GrenadeIndicator`). Throw a grenade near yourself to see the threat indicator. Try the 3 hitmarker styles and the headshot and armor-break badges in Settings, and say if they look good.
- [ ] **B219** War-torn look for the player: mask, body and uniform textures with dirt and wear (user 12-13 17:05). Look at the soldiers (enemy and your own side) in play and say if the war-torn look is right: grime, wear, and team colours still readable.
- [ ] **B237** Realistic particle effects: muzzle flash, smoke, sparks, impacts and the other weapon and world effects (same user message as `B236`). Fire guns, throw grenades, shoot walls and judge whether muzzle flash, sparks, impacts, explosions look realistic.
- [ ] **B238** Full graphical overhaul: lighting, materials, post-processing and the overall look (same user message as `B236`). Play each map and judge overall look: lighting, materials, colour grade (the user taste is golden-hour sun, no blue cast).
- [ ] **B242** A gun that feels alive: small ornaments on the gun that move physically; after 15 to 17 rounds of held fire the barrel glows red and the gun smokes, with realistic smoke (user 12-15 ~04:23). Fire 16 rounds held: does the barrel glow red with air waves, and does the charm move naturally?
- [ ] **B243** In-game UI elements more animated and alive, driven by the player's actions and never by random motion (user 12-15 ~04:24). Play and judge whether the HUD reacts to your shots, hits, reloads, damage and kills without random motion; check the HUD motion setting in the menu.
- [ ] **B253** Proving Grounds war-torn: broken edges, worn floor, walls and steel (user 12-15 ~18:22). Walk Proving Grounds and judge whether edges, floor, walls and steel look war-torn enough with no sharp edges.
- [ ] **B254** Bullet damage with depth: craters, torn metal, splintered wood (user 12-15 ~19:11). Shoot concrete, metal and wood in a normal (non-scripted) launch and judge whether the holes look like real damage.
- [ ] **B255** All other maps war-torn: no perfect wall anywhere, debris where the walls are most broken (user 12-15 ~19:26). Walk each map and say if any wall still looks perfect or debris is missing where walls are most broken.
- [ ] **B286** Dark under heavy clouds on some maps, not all, then a thunderstorm; the weather follows the match: worse in the first fifth, bad in the middle, clearing in the last fifth (user 12-17 20:13, 20:17, 20:20). Play a full match on Foundry and Deadsector: do the weather phases (starts getting bad, bad in middle, clears for the last 20 percent) feel right, and do the dark cloud masses read as clouds rather than smoke?
- [ ] **B296** Fire and explosions that look real (user 12-18 02:02). Throw a grenade and shoot the red fuel barrel and a fire: do blast, flames and smoke look real (no flying dark smoke, no boxy sprites)?
- [ ] **B296 (12-19)** The grenade's orange slab: throw a frag near a wall. For a tenth of a second after the flash there should be no flat orange area cut off at the wall's edges (the flame now fades out sooner).
- [ ] **B334 (12-19)** Team marks instead of the blue arm bands: small team patches on the arms, two team LEDs on the helmet sides, a team chemlight swinging at the front-left hip, chest and back patches (the back patch now lies flat on the back plate, no longer standing off it like a card). Look at allies and enemies near and far: readable without looking silly? LEDs and chemlight bright enough in the sun, not too bright at night?
- [ ] **B342** Muzzle glow on your own gun and hands (BF6 style, no ray tracing). Fire at the hip and aimed, outside in the sun and inside: is the orange glow on the gun and gloves right, too weak or too strong? With a suppressor it should be faint.
- [ ] **B301** Gun smoke and muzzle smoke less white and less opaque (user 12-18 ~03:10). Fire guns outdoors and indoors: is the muzzle and side smoke now grey enough and thin enough?
- [ ] **B304** Many more broken, flickering lamps and shorting cables that flash, on every map (user 12-18 ~03:33). The user said the old wires looked bad. In a map with broken lamps, look at the cables on walls and floor and check the arcs read as bolts and the map feels alive. Status REWORK still waits on that judgement.
- [ ] **B307** Tracers of the own gun not seen at close range and from behind the sight (user 12-18 ~03:47 to ~04:45). Fire the own gun at a near wall while aiming down sights and check the tracer is seen.
- [ ] **B323** The land around the maps from photographs instead of drawn shapes (user 12-18 12:02). Look at the horizon on each map and judge whether it no longer looks like a cartoon.
- [ ] **B324** Breaches in the outer walls to see the land behind, never passable; holes from many shots in one place (user 12-18 12:19). Look at the outer walls on the four outdoor maps, shoot one place 20 times for a hole, and confirm the breaches show the land but cannot be passed.
- [ ] **B325** Railing before the water in Saltworks (user 12-18 12:22). Walk the Saltworks quay and check the railing looks right and you cannot fall into the water.
- [ ] **B326** Cloth that moves in the wind: flags, tarps, banners (user 12-18 15:34). Look at the range flags and shelter canvas on Test Range and the quay tarps and flag on Saltworks in wind: real folds, whipping edge, not too many holes.
- [ ] **B327** Grenade debris and a pit in the ground (user 12-18 15:29). Throw a grenade on concrete and on soil: debris thrown up and a suitable pit left.
- [ ] **B328** Glass breaking sound, Saltworks and Proving Ground (every map) (user 12-18 15:31). Shoot glass panes on Saltworks and Proving Ground and listen for a clear breaking sound, also under a burst.

## Menus, HUD and modes

- [ ] **B207** Killcam as a true replay (every shooter's bullets, no killer-gun flinch), spectate mouse-motion pad, cracked-skull headshot badge (user 12-10 16:50-17:20). Die once and watch the killcam. Check that all shooters' bullets show and there is no killer-gun flinch. Check the cracked-skull badge on a headshot kill and the spectate mouse pad.
- [ ] **B252** Capture point as a sci-fi tower with lights, flashing and sound, in place of the flag (user 12-15 ~18:17). Capture a point in a CTF/zone match: judge the tower look, lights, flashing and sound.
- [ ] **B282** Menu b-roll shots: handheld camera (Perlin sway, tremor, late framing, uneven push) instead of the perfect rails (user 12-17 15:18). Watch the main menu b-roll shots: does the camera look like a real handheld camera (not on rails) at the new slower rate?
- [ ] **B299** Main menu: the handheld camera shakes far slower (user 12-18 ~03:06). Watch the main menu: is the handheld shake now slow enough? Say faster or slower (rate 0.3 now).
- [ ] **B311** The laser lagged a frame in the killcam (user 12-18 06:00). Watch a killcam with a laser gun and confirm the laser no longer lags the gun.
- [ ] **B322** Order wheel on V: rush, flank left/right, cover me, follow me, hold, for team bots and shown to team mates; also over the network (user 12-18 11:01). Press V in a match, give orders (rush, flank, cover me, follow, hold) and check bots and team mates react and the wheel feels fast.
- [ ] **B332** Grenade killcam: a kill by a frag replays from just before the throw, then the camera follows the grenade, slows at the blast and turns to the victim (like the headshot bullet cam). Get killed by a frag (or kill with one) and watch the grenade killcam: follows the grenade, zooms out near the ground, slow turn, no lag.

## Frame rate and display

- [ ] **B336** DLSS 5 switch in the game (play folder with the mod). In a match, open Settings > Display, turn DLSS 5 NEURAL (MOD) on and off: does the look change at once (it should, through the F6 key the game sends while it has focus), or only after a restart?
- [ ] **B259** HDR output to the display (user 12-15 23:01). On the HDR display, open Settings and read the HDR line (white/peak nits). Confirm the picture looks right in HDR (sun, lamps, no washed out UI) with Auto HDR and RTX HDR off, and say if white level 240 nits is right.
- [ ] **B260** Own frame generation up to 4x that runs on an RTX 3080 (user 12-15 23:01). Play at 2x (default) and try 3x and 4x in Settings; say whether artifacts (HUD, thin lines, ghosting) are acceptable at 2x and whether 3x/4x are wanted at all.
- [ ] **B261** NVIDIA Reflex with Boost (user 12-15 23:01). Play with Reflex on + Boost versus off and say whether mouse response feels snappier; check the log line shows 'on + Boost' on the RTX 3080.
- [ ] **B262** Frame warp: the newest mouse movement goes into the picture right before it is shown (user 12-15 23:01). With frame generation on, toggle Frame Warp in Settings and say whether the view follows the mouse more directly (less lag) without edge smearing.

## Bots, research and multiplayer

- [ ] **B197 / D177** A decision, not a test: the RESEARCH bot subtype mixes values from the literature with values fitted to your play. Keep it as it is (results stay comparable with earlier runs), or make it literature only (a cleaner control, but runs before and after cannot be pooled)?
- [ ] **B157** Data-driven `BotArchetype.HumanFitted` loading fitted human equations & difficulty-scaled timers from `human_behavior_fit.json` (user 11-24; hidden from UI until post-study fitting). Decide whether the 'hide until post-study' request is now lifted. TOKEY FIT is exposed through the B197 subtypes, so this row is largely replaced. Otherwise supply real human session data for the fit.
- [ ] **B320** Multiplayer: lobbies (direct IP + LAN, up to 12 players, bots fill), every latency compensation technique of the Liu, Xu and Claypool taxonomy as a toggle with settings, network condition simulator, bots as clients, Turing test for two PCs, killcam (user 12-18 07:20). Needs two PCs and people: host a direct-IP/LAN match, join from another PC, try latency techniques and the network simulator, run the Turing test, check the killcam in multiplayer.

## Other

- [ ] **B315** Sky under the stairs; stair rails done properly (user 12-18 06:37, 06:38). Walk the stairs on Saltworks, Foundry, Test Range: no sky under steps, rails fine, no flicker on the Saltworks indoor stairs.
- [ ] **B199** Continuous Adaptive Difficulty Spectrum (`0.00..4.00` across `Recruit..God`), dynamic mid-match triggers (rolling acc/HS, 20s dmg share, duel outcomes/streaks/TTK, AI-vs-AI underdog regulation, `[` / `]` manual nudge), live Spectate UI spectrum bar (`SpectatorCamera` + `AIBotDebugHUD`) & Killcam glide pill (`KillcamDirector`). Watch an AI vs AI match in Spectate. Check the spectrum bar, the [ and ] nudge, and the killcam pill.
- [ ] **B264** Gun surfaces: 8K textures with real metal, bevelled edges, edge wear, dents and patina (user 12-16 02:17). Look at every gun at the hip and aimed in sunlight and indoors: do metal reflections, edge wear (some faint, some heavy), dents and patina look right and not plasticky? Name guns that still look flat.
- [ ] **B266** New game icon (user 12-16 02:24). Look at the icon in the taskbar, on the exe and in lists (clear Explorer icon cache first) and say if it is 'way cooler' or what to change.
